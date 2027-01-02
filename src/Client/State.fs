module State

open System
open Elmish
open Client
open Shared.Domain
open Types
open Feliz.Router

// ============================================
// Model - Composed from child component models
// ============================================

/// Ein Sprung der Verzahnung von Budget, Steckbriefen und Kassenbuch (factsheets-zpdet): von `Origin` nach `Target`.
/// Auf `Target` steht ein Zurück-Knopf mit dem Namen von `Origin`. Verlässt der Sprung das Budget, hält `BudgetSpot`
/// dessen Stand (Monat, Kategorie, Tab), der Rückweg stellt ihn wieder her.
type Jump = { Origin: Page; Target: Page; BudgetSpot: Components.Budget.Inspector.ReturnSpot option }

/// Ein angekündigter Seitenwechsel der App: `Replaces` ersetzt den Eintrag im Browser-Verlauf, sonst kommt einer dazu.
type AnnouncedPage = { Page: Page; Replaces: bool }

/// Was die App über den Browser-Verlauf weiß (factsheets-rrdhb): die Seiten vor und hinter dem aktuellen Eintrag, die
/// nächste vorn. Der Browser meldet nur die neue URL, nicht ob es zurück oder vorwärts ging. Ist die Stelle nicht
/// eindeutig, sind beide Listen leer: „nichts bekannt“.
type HistoryTrail = {
    Before: Page list
    After: Page list
    /// Von `NavigateTo` angekündigt; ein Wechsel ohne Ankündigung kommt vom Browser.
    Announced: AnnouncedPage option
}

let unknownTrail: HistoryTrail = { Before = []; After = []; Announced = None }

/// Die Verzahnung der Orte (factsheets-zpdet): der Stapel der Sprünge (der oberste vorn) und das Lesemodell der
/// Steckbriefe für die Zeile im Kategorie-Detail des Budgets, gelesen beim Betreten der Budget-Seite.
type Linking = {
    Jumps: Jump list
    Trail: HistoryTrail
    Factsheets: RemoteData<Shared.Factsheets.FactsheetOverview>
    /// Der Berliner Kalendertag des letzten Lesens: für den kurzen Termin der Zeile.
    FactsheetsToday: DateTime
    /// Die Nummer des jüngsten Lesens; eine Antwort mit anderer Nummer ist überholt.
    FactsheetsVersion: int
}

let noLinking: Linking = { Jumps = []; Trail = unknownTrail; Factsheets = NotAsked; FactsheetsToday = DateTime.MinValue; FactsheetsVersion = 0 }

type Model = {
    // Navigation
    CurrentPage: Page

    // Der eine Meldungsplatz (Regel R3, ADR 0098, design-system-gkded): unter 1024 px die Leiste, ab 1024 px der Toast.
    Feedback: FeedbackMessage option

    // Aktualisierung der installierten PWA (infrastructure-bnbdc, ADR 0057)
    Pwa: Pwa.PwaState

    // Child component models
    Settings: Components.Settings.Types.Model
    /// Das Sheet „Abrufen“ (banking-import-d0fey).
    Fetch: Components.Fetch.Types.Model
    Rules: Components.Rules.Types.Model
    Ledger: Components.Ledger.Types.Model
    Budget: Components.Budget.Types.Model

    // Die Übersicht samt Konten der Seitenleiste (design-system-k6kfw).
    Overview: Components.Overview.Types.Model

    // Die Reports (budgeting-jjy6p).
    Reports: Components.Reports.Types.Model
    // Der Report „Vermögen“ (ledger-xk67j).
    Wealth: Components.Reports.WealthTypes.Model
    // Der Report „Ausgabenentwicklung“ (budgeting-s0shb).
    Trend: Components.Reports.TrendTypes.Model

    // Die Steckbriefe (factsheets-rxszj).
    Factsheets: Components.Factsheets.Types.Model

    // Wohin „Zurück“ aus den Einstellungen führt: die zuletzt offene Seite davor (design-system-k6kfw).
    SettingsReturn: Page

    // Sprünge zwischen Budget, Steckbriefen und Kassenbuch samt Zeile im Kategorie-Detail (factsheets-zpdet).
    Linking: Linking

    // Der Budgetstatus des laufenden Monats für Buddys Gesicht (design-system-de2yr).
    BudgetFace: BudgetFace.Model
}

// ============================================
// Messages - Composed from child component messages
// ============================================

type Msg =
    // Navigation
    | NavigateTo of Page        // Triggers URL change (does NOT directly change state)
    | UrlChanged of string list // Handles URL changes from router or initial load

    // PWA kommt in den Vordergrund (ADR 0014, Frische-Kriterium): Kassenbuch, Übersicht und Budget laden still nach,
    // wenn ihr Stand alt ist (ledger-etfe2). `today` ist der Berliner Kalendertag.
    | VisibilityChanged of now: DateTime * today: DateTime

    /// Tipp auf eine Nachricht bei offener App (ledger-fkbqw): der Service Worker nennt die Route, etwa `#/fragen`.
    /// Ist auf der gezeigten Seite eine Eingabe offen, wechselt erst „Ansehen“ an der Meldung (`LeaveInputTo`, ledger-qbt3r).
    | NotificationTapped of route: string
    /// „Ansehen“ an der Meldung „Seite nicht gewechselt“, „Neu laden“ an „Durchgehen nicht neu geladen“: verwirft die offene
    /// Eingabe und wechselt; ist das Ziel die gezeigte Seite, lädt sie neu.
    | LeaveInputTo of Page

    // Installierte PWA übernimmt einen neuen Deploy (infrastructure-bnbdc, ADR 0057).
    // Die PWA kam in den Vordergrund; Parameter: `Date.now()` in ms.
    | PwaForegrounded of nowMs: int64
    // `onNeedRefresh` von `registerSW`: ein neuer Service Worker wartet.
    | PwaUpdateWaiting
    // Klick auf "Neu laden" oder sofortiges Neuladen: den wartenden Worker freigeben.
    | PwaApplyUpdate

    // Buddys Flug nach einem Deploy (design-system-bf7ry): die Version des Servers ist gelesen.
    | DeployFlightChecked of DeployFlight.Check

    // Rückmeldung (design-system-gkded). Die Seiten melden weiter per Toast-Text, die Wurzel setzt den Platz.
    | ShowToast of string * ToastType
    | ShowToastWithAction of string * ToastType * ToastAction  // mit Schaltfläche (ledger-th36h)
    /// Eine Meldung mit getrennter Aktion und Detail (ohne `FeedbackSlot.splitText`).
    | ShowFeedback of FeedbackMessage
    /// Nimmt die Meldung einer Seite wieder weg, wenn sie noch dasteht, oder ersetzt sie durch `instead` (ledger-y73w7).
    | WithdrawFeedback of FeedbackNote * instead: FeedbackNote option
    /// Klick auf die Aktion der Meldung mit dieser Id: nur die aktuelle leert den Platz und führt die Aktion aus.
    | FeedbackActClicked of Guid
    // Toast am PC, zweistufiger Abgang: StartDismissToast markiert den Abgang, ToastExited blendet ihn aus.
    | StartDismissToast of Guid
    | ToastExited of Guid

    // Child component messages
    | SettingsMsg of Components.Settings.Types.Msg
    | FetchMsg of Components.Fetch.Types.Msg
    | RulesMsg of Components.Rules.Types.Msg
    | LedgerMsg of Components.Ledger.Types.Msg
    | BudgetMsg of Components.Budget.Types.Msg
    | OverviewMsg of Components.Overview.Types.Msg
    | ReportsMsg of Components.Reports.Types.Msg
    | WealthMsg of Components.Reports.WealthTypes.Msg
    | TrendMsg of Components.Reports.TrendTypes.Msg
    | FactsheetsMsg of Components.Factsheets.Types.Msg
    | BudgetFaceMsg of BudgetFace.Msg

    // Übergänge aus Übersicht und Seitenleiste (design-system-k6kfw)
    /// Konto aus Seitenleiste oder Übersicht: das Kassenbuch öffnet mit diesem Konto.
    | OpenLedgerAccount of Components.Ledger.Types.AccountFilter
    /// „Überzogen“ im Monat der Übersicht: das Budget öffnet mit dem Filter Überzogen.
    | OpenBudgetOverdrawn
    /// „Abrufen“ im Kopf der Übersicht: das Sheet „Abrufen“ öffnet und startet, wenn keine Sitzung läuft.
    | FetchFromBank
    /// Ein Eintrag aus „Zu tun“ der Übersicht (ledger-s1weh): das Ziel öffnen, vorbereitet.
    | OpenOverviewTodo of Components.Overview.Types.TodoTarget
    /// „+ Buchung“ auf der Übersicht: das Erfassen aus dem Kassenbuch öffnen, die Übersicht bleibt stehen.
    | CaptureFromOverview
    /// Eine Zeile im Block „Angepinnt“ (budgeting-w9yt4): die Kategorie im Budget des laufenden Monats, Tab Geld.
    | OpenPinnedCategory of System.Guid
    /// Der Pin-Knopf im Kategorie-Detail (budgeting-w9yt4): anpinnen oder lösen. Ohne Meldung: der Knopf zeigt den
    /// neuen Stand selbst (budgeting-p3sk0, ADR 0098).
    | TogglePinFromInspector of categoryId: System.Guid

    // Verzahnung (factsheets-zpdet)
    /// Ein Tipp in der Navigation (Seitenleiste, Leiste unten, Marke, Zahnrad): leert den Stapel der Sprünge, dann
    /// `NavigateTo`.
    | NavigateFromMenu of Page
    /// Ein Konto in der Seitenleiste: leert den Stapel der Sprünge wie die Orte, dann `OpenLedgerAccount`.
    | OpenLedgerAccountFromMenu of Components.Ledger.Types.AccountFilter
    /// Die Zeile zum Steckbrief im Kategorie-Detail des Budgets: zur Seite Steckbriefe mit diesem Ziel.
    | JumpFromInspector of Components.Factsheets.Types.EntryTarget
    /// Der Zurück-Knopf nach einem Sprung: auf die Seite, die er nennt. Liegt sie im Browser-Verlauf direkt davor, ist das
    /// ein Schritt zurück wie Geste und Browser-Zurück, sonst ein neuer Eintrag.
    | JumpBack
    /// Das Lesemodell der Steckbriefe für die Zeile im Kategorie-Detail lesen, mit dem Berliner Tag.
    | LoadInspectorFactsheets of today: DateTime
    | InspectorFactsheetsLoaded of version: int * Result<Shared.Factsheets.FactsheetOverview, string>

// ============================================
// Helper Functions
// ============================================

/// Auto-dismiss delay before a toast starts its soft exit, in ms.
[<Literal>]
let autoDismissAfterMs = 5000

/// Schedule a message after a delay. Used for both the auto-dismiss trigger and
/// the post-exit-animation removal. `Cmd.OfAsync.perform` is acceptable here: the
/// inner async only sleeps and cannot fail, so there is no error case to lose
/// (the usual `perform`-swallows-exceptions caveat does not apply).
let private delayed (ms: int) (msg: Msg) : Cmd<Msg> =
    Cmd.OfAsync.perform (fun () -> async { do! Async.Sleep ms }) () (fun _ -> msg)

/// Übersetzt die Beschreibung einer Toast-Aktion in die Nachricht des Bausteins, der
/// sie ausführt. Rein, damit "Rückgängig" ohne Proxy testbar ist.
let toastActionMsg (kind: ToastActionKind) : Msg =
    match kind with
    | UndoReviewMark (entryId, previous) ->
        LedgerMsg (Components.Ledger.Types.StartUndoReviewMark (entryId, previous))
    | UndoReviewMarkBatch items ->
        LedgerMsg (Components.Ledger.Types.StartUndoReviewMarkBatch items)
    | UndoCategory (entryId, previous) ->
        LedgerMsg (Components.Ledger.Types.StartUndoCategory (entryId, previous))
    | UndoTransfer (entryId, account) ->
        LedgerMsg (Components.Ledger.Types.StartSetEntryTransfer (entryId, account, true))
    | UndoSplit (entryId, restore) ->
        LedgerMsg (Components.Ledger.Types.StartUndoSplit (entryId, restore))
    | UndoQuestion undo ->
        LedgerMsg (Components.Ledger.Types.StartUndoQuestion undo)
    | UndoMemo (entryId, previous) ->
        LedgerMsg (Components.Ledger.Types.StartUndoMemo (entryId, previous))
    | UndoAmount (entryId, previous) ->
        LedgerMsg (Components.Ledger.Types.StartUndoAmount (entryId, previous))
    | UndoPayee (entryId, previous) ->
        LedgerMsg (Components.Ledger.Types.StartUndoPayee (entryId, previous))
    | UndoCapturedBooking entryId ->
        LedgerMsg (Components.Ledger.Types.StartDiscardCaptured entryId)
    | UndoDeleteEntry entryId ->
        LedgerMsg (Components.Ledger.Types.StartRestoreDeletedEntry entryId)
    | ReloadForUpdate -> PwaApplyUpdate
    | UndoCategoryBatch changes ->
        LedgerMsg (Components.Ledger.Types.StartUndoCategoryBatch changes)
    | UndoQuestionBatch items ->
        LedgerMsg (Components.Ledger.Types.StartUndoQuestionBatch items)
    | UndoDiscardDuplicate entryId ->
        LedgerMsg (Components.Ledger.Types.StartRestoreDiscardedDuplicate entryId)
    | RetryLoadMoreEntries -> LedgerMsg Components.Ledger.Types.LoadMoreEntries
    | RetryRefreshEntries -> LedgerMsg Components.Ledger.Types.RefreshEntries
    | ShowFetchResult -> FetchMsg Components.Fetch.Types.ResultShown
    | LeaveInputFor page -> LeaveInputTo page

/// Wird der PWA-Hinweis aus dem Platz genommen (ersetzt, Seitenwechsel, ✕ am PC, Klick), steht er wieder nicht da:
/// das nächste saubere Zurückholen kann ihn (oder das Neuladen) erneut auslösen (`Pwa.decide`).
let private noticeClosed (model: Model) : Model =
    match model.Feedback with
    | Some message when FeedbackSlot.isUpdateNotice message -> { model with Pwa = { model.Pwa with NoticeShown = false } }
    | _ -> model

