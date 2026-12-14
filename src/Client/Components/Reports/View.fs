/// Die Seite „Reports“ mit dem Report „Einnahmen und Ausgaben“ (budgeting-jjy6p, Skizze Board A am PC, C am Handy, E
/// für Zeitraum und Kategorien). Bausteine aus `DesignSystem/Report.fs`; was angezeigt wird, rechnen die reinen
/// Funktionen in `Components.Reports.Types`.
module Components.Reports.View

open Feliz
open Shared.Budgeting
open Types
open Client.DesignSystem
open Components.Reports.Types

/// Der Titel der Seite, bis zum zweiten Report zugleich der Report.
[<Literal>]
let Title = "Einnahmen und Ausgaben"

// ============================================
// Tabelle
// ============================================

let private toDsTone (tone: AmountTone) : Report.Tone =
    match tone with
    | AmountPlain -> Report.Plain
    | AmountSoft -> Report.Soft
    | AmountMuted -> Report.Muted
    | AmountOutlier -> Report.Outlier
    | AmountGain -> Report.Gain
    | AmountLoss -> Report.Loss

let private toDsColumn (column: TableColumn) : Report.Column =
    { Key = column.Key
      Label = column.Label
      Note = column.Note
      Running = column.Running
      Divider = column.Divider
      Title = column.Title }

/// Die Monatsbeträge einer Zeile mit Buchungen öffnen sie (am PC, budgeting-rp097, `cellTargets`).
let private cellActions
    (incomeCategory: System.Guid option)
    (shell: DrillShape option)
    (model: Model)
    (slots: ColumnSlot list)
    (row: TableRow)
    (dispatch: Msg -> unit)
    : Report.CellAction option list =
    cellTargets shell model.Drill slots row
    |> List.map (
        Option.map (fun target ->
            ({ Label = target.Label
               Selected = target.Selected
               OnClick = fun () -> dispatch (OpenDrill (target.Subject, incomeCategory, Some target.Month)) }
            : Report.CellAction))
    )

/// Eine Zeile aus `tableRows` als Zeile des Bausteins, mit den Rückrufen fürs Klappen, „Alle wählen“ und die Buchungen.
let private toDsRow
    (incomeCategory: System.Guid option)
    (shell: DrillShape option)
    (model: Model)
    (slots: ColumnSlot list)
    (dispatch: Msg -> unit)
    (row: TableRow)
    : Report.Row =
    let toggle fold = fun () -> dispatch (ToggleFold fold)
    { Key = row.Key
      Label = row.Label
      Kind =
        match row.Kind with
        | SectionRow (fold, isOpen) -> Report.Section (isOpen, toggle fold)
        | GroupRow (fold, isOpen) -> Report.Group (isOpen, toggle fold)
        | ItemRow depth -> Report.Item depth
        | TotalRow -> Report.Total
        | NoCategoryRow -> Report.Empty ("Alle wählen", fun () -> dispatch SelectAllCategories)
      Cells = row.Cells |> List.map (fun c -> ({ Text = c.Text; Tone = toDsTone c.Tone } : Report.Cell))
      // Am Handy öffnet ein Tipp auf die Zeile das Sheet mit dem neuesten vollen Monat.
      Open =
        match row.Kind, row.Subject with
        | ItemRow _, Some subject -> Some (fun () -> dispatch (OpenDrill (subject, incomeCategory, None)))
        | _ -> None
      CellActions = cellActions incomeCategory shell model slots row dispatch }

let private reportTable
    (incomeCategory: System.Guid option)
    (shell: DrillShape option)
    (desktop: bool)
    (model: Model)
    (report: IncomeExpenseReport)
    (shown: IncomeExpenseReport)
    (dispatch: Msg -> unit)
    : ReactElement =
    let slots = columnSlots desktop shown
    Report.table
        "report-table"
        (if desktop then Report.Wide else Report.Narrow)
        "Kategorie"
        (tableColumns desktop shown |> List.map toDsColumn)
        (tableRows desktop model.Folds (showsNoCategoryChosen model.Excluded report) shown
         |> List.map (toDsRow incomeCategory shell model slots dispatch))

// ============================================
// Buchungen zu einem Betrag (budgeting-rp097)
// ============================================

let private entryLines (dispatch: Msg -> unit) (entries: DrillEntry list) : Report.DrillEntryLine list =
    entries
    |> List.map (fun e ->
        let payee = e.Payee |> Option.defaultValue NoPayeeText
        let amount = euroText e.Amount
        let day = e.Date.ToString "dd.MM.yyyy"
        { Key = string e.EntryId
          Date = entryDateText e.Date
          Payee = payee
          Amount = amount
          Tone = e.Tone
          Label = $"{payee}, {amount}, {day}, im Kassenbuch öffnen"
          OnClick = fun () -> dispatch (OpenDrillEntry e.EntryId) })

