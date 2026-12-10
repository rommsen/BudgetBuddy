/// Bausteine eines Reports (budgeting-jjy6p, Skizze Board A, C und E): der Kopf mit Zeitraum und Kategorien
/// (Pfeile ‹ ›, Menüknopf mit Pfeil nach unten), die Auswahl des Zeitraums, die Auswahl der Kategorien mit
/// Gruppen-Kästchen und die Tabelle mit Abschnitten, Gruppen und Summenzeilen. Sie kennen keinen Report-Typ: der
/// Aufrufer reicht Texte, Töne und Rückrufe herein. Vorlage für spätere Reports.
module Client.DesignSystem.Report

open Feliz
open Client.DesignSystem.Tokens

// ============================================
// Kopf: Pfeile und Menüknöpfe
// ============================================

/// Richtung eines Pfeils neben dem Zeitraum.
type Step =
    | Earlier
    | Later

/// Ein Pfeil neben dem Zeitraum (‹ „Früherer Zeitraum“, › „Späterer Zeitraum“): am PC 36 × 36 px, am Handy 48 × 48 px.
/// Der Rand ist `border-strong`, weil er den Knopf erst erkennbar macht (ADR 0087 Punkt 5). Gesperrt (`locked`) bleiben
/// Rand und Fläche, nur der Pfeil steht gedämpft; der Knopf trägt `aria-disabled` statt `disabled` und tut beim Druck
/// nichts. So behält er den Fokus, wenn ihn sein eigener Schritt sperrt (wie `PageHeader.iconButtonBusy`; Review zu
/// budgeting-jjy6p, Entscheidung Roman).
let stepButton (testId: string) (ariaLabel: string) (step: Step) (locked: bool) (onClick: unit -> unit) : ReactElement =
    let color = if locked then Icons.Muted else Icons.Default
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", testId)
        prop.ariaLabel ariaLabel
        prop.title ariaLabel
        if locked then prop.ariaDisabled true
        prop.className (
            "inline-flex shrink-0 items-center justify-center h-12 w-12 md:h-9 md:w-9 rounded-lg border border-border-strong bg-surface-card touch-manipulation "
            + (if locked then "cursor-not-allowed" else "cursor-pointer hover:bg-surface-hover")
        )
        prop.onClick (fun _ -> if not locked then onClick ())
        prop.children [
            match step with
            | Earlier -> Icons.chevronLeft Icons.XS color
            | Later -> Icons.chevronRight Icons.XS color
        ]
    ]

/// Ein Knopf, der ein Menü öffnet: Beschriftung halbfett, optional ein gedämpfter Zusatz („· Jul – Dez 2026“), rechts der
/// Pfeil nach unten. `fill`: am Handy die volle Breite mit dem Pfeil am rechten Rand. Am PC 36 px hoch, am Handy 48 px.
let menuButton (testId: string) (label: string) (detail: string option) (isOpen: bool) (fill: bool) (onClick: unit -> unit) : ReactElement =
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", testId)
        prop.custom ("aria-haspopup", "dialog")
        prop.ariaExpanded isOpen
        prop.className (
            if fill then
                $"flex w-full min-w-0 items-center justify-between gap-2 h-12 px-3 rounded-lg border border-border-strong bg-surface-card {FontSizes.sm} font-medium text-text-primary cursor-pointer touch-manipulation hover:bg-surface-hover"
            else
                $"inline-flex min-w-0 items-center gap-2 h-12 md:h-9 px-3 rounded-lg border border-border-strong bg-surface-card {FontSizes.compactFromMd} font-medium text-text-primary cursor-pointer touch-manipulation hover:bg-surface-hover"
        )
        prop.onClick (fun _ -> onClick ())
        prop.children [
            Html.span [
                prop.className "min-w-0 truncate"
                prop.title (match detail with Some d -> $"{label} · {d}" | None -> label)
                prop.children [
                    Html.text label
                    match detail with
                    | Some d -> Html.span [ prop.className "font-normal text-text-secondary"; prop.text $" · {d}" ]
                    | None -> Html.none
                ]
            ]
            Icons.chevronDown Icons.XS Icons.Default
        ]
    ]

