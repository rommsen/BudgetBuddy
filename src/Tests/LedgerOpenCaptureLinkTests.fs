module LedgerOpenCaptureLinkTests

// In BB erfasst (ledger-ay81j, ADR 0004 und 0021 Nachtrag 2026-11-13), rein: `isCapturedInBb` entscheidet, ob eine
// Buchung mit YNAB-Ziel ohne `import_id` hinausgeht. Die dritte Match-Stufe des Spiegels (offene Erfassung verknüpfen)
// ist mit dem Spiegel-Lauf entfallen (ledger-wy10y, ADR 0119). Alle Daten sind erfunden.

open System
open Expecto
open Shared.Domain
open Ledger.Events
open Ledger.Domain

let private ledgerAccount = LedgerAccountId (Guid.Parse "0195c000-0000-7000-8000-0000000a8101")
let private day = DateTime(2026, 11, 12, 0, 0, 0, DateTimeKind.Utc)

[<Tests>]
let capturedInBbTests =
    testList "Ledger in BB erfasst (rein)" [
        testCase "isCapturedInBb: erstes Ereignis CashExpenseAdded, jeder Actor; sonst nicht" <| fun () ->
            let added : LedgerEventBody =
                CashExpenseAdded {
                    AccountId = ledgerAccount; Date = day; Amount = { Amount = -1m; Currency = "EUR" }; Payee = None; Memo = None
                    Category = None; Cleared = Uncleared; Approved = false; ImportId = None }
            for actor in [ QuickAdd; Bob; UserInBb ] do
                Expect.isTrue (isCapturedInBb (Some (actor, added))) $"{actor}"
            Expect.isFalse (isCapturedInBb None) "unbekannte Buchung"
            Expect.isFalse (isCapturedInBb (Some (YnabMirror, EntryLinkedToYnab { YnabTransactionId = "y" }))) "anderes erstes Ereignis"
    ]
