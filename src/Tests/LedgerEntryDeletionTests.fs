module LedgerEntryDeletionTests

// Buchung löschen im Detail und Rückgängig (ledger-z6sya, ADR 0092).
//
// Gruppen:
//  * reine Domäne: Codec, `apply`, `linksFrom`, Historien-Sätze, Neuanlage aus dem Ereignis;
//  * die Befehle `deleteEntry` und `restoreDeletedEntry` gegen In-Memory-SQLite mit injizierten
//    YNAB-Aufrufen, die nie YNAB erreichen und ihre Aufrufe aufzeichnen (Vorbild
//    `LedgerBookingCaptureTests`, Rückgängig nach dem Erfassen);
//  * der Spiegel nach dem Löschen und nach dem Wiederherstellen;
//  * die API-Wege `deleteEntryWith` und `restoreDeletedEntryWith` mit Fake-Ports;
//  * der JSON-Vertrag der Neuanlage eines Übertrags (`payee_id` statt `payee_name`).

open System
open System.Net
open System.Net.Http

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Thoth.Json.Net
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Persistence
open Ledger.CommandHandlers
open Server.YnabObservations
open WithoutYnabFixture

module Ynab = Server.YnabClient

let private eur (amount: decimal) = { Amount = amount; Currency = "EUR" }
let private at = DateTime(2026, 11, 9, 10, 0, 0, DateTimeKind.Utc)

let private catRef (id: string) (name: string) : CategoryRef =
    { CategoryId = YnabCategoryId (Guid.Parse id); CategoryName = name }

let private food = catRef "0195c000-0000-7000-8000-00000000e601" |> fun f -> f "Lebensmittel"
let private drug = catRef "0195c000-0000-7000-8000-00000000e602" |> fun f -> f "Drogerie"

let private line (c: CategoryRef) (amount: decimal) : TransactionSplit =
    { Target = ToCategory (c.CategoryId, c.CategoryName); Amount = eur amount; Memo = None }

/// Ein Kassenbuch-Konto mit YNAB-Konto, je Testfall neu.
type private Account = { Ledger: LedgerAccountId; Ynab: YnabAccountId }

let private freshAccount () : Account =
    let account = { Ledger = LedgerAccountId (Guid.NewGuid()); Ynab = YnabAccountId (Guid.NewGuid()) }
    saveAccount { Id = account.Ledger; Name = "Girokonto"; Kind = BankAccount; BudgetAxis = InBudget; Link = YnabMirrored account.Ynab; Closed = false }
    |> Async.RunSynchronously
    account

let private freshYnabId () = $"ynab-z6sya-{Guid.NewGuid()}"

let private observed (account: Account) (ynabId: string) (importId: string option) : EntryObservedInYnabPayload = {
    AccountId = account.Ledger
    YnabTransactionId = ynabId
    ImportId = importId
    Date = DateTime(2026, 11, 3, 0, 0, 0, DateTimeKind.Utc)
    Amount = eur -42.80m
    Payee = Some "Rewe Markt"
    Memo = Some "Wocheneinkauf"
    Category = Some food
    Splits = []
    Cleared = Cleared
    TransferAccountId = None
    TransferYnabTransactionId = None
    Approved = true
    FlagColor = Some "purple"
    FlagName = None
}

let private seed (payload: EntryObservedInYnabPayload) : EntryId =
    let entryId = newEntryId ()
    appendAndApply [ { EntryId = entryId; OccurredAt = at; Actor = YnabMirror; Body = EntryObservedInYnab payload } ]
    |> Async.RunSynchronously
    entryId

let private entryOf (entryId: EntryId) : Entry = loadEntry entryId |> Async.RunSynchronously |> Option.get

/// Eine importierte Buchung, die als vielleicht doppelt wartet (ADR 0093 Punkt 2), wie `seedHeld`
/// in `LedgerDuplicateDecisionTests`.
let private seedHeld (account: Account) : EntryId =
    let entryId = newEntryId ()
    let reference = $"vfr4h-{Guid.NewGuid():N}"
    appendAndApply [
        { EntryId = entryId; OccurredAt = at; Actor = ComdirectImport
          Body =
            EntryImportedFromComdirect {
                AccountId = account.Ledger; ImportId = $"BB:{reference}"; ComdirectReference = reference
                Date = DateTime(2026, 11, 9); Amount = eur -50m; Payee = Some "Markt"; Memo = None
                Cleared = Uncleared; Approved = false; FlagColor = None; FlagName = None } }
        { EntryId = entryId; OccurredAt = at; Actor = ComdirectImport
          Body =
            EntryHeldAsPossibleDuplicate {
                Reason = "In YNAB steht eine Buchung mit gleichem Betrag."
                MatchYnabTransactionId = freshYnabId ()
                MatchEntryId = None
                Match = { Date = DateTime(2026, 11, 8); Amount = eur -50m; Payee = Some "Markt"; CategoryName = None } } }
    ]
    |> Async.RunSynchronously
    entryId


let private eventsOf (entryId: EntryId) : RecordedLedgerEvent list = loadEventsForEntry entryId |> Async.RunSynchronously

let private balanceOf (account: Account) : decimal =
    let (LedgerAccountId id) = account.Ledger
    Ledger.QueryHandlers.getLedgerAccountBalances ()
    |> Async.RunSynchronously
    |> List.find (fun b -> b.AccountId = id)
    |> fun b -> b.Balance.Amount

/// YNAB antwortet mit festem Status und Rumpf (für den echten Adapter des Ersatz-POST).
type private FakeHandler(status: HttpStatusCode, responseBody: string) =
    inherit HttpMessageHandler()
    override _.SendAsync(_request: HttpRequestMessage, _ct: Threading.CancellationToken) =
        task { return new HttpResponseMessage(status, Content = new StringContent(responseBody)) }

/// Der POST des Wiederherstellens über den echten Adapter (`Ynab.buildReplacementBody`,
/// `Ynab.sendCreateTransaction`, wie `Ynab.createReplacement` ohne Übertrag), ledger-f8bjm.
let private postReplacementVia (status: HttpStatusCode) (responseBody: string) (request: Ynab.SplitReplacement) =
    async {
        match Ynab.buildReplacementBody Map.empty request with
        | Error _ -> return failtest "der Ersatz-Body sollte sich bauen lassen"
        | Ok body ->
            use client = new HttpClient(new FakeHandler(status, responseBody))
            return! Ynab.sendCreateTransaction client (YnabBudgetId "budget-1") body
    }

/// Die YNAB-Aufrufe von Löschen und Wiederherstellen: zeichnen auf und liefern feste Ergebnisse.
type private Probe() =
    member val Deletes : string list = [] with get, set
    member val Creates : Ynab.SplitReplacement list = [] with get, set
    member val DeleteResult : YnabResult<unit> = Ok () with get, set
    /// Ohne festes Ergebnis liefert der POST je Aufruf eine neue YNAB-Id (Verknüpfungen sind eindeutig).
    member val CreateResult : YnabResult<string> option = None with get, set
    /// Statt `CreateResult`: YNAB antwortet mit diesem Status und Rumpf, der echte Adapter ordnet zu.
    member val CreateHttp : (HttpStatusCode * string) option = None with get, set
    member val MirrorTriggers = 0 with get, set
    member this.Delete (id: string) =
        async {
            this.Deletes <- this.Deletes @ [ id ]
            return this.DeleteResult
        }
    member this.Create (request: Ynab.SplitReplacement) =
        async {
            this.Creates <- this.Creates @ [ request ]
            match this.CreateHttp with
            | Some (status, responseBody) -> return! postReplacementVia status responseBody request
            | None -> return this.CreateResult |> Option.defaultWith (fun () -> Ok (freshYnabId ()))
        }
    member this.Trigger () = this.MirrorTriggers <- this.MirrorTriggers + 1

let private delete (probe: Probe) (entryId: EntryId) =
    deleteEntry at (Some probe.Delete) probe.Trigger entryId |> Async.RunSynchronously

let private restore (probe: Probe) (entryId: EntryId) =
    restoreDeletedEntry at (Some probe.Create) probe.Trigger entryId |> Async.RunSynchronously

let private expectOk (label: string) (result: Result<unit, string>) =
    match result with
    | Ok () -> ()
    | Error e -> failtest $"{label} sollte gelingen, war: {e}"

// ============================================
// Reine Domäne
// ============================================

let private deletedPayload : EntryDeletedInBbPayload = {
    YnabTransactionId = Some "ynab-alt"
    Date = DateTime(2026, 11, 3, 0, 0, 0, DateTimeKind.Utc)
    Amount = eur -42.80m
    Payee = Some "Rewe Markt"
    Memo = Some "Wocheneinkauf"
    Category = Some food
    Splits = []
    TransferAccountId = None
    FlagColor = Some "purple"
    Cleared = Cleared
    Approved = true
    ImportId = Some "BB:abc"
}

/// `EntryDeletedInBb` und `EntryRestoredInBb`, wie Version 1 sie gespeichert hat (vor ledger-t8k2h). Der Betrag
/// steht als String: `encodeMoney` schrieb ihn mit `Encode.decimal`.
let private deletedV1Json =
    """{"ynabTransactionId":"ynab-alt","date":"2026-11-03T00:00:00.0000000Z","amount":{"amount":"-42.80","currency":"EUR"},"""
    + """"payee":"Rewe Markt","memo":"Wocheneinkauf","""
    + """"category":{"categoryId":"0195c000-0000-7000-8000-00000000e601","categoryName":"Lebensmittel"},"""
    + """"splits":[],"transferAccountId":null,"flagColor":"purple","cleared":"Cleared","approved":true,"importId":"BB:abc"}"""

let private restoredV1Json =
    """{"oldYnabTransactionId":"ynab-alt","newYnabTransactionId":"ynab-neu","newImportId":"BB:abc:r1"}"""

