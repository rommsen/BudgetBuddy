/// Der Report „Vermögen“ der Seite „Reports“ (ledger-xk67j, Skizze `design/skizzen/ledger-xk67j/`): Summe, zwei Kacheln,
/// Balken je Stichtag und die Konten. Was angezeigt wird, rechnen die reinen Funktionen in `WealthTypes`.
module Components.Reports.WealthView

open Feliz
open Shared.Domain
open Types
open Client.DesignSystem
open Client.DesignSystem.Tokens
open Components.Reports.Types
open Components.Reports.WealthTypes

// ============================================
// Kopf: Zeitraum
// ============================================

let private periodMenu (model: Model) (dispatch: Msg -> unit) : PeriodMenu.Props =
    { Current = model.CurrentMonth
      FirstBooking = model.FirstBooking
      Period = model.Period
      IsOpen = model.MenuOpen
      OnPreset = ChoosePreset >> dispatch
      OnCustom = fun () -> dispatch ChooseCustom
      OnFrom = ChooseFrom >> dispatch
      OnTo = ChooseTo >> dispatch
      OnClose = fun () -> dispatch CloseMenu }

let private periodRow (desktop: bool) (model: Model) (dispatch: Msg -> unit) : ReactElement =
    let first, last = rangeOf model
    let span = periodSpanText model.CurrentMonth first last
    Html.div [
        // Esc schließt das offene Menü auch, wenn der Fokus im Popover steht: dort hält `FilterPopover` das Esc an,
        // deshalb hört die Zeile in der Capture-Phase (wie der Kopf von „Einnahmen und Ausgaben“).
        prop.custom (
            "onKeyDownCapture",
            fun (e: Browser.Types.KeyboardEvent) ->
                if e.key = "Escape" && model.MenuOpen then
                    e.preventDefault ()
                    dispatch MenuDismissedByEscape
        )
        prop.className "flex items-center gap-2 md:gap-1"
        prop.children [
            Report.stepButton "report-earlier" "Früherer Zeitraum" Report.Earlier (not (canShiftEarlier model)) (fun () -> dispatch ShiftEarlier)
            Html.div [
                prop.className "relative flex min-w-0 flex-1 md:flex-none"
                prop.children [
                    Report.menuButtonFluid
                        (menuTrigger PeriodMenu)
                        (periodPhoneName span model.Period)
                        (periodName model.Period)
                        span
                        model.MenuOpen
                        (fun () -> dispatch (if model.MenuOpen then CloseMenu else OpenMenu))
                    if desktop then PeriodMenu.popover (periodMenu model dispatch)
                ]
            ]
            Report.stepButton
                "report-later"
                "Späterer Zeitraum"
                Report.Later
                (not (canShiftLater model.CurrentMonth model.FirstBooking model.Period))
                (fun () -> dispatch ShiftLater)
        ]
    ]

// ============================================
// Karte: Summe, Kacheln, Balken
// ============================================

/// Die Farbe eines Stands: im Minus Rot, sonst hell (§2 „Kontostände negativ Rot“).
let private standClass (amount: decimal) : string = if amount < 0m then Colors.error else Colors.textPrimary

let private changeText (money: Money) : string =
    Money.formatAmountText (money.Amount <> 0m) true money.Amount money.Currency

/// ‹ und › von Stichtag zu Stichtag, nur am Handy. Sie stehen rechts über der Karte, ohne Platz in der Spalte zu nehmen:
/// die Summe darunter bleibt an ihrer Stelle.
let private pointSteps (view: WealthView) (index: int) (dispatch: Msg -> unit) : ReactElement =
    let button testId label step =
        let target = steppedPoint step view index
        Report.stepButton testId label step target.IsNone (fun () -> target |> Option.iter (SelectPoint >> dispatch))
    Html.div [
        prop.className "absolute right-0 top-0 flex gap-2 md:hidden"
        prop.children [
            button "wealth-earlier" "Früherer Stichtag" Report.Earlier
            button "wealth-later" "Späterer Stichtag" Report.Later
        ]
    ]

