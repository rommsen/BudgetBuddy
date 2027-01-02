module LedgerChangeFollowUpsTests

// ledger-etfe2: Nach einer Änderung zeigte BB alte Stände. Jede Antwort zählte ihre Folgeabfragen von Hand auf, an acht
// Stellen fehlten die Kontostände. Jetzt nennt `afterBookingChange` die Folgen: Geld bewegt (Stände, Liste, Kategorien)
// oder nur diese Buchung (sie liest sich neu). Dazu das stille Nachladen im Vordergrund und nach „Abrufen“.

open System
open Microsoft.FSharp.Reflection
open Expecto
open Shared.Domain
open Shared.Budgeting
open Types
open Components.Ledger.Types

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }
let private accountA = Guid.Parse "0195e7fe-0000-7000-8000-0000000000aa"
let private accountB = Guid.Parse "0195e7fe-0000-7000-8000-0000000000bb"
let private foodId = Guid.Parse "0195e7fe-0000-7000-8000-0000000000f1"
let private homeId = Guid.Parse "0195e7fe-0000-7000-8000-0000000000f2"
let private food : CategoryChoice = { CategoryId = YnabCategoryId foodId; CategoryName = "Lebensmittel" }
let private home : CategoryChoice = { CategoryId = YnabCategoryId homeId; CategoryName = "Haushalt" }

let private categories : YnabCategory list =
    [ { Id = food.CategoryId; Name = "Lebensmittel"; GroupName = "Alltag"; Available = Some (eur 120m) }
      { Id = home.CategoryId; Name = "Haushalt"; GroupName = "Alltag"; Available = Some (eur 50m) } ]

let private accounts : LedgerAccountsView =
    { Accounts =
        [ { Id = accountA; Name = "Giro"; Kind = LedgerBankAccount; OnBudget = true; YnabAccountId = None; Closed = false }
          { Id = accountB; Name = "Tagesgeld"; Kind = LedgerBankAccount; OnBudget = true; YnabAccountId = None; Closed = false } ]
      DefaultAccountId = Some accountA }

/// Eine Buchung von heute auf Konto A in „Lebensmittel“, noch zu prüfen.
let private entryOf (n: int) (amount: decimal) : LedgerEntryView =
    { LedgerSelectionTests.entryOf n amount true false with
        AccountId = accountA
        Date = DateTime.Today
        CategoryId = Some foodId
        CategoryName = Some "Lebensmittel"
        CategoryGroupName = Some "Alltag" }

let private row = entryOf 1 -40m
let private other = entryOf 2 -10m

