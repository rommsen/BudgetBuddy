module LedgerEntryChangeWaysTests

// ledger-mmh7k: Jede Einzeländerung an einer Buchung läuft über einen Weg (`applyEntryChange`): Zeile und Detail,
// Summenzeile, Trefferzahl, ausgegraute Zeilen, Auswahl und Sortierschlüssel. Die Aufzählung geht jeden Weg mal
// "Buchung geladen oder nur im Detail" mal "Filter passt danach oder nicht" durch das echte `update`. Das Orakel
// rechnet Treffer, Summe, `FilteredOut`, `LocallyRemoved` und `Picked` selbst aus den erwarteten Zeilen und einer
// eigenen Filterregel je Fall, nicht aus `rowMatchesFilters` oder dem Modell nach der Antwort.

open System
open Expecto
open Shared.Domain
open Types
open Components.Ledger.Types

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }
let private account = Guid.Parse "0195e8a0-0000-7000-8000-0000000001aa"
let private otherAccount = Guid.Parse "0195e8a0-0000-7000-8000-0000000001bb"
let private transferYnabAccount = Guid.Parse "0195e8a0-0000-7000-8000-0000000001cc"
let private foodId = Guid.Parse "0195d8a0-0000-7000-8000-0000000001f1"
let private homeId = Guid.Parse "0195d8a0-0000-7000-8000-0000000001f2"
let private food : CategoryChoice = { CategoryId = YnabCategoryId foodId; CategoryName = "Lebensmittel" }
let private home : CategoryChoice = { CategoryId = YnabCategoryId homeId; CategoryName = "Haushalt" }

let private categories : YnabCategory list =
    [ { Id = YnabCategoryId foodId; Name = "Lebensmittel"; GroupName = "Alltag"; Available = Some (eur 120m); Hidden = false }
      { Id = YnabCategoryId homeId; Name = "Haushalt"; GroupName = "Alltag"; Available = Some (eur 50m); Hidden = false } ]

/// Eine Buchung mit Kategorie, Payee "Rewe", Memo "Brot", Flag "Lena", noch zu prüfen.
let private entryOf (n: int) (amount: decimal) : LedgerEntryView =
    { Id = Guid.Parse $"0195f8a0-0000-7000-8000-{n:D12}"
      AccountId = account
      Date = DateTime(2026, 11, n)
      Amount = eur amount
      Payee = Some "Rewe"
      Memo = Some "Brot"
      CategoryName = Some "Lebensmittel"
      CategoryId = Some foodId
      CategoryGroupName = Some "Alltag"
      Reconciled = false
      SplitCategoryGroupNames = Map.empty
      Splits = []
      Origin = MirroredFromYnab
      DeletedInYnab = false
      NeedsReview = true
      Flag = AskLena
      IsTransfer = false
      TransferAccountId = None
      ReviewMarkWriteBackFailure = None
      CategorizationWriteBackFailure = None
      FlagWriteBackFailure = None
      MemoWriteBackFailure = None
      AmountWriteBackFailure = None
      AmountLockReason = None
      LinkedToYnab = true
      PushToYnabFailure = None
      SplitLocks = None
      ExternalLinks = []
      PayeeWriteBackFailure = None
      PossibleDuplicate = None
      CategoryFromOrderId = false }

let private rowA = entryOf 1 -42.80m
let private rowB = entryOf 2 -10.00m
/// Nur im Detail, auf keiner geladenen Seite (Sprung über `#/ledger/entry/<id>`).
let private rowD = entryOf 9 -25.00m

/// Ein Schritt durch das echte `update`; die Folgenachrichten werden gesammelt, nicht ausgeführt.
let private run (msg: Msg) (model: Model) : Model * Msg list =
    let model', cmd, _ = Components.Ledger.State.update msg model
    let sent = ResizeArray<Msg>()
    for sub in cmd do
        try sub sent.Add with _ -> ()
    model', List.ofSeq sent

let private step (msg: Msg) (model: Model) : Model = fst (run msg model)

/// Seite 1 mit A und B geladen, der Treffer hat zehn Buchungen. Detail als Sheet: die Auswahl steuert es nicht.
let private ledger (detail: LedgerEntryView) : Model =
    let model, _ = Components.Ledger.State.init ()
    { model with
        SelectedFilter = Some AllAccounts
        Entries = Success [ rowA; rowB ]
        NextPage = 1
        TotalCount = 10
        TotalAmount = eur -500m
        HasMoreEntries = true
        NeedsReviewCount = 5
        AskLenaCount = 5
        Categories = Success categories
        CategoriesLoadedAt = Some DateTime.Now
        LenaFlagColor = Success (Some "purple")
        DetailFor = Some detail
        DetailForm = DetailSheet }

let private entriesOf (model: Model) : LedgerEntryView list = model.Entries |> RemoteData.withDefault []

// --- Antworten der Server-Befehle -------------------------------------------------------------------------

let private changedCategory : CategoryChangeOutcome =
    { Previous = Some food; Change = CategoryChanged; WriteBack = CategorySent; PreviousTransferAccountId = None }

let private flagOutcome : FlagOutcome =
    { Previous = { Color = Some "purple"; Name = Some lenaFlagName }; Change = FlagChanged; WriteBack = FlagSent }

let private memoOutcome : MemoOutcome =
    { PreviousMemo = Some "Brot"; CurrentMemo = Some "Milch"; MemoChange = MemoChanged; MemoWriteBack = MemoSent }

