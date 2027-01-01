/// Die Übersicht (design-system-k6kfw, ADR 0087 Punkt 9): Einstieg der App mit Kopf, „Zu tun“ (ledger-s1weh), Monat,
/// Konten (Handy) und den neuesten Buchungen (PC), dazu „Angepinnt“ (budgeting-w9yt4).
module Components.Overview.Types

open System
open Shared.Domain
open Shared.Budgeting
open Types

/// Wie viele Buchungen unter „Neueste Buchungen“ stehen (Prototyp `homeDesk`).
let recentCount = 6

/// Das Sheet „Angepinnt“ (budgeting-w9yt4): Suchbegriff und die markierte Zeile der Liste (Pfeile am PC).
type PinSheet = {
    Query: string
    /// Stelle in der gefilterten Liste aller aktiven Kategorien (`pinSheetRows`).
    Marked: int
}

/// Das Leuchten neu angepinnter Kategorien im Block „Angepinnt“ (budgeting-p3sk0, Skizze `.flash-row`). `Count` zählt
/// jedes Leuchten: das Ende eines älteren nimmt ein neueres nicht ab, und ein neues baut die Zeilen neu auf.
type PinFlash = { Ids: Set<Guid>; Count: int }

type Model = {
    /// Der laufende Monat für den Block „Monat“.
    Month: RemoteData<BudgetMonth>
    /// Die jüngsten Buchungen über alle Konten, neueste zuerst.
    Recent: RemoteData<LedgerEntryView list>
    /// Die zu prüfenden Buchungen über alle Konten, aus derselben Antwort wie `Recent` (ledger-s1weh).
    NeedsReviewCount: int
    /// Die Buchungen mit offener Frage über alle Konten und Nutzer, die älteste Frage zuerst (ledger-g6jy5).
    Questions: RemoteData<LedgerEntryView list>
    /// Die Nummer der jüngsten Anfrage der offenen Fragen, wie `RecentRequest`.
    QuestionsRequest: int
    /// Der Nutzer dieses Geräts. Der Haupt-State hält ihn auf dem Stand der Einstellungen.
    Me: UserId option
    /// Wie es um die Liste der Nutzer steht, aus derselben Quelle. Scheiterte sie, ist `Me` nicht geprüft (`knownMe`).
    UsersLoad: UsersLoad
    /// Die Nummer der jüngsten Anfrage der neuesten Buchungen samt Zählern. Jede Auslösestelle zählt hoch, eine
    /// Antwort mit älterer Nummer wird verworfen: sonst setzte eine langsame alte Antwort den Stand zurück.
    RecentRequest: int
    /// Dasselbe für die Quellen von „Zu tun“ (Sync-Historie, Sperre der ING).
    TodoSourcesRequest: int
    /// Dasselbe für den Monat: Betreten und „Erneut laden“ zählen hoch, das Lesen trägt die Nummer. Sonst überschriebe
    /// die Antwort eines älteren Lesens einen neuer gelesenen Monat.
    MonthRequest: int
    /// Wann der Monat zuletzt gelesen wurde. Danach entscheidet der Vordergrund, ob die Übersicht nachlädt
    /// (`foregroundReloadDue`, ledger-etfe2).
    MonthLoadedAt: DateTime option
    /// Wie lange der jüngste bekannte Import über beide Banken her ist, etwa „vor 2 Std.“. `None` ohne bekannten Import.
    ImportStand: string option
    /// Je Bank mit bekanntem Import, wie lange er her ist, ING zuerst (`lastImportByBank`). Leer ohne bekannten Import.
    ImportStands: (ImportBank * string) list
    /// Die Sperre der ING nach einer Anmeldeablehnung (ADR 0102 Punkt 6), aus den Einstellungen. `None` ohne Sperre oder
    /// solange die Einstellungen nicht gelesen sind.
    IngLoginBlock: BankLoginBlock option
    /// Die Sicht von Consors aus denselben Einstellungen (banking-import-nqgt0): Sperre und „TAN nötig“ stehen in „Zu tun“.
    Consors: ConsorsSettingsView option
    /// Die Konten der Seitenleiste und des Abschnitts „Konten“. Sie laden beim Start der App, weil die
    /// Seitenleiste am PC auf jeder Seite steht.
    Accounts: RemoteData<LedgerAccountsView>
    /// Die Kontostände dazu. Lädt das Kassenbuch neue Stände, zieht die Wurzel sie hier nach.
    Balances: RemoteData<LedgerAccountBalanceView list>
    /// Die Nummer der jüngsten Anfrage der Konten (ledger-dgf6p). Betreten und `SidebarNeedsAccounts` zählen hoch, ebenso
    /// die Wurzel, wenn sie frischere Konten aus dem Kassenbuch übernimmt (`syncNavAccounts`): eine Antwort mit älterer
    /// Nummer wird verworfen.
    AccountsRequest: int
    /// Dasselbe für die Kontostände.
    BalancesRequest: int
    /// Der Kalendertag (Europe/Berlin) beim letzten Betreten. Monat und neueste Buchungen rechnen damit, die View
    /// liest keine Uhr. Vor dem ersten Betreten zeigt die Übersicht nichts, das ihn braucht.
    Today: DateTime
    /// Die angepinnten Kategorien in BBs gespeicherter Folge (budgeting-w9yt4), auch deaktivierte und gelöschte: die
    /// Anzeige blendet sie aus, die Id behält ihren Platz. Das Kategorie-Detail im Budget liest sie mit.
    Pins: RemoteData<Guid list>
    /// Die Nummer des jüngsten Lesens der Pins. Jedes Lesen und jede Änderung zählt hoch: eine Antwort mit älterer
    /// Nummer ist überholt und überschreibt keinen Pin, den Roman inzwischen umgeschaltet hat.
    PinsRead: int
    /// Der zuletzt bestätigte Stand: gelesen oder gespeichert. Scheitert das Speichern, springt die Anzeige hierhin.
    PinsConfirmed: Guid list
    /// Die Liste, deren Speichern gerade läuft. Es läuft höchstens eines: eine Änderung währenddessen wartet und geht
    /// nach der Antwort als ganze Liste hinterher, so kommen die Listen in ihrer Folge beim Server an.
    PinsSaving: Guid list option
    /// Das Sheet „Angepinnt“, `None` solange es zu ist.
    PinSheet: PinSheet option
    /// BBs Reihenfolge der Kategorien (ADR 0088) für die Liste im Sheet, gelesen bei jedem Öffnen. Ohne sie gilt
    /// die Folge des Monats.
    CategoryOrder: Guid list option
    /// Nummer des zuletzt gestarteten Lesens der Reihenfolge. Nur dessen Antwort zählt, eine ältere fällt weg.
    CategoryOrderRead: int
    /// Die Pins, wie die Übersicht sie zuletzt gezeigt hat (beim Betreten oder beim Schließen des Sheets). `None`, bis
    /// sie einmal geladen sind: ohne Vergleich leuchtet nichts.
    PinsSeen: Guid list option
    /// Welche Zeilen im Block „Angepinnt“ gerade leuchten.
    PinFlash: PinFlash
    /// Warum das Speichern der Pins scheiterte, nachdem die Anzeige zurücksprang (budgeting-p3sk0). Der Satz dazu
    /// (`Categories.notSavedText`) steht im Sheet „Angepinnt“ oder im Block, bis zur nächsten Aktion an den Pins.
    PinError: Components.Budget.Categories.SaveFailure option
}

