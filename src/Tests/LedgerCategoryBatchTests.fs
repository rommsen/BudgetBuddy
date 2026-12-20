module LedgerCategoryBatchTests

// Kategorie für eine ganze Auswahl, ein Sammel-PATCH (ledger-w29y6, ADR 0050, ADR 0055).
//
//  * Befehle gegen In-Memory-SQLite (Gruppe `TestGroups.InMemoryDb`, Schema-Init je Testfall); seit ledger-cmd1j
//    schreibt der Befehl nur in BB, ohne Sammel-Push;
//  * die Schreib-Sperre;
//  * JSON-Vertrag und PATCH an YNAB gegen einen Fake-`HttpMessageHandler`.

open System
open System.Net
open System.Net.Http
open System.Threading.Tasks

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
let private at = DateTime(2026, 10, 25, 10, 0, 0, DateTimeKind.Utc)

let private catRef (id: Guid) (name: string) : CategoryRef =
    { CategoryId = YnabCategoryId id; CategoryName = name }

let private catA = catRef (Guid.Parse "0195c000-0000-7000-8000-00000029a001") "Lebensmittel w29y6"
let private catB = catRef (Guid.Parse "0195c000-0000-7000-8000-00000029a002") "Drogerie w29y6"
let private catC = catRef (Guid.Parse "0195c000-0000-7000-8000-00000029a003") "Freizeit w29y6"

let private idOf (c: CategoryRef) = c.CategoryId
let private guidOf (EntryId id) = id

let private eventOn (entryId: EntryId) (actor: Actor) (body: LedgerEventBody) : LedgerEvent =
    { EntryId = entryId; OccurredAt = at; Actor = actor; Body = body }

let private freshAccount () = LedgerAccountId (Guid.NewGuid())

let private line (c: CategoryRef) (amount: decimal) : TransactionSplit =
    { Target = ToCategory (c.CategoryId, c.CategoryName); Amount = eur amount; Memo = None }

let private seedCategories () =
    upsertCategories [
        for c in [ catA; catB; catC ] ->
            { Id = c.CategoryId; Name = c.CategoryName; GroupName = "Alltag"; Available = None; Hidden = false }
    ]
    |> Async.RunSynchronously

/// Eine mit YNAB verknüpfte Buchung auf dem Konto, mit Kategorie und optionalen Split-Zeilen.
let private seedLinked (account: LedgerAccountId) (category: CategoryRef option) (splits: TransactionSplit list) : EntryId * string =
    let entryId = newEntryId ()
    let ynabId = $"ynab-w29y6-{Guid.NewGuid()}"
    let payload : EntryObservedInYnabPayload = {
        AccountId = account
        YnabTransactionId = ynabId
        ImportId = None
        Date = DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc)
        Amount = eur -12.00m
        Payee = Some "Rewe"
        Memo = None
        Category = category
        Splits = splits
        Cleared = Cleared
        TransferAccountId = None
        TransferYnabTransactionId = None
        Approved = true
        FlagColor = None
        FlagName = None
    }
    appendAndApply [ eventOn entryId YnabMirror (EntryObservedInYnab payload) ] |> Async.RunSynchronously
    entryId, ynabId

