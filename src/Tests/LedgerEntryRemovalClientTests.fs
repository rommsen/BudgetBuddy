module LedgerEntryRemovalClientTests

// Der Grund der Löschung im Client (ledger-k2p9w): die Sperrgründe von Flag, Memo, Kategorie, Payee und Aufteilen
// nennen das Wort der Ursache, eine zusammengelegte Buchung „Zusammengelegt, …“ (Kann-Sammlung ledger-k4n2s Nr. 99);
// die Marke der Zeile trägt den Grund; der Toast des Sammelbefehls nennt jedes Wort einmal.

open System
open Expecto
open Shared.Domain
open Types
open Components.Ledger.Types
open Components.Ledger.View

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

let private entryOf (removal: EntryRemovalView option) : LedgerEntryView =
    { Id = Guid.Parse "0195f700-0000-7000-8000-00000000c209"
      AccountId = Guid.Parse "0195e700-0000-7000-8000-000000000001"
      Date = DateTime(2026, 12, 12)
      Amount = eur -10m
      Payee = Some "Bäcker"
      Memo = None
      CategoryName = Some "Haushalt"
      CategoryId = Some (Guid.Parse "0195d700-0000-7000-8000-000000000001")
      CategoryGroupName = Some "Alltag"
      Reconciled = false
      SplitCategoryGroupNames = Map.empty
      Splits = []
      Origin = MirroredFromYnab
      Removal = removal
      NeedsReview = false
      Flag = NoFlag
      IsTransfer = false
      TransferAccountId = None
      ReviewMarkWriteBackFailure = None
      CategorizationWriteBackFailure = None
      FlagWriteBackFailure = None
      MemoWriteBackFailure = None
      AmountWriteBackFailure = None
      AmountLockReason = None
      PayeeWriteBackFailure = None
      LinkedToYnab = true
      AwaitsYnab = false
      PushToYnabFailure = None
      SplitLocks = None
      ExternalLinks = []
      PossibleDuplicate = None
      CategoryFromOrderId = false; ReplacedCounterpartDate = None }

/// Die Sperrgründe einer Buchung in der Reihenfolge Flag, Memo, Kategorie, Payee, Aufteilen.
let private lockReasons (entry: LedgerEntryView) : string option list =
    [ (lenaActionFor (Success (Some "purple")) entry).DisabledReason
      (memoActionFor entry).DisabledReason
      categoryLockHint (categoryLockFor entry)
      payeeLockFor entry
      splitLockReason entry ]

[<Tests>]
let tests =
    testList "Grund der Löschung im Client (ledger-k2p9w)" [

        testCase "eine zusammengelegte Buchung nennt in jedem Sperrgrund „Zusammengelegt“" <| fun () ->
            Expect.equal
                (lockReasons (entryOf (Some RemovedMerged)))
                [ Some "Zusammengelegt, das Flag lässt sich nicht ändern"
                  Some "Zusammengelegt, das Memo lässt sich nicht ändern"
                  Some "Zusammengelegt, die Kategorie lässt sich nicht ändern"
                  Some "Zusammengelegt, der Payee lässt sich nicht ändern"
                  Some "Zusammengelegt, die Buchung lässt sich nicht aufteilen" ]
                "Kann-Zeile 99"

        testCase "die Sperrgründe nennen das Wort der Ursache am Satzanfang" <| fun () ->
            let memoOf removal = (memoActionFor (entryOf (Some removal))).DisabledReason
            Expect.equal (memoOf RemovedDeleted) (Some "Gelöscht, das Memo lässt sich nicht ändern") "gelöscht"
            Expect.equal (memoOf RemovedDiscarded) (Some "Verworfen, das Memo lässt sich nicht ändern") "verworfen"
            Expect.equal (memoOf RemovedInYnab) (Some "In YNAB gelöscht, das Memo lässt sich nicht ändern") "in YNAB gelöscht"
            Expect.equal (memoOf RemovedTransferCleared) (Some "Übertrag aufgehoben, das Memo lässt sich nicht ändern") "Übertrag aufgehoben"
            Expect.equal
                (splitLockReason (entryOf (Some RemovedDiscarded)))
                (Some "Verworfen, die Buchung lässt sich nicht aufteilen")
                "Aufteilen"

        testCase "eine lebende Buchung hat keinen dieser Sperrgründe" <| fun () ->
            Expect.equal (lockReasons (entryOf None) |> List.take 4) [ None; None; None; None ] "frei"

        testCase "die Marke der Zeile trägt den Grund, am PC das Gelöscht-Zeichen mit ihm" <| fun () ->
            Expect.equal (rowStatusMark (entryOf (Some RemovedDiscarded))) (RowRemoved RemovedDiscarded) "Handy-Zeile"
            Expect.equal (payeeMarks (entryOf (Some RemovedMerged))) [ PayeeRemoved RemovedMerged ] "Payee-Zelle am PC"

        testCase "der Toast des Sammelbefehls nennt jedes Wort der übersprungenen einmal" <| fun () ->
            let outcome : CategoryBatchOutcome =
                { Changed = []
                  UnchangedCount = 0
                  Skipped = [ SkipRemoved RemovedDiscarded; SkipRemoved RemovedDeleted; SkipRemoved RemovedDiscarded ] }
            Expect.equal (categoryBatchSkipReasons outcome) [ "gelöscht"; "verworfen" ] "je Wort einmal"

        // Der Toast verspricht eine feste Reihenfolge; vorher kamen die Wörter in der Reihenfolge, in der der Server
        // die übersprungenen meldete.
        testCase "der Toast nennt die Wörter in derselben Reihenfolge, egal wie der Server sie meldet" <| fun () ->
            let outcomeOf skipped : CategoryBatchOutcome = { Changed = []; UnchangedCount = 0; Skipped = skipped }
            let forward =
                outcomeOf [ SkipRemoved RemovedMerged; SkipTransfer; SkipRemoved RemovedInYnab; SkipRemoved RemovedDeleted ]
            let backward =
                outcomeOf [ SkipRemoved RemovedDeleted; SkipRemoved RemovedInYnab; SkipTransfer; SkipRemoved RemovedMerged ]
            let expected = [ "Übertrag"; "gelöscht"; "zusammengelegt"; "in YNAB gelöscht" ]
            Expect.equal (categoryBatchSkipReasons forward) expected "eine Reihenfolge des Servers"
            Expect.equal (categoryBatchSkipReasons backward) expected "die umgekehrte Reihenfolge"
    ]