let init : Model =
    { Month = NotAsked
      Recent = NotAsked
      NeedsReviewCount = 0
      Questions = NotAsked
      QuestionsRequest = 0
      Me = None
      UsersLoad = UsersPending
      RecentRequest = 0
      TodoSourcesRequest = 0
      MonthRequest = 0
      MonthLoadedAt = None
      ImportStand = None
      ImportStands = []
      IngLoginBlock = None
      Consors = None
      Accounts = NotAsked
      Balances = NotAsked
      AccountsRequest = 0
      BalancesRequest = 0
      Today = DateTime.MinValue
      Pins = NotAsked
      PinsRead = 0
      PinsConfirmed = []
      PinsSaving = None
      PinSheet = None
      CategoryOrder = None
      CategoryOrderRead = 0
      PinsSeen = None
      PinFlash = { Ids = Set.empty; Count = 0 }
      PinError = None }

/// Jeder Auslöser, der den Remoting-Proxy anfasst, ist geteilt: die reine Antwort setzt nur den Zustand.
type Msg =
    /// Die Übersicht wird betreten: Monat, neueste Buchungen, Konten und Stände laden.
    | Entered of today: DateTime
    /// „Erneut laden“ nach einem Ladefehler: wie das Betreten, mit dem Tag von dort.
    | ReloadRequested
    /// Die App kam mit altem Stand in den Vordergrund (ledger-etfe2): wie `ReloadRequested`, mit dem heutigen Tag.
    | ForegroundReload of today: DateTime
    /// Die Seitenleiste braucht Konten und Stände: beim Start der App und „Erneut laden“.
    | SidebarNeedsAccounts
    /// Die Zahl an der Übersicht in Rail und Seitenleiste braucht die zu prüfenden Buchungen: beim Start der App auf
    /// einer anderen Seite (ledger-s1weh) und nach jeder Änderung am Prüfstand (`changesReviewStand`, ledger-q8a02).
    | CountsNeeded
    /// Der gelesene Monat, mit der Nummer der Anfrage.
    | MonthLoaded of request: int * Result<BudgetMonth, string>
    /// Die neuesten Buchungen samt dem Zähler „zu prüfen“ über alle Konten, mit der Nummer der Anfrage.
    | RecentLoaded of request: int * Result<LedgerEntryPage, string>
    /// Die Buchungen mit offener Frage, mit der Nummer der Anfrage (`QuestionsRequest`).
    | QuestionsLoaded of request: int * Result<LedgerEntryView list, string>
    /// Die letzten Sync-Sitzungen, mit der Nummer der Anfrage (`TodoSourcesRequest`, gleicher Ladezug) und
    /// dem Zeitpunkt der Antwort (UTC) für „Import vor …“.
    | SyncHistoryLoaded of request: int * now: DateTime * Result<SyncSession list, string>
    /// Die Einstellungen, gelesen für die Sperre der ING (banking-import-kxjj1) und für Sperre und „TAN nötig“ bei Consors
    /// (banking-import-nqgt0) in „Zu tun“, mit der Nummer der Anfrage wie `SyncHistoryLoaded`.
    | BankSettingsLoaded of request: int * Result<AppSettingsView, string>
    /// Die Konten, mit der Nummer der Anfrage (`AccountsRequest`, ledger-dgf6p).
    | AccountsLoaded of request: int * Result<LedgerAccountsView, string>
    /// Die Kontostände, mit der Nummer der Anfrage (`BalancesRequest`, ledger-dgf6p).
    | BalancesLoaded of request: int * Result<LedgerAccountBalanceView list, string>
    /// Die angepinnten Kategorien werden gebraucht: beim Start der App auf einer anderen Seite (Pin-Knopf im
    /// Kategorie-Detail).
    | PinsNeeded
    /// Die gelesenen Pins, mit der Nummer des Lesens.
    | PinsLoaded of read: int * Result<Guid list, string>
    /// Anpinnen oder lösen, aus dem Sheet oder dem Kategorie-Detail. Neu angepinnte kommen ans Ende.
    | PinToggled of categoryId: Guid
    /// Pfeil hoch im Sheet: eine Stelle nach oben unter den gezeigten Pins.
    | PinMovedUp of categoryId: Guid
    /// Die Antwort auf das laufende Speichern (`PinsSaving`).
    | PinsSaved of Result<unit, Components.Budget.Categories.SaveFailure>
    | PinSheetOpened
    | PinSheetClosed
    | PinSearchChanged of string
    /// ↑ (-1) oder ↓ (+1) aus der Suche: die Markierung wandert.
    | PinMarkMoved of delta: int
    /// Enter aus der Suche: die markierte Zeile umschalten.
    | PinMarkedToggled
    /// Die Antwort auf das Lesen der Reihenfolge, mit der Nummer seines Starts (`CategoryOrderRead`).
    | CategoryOrderLoaded of read: int * Result<BudgetFrame, string>
    /// Das Leuchten neu angepinnter Zeilen endet, mit seiner Zählung.
    | PinFlashEnded of count: int