/// Setzt eine Meldung in den einen Platz (`FeedbackSlot.post`): sie ersetzt die alte oder fasst gleiche Wische
/// zusammen. Der Toast am PC geht nach 5 s über denselben Weg wie ✕, außer beim PWA-Hinweis.
let private postFeedback (incoming: FeedbackMessage) (model: Model) : Model * Cmd<Msg> =
    let posted = FeedbackSlot.post model.Feedback incoming
    { noticeClosed model with Feedback = Some posted },
    (if FeedbackSlot.autoDismisses posted then delayed autoDismissAfterMs (StartDismissToast posted.Id) else Cmd.none)

let private addToast (message: string) (toastType: ToastType) (action: ToastAction option) (model: Model) : Model * Cmd<Msg> =
    postFeedback (FeedbackSlot.ofToast (Guid.NewGuid()) message toastType action) model

// ============================================
// Seiten-Ladekommandos
// ============================================

/// Muss der Start der App die Konten der Seitenleiste eigens laden? Nicht auf Übersicht und Kassenbuch: die laden
/// sie beim Betreten selbst.
let initialLoadsSidebarAccounts (initialPage: Page) : bool =
    not (initialPage = Overview || isLedgerPage initialPage)

/// Muss der Start der App die Zahl an der Übersicht in Rail und Seitenleiste eigens laden (ledger-s1weh)? Auf jeder
/// Seite außer der Übersicht: die lädt sie beim Betreten selbst mit.
let initialLoadsOverviewCount (initialPage: Page) : bool =
    initialPage <> Overview

/// Die Ladekommandos einer Seite. Eine Stelle, zwei Aufrufer: `init` beim
/// Direktaufruf (Deep-Link, F5) und `UrlChanged` beim Navigieren. Frueher stand
/// dieser `match` nur im `else`-Zweig von `UrlChanged`; weil `init` die Seite aus
/// der URL schon in `CurrentPage` schreibt und danach `UrlChanged` fuer genau
/// dieselbe Seite schickte, lief der Gleichheits-Guard sofort ins `Cmd.none` und
/// ein Direktaufruf lud nichts (Kassenbuch und Rules waren betroffen).
let rec pageLoadCmd (page: Page) : Cmd<Msg> =
    // Für die Rückfragen: scheiterte das Lesen beim Start der App, holt der nächste Besuch die Nutzer nach (ledger-p2hd0).
    let ensureUsers = Cmd.map SettingsMsg (Cmd.ofMsg (Components.Settings.Types.UsersMsg Components.Settings.Users.EnsureLoaded))
    // Für die Karte in den Einstellungen und die Zeile „Jeden Monat erwarten“ im Detail einer Buchung (budgeting-sctz7).
    let loadExpectedIncomes =
        Cmd.map SettingsMsg (Cmd.ofMsg (Components.Settings.Types.ExpectedIncomesMsg Components.Settings.ExpectedIncomes.Load))
    match page with
    | Overview ->
        // Monat, neueste Buchungen, Konten und Stände; „heute“ geht als Parameter in die reine Rechnung. Dazu der
        // Bankvergleich für die Hinweise unter den Konten (ledger-t0na2).
        Cmd.batch [
            Cmd.map OverviewMsg (Cmd.ofMsg (Components.Overview.Types.Entered (Components.Overview.State.berlinToday ())))
            Cmd.map LedgerMsg (Cmd.ofMsg Components.Ledger.Types.LoadBankComparison)
            ensureUsers
        ]
    | LedgerRules ->
        Cmd.batch [
            Cmd.map RulesMsg (Cmd.ofMsg Components.Rules.Types.RulesEntered)
            Cmd.map RulesMsg (Cmd.ofMsg Components.Rules.Types.LoadCategories)
        ]
    | Settings ->
        Cmd.batch [
            Cmd.map SettingsMsg (Cmd.ofMsg Components.Settings.Types.LoadSettings)
            // Die Karte „Personen“ liest nur, wenn die Einstellungen offen sind, nicht beim Start der App (factsheets-pqk6h).
            Cmd.map SettingsMsg (Cmd.ofMsg (Components.Settings.Types.PersonsMsg Components.Settings.Persons.Load))
            // Namen, die ein anderes Gerät geändert hat (infrastructure-hndrc). Beim Start der App läuft das Lesen schon.
            Cmd.map SettingsMsg (Cmd.ofMsg (Components.Settings.Types.UsersMsg Components.Settings.Users.Load))
            // Die Karte „Nachrichten an <Name>“ liest nur mit offenen Einstellungen (ledger-g47hp).
            Cmd.map SettingsMsg (Cmd.ofMsg (Components.Settings.Types.NotificationsMsg Components.Settings.Notifications.Load))
            loadExpectedIncomes
        ]
    | Styleguide ->
        // Presentational gallery — no data to load.
        Cmd.none
    | Ledger ->
        // Konten (die den Standard vorauswaehlen und damit die Buchungen
        // nachziehen). Einen Spiegel-Lauf stößt die Seite nicht an (ynab-sync-km6rx).
        Cmd.batch [
            Cmd.map LedgerMsg (Cmd.ofMsg Components.Ledger.Types.LoadAccounts)
            Cmd.map LedgerMsg (Cmd.ofMsg Components.Ledger.Types.LoadBalances)
            // Für die Kategorienauswahl der Filterleiste (ledger-j8xq4): derselbe
            // Proxy-Aufruf wie `Rules`s `LoadCategories`, deshalb auch hier im
            // Haupt-`State.fs` abgefangen, nicht hinter dem Ledger-Proxy.
            Cmd.map LedgerMsg (Cmd.ofMsg Components.Ledger.Types.LoadCategories)
            ensureUsers
            loadExpectedIncomes
        ]
    | LedgerEntry entryId ->
        Cmd.batch [
            pageLoadCmd Ledger
            Cmd.map LedgerMsg (Cmd.ofMsg (Components.Ledger.Types.OpenRouteEntry entryId))
        ]
    | Budget ->
        // Der Monat wird bei jedem Betreten live aus YNAB geholt (budgeting-k7wmd), die
        // Kategorie-Suche beginnt dabei leer (budgeting-rxxb4). Dazu das Lesemodell der Steckbriefe für die Zeile im
        // Kategorie-Detail (factsheets-zpdet).
        Cmd.batch [
            Cmd.map BudgetMsg (Cmd.ofMsg Components.Budget.Types.PageEntered)
            Cmd.ofMsg (LoadInspectorFactsheets (Client.BerlinDate.today ()))
        ]
    | BudgetHistory ->
        // Die allgemeine Historie liest nur die Datenbank, kein YNAB (budgeting-h7q4v).
        Cmd.map BudgetMsg (Cmd.ofMsg Components.Budget.Types.GeneralHistoryEntered)
    | BudgetTargetCheck ->
        // Targets prüfen rechnet bei jedem Betreten neu (budgeting-q4v8n, ADR 0082 Punkt 2).
        Cmd.map BudgetMsg (Cmd.ofMsg Components.Budget.Types.TargetCheckEntered)
    | BudgetCategories ->
        // Die Liste kommt bei jedem Betreten live aus YNAB (budgeting-pscgb).
        Cmd.map BudgetMsg (Cmd.ofMsg (Components.Budget.Types.CategoryAdminMsg Components.Budget.Categories.Entered))
    | Reports ->
        // Bei jedem Betreten von vorn: „Letzte 6 Monate“, alle Kategorien (budgeting-jjy6p). Die Kategorienliste (BBs,
        // ohne YNAB) kennt die Id von „Inflow: Ready to Assign“ für die Buchungen eines Payees (budgeting-rp097).
        Cmd.batch [
            Cmd.map ReportsMsg (Cmd.ofMsg (Components.Reports.Types.Entered (Client.BerlinDate.today ())))
            Cmd.map LedgerMsg (Cmd.ofMsg Components.Ledger.Types.EnsureCategoriesFresh)
        ]
    | ReportsWealth ->
        // Bei jedem Betreten von vorn: „Letzte 12 Monate“, der letzte Stichtag (ledger-xk67j).
        Cmd.map WealthMsg (Cmd.ofMsg (Components.Reports.WealthTypes.Entered (Client.BerlinDate.today ())))
    | ReportsTrend ->
        // Bei jedem Betreten von vorn: die letzten 12 vollen Monate, keine Kategorie gewählt (budgeting-s0shb).
        Cmd.map TrendMsg (Cmd.ofMsg (Components.Reports.TrendTypes.Entered (Client.BerlinDate.today ())))
    | Factsheets ->
        // Bei jedem Betreten von vorn mit dem Berliner Tag: Lesemodell und Personen (factsheets-rxszj).
        Cmd.map FactsheetsMsg (Cmd.ofMsg (Components.Factsheets.Types.Entered (Client.BerlinDate.today ())))
    | Review ->
        // Die Schlange wird bei jedem Betreten neu gelesen (ledger-v6s7c).
        Cmd.batch [ Cmd.map LedgerMsg (Cmd.ofMsg Components.Ledger.Types.ReviewOpened); ensureUsers; loadExpectedIncomes ]
    | Questions ->
        Cmd.batch [ Cmd.map LedgerMsg (Cmd.ofMsg Components.Ledger.Types.QuestionsOpened); ensureUsers; loadExpectedIncomes ]

// ============================================
// Route einer Buchung (budgeting-m1bce)
// ============================================

/// Was aus der Route `#/ledger/entry/<id>` wird, wenn ein Schritt im Kassenbuch das Detail schließt.
type EntryRouteExit =
    | StayOnRoute
    /// Schließen nach dem Sprung aus dem Kategorie-Detail: ein Schritt zurück, wie der Browser-Knopf.
    | BackToBudget
    /// Direktaufruf, oder das Detail ging mit einem Konto- oder Auswahlwechsel zu: die Liste bleibt.
    | ToLedgerList

/// `routeWasOpen`, `routeIsOpen`: Das Detail steht offen oder die Buchung wird noch geholt.
/// `closedByUser`: Schließen-Knopf oder Esc. `returnPending`: das Budget wartet auf die Rückkehr.
/// `loadFailed`: die Buchung kam nicht, die Route hat nichts zu zeigen, und Schließen gäbe es nicht.
let entryRouteExit
    (page: Page)
    (routeWasOpen: bool)
    (routeIsOpen: bool)
    (closedByUser: bool)
    (returnPending: bool)
    (loadFailed: bool)
    : EntryRouteExit =
    match page with
    | LedgerEntry _ when loadFailed || (routeWasOpen && not routeIsOpen) ->
        if (closedByUser || loadFailed) && returnPending then BackToBudget else ToLedgerList
    | _ -> StayOnRoute

/// Die Buchung, der die URL folgen muss: das Panel am PC wechselt mit Klick und Pfeiltaste die
/// Buchung, die Route soll dieselbe zeigen. Solange eine Route-Abfrage läuft, wartet die URL auf
/// deren Antwort.
let entryRouteFollow
    (page: Page)
    (detailBefore: System.Guid option)
    (detailAfter: System.Guid option)
    (pendingRoute: System.Guid option)
    : System.Guid option =
    match page, detailAfter with
    | LedgerEntry routeId, Some shown when shown <> routeId && detailBefore <> detailAfter && pendingRoute.IsNone ->
        Some shown
    | _ -> None

/// Wie ein Seitenwechsel in der Browser-Historie landet.
type RouteNavigation = {
    /// Die Route ersetzt sich selbst: sonst öffnet Browser-Zurück die Buchung ein zweites Mal.
    ReplacesHistory: bool
    /// Die Rückkehr ins Kategorie-Detail ist hinfällig: `#/ledger/entry/<id>` ist verlassen.
    AbandonsReturn: bool
}

let routeNavigation (current: Page) (target: Page) : RouteNavigation =
    match current, target with
    | LedgerEntry _, LedgerEntry _ -> { ReplacesHistory = true; AbandonsReturn = false }
    | LedgerEntry _, Ledger -> { ReplacesHistory = true; AbandonsReturn = true }
    | LedgerEntry _, _ -> { ReplacesHistory = false; AbandonsReturn = true }
    | _ -> { ReplacesHistory = false; AbandonsReturn = false }

/// Was das Betreten von `page` lädt. Zwischen Buchung und Liste bleibt die geladene Seite stehen,
/// sonst leert das Neuladen eine begonnene Auswahl.
let private urlChangedPageCmd (ledger: Components.Ledger.Types.Model) (current: Page) (page: Page) : Cmd<Msg> =
    let leave (target: Components.Ledger.Types.RouteLeftFor) =
        Cmd.map LedgerMsg (Cmd.ofMsg (Components.Ledger.Types.LeaveRouteEntry target))
    match current, page with
    // Die URL zieht dem Panel nach: die Buchung steht schon da.
    | LedgerEntry _, LedgerEntry target when ledger.DetailFor |> Option.exists (fun d -> d.Id = target) -> Cmd.none
    | LedgerEntry _, LedgerEntry _ -> pageLoadCmd page
    | LedgerEntry _, Ledger -> leave Components.Ledger.Types.LedgerList
    // Die Unterseite „Regeln“: das Detail einer Buchung schließt, Konto und Filter bleiben.
    | LedgerEntry _, LedgerRules -> Cmd.batch [ leave Components.Ledger.Types.LedgerList; pageLoadCmd page ]
    // Zurück zu „Buchungen“: Konto, Filter, Auswahl und geladene Liste stehen noch da (categorization-n3sxw). Nur
    // ohne geladene Liste (Direktaufruf von „Regeln“) lädt das Kassenbuch.
    | LedgerRules, Ledger ->
        let loaded = RemoteData.isSuccess ledger.Accounts && RemoteData.isSuccess ledger.Entries
        Cmd.batch [
            Cmd.map RulesMsg (Cmd.ofMsg Components.Rules.Types.RulesLeft)
            if not loaded then pageLoadCmd page
        ]
    // Der gemerkte Scrollstand der Buchungen gilt nur für den Weg zurück zu „Buchungen“: über ein anderes Ziel ins
    // Kassenbuch stünde die Liste sonst auf einem alten Stand.
    | LedgerRules, target when target <> LedgerRules ->
        Cmd.batch [
            Cmd.map RulesMsg (Cmd.ofMsg Components.Rules.Types.RulesLeft)
            Cmd.map LedgerMsg (Cmd.ofMsg Components.Ledger.Types.BookingsScrollDropped)
            pageLoadCmd page
        ]
    | LedgerEntry _, _ -> Cmd.batch [ leave Components.Ledger.Types.OtherPage; pageLoadCmd page ]
    // Ohne den Abschied ginge eine offene Zuweisen-Eingabe beim Rücksprung per Browser verloren:
    // das Abbauen eines Felds löst in React keinen Blur aus.
    | Budget, target when target <> Budget ->
        Cmd.batch [ Cmd.map BudgetMsg (Cmd.ofMsg Components.Budget.Types.PageLeft); pageLoadCmd page ]
    // Nur zurück zur Budget-Seite behält sie Monat und Auswahl (budgeting-h7q4v).
    | BudgetHistory, target when target <> Budget ->
        Cmd.batch [ Cmd.map BudgetMsg (Cmd.ofMsg Components.Budget.Types.GeneralHistoryAbandoned); pageLoadCmd page ]
    | BudgetTargetCheck, target when target <> Budget ->
        Cmd.batch [ Cmd.map BudgetMsg (Cmd.ofMsg Components.Budget.Types.TargetCheckAbandoned); pageLoadCmd page ]
    // Das Durchgehen schließt Karte und Detail, sonst stünde das Detail im Kassenbuch offen (ledger-v6s7c).
    | (Review | Questions), target when target <> current ->
        Cmd.batch [ Cmd.map LedgerMsg (Cmd.ofMsg Components.Ledger.Types.ReviewLeft); pageLoadCmd page ]
    | _ -> pageLoadCmd page

