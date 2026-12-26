/// Der Report „Ausgabenentwicklung“ der Seite „Reports“ (budgeting-s0shb, Skizze `design/skizzen/budgeting-s0shb/`): die
/// Karte mit der Differenz aller Ausgaben, „Mehr ausgegeben“ und „Weniger ausgegeben“ und die Einzelheiten einer
/// Kategorie, ab 1280 px im Panel, darunter im Sheet. Was angezeigt wird, rechnen die reinen Funktionen in `TrendTypes`.
module Components.Reports.TrendView

open Feliz
open Shared.Budgeting
open Types
open Client.DesignSystem
open Client.DesignSystem.Tokens
open Components.Reports.Types
open Components.Reports.TrendTypes

// ============================================
// Kopf: Zeitraum
// ============================================

let private periodMenu (model: Model) (dispatch: Msg -> unit) : PeriodMenu.Props =
    { Options = trendOptions model.CurrentMonth model.FirstBooking model.Period
      Period = model.Period
      IsOpen = model.MenuOpen
      OnPreset = ChoosePreset >> dispatch
      OnCustom = fun () -> dispatch ChooseCustom
      OnFrom = ChooseFrom >> dispatch
      OnTo = ChooseTo >> dispatch
      OnClose = fun () -> dispatch CloseMenu }

let private periodRow (desktop: bool) (model: Model) (dispatch: Msg -> unit) : ReactElement =
    PeriodMenu.row
        { Desktop = desktop
          Span = rangeText (rangeOf model)
          Menu = periodMenu model dispatch
          CanEarlier = canShiftEarlier model
          CanLater = canShiftLater model
          OnEarlier = fun () -> dispatch ShiftEarlier
          OnLater = fun () -> dispatch ShiftLater
          OnOpen = fun () -> dispatch OpenMenu
          OnEscape = fun () -> dispatch DismissedByEscape }

// ============================================
// Liste
// ============================================

let private amountClass (section: TrendSection) : string =
    match section with
    | MoreSpent -> TrendTones.moreText
    | LessSpent -> TrendTones.lessText

let private barClass (section: TrendSection) : string =
    match section with
    | MoreSpent -> TrendTones.moreBar
    | LessSpent -> TrendTones.lessBar

/// Die Karte „Ausgaben insgesamt“: die Differenz bleibt neutral.
let private totalCard (model: Model) (report: SpendingTrendReport) : ReactElement =
    let span side = rangeText (sideRange model side)
    Html.section [
        prop.custom ("data-testid", "change-total")
        prop.ariaLabel "Ausgaben insgesamt"
        prop.className
            "flex flex-col gap-3 rounded-xl border border-border-subtle bg-surface-card p-3.5 md:flex-row md:items-center md:justify-between md:p-5"
        prop.children [
            Html.div [
                prop.className "min-w-0"
                prop.children [
                    Html.div [ prop.className $"{FontSizes.xs} {Colors.textSecondary}"; prop.text "Ausgaben insgesamt" ]
                    Html.div [
                        prop.className
                            $"mt-0.5 {Fonts.mono} {FontSizes.reportTotal} font-semibold tabular-nums whitespace-nowrap {Colors.textPrimary}"
                        prop.text (changeText (totalDifference report))
                    ]
                    match percentText report with
                    | Some text -> Html.div [ prop.className $"mt-1 {FontSizes.xs} {Colors.textMuted}"; prop.text text ]
                    | None -> Html.none
                ]
            ]
            Report.figureTilesBeside "change-tiles" [
                "Davor", $"Davor · {span SideBefore}", moneyText report.SumBefore
                "Jetzt", $"Jetzt · {span SideNow}", moneyText report.SumNow
            ]
        ]
    ]

