module LedgerLenaFlagTests

// Lena fragen (ledger-xfjcp, ADR 0056 mit Nachtrag zur Baseline):
//
//  * Ereignisse: Codec, Namen, Schema-Version;
//  * Befehle gegen In-Memory-SQLite (Gruppe `TestGroups.InMemoryDb`, Schema-Init je Testfall), seit ledger-cmd1j
//    ohne Rückschreibung nach YNAB (ADR 0119);
//  * Abfragen: Filter `OnlyAskLena`, Zähler `AskLenaCount`, Historie;
//  * die Einstellung `lena_flag_color`;
//  * PUT an YNAB gegen einen Fake-`HttpMessageHandler`.

open System
open System.Net
open System.Net.Http

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Persistence
open Ledger.CommandHandlers
open Ledger.QueryHandlers
open Server.YnabClient

let private eur (amount: decimal) = { Amount = amount; Currency = "EUR" }
let private at = DateTime(2026, 10, 25, 10, 0, 0, DateTimeKind.Utc)

let private eventOn (entryId: EntryId) (actor: Actor) (body: LedgerEventBody) : LedgerEvent =
    { EntryId = entryId; OccurredAt = at; Actor = actor; Body = body }

let private freshAccount () = LedgerAccountId (Guid.NewGuid())

/// Eine mit YNAB verknüpfte Buchung mit gegebenem Flag, Datum und Prüfstand.
let private seedFlagged
    (account: LedgerAccountId)
    (date: DateTime)
    (approved: bool)
    (flagColor: string option)
    (flagName: string option)
    : EntryId * string =
    let entryId = newEntryId ()
    let ynabId = $"ynab-xfjcp-{Guid.NewGuid()}"
    let payload : EntryObservedInYnabPayload = {
        AccountId = account
        YnabTransactionId = ynabId
        ImportId = None
        Date = date
        Amount = eur -12.00m
        Payee = Some "Rewe xfjcp"
        Memo = None
        Category = None
        Splits = []
        Cleared = Cleared
        TransferAccountId = None
        TransferYnabTransactionId = None
        Approved = approved
        FlagColor = flagColor
        FlagName = flagName
    }
    appendAndApply [ eventOn entryId YnabMirror (EntryObservedInYnab payload) ] |> Async.RunSynchronously
    entryId, ynabId

let private seedLinked (account: LedgerAccountId) (flagColor: string option) (flagName: string option) =
    seedFlagged account (DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc)) true flagColor flagName

let private seedUnlinked (account: LedgerAccountId) : EntryId =
    let entryId = newEntryId ()
    appendAndApply [
        eventOn entryId QuickAdd (
            CashExpenseAdded {
                AccountId = account
                Date = DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc)
                Amount = eur -3.00m
                Payee = Some "Kiosk xfjcp"
                Memo = None
                Category = None
                Cleared = Uncleared
                Approved = false
                ImportId = None
            }
        )
    ]
    |> Async.RunSynchronously
    entryId

let private entryOf (entryId: EntryId) : Entry = loadEntry entryId |> Async.RunSynchronously |> Option.get

let private eventsOf (entryId: EntryId) = loadEventsForEntry entryId |> Async.RunSynchronously

let private eventTypesOf (entryId: EntryId) : string list = eventsOf entryId |> List.map (fun r -> r.EventType)