/// Was ein Seitenwechsel lädt (`urlChangedPageCmd`). Verlässt er das Kassenbuch (Liste, Buchung und Regeln sind eine
/// Seite, `pageKey`), endet dort die Zeile am Platz einer gelöschten Buchung (ledger-k68sd).
let urlChangedCmd (ledger: Components.Ledger.Types.Model) (current: Page) (page: Page) : Cmd<Msg> =
    let cmd = urlChangedPageCmd ledger current page
    if pageKey current = pageKey Ledger && pageKey page <> pageKey Ledger then
        Cmd.batch [ Cmd.map LedgerMsg (Cmd.ofMsg Components.Ledger.Types.LedgerLeft); cmd ]
    else
        cmd

// ============================================
// Bereitschaftssignal (design-system-yxrxb)
// ============================================

/// Ist die aktuelle Seite fertig geladen? Das App-eigene Bereitschaftssignal für
/// `scripts/screenshot-route.mjs`: das Skript riet früher aus dem Verschwinden von
/// CSS-Klassen ("proto-spinner"/"animate-pulse"), was auf der /styleguide-Route
/// scheiterte, weil die dort gezeigten Spinner/Skeletons Demo-Inhalte der
/// Loading-Sektion sind und naturgemäß nie verschwinden. Diese Funktion trägt
/// stattdessen den tatsächlichen Ladezustand: eine Seite ohne eigenen Ladezustand
/// (Styleguide) ist sofort bereit, jede andere Seite ist bereit, wenn keiner der
/// Datenstränge mehr `Loading` ist, die `pageLoadCmd` für sie anstößt (direkt
/// abgefragte Felder). Bewusst nicht `NotAsked`-sensitiv: eine Seite, die noch gar
/// nichts angefordert hat, gilt als bereit (das betrifft nur Datenstränge, die erst
/// auf Nutzeraktion hin laden, z. B. die Kontenliste der ING beim Verbindungstest).
/// `View.fs` rendert dieses Ergebnis als DOM-Attribut, das Skript wartet darauf.
let isPageReady (model: Model) : bool =
    let notLoading (rd: RemoteData<'a>) = not (RemoteData.isLoading rd)
    let ledgerReady () =
        notLoading model.Ledger.Accounts
        && notLoading model.Ledger.Balances
        && notLoading model.Ledger.Entries
        && notLoading model.Ledger.Categories
    match model.CurrentPage with
    | Styleguide -> true
    | Overview ->
        notLoading model.Overview.Month
        && notLoading model.Overview.Accounts
        && notLoading model.Overview.Balances
        && notLoading model.Overview.Recent
        && notLoading model.Overview.Questions
        && notLoading model.Overview.Pins
    | LedgerRules -> notLoading model.Rules.Rules && notLoading model.Rules.Hits && notLoading model.Rules.Categories
    | Settings ->
        notLoading model.Settings.Settings
        && notLoading model.Settings.Users.Users
        && notLoading model.Settings.Notifications.Device
        && notLoading model.Settings.ExpectedIncomes.Incomes
    | Ledger -> ledgerReady ()
    | LedgerEntry _ -> ledgerReady () && model.Ledger.PendingRouteEntry.IsNone
    | Budget -> notLoading model.Budget.Month
    | BudgetHistory -> notLoading model.Budget.GeneralHistory.Rows
    | BudgetTargetCheck -> notLoading model.Budget.TargetCheck.Data
    | BudgetCategories -> notLoading model.Budget.CategoryAdmin.Groups
    | Reports -> notLoading model.Reports.Report
    | ReportsWealth -> notLoading model.Wealth.Wealth
    | ReportsTrend -> notLoading model.Trend.Report
    | Factsheets -> notLoading model.Factsheets.Overview
    | Review
    | Questions ->
        match model.Ledger.Review with
        | Some review -> notLoading review.Queue && notLoading model.Ledger.Accounts
        | None -> false

/// Die Auswahl-Leiste des Kassenbuchs ersetzt am Handy die Tab-Bar (ledger-r1d2f).
/// Das Durchgehen steht am Handy ohne Tab-Bar, wie im Prototyp (ledger-v6s7c): die Knöpfe unter der Karte
/// sind die Bedienung der Seite. „Fragen an dich“ ebenso (ledger-g6jy5).
let hideBottomNav (model: Model) : bool =
    (isLedgerPage model.CurrentPage && model.Ledger.SelectionMode)
    || model.CurrentPage = Review
    || model.CurrentPage = Questions

/// Zeigt die Seite eine offene Eingabe an einer Buchung (Memo, Betrag, Payee, Aufteilung)? Nur Kassenbuch, Durchgehen und
/// „Fragen an dich“ zeigen sie, im Modell kann sie auch hinter einer anderen Seite stehen (ledger-qbt3r).
let entryInputShown (model: Model) : bool =
    (isLedgerPage model.CurrentPage || model.CurrentPage = Review || model.CurrentPage = Questions)
    && Components.Ledger.Types.entryInputOpen model.Ledger

/// Die Meldung, wie sie dasteht. „Seite nicht gewechselt“ behält „Ansehen“, bis eine andere Meldung kommt, den Grund „Eine
/// Eingabe ist noch offen.“ aber nur, solange es stimmt (ledger-qbt3r). Ebenso der Grund an „Durchgehen nicht neu geladen“.
let shownFeedback (model: Model) : FeedbackMessage option =
    model.Feedback
    |> Option.map (fun message ->
        if FeedbackSlot.belongsInEntrySheet message && not (entryInputShown model) then { message with Detail = None }
        else message)

/// Läuft gerade eine Eingabe, die ein Neuladen verlieren würde (infrastructure-bnbdc,
/// ADR 0057)? Reiner Schnappschuss des Modells. Nicht erfasst ist ein Textfeld mit Fokus,
/// dessen Inhalt nicht im Modell steht: das gilt als "keine Eingabe läuft".
let isInputActive (model: Model) : bool =
    let ledger = model.Ledger
    let filters = ledger.Filters
    let draftDiffers (draft: string) (committed: string) = draft.Trim() <> committed
    let selectionActive =
        match ledger.Selection with
        | Components.Ledger.Types.NoSelection -> false
        | Components.Ledger.Types.Picked ids -> not (Set.isEmpty ids)
        | Components.Ledger.Types.AllExcept _ -> true
    let ledgerActive =
        ledger.DetailFor.IsSome
        || ledger.OpenPopover.IsSome
        || ledger.SortSheetOpen
        || ledger.FilterSheetOpen
        || ledger.SelectionMode
        || selectionActive
        || draftDiffers ledger.SearchDraft (filters.Search |> Option.defaultValue "")
        // Die Betragsfelder vergleichen als Wert, „12,50“ entspricht der Grenze 12,5 (ledger-awf5b).
        || not (Components.Ledger.Types.amountDraftMatches filters.AmountMin ledger.AmountMinDraft)
        || not (Components.Ledger.Types.amountDraftMatches filters.AmountMax ledger.AmountMaxDraft)
        || ledger.BatchRunning.IsSome
    let rulesActive = model.Rules.Panel.IsSome
    // Ein Formular, eine getippte TAN, die Depotwahl oder ein laufender Aufruf der Karte Consors (banking-import-nqgt0).
    let settings = model.Settings
    let settingsActive =
        settings.EditingSection.IsSome || settings.ConsorsTanInput <> "" || settings.ConsorsPick.IsSome || settings.ConsorsCall.IsSome
        // Das Formular „Jeden Monat erwarten“ (budgeting-sctz7).
        || settings.ExpectedIncomes.Form.IsSome
    // Eine angefangene "Neue Buchung" (ledger-ea70s, vorher der Schutz von Quick Add).
    let captureActive = ledger.Capture |> Option.exists Components.Ledger.Capture.inputStarted
    // Ein offenes Sheet „Abrufen“ oder ein laufender Abruf: ein Neuladen verlöre Push-TAN oder Ergebnis.
    let fetchActive =
        model.Fetch.IsOpen || Components.Fetch.Types.fetchInFlight model.Fetch.Phase
    ledgerActive || rulesActive || settingsActive || captureActive || fetchActive
    || Components.Budget.Moves.inputActive model.Budget
    // Ein geändertes Steckbrief-Formular oder ein laufendes Speichern oder Löschen (factsheets-grmc9).
    || Components.Factsheets.Types.inputActive model.Factsheets

/// Der Hinweis "Neue Version, neu laden": eine Info-Meldung mit Aktion im einen Platz, ohne Zeitlimit auch am PC.
/// Er geht durch ✕ am PC, Klick, eine neue Meldung oder einen Seitenwechsel.
let private updateNotice (id: Guid) : FeedbackMessage =
    FeedbackSlot.ofToast id "Neue Version verfügbar." ToastInfo (Some { Label = "Neu laden"; Kind = ReloadForUpdate })

let private applyUpdateCmd : Cmd<Msg> = [ fun _ -> Pwa.applyUpdate () ]
let private checkForUpdateCmd : Cmd<Msg> = [ fun _ -> Pwa.checkForUpdate () ]

/// Liest einmal beim Start, ob es seit dem letzten Laden einen Deploy gab. Ein Fehler zählt wie „keine Version“.
let private checkDeployFlightCmd : Cmd<Msg> =
    Cmd.OfAsync.perform DeployFlight.readOrUnknown DeployFlight.read DeployFlightChecked

/// Wertet `Pwa.decide` über dem aktuellen Modell aus und führt das Ergebnis aus.
let private applyPwaDecision (model: Model) : Model * Cmd<Msg> =
    match Pwa.decide model.Pwa (isInputActive model) with
    | Pwa.Nothing -> model, Cmd.none
    | Pwa.ReloadNow -> { model with Pwa = { model.Pwa with Reloading = true } }, applyUpdateCmd
    | Pwa.ShowNotice ->
        let shown, cmd = postFeedback (updateNotice (Guid.NewGuid())) model
        { shown with Pwa = { shown.Pwa with NoticeShown = true } }, cmd

/// Das Budget kann sich geändert haben: Buddys Gesicht liest den laufenden Monat neu (design-system-de2yr).
let private budgetFaceNeededCmd () : Cmd<Msg> =
    Cmd.ofMsg (BudgetFaceMsg (BudgetFace.Needed (Client.BerlinDate.today ())))

// ============================================
// Init
// ============================================

let init () : Model * Cmd<Msg> =
    let settingsModel, settingsCmd = Components.Settings.State.init ()
    let rulesModel, _ = Components.Rules.State.init ()
    // Das Kassenbuch laedt erst beim Betreten der Seite (UrlChanged), nicht beim
    // Start der App: es soll keine Abfrage ausloesen, solange niemand hineinschaut.
    let ledgerModel, _ = Components.Ledger.State.init ()

    // Parse initial page from current URL (enables deep linking)
    let initialPage = Routing.currentPage ()

    // Wer dieses Gerät ist, steht schon vor der Liste der Nutzer fest (ledger-p2hd0).
    let users = Components.Settings.Users.questionUsers settingsModel.Users

    let model = {
        CurrentPage = initialPage
        Feedback = None
        Pwa = Pwa.initialState
        Settings = settingsModel
        Fetch = Components.Fetch.Types.init
        Rules = rulesModel
        Ledger = { ledgerModel with Users = users }
        Budget = Components.Budget.State.init ()
        Overview = { Components.Overview.Types.init with Me = users.Me; UsersLoad = users.Load }
        Reports = Components.Reports.Types.initAt (Client.BerlinDate.today ())
        Wealth = Components.Reports.WealthTypes.initAt (Client.BerlinDate.today ())
        Trend = Components.Reports.TrendTypes.initAt (Client.BerlinDate.today ())
        Factsheets = Components.Factsheets.Types.initAt (Client.BerlinDate.today ())
        SettingsReturn = Overview
        Linking = noLinking
        BudgetFace = BudgetFace.init
    }

    // Trigger page-specific load commands for the initial (deep-linked) page.
    // Direkt ueber `pageLoadCmd`, nicht ueber `UrlChanged`: dessen Gleichheits-Guard
    // wuerde hier immer greifen, weil `CurrentPage` oben schon `initialPage` ist.
    let initialPageCmd = pageLoadCmd initialPage

    let cmd = Cmd.batch [
        Cmd.map SettingsMsg settingsCmd  // Load settings on startup - needed for categories
        initialPageCmd
        // Ein altes Lesezeichen auf Quick Add öffnet die Neue Buchung auf der Übersicht (ledger-ea70s).
        let segments = Routing.currentSegments ()
        if Routing.opensCapture segments then
            Cmd.ofMsg (UrlChanged segments)
        // Die Seitenleiste zeigt die Konten auf jeder Seite. Die Übersicht lädt sie selbst mit, das Kassenbuch
        // auch (`syncNavAccounts` füllt die Seitenleiste); sonst luden sie doppelt.
        if initialLoadsSidebarAccounts initialPage then
            Cmd.map OverviewMsg (Cmd.ofMsg Components.Overview.Types.SidebarNeedsAccounts)
        // Die Zahl an der Übersicht in Rail und Seitenleiste (ledger-s1weh); die Übersicht lädt sie selbst mit.
        if initialLoadsOverviewCount initialPage then
            Cmd.map OverviewMsg (Cmd.ofMsg Components.Overview.Types.CountsNeeded)
        // Die angepinnten Kategorien (budgeting-w9yt4) braucht auch der Pin-Knopf im Kategorie-Detail; die Übersicht
        // lädt sie selbst mit.
        if initialLoadsOverviewCount initialPage then
            Cmd.map OverviewMsg (Cmd.ofMsg Components.Overview.Types.PinsNeeded)
        checkDeployFlightCmd
        budgetFaceNeededCmd ()
        // Hat der Browser das Abo ersetzt oder gehört das Gerät jetzt einem anderen Nutzer, zieht der Start es nach
        // (ledger-fkbqw).
        [ fun _ -> PushDevice.handOverAtStart () |> Async.StartImmediate ]
    ]
    model, cmd

// ============================================
// Update - Delegates to child components
// ============================================

/// Holt `SettingsLoaded` die Kategorien der Seite „Regeln“ nach? Nur, wenn sie weder da sind noch laden: dann wartete
/// ihr `LoadCategories` auf die Einstellungen. Betreten und „Regel anlegen“ lesen unabhängig davon immer neu; kamen sie
/// vor den Einstellungen, merkt sich das `CategoriesAwaitSettings`, und `SettingsLoaded` liest auch einen vorhandenen
/// Stand nach.
let rulesCategoriesDue (categories: RemoteData<YnabCategory list>) : bool =
    match categories with
    | NotAsked
    | Failure _ -> true
    | Loading
    | Success _ -> false

/// Das Quick-Add-Konto aus einer Antwort der Settings; ihr Fehler wird zum Zustand (ledger-pz028).
let private quickAddAccountFrom (result: Result<AppSettingsView, string>) : RemoteData<YnabAccountId option> =
    match result with
    | Ok settings -> Success settings.QuickAddAccountId
    | Error message -> Failure message

/// Die Kassenbuch-Kategorien als Fehler mit Grund; das Warten auf die Settings endet.
let private ledgerCategoriesFailed (reason: string) (ledger: Components.Ledger.Types.Model) =
    { ledger with Categories = Failure reason; CategoriesAwaitSettings = false }

/// Lädt das Kassenbuch Konten oder Stände neu, ziehen Seitenleiste und Übersicht mit (design-system-k6kfw).
/// `ledger` ist das Kassenbuch vor der Nachricht: Konten und Stände zählen nur als Antwort auf den zuletzt gestarteten
/// Abruf des Kassenbuchs, eine ältere fällt auch hier weg (ledger-pfhdq, ledger-dgf6p). Übernimmt die Übersicht so
/// frischere Konten oder Stände, zählt ihre Anfrage-Nummer hoch: eine vorher gestartete Antwort der Übersicht ist
/// überholt (ledger-dgf6p).
let syncNavAccounts
    (ledger: Components.Ledger.Types.Model)
    (ledgerMsg: Components.Ledger.Types.Msg)
    (overview: Components.Overview.Types.Model)
    =
    match ledgerMsg with
    | Components.Ledger.Types.AccountsLoaded (generation, _)
    | Components.Ledger.Types.AccountsRefreshed (generation, _) when generation <> ledger.AccountsGeneration -> overview
    | Components.Ledger.Types.AccountsLoaded (_, Ok accounts)
    | Components.Ledger.Types.AccountsRefreshed (_, Ok accounts) ->
        { overview with Accounts = Success accounts; AccountsRequest = overview.AccountsRequest + 1 }
    | Components.Ledger.Types.BalancesLoaded (generation, _) when generation <> ledger.BalancesGeneration -> overview
    | Components.Ledger.Types.BalancesLoaded (_, Ok balances) ->
        { overview with Balances = Success balances; BalancesRequest = overview.BalancesRequest + 1 }
    // Ein Fehler zählt nur, solange nichts geladen ist: sonst bliebe die Seitenleiste beim Platzhalter stehen. Er macht
    // eine laufende Anfrage der Übersicht nicht überholt: kommt sie mit Konten, zeigt die Seitenleiste sie.
    | Components.Ledger.Types.AccountsLoaded (_, Error message)
    | Components.Ledger.Types.AccountsRefreshed (_, Error message) ->
        { overview with Accounts = RemoteData.lateFailure message overview.Accounts }
    | Components.Ledger.Types.BalancesLoaded (_, Error message) ->
        { overview with Balances = RemoteData.lateFailure message overview.Balances }
    | _ -> overview

/// Steht die Seite auf Einstellungen, liest die Karte Comdirect den Bankstatus neu: ein Abruf aus dem Sheet kann eine TAN
/// gestartet, bestätigt oder per „Abbrechen“ verworfen haben (banking-import-fw53m). Die Karten ING und Consors lesen ihre
/// Sicht still nach: der Abruf kann eine Sperre oder „TAN nötig“ gesetzt haben (banking-import-nqgt0). Auch die erwarteten
/// Einnahmen: der Abruf kann das Geld gebracht haben, und am nächsten Tag kann ihr Tag vorbei sein (budgeting-sctz7). Auf
/// anderen Seiten nichts.
let private settingsBankCardsCmd (model: Model) : Cmd<Msg> =
    if model.CurrentPage = Settings then
        Cmd.batch [
            Cmd.map SettingsMsg (Cmd.ofMsg Components.Settings.Types.LoadBankStatus)
            Cmd.map SettingsMsg (Cmd.ofMsg Components.Settings.Types.RereadBankViews)
            Cmd.map SettingsMsg (Cmd.ofMsg (Components.Settings.Types.ExpectedIncomesMsg Components.Settings.ExpectedIncomes.Load))
        ]
    else Cmd.none

/// Was der Root nach einer Nachricht des Sheets „Abrufen“ tut. Nach einem Abruf laden Zu tun, Zähler und
/// die Zeile „Import: ING <Stand> · Comdirect <Stand>“ der Übersicht neu, dazu die Konten der Seitenleiste und eine offene
/// Kassenbuch-Liste. „Jetzt durchgehen“ führt ins Durchgehen; steht es schon da, lädt seine Schlange neu.
let fetchExternalCmd (model: Model) (external: Components.Fetch.Types.ExternalMsg) : Cmd<Msg> =
    match external with
    | Components.Fetch.Types.NoOp -> Cmd.none
    | Components.Fetch.Types.ShowFeedback (tone, action, detail) ->
        Cmd.ofMsg (ShowFeedback (FeedbackSlot.message (Guid.NewGuid()) tone action detail))
    // Steht das Durchgehen schon da, täte der Wechsel nichts: die Schlange lädt neu wie beim Betreten (ledger-k479r). Eine
    // offene Eingabe an der Karte ginge verloren, dann entscheidet „Neu laden“ an der Meldung.
    | Components.Fetch.Types.OpenReview when model.CurrentPage = Review ->
        if entryInputShown model then Cmd.ofMsg (ShowFeedback (FeedbackSlot.queueKept (Guid.NewGuid ())))
        else pageLoadCmd Review
    | Components.Fetch.Types.OpenReview -> Cmd.ofMsg (OpenOverviewTodo Components.Overview.Types.TodoReview)
    | Components.Fetch.Types.OpenConsorsCard -> Cmd.ofMsg (OpenOverviewTodo Components.Overview.Types.TodoConsorsTan)
    | Components.Fetch.Types.BankStatusMayHaveChanged -> settingsBankCardsCmd model
    | Components.Fetch.Types.FetchFinished resultMessage ->
        Cmd.batch [
            // Steht die Seite auf Einstellungen, zeigen die Karten der Banken ihren Stand nach dem Abruf.
            settingsBankCardsCmd model
            // Das Sheet war zu: das Ergebnis geht an den Meldungsplatz, am Handy die Leiste, am PC der Toast
            // (Review-Fund zu banking-import-d0fey, R3 seit banking-import-ns4re).
            // Hatte eine Bank ein Problem (rot), trägt die Meldung „Ansehen“, das das Sheet mit dem Ergebnis öffnet. Am PC
            // steht der Toast immer als „Aktion · Detail“, auch rot („ING nicht abgerufen · 2 neue Buchungen“): das Detail
            // ist die Zahl des Abrufs, nicht der Grund des Problems.
            match resultMessage with
            | Some result ->
                let message = FeedbackSlot.messageWith " · " (Guid.NewGuid()) result.Tone result.Action (Some result.Detail)
                let act =
                    if Components.Fetch.Types.showsResult result then Some { Label = "Ansehen"; Kind = ShowFetchResult } else None
                Cmd.ofMsg (ShowFeedback { message with Act = act })
            | None -> ()
            Cmd.map OverviewMsg (Cmd.ofMsg Components.Overview.Types.ReloadRequested)
            if pageKey model.CurrentPage = pageKey Ledger then
                // Im Hintergrund: Auswahl, Seiten und Scrollstand bleiben (ledger-ct3cx). `LoadBalances` lädt den
                // Bankvergleich mit. Auch auf „Regeln“: zurück im Kassenbuch lädt die Liste nicht neu
                // (ledger-etfe2).
                Cmd.map LedgerMsg (Cmd.ofMsg Components.Ledger.Types.RefreshEntries)
                Cmd.map LedgerMsg (Cmd.ofMsg Components.Ledger.Types.LoadBalances)
            else
                // Der Abruf bringt einen neuen Bankstand; „weicht ab“ in der Seitenleiste steht auf jeder Seite
                // (ledger-j7ke3, Verifier iteration 1).
                Cmd.map LedgerMsg (Cmd.ofMsg Components.Ledger.Types.LoadBankComparison)
            // Die neuen Buchungen ändern die Beträge des gezeigten Monats (ledger-etfe2).
            if model.CurrentPage = Budget then
                Cmd.map BudgetMsg (Cmd.ofMsg Components.Budget.Types.QuietReloadRequested)
        ]

// ============================================
// Verzahnung (factsheets-zpdet)
// ============================================

/// Der Sprung, dessen Zurück-Knopf auf `current` steht: der oberste, wenn `current` sein Ziel ist.
let jumpBackOn (current: Page) (jumps: Jump list) : Jump option =
    match jumps with
    | top :: _ when top.Target = current -> Some top
    | _ -> None

/// Der Name eines Ausgangspunkts im Zurück-Knopf („‹ Budget“, „‹ Steckbriefe“).
let jumpOriginName (origin: Page) : string =
    match origin with
    | Budget -> "Budget"
    | Factsheets -> "Steckbriefe"
    | Ledger
    | LedgerEntry _ -> "Kassenbuch"
    | _ -> "Zurück"

/// Nach einem Seitenwechsel auf `page`: Führt er vom Ziel des obersten Sprungs an dessen Ausgangspunkt (Knopf, Geste
/// oder Browser-Zurück), fällt der Sprung vom Stapel und kommt zurück; sonst bleibt der Stapel.
let afterPageChange (current: Page) (page: Page) (jumps: Jump list) : Jump list * Jump option =
    match jumps with
    | top :: rest when top.Target = current && top.Origin = page -> rest, Some top
    | _ -> jumps, None

/// Der Browser-Verlauf nach einer gemeldeten URL: ein angekündigter Wechsel legt einen Eintrag an oder ersetzt den
/// aktuellen, einer ohne Ankündigung ist ein Schritt zurück oder vorwärts. Passt keines von beiden, ist nichts mehr
/// bekannt. Eine Ankündigung gilt nur für die nächste gemeldete URL: kam ihre Seite nicht, würde sie sonst einen
/// späteren Browser-Schritt auf diese Seite als neuen Eintrag lesen.
let trailAfter (current: Page) (page: Page) (trail: HistoryTrail) : HistoryTrail =
    match trail.Announced with
    | Some announced when announced.Page = page ->
        if announced.Replaces then
            { trail with Announced = None }
        else
            { Before = current :: trail.Before; After = []; Announced = None }
    | _ ->
        match trail.Before, trail.After with
        // Dieselbe Seite liegt davor und dahinter. Bekannt bleibt nur, was bei beiden Richtungen davor läge: vorwärts die
        // Seite, die gerade verlassen wird.
        | before :: rest, after :: _ when before = page && after = page ->
            { Before = (if List.tryHead rest = Some current then [ current ] else []); After = []; Announced = None }
        | before :: rest, _ when before = page -> { Before = rest; After = current :: trail.After; Announced = None }
        // Ohne bekannte Seite davor könnte es auch zurück gegangen sein.
        | _ :: _, after :: rest when after = page -> { Before = current :: trail.Before; After = rest; Announced = None }
        | _ -> unknownTrail

/// Ein Tipp in der Navigation (Orte, Konten der Seitenleiste, Marke, Zahnrad) leert den Stapel der Sprünge. Wartet das
/// Budget noch auf die Rückkehr aus einem Sprung, gilt sie nicht mehr: das Budget beginnt beim nächsten Betreten von vorn.
let private clearJumps (model: Model) : Model * Cmd<Msg> =
    // Steht man schon im Budget, braucht es kein `ReturnAbandoned`: ein Tipp auf „Budget“ ändert die Seite nicht, und auf
    // jeder anderen Seite gilt die Auswahl schon als zurückgekehrt (`enterPage` hat `ReturnPending` beim Betreten
    // gelöscht).
    let budgetWaits =
        model.CurrentPage <> Budget && model.Linking.Jumps |> List.exists (fun jump -> jump.Origin = Budget)
    { model with Linking = { model.Linking with Jumps = [] } },
    (if budgetWaits then Cmd.map BudgetMsg (Cmd.ofMsg Components.Budget.Types.ReturnAbandoned) else Cmd.none)

/// Ein Sprung von der aktuellen Seite nach `target` kommt oben auf den Stapel. Verlässt er das Budget, merkt er sich
/// dessen Stand für den Rückweg.
let private pushJump (target: Page) (model: Model) : Model =
    let spot = if model.CurrentPage = Budget then Components.Budget.Inspector.returnSpot model.Budget else None
    let jump = { Origin = model.CurrentPage; Target = target; BudgetSpot = spot }
    { model with Linking = { model.Linking with Jumps = jump :: model.Linking.Jumps } }

/// Die Filter des Kassenbuchs für „Buchungen der Kategorie“: „Alle im Budget“, genau diese Kategorie, ohne Zeitraum (über alle
/// Monate), die übrigen Filter leer.
let categoryEntriesFilters (categoryId: Guid) : Components.Ledger.Types.Filters =
    { Components.Ledger.Types.noFilters with CategoryIds = Set.singleton categoryId }

/// Ausgehende Aufrufe des Root-`update` als Funktionswerte (Doktrin Punkt 1): unter .NET wirft
/// der Remoting-Proxy im Typinitialisierer, Tests geben deshalb eigene Funktionen mit
/// (ledger-r8h19). Der Live-Port steht in `livePorts`, `update` schließt ihn an.
type UpdatePorts =
    { GetCategories: unit -> Async<YnabResult<YnabCategory list>>
      /// Das Lesemodell der Steckbriefe für die Zeile im Kategorie-Detail des Budgets (factsheets-zpdet).
      LoadFactsheetOverview: unit -> Async<Result<Shared.Factsheets.FactsheetOverview, string>>
      /// Buddys Gesicht zum Budgetstatus (design-system-de2yr).
      BudgetFace: BudgetFace.Ports }

/// Wo die Seite das Formular „Neue Buchung“ zeigt (ledger-p2pgd): das Kassenbuch selbst, die Übersicht über
/// `Ledger.View.captureSheet`, sonst nirgends.
let private capturePlace (page: Page) : Components.Ledger.Capture.CapturePlace =
    if isLedgerPage page then Components.Ledger.Capture.InLedger
    elif page = Overview then Components.Ledger.Capture.OnOverview
    else Components.Ledger.Capture.OffPage

let rec private pagesUpdateWith (ports: UpdatePorts) (msg: Msg) (model: Model) : Model * Cmd<Msg> =
    match msg with
    // ============================================
    // Navigation
    // ============================================
    // NavigateTo now only triggers URL change - UrlChanged handles actual state change
    | NavigateTo page ->
        let segments = Routing.toUrlSegments page
        let navigation = routeNavigation model.CurrentPage page
        // Der führende Schrägstrich hält die Segmente zusammen: `Cmd.navigate` mit `HistoryMode`
        // nimmt nur einen Pfad und kodierte sie sonst als einen Teil.
        let navigate =
            if navigation.ReplacesHistory then
                Cmd.navigate("/" + String.concat "/" segments, HistoryMode.ReplaceState)
            else
                Cmd.navigate(segments |> List.toArray)
        let announced = { Page = page; Replaces = navigation.ReplacesHistory }
        // Zuerst der Abbruch: `PageEntered` der Budget-Seite darf das Detail nicht mehr vorfinden.
        { model with Linking = { model.Linking with Trail = { model.Linking.Trail with Announced = Some announced } } },
        Cmd.batch [
            if navigation.AbandonsReturn then
                Cmd.map BudgetMsg (Cmd.ofMsg Components.Budget.Types.ReturnAbandoned)
            navigate
        ]

    // UrlChanged is the single place where page state actually changes
    // Der alte Pfad von Quick Add (ledger-ea70s): die Übersicht mit offener Neuen Buchung, die URL wird ersetzt,
    // damit „Zurück“ nicht wieder hierher führt.
    // Das Ersetzen ist angekündigt wie bei `NavigateTo`: der Router meldet „/“ noch einmal, und ohne Ankündigung läse
    // `trailAfter` das als Schritt im Verlauf.
    | UrlChanged segments when Routing.opensCapture segments ->
        let onOverview, pageCmd = pagesUpdateWith ports (UrlChanged []) model
        let withCapture, captureCmd = pagesUpdateWith ports CaptureFromOverview onOverview
        let trail = { withCapture.Linking.Trail with Announced = Some { Page = Overview; Replaces = true } }
        { withCapture with Linking = { withCapture.Linking with Trail = trail } },
        Cmd.batch [ pageCmd; captureCmd; Cmd.navigate ("/", HistoryMode.ReplaceState) ]

    | UrlChanged segments ->
        let page = Routing.parseUrl segments
        let model = { model with Linking = { model.Linking with Trail = trailAfter model.CurrentPage page model.Linking.Trail } }
        // Only update if page actually changed (avoids unnecessary re-renders)
        if page = model.CurrentPage then
            model, Cmd.none
        else
            // Die Meldung bleibt bis zur nächsten Aktion oder bis man die Seite verlässt (R3). Kassenbuch,
            // Buchungs-Detail und Regeln sind dieselbe Seite (`pageKey`), dort bleibt sie.
            let left = pageKey page <> pageKey model.CurrentPage
            let model = if left then { noticeClosed model with Feedback = None } else model
            // Zurück nach einem Sprung (factsheets-zpdet): der Sprung fällt vom Stapel, die Seite Steckbriefe steht
            // wieder wie vorher, das Budget bekommt den Stand zurück, den der Sprung sich gemerkt hat (Monat, Kategorie,
            // Tab); ein späterer Sprung ins Budget hat ihn inzwischen überschrieben.
            let jumps, returned = afterPageChange model.CurrentPage page model.Linking.Jumps
            let factsheets =
                match returned with
                | Some _ when page = Factsheets ->
                    fst (Components.Factsheets.State.update (Components.Factsheets.Types.EnterWith Components.Factsheets.Types.BackToPage) model.Factsheets)
                | _ -> model.Factsheets
            let budget =
                match returned with
                | Some { BudgetSpot = Some spot } when page = Budget -> Components.Budget.Inspector.restoreSpot spot model.Budget
                | _ -> model.Budget
            { model with
                Linking = { model.Linking with Jumps = jumps }
                Factsheets = factsheets
                Budget = budget
                // Eine getippte, nicht gesendete TAN ist beim nächsten Besuch alt. Der Wechsel in die Consorsbank-App ist kein
                // Seitenwechsel.
                Settings =
                    { model.Settings with
                        ConsorsTanInput = (if model.CurrentPage = Settings then "" else model.Settings.ConsorsTanInput)
                        // Ein Seitenwechsel schließt das Formular an einer Buchung, wie das der Regel darunter.
                        ExpectedIncomes = Components.Settings.ExpectedIncomes.followEntry None model.Settings.ExpectedIncomes }
                CurrentPage = page
                SettingsReturn = settingsReturn model.CurrentPage page model.SettingsReturn
                // Ein Seitenwechsel schließt das Regel-Formular aus einer Buchung (ledger-hg5m5).
                Rules = Components.Rules.State.followEntry None model.Rules },
            urlChangedCmd model.Ledger model.CurrentPage page

    // Die PWA kam in den Vordergrund: Kassenbuch, Übersicht und Budget laden still nach, wenn ihr Stand älter als zwei
    // Minuten ist (`foregroundReloadDue`, ledger-etfe2), die Übersicht auch nach einem Tageswechsel. Die Einstellungen
    // lesen den Stand der Bankverbindung nach, sie kann im Hintergrund verfallen sein, und die Sicht von ING und Consors.
    // Auf jeder anderen Seite passiert nichts.
    | VisibilityChanged (now, today) ->
        let ledger = model.Ledger
        let overview = model.Overview
        match model.CurrentPage with
        | Ledger
        | LedgerEntry _
        | LedgerRules ->
            model,
            Cmd.batch [
                // Auf „Regeln“ steht die Liste von „Buchungen“ dahinter, der Rückweg lädt sie nicht neu.
                if foregroundReloadDue ledger.Entries ledger.EntriesLoadedAt now then
                    Cmd.map LedgerMsg (Cmd.ofMsg Components.Ledger.Types.RefreshEntries)
                    Cmd.map LedgerMsg (Cmd.ofMsg Components.Ledger.Types.LoadBalances)
                // Available je Kategorie (ledger-kwwxz).
                if isLedgerPage model.CurrentPage && Components.Ledger.Types.categoriesReloadDue ledger now then
                    Cmd.map LedgerMsg (Cmd.ofMsg Components.Ledger.Types.LoadCategories)
            ]
        | Overview when overview.Today <> today || foregroundReloadDue overview.Month overview.MonthLoadedAt now ->
            model,
            Cmd.batch [
                Cmd.map OverviewMsg (Cmd.ofMsg (Components.Overview.Types.ForegroundReload today))
                Cmd.map LedgerMsg (Cmd.ofMsg Components.Ledger.Types.LoadBankComparison)
            ]
        | Budget when foregroundReloadDue model.Budget.Month model.Budget.MonthLoadedAt now ->
            model, Cmd.map BudgetMsg (Cmd.ofMsg Components.Budget.Types.QuietReloadRequested)
        | Settings -> model, settingsBankCardsCmd model
        | _ -> model, Cmd.none

    // Ohne offene Eingabe die normale Navigation, „Neue Buchung“ bleibt dabei wie bei jedem Seitenwechsel. Eine offene Eingabe
    // an der Buchung (Memo, Betrag, Payee, Aufteilung) ginge verloren: BB bleibt auf der Seite, und erst „Ansehen“ an der
    // Meldung wechselt (ledger-qbt3r). Steht „Fragen an dich“ schon da, kommen die neuen Fragen hinten dazu, Karte und Eingabe
    // bleiben.
    | NotificationTapped route ->
        let page = route.TrimStart('#', '/').Split '/' |> List.ofArray |> Routing.parseUrl
        if page <> model.CurrentPage then
            if entryInputShown model then postFeedback (FeedbackSlot.pageKept (Guid.NewGuid ()) page) model
            else model, Cmd.ofMsg (NavigateTo page)
        elif page = Questions then model, Cmd.map LedgerMsg (Cmd.ofMsg Components.Ledger.Types.NewQuestionsNeeded)
        else model, Cmd.none

    // Das Kassenbuch behielte den Entwurf sonst über den Seitenwechsel. Ist das Ziel die gezeigte Seite („Jetzt durchgehen“
    // bei offenem Durchgehen), lädt sie wie beim Betreten.
    | LeaveInputTo page ->
        { model with Ledger = Components.Ledger.Types.dropEntryInput model.Ledger },
        (if page = model.CurrentPage then pageLoadCmd page else Cmd.ofMsg (NavigateTo page))

    // Installierte PWA übernimmt einen neuen Deploy (ADR 0057). Geprüft wird höchstens
    // alle fünf Minuten; wartet schon ein Worker, wird zusätzlich `decide` ausgewertet,
    // damit ein früher nur gezeigter Hinweis beim nächsten sauberen Zurückholen lädt.
    | PwaForegrounded nowMs ->
        if Pwa.shouldCheck model.Pwa.LastCheckMs nowMs then
            let model' = { model with Pwa = { model.Pwa with LastCheckMs = Some nowMs } }
            let model'', decideCmd = applyPwaDecision model'
            model'', Cmd.batch [ checkForUpdateCmd; decideCmd ]
        else
            applyPwaDecision model

    | PwaUpdateWaiting ->
        applyPwaDecision { model with Pwa = { model.Pwa with UpdateWaiting = true } }

    | PwaApplyUpdate ->
        if model.Pwa.Reloading then model, Cmd.none
        else { model with Pwa = { model.Pwa with Reloading = true } }, applyUpdateCmd

    // Buddy fliegt nach einem Deploy einmal vorbei (design-system-bf7ry).
    | DeployFlightChecked check ->
        match DeployFlight.decide check model.Pwa with
        | DeployFlight.Stay -> model, Cmd.none
        | DeployFlight.RememberNow version -> model, [ fun _ -> DeployFlight.remember version ]
        | DeployFlight.FlyThenRemember version ->
            model, [ fun _ -> DeployFlight.flyThenRemember version |> Async.StartImmediate ]

    // ============================================
    // Toast
    // ============================================
    | ShowToast (message, toastType) ->
        addToast message toastType None model

    | ShowToastWithAction (message, toastType, action) ->
        addToast message toastType (Some action) model

    | ShowFeedback message ->
        postFeedback message model

    | WithdrawFeedback (note, instead) ->
        match model.Feedback with
        | Some message when FeedbackSlot.shows note message ->
            match instead with
            | Some next -> postFeedback (FeedbackSlot.ofNote (Guid.NewGuid()) next) model
            | None -> { model with Feedback = None }, Cmd.none
        | _ -> model, Cmd.none

    | FeedbackActClicked id ->
        // Nur die aktuelle Meldung löst ihre Aktion aus und leert den Platz. Eine ältere Id (schon ersetzt oder
        // ausgeführt) tut nichts: ein zweiter Klick darf nicht zweimal rückgängig machen.
        match model.Feedback with
        | Some ({ Act = Some act } as message) when message.Id = id ->
            { noticeClosed model with Feedback = None }, Cmd.ofMsg (toastActionMsg act.Kind)
        | _ -> model, Cmd.none

    | StartDismissToast id ->
        // Nur der Toast am PC: ein schon abgehender, ausgeblendeter oder ersetzter Toast plant nichts doppelt.
        match model.Feedback with
        | Some message when message.Id = id && not message.ToastExiting && not message.ToastHidden ->
            // ✕ am PWA-Hinweis schließt ihn (wie bisher).
            { noticeClosed model with Feedback = Some { message with ToastExiting = true } },
            delayed Toast.exitDurationMs (ToastExited id)
        | _ -> model, Cmd.none

    | ToastExited id ->
        match model.Feedback with
        // Der PWA-Hinweis ist geschlossen und verlässt den Platz.
        | Some message when message.Id = id && FeedbackSlot.isUpdateNotice message ->
            { noticeClosed model with Feedback = None }, Cmd.none
        | Some message when message.Id = id ->
            { model with Feedback = Some { message with ToastExiting = false; ToastHidden = true } }, Cmd.none
        | _ -> model, Cmd.none

    // ============================================
    // Settings Component
    // ============================================
    | SettingsMsg settingsMsg ->
        let settingsModel', settingsCmd = Components.Settings.State.update settingsMsg model.Settings

        // Sync categories to other components when settings change
        let syncCategoriesCmd =
            match settingsMsg with
            | Components.Settings.Types.SettingsLoaded (Ok _) ->
                // Die Kategorien kommen aus BBs Kategorienliste und brauchen weder YNAB noch ein Standard-Budget
                // (budgeting-h5n8x, ynab-sync-t62zr): jede gelesene Einstellung reicht.
                // Die Kassenbuch-Filterleiste (ledger-j8xq4) wartet mit ihrem
                // eigenen `LoadCategories` (ausgelöst über `pageLoadCmd Ledger`)
                // u. U. auf genau dieses Ereignis hier: bei einem Deep-Link
                // direkt auf `/ledger` (kein Navigations-Klick vorher, z. B. ein
                // frischer Seitenaufruf) läuft `pageLoadCmd`s `LoadCategories`
                // SYNCHRON im selben `Cmd.batch` wie `LoadSettings`, und findet
                // `Settings.Settings` dabei zwingend noch nicht `Success`: JS ist
                // single-threaded, `Cmd.OfAsync`s Fortsetzung (auch bei einer
                // sofort auflösenden gemockten Antwort) kommt frühestens im
                // nächsten Tick, die synchrone `LedgerMsg LoadCategories`-
                // Verzweigung sieht also immer den alten Stand. Dieser Zweig holt
                // das nach, sobald Settings tatsächlich da sind: nur wenn die
                // Kassenbuch-Seite noch nichts hat (`NotAsked`), damit ein
                // späteres erneutes Laden der Settings (z. B. nach einer Änderung
                // auf der Settings-Seite) keinen bereits erfolgreichen oder
                // fehlgeschlagenen Ladevorgang wiederholt.
                //
                // Wartet ein `LoadCategories` ausdrücklich auf die Settings
                // (`CategoriesAwaitSettings`, ledger-k9tq7), startet es hier
                // unabhängig von Seite und `Loading`-Zustand.
                Cmd.batch [
                    if model.Ledger.CategoriesAwaitSettings
                       || (isLedgerPage model.CurrentPage && model.Ledger.Categories = NotAsked) then
                        Cmd.map LedgerMsg (Cmd.ofMsg Components.Ledger.Types.LoadCategories)
                    // Derselbe Fall beim Direktaufruf von „Regeln“: die Auswahl der Kategorie wartete sonst.
                    // Wartet ein `LoadCategories` der Regeln ausdrücklich auf die Settings, startet es hier auch über
                    // einem vorhandenen Stand, sonst bliebe der alte Stand bis zum nächsten Betreten.
                    if model.Rules.CategoriesAwaitSettings
                       || (model.CurrentPage = LedgerRules && rulesCategoriesDue model.Rules.Categories) then
                        Cmd.map RulesMsg (Cmd.ofMsg Components.Rules.Types.LoadCategories)
                ]
            | _ -> Cmd.none

        // Scheitern die Settings, während die Kategorien auf sie warten, wird daraus
        // ein Fehlerzustand statt eines ewigen `Loading` (ledger-k9tq7).
        let ledgerAfterSettings =
            match settingsMsg with
            | Components.Settings.Types.SettingsLoaded (Error _) when model.Ledger.CategoriesAwaitSettings ->
                ledgerCategoriesFailed "Einstellungen konnten nicht geladen werden" model.Ledger
            | _ -> model.Ledger

        // Wartet das Quick-Add-Konto auf die Settings (`Loading`, ledger-pz028), füllt ihre Antwort es.
        let ledgerAfterSettings =
            match settingsMsg, ledgerAfterSettings.QuickAddAccount with
            | Components.Settings.Types.SettingsLoaded result, Loading ->
                { ledgerAfterSettings with QuickAddAccount = quickAddAccountFrom result }
            | _ -> ledgerAfterSettings

        // Wer fragt und wen er fragen kann, lesen Kassenbuch und Übersicht aus den Nutzern der Einstellungen (ledger-p2hd0).
        let users = Components.Settings.Users.questionUsers settingsModel'.Users
        let model' =
            { model with
                Settings = settingsModel'
                Ledger =
                    { ledgerAfterSettings with
                        Users = users
                        // Die Zeile „Jeden Monat erwarten“ im Detail liest die Payees der Einstellungen (budgeting-sctz7).
                        ExpectedPayees = Components.Settings.ExpectedIncomes.expectedPayees settingsModel'.ExpectedIncomes }
                Overview = { model.Overview with Me = users.Me; UsersLoad = users.Load } }

        // Eine Antwort der Karten ING und Consors ändert auch, was außerhalb der Einstellungen steht (banking-import-nqgt0):
        // „Zu tun“ auf der Übersicht, wenn Roman inzwischen dort ist, und die Konten der Seitenleiste.
        let bankCallCmd =
            if model.CurrentPage = Overview && Components.Settings.State.endsBankCall settingsMsg then
                Cmd.map OverviewMsg (Cmd.ofMsg Components.Overview.Types.ReloadRequested)
            elif Components.Settings.State.changesLedgerAccounts settingsMsg then
                Cmd.map OverviewMsg (Cmd.ofMsg Components.Overview.Types.SidebarNeedsAccounts)
            else Cmd.none

        // Ein Speichern scheiterte, dessen Formular nicht mehr offen ist (budgeting-sctz7).
        let incomeFailureCmd =
            match settingsMsg with
            | Components.Settings.Types.ExpectedIncomesMsg msg ->
                match Components.Settings.ExpectedIncomes.failedElsewhere msg model.Settings.ExpectedIncomes with
                | Some line -> Cmd.ofMsg (ShowFeedback (FeedbackSlot.ofNote (Guid.NewGuid()) (FailureLine.note line)))
                | None -> Cmd.none
            | _ -> Cmd.none
        // Ist Roman beim Speichern schon weitergegangen, zieht die gezeigte Seite nach (budgeting-wht0m). Sonst liest sie beim
        // Betreten.
        let incomeStandCmd =
            match settingsMsg with
            | Components.Settings.Types.ExpectedIncomesMsg msg when Components.Settings.ExpectedIncomes.changesBudgetStand msg ->
                if model.CurrentPage = Overview then
                    Cmd.map OverviewMsg (Cmd.ofMsg Components.Overview.Types.ReloadRequested)
                elif model.CurrentPage = Budget then
                    Cmd.map BudgetMsg (Cmd.ofMsg Components.Budget.Types.QuietReloadRequested)
                else Cmd.none
            | _ -> Cmd.none
        model', Cmd.batch [ Cmd.map SettingsMsg settingsCmd; syncCategoriesCmd; bankCallCmd; incomeFailureCmd; incomeStandCmd ]

    // ============================================
    // Sheet „Abrufen“ (banking-import-d0fey)
    // ============================================
    | FetchMsg fetchMsg ->
        let fetchModel', fetchCmd, externalMsg = Components.Fetch.State.update fetchMsg model.Fetch
        let model' = { model with Fetch = fetchModel' }
        let externalCmd = fetchExternalCmd model' externalMsg
        let faceCmd =
            match externalMsg with
            // Wartet die Comdirect auf die TAN, ist die ING schon importiert.
            | Components.Fetch.Types.FetchFinished _
            | Components.Fetch.Types.BankStatusMayHaveChanged -> budgetFaceNeededCmd ()
            | _ -> Cmd.none
        model', Cmd.batch [ Cmd.map FetchMsg fetchCmd; externalCmd; faceCmd ]

    // ============================================
    // Rules Component
    // ============================================
    | RulesMsg rulesMsg ->
        // Special handling for LoadCategories - parent needs to load them
        match rulesMsg with
        | Components.Rules.Types.LoadCategories ->
            // Die Auswahl der Kategorie kommt aus BBs Kategorienliste, ohne YNAB und ohne Budget (ynab-sync-t62zr).
            // Gelesen wird bei jedem Betreten der Seite „Regeln“ und bei jedem „Regel anlegen“, auch wenn schon Kategorien da
            // sind (budgeting-rfa0h): eine unter „Kategorien verwalten“ neu angelegte oder umbenannte Kategorie fehlte
            // sonst bis zum Neuladen der App. Ein vorhandener Stand bleibt bis zur Antwort stehen, ohne Ladezustand.
            // Jeder Start bekommt eine neue Nummer, die Antwort eines ersetzten Abrufs fällt weg.
            let withCategories categories generation awaitSettings =
                { model with
                    Rules =
                        { model.Rules with
                            Categories = categories
                            CategoriesGeneration = generation
                            CategoriesAwaitSettings = awaitSettings } }
            match model.Settings.Settings with
            | Success _ ->
                let generation = model.Rules.CategoriesGeneration + 1
                let cmd =
                    Cmd.OfAsync.either
                        ports.GetCategories
                        ()
                        (fun result -> RulesMsg (Components.Rules.Types.CategoriesLoaded (generation, result)))
                        (fun ex ->
                            RulesMsg (Components.Rules.Types.CategoriesLoaded (generation, Error (YnabError.NetworkError (Retry.failureText ex)))))
                let categories =
                    match model.Rules.Categories with
                    | Success _ -> model.Rules.Categories
                    | _ -> Loading
                withCategories categories generation false, cmd
            | Failure _ ->
                // Die Settings holen; sind sie da, lädt `SettingsLoaded` die Kategorien nach. Ein vorhandener Stand
                // bleibt stehen.
                withCategories
                    (RemoteData.lateFailure "Einstellungen konnten nicht geladen werden" model.Rules.Categories)
                    model.Rules.CategoriesGeneration
                    true,
                Cmd.map SettingsMsg (Cmd.ofMsg Components.Settings.Types.LoadSettings)
            // Die Settings laden noch: `SettingsLoaded` holt die Kategorien nach, auch über einem vorhandenen Stand.
            | NotAsked
            | Loading -> withCategories model.Rules.Categories model.Rules.CategoriesGeneration true, Cmd.none
        | _ ->
            let rulesModel', rulesCmd, externalMsg = Components.Rules.State.update rulesMsg model.Rules

            // Handle external messages from Rules component
            let externalCmd =
                match externalMsg with
                | Components.Rules.Types.NoOp -> Cmd.none
                | Components.Rules.Types.ShowFeedback (tone, action, detail) ->
                    Cmd.ofMsg (ShowFeedback (FeedbackSlot.message (Guid.NewGuid()) tone action detail))
                // „Alle in <Kategorie> im Kassenbuch“ (categorization-k57rh), wie „Im Kassenbuch zeigen“ im Report. Von „Regeln“ lädt
                // der Seitenwechsel eine geladene Liste nicht neu (`urlChangedPageCmd`), hier gilt ein neuer Filter.
                | Components.Rules.Types.ShowCategoryEntries (YnabCategoryId categoryId) ->
                    Cmd.batch [
                        Cmd.ofMsg (LedgerMsg (Components.Ledger.Types.PresetFilters (categoryEntriesFilters categoryId)))
                        if RemoteData.isSuccess model.Ledger.Accounts && RemoteData.isSuccess model.Ledger.Entries then
                            Cmd.ofMsg (LedgerMsg Components.Ledger.Types.BookingsScrollDropped)
                            pageLoadCmd Ledger
                        Cmd.ofMsg (NavigateTo Ledger)
                    ]

            { model with Rules = rulesModel' }, Cmd.batch [ Cmd.map RulesMsg rulesCmd; externalCmd ]

    // ============================================
    // Ledger Component (Kassenbuch)
    // ============================================
    // Das Quick-Add-Konto steht in den Settings, die der Root schon hält (ledger-pz028). Sind sie noch nicht da,
    // wartet es als `Loading` auf `SettingsLoaded`; ein `LoadSettings` nur, wenn keines läuft.
    | LedgerMsg Components.Ledger.Types.LoadQuickAddAccount ->
        match model.Settings.Settings with
        | Success settings ->
            { model with Ledger = { model.Ledger with QuickAddAccount = quickAddAccountFrom (Ok settings) } }, Cmd.none
        | settings ->
            let cmd =
                if RemoteData.isLoading settings then Cmd.none
                else Cmd.map SettingsMsg (Cmd.ofMsg Components.Settings.Types.LoadSettings)
            { model with Ledger = { model.Ledger with QuickAddAccount = Loading } }, cmd

    | LedgerMsg Components.Ledger.Types.EnsureCategoriesFresh ->
        if Components.Ledger.Types.categoriesReloadDue model.Ledger DateTime.Now then
            pagesUpdateWith ports (LedgerMsg Components.Ledger.Types.LoadCategories) model
        else
            model, Cmd.none

    | LedgerMsg Components.Ledger.Types.LoadCategories ->
        // Die Kategorienauswahl der Filterleiste (ledger-j8xq4) wartet auf die
        // Settings, derselbe Abfangpunkt wie `Rules`s `LoadCategories` oben. YNAB
        // und ein Standard-Budget braucht sie nicht mehr: die Kategorien kommen
        // aus BBs Kategorienliste (ynab-sync-t62zr). Anders als bei `Rules` (dort ein reines
        // `YnabCategory list` ohne Ladezustand) trägt `Ledger.Categories` ein
        // `RemoteData`, das `isPageReady` abfragt: der Ladezustand wird deshalb
        // hier gesetzt, nicht erst über den (in der Praxis unerreichbaren) inneren
        // `LoadCategories`-Zweig von `Components.Ledger.State.update`.
        match model.Settings.Settings with
        | Success _ ->
            // Jeder Start bekommt eine neue Nummer und ersetzt einen laufenden Abruf: dessen
            // Antwort fällt weg (ledger-pfhdq).
            let generation = model.Ledger.CategoriesGeneration + 1
            let cmd =
                Cmd.OfAsync.either
                    ports.GetCategories
                    ()
                    (fun result ->
                        LedgerMsg (Components.Ledger.Types.CategoriesLoaded (generation, result |> Result.mapError ynabErrorText)))
                    (fun ex -> LedgerMsg (Components.Ledger.Types.CategoriesLoaded (generation, Error (Retry.failureText ex))))
            // Ein vorhandener Stand bleibt sichtbar, bis der neue da ist (ledger-kwwxz).
            let categories =
                match model.Ledger.Categories with
                | Success _ -> model.Ledger.Categories
                | _ -> Loading
            let ledger =
                { model.Ledger with
                    Categories = categories
                    CategoriesFetch = Components.Ledger.Types.CategoriesFetching generation
                    CategoriesGeneration = generation
                    CategoriesAwaitSettings = false }
            { model with Ledger = ledger }, cmd
        | settings ->
            // Settings fehlen oder sind gescheitert (ledger-k9tq7, Befund 2026-10-24):
            // nicht still aufgeben, sondern auf die Settings warten. Läuft ihre Abfrage
            // schon (`Loading`), kein zweites `LoadSettings`.
            let cmd =
                if RemoteData.isLoading settings then Cmd.none
                else Cmd.map SettingsMsg (Cmd.ofMsg Components.Settings.Types.LoadSettings)
            { model with Ledger = { model.Ledger with Categories = Loading; CategoriesAwaitSettings = true } }, cmd

    | LedgerMsg ledgerMsg ->
        // Was „Neue Buchung“ beim Anlegen, Scheitern und Schließen tut, entscheidet die Seite, auf der die Nachricht
        // ankommt (ledger-s1weh, ledger-p2pgd).
        let ledgerBefore = Components.Ledger.State.captureShownAt (capturePlace model.CurrentPage) model.Ledger
        let ledgerModel', ledgerCmd, externalMsg = Components.Ledger.State.update ledgerMsg ledgerBefore

        let externalCmd =
            match externalMsg with
            | Components.Ledger.Types.NoOp -> Cmd.none
            | Components.Ledger.Types.ShowToast (message, toastType) -> Cmd.ofMsg (ShowToast (message, toastType))
            | Components.Ledger.Types.ShowToastWithAction (message, toastType, action) ->
                Cmd.ofMsg (ShowToastWithAction (message, toastType, action))
            | Components.Ledger.Types.PostFeedback note -> Cmd.ofMsg (ShowFeedback (FeedbackSlot.ofNote (Guid.NewGuid()) note))
            | Components.Ledger.Types.WithdrawFeedback (note, instead) -> Cmd.ofMsg (WithdrawFeedback (note, instead))
            | Components.Ledger.Types.LeaveReview -> Cmd.ofMsg (NavigateTo Overview)
            // „Regel anlegen“ an einer Buchung (ledger-hg5m5): das Formular der Seite „Regeln“, vorbelegt; die Auswahl
            // der Kategorie braucht die Kategorien dieser Seite.
            | Components.Ledger.Types.OpenRuleForEntry (entryId, entry, categoryId) ->
                Cmd.batch [
                    Cmd.ofMsg (RulesMsg (Components.Rules.Types.EntryRuleRequested (entryId, entry, categoryId)))
                    Cmd.ofMsg (RulesMsg Components.Rules.Types.LoadCategories)
                ]
            // „Jeden Monat erwarten“ an einer Buchung (budgeting-sctz7): das Formular der Einstellungen, an der Buchung gezeigt.
            | Components.Ledger.Types.OpenExpectedIncomeForEntry entry ->
                Cmd.ofMsg (SettingsMsg (Components.Settings.Types.ExpectedIncomesMsg (Components.Settings.ExpectedIncomes.EntryRequested entry)))
            // „Zur Buchung ›“ am Hinweis „Kauf oder Verkauf nicht zugeordnet“ (ledger-qj7tk): die Route der Buchung.
            | Components.Ledger.Types.OpenEntry entryId -> Cmd.ofMsg (NavigateTo (LedgerEntry entryId))

        let closedByUser =
            match ledgerMsg with
            | Components.Ledger.Types.CloseDetail -> true
            // Esc in der Frage zur angefangenen Buchung schließt nur sie: das Kassenbuch bleibt (ledger-p2pgd).
            | Components.Ledger.Types.EscapePressed -> model.Ledger.CaptureQuestion.IsNone
            | _ -> false

        let routeOpen (ledger: Components.Ledger.Types.Model) =
            ledger.DetailFor.IsSome || ledger.PendingRouteEntry.IsSome
        let detailId (ledger: Components.Ledger.Types.Model) = ledger.DetailFor |> Option.map (fun d -> d.Id)

        let routeCmd =
            match
                entryRouteExit
                    model.CurrentPage
                    (routeOpen model.Ledger)
                    (routeOpen ledgerModel')
                    closedByUser
                    (Components.Budget.Inspector.returnPending model.Budget)
                    (Components.Ledger.Types.routeEntryLoadFailed model.Ledger.PendingRouteEntry ledgerMsg)
            with
            | StayOnRoute ->
                match
                    entryRouteFollow model.CurrentPage (detailId model.Ledger) (detailId ledgerModel') ledgerModel'.PendingRouteEntry
                with
                | Some entryId -> Cmd.ofMsg (NavigateTo (LedgerEntry entryId))
                | None -> Cmd.none
            | BackToBudget -> Cmd.navigateBack ()
            | ToLedgerList -> Cmd.ofMsg (NavigateTo Ledger)

        // Nach dem Erfassen aus der Übersicht (ledger-s1weh) und nach seinem „Rückgängig“ bleibt man dort; „Zu tun“,
        // Zähler und neueste Buchungen ziehen nach. Auch nach einem Fehlschlag: ging nur die Antwort verloren, steht die
        // Buchung im Kassenbuch (ledger-h5d5q). Ebenso nach der späten Antwort eines Befehls zur Rückfrage, dessen Seite schon
        // verlassen ist: sonst bliebe „1 Frage an dich“ stehen (ledger-g6jy5).
        // Eine späte Antwort, die Geld oder Kategorie ändert, lädt die Übersicht neu und liest im Budget den Monat still neu
        // (`changesBudgetStand`, ledger-k479r).
        let lateCmd =
            let budgetStand = Components.Ledger.State.changesBudgetStand ledgerMsg
            match ledgerMsg with
            | Components.Ledger.Types.CaptureSubmitted _
            | Components.Ledger.Types.QuestionAnswered _
            | Components.Ledger.Types.QuestionUndone _
            | Components.Ledger.Types.QuestionBatchDone _
            | Components.Ledger.Types.QuestionBatchUndone _ when model.CurrentPage = Overview ->
                Cmd.map OverviewMsg (Cmd.ofMsg Components.Overview.Types.ReloadRequested)
            | _ when budgetStand && model.CurrentPage = Overview ->
                Cmd.map OverviewMsg (Cmd.ofMsg Components.Overview.Types.ReloadRequested)
            // Seitenleiste und Kopf des Kassenbuchs zeigen die Zahl „zu prüfen“ auf jeder Seite (ledger-q8a02). Das
            // Neuladen oben bringt sie schon mit.
            | _ ->
                Cmd.batch [
                    if budgetStand && model.CurrentPage = Budget then
                        Cmd.map BudgetMsg (Cmd.ofMsg Components.Budget.Types.QuietReloadRequested)
                    if Components.Ledger.State.changesReviewStand ledgerMsg then
                        Cmd.map OverviewMsg (Cmd.ofMsg Components.Overview.Types.CountsNeeded)
                ]

        // Ein Formular aus einer Buchung schließt, wenn das Kassenbuch sie nicht mehr zeigt (ledger-hg5m5, budgeting-sctz7),
        // und wenn an ihr das andere aufgeht: beide teilen sich einen Platz.
        let shownEntry = detailId ledgerModel'
        let ruleEntry, incomeEntry =
            match externalMsg with
            | Components.Ledger.Types.OpenRuleForEntry _ -> shownEntry, None
            | Components.Ledger.Types.OpenExpectedIncomeForEntry _ -> None, shownEntry
            | _ -> shownEntry, shownEntry
        { model with
            Ledger = ledgerModel'
            Rules = Components.Rules.State.followEntry ruleEntry model.Rules
            Settings =
                { model.Settings with
                    ExpectedIncomes = Components.Settings.ExpectedIncomes.followEntry incomeEntry model.Settings.ExpectedIncomes }
            Overview = syncNavAccounts model.Ledger ledgerMsg model.Overview },
        Cmd.batch [ Cmd.map LedgerMsg ledgerCmd; externalCmd; routeCmd; lateCmd ]

    | OverviewMsg overviewMsg ->
        let overview', cmd = Components.Overview.State.update overviewMsg model.Overview
        // Ein gescheitertes Speichern der Pins steht am Ort, nie als Toast (budgeting-p3sk0): bei offenem Kategorie-Detail
        // in dessen Zeile, sonst auf der Übersicht (`Overview.Types.pinErrorShown`).
        match Components.Overview.State.pinSaveNotice overviewMsg model.Overview with
        | Some fault when model.CurrentPage = Budget && Components.Budget.State.sheetOpen model.Budget ->
            let tone =
                match fault with
                | Components.Budget.Categories.SaveRefused _ -> Components.Budget.Types.LineError
                | Components.Budget.Categories.SaveLost _ -> Components.Budget.Types.LineWarning
            { model with
                Overview = { overview' with PinError = None }
                Budget =
                    { model.Budget with
                        SheetLine = Some { Tone = tone; Text = Components.Budget.Categories.notSavedText fault; Undo = None } } },
            Cmd.map OverviewMsg cmd
        | _ ->
            // Die Hinweise der Depots brauchen die Wertpapierkonten (ledger-t0na2). `LoadBankComparison` lädt die
            // Depot-Ansichten der Konten, die das Kassenbuch kennt; nennt die Übersicht andere (Kassenbuch nie offen, Depot
            // neu gewählt), laden sie hier. Auf jeder Seite, die Seitenleiste zeigt sie überall; das Kassenbuch lädt selbst.
            let ledger, depotCmd =
                match overviewMsg with
                | Components.Overview.Types.AccountsLoaded (request, Ok accounts) when
                    request = model.Overview.AccountsRequest
                    && not (isLedgerPage model.CurrentPage)
                    && model.Ledger.BankComparison <> NotAsked
                    ->
                    let securities = Components.Ledger.State.securitiesAccountIds (Success accounts)
                    if securities = Components.Ledger.State.securitiesAccountIds model.Ledger.Accounts then model.Ledger, Cmd.none
                    else Components.Ledger.State.startDepotViews securities model.Ledger
                | _ -> model.Ledger, Cmd.none
            { model with Overview = overview'; Ledger = ledger },
            Cmd.batch [ Cmd.map OverviewMsg cmd; Cmd.map LedgerMsg depotCmd ]

    // „Im Kassenbuch zeigen“ im Report (budgeting-rp097): das Kassenbuch in „Alle im Budget“ mit Kategorie (oder Chip „Ohne
    // Kategorie“), Zeitraum und Suche des Betrags; die übrigen Filter und Chips sind zurückgesetzt. Ein neuer Eintrag im
    // Verlauf: Zurück führt auf die Reports.
    | ReportsMsg Components.Reports.Types.ShowDrillInLedger ->
        match model.Reports.Drill |> Option.bind Components.Reports.Types.ledgerFilters with
        | Some filters ->
            let model', cmd = pagesUpdateWith ports (LedgerMsg (Components.Ledger.Types.PresetFilters filters)) model
            model', Cmd.batch [ cmd; Cmd.ofMsg (NavigateTo Ledger) ]
        | None -> model, Cmd.none

    | ReportsMsg (Components.Reports.Types.OpenDrillEntry entryId) -> model, Cmd.ofMsg (NavigateTo (LedgerEntry entryId))

    // „Kategorie „X“ im Budget ›“ im Detail eines Steckbriefs (factsheets-zpdet): das Budget im laufenden Monat, Detail
    // der Kategorie im Tab Geld. Die Seite Steckbriefe bleibt, wie sie ist, für den Rückweg.
    | FactsheetsMsg (Components.Factsheets.Types.ShowCategoryInBudget categoryId) ->
        let pushed = pushJump Budget model
        let model', cmd =
            pagesUpdateWith ports (BudgetMsg (Components.Budget.Types.EnterWithAction (Components.Budget.Types.OpenFromFactsheet categoryId))) pushed
        model', Cmd.batch [ cmd; Cmd.ofMsg (NavigateTo Budget) ]

    // „Buchungen der Kategorie ›“: das Kassenbuch in „Alle im Budget“, nur diese Kategorie, über alle Monate. Weg wie
    // „Im Kassenbuch zeigen“ im Report.
    | FactsheetsMsg (Components.Factsheets.Types.ShowCategoryEntries categoryId) ->
        let pushed = pushJump Ledger model
        let model', cmd =
            pagesUpdateWith ports (LedgerMsg (Components.Ledger.Types.PresetFilters (categoryEntriesFilters categoryId))) pushed
        model', Cmd.batch [ cmd; Cmd.ofMsg (NavigateTo Ledger) ]

    | BudgetFaceMsg faceMsg ->
        let budgetFace, cmd = BudgetFace.update ports.BudgetFace faceMsg model.BudgetFace
        { model with BudgetFace = budgetFace }, Cmd.map BudgetFaceMsg cmd

    | FactsheetsMsg factsheetsMsg ->
        let factsheets', cmd = Components.Factsheets.State.update factsheetsMsg model.Factsheets
        { model with Factsheets = factsheets' }, Cmd.map FactsheetsMsg cmd

    | ReportsMsg reportsMsg ->
        let reports', cmd = Components.Reports.State.update reportsMsg model.Reports
        { model with Reports = reports' }, Cmd.map ReportsMsg cmd

    // Ein Konto der Liste im Report „Vermögen“: das Kassenbuch mit diesem Konto, Zurück führt auf den Report.
    | WealthMsg (Components.Reports.WealthTypes.OpenAccount accountId) ->
        model, Cmd.ofMsg (OpenLedgerAccount (Components.Ledger.Types.OneAccount accountId))

    | WealthMsg wealthMsg ->
        let wealth', cmd = Components.Reports.WealthState.update wealthMsg model.Wealth
        { model with Wealth = wealth' }, Cmd.map WealthMsg cmd

    // „… im Kassenbuch zeigen“ im Report „Ausgabenentwicklung“: das Kassenbuch in „Alle im Budget“ mit genau der Kategorie
    // (oder dem Chip „Ohne Kategorie“) und dem Zeitraum. Ein neuer Eintrag im Verlauf: Zurück führt auf den Report.
    | TrendMsg (Components.Reports.TrendTypes.ShowInLedger side) ->
        match Components.Reports.TrendTypes.ledgerFilters model.Trend side with
        | Some filters ->
            let model', cmd = pagesUpdateWith ports (LedgerMsg (Components.Ledger.Types.PresetFilters filters)) model
            model', Cmd.batch [ cmd; Cmd.ofMsg (NavigateTo Ledger) ]
        | None -> model, Cmd.none

    | TrendMsg (Components.Reports.TrendTypes.OpenBooking entryId) -> model, Cmd.ofMsg (NavigateTo (LedgerEntry entryId))

    | TrendMsg trendMsg ->
        let trend', cmd = Components.Reports.TrendState.update trendMsg model.Trend
        { model with Trend = trend' }, Cmd.map TrendMsg cmd

    | OpenPinnedCategory categoryId ->
        let model', cmd =
            pagesUpdateWith ports (BudgetMsg (Components.Budget.Types.EnterWithAction (Components.Budget.Types.OpenPinnedFromOverview categoryId))) model
        model', Cmd.batch [ cmd; Cmd.ofMsg (NavigateTo Budget) ]

    | NavigateFromMenu page ->
        let cleared, clearCmd = clearJumps model
        cleared, Cmd.batch [ clearCmd; Cmd.ofMsg (NavigateTo page) ]

    | OpenLedgerAccountFromMenu filter ->
        let cleared, clearCmd = clearJumps model
        cleared, Cmd.batch [ clearCmd; Cmd.ofMsg (OpenLedgerAccount filter) ]

    | JumpFromInspector target ->
        // Das Budget wartet auf die Rückkehr: Monat, Kategorie und Tab stehen danach wieder da (`ReturnPending`).
        let pushed = pushJump Factsheets model
        let factsheets, _ = Components.Factsheets.State.update (Components.Factsheets.Types.EnterWith target) pushed.Factsheets
        { pushed with
            Budget = Components.Budget.Inspector.leaveForEntry pushed.Budget
            Factsheets = factsheets },
        Cmd.ofMsg (NavigateTo Factsheets)

    | JumpBack ->
        match jumpBackOn model.CurrentPage model.Linking.Jumps with
        // Nach einem Umweg („Regeln“, „Kategorien verwalten“) führte ein Schritt zurück auf den Umweg
        // (factsheets-rrdhb). `afterPageChange` nimmt den Sprung in beiden Fällen vom Stapel.
        | Some jump when List.tryHead model.Linking.Trail.Before <> Some jump.Origin -> model, Cmd.ofMsg (NavigateTo jump.Origin)
        | _ -> model, Cmd.navigateBack ()

    | LoadInspectorFactsheets today ->
        let version = model.Linking.FactsheetsVersion + 1
        let pending = ports.LoadFactsheetOverview ()
        { model with
            Linking =
                { model.Linking with
                    // Ein geladener Stand bleibt beim Nachlesen stehen, die Zeile springt nicht.
                    Factsheets =
                        match model.Linking.Factsheets with
                        | Success _ as loaded -> loaded
                        | _ -> Loading
                    FactsheetsToday = today
                    FactsheetsVersion = version } },
        Cmd.OfAsync.either (fun () -> pending) () (fun result -> InspectorFactsheetsLoaded (version, result)) (fun ex ->
            InspectorFactsheetsLoaded (version, Error (Retry.failureText ex)))

    | InspectorFactsheetsLoaded (version, _) when version <> model.Linking.FactsheetsVersion -> model, Cmd.none
    | InspectorFactsheetsLoaded (_, result) ->
        // Scheitert das Lesen, fehlt die Zeile ohne Meldung; Tabs und Knöpfe bleiben bedienbar. Scheitert ein Nachlesen,
        // bleibt der geladene Stand mit seiner Zeile stehen, die Tabs springen nicht.
        let read =
            match result, model.Linking.Factsheets with
            | Ok overview, _ -> Success overview
            | Error _, (Success _ as loaded) -> loaded
            | Error message, _ -> Failure message
        { model with Linking = { model.Linking with Factsheets = read } }, Cmd.none

    | TogglePinFromInspector categoryId ->
        match model.Overview.Pins with
        | Success _ ->
            // Der Tipp ist die nächste Aktion im Sheet: eine stehende Zeile (etwa ein früheres „Nicht gespeichert“) endet.
            pagesUpdateWith ports (OverviewMsg (Components.Overview.Types.PinToggled categoryId)) { model with Budget = Components.Budget.Moves.endSheetLines model.Budget }
        | _ -> model, Cmd.none

    | OpenLedgerAccount filter ->
        let ledgerMsg =
            if isLedgerPage model.CurrentPage then Components.Ledger.Types.SelectFilter filter
            // Von „Regeln“ mit geladener Liste: wie im Kassenbuch, die Liste lädt mit dem neuen Konto.
            elif model.CurrentPage = LedgerRules && RemoteData.isSuccess model.Ledger.Accounts then
                Components.Ledger.Types.SelectFilter filter
            else Components.Ledger.Types.PresetFilter filter
        let model', cmd = pagesUpdateWith ports (LedgerMsg ledgerMsg) model
        model', Cmd.batch [ cmd; (if model.CurrentPage = Ledger then Cmd.none else Cmd.ofMsg (NavigateTo Ledger)) ]

    | OpenBudgetOverdrawn ->
        let model', cmd =
            pagesUpdateWith ports (BudgetMsg (Components.Budget.Types.EnterWithFilter Components.Budget.Types.OverdrawnOnly)) model
        model', Cmd.batch [ cmd; Cmd.ofMsg (NavigateTo Budget) ]

    | OpenOverviewTodo target ->
        let toLedger preset =
            let model', cmd = pagesUpdateWith ports (LedgerMsg (Components.Ledger.Types.PresetQuickFilter preset)) model
            model', Cmd.batch [ cmd; Cmd.ofMsg (NavigateTo Ledger) ]
        let toBudget action =
            let model', cmd = pagesUpdateWith ports (BudgetMsg (Components.Budget.Types.EnterWithAction action)) model
            model', Cmd.batch [ cmd; Cmd.ofMsg (NavigateTo Budget) ]
        match target with
        | Components.Overview.Types.TodoMyQuestions -> model, Cmd.ofMsg (NavigateTo Questions)
        | Components.Overview.Types.TodoReview -> model, Cmd.ofMsg (NavigateTo Review)
        | Components.Overview.Types.TodoQuestions asked -> toLedger (Components.Ledger.Types.PresetQuestionFor asked)
        | Components.Overview.Types.TodoBalance _
        | Components.Overview.Types.TodoExpected -> toBudget Components.Budget.Types.BalanceFromOverview
        | Components.Overview.Types.TodoCoverAll -> toBudget Components.Budget.Types.CoverAllFromOverview
        | Components.Overview.Types.TodoCover categoryId ->
            toBudget (Components.Budget.Types.CoverFromOverview categoryId)
        | Components.Overview.Types.TodoApplyTargets -> toBudget Components.Budget.Types.ApplyTargetsFromOverview
        | Components.Overview.Types.TodoDistribute -> model, Cmd.ofMsg (NavigateTo Budget)
        // Die Einstellungen an der Karte ING (Anker `ingCardAnchor`, banking-import-n4z2a): die Seite rollt sie ins Bild.
        | Components.Overview.Types.TodoIngBlocked _ ->
            let model', cmd = pagesUpdateWith ports (SettingsMsg Components.Settings.Types.RevealIngCardRequested) model
            model', Cmd.batch [ cmd; Cmd.ofMsg (NavigateTo Settings) ]
        // Ebenso die Karte Consors. Steht die Seite schon auf Einstellungen, lädt sie nicht neu: die Karte liest nach, damit
        // „TAN eingeben“ immer zu einem TAN-Feld führt (banking-import-nqgt0).
        | Components.Overview.Types.TodoConsorsBlocked _
        | Components.Overview.Types.TodoConsorsTan ->
            let model', cmd = pagesUpdateWith ports (SettingsMsg Components.Settings.Types.RevealConsorsCardRequested) model
            let follow =
                if model.CurrentPage = Settings then Cmd.map SettingsMsg (Cmd.ofMsg Components.Settings.Types.RereadBankViews)
                else Cmd.ofMsg (NavigateTo Settings)
            model', Cmd.batch [ cmd; follow ]

    | CaptureFromOverview ->
        // Das Formular braucht Konten und Stände des Kassenbuchs; war es noch nicht offen, laden sie jetzt.
        let ledger = model.Ledger
        let loads =
            [ match ledger.Accounts with
              | Success _ | Loading -> ()
              | _ -> LedgerMsg Components.Ledger.Types.LoadAccounts
              match ledger.Balances with
              | Success _ | Loading -> ()
              | _ -> LedgerMsg Components.Ledger.Types.LoadBalances ]
        let model', cmd = pagesUpdateWith ports (LedgerMsg Components.Ledger.Types.OpenCaptureUnfiltered) model
        model', Cmd.batch (cmd :: (loads |> List.map Cmd.ofMsg))

    | FetchFromBank ->
        // Ein Auftrag: das Sheet liest zuerst die Sitzung und startet nur, wenn keine läuft.
        model, Cmd.ofMsg (FetchMsg Components.Fetch.Types.Opened)

    | BudgetMsg budgetMsg ->
        let budgetModel', budgetCmd, externalMsg = Components.Budget.State.update budgetMsg model.Budget

        let externalCmd =
            match externalMsg with
            | Components.Budget.Types.NoOp -> Cmd.none
            | Components.Budget.Types.ShowToast (message, toastType) -> Cmd.ofMsg (ShowToast (message, toastType))
            | Components.Budget.Types.ShowToastWithAction (message, toastType, action) ->
                Cmd.ofMsg (ShowToastWithAction (message, toastType, action))
            // `Budget.update` löst eine Meldung mit Ort selbst auf (`routeSheetLine`, budgeting-gtrgk), hier kommt keine an.
            | Components.Budget.Types.ShowLine _
            | Components.Budget.Types.ShowCategoryLine _ -> Cmd.none
            | Components.Budget.Types.JumpToEntry entryId -> Cmd.ofMsg (NavigateTo (LedgerEntry entryId))
            | Components.Budget.Types.ShowGeneralHistory -> Cmd.ofMsg (NavigateTo BudgetHistory)
            | Components.Budget.Types.ShowTargetCheck -> Cmd.ofMsg (NavigateTo BudgetTargetCheck)
            | Components.Budget.Types.ShowBudgetPage -> Cmd.ofMsg (NavigateTo Budget)
            | Components.Budget.Types.StepBackToBudgetPage -> Cmd.navigateBack ()
            | Components.Budget.Types.ShowCategoryAdmin -> Cmd.ofMsg (NavigateTo BudgetCategories)
            // Wie „Im Kassenbuch zeigen“ im Report (`ShowDrillInLedger`): Filter setzen, dann zum Kassenbuch.
            | Components.Budget.Types.ShowUncategorizedInLedger month ->
                match Components.Ledger.Types.uncategorizedInMonth month with
                | Some filters ->
                    Cmd.batch [ Cmd.ofMsg (LedgerMsg (Components.Ledger.Types.PresetFilters filters)); Cmd.ofMsg (NavigateTo Ledger) ]
                | None -> Cmd.none
            | Components.Budget.Types.ShowExpectedIncomes add ->
                Cmd.batch [
                    Cmd.ofMsg (SettingsMsg (Components.Settings.Types.RevealExpectedIncomesRequested add))
                    Cmd.ofMsg (NavigateTo Settings)
                ]

        { model with Budget = budgetModel' }, Cmd.batch [ Cmd.map BudgetMsg budgetCmd; externalCmd ]

/// Hat diese Nachricht das Budget geändert, oder kann sie es? Dann liest Buddys Gesicht auf jeder Seite neu. Den Abruf der
/// Bank erkennt der Zweig `FetchMsg` an seinem Ergebnis.
let budgetMayHaveChanged (msg: Msg) : bool =
    match msg with
    | LedgerMsg ledgerMsg -> Components.Ledger.State.changesBudgetStand ledgerMsg
    | BudgetMsg budgetMsg -> Components.Budget.State.changesBudget budgetMsg
    | SettingsMsg (Components.Settings.Types.ExpectedIncomesMsg incomesMsg) ->
        Components.Settings.ExpectedIncomes.changesBudgetStand incomesMsg
    | _ -> false

/// Der Monat, den eine Seite mit dieser Nachricht liest.
let private monthRead (msg: Msg) : Shared.Budgeting.BudgetMonth option =
    match msg with
    | OverviewMsg (Components.Overview.Types.MonthLoaded (_, Ok month))
    | BudgetMsg (Components.Budget.Types.Loaded (_, Ok month))
    | BudgetMsg (Components.Budget.Types.Reloaded (_, Ok month)) -> Some month
    | _ -> None

/// `pagesUpdateWith`, danach zieht Buddys Gesicht nach (design-system-de2yr): eine Stelle für alle Seiten.
let updateWith (ports: UpdatePorts) (msg: Msg) (model: Model) : Model * Cmd<Msg> =
    let model', cmd = pagesUpdateWith ports msg model
    let follow (faceMsg: BudgetFace.Msg) =
        let budgetFace, faceCmd = BudgetFace.update ports.BudgetFace faceMsg model'.BudgetFace
        { model' with BudgetFace = budgetFace }, Cmd.batch [ cmd; Cmd.map BudgetFaceMsg faceCmd ]
    match msg, monthRead msg with
    | VisibilityChanged (now, today), _ -> follow (BudgetFace.Refresh (now, today))
    | _, Some month -> follow (BudgetFace.MonthSeen month)
    | _ when budgetMayHaveChanged msg -> model', Cmd.batch [ cmd; budgetFaceNeededCmd () ]
    | _ -> model', cmd

/// Der Live-Port: der Abruf über den Remoting-Proxy mit Wiederholung bei Netzfehlern. Die
/// Lambda greift erst beim Aufruf auf `Api.bookingSettings` zu, nicht beim Bau des Ports.
let livePorts : UpdatePorts =
    { GetCategories =
        // Aus BBs Kategorienliste (budgeting-h5n8x), ohne Budget-Id (ynab-sync-km6rx).
        fun () -> Retry.reading Api.bookingSettings.getCategories ()
      LoadFactsheetOverview = Components.Factsheets.State.livePorts.LoadOverview
      BudgetFace = BudgetFace.livePorts }

let update (msg: Msg) (model: Model) : Model * Cmd<Msg> = updateWith livePorts msg model
