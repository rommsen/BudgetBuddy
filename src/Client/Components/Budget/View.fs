/// Die Budget-Seite (budgeting-k7wmd, neu aufgebaut in budgeting-g8s3w). Eine Seite mit zwei Ebenen:
/// Die Liste zeigt, wie es steht. Der Inspektor enthält alles zu einer Kategorie, ab 1024 px als
/// Panel neben der Liste, darunter als `BottomSheet`, beide mit fester Höhe. Eine Zeile wählt die
/// Kategorie, alle Aktionen liegen im Inspektor.
///
/// Am Handy Zeilen ohne horizontales Scrollen, ab md eine Tabelle mit fünf Spalten.
///
/// Ausschließlich Design-System-Bausteine und Tokens (Styleguide-Gate `design-system-001`).
/// Ein negatives Zu verteilen steht als roter Block mit „Ausgleichen ›“ im Kopf (budgeting-q8m4z, budgeting-xq9zb).
module Components.Budget.View

open Feliz
open Fable.Core.JsInterop
open Shared.Domain
open Shared.Budgeting
open Types
open Components.Budget.Types
open Components.Budget.Month
open Components.Budget.Targets
open Components.Budget.Moves
open Components.Budget.Inspector
open Client.DesignSystem
open Client.DesignSystem.Tokens
open Components.Budget.MonthView
open Components.Budget.TargetsView
open Components.Budget.MovesView
open Components.Budget.InspectorView

/// Wo der Fokus steht, für `pageListAction`. Das Suchfeld erkennt sie an seiner Hülle.
let private keyFocus (target: obj) : KeyFocus =
    let tag: string = target?tagName
    if tag = "INPUT" || tag = "TEXTAREA" || tag = "SELECT" then
        if isNull (target?closest ("[data-testid='budget-category-search']")) then TextField else SearchField
    else
        OtherFocus

/// Die Tasten der Seite ab 1024 px über `PageKeys.OnDocument` (Handler am Dokument: nach einem Klick auf eine
/// Tabellenzeile steht der Fokus auf `body` und erreicht kein Element der Seite). `defaultPrevented` heißt, `Tabs`
/// hat die Taste schon genommen, so wechselt ein Druck genau einen Tab. Mit Zusatztaste gehört der Pfeil dem Browser
/// (Alt und Links: zurück) oder dem Feld (Umschalt: markieren). Ein Zeichen ohne Feldfokus setzt den Fokus in die
/// Suche; der Browser schreibt es dann dorthin, Umschalt ist dabei erlaubt (Großbuchstaben).
let private pageKeys (model: Model) (dispatch: Msg -> unit) =
    PageKeys.OnDocument (fun e ->
        let command = e.altKey || e.ctrlKey || e.metaKey
        match pageListAction model e.key (keyFocus e.target) e.shiftKey command e.defaultPrevented with
        | ListKeys.TypeIntoSearch ->
            let search: obj = Browser.Dom.document.querySelector "[data-testid='budget-category-search'] input"
            if not (isNull search) then search?focus ()
        | action ->
            match pageKeyOf action with
            | LeaveKey -> ()
            | key ->
                e.preventDefault ()
                dispatch (PageKeyPressed key))

// ============================================
// Seite
// ============================================

/// Der Knopf Historie: öffnet die allgemeine Historie `#/budget/history` (budgeting-h7q4v). Ab `md` Symbol und
/// „Historie“, am Handy nur das Symbol mit 48 px (`Button.headTool`, budgeting-hv4t8).
let private historyButton (dispatch: Msg -> unit) =
    Button.headTool "budget-history-button" (Icons.clock Icons.Row) "Historie" "Historie" None (fun () -> dispatch OpenGeneralHistory)

/// Die Farbe eines Gruppenkopfs im Bericht: Rot Fehler, Gelb braucht dich, Grün gelungen (ADR 0087).
type private ReportTone =
    | ToneError
    | ToneAttention
    | ToneSuccess

