/// Bausteine der Budget-Seite: Beträge, Monatsleiste und Kategorie-Liste.
module Components.Budget.MonthView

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
open Components.Budget.MonthStart
open Client.DesignSystem
open Client.DesignSystem.Tokens

// ============================================
// Beträge
// ============================================

/// Der Hinweis unter einem Betragsfeld mit ungültiger Eingabe. Das Feld verweist per `aria-describedby` auf
/// `id` (budgeting-g2ty9, F5).
let invalidHint (id: string) (text: string) =
    Html.span [ prop.id id; prop.className $"{ListRoles.primarySize} {Colors.error}"; prop.text text ]

/// Ein Betrag in Listenschrift, neutral eingefärbt: Zugewiesen, Aktivität, Target und der neue
/// Betrag der Vorschau sind keine Warnsignale, nur Verfügbar färbt ein Minus (`Money.available`).
let plainAmount (m: Money) =
    Html.span [
        prop.className $"font-mono font-medium tabular-nums whitespace-nowrap {ListRoles.primarySize} {Colors.textSecondary}"
        prop.text (moneyText m)
    ]

let availableAmount (m: Money) = Money.available m.Amount m.Currency

/// Zu verteilen wie `availableAmount`, ein von den erwarteten Einnahmen gedecktes Minus gelb (budgeting-wht0m).
let toBeBudgetedAmount (verdict: MinusVerdict) (m: Money) =
    Money.toBeBudgeted (isCovered verdict) m.Amount m.Currency

/// Der Inhalt, solange ein Monatswechsel läuft: gedimmt, ohne Spinner und ohne Sprung. Liste, Suche,
/// Filter und Tabs bleiben bedienbar, Fokus und Scrollposition überstehen den Wechsel. Die Aufträge
/// im Tab Geld und "Targets anwenden" sind gesperrt, bis der neue Monat da ist (`monthChanging`).
let monthChangeClass (model: Model) =
    if monthChanging model then "opacity-60 transition-opacity" else "transition-opacity"

/// Schreibt die gemessene Höhe einer sticky Leiste als CSS-Variable auf die Seite, `styles.css` leitet
/// daraus die Abstände darunter ab. Die Leisten brechen um, eine feste Höhe passte dann nicht. Der
/// Callback-Ref bindet auch einen neuen DOM-Knoten (Grund in `Ledger.View.FilterBarColumn`).
[<ReactComponent>]
let MeasuredBar (variable: string, attributes: IReactProperty list) =
    let disconnect = React.useRef<(unit -> unit) option> None
    let measure =
        React.useCallback (
            (fun (element: Browser.Types.Element) ->
                disconnect.current |> Option.iter (fun stop -> stop ())
                disconnect.current <- None
                if not (isNull (box element)) then
                    let page: obj = element?closest (".budget-page")
                    let stopObserving =
                        Viewport.observeHeight element (fun height ->
                            page?style?setProperty (variable, $"{height}px"))
                    disconnect.current <-
                        Some (fun () ->
                            stopObserving ()
                            page?style?removeProperty (variable) |> ignore)),
            [||]
        )
    Html.div (prop.ref measure :: attributes)

/// Kopfzahl im Inspektor: ruhig, ohne Warnfarbe und Glow.
let detailAmount (m: Money) =
    Html.span [
        prop.className $"font-mono font-medium tabular-nums whitespace-nowrap {ListRoles.primarySize} {Colors.textPrimary}"
        prop.text (moneyText m)
    ]

// ============================================
// Monatsleiste
// ============================================

/// `‹ Monat ›`. Am Rand fehlt der Pfeil, sein Platz bleibt frei. Der Name führt zum laufenden Monat
/// und trägt den Akzent, sobald ein anderer gezeigt wird. Bleibt auch stehen, wenn der Monat nicht offen ist.
/// "2026-11-01" als "Nov 2026" wie im Kopf der Skizze am Handy. Ein unlesbarer Wert bleibt, wie er ist.
let compactMonthLabel (month: string) : string =
    match month.Split '-' with
    | [| year; _; _ |] when shortMonthLabel month <> month -> $"{shortMonthLabel month} {year}"
    | _ -> month

/// `compact`: am Handy der kurze Name ("Nov 2026"), damit der Kopf in eine Zeile passt (Skizze `leiste-handy.png`).
let monthStepper (compact: bool) (frame: BudgetFrame) (month: string) (dispatch: Msg -> unit) =
    let arrow testId label arrowText target =
        match target with
        | Some m -> Button.stepArrow testId label arrowText (fun () -> dispatch (SelectMonth m))
        | None -> Button.stepArrowGap ()
    let stepper = monthStepperFor frame month
    let label = if compact then Button.homeLabelCompact else Button.homeLabel
    Html.div [
        prop.className "flex shrink-0 items-center"
        prop.children [
            arrow "budget-month-previous" "Vorheriger Monat" "‹" stepper.Previous
            label
                "budget-month-name"
                $"{monthLabel month}, zum laufenden Monat"
                stepper.Elsewhere
                (if compact then compactMonthLabel month else monthLabel month)
                (fun () -> dispatch (SelectMonth frame.CurrentMonth))
            arrow "budget-month-next" "Nächster Monat" "›" stepper.Next
        ]
    ]

