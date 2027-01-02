module LedgerBudgetScopeTests

// „Alle im Budget“ (ledger-k4d2r, ADR 0117): Liste, Trefferzahl, Summe, Payee-Vorschläge, Monatssummen und die Auflösung
// einer Auswahl nur aus Konten im Budget. Und: „Ohne Kategorie“ trifft nie eine Buchung auf einem Konto außerhalb.
//
//  * Abfragen und Stapel-Befehl gegen In-Memory-SQLite (Gruppe `TestGroups.InMemoryDb`);
//  * die Anfragen des Clients als reine Funktionen und das echte `update` unter .NET.

open System

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Persistence
open Ledger.QueryHandlers

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }
let private run (a: Async<'a>) : 'a = Async.RunSynchronously a
let private at = DateTime(2026, 12, 21, 10, 0, 0, DateTimeKind.Utc)
let private guidOf (EntryId id) = id
let private accountGuid (LedgerAccountId id) = id

let private accountWith (axis: BudgetAxis) : LedgerAccountId =
    let id = LedgerAccountId (Guid.NewGuid())
    saveAccount { Id = id; Name = $"Konto {id}"; Kind = BankAccount; BudgetAxis = axis; Link = BbOwned; Closed = false } |> run
    id

/// Eine Buchung ohne Kategorie; `lena` setzt das Flag „Lena“, `reviewed` sagt, ob sie geprüft ist.
let private seedWith (lena: bool) (reviewed: bool) (account: LedgerAccountId) (payee: string) (day: DateTime) (amount: decimal) : Guid =
    let id = newEntryId ()
    appendAndApply [
        { EntryId = id; OccurredAt = at; Actor = YnabMirror
          Body =
            EntryObservedInYnab {
                AccountId = account; YnabTransactionId = $"scope-{Guid.NewGuid():N}"; ImportId = None; Date = day
                Amount = eur amount; Payee = Some payee; Memo = None; Category = None; Splits = []; Cleared = Cleared
                TransferAccountId = None; TransferYnabTransactionId = None; Approved = reviewed
                FlagColor = (if lena then Some "purple" else None); FlagName = (if lena then Some "Lena" else None) } } ]
    |> run
    guidOf id

let private seed = seedWith false true

/// Je eine Buchung auf einem Konto im Budget, einem außerhalb und einem ohne Zeile in `ledger_accounts`, alle mit
/// demselben eigenen Payee: er grenzt den Fall in der geteilten Datenbank ab.
type private Seeded = { Payee: string; Budget: Guid; Outside: Guid; Unknown: Guid; OutsideAccount: Guid }

let private seedThree () : Seeded =
    let payee = $"Umfang {Guid.NewGuid():N}"
    let day = DateTime(2026, 5, 4)
    let outside = accountWith OutsideBudget
    { Payee = payee
      Budget = seed (accountWith InBudget) payee day -10m
      Outside = seed outside payee day -200m
      Unknown = seed (LedgerAccountId (Guid.NewGuid())) payee day -3m
      OutsideAccount = accountGuid outside }

let private pageQuery (payee: string) (scope: LedgerAccountScope) : LedgerEntryPageQuery =
    { AccountId = None; Scope = scope; Page = 0; PageSize = 100; LocallyRemoved = 0; IncludeDeleted = false
      OnlyNeedsReview = false; QuestionFor = None; WithoutCategory = false; CategoryIds = []; DateFrom = None
      DateTo = None; Search = Some payee; AmountMin = None; AmountMax = None; AmountDirection = AllDirections
      Sort = LedgerSort.defaultSort }

let private idsOf (page: LedgerEntryPage) : Set<Guid> = page.Entries |> List.map (fun e -> e.Id) |> Set.ofList

[<Tests>]
let serverTests =
    let testCase name body =
        testCase name (fun () ->
            global.Persistence.initializeDatabase ()
            initializeLedgerSchema ()
            body ())
    // Geteilt: die In-Memory-DB (`TestGroups.InMemoryDb`). Isolation über eigene Konten, einen eigenen Payee je Fall und
    // das Jahr 2057, das nur diese Liste bebucht.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Umfang „nur Konten im Budget“: Abfragen und Stapel" [

        testCase "Die Seite listet, zählt und summiert nur Konten im Budget, ein Konto ohne Zeile zählt dazu" <| fun () ->
            let s = seedThree ()
            let budget = getLedgerEntriesPage (pageQuery s.Payee OnlyBudgetAccounts) |> run
            Expect.equal (idsOf budget) (Set.ofList [ s.Budget; s.Unknown ]) "Buchungen"
            Expect.equal budget.TotalCount 2 "Trefferzahl"
            Expect.equal budget.TotalAmount (eur -13m) "Summe"
            let withAmount = getLedgerEntriesPage { pageQuery s.Payee OnlyBudgetAccounts with AmountMin = Some 5m } |> run
            Expect.equal (idsOf withAmount, withAmount.TotalCount) (Set.ofList [ s.Budget ], 1) "auch mit Betragsfilter"

        testCase "Mit allen Konten bleibt die Seite wie vorher, auch ohne das Feld von einem alten Client" <| fun () ->
            let s = seedThree ()
            for label, scope in [ "alle", EveryAccount; "fehlendes Feld", Unchecked.defaultof<LedgerAccountScope> ] do
                let page = getLedgerEntriesPage (pageQuery s.Payee scope) |> run
                Expect.equal (idsOf page) (Set.ofList [ s.Budget; s.Outside; s.Unknown ]) label
                Expect.equal (page.TotalCount, page.TotalAmount) (3, eur -213m) label

        testCase "Die Gelöschten zählen im selben Umfang" <| fun () ->
            let s = seedThree ()
            for id in [ s.Budget; s.Outside ] do
                appendAndApply [ { EntryId = EntryId id; OccurredAt = at; Actor = YnabMirror; Body = EntryDeletionObservedInYnab } ] |> run
            Expect.equal (getLedgerEntriesPage (pageQuery s.Payee OnlyBudgetAccounts) |> run).DeletedCount 1 "nur im Budget"
            Expect.equal (getLedgerEntriesPage (pageQuery s.Payee EveryAccount) |> run).DeletedCount 2 "alle Konten"

        testCase "Die Zahl an „An Lena“ folgt dem Umfang, „Zu prüfen“ zählt weiter alle Konten" <| fun () ->
            let s = seedThree ()
            let counts scope = getLedgerEntriesPage (pageQuery s.Payee scope) |> run
            let budgetBefore, everyBefore = counts OnlyBudgetAccounts, counts EveryAccount
            seedWith true true (LedgerAccountId s.OutsideAccount) s.Payee (DateTime(2026, 5, 5)) -1m |> ignore
            let toLena (page: LedgerEntryPage) =
                let (UserId lena) = lenaUser.Id
                page.QuestionCounts |> Map.tryFind lena |> Option.defaultValue 0
            Expect.equal (toLena (counts OnlyBudgetAccounts)) (toLena budgetBefore) "Lena außerhalb zählt im Budget nicht"
            Expect.equal (toLena (counts EveryAccount)) (toLena everyBefore + 1) "über alle Konten schon"
            seedWith false false (LedgerAccountId s.OutsideAccount) s.Payee (DateTime(2026, 5, 6)) -1m |> ignore
            for scope, before in [ OnlyBudgetAccounts, budgetBefore; EveryAccount, everyBefore ] do
                Expect.equal (counts scope).NeedsReviewCount (before.NeedsReviewCount + 1) $"{scope}: die ungeprüfte außerhalb zählt"

        testCase "Die Payee-Vorschläge zählen nur Konten im Budget" <| fun () ->
            let s = seedThree ()
            let counted (scope: LedgerAccountScope) =
                getLedgerPayeeSuggestions
                    { AccountId = None; Scope = scope; IncludeDeleted = false; OnlyNeedsReview = false; QuestionFor = None
                      WithoutCategory = false; CategoryIds = []; DateFrom = None; DateTo = None; Search = Some s.Payee
                      AmountMin = None; AmountMax = None; AmountDirection = AllDirections }
                |> run
            Expect.equal (counted OnlyBudgetAccounts) [ { Payee = s.Payee; Count = 2 } ] "im Budget"
            Expect.equal (counted EveryAccount) [ { Payee = s.Payee; Count = 3 } ] "alle"
            Expect.equal (counted Unchecked.defaultof<LedgerAccountScope>) [ { Payee = s.Payee; Count = 3 } ] "alter Client"

        testCase "Die Monatssummen rechnen nur Konten im Budget" <| fun () ->
            let day = DateTime(2057, 7, 9)
            seed (accountWith InBudget) "Lohn" day 300m |> ignore
            seed (LedgerAccountId (Guid.NewGuid())) "Ohne Zeile" day -4m |> ignore
            let outside = accountWith OutsideBudget
            seed outside "Bewertung" day 1000m |> ignore
            seed outside "Bewertung" day -70m |> ignore
            let flow accountId scope = getLedgerMonthFlow { AccountId = accountId; Scope = scope; Month = "2057-07-01" } |> run
            Expect.equal (flow None OnlyBudgetAccounts) (Ok { Inflow = eur 300m; Outflow = eur -4m }) "im Budget"
            Expect.equal (flow None EveryAccount) (Ok { Inflow = eur 1300m; Outflow = eur -74m }) "alle"
            Expect.equal (flow None Unchecked.defaultof<LedgerAccountScope>) (Ok { Inflow = eur 1300m; Outflow = eur -74m }) "alter Client"
            Expect.equal
                (flow (Some (accountGuid outside)) EveryAccount)
                (Ok { Inflow = eur 1000m; Outflow = eur -70m })
                "das Konto außerhalb allein"

        testCase "AllExcept in „Alle im Budget“ löst nur Buchungen auf Konten im Budget auf" <| fun () ->
            let s = seedThree ()
            let resolved scope excluded =
                Ledger.CommandHandlers.resolveReviewMarkBatchSelection (BatchAllExcept (pageQuery s.Payee scope, excluded))
                |> run
                |> List.map guidOf
                |> Set.ofList
            Expect.equal (resolved OnlyBudgetAccounts []) (Set.ofList [ s.Budget; s.Unknown ]) "ohne die außerhalb"
            Expect.equal (resolved OnlyBudgetAccounts [ s.Unknown ]) (Set.ofList [ s.Budget ]) "ohne die Ausnahme"
            Expect.equal (resolved EveryAccount []) (Set.ofList [ s.Budget; s.Outside; s.Unknown ]) "alle Konten"

        // Der Bug: jede Bewertung des Depots war ein Treffer von „Ohne Kategorie“, obwohl dort keine Kategorie hingehört.
        testCase "„Ohne Kategorie“ trifft keine Buchung auf einem Konto außerhalb, in jedem Umfang und am Konto selbst" <| fun () ->
            let s = seedThree ()
            for scope in [ EveryAccount; OnlyBudgetAccounts ] do
                let hits = getLedgerEntriesPage { pageQuery s.Payee scope with WithoutCategory = true } |> run
                Expect.equal (idsOf hits) (Set.ofList [ s.Budget; s.Unknown ]) $"{scope}: im Budget bleibt Treffer"
                Expect.equal hits.TotalCount 2 $"{scope}: Trefferzahl"
                let united =
                    getLedgerEntriesPage { pageQuery s.Payee scope with WithoutCategory = true; CategoryIds = [ Guid.NewGuid() ] } |> run
                Expect.equal (idsOf united) (Set.ofList [ s.Budget; s.Unknown ]) $"{scope}: mit Kategorie-Filter"
            let own =
                getLedgerEntriesPage
                    { pageQuery s.Payee EveryAccount with AccountId = Some s.OutsideAccount; WithoutCategory = true }
                |> run
            Expect.equal (own.TotalCount, own.WithoutCategoryCount) (0, 0) "am Konto außerhalb"

        testCase "Die Anzahl „Ohne Kategorie“ steigt mit einer Buchung im Budget, nicht mit einer außerhalb" <| fun () ->
            let count () = (getLedgerEntriesPage (pageQuery "egal" EveryAccount) |> run).WithoutCategoryCount
            let before = count ()
            seed (accountWith OutsideBudget) "Bewertung" (DateTime(2026, 5, 6)) 5m |> ignore
            Expect.equal (count ()) before "außerhalb"
            seed (accountWith InBudget) "Markt" (DateTime(2026, 5, 6)) -5m |> ignore
            Expect.equal (count ()) (before + 1) "im Budget"
    ]