// ============================================
// Auswahl des Zeitraums (Board E links)
// ============================================

/// Eine Option der Zeitraum-Auswahl: Kreis links (gewählt im Akzent), der Name, rechts gedämpft der Zeitraum („Jul –
/// Dez“). Gewählt auf getönter Fläche. 48 px am Handy, 40 px am PC. Die gewählte trägt `aria-current`: darauf setzt
/// `PickerParts.ShortChoiceFor` beim Öffnen am PC den Fokus, ↑↓ bewegen ihn, die Markierung zeigt `:focus` wie bei
/// `PickerParts.shortChoiceRow`.
let periodOption (testId: string) (label: string) (hint: string) (isSelected: bool) (onClick: unit -> unit) : ReactElement =
    Html.button [
        prop.type' "button"
        prop.role "radio"
        prop.ariaChecked isSelected
        if isSelected then prop.custom ("aria-current", "true")
        prop.custom ("data-testid", testId)
        prop.className (
            "flex w-full items-center gap-3 min-h-[48px] md:min-h-10 px-3 rounded-lg text-left cursor-pointer touch-manipulation "
            + "focus:outline focus:outline-1 focus:-outline-offset-1 focus:outline-accent "
            + (if isSelected then "bg-accent/10" else "hover:bg-surface-hover")
        )
        prop.onClick (fun _ -> onClick ())
        prop.children [
            Html.span [
                prop.ariaHidden true
                prop.className (
                    if isSelected then
                        "inline-flex size-4 shrink-0 items-center justify-center rounded-full border-2 border-accent"
                    else
                        "inline-flex size-4 shrink-0 items-center justify-center rounded-full border-2 border-border-strong"
                )
                prop.children [
                    if isSelected then Html.span [ prop.className "block size-2 rounded-full bg-accent" ]
                ]
            ]
            Html.span [ prop.className "flex-1 min-w-0 truncate text-sm text-text-primary"; prop.text label ]
            if hint <> "" then
                Html.span [ prop.className "shrink-0 text-xs text-text-secondary"; prop.text hint ]
        ]
    ]

/// Die Liste der Zeitraum-Optionen als Gruppe von Radio-Knöpfen.
let periodOptions (children: ReactElement list) : ReactElement =
    Html.div [
        prop.role "radiogroup"
        prop.ariaLabel "Zeitraum"
        prop.className "flex flex-col gap-1"
        prop.children children
    ]

/// Eine Monatsauswahl („Von“, „Bis“) unter „Frei“: Beschriftung 12 px gedämpft, darunter das Auswahlfeld des DS
/// (`Input.select`, am Handy 16 px Schrift). `options`: Wert und Text je Monat.
let monthSelect (testId: string) (label: string) (value: string) (options: (string * string) list) (onChange: string -> unit) : ReactElement =
    Html.label [
        prop.className "flex flex-1 min-w-0 flex-col gap-1"
        prop.children [
            Html.span [ prop.className $"{FontSizes.xs} {Colors.textSecondary}"; prop.text label ]
            Input.select
                { Input.selectDefaults with
                    Value = value
                    OnChange = onChange
                    Options = options |> List.map (fun (v, text) -> ({ Value = v; Label = text; Disabled = false } : Input.SelectOption))
                    TestId = Some testId }
        ]
    ]

// ============================================
// Auswahl der Kategorien (Board E rechts)
// ============================================

/// Stand eines Kästchens der Kategorienauswahl (wie `MultiSelect.CheckState`).
type Check = MultiSelect.CheckState

/// Eine Zeile der Kategorienauswahl. `Group`: halbfett mit Zahl rechts („3“ oder „1 von 2“); `Category`: eingerückt.
/// Abgewählt steht der Name gedämpft.
type FilterRow =
    | GroupChoice of key: string * name: string * state: Check * count: string * onToggle: (unit -> unit)
    | CategoryChoice of key: string * name: string * isSelected: bool * onToggle: (unit -> unit)

