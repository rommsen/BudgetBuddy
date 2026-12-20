module LedgerLenaFlagBatchTests

// Lena fragen für eine ganze Auswahl, ein Sammel-PATCH (ledger-y54gr, ADR 0050, ADR 0056).
//
//  * Befehle gegen In-Memory-SQLite (Gruppe `TestGroups.InMemoryDb`, Schema-Init je Testfall), seit ledger-cmd1j
//    ohne Rückschreibung nach YNAB (ADR 0119);
//  * JSON-Vertrag und PATCH an YNAB gegen einen Fake-`HttpMessageHandler`.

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
let private at = DateTime(2026, 10, 25, 10, 0, 0, DateTimeKind.Utc)
let private guidOf (EntryId id) = id

let private eventOn (entryId: EntryId) (actor: Actor) (body: LedgerEventBody) : LedgerEvent =
    { EntryId = entryId; OccurredAt = at; Actor = actor; Body = body }

let private freshAccount () = LedgerAccountId (Guid.NewGuid())

let private seedLinked (account: LedgerAccountId) (flagColor: string option) (flagName: string option) : EntryId * string =
    let entryId = newEntryId ()
    let ynabId = $"ynab-y54gr-{Guid.NewGuid()}"
    let payload : EntryObservedInYnabPayload = {
        AccountId = account
        YnabTransactionId = ynabId
        ImportId = None
        Date = DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc)
        Amount = eur -12.00m
        Payee = Some "Rewe y54gr"
        Memo = None
        Category = None
        Splits = []
        Cleared = Cleared
        TransferAccountId = None
        TransferYnabTransactionId = None
        Approved = true
        FlagColor = flagColor
        FlagName = flagName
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
                Payee = Some "Kiosk y54gr"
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

let private purple = Some "purple"

let private assignBatch (color: string option) (ids: EntryId list) =
    setLenaFlagBatch at color (BatchPicked (ids |> List.map guidOf)) AssignLena |> Async.RunSynchronously

let private withdrawBatch (color: string option) (ids: EntryId list) =
    setLenaFlagBatch at color (BatchPicked (ids |> List.map guidOf)) WithdrawLena |> Async.RunSynchronously