/// Eine Gruppe des Berichts: Kopf und je Kategorie eine Zeile, leer fällt sie weg.
let private reportGroup (testId: string) (title: string) (tone: ReportTone) (rows: (string * string option) list) =
    let titleClass =
        match tone with
        | ToneError -> $"{Tokens.FontSizes.xs} font-medium {Tokens.Colors.error}"
        | ToneAttention -> $"{Tokens.FontSizes.xs} font-medium {Tokens.Colors.attention}"
        | ToneSuccess -> $"{Tokens.FontSizes.xs} font-medium {Tokens.Colors.success}"
    if List.isEmpty rows then
        Html.none
    else
        Html.div [
            prop.custom ("data-testid", testId)
            prop.className "flex flex-col gap-1"
            prop.children [
                Html.p [ prop.className titleClass; prop.text $"{title} ({List.length rows})" ]
                // Der Name allein ist kein Schlüssel: zwei Gruppen können eine Kategorie gleichen Namens haben.
                for index, (name, detail) in List.indexed rows do
                    Html.div [
                        prop.key $"{index}-{name}"
                        prop.className "flex flex-col"
                        prop.children [
                            Html.span [ prop.className ListRoles.primary; prop.text name ]
                            match detail with
                            | Some text -> Html.span [ prop.className ListRoles.muted; prop.text text ]
                            | None -> ()
                        ]
                    ]
            ]
        ]

/// Der einmalige Lauf "Targets nach YNAB schreiben" (budgeting-e2z7v): Bestätigung, Warten, Bericht mit "Geschrieben",
/// "Mit Abweichung" und "Fehlgeschlagen", nach einem 429 auch die offenen Kategorien. Die Gruppen bildet
/// `targetsToYnabGroups`.
let private targetsToYnabDialog (model: Model) (dispatch: Msg -> unit) =
    let close () = dispatch CloseWriteAllTargets
    match model.TargetsToYnab with
    | TargetsToYnabClosed -> Html.none
    | TargetsToYnabAsking ->
        Modal.confirm
            true
            "Targets nach YNAB schreiben"
            "BB schreibt jedes Target nach YNAB, das dort abweicht. Wochentag und Tag im Monat kann BB in YNAB nicht setzen: Ändern sich Art oder Rhythmus, gehen sie dort verloren."
            "Schreiben"
            (fun () -> dispatch ConfirmWriteAllTargets)
            close
    | TargetsToYnabRunning -> Modal.loading true "Targets werden nach YNAB geschrieben …"
    | TargetsToYnabFailed message -> Modal.alert true "Targets nach YNAB schreiben" $"Nichts geschrieben: {message}" "Schließen" close
    | TargetsToYnabDone report ->
        let groups = Components.Budget.TargetEdit.targetsToYnabGroups report
        Modal.view
            { Modal.defaultProps with IsOpen = true; Title = Some "Targets nach YNAB"; OnClose = close; Size = Modal.Small }
            [ Modal.body [
                  Html.div [
                      prop.custom ("data-testid", "targets-to-ynab-report")
                      prop.className "flex flex-col gap-4"
                      prop.children [
                          if report.RateLimited then
                              Html.p [
                                  prop.className ListRoles.missing
                                  prop.text "YNAB hat zu viele Anfragen gemeldet, der Lauf brach ab. Die offenen Kategorien später erneut senden."
                              ]
                          reportGroup "targets-to-ynab-failed" "Fehlgeschlagen" ToneError (groups.Failed |> List.map (fun (n, r) -> n, Some r))
                          reportGroup "targets-to-ynab-open" "Nicht versucht" ToneAttention (groups.NotAttempted |> List.map (fun n -> n, None))
                          reportGroup "targets-to-ynab-gaps" "Mit Abweichung" ToneAttention (groups.WithGaps |> List.map (fun (n, gaps) -> n, Some (String.concat ", " gaps)))
                          reportGroup "targets-to-ynab-written" "Geschrieben" ToneSuccess (groups.Written |> List.map (fun n -> n, None))
                          if groups.Unchanged > 0 then
                              Html.p [ prop.className ListRoles.muted; prop.text $"{groups.Unchanged} schon gleich in YNAB" ]
                      ]
                  ]
              ]
              Modal.footer [ Button.primary "Schließen" close ] ]

