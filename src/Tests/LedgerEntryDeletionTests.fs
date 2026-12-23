module LedgerEntryDeletionTests

// Buchung löschen im Detail und Rückgängig (ledger-z6sya, ADR 0092).
//
// Gruppen:
//  * reine Domäne: Codec, `apply`, `linksFrom`, Historien-Sätze, Neuanlage aus dem Ereignis;
//  * die Befehle `deleteEntry` und `restoreDeletedEntry` gegen In-Memory-SQLite (seit ledger-cmd1j ohne YNAB-DELETE
//    und ohne Neuanlage in YNAB, ADR 0119);
//  * die API-Wege `deleteEntryWith` und `restoreDeletedEntryWith`.

open System

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Persistence
open Ledger.CommandHandlers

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

let private delete (entryId: EntryId) =
    deleteEntry (romanAt at) entryId |> Async.RunSynchronously

let private restore (entryId: EntryId) =
    restoreDeletedEntry (romanAt at) entryId |> Async.RunSynchronously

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
                TransferAccountId = Some (Shared.Domain.LedgerAccountId (Guid.NewGuid())); TransferYnabTransactionId = Some "ynab-gegen"
                Approved = true; FlagColor = Some "purple"; FlagName = None
            }
            let fromOldLog = [
                ev YnabMirror (EntryObservedInYnab observedPayload)
                ev YnabMirror (EntryTransferCounterpartObservedInYnab { CounterpartEntryId = counterpart; CounterpartYnabTransactionId = "ynab-gegen" })
                ev romanInBb (EntryMemoWriteBackFailed { Reason = "weg"; BaselineMemo = None })
                ev romanInBb (decoded "EntryDeletedInBb" deletedV1Json)
                ev romanInBb (decoded "EntryRestoredInBb" restoredV1Json)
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
                    EntryId = entryId; OccurredAt = at; Actor = romanInBb
                    Body = EntryRestoredInBb { OldYnabTransactionId = Some "alt"; NewYnabTransactionId = Some "neu"; NewImportId = Some "BB:abc:r1" }
                }
            Expect.equal
                (links |> List.map (fun l -> l.System, l.Value) |> Set.ofList)
                (Set.ofList [ YnabSystem, "neu"; YnabSupersededSystem, "alt"; ImportIdSystem, "BB:abc:r1" ])
                "drei Verknüpfungen"
            Expect.isEmpty (linksFrom { EntryId = entryId; OccurredAt = at; Actor = romanInBb; Body = EntryDeletedInBb deletedPayload }) "Löschen stiftet nichts"

        testCase "Historie: In BB gelöscht und In BB wiederhergestellt, Actor Roman" <| fun () ->
            Expect.equal (Ledger.QueryHandlers.ReadModel.describe (EntryDeletedInBb deletedPayload)) "In BB gelöscht" "Löschen"
            Expect.equal
                (Ledger.QueryHandlers.ReadModel.describe (
                    EntryRestoredInBb { OldYnabTransactionId = Some "a"; NewYnabTransactionId = Some "b"; NewImportId = None }
                ))
                "In BB wiederhergestellt"
                "Wiederherstellen"
            let line =
                Ledger.QueryHandlers.ReadModel.toHistoryLine Map.empty false {
                    Sequence = 2; EventType = "EntryDeletedInBb"; SchemaVersion = 1
                    Event = { EntryId = newEntryId (); OccurredAt = at; Actor = romanInBb; Body = EntryDeletedInBb deletedPayload }
                }
            Expect.equal line.Origin DecidedInBb "Actor Roman (in BB)"

        testCase "pendingDeletionIn: nur ein Löschen ohne folgendes Wiederherstellen zählt" <| fun () ->
            let entryId = newEntryId ()
            let ev body = { EntryId = entryId; OccurredAt = at; Actor = romanInBb; Body = body }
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
                TransferAccountId = Some (Shared.Domain.LedgerAccountId (Guid.NewGuid())); TransferYnabTransactionId = Some "ynab-gegen"
                Approved = true; FlagColor = None; FlagName = None
            }
            let entry =
                replay [
                    ev YnabMirror (EntryObservedInYnab observedPayload)
                    ev YnabMirror (EntryTransferCounterpartObservedInYnab { CounterpartEntryId = counterpart; CounterpartYnabTransactionId = "ynab-gegen" })
                    ev YnabMirror (EntrySplitTransferCounterpartObservedInYnab {
                        YnabSubtransactionId = "sub-1"; CounterpartEntryId = splitCounterpart
                        CounterpartYnabTransactionId = "ynab-gegen-split"; SplitAmount = eur -10m })
                    ev romanInBb (EntryDeletedInBb deletedPayload)
                    ev romanInBb (EntryRestoredInBb { OldYnabTransactionId = Some "ynab-alt"; NewYnabTransactionId = Some "ynab-neu"; NewImportId = None })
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
                    ev romanInBb (EntryCategorizationWriteBackFailed {
                        Reason = "POST gescheitert"; BaselineCategory = None; BaselineSplits = observedPayload.Splits
                        YnabDeletedTransactionId = Some "ynab-alt"; BaselineTransferAccountId = None })
                    ev romanInBb (EntryMemoWriteBackFailed { Reason = "weg"; BaselineMemo = None })
                    ev romanInBb (EntryAmountWriteBackFailed { Reason = "weg"; BaselineAmount = eur -42.80m })
                    ev romanInBb (EntryFlagWriteBackFailed { Reason = "weg"; BaselineFlagColor = None; BaselineFlagName = None })
                    ev romanInBb (EntryReviewMarkWriteBackFailed { Reason = "weg" })
                    ev romanInBb (EntryDeletedInBb deletedPayload)
                    ev romanInBb (EntryRestoredInBb { OldYnabTransactionId = Some "ynab-alt"; NewYnabTransactionId = Some "ynab-neu"; NewImportId = None })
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
        testCase "deleteEntry hält EntryDeletedInBb mit dem Stand vor dem Löschen fest, ohne YNAB-Id" <| fun () ->
            let account = freshAccount ()
            let entryId = seed (observed account (freshYnabId ()) (Some "BB:z6sya-1"))
            let before = balanceOf account
            delete entryId |> expectOk "Löschen"
            let last = eventsOf entryId |> List.last
            Expect.equal last.Event.Actor romanInBb "Actor"
            Expect.equal
                last.Event.Body
                (EntryDeletedInBb { deletedPayload with YnabTransactionId = None; ImportId = Some "BB:z6sya-1" })
                "Ereignis mit dem Stand vor dem Löschen"
            Expect.isTrue (entryOf entryId).Removal.IsSome "gilt als gelöscht"
            Expect.equal before -42.80m "vorher im Kontostand"
            Expect.equal (balanceOf account) 0m "zählt nicht mehr im Kontostand"

        testCase "abgeglichen: abgelehnt ohne Ereignis" <| fun () ->
            let account = freshAccount ()
            let entryId = seed { observed account (freshYnabId ()) None with Cleared = Reconciled }
            let before = eventsOf entryId |> List.length
            Expect.equal (delete entryId) (Error entryDeleteReconciledText) "abgelehnt"
            Expect.equal (eventsOf entryId |> List.length) before "kein Ereignis"

        testCase "schon gelöscht: abgelehnt ohne Ereignis" <| fun () ->
            let account = freshAccount ()
            let entryId = seed (observed account (freshYnabId ()) None)
            appendAndApply [ { EntryId = entryId; OccurredAt = at; Actor = YnabMirror; Body = EntryDeletionObservedInYnab } ]
            |> Async.RunSynchronously
            let before = eventsOf entryId |> List.length
            Expect.equal (delete entryId) (Error (removedRefusalText RemovedDeleted)) "abgelehnt"
            Expect.equal (eventsOf entryId |> List.length) before "kein Ereignis"

        testCase "eine in YNAB gelöschte Buchung lässt sich nicht wiederherstellen" <| fun () ->
            let account = freshAccount ()
            let entryId = seed (observed account (freshYnabId ()) None)
            appendAndApply [ { EntryId = entryId; OccurredAt = at; Actor = YnabMirror; Body = EntryDeletionObservedInYnab } ]
            |> Async.RunSynchronously
            Expect.equal (restore entryId) (Error entryRestoreNotDeletedInBbText) "abgelehnt"

        testCase "eine schon wiederhergestellte Buchung wird nicht ein zweites Mal wiederhergestellt" <| fun () ->
            let account = freshAccount ()
            let entryId = seed (observed account (freshYnabId ()) None)
            delete entryId |> expectOk "Löschen"
            restore entryId |> expectOk "Wiederherstellen"
            let before = eventsOf entryId |> List.length
            Expect.equal (restore entryId) (Error entryRestoreNotDeletedInBbText) "abgelehnt"
            Expect.equal (eventsOf entryId |> List.length) before "kein zweites Ereignis"

        testCase "eine wartende Buchung lässt sich nicht wiederherstellen: Wartesperre, ohne Ereignis" <| fun () ->
            // ledger-vfr4h (ADR 0093 Punkt 6): vorher kam "nicht in BB gelöscht" statt des Satzes der Wartesperre.
            let entryId = seedHeld (freshAccount ())
            let before = eventsOf entryId |> List.length
            Expect.equal (restore entryId) (Error possibleDuplicateLockedText) "Satz der Wartesperre"
            Expect.equal (eventsOf entryId |> List.length) before "kein Ereignis"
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
                TransferAccountId = Some (Shared.Domain.LedgerAccountId (Guid.NewGuid())); TransferYnabTransactionId = Some "ynab-gegen"
                Approved = true; FlagColor = None; FlagName = None
            }
            let beforeDeletion = [
                ev YnabMirror (EntryObservedInYnab observedPayload)
                ev YnabMirror (EntryTransferCounterpartObservedInYnab { CounterpartEntryId = counterpart; CounterpartYnabTransactionId = "ynab-gegen" })
                ev YnabMirror (EntrySplitTransferCounterpartObservedInYnab {
                    YnabSubtransactionId = "sub-1"; CounterpartEntryId = splitCounterpart
                    CounterpartYnabTransactionId = "ynab-gegen-split"; SplitAmount = eur -10m })
                ev romanInBb (EntryMemoWriteBackFailed { Reason = "weg"; BaselineMemo = None })
            ]
            let restored =
                replay (
                    beforeDeletion
                    @ [ ev romanInBb (EntryDeletedInBb { deletedPayload with YnabTransactionId = None })
                        ev romanInBb (EntryRestoredInBb { OldYnabTransactionId = None; NewYnabTransactionId = None; NewImportId = None }) ]
                )
                |> Option.get
            Expect.equal restored (replay beforeDeletion |> Option.get) "derselbe Zustand wie vor dem Löschen"

        testCase "linksFrom von EntryRestoredInBb ohne neue Id stiftet nichts" <| fun () ->
            let event body = { EntryId = newEntryId (); OccurredAt = at; Actor = romanInBb; Body = body }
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

