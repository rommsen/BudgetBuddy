/// Die Personen für „läuft auf“ in den Einstellungen (Context `factsheets`, ADR 0116, factsheets-pqk6h, Skizze
/// „Personen in den Einstellungen“): Liste mit der Zahl der Steckbriefe je Person, anlegen, umbenennen und löschen.
/// Löschen ist gesperrt, solange Steckbriefe auf die Person zeigen. Die Zahl kommt aus dem Lesemodell der Steckbriefe
/// (`getFactsheetOverview`), der Vertrag hat keine eigene Zahl je Person.
module Components.Settings.Persons

open System
open Elmish
open Shared.Factsheets
open Types

// ============================================
// Reine Logik
// ============================================

/// Eine Zeile der Liste: die Person und wie viele Steckbriefe auf sie zeigen.
type PersonRow = { Person: Person; Factsheets: int }

/// Wie viele Steckbriefe auf jede Person zeigen (`Factsheets` des Lesemodells). Personen ohne Steckbrief fehlen in der
/// Map.
let factsheetCountsByPerson (factsheets: FactsheetView list) : Map<Guid, int> =
    factsheets
    |> List.choose (fun view -> view.Factsheet.PersonId)
    |> List.countBy id
    |> Map.ofList

/// Die Zeilen in der Reihenfolge des Servers, je mit der Zahl ihrer Steckbriefe.
let personRows (persons: Person list) (factsheets: FactsheetView list) : PersonRow list =
    let counts = factsheetCountsByPerson factsheets
    persons
    |> List.map (fun person ->
        { Person = person; Factsheets = counts |> Map.tryFind person.Id |> Option.defaultValue 0 })

/// Die Zahl rechts in der Zeile: „1 Steckbrief“, „N Steckbriefe“, ohne Steckbrief nichts (kein „keiner“).
let factsheetCountText (count: int) : string option =
    if count <= 0 then None
    elif count = 1 then Some "1 Steckbrief"
    else Some $"{count} Steckbriefe"

/// Löschen ist gesperrt, solange Steckbriefe auf die Person zeigen.
let removeBlocked (row: PersonRow) : bool = row.Factsheets > 0

/// Der Hinweis nach einem Tipp auf das gesperrte Löschen.
let removeBlockedText (row: PersonRow) : string =
    let at = if row.Factsheets = 1 then "an 1 Steckbrief" else $"an {row.Factsheets} Steckbriefen"
    $"{row.Person.Name} steht {at}. Erst dort eine andere Person wählen, dann löschen."

let renameLabel (name: string) : string = $"{name} umbenennen"

let removeLabel (name: string) : string = $"{name} löschen"

/// Der Satz, wenn die Antwort auf ein Schreiben fehlt. Es kann gespeichert sein, deshalb liest BB die Liste neu.
let answerMissingText = "Keine Antwort vom Server. Die Liste ist neu gelesen, bitte prüfen."

// ============================================
// Modell
// ============================================

/// Das Umbenennen in einer Zeile: Eingabe, Fehler vom Server und ob gespeichert wird.
type Rename = { PersonId: Guid; Input: string; Errors: string list; Saving: bool }

/// Der Hinweis unter der Liste, bis zur nächsten Aktion.
type Hint =
    /// Ein Tipp auf das gesperrte Löschen dieser Person.
    | RemoveBlockedHint of Guid
    /// Der Server lehnte das Löschen ab, mit Grund.
    | RemoveRefused of string
    /// Die Antwort auf ein Schreiben fehlt.
    | AnswerMissing

type Model = {
    Rows: RemoteData<PersonRow list>
    /// Das Feld „Neue Person“.
    NewName: string
    /// Die Fehler des letzten Anlegens, am Feld.
    AddErrors: string list
    Adding: bool
    Rename: Rename option
    /// Die Person, deren Löschen läuft.
    Removing: Guid option
    Hint: Hint option
}

type Msg =
    | Load
    | Loaded of Result<PersonRow list, string>
    | SetNewName of string
    | Add
    | Added of Result<Guid, string list>
    | StartRename of Guid
    | SetRenameInput of string
    | SaveRename
    | CancelRename
    | Renamed of Result<unit, string list>
    | Remove of Guid
    | Removed of Result<unit, string>
    /// Die Antwort auf Anlegen, Umbenennen oder Löschen ging verloren.
    | WriteAnswerLost