let private filterRow (row: FilterRow) : ReactElement =
    match row with
    | GroupChoice (key, name, state, count, onToggle) ->
        Html.button [
            prop.key key
            prop.type' "button"
            prop.role "checkbox"
            prop.custom ("aria-checked", (match state with MultiSelect.Checked -> "true" | MultiSelect.Partial -> "mixed" | MultiSelect.Unchecked -> "false"))
            prop.custom ("data-testid", "report-filter-group")
            prop.className "flex w-full items-center gap-3 min-h-[48px] md:min-h-10 px-1 text-left cursor-pointer touch-manipulation hover:bg-surface-hover rounded-lg"
            prop.onClick (fun _ -> onToggle ())
            prop.children [
                MultiSelect.box state true
                // Die Gruppe wie `ListRoles.primary`, aber halbfett (Report-Variante, Styleguide §2 „Auswahl“).
                Html.span [
                    prop.className (
                        if state = MultiSelect.Unchecked then $"flex-1 min-w-0 truncate {ListRoles.primarySize} font-semibold text-text-muted"
                        else $"flex-1 min-w-0 truncate {ListRoles.primarySize} font-semibold text-text-primary"
                    )
                    prop.text name
                ]
                Html.span [ prop.className "shrink-0 text-xs font-medium text-text-secondary"; prop.text count ]
            ]
        ]
    | CategoryChoice (key, name, isSelected, onToggle) ->
        Html.button [
            prop.key key
            prop.type' "button"
            prop.role "checkbox"
            prop.ariaChecked isSelected
            prop.custom ("data-testid", "report-filter-category")
            prop.className "flex w-full items-center gap-3 min-h-[48px] md:min-h-10 pl-8 pr-1 text-left cursor-pointer touch-manipulation hover:bg-surface-hover rounded-lg"
            prop.onClick (fun _ -> onToggle ())
            prop.children [
                MultiSelect.box (if isSelected then MultiSelect.Checked else MultiSelect.Unchecked) true
                Html.span [
                    prop.className (
                        if isSelected then $"flex-1 min-w-0 truncate {ListRoles.primary}"
                        else $"flex-1 min-w-0 truncate {ListRoles.primarySize} font-medium text-text-muted"
                    )
                    prop.text name
                ]
            ]
        ]

/// Die Kategorienauswahl: Suchfeld, „Alle“ und „Keine“, rechts „<n> von <m>“, darunter je Gruppe ein Kästchen mit Zahl
/// und eingerückt ihre Kategorien. Wirkt sofort, ohne „Übernehmen“.
let categoryFilter
    (search: string)
    (onSearch: string -> unit)
    (countText: string)
    (onAll: unit -> unit)
    (onNone: unit -> unit)
    (rows: FilterRow list)
    : ReactElement =
    Html.div [
        prop.custom ("data-testid", "report-category-filter")
        prop.className "flex flex-col gap-2"
        prop.children [
            // Autofokus nur bei feinem Zeiger: am Handy kommt die Tastatur erst beim Tippen ins Feld (§7.9).
            Input.searchFieldAutoFocus (Viewport.isFinePointer ()) "report-category-search" "Kategorie suchen" "Kategorie suchen…" search onSearch
            Html.div [
                prop.className "flex items-center gap-4"
                prop.children [
                    Button.quietAccentLink "report-filter-all" "Alle" onAll
                    Button.quietAccentLink "report-filter-none" "Keine" onNone
                    Html.span [
                        prop.custom ("data-testid", "report-filter-count")
                        prop.className "ml-auto text-xs text-text-secondary"
                        prop.text countText
                    ]
                ]
            ]
            Html.div [
                prop.className "flex flex-col max-h-[60vh] md:max-h-80 overflow-y-auto"
                prop.children (rows |> List.map filterRow)
            ]
        ]
    ]

// ============================================
// Tabelle (Board A am PC, Board C am Handy)
// ============================================

/// Ton eines Betrags: `Plain` in `text-primary`, `Soft` in `text-secondary` (Ø, laufender Monat, Erstattung), `Muted`
/// für 0,00, `Outlier` gelb hinterlegt, `Gain` grün und `Loss` rot (nur Netto: Rot heißt Minus, ADR 0087 Punkt 4).
type Tone =
    | Plain
    | Soft
    | Muted
    | Outlier
    | Gain
    | Loss

