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

/// Eine Spalte nach der ersten: ein Monat (Stelle in `Months`), der Durchschnitt oder die Summe.
type private Slot =
    | MonthSlot of index: int * month: ReportMonth
    | AverageSlot
    | TotalSlot

/// Die Spalten: am PC die Monate ältester zuerst, dann Ø und Summe; am Handy Ø, die Monate neueste zuerst, dann Summe.
let private slotsOf (desktop: bool) (report: IncomeExpenseReport) : Slot list =
    let months = report.Months |> List.mapi (fun i m -> MonthSlot (i, m))
    if desktop then months @ [ AverageSlot; TotalSlot ] else [ AverageSlot ] @ List.rev months @ [ TotalSlot ]

let private columnOf (desktop: bool) (report: IncomeExpenseReport) (slot: Slot) : Report.Column =
    match slot with
    | MonthSlot (_, month) ->
        let label, note = monthHeader month
        { Key = month.Month; Label = label; Note = note; Running = month.Kind = CurrentMonth; Divider = false; Title = None }
    | AverageSlot ->
        let full = report.Months |> List.filter (fun m -> m.Kind = PastMonth)
        let title =
            match full with
            | [] -> None
            | _ -> Some $"Durchschnitt über {shortMonthLabel (List.head full).Month} bis {shortMonthLabel (List.last full).Month}"
        { Key = "avg"; Label = averageHeader report.FullMonths; Note = None; Running = false; Divider = desktop; Title = title }
    | TotalSlot -> { Key = "total"; Label = "Summe"; Note = None; Running = false; Divider = false; Title = None }

let private toDsTone (tone: AmountTone) : Report.Tone =
    match tone with
    | AmountPlain -> Report.Plain
    | AmountSoft -> Report.Soft
    | AmountMuted -> Report.Muted
    | AmountOutlier -> Report.Outlier
    | AmountGain -> Report.Gain
    | AmountLoss -> Report.Loss

/// Die Art einer Zeile für die Töne: eine Zeile darunter (Ø gedämpft), eine Summe oder Netto.
type private Line =
    | DetailLine
    | SumLine
    | NetLine

/// Die Zellen einer Zeile in der Folge der Spalten. `outliers`: die Monate mit gelber Zelle (nur Ausgabenzeilen).
let private cellsOf (slots: Slot list) (line: Line) (outliers: string list) (figures: ReportFigures) : Report.Cell list =
    let net = line = NetLine
    let cell soft outlier (amount: decimal) : Report.Cell =
        { Text = amountText net amount; Tone = toDsTone (amountTone net soft outlier amount) }
    slots
    |> List.map (fun slot ->
        match slot with
        | MonthSlot (index, month) ->
            let amount = figures.ByMonth |> List.tryItem index |> Option.map (fun m -> m.Amount) |> Option.defaultValue 0m
            cell (month.Kind <> PastMonth) (List.contains month.Month outliers) amount
        | AverageSlot ->
            match figures.Average with
            | Some average -> cell (line = DetailLine) false average.Amount
            | None -> ({ Text = ""; Tone = Report.Muted } : Report.Cell)
        | TotalSlot -> cell false false figures.Total.Amount)

/// Die Zeilen der Tabelle: Einnahmen je Payee mit Summe, Ausgaben je Gruppe mit ihren Kategorien, „Ohne Kategorie“, die
/// Summe der Ausgaben und Netto. Ein zugeklappter Abschnitt zeigt seine Summe in der Kopfzeile. `noCategory`: alle
/// Kategorien sind abgewählt, unter „Ausgaben“ steht statt der Gruppen der leere Zustand mit „Alle wählen“.
let private rowsOf (desktop: bool) (toggled: Set<Fold>) (noCategory: bool) (slots: Slot list) (report: IncomeExpenseReport) (dispatch: Msg -> unit) : Report.Row list =
    let opened = isOpen desktop toggled
    let toggle fold = fun () -> dispatch (ToggleFold fold)
    let section key label fold (sum: ReportFigures) : Report.Row =
        let isOpenNow = opened fold
        { Key = key
          Label = label
          Kind = Report.Section (isOpenNow, toggle fold)
          Cells = if isOpenNow then [] else cellsOf slots SumLine [] sum }
    let total key label line figures : Report.Row =
        { Key = key; Label = label; Kind = Report.Total; Cells = cellsOf slots line [] figures }
    let expenseItem (depth: int) (row: ExpenseRow) : Report.Row =
        { Key = (match row.CategoryId with Some id -> string id | None -> "ohne-kategorie")
          Label = row.Name
          Kind = Report.Item depth
          Cells = cellsOf slots DetailLine row.Outliers row.Figures }
    [ yield section "income" "Einnahmen" IncomeSection report.IncomeSum
      if opened IncomeSection then
          for income in report.Income do
              yield
                  // „payee:“ vor einem Namen, „payee-ohne“ ohne Payee: kein Name erreicht den Schlüssel ohne Payee.
                  { Key = (match income.Payee with Some payee -> "payee:" + payee | None -> "payee-ohne")
                    Label = income.Payee |> Option.defaultValue "ohne Payee"
                    Kind = Report.Item 1
                    Cells = cellsOf slots DetailLine [] income.Figures }
          yield total "income-sum" "Summe Einnahmen" SumLine report.IncomeSum
      yield section "expenses" "Ausgaben" ExpenseSection report.ExpenseSum
      if opened ExpenseSection then
          if noCategory then
              yield
                  { Key = "no-category"
                    Label = "Keine Kategorie gewählt."
                    Kind = Report.Empty ("Alle wählen", fun () -> dispatch SelectAllCategories)
                    Cells = [] }
          for group in report.Expenses do
              let fold = GroupFold group.Name
              yield
                  { Key = "group-" + group.Name
                    Label = group.Name
                    Kind = Report.Group (opened fold, toggle fold)
                    Cells = cellsOf slots SumLine [] group.Sum }
              if opened fold then
                  for row in group.Categories do
                      yield expenseItem 2 row
          match report.Uncategorized with
          | Some row -> yield expenseItem 1 row
          | None -> ()
          yield total "expense-sum" "Summe Ausgaben" SumLine report.ExpenseSum
      yield total "net" "Netto" NetLine report.Net ]

