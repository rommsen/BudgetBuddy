module DecisionCommandTests

// Der Urheber je Befehl (infrastructure-dt2ta): Lena entscheidet, und jede Zeile, die der Befehl anhängt, trägt ihre Id,
// auch an der Gegenbuchung. Romans Id fiele nicht auf, sie steht am Rand und in alten Ereignissen.

open System
open Expecto
open Dapper
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Persistence
open Ledger.CommandHandlers
open Server.Users

let eur (amount: decimal) = { Amount = amount; Currency = "EUR" }
let private seededAt = DateTime(2026, 12, 20, 8, 0, 0, DateTimeKind.Utc)
let private decidedAt = DateTime(2026, 12, 21, 9, 30, 0, DateTimeKind.Utc)
let day = DateTime(2026, 12, 19)
let private run work = Async.RunSynchronously work

let okOrFail (result: Result<'T, string>) : 'T =
    match result with
    | Ok value -> value
    | Error message -> failtest $"Befehl sollte gelingen: {message}"

let guidOf (EntryId id) = id

let food : CategoryRef =
    { CategoryId = YnabCategoryId (Guid.Parse "0195c000-0000-7000-8000-0000000d7201"); CategoryName = "Lebensmittel" }

[<CLIMutable>]
type NewEventRow = { event_type: string; actor_kind: string; actor_ref: string; occurred_at: string }

/// Führt den Befehl aus und liefert jede Zeile, die dabei neu in `events` steht, gleich an welcher Buchung.
let newRowsOf (command: unit -> unit) : NewEventRow list =
    use conn = global.Persistence.getConnection ()
    let last = conn.ExecuteScalar<int64> "SELECT COALESCE(MAX(position), 0) FROM events"
    command ()
    conn.Query<NewEventRow>(
        "SELECT event_type, actor_kind, COALESCE(actor_ref, '') AS actor_ref, occurred_at FROM events WHERE position > @last ORDER BY position",
        {| last = last |}
    )
    |> List.ofSeq

let private expectAllFromLena (types: string list) (command: unit -> unit) =
    let rows = newRowsOf command
    Expect.equal (rows |> List.map (fun r -> r.event_type)) types "neue Ereignisse"
    for row in rows do
        Expect.equal
            (row.actor_kind, row.actor_ref, row.occurred_at)
            ("UserInBb", userIdText lenaUserId, decidedAt.ToString "o")
            row.event_type

// ============================================
// Bausteine
// ============================================

/// Ein offenes BB-eigenes Konto im Budget.
let account (name: string) : LedgerAccountId =
    let id = newLedgerAccountId ()
    saveMirroredAccount { Id = id; Name = name; Kind = BankAccount; BudgetAxis = InBudget; Link = BbOwned; Closed = false } None None
    |> run
    id

let private append (entryId: EntryId) (actor: Actor) (body: LedgerEventBody) : unit =
    appendAndApply [ { EntryId = entryId; OccurredAt = seededAt; Actor = actor; Body = body } ] |> run

/// Eine von Roman erfasste Buchung mit Kategorie und Memo.
let cashIn (accountId: LedgerAccountId) (amount: decimal) : EntryId =
    let id = newEntryId ()
    append id romanInBb (
        CashExpenseAdded {
            AccountId = accountId; Date = day; Amount = eur amount; Payee = Some "Markt"; Memo = Some "Einkauf"
            Category = Some food; Cleared = Uncleared; Approved = false; ImportId = None })
    id

let cash () : EntryId = cashIn (account "Giro") -50m

/// Eine Buchung, zu der Roman `asked` gefragt hat, und die Id der Frage.
let questioned (asked: User) : EntryId * Guid =
    let id = cash ()
    let outcome = askUser (romanAt seededAt) knownUsers Guid.NewGuid id asked.Id |> run |> okOrFail
    id, outcome.Question.Value.QuestionId

/// Der Weg zurück, nachdem Roman eine Frage an Max zurückgenommen hat.
let withdrawnQuestion () : QuestionUndo =
    let id, question = questioned maxUser
    let outcome = withdrawQuestion (romanAt seededAt) knownUsers id question |> run |> okOrFail
    outcome.Undo.Value

let private entryOf (entryId: EntryId) : Entry = loadEntry entryId |> run |> Option.get

/// Ein Übertrag, dessen andere Seite BB angelegt hat.
let pair () : EntryId =
    let id = cash ()
    setEntryTransfer (romanAt seededAt) id (account "Tagesgeld") |> run |> okOrFail |> ignore
    id

/// Ein Übertrag, den BB mit einer vorhandenen Buchung verbunden hat.
let linkedPair () : EntryId =
    let target = account "Tagesgeld"
    cashIn target 50m |> ignore
    let id = cash ()
    setEntryTransfer (romanAt seededAt) id target |> run |> okOrFail |> ignore
    id

let categoryLine (amount: decimal) : TransactionSplit =
    { Target = ToCategory (food.CategoryId, food.CategoryName); Amount = eur amount; Memo = None }

let transferLine (target: LedgerAccountId) (amount: decimal) : TransactionSplit =
    { Target = ToTransfer (target, "Bar"); Amount = eur amount; Memo = None }

/// Eine Aufteilung mit einer Übertragszeile über 7 € und deren Gegenbuchung im Konto `Bar`.
let splitGroup () : EntryId * LedgerAccountId =
    let bar = account "Bar"
    let id = cash ()
    setEntrySplits (romanAt seededAt) id [ categoryLine -43m; transferLine bar -7m ] |> run |> okOrFail |> ignore
    id, bar

let private counterpartOf (split: EntryId) : EntryId =
    (entryOf split).SplitTransferCounterparts |> Map.toList |> List.map snd |> List.exactlyOne

let deleted (entryId: EntryId) : EntryId =
    deleteEntry (romanAt seededAt) entryId |> run |> okOrFail
    entryId

/// Ein Comdirect-Import, der als vielleicht doppelt wartet.
let held () : EntryId =
    let id = newEntryId ()
    append id ComdirectImport (
        EntryImportedFromComdirect {
            AccountId = account "Giro"; ImportId = $"BB:{Guid.NewGuid()}"; ComdirectReference = $"ref-{Guid.NewGuid()}"
            Date = day; Amount = eur -50m; Payee = Some "Markt"; Memo = None; Cleared = Uncleared; Approved = false
            FlagColor = None; FlagName = None })
    append id ComdirectImport (
        EntryHeldAsPossibleDuplicate {
            Reason = "Gleicher Betrag"; MatchYnabTransactionId = ""; MatchEntryId = None
            Match = { Date = day; Amount = eur -50m; Payee = None; CategoryName = None } })
    id

/// Ein Comdirect-Import, der BBs Gegenbuchung eines Übertrags ersetzt hat.
let takenOver () : EntryId =
    let ing, comdirect = newLedgerAccountId (), newLedgerAccountId ()
    let ingYnab, comdirectYnab = YnabAccountId (Guid.NewGuid()), YnabAccountId (Guid.NewGuid())
    CounterpartTakeoverFixture.saveAccount ing ingYnab "ING"
    CounterpartTakeoverFixture.saveAccount comdirect comdirectYnab "Comdirect"
    CounterpartTakeoverFixture.seedPair ing ingYnab "ING" comdirect comdirectYnab "Comdirect" day -100m |> ignore
    let reference = $"urheber-{Guid.NewGuid():N}"
    let candidate : ImportCandidate =
        { Prepared = { TransactionId = TransactionId reference; ImportId = $"BB:{reference}"; PayeeName = "Max Beispiel"; Memo = "Umbuchung" }
          Origin = FromComdirect reference
          Date = day
          Amount = eur 100m
          Payee = Some "Max Beispiel"
          RawPayee = Some "Max Beispiel"
          Memo = Some "Umbuchung"
          ReviewSteps = []
          Hold = None
          MayReplaceCounterpart = true }
    match (pushBankImports seededAt comdirect [ candidate ] |> run).Outcomes |> Map.toList with
    | [ _, ReplacedTransferCounterpart id ] -> id
    | other -> failtest $"Ersetzen erwartet: {other}"

/// Erfasst über den Befehl; `target` macht daraus einen Übertrag.
let private capture (by: Decision) (target: LedgerAccountId option) : Async<Result<LedgerBookingCreated, string>> =
    let (LedgerAccountId bar) = account "Bar"
    let tools : LedgerBookingTools =
        { LedgerAccounts = loadAccounts
          ImportAccount = fun () -> async.Return None
          ResolveCategory = fun _ -> async.Return (Ok food) }
    addLedgerBooking by (newEntryId ()) tools {
        EntryId = None; AccountId = bar; Amount = 8.60m; IsOutflow = true; PayeeName = "Markt"
        Target = target |> Option.map BookAsTransfer; Date = day; Memo = None }

/// Befehl vorbereiten (als Roman), dann mit dem gegebenen Urheber ausführen.
let private on (prepare: unit -> 'S) (command: Decision -> 'S -> Async<Result<'T, string>>) : unit -> Decision -> unit =
    fun () ->
        let state = prepare ()
        fun by -> command by state |> run |> okOrFail |> ignore

let private discard by id = discardCapturedBooking by loadEntryOrigin id
let private withTarget () = cash (), account "Tagesgeld"

let private cases : (string * string list * (unit -> Decision -> unit)) list =
    [ // Eine Buchung
      "Prüfvermerk setzen", [ "EntryReviewMarkChangedInBb" ], on cash (fun by id -> setReviewMark by id Reviewed)
      "Prüfvermerk zurücknehmen", [ "EntryReviewMarkChangedInBb" ],
      on cash (fun by id -> restoreReviewMark by id { IsApproved = true; ClearedState = ReviewCleared })
      "Prüfvermerk für eine Auswahl", [ "EntryReviewMarkChangedInBb"; "EntryReviewMarkChangedInBb" ],
      on (fun () -> [ cash (); cash () ]) (fun by ids -> setReviewMarkBatch by (BatchPicked (List.map guidOf ids)))
      "Prüfvermerk für eine Auswahl zurücknehmen", [ "EntryReviewMarkChangedInBb" ],
      on cash (fun by id ->
          restoreReviewMarkBatch by [ { EntryId = guidOf id; Previous = { IsApproved = true; ClearedState = ReviewCleared } } ])
      "Kategorie", [ "EntryRecategorized" ], on cash (fun by id -> setEntryCategory by id None)
      "Kategorie für eine Auswahl", [ "EntryRecategorized"; "EntryRecategorized" ],
      on (fun () -> [ cash (); cash () ]) (fun by ids -> setEntryCategoryBatch by (BatchPicked (List.map guidOf ids)) None)
      "Memo", [ "EntryMemoChangedInBb" ], on cash (fun by id -> setEntryMemo by id "Eis")
      "Payee", [ "EntryPayeeChangedInBb" ], on cash (fun by id -> setEntryPayee by id (Some "Eisdiele"))
      "Betrag", [ "EntryAmountChangedInBb" ], on cash (fun by id -> setEntryAmount by id -60m)
      "Rückfrage", [ "EntryQuestionAsked" ], on cash (fun by id -> askUser by knownUsers Guid.NewGuid id maxUser.Id)
      "Rückfrage erledigen", [ "EntryQuestionResolved" ],
      on (fun () -> questioned lenaUser) (fun by (id, question) -> resolveQuestion by knownUsers id question)
      "Rückfrage zurücknehmen", [ "EntryQuestionWithdrawn" ],
      on (fun () -> questioned maxUser) (fun by (id, question) -> withdrawQuestion by knownUsers id question)
      "Rückfrage zurückholen", [ "EntryQuestionReopened" ],
      on withdrawnQuestion (fun by undo -> undoQuestion by knownUsers undo)
      "Rückfrage für eine Auswahl", [ "EntryQuestionAsked"; "EntryQuestionAsked" ],
      on (fun () -> [ cash (); cash () ]) (fun by ids ->
          askUserBatch by knownUsers Guid.NewGuid (BatchPicked (List.map guidOf ids)) maxUser.Id)
      "Rückfrage für eine Auswahl zurückholen", [ "EntryQuestionReopened" ],
      on withdrawnQuestion (fun by undo -> undoQuestionBatch by knownUsers [ undo ])

      // Übertrag mit anderer Seite
      "Umbuchung mit neuer Gegenbuchung", [ "EntryTransferTargetSetInBb"; "TransferCounterpartAddedInBb" ],
      on withTarget (fun by (id, target) -> setEntryTransfer by id target)
      "Umbuchung verbindet eine vorhandene Buchung", [ "EntryTransferTargetSetInBb"; "TransferCounterpartLinkedInBb" ],
      on
          (fun () ->
              let id, target = withTarget ()
              cashIn target 50m |> ignore
              id, target)
          (fun by (id, target) -> setEntryTransfer by id target)
      "Ziel der Umbuchung wechseln", [ "EntryTransferTargetSetInBb"; "TransferCounterpartMovedInBb" ],
      on (fun () -> pair (), account "Bar") (fun by (id, target) -> setEntryTransfer by id target)
      "Umbuchung aufheben nimmt die Gegenbuchung weg", [ "EntryTransferTargetClearedInBb"; "TransferCounterpartRemovedInBb" ],
      on pair (fun by id -> setEntryCategory by id None)
      "Umbuchung aufheben löst eine verbundene Buchung", [ "EntryTransferTargetClearedInBb"; "TransferCounterpartUnlinkedInBb" ],
      on linkedPair (fun by id -> setEntryCategory by id None)
      "Memo einer Umbuchung", [ "EntryMemoChangedInBb"; "EntryMemoChangedInBb" ], on pair (fun by id -> setEntryMemo by id "Eis")
      "Betrag einer Umbuchung", [ "EntryAmountChangedInBb"; "EntryAmountChangedInBb" ], on pair (fun by id -> setEntryAmount by id -60m)

      // Aufteilung mit Gegenbuchungen
      "Split mit neuer Gegenbuchung", [ "EntryRecategorized"; "TransferCounterpartAddedInBb" ],
      on (fun () -> cash (), account "Bar") (fun by (id, bar) -> setEntrySplits by id [ categoryLine -43m; transferLine bar -7m ])
      "Split ändert den Betrag der Gegenbuchung", [ "EntryRecategorized"; "EntryAmountChangedInBb" ],
      on splitGroup (fun by (id, bar) -> setEntrySplits by id [ categoryLine -41m; transferLine bar -9m ])
      "Split samt neuem Betrag", [ "EntryAmountChangedInBb"; "EntryRecategorized"; "EntryAmountChangedInBb" ],
      on splitGroup (fun by (id, bar) -> setEntrySplitsWithAmount by id [ categoryLine -51m; transferLine bar -9m ] -60m)
      "Memo einer Aufteilung", [ "EntryMemoChangedInBb"; "EntryMemoChangedInBb" ],
      on (splitGroup >> fst) (fun by id -> setEntryMemo by id "Eis")

      // Erfassen und Verwerfen
      "Erfassen", [ "CashExpenseAdded" ], on ignore (fun by () -> capture by None)
      "Erfassen einer Umbuchung", [ "CashExpenseAdded"; "EntryTransferTargetSetInBb"; "TransferCounterpartAddedInBb" ],
      on (fun () -> account "Tagesgeld") (fun by target -> capture by (Some target))
      "Verwerfen", [ "EntryDiscardedInBb" ], on cash discard
      "Verwerfen einer Umbuchung", [ "EntryDiscardedInBb"; "TransferCounterpartRemovedInBb" ], on pair discard
      "Verwerfen einer Aufteilung", [ "EntryDiscardedInBb"; "TransferCounterpartRemovedInBb" ], on (splitGroup >> fst) discard

      // Löschen und Wiederherstellen
      "Löschen", [ "EntryDeletedInBb" ], on cash deleteEntry
      "Löschen einer Umbuchung", [ "EntryDeletedInBb"; "TransferCounterpartRemovedInBb" ], on pair deleteEntry
      "Löschen einer Aufteilung", [ "EntryDeletedInBb"; "TransferCounterpartRemovedInBb" ], on (splitGroup >> fst) deleteEntry
      "Wiederherstellen", [ "EntryRestoredInBb" ], on (cash >> deleted) restoreDeletedEntry
      "Wiederherstellen einer Umbuchung", [ "EntryRestoredInBb"; "TransferCounterpartRestoredInBb" ],
      on (pair >> deleted) restoreDeletedEntry
      "Wiederherstellen einer Aufteilung", [ "EntryRestoredInBb"; "TransferCounterpartRestoredInBb" ],
      on (splitGroup >> fst >> deleted) restoreDeletedEntry
      "Wiederherstellen einer Aufteilung an ihrer Gegenbuchung", [ "EntryRestoredInBb"; "TransferCounterpartRestoredInBb" ],
      on
          (fun () ->
              let split, _ = splitGroup ()
              let counterpart = counterpartOf split
              deleted split |> ignore
              counterpart)
          restoreDeletedEntry

      // Vielleicht doppelt, Übernahme durch den Import
      "Ist neu", [ "EntryConfirmedAsNewInBb" ], on held confirmEntryIsNew
      "Ist doppelt, verwerfen", [ "EntryDiscardedAsDuplicateInBb" ], on held discardDuplicateEntry
      "Doppelte zurückholen", [ "EntryDiscardRevokedInBb" ],
      on
          (fun () ->
              let id = held ()
              discardDuplicateEntry (romanAt seededAt) id |> run |> okOrFail
              id)
          restoreDiscardedDuplicate
      "Übernahme der Gegenbuchung zurücknehmen",
      [ "CounterpartTakeoverRevokedInBb"; "CounterpartTakeoverRevokedInBb"; "CounterpartTakeoverRevokedInBb"; "EntryHeldAsPossibleDuplicate" ],
      on takenOver revokeCounterpartTakeover ]

[<Tests>]
let decisionCommandTests =
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`); die Fälle zählen neue Zeilen über den ganzen Log.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Urheber je Befehl: Lena entscheidet" [
        for name, types, prepare in cases do
            testCase name <| fun () ->
                global.Persistence.initializeDatabase ()
                initializeLedgerSchema ()
                // Aufteilen prüft die Kategorie jeder Zeile gegen `ledger_categories`.
                upsertCategories [ { Id = food.CategoryId; Name = food.CategoryName; GroupName = "Alltag"; Available = None; Hidden = false } ] |> run
                let command = prepare ()
                expectAllFromLena types (fun () -> command (lenaAt decidedAt))

        testCase "Target im Budget entfernen" <| fun () ->
            global.Persistence.initializeDatabase ()
            Budgeting.Persistence.initializeBudgetingSchema ()
            let category = Guid.NewGuid()
            let target : Shared.Budgeting.Target =
                { Goal = eur 50m; Rhythm = Shared.Budgeting.Months 1; Kind = Shared.Budgeting.Need; Date = None
                  NeedsWholeAmount = Some true; Day = None; CreatedIn = None }
            using (global.Persistence.getConnection ()) (fun conn ->
                Budgeting.Persistence.appendOn
                    conn
                    (Budgeting.Events.TargetStream category)
                    [ romanAt seededAt, Budgeting.Events.BudgetEvent.TargetSet { Rule = target; EffectiveFrom = "2026-12" } ]
                |> ignore)
            expectAllFromLena [ "TargetRemoved" ] (fun () ->
                match
                    Server.Budgeting.CommandHandlers.changeTargetIn
                        global.Persistence.getConnection
                        (lenaAt decidedAt)
                        "2026-12-01"
                        "2026-12-01"
                        { CategoryId = category; Shown = Some target; Wanted = None; CommandId = None }
                    |> run
                with
                | Ok (Ok _) -> ()
                | other -> failtest $"entfernt erwartet: {other}")
    ]