let private listRow (section: TrendSection) (largest: decimal) (selected: string option) (dispatch: Msg -> unit) (row: SpendingTrendRow) : ReactElement =
    let key = rowKey row
    let isSelected = selected = Some key
    let highlight = if isSelected then "bg-accent/10" else "hover:bg-surface-hover"
    Html.li [
        prop.key key
        prop.children [
            Html.button [
                prop.type' "button"
                prop.custom ("data-testid", "change-row")
                prop.custom ("data-trend-row", key)
                prop.ariaLabel (rowLabel row)
                if isSelected then prop.custom ("aria-current", "true")
                prop.className (
                    "grid min-h-[56px] w-full grid-cols-[minmax(0,1fr)_auto] items-center gap-x-4 border-b border-border-subtle px-4 py-2 text-left "
                    + "cursor-pointer touch-manipulation md:min-h-[52px] md:grid-cols-[minmax(0,3fr)_minmax(0,1fr)_112px] md:px-3.5 "
                    + highlight
                )
                prop.onClick (fun _ -> dispatch (SelectRow key))
                prop.children [
                    Html.span [
                        prop.className "flex min-w-0 flex-col gap-0.5"
                        prop.children [
                            Html.span [ prop.className $"truncate {ListRoles.primary}"; prop.title row.Name; prop.text row.Name ]
                            match row.Category, causeText row with
                            | Some category, Some cause ->
                                Html.span [
                                    prop.className $"truncate {ListRoles.secondary}"
                                    prop.title $"{category.Group} · {cause}"
                                    prop.children [
                                        Html.span [
                                            // Auf der gewählten Zeile reicht der Kontrast von `text-muted` nicht (4,44 zu 1).
                                            prop.className (if isSelected then "hidden md:inline" else "hidden text-text-muted md:inline")
                                            prop.text $"{category.Group} · "
                                        ]
                                        Html.text cause
                                    ]
                                ]
                            | _ -> Html.none
                        ]
                    ]
                    Html.span [
                        prop.ariaHidden true
                        prop.className "hidden h-2.5 md:block"
                        prop.children [
                            Html.span [
                                prop.className $"block h-2.5 min-w-0.5 rounded-[3px] {barClass section}"
                                prop.style [ style.width (length.percent (barWidth largest (abs row.Difference.Amount))) ]
                            ]
                        ]
                    ]
                    Html.span [
                        prop.className $"text-right {Fonts.mono} {FontSizes.rowFigure} font-medium tabular-nums whitespace-nowrap {amountClass section}"
                        prop.text (changeText row.Difference)
                    ]
                ]
            ]
        ]
    ]

/// Ein Abschnitt mit Summe und Zeilen; ohne Zeile fehlt er.
let private sectionCard (testId: string) (title: string) (section: TrendSection) (model: Model) (report: SpendingTrendReport) (dispatch: Msg -> unit) : ReactElement =
    match rowsOf section report with
    | [] -> Html.none
    | rows ->
        let shown, hidden = shownRows (model.Expanded.Contains section) rows
        Html.section [
            prop.custom ("data-testid", testId)
            prop.ariaLabel title
            prop.className "-mx-4 overflow-hidden border-y border-border-subtle bg-surface-card md:mx-0 md:rounded-xl md:border"
            prop.children [
                Html.div [
                    prop.className $"flex items-baseline justify-between gap-3 border-b border-border-default {ReportTones.totalRow} px-4 py-2.5 md:px-3.5"
                    prop.children [
                        Html.h2 [ prop.className $"{FontSizes.sm} font-semibold {Colors.textPrimary}"; prop.text title ]
                        Html.span [
                            prop.className $"{Fonts.mono} {FontSizes.compact} font-semibold tabular-nums whitespace-nowrap {amountClass section}"
                            prop.text (changeText (sectionSum rows))
                        ]
                    ]
                ]
                Html.ul [
                    prop.className "flex flex-col"
                    prop.children (shown |> List.map (listRow section (largestDifference report) model.Selected dispatch))
                ]
                if hidden > 0 then
                    Html.button [
                        prop.type' "button"
                        prop.custom ("data-testid", $"{testId}-more")
                        prop.className
                            $"flex min-h-[48px] w-full items-center px-4 text-left {FontSizes.compactFromMd} text-accent cursor-pointer touch-manipulation hover:bg-surface-hover md:min-h-10 md:px-3.5"
                        prop.onClick (fun _ -> dispatch (ShowAllRows section))
                        prop.text $"{hidden} weitere zeigen"
                    ]
            ]
        ]

