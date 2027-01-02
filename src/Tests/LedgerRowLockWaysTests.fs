module LedgerRowLockWaysTests

// ledger-smv1s: Je Buchung und Sperrgruppe läuft höchstens ein Aufruf. Die Aufzählung geht alle
// Reihenfolgen aus Start-Zweigen und Antworten durch das echte `update` (Doktrin Punkt 20, Vorbild
// `moveWays` in MoveMoneyClientTests.fs). Das Orakel zählt die offenen `Run…`-Aufrufe selbst, aus den
// ausgegebenen Nachrichten und den zugestellten Antworten, nicht aus den `…Rows` des Modells.

open System
open Expecto
open Shared.Domain
open Types
open Components.Ledger.Types
open Components.Ledger.SplitEditor

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }
let private account = Guid.Parse "0195e8a0-0000-7000-8000-0000000000aa"
let private foodId = Guid.Parse "0195d8a0-0000-7000-8000-0000000000f1"
let private homeId = Guid.Parse "0195d8a0-0000-7000-8000-0000000000f2"
let private food : CategoryChoice = { CategoryId = YnabCategoryId foodId; CategoryName = "Lebensmittel" }

let private categories : YnabCategory list =
    [ { Id = YnabCategoryId foodId; Name = "Lebensmittel"; GroupName = "Alltag"; Available = Some (eur 120m) }
      { Id = YnabCategoryId homeId; Name = "Haushalt"; GroupName = "Alltag"; Available = Some (eur 50m) } ]

let private entryOf (n: int) : LedgerEntryView =
    { UserName = None; Id = Guid.Parse $"0195f8a0-0000-7000-8000-{n:D12}"
      AccountId = account
      Date = DateTime(2026, 11, n)
      Amount = eur -42.80m
      Payee = Some $"Payee smv1s {n}"
      Memo = None
      CategoryName = Some "Lebensmittel"
      CategoryId = Some foodId
      CategoryGroupName = Some "Alltag"
      Reconciled = false
      SplitCategoryGroupNames = Map.empty
      Splits = []
      Origin = MirroredFromYnab
      Removal = None
      NeedsReview = true
      Flag = NoFlag
      OpenQuestion = None
      IsTransfer = false
      TransferAccountId = None
      AmountLockReason = None
      SplitLockReason = None
      ExternalLinks = []
      PossibleDuplicate = None
      CategoryFromOrderId = false; ReplacedCounterpartDate = None }

let private a = (entryOf 1).Id
let private b = (entryOf 2).Id

/// Ein Schritt durch das echte `update`; die Folgenachrichten werden gesammelt, nicht ausgeführt. Ein
/// Effekt (Gerätespeicher) läuft unter .NET nicht und bleibt außen vor.
let private run (msg: Msg) (model: Model) : Model * Msg list * ExternalMsg =
    let model', cmd, external = Components.Ledger.State.update msg model
    let sent = ResizeArray<Msg>()
    for sub in cmd do
        try sub sent.Add with _ -> ()
    model', List.ofSeq sent, external

let private step (msg: Msg) (model: Model) : Model =
    let model', _, _ = run msg model
    model'

/// Kassenbuch mit zwei geladenen Buchungen, Detail offen auf der ersten.
let private ledgerWith (rows: LedgerEntryView list) : Model =
    let model, _ = Components.Ledger.State.init ()
    { model with
        Entries = Success rows
        NextPage = 1
        TotalCount = List.length rows
        TotalAmount = eur (rows |> List.sumBy (fun e -> e.Amount.Amount))
        HasMoreEntries = false
        Categories = Success categories
        CategoriesLoadedAt = Some DateTime.Now
        Users = withLena
        DetailFor = rows |> List.tryHead
        DetailForm = DetailPanel }

/// Das Durchgehen über beide Buchungen, Karte auf der ersten. Die Liste bleibt geladen.
let private reviewingBoth () : Model =
    let rows = [ entryOf 1; entryOf 2 ]
    let opened = ledgerWith rows |> step ReviewOpened
    step (ReviewQueueLoaded (opened.ReviewGeneration, [], Ok rows)) opened

let private cardOf (model: Model) : Guid option = reviewCardOf model |> Option.map (fun e -> e.Id)

/// Ein offener Aufruf, wie das Orakel ihn kennt: die Buchung und die beiden möglichen Antworten.
type private Call = { Entry: Guid; Ok: Msg; Error: Msg }