[<Tests>]
let deletionDomainTests =
    testList "Buchung löschen (Domäne, ledger-z6sya)" [
        // ledger-t8k2h: Version 2, die YNAB-Ids dürfen ohne YNAB-Ziel fehlen.
        testCase "Codec-Rundreise von EntryDeletedInBb, EntryRestoredInBb und EntryDiscardedInBb in Version 2, mit und ohne YNAB-Id" <| fun () ->
            let transferAccount = LedgerAccountId (Guid.Parse "0195c000-0000-7000-8000-00000000e6a1")
            let bodies = [
                EntryDeletedInBb deletedPayload
                EntryDeletedInBb { deletedPayload with YnabTransactionId = None }
                EntryDeletedInBb
                    { deletedPayload with
                        Payee = None; Memo = None; Category = None; Splits = [ line food -20m; line drug -22.80m ]
                        TransferAccountId = Some transferAccount; FlagColor = None; Cleared = Uncleared
                        Approved = false; ImportId = None }
                EntryRestoredInBb { OldYnabTransactionId = Some "alt"; NewYnabTransactionId = Some "neu"; NewImportId = Some "BB:abc:r1" }
                EntryRestoredInBb { OldYnabTransactionId = Some "alt"; NewYnabTransactionId = Some "neu"; NewImportId = None }
                EntryRestoredInBb { OldYnabTransactionId = None; NewYnabTransactionId = None; NewImportId = None }
                EntryDiscardedInBb { YnabTransactionId = Some "ynab-verworfen" }
                EntryDiscardedInBb { YnabTransactionId = None }
            ]
            // EntryDeletedInBb schreibt seit ADR 0118 Version 3 (Übertragsziel als Kassenbuch-Konto).
            for body in bodies do
                let expected = match body with EntryDeletedInBb _ -> 3 | _ -> 2
                Expect.equal (schemaVersion body) expected $"Version von {eventTypeName body}"
                Expect.equal (decodePayload noYnabAccountResolution (eventTypeName body) expected (encodePayload body)) (Ok body) $"Rundreise {eventTypeName body}"
            Expect.equal (eventTypeName (List.head bodies)) "EntryDeletedInBb" "Name Löschen"
            Expect.equal (eventTypeName (List.last bodies)) "EntryDiscardedInBb" "Name Verwerfen"
            Expect.equal (eventTypeName bodies.[3]) "EntryRestoredInBb" "Name Wiederherstellen"

        testCase "Version 2 verlangt das Feld der YNAB-Id, ein fehlendes Feld ist kein stilles „ohne YNAB“" <| fun () ->
            Expect.isError (decodePayload noYnabAccountResolution "EntryDiscardedInBb" 2 "{}") "Verwerfen ohne Feld"
            Expect.isError
                (decodePayload noYnabAccountResolution "EntryRestoredInBb" 2 """{"oldYnabTransactionId":null,"newImportId":null}""")
                "Wiederherstellen ohne neue Id"

        testCase "ein gespeichertes Ereignis der Version 1 liest sich mit der YNAB-Id als Some" <| fun () ->
            Expect.equal
                (decodePayload noYnabAccountResolution "EntryDiscardedInBb" 1 """{"ynabTransactionId":"ynab-v1"}""")
                (Ok (EntryDiscardedInBb { YnabTransactionId = Some "ynab-v1" }))
                "Verwerfen"
            Expect.equal
                (decodePayload noYnabAccountResolution "EntryDeletedInBb" 1 deletedV1Json)
                (Ok (EntryDeletedInBb deletedPayload))
                "Löschen"
            Expect.equal
                (decodePayload noYnabAccountResolution "EntryRestoredInBb" 1 restoredV1Json)
                (Ok (EntryRestoredInBb { OldYnabTransactionId = Some "ynab-alt"; NewYnabTransactionId = Some "ynab-neu"; NewImportId = Some "BB:abc:r1" }))
                "Wiederherstellen"
            Expect.isError (decodePayload noYnabAccountResolution "EntryDeletedInBb" 1 (deletedV1Json.Replace("\"ynab-alt\"", "null"))) "Version 1 ohne Id gibt es nicht"

        testCase "Replay eines alten Logs der Version 1: wiederhergestellt mit neuer Id, Gegenbuchung und Fehlschläge gelöst, Verknüpfungen wie vor Version 2" <| fun () ->
            // Das Wiederherstellen mit neuer Id leert Gegenbuchung und Fehlschläge; die Gegenbuchung im Log sorgt dafür,
            // dass der Zweig mit etwas zu leeren besucht wird.
            let entryId = newEntryId ()
            let counterpart = newEntryId ()
            let ev actor body = { EntryId = entryId; OccurredAt = at; Actor = actor; Body = body }
            let decoded name json =
                match decodePayload noYnabAccountResolution name 1 json with
                | Ok body -> body
                | Error e -> failtest $"Version 1 von {name} nicht lesbar: {e}"
            let observedPayload : EntryObservedInYnabPayload = {
                AccountId = LedgerAccountId (Guid.NewGuid()); YnabTransactionId = "ynab-alt"; ImportId = Some "BB:abc"
                Date = deletedPayload.Date; Amount = eur -42.80m; Payee = Some "Transfer : Tagesgeld"; Memo = Some "Wocheneinkauf"
                Category = None; Splits = []; Cleared = Cleared
                TransferAccountId = Some (Ledger.Events.LedgerAccountId (Guid.NewGuid())); TransferYnabTransactionId = Some "ynab-gegen"
                Approved = true; FlagColor = Some "purple"; FlagName = None
            }
            let fromOldLog = [
                ev YnabMirror (EntryObservedInYnab observedPayload)
                ev YnabMirror (EntryTransferCounterpartObservedInYnab { CounterpartEntryId = counterpart; CounterpartYnabTransactionId = "ynab-gegen" })
                ev UserInBb (EntryMemoWriteBackFailed { Reason = "weg"; BaselineMemo = None })
                ev UserInBb (decoded "EntryDeletedInBb" deletedV1Json)
                ev UserInBb (decoded "EntryRestoredInBb" restoredV1Json)
            ]
            let entry = replay fromOldLog |> Option.get
            Expect.isFalse entry.Removal.IsSome "nicht mehr gelöscht"
            Expect.isNone entry.TransferEntryId "Gegenbuchung gelöst"
            Expect.isNone entry.MemoWriteBackFailure "Fehlschlag beendet"
            Expect.equal
                (fromOldLog |> List.collect linksFrom |> List.map (fun l -> l.System, l.Value) |> Set.ofList)
                (Set.ofList [ ImportIdSystem, "BB:abc"; YnabSystem, "ynab-alt"; YnabSystem, "ynab-neu"; YnabSupersededSystem, "ynab-alt"; ImportIdSystem, "BB:abc:r1" ])
                "neue Id, alte abgelöst, wie vor Version 2"

        testCase "linksFrom von EntryRestoredInBb stiftet neue YNAB-Id und Ersatz-import_id und hält die alte als abgelöst fest" <| fun () ->
            let entryId = newEntryId ()
            let links =
                linksFrom {
                    EntryId = entryId; OccurredAt = at; Actor = UserInBb
                    Body = EntryRestoredInBb { OldYnabTransactionId = Some "alt"; NewYnabTransactionId = Some "neu"; NewImportId = Some "BB:abc:r1" }
                }
            Expect.equal
                (links |> List.map (fun l -> l.System, l.Value) |> Set.ofList)
                (Set.ofList [ YnabSystem, "neu"; YnabSupersededSystem, "alt"; ImportIdSystem, "BB:abc:r1" ])
                "drei Verknüpfungen"
            Expect.isEmpty (linksFrom { EntryId = entryId; OccurredAt = at; Actor = UserInBb; Body = EntryDeletedInBb deletedPayload }) "Löschen stiftet nichts"

        testCase "Historie: In BB gelöscht und In BB wiederhergestellt, Actor Roman" <| fun () ->
            Expect.equal (Ledger.QueryHandlers.ReadModel.describe (EntryDeletedInBb deletedPayload)) "In BB gelöscht" "Löschen"
            Expect.equal
                (Ledger.QueryHandlers.ReadModel.describe (
                    EntryRestoredInBb { OldYnabTransactionId = Some "a"; NewYnabTransactionId = Some "b"; NewImportId = None }
                ))
                "In BB wiederhergestellt"
                "Wiederherstellen"
            let line =
                Ledger.QueryHandlers.ReadModel.toHistoryLine false {
                    Sequence = 2; EventType = "EntryDeletedInBb"; SchemaVersion = 1
                    Event = { EntryId = newEntryId (); OccurredAt = at; Actor = UserInBb; Body = EntryDeletedInBb deletedPayload }
                }
            Expect.equal line.Origin DecidedInBb "Actor Roman (in BB)"

        testCase "pendingDeletionIn: nur ein Löschen ohne folgendes Wiederherstellen zählt" <| fun () ->
            let entryId = newEntryId ()
            let ev body = { EntryId = entryId; OccurredAt = at; Actor = UserInBb; Body = body }
            let restored = EntryRestoredInBb { OldYnabTransactionId = Some "a"; NewYnabTransactionId = Some "b"; NewImportId = None }
            Expect.equal (pendingDeletionIn [ ev (EntryDeletedInBb deletedPayload) ]) (Some deletedPayload) "offen"
            Expect.isNone (pendingDeletionIn [ ev (EntryDeletedInBb deletedPayload); ev restored ]) "zurückgenommen"
            Expect.isNone (pendingDeletionIn [ ev EntryDeletionObservedInYnab ]) "in YNAB gelöscht ist kein BB-Löschen"

        testCase "nach dem Wiederherstellen sind Übertrags-Gegenbuchung und Gegenbuchungen der Split-Zeilen gelöst" <| fun () ->
            // Die Neuanlage bekommt in YNAB eine neue Gegenbuchung, der Spiegel verknüpft sie neu.
            let entryId = newEntryId ()
            let counterpart = newEntryId ()
            let splitCounterpart = newEntryId ()
            let ev actor body = { EntryId = entryId; OccurredAt = at; Actor = actor; Body = body }
            let observedPayload : EntryObservedInYnabPayload = {
                AccountId = LedgerAccountId (Guid.NewGuid()); YnabTransactionId = "ynab-alt"; ImportId = None
                Date = deletedPayload.Date; Amount = eur -42.80m; Payee = Some "Transfer : Tagesgeld"; Memo = None
                Category = None; Splits = []; Cleared = Cleared
                TransferAccountId = Some (Ledger.Events.LedgerAccountId (Guid.NewGuid())); TransferYnabTransactionId = Some "ynab-gegen"
                Approved = true; FlagColor = None; FlagName = None
            }
            let entry =
                replay [
                    ev YnabMirror (EntryObservedInYnab observedPayload)
                    ev YnabMirror (EntryTransferCounterpartObservedInYnab { CounterpartEntryId = counterpart; CounterpartYnabTransactionId = "ynab-gegen" })
                    ev YnabMirror (EntrySplitTransferCounterpartObservedInYnab {
                        YnabSubtransactionId = "sub-1"; CounterpartEntryId = splitCounterpart
                        CounterpartYnabTransactionId = "ynab-gegen-split"; SplitAmount = eur -10m })
                    ev UserInBb (EntryDeletedInBb deletedPayload)
                    ev UserInBb (EntryRestoredInBb { OldYnabTransactionId = Some "ynab-alt"; NewYnabTransactionId = Some "ynab-neu"; NewImportId = None })
                ]
                |> Option.get
            Expect.isNone entry.TransferEntryId "Gegenbuchung gelöst"
            Expect.isEmpty entry.SplitTransferCounterparts "Gegenbuchungen der Split-Zeilen gelöst"
            Expect.isFalse entry.Removal.IsSome "nicht mehr gelöscht"

        testCase "nach dem Wiederherstellen ist kein Fehlschlag beim Zurückschreiben mehr offen" <| fun () ->
            // Bug (Review ledger-z6sya): die Neuanlage schickt den ganzen BB-Stand. Blieb ein alter
            // Kategorie-/Split-Fehlschlag mit gelungenem DELETE stehen, legte "Erneut senden" danach
            // per POST eine zweite Buchung in YNAB an; die übrigen Fehlschläge zeigten einen
            // Hinweis "nicht in YNAB" für einen Stand, den YNAB schon hat.
            let entryId = newEntryId ()
            let ev actor body = { EntryId = entryId; OccurredAt = at; Actor = actor; Body = body }
            let observedPayload : EntryObservedInYnabPayload = {
                AccountId = LedgerAccountId (Guid.NewGuid()); YnabTransactionId = "ynab-alt"; ImportId = None
                Date = deletedPayload.Date; Amount = eur -42.80m; Payee = Some "Rewe Markt"; Memo = None
                Category = None; Splits = [ line food -20m; line drug -22.80m ]; Cleared = Cleared
                TransferAccountId = None; TransferYnabTransactionId = None
                Approved = true; FlagColor = None; FlagName = None
            }
            let entry =
                replay [
                    ev YnabMirror (EntryObservedInYnab observedPayload)
                    ev UserInBb (EntryCategorizationWriteBackFailed {
                        Reason = "POST gescheitert"; BaselineCategory = None; BaselineSplits = observedPayload.Splits
                        YnabDeletedTransactionId = Some "ynab-alt"; BaselineTransferAccountId = None })
                    ev UserInBb (EntryMemoWriteBackFailed { Reason = "weg"; BaselineMemo = None })
                    ev UserInBb (EntryAmountWriteBackFailed { Reason = "weg"; BaselineAmount = eur -42.80m })
                    ev UserInBb (EntryFlagWriteBackFailed { Reason = "weg"; BaselineFlagColor = None; BaselineFlagName = None })
                    ev UserInBb (EntryReviewMarkWriteBackFailed { Reason = "weg" })
                    ev UserInBb (EntryDeletedInBb deletedPayload)
                    ev UserInBb (EntryRestoredInBb { OldYnabTransactionId = Some "ynab-alt"; NewYnabTransactionId = Some "ynab-neu"; NewImportId = None })
                ]
                |> Option.get
            Expect.isNone entry.CategorizationWriteBackFailure "Kategorie/Split"
            Expect.isNone entry.MemoWriteBackFailure "Memo"
            Expect.isNone entry.AmountWriteBackFailure "Betrag"
            Expect.isNone entry.FlagWriteBackFailure "Flag"
            Expect.isNone entry.ReviewMarkWriteBackFailure "Prüfvermerk"
    ]