/// Führt die Befehle aus und sammelt ihre Nachrichten. Effekte mit Gerätespeicher oder Proxy laufen unter .NET nicht.
let private dispatched (cmd: Elmish.Cmd<'msg>) : 'msg list =
    let sent = ResizeArray<'msg>()
    for effect in cmd do
        try effect sent.Add with _ -> ()
    List.ofSeq sent

let private run (msg: Msg) (model: Model) : Model * Msg list =
    let model', cmd, _ = Components.Ledger.State.update msg model
    model', dispatched cmd

let private step (msg: Msg) (model: Model) : Model = fst (run msg model)

let private pageOf (rows: LedgerEntryView list) : LedgerEntryPage =
    { Entries = rows
      TotalCount = List.length rows
      TotalAmount = eur (rows |> List.sumBy (fun e -> e.Amount.Amount))
      DeletedCount = 0
      NeedsReviewCount = List.length rows
      QuestionCounts = Map.empty
      WithoutCategoryCount = 0 }

/// „Alle im Budget“ mit zwei geladenen Buchungen, das Detail der ersten offen.
let private ledger () : Model =
    { fst (Components.Ledger.State.init ()) with
        Accounts = Success accounts
        SelectedFilter = Some AllAccounts
        Categories = Success categories
        CategoriesLoadedAt = Some DateTime.Now
        Users = withLena
        DetailForm = DetailSheet }
    |> fun m -> step (EntriesPageLoaded (m.EntriesGeneration, 0, Ok (pageOf [ row; other ]))) m
    |> fun m -> { m with DetailFor = Some row }

/// Das Durchgehen mit geladener Schlange.
let private reviewing (queue: LedgerEntryView list) : Model =
    let opened = { ledger () with DetailFor = None; Entries = Success queue } |> step ReviewOpened
    step (ReviewQueueLoaded (opened.ReviewGeneration, [], Ok queue)) opened

/// Ein Server mit dem Stand `stored`: beantwortet jedes Neulesen einer Buchung aus `sent`.
let private answerRereads (stored: LedgerEntryView) (sent: Msg list) (model: Model) : Model =
    (model, sent)
    ||> List.fold (fun m msg ->
        match msg with
        | RunRefreshEntry id when id = stored.Id ->
            step (Components.Ledger.State.entryRefreshAnswer m id (Ok (Some stored))) m
        | RunReviewRefresh id when id = stored.Id -> step (ReviewEntryRefreshed (id, 0, m.DetailFor, Ok (Some stored))) m
        | _ -> m)

// ============================================
// Die Tabelle aller Antworten
// ============================================

let private outcome (previousTransfer: LedgerAccountId option) : CategoryChangeOutcome =
    { Previous = Some food
      Change = CategoryChanged
      PreviousTransferAccountId = previousTransfer
      LinkedCounterpartDate = None
      ChangedEntries = None }

let private plain = outcome None
let private fromTransfer = outcome (Some (LedgerAccountId accountB))
let private lines : TransactionSplit list =
    [ { Target = ToCategory (food.CategoryId, "Lebensmittel"); Amount = eur -30m; Memo = None }
      { Target = ToTransfer (LedgerAccountId accountB, "Tagesgeld"); Amount = eur -10m; Memo = None } ]
let private amountOutcome (after: decimal) : AmountOutcome =
    { PreviousAmount = row.Amount; CurrentAmount = eur after; AmountChange = AmountChanged; CounterpartEntryId = None }
let private memoOutcome : MemoOutcome = { PreviousMemo = None; CurrentMemo = Some "Milch"; MemoChange = MemoChanged }
let private payeeOutcome : PayeeOutcome = { PreviousPayee = Some "Rewe"; CurrentPayee = Some "Aldi"; PayeeChange = PayeeChanged }
let private markState : ReviewMarkState = { IsApproved = false; ClearedState = ReviewUncleared }
let private markOutcome : ReviewMarkOutcome = { Previous = markState; Change = ReviewMarkChanged }
let private categoryBatch : CategoryBatchOutcome =
    { Changed = [ { EntryId = row.Id; Previous = Some food } ]; UnchangedCount = 0; Skipped = [] }

type private Follow =
    /// Beträge, Konten oder Gegenbuchungen: Kontostände, Liste und Kategorien laden.
    | Money
    /// Nur Kategorie oder Memo: die Buchung liest neu, keine Kontostände und keine Liste.
    | EntryOnly
    /// Weder Geld noch Kategorie noch Memo: keine Kontostände.
    | NoMoney

/// Zählt die Zahl „zu prüfen“ in Seitenleiste und Kopf danach neu (ledger-q8a02)? Ein Übertrag und eine Aufteilung können
/// eine ungeprüfte Gegenbuchung anlegen oder wegnehmen.
type private ReviewStand =
    | CountsAgain
    | CountStays

/// Lädt eine späte Antwort das Budget und die Übersicht nach (ledger-k479r)? Alles, was Geld oder eine Kategorie ändert.
type private MonthStand =
    | MonthReadAgain
    | MonthStays
    /// Nur die Übersicht lädt neu: Rückfragen seit ledger-g6jy5, der Monat bleibt.
    | OnlyOverview

/// Jede Antwort auf einen ändernden Befehl mit ihren Folgen. Eine neue Nachricht mit `Result` fehlt hier oder in
/// `readAnswers` und macht den Test unten rot.
let private changeAnswers : (string * Msg * Follow * ReviewStand * MonthStand) list =
    let id = row.Id
    [ "Kategorie", EntryCategorySet (id, Some home.CategoryId, Ok plain), EntryOnly, CountStays, MonthReadAgain
      "Kategorie Rückgängig", EntryCategoryRestored (id, Some home, Ok plain), EntryOnly, CountStays, MonthReadAgain
      "Übertrag gelöst über die Kategorie", EntryCategorySet (id, Some home.CategoryId, Ok fromTransfer), Money, CountsAgain, MonthReadAgain
      "Übertrag gelöst, Rückgängig", EntryCategoryRestored (id, Some home, Ok fromTransfer), Money, CountsAgain, MonthReadAgain
      "Übertrag gesetzt", EntryTransferSet (id, LedgerAccountId accountB, false, Ok plain), Money, CountsAgain, MonthReadAgain
      "Übertrag gewechselt", EntryTransferSet (id, LedgerAccountId accountB, false, Ok fromTransfer), Money, CountsAgain, MonthReadAgain
      "Übertrag wiederhergestellt", EntryTransferSet (id, LedgerAccountId accountB, true, Ok plain), Money, CountsAgain, MonthReadAgain
      "Aufteilung", SplitsSaved (id, lines, Ok plain), Money, CountsAgain, MonthReadAgain
      "Aufteilung Rückgängig", SplitsRestored (id, lines, Ok plain), Money, CountsAgain, MonthReadAgain
      "Betrag und Aufteilung", SplitsWithAmountSaved (id, lines, eur -40m, Ok plain), Money, CountsAgain, MonthReadAgain
      "Betrag", AmountSet (id, Ok (amountOutcome -45m)), Money, CountStays, MonthReadAgain
      "Betrag Rückgängig", AmountRestored (id, Ok (amountOutcome -45m)), Money, CountStays, MonthReadAgain
      "Anlegen", CaptureSubmitted (Ok { EntryId = Guid.NewGuid(); AccountName = "Giro" }), Money, CountsAgain, MonthReadAgain
      "Anlegen Rückgängig", CapturedDiscarded (id, Ok ()), Money, CountsAgain, MonthReadAgain
      "Löschen", EntryDeleteFinished (id, Ok ()), Money, CountsAgain, MonthReadAgain
      "Wiederherstellen", EntryRestoreFinished (id, Ok ()), Money, CountsAgain, MonthReadAgain
      "Dublette ist neu", ReviewConfirmedNew (id, Ok ()), Money, CountsAgain, MonthReadAgain
      "Dublette verworfen", ReviewDiscarded (id, Ok ()), Money, CountsAgain, MonthReadAgain
      "Dublette Rückgängig", DiscardedDuplicateRestored (id, Ok ()), Money, CountsAgain, MonthReadAgain
      "Gegenbuchung zurückgeholt", CounterpartTakeoverRevoked (id, Ok ()), Money, CountsAgain, MonthReadAgain
      "Memo", MemoSet (id, Ok memoOutcome), EntryOnly, CountStays, MonthStays
      "Memo Rückgängig", MemoRestored (id, Ok memoOutcome), EntryOnly, CountStays, MonthStays
      "Kategorie für die Auswahl", CategoryBatchDone (Some home.CategoryId, Ok categoryBatch), EntryOnly, CountStays, MonthReadAgain
      "Kategorie für die Auswahl Rückgängig", CategoryBatchRestored [ Some home, Ok categoryBatch ], EntryOnly, CountStays, MonthReadAgain
      "Payee", PayeeSet (id, Ok payeeOutcome), NoMoney, CountStays, MonthStays
      "Payee Rückgängig", PayeeRestored (id, Ok payeeOutcome), NoMoney, CountStays, MonthStays
      "Rückfrage", QuestionAnswered (id, AskUser lenaUser, Ok (lenaAsked id)), NoMoney, CountStays, OnlyOverview
      "Rückfrage Rückgängig", QuestionUndone (undoLenaAsked id, Ok (questionOutcome id (Some (toLena id)) None)), NoMoney, CountStays, OnlyOverview
      "Rückfrage für die Auswahl", QuestionBatchDone (BatchAsk lenaUser, Ok { Changed = []; UnchangedCount = 0; FailedCount = 0; HeldCount = 0 }), NoMoney, CountStays, OnlyOverview
      "Rückfrage für die Auswahl Rückgängig", QuestionBatchUndone (Ok { Changed = []; UnchangedCount = 0; FailedCount = 0; HeldCount = 0 }), NoMoney, CountStays, OnlyOverview
      // categorization-gkrpn: ändern eine Regel und keine Buchung.
      "Vorrang", RulePrecedenceSet (id, Some [], Ok ()), NoMoney, CountStays, MonthStays
      "Vorrang Rückgängig", RulePrecedenceUndone (id, Ok ()), NoMoney, CountStays, MonthStays
      "Betrag einer Regel", RuleAmountSet (id, RuleId id, Components.Ledger.EntryRules.ToNewAmount (eur 9.99m), Ok ()), NoMoney, CountStays, MonthStays
      "Geprüft", ReviewMarkSet (id, Reviewed, Ok markOutcome), NoMoney, CountsAgain, MonthStays
      "Geprüft per Wisch", SwipeReviewedDone (id, None, Ok markOutcome), NoMoney, CountsAgain, MonthStays
      "Geprüft Rückgängig", ReviewMarkRestored (id, markState, Ok markOutcome), NoMoney, CountsAgain, MonthStays
      "Passt, weiter", ReviewConfirmed (id, Ok markOutcome), NoMoney, CountsAgain, MonthStays
      "Geprüft für die Auswahl", ReviewMarkBatchDone (Ok { Changed = []; UnchangedCount = 0; FailedCount = 0; HeldCount = 0 }), NoMoney, CountsAgain, MonthStays
      "Geprüft für die Auswahl Rückgängig", ReviewMarkBatchRestored ([], Ok { Changed = []; UnchangedCount = 0; FailedCount = 0; HeldCount = 0 }), NoMoney, CountsAgain, MonthStays ]

/// Dasselbe Modell, wartend auf diese Antwort zu einer Regel: ohne laufenden Schritt verwürfe `update` sie, und die Zeile oben prüfte nichts.
let private waitingFor (answer: Msg) (model: Model) : Model =
    let id = row.Id
    let rule (n: int) (category: CategoryChoice) : ConflictingRule =
        { RuleId = RuleId (Guid.Parse $"0195c4b0-0000-7000-8000-{n:D12}"); RuleName = $"Regel {n}"; CategoryId = category.CategoryId; CategoryName = category.CategoryName }
    let choosing step =
        let rules = [ rule 1 food; rule 2 home ]
        let choice = { Components.Ledger.EntryRules.choiceOf { EntryId = id; Subject = entrySubject row; Rules = rules; Standing = None } rules.Head with PrecedenceBefore = Some []; Step = step }
        { model with RuleChoices = Map.ofList [ id, choice ] }
    match answer with
    | RulePrecedenceSet _ -> choosing Components.Ledger.EntryRules.SavingPrecedence
    | RulePrecedenceUndone _ -> choosing Components.Ledger.EntryRules.UndoingPrecedence
    | RuleAmountSet _ ->
        let offer : Components.Ledger.EntryRules.RuleAmountOffer =
            { EntryId = id; CategoryId = food.CategoryId; Subject = entrySubject row; RuleId = RuleId id; RuleName = "Regel"
              OldAmount = eur 8.99m; NewAmount = eur 9.99m; Step = Components.Ledger.EntryRules.ChangingAmount }
        { model with RuleOffer = Some (RuleAmountShown offer) }
    | _ -> model

/// Antworten auf Abfragen: sie ändern nichts auf dem Server. `SecurityClassified` steht für sich: die Liste lädt dort mit
/// den Konten (`RefreshAccounts`), geprüft in LedgerDepotViewClientTests.
let private readAnswers : Set<string> =
    set [ "AccountsLoaded"; "AccountsRefreshed"; "BalancesLoaded"; "BankComparisonLoaded"; "DepotViewsLoaded"
          "SecurityClassified"; "MonthFlowLoaded"; "SyncHistoryLoaded"; "EntriesPageLoaded"; "EntriesRefreshed"
          "PayeeChoicesLoaded"; "HistoryLoaded"; "CategoriesLoaded"; "CategorySuggestionsLoaded"; "CaptureDefaultsLoaded"
          "CapturePayeeCategoryLoaded"; "TransferTargetsLoaded"; "EntryRefreshed"; "QuestionReread"; "RouteEntryLoaded"
          "RuleOfferChecked"; "TotalsRefreshed"; "ReviewQueueLoaded"; "NewQuestionsLoaded"; "ReviewEntryRefreshed"
          "ReviewSuggestionsLoaded"; "ReviewMatchLoaded" ]

let private isReread (id: Guid) (msg: Msg) = (msg = RunRefreshEntry id || msg = RunReviewRefresh id)

[<Tests>]
let followUpTests =
    testList "Kassenbuch: Folgen einer Änderung" [

        // Regression: nach Übertrag, Aufteilung, Verwerfen und „Gegenbuchung zurückholen“ blieben die Kontostände alt.
        for name, answer, follow, _, _ in changeAnswers do
            testCase $"Was nach der Antwort lädt: {name}" <| fun () ->
                let waiting = waitingFor answer (ledger ())
                let after, sent = run answer waiting
                if not waiting.RuleChoices.IsEmpty || waiting.RuleOffer.IsSome then Expect.notEqual (after.RuleChoices, after.RuleOffer) (waiting.RuleChoices, waiting.RuleOffer) "die Antwort zählt"
                let loads = [ LoadBalances; RefreshEntries; LoadCategories ]
                match follow with
                | Money ->
                    for load in loads do
                        Expect.equal (sent |> List.filter ((=) load) |> List.length) 1 $"{load} genau einmal"
                | EntryOnly ->
                    Expect.equal (sent |> List.filter (isReread row.Id) |> List.length) 1 "die Buchung liest einmal neu"
                    Expect.isFalse (List.contains LoadBalances sent) "keine Kontostände"
                    Expect.isFalse (List.contains RefreshEntries sent) "keine Liste"
                | NoMoney -> Expect.isFalse (List.contains LoadBalances sent) "keine Kontostände"

        testCase "Jede Nachricht mit einer Antwort des Servers ist als Änderung oder Abfrage eingeordnet" <| fun () ->
            let caseName (msg: Msg) = (FSharpValue.GetUnionFields (msg, typeof<Msg>) |> fst).Name
            let changes = changeAnswers |> List.map (fun (_, msg, _, _, _) -> caseName msg) |> Set.ofList
            let answers =
                FSharpType.GetUnionCases typeof<Msg>
                |> Array.filter (fun case -> case.GetFields () |> Array.exists (fun f -> f.PropertyType.ToString().Contains "FSharpResult"))
                |> Array.map (fun case -> case.Name)
                |> Set.ofArray
            Expect.equal (Set.union changes readAnswers) answers "neue Antwort: in `changeAnswers` oder `readAnswers` eintragen"
            Expect.isEmpty (Set.intersect changes readAnswers) "nie beides"

        testCase "Ohne Änderung lädt nichts nach" <| fun () ->
            let unchanged = { plain with Change = CategoryUnchanged }
            for answer in
                [ EntryCategorySet (row.Id, Some food.CategoryId, Ok unchanged)
                  EntryTransferSet (row.Id, LedgerAccountId accountB, false, Ok unchanged)
                  SplitsSaved (row.Id, lines, Ok unchanged)
                  AmountSet (row.Id, Ok { amountOutcome -40m with AmountChange = AmountUnchanged }) ] do
                let _, sent = run answer (ledger ())
                Expect.isFalse (sent |> List.exists (fun m -> m = LoadBalances || m = RefreshEntries || isReread row.Id m)) $"{answer}"

        testCase "Im Durchgehen lädt eine Kategorieänderung nur die Karte neu, Verwerfen und Rückgängig laden Geld nach" <| fun () ->
            let reviewed = reviewing [ row; other ]
            let _, sent = run (EntryCategorySet (row.Id, Some home.CategoryId, Ok plain)) reviewed
            Expect.equal (sent |> List.filter (isReread row.Id)) [ RunReviewRefresh row.Id ] "die Karte liest einmal neu"
            Expect.isFalse (sent |> List.exists (fun m -> m = LoadBalances || m = RefreshEntries || m = LoadCategories)) "sonst nichts"
            let discarded, sentDiscard = run (ReviewDiscarded (row.Id, Ok ())) reviewed
            Expect.contains sentDiscard LoadBalances "Verwerfen: Kontostände"
            let _, sentRestore = run (DiscardedDuplicateRestored (row.Id, Ok ())) discarded
            Expect.contains sentRestore LoadBalances "Rückgängig: Kontostände"
            Expect.equal (sentRestore |> List.filter ((=) (RunReviewRefresh row.Id)) |> List.length) 1 "die Karte liest einmal"

        // Regression: „Übertrag auf Konto B“ legte die Gegenbuchung an, in „Alle im Budget“ fehlte sie, der Stand von B
        // blieb alt.
        testCase "Nach Übertrag auf Konto B stehen die Gegenbuchung in der Liste und der neue Stand von B da" <| fun () ->
            let counterpart = { entryOf 3 40m with AccountId = accountB; IsTransfer = true; CategoryId = None; CategoryName = None }
            let transferred = { row with IsTransfer = true; TransferAccountId = Some (LedgerAccountId accountB); CategoryId = None; CategoryName = None }
            let balances amountB : LedgerAccountBalanceView list = [ { AccountId = accountB; Balance = eur amountB } ]
            let before = { ledger () with Balances = Success (balances 100m) }
            let after, sent = run (EntryTransferSet (row.Id, LedgerAccountId accountB, false, Ok plain)) before
            let settled =
                (after, sent)
                ||> List.fold (fun m msg ->
                    match msg with
                    | RefreshEntries ->
                        let started = step RefreshEntries m
                        step (Components.Ledger.State.entriesRefreshAnswer started (Ok (pageOf [ transferred; counterpart; other ]))) started
                    | LoadBalances ->
                        let started = step LoadBalances m
                        step (BalancesLoaded (started.BalancesGeneration, Ok (balances 140m))) started
                    | _ -> m)
            let shown = settled.Entries |> RemoteData.withDefault [] |> List.map (fun e -> e.Id)
            Expect.equal shown [ row.Id; counterpart.Id; other.Id ] "die Gegenbuchung steht in „Alle im Budget“"
            Expect.equal settled.Balances (Success (balances 140m)) "Stand von B"

        // Regression: nach dem Ändern des Betrags blieb Available auf dem Stand mit dem alten Betrag, die Karte nach dem
        // Umbuchen nahm der alten Kategorie den neuen Betrag aus dem alten Stand.
        testCase "Betrag ändern und sofort umbuchen: die Karte Budget nach dem Wechsel rechnet mit dem neuen Betrag" <| fun () ->
            let changed = step (AmountSet (row.Id, Ok (amountOutcome -60m))) (ledger ())
            let moved = step (EntryCategorySet (row.Id, Some home.CategoryId, Ok plain)) changed
            match moved.CategoryCard with
            | Some card ->
                Expect.equal
                    (card.Lines |> List.map (fun l -> l.OldText, l.NewText))
                    [ Some "100,00 €", Some "160,00 €"; Some "50,00 €", Some "-10,00 €" ]
                    "Lebensmittel 120 - 20 = 100, danach 160; Haushalt 50 - 60"
            | None -> failtest "keine Karte"

        // Die Fortschreibung nach dem Umbuchen verwirft die Antwort eines laufenden Abrufs (ledger-pfhdq). Ohne neuen Abruf
        // bliebe Available aller übrigen Kategorien auf dem Stand vor der Änderung am Geld.
        testCase "Eine Kategorieänderung während eines Abrufs der Kategorien startet ihn neu" <| fun () ->
            let fetching = { ledger () with CategoriesFetch = CategoriesFetching 3; CategoriesGeneration = 3 }
            let _, sent = run (EntryCategorySet (row.Id, Some home.CategoryId, Ok plain)) fetching
            Expect.contains sent LoadCategories "neu gelesen"
            let _, calm = run (EntryCategorySet (row.Id, Some home.CategoryId, Ok plain)) (ledger ())
            Expect.isFalse (List.contains LoadCategories calm) "ohne laufenden Abruf nicht"

        // Regression: ein unveränderter Betrag machte die Antwort eines laufenden Abrufs alt, ohne einen neuen zu starten;
        // ohne geladene Kategorien gibt es nichts fortzuschreiben, die Antwort des ersten Abrufs zählt.
        testCase "Ein Betrag verwirft einen laufenden Abruf der Kategorien nur, wenn er Available fortschreibt" <| fun () ->
            let fetching stand = { ledger () with Categories = stand; CategoriesFetch = CategoriesFetching 3; CategoriesGeneration = 3 }
            let read = categories |> List.map (fun c -> { c with Available = Some (eur 7m) })
            let settled answer model = (model |> step (AmountSet (row.Id, Ok answer)) |> step (CategoriesLoaded (3, Ok read))).Categories
            let unchanged = { amountOutcome -40m with AmountChange = AmountUnchanged }
            Expect.equal (settled unchanged (fetching (Success categories))) (Success read) "unverändert: die Antwort zählt"
            Expect.equal (settled (amountOutcome -60m) (fetching Loading)) (Success read) "erster Abruf: die Antwort zählt"

        // Regression: „aus Bestellnummer“ blieb nach eigener Wahl auf der Karte stehen.
        testCase "Nach eigener Kategoriewahl auf der Karte steht aus Bestellnummer nicht mehr da" <| fun () ->
            let card = { row with CategoryFromOrderId = true }
            let before = reviewing [ card; other ]
            Expect.equal (reviewCardOf before |> Option.map (fun e -> e.CategoryFromOrderId)) (Some true) "vorher steht es da"
            let chosen, sent = run (EntryCategorySet (card.Id, Some home.CategoryId, Ok plain)) before
            let stored = { card with CategoryId = Some homeId; CategoryName = Some "Haushalt"; CategoryFromOrderId = false }
            let shown = answerRereads stored sent chosen
            Expect.equal (reviewCardOf shown |> Option.map (fun e -> e.Id, e.CategoryFromOrderId)) (Some (card.Id, false)) "dieselbe Karte ohne Hinweis"

        testCase "Nach eigener Kategoriewahl verschwindet der Hinweis auf die ersetzte Gegenbuchung im Detail" <| fun () ->
            let entry = { row with ReplacedCounterpartDate = Some (DateTime (2026, 12, 9)) }
            let opened = { ledger () with Entries = Success [ entry; other ]; DetailFor = Some entry }
            let chosen, sent = run (EntryCategorySet (entry.Id, Some home.CategoryId, Ok plain)) opened
            let stored = { entry with CategoryId = Some homeId; CategoryName = Some "Haushalt"; ReplacedCounterpartDate = None }
            let shown = answerRereads stored sent chosen
            Expect.isNone (shown.DetailFor |> Option.bind counterpartTakeoverHint) "kein Hinweis"

        // Die Buchung liest jetzt nach jeder Kategorieänderung neu. Kennt die Antwort schon „Geprüft“ oder „Lena“, bevor deren
        // eigene Antwort da ist, zählte der Zähler die Änderung sonst nie.
        testCase "Läuft an der Buchung ein Prüfvermerk oder Lena, trägt das Neulesen ihn nicht ein, die Zähler stimmen" <| fun () ->
            let marking = ledger () |> step (StartSetReviewMark (row.Id, Reviewed))
            let reread = answerRereads { row with NeedsReview = false } [ RunRefreshEntry row.Id ] marking
            let marked = step (ReviewMarkSet (row.Id, Reviewed, Ok markOutcome)) reread
            Expect.equal marked.NeedsReviewCount 1 "zwei minus eine"
            let flagging = ledger () |> step (StartQuestion (row.Id, AskUser lenaUser))
            let reread = answerRereads { row with OpenQuestion = Some (toLena row.Id) } [ RunRefreshEntry row.Id ] flagging
            let flagged = step (QuestionAnswered (row.Id, AskUser lenaUser, Ok (lenaAsked row.Id))) reread
            Expect.equal flagged.QuestionCounts (countsOf [ lenaUser.Id, 1 ]) "eine Rückfrage"

        // Regression: lief „Geprüft“ oder „Lena fragen“ oder kam deren Antwort dazwischen, fiel das Neulesen weg und kam nie
        // nach; der Hinweis auf die ersetzte Gegenbuchung und „aus Bestellnummer“ blieben stehen.
        testCase "Ein Prüfvermerk oder Lena vor der Antwort des Neulesens hält die abgeleiteten Angaben nicht alt" <| fun () ->
            let derived = { row with CategoryFromOrderId = true; ReplacedCounterpartDate = Some (DateTime (2026, 12, 9)) }
            let stored = { row with CategoryFromOrderId = false; ReplacedCounterpartDate = None }
            let opened = { ledger () with Entries = Success [ derived; other ]; DetailFor = Some derived }
            for name, start, answer in
                [ "Geprüft", StartSetReviewMark (row.Id, Reviewed), ReviewMarkSet (row.Id, Reviewed, Ok markOutcome)
                  "Lena", StartQuestion (row.Id, AskUser lenaUser), QuestionAnswered (row.Id, AskUser lenaUser, Ok (lenaAsked row.Id)) ] do
                let reread = Components.Ledger.State.entryRefreshAnswer opened row.Id (Ok (Some stored))
                let marked = opened |> step start |> step answer
                for order, model in
                    [ "Neulesen zuerst", opened |> step start |> step reread |> step answer
                      "Neulesen zuletzt", marked |> step reread ] do
                    let shown = model.DetailFor.Value
                    Expect.equal (shown.CategoryFromOrderId, shown.ReplacedCounterpartDate) (false, None) $"{name}, {order}: Stand des Servers"
                    Expect.equal
                        (shown.NeedsReview, shown.OpenQuestion, model.NeedsReviewCount, model.QuestionCounts)
                        (marked.DetailFor.Value.NeedsReview, marked.DetailFor.Value.OpenQuestion, marked.NeedsReviewCount, marked.QuestionCounts)
                        $"{name}, {order}: Prüfvermerk, Rückfrage und Zähler"

        testCase "Hat sich die Buchung sonst geändert, fällt das Neulesen weg" <| fun () ->
            let opened = ledger ()
            let reread = Components.Ledger.State.entryRefreshAnswer opened row.Id (Ok (Some row))
            let after = opened |> step (MemoSet (row.Id, Ok memoOutcome)) |> step reread
            Expect.equal after.DetailFor.Value.Memo (Some "Milch") "das neue Memo bleibt"
    ]

// ============================================
// Zeilen, die nicht mehr zum Filter passen (ADR 0055 Punkt 9 samt Nachtrag)
// ============================================

let private bare (n: int) : LedgerEntryView =
    { entryOf n (-1m * decimal n) with CategoryId = None; CategoryName = None; CategoryGroupName = None }

/// Der Chip „Ohne Kategorie“ mit der ersten von drei Seiten (Buchungen 1 bis 100 von 250).
let private uncategorizedList () : Model =
    let model =
        { ledger () with
            Filters = { noFilters with WithoutCategory = true }
            DetailFor = None }
    step (EntriesPageLoaded (model.EntriesGeneration, 0, Ok { pageOf [ for n in 1..pageSize -> bare n ] with TotalCount = 250 })) model

let private idsOf (model: Model) = model.Entries |> RemoteData.withDefault [] |> List.map (fun e -> e.Id)
let private bareIds (numbers: int seq) = [ for n in numbers -> (bare n).Id ]

/// Führt `RefreshEntries` aus `sent` aus und beantwortet es mit `rows` von insgesamt `total` Treffern.
let private answerRefresh (rows: LedgerEntryView list) (total: int) (sent: Msg list) (model: Model) : Model =
    Expect.contains sent RefreshEntries "die Liste lädt nach"
    let started = step RefreshEntries model
    step (Components.Ledger.State.entriesRefreshAnswer started (Ok { pageOf rows with TotalCount = total })) started

let private pagingOf (model: Model) =
    match Components.Ledger.State.pageRequest model model.NextPage with
    | Some (query, _) -> query.Page, query.LocallyRemoved
    | None -> failtest "keine Abfrage"

let private toB = LedgerAccountId accountB

[<Tests>]
let filteredOutTests =
    testList "Kassenbuch: ausgegraute Zeilen und das stille Nachladen" [

        testCase "Übertrag bei Ohne Kategorie: die Zeile bleibt nach dem Nachladen ausgegraut an ihrem Platz, Rückgängig macht sie wieder zum Treffer" <| fun () ->
            let transferred, sent = run (EntryTransferSet ((bare 2).Id, toB, false, Ok plain)) (uncategorizedList ())
            Expect.equal transferred.FilteredOut (Set.singleton (bare 2).Id) "sofort ausgegraut"
            // Der Server kennt sie nicht mehr als Treffer und füllt das Fenster mit Buchung 101 auf.
            let reloaded = answerRefresh [ for n in 1..101 do if n <> 2 then bare n ] 249 sent transferred
            Expect.equal (idsOf reloaded) (bareIds [ 1..101 ]) "an ihrem Platz zwischen 1 und 3"
            Expect.equal reloaded.FilteredOut (Set.singleton (bare 2).Id) "weiter ausgegraut"
            Expect.equal (reloaded.TotalCount, reloaded.HasMoreEntries) (249, true) "Trefferzahl des Servers"
            Expect.equal reloaded.TotalAmount.Amount (-1m * decimal (5151 - 2)) "Summe ohne sie"
            Expect.equal (pagingOf reloaded) (1, 0) "die nächste Seite beginnt hinter 100 Treffern"
            let undone, sentUndo = run (EntryCategoryRestored ((bare 2).Id, None, Ok fromTransfer)) reloaded
            Expect.isEmpty undone.FilteredOut "wieder Treffer"
            let restored = answerRefresh [ for n in 1..100 -> bare n ] 250 sentUndo undone
            Expect.equal (idsOf restored) (bareIds [ 1..100 ]) "einmal in der Liste"
            Expect.isEmpty restored.FilteredOut "nicht ausgegraut"
            Expect.equal (restored.TotalCount, pagingOf restored) (250, (1, 0)) "Zahlen wie vorher"

        testCase "Mehrere ausgegraute Zeilen, auch am Ende, behalten ihre Reihenfolge, die letzte Seite endet richtig" <| fun () ->
            let first = uncategorizedList ()
            let full = step (EntriesPageLoaded (first.EntriesGeneration, 0, Ok (pageOf [ for n in 1..4 -> bare n ]))) first
            let gone, _ = run (EntryTransferSet ((bare 3).Id, toB, false, Ok plain)) full
            let gone, sent = run (EntryTransferSet ((bare 4).Id, toB, false, Ok plain)) gone
            let reloaded = answerRefresh [ bare 1; bare 2 ] 2 sent gone
            Expect.equal (idsOf reloaded) (bareIds [ 1..4 ]) "3 vor 4 am Ende"
            Expect.equal (reloaded.TotalCount, reloaded.HasMoreEntries) (2, false) "alles geladen"

        // Nach dem Nachladen beginnt die nächste Seite ohne Abzug. Macht „Rückgängig“ eine Zeile ohne neues Nachladen wieder
        // zum Treffer (Kategorie), rückt die Folge auf dem Server um eins: die Seite bringt eine Zeile doppelt.
        testCase "Weitere laden nach Nachladen und Rückgängig der Kategorie zeigt keine Zeile doppelt und lässt keine aus" <| fun () ->
            let categorized = step (EntryCategorySet ((bare 2).Id, Some food.CategoryId, Ok plain)) (uncategorizedList ())
            let moved, sent = run (EntryTransferSet ((bare 5).Id, toB, false, Ok plain)) categorized
            let reloaded = answerRefresh [ for n in 1..102 do if n <> 2 && n <> 5 then bare n ] 248 sent moved
            Expect.equal reloaded.FilteredOut (Set.ofList [ (bare 2).Id; (bare 5).Id ]) "beide ausgegraut"
            let undone = step (EntryCategoryRestored ((bare 2).Id, None, Ok plain)) reloaded
            let loading = step LoadMoreEntries undone
            let page, removed = pagingOf loading
            // Der Server ohne Buchung 5, ab dem Versatz der Anfrage.
            let hits = [ for n in 1..250 do if n <> 5 then bare n ]
            let next = hits |> List.skip (page * pageSize - removed) |> List.truncate pageSize
            let after = step (EntriesPageLoaded (loading.EntriesGeneration, page, Ok { pageOf next with TotalCount = 249 })) loading
            Expect.equal (idsOf after) (bareIds [ 1..List.length (idsOf after) ]) "lückenlos, keine doppelt"

        testCase "Betrag bei Sortierung nach Betrag: die Liste springt nicht um, die Leiste bleibt, Stände und Kategorien laden" <| fun () ->
            let sorted = { ledger () with Sort = { Field = SortByAmount; Direction = SortAsc } }
            let changed, sent = run (AmountSet (row.Id, Ok (amountOutcome -5m))) sorted
            Expect.isTrue changed.OrderStale "Leiste „Neu laden“"
            Expect.equal (idsOf changed) [ row.Id; other.Id ] "keine Zeile springt"
            Expect.isFalse (List.contains RefreshEntries sent) "die Liste lädt nicht still nach"
            for load in [ LoadBalances; LoadCategories; RunRefreshEntry row.Id; RunRefreshTotals ] do
                Expect.equal (sent |> List.filter ((=) load) |> List.length) 1 $"{load}"

        testCase "Verschiebt eine Änderung die Reihenfolge während eines Nachladens, bleibt die Leiste und die Liste springt nicht" <| fun () ->
            let sorted = { ledger () with Sort = { Field = SortByCategory; Direction = SortAsc } }
            let started = step RefreshEntries sorted
            let answer = Components.Ledger.State.entriesRefreshAnswer started (Ok (pageOf [ other; row ]))
            let changed = step (EntryCategorySet (row.Id, Some home.CategoryId, Ok plain)) started
            let after, sent = run answer changed
            Expect.isTrue after.OrderStale "Leiste"
            Expect.equal (idsOf after) [ row.Id; other.Id ] "Reihenfolge bleibt"
            Expect.isFalse (List.contains RefreshEntries sent) "kein neues Nachladen"

        // Regression: ein Nachladen, das auf „Weitere laden“ wartete, achtete nicht auf die Leiste. Die Liste sprang um, die
        // Leiste verschwand.
        testCase "Verschiebt eine Änderung die Reihenfolge, während ein Nachladen auf Weitere laden wartet, bleibt die Leiste" <| fun () ->
            for page in [ Ok { pageOf [ for n in 101..200 -> bare n ] with TotalCount = 250 }; Error "Netz" ] do
                let list = { uncategorizedList () with Filters = noFilters; Sort = { Field = SortByAmount; Direction = SortDesc } }
                let waiting = list |> step LoadMoreEntries |> step RefreshEntries
                Expect.equal waiting.ListActivity LoadingMoreThenRefresh "das Nachladen wartet"
                let changed = step (AmountSet ((bare 2).Id, Ok (amountOutcome -500m))) waiting
                let after, sent = run (EntriesPageLoaded (changed.EntriesGeneration, 1, page)) changed
                Expect.isTrue after.OrderStale "Leiste"
                Expect.equal (sent |> List.filter (fun m -> m = RefreshEntries || m = RunRefreshTotals)) [ RunRefreshTotals ] "nur Trefferzahl und Summe"

        // Regression: das Nachladen bringt Trefferzahl und Summe mit. Scheiterte danach eine ältere Summenabfrage, stand die
        // Leiste über einer frischen Liste.
        testCase "Scheitert eine Summenabfrage nach dem Nachladen, kommt keine Leiste" <| fun () ->
            let asked, totalsAnswer = Components.Ledger.State.startTotalsRefresh (uncategorizedList ())
            let reloaded = answerRefresh [ for n in 1..100 -> bare n ] 250 [ RefreshEntries ] asked
            Expect.isFalse reloaded.TotalsPending "keine Abfrage mehr offen"
            Expect.isFalse (step (totalsAnswer (Error "Netz")) reloaded).OrderStale "keine Leiste"

        // Regression: wurde eine ausgegraute Zeile auf dem Server wieder zum Treffer und kam mit „Weitere laden“, blieb sie
        // ausgegraut und im alten Stand.
        testCase "Bringt Weitere laden eine ausgegraute Zeile als Treffer, steht sie im neuen Stand an ihrem Platz" <| fun () ->
            let moved, sent = run (EntryTransferSet ((bare 100).Id, toB, false, Ok plain)) (uncategorizedList ())
            let reloaded = answerRefresh [ for n in 1..101 do if n <> 100 then bare n ] 200 sent moved
            let loading = step LoadMoreEntries reloaded
            let back = { bare 100 with Memo = Some "wieder ohne Kategorie" }
            let page = { pageOf (back :: [ for n in 102..200 -> bare n ]) with TotalCount = 200 }
            let after = step (EntriesPageLoaded (loading.EntriesGeneration, 1, Ok page)) loading
            Expect.isEmpty after.FilteredOut "nicht mehr ausgegraut"
            Expect.equal (idsOf after) (bareIds [ 1..200 ]) "an ihrem Platz, nicht doppelt"
            Expect.equal (after.Entries |> RemoteData.withDefault [] |> List.item 99) back "der neue Stand"
            Expect.isFalse after.HasMoreEntries "alles geladen"

        testCase "Eine ausgegraute Buchung, die gelöscht oder verworfen wird, bleibt nach dem Nachladen nicht stehen" <| fun () ->
            for answer in
                [ EntryDeleteFinished ((bare 2).Id, Ok ()); CapturedDiscarded ((bare 2).Id, Ok ()); ReviewDiscarded ((bare 2).Id, Ok ()) ] do
                let greyed = step (EntryCategorySet ((bare 2).Id, Some food.CategoryId, Ok plain)) (uncategorizedList ())
                let deleted, sent = run answer greyed
                let reloaded = answerRefresh [ for n in 1..101 do if n <> 2 then bare n ] 249 sent deleted
                Expect.isFalse (List.contains (bare 2).Id (idsOf reloaded)) $"{answer}"

        testCase "Verbindet ein Übertrag eine geladene Buchung, bleibt auch sie ausgegraut stehen" <| fun () ->
            let asTransfer n account = { bare n with IsTransfer = true; TransferAccountId = Some (LedgerAccountId account) }
            let linked = { plain with ChangedEntries = Some [ asTransfer 2 accountB; asTransfer 3 accountA ] }
            let moved, sent = run (EntryTransferSet ((bare 2).Id, toB, false, Ok linked)) (uncategorizedList ())
            let reloaded = answerRefresh [ for n in 1..102 do if n <> 2 && n <> 3 then bare n ] 248 sent moved
            Expect.equal (idsOf reloaded) (bareIds [ 1..102 ]) "beide an ihrem Platz"
            Expect.equal reloaded.FilteredOut (Set.ofList [ (bare 2).Id; (bare 3).Id ]) "beide ausgegraut"
    ]

/// Drei Zeilen in „Alle im Budget“, die dritte ein Übertrag von Giro auf Tagesgeld mit Payee „Transfer : Tagesgeld“.
let private transferRow =
    { bare 3 with Payee = Some "Transfer : Tagesgeld"; IsTransfer = true; TransferAccountId = Some toB }

/// Dieselbe Buchung, wie der Server sie nach dem Lösen hat: mit dem Payee von vor dem Übertrag und der gewählten Kategorie.
let private clearedRow =
    { bare 3 with Payee = Some "Aldi"; CategoryId = Some homeId; CategoryName = Some "Haushalt"; CategoryGroupName = Some "Alltag" }

let private listOf (rows: LedgerEntryView list) (sort: LedgerSort) (filters: Filters) (detail: LedgerEntryView option) : Model =
    let model = { ledger () with Sort = sort; Filters = filters; DetailFor = None }
    { step (EntriesPageLoaded (model.EntriesGeneration, 0, Ok (pageOf rows))) model with DetailFor = detail }

let private sortedBy (field: LedgerSortField) : LedgerSort = { Field = field; Direction = SortAsc }
let private searchTransfer = { noFilters with Search = Some "transfer" }

/// Erwartet: die Leiste steht, nichts springt, die Liste lädt nicht still nach.
let private expectStale (name: string) (before: Model) (after: Model, sent: Msg list) =
    Expect.isTrue after.OrderStale $"{name}: Leiste „Neu laden“"
    Expect.equal (idsOf after) (idsOf before) $"{name}: keine Zeile springt"
    Expect.isFalse (List.contains RefreshEntries sent) $"{name}: die Liste lädt nicht still nach"

[<Tests>]
let changedEntriesTests =
    // Regression (Verifier Iteration 2): der Server setzt beim Lösen den Payee von vor dem Übertrag, an der anderen Seite
    // Konto, Betrag oder Payee. Der Client kannte das nicht: die Liste sprang ohne Leiste um oder verlor die Zeile.
    testList "Kassenbuch: Übertrag und Aufteilung mit dem Stand des Servers" [

        let clearing =
            [ "Lösen", EntryCategorySet (transferRow.Id, Some home.CategoryId, Ok { fromTransfer with ChangedEntries = Some [ clearedRow ] })
              "Rückgängig des Setzens", EntryCategoryRestored (transferRow.Id, Some home, Ok { fromTransfer with ChangedEntries = Some [ clearedRow ] }) ]

        testCase "Übertrag lösen bei Sortierung nach Payee: die Leiste kommt, die Liste springt nicht" <| fun () ->
            for name, answer in clearing do
                for detail in [ Some transferRow; None ] do
                    let before = listOf [ bare 1; bare 2; transferRow ] (sortedBy SortByPayee) noFilters detail
                    expectStale $"{name}, Detail {detail.IsSome}" before (run answer before)

        testCase "Übertrag lösen bei Suche Transfer: die Zeile bleibt ausgegraut, auch wenn die Liste zuerst antwortet" <| fun () ->
            for name, answer in clearing do
                for detail in [ Some transferRow; None ] do
                    let changed, sent = run answer (listOf [ transferRow ] LedgerSort.defaultSort searchTransfer detail)
                    let reloaded = answerRefresh [] 0 sent changed
                    Expect.equal (idsOf reloaded) [ transferRow.Id ] $"{name}, Detail {detail.IsSome}: steht noch da"
                    Expect.equal reloaded.FilteredOut (Set.singleton transferRow.Id) $"{name}: ausgegraut"
                    Expect.equal ((reloaded.Entries |> RemoteData.withDefault []).Head.Payee) (Some "Aldi") $"{name}: Payee von davor"

        testCase "Die gelöste andere Seite bleibt bei Suche Transfer ausgegraut stehen" <| fun () ->
            let otherSide = { bare 4 with AccountId = accountB; Payee = Some "Transfer : Giro"; IsTransfer = true; TransferAccountId = Some (LedgerAccountId accountA) }
            let released = { otherSide with Payee = Some "Eingang"; IsTransfer = false; TransferAccountId = None }
            let answer = EntryCategorySet (transferRow.Id, Some home.CategoryId, Ok { fromTransfer with ChangedEntries = Some [ clearedRow; released ] })
            let changed, sent = run answer (listOf [ transferRow; otherSide ] LedgerSort.defaultSort searchTransfer None)
            let reloaded = answerRefresh [] 0 sent changed
            Expect.equal reloaded.FilteredOut (Set.ofList [ transferRow.Id; otherSide.Id ]) "beide ausgegraut"
            Expect.equal (idsOf reloaded) [ transferRow.Id; otherSide.Id ] "beide stehen da"

        testCase "Zielwechsel bei Sortierung nach Konto: die Gegenbuchung zieht um, die Leiste kommt" <| fun () ->
            let counterpart = { bare 4 with AccountId = accountB; IsTransfer = true; TransferAccountId = Some (LedgerAccountId accountA) }
            let accountC = Guid.NewGuid()
            let retargeted = { transferRow with TransferAccountId = Some (LedgerAccountId accountC); Payee = Some "Transfer : Urlaub" }
            let answer =
                EntryTransferSet (
                    transferRow.Id, LedgerAccountId accountC, false,
                    Ok { fromTransfer with ChangedEntries = Some [ retargeted; { counterpart with AccountId = accountC } ] })
            let before = listOf [ transferRow; counterpart ] (sortedBy SortByAccount) noFilters None
            expectStale "Zielwechsel" before (run answer before)

        testCase "Aufteilung ändert den Betrag der Gegenbuchung einer Übertragszeile: Leiste bei Sortierung nach Betrag, ausgegraut bei Betragsfilter" <| fun () ->
            let counterpart = { bare 4 with AccountId = accountB; Amount = eur 4m; IsTransfer = true; TransferAccountId = Some (LedgerAccountId accountA) }
            let split = { row with Splits = lines; CategoryId = None; CategoryName = None; CategoryGroupName = None }
            let changed = { plain with ChangedEntries = Some [ split; { counterpart with Amount = eur 10m } ] }
            for name, answer in
                [ "Aufteilen", SplitsSaved (row.Id, lines, Ok changed)
                  "Aufteilen Rückgängig", SplitsRestored (row.Id, lines, Ok changed)
                  "Betrag und Aufteilung", SplitsWithAmountSaved (row.Id, lines, row.Amount, Ok changed) ] do
                let before = listOf [ row; counterpart ] (sortedBy SortByAmount) noFilters None
                expectStale name before (run answer before)
                let upTo5 = listOf [ counterpart ] LedgerSort.defaultSort { noFilters with AmountMax = Some 5m } None
                let greyed, sent = run answer upTo5
                Expect.equal (answerRefresh [] 0 sent greyed).FilteredOut (Set.singleton counterpart.Id) $"{name}: ausgegraut"

        testCase "Eine Gegenbuchung, die mit dem Lösen wegfällt, geht mit dem Nachladen, auch wenn sie schon ausgegraut war" <| fun () ->
            let counterpart = { bare 4 with AccountId = accountB; Payee = Some "Transfer : Giro"; IsTransfer = true; TransferAccountId = Some (LedgerAccountId accountA) }
            let removed = { counterpart with Removal = Some RemovedTransferCleared }
            let answer = EntryCategorySet (transferRow.Id, Some home.CategoryId, Ok { fromTransfer with ChangedEntries = Some [ clearedRow; removed ] })
            for greyed in [ Set.empty; Set.singleton counterpart.Id ] do
                let before = { listOf [ transferRow; counterpart ] LedgerSort.defaultSort searchTransfer None with FilteredOut = greyed }
                let changed, sent = run answer before
                Expect.equal (idsOf (answerRefresh [] 0 sent changed)) [ transferRow.Id ] "nur die gelöste Buchung bleibt"

        testCase "Prüfvermerk und Rückfrage bleiben beim Eintragen, wie sie dastehen" <| fun () ->
            let answer =
                EntryCategorySet (transferRow.Id, Some home.CategoryId, Ok { fromTransfer with ChangedEntries = Some [ { clearedRow with NeedsReview = false; OpenQuestion = Some (toLena clearedRow.Id) } ] })
            let after = step answer (listOf [ transferRow ] LedgerSort.defaultSort noFilters None)
            let shown = (after.Entries |> RemoteData.withDefault []).Head
            Expect.equal (shown.NeedsReview, shown.OpenQuestion) (true, None) "ihre eigene Antwort zählt"

        testCase "Nach einem neuen Betrag fällt die Antwort eines laufenden Kategorien-Abrufs weg" <| fun () ->
            let fetching = { ledger () with CategoriesFetch = CategoriesFetching 3; CategoriesGeneration = 3 }
            let changed = step (AmountSet (row.Id, Ok (amountOutcome -60m))) fetching
            let late = step (CategoriesLoaded (3, Ok categories)) changed
            Expect.equal late.Categories changed.Categories "Available rechnet weiter mit dem neuen Betrag"
    ]

// ============================================
// Monatssummen beim Sprung auf ein anderes Konto
// ============================================

[<Tests>]
let presetMonthFlowTests =
    testList "Kassenbuch: Monatssummen beim Sprung aus einer anderen Seite" [

        // Regression: `PresetFilter` und die Vorbelegungen ließen die Summen von Konto A unter Konto B stehen.
        testCase "Sprung auf Konto B oder „Alle im Budget“ zeigt nie die Summen von Konto A" <| fun () ->
            let flowA : LedgerMonthFlow = { Inflow = eur 2000m; Outflow = eur -500m }
            let onA = { ledger () with SelectedFilter = Some (OneAccount accountA); MonthFlow = Success flowA; MonthFlowGeneration = 4 }
            for name, jump in
                [ "Konto B", PresetFilter (OneAccount accountB)
                  "Zu tun", PresetQuickFilter (PresetQuestionFor lenaUser.Id)
                  "Report", PresetFilters noFilters ] do
                let jumped = step jump onA
                Expect.equal jumped.MonthFlow Loading $"{name}: Ladeanzeige statt der alten Summen"
                let late = step (MonthFlowLoaded (4, Ok flowA)) jumped
                Expect.equal late.MonthFlow Loading $"{name}: auch eine späte Antwort zu A nicht"
            Expect.equal (step (PresetFilter (OneAccount accountA)) onA).MonthFlow (Success flowA) "dasselbe Konto behält sie"
    ]

// ============================================
// Root: Übersicht, Vordergrund, Abruf
// ============================================

let private rootOn (page: Page) : State.Model = { RootModelFixture.rootModel page with Ledger = ledger () }

/// Dasselbe, wartend auf diese Antwort (`waitingFor`).
let private rootWaiting (answer: Msg) (page: Page) : State.Model = { rootOn page with Ledger = waitingFor answer (ledger ()) }

let private sentBy (msg: State.Msg) (model: State.Model) : State.Msg list = State.update msg model |> snd |> dispatched

let private today = DateTime.Today
let private ledgerMsg = State.LedgerMsg

let private foreground (minutes: float) = State.VisibilityChanged (DateTime.Now.AddMinutes minutes, today)

// ============================================
// Root: die Zahl „zu prüfen“ (ledger-q8a02)
// ============================================

let private countsNeeded = State.OverviewMsg Components.Overview.Types.CountsNeeded
let private overviewReload = State.OverviewMsg Components.Overview.Types.ReloadRequested
let private timesSent (msg: State.Msg) (sent: State.Msg list) = sent |> List.filter ((=) msg) |> List.length

/// Das Kassenbuch auf einem einzelnen Konto; die Übersicht kennt 5 zu prüfende Buchungen und ist nicht offen.
let private onOneAccount () : State.Model =
    let root = rootOn Ledger
    { root with
        Ledger = { root.Ledger with SelectedFilter = Some (OneAccount accountA) }
        Overview = { root.Overview with Recent = Success []; NeedsReviewCount = 5 } }

/// Die Zahl in der Seitenleiste; der Kopf nimmt sie im einzelnen Konto auch (`headerReviewCount`).
let private shownCount (root: State.Model) = Components.Overview.Types.reviewCount root.Overview

[<Tests>]
let reviewCountTests =
    testList "Kassenbuch: Zahl zu prüfen in Seitenleiste und Kopf" [

        // Regression: nur das Betreten der Übersicht las die Zahl neu, nach dem Prüfen auf einem Konto stand weiter
        // „5 durchgehen“.
        for name, answer, _, stand, _ in changeAnswers do
            testCase $"Zahl zu prüfen nach der Antwort: {name}" <| fun () ->
                let expected = match stand with CountsAgain -> 1 | CountStays -> 0
                Expect.equal (sentBy (ledgerMsg answer) (onOneAccount ()) |> timesSent countsNeeded) expected "neu gelesen"

        testCase "Auf der offenen Übersicht liest jede Änderung am Prüfstand die Zahl genau einmal" <| fun () ->
            for name, answer, _, stand, _ in changeAnswers do
                if stand = CountsAgain then
                    let sent = sentBy (ledgerMsg answer) (rootOn Overview)
                    Expect.equal (timesSent countsNeeded sent + timesSent overviewReload sent) 1 name

        testCase "Eine gescheiterte Änderung lässt die Zahl stehen" <| fun () ->
            let id = row.Id
            for answer in
                [ ReviewMarkSet (id, Reviewed, Error (Client.CallRefused "weg"))
                  SwipeReviewedDone (id, None, Error (Client.CallRefused "weg"))
                  ReviewMarkRestored (id, markState, Error (Client.CallRefused "weg"))
                  ReviewConfirmed (id, Error (Client.CallRefused "weg"))
                  ReviewMarkBatchDone (Error (Client.CallRefused "weg"))
                  ReviewMarkBatchRestored ([], Error (Client.CallRefused "weg"))
                  CaptureSubmitted (Error (Client.CallRefused "weg"))
                  CapturedDiscarded (id, Error (Client.CallRefused "weg"))
                  EntryDeleteFinished (id, Error (Client.CallRefused "weg"))
                  EntryRestoreFinished (id, Error (Client.CallRefused "weg"))
                  ReviewConfirmedNew (id, Error (Client.CallRefused "weg"))
                  ReviewDiscarded (id, Error (Client.CallRefused "weg"))
                  DiscardedDuplicateRestored (id, Error (Client.CallRefused "weg"))
                  CounterpartTakeoverRevoked (id, Error (Client.CallRefused "weg"))
                  EntryTransferSet (id, LedgerAccountId accountB, false, Error (Client.CallRefused "weg"))
                  SplitsSaved (id, lines, Error (Client.CallRefused "weg")) ] do
                let after, cmd = State.update (ledgerMsg answer) (onOneAccount ())
                Expect.equal (dispatched cmd |> timesSent countsNeeded) 0 $"{answer}: nicht neu gelesen"
                Expect.equal (shownCount after) 5 $"{answer}: Zahl steht"

        testCase "Ein Prüfvermerk ohne Änderung liest die Zahl neu: ein anderes Gerät hat schon geprüft" <| fun () ->
            let unchanged = { markOutcome with Change = ReviewMarkUnchanged }
            for answer in
                [ ReviewMarkSet (row.Id, Reviewed, Ok unchanged)
                  SwipeReviewedDone (row.Id, None, Ok unchanged)
                  ReviewMarkRestored (row.Id, markState, Ok unchanged)
                  ReviewConfirmed (row.Id, Ok unchanged) ] do
                Expect.equal (sentBy (ledgerMsg answer) (onOneAccount ()) |> timesSent countsNeeded) 1 $"{answer}"

        testCase "Übertrag und Aufteilung ohne Änderung lesen die Zahl nicht neu" <| fun () ->
            let unchanged = { fromTransfer with Change = CategoryUnchanged }
            for answer in
                [ EntryCategorySet (row.Id, Some food.CategoryId, Ok unchanged)
                  EntryTransferSet (row.Id, LedgerAccountId accountB, false, Ok unchanged)
                  SplitsSaved (row.Id, lines, Ok unchanged) ] do
                Expect.equal (sentBy (ledgerMsg answer) (onOneAccount ()) |> timesSent countsNeeded) 0 $"{answer}"

        testCase "Zwei Prüfungen kurz hintereinander enden auf der neuesten Zahl, in jeder Reihenfolge der Antworten" <| fun () ->
            /// Prüft eine Buchung und startet, was die Wurzel dazu schickt; dazu die Nummer der Anfrage.
            let review (entryId: Guid) (root: State.Model) =
                let answered, cmd = State.update (ledgerMsg (ReviewMarkSet (entryId, Reviewed, Ok markOutcome))) root
                let started =
                    dispatched cmd |> List.filter ((=) countsNeeded) |> List.fold (fun m msg -> State.update msg m |> fst) answered
                started, started.Overview.RecentRequest
            let answer (request: int, count: int) (root: State.Model) =
                let page = { pageOf [] with NeedsReviewCount = count }
                State.update (State.OverviewMsg (Components.Overview.Types.RecentLoaded (request, Ok page))) root |> fst
            let afterFirst, first = review row.Id (onOneAccount ())
            let afterBoth, second = review other.Id afterFirst
            Expect.equal (shownCount afterBoth) 5 "bis zur Antwort steht die alte Zahl, ohne Lücke"
            Expect.equal (afterBoth |> answer (first, 4) |> answer (second, 3) |> shownCount) 3 "der Reihe nach"
            Expect.equal (afterBoth |> answer (second, 3) |> answer (first, 4) |> shownCount) 3 "die alte zuletzt"
    ]

/// Jeder Befehl aus `changeAnswers`, der Ablehnung und Abbruch trennt (ledger-y73w7), einmal abgebrochen.
let private brokenAnswers : (Msg * bool * bool) list =
    let id = row.Id
    let broken () = Error (Client.CallBroken "Netz")
    // Antwort, zählt „zu prüfen“ neu, liest Budget und Übersicht neu
    [ ReviewMarkSet (id, Reviewed, broken ()), true, false
      SwipeReviewedDone (id, None, broken ()), true, false
      ReviewMarkRestored (id, markState, broken ()), true, false
      EntryCategorySet (id, None, broken ()), true, true
      EntryCategoryRestored (id, Some food, broken ()), true, true
      EntryTransferSet (id, toB, false, broken ()), true, true
      SplitsSaved (id, lines, broken ()), true, true
      SplitsRestored (id, lines, broken ()), true, true
      SplitsWithAmountSaved (id, lines, eur -40m, broken ()), true, true
      AmountSet (id, broken ()), false, true
      AmountRestored (id, broken ()), false, true
      CapturedDiscarded (id, broken ()), true, true
      EntryDeleteFinished (id, broken ()), true, true
      EntryRestoreFinished (id, broken ()), true, true
      MemoSet (id, broken ()), false, false
      MemoRestored (id, broken ()), false, false
      PayeeSet (id, broken ()), false, false
      PayeeRestored (id, broken ()), false, false
      // ledger-v8ejy
      ReviewConfirmed (id, broken ()), true, false
      ReviewConfirmedNew (id, broken ()), true, true
      ReviewDiscarded (id, broken ()), true, true
      DiscardedDuplicateRestored (id, broken ()), true, true
      CounterpartTakeoverRevoked (id, broken ()), true, true
      CaptureSubmitted (broken ()), true, true
      ReviewMarkBatchDone (broken ()), true, false
      ReviewMarkBatchRestored ([], broken ()), true, false
      CategoryBatchDone (None, broken ()), false, true
      CategoryBatchRestored [ None, broken () ], false, true ]

let private quietMonth = State.BudgetMsg Components.Budget.Types.QuietReloadRequested

[<Tests>]
let lateAnswerTests =
    testList "Kassenbuch: späte Antwort nach einem Seitenwechsel" [

        // Bug (Bestandsreview 2026-12-24, ledger-k479r): Kategorie ändern und sofort zurück ins Budget, der Monat zeigte den
        // alten Betrag; auf der Übersicht blieb „Zu tun“ alt.
        for name, answer, _, review, month in changeAnswers do
            testCase $"Budget und Übersicht nach der späten Antwort: {name}" <| fun () ->
                let monthReads, overviewReads = match month with MonthReadAgain -> 1, 1 | OnlyOverview -> 0, 1 | MonthStays -> 0, 0
                let onBudget = sentBy (ledgerMsg answer) (rootWaiting answer Budget)
                Expect.equal (timesSent quietMonth onBudget) monthReads "der Monat liest still neu"
                Expect.equal (timesSent overviewReload onBudget) 0 "die Übersicht steht nicht da"
                Expect.equal (timesSent countsNeeded onBudget) (match review with CountsAgain -> 1 | CountStays -> 0) "die Zahl der Seitenleiste"
                let onOverview = sentBy (ledgerMsg answer) (rootWaiting answer Overview)
                Expect.equal (timesSent overviewReload onOverview) overviewReads "die Übersicht lädt neu"
                Expect.isLessThanOrEqual (timesSent overviewReload onOverview + timesSent countsNeeded onOverview) 1 "nur einmal"
                Expect.equal (timesSent quietMonth onOverview) 0 "das Budget steht nicht da"
                Expect.equal (sentBy (ledgerMsg answer) (rootWaiting answer Ledger) |> timesSent quietMonth) 0 "im Kassenbuch nicht"

        testCase "Gelingt „Rückgängig“ einer Sammelaktion nur zum Teil, laden Budget und Übersicht trotzdem nach" <| fun () ->
            let partly = CategoryBatchRestored [ Some home, Ok categoryBatch; None, Error (Client.CallRefused "weg") ]
            Expect.equal (sentBy (ledgerMsg partly) (rootOn Budget) |> timesSent quietMonth) 1 "der Monat"
            Expect.equal (sentBy (ledgerMsg partly) (rootOn Overview) |> timesSent overviewReload) 1 "die Übersicht"

        // Nach einem Abbruch kann die Änderung angekommen sein: dieselben Folgen wie nach einem Erfolg (ledger-y73w7).
        testCase "Nach einem Abbruch laden Budget, Übersicht und die Zahl zu prüfen wie nach einem Erfolg" <| fun () ->
            for answer, counts, month in brokenAnswers do
                let onBudget = sentBy (ledgerMsg answer) (rootOn Budget)
                Expect.equal (timesSent quietMonth onBudget) (if month then 1 else 0) $"Budget: {answer}"
                Expect.equal (timesSent countsNeeded onBudget) (if counts then 1 else 0) $"Zahl: {answer}"
                Expect.equal (sentBy (ledgerMsg answer) (rootOn Overview) |> timesSent overviewReload) (if month then 1 else 0) $"Übersicht: {answer}"

        testCase "Ohne Änderung und nach einer Ablehnung lädt nichts nach" <| fun () ->
            let id = row.Id
            let unchanged = { plain with Change = CategoryUnchanged }
            let sameAmount = { amountOutcome -40m with AmountChange = AmountUnchanged }
            let emptyBatch = { categoryBatch with Changed = []; UnchangedCount = 1 }
            for answer in
                [ EntryCategorySet (id, Some food.CategoryId, Ok unchanged)
                  EntryCategoryRestored (id, Some food, Ok unchanged)
                  EntryTransferSet (id, toB, false, Ok unchanged)
                  SplitsSaved (id, lines, Ok unchanged)
                  SplitsRestored (id, lines, Ok unchanged)
                  SplitsWithAmountSaved (id, lines, eur -40m, Ok unchanged)
                  AmountSet (id, Ok sameAmount)
                  AmountRestored (id, Ok sameAmount)
                  CategoryBatchDone (Some home.CategoryId, Ok emptyBatch)
                  CategoryBatchRestored [ Some home, Ok emptyBatch; None, Error (Client.CallRefused "weg") ]
                  EntryCategorySet (id, None, Error (Client.CallRefused "weg"))
                  EntryCategoryRestored (id, Some food, Error (Client.CallRefused "weg"))
                  EntryTransferSet (id, toB, false, Error (Client.CallRefused "weg"))
                  SplitsSaved (id, lines, Error (Client.CallRefused "weg"))
                  SplitsRestored (id, lines, Error (Client.CallRefused "weg"))
                  AmountSet (id, Error (Client.CallRefused "weg"))
                  AmountRestored (id, Error (Client.CallRefused "weg"))
                  CategoryBatchDone (None, Error (Client.CallRefused "weg"))
                  EntryDeleteFinished (id, Error (Client.CallRefused "weg"))
                  EntryRestoreFinished (id, Error (Client.CallRefused "weg")) ] do
                Expect.equal (sentBy (ledgerMsg answer) (rootOn Budget) |> timesSent quietMonth) 0 $"Budget: {answer}"
                Expect.equal (sentBy (ledgerMsg answer) (rootOn Overview) |> timesSent overviewReload) 0 $"Übersicht: {answer}"
    ]

/// Nach der Antwort `answer`: der Kassenbuch-Stand, nachdem der Server die Zähler mit `count` Buchungen ohne Kategorie nennt.
let private countedAfter (answer: Msg) (count: int) (model: Model) : Model * int =
    let changed, sent = run answer model
    let asked = sent |> List.filter ((=) RunRefreshTotals) |> List.length
    if asked = 0 then changed, 0
    else
        let started, totals = Components.Ledger.State.startTotalsRefresh changed
        let page = { pageOf [] with TotalCount = changed.TotalCount; TotalAmount = changed.TotalAmount; WithoutCategoryCount = count }
        step (totals (Ok page)) started, asked

[<Tests>]
let withoutCategoryCountTests =
    let bareRow = { row with CategoryId = None; CategoryName = None; CategoryGroupName = None }
    let fromNone = { plain with Previous = None }
    let batch previous = { categoryBatch with Changed = [ { EntryId = row.Id; Previous = previous } ] }
    let listed entry = { ledger () with Entries = Success [ entry; other ]; DetailFor = Some entry; WithoutCategoryCount = 5; BookingsScroll = Some 640.0 }
    let toHome = Some home.CategoryId
    testList "Kassenbuch: Zahl Ohne Kategorie nach einer Änderung" [

        // Bug (Bestandsreview 2026-12-24, ledger-k479r): Chip, Filter-Sheet und „Braucht dich“ zeigten weiter „Ohne
        // Kategorie 5“, bis die Liste neu lud.
        for name, before, answer in
            [ "bekommt eine", bareRow, EntryCategorySet (row.Id, toHome, Ok fromNone)
              "verliert ihre", row, EntryCategorySet (row.Id, None, Ok plain)
              "Rückgängig nimmt sie weg", row, EntryCategoryRestored (row.Id, None, Ok plain)
              "Rückgängig bringt sie zurück", bareRow, EntryCategoryRestored (row.Id, Some home, Ok fromNone)
              "Sammelaktion setzt", bareRow, CategoryBatchDone (toHome, Ok (batch None))
              "Sammelaktion, nur eine war ohne Kategorie", bareRow,
              CategoryBatchDone (toHome, Ok { categoryBatch with Changed = [ { EntryId = other.Id; Previous = Some food }; { EntryId = row.Id; Previous = None } ] })
              "Sammelaktion nimmt weg", row, CategoryBatchDone (None, Ok (batch (Some food)))
              "Sammelaktion Rückgängig", row, CategoryBatchRestored [ None, Ok (batch (Some food)) ]
              "Sammelaktion Rückgängig zurück", bareRow, CategoryBatchRestored [ Some home, Ok (batch None) ] ] do
            testCase $"Die Zahl kommt neu vom Server, die Liste bleibt stehen: {name}" <| fun () ->
                let model = listed before
                let after, asked = countedAfter answer 4 model
                Expect.equal asked 1 "eine Abfrage"
                Expect.equal after.WithoutCategoryCount 4 "die Zahl des Servers"
                Expect.equal (idsOf after) (idsOf model) "Zeilen und Reihenfolge"
                Expect.equal (after.BookingsScroll, after.OrderStale) (Some 640.0, false) "Scrollstand, keine Leiste Neu laden"

        testCase "Von einer Kategorie zur anderen geht keine Abfrage hinaus" <| fun () ->
            for answer in
                [ EntryCategorySet (row.Id, toHome, Ok plain)
                  EntryCategoryRestored (row.Id, Some home, Ok plain)
                  CategoryBatchDone (toHome, Ok (batch (Some food)))
                  CategoryBatchRestored [ Some home, Ok (batch (Some food)) ]
                  EntryCategorySet (row.Id, toHome, Ok { fromNone with Change = CategoryUnchanged }) ] do
                Expect.equal (countedAfter answer 4 (listed row) |> snd) 0 $"{answer}"

        testCase "Nach Kategorie sortiert bleibt es bei einer Abfrage" <| fun () ->
            let sorted = { listed bareRow with Sort = { Field = SortByCategory; Direction = SortAsc } }
            Expect.equal (countedAfter (EntryCategorySet (row.Id, toHome, Ok fromNone)) 4 sorted |> snd) 1 "eine Abfrage"

        testCase "Steht die Buchung nicht mehr in der Liste, liest die Antwort die Zahl trotzdem neu" <| fun () ->
            let gone = { listed bareRow with Entries = Success [ other ]; DetailFor = None }
            let after, asked = countedAfter (EntryCategorySet (row.Id, toHome, Ok fromNone)) 4 gone
            Expect.equal (asked, after.WithoutCategoryCount) (1, 4) "eine Abfrage, die Zahl des Servers"

        testCase "Nach einer Kategorie-Änderung im Durchgehen stimmt die Zahl, zurück im Kassenbuch steht sie da" <| fun () ->
            let walking = { reviewing [ bareRow; other ] with WithoutCategoryCount = 5 }
            let after, _ = countedAfter (EntryCategorySet (row.Id, toHome, Ok fromNone)) 4 walking
            Expect.equal (step ReviewLeft after).WithoutCategoryCount 4 "die Zahl des Servers"

        // Bug (Review zu ledger-k479r): Kategorie setzen startet die Summenabfrage, „Geprüft“ gleich danach zieht selbst eins ab.
        // Eine Antwort von vor „Geprüft“ setzte die Zahl wieder hoch, eine von danach zog die Buchung doppelt ab.
        for name, start, finish in
            [ "im Detail", StartSetReviewMark (row.Id, Reviewed), ReviewMarkSet (row.Id, Reviewed, Ok markOutcome)
              "per Wisch", StartSwipeReviewed row.Id, SwipeReviewedDone (row.Id, None, Ok markOutcome)
              "im Durchgehen", ReviewConfirm, ReviewConfirmed (row.Id, Ok markOutcome) ] do
            testCase $"„Zu prüfen“ stimmt, wenn „Geprüft“ {name} die Summenabfrage nach der Kategorie überholt" <| fun () ->
                let open' = [ { row with NeedsReview = true }; { other with NeedsReview = true } ]
                let model =
                    { (if start = ReviewConfirm then reviewing open' else ledger ()) with Entries = Success open'; NeedsReviewCount = 2 }
                let page count = { pageOf [] with TotalCount = model.TotalCount; TotalAmount = model.TotalAmount; NeedsReviewCount = count }
                let started, totals = Components.Ledger.State.startTotalsRefresh model
                let marking = step start started
                let marked, asked = run finish marking
                Expect.equal marked.NeedsReviewCount 1 "die Antwort auf „Geprüft“ zieht ab"
                Expect.equal (asked |> List.filter ((=) RunRefreshTotals) |> List.length) 1 "die Abfrage startet neu"
                Expect.equal (step (totals (Ok (page 2))) marked).NeedsReviewCount 1 "eine Antwort von vor „Geprüft“ gilt nicht"
                let early = step (totals (Ok (page 1))) marking
                Expect.equal (step finish early).NeedsReviewCount 1 "eine Antwort während „Geprüft“ zählt nicht doppelt"
    ]

let private november = "2026-11-01"
let private december = "2026-12-01"

let private budgetCategory : BudgetCategory =
    { Id = foodId
      Name = "Lebensmittel"
      Assigned = eur 300m
      Activity = eur -120m
      Available = eur 180m
      Underfunded = None
      Target = None
      Pause = None
      Deactivated = None }

let private monthWith (key: string) (toBeBudgeted: decimal) : BudgetMonth =
    { Month = key; ToBeBudgeted = eur toBeBudgeted; MonthOverspent = None; PreviousMonthOverspent = None; MonthOverspentParts = None; PreviousMonthOverspentParts = None; OpenExpectedIncome = None; CopiedAt = None
      Groups = [ { Name = "Alltag"; Categories = [ budgetCategory ] } ] }

let private frameAt (month: string) : BudgetFrame =
    { CurrentMonth = month; Months = [ november; december ]; CategoryOrder = []; MonthStartHidden = [] }

let private budgetRun (msgs: Components.Budget.Types.Msg list) (model: Components.Budget.Types.Model) =
    msgs |> List.fold (fun m msg -> let m', _, _ = Components.Budget.State.update msg m in m') model

/// Die Budget-Seite mit gelesenem November.
let private budgetPage () : Components.Budget.Types.Model =
    let framed = budgetRun [ Components.Budget.Types.FrameLoaded (Ok (frameAt november)) ] (Components.Budget.State.init ())
    budgetRun [ Components.Budget.Types.Loaded (framed.MonthGeneration, Ok (monthWith november 40m)) ] framed

/// Die Übersicht, am Tag `day` betreten, mit gelesenem Monat.
let private overviewOn (day: DateTime) : Components.Overview.Types.Model =
    let entered = Components.Overview.State.update (Components.Overview.Types.Entered day) Components.Overview.Types.init |> fst
    Components.Overview.State.update (Components.Overview.Types.MonthLoaded (entered.MonthRequest, Ok (monthWith november 40m))) entered |> fst

[<Tests>]
let overviewUndoTests =
    // Regression: „Rückgängig“ verwarf die Buchung, die Übersicht zeigte sie weiter.
    testCase "Rückgängig nach + Buchung auf der Übersicht lädt sie neu" <| fun () ->
        let reload = State.OverviewMsg Components.Overview.Types.ReloadRequested
        let discarded = ledgerMsg (CapturedDiscarded (row.Id, Ok ()))
        Expect.contains (sentBy discarded (rootOn Overview)) reload "auf der Übersicht"
        Expect.isFalse (List.contains reload (sentBy discarded (rootOn Ledger))) "im Kassenbuch nicht"
        Expect.isFalse (List.contains reload (sentBy (ledgerMsg (CapturedDiscarded (row.Id, Error (Client.CallRefused "Netz")))) (rootOn Overview))) "nach einem Fehler nicht"

[<Tests>]
let foregroundTests =
    testList "Vordergrund: stilles Nachladen" [

        testCase "Ein Stand gilt ab zwei Minuten und nach einem Fehler als alt, nicht während des ersten Ladens" <| fun () ->
            let now = DateTime (2026, 12, 22, 12, 0, 0)
            let due data at = foregroundReloadDue data at now
            Expect.isFalse (due (Success 1) (Some (now.AddMinutes -2.0))) "genau zwei Minuten"
            Expect.isTrue (due (Success 1) (Some (now.AddSeconds -121.0))) "darüber"
            Expect.isTrue (due (Failure "Netz") (Some now)) "nach einem Fehler"
            Expect.isFalse (due Loading None) "lädt noch"
            Expect.isFalse (due NotAsked None) "nie angefragt"

        // Regression: seit ynab-sync-km6rx luden im Vordergrund nur noch die Kategorien.
        testCase "Kassenbuch: mit altem Stand laden Liste, Stände und Kategorien still, mit frischem nichts" <| fun () ->
            for page in [ Ledger; LedgerEntry row.Id ] do
                Expect.equal
                    (sentBy (foreground 3.0) (rootOn page))
                    [ ledgerMsg RefreshEntries; ledgerMsg LoadBalances; ledgerMsg LoadCategories ]
                    $"{page}: alt"
                Expect.isEmpty (sentBy (foreground 1.0) (rootOn page)) $"{page}: frisch"
            Expect.equal (sentBy (foreground 3.0) (rootOn LedgerRules)) [ ledgerMsg RefreshEntries; ledgerMsg LoadBalances ] "Regeln: die Liste dahinter"

        testCase "Kassenbuch: das Nachladen zählt als frischer Stand" <| fun () ->
            let old = { rootOn Ledger with Ledger = { ledger () with EntriesLoadedAt = Some (DateTime.Now.AddHours -1.0) } }
            let started = State.update (ledgerMsg RefreshEntries) old |> fst
            let answer = Components.Ledger.State.entriesRefreshAnswer started.Ledger (Ok (pageOf [ row; other ]))
            let refreshed = State.update (ledgerMsg answer) started |> fst
            Expect.isEmpty (sentBy (foreground 1.0) refreshed) "frisch"

        testCase "Übersicht: mit altem Stand lädt sie mit dem heutigen Tag, mit frischem nicht" <| fun () ->
            let root = { rootOn Overview with Overview = overviewOn today }
            let reload = State.OverviewMsg (Components.Overview.Types.ForegroundReload today)
            // Der Bankvergleich trägt die Hinweise unter den Konten (ledger-t0na2).
            Expect.equal (sentBy (foreground 3.0) root) [ reload; ledgerMsg LoadBankComparison ] "alt"
            Expect.isEmpty (sentBy (foreground 1.0) root) "frisch"

        testCase "Übersicht: über Mitternacht zeigt sie den neuen Tag, auch mit frischem Stand" <| fun () ->
            let root = { rootOn Overview with Overview = overviewOn (today.AddDays -1.0) }
            match sentBy (foreground 1.0) root with
            | [ State.OverviewMsg msg; State.LedgerMsg LoadBankComparison ] ->
                let reloading, _ = Components.Overview.State.update msg root.Overview
                Expect.equal reloading.Today today "der neue Tag"
                Expect.equal reloading.Month root.Overview.Month "der Monat steht bis zur Antwort"
                Expect.equal reloading.MonthRequest (root.Overview.MonthRequest + 1) "er wird neu gelesen"
            | sent -> failtest $"{sent}"

        testCase "Budget: das stille Nachladen zählt als frischer Stand" <| fun () ->
            let old = { budgetPage () with MonthLoadedAt = Some (DateTime.Now.AddHours -1.0) }
            let reading = budgetRun [ Components.Budget.Types.QuietReloadRequested ] old
            let read = budgetRun [ Components.Budget.Types.Reloaded (reading.MonthGeneration, Ok (monthWith november 25m)) ] reading
            Expect.isNonEmpty (sentBy (foreground 1.0) { rootOn Budget with Budget = old }) "vorher alt"
            Expect.isEmpty (sentBy (foreground 1.0) { rootOn Budget with Budget = read }) "frisch"

        testCase "Budget: mit altem Stand liest der Monat still neu, mit frischem nicht" <| fun () ->
            let root = { rootOn Budget with Budget = budgetPage () }
            let reload = State.BudgetMsg Components.Budget.Types.QuietReloadRequested
            Expect.equal (sentBy (foreground 3.0) root) [ reload ] "alt"
            Expect.isEmpty (sentBy (foreground 1.0) root) "frisch"
            Expect.isEmpty (sentBy (foreground 3.0) { root with CurrentPage = BudgetHistory }) "die Historie lädt der Rückweg neu"
    ]

[<Tests>]
let quietReloadTests =
    testList "Stilles Nachladen lässt die Bedienung stehen" [

        testCase "Kassenbuch: Auswahl, Scrollstand, offenes Detail und angefangene Neue Buchung bleiben" <| fun () ->
            let check (name: string) (model: Model) =
                let started = step RefreshEntries model |> step LoadBalances
                Expect.equal started.Entries model.Entries $"{name}: die Liste bleibt stehen, kein Skeleton"
                let fresh = entryOf 3 -5m
                let after = step (Components.Ledger.State.entriesRefreshAnswer started (Ok (pageOf [ fresh; row; other ]))) started
                Expect.equal (after.Entries |> RemoteData.withDefault [] |> List.length) 3 $"{name}: die neue Buchung steht da"
                Expect.equal after.Selection model.Selection $"{name}: Auswahl"
                Expect.equal after.SelectionMode model.SelectionMode $"{name}: Auswahl-Modus"
                Expect.equal after.BookingsScroll (Some 640.0) $"{name}: Scrollstand"
                Expect.equal (after.DetailFor |> Option.map (fun d -> d.Id)) (model.DetailFor |> Option.map (fun d -> d.Id)) $"{name}: Detail"
                Expect.equal after.MemoEdit model.MemoEdit $"{name}: Memo in Arbeit"
                Expect.equal after.Capture model.Capture $"{name}: Neue Buchung"
            let scrolled = { ledger () with BookingsScroll = Some 640.0 }
            check "Detail" (step (StartMemoEdit row.Id) scrolled |> step (MemoEditChanged "Bro"))
            check "Auswahl" { scrolled with DetailFor = None; SelectionMode = true; Selection = Picked (Set.singleton other.Id) }
            check "Neue Buchung" ({ scrolled with DetailFor = None } |> step OpenCapture |> step (SetCaptureAmount "12,50"))

        testCase "Übersicht: offenes Sheet Angepinnt und angefangene Neue Buchung bleiben, die Karten stehen bis zur Antwort" <| fun () ->
            let capture = { ledger () with DetailFor = None } |> step OpenCaptureUnfiltered |> step (SetCaptureAmount "12,50")
            let sheet : Components.Overview.Types.PinSheet = { Query = "leb"; Marked = 0 }
            let root = { rootOn Overview with Ledger = capture; Overview = { overviewOn today with PinSheet = Some sheet } }
            let after = State.update (State.OverviewMsg (Components.Overview.Types.ForegroundReload today)) root |> fst
            Expect.equal after.Overview.PinSheet (Some sheet) "Sheet"
            Expect.equal after.Overview.Month root.Overview.Month "Monat ohne Ladeanzeige"
            Expect.equal after.Ledger.Capture capture.Capture "Neue Buchung"

        testCase "Budget: Kategorie, Tab und angefangene Zuweisung bleiben, der Monat kommt neu" <| fun () ->
            let typed =
                budgetPage ()
                |> budgetRun [ Components.Budget.Types.SelectCategory foodId; Components.Budget.Types.AssignTextChanged "355" ]
            let reading = budgetRun [ Components.Budget.Types.QuietReloadRequested ] typed
            Expect.equal reading.Month typed.Month "keine Ladeanzeige"
            let read = budgetRun [ Components.Budget.Types.Reloaded (reading.MonthGeneration, Ok (monthWith november 25m)) ] reading
            Expect.equal read.Month (Success (monthWith november 25m)) "neu gelesen"
            Expect.equal read.TabMoney typed.TabMoney "die Eingabe bleibt"
            Expect.isSome typed.TabMoney "es gab eine"
            Expect.equal (read.Selected |> Option.map (fun s -> s.CategoryId), read.Tab) (Some foodId, typed.Tab) "Kategorie und Tab"

        testCase "Budget: eine laufende Zuweisung bleibt in der Schlange und in den Beträgen, auch wenn das Lesen sie nicht kennt" <| fun () ->
            let sending =
                budgetPage ()
                |> budgetRun
                    [ Components.Budget.Types.SelectCategory foodId
                      Components.Budget.Types.AssignTextChanged "355"
                      Components.Budget.Types.AssignFieldLeft ]
            Expect.equal (List.length sending.AssignQueue) 1 "läuft"
            let reading = budgetRun [ Components.Budget.Types.QuietReloadRequested ] sending
            let read = budgetRun [ Components.Budget.Types.Reloaded (reading.MonthGeneration, Ok (monthWith november 40m)) ] reading
            Expect.equal read.AssignQueue sending.AssignQueue "Schlange"
            Expect.equal read.Month sending.Month "355 zugewiesen, nicht 300"

        testCase "Budget: lädt der Monat gerade, startet das Nachladen kein zweites Lesen" <| fun () ->
            let loading = { budgetPage () with Month = Loading }
            let after, cmd, _ = Components.Budget.State.update Components.Budget.Types.QuietReloadRequested loading
            Expect.equal after loading "unverändert"
            Expect.isEmpty cmd "kein Aufruf"
    ]

[<Tests>]
let fetchFinishedTests =
    testList "Abruf endet auf einer anderen Seite" [

        // Regression: endete der Abruf auf „Regeln“, fehlten die neuen Buchungen zurück auf „Buchungen“.
        testCase "Auf Regeln lädt die Liste nach, zurück auf Buchungen stehen die neuen Buchungen da" <| fun () ->
            let root = rootOn LedgerRules
            let sent = dispatched (State.fetchExternalCmd root (Components.Fetch.Types.FetchFinished None))
            Expect.contains sent (ledgerMsg LoadBalances) "Kontostände"
            Expect.contains sent (ledgerMsg RefreshEntries) "Liste"
            let started = State.update (ledgerMsg RefreshEntries) root |> fst
            let answer = Components.Ledger.State.entriesRefreshAnswer started.Ledger (Ok (pageOf [ entryOf 3 -5m; row; other ]))
            let back = State.update (ledgerMsg answer) started |> fst |> State.update (State.UrlChanged [ "ledger" ]) |> fst
            Expect.equal (back.Ledger.Entries |> RemoteData.withDefault [] |> List.length) 3 "mit der neuen Buchung"

        // Regression: der Monat auf der Budget-Seite blieb nach dem Abruf stehen.
        testCase "Auf der Budget-Seite liest der Monat still neu" <| fun () ->
            let root = { rootOn Budget with Budget = budgetPage () }
            let sent = dispatched (State.fetchExternalCmd root (Components.Fetch.Types.FetchFinished None))
            Expect.contains sent (State.BudgetMsg Components.Budget.Types.QuietReloadRequested) "Monat"
            let reading, cmd, _ = Components.Budget.State.update Components.Budget.Types.QuietReloadRequested root.Budget
            Expect.equal reading.MonthGeneration (root.Budget.MonthGeneration + 1) "eine neue Abfrage"
            Expect.equal reading.Month root.Budget.Month "ohne Ladeanzeige"
            Expect.equal (List.length cmd) 2 "Monat und Rahmen"
    ]