let private unwrap (r: Result<'a, string>) : 'a =
    match r with
    | Ok v -> v
    | Error e -> failtest $"Befehl sollte gelingen, war: {e}"

let private purple = Some "purple"

let private assign (color: string option) (entryId: EntryId) =
    setLenaFlag at color entryId AssignLena |> Async.RunSynchronously

let private withdraw (entryId: EntryId) =
    setLenaFlag at purple entryId WithdrawLena |> Async.RunSynchronously

let private none : FlagState = { Color = None; Name = None }

// ============================================
// Ereignisse
// ============================================

let private changedBody : LedgerEventBody =
    EntryFlagChangedInBb {
        OldFlagColor = Some "orange"
        OldFlagName = Some "Markiert"
        NewFlagColor = purple
        NewFlagName = Some "Lena"
    }

let private failedBody : LedgerEventBody =
    EntryFlagWriteBackFailed { Reason = "Verbindung weg"; BaselineFlagColor = Some "orange"; BaselineFlagName = None }

[<Tests>]
let flagEventTests =
    testList "Lena fragen: Ereignisse" [

        testCase "Rundreise des Codecs, Namen und Schema-Version 1 für alle drei Typen" <| fun () ->
            for body, name in
                [ changedBody, "EntryFlagChangedInBb"
                  failedBody, "EntryFlagWriteBackFailed"
                  EntryFlagWrittenBackToYnab, "EntryFlagWrittenBackToYnab" ] do
                Expect.equal (eventTypeName body) name "Typname"
                Expect.equal (schemaVersion body) 1 $"Version von {name}"
                Expect.equal (decodePayload noYnabAccountResolution name 1 (encodePayload body)) (Ok body) $"Rundreise {name}"

        testCase "leere Werte laufen heil durch den Codec (kein Flag als Alt und Neu, keine Baseline)" <| fun () ->
            let empty =
                EntryFlagChangedInBb { OldFlagColor = None; OldFlagName = None; NewFlagColor = None; NewFlagName = None }
            Expect.equal (decodePayload noYnabAccountResolution "EntryFlagChangedInBb" 1 (encodePayload empty)) (Ok empty) "Rundreise leer"
            let noBaseline =
                EntryFlagWriteBackFailed { Reason = "x"; BaselineFlagColor = None; BaselineFlagName = None }
            Expect.equal (decodePayload noYnabAccountResolution "EntryFlagWriteBackFailed" 1 (encodePayload noBaseline)) (Ok noBaseline) "Rundreise ohne Baseline"

        testCase "eine unbekannte Version bleibt ein Fehler, nie ein Rateversuch" <| fun () ->
            match decodePayload noYnabAccountResolution "EntryFlagChangedInBb" 2 "{}" with
            | Error _ -> ()
            | Ok _ -> failtest "Version 2 gibt es nicht"
    ]

// ============================================
// Befehle
// ============================================

[<Tests>]
let flagCommandTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            body ())

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    // Dazu: die Einstellung `lena_flag_color` gilt für die ganze Datenbank.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Lena fragen: Befehle (ADR 0056)" [

        testCase "Zuweisen ohne Flag: ein Ereignis mit Alt = keins, Neu = Farbe und Name Lena" <| fun () ->
            let account = freshAccount ()
            let entryId, _ = seedLinked account None None
            let outcome = assign purple entryId |> unwrap

            Expect.equal outcome.Change FlagChanged "geändert"
            Expect.equal outcome.WriteBack FlagNotSent "nicht gesendet"
            Expect.equal outcome.Previous none "Vorzustand: kein Flag"
            Expect.equal (eventTypesOf entryId) [ "EntryObservedInYnab"; "EntryFlagChangedInBb" ] "ein Ereignis"
            match (eventsOf entryId |> List.last).Event with
            | { Actor = UserInBb; Body = EntryFlagChangedInBb p } ->
                Expect.equal (p.OldFlagColor, p.OldFlagName) (None, None) "Alt"
                Expect.equal (p.NewFlagColor, p.NewFlagName) (purple, Some "Lena") "Neu"
            | other -> failtest $"erwartet EntryFlagChangedInBb von UserInBb, war {other}"
            let entry = entryOf entryId
            Expect.equal (entry.FlagColor, entry.FlagName) (purple, Some "Lena") "Zustand"
            Expect.equal (ReadModel.flagOf entry.FlagColor entry.FlagName) AskLena "gedeutet als Rückfrage Lena"

        testCase "Zuweisen auf einer Rückfrage Lena und Zurücknehmen ohne Flag: NoChange, kein Ereignis" <| fun () ->
            let account = freshAccount ()
            let lena, _ = seedLinked account purple (Some "Lena")
            let plain, _ = seedLinked account None None

            let again = assign purple lena |> unwrap
            Expect.equal (again.Change, again.WriteBack) (FlagUnchanged, FlagNotSent) "Zuweisen ist idempotent"
            let nothing = withdraw plain |> unwrap
            Expect.equal (nothing.Change, nothing.WriteBack) (FlagUnchanged, FlagNotSent) "Zurücknehmen ist idempotent"

            Expect.equal (eventTypesOf lena) [ "EntryObservedInYnab" ] "kein Ereignis auf der Lena-Buchung"
            Expect.equal (eventTypesOf plain) [ "EntryObservedInYnab" ] "kein Ereignis auf der flaglosen Buchung"

        testCase "Zuweisen erkennt Lena am Namen: getrimmt und ohne Groß-/Kleinschreibung" <| fun () ->
            let account = freshAccount ()
            let entryId, _ = seedLinked account (Some "blue") (Some "  lENA ")
            let outcome = assign purple entryId |> unwrap
            Expect.equal outcome.Change FlagUnchanged "schon Rückfrage Lena"
            Expect.equal (eventTypesOf entryId) [ "EntryObservedInYnab" ] "kein Ereignis"

        testCase "Zurücknehmen schreibt kein Flag; ein anderes Flag bleibt dabei stehen" <| fun () ->
            let account = freshAccount ()
            let lena, _ = seedLinked account purple (Some "Lena")
            let marked, _ = seedLinked account (Some "orange") (Some "Markiert")

            let outcome = withdraw lena |> unwrap
            Expect.equal outcome.Change FlagChanged "zurückgenommen"
            Expect.equal outcome.Previous { Color = purple; Name = Some "Lena" } "Vorzustand für Rückgängig"
            Expect.equal ((entryOf lena).FlagColor, (entryOf lena).FlagName) (None, None) "Zustand ohne Flag"

            let untouched = withdraw marked |> unwrap
            Expect.equal untouched.Change FlagUnchanged "Markiert ist keine Rückfrage Lena"
            Expect.equal (entryOf marked).FlagColor (Some "orange") "das andere Flag bleibt"

        testCase "Zuweisen überschreibt ein anderes Flag, Rückgängig stellt Farbe und Name wieder her" <| fun () ->
            let account = freshAccount ()
            let entryId, _ = seedLinked account (Some "orange") (Some "Markiert")

            let outcome = assign purple entryId |> unwrap
            Expect.equal outcome.Previous { Color = Some "orange"; Name = Some "Markiert" } "Vorzustand aus der Antwort"
            Expect.equal (entryOf entryId).FlagName (Some "Lena") "überschrieben"

            let restored = restoreFlag at entryId outcome.Previous |> Async.RunSynchronously |> unwrap
            Expect.equal restored.Change FlagChanged "zurückgesetzt"
            let entry = entryOf entryId
            Expect.equal (entry.FlagColor, entry.FlagName) (Some "orange", Some "Markiert") "Farbe und Name wie vorher"

        testCase "ohne gesetzte Farbe lehnt der Befehl ab, es entsteht kein Ereignis" <| fun () ->
            let account = freshAccount ()
            let entryId, _ = seedLinked account None None
            Expect.equal (assign None entryId) (Error lenaColorMissingReason) "ohne Farbe"
            Expect.equal (assign (Some "pink") entryId) (Error lenaColorMissingReason) "keine YNAB-Farbe"
            Expect.equal (eventTypesOf entryId) [ "EntryObservedInYnab" ] "kein Ereignis"

        testCase "eine in YNAB gelöschte oder unbekannte Buchung wird abgelehnt" <| fun () ->
            let account = freshAccount ()
            let deleted, _ = seedLinked account None None
            appendAndApply [ eventOn deleted YnabMirror EntryDeletionObservedInYnab ] |> Async.RunSynchronously
            match assign purple deleted with
            | Error message -> Expect.stringContains message "gelöscht" "Grund"
            | Ok _ -> failtest "gelöschte Buchung muss abgelehnt werden"
            Expect.equal (eventTypesOf deleted) [ "EntryObservedInYnab"; "EntryDeletionObservedInYnab" ] "kein Flag-Ereignis"
            Expect.equal (assign purple (newEntryId ())) (Error "Buchung nicht gefunden") "unbekannt"

        // ledger-p4n7c (ADR 0112 Punkt 3): es schreibt nur BB, auch auf einer nicht verknüpften Buchung entsteht kein
        // Fehlschlag „nicht verknüpft“.
        testCase "Lena fragen und Rückgängig schreiben verknüpft und nicht verknüpft nur EntryFlagChangedInBb, FlagNotSent" <| fun () ->
            let account = freshAccount ()
            let linked, _ = seedLinked account None None
            let unlinked = seedUnlinked account
            for entryId in [ linked; unlinked ] do
                let before = eventTypesOf entryId
                let outcome = setLenaFlag at purple entryId AssignLena |> Async.RunSynchronously |> unwrap
                Expect.equal outcome.Change FlagChanged "geändert"
                Expect.equal outcome.WriteBack FlagNotSent "nicht gesendet"
                let restored = restoreFlag at entryId outcome.Previous |> Async.RunSynchronously |> unwrap
                Expect.equal restored.Change FlagChanged "zurückgenommen"
                Expect.equal restored.WriteBack FlagNotSent "nicht gesendet (Rückgängig)"
                Expect.equal
                    (eventTypesOf entryId)
                    (before @ [ "EntryFlagChangedInBb"; "EntryFlagChangedInBb" ])
                    "nur die Entscheidungs-Ereignisse"
                Expect.isNone (entryOf entryId).FlagWriteBackFailure "kein Fehlschlag"
    ]