[<Tests>]
let lenaFlagBatchCommandTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            body ())

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    // Dazu: die Einstellung `lena_flag_color` gilt für die ganze Datenbank.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Ledger Lena fragen für die Auswahl (Befehle)" [

        testCase "ein Ereignis je geänderter Buchung, eine schon bei Lena erzeugt keins" <| fun () ->
            let account = freshAccount ()
            let plain, _ = seedLinked account None None
            let marked, _ = seedLinked account (Some "red") (Some "Markiert")
            let already, _ = seedLinked account purple (Some lenaFlagName)

            let outcome = assignBatch purple [ plain; marked; already ] |> unwrap

            Expect.equal
                (outcome.Changed |> List.map (fun c -> c.EntryId) |> List.sort)
                ([ plain; marked ] |> List.map guidOf |> List.sort)
                "Changed"
            Expect.equal outcome.UnchangedCount 1 "eine schon bei Lena"
            Expect.equal outcome.FailedCount 0 "keine gescheiterte"
            for id in [ plain; marked ] do
                Expect.equal (eventTypesOf id |> List.last) "EntryFlagChangedInBb" "ein Ereignis je geänderter"
                Expect.equal (entryOf id).FlagName (Some lenaFlagName) "Flag-Name Lena"
                Expect.equal (entryOf id).FlagColor purple "Farbe gesetzt"
            Expect.equal (eventTypesOf already) [ "EntryObservedInYnab" ] "kein Ereignis bei schon Lena"
            let markedChange = outcome.Changed |> List.find (fun c -> c.EntryId = guidOf marked)
            Expect.equal markedChange.Previous { Color = Some "red"; Name = Some "Markiert" } "Vorzustand fürs Rückgängig"
            Expect.isTrue (outcome.Changed |> List.forall (fun c -> c.WriteBack = FlagNotSent)) "nichts gesendet"

        testCase "ohne gültige Farbe wird 'Lena fragen' für den ganzen Stapel abgelehnt, ohne Ereignis" <| fun () ->
            let account = freshAccount ()
            let a, _ = seedLinked account None None
            for color in [ None; Some "magenta" ] do
                match assignBatch color [ a ] with
                | Error reason -> Expect.equal reason lenaColorMissingReason "Grund"
                | Ok _ -> failtest "ohne Farbe muss abgelehnt werden"
            Expect.equal (eventTypesOf a) [ "EntryObservedInYnab" ] "kein Ereignis"

        testCase "zurücknehmen löscht nur Lena-Rückfragen, ein anderes Flag bleibt ohne Ereignis" <| fun () ->
            let account = freshAccount ()
            let lena, _ = seedLinked account purple (Some lenaFlagName)
            let other, _ = seedLinked account (Some "red") (Some "Markiert")
            let none, _ = seedLinked account None None

            let outcome = withdrawBatch purple [ lena; other; none ] |> unwrap

            Expect.equal (outcome.Changed |> List.map (fun c -> c.EntryId)) [ guidOf lena ] "nur die Rückfrage"
            Expect.equal outcome.UnchangedCount 2 "die anderen zwei unverändert"
            Expect.equal (entryOf lena).FlagColor None "Flag weg"
            Expect.equal (entryOf other).FlagColor (Some "red") "anderes Flag bleibt"
            Expect.equal (eventTypesOf other) [ "EntryObservedInYnab" ] "kein Ereignis am anderen Flag"

        testCase "zurücknehmen braucht keine Farbe in den Settings" <| fun () ->
            let account = freshAccount ()
            let lena, _ = seedLinked account purple (Some lenaFlagName)
            let outcome = withdrawBatch None [ lena ] |> unwrap
            Expect.equal outcome.Changed.Length 1 "zurückgenommen"

        testCase "gelöschte und unbekannte Buchungen zählen als gescheitert, ohne Ereignis" <| fun () ->
            let account = freshAccount ()
            let deleted, _ = seedLinked account None None
            appendAndApply [ eventOn deleted YnabMirror EntryDeletionObservedInYnab ] |> Async.RunSynchronously
            let ok, _ = seedLinked account None None
            let unknown = newEntryId ()
            let outcome = assignBatch purple [ deleted; unknown; ok ] |> unwrap
            Expect.equal outcome.FailedCount 2 "zwei gescheitert"
            Expect.equal outcome.Changed.Length 1 "eine geändert"
            Expect.equal (eventTypesOf deleted |> List.last) "EntryDeletionObservedInYnab" "kein Flag-Ereignis"

        // ledger-p4n7c (ADR 0112 Punkt 3): es schreibt nur BB, kein Fehlvermerk „nicht verknüpft“.
        testCase "Auswahl und Sammel-Rückgängig schreiben verknüpft und nicht verknüpft je Buchung nur EntryFlagChangedInBb, alles NotSent" <| fun () ->
            let account = freshAccount ()
            let linked, _ = seedLinked account None None
            let unlinked = seedUnlinked account
            let ids = [ linked; unlinked ]
            let befores = ids |> List.map eventTypesOf
            let outcome = assignBatch purple ids |> unwrap
            Expect.equal (outcome.Changed |> List.map (fun c -> c.WriteBack)) [ FlagNotSent; FlagNotSent ] "nicht gesendet"
            let items : FlagRestoreItem list = outcome.Changed |> List.map (fun c -> { EntryId = c.EntryId; Previous = c.Previous })
            let undone = restoreFlagBatch at items |> Async.RunSynchronously |> unwrap
            Expect.equal (undone.Changed |> List.map (fun c -> c.WriteBack)) [ FlagNotSent; FlagNotSent ] "nicht gesendet (Rückgängig)"
            for entryId, before in List.zip ids befores do
                Expect.equal
                    (eventTypesOf entryId)
                    (before @ [ "EntryFlagChangedInBb"; "EntryFlagChangedInBb" ])
                    "nur die Entscheidungs-Ereignisse"
                Expect.isNone (entryOf entryId).FlagWriteBackFailure "kein Fehlvermerk"

        testCase "BatchAllExcept löst den Treffer des Filters ohne die Ausnahmen auf" <| fun () ->
            let account = freshAccount ()
            let a, _ = seedLinked account None None
            let b, _ = seedLinked account None None
            let c, _ = seedLinked account None None
            let (LedgerAccountId accountId) = account
            let query : LedgerEntryPageQuery = {
                AccountId = Some accountId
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
            let outcome =
                setLenaFlagBatch at purple (BatchAllExcept (query, [ guidOf c ])) AssignLena
                |> Async.RunSynchronously
                |> unwrap
            Expect.equal (outcome.Changed |> List.map (fun x -> x.EntryId) |> List.sort) ([ a; b ] |> List.map guidOf |> List.sort) "alle Seiten ohne Ausnahme"
            Expect.equal (eventTypesOf c) [ "EntryObservedInYnab" ] "Ausnahme unberührt"

        testCase "Rückgängig stellt Farbe und Name je Buchung her, auch ein anderes Flag" <| fun () ->
            let account = freshAccount ()
            let plain, _ = seedLinked account None None
            let marked, _ = seedLinked account (Some "red") (Some "Markiert")
            let outcome = assignBatch purple [ plain; marked ] |> unwrap
            let items : FlagRestoreItem list =
                [ for c in outcome.Changed -> { EntryId = c.EntryId; Previous = c.Previous } ]

            let undone = restoreFlagBatch at items |> Async.RunSynchronously |> unwrap

            Expect.equal undone.Changed.Length 2 "beide zurückgestellt"
            Expect.equal (entryOf plain).FlagColor None "kein Flag"
            Expect.equal (entryOf marked).FlagColor (Some "red") "Markiert zurück"
            Expect.equal (entryOf marked).FlagName (Some "Markiert") "Name zurück"

        testCase "Rückgängig lässt Buchungen im Vorzustand unangetastet" <| fun () ->
            let account = freshAccount ()
            let a, _ = seedLinked account None None
            let undone =
                restoreFlagBatch at [ { EntryId = guidOf a; Previous = { Color = None; Name = None } } ]
                |> Async.RunSynchronously
                |> unwrap
            Expect.equal undone.UnchangedCount 1 "unverändert"
            Expect.equal (eventTypesOf a) [ "EntryObservedInYnab" ] "kein Ereignis"
    ]

