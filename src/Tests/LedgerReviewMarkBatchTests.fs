module LedgerReviewMarkBatchTests

// "Geprüft" für eine ganze Auswahl, ein Sammel-PATCH (ledger-nhwrt, ADR 0050).
//
//  * Befehle gegen In-Memory-SQLite (Gruppe `TestGroups.InMemoryDb`, Schema-Init je Testfall), seit ledger-cmd1j
//    ohne Rückschreibung nach YNAB (ADR 0119);
//  * der PATCH an YNAB gegen einen Fake-`HttpMessageHandler` (kein echter Aufruf).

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
open Server.YnabClient

let private eur (amount: decimal) = { Amount = amount; Currency = "EUR" }
let private at = DateTime(2026, 10, 19, 10, 0, 0, DateTimeKind.Utc)

let private eventOn (entryId: EntryId) (actor: Actor) (body: LedgerEventBody) : LedgerEvent =
    { EntryId = entryId; OccurredAt = at; Actor = actor; Body = body }

/// Eine mit YNAB verknüpfte Buchung auf einem frischen Konto.
let private seedLinkedOn (account: LedgerAccountId) (approved: bool) (cleared: ClearedState) : EntryId * string =
    let entryId = newEntryId ()
    let ynabId = $"ynab-batch-{Guid.NewGuid()}"
    let payload : EntryObservedInYnabPayload = {
        AccountId = account
        YnabTransactionId = ynabId
        ImportId = None
        Date = DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc)
        Amount = eur -12.00m
        Payee = Some "Rewe"
        Memo = None
        Category = None
        Splits = []
        Cleared = cleared
        TransferAccountId = None
        TransferYnabTransactionId = None
        Approved = approved
        FlagColor = None
        FlagName = None
    }
    appendAndApply [ eventOn entryId YnabMirror (EntryObservedInYnab payload) ] |> Async.RunSynchronously
    entryId, ynabId

let private freshAccount () = LedgerAccountId (Guid.NewGuid())

