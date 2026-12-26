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
/// nichts. So behält er den Fokus, wenn ihn sein eigener Schritt sperrt (Review zu budgeting-jjy6p, Entscheidung Roman).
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

/// `menuButton` in einer Klassenliste für beide Geräte (Report „Vermögen“, ledger-xk67j): am Handy füllt er die Zeile
/// zwischen den Pfeilen und zeigt nur `phoneLabel` (meist der Name, bei „Frei“ der Zeitraum), ab `md` ist er so breit wie sein Text mit dem Zeitraum dahinter. Der
/// Aufrufer legt ihn in eine Flex-Zeile.
let menuButtonFluid (testId: string) (phoneLabel: string) (label: string) (detail: string) (isOpen: bool) (onClick: unit -> unit) : ReactElement =
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", testId)
        prop.custom ("aria-haspopup", "dialog")
        prop.ariaExpanded isOpen
        prop.className
            $"flex min-w-0 flex-1 items-center justify-between gap-2 h-12 md:h-9 md:flex-none px-3 rounded-lg border border-border-strong bg-surface-card {FontSizes.compactFromMd} font-medium text-text-primary cursor-pointer touch-manipulation hover:bg-surface-hover"
        prop.onClick (fun _ -> onClick ())
        prop.children [
            Html.span [
                prop.className "min-w-0 truncate"
                prop.title $"{label} · {detail}"
                prop.children [
                    if phoneLabel = label then
                        Html.text label
                    else
                        Html.span [ prop.className "md:hidden"; prop.text phoneLabel ]
                        Html.span [ prop.className "hidden md:inline"; prop.text label ]
                    Html.span [ prop.className "hidden md:inline font-normal text-text-secondary"; prop.text $" · {detail}" ]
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

/// Ein Betrag, der seine Buchungen öffnet (budgeting-rp097): `Label` liest der Screenreader („Essen auswärts, Nov 2026,
/// 312,40 €, Buchungen zeigen“), `Selected` trägt den Rahmen im Akzent, solange das Panel ihn zeigt.
type CellAction = { Label: string; Selected: bool; OnClick: unit -> unit }

/// Eine Zeile: `Cells` in der Folge der Spalten; leer lässt die Zellen frei (Kopf eines offenen Abschnitts). `Open`: ein
/// Tipp auf die Zeile öffnet sie (am Handy, `Narrow`); `CellActions` in der Folge der Spalten, `None` für eine Zelle ohne
/// Buchungen (Ø, Summe), leer für eine Zeile ohne Klick (am PC, `Wide`).
type Row = {
    Key: string
    Label: string
    Kind: RowKind
    Cells: Cell list
    Open: (unit -> unit) option
    CellActions: CellAction option list
}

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
            // Die Kopfzelle klappt selbst auch (Innenabstand neben dem Knopf); der Klick auf den Knopf zählt nur einmal.
            prop.onClick (fun e ->
                e.stopPropagation ()
                onToggle ())
            prop.children [
                foldChevron isOpen
                Html.span [ prop.className "min-w-0 truncate"; prop.text row.Label ]
            ]
        ]
    // Kopf eines Abschnitts oder einer Gruppe: die ganze Zelle klappt und hebt sich am PC wie eine Zeile in „Braucht
    // dich“, auch der Innenabstand neben dem Knopf (design-system-r7e1m). `surface-hover` ist deckend, die feste
    // Spalte bleibt beim seitlichen Scrollen zu.
    let foldToggle =
        match row.Kind with
        | Section (_, onToggle)
        | Group (_, onToggle) -> Some onToggle
        | _ -> None
    let headCell = $"{sticky} {background} border-b border-border-subtle"
    Html.th [
        prop.scope "row"
        prop.className (
            match foldToggle with
            | Some _ -> $"{headCell} cursor-pointer {RowHover.row}"
            | None -> headCell
        )
        match foldToggle with
        | Some onToggle -> prop.onClick (fun _ -> onToggle ())
        | None -> ()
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
                match layout, row.Open with
                | Narrow, Some _ ->
                    // Der Knopf trägt Namen und Fokus; den Tipp nimmt die Zeile (`dataRow`), auch neben dem Namen.
                    Html.button [
                        prop.type' "button"
                        prop.custom ("data-testid", "report-row-open")
                        prop.custom ("aria-haspopup", "dialog")
                        prop.title row.Label
                        prop.className $"block w-full min-h-[48px] truncate text-left {indent} {FontSizes.compact} font-normal text-text-primary cursor-pointer touch-manipulation"
                        prop.text row.Label
                    ]
                | _ ->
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

let private valueCell (layout: Layout) (row: Row) (column: Column) (cell: Cell option) (action: CellAction option) : ReactElement =
    let padding =
        match layout with
        | Wide -> "px-2.5"
        | Narrow -> "px-2"
    let size =
        match layout with
        | Wide -> $"{FontSizes.compact} min-w-[96px]"
        | Narrow -> "text-xs min-w-[86px]"
    let weight = if isBold row.Kind then "font-semibold" else "font-normal"
    let divider = if column.Divider then "border-l border-border-subtle" else ""
    match cell with
    | Some c ->
        let content =
            [ Html.text c.Text
              // Gelb nie ohne Wort (§2): für Screenreader steht es dabei, wie „zu prüfen“ in den ruhigen Listen.
              if c.Tone = Outlier then Html.span [ prop.className "sr-only"; prop.text " deutlich über dem Ø" ] ]
        match action with
        | Some a ->
            // Ein Betrag mit Buchungen (budgeting-rp097): der Knopf füllt die Zelle, die gewählte trägt den Rahmen im
            // Akzent, beim Zeigen ein leiser Rahmen.
            let selected = if a.Selected then ReportTones.selectedCell else ""
            Html.td [
                prop.key column.Key
                prop.className
                    $"p-0 {size} {weight} {divider} {cellBackground row.Kind column c.Tone} {toneClass c.Tone} {selected} font-mono tabular-nums text-right whitespace-nowrap border-b border-border-subtle"
                prop.children [
                    Html.button [
                        prop.type' "button"
                        prop.custom ("data-testid", "report-cell")
                        prop.custom ("data-report-cell", $"{row.Key}|{column.Key}")
                        if a.Selected then prop.custom ("aria-current", "true")
                        prop.ariaLabel a.Label
                        // 33 px: die Zeile (34 px) ohne ihre Linie, damit der ganze Platz der Zelle den Klick nimmt.
                        prop.className $"flex w-full h-[33px] items-center justify-end {padding} cursor-pointer hover:ring-1 hover:ring-inset hover:ring-border-strong"
                        prop.onClick (fun _ -> a.OnClick ())
                        prop.children content
                    ]
                ]
            ]
        | None ->
            Html.td [
                prop.key column.Key
                prop.className
                    $"{padding} {size} {weight} {divider} {cellBackground row.Kind column c.Tone} {toneClass c.Tone} font-mono tabular-nums text-right whitespace-nowrap border-b border-border-subtle"
                prop.children content
            ]
    | None ->
        Html.td [
            prop.key column.Key
            prop.className $"{padding} {size} {divider} {cellBackground row.Kind column Plain} border-b border-border-subtle"
        ]

let private dataRow (layout: Layout) (columns: Column list) (row: Row) : ReactElement =
    let height =
        match layout, row.Kind with
        | Wide, Section _ -> "h-10"
        | Wide, _ -> "h-[34px]"
        | Narrow, _ -> "h-12"
    let cells = row.Cells |> List.map Some
    // Am Handy öffnet ein Tipp irgendwo in der Zeile sie (budgeting-rp097); den Fokus trägt der Knopf im Namen.
    let opensOnTap =
        match layout, row.Kind, row.Open with
        | Narrow, Item _, Some onOpen -> Some onOpen
        | _ -> None
    Html.tr [
        prop.key row.Key
        prop.custom ("data-testid", "report-row")
        prop.custom ("data-row-kind", (match row.Kind with Section _ -> "section" | Group _ -> "group" | Item _ -> "item" | Total -> "total" | Empty _ -> "empty"))
        prop.className (match opensOnTap with Some _ -> $"{height} cursor-pointer" | None -> height)
        match opensOnTap with
        | Some onOpen -> prop.onClick (fun _ -> onOpen ())
        | None -> ()
        prop.children [
            rowHeader layout row
            for index, column in List.indexed columns do
                valueCell
                    layout
                    row
                    column
                    (if cells.IsEmpty then None else List.tryItem index cells |> Option.flatten)
                    (match layout with
                     | Wide -> List.tryItem index row.CellActions |> Option.flatten
                     | Narrow -> None)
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

// ============================================
// Buchungen zu einem Betrag (budgeting-rp097, Board B am PC, Board D am Handy)
// ============================================

/// Kopf des Panels am PC: oben klein „Alltag · November 2026“, darunter der Name als Titel (Display, 18 px), rechts ×.
let drillHead (overline: string) (title: string) (onClose: unit -> unit) : ReactElement =
    Html.div [
        prop.className "flex items-start justify-between gap-3"
        prop.children [
            Html.div [
                prop.className "flex min-w-0 flex-col gap-1"
                prop.children [
                    Html.span [ prop.custom ("data-testid", "report-drill-overline"); prop.className "truncate text-xs text-text-muted"; prop.text overline ]
                    Html.h2 [
                        prop.custom ("data-testid", "report-drill-title")
                        prop.title title
                        prop.className $"truncate {Fonts.display} {FontSizes.resultTitle} font-semibold text-text-primary"
                        prop.text title
                    ]
                ]
            ]
            Button.view
                { Button.defaultProps with
                    Variant = Button.Ghost
                    Size = Button.Small
                    Icon = Some (Icons.x Icons.SM Icons.Default)
                    AriaLabel = Some "Schließen"
                    Title = Some "Schließen"
                    OnClick = onClose }
        ]
    ]

/// Ton des Satzes zum Ø: gelb bei einem Ausreißer (Gelb heißt ansehen), sonst gedämpft.
let private deviationClass (outlier: bool) : string =
    if outlier then "text-attention-soft" else "text-text-muted"

/// Der Betrag der Zelle groß in Mono, rechts daneben der Satz zum Ø („171,78 € über Ø 140,62 €“); ohne Satz nur der
/// Betrag. `deviation`: Text und ob er gelb steht.
let drillAmount (amount: string) (deviation: (string * bool) option) : ReactElement =
    Html.div [
        prop.className "flex items-baseline justify-between gap-3"
        prop.children [
            Html.span [
                prop.custom ("data-testid", "report-drill-amount")
                prop.className $"font-mono {FontSizes.drillAmount} font-semibold tabular-nums whitespace-nowrap text-text-primary"
                prop.text amount
            ]
            match deviation with
            | Some (text, outlier) ->
                Html.span [
                    prop.custom ("data-testid", "report-drill-deviation")
                    prop.className $"min-w-0 truncate text-right text-xs {deviationClass outlier}"
                    prop.title text
                    prop.text text
                ]
            | None -> Html.none
        ]
    ]

/// Eine Buchung in der Liste: Datum („03.11.“), Payee, Betrag mit „€“ im Vorzeichen des Reports. `Tone` ist die
/// Richtung der Buchung selbst (ledger-gssdy): eine Erstattung steht in einer Kategorie als Minus und ist grün. `Label`
/// liest der Screenreader, ein Klick öffnet sie im Kassenbuch.
type DrillEntryLine = { Key: string; Date: string; Payee: string; Amount: string; Tone: Money.EntryTone; Label: string; OnClick: unit -> unit }

/// Klassen des Betrags einer Buchung im Report: Mono, Gewicht und Farbe aus dem Ton der Buchung (Eingang 600 in
/// `success-soft`, sonst 500 neutral); die Größe gibt die Zeile.
let drillEntryAmountClass (tone: Money.EntryTone) : string =
    match tone with
    | Money.Incoming -> $"font-mono tabular-nums whitespace-nowrap font-semibold {Colors.successSoft}"
    | _ -> $"font-mono tabular-nums whitespace-nowrap font-medium {Colors.textPrimary}"

/// Die Buchungen eines Betrags: Raster aus Datum (52 px, Mono, gedämpft), Payee (gekürzt) und Betrag (Mono), Linie
/// unten. Am PC 40 px hoch in 13 px, am Handy (`touch`) 48 px in 14 px (Trefferfläche §4).
let drillEntries (touch: bool) (lines: DrillEntryLine list) : ReactElement =
    Html.ul [
        prop.custom ("data-testid", "report-drill-entries")
        prop.className "flex flex-col"
        prop.children [
            for line in lines do
                Html.li [
                    prop.key line.Key
                    prop.children [
                        Html.button [
                            prop.type' "button"
                            prop.custom ("data-testid", "report-drill-entry")
                            prop.ariaLabel line.Label
                            prop.className (
                                "grid w-full grid-cols-[52px_minmax(0,1fr)_auto] items-center gap-2.5 border-b border-border-subtle text-left cursor-pointer touch-manipulation hover:bg-surface-hover "
                                + (if touch then $"h-12 {FontSizes.sm}" else $"h-10 {FontSizes.compact}")
                            )
                            prop.onClick (fun _ -> line.OnClick ())
                            prop.children [
                                Html.span [ prop.className "font-mono text-xs text-text-muted"; prop.text line.Date ]
                                Html.span [ prop.className "truncate text-text-primary"; prop.title line.Payee; prop.text line.Payee ]
                                Html.span [ prop.className (drillEntryAmountClass line.Tone); prop.text line.Amount ]
                            ]
                        ]
                    ]
                ]
        ]
    ]

/// Der Weg ins Kassenbuch („Im Kassenbuch zeigen →“): Text im Akzent ohne Rahmen. Am Handy (`touch`) 48 px hoch in 14 px.
let ledgerLink (touch: bool) (text: string) (onClick: unit -> unit) : ReactElement =
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", "report-drill-ledger")
        prop.className (
            "self-start inline-flex items-center text-left text-accent cursor-pointer touch-manipulation hover:underline "
            + (if touch then $"min-h-12 {FontSizes.sm}" else $"min-h-8 {FontSizes.compact}")
        )
        prop.onClick (fun _ -> onClick ())
        prop.text text
    ]

let private figureTile (label: string) (title: string) (value: string) : ReactElement =
    Html.div [
        prop.key label
        prop.className $"flex min-w-0 flex-col gap-0.5 {Radius.tile} border border-border-subtle bg-surface-app px-3 py-2.5"
        prop.children [
            Html.span [ prop.className "truncate text-xs text-text-muted"; prop.title title; prop.text label ]
            Html.span [ prop.className $"font-mono {FontSizes.resultTitle} font-semibold tabular-nums whitespace-nowrap text-text-primary"; prop.text value ]
        ]
    ]

/// Zwei Kacheln nebeneinander (Board D): oben klein die Bezeichnung („Ø 5 volle Monate“), darunter der Wert in Mono.
let figureTiles (tiles: (string * string) list) : ReactElement =
    Html.div [
        prop.custom ("data-testid", "report-drill-tiles")
        prop.className "grid grid-cols-2 gap-2.5"
        prop.children [ for label, value in tiles -> figureTile label label value ]
    ]

/// `figureTiles` neben der Summe einer Karte (Report „Ausgabenentwicklung“, budgeting-s0shb): am Handy volle Breite, ab `md`
/// 320 px. Je Kachel Bezeichnung, `title` und Wert.
let figureTilesBeside (testId: string) (tiles: (string * string * string) list) : ReactElement =
    Html.div [
        prop.custom ("data-testid", testId)
        prop.className "grid grid-cols-2 gap-2.5 md:w-[320px] md:shrink-0"
        prop.children [ for label, title, value in tiles -> figureTile label title value ]
    ]

// Einzelheiten einer Kategorie im Report „Ausgabenentwicklung“ (budgeting-s0shb): derselbe Inhalt im Panel ab 1280 px und
// im Sheet darunter, deshalb je eine Klassenliste mit `xl:`.

/// `drillHead` mit kompaktem ×: oben klein die Gruppe, darunter der Name.
let trendHead (overline: string) (title: string) (onClose: unit -> unit) : ReactElement =
    Html.div [
        prop.className "flex items-start justify-between gap-3"
        prop.children [
            Html.div [
                prop.className "flex min-w-0 flex-col gap-1"
                prop.children [
                    Html.span [ prop.className "truncate text-xs text-text-muted"; prop.text overline ]
                    Html.h2 [
                        prop.title title
                        prop.className $"truncate {Fonts.display} {FontSizes.resultTitle} font-semibold text-text-primary"
                        prop.text title
                    ]
                ]
            ]
            Html.button [
                prop.type' "button"
                prop.ariaLabel "Schließen"
                prop.title "Schließen"
                prop.className "-mr-2 -mt-1 flex-shrink-0 rounded-lg p-2 text-text-secondary cursor-pointer hover:bg-surface-hover"
                prop.onClick (fun _ -> onClose ())
                prop.children [ Icons.x Icons.XS Icons.Default ]
            ]
        ]
    ]

/// Mehr ausgegeben (gelb) oder weniger (grün), Farben aus `TrendTones`.
type TrendTone =
    | SpentMore
    | SpentLess

let private trendText (tone: TrendTone) : string =
    match tone with
    | SpentMore -> TrendTones.moreText
    | SpentLess -> TrendTones.lessText

/// `drillAmount` mit gefärbtem Betrag und einem gedämpften Satz daneben („mehr als davor“).
let trendAmount (testId: string) (tone: TrendTone) (amount: string) (text: string) : ReactElement =
    Html.div [
        prop.className "flex items-baseline justify-between gap-3"
        prop.children [
            Html.span [
                prop.custom ("data-testid", testId)
                prop.className $"font-mono {FontSizes.drillAmount} font-semibold tabular-nums whitespace-nowrap {trendText tone}"
                prop.text amount
            ]
            Html.span [ prop.className "min-w-0 text-right text-xs text-text-muted"; prop.text text ]
        ]
    ]

/// Eine einzelne Buchung wie in `drillEntries`: im Sheet 48 px in 14 px, ab `xl` im Panel 40 px in 13 px.
let drillEntryFluid (testId: string) (line: DrillEntryLine) : ReactElement =
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", testId)
        prop.ariaLabel line.Label
        prop.className
            $"grid h-12 w-full grid-cols-[52px_minmax(0,1fr)_auto] items-center gap-2.5 border-b border-border-subtle text-left {FontSizes.compactFromXl} cursor-pointer touch-manipulation hover:bg-surface-hover xl:h-10"
        prop.onClick (fun _ -> line.OnClick ())
        prop.children [
            Html.span [ prop.className "font-mono text-xs text-text-muted"; prop.text line.Date ]
            Html.span [ prop.className "truncate text-text-primary"; prop.title line.Payee; prop.text line.Payee ]
            Html.span [ prop.className (drillEntryAmountClass line.Tone); prop.text line.Amount ]
        ]
    ]

/// `ledgerLink` für Sheet und Panel in einer Klassenliste: 48 px in 14 px, ab `xl` 32 px in 13 px.
let ledgerLinkFluid (testId: string) (text: string) (onClick: unit -> unit) : ReactElement =
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", testId)
        prop.className
            $"inline-flex min-h-12 items-center self-start text-left {FontSizes.compactFromXl} text-accent cursor-pointer touch-manipulation hover:underline xl:min-h-8"
        prop.onClick (fun _ -> onClick ())
        prop.text text
    ]

/// Ein Monat im Sheet einer Zeile: Name („Nov“, „Dez · läuft“), Balken (`Width` in Prozent des größten Monats) und
/// Betrag. Der laufende gedämpft, ein Ausreißer mit gelbem Balken auf gelb hinterlegter Zeile. `Selected`: der Monat,
/// dessen Buchungen darunter stehen, mit Akzentkante links und `aria-current`.
type MonthLine = {
    Key: string
    Month: string
    Running: bool
    Amount: string
    Width: float
    Outlier: bool
    Selected: bool
    Label: string
    OnClick: unit -> unit
}

/// Die Monate einer Zeile untereinander (Board D), je ein Knopf mit 48 px Höhe (Trefferfläche §4). Die Zeile reicht
/// über den Rand des Sheets (−20 px), damit die gelbe Fläche bis an die Kante geht.
let monthLines (lines: MonthLine list) : ReactElement =
    Html.ul [
        prop.custom ("data-testid", "report-drill-months")
        prop.className "-mx-5 flex flex-col"
        prop.children [
            for line in lines do
                let bar =
                    if line.Outlier then ReportTones.barOutlier
                    elif line.Running then ReportTones.barRunning
                    else ReportTones.bar
                let monthTone =
                    if line.Selected then "font-semibold text-text-primary"
                    elif line.Running then "text-text-muted"
                    else "text-text-secondary"
                let amountTone =
                    if line.Outlier then "text-attention-soft"
                    elif line.Running then "text-text-secondary"
                    else "text-text-primary"
                Html.li [
                    prop.key line.Key
                    prop.children [
                        Html.button [
                            prop.type' "button"
                            prop.custom ("data-testid", "report-drill-month")
                            if line.Selected then prop.custom ("aria-current", "true")
                            prop.ariaLabel line.Label
                            prop.className (
                                $"grid w-full h-12 grid-cols-[72px_minmax(0,1fr)_78px] items-center gap-2.5 px-5 {FontSizes.compact} text-left cursor-pointer touch-manipulation "
                                // Gewählt: Akzentkante links (§2), die Fläche blass im Akzent; ein Ausreißer behält
                                // seine gelbe Fläche.
                                + (if line.Outlier then ReportTones.outlierLine
                                   elif line.Selected then ListRoles.selectedFill
                                   else "hover:bg-surface-hover")
                                + (if line.Selected then $" {ListRoles.selectedEdge}" else "")
                            )
                            prop.onClick (fun _ -> line.OnClick ())
                            prop.children [
                                Html.span [ prop.className $"truncate {monthTone}"; prop.text line.Month ]
                                Html.span [
                                    prop.className "h-2.5"
                                    prop.children [
                                        Html.span [
                                            prop.className $"block h-2.5 rounded-[3px] {bar}"
                                            prop.style [ style.width (length.percent line.Width) ]
                                        ]
                                    ]
                                ]
                                Html.span [ prop.className $"font-mono tabular-nums text-right whitespace-nowrap {amountTone}"; prop.text line.Amount ]
                            ]
                        ]
                    ]
                ]
        ]
    ]

/// Kopf der Buchungen eines Monats im Sheet: „November · 6 Buchungen“ halbfett, rechts die Differenz zum Ø, Linie oben.
let monthEntriesHead (text: string) (deviation: (string * bool) option) : ReactElement =
    Html.div [
        prop.className "flex items-baseline justify-between gap-3 border-t border-border-subtle pt-3"
        prop.children [
            Html.span [ prop.custom ("data-testid", "report-drill-month-head"); prop.className $"truncate {FontSizes.sm} font-semibold text-text-primary"; prop.text text ]
            match deviation with
            | Some (d, outlier) ->
                Html.span [ prop.custom ("data-testid", "report-drill-deviation"); prop.className $"shrink-0 text-xs {deviationClass outlier}"; prop.text d ]
            | None -> Html.none
        ]
    ]

// ============================================
// Kachel mit Farbfeld (Report „Vermögen“, ledger-xk67j)
// ============================================

/// Die Farbe einer Veränderung: über 0 grün, im Minus rot, 0 neutral in der Farbe der Umgebung.
let private changeClass (amount: decimal) : string =
    if amount > 0m then Colors.successSoft
    elif amount < 0m then Colors.error
    else ""

/// Eine Veränderung in Mono in ihrer Farbe („+4.073,45 €“), in der Kachel und unter der Summe des Reports „Vermögen“.
let changeFigure (amount: decimal) (text: string) : ReactElement =
    Html.span [ prop.className $"{Fonts.mono} tabular-nums whitespace-nowrap {changeClass amount}"; prop.text text ]

/// Das Farbfeld einer Kachel, wie ihr Segment im Balken.
type Swatch =
    | BudgetSwatch
    | OutsideSwatch

let private swatchClass (swatch: Swatch) : string =
    match swatch with
    | BudgetSwatch -> WealthTones.budget
    | OutsideSwatch -> WealthTones.outside

/// Eine Kachel mit dem Farbfeld ihres Segments im Balken. `Change`: Betrag und Text der Veränderung, `None` ohne
/// Vergleich; `Since` sagt, seit wann, oder warum es keinen gibt.
type LegendTile = {
    TestId: string
    Label: string
    Swatch: Swatch
    Value: string
    /// Ein Wert im Minus steht rot.
    IsNegative: bool
    Change: (decimal * string) option
    Since: string
}

let private tileValueClass (isNegative: bool) : string = if isNegative then Colors.error else Colors.textPrimary

/// Kachel als Legende der gestapelten Balken (`Stats.stackedMonthBars`): Farbfeld 10 px und Name, darunter der Wert in
/// Mono 17 px halbfett, darunter in zwei Zeilen die Veränderung und ihr Bezug. Die Höhe bleibt ohne Veränderung gleich.
let legendTile (tile: LegendTile) : ReactElement =
    Html.div [
        prop.custom ("data-testid", tile.TestId)
        prop.className $"min-w-0 {Radius.tile} border border-border-subtle bg-surface-app px-3 py-2.5"
        prop.children [
            Html.div [
                prop.className $"flex items-center gap-1.5 {FontSizes.xs} {Colors.textSecondary}"
                prop.children [
                    Html.span [ prop.ariaHidden true; prop.className $"h-2.5 w-2.5 shrink-0 rounded-[2px] {swatchClass tile.Swatch}" ]
                    Html.span [ prop.className "truncate"; prop.text tile.Label ]
                ]
            ]
            Html.div [
                prop.className $"mt-1 {Fonts.mono} {FontSizes.fieldFigure} font-semibold tabular-nums whitespace-nowrap {tileValueClass tile.IsNegative}"
                prop.text tile.Value
            ]
            Html.div [
                prop.className $"mt-0.5 flex min-h-8 flex-col {FontSizes.xs} {Colors.textMuted}"
                prop.children [
                    match tile.Change with
                    | Some (amount, text) -> changeFigure amount text
                    | None -> Html.none
                    Html.span [ prop.className "truncate"; prop.title tile.Since; prop.text tile.Since ]
                ]
            ]
        ]
    ]