// ============================================
// Schreib-Sperre (ADR 0055 Punkt 6, ledger-kfd5m)
// ============================================
//
// ledger-kfd5m: die Sperre an `changeFlag` (über `setLenaFlag`) war ungetestet. Ohne Sperre sähe ein Lauf zwischen
// Ereignis und PUT das alte Flag in YNAB als Änderung und nähme "Lena fragen" zurück.

[<Tests>]
let flagWriteGuardTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            body ())

    let waitsForWriteGuard (entryId: EntryId) (command: Async<'a>) : 'a =
        let before = eventTypesOf entryId
        LedgerWriteGuardProbe.commandWaitsForWriteGuard
            (fun () -> Expect.equal (eventTypesOf entryId) before "noch kein Ereignis während der Sperre")
            command

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    // Dazu: die Einstellung `lena_flag_color` gilt für die ganze Datenbank.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Lena fragen: Schreib-Sperre" [

        testCase "Lena fragen während die Schreib-Sperre gehalten ist schreibt erst nach der Freigabe" <| fun () ->
            let entryId, _ = seedLinked (freshAccount ()) None None
            waitsForWriteGuard entryId (setLenaFlag at purple entryId AssignLena) |> unwrap |> ignore
            Expect.equal (eventTypesOf entryId |> List.length) 2 "ein neues Ereignis erst nach der Freigabe"
    ]