let private payeeOutcome : PayeeOutcome =
    { PreviousPayee = Some "Rewe"; CurrentPayee = Some "Aldi"; PayeeChange = PayeeChanged; PayeeWriteBack = PayeeSent }

let private amountOutcome (before: decimal) (after: decimal) : AmountOutcome =
    { PreviousAmount = eur before
      CurrentAmount = eur after
      AmountChange = AmountChanged
      AmountWriteBack = AmountSent
      CounterpartEntryId = None }

let private reviewOutcome : ReviewMarkOutcome =
    { Previous = { IsApproved = false; ClearedState = ReviewUncleared }; Change = ReviewMarkChanged; WriteBack = ReviewMarkSent }

let private splitLines : TransactionSplit list =
    [ { Target = ToCategory (YnabCategoryId foodId, "Lebensmittel"); Amount = eur -30.00m; Memo = None }
      { Target = ToCategory (YnabCategoryId homeId, "Haushalt"); Amount = eur -12.80m; Memo = None } ]

let private withHome (e: LedgerEntryView) : LedgerEntryView =
    { e with CategoryId = Some homeId; CategoryName = Some "Haushalt"; CategoryGroupName = Some "Alltag" }

let private asTransfer (e: LedgerEntryView) : LedgerEntryView =
    { e with
        IsTransfer = true
        TransferAccountId = Some transferYnabAccount
        CategoryId = None
        CategoryName = None
        CategoryGroupName = None }

let private asSplit (e: LedgerEntryView) : LedgerEntryView =
    { e with
        Splits = splitLines
        SplitCategoryGroupNames = Map.ofList [ foodId, "Alltag"; homeId, "Alltag" ]
        CategoryId = None
        CategoryName = None
        CategoryGroupName = None }

// --- Filter mit eigener Regel fürs Orakel ------------------------------------------------------------------

/// Ein Filter und die Regel, nach der eine Buchung zu ihm passt, unabhängig vom Code geschrieben. Der Chip "Zu prüfen"
/// ist kein Filter: eine geprüfte Zeile verlässt die Liste (`Leaves`).
type private Scenario = { Name: string; Filters: Filters; OnlyNeedsReview: bool; Fits: LedgerEntryView -> bool }

let private contains (needle: string) (value: string option) = value |> Option.exists (fun v -> v.ToLowerInvariant().Contains needle)

let private noFilter = { Name = "ohne Filter"; Filters = noFilters; OnlyNeedsReview = false; Fits = fun _ -> true }

let private categoryFood =
    { Name = "Kategorie Lebensmittel"
      Filters = { noFilters with CategoryIds = Set.singleton foodId }
      OnlyNeedsReview = false
      Fits = fun e -> e.CategoryId = Some foodId }

let private amountUpTo50 =
    { Name = "Betrag bis 50"
      Filters = { noFilters with AmountMax = Some 50m }
      OnlyNeedsReview = false
      Fits = fun e -> abs e.Amount.Amount <= 50m }

let private searchFor (text: string) =
    { Name = $"Suche {text}"
      Filters = { noFilters with Search = Some text }
      OnlyNeedsReview = false
      Fits = fun e -> contains text e.Payee || contains text e.Memo || contains text e.CategoryName }

let private onlyLena =
    { Name = "Chip Rückfrage Lena"
      Filters = { noFilters with OnlyAskLena = true }
      OnlyNeedsReview = false
      Fits = fun e -> e.Flag = AskLena }

let private reviewChip = { noFilter with Name = "Chip Zu prüfen"; OnlyNeedsReview = true }

// --- Die Wege ----------------------------------------------------------------------------------------------

/// Ein Einzelweg: die Antwort des Servers für die Buchung und der erwartete Stand danach. `Miss`: ein Filter, zu dem
/// die Buchung vorher passt und danach nicht (`None`: der Weg ändert nichts, was ein Filter prüft).
type private Way = { Name: string; Answer: LedgerEntryView -> Msg; After: LedgerEntryView -> LedgerEntryView; Miss: Scenario option }

