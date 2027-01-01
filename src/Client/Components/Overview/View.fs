/// Die Übersicht (design-system-k6kfw, ledger-s1weh; Prototyp Version 17 `homeHead`, `todoList`, `monthBlock`, `home`
/// Variante A, `homeDesk`): Kopf mit „Abrufen“ und am PC „Buchung“, zuerst „Zu tun“, dann der Monat als Karte fester
/// Höhe, am Handy die Konten, ab 768 px die neuesten Buchungen. Ab 1024 px zwei Spalten.
module Components.Overview.View

open System
open Fable.Core
open Feliz
open Shared.Domain
open Types
open Client.DesignSystem
open Client.DesignSystem.Tokens
open Components.Overview.Types

/// Was die Übersicht auslöst. Die Wurzel übersetzt es in ihre Nachrichten.
type Actions = {
    Fetch: unit -> unit
    OpenSettings: unit -> unit
    OpenBudget: unit -> unit
    OpenOverdrawn: unit -> unit
    OpenAccount: Components.Ledger.Types.AccountFilter -> unit
    OpenEntry: Guid -> unit
    Retry: unit -> unit
    /// Ein Eintrag aus „Zu tun“ (ledger-s1weh).
    OpenTodo: TodoTarget -> unit
    /// „+ Buchung“: das Erfassen aus dem Kassenbuch (ledger-at63w), die Übersicht bleibt stehen.
    Capture: unit -> unit
    /// Eine Zeile im Block „Angepinnt“ (budgeting-w9yt4): die Kategorie im Budget, Tab Geld.
    OpenPinned: Guid -> unit
    /// Nachrichten der Übersicht selbst: Sheet „Angepinnt“, Anpinnen, Lösen, Ordnen.
    Dispatch: Msg -> unit
}

/// Die Beschriftung von „+ Buchung“ und der Name für den Screenreader.
let captureLabel = "Buchung"
let captureAriaLabel = "Neue Buchung"

/// Abschnittskopf (Prototyp `.sec-h`): Mono 11 px, Großbuchstaben, gedämpft, rechts optional ein Wert.
let private sectionHead (title: string) (right: ReactElement option) =
    Html.div [
        prop.className $"flex items-baseline justify-between px-0.5 pt-2 {Fonts.mono} {FontSizes.microPlus} uppercase tracking-[0.14em] {Colors.textMuted}"
        prop.children [
            Html.span [ prop.text title ]
            match right with
            | Some r -> r
            | None -> Html.none
        ]
    ]

let private cardClass = $"{Backgrounds.dark} border {Borders.subtle} rounded-[14px]"

/// Überfahren am PC und Tippen am Handy wie in den neuesten Buchungen.
let private rowHover = "hover:bg-surface-hover active:bg-surface-hover"

let private head (actions: Actions) (importStands: (Shared.Domain.ImportBank * string) list) =
    PageHeader.top
        None
        "Übersicht"
        // „Import: ING vor 2 Std. · Comdirect vor 3 Tagen“ am Handy und am PC (Skizze ING `Uebersicht`, 12 px gedämpft);
        // ohne bekannten Import keine Zeile.
        (importLine importStands)
        [
            Html.div [
                prop.className $"flex items-center {Spacing.sm} md:hidden"
                prop.children [
                    PageHeader.iconButton "Abrufen" Icons.fetch actions.Fetch
                    PageHeader.iconButton "Einstellungen" Icons.gear actions.OpenSettings
                ]
            ]
            Html.div [
                prop.className $"hidden md:flex items-center {Spacing.sm}"
                prop.children [
                    Button.view {
                        Button.defaultProps with
                            Text = "Abrufen"
                            Icon = Some (Icons.fetch Icons.XS Icons.Default)
                            Variant = Button.Secondary
                            Size = Button.Small
                            OnClick = actions.Fetch
                    }
                    // Am PC „Buchung“ als kleiner Knopf neben „Abrufen“, am Handy schwebt „+ Buchung“ (ledger-s1weh).
                    Button.view {
                        Button.defaultProps with
                            Text = captureLabel
                            Icon = Some (Icons.plus Icons.XS Icons.Default)
                            Variant = Button.Secondary
                            Size = Button.Small
                            AriaLabel = Some captureAriaLabel
                            OnClick = actions.Capture
                    }
                ]
            ]
        ]

let private amountText (amount: decimal) = Money.formatAmountText false true amount "EUR"

/// Die Karte „Monat“ hat je Breite genau eine Höhe, geladen wie beim Laden und mit oder ohne „Überzogen“ (Styleguide
/// §7.14, feste Höhe vor variabler): Kopf 24 px, Ausgegeben samt Balken und Marke 46 px, untere Zeile am Handy 48 px
/// (Trefferfläche, §7.15), am PC 24 px, dazwischen 8 px, innen 12 px, Rand 1 px. Alle Höhen in rem.
/// In rem, damit die Karte mit einer größeren Grundschrift mitwächst (160 und 136 px bei 16 px).
let private monthCardHeight = "h-[10rem] md:h-[8.5rem]"

let private monthCardClass = $"{cardClass} {monthCardHeight} px-3.5 py-3 flex flex-col gap-2 overflow-hidden"

/// Die untere Zeile: am Handy 48 px hoch, am PC 24 px.
let private bottomRowHeight = "h-12 md:h-6"