/// Betrag und „Zu verteilen“ im Block (`Button.figureAmount`): die Farbe folgt dem Block, grün über 0, gedämpft bei 0,
/// rot unter 0, gelb, wenn erwartete Einnahmen das Minus decken.
let private toBeBudgetedFigure (compact: bool) (block: ToBeBudgetedBlock) =
    let tone, m =
        match block with
        | MoneyLeft m -> Button.FigurePositive, m
        | NothingLeft m -> Button.FigureZero, m
        | MinusLeft m -> Button.FigureNegative, m
        | MinusExpected (m, _) -> Button.FigureWaiting, m
    Button.figureAmount compact tone (moneyText m) "Zu verteilen"

/// Der Block Zu verteilen (budgeting-xq9zb, Skizze „Auge führen“, Stufe gedämpft): über 0 grün mit „Verteilen“, wenn
/// `distributeAction` es erlaubt (öffnet die Vorschau „Targets anwenden“); genau 0 grau ohne Knopf; unter 0 rot, der
/// ganze Block ist ein Knopf mit „Ausgleichen ›“ (budgeting-q8m4z, öffnet „Minus ausgleichen“). Decken die erwarteten
/// Einnahmen das Minus, steht er gelb mit „<Summe> erwartet ›“ und öffnet dasselbe (budgeting-wht0m). Alle Knöpfe sind während
/// eines Monatswechsels gesperrt. Am Handy (`compact`) über die volle Breite.
let private toBeBudgetedBlockView (compact: bool) (model: Model) (dispatch: Msg -> unit) =
    let locked = toBeBudgetedBlockLocked model
    match toBeBudgetedBlock model with
    | None -> Html.none
    | Some (MoneyLeft _ as block) ->
        Button.figureBlock "budget-to-be-budgeted" compact Button.FigureMoneyLeft [
            toBeBudgetedFigure compact block
            match distributeAction model with
            | Some msg -> Button.figureAction "budget-distribute" compact "Verteilen" locked (fun () -> dispatch msg)
            | None -> ()
        ]
    | Some (NothingLeft _ as block) ->
        Button.figureBlock "budget-to-be-budgeted" compact Button.FigureEmpty [ toBeBudgetedFigure compact block ]
    | Some (MinusLeft m as block) ->
        Button.alertFigure
            "budget-to-be-budgeted"
            (Components.Budget.Balance.toBeBudgetedButtonLabel m)
            compact
            locked
            (fun () -> dispatch OpenBalance)
            (toBeBudgetedFigure compact block)
            "Ausgleichen"
    | Some (MinusExpected (m, expected) as block) ->
        Button.waitingFigure
            "budget-to-be-budgeted"
            (Components.Budget.Balance.expectedButtonLabel m expected)
            compact
            locked
            (fun () -> dispatch OpenBalance)
            (toBeBudgetedFigure compact block)
            (moneyText expected)

/// Der Block Zu verteilen, solange der Monat steht. Die Überziehung steht seit budgeting-hv4t8 als eigener Knopf neben dem Block
/// (`OverspentView.overspentHead`). Beim Monatswechsel bleibt der Block des alten Monats gedimmt. Am PC steht er im Kopf
/// rechts neben `‹ Monat ›`, am Handy (`compact`) als eigene Zeile unter dem Kopf über die volle Breite; dort scrollt er
/// mit.
let assignFigure (compact: bool) (model: Model) (dispatch: Msg -> unit) =
    match model.Month with
    | Success _ ->
        Html.div [
            // Am PC hält `flex` den Block (`inline-flex`) aus einer Textzeile heraus, sonst käme die Höhe der Zeile dazu.
            prop.className ((if compact then "" else "flex shrink-0 ml-1 ") + monthChangeClass model)
            prop.children [
                toBeBudgetedBlockView compact model dispatch
            ]
        ]
    | _ -> Html.none