// ============================================
// Abfragen: Filter, Zähler, Historie
// ============================================

let private pageQueryOn (account: LedgerAccountId) : LedgerEntryPageQuery =
    let (LedgerAccountId id) = account
    {
        AccountId = Some id
        Page = 0
        PageSize = 100
        LocallyRemoved = 0
        IncludeDeleted = false
        OnlyNeedsReview = false
        OnlyAskLena = false
        WithoutCategory = false
        CategoryIds = []
        DateFrom = None
        DateTo = None
        Search = None
        AmountMin = None
        AmountMax = None
        AmountDirection = AllDirections
        Sort = LedgerSort.defaultSort
    }

let private idsOf (page: LedgerEntryPage) : Set<Guid> = page.Entries |> List.map (fun e -> e.Id) |> Set.ofList

let private guidOf (EntryId id) = id

[<Tests>]
let flagQueryTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            body ())

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    // Dazu: die Einstellung `lena_flag_color` gilt für die ganze Datenbank.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Lena fragen: Filter, Zähler und Historie" [

        testCase "OnlyAskLena liefert nur Buchungen mit Flag-Name Lena (getrimmt, ohne Groß-/Kleinschreibung)" <| fun () ->
            let account = freshAccount ()
            let lena, _ = seedLinked account purple (Some "Lena")
            let spaced, _ = seedLinked account (Some "blue") (Some "  lena ")
            let marked, _ = seedLinked account (Some "orange") (Some "Markiert")
            let colorOnly, _ = seedLinked account purple None
            let plain, _ = seedLinked account None None

            let all = getLedgerEntriesPage (pageQueryOn account) |> Async.RunSynchronously
            Expect.equal (Set.count (idsOf all)) 5 "ohne Chip alle fünf"

            let page = getLedgerEntriesPage { pageQueryOn account with OnlyAskLena = true } |> Async.RunSynchronously
            Expect.equal (idsOf page) (set [ guidOf lena; guidOf spaced ]) "nur Name Lena"
            Expect.equal page.TotalCount 2 "Trefferzahl"
            Expect.isFalse (idsOf page |> Set.contains (guidOf marked)) "anderes Flag zählt nicht"
            Expect.isFalse (idsOf page |> Set.contains (guidOf colorOnly)) "nur Farbe zählt nicht"
            Expect.isFalse (idsOf page |> Set.contains (guidOf plain)) "ohne Flag zählt nicht"

        testCase "AskLenaCount zählt unabhängig vom Chip, nur im Konto und ohne gelöschte" <| fun () ->
            let account = freshAccount ()
            let other = freshAccount ()
            seedLinked account purple (Some "Lena") |> ignore
            seedLinked account purple (Some "Lena") |> ignore
            seedLinked other purple (Some "Lena") |> ignore
            let deleted, _ = seedLinked account purple (Some "Lena")
            appendAndApply [ eventOn deleted YnabMirror EntryDeletionObservedInYnab ] |> Async.RunSynchronously

            let without = getLedgerEntriesPage (pageQueryOn account) |> Async.RunSynchronously
            let withChip = getLedgerEntriesPage { pageQueryOn account with OnlyAskLena = true } |> Async.RunSynchronously
            Expect.equal without.AskLenaCount 2 "zwei im Konto, gelöschte nicht gezählt"
            Expect.equal withChip.AskLenaCount 2 "unabhängig vom Chip"

        testCase "Und-Verknüpfung: OnlyAskLena mit Zu prüfen und mit dem Konto" <| fun () ->
            let account = freshAccount ()
            let other = freshAccount ()
            let date = DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc)
            let reviewLena, _ = seedFlagged account date false purple (Some "Lena")
            seedFlagged account date true purple (Some "Lena") |> ignore
            seedFlagged account date false (Some "orange") (Some "Markiert") |> ignore
            let otherAccountLena, _ = seedFlagged other date false purple (Some "Lena")

            let page = getLedgerEntriesPage { pageQueryOn account with OnlyAskLena = true; OnlyNeedsReview = true } |> Async.RunSynchronously
            Expect.equal (idsOf page) (set [ guidOf reviewLena ]) "Lena und zu prüfen"
            Expect.isFalse (idsOf page |> Set.contains (guidOf otherAccountLena)) "anderes Konto bleibt draußen"

        testCase "die Payee-Vorschläge gehen mit dem Chip durch denselben Filter" <| fun () ->
            let account = freshAccount ()
            let lena, _ = seedLinked account purple (Some "Lena")
            seedLinked account None None |> ignore
            let (LedgerAccountId raw) = account
            let query : LedgerPayeeSuggestionQuery = {
                AccountId = Some raw
                IncludeDeleted = false
                OnlyNeedsReview = false
                OnlyAskLena = true
                WithoutCategory = false
                CategoryIds = []
                DateFrom = None
                DateTo = None
                Search = None
                AmountMin = None
                AmountMax = None
                AmountDirection = AllDirections
            }
            let suggestions = getLedgerPayeeSuggestions query |> Async.RunSynchronously
            Expect.equal (suggestions |> List.map (fun s -> s.Count)) [ 1 ] "nur die Lena-Buchung zählt"
            ignore lena

        testCase "Historie: Lena gefragt, Rückfrage Lena zurückgenommen, Flag in BB geändert, Herkunft In BB geändert" <| fun () ->
            let account = freshAccount ()
            let entryId, _ = seedLinked account None None
            assign purple entryId |> unwrap |> ignore
            withdraw entryId |> unwrap |> ignore
            // Rückgängig auf ein anderes Flag als Vorzustand.
            restoreFlag at entryId { Color = Some "orange"; Name = Some "Markiert" } |> Async.RunSynchronously |> unwrap |> ignore
            assign purple entryId |> unwrap |> ignore
            // Alte Ereignisse der Rückschreibung (bis ledger-cmd1j) bleiben in der Historie lesbar.
            appendAndApply [
                eventOn entryId UserInBb (EntryFlagWriteBackFailed { Reason = "weg"; BaselineFlagColor = None; BaselineFlagName = None })
                eventOn entryId UserInBb EntryFlagWrittenBackToYnab
            ]
            |> Async.RunSynchronously

            let lines = getEntryHistory (guidOf entryId) |> Async.RunSynchronously |> List.map (fun l -> l.Description)
            Expect.equal
                (lines |> List.skip 1 |> List.map (fun d -> if d.StartsWith "Flag nicht in YNAB" then "Flag nicht in YNAB" else d))
                [ "Lena gefragt"
                  "Rückfrage Lena zurückgenommen"
                  "Flag in BB geändert"
                  "Lena gefragt"
                  "Flag nicht in YNAB"
                  "Flag in YNAB angekommen" ]
                "Sätze der Historie"
            let changed = getEntryHistory (guidOf entryId) |> Async.RunSynchronously |> List.item 1
            Expect.equal changed.Origin DecidedInBb "Herkunft"

        testCase "eine Beobachtung aus YNAB nach der Änderung erscheint als eigene Zeile" <| fun () ->
            let account = freshAccount ()
            let entryId, _ = seedLinked account None None
            assign purple entryId |> unwrap |> ignore

            let entry = entryOf entryId
            // Eine Beobachtung, wie der Spiegel sie bis ledger-wy10y schrieb: sie bleibt in der Historie lesbar.
            appendAndApply [
                eventOn entryId YnabMirror (
                    EntryFlagChangeObservedInYnab {
                        OldFlagColor = entry.FlagColor; OldFlagName = entry.FlagName
                        NewFlagColor = Some "blue"; NewFlagName = Some "Anders" })
            ]
            |> Async.RunSynchronously
            let lines = getEntryHistory (guidOf entryId) |> Async.RunSynchronously |> List.map (fun l -> l.Description)
            Expect.equal (lines |> List.skip 1) [ "Lena gefragt"; "Flag in YNAB gesetzt" ] "BB-Änderung und danach die Beobachtung"
    ]