/// Was der Nutzer tut. Die Einstellungen nehmen dabei ihre eigene Rückmeldung weg (`isNextAction`, Regel R3).
let isUserAction (msg: Msg) : bool =
    match msg with
    | SetNewName _
    | Add
    | StartRename _
    | SetRenameInput _
    | SaveRename
    | CancelRename
    | Remove _ -> true
    | Load
    | Loaded _
    | Added _
    | Renamed _
    | Removed _
    | WriteAnswerLost -> false

let init: Model = {
    Rows = NotAsked
    NewName = ""
    AddErrors = []
    Adding = false
    Rename = None
    Removing = None
    Hint = None
}

/// Der Hinweis als Ton und Satz, für die View. Gehört der gesperrte Hinweis zu einer Person, die nicht mehr in der
/// Liste steht oder nicht mehr gesperrt ist, steht er nicht da.
type HintView =
    | HintAttention of string
    | HintFailed of string

let hintView (model: Model) : HintView option =
    match model.Hint with
    | Some (RemoveBlockedHint personId) ->
        match model.Rows with
        | Success rows ->
            rows
            |> List.tryFind (fun row -> row.Person.Id = personId && removeBlocked row)
            |> Option.map (removeBlockedText >> HintAttention)
        | _ -> None
    | Some (RemoveRefused reason) -> Some (HintFailed reason)
    | Some AnswerMissing -> Some (HintAttention answerMissingText)
    | None -> None

// ============================================
// Update
// ============================================

/// Die Aufrufe als Funktionswerte (Doktrin Punkt 1): `update` schließt `livePorts` an, Tests setzen Ersatz ein.
type PersonsPorts = {
    /// Personen und die Zahl ihrer Steckbriefe.
    LoadRows: unit -> Async<Result<PersonRow list, string>>
    AddPerson: string -> Async<Result<Guid, string list>>
    RenamePerson: PersonRename -> Async<Result<unit, string list>>
    RemovePerson: Guid -> Async<Result<unit, string>>
}

/// Personen und die Steckbriefe des Lesemodells nacheinander lesen und zu Zeilen verbinden. Ein Fehler in einem der
/// beiden ist ein Fehler der Liste: ohne Zahl wäre die Sperre des Löschens nicht gedeckt.
let loadRowsWith
    (getPersons: unit -> Async<Result<Person list, string>>)
    (getFactsheets: unit -> Async<Result<FactsheetView list, string>>)
    : Async<Result<PersonRow list, string>> =
    async {
        match! getPersons () with
        | Error reason -> return Error reason
        | Ok persons ->
            let! factsheets = getFactsheets ()
            return factsheets |> Result.map (personRows persons)
    }

let livePorts: PersonsPorts = {
    LoadRows =
        fun () ->
            loadRowsWith
                (fun () -> Client.Retry.reading (fun () -> Api.factsheets.getPersons ()) ())
                (fun () ->
                    async {
                        let! overview = Client.Retry.reading (fun () -> Api.factsheets.getFactsheetOverview ()) ()
                        return overview |> Result.map (fun o -> o.Factsheets)
                    })
    AddPerson = fun name -> async { return! Api.factsheets.addPerson name }
    RenamePerson = fun rename -> async { return! Api.factsheets.renamePerson rename }
    RemovePerson = fun personId -> async { return! Api.factsheets.removePerson personId }
}

// Ein Port wird schon beim Bauen des Cmd aufgerufen, das Async startet erst mit dem Cmd (wie `SettingsPorts`): Tests
// zählen die Aufrufe direkt nach `update`. Die Live-Ports berühren `Client.Api` erst beim Start des Async.
let private loadCmd (ports: PersonsPorts) : Cmd<Msg> =
    let pending = ports.LoadRows ()
    Cmd.OfAsync.either (fun () -> pending) () Loaded (fun ex -> Loaded (Error ex.Message))