/// Der Kopfknopf Monatserster (budgeting-m3x7f): öffnet und schließt die Leiste und schreibt nichts. Ab `md` Symbol und
/// „Monatserster“, am Handy nur das Symbol mit 48 px (`Button.headTool`, budgeting-hv4t8). Im vergangenen Monat
/// unsichtbar statt weg: sonst änderte der Kopf beim Blättern seine Breite und die Liste sprang. `expanded`: die Leiste
/// steht.
let monthStartButton (expanded: bool) (model: Model) (dispatch: Msg -> unit) =
    match model.Month with
    // Auch beim Laden hält der unsichtbare Knopf seinen Platz: sonst rückten Historie und Kategorien, wenn der Monat kommt.
    | Success _
    | NotAsked
    | Loading ->
        Html.div [
            prop.className (if monthStartButtonVisible model then "shrink-0" else "shrink-0 invisible")
            prop.children [
                Button.headTool "budget-month-start-button" (Icons.calendar Icons.Row) "Monatserster" "Monatserster" (Some expanded) (fun () ->
                    dispatch ToggleMonthStart)
            ]
        ]
    | Failure _ -> Html.none

let headStepper (compact: bool) (model: Model) (dispatch: Msg -> unit) =
    match model.Frame, shownMonth model with
    | Success frame, Some month -> monthStepper compact frame month dispatch
    | _ -> Html.none

/// Der Kopf der Seite als sticky Leiste.
let headBar (attributes: IReactProperty list) =
    MeasuredBar ("--budget-month-bar-height", prop.custom ("data-testid", "budget-month-switcher") :: attributes)

// ============================================
// Kategorien: Handy (Zeilen) und PC (Tabelle)
// ============================================

/// Fehlt in Gelb, klein: offen, kein Fehler (ADR 0075).
let missingBadge (testId: string) (text: string) =
    Html.span [
        prop.custom ("data-testid", testId)
        prop.className $"{ListRoles.missing} shrink-0 whitespace-nowrap"
        prop.text text
    ]

/// Das Wort "deaktiviert" an einer in BB deaktivierten Kategorie, die nur wegen Aktivität oder Verfügbarem im Monat
/// steht (budgeting-sn2sn, ADR 0088 Punkt 2). Neutral, es kürzt nie.
let private deactivatedBadge (testId: string) (c: BudgetCategory) =
    if isDeactivated c then
        Html.span [
            prop.custom ("data-testid", testId)
            prop.className "shrink-0"
            prop.children [ Badge.neutralSmall "deaktiviert" ]
        ]
    else
        Html.none

/// „überzogen“ in Rot, klein, an der Stelle von `fehlt` (budgeting-c9z7h, Skizze „Auge führen“): die Kategorie steht im
/// Minus, die rote Pille Verfügbar daneben nennt den Betrag.
let private overdrawnBadge () =
    Html.span [
        prop.custom ("data-testid", "budget-overdrawn")
        prop.className $"{ListRoles.overdrawn} shrink-0 whitespace-nowrap"
        prop.text "überzogen"
    ]

/// Der Status einer Zeile nach `listStatus`: „überzogen“ in Rot, „fehlt <Betrag>“ in Gelb, sonst nichts. Nie beides.
let private statusBadge (c: BudgetCategory) =
    let status = listStatus c
    match status, missingText status with
    | Overdrawn, _ -> overdrawnBadge ()
    | _, Some text -> missingBadge "budget-missing" text
    | _, None -> Html.none

/// Verfügbar als Pille (`Money.availablePill`, budgeting-c9z7h): Geld da Grün gedämpft, 0 Grau, Minus Rot.
let private availablePill (m: Money) =
    Html.span [
        prop.custom ("data-testid", "budget-available")
        prop.className "shrink-0"
        prop.children [ Money.availablePill m.Amount m.Currency ]
    ]

/// Der Pfeil eines Gruppenkopfs wie die Skizze: ein volles Dreieck „▼“ 11 px in `text-secondary`, offen nach unten, zu
/// nach rechts gedreht, in `Transitions.fast`, ohne Bewegung bei `prefers-reduced-motion`. Für Screenreader sagt
/// `aria-expanded` am Knopf den Stand.
let private foldArrow (isOpen: bool) =
    Html.span [
        prop.ariaHidden true
        prop.className (
            if isOpen then
                $"inline-flex shrink-0 rotate-0 {FontSizes.microPlus} {Colors.textSecondary} {Transitions.fast} motion-reduce:transition-none"
            else
                $"inline-flex shrink-0 -rotate-90 {FontSizes.microPlus} {Colors.textSecondary} {Transitions.fast} motion-reduce:transition-none"
        )
        prop.text "▼"
    ]

/// Die dritte Zeile am Handy: Target, pausiert und der Status nach `listStatus` (überzogen oder fehlt). Wird es eng,
/// kürzt das Target, nie der Status: er ist die Aussage der Zeile.
let private mobileStatusLine (c: BudgetCategory) =
    if c.Target.IsNone && listStatus c = NoStatus then
        Html.none
    else
        Html.span [
            prop.custom ("data-testid", "budget-target")
            prop.className ListRoles.mobileLine2
            prop.children [
                match c.Target with
                | Some target ->
                    Truncate.text ListRoles.secondary $"Target {targetText target}"
                | None -> ()
                match listStatusText c with
                | Some status ->
                    Html.span [
                        prop.className $"{ListRoles.secondary} shrink-0 whitespace-nowrap"
                        prop.text $"· {status}"
                    ]
                | None -> ()
                statusBadge c
            ]
        ]