// ============================================
// Einzelheiten einer Kategorie
// ============================================

/// „davor“ oder „jetzt“ vor einem Betrag, nur für den Screenreader: er liest die Spaltenköpfe nicht mit.
let private spokenSide (now: bool) : ReactElement =
    Html.span [ prop.className "sr-only"; prop.text (if now then "jetzt " else "davor ") ]

let private compareTable (row: SpendingTrendRow) : ReactElement =
    let cell (now: bool) (text: string) =
        let tone = if now then Colors.textPrimary else Colors.textMuted
        Html.span [
            prop.className $"text-right {Fonts.mono} tabular-nums whitespace-nowrap {tone}"
            prop.children [ spokenSide now; Html.text text ]
        ]
    Html.div [
        prop.custom ("data-testid", "change-compare")
        prop.className "flex flex-col"
        prop.children [
            Html.div [
                prop.className $"grid grid-cols-[minmax(0,1fr)_96px_96px] gap-2 border-b border-border-default pb-1.5 {FontSizes.xs} {Colors.textMuted}"
                prop.children [
                    Html.span []
                    Html.span [ prop.className "text-right"; prop.text "Davor" ]
                    Html.span [ prop.className "text-right"; prop.text "Jetzt" ]
                ]
            ]
            for line in compareLines row do
                Html.div [
                    prop.key line.Label
                    prop.className $"grid grid-cols-[minmax(0,1fr)_96px_96px] items-baseline gap-2 border-b border-border-subtle py-2 {FontSizes.compact}"
                    prop.children [
                        Html.span [ prop.className $"truncate {Colors.textSecondary}"; prop.text line.Label ]
                        cell false line.Before
                        cell true line.Now
                    ]
                ]
        ]
    ]

/// „Woraus sich der Unterschied ergibt“, nur mit Zerlegung.
let private causesBlock (row: SpendingTrendRow) : ReactElement =
    match causeParts row with
    | [] -> Html.none
    | parts ->
        Html.div [
            prop.custom ("data-testid", "change-causes")
            prop.className $"flex flex-col gap-1.5 {Radius.tile} border border-border-subtle bg-surface-card px-3 py-2.5"
            prop.children [
                Html.span [ prop.className $"{FontSizes.xs} {Colors.textMuted}"; prop.text "Woraus sich der Unterschied ergibt" ]
                for text, amount in parts do
                    Html.span [
                        prop.key text
                        prop.className $"flex items-baseline justify-between gap-3 {FontSizes.compact}"
                        prop.children [
                            Html.span [ prop.className Colors.textPrimary; prop.text text ]
                            Html.span [ prop.className $"{Fonts.mono} tabular-nums whitespace-nowrap {Colors.textPrimary}"; prop.text amount ]
                        ]
                    ]
            ]
        ]

let private largeBookingBlock (row: SpendingTrendRow) (dispatch: Msg -> unit) : ReactElement =
    match largeBooking row with
    | None -> Html.none
    | Some booking ->
        Html.div [
            prop.className "flex flex-col gap-1"
            prop.children [
                Html.span [ prop.className $"{FontSizes.xs} {Colors.textMuted}"; prop.text booking.Heading ]
                Report.drillEntry
                    "change-single"
                    { Key = string booking.EntryId
                      Date = booking.Day
                      Payee = booking.Payee
                      Amount = booking.Amount
                      Tone = Money.Outgoing
                      Label = booking.Label
                      OnClick = fun () -> dispatch (OpenBooking booking.EntryId) }
            ]
        ]