// ============================================
// Befehle (In-Memory-SQLite)
// ============================================

[<Tests>]
let deletionCommandTests =
    let testCase name body =
        testCase name (fun () ->
            global.Persistence.initializeDatabase ()
            initializeLedgerSchema ()
            body ())
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Buchung löschen und Rückgängig (Befehle, ledger-z6sya)" [
        testCase "deleteEntry ruft genau ein DELETE mit der aktuellen YNAB-Id und hält EntryDeletedInBb fest" <| fun () ->
            let account = freshAccount ()
            let ynabId = freshYnabId ()
            let entryId = seed (observed account ynabId (Some "BB:z6sya-1"))
            let before = balanceOf account
            let probe = Probe()
            delete probe entryId |> expectOk "Löschen"
            Expect.equal probe.Deletes [ ynabId ] "genau ein DELETE mit der YNAB-Id"
            let last = eventsOf entryId |> List.last
            Expect.equal last.Event.Actor UserInBb "Actor"
            Expect.equal
                last.Event.Body
                (EntryDeletedInBb { deletedPayload with YnabTransactionId = Some ynabId; ImportId = Some "BB:z6sya-1" })
                "Ereignis mit dem Stand vor dem Löschen"
            Expect.isTrue (entryOf entryId).Removal.IsSome "gilt als gelöscht"
            Expect.equal before -42.80m "vorher im Kontostand"
            Expect.equal (balanceOf account) 0m "zählt nicht mehr im Kontostand"
            Expect.equal probe.MirrorTriggers 1 "Spiegel angestoßen"

        testCase "deleteEntry nimmt nach einem Ersatz die aktuelle YNAB-Id" <| fun () ->
            let account = freshAccount ()
            let oldId = freshYnabId ()
            let entryId = seed (observed account oldId None)
            appendAndApply [
                { EntryId = entryId; OccurredAt = at; Actor = UserInBb
                  Body = EntryReplacedInYnab { OldYnabTransactionId = oldId; NewYnabTransactionId = "ynab-ersatz"; NewImportId = None } }
            ]
            |> Async.RunSynchronously
            let probe = Probe()
            delete probe entryId |> expectOk "Löschen"
            Expect.equal probe.Deletes [ "ynab-ersatz" ] "die aktuelle Id"

        testCase "bei halbem Split-Ersatz geht kein DELETE an die in YNAB schon gelöschte Id, das Löschen gelingt" <| fun () ->
            // Bug (Review ledger-z6sya): beim Ersatz einer Split-Buchung war das DELETE gelungen,
            // das POST nicht (`YnabDeletedTransactionId` am offenen Fehlschlag). Das Löschen schickte
            // trotzdem ein DELETE an die schon gelöschte Id und scheiterte dann an YNABs 404.
            let account = freshAccount ()
            let ynabId = freshYnabId ()
            let splits = [ line food -20m; line drug -22.80m ]
            let entryId = seed { observed account ynabId None with Category = None; Splits = splits }
            appendAndApply [
                { EntryId = entryId; OccurredAt = at; Actor = UserInBb
                  Body =
                    EntryCategorizationWriteBackFailed {
                        Reason = "POST gescheitert"; BaselineCategory = None; BaselineSplits = splits
                        YnabDeletedTransactionId = Some ynabId; BaselineTransferAccountId = None } }
            ]
            |> Async.RunSynchronously
            let probe = Probe(DeleteResult = Error (YnabError.InvalidResponse "404 schon gelöscht"))
            delete probe entryId |> expectOk "Löschen"
            Expect.isEmpty probe.Deletes "kein DELETE"
            match (eventsOf entryId |> List.last).Event.Body with
            | EntryDeletedInBb p -> Expect.equal p.YnabTransactionId (Some ynabId) "gelöschte Id im Ereignis"
            | other -> failtest $"EntryDeletedInBb erwartet, war {eventTypeName other}"
            Expect.isTrue (entryOf entryId).Removal.IsSome "gilt als gelöscht"
            Expect.equal probe.MirrorTriggers 1 "Spiegel angestoßen"
            // Rückgängig legt den BB-Stand genau einmal an und beendet den alten Fehlschlag.
            restore probe entryId |> expectOk "Wiederherstellen"
            Expect.equal (List.exactlyOne probe.Creates).Splits splits "Neuanlage mit den BB-Zeilen"
            Expect.isNone (entryOf entryId).CategorizationWriteBackFailure "Fehlschlag beendet"

        testCase "scheitert das DELETE, gibt es kein Ereignis und die Buchung bleibt unverändert" <| fun () ->
            let account = freshAccount ()
            let entryId = seed (observed account (freshYnabId ()) None)
            let before = eventsOf entryId |> List.length
            let entryBefore = entryOf entryId
            let probe = Probe(DeleteResult = Error (YnabError.NetworkError "Zeitüberschreitung"))
            match delete probe entryId with
            | Error reason -> Expect.stringContains reason "Zeitüberschreitung" "Grund im Fehler"
            | Ok () -> failtest "Fehler erwartet"
            Expect.equal (eventsOf entryId |> List.length) before "kein Ereignis"
            Expect.equal (entryOf entryId) entryBefore "unverändert"
            Expect.equal probe.MirrorTriggers 0 "kein Spiegel"

        testCase "abgeglichen: abgelehnt ohne Aufruf und ohne Ereignis" <| fun () ->
            let account = freshAccount ()
            let entryId = seed { observed account (freshYnabId ()) None with Cleared = Reconciled }
            let before = eventsOf entryId |> List.length
            let probe = Probe()
            Expect.equal (delete probe entryId) (Error entryDeleteReconciledText) "abgelehnt"
            Expect.isEmpty probe.Deletes "kein DELETE"
            Expect.equal (eventsOf entryId |> List.length) before "kein Ereignis"

        testCase "schon gelöscht: abgelehnt ohne Aufruf und ohne Ereignis" <| fun () ->
            let account = freshAccount ()
            let entryId = seed (observed account (freshYnabId ()) None)
            appendAndApply [ { EntryId = entryId; OccurredAt = at; Actor = YnabMirror; Body = EntryDeletionObservedInYnab } ]
            |> Async.RunSynchronously
            let before = eventsOf entryId |> List.length
            let probe = Probe()
            Expect.equal (delete probe entryId) (Error (removedRefusalText RemovedInYnab)) "abgelehnt"
            Expect.isEmpty probe.Deletes "kein DELETE"
            Expect.equal (eventsOf entryId |> List.length) before "kein Ereignis"

        testCase "ohne YNAB-Verknüpfung (Noch nicht in YNAB): abgelehnt ohne Aufruf und ohne Ereignis" <| fun () ->
            let account = freshAccount ()
            let entryId = newEntryId ()
            let input : CashExpenseInput =
                { AccountId = account.Ledger; Date = DateTime(2026, 11, 9); Amount = eur -3m; Payee = Some "Kiosk"; Memo = None; Category = None }
            addCashExpense UserInBb at entryId (Some (fun () -> async.Return (Error (YnabError.NetworkError "weg")))) ignore input
            |> Async.RunSynchronously
            |> ignore
            let before = eventsOf entryId |> List.length
            let probe = Probe()
            Expect.equal (delete probe entryId) (Error entryDeleteNotLinkedText) "abgelehnt"
            Expect.isEmpty probe.Deletes "kein DELETE"
            Expect.equal (eventsOf entryId |> List.length) before "kein Ereignis"

        testCase "restoreDeletedEntry legt eine einfache Buchung mit allen Feldern und Ersatz-import_id neu an" <| fun () ->
            let account = freshAccount ()
            let oldId = freshYnabId ()
            let entryId = seed (observed account oldId (Some "BB:z6sya-2"))
            let probe = Probe(CreateResult = Some (Ok "ynab-wieder-1"))
            delete probe entryId |> expectOk "Löschen"
            restore probe entryId |> expectOk "Wiederherstellen"
            let expected : Ynab.SplitReplacement = {
                AccountId = account.Ynab
                Date = DateTime(2026, 11, 3, 0, 0, 0, DateTimeKind.Utc)
                Amount = eur -42.80m
                Payee = Some "Rewe Markt"
                Memo = Some "Wocheneinkauf"
                FlagColor = Some "purple"
                Cleared = "cleared"
                Approved = true
                ImportId = Some "BB:z6sya-2:r1"
                CategoryId = Some food.CategoryId
                Splits = []
                TransferAccountId = None
            }
            Expect.equal probe.Creates [ expected ] "POST mit allen Feldern"
            let entry = entryOf entryId
            Expect.isFalse entry.Removal.IsSome "nicht mehr gelöscht"
            Expect.equal (balanceOf account) -42.80m "zählt wieder im Kontostand"
            let last = eventsOf entryId |> List.last
            Expect.equal last.Event.Actor UserInBb "Actor"
            Expect.equal
                last.Event.Body
                (EntryRestoredInBb { OldYnabTransactionId = Some oldId; NewYnabTransactionId = Some "ynab-wieder-1"; NewImportId = Some "BB:z6sya-2:r1" })
                "Ereignis"
            let links = linksForEntry entryId |> Async.RunSynchronously
            Expect.equal (currentYnabTransactionId links) (Some "ynab-wieder-1") "an die neue YNAB-Id verknüpft"
            Expect.equal (findEntryByLink YnabSupersededSystem oldId |> Async.RunSynchronously) (Some entryId) "alte Id ynabsuperseded"
            Expect.equal (currentImportId links) (Some "BB:z6sya-2:r1") "Ersatz-import_id verknüpft"
            Expect.equal probe.MirrorTriggers 2 "Spiegel nach beiden Befehlen"

        testCase "restoreDeletedEntry ohne import_id legt ohne import_id an" <| fun () ->
            let account = freshAccount ()
            let entryId = seed (observed account (freshYnabId ()) None)
            let probe = Probe()
            delete probe entryId |> expectOk "Löschen"
            restore probe entryId |> expectOk "Wiederherstellen"
            Expect.isNone (List.exactlyOne probe.Creates).ImportId "ohne import_id"

        testCase "eine lange import_id einer Barbuchung wird zur gekürzten Ersatz-import_id" <| fun () ->
            let account = freshAccount ()
            let longId = "BB:" + Guid.NewGuid().ToString("N")
            let entryId = seed (observed account (freshYnabId ()) (Some longId))
            let probe = Probe()
            delete probe entryId |> expectOk "Löschen"
            restore probe entryId |> expectOk "Wiederherstellen"
            let sent = (List.exactlyOne probe.Creates).ImportId |> Option.get
            Expect.equal sent (replacementImportId (Some longId) |> Option.get) "wie replacementImportId"
            Expect.isLessThanOrEqual sent.Length ImportIdMaxLength "höchstens 36 Zeichen"

        testCase "Wiederherstellen einer aufgeteilten Buchung schickt die Split-Zeilen samt Übertrags-Zeile" <| fun () ->
            let account = freshAccount ()
            let cash = YnabAccountId (Guid.NewGuid())
            let splits = [ line food -20.00m; { Target = ToTransfer (cash, "Bargeld"); Amount = eur -22.80m; Memo = Some "Bar" } ]
            let entryId = seed { observed account (freshYnabId ()) None with Category = None; Splits = splits }
            let probe = Probe()
            delete probe entryId |> expectOk "Löschen"
            restore probe entryId |> expectOk "Wiederherstellen"
            let sent = List.exactlyOne probe.Creates
            Expect.equal sent.Splits splits "Zeilen samt Übertrags-Zeile"
            Expect.isNone sent.CategoryId "keine Kategorie an einer Split-Buchung"
            Expect.isNone sent.TransferAccountId "kein Übertrags-Ziel auf Buchungsebene"

        testCase "Wiederherstellen eines Übertrags schickt das Übertrags-Ziel" <| fun () ->
            let account = freshAccount ()
            // ADR 0118: im Kassenbuch das Kassenbuch-Konto, nach YNAB geht seine YNAB-Konto-Id.
            let target = freshAccount ()
            let entryId =
                seed { observed account (freshYnabId ()) None with
                        Category = None; Payee = Some "Transfer : Tagesgeld"; TransferAccountId = Some target.Ledger }
            let probe = Probe()
            delete probe entryId |> expectOk "Löschen"
            restore probe entryId |> expectOk "Wiederherstellen"
            let sent = List.exactlyOne probe.Creates
            Expect.equal sent.TransferAccountId (Some target.Ynab) "Übertrags-Ziel als YNAB-Konto-Id"
            Expect.isNone sent.CategoryId "ohne Kategorie"

        testCase "scheitert der POST beim Wiederherstellen, bleibt die Buchung gelöscht, kein Ereignis" <| fun () ->
            let account = freshAccount ()
            let entryId = seed (observed account (freshYnabId ()) None)
            let probe = Probe(CreateResult = Some (Error (YnabError.NetworkError "Zeitüberschreitung")))
            delete probe entryId |> expectOk "Löschen"
            let before = eventsOf entryId |> List.length
            match restore probe entryId with
            | Error reason -> Expect.stringContains reason "Zeitüberschreitung" "Grund im Fehler"
            | Ok () -> failtest "Fehler erwartet"
            Expect.isTrue (entryOf entryId).Removal.IsSome "bleibt gelöscht"
            Expect.equal (eventsOf entryId |> List.length) before "kein Ereignis"

        testCase "scheitert der POST mit import_id (400), bleibt die Buchung gelöscht; ein zweites Rückgängig schickt dieselbe import_id (ledger-f8bjm)" <| fun () ->
            let account = freshAccount ()
            let oldId = freshYnabId ()
            let entryId = seed (observed account oldId (Some "BB:f8bjm-3"))
            let probe = Probe(CreateHttp = Some (HttpStatusCode.BadRequest, """{"error":{"id":"400"}}"""))
            delete probe entryId |> expectOk "Löschen"
            match restore probe entryId with
            | Error _ -> ()
            | Ok () -> failtest "Fehler erwartet"
            Expect.isTrue (entryOf entryId).Removal.IsSome "bleibt gelöscht"
            Expect.equal
                (eventsOf entryId |> List.last).Event.Body
                (EntryRestoreSentToYnab { OldYnabTransactionId = oldId; NewImportId = "BB:f8bjm-3:r1" })
                "nur das Senden steht im Log"
            probe.CreateHttp <- None
            probe.CreateResult <- Some (Ok "ynab-f8bjm-neu")
            restore probe entryId |> expectOk "zweites Rückgängig"
            Expect.equal (probe.Creates |> List.map (fun r -> r.ImportId)) [ Some "BB:f8bjm-3:r1"; Some "BB:f8bjm-3:r1" ] "dieselbe import_id"
            Expect.isFalse (entryOf entryId).Removal.IsSome "wiederhergestellt"
            Expect.isNone (entryOf entryId).PendingReplacement "kein offener Ersatz mehr"
            Expect.equal
                (eventsOf entryId |> List.map (fun r -> r.EventType) |> List.filter ((=) "EntryRestoreSentToYnab") |> List.length)
                1
                "ein Sende-Ereignis"

        testCase "solange ein Ersatz offen ist, lässt sich die Buchung nicht löschen, ohne Aufruf und ohne Ereignis (ledger-f8bjm)" <| fun () ->
            let account = freshAccount ()
            let oldId = freshYnabId ()
            let entryId = seed (observed account oldId (Some "BB:f8bjm-4"))
            appendAndApply [
                { EntryId = entryId; OccurredAt = at; Actor = UserInBb
                  Body = EntryReplacementSentToYnab { OldYnabTransactionId = oldId; NewImportId = "BB:f8bjm-4:r1" } }
            ]
            |> Async.RunSynchronously
            let before = eventsOf entryId |> List.length
            let probe = Probe()
            Expect.equal
                (delete probe entryId)
                (Error "Der Ersatz ist in YNAB noch nicht bestätigt. Erneut senden oder den Spiegel abwarten.")
                "abgelehnt mit dem Satz mit YNAB-Ziel"
            Expect.isEmpty probe.Deletes "kein DELETE"
            Expect.equal (eventsOf entryId |> List.length) before "kein Ereignis"

        testCase "eine in YNAB gelöschte Buchung lässt sich nicht wiederherstellen, ohne Aufruf" <| fun () ->
            let account = freshAccount ()
            let entryId = seed (observed account (freshYnabId ()) None)
            appendAndApply [ { EntryId = entryId; OccurredAt = at; Actor = YnabMirror; Body = EntryDeletionObservedInYnab } ]
            |> Async.RunSynchronously
            let probe = Probe()
            Expect.equal (restore probe entryId) (Error entryRestoreNotDeletedInBbText) "abgelehnt"
            Expect.isEmpty probe.Creates "kein POST"

        testCase "eine schon wiederhergestellte Buchung wird nicht ein zweites Mal angelegt" <| fun () ->
            let account = freshAccount ()
            let entryId = seed (observed account (freshYnabId ()) None)
            let probe = Probe()
            delete probe entryId |> expectOk "Löschen"
            restore probe entryId |> expectOk "Wiederherstellen"
            Expect.equal (restore probe entryId) (Error entryRestoreNotDeletedInBbText) "abgelehnt"
            Expect.equal probe.Creates.Length 1 "kein zweiter POST"

        testCase "eine wartende Buchung lässt sich nicht wiederherstellen: Wartesperre, ohne Aufruf, ohne Ereignis" <| fun () ->
            // ledger-vfr4h (ADR 0093 Punkt 6): vorher kam "nicht in BB gelöscht" statt des Satzes der Wartesperre.
            let entryId = seedHeld (freshAccount ())
            let before = eventsOf entryId |> List.length
            let probe = Probe()
            Expect.equal (restore probe entryId) (Error possibleDuplicateLockedText) "Satz der Wartesperre"
            Expect.isEmpty probe.Creates "kein POST"
            Expect.equal (eventsOf entryId |> List.length) before "kein Ereignis"
            Expect.equal probe.MirrorTriggers 0 "kein Spiegel"
    ]