let private monthCard (actions: Actions) (summary: MonthSummary) =
    let pct (share: float) = sprintf "%.2f%%" (share * 100.0)
    let spentText = $"{amountText summary.Spent} von {amountText summary.Assigned}"
    let toBeBudgeted =
        Money.formatAmountText false true summary.ToBeBudgeted.Amount summary.ToBeBudgeted.Currency
    Html.div [
        prop.custom ("data-testid", "overview-month")
        prop.className monthCardClass
        prop.children [
            Html.div [
                prop.className "h-6 shrink-0 flex items-baseline justify-between gap-3"
                prop.children [
                    // Schriftgrößen (Roman, 2026-11-11, §7.14): der Monatsname in der Größe der Zeilen, „noch N Tage“ auf 11 px
                    // wie die Abschnittsköpfe.
                    Html.span [ prop.className $"{ListRoles.primarySize} {FontWeights.semibold} {Colors.textPrimary}"; prop.text summary.Name ]
                    Html.span [ prop.className $"{FontSizes.microPlus} whitespace-nowrap {Colors.textMuted}"; prop.text (daysLeftText summary.DaysLeft) ]
                ]
            ]
            Html.div [
                prop.className "h-[2.875rem] shrink-0"
                prop.children [
                    Html.div [
                        prop.className $"h-5 flex items-baseline justify-between gap-3 {FontSizes.compact}"
                        prop.children [
                            Html.span [ prop.className $"shrink-0 {Colors.textSecondary}"; prop.text "Ausgegeben" ]
                            Html.span [
                                yield! Truncate.props $"{Fonts.mono} tabular-nums {Colors.textPrimary}" spentText
                                prop.children [
                                    Html.text (amountText summary.Spent)
                                    Html.span [ prop.className Colors.textMuted; prop.text $" von {amountText summary.Assigned}" ]
                                ]
                            ]
                        ]
                    ]
                    Html.div [
                        prop.className "relative h-2 mt-1.5 rounded overflow-hidden bg-border-default"
                        prop.children [
                            Html.div [
                                prop.className "absolute inset-y-0 left-0 rounded bg-text-secondary"
                                prop.style [ style.custom ("width", pct summary.SpentShare) ]
                            ]
                        ]
                    ]
                    Html.div [
                        prop.className "relative h-3"
                        prop.children [
                            // Die Marke steht am Ende des heutigen Tags. Die Verschiebung um denselben Anteil hält
                            // sie am Monatsersten und am Monatsletzten im Bild.
                            Html.span [
                                prop.className $"absolute top-0 whitespace-nowrap {FontSizes.micro} {Colors.textMuted}"
                                prop.style [
                                    style.custom ("left", pct summary.TodayShare)
                                    style.custom ("transform", sprintf "translateX(-%.2f%%)" (summary.TodayShare * 100.0))
                                ]
                                prop.children [
                                    Html.span [ prop.ariaHidden true; prop.text "▲" ]
                                    Html.text " heute"
                                ]
                            ]
                        ]
                    ]
                ]
            ]
            Html.div [
                prop.className $"{bottomRowHeight} shrink-0 flex items-stretch gap-4 min-w-0 {FontSizes.compact}"
                prop.children [
                    Html.button [
                        prop.type' "button"
                        prop.className $"inline-flex min-w-0 items-center gap-1.5 -mx-1.5 px-1.5 {Radius.sm} {rowHover}"
                        prop.onClick (fun _ -> actions.OpenBudget ())
                        prop.children [
                            Html.span [ prop.className $"shrink-0 {Colors.textMuted}"; prop.text "Zu verteilen" ]
                            Html.span [
                                yield!
                                    Truncate.textProps
                                        ($"{Fonts.mono} tabular-nums "
                                         + Components.Budget.Month.minusColor Colors.textPrimary summary.Verdict)
                                        toBeBudgeted
                            ]
                        ]
                    ]
                    if summary.OverdrawnCount > 0 then
                        Html.button [
                            prop.type' "button"
                            prop.className $"inline-flex shrink-0 items-center gap-1.5 px-1.5 {Radius.sm} {rowHover}"
                            prop.onClick (fun _ -> actions.OpenOverdrawn ())
                            prop.children [
                                Html.span [ prop.className Colors.textMuted; prop.text "Überzogen" ]
                                Html.span [ prop.className $"{Fonts.mono} {Colors.error}"; prop.text (string summary.OverdrawnCount) ]
                            ]
                        ]
                ]
            ]
        ]
    ]

/// Platzhalter in derselben Höhe wie die geladene Karte, damit beim Laden nichts springt.
let private monthSkeleton =
    let bar (className: string) =
        Loading.skeleton { Loading.defaultSkeleton with Shape = Loading.Custom; ClassName = Some className }
    Html.div [
        prop.custom ("data-testid", "overview-month-loading")
        prop.role "status"
        prop.ariaLabel "Monat wird geladen"
        prop.className monthCardClass
        prop.children [
            Html.div [ prop.className "h-6 shrink-0 flex items-center"; prop.children [ bar "w-24 h-4" ] ]
            Html.div [
                prop.className "h-[2.875rem] shrink-0 flex flex-col justify-center gap-2"
                prop.children [ bar "w-full h-4"; bar "w-full h-2" ]
            ]
            Html.div [ prop.className $"{bottomRowHeight} shrink-0 flex items-center"; prop.children [ bar "w-40 h-4" ] ]
        ]
    ]