/// Was Seitenleiste und Abschnitt „Konten“ zeigen. Die Views rufen es nur auf.
type AccountsListState =
    | AccountsListLoading
    /// Ladefehler: eine kompakte Fehlerzeile mit „Erneut laden“.
    | AccountsListFailed of message: string
    /// Noch kein Konto: ein kurzer leerer Zustand (Styleguide §7.12).
    | AccountsListEmpty
    | AccountsListShown of LedgerAccountView list

let accountsListState (accounts: RemoteData<LedgerAccountsView>) : AccountsListState =
    match accounts with
    | NotAsked | Loading -> AccountsListLoading
    | Failure message -> AccountsListFailed message
    | Success view when List.isEmpty view.Accounts -> AccountsListEmpty
    | Success view -> AccountsListShown view.Accounts

/// Kopf und Satz des leeren Zustands der Konten.
let noAccountsTitle = "Keine Konten"
let noAccountsText =
    "Ein Konto entsteht, wenn du in den Einstellungen unter „ING-Verbindung“ oder „Consors-Verbindung“ ein Depot wählst."

/// Der Monat ("YYYY-MM-01"), zu dem `today` gehört.
/// Den Monatsersten als "JJJJ-MM-01". Ohne Formatangabe wie `:D2`: die übersetzt Fable nicht, im Client käme
/// "%P(D4)-%P(D2)-01" an (Bug nach design-system-k6kfw, Test `[fable]` in scripts/navigation.test.mjs).
let monthKey (today: DateTime) : string = Client.BerlinDate.monthKey today

let private monthNames =
    [| "Januar"; "Februar"; "März"; "April"; "Mai"; "Juni"; "Juli"; "August"; "September"; "Oktober"; "November"; "Dezember" |]

/// Was der Block „Monat“ zeigt. Rein, „heute“ kommt als Parameter (Kalendertag in Europe/Berlin).
type MonthSummary = {
    /// Der Monatsname, etwa „November“.
    Name: string
    /// Volle Tage nach heute bis zum Monatsende: am Monatsletzten 0.
    DaysLeft: int
    /// Ausgegeben: die Summe der Abflüsse je Kategorie (Aktivität unter null), als positiver Betrag.
    Spent: decimal
    /// Zugewiesen: die Summe über alle Kategorien.
    Assigned: decimal
    /// Füllung des Balkens, 0 bis 1.
    SpentShare: float
    /// Lage der Marke „▲ heute“ auf dem Balken, 0 bis 1: das Ende des heutigen Tags im Monat.
    TodayShare: float
    ToBeBudgeted: Money
    /// Das Urteil über `ToBeBudgeted` (budgeting-wht0m).
    Verdict: MinusVerdict
    /// Kategorien mit Verfügbar unter null, dieselbe Zahl wie der Filter „Überzogen“ der Budget-Seite.
    OverdrawnCount: int
}

let monthSummary (month: BudgetMonth) (today: DateTime) : MonthSummary =
    let categories = month.Groups |> List.collect (fun g -> g.Categories)
    let spent = categories |> List.sumBy (fun c -> -(min 0m c.Activity.Amount))
    let assigned = categories |> List.sumBy (fun c -> c.Assigned.Amount)
    let monthStart =
        match DateTime.TryParse month.Month with
        | true, d -> d
        | _ -> DateTime(today.Year, today.Month, 1)
    let days = DateTime.DaysInMonth(monthStart.Year, monthStart.Month)
    let day =
        if today.Year = monthStart.Year && today.Month = monthStart.Month then today.Day
        elif today < monthStart then 0
        else days
    let spentShare =
        if assigned > 0m then min 1.0 (float (spent / assigned))
        elif spent > 0m then 1.0
        else 0.0
    { Name = monthNames.[monthStart.Month - 1]
      DaysLeft = days - day
      Spent = spent
      Assigned = assigned
      SpentShare = spentShare
      TodayShare = float day / float days
      ToBeBudgeted = month.ToBeBudgeted
      Verdict = minusVerdict month.OpenExpectedIncome month.ToBeBudgeted.Amount
      OverdrawnCount = Components.Budget.Month.filterCount Components.Budget.Types.OverdrawnOnly month.Groups }

/// „noch N Tage“ rechts im Kopf des Monats.
let daysLeftText (daysLeft: int) : string =
    match daysLeft with
    | 0 -> "letzter Tag"
    | 1 -> "noch 1 Tag"
    | n -> $"noch {n} Tage"

/// Die Abfrage der neuesten Buchungen: alle Konten, auch außerhalb des Budgets, Seite 0, ohne gelöschte, nach Datum absteigend.
let recentQuery : LedgerEntryPageQuery =
    { AccountId = None
      Scope = EveryAccount
      Page = 0
      PageSize = recentCount
      LocallyRemoved = 0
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
      Sort = LedgerSort.defaultSort }

// ============================================
// Zu tun (ledger-s1weh, Prototyp Version 17 `todos`, `todoList`)
// ============================================