// ============================================
// Einstellung lena_flag_color
// ============================================

[<Tests>]
let lenaSettingTests =
    let testCase name body =
        testCase name (fun () ->
            global.Persistence.initializeDatabase ()
            initializeLedgerSchema ()
            // Die Einstellung und alle Flag-Buchungen früherer Fälle weg: der Vorschlag liest den Spiegel.
            saveLenaFlagColor None |> Async.RunSynchronously |> ignore
            // Das Log in `events` ist append-only (ADR 0083): statt Log und Zustand zu leeren,
            // nimmt ein Ereignis jeder Lena-Buchung früherer Fälle das Flag. So stimmen Log und
            // Zustand für den Replay anderer Tests weiter überein.
            let lenaFlagged =
                use conn = global.Persistence.getConnection ()
                if conn.State <> System.Data.ConnectionState.Open then conn.Open()
                use cmd =
                    new Microsoft.Data.Sqlite.SqliteCommand(
                        "SELECT id, flag_color, flag_name FROM ledger_entries WHERE flag_name IS NOT NULL",
                        conn
                    )
                use reader = cmd.ExecuteReader()
                [
                    while reader.Read() do
                        let color = if reader.IsDBNull 1 then None else Some (reader.GetString 1)
                        let name = Some (reader.GetString 2)
                        if isLenaFlagName name then
                            yield EntryId (Guid.Parse (reader.GetString 0)), color, name
                ]
            appendAndApply [
                for entryId, color, name in lenaFlagged ->
                    eventOn entryId UserInBb (
                        EntryFlagChangedInBb {
                            OldFlagColor = color
                            OldFlagName = name
                            NewFlagColor = None
                            NewFlagName = None
                        })
            ]
            |> Async.RunSynchronously
            body ())

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    // Dazu: die Einstellung `lena_flag_color` gilt für die ganze Datenbank.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Lena fragen: Einstellung (ADR 0056, Punkt 1)" [

        testCase "die Farbe wird gespeichert und gelesen, None löscht sie" <| fun () ->
            Expect.equal (getLenaFlagSettings () |> Async.RunSynchronously).SavedColor None "anfangs keine"
            Expect.equal (saveLenaFlagColor purple |> Async.RunSynchronously) (Ok ()) "speichern"
            Expect.equal (getLenaFlagSettings () |> Async.RunSynchronously).SavedColor purple "gelesen"
            Expect.equal (saveLenaFlagColor None |> Async.RunSynchronously) (Ok ()) "löschen"
            Expect.equal (getLenaFlagSettings () |> Async.RunSynchronously).SavedColor None "wieder keine"

        testCase "nur die sechs YNAB-Farben werden gespeichert" <| fun () ->
            match saveLenaFlagColor (Some "pink") |> Async.RunSynchronously with
            | Error message -> Expect.stringContains message "pink" "nennt die Farbe"
            | Ok () -> failtest "pink ist keine YNAB-Farbe"
            Expect.equal (getLenaFlagSettings () |> Async.RunSynchronously).SavedColor None "nichts gespeichert"
            for color in ynabFlagColors do
                Expect.equal (saveLenaFlagColor (Some color) |> Async.RunSynchronously) (Ok ()) $"{color} ist erlaubt"

        testCase "die Vorbelegung nimmt die Farbe der jüngsten Buchung mit Flag-Name Lena" <| fun () ->
            let account = freshAccount ()
            let old = DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc)
            let recent = DateTime(2026, 10, 10, 0, 0, 0, DateTimeKind.Utc)
            let newest = DateTime(2026, 10, 20, 0, 0, 0, DateTimeKind.Utc)
            seedFlagged account old true (Some "red") (Some "Lena") |> ignore
            seedFlagged account recent true (Some "blue") (Some "lena") |> ignore
            // Jünger, aber kein Lena-Flag: zählt nicht.
            seedFlagged account newest true (Some "green") (Some "Markiert") |> ignore
            let settings = getLenaFlagSettings () |> Async.RunSynchronously
            Expect.equal settings.SuggestedColor (Some "blue") "jüngste Lena-Buchung"
            Expect.equal settings.SavedColor None "Vorschlag ist nicht gespeichert"

        testCase "ohne Lena-Buchung gibt es keinen Vorschlag" <| fun () ->
            let account = freshAccount ()
            seedLinked account (Some "green") (Some "Markiert") |> ignore
            Expect.equal (getLenaFlagSettings () |> Async.RunSynchronously).SuggestedColor None "kein Vorschlag"

        testCase "gespeicherte Farbe und Vorschlag stehen nebeneinander" <| fun () ->
            let account = freshAccount ()
            seedLinked account (Some "blue") (Some "Lena") |> ignore
            saveLenaFlagColor purple |> Async.RunSynchronously |> ignore
            let settings = getLenaFlagSettings () |> Async.RunSynchronously
            Expect.equal (settings.SavedColor, settings.SuggestedColor) (purple, Some "blue") "beide"
    ]