/// Ein Ladefehler des Monats in derselben festen Höhe wie die Karte: darunter springt nichts.
let private monthError (actions: Actions) (message: string) =
    Html.div [
        prop.custom ("data-testid", "overview-month-error")
        prop.className $"{monthCardHeight} overflow-hidden"
        prop.children [
            ErrorDisplay.cardCompactWith "Erneut laden" $"Der Monat konnte nicht geladen werden: {message}" (Some actions.Retry)
        ]
    ]

/// Eine Gruppe im Block „Konten“: Kopf mit Summe, darunter genau die Konten, die sie zählt.
type AccountsGroup = {
    Title: string
    Total: Components.Ledger.View.CardBalance
    Rows: Components.Ledger.View.AccountCard list
}

/// Die Gruppen wie in der Seitenleiste (ledger-t0na2): „Budget“ und „Vermögen“, je mit Summe. Ohne Konto außerhalb des
/// Budgets ein Kopf „Konten“. Rein.
let accountsGroups (accounts: LedgerAccountView list) (balances: RemoteData<LedgerAccountBalanceView list>) : AccountsGroup list =
    let groups = Components.Ledger.View.buildAccountGroups accounts balances
    // Vorn steht „Alle im Budget“: hier der Kopf, keine Zeile.
    let inBudget (title: string) =
        match groups.Budget with
        | total :: rows -> { Title = title; Total = total.Balance; Rows = rows }
        | [] -> { Title = title; Total = Components.Ledger.View.BalancePending; Rows = [] }
    match groups.Wealth with
    | [] -> [ inBudget "Konten" ]
    | wealth -> [ inBudget "Budget"; { Title = "Vermögen"; Total = groups.WealthTotal; Rows = wealth } ]

let private accountsBlock (actions: Actions) (hintOf: Components.Ledger.Types.AccountFilter -> string option) (model: Model) =
    match accountsListState model.Accounts with
    | AccountsListFailed message -> ErrorDisplay.cardCompact $"Konten konnten nicht geladen werden: {message}" (Some actions.Retry)
    | AccountsListLoading -> Loading.txListSkeleton 3
    | AccountsListEmpty ->
        Html.section [
            prop.className "flex flex-col gap-2.5"
            prop.children [
                sectionHead "Konten" None
                Card.emptyState (Icons.book Icons.LG Icons.Muted) noAccountsTitle noAccountsText None
            ]
        ]
    | AccountsListShown accounts ->
        let valueOf (balance: Components.Ledger.View.CardBalance) (bold: bool) =
            match balance with
            | Components.Ledger.View.BalanceShown money ->
                Html.span [
                    prop.className (
                        $"{Fonts.mono} tabular-nums whitespace-nowrap "
                        + (if money.Amount < 0m then Colors.error elif bold then "" else Colors.textSecondary)
                    )
                    prop.text (Money.formatAmountText false true money.Amount money.Currency)
                ]
            | Components.Ledger.View.BalancePending -> Loading.amountSkeleton ()
            | Components.Ledger.View.BalanceUnavailable -> Money.balanceUnavailable ()
        Html.div [
            prop.className "flex flex-col gap-2.5"
            prop.children [
                for group in accountsGroups accounts model.Balances ->
                    Html.section [
                        prop.key group.Title
                        prop.custom ("data-testid", "overview-accounts")
                        prop.className "flex flex-col gap-2.5"
                        prop.children [
                            sectionHead group.Title (Some (valueOf group.Total true))
                            Html.div [
                                prop.className cardClass
                                prop.children [
                                    for card in group.Rows ->
                                        Html.button [
                                            prop.key (Components.Ledger.State.encodeAccountFilter card.Filter)
                                            prop.type' "button"
                                            prop.custom ("data-testid", "overview-account")
                                            prop.className $"w-full flex items-center justify-between gap-2.5 px-3 min-h-[48px] text-left border-b {Borders.subtle} last:border-b-0 {rowHover}"
                                            prop.onClick (fun _ -> actions.OpenAccount card.Filter)
                                            prop.children [
                                                // Mit Hinweis bleibt die Zeile 48 px hoch: kommt er nach, springt nichts.
                                                Html.span [
                                                    prop.className "flex min-w-0 flex-col"
                                                    prop.children [
                                                        Truncate.text $"min-w-0 {Colors.textPrimary}" card.Label
                                                        match hintOf card.Filter with
                                                        | Some hint -> Money.accountHint "overview-account-hint" hint
                                                        | None -> ()
                                                    ]
                                                ]
                                                valueOf card.Balance false
                                            ]
                                        ]
                                ]
                            ]
                        ]
                    ]
            ]
        ]

/// Die Farbklasse der Kategorie unter „Neueste Buchungen“: „außerhalb des Budgets“ gedämpft (ledger-hhgab), „ohne
/// Kategorie“ Gelb, sonst die Farbe der Zeile (leer). Gelb erst mit geladenen Konten: vorher ist offen, ob das Konto im
/// Budget steht. `recentCategoryColor accounts` wird einmal vor den Zeilen gebildet. Rein.
let recentCategoryColor (accounts: RemoteData<LedgerAccountsView>) : LedgerEntryView -> string =
    let isOnBudget = Components.Ledger.Types.accountOnBudget accounts
    let accountsLoaded = RemoteData.isSuccess accounts
    fun entry ->
        if Components.Ledger.Types.entryOutsideBudget isOnBudget entry then Colors.textMuted
        elif accountsLoaded && Components.Ledger.View.isWithoutCategory isOnBudget entry then Colors.attention
        else ""