/// Die Buchungen eines Monats: beim Laden das Skelett, ein Fehler mit „Erneut laden“, ohne Buchung ein Satz.
let private entriesBlock (incomeCategory: System.Guid option) (shell: DrillShape) (drill: Drill) (dispatch: Msg -> unit) : ReactElement =
    match drill.Entries with
    | NotAsked
    | Loading -> Loading.txListSkeleton 3
    | Failure message -> ErrorDisplay.cardCompactWith "Erneut laden" message (Some (fun () -> dispatch (RetryDrill incomeCategory)))
    | Success { Lines = [] } -> Card.noEntriesInMonth "report-drill-empty" Card.NoEntriesInline
    | Success entries -> Report.drillEntries (shell = DrillSheet) (entryLines dispatch (shownEntries shell entries.Lines))

/// Das Panel am PC (Board B): Kopf, Betrag mit Satz zum Ø, die Buchungen, „Im Kassenbuch zeigen →“. Nicht modal: die
/// Tabelle daneben bleibt bedienbar.
let private drillPanel (incomeCategory: System.Guid option) (report: IncomeExpenseReport) (drill: Drill) (row: DrillRow) (dispatch: Msg -> unit) : ReactElement =
    let amount = amountIn report row drill.Month
    Detail.panelWith "report-drill-panel" $"Buchungen {row.Name}, {monthLabel (monthKeyOf drill.Month)}" [
        Html.div [
            prop.className "flex min-h-0 flex-1 flex-col gap-3.5 overflow-y-auto p-5"
            prop.children [
                Report.drillHead (panelOverline row drill.Month) row.Name (fun () -> dispatch CloseDrill)
                Report.drillAmount (euroText amount) (deviationText true amount row.Figures.Average (isOutlierIn row drill.Month))
                entriesBlock incomeCategory DrillPanel drill dispatch
                if canShowInLedger drill then
                    Report.ledgerLink false PanelLedgerText (fun () -> dispatch ShowDrillInLedger)
            ]
        ]
    ]

/// Der Inhalt des Sheets am Handy (Board D): zwei Kacheln, die Monate mit Balken, darunter die ersten drei Buchungen des
/// gewählten Monats und der Weg ins Kassenbuch.
let private drillSheetBody (incomeCategory: System.Guid option) (model: Model) (report: IncomeExpenseReport) (drill: Drill) (row: DrillRow) (dispatch: Msg -> unit) : ReactElement =
    let first, last = rangeOf model
    let amount = amountIn report row drill.Month
    let count = drillEntryCount drill
    Html.div [
        prop.custom ("data-testid", "report-drill-sheet")
        prop.className "flex flex-col gap-3 pb-2"
        prop.children [
            Report.figureTiles [
                averageTileLabel report.FullMonths, (row.Figures.Average |> Option.map (fun a -> euroText a.Amount) |> Option.defaultValue "–")
                sumTileLabel first last, euroText row.Figures.Total.Amount
            ]
            Report.monthLines [
                for bar in monthBars report row do
                    ({ Key = monthKeyOf bar.Month
                       Month = bar.Label
                       Running = bar.Running
                       Amount = amountText false bar.Amount
                       Width = bar.Width
                       Outlier = bar.Outlier
                       Selected = (bar.Month = drill.Month)
                       Label = monthLineLabel bar.Month bar.Amount bar.Outlier
                       OnClick = fun () -> dispatch (ChooseDrillMonth (bar.Month, incomeCategory)) } : Report.MonthLine)
            ]
            Report.monthEntriesHead
                (match count with
                 | Some n -> monthEntriesText drill.Month n
                 | None -> monthNameLabel (monthKeyOf drill.Month))
                (deviationText false amount row.Figures.Average (isOutlierIn row drill.Month))
            entriesBlock incomeCategory DrillSheet drill dispatch
            if canShowInLedger drill then
                Report.ledgerLink true (sheetLedgerText count) (fun () -> dispatch ShowDrillInLedger)
        ]
    ]