let private ways : Way list =
    let notLena (e: LedgerEntryView) = { e with Flag = NoFlag }
    [ { Name = "Kategorie"
        Answer = fun e -> EntryCategorySet (e.Id, Some home.CategoryId, Ok changedCategory)
        After = withHome
        Miss = Some categoryFood }
      { Name = "Kategorie Rückgängig"
        Answer = fun e -> EntryCategoryRestored (e.Id, Some home, Ok changedCategory)
        After = withHome
        Miss = Some categoryFood }
      { Name = "Übertrag"
        Answer = fun e -> EntryTransferSet (e.Id, YnabAccountId transferYnabAccount, false, Ok changedCategory)
        After = asTransfer
        Miss = Some categoryFood }
      { Name = "Übertrag Rückgängig"
        Answer = fun e -> EntryTransferSet (e.Id, YnabAccountId transferYnabAccount, true, Ok changedCategory)
        After = asTransfer
        Miss = Some categoryFood }
      { Name = "Split"
        Answer = fun e -> SplitsSaved (e.Id, splitLines, Ok changedCategory)
        After = asSplit
        Miss = Some categoryFood }
      { Name = "Split Rückgängig"
        Answer = fun e -> SplitsRestored (e.Id, splitLines, Ok changedCategory)
        After = asSplit
        Miss = Some categoryFood }
      { Name = "Split mit Betrag"
        Answer = fun e -> SplitsWithAmountSaved (e.Id, splitLines, eur -60m, Ok changedCategory)
        After = fun e -> { asSplit e with Amount = eur -60m }
        Miss = Some amountUpTo50 }
      { Name = "Flag"
        Answer = fun e -> LenaFlagSet (e.Id, WithdrawLena, Ok flagOutcome)
        After = notLena
        Miss = Some onlyLena }
      { Name = "Flag Rückgängig"
        Answer = fun e -> FlagRestored (e.Id, { Color = None; Name = None }, Ok flagOutcome)
        After = notLena
        Miss = Some onlyLena }
      { Name = "Memo"
        Answer = fun e -> MemoSet (e.Id, Ok memoOutcome)
        After = fun e -> { e with Memo = Some "Milch" }
        Miss = Some (searchFor "brot") }
      { Name = "Memo Rückgängig"
        Answer = fun e -> MemoRestored (e.Id, Ok memoOutcome)
        After = fun e -> { e with Memo = Some "Milch" }
        Miss = Some (searchFor "brot") }
      { Name = "Betrag"
        Answer = fun e -> AmountSet (e.Id, Ok (amountOutcome e.Amount.Amount -80m))
        After = fun e -> { e with Amount = eur -80m }
        Miss = Some amountUpTo50 }
      { Name = "Betrag Rückgängig"
        Answer = fun e -> AmountRestored (e.Id, Ok (amountOutcome e.Amount.Amount -80m))
        After = fun e -> { e with Amount = eur -80m }
        Miss = Some amountUpTo50 }
      { Name = "Payee"
        Answer = fun e -> PayeeSet (e.Id, Ok payeeOutcome)
        After = fun e -> { e with Payee = Some "Aldi" }
        Miss = Some (searchFor "rewe") }
      { Name = "Payee Rückgängig"
        Answer = fun e -> PayeeRestored (e.Id, Ok payeeOutcome)
        After = fun e -> { e with Payee = Some "Aldi" }
        Miss = Some (searchFor "rewe") }
      { Name = "Prüfvermerk"
        Answer = fun e -> ReviewMarkSet (e.Id, Reviewed, Ok reviewOutcome)
        After = fun e -> { e with NeedsReview = false }
        Miss = Some reviewChip }
      { Name = "Prüfvermerk Rückgängig"
        Answer = fun e -> ReviewMarkRestored (e.Id, { IsApproved = true; ClearedState = ReviewCleared }, Ok reviewOutcome)
        After = fun e -> { e with NeedsReview = false }
        Miss = Some reviewChip }
      { Name = "Prüfvermerk erneut senden"
        Answer = fun e -> ReviewMarkRetried (e.Id, Ok ReviewMarkSent)
        After = id
        Miss = None }
      { Name = "Neuholung"
        Answer = fun e -> EntryRefreshed (e.Id, Some e, Ok (Some { e with Amount = eur -80m; Memo = Some "Milch" }))
        After = fun e -> { e with Amount = eur -80m; Memo = Some "Milch" }
        Miss = Some amountUpTo50 } ]

/// Was das Orakel nach der Antwort erwartet, aus den Zeilen gerechnet.
type private Expected =
    { Rows: LedgerEntryView list
      Detail: LedgerEntryView
      TotalCount: int
      TotalAmount: decimal
      FilteredOut: Set<Guid>
      LocallyRemoved: int
      Picked: Set<Guid>
      NeedsReviewCount: int }

let private oracle (scenario: Scenario) (baseModel: Model) (target: LedgerEntryView) (after: LedgerEntryView) : Expected =
    let loadedBefore = entriesOf baseModel
    let loaded = loadedBefore |> List.exists (fun e -> e.Id = target.Id)
    let leaves = loaded && scenario.OnlyNeedsReview && not after.NeedsReview
    let rows =
        loadedBefore
        |> List.choose (fun e ->
            if e.Id <> target.Id then Some e
            elif leaves then None
            else Some after)
    let visible = rows |> List.filter scenario.Fits
    let sum (list: LedgerEntryView list) = list |> List.sumBy (fun e -> e.Amount.Amount)
    let reviewDelta =
        match target.NeedsReview, after.NeedsReview with
        | true, false -> -1
        | false, true -> 1
        | _ -> 0
    { Rows = rows
      Detail = after
      TotalCount = baseModel.TotalCount - List.length loadedBefore + List.length visible
      TotalAmount = baseModel.TotalAmount.Amount - sum loadedBefore + sum visible
      FilteredOut = rows |> List.filter (scenario.Fits >> not) |> List.map (fun e -> e.Id) |> Set.ofList
      LocallyRemoved = List.length loadedBefore - List.length visible
      Picked = visible |> List.map (fun e -> e.Id) |> Set.ofList
      NeedsReviewCount = baseModel.NeedsReviewCount + reviewDelta }