let private monthsBlock (report: SpendingTrendReport) (row: SpendingTrendRow) : ReactElement =
    let grid = "grid-cols-[32px_minmax(0,1fr)_76px_76px]"
    let barTone (now: bool) = if now then TrendTones.monthNow else TrendTones.monthBefore
    let legend (now: bool) (text: string) =
        Html.span [
            prop.className "flex items-center justify-end gap-1.5"
            prop.children [
                Html.span [ prop.ariaHidden true; prop.className $"h-1.5 w-2.5 rounded-[2px] {barTone now}" ]
                Html.text text
            ]
        ]
    let bar (now: bool) (width: float) =
        Html.span [ prop.className $"block h-1.5 rounded-[3px] {barTone now}"; prop.style [ style.width (length.percent width) ] ]
    let amount (now: bool) (text: string) =
        let tone = if now then Colors.textPrimary else Colors.textMuted
        Html.span [
            prop.className $"text-right {Fonts.mono} tabular-nums whitespace-nowrap {tone}"
            prop.children [ spokenSide now; Html.text text ]
        ]
    Html.div [
        prop.custom ("data-testid", "change-months")
        prop.className "flex flex-col gap-1"
        prop.children [
            Html.div [
                prop.className $"grid {grid} gap-2 {FontSizes.xs} {Colors.textMuted}"
                prop.children [
                    Html.span [ prop.className "col-span-2"; prop.text "Je Monat" ]
                    legend false "Davor"
                    legend true "Jetzt"
                ]
            ]
            Html.ul [
                prop.className "flex flex-col"
                prop.children [
                    for month in monthLines report row do
                        Html.li [
                            prop.key month.Key
                            prop.className $"grid h-9 {grid} items-center gap-2 {FontSizes.xs}"
                            prop.children [
                                Html.span [
                                    prop.className Colors.textSecondary
                                    prop.children [
                                        Html.text month.Label
                                        match month.Year with
                                        | Some year -> Html.span [ prop.className $"block {Colors.textMuted}"; prop.text year ]
                                        | None -> Html.none
                                    ]
                                ]
                                Html.span [
                                    prop.ariaHidden true
                                    prop.className "flex flex-col gap-0.5"
                                    prop.children [
                                        bar false month.BeforeWidth
                                        bar true month.NowWidth
                                    ]
                                ]
                                amount false month.Before
                                amount true month.Now
                            ]
                        ]
                ]
            ]
        ]
    ]

/// Der Inhalt von Panel und Sheet, ohne den Kopf.
let private detail (model: Model) (report: SpendingTrendReport) (row: SpendingTrendRow) (dispatch: Msg -> unit) : ReactElement list =
    let tone = match sectionOf row with MoreSpent -> Report.SpentMore | LessSpent -> Report.SpentLess
    [ Report.trendAmount "change-amount" tone (changeText row.Difference) (directionText row)
      compareTable row
      causesBlock row
      largeBookingBlock row dispatch
      monthsBlock report row
      Html.div [
          prop.className "flex flex-col"
          prop.children [
              Report.ledgerLink "change-ledger-now" (ledgerText model SideNow) (fun () -> dispatch (ShowInLedger SideNow))
              Report.ledgerLink "change-ledger-before" (ledgerText model SideBefore) (fun () -> dispatch (ShowInLedger SideBefore))
          ]
      ] ]

let private detailPanel (model: Model) (report: SpendingTrendReport) (row: SpendingTrendRow) (dispatch: Msg -> unit) : ReactElement =
    Detail.panelWithAppSurface "change-panel" "Entwicklung einer Kategorie" [
        Html.div [
            // Eine andere Zeile beginnt wieder oben.
            prop.key (rowKey row)
            prop.className "flex min-h-0 flex-1 flex-col gap-3.5 overflow-y-auto p-5"
            prop.children [
                Report.trendHead (overlineOf row) row.Name (fun () -> dispatch CloseDetail)
                Html.div [ prop.className "flex flex-col gap-4"; prop.children (detail model report row dispatch) ]
            ]
        ]
    ]