// ============================================
// Ohne YNAB-Ziel (ledger-t8k2h, ADR 0112 Punkt 4)
// ============================================

[<Tests>]
let withoutTargetDomainTests =
    testList "Buchung löschen ohne YNAB-Ziel (Domäne, ledger-t8k2h)" [
        testCase "Wiederherstellen ohne neue Id hebt nur das Löschen auf: Gegenbuchungen und Fehlschläge bleiben" <| fun () ->
            let entryId = newEntryId ()
            let counterpart = newEntryId ()
            let splitCounterpart = newEntryId ()
            let ev actor body = { EntryId = entryId; OccurredAt = at; Actor = actor; Body = body }
            let observedPayload : EntryObservedInYnabPayload = {
                AccountId = LedgerAccountId (Guid.NewGuid()); YnabTransactionId = "ynab-alt"; ImportId = None
                Date = deletedPayload.Date; Amount = eur -42.80m; Payee = Some "Transfer : Tagesgeld"; Memo = None
                Category = None; Splits = []; Cleared = Cleared
                TransferAccountId = Some (Ledger.Events.LedgerAccountId (Guid.NewGuid())); TransferYnabTransactionId = Some "ynab-gegen"
                Approved = true; FlagColor = None; FlagName = None
            }
            let beforeDeletion = [
                ev YnabMirror (EntryObservedInYnab observedPayload)
                ev YnabMirror (EntryTransferCounterpartObservedInYnab { CounterpartEntryId = counterpart; CounterpartYnabTransactionId = "ynab-gegen" })
                ev YnabMirror (EntrySplitTransferCounterpartObservedInYnab {
                    YnabSubtransactionId = "sub-1"; CounterpartEntryId = splitCounterpart
                    CounterpartYnabTransactionId = "ynab-gegen-split"; SplitAmount = eur -10m })
                ev UserInBb (EntryMemoWriteBackFailed { Reason = "weg"; BaselineMemo = None })
            ]
            let restored =
                replay (
                    beforeDeletion
                    @ [ ev UserInBb (EntryDeletedInBb { deletedPayload with YnabTransactionId = None })
                        ev UserInBb (EntryRestoredInBb { OldYnabTransactionId = None; NewYnabTransactionId = None; NewImportId = None }) ]
                )
                |> Option.get
            Expect.equal restored (replay beforeDeletion |> Option.get) "derselbe Zustand wie vor dem Löschen"

        testCase "linksFrom von EntryRestoredInBb ohne neue Id stiftet nichts" <| fun () ->
            let event body = { EntryId = newEntryId (); OccurredAt = at; Actor = UserInBb; Body = body }
            Expect.isEmpty
                (linksFrom (event (EntryRestoredInBb { OldYnabTransactionId = None; NewYnabTransactionId = None; NewImportId = None })))
                "ohne YNAB"
            Expect.isEmpty
                (linksFrom (event (EntryRestoredInBb { OldYnabTransactionId = Some "alt"; NewYnabTransactionId = None; NewImportId = None })))
                "die alte Id bleibt die aktuelle, nichts abgelöst"

        testCase "Historie: Verwerfen ohne YNAB-Id heißt nur In BB verworfen, Löschen und Wiederherstellen wie bisher" <| fun () ->
            let describe = Ledger.QueryHandlers.ReadModel.describe
            Expect.equal (describe (EntryDiscardedInBb { YnabTransactionId = None })) "In BB verworfen (Rückgängig)" "ohne Ziel"
            Expect.equal
                (describe (EntryDiscardedInBb { YnabTransactionId = Some "x" }))
                "In BB verworfen (Rückgängig), in YNAB gelöscht"
                "mit Ziel"
            Expect.equal (describe (EntryDeletedInBb { deletedPayload with YnabTransactionId = None })) "In BB gelöscht" "Löschen"
            Expect.equal
                (describe (EntryRestoredInBb { OldYnabTransactionId = None; NewYnabTransactionId = None; NewImportId = None }))
                "In BB wiederhergestellt"
                "Wiederherstellen"
    ]