/// Das Menü ⋮ im Seitenkopf mit YNAB (budgeting-pscgb, Prototyp Version 17 "⋯"): am PC `FilterPopover`, am Handy
/// `BottomSheet` (ADR 0043, Vorbild das Menü der Regeln). Einträge: "Kategorien verwalten" und "Targets nach YNAB
/// schreiben" (budgeting-e2z7v).
let private budgetMenu (entries: BudgetMenuEntry list) (model: Model) (dispatch: Msg -> unit) =
    let close = fun () -> dispatch CloseBudgetMenu
    let open' inSheet =
        fun () ->
            dispatch OpenCategoryAdmin
            if inSheet then Viewport.swallowNextClick 350
    let items inSheet =
        let first = if Viewport.isFinePointer () then FilterPopover.menuItemAutoFocus else FilterPopover.menuItem
        entries
        |> List.mapi (fun index entry ->
            let item = if index = 0 then first else FilterPopover.menuItem
            match entry with
            | ManageCategories -> item "Kategorien verwalten" (open' inSheet)
            | WriteTargetsToYnab ->
                item "Targets nach YNAB schreiben" (fun () ->
                    dispatch AskWriteAllTargets
                    if inSheet then Viewport.swallowNextClick 350))
    Html.div [
        prop.className "relative shrink-0"
        prop.onKeyDown (fun e -> if e.key = "Escape" then close ())
        prop.children [
            Html.span [
                prop.custom ("data-testid", "budget-menu-button")
                // Ohne das wertet das Popover den Mausdruck als Klick außerhalb und öffnete gleich wieder.
                prop.onMouseDown (fun e -> e.stopPropagation ())
                prop.children [
                    Button.view
                        { Button.defaultProps with
                            Variant = Button.Ghost
                            Size = Button.Small
                            Icon = Some (Icons.ellipsisVertical Icons.MD Icons.Default)
                            AriaLabel = Some "Weitere Aktionen"
                            Title = Some "Weitere Aktionen"
                            AriaExpanded = Some model.MenuOpen
                            OnClick = fun () -> dispatch ToggleBudgetMenu }
                ]
            ]
            if Viewport.isDesktopViewport () then
                FilterPopover.viewEnd
                    { IsOpen = model.MenuOpen; OnClose = close; WidthClassName = FilterPopover.menuWidthClass }
                    (items false)
            // Am Handy nur offen gerendert: das zu Sheet trüge sonst einen zweiten Kopf "Budget" und ein zweites
            // "Schließen" auf der Seite.
            elif model.MenuOpen then
                BottomSheet.view
                    { IsOpen = true; OnClose = close; Title = "Budget"; Subtitle = None; Footer = None }
                    (items true)
        ]
    ]

/// Ohne YNAB der Knopf „Kategorien verwalten“ an der Stelle des Menüs ⋮ (budgeting-px4n7): ab `md` Symbol und
/// „Kategorien“, am Handy nur das Symbol mit 48 px wie Historie daneben (`Button.headTool`, budgeting-hv4t8).
let private manageCategoriesButton (dispatch: Msg -> unit) =
    Button.headTool "budget-categories-button" (Icons.tag Icons.Row) "Kategorien" "Kategorien verwalten" None (fun () ->
        dispatch OpenCategoryAdmin)

/// Zwischen Historie und Monatserster: mit YNAB das Menü ⋮, ohne YNAB der Knopf (`budgetHeadAction`).
let private headAction (model: Model) (dispatch: Msg -> unit) =
    match budgetHeadAction model.WithoutYnab with
    | ManageCategoriesButton -> manageCategoriesButton dispatch
    | BudgetMenu entries -> budgetMenu entries model dispatch

/// Der Kopf nach der Skizze „Budget-Kopf“ (budgeting-hv4t8, vorher „Auge führen“, budgeting-xq9zb): links `‹ Monat ›`,
/// am PC daneben der Block Zu verteilen, 16 px weiter der Knopf zur Überziehung (R1), nach freiem Raum rechts Historie,
/// „Kategorien verwalten“ (mit YNAB das Menü ⋮) und Monatserster, je mit Text. Ab 1440 px eine Zeile; darunter steht der
/// Knopf zur Überziehung in einer zweiten Zeile unter dem Block, links bündig mit ihm (F3), alles andere bleibt in der
/// ersten, links bündig mit dem Block (beide 4 px eingerückt). Raster ab 768 px, die Spalten bis 1023 px mit 4 px Abstand,
/// damit der Kopf mit fünfstelligem Zu verteilen bei 768 px nicht überläuft; die Werkzeuge rechts tragen erst ab 1280 px
/// Text. Am Handy der kurze Monatsname und die drei Symbolknöpfe, je 48 px; Block und Überziehung stehen dort darunter
/// (`belowHead`) und scrollen mit, nur diese Kopfzeile haftet.
let private head (wide: bool) (barStands: bool) (model: Model) (dispatch: Msg -> unit) =
    headBar [
        prop.className (
            if wide then
                "budget-month-bar grid grid-cols-[auto_auto_1fr_auto] min-[1440px]:grid-cols-[auto_auto_auto_1fr_auto] items-start gap-x-1 lg:gap-x-4 gap-y-2 py-1 -mx-1 px-1"
            else "budget-month-bar flex flex-wrap items-center py-2 -mx-1 px-1"
        )
        prop.children [
            // Am PC so hoch wie der Block (58 px, `BudgetHead.rowHeight`): Monat und Knöpfe stehen auf seiner Mitte, auch wenn „YNAB: x“ darunter
            // den Block höher macht.
            if wide then
                Html.div [ prop.className $"col-start-1 row-start-1 flex {BudgetHead.rowHeight} items-center"; prop.children [ headStepper false model dispatch ] ]
                Html.div [ prop.className "col-start-2 row-start-1"; prop.children [ assignFigure false model dispatch ] ]
                Html.div [
                    prop.className "col-start-2 row-start-2 ml-1 min-[1440px]:col-start-3 min-[1440px]:row-start-1 min-[1440px]:ml-0 empty:hidden"
                    prop.custom ("data-head-second", true)
                    prop.children [ Components.Budget.OverspentView.overspentHead false (Viewport.isInspectorPanelViewport ()) model dispatch ]
                ]
            else
                headStepper true model dispatch
            Html.div [
                prop.className (
                    if wide then
                        $"col-start-4 row-start-1 min-[1440px]:col-start-5 flex {BudgetHead.rowHeight} items-center justify-end gap-x-1"
                    else "ml-auto flex items-center"
                )
                prop.children [
                    historyButton dispatch
                    headAction model dispatch
                    monthStartButton barStands model dispatch
                ]
            ]
        ]
    ]

/// Suche und Filter unter Kopf und Leiste wie die Skizze (`leiste-pc.png`, `mitte-pc.png`). Am PC in einer Zeile, am
/// Handy nur die Suche: sie scrollt mit, die Chips liegen in der Liste und haften dort.
let private searchRow (model: Model) (month: BudgetMonth) (wide: bool) (dispatch: Msg -> unit) =
    Html.div [
        prop.className $"flex items-center gap-2 md:gap-3 {monthChangeClass model}"
        prop.children [
            categorySearchField model.CategorySearch dispatch
            if wide then filterChips model month dispatch
        ]
    ]

/// Der Hinweis „nicht neu gelesen“ unter dem Kopf mit „Zu verteilen“ (budgeting-gtrgk, Skizze ledger-vf5h6 Ansicht 32):
/// ein Zustand der Seite, an PC und Handy gleich, bis ein Neu-Lesen gelingt.
let private staleHintView (model: Model) (dispatch: Msg -> unit) =
    match staleHint model with
    | Some hint ->
        Feedback.stateHint
            "budget-stale"
            hint.Text
            hint.Reasons
            (Some { Label = "Neu laden"; OnClick = fun () -> dispatch RereadStale })
            hint.Running
    | None -> Html.none

/// Der Hinweis „YNAB-Stand von <Uhrzeit>“ nach gescheitertem Nachziehen (budgeting-ffjk9, F4), am selben Ort und in
/// derselben Form wie „nicht neu gelesen“: ein Zustand der Seite mit „Neu laden“, kein Toast.
let private ynabSyncHintView (model: Model) (dispatch: Msg -> unit) =
    match ynabSyncHint System.DateTime.Today model with
    | Some hint ->
        Feedback.stateHint
            "budget-ynab-copy"
            hint.Text
            hint.Reasons
            (Some { Label = "Neu laden"; OnClick = fun () -> dispatch RetryYnabSync })
            hint.Running
    | None -> Html.none

/// Am Handy der Block Zu verteilen (budgeting-xq9zb), dann die Hinweise „nicht neu gelesen“ und „YNAB-Stand von …“, die
/// Zeile Monatserster und darunter die Suchzeile, 10 px Abstand wie die Skizze. Ohne geladenen Monat fällt alles weg
/// (die Zeile steht nur mit geladenem Monat).
let private belowHead (bar: Components.Budget.MonthStart.MonthStartFieldView list option) (model: Model) (panel: bool) (wide: bool) (dispatch: Msg -> unit) =
    match model.Month with
    | Success month ->
        Html.div [
            prop.className "flex flex-col gap-2.5"
            prop.children [
                // Am Handy der Block und 8 px darunter der Knopf zur Überziehung über die volle Breite (budgeting-hv4t8).
                if not wide then
                    Html.div [
                        prop.className "flex flex-col gap-2"
                        prop.children [
                            assignFigure true model dispatch
                            Components.Budget.OverspentView.overspentHead true false model dispatch
                        ]
                    ]
                staleHintView model dispatch
                ynabSyncHintView model dispatch
                monthStartBarView bar model panel (not wide) dispatch
                searchRow model month wide dispatch
            ]
        ]
    | _ -> Html.none

let private listArea (model: Model) (listGroups: ListGroup list) (wide: bool) (dispatch: Msg -> unit) =
    Html.div [
        prop.custom ("data-testid", "budget-list-area")
        prop.custom ("aria-busy", monthChanging model)
        prop.className $"@container flex flex-col gap-4 min-w-0 {monthChangeClass model}"
        prop.children [
            match model.Month with
            | NotAsked
            | Loading -> Loading.centered "Lade Budget ..."
            | Failure message -> ErrorDisplay.card message (Some (fun () -> dispatch Load))
            | Success month ->
                if not wide then filterChips model month dispatch
                categories model month listGroups dispatch
        ]
    ]

/// `pin`: der Pin-Knopf im Kategorie-Detail (budgeting-w9yt4), `None` ohne geladene Pins. `factsheetRow`: die Zeile zum
/// Steckbrief im Kategorie-Detail (factsheets-zpdet), von der Wurzel gebaut.
let view (pin: InspectorPin option) (factsheetRow: System.Guid -> ReactElement option) (model: Model) (dispatch: Msg -> unit) =
    let isPanel = Viewport.isInspectorPanelViewport ()
    // ADR 0043: zur Renderzeit genau ein Kopf, ein Suchfeld kann nicht doppelt stehen.
    let wide = Viewport.isDesktopViewport ()
    // Einmal je Render: Kopfknopf und Leiste lesen dieselben Felder.
    let bar = Components.Budget.MonthStart.monthStartBar model
    // Einmal je Render: Liste, Pfeile und Zahlen nutzen dieselben Zeilen.
    // Die Gruppen mit Kopf, Summen und Pfeil (budgeting-c9z7h); `shown` sind ihre sichtbaren Zeilen.
    let listGroups =
        match model.Month with
        | Success month -> visibleGroups model.CollapsedGroups model.Filter model.CategorySearch month.Groups
        | _ -> []
    let shown = visibleRows listGroups

    // Die Seite setzt ihre Ränder selbst, sie läuft über die volle Breite (`pageContentFull`).
    Primitives.Container.full [
        Html.div [
            prop.custom ("data-testid", "budget-page")
            prop.className "budget-page flex flex-col gap-4 md:gap-2"
            prop.children [
                PageHeader.screenReaderTitle "Budget"
                targetsDialog model dispatch
                // Der Dialog hängt am Menüpunkt: ohne „Targets nach YNAB schreiben“ im Menü kein Dialog.
                if offersTargetsToYnab (budgetHeadAction model.WithoutYnab) then targetsToYnabDialog model dispatch
                head wide bar.IsSome model dispatch
                // Die Zeile Monatserster steht zwischen Kopf und Suche (budgeting-m3x7f, budgeting-xq9zb), am Handy darüber
                // der Block Zu verteilen.
                belowHead bar model isPanel wide dispatch
                // Steht das Sheet offen, trägt es den Hinweis. Genau eine Stelle, nie beide. Der Platz bleibt
                // auch leer belegt: fiele er weg, rückten die Geschwister auf, React baute Liste und Sheet
                // neu auf, und das Sheet führe nicht mehr ein.
                moveRetries model (pageRetries isPanel model) dispatch
                // ADR 0043: zur Renderzeit genau eine Hülle um denselben Inhalt.
                if isPanel then
                    // Das Panel liegt rechts in der Spalte (`Detail.panelWith`, design-system-gcpws); die Liste hält
                    // seinen Platz frei, die Mindesthöhe hält das haftende Panel auch bei kurzer Liste im Bild.
                    Html.div [
                        prop.className "relative"
                        prop.children [
                            pageKeys model dispatch
                            // Ausgleichen (budgeting-q8m4z) steht an der Stelle des Inspektors.
                            if model.Balance.IsSome then Components.Budget.BalanceView.balancePanel model dispatch
                            else inspectorPanel pin factsheetRow model dispatch
                            Html.div [
                                prop.className $"{Tokens.PanelWidths.columnInsetWide} min-h-[calc(100vh-7rem)]"
                                prop.children [ listArea model listGroups wide dispatch ]
                            ]
                        ]
                    ]
                else
                    listArea model listGroups wide dispatch
                    inspectorSheet pin factsheetRow model shown dispatch
                    Components.Budget.BalanceView.balanceSheet model dispatch
                    if model.Explanation.IsSome then Components.Budget.OverspentView.explanationSheet model dispatch
            ]
        ]
    ]