type Cell = { Text: string; Tone: Tone }

/// Eine Spalte nach der ersten: Kopf („Jul 2026“), Zusatz gedämpft („· läuft“), laufender Monat (getönt), Linie links
/// (vor „Ø“) und ein `title` für den Kopf.
type Column = {
    Key: string
    Label: string
    Note: string option
    Running: bool
    Divider: bool
    Title: string option
}

/// Art einer Zeile. `Section`: Kopf eines Abschnitts mit Pfeil, Display-Schrift. `Group`: Gruppe mit Pfeil, halbfett.
/// `Item`: eine Zeile, eingerückt um `depth` Stufen. `Total`: Summenzeile, getönt und halbfett. `Empty`: ein leerer
/// Zustand über die ganze Breite (§7.12), `Label` ist der Satz, dazu ein Knopf mit `action`.
type RowKind =
    | Section of isOpen: bool * onToggle: (unit -> unit)
    | Group of isOpen: bool * onToggle: (unit -> unit)
    | Item of depth: int
    | Total
    | Empty of action: string * onAction: (unit -> unit)

/// Eine Zeile: `Cells` in der Folge der Spalten; leer lässt die Zellen frei (Kopf eines offenen Abschnitts).
type Row = { Key: string; Label: string; Kind: RowKind; Cells: Cell list }

/// Breite Tabelle am PC (Zeile 34 px, Kopf und erste Spalte fest) oder schmale am Handy (erste Spalte 136 px fest mit
/// Schatten, wischen für weitere Spalten).
type Layout =
    | Wide
    | Narrow

let private toneClass (tone: Tone) : string =
    match tone with
    | Plain -> "text-text-primary"
    | Soft -> "text-text-secondary"
    | Muted -> "text-text-muted"
    | Outlier -> ReportTones.outlierCell
    | Gain -> "text-success"
    | Loss -> "text-error"

let private cellBackground (kind: RowKind) (column: Column) (tone: Tone) : string =
    match tone, kind, column.Running with
    | Outlier, _, _ -> ""
    | _, Total, true -> ReportTones.totalRunningCell
    | _, Total, false -> ReportTones.totalRow
    | _, _, true -> ReportTones.runningCell
    | _ -> ReportTones.plainCell

let private isBold (kind: RowKind) : bool =
    match kind with
    | Section _
    | Group _
    | Total -> true
    | Item _
    | Empty _ -> false

/// Der Pfeil eines auf- und zuklappbaren Kopfs: unten offen, rechts zu.
let private foldChevron (isOpen: bool) : ReactElement =
    if isOpen then Icons.chevronDown Icons.XS Icons.Default else Icons.chevronRight Icons.XS Icons.Default