/// Ein Start-Zweig: auf welche Buchung er im gegebenen Modell zielt und die Nachricht. `Calls = false` heißt: der Weg
/// öffnet nur etwas (Aufteilen von der Karte öffnet den Editor) und schickt selbst keinen Aufruf; gesperrt muss er
/// trotzdem still bleiben.
type private Start = { Name: string; Target: Model -> Guid option; Msg: Msg; Calls: bool }

type private LockGroup =
    { Name: string
      Base: Model
      /// Alle Start-Zweige der Gruppe für die erste Buchung, dazu ein Start für die zweite (Isolation).
      Starts: Start list
      /// Ein Aufruf dieser Gruppe unter den ausgegebenen Nachrichten.
      CallOf: Msg -> Call option }

let private on (entryId: Guid) (name: string) (msg: Msg) : Start = { Name = name; Target = (fun _ -> Some entryId); Msg = msg; Calls = true }
let private onCard (name: string) (msg: Msg) : Start = { Name = name; Target = cardOf; Msg = msg; Calls = true }
let private openerOnCard (name: string) (msg: Msg) : Start = { onCard name msg with Calls = false }

/// Geht alle Folgen bis `depth` durch und gibt die Namen der Starts zurück, die einen Aufruf auslösten, dazu die
/// Antwortarten ("Ok", "Error"), die zugestellt wurden.
let private walk (group: LockGroup) (depth: int) : Set<string> * Set<string> =
    let visited = Collections.Generic.Dictionary<Model * Call list, int> HashIdentity.Structural
    let mutable fired = Set.empty
    let mutable answered' = Set.empty
    let callsFor (entryId: Guid) (calls: Call list) = calls |> List.filter (fun c -> c.Entry = entryId) |> List.length
    let rec go (left: int) (path: string list) (model: Model) (pending: Call list) =
        // Das `->` der ersten Schleife schaltet die impliziten Yields der ganzen Liste ab: ohne `yield` verwarf die
        // zweite Schleife beide Antworten, die Aufzählung stellte nie eine zu (Review 9bce4247..1dcf9e83, FS0020).
        let events =
            [ for s in group.Starts -> s.Name, s.Msg, Some s, None
              for i, call in List.indexed pending do
                  yield "Ok", call.Ok, None, Some i
                  yield "Error", call.Error, None, Some i ]
        for name, msg, start, answered in events do
            let path' = name :: path
            let shown = String.concat ", " (List.rev path')
            let after, sent, external = run msg model
            let remaining =
                match answered with
                | Some i -> List.removeAt i pending
                | None -> pending
            let calls = sent |> List.choose group.CallOf
            let open' = remaining @ calls
            for call in calls do
                Expect.equal (callsFor call.Entry open') 1 $"{group.Name}: zwei offene Aufrufe für eine Buchung: {shown}"
            match start, answered with
            | Some s, _ ->
                if not calls.IsEmpty then fired <- fired.Add s.Name
                match s.Target model with
                | Some target when callsFor target pending > 0 ->
                    Expect.equal after model $"{group.Name}: gesperrter Start ändert das Modell: {shown}"
                    Expect.isEmpty sent $"{group.Name}: gesperrter Start schickt etwas: {shown}"
                    Expect.equal external NoOp $"{group.Name}: gesperrter Start meldet etwas: {shown}"
                | _ -> ()
            | None, Some i ->
                answered' <- answered'.Add name
                let entryId = pending.[i].Entry
                if callsFor entryId open' = 0 then
                    let startsAgain =
                        group.Starts
                        |> List.exists (fun s ->
                            s.Target after = Some entryId
                            && (let _, again, _ = run s.Msg after
                                again |> List.exists (fun m -> group.CallOf m |> Option.exists (fun c -> c.Entry = entryId))))
                    Expect.isTrue startsAgain $"{group.Name}: nach der Antwort kein Start möglich: {shown}"
            | None, None -> ()
            let key = after, open'
            let seen, deepest = visited.TryGetValue key
            if left > 1 && not (seen && deepest >= left - 1) then
                visited[key] <- left - 1
                go (left - 1) path' after open'
    go depth [] group.Base []
    fired, answered'

let private changedCategory : CategoryChangeOutcome =
    { Previous = Some food; Change = CategoryChanged; PreviousTransferAccountId = None; LinkedCounterpartDate = None; ChangedEntries = None }

let private splitLines : TransactionSplit list =
    [ { Target = ToCategory (YnabCategoryId foodId, "Lebensmittel"); Amount = eur -30.00m; Memo = None }
      { Target = ToCategory (YnabCategoryId homeId, "Haushalt"); Amount = eur -12.80m; Memo = None } ]

let private categoryGroup : LockGroup =
    let ledger = ledgerWith [ entryOf 1; entryOf 2 ]
    let editor : SplitEditorState =
        { EntryId = a
          Total = eur -42.80m
          Lines =
            [ { Target = Some (ToCategory (YnabCategoryId foodId, "Lebensmittel")); AmountText = "30,00"; Memo = "" }
              { Target = Some (ToCategory (YnabCategoryId homeId, "Haushalt")); AmountText = "12,80"; Memo = "" } ]
          Picker = NoSplitPicker
          Before = WasPlain (Some food)
          AmountFrom = None
          SaveError = None }
    let transferTo = LedgerAccountId (Guid.Parse "0195e8a0-0000-7000-8000-0000000000bb")
    { Name = "Kategorie und Split"
      Base = { ledger with SplitEditor = Some editor }
      Starts =
        [ on a "Kategorie setzen" (StartSetEntryCategory (a, Some (YnabCategoryId homeId)))
          on a "Kategorie zurück" (StartUndoCategory (a, Some food))
          on a "Übertrag setzen" (StartSetEntryTransfer (a, transferTo, false))
          on a "Split speichern" StartSaveSplits
          on a "Split zurück" (StartUndoSplit (a, [ splitLines.Head ]))
          on b "Zweite Buchung" (StartUndoCategory (b, Some food)) ]
      CallOf =
        function
        | RunSetEntryCategory (id, newId) ->
            Some { Entry = id; Ok = EntryCategorySet (id, newId, Ok changedCategory); Error = EntryCategorySet (id, newId, Error (Client.CallRefused "weg")) }
        | RunUndoCategory (id, previous) ->
            Some { Entry = id; Ok = EntryCategoryRestored (id, previous, Ok changedCategory); Error = EntryCategoryRestored (id, previous, Error (Client.CallRefused "weg")) }
        | RunSetEntryTransfer (id, target, undo) ->
            Some { Entry = id; Ok = EntryTransferSet (id, target, undo, Ok changedCategory); Error = EntryTransferSet (id, target, undo, Error (Client.CallRefused "weg")) }
        | RunSaveSplits (id, lines) ->
            Some { Entry = id; Ok = SplitsSaved (id, lines, Ok changedCategory); Error = SplitsSaved (id, lines, Error (Client.CallRefused "weg")) }
        | RunSaveSplitsWithAmount (id, lines, amount) ->
            Some { Entry = id; Ok = SplitsWithAmountSaved (id, lines, amount, Ok changedCategory); Error = SplitsWithAmountSaved (id, lines, amount, Error (Client.CallRefused "weg")) }
        | RunUndoSplit (id, lines) ->
            Some { Entry = id; Ok = SplitsRestored (id, lines, Ok changedCategory); Error = SplitsRestored (id, lines, Error (Client.CallRefused "weg")) }
        | _ -> None }

/// Aufteilen von der Karte (ledger-cyd1t) als weiterer Weg der Gruppe Kategorie: im Durchgehen auf einer aufgeteilten
/// Buchung, deren Entwurf sich sofort speichern lässt. Solange ein Aufruf der Gruppe für die Karte läuft, öffnet der
/// Link weder Detail noch Editor.
let private categoryReviewGroup : LockGroup =
    let split (n: int) = { entryOf n with CategoryId = None; CategoryName = None; CategoryGroupName = None; Splits = splitLines }
    let rows = [ split 1; entryOf 2 ]
    let opened = ledgerWith rows |> step ReviewOpened
    { Name = "Kategorie und Split im Durchgehen"
      Base = step (ReviewQueueLoaded (opened.ReviewGeneration, [], Ok rows)) opened
      Starts =
        [ openerOnCard "Aufteilen von der Karte" ReviewOpenSplit
          on a "Split speichern" StartSaveSplits
          on a "Kategorie setzen" (StartSetEntryCategory (a, Some (YnabCategoryId homeId)))
          on a "Split zurück" (StartUndoSplit (a, [ splitLines.Head ]))
          on b "Zweite Buchung" (StartSetEntryCategory (b, Some (YnabCategoryId homeId))) ]
      CallOf = categoryGroup.CallOf }

/// Die Wahl einer Regel auf der Karte (categorization-gkrpn) als weiterer Weg der Gruppe Kategorie: zwei Aufrufe hintereinander, die
/// Kategorie und der Vorrang, und „Erneut“ nur am Vorrang.
let private ruleChoiceGroup : LockGroup =
    let bare = { entryOf 1 with CategoryId = None; CategoryName = None; CategoryGroupName = None }
    let rows = [ bare; entryOf 2 ]
    let rule (n: int) (category: Guid) : ConflictingRule =
        { RuleId = RuleId (Guid.Parse $"0195c4a0-0000-7000-8000-{n:D12}"); RuleName = $"Regel {n}"; CategoryId = YnabCategoryId category; CategoryName = "x" }
    let rules = [ rule 1 foodId; rule 2 homeId ]
    let opened = ledgerWith rows |> step ReviewOpened
    { Name = "Wahl einer Regel"
      Base = step (ReviewQueueLoaded (opened.ReviewGeneration, [ { EntryId = a; Rules = rules; Winner = None } ], Ok rows)) opened
      Starts =
        [ on a "Regel wählen" (StartRuleChoice (Components.Ledger.EntryRules.choiceOf { EntryId = a; Subject = entrySubject bare; Rules = rules; Standing = None } rules.Head))
          on a "Wahl zurück" (StartUndoRuleChoice a)
          on a "Vorrang erneut" (RetryRulePrecedence a)
          on a "Übertrag setzen" (StartSetEntryTransfer (a, LedgerAccountId (Guid.Parse "0195e8a0-0000-7000-8000-0000000000bb"), false))
          on b "Zweite Buchung" (StartSetEntryCategory (b, Some (YnabCategoryId homeId))) ]
      CallOf =
        fun msg ->
            match msg with
            | RunSetRulePrecedence (id, _, _, _) ->
                Some { Entry = id; Ok = RulePrecedenceSet (id, Some [], Ok ()); Error = RulePrecedenceSet (id, Some [], Error (Client.CallRefused "weg")) }
            | RunUndoRulePrecedence (id, _) ->
                Some { Entry = id; Ok = RulePrecedenceUndone (id, Ok ()); Error = RulePrecedenceUndone (id, Error (Client.CallRefused "weg")) }
            | _ -> categoryGroup.CallOf msg }

let private reviewMarkOutcome : ReviewMarkOutcome =
    { Previous = { IsApproved = false; ClearedState = ReviewUncleared }; Change = ReviewMarkChanged }

let private reviewMarkGroup : LockGroup =
    { Name = "Prüfvermerk"
      Base = reviewingBoth ()
      Starts =
        [ on a "Prüfvermerk setzen" (StartSetReviewMark (a, Reviewed))
          on a "Wisch geprüft" (StartSwipeReviewed a)
          on a "Prüfvermerk zurück" (StartUndoReviewMark (a, reviewMarkOutcome.Previous))
          onCard "Passt, weiter" ReviewConfirm
          on b "Zweite Buchung" (StartSetReviewMark (b, Reviewed)) ]
      CallOf =
        function
        | RunSetReviewMark (id, target) ->
            Some { Entry = id; Ok = ReviewMarkSet (id, target, Ok reviewMarkOutcome); Error = ReviewMarkSet (id, target, Error (Client.CallRefused "weg")) }
        | RunSwipeReviewed id ->
            Some { Entry = id; Ok = SwipeReviewedDone (id, Some "Geprüft", Ok reviewMarkOutcome); Error = SwipeReviewedDone (id, Some "Geprüft", Error (Client.CallRefused "weg")) }
        | RunUndoReviewMark (id, previous) ->
            Some { Entry = id; Ok = ReviewMarkRestored (id, previous, Ok reviewMarkOutcome); Error = ReviewMarkRestored (id, previous, Error (Client.CallRefused "weg")) }
        | RunReviewConfirm id ->
            Some { Entry = id; Ok = ReviewConfirmed (id, Ok reviewMarkOutcome); Error = ReviewConfirmed (id, Error (Client.CallRefused "weg")) }
        | _ -> None }


let private lenaGroup : LockGroup =
    { Name = "Rückfrage"
      Base = reviewingBoth ()
      Starts =
        [ on a "Lena fragen" (StartQuestion (a, AskUser lenaUser))
          on a "Lena zurück" (StartUndoQuestion (undoLenaAsked a))
          onCard "Lena auf der Karte" ReviewAsk
          on b "Zweite Buchung" (StartQuestion (b, AskUser lenaUser))
          on b "Zweite Buchung zurück" (StartUndoQuestion (undoLenaAsked b)) ]
      CallOf =
        function
        | RunQuestion (id, command) ->
            Some { Entry = id; Ok = QuestionAnswered (id, command, Ok (lenaAsked id)); Error = QuestionAnswered (id, command, Error (Client.CallRefused "weg")) }
        | RunUndoQuestion undo ->
            let withdrawn = questionOutcome undo.EntryId (Some (toLena undo.EntryId)) None
            Some { Entry = undo.EntryId; Ok = QuestionUndone (undo, Ok withdrawn); Error = QuestionUndone (undo, Error (Client.CallRefused "weg")) }
        | _ -> None }

let private memoOutcome : MemoOutcome =
    { PreviousMemo = None; CurrentMemo = Some "Wocheneinkauf"; MemoChange = MemoChanged }

let private memoGroup : LockGroup =
    let ledger = ledgerWith [ entryOf 1; entryOf 2 ]
    { Name = "Memo"
      Base = { ledger with MemoEdit = Some { MemoEntryId = a; MemoDraft = "Wocheneinkauf" } }
      Starts =
        [ on a "Memo speichern" (StartSaveMemo a)
          on a "Memo zurück" (StartUndoMemo (a, Some "alt"))
          on b "Zweite Buchung" (StartUndoMemo (b, Some "alt")) ]
      CallOf =
        function
        | RunSetMemo (id, _) -> Some { Entry = id; Ok = MemoSet (id, Ok memoOutcome); Error = MemoSet (id, Error (Client.CallRefused "weg")) }
        | RunUndoMemo (id, _) -> Some { Entry = id; Ok = MemoRestored (id, Ok memoOutcome); Error = MemoRestored (id, Error (Client.CallRefused "weg")) }
        | _ -> None }

let private amountOutcome : AmountOutcome =
    { PreviousAmount = eur -42.80m; CurrentAmount = eur -45m; AmountChange = AmountChanged; CounterpartEntryId = None }

let private amountGroup : LockGroup =
    let ledger = ledgerWith [ entryOf 1; entryOf 2 ]
    let opened = step (OpenAmountEdit a) ledger
    { Name = "Betrag"
      Base = step (AmountDraftChanged "45") opened
      Starts =
        [ on a "Betrag speichern" (StartSaveAmount a)
          on a "Betrag zurück" (StartUndoAmount (a, -42.80m))
          on b "Zweite Buchung" (StartUndoAmount (b, -42.80m)) ]
      CallOf =
        function
        | RunSetAmount (id, _) -> Some { Entry = id; Ok = AmountSet (id, Ok amountOutcome); Error = AmountSet (id, Error (Client.CallRefused "weg")) }
        | RunUndoAmount (id, _) -> Some { Entry = id; Ok = AmountRestored (id, Ok amountOutcome); Error = AmountRestored (id, Error (Client.CallRefused "weg")) }
        | _ -> None }

/// Läuft die Aufzählung einer Gruppe und prüft, dass jeder Start-Zweig mindestens einmal startete und jede
/// Antwortart mindestens einmal zugestellt wurde (sonst prüft "wieder frei" nichts).
let private walkTest (group: LockGroup) (depth: int) : Test =
    test $"{group.Name}: höchstens ein Aufruf je Buchung, gesperrt heißt still, nach Erfolg und nach Fehler wieder frei" {
        let fired, answered = walk group depth
        for start in group.Starts |> List.filter (fun s -> s.Calls) do
            Expect.isTrue (fired.Contains start.Name) $"{group.Name}: {start.Name} startete nie, die Aufzählung prüft ihn nicht"
        for kind in [ "Ok"; "Error" ] do
            Expect.isTrue (answered.Contains kind) $"{group.Name}: keine {kind}-Antwort zugestellt, die Aufzählung prüft sie nicht"
    }

[<Tests>]
let rowLockWays =
    testList "Zeilen-Sperre je Buchung und Gruppe" [
        testList "Kategorie und Split" [ walkTest categoryGroup 8 ]
        testList "Kategorie und Split im Durchgehen" [ walkTest categoryReviewGroup 8 ]
        testList "Wahl einer Regel" [ walkTest ruleChoiceGroup 7 ]
        testList "Prüfvermerk" [ walkTest reviewMarkGroup 8 ]
        testList "Rückfrage" [ walkTest lenaGroup 8 ]
        testList "Memo" [ walkTest memoGroup 8 ]
        testList "Betrag" [ walkTest amountGroup 8 ]
    ]