let private recentBlock (actions: Actions) (today: DateTime) (accounts: RemoteData<LedgerAccountsView>) (recent: RemoteData<LedgerEntryView list>) =
    let isOnBudget = Components.Ledger.Types.accountOnBudget accounts
    let categoryColor = recentCategoryColor accounts
    Html.section [
        prop.className "flex flex-col gap-2.5"
        prop.children [
            sectionHead "Neueste Buchungen" None
            match recent with
            | Failure message -> ErrorDisplay.cardCompact $"Buchungen konnten nicht geladen werden: {message}" (Some actions.Retry)
            | NotAsked
            | Loading -> Loading.txListSkeleton recentCount
            | Success [] ->
                Card.emptyState (Icons.book Icons.LG Icons.Muted) "Keine Buchungen" "Buchungen erscheinen hier nach dem nächsten Import." None
            | Success entries ->
                Html.div [
                    prop.className cardClass
                    prop.children [
                        for entry in entries ->
                            Html.button [
                                prop.key (string entry.Id)
                                prop.type' "button"
                                prop.custom ("data-testid", "overview-recent")
                                prop.className $"w-full flex items-center gap-2.5 px-3 py-2 min-h-11 text-left border-b {Borders.subtle} last:border-b-0 {rowHover}"
                                prop.onClick (fun _ -> actions.OpenEntry entry.Id)
                                prop.children [
                                    Html.div [
                                        prop.className "flex-1 min-w-0"
                                        prop.children [
                                            Truncate.text
                                                (if Components.Ledger.View.payeeMissing entry then $"block {ListRoles.primaryMissing}" else $"block {ListRoles.primary}")
                                                (Components.Ledger.View.payeeLabel entry)
                                            Html.div [
                                                prop.className $"{FontSizes.compact} {Colors.textSecondary} truncate"
                                                prop.children [
                                                    Html.text $"{Components.Ledger.View.formatEntryDate today entry.Date} · "
                                                    Html.span [
                                                        prop.className (categoryColor entry)
                                                        prop.text (Components.Ledger.View.categoryLabel isOnBudget entry)
                                                    ]
                                                ]
                                            ]
                                        ]
                                    ]
                                    // Eingang grün mit „+“ wie im Kassenbuch (ADR 0049 Nachtrag 2026-12-14, ledger-gssdy).
                                    Money.entryAmount entry.Amount.Amount entry.Amount.Currency
                                ]
                            ]
                    ]
                ]
        ]
    ]

// ============================================
// Angepinnt (budgeting-w9yt4, Prototyp Version 17 `pinBlock`, Sheet `pins`)
// ============================================

let private pct (share: float) = sprintf "%.2f%%" (share * 100.0)

/// Eine Zeile: Name und Verfügbar (davor „fehlt“), Balken 5 px, „<ausgegeben> von <Betrag> ausgegeben“. Eine neu
/// angepinnte leuchtet kurz (`Feedback.flash`, budgeting-p3sk0); der Schlüssel baut sie je Leuchten neu, so beginnt die
/// Animation auch beim zweiten Mal von vorn.
let private pinnedRow (actions: Actions) (flash: PinFlash) (line: PinnedLine) =
    let c = line.Category
    let negative = c.Available.Amount < 0m
    let flashing = Set.contains c.Id flash.Ids
    Html.button [
        prop.key (if flashing then $"{c.Id}-{flash.Count}" else string c.Id)
        prop.type' "button"
        prop.custom ("data-testid", "overview-pinned")
        prop.custom ("data-flash", flashing)
        prop.className (
            $"w-full flex flex-col items-stretch gap-1.5 px-3 py-[11px] text-left border-b {Borders.subtle} last:border-b-0 {rowHover}"
            + if flashing then " rounded-[14px] " + Feedback.flash else ""
        )
        prop.onClick (fun _ -> actions.OpenPinned c.Id)
        prop.children [
            Html.span [
                // Feste Höhe je Zeile, damit der Platzhalter dieselbe Höhe hat (Styleguide §7.14).
                prop.className "h-6 flex items-baseline justify-between gap-2.5 min-w-0"
                prop.children [
                    Truncate.text $"min-w-0 {ListRoles.primary}" c.Name
                    Html.span [
                        prop.className "flex shrink-0 items-baseline gap-2"
                        prop.children [
                            match line.Missing with
                            | Some missing ->
                                Html.span [
                                    prop.custom ("data-testid", "overview-pinned-missing")
                                    prop.className $"{ListRoles.missing} whitespace-nowrap"
                                    prop.text $"fehlt {Components.Budget.Month.moneyText missing}"
                                ]
                            | None -> Html.none
                            Html.span [
                                prop.className (
                                    $"{Fonts.mono} {ListRoles.primarySize} {FontWeights.semibold} tabular-nums whitespace-nowrap "
                                    + if negative then Colors.error else Colors.textPrimary
                                )
                                prop.text (amountText c.Available.Amount)
                            ]
                        ]
                    ]
                ]
            ]
            Html.span [
                prop.className "block h-[5px] rounded-[3px] overflow-hidden bg-border-default"
                prop.children [
                    Html.span [
                        prop.className ("block h-full " + if negative then "bg-error" else "bg-text-secondary")
                        prop.style [ style.custom ("width", pct line.Spend.Share) ]
                    ]
                ]
            ]
            Truncate.text $"block h-4 {ListRoles.muted}" (pinSpendText c.Available.Currency line.Spend)
        ]
    ]

