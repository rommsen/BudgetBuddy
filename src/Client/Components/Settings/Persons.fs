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

/// Der Satz in der Karte, solange es keine Person gibt (§7.12).
let emptyText = "Noch keine Person. Lege die erste unten an."

/// Die Id des Felds „Neue Person“ (Ziel des Fokus, wenn nach dem Löschen keine Zeile mehr steht).
let newPersonFieldId = "settings-person-new"

/// Die Id des Platzes für den Hinweis zum gesperrten Löschen (`aria-describedby` am gesperrten Knopf).
let hintSlotId = "settings-persons-hint"

// ============================================
// Modell
// ============================================

/// Das Umbenennen in einer Zeile: Eingabe, Fehler vom Server und ob gespeichert wird. Während des Speicherns nimmt
/// das Feld keine Eingabe an (`ReadOnly`), damit die Antwort zum gezeigten Text passt.
type Rename = { PersonId: Guid; Input: string; Errors: string list; Saving: bool }

/// Der Hinweis unter der Liste, bis zur nächsten Aktion.
type Hint =
    /// Ein Tipp auf das gesperrte Löschen dieser Person.
    | RemoveBlockedHint of Guid
    /// Der Server lehnte das Löschen ab, mit Grund.
    | RemoveRefused of string
    /// Die Antwort auf ein Schreiben fehlt.
    | AnswerMissing

/// Welches Schreiben ohne Antwort blieb. Nur dessen Sperre wird frei.
type WriteKind =
    | AddWrite
    | RenameWrite
    | RemoveWrite of Guid

/// Wohin der Fokus geht, wenn sein Element verschwindet (Styleguide §7.13 „Aktion an einer Zeile“, §7.8 Punkt 6).
type PersonFocus =
    /// Der Stift einer Zeile, nach dem Umbenennen.
    | FocusRenameButton of Guid
    /// Das ✕ einer Zeile, nach dem Löschen der Zeile davor oder danach.
    | FocusRemoveButton of Guid
    /// Das Feld „Neue Person“, nach dem Löschen der letzten Person.
    | FocusNewName

/// Ein Fokuswechsel: `Target` bekommt den Fokus, wenn er verloren ist (auf `body`) oder noch auf `From` steht.
type FocusMove = { Target: PersonFocus; From: PersonFocus option }

type Model = {
    Rows: RemoteData<PersonRow list>
    /// Zählt die Lesevorgänge. Eine Antwort mit älterer Nummer wird verworfen, sonst zeigt eine späte erste Antwort eine
    /// gerade gelöschte Person wieder.
    RowsReadVersion: int
    /// Das Feld „Neue Person“.
    NewName: string
    /// Die Fehler des letzten Anlegens, am Feld.
    AddErrors: string list
    /// Der gesendete Name, solange das Anlegen läuft.
    Adding: string option
    Rename: Rename option
    /// Die Person, deren Löschen läuft.
    Removing: Guid option
    Hint: Hint option
}

type Msg =
    | Load
    /// Die Antwort auf das Lesen mit dieser Nummer (`RowsReadVersion`).
    | Loaded of version: int * Result<PersonRow list, string>
    | NewNameTyped of string
    | Add
    | Added of Result<Guid, string list>
    | StartRename of Guid
    | RenameInputTyped of string
    | SaveRename
    | CancelRename
    | Renamed of Result<unit, string list>
    | Remove of Guid
    | Removed of Result<unit, string>
    /// Die Antwort auf dieses Schreiben ging verloren.
    | WriteAnswerLost of WriteKind

/// Was der Nutzer tut. Die Einstellungen nehmen dabei ihre eigene Rückmeldung weg (`isNextAction`, Regel R3).
let isUserAction (msg: Msg) : bool =
    match msg with
    | NewNameTyped _
    | Add
    | StartRename _
    | RenameInputTyped _
    | SaveRename
    | CancelRename
    | Remove _ -> true
    | Load
    | Loaded _
    | Added _
    | Renamed _
    | Removed _
    | WriteAnswerLost _ -> false