/// Der Gruppenkopf am Handy und bei Zeilen wie am Handy am PC (budgeting-c9z7h): 48 px, Fläche `bg-hover`, Linien
/// `border`; links Pfeil und Name, rechts die Summen Zugewiesen (88 px) und Verfügbar (112 px, 10 px Innenabstand
/// rechts, damit die Ziffern mit denen der Pillen enden). Mit Suche oder Filter ohne Pfeil und kein Knopf.
let private mobileGroupHead (dispatch: Msg -> unit) (group: ListGroup) =
    let content (arrow: bool option) =
        [ Html.span [
              prop.className "flex min-w-0 flex-1 items-center gap-2"
              prop.children [
                  match arrow with
                  | Some isOpen -> foldArrow isOpen
                  | None -> ()
                  Truncate.text ListRoles.budgetGroupNameMobile group.Name
              ]
          ]
          Html.span [
              prop.custom ("data-testid", "budget-group-assigned")
              prop.className $"w-[88px] shrink-0 text-right {ListRoles.budgetGroupSumSmall}"
              prop.text (moneyText group.Totals.Assigned)
          ]
          Html.span [
              prop.custom ("data-testid", "budget-group-available")
              prop.className $"w-[112px] shrink-0 pr-2.5 text-right {ListRoles.budgetGroupSum}"
              prop.text (moneyText group.Totals.Available)
          ] ]
    match group.Fold with
    | Unfoldable -> Button.budgetGroupHeadStatic (content None)
    | FoldOpen
    | FoldClosed ->
        let isOpen = group.Fold = FoldOpen
        Button.budgetGroupHead isOpen (fun () -> dispatch (ToggleGroup group.Name)) (content (Some isOpen))

let private mobileGroup (selectedId: System.Guid option) (dispatch: Msg -> unit) (group: ListGroup) =
    Html.section [
        prop.key group.Name
        prop.custom ("data-testid", "budget-group")
        prop.children [
            mobileGroupHead dispatch group
            for c in group.Categories do
                Button.selectableBudgetRow
                    (string c.Id)
                    "budget-category-row"
                    $"{c.Name} wählen"
                    (selectedId = Some c.Id)
                    (fun () -> dispatch (CategoryRowClicked c.Id))
                    [ Html.span [
                          prop.className ListRoles.mobileLine1
                          prop.children [
                              Html.span [
                                  prop.custom ("data-testid", "budget-category-name")
                                  yield! Truncate.textProps ListRoles.primary c.Name
                              ]
                              availablePill c.Available
                          ]
                      ]
                      Html.span [
                          prop.className ListRoles.mobileLine2
                          prop.children [
                              Truncate.text $"{ListRoles.muted} tabular-nums" (mobileFiguresText c)
                              deactivatedBadge "budget-deactivated-mobile" c
                          ]
                      ]
                      mobileStatusLine c ]
        ]
    ]

/// Target am PC in einer Zeile: Betrag in Mono, Rhythmus in Inter, dahinter pausiert.
let private targetCell (c: BudgetCategory) =
    match c.Target with
    | None -> Html.none
    | Some target ->
        Html.span [
            prop.custom ("data-testid", "budget-target")
            // Darf unter xl zwischen Betrag und Rhythmus umbrechen: neben dem Panel bei 1024 px schob ein einzeiliges
            // Target mit fünfstelligen Beträgen Verfügbar unter das Panel (infrastructure-nx14s). Ab xl bleibt die
            // Zeile einzeilig.
            prop.className "xl:whitespace-nowrap"
            prop.children [
                plainAmount target.Goal
                Html.span [
                    prop.className $"font-sans {ListRoles.primarySize} {Colors.textSecondary}"
                    prop.text (rhythmText target.Rhythm)
                ]
                match listStatusText c with
                | Some status -> Html.span [ prop.className ListRoles.secondary; prop.text $" · {status}" ]
                | None -> ()
            ]
        ]