/// Ohne YNAB-Ziel: der Befehl bekommt keinen YNAB-Port. Der Spiegel-Auslöser zählt.
let private deleteWithoutTarget (triggers: int ref) (entryId: EntryId) =
    deleteEntry at None (fun () -> triggers.Value <- triggers.Value + 1) entryId |> Async.RunSynchronously

let private restoreWithoutTarget (triggers: int ref) (entryId: EntryId) =
    restoreDeletedEntry at None (fun () -> triggers.Value <- triggers.Value + 1) entryId |> Async.RunSynchronously

/// Mit YNAB-Ziel, aber der POST wirft: belegt, dass ein Weg YNAB nicht fragt.
let private throwingCreate : Ynab.SplitReplacement -> Async<YnabResult<string>> = fun _ -> failwith "YNAB-POST darf nicht laufen"

/// Eine in BB erfasste Buchung, deren Push scheiterte: nicht mit YNAB verknüpft.
let private seedUnlinked (account: Account) : EntryId =
    let entryId = newEntryId ()
    let input : CashExpenseInput =
        { AccountId = account.Ledger; Date = DateTime(2026, 11, 9); Amount = eur -3m; Payee = Some "Kiosk"; Memo = None; Category = None }
    addCashExpense UserInBb at entryId (Some (fun () -> async.Return (Error (YnabError.NetworkError "weg")))) ignore input
    |> Async.RunSynchronously
    |> ignore
    entryId