let private seedUnlinked (account: LedgerAccountId) : EntryId =
    let entryId = newEntryId ()
    appendAndApply [
        eventOn entryId QuickAdd (
            CashExpenseAdded {
                AccountId = account
                Date = DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc)
                Amount = eur -3.00m
                Payee = Some "Kiosk w29y6"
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

let private unwrap (r: Result<'a, string>) : 'a =
    match r with
    | Ok v -> v
    | Error e -> failtest $"Befehl sollte gelingen, war: {e}"

let private runBatch (selection: ReviewMarkBatchSelection) (target: CategoryRef option) =
    setEntryCategoryBatch at selection (target |> Option.map idOf) |> Async.RunSynchronously

let private pageQueryOn (account: LedgerAccountId) : LedgerEntryPageQuery =
    let (LedgerAccountId id) = account
    {
        AccountId = Some id
        Page = 3
        PageSize = 2
        LocallyRemoved = 4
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

[<Tests>]
let categoryBatchCommandTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            seedCategories ()
            body ())

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Ledger Kategorie für die Auswahl (Befehle)" [

        testCase "Picked mit vier Buchungen: ein Ereignis je geänderter, Zähler mit Grund" <| fun () ->
            let account = freshAccount ()
            let changedA, _ = seedLinked account (Some catA) []
            let changedB, _ = seedLinked account None []
            let same, _ = seedLinked account (Some catB) []
            let split, _ = seedLinked account None [ line catA -5.00m; line catC -7.00m ]

            let ids = [ changedA; changedB; same; split ] |> List.map guidOf
            let outcome = runBatch (BatchPicked ids) (Some catB) |> unwrap

            Expect.equal (outcome.Changed |> List.map (fun c -> c.EntryId) |> List.sort) ([ changedA; changedB ] |> List.map guidOf |> List.sort) "Changed"
            Expect.isTrue (outcome.Changed |> List.forall (fun c -> c.WriteBack = CategoryNotSent)) "nicht gesendet"
            Expect.equal outcome.UnchangedCount 1 "eine gleich Ziel"
            Expect.equal outcome.Skipped [ SkipSplit ] "Grund der Übersprungenen"
            for id in [ changedA; changedB ] do
                Expect.equal (eventTypesOf id |> List.last) "EntryRecategorized" "ein Ereignis je geänderter"
                Expect.equal (entryOf id).Category (Some catB) "Kategorie gesetzt"
            for id in [ same; split ] do
                Expect.equal (eventTypesOf id) [ "EntryObservedInYnab" ] "kein Ereignis"

        testCase "gelöschte Buchung zählt als übersprungen mit Grund" <| fun () ->
            let account = freshAccount ()
            let deleted, _ = seedLinked account (Some catA) []
            appendAndApply [ eventOn deleted YnabMirror EntryDeletionObservedInYnab ] |> Async.RunSynchronously
            let outcome = runBatch (BatchPicked [ guidOf deleted ]) (Some catB) |> unwrap
            Expect.equal outcome.Skipped [ SkipRemoved RemovedDeleted ] "gelöscht"
            Expect.isEmpty outcome.Changed "nichts geändert"
            Expect.equal (eventTypesOf deleted) [ "EntryObservedInYnab"; "EntryDeletionObservedInYnab" ] "kein Ereignis"

        testCase "AllExcept löst den ganzen Treffer auf, auch nie geladene Buchungen (Seitengröße kleiner)" <| fun () ->
            let account = freshAccount ()
            let seeded = [ for _ in 1..5 -> seedLinked account None [] ]
            let keptOut = fst seeded.Head
            let outcome = runBatch (BatchAllExcept (pageQueryOn account, [ guidOf keptOut ])) (Some catA) |> unwrap
            Expect.equal (List.length outcome.Changed) 4 "vier von fünf, obwohl PageSize 2"
            Expect.isNone (entryOf keptOut).Category "die Ausnahme bleibt"

        // ledger-p4n7c (ADR 0112 Punkt 3): ohne YNAB-Ziel schreibt nur BB, kein Fehlvermerk „nicht verknüpft“.
        testCase "ohne YNAB-Ziel: je Buchung nur EntryRecategorized, alles NotSent, kein Fehlvermerk" <| fun () ->
            let account = freshAccount ()
            let unlinked = seedUnlinked account
            let linked, _ = seedLinked account None []
            // Review ledger-p4n7c: ein Übertrag in der Auswahl bleibt auch ohne Ziel übersprungen, ohne Ereignis.
            let transfer, _ = seedLinked account None []
            appendAndApply [
                eventOn transfer UserInBb (
                    EntryTransferTargetSetInBb {
                        OldCategory = None
                        OldPayee = Some "Rewe"
                        OldTransferAccountId = None
                        NewTransferAccountId = Ledger.Events.LedgerAccountId (Guid.NewGuid())
                        NewTransferAccountName = "Tagesgeld"
                        TransferPayeeId = Some "payee"
                        CounterpartEntryId = None
                        NewPayee = Some "Transfer : Tagesgeld"
                    }
                )
            ]
            |> Async.RunSynchronously
            let transferBefore = eventTypesOf transfer
            let ids = [ unlinked; linked ]
            let befores = ids |> List.map eventTypesOf
            let outcome =
                setEntryCategoryBatch at (BatchPicked ((ids @ [ transfer ]) |> List.map guidOf)) (Some (idOf catA))
                |> Async.RunSynchronously
                |> unwrap
            Expect.equal (outcome.Changed |> List.map (fun c -> c.WriteBack)) [ CategoryNotSent; CategoryNotSent ] "nicht gesendet"
            Expect.equal outcome.Skipped [ SkipTransfer ] "der Übertrag ist übersprungen"
            Expect.equal (eventTypesOf transfer) transferBefore "kein Ereignis auf dem Übertrag"
            for entryId, before in List.zip ids befores do
                Expect.equal (eventTypesOf entryId) (before @ [ "EntryRecategorized" ]) "nur das Entscheidungs-Ereignis"
                Expect.equal (entryOf entryId).Category (Some catA) "Kategorie in BB"
                Expect.isNone (entryOf entryId).CategorizationWriteBackFailure "kein Fehlvermerk"

        testCase "unbekannte Ziel-Kategorie lehnt den ganzen Befehl ab, ohne Ereignis" <| fun () ->
            let account = freshAccount ()
            let a, _ = seedLinked account (Some catA) []
            let result = setEntryCategoryBatch at (BatchPicked [ guidOf a ]) (Some (YnabCategoryId (Guid.NewGuid()))) |> Async.RunSynchronously
            Expect.isTrue (Result.isError result) "abgelehnt"
            Expect.equal (eventTypesOf a) [ "EntryObservedInYnab" ] "kein Ereignis"

        testCase "die Antwort nennt die vorherige Kategorie, ein Sammel-Befehl je Gruppe stellt den Ausgangsstand her" <| fun () ->
            let account = freshAccount ()
            let a, _ = seedLinked account (Some catA) []
            let b, _ = seedLinked account None []
            let outcome = runBatch (BatchPicked [ guidOf a; guidOf b ]) (Some catC) |> unwrap
            let previousOf id = (outcome.Changed |> List.find (fun c -> c.EntryId = guidOf id)).Previous
            Expect.equal (previousOf a) (Some { CategoryId = idOf catA; CategoryName = catA.CategoryName }) "vorher A"
            Expect.isNone (previousOf b) "vorher ohne Kategorie"

            // Rücknahme je Gruppe gleicher vorheriger Kategorie.
            runBatch (BatchPicked [ guidOf a ]) (Some catA) |> unwrap |> ignore
            runBatch (BatchPicked [ guidOf b ]) None |> unwrap |> ignore
            Expect.equal (entryOf a).Category (Some catA) "a zurück"
            Expect.isNone (entryOf b).Category "b zurück zu ohne Kategorie"
            Expect.equal (eventTypesOf a |> List.filter ((=) "EntryRecategorized") |> List.length) 2 "zweites Ereignis je Buchung"
    ]

// ============================================
// Schreib-Sperre
// ============================================

[<Tests>]
let categoryBatchWriteGuardTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            seedCategories ()
            body ())

    // Geteilt: die In-Memory-DB (`TestGroups.InMemoryDb`), dazu die prozessweite Schreib-Sperre: jeder Fall hält
    // die Sperre fest.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Ledger Kategorie für die Auswahl (Schreib-Sperre)" [

        testCase "ein Sammel-Befehl, der während die Schreib-Sperre gehalten ist startet, schreibt erst nach der Freigabe" <| fun () ->
            let account = freshAccount ()
            let a, _ = seedLinked account (Some catA) []
            LedgerWriteGuardProbe.commandWaitsForWriteGuard
                (fun () -> Expect.equal (eventTypesOf a) [ "EntryObservedInYnab" ] "noch kein Ereignis während der Sperre")
                (setEntryCategoryBatch at (BatchPicked [ guidOf a ]) (Some (idOf catB)))
            |> ignore
            Expect.equal (eventTypesOf a) [ "EntryObservedInYnab"; "EntryRecategorized" ] "Ereignis erst nach der Freigabe"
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

let private items : CategoryBatchItem list = [
    { YnabTransactionId = "tx-1"; CategoryId = Some (idOf catA) }
    { YnabTransactionId = "tx-2"; CategoryId = None }
]

let private sendWith (status: HttpStatusCode) (responseBody: string) =
    let handler = new FakeHandler(status, responseBody)
    use client = new HttpClient(handler)
    let result = sendCategoryBatch client (YnabBudgetId "budget-1") items |> Async.RunSynchronously
    handler, result

[<Tests>]
let categoryBatchYnabClientTests =
    testList "YnabClient Kategorie-Sammel-PATCH (Fake-Handler)" [

        testCase "JSON-Vertrag: id und category_id je Eintrag, null für ohne Kategorie, sonst nichts" <| fun () ->
            let body = buildCategoryBatchBody items
            let parsed =
                Thoth.Json.Net.Decode.fromString
                    (Thoth.Json.Net.Decode.field "transactions" (Thoth.Json.Net.Decode.list (Thoth.Json.Net.Decode.keyValuePairs Thoth.Json.Net.Decode.value)))
                    body
            match parsed with
            | Ok [ first; second ] ->
                Expect.equal (first |> List.map fst |> List.sort) [ "category_id"; "id" ] "Felder"
                Expect.equal (second |> List.map fst |> List.sort) [ "category_id"; "id" ] "Felder ohne Kategorie"
            | other -> failtest $"zwei Einträge erwartet, war {other}"
            Expect.stringContains body (string (idOf catA |> fun (YnabCategoryId g) -> g)) "Kategorie-Id"
            Expect.stringContains body "\"category_id\": null" "null für ohne Kategorie"

        testCase "Methode, Pfad und Body: PATCH auf transactions, ein Aufruf" <| fun () ->
            let handler, result = sendWith HttpStatusCode.OK "{\"data\":{\"transaction_ids\":[\"tx-1\",\"tx-2\"],\"server_knowledge\":1}}"
            Expect.equal result (Ok []) "alle genannt"
            Expect.equal handler.CallCount 1 "ein Aufruf für den Stapel"
            Expect.equal handler.Method HttpMethod.Patch "Sammel-Route ist PATCH, der Einzelweg PUT"
            Expect.stringEnds handler.Url "/budgets/budget-1/transactions" "Pfad ohne Transaction-Id"

        testCase "eine in transaction_ids fehlende Buchung gilt als nicht gespeichert" <| fun () ->
            let _, result = sendWith HttpStatusCode.OK "{\"data\":{\"transaction_ids\":[\"tx-1\"],\"server_knowledge\":1}}"
            Expect.equal result (Ok [ "tx-2" ]) "nur tx-2 fehlt"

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
            match sendCategoryBatch client (YnabBudgetId "b") items |> Async.RunSynchronously with
            | Error (YnabError.NetworkError _) -> ()
            | other -> failtest $"erwartet Netzfehler, war {other}"
    ]