let private reportTable (desktop: bool) (model: Model) (report: IncomeExpenseReport) (dispatch: Msg -> unit) : ReactElement =
    let shown = withoutCategories model.Excluded report
    let slots = slotsOf desktop shown
    Report.table
        "report-table"
        (if desktop then Report.Wide else Report.Narrow)
        "Kategorie"
        (slots |> List.map (columnOf desktop shown))
        (rowsOf desktop model.Toggled (showsNoCategoryChosen model.Excluded report) slots shown dispatch)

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

let private toggleMenu (model: Model) (menu: Menu) (dispatch: Msg -> unit) =
    fun () -> dispatch (if model.Menu = Some menu then CloseMenu else OpenMenu menu)

let private header (desktop: bool) (model: Model) (dispatch: Msg -> unit) : ReactElement =
    let first, last = rangeOf model
    let report =
        match model.Report with
        | Success r -> Some r
        | _ -> None
    let earlier, later = stepButtons model dispatch
    let categoryText = categoryButtonText model.Excluded report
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
                            prop.className "relative flex items-center gap-1"
                            prop.children [
                                earlier
                                Report.menuButton
                                    (menuTrigger PeriodMenu)
                                    (periodName model.Period)
                                    (Some (spanText first last))
                                    (model.Menu = Some PeriodMenu)
                                    false
                                    (toggleMenu model PeriodMenu dispatch)
                                later
                                popover model PeriodMenu dispatch (periodBody model dispatch)
                            ]
                        ]
                        Html.div [
                            prop.className "relative"
                            prop.children [
                                Report.menuButton (menuTrigger CategoryMenu) categoryText None (model.Menu = Some CategoryMenu) false (toggleMenu model CategoryMenu dispatch)
                                popover model CategoryMenu dispatch (categoryBody model dispatch)
                            ]
                        ]
                    ]
                ]
                Html.p [
                    prop.custom ("data-testid", "report-note")
                    prop.className "text-xs text-text-muted"
                    prop.text (noteText (report |> Option.map (fun r -> r.Months) |> Option.defaultValue (monthsOfRange model.CurrentMonth first last)))
                ]
            ]
        ]
    else
        Html.div [
            prop.className "flex flex-col gap-2.5"
            prop.children [
                PageHeader.top None Title None []
                Html.div [
                    prop.className "flex items-center gap-1.5 -mt-1"
                    prop.children [
                        earlier
                        Html.div [
                            prop.className "flex-1 min-w-0"
                            prop.children [
                                Report.menuButton (menuTrigger PeriodMenu) (periodName model.Period) None (model.Menu = Some PeriodMenu) true (toggleMenu model PeriodMenu dispatch)
                            ]
                        ]
                        later
                    ]
                ]
                Report.menuButton (menuTrigger CategoryMenu) categoryText None (model.Menu = Some CategoryMenu) true (toggleMenu model CategoryMenu dispatch)
                Html.p [
                    prop.custom ("data-testid", "report-note")
                    prop.className "text-xs text-text-muted"
                    prop.text (mobileNoteText first last)
                ]
                sheet model PeriodMenu "Zeitraum" dispatch (periodBody model dispatch)
                sheet model CategoryMenu "Kategorien" dispatch (categoryBody model dispatch)
            ]
        ]

// ============================================
// Seite
// ============================================

let view (model: Model) (dispatch: Msg -> unit) : ReactElement =
    let desktop = Viewport.isDesktopViewport ()
    let content =
        match model.Report with
        | Failure message -> ErrorDisplay.cardCompactWith "Erneut laden" message (Some (fun () -> dispatch RetryLoad))
        | Success report -> reportTable desktop model report dispatch
        | NotAsked
        | Loading -> Loading.tableSkeleton (if desktop then 9 else 4) 12
    Primitives.Container.full [
        Html.div [
            prop.custom ("data-testid", "reports-page")
            prop.className "flex flex-col gap-4 py-2 md:gap-[18px]"
            prop.children [ header desktop model dispatch; content ]
        ]
    ]