/// Wohin ein Eintrag in „Zu tun“ führt. Die Reihenfolge der Fälle ist die Reihenfolge der Liste.
type TodoTarget =
    /// Zuerst: „Fragen an dich“, eine nach der anderen (ledger-g6jy5).
    | TodoMyQuestions
    /// 0: Zu verteilen ist im Minus (budgeting-q8m4z): die Budget-Seite im laufenden Monat mit dem Sheet „Minus
    /// ausgleichen“. Trägt das Minus für die Zeile 2 und die erwarteten Einnahmen, die es nicht decken (budgeting-wht0m).
    | TodoBalance of toBeBudgeted: Money * openExpectedIncome: Money option
    /// 1: das Durchgehen Karte für Karte (ledger-v6s7c).
    | TodoReview
    /// Die ING ist nach einer Anmeldeablehnung gesperrt (ADR 0102 Punkt 6, banking-import-kxjj1): die Einstellungen an
    /// der Karte ING. Trägt die Art der Ablehnung für Zeile 2.
    | TodoIngBlocked of LoginRejectionKind
    /// Consors ist nach einer Anmeldeablehnung gesperrt (ADR 0126 Punkt 5): die Einstellungen an der Karte Consors.
    | TodoConsorsBlocked of LoginRejectionKind
    /// Die Consorsbank verlangt eine TAN (ADR 0126 Punkt 4): die Einstellungen an der Karte Consors mit dem TAN-Feld.
    | TodoConsorsTan
    /// Direkt vor 2, ab zwei überzogenen Kategorien (budgeting-c6t9m), bei jedem Stand von Zu verteilen
    /// (budgeting-xzcnk): die Erklärung zur Überziehung im laufenden Monat, dort steht der Knopf zum Decken.
    | TodoCoverAll
    /// 2: das Detail dieser Kategorie im Budget, Bereich Geld, Holen, Betrag vorbelegt mit dem Minus.
    | TodoCover of categoryId: Guid
    /// 3: der Dialog Targets anwenden im Budget.
    | TodoApplyTargets
    /// 6: das Budget. (5, „Buchung nicht in YNAB“, ist mit ynab-sync-km6rx entfallen; die Nummern folgen der README.)
    | TodoDistribute
    /// 4, am Ende: das Kassenbuch in „Alle im Budget“ mit dem Filter „An <Name>“ (ledger-p2hd0, ledger-g6jy5).
    | TodoQuestions of asked: UserId
    /// Immer zuletzt: die erwarteten Einnahmen decken das Minus in Zu verteilen (budgeting-wht0m). Führt zu „Minus
    /// ausgleichen“ wie `TodoBalance`, steht nie groß.
    | TodoExpected

/// Die Marke vor einem Eintrag: „braucht dich“ (Gelb), Fehler (Rot) oder das Flag-Symbol einer Rückfrage.
type TodoMark =
    | MarkAttention
    | MarkError
    | MarkQuestion

type Todo = {
    Target: TodoTarget
    Title: string
    Detail: string
}

/// Woraus „Zu tun“ rechnet. Rein, ohne Uhr: der Stand des Imports kommt fertig als Text, der Tag als Wert.
type TodoInputs = {
    /// Der laufende Budgetmonat; `None`, solange er fehlt (dann entfallen die Einträge 2, 3 und 6).
    Month: BudgetMonth option
    NeedsReview: int
    /// Die offenen Fragen aller Nutzer, die älteste zuerst.
    Questions: OpenQuestionView list
    /// Der Nutzer dieses Geräts.
    Me: UserId option
    /// Der heutige Tag, für „zuletzt heute 20:14“.
    Today: DateTime
    /// „vor 2 Std.“; `None` ohne bekannten Import.
    ImportStand: string option
    /// Die Sperre der ING aus `AppSettingsView.Ing.LoginBlock`.
    IngLoginBlock: BankLoginBlock option
    /// Die Sicht von Consors aus `AppSettingsView.Consors`.
    Consors: ConsorsSettingsView option
}

let private moneyText (m: Money) = Components.Budget.Month.moneyText m

/// Kategorien, denen im Monat Geld zum Target fehlt: Fehlbetrag über null, nicht pausiert, nicht deaktiviert.
let private targetGaps (month: BudgetMonth) : Money list =
    month.Groups
    |> List.collect (fun g -> g.Categories)
    |> List.filter (fun c -> not (isDeactivated c))
    |> List.choose (fun c -> Components.Budget.Month.targetUnderfunded c)
    |> List.filter (fun m -> m.Amount > 0m)

/// Zeile 2 von Eintrag 0 hinter dem Betrag: was zu tun ist, oder was trotz der erwarteten Einnahmen fehlt
/// (budgeting-wht0m).
let balanceNote (toBeBudgeted: Money) (openExpectedIncome: Money option) : string =
    match openExpectedIncome with
    | Some expected ->
        let missing = { toBeBudgeted with Amount = -(toBeBudgeted.Amount + expected.Amount) }
        $"{moneyText expected} erwartet, {moneyText missing} fehlen"
    | None -> "Geld aus Kategorien zurücknehmen"

/// Zeile 2 einer Sperre nach einem abgelehnten Passwort, bei ING und Consors gleich.
let private wrongPasswordDetail = "Passwort abgelehnt · in den Einstellungen neu eingeben"

/// Zeile 2 des Eintrags „ING-Abruf gesperrt“ (Skizze `Uebersicht`): was Roman tun muss, je nach Art der Ablehnung.
let ingBlockDetail (kind: LoginRejectionKind) : string =
    match kind with
    | WrongPassword -> wrongPasswordDetail
    | LoginRefused -> "Log-in in der ING-App fehlt · danach Verbindung testen"

/// Zeile 2 des Eintrags „Consors-Abruf gesperrt“.
let private consorsBlockDetail (kind: LoginRejectionKind) : string =
    match kind with
    | WrongPassword -> wrongPasswordDetail
    | LoginRefused -> "Zugang im Online-Banking prüfen · danach Verbindung testen"