/// Platzhalter in Zielform: je gespeichertem Pin eine Zeile mit Name, Balken und Zeile 3.
let private pinSkeleton (rows: int) =
    let bar (className: string) =
        Loading.skeleton { Loading.defaultSkeleton with Shape = Loading.Custom; ClassName = Some className }
    Html.div [
        prop.custom ("data-testid", "overview-pins-loading")
        prop.role "status"
        prop.ariaLabel "Angepinnte Kategorien werden geladen"
        prop.className cardClass
        prop.children [
            for i in 1 .. rows ->
                Html.div [
                    prop.key i
                    prop.className $"flex flex-col gap-1.5 px-3 py-[11px] border-b {Borders.subtle} last:border-b-0"
                    prop.children [
                        Html.div [ prop.className "h-6 flex items-center"; prop.children [ bar "w-28 h-4" ] ]
                        bar "w-full h-[5px]"
                        Html.div [ prop.className "h-4 flex items-center"; prop.children [ bar "w-44 h-3" ] ]
                    ]
                ]
        ]
    ]

/// Der Satz zum gescheiterten Speichern am Ort (budgeting-p3sk0): rot die Ablehnung, gelb der Abbruch, bis zur nächsten
/// Aktion an den Pins.
let private pinErrorLine (testId: string) (place: PinErrorPlace) (model: Model) =
    match pinErrorShown model with
    | Some (shownAt, fault) when shownAt = place ->
        Html.div [ prop.custom ("data-testid", testId); prop.children [ Components.Budget.CategoriesView.failureNote Components.Budget.Categories.notSavedText fault ] ]
    | _ -> Html.none

let private pinBlock (actions: Actions) (model: Model) =
    let state = pinBlockState model
    let openSheet () = actions.Dispatch PinSheetOpened
    Html.section [
        prop.custom ("data-testid", "overview-pins")
        prop.className "flex flex-col gap-2.5"
        prop.children [
            sectionHead
                "Angepinnt"
                (if pinEditVisible state then Some (Button.quietAccentText "overview-pins-edit" "Bearbeiten" openSheet) else None)
            match state with
            | PinsLoading rows -> pinSkeleton rows
            | PinsFailed ->
                Html.div [
                    prop.custom ("data-testid", "overview-pins-error")
                    prop.children [ ErrorDisplay.cardCompactWith "Erneut versuchen" pinLoadFailedText (Some actions.Retry) ]
                ]
            | PinsEmpty ->
                Html.button [
                    prop.type' "button"
                    prop.custom ("data-testid", "overview-pins-empty")
                    prop.className $"{cardClass} w-full flex items-center gap-2.5 p-3.5 min-h-12 text-left {rowHover}"
                    prop.onClick (fun _ -> openSheet ())
                    prop.children [
                        Icons.pin Icons.SM Icons.Muted
                        Html.span [ prop.className $"{FontSizes.compact} {Colors.textSecondary}"; prop.text pinEmptyText ]
                    ]
                ]
            | PinsShown lines ->
                Html.div [
                    prop.className cardClass
                    prop.children [ for line in lines -> pinnedRow actions model.PinFlash line ]
                ]
            pinErrorLine "overview-pins-not-saved" PinErrorInBlock model
        ]
    ]

/// Die Liste aller Kategorien im Sheet, gesteuert vom Suchfeld (`aria-controls`).
let private pinSheetListId = "pin-sheet-list"

/// Die Id einer Zeile der Liste, für `aria-activedescendant`.
let private pinSheetRowId (categoryId: System.Guid) = $"pin-sheet-row-{categoryId}"

[<Emit("$0 && $0.scrollIntoView({ block: 'nearest' })")>]
let private scrollIntoViewNearest (element: obj) : unit = jsNative

/// Die Suche des Sheets „Angepinnt“: am PC sofort im Fokus (§7.5, ADR 0087 Punkt 20), ↑↓ bewegen die Markierung, Enter
/// schaltet die markierte Zeile um. Die markierte Zeile bleibt im Bild. Esc fängt der Rahmen im Dialog ab (`pinSheet`),
/// ohne Handler am Dokument: die gehören Kassenbuch und Budget-Seite.
[<ReactComponent>]
let private PinSearch (query: string) (marked: int) (markedRowId: string option) (dispatch: Msg -> unit) =
    let container = React.useElementRef ()
    React.useEffectOnce (fun () ->
        if Viewport.isFinePointer () then
            match container.current with
            | Some element ->
                match element.querySelector "input" with
                | null -> ()
                | input -> (input :?> Browser.Types.HTMLElement).focus ()
            | None -> ())
    React.useEffect (
        (fun () -> scrollIntoViewNearest (box (Browser.Dom.document.querySelector "[data-testid='pin-sheet-row'][data-marked='true']"))),
        [| box marked |]
    )
    Html.div [
        prop.ref container
        prop.custom ("data-testid", "pin-sheet-search")
        prop.children [
            Input.text
                { Input.textInputDefaults with
                    Value = query
                    OnChange = PinSearchChanged >> dispatch
                    Placeholder = "Kategorie suchen…"
                    AriaLabel = Some "Kategorie suchen"
                    ClassName = Some "w-full"
                    Combobox = Some { ListboxId = pinSheetListId; Expanded = true; ActiveOptionId = markedRowId }
                    OnKeyDown =
                        Some (fun e ->
                            match e.key with
                            | "ArrowDown" -> e.preventDefault (); dispatch (PinMarkMoved 1)
                            | "ArrowUp" -> e.preventDefault (); dispatch (PinMarkMoved -1)
                            | "Enter" -> e.preventDefault (); dispatch PinMarkedToggled
                            | _ -> ()) }
        ]
    ]