let private total (first: MonthIndex) (last: MonthIndex) (view: WealthView) (index: int) (point: WealthPoint) (dispatch: Msg -> unit) : ReactElement =
    Html.div [
        prop.custom ("data-testid", "wealth-total")
        prop.className (if showsPointSteps view then "relative min-w-0" else "min-w-0")
        prop.children [
            if showsPointSteps view then pointSteps view index dispatch
            Html.div [
                prop.className $"flex h-5 items-center gap-2 {FontSizes.xs} {Colors.textSecondary}"
                prop.children [
                    Html.span [ prop.text (pointName view.Yearly point) ]
                    Button.inlineAccentLink "wealth-today" "Heute zeigen" (showsTodayButton view index) (fun () -> dispatch ShowToday)
                ]
            ]
            Html.div [
                prop.className $"mt-0.5 {Fonts.mono} {FontSizes.reportTotal} font-semibold tabular-nums whitespace-nowrap {standClass point.Total.Amount}"
                prop.text (moneyText point.Total)
            ]
            Html.div [
                prop.className $"mt-1 {FontSizes.xs} {Colors.textMuted} md:max-w-[300px]"
                prop.children [
                    match totalNote first last view index with
                    | DepotNote text -> Html.text text
                    | TotalChange change ->
                        match change.Amount with
                        | Some amount ->
                            Report.changeFigure amount.Amount (changeText amount)
                            Html.text $" {change.Text}"
                        | None -> Html.text change.Text
                ]
            ]
        ]
    ]

let private tile (testId: string) (label: string) (swatch: Report.Swatch) (view: WealthView) (index: int) (point: WealthPoint) (onBudget: bool) : ReactElement =
    let change = sideChange view index onBudget
    let amount = sideOf onBudget point
    Report.legendTile
        { TestId = testId
          Label = label
          Swatch = swatch
          Value = amount |> Option.map moneyText |> Option.defaultValue "–"
          IsNegative = amount |> Option.exists (fun m -> m.Amount < 0m)
          Change = change.Amount |> Option.map (fun m -> m.Amount, changeText m)
          Since = change.Text }

let private card (first: MonthIndex) (last: MonthIndex) (view: WealthView) (index: int) (point: WealthPoint) (dispatch: Msg -> unit) : ReactElement =
    Html.section [
        prop.custom ("data-testid", "wealth-card")
        prop.ariaLabel "Verlauf"
        prop.className "flex min-w-0 flex-col gap-4 rounded-xl border border-border-subtle bg-surface-card p-3.5 md:p-5"
        prop.children [
            Html.div [
                prop.className "flex flex-col gap-3 md:flex-row md:items-start md:justify-between"
                prop.children [
                    total first last view index point dispatch
                    Html.div [
                        prop.className "grid grid-cols-2 gap-2.5 md:w-[340px] md:shrink-0"
                        prop.children [
                            tile "wealth-tile-budget" "Im Budget" Report.BudgetSwatch view index point true
                            tile "wealth-tile-outside" "Außerhalb" Report.OutsideSwatch view index point false
                        ]
                    ]
                ]
            ]
            Stats.stackedMonthBars
                "wealth"
                (if view.Yearly then "Vermögen je Jahresende" else "Vermögen je Monatsende")
                (axisOf (scaleOf view.Points))
                (depotLine first last view)
                (barsOf view index)
                (SelectPoint >> dispatch)
        ]
    ]

// ============================================
// Kontenliste
// ============================================

let private accountRow (dispatch: Msg -> unit) (row: AccountRow) : ReactElement =
    let rowClass = "flex min-h-[48px] w-full items-center justify-between gap-3 border-b border-border-subtle px-4 md:px-3.5 py-1.5 text-left last:border-b-0"
    let content = [
        Html.span [
            prop.className "flex min-w-0 flex-col"
            prop.children [
                Html.span [ prop.className $"truncate {FontSizes.sm} {Colors.textPrimary}"; prop.title row.Name; prop.text row.Name ]
                Html.span [ prop.className $"truncate {FontSizes.xs} {Colors.textMuted}"; prop.text row.Hint ]
            ]
        ]
        Html.span [
            prop.className (
                $"shrink-0 {Fonts.mono} {FontSizes.compact} tabular-nums whitespace-nowrap "
                + (match row.Stand with
                   | Some stand -> standClass stand.Amount
                   | None -> Colors.textMuted)
            )
            prop.text (row.Stand |> Option.map moneyText |> Option.defaultValue "–")
        ]
    ]
    if row.CanOpen then
        Html.button [
            prop.key (string row.Id)
            prop.type' "button"
            prop.custom ("data-testid", "wealth-account")
            prop.className $"{rowClass} touch-manipulation hover:bg-surface-hover"
            prop.onClick (fun _ -> dispatch (OpenAccount row.Id))
            prop.children content
        ]
    else
        Html.div [
            prop.key (string row.Id)
            prop.custom ("data-testid", "wealth-account")
            prop.className rowClass
            prop.children content
        ]

