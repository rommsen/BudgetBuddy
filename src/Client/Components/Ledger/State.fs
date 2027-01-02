/// Der Reduzierer der Kassenbuch-Seite (ledger-q5w9c, seitenweise Liste und
/// Kontostaende-Leiste ledger-b1xwe).
///
/// Alle Zustandsaenderungen laufen durch `update`, alle Seiteneffekte durch `Cmd`.
/// Die Seite blockiert nie hinter dem Spiegel: waehrend eines Laufs bleibt die
/// vorhandene Liste stehen und wird erst danach neu geladen (ADR 0014).
module Components.Ledger.State

open System
open Elmish
open Shared.Domain
open Components.Ledger.Types
open Types
open Client

module DateField = Client.DesignSystem.DateField
module ListKeys = Client.DesignSystem.ListKeys

type private FieldProblem = Client.DesignSystem.ErrorDisplay.FieldProblem

// ============================================
// Gemerkte Konto-Wahl (ledger-ybmqc)
// ============================================

/// Der Schlüssel im Gerätespeicher (`localStorage`).
let accountChoiceStorageKey = "ledger.selectedAccountFilter"

/// Der Speicherwert einer Sicht: "all" oder "account:<Id>".
let encodeAccountFilter (filter: AccountFilter) : string =
    match filter with
    | AllAccounts -> "all"
    | OneAccount id -> $"account:{id}"

/// Liest einen Speicherwert zurück; Unbekanntes und Kaputtes ergibt `None`.
let decodeAccountFilter (value: string) : AccountFilter option =
    if isNull value then None
    elif value = "all" then Some AllAccounts
    elif value.StartsWith "account:" then
        match Guid.TryParse(value.Substring "account:".Length) with
        | true, id -> Some (OneAccount id)
        | _ -> None
    else None

/// Die Sicht beim Öffnen: die laufende Wahl, sonst die gemerkte (nur wenn das Konto noch
/// existiert), sonst das YNAB-Standardkonto vom Server.
let resolveInitialFilter
    (current: AccountFilter option)
    (remembered: AccountFilter option)
    (accounts: LedgerAccountsView)
    : AccountFilter option =
    let exists id = accounts.Accounts |> List.exists (fun a -> a.Id = id)
    let usable choice =
        match choice with
        | Some AllAccounts -> Some AllAccounts
        | Some (OneAccount id) when exists id -> Some (OneAccount id)
        | _ -> None
    match usable current with
    | Some f -> Some f
    | None ->
        match usable remembered with
        | Some f -> Some f
        | None -> accounts.DefaultAccountId |> Option.map OneAccount

// ============================================
// Bankvergleich (ledger-j7ke3, ADR 0114 Punkt 5)
// ============================================

/// Weicht der Kontostand ab? Ja, sobald die Differenz auf den Cent gerundet nicht 0,00 € ist.
let differs (comparison: BankComparisonView) : bool =
    roundHalfUp (comparison.Difference.Amount * 100m) <> 0m

/// Die Ids der Wertpapierkonten unter den geladenen Konten (ledger-qj7tk); ohne geladene Konten keine.
let securitiesAccountIds (accounts: RemoteData<LedgerAccountsView>) : Set<Guid> =
    match accounts with
    | Success view ->
        view.Accounts
        |> List.filter (fun a -> a.Kind = LedgerSecuritiesAccount)
        |> List.map (fun a -> a.Id)
        |> Set.ofList
    | NotAsked | Loading | Failure _ -> Set.empty

/// Die Konten, deren Stand von der Bank abweicht (Seitenleiste am PC: „weicht ab“ unter dem Namen). Ohne geladenen
/// Vergleich keine. Ein Wertpapierkonto (`securities`) weicht nie ab (ledger-qj7tk): Papiere mit Marke „neu“ zählen im
/// Bankstand, nicht in der Bewertung, und zwischen zwei Bewertungen bewegt sich der Kurs. Dort stehen nur „neues
/// Papier“ und „nicht zugeordnet“ (`depotHint`).
let deviatingAccountIds (securities: Set<Guid>) (comparisons: RemoteData<BankComparisonView list>) : Set<Guid> =
    match comparisons with
    | Success loaded ->
        loaded
        |> List.filter (fun c -> differs c && not (securities.Contains c.AccountId))
        |> List.map (fun c -> c.AccountId)
        |> Set.ofList
    | _ -> Set.empty

/// Der Hinweis eines Wertpapierkontos aus seiner Depot-Ansicht (ledger-qj7tk): „neues Papier“, solange eine Position
/// die Marke „neu“ trägt (nur im Auffangkonto), sonst „nicht zugeordnet“, solange ein Kauf oder Verkauf nicht
/// zugeordnet ist (nur im Budget). Hat ein Konto beides, gewinnt „neues Papier“.
let depotHint (view: DepotAccountView) : string option =
    if view.Positions |> List.exists (fun p -> p.IsNew) then Some "neues Papier"
    elif view.UnassignedTrade.IsSome then Some "nicht zugeordnet"
    else None

/// Der nicht zugeordnete Kauf oder Verkauf, den die Oberfläche zeigt: nur bei einem Konto im Budget. Ins Direkt-Depot
/// (außerhalb) kommen Käufe und Verkäufe nie als Übertrag, dort gibt es weder Abweichung noch Hinweis (ledger-qj7tk).
/// Gemeinsame Schutzbedingung für Kopf, Hinweis über den Positionen und Übersicht im Panel. Rein.
let budgetUnassignedTrade (view: DepotAccountView) : DepotUnassignedTradeView option =
    if view.OnBudget then view.UnassignedTrade else None

/// Die Hinweise aller geladenen Depot-Ansichten je Konto. Eine Sicht, die lädt oder scheiterte, trägt keinen.
let depotHints (views: Map<Guid, RemoteData<DepotAccountView>>) : Map<Guid, string> =
    views
    |> Map.toList
    |> List.choose (fun (id, view) ->
        match view with
        | Success loaded -> depotHint loaded |> Option.map (fun hint -> id, hint)
        | NotAsked | Loading | Failure _ -> None)
    |> Map.ofList

/// Die Depot-Ansichten der Wertpapierkonten `securities` laden (ledger-qj7tk). Ohne ein solches Konto passiert nichts.
/// Eine geladene Sicht bleibt bis zur Antwort stehen: kein Sprung in Kopf, Panel und Hinweisen.
let startDepotViews (securities: Set<Guid>) (model: Model) : Model * Cmd<Msg> =
    match Set.toList securities with
    | [] -> model, Cmd.none
    | ids ->
        let generation = model.DepotViewsGeneration + 1
        let loadOne (id: Guid) =
            async {
                try
                    let! result = Retry.reading Api.ledger.getDepotAccountView id
                    return id, result
                with ex ->
                    return id, Error (Retry.failureText ex)
            }
        let cmd =
            Cmd.OfAsync.either
                (fun () -> ids |> List.map loadOne |> Async.Parallel)
                ()
                (fun results -> DepotViewsLoaded (generation, List.ofArray results))
                (fun ex ->
                    let reason = Retry.failureText ex
                    DepotViewsLoaded (generation, ids |> List.map (fun id -> id, Error reason)))
        let views =
            ids
            |> List.fold
                (fun (acc: Map<Guid, RemoteData<DepotAccountView>>) id ->
                    match acc.TryFind id with
                    | Some (Success _) -> acc
                    | _ -> acc.Add(id, Loading))
                model.DepotViews
        { model with DepotViews = views; DepotViewsGeneration = generation }, cmd

/// Der Hinweis unter einem Konto (Seitenleiste, Kontowahl, Übersicht über `accountHint`): bei einem Wertpapierkonto der
/// Hinweis seiner Depot-Ansicht (`depotHints`), sonst „weicht ab“, wenn sein Stand nicht zur Bank passt. „Alle im Budget“
/// trägt nie einen.
let sidebarAccountHint (deviating: Set<Guid>) (hints: Map<Guid, string>) (filter: AccountFilter) : string option =
    match filter with
    | OneAccount id ->
        match hints.TryFind id with
        | Some hint -> Some hint
        | None when deviating.Contains id -> Some "weicht ab"
        | None -> None
    | AllAccounts -> None

/// Die Depot-Ansicht des gewählten Kontos, wenn sie geladen ist (ledger-qj7tk). „Alle im Budget“ und ein Konto ohne
/// Depot: `None`.
let selectedDepotView (model: Model) : DepotAccountView option =
    match model.SelectedFilter with
    | Some (OneAccount id) ->
        match model.DepotViews.TryFind id with
        | Some (Success view) -> Some view
        | _ -> None
    | Some AllAccounts
    | None -> None

/// Ist das gewählte Konto ein Wertpapierkonto? Dann gibt es den Tab „Positionen“ (ledger-qj7tk).
let selectedIsSecurities (model: Model) : bool =
    match model.SelectedFilter with
    | Some (OneAccount id) ->
        match model.Accounts with
        | Success view -> view.Accounts |> List.exists (fun a -> a.Id = id && a.Kind = LedgerSecuritiesAccount)
        | NotAsked | Loading | Failure _ -> false
    | Some AllAccounts
    | None -> false

/// Bietet der Kopf „Regeln“ an? Nicht bei einem Wertpapierkonto (categorization-eap1c). Solange die Art des Kontos offen
/// ist (Konten laden oder kamen nicht), auch nicht: der Knopf stünde sonst kurz an einem Depot. Vor der ersten Wahl gilt
/// die gemerkte Sicht, die `AccountsLoaded` gleich auflöst.
let offersRules (model: Model) : bool =
    match model.SelectedFilter |> Option.orElse model.RememberedFilter with
    | Some AllAccounts -> true
    | filter -> RemoteData.isSuccess model.Accounts && not (selectedIsSecurities { model with SelectedFilter = filter })

/// Die Konten, die „weicht ab“ tragen, aus den geladenen Konten und dem Bankvergleich des Modells, für die
/// Übersicht im Panel. Ein Wertpapierkonto ist nie darin (`deviatingAccountIds`).
let deviatingIds (model: Model) : Set<Guid> =
    deviatingAccountIds (securitiesAccountIds model.Accounts) model.BankComparison

/// Der Hinweis je Konto, dieselbe Quelle für Seitenleiste, Kontowahl und Übersicht (ledger-t0na2). `accounts` sind die
/// Konten, die der Ort zeigt: Seitenleiste und Übersicht haben eigene, auch bevor das Kassenbuch offen war. Sie sagen,
/// welches Konto ein Wertpapierkonto ist und deshalb nie „weicht ab“ trägt. Einmal vor den Zeilen bilden.
let accountHint (accounts: RemoteData<LedgerAccountsView>) (ledger: Model) : AccountFilter -> string option =
    sidebarAccountHint
        (deviatingAccountIds (securitiesAccountIds accounts) ledger.BankComparison)
        (depotHints ledger.DepotViews)

/// Steht der Tab „Positionen“ offen? Nur bei einem gewählten Wertpapierkonto.
let positionsOpen (model: Model) : bool = model.PositionsShown && selectedIsSecurities model

/// Die Position unter dem Tastencursor (§7.8): die mit ↑↓ markierte, sonst die im Panel offene.
let positionCursor (model: Model) : string option = model.FocusedPosition |> Option.orElse model.SelectedPosition

/// Was die Liste der Positionen kann (§7.8): keine Mehrfachauswahl, keine Tabs im Panel, keine Suche.
let positionListTraits : ListKeys.Traits = { MultiSelect = false; Tabs = false; Search = false; TypeToSearch = false }

/// Die Tasten am PC im Tab „Positionen“ (§7.8, ledger-qj7tk) über die gemeinsame Regel `ListKeys.actionFor`: ↓ ohne
/// Markierung wählt die erste, ↑ die letzte Position, danach die nächste bzw. vorige; Enter öffnet die markierte (das
/// Detail, bei Marke „neu“ „Neues Papier im Depot“), außer ein Knopf oder Link hat den Fokus; Esc schließt das Detail.
/// Liegt „Neues Papier im Depot“, „Neue Buchung“, ein Popover oder die Kontowahl darüber, gehören die Tasten ihr. Mit
/// Alt, Strg oder Cmd (`command`) und nach `defaultPrevented` (`handled`) reagiert die Liste nicht. Rein.
let positionKeyFor
    (model: Model)
    (tagName: string)
    (isContentEditable: bool)
    (command: bool)
    (shift: bool)
    (handled: bool)
    (key: string)
    : Msg option =
    match selectedDepotView model with
    | None -> None
    | Some view ->
        let positions = view.Positions
        let cursor = positionCursor model |> Option.bind (fun isin -> positions |> List.tryFindIndex (fun p -> p.Isin = isin))
        let layerOpen = model.Classify.IsSome || model.Capture.IsSome || model.OpenPopover.IsSome || model.AccountSheetOpen
        let focus = if isTypingTarget tagName isContentEditable then ListKeys.InTextField else ListKeys.Elsewhere
        if key = "Enter" then
            if handled || layerOpen || command || shift || focus <> ListKeys.Elsewhere || isActivatable tagName then None
            else cursor |> Option.bind (fun i -> List.tryItem i positions) |> Option.map PositionClicked
        else
            let action =
                ListKeys.actionFor
                    positionListTraits
                    { Key = key
                      Focus = focus
                      Command = command
                      Shift = shift
                      Handled = handled
                      LayerOpen = layerOpen
                      RowSelected = cursor.IsSome
                      PanelOpen = model.SelectedPosition.IsSome
                      SelectionActive = false }
            let markAt (index: int) = List.tryItem index positions |> Option.map (fun p -> PositionMarkedByKey p.Isin)
            match action, cursor with
            | ListKeys.FirstRow, _ -> markAt 0
            | ListKeys.LastRow, _ -> markAt (positions.Length - 1)
            | ListKeys.StepRow ListKeys.Forward, Some i -> markAt (min (positions.Length - 1) (i + 1))
            | ListKeys.StepRow ListKeys.Backward, Some i -> markAt (max 0 (i - 1))
            | ListKeys.ClosePanel, _ -> Some ClosePosition
            | _ -> None

/// Liest die gemerkte Sicht; ohne Speicher (privater Modus, .NET-Tests) `None`.
let private readRememberedFilter () : AccountFilter option =
    try
        decodeAccountFilter (Browser.Dom.window.localStorage.getItem accountChoiceStorageKey)
    with _ -> None

/// Schreibt die Wahl in den Gerätespeicher; schlägt der Speicher fehl, gilt der heutige Weg.
let private writeRememberedFilter (filter: AccountFilter) : unit =
    try
        Browser.Dom.window.localStorage.setItem (accountChoiceStorageKey, encodeAccountFilter filter)
    with _ -> ()

/// Wie viele Abrufläufe die Übersicht im Panel liest (ledger-rd7gb): genug, um auch nach einigen gescheiterten Läufen
/// je Bank den letzten Erfolg zu finden. 50 ist die Obergrenze von `getSyncHistory`.
let syncHistoryCount = 50

let private accountIdOf (filter: AccountFilter) : Guid option =
    match filter with
    | AllAccounts -> None
    | OneAccount id -> Some id

/// Der Umfang einer Anfrage zum Konto-Filter (ledger-k4d2r): „Alle im Budget“ schickt „nur Konten im Budget“
/// ausdrücklich mit, bei einem gewählten Konto, auch außerhalb, sagt das Konto alles. Rein.
let accountScopeOf (filter: AccountFilter) : LedgerAccountScope =
    match filter with
    | AllAccounts -> OnlyBudgetAccounts
    | OneAccount _ -> EveryAccount

/// Gehört ein Konto in die gewählte Sicht (ledger-k4d2r)? Bei einem gewählten Konto nur es selbst, in „Alle im Budget“
/// jedes Konto im Budget; ein unbekanntes zählt als im Budget (`accountOnBudget`). Rein.
let private accountInView (model: Model) : Guid -> bool =
    match model.SelectedFilter with
    | Some (OneAccount id) -> (=) id
    | Some AllAccounts
    | None -> accountOnBudget model.Accounts

/// Die Anfrage der Monatssummen (ledger-rd7gb): das gewählte Konto oder „Alle im Budget“ und der Monatserste des
/// Berliner Kalendertags `today`. Rein.
let monthFlowQuery (filter: AccountFilter) (today: DateTime) : LedgerMonthFlowQuery =
    { AccountId = accountIdOf filter
      Scope = accountScopeOf filter
      Month = Client.BerlinDate.monthKey today }

/// Startet `LoadMonthFlow` mit dem Berliner Kalendertag. Die Uhr liest der Effekt beim Ausführen, nicht `update`; der
/// Monat der Anfrage hängt so nur an der Nachricht (`LoadMonthFlow today`).
let loadMonthFlowCmd : Cmd<Msg> =
    Cmd.ofEffect (fun dispatch -> dispatch (LoadMonthFlow (Client.BerlinDate.today ())))

/// Die Monatssummen nach einer Wahl des Filters (Review ledger-rd7gb): bleibt das Konto dasselbe, steht der geladene
/// Stand bis zur Antwort; bei einem anderen Konto `Loading`, sonst stünden unter dem neuen Konto die Summen des alten.
let monthFlowAfterSelect (filter: AccountFilter) (model: Model) : RemoteData<LedgerMonthFlow> =
    if model.SelectedFilter = Some filter then model.MonthFlow else Loading

/// Die Wahl eines Filters von einer anderen Seite aus: die Monatssummen wie nach `SelectFilter`. Geladen wird erst beim
/// Betreten des Kassenbuchs, deshalb verfällt hier die noch laufende Antwort zum alten Konto (ledger-etfe2).
let private selectBeforeEntering (filter: AccountFilter) (model: Model) : Model =
    { model with
        SelectedFilter = Some filter
        RememberedFilter = Some filter
        MonthFlow = monthFlowAfterSelect filter model
        MonthFlowGeneration = model.MonthFlowGeneration + 1 }

/// Ein frisches, leeres Kassenbuch. Geladen wird beim Betreten der Seite
/// (`UrlChanged` im Haupt-State), nicht beim Start der App: das Kassenbuch soll
/// keine Abfrage ausloesen, solange niemand hineinschaut.
let init () : Model * Cmd<Msg> =
    let model = {
        Accounts = NotAsked
        Balances = NotAsked
        AccountsGeneration = 0
        BalancesGeneration = 0
        BankComparison = NotAsked
        BankComparisonGeneration = 0
        MonthFlow = NotAsked
        MonthFlowGeneration = 0
        SyncHistory = NotAsked
        SyncHistoryGeneration = 0
        BalancesRefreshError = None
        SelectedFilter = None
        RememberedFilter = readRememberedFilter ()
        AccountSheetOpen = false
        Entries = NotAsked
        NextPage = 0
        LocallyRemoved = 0
        TotalCount = 0
        TotalAmount = { Amount = 0m; Currency = "EUR" }
        HasMoreEntries = false
        IncludeDeleted = false
        DeletedCount = 0
        OnlyNeedsReview = false
        Sort = LedgerSort.defaultSort
        SortSheetOpen = false
        NeedsReviewCount = 0
        PendingRouteEntry = None
        DetailFor = None
        DetailForm = DetailSheet
        MemoEdit = None
        MemoRows = Map.empty
        AmountEdit = None
        AmountRows = Map.empty
        PayeeEdit = None
        PayeeRows = Map.empty
        PayeeChoices = NotAsked
        PayeeChoicesGeneration = 0
        PayeeChoicesScope = EveryAccount
        ListInteraction = TableRows
        KeyHintsExpanded = false
        History = NotAsked
        HistoryGeneration = 0
        HistoryOpenFor = None
        BookingsScroll = None
        Categories = NotAsked
        EntriesLoadedAt = None
        CategoriesLoadedAt = None
        CategoriesFetch = CategoriesIdle
        CategoriesGeneration = 0
        CategoriesAwaitSettings = false
        Filters = noFilters
        OpenPopover = None
        CategoryDraft = Set.empty
        CategorySearch = ""
        RecentCategories = readRecentCategories ()
        DateDraft = emptyDateRange
        DateDraftFromInvalid = false
        DateDraftToInvalid = false
        SearchDraft = ""
        SearchVersion = 0
        FilterSheetOpen = false
        AmountMinDraft = ""
        AmountMaxDraft = ""
        AmountVersion = 0
        ReviewMarkRows = Map.empty
        SwipedAway = Map.empty
        Selection = NoSelection
        PickedRows = Map.empty
        SelectionAnchor = None
        SelectionMode = false
        BatchCategoryPickerOpen = false
        BatchRunning = None
        FocusedRow = None
        CategoryPickerFor = None
        SplitEditor = None
        QuickAddAccount = NotAsked
        TransferTargets = NotAsked
        TransferTargetsGeneration = 0
        Capture = None
        CaptureQuestion = None
        DiscardingCaptured = Set.empty
        DeletingEntries = Set.empty
        RestoringEntries = Set.empty
        DeletedRow = None
        DeleteFailure = None
        CategorySuggestions = []
        CategoryRows = Map.empty
        Users = noQuestionUsers
        ExpectedPayees = None
        QuestionRows = Map.empty
        AskMenu = None
        QuestionCounts = Map.empty
        WithoutCategoryCount = 0
        CategoryCard = None
        CategoryCardVersion = 0
        RuleOffer = None
        RuleChoices = Map.empty
        DetailNote = None
        DetailNoteVersion = 0
        FilteredOut = Set.empty
        OrderStale = false
        EntriesGeneration = 0
        RefreshGeneration = 0
        BrokenCalls = 0
        UnclearSince = Map.empty
        BatchUnclearSince = None
        ListReadSeen = 0
        UnclearFeedback = None
        TotalsGeneration = 0
        TotalsPending = false
        ListActivity = ListIdle
        Review = None
        ReviewGeneration = 0
        RestoringDuplicates = Set.empty
        DepotViews = Map.empty
        DepotViewsGeneration = 0
        PositionsShown = false
        SelectedPosition = None
        FocusedPosition = None
        Classify = None
        ClassifyRequests = 0
    }
    model, Cmd.none

/// Der Zustand einer frisch angestossenen Buchungsliste: Seite 0, nichts geladen.
/// Grundlage von `rebuildEntries` (Neuaufbau) und den Vorbelegungen ohne eigene Abfrage. Eine neue
/// Liste ist ein neuer Treffer: die Auswahl bezog sich auf den alten und endet mit ihm
/// (Konto-, Filter- und Chipwechsel laufen alle hierdurch, ledger-r1d2f).
let private resetEntries (model: Model) : Model = {
    model with
        Entries = Loading
        NextPage = 0
        LocallyRemoved = 0
        TotalCount = 0
        TotalAmount = { model.TotalAmount with Amount = 0m }
        HasMoreEntries = false
        SwipedAway = Map.empty
        Selection = NoSelection
        SelectionAnchor = None
        SelectionMode = false
        // Die Zeile am Platz einer gelöschten Buchung gehört zur alten Liste (ledger-k68sd).
        DeletedRow = None
        // Eine neu aufgesetzte Liste kennt weder ausgegraute Zeilen noch eine veraltete
        // Reihenfolge (ledger-sfab0).
        FilteredOut = Set.empty
        OrderStale = false
        // Laufende Abfragen der alten Liste verlieren hier ihre Gültigkeit (infrastructure-r3tw7).
        // Die Antwort der neuen Liste läuft unabhängig davon.
        EntriesGeneration = model.EntriesGeneration + 1
        // Eine offene Summenabfrage gehört zur alten Liste; die neue bringt Treffer und Summe mit ihrer ersten Seite.
        TotalsPending = false
        // „Weitere laden“ und ein laufendes oder wartendes Nachladen gehören zur alten Liste (ledger-ct3cx).
        ListActivity = ListIdle
        ListReadSeen = model.BrokenCalls
}

/// Die Antwort von „Weitere laden“ beendet es; ein Nachladen im Hintergrund läuft weiter.
let private afterPage (activity: ListActivity) : ListActivity =
    match activity with
    | LoadingMorePage | LoadingMoreThenRefresh -> ListIdle
    | ListIdle | Refreshing _ -> activity

/// Lädt die Liste still nach. Steht die Leiste „Neu laden“, spränge sie dabei um: dann nur Trefferzahl und Summe
/// (ADR 0055 Punkt 9). Nach dem Abbruch einer Sammelaktion lädt sie trotzdem, nur sie zeigt, was ankam (ledger-v8ejy).
let private refreshUnlessStale (model: Model) : Cmd<Msg> =
    Cmd.ofMsg (if model.OrderStale && model.BatchUnclearSince.IsNone then RunRefreshTotals else RefreshEntries)

/// Wartete ein Nachladen auf die Seite, startet es jetzt (ledger-ct3cx).
let private refreshAfterPage (model: Model) : Cmd<Msg> =
    match model.ListActivity with
    | LoadingMoreThenRefresh -> refreshUnlessStale model
    | ListIdle | LoadingMorePage | Refreshing _ -> Cmd.none

/// Neuaufbau der Liste (ledger-ct3cx): Seite 0, Auswahl leer, Skeleton, genau eine Abfrage der
/// Seite 0. Nur bei geänderter Abfrage (Konto, Filter, Chip, Sortierung, „Gelöschte zeigen“), ohne
/// geladene Liste und beim Betreten der Seite; sonst lädt die Liste im Hintergrund nach.
let private rebuildEntries (model: Model) : Model * Cmd<Msg> =
    resetEntries model, Cmd.ofMsg (RunLoadEntriesPage 0)

/// `rebuildEntries` als Ergebnis eines `update`-Zweigs ohne Nachricht nach außen.
let private rebuildWith (model: Model) : Model * Cmd<Msg> * ExternalMsg =
    let rebuilt, cmd = rebuildEntries model
    rebuilt, cmd, NoOp

/// Die Startrichtung beim Wechsel auf ein anderes Sortierfeld (ADR 0051 Punkt 9): Datum
/// absteigend (neueste zuerst), Betrag aufsteigend (kleinster Wert zuerst, also die größte
/// Ausgabe oben), Payee, Kategorie und Konto aufsteigend.
let sortStartDirection (field: LedgerSortField) : LedgerSortDirection =
    match field with
    | SortByDate -> SortDesc
    | SortByAmount
    | SortByPayee
    | SortByCategory
    | SortByAccount -> SortAsc

/// Die Sortierung nach einem Klick auf den Kopf `field`: das aktive Feld dreht die
/// Richtung, ein anderes beginnt mit seiner Startrichtung.
let nextSort (current: LedgerSort) (field: LedgerSortField) : LedgerSort =
    if current.Field = field then
        { current with Direction = (match current.Direction with SortAsc -> SortDesc | SortDesc -> SortAsc) }
    else
        { Field = field; Direction = sortStartDirection field }

/// Die Zeilen des Sortier-Sheets am Handy (ledger-skpcx): je Feld zwei Richtungen in fester
/// Reihenfolge, Konto nur in der Gesamtsicht.
let sortOptions (showAccount: bool) : (LedgerSort * string) list =
    let option field direction label = { Field = field; Direction = direction }, label
    [ option SortByDate SortDesc "Neueste zuerst"
      option SortByDate SortAsc "Älteste zuerst"
      option SortByAmount SortAsc "Größte Ausgabe zuerst"
      option SortByAmount SortDesc "Größte Einnahme zuerst"
      option SortByPayee SortAsc "A bis Z"
      option SortByPayee SortDesc "Z bis A"
      option SortByCategory SortAsc "A bis Z"
      option SortByCategory SortDesc "Z bis A"
      if showAccount then
          option SortByAccount SortAsc "A bis Z"
          option SortByAccount SortDesc "Z bis A" ]

/// Der Gruppenkopf einer Sortierung im Sheet.
let sortFieldName (field: LedgerSortField) : string =
    match field with
    | SortByDate -> "Datum"
    | SortByAmount -> "Betrag"
    | SortByPayee -> "Payee"
    | SortByCategory -> "Kategorie"
    | SortByAccount -> "Konto"

/// Der Text des Sortier-Chips: Feldname und Pfeil ("Datum ↓" absteigend, "Betrag ↑" aufsteigend).
let sortChipLabel (sort: LedgerSort) : string =
    let arrow = match sort.Direction with SortAsc -> "↑" | SortDesc -> "↓"
    $"{sortFieldName sort.Field} {arrow}"

/// Der Sortier-Chip ist aktiv gefärbt, wenn die wirksame Sortierung vom Standard abweicht.
let sortChipActive (sort: LedgerSort) : bool = sort <> LedgerSort.defaultSort

/// Die wirksame Sortierung (ADR 0051 Punkt 9): die Spalte "Konto" gibt es nur in der
/// Gesamtsicht. Ist `SortByAccount` gewählt und ein einzelnes Konto aktiv, gilt
/// `LedgerSort.defaultSort`; das Modell behält die Wahl für die Rückkehr in die Gesamtsicht.
let effectiveSort (model: Model) : LedgerSort =
    match model.Sort.Field, model.SelectedFilter with
    | SortByAccount, Some (OneAccount _) -> LedgerSort.defaultSort
    | _ -> model.Sort

/// Die Sortierung in Worten für die Zeile „Sortieren“ im Filter-Sheet und den Chip (ledger-d9z3n):
/// Feld und Richtung wie im Sortier-Sheet, etwa „Datum, neueste zuerst“ oder „Payee, A bis Z“.
let sortValueText (sort: LedgerSort) : string =
    let label =
        sortOptions true
        |> List.tryFind (fun (option, _) -> option = sort)
        |> Option.map snd
        |> Option.defaultValue ""
    // „Neueste zuerst“ wird klein, „A bis Z“ bleibt, wie es ist.
    let lowered =
        if label.Length > 1 && label.[1] <> ' ' then string (Char.ToLowerInvariant label.[0]) + label.Substring 1
        else label
    $"{sortFieldName sort.Field}, {lowered}"

/// Der Suchtext als Filter: getrimmt, leer heißt keine Suche (ledger-d9z3n).
let searchOfText (text: string) : string option =
    let trimmed = if isNull text then "" else text.Trim()
    if trimmed = "" then None else Some trimmed

/// Die gesetzten Filter als Chips unter Suche und Filter-Knopf (ledger-d9z3n). Kategorienamen kommen
/// aus den geladenen Kategorien in ihrer Reihenfolge; eine Sortierung zählt nur, wenn die wirksame
/// vom Standard abweicht.
let activeFilters (model: Model) : (ActiveFilter * string) list =
    let categories = model.Categories |> RemoteData.toOption |> Option.defaultValue []
    let names = selectedCategoryNames categories model.Filters.CategoryIds
    let sort = effectiveSort model
    let sortLabel = if sort <> LedgerSort.defaultSort then Some (sortValueText sort) else None
    activeFilterChips model.Users model.OnlyNeedsReview model.IncludeDeleted sortLabel names model.Filters

/// Was das „×“ eines Chips schickt: genau dieser Filter fällt weg, die übrigen bleiben.
let removeActiveFilterMsg (filter: ActiveFilter) : Msg =
    match filter with
    | ActiveFilter.NeedsReview -> ToggleOnlyNeedsReview
    | ActiveFilter.Question asked -> ToggleQuestionFilter asked
    | ActiveFilter.WithoutCategory -> ToggleWithoutCategory
    | ActiveFilter.Category -> RemoveCategoryFilter
    | ActiveFilter.Date -> RemoveDateFilter
    | ActiveFilter.Amount -> RemoveAmountFilter
    | ActiveFilter.Direction -> SetAmountDirection AllDirections
    | ActiveFilter.Sort -> SetSortExactly LedgerSort.defaultSort
    | ActiveFilter.WithDeleted -> ToggleIncludeDeleted

/// „Filter löschen“ am Chip und im Filter-Sheet (ledger-d9z3n): alle Filter fallen weg, auch „Zu prüfen“,
/// „An <Name>“, „Ohne Kategorie“, Sortierung, „Gelöschte zeigen“ und die Suche. Das Konto bleibt. Die
/// Versionen steigen, damit eine wartende Eingabe den Filter nicht zurückholt (ledger-ct3cx). Rein,
/// ohne Neuaufbau (den macht `update`).
let clearAllFilters (model: Model) : Model =
    { model with
        Filters = noFilters
        OnlyNeedsReview = false
        IncludeDeleted = false
        Sort = LedgerSort.defaultSort
        SearchDraft = ""
        SearchVersion = model.SearchVersion + 1
        AmountMinDraft = ""
        AmountMaxDraft = ""
        AmountVersion = model.AmountVersion + 1 }

/// Die Seitenanfrage an den Server zum Konto-Filter `filter`. Rein, damit der Versatz testbar ist. Die
/// Such-Filter (Kategorie/Zeitraum/Betrag, ledger-vgfw3) und die freie Suche (ledger-d9z3n)
/// sind Server-seitig da (ADR 0036). `LocallyRemoved` stammt aus dem Modell: jede Aktion, die Zeilen lokal
/// aus der Liste nimmt, zählt dort hoch, und die Anfrage gleicht den Versatz damit aus
/// (ledger-be1yh), sonst fehlt die Buchung an der Seitengrenze.
let buildPageQuery (model: Model) (filter: AccountFilter) (page: int) : LedgerEntryPageQuery = {
    AccountId = accountIdOf filter
    Scope = accountScopeOf filter
    Page = page
    PageSize = pageSize
    LocallyRemoved = model.LocallyRemoved
    IncludeDeleted = model.IncludeDeleted
    OnlyNeedsReview = model.OnlyNeedsReview
    QuestionFor = model.Filters.QuestionFor |> Option.map (fun (UserId id) -> id)
    WithoutCategory = model.Filters.WithoutCategory
    CategoryIds = model.Filters.CategoryIds |> Set.toList
    DateFrom = model.Filters.DateRange |> Option.bind (fun d -> d.From)
    DateTo = model.Filters.DateRange |> Option.bind (fun d -> d.To)
    Search = model.Filters.Search
    AmountMin = model.Filters.AmountMin
    AmountMax = model.Filters.AmountMax
    AmountDirection = model.Filters.AmountDirection
    Sort = effectiveSort model
}

/// Die Buchung aus der geladenen Liste, sonst die Momentaufnahme des offenen Details.
let private findEntry (model: Model) (entryId: Guid) : LedgerEntryView option =
    let loaded =
        match model.Entries with
        | Success entries -> entries |> List.tryFind (fun e -> e.Id = entryId)
        | _ -> None
    loaded |> Option.orElse (model.DetailFor |> Option.filter (fun d -> d.Id = entryId))

/// Ersetzt die Buchung in der geladenen Liste und im offenen Detail.
let private replaceEntry (updated: LedgerEntryView) (model: Model) : Model =
    let entries =
        match model.Entries with
        | Success list -> Success (list |> List.map (fun e -> if e.Id = updated.Id then updated else e))
        | other -> other
    let detail =
        match model.DetailFor with
        | Some d when d.Id = updated.Id -> Some updated
        | other -> other
    { model with Entries = entries; DetailFor = detail }

/// Fällt die geänderte Zeile aus dem aktiven Filter, bleibt sie ausgegraut stehen und zählt
/// für den Seitenversatz wie eine entfernte Zeile; Trefferzahl und Summe gehen sofort mit.
/// Macht eine Rücknahme sie wieder zum Treffer, kehrt alles um. `isOnBudget` ist `accountOnBudget`, über mehrere Zeilen
/// einmal vorher gebildet. Rein.
let private applyFilterEffect (isOnBudget: Guid -> bool) (updated: LedgerEntryView) (model: Model) : Model =
    let matches = rowMatchesFilters isOnBudget model.Filters updated
    let wasOut = model.FilteredOut.Contains updated.Id
    let amount = if updated.Removal.IsSome then 0m else updated.Amount.Amount
    let loadedCount (m: Model) =
        (match m.Entries with Success list -> List.length list | _ -> 0) - Set.count m.FilteredOut
    match matches, wasOut with
    | false, false ->
        // Eine ausgegraute Buchung trägt kein Häkchen: unter `Picked` verlässt sie die Auswahl, sonst träfe eine
        // Sammelaktion sie unsichtbar. Unter `AllExcept` gehört sie nicht mehr zum Treffer; eine Ausnahme bleibt
        // stehen, damit eine Rücknahme sie nicht wieder wählt (`selectionTotals` zählt sie nicht doppelt ab).
        let selection =
            match model.Selection with
            | Picked _ -> removeFromSelection updated.Id model.Selection
            | other -> other
        let m =
            { model with
                Selection = selection
                FilteredOut = Set.add updated.Id model.FilteredOut
                LocallyRemoved = model.LocallyRemoved + 1
                TotalCount = max 0 (model.TotalCount - 1)
                TotalAmount = { model.TotalAmount with Amount = model.TotalAmount.Amount - amount } }
        { m with HasMoreEntries = loadedCount m < m.TotalCount }
    | true, true ->
        let m =
            { model with
                FilteredOut = Set.remove updated.Id model.FilteredOut
                LocallyRemoved = max 0 (model.LocallyRemoved - 1)
                TotalCount = model.TotalCount + 1
                TotalAmount = { model.TotalAmount with Amount = model.TotalAmount.Amount + amount } }
        { m with HasMoreEntries = loadedCount m < m.TotalCount }
    | _ -> model

/// Ändert die Buchung den Schlüssel der aktiven Sortierung? Dann sortiert sie um: die Liste bleibt stehen und bietet
/// "Neu laden" an (ADR 0051 Punkt 7, ADR 0055 Punkt 9). Nach Kategorie zählen Kategorie, Aufteilung und Übertrag.
let private sortKeyChanged (field: LedgerSortField) (before: LedgerEntryView) (after: LedgerEntryView) : bool =
    match field with
    | SortByCategory ->
        before.CategoryId <> after.CategoryId
        || List.isEmpty before.Splits <> List.isEmpty after.Splits
        || before.IsTransfer <> after.IsTransfer
    | SortByAmount -> before.Amount.Amount <> after.Amount.Amount
    | SortByPayee -> before.Payee <> after.Payee
    // Ein Zielwechsel verschiebt die Gegenbuchung in ein anderes Konto (ledger-etfe2).
    | SortByAccount -> before.AccountId <> after.AccountId
    | SortByDate -> false

/// Was eine Einzeländerung an der Liste bewirkt hat (`applyEntryChange`).
type private EntryChange = {
    /// Der Zustand nach der Änderung.
    Changed: Model
    /// Stand die Buchung auf einer geladenen Seite? Nur dann gehen Treffer, Summe und Filter mit.
    Loaded: bool
    /// Hat die Änderung den Schlüssel der aktiven Sortierung verschoben (`OrderStale` ist dann gesetzt)?
    OrderChanged: bool
}

/// Der eine Weg jeder Einzeländerung an einer Buchung (ledger-mmh7k): Kategorie, Übertrag, Split, Rückfrage, Memo, Betrag,
/// Payee, Prüfvermerk, jedes Rückgängig und die Neuholung. `before` ist der Stand vor der Antwort (geladene Zeile,
/// sonst das Detail), `after` der neue. Ersetzt Zeile und Detail. Steht die Buchung auf einer geladenen Seite, bucht
/// die Summenzeile die Differenz aus neuem und altem Betrag (eine ausgegraute Zeile oder eine, die nicht mehr
/// zählt, trägt nichts bei), danach gilt der Filter neu (`applyFilterEffect` mit dem neuen Betrag: ausgegraut, Treffer, Summe,
/// `Picked`), und ein verschobener Sortierschlüssel setzt `OrderStale`. Eine Buchung, die nur im Detail steht, ändert
/// Treffer, Summe, `FilteredOut` und `LocallyRemoved` nie: sie war vielleicht nie im Treffer, und der Versatz der
/// nächsten Seite stimmte sonst nicht mehr. Rein.
let private applyEntryChange (before: LedgerEntryView) (after: LedgerEntryView) (model: Model) : EntryChange =
    let loaded =
        match model.Entries with
        | Success list -> list |> List.exists (fun e -> e.Id = after.Id)
        | _ -> false
    let replaced = replaceEntry after model
    if not loaded then
        { Changed = replaced; Loaded = false; OrderChanged = false }
    else
        let amountOf (e: LedgerEntryView) = if e.Removal.IsSome then 0m else e.Amount.Amount
        let diff = if replaced.FilteredOut.Contains after.Id then 0m else amountOf after - amountOf before
        let withSum =
            if diff = 0m then replaced
            else { replaced with TotalAmount = { replaced.TotalAmount with Amount = replaced.TotalAmount.Amount + diff } }
        let filtered = applyFilterEffect (accountOnBudget withSum.Accounts) after withSum
        let orderChanged = sortKeyChanged (effectiveSort filtered).Field before after
        { Changed = (if orderChanged then { filtered with OrderStale = true } else filtered)
          Loaded = true
          OrderChanged = orderChanged }

/// `applyEntryChange`, wenn nur der neue Zustand zählt.
let private changeEntry (before: LedgerEntryView) (after: LedgerEntryView) (model: Model) : Model =
    (applyEntryChange before after model).Changed

/// Zählt eine Buchung dieses Kontos in `NeedsReviewCount` („Alle im Budget“ oder ihr Konto)? Der Zähler geht in „Alle im
/// Budget“ über alle Konten, anders als Liste und Summenzeile (ledger-k4d2r).
let private inAccountScope (model: Model) (accountId: Guid) : bool =
    match model.SelectedFilter with
    | Some (OneAccount id) -> id = accountId
    | Some AllAccounts
    | None -> true

/// Eine gelöschte oder verworfene Buchung steht nach dem Nachladen auch dann nicht mehr da, wenn sie ausgegraut war.
let private withoutFilteredOut (entryId: Guid) (model: Model) : Model =
    { model with FilteredOut = Set.remove entryId model.FilteredOut }

/// Trägt das Ergebnis eines Prüfvermerk-Befehls ein (ledger-r777c): setzt `NeedsReview` in Zeile
/// und offenem Detail, auch für eine Buchung, die nur über
/// `#/ledger/entry/<id>` im Detail steht (ledger-mmh7k, über `applyEntryChange`). Der Zähler "Zu prüfen (n)" folgt
/// für eine geladene Buchung immer, für eine nur im Detail stehende nur im Umfang des Kontos (`inAccountScope`).
/// Ist der Chip "Zu prüfen" aktiv und die geladene Zeile nicht mehr zu prüfen, verlässt sie die Liste. Der
/// Zeilenzustand (Laden/Fehler) wird dabei zurückgesetzt. Rein, ohne Proxy.
let private applyReviewMarkResult
    (entryId: Guid)
    (needsReview: bool)
    (model: Model)
    : Model =
    let cleared = { model with ReviewMarkRows = model.ReviewMarkRows |> Map.remove entryId }
    match findEntry cleared entryId with
    | None -> cleared
    | Some entry ->
        let updated = { entry with NeedsReview = needsReview }
        let change = applyEntryChange entry updated cleared
        let changed = change.Changed
        let countDelta =
            match entry.NeedsReview, needsReview with
            | true, false -> -1
            | false, true -> 1
            | _ -> 0
        let countDelta = if change.Loaded || inAccountScope changed entry.AccountId then countDelta else 0
        let counted = { changed with NeedsReviewCount = max 0 (changed.NeedsReviewCount + countDelta) }
        let leavesList = change.Loaded && counted.OnlyNeedsReview && not needsReview
        match counted.Entries with
        | Success entries when leavesList ->
            let remaining = entries |> List.filter (fun e -> e.Id <> entryId)
            // Eine ausgegraute Zeile ist schon aus Treffer, Summe und Versatz heraus (`applyFilterEffect`).
            let wasOut = counted.FilteredOut.Contains entryId
            let totalCount = if wasOut then counted.TotalCount else max 0 (counted.TotalCount - 1)
            let totalAmount =
                if not wasOut && entry.Removal.IsNone then
                    { counted.TotalAmount with Amount = counted.TotalAmount.Amount - entry.Amount.Amount }
                else
                    counted.TotalAmount
            { counted with
                Entries = Success remaining
                FilteredOut = Set.remove entryId counted.FilteredOut
                TotalCount = totalCount
                TotalAmount = totalAmount
                LocallyRemoved = (if wasOut then counted.LocallyRemoved else counted.LocallyRemoved + 1)
                // Eine Zeile, die die Liste verlässt, verlässt auch die Auswahl (ledger-r1d2f).
                Selection = removeFromSelection entryId counted.Selection
                SelectionAnchor = (if counted.SelectionAnchor = Some entryId then None else counted.SelectionAnchor)
                // Liegt der Fokus auf der Zeile, die geht, rückt er auf die nach (ledger-rjb8w).
                FocusedRow = focusAfterRemoval entries entryId counted.FocusedRow
                HasMoreEntries = List.length remaining < totalCount }
        | _ -> counted

/// Ergebnis der Wisch-Geste (ledger-th36h): trägt den Prüfvermerk wie die Schaltfläche
/// ein und merkt sich eine Zeile, die dadurch die Liste verlässt, samt Platz, damit
/// "Rückgängig" sie zurückholen kann. Rein, ohne Proxy.
let private applySwipeReviewed (entryId: Guid) (model: Model) : Model =
    let before =
        match model.Entries with
        | Success entries ->
            entries |> List.tryFindIndex (fun e -> e.Id = entryId) |> Option.map (fun i -> i, List.item i entries)
        | _ -> None
    let applied = applyReviewMarkResult entryId false model
    match before, applied.Entries with
    | Some (index, entry), Success remaining when not (remaining |> List.exists (fun e -> e.Id = entryId)) ->
        { applied with SwipedAway = applied.SwipedAway |> Map.add entryId (entry, index) }
    | _ -> applied

/// Setzt eine von der Geste entfernte Zeile an ihren Platz zurück und rechnet Anzahl,
/// Summe und Zähler "Zu prüfen" nach. Ohne gemerkte Zeile (die Liste wurde neu geladen)
/// bleibt das Modell, wie es ist. Rein.
let private reinsertSwipedAway (entryId: Guid) (model: Model) : Model =
    match model.SwipedAway |> Map.tryFind entryId, model.Entries with
    | Some (entry, index), Success entries when not (entries |> List.exists (fun e -> e.Id = entryId)) ->
        let at = min index (List.length entries)
        let before, after = List.splitAt at entries
        let restored = before @ [ entry ] @ after
        let totalCount = model.TotalCount + 1
        // Die Zeile ist wieder in der Liste: der Seitenversatz darf sie nicht mehr
        // abziehen, sonst lädt die nächste Seite diese Buchung doppelt (ledger-be1yh).
        { model with
            LocallyRemoved = max 0 (model.LocallyRemoved - 1)
            Entries = Success restored
            SwipedAway = model.SwipedAway |> Map.remove entryId
            TotalCount = totalCount
            TotalAmount =
                if entry.Removal.IsSome then model.TotalAmount
                else { model.TotalAmount with Amount = model.TotalAmount.Amount + entry.Amount.Amount }
            NeedsReviewCount = model.NeedsReviewCount + (if entry.NeedsReview then 1 else 0)
            HasMoreEntries = List.length restored < totalCount }
    | _ -> model

/// Ergebnis von "Rückgängig": holt die Zeile zurück, falls die Geste sie aus der Liste
/// nahm, und setzt dann den Vorzustand ein, den der Client mitgeschickt hat. Der Zähler
/// "Zu prüfen" folgt dem BB-Stand. Rein.
let private applyUndoReviewMark (entryId: Guid) (previous: ReviewMarkState) (model: Model) : Model =
    let reinserted = reinsertSwipedAway entryId model
    applyReviewMarkResult entryId (needsReviewOf previous) reinserted

/// Ergebnis von "Rückgängig" für mehrere Prüfvermerke (Wische hintereinander oder die Auswahl, ledger-gwr9j): jede
/// geänderte geladene Zeile bekommt ihren Vorzustand, weggewischte kommen an ihren Platz zurück, die zuletzt
/// gewischte zuerst. Die Liste bleibt geladen, damit sie an ihrer Stelle stehen bleibt. Rein.
let private applyUndoReviewMarkBatch
    (items: ReviewMarkBatchChange list)
    (outcome: ReviewMarkBatchOutcome)
    (model: Model)
    : Model =
    let changedIds = outcome.Changed |> List.map (fun c -> c.EntryId) |> Set.ofList
    items
    |> List.rev
    |> List.fold
        (fun current item ->
            if changedIds.Contains item.EntryId then
                reinsertSwipedAway item.EntryId current
                |> applyReviewMarkResult item.EntryId (needsReviewOf item.Previous)
            else
                current)
        model

// ============================================
// Kategorie ändern im Detail (ledger-sfab0, ADR 0055)
// ============================================

let private categoryOfId (model: Model) (id: YnabCategoryId option) : YnabCategory option =
    match model.Categories, id with
    | Success categories, Some wanted -> categories |> List.tryFind (fun c -> c.Id = wanted)
    | _ -> None

/// Die Antwort einer Neuholung, gebunden an die Zeile beim Start der Abfrage. Rein, weil der
/// Abfrage-Zweig unter .NET nicht läuft (infrastructure-r3tw7).
let entryRefreshAnswer (model: Model) (entryId: Guid) : Result<LedgerEntryView option, string> -> Msg =
    let basis = findEntry model entryId
    let seen = model.BrokenCalls
    fun result -> EntryRefreshed (entryId, seen, basis, result)

/// Die Antwort des Neulesens nach einem gescheiterten Befehl zur Rückfrage, gebunden wie `entryRefreshAnswer`.
let questionRereadAnswer (model: Model) (entryId: Guid) : Result<LedgerEntryView option, string> -> Msg =
    let basis = findEntry model entryId
    let seen = model.BrokenCalls
    fun result -> QuestionReread (entryId, seen, basis, result)

/// Die Antwort des Neulesens der Karte im Durchgehen, gebunden an die Karte selbst: die Liste dahinter kann schon einen
/// neueren Stand haben.
let reviewRefreshAnswer (model: Model) (entryId: Guid) : Result<LedgerEntryView option, string> -> Msg =
    let basis = reviewCardOf model |> Option.filter (fun card -> card.Id = entryId)
    let seen = model.BrokenCalls
    fun result -> ReviewEntryRefreshed (entryId, seen, basis, result)

/// Die Antwort einer Summen-Abfrage, gebunden an die Liste und an die Summen-Nummer beim Start der Abfrage
/// (ledger-mmh7k).
let totalsRefreshAnswer (model: Model) : Result<LedgerEntryPage, string> -> Msg =
    let generation = model.EntriesGeneration
    let totals = model.TotalsGeneration
    fun result -> TotalsRefreshed (generation, totals, result)

/// Start einer Summen-Abfrage (`RunRefreshTotals`): zählt die Summen-Nummer weiter, damit nur die Antwort der zuletzt
/// gestarteten gilt, und bindet die Antwort an sie (ledger-mmh7k). Rein, weil der Abfrage-Zweig unter .NET nicht läuft.
let startTotalsRefresh (model: Model) : Model * (Result<LedgerEntryPage, string> -> Msg) =
    let started = { model with TotalsGeneration = model.TotalsGeneration + 1; TotalsPending = true }
    started, totalsRefreshAnswer started

/// Start von `LoadAccounts` (Seitenaufruf): zählt die Konten-Nummer weiter, die Konten laden, und bindet die Antwort an
/// die neue Nummer (ledger-dgf6p). Rein, damit die Nummer der Antwort unter .NET prüfbar ist.
let startAccountsLoad (model: Model) : Model * (Result<LedgerAccountsView, string> -> Msg) =
    let generation = model.AccountsGeneration + 1
    { model with Accounts = Loading; AccountsGeneration = generation },
    fun result -> AccountsLoaded (generation, result)

/// Start von `RefreshAccounts` (nach einem Spiegel-Lauf): wie `startAccountsLoad` mit derselben Nummer, die geladenen
/// Konten bleiben aber stehen, bis die neuen da sind (ledger-dgf6p).
let startAccountsRefresh (model: Model) : Model * (Result<LedgerAccountsView, string> -> Msg) =
    let generation = model.AccountsGeneration + 1
    { model with AccountsGeneration = generation }, fun result -> AccountsRefreshed (generation, result)

/// Die Antwort einer Seiten-Abfrage, gebunden an die Liste beim Start der Abfrage. Erfolg und
/// Scheitern tragen dieselbe Generation: eine verspätete Wiederholung der alten Abfrage ersetzt so
/// die neuere Liste nicht (infrastructure-r3tw7).
let entriesPageAnswer (model: Model) (page: int) : Result<LedgerEntryPage, string> -> Msg =
    let generation = model.EntriesGeneration
    fun result -> EntriesPageLoaded (generation, page, result)

/// Die Antwort eines Nachladens im Hintergrund (ledger-ct3cx), gebunden an die Liste und an das
/// Nachladen beim Start. Ein Neuaufbau oder ein späteres Nachladen macht sie ungültig.
let entriesRefreshAnswer (model: Model) : Result<LedgerEntryPage, string> -> Msg =
    let generation = model.EntriesGeneration
    let refresh = model.RefreshGeneration
    fun result -> EntriesRefreshed (generation, refresh, result)

/// Anfrage und Antwort einer Seite, wie `RunLoadEntriesPage` sie absetzt. Rein; `None` ohne Konto-Filter.
let pageRequest (model: Model) (page: int) : (LedgerEntryPageQuery * (Result<LedgerEntryPage, string> -> Msg)) option =
    model.SelectedFilter
    |> Option.map (fun filter -> buildPageQuery model filter page, entriesPageAnswer model page)

/// Zustand nach dem Start, Anfrage und Antwort einer Summen-Abfrage, wie `RunRefreshTotals` sie absetzt: Seite 0 der
/// gewählten Sicht ohne Abzug lokal entfernter Zeilen. Rein; `None` ohne Konto-Filter.
let totalsRequest (model: Model) : (Model * LedgerEntryPageQuery * (Result<LedgerEntryPage, string> -> Msg)) option =
    model.SelectedFilter
    |> Option.map (fun filter ->
        let started, answer = startTotalsRefresh model
        started, { buildPageQuery model filter 0 with LocallyRemoved = 0 }, answer)

/// Anfrage und Antwort des Nachladens im Hintergrund, wie `RunRefreshEntries` sie absetzt (ledger-ct3cx):
/// dieselbe Filterung und Sortierung ab Zeile 0, so viele Zeilen wie die geladenen Seiten fassen, ohne
/// Abzug lokal entfernter Zeilen. `None` ohne Konto-Filter oder wenn kein Nachladen mehr läuft. Rein.
let refreshRequest (model: Model) : (LedgerEntryPageQuery * (Result<LedgerEntryPage, string> -> Msg)) option =
    match model.SelectedFilter with
    | Some filter when refreshRunning model ->
        let query =
            { buildPageQuery model filter 0 with
                PageSize = max 1 model.NextPage * pageSize
                LocallyRemoved = 0 }
        Some (query, entriesRefreshAnswer model)
    | _ -> None

/// `view` mit Prüfvermerk und Rückfrage aus `shown`: ändert ein laufender Aufruf sie, zählt seine eigene Antwort, sonst
/// stimmten die Zähler nicht (ledger-etfe2).
let private withMarksOf (shown: LedgerEntryView) (view: LedgerEntryView) : LedgerEntryView =
    { view with NeedsReview = shown.NeedsReview; OpenQuestion = shown.OpenQuestion }

/// Der Zähler je Gefragtem nach einem Wechsel der Frage an einer Buchung.
let private countQuestionChange
    (before: OpenQuestionView option)
    (after: OpenQuestionView option)
    (counts: Map<Guid, int>)
    : Map<Guid, int> =
    let add (delta: int) (question: OpenQuestionView option) (counts: Map<Guid, int>) =
        match question with
        | Some { AskedUserId = UserId asked } ->
            let count = (counts |> Map.tryFind asked |> Option.defaultValue 0) + delta
            if count > 0 then Map.add asked count counts else Map.remove asked counts
        | None -> counts
    counts |> add -1 before |> add 1 after

/// Setzt die offene Frage einer Buchung in Zeile und Detail (ledger-p2hd0). Die Zeile bleibt an ihrem Platz; passt sie bei
/// aktivem Chip „An <Name>“ nicht mehr zum Filter, bleibt sie ausgegraut stehen (`applyFilterEffect`), erst das nächste
/// Laden nimmt sie heraus. Die Zähler folgen, wenn das Konto der Buchung in die gewählte Sicht gehört (`accountInView`):
/// im Durchgehen steht auch eine Karte eines anderen Kontos. Rein, ohne Proxy.
let private setQuestion (entryId: Guid) (question: OpenQuestionView option) (model: Model) : Model =
    match findEntry model entryId with
    | Some entry when entry.OpenQuestion <> question ->
        let changed = changeEntry entry { entry with OpenQuestion = question } model
        if accountInView model entry.AccountId then
            { changed with QuestionCounts = countQuestionChange entry.OpenQuestion question changed.QuestionCounts }
        else
            changed
    | _ -> model

/// Trägt den Stand ein, den der Server nach Übertrag oder Aufteilung für die Buchung und ihre anderen Seiten meldet
/// (`ChangedEntries`, ledger-etfe2): Payee, Kategorie, Konto, Betrag, Memo. So fällt jede geladene Zeile vor dem Nachladen
/// der Liste aus dem Filter (ausgegraut) oder setzt die Leiste „Neu laden“, und nichts springt um. Prüfvermerk und Rückfrage
/// bleiben, wie sie dastehen (`withMarksOf`). Eine weggenommene Gegenbuchung geht mit dem Nachladen und bleibt nicht
/// ausgegraut stehen.
let private applyChangedEntries (outcome: CategoryChangeOutcome) (model: Model) : Model =
    outcome.ChangedEntries
    |> Option.defaultValue []
    |> List.fold
        (fun m view ->
            match findEntry m view.Id with
            | None -> m
            | Some before ->
                let changed = changeEntry before (withMarksOf before view) m
                if view.Removal.IsSome then withoutFilteredOut view.Id changed else changed)
        model

/// Hat eine Buchung mit dieser Änderung ihre Kategorie bekommen oder verloren? Dann stimmt die Zahl „Ohne Kategorie“ nicht
/// mehr, und BB liest die Zähler neu, ohne selbst mitzuzählen (ledger-k479r). Rein.
let private uncategorizedMoved (before: CategoryChoice option) (after: YnabCategoryId option) : bool =
    before.IsNone <> after.IsNone

/// Trägt das Ergebnis von `setEntryCategory` in den Zustand ein. `newId` ist die gewählte
/// Kategorie, `fallbackName` der Name, falls die Kategorienliste sie nicht kennt (Rücknahme).
/// `showCard`: die Karte "Budget nach dem Wechsel" zeigen (nicht bei der Rücknahme). Das
/// zweite Ergebnis sind die Folgebefehle (Ablauf der Karte, Zähler neu laden). Rein.
let private applyCategoryResult
    (entryId: Guid)
    (newId: YnabCategoryId option)
    (fallbackName: string option)
    (showCard: bool)
    (outcome: CategoryChangeOutcome)
    (model: Model)
    : Model * Cmd<Msg> =
    let cleared =
        { model with
            CategoryRows = model.CategoryRows |> Map.remove entryId
            CategoryPickerFor = None
            CategorySuggestions = [] }
    // Nach einem gelösten Übertrag bringt das Nachladen der Liste die Zähler (`afterCategoryChange`).
    let countsMoved =
        outcome.Change = CategoryChanged
        && outcome.PreviousTransferAccountId.IsNone
        && uncategorizedMoved outcome.Previous newId
    match findEntry cleared entryId with
    | None -> cleared, (if countsMoved then Cmd.ofMsg RunRefreshTotals else Cmd.none)
    | Some _ when outcome.Change = CategoryUnchanged -> cleared, Cmd.none
    | Some entry ->
        let oldId = entry.CategoryId |> Option.map YnabCategoryId
        let category = categoryOfId cleared newId
        let updated =
            { entry with
                CategoryId = newId |> Option.map (fun (YnabCategoryId g) -> g)
                CategoryName = category |> Option.map (fun c -> c.Name) |> Option.orElse (newId |> Option.bind (fun _ -> fallbackName))
                CategoryGroupName = category |> Option.map (fun c -> c.GroupName) }
        let today = DateTime.Today
        let args = (entry.Date, entry.Amount.Amount, oldId, newId, today)
        let lines =
            match cleared.Categories with
            | Success categories when showCard -> categoryChangeHint args categories
            | _ -> []
        // Eine Fortschreibung macht jede vorher gestartete Antwort alt (ledger-pfhdq): sie fällt weg.
        let shifted =
            match cleared.Categories with
            | Success list ->
                { cleared with
                    Categories = Success (shiftAvailable args list)
                    CategoriesGeneration = cleared.CategoriesGeneration + 1 }
            | _ -> cleared
        let version = cleared.CategoryCardVersion + 1
        let hasCard = showCard && not (List.isEmpty lines)
        let withCard =
            { shifted with
                CategoryCard = (if hasCard then Some { EntryId = entryId; Lines = lines; Version = version } else None)
                CategoryCardVersion = (if hasCard then version else cleared.CategoryCardVersion) }
        // Zeile, Detail, Summe, Filter und Sortierschlüssel (ADR 0055, Punkt 9) über den gemeinsamen Weg.
        let change = applyEntryChange entry updated withCard
        let finalModel = change.Changed
        let orderChanged = change.OrderChanged
        let timer =
            if hasCard then
                Cmd.OfAsync.perform
                    (fun () -> async { do! Async.Sleep categoryCardDurationMs })
                    ()
                    (fun () -> CategoryCardExpired version)
            else
                Cmd.none
        let refresh = if orderChanged || countsMoved then Cmd.ofMsg RunRefreshTotals else Cmd.none
        // Die Fortschreibung verwirft die Antwort eines laufenden Abrufs. Er lief vielleicht nach einer Änderung am Geld
        // (`afterBookingChange`) und startet deshalb neu.
        let categories =
            match cleared.CategoriesFetch with
            | CategoriesFetching _ -> Cmd.ofMsg LoadCategories
            | CategoriesIdle -> Cmd.none
        finalModel, Cmd.batch [ timer; refresh; categories ]

// Die Aufrufe zu den Regeln (categorization-gkrpn). Der Server kommt als Funktion, damit Tests die echten Cmds laufen lassen.

/// Setzt den Vorrang von `winner` gegen `losers`. Davor liest es, was zwischen ihnen gilt: geht die Antwort verloren, wüsste
/// „Rückgängig“ sonst nicht, wohin. Lässt sich das nicht lesen, geht nichts hinaus. Ein zweiter Versuch bringt `before` mit.
let setRulePrecedenceCmd
    (read: unit -> Async<RulePrecedence list>)
    (set: RuleId * RuleId list -> Async<RulesResult<RulePrecedence list>>)
    (entryId: Guid, winner: RuleId, losers: RuleId list, before: RulePrecedence list option)
    : Cmd<Msg> =
    let call () =
        async {
            let! known =
                match before with
                | Some known -> async { return Ok known }
                | None ->
                    async {
                        match! read () |> Async.Catch with
                        | Choice1Of2 all -> return Ok (EntryRules.precedencesBetween winner losers all)
                        | Choice2Of2 ex -> return Error ex
                    }
            match known with
            // Gescheitert ist nur das Lesen, geschrieben ist nichts: rot wie eine Ablehnung.
            | Error ex -> return None, Error (CallRefused $"der bisherige Vorrang ließ sich nicht lesen ({Retry.failureText ex})")
            | Ok known ->
                match! set (winner, losers) |> Async.Catch with
                | Choice1Of2 (Ok previous) -> return Some (before |> Option.defaultValue previous), Ok ()
                | Choice1Of2 (Error error) -> return Some known, Error (CallRefused (rulesErrorToString error))
                | Choice2Of2 ex -> return Some known, Error (CallBroken (Retry.failureText ex))
        }
    Cmd.OfAsync.either
        call
        ()
        (fun (before, result) -> RulePrecedenceSet (entryId, before, result))
        (fun ex -> RulePrecedenceSet (entryId, before, Error (CallBroken (Retry.failureText ex))))

let undoRulePrecedenceCmd (undo: PrecedenceUndo -> Async<RulesResult<unit>>) (entryId: Guid, request: PrecedenceUndo) : Cmd<Msg> =
    let call request = async {
        let! result = undo request
        return result |> Result.mapError rulesErrorToString
    }
    Retry.sending call request (fun result -> RulePrecedenceUndone (entryId, result))

/// Setzt den Betrag einer Regel (`EntryRules.ruleAmountChange`). Ein offener Konflikt kommt mit dem Satz des Servers zurück.
let setRuleAmountCmd (update: RuleChange -> Async<RulesResult<Rule>>) (entryId: Guid, ruleId: RuleId, move: EntryRules.RuleAmountMove) : Cmd<Msg> =
    let errorOf (error: RulesError) =
        match error with
        | RulesError.PrecedenceUndecided _ -> EntryRules.AmountUndecided (rulesErrorToString error)
        | _ -> EntryRules.AmountCallFailed (CallRefused (rulesErrorToString error))
    Cmd.OfAsync.either
        update
        (EntryRules.ruleAmountChange ruleId (EntryRules.RuleAmountMove.amount move))
        (fun result -> RuleAmountSet (entryId, ruleId, move, result |> Result.map ignore |> Result.mapError errorOf))
        (fun ex -> RuleAmountSet (entryId, ruleId, move, Error (EntryRules.AmountCallFailed (CallBroken (Retry.failureText ex)))))

/// Liest die Schlange und die Konflikte der Regeln zusammen, damit die Karte nicht springt. Scheitern nur die Konflikte, gibt es
/// keine.
let reviewQueueCmd (readQueue: unit -> Async<LedgerEntryView list>) (readConflicts: unit -> Async<EntryRuleConflict list>) (generation: int) : Cmd<Msg> =
    let readBoth () =
        async {
            let! conflictsRead = readConflicts () |> Async.Catch |> Async.StartChild
            let! entries = readQueue ()
            let! conflicts = conflictsRead
            return entries, (match conflicts with Choice1Of2 found -> found | Choice2Of2 _ -> [])
        }
    Cmd.OfAsync.either
        readBoth
        ()
        (fun (entries, conflicts) -> ReviewQueueLoaded (generation, conflicts, Ok entries))
        (fun ex -> ReviewQueueLoaded (generation, [], Error (Retry.failureText ex)))

/// Nach einer gelungenen Kategorie-Änderung im Detail oder auf der Karte des Durchgehens (ledger-hg5m5, categorization-gkrpn): die
/// Buchung, wie die Regeln sie sehen, und die Kategorie für die Frage an den Server, ob die Regeln das schon so zuordnen. Nicht
/// ohne Kategorie und nicht bei Aufteilung oder Übertrag.
let ruleOfferCheckFor (model: Model) (entryId: Guid) (newId: YnabCategoryId option) : (RuleSubject * YnabCategoryId) option =
    match findEntry model entryId, newId with
    | Some entry, Some categoryId when showsRuleOffers model entryId && ruleCategoryOf entry = Some categoryId ->
        Some (entrySubject entry, categoryId)
    | _ -> None

/// Nach dem Weg zurück vom Übertrag zur normalen Buchung (ledger-qvjvs): die Zeile ist lokal
/// kein Übertrag mehr, den Payee aus BB liefert die Antwort (`applyChangedEntries`).
let private afterTransferCleared (entryId: Guid) (outcome: CategoryChangeOutcome) (model: Model, cmd: Cmd<Msg>) : Model * Cmd<Msg> =
    match outcome.PreviousTransferAccountId, outcome.Change with
    | Some _, CategoryChanged ->
        let cleared =
            match findEntry model entryId with
            | Some entry -> changeEntry entry { entry with IsTransfer = false; TransferAccountId = None } model
            | None -> model
        applyChangedEntries outcome cleared, cmd
    | _ -> model, cmd

/// Die Rücknahme im Toast nach einem Befehl auf der Kategorie-Zeile (ledger-qvjvs): war die
/// Buchung vorher ein Übertrag, wird sie wieder einer, sonst geht die alte Kategorie zurück.
let undoKindFor (entryId: Guid) (outcome: CategoryChangeOutcome) : ToastActionKind =
    match outcome.PreviousTransferAccountId with
    | Some account -> UndoTransfer (entryId, account)
    | None -> UndoCategory (entryId, outcome.Previous)

/// Trägt das Ergebnis von `setEntryTransfer` lokal ein (ledger-qvjvs): Übertrag auf das Konto, ohne Kategorie, Payee
/// „Transfer : <Name>“ wie BB ihn seit ADR 0119 selbst bildet, der Name aus `transferAccountName`. Das Nachladen der
/// Buchung bestätigt den Stand.
let applyTransferResult (entryId: Guid) (account: LedgerAccountId) (outcome: CategoryChangeOutcome) (model: Model) : Model =
    let cleared =
        { model with
            CategoryRows = model.CategoryRows |> Map.remove entryId
            CategoryPickerFor = None
            CategorySuggestions = [] }
    match findEntry cleared entryId with
    | None -> cleared
    | Some entry ->
        match outcome.Change with
        | CategoryUnchanged -> cleared
        | CategoryChanged ->
            let name = transferAccountName cleared account
            // Filter und Sortierung wie bei einer Kategorieänderung (ledger-mmh7k).
            changeEntry
                entry
                { entry with
                    IsTransfer = true
                    TransferAccountId = Some account
                    CategoryId = None
                    CategoryName = None
                    CategoryGroupName = None
                    Payee = name |> Option.map (fun n -> $"Transfer : {n}") |> Option.orElse entry.Payee }
                cleared

/// Trägt die Antwort eines Befehls zur Rückfrage ein: die offene Frage, wie der Server sie meldet.
let private applyQuestionResult (entryId: Guid) (outcome: QuestionOutcome) (model: Model) : Model =
    setQuestion entryId outcome.Question { model with QuestionRows = model.QuestionRows |> Map.remove entryId }

/// Trägt das Ergebnis von `setEntryMemo` in den Zustand ein (ADR 0062): die Zeile bekommt das
/// gespeicherte Memo, das Eingabefeld dieser Buchung
/// schließt. Passt die Zeile nicht mehr zur Suche, steht sie ausgegraut (`applyEntryChange`). Rein, ohne Proxy.
let private applyMemoResult (entryId: Guid) (outcome: MemoOutcome) (model: Model) : Model =
    let cleared =
        { model with
            MemoRows = model.MemoRows |> Map.remove entryId
            MemoEdit = model.MemoEdit |> Option.filter (fun edit -> edit.MemoEntryId <> entryId) }
    match findEntry cleared entryId with
    | None -> cleared
    | Some _ when outcome.MemoChange = MemoUnchanged -> cleared
    | Some entry ->
        // Die Suche prüft Payee und Memo: der Filter gilt neu (ledger-mmh7k).
        changeEntry entry { entry with Memo = outcome.CurrentMemo } cleared

/// Die Antwort auf das Laden der Historie: Buchung und Lade-Nummer beim Start sind gebunden
/// (ledger-nc708). Rein, damit Tests die Antworten eines bestimmten Ladens bauen können.
let historyAnswer (entryId: Guid) (generation: int) : Result<LedgerHistoryLine list, string> -> Msg =
    fun result -> HistoryLoaded (entryId, generation, result)

/// Gehört die Antwort zum zuletzt gestarteten Laden der offenen Buchung?
let private isCurrentHistory (entryId: Guid) (generation: int) (model: Model) : bool =
    generation = model.HistoryGeneration && model.DetailFor |> Option.exists (fun e -> e.Id = entryId)

/// Nach einer erfolgreichen Änderung an einer Buchung (ledger-nc708): steht sie im Detail, holt es ihre
/// Historie neu, damit die neue Zeile dort steht. Im Durchgehen zählt das Detail nur, wenn „Details“
/// offen ist; die Karte allein zeigt keine Historie.
let private afterEntryChange (entryId: Guid) (model: Model) : Cmd<Msg> =
    let shown = model.Review |> Option.forall (fun r -> r.DetailShown)
    if shown && model.DetailFor |> Option.exists (fun d -> d.Id = entryId) then Cmd.ofMsg (LoadHistory entryId)
    else Cmd.none

/// Was eine gelungene Änderung an einer Buchung bewegt hat (`afterBookingChange`).
type private BookingChange =
    /// Beträge, Konten oder Gegenbuchungen einer Buchung, die in der Liste stehen bleibt (Übertrag, Aufteilung, Betrag).
    | MoneyMoved
    /// Eine Buchung kommt dazu oder geht: Anlegen, Verwerfen, Löschen, Wiederherstellen, Dubletten, Gegenbuchung
    /// zurückholen.
    | EntriesMoved
    /// Nur Kategorie oder Memo dieser Buchung.
    | OnlyThisEntry

/// Was nach einer Änderung dieser Art außer der Buchung selbst neu lädt: die Historie im offenen Detail, bei bewegtem Geld
/// Kontostände, Liste und Kategorien.
let private reloadsAfter (change: BookingChange) (entryId: Guid) (model: Model) : Cmd<Msg> =
    Cmd.batch [
        afterEntryChange entryId model
        match change with
        | MoneyMoved
        | EntriesMoved ->
            Cmd.ofMsg LoadBalances
            if change = MoneyMoved then refreshUnlessStale model else Cmd.ofMsg RefreshEntries
            Cmd.ofMsg LoadCategories
        | OnlyThisEntry -> ()
    ]

/// Liest diese Buchung neu, als Karte des Durchgehens über deren Weg.
let private rereadEntry (entryId: Guid) (model: Model) : Cmd<Msg> =
    Cmd.ofMsg (if isReviewCard model entryId then RunReviewRefresh entryId else RunRefreshEntry entryId)

/// Die Folgen einer gelungenen Änderung an einer Buchung (ledger-etfe2), die eine Stelle für alle Antworten auf
/// Kategorie, Memo, Übertrag, Aufteilung, Betrag, Anlegen, Löschen, Dubletten und Gegenbuchung. Bewegt sie Geld, laden
/// Kontostände, Liste und Kategorien (Available). Sonst liest nur die Buchung neu: was der Server ableitet („aus
/// Bestellnummer“, „Ersetzt die Gegenbuchung …“), steht danach richtig da. Nach bewegtem Geld bringt die Liste die Zeile,
/// die Buchung selbst liest nur im Detail oder auf der Karte neu. Steht die Leiste „Neu laden“ (`OrderStale`, ADR 0055
/// Punkt 9), lädt die Liste nach `MoneyMoved` nicht still nach, sie spränge sonst um: dann lesen die Buchung und
/// Trefferzahl samt Summe neu. `model` ist der Stand nach dem Eintragen der Antwort.
let private afterBookingChange (change: BookingChange) (entryId: Guid) (model: Model) : Cmd<Msg> =
    let shown = model.DetailFor |> Option.exists (fun d -> d.Id = entryId)
    let known = (findEntry model entryId).IsSome
    let listStays = change = MoneyMoved && model.OrderStale
    Cmd.batch [
        reloadsAfter change entryId model
        if shown || (known && (listStays || change = OnlyThisEntry)) then rereadEntry entryId model
    ]

/// Wie die Antwort auf einen Befehl ausging (ledger-y73w7).
type private EntryAnswer =
    /// Der Aufruf brach ab, die Änderung kann angekommen sein.
    | AnswerLost
    /// Der Server hatte nichts zu ändern.
    | AnswerUnchanged
    | AnswerKnown

let private answerOf (unchanged: 'o -> bool) (result: Result<'o, CallFailure>) : EntryAnswer =
    match result with
    | Error (CallBroken _) -> AnswerLost
    | Ok outcome when unchanged outcome -> AnswerUnchanged
    | Ok _
    | Error (CallRefused _) -> AnswerKnown

/// Die Antwort auf einen Befehl an einer Buchung (ledger-y73w7), auch „Neue Buchung“ und die Entscheidungen im Durchgehen: die
/// Buchung, was er bewegt haben kann, wenn er ankam, und der Ausgang. Die eine Stelle dafür, ein weiterer Befehl gehört
/// hierher. `None` als Folge: Rückfragen lesen auch nach einer Ablehnung
/// neu (`rereadQuestion`). `model` ist der Stand vor der Antwort.
let private entryAnswerOf (model: Model) (msg: Msg) : (Guid * BookingChange option * EntryAnswer) option =
    let categoryUnchanged (outcome: CategoryChangeOutcome) = outcome.Change = CategoryUnchanged
    match msg with
    | ReviewMarkSet (entryId, _, result)
    | SwipeReviewedDone (entryId, _, result)
    | ReviewMarkRestored (entryId, _, result)
    | ReviewConfirmed (entryId, result) ->
        Some (entryId, Some OnlyThisEntry, answerOf (fun (o: ReviewMarkOutcome) -> o.Change = ReviewMarkUnchanged) result)
    | MemoSet (entryId, result)
    | MemoRestored (entryId, result) -> Some (entryId, Some OnlyThisEntry, answerOf (fun o -> o.MemoChange = MemoUnchanged) result)
    | PayeeSet (entryId, result)
    | PayeeRestored (entryId, result) -> Some (entryId, Some OnlyThisEntry, answerOf (fun o -> o.PayeeChange = PayeeUnchanged) result)
    // War die Buchung ein Übertrag, ging mit ihm die Gegenbuchung (`afterCategoryChange`).
    | EntryCategorySet (entryId, _, result)
    | EntryCategoryRestored (entryId, _, result) ->
        let wasTransfer = findEntry model entryId |> Option.exists (fun e -> e.IsTransfer)
        Some (entryId, Some (if wasTransfer then MoneyMoved else OnlyThisEntry), answerOf categoryUnchanged result)
    | EntryTransferSet (entryId, _, _, result)
    | SplitsSaved (entryId, _, result)
    | SplitsRestored (entryId, _, result)
    | SplitsWithAmountSaved (entryId, _, _, result) -> Some (entryId, Some MoneyMoved, answerOf categoryUnchanged result)
    | AmountSet (entryId, result)
    | AmountRestored (entryId, result) -> Some (entryId, Some MoneyMoved, answerOf (fun o -> o.AmountChange = AmountUnchanged) result)
    | CapturedDiscarded (entryId, result)
    | EntryDeleteFinished (entryId, result)
    | EntryRestoreFinished (entryId, result)
    | ReviewConfirmedNew (entryId, result)
    | ReviewDiscarded (entryId, result)
    | DiscardedDuplicateRestored (entryId, result)
    | CounterpartTakeoverRevoked (entryId, result) -> Some (entryId, Some EntriesMoved, answerOf (fun () -> false) result)
    | CaptureSubmitted result ->
        model.Capture
        |> Option.bind (fun capture -> capture.EntryId)
        |> Option.map (fun entryId -> entryId, Some EntriesMoved, answerOf (fun _ -> false) result)
    | QuestionAnswered (entryId, _, result) -> Some (entryId, None, answerOf (fun _ -> false) result)
    | QuestionUndone (undo, result) -> Some (undo.EntryId, None, answerOf (fun _ -> false) result)
    | _ -> None

/// Nach einem Abbruch lädt dasselbe wie nach einem Erfolg, die Buchung selbst immer: nur ihr Stand sagt, ob die Änderung
/// ankam. Steht sie nicht mehr in der Liste (weggewischt), bringt die Liste sie zurück.
let private afterBrokenCall (change: BookingChange) (entryId: Guid) (model: Model) : Cmd<Msg> =
    Cmd.batch [
        reloadsAfter change entryId model
        rereadEntry entryId model
        if change = OnlyThisEntry && (findEntry model entryId).IsNone then Cmd.ofMsg RefreshEntries
    ]

/// Merkt den Abbruch an der Buchung und an ihrer Meldung (`external`), damit nur ein später gestartetes Lesen beides
/// wegnimmt.
let private noteBrokenCall (entryId: Guid) (external: ExternalMsg) (model: Model) : Model =
    let nth = model.BrokenCalls + 1
    { model with
        BrokenCalls = nth
        UnclearSince = model.UnclearSince |> Map.add entryId nth
        UnclearFeedback =
            match external with
            | PostFeedback note -> Some { EntryId = Some entryId; Note = note; Instead = None }
            | _ -> model.UnclearFeedback }

/// Die Antwort auf eine Sammelaktion oder ihr „Rückgängig“ (ledger-v8ejy): ob sie Kategorien setzt, und ob der Aufruf
/// abbrach. Die eine Stelle dafür, eine weitere Sammelaktion gehört hierher.
let private batchAnswerOf (msg: Msg) : (bool * EntryAnswer) option =
    match msg with
    | ReviewMarkBatchDone result
    | ReviewMarkBatchRestored (_, result) -> Some (false, answerOf (fun _ -> false) result)
    | CategoryBatchDone (_, result) -> Some (true, answerOf (fun _ -> false) result)
    | CategoryBatchRestored results ->
        let answers = results |> List.map (snd >> answerOf (fun _ -> false))
        Some (true, (if List.contains AnswerLost answers then AnswerLost else AnswerKnown))
    | QuestionBatchDone (_, result)
    | QuestionBatchUndone result -> Some (false, answerOf (fun _ -> false) result)
    | _ -> None

/// Merkt den Abbruch einer Sammelaktion an ihrer Meldung und an der Buchung im offenen Detail: sie kann dazugehören und in
/// der Liste fehlen.
let private noteBrokenBatch (external: ExternalMsg) (model: Model) : Model =
    let nth = model.BrokenCalls + 1
    { model with
        BrokenCalls = nth
        BatchUnclearSince = Some nth
        UnclearSince =
            match model.Review, model.DetailFor with
            | None, Some shown -> model.UnclearSince |> Map.add shown.Id nth
            | _ -> model.UnclearSince
        UnclearFeedback =
            match external with
            | PostFeedback note -> Some { EntryId = None; Note = note; Instead = None }
            | _ -> model.UnclearFeedback }

/// Liest jede Buchung mit unklarem Stand neu. Nicht bei „Fragen an dich“, dort räumt `settleQuestionWalk` auf.
let private rereadUnclear (model: Model) : Cmd<Msg> =
    if isQuestionWalk model then Cmd.none
    else model.UnclearSince |> Map.toList |> List.map (fun (entryId, _) -> rereadEntry entryId model) |> Cmd.batch

/// Nach dem Abbruch einer Sammelaktion sagt nur die Liste, was ankam. Kategorien bewegen auch das Verfügbare.
let private afterBrokenBatch (categories: bool) (model: Model) : Cmd<Msg> =
    Cmd.batch [
        Cmd.ofMsg RefreshEntries
        if categories then Cmd.ofMsg LoadCategories
        rereadUnclear model
    ]

/// Begann dieses Lesen (`seen`) nach dem letzten Abbruch an der Buchung?
let private readsAfterBreak (seen: int) (entryId: Guid) (model: Model) : bool =
    model.UnclearSince |> Map.tryFind entryId |> Option.exists (fun nth -> seen >= nth)

/// Die Folgen eines Befehls auf der Zeile „Kategorie“: war die Buchung ein Übertrag, ging mit ihm die Gegenbuchung.
let private afterCategoryChange (entryId: Guid) (outcome: CategoryChangeOutcome) (model: Model) : Cmd<Msg> =
    match outcome.Change, outcome.PreviousTransferAccountId with
    | CategoryUnchanged, _ -> Cmd.none
    | CategoryChanged, Some _ -> afterBookingChange MoneyMoved entryId model
    | CategoryChanged, None -> afterBookingChange OnlyThisEntry entryId model

/// Hat der Befehl etwas geändert? Ein Abbruch kann angekommen sein und zählt wie eine Änderung (ledger-y73w7).
let private mayHaveChanged (changed: 'o -> bool) (result: Result<'o, CallFailure>) : bool =
    match result with
    | Ok outcome -> changed outcome
    | Error (CallBroken _) -> true
    | Error (CallRefused _) -> false

/// Kann diese Antwort die Zahl der zu prüfenden Buchungen geändert haben (ledger-q8a02)? Danach liest die Wurzel die Zahl
/// der Seitenleiste neu, der Kopf nimmt sie im einzelnen Konto auch. Prüfvermerke zählen auch ohne Änderung: dann hat ein
/// anderes Gerät geprüft, und die Zahl hier ist alt. Übertrag und Aufteilung können eine ungeprüfte Gegenbuchung anlegen
/// oder wegnehmen. Nach einem Abbruch kann die Änderung angekommen sein, er zählt wie ein Erfolg (ledger-y73w7). Eine neue
/// Antwort ordnet die Tabelle in `LedgerChangeFollowUpsTests` ein. Rein.
let changesReviewStand (msg: Msg) : bool =
    match msg with
    | ReviewMarkSet (_, _, result)
    | SwipeReviewedDone (_, _, result)
    | ReviewMarkRestored (_, _, result)
    | ReviewConfirmed (_, result) -> mayHaveChanged (fun _ -> true) result
    | ReviewMarkBatchDone result
    | ReviewMarkBatchRestored (_, result) -> mayHaveChanged (fun _ -> true) result
    | CapturedDiscarded (_, result)
    | EntryDeleteFinished (_, result)
    | EntryRestoreFinished (_, result)
    | ReviewConfirmedNew (_, result)
    | ReviewDiscarded (_, result)
    | DiscardedDuplicateRestored (_, result)
    | CounterpartTakeoverRevoked (_, result) -> mayHaveChanged (fun () -> true) result
    | CaptureSubmitted result -> mayHaveChanged (fun _ -> true) result
    | EntryTransferSet (_, _, _, result)
    | SplitsSaved (_, _, result)
    | SplitsRestored (_, _, result)
    | SplitsWithAmountSaved (_, _, _, result) -> mayHaveChanged (fun outcome -> outcome.Change = CategoryChanged) result
    | EntryCategorySet (_, _, result)
    | EntryCategoryRestored (_, _, result) ->
        result |> mayHaveChanged (fun outcome -> outcome.Change = CategoryChanged && outcome.PreviousTransferAccountId.IsSome)
    | _ -> false

/// Hat diese Antwort Geld oder eine Kategorie geändert (ledger-k479r)? Kommt sie erst nach einem Seitenwechsel an, zeigen
/// Budget und Übersicht noch den Stand davor, und die Wurzel lädt sie nach. Nicht nach einer Antwort ohne Änderung, einer
/// Ablehnung, Memo, Payee, Rückfrage oder Prüfvermerk. Ein Abbruch zählt wie ein Erfolg (ledger-y73w7). Eine neue Antwort
/// ordnet die Tabelle in `LedgerChangeFollowUpsTests` ein. Rein.
let changesBudgetStand (msg: Msg) : bool =
    match msg with
    | EntryCategorySet (_, _, result)
    | EntryCategoryRestored (_, _, result)
    | EntryTransferSet (_, _, _, result)
    | SplitsSaved (_, _, result)
    | SplitsRestored (_, _, result)
    | SplitsWithAmountSaved (_, _, _, result) -> mayHaveChanged (fun outcome -> outcome.Change = CategoryChanged) result
    | AmountSet (_, result)
    | AmountRestored (_, result) -> mayHaveChanged (fun outcome -> outcome.AmountChange = AmountChanged) result
    | CapturedDiscarded (_, result)
    | EntryDeleteFinished (_, result)
    | EntryRestoreFinished (_, result)
    | ReviewConfirmedNew (_, result)
    | ReviewDiscarded (_, result)
    | DiscardedDuplicateRestored (_, result)
    | CounterpartTakeoverRevoked (_, result) -> mayHaveChanged (fun () -> true) result
    | CategoryBatchDone (_, result) -> mayHaveChanged (fun (outcome: CategoryBatchOutcome) -> not (List.isEmpty outcome.Changed)) result
    | CategoryBatchRestored results ->
        results |> List.exists (snd >> mayHaveChanged (fun (outcome: CategoryBatchOutcome) -> not (List.isEmpty outcome.Changed)))
    | CaptureSubmitted result -> mayHaveChanged (fun _ -> true) result
    | _ -> false

/// Trägt das Ergebnis von `setEntryAmount` in den Zustand ein (ADR 0092): die Zeile bekommt den
/// Betrag, das Sheet dieser Buchung schließt. Summenzeile, Filter
/// und Sortierung gehen über `applyEntryChange` mit (ledger-mmh7k). Hat der Server die Gegenbuchung
/// eines Übertrags mitgezogen (`CounterpartEntryId`, ledger-t4rk8), gilt dasselbe für ihre geladene
/// Zeile, mit umgekehrtem Vorzeichen. Eine nicht geladene zählt mit dem Nachladen danach (`afterBookingChange`). Rein.
let private applyAmountResult (entryId: Guid) (outcome: AmountOutcome) (model: Model) : Model =
    let cleared =
        { model with
            AmountRows = model.AmountRows |> Map.remove entryId
            AmountEdit = model.AmountEdit |> Option.filter (fun edit -> edit.AmountEntryId <> entryId) }
    if outcome.AmountChange = AmountUnchanged then
        cleared
    else
        let withEntry =
            match findEntry cleared entryId with
            | None -> cleared
            | Some entry ->
                // Available der Kategorie geht mit: wer sofort danach umbucht, sieht auf der Karte „Budget nach dem Wechsel“
                // den neuen Betrag, bevor die Kategorien neu gelesen sind (ledger-etfe2).
                let difference = outcome.CurrentAmount.Amount - entry.Amount.Amount
                let shift = shiftAvailable (entry.Date, difference, None, entry.CategoryId |> Option.map YnabCategoryId, DateTime.Today)
                let shifted =
                    match cleared.Categories with
                    | Success list ->
                        { cleared with
                            Categories = Success (shift list)
                            // Wie nach einer Kategorieänderung: die Antwort eines laufenden Abrufs ist alt (ledger-pfhdq).
                            CategoriesGeneration = cleared.CategoriesGeneration + 1 }
                    | _ -> cleared
                changeEntry entry { entry with Amount = outcome.CurrentAmount } shifted
        match outcome.CounterpartEntryId |> Option.bind (findEntry withEntry) with
        | None -> withEntry
        | Some counterpart ->
            changeEntry
                counterpart
                { counterpart with Amount = { outcome.CurrentAmount with Amount = -outcome.CurrentAmount.Amount } }
                withEntry

/// Trägt das Ergebnis von `setEntryPayee` in den Zustand ein (ledger-fxt09): die Zeile bekommt den
/// Payee, die Auswahl dieser Buchung schließt. Filter und
/// Sortierung nach Payee gehen über `applyEntryChange` mit (ledger-mmh7k). Nach einer
/// Änderung laden die Payees der Auswahl beim nächsten Öffnen neu. Rein.
let applyPayeeResult (entryId: Guid) (outcome: PayeeOutcome) (model: Model) : Model =
    let cleared =
        { model with
            PayeeRows = model.PayeeRows |> Map.remove entryId
            PayeeEdit = model.PayeeEdit |> Option.filter (fun edit -> edit.PayeeEntryId <> entryId)
            PayeeChoices = (if outcome.PayeeChange = PayeeChanged then NotAsked else model.PayeeChoices)
            PayeeChoicesGeneration =
                if outcome.PayeeChange = PayeeChanged then model.PayeeChoicesGeneration + 1 else model.PayeeChoicesGeneration }
    match findEntry cleared entryId with
    | None -> cleared
    | Some entry ->
        changeEntry
            entry
            { entry with
                Payee = outcome.CurrentPayee }
            cleared

/// Die Antwort der Payee-Auswahl, gebunden an die Lade-Nummer beim Start der Abfrage. Eine Änderung
/// zählt die Nummer weiter: eine Antwort von davor setzt die alte Liste nicht zurück.
let payeeChoicesAnswer (model: Model) : Result<LedgerPayeeSuggestion list, string> -> Msg =
    let generation = model.PayeeChoicesGeneration
    fun result -> PayeeChoicesLoaded (generation, result)

/// Der Umfang der Payee-Auswahl (ledger-k4d2r): in „Alle im Budget“ nur die Konten im Budget, sonst das ganze
/// Kassenbuch. Das Durchgehen geht über alle Konten, unabhängig von der Sicht dahinter. Rein.
let payeeChoicesScope (model: Model) : LedgerAccountScope =
    match model.SelectedFilter, model.Review with
    | Some AllAccounts, None -> OnlyBudgetAccounts
    | _ -> EveryAccount

/// Die Abfrage der Payee-Auswahl: die Konten aus `scope`, ohne Filter und ohne gelöschte Buchungen.
let payeeChoicesQuery (scope: LedgerAccountScope) : LedgerPayeeSuggestionQuery = {
    AccountId = None
    Scope = scope
    IncludeDeleted = false
    OnlyNeedsReview = false
    QuestionFor = None
    WithoutCategory = false
    CategoryIds = []
    DateFrom = None
    DateTo = None
    Search = None
    AmountMin = None
    AmountMax = None
    AmountDirection = AllDirections
}

/// Anfrage und Antwort der Payee-Auswahl, wie `RunLoadPayeeChoices` sie absetzt: der Umfang, für den die Auswahl zuletzt
/// geöffnet wurde. Rein.
let payeeChoicesRequest
    (model: Model)
    : LedgerPayeeSuggestionQuery * (Result<LedgerPayeeSuggestion list, string> -> Msg) =
    payeeChoicesQuery model.PayeeChoicesScope, payeeChoicesAnswer model

/// Trägt das Ergebnis von `setEntrySplits` in den Zustand ein (ledger-pafkp). `lines` sind die
/// geschickten Zeilen: eine Zeile hebt die Aufteilung auf (die Buchung trägt dann diese
/// Kategorie), mehrere teilen auf oder ersetzen die Zeilen. Die Zeile bleibt an ihrem Platz und
/// ungeprüft, sie wird über `LedgerEntryView.Id` ersetzt. Filter und Sortierung verhalten sich
/// wie bei der Kategorieänderung. `amount`: der neue Betrag bei "Betrag und
/// Aufteilung" (ADR 0092 Punkt 3); Summe und Betragsfilter rechnen dann mit ihm (ledger-mmh7k). Rein.
let private applySplitResult
    (entryId: Guid)
    (lines: TransactionSplit list)
    (amount: Money option)
    (outcome: CategoryChangeOutcome)
    (model: Model)
    : Model =
    let cleared =
        { model with
            CategoryRows = model.CategoryRows |> Map.remove entryId
            SplitEditor =
                (match model.SplitEditor with
                 | Some editor when editor.EntryId = entryId -> None
                 | other -> other) }
    match findEntry cleared entryId with
    | None -> applyChangedEntries outcome cleared
    | Some entry ->
        if outcome.Change = CategoryUnchanged then
            cleared
        else
            let liveName (id: YnabCategoryId) (name: string) =
                categoryOfId cleared (Some id) |> Option.map (fun c -> c.Name) |> Option.defaultValue name
            let groupOf (id: YnabCategoryId) = categoryOfId cleared (Some id) |> Option.map (fun c -> c.GroupName)
            let updated =
                match lines with
                | [ single ] ->
                    let category =
                        match single.Target with
                        | ToCategory (id, name) -> Some (id, liveName id name)
                        | _ -> None
                    { entry with
                        Splits = []
                        SplitCategoryGroupNames = Map.empty
                        CategoryId = category |> Option.map (fun (YnabCategoryId g, _) -> g)
                        CategoryName = category |> Option.map snd
                        CategoryGroupName = category |> Option.bind (fun (id, _) -> groupOf id) }
                | many ->
                    let renamed =
                        many
                        |> List.map (fun s ->
                            match s.Target with
                            | ToCategory (id, name) -> { s with Target = ToCategory (id, liveName id name) }
                            | _ -> s)
                    let groups =
                        renamed
                        |> List.choose (fun s ->
                            match s.Target with
                            | ToCategory (id, _) -> groupOf id |> Option.map (fun g -> (let (YnabCategoryId guid) = id in guid), g)
                            | _ -> None)
                        |> Map.ofList
                    { entry with
                        Splits = renamed
                        SplitCategoryGroupNames = groups
                        CategoryId = None
                        CategoryName = None
                        CategoryGroupName = None }
            let updated = match amount with Some a -> { updated with Amount = a } | None -> updated
            // Zeile, Detail, Summe, Filter und Sortierschlüssel (ADR 0055 Punkt 9) über den gemeinsamen Weg.
            applyChangedEntries outcome (changeEntry entry updated cleared)

/// Die Sperrgruppen je Buchung (ledger-smv1s): Befehle derselben Gruppe zur selben Buchung laufen nie
/// gleichzeitig, sonst gewinnt die zuletzt eintreffende Antwort und die Zeile zeigt einen falschen Stand.
type private RowLock =
    /// Kategorie, Übertrag und Split teilen `CategoryRows` (ein Split ändert die Kategorie), dazu die Wahl einer Regel
    /// (`RuleChoices`) bis zum Ende ihres zweiten Schritts.
    | CategoryLock
    /// Prüfvermerk aus Liste, Detail und Wisch, dazu „Passt, weiter“ im Durchgehen.
    | ReviewMarkLock
    | QuestionLock
    | MemoLock
    | AmountLock

/// Läuft für die Buchung ein Aufruf ihrer Sperrgruppe?
let private rowBusy (lock: RowLock) (model: Model) (entryId: Guid) : bool =
    match lock with
    | CategoryLock -> categoryBusy model entryId
    | ReviewMarkLock ->
        (model.ReviewMarkRows |> Map.tryFind entryId) = Some ReviewMarkSending
        || model.Review |> Option.exists (fun r -> r.Confirming = Some entryId)
    | QuestionLock -> (model.QuestionRows |> Map.tryFind entryId) = Some QuestionSending
    | MemoLock -> (model.MemoRows |> Map.tryFind entryId) = Some MemoSending
    | AmountLock -> (model.AmountRows |> Map.tryFind entryId) = Some AmountSending

/// Führt einen Start-Zweig nur aus, wenn in der Sperrgruppe der Buchung nichts läuft. Gesperrt bleibt
/// alles still: Modell gleich, kein Befehl, kein Toast.
let private whenRowIdle
    (lock: RowLock)
    (entryId: Guid)
    (model: Model)
    (start: unit -> Model * Cmd<Msg> * ExternalMsg)
    : Model * Cmd<Msg> * ExternalMsg =
    if rowBusy lock model entryId then model, Cmd.none, NoOp else start ()

/// Nimmt den abgelehnten Speicherversuch des offenen Sheets „Betrag“ zurück; ein laufender Aufruf und ein unklarer Ausgang
/// bleiben (bis zum Speichern oder Abbrechen, ledger-y73w7).
let private clearAmountSaveFailure (model: Model) : Model =
    match model.AmountEdit with
    | Some edit ->
        match model.AmountRows |> Map.tryFind edit.AmountEntryId with
        | Some (AmountCommandFailed line) when not (FailureLine.isUnclear line) -> { model with AmountRows = model.AmountRows |> Map.remove edit.AmountEntryId }
        | _ -> model
    | None -> model

/// Ändert den Entwurf des offenen Editors. Jede Eingabe nimmt eine Ablehnung zurück (ledger-ng110), ein unklarer Ausgang bleibt
/// (ledger-y73w7).
let private editSplit (f: SplitEditor.SplitEditorState -> SplitEditor.SplitEditorState) (model: Model) : Model =
    match model.SplitEditor with
    | Some editor when not (rowBusy CategoryLock model editor.EntryId) ->
        { model with SplitEditor = Some (f { editor with SaveError = editor.SaveError |> Option.filter FailureLine.isUnclear }) }
    | _ -> model

/// Ein gescheiterter Befehl als Toast bzw. Meldung der Leiste, wo es keinen genaueren Platz gibt: die Ablehnung als Satz
/// wie bisher, der unklare Ausgang gelb.
let private failureToast (line: FailureLine) : ExternalMsg =
    if FailureLine.isUnclear line then PostFeedback (FailureLine.note line)
    else ShowToast (FailureLine.sentence line, ToastError)

/// Ein gescheitertes Speichern (ledger-ng110, §7.13): steht der Editor der Buchung noch offen, kommt die Meldung in
/// den Editor und kein Toast; ist er zur Antwort schon zu, meldet sie der Toast.
let private splitSaveFailed (entryId: Guid) (line: FailureLine) (model: Model) : Model * Cmd<Msg> * ExternalMsg =
    let cleared = { model with CategoryRows = model.CategoryRows |> Map.remove entryId }
    match cleared.SplitEditor with
    | Some editor when editor.EntryId = entryId ->
        { cleared with SplitEditor = Some { editor with SaveError = Some line } }, Cmd.none, NoOp
    | _ -> cleared, Cmd.none, failureToast line

/// Setzt die Bestätigung am Feld (ersetzt eine stehende, ledger-p5y9s) und beendet ihr Leuchten nach
/// `detailNoteFlashMs`.
let private postDetailNote (note: DetailNote) (model: Model) : Model * Cmd<Msg> =
    let version = model.DetailNoteVersion + 1
    let timer =
        if note.Flashing then
            Cmd.OfAsync.perform (fun () -> async { do! Async.Sleep detailNoteFlashMs }) () (fun () -> DetailNoteFlashEnded version)
        else
            Cmd.none
    { model with DetailNote = Some { note with Version = version }; DetailNoteVersion = version }, timer

/// Meldet nach dem Ort (`detailNoteRoute`): am Feld, in der Leiste (am PC Toast) oder auf der Karte des Durchgehens
/// wie bisher (`onCard`, ledger-pz5wv).
let private reportDetailNote
    (route: DetailNoteRoute)
    (note: DetailNote)
    (onCard: ExternalMsg)
    (model: Model, cmd: Cmd<Msg>)
    : Model * Cmd<Msg> * ExternalMsg =
    match route with
    | NoteAtField ->
        let model', timer = postDetailNote note model
        model', Cmd.batch [ cmd; timer ], NoOp
    | NoteOnReviewCard -> model, cmd, onCard
    | NoteInBar -> model, cmd, PostFeedback (detailNoteBar note)

/// Wie `reportDetailNote` für den Split-Editor, der nur in „Details“ steht: Schließt Esc im Durchgehen „Details“, bevor
/// die Antwort kommt, steht sie in der Zeile unter „Passt, weiter“ (`withDetailNoteLine`), kein Toast.
let private reportSplitNote (route: DetailNoteRoute) (note: DetailNote) (model: Model, cmd: Cmd<Msg>) : Model * Cmd<Msg> * ExternalMsg =
    match route, model.Review with
    | NoteOnReviewCard, Some review -> { model with Review = Some (withDetailNoteLine note review) }, cmd, NoOp
    | _ -> reportDetailNote route note NoOp (model, cmd)

/// Der Editor dieser Buchung kam über „Aufteilen“ auf der Karte, und ihr Detail steht noch über der Karte
/// (ledger-k7e3s): sein Ausgang schließt das Detail mit. Rein.
let private splitClosesDetail (model: Model) (entryId: Guid) : bool =
    match model.Review with
    | Some review -> review.DetailShown && review.SplitFromCard = Some entryId && isReviewCard model entryId
    | None -> false

/// Die Bestätigung dieser Buchung endet: „Rückgängig“ gelang oder eine neue Aktion auf ihrem Feld beginnt.
let private clearDetailNote (entryId: Guid) (model: Model) : Model =
    match model.DetailNote with
    | Some note when note.EntryId = entryId -> { model with DetailNote = None }
    | _ -> model

/// Das Feld der stehenden Bestätigung dieser Buchung: dort steht auch der Fehler einer Rücknahme. Ohne Bestätigung
/// „Kategorie“.
let private detailNoteFieldOf (model: Model) (entryId: Guid) : DetailNoteField =
    model.DetailNote
    |> Option.filter (fun note -> note.EntryId = entryId)
    |> Option.map (fun note -> note.Field)
    |> Option.defaultValue AtCategory

/// Nach einer gelungenen Rücknahme: im offenen Detail steht der alte Wert im Feld, auf der Karte des Durchgehens auf der
/// Karte (dort gibt es keinen Toast, ledger-pz5wv Abschnitt 5), beide ohne Meldung. Ist das Detail zu, meldet es der
/// Toast (`closedText`, ledger-enjex).
let private restoredAtField
    (route: DetailNoteRoute)
    (changed: bool)
    (closedText: string)
    (model: Model, cmd: Cmd<Msg>)
    : Model * Cmd<Msg> * ExternalMsg =
    model, cmd, (if changed && route = NoteInBar then ShowToast (closedText, ToastSuccess) else NoOp)

/// Ein Befehl auf Memo, Betrag, Payee oder Rückfrage scheiterte (ledger-enjex, Muster `categoryCommandFailed`). Im offenen
/// Detail steht `note` (rot abgelehnt, gelb unklar) unter dem Feld, ohne Toast und ohne zweite Zeile in der Hinweisleiste
/// (`clearRow`). Sonst trägt die Zeile den Fehler (`failRow`) und die Leiste meldet ihn (am PC der Toast); die Karte des
/// Durchgehens ohne „Details“ meldet wie bisher (`onCard`, ledger-pz5wv).
let private fieldCommandFailed
    (entryId: Guid)
    (note: DetailNote)
    (failRow: Model -> Model)
    (clearRow: Model -> Model)
    (onCard: ExternalMsg)
    (model: Model)
    : Model * Cmd<Msg> * ExternalMsg =
    match detailNoteRoute model entryId with
    | NoteAtField ->
        let model', timer = postDetailNote note (clearRow model)
        model', timer, NoOp
    | NoteOnReviewCard -> failRow model, Cmd.none, onCard
    | NoteInBar -> failRow model, Cmd.none, PostFeedback (detailNoteBar note)

/// Der Name eines Übertrag-Ziels einer Split-Zeile aus der Sicht „Übertragsziele“ (ledger-pjqs6).
let private splitTargetNameOf (model: Model) (id: LedgerAccountId) : string option =
    match model.TransferTargets with
    | Success targets -> targets |> List.tryFind (fun t -> t.AccountId = id) |> Option.map (fun t -> t.Name)
    | _ -> None

/// Lädt die Sicht „Übertragsziele“ (Detail, „Neue Buchung“, Split-Editor), wenn sie weder da ist noch lädt.
let private loadTransferTargets (model: Model) : Cmd<Msg> =
    match model.TransferTargets with
    | Success _ | Loading -> Cmd.none
    | _ -> Cmd.ofMsg RunLoadTransferTargets

/// Die Auswahl als Stapel-Auftrag an den Server (ledger-nhwrt). `Picked`: die Ids der
/// gewählten Zeilen. `AllExcept`: der ganze Treffer als Seitenanfrage (derselbe Filter wie
/// die Liste, Seite 0, ohne lokalen Versatz) plus die abgewählten Ids; der Server löst ihn
/// auf, weil der Client die Ids nicht geladener Buchungen nicht kennt. `None` ohne Auswahl.
let reviewMarkBatchSelection (model: Model) : ReviewMarkBatchSelection option =
    let filter = model.SelectedFilter |> Option.defaultValue AllAccounts
    match model.Selection with
    | NoSelection -> None
    | Picked ids when Set.isEmpty ids -> None
    | Picked ids -> Some (BatchPicked (Set.toList ids))
    | AllExcept excluded ->
        let query = { buildPageQuery model filter 0 with LocallyRemoved = 0 }
        Some (BatchAllExcept (query, Set.toList excluded))

/// Trägt das Ergebnis von "Geprüft" für die Auswahl in die geladene Liste und das offene Detail ein
/// (ledger-mmh7k): die Auswahl endet (samt Auswahl-Modus), jede geänderte Zeile ist nicht mehr zu prüfen,
/// der Zähler "Zu prüfen" sinkt um die Zahl der geänderten
/// Buchungen. Bei aktivem Chip verlassen die Zeilen die Liste
/// (`LocallyRemoved` steigt um ihre Zahl, Treffer und Summe sinken). Das zweite Ergebnis
/// sagt, ob die Liste nachzuladen ist: bei aktivem Chip waren geänderte Buchungen nie
/// geladen (`AllExcept`), der Versatz der nächsten Seite stimmt dann nur nach dem Nachladen.
/// Rein, ohne Proxy.
let private applyReviewMarkBatch (outcome: ReviewMarkBatchOutcome) (model: Model) : Model * bool =
    let changedCount = List.length outcome.Changed
    let ended = {
        model with
            Selection = NoSelection
            SelectionAnchor = None
            SelectionMode = false
            BatchRunning = None
            NeedsReviewCount = max 0 (model.NeedsReviewCount - changedCount)
    }
    let changeById = outcome.Changed |> List.map (fun c -> c.EntryId, c) |> Map.ofList
    // Das offene Detail zeigt den neuen Stand, auch für eine Buchung, die unter `AllExcept` nie geladen war oder die
    // bei aktivem Chip die Liste verlässt (ledger-mmh7k, ADR 0096 Punkt 2).
    let ended =
        match ended.DetailFor |> Option.bind (fun d -> changeById |> Map.tryFind d.Id |> Option.map (fun c -> d, c)) with
        | Some (detail, _) -> { ended with DetailFor = Some { detail with NeedsReview = false } }
        | None -> ended
    match ended.Entries with
    | Success entries ->
        let updated =
            entries
            |> List.map (fun e ->
                match changeById |> Map.tryFind e.Id with
                | Some _ -> { e with NeedsReview = false }
                | None -> e)
        let loadedChanged = entries |> List.filter (fun e -> changeById |> Map.containsKey e.Id) |> List.length
        let unloadedChanged = changedCount - loadedChanged
        let leaving =
            if ended.OnlyNeedsReview then
                updated |> List.filter (fun e -> changeById |> Map.containsKey e.Id)
            else
                []
        let leavingIds = leaving |> List.map (fun e -> e.Id) |> Set.ofList
        let remaining = updated |> List.filter (fun e -> not (leavingIds.Contains e.Id))
        let leavingAmount = leaving |> List.filter (fun e -> e.Removal.IsNone) |> List.sumBy (fun e -> e.Amount.Amount)
        let focus =
            leaving
            |> List.fold (fun (state: Guid option * LedgerEntryView list) e ->
                let focus', list = state
                focusAfterRemoval list e.Id focus', list |> List.filter (fun x -> x.Id <> e.Id))
                (ended.FocusedRow, entries)
            |> fst
        let totalCount =
            if ended.OnlyNeedsReview then max 0 (ended.TotalCount - List.length leaving - unloadedChanged)
            else ended.TotalCount
        let model' = {
            ended with
                Entries = Success remaining
                TotalCount = totalCount
                TotalAmount = { ended.TotalAmount with Amount = ended.TotalAmount.Amount - leavingAmount }
                LocallyRemoved = ended.LocallyRemoved + List.length leaving
                FocusedRow = focus
                HasMoreEntries = List.length remaining < totalCount
        }
        model', (ended.OnlyNeedsReview && unloadedChanged > 0)
    | _ -> ended, false

/// Trägt das Ergebnis von "Kategorie setzen" für die Auswahl (oder einer Gruppe der Rücknahme)
/// in die geladene Liste ein (ledger-w29y6). `target`: die Kategorie, auf die der Befehl
/// gesetzt hat (`None`: ohne Kategorie). Die Auswahl endet samt Auswahl-Modus und Picker.
/// Jede geänderte geladene Zeile trägt die neue Kategorie; fällt sie aus
/// dem aktiven Filter, bleibt sie ausgegraut stehen (`applyFilterEffect`), eine Rücknahme macht
/// sie wieder zum Treffer. Ändert sich der Schlüssel der Sortierung (`SortByCategory`), oder
/// waren geänderte Buchungen nie geladen (`AllExcept`) und ein Kategorie-Filter ist aktiv,
/// ist die Liste veraltet (`OrderStale`) und Trefferzahl und Summe werden neu geholt
/// (`RunRefreshTotals`), ebenso, wenn eine Buchung ihre Kategorie bekam oder verlor (ohne `OrderStale`). Available wird
/// nicht fortgeschrieben, die Kategorien laden danach
/// unbedingt neu. Rein, ohne Proxy.
let private applyCategoryBatch
    (target: CategoryChoice option)
    (outcome: CategoryBatchOutcome)
    (model: Model)
    : Model * Cmd<Msg> =
    let ended = {
        model with
            Selection = NoSelection
            SelectionAnchor = None
            SelectionMode = false
            BatchCategoryPickerOpen = false
            BatchRunning = None
    }
    let changedCount = List.length outcome.Changed
    let targetId = target |> Option.map (fun t -> t.CategoryId)
    let category = categoryOfId ended targetId
    let changeById = outcome.Changed |> List.map (fun c -> c.EntryId, c) |> Map.ofList
    let loaded =
        match ended.Entries with
        | Success entries -> entries |> List.filter (fun e -> changeById |> Map.containsKey e.Id)
        | _ -> []
    let update (e: LedgerEntryView) : LedgerEntryView =
        { e with
            CategoryId = targetId |> Option.map (fun (YnabCategoryId g) -> g)
            CategoryName =
                category
                |> Option.map (fun c -> c.Name)
                |> Option.orElse (target |> Option.map (fun t -> t.CategoryName))
            CategoryGroupName = category |> Option.map (fun c -> c.GroupName) }
    let updatedById = loaded |> List.map (fun e -> e.Id, update e) |> Map.ofList
    // Das Detail zieht mit, auch wenn die Zeile nicht geladen ist (wie `applyQuestionBatch`, ledger-mmh7k).
    let withDetail =
        { ended with
            DetailFor =
                ended.DetailFor
                |> Option.map (fun d -> if changeById |> Map.containsKey d.Id then update d else d) }
    let withRows =
        match withDetail.Entries with
        | Success entries ->
            { withDetail with
                Entries = Success (entries |> List.map (fun e -> updatedById |> Map.tryFind e.Id |> Option.defaultValue e)) }
        | _ -> withDetail
    let isOnBudget = accountOnBudget withRows.Accounts
    let filtered = updatedById |> Map.toList |> List.fold (fun m (_, e) -> applyFilterEffect isOnBudget e m) withRows
    let unloadedChanged = changedCount - List.length loaded
    let sortKeyMoved = changedCount > 0 && (effectiveSort filtered).Field = SortByCategory
    let totalsStale = unloadedChanged > 0 && categoryFilterActive filtered.Filters
    let stale = sortKeyMoved || totalsStale
    let finalModel = if stale then { filtered with OrderStale = true } else filtered
    let countsMoved = outcome.Changed |> List.exists (fun c -> uncategorizedMoved c.Previous targetId)
    let refresh = if stale || countsMoved then Cmd.ofMsg RunRefreshTotals else Cmd.none
    // Die Buchung im offenen Detail liest neu wie nach einer einzelnen Änderung (ledger-etfe2).
    let detail =
        match finalModel.DetailFor with
        | Some d when changeById.ContainsKey d.Id -> afterBookingChange OnlyThisEntry d.Id finalModel
        | _ -> Cmd.none
    finalModel, Cmd.batch [ refresh; detail; (if changedCount > 0 then Cmd.ofMsg LoadCategories else Cmd.none) ]

/// Trägt das Ergebnis eines Sammelbefehls zur Rückfrage (oder seiner Rücknahme) in die geladene Liste ein (ledger-y54gr,
/// ledger-p2hd0): jede geänderte Buchung bekommt die Frage aus der Antwort (`setQuestion`), auch die im offenen Detail.
/// `endSelection`: die Auswahl endet samt Auswahl-Modus (die Aktion selbst); die Rücknahme lässt eine neue Auswahl
/// stehen. Eine nicht geladene Buchung steht vielleicht auf einem Konto außerhalb der gewählten Sicht, und die Antwort
/// nennt kein Konto: dann holt der Folgebefehl die Zähler neu (`RunRefreshTotals`). Rein, ohne Proxy.
let private applyQuestionBatch
    (endSelection: bool)
    (outcome: QuestionBatchOutcome)
    (model: Model)
    : Model * Cmd<Msg> =
    let ended =
        if endSelection then
            { model with
                Selection = NoSelection
                SelectionAnchor = None
                SelectionMode = false
                BatchRunning = None }
        else
            { model with BatchRunning = None }
    let loadedIds =
        match ended.Entries with
        | Success entries -> entries |> List.map (fun e -> e.Id) |> Set.ofList
        | _ -> Set.empty
    let applied = outcome.Changed |> List.fold (fun m change -> setQuestion change.Undo.EntryId change.Question m) ended
    let detail =
        match applied.DetailFor with
        | Some d when outcome.Changed |> List.exists (fun c -> c.Undo.EntryId = d.Id) -> afterEntryChange d.Id applied
        | _ -> Cmd.none
    let refresh =
        if outcome.Changed |> List.exists (fun c -> not (loadedIds.Contains c.Undo.EntryId)) then Cmd.ofMsg RunRefreshTotals
        else Cmd.none
    applied, Cmd.batch [ refresh; detail ]

/// Was das Filter-Sheet unter 1024 px zeigt (ledger-npqcb): bei offenem Sheet die Sortierung, die Kategorie- oder die
/// Zeitraum-Auswahl an Stelle der Filter, sonst die Filter.
let filterSheetView (model: Model) : FilterSheetView =
    if not model.FilterSheetOpen then FilterSheetClosed
    elif model.SortSheetOpen then FilterSheetSort
    else
        match model.OpenPopover with
        | Some CategoryChip -> FilterSheetCategory
        | Some DateChip -> FilterSheetDate
        | _ -> FilterSheetFilters

/// Gehört Esc unter 1024 px (`panelViewport = false`) dem offenen Sheet statt der Seite (design-system-b4k7r, §7.8
/// Punkt 6)? „Konto“, die eigene Sortierung und „Abrufen“ kennt die Kette von `EscapePressed` nicht. Nähme die Seite die
/// Taste, bliebe das Sheet offen, und sie träfe, was darunter liegt. Lässt sie sie liegen, schließt der Browser das Sheet.
let sheetOwnsEscape (panelViewport: bool) (fetchOpen: bool) (model: Model) : bool =
    not panelViewport
    && (fetchOpen || model.AccountSheetOpen || (model.SortSheetOpen && not model.FilterSheetOpen))

/// Sind die Tasten der Liste gerade aus? Ein offenes Filter-Popover, ein offenes Sheet und die Frage zur
/// angefangenen Buchung gehören der Tastatur; ein offenes Seitenpanel nicht, es folgt der Markierung
/// (ledger-q1hw2, ADR 0053 Punkt 5).
let private keyboardBlocked (model: Model) : bool =
    model.CaptureQuestion.IsSome
    || model.OpenPopover.IsSome
    || model.FilterSheetOpen
    || model.BatchCategoryPickerOpen
    || model.AskMenu.IsSome
    || model.CategoryPickerFor.IsSome
    || model.SplitEditor.IsSome
    || model.MemoEdit.IsSome
    || model.AmountEdit.IsSome
    || model.PayeeEdit.IsSome
    || (model.DetailFor.IsSome && model.DetailForm = DetailSheet)

/// Öffnet das Detail für `entry`: markiert die Zeile, setzt die Historie auf "lädt" und
/// stößt ihren Abruf an. Wechselt ein offenes Panel auf eine andere Buchung, läuft derselbe
/// Weg.
// ============================================
// Neue Buchung (ledger-at63w)
// ============================================

/// Das Konto des Kassenbuch-Filters, wenn genau eines gewählt ist.
let captureFilterAccount (model: Model) : Guid option =
    match model.SelectedFilter with
    | Some (OneAccount id) -> Some id
    | _ -> None

/// Lässt sich die Kategorie der Buchung ändern (Picker öffnen, Kategorie oder Übertragsziel setzen)? Nicht bei einer
/// Sperre (`categoryLockFor`) und nie auf einem Konto außerhalb des Budgets (ledger-hhgab). Rein.
let categoryChangeable (model: Model) (entry: LedgerEntryView) : bool =
    categoryLockFor entry = CategoryEditable && not (entryOutsideBudget (accountOnBudget model.Accounts) entry)

/// Womit das Regel-Formular aus dieser Buchung vorbelegt wird (`ruleSeedFor`); `None` auch auf einem Konto außerhalb
/// des Budgets: eine Regel vergibt eine Kategorie, dort gibt es keine (ledger-hhgab). Rein.
let ruleSeedIn (model: Model) (entry: LedgerEntryView) : (string * YnabCategoryId option) option =
    if entryOutsideBudget (accountOnBudget model.Accounts) entry then None else ruleSeedFor entry

let expectFromEntryLabel = "Jeden Monat erwarten"
let expectedAlreadyLabel = "Wird jeden Monat erwartet"

/// Die Zeile zur erwarteten Einnahme im Detail (budgeting-sctz7, ADR 0127 Punkt 5): an einem Eingang mit Payee auf einem
/// Konto im Budget, nicht an einem Übertrag und nicht an einer Buchung, die nicht mehr zählt. Ist der Payee schon
/// hinterlegt, heißt sie anders und öffnet das Bearbeiten. Solange die hinterlegten nicht gelesen sind, fehlt die Zeile:
/// sie böte sonst an, was es schon gibt. Rein.
let expectedRowFor (model: Model) (entry: LedgerEntryView) : ExpectedRow option =
    match model.ExpectedPayees, payeeKey entry.Payee with
    | Some payees, Some key when
        entry.Amount.Amount > 0m
        && not entry.IsTransfer
        && entry.Removal.IsNone
        && not (entryOutsideBudget (accountOnBudget model.Accounts) entry) ->
        Some
            { Label = (if payees.Keys.Contains key then expectedAlreadyLabel else expectFromEntryLabel)
              Flashing = (payees.Flashing = Some key) }
    | _ -> None

/// Die Konten, auf denen das Formular erfasst: die gespiegelten der Sicht „Übertragsziele“, dahinter alle offenen
/// BB-eigenen, ohne das Import-Konto (`bookingAccounts`, ledger-fb961, ledger-zhcmq). Leer, solange Konten oder Sicht
/// fehlen.
let captureAccounts (model: Model) (defaults: LedgerBookingDefaults) : LedgerAccountView list =
    match model.Accounts, model.TransferTargets with
    | Success view, Success targets -> bookingAccounts view.Accounts targets defaults.ImportAccountId
    | _ -> []

/// Was die Konto-Auswahl zeigt (ledger-vf6z5). Ein Ladefehler geht vor dem Laden, damit die Liste nicht "lädt",
/// wenn nichts mehr lädt. Rein.
let captureAccountChoice (model: Model) (capture: Capture.CaptureState) : Capture.CaptureAccountList =
    match capture.Defaults, model.Accounts, model.TransferTargets with
    | Failure _, _, _
    | _, Failure _, _
    | _, _, Failure _ -> Capture.CaptureAccountsFailed
    | Success defaults, Success _, Success _ ->
        match captureAccounts model defaults with
        | [] -> Capture.NoBookableAccount
        | accounts -> Capture.BookableAccounts accounts
    | _ -> Capture.CaptureAccountsLoading

let private captureAccountIds (model: Model) (defaults: LedgerBookingDefaults) : Guid list =
    captureAccounts model defaults |> List.map (fun a -> a.Id)

/// Setzt das vorbelegte Konto nach, sobald Vorbelegung und Konten da sind.
let private withCaptureDefaultAccount (model: Model) : Model =
    match model.Capture with
    | Some capture ->
        match capture.Defaults with
        | Success defaults ->
            let form =
                Capture.withDefaultAccount
                    (accountOnBudget model.Accounts)
                    defaults
                    capture.FilterAccount
                    (captureAccountIds model defaults)
                    capture.Form
            { model with Capture = Some { capture with Form = form } }
        | _ -> model
    | None -> model

/// Ändert das offene Formular; ohne Formular bleibt alles, wie es ist.
let private updateCaptureForm (change: Capture.CaptureForm -> Capture.CaptureForm) (model: Model) : Model =
    match model.Capture with
    | Some capture -> { model with Capture = Some { capture with Form = change capture.Form } }
    | None -> model

/// Das Formular ohne Fehler, vor einem neuen Aufruf.
let private withoutCaptureErrors (capture: Capture.CaptureState) : Capture.CaptureState =
    { capture with AmountError = None; AccountError = None; SubmitFailure = None }

/// Startet "Buchung anlegen" aus dem Formular, oder zeigt die Fehler, die der Client schon kennt, am Feld
/// (Styleguide §5, ledger-vf6z5). Ein Betragsfehler, sonst ein fehlendes Datum, holt den Fokus ins Feld und rollt die
/// Meldung ins Bild.
let private submitCapture (capture: Capture.CaptureState) (model: Model) : Model * Cmd<Msg> * ExternalMsg =
    match Capture.captureRequest capture with
    | Ok request ->
        { model with Capture = Some { withoutCaptureErrors capture with Saving = true } },
        Cmd.ofMsg (RunSubmitCapture request),
        NoOp
    | Error errors ->
        { model with
            Capture =
                Some { capture with AmountError = errors.AmountMessage; AccountError = errors.AccountMessage; SubmitFailure = None } },
        (if errors.AmountMessage.IsSome then Cmd.ofMsg RevealCaptureAmountError
         elif errors.DateInvalid then Cmd.ofMsg RevealCaptureDateError
         else Cmd.none),
        NoOp

/// Die Meldung nach „Buchung löschen“, wenn die Buchung nicht in der geladenen Liste steht (über die Route geöffnet,
/// Filter, Durchgehen): am Handy die Leiste, am PC der Toast, je mit „Rückgängig“ (ledger-k68sd). Steht sie in der
/// Liste, meldet die Zeile am Platz (`DeletedRow`) und es gibt keine Meldung.
let entryDeletedFeedback (payee: string option) (entryId: Guid) : FeedbackNote =
    { Tone = FeedbackOk
      Action = "Gelöscht"
      Detail = Some (payee |> Option.defaultValue "ohne Payee")
      Act = Some { Label = undoToastLabel; Kind = UndoDeleteEntry entryId } }

/// Das Wiederherstellen ist gescheitert und es gibt keine Zeile am Platz: rot oder gelb am Meldungsplatz, „Rückgängig“
/// bleibt zum erneuten Versuch (ledger-k68sd).
let entryRestoreFailedFeedback (line: FailureLine) (entryId: Guid) : FeedbackNote =
    { FailureLine.note line with
        Act = Some { Label = undoToastLabel; Kind = UndoDeleteEntry entryId } }

/// Die Zeile am Platz für diese Buchung, wenn sie in der geladenen Liste steht, sonst `None` (dann meldet die Leiste
/// bzw. der Toast). Im Durchgehen gibt es keine Liste (ledger-k68sd).
let deletedRowFor (model: Model) (entryId: Guid) : DeletedEntryRow option =
    match model.Review, model.Entries with
    | None, Success rows ->
        rows
        |> List.tryFindIndex (fun e -> e.Id = entryId)
        |> Option.map (fun index ->
            { Entry = rows.[index]
              Index = index
              Before = rows |> List.tryItem (index + 1) |> Option.map (fun e -> e.Id)
              Phase = DeletedRowShown })
    | _ -> None

/// Setzt die gelöschte Buchung an ihren Platz in der Liste (ledger-k68sd): vor die Buchung, die danach kam, sonst an
/// den alten Index. Steht sie noch in der Liste („gelöschte zeigen“), ersetzt der Stand vor dem Löschen sie, es gibt
/// keine zweite Zeile. Rein; die Ansicht zeigt an dieser Stelle die Zeile „gelöscht“, „Rückgängig“ setzt damit die
/// Buchung zurück, bis das Nachladen den Stand des Servers bringt.
let withDeletedPlaced (row: DeletedEntryRow option) (entries: LedgerEntryView list) : LedgerEntryView list =
    match row with
    | None -> entries
    | Some row ->
        let others = entries |> List.filter (fun e -> e.Id <> row.Entry.Id)
        let at =
            row.Before
            |> Option.bind (fun before -> others |> List.tryFindIndex (fun e -> e.Id = before))
            |> Option.defaultValue (min row.Index others.Length)
        List.insertAt at row.Entry others

/// Beendet diese Nachricht die Zeile am Platz einer gelöschten Buchung (ledger-k68sd, R3: bis zur nächsten Aktion)?
/// Aktionen sind Wisch, Neue Buchung, Filter und Sortierung, das Öffnen einer Buchung, Prüfen, Fragen, Auswahl,
/// ein weiteres Löschen und das Verlassen der Seite. Antworten, Nachladen und „Rückgängig“ selbst nicht. Ein Neuaufbau
/// der Liste (`resetEntries`) nimmt die Zeile ohnehin weg.
let endsDeletedRow (msg: Msg) : bool =
    match msg with
    | StartSwipeReviewed _
    | OpenCapture
    | OpenCaptureUnfiltered
    | OpenDetail _
    | OpenFocusedDetail
    | OpenRouteEntry _
    | StartDeleteEntry _
    | StartSetReviewMark _
    | ReviewKeyPressed _
    | AskKeyPressed
    | StartQuestion _
    | StartSelectionMode _
    | ToggleRowSelected _
    | ClickRowCheckbox _
    | ToggleSelectAll
    | ToggleHeaderCheckbox
    | ClickRowWithModifier _
    | StartReviewMarkBatch
    | StartCategoryBatch _
    | StartQuestionBatch _
    | SelectFilter _
    | PresetFilter _
    | PresetQuickFilter _
    | PresetFilters _
    | SetSort _
    | SetSortExactly _
    | ToggleIncludeDeleted
    | ToggleOnlyNeedsReview
    | ToggleWithoutCategory
    | ShowOnlyNeedsReview
    | ShowWithoutCategory
    | ToggleQuestionFilter _
    | FilterByRowPayee _
    | FilterByRowCategory _
    | ApplyCategoryFilter
    | RemoveCategoryFilter
    | ApplyDateFilter
    | RemoveDateFilter
    | CommitSearch _
    | CommitAmountFilter _
    | RemoveAmountFilter
    | SetAmountDirection _
    | RemoveAmountAndDirection
    | ClearAllFilters
    | ReviewOpened
    | QuestionsOpened
    | LedgerLeft -> true
    | _ -> false

/// Setzt alles zurück, was am offenen Detail hängt (Historie samt aufgeklappter, Memo, Betrag, Payee), lässt aber
/// `DetailFor` stehen. Das Kassenbuch schließt darüber das Detail (`closeDetail`), das Durchgehen „Details“, wo die
/// Karte `DetailFor` bleibt (ledger-hme9k).
let clearDetailEdits (model: Model) : Model =
    { closeFieldEdits model with
        History = NotAsked
        HistoryOpenFor = None
        DeleteFailure = None }

/// Schließt das Detail samt allem, was daran hängt: Historie, Sheet "Notiz" und Sheet "Betrag".
/// Jede Stelle, die das Detail schließt, geht hier durch, damit kein offenes Sheet stehen bleibt.
let closeDetail (model: Model) : Model =
    { clearDetailEdits model with DetailFor = None }

/// Was Schließen im Detail dieser Buchung tut (× im Kopf von Sheet und Panel, ledger-hme9k): erst die offene
/// Payee-Auswahl, dann der Betrag, dann das Memo (am Handy Inhalt des Sheets, design-system-x045q), dann der Split-Editor (Entwurf verworfen), sonst das Detail selbst. Die
/// Kategorie-Auswahl im Sheet schließt vorher ihr eigener Rückruf. Esc geht eine eigene Kette (`KeyLeave` in
/// `update`); die Zustände schließen sich heute gegenseitig aus, ein neuer Zustand im Detail gehört in beide.
let detailCloseStep (model: Model) (entry: LedgerEntryView) : Msg =
    if model.PayeeEdit |> Option.exists (fun edit -> edit.PayeeEntryId = entry.Id) then CancelPayeeEdit
    elif model.AmountEdit |> Option.exists (fun edit -> edit.AmountEntryId = entry.Id) then CancelAmountEdit
    elif model.MemoEdit |> Option.exists (fun edit -> edit.MemoEntryId = entry.Id) then CancelMemoEdit
    elif model.SplitEditor |> Option.exists (fun editor -> editor.EntryId = entry.Id) then CloseSplitEditor
    else CloseDetail

/// Hat Roman „Neue Buchung“ angefangen (`Capture.inputStarted`)? Dann schließt kein Detail das Formular still
/// (ledger-p2pgd).
let private captureStarted (model: Model) : bool =
    model.Capture |> Option.exists Capture.inputStarted

/// Zeigt die aktuelle Seite das Formular „Neue Buchung“? Der Tab „Positionen“ im Kassenbuch hat keinen Platz dafür.
let private captureVisible (model: Model) : bool =
    match model.Capture |> Option.map (fun c -> c.Place) with
    | Some Capture.InLedger -> not (positionsOpen model)
    | Some Capture.OnOverview -> true
    | Some Capture.OffPage
    | None -> false

/// Fragt BB vor dem Öffnen eines Details „Angefangene Buchung verwerfen?“ (ledger-p2pgd)? Während „Buchung anlegen“
/// läuft, nicht: das Formular bleibt dann ohnehin stehen, bis die Antwort da ist.
let private asksBeforeDetail (model: Model) : bool =
    captureStarted model && model.Capture |> Option.forall (fun c -> not c.Saving)

/// Was ein Klick auf eine Zeile am PC auslöst (§7.7, ledger-cnaz3): Strg oder Cmd nimmt sie in die Auswahl oder
/// heraus, Umschalt wählt den Bereich ab dem Anker, ein Klick ohne Taste öffnet das Detail. Ein Klick ohne Taste auf
/// die Zeile, deren Detail im Panel offen ist (`openInPanel`), schickt den Schließschritt wie „‹ Übersicht“ und ✕
/// (ledger-dxxj7); bei laufender Auswahl (`selectionRunning`) bleibt es bei `OpenDetail`, das dann nur die Fokuszeile
/// setzt. Rein, damit die Wahl unter .NET prüfbar ist.
let rowClickMsg
    (openInPanel: Guid option)
    (selectionRunning: bool)
    (closeStep: LedgerEntryView -> Msg)
    (entry: LedgerEntryView)
    (keys: Client.DesignSystem.Table.RowClickKeys)
    : Msg =
    if keys.CtrlOrMeta then ClickRowWithModifier (entry.Id, ToggleRow)
    elif keys.Shift then ClickRowWithModifier (entry.Id, RangeToRow)
    elif not selectionRunning && openInPanel = Some entry.Id then closeStep entry
    else OpenDetail entry

/// `rowClickMsg` mit dem Stand des Modells, wie `update` einen `EntryRowClicked` übersetzt: offen im Panel zählt nur
/// ein Detail in Panel-Form außerhalb des Durchgehens und nicht hinter einer angefangenen „Neue Buchung“, laufende
/// Auswahl ist eine nicht leere Auswahl oder der Auswahl-Modus, der Schließschritt ist der von ✕ (`detailCloseStep`).
let rowClickFor (model: Model) (entry: LedgerEntryView) (keys: Client.DesignSystem.Table.RowClickKeys) : Msg =
    let openInPanel =
        if detailPanelOpen model && model.Review.IsNone && not (asksBeforeDetail model) then
            model.DetailFor |> Option.map (fun d -> d.Id)
        else
            None
    rowClickMsg openInPanel (model.SelectionMode || hasSelection model) (detailCloseStep model) entry keys

/// Öffnet „Neue Buchung“; `filterAccount` belegt das Konto vor (der Kassenbuch-Filter, `None` ohne Filter). Ein
/// schon offenes Erfassen bleibt, wie es ist.
let private openCapture (filterAccount: Guid option) (model: Model) : Model * Cmd<Msg> * ExternalMsg =
    match model.Capture with
    | Some _ -> model, Cmd.none, NoOp
    | None ->
        let loadTargets = loadTransferTargets model
        { closeDetail model with
            Capture = Some { Capture.opening with FilterAccount = filterAccount }
            CategoryPickerFor = None
            CategorySuggestions = []
            CategoryCard = None },
        Cmd.batch [
            Cmd.ofEffect (fun dispatch -> dispatch (CaptureIdDrawn (Guid.NewGuid())))
            Cmd.ofMsg RunLoadCaptureDefaults
            loadTargets
            Cmd.ofMsg EnsureCategoriesFresh
        ],
        NoOp

/// Darf der Betrags-Knopf im Kopf das Sheet "Betrag" öffnen? Nicht bei gesperrtem Betrag, nicht
/// solange ein Aufruf zum Betrag läuft, nicht neben einer offenen Eingabe (`entryInputOpen`, ihr Entwurf ginge
/// verloren, ledger-t5qsd) und nicht, solange die Buchung gelöscht wird (ledger-m7mye).
let amountEditOpenable (model: Model) (entry: LedgerEntryView) : bool =
    (amountLockFor (accountOnBudget model.Accounts) entry).IsNone
    && (model.AmountRows |> Map.tryFind entry.Id) <> Some AmountSending
    && not (entryInputOpen model)
    && not (model.DeletingEntries.Contains entry.Id)

/// Darf ein Tipp auf die Payee-Zeile die Payee-Auswahl öffnen? Nicht bei gesperrtem Payee, nicht
/// solange ein Aufruf zum Payee läuft, nicht neben einer offenen Eingabe und nicht, solange die
/// Buchung gelöscht wird (ledger-fxt09).
let payeeEditOpenable (model: Model) (entry: LedgerEntryView) : bool =
    (payeeLockFor entry).IsNone
    && (model.PayeeRows |> Map.tryFind entry.Id) <> Some PayeeSending
    && not (entryInputOpen model)
    && not (model.DeletingEntries.Contains entry.Id)

/// Schließt „alle zeigen“ am Payee das Detail (ledger-zfj78)? Nur unter 1024 px, wo es ein Sheet über der Liste
/// ist, und nicht im Durchgehen (dort gehört das Detail zur Karte).
let payeeShowAllClosesDetail (model: Model) : bool =
    model.DetailFor.IsSome && model.DetailForm = DetailSheet && model.Review.IsNone

/// Öffnet das Detail. Ist ein Ausgang an der Buchung noch unklar (das Lesen scheiterte), liest es sie gleich neu.
let private showDetail (entry: LedgerEntryView) (model: Model) : Model * Cmd<Msg> =
    { closeFieldEdits model with
        DetailFor = Some entry
        FocusedRow = Some entry.Id
        History = Loading
        HistoryOpenFor = None
        DeleteFailure = None },
    Cmd.batch [
        Cmd.ofMsg (LoadHistory entry.Id)
        if model.UnclearSince.ContainsKey entry.Id then Cmd.ofMsg (RunRefreshEntry entry.Id)
    ]

/// Folgt ein offenes Panel der Markierung? Zeigt es eine andere Buchung als die markierte
/// Zeile, wechselt es auf diese und lädt deren Historie. Gleicher Stand, Sheet oder keine
/// Markierung ändern nichts, ebenso eine angefangene „Neue Buchung“, die davor steht.
let private followFocusWithPanel (model: Model, cmd: Cmd<Msg>, external: ExternalMsg) : Model * Cmd<Msg> * ExternalMsg =
    match model.DetailFor, model.FocusedRow, model.Entries with
    | Some detail, Some focusId, Success entries
        when model.DetailForm = DetailPanel && detail.Id <> focusId && not (asksBeforeDetail model) ->
        match entries |> List.tryFind (fun e -> e.Id = focusId) with
        | Some entry ->
            let model', loadCmd = showDetail entry model
            model', Cmd.batch [ cmd; loadCmd ], external
        | None -> model, cmd, external
    | _ -> model, cmd, external

/// Nimmt die Zeile den Prüfvermerk per Taste nicht an? In der Auswahl, ohne Schaltfläche
/// (die Buchung zählt nicht mehr) und während ein Aufruf läuft.
let private reviewKeyBlocked (model: Model) (entry: LedgerEntryView) : bool =
    model.SelectionMode
    || hasSelection model
    || entry.Removal.IsSome
    || rowBusy ReviewMarkLock model entry.Id

/// Das Kassenbuch in „Alle im Budget“ mit genau `filters` und dem Chip „Zu prüfen“ nach `onlyNeedsReview`, die übrigen
/// Filter leer, Standardsortierung, ohne gelöschte. Das Suchfeld zeigt die Suche aus `filters`. Rein.
let private presetWith (filters: Filters) (onlyNeedsReview: bool) (model: Model) : Model =
    // Alles Übrige fällt weg wie bei „Filter löschen“, auch „Gelöschte zeigen“ und die Sortierung (ledger-p2pgd). Die
    // Entwürfe leeren sich und ihre Versionen steigen: sonst setzte eine wartende Eingabe einen Filter in die neue
    // Sicht (ledger-ct3cx), und ein stehender Entwurf hielte `isInputActive` wahr und „Neu laden“ zurück.
    { clearAllFilters (closeDetail (resetEntries (selectBeforeEntering AllAccounts model))) with
        AccountSheetOpen = false
        Filters = filters
        SearchDraft = filters.Search |> Option.defaultValue ""
        FilterSheetOpen = false
        OnlyNeedsReview = onlyNeedsReview }

/// Das Kassenbuch für einen Eintrag aus „Zu tun“ (ledger-s1weh): „Alle im Budget“, genau der eine Filter, die übrigen
/// Filter leer. Die Übersicht zählt über alle Konten, die Liste nur im Budget (ledger-k4d2r). Rein.
let presetQuickFilter (preset: QuickFilterPreset) (model: Model) : Model =
    match preset with
    | PresetNeedsReview -> presetWith noFilters true model
    | PresetQuestionFor asked -> presetWith { noFilters with QuestionFor = Some asked } false model

/// Das Kassenbuch für „Im Kassenbuch zeigen“ im Report (budgeting-rp097): „Alle im Budget“, genau `filters`, die Chips
/// „Zu prüfen“ und „An <Name>“ aus, wenn `filters` sie nicht setzt. Rein.
let presetFilters (filters: Filters) (model: Model) : Model = presetWith filters false model

// ============================================
// Durchgehen Karte für Karte (ledger-v6s7c)
// ============================================

/// Die Vorschläge zum Payee einer Karte laden; ohne Payee gibt es keine.
let private loadReviewSuggestions (entry: LedgerEntryView) : Cmd<Msg> =
    match entry.Payee with
    | Some payee when not (String.IsNullOrWhiteSpace payee) -> Cmd.ofMsg (RunReviewSuggestions (entry.Id, payee))
    | _ -> Cmd.none

/// Der Konflikt der Karte, die jetzt aufgeht: der Gewinner zuerst, auch nach einer Wahl seit dem Laden der Schlange.
let private cardConflictOf (review: ReviewSession) (entryId: Guid) : EntryRules.CardConflict option =
    review.Conflicts
    |> Map.tryFind entryId
    |> Option.map (fun queued ->
        { EntryRules.CardConflict.EntryId = entryId
          Subject = queued.Subject
          Rules = EntryRules.conflictRules review.KnownPrecedences queued.Conflict
          Standing = EntryRules.conflictWinner review.KnownPrecedences queued.Conflict })

/// Zeigt die Karte an der Stelle `index` der Schlange: die Buchung steht in `DetailFor` (der letzte
/// bekannte Stand), sie wird neu gelesen, die Vorschläge zum Payee laden. Eine Buchung ohne bekannten
/// Stand wird übersprungen wie eine unbekannte beim Neulesen (`reviewSkipsEntry`): ohne Stand gibt es
/// keine Karte, und der Nachlauf in `update` stieße sonst bei jeder Nachricht ein neues Neulesen an.
/// Hinter der letzten Karte steht die Endansicht. Rein bis auf die Befehle.
let rec private showReviewCardAt (index: int) (model: Model) : Model * Cmd<Msg> =
    match model.Review, reviewQueueOf model with
    | Some review, Some ids ->
        let cleared =
            { closeDetail model with
                CategoryPickerFor = None
                CategorySuggestions = []
                CategoryCard = None
                SplitEditor = None }
        if index < List.length ids then
            let id = ids.[index]
            match findEntry model id |> Option.orElse (review.Snapshots |> Map.tryFind id) with
            | None -> showReviewCardAt (index + 1) model
            | Some entry ->
                let shown =
                    { cleared with
                        DetailFor = Some entry
                        Review =
                            Some
                                { review with
                                    Index = index
                                    Suggestions = []
                                    DetailShown = false
                                    Confirming = None
                                    Deciding = None
                                    ReturnFrom = None
                                    FieldNote = None
                                    CardConflict = cardConflictOf review id } }
                let matchLoad =
                    match entry.PossibleDuplicate |> Option.bind (fun d -> d.MatchEntryId) with
                    | Some matchId when not (review.Matches.ContainsKey matchId) -> Cmd.ofMsg (RunReviewMatch matchId)
                    | _ -> Cmd.none
                shown, Cmd.batch [ Cmd.ofMsg (RunReviewRefresh id); loadReviewSuggestions entry; matchLoad ]
        else
            { cleared with Review = Some { review with Index = List.length ids; Suggestions = []; DetailShown = false; Confirming = None; Deciding = None; ReturnFrom = None; FieldNote = None } },
            Cmd.none
    | _ -> model, Cmd.none

/// Geht zur nächsten Karte. Der Stand der verlassenen Karte bleibt gemerkt, falls „Rückgängig“ sie
/// zurückholt.
let private advanceReview (model: Model) : Model * Cmd<Msg> =
    match model.Review with
    | Some review ->
        let snapshots =
            match reviewCardOf model with
            | Some card -> review.Snapshots |> Map.add card.Id card
            | None -> review.Snapshots
        showReviewCardAt (review.Index + 1) { model with Review = Some { review with Snapshots = snapshots } }
    | None -> model, Cmd.none

/// Hält eine offene Eingabe die Karte fest, obwohl sie erledigt ist: ihre Frage geht nicht mehr an den Nutzer (ledger-g6jy5)
/// oder die Buchung ist geprüft (ledger-qbt3r)? Der Hauptknopf geht danach nur weiter. An einer gelöschten oder
/// zurückgehaltenen Buchung ist nichts mehr zu speichern, sie hält nicht. Rein.
let private editingHoldsCard (model: Model) (entry: LedgerEntryView) : bool =
    entry.Removal.IsNone && entry.PossibleDuplicate.IsNone && entryInputOpen model

/// Die offene Frage einer Buchung der Schlange, wie BB sie gerade kennt.
let private walkQuestionOf (review: ReviewSession) (model: Model) (entryId: Guid) : Guid option =
    findEntry model entryId
    |> Option.orElse (review.Snapshots |> Map.tryFind entryId)
    |> Option.bind (fun e -> e.OpenQuestion)
    |> Option.map (fun q -> q.QuestionId)

/// Die Antwort auf das Nachladen neuer Fragen, gebunden an die Sitzung und an die Fragen der Schlange beim Start. Rein, damit
/// Tests die Antwort eines bestimmten Starts bauen können.
let newQuestionsAnswer (model: Model) : Result<LedgerEntryView list, string> -> Msg =
    let generation = model.ReviewGeneration
    let basis =
        match model.Review, reviewQueueOf model with
        | Some review, Some ids -> ids |> List.map (fun id -> id, walkQuestionOf review model id) |> Map.ofList
        | _ -> Map.empty
    fun result -> NewQuestionsLoaded (generation, basis, result)

/// Hängt neue Fragen hinten an die Schlange, ohne die gezeigte Karte und ihre Eingaben anzufassen. Eine schon durchgegangene
/// Buchung kommt nur mit einer neuen Frage noch einmal dran. Bringt die Liste eine Frage, die schon als Karte dastand, und hat sich
/// die Frage der Buchung seit dem Start der Abfrage (`basis`) geändert, ist die Liste älter als „Erledigt“ und zählt nicht
/// (ledger-k479r). Das gilt auch für eine Buchung, die erst nach dem Start in die Schlange kam. `None`: nichts Neues; `atEnd`: es stand die Endansicht da. Rein.
let private addNewQuestions (basis: Map<Guid, Guid option>) (entries: LedgerEntryView list) (model: Model) : (Model * bool) option =
    match model.Review, reviewQueueOf model with
    | Some review, Some ids ->
        let passed = List.truncate review.Index ids
        let isNew (entry: LedgerEntryView) =
            let read = entry.OpenQuestion |> Option.map (fun q -> q.QuestionId)
            let known = walkQuestionOf review model entry.Id
            let outdated = read |> Option.exists review.SeenQuestions.Contains && Map.tryFind entry.Id basis <> Some known
            not (List.contains entry.Id ids)
            || (List.contains entry.Id passed
                && not (rowBusy QuestionLock model entry.Id)
                && read <> known
                && not outdated)
        match entries |> List.filter isNew with
        | [] -> None
        | added ->
            let addedIds = added |> List.map (fun e -> e.Id)
            let rest = ids |> List.filter (fun id -> not (List.contains id addedIds))
            let again = passed |> List.filter (fun id -> List.contains id addedIds) |> List.length
            let session =
                { review with
                    Queue = Success (rest @ addedIds)
                    Index = review.Index - again
                    Snapshots = added |> List.fold (fun known e -> Map.add e.Id e known) review.Snapshots }
            let model' = added |> List.fold (fun m e -> setQuestion e.Id e.OpenQuestion m) { model with Review = Some session }
            Some (model', review.Index >= List.length ids)
    | _ -> None

/// Holt die Karte einer Buchung zurück, die schon hinter der gezeigten liegt („Rückgängig“ nach „fragen“
/// oder Verwerfen). Liegt sie nicht in der Schlange oder ist auf der gezeigten Karte eine Eingabe offen, bleibt alles.
let private returnToReviewCard (entryId: Guid) (model: Model) : Model * Cmd<Msg> =
    match model.Review, reviewQueueOf model with
    | Some review, Some ids ->
        match ids |> List.tryFindIndex (fun id -> id = entryId) with
        | Some index when (index <> review.Index || (reviewCardOf model).IsNone) && not (entryInputOpen model) ->
            let snapshots =
                match reviewCardOf model with
                | Some card -> review.Snapshots |> Map.add card.Id card
                | None -> review.Snapshots
            showReviewCardAt index { model with Review = Some { review with Snapshots = snapshots } }
        | _ -> model, Cmd.none
    | _ -> model, Cmd.none

/// Hält etwas diesen Befehl zur Rückfrage an der gezeigten Karte auf? Bei „Fragen an dich“ geht die Karte mit jedem weiter,
/// beim Durchgehen nur mit „fragen“; „Erledigt“ und „Frage zurücknehmen“ lassen sie dort stehen. Rein.
let private questionCommandHeld (command: QuestionCommand) (card: LedgerEntryView) (model: Model) : bool =
    if isQuestionWalk model then reviewCardHeld model card.Id
    else
        match command with
        | AskUser _ -> entryInputOpen model
        | WithdrawQuestion _
        | ResolveQuestion _ -> false

/// Ist ein Rückgängig der Zeile gerade gesperrt? Eine offene Eingabe auf der gezeigten Karte hält sie fest, und ein
/// laufender Aufruf derselben Sperrgruppe lässt keinen zweiten zu.
let private reviewUndoBlocked (undo: ReviewUndo) (model: Model) : bool =
    entryInputOpen model
    || (match undo with
        | UndoSkipped _ -> false
        | UndoConfirmed (entryId, _) -> rowBusy ReviewMarkLock model entryId
        | UndoQuestionChange undo -> rowBusy QuestionLock model undo.EntryId
        | UndoDiscarded entryId -> model.RestoringDuplicates.Contains entryId
        | UndoPayeeChanged (entryId, _) -> (model.PayeeRows |> Map.tryFind entryId) = Some PayeeSending)

let private editReview (f: ReviewSession -> ReviewSession) (model: Model) : Model =
    { model with Review = model.Review |> Option.map f }

/// Im Durchgehen schließt „Details“ nur das Detail: die Karte bleibt und liest die Buchung neu (`RunReviewRefresh`).
let private closeReviewDetail (model: Model) : Model * Cmd<Msg> =
    let model' =
        { clearDetailEdits model with
            SplitEditor = None
            CategoryPickerFor = None
            CategorySuggestions = [] }
        |> editReview (fun r -> { r with DetailShown = false; SplitFromCard = None })
    let refresh =
        match reviewCardOf model' with
        | Some card -> Cmd.ofMsg (RunReviewRefresh card.Id)
        | None -> Cmd.none
    model', refresh

/// Nach der Antwort auf Speichern im Split-Editor (ledger-k7e3s): kam der Editor über „Aufteilen“ auf der Karte
/// (bestimmt an `before`, dem Modell vor der Antwort), schließt das Detail mit, und die Rückmeldung geht in die Zeile
/// unter „Passt, weiter“. Sonst bleibt das Detail, und die Rückmeldung geht dorthin, wo `detailNoteRoute` vor der
/// Antwort hinzeigte. `model'` ist das Modell nach dem Eintragen der Antwort, `cmd` deren Befehle.
let private closeSplitDetail
    (entryId: Guid)
    (before: Model)
    (model': Model, cmd: Cmd<Msg>)
    : Model * Cmd<Msg> * DetailNoteRoute =
    if splitClosesDetail before entryId then
        let closed, refresh = closeReviewDetail model'
        closed, Cmd.batch [ cmd; refresh ], NoteOnReviewCard
    else
        model', cmd, detailNoteRoute before entryId

/// Setzt die Zeile der letzten Aktion (ledger-pz5wv); `None` zeigt wieder den Wisch-Hinweis.
let private setReviewLast (last: ReviewLast option) (model: Model) : Model =
    editReview
        (fun r ->
            match last with
            | Some _ -> { r with Last = last; Clock = r.Clock + 1; LastStamp = r.Clock + 1 }
            | None -> { r with Last = None })
        model

/// Die Zeile einer Aktion an einer Buchung der Schlange, mit ihrem Payee.
let private reviewLastFor (model: Model) (entryId: Guid) (kind: ReviewLastKind) (outcome: ReviewLastOutcome) (act: ReviewLastAct option) : ReviewLast =
    let payee =
        findEntry model entryId
        |> Option.orElse (model.Review |> Option.bind (fun r -> r.Snapshots |> Map.tryFind entryId))
        |> Option.bind (fun e -> e.Payee)
    { EntryId = entryId; Kind = kind; Payee = payee; Outcome = outcome; Act = act }

/// Merkt einen Befehl der Karte, dessen Antwort über einen gemeinsamen Handler kommt.
let private awaitReview (awaited: ReviewAwait) (model: Model) : Model =
    editReview (fun r -> { r with Awaiting = r.Awaiting.Add awaited }) model

/// Das gemerkte Warten, das zur Antwort passt, und das Modell ohne es. `None`: die Antwort gehört nicht zur Karte
/// (etwa aus „Details“ oder außerhalb des Durchgehens).
let private takeAwait (matches: ReviewAwait -> bool) (model: Model) : (ReviewAwait * Model) option =
    model.Review
    |> Option.bind (fun r -> r.Awaiting |> Seq.tryFind matches)
    |> Option.map (fun found -> found, editReview (fun r -> { r with Awaiting = r.Awaiting.Remove found }) model)

/// Meldet die Zeile unter dem Knopf eine Aktion am Feld „Kategorie“ dieser Buchung (Fehler, gescheiterte
/// Rücknahme am Feld)?
let private isFieldLine (entryId: Guid) (last: ReviewLast) : bool =
    last.EntryId = entryId
    && (match last.Kind, last.Act with
        | (LastCategoryChanged | LastTransferSet), _ -> true
        | LastUndone, Some (LastRetry (RetryFieldUndo _)) -> true
        | _ -> false)

/// Nimmt die Bestätigung am Feld der Karte und eine Zeile zu diesem Feld weg (neue Kategorie, gelungene Rücknahme).
let private clearReviewField (entryId: Guid) (model: Model) : Model =
    editReview
        (fun r ->
            { r with
                FieldNote = r.FieldNote |> Option.filter (fun n -> n.EntryId <> entryId)
                Last = r.Last |> Option.filter (fun l -> not (isFieldLine entryId l)) })
        model

/// Die Bestätigung am Feld „Kategorie“ der Karte (ledger-mf2bg): das Feld leuchtet `detailNoteFlashMs`, darunter Text
/// und „Rückgängig“.
let private postReviewFieldNote (entryId: Guid) (text: string, available: string option) (undo: ToastActionKind) (model: Model) : Model * Cmd<Msg> =
    match model.Review with
    | Some r ->
        let stamp = r.Clock + 1
        let note = { EntryId = entryId; Text = text; Available = available; Undo = undo; Flashing = true; Stamp = stamp }
        { model with Review = Some { r with FieldNote = Some note; Clock = stamp } },
        Cmd.OfAsync.perform (fun () -> async { do! Async.Sleep detailNoteFlashMs }) () (fun () -> ReviewFieldFlashEnded stamp)
    | None -> model, Cmd.none

/// Der Ausgang eines gescheiterten Befehls in der Zeile unter dem Knopf: rot mit Grund oder gelb mit dem ganzen Satz.
let private failedLastOutcome (line: FailureLine) : ReviewLastOutcome =
    if FailureLine.isUnclear line then LastAnswerLost (line.Title + ":", line.Reason) else LastFailed line.Reason

/// Zeigt der gelesene Stand der Buchung, dass die Entscheidung hinter „Erneut“ schon ankam (ledger-v8ejy)? Dann die Zeile nach
/// einem Erfolg: ein zweiter Aufruf würde abgelehnt. „Passt“ hat kein Rückgängig, der Vorzustand steht nur in der Antwort.
let private arrivedLast (entry: LedgerEntryView) (last: ReviewLast) : ReviewLast option =
    let arrived act = Some { last with Outcome = LastDone; Act = act }
    match last.Act with
    | Some (LastRetry (RetryConfirm entryId)) when entryId = entry.Id && not entry.NeedsReview -> arrived None
    | Some (LastRetry (RetryConfirmNew entryId)) when entryId = entry.Id && entry.PossibleDuplicate.IsNone -> arrived None
    | Some (LastRetry (RetryDiscard entryId)) when entryId = entry.Id && entry.Removal = Some RemovedAsDuplicate ->
        arrived (Some (LastUndo (UndoDiscarded entryId)))
    | Some (LastRetry (RetryRevokeTakeover entryId)) when entryId = entry.Id && entry.PossibleDuplicate.IsSome -> arrived None
    | _ -> None

/// Eine Entscheidung im Durchgehen scheiterte (ledger-pz5wv, ledger-v8ejy): die Karte bleibt stehen, die Zeile unter dem Knopf
/// nennt es mit „Erneut“. Lehnte der Server einen zweiten Versuch ab, weil der erste ankam, und ist die Buchung schon neu
/// gelesen, steht die Zeile nach einem Erfolg da. Nach dem Verlassen meldet es die Leiste (am PC der Toast).
let private decisionFailed (entryId: Guid) (kind: ReviewLastKind) (retry: ReviewRetry) (line: FailureLine) (model: Model) : Model * Cmd<Msg> * ExternalMsg =
    match model.Review with
    | Some _ ->
        let failed = reviewLastFor model entryId kind (failedLastOutcome line) (Some (LastRetry retry))
        let arrived = if FailureLine.isUnclear line then None else findEntry model entryId |> Option.bind (fun entry -> arrivedLast entry failed)
        setReviewLast (arrived |> Option.orElse (Some failed)) model, Cmd.none, NoOp
    | None -> model, Cmd.none, failureToast line

/// Eine Änderung an den Regeln scheiterte, als ihre Karte oder ihr Angebot schon weg war (categorization-gkrpn): im Durchgehen in
/// der Zeile unter dem Knopf, sonst als Toast. Ohne „Erneut“, der nächste Anlass kommt mit der nächsten Buchung.
let private ruleChangeFailedLate (entryId: Guid) (line: FailureLine) (model: Model) : Model * Cmd<Msg> * ExternalMsg =
    match model.Review with
    | Some _ -> setReviewLast (Some (reviewLastFor model entryId (LastRuleFailed line.Title) (failedLastOutcome line) None)) model, Cmd.none, NoOp
    | None -> model, Cmd.none, failureToast line

let private withRuleChoice (choice: EntryRules.RuleChoice) (model: Model) : Model =
    { model with RuleChoices = model.RuleChoices |> Map.add choice.EntryId choice }

let private withoutRuleChoice (entryId: Guid) (model: Model) : Model =
    { model with RuleChoices = model.RuleChoices |> Map.remove entryId }

/// Die Wahl zu dieser Buchung in genau diesem Schritt.
let private ruleChoiceIn (step: EntryRules.RuleChoiceStep) (entryId: Guid) (model: Model) : EntryRules.RuleChoice option =
    model.RuleChoices |> Map.tryFind entryId |> Option.filter (fun choice -> choice.Step = step)

/// Die Wahl scheiterte an einem späteren Schritt: auf ihrer Karte steht es in ihrer Zeile.
let private ruleChoiceFailed
    (choice: EntryRules.RuleChoice)
    (step: FailureLine -> EntryRules.RuleChoiceStep)
    (line: FailureLine)
    (model: Model)
    : Model * Cmd<Msg> * ExternalMsg =
    if isReviewCard model choice.EntryId then
        withRuleChoice { choice with Step = step line } model, Cmd.none, NoOp
    else
        ruleChangeFailedLate choice.EntryId line (withoutRuleChoice choice.EntryId model)

/// Der zweite Schritt der Wahl, auch „Erneut“: der Vorrang.
let private saveRulePrecedence (choice: EntryRules.RuleChoice) (model: Model) : Model * Cmd<Msg> =
    withRuleChoice { choice with Step = EntryRules.SavingPrecedence } model,
    Cmd.ofMsg (RunSetRulePrecedence (choice.EntryId, choice.Winner.RuleId, EntryRules.loserIds choice, choice.PrecedenceBefore))

/// Der zweite Schritt von „Rückgängig“: wieder ohne Kategorie.
let private undoChoiceCategory (choice: EntryRules.RuleChoice) (model: Model) : Model * Cmd<Msg> =
    { withRuleChoice { choice with Step = EntryRules.UndoingCategory } model with
        CategoryRows = model.CategoryRows |> Map.add choice.EntryId CategorySending },
    Cmd.ofMsg (RunUndoCategory (choice.EntryId, None))

/// Die Frage gehört nach „Rückgängig“ wieder zur Karte. Lud die Schlange zwischendurch neu, kennt sie den Konflikt nicht mehr:
/// die Buchung hatte da schon eine Kategorie. Hat sich die Buchung seit der Wahl geändert, fragt die Karte nicht (`cardConflictFor`).
let private askAgain (choice: EntryRules.RuleChoice) (model: Model) : Model =
    if isReviewCard model choice.EntryId then
        model |> editReview (fun r -> { r with CardConflict = Some { EntryId = choice.EntryId; Subject = choice.Subject; Rules = choice.Rules; Standing = choice.Standing } })
    else model

/// Merkt den Vorrang für die späteren Karten der Schlange.
let private knowPrecedences (choice: EntryRules.RuleChoice) (next: RulePrecedence list) (model: Model) : Model =
    editReview
        (fun r -> { r with KnownPrecedences = r.KnownPrecedences |> EntryRules.replacePrecedences choice.Winner.RuleId (EntryRules.loserIds choice) next })
        model

/// Eine Wahl, deren Kategorie ein früherer, abgebrochener Versuch schon gesetzt (oder zurückgenommen) hat: der Server meldet „ohne
/// Änderung“, die Karte kennt den Stand noch nicht. Sie trägt ihn ein wie nach einer Änderung.
let private asChanged (outcome: CategoryChangeOutcome) : CategoryChangeOutcome =
    if outcome.Change = CategoryUnchanged then { outcome with Change = CategoryChanged; Previous = None } else outcome

/// Die Antwort auf die Kategorie einer Wahl, hin wie zurück: dieselben Nachrichten wie ohne Wahl, nur geht es danach mit ihr weiter.
let private (|RuleCategorySet|_|) (model: Model) (msg: Msg) : (EntryRules.RuleChoice * CategoryChangeOutcome) option =
    match msg with
    | EntryCategorySet (entryId, _, Ok outcome) -> ruleChoiceIn EntryRules.SettingCategory entryId model |> Option.map (fun choice -> choice, outcome)
    | _ -> None

let private (|RuleCategoryUndone|_|) (model: Model) (msg: Msg) : (EntryRules.RuleChoice * Result<CategoryChangeOutcome, CallFailure>) option =
    match msg with
    | EntryCategoryRestored (entryId, _, result) -> ruleChoiceIn EntryRules.UndoingCategory entryId model |> Option.map (fun choice -> choice, result)
    | _ -> None

/// Was von einer Wahl nach jedem Schritt noch gilt: eine fertige oder gescheiterte gehört zu ihrer Karte und deren Kategorie, eine
/// laufende bleibt, bis sie fertig ist.
let private settleRuleChoices (model: Model) : Model =
    if Map.isEmpty model.RuleChoices then model
    else
        let stays (entryId: Guid) (choice: EntryRules.RuleChoice) =
            EntryRules.choiceRuns choice
            || (reviewCardOf model
                |> Option.exists (fun card -> card.Id = entryId && ruleCategoryOf card = Some choice.Winner.CategoryId))
        { model with RuleChoices = model.RuleChoices |> Map.filter stays }

/// Schreibt die Zeile nach einem Erfolg, wenn die Entscheidung hinter „Erneut“ an dieser Buchung schon ankam.
let private takeArrivedLast (entry: LedgerEntryView) (model: Model) : Model =
    match model.Review |> Option.bind (fun r -> r.Last) |> Option.bind (arrivedLast entry) with
    | Some last -> setReviewLast (Some last) model
    | None -> model

/// Der gelesene Stand nach einem Abbruch im Durchgehen (ledger-v8ejy): Eine Buchung der Schlange, die nicht als Karte dasteht,
/// kommt später mit ihm zurück. Lehnte der Server den zweiten Versuch ab, weil der erste ankam, stimmt die rote Zeile nicht
/// mehr und wird die nach einem Erfolg. Kam ein „Rückgängig“ nach dem Verwerfen an, holt „Erneut“ nur noch die Karte.
let private settleReview (entry: LedgerEntryView) (model: Model) : Model =
    match model.Review with
    | Some ({ Kind = ReviewWalk } as review) ->
        let snapshots = review.Snapshots |> Map.change entry.Id (Option.map (fun _ -> entry))
        let last =
            match review.Last with
            // Wie nach „Später“ kommt nur die Karte zurück, ohne Aufruf.
            | Some ({ Act = Some (LastRetry (RetryUndo (UndoDiscarded entryId))) } as last) when entryId = entry.Id && entry.Removal.IsNone ->
                let outcome = match last.Outcome with LastFailed _ -> LastDone | other -> other
                Some { last with Act = Some (LastRetry (RetryUndo (UndoSkipped entryId))); Outcome = outcome }
            | Some ({ Outcome = LastFailed _ } as last) -> arrivedLast entry last |> Option.orElse (Some last)
            | other -> other
        { model with Review = Some { review with Snapshots = snapshots; Last = last } }
    | _ -> model

/// Ein Befehl am Feld der Karte scheiterte: das Feld behält den alten Wert, rot bzw. gelb in der Zeile unter dem Knopf mit
/// „Erneut“, kein Toast. Die Zeile der Buchung trägt den Befehlsfehler wie bisher (Hinweisleiste in „Details“).
let private reviewFieldFailed (entryId: Guid) (line: FailureLine) (kind: ReviewLastKind) (retry: ReviewRetry) (model: Model) : Model * Cmd<Msg> * ExternalMsg =
    let failedRow = { model with CategoryRows = model.CategoryRows |> Map.add entryId (CategoryCommandFailed line) }
    setReviewLast (Some (reviewLastFor failedRow entryId kind (failedLastOutcome line) (Some (LastRetry retry)))) failedRow, Cmd.none, NoOp

/// Ein Befehl auf Kategorie, Übertrag oder Aufteilung scheiterte (`line`, abgelehnt rot, unklar gelb; `fieldText` steht nach
/// einer Ablehnung am Feld). Im offenen Detail steht er unter dem Feld, ohne Toast und ohne zweite Zeile in der
/// Hinweisleiste. Sonst trägt die Zeile den
/// Befehlsfehler (die Hinweisleiste zeigt ihn beim nächsten Öffnen) und die Leiste meldet ihn (am PC der Toast). Auf der
/// Karte des Durchgehens ohne „Details“ steht er unter dem Knopf mit „Erneut“ (`onCard`, `reviewFieldFailed`), kein
/// Toast (ledger-pz5wv Abschnitt 5).
let private categoryCommandFailed
    (entryId: Guid)
    (field: DetailNoteField)
    (fieldText: string)
    (line: FailureLine)
    (onCard: ReviewLastKind * ReviewRetry)
    (model: Model)
    : Model * Cmd<Msg> * ExternalMsg =
    let note = commandFailedNote entryId field fieldText line
    let failedRow = { model with CategoryRows = model.CategoryRows |> Map.add entryId (CategoryCommandFailed line) }
    match detailNoteRoute model entryId with
    | NoteAtField ->
        let model', timer = postDetailNote note { model with CategoryRows = model.CategoryRows |> Map.remove entryId }
        model', timer, NoOp
    | NoteOnReviewCard -> reviewFieldFailed entryId line (fst onCard) (snd onCard) model
    | NoteInBar -> failedRow, Cmd.none, PostFeedback (detailNoteBar note)

/// Die zurückgeholte Karte kommt von dieser Seite herein, falls sie jetzt gezeigt wird.
let private markReturn (undo: ReviewUndo) (entryId: Guid) (model: Model) : Model =
    if isReviewCard model entryId then editReview (fun r -> { r with ReturnFrom = Some (reviewReturnSideOf undo) }) model else model

/// Setzt die ausgegrauten Zeilen `greyed`, die `fresh` nicht mehr enthält, an ihren Platz aus `shown`: vor die nächste Zeile,
/// die danach kam und noch dasteht, sonst hinter die letzte davor. Rein.
let private withFilteredOutPlaced (greyed: Set<Guid>) (shown: LedgerEntryView list) (fresh: LedgerEntryView list) : LedgerEntryView list =
    let place (rows: LedgerEntryView list) (index: int, row: LedgerEntryView) =
        let at (neighbour: LedgerEntryView) = rows |> List.tryFindIndex (fun e -> e.Id = neighbour.Id)
        let before = shown |> List.skip (index + 1) |> List.tryPick at
        let after = shown |> List.take index |> List.rev |> List.tryPick at |> Option.map ((+) 1)
        List.insertAt (before |> Option.orElse after |> Option.defaultValue 0) row rows
    shown
    |> List.indexed
    |> List.filter (fun (_, e) -> greyed.Contains e.Id)
    |> List.rev
    |> List.fold place fresh

/// Bietet diese Meldung das Wiederherstellen einer gelöschten Buchung an?
let private offersRestore (note: FeedbackNote) : bool =
    match note.Act with
    | Some { Kind = UndoDeleteEntry _ } -> true
    | _ -> false

/// Der Stand dieser Buchung ist gelesen (ledger-y73w7). Begann das Lesen nach ihrem letzten Abbruch, gehen ihre gelben
/// Hinweise, ohne eigene Meldung: man sieht es am Wert. Stehen bleibt der Hinweis in einer offenen Eingabe (Memo, Betrag,
/// Payee, Aufteilung) und die Zeile im Durchgehen. Bei „Fragen an dich“ räumt `settleQuestionWalk` die Rückfrage auf. Steht
/// die Buchung nach einem unklaren Wiederherstellen wieder da, endet ihre Zeile am Platz, sonst zeigt sie wieder „gelöscht“.
let private settleUnclear (seen: int) (entryId: Guid) (fresh: LedgerEntryView option) (model: Model) : Model =
    if not (readsAfterBreak seen entryId model) then
        model
    else
        let without (isUnclear: 'row -> bool) (rows: Map<Guid, 'row>) =
            match rows |> Map.tryFind entryId with
            | Some row when isUnclear row -> rows |> Map.remove entryId
            | _ -> rows
        let editsMemo = model.MemoEdit |> Option.exists (fun e -> e.MemoEntryId = entryId)
        let editsAmount = model.AmountEdit |> Option.exists (fun e -> e.AmountEntryId = entryId)
        let cleared =
            { model with
                UnclearSince = model.UnclearSince |> Map.remove entryId
                UnclearFeedback =
                    // Blieb die Buchung nach einem unklaren Wiederherstellen gelöscht, trägt nur die Meldung „Rückgängig“.
                    match model.UnclearFeedback, fresh with
                    | Some unclear, Some entry when unclear.EntryId = Some entryId && entry.Removal.IsSome && offersRestore unclear.Note ->
                        Some { unclear with Instead = Some (entryDeletedFeedback entry.Payee entryId) }
                    | other, _ -> other
                ReviewMarkRows =
                    model.ReviewMarkRows |> without (function ReviewMarkCommandFailed line -> FailureLine.isUnclear line | _ -> false)
                CategoryRows =
                    model.CategoryRows |> without (function CategoryCommandFailed line -> FailureLine.isUnclear line | _ -> false)
                QuestionRows =
                    model.QuestionRows
                    |> without (function QuestionFailed (CallBroken _) -> not (isQuestionWalk model) | _ -> false)
                MemoRows =
                    model.MemoRows |> without (function MemoCommandFailed line -> not editsMemo && FailureLine.isUnclear line | _ -> false)
                AmountRows =
                    model.AmountRows |> without (function AmountCommandFailed line -> not editsAmount && FailureLine.isUnclear line | _ -> false)
                DetailNote = model.DetailNote |> Option.filter (fun note -> note.EntryId <> entryId || note.Tone <> FeedbackWarning)
                DeleteFailure = model.DeleteFailure |> Option.filter (fun (id, line) -> id <> entryId || not (FailureLine.isUnclear line)) }
        let cleared = fresh |> Option.fold (fun m entry -> settleReview entry m) cleared
        match cleared.DeletedRow, fresh with
        | Some ({ Phase = DeletedRowRestoreFailed line } as row), fresh when row.Entry.Id = entryId && FailureLine.isUnclear line ->
            match fresh with
            | Some entry when entry.Removal.IsNone ->
                { cleared with
                    DeletedRow = None
                    Entries = cleared.Entries |> RemoteData.map (withDeletedPlaced (Some { row with Entry = entry })) }
            | _ -> { cleared with DeletedRow = Some { row with Phase = DeletedRowShown } }
        | _ -> cleared

/// `settleUnclear` für die Buchungen einer gelesenen Seite. Die Karte des Durchgehens liest nur ihr eigener Weg.
let private settleListRead (entries: LedgerEntryView list) (model: Model) : Model =
    (model, entries)
    ||> List.fold (fun m entry ->
        if m.UnclearSince.ContainsKey entry.Id && not (isReviewCard m entry.Id) then settleUnclear m.ListReadSeen entry.Id (Some entry) m else m)

/// `settleListRead` für die ganze geladene Liste (Neuaufbau oder Nachladen im Hintergrund): Begann das Lesen nach dem letzten
/// Abbruch einer Sammelaktion, ist auch deren Stand gelesen (ledger-v8ejy). Eine weitere Seite allein reicht dafür nicht.
let private settleWholeRead (entries: LedgerEntryView list) (model: Model) : Model =
    { settleListRead entries model with
        BatchUnclearSince = model.BatchUnclearSince |> Option.filter (fun nth -> model.ListReadSeen < nth) }

/// Trägt die Antwort eines Nachladens im Hintergrund ein (ledger-ct3cx). Die Zeilen stehen in der
/// Reihenfolge des Servers: geänderte mit neuem Stand, gelöschte und nicht mehr passende fehlen, neue
/// stehen an ihrem Platz. Deckt die Antwort den ganzen Treffer ab, wird die Auswahl auf die noch
/// vorhandenen Buchungen beschnitten, sonst bleibt sie (bei „alle“ gehören neue dazu), der
/// Auswahl-Modus bleibt, der Anker nur mit seiner Zeile. Ein offenes Detail
/// bekommt den neuen Stand seiner Buchung, wenn sie in der Antwort steht, und lädt seine Historie neu;
/// das Durchgehen bleibt unberührt. Zähler kommen aus der Antwort, veraltete Reihenfolge und
/// lokal entfernte Zeilen enden, ausgegraute Zeilen nur, wenn die Antwort sie wieder bringt. Rein bis auf den Befehl.
let private applyEntriesRefresh (page: LedgerEntryPage) (model: Model) : Model * Cmd<Msg> =
    // Eine ausgegraute Zeile bleibt an ihrem Platz (ADR 0055 Punkt 9 samt Nachtrag), bis die Antwort sie wieder als Treffer
    // bringt. Sie zählt nicht zum Treffer, der Versatz der nächsten Seite rechnet nur mit den Zeilen der Antwort.
    let filteredOut = page.Entries |> List.fold (fun ids e -> Set.remove e.Id ids) model.FilteredOut
    let entries = withFilteredOutPlaced filteredOut (model.Entries |> RemoteData.withDefault []) page.Entries
    let present = entries |> List.map (fun e -> e.Id) |> Set.ofList
    // Die Antwort umfasst nur das Fenster der geladenen Seiten. Fehlt eine Id, kann sie gelöscht sein
    // oder hinter das Fenster gerückt (eine neue Buchung oben schiebt die letzte Zeile hinaus). Nur wenn
    // die Antwort den ganzen Treffer abdeckt, ist eine fehlende Id sicher weg; sonst bleibt sie gewählt
    // bzw. abgewählt, damit eine Sammelaktion keine abgewählte Buchung trifft.
    let coversHit = List.length page.Entries >= page.TotalCount
    let prune (ids: Set<Guid>) = if coversHit then Set.intersect ids present else ids
    let selection =
        match model.Selection with
        | NoSelection -> NoSelection
        | Picked ids ->
            let kept = prune ids
            if Set.isEmpty kept then NoSelection else Picked kept
        | AllExcept excluded -> AllExcept (prune excluded)
    let detail =
        match model.Review, model.DetailFor with
        | None, Some open' -> Some (entries |> List.tryFind (fun e -> e.Id = open'.Id) |> Option.defaultValue open')
        | _, other -> other
    let refreshed =
        { model with
            Entries = Success entries
            Selection = selection
            SelectionAnchor = model.SelectionAnchor |> Option.filter present.Contains
            DetailFor = detail
            // Dieselbe Regel wie nach einer geladenen Seite.
            FocusedRow =
                (match detail with
                 | Some d -> if present.Contains d.Id then Some d.Id else None
                 | None -> reconcileFocus entries model.FocusedRow)
            TotalCount = page.TotalCount
            TotalAmount = page.TotalAmount
            HasMoreEntries = List.length page.Entries < page.TotalCount
            DeletedCount = page.DeletedCount
            NeedsReviewCount = page.NeedsReviewCount
            QuestionCounts = page.QuestionCounts
            WithoutCategoryCount = page.WithoutCategoryCount
            FilteredOut = filteredOut
            OrderStale = false
            LocallyRemoved = 0
            // Trefferzahl und Summe sind frisch: eine offene Summenabfrage zählt nicht mehr, auch nicht ihr Scheitern.
            TotalsPending = false
            TotalsGeneration = model.TotalsGeneration + 1
            ListActivity = ListIdle }
        |> settleWholeRead page.Entries
    let history =
        match model.Review, detail with
        | None, Some d -> afterEntryChange d.Id refreshed
        | _ -> Cmd.none
    refreshed, history

/// Gibt „Ist neu“ und „Verwerfen“ frei, wenn die Antwort zur laufenden Entscheidung gehört. Die Antwort
/// einer Entscheidung aus einem früheren Durchgehen lässt die laufende stehen (ledger-smv1s).
let private releaseDeciding (entryId: Guid) (model: Model) : Model =
    model
    |> editReview (fun r ->
        match r.Deciding with
        | Some (id, _) when id = entryId -> { r with Deciding = None }
        | _ -> r)

/// Merkt bei „Fragen an dich“ die Frage einer Buchung, die nicht die gezeigte Karte ist (ledger-g6jy5): danach zählt die
/// Endansicht, und „Erneut“ prüft, ob das Ziel schon erreicht ist. Die gezeigte Karte steht in `DetailFor`, ihr Stand kommt
/// beim Weitergehen dazu. Rein.
let private noteQuestionStand (entryId: Guid) (question: OpenQuestionView option) (model: Model) : Model =
    match model.Review with
    | Some ({ Kind = QuestionWalk } as review) when not (isReviewCard model entryId) ->
        let snapshots = review.Snapshots |> Map.change entryId (Option.map (fun entry -> { entry with OpenQuestion = question }))
        { model with Review = Some { review with Snapshots = snapshots } }
    | _ -> model

/// Was bei „Fragen an dich“ nach einer Antwort zur Frage gilt (ledger-g6jy5): „Erledigt“ läuft nicht mehr, der Stand der
/// Buchung ist gemerkt, und die gezeigte Karte geht weiter, wenn ihre Frage nicht mehr an den Nutzer geht. Nach einem
/// gescheiterten Befehl entscheidet erst das Neulesen (`QuestionReread`), nach „Erledigt“ in offenen „Details“ erst das
/// Schließen; „Erledigt, weiter“ auf der Karte (`Confirming`) geht auch mit offenem Detail daneben weiter. Eine offene
/// Eingabe hält die Karte immer fest (`editingHoldsCard`), sonst ginge ihr Entwurf verloren. Ein
/// überholtes Neulesen (die Frage der Buchung ist nicht mehr die von seinem Start) zählt nicht.
let private settleQuestionWalk (msg: Msg) (model: Model) : Model * Cmd<Msg> =
    let leaveIfAnswered (fromCard: bool) (entryId: Guid) (model: Model) =
        match reviewCardOf model with
        | Some card when card.Id = entryId
                         && (fromCard || not (detailShows model entryId))
                         && not (rowBusy QuestionLock model entryId)
                         && not (entryAsksMe model.Users card)
                         && not (editingHoldsCard model card) ->
            advanceReview model
        | _ -> model, Cmd.none
    match model.Review with
    | Some ({ Kind = QuestionWalk } as review) ->
        match msg with
        | QuestionAnswered (entryId, _, result) ->
            let fromCard = review.Confirming = Some entryId
            let released = if fromCard then editReview (fun r -> { r with Confirming = None }) model else model
            match result with
            | Ok outcome -> released |> noteQuestionStand entryId outcome.Question |> leaveIfAnswered fromCard entryId
            | Error _ -> released, Cmd.none
        | QuestionUndone (undo, Ok outcome) -> model |> noteQuestionStand undo.EntryId outcome.Question |> leaveIfAnswered false undo.EntryId
        | QuestionReread (entryId, _, basis, Ok fresh) when not (rowBusy QuestionLock model entryId) ->
            let questionIn (entry: LedgerEntryView option) = entry |> Option.bind (fun e -> e.OpenQuestion)
            let current = questionIn (review.Snapshots |> Map.tryFind entryId) = questionIn basis || basis.IsNone
            let noted = if current then noteQuestionStand entryId (questionIn fresh) model else model
            // Kam die Karte erst nach dem Start des Lesens zurück (ohne `basis`), trägt `applyEntryReread` nichts ein.
            let noted = if basis.IsNone && isReviewCard model entryId then setQuestion entryId (questionIn fresh) noted else noted
            // Der Stand ist jetzt bekannt, der Fehler steht in der Zeile unter dem Knopf.
            leaveIfAnswered false entryId { noted with QuestionRows = noted.QuestionRows |> Map.remove entryId }
        | _ -> model, Cmd.none
    | _ -> model, Cmd.none

/// Der Ausgang eines gescheiterten Befehls zur Rückfrage in der Zeile des Durchgehens: ohne Antwort offen (gelb).
let private questionLastOutcome (failure: CallFailure) : ReviewLastOutcome =
    match failure with
    | CallRefused reason -> LastFailed reason
    | CallBroken _ -> LastAnswerLost (questionAnswerLostTitle, questionAnswerLostReason)

/// Ein Befehl zur Rückfrage oder sein „Rückgängig“ scheiterte außerhalb der Karte (Muster `fieldCommandFailed`): im offenen
/// Detail steht es am Platz der Aktion, sonst in der Leiste (am PC im Toast), und die Buchung trägt den Hinweis.
let private questionFailedAt
    (entryId: Guid)
    (field: DetailNoteField)
    (failedText: string)
    (failure: CallFailure)
    (model: Model)
    : Model * Cmd<Msg> * ExternalMsg =
    let note = questionFailedNote entryId field failedText failure
    fieldCommandFailed
        entryId
        note
        (fun m -> { m with QuestionRows = m.QuestionRows |> Map.add entryId (QuestionFailed failure) })
        (fun m -> { m with QuestionRows = m.QuestionRows |> Map.remove entryId })
        (PostFeedback (detailNoteBar note))
        model

/// Liest die Buchung nach einem gescheiterten Befehl zur Rückfrage neu, dazu die Historie: es gilt der Stand am Server. Die
/// Zähler je Nutzer folgen nach der Antwort (`QuestionReread`).
let private rereadQuestion (entryId: Guid) (model: Model) : Cmd<Msg> =
    Cmd.batch [ Cmd.ofMsg (RunRereadQuestion entryId); afterEntryChange entryId model ]

/// Trägt die neu gelesene Buchung ein. Hat sich die Zeile seit dem Start der Abfrage geändert, ist die Antwort veraltet
/// (`Retry.reading` verlängert das Fenster, infrastructure-r3tw7). Prüfvermerk und Rückfrage zählen dabei nicht: läuft ihr
/// Aufruf, kennt die Antwort sein Ergebnis vielleicht schon oder noch nicht (`withMarksOf`). Die Rückfrage gilt aus der
/// Antwort, wenn an ihr seit dem Start nichts lief: ein anderes Gerät kann umgefragt haben (ledger-p2hd0). Der Prüfvermerk
/// gilt aus der Antwort unter derselben Bedingung, aber nur nach einem Abbruch (ledger-y73w7). Rein.
let private applyEntryReread
    (entryId: Guid)
    (seen: int)
    (basis: LedgerEntryView option)
    (fresh: LedgerEntryView option)
    (model: Model)
    : Model =
    match findEntry model entryId, basis, fresh with
    // Summe und Filter wie bei einer Einzeländerung (ledger-mmh7k).
    | Some shown, Some basis, Some view when withMarksOf shown basis = shown ->
        let changed = changeEntry shown (withMarksOf shown view) model
        let changed = if view.Removal.IsSome then withoutFilteredOut entryId changed else changed
        let markUntouched = shown.NeedsReview = basis.NeedsReview && not (rowBusy ReviewMarkLock model entryId)
        let changed =
            if markUntouched && view.NeedsReview <> shown.NeedsReview && readsAfterBreak seen entryId model then
                applyReviewMarkResult entryId view.NeedsReview changed
            else
                changed
        let questionUntouched = shown.OpenQuestion = basis.OpenQuestion && not (rowBusy QuestionLock model entryId)
        if questionUntouched then setQuestion entryId view.OpenQuestion changed else changed
    | _ -> model

/// Brachte das Neulesen einer Buchung eine andere Frage, liest BB die Zähler neu: der Zähler des Servers kannte sie
/// vielleicht schon, dann hat `setQuestion` sie ein zweites Mal gezählt.
let private recountAfterReread (before: Model) (after: Model) : Cmd<Msg> =
    if before.QuestionCounts <> after.QuestionCounts then Cmd.ofMsg RunRefreshTotals else Cmd.none

/// Brachte das Lesen nach einem Abbruch einen anderen Prüfvermerk oder eine andere Kategorie, lädt nach, was die Antwort des
/// Befehls sonst selbst fortschreibt: die Zähler, bei der Kategorie auch das Verfügbare. War die Buchung ausgegraut und ist
/// jetzt weggenommen, lädt die Liste noch einmal, sonst bliebe sie stehen. `before` und `after` sind der Stand
/// vor und nach dem Lesen, `model` und `settled` die Modelle dazu.
let private reloadsAfterUnclear (entryId: Guid) (before: LedgerEntryView) (after: LedgerEntryView) (model: Model) (settled: Model) : Cmd<Msg> =
    let settledNow = model.UnclearSince.ContainsKey entryId && not (settled.UnclearSince.ContainsKey entryId)
    let categoryMoved = before.CategoryId <> after.CategoryId
    Cmd.batch [
        if settledNow && (categoryMoved || before.NeedsReview <> after.NeedsReview) then Cmd.ofMsg RunRefreshTotals
        if settledNow && categoryMoved then Cmd.ofMsg LoadCategories
        if settledNow && after.Removal.IsSome && model.FilteredOut.Contains entryId then Cmd.ofMsg RefreshEntries
    ]

/// Trägt die Antwort eines Neulesens ein (`applyEntryReread`) und räumt den unklaren Stand auf. Eine veraltete Antwort zählt
/// nicht; steht der Stand noch aus, liest BB noch einmal, sonst bliebe der gelbe Hinweis stehen. Bei „Fragen an dich“ nicht:
/// dort räumt `settleQuestionWalk` auf.
let private takeReread
    (entryId: Guid)
    (seen: int)
    (basis: LedgerEntryView option)
    (fresh: LedgerEntryView option)
    (model: Model)
    : Model * Cmd<Msg> =
    let shown = findEntry model entryId
    let current =
        match shown, basis with
        | Some shown, Some basis -> withMarksOf shown basis = shown
        | None, None -> true
        | _ -> false
    let reread = applyEntryReread entryId seen basis fresh model
    if current then
        let settled = settleUnclear seen entryId fresh reread
        settled,
        (match shown, fresh with
         | Some before, Some after -> reloadsAfterUnclear entryId before after model settled
         | _ -> Cmd.none)
    else
        reread, (if readsAfterBreak seen entryId model && not (isQuestionWalk model) then Cmd.ofMsg (RunRefreshEntry entryId) else Cmd.none)

/// Läuft ein Befehl, dessen Antwort einen Zähler selbst fortschreibt: zur Rückfrage oder zum Prüfvermerk, einzeln, für eine
/// Auswahl oder „Passt, weiter“? Ein Zähler vom Server kennt sein Ergebnis dann vielleicht schon, und die Antwort des Befehls
/// zählte es noch einmal.
let private countedCommandRunning (model: Model) : bool =
    model.BatchRunning = Some QuestionBatchRun
    || model.BatchRunning = Some ReviewMarkBatchRun
    || model.QuestionRows |> Map.exists (fun _ row -> row = QuestionSending)
    || model.ReviewMarkRows |> Map.exists (fun _ row -> row = ReviewMarkSending)
    || model.Review |> Option.exists (fun review -> review.Confirming.IsSome)

let rec private updateCore (msg: Msg) (model: Model) : Model * Cmd<Msg> * ExternalMsg =
    match msg with

    // ============================================
    // Konten
    // ============================================
    | LoadAccounts ->
        // Der Aufruf liegt hinter einem Lambda, damit `update` auch unter .NET läuft, und im Async: wirft der Proxy (unter
        // .NET im Typinitialisierer), kommt die Antwort mit Fehler, so ist ihre Nummer prüfbar. Die Antwort trägt die
        // Nummer dieses Starts (ledger-dgf6p).
        let started, answer = startAccountsLoad model
        let cmd =
            Cmd.OfAsync.either
                (fun () -> async { return! Retry.reading Api.ledger.getLedgerAccounts () })
                ()
                (Ok >> answer)
                (fun ex -> answer (Error (Retry.failureText ex)))
        started, cmd, NoOp

    | AccountsLoaded (generation, _)
    | AccountsRefreshed (generation, _) when generation <> model.AccountsGeneration ->
        // Antwort auf einen älteren Start von `LoadAccounts` oder `RefreshAccounts` (ledger-dgf6p): fällt weg, Erfolg
        // wie Fehler. Sonst setzte ein spätes Scheitern die frischeren Konten auf Fehler, ein später Erfolg baute die
        // Liste neu auf.
        model, Cmd.none, NoOp

    | AccountsLoaded (_, Ok accounts) ->
        // Die Vorauswahl kommt vom Server (YNAB-Standardkonto, sonst das erste) —
        // die Seite entscheidet das nicht selbst. Eine bereits getroffene Auswahl
        // (auch „Alle im Budget“) ueberlebt ein Neuladen, solange das gewaehlte Konto
        // noch existiert: sonst springt die Seite nach jedem Spiegel-Lauf zurueck
        // auf das Standardkonto, waehrend Roman einen anderen Filter ansieht.
        // Beim ersten Öffnen kommt die gemerkte Sicht des Geräts vor dem Standardkonto
        // (ledger-ybmqc); ist das gemerkte Konto weg, gilt das Standardkonto.
        let filter = resolveInitialFilter model.SelectedFilter model.RememberedFilter accounts
        // Kam die Buchung eines Sprungs vor den Konten, war ihre Budget-Achse unbekannt: steht sie außerhalb, wechselt
        // die Sicht jetzt auf ihr Konto (ledger-k4d2r).
        let filter =
            match filter, model.DetailFor, model.Review with
            | Some AllAccounts, Some entry, None -> Some (filterForEntry (accountOnBudget (Success accounts)) filter entry)
            | _ -> filter
        // Kommen die Konten nach der Vorbelegung (Deep Link), wird das Konto des Formulars nachgesetzt.
        let model' = withCaptureDefaultAccount { model with Accounts = Success accounts; SelectedFilter = filter }
        match filter with
        | Some chosen ->
            let rebuilt, cmd = rebuildEntries { model' with MonthFlow = monthFlowAfterSelect chosen model }
            // Die Monatssummen brauchen das Konto (ledger-rd7gb); `LoadBalances` beim Betreten kennt es noch nicht.
            // Die Depot-Ansichten brauchen die Wertpapierkonten (ledger-qj7tk).
            rebuilt, Cmd.batch [ cmd; loadMonthFlowCmd; Cmd.ofMsg LoadDepotViews ], NoOp
        | None -> { resetEntries model' with Entries = NotAsked }, Cmd.none, NoOp

    | AccountsLoaded (_, Error message) ->
        { model with Accounts = Failure message }, Cmd.none, NoOp

    | RefreshAccounts ->
        // Wie `LoadAccounts`, nur ohne Ladezustand: die geladenen Konten bleiben stehen, bis die neuen
        // da sind. Der Aufruf liegt hinter einem Lambda, damit `update` auch unter .NET läuft.
        let started, answer = startAccountsRefresh model
        let cmd =
            Cmd.OfAsync.either
                (fun () -> async { return! Retry.reading Api.ledger.getLedgerAccounts () })
                ()
                (Ok >> answer)
                (fun ex -> answer (Error (Retry.failureText ex)))
        started, cmd, NoOp

    | AccountsRefreshed (generation, Ok accounts) ->
        // Nach einem Spiegel-Lauf (ledger-ct3cx): bleibt der aufgelöste Filter derselbe und steht eine
        // Liste, lädt sie im Hintergrund nach. Sonst (anderes Konto, keine oder noch ladende Liste)
        // gilt dasselbe wie nach einem Seitenaufruf.
        let filter = resolveInitialFilter model.SelectedFilter model.RememberedFilter accounts
        if filter.IsSome && filter = model.SelectedFilter && RemoteData.isSuccess model.Entries then
            withCaptureDefaultAccount { model with Accounts = Success accounts }, Cmd.batch [ Cmd.ofMsg RefreshEntries; Cmd.ofMsg LoadDepotViews ], NoOp
        else
            updateCore (AccountsLoaded (generation, Ok accounts)) model

    | AccountsRefreshed (_, Error message) ->
        { model with Accounts = RemoteData.lateFailure message model.Accounts }, Cmd.none, NoOp

    // ============================================
    // Kontostaende
    // ============================================
    | LoadBalances ->
        // Der Aufruf liegt hinter einem Lambda, damit `update` auch unter .NET läuft, wo der
        // Proxy beim ersten Zugriff wirft. Die Antwort trägt die Nummer dieses Starts (ledger-pfhdq).
        let generation = model.BalancesGeneration + 1
        let cmd =
            Cmd.OfAsync.either
                (fun () -> Retry.reading Api.ledger.getLedgerAccountBalances ())
                ()
                (fun balances -> BalancesLoaded (generation, Ok balances))
                (fun ex -> BalancesLoaded (generation, Error (Retry.failureText ex)))
        // Geladene Stände bleiben stehen, bis die neuen da sind (wie die Kategorien, ledger-kwwxz):
        // sonst flackern nach „Abrufen“ alle Kontostände zu Platzhaltern. Ein Hinweis auf ein
        // gescheitertes Nachladen bleibt bis zur Antwort stehen.
        let balances =
            match model.Balances with
            | Success _ -> model.Balances
            | _ -> Loading
        // Der Bankvergleich (ledger-j7ke3) hängt an denselben Buchungen wie die Stände und lädt deshalb mit ihnen:
        // mit dem Kassenbuch, nach „Abrufen“ und nach jeder Änderung, die Geld bewegt (`afterBookingChange`). Ebenso die
        // Monatssummen und die Abrufläufe der Übersicht im Panel (ledger-rd7gb).
        { model with Balances = balances; BalancesGeneration = generation },
        Cmd.batch [ cmd; Cmd.ofMsg LoadBankComparison; loadMonthFlowCmd; Cmd.ofMsg LoadSyncHistory ],
        NoOp

    | LoadBankComparison ->
        let generation = model.BankComparisonGeneration + 1
        let cmd =
            Cmd.OfAsync.either
                (fun () -> Retry.reading Api.ledger.getBankComparison ())
                ()
                (fun comparisons -> BankComparisonLoaded (generation, Ok comparisons))
                (fun ex -> BankComparisonLoaded (generation, Error (Retry.failureText ex)))
        // Ein geladener Stand bleibt bis zur Antwort stehen: kein Sprung im Kopf und in der Seitenleiste.
        let comparison =
            match model.BankComparison with
            | Success _ -> model.BankComparison
            | _ -> Loading
        // Die Depot-Ansichten (ledger-qj7tk) hängen am selben Abruf wie der Bankvergleich und laden mit ihm.
        { model with BankComparison = comparison; BankComparisonGeneration = generation }, Cmd.batch [ cmd; Cmd.ofMsg LoadDepotViews ], NoOp

    | BankComparisonLoaded (generation, _) when generation <> model.BankComparisonGeneration ->
        model, Cmd.none, NoOp

    | BankComparisonLoaded (_, Ok comparisons) ->
        { model with BankComparison = Success comparisons }, Cmd.none, NoOp

    | BankComparisonLoaded (_, Error message) ->
        // Still: ohne Vergleich fehlt nur die Anzeige im Kopf und in der Seitenleiste (ledger-j7ke3).
        { model with BankComparison = Failure message }, Cmd.none, NoOp

    // ============================================
    // Depot-Ansicht (ledger-qj7tk, ADR 0117 Punkt 7)
    // ============================================
    | LoadDepotViews ->
        let started, cmd = startDepotViews (securitiesAccountIds model.Accounts) model
        started, cmd, NoOp

    | DepotViewsLoaded (generation, _) when generation <> model.DepotViewsGeneration ->
        model, Cmd.none, NoOp

    | DepotViewsLoaded (_, results) ->
        let views =
            results
            |> List.fold
                (fun (acc: Map<Guid, RemoteData<DepotAccountView>>) (id, result) ->
                    match result with
                    | Ok view -> acc.Add(id, Success view)
                    // Still: ohne Sicht fehlen Tab-Inhalt, Lücke im Kopf und Hinweis in der Seitenleiste; eine stehende
                    // Sicht bleibt.
                    | Error message -> acc.Add(id, RemoteData.lateFailure message (acc.TryFind id |> Option.defaultValue NotAsked)))
                model.DepotViews
        { model with DepotViews = views }, Cmd.none, NoOp

    | ShowPositions ->
        { closeDetail model with PositionsShown = true; SelectedPosition = None; FocusedPosition = None; Classify = None }, Cmd.none, NoOp

    | ShowBookingsList ->
        { model with PositionsShown = false; SelectedPosition = None; FocusedPosition = None; Classify = None }, Cmd.none, NoOp

    | PositionClicked position ->
        // Eine Markierung der Tastatur bleibt nur, wenn Enter sie geöffnet hat; ein Klick auf eine andere Zeile hebt sie
        // auf, die Pfeile gehen dann von der geöffneten aus.
        let focused = if model.FocusedPosition = Some position.Isin then model.FocusedPosition else None
        if position.IsNew then
            match selectedDepotView model with
            | Some view ->
                { model with
                    SelectedPosition = None
                    FocusedPosition = focused
                    Classify =
                        Some
                            { DepotId = view.DepotId
                              Isin = position.Isin
                              AccountName = position.Name
                              Send = ClassifyIdle } },
                Cmd.none,
                NoOp
            | None -> model, Cmd.none, NoOp
        else
            { model with SelectedPosition = Some position.Isin; FocusedPosition = focused; Classify = None }, Cmd.none, NoOp

    | PositionMarkedByKey isin ->
        // Ein offenes Detail folgt der Markierung. Eine neue Position hat kein Detail (ihr Klick öffnet „Neues Papier im
        // Depot“), dort zeigt das Panel die Übersicht.
        let marked = selectedDepotView model |> Option.bind (fun view -> view.Positions |> List.tryFind (fun p -> p.Isin = isin))
        let selected =
            match model.SelectedPosition, marked with
            | Some _, Some position when not position.IsNew -> Some position.Isin
            | _ -> None
        { model with FocusedPosition = Some isin; SelectedPosition = selected }, Cmd.none, NoOp

    | ClosePosition -> { model with SelectedPosition = None }, Cmd.none, NoOp

    | CloseClassify -> { model with Classify = None }, Cmd.none, NoOp

    | ClassifyAccountNameEdited name ->
        { model with Classify = model.Classify |> Option.map (fun draft -> { draft with AccountName = name }) }, Cmd.none, NoOp

    | ClassifySecurity choice ->
        match model.Classify with
        // Ein zweiter Klick schickt nichts, solange die Anfrage läuft.
        | Some { Send = ClassifySending _ } -> model, Cmd.none, NoOp
        | Some draft ->
            let request = model.ClassifyRequests + 1
            let input : SecurityClassificationInput = { DepotId = draft.DepotId; Isin = draft.Isin; Choice = choice }
            let cmd =
                Cmd.OfAsync.either
                    (fun () -> Api.ledger.classifySecurity input)
                    ()
                    (fun result -> SecurityClassified (request, result))
                    (fun ex -> SecurityClassified (request, Error [ Retry.failureText ex ]))
            { model with
                Classify = Some { draft with Send = ClassifySending (request, choice) }
                ClassifyRequests = request },
            cmd,
            NoOp
        | None -> model, Cmd.none, NoOp

    | SecurityClassified (request, result) ->
        // Die Antwort gehört zum offenen Dialog nur, wenn er genau diese Anfrage geschickt hat. Ein inzwischen
        // geschlossener oder anderer Dialog bleibt, wie er ist.
        let ownDialog =
            match model.Classify with
            | Some { Send = ClassifySending (sent, _) } -> sent = request
            | _ -> false
        match result with
        | Ok classified ->
            // Die Ansicht lädt neu: Konten (ein neues Konto steht unter „Budget“), Stände und mit ihnen Bankvergleich
            // und Depot-Ansichten (die Marke „neu“ ist weg). Nur der eigene Dialog schließt.
            // Ein neues Konto ist auch ein Ziel für Überträge (ledger-k479r). Wurden die Ziele noch nie geladen, lädt sie der
            // erste Picker (`loadTransferTargets`).
            let reload =
                Cmd.batch [
                    Cmd.ofMsg RefreshAccounts
                    Cmd.ofMsg LoadBalances
                    if classified.OpenedAccountId.IsSome && model.TransferTargets <> NotAsked then Cmd.ofMsg RunLoadTransferTargets
                ]
            if ownDialog then { model with Classify = None; SelectedPosition = None }, reload, NoOp
            else model, reload, NoOp
        | Error reasons ->
            if ownDialog then
                // Die Ablehnung steht im Dialog, der bleibt offen.
                { model with Classify = model.Classify |> Option.map (fun draft -> { draft with Send = ClassifyRejected reasons }) },
                Cmd.none,
                NoOp
            else
                // Ohne ihren Dialog ginge die Ablehnung sonst still verloren.
                model, Cmd.none, PostFeedback (failedFeedback "Papier nicht eingeordnet" (String.concat "; " reasons))

    | JumpToPurchaseCandidate candidate ->
        { model with PositionsShown = false; SelectedPosition = None; FocusedPosition = None; Classify = None }, Cmd.none, OpenEntry candidate.EntryId

    | LoadMonthFlow today ->
        match model.SelectedFilter with
        | None -> model, Cmd.none, NoOp
        | Some filter ->
            let generation = model.MonthFlowGeneration + 1
            let query : LedgerMonthFlowQuery = monthFlowQuery filter today
            let cmd =
                Cmd.OfAsync.either
                    (fun () -> Retry.reading Api.ledger.getLedgerMonthFlow query)
                    ()
                    (fun result -> MonthFlowLoaded (generation, result))
                    (fun ex -> MonthFlowLoaded (generation, Error (Retry.failureText ex)))
            // Geladene Summen bleiben bis zur Antwort stehen: kein Flackern der Kacheln beim Nachladen. Beim Kontowechsel
            // stehen sie schon auf `Loading` (`monthFlowAfterSelect`).
            let flow =
                match model.MonthFlow with
                | Success _ -> model.MonthFlow
                | _ -> Loading
            { model with MonthFlow = flow; MonthFlowGeneration = generation }, cmd, NoOp

    | MonthFlowLoaded (generation, _) when generation <> model.MonthFlowGeneration ->
        model, Cmd.none, NoOp

    | MonthFlowLoaded (_, Ok flow) ->
        { model with MonthFlow = Success flow }, Cmd.none, NoOp

    | MonthFlowLoaded (_, Error message) ->
        // Die Kacheln zeigen den Fehler mit „Erneut versuchen“ (`LoadMonthFlow`), ohne Toast.
        { model with MonthFlow = Failure message }, Cmd.none, NoOp

    | LoadSyncHistory ->
        let generation = model.SyncHistoryGeneration + 1
        let cmd =
            Cmd.OfAsync.either
                (fun () -> Retry.reading Api.sync.getSyncHistory syncHistoryCount)
                ()
                (fun sessions -> SyncHistoryLoaded (generation, Ok sessions))
                (fun ex -> SyncHistoryLoaded (generation, Error (Retry.failureText ex)))
        let history =
            match model.SyncHistory with
            | Success _ -> model.SyncHistory
            | _ -> Loading
        { model with SyncHistory = history; SyncHistoryGeneration = generation }, cmd, NoOp

    | SyncHistoryLoaded (generation, _) when generation <> model.SyncHistoryGeneration ->
        model, Cmd.none, NoOp

    | SyncHistoryLoaded (_, Ok sessions) ->
        { model with SyncHistory = Success sessions }, Cmd.none, NoOp

    | SyncHistoryLoaded (_, Error message) ->
        // Still: ohne Abrufläufe fehlt der Abschnitt „Abruf“ und „Abgerufen …“ am Handy, kein Toast.
        { model with SyncHistory = Failure message }, Cmd.none, NoOp

    | BalancesLoaded (generation, _) when generation <> model.BalancesGeneration ->
        // Antwort auf einen älteren Start (ledger-pfhdq): fällt weg, Erfolg wie Fehler.
        model, Cmd.none, NoOp

    | BalancesLoaded (_, Ok balances) ->
        { model with Balances = Success balances; BalancesRefreshError = None }, Cmd.none, NoOp

    | BalancesLoaded (_, Error message) ->
        // Stehen Stände, bleiben sie, und der Grund wird zum Hinweis über der Leiste (ledger-pfhdq).
        let refreshError =
            match model.Balances with
            | Success _ -> Some message
            | _ -> None
        { model with
            Balances = RemoteData.lateFailure message model.Balances
            BalancesRefreshError = refreshError },
        Cmd.none,
        NoOp

    // ============================================
    // Konto-Filter
    // ============================================
    | SelectFilter filter ->
        // Ein Kontowechsel schliesst ein offenes Detail: es gehoerte zu
        // einer Buchung, die gleich nicht mehr in der Liste steht. Der
        // gemerkte Scrollstand gehört zum alten Konto und verfällt, alle anderen
        // Zustaende (Kontostaende, Lauf-Status) bleiben unangetastet stehen.
        let rebuilt, load =
            rebuildEntries
                { closeDetail model with
                    SelectedFilter = Some filter
                    RememberedFilter = Some filter
                    AccountSheetOpen = false
                    MonthFlow = monthFlowAfterSelect filter model
                    BookingsScroll = None
                    // Ein Kontowechsel zeigt die Buchungen des Kontos (ledger-qj7tk).
                    PositionsShown = false
                    SelectedPosition = None
                    FocusedPosition = None
                    Classify = None }
        // Die Monatssummen gehören zum Konto (ledger-rd7gb): sie laden mit dem Wechsel neu.
        rebuilt, Cmd.batch [ load; loadMonthFlowCmd; Cmd.ofEffect (fun _ -> writeRememberedFilter filter) ], NoOp

    | PresetFilter filter ->
        { closeDetail (resetEntries (selectBeforeEntering filter model)) with
            AccountSheetOpen = false
            PositionsShown = false
            SelectedPosition = None
            FocusedPosition = None
            Classify = None },
        Cmd.ofEffect (fun _ -> writeRememberedFilter filter),
        NoOp

    | PresetQuickFilter preset ->
        let filtered = presetQuickFilter preset model
        filtered, Cmd.ofEffect (fun _ -> writeRememberedFilter AllAccounts), NoOp

    | PresetFilters filters ->
        presetFilters filters model, Cmd.ofEffect (fun _ -> writeRememberedFilter AllAccounts), NoOp

    | OpenAccountSheet -> { model with AccountSheetOpen = true }, Cmd.none, NoOp

    | CloseAccountSheet -> { model with AccountSheetOpen = false }, Cmd.none, NoOp

    | SetSort field ->
        // Wie ein Filterwechsel: Seite 0, Auswahl leer, Filter und Konto bleiben stehen.
        rebuildWith { model with Sort = nextSort (effectiveSort model) field }

    | SetSortExactly sort ->
        // Wie SetSort, nur mit der gewählten Kombination; das Sheet schließt.
        rebuildWith { model with Sort = sort; SortSheetOpen = false }

    | OpenSortSheet -> { model with SortSheetOpen = true }, Cmd.none, NoOp

    | CloseSortSheet -> { model with SortSheetOpen = false }, Cmd.none, NoOp

    // ============================================
    // Buchungen, seitenweise
    // ============================================
    | LoadEntries ->
        let rebuilt, cmd = rebuildEntries model
        rebuilt, cmd, NoOp

    | RunLoadEntriesPage page ->
        match pageRequest model page with
        | None -> model, Cmd.none, NoOp
        | Some (query, answer) ->
            let cmd =
                Cmd.OfAsync.either
                    (Retry.reading Api.ledger.getLedgerEntriesPage)
                    query
                    (Ok >> answer)
                    (fun ex -> answer (Error (Retry.failureText ex)))
            model, cmd, NoOp

    // Die Antwort auf eine Liste, die es nicht mehr gibt (Filter oder Sortierung haben gewechselt,
    // die Wiederholung kam zu spät): verwerfen, auch ihr Scheitern. Die aktuelle Abfrage läuft
    // unabhängig davon weiter und beendet den Ladezustand selbst (infrastructure-r3tw7).
    | EntriesPageLoaded (generation, _, _) when generation <> model.EntriesGeneration ->
        model, Cmd.none, NoOp

    | EntriesPageLoaded (_, page, Ok entryPage) ->
        // Bringt die Seite eine ausgegraute Zeile, ist sie wieder ein Treffer: sie steht im neuen Stand an ihrem Platz.
        let model =
            entryPage.Entries
            |> List.filter (fun e -> model.FilteredOut.Contains e.Id)
            |> List.fold (fun m e -> withoutFilteredOut e.Id (replaceEntry e m)) model
        let loaded, fresh =
            if page = 0 then
                [], entryPage.Entries
            else
                // Wird eine ausgegraute Zeile nach einem Nachladen wieder zum Treffer, bringt die Seite eine geladene Zeile
                // noch einmal (ledger-etfe2).
                let loaded = model.Entries |> RemoteData.withDefault []
                let known = loaded |> List.map (fun e -> e.Id) |> Set.ofList
                loaded, entryPage.Entries |> List.filter (fun e -> not (known.Contains e.Id))
        let entries = loaded @ fresh
        { model with
            Entries = Success entries
            EntriesLoadedAt = (if page = 0 then Some DateTime.Now else model.EntriesLoadedAt)
            // Der Fokus überlebt das Nachladen; fällt seine Zeile aus der Liste, springt er
            // auf die erste (ledger-rjb8w). Mit offenem Detail ist die Markierung dessen
            // Buchung, oder keine, wenn sie auf den geladenen Seiten fehlt (nach einem
            // Sortierwechsel, ledger-q1hw2).
            FocusedRow =
                (match model.DetailFor with
                 | Some detail ->
                     if entries |> List.exists (fun e -> e.Id = detail.Id) then Some detail.Id else None
                 | None -> reconcileFocus entries model.FocusedRow)
            NextPage = page + 1
            TotalCount = entryPage.TotalCount
            TotalAmount = entryPage.TotalAmount
            // Ausgegraute Zeilen stehen in der Liste, zählen aber nicht zum Treffer.
            HasMoreEntries = List.length entries - Set.count model.FilteredOut < entryPage.TotalCount
            DeletedCount = entryPage.DeletedCount
            NeedsReviewCount = entryPage.NeedsReviewCount
            QuestionCounts = entryPage.QuestionCounts
            WithoutCategoryCount = entryPage.WithoutCategoryCount
            // Die geladenen Zeilen bleiben, die Zähler sind neu: läuft gerade ein Befehl, der sie fortschreibt, lesen sie danach noch
            // einmal (`countedCommandRunning`).
            TotalsPending = model.TotalsPending || countedCommandRunning model
            ListActivity = afterPage model.ListActivity }
        |> (if page = 0 then settleWholeRead fresh else settleListRead fresh),
        // Ein Nachladen, das auf diese Seite gewartet hat, holt jetzt den ganzen Ausschnitt (ledger-ct3cx).
        refreshAfterPage model,
        NoOp

    | EntriesPageLoaded (_, 0, Error message) ->
        // Der Fehler bleibt an der Liste stehen (ErrorDisplay), statt als Toast
        // wegzublenden — die Seite waere sonst still leer.
        { model with Entries = Failure message; ListActivity = afterPage model.ListActivity }, Cmd.none, NoOp

    | EntriesPageLoaded (_, _, Error message) ->
        // Ein Fehler beim Nachladen loescht die bereits sichtbare Liste nicht: sie
        // bleibt stehen, nur der Hinweis erscheint als Toast.
        { model with ListActivity = afterPage model.ListActivity },
        refreshAfterPage model,
        PostFeedback (loadMoreFailedFeedback message)

    | LoadMoreEntries ->
        // Reiner Wächter: kein zweiter Nachlade-Aufruf waehrend einer laeuft, keiner
        // ohne weitere Seiten, keiner ohne eine erfolgreich geladene erste Seite.
        // Bei veralteter Reihenfolge ruht das Nachladen, bis "Neu laden" die Liste neu aufsetzt.
        // Während eines Nachladens im Hintergrund ruht es auch: die Seite gehörte zum alten Ausschnitt.
        if model.ListActivity <> ListIdle || model.OrderStale || not model.HasMoreEntries || not (RemoteData.isSuccess model.Entries) then
            model, Cmd.none, NoOp
        else
            { model with ListActivity = LoadingMorePage; ListReadSeen = model.BrokenCalls },
            Cmd.ofMsg (RunLoadEntriesPage model.NextPage),
            NoOp

    | RefreshEntries ->
        match model.SelectedFilter, model.Entries with
        | None, _ -> model, Cmd.none, NoOp
        | Some _, Success _ when nextPageLoading model ->
            // Erst die laufende Seite abwarten, dann den ganzen Ausschnitt samt ihr holen.
            { model with ListActivity = LoadingMoreThenRefresh }, Cmd.none, NoOp
        | Some _, Success rows ->
            { model with
                RefreshGeneration = model.RefreshGeneration + 1
                ListActivity = Refreshing rows
                ListReadSeen = model.BrokenCalls },
            Cmd.ofMsg RunRefreshEntries,
            NoOp
        | Some _, _ ->
            // Ohne geladene Liste gibt es keinen Stand zu halten.
            let rebuilt, cmd = rebuildEntries model
            rebuilt, cmd, NoOp

    | RunRefreshEntries ->
        match refreshRequest model with
        | None -> model, Cmd.none, NoOp
        | Some (query, answer) ->
            let cmd =
                Cmd.OfAsync.either
                    (Retry.reading Api.ledger.getLedgerEntriesPage)
                    query
                    (Ok >> answer)
                    (fun ex -> answer (Error (Retry.failureText ex)))
            model, cmd, NoOp

    // Die Antwort eines abgelösten Nachladens oder einer neu aufgebauten Liste: verwerfen.
    | EntriesRefreshed (generation, refresh, _) when generation <> model.EntriesGeneration || refresh <> model.RefreshGeneration ->
        model, Cmd.none, NoOp

    // Ein Einzelbefehl hat seit dem Start eine Zeile geändert (ledger-ct3cx, Review 9bce4247..1dcf9e83):
    // die Antwort kann ihn noch nicht kennen und setzte Zeile, Detail und Zähler auf den alten Stand.
    // Verworfen und neu gefragt, statt Zeilen und Zähler aus zwei Ständen zu mischen.
    | EntriesRefreshed (_, _, Ok _) when (match model.ListActivity with Refreshing basis -> model.Entries <> Success basis | _ -> false) ->
        { model with ListActivity = ListIdle }, refreshUnlessStale model, NoOp

    | EntriesRefreshed (_, _, Ok page) ->
        let refreshed, cmd = applyEntriesRefresh page model
        { refreshed with EntriesLoadedAt = Some DateTime.Now }, cmd, NoOp

    | EntriesRefreshed (_, _, Error message) ->
        // Die Liste bleibt mit Auswahl stehen, nur der Hinweis erscheint.
        // Nach dem Abbruch einer Sammelaktion ist ihre Meldung der einzige Hinweis darauf, sie geht vor (ledger-v8ejy).
        { model with ListActivity = ListIdle },
        Cmd.none,
        (match model.BatchUnclearSince, model.UnclearFeedback with
         | Some _, Some ({ EntryId = None } as unclear) -> PostFeedback unclear.Note
         | _ -> PostFeedback (refreshFailedFeedback message))

    | ToggleIncludeDeleted ->
        // Reine Zustandsänderung plus Neuaufbau über `rebuildWith` (dieselbe Teilung wie
        // beim Filterwechsel `SelectFilter`): der Proxy-Aufruf steckt erst hinter
        // `RunLoadEntriesPage`, nicht in diesem Zweig (ADR 0020).
        rebuildWith { model with IncludeDeleted = not model.IncludeDeleted }

    | ToggleOnlyNeedsReview ->
        // Reine Zustandsänderung plus Neuaufbau über `rebuildWith` (derselbe Schnitt wie
        // `ToggleIncludeDeleted`/ADR 0020): der Proxy-Aufruf steckt erst hinter
        // `RunLoadEntriesPage`, nicht in diesem Zweig.
        rebuildWith { model with OnlyNeedsReview = not model.OnlyNeedsReview }

    | ToggleQuestionFilter asked ->
        // Wie `ToggleWithoutCategory`: reine Zustandsänderung plus Neuaufbau (ADR 0020).
        let filters = { model.Filters with QuestionFor = (if model.Filters.QuestionFor = Some asked then None else Some asked) }
        rebuildWith { model with Filters = filters }

    | ToggleWithoutCategory ->
        // Wie `ToggleOnlyNeedsReview`: reine Zustandsänderung plus Neuaufbau (ADR 0020).
        let filters = { model.Filters with WithoutCategory = not model.Filters.WithoutCategory }
        rebuildWith { model with Filters = filters }

    | ShowOnlyNeedsReview ->
        // „Braucht dich“ (ledger-rd7gb): setzt den Chip, kippt ihn nie zurück. Ist er an, bleibt alles, wie es ist.
        if model.OnlyNeedsReview then model, Cmd.none, NoOp
        else rebuildWith { model with OnlyNeedsReview = true }

    | ShowWithoutCategory ->
        if model.Filters.WithoutCategory then model, Cmd.none, NoOp
        else rebuildWith { model with Filters = { model.Filters with WithoutCategory = true } }

    // ============================================
    // Historie einer Buchung
    // ============================================
    | EntryRowClicked (entry, keys) -> updateCore (rowClickFor model entry keys) model

    | OpenDetail entry ->
        // Im Auswahl-Modus am Handy wählt der Tipp aus (ADR 0053 Punkt 7), er öffnet nichts.
        // Am PC öffnet bei laufender Auswahl ein Klick auf die Zeile ebenfalls kein Detail,
        // er markiert die Zeile nur (ledger-w4vte).
        if model.SelectionMode then
            model, Cmd.none, NoOp
        elif hasSelection model then
            { model with FocusedRow = Some entry.Id }, Cmd.none, NoOp
        elif asksBeforeDetail model then
            { model with CaptureQuestion = Some (DetailFromList entry) }, Cmd.none, NoOp
        else
            let model', cmd = showDetail entry model
            model', cmd, NoOp

    // Im Durchgehen schließt „Details“ nur das Detail: die Karte bleibt und liest die Buchung neu.
    | CloseDetail when model.Review |> Option.exists (fun r -> r.DetailShown) ->
        let model', refresh = closeReviewDetail model
        model', refresh, NoOp
    | CloseDetail -> closeDetail model, Cmd.none, NoOp

    | DetailFormChanged form ->
        { model with DetailForm = form }, Cmd.none, NoOp

    | ListInteractionChanged interaction ->
        { model with ListInteraction = interaction }, Cmd.none, NoOp

    | KeyHintsToggleClicked ->
        { model with KeyHintsExpanded = not model.KeyHintsExpanded }, Cmd.none, NoOp

    // Nachladen derselben Buchung lässt die gezeigte Historie stehen, bis die Antwort da ist; das Öffnen
    // einer Buchung setzt vorher `Loading` (`showDetail`, `ReviewShowDetails`). Ohne offenes Detail der
    // Buchung gibt es nichts zu laden.
    | LoadHistory entryId when model.DetailFor |> Option.exists (fun e -> e.Id = entryId) ->
        let generation = model.HistoryGeneration + 1
        let answer = historyAnswer entryId generation
        let cmd =
            Cmd.OfAsync.either
                (fun id -> Retry.reading Api.ledger.getEntryHistory id)
                entryId
                (fun lines -> answer (Ok lines))
                (fun ex -> answer (Error (Retry.failureText ex)))
        let history =
            match model.History with
            | Success _ -> model.History
            | _ -> Loading
        { model with History = history; HistoryGeneration = generation }, cmd, NoOp
    | LoadHistory _ -> model, Cmd.none, NoOp

    | HistoryLoaded (entryId, generation, Ok lines) when isCurrentHistory entryId generation model ->
        { model with History = Success lines }, Cmd.none, NoOp

    | HistoryLoaded (entryId, generation, Error message) when isCurrentHistory entryId generation model ->
        { model with History = RemoteData.lateFailure message model.History }, Cmd.none, NoOp

    // Die Historie einer Buchung, die nicht mehr im Detail steht (schnelles Weiterspringen,
    // geschlossenes Detail), oder die eines überholten Ladens: verwerfen.
    | HistoryLoaded _ -> model, Cmd.none, NoOp

    | ToggleHistory ->
        let detailId = model.DetailFor |> Option.map (fun d -> d.Id)
        match detailId with
        | Some _ when model.HistoryOpenFor = detailId -> { model with HistoryOpenFor = None }, Cmd.none, NoOp
        | Some _ -> { model with HistoryOpenFor = detailId }, Cmd.none, NoOp
        | None -> model, Cmd.none, NoOp

    | BookingsScrollRemembered y -> { model with BookingsScroll = Some y }, Cmd.none, NoOp
    | BookingsScrollDropped -> { model with BookingsScroll = None }, Cmd.none, NoOp

    // ============================================
    // Filterleiste und Summenzeile (ledger-j8xq4)
    // ============================================

    // Kommt nie an: der Root (`src/Client/State.fs`) fängt `LedgerMsg LoadCategories` ab, setzt den
    // Ladezustand und ruft mit dem Budget aus seinen Settings ab.
    | LoadCategories -> model, Cmd.none, NoOp

    | CategoriesLoaded (generation, result) ->
        // Die Antwort beendet den laufenden Abruf, wenn sie zu ihm gehört. Den Stand setzt sie nur, wenn
        // seit ihrem Start weder ein neuer Abruf noch eine Fortschreibung kam (ledger-pfhdq).
        let fetch =
            match model.CategoriesFetch with
            | CategoriesFetching running when running = generation -> CategoriesIdle
            | other -> other
        let finished = { model with CategoriesFetch = fetch }
        if generation <> model.CategoriesGeneration then
            finished, Cmd.none, NoOp
        else
            match result with
            | Ok categories ->
                { finished with Categories = Success categories; CategoriesLoadedAt = Some DateTime.Now }, Cmd.none, NoOp
            | Error message ->
                // Ein vorhandener Stand bleibt sichtbar (ledger-kwwxz); nur ohne Stand wird der Fehler zum Zustand.
                { finished with Categories = RemoteData.lateFailure message model.Categories }, Cmd.none, NoOp

    // Kommt nie an: der Root (`src/Client/State.fs`) fängt `LedgerMsg EnsureCategoriesFresh` ab und leitet bei
    // altem Stand auf `LoadCategories` um.
    | EnsureCategoriesFresh -> model, Cmd.none, NoOp

    | OpenFilterPopover chip ->
        let model' =
            match chip with
            | CategoryChip ->
                { model with
                    CategoryDraft = model.Filters.CategoryIds
                    CategorySearch = "" }
            | DateChip ->
                { model with
                    DateDraft = model.Filters.DateRange |> Option.defaultValue emptyDateRange
                    DateDraftFromInvalid = false
                    DateDraftToInvalid = false }
            | AmountChip ->
                { model with
                    AmountMinDraft = model.Filters.AmountMin |> Option.map formatAmountDraft |> Option.defaultValue ""
                    AmountMaxDraft = model.Filters.AmountMax |> Option.map formatAmountDraft |> Option.defaultValue "" }
            | NeedsReviewChip -> model
            // Ein Umschalter ohne Popover wie "Zu prüfen".
            | QuestionChip _ -> model
            // Ein Umschalter ohne Popover (ADR 0048): es gibt keinen Entwurf zu setzen.
            | WithoutCategoryChip -> model
        { model' with OpenPopover = Some chip }, Cmd.none, NoOp

    | CloseFilterPopover ->
        // Esc, Klick daneben oder "Schließen": der Entwurf wird verworfen, `Filters`
        // bleibt unangetastet (AC "der vorherige Filterzustand bleibt unverändert").
        { model with OpenPopover = None }, Cmd.none, NoOp

    // -------- Filter-Knöpfe im Detail (ADR 0053, löst das Zellmenü aus ledger-rfq5p ab) --------

    // Beide lassen das Detail offen und mit derselben Buchung stehen: Filtern ändert die
    // Liste, nicht die Buchung.
    | FilterByRowPayee payee ->
        // Die Suche gilt sofort und steht im Feld; die Version steigt, damit eine wartende
        // Eingabe sie nicht überschreibt (ledger-d9z3n). „alle zeigen“ am Payee schließt am Handy (Sheet)
        // das Detail, damit die gefundenen Buchungen zu sehen sind; am PC bleibt das Panel (ledger-zfj78).
        let filters = { model.Filters with Search = Some payee }
        let model = if payeeShowAllClosesDetail model then closeDetail model else model
        rebuildWith { model with Filters = filters; SearchDraft = payee; SearchVersion = model.SearchVersion + 1 }

    | FilterByRowCategory categoryId ->
        // "Ohne Kategorie" verbindet sich mit einer Kategorienauswahl per Oder (ADR 0048)
        // und würde Buchungen ohne Ziel einschließen, die Roman nicht gewählt hat.
        let filters =
            { model.Filters with CategoryIds = Set.singleton categoryId; WithoutCategory = false }
        rebuildWith { model with Filters = filters }

    // -------- Kategorie (Mehrfachauswahl, Click-Commit) --------

    | SetCategorySearch text ->
        { model with CategorySearch = text }, Cmd.none, NoOp

    | ToggleCategoryDraft categoryId ->
        let draft =
            if model.CategoryDraft.Contains categoryId then Set.remove categoryId model.CategoryDraft
            else Set.add categoryId model.CategoryDraft
        { model with CategoryDraft = draft }, Cmd.none, NoOp

    | ResetCategoryDraft ->
        { model with CategoryDraft = Set.empty }, Cmd.none, NoOp

    | ApplyCategoryFilter ->
        if categoryApplyDisabled model.CategoryDraft model.Filters.CategoryIds then
            model, Cmd.none, NoOp
        else
            let filters = { model.Filters with CategoryIds = model.CategoryDraft }
            let recent = pushRecentCategories model.CategoryDraft model.RecentCategories
            let remember = Cmd.ofEffect (fun _ -> writeRecentCategories recent)
            let rebuilt, load = rebuildEntries { model with Filters = filters; OpenPopover = None; RecentCategories = recent }
            rebuilt, Cmd.batch [ load; remember ], NoOp

    | RemoveCategoryFilter ->
        let filters = { model.Filters with CategoryIds = Set.empty }
        rebuildWith { model with Filters = filters }

    // -------- Zeitraum (Schnellwahl schreibt Von/Bis mit) --------

    | SetDateQuick quick ->
        let from_, to_ = quickDateRange DateTime.Today quick
        { model with
            DateDraft = { Quick = Some quick; From = Some from_; To = Some to_ }
            DateDraftFromInvalid = false
            DateDraftToInvalid = false }, Cmd.none, NoOp

    | SetDateDraftFrom entry ->
        let draft = { model.DateDraft with Quick = None }
        match entry with
        | DateField.ValidDate d ->
            { model with DateDraft = { draft with From = Some d }; DateDraftFromInvalid = false }, Cmd.none, NoOp
        | DateField.EmptyDate ->
            { model with DateDraft = { draft with From = None }; DateDraftFromInvalid = false }, Cmd.none, NoOp
        | DateField.InvalidDate _ ->
            { model with DateDraft = draft; DateDraftFromInvalid = true }, Cmd.none, NoOp

    | SetDateDraftTo entry ->
        let draft = { model.DateDraft with Quick = None }
        match entry with
        | DateField.ValidDate d ->
            { model with DateDraft = { draft with To = Some d }; DateDraftToInvalid = false }, Cmd.none, NoOp
        | DateField.EmptyDate ->
            { model with DateDraft = { draft with To = None }; DateDraftToInvalid = false }, Cmd.none, NoOp
        | DateField.InvalidDate _ ->
            { model with DateDraft = draft; DateDraftToInvalid = true }, Cmd.none, NoOp

    | ResetDateDraft ->
        { model with DateDraft = emptyDateRange; DateDraftFromInvalid = false; DateDraftToInvalid = false }, Cmd.none, NoOp

    | ApplyDateFilter when dateDraftHasError model ->
        // Ungültige Eingabe in Von oder Bis: der Filter bleibt, wie er ist.
        model, Cmd.none, NoOp

    | ApplyDateFilter ->
        let range =
            if model.DateDraft.From.IsNone && model.DateDraft.To.IsNone then None
            else Some model.DateDraft
        let filters = { model.Filters with DateRange = range }
        rebuildWith { model with Filters = filters; OpenPopover = None }

    | RemoveDateFilter ->
        let filters = { model.Filters with DateRange = None }
        rebuildWith { model with Filters = filters }

    // -------- Suche (Suchfeld mit Verzögerung, ledger-d9z3n) --------

    | SetSearchDraft text ->
        let newVersion = model.SearchVersion + 1
        { model with SearchDraft = text; SearchVersion = newVersion },
        Debounce.delayedDefault (CommitSearch (text, newVersion)),
        NoOp

    | CommitSearch (text, version) ->
        if version <> model.SearchVersion then
            // Eine spätere Eingabe hat diese Verzögerung schon überholt.
            model, Cmd.none, NoOp
        else
            let search = searchOfText text
            if search = model.Filters.Search then
                model, Cmd.none, NoOp
            else
                rebuildWith { model with Filters = { model.Filters with Search = search } }

    // -------- Filter-Sheet unter 1024 px (ledger-d9z3n) --------

    | OpenFilterSheet ->
        // Die Betragsfelder zeigen den geltenden Filter, wie beim Öffnen des Betrags-Popovers. Das Sheet beginnt mit
        // den Filtern, nie in einer Auswahl (ledger-npqcb).
        { model with
            FilterSheetOpen = true
            OpenPopover = None
            SortSheetOpen = false
            AmountMinDraft = model.Filters.AmountMin |> Option.map formatAmountDraft |> Option.defaultValue ""
            AmountMaxDraft = model.Filters.AmountMax |> Option.map formatAmountDraft |> Option.defaultValue "" },
        Cmd.none,
        NoOp

    | CloseFilterSheet ->
        // Schließen schließt das ganze Sheet, auch aus einer Auswahl heraus (ledger-npqcb); ihr Entwurf verfällt.
        if model.FilterSheetOpen then
            { model with FilterSheetOpen = false; OpenPopover = None; SortSheetOpen = false }, Cmd.none, NoOp
        else
            model, Cmd.none, NoOp

    | BackToFilterSheet ->
        // „Zurück“ aus Kategorie, Zeitraum oder Sortieren: die Filter stehen wieder, der Entwurf verfällt.
        if model.FilterSheetOpen then
            { model with OpenPopover = None; SortSheetOpen = false }, Cmd.none, NoOp
        else
            model, Cmd.none, NoOp

    // -------- Betrag (Suchfeld mit Verzögerung, Von/Bis) --------

    // Ein unlesbarer Text lässt seine Grenze stehen (`amountFilterValue`, ledger-dn4vy): vorher nahm „abc“
    // einen aktiven Filter still weg.
    // Die Felder nehmen kein Vorzeichen an (ADR 0095): „-“ und „+“ fallen schon beim Tippen weg.
    | SetAmountMinDraft typed ->
        let text = withoutAmountSign typed
        let newVersion = model.AmountVersion + 1
        let filters = model.Filters
        { model with AmountMinDraft = text; AmountVersion = newVersion },
        Debounce.delayedDefault (
            CommitAmountFilter (amountFilterValue filters.AmountMin text, amountFilterValue filters.AmountMax model.AmountMaxDraft, newVersion)
        ),
        NoOp

    | SetAmountMaxDraft typed ->
        let text = withoutAmountSign typed
        let newVersion = model.AmountVersion + 1
        let filters = model.Filters
        { model with AmountMaxDraft = text; AmountVersion = newVersion },
        Debounce.delayedDefault (
            CommitAmountFilter (amountFilterValue filters.AmountMin model.AmountMinDraft, amountFilterValue filters.AmountMax text, newVersion)
        ),
        NoOp

    | CommitAmountFilter (min_, max_, version) ->
        if version <> model.AmountVersion then
            model, Cmd.none, NoOp
        else
            let filters = { model.Filters with AmountMin = min_; AmountMax = max_ }
            rebuildWith { model with Filters = filters }

    | RemoveAmountFilter ->
        let filters = { model.Filters with AmountMin = None; AmountMax = None }
        // Ein wartendes `CommitAmountFilter` ist überholt (ledger-ct3cx).
        rebuildWith { model with Filters = filters; AmountMinDraft = ""; AmountMaxDraft = ""; AmountVersion = model.AmountVersion + 1 }

    | RemoveAmountAndDirection ->
        let filters = { model.Filters with AmountMin = None; AmountMax = None; AmountDirection = AllDirections }
        rebuildWith { model with Filters = filters; AmountMinDraft = ""; AmountMaxDraft = ""; AmountVersion = model.AmountVersion + 1 }

    | SetAmountDirection direction ->
        // Wirkt sofort wie ein Schalter, ohne Verzögerung (ADR 0095).
        if direction = model.Filters.AmountDirection then
            model, Cmd.none, NoOp
        else
            rebuildWith { model with Filters = { model.Filters with AmountDirection = direction } }

    | ClearAllFilters ->
        // Alle Filter, auch „Zu prüfen“, „An <Name>“, „Ohne Kategorie“, Sortierung, „Gelöschte zeigen“
        // und die Suche; das Konto bleibt (ledger-d9z3n). `clearAllFilters` ist rein und testbar.
        rebuildWith (clearAllFilters model)

    // ============================================
    // Prüfvermerk setzen (ledger-r777c, ADR 0050)
    // ============================================

    | StartSetReviewMark (entryId, target) ->
        whenRowIdle ReviewMarkLock entryId model (fun () ->
            { model with ReviewMarkRows = model.ReviewMarkRows |> Map.add entryId ReviewMarkSending },
            Cmd.ofMsg (RunSetReviewMark (entryId, target)),
            NoOp)

    | RunSetReviewMark (entryId, target) ->
        let cmd = Retry.sending (Api.ledger.setReviewMark entryId) target (fun result -> ReviewMarkSet (entryId, target, result))
        model, cmd, NoOp

    | ReviewMarkSet (entryId, target, Ok outcome) ->
        // Nach "Geprüft" ist nichts mehr zu prüfen (approved, cleared mindestens bestätigt),
        // nach "Ungeprüft" ist die Buchung wieder zu prüfen (approved = false). Ziel gleich
        // Ist ändert daran nichts.
        let model' = applyReviewMarkResult entryId (target = Unreviewed) model
        model', afterEntryChange entryId model', NoOp

    | ReviewMarkSet (entryId, target, Error failure) ->
        let unclear = if target = Unreviewed then "der Prüfvermerk aufgehoben ist" else "der Prüfvermerk gesetzt ist"
        let line = FailureLine.ofFailure "Prüfvermerk nicht gesetzt" unclear failure
        { model with ReviewMarkRows = model.ReviewMarkRows |> Map.add entryId (ReviewMarkCommandFailed line) },
        Cmd.none,
        NoOp

    // ============================================
    // Wisch nach rechts: geprüft, mit Rückgängig (ledger-th36h)
    // ============================================

    | StartSwipeReviewed entryId ->
        // Nur eine zu prüfende Zeile, die nicht schon sendet. Eine geprüfte Zeile bleibt
        // bei `NoChange`: kein Aufruf, kein Toast.
        let entry =
            match model.Entries with
            | Success entries -> entries |> List.tryFind (fun e -> e.Id = entryId)
            | _ -> None
        whenRowIdle ReviewMarkLock entryId model (fun () ->
            match entry with
            | Some e when swipeAppliesTo e ->
                { model with ReviewMarkRows = model.ReviewMarkRows |> Map.add entryId ReviewMarkSending },
                Cmd.ofMsg (RunSwipeReviewed entryId),
                NoOp
            | _ -> model, Cmd.none, NoOp)

    | RunSwipeReviewed entryId ->
        let payee =
            match model.Entries with
            | Success entries -> entries |> List.tryFind (fun e -> e.Id = entryId) |> Option.bind (fun e -> e.Payee)
            | _ -> None
        let cmd = Retry.sending (Api.ledger.setReviewMark entryId) Reviewed (fun result -> SwipeReviewedDone (entryId, payee, result))
        model, cmd, NoOp

    | SwipeReviewedDone (entryId, payee, Ok outcome) ->
        let model' = applySwipeReviewed entryId model
        let external =
            match outcome.Change with
            | ReviewMarkUnchanged -> NoOp
            | ReviewMarkChanged -> PostFeedback (swipeReviewedFeedback payee entryId outcome.Previous)
        model', afterEntryChange entryId model', external

    | SwipeReviewedDone (entryId, _, Error failure) ->
        let line = FailureLine.ofFailure "Nicht geprüft" "der Prüfvermerk gesetzt ist" failure
        { model with ReviewMarkRows = model.ReviewMarkRows |> Map.add entryId (ReviewMarkCommandFailed line) },
        Cmd.none,
        PostFeedback (FailureLine.note line)

    | StartUndoReviewMark (entryId, previous) ->
        whenRowIdle ReviewMarkLock entryId model (fun () ->
            { model with ReviewMarkRows = model.ReviewMarkRows |> Map.add entryId ReviewMarkSending },
            Cmd.ofMsg (RunUndoReviewMark (entryId, previous)),
            NoOp)

    | RunUndoReviewMark (entryId, previous) ->
        let cmd = Retry.sending (Api.ledger.restoreReviewMark entryId) previous (fun result -> ReviewMarkRestored (entryId, previous, result))
        model, cmd, NoOp

    | ReviewMarkRestored (entryId, previous, Ok outcome) ->
        // „Rückgängig“ nach „Passt“ im Durchgehen (ledger-pz5wv): die Karte steht schon wieder da, die Zeile zeigt den
        // Hinweis, ohne Meldung wie in der Liste.
        let settled = takeAwait ((=) (AwaitUndo (UndoConfirmed (entryId, previous)))) model |> Option.map snd |> Option.defaultValue model
        let model' = applyUndoReviewMark entryId previous settled
        model', afterEntryChange entryId model', NoOp

    | ReviewMarkRestored (entryId, previous, Error failure) ->
        let line = undoFailureLine "der Prüfvermerk zurückgesetzt ist" failure
        let failed = { model with ReviewMarkRows = model.ReviewMarkRows |> Map.add entryId (ReviewMarkCommandFailed line) }
        let undo = UndoConfirmed (entryId, previous)
        match takeAwait ((=) (AwaitUndo undo)) failed with
        // Die Karte bleibt stehen, die Zeile zeigt „Rückgängig nicht möglich“ (rot) oder den unklaren Ausgang mit „Erneut“.
        | Some (_, settled) ->
            setReviewLast (Some (reviewLastFor settled entryId LastUndone (failedLastOutcome line) (Some (LastRetry (RetryUndo undo))))) settled,
            Cmd.none,
            NoOp
        | None -> failed, Cmd.none, PostFeedback (FailureLine.note line)

    // ============================================
    // Kategorie ändern im Detail (ledger-sfab0, ADR 0055)
    // ============================================

    | OpenCategoryPicker entryId ->
        // Nur für die Buchung im offenen Detail und nur, wenn sie änderbar ist; sonst bleibt der
        // Picker zu (gesperrte Fälle haben einen Pfeil ohne Wirkung).
        match findEntry model entryId with
        | Some entry when categoryChangeable model entry
                          && model.DetailFor |> Option.exists (fun d -> d.Id = entryId) ->
            let current = entry.CategoryId |> Option.map YnabCategoryId
            let suggestions =
                match entry.Payee with
                | Some payee when not (String.IsNullOrWhiteSpace payee) ->
                    Cmd.ofMsg (RunLoadCategorySuggestions (entryId, payee, current))
                | _ -> Cmd.none
            // Die Sicht „Übertragsziele“ für den Abschnitt "Übertrag auf Konto" (ledger-qvjvs, ledger-fb961).
            let loadTargets = loadTransferTargets model
            { model with CategoryPickerFor = Some entryId; CategorySuggestions = []; CategoryCard = None; AskMenu = None },
            // Der Aufruf je Öffnung lädt die Kategorien nur bei Stand über zwei Minuten nach
            // (ledger-kwwxz) und holt die Vorschläge zum Payee.
            Cmd.batch [ Cmd.ofMsg EnsureCategoriesFresh; suggestions; loadTargets ],
            NoOp
        | _ -> model, Cmd.none, NoOp

    | CloseCategoryPicker -> { model with CategoryPickerFor = None; CategorySuggestions = [] }, Cmd.none, NoOp

    | RunLoadCategorySuggestions (entryId, payee, current) ->
        let cmd =
            Cmd.OfAsync.either
                (Retry.reading (Api.ledger.getPayeeCategorySuggestions payee))
                current
                (fun ids -> CategorySuggestionsLoaded (entryId, Ok ids))
                (fun ex -> CategorySuggestionsLoaded (entryId, Error (Retry.failureText ex)))
        model, cmd, NoOp

    | CategorySuggestionsLoaded (entryId, result) when model.CategoryPickerFor = Some entryId ->
        // Ein Fehler lässt den Abschnitt weg; der Picker bleibt benutzbar.
        let ids = match result with Ok ids -> ids | Error _ -> []
        { model with CategorySuggestions = ids }, Cmd.none, NoOp

    // Die Antwort für einen Picker, der inzwischen zu ist oder zu einer anderen Buchung gehört.
    | CategorySuggestionsLoaded _ -> model, Cmd.none, NoOp

    | StartSetEntryCategory (entryId, newId) ->
        whenRowIdle CategoryLock entryId model (fun () ->
            match findEntry model entryId with
            | Some entry when categoryChangeable model entry ->
                { clearDetailNote entryId (clearReviewField entryId model) with
                    CategoryRows = model.CategoryRows |> Map.add entryId CategorySending
                    CategoryPickerFor = None
                    CategorySuggestions = []
                    CategoryCard = None
                    RuleOffer = None
                    RuleChoices = model.RuleChoices |> Map.remove entryId
                    RecentCategories = rememberPickedCategory newId model.RecentCategories },
                Cmd.batch [
                    Cmd.ofMsg (RunSetEntryCategory (entryId, newId))
                    Cmd.ofEffect (fun _ -> writeRecentCategories (rememberPickedCategory newId model.RecentCategories))
                ],
                NoOp
            | _ -> model, Cmd.none, NoOp)

    | RunSetEntryCategory (entryId, newId) ->
        let cmd = Retry.sending (Api.ledger.setEntryCategory entryId) newId (fun result -> EntryCategorySet (entryId, newId, result))
        model, cmd, NoOp

    // Die Wahl einer Regel (categorization-gkrpn): die Kategorie steht, jetzt der Vorrang. Die Meldung steht an der Karte, auch wenn
    // daneben „Details“ offen sind; nach einer neuen Regel fragt BB nicht, diese hier gibt die Kategorie ja schon.
    | RuleCategorySet model (choice, outcome) ->
        let entryId, newId = choice.EntryId, Some choice.Winner.CategoryId
        let changed = asChanged outcome
        let model', cmd =
            applyCategoryResult entryId newId None true changed model
            |> afterTransferCleared entryId changed
        // Ob ein früherer Versuch im Verfügbar schon steckt, weiß nur der Server.
        let reload = if outcome.Change = CategoryUnchanged then Cmd.ofMsg LoadCategories else Cmd.none
        // Für das Leuchten des Felds und Taste Z; zu lesen ist stattdessen die Zeile zur Wahl.
        let name = categoryOfId model newId |> Option.map (fun c -> c.Name) |> Option.defaultValue choice.Winner.CategoryName
        // Nur auf ihrer Karte: nach „Lena fragen“ steht schon die nächste da, und Z gilt deren Zeile.
        let noted, timer =
            if isReviewCard model' entryId then postReviewFieldNote entryId (name, None) (UndoCategory (entryId, None)) model'
            else model', Cmd.none
        let saving, saveCmd = saveRulePrecedence choice noted
        saving, Cmd.batch [ cmd; afterCategoryChange entryId changed model'; reload; timer; saveCmd ], NoOp

    | EntryCategorySet (entryId, newId, Ok outcome) ->
        let model', cmd =
            applyCategoryResult entryId newId None true outcome model
            |> afterTransferCleared entryId outcome
        // Das Angebot „Regel anlegen?“: erst fragt der Server, ob eine Regel die Kategorie schon gibt (ledger-hg5m5).
        let model', cmd =
            match outcome.Change, ruleOfferCheckFor model' entryId newId with
            | CategoryChanged, Some (subject, categoryId) ->
                { model' with RuleOffer = Some (RuleOfferChecking (entryId, categoryId, subject)) },
                Cmd.batch [ cmd; Cmd.ofMsg (RunCheckRuleOffer (entryId, subject, categoryId)) ]
            | _ -> model', cmd
        let newName = categoryOfId model newId |> Option.map (fun c -> c.Name)
        let route = detailNoteRoute model entryId
        let payee = findEntry model entryId |> Option.bind (fun e -> e.Payee)
        let cmd = Cmd.batch [ cmd; afterCategoryChange entryId outcome model' ]
        match outcome.Change with
        | CategoryUnchanged -> model', cmd, NoOp
        | CategoryChanged ->
            let undo = undoKindFor entryId outcome
            match route with
            // Die Karte des Durchgehens ohne „Details“ (ledger-mf2bg): das Feld leuchtet, darunter Name und Verfügbares
            // mit „Rückgängig“. Kein Toast.
            | NoteOnReviewCard ->
                let text = reviewCategoryNoteText newName (categoryOfId model' newId |> Option.bind (fun c -> c.Available))
                let noted, timer = postReviewFieldNote entryId text undo model'
                noted, Cmd.batch [ cmd; timer ], NoOp
            | _ -> reportDetailNote route (categoryChangedNote entryId payee newId.IsNone undo) NoOp (model', cmd)

    | EntryCategorySet (entryId, newId, Error failure) ->
        // Scheitert die Kategorie einer Wahl, geht kein Vorrang hinaus; „Erneut“ holt die ganze Wahl nach.
        let retry =
            match ruleChoiceIn EntryRules.SettingCategory entryId model with
            | Some choice -> RetryRuleChoice choice
            | None -> RetryCategory (entryId, newId)
        categoryCommandFailed
            entryId
            AtCategory
            "Nicht geändert"
            (FailureLine.ofFailure "Kategorie nicht geändert" "die Kategorie geändert ist" failure)
            (LastCategoryChanged, retry)
            (withoutRuleChoice entryId model)

    // Der Betrag der Regel läuft noch: mit der Kategorie ginge das Angebot weg, und niemand sähe, dass die Regel sich änderte.
    | StartUndoCategory (entryId, _) when ruleAmountRunsFor model entryId -> model, Cmd.none, NoOp

    | StartUndoCategory (entryId, previous) ->
        whenRowIdle CategoryLock entryId model (fun () ->
            // „Rückgängig“ nimmt mit der Kategorie auch das Angebot weg (ledger-hg5m5).
            { model with CategoryRows = model.CategoryRows |> Map.add entryId CategorySending; RuleOffer = None },
            Cmd.ofMsg (RunUndoCategory (entryId, previous)),
            NoOp)

    | RunUndoCategory (entryId, previous) ->
        let cmd = Retry.sending (Api.ledger.setEntryCategory entryId) (previous |> Option.map (fun p -> p.CategoryId)) (fun result -> EntryCategoryRestored (entryId, previous, result))
        model, cmd, NoOp

    // „Rückgängig“ an der Wahl einer Regel ist durch: die Frage steht wieder da.
    | RuleCategoryUndone model (choice, Ok outcome) ->
        let entryId = choice.EntryId
        let changed = asChanged outcome
        let model', cmd =
            applyCategoryResult entryId None None false changed (withoutRuleChoice entryId model)
            |> afterTransferCleared entryId changed
        let reload = if outcome.Change = CategoryUnchanged then Cmd.ofMsg LoadCategories else Cmd.none
        clearReviewField entryId (askAgain choice model'), Cmd.batch [ cmd; afterCategoryChange entryId changed model'; reload ], NoOp

    | RuleCategoryUndone model (choice, Error failure) ->
        ruleChoiceFailed
            choice
            EntryRules.ChoiceUndoFailed
            (FailureLine.ofFailure "Kategorie nicht zurückgesetzt" "die Kategorie zurückgesetzt ist" failure)
            { model with CategoryRows = model.CategoryRows |> Map.remove choice.EntryId }

    | EntryCategoryRestored (entryId, previous, Ok outcome) ->
        // Ohne neue Karte, mit vertauschten Kategorien in Available. Im Detail steht danach die alte Kategorie im Feld,
        // die Bestätigung verschwindet (ledger-p5y9s).
        let newId = previous |> Option.map (fun p -> p.CategoryId)
        let fallback = previous |> Option.map (fun p -> p.CategoryName)
        let model', cmd =
            applyCategoryResult entryId newId fallback false outcome model
            |> afterTransferCleared entryId outcome
        let name = categoryOfId model newId |> Option.map (fun c -> c.Name) |> Option.orElse fallback
        let cmd = Cmd.batch [ cmd; afterCategoryChange entryId outcome model' ]
        let route = detailNoteRoute model entryId
        if route = NoteOnReviewCard then
            clearReviewField entryId model', cmd, NoOp
        else
            restoredAtField
                route
                (outcome.Change = CategoryChanged)
                (categoryRestoredToastText name)
                (clearDetailNote entryId model', cmd)

    | EntryCategoryRestored (entryId, previous, Error failure) ->
        let line = undoFailureLine "die Kategorie zurückgesetzt ist" failure
        categoryCommandFailed
            entryId
            AtCategory
            line.Title
            line
            (LastUndone, RetryFieldUndo (UndoCategory (entryId, previous)))
            model

    | StartSetEntryTransfer (entryId, account, undo) ->
        whenRowIdle CategoryLock entryId model (fun () ->
            match findEntry model entryId with
            | Some entry when categoryChangeable model entry ->
                let model = if undo then model else clearDetailNote entryId (clearReviewField entryId model)
                { model with
                    CategoryRows = model.CategoryRows |> Map.add entryId CategorySending
                    CategoryPickerFor = None
                    CategorySuggestions = []
                    CategoryCard = None },
                Cmd.ofMsg (RunSetEntryTransfer (entryId, account, undo)),
                NoOp
            | _ -> model, Cmd.none, NoOp)

    | RunSetEntryTransfer (entryId, account, undo) ->
        let cmd = Retry.sending (Api.ledger.setEntryTransfer entryId) account (fun result -> EntryTransferSet (entryId, account, undo, result))
        model, cmd, NoOp

    | EntryTransferSet (entryId, account, undo, Ok outcome) ->
        let model' = applyTransferResult entryId account outcome model
        let name = transferAccountName model account
        let model' = applyChangedEntries outcome model'
        let cmd = if outcome.Change = CategoryChanged then afterBookingChange MoneyMoved entryId model' else Cmd.none
        let route = detailNoteRoute model entryId
        match outcome.Change with
        | CategoryUnchanged -> model', cmd, NoOp
        // Die Karte des Durchgehens ohne „Details“ (ledger-mf2bg): „Gegenbuchung angelegt“ (oder „Mit Buchung vom …
        // verbunden“) am Feld, Rücknahme ohne Meldung wie bei der Kategorie. Kein Toast.
        | CategoryChanged when undo && route = NoteOnReviewCard -> clearReviewField entryId model', cmd, NoOp
        | CategoryChanged when route = NoteOnReviewCard ->
            // Ohne YNAB-Ziel kann BB eine vorhandene Buchung verbunden haben (ledger-g4d0b), dann deren Satz.
            let noteText = transferSetNoteText outcome.LinkedCounterpartDate
            let noted, timer = postReviewFieldNote entryId (noteText, None) (undoKindFor entryId outcome) model'
            noted, Cmd.batch [ cmd; timer ], NoOp
        | CategoryChanged when undo ->
            restoredAtField route true (transferUndoneToastText name) (clearDetailNote entryId model', cmd)
        | CategoryChanged ->
            let kind = undoKindFor entryId outcome
            let payee = findEntry model entryId |> Option.bind (fun e -> e.Payee)
            reportDetailNote route (transferSetNote entryId name payee outcome.LinkedCounterpartDate kind) NoOp (model', cmd)

    | EntryTransferSet (entryId, account, true, Error failure) ->
        let line = undoFailureLine "der Übertrag zurückgesetzt ist" failure
        categoryCommandFailed entryId AtCategory line.Title line (LastUndone, RetryFieldUndo (UndoTransfer (entryId, account))) model

    | EntryTransferSet (entryId, account, false, Error failure) ->
        let line = FailureLine.ofFailure "Übertrag nicht gesetzt" "der Übertrag gesetzt ist" failure
        categoryCommandFailed entryId AtCategory "Nicht gesetzt" line (LastTransferSet, RetryTransfer (entryId, account)) model

    // ============================================
    // Rückfrage an einen Nutzer (ledger-p2hd0)
    // ============================================

    | ToggleAskMenu place ->
        // Offen steht höchstens eine Auswahl: „Fragen“ schließt den Kategorie-Picker und umgekehrt.
        if model.AskMenu = Some place then
            { model with AskMenu = None }, Cmd.none, NoOp
        else
            { model with AskMenu = Some place; BatchCategoryPickerOpen = false; CategoryPickerFor = None; CategorySuggestions = [] },
            Cmd.none,
            NoOp

    | CloseAskMenu -> { model with AskMenu = None }, Cmd.none, NoOp

    | StartQuestion (entryId, command) ->
        whenRowIdle QuestionLock entryId model (fun () ->
            match findEntry model entryId with
            | Some entry when questionCommandAllowed model.Users entry command ->
                // Die neue Aktion nimmt eine stehende Bestätigung im Detail weg (ledger-enjex).
                let model = clearDetailNote entryId model
                { model with QuestionRows = model.QuestionRows |> Map.add entryId QuestionSending; AskMenu = None },
                Cmd.ofMsg (RunQuestion (entryId, command)),
                NoOp
            | _ -> { model with AskMenu = None }, Cmd.none, NoOp)

    | RunQuestion (entryId, command) ->
        let call () =
            match command with
            | AskUser user -> Api.ledger.askUser entryId user.Id
            | WithdrawQuestion questionId -> Api.ledger.withdrawQuestion entryId questionId
            | ResolveQuestion questionId -> Api.ledger.resolveQuestion entryId questionId
        let cmd = Retry.sending call () (fun result -> QuestionAnswered (entryId, command, result))
        model, cmd, NoOp

    | QuestionAnswered (entryId, command, Ok outcome) ->
        match takeAwait ((=) (AwaitQuestion entryId)) model with
        // Von der Karte aus steht das Ergebnis in der Zeile unter „Passt, weiter“ (ledger-pz5wv), kein Toast.
        | Some (_, settled) ->
            let model' = applyQuestionResult entryId outcome settled
            let undo = outcome.Undo |> Option.map (UndoQuestionChange >> LastUndo)
            let model' = setReviewLast (Some (reviewLastFor model' entryId (LastQuestion command) LastDone undo)) model'
            model', afterEntryChange entryId model', NoOp
        | None ->
            let model' = applyQuestionResult entryId outcome model
            let cmd = afterEntryChange entryId model'
            match outcome.Undo with
            // Schon im Zielstand: die Zeile zeigt ihn jetzt, zu melden ist nichts.
            | None -> model', cmd, NoOp
            | Some undo when detailShows model entryId ->
                let payee = findEntry model entryId |> Option.bind (fun e -> e.Payee)
                let model'', timer = postDetailNote (questionNote entryId command undo payee) model'
                model'', Cmd.batch [ cmd; timer ], NoOp
            | Some undo ->
                let action = { Label = undoToastLabel; Kind = UndoQuestion undo }
                model', cmd, ShowToastWithAction (questionDoneText command, ToastSuccess, action)

    // Der Server lehnt ab (etwa weil inzwischen jemand umgefragt hat) oder die Antwort fehlt: die Buchung liest neu, damit
    // die Frage dasteht, die wirklich gilt. Im offenen Detail steht der Fehler am Platz der Aktion, ohne Toast.
    | QuestionAnswered (entryId, command, Error failure) ->
        match takeAwait ((=) (AwaitQuestion entryId)) model with
        // Von der Karte aus, die nach „fragen“ schon weiter ist: der Fehler holt sie zurück (ledger-nc708), außer auf der
        // gezeigten Karte steht eine Eingabe offen, der Sprung schlösse sie samt Entwurf. Die Zeile nennt den Grund.
        | Some (_, settled) ->
            let returned, showCmd = returnToReviewCard entryId settled
            let failed = { returned with QuestionRows = returned.QuestionRows |> Map.add entryId (QuestionFailed failure) }
            // Eine Ablehnung bliebe beim zweiten Mal dieselbe: „Erneut“ steht nur nach verlorener Antwort da.
            let retry =
                match failure with
                | CallBroken _ -> Some (LastRetry (RetryQuestion (entryId, command)))
                | CallRefused _ -> None
            setReviewLast (Some (reviewLastFor failed entryId (LastQuestion command) (questionLastOutcome failure) retry)) failed,
            Cmd.batch [ showCmd; rereadQuestion entryId failed ],
            NoOp
        | None ->
            let failed, cmd, external =
                questionFailedAt entryId (questionNoteField command) questionNotChangedText failure model
            failed, Cmd.batch [ cmd; rereadQuestion entryId failed ], external

    | StartUndoQuestion undo ->
        // Im Durchgehen holt „Rückgängig“ die Karte zurück (ledger-v6s7c). Gesperrt bleibt auch die Karte, wo sie ist.
        whenRowIdle QuestionLock undo.EntryId model (fun () ->
            let returned, showCmd = returnToReviewCard undo.EntryId model
            { returned with QuestionRows = returned.QuestionRows |> Map.add undo.EntryId QuestionSending; AskMenu = None },
            Cmd.batch [ showCmd; Cmd.ofMsg (RunUndoQuestion undo) ],
            NoOp)

    | RunUndoQuestion undo ->
        let cmd = Retry.sending Api.ledger.undoQuestion undo (fun result -> QuestionUndone (undo, result))
        model, cmd, NoOp

    | QuestionUndone (undo, Ok outcome) ->
        let entryId = undo.EntryId
        match takeAwait ((=) (AwaitUndo (UndoQuestionChange undo))) model with
        // „Rückgängig“ aus der Zeile im Durchgehen (ledger-pz5wv): die Karte steht wieder da, kein Toast.
        | Some (_, settled) ->
            let model' = applyQuestionResult entryId outcome settled
            model', afterEntryChange entryId model', NoOp
        | None ->
            // Der Rücknahme-Toast hat kein "Rückgängig" (eine Aktion, ein Toast, eine Rücknahme); im offenen Detail
            // entfällt er (ledger-enjex).
            let model' = applyQuestionResult entryId outcome model
            restoredAtField
                (detailNoteRoute model entryId)
                outcome.Undo.IsSome
                questionUndoneText
                (clearDetailNote entryId model', afterEntryChange entryId model')

    | QuestionUndone (undo, Error failure) ->
        let entryId = undo.EntryId
        match takeAwait ((=) (AwaitUndo (UndoQuestionChange undo))) model with
        | Some (_, settled) ->
            let failed = { settled with QuestionRows = settled.QuestionRows |> Map.add entryId (QuestionFailed failure) }
            let retry = Some (LastRetry (RetryUndo (UndoQuestionChange undo)))
            setReviewLast (Some (reviewLastFor failed entryId LastUndone (questionLastOutcome failure) retry)) failed,
            rereadQuestion entryId failed,
            NoOp
        | None ->
            let field =
                match detailNoteFieldOf model entryId with
                | AtQuestion -> AtQuestion
                | _ -> AtAsk
            let failed, cmd, external = questionFailedAt entryId field "Rückgängig nicht möglich" failure model
            failed, Cmd.batch [ cmd; rereadQuestion entryId failed ], external

    // ============================================
    // Memo bearbeiten im Detail (ledger-fa1fp, ADR 0062)
    // ============================================

    | StartMemoEdit entryId ->
        match findEntry model entryId with
        // Neben einer offenen Eingabe nicht, auch nicht neben demselben Memo: der Entwurf ginge verloren (ledger-t5qsd).
        | Some entry when (memoActionFor entry).DisabledReason.IsNone
                          && not (entryInputOpen model)
                          && (model.MemoRows |> Map.tryFind entryId) <> Some MemoSending ->
            { model with
                MemoEdit = Some { MemoEntryId = entryId; MemoDraft = memoTextOf entry |> Option.defaultValue "" }
                MemoRows = model.MemoRows |> Map.remove entryId },
            Cmd.none,
            NoOp
        | _ -> model, Cmd.none, NoOp

    | MemoEditChanged text ->
        match model.MemoEdit with
        | Some edit ->
            // Tippen nimmt eine Ablehnung zurück, ein unklarer Ausgang bleibt bis zum Speichern oder Abbrechen (ledger-y73w7).
            let rows =
                match model.MemoRows |> Map.tryFind edit.MemoEntryId with
                | Some (MemoCommandFailed line) when FailureLine.isUnclear line -> model.MemoRows
                | _ -> model.MemoRows |> Map.remove edit.MemoEntryId
            { model with MemoEdit = Some { edit with MemoDraft = memoDraftOfInput text }; MemoRows = rows },
            Cmd.none,
            NoOp
        | None -> model, Cmd.none, NoOp

    | CancelMemoEdit ->
        match model.MemoEdit with
        | Some edit when (model.MemoRows |> Map.tryFind edit.MemoEntryId) <> Some MemoSending ->
            { model with MemoEdit = None; MemoRows = model.MemoRows |> Map.remove edit.MemoEntryId }, Cmd.none, NoOp
        | _ -> model, Cmd.none, NoOp

    | StartSaveMemo entryId ->
        whenRowIdle MemoLock entryId model (fun () ->
            match model.MemoEdit, findEntry model entryId with
            | Some edit, Some entry when edit.MemoEntryId = entryId
                                         && (memoActionFor entry).DisabledReason.IsNone
                                         && (memoDraftProblem edit.MemoDraft).IsNone ->
                if memoDraftChangesEntry edit.MemoDraft entry then
                    // Die neue Aktion nimmt eine stehende Bestätigung im Detail weg (ledger-enjex).
                    let model = clearDetailNote entryId model
                    { model with MemoRows = model.MemoRows |> Map.add entryId MemoSending },
                    Cmd.ofMsg (RunSetMemo (entryId, edit.MemoDraft)),
                    NoOp
                else
                    // Gleiches Memo: nichts zu speichern, das Feld schließt ohne Aufruf und ohne alten Hinweis.
                    { model with MemoEdit = None; MemoRows = model.MemoRows |> Map.remove entryId }, Cmd.none, NoOp
            | _ -> model, Cmd.none, NoOp)

    | RunSetMemo (entryId, text) ->
        let cmd = Retry.sending (Api.ledger.setEntryMemo entryId) text (fun result -> MemoSet (entryId, result))
        model, cmd, NoOp

    | MemoSet (entryId, Ok outcome) ->
        let model' = applyMemoResult entryId outcome model
        match outcome.MemoChange with
        | MemoUnchanged -> model', Cmd.none, NoOp
        | MemoChanged ->
            let cmd = afterBookingChange OnlyThisEntry entryId model'
            let payee = findEntry model entryId |> Option.bind (fun e -> e.Payee)
            let note = memoChangedNote entryId outcome.PreviousMemo outcome.CurrentMemo payee
            // Die Karte des Durchgehens ohne „Details“ meldet wie bisher (ledger-pz5wv).
            let onCard =
                let text =
                    if isReviewCard model' entryId then reviewMemoToastText outcome.CurrentMemo
                    else memoToastText outcome.PreviousMemo outcome.CurrentMemo
                let action = { Label = undoToastLabel; Kind = UndoMemo (entryId, outcome.PreviousMemo) }
                ShowToastWithAction (text, ToastSuccess, action)
            match detailNoteRoute model entryId, model'.Review with
            // Auf der Karte „Fragen an dich“ ist das Memo ein Feld: das Ergebnis steht in der Zeile unter dem Knopf.
            | NoteOnReviewCard, Some ({ Kind = QuestionWalk } as review) ->
                { model' with Review = Some (withDetailNoteLine note review) }, cmd, NoOp
            | route, _ -> reportDetailNote route note onCard (model', cmd)

    // Das Eingabefeld bleibt mit dem Entwurf offen, der Grund steht im Editor (`Problem`), kein Toast (ledger-enjex).
    // Ist der Editor zur Antwort schon zu, steht er unter „Memo“, bei geschlossenem Detail in der Leiste.
    | MemoSet (entryId, Error failure) ->
        let line = FailureLine.ofFailure "Memo nicht geändert" "das Memo geändert ist" failure
        let failRow (m: Model) = { m with MemoRows = m.MemoRows |> Map.add entryId (MemoCommandFailed line) }
        let editorOpen = model.MemoEdit |> Option.exists (fun e -> e.MemoEntryId = entryId)
        if editorOpen && (detailShows model entryId || isReviewCard model entryId) then
            failRow model, Cmd.none, NoOp
        else
            fieldCommandFailed
                entryId
                (commandFailedNote entryId AtMemo "Nicht geändert" line)
                failRow
                (fun m -> { m with MemoRows = m.MemoRows |> Map.remove entryId })
                (failureToast line)
                model

    | StartUndoMemo (entryId, previous) ->
        whenRowIdle MemoLock entryId model (fun () ->
            { model with MemoRows = model.MemoRows |> Map.add entryId MemoSending },
            Cmd.ofMsg (RunUndoMemo (entryId, previous)),
            NoOp)

    | RunUndoMemo (entryId, previous) ->
        let cmd = Retry.sending (Api.ledger.setEntryMemo entryId) (previous |> Option.defaultValue "") (fun result -> MemoRestored (entryId, result))
        model, cmd, NoOp

    | MemoRestored (entryId, Ok outcome) ->
        // Der Rücknahme-Toast hat kein "Rückgängig" (eine Aktion, ein Toast, eine Rücknahme); im offenen Detail entfällt
        // er (ledger-enjex).
        // Ein wieder geöffnetes Memo bleibt mit seinem Entwurf stehen (Review zu ledger-t5qsd).
        let model' = { applyMemoResult entryId outcome model with MemoEdit = model.MemoEdit }
        let changed = outcome.MemoChange = MemoChanged
        restoredAtField
            (detailNoteRoute model entryId)
            changed
            memoRestoredToastText
            (clearDetailNote entryId model', (if changed then afterBookingChange OnlyThisEntry entryId model' else Cmd.none))

    | MemoRestored (entryId, Error failure) ->
        let line = undoFailureLine "das Memo zurückgesetzt ist" failure
        fieldCommandFailed
            entryId
            (commandFailedNote entryId AtMemo line.Title line)
            (fun m -> { m with MemoRows = m.MemoRows |> Map.add entryId (MemoCommandFailed line) })
            (fun m -> { m with MemoRows = m.MemoRows |> Map.remove entryId })
            (failureToast line)
            model

    // ============================================
    // Betrag bearbeiten im Detail (ledger-m7mye, ADR 0092)
    // ============================================

    | OpenAmountEdit entryId ->
        match findEntry model entryId with
        | Some entry when model.DetailFor |> Option.exists (fun d -> d.Id = entryId) && amountEditOpenable model entry ->
            { model with
                AmountEdit = Some (amountEditFor entry)
                AmountRows = model.AmountRows |> Map.remove entryId
                CategoryPickerFor = None
                CategorySuggestions = [] },
            Cmd.none,
            NoOp
        | _ -> model, Cmd.none, NoOp

    // Jede Eingabe nimmt einen abgelehnten Speicherversuch zurück: die rote Zeile über dem Fuß verschwindet bis zum
    // nächsten Speichern (ledger-enjex, wie `MemoEditChanged`).
    | AmountDirectionChanged isOutflow ->
        { clearAmountSaveFailure model with
            AmountEdit = model.AmountEdit |> Option.map (fun e -> { e with AmountIsOutflow = isOutflow }) },
        Cmd.none,
        NoOp

    | AmountDraftChanged text ->
        { clearAmountSaveFailure model with
            AmountEdit = model.AmountEdit |> Option.map (fun e -> { e with AmountDraft = text; AmountFieldError = None }) },
        Cmd.none,
        NoOp

    | CancelAmountEdit ->
        match model.AmountEdit with
        | Some edit when (model.AmountRows |> Map.tryFind edit.AmountEntryId) <> Some AmountSending ->
            { model with AmountEdit = None; AmountRows = model.AmountRows |> Map.remove edit.AmountEntryId }, Cmd.none, NoOp
        | _ -> model, Cmd.none, NoOp

    | StartSaveAmount entryId ->
        whenRowIdle AmountLock entryId model (fun () ->
            match model.AmountEdit, findEntry model entryId with
            | Some edit, Some entry when edit.AmountEntryId = entryId
                                         && (amountLockFor (accountOnBudget model.Accounts) entry).IsNone ->
                match amountSaveStep edit entry with
                | AmountSaveRejected ->
                    // Die Meldung steht am Feld, kein Toast (Styleguide §5, ledger-q42pg).
                    { model with AmountEdit = Some { edit with AmountFieldError = Some amountMissingText } },
                    Cmd.ofMsg RevealAmountFieldError,
                    NoOp
                | AmountSaveUnchanged ->
                    { model with AmountEdit = None; AmountRows = model.AmountRows |> Map.remove entryId }, Cmd.none, NoOp
                | AmountSaveOpensSplitEditor newAmount ->
                    // Erst das Speichern einer gültigen Aufteilung schickt etwas (ADR 0092 Punkt 3).
                    let loadTargets = loadTransferTargets model
                    { model with
                        AmountEdit = None
                        AmountRows = model.AmountRows |> Map.remove entryId
                        SplitEditor = Some (SplitEditor.startStateWithAmount entry newAmount)
                        CategoryPickerFor = None
                        CategorySuggestions = []
                        CategoryCard = None },
                    Cmd.batch [ Cmd.ofMsg EnsureCategoriesFresh; loadTargets; Cmd.ofMsg LoadQuickAddAccount ],
                    NoOp
                | AmountSaveSends request ->
                    // Die neue Aktion nimmt eine stehende Bestätigung im Detail weg (ledger-enjex).
                    let model = clearDetailNote entryId model
                    { model with AmountRows = model.AmountRows |> Map.add entryId AmountSending },
                    Cmd.ofMsg (RunSetAmount (entryId, request)),
                    NoOp
            | _ -> model, Cmd.none, NoOp)

    | RevealAmountFieldError ->
        model,
        Cmd.ofEffect (fun _ -> Client.DesignSystem.Viewport.focusAndReveal amountFieldSelector amountFieldErrorId),
        NoOp

    | RunSetAmount (entryId, request) ->
        let cmd = Retry.sending (Api.ledger.setEntryAmount entryId) request (fun result -> AmountSet (entryId, result))
        model, cmd, NoOp

    | AmountSet (entryId, Ok outcome) ->
        let model' = applyAmountResult entryId outcome model
        match outcome.AmountChange with
        | AmountUnchanged -> model', Cmd.none, NoOp
        | AmountChanged ->
            let cmd = afterBookingChange MoneyMoved entryId model'
            let undo = UndoAmount (entryId, outcome.PreviousAmount.Amount)
            // Die Karte des Durchgehens ohne „Details“ meldet wie bisher (ledger-pz5wv).
            let onCard =
                let text = amountToastText outcome.CurrentAmount
                let action = { Label = undoToastLabel; Kind = undo }
                ShowToastWithAction (text, ToastSuccess, action)
            let amountText =
                Client.DesignSystem.Money.formatAmountText false true outcome.CurrentAmount.Amount outcome.CurrentAmount.Currency
            reportDetailNote (detailNoteRoute model entryId) (amountChangedNote entryId amountText (Some undo)) onCard (model', cmd)

    // Das Sheet bleibt mit dem Entwurf offen, der Grund steht im Sheet über dem Fuß (R3 Platz 2), kein Toast
    // (ledger-enjex). Ist das Sheet zur Antwort schon zu, steht er am Betrag, bei geschlossenem Detail in der Leiste.
    | AmountSet (entryId, Error failure) ->
        let line = FailureLine.ofFailure "Betrag nicht geändert" "der Betrag geändert ist" failure
        let failRow (m: Model) = { m with AmountRows = m.AmountRows |> Map.add entryId (AmountCommandFailed line) }
        if model.AmountEdit |> Option.exists (fun e -> e.AmountEntryId = entryId) then
            failRow model, Cmd.none, NoOp
        else
            fieldCommandFailed
                entryId
                (commandFailedNote entryId AtAmount "Nicht geändert" line)
                failRow
                (fun m -> { m with AmountRows = m.AmountRows |> Map.remove entryId })
                (failureToast line)
                model

    | StartUndoAmount (entryId, previous) ->
        whenRowIdle AmountLock entryId model (fun () ->
            { model with AmountRows = model.AmountRows |> Map.add entryId AmountSending },
            Cmd.ofMsg (RunUndoAmount (entryId, previous)),
            NoOp)

    | RunUndoAmount (entryId, previous) ->
        let cmd = Retry.sending (Api.ledger.setEntryAmount entryId) (amountRequestOf previous) (fun result -> AmountRestored (entryId, result))
        model, cmd, NoOp

    | AmountRestored (entryId, Ok outcome) ->
        // Der Rücknahme-Toast hat kein "Rückgängig" (eine Aktion, ein Toast, eine Rücknahme); im offenen Detail entfällt
        // er (ledger-enjex).
        // Ein wieder geöffneter Betrag bleibt mit seinem Entwurf stehen (Review zu ledger-t5qsd).
        let model' = { applyAmountResult entryId outcome model with AmountEdit = model.AmountEdit }
        let changed = outcome.AmountChange = AmountChanged
        restoredAtField
            (detailNoteRoute model entryId)
            changed
            amountRestoredToastText
            (clearDetailNote entryId model', (if changed then afterBookingChange MoneyMoved entryId model' else Cmd.none))

    | AmountRestored (entryId, Error failure) ->
        let line = undoFailureLine "der Betrag zurückgesetzt ist" failure
        fieldCommandFailed
            entryId
            (commandFailedNote entryId AtAmount line.Title line)
            (fun m -> { m with AmountRows = m.AmountRows |> Map.add entryId (AmountCommandFailed line) })
            (fun m -> { m with AmountRows = m.AmountRows |> Map.remove entryId })
            (failureToast line)
            model

    // ============================================
    // Payee ändern im Detail (ledger-fxt09)
    // ============================================

    | OpenPayeeEdit entryId ->
        match findEntry model entryId with
        | Some entry when model.DetailFor |> Option.exists (fun d -> d.Id = entryId) && payeeEditOpenable model entry ->
            // Der Stand gilt nur für den Umfang, für den er geladen ist (ledger-k4d2r): in einer anderen Sicht lädt er
            // neu, und eine Antwort zum alten Umfang fällt weg.
            let scope = payeeChoicesScope model
            let sameScope = scope = model.PayeeChoicesScope
            let choices, load =
                match model.PayeeChoices with
                | Success _ | Loading when sameScope -> model.PayeeChoices, Cmd.none
                | _ -> Loading, Cmd.ofMsg RunLoadPayeeChoices
            { model with
                PayeeEdit = Some { PayeeEntryId = entryId; PayeeFieldError = None }
                PayeeRows = model.PayeeRows |> Map.remove entryId
                PayeeChoices = choices
                PayeeChoicesScope = scope
                PayeeChoicesGeneration = (if sameScope then model.PayeeChoicesGeneration else model.PayeeChoicesGeneration + 1)
                CategoryPickerFor = None
                CategorySuggestions = [] },
            load,
            NoOp
        | _ -> model, Cmd.none, NoOp

    | RunLoadPayeeChoices ->
        let query, answer = payeeChoicesRequest model
        let cmd =
            Cmd.OfAsync.either
                (Retry.reading Api.ledger.getLedgerPayeeSuggestions)
                query
                (Ok >> answer)
                (fun ex -> answer (Error (Retry.failureText ex)))
        model, cmd, NoOp

    | PayeeChoicesLoaded (generation, _) when generation <> model.PayeeChoicesGeneration -> model, Cmd.none, NoOp

    | PayeeChoicesLoaded (_, Ok choices) -> { model with PayeeChoices = Success choices }, Cmd.none, NoOp

    | PayeeChoicesLoaded (_, Error message) ->
        { model with PayeeChoices = RemoteData.lateFailure message model.PayeeChoices }, Cmd.none, NoOp

    | CancelPayeeEdit ->
        match model.PayeeEdit with
        | Some edit when (model.PayeeRows |> Map.tryFind edit.PayeeEntryId) <> Some PayeeSending ->
            { model with PayeeEdit = None; PayeeRows = model.PayeeRows |> Map.remove edit.PayeeEntryId },
            Cmd.ofMsg RestorePayeeRowFocus,
            NoOp
        | _ -> model, Cmd.none, NoOp

    | BlurFocusedField ->
        model,
        Cmd.ofEffect (fun _ ->
            match Browser.Dom.document.activeElement with
            | null -> ()
            | element -> (element :?> Browser.Types.HTMLElement).blur ()),
        NoOp

    | RestorePayeeRowFocus ->
        model,
        Cmd.ofEffect (fun _ ->
            match Browser.Dom.document.querySelector payeeRowSelector with
            | null -> ()
            | element -> (element :?> Browser.Types.HTMLElement).focus ()),
        NoOp

    | PayeeSearchEdited ->
        match model.PayeeEdit with
        // Ein unklarer Ausgang bleibt bis zum Speichern oder Abbrechen (ledger-y73w7).
        | Some ({ PayeeFieldError = Some (FieldProblem.Refused _) } as edit) ->
            { model with PayeeEdit = Some { edit with PayeeFieldError = None } }, Cmd.none, NoOp
        | _ -> model, Cmd.none, NoOp

    | StartSavePayee (entryId, target) ->
        match model.PayeeEdit, findEntry model entryId with
        | Some edit, Some entry when edit.PayeeEntryId = entryId
                                     && (model.PayeeRows |> Map.tryFind entryId) <> Some PayeeSending
                                     && (payeeLockFor entry).IsNone ->
            match payeeSaveStep target entry with
            | PayeeSaveRejected reason ->
                // Die Meldung steht unter dem Suchfeld, kein Toast (Styleguide §5).
                { model with PayeeEdit = Some { edit with PayeeFieldError = Some (FieldProblem.Refused reason) } }, Cmd.none, NoOp
            | PayeeSaveUnchanged -> { model with PayeeEdit = None }, Cmd.ofMsg RestorePayeeRowFocus, NoOp
            | PayeeSaveSends payee ->
                // Der Payee auf der Karte (nicht in „Details“) meldet sich in der Zeile unter „Passt, weiter“
                // (ledger-pz5wv); er ist eine neue Aktion, die vorige Zeile geht. Im Detail nimmt die neue Aktion eine
                // stehende Bestätigung weg (ledger-enjex).
                let onCard =
                    isReviewCard model entryId
                    && model.Review |> Option.exists (fun r -> reviewEditorPlace r = ReviewEditorPlace.OverCard)
                let marked =
                    if onCard then model |> awaitReview (AwaitPayee (entryId, payee)) |> setReviewLast None
                    else clearDetailNote entryId model
                { marked with
                    PayeeRows = model.PayeeRows |> Map.add entryId PayeeSending
                    PayeeEdit = Some { edit with PayeeFieldError = None } },
                Cmd.ofMsg (RunSetPayee (entryId, payee)),
                NoOp
        | _ -> model, Cmd.none, NoOp

    | RunSetPayee (entryId, payee) ->
        let cmd = Retry.sending (Api.ledger.setEntryPayee entryId) payee (fun result -> PayeeSet (entryId, result))
        model, cmd, NoOp

    | PayeeSet (entryId, Ok outcome) ->
        let awaited = takeAwait (function AwaitPayee (id, _) -> id = entryId | _ -> false) model
        let model' = applyPayeeResult entryId outcome (awaited |> Option.map snd |> Option.defaultValue model)
        let cmd =
            Cmd.batch [
                Cmd.ofMsg RestorePayeeRowFocus
                if outcome.PayeeChange = PayeeChanged then afterEntryChange entryId model'
            ]
        match outcome.PayeeChange with
        | PayeeUnchanged -> model', cmd, NoOp
        // Von der Karte aus steht die Bestätigung in der Zeile unter „Passt, weiter“ (ledger-pz5wv).
        | PayeeChanged when awaited.IsSome ->
            let line =
                { reviewLastFor model' entryId LastPayeeChanged LastDone (Some (LastUndo (UndoPayeeChanged (entryId, outcome.PreviousPayee))))
                    with Payee = outcome.CurrentPayee }
            setReviewLast (Some line) model', cmd, NoOp
        | PayeeChanged ->
            // Die Karte des Durchgehens ohne „Details“ meldet wie bisher (ledger-pz5wv).
            let onCard =
                let text =
                    match outcome.CurrentPayee with
                    | Some current -> payeeToastText current
                    | None -> payeeRemovedToastText
                // Auch ohne alten Payee gibt es „Rückgängig“: es nimmt den Payee wieder weg (ledger-pkrwd, §7.13).
                let action = { Label = undoToastLabel; Kind = UndoPayee (entryId, outcome.PreviousPayee) }
                ShowToastWithAction (text, ToastSuccess, action)
            reportDetailNote
                (detailNoteRoute model entryId)
                (payeeChangedNote entryId outcome.PreviousPayee outcome.CurrentPayee)
                onCard
                (model', cmd)

    // Die Auswahl bleibt offen, der Grund steht als Feldfehler unter dem Suchfeld. Ist sie inzwischen zu, steht er
    // unter „Payee“ im Detail, bei geschlossenem Detail in der Leiste (ledger-enjex).
    | PayeeSet (entryId, Error failure) ->
        let line = FailureLine.ofFailure "Payee nicht geändert" "der Payee geändert ist" failure
        let awaited = takeAwait (function AwaitPayee (id, _) -> id = entryId | _ -> false) model
        let clearRow (m: Model) = { m with PayeeRows = m.PayeeRows |> Map.remove entryId }
        let cleared = clearRow (awaited |> Option.map snd |> Option.defaultValue model)
        match model.PayeeEdit, awaited with
        | Some edit, _ when edit.PayeeEntryId = entryId ->
            { cleared with PayeeEdit = Some { edit with PayeeFieldError = Some (failureAtField (fun l -> l.Reason) line) } },
            Cmd.none,
            NoOp
        // Die Auswahl über der Karte ist zu: in der Zeile mit „Erneut“ statt Toast (ledger-pz5wv).
        | _, Some (AwaitPayee (_, payee), _) ->
            let last = reviewLastFor cleared entryId LastPayeeChanged (failedLastOutcome line) (Some (LastRetry (RetryPayee (entryId, payee))))
            setReviewLast (Some last) cleared, Cmd.none, NoOp
        | _ ->
            fieldCommandFailed
                entryId
                (commandFailedNote entryId AtPayee "Nicht geändert" line)
                clearRow
                clearRow
                (failureToast line)
                model

    | StartUndoPayee (entryId, previous) ->
        // Ein zweiter Tipp auf "Rückgängig" schickt nichts, solange ein Aufruf zum Payee läuft.
        if (model.PayeeRows |> Map.tryFind entryId) = Some PayeeSending then
            model, Cmd.none, NoOp
        else
            { model with PayeeRows = model.PayeeRows |> Map.add entryId PayeeSending },
            Cmd.ofMsg (RunUndoPayee (entryId, previous)),
            NoOp

    | RunUndoPayee (entryId, previous) ->
        let cmd = Retry.sending (Api.ledger.setEntryPayee entryId) previous (fun result -> PayeeRestored (entryId, result))
        model, cmd, NoOp

    | PayeeRestored (entryId, Ok outcome) ->
        let awaited = takeAwait (function AwaitUndo (UndoPayeeChanged (id, _)) -> id = entryId | _ -> false) model
        match awaited with
        // „Rückgängig“ aus der Zeile im Durchgehen (ledger-pz5wv): kein Toast.
        | Some (_, settled) ->
            let model' = applyPayeeResult entryId outcome settled
            model', (if outcome.PayeeChange = PayeeChanged then afterEntryChange entryId model' else Cmd.none), NoOp
        | None ->
            // Der Rücknahme-Toast hat kein "Rückgängig" (eine Aktion, ein Toast, eine Rücknahme); im offenen Detail
            // entfällt er (ledger-enjex).
            let model' = applyPayeeResult entryId outcome model
            let changed = outcome.PayeeChange = PayeeChanged
            restoredAtField
                (detailNoteRoute model entryId)
                changed
                payeeRestoredToastText
                (clearDetailNote entryId model', (if changed then afterEntryChange entryId model' else Cmd.none))

    | PayeeRestored (entryId, Error failure) ->
        let line = undoFailureLine "der Payee zurückgesetzt ist" failure
        let clearRow (m: Model) = { m with PayeeRows = m.PayeeRows |> Map.remove entryId }
        match takeAwait (function AwaitUndo (UndoPayeeChanged (id, _)) -> id = entryId | _ -> false) (clearRow model) with
        | Some (AwaitUndo undo, settled) ->
            setReviewLast (Some (reviewLastFor settled entryId LastUndone (failedLastOutcome line) (Some (LastRetry (RetryUndo undo))))) settled,
            Cmd.none,
            NoOp
        | _ ->
            fieldCommandFailed
                entryId
                (commandFailedNote entryId AtPayee line.Title line)
                clearRow
                clearRow
                (failureToast line)
                model

    // ============================================
    // Split-Editor im Detail (ledger-pafkp, ADR 0058)
    // ============================================

    | OpenSplitEditor entryId ->
        // Nur für die Buchung im offenen Detail, nur, wenn die Sperren es erlauben, und nicht über einer offenen
        // Eingabe (der Editor verdeckte sie, ledger-t5qsd); sonst bleibt der Editor zu.
        match findEntry model entryId with
        | Some entry when model.DetailFor |> Option.exists (fun d -> d.Id = entryId)
                          && not (entryInputOpen model)
                          && entry.Removal.IsNone
                          && entry.SplitLockReason.IsNone
                          && not (entryOutsideBudget (accountOnBudget model.Accounts) entry)
                          && not (rowBusy CategoryLock model entryId) ->
            let loadTargets = loadTransferTargets model
            { model with
                SplitEditor = Some (SplitEditor.startState entry)
                CategoryPickerFor = None
                CategorySuggestions = []
                CategoryCard = None },
            Cmd.batch [ Cmd.ofMsg EnsureCategoriesFresh; loadTargets; Cmd.ofMsg LoadQuickAddAccount ],
            NoOp
        | _ -> model, Cmd.none, NoOp

    | CloseSplitEditor ->
        match model.SplitEditor with
        | Some editor when not (rowBusy CategoryLock model editor.EntryId) ->
            // Über „Aufteilen“ auf der Karte geöffnet (ledger-k7e3s): „Abbrechen“, × und Esc schließen das Detail mit.
            if splitClosesDetail model editor.EntryId then
                let closed, refresh = closeReviewDetail model
                closed, refresh, NoOp
            else
                { model with SplitEditor = None }, Cmd.none, NoOp
        | _ -> model, Cmd.none, NoOp

    | OpenCapture -> openCapture (captureFilterAccount model) model
    | OpenCaptureUnfiltered -> openCapture None model

    | CloseCapture ->
        match model.Capture with
        // Während "Buchung anlegen" läuft, bleibt das Formular offen: sonst ginge ein Fehler verloren.
        | Some capture when capture.Saving -> model, Cmd.none, NoOp
        | _ -> { model with Capture = None }, Cmd.none, NoOp

    | KeepCaptureInput ->
        // Der Sprung über die Route ist damit erledigt; der Rahmen führt danach in die Liste (`entryRouteExit`).
        let pending =
            match model.CaptureQuestion with
            | Some (DetailFromRoute _) -> None
            | _ -> model.PendingRouteEntry
        { model with CaptureQuestion = None; PendingRouteEntry = pending }, Cmd.ofMsg FocusCaptureAmount, NoOp

    | DiscardCaptureInput ->
        let closed = { model with Capture = None; CaptureQuestion = None }
        match model.CaptureQuestion with
        // Der Stand aus der Liste, falls sie bei offener Frage nachgeladen hat.
        | Some (DetailFromList entry) ->
            updateCore (OpenDetail (findEntry model entry.Id |> Option.defaultValue entry)) closed
        | Some (DetailFromRoute entry) -> updateCore (RouteEntryLoaded (entry.Id, Ok (Some entry))) closed
        | None -> model, Cmd.none, NoOp

    | FocusCaptureAmount ->
        model, Cmd.ofEffect (fun _ -> Client.DesignSystem.Viewport.focusField Capture.amountFieldSelector), NoOp

    | CaptureIdDrawn entryId ->
        match model.Capture with
        | Some capture when capture.EntryId.IsNone ->
            { model with Capture = Some { capture with EntryId = Some entryId } }, Cmd.none, NoOp
        | _ -> model, Cmd.none, NoOp

    | RunLoadCaptureDefaults ->
        model,
        Cmd.OfAsync.either
            (Retry.reading Api.ledger.getLedgerBookingDefaults)
            ()
            (fun defaults -> CaptureDefaultsLoaded (Ok defaults))
            (fun ex -> CaptureDefaultsLoaded (Error (Retry.failureText ex))),
        NoOp

    | RetryCaptureDefaults ->
        // Nur nach einem Fehler, und sichtbar als Laden: ein zweiter Tipp schickt keine zweite Anfrage.
        match model.Capture with
        | Some capture when RemoteData.isFailure capture.Defaults ->
            { model with Capture = Some { capture with Defaults = Loading } }, Cmd.ofMsg RunLoadCaptureDefaults, NoOp
        | _ -> model, Cmd.none, NoOp

    | CaptureDefaultsLoaded result ->
        match model.Capture, result with
        // Steht die Vorbelegung schon, ist die Antwort zu spät (Öffnen, Schließen, Öffnen): sonst
        // baute sie das Formular neu und leerte die Eingaben.
        | Some capture, _ when RemoteData.isSuccess capture.Defaults -> model, Cmd.none, NoOp
        | Some capture, Ok defaults ->
            let form = Capture.formFromDefaults (accountOnBudget model.Accounts) defaults capture.FilterAccount (captureAccountIds model defaults)
            { model with Capture = Some { capture with Defaults = Success defaults; Form = form } }, Cmd.none, NoOp
        | Some capture, Error message ->
            { model with Capture = Some { capture with Defaults = Failure message } }, Cmd.none, NoOp
        | None, _ -> model, Cmd.none, NoOp

    | SetCaptureDirection isOutflow -> updateCaptureForm (fun f -> { f with IsOutflow = isOutflow }) model, Cmd.none, NoOp
    | SetCaptureAmount text ->
        match model.Capture with
        | Some capture ->
            { model with Capture = Some { capture with Form = { capture.Form with AmountText = text }; AmountError = None } },
            Cmd.none,
            NoOp
        | None -> model, Cmd.none, NoOp
    | SetCapturePayee text -> updateCaptureForm (fun f -> { f with Payee = text }) model, Cmd.none, NoOp
    | SetCaptureDate entry -> updateCaptureForm (fun f -> { f with Date = entry }) model, Cmd.none, NoOp
    | SetCaptureMemo text -> updateCaptureForm (fun f -> { f with Memo = text }) model, Cmd.none, NoOp

    | CommitCapturePayee ->
        match model.Capture with
        // Auf einem Konto außerhalb des Budgets gibt es keine Kategorie zum Payee (ledger-hhgab).
        | Some capture when
            not capture.Form.TargetChosen
            && not (String.IsNullOrWhiteSpace capture.Form.Payee)
            && not (Capture.accountOutsideBudget (accountOnBudget model.Accounts) capture.Form) ->
            let payee = capture.Form.Payee.Trim()
            { model with Capture = Some { capture with PayeeLookup = Some payee } },
            Cmd.ofMsg (RunLoadCapturePayeeCategory payee),
            NoOp
        | _ -> model, Cmd.none, NoOp

    | RunLoadCapturePayeeCategory payee ->
        model,
        Cmd.OfAsync.either
            (Retry.reading Api.ledger.getBookingCategoryForPayee)
            payee
            (fun category -> CapturePayeeCategoryLoaded (payee, Ok category))
            (fun ex -> CapturePayeeCategoryLoaded (payee, Error (Retry.failureText ex))),
        NoOp

    | CapturePayeeCategoryLoaded (payee, result) ->
        // Ein Fehler beim Nachschlagen gilt als „keine Kategorie gefunden“: das Anlegen geht ohne Kategorie weiter.
        let category = match result with Ok found -> found | Error _ -> None
        match model.Capture with
        | Some capture ->
            let lookup = if capture.PayeeLookup = Some payee then None else capture.PayeeLookup
            let capture' =
                { capture with Form = Capture.applyPayeeCategory (accountOnBudget model.Accounts) payee category capture.Form; PayeeLookup = lookup }
            // Wartete "Buchung anlegen" auf diese Antwort, startet der Aufruf jetzt, mit der Kategorie.
            if capture'.SubmitWhenLookedUp && not (Capture.awaitsPayeeCategory capture') then
                submitCapture { capture' with Saving = false; SubmitWhenLookedUp = false } model
            else
                { model with Capture = Some capture' }, Cmd.none, NoOp
        | None -> model, Cmd.none, NoOp

    | ApplyCaptureTemplate template ->
        // Der Chip füllt Betrag und Konto: ihre Fehler gelten nicht mehr.
        match model.Capture with
        | Some capture ->
            { model with
                Capture =
                    Some { capture with Form = Capture.applyTemplate (accountOnBudget model.Accounts) template capture.Form; AmountError = None; AccountError = None } },
            Cmd.none,
            NoOp
        | None -> model, Cmd.none, NoOp

    | OpenCapturePicker picker ->
        match model.Capture with
        | Some capture -> { model with Capture = Some { capture with Picker = Some picker } }, Cmd.none, NoOp
        | None -> model, Cmd.none, NoOp

    | CloseCapturePicker ->
        match model.Capture with
        | Some capture -> { model with Capture = Some { capture with Picker = None } }, Cmd.none, NoOp
        | None -> model, Cmd.none, NoOp

    | ChooseCaptureAccount accountId ->
        match model.Capture with
        | Some capture ->
            let form = Capture.withAccount (accountOnBudget model.Accounts) accountId capture.Form
            let model' = { model with Capture = Some { capture with Picker = None; Form = form; AccountError = None } }
            // Außerhalb des Budgets startet keine Abfrage zum Payee, und ein Wechsel dorthin räumt das Ziel ab: ohne Ziel
            // wird sie hier nachgeholt, unter den Bedingungen von `CommitCapturePayee` (Bug nach ledger-hhgab).
            if form.Target.IsNone then updateCore CommitCapturePayee model' else model', Cmd.none, NoOp
        | None -> model, Cmd.none, NoOp

    | ChooseCaptureTarget target ->
        match model.Capture with
        | Some capture ->
            { model with
                Capture =
                    Some { capture with Picker = None; Form = { capture.Form with Target = target; TargetChosen = true } } },
            Cmd.none,
            NoOp
        | None -> model, Cmd.none, NoOp

    | SubmitCapture ->
        match model.Capture with
        | Some capture when not capture.Saving ->
            match Capture.captureRequest capture with
            // Lädt die Kategorie zum Payee noch (Tipp direkt nach dem Payee-Feld), wartet der Aufruf
            // auf die Antwort; der Knopf ist so lange belegt.
            | Ok _ when Capture.awaitsPayeeCategory capture ->
                { model with Capture = Some { withoutCaptureErrors capture with Saving = true; SubmitWhenLookedUp = true } },
                Cmd.none,
                NoOp
            | _ -> submitCapture capture model
        | _ -> model, Cmd.none, NoOp

    | RevealCaptureAmountError ->
        model,
        Cmd.ofEffect (fun _ ->
            Client.DesignSystem.Viewport.focusAndReveal Capture.amountFieldSelector Capture.amountErrorId),
        NoOp

    | RevealCaptureDateError ->
        model,
        Cmd.ofEffect (fun _ ->
            Client.DesignSystem.Viewport.focusAndReveal
                $"#{Capture.dateFieldId}"
                (Client.DesignSystem.DateField.hintId Capture.dateFieldId)),
        NoOp

    | RunSubmitCapture request ->
        model, Retry.sending Api.ledger.addLedgerBooking request CaptureSubmitted, NoOp

    | CaptureSubmitted (Ok created) ->
        // Am PC zeigt das Panel danach die neue Buchung (Styleguide §7.6).
        let showsEntry = model.Capture |> Option.forall (fun c -> c.Place = Capture.InLedger)
        let amount = model.Capture |> Option.bind (fun c -> Capture.signedAmount c.Form)
        let openDetail =
            if showsEntry && model.DetailForm = DetailPanel then Cmd.ofMsg (OpenRouteEntry created.EntryId) else Cmd.none
        let payee = model.Capture |> Option.map (fun c -> c.Form.Payee)
        let bookedAccount = model.Capture |> Option.bind (fun c -> c.Form.AccountId)
        // Gezeigt ist ein Konto nur im Kassenbuch mit Filter auf genau dieses Konto; auf der Übersicht oder bei
        // „Alle im Budget“ steht das Konto mit in der Meldung.
        let inShownAccount =
            match model.SelectedFilter, bookedAccount with
            | Some (OneAccount shown), Some booked -> showsEntry && shown = booked
            | _ -> false
        let model' = { model with Capture = None }
        model',
        Cmd.batch [ afterBookingChange EntriesMoved created.EntryId model'; openDetail ],
        PostFeedback (createdFeedback created payee amount inShownAccount)

    | CaptureSubmitted (Error failure) ->
        // Ging nur die Antwort verloren, steht die Buchung trotzdem im Kassenbuch: Liste und Kontostände zeigen sie dann
        // (ledger-h5d5q). Nach einem Abbruch lädt der Nachlauf in `update` sie nach, hier nur nach einer Ablehnung (etwa des
        // zweiten Versuchs, weil der erste ankam) und ohne Formular, das die Id trägt.
        let line = captureFailureLine failure
        let reload = Cmd.batch [ Cmd.ofMsg RefreshEntries; Cmd.ofMsg LoadBalances ]
        match model.Capture with
        | Some capture ->
            { model with Capture = Some { capture with Saving = false; SubmitFailure = Some line } },
            (if FailureLine.isUnclear line && capture.EntryId.IsSome then Cmd.none else reload),
            // Der Fehler steht im Formular; ist es nicht zu sehen, meldet ihn auch die Leiste (ledger-p2pgd).
            (if captureVisible model then NoOp else PostFeedback (FailureLine.note line))
        | None -> model, reload, PostFeedback (FailureLine.note line)

    | StartDiscardCaptured entryId ->
        // Ein zweiter Tipp auf "Rückgängig" schickt nichts, solange die Rücknahme läuft.
        if model.DiscardingCaptured.Contains entryId then
            model, Cmd.none, NoOp
        else
            { model with DiscardingCaptured = model.DiscardingCaptured.Add entryId },
            Cmd.ofMsg (RunDiscardCaptured entryId),
            NoOp

    | RunDiscardCaptured entryId ->
        model, Retry.sending Api.ledger.discardCapturedBooking entryId (fun result -> CapturedDiscarded (entryId, result)), NoOp

    | CapturedDiscarded (entryId, Ok ()) ->
        let model = withoutFilteredOut entryId { model with DiscardingCaptured = model.DiscardingCaptured.Remove entryId }
        let model' =
            if model.DetailFor |> Option.exists (fun d -> d.Id = entryId) then closeDetail model
            else
                model
        // Keine Meldung: die Zeile ist weg, die Leiste ist seit dem Tipp auf „Rückgängig“ leer (ledger-gwr9j).
        model', afterBookingChange EntriesMoved entryId model', NoOp

    | CapturedDiscarded (entryId, Error failure) ->
        { model with DiscardingCaptured = model.DiscardingCaptured.Remove entryId },
        Cmd.none, PostFeedback (FailureLine.note (undoFailureLine "die Buchung zurückgenommen ist" failure))

    | StartDeleteEntry entryId ->
        // Ein zweiter Tipp auf "Buchung löschen" schickt nichts, solange das Löschen läuft.
        if model.DeletingEntries.Contains entryId then
            model, Cmd.none, NoOp
        else
            { model with DeletingEntries = model.DeletingEntries.Add entryId; DeleteFailure = None },
            Cmd.ofMsg (RunDeleteEntry entryId),
            NoOp

    | RunDeleteEntry entryId ->
        model, Retry.sending Api.ledger.deleteEntry entryId (fun result -> EntryDeleteFinished (entryId, result)), NoOp

    | EntryDeleteFinished (entryId, Ok ()) ->
        // Nach Erfolg schließt das Detail (ADR 0092 Punkt 2). Steht die Buchung in der Liste, hinterlässt sie dort die
        // Zeile „… gelöscht · Rückgängig“, ohne Meldung, auf jeder Breite (R3, ledger-k68sd). Sonst meldet die Leiste,
        // am PC der Toast, mit „Rückgängig“.
        // Das Löschen ist die neue Aktion im Detail: es ersetzt die Bestätigung am Feld dieser Buchung, sonst ginge deren
        // „Rückgängig“ beim Schließen für die gelöschte Buchung in die Leiste (ledger-p5y9s, `handOverDetailNote`).
        let model = clearDetailNote entryId { model with DeletingEntries = model.DeletingEntries.Remove entryId }
        let payee =
            model.DetailFor
            |> Option.filter (fun d -> d.Id = entryId)
            |> Option.bind (fun d -> d.Payee)
        let row = deletedRowFor model entryId
        let model' =
            if model.DetailFor |> Option.exists (fun d -> d.Id = entryId) then closeDetail model
            else
                model
        { withoutFilteredOut entryId model' with DeletedRow = row },
        afterBookingChange EntriesMoved entryId model',
        (match row with
         | Some _ -> NoOp
         | None -> PostFeedback (entryDeletedFeedback payee entryId))

    | EntryDeleteFinished (entryId, Error failure) ->
        // Das Detail bleibt offen, der Grund steht unter „Buchung löschen“ (Fehler am Ort, ledger-k68sd).
        let line = FailureLine.ofFailure "Nicht gelöscht" "die Buchung gelöscht ist" failure
        { model with
            DeletingEntries = model.DeletingEntries.Remove entryId
            DeleteFailure = Some (entryId, line) },
        Cmd.none, NoOp

    | StartRestoreDeletedEntry entryId ->
        if model.RestoringEntries.Contains entryId then
            model, Cmd.none, NoOp
        else
            { model with
                RestoringEntries = model.RestoringEntries.Add entryId
                DeletedRow =
                    model.DeletedRow
                    |> Option.map (fun row -> if row.Entry.Id = entryId then { row with Phase = DeletedRowRestoring } else row) },
            Cmd.ofMsg (RunRestoreDeletedEntry entryId),
            NoOp

    | RunRestoreDeletedEntry entryId ->
        model, Retry.sending Api.ledger.restoreDeletedEntry entryId (fun result -> EntryRestoreFinished (entryId, result)), NoOp

    | EntryRestoreFinished (entryId, Ok ()) ->
        // Die Buchung steht sofort wieder an ihrem Platz, ohne Meldung; das Nachladen bringt danach den Stand des
        // Servers (ledger-k68sd).
        let model = { model with RestoringEntries = model.RestoringEntries.Remove entryId }
        let model' =
            match model.DeletedRow with
            | Some row when row.Entry.Id = entryId ->
                { model with
                    DeletedRow = None
                    Entries = model.Entries |> RemoteData.map (withDeletedPlaced (Some row)) }
            | _ -> model
        model', afterBookingChange EntriesMoved entryId model', NoOp

    | EntryRestoreFinished (entryId, Error failure) ->
        // In der Zeile am Platz, „Rückgängig“ bleibt; ohne Zeile am Meldungsplatz (ledger-k68sd).
        let line = FailureLine.ofFailure "Nicht wiederhergestellt" "die Buchung wiederhergestellt ist" failure
        let model = { model with RestoringEntries = model.RestoringEntries.Remove entryId }
        match model.DeletedRow with
        | Some row when row.Entry.Id = entryId ->
            { model with DeletedRow = Some { row with Phase = DeletedRowRestoreFailed line } }, Cmd.none, NoOp
        | _ -> model, Cmd.none, PostFeedback (entryRestoreFailedFeedback line entryId)

    | LedgerLeft ->
        // Die Zeile am Platz nimmt `update` vorher über `endsDeletedRow` weg. Die Bestätigung am Feld endet still: sonst
        // schickte der nächste Schritt, der das Detail schließt (Erfassen auf der Übersicht, Durchgehen), sie samt
        // „Rückgängig“ in die Leiste (`handOverDetailNote`).
        // Die Frage zur angefangenen Buchung gehört zur Liste; das Formular bleibt.
        { model with DetailNote = None; CaptureQuestion = None }, Cmd.none, NoOp

    | RunLoadTransferTargets ->
        // Geladene Ziele bleiben bis zur Antwort stehen, auch wenn sie scheitert (ledger-k479r). Die Antwort trägt die Nummer
        // dieses Starts: eine frühere kennt ein neues Konto noch nicht.
        let generation = model.TransferTargetsGeneration + 1
        let targets =
            match model.TransferTargets with
            | Success _ -> model.TransferTargets
            | _ -> Loading
        { model with TransferTargets = targets; TransferTargetsGeneration = generation },
        Cmd.OfAsync.either
            (fun () -> Retry.reading Api.ledger.getTransferTargets ())
            ()
            (fun targets -> TransferTargetsLoaded (generation, Ok targets))
            (fun ex -> TransferTargetsLoaded (generation, Error (Retry.failureText ex))),
        NoOp

    | TransferTargetsLoaded (generation, _) when generation <> model.TransferTargetsGeneration -> model, Cmd.none, NoOp
    | TransferTargetsLoaded (_, Ok targets) ->
        withCaptureDefaultAccount { model with TransferTargets = Success targets }, Cmd.none, NoOp
    | TransferTargetsLoaded (_, Error message) ->
        { model with TransferTargets = RemoteData.lateFailure message model.TransferTargets }, Cmd.none, NoOp

    | AddSplitLine -> editSplit SplitEditor.addLine model, Cmd.none, NoOp
    | RemoveSplitLine index -> editSplit (SplitEditor.removeLine index) model, Cmd.none, NoOp
    | SetSplitLineAmount (index, text) -> editSplit (SplitEditor.setAmountText index text) model, Cmd.none, NoOp
    | SetSplitLineMemo (index, text) -> editSplit (SplitEditor.setMemo index text) model, Cmd.none, NoOp
    | FillSplitLineRest index -> editSplit (SplitEditor.fillRest index) model, Cmd.none, NoOp
    | StartSplitCashback target ->
        // Ohne Ziel geht der Picker auf, der auch die Kategorien zeigt.
        let cmd = if target.IsNone then Cmd.ofMsg EnsureCategoriesFresh else Cmd.none
        editSplit (SplitEditor.startCashback target) model, cmd, NoOp

    // Kommt nie an: der Root (`src/Client/State.fs`) fängt `LedgerMsg LoadQuickAddAccount` ab und füllt
    // `QuickAddAccount` aus seinen Settings.
    | LoadQuickAddAccount -> model, Cmd.none, NoOp

    | OpenSplitTargetPicker index ->
        // Während des Speicherns ist das Ziel-Feld gesperrt (`editSplit`): dann bleibt auch die Kategorienliste ruhig.
        let edited = editSplit (fun e -> { e with Picker = SplitEditor.SplitTargetPickerFor index }) model
        if LanguagePrimitives.PhysicalEquality edited model then model, Cmd.none, NoOp
        else edited, Cmd.ofMsg EnsureCategoriesFresh, NoOp

    | CloseSplitPicker -> editSplit (fun e -> { e with Picker = SplitEditor.NoSplitPicker }) model, Cmd.none, NoOp

    | SelectSplitCategory (index, choice) ->
        // `None` ist "Ohne Kategorie": die Zeile bleibt als unkategorisierte Zeile.
        let target =
            match choice with
            | None -> Some Uncategorized
            | Some id -> categoryOfId model (Some id) |> Option.map (fun c -> ToCategory (c.Id, c.Name))
        match target with
        | Some t -> editSplit (SplitEditor.setTarget index t) model, Cmd.none, NoOp
        | None -> model, Cmd.none, NoOp

    | SelectSplitAccount (index, accountId) ->
        match splitTargetNameOf model accountId with
        | Some name -> editSplit (SplitEditor.setTarget index (ToTransfer (accountId, name))) model, Cmd.none, NoOp
        | None -> model, Cmd.none, NoOp

    | StartSaveSplits ->
        match model.SplitEditor with
        | Some editor ->
            whenRowIdle CategoryLock editor.EntryId model (fun () ->
                match SplitEditor.requestLines editor with
                | Some lines ->
                    let run =
                        match editor.AmountFrom with
                        | Some _ -> RunSaveSplitsWithAmount (editor.EntryId, lines, editor.Total)
                        | None -> RunSaveSplits (editor.EntryId, lines)
                    { clearDetailNote editor.EntryId model with
                        CategoryRows = model.CategoryRows |> Map.add editor.EntryId CategorySending
                        SplitEditor = Some { editor with SaveError = None } },
                    Cmd.ofMsg run,
                    NoOp
                | None -> model, Cmd.none, NoOp)
        | None -> model, Cmd.none, NoOp

    | RunSaveSplits (entryId, lines) ->
        let cmd = Retry.sending (Api.ledger.setEntrySplits entryId) lines (fun result -> SplitsSaved (entryId, lines, result))
        model, cmd, NoOp

    | SplitsSaved (entryId, lines, Ok outcome) ->
        // Der Stand vor dem Speichern steht noch in der Liste: daraus kommt der Rückweg.
        let entryBefore = findEntry model entryId
        // Erst schließen, dann die Folgebefehle am geschlossenen Modell: schließt das Detail, lädt keine Historie.
        let model', cmd, route = closeSplitDetail entryId model (applySplitResult entryId lines None outcome model, Cmd.none)
        let changed = outcome.Change = CategoryChanged
        let cmd = Cmd.batch [ cmd; (if changed then afterBookingChange MoneyMoved entryId model' else Cmd.none) ]
        let unsplit = SplitEditor.isUnsplitResult lines
        match outcome.Change, entryBefore with
        | CategoryChanged, Some entry ->
            let text = SplitEditor.savedToastText lines
            let undo = UndoSplit (entryId, SplitEditor.undoLines (SplitEditor.startState entry).Before entry.Amount)
            reportSplitNote route (splitSavedNote entryId text unsplit entry.Payee undo) (model', cmd)
        | CategoryChanged, None
        | CategoryUnchanged, _ -> model', cmd, NoOp

    | RunSaveSplitsWithAmount (entryId, lines, amount) ->
        let cmd = Retry.sending (Api.ledger.setEntrySplitsWithAmount entryId) { Amount = amountRequestOf amount.Amount; Lines = lines } (fun result -> SplitsWithAmountSaved (entryId, lines, amount, result))
        model, cmd, NoOp

    // Betrag und Aufteilung zusammen (ADR 0092 Punkt 3). Kein "Rückgängig": die alte Aufteilung
    // gehört zum alten Betrag, ein Rückweg wäre ein zweiter Ersatz (Abweichung vom Prototyp).
    | SplitsWithAmountSaved (entryId, lines, amount, Ok outcome) ->
        let changed = outcome.Change = CategoryChanged
        // Erst schließen, dann die Folgebefehle am geschlossenen Modell: die Salden laden immer, die Historie nur bei
        // offenem Detail.
        let model'', cmd, route = closeSplitDetail entryId model (applySplitResult entryId lines (Some amount) outcome model, Cmd.none)
        let follow = if changed then afterBookingChange MoneyMoved entryId model'' else Cmd.none
        let cmd = Cmd.batch [ cmd; follow ]
        let amountText = Client.DesignSystem.Money.formatAmountText false true amount.Amount amount.Currency
        if changed then reportSplitNote route (amountChangedNote entryId amountText None) (model'', cmd)
        else model'', cmd, NoOp

    // Der Editor bleibt offen: der Entwurf geht nicht verloren.
    | SplitsWithAmountSaved (entryId, _, _, Error failure) ->
        splitSaveFailed entryId (FailureLine.ofFailure "Betrag nicht geändert" "Betrag und Aufteilung gespeichert sind" failure) model

    | SplitsSaved (entryId, _, Error failure) ->
        splitSaveFailed entryId (FailureLine.ofFailure "Aufteilung nicht gespeichert" "die Aufteilung gespeichert ist" failure) model

    | StartUndoSplit (entryId, lines) ->
        whenRowIdle CategoryLock entryId model (fun () ->
            { model with CategoryRows = model.CategoryRows |> Map.add entryId CategorySending },
            Cmd.ofMsg (RunUndoSplit (entryId, lines)),
            NoOp)

    | RunUndoSplit (entryId, lines) ->
        let cmd = Retry.sending (Api.ledger.setEntrySplits entryId) lines (fun result -> SplitsRestored (entryId, lines, result))
        model, cmd, NoOp

    | SplitsRestored (entryId, lines, Ok outcome) ->
        // Ohne neuen Knopf: eine Aktion, eine Rücknahme. Im Detail steht die alte Aufteilung, die Bestätigung ist weg.
        let model' = applySplitResult entryId lines None outcome model
        let changed = outcome.Change = CategoryChanged
        let follow = if changed then afterBookingChange MoneyMoved entryId model' else Cmd.none
        restoredAtField
            (detailNoteRoute model entryId)
            changed
            "Aufteilung zurückgenommen"
            (clearDetailNote entryId model', follow)

    | SplitsRestored (entryId, lines, Error failure) ->
        let line = undoFailureLine "die Aufteilung zurückgenommen ist" failure
        categoryCommandFailed
            entryId
            (detailNoteFieldOf model entryId)
            line.Title
            line
            (LastUndone, RetryFieldUndo (UndoSplit (entryId, lines)))
            model

    | RunRefreshEntry entryId
    | RunRereadQuestion entryId ->
        let answer =
            match msg with
            | RunRereadQuestion _ -> questionRereadAnswer model entryId
            | _ -> entryRefreshAnswer model entryId
        model,
        Cmd.OfAsync.either
            (Retry.reading Api.ledger.getLedgerEntry)
            entryId
            (Ok >> answer)
            (fun ex -> answer (Error (Retry.failureText ex))),
        NoOp

    | EntryRefreshed (entryId, seen, basis, Ok fresh) ->
        let reread, cmd = takeReread entryId seen basis fresh model
        reread, Cmd.batch [ recountAfterReread model reread; cmd ], NoOp
    | EntryRefreshed _ -> model, Cmd.none, NoOp

    // Die Summen lesen immer danach, auch wenn das Lesen der Buchung scheiterte: der Befehl kann gespeichert sein.
    | QuestionReread (entryId, seen, basis, result) ->
        let reread, cmd =
            match result with
            | Ok fresh -> takeReread entryId seen basis fresh model
            | Error _ -> model, Cmd.none
        reread, Cmd.batch [ Cmd.ofMsg RunRefreshTotals; cmd ], NoOp

    // Sprung aus dem Kategorie-Detail (budgeting-m1bce).
    | OpenRouteEntry entryId ->
        { model with PendingRouteEntry = Some entryId },
        Cmd.OfAsync.either
            (fun id -> Retry.reading Api.ledger.getLedgerEntry id)
            entryId
            (fun result -> RouteEntryLoaded (entryId, Ok result))
            (fun ex -> RouteEntryLoaded (entryId, Error (Retry.failureText ex))),
        NoOp

    // Die Route bleibt über `PendingRouteEntry` stehen, bis die Frage beantwortet ist.
    | RouteEntryLoaded (entryId, Ok (Some entry)) when model.PendingRouteEntry = Some entryId && asksBeforeDetail model ->
        { model with CaptureQuestion = Some (DetailFromRoute entry) }, Cmd.none, NoOp

    | RouteEntryLoaded (entryId, Ok (Some entry)) when model.PendingRouteEntry = Some entryId ->
        let filter = filterForEntry (accountOnBudget model.Accounts) model.SelectedFilter entry
        let settled =
            { model with
                PendingRouteEntry = None
                Selection = NoSelection
                SelectionAnchor = None
                SelectionMode = false
                // Die Buchung steht im Tab „Buchungen“ (ledger-qj7tk): ein offener Tab „Positionen“ schließt.
                PositionsShown = false
                SelectedPosition = None
                FocusedPosition = None
                Classify = None }
        // Nicht über `SelectFilter`: das schließt das Detail und überschreibt die gemerkte Sicht.
        // Der Sprung ist ein Abstecher, die Liste kann die Buchung ohnehin nachladen.
        let model', listCmd =
            if model.SelectedFilter = Some filter then
                settled, Cmd.none
            else
                // Die Monatssummen gehören zum Konto, wie in `SelectFilter`.
                let rebuilt, load =
                    rebuildEntries { settled with SelectedFilter = Some filter; MonthFlow = monthFlowAfterSelect filter model }
                rebuilt, Cmd.batch [ load; loadMonthFlowCmd ]
        let model'', historyCmd = showDetail entry model'
        model'', Cmd.batch [ listCmd; historyCmd ], NoOp

    | RouteEntryLoaded (entryId, Ok None) when model.PendingRouteEntry = Some entryId ->
        { model with PendingRouteEntry = None }, Cmd.none, PostFeedback (feedbackNote FeedbackWarning "Buchung nicht gefunden" None)

    | RouteEntryLoaded (entryId, Error message) when model.PendingRouteEntry = Some entryId ->
        { model with PendingRouteEntry = None }, Cmd.none, PostFeedback (failedFeedback "Buchung nicht geladen" message)

    // Antwort zu einer inzwischen verlassenen Route.
    | RouteEntryLoaded _ -> model, Cmd.none, NoOp

    | LeaveRouteEntry leftFor ->
        let left = { closeDetail model with PendingRouteEntry = None }
        match leftFor with
        | LedgerList -> left, Cmd.none, NoOp
        // Ohne Filter zieht `resolveInitialFilter` beim nächsten Besuch die gemerkte Sicht.
        // Der Tab „Positionen“ gehört zum Besuch (ledger-qj7tk): beim Rückweg zeigt das Kassenbuch die Buchungen.
        | OtherPage -> { left with SelectedFilter = None; PositionsShown = false; SelectedPosition = None; FocusedPosition = None; Classify = None }, Cmd.none, NoOp

    // ============================================
    // Regel aus der Buchung (ledger-hg5m5)
    // ============================================
    | RuleFromEntryRequested entryId ->
        match findEntry model entryId |> Option.bind (fun entry -> ruleSeedIn model entry |> Option.map (fun seed -> entry, seed)) with
        | Some (entry, (_, categoryId)) ->
            { model with RuleOffer = None; CategoryPickerFor = None; CategorySuggestions = [] },
            Cmd.none,
            OpenRuleForEntry (entryId, entrySubject entry, categoryId)
        | None -> model, Cmd.none, NoOp

    | ExpectFromEntryRequested entryId ->
        match findEntry model entryId with
        | Some entry when (expectedRowFor model entry).IsSome -> model, Cmd.none, OpenExpectedIncomeForEntry entry
        | _ -> model, Cmd.none, NoOp

    | RunCheckRuleOffer (entryId, subject, categoryId) ->
        let cmd =
            Cmd.OfAsync.either
                (Retry.reading Api.rules.ruleVerdictFor)
                (subject, categoryId)
                (fun result -> RuleOfferChecked (entryId, subject, categoryId, Ok result))
                (fun ex -> RuleOfferChecked (entryId, subject, categoryId, Error (Retry.failureText ex)))
        model, cmd, NoOp

    // Nur die Antwort auf die laufende Frage zählt. Gibt schon eine Regel die Kategorie, kein Angebot; ohne Urteil
    // (Netzfehler) auch keins: der feste Eintrag „Regel anlegen“ bleibt.
    | RuleOfferChecked (entryId, subject, categoryId, result) when model.RuleOffer = Some (RuleOfferChecking (entryId, categoryId, subject)) ->
        let offer =
            match result with
            | Ok RuleVerdict.AlreadyFits -> None
            // Ohne Payee oder auf der Karte ohne „Details“ nimmt `update` es gleich wieder weg (`ruleOfferStays`).
            | Ok RuleVerdict.OfferNewRule -> Some (RuleOfferShown (entryId, categoryId))
            | Ok (RuleVerdict.AdjustAmount (ruleId, ruleName, oldAmount, newAmount)) ->
                Some
                    (RuleAmountShown
                        { EntryId = entryId
                          CategoryId = categoryId
                          Subject = subject
                          RuleId = ruleId
                          RuleName = ruleName
                          OldAmount = oldAmount
                          NewAmount = newAmount
                          Step = EntryRules.AmountOffered })
            | Error _ -> None
        { model with RuleOffer = offer }, Cmd.none, NoOp

    | RuleOfferChecked _ -> model, Cmd.none, NoOp

    | RuleOfferDismissed ->
        match model.RuleOffer with
        // Die Änderung läuft: wer das Angebot jetzt ausblendete, sähe weder Erfolg noch Fehler.
        | Some (RuleAmountShown amount) when EntryRules.ruleAmountRuns amount -> model, Cmd.none, NoOp
        | _ -> { model with RuleOffer = None }, Cmd.none, NoOp

    | StartRuleAmountChange ->
        match model.RuleOffer with
        | Some (RuleAmountShown ({ Step = EntryRules.AmountOffered | EntryRules.AmountChangeFailed _ } as amount)) ->
            { model with RuleOffer = Some (RuleAmountShown { amount with Step = EntryRules.ChangingAmount }) },
            Cmd.ofMsg (RunSetRuleAmount (amount.EntryId, amount.RuleId, EntryRules.ToNewAmount amount.NewAmount)),
            NoOp
        | _ -> model, Cmd.none, NoOp

    | StartUndoRuleAmount ->
        match model.RuleOffer with
        | Some (RuleAmountShown ({ Step = EntryRules.RuleAmountChanged _ | EntryRules.AmountUndoFailed _ } as amount)) ->
            { model with RuleOffer = Some (RuleAmountShown { amount with Step = EntryRules.UndoingAmount }) },
            Cmd.ofMsg (RunSetRuleAmount (amount.EntryId, amount.RuleId, EntryRules.BackToOldAmount amount.OldAmount)),
            NoOp
        | _ -> model, Cmd.none, NoOp

    | RunSetRuleAmount (entryId, ruleId, move) -> model, setRuleAmountCmd Api.rules.updateRule (entryId, ruleId, move), NoOp

    | RuleAmountSet (entryId, ruleId, sent, result) ->
        match model.RuleOffer with
        | Some (RuleAmountShown ({ Step = EntryRules.ChangingAmount } as amount))
            when amount.EntryId = entryId && amount.RuleId = ruleId && EntryRules.ToNewAmount amount.NewAmount = sent ->
            let model, step =
                match result with
                | Ok () ->
                    let counted = editReview (fun r -> { r with Clock = r.Clock + 1 }) model
                    counted, EntryRules.RuleAmountChanged (counted.Review |> Option.map (fun r -> r.Clock) |> Option.defaultValue 0)
                | Error error -> model, EntryRules.AmountChangeFailed (EntryRules.ruleAmountFailure sent error)
            { model with RuleOffer = Some (RuleAmountShown { amount with Step = step }) }, Cmd.none, NoOp
        | Some (RuleAmountShown ({ Step = EntryRules.UndoingAmount } as amount))
            when amount.EntryId = entryId && amount.RuleId = ruleId && EntryRules.BackToOldAmount amount.OldAmount = sent ->
            let step =
                match result with
                | Ok () -> EntryRules.AmountOffered
                | Error error -> EntryRules.AmountUndoFailed (EntryRules.ruleAmountFailure sent error)
            { model with RuleOffer = Some (RuleAmountShown { amount with Step = step }) }, Cmd.none, NoOp
        // Das Angebot ist schon weg (Karte oder Detail gewechselt).
        | _ ->
            match result with
            | Ok () -> model, Cmd.none, NoOp
            | Error error -> ruleChangeFailedLate entryId (EntryRules.ruleAmountLine sent error) model

    // ============================================
    // Wahl der Regel bei einem Konflikt (ADR 0128, categorization-gkrpn)
    // ============================================

    | StartRuleChoice choice ->
        whenRowIdle CategoryLock choice.EntryId model (fun () ->
            let started, cmd, external = updateCore (StartSetEntryCategory (choice.EntryId, Some choice.Winner.CategoryId)) model
            if rowBusy CategoryLock started choice.EntryId then
                withRuleChoice { choice with Step = EntryRules.SettingCategory; PrecedenceBefore = None } started, cmd, external
            else
                model, Cmd.none, NoOp)

    | RunSetRulePrecedence (entryId, winner, losers, before) ->
        model,
        setRulePrecedenceCmd (Retry.reading Api.rules.getRulePrecedences) Api.rules.setRulePrecedence (entryId, winner, losers, before),
        NoOp

    | RulePrecedenceSet (entryId, before, result) ->
        match ruleChoiceIn EntryRules.SavingPrecedence entryId model with
        | None -> model, Cmd.none, NoOp
        | Some choice ->
            let choice = { choice with PrecedenceBefore = before }
            match result with
            | Ok () ->
                let known = knowPrecedences choice (EntryRules.chosenPrecedences choice) model
                withRuleChoice { choice with Step = EntryRules.ChoiceDone } known, Cmd.none, NoOp
            | Error failure ->
                ruleChoiceFailed
                    choice
                    EntryRules.PrecedenceFailed
                    (FailureLine.ofFailure "Vorrang nicht gespeichert" "der Vorrang gespeichert ist" failure)
                    model

    | RetryRulePrecedence entryId ->
        match model.RuleChoices |> Map.tryFind entryId with
        | Some ({ Step = EntryRules.PrecedenceFailed _ } as choice) when not (rowBusy CategoryLock model entryId) ->
            let saving, cmd = saveRulePrecedence choice model
            saving, cmd, NoOp
        | _ -> model, Cmd.none, NoOp

    // Erst der Vorrang, dann die Kategorie: scheitert es dazwischen, bleibt an der Buchung, was Roman gewählt hat.
    | StartUndoRuleChoice entryId ->
        match model.RuleChoices |> Map.tryFind entryId with
        | Some choice when not (rowBusy CategoryLock model entryId) ->
            let model = askAgain choice model
            match EntryRules.precedenceUndoOf choice with
            | Some undo ->
                withRuleChoice { choice with Step = EntryRules.UndoingPrecedence } model, Cmd.ofMsg (RunUndoRulePrecedence (entryId, undo)), NoOp
            | None ->
                let undoing, cmd = undoChoiceCategory choice model
                undoing, cmd, NoOp
        | _ -> model, Cmd.none, NoOp

    | RunUndoRulePrecedence (entryId, undo) -> model, undoRulePrecedenceCmd Api.rules.undoRulePrecedence (entryId, undo), NoOp

    | RulePrecedenceUndone (entryId, result) ->
        match ruleChoiceIn EntryRules.UndoingPrecedence entryId model with
        | None -> model, Cmd.none, NoOp
        | Some choice ->
            match result with
            | Ok () ->
                let known = knowPrecedences choice (choice.PrecedenceBefore |> Option.defaultValue []) model
                let undoing, cmd = undoChoiceCategory choice known
                undoing, cmd, NoOp
            | Error failure ->
                ruleChoiceFailed
                    choice
                    EntryRules.ChoiceUndoFailed
                    (FailureLine.ofFailure "Vorrang nicht zurückgesetzt" "der Vorrang zurückgesetzt ist" failure)
                    model

    | DetailNoteFlashEnded version ->
        match model.DetailNote with
        | Some note when note.Version = version -> { model with DetailNote = Some { note with Flashing = false } }, Cmd.none, NoOp
        | _ -> model, Cmd.none, NoOp

    | CategoryCardExpired version ->
        match model.CategoryCard with
        | Some card when card.Version = version -> { model with CategoryCard = None }, Cmd.none, NoOp
        | _ -> model, Cmd.none, NoOp

    | RunRefreshTotals ->
        match totalsRequest model with
        | None -> model, Cmd.none, NoOp
        | Some (started, query, answer) ->
            let cmd =
                Cmd.OfAsync.either
                    (Retry.reading Api.ledger.getLedgerEntriesPage)
                    query
                    (Ok >> answer)
                    (fun ex -> answer (Error (Retry.failureText ex)))
            started, cmd, NoOp

    // Nur die Antwort der zuletzt gestarteten Abfrage derselben Liste, und nur, wenn seitdem keine Einzeländerung
    // Treffer oder Summe fortgeschrieben hat (ledger-mmh7k). Auch ohne veraltete Reihenfolge: nach einer
    // Sammelaktion auf nicht geladenen Buchungen holt der Client die Summe still neu.
    // Antwortet sie, während ein Befehl zu Rückfrage oder Prüfvermerk läuft, gilt sie nicht (`countedCommandRunning`): die Abfrage bleibt offen,
    // und `update` startet sie nach dem Befehl neu.
    | TotalsRefreshed (generation, totals, _)
        when generation = model.EntriesGeneration && totals = model.TotalsGeneration && countedCommandRunning model ->
        model, Cmd.none, NoOp

    | TotalsRefreshed (generation, totals, Ok page) when generation = model.EntriesGeneration && totals = model.TotalsGeneration ->
        // Nur Trefferzahl und Summe: die Zeilen bleiben, wie sie sind, bis "Neu laden".
        let refreshed =
            { model with
                TotalCount = page.TotalCount
                TotalAmount = page.TotalAmount
                DeletedCount = page.DeletedCount
                NeedsReviewCount = page.NeedsReviewCount
                QuestionCounts = page.QuestionCounts
                WithoutCategoryCount = page.WithoutCategoryCount }
        let loadedCount =
            (match refreshed.Entries with Success list -> List.length list | _ -> 0) - Set.count refreshed.FilteredOut
        { refreshed with HasMoreEntries = loadedCount < refreshed.TotalCount; TotalsPending = false }, Cmd.none, NoOp

    // Scheitert die zuletzt gestartete Abfrage, stimmen Trefferzahl oder Summe womöglich nicht mehr (für nicht
    // geladene Buchungen ist sie die einzige Quelle): die Leiste „Neu laden“ erscheint, das Nachladen ruht. Eine
    // ältere gescheiterte Antwort bleibt ohne Wirkung.
    | TotalsRefreshed (generation, totals, Error _) when generation = model.EntriesGeneration && totals = model.TotalsGeneration ->
        { model with OrderStale = true; TotalsPending = false }, Cmd.none, NoOp

    | TotalsRefreshed _ -> model, Cmd.none, NoOp

    // ============================================
    // Auswahl mit Summe (ledger-r1d2f)
    // ============================================

    // Nur wählbare Zeilen kommen in die Auswahl (`isSelectableEntry`): nicht ausgegraut und geladen. Die Fokuszeile kann
    // eine nur über die Route geöffnete Buchung sein, die Leertaste geht über `ClickRowCheckbox` (ledger-cnaz3).
    | StartSelectionMode entryId when not (isSelectableEntry model entryId) -> model, Cmd.none, NoOp

    | ToggleRowSelected entryId when not (isSelectableEntry model entryId) -> model, Cmd.none, NoOp

    | ClickRowCheckbox (entryId, _) when not (isSelectableEntry model entryId) -> model, Cmd.none, NoOp

    | StartSelectionMode entryId ->
        { model with
            SelectionMode = true
            Selection = Picked (Set.singleton entryId)
            SelectionAnchor = None },
        Cmd.none,
        NoOp

    | ToggleRowSelected entryId ->
        // Abwählen der letzten Zeile beendet den Modus nicht: nur "Auswahl aufheben" tut das.
        { model with Selection = toggleSelected entryId model.Selection }, Cmd.none, NoOp

    | ClickRowCheckbox (entryId, shift) ->
        let entries = selectableEntries model
        let span =
            match shift, model.SelectionAnchor with
            | true, Some anchor -> rangeBetween entries anchor entryId
            | _ -> []
        if List.isEmpty span then
            // Einfacher Klick (oder Shift ohne brauchbaren Anker): wählt aus bzw. ab, setzt den Anker.
            { model with
                Selection = toggleSelected entryId model.Selection
                SelectionAnchor = Some entryId },
            Cmd.none,
            NoOp
        else
            { model with Selection = addToSelection span model.Selection }, Cmd.none, NoOp

    | ToggleSelectAll ->
        let selection = if isAllSelected model.Selection then NoSelection else AllExcept Set.empty
        { model with Selection = selection; SelectionAnchor = None }, Cmd.none, NoOp

    | ToggleHeaderCheckbox ->
        let selection =
            match headerCheckState model with
            | HeaderChecked -> NoSelection
            | HeaderEmpty | HeaderPartial -> AllExcept Set.empty
        { model with Selection = selection; SelectionAnchor = None }, Cmd.none, NoOp

    | ClearSelection ->
        { model with Selection = NoSelection; SelectionAnchor = None; SelectionMode = false }, Cmd.none, NoOp

    // ============================================
    // "Geprüft" für die ganze Auswahl (ledger-nhwrt)
    // ============================================

    | StartReviewMarkBatch ->
        // Nur mit Auswahl und ohne laufenden Sammelaufruf; der Proxy-Aufruf steckt hinter `Run...`.
        match reviewMarkBatchSelection model with
        | Some selection when model.BatchRunning.IsNone ->
            { model with BatchRunning = Some ReviewMarkBatchRun }, Cmd.ofMsg (RunReviewMarkBatch selection), NoOp
        | _ -> model, Cmd.none, NoOp

    | RunReviewMarkBatch selection ->
        model, Retry.sending Api.ledger.setReviewMarkBatch selection ReviewMarkBatchDone, NoOp

    | ReviewMarkBatchDone (Ok outcome) ->
        let model', reload = applyReviewMarkBatch outcome model
        model', (if reload then Cmd.ofMsg RefreshEntries else Cmd.none), PostFeedback (reviewBatchFeedback outcome)

    // Die Auswahl bleibt. Nach einem Abbruch lädt der Nachlauf in `update` die Liste neu, ebenso bei den anderen Sammelaktionen.
    | ReviewMarkBatchDone (Error failure) ->
        { model with BatchRunning = None },
        Cmd.none,
        PostFeedback (FailureLine.note (FailureLine.ofFailure "Nicht geprüft" "die Buchungen geprüft sind" failure))

    | StartUndoReviewMarkBatch items ->
        // Wie jedes Sammel-Rückgängig nur ohne laufenden Sammelaufruf; gesperrt bleibt es still.
        if model.BatchRunning.IsSome then
            model, Cmd.none, NoOp
        else
            { model with BatchRunning = Some ReviewMarkBatchRun }, Cmd.ofMsg (RunUndoReviewMarkBatch items), NoOp

    | RunUndoReviewMarkBatch items ->
        model, Retry.sending Api.ledger.restoreReviewMarkBatch items (fun result -> ReviewMarkBatchRestored (items, result)), NoOp

    | ReviewMarkBatchRestored (items, Ok outcome) ->
        // Die geladenen Zeilen stehen sofort wieder auf ihrem Vorzustand, weggewischte an ihrem Platz (ledger-gwr9j):
        // die Liste bleibt stehen, auch ihr Scrollstand. Unter `AllExcept` waren viele Buchungen nie geladen; das
        // Nachladen im Hintergrund holt sie und setzt Seitenversatz und Zähler auf den Stand des Servers.
        applyUndoReviewMarkBatch items outcome { model with BatchRunning = None }, Cmd.ofMsg RefreshEntries, NoOp

    | ReviewMarkBatchRestored (_, Error failure) ->
        { model with BatchRunning = None },
        Cmd.none,
        PostFeedback (FailureLine.note (undoFailureLine "die Prüfvermerke zurückgesetzt sind" failure))

    // ============================================
    // "Kategorie setzen" für die ganze Auswahl (ledger-w29y6)
    // ============================================

    | ToggleBatchCategoryPicker ->
        if model.BatchCategoryPickerOpen then
            { model with BatchCategoryPickerOpen = false }, Cmd.none, NoOp
        else
            // Nur mit nicht leerer Auswahl und ohne laufenden Sammelaufruf (einer sperrt alle
            // Sammelaktionen der Leiste), nicht für eine Auswahl nur außerhalb des Budgets (ledger-hhgab). Öffnen lädt
            // die Kategorien bei Stand über zwei Minuten nach.
            match reviewMarkBatchSelection model with
            | Some _ when model.BatchRunning.IsNone && (selectionCategoryDisabledReason model).IsNone ->
                { model with BatchCategoryPickerOpen = true; OpenPopover = None; AskMenu = None },
                Cmd.ofMsg EnsureCategoriesFresh,
                NoOp
            | _ -> model, Cmd.none, NoOp

    | CloseBatchCategoryPicker -> { model with BatchCategoryPickerOpen = false }, Cmd.none, NoOp

    | StartCategoryBatch target ->
        match reviewMarkBatchSelection model with
        | Some selection when model.BatchRunning.IsNone && (selectionCategoryDisabledReason model).IsNone ->
            { model with
                BatchRunning = Some CategoryBatchRun
                BatchCategoryPickerOpen = false
                RecentCategories = rememberPickedCategory target model.RecentCategories },
            Cmd.batch [
                Cmd.ofMsg (RunCategoryBatch (selection, target))
                Cmd.ofEffect (fun _ -> writeRecentCategories (rememberPickedCategory target model.RecentCategories))
            ],
            NoOp
        | _ -> model, Cmd.none, NoOp

    | RunCategoryBatch (selection, target) ->
        model, Retry.sending (Api.ledger.setEntryCategoryBatch selection) target (fun result -> CategoryBatchDone (target, result)), NoOp

    | CategoryBatchDone (target, Ok outcome) ->
        let category = categoryOfId model target
        let targetChoice =
            target
            |> Option.map (fun id ->
                { CategoryId = id
                  CategoryName = category |> Option.map (fun c -> c.Name) |> Option.defaultValue "" })
        let model', cmd = applyCategoryBatch targetChoice outcome model
        model', cmd, PostFeedback (categoryBatchFeedback (category |> Option.map (fun c -> c.Name)) outcome)

    | CategoryBatchDone (_, Error failure) ->
        { model with BatchRunning = None },
        Cmd.none,
        PostFeedback (FailureLine.note (FailureLine.ofFailure "Kategorie nicht geändert" "die Kategorien geändert sind" failure))

    | StartUndoCategoryBatch changes ->
        if model.BatchRunning.IsSome then
            model, Cmd.none, NoOp
        else
            { model with BatchRunning = Some CategoryBatchRun },
            Cmd.ofMsg (RunUndoCategoryBatch (categoryBatchUndoGroups changes)),
            NoOp

    | RunUndoCategoryBatch groups ->
        // Ein Sammel-Befehl je Gruppe gleicher vorheriger Kategorie, nacheinander (die
        // Schreib-Sperre des Servers ordnet sie ohnehin), eine Antwort für den einen Toast.
        let cmd =
            Retry.sendingEach (fun (previous: CategoryChoice option, ids) -> Api.ledger.setEntryCategoryBatch (BatchPicked ids) (previous |> Option.map (fun p -> p.CategoryId)))
                groups
                (List.map (fun ((previous, _), result) -> previous, result) >> CategoryBatchRestored)
        model, cmd, NoOp

    | CategoryBatchRestored results ->
        // Ohne neue Aktion: eine Aktion, ein Toast, eine Rücknahme.
        let ended = { model with BatchRunning = None }
        let model', cmd =
            results
            |> List.fold
                (fun (m: Model, cmds: Cmd<Msg> list) (previous, result) ->
                    match result with
                    | Ok outcome ->
                        let m', c = applyCategoryBatch previous outcome m
                        m', cmds @ [ c ]
                    | Error _ -> m, cmds)
                (ended, [])
            |> fun (m, cmds) -> m, Cmd.batch cmds
        let failures = results |> List.choose (fun (_, r) -> match r with Error failure -> Some failure | Ok _ -> None)
        // Der Abbruch geht vor: nach ihm ist der Stand offen, und er steht am Ende der Reihe.
        let failure = failures |> List.tryFind (function CallBroken _ -> true | CallRefused _ -> false) |> Option.orElse (List.tryHead failures)
        let broken = (match failure with Some (CallBroken _) -> true | _ -> false)
        // Das Eintragen der Ergebnisse davor beendet die Auswahl, ein Abbruch lässt sie stehen.
        let model' =
            if broken then
                { model' with Selection = model.Selection; SelectionAnchor = model.SelectionAnchor; SelectionMode = model.SelectionMode }
            else model'
        let outcomes = results |> List.choose (fun (_, r) -> match r with Ok o -> Some o | Error _ -> None)
        let restored = outcomes |> List.sumBy (fun o -> List.length o.Changed)
        let external =
            match failure with
            | Some failure -> PostFeedback (FailureLine.note (undoFailureLine "die Kategorien zurückgesetzt sind" failure))
            | None when restored = 0 -> NoOp
            | None -> PostFeedback (batchRestoredFeedback "Kategorie" restored)
        model', cmd, external

    // ============================================
    // Rückfrage für die ganze Auswahl (ledger-p2hd0)
    // ============================================

    | StartQuestionBatch command ->
        // Wie die anderen Sammelaktionen: nur mit Auswahl und ohne laufenden Sammelaufruf. Der Proxy-Aufruf steckt hinter
        // `Run...`.
        match reviewMarkBatchSelection model with
        | Some selection when model.BatchRunning.IsNone ->
            { model with BatchRunning = Some QuestionBatchRun; BatchCategoryPickerOpen = false; AskMenu = None },
            Cmd.ofMsg (RunQuestionBatch (selection, command)),
            NoOp
        | _ -> { model with AskMenu = None }, Cmd.none, NoOp

    | RunQuestionBatch (selection, command) ->
        let call () =
            match command with
            | BatchAsk user -> Api.ledger.askUserBatch selection user.Id
            | BatchWithdraw -> Api.ledger.withdrawQuestionBatch selection
        let cmd = Retry.sending call () (fun result -> QuestionBatchDone (command, result))
        model, cmd, NoOp

    | QuestionBatchDone (command, Ok outcome) ->
        let model', refresh = applyQuestionBatch true outcome model
        model', refresh, PostFeedback (questionBatchFeedback command outcome)

    | QuestionBatchDone (_, Error failure) ->
        { model with BatchRunning = None },
        Cmd.none,
        PostFeedback (questionBatchFailedFeedback questionNotChangedText failure)

    | StartUndoQuestionBatch items ->
        if model.BatchRunning.IsSome then
            model, Cmd.none, NoOp
        else
            { model with BatchRunning = Some QuestionBatchRun }, Cmd.ofMsg (RunUndoQuestionBatch items), NoOp

    | RunUndoQuestionBatch items ->
        let cmd = Retry.sending Api.ledger.undoQuestionBatch items QuestionBatchUndone
        model, cmd, NoOp

    | QuestionBatchUndone (Ok outcome) ->
        // Ohne neue Aktion: eine Aktion, ein Toast, eine Rücknahme. Umgefragte Buchungen zeigt das Nachladen.
        let model', refresh = applyQuestionBatch false outcome model
        let nothingToSay = List.isEmpty outcome.Changed && outcome.FailedCount = 0 && outcome.HeldCount = 0
        model',
        Cmd.batch [ refresh; (if outcome.FailedCount > 0 then Cmd.ofMsg RefreshEntries else Cmd.none) ],
        (if nothingToSay then NoOp else PostFeedback (questionBatchUndoneFeedback outcome))

    | QuestionBatchUndone (Error failure) ->
        { model with BatchRunning = None },
        Cmd.none,
        PostFeedback (questionBatchFailedFeedback "Rückgängig nicht möglich" failure)

    // ============================================
    // Tastaturfokus und Taste G (ledger-rjb8w, PC)
    // ============================================

    | MoveFocus delta ->
        if keyboardBlocked model then
            model, Cmd.none, NoOp
        else
            let entries = model.Entries |> RemoteData.withDefault []
            // Ein offenes Panel folgt der Markierung und lädt die Historie der neuen Buchung.
            followFocusWithPanel (
                { model with FocusedRow = movedFocus entries model.FocusedRow delta }, Cmd.none, NoOp)

    | ReviewKeyPressed target ->
        let entries = model.Entries |> RemoteData.withDefault []
        let focused =
            model.FocusedRow
            |> Option.bind (fun id -> entries |> List.tryFind (fun e -> e.Id = id))
        match focused with
        // Im Auswahl-Modus ist G aus: unklar, ob es die Fokuszeile oder die Auswahl meint.
        | Some entry when not (keyboardBlocked model) && not (reviewKeyBlocked model entry) ->
            // Derselbe Weg wie der Klick auf die Schaltfläche, auch wenn der Befehl scheitert;
            // der Fokus springt sofort auf die nächste Zeile.
            updateCore (StartSetReviewMark (entry.Id, target)) { model with FocusedRow = Some (nextFocusAfter entries entry.Id) }
            |> followFocusWithPanel
        | _ -> model, Cmd.none, NoOp

    | OpenFocusedDetail ->
        let entries = model.Entries |> RemoteData.withDefault []
        let focused =
            model.FocusedRow
            |> Option.bind (fun id -> entries |> List.tryFind (fun e -> e.Id = id))
        match focused with
        | Some entry when not (keyboardBlocked model) && not model.SelectionMode && not (hasSelection model) ->
            updateCore (OpenDetail entry) model
        | _ -> model, Cmd.none, NoOp

    | ToggleFocusedSelected ->
        // Wie ein Klick auf das Kästchen der markierten Zeile, mit Anker. Ein offenes Popover
        // oder Sheet gehört der Tastatur; ein offenes Panel nicht (dann schließt die beginnende
        // Auswahl es in `update`).
        match model.FocusedRow with
        | Some id when not (keyboardBlocked model) -> updateCore (ClickRowCheckbox (id, false)) model
        | _ -> model, Cmd.none, NoOp

    | ClickRowWithModifier (entryId, _) when not (isSelectableEntry model entryId) -> model, Cmd.none, NoOp

    | ClickRowWithModifier (entryId, modifier) ->
        let entries = selectableEntries model
        // Ohne Auswahl zählt eine offene Buchung im Panel als erste gewählte (Prototyp `selectWithMods`): Strg-Klick
        // auf eine zweite Zeile wählt beide, Umschalt-Klick den Bereich ab ihr. Nur wenn sie wählbar in der Liste
        // steht: eine ausgegraute oder über die Route geöffnete, nicht geladene Buchung hätte kein Häkchen, und eine
        // Sammelaktion träfe sie trotzdem (Verifier-FAIL Iteration 1).
        let openId =
            model.DetailFor
            |> Option.map (fun d -> d.Id)
            |> Option.filter (fun id ->
                not (hasSelection model) && id <> entryId && entries |> List.exists (fun e -> e.Id = id))
        let anchor = model.SelectionAnchor |> Option.orElse openId
        let span =
            match modifier, anchor with
            | RangeToRow, Some a -> rangeBetween entries a entryId
            | _ -> []
        let selection =
            if not (List.isEmpty span) then addToSelection span model.Selection
            else
                let base' = match openId with Some id -> addToSelection [ id ] model.Selection | None -> model.Selection
                toggleSelected entryId base'
        { model with
            Selection = selection
            SelectionAnchor = (if List.isEmpty span then Some entryId else model.SelectionAnchor |> Option.orElse anchor)
            FocusedRow = Some entryId },
        Cmd.none,
        NoOp

    | ExtendSelection delta ->
        if keyboardBlocked model || model.SelectionMode then
            model, Cmd.none, NoOp
        else
            let entries = selectableEntries model
            let all = model.Entries |> RemoteData.withDefault []
            let selectable (e: LedgerEntryView) = not (model.FilteredOut.Contains e.Id)
            match movedSelectableFocus all selectable model.FocusedRow delta with
            | Some next ->
                // Die markierte Zeile und die nächste kommen dazu; ohne Markierung nur die erste bzw. letzte Zeile.
                let ids = [ yield! model.FocusedRow |> Option.filter (fun id -> entries |> List.exists (fun e -> e.Id = id)) |> Option.toList; next ]
                { model with
                    Selection = addToSelection ids model.Selection
                    SelectionAnchor = model.SelectionAnchor |> Option.orElse (List.tryHead ids)
                    FocusedRow = Some next },
                Cmd.none,
                NoOp
            | None -> model, Cmd.none, NoOp

    | AskKeyPressed ->
        // Wie der Knopf „<Name> fragen“: mit Auswahl für die Auswahl, sonst für die markierte Zeile. Ab drei Nutzern öffnet
        // die Taste die Auswahl „Fragen“, an der Zeile im Detail, und schließt sie wieder. Steht schon eine Frage an jemand
        // anderen, bleibt sie (die Taste nimmt keine zurück). Ist die Aktion gesperrt, nennt eine Rückmeldung denselben Grund wie der Knopf.
        if model.AskMenu.IsSome then
            updateCore CloseAskMenu model
        elif keyboardBlocked model || model.SelectionMode then
            model, Cmd.none, NoOp
        elif hasSelection model then
            match askChoiceOf model.Users with
            | NobodyToAsk -> model, Cmd.none, ShowToast (nobodyToAskReason model.Users, ToastInfo)
            | AskOne user -> updateCore (StartQuestionBatch (BatchAsk user)) model
            // Wie der Knopf: während eines Sammelaufrufs gesperrt.
            | AskFromMenu _ when model.BatchRunning.IsSome -> model, Cmd.none, NoOp
            | AskFromMenu _ -> updateCore (ToggleAskMenu AskMenuInSelection) model
        else
            match model.FocusedRow |> Option.bind (findEntry model) with
            | Some entry ->
                let action = questionActionFor model.Users entry
                match action.Target, action.DisabledReason with
                | TargetWithdraw _, _ -> model, Cmd.none, NoOp
                | TargetAsk _, Some reason -> model, Cmd.none, ShowToast (reason, ToastInfo)
                | TargetAsk (AskOne user), None -> updateCore (StartQuestion (entry.Id, AskUser user)) model
                | TargetAsk _, None ->
                    if model.DetailFor |> Option.exists (fun d -> d.Id = entry.Id) then
                        updateCore (ToggleAskMenu AskMenuInDetail) model
                    else
                        let opened, cmd, external = updateCore (OpenDetail entry) model
                        { opened with AskMenu = Some AskMenuInDetail }, cmd, external
            | None -> model, Cmd.none, NoOp

    | FocusSearch ->
        if keyboardBlocked model then model, Cmd.none, NoOp
        else model, Cmd.ofEffect (fun _ -> Client.DesignSystem.Viewport.focusField ledgerSearchInputSelector), NoOp

    // ============================================
    // Durchgehen (ledger-v6s7c)
    // ============================================

    // „Neue Buchung“ bleibt im Modell wie bei jedem Seitenwechsel und steht nach der Rückkehr wieder da (ledger-p2pgd).
    | ReviewOpened
    | QuestionsOpened ->
        let generation = model.ReviewGeneration + 1
        let kind = if msg = QuestionsOpened then QuestionWalk else ReviewWalk
        let opened =
            { closeDetail model with
                Review = Some { reviewStarting with Kind = kind }
                ReviewGeneration = generation
                CategoryPickerFor = None
                CategorySuggestions = []
                CategoryCard = None
                SplitEditor = None }
        let loads =
            [ yield Cmd.ofMsg (RunLoadReviewQueue generation)
              match model.Accounts with
              | Success _ | Loading -> ()
              | _ -> yield Cmd.ofMsg LoadAccounts
              match model.Categories with
              | Success _ -> yield Cmd.ofMsg EnsureCategoriesFresh
              | Loading -> ()
              | _ -> yield Cmd.ofMsg LoadCategories ]
        opened, Cmd.batch loads, NoOp

    | ReviewLeft ->
        { closeDetail model with
            Review = None
            CategoryPickerFor = None
            CategorySuggestions = []
            SplitEditor = None },
        Cmd.none,
        NoOp

    | RunLoadReviewQueue generation ->
        let cmd =
            match model.Review with
            // „Fragen an dich“ fragt nicht nach den Regeln, ihre Buchungen sind meist schon geprüft.
            | Some { Kind = QuestionWalk } ->
                reviewQueueCmd (Retry.reading Api.ledger.getOpenQuestionEntries) (fun () -> async { return [] }) generation
            | _ -> reviewQueueCmd (Retry.reading Api.ledger.getReviewQueue) (Retry.reading Api.rules.getRuleConflicts) generation
        model, cmd, NoOp

    // Nur die Antwort des jüngsten Öffnens: eine späte frühere setzt die laufende Sitzung nicht zurück.
    | ReviewQueueLoaded (generation, conflicts, Ok entries) when model.Review.IsSome && generation = model.ReviewGeneration ->
        // Der Server nennt die offenen Fragen aller Nutzer, die Schlange nur die an diesen (ledger-g6jy5).
        let entries =
            match model.Review with
            | Some { Kind = QuestionWalk } -> entries |> List.filter (entryAsksMe model.Users)
            | _ -> entries
        let loaded =
            model
            |> editReview (fun r ->
                { r with
                    Queue = Success (entries |> List.map (fun e -> e.Id))
                    Snapshots = entries |> List.map (fun e -> e.Id, e) |> Map.ofList
                    Conflicts =
                        conflicts
                        |> List.choose (fun conflict ->
                            entries
                            |> List.tryFind (fun e -> e.Id = conflict.EntryId)
                            |> Option.map (fun e -> e.Id, ({ Subject = entrySubject e; Conflict = conflict }: EntryRules.QueuedConflict)))
                        |> Map.ofList })
        // Die Karte zeigt eine geladene Zeile des Kassenbuchs vor der Antwort. Kennt die Zeile die Frage noch nicht, verdeckte
        // sie die Frage: „Erledigt“ schickte nichts, und das Ende sagte „Keine Frage mehr offen“. Läuft zu einer Buchung ein
        // Befehl, gilt dessen Antwort.
        let current =
            if isQuestionWalk model then
                entries
                |> List.filter (fun e -> not (rowBusy QuestionLock model e.Id))
                |> List.fold (fun m e -> setQuestion e.Id e.OpenQuestion m) loaded
            else
                loaded
        let model', cmd = showReviewCardAt 0 current
        model', Cmd.batch [ cmd; recountAfterReread loaded current ], NoOp

    | ReviewQueueLoaded (generation, _, Error message) when model.Review.IsSome && generation = model.ReviewGeneration ->
        editReview (fun r -> { r with Queue = Failure message }) model, Cmd.none, NoOp

    | ReviewQueueLoaded _ -> model, Cmd.none, NoOp

    | NewQuestionsNeeded ->
        match model.Review with
        | Some { Kind = QuestionWalk; Queue = Success _ } ->
            let answer = newQuestionsAnswer model
            model,
            Cmd.OfAsync.either
                (Retry.reading Api.ledger.getOpenQuestionEntries)
                ()
                (Ok >> answer)
                (fun ex -> answer (Error (Retry.failureText ex))),
            NoOp
        | Some { Kind = QuestionWalk; Queue = Loading } -> model, Cmd.none, NoOp
        | _ -> model, Cmd.ofMsg QuestionsOpened, NoOp

    | NewQuestionsLoaded (generation, basis, Ok entries) when isQuestionWalk model && generation = model.ReviewGeneration ->
        match addNewQuestions basis (entries |> List.filter (entryAsksMe model.Users)) model with
        | Some (added, atEnd) ->
            let shown, cmd =
                match added.Review with
                | Some review when atEnd -> showReviewCardAt review.Index added
                | _ -> added, Cmd.none
            shown, Cmd.batch [ cmd; recountAfterReread model added ], NoOp
        | None -> model, Cmd.none, NoOp

    | NewQuestionsLoaded (generation, _, Error _) when isQuestionWalk model && generation = model.ReviewGeneration ->
        model, Cmd.none, ShowToast ("Neue Fragen ließen sich nicht laden. Bitte die Seite neu öffnen.", ToastError)

    | NewQuestionsLoaded _ -> model, Cmd.none, NoOp

    // Steht an der Karte noch der Fehler eines Befehls zur Frage (auch das Neulesen danach scheiterte), liest derselbe Weg wie
    // nach dem Befehl: er nimmt den Fehler weg, sonst zählte das Ende die Frage weiter als offen. Ein Lesen von vor dem
    // Befehl darf das nicht, deshalb entscheidet der Start.
    | RunReviewRefresh entryId when isQuestionWalk model && model.QuestionRows.ContainsKey entryId && not (rowBusy QuestionLock model entryId) ->
        model, Cmd.ofMsg (RunRereadQuestion entryId), NoOp

    | RunReviewRefresh entryId ->
        let answer = reviewRefreshAnswer model entryId
        model,
        Cmd.OfAsync.either
            (Retry.reading Api.ledger.getLedgerEntry)
            entryId
            (Ok >> answer)
            (fun ex -> answer (Error (Retry.failureText ex))),
        NoOp

    // Nur für die gezeigte Karte und nur, wenn sie sich seit dem Start der Abfrage nicht geändert hat.
    | ReviewEntryRefreshed (entryId, seen, basis, Ok fresh) when isReviewCard model entryId && model.DetailFor = basis ->
        // Läuft für die Karte ein Prüfvermerk (die Rücknahme nach „Passt“, ledger-pz5wv), meldet der Server sie noch als
        // geprüft: sie wird nicht übersprungen und behält ihren Stand, bis die Antwort ihn setzt. Bei „Fragen an dich“ gilt
        // dasselbe für einen Befehl zur Frage. Unter offenen „Details“ geht dort auch eine erledigte Karte nicht weiter, das
        // Schließen liest sie neu. Eine offene Eingabe auf der Karte hält sie in beiden Schlangen ebenso.
        // Stand die Karte schon geprüft da (die Eingabe hielt sie), wechselt erst „Passt, weiter“ oder „Später“: sonst träfe
        // ein Klick kurz nach dem Speichern die nächste Buchung.
        let kind = model.Review |> Option.map (fun r -> r.Kind) |> Option.defaultValue ReviewWalk
        let staysUnderDetails = kind = QuestionWalk && detailShows model entryId
        // Ebenso, wenn an ihr ein Prüfvermerk scheiterte: die Zeile unter dem Knopf meint diese Karte (ledger-y73w7), oder ein
        // anderer Befehl abbrach, etwa „Passt, weiter“ (ledger-v8ejy).
        let stoodReviewed =
            kind = ReviewWalk
            && (basis |> Option.exists (fun shown -> not shown.NeedsReview)
                || model.ReviewMarkRows.ContainsKey entryId
                || model.UnclearSince.ContainsKey entryId)
        // Kam „Verwerfen“ trotz Abbruch an, springt die Karte nicht weg: „Erneut“ oder „Verwerfen“ geht weiter. Läuft der
        // zweite Versuch schon, wartet sie auf seine Antwort.
        let stoodDiscarded =
            match model.Review with
            | Some { Deciding = Some (deciding, DecisionDiscard) } when deciding = entryId -> true
            | Some { Last = Some { Act = Some (LastRetry (RetryDiscard discarded)) } } -> discarded = entryId
            | _ -> false
        if rowBusy ReviewMarkLock model entryId || (kind = QuestionWalk && rowBusy QuestionLock model entryId) then
            model, Cmd.none, NoOp
        else
            match fresh with
            | Some entry when
                staysUnderDetails
                || editingHoldsCard model entry
                || (stoodReviewed && entry.Removal.IsNone)
                || (stoodDiscarded && entry.Removal = Some RemovedAsDuplicate)
                || not (reviewSkipsEntry kind model.Users (Some entry)) ->
                // Summe und Filter wie bei einer Einzeländerung (ledger-mmh7k).
                match basis with
                | Some before ->
                    let question = if rowBusy QuestionLock model entryId then before.OpenQuestion else entry.OpenQuestion
                    // Summe und Filter zählen ab der Zeile der Liste, sie kann neuer sein als die Karte.
                    let listed = findEntry model entryId |> Option.defaultValue before
                    let changed = changeEntry listed { entry with OpenQuestion = before.OpenQuestion } model
                    let reread = setQuestion entryId question changed
                    let settled = settleUnclear seen entryId fresh reread
                    settled, Cmd.batch [ recountAfterReread model reread; reloadsAfterUnclear entryId before entry model settled ], NoOp
                | None -> settleUnclear seen entryId fresh (replaceEntry entry model), Cmd.none, NoOp
            | _ ->
                let model', cmd = advanceReview (settleUnclear seen entryId fresh model)
                noteQuestionStand entryId (fresh |> Option.bind (fun entry -> entry.OpenQuestion)) model', cmd, NoOp

    // Absichtlich still: eine Antwort für eine andere oder inzwischen geänderte Karte ist veraltet, und
    // scheitert das Neulesen (`Error`), bleibt die Karte mit dem bekannten Stand stehen. „Passt“ und die
    // anderen Befehle melden ihre Fehler selbst.
    | ReviewEntryRefreshed _ -> model, Cmd.none, NoOp

    | RunReviewSuggestions (entryId, payee) ->
        model,
        Cmd.OfAsync.either
            (Retry.reading (Api.ledger.getPayeeCategorySuggestions payee))
            None
            (fun ids -> ReviewSuggestionsLoaded (entryId, payee, Ok ids))
            (fun ex -> ReviewSuggestionsLoaded (entryId, payee, Error (Retry.failureText ex))),
        NoOp

    // Ohne Antwort bleiben die Vorschläge leer, die Karte geht ohne sie weiter. Eine Antwort zu einem Payee, den die Karte
    // nicht mehr trägt, zählt nicht (ledger-k479r).
    | ReviewSuggestionsLoaded (entryId, payee, result)
        when reviewCardOf model |> Option.exists (fun card -> card.Id = entryId && card.Payee = Some payee) ->
        let ids = match result with Ok ids -> ids | Error _ -> []
        editReview (fun r -> { r with Suggestions = ids }) model, Cmd.none, NoOp

    | ReviewSuggestionsLoaded _ -> model, Cmd.none, NoOp

    | RunReviewMatch matchId ->
        model,
        Cmd.OfAsync.either
            (Retry.reading Api.ledger.getLedgerEntry)
            matchId
            (fun found -> ReviewMatchLoaded (matchId, Ok found))
            (fun ex -> ReviewMatchLoaded (matchId, Error (Retry.failureText ex))),
        NoOp

    // Ohne Antwort (Fehler oder keine Buchung) bleibt der Schnappschuss aus dem Ereignis.
    | ReviewMatchLoaded (matchId, Ok (Some found)) ->
        editReview (fun r -> { r with Matches = r.Matches |> Map.add matchId found }) model, Cmd.none, NoOp

    | ReviewMatchLoaded _ -> model, Cmd.none, NoOp

    // „Erledigt, weiter“ (ledger-g6jy5) schließt die Frage und setzt keinen Prüfvermerk. Die Karte wartet wie bei „Passt,
    // weiter“ auf die Antwort (`Confirming`), dann geht sie weiter (`settleQuestionWalk`).
    | ReviewConfirm when isQuestionWalk model ->
        match reviewCardOf model with
        | Some card when rowBusy QuestionLock model card.Id || reviewCardHeld model card.Id -> model, Cmd.none, NoOp
        | Some { OpenQuestion = Some question } when asksMe model.Users question ->
            updateCore (ReviewQuestion (ResolveQuestion question.QuestionId)) model
        // Schon in „Details“ daneben erledigt oder umgefragt: nur weiter.
        | Some _ ->
            let model', cmd = advanceReview model
            model', cmd, NoOp
        | None -> model, Cmd.none, NoOp

    | ReviewConfirm ->
        // „Passt, weiter“ teilt die Sperre mit dem Prüfvermerk aus „Details“ (ledger-smv1s) und wartet auf
        // eine laufende Kategorie-Änderung der Karte. Eine offene Eingabe hält die Karte fest (`reviewCardHeld`). An einer schon
        // geprüften Karte, die nur wegen einer Eingabe noch dasteht, geht es ohne Aufruf weiter (ledger-qbt3r). Scheiterte die
        // Rücknahme von „Passt“, steht der Stand am Server nicht fest: dann geht der Aufruf hinaus.
        match model.Review, reviewCardOf model with
        | Some review, Some card when review.Confirming.IsNone && not (reviewCardHeld model card.Id) ->
            whenRowIdle ReviewMarkLock card.Id model (fun () ->
                if reviewCardKindOf card = NormalCard && not card.NeedsReview && not (model.ReviewMarkRows.ContainsKey card.Id) then
                    let model', cmd = advanceReview (takeArrivedLast card model)
                    model', cmd, NoOp
                elif reviewCardKindOf card = NormalCard && reviewHasTarget (accountOnBudget model.Accounts) card then
                    editReview (fun r -> { r with Confirming = Some card.Id; Last = None }) model,
                    Cmd.ofMsg (RunReviewConfirm card.Id),
                    NoOp
                else
                    model, Cmd.none, NoOp)
        | _ -> model, Cmd.none, NoOp

    | RunReviewConfirm entryId ->
        model, Retry.sending (Api.ledger.setReviewMark entryId) Reviewed (fun result -> ReviewConfirmed (entryId, result)), NoOp

    | ReviewConfirmed (entryId, Ok outcome) ->
        let released = model |> editReview (fun r -> if r.Confirming = Some entryId then { r with Confirming = None } else r)
        // Die Liste des Kassenbuchs zieht mit, falls die Buchung dort geladen ist.
        let listed = applyReviewMarkResult entryId false released
        // Im Durchgehen steht das Ergebnis in der Zeile unter „Passt, weiter“ (ledger-pz5wv); nach dem Verlassen ändert
        // die Zeile nichts mehr.
        // War sie schon geprüft, etwa vom ersten Versuch nach einem Abbruch, gibt es nichts zurückzunehmen (ledger-v8ejy).
        let undo = if outcome.Change = ReviewMarkUnchanged then None else Some (LastUndo (UndoConfirmed (entryId, outcome.Previous)))
        let line = reviewLastFor listed entryId LastConfirmed LastDone undo
        let listed = setReviewLast (Some line) listed
        // Begann vor der Antwort eine Eingabe auf der Karte oder speichert sie gerade (Aufteilung, Kategorie), bleibt die Karte
        // stehen, sonst gingen Entwurf oder Antwort verloren (ledger-qbt3r).
        match reviewCardOf listed with
        | Some card when card.Id = entryId && not (editingHoldsCard listed card) && not (rowBusy CategoryLock listed entryId) ->
            let model', cmd = advanceReview listed
            model', cmd, NoOp
        | _ -> listed, Cmd.none, NoOp

    // Die Karte bleibt stehen (federt zurück), auch wenn das Neulesen nach einem Abbruch sie als geprüft bringt.
    | ReviewConfirmed (entryId, Error failure) ->
        model
        |> editReview (fun r -> if r.Confirming = Some entryId then { r with Confirming = None } else r)
        |> decisionFailed entryId LastConfirmed (RetryConfirm entryId) (FailureLine.ofFailure "Nicht geprüft" "die Buchung geprüft ist" failure)

    | ReviewSkip ->
        match reviewCardOf model with
        // Eine offene Eingabe oder ein laufender Aufruf der Gruppe Kategorie hält die Karte fest: ein Kartenwechsel
        // verwürfe den Entwurf bzw. die Antwort im Detail (`reviewCardHeld`, ledger-cyd1t, ledger-qbt3r).
        | Some card when reviewCardHeld model card.Id -> model, Cmd.none, NoOp
        | Some card ->
            let line = reviewLastFor model card.Id LastSkipped LastDone (Some (LastUndo (UndoSkipped card.Id)))
            let model', cmd = advanceReview (setReviewLast (Some line) model)
            model', cmd, NoOp
        | None -> model, Cmd.none, NoOp

    | ReviewAsk ->
        match reviewCardOf model with
        | Some card when reviewAskHeld model card -> model, Cmd.none, NoOp
        | Some card when isQuestionWalk model ->
            match card.OpenQuestion with
            | Some question when asksMe model.Users question -> updateCore (ReviewQuestion (askBackCommand question)) model
            | _ -> model, Cmd.none, NoOp
        | Some card when reviewCardKindOf card = NormalCard ->
            let action = questionActionFor model.Users card
            match action.Target, action.DisabledReason with
            | _, Some _ -> model, Cmd.none, NoOp
            | TargetAsk (AskOne user), None -> updateCore (ReviewQuestion (AskUser user)) model
            | TargetAsk _, None -> updateCore (ToggleAskMenu AskMenuOnCard) model
            | TargetWithdraw questionId, None -> updateCore (ReviewQuestion (WithdrawQuestion questionId)) model
        | _ -> model, Cmd.none, NoOp

    | ReviewQuestion command ->
        let questionWalk = isQuestionWalk model
        match reviewCardOf model with
        | Some card when questionCommandHeld command card model -> model, Cmd.none, NoOp
        | Some card when reviewCardKindOf card = NormalCard && not (rowBusy QuestionLock model card.Id) ->
            let sent, sentCmd, external = updateCore (StartQuestion (card.Id, command)) model
            if not (rowBusy QuestionLock sent card.Id) then
                sent, sentCmd, external
            else
                // Die Antwort schreibt die Zeile unter „Passt, weiter“ (ledger-pz5wv).
                let marked = sent |> awaitReview (AwaitQuestion card.Id) |> setReviewLast None
                match command with
                | AskUser _ ->
                    let model', cmd = advanceReview marked
                    model', Cmd.batch [ sentCmd; cmd ], external
                | ResolveQuestion _ when questionWalk ->
                    editReview (fun r -> { r with Confirming = Some card.Id }) marked, sentCmd, external
                | WithdrawQuestion _
                | ResolveQuestion _ -> marked, sentCmd, external
        | _ -> model, Cmd.none, NoOp

    // Auf einem Konto außerhalb des Budgets bleibt der Picker zu (`categoryChangeable` in `OpenCategoryPicker`).
    | ReviewOpenCategory ->
        match reviewCardOf model with
        | Some card when reviewCardKindOf card = NormalCard && model.CategoryPickerFor.IsNone ->
            updateCore (OpenCategoryPicker card.Id) model
        | _ -> model, Cmd.none, NoOp

    | ReviewPickSuggestion categoryId ->
        match reviewCardOf model with
        | Some card when reviewCardKindOf card = NormalCard ->
            updateCore (StartSetEntryCategory (card.Id, Some categoryId)) model
        | _ -> model, Cmd.none, NoOp

    | ReviewConfirmNew ->
        match model.Review, reviewCardOf model with
        | Some review, Some card when review.Deciding.IsNone && reviewCardKindOf card = DuplicateCard ->
            editReview (fun r -> { r with Deciding = Some (card.Id, DecisionConfirmNew); Last = None }) model, Cmd.ofMsg (RunReviewConfirmNew card.Id), NoOp
        | _ -> model, Cmd.none, NoOp

    | RunReviewConfirmNew entryId ->
        model, Retry.sending Api.ledger.confirmEntryIsNew entryId (fun result -> ReviewConfirmedNew (entryId, result)), NoOp

    // Die Buchung wartet nicht mehr: dieselbe Stelle zeigt jetzt ihre normale Karte.
    | ReviewConfirmedNew (entryId, Ok ()) ->
        let released = releaseDeciding entryId model
        let withoutHold =
            match findEntry released entryId with
            | Some entry -> replaceEntry { entry with PossibleDuplicate = None } released
            | None -> released
        // Im Durchgehen die Zeile ohne Rückgängig (Entscheidung Roman 3).
        let withoutHold, toast =
            match withoutHold.Review with
            | Some _ ->
                setReviewLast (Some (reviewLastFor withoutHold entryId LastConfirmedNew LastDone None)) withoutHold, NoOp
            | None -> withoutHold, ShowToast (reviewConfirmedNewText, ToastSuccess)
        // Die Sperren (etwa `AmountLockReason`) rechnet der Server, Karte, Detail und Liste lesen neu (Review
        // ledger-w3r9d, vorher blieb die Betragssperre bis zum nächsten Laden).
        withoutHold, afterBookingChange EntriesMoved entryId withoutHold, toast

    | ReviewConfirmedNew (entryId, Error failure) ->
        releaseDeciding entryId model
        |> decisionFailed
            entryId
            LastConfirmedNew
            (RetryConfirmNew entryId)
            (FailureLine.ofFailure "Nicht übernommen" "die Buchung als neu übernommen ist" failure)

    | ReviewDiscard ->
        match model.Review, reviewCardOf model with
        // „Verwerfen“ kam trotz Abbruch schon an, die Karte stand nur noch da (ledger-v8ejy): weiter, ohne Aufruf.
        | Some _, Some ({ Removal = Some RemovedAsDuplicate } as card) ->
            let model', cmd = advanceReview (takeArrivedLast card model)
            model', cmd, NoOp
        | Some review, Some card when review.Deciding.IsNone && reviewCardKindOf card = DuplicateCard ->
            editReview (fun r -> { r with Deciding = Some (card.Id, DecisionDiscard); Last = None }) model, Cmd.ofMsg (RunReviewDiscard card.Id), NoOp
        | _ -> model, Cmd.none, NoOp

    | RunReviewDiscard entryId ->
        model, Retry.sending Api.ledger.discardDuplicateEntry entryId (fun result -> ReviewDiscarded (entryId, result)), NoOp

    | ReviewDiscarded (entryId, Ok ()) ->
        let released = model |> releaseDeciding entryId |> withoutFilteredOut entryId
        // Im Durchgehen die Zeile „Verworfen“ mit Rückgängig (ledger-pz5wv), nach dem Verlassen der Toast.
        let released, toast =
            match released.Review with
            | Some _ ->
                let line = reviewLastFor released entryId LastDiscarded LastDone (Some (LastUndo (UndoDiscarded entryId)))
                setReviewLast (Some line) released, NoOp
            | None ->
                released,
                ShowToastWithAction (reviewDiscardedInBbText, ToastSuccess, { Label = undoToastLabel; Kind = UndoDiscardDuplicate entryId })
        if isReviewCard released entryId then
            let model', cmd = advanceReview released
            model', Cmd.batch [ cmd; afterBookingChange EntriesMoved entryId model' ], toast
        else
            released, afterBookingChange EntriesMoved entryId released, toast

    | ReviewDiscarded (entryId, Error failure) ->
        releaseDeciding entryId model
        |> decisionFailed entryId LastDiscarded (RetryDiscard entryId) (FailureLine.ofFailure "Nicht verworfen" "die Buchung verworfen ist" failure)

    | StartRestoreDiscardedDuplicate entryId ->
        if model.RestoringDuplicates.Contains entryId then
            model, Cmd.none, NoOp
        else
            { model with RestoringDuplicates = model.RestoringDuplicates.Add entryId },
            Cmd.ofMsg (RunRestoreDiscardedDuplicate entryId),
            NoOp

    | RunRestoreDiscardedDuplicate entryId ->
        model, Retry.sending Api.ledger.restoreDiscardedDuplicate entryId (fun result -> DiscardedDuplicateRestored (entryId, result)), NoOp

    // Die Duplikat-Karte steht wieder da; das Neulesen bringt die Wartemarke zurück.
    // Der Toast meldet es auch außerhalb des Durchgehens, wo keine Karte zurückkommt.
    | DiscardedDuplicateRestored (entryId, Ok ()) ->
        let released = { model with RestoringDuplicates = model.RestoringDuplicates.Remove entryId }
        // Am Stand vor der Rückkehr der Karte: sie liest beim Zeigen selbst neu.
        let follow = afterBookingChange EntriesMoved entryId released
        match takeAwait ((=) (AwaitUndo (UndoDiscarded entryId))) released with
        // „Rückgängig“ aus der Zeile (ledger-pz5wv): die Karte steht sichtbar wieder da, kein Toast.
        // Hält eine offene Eingabe die gezeigte Karte fest, kommt sie nicht zurück, und die Zeile sagt, was geschah.
        | Some (_, settled) ->
            let model', cmd = returnToReviewCard entryId settled
            let shown =
                if isReviewCard model' entryId then markReturn (UndoDiscarded entryId) entryId model'
                else setReviewLast (Some (reviewLastFor model' entryId LastUndone LastDone None)) model'
            shown, Cmd.batch [ cmd; follow ], NoOp
        | None ->
            match released.Review with
            | Some _ ->
                let model', cmd = returnToReviewCard entryId released
                model', Cmd.batch [ cmd; follow ], ShowToast (reviewRestoredText, ToastSuccess)
            | None ->
                // Außerhalb des Durchgehens kommt keine Karte zurück: die Liste lädt im Hintergrund nach,
                // damit die Buchung wieder dasteht (ledger-k4n2s Punkt 63).
                released, follow, ShowToast (reviewRestoredText, ToastSuccess)

    | DiscardedDuplicateRestored (entryId, Error failure) ->
        let released = { model with RestoringDuplicates = model.RestoringDuplicates.Remove entryId }
        let undo = UndoDiscarded entryId
        let line = undoFailureLine "die Buchung wiederhergestellt ist" failure
        match takeAwait ((=) (AwaitUndo undo)) released with
        | Some (_, settled) ->
            // Eine Ablehnung kann heißen, dass ein erster Versuch ankam. Die Buchung ist nicht die gezeigte Karte, ihr Stand hier
            // kann alt sein: BB liest sie neu (`update`), dann stimmt die Zeile (`settleReview`).
            let unread =
                match failure with
                | CallRefused _ -> { settled with UnclearSince = settled.UnclearSince |> Map.add entryId settled.BrokenCalls }
                | CallBroken _ -> settled
            decisionFailed entryId LastUndone (RetryUndo undo) line unread
        | None -> released, Cmd.none, failureToast line

    // ledger-xbgv2: „Rückgängig“ am Hinweis „Ersetzt die Gegenbuchung vom …“. Die Rücknahme ändert den Übertrag der
    // Buchung und teilt deshalb die Sperre der Gruppe Kategorie: ein zweiter Tipp oder eine laufende Kategorie schickt
    // nichts, und die Karte bleibt stehen, bis die Antwort kommt (`reviewCardHeld`).
    | StartRevokeCounterpartTakeover entryId ->
        whenRowIdle CategoryLock entryId model (fun () ->
            { model with CategoryRows = model.CategoryRows |> Map.add entryId CategorySending },
            Cmd.ofMsg (RunRevokeCounterpartTakeover entryId),
            NoOp)

    | RunRevokeCounterpartTakeover entryId ->
        model, Retry.sending Api.ledger.revokeCounterpartTakeover entryId (fun result -> CounterpartTakeoverRevoked (entryId, result)), NoOp

    // Auf der Karte liest die Buchung neu und wird zur Duplikat-Karte, ohne Meldung. Im offenen Detail außerhalb des
    // Durchgehens liest es die Buchung neu und bestätigt am Feld „Kategorie“. Sonst meldet die Leiste (am PC der Toast).
    // Die Liste lädt jedes Mal nach, damit die Gegenbuchung wieder dasteht.
    | CounterpartTakeoverRevoked (entryId, Ok ()) ->
        let released = { model with CategoryRows = model.CategoryRows |> Map.remove entryId }
        let follow = afterBookingChange EntriesMoved entryId released
        if isReviewCard released entryId then
            released, follow, NoOp
        elif detailShows released entryId then
            let noted, timer = postDetailNote (counterpartTakeoverRevokedNote entryId) released
            noted, Cmd.batch [ follow; timer ], NoOp
        else
            released, follow, PostFeedback counterpartTakeoverRevokedFeedback

    // Der Grund kommt vom Server und beginnt mit dem Grund selbst; davor steht „Rückgängig nicht möglich“.
    | CounterpartTakeoverRevoked (entryId, Error failure) ->
        let released = { model with CategoryRows = model.CategoryRows |> Map.remove entryId }
        let line = undoFailureLine "die Gegenbuchung zurückgeholt ist" failure
        match detailNoteRoute released entryId, released.Review with
        | NoteAtField, _ ->
            let noted, timer = postDetailNote (commandFailedNote entryId AtCategory line.Title line) released
            noted, timer, NoOp
        | _, Some _ -> decisionFailed entryId LastUndone (RetryRevokeTakeover entryId) line released
        | _, None -> released, Cmd.none, PostFeedback (FailureLine.note line)

    | ReviewShowDetails ->
        match reviewCardOf model with
        | Some card ->
            { model with History = Loading; CategoryPickerFor = None; CategorySuggestions = [] }
            |> editReview (fun r -> { r with DetailShown = true }),
            Cmd.ofMsg (LoadHistory card.Id),
            NoOp
        | None -> model, Cmd.none, NoOp

    // Aufteilen von der Karte (ledger-cyd1t): dasselbe wie „Details“ und danach der Split-Editor, in einem Schritt. Steht
    // das Detail schon (am PC das Panel neben der Karte), öffnet nur der Editor darin. Gesperrt (dieselben Gründe wie im
    // Detail), auf der Duplikat-Karte, bei offener Auswahl oder Eingabe, während ein Aufruf der Gruppe Kategorie oder
    // „Passt“ der Karte läuft, bleibt alles, wie es ist.
    | ReviewOpenSplit ->
        match model.Review, reviewCardOf model with
        | Some review, Some card when
            review.Confirming.IsNone
            && reviewSplitLink (accountOnBudget model.Accounts) card = SplitLinkFree
            && model.CategoryPickerFor.IsNone
            && not (entryInputOpen model)
            && not (rowBusy CategoryLock model card.Id) ->
            // `ReviewShowDetails` meldet immer `NoOp` nach außen; nach außen geht nur das External des Editors.
            let shown, showCmd, _ = if review.DetailShown then model, Cmd.none, NoOp else updateCore ReviewShowDetails model
            let opened, openCmd, external = updateCore (OpenSplitEditor card.Id) shown
            // Nur wenn das Detail erst mit „Aufteilen“ aufging, führt jeder Ausgang des Editors zur Karte (ledger-k7e3s).
            let origin = if review.DetailShown then None else Some card.Id
            if opened.SplitEditor.IsSome then
                opened |> editReview (fun r -> { r with SplitFromCard = origin }), Cmd.batch [ showCmd; openCmd ], external
            else model, Cmd.none, NoOp
        | _ -> model, Cmd.none, NoOp

    | ReviewSwiped (dx, dy) ->
        match reviewCardOf model with
        | Some card when reviewCardKindOf card = NormalCard ->
            match reviewSwipeOf dx dy with
            | SwipeConfirm when reviewCanFinish model card -> updateCore ReviewConfirm model
            // Ohne Ziel steht „Erst Kategorie wählen“ während des Wischs in der Zeile unter dem Knopf (View).
            | SwipeConfirm -> model, Cmd.none, NoOp
            | SwipeSkip -> updateCore ReviewSkip model
            | SwipeNothing -> model, Cmd.none, NoOp
        | _ -> model, Cmd.none, NoOp

    | ReviewKey action ->
        match action with
        | KeyConfirm -> updateCore ReviewConfirm model
        | KeySkip -> updateCore ReviewSkip model
        | KeyOpenCategory -> updateCore ReviewOpenCategory model
        | KeyOpenSplit -> updateCore ReviewOpenSplit model
        | KeyAsk -> updateCore ReviewAsk model
        // Z nimmt die jüngste Aktion mit Rückgängig zurück: den Betrag der Regel, die Kategorie am Feld (samt Vorrang) oder die
        // Zeile (ledger-mf2bg, categorization-gkrpn).
        | KeyUndo when ruleAmountUndoIsLatest model -> updateCore StartUndoRuleAmount model
        | KeyUndo when reviewCardOf model |> Option.exists (fun card -> ruleAmountRunsFor model card.Id) -> model, Cmd.none, NoOp
        | KeyUndo ->
            match model.Review |> Option.bind reviewUndoTarget with
            | Some (UndoAtField _) -> updateCore ReviewUndoField model
            | _ -> updateCore ReviewUndoLast model
        // Esc schließt erst, was über der Karte offen ist, dann die Ansicht.
        | KeyLeave ->
            if model.AskMenu.IsSome then { model with AskMenu = None }, Cmd.none, NoOp
            elif model.CategoryPickerFor.IsSome then
                { model with CategoryPickerFor = None; CategorySuggestions = [] }, Cmd.none, NoOp
            elif model.PayeeEdit.IsSome then updateCore CancelPayeeEdit model
            elif model.MemoEdit.IsSome then updateCore CancelMemoEdit model
            // Der Split-Editor im Detail (ledger-cyd1t): erst seine Auswahl, dann der Editor, das Detail bleibt, außer der
            // Editor kam über „Aufteilen“ auf der Karte (ledger-k7e3s), dann schließt es mit. Während Speichern läuft,
            // schließt `CloseSplitEditor` nicht, und Esc tut nichts.
            elif model.SplitEditor.IsSome then
                match model.SplitEditor with
                | Some editor when editor.Picker <> SplitEditor.NoSplitPicker -> updateCore CloseSplitPicker model
                | _ -> updateCore CloseSplitEditor model
            elif model.Review |> Option.exists (fun r -> r.DetailShown) then updateCore CloseDetail model
            else model, Cmd.none, LeaveReview

    // „Rückgängig“ der Zeile (ledger-pz5wv): nur die letzte Aktion, eine Stufe. Die Karte kommt von der Seite zurück, zu
    // der sie ging; eine offene Eingabe auf der gezeigten Karte hält sie fest, dann geschieht nichts.
    | ReviewUndoLast ->
        match model.Review |> Option.bind (fun r -> r.Last), model.Review |> Option.bind reviewUndoOffered with
        // Eine Bestätigung aus „Details“ in der Zeile (`handOverDetailNote`): dieselbe Rücknahme wie am Feld. Ist ihre
        // Buchung nicht die gezeigte Karte, kommt sie zuerst zurück (außer eine Eingabe auf der Karte hält sie fest).
        | Some { EntryId = entryId; Act = Some (LastFieldUndo kind) }, _ ->
            match detailNoteUndoMsg kind with
            | Some undoMsg when not (entryInputOpen model && not (isReviewCard model entryId)) ->
                let returned, showCmd = returnToReviewCard entryId (setReviewLast None model)
                let sent, cmd, external = updateCore undoMsg returned
                sent, Cmd.batch [ showCmd; cmd ], external
            | _ -> model, Cmd.none, NoOp
        | _, Some undo when not (reviewUndoBlocked undo model) ->
            let cleared = setReviewLast None model
            let awaiting = awaitReview (AwaitUndo undo) cleared
            match undo with
            | UndoSkipped entryId ->
                let returned, cmd = returnToReviewCard entryId cleared
                markReturn undo entryId returned, cmd, NoOp
            // Die Karte kommt sofort zurück; solange die Rücknahme läuft, überspringt das Neulesen sie nicht.
            | UndoConfirmed (entryId, previous) ->
                let returned, showCmd = returnToReviewCard entryId awaiting
                let started, startCmd, external = updateCore (StartUndoReviewMark (entryId, previous)) returned
                markReturn undo entryId started, Cmd.batch [ showCmd; startCmd ], external
            // `StartUndoQuestion` holt die Karte selbst zurück (ledger-v6s7c).
            | UndoQuestionChange question ->
                let started, cmd, external = updateCore (StartUndoQuestion question) awaiting
                markReturn undo question.EntryId started, cmd, external
            // Die Duplikat-Karte kommt mit der Antwort zurück (`DiscardedDuplicateRestored`).
            | UndoDiscarded entryId ->
                updateCore (StartRestoreDiscardedDuplicate entryId) awaiting
            | UndoPayeeChanged (entryId, previous) ->
                updateCore (StartUndoPayee (entryId, previous)) awaiting
        | _ -> model, Cmd.none, NoOp

    // „Erneut“ der Zeile: derselbe Befehl für dieselbe Buchung. Ist sie nicht die gezeigte Karte, kommt sie zuerst zurück
    // (außer eine Eingabe auf der gezeigten Karte hält sie fest).
    | ReviewRetryLast ->
        match model.Review |> Option.bind (fun r -> r.Last) with
        | Some { Act = Some (LastRetry retry) } ->
            let onCard (entryId: Guid) (msg: Msg) (start: Model) =
                if entryInputOpen model && not (isReviewCard model entryId) then
                    model, Cmd.none, NoOp
                else
                    let returned, showCmd = returnToReviewCard entryId start
                    let sent, cmd, external = updateCore msg returned
                    sent, Cmd.batch [ showCmd; cmd ], external
            /// Ist die Entscheidung an der Buchung, wie BB sie jetzt kennt, schon angekommen, sagt es die Zeile (`arrivedLast`).
            let unlessArrived (entryId: Guid) (again: unit -> Model * Cmd<Msg> * ExternalMsg) =
                let known =
                    findEntry model entryId
                    |> Option.orElse (model.Review |> Option.bind (fun r -> r.Snapshots |> Map.tryFind entryId))
                match known, model.Review |> Option.bind (fun r -> r.Last) with
                | Some entry, Some last when (arrivedLast entry last).IsSome -> takeArrivedLast entry model, Cmd.none, NoOp
                | _ -> again ()
            match retry with
            // Steht die Karte noch da, gehen „Passt, weiter“ und „Verwerfen“ selbst weiter, wenn sie schon ankamen.
            | RetryConfirm entryId when isReviewCard model entryId -> updateCore ReviewConfirm model
            | RetryDiscard entryId when isReviewCard model entryId -> updateCore ReviewDiscard model
            | RetryConfirm entryId -> unlessArrived entryId (fun () -> onCard entryId ReviewConfirm model)
            | RetryConfirmNew entryId -> unlessArrived entryId (fun () -> onCard entryId ReviewConfirmNew model)
            | RetryDiscard entryId -> unlessArrived entryId (fun () -> onCard entryId ReviewDiscard model)
            // Die Antwort ging verloren, die Buchung ist inzwischen neu gelesen: geht der Befehl an ihr nicht mehr, sagt die
            // Zeile, ob sein Ziel schon erreicht ist, statt still zu bleiben (Review zu ledger-p2hd0).
            // Bei „Fragen an dich“ ist die Karte dann schon weg, ihr Stand steht in der Sitzung. Geht der Befehl gerade
            // nicht hinaus (offene Eingabe), bleibt die Zeile.
            | RetryQuestion (entryId, command) ->
                let walked =
                    match model.Review with
                    | Some ({ Kind = QuestionWalk } as review) -> review.Snapshots |> Map.tryFind entryId
                    | _ -> None
                match findEntry model entryId |> Option.orElse walked with
                | Some entry when not (questionCommandAllowed model.Users entry command) ->
                    let outcome =
                        if questionReached entry command then LastDone else LastFailed questionChangedReason
                    setReviewLast (Some (reviewLastFor model entryId (LastQuestion command) outcome None)) model, Cmd.none, NoOp
                | _ -> onCard entryId (ReviewQuestion command) model
            | RetryPayee (entryId, payee) when (model.PayeeRows |> Map.tryFind entryId) <> Some PayeeSending ->
                let marked = model |> setReviewLast None |> awaitReview (AwaitPayee (entryId, payee))
                { marked with PayeeRows = marked.PayeeRows |> Map.add entryId PayeeSending },
                Cmd.ofMsg (RunSetPayee (entryId, payee)),
                NoOp
            | RetryPayee _ -> model, Cmd.none, NoOp
            // Am Feld der Karte (ledger-mf2bg): derselbe Befehl, die rote Zeile geht vorher.
            | RetryCategory (entryId, newId) -> onCard entryId (StartSetEntryCategory (entryId, newId)) (setReviewLast None model)
            | RetryTransfer (entryId, account) -> onCard entryId (StartSetEntryTransfer (entryId, account, false)) (setReviewLast None model)
            | RetryFieldUndo kind ->
                match kind, detailNoteUndoMsg kind with
                | (UndoCategory (entryId, _) | UndoTransfer (entryId, _) | UndoSplit (entryId, _)), Some msg ->
                    onCard entryId msg (setReviewLast None model)
                | _ -> model, Cmd.none, NoOp
            | RetryRuleChoice choice -> onCard choice.EntryId (StartRuleChoice choice) (setReviewLast None model)
            | RetryRevokeTakeover entryId ->
                unlessArrived entryId (fun () -> onCard entryId (StartRevokeCounterpartTakeover entryId) (setReviewLast None model))
            | RetryUndo undo ->
                let offered = model |> setReviewLast (model.Review |> Option.bind (fun r -> r.Last) |> Option.map (fun l -> { l with Act = Some (LastUndo undo) }))
                // Ist die Rücknahme gesperrt, bleibt die rote Zeile.
                if reviewUndoBlocked undo model then model, Cmd.none, NoOp else updateCore ReviewUndoLast offered
        | _ -> model, Cmd.none, NoOp

    // „Rückgängig“ an der Bestätigung unter dem Feld der Karte (ledger-mf2bg): dieselbe Rücknahme wie früher im Toast.
    // Die Bestätigung bleibt, bis die Antwort kommt; ein zweiter Tipp sendet nichts (`whenRowIdle`).
    | ReviewUndoField ->
        match model.Review |> Option.bind (fun r -> r.FieldNote) with
        // Kam die Kategorie von der Wahl einer Regel, geht die ganze Wahl zurück.
        | Some note when model.RuleChoices.ContainsKey note.EntryId -> updateCore (StartUndoRuleChoice note.EntryId) model
        | Some note when isReviewCard model note.EntryId ->
            match detailNoteUndoMsg note.Undo with
            | Some msg -> updateCore msg model
            | None -> model, Cmd.none, NoOp
        | _ -> model, Cmd.none, NoOp

    | ReviewFieldFlashEnded stamp ->
        editReview
            (fun r -> { r with FieldNote = r.FieldNote |> Option.map (fun n -> if n.Stamp = stamp then { n with Flashing = false } else n) })
            model,
        Cmd.none,
        NoOp

    | EscapePressed
    | EscapePressedInField ->
        let fromField = (msg = EscapePressedInField)
        // Ein Esc schließt genau eine Stufe: Popover, dann Detail, dann Auswahl. Liegt der
        // Fokus im Popover, behandelt es Esc selbst und das Ereignis erreicht das Dokument
        // nicht; liegt er auf dem Chip, schließt diese Stufe es.
        if model.CaptureQuestion.IsSome then
            updateCore KeepCaptureInput model
        elif model.AskMenu.IsSome then
            { model with AskMenu = None }, Cmd.none, NoOp
        elif model.OpenPopover.IsSome then
            { model with OpenPopover = None }, Cmd.none, NoOp
        elif model.FilterSheetOpen && model.SortSheetOpen then
            // Die Sortierung im Filter-Sheet: Esc führt wie „Zurück“ zu den Filtern (ledger-npqcb).
            { model with SortSheetOpen = false }, Cmd.none, NoOp
        elif model.FilterSheetOpen then
            { model with FilterSheetOpen = false }, Cmd.none, NoOp
        elif model.BatchCategoryPickerOpen then
            { model with BatchCategoryPickerOpen = false }, Cmd.none, NoOp
        elif model.SplitEditor.IsSome then
            // Dieselben Zustände schließt `detailCloseStep` für das × im Kopf; ein neuer Zustand gehört in beide.
            // Erst die Auswahl über dem Editor, dann der Editor selbst (Entwurf verworfen).
            match model.SplitEditor with
            | Some editor when editor.Picker <> SplitEditor.NoSplitPicker -> updateCore CloseSplitPicker model
            | _ -> updateCore CloseSplitEditor model
        elif model.CategoryPickerFor.IsSome then
            { model with CategoryPickerFor = None; CategorySuggestions = [] }, Cmd.none, NoOp
        elif model.AmountEdit.IsSome then
            updateCore CancelAmountEdit model
        elif model.PayeeEdit.IsSome then
            updateCore CancelPayeeEdit model
        elif model.MemoEdit.IsSome then
            updateCore CancelMemoEdit model
        else
            match model.Capture with
            // „Neue Buchung“ im Panel (design-system-gcpws): dieselbe Kette wie im Dialog (`captureEscapeMsg`).
            | Some capture ->
                match captureEscapeFor fromField capture with
                | LeaveField -> model, Cmd.ofMsg BlurFocusedField, NoOp
                | CaptureStep step -> updateCore step model
            | None ->
                // Der Rest folgt der gemeinsamen Regel (`ListKeys.escapeStep`, ADR 0096 Punkt 2): erst das Detail,
                // die Auswahl bleibt, dann die Auswahl.
                match ListKeys.escapeStep model.DetailFor.IsSome (model.SelectionMode || hasSelection model) with
                | ListKeys.ClosePanel -> closeDetail model, Cmd.none, NoOp
                | ListKeys.ClearSelection -> updateCore ClearSelection model
                | _ -> model, Cmd.none, NoOp

/// Wo „Neue Buchung“ bei dieser Nachricht steht (ledger-s1weh, ledger-p2pgd). Davon hängt ab, ob nach dem Anlegen die
/// neue Buchung und nach dem Schließen die gewählte ins Panel kommt und wo ein Fehler des Servers steht.
let captureShownAt (place: Capture.CapturePlace) (model: Model) : Model =
    match model.Capture with
    | Some capture when capture.Place <> place -> { model with Capture = Some { capture with Place = place } }
    | _ -> model

/// Eine beginnende Auswahl (von leer auf nicht leer) schließt ein offenes Panel oder Sheet
/// (ADR 0053 Punkt 4, ledger-w4vte). Der Vergleich von Zustand vor und nach dem Schritt
/// deckt jeden Weg ab: Kästchen, Umschalt-Klick, Leertaste, Kopfzeile, "Alle" und das lange
/// Drücken am Handy.
let update (msg: Msg) (model: Model) : Model * Cmd<Msg> * ExternalMsg =
    // Ein Klick auf eine Zeile wird zuerst zu dem, was er im aktuellen Modell tut (ledger-dxxj7): die Haken unten
    // (gelöschte Zeile am Platz, überholter Sprung der Route) sehen dann `OpenDetail`, den Schließschritt oder die
    // Strg- und Umschalt-Auswahl wie vorher.
    let msg =
        match msg with
        | EntryRowClicked (entry, keys) -> rowClickFor model entry keys
        | other -> other
    // Die Zeile am Platz einer gelöschten Buchung bleibt bis zur nächsten Aktion (ledger-k68sd).
    let model = if model.DeletedRow.IsSome && endsDeletedRow msg then { model with DeletedRow = None } else model
    let model', cmd, external = updateCore msg model
    // Brach eine Sammelaktion ab, kann sie angekommen sein (ledger-v8ejy). Auch nach jeder weiteren Antwort liest BB neu, was noch
    // unklar ist: „ohne Änderung“ heißt dann, dass der erste Versuch ankam. Nennt sie keine Buchung, sagt es nur die Liste.
    let model', cmd =
        match batchAnswerOf msg with
        | Some (categories, AnswerLost) ->
            let noted = noteBrokenBatch external model'
            noted, Cmd.batch [ cmd; afterBrokenBatch categories noted ]
        | Some (categories, _) when model'.BatchUnclearSince.IsSome ->
            // Diese Antwort meldet sich selbst. Scheitert das Lesen danach, darf die alte gelbe Meldung sie nicht ersetzen.
            { model' with UnclearFeedback = model'.UnclearFeedback |> Option.filter (fun unclear -> unclear.EntryId.IsSome) },
            Cmd.batch [ cmd; afterBrokenBatch categories model' ]
        | Some _ -> model', Cmd.batch [ cmd; rereadUnclear model' ]
        | None -> model', cmd
    // Brach ein Einzelbefehl ab, kann seine Änderung angekommen sein: BB merkt es und liest neu (ledger-y73w7).
    // Jede weitere Antwort zu einer Buchung mit unklarem Stand liest sie ebenso: „unverändert“ heißt dann, dass der erste
    // Versuch ankam, und ein laufendes Lesen gilt nicht mehr, wenn die Antwort die Buchung geändert hat. Zur Rückfrage bei
    // „Fragen an dich“ nicht: dort räumt `settleQuestionWalk` auf.
    let model', cmd =
        match entryAnswerOf model msg with
        | Some (entryId, change, AnswerLost) ->
            let noted = noteBrokenCall entryId external model'
            noted,
            Cmd.batch [ cmd; (match change with Some change -> afterBrokenCall change entryId noted | None -> Cmd.none) ]
        | Some (entryId, Some change, AnswerUnchanged) when model'.UnclearSince.ContainsKey entryId ->
            model', Cmd.batch [ cmd; afterBrokenCall change entryId model' ]
        | Some (entryId, change, _) when model'.UnclearSince.ContainsKey entryId && (change.IsSome || not (isQuestionWalk model')) ->
            model', Cmd.batch [ cmd; rereadEntry entryId model' ]
        | _ -> model', cmd
    let model', cmd =
        let settled, settledCmd = settleQuestionWalk msg model'
        settled, Cmd.batch [ cmd; settledCmd ]
    // Hat eine Nachricht Trefferzahl, Summe oder die Zähler der Rückfragen lokal fortgeschrieben, ist jede vorher gestartete
    // Summenabfrage veraltet (ledger-mmh7k, Muster `CategoriesGeneration`). Die Antwort selbst zählt nicht. Ist eine Abfrage noch
    // offen, startet sie neu: sie lief gerade für Anteile, die lokal fehlen, und ihre Antwort gilt sonst nie.
    // Endet ein Befehl zu Rückfrage oder Prüfvermerk, gilt dasselbe: eine Antwort während seines Laufs zählte nicht (`countedCommandRunning`).
    let model', cmd =
        match msg with
        | TotalsRefreshed _ -> model', cmd
        | _ when model'.TotalCount <> model.TotalCount
                 || model'.TotalAmount <> model.TotalAmount
                 || model'.QuestionCounts <> model.QuestionCounts
                 || model'.NeedsReviewCount <> model.NeedsReviewCount
                 || (model'.TotalsPending && countedCommandRunning model && not (countedCommandRunning model')) ->
            let staled = { model' with TotalsGeneration = model'.TotalsGeneration + 1 }
            staled, (if staled.TotalsPending then Cmd.batch [ cmd; Cmd.ofMsg RunRefreshTotals ] else cmd)
        | _ -> model', cmd
    // Der Stand gewählter Buchungen für den Fall, dass das Nachladen sie aus dem Fenster schiebt (ledger-fp4wn).
    // Nur wenn sich Auswahl oder Zeilen geändert haben, sonst bleibt `PickedRows` ohnehin gleich.
    let model' =
        if model'.Selection = model.Selection && LanguagePrimitives.PhysicalEquality model'.Entries model.Entries then model'
        else rememberPickedRows model'
    // Das Durchgehen hält seine Karte in `DetailFor`. Hat ein Schritt im Detail sie geschlossen (etwa
    // „Buchung löschen“), steht die Karte wieder da; das Neulesen überspringt sie, wenn sie weg ist.
    // `showReviewCardAt` zeigt danach eine Karte oder die Endansicht (eine Buchung ohne Stand überspringt
    // es), der Haken greift also nur einmal und nicht bei jeder weiteren Nachricht.
    let model', cmd =
        match model'.Review, reviewQueueOf model' with
        | Some review, Some ids when review.Index < List.length ids && (reviewCardOf model').IsNone ->
            let shown, showCmd = showReviewCardAt review.Index model'
            shown, Cmd.batch [ cmd; showCmd ]
        | _ -> model', cmd
    let model' =
        match model'.Review, reviewCardOf model' with
        | Some { Kind = QuestionWalk; SeenQuestions = seen }, Some { OpenQuestion = Some question } when not (seen.Contains question.QuestionId) ->
            editReview (fun r -> { r with SeenQuestions = seen.Add question.QuestionId }) model'
        | _ -> model'
    // Trägt dieselbe Karte nach dem Schritt einen anderen Payee (geändert, zurückgenommen, neu gelesen, Übertrag), gelten die
    // Vorschläge zum alten nicht mehr (ledger-k479r).
    let model', cmd =
        match reviewCardOf model, reviewCardOf model' with
        | Some before, Some shown when before.Id = shown.Id && before.Payee <> shown.Payee ->
            editReview (fun r -> { r with Suggestions = [] }) model', Cmd.batch [ cmd; loadReviewSuggestions shown ]
        | _ -> model', cmd
    let selectionBegan = not (hasSelection model) && hasSelection model'
    // Am PC (Panel, kein Handy-Modus) zeigt das Panel die Auswahl (ledger-cnaz3, ADR 0087 Punkt 17): bei genau einer
    // gewählten Buchung ihr Detail, ab zwei die Zusammenfassung (das Detail schließt). Nur wenn sich die Auswahl
    // geändert hat, sonst könnte Esc das Detail einer gewählten Buchung nie schließen. Mit Sheet bleibt ADR 0053
    // Punkt 2: eine beginnende Auswahl schließt das Detail.
    // Mit angefangener „Neue Buchung“ bleibt das Formular stehen, Ankreuzen ist kein Wunsch nach dem Detail
    // (ledger-p2pgd); schließt Roman es danach im Kassenbuch (✕, „Abbrechen“, Esc), kommt das Detail der einen gewählten
    // Buchung. Nicht nach dem Anlegen, da kommt die neue Buchung, und nicht beim Schließen auf der Übersicht.
    let captureClosed =
        match msg with
        | CloseCapture
        | EscapePressed
        | EscapePressedInField ->
            model.Capture |> Option.exists (fun c -> c.Place = Capture.InLedger) && model'.Capture.IsNone
        | _ -> false
    let model', cmd =
        if model'.DetailForm = DetailPanel && not model'.SelectionMode then
            if model'.Selection = model.Selection && not captureClosed then model', cmd
            else
                match singleSelectedEntry model' with
                | Some _ when captureStarted model' -> model', cmd
                | Some entry when model'.DetailFor |> Option.forall (fun d -> d.Id <> entry.Id) ->
                    let shown, loadCmd = showDetail entry model'
                    shown, Cmd.batch [ cmd; loadCmd ]
                | Some _ -> model', cmd
                | None when model'.DetailFor.IsSome && (selectionTotals model').Count >= 2 -> closeDetail model', cmd
                | None -> model', cmd
        elif model'.DetailFor.IsSome && selectionBegan then closeDetail model', cmd
        else model', cmd
    // Detail und Formular teilen sich Panel und Sheet: öffnet eine Buchung, schließt ein Formular ohne Eingabe. Ein
    // angefangenes schließt hier nie still (ledger-p2pgd), und die Karte des Durchgehens (auch in `DetailFor`) zählt nicht.
    let model' =
        let idOf (m: Model) = m.DetailFor |> Option.map (fun d -> d.Id)
        if model'.Capture.IsSome && model'.DetailFor.IsSome && idOf model' <> idOf model
           && model'.Review.IsNone && not (captureStarted model') then
            { model' with Capture = None }
        else
            model'
    // Eine neuere Eingabe überholt den Sprung: die späte Antwort der Route darf sie nicht überschreiben.
    let routeOvertaken =
        match msg with
        | SelectFilter _
        | PresetFilter _
        | OpenDetail _
        | OpenFocusedDetail -> true
        // Ein neues Formular überholt den Sprung zur gerade angelegten Buchung, sonst käme die Frage mitten im Tippen.
        | OpenCapture
        | OpenCaptureUnfiltered -> model.Capture.IsNone
        | _ -> selectionBegan
    let model' = if routeOvertaken then { model' with PendingRouteEntry = None } else model'
    // Die Frage zur angefangenen Buchung endet mit dem Formular und mit dem Sprung, zu dem sie gehört.
    let model' =
        match model'.CaptureQuestion with
        | Some (DetailFromRoute entry) when model'.PendingRouteEntry <> Some entry.Id -> { model' with CaptureQuestion = None }
        | Some (DetailFromList _) when model'.PendingRouteEntry.IsSome -> { model' with CaptureQuestion = None }
        | Some _ when model'.Capture.IsNone -> { model' with CaptureQuestion = None }
        | _ -> model'
    // Der Picker der Auswahl gehört zur Auswahl: endet sie (Aufheben, Esc, Konto- oder
    // Filterwechsel), endet er mit ihr (ledger-w29y6), ebenso, wenn sie nur noch Buchungen außerhalb des Budgets meint:
    // der Knopf ist dann gesperrt (ledger-hhgab).
    let model' =
        if model'.BatchCategoryPickerOpen
           && (not (hasSelection model') || (selectionCategoryDisabledReason model').IsSome) then
            { model' with BatchCategoryPickerOpen = false }
        else
            model'
    // Die Auswahl „Fragen“ gehört zu ihrer Buchung bzw. zur Auswahl (ledger-p2hd0): endet oder wechselt sie, endet die
    // Auswahl der Nutzer mit ihr. Mit dieser Nachricht erst geöffnet, bleibt sie.
    let model' =
        let idOf (m: Model) = m.DetailFor |> Option.map (fun d -> d.Id)
        let sameEntry = (idOf model').IsSome && (idOf model' = idOf model || model.AskMenu <> model'.AskMenu)
        let detailShown = model'.Review |> Option.map (fun r -> r.DetailShown)
        let stays =
            match model'.AskMenu with
            | None -> true
            | Some AskMenuInSelection -> hasSelection model'
            | Some AskMenuInDetail -> sameEntry && detailShown <> Some false
            | Some AskMenuOnCard -> sameEntry && detailShown = Some false
        if stays then model' else { model' with AskMenu = None }
    // Der Split-Editor gehört ebenfalls zur Buchung im offenen Detail; ohne sie ist der Entwurf verworfen.
    let model' =
        match model'.SplitEditor with
        | Some editor when not (model'.DetailFor |> Option.exists (fun d -> d.Id = editor.EntryId)) ->
            { model' with SplitEditor = None }
        | _ -> model'
    // Die Herkunft „Aufteilen auf der Karte“ (ledger-k7e3s) endet mit dem Editor, dem Detail oder der Karte.
    // Diese Regel ist die maßgebliche Stelle; das Löschen in `closeReviewDetail` ist nur eine Abkürzung.
    let model' =
        match model'.Review with
        | Some ({ SplitFromCard = Some entryId } as review)
            when not review.DetailShown
                 || not (model'.SplitEditor |> Option.exists (fun e -> e.EntryId = entryId))
                 || not (isReviewCard model' entryId) ->
            { model' with Review = Some { review with SplitFromCard = None } }
        | _ -> model'
    // Picker und Karte gehören zur Buchung im offenen Detail: schließt das Detail oder wechselt
    // es auf eine andere Buchung (Klick, Pfeiltaste, Esc, Kontowechsel), enden beide.
    // Die Angebote zu den Regeln gehören zu ihrer Buchung und deren Kategorie (ledger-hg5m5), ebenso die Wahl einer Regel.
    let model' = settleRuleChoices model'
    let model' =
        match model'.RuleOffer with
        | Some offer when not (ruleOfferStays model' offer) -> { model' with RuleOffer = None }
        | _ -> model'
    // Detail schließt mit offener Bestätigung (ledger-p5y9s): mit „Rückgängig“ wandert sie in die Leiste, im Durchgehen in
    // die Zeile unter „Passt, weiter“. Hat der Schritt dort selbst eine Zeile geschrieben (Später, Passt), ist er die neue
    // Aktion: die Bestätigung endet still.
    let lastStampOf (m: Model) = m.Review |> Option.map (fun r -> r.LastStamp)
    let model' =
        match model'.DetailNote with
        | Some note when lastStampOf model' <> lastStampOf model && not (detailShows model' note.EntryId) ->
            { model' with DetailNote = None }
        | _ -> model'
    let model', external = handOverDetailNote (model', external)
    // Die gelbe Meldung in Leiste oder Toast geht mit dem Hinweis an der Buchung, nach einer Sammelaktion mit der Liste.
    let model', external =
        match model'.UnclearFeedback with
        | Some unclear when
            (match unclear.EntryId with
             | Some entryId -> not (model'.UnclearSince.ContainsKey entryId)
             | None -> model'.BatchUnclearSince.IsNone) ->
            { model' with UnclearFeedback = None },
            (match external with
             | NoOp -> WithdrawFeedback (unclear.Note, unclear.Instead)
             | other -> other)
        | _ -> model', external
    let detailId = model'.DetailFor |> Option.map (fun d -> d.Id)
    let pickerStays = model'.CategoryPickerFor.IsNone || model'.CategoryPickerFor = detailId
    let cardStays = model'.CategoryCard |> Option.forall (fun c -> Some c.EntryId = detailId)
    if pickerStays && cardStays then
        model', cmd, external
    else
        { model' with
            CategoryPickerFor = (if pickerStays then model'.CategoryPickerFor else None)
            CategorySuggestions = (if pickerStays then model'.CategorySuggestions else [])
            CategoryCard = (if cardStays then model'.CategoryCard else None) },
        cmd,
        external