/// Seit ledger-cmd1j der einzige Weg (früher „ohne YNAB-Ziel“).
let private deleteWithoutTarget = delete

let private restoreWithoutTarget = restore

/// Eine in BB erfasste Buchung: nicht mit YNAB verknüpft.
let private seedUnlinked (account: Account) : EntryId =
    let entryId = newEntryId ()
    let input : CashExpenseInput =
        { AccountId = account.Ledger; Date = DateTime(2026, 11, 9); Amount = eur -3m; Payee = Some "Kiosk"; Memo = None; Category = None }
    addCashExpense romanInBb at entryId input |> Async.RunSynchronously |> ignore
    entryId

/// Schreibt das Löschen in BB direkt ins Log (der Stand, den `deleteEntry` früher mit YNAB-Ziel hinterließ).
let private markDeletedInBb (entryId: EntryId) =
    appendAndApply [
        { EntryId = entryId; OccurredAt = at; Actor = romanInBb
          Body = EntryDeletedInBb (deletedInBbPayloadOf (entryOf entryId) None) }
    ]
    |> Async.RunSynchronously

[<Tests>]
let withoutTargetCommandTests =
    let testCase name body =
        testCase name (fun () ->
            global.Persistence.initializeDatabase ()
            initializeLedgerSchema ()
            body ())
    /// Lehnt ab: genau der Satz, kein Ereignis.
    let expectRefused (command: EntryId -> Result<unit, string>) (expected: string) (label: string) (entryId: EntryId) =
        let before = eventsOf entryId |> List.length
        Expect.equal (command entryId) (Error expected) label
        Expect.equal (eventsOf entryId |> List.length) before $"{label}: kein Ereignis"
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
                deleteWithoutTarget entryId |> expectOk "Löschen"
                match (eventsOf entryId |> List.last).Event with
                | { Actor = actor; Body = EntryDeletedInBb p } when actor = romanInBb -> Expect.isNone p.YnabTransactionId "ohne YNAB-Id"
                | other -> failtest $"EntryDeletedInBb von Roman erwartet, war {eventTypeName other.Body}"
                Expect.isTrue (entryOf entryId).Removal.IsSome "gilt als gelöscht"
                Expect.equal (balanceOf account) 0m "zählt nicht mehr im Kontostand"
                restoreWithoutTarget entryId |> expectOk "Wiederherstellen"
                Expect.equal (types entryId) (before @ [ "EntryDeletedInBb"; "EntryRestoredInBb" ]) "kein EntryRestoreSentToYnab"
                Expect.equal
                    (eventsOf entryId |> List.last).Event.Body
                    (EntryRestoredInBb { OldYnabTransactionId = None; NewYnabTransactionId = None; NewImportId = None })
                    "ohne YNAB-Ids"
                Expect.isFalse (entryOf entryId).Removal.IsSome "wiederhergestellt"
                let linksAfter = linksForEntry entryId |> Async.RunSynchronously
                Expect.isFalse (linksAfter |> List.exists (fun l -> l.System = YnabSupersededSystem)) "nichts abgelöst"
                Expect.equal linksAfter linksBefore "keine neue Verknüpfung"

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
            // Früher mit Ziel gelöscht, jetzt wiederhergestellt: abgelehnt, die Gegenbuchung bliebe verwaist.
            for entryId in [ source; counterpart ] do
                markDeletedInBb entryId
                expectRefused restoreWithoutTarget "BB kennt die andere Seite dieses Übertrags nicht." "Wiederherstellen" entryId
                Expect.isTrue (entryOf entryId).Removal.IsSome "bleibt gelöscht"

        // Seit ledger-s2f8v führt BB die Gegenbuchungen der Übertragszeilen ohne Ziel selbst
        // (LedgerSplitTransferWithoutYnabTests). Hier kennt BB zur Übertragszeile keine Gegenbuchung (Alt-Split), Löschen
        // und Wiederherstellen lehnen deshalb weiter ab, mit dem neuen Satz.
        testCase "ohne YNAB-Ziel lehnen Löschen und Wiederherstellen eine Buchung mit Übertragszeile ohne bekannte Gegenbuchung ab" <| fun () ->
            let account = freshAccount ()
            let splits = [ line food -20.00m; { Target = ToTransfer (LedgerAccountId (Guid.NewGuid()), "Bargeld"); Amount = eur -22.80m; Memo = None } ]
            let entryId = seed { observed account (freshYnabId ()) None with Category = None; Splits = splits }
            expectRefused deleteWithoutTarget "BB kennt die Gegenbuchung dieser Übertragszeile nicht." "Löschen" entryId
            markDeletedInBb entryId
            expectRefused
                restoreWithoutTarget
                "BB kennt die Gegenbuchung dieser Übertragszeile nicht."
                "Wiederherstellen"
                entryId

        testCase "ohne YNAB-Ziel bleiben abgeglichen, schon gelöscht und wartend gesperrt" <| fun () ->
            let account = freshAccount ()
            let reconciled = seed { observed account (freshYnabId ()) None with Cleared = Reconciled }
            expectRefused deleteWithoutTarget entryDeleteReconciledText "abgeglichen" reconciled
            let deletedInYnab = seed (observed account (freshYnabId ()) None)
            appendAndApply [ { EntryId = deletedInYnab; OccurredAt = at; Actor = YnabMirror; Body = EntryDeletionObservedInYnab } ]
            |> Async.RunSynchronously
            expectRefused deleteWithoutTarget (removedRefusalText RemovedDeleted) "schon gelöscht" deletedInYnab
            expectRefused restoreWithoutTarget entryRestoreNotDeletedInBbText "in YNAB gelöscht, nicht in BB" deletedInYnab
            let notDeleted = seed (observed account (freshYnabId ()) None)
            expectRefused restoreWithoutTarget entryRestoreNotDeletedInBbText "nicht gelöscht" notDeleted
            let held = seedHeld account
            expectRefused deleteWithoutTarget possibleDuplicateLockedText "wartend, Löschen" held
            expectRefused restoreWithoutTarget possibleDuplicateLockedText "wartend, Wiederherstellen" held

        testCase "ohne YNAB-Ziel lehnt Wiederherstellen ab, wenn nur das Lösch-Ereignis einen Übertrag trägt" <| fun () ->
            // Zustand und Lösch-Ereignis unterscheiden sich, wenn der Spiegel eine ohne YNAB gelöschte Buchung
            // danach noch ändert. Die Prüfung am Ereignis greift dann allein: ein ganzer Übertrag ohne Partner gilt als
            // Übertrag mit unbekannter anderer Seite (ledger-w4r8t), eine Übertragszeile als Zeile ohne bekannte
            // Gegenbuchung (ledger-s2f8v).
            let account = freshAccount ()
            let deletedWith (payload: EntryDeletedInBbPayload) =
                let entryId = seed (observed account (freshYnabId ()) None)
                appendAndApply [ { EntryId = entryId; OccurredAt = at; Actor = romanInBb; Body = EntryDeletedInBb payload } ]
                |> Async.RunSynchronously
                entryId
            let wholeTransfer =
                deletedWith { deletedPayload with YnabTransactionId = None; Category = None; TransferAccountId = Some (Shared.Domain.LedgerAccountId (Guid.NewGuid())) }
            let transferLine =
                deletedWith
                    { deletedPayload with
                        YnabTransactionId = None; Category = None
                        Splits = [ line food -20.00m; { Target = ToTransfer (LedgerAccountId (Guid.NewGuid()), "Bargeld"); Amount = eur -22.80m; Memo = None } ] }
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
            deleteWithoutTarget entryId |> expectOk "Löschen"
            Expect.equal (eventsOf entryId |> List.last).EventType "EntryDeletedInBb" "gelöscht"
            Expect.isTrue (entryOf entryId).Removal.IsSome "gilt als gelöscht"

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
                    { EntryId = entryId; OccurredAt = at; Actor = romanInBb
                      Body =
                        CashExpenseAdded {
                            AccountId = ledger; Date = DateTime(2026, 11, 9); Amount = eur -3m; Payee = Some "Kiosk"; Memo = None
                            Category = None; Cleared = Uncleared; Approved = false; ImportId = None } }
                ]
                |> Async.RunSynchronously
                entryId
            let toDiscard = captured ()
            discardCapturedBooking (romanAt at) loadEntryOrigin toDiscard
            |> Async.RunSynchronously
            |> expectOk "Verwerfen"
            Expect.equal (eventsOf toDiscard |> List.last).Event.Body (EntryDiscardedInBb { YnabTransactionId = None }) "verworfen"
            let toDelete = captured ()
            deleteWithoutTarget toDelete |> expectOk "Löschen"
            Expect.isTrue (entryOf toDelete).Removal.IsSome "gelöscht"
            restoreWithoutTarget toDelete |> expectOk "Wiederherstellen"
            Expect.isFalse (entryOf toDelete).Removal.IsSome "wiederhergestellt"
    ]