let private pinSheetTitle = "Angepinnt"
let private pinSheetSubtitle = "Erscheinen auf der Übersicht, in dieser Reihenfolge"

/// Der Inhalt des Sheets: Suche, „Angepinnt (n)“ mit Pfeil hoch und Lösen, darunter alle aktiven Kategorien nach Gruppe.
let private pinSheetBody (model: Model) (sheet: PinSheet) (dispatch: Msg -> unit) =
    let pins = match model.Pins with Success p -> p | _ -> []
    let pinnedSet = Set.ofList pins
    Html.div [
        prop.custom ("data-testid", "pin-sheet")
        prop.className "flex flex-col gap-2.5"
        prop.children [
            PinSearch sheet.Query sheet.Marked (pinSheetMarked model |> Option.map (fun c -> pinSheetRowId c.Id)) dispatch
            match model.Month with
            | Success month ->
                let pinned = pinSheetPinnedSection sheet.Query pins month
                if not pinned.IsEmpty then
                    sectionHead $"Angepinnt ({pinned.Length})" None
                    Html.div [
                        prop.className cardClass
                        prop.children [
                            for i, c in List.indexed pinned ->
                                Html.div [
                                    prop.key (string c.Id)
                                    prop.custom ("data-testid", "pin-sheet-pinned")
                                    prop.className $"flex items-center gap-2.5 pl-3 pr-1 min-h-12 border-b {Borders.subtle} last:border-b-0"
                                    prop.children [
                                        Icons.pinSolid Icons.SM Icons.Accent
                                        Truncate.text $"flex-1 min-w-0 {ListRoles.primary}" c.Name
                                        if i = 0 then Button.orderArrowGap ()
                                        else
                                            Button.orderArrow
                                                "pin-sheet-up"
                                                $"{c.Name} nach oben"
                                                (Icons.chevronUp Icons.SM Icons.Default)
                                                true
                                                (fun () -> dispatch (PinMovedUp c.Id))
                                        Button.removeIcon "pin-sheet-remove" $"{c.Name} lösen" (fun () -> dispatch (PinToggled c.Id))
                                    ]
                                ]
                        ]
                    ]
                // Unter „Angepinnt (n)“; ist nach dem Rücksprung nichts mehr angepinnt, direkt unter der Suche.
                pinErrorLine "pin-sheet-not-saved" PinErrorInSheet model
                let groups = pinSheetGroups model.CategoryOrder sheet.Query month
                let offsets = groups |> List.scan (fun acc (_, cs) -> acc + List.length cs) 0
                Html.div [
                  prop.id pinSheetListId
                  prop.className "flex flex-col gap-2.5"
                  prop.children [
                   for (name, categories), offset in List.zip groups (List.take groups.Length offsets) do
                    React.KeyedFragment (
                        name,
                        [ sectionHead name None
                          Html.div [
                              prop.className cardClass
                              prop.children [
                                  for i, c in List.indexed categories ->
                                      React.KeyedFragment (
                                          string c.Id,
                                          [ Button.checkRow
                                                "pin-sheet-row"
                                                (pinSheetRowId c.Id)
                                                (Set.contains c.Id pinnedSet)
                                                (offset + i = sheet.Marked)
                                                (fun () -> dispatch (PinToggled c.Id))
                                                [ Truncate.text $"flex-1 min-w-0 {ListRoles.primary}" c.Name
                                                  Html.span [
                                                      prop.className (
                                                          $"{Fonts.mono} {FontSizes.compact} tabular-nums whitespace-nowrap "
                                                          + if c.Available.Amount < 0m then Colors.error else Colors.textSecondary
                                                      )
                                                      prop.text (amountText c.Available.Amount)
                                                  ] ] ]
                                      )
                              ]
                          ] ]
                    )
                  ]
                ]
                if groups.IsEmpty then
                    Html.p [ prop.className $"{ListRoles.muted} px-0.5"; prop.text Input.noMatchesText ]
            // Hier fehlt der Monat, nicht die Pins: ohne ihn gibt es keine Liste der Kategorien.
            | Failure message ->
                ErrorDisplay.cardCompactWith
                    "Erneut versuchen"
                    $"Der Monat konnte nicht geladen werden: {message}"
                    (Some (fun () -> dispatch ReloadRequested))
            | NotAsked
            | Loading -> Loading.txListSkeleton 3
        ]
    ]

let private doneButton (dispatch: Msg -> unit) =
    Button.view {
        Button.defaultProps with
            Text = "Fertig"
            Variant = Button.Primary
            FullWidth = true
            Glow = false
            OnClick = fun () -> dispatch PinSheetClosed
    }