let private desktopRow (selectedId: System.Guid option) (dispatch: Msg -> unit) (c: BudgetCategory) =
    let isSelected = selectedId = Some c.Id
    Html.tr [
        prop.key (string c.Id)
        prop.custom ("data-testid", "budget-category-row")
        if isSelected then prop.custom ("aria-current", "true")
        // `budget-row-anchor`: die sticky Leisten verdecken sonst die Zeile, die per Pfeiltaste ins Bild rückt.
        prop.className (
            $"{ListRoles.denseRowHeight} border-b border-border-subtle cursor-pointer budget-row-anchor "
            + (if isSelected then ListRoles.selectedRow else "hover:bg-surface-hover")
        )
        // Ein Klick auf die gewählte Zeile wählt ab (budgeting-me13q).
        prop.onClick (fun _ -> dispatch (CategoryRowClicked c.Id))
        prop.children [
            // max-w-0 und w-full: der Name nimmt den Restplatz und kürzt, statt die Tabelle aus
            // der Karte zu drücken (sonst fehlt Verfügbar neben dem Panel).
            Table.cell { Table.defaultCellProps with ClassName = Some "w-full max-w-0" } [
                Html.div [
                    // Der Name gibt zuerst nach und kürzt. Erst unter 80 px Rest rückt fehlt in eine
                    // zweite Zeile: dann bleiben beide lesbar, die Zeile wird höher.
                    prop.className "flex flex-wrap items-baseline gap-x-2 min-w-0"
                    prop.children [
                        Html.div [
                            prop.className "flex grow basis-20 min-w-0"
                            prop.children [
                                // Der Klick (auch per Enter oder Leertaste) steigt zur Zeile auf, die ihn auswertet. Hier
                                // nichts dispatchen: ein zweiter `CategoryRowClicked` wählte sofort wieder ab (budgeting-me13q).
                                Button.listName "budget-category-name" $"{c.Name} wählen" false c.Name ignore
                            ]
                        ]
                        statusBadge c
                        deactivatedBadge "budget-deactivated" c
                    ]
                ]
            ]
            Table.cell { Table.defaultCellProps with Align = Some "right" } [ targetCell c ]
            for column in amountColumns do
                Table.cell { Table.defaultCellProps with Align = Some "right" } [
                    if column.IsAvailable then availablePill (column.Value c)
                    else
                        plainAmount (column.Value c)
                ]
        ]
    ]

/// Der Gruppenkopf am PC (budgeting-c9z7h, Skizze „Auge führen“): eine Tabellenzeile 40 px, Fläche `bg-hover`, Linien
/// `border`. Pfeil und Name als Knopf stehen in einer Zelle über Kategorie und Target, damit ein Gruppenname nicht neben
/// einer leeren Zelle kürzt (Review-Lauf über budgeting-c9z7h); nur ein wirklich langer Name kürzt mit Ellipse und
/// `title`. Dann die Summen der Gruppe neutral in Mono. Die Summe Verfügbar trägt rechts 10 px Innenabstand wie die
/// Pillen darunter. Klick auf die Zeile klappt die Gruppe.
let private desktopGroupHead (dispatch: Msg -> unit) (group: ListGroup) =
    let foldable = group.Fold <> Unfoldable
    let isOpen = group.Fold = FoldOpen
    let toggle () = dispatch (ToggleGroup group.Name)
    let name = Truncate.text $"min-w-0 {ListRoles.budgetGroupName}" group.Name
    let sumCell (testId: string) (inset: bool) (m: Money) =
        Html.td [
            prop.className $"{ListRoles.cellPaddingX} text-right"
            prop.children [
                Html.span [
                    prop.custom ("data-testid", testId)
                    prop.className (if inset then $"pr-2.5 {ListRoles.budgetGroupSum}" else ListRoles.budgetGroupSum)
                    prop.text (moneyText m)
                ]
            ]
        ]
    Html.tr [
        prop.key $"group-{group.Name}"
        prop.custom ("data-testid", "budget-group-head")
        prop.className (
            if foldable then $"h-10 cursor-pointer {ListRoles.budgetGroupHead} {RowHover.onHoverSurface}"
            else $"h-10 {ListRoles.budgetGroupHead}"
        )
        if foldable then prop.onClick (fun _ -> toggle ())
        prop.children [
            Html.td [
                prop.colSpan 2
                prop.className $"{ListRoles.cellPaddingX} max-w-0"
                prop.children [
                    if foldable then Button.budgetGroupToggle isOpen toggle [ foldArrow isOpen; name ]
                    else Html.div [ prop.className "flex min-w-0"; prop.children [ name ] ]
                ]
            ]
            sumCell "budget-group-assigned" false group.Totals.Assigned
            sumCell "budget-group-activity" false group.Totals.Activity
            sumCell "budget-group-available" true group.Totals.Available
        ]
    ]

let private desktopTable (selectedId: System.Guid option) (dispatch: Msg -> unit) (groups: ListGroup list) =
    Table.view { Table.defaultTableProps with Variant = Table.Default; Responsive = false; Sticky = true } [
        Table.thead [
            Table.calmHeaderCell "Kategorie" None
            Table.calmHeaderCell "Target" (Some "right")
            for column in amountColumns do
                Table.calmHeaderCell column.Header (Some "right")
        ]
        Table.tbody [
            for group in groups do
                desktopGroupHead dispatch group
                for c in group.Categories do
                    desktopRow selectedId dispatch c
        ]
    ]

