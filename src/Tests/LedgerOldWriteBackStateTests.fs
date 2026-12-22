module LedgerOldWriteBackStateTests

// Alte Fehlschläge der Rückschreibung und ein alter offener Ersatz bleiben nach dem YNAB-Rückbau im Zustand (ledger-cmd1j,
// ADR 0119: in der Produktion gibt es keine, der Zustand bleibt für den Replay). Die Lesesicht zeigt sie nicht mehr, und
// Sperren, die nur aus ihnen folgten, entfallen: Split ändern und Löschen gehen. Je Fall ein Test gegen In-Memory-SQLite.
// Vor ledger-cmd1j sperrte ein Kategorie-Fehlschlag mit Split-Baseline den Betrag und die Kategorie, ein offener Ersatz
// Split, Betrag und Löschen, und die Sicht trug Grund und „Erneut senden“. Alle Daten sind erfunden.

open System

do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Persistence
open Ledger.CommandHandlers

let private run (work: Async<'T>) = Async.RunSynchronously work
let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }
let private at = DateTime(2026, 12, 12, 9, 0, 0, DateTimeKind.Utc)
let private day = DateTime(2026, 12, 12)

let private groceries =
    { CategoryId = YnabCategoryId (Guid.Parse "0195e000-0000-7000-8000-0000000d0c01"); CategoryName = "Lebensmittel" }
let private household =
    { CategoryId = YnabCategoryId (Guid.Parse "0195e000-0000-7000-8000-0000000d0c02"); CategoryName = "Haushalt" }

let private ev (entryId: EntryId) (body: LedgerEventBody) : LedgerEvent =
    { EntryId = entryId; OccurredAt = at; Actor = romanInBb; Body = body }

/// Eine in BB erfasste Buchung auf einem eigenen, gespiegelten Konto, danach die Ereignisse `afterwards`.
let private seed (afterwards: LedgerEventBody list) : EntryId =
    global.Persistence.initializeDatabase ()
    initializeLedgerSchema ()
    upsertCategories [
        for c in [ groceries; household ] ->
            { Id = c.CategoryId; Name = c.CategoryName; GroupName = "Alltag"; Available = None; Hidden = false }
    ]
    |> run
    let account = LedgerAccountId (Guid.NewGuid())
    saveAccount {
        Id = account
        Name = "Girokonto"
        Kind = BankAccount
        BudgetAxis = InBudget
        Link = YnabMirrored (YnabAccountId (Guid.NewGuid()))
        Closed = false
    }
    |> run
    let entryId = newEntryId ()
    let captured =
        CashExpenseAdded {
            AccountId = account
            Date = day
            Amount = eur -20m
            Payee = Some "Markt"
            Memo = None
            Category = Some groceries
            Cleared = Uncleared
            Approved = false
            ImportId = None
        }
    // Je Ereignis ein Anhängen, wie BB sie bis ledger-cmd1j geschrieben hat (Push und Ergebnis nach dem Ereignis).
    for body in captured :: afterwards do
        appendAndApply [ ev entryId body ] |> run
    entryId

/// Eine eindeutige YNAB-Id je Fall: die Verknüpfungen sind je System und Wert eindeutig (ADR 0015).
let private linked (ynabId: string) = EntryLinkedToYnab { YnabTransactionId = ynabId }

/// Ein alter Fehlschlag jeder Rückschreibung, die Kategorie mit einer Split-Baseline (vor ledger-cmd1j sperrte sie
/// Kategorie und Betrag, bis „Erneut senden“ den Split nach YNAB brachte).
let private oldFailures : LedgerEventBody list =
    [ EntryReviewMarkWriteBackFailed { Reason = "alt" }
      EntryCategorizationWriteBackFailed {
          Reason = "alt"
          BaselineCategory = None
          BaselineSplits = [
              { Amount = eur -12m; Target = ToCategory (groceries.CategoryId, groceries.CategoryName); Memo = None }
              { Amount = eur -8m; Target = ToCategory (household.CategoryId, household.CategoryName); Memo = None } ]
          YnabDeletedTransactionId = None
          BaselineTransferAccountId = None }
      EntryFlagWriteBackFailed { Reason = "alt"; BaselineFlagColor = None; BaselineFlagName = None }
      EntryMemoWriteBackFailed { Reason = "alt"; BaselineMemo = None }
      EntryAmountWriteBackFailed { Reason = "alt"; BaselineAmount = eur -20m }
      EntryPayeeWriteBackFailed { Reason = "alt"; BaselinePayee = None } ]

let private replacementOpen (ynabId: string) =
    EntryReplacementSentToYnab { OldYnabTransactionId = ynabId; NewImportId = $"BB:{ynabId}:r1" }

let private twoLines : TransactionSplit list =
    [ { Amount = eur -15m; Target = ToCategory (groceries.CategoryId, groceries.CategoryName); Memo = None }
      { Amount = eur -5m; Target = ToCategory (household.CategoryId, household.CategoryName); Memo = None } ]

let private view (EntryId id) : LedgerEntryView =
    match Ledger.QueryHandlers.getLedgerEntry id |> run with
    | Some v -> v
    | None -> failtest "Buchung nicht lesbar"

/// Die Sicht trägt keinen Hinweis und keine Sperre: keine Split-Sperre, keine Betragssperre.
let private expectNoHintNorLock (entryId: EntryId) =
    let v = view entryId
    Expect.isNone v.SplitLockReason "keine Split-Sperre, kein offener Ersatz"
    Expect.isNone v.AmountLockReason "keine Betragssperre"

let private expectSplitAndDeleteGo (entryId: EntryId) =
    match setEntrySplits (romanAt at) entryId twoLines |> run with
    | Ok outcome -> Expect.equal outcome.Change CategoryChanged "Split geändert"
    | Error reason -> failtest $"Split gesperrt: {reason}"
    Expect.equal (loadEntry entryId |> run |> Option.map (fun e -> e.Splits)) (Some twoLines) "Zeilen im Kassenbuch"
    Expect.equal (deleteEntry (romanAt at) entryId |> run) (Ok ()) "Löschen geht"
    Expect.equal (loadEntry entryId |> run |> Option.bind (fun e -> e.Removal)) (Some DeletedInBb) "gelöscht"

[<Tests>]
let oldWriteBackStateTests =
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb <| testList "Alte Fehlschläge und offener Ersatz ohne Wirkung (ledger-cmd1j)" [
        testCase "eine Buchung mit alten Fehlschlägen zeigt keinen Hinweis und sperrt weder Split noch Löschen" <| fun () ->
            let entryId = seed (linked $"ynab-{Guid.NewGuid():N}" :: oldFailures)
            let state = loadEntry entryId |> run |> Option.get
            Expect.isSome state.CategorizationWriteBackFailure "der Fehlschlag bleibt im Zustand"
            expectNoHintNorLock entryId
            expectSplitAndDeleteGo entryId

        testCase "eine Buchung mit offenem Ersatz zeigt keinen Hinweis und sperrt weder Split noch Löschen" <| fun () ->
            let ynabId = $"ynab-{Guid.NewGuid():N}"
            let entryId = seed [ linked ynabId; replacementOpen ynabId ]
            let state = loadEntry entryId |> run |> Option.get
            Expect.isSome state.PendingReplacement "der offene Ersatz bleibt im Zustand"
            expectNoHintNorLock entryId
            expectSplitAndDeleteGo entryId
    ]
