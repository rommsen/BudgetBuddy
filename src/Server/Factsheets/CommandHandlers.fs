/// Steckbriefe und Personen anlegen, bearbeiten und löschen (Context `factsheets`, ADR 0116, factsheets-bzan0), dazu
/// Kategorien als „Keiner nötig“ markieren und zurückholen (factsheets-aa7y2). Zustand, kein Ereignis (ADR 0083):
/// Jeder Befehl schreibt nur in `factsheets`, `factsheet_persons` oder `factsheet_not_needed`, nie in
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

/// Steckbrief anlegen (`NewFactsheet` mit der Id aus dem Client, gibt es sie schon, wird ersetzt) oder als Ganzes
/// ersetzen (`ExistingFactsheet`, unbekannt ist ein Fehler). Prüft gegen BBs Kategorienliste und die Personen und
/// meldet alle Fehler auf einmal; dann ist nichts gespeichert. Personen lesen und Schreiben laufen auf einer Verbindung
/// in einer Transaktion, damit keine gerade gelöschte Person durchrutscht. In derselben Transaktion entfällt die
/// Markierung „Keiner nötig“ der Kategorie (factsheets-aa7y2). Ok trägt die Id des Steckbriefs.
let saveFactsheetWith
    (connect: unit -> SqliteConnection)
    (now: DateTime)
    (save: FactsheetSave)
    : Async<Result<Guid, string list>> =
    async {
        match! loadWith connect with
        | Error e -> return Error [ e ]
        | Ok list ->
            let listed = QueryHandlers.listedCategoryIds list
            let anchors = QueryHandlers.anchorCategoryIds list
            return!
                writeWith connect "Steckbrief speichern" (fun conn ->
                    if conn.State <> Data.ConnectionState.Open then conn.Open()
                    use tx = conn.BeginTransaction()
                    let knownPersons = Persistence.personIdsOn conn tx
                    match Server.Validation.validateFactsheet listed anchors knownPersons save with
                    | Error errors -> Error errors
                    | Ok valid ->
                        let written =
                            match valid.Target with
                            | NewFactsheet id ->
                                // Gibt es die Id schon, ging die erste Antwort verloren: ersetzen statt doppelt anlegen,
                                // der Zeitpunkt der Anlage bleibt (factsheets-grmc9).
                                if not (Persistence.updateFactsheetOn conn tx id valid now) then
                                    Persistence.insertFactsheetOn conn tx id valid now
                                Ok id
                            | ExistingFactsheet id ->
                                if Persistence.updateFactsheetOn conn tx id valid now then Ok id
                                else Error [ FactsheetUnknownText ]
                        if Result.isOk written then
                            Persistence.unmarkNoFactsheetNeededOn conn tx valid.CategoryId
                            tx.Commit()
                        written)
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
        let others = persons |> List.filter (fun p -> p.Id <> rename.Id) |> List.map (fun p -> p.Name)
        match Server.Validation.validatePersonName others rename.Name with
        | Ok valid ->
            if Persistence.renamePersonOn conn rename.Id valid then Ok ()
            else Error [ Shared.Factsheets.FactsheetPersonUnknownText ]
        | Error errors ->
            let known = persons |> List.exists (fun p -> p.Id = rename.Id)
            Error ((if known then [] else [ Shared.Factsheets.FactsheetPersonUnknownText ]) @ errors))
        [ FactsheetsNotSavedText ]

/// Löscht eine Person. Zeigt noch ein Steckbrief auf sie, lehnt BB mit der Zahl der Steckbriefe ab. Prüfen und Löschen
/// sind eine Anweisung; nur wenn nichts gelöscht wurde, liest BB die Zahl für die Meldung.
let removePersonWith (connect: unit -> SqliteConnection) (id: Guid) : Async<Result<unit, string>> =
    writeWith connect "Person löschen" (fun conn ->
        if Persistence.deleteUnusedPersonOn conn id then Ok ()
        else
            match Persistence.countFactsheetsOfPersonOn conn id with
            | 0 -> Error Shared.Factsheets.FactsheetPersonUnknownText
            | count -> Error (personInUseText count))
        FactsheetsNotSavedText

/// Markiert eine Kategorie als „Keiner nötig“ (factsheets-aa7y2). Nur an einer Kategorie, an die ein Steckbrief dürfte
/// (`anchorCategoryIds`); unbekannte und nicht anheftbare lehnt BB mit konkreter Meldung ab. Zweimal markieren ist Ok.
let markNoFactsheetNeededWith
    (connect: unit -> SqliteConnection)
    (now: DateTime)
    (categoryId: Guid)
    : Async<Result<unit, string list>> =
    async {
        match! loadWith connect with
        | Error e -> return Error [ e ]
        | Ok list ->
            match Server.Validation.validateNoFactsheetNeeded (QueryHandlers.listedCategoryIds list) (QueryHandlers.anchorCategoryIds list) categoryId with
            | Error errors -> return Error errors
            | Ok valid ->
                return!
                    writeWith connect "Keiner nötig markieren" (fun conn ->
                        Persistence.markNoFactsheetNeededOn conn valid now
                        Ok ())
                        [ FactsheetsNotSavedText ]
    }

/// Hebt die Markierung „Keiner nötig“ auf (factsheets-aa7y2). Ohne Markierung, auch bei unbekannter Kategorie, Ok.
let unmarkNoFactsheetNeededWith (connect: unit -> SqliteConnection) (categoryId: Guid) : Async<Result<unit, string>> =
    writeWith connect "Keiner nötig aufheben" (fun conn ->
        Persistence.unmarkNoFactsheetNeededOn conn null categoryId
        Ok ())
        FactsheetsNotSavedText