/// Die Suche mit Lupe und „Suche leeren“ (`Input.searchFieldClearable`, budgeting-wnkgj). `compact`: am PC 256 px in der
/// eigenen Zeile unter Kopf und Leiste wie die Skizze (budgeting-m3x7f), am Handy die volle Zeile.
let categorySearchField (compact: bool) (search: string) (dispatch: Msg -> unit) =
    Input.searchFieldClearable
        compact
        "budget-category-search"
        "Kategorie suchen"
        "Kategorie suchen…"
        search
        (CategorySearchChanged >> dispatch)
        (fun () -> dispatch ClearCategorySearch)

/// Alle, Fehlt, Überzogen neben der Suche. Die Zahlen zählen den ganzen Monat, unabhängig von der Suche.
let filterChips (model: Model) (month: BudgetMonth) (dispatch: Msg -> unit) =
    let chip filter =
        ChipBar.chip
            { Label = filterChipLabel filter month.Groups
              IsActive = (model.Filter = filter)
              OnClick = fun () -> dispatch (SelectFilter filter)
              OnRemove = None }
    Html.div [
        prop.custom ("data-testid", "budget-filter")
        prop.className "budget-filter-chips flex shrink-0 items-center gap-2"
        prop.children [
            chip AllCategories
            chip MissingOnly
            chip OverdrawnOnly
        ]
    ]

/// Die gewählte Zeile rückt ins Bild, wenn sich die Auswahl ändert, nicht bei jedem Render: wer mit
/// dem Mausrad scrollt, soll nicht zurückspringen. Am PC auch, wenn neben dem Panel die Zeilen wie am Handy stehen
/// (design-system-gcpws, Tasten-Sweep T7): dann ist die Tabelle verborgen und die sichtbare Zeile rückt ins Bild.
[<ReactComponent>]
let DesktopCategoryList (selectedId: System.Guid option, focusable: bool, content: ReactElement) =
    let listRef = React.useElementRef ()
    React.useEffect (
        (fun () ->
            match listRef.current with
            | Some element ->
                let inTable: obj = element?querySelector ("[aria-current='true']")
                let row: obj =
                    if not (isNull inTable) && not (isNull inTable?offsetParent) then inTable
                    elif focusable then
                        Browser.Dom.document.querySelectorAll "[data-testid='budget-category-row'][aria-current='true']"
                        |> fun found -> [ for i in 0 .. int found.length - 1 -> box (found.item (float i)) ]
                        |> List.tryFind (fun el -> not (isNull el?offsetParent))
                        |> Option.defaultValue null
                    else null
                if not (isNull row) then
                    row?scrollIntoView (createObj [ "block" ==> "nearest" ])
            | None -> ()),
        [| box (selectedId |> Option.map string) |]
    )
    Html.div [
        prop.ref listRef
        // `overflow-clip` statt `overflow-hidden`: sonst haftet der Spaltenkopf an dieser Karte statt an der Seite.
        prop.className "hidden md:@min-[40rem]:block rounded-xl border border-border-subtle bg-surface-card overflow-clip"
        if focusable then
            prop.tabIndex 0
            prop.ariaLabel "Kategorien"
        prop.children [ content ]
    ]

/// `shown`: die Gruppen aus `visibleGroups`, mit Kopf, Summen und Pfeil (budgeting-c9z7h).
let categories (model: Model) (month: BudgetMonth) (shown: ListGroup list) (dispatch: Msg -> unit) =
    let selectedId = model.Selected |> Option.map (fun s -> s.CategoryId)
    if categoryCount month = 0 then
        Card.emptyState (Icons.banknotes Icons.XL Icons.Default) "Keine Kategorien" NoCategoriesText None
    elif List.isEmpty shown then
        Html.p [
            prop.custom ("data-testid", "budget-search-empty")
            prop.className $"{ListRoles.muted} px-4 py-8 text-center"
            prop.text (emptyListHint model.CategorySearch)
        ]
    else
        React.Fragment [
            // Die Tabelle braucht rund 40rem, 640 px bei 16 px Grundschrift (lange Target-Texte wie „12.160,00 € alle
            // 11 Monate“, gemessen im Layout-Sweep); in rem, weil sie mit der Schrift wächst (große Schrift misst der Sweep seit infrastructure-s4w7k nur im Kassenbuch, Zustand kassenbuch-grosse-schrift). Neben Seitenleiste (232 px) und Panel (30 % des Fensters, design-system-gcpws) ist die Liste
            // erst ab rund 1340 px Fenster so breit; darunter stehen die Zeilen wie am Handy (Container-Abfrage auf
            // `budget-list-area`, design-system-k6kfw).
            // Am Handy läuft die Liste wie die Skizze bis an den Rand (Gruppenkopf und Linien), der Seitenrand von 16 px
            // liegt in Kopf und Zeilen (budgeting-c9z7h). Ab `md` bleibt sie in der Spalte neben dem Panel.
            Html.div [
                prop.className "-mx-4 md:mx-0 md:@min-[40rem]:hidden"
                prop.children (shown |> List.map (mobileGroup selectedId dispatch))
            ]
            DesktopCategoryList (
                selectedId,
                Viewport.isInspectorPanelViewport (),
                desktopTable selectedId dispatch shown
            )
        ]