let private writeCmd (call: 'a -> Async<'r>) (arg: 'a) (answered: 'r -> Msg) : Cmd<Msg> =
    let pending = call arg
    Cmd.OfAsync.either (fun () -> pending) () answered (fun _ -> WriteAnswerLost)

let updateWith (ports: PersonsPorts) (msg: Msg) (model: Model) : Model * Cmd<Msg> =
    // Jede Aktion nimmt den Hinweis weg; `Remove` setzt ihn bei gesperrtem Löschen neu.
    let model = if isUserAction msg then { model with Hint = None } else model
    match msg with
    | Load ->
        // Neu lesen nach einem Schreiben lässt die Liste stehen, nur das erste Lesen zeigt „wird geladen“.
        let rows =
            match model.Rows with
            | Success _ -> model.Rows
            | _ -> Loading
        { model with Rows = rows }, loadCmd ports

    | Loaded (Ok rows) ->
        let rename =
            model.Rename |> Option.filter (fun r -> rows |> List.exists (fun row -> row.Person.Id = r.PersonId))
        { model with Rows = Success rows; Rename = rename }, Cmd.none

    | Loaded (Error reason) -> { model with Rows = Failure reason }, Cmd.none

    | SetNewName name -> { model with NewName = name; AddErrors = [] }, Cmd.none

    | Add when model.Adding -> model, Cmd.none
    | Add -> { model with Adding = true; AddErrors = [] }, writeCmd ports.AddPerson model.NewName Added

    | Added (Ok _) -> { model with Adding = false; NewName = ""; AddErrors = [] }, loadCmd ports
    | Added (Error errors) -> { model with Adding = false; AddErrors = errors }, Cmd.none

    | StartRename _ when model.Rename |> Option.exists (fun r -> r.Saving) -> model, Cmd.none
    | StartRename personId ->
        match model.Rows with
        | Success rows ->
            match rows |> List.tryFind (fun row -> row.Person.Id = personId) with
            | Some row ->
                { model with Rename = Some { PersonId = personId; Input = row.Person.Name; Errors = []; Saving = false } }, Cmd.none
            | None -> model, Cmd.none
        | _ -> model, Cmd.none

    | SetRenameInput input ->
        { model with Rename = model.Rename |> Option.map (fun r -> { r with Input = input; Errors = [] }) }, Cmd.none

    | SaveRename ->
        match model.Rename with
        | Some r when not r.Saving ->
            { model with Rename = Some { r with Saving = true; Errors = [] } },
            writeCmd ports.RenamePerson { Id = r.PersonId; Name = r.Input } Renamed
        | _ -> model, Cmd.none

    | CancelRename -> { model with Rename = None }, Cmd.none

    | Renamed (Ok ()) -> { model with Rename = None }, loadCmd ports
    | Renamed (Error errors) ->
        { model with Rename = model.Rename |> Option.map (fun r -> { r with Saving = false; Errors = errors }) }, Cmd.none

    | Remove _ when model.Removing.IsSome -> model, Cmd.none
    | Remove personId ->
        let row =
            match model.Rows with
            | Success rows -> rows |> List.tryFind (fun row -> row.Person.Id = personId)
            | _ -> None
        match row with
        | Some row when removeBlocked row -> { model with Hint = Some (RemoveBlockedHint personId) }, Cmd.none
        | Some _ -> { model with Removing = Some personId }, writeCmd ports.RemovePerson personId Removed
        | None -> model, Cmd.none

    | Removed (Ok ()) ->
        let rename = model.Rename |> Option.filter (fun r -> Some r.PersonId <> model.Removing)
        { model with Removing = None; Rename = rename }, loadCmd ports
    // Die Zahl kann sich geändert haben (ein Steckbrief zeigt inzwischen auf die Person): neu lesen.
    | Removed (Error reason) -> { model with Removing = None; Hint = Some (RemoveRefused reason) }, loadCmd ports

    | WriteAnswerLost ->
        { model with
            Adding = false
            Removing = None
            Rename = model.Rename |> Option.map (fun r -> { r with Saving = false })
            Hint = Some AnswerMissing },
        loadCmd ports

let update (msg: Msg) (model: Model) : Model * Cmd<Msg> = updateWith livePorts msg model