/// Was Consors von Roman braucht: eine Sperre oder die TAN, nie beides (`consorsStatus` der Karte). Ohne FinTS-Dienst auf dem
/// Server nichts, die Karte hätte dann kein Feld. Dass kein Depot gewählt ist, ergibt keinen Eintrag, das
/// sagt nur die Karte.
let private consorsTodo (consors: ConsorsSettingsView option) : Todo list =
    match consors |> Option.filter (fun view -> view.SidecarConfigured) |> Option.map Components.Settings.Types.consorsStatus with
    | Some (Components.Settings.Types.ConsorsBlocked block) ->
        [ { Target = TodoConsorsBlocked block.Kind; Title = "Consors-Abruf gesperrt"; Detail = consorsBlockDetail block.Kind } ]
    | Some Components.Settings.Types.ConsorsTanOpen ->
        [ { Target = TodoConsorsTan
            Title = "Consors braucht eine TAN"
            Detail = "In der Consorsbank-App erzeugen · in den Einstellungen eingeben" } ]
    | Some (Components.Settings.Types.ConsorsReady | Components.Settings.Types.ConsorsNothingChosen | Components.Settings.Types.ConsorsNotSetUp)
    | None -> []

let private questionCountText (count: int) : string = if count = 1 then "1 Frage" else $"{count} Fragen"

/// Zeile 2 von „Fragen an dich“ (Skizze ledger-g6jy5): „Von Roman · zuletzt heute 20:14“, bei einer Frage „Von Roman ·
/// heute 20:14“. Mehrere Fragende stehen in der Folge ihrer ältesten Frage.
let askedByText (today: DateTime) (questions: OpenQuestionView list) : string =
    let names =
        match questions |> List.map (fun question -> question.AskedByUserName) |> List.distinct |> List.rev with
        | [] -> ""
        | [ name ] -> name
        | last :: before -> String.concat ", " (List.rev before) + $" und {last}"
    match questions |> List.map (fun question -> question.AskedAt) |> List.sortDescending with
    | [] -> $"Von {names}"
    | [ at ] -> $"Von {names} · {Components.Ledger.View.dayTimeText today at}"
    | latest :: _ -> $"Von {names} · zuletzt {Components.Ledger.View.dayTimeText today latest}"

/// „Zu tun“ in der festen Reihenfolge, jeder Eintrag nur, wenn seine Bedingung gilt (Task ledger-s1weh).
let todos (inputs: TodoInputs) : Todo list =
    let balance, expected =
        match inputs.Month with
        | Some month ->
            let toBeBudgeted = month.ToBeBudgeted
            match minusVerdict month.OpenExpectedIncome toBeBudgeted.Amount with
            | UncoveredMinus ->
                [ { Target = TodoBalance (toBeBudgeted, month.OpenExpectedIncome)
                    Title = "Zu verteilen ist im Minus"
                    Detail = $"{moneyText toBeBudgeted} · {balanceNote toBeBudgeted month.OpenExpectedIncome}" } ],
                []
            | CoveredMinus expected ->
                [],
                [ { Target = TodoExpected
                    Title = "Erwartete Einnahmen decken das Minus"
                    Detail = $"{moneyText toBeBudgeted} · es kommen noch {moneyText expected}" } ]
            | NoMinus -> [], []
        | None -> [], []
    let review =
        if inputs.NeedsReview > 0 then
            [ { Target = TodoReview
                Title =
                  (if inputs.NeedsReview = 1 then "1 neue Buchung durchgehen"
                   else $"{inputs.NeedsReview} neue Buchungen durchgehen")
                Detail =
                  match inputs.ImportStand with
                  | Some stand -> $"Import {stand}"
                  | None -> "Im Kassenbuch" } ]
        else []
    let ingBlocked =
        match inputs.IngLoginBlock with
        | Some block -> [ { Target = TodoIngBlocked block.Kind; Title = "ING-Abruf gesperrt"; Detail = ingBlockDetail block.Kind } ]
        | None -> []
    let categories =
        inputs.Month |> Option.map (fun m -> m.Groups |> List.collect (fun g -> g.Categories)) |> Option.defaultValue []
    let overdrawn =
        categories
        |> List.filter (fun c -> c.Available.Amount < 0m)
        |> List.map (fun c ->
            { Target = TodoCover c.Id
              Title = $"{c.Name} ist überzogen"
              Detail = $"{moneyText c.Available} · Geld aus einer anderen Kategorie holen" })
    let coverAll =
        match inputs.Month |> Option.bind Components.Budget.Overspent.coverPlan with
        | Some plan when plan.Lines.Length >= 2 ->
            [ { Target = TodoCoverAll
                Title = $"{plan.Lines.Length} Kategorien sind überzogen"
                Detail = Components.Budget.Overspent.coverButtonText plan } ]
        | _ -> []
    let gaps = inputs.Month |> Option.map targetGaps |> Option.defaultValue []
    let targets =
        match gaps with
        | [] -> []
        | first :: _ ->
            let sum = { first with Amount = gaps |> List.sumBy (fun m -> m.Amount) }
            let count = if gaps.Length = 1 then "1 Kategorie" else $"{gaps.Length} Kategorien"
            [ { Target = TodoApplyTargets; Title = "Targets anwenden"; Detail = $"{moneyText sum} für {count}" } ]
    let isMine (question: OpenQuestionView) = inputs.Me = Some question.AskedUserId
    let mine =
        match inputs.Questions |> List.filter isMine with
        | [] -> []
        | asked -> [ { Target = TodoMyQuestions; Title = $"{questionCountText asked.Length} an dich"; Detail = askedByText inputs.Today asked } ]
    // Je Gefragtem ein Eintrag. Der Name steht an der Frage, die Liste der Nutzer braucht es dafür nicht. Kennt BB den
    // Nutzer des Geräts nicht, zählt jede Frage: sonst stünde „Alles erledigt“ da, obwohl eine offen ist.
    let waiting =
        inputs.Questions
        |> List.filter (fun question -> inputs.Me.IsNone || inputs.Me = Some question.AskedByUserId)
        |> List.groupBy (fun question -> question.AskedUserId)
        |> List.map (fun (asked, questions) ->
            let name = (List.head questions).AskedUserName
            { Target = TodoQuestions asked; Title = $"{questionCountText questions.Length} an {name} offen"; Detail = $"Wartet auf {name}" })
    let distribute =
        match inputs.Month with
        | Some month when month.ToBeBudgeted.Amount > 0m && List.isEmpty targets ->
            [ { Target = TodoDistribute
                Title = $"{moneyText month.ToBeBudgeted} verteilen"
                Detail = "Noch keiner Kategorie zugewiesen" } ]
        | _ -> []
    mine @ balance @ review @ ingBlocked @ consorsTodo inputs.Consors @ coverAll @ overdrawn @ targets @ distribute @ waiting @ expected