[<Tests>]
let withoutTargetCommandTests =
    let testCase name body =
        testCase name (fun () ->
            global.Persistence.initializeDatabase ()
            initializeLedgerSchema ()
            body ())
    /// Lehnt ab: genau der Satz, kein Ereignis, kein Spiegel.
    let expectRefused (command: int ref -> EntryId -> Result<unit, string>) (expected: string) (label: string) (entryId: EntryId) =
        let before = eventsOf entryId |> List.length
        let triggers = ref 0
        Expect.equal (command triggers entryId) (Error expected) label
        Expect.equal (eventsOf entryId |> List.length) before $"{label}: kein Ereignis"
        Expect.equal triggers.Value 0 $"{label}: kein Spiegel"
    let types (entryId: EntryId) = eventsOf entryId |> List.map (fun r -> r.EventType)
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Buchung löschen und Rückgängig ohne YNAB-Ziel (Befehle, ledger-t8k2h)" [
        for label, seedOf in [ "verknüpft", (fun account -> seed (observed account (freshYnabId ()) (Some $"BB:{Guid.NewGuid():N}"))); "nicht verknüpft", seedUnlinked ] do
            testCase $"ohne YNAB-Ziel: Löschen und Wiederherstellen schreiben nur in BB ({label})" <| fun () ->
                let account = freshAccount ()
                let entryId = seedOf account
                let linksBefore = linksForEntry entryId |> Async.RunSynchronously
                let before = types entryId
                let triggers = ref 0
                deleteWithoutTarget triggers entryId |> expectOk "Löschen"
                match (eventsOf entryId |> List.last).Event with
                | { Actor = UserInBb; Body = EntryDeletedInBb p } -> Expect.isNone p.YnabTransactionId "ohne YNAB-Id"
                | other -> failtest $"EntryDeletedInBb von Roman erwartet, war {eventTypeName other.Body}"
                Expect.isTrue (entryOf entryId).Removal.IsSome "gilt als gelöscht"
                Expect.equal (balanceOf account) 0m "zählt nicht mehr im Kontostand"
                restoreWithoutTarget triggers entryId |> expectOk "Wiederherstellen"
                Expect.equal (types entryId) (before @ [ "EntryDeletedInBb"; "EntryRestoredInBb" ]) "kein EntryRestoreSentToYnab"
                Expect.equal
                    (eventsOf entryId |> List.last).Event.Body
                    (EntryRestoredInBb { OldYnabTransactionId = None; NewYnabTransactionId = None; NewImportId = None })
                    "ohne YNAB-Ids"
                Expect.isFalse (entryOf entryId).Removal.IsSome "wiederhergestellt"
                let linksAfter = linksForEntry entryId |> Async.RunSynchronously
                Expect.equal (currentYnabTransactionId linksAfter) (currentYnabTransactionId linksBefore) "dieselbe aktuelle YNAB-Id"
                Expect.isFalse (linksAfter |> List.exists (fun l -> l.System = YnabSupersededSystem)) "nichts abgelöst"
                Expect.equal linksAfter linksBefore "keine neue Verknüpfung"
                Expect.equal triggers.Value 0 "kein Spiegel"

        // Seit ledger-n2c7d löscht BB ohne Ziel einen ganzen Übertrag samt anderer Seite, wenn es sie als Partner führt
        // (LedgerTransferPairWithoutYnabTests). Hier zeigt nur die Gegenseite auf die Quelle, die Quelle nicht zurück:
        // die andere Seite ist unbekannt, Löschen lehnt an beiden ab. Wiederherstellen ohne Ziel lehnt seit ledger-w4r8t mit
        // demselben Satz ab: allein zurückgeholt stünde eine Seite ohne Gegenbuchung im Kassenbuch.
        testCase "ohne YNAB-Ziel lehnen Löschen ohne bekannte andere Seite und Wiederherstellen einen ganzen Übertrag auf beiden Seiten ab" <| fun () ->
            let account = freshAccount ()
            let other = freshAccount ()
            let source =
                seed { observed account (freshYnabId ()) None with
                        Category = None; Payee = Some "Transfer : Tagesgeld"; TransferAccountId = Some other.Ledger }
            // Die Gegenseite, nur über die Gegenbuchung als Übertrag erkennbar.
            let counterpart = seed { observed other (freshYnabId ()) None with Category = None; Amount = eur 42.80m }
            appendAndApply [
                { EntryId = counterpart; OccurredAt = at; Actor = YnabMirror
                  Body = EntryTransferCounterpartObservedInYnab { CounterpartEntryId = source; CounterpartYnabTransactionId = "ynab-quelle" } }
            ]
            |> Async.RunSynchronously
            expectRefused deleteWithoutTarget "BB kennt die andere Seite dieses Übertrags nicht." "Quelle" source
            expectRefused deleteWithoutTarget "BB kennt die andere Seite dieses Übertrags nicht." "Gegenseite" counterpart
            // Mit Ziel gelöscht, ohne Ziel wiederhergestellt: abgelehnt, die Gegenbuchung bliebe verwaist.
            for entryId in [ source; counterpart ] do
                delete (Probe()) entryId |> expectOk "Löschen mit Ziel"
                expectRefused restoreWithoutTarget "BB kennt die andere Seite dieses Übertrags nicht." "Wiederherstellen" entryId
                Expect.isTrue (entryOf entryId).Removal.IsSome "bleibt gelöscht"

        // Seit ledger-s2f8v führt BB die Gegenbuchungen der Übertragszeilen ohne Ziel selbst
        // (LedgerSplitTransferWithoutYnabTests). Hier kennt BB zur Übertragszeile keine Gegenbuchung (Alt-Split), Löschen
        // und Wiederherstellen lehnen deshalb weiter ab, mit dem neuen Satz.
        testCase "ohne YNAB-Ziel lehnen Löschen und Wiederherstellen eine Buchung mit Übertragszeile ohne bekannte Gegenbuchung ab" <| fun () ->
            let account = freshAccount ()
            let splits = [ line food -20.00m; { Target = ToTransfer (YnabAccountId (Guid.NewGuid()), "Bargeld"); Amount = eur -22.80m; Memo = None } ]
            let entryId = seed { observed account (freshYnabId ()) None with Category = None; Splits = splits }
            expectRefused deleteWithoutTarget "BB kennt die Gegenbuchung dieser Übertragszeile nicht." "Löschen" entryId
            delete (Probe()) entryId |> expectOk "Löschen mit Ziel"
            expectRefused
                restoreWithoutTarget
                "BB kennt die Gegenbuchung dieser Übertragszeile nicht."
                "Wiederherstellen"
                entryId

        testCase "ohne YNAB-Ziel bleiben abgeglichen, schon gelöscht, wartend und offener Ersatz gesperrt, der offene Ersatz mit eigenem Satz" <| fun () ->
            let account = freshAccount ()
            let reconciled = seed { observed account (freshYnabId ()) None with Cleared = Reconciled }
            expectRefused deleteWithoutTarget entryDeleteReconciledText "abgeglichen" reconciled
            let deletedInYnab = seed (observed account (freshYnabId ()) None)
            appendAndApply [ { EntryId = deletedInYnab; OccurredAt = at; Actor = YnabMirror; Body = EntryDeletionObservedInYnab } ]
            |> Async.RunSynchronously
            expectRefused deleteWithoutTarget (removedRefusalText RemovedInYnab) "schon gelöscht" deletedInYnab
            expectRefused restoreWithoutTarget entryRestoreNotDeletedInBbText "in YNAB gelöscht, nicht in BB" deletedInYnab
            let notDeleted = seed (observed account (freshYnabId ()) None)
            expectRefused restoreWithoutTarget entryRestoreNotDeletedInBbText "nicht gelöscht" notDeleted
            let held = seedHeld account
            expectRefused deleteWithoutTarget possibleDuplicateLockedText "wartend, Löschen" held
            expectRefused restoreWithoutTarget possibleDuplicateLockedText "wartend, Wiederherstellen" held
            let oldId = freshYnabId ()
            let replacing = seed (observed account oldId (Some $"BB:{Guid.NewGuid():N}"))
            appendAndApply [
                { EntryId = replacing; OccurredAt = at; Actor = UserInBb
                  Body = EntryReplacementSentToYnab { OldYnabTransactionId = oldId; NewImportId = $"BB:t8k2h-{Guid.NewGuid():N}:r1" } }
            ]
            |> Async.RunSynchronously
            expectRefused deleteWithoutTarget "Der Ersatz ist in YNAB noch nicht bestätigt. Das geht erst wieder mit YNAB." "offener Ersatz, Löschen" replacing
            // ynab-sync-hvgyk: nach dem Umschalten auf „ohne YNAB“ ein Satz ohne YNAB.
            withWithoutYnab (fun () ->
                expectRefused deleteWithoutTarget "Die Aufteilung ist nicht abgeschlossen. Verwerfen, Löschen und Wiederherstellen gehen deshalb nicht." "offener Ersatz, Löschen, nach dem Umschalten" replacing)
            // Offenes Wiederherstellen: der POST ging hinaus, YNAB lehnte ab; ohne Ziel kein zweites Senden und
            // kein Wiederherstellen nur in BB, der Spiegel fände die Ersatzbuchung später noch.
            let restoring = seed (observed account (freshYnabId ()) (Some $"BB:{Guid.NewGuid():N}"))
            let probe = Probe(CreateHttp = Some (HttpStatusCode.BadRequest, """{"error":{"id":"400"}}"""))
            delete probe restoring |> expectOk "Löschen mit Ziel"
            Expect.isError (restore probe restoring) "POST abgelehnt"
            Expect.isSome (entryOf restoring).PendingReplacement "Wiederherstellen offen"
            expectRefused restoreWithoutTarget "Der Ersatz ist in YNAB noch nicht bestätigt. Das geht erst wieder mit YNAB." "offener Ersatz, Wiederherstellen" restoring
            withWithoutYnab (fun () ->
                expectRefused
                    restoreWithoutTarget
                    "Die Aufteilung ist nicht abgeschlossen. Verwerfen, Löschen und Wiederherstellen gehen deshalb nicht."
                    "offener Ersatz, Wiederherstellen, nach dem Umschalten"
                    restoring)

        testCase "mit YNAB-Ziel stellt BB eine ohne YNAB gelöschte Buchung nur in BB wieder her, ohne POST" <| fun () ->
            let account = freshAccount ()
            let ynabId = freshYnabId ()
            let entryId = seed (observed account ynabId (Some $"BB:{Guid.NewGuid():N}"))
            deleteWithoutTarget (ref 0) entryId |> expectOk "Löschen ohne Ziel"
            let triggers = ref 0
            restoreDeletedEntry at (Some throwingCreate) (fun () -> triggers.Value <- triggers.Value + 1) entryId
            |> Async.RunSynchronously
            |> expectOk "Wiederherstellen mit Ziel"
            Expect.equal
                (eventsOf entryId |> List.last).Event.Body
                (EntryRestoredInBb { OldYnabTransactionId = None; NewYnabTransactionId = None; NewImportId = None })
                "ohne neue Id"
            Expect.isFalse (eventsOf entryId |> List.exists (fun r -> r.EventType = "EntryRestoreSentToYnab")) "nichts gesendet"
            Expect.equal (currentYnabTransactionId (linksForEntry entryId |> Async.RunSynchronously)) (Some ynabId) "die alte Id gilt"
            // Nichts ging zu YNAB hinaus, der Spiegel hat nichts nachzuziehen.
            Expect.equal triggers.Value 0 "kein Spiegel"

        testCase "ohne YNAB-Ziel hält Löschen bei halbem Split-Ersatz die in YNAB schon gelöschte Id fest, Wiederherstellen mit Ziel legt neu an" <| fun () ->
            // Bug (Review ledger-t8k2h): bei halbem Split-Ersatz (DELETE gelungen, POST offen) schrieb das
            // Löschen ohne Ziel `EntryDeletedInBb` ohne YNAB-Id. Ein späteres Wiederherstellen mit Ziel nahm
            // dann den Weg ohne POST, die Buchung fehlte in YNAB.
            let account = freshAccount ()
            let ynabId = freshYnabId ()
            let splits = [ line food -20m; line drug -22.80m ]
            let entryId = seed { observed account ynabId (Some $"BB:{Guid.NewGuid():N}") with Category = None; Splits = splits }
            appendAndApply [
                { EntryId = entryId; OccurredAt = at; Actor = UserInBb
                  Body =
                    EntryCategorizationWriteBackFailed {
                        Reason = "POST gescheitert"; BaselineCategory = None; BaselineSplits = splits
                        YnabDeletedTransactionId = Some ynabId; BaselineTransferAccountId = None } }
            ]
            |> Async.RunSynchronously
            let triggers = ref 0
            deleteWithoutTarget triggers entryId |> expectOk "Löschen ohne Ziel"
            match (eventsOf entryId |> List.last).Event.Body with
            | EntryDeletedInBb p -> Expect.equal p.YnabTransactionId (Some ynabId) "gelöschte Id im Ereignis"
            | other -> failtest $"EntryDeletedInBb erwartet, war {eventTypeName other}"
            Expect.equal triggers.Value 0 "kein Spiegel"
            let probe = Probe()
            restore probe entryId |> expectOk "Wiederherstellen mit Ziel"
            Expect.equal (List.exactlyOne probe.Creates).Splits splits "Neuanlage per POST mit den BB-Zeilen"
            Expect.isTrue
                (eventsOf entryId |> List.exists (fun r -> r.EventType = "EntryRestoreSentToYnab"))
                "das Senden steht im Log"
            Expect.isFalse (entryOf entryId).Removal.IsSome "wiederhergestellt"

        testCase "ohne YNAB-Ziel lehnt Wiederherstellen ab, wenn nur das Lösch-Ereignis einen Übertrag trägt" <| fun () ->
            // Zustand und Lösch-Ereignis unterscheiden sich, wenn der Spiegel eine ohne YNAB gelöschte Buchung
            // danach noch ändert. Die Prüfung am Ereignis greift dann allein: ein ganzer Übertrag ohne Partner gilt als
            // Übertrag mit unbekannter anderer Seite (ledger-w4r8t), eine Übertragszeile als Zeile ohne bekannte
            // Gegenbuchung (ledger-s2f8v).
            let account = freshAccount ()
            let deletedWith (payload: EntryDeletedInBbPayload) =
                let entryId = seed (observed account (freshYnabId ()) None)
                appendAndApply [ { EntryId = entryId; OccurredAt = at; Actor = UserInBb; Body = EntryDeletedInBb payload } ]
                |> Async.RunSynchronously
                entryId
            let wholeTransfer =
                deletedWith { deletedPayload with YnabTransactionId = None; Category = None; TransferAccountId = Some (Ledger.Events.LedgerAccountId (Guid.NewGuid())) }
            let transferLine =
                deletedWith
                    { deletedPayload with
                        YnabTransactionId = None; Category = None
                        Splits = [ line food -20.00m; { Target = ToTransfer (YnabAccountId (Guid.NewGuid()), "Bargeld"); Amount = eur -22.80m; Memo = None } ] }
            for label, entryId, expected in
                [ "Übertrag im Ereignis", wholeTransfer, transferPartnerUnknownReason
                  "Übertragszeile im Ereignis", transferLine, splitCounterpartUnknownReason ] do
                let entry = entryOf entryId
                Expect.isTrue
                    (entry.TransferAccountId.IsNone && entry.TransferEntryId.IsNone && entry.SplitTransferCounterparts.IsEmpty
                     && List.isEmpty entry.Splits)
                    $"{label}: Zustand ohne Übertrag"
                expectRefused restoreWithoutTarget expected label entryId
                Expect.isTrue (entryOf entryId).Removal.IsSome $"{label}: bleibt gelöscht"

        // Bis ledger-s2f8v lehnte Löschen ohne Ziel jede Buchung mit Split-Zuordnung ab. Seit BB die Gegenbuchungen führt,
        // zählt die Zuordnung nur, wo sie auf eine bekannte Gegenbuchung zeigt; ohne Übertragszeile fehlt keine.
        testCase "ohne YNAB-Ziel löscht BB eine Buchung, deren Split-Zuordnung auf keine bekannte Gegenbuchung zeigt, ohne weiteres Ereignis" <| fun () ->
            let account = freshAccount ()
            let entryId = seed (observed account (freshYnabId ()) None)
            appendAndApply [
                { EntryId = entryId; OccurredAt = at; Actor = YnabMirror
                  Body =
                    EntrySplitTransferCounterpartObservedInYnab {
                        YnabSubtransactionId = "sub-t8k2h"; CounterpartEntryId = newEntryId ()
                        CounterpartYnabTransactionId = freshYnabId (); SplitAmount = eur -10m } }
            ]
            |> Async.RunSynchronously
            let triggers = ref 0
            deleteWithoutTarget triggers entryId |> expectOk "Löschen"
            Expect.equal (eventsOf entryId |> List.last).EventType "EntryDeletedInBb" "gelöscht"
            Expect.isTrue (entryOf entryId).Removal.IsSome "gilt als gelöscht"
            Expect.equal triggers.Value 0 "kein Spiegel"

        testCase "ohne YNAB-Ziel gehen Verwerfen, Löschen und Wiederherstellen auch auf einem Konto ohne YNAB-Konto" <| fun () ->
            // Das künftige Normalkonto (`BbOwned`): BB fragt nach keinem YNAB-Konto.
            let ledger = LedgerAccountId (Guid.NewGuid())
            saveAccount { Id = ledger; Name = "Haushaltskasse"; Kind = BankAccount; BudgetAxis = InBudget; Link = BbOwned; Closed = false }
            |> Async.RunSynchronously
            // In BB erfasst, wie `addLedgerBooking` ohne Ziel schreibt (das Erfassen selbst verlangt heute ein Konto mit
            // YNAB-Konto, `resolveLedgerBookingAccounts`).
            let captured () =
                let entryId = newEntryId ()
                appendAndApply [
                    { EntryId = entryId; OccurredAt = at; Actor = UserInBb
                      Body =
                        CashExpenseAdded {
                            AccountId = ledger; Date = DateTime(2026, 11, 9); Amount = eur -3m; Payee = Some "Kiosk"; Memo = None
                            Category = None; Cleared = Uncleared; Approved = false; ImportId = None } }
                ]
                |> Async.RunSynchronously
                entryId
            let triggers = ref 0
            let toDiscard = captured ()
            discardCapturedBooking at loadEntryOrigin None (fun () -> triggers.Value <- triggers.Value + 1) toDiscard
            |> Async.RunSynchronously
            |> expectOk "Verwerfen"
            Expect.equal (eventsOf toDiscard |> List.last).Event.Body (EntryDiscardedInBb { YnabTransactionId = None }) "verworfen"
            let toDelete = captured ()
            deleteWithoutTarget triggers toDelete |> expectOk "Löschen"
            Expect.isTrue (entryOf toDelete).Removal.IsSome "gelöscht"
            restoreWithoutTarget triggers toDelete |> expectOk "Wiederherstellen"
            Expect.isFalse (entryOf toDelete).Removal.IsSome "wiederhergestellt"
            Expect.equal triggers.Value 0 "kein Spiegel"
    ]