/// Das Sheet unter 1280 px. Es bleibt gerendert und hält beim Ausfahren seinen Inhalt (ADR 0043: genau eine Hülle).
let private detailSheet (model: Model) (dispatch: Msg -> unit) : ReactElement =
    let group, title, body =
        match model.Report, selectedRow model with
        | Success report, Some row ->
            overlineOf row,
            row.Name,
            [ Html.div [ prop.className "flex flex-col gap-4 pb-2"; prop.children (detail model report row dispatch) ] ]
        | _ -> "", "", []
    BottomSheet.viewHeldWithOverline
        group
        { IsOpen = (selectedRow model).IsSome
          OnClose = fun () -> dispatch CloseDetail
          Title = title
          Subtitle = None
          Footer = None }
        body

// ============================================
// Seite
// ============================================

/// Beim Laden steht ein Platzhalter an der Stelle von Karte und Liste.
let private skeleton () : ReactElement =
    let block (className: string) =
        Loading.skeleton { Loading.defaultSkeleton with Shape = Loading.Custom; ClassName = Some className }
    Html.div [
        prop.custom ("data-testid", "change-loading")
        prop.role "status"
        prop.ariaLabel "Wird geladen"
        prop.ariaBusy true
        prop.className "flex flex-col gap-4"
        prop.children [
            block "h-[190px] rounded-xl md:h-[122px]"
            block "-mx-4 h-[560px] md:mx-0 md:rounded-xl"
        ]
    ]

/// Der Report. `head`: der Kopf mit den Tabs der Reports (`Head.view`).
let view (head: ReactElement) (model: Model) (dispatch: Msg -> unit) : ReactElement =
    let desktop = Viewport.isDesktopViewport ()
    let panelViewport = reportPanelFits (Viewport.viewportWidth ())
    let content =
        match model.Report with
        | Failure message -> [ ErrorDisplay.cardCompactWith "Erneut laden" message (Some (fun () -> dispatch RetryLoad)) ]
        | NotAsked
        | Loading -> [ skeleton () ]
        | Success report ->
            match emptyText model report with
            | Some empty -> [ Card.emptyStatePlain "change-empty" empty.Title empty.Reason ]
            | None ->
                [ totalCard model report
                  sectionCard "change-more" "Mehr ausgegeben" MoreSpent model report dispatch
                  sectionCard "change-less" "Weniger ausgegeben" LessSpent model report dispatch ]
    let panel =
        match model.Report, selectedRow model with
        | Success report, Some row when panelViewport -> Some (detailPanel model report row dispatch)
        | _ -> None
    Primitives.Container.full [
        Html.div [
            prop.custom ("data-testid", "reports-page")
            prop.className "flex flex-col gap-4 py-2"
            prop.children [
                head
                periodRow desktop model dispatch
                Html.p [
                    prop.custom ("data-testid", "report-note")
                    prop.className "-mt-1.5 text-xs text-text-muted"
                    prop.text (noteText model)
                ]
                // Der Aufbau bleibt mit und ohne Panel derselbe, damit die Zeile beim Schließen den Fokus bekommen kann.
                Html.div [
                    prop.className "relative"
                    prop.children [
                        match panel with
                        | Some detailPanel -> detailPanel
                        | None -> Html.none
                        Html.div [
                            prop.className (
                                match panel with
                                | Some _ -> $"flex flex-col gap-4 {PanelWidths.columnInsetWide} min-h-[calc(100vh-11rem)]"
                                | None -> "flex flex-col gap-4"
                            )
                            prop.children content
                        ]
                    ]
                ]
                // Esc für Panel, Sheet und das Zeitraum-Sheet am Handy (§7.8 Punkt 6); im Popover nimmt es die Zeitraum-Zeile
                // vorher (`PeriodMenu.row`).
                if (escapeTarget model).IsSome then
                    PageKeys.OnDocument (fun e ->
                        if e.key = "Escape" && not e.defaultPrevented then
                            e.preventDefault ()
                            dispatch DismissedByEscape)
                else
                    Html.none
                if not desktop then PeriodMenu.sheet (periodMenu model dispatch)
                if not panelViewport then detailSheet model dispatch
            ]
        ]
    ]
