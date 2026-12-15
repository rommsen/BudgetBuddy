/// Steckbriefe und Personen anlegen, bearbeiten und löschen (Context `factsheets`, ADR 0116, factsheets-bzan0).
/// Zustand, kein Ereignis (ADR 0083): Jeder Befehl schreibt nur in `factsheets` oder `factsheet_persons`, nie in
/// Tabellen von `budgeting` oder `ledger` und nie in `events`. Geprüft wird an der Grenze in `Server.Validation`.
module Server.Factsheets.CommandHandlers

open System
open Microsoft.Data.Sqlite
open Shared.Factsheets
open Server.Budgeting.CategoryList

let FactsheetUnknownText = "Den Steckbrief gibt es nicht mehr. Seite neu laden."

/// Die Meldung, wenn ein Schreiben scheitert. Die Ursache steht im Server-Log.
let FactsheetsNotSavedText = "Steckbriefe nicht gespeichert, bitte noch einmal versuchen."

/// Die Ablehnung beim Löschen einer Person, auf die noch Steckbriefe zeigen.
let personInUseText (count: int) : string =
    let factsheets = if count = 1 then "zeigt noch 1 Steckbrief" else $"zeigen noch {count} Steckbriefe"
    $"Auf die Person {factsheets}. Erst dort „läuft auf“ ändern."

/// Führt `write` auf einer frischen Verbindung aus; eine Ausnahme wird geloggt und zu `FactsheetsNotSavedText`.
let private writeWith (connect: unit -> SqliteConnection) (what: string) (write: SqliteConnection -> Result<'T, 'E>) (failed: 'E) =
    async {
        try
            use conn = connect ()
            return write conn
        with ex ->
            eprintfn "%s gescheitert (%s)" what (ex.GetType().Name)
            return Error failed
    }

/// Steckbrief anlegen (`Id = None`) oder als Ganzes ersetzen. Prüft gegen BBs Kategorienliste und die Personen und
/// meldet alle Fehler auf einmal; dann ist nichts gespeichert. Ok trägt die Id des Steckbriefs.
let saveFactsheetWith
    (connect: unit -> SqliteConnection)
    (newId: unit -> Guid)
    (now: DateTime)
    (save: FactsheetSave)
    : Async<Result<Guid, string list>> =
    async {
        match! loadWith connect with
        | Error e -> return Error [ e ]
        | Ok list ->
            match! QueryHandlers.loadPersonsWith connect with
            | Error e -> return Error [ e ]
            | Ok persons ->
                let knownPersons = persons |> List.map (fun p -> p.Id) |> Set.ofList
                match Server.Validation.validateFactsheet (QueryHandlers.anchorCategoryIds list) knownPersons save with
                | Error errors -> return Error errors
                | Ok valid ->
                    return!
                        writeWith connect "Steckbrief speichern" (fun conn ->
                            match valid.Id with
                            | None ->
                                let id = newId ()
                                Persistence.insertFactsheetOn conn id valid now
                                Ok id
                            | Some id ->
                                if Persistence.updateFactsheetOn conn id valid now then Ok id
                                else Error [ FactsheetUnknownText ])
                            [ FactsheetsNotSavedText ]
    }

/// Löscht einen Steckbrief. Ein unbekannter ist ein Fehler.
let deleteFactsheetWith (connect: unit -> SqliteConnection) (id: Guid) : Async<Result<unit, string>> =
    writeWith connect "Steckbrief löschen" (fun conn ->
        if Persistence.deleteFactsheetOn conn id then Ok () else Error FactsheetUnknownText)
        FactsheetsNotSavedText

/// Legt eine Person am Ende der Reihenfolge an. Der Name ist ohne Rand 1 bis 80 Zeichen und eindeutig.
let addPersonWith (connect: unit -> SqliteConnection) (newId: unit -> Guid) (name: string) : Async<Result<Guid, string list>> =
    writeWith connect "Person anlegen" (fun conn ->
        let others = Persistence.loadPersonsOn conn |> List.map (fun p -> p.Name)
        match Server.Validation.validatePersonName others name with
        | Error errors -> Error errors
        | Ok valid ->
            let id = newId ()
            Persistence.insertPersonOn conn id valid
            Ok id)
        [ FactsheetsNotSavedText ]

/// Benennt eine Person um. Unbekannte Person und ungültiger Name kommen gemeinsam zurück.
let renamePersonWith (connect: unit -> SqliteConnection) (rename: PersonRename) : Async<Result<unit, string list>> =
    writeWith connect "Person umbenennen" (fun conn ->
        let persons = Persistence.loadPersonsOn conn
        let known = persons |> List.exists (fun p -> p.Id = rename.Id)
        let others = persons |> List.filter (fun p -> p.Id <> rename.Id) |> List.map (fun p -> p.Name)
        let unknown = if known then [] else [ Server.Validation.FactsheetPersonUnknownText ]
        match Server.Validation.validatePersonName others rename.Name with
        | Ok valid when known ->
            Persistence.renamePersonOn conn rename.Id valid |> ignore
            Ok ()
        | Ok _ -> Error unknown
        | Error errors -> Error (unknown @ errors))
        [ FactsheetsNotSavedText ]

/// Löscht eine Person. Zeigt noch ein Steckbrief auf sie, lehnt BB mit der Zahl der Steckbriefe ab.
let removePersonWith (connect: unit -> SqliteConnection) (id: Guid) : Async<Result<unit, string>> =
    writeWith connect "Person löschen" (fun conn ->
        match Persistence.countFactsheetsOfPersonOn conn id with
        | 0 ->
            if Persistence.deletePersonOn conn id then Ok () else Error Server.Validation.FactsheetPersonUnknownText
        | count -> Error (personInUseText count))
        FactsheetsNotSavedText