// ============================================
// Platzhalter beim Laden (budgeting-wnkgj)
// ============================================

/// Die Chips als Platzhalter, so hoch wie die echten (`filterChips`).
let filterChipsPlaceholder () =
    Html.div [
        prop.className "budget-filter-chips flex shrink-0 items-center gap-2"
        prop.children [
            Loading.bar "h-[50px] w-[52px] md:h-[30px] rounded-full"
            Loading.bar "h-[50px] w-[78px] md:h-[30px] rounded-full"
            Loading.bar "h-[50px] w-[111px] md:h-[30px] rounded-full"
        ]
    ]

/// Was zwischen Kopf und Liste steht, solange der Monat lädt: am Handy der Block Zu verteilen (64 px), die Zeile
/// Monatserster, wenn sie zu erwarten ist (`monthStartExpected`), und die Suche (am PC mit den Chips). Jede Zeile ist so
/// hoch wie die echte, damit die Liste danach an derselben Stelle steht. Ob eine Überziehung oder „nicht neu gelesen“
/// dazukommt, ist vorher nicht bekannt.
let belowHeadPlaceholder (wide: bool) (model: Model) =
    Html.div [
        prop.ariaHidden true
        prop.className "flex flex-col gap-2.5"
        prop.children [
            if not wide then Loading.bar "h-16 w-full rounded-[12px]"
            if monthStartExpected model then
                Html.div [ prop.className "flex items-center h-12 md:h-9"; prop.children [ Loading.bar "h-4 w-3/4 md:w-96" ] ]
            Html.div [
                prop.className "flex items-center gap-2 md:gap-3"
                prop.children [
                    Loading.bar "h-12 flex-1 md:h-[42px] md:w-64 md:flex-none"
                    if wide then filterChipsPlaceholder ()
                ]
            ]
        ]
    ]

/// Die Liste, solange der Monat lädt: zwei Gruppen in der Form der echten, Tabelle oder Zeilen wie am Handy nach derselben
/// Container-Abfrage wie `categories`.
let categoriesPlaceholder () =
    let groups = [ 1, 5; 2, 7 ]
    let mobileGroup (rows: int) =
        [ Html.div [
              prop.className $"flex h-12 items-center gap-2 px-4 {ListRoles.budgetGroupHead}"
              prop.children [ Html.div [ prop.className "flex-1"; prop.children [ Loading.barOnElevated "h-4 w-28" ] ]; Loading.barOnElevated "h-3 w-16"; Loading.barOnElevated "h-3 w-20" ]
          ]
          for row in 1..rows do
              Html.div [
                  prop.key row
                  prop.className $"{ListRoles.budgetRowPadding} border-b border-border-subtle"
                  prop.children [
                      Html.div [ prop.className ListRoles.mobileLine1; prop.children [ Loading.bar "h-4 w-32"; Loading.bar "h-5 w-20 rounded-[13px]" ] ]
                      Html.div [ prop.className ListRoles.mobileLine2; prop.children [ Loading.bar "h-3 w-56" ] ]
                      Html.div [ prop.className ListRoles.mobileLine2; prop.children [ Loading.bar "h-3 w-40" ] ]
                  ]
              ] ]
    let amountCell (paint: string -> ReactElement) (width: string) =
        Table.cell { Table.defaultCellProps with Align = Some "right" } [
            Html.div [ prop.className "flex justify-end"; prop.children [ paint width ] ]
        ]
    let headerCell (align: string option) =
        Html.th [
            prop.className $"{ListRoles.columnHeader} bg-surface-elevated {ListRoles.cellPaddingX}"
            prop.children [ Html.div [ prop.className (if align.IsSome then "flex justify-end" else "flex"); prop.children [ Loading.barOnElevated "h-2.5 w-16" ] ] ]
        ]
    Html.div [
        prop.custom ("data-testid", "budget-list-placeholder")
        prop.role "status"
        prop.ariaLabel "Budget wird geladen"
        prop.children [
            Html.div [
                prop.className "-mx-4 md:mx-0 md:@min-[40rem]:hidden"
                prop.children [ for key, rows in groups -> Html.div [ prop.key key; prop.children (mobileGroup rows) ] ]
            ]
            Html.div [
                prop.className "hidden md:@min-[40rem]:block rounded-xl border border-border-subtle bg-surface-card overflow-clip"
                prop.children [
                    Table.view { Table.defaultTableProps with Variant = Table.Default; Responsive = false; Sticky = true } [
                        Table.thead [
                            headerCell None
                            for _ in 1 .. amountColumns.Length + 1 do
                                headerCell (Some "right")
                        ]
                        Table.tbody [
                            for key, rows in groups do
                                Html.tr [
                                    prop.key $"group-{key}"
                                    prop.className $"h-10 {ListRoles.budgetGroupHead}"
                                    prop.children [
                                        Html.td [ prop.colSpan 2; prop.className ListRoles.cellPaddingX; prop.children [ Loading.barOnElevated "h-4 w-40" ] ]
                                        for _ in amountColumns do
                                            amountCell Loading.barOnElevated "h-3 w-20"
                                    ]
                                ]
                                for row in 1..rows do
                                    Html.tr [
                                        prop.key $"{key}-{row}"
                                        prop.className $"{ListRoles.denseRowHeight} border-b border-border-subtle"
                                        prop.children [
                                            Table.cell { Table.defaultCellProps with ClassName = Some "w-full" } [ Loading.bar "h-4 w-40" ]
                                            amountCell Loading.bar "h-3.5 w-28"
                                            for column in amountColumns do
                                                amountCell Loading.bar (if column.IsAvailable then "h-5 w-24 rounded-xl" else "h-3.5 w-20")
                                        ]
                                    ]
                        ]
                    ]
                ]
            ]
        ]
    ]