// ============================================
// Client
// ============================================

open Types
open Components.Ledger.Types
open Components.Ledger.State
open Components.Ledger.View

let private giro = Guid.Parse "0195cc00-0000-7000-8000-00000000d401"
let private depot = Guid.Parse "0195cc00-0000-7000-8000-00000000d402"

let private accountViews : LedgerAccountView list =
    [ { Id = giro; Name = "Girokonto"; Kind = LedgerBankAccount; OnBudget = true; YnabAccountId = None; Closed = false }
      { Id = depot; Name = "Depot erfunden"; Kind = LedgerSecuritiesAccount; OnBudget = false; YnabAccountId = None; Closed = false } ]

let private accountsView : LedgerAccountsView = { Accounts = accountViews; DefaultAccountId = Some giro }
let private isOnBudget = accountOnBudget (Success accountsView)

let private entryOn (accountId: Guid) : LedgerEntryView =
    { UserName = None; Id = Guid.NewGuid(); AccountId = accountId; Date = DateTime(2026, 12, 21); Amount = eur -12.50m; Payee = Some "Bewertung"
      Memo = None; CategoryName = None; CategoryId = None; CategoryGroupName = None; Reconciled = false
      SplitCategoryGroupNames = Map.empty; Splits = []; Origin = ValuedFromDepot; Removal = None; NeedsReview = false
      Flag = NoFlag; IsTransfer = false; TransferAccountId = None; AmountLockReason = None; SplitLockReason = None
      OpenQuestion = None
      ExternalLinks = []; PossibleDuplicate = None; CategoryFromOrderId = false; ReplacedCounterpartDate = None }