/// Das Sheet am Handy und unter 1280 px (`ReportPanelMinWidth`). Es bleibt gerendert und hält beim Ausfahren seinen Inhalt (ADR 0043: genau
/// eine Hülle).
let private drillSheet (incomeCategory: System.Guid option) (shell: DrillShape option) (model: Model) (dispatch: Msg -> unit) : ReactElement =
    let shown =
        match model.Report, model.Drill, shell with
        | Success report, Some drill, Some DrillSheet ->
            drillRow report drill.Subject |> Option.map (fun row -> report, drill, row)
        | _ -> None
    let group, title, body =
        match shown with
        | Some (report, drill, row) -> row.Group, row.Name, [ drillSheetBody incomeCategory model report drill row dispatch ]
        | None -> "", "", []
    BottomSheet.viewHeldWithOverline
        group
        { IsOpen = shown.IsSome
          OnClose = fun () -> dispatch CloseDrill
          Title = title
          Subtitle = None
          Footer = None }
        body

// ============================================
// Menüs
// ============================================

let private periodBody (model: Model) (dispatch: Msg -> unit) : ReactElement =
    let first, last = rangeOf model
    let isCustom =
        match model.Period with
        | Custom _ -> true
        | Preset _ -> false
    let choices = monthChoices model.CurrentMonth model.FirstBooking model.Period |> List.map (fun m -> monthKeyOf m, shortMonthYear m)
    let onMonth (msg: MonthIndex -> Msg) (value: string) = tryMonthIndex value |> Option.iter (msg >> dispatch)
    Html.div [
        prop.custom ("data-testid", "report-period-menu")
        prop.className "flex flex-col gap-3"
        prop.children [
            // Eine kurze Auswahl (§7.9): am PC steht der Fokus beim Öffnen auf der gewählten Vorgabe, ↑↓ bewegen ihn,
            // Enter wählt; schließt das Menü, geht der Fokus zurück auf den Knopf.
            PickerParts.ShortChoiceFor "report-period-options" (Some $"[data-testid=\"{menuTrigger PeriodMenu}\"]") [
                Report.periodOptions [
                    for preset in presets do
                        Report.periodOption
                            "report-period-option"
                            (periodName (Preset preset))
                            (presetHint model.CurrentMonth model.FirstBooking preset)
                            (model.Period = Preset preset)
                            (fun () -> dispatch (ChoosePreset preset))
                    Report.periodOption "report-period-option" "Frei" "" isCustom (fun () -> dispatch ChooseCustom)
                ]
            ]
            Html.div [
                prop.className "flex gap-2"
                prop.children [
                    Report.monthSelect "report-period-from" "Von" (monthKeyOf first) choices (onMonth ChooseFrom)
                    Report.monthSelect "report-period-to" "Bis" (monthKeyOf last) choices (onMonth ChooseTo)
                ]
            ]
        ]
    ]

let private categoryBody (model: Model) (dispatch: Msg -> unit) : ReactElement =
    // Die Kategorien der letzten Antwort: lädt ein anderer Zeitraum, bleibt das offene Menü stehen.
    let groups = model.Categories
    let selected (id: System.Guid) = not (model.Excluded.Contains id)
    let rows =
        groups
        |> List.collect (fun (groupName, categories) ->
            match categories |> List.filter (fun (_, name) -> matchesSearch model.CategorySearch groupName name) with
            | [] -> []
            | matching ->
                let ids = categories |> List.map fst
                let chosen = ids |> List.filter selected |> List.length
                let state =
                    if chosen = ids.Length then MultiSelect.Checked
                    elif chosen = 0 then MultiSelect.Unchecked
                    else MultiSelect.Partial
                Report.GroupChoice (
                    "group-" + groupName,
                    groupName,
                    state,
                    groupCountText chosen ids.Length,
                    fun () -> dispatch (ToggleCategoryGroup ids)
                )
                :: (matching
                    |> List.map (fun (id, name) ->
                        Report.CategoryChoice (string id, name, selected id, fun () -> dispatch (ToggleCategory id)))))
    let countText =
        match selectionCountsOf model.Excluded groups with
        | _, 0 -> ""
        | chosen, total -> $"{chosen} von {total}"
    Report.categoryFilter
        model.CategorySearch
        (SearchCategories >> dispatch)
        countText
        (fun () -> dispatch SelectAllCategories)
        (fun () -> dispatch SelectNoCategories)
        rows

/// Am PC ein Popover unter dem Knopf.
let private popover (model: Model) (menu: Menu) (dispatch: Msg -> unit) (body: ReactElement) : ReactElement =
    FilterPopover.view
        { IsOpen = model.Menu = Some menu
          OnClose = fun () -> dispatch CloseMenu
          WidthClassName = FilterPopover.payeeWidthClass }
        [ body ]