/// Das Sheet „Angepinnt“: unter 1024 px `BottomSheet`, ab 1024 px `Modal` in der Mitte (wie „Buchung“, §7.6). Beide
/// portalen nach `document.body`, die Breite wird einmal je Render gelesen (ADR 0043).
let pinSheet (model: Model) (dispatch: Msg -> unit) =
    match model.PinSheet with
    // Zu hält das Sheet seinen letzten Inhalt, solange es ausfährt (`viewHeld`).
    | None -> BottomSheet.viewHeld { IsOpen = false; OnClose = ignore; Title = pinSheetTitle; Subtitle = Some pinSheetSubtitle; Footer = None } []
    | Some sheet ->
        if Viewport.isInspectorPanelViewport () then
            Modal.view
                { Modal.defaultProps with
                    IsOpen = true
                    OnClose = fun () -> dispatch PinSheetClosed
                    Size = Modal.Large
                    Title = Some pinSheetTitle
                    Subtitle = Some pinSheetSubtitle }
                [ Html.div [
                      // `contents`: der Rahmen ändert das Layout des Dialogs nicht, fängt aber Esc aus Suche, Zeilen und
                      // „Fertig“ (oberster Dialog zuerst, ADR 0087 Punkt 19).
                      prop.className "contents"
                      prop.onKeyDown (fun e ->
                          if e.key = "Escape" then
                              e.preventDefault ()
                              e.stopPropagation ()
                              dispatch PinSheetClosed)
                      prop.children [ Modal.body [ pinSheetBody model sheet dispatch ]; Modal.footer [
                          // `flex-col` streckt „Fertig“ über die volle Breite wie im Prototyp; `FullWidth` allein hält ab md
                          // nur die eigene Breite (`md:w-auto`).
                          Html.div [ prop.className "flex flex-col w-full"; prop.children [ doneButton dispatch ] ]
                      ] ]
                  ] ]
        else
            BottomSheet.viewHeld
                { IsOpen = true
                  OnClose = fun () -> dispatch PinSheetClosed
                  Title = pinSheetTitle
                  Subtitle = Some pinSheetSubtitle
                  Footer = Some [ doneButton dispatch ] }
                [ pinSheetBody model sheet dispatch ]

// ============================================
// Zu tun (ledger-s1weh, Prototyp Version 17 `todoList`)
// ============================================

/// Die Marke vor einem Eintrag, 9 px: „braucht dich“ Gelb, Fehler Rot. Offene Fragen tragen die
/// Flagge (16 px, Skizze ledger-g6jy5) in `question`. Jede Marke ist `aria-hidden`: der Text des Eintrags trägt die
/// Bedeutung („Fragen an Lena offen“, „zu prüfen“, „im Minus“), ein Name an der Marke ginge sonst doppelt in den Namen des Knopfs ein.
let private todoMarkView (mark: TodoMark) =
    Html.span [
        prop.ariaHidden true
        prop.className "w-4 shrink-0 grid place-items-center"
        prop.children [
            match mark with
            | MarkQuestion -> Icons.flag Icons.XS Icons.Question
            | MarkAttention -> Html.span [ prop.className "w-[9px] h-[9px] rounded-full bg-attention" ]
            | MarkError -> Html.span [ prop.className "w-[9px] h-[9px] rounded-full bg-error" ]
        ]
    ]

let private todoDetailClass = $"{FontSizes.compact} {Colors.textSecondary}"

/// Zeile 2 des großen Eintrags. Bei Zu verteilen im Minus (budgeting-q8m4z) steht der Betrag rot in Mono vorn wie die
/// Skizze, der Rest gedämpft.
let private todoDetail (todo: Todo) =
    match todo.Target with
    | TodoBalance (amount, expected) ->
        Html.div [
            prop.className todoDetailClass
            prop.children [
                Html.span [
                    prop.className $"{Fonts.mono} tabular-nums {Colors.error}"
                    prop.text (Components.Budget.Month.moneyText amount)
                ]
                Html.span [ prop.text $" · {balanceNote amount expected}" ]
            ]
        ]
    | _ -> Html.div [ prop.className todoDetailClass; prop.text todo.Detail ]

/// Der erste Eintrag steht groß: Text 16 px halbfett, Zeile 2, darunter die eine Hauptaktion der Ansicht (§7.14).
let private firstTodo (actions: Actions) (todo: Todo) (more: bool) =
    Html.div [
        prop.custom ("data-testid", (if todo.Target = TodoMyQuestions then "overview-questions-first" else "overview-todo-first"))
        prop.className (
            "flex flex-col gap-2.5 px-3.5 pt-3.5 pb-3"
            + if more then $" border-b {Borders.subtle}" else ""
        )
        prop.children [
            Html.div [
                prop.className "flex items-center gap-2.5"
                prop.children [
                    todoMarkView (todoMark todo.Target)
                    Html.div [
                        prop.className "min-w-0"
                        prop.children [
                            Html.div [ prop.className $"{FontSizes.emphasis} {FontWeights.semibold} {Colors.textPrimary}"; prop.text todo.Title ]
                            todoDetail todo
                        ]
                    ]
                ]
            ]
            Button.view {
                Button.defaultProps with
                    Text = todoActionLabel todo.Target
                    Variant = Button.Primary
                    FullWidth = true
                    // Prototyp `.btn.primary.block`: gefüllt im Akzent, ohne Glow.
                    Glow = false
                    TestId = (if todo.Target = TodoMyQuestions then Some "overview-questions-open" else None)
                    OnClick = fun () -> actions.OpenTodo todo.Target
            }
        ]
    ]