let private seedUnlinked (account: LedgerAccountId) : EntryId =
    let entryId = newEntryId ()
    appendAndApply [
        eventOn entryId QuickAdd (
            CashExpenseAdded {
                AccountId = account
                Date = DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc)
                Amount = eur -3.00m
                Payee = Some "Kiosk"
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

let private eventTypesOf (entryId: EntryId) : string list =
    loadEventsForEntry entryId |> Async.RunSynchronously |> List.map (fun r -> r.EventType)

let private guidOf (EntryId id) = id

let private unwrap (r: Result<'a, string>) : 'a =
    match r with
    | Ok v -> v
    | Error e -> failtest $"Befehl sollte gelingen, war: {e}"

let private pageQueryOn (account: LedgerAccountId) : LedgerEntryPageQuery =
    let (LedgerAccountId id) = account
    {
        AccountId = Some id
        Page = 3
        PageSize = 10
        LocallyRemoved = 4
        IncludeDeleted = false
        OnlyNeedsReview = true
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

[<Tests>]
let batchCommandTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            body ())

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Ledger Prüfvermerk für die Auswahl (Befehle)" [

        testCase "Picked mit drei Buchungen: je Buchung ein eigenes Changed-Ereignis, alles NotSent" <| fun () ->
            let account = freshAccount ()
            let seeded = [ for _ in 1..3 -> seedLinkedOn account false Uncleared ]
            let ids = seeded |> List.map (fst >> guidOf)
            let outcome = setReviewMarkBatch at (BatchPicked ids) |> Async.RunSynchronously |> unwrap

            for entryId, _ in seeded do
                Expect.equal
                    (eventTypesOf entryId)
                    [ "EntryObservedInYnab"; "EntryReviewMarkChangedInBb" ]
                    "ein eigenes Changed-Ereignis je Buchung, kein Sammel-Ereignis"
                let e = entryOf entryId
                Expect.isTrue e.Approved "approved gesetzt"
                Expect.equal e.Cleared Cleared "cleared bestätigt"
            Expect.equal (List.length outcome.Changed) 3 "drei geändert"
            Expect.equal outcome.UnchangedCount 0 "keine ohne Änderung"
            Expect.equal outcome.FailedCount 0 "keine gescheitert"
            for change in outcome.Changed do
                Expect.equal change.WriteBack ReviewMarkNotSent "nicht gesendet"
                Expect.equal change.Previous { IsApproved = false; ClearedState = ReviewUncleared } "Vorzustand"

        testCase "AllExcept löst Filter und Ausnahmen auf dem Server auf, auch nie geladene Buchungen" <| fun () ->
            let account = freshAccount ()
            // 25 Buchungen bei Seitengröße 10: der Client hätte höchstens eine Seite geladen.
            let seeded = [ for _ in 1..25 -> seedLinkedOn account false Uncleared ]
            let kept = seeded |> List.take 2 |> List.map fst
            let selection = BatchAllExcept (pageQueryOn account, kept |> List.map guidOf)
            let outcome = setReviewMarkBatch at selection |> Async.RunSynchronously |> unwrap

            Expect.equal (List.length outcome.Changed) 23 "alle 25 minus die zwei Ausnahmen"
            for entryId in kept do
                Expect.isFalse (entryOf entryId).Approved "Ausnahme bleibt ungeprüft"
                Expect.equal (eventTypesOf entryId) [ "EntryObservedInYnab" ] "Ausnahme ohne Ereignis"
            for entryId, _ in seeded |> List.skip 2 do
                Expect.isTrue (entryOf entryId).Approved "alle übrigen sind geprüft"

        testCase "AllExcept nimmt nur den Treffer des Filters, nicht andere Konten" <| fun () ->
            let account = freshAccount ()
            let other = freshAccount ()
            let inHit = seedLinkedOn account false Uncleared |> fst
            let outside = seedLinkedOn other false Uncleared |> fst
            setReviewMarkBatch at (BatchAllExcept (pageQueryOn account, []))
            |> Async.RunSynchronously
            |> unwrap
            |> ignore
            Expect.isTrue (entryOf inHit).Approved "Treffer geprüft"
            Expect.isFalse (entryOf outside).Approved "anderes Konto unberührt"

        testCase "eine bereits geprüfte Buchung ist NoChange: kein Ereignis" <| fun () ->
            let account = freshAccount ()
            let done_, _ = seedLinkedOn account true Cleared
            let todo, _ = seedLinkedOn account false Uncleared
            let outcome =
                setReviewMarkBatch at (BatchPicked [ guidOf done_; guidOf todo ])
                |> Async.RunSynchronously
                |> unwrap
            Expect.equal outcome.UnchangedCount 1 "eine ohne Änderung"
            Expect.equal (outcome.Changed |> List.map (fun c -> c.EntryId)) [ guidOf todo ] "nur die offene geändert"
            Expect.equal (eventTypesOf done_) [ "EntryObservedInYnab" ] "kein Ereignis"

        testCase "eine in YNAB gelöschte Buchung scheitert ohne Ereignis, die übrigen werden verarbeitet" <| fun () ->
            let account = freshAccount ()
            let deleted, _ = seedLinkedOn account false Uncleared
            appendAndApply [ eventOn deleted YnabMirror EntryDeletionObservedInYnab ] |> Async.RunSynchronously
            let good, _ = seedLinkedOn account false Uncleared
            let outcome =
                setReviewMarkBatch at (BatchPicked [ guidOf deleted; guidOf good ])
                |> Async.RunSynchronously
                |> unwrap
            Expect.equal outcome.FailedCount 1 "eine gescheitert"
            Expect.equal (outcome.Changed |> List.map (fun c -> c.EntryId)) [ guidOf good ] "die andere geändert"
            Expect.equal (eventTypesOf deleted) [ "EntryObservedInYnab"; "EntryDeletionObservedInYnab" ] "kein Ereignis"

        // ledger-p4n7c (ADR 0112 Punkt 3): es schreibt nur BB. Regression ledger-y67ys: eine nicht verknüpfte Buchung
        // zählte als gescheitert, ohne Ereignis; sie wird wie jede andere in BB geprüft.
        testCase "Auswahl und Sammel-Rückgängig schreiben verknüpft und nicht verknüpft je Buchung nur EntryReviewMarkChangedInBb, alles NotSent" <| fun () ->
            let account = freshAccount ()
            let unlinked = seedUnlinked account
            let linked, _ = seedLinkedOn account false Uncleared
            let ids = [ unlinked; linked ]
            let befores = ids |> List.map eventTypesOf
            let batch = setReviewMarkBatch at (BatchPicked (ids |> List.map guidOf)) |> Async.RunSynchronously |> unwrap
            Expect.equal (batch.Changed |> List.map (fun c -> c.WriteBack)) [ ReviewMarkNotSent; ReviewMarkNotSent ] "nicht gesendet"
            Expect.equal batch.FailedCount 0 "keine gescheitert"
            let restoreItems = batch.Changed |> List.map (fun ch -> { EntryId = ch.EntryId; Previous = ch.Previous })
            let undo = restoreReviewMarkBatch at restoreItems |> Async.RunSynchronously |> unwrap
            Expect.equal (undo.Changed |> List.map (fun c -> c.WriteBack)) [ ReviewMarkNotSent; ReviewMarkNotSent ] "nicht gesendet (Rückgängig)"
            for entryId, before in List.zip ids befores do
                Expect.equal
                    (eventTypesOf entryId)
                    (before @ [ "EntryReviewMarkChangedInBb"; "EntryReviewMarkChangedInBb" ])
                    "nur die Entscheidungs-Ereignisse"
                Expect.isNone (entryOf entryId).ReviewMarkWriteBackFailure "kein Fehlvermerk"
            let e = entryOf unlinked
            Expect.equal (e.Approved, e.Cleared) (false, Uncleared) "Vorzustand in BB"

        // Regression ledger-y67ys: die Lese-Sicht zeigt die nicht verknüpfte Buchung als geprüft.
        testCase "Lese-Sicht nach dem Befehl: nicht verknüpfte Buchung nicht mehr zu prüfen" <| fun () ->
            let account = freshAccount ()
            let unlinked = seedUnlinked account
            setReviewMarkBatch at (BatchPicked [ guidOf unlinked ])
            |> Async.RunSynchronously
            |> unwrap
            |> ignore
            let page =
                Ledger.QueryHandlers.getLedgerEntriesPage { pageQueryOn account with Page = 0; LocallyRemoved = 0; OnlyNeedsReview = false }
                |> Async.RunSynchronously
            let view = page.Entries |> List.find (fun e -> e.Id = guidOf unlinked)
            Expect.isFalse view.NeedsReview "nicht mehr zu prüfen"
            Expect.equal page.NeedsReviewCount 0 "zählt nicht in „Zu prüfen“"

        testCase "ein Stapel ohne geänderte Buchung meldet nichts geändert" <| fun () ->
            let account = freshAccount ()
            let done_, _ = seedLinkedOn account true Cleared
            let deleted, _ = seedLinkedOn account false Uncleared
            appendAndApply [ eventOn deleted YnabMirror EntryDeletionObservedInYnab ] |> Async.RunSynchronously
            let outcome =
                setReviewMarkBatch at (BatchPicked [ guidOf done_; guidOf deleted ])
                |> Async.RunSynchronously
                |> unwrap
            Expect.isEmpty outcome.Changed "nichts geändert"
            Expect.equal (outcome.UnchangedCount, outcome.FailedCount) (1, 1) "eine ohne Änderung, eine gescheitert"

        testCase "Sammel-Rückgängig stellt den Vorzustand her und fasst NoChange nicht an" <| fun () ->
            let account = freshAccount ()
            // Vorzustände: a (true, Uncleared), b (false, Cleared), c (false, Reconciled)
            let a, _ = seedLinkedOn account true Uncleared
            let b, _ = seedLinkedOn account false Cleared
            let c, _ = seedLinkedOn account false Reconciled
            let batch =
                setReviewMarkBatch at (BatchPicked [ guidOf a; guidOf b; guidOf c ])
                |> Async.RunSynchronously
                |> unwrap
            let restoreItems =
                batch.Changed |> List.map (fun ch -> { EntryId = ch.EntryId; Previous = ch.Previous })
            // d steht schon im Vorzustand: bleibt unangetastet
            let d, _ = seedLinkedOn account true Cleared
            let dItem = { EntryId = guidOf d; Previous = { IsApproved = true; ClearedState = ReviewCleared } }

            let undo =
                restoreReviewMarkBatch at (restoreItems @ [ dItem ])
                |> Async.RunSynchronously
                |> unwrap

            Expect.equal (List.length undo.Changed) 3 "drei zurückgestellt"
            Expect.equal undo.UnchangedCount 1 "d ohne Änderung"
            Expect.equal ((entryOf a).Approved, (entryOf a).Cleared) (true, Uncleared) "approved true, Uncleared exakt wieder"
            Expect.equal ((entryOf b).Approved, (entryOf b).Cleared) (false, Cleared) "false, Cleared"
            Expect.equal ((entryOf c).Approved, (entryOf c).Cleared) (false, Reconciled) "Reconciled bleibt"
            Expect.equal (eventTypesOf d) [ "EntryObservedInYnab" ] "NoChange ohne Ereignis"
    ]

// ============================================
// PATCH an YNAB (Fake-Handler, kein echter Aufruf)
// ============================================

type private FakeHandler(status: HttpStatusCode, responseBody: string) =
    inherit HttpMessageHandler()
    member val Method : HttpMethod = null with get, set
    member val Url : string = "" with get, set
    member val Body : string = "" with get, set
    member val CallCount = 0 with get, set
    override this.SendAsync(request: HttpRequestMessage, _ct: Threading.CancellationToken) =
        task {
            this.CallCount <- this.CallCount + 1
            this.Method <- request.Method
            this.Url <- request.RequestUri.ToString()
            let! body = request.Content.ReadAsStringAsync()
            this.Body <- body
            return new HttpResponseMessage(status, Content = new StringContent(responseBody))
        }

let private items : ReviewMarkBatchItem list = [
    { YnabTransactionId = "tx-1"; Approved = true; Cleared = Some SendCleared }
    { YnabTransactionId = "tx-2"; Approved = true; Cleared = None }
]

let private sendWith (status: HttpStatusCode) (responseBody: string) =
    let handler = new FakeHandler(status, responseBody)
    use client = new HttpClient(handler)
    let result = sendReviewMarkBatch client (YnabBudgetId "budget-1") items |> Async.RunSynchronously
    handler, result

[<Tests>]
let batchYnabClientTests =
    testList "YnabClient Prüfvermerk-Sammel-PATCH (Fake-Handler)" [

        testCase "Methode, Pfad und Body: PATCH auf transactions mit id je Eintrag" <| fun () ->
            let handler, result = sendWith HttpStatusCode.OK "{\"data\":{\"transaction_ids\":[\"tx-1\",\"tx-2\"],\"server_knowledge\":1}}"
            Expect.equal result (Ok []) "200 mit allen Ids ist Erfolg ohne Abgelehnte"
            Expect.equal handler.CallCount 1 "genau ein Aufruf für den ganzen Stapel"
            Expect.equal handler.Method HttpMethod.Patch "Sammel-Route ist PATCH (YNAB-OpenAPI updateTransactions)"
            Expect.stringEnds handler.Url "/budgets/budget-1/transactions" "Pfad ohne Transaction-Id"
            let parsed =
                Thoth.Json.Net.Decode.fromString
                    (Thoth.Json.Net.Decode.field "transactions" (Thoth.Json.Net.Decode.list (Thoth.Json.Net.Decode.keyValuePairs Thoth.Json.Net.Decode.value)))
                    handler.Body
            match parsed with
            | Ok [ first; second ] ->
                Expect.equal (first |> List.map fst |> List.sort) [ "approved"; "cleared"; "id" ] "Felder mit cleared"
                Expect.equal (second |> List.map fst |> List.sort) [ "approved"; "id" ] "ohne cleared nur id und approved"
            | other -> failtest $"zwei Einträge erwartet, war {other}"
            Expect.stringContains handler.Body "\"cleared\": \"cleared\"" "cleared geht als cleared hinaus"
            Expect.isFalse (handler.Body.Contains "reconciled") "nie reconciled"

        testCase "eine in transaction_ids fehlende Buchung gilt als nicht gespeichert" <| fun () ->
            let _, result = sendWith HttpStatusCode.OK "{\"data\":{\"transaction_ids\":[\"tx-1\"],\"server_knowledge\":1}}"
            Expect.equal result (Ok [ "tx-2" ]) "nur tx-2 fehlt"

        testCase "nennt die Antwort keine Ids, gilt der Stapel als gespeichert" <| fun () ->
            let _, result = sendWith HttpStatusCode.OK "{}"
            Expect.equal result (Ok []) "nichts als abgelehnt benannt"

        testCase "Fehlerzuordnung 400, 401, 429 und ein Netzfehler" <| fun () ->
            let result status = sendWith status "{}" |> snd
            match result HttpStatusCode.BadRequest with
            | Error (YnabError.InvalidResponse _) -> ()
            | other -> failtest $"400: {other}"
            match result HttpStatusCode.Unauthorized with
            | Error (YnabError.Unauthorized _) -> ()
            | other -> failtest $"401: {other}"
            match result (enum<HttpStatusCode> 429) with
            | Error (YnabError.RateLimitExceeded _) -> ()
            | other -> failtest $"429: {other}"
            let handler =
                { new HttpMessageHandler() with
                    member _.SendAsync(_, _) = raise (HttpRequestException "kaputt") }
            use client = new HttpClient(handler)
            match sendReviewMarkBatch client (YnabBudgetId "b") items |> Async.RunSynchronously with
            | Error (YnabError.NetworkError _) -> ()
            | other -> failtest $"erwartet Netzfehler, war {other}"
    ]

// ============================================
// Schreib-Sperre (ADR 0055 Punkt 6, ledger-kfd5m)
// ============================================
//
// Bug ledger-kfd5m: der Sammel-Prüfvermerk lief ohne Schreib-Sperre. Ein Spiegel-Lauf
// zwischen den Ereignissen und dem Sammel-PATCH dreht `approved` zurück. Der Befehl
// wartet auf einen laufenden Lauf: kein Ereignis und kein PATCH vor dessen Ende.

[<Tests>]
let reviewMarkBatchWriteGuardTests =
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

    // Geteilt: die In-Memory-DB (`TestGroups.InMemoryDb`), dazu die prozessweite Schreib-Sperre: jeder Fall hält
    // die Sperre fest.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Ledger Prüfvermerk für die Auswahl (Schreib-Sperre)" [

        testCase "Geprüft für die Auswahl während die Schreib-Sperre gehalten ist schreibt erst nach der Freigabe" <| fun () ->
            let a, _ = seedLinkedOn (freshAccount ()) false Uncleared
            let outcome = waitsForWriteGuard a (setReviewMarkBatch at (BatchPicked [ guidOf a ])) |> unwrap
            Expect.equal (List.length outcome.Changed) 1 "geändert"
            Expect.equal (eventTypesOf a) [ "EntryObservedInYnab"; "EntryReviewMarkChangedInBb" ] "Ereignis erst nach der Freigabe"

        testCase "Sammel-Rückgängig während die Schreib-Sperre gehalten ist schreibt erst nach der Freigabe" <| fun () ->
            let a, _ = seedLinkedOn (freshAccount ()) true Cleared
            let items = [ { EntryId = guidOf a; Previous = { IsApproved = false; ClearedState = ReviewUncleared } } ]
            waitsForWriteGuard a (restoreReviewMarkBatch at items) |> unwrap |> ignore
            Expect.equal (eventTypesOf a) [ "EntryObservedInYnab"; "EntryReviewMarkChangedInBb" ] "Ereignis erst nach der Freigabe"
            Expect.isFalse (entryOf a).Approved "Vorzustand hergestellt"
    ]