/// Der große erste Eintrag mit dem Hauptknopf und die Zeilen darunter. Die Zeile zu den erwarteten Einnahmen steht nie groß:
/// gibt es nur sie, hat „Zu tun“ keinen Hauptknopf (budgeting-wht0m).
let leadingTodo (todos: Todo list) : Todo option * Todo list =
    match todos with
    | { Target = TodoExpected } :: _ -> None, todos
    | first :: rest -> Some first, rest
    | [] -> None, []

/// Ein Schlüssel je Eintrag für React.
let todoKey (target: TodoTarget) : string =
    match target with
    | TodoBalance _ -> "balance"
    | TodoMyQuestions -> "questions-mine"
    | TodoReview -> "review"
    | TodoIngBlocked _ -> "ing-blocked"
    | TodoConsorsBlocked _ -> "consors-blocked"
    | TodoConsorsTan -> "consors-tan"
    | TodoCoverAll -> "cover-all"
    | TodoCover id -> "cover-" + string id
    | TodoApplyTargets -> "targets"
    | TodoQuestions (UserId id) -> "questions-" + string id
    | TodoDistribute -> "distribute"
    | TodoExpected -> "expected"

/// Die Marke je Ziel.
let todoMark (target: TodoTarget) : TodoMark =
    match target with
    | TodoBalance _
    | TodoCoverAll
    | TodoCover _ -> MarkError
    | TodoMyQuestions
    | TodoQuestions _ -> MarkQuestion
    | TodoReview
    | TodoIngBlocked _
    | TodoConsorsBlocked _
    | TodoConsorsTan
    | TodoApplyTargets
    | TodoDistribute
    | TodoExpected -> MarkAttention

/// Bricht Zeile 2 eines Eintrags als Zeile um, statt mit „…“ gekürzt zu werden? Bei den Einträgen zu einer Bank, dort
/// steht, was Roman tun muss (Skizze ING `Uebersicht`), und bei den erwarteten Einnahmen, dort steht am Ende die Summe.
let todoDetailWraps (target: TodoTarget) : bool =
    match target with
    | TodoIngBlocked _
    | TodoConsorsBlocked _
    | TodoConsorsTan
    | TodoExpected -> true
    | TodoMyQuestions
    | TodoBalance _
    | TodoReview
    | TodoCoverAll
    | TodoCover _
    | TodoApplyTargets
    | TodoDistribute
    | TodoQuestions _ -> false

/// Die Beschriftung des Hauptknopfs, wenn der Eintrag oben steht.
let todoActionLabel (target: TodoTarget) : string =
    match target with
    | TodoBalance _ -> "Ausgleichen"
    | TodoMyQuestions -> "Ansehen"
    | TodoReview -> "Jetzt durchgehen"
    | TodoCoverAll -> "Zusammen decken"
    | TodoCover _ -> "Geld holen"
    | TodoApplyTargets -> "Anwenden"
    // Das Ziel steht im Namen: der Knopf führt auf eine andere Seite (banking-import-kqj13, Styleguide §8).
    | TodoIngBlocked _ -> "Karte ING öffnen"
    | TodoConsorsBlocked _ -> "Karte Consors öffnen"
    | TodoConsorsTan -> Components.Fetch.Types.tanEntryText
    | TodoQuestions _
    | TodoDistribute
    | TodoExpected -> "Öffnen"

/// Was der Block „Zu tun“ zeigt.
type TodoState =
    | TodosLoading
    /// Eine Quelle scheiterte und es bliebe nichts zu zeigen: kein falsches „Alles erledigt“.
    | TodosFailed of message: string
    | TodosShown of Todo list