// ============================================
// PUT an YNAB (Fake-Handler, kein echter Aufruf)
// ============================================

type private FakeHandler(status: HttpStatusCode, responseBody: string) =
    inherit HttpMessageHandler()
    member val Method : HttpMethod = null with get, set
    member val Url : string = "" with get, set
    member val Body : string = "" with get, set
    override this.SendAsync(request: HttpRequestMessage, _ct: Threading.CancellationToken) =
        task {
            this.Method <- request.Method
            this.Url <- request.RequestUri.ToString()
            let! body = request.Content.ReadAsStringAsync()
            this.Body <- body
            return new HttpResponseMessage(status, Content = new StringContent(responseBody))
        }

let private sendWith (status: HttpStatusCode) (color: string option) =
    let handler = new FakeHandler(status, "{}")
    use client = new HttpClient(handler)
    let result = sendFlag client (YnabBudgetId "budget-1") "tx-1" color |> Async.RunSynchronously
    handler, result

[<Tests>]
let flagYnabClientTests =
    let keysOf (body: string) =
        match Thoth.Json.Net.Decode.fromString (Thoth.Json.Net.Decode.field "transaction" (Thoth.Json.Net.Decode.keyValuePairs Thoth.Json.Net.Decode.value)) body with
        | Ok pairs -> pairs |> List.map fst
        | Error e -> failtest e

    testList "YnabClient Flag (Fake-Handler)" [

        testCase "Body trägt nur flag_color, mit der Farbe als Text" <| fun () ->
            let body = buildFlagBody purple
            Expect.equal (keysOf body) [ "flag_color" ] "nur flag_color"
            let value = Thoth.Json.Net.Decode.fromString (Thoth.Json.Net.Decode.at [ "transaction"; "flag_color" ] Thoth.Json.Net.Decode.string) body
            Expect.equal value (Ok "purple") "purple"
            for forbidden in [ "flag_name"; "approved"; "cleared" ] do
                Expect.isFalse (body.Contains forbidden) $"kein {forbidden} im Body"

        testCase "ohne Flag geht flag_color als null hinaus" <| fun () ->
            let body = buildFlagBody None
            Expect.stringContains body "\"flag_color\": null" "wörtlich null"
            Expect.equal (keysOf body) [ "flag_color" ] "nur flag_color"

        testCase "Methode, Pfad und Body stimmen" <| fun () ->
            let handler, result = sendWith HttpStatusCode.OK purple
            Expect.equal result (Ok ()) "200 ist Erfolg"
            Expect.equal handler.Method HttpMethod.Put "einzelne Buchung ändern ist PUT"
            Expect.stringEnds handler.Url "/budgets/budget-1/transactions/tx-1" "Pfad"
            Expect.stringContains handler.Body "purple" "Body"

        testCase "Fehlerzuordnung 400, 401, 404, 429 wie sendReviewMark" <| fun () ->
            let result status = sendWith status None |> snd
            match result HttpStatusCode.BadRequest with
            | Error (YnabError.InvalidResponse _) -> ()
            | other -> failtest $"400: {other}"
            match result HttpStatusCode.Unauthorized with
            | Error (YnabError.Unauthorized _) -> ()
            | other -> failtest $"401: {other}"
            match result HttpStatusCode.NotFound with
            | Error (YnabError.InvalidResponse msg) -> Expect.stringContains msg "not found" "404"
            | other -> failtest $"404: {other}"
            match result (enum<HttpStatusCode> 429) with
            | Error (YnabError.RateLimitExceeded _) -> ()
            | other -> failtest $"429: {other}"

        testCase "eine Ausnahme im Handler wird zum Netzfehler" <| fun () ->
            let handler =
                { new HttpMessageHandler() with
                    member _.SendAsync(_, _) = raise (HttpRequestException "kaputt") }
            use client = new HttpClient(handler)
            match sendFlag client (YnabBudgetId "b") "t" None |> Async.RunSynchronously with
            | Error (YnabError.NetworkError _) -> ()
            | other -> failtest $"erwartet Netzfehler, war {other}"
    ]