let private checkWay (way: Way) (scenario: Scenario) (target: LedgerEntryView) =
    let baseModel =
        { ledger target with
            Filters = scenario.Filters
            OnlyNeedsReview = scenario.OnlyNeedsReview
            Selection = Picked (Set.ofList [ rowA.Id; rowB.Id ]) }
    let after = way.After target
    let model = step (way.Answer target) baseModel
    let expected = oracle scenario baseModel target after
    let place = if target.Id = rowD.Id then "nur im Detail" else "geladen"
    let where = $"{way.Name}, {scenario.Name}, {place}"
    // Ohne die Felder, die der Weg nebenher pflegt und die das Orakel nicht rechnet.
    let comparable (e: LedgerEntryView) = { e with CategorizationWriteBackFailure = None }
    Expect.equal (model.DetailFor |> Option.map comparable) (Some (comparable expected.Detail)) $"Detail: {where}"
    Expect.equal (entriesOf model |> List.map comparable) (expected.Rows |> List.map comparable) $"Zeilen: {where}"
    Expect.equal model.TotalCount expected.TotalCount $"Trefferzahl: {where}"
    Expect.equal model.TotalAmount.Amount expected.TotalAmount $"Summe: {where}"
    Expect.equal model.FilteredOut expected.FilteredOut $"ausgegraut: {where}"
    Expect.equal model.LocallyRemoved expected.LocallyRemoved $"Versatz: {where}"
    Expect.equal model.Selection (Picked expected.Picked) $"Auswahl: {where}"
    Expect.equal model.NeedsReviewCount expected.NeedsReviewCount $"Zähler Zu prüfen: {where}"

[<Tests>]
let entryChangeWays =
    testList "Einzeländerung: Zeile, Detail, Summe, Filter und Auswahl über einen Weg (ledger-mmh7k)" [
        for way in ways do
            for target in [ rowA; rowD ] do
                let scenarios = noFilter :: (way.Miss |> Option.toList)
                for scenario in scenarios do
                    let where = if target.Id = rowD.Id then "nur im Detail" else "geladen"
                    testCase $"{way.Name}, {where}, {scenario.Name}: Orakel stimmt" <| fun () -> checkWay way scenario target
    ]

// --- Späte Antworten: alle Reihenfolgen (Doktrin Punkt 20) -------------------------------------------------