let private rowHeader (layout: Layout) (row: Row) : ReactElement =
    let sticky =
        match layout with
        | Wide -> "sticky left-0 z-10 text-left whitespace-nowrap px-2.5 min-w-[200px] w-[22%] max-w-[320px]"
        | Narrow -> $"sticky left-0 z-10 text-left whitespace-nowrap px-2 w-[136px] min-w-[136px] max-w-[136px] {ReportTones.stickyColumnShadow}"
    let background =
        match row.Kind with
        | Total -> ReportTones.totalRow
        | _ -> ReportTones.plainCell
    let toggle (isOpen: bool) (onToggle: unit -> unit) (isSection: bool) =
        Html.button [
            prop.type' "button"
            prop.ariaExpanded isOpen
            prop.title row.Label
            prop.custom ("data-testid", "report-fold")
            prop.className (
                if isSection then
                    $"flex w-full min-w-0 items-center gap-1.5 min-h-[48px] md:min-h-0 text-left cursor-pointer touch-manipulation {Fonts.display} {FontSizes.reportSection} font-semibold text-text-primary"
                else
                    $"flex w-full min-w-0 items-center gap-1.5 min-h-[48px] md:min-h-0 text-left cursor-pointer touch-manipulation {FontSizes.compact} font-semibold text-text-primary"
            )
            prop.onClick (fun _ -> onToggle ())
            prop.children [
                foldChevron isOpen
                Html.span [ prop.className "min-w-0 truncate"; prop.text row.Label ]
            ]
        ]
    Html.th [
        prop.scope "row"
        prop.className $"{sticky} {background} border-b border-border-subtle"
        prop.children [
            match row.Kind with
            | Section (isOpen, onToggle) -> toggle isOpen onToggle true
            | Group (isOpen, onToggle) -> toggle isOpen onToggle false
            | Item depth ->
                // Am Handy rückt die feste Spalte (136 px) weniger ein, damit „Essen auswärts“ ganz steht.
                let indent =
                    match layout, depth with
                    | Wide, 1 -> "pl-3.5"
                    | Wide, _ -> "pl-7"
                    | Narrow, 1 -> "pl-2"
                    | Narrow, _ -> "pl-3.5"
                Html.span [
                    prop.className $"block truncate {indent} {FontSizes.compact} font-normal text-text-primary"
                    prop.title row.Label
                    prop.text row.Label
                ]
            | Total ->
                Html.span [
                    prop.className $"block truncate {FontSizes.compact} font-semibold text-text-primary"
                    prop.title row.Label
                    prop.text row.Label
                ]
            | Empty _ -> Html.none
        ]
    ]

/// Der leere Zustand als Zeile über alle Spalten: der Satz gedämpft, daneben der Knopf. Er bleibt beim Wischen links
/// stehen (`sticky`), damit er am Handy sichtbar ist.
let private emptyRow (columns: Column list) (row: Row) (action: string) (onAction: unit -> unit) : ReactElement =
    Html.tr [
        prop.key row.Key
        prop.custom ("data-testid", "report-row")
        prop.custom ("data-row-kind", "empty")
        prop.children [
            Html.td [
                prop.colSpan (columns.Length + 1)
                prop.className $"{ReportTones.plainCell} border-b border-border-subtle"
                prop.children [
                    Html.div [
                        prop.custom ("data-testid", "report-empty")
                        prop.className "sticky left-0 inline-flex flex-wrap items-center gap-3 px-2.5 py-3"
                        prop.children [
                            Html.span [ prop.className $"{FontSizes.compact} text-text-secondary"; prop.text row.Label ]
                            Button.view { Button.defaultProps with Text = action; Variant = Button.Secondary; Size = Button.Small; OnClick = onAction }
                        ]
                    ]
                ]
            ]
        ]
    ]

let private valueCell (layout: Layout) (row: Row) (column: Column) (cell: Cell option) : ReactElement =
    let size =
        match layout with
        | Wide -> $"px-2.5 {FontSizes.compact} min-w-[96px]"
        | Narrow -> "px-2 text-xs min-w-[86px]"
    let weight = if isBold row.Kind then "font-semibold" else "font-normal"
    let divider = if column.Divider then "border-l border-border-subtle" else ""
    match cell with
    | Some c ->
        Html.td [
            prop.key column.Key
            prop.className
                $"{size} {weight} {divider} {cellBackground row.Kind column c.Tone} {toneClass c.Tone} font-mono tabular-nums text-right whitespace-nowrap border-b border-border-subtle"
            prop.children [
                Html.text c.Text
                // Gelb nie ohne Wort (§2): für Screenreader steht es dabei, wie „zu prüfen“ in den ruhigen Listen.
                if c.Tone = Outlier then Html.span [ prop.className "sr-only"; prop.text " deutlich über dem Ø" ]
            ]
        ]
    | None ->
        Html.td [
            prop.key column.Key
            prop.className $"{size} {divider} {cellBackground row.Kind column Plain} border-b border-border-subtle"
        ]