/// Am Handy ein Sheet von unten (ADR 0043: zur Renderzeit genau eine Hülle).
let private sheet (model: Model) (menu: Menu) (title: string) (dispatch: Msg -> unit) (body: ReactElement) : ReactElement =
    BottomSheet.view
        { IsOpen = model.Menu = Some menu
          OnClose = fun () -> dispatch CloseMenu
          Title = title
          Subtitle = None
          Footer = None }
        [ body ]

// ============================================
// Kopf
// ============================================

/// Die Monate des Zeitraums mit ihrer Art, für den Satz unter dem Kopf, bevor die Antwort da ist.
let private monthsOfRange (current: MonthIndex) (first: MonthIndex) (last: MonthIndex) : ReportMonth list =
    [ first..last ] |> List.map (fun m -> { Month = monthKeyOf m; Kind = monthKind (monthKeyOf current) (monthKeyOf m) })

let private stepButtons (model: Model) (dispatch: Msg -> unit) =
    Report.stepButton "report-earlier" "Früherer Zeitraum" Report.Earlier false (fun () -> dispatch ShiftEarlier),
    Report.stepButton
        "report-later"
        "Späterer Zeitraum"
        Report.Later
        (not (canShiftLater model.CurrentMonth model.FirstBooking model.Period))
        (fun () -> dispatch ShiftLater)

/// Der Knopf, der `menu` öffnet und schließt, am PC und am Handy (`fill`: volle Breite).
let private menuButtonFor (model: Model) (dispatch: Msg -> unit) (fill: bool) (menu: Menu) (label: string) (detail: string option) =
    Report.menuButton
        (menuTrigger menu)
        label
        detail
        (model.Menu = Some menu)
        fill
        (fun () -> dispatch (if model.Menu = Some menu then CloseMenu else OpenMenu menu))

/// Der Schalter für alle Gruppen, am PC und am Handy (budgeting-ys1w7): der Text nach dem Stand der Gruppen, die die
/// Tabelle zeigt (`shown`), nur wenn sie eine zeigt.
let private groupsToggle (model: Model) (shown: IncomeExpenseReport option) (dispatch: Msg -> unit) : ReactElement =
    match groupsToggleFor model.Folds (shownGroupNames shown) with
    | Some toggle -> Button.quietToggle "report-groups-toggle" toggle.Text (fun () -> dispatch (SetAllGroups toggle.Opens))
    | None -> Html.none

let private header (desktop: bool) (model: Model) (shown: IncomeExpenseReport option) (dispatch: Msg -> unit) : ReactElement =
    let first, last = rangeOf model
    let report =
        match model.Report with
        | Success r -> Some r
        | _ -> None
    let earlier, later = stepButtons model dispatch
    let categoryText = categoryButtonText model.Excluded report
    let months = report |> Option.map (fun r -> r.Months) |> Option.defaultValue (monthsOfRange model.CurrentMonth first last)
    // Esc schließt das offene Menü und gibt den Fokus an seinen Auslöser (Styleguide §7.8 Punkt 6), auch wenn der Fokus
    // im Popover stand: dort nimmt `FilterPopover` das Esc und hält es an, deshalb hört der Kopf in der Capture-Phase.
    // Den Fokus setzt `update` (`MenuDismissedByEscape`).
    let escape =
        prop.custom (
            "onKeyDownCapture",
            fun (e: Browser.Types.KeyboardEvent) ->
                if (escapeFocusTarget e.key model.Menu).IsSome then dispatch MenuDismissedByEscape
        )
    if desktop then
        Html.div [
            prop.className "flex flex-col gap-3"
            prop.children [
                PageHeader.top None Title None []
                Html.div [
                    escape
                    prop.className "flex flex-wrap items-center gap-2 -mt-1"
                    prop.children [
                        Html.div [
                            prop.className "flex items-center gap-1"
                            prop.children [
                                earlier
                                // Das Popover hängt unter dem Menüknopf, nicht unter ‹ (Skizze Board E).
                                Html.div [
                                    prop.className "relative"
                                    prop.children [
                                        menuButtonFor model dispatch false PeriodMenu (periodName model.Period) (Some (spanText first last))
                                        popover model PeriodMenu dispatch (periodBody model dispatch)
                                    ]
                                ]
                                later
                            ]
                        ]
                        Html.div [
                            prop.className "relative"
                            prop.children [
                                menuButtonFor model dispatch false CategoryMenu categoryText None
                                popover model CategoryMenu dispatch (categoryBody model dispatch)
                            ]
                        ]
                        groupsToggle model shown dispatch
                    ]
                ]
                Html.p [
                    prop.custom ("data-testid", "report-note")
                    prop.className "text-xs text-text-muted"
                    prop.text (noteText months)
                ]
            ]
        ]
    else
        Html.div [
            prop.className "flex flex-col gap-2.5"
            prop.children [
                PageHeader.top None Title None []
                Html.div [
                    // 8 px zwischen ‹, Zeitraum und › (§7.15, Skizze Board C).
                    prop.className "flex items-center gap-2 -mt-1"
                    prop.children [
                        earlier
                        Html.div [
                            prop.className "flex-1 min-w-0"
                            prop.children [ menuButtonFor model dispatch true PeriodMenu (periodName model.Period) None ]
                        ]
                        later
                    ]
                ]
                // Der Schalter neben dem Kategorien-Knopf, damit der Kopf nicht höher wird.
                Html.div [
                    prop.className "flex items-center gap-2"
                    prop.children [
                        Html.div [
                            prop.className "flex-1 min-w-0"
                            prop.children [ menuButtonFor model dispatch true CategoryMenu categoryText None ]
                        ]
                        groupsToggle model shown dispatch
                    ]
                ]
                Html.p [
                    prop.custom ("data-testid", "report-note")
                    prop.className "text-xs text-text-muted"
                    prop.text (mobileNoteText first last months)
                ]
                sheet model PeriodMenu "Zeitraum" dispatch (periodBody model dispatch)
                sheet model CategoryMenu "Kategorien" dispatch (categoryBody model dispatch)
            ]
        ]