// ============================================
// Schreib-Sperre (ADR 0055 Punkt 6, ledger-kfd5m)
// ============================================

[<Tests>]
let deletionWriteGuardTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            body ())

    let waitsForWriteGuard (entryId: EntryId) (command: Async<'a>) : 'a =
        let before = eventsOf entryId |> List.map (fun r -> r.EventType)
        LedgerWriteGuardProbe.commandWaitsForWriteGuard
            (fun () ->
                Expect.equal (eventsOf entryId |> List.map (fun r -> r.EventType)) before "noch kein Ereignis während der Sperre")
            command

    // Geteilt: die In-Memory-DB (`TestGroups.InMemoryDb`), dazu die prozessweite Schreib-Sperre: jeder Fall hält
    // die Sperre fest.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Buchung löschen: Schreib-Sperre" [
        testCase "Löschen während die Schreib-Sperre gehalten ist schreibt EntryDeletedInBb erst nach der Freigabe" <| fun () ->
            let account = freshAccount ()
            let entryId = seed (observed account (freshYnabId ()) None)
            waitsForWriteGuard entryId (deleteEntry (romanAt at) entryId) |> expectOk "Löschen"
            Expect.equal (eventsOf entryId |> List.last).EventType "EntryDeletedInBb" "Ereignis nach der Freigabe"

        testCase "Wiederherstellen während die Schreib-Sperre gehalten ist schreibt EntryRestoredInBb erst nach der Freigabe" <| fun () ->
            let account = freshAccount ()
            let entryId = seed (observed account (freshYnabId ()) None)
            delete entryId |> expectOk "Löschen"
            waitsForWriteGuard entryId (restoreDeletedEntry (romanAt at) entryId) |> expectOk "Wiederherstellen"
            Expect.equal (eventsOf entryId |> List.last).EventType "EntryRestoredInBb" "Ereignis nach der Freigabe"

    ]