// ============================================
// Schreib-Sperre gegen den Spiegel-Lauf (ADR 0055 Punkt 6, ledger-kfd5m)
// ============================================
//
// Ohne Sperre sähe ein Spiegel-Lauf zwischen DELETE und Ereignis die Löschung in YNAB und
// schriebe `EntryDeletionObservedInYnab` (Actor `YnabMirror`) statt des BB-Ereignisses, bzw. zwischen
// POST und Ereignis die neue YNAB-Buchung ohne Partner und legte eine zweite Buchung an.

[<Tests>]
let deletionWriteGuardTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            body ())

    let waitsForMirror (entryId: EntryId) (probe: Probe) (command: Async<'a>) : 'a =
        let before = eventsOf entryId |> List.map (fun r -> r.EventType)
        LedgerWriteGuardProbe.commandWaitsForMirror
            (fun () ->
                Expect.equal (eventsOf entryId |> List.map (fun r -> r.EventType)) before "noch kein Ereignis während des Laufs"
                Expect.isEmpty probe.Deletes "noch kein DELETE"
                Expect.isEmpty probe.Creates "noch kein POST")
            command

    // Geteilt: die In-Memory-DB (`TestGroups.InMemoryDb`), dazu die prozessweite Schreib-Sperre: jeder Fall hält
    // einen Spiegel-Lauf fest, und Listen, die über alle Buchungen zählen, sähen seine Buchungen.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Buchung löschen: Schreib-Sperre" [
        testCase "Löschen während eines Spiegel-Laufs ruft DELETE und schreibt EntryDeletedInBb erst nach dem Lauf" <| fun () ->
            let account = freshAccount ()
            let entryId = seed (observed account (freshYnabId ()) None)
            let probe = Probe()
            waitsForMirror entryId probe (deleteEntry at (Some probe.Delete) probe.Trigger entryId) |> expectOk "Löschen"
            Expect.equal probe.Deletes.Length 1 "ein DELETE nach dem Lauf"
            Expect.equal (eventsOf entryId |> List.last).EventType "EntryDeletedInBb" "Ereignis nach dem Lauf"

        testCase "Wiederherstellen während eines Spiegel-Laufs ruft POST und schreibt EntryRestoredInBb erst nach dem Lauf" <| fun () ->
            let account = freshAccount ()
            let entryId = seed (observed account (freshYnabId ()) None)
            delete (Probe()) entryId |> expectOk "Löschen"
            let probe = Probe()
            waitsForMirror entryId probe (restoreDeletedEntry at (Some probe.Create) probe.Trigger entryId) |> expectOk "Wiederherstellen"
            Expect.equal probe.Creates.Length 1 "ein POST nach dem Lauf"
            Expect.equal (eventsOf entryId |> List.last).EventType "EntryRestoredInBb" "Ereignis nach dem Lauf"

        testCase "der Spiegel-Auslöser nach dem Löschen läuft erst nach Freigabe der Sperre" <| fun () ->
            let account = freshAccount ()
            let entryId = seed (observed account (freshYnabId ()) None)
            let probe = Probe()
            let trigger = LedgerWriteGuardProbe.SyncMirrorTrigger(2000)
            LedgerWriteGuardProbe.serialized (fun () ->
                let run = Async.StartAsTask(deleteEntry at (Some probe.Delete) trigger.Trigger entryId)
                Expect.isTrue (run.Wait 10000) "Befehl beendet"
                run.Result |> expectOk "Löschen")
            Expect.equal trigger.FinishedInTime (Some true) "der Lauf des Auslösers endet in der Frist, die Sperre ist schon frei"

        testCase "der Spiegel-Auslöser nach dem Wiederherstellen läuft erst nach Freigabe der Sperre" <| fun () ->
            let account = freshAccount ()
            let entryId = seed (observed account (freshYnabId ()) None)
            delete (Probe()) entryId |> expectOk "Löschen"
            let probe = Probe()
            let trigger = LedgerWriteGuardProbe.SyncMirrorTrigger(2000)
            LedgerWriteGuardProbe.serialized (fun () ->
                let run = Async.StartAsTask(restoreDeletedEntry at (Some probe.Create) trigger.Trigger entryId)
                Expect.isTrue (run.Wait 10000) "Befehl beendet"
                run.Result |> expectOk "Wiederherstellen")
            Expect.equal trigger.FinishedInTime (Some true) "der Lauf des Auslösers endet in der Frist, die Sperre ist schon frei"
    ]

// ============================================
// Spiegel nach Löschen und Wiederherstellen
// ============================================

[<Tests>]
let deletionMirrorTests =
    let testCase name body =
        testCase name (fun () ->
            global.Persistence.initializeDatabase ()
            initializeLedgerSchema ()
            body ())
    let deletion (account: Account) (ynabId: string) : YnabObservation = {
        YnabTransactionId = ynabId
        AccountId = account.Ynab
        ImportId = None
        Date = DateTime(2026, 11, 3, 0, 0, 0, DateTimeKind.Utc)
        Amount = eur -42.80m
        Payee = Some "Rewe Markt"
        Memo = Some "Wocheneinkauf"
        Category = Some food
        Splits = []
        MatchedYnabTransactionId = None
        SplitTransfers = []
        Cleared = Cleared
        TransferAccountId = None
        TransferYnabTransactionId = None
        Deleted = true
        Approved = true
        FlagColor = Some "purple"
        FlagName = None
    }
    let runWith (account: Account) (observations: YnabObservation list) =
        let fetchers : MirrorFetchers = {
            emptyMirrorFetchers with
                FetchAccounts =
                    fun _ ->
                        async { return Ok { Accounts = [ { AccountId = account.Ynab; Name = "Girokonto"; Closed = false; Deleted = false; TransferPayeeId = None } ]; ServerKnowledge = 1L } }
                FetchTransactions = fun _ -> async { return Ok { Observations = observations; ServerKnowledge = 1L } }
        }
        match runMirror at fetchers (YnabBudgetId "budget-z6sya") |> Async.RunSynchronously with
        | Ok summary -> summary
        | Error e -> failtest $"Spiegel sollte gelingen, war: {e}"
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Buchung löschen: Spiegel (ledger-z6sya)" [
        testCase "nach EntryDeletedInBb ändert die Beobachtung der Löschung den Zustand nicht" <| fun () ->
            let account = freshAccount ()
            let ynabId = freshYnabId ()
            let entryId = seed (observed account ynabId None)
            delete (Probe()) entryId |> expectOk "Löschen"
            let stateBefore = entryOf entryId
            let eventsBefore = eventsOf entryId |> List.length
            let summary = runWith account [ deletion account ynabId ]
            Expect.equal summary.DeletedEntries 0 "keine neue Löschung"
            Expect.equal (eventsOf entryId |> List.length) eventsBefore "kein Ereignis"
            Expect.equal (entryOf entryId) stateBefore "Zustand gleich"

        testCase "Kaputt (ledger-f8bjm): Wiederherstellen legt an, Antwort geht verloren; der Spiegel ordnet die Neuanlage der bestehenden Buchung zu" <| fun () ->
            let account = freshAccount ()
            let oldId = freshYnabId ()
            let entryId = seed (observed account oldId (Some "BB:f8bjm-1"))
            let probe = Probe()
            delete probe entryId |> expectOk "Löschen"
            probe.CreateResult <- Some (Error (YnabError.NetworkError "Zeitüberschreitung"))
            match restore probe entryId with
            | Error _ -> ()
            | Ok () -> failtest "die verlorene Antwort ist ein Fehler"
            let request = List.exactlyOne probe.Creates
            Expect.equal request.ImportId (Some "BB:f8bjm-1:r1") "Ersatz-import_id im POST"

            // YNAB hat angelegt: der Spiegel sieht die neue Buchung.
            let newId = freshYnabId ()
            let summary = runWith account [ { deletion account newId with Deleted = false; ImportId = request.ImportId } ]

            Expect.equal summary.NewEntries 0 "keine neue Kassenbuch-Buchung"
            Expect.equal (findEntryByLink YnabSystem newId |> Async.RunSynchronously) (Some entryId) "neue YNAB-Id an der bestehenden Buchung"
            let links = linksForEntry entryId |> Async.RunSynchronously
            Expect.equal (currentYnabTransactionId links) (Some newId) "die neue Id gilt"
            Expect.isFalse (entryOf entryId).Removal.IsSome "wieder sichtbar"
            Expect.equal (balanceOf account) -42.80m "zählt wieder im Kontostand"
            let (EntryId guid) = entryId
            let history = Ledger.QueryHandlers.getEntryHistory guid |> Async.RunSynchronously
            Expect.isTrue
                (history |> List.exists (fun l -> l.Description = "In BB wiederhergestellt"))
                "Historie zeigt das Wiederherstellen in BB"

        testCase "Kaputt (ledger-f8bjm): ein zweites Rückgängig nach verlorener Antwort, 409 heißt angekommen" <| fun () ->
            let account = freshAccount ()
            let entryId = seed (observed account (freshYnabId ()) (Some "BB:f8bjm-2"))
            let probe = Probe()
            delete probe entryId |> expectOk "Löschen"
            probe.CreateResult <- Some (Error (YnabError.NetworkError "Zeitüberschreitung"))
            restore probe entryId |> ignore
            let triggersBefore = probe.MirrorTriggers
            // ledger-f8bjm, Iteration 3: das 409 kommt über den echten Adapter.
            probe.CreateHttp <- Some (HttpStatusCode.Conflict, """{"error":{"id":"409","detail":"same import_id"}}""")
            restore probe entryId |> expectOk "zweites Rückgängig"
            Expect.equal (probe.Creates |> List.map (fun r -> r.ImportId)) [ Some "BB:f8bjm-2:r1"; Some "BB:f8bjm-2:r1" ] "dieselbe Ersatz-import_id"
            Expect.equal probe.MirrorTriggers (triggersBefore + 1) "Spiegel angestoßen"

            let newId = freshYnabId ()
            let summary = runWith account [ { deletion account newId with Deleted = false; ImportId = Some "BB:f8bjm-2:r1" } ]
            Expect.equal summary.NewEntries 0 "keine neue Kassenbuch-Buchung"
            Expect.isFalse (entryOf entryId).Removal.IsSome "wieder sichtbar"
            let links = linksForEntry entryId |> Async.RunSynchronously
            Expect.equal (currentYnabTransactionId links) (Some newId) "nach dem Spiegel verknüpft"

        testCase "nach dem Wiederherstellen setzt die Löschung der alten Id keinen Löschgrund" <| fun () ->
            let account = freshAccount ()
            let oldId = freshYnabId ()
            let entryId = seed (observed account oldId None)
            let probe = Probe()
            delete probe entryId |> expectOk "Löschen"
            restore probe entryId |> expectOk "Wiederherstellen"
            runWith account [ deletion account oldId ] |> ignore
            Expect.isFalse (entryOf entryId).Removal.IsSome "kein Löschgrund"
            Expect.isFalse
                (eventsOf entryId |> List.exists (fun r -> r.Event.Body = EntryDeletionObservedInYnab))
                "kein Lösch-Ereignis"
    ]