let private shown (filter: AccountFilter) : Model =
    { fst (init ()) with Accounts = Success accountsView; SelectedFilter = Some filter; Entries = Success [ entryOn giro ] }

let private send (msg: Msg) (model: Model) : Model * Msg list =
    let model', cmd, _ = Components.Ledger.State.update msg model
    let sent = ResizeArray<Msg>()
    for effect in cmd do
        try effect sent.Add with _ -> ()
    model', List.ofSeq sent

let private isMonthFlowLoad (msg: Msg) = match msg with LoadMonthFlow _ -> true | _ -> false

[<Tests>]
let clientTests =
    testList "Umfang „nur Konten im Budget“: der Client" [

        test "„Alle im Budget“ schickt den Umfang mit der Seite, dem Nachladen, der Auswahl und den Monatssummen" {
            let all = shown AllAccounts
            let page = pageRequest all 1 |> Option.map (fun (q, _) -> q.AccountId, q.Scope, q.Page)
            Expect.equal page (Some (None, OnlyBudgetAccounts, 1)) "Seite"
            let refresh = refreshRequest { all with ListActivity = Refreshing [] } |> Option.map (fun (q, _) -> q.AccountId, q.Scope)
            Expect.equal refresh (Some (None, OnlyBudgetAccounts)) "Nachladen im Hintergrund"
            match reviewMarkBatchSelection { all with Selection = AllExcept Set.empty } with
            | Some (BatchAllExcept (query, _)) -> Expect.equal (query.AccountId, query.Scope) (None, OnlyBudgetAccounts) "Auswahl"
            | other -> failtest $"Auswahl als Anfrage erwartet, war {other}"
            let flow = monthFlowQuery AllAccounts (DateTime(2026, 12, 21))
            Expect.equal (flow.AccountId, flow.Scope) (None, OnlyBudgetAccounts) "Monatssummen"
        }

        test "Die Übersicht fragt ihre neuesten Buchungen weiter über alle Konten" {
            let query = Components.Overview.Types.recentQuery
            Expect.equal (query.AccountId, query.Scope) (None, EveryAccount) "ohne Umfang"
        }

        test "Mit gewähltem Konto gilt nur das Konto, auch außerhalb des Budgets" {
            for account in [ giro; depot ] do
                let one = shown (OneAccount account)
                let page = pageRequest one 0 |> Option.map (fun (q, _) -> q.AccountId, q.Scope)
                Expect.equal page (Some (Some account, EveryAccount)) "Seite"
                let flow = monthFlowQuery (OneAccount account) (DateTime(2026, 12, 21))
                Expect.equal (flow.AccountId, flow.Scope) (Some account, EveryAccount) "Monatssummen"
                Expect.equal (payeeChoicesScope one) EveryAccount "Payee-Vorschläge"
        }

        test "Die Payee-Vorschläge folgen der Sicht: nach einem Wechsel laden sie neu, sonst nicht" {
            let opened (model: Model) =
                let entry = { entryOn giro with Origin = ImportedFromIng }
                // Neben einer offenen Auswahl öffnet keine zweite (ledger-t5qsd): die vorige schließt zuerst.
                let closed, _ = send CancelPayeeEdit model
                let after, sent = send (OpenPayeeEdit entry.Id) { closed with Entries = Success [ entry ]; DetailFor = Some entry }
                Expect.isTrue after.PayeeEdit.IsSome "die Auswahl ist offen"
                after, sent
            let all = shown AllAccounts
            Expect.equal (payeeChoicesScope all) OnlyBudgetAccounts "nur im Budget"
            let first, sent = opened all
            Expect.contains sent RunLoadPayeeChoices "lädt"
            let query, _ = payeeChoicesRequest first
            Expect.equal (query.AccountId, query.Scope) (None, OnlyBudgetAccounts) "die Anfrage trägt den Umfang der Sicht"
            let answered, _ = send (PayeeChoicesLoaded (first.PayeeChoicesGeneration, Ok [ { Payee = "Markt"; Count = 1 } ])) first
            let _, again = opened answered
            Expect.isFalse (List.contains RunLoadPayeeChoices again) "dieselbe Sicht: der Stand bleibt"
            let other, afterSwitch = opened { answered with SelectedFilter = Some (OneAccount giro) }
            Expect.contains afterSwitch RunLoadPayeeChoices "andere Sicht: lädt neu"
            let late, _ = send (PayeeChoicesLoaded (first.PayeeChoicesGeneration, Ok [])) other
            Expect.equal late.PayeeChoices Loading "die Antwort der alten Sicht fällt weg"
        }

        test "Wechselt das Konto, solange die Payee-Vorschläge laden, lädt das nächste Öffnen neu und die alte Antwort fällt weg" {
            let entry = { entryOn giro with Origin = ImportedFromIng }
            let opened (model: Model) = send (OpenPayeeEdit entry.Id) { model with Entries = Success [ entry ]; DetailFor = Some entry }
            let loading, _ = opened (shown AllAccounts)
            let _, oldAnswer = payeeChoicesRequest loading
            let switched, _ = send (SelectFilter (OneAccount giro)) loading
            let reopened, sent = opened switched
            Expect.contains sent RunLoadPayeeChoices "lädt neu"
            let query, answer = payeeChoicesRequest reopened
            Expect.equal (query.AccountId, query.Scope) (None, EveryAccount) "der Umfang der neuen Sicht"
            let late, _ = send (oldAnswer (Ok [ { Payee = "Alt"; Count = 1 } ])) reopened
            Expect.equal late.PayeeChoices Loading "die alte Antwort fällt weg"
            let fresh = [ { Payee = "Neu"; Count = 1 } ]
            let answered, _ = send (answer (Ok fresh)) late
            Expect.equal answered.PayeeChoices (Success fresh) "die neue gilt"
        }

        test "Die Summen-Abfrage fragt Konto und Umfang der gewählten Sicht" {
            for filter, expected in [ AllAccounts, (None, OnlyBudgetAccounts); OneAccount depot, (Some depot, EveryAccount) ] do
                let asked = totalsRequest (shown filter) |> Option.map (fun (_, q, _) -> q.AccountId, q.Scope)
                Expect.equal asked (Some expected) $"{filter}"
        }

        test "Im Durchgehen kommen die Payee-Vorschläge aus dem ganzen Kassenbuch" {
            let reviewing, _ = send ReviewOpened (shown AllAccounts)
            Expect.equal (payeeChoicesScope reviewing) EveryAccount "alle Konten"
        }

        // Bug (Review zu ledger-k4d2r): die Vorgängerin von `setQuestion` zählte jede Buchung mit, auch eine, die nicht in die Sicht gehört.
        test "Im Durchgehen ändert eine Frage an Lena die Zahl in „Alle im Budget“ nur bei einer Buchung im Budget" {
            for account, change in [ depot, 0; giro, 1 ] do
                let card = { entryOn account with NeedsReview = true }
                let opened, _ = send ReviewOpened { shown AllAccounts with QuestionCounts = countsOf [ lenaUser.Id, 2 ]; Users = withLena }
                let walking, _ = send (ReviewQueueLoaded (opened.ReviewGeneration, [], Ok [ card ])) opened
                let flagged, _ = send (QuestionAnswered (card.Id, AskUser lenaUser, Ok (lenaAsked card.Id))) walking
                Expect.equal flagged.QuestionCounts (countsOf [ lenaUser.Id, 2 + change ]) $"gefragt, {card.AccountId}"
                let withdrawn = questionOutcome card.Id (Some (toLena card.Id)) None
                let restored, _ = send (QuestionUndone (undoLenaAsked card.Id, Ok withdrawn)) flagged
                Expect.equal restored.QuestionCounts (countsOf [ lenaUser.Id, 2 ]) $"zurückgenommen, {card.AccountId}"
        }

        // Bug (Review zu ledger-k4d2r): die Vorgängerin von `applyQuestionBatch` zog jede Buchung der Antwort ab, auch die eines anderen Kontos.
        // Die Antwort kennt nur Ids: nicht geladene zählt der Server neu.
        test "Rückgängig einer Sammel-Rückfrage vom Depot lässt die Zahl in „Alle im Budget“ stehen und fragt sie neu ab" {
            let undo (ids: Guid list) (model: Model) =
                let changed = ids |> List.map (fun id -> batchChange (questionOutcome id (Some (toLena id)) None))
                send (QuestionBatchUndone (Ok { Changed = changed; UnchangedCount = 0; FailedCount = 0; HeldCount = 0 })) model
            let row = let entry = entryOn giro in { entry with OpenQuestion = Some (toLena entry.Id) }
            let all = { shown AllAccounts with Entries = Success [ row ]; QuestionCounts = countsOf [ lenaUser.Id, 3 ] }
            let elsewhere, sent = undo [ Guid.NewGuid(); Guid.NewGuid() ] all
            Expect.equal elsewhere.QuestionCounts (countsOf [ lenaUser.Id, 3 ]) "nicht geladen: bleibt bis zur Antwort"
            Expect.contains sent RunRefreshTotals "neu abgefragt"
            let loaded, sent = undo [ row.Id ] all
            Expect.equal loaded.QuestionCounts (countsOf [ lenaUser.Id, 2 ]) "geladen: zählt sofort"
            Expect.isFalse (List.contains RunRefreshTotals sent) "ohne Abfrage"
        }

        test "Eine nicht geladene Gegenbuchung lädt die Liste einmal nach, gleich ob ihr Konto im Budget steht, ohne eigene Summenabfrage" {
            for target in [ depot; giro; Guid.NewGuid() ] do
                let entry = { entryOn giro with IsTransfer = true; TransferAccountId = Some (LedgerAccountId target) }
                let outcome =
                    { PreviousAmount = eur -12.50m; CurrentAmount = eur -20m; AmountChange = AmountChanged
                      CounterpartEntryId = Some (Guid.NewGuid()) }
                let _, sent = send (AmountSet (entry.Id, Ok outcome)) { shown AllAccounts with Entries = Success [ entry ] }
                Expect.equal
                    (sent |> List.filter (fun m -> m = RefreshEntries || m = RunRefreshTotals))
                    [ RefreshEntries ]
                    $"Gegenkonto {target}"
        }

        // Regression: `rowMatchesFilters` hielt eine Buchung außerhalb für einen Treffer von „Ohne Kategorie“.
        test "„Ohne Kategorie“ passt nie zu einer Buchung außerhalb, zu einer im Budget weiter" {
            let filters = { noFilters with WithoutCategory = true }
            Expect.isFalse (rowMatchesFilters isOnBudget filters (entryOn depot)) "außerhalb"
            Expect.isTrue (rowMatchesFilters isOnBudget filters (entryOn giro)) "im Budget"
            Expect.isTrue (rowMatchesFilters isOnBudget noFilters (entryOn depot)) "ohne den Filter passt sie"
        }

        test "Der Sprung zu einer Buchung außerhalb wechselt aus „Alle im Budget“ auf ihr Konto und lädt Liste und Summen" {
            let target = entryOn depot
            let all = { shown AllAccounts with PendingRouteEntry = Some target.Id; MonthFlow = Success { Inflow = eur 1m; Outflow = eur 0m } }
            let model, sent = send (RouteEntryLoaded (target.Id, Ok (Some target))) all
            Expect.equal model.SelectedFilter (Some (OneAccount depot)) "ihr Konto"
            Expect.equal (model.DetailFor |> Option.map (fun e -> e.Id)) (Some target.Id) "das Detail steht"
            Expect.contains sent (RunLoadEntriesPage 0) "Liste"
            Expect.isTrue (List.exists isMonthFlowLoad sent) "Monatssummen"
            Expect.equal model.MonthFlow Loading "nicht die Summen der alten Sicht"
        }

        test "Der Sprung zu einer Buchung im Budget lässt „Alle im Budget“ und die Summen stehen" {
            let target = entryOn giro
            let all = { shown AllAccounts with PendingRouteEntry = Some target.Id }
            let model, sent = send (RouteEntryLoaded (target.Id, Ok (Some target))) all
            Expect.equal model.SelectedFilter (Some AllAccounts) "bleibt"
            Expect.isFalse (List.exists isMonthFlowLoad sent) "kein Nachladen"
        }

        test "Kommt die Buchung des Sprungs vor den Konten, wechselt die Sicht mit den Konten auf ihr Konto" {
            let target = entryOn depot
            let started, _ = startAccountsLoad { shown AllAccounts with PendingRouteEntry = Some target.Id }
            let jumped, _ = send (RouteEntryLoaded (target.Id, Ok (Some target))) started
            let model, _ = send (AccountsLoaded (started.AccountsGeneration, Ok accountsView)) jumped
            Expect.equal model.SelectedFilter (Some (OneAccount depot)) "ihr Konto"
            Expect.equal (model.DetailFor |> Option.map (fun e -> e.Id)) (Some target.Id) "das Detail steht"
        }

        test "Die leere Liste nennt in „Alle im Budget“ die Konten im Budget, außerhalb verspricht sie keine Kategorie" {
            let scope filter = accountScopeText accountViews (Some filter)
            Expect.equal (allReviewedText (scope AllAccounts)) "In allen Konten im Budget steht nichts mehr zu prüfen." "geprüft"
            Expect.equal
                (allCategorizedText (scope AllAccounts))
                "In allen Konten im Budget hat jede Buchung eine Kategorie."
                "kategorisiert"
            Expect.equal (allCategorizedText (scope (OneAccount giro))) "In Girokonto hat jede Buchung eine Kategorie." "ein Konto im Budget"
            Expect.equal
                (nothingToCategorizeText (scope (OneAccount depot)))
                "Depot erfunden steht außerhalb des Budgets, dort hat keine Buchung eine Kategorie."
                "ein Konto außerhalb"
        }

        test "„Ohne Kategorie“ ohne Treffer ist im Budget erledigt, am Konto außerhalb leer mit „Filter löschen“" {
            let kindOf filter = emptyListKind isOnBudget (Some filter) false { noFilters with WithoutCategory = true }
            Expect.equal (kindOf AllAccounts) EmptyListKind.AllCategorized "„Alle im Budget“"
            Expect.equal (kindOf (OneAccount giro)) EmptyListKind.AllCategorized "ein Konto im Budget"
            Expect.equal (kindOf (OneAccount depot)) EmptyListKind.NothingToCategorize "ein Konto außerhalb"
            Expect.equal (emptyListAction (kindOf (OneAccount depot))) (Some EmptyListAction.ClearFilters) "Filter löschen"
            Expect.isNone (emptyListAction (kindOf (OneAccount giro))) "erledigt: ohne Aktion"
            let atDepot = emptyListKind isOnBudget (Some (OneAccount depot))
            Expect.equal (atDepot true noFilters) EmptyListKind.AllReviewed "nur „Zu prüfen“"
            Expect.equal (atDepot false noFilters) EmptyListKind.NoEntries "ohne Filter"
        }
    ]