// ============================================
// Zeile Monatserster (budgeting-m3x7f, als Zeile seit budgeting-xq9zb)
// ============================================

let private fieldTestId (field: MonthStartField) =
    match field with
    | CheckField -> "month-start-check"
    | ApplyField -> "month-start-apply"
    | OverdrawnField -> "month-start-overdrawn"

/// Ein Eintrag: offen oder aktiv ein Knopf (`Button.dueEntry`), erledigt nur Text (`Button.dueDone`). Am Handy
/// (`compact`) die Kurzform.
let private monthStartEntry (compact: bool) (panel: bool) (dispatch: Msg -> unit) (f: MonthStartFieldView) =
    let text = if compact then f.ShortText else f.Text
    let testId = fieldTestId f.Field
    Html.div [
        prop.key testId
        prop.className "flex"
        prop.children [
            match fieldMsg panel f with
            | None -> Button.dueDone testId compact f.Title text
            | Some msg ->
                let state = if f.State = FieldActive then Button.DueActive else Button.DueOpen
                Button.dueEntry testId compact f.Title f.AriaLabel state text (fun () -> dispatch msg)
        ]
    ]

/// Die Zeile nach der Skizze „Auge führen“: ohne Karte, am PC „Monatserster“ 13 px halbfett, dann die drei Einträge mit
/// 10 px Abstand und rechts „Ausblenden“ in `text-muted`; am Handy (`compact`) ohne „Monatserster“, die Einträge in
/// Kurzform und rechts ✕ („Monatserster ausblenden“). Reicht die Breite nicht, bricht die Zeile um. `bar`: die Felder aus
/// `monthStartBar`, `None` wenn die Zeile nicht steht. `panel`: der Inspektor steht als Panel daneben (PC).
let monthStartBarView (bar: MonthStartFieldView list option) (model: Model) (panel: bool) (compact: bool) (dispatch: Msg -> unit) =
    match bar with
    | None -> Html.none
    | Some fields ->
        Html.section [
            prop.custom ("data-testid", "month-start-bar")
            prop.ariaLabel "Monatserster"
            prop.className $"flex items-center gap-x-2.5 {monthChangeClass model}"
            prop.children [
                // Nur die Einträge brechen um; „Ausblenden“ bzw. ✕ bleibt rechts in der ersten Zeile.
                Html.div [
                    prop.className "flex min-w-0 flex-1 flex-wrap items-center gap-x-2.5"
                    prop.children [
                        if not compact then
                            Html.span [ prop.className $"{FontSizes.compact} font-semibold text-text-primary"; prop.text "Monatserster" ]
                        yield! fields |> List.map (monthStartEntry compact panel dispatch)
                    ]
                ]
                Html.div [
                    prop.className "flex shrink-0 self-start"
                    prop.children [
                        if compact then Button.hideIcon "month-start-hide" "Monatserster ausblenden" (fun () -> dispatch HideMonthStart)
                        else Button.quietMutedText "month-start-hide" "Ausblenden" (fun () -> dispatch HideMonthStart)
                    ]
                ]
            ]
        ]