/// Jeder weitere Eintrag: eine Zeile mit Pfeil rechts, ein Klick führt zum selben Ziel.
let private todoRow (actions: Actions) (todo: Todo) =
    Html.button [
        prop.type' "button"
        prop.custom (
            "data-testid",
            match todo.Target with
            | TodoQuestions _ -> "overview-questions-asked"
            | TodoExpected -> "overview-todo-waiting"
            | _ -> "overview-todo"
        )
        prop.className $"w-full flex items-center gap-2.5 px-3 py-2.5 min-h-12 text-left border-b {Borders.subtle} last:border-b-0 {rowHover}"
        prop.onClick (fun _ -> actions.OpenTodo todo.Target)
        prop.children [
            todoMarkView (todoMark todo.Target)
            Html.div [
                prop.className "flex-1 min-w-0"
                prop.children [
                    // Der längste Titel: unter 400 px fehlte ihm sonst das letzte Wort, „Minus“.
                    match todo.Target with
                    | TodoExpected -> Html.span [ prop.className $"block {ListRoles.primary} break-words"; prop.text todo.Title ]
                    | _ -> Truncate.text $"block {ListRoles.primary}" todo.Title
                    // Die Einträge zu einer Bank sagen in Zeile 2, was zu tun ist: sie brechen um wie in der Skizze ING
                    // `Uebersicht`, ebenso die erwarteten Einnahmen. Die übrigen Einträge kürzen mit „…“.
                    if todoDetailWraps todo.Target then
                        Html.div [ prop.className $"{todoDetailClass} break-words"; prop.text todo.Detail ]
                    else
                        Truncate.text $"block {todoDetailClass}" todo.Detail
                ]
            ]
            Icons.chevronRight Icons.XS Icons.Muted
        ]
    ]

let private todoBlock (actions: Actions) (model: Model) =
    match todoState model with
    // In der Form des Ziels: großer erster Eintrag mit Knopf und eine Zeile, damit Monat und Konten darunter beim
    // Laden nicht springen (Layout-Invariante 9).
    | TodosLoading -> Loading.firstItemListSkeleton 1
    | TodosFailed message ->
        ErrorDisplay.cardCompact $"Was zu tun ist, konnte nicht geladen werden: {message}" (Some actions.Retry)
    | TodosShown [] -> Card.allDone "overview-all-done" "Alles erledigt" "Neue Aufgaben erscheinen nach dem nächsten Import."
    | TodosShown todos ->
        let first, rest = leadingTodo todos
        Html.div [
            prop.custom ("data-testid", "overview-todos")
            prop.className cardClass
            prop.children [
                match first with
                | Some first -> firstTodo actions first (not rest.IsEmpty)
                | None -> ()
                for todo in rest do
                    React.KeyedFragment (todoKey todo.Target, [ todoRow actions todo ])
            ]
        ]

/// Steht in „Zu tun“ ein großer Eintrag mit Hauptknopf? Dann ist „+ Buchung“ ruhig, damit es bei einer Hauptaktion je Ansicht
/// bleibt (§7.14). Beim Laden auch ruhig: sonst wechselte der Knopf, sobald die Liste kommt.
let captureQuiet (model: Model) : bool =
    match todoState model with
    | TodosShown todos -> (fst (leadingTodo todos)).IsSome
    | _ -> true

/// `hintOf` ist der Hinweis unter einem Konto (`Ledger.State.accountHint`), den die Wurzel aus dem Kassenbuch bildet.
let view (model: Model) (hintOf: Components.Ledger.Types.AccountFilter -> string option) (actions: Actions) =
    Primitives.Container.full [
        Html.div [
            prop.custom ("data-testid", "overview-page")
            prop.className "flex flex-col gap-2.5 max-w-[640px] lg:max-w-[1240px]"
            prop.children [
                head actions model.ImportStands
                // Unter 1024 px eine Spalte: Zu tun, Monat, Konten. Ab 1024 px zwei (Prototyp `.dgrid`): links Zu tun,
                // rechts Monat und Neueste Buchungen.
                Html.div [
                    prop.className "flex flex-col gap-2.5 lg:grid lg:grid-cols-[minmax(0,1.1fr)_minmax(0,1fr)] lg:gap-6 lg:items-start"
                    prop.children [
                        Html.section [
                            prop.custom ("data-testid", "overview-todo-column")
                            prop.className "flex flex-col gap-2.5 min-w-0"
                            prop.children [ sectionHead "Zu tun" None; todoBlock actions model ]
                        ]
                        Html.div [
                            prop.className "flex flex-col gap-2.5 min-w-0"
                            prop.children [
                                sectionHead "Monat" None
                                match model.Month with
                                | NotAsked
                                | Loading -> monthSkeleton
                                | Failure message -> monthError actions message
                                | Success month -> monthCard actions (monthSummary month model.Today)
                                // Angepinnt nach dem Monat, am Handy vor den Konten, am PC vor den neuesten Buchungen.
                                pinBlock actions model
                                // Die Konten stehen unter 1024 px hier, darüber in der Seitenleiste (Styleguide §7.15).
                                Html.div [ prop.className "lg:hidden"; prop.children [ accountsBlock actions hintOf model ] ]
                                // Ab 768 px die neuesten Buchungen, ab 1024 px rechts unter dem Monat.
                                Html.div [ prop.className "hidden md:block"; prop.children [ recentBlock actions model.Today model.Accounts model.Recent ] ]
                            ]
                        ]
                    ]
                ]
                // Am Handy Platz unter der letzten Zeile für „+ Buchung“ (52 px) und seinen Abstand.
                Html.div [ prop.className "md:hidden h-[4.5rem]"; prop.ariaHidden true ]
            ]
        ]
    ]