// ============================================
// API-Wege mit Fake-Ports
// ============================================

[<Tests>]
let deletionApiTests =
    let ports (calls: ResizeArray<string>) : Server.Api.EntryDeletionPorts = {
        Setting = fun key -> async.Return (Map.tryFind key (Map [ "ynab_token", "tok"; "ynab_default_budget_id", "bud" ]))
        Delete = fun token (YnabBudgetId budget) id -> async { calls.Add $"DELETE {token} {budget} {id}"; return Ok () }
        Create = fun token (YnabBudgetId budget) _ -> async { calls.Add $"POST {token} {budget}"; return Ok "ynab-api-neu" }
        TriggerMirror = ignore
    }
    let testCase name body =
        testCase name (fun () ->
            global.Persistence.initializeDatabase ()
            initializeLedgerSchema ()
            body ())
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Buchung löschen: API (ledger-z6sya)" [
        testCase "deleteEntryWith und restoreDeletedEntryWith reichen Token und Budget aus den Settings weiter" <| fun () ->
            let account = freshAccount ()
            let entryId = seed (observed account "ynab-api-alt" None)
            let (EntryId id) = entryId
            let calls = ResizeArray()
            Server.Api.deleteEntryWith (ports calls) at id |> Async.RunSynchronously |> expectOk "Löschen"
            Server.Api.restoreDeletedEntryWith (ports calls) at id |> Async.RunSynchronously |> expectOk "Wiederherstellen"
            Expect.equal (List.ofSeq calls) [ "DELETE tok bud ynab-api-alt"; "POST tok bud" ] "Aufrufe"

        // ledger-t8k2h: vorher brach der Adapter ohne Token und Budget mit „YNAB ist nicht vollständig eingerichtet“ ab.
        testCase "ohne YNAB-Ziel: Löschen und Wiederherstellen gelingen ohne Aufruf" <| fun () ->
            let account = freshAccount ()
            let ynabId = freshYnabId ()
            let entryId = seed (observed account ynabId None)
            let (EntryId id) = entryId
            let throwing : Server.Api.EntryDeletionPorts = {
                Setting = fun _ -> async.Return None
                Delete = fun _ _ _ -> failwith "YNAB-DELETE darf nicht laufen"
                Create = fun _ _ _ -> failwith "YNAB-POST darf nicht laufen"
                TriggerMirror = fun () -> failwith "kein Spiegel ohne Ziel"
            }
            Server.Api.deleteEntryWith throwing at id |> Async.RunSynchronously |> expectOk "Löschen"
            match (eventsOf entryId |> List.last).Event.Body with
            | EntryDeletedInBb p -> Expect.isNone p.YnabTransactionId "ohne YNAB-Id"
            | other -> failtest $"EntryDeletedInBb erwartet, war {eventTypeName other}"
            Server.Api.restoreDeletedEntryWith throwing at id |> Async.RunSynchronously |> expectOk "Wiederherstellen"
            Expect.equal
                (eventsOf entryId |> List.last).Event.Body
                (EntryRestoredInBb { OldYnabTransactionId = None; NewYnabTransactionId = None; NewImportId = None })
                "ohne YNAB-Ids"
            Expect.equal (currentYnabTransactionId (linksForEntry entryId |> Async.RunSynchronously)) (Some ynabId) "die alte Id gilt"
    ]

// ============================================
// JSON-Vertrag der Neuanlage eines Übertrags
// ============================================

[<Tests>]
let restoreBodyTests =
    let target = YnabAccountId (Guid.Parse "0195c000-0000-7000-8000-00000000e6b1")
    let payeeGuid = Guid.Parse "0195c000-0000-7000-8000-00000000e6c1"
    let request : Ynab.SplitReplacement = {
        AccountId = YnabAccountId (Guid.Parse "0195c000-0000-7000-8000-00000000e6d1")
        Date = DateTime(2026, 11, 3)
        Amount = eur -500m
        Payee = Some "Transfer : Tagesgeld"
        Memo = None
        FlagColor = None
        Cleared = "cleared"
        Approved = true
        ImportId = None
        CategoryId = None
        Splits = []
        TransferAccountId = Some target
    }
    testList "Buchung löschen: Neuanlage eines Übertrags (ledger-z6sya)" [
        testCase "ein Übertrag geht mit der Übertrags-Payee als payee_id hinaus, ohne payee_name" <| fun () ->
            match Ynab.buildReplacementBody (Map [ target, YnabPayeeId payeeGuid ]) request with
            | Error _ -> failtest "Body erwartet"
            | Ok json ->
                let tx = Decode.fromString (Decode.field "transaction" Decode.value) json |> Result.toOption |> Option.get
                Expect.equal (Decode.fromValue "$" (Decode.field "payee_id" Decode.guid) tx) (Ok payeeGuid) "payee_id"
                Expect.isError (Decode.fromValue "$" (Decode.field "payee_name" Decode.string) tx) "kein payee_name"
                Expect.equal (Decode.fromValue "$" (Decode.field "amount" Decode.int) tx) (Ok -500000) "Milliunits als Zahl"

        testCase "ohne Übertrags-Payee für das Ziel: Fehler mit dem Zielkonto" <| fun () ->
            Expect.equal (Ynab.buildReplacementBody Map.empty request) (Error target) "Zielkonto"
    ]

// ============================================
// Wiederherstellen einer in BB erfassten Buchung (ledger-ay81j, Owner-Entscheidung 2026-11-13)
// ============================================

/// Der Stamm einer in BB erfassten Buchung: `BB:` und die EntryId ohne Bindestriche (35 Zeichen).
let private capturedStemOf (EntryId g) = $"BB:{g:N}"

/// Die erste Ersatz-import_id einer erfassten Buchung: der Stamm auf 33 Zeichen gekürzt, damit mit `:r1`
/// höchstens 36 bleiben (ledger-m7k2d).
let private firstReplacementIdOf (entryId: EntryId) = (capturedStemOf entryId).Substring(0, 33) + ":r1"

/// Eine in BB erfasste, mit YNAB verknüpfte Buchung, mit der alten festen `BB:<EntryId>` aus der Zeit vor
/// ledger-ay81j oder ohne import_id.
let private seedCaptured (account: Account) (ynabId: string) (withOldImportId: bool) : EntryId =
    let entryId = newEntryId ()
    appendAndApply [
        { EntryId = entryId; OccurredAt = at; Actor = Bob
          Body =
            CashExpenseAdded {
                AccountId = account.Ledger; Date = DateTime(2026, 11, 3, 0, 0, 0, DateTimeKind.Utc); Amount = eur -7.50m
                Payee = Some "Kiosk"; Memo = None; Category = Some food; Cleared = Uncleared; Approved = false
                ImportId = if withOldImportId then Some (capturedStemOf entryId) else None } }
        { EntryId = entryId; OccurredAt = at; Actor = Bob; Body = EntryLinkedToYnab { YnabTransactionId = ynabId } }
    ]
    |> Async.RunSynchronously
    entryId

[<Tests>]
let capturedRestoreTests =
    let testCase name body =
        testCase name (fun () ->
            global.Persistence.initializeDatabase ()
            initializeLedgerSchema ()
            body ())
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Buchung wiederherstellen: in BB erfasst (ledger-ay81j)" [
        testCase "Erfasst: das Wiederherstellen geht mit BB:<EntryId>:r1 und EntryRestoreSentToYnab, mit und ohne alte Verknüpfung" <| fun () ->
            for withOldImportId in [ true; false ] do
                let account = freshAccount ()
                let oldYnab = freshYnabId ()
                let entryId = seedCaptured account oldYnab withOldImportId
                let replacementId = firstReplacementIdOf entryId
                let probe = Probe(CreateResult = Some (Ok $"ynab-ay81j-{Guid.NewGuid()}"))
                delete probe entryId |> expectOk "Löschen"
                restore probe entryId |> expectOk "Wiederherstellen"
                Expect.equal (probe.Creates |> List.map (fun r -> r.ImportId)) [ Some replacementId ] $"POST mit :r1 (alte Verknüpfung: {withOldImportId})"
                Expect.isTrue (eventsOf entryId |> List.exists (fun r -> r.EventType = "EntryRestoreSentToYnab")) "vor dem POST im Kassenbuch"

        testCase "Kaputt: erfasst ohne import_id, Wiederherstellen mit verlorener Antwort; das zweite schickt dieselbe :r1, 409 heißt angekommen" <| fun () ->
            // Verhindert eine zweite echte Buchung in YNAB: ohne import_id schickte ein zweites Rückgängig nach
            // verlorener Antwort das POST noch einmal, und YNAB legte die Buchung doppelt an.
            let account = freshAccount ()
            let entryId = seedCaptured account (freshYnabId ()) false
            let replacementId = firstReplacementIdOf entryId
            let probe = Probe(CreateResult = Some (Error (YnabError.NetworkError "Timeout")))
            delete probe entryId |> expectOk "Löschen"
            match restore probe entryId with
            | Error _ -> ()
            | Ok () -> failtest "die verlorene Antwort ist ein Fehler"
            probe.CreateHttp <- Some (HttpStatusCode.Conflict, """{"error":{"id":"409","detail":"same import_id"}}""")
            restore probe entryId |> expectOk "das zweite Rückgängig ist angekommen"
            Expect.equal (probe.Creates |> List.map (fun r -> r.ImportId)) [ Some replacementId; Some replacementId ] "beide POSTs mit derselben :r1"
            Expect.equal probe.MirrorTriggers 2 "Spiegel nach dem Löschen und nach dem Ankommen"
    ]