let private answered (rd: RemoteData<'a>) =
    match rd with
    | NotAsked | Loading -> false
    | Success _ | Failure _ -> true

/// Der Nutzer des Geräts, soweit BB ihn kennt: scheiterte die Liste der Nutzer und kommt er in keiner offenen Frage vor,
/// ist die gemerkte Id nicht belegt. Dann zählt in „Zu tun“ jede Frage, statt dass „Alles erledigt“ dasteht. Rein.
let private knownMe (model: Model) (questions: OpenQuestionView list) : UserId option =
    let named (me: UserId) = questions |> List.exists (fun question -> question.AskedUserId = me || question.AskedByUserId = me)
    match model.UsersLoad with
    | UsersFailed -> model.Me |> Option.filter named
    | UsersPending
    | UsersReady -> model.Me

/// „Zu tun“ aus dem Modell. Es steht erst, wenn Monat, neueste Buchungen und offene Fragen geantwortet haben, damit die
/// Liste nicht Eintrag für Eintrag wächst. Ohne Zähler oder ohne Fragen steht der Fehler: kein „Alles erledigt“, und keine
/// Liste, in der die Fragen still fehlen.
let todoState (model: Model) : TodoState =
    if not (answered model.Month && answered model.Recent && answered model.Questions) then
        TodosLoading
    else
        match model.Recent, model.Questions with
        | Failure message, _
        | _, Failure message -> TodosFailed message
        | _, answer ->
            let questions = answer |> RemoteData.toOption |> Option.defaultValue [] |> List.choose (fun entry -> entry.OpenQuestion)
            let list =
                todos
                    { Month = (match model.Month with Success m -> Some m | _ -> None)
                      NeedsReview = model.NeedsReviewCount
                      Questions = questions
                      Me = knownMe model questions
                      Today = model.Today
                      ImportStand = model.ImportStand
                      IngLoginBlock = model.IngLoginBlock
                      Consors = model.Consors }
            match list, model.Month with
            | [], Failure message -> TodosFailed message
            | _ -> TodosShown list

/// Die Zahl an der Übersicht in Rail und Seitenleiste: die zu prüfenden Buchungen, 0 solange unbekannt.
let reviewCount (model: Model) : int =
    match model.Recent with
    | Success _ -> model.NeedsReviewCount
    | _ -> 0

/// Wann jede Bank zuletzt abgerufen wurde, ING zuerst wie im Lauf: das Ende der jüngsten abgeschlossenen Sitzung, in
/// der die Bank ohne Problem lief. Eine Bank ohne solchen Lauf (übersprungen, abgelehnt, noch nie) fehlt: BB behauptet
/// keinen Stand, den es nicht kennt. Eine Sitzung von vor ADR 0103 liest sich als Comdirect. Rein.
let lastImportByBank (sessions: SyncSession list) : (ImportBank * DateTime) list =
    let completed = sessions |> List.filter (fun s -> s.Status = SyncSessionStatus.Completed)
    [ ImportBank.Ing; ImportBank.Comdirect ]
    |> List.choose (fun bank ->
        completed
        |> List.filter (fun s ->
            s.Banks |> List.exists (fun b -> b.Bank = bank && (match b.Outcome with BankRan (_, None) -> true | _ -> false)))
        |> List.map (fun s -> s.CompletedAt |> Option.defaultValue s.StartedAt)
        |> List.sortDescending
        |> List.tryHead
        |> Option.map (fun at -> bank, at))

/// Wann der jüngste bekannte Import war, über beide Banken (Eintrag 1 in „Zu tun“).
let lastImportAt (sessions: SyncSession list) : DateTime option =
    lastImportByBank sessions |> List.map snd |> List.sortDescending |> List.tryHead

/// Die Zeile unter dem Titel „Übersicht“ (Skizze `Uebersicht`): „Import: ING vor 2 Std. · Comdirect vor 3 Tagen“, je Bank
/// mit bekanntem Import ein Teil. Ohne jeden bekannten Import (keine solche Sitzung, Ladefehler oder noch nicht geladen)
/// keine Zeile, wie Eintrag 1 in „Zu tun“ (Abweichung b aus ledger-s1weh).
let importLine (stands: (ImportBank * string) list) : string option =
    match stands with
    | [] -> None
    | _ ->
        stands
        |> List.map (fun (bank, stand) -> $"{importBankName bank} {stand}")
        |> String.concat " · "
        |> fun parts -> Some $"Import: {parts}"

/// „vor 5 Min.“, „vor 2 Std.“, „vor 3 Tagen“. `now` und `at` in derselben Zeitbasis.
let importStandText (now: DateTime) (at: DateTime) : string =
    let span = now - at
    if span.TotalMinutes < 1.0 then "gerade eben"
    elif span.TotalHours < 1.0 then $"vor {int span.TotalMinutes} Min."
    elif span.TotalDays < 1.0 then $"vor {int span.TotalHours} Std."
    elif int span.TotalDays = 1 then "vor 1 Tag"
    else $"vor {int span.TotalDays} Tagen"

// ============================================
// Angepinnt (budgeting-w9yt4, Prototyp Version 17 `pinBlock`, Sheet `pins`)
// ============================================

/// Anteil, „ausgegeben“ und „von“ einer angepinnten Kategorie. Ausgegeben ist die Aktivität mit umgekehrtem Vorzeichen
/// (eine Erstattung mindert), „von“ ist Verfügbar minus Aktivität, also was im Monat zur Verfügung stand.
type PinSpend = {
    Spent: decimal
    Pool: decimal
    /// Füllung des Balkens, 0 bis 1.
    Share: float
}

/// Rein: ausgegeben durch „von“, begrenzt auf 0 bis 1. Ist „von“ höchstens null, ist der Balken mit Ausgaben voll,
/// ohne leer.
let pinSpend (activity: decimal) (available: decimal) : PinSpend =
    let spent = -activity
    let pool = available - activity
    let share =
        if pool <= 0m then (if spent > 0m then 1.0 else 0.0)
        else max 0.0 (min 1.0 (float (spent / pool)))
    { Spent = spent; Pool = pool; Share = share }

/// Eine Zeile im Block „Angepinnt“.
type PinnedLine = {
    Category: BudgetCategory
    /// Der Fehlbetrag zum Target im Monat, nur über null und ohne Pause.
    Missing: Money option
    Spend: PinSpend
}

/// Die aktiven Kategorien des Monats nach Id: in YNAB versteckte und gelöschte fehlen im Monat schon, in BB
/// deaktivierte fallen hier weg (auch wenn sie wegen Aktivität im Monat stehen).
let private activeCategories (month: BudgetMonth) : Map<Guid, BudgetCategory> =
    month.Groups
    |> List.collect (fun g -> g.Categories)
    |> List.filter (isDeactivated >> not)
    |> List.map (fun c -> c.Id, c)
    |> Map.ofList

/// Die gezeigten Pins: die gespeicherte Folge, nur aktive Kategorien des Monats.
let visiblePins (pins: Guid list) (month: BudgetMonth) : BudgetCategory list =
    let active = activeCategories month
    pins |> List.choose (fun id -> Map.tryFind id active)

/// Die Zeilen des Blocks „Angepinnt“ aus dem laufenden Monat.
let pinnedLines (pins: Guid list) (month: BudgetMonth) : PinnedLine list =
    visiblePins pins month
    |> List.map (fun c ->
        { Category = c
          Missing = Components.Budget.Month.targetUnderfunded c |> Option.filter (fun m -> m.Amount > 0m)
          Spend = pinSpend c.Activity.Amount c.Available.Amount })

/// Was der Block „Angepinnt“ zeigt.
type PinBlockState =
    /// Pins oder Monat laden; `rows` ist die Zahl der Zeilen des Skeletons (die gespeicherten Pins, mindestens 1).
    | PinsLoading of rows: int
    | PinsFailed
    | PinsEmpty
    | PinsShown of PinnedLine list

let pinBlockState (model: Model) : PinBlockState =
    match model.Pins, model.Month with
    | Failure _, _ -> PinsFailed
    // Ohne Pins braucht die Karte den Monat nicht: sie steht gleich, darunter springt nichts.
    | Success [], _ -> PinsEmpty
    | Success _, Failure _ -> PinsFailed
    | Success pins, Success month ->
        match pinnedLines pins month with
        | [] -> PinsEmpty
        | lines -> PinsShown lines
    | Success pins, _ -> PinsLoading (max 1 pins.Length)
    | _ -> PinsLoading 1

/// „Bearbeiten“ steht nur, wenn etwas angepinnt ist.
let pinEditVisible (state: PinBlockState) : bool =
    match state with
    | PinsShown _ -> true
    | _ -> false

/// Zeile 3 einer Pin-Zeile: „<ausgegeben> von <Betrag> ausgegeben“.
let pinSpendText (currency: string) (spend: PinSpend) : string =
    let text amount = Components.Budget.Month.moneyText { Amount = amount; Currency = currency }
    $"{text spend.Spent} von {text spend.Pool} ausgegeben"

/// Die Leer-Karte des Blocks.
let pinEmptyText = "Kategorien anpinnen, die du hier immer sehen willst"
/// Der Ladefehler des Blocks.
let pinLoadFailedText = "Angepinnte Kategorien konnten nicht geladen werden"

/// Anpinnen oder lösen: eine angepinnte fällt heraus, eine neue kommt ans Ende.
let togglePin (categoryId: Guid) (pins: Guid list) : Guid list =
    if List.contains categoryId pins then pins |> List.filter ((<>) categoryId)
    else pins @ [ categoryId ]

/// Eine Stelle nach oben unter den gezeigten Pins (`shown`): tauscht mit dem nächsten gezeigten davor. Ausgeblendete
/// Ids bleiben an ihrem Platz. Der erste gezeigte bleibt, wo er ist.
let movePinUp (categoryId: Guid) (shown: Set<Guid>) (pins: Guid list) : Guid list =
    let arr = List.toArray pins
    match Array.tryFindIndex ((=) categoryId) arr with
    | Some index ->
        let before = [ index - 1 .. -1 .. 0 ] |> List.tryFind (fun i -> Set.contains arr.[i] shown)
        match before with
        | Some other ->
            let copy = Array.copy arr
            copy.[other] <- arr.[index]
            copy.[index] <- arr.[other]
            List.ofArray copy
        | None -> pins
    | None -> pins

/// Die Liste im Sheet: alle aktiven Kategorien nach Gruppe in BBs Folge (ADR 0088), gefiltert nach dem Suchbegriff
/// (Teil des Namens, ohne Groß und Klein). Gruppen ohne Treffer fallen weg.
let pinSheetGroups (order: Guid list option) (query: string) (month: BudgetMonth) : (string * BudgetCategory list) list =
    let needle = query.Trim().ToLowerInvariant()
    let groups =
        match order with
        | Some o -> orderGroups o month.Groups
        | None -> month.Groups
    groups
    |> List.map (fun g ->
        g.Name,
        g.Categories
        |> List.filter (isDeactivated >> not)
        |> List.filter (fun c -> needle = "" || c.Name.ToLowerInvariant().Contains needle))
    |> List.filter (fun (_, cs) -> not cs.IsEmpty)

/// Die Zeilen des Sheets flach, in der Folge der Anzeige: die Markierung zählt in dieser Liste.
let pinSheetRows (order: Guid list option) (query: string) (month: BudgetMonth) : BudgetCategory list =
    pinSheetGroups order query month |> List.collect snd

/// Die markierte Zeile des offenen Sheets: Enter schaltet sie um, das Suchfeld zeigt auf sie (`aria-activedescendant`).
let pinSheetMarked (model: Model) : BudgetCategory option =
    match model.PinSheet, model.Month with
    | Some sheet, Success month -> pinSheetRows model.CategoryOrder sheet.Query month |> List.tryItem sheet.Marked
    | _ -> None

/// Der Abschnitt „Angepinnt (n)“ steht nur ohne Suchbegriff und mit gezeigten Pins.
let pinSheetPinnedSection (query: string) (pins: Guid list) (month: BudgetMonth) : BudgetCategory list =
    if query.Trim() <> "" then [] else visiblePins pins month

/// Neu angepinnt seit dem letzten Anzeigen: was jetzt angepinnt ist und damals nicht. Gelöste, erst angepinnte und
/// wieder gelöste und nur umgeordnete Kategorien leuchten nicht.
let newlyPinned (seen: Guid list) (now: Guid list) : Set<Guid> =
    Set.difference (Set.ofList now) (Set.ofList seen)

/// Wo der Satz zum gescheiterten Speichern auf der Übersicht steht, am Ort (budgeting-p3sk0, ADR 0098), nie als Toast.
type PinErrorPlace =
    /// Im Sheet „Angepinnt“ unter der Liste „Angepinnt (n)“.
    | PinErrorInSheet
    /// Im Block „Angepinnt“ der Übersicht.
    | PinErrorInBlock

/// Das gescheiterte Speichern und sein Ort: bei offenem Sheet dort, sonst im Block.
let pinErrorShown (model: Model) : (PinErrorPlace * Components.Budget.Categories.SaveFailure) option =
    model.PinError |> Option.map (fun fault -> (if model.PinSheet.IsSome then PinErrorInSheet else PinErrorInBlock), fault)

/// Ist die Kategorie angepinnt? Ohne geladene Pins nie.
let isPinned (model: Model) (categoryId: Guid) : bool =
    match model.Pins with
    | Success pins -> List.contains categoryId pins
    | _ -> false