let private dataRow (layout: Layout) (columns: Column list) (row: Row) : ReactElement =
    let height =
        match layout, row.Kind with
        | Wide, Section _ -> "h-10"
        | Wide, _ -> "h-[34px]"
        | Narrow, _ -> "h-12"
    let cells = row.Cells |> List.map Some
    Html.tr [
        prop.key row.Key
        prop.custom ("data-testid", "report-row")
        prop.custom ("data-row-kind", (match row.Kind with Section _ -> "section" | Group _ -> "group" | Item _ -> "item" | Total -> "total" | Empty _ -> "empty"))
        prop.className height
        prop.children [
            rowHeader layout row
            for index, column in List.indexed columns do
                valueCell layout row column (if cells.IsEmpty then None else List.tryItem index cells |> Option.flatten)
        ]
    ]

let private tableRow (layout: Layout) (columns: Column list) (row: Row) : ReactElement =
    match row.Kind with
    | Empty (action, onAction) -> emptyRow columns row action onAction
    | _ -> dataRow layout columns row

let private headerCell (layout: Layout) (column: Column) : ReactElement =
    // Fest steht der Kopf nur am PC, wo die Karte selbst senkrecht scrollt. Am Handy scrollt die Tabelle nur seitlich:
    // ein fester Kopf brächte dort nichts, und die feste erste Spalte läge beim Wischen über festen Köpfen (Sweep
    // Invariante 6, budgeting-jjy6p Iteration 3).
    let size =
        match layout with
        | Wide -> "sticky top-0 z-[5] h-[38px] px-2.5"
        | Narrow -> "h-9 px-2"
    let background = if column.Running then ReportTones.runningCell else ReportTones.plainCell
    let divider = if column.Divider then "border-l border-border-subtle" else ""
    Html.th [
        prop.scope "col"
        match column.Title with
        | Some t -> prop.title t
        | None -> ()
        prop.className
            $"{size} {background} {divider} text-right text-xs font-medium text-text-secondary whitespace-nowrap border-b border-border-default"
        prop.children [
            Html.text column.Label
            match column.Note with
            | Some note -> Html.span [ prop.className "font-normal text-text-muted"; prop.text $" {note}" ]
            | None -> Html.none
        ]
    ]

/// Die Tabelle eines Reports. Beträge in Mono mit gleich breiten Ziffern, rechtsbündig; Linien nur waagerecht (dazu die
/// Linie vor einer Spalte mit `Divider`). Am PC in einer Karte mit Rand, Kopfzeile und erste Spalte bleiben beim
/// Scrollen stehen; am Handy randlos über die volle Breite, die erste Spalte bleibt stehen, die übrigen wischen.
let table (testId: string) (layout: Layout) (firstColumn: string) (columns: Column list) (rows: Row list) : ReactElement =
    Html.div [
        prop.custom ("data-testid", testId)
        // `relative`: der Bezug für das `sr-only` einer Ausreißer-Zelle (absolut positioniert). Ohne ihn lag es außerhalb
        // des Wischbereichs und machte die Seite am Handy breiter (Sweep Invariante 1, Review zu budgeting-jjy6p).
        prop.className (
            match layout with
            | Wide -> "relative overflow-auto max-h-[calc(100dvh-11rem)] rounded-xl border border-border-subtle bg-surface-card"
            | Narrow -> "relative -mx-4 overflow-x-auto border-y border-border-subtle bg-surface-card"
        )
        prop.children [
            Html.table [
                prop.className "w-full border-separate border-spacing-0"
                prop.children [
                    Html.thead [
                        Html.tr [
                            Html.th [
                                prop.scope "col"
                                prop.className (
                                    match layout with
                                    | Wide -> "sticky top-0 left-0 z-20 h-[38px] px-2.5 bg-surface-card text-left text-xs font-medium text-text-secondary whitespace-nowrap border-b border-border-default"
                                    | Narrow -> $"sticky left-0 z-20 h-9 px-2 bg-surface-card text-left text-xs font-medium text-text-secondary whitespace-nowrap border-b border-border-default {ReportTones.stickyColumnShadow}"
                                )
                                prop.text firstColumn
                            ]
                            for column in columns do
                                React.KeyedFragment (column.Key, [ headerCell layout column ])
                        ]
                    ]
                    Html.tbody (rows |> List.map (tableRow layout columns))
                ]
            ]
        ]
    ]