let init: Model = {
    Rows = NotAsked
    RowsReadVersion = 0
    NewName = ""
    AddErrors = []
    Adding = None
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

/// Die Person, deren gesperrter Knopf auf den Hinweis zeigt (`aria-describedby`), solange er steht.
let hintedPerson (model: Model) : Guid option =
    match model.Hint, hintView model with
    | Some (RemoveBlockedHint personId), Some _ -> Some personId
    | _ -> None

/// Wohin der Fokus nach dem Löschen dieser Person geht: auf das ✕ der nächsten Zeile, ohne nächste auf das der
/// vorigen, ohne Zeilen auf das Feld „Neue Person“.
let focusAfterRemove (rows: PersonRow list) (removed: Guid) : PersonFocus =
    match rows |> List.tryFindIndex (fun row -> row.Person.Id = removed) with
    | None -> FocusNewName
    | Some index ->
        let others = rows |> List.filter (fun row -> row.Person.Id <> removed)
        match List.tryItem index others with
        | Some next -> FocusRemoveButton next.Person.Id
        | None ->
            match List.tryLast others with
            | Some previous -> FocusRemoveButton previous.Person.Id
            | None -> FocusNewName

/// Das Element zum Fokus, als Selektor auf die Kennungen in `PersonsView`.
let focusSelector (focus: PersonFocus) : string =
    match focus with
    | FocusRenameButton personId -> $"[data-person='{personId}'] [data-testid='settings-person-rename']"
    | FocusRemoveButton personId -> $"[data-person='{personId}'] [data-testid='settings-person-remove']"
    | FocusNewName -> $"#{newPersonFieldId}"

// ============================================
// Update
// ============================================

/// Die Aufrufe als Funktionswerte (Doktrin Punkt 1): `Components.Settings.State.livePorts` schließt `livePorts` an,
/// Tests setzen Ersatz ein.
type PersonsPorts = {
    /// Personen und die Zahl ihrer Steckbriefe.
    LoadRows: unit -> Async<Result<PersonRow list, string>>
    AddPerson: string -> Async<Result<Guid, string list>>
    RenamePerson: PersonRename -> Async<Result<unit, string list>>
    RemovePerson: Guid -> Async<Result<unit, string>>
    /// Setzt den Fokus nach dem nächsten Rendern (`FocusMove`).
    Focus: FocusMove -> unit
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

/// Fokus auf `target` nach dem Rendern, nur wenn er verloren ist (auf `body`) oder noch auf `from` steht: hat der Nutzer
/// inzwischen etwas anderes fokussiert, bleibt es dort (wie `previewFocusCmd` in `Components/Budget/State.fs`). Beide sind
/// Selektoren. Auf einem langsamen Gerät kommt das nächste Bild vor dem Zeichnen: solange `target` fehlt oder der Fokus noch
/// auf dem Element von vorher steht, wartet es bis zu 20 Bilder. Steht er dann noch auf `from`, geht er trotzdem weiter.
let focusWhenLost (target: string) (from: string option) : unit =
    let document = Browser.Dom.document
    let before = document.activeElement
    let focusTarget () =
        match document.querySelector target with
        | null -> false
        | element ->
            (element :?> Browser.Types.HTMLElement).focus ()
            true
    let isOn (selector: string) (active: Browser.Types.Element) =
        match document.querySelector selector with
        | null -> false
        | element -> obj.ReferenceEquals (element, active)
    let rec inNextFrame (framesLeft: int) : unit =
        Browser.Dom.window.requestAnimationFrame (fun _ ->
            let active = document.activeElement
            let lost = isNull active || obj.ReferenceEquals (active, document.body)
            let unchanged = obj.ReferenceEquals (active, before)
            if lost && focusTarget () then ()
            elif framesLeft > 0 then (if lost || unchanged then inNextFrame (framesLeft - 1))
            elif from |> Option.exists (fun from -> isOn from active) then focusTarget () |> ignore)
        |> ignore
    inNextFrame 20

let private focusLive (move: FocusMove) : unit =
    focusWhenLost (focusSelector move.Target) (move.From |> Option.map focusSelector)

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
    Focus = focusLive
}

// Ein Port wird schon beim Bauen des Cmd aufgerufen, das Async startet erst mit dem Cmd (wie `SettingsPorts`): Tests
// zählen die Aufrufe direkt nach `update`. Die Live-Ports berühren `Client.Api` erst beim Start des Async.
let private loadCmd (ports: PersonsPorts) (version: int) : Cmd<Msg> =
    let pending = ports.LoadRows ()
    Cmd.OfAsync.either (fun () -> pending) () (fun result -> Loaded (version, result)) (fun ex -> Loaded (version, Error (Client.Retry.failureText ex)))

/// Neu lesen mit der nächsten Nummer. Ältere Antworten gelten danach nicht mehr.
let private reload (ports: PersonsPorts) (model: Model) : Model * Cmd<Msg> =
    let version = model.RowsReadVersion + 1
    { model with RowsReadVersion = version }, loadCmd ports version

let private writeCmd (call: 'a -> Async<'r>) (arg: 'a) (answered: 'r -> Msg) (kind: WriteKind) : Cmd<Msg> =
    let pending = call arg
    Cmd.OfAsync.either (fun () -> pending) () answered (fun _ -> WriteAnswerLost kind)

/// Der Fokus läuft als Effekt, damit `update` rein bleibt; der Port entscheidet nach dem Rendern.
let private focusCmd (ports: PersonsPorts) (target: PersonFocus) (from: PersonFocus option) : Cmd<Msg> =
    Cmd.ofEffect (fun _ -> ports.Focus { Target = target; From = from })

let private renameSaving (model: Model) = model.Rename |> Option.exists (fun r -> r.Saving)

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
        reload ports { model with Rows = rows }

    | Loaded (version, _) when version <> model.RowsReadVersion -> model, Cmd.none

    | Loaded (_, Ok rows) ->
        let rename =
            model.Rename |> Option.filter (fun r -> rows |> List.exists (fun row -> row.Person.Id = r.PersonId))
        { model with Rows = Success rows; Rename = rename }, Cmd.none

    | Loaded (_, Error reason) -> { model with Rows = Failure reason }, Cmd.none

    | NewNameTyped name -> { model with NewName = name; AddErrors = [] }, Cmd.none

    | Add when model.Adding.IsSome -> model, Cmd.none
    | Add -> { model with Adding = Some model.NewName; AddErrors = [] }, writeCmd ports.AddPerson model.NewName Added AddWrite

    // Wurde während des Anlegens weiter getippt, gilt die Antwort dem gesendeten Namen: das Feld bleibt, wie es ist.
    | Added (Ok _) ->
        let unchanged = model.Adding = Some model.NewName
        reload ports { model with Adding = None; NewName = (if unchanged then "" else model.NewName); AddErrors = [] }
    | Added (Error errors) ->
        let unchanged = model.Adding = Some model.NewName
        { model with Adding = None; AddErrors = (if unchanged then errors else []) }, Cmd.none

    | StartRename _ when renameSaving model -> model, Cmd.none
    | StartRename personId ->
        match model.Rows with
        | Success rows ->
            match rows |> List.tryFind (fun row -> row.Person.Id = personId) with
            | Some row ->
                { model with Rename = Some { PersonId = personId; Input = row.Person.Name; Errors = []; Saving = false } }, Cmd.none
            | None -> model, Cmd.none
        | _ -> model, Cmd.none

    // Das Feld ist während des Speicherns `ReadOnly`; eine Eingabe, die trotzdem kommt, gilt nicht.
    | RenameInputTyped _ when renameSaving model -> model, Cmd.none
    | RenameInputTyped input ->
        { model with Rename = model.Rename |> Option.map (fun r -> { r with Input = input; Errors = [] }) }, Cmd.none

    | SaveRename ->
        match model.Rename with
        | Some r when not r.Saving ->
            { model with Rename = Some { r with Saving = true; Errors = [] } },
            writeCmd ports.RenamePerson { Id = r.PersonId; Name = r.Input } Renamed RenameWrite
        | _ -> model, Cmd.none

    | CancelRename when renameSaving model -> model, Cmd.none
    | CancelRename ->
        match model.Rename with
        | Some r -> { model with Rename = None }, focusCmd ports (FocusRenameButton r.PersonId) None
        | None -> model, Cmd.none

    | Renamed (Ok ()) ->
        let closed, reloadCmd = reload ports { model with Rename = None }
        let focus =
            match model.Rename with
            | Some r -> focusCmd ports (FocusRenameButton r.PersonId) None
            | None -> Cmd.none
        closed, Cmd.batch [ reloadCmd; focus ]
    | Renamed (Error errors) ->
        { model with Rename = model.Rename |> Option.map (fun r -> { r with Saving = false; Errors = errors }) }, Cmd.none

    | Remove personId ->
        let row =
            match model.Rows with
            | Success rows -> rows |> List.tryFind (fun row -> row.Person.Id = personId)
            | _ -> None
        // Der Grund der Sperre kommt vor der Sperre durch ein laufendes Löschen: er gilt auch dann.
        match row with
        | Some row when removeBlocked row -> { model with Hint = Some (RemoveBlockedHint personId) }, Cmd.none
        | Some _ when model.Removing.IsSome -> model, Cmd.none
        | Some _ -> { model with Removing = Some personId }, writeCmd ports.RemovePerson personId Removed (RemoveWrite personId)
        | None -> model, Cmd.none

    | Removed (Ok ()) ->
        let rename = model.Rename |> Option.filter (fun r -> Some r.PersonId <> model.Removing)
        let focus =
            match model.Removing, model.Rows with
            | Some removed, Success rows ->
                focusCmd ports (focusAfterRemove rows removed) (Some (FocusRemoveButton removed))
            | Some removed, _ -> focusCmd ports FocusNewName (Some (FocusRemoveButton removed))
            | None, _ -> Cmd.none
        let next, reloadCmd = reload ports { model with Removing = None; Rename = rename }
        next, Cmd.batch [ reloadCmd; focus ]
    // Die Zahl kann sich geändert haben (ein Steckbrief zeigt inzwischen auf die Person): neu lesen.
    | Removed (Error reason) -> reload ports { model with Removing = None; Hint = Some (RemoveRefused reason) }

    // Nur die Sperre des Schreibens ohne Antwort wird frei; es kann gespeichert sein, deshalb neu lesen.
    | WriteAnswerLost kind ->
        let released =
            match kind with
            | AddWrite -> { model with Adding = None }
            | RenameWrite -> { model with Rename = model.Rename |> Option.map (fun r -> { r with Saving = false }) }
            | RemoveWrite personId ->
                { model with Removing = (if model.Removing = Some personId then None else model.Removing) }
        reload ports { released with Hint = Some AnswerMissing }