// ============================================
// Seite
// ============================================

/// Die Seite. `incomeCategory`: die Id von „Inflow: Ready to Assign“ aus der Kategorienliste, für die Buchungen eines
/// Payees (budgeting-rp097).
let view (incomeCategory: System.Guid option) (model: Model) (dispatch: Msg -> unit) : ReactElement =
    let desktop = Viewport.isDesktopViewport ()
    // Die Reports zeigen das Panel erst ab 1280 px (`ReportPanelMinWidth`), nicht ab 1024 px wie die anderen Seiten.
    let viewportWidth = Viewport.viewportWidth ()
    let panelViewport = reportPanelFits viewportWidth
    // Die Hülle folgt der Breite dieses Renders: nach einem Breitenwechsel zeigt die andere denselben Monat.
    let shell = drillShell viewportWidth model
    // Der Report nach dem Kategorienfilter, einmal je Render für den Schalter im Kopf und die Tabelle.
    let shown = shownReport model
    let content =
        match model.Report, shown with
        | Failure message, _ -> ErrorDisplay.cardCompactWith "Erneut laden" message (Some (fun () -> dispatch RetryLoad))
        | Success report, Some filtered -> reportTable incomeCategory shell desktop model report filtered dispatch
        | _ -> Loading.tableSkeleton (if desktop then 9 else 4) 12
    let panel =
        match model.Report, model.Drill, shell with
        | Success report, Some drill, Some DrillPanel ->
            drillRow report drill.Subject |> Option.map (fun row -> drillPanel incomeCategory report drill row dispatch)
        | _ -> None
    Primitives.Container.full [
        Html.div [
            prop.custom ("data-testid", "reports-page")
            prop.className "flex flex-col gap-4 py-2 md:gap-[18px]"
            prop.children [
                header desktop model shown dispatch
                // Esc schließt das Panel und gibt den Fokus an die Zelle zurück (§7.8 Punkt 6); ein offenes Menü nimmt
                // Esc zuerst (`drillEscapeTarget`).
                if panel.IsSome then
                    PageKeys.OnDocument (fun e ->
                        if e.key = "Escape" && not e.defaultPrevented && (drillEscapeTarget model).IsSome then
                            e.preventDefault ()
                            dispatch DrillDismissedByEscape)
                else
                    // Der Platz bleibt, damit die Tabelle danach an derselben Stelle steht und nicht neu entsteht.
                    Html.none
                // Die Hülle wie in Kassenbuch und Budget (§7.6): unter dem Seitenkopf, die Tabelle bleibt daneben. Der
                // Aufbau bleibt mit und ohne Panel derselbe, damit die Tabelle beim Schließen nicht neu entsteht und die
                // Zelle den Fokus bekommen kann.
                Html.div [
                    prop.className "relative"
                    prop.children [
                        match panel with
                        | Some drillPanel -> drillPanel
                        | None -> Html.none
                        Html.div [
                            prop.className (
                                match panel with
                                | Some _ -> $"{Tokens.PanelWidths.columnInsetWide} min-h-[calc(100vh-11rem)]"
                                | None -> ""
                            )
                            prop.children [ content ]
                        ]
                    ]
                ]
                if not panelViewport then drillSheet incomeCategory shell model dispatch
            ]
        ]
    ]