// ============================================
// Schreib-Sperre (ADR 0055 Punkt 6, ledger-kfd5m)
// ============================================
//
// ledger-kfd5m: die Sperre an `changeFlagBatch` (über `setLenaFlagBatch`) war ungetestet.
// Ohne Sperre sähe ein Lauf zwischen den Ereignissen und dem Sammel-PATCH die alten Flags
// in YNAB als Änderung.

[<Tests>]
let lenaFlagBatchWriteGuardTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            body ())

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    // Dazu: die Einstellung `lena_flag_color` gilt für die ganze Datenbank.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Ledger Lena fragen für die Auswahl (Schreib-Sperre)" [

        testCase "Lena fragen für die Auswahl während die Schreib-Sperre gehalten ist schreibt erst nach der Freigabe" <| fun () ->
            let a, _ = seedLinked (freshAccount ()) None None
            let before = eventTypesOf a
            LedgerWriteGuardProbe.commandWaitsForWriteGuard
                (fun () -> Expect.equal (eventTypesOf a) before "noch kein Ereignis während der Sperre")
                (setLenaFlagBatch at purple (BatchPicked [ guidOf a ]) AssignLena)
            |> unwrap
            |> ignore
            Expect.equal (eventTypesOf a |> List.length) (before.Length + 1) "ein neues Ereignis erst nach der Freigabe"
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

let private items : FlagBatchItem list = [
    { YnabTransactionId = "tx-1"; FlagColor = Some "purple" }
    { YnabTransactionId = "tx-2"; FlagColor = None }
]

let private sendWith (status: HttpStatusCode) (responseBody: string) =
    let handler = new FakeHandler(status, responseBody)
    use client = new HttpClient(handler)
    let result = sendFlagBatch client (YnabBudgetId "budget-1") items |> Async.RunSynchronously
    handler, result

[<Tests>]
let lenaFlagBatchYnabClientTests =
    testList "YnabClient Flag-Sammel-PATCH (Fake-Handler)" [

        testCase "JSON-Vertrag: je Buchung nur id und flag_color, null für kein Flag" <| fun () ->
            let body = buildFlagBatchBody items
            let parsed =
                Thoth.Json.Net.Decode.fromString
                    (Thoth.Json.Net.Decode.field "transactions" (Thoth.Json.Net.Decode.list (Thoth.Json.Net.Decode.keyValuePairs Thoth.Json.Net.Decode.value)))
                    body
            match parsed with
            | Ok [ first; second ] ->
                Expect.equal (first |> List.map fst |> List.sort) [ "flag_color"; "id" ] "Felder"
                Expect.equal (second |> List.map fst |> List.sort) [ "flag_color"; "id" ] "Felder ohne Flag"
            | other -> failtest $"zwei Einträge erwartet, war {other}"
            Expect.stringContains body "\"flag_color\": \"purple\"" "Farbe"
            Expect.stringContains body "\"flag_color\": null" "null für kein Flag"
            Expect.isFalse (body.Contains "flag_name") "kein Flag-Name"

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
            match sendFlagBatch client (YnabBudgetId "b") items |> Async.RunSynchronously with
            | Error (YnabError.NetworkError _) -> ()
            | other -> failtest $"erwartet Netzfehler, war {other}"
    ]