let private accountGroup (testId: string) (title: string) (sum: Money option) (rows: AccountRow list) (dispatch: Msg -> unit) : ReactElement =
    match rows with
    | [] -> Html.none
    | rows ->
        Html.section [
            prop.custom ("data-testid", testId)
            prop.children [
                Html.div [
                    prop.className $"flex items-baseline justify-between gap-3 border-b border-border-default {ReportTones.totalRow} px-4 md:px-3.5 py-2.5"
                    prop.children [
                        Html.h2 [ prop.className $"{FontSizes.sm} font-semibold {Colors.textPrimary}"; prop.text title ]
                        Html.span [
                            prop.className (
                                $"{Fonts.mono} {FontSizes.compact} font-semibold tabular-nums whitespace-nowrap "
                                + (sum |> Option.map (fun m -> standClass m.Amount) |> Option.defaultValue Colors.textPrimary)
                            )
                            prop.text (sum |> Option.map moneyText |> Option.defaultValue "–")
                        ]
                    ]
                ]
                yield! rows |> List.map (accountRow dispatch)
            ]
        ]

let private accounts (view: WealthView) (point: WealthPoint) (dispatch: Msg -> unit) : ReactElement =
    Html.div [
        prop.custom ("data-testid", "wealth-accounts")
        prop.className "-mx-4 overflow-hidden border-y border-border-subtle bg-surface-card md:mx-0 md:rounded-xl md:border"
        prop.children [
            accountGroup "wealth-group-budget" "Im Budget" point.InBudget (accountRows view.Yearly true point) dispatch
            accountGroup "wealth-group-outside" "Außerhalb des Budgets" point.Outside (accountRows view.Yearly false point) dispatch
        ]
    ]

// ============================================
// Seite
// ============================================

/// Karte und Kontenliste: ab 1280 px nebeneinander, darunter untereinander.
let private columns (children: ReactElement list) : ReactElement =
    Html.div [
        prop.className "flex flex-col gap-4 xl:grid xl:grid-cols-[minmax(0,1fr)_360px] xl:items-start"
        prop.children children
    ]

/// Beim Laden steht ein Platzhalter an der Stelle von Karte und Liste, die Karte so hoch wie mit Balken.
let private skeleton () : ReactElement =
    Html.div [
        prop.custom ("data-testid", "wealth-loading")
        prop.role "status"
        prop.ariaLabel "Wird geladen"
        prop.ariaBusy true
        prop.children [
            columns [
                Loading.skeleton { Loading.defaultSkeleton with Shape = Loading.Custom; ClassName = Some "h-[480px] rounded-xl md:h-[458px]" }
                Loading.skeleton { Loading.defaultSkeleton with Shape = Loading.Custom; ClassName = Some "-mx-4 h-[320px] md:mx-0 md:rounded-xl" }
            ]
        ]
    ]

/// Der Report. `head`: der Kopf mit den Tabs beider Reports (`Head.view`).
let view (head: ReactElement) (model: Model) (dispatch: Msg -> unit) : ReactElement =
    let desktop = Viewport.isDesktopViewport ()
    let first, last = rangeOf model
    let content =
        match model.Wealth with
        | Failure message -> ErrorDisplay.cardCompactWith "Erneut laden" message (Some (fun () -> dispatch RetryLoad))
        | NotAsked
        | Loading -> skeleton ()
        | Success view when not view.HasAccounts ->
            Card.emptyState
                (Icons.book Icons.LG Icons.Muted)
                Components.Overview.Types.noAccountsTitle
                Components.Overview.Types.noAccountsText
                None
        | Success view ->
            let index = selectedIndex model view
            match List.tryItem index view.Points with
            | Some point -> columns [ card first last view index point dispatch; accounts view point dispatch ]
            | None -> Html.none
    Primitives.Container.full [
        Html.div [
            prop.custom ("data-testid", "reports-page")
            prop.className "flex flex-col gap-4 py-2"
            prop.children [
                head
                periodRow desktop model dispatch
                if not desktop then PeriodMenu.sheet (periodMenu model dispatch)
                Html.p [
                    prop.custom ("data-testid", "report-note")
                    prop.className "-mt-1.5 text-xs text-text-muted"
                    prop.text (noteText model.CurrentMonth first last)
                ]
                content
            ]
        ]
    ]