[<Tests>]
let deletionApiTests =
    let testCase name body =
        testCase name (fun () ->
            global.Persistence.initializeDatabase ()
            initializeLedgerSchema ()
            body ())
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Buchung löschen: API (ledger-z6sya)" [
        // ledger-t8k2h: vorher brach der Adapter ohne Token und Budget mit „YNAB ist nicht vollständig eingerichtet“ ab.
        testCase "deleteEntryWith und restoreDeletedEntryWith schreiben nur in BB, die Verknüpfungen bleiben" <| fun () ->
            let account = freshAccount ()
            let entryId = seed (observed account (freshYnabId ()) None)
            let (EntryId id) = entryId
            let linksBefore = linksForEntry entryId |> Async.RunSynchronously
            Server.Api.deleteEntryWith (romanAt at) id |> Async.RunSynchronously |> expectOk "Löschen"
            match (eventsOf entryId |> List.last).Event.Body with
            | EntryDeletedInBb p -> Expect.isNone p.YnabTransactionId "ohne YNAB-Id"
            | other -> failtest $"EntryDeletedInBb erwartet, war {eventTypeName other}"
            Server.Api.restoreDeletedEntryWith (romanAt at) id |> Async.RunSynchronously |> expectOk "Wiederherstellen"
            Expect.equal
                (eventsOf entryId |> List.last).Event.Body
                (EntryRestoredInBb { OldYnabTransactionId = None; NewYnabTransactionId = None; NewImportId = None })
                "ohne YNAB-Ids"
            Expect.equal (linksForEntry entryId |> Async.RunSynchronously) linksBefore "die alte Id gilt"
    ]