/// Alle Reihenfolgen einer Liste.
let rec private permutations (items: 'a list) : 'a list list =
    match items with
    | [] -> [ [] ]
    | _ ->
        items
        |> List.collect (fun x -> permutations (List.filter ((<>) x) items) |> List.map (fun rest -> x :: rest))

type private LateEvent =
    | MemoAnswer
    | AmountAnswer
    | FirstTotals
    | SecondTotals

let private page (count: int) (amount: decimal) : LedgerEntryPage =
    { Entries = []; TotalCount = count; TotalAmount = eur amount; DeletedCount = 0; NeedsReviewCount = 5; AskLenaCount = 5; WithoutCategoryCount = 0 }

[<Tests>]
let lateAnswers =
    testList "Späte Antworten: Memo, Betrag und zwei Summenabfragen in jeder Reihenfolge (ledger-mmh7k)" [
        // Bug: `TotalsRefreshed` prüfte nur die Liste, nicht die Abfrage; eine ältere Antwort überschrieb Treffer und
        // Summe einer neueren oder einer lokalen Fortschreibung.
        testCase "Detail, Summe und Treffer stimmen nach jeder Reihenfolge mit dem Orakel" <| fun () ->
            let search = searchFor "brot"
            let start = { ledger rowA with Filters = search.Filters }
            let first, firstAnswer = Components.Ledger.State.startTotalsRefresh start
            let started, secondAnswer = Components.Ledger.State.startTotalsRefresh first
            let firstPage = page 3 -100m
            let secondPage = page 4 -200m
            let msgOf (event: LateEvent) =
                match event with
                | MemoAnswer -> MemoSet (rowA.Id, Ok memoOutcome)
                | AmountAnswer -> AmountSet (rowA.Id, Ok (amountOutcome -42.80m -80m))
                | FirstTotals -> firstAnswer (Ok firstPage)
                | SecondTotals -> secondAnswer (Ok secondPage)
            for order in permutations [ MemoAnswer; AmountAnswer; FirstTotals; SecondTotals ] do
                let model = order |> List.fold (fun m e -> step (msgOf e) m) started
                // Orakel: Zeile A (Memo, Betrag), Trefferzahl und Summe; die zweite Abfrage gilt nur, solange keine
                // Einzeländerung Treffer oder Summe fortgeschrieben hat, die erste nie.
                let mutable memo = Some "Brot"
                let mutable amount = -42.80m
                let mutable count = start.TotalCount
                let mutable sum = start.TotalAmount.Amount
                let mutable secondValid = true
                let visible () = search.Fits { rowA with Memo = memo; Amount = eur amount }
                for event in order do
                    match event with
                    | MemoAnswer ->
                        let was = visible ()
                        memo <- Some "Milch"
                        if was && not (visible ()) then
                            count <- count - 1
                            sum <- sum - amount
                            secondValid <- false
                    | AmountAnswer ->
                        if visible () then
                            sum <- sum + (-80m - amount)
                            secondValid <- false
                        amount <- -80m
                    | FirstTotals -> ()
                    | SecondTotals ->
                        if secondValid then
                            count <- secondPage.TotalCount
                            sum <- secondPage.TotalAmount.Amount
                let where = order |> List.map string |> String.concat ", "
                let detail = model.DetailFor |> Option.get
                Expect.equal (detail.Memo, detail.Amount.Amount) (Some "Milch", -80m) $"Detail: {where}"
                Expect.equal model.TotalCount count $"Trefferzahl: {where}"
                Expect.equal model.TotalAmount.Amount sum $"Summe: {where}"
                Expect.equal model.FilteredOut (Set.singleton rowA.Id) $"ausgegraut: {where}"
    ]

// --- Regressionen je Befund --------------------------------------------------------------------------------

let private single (target: LedgerEntryView) (msg: Msg) (prepare: Model -> Model) : Model * Msg list =
    run msg (prepare (ledger target))

[<Tests>]
let regressions =
    testList "Kassenbuch zeigt nach einer Änderung den neuen Stand (ledger-mmh7k)" [
        // Bug: `applyReviewMarkResult` suchte nur in `Entries`. Ein Detail über `#/ledger/entry/<id>` zeigte nach
        // „Geprüft“ weiter „zu prüfen“, obwohl der Server den Vermerk gesetzt hatte.
        testCase "Geprüft am Detail einer nicht geladenen Buchung schreibt das Detail und den Zähler fort" <| fun () ->
            let model, _ = single rowD (ReviewMarkSet (rowD.Id, Reviewed, Ok reviewOutcome)) id
            Expect.isFalse model.DetailFor.Value.NeedsReview "Detail zeigt geprüft"
            Expect.equal model.NeedsReviewCount 4 "Zähler folgt (Alle Konten)"
            Expect.equal model.TotalCount 10 "Treffer unberührt"

        testCase "Geprüft am Detail einer Buchung eines anderen Kontos lässt den Zähler stehen" <| fun () ->
            let model, _ = single rowD (ReviewMarkSet (rowD.Id, Reviewed, Ok reviewOutcome)) (fun m -> { m with SelectedFilter = Some (OneAccount otherAccount) })
            Expect.isFalse model.DetailFor.Value.NeedsReview "Detail zeigt geprüft"
            Expect.equal model.NeedsReviewCount 5 "anderes Konto: Zähler bleibt"

        testCase "Geprüft am Detail, während die Liste noch lädt, schreibt das Detail fort" <| fun () ->
            let model, _ = single rowA (ReviewMarkSet (rowA.Id, Reviewed, Ok reviewOutcome)) (fun m -> { m with Entries = Loading })
            Expect.isFalse model.DetailFor.Value.NeedsReview "Detail zeigt geprüft"

        // Bug: wie oben, für „Erneut senden“: der Fehlschlag blieb im Detail stehen.
        testCase "Erneut senden am Detail einer nicht geladenen Buchung löscht den Fehlschlag im Detail" <| fun () ->
            let failing = { rowD with ReviewMarkWriteBackFailure = Some "YNAB antwortet nicht" }
            let model, _ = single failing (ReviewMarkRetried (rowD.Id, Ok ReviewMarkSent)) id
            Expect.isNone model.DetailFor.Value.ReviewMarkWriteBackFailure "Fehlschlag weg"

        // Bug: wie oben, für „Rückgängig“: das Detail blieb auf „geprüft“.
        testCase "Rückgängig am Detail einer nicht geladenen Buchung macht sie wieder zu prüfen" <| fun () ->
            let reviewed = { rowD with NeedsReview = false }
            let previous = { IsApproved = false; ClearedState = ReviewUncleared }
            let model, _ = single reviewed (ReviewMarkRestored (rowD.Id, previous, Ok reviewOutcome)) id
            Expect.isTrue model.DetailFor.Value.NeedsReview "wieder zu prüfen"
            Expect.equal model.NeedsReviewCount 6 "Zähler steigt"

        testCase "Geprüft an einer geladenen Zeile ohne Chip bleibt in der Liste" <| fun () ->
            let model, _ = single rowA (ReviewMarkSet (rowA.Id, Reviewed, Ok reviewOutcome)) id
            Expect.equal (entriesOf model |> List.map (fun e -> e.Id, e.NeedsReview)) [ rowA.Id, false; rowB.Id, true ] "Zeile bleibt, geprüft"
            Expect.equal model.TotalCount 10 "Treffer bleibt"

        testCase "Geprüft an einer geladenen Zeile mit Chip nimmt sie heraus, das Detail zeigt geprüft" <| fun () ->
            let model, _ = single rowA (ReviewMarkSet (rowA.Id, Reviewed, Ok reviewOutcome)) (fun m -> { m with OnlyNeedsReview = true })
            Expect.equal (entriesOf model |> List.map (fun e -> e.Id)) [ rowB.Id ] "Zeile verlässt die Liste"
            Expect.equal (model.TotalCount, model.TotalAmount.Amount) (9, -500m + 42.80m) "Treffer und Summe"
            Expect.isFalse model.DetailFor.Value.NeedsReview "Detail zeigt geprüft"

        // Bug: `applyReviewMarkBatch` schrieb `DetailFor` nie fort. Am PC zeigte das Panel nach „Geprüft“ für die
        // Auswahl weiter „zu prüfen“ und den Knopf „Geprüft“.
        testCase "Geprüft für die Auswahl mit Chip schreibt das offene Detail fort" <| fun () ->
            let batch : ReviewMarkBatchOutcome =
                { Changed = [ { EntryId = rowA.Id; Previous = reviewOutcome.Previous; WriteBack = ReviewMarkSent } ]
                  UnchangedCount = 0
                  FailedCount = 0
                  HeldCount = 0 }
            let model, _ =
                single rowA (ReviewMarkBatchDone (Ok batch)) (fun m ->
                    { m with OnlyNeedsReview = true; DetailForm = DetailPanel; Selection = Picked (Set.singleton rowA.Id) })
            Expect.equal (model.DetailFor |> Option.map (fun d -> d.Id, d.NeedsReview)) (Some (rowA.Id, false)) "Panel zeigt geprüft"
            Expect.equal (entriesOf model |> List.map (fun e -> e.Id)) [ rowB.Id ] "Zeile verlässt die Liste"

        testCase "Geprüft für die Auswahl schreibt das Detail einer nie geladenen Buchung fort" <| fun () ->
            let batch : ReviewMarkBatchOutcome =
                { Changed = [ { EntryId = rowD.Id; Previous = reviewOutcome.Previous; WriteBack = ReviewMarkSent } ]
                  UnchangedCount = 0
                  FailedCount = 0
                  HeldCount = 0 }
            let model, _ = single rowD (ReviewMarkBatchDone (Ok batch)) (fun m -> { m with OnlyNeedsReview = true; Selection = AllExcept Set.empty })
            Expect.isFalse model.DetailFor.Value.NeedsReview "Detail zeigt geprüft"

        // Bug N6: `applyCategoryBatch` schrieb das Detail nur für geladene Buchungen fort.
        testCase "Kategorie setzen für die Auswahl schreibt das Detail einer nicht geladenen Buchung fort" <| fun () ->
            let batch : CategoryBatchOutcome =
                { Changed = [ { EntryId = rowD.Id; Previous = Some food; WriteBack = CategorySent } ]; UnchangedCount = 0; Skipped = [] }
            let model, _ = single rowD (CategoryBatchDone (Some home.CategoryId, Ok batch)) (fun m -> { m with Selection = AllExcept Set.empty })
            Expect.equal model.DetailFor.Value.CategoryId (Some homeId) "Detail zeigt die neue Kategorie"

        // Bug: `applyAmountResult` ersetzte nur die Zeile; die Summenzeile blieb auf dem alten Betrag.
        testCase "Betrag ohne Filter: die Summe geht um die Differenz mit, nichts wird ausgegraut" <| fun () ->
            let model, _ = single rowA (AmountSet (rowA.Id, Ok (amountOutcome -42.80m -80m))) id
            Expect.equal model.TotalAmount.Amount (-500m - 37.20m) "Summe"
            Expect.equal model.TotalCount 10 "Treffer"
            Expect.isEmpty model.FilteredOut "nichts ausgegraut"

        testCase "Betrag einer ausgegrauten Zeile ändert die Summe nicht" <| fun () ->
            let out = { rowA with Amount = eur -60m }
            let model, _ =
                single out (AmountSet (rowA.Id, Ok (amountOutcome -60m -80m))) (fun m ->
                    { m with Entries = Success [ out; rowB ]; Filters = amountUpTo50.Filters; FilteredOut = Set.singleton rowA.Id; LocallyRemoved = 1 })
            Expect.equal model.TotalAmount.Amount -500m "Summe bleibt"
            Expect.equal (model.TotalCount, model.LocallyRemoved) (10, 1) "Treffer und Versatz bleiben"

        // Bug: nach „Betrag bearbeiten“ blieb eine Zeile Treffer, obwohl sie aus dem Betragsfilter fiel.
        testCase "Betrag außerhalb des Betragsfilters: ausgegraut, Treffer und Summe sinken, Rückgängig kehrt es um" <| fun () ->
            let model, _ =
                single rowA (AmountSet (rowA.Id, Ok (amountOutcome -42.80m -80m))) (fun m ->
                    { m with Filters = amountUpTo50.Filters; Selection = Picked (Set.singleton rowA.Id) })
            Expect.equal model.FilteredOut (Set.singleton rowA.Id) "ausgegraut"
            Expect.equal (model.TotalCount, model.TotalAmount.Amount) (9, -500m + 42.80m) "Treffer und Summe"
            Expect.equal model.Selection NoSelection "verlässt die Auswahl"
            let undone = step (AmountRestored (rowA.Id, Ok (amountOutcome -80m -42.80m))) model
            Expect.isEmpty undone.FilteredOut "wieder Treffer"
            Expect.equal (undone.TotalCount, undone.TotalAmount.Amount) (10, -500m) "Treffer und Summe zurück"

        testCase "Betrag unter AllExcept: die Summe der Auswahl folgt" <| fun () ->
            let model, _ = single rowA (AmountSet (rowA.Id, Ok (amountOutcome -42.80m -80m))) (fun m -> { m with Selection = AllExcept (Set.singleton rowB.Id) })
            Expect.equal (selectionTotals model).Amount.Amount (-500m - 37.20m + 10m) "Summe der Auswahl"

        // Bug: die geladene Gegenbuchung bekam den Betrag, aber Summe und Filter gingen nicht mit.
        testCase "Gegenbuchung geladen: ihre Zeile geht in Summe und Filter mit, keine Summenabfrage" <| fun () ->
            let transfer = { rowA with IsTransfer = true; TransferAccountId = Some transferYnabAccount }
            let counterpart = { rowB with Amount = eur 42.80m; IsTransfer = true }
            let outcome = { amountOutcome -42.80m -80m with CounterpartEntryId = Some rowB.Id }
            let model, sent =
                single transfer (AmountSet (rowA.Id, Ok outcome)) (fun m ->
                    { m with Entries = Success [ transfer; counterpart ]; Filters = amountUpTo50.Filters })
            Expect.equal (entriesOf model |> List.map (fun e -> e.Amount.Amount)) [ -80m; 80m ] "beide Beträge"
            Expect.equal model.FilteredOut (Set.ofList [ rowA.Id; rowB.Id ]) "beide ausgegraut"
            Expect.equal (model.TotalCount, model.TotalAmount.Amount) (8, -500m + 42.80m - 42.80m) "Treffer und Summe"
            Expect.isFalse (sent |> List.contains RunRefreshTotals) "keine Summenabfrage"

        testCase "Gegenbuchung nicht geladen, im Umfang der Liste: Trefferzahl und Summe werden still neu geholt" <| fun () ->
            let transfer = { rowA with IsTransfer = true; TransferAccountId = Some transferYnabAccount }
            let outcome = { amountOutcome -42.80m -80m with CounterpartEntryId = Some (Guid.NewGuid ()) }
            let model, sent = single transfer (AmountSet (rowA.Id, Ok outcome)) (fun m -> { m with Entries = Success [ transfer; rowB ] })
            Expect.contains sent RunRefreshTotals "Summenabfrage"
            Expect.isFalse model.OrderStale "keine Hinweisleiste"
            // Die stille Abfrage greift auch ohne veraltete Reihenfolge.
            let started, answer = Components.Ledger.State.startTotalsRefresh model
            let refreshed = step (answer (Ok (page 11 -600m))) started
            Expect.equal (refreshed.TotalCount, refreshed.TotalAmount.Amount) (11, -600m) "Server-Summe"

        testCase "Gegenbuchung nicht geladen, auf einem anderen Konto als dem gewählten: keine Summenabfrage" <| fun () ->
            let transfer = { rowA with IsTransfer = true; TransferAccountId = Some transferYnabAccount }
            let outcome = { amountOutcome -42.80m -80m with CounterpartEntryId = Some (Guid.NewGuid ()) }
            let accounts : LedgerAccountsView =
                { Accounts =
                    [ { Id = account; Name = "Giro"; Kind = LedgerBankAccount; YnabAccountId = None; Closed = false }
                      { Id = otherAccount; Name = "Tagesgeld"; Kind = LedgerBankAccount; YnabAccountId = Some (YnabAccountId transferYnabAccount); Closed = false } ]
                  DefaultAccountId = None }
            let _, sent =
                single transfer (AmountSet (rowA.Id, Ok outcome)) (fun m ->
                    { m with Entries = Success [ transfer; rowB ]; SelectedFilter = Some (OneAccount account); Accounts = Success accounts })
            Expect.isFalse (sent |> List.contains RunRefreshTotals) "Gegenbuchung außerhalb der Liste"

        // Bug: `applyMemoResult` und `applyPayeeResult` riefen den Filter nicht auf; eine Zeile, die nicht mehr zur
        // Suche passte, blieb gewählt und zählte im Treffer.
        testCase "Memo passt nicht mehr zur Suche: ausgegraut, verlässt die Auswahl, Rückgängig kehrt es um" <| fun () ->
            let model, _ =
                single rowA (MemoSet (rowA.Id, Ok memoOutcome)) (fun m ->
                    { m with Filters = (searchFor "brot").Filters; Selection = Picked (Set.singleton rowA.Id) })
            Expect.equal model.FilteredOut (Set.singleton rowA.Id) "ausgegraut"
            Expect.equal (model.TotalCount, model.TotalAmount.Amount) (9, -500m + 42.80m) "Treffer und Summe"
            Expect.equal model.Selection NoSelection "verlässt die Auswahl"
            let back = { memoOutcome with PreviousMemo = Some "Milch"; CurrentMemo = Some "Brot" }
            let undone = step (MemoRestored (rowA.Id, Ok back)) model
            Expect.isEmpty undone.FilteredOut "wieder Treffer"
            Expect.equal undone.TotalCount 10 "Treffer zurück"

        testCase "Memo, das weiter zur Suche passt, lässt alles stehen" <| fun () ->
            let outcome = { memoOutcome with CurrentMemo = Some "Brot und Milch" }
            let model, _ = single rowA (MemoSet (rowA.Id, Ok outcome)) (fun m -> { m with Filters = (searchFor "brot").Filters })
            Expect.isEmpty model.FilteredOut "Treffer"
            Expect.equal (model.TotalCount, model.TotalAmount.Amount) (10, -500m) "Treffer und Summe"

        testCase "Payee passt nicht mehr zur Suche: ausgegraut, Treffer und Summe sinken" <| fun () ->
            let model, _ = single rowA (PayeeSet (rowA.Id, Ok payeeOutcome)) (fun m -> { m with Filters = (searchFor "rewe").Filters })
            Expect.equal model.FilteredOut (Set.singleton rowA.Id) "ausgegraut"
            Expect.equal (model.TotalCount, model.TotalAmount.Amount) (9, -500m + 42.80m) "Treffer und Summe"

        // Bug: zwei schnelle Summenabfragen in derselben Liste; die ältere Antwort überschrieb die neuere.
        testCase "Zwei Summenabfragen, Antworten umgekehrt: es gilt die zuletzt gestartete" <| fun () ->
            let start = { ledger rowA with OrderStale = true }
            let first, firstAnswer = Components.Ledger.State.startTotalsRefresh start
            let started, secondAnswer = Components.Ledger.State.startTotalsRefresh first
            let model = started |> step (secondAnswer (Ok (page 7 -70m))) |> step (firstAnswer (Ok (page 3 -30m)))
            Expect.equal (model.TotalCount, model.TotalAmount.Amount) (7, -70m) "die neuere Antwort bleibt"
            Expect.isTrue model.HasMoreEntries "zwei geladen, sieben Treffer"

        testCase "Eine Einzeländerung nach dem Start macht die Summenabfrage alt" <| fun () ->
            let started, answer = Components.Ledger.State.startTotalsRefresh (ledger rowA)
            let changed = step (AmountSet (rowA.Id, Ok (amountOutcome -42.80m -80m))) started
            let model = step (answer (Ok (page 7 -70m))) changed
            Expect.equal (model.TotalCount, model.TotalAmount.Amount) (10, -500m - 37.20m) "die lokale Fortschreibung bleibt"

        // Bug N2: ein Übertrag lief weder durch den Filter noch setzte er `OrderStale`.
        testCase "Übertrag bei Chip Ohne Kategorie und Sortierung nach Kategorie: ausgegraut und Leiste Neu laden" <| fun () ->
            let uncategorized = { rowA with CategoryId = None; CategoryName = None; CategoryGroupName = None }
            let model, _ =
                single uncategorized (EntryTransferSet (rowA.Id, YnabAccountId transferYnabAccount, false, Ok changedCategory)) (fun m ->
                    { m with
                        Entries = Success [ uncategorized; rowB ]
                        Filters = { noFilters with WithoutCategory = true }
                        Sort = { Field = SortByCategory; Direction = SortAsc } })
            Expect.equal model.FilteredOut (Set.singleton rowA.Id) "ausgegraut"
            Expect.isTrue model.OrderStale "Leiste Neu laden"

        // Bug N3: „Betrag und Aufteilung“ filterte mit dem alten Betrag und buchte keine Differenz in die Summe.
        testCase "Split mit Betrag: Summe mit dem neuen Betrag, Betragsfilter greift" <| fun () ->
            let model, _ =
                single rowA (SplitsWithAmountSaved (rowA.Id, splitLines, eur -60m, Ok changedCategory)) (fun m -> { m with Filters = amountUpTo50.Filters })
            Expect.equal model.DetailFor.Value.Amount (eur -60m) "neuer Betrag"
            Expect.equal model.FilteredOut (Set.singleton rowA.Id) "ausgegraut"
            Expect.equal (model.TotalCount, model.TotalAmount.Amount) (9, -500m + 42.80m) "Treffer und Summe"

        testCase "Split mit Betrag ohne Filter: die Summe geht um die Differenz mit" <| fun () ->
            let model, _ = single rowA (SplitsWithAmountSaved (rowA.Id, splitLines, eur -60m, Ok changedCategory)) id
            Expect.equal model.TotalAmount.Amount (-500m - 17.20m) "Summe"

        // Bug N4: ein neuer Betrag oder Payee verschob den Sortierschlüssel ohne Hinweisleiste.
        testCase "Betrag bei Sortierung nach Betrag: Zeile bleibt, Leiste Neu laden, keine weitere Seite" <| fun () ->
            let model, _ = single rowA (AmountSet (rowA.Id, Ok (amountOutcome -42.80m -80m))) (fun m -> { m with Sort = { Field = SortByAmount; Direction = SortAsc } })
            Expect.isTrue model.OrderStale "Leiste"
            Expect.equal (entriesOf model |> List.map (fun e -> e.Id)) [ rowA.Id; rowB.Id ] "Zeile am Platz"
            let _, more = run LoadMoreEntries model
            Expect.isEmpty more "keine weitere Seite vor Neu laden"

        testCase "Payee bei Sortierung nach Payee: Leiste Neu laden" <| fun () ->
            let model, _ = single rowA (PayeeSet (rowA.Id, Ok payeeOutcome)) (fun m -> { m with Sort = { Field = SortByPayee; Direction = SortAsc } })
            Expect.isTrue model.OrderStale "Leiste"

        testCase "Memo bei Sortierung nach Payee: keine Leiste" <| fun () ->
            let model, _ = single rowA (MemoSet (rowA.Id, Ok memoOutcome)) (fun m -> { m with Sort = { Field = SortByPayee; Direction = SortAsc } })
            Expect.isFalse model.OrderStale "Sortierschlüssel unverändert"

        // Bug N5: `EntryRefreshed` ersetzte nur die Zeile.
        testCase "Neuholung mit neuem Betrag: die Summe geht mit" <| fun () ->
            let fresh = { rowA with Amount = eur -80m }
            let model, _ = single rowA (EntryRefreshed (rowA.Id, Some rowA, Ok (Some fresh))) id
            Expect.equal model.TotalAmount.Amount (-500m - 37.20m) "Summe"

        // Bug N1: eine Buchung nur im Detail zählte beim Filter wie eine geladene; Trefferzahl und Versatz der
        // nächsten Seite stimmten danach nicht mehr.
        testCase "Kategorie am Detail einer nicht geladenen Buchung bei Kategorie-Filter: Treffer und Versatz bleiben" <| fun () ->
            let model, _ =
                single rowD (EntryCategorySet (rowD.Id, Some home.CategoryId, Ok changedCategory)) (fun m -> { m with Filters = categoryFood.Filters })
            Expect.equal model.DetailFor.Value.CategoryId (Some homeId) "Detail zeigt die neue Kategorie"
            Expect.equal (model.TotalCount, model.LocallyRemoved) (10, 0) "Treffer und Versatz"
            Expect.isEmpty model.FilteredOut "nichts ausgegraut"
            let _, more = run LoadMoreEntries model
            match more with
            | [ RunLoadEntriesPage page ] ->
                let query, _ = (Components.Ledger.State.pageRequest model page).Value
                Expect.equal query.LocallyRemoved 0 "die nächste Seite ohne Versatz"
            | other -> failtest $"eine Seitenanfrage erwartet, war {other}"
    ]
