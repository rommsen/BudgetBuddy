module Client.DesignSystem.Stats

open Feliz
open Fable.Core.JsInterop
open Client.DesignSystem.Tokens
open Client.DesignSystem.Icons

// ============================================
// Stat Types
// ============================================

/// Trend direction for stat changes
type Trend =
    | Up of percentChange: decimal
    | Down of percentChange: decimal
    | Neutral

/// Size variants for stat cards
type StatSize =
    | Compact   // Tighter padding, smaller text
    | Normal    // Standard stat card
    | Large     // Hero-style large stat

// ============================================
// Stat Props
// ============================================

type StatProps = {
    Label: string
    Value: string
    /// Overrides `Value` with a pre-rendered element (e.g. `Money.accountBalance`)
    /// when the value needs to carry its own colour/font semantics instead of plain
    /// text (ledger-x0yga: account balances lose their green/red colouring and
    /// digit font if flattened to a string first).
    ValueElement: ReactElement option
    Icon: ReactElement option
    Trend: Trend option
    Size: StatSize
    Description: string option
    ClassName: string option
    OnClick: (unit -> unit) option
    IsActive: bool
}

let defaultProps = {
    Label = ""
    Value = ""
    ValueElement = None
    Icon = None
    Trend = None
    Size = Normal
    Description = None
    ClassName = None
    OnClick = None
    IsActive = false
}

// ============================================
// Stat Implementation
// ============================================

let private sizeToClasses = function
    | Compact -> "p-3 md:p-4", "text-lg md:text-xl", $"{FontSizes.micro} md:text-xs"
    | Normal -> "p-4 md:p-6", "text-xl md:text-2xl", "text-xs md:text-sm"
    | Large -> "p-5 md:p-8", "text-2xl md:text-4xl", "text-sm md:text-base"

let private trendView (trend: Trend) =
    match trend with
    | Neutral -> Html.none
    | Up pct ->
        Html.div [
            prop.className "flex items-center gap-1 text-success text-xs md:text-sm font-medium"
            prop.children [
                Svg.svg [
                    svg.className "w-3 h-3 md:w-4 md:h-4"
                    svg.fill "none"
                    svg.viewBox (0, 0, 24, 24)
                    svg.stroke "currentColor"
                    svg.strokeWidth 2
                    svg.children [
                        Svg.path [
                            svg.strokeLineCap "round"
                            svg.strokeLineJoin "round"
                            svg.d "M7 17l9.2-9.2M17 17V7H7"
                        ]
                    ]
                ]
                Html.span [ prop.text (sprintf "+%.1f%%" pct) ]
            ]
        ]
    | Down pct ->
        Html.div [
            prop.className "flex items-center gap-1 text-error text-xs md:text-sm font-medium"
            prop.children [
                Svg.svg [
                    svg.className "w-3 h-3 md:w-4 md:h-4"
                    svg.fill "none"
                    svg.viewBox (0, 0, 24, 24)
                    svg.stroke "currentColor"
                    svg.strokeWidth 2
                    svg.children [
                        Svg.path [
                            svg.strokeLineCap "round"
                            svg.strokeLineJoin "round"
                            svg.d "M17 7l-9.2 9.2M7 7v10h10"
                        ]
                    ]
                ]
                Html.span [ prop.text (sprintf "-%.1f%%" (abs pct)) ]
            ]
        ]

/// Create a stat card with the specified props
let view (props: StatProps) =
    let padding, valueSize, labelSize = sizeToClasses props.Size
    let extraClass = props.ClassName |> Option.defaultValue ""
    let clickableClass =
        match props.OnClick with
        | Some _ -> "cursor-pointer hover:scale-[1.02]"
        | None -> ""
    let activeClass =
        if props.IsActive then "ring-2 ring-accent ring-offset-2 ring-offset-surface-card"
        else ""

    Html.div [
        prop.className $"bg-surface-card border border-border-subtle rounded-xl {padding} relative overflow-hidden transition-all hover:border-border-default hover:-translate-y-0.5 {clickableClass} {activeClass} {extraClass}"
        match props.OnClick with
        | Some onClick -> prop.onClick (fun _ -> onClick ())
        | None -> ()
        prop.children [
            // Kein Farbstreifen: Farbe ist keine Deko (ADR 0087).
            // Main content
            Html.div [
                prop.className "flex flex-col gap-2"
                prop.children [
                    // Top row: Label + Icon
                    Html.div [
                        prop.className "flex items-center justify-between"
                        prop.children [
                            Html.span [
                                prop.className $"{labelSize} font-medium {Colors.textMuted} uppercase tracking-wider"
                                prop.text props.Label
                            ]
                            match props.Icon with
                            | Some icon ->
                                Html.div [
                                    prop.className "text-text-muted"
                                    prop.children [ icon ]
                                ]
                            | None -> Html.none
                        ]
                    ]

                    // Value row
                    Html.div [
                        prop.className "flex items-baseline gap-2"
                        prop.children [
                            match props.ValueElement with
                            | Some el -> el
                            | None ->
                                Html.span [
                                    prop.className $"font-mono font-bold {valueSize} text-text-primary tabular-nums"
                                    prop.text props.Value
                                ]
                            match props.Trend with
                            | Some trend -> trendView trend
                            | None -> Html.none
                        ]
                    ]

                    // Optional description
                    match props.Description with
                    | Some desc ->
                        Html.p [
                            prop.className "text-xs text-text-muted mt-1"
                            prop.text desc
                        ]
                    | None -> Html.none
                ]
            ]
        ]
    ]

// ============================================
// Convenience Functions
// ============================================

/// Simple stat card with label and value
let simple label value =
    view { defaultProps with Label = label; Value = value }

/// Stat card with icon
let withIcon label value icon =
    view { defaultProps with Label = label; Value = value; Icon = Some icon }

/// Stat card with trend indicator
let withTrend label value trend =
    view { defaultProps with Label = label; Value = value; Trend = Some trend }

/// Stat card with icon and trend
let withIconAndTrend label value icon trend =
    view {
        defaultProps with
            Label = label
            Value = value
            Icon = Some icon
            Trend = Some trend
    }

/// Compact stat for tighter spaces
let compact label value =
    view { defaultProps with Label = label; Value = value; Size = Compact }

/// Large hero-style stat
let hero label value =
    view { defaultProps with Label = label; Value = value; Size = Large }

// ============================================
// Stat Grid Layout
// ============================================

/// Responsive grid for stat cards (1 col mobile, 2 tablet, 3 desktop)
let grid (stats: ReactElement list) =
    Html.div [
        prop.className "grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-3 md:gap-4"
        prop.children stats
    ]

/// Grid with 2 columns max (for dashboards with fewer stats)
let gridTwoCol (stats: ReactElement list) =
    Html.div [
        prop.className "grid grid-cols-1 sm:grid-cols-2 gap-3 md:gap-4"
        prop.children stats
    ]

/// Grid with 4 columns on large screens
let gridFourCol (stats: ReactElement list) =
    Html.div [
        prop.className "grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-4 gap-3 md:gap-4"
        prop.children stats
    ]

/// Five-column responsive grid (2 cols on mobile, 3 on tablet, 5 on desktop)
let gridFiveCol (stats: ReactElement list) =
    Html.div [
        prop.className "grid grid-cols-2 sm:grid-cols-3 lg:grid-cols-5 gap-3 md:gap-4"
        prop.children stats
    ]

/// Summen-Kachel im Panel ohne Auswahl (design-system-y63wj, Skizze „Budget am PC, nichts gewählt“): Fläche
/// `surface-card`, Rand `border-subtle`, Radius 10 px, 12 px oben und unten, 14 px seitlich, ohne Hover. Oben die
/// Bezeichnung 12 px in `text-secondary`, normaler Satz; 4 px darunter der Wert in Mono 600, 17 px. Die Farbe des Werts
/// setzt der Aufrufer (ohne eigene Farbe steht er in `text-primary`). Anders als `view` springt die Kachel nicht.
let panelFigure (label: string) (value: ReactElement) =
    Html.div [
        prop.className $"{Backgrounds.dark} border {Borders.subtle} {Radius.tile} px-3.5 py-3"
        prop.children [
            Html.div [ prop.className $"{FontSizes.xs} {Colors.textSecondary}"; prop.text label ]
            Html.div [
                prop.className $"mt-1 font-mono font-semibold tabular-nums whitespace-nowrap {FontSizes.sheetTitle} {Colors.textPrimary}"
                prop.children [ value ]
            ]
        ]
    ]

// ============================================
// Specialized Stat Cards
// ============================================

/// Transaction count stat
let transactionCount count =
    withIcon "Transactions" (string count) (Icons.creditCard MD Default)

/// Sync count stat
let syncCount count =
    withIcon "Syncs" (string count) (Icons.sync MD Default)

/// Rules count stat
let rulesCount count =
    withIcon "Active Rules" (string count) (Icons.rules MD Default)

// ============================================
// Monatsbalken (budgeting-x4k7p)
// ============================================

/// Ein Balken der Monatsbalken. Die Texte kommen fertig formatiert, der Baustein rechnet nichts.
type MonthBar = {
    /// Eindeutig in der Reihe, etwa der Monatserste "2026-10-01".
    Key: string
    /// Monat, genauer Betrag und Stand ("Oktober 2026 · 1.234,56 €"). Steht in der Wertzeile, sobald der
    /// Balken gewählt ist, und ist das, was der Screenreader je Balken vorliest.
    Label: string
    /// Der kurze Monatsname unter dem Balken ("Okt").
    MonthText: string
    /// Der Betrag unter dem Balken.
    AmountText: string
    /// Höhe in Prozent des größten Balkens, 0 bis 100.
    Percent: int
    /// Der laufende Monat: neutral gestrichelt, darunter "läuft". Der Akzent bleibt für Ausgewähltes (ADR 0087).
    Running: bool
}

let private monthBarsClass = "month-bars relative flex flex-col gap-1"
let private monthBarsListClass = "flex gap-1.5"
/// Die Spalte eines Balkens, gleich im Baustein und im Platzhalter.
let private monthBarColumnClass = "flex flex-1 min-w-0 flex-col items-center gap-1"
/// Das `li` ist ein reines Listenelement. Ein vorgewählter Balken (`monthBarsChosen`) gilt als gewählt,
/// solange kein anderer Maus oder Fokus hat. `month-bar flex flex-1 min-w-0` ist die Basis.
let private monthBarItemClass (chosen: bool) =
    let baseClass = "month-bar flex flex-1 min-w-0"
    if chosen then $"{baseClass} month-bar-chosen" else baseClass
/// Das innere Element trägt Fokus und Namen (budgeting-r3wq8). Maus, Tipp und Tab-Taste wählen den
/// Balken. Die Wahl zeigen Wertzeile, Monatsname und hellerer Balken, ohne eigenen Fokus-Ring
/// (styles.css, design-system-w7c2h).
let private monthBarTargetClass = $"month-bar-target {monthBarColumnClass}"
let private monthBarPlaceholderItemClass = monthBarColumnClass
let private monthBarAreaClass = "flex h-16 w-full items-end"
/// Der laufende Monat ist neutral gestrichelt, die vergangenen sind gefüllt.
let private monthBarFillClass (running: bool) =
    if running then "month-bar-fill-running w-full rounded-t border border-dashed border-border-default bg-text-muted/10"
    else "month-bar-fill w-full rounded-t bg-text-muted/30"
let private monthBarPlaceholderClass = "h-16 w-full rounded-t bg-surface-elevated animate-pulse"
let private monthBarMonthClass = "month-bar-month h-4 font-mono text-xs font-normal text-text-muted whitespace-nowrap"
/// Der Betrag unter dem Balken, immer neutral. Auch ein Monat mit Erstattungsüberschuss ist kein Problem,
/// er steht mit Plus da und nicht in Rot (budgeting-v6m3z, ADR 0075).
let monthBarAmountClass = "h-4 font-mono text-xs tabular-nums whitespace-nowrap text-text-secondary"
/// Die Zeile für "läuft" steht in jeder Spalte, damit die Reihe gleich hoch bleibt, mit und ohne
/// laufenden Monat und im Platzhalter.
let private monthBarStateClass = "h-4 text-xs text-text-muted whitespace-nowrap"
/// Die Wertzeile über den Balken hält ihre Höhe, auch ohne Auswahl: nichts springt.
let private monthBarValueRowClass = "h-4"
/// Der Wert eines Balkens liegt über der ganzen Breite der Wertzeile und läuft so nie über den Rand.
/// Sichtbar nur am gewählten Balken (styles.css), und nie Ziel eines Tipps.
let private monthBarValueClass =
    "month-bar-value absolute inset-x-0 top-0 h-4 truncate text-center font-mono text-xs tabular-nums text-text-secondary whitespace-nowrap"

/// Was der Screenreader je Balken vorliest: das `Label` mit Komma statt "·" (budgeting-r3wq8). Sichtbar
/// bleibt "·".
let monthBarAriaLabel (bar: MonthBar) : string =
    bar.Label.Replace(" · ", ", ")

/// Der Text unter dem laufenden Monat.
[<Literal>]
let RunningMonthText = "läuft"

let private monthBarItem (chosen: string option) (bar: MonthBar) =
    Html.li [
        prop.key bar.Key
        prop.className (monthBarItemClass (chosen = Some bar.Key))
        prop.children [
            Html.div [
                prop.custom ("data-testid", "month-bar")
                prop.role "img"
                prop.tabIndex 0
                prop.ariaLabel (monthBarAriaLabel bar)
                prop.className monthBarTargetClass
                prop.children [
                    Html.span [
                        prop.ariaHidden true
                        prop.custom ("data-testid", "month-bar-value")
                        prop.className monthBarValueClass
                        prop.text bar.Label
                    ]
                    Html.div [
                        prop.ariaHidden true
                        prop.className monthBarAreaClass
                        prop.children [
                            Html.div [
                                prop.className (monthBarFillClass bar.Running)
                                prop.style [ style.height (length.percent (max bar.Percent 2)) ]
                            ]
                        ]
                    ]
                    Html.span [ prop.ariaHidden true; prop.className monthBarMonthClass; prop.text bar.MonthText ]
                    Html.span [
                        prop.ariaHidden true
                        prop.className monthBarAmountClass
                        prop.text bar.AmountText
                    ]
                    Html.span [
                        prop.ariaHidden true
                        prop.className monthBarStateClass
                        prop.text (if bar.Running then RunningMonthText else "")
                    ]
                ]
            ]
        ]
    ]

/// Monatsbalken ohne waagrechtes Scrollen: je Monat ein Balken, darunter Monat und Betrag, darüber eine
/// Wertzeile. Steht die Maus über einem Balken, hat er den Fokus oder wurde er angetippt, zeigt die
/// Wertzeile sein `Label`; ein Tipp daneben nimmt den Fokus weg und leert sie. Allein über CSS, ohne
/// Zustand im Model. Für den Screenreader eine Liste, je Balken ein Eintrag mit `Label`; die sichtbaren
/// Texte sind verborgen.
let private monthBarsView (label: string) (items: ReactElement list) =
    Html.div [
        prop.custom ("data-testid", "month-bars")
        prop.className monthBarsClass
        prop.children [
            Html.div [
                prop.ariaHidden true
                prop.custom ("data-testid", "month-bar-value-row")
                prop.className monthBarValueRowClass
            ]
            Html.ul [
                prop.role "list"
                prop.ariaLabel label
                prop.className monthBarsListClass
                prop.children items
            ]
        ]
    ]

let private fullMonthBars (chosen: string option) (label: string) (bars: MonthBar list) =
    bars |> List.map (monthBarItem chosen) |> monthBarsView label

let monthBars (label: string) (bars: MonthBar list) = fullMonthBars None label bars

/// Wie `monthBars`, der Balken mit `chosenKey` steht schon gewählt da, bis Maus oder Fokus einen
/// anderen wählen. Für den Styleguide, der die Wertzeile ohne Zutun zeigt.
let monthBarsChosen (label: string) (chosenKey: string) (bars: MonthBar list) =
    fullMonthBars (Some chosenKey) label bars

/// Der Platzhalter beim Laden, so hoch wie `monthBars`: nichts springt, wenn die Balken kommen.
let monthBarsPlaceholder (count: int) =
    Html.div [
        prop.ariaHidden true
        prop.custom ("data-testid", "month-bars-placeholder")
        prop.className monthBarsClass
        prop.children [
            Html.div [ prop.className monthBarValueRowClass ]
            Html.div [
                prop.className monthBarsListClass
                prop.children [
                    for i in 1..count do
                        Html.div [
                            prop.key i
                            prop.className monthBarPlaceholderItemClass
                            prop.children [
                                Html.div [ prop.className monthBarPlaceholderClass ]
                                Html.span [ prop.className monthBarMonthClass ]
                                Html.span [ prop.className monthBarAmountClass ]
                                Html.span [ prop.className monthBarStateClass ]
                            ]
                        ]
                ]
            ]
        ]
    ]

// ============================================
// Mini-Balken (budgeting-c4ve4)
// ============================================

/// Der Ton eines Mini-Balkens.
type SparkTone =
    /// Über dem Target: Gelb, braucht dich (ADR 0087).
    | SparkOver
    /// Gezählt, nicht darüber: gedämpft.
    | SparkWithin
    /// Zählt nicht (vor der letzten Änderung): dunkler.
    | SparkMuted

/// Ein Mini-Balken: Höhe in Prozent des größten Werts (0 bis 100) und Ton. Gerechnet wird außerhalb.
type SparkBar = {
    Key: string
    Percent: int
    Tone: SparkTone
    /// Der kurze Monatsname unter dem Balken, nur in `sparkBarsLabelled`.
    MonthText: string
}

let private sparkToneClass (tone: SparkTone) =
    match tone with
    | SparkOver -> "bg-attention"
    | SparkWithin -> "bg-text-muted/45"
    | SparkMuted -> "bg-text-muted/15"

/// Die gestrichelte Target-Linie auf `percent` der Höhe.
let private sparkLine (percent: int option) =
    match percent with
    | Some p ->
        Html.div [
            prop.custom ("data-testid", "spark-line")
            prop.className "pointer-events-none absolute inset-x-0 border-t border-dashed border-text-primary/60"
            prop.style [ style.bottom (length.percent p) ]
        ]
    | None -> Html.none

let private sparkBar (large: bool) (bar: SparkBar) =
    let radius = if large then "rounded-[3px]" else "rounded-[2px]"
    Html.div [
        prop.key bar.Key
        prop.custom ("data-testid", "spark-bar")
        prop.ariaHidden true
        prop.className $"flex-1 min-w-0 min-h-0.5 {radius} {sparkToneClass bar.Tone}"
        prop.style [ style.height (length.percent bar.Percent) ]
    ]

/// Mini-Balken für eine Listenzeile (Seite Targets prüfen): je Monat ein Balken ohne Beschriftung, mindestens
/// 2 px hoch, dazu die gestrichelte Target-Linie. Die Reihe füllt die Höhe ihres Elternelements, der Aufrufer
/// setzt sie. Für den Screenreader ein Bild mit `label`, die Balken sind verborgen. Kein Tab-Stopp.
/// Ecken 2 px wie die Skizze. Abstand 4 px (Handy.dc.html), ab einem Container von 720 px 3 px (Main.dc.html):
/// dieselbe Container-Grenze, an der die Zeile von zwei Reihen auf vier Spalten wechselt.
let sparkBars (label: string) (linePercent: int option) (bars: SparkBar list) =
    Html.div [
        prop.custom ("data-testid", "spark-bars")
        prop.role "img"
        prop.ariaLabel label
        prop.className "relative flex h-full items-end gap-1 @min-[720px]:gap-[3px]"
        prop.children [
            yield! bars |> List.map (sparkBar false)
            sparkLine linePercent
        ]
    ]

/// Große Mini-Balken für das Panel: 56 px Balken, darunter der Monatsname in Mono klein.
let sparkBarsLabelled (label: string) (linePercent: int option) (bars: SparkBar list) =
    Html.div [
        prop.custom ("data-testid", "spark-bars-labelled")
        prop.role "img"
        prop.ariaLabel label
        prop.className "flex flex-col gap-1"
        prop.children [
            Html.div [
                prop.className "relative flex h-14 items-end gap-1.5"
                prop.children [
                    yield! bars |> List.map (sparkBar true)
                    sparkLine linePercent
                ]
            ]
            Html.div [
                prop.ariaHidden true
                prop.className "flex gap-1.5"
                prop.children [
                    for bar in bars do
                        Html.span [
                            prop.key bar.Key
                            prop.className $"flex-1 min-w-0 font-mono {FontSizes.micro} text-text-muted text-center"
                            prop.text bar.MonthText
                        ]
                ]
            ]
        ]
    ]

/// Der Platzhalter beim Laden, füllt wie `sparkBars` die Höhe des Elternelements, Ecken 2 px wie die Balken.
let sparkBarsPlaceholder () =
    Html.div [
        prop.ariaHidden true
        prop.className "h-full rounded-[2px] bg-surface-elevated animate-pulse"
    ]

// ============================================
// Gestapelte Balken mit Auswahl (Report „Vermögen“, ledger-xk67j)
// ============================================

/// Die Skala: je Schritt der Text und seine Höhe in Prozent über dem unteren Rand, dazu die Höhe der Nulllinie (0, solange
/// nichts im Minus ist). Gerechnet wird außerhalb.
type StackedAxis = { Ticks: (string * float) list; Zero: float }

/// Ein Balken aus zwei Segmenten: `Lower` unten (im Budget), `Upper` darüber (außerhalb), beide in Prozent der ganzen
/// Höhe. Unter 0 hängt ein Segment von der Nulllinie nach unten, bei 0 fehlt es. `Year`: das Jahr in der zweiten Zeile
/// unter dem Namen, bei mehr als zwölf Monaten am ersten Balken und an jedem Januar; es geht „läuft“ vor.
type StackedBar = {
    Key: string
    Label: string
    Year: string option
    AriaLabel: string
    Running: bool
    Selected: bool
    Lower: float
    Upper: float
}

/// So viele Balken stehen am Handy mit allen Namen, darüber nur jeder zweite.
let private MaxNamedBars = 9
/// Über so vielen Balken ist eine Spalte am Handy halb so breit wie ein Name: Texte brauchen dann drei Balken Abstand.
let private MaxWideBars = 12
let private PhoneTextDistance = 3

/// Was am Handy unter einem Balken steht: der Name und die zweite Zeile (Jahr oder „läuft“).
type PhoneTexts = { ShowsName: bool; ShowsNote: bool }

/// Bis neun Balken alle Namen, bis zwölf jeder zweite, vom letzten an gezählt, und der gewählte.
let private everySecondText (count: int) (selected: int) (index: int) : PhoneTexts =
    { ShowsName = count <= MaxNamedBars || index = selected || (count - 1 - index) % 2 = 0
      ShowsNote = true }

/// Über zwölf Balken jeder dritte Name, vom Januar an gezählt, dazu der erste und der gewählte. Der gewählte räumt die
/// Namen neben sich, das Jahr eines Januars bleibt immer stehen. Liegt der erste Balken direkt vor einem Januar, steht
/// dort nichts, direkt nach einem Januar fehlt „läuft“. `january`: die Stelle des letzten Januars.
let private everyThirdText (january: int) (hasYear: int -> bool) (selected: int) (index: int) : PhoneTexts =
    let near (a: int) (b: int) = a <> b && abs (a - b) < PhoneTextDistance
    let firstShown = not (near 0 (january % 12))
    let inStep = if index = 0 then firstShown else (january - index) % 3 = 0 && not (firstShown && near index 0)
    { ShowsName = index = selected || (inStep && not (near index selected))
      ShowsNote = if hasYear index then index > 0 || firstShown else not (near index january) }

/// Was am Handy unter jedem Balken steht, so dass sich nichts überlappt. Ab `md` steht alles.
let stackedPhoneTexts (bars: StackedBar list) : PhoneTexts list =
    let count = bars.Length
    let selected = bars |> List.tryFindIndex (fun b -> b.Selected) |> Option.defaultValue (count - 1)
    let years = bars |> List.map (fun b -> b.Year.IsSome)
    // Das letzte Jahr steht immer an einem Januar: mehr als zwölf Monate enthalten einen nach dem ersten Balken.
    match years |> List.tryFindIndexBack id with
    | Some january when count > MaxWideBars -> bars |> List.mapi (fun i _ -> everyThirdText january (fun at -> years.[at]) selected i)
    | _ -> bars |> List.mapi (fun i _ -> everySecondText count selected i)

/// Ist der Strich auf Höhe `position` die Nulllinie einer Skala unter 0? Sie trennt dann die Segmente und steht kräftiger.
let isStackedZeroLine (axis: StackedAxis) (position: float) : bool = axis.Zero > 0.0 && abs (position - axis.Zero) < 0.01

/// Welches Segment: unten (im Budget) oder darüber (außerhalb).
type private Segment =
    | LowerSegment
    | UpperSegment

/// Welche Ecken ein Segment rundet: die am äußeren Ende der Säule.
type private SegmentEnd =
    | TopEnd
    | BottomEnd
    | Between

let private segmentColorClass (segment: Segment) : string =
    match segment with
    | LowerSegment -> WealthTones.budget
    | UpperSegment -> WealthTones.outside

let private segmentEndClass (segmentEnd: SegmentEnd) : string =
    match segmentEnd with
    | TopEnd -> "rounded-t-[4px]"
    | BottomEnd -> "rounded-b-[4px]"
    | Between -> ""

/// Ein Stück der Säule: oben oder unten gerundet, wenn es außen liegt.
let private stackedSegment (segment: Segment) (segmentEnd: SegmentEnd) (height: float) : ReactElement =
    Html.span [
        prop.className $"w-3/5 max-w-6 shrink-0 {segmentColorClass segment} {segmentEndClass segmentEnd}"
        prop.style [ style.height (length.percent height) ]
    ]

/// Die Segmente über oder unter der Nulllinie, von oben nach unten. `share`: der Anteil dieses Teils an der ganzen Höhe.
let private stackedSegments (share: float) (parts: (Segment * float) list) (roundFirst: bool) : ReactElement list =
    let shown = parts |> List.filter (fun (_, height) -> height > 0.0)
    shown
    |> List.mapi (fun i (segment, height) ->
        let segmentEnd =
            if roundFirst && i = 0 then TopEnd
            elif not roundFirst && i = shown.Length - 1 then BottomEnd
            else Between
        stackedSegment segment segmentEnd (if share > 0.0 then height / share * 100.0 else 0.0))

let private stackedColumnClass = "flex h-[180px] w-full flex-col items-center justify-end gap-0.5 md:h-[240px]"

/// Die Säule. Ohne Minus stehen die Segmente direkt auf dem unteren Rand; mit Minus teilt die Nulllinie die Höhe in zwei
/// Teile, die Segmente darunter hängen von ihr herab.
let private stackedColumn (zero: float) (bar: StackedBar) : ReactElement =
    let above = [ UpperSegment, bar.Upper; LowerSegment, bar.Lower ]
    if zero <= 0.0 then
        Html.span [ prop.className stackedColumnClass; prop.children (stackedSegments 100.0 above true) ]
    else
        let below = [ LowerSegment, -bar.Lower; UpperSegment, -bar.Upper ]
        Html.span [
            prop.className "flex h-[180px] w-full flex-col md:h-[240px]"
            prop.children [
                Html.span [
                    prop.className "flex w-full flex-col items-center justify-end gap-0.5"
                    prop.style [ style.height (length.percent (100.0 - zero)) ]
                    prop.children (stackedSegments (100.0 - zero) above true)
                ]
                Html.span [
                    prop.className "flex w-full flex-col items-center justify-start gap-0.5"
                    prop.style [ style.height (length.percent zero) ]
                    prop.children (stackedSegments zero below false)
                ]
            ]
        ]

/// Wohin eine Pfeiltaste den Fokus trägt, `None` für jede andere Taste. An den Rändern bleibt er stehen.
let stackedKeyTarget (key: string) (index: int) (count: int) : int option =
    match key with
    | "ArrowRight" -> Some (min (count - 1) (index + 1))
    | "ArrowLeft" -> Some (max 0 (index - 1))
    | "Home" -> Some 0
    | "End" -> Some (count - 1)
    | _ -> None

let private onStackedKey (index: int) (count: int) (e: Browser.Types.KeyboardEvent) : unit =
    // Mit Zusatztaste gehört der Pfeil dem Browser (Alt und Links: zurück).
    if not (e.altKey || e.ctrlKey || e.metaKey || e.shiftKey) then
        match stackedKeyTarget e.key index count with
        | Some next ->
            e.preventDefault ()
            let button: obj = e.currentTarget?parentElement?children?(next)
            button?focus ()
        | None -> ()

let private stackedBarButton (testId: string) (zero: float) (count: int) (onSelect: int -> unit) (index: int) (bar: StackedBar, onPhone: PhoneTexts) : ReactElement =
    Html.button [
        prop.key bar.Key
        prop.type' "button"
        prop.custom ("data-testid", $"{testId}-month")
        prop.ariaLabel bar.AriaLabel
        prop.title bar.AriaLabel
        prop.custom ("aria-current", (if bar.Selected then "true" else "false"))
        prop.tabIndex (if bar.Selected then 0 else -1)
        prop.className (
            "group flex min-w-0 flex-1 cursor-pointer flex-col items-center rounded-t-sm touch-manipulation transition-colors "
            + (if bar.Selected then "bg-surface-elevated" else "hover:bg-surface-hover")
        )
        prop.onClick (fun _ -> onSelect index)
        prop.onKeyDown (onStackedKey index count)
        prop.children [
            stackedColumn zero bar
            Html.span [
                prop.className (
                    // `relative`: der Text ragt über seine schmale Spalte und liegt so über dem Grund der Nachbarspalte.
                    "relative mt-1.5 h-4 text-xs whitespace-nowrap "
                    + (if bar.Selected then "font-semibold text-accent" else "text-text-secondary")
                    + (if onPhone.ShowsName then "" else " max-md:invisible")
                )
                prop.text bar.Label
            ]
            Html.span [
                prop.className ("relative h-4 text-xs whitespace-nowrap text-text-muted" + (if onPhone.ShowsNote then "" else " max-md:invisible"))
                prop.text (bar.Year |> Option.defaultValue (if bar.Running then RunningMonthText else ""))
            ]
        ]
    ]

/// Gestapelte Balken je Stichtag mit Auswahl (Report „Vermögen“): links die Skala mit runden Schritten, je Stichtag eine
/// Säule aus zwei Segmenten mit 2 px Abstand, darunter der Name und das Jahr (`Year`) oder „läuft“ am laufenden. Der gewählte steht auf getönter
/// Spalte, sein Name im Akzent. `marker`: eine senkrechte Linie vor Balken `index` mit Text („Depot ab Jul 2026“), links
/// der Linie, weit links im Bild rechts von ihr. Jeder Balken ist ein Knopf; nur der gewählte liegt in der Tab-Folge, ←→
/// (Pos1, Ende) tragen den Fokus, Enter wählt.
let stackedMonthBars
    (testId: string)
    (label: string)
    (axis: StackedAxis)
    (marker: (int * string) option)
    (bars: StackedBar list)
    (onSelect: int -> unit)
    : ReactElement =
    let count = bars.Length
    Html.div [
        prop.custom ("data-testid", $"{testId}-chart")
        prop.role "group"
        prop.ariaLabel label
        prop.className "flex gap-2"
        prop.children [
            Html.div [
                prop.ariaHidden true
                prop.className "relative h-[200px] w-11 shrink-0 md:h-[260px]"
                prop.children [
                    Html.div [
                        prop.className "absolute inset-x-0 bottom-0 h-[180px] md:h-[240px]"
                        prop.children [
                            for text, position in axis.Ticks do
                                Html.span [
                                    prop.key text
                                    prop.className $"absolute right-0 translate-y-1/2 font-mono {FontSizes.microPlus} tabular-nums text-text-muted"
                                    prop.style [ style.bottom (length.percent position) ]
                                    prop.text text
                                ]
                        ]
                    ]
                ]
            ]
            Html.div [
                prop.className "relative min-w-0 flex-1 pt-5"
                prop.children [
                    Html.div [
                        prop.ariaHidden true
                        prop.className "pointer-events-none absolute inset-x-0 top-5 h-[180px] md:h-[240px]"
                        prop.children [
                            for text, position in axis.Ticks do
                                Html.span [
                                    prop.key text
                                    prop.className (
                                        "absolute inset-x-0 border-t "
                                        + (if isStackedZeroLine axis position then "border-border-strong" else "border-border-subtle")
                                    )
                                    prop.style [ style.bottom (length.percent position) ]
                                ]
                        ]
                    ]
                    match marker with
                    | Some (index, text) when count > 0 ->
                        let position = float index / float count * 100.0
                        Html.div [
                            prop.custom ("data-testid", $"{testId}-depot-start")
                            prop.ariaHidden true
                            prop.className "pointer-events-none absolute top-0 z-[1] h-[200px] border-l border-border-strong md:h-[260px]"
                            prop.style [ style.left (length.percent position) ]
                            prop.children [
                                Html.span [
                                    prop.className (
                                        "absolute top-0 whitespace-nowrap text-xs text-text-muted "
                                        + (if position < 40.0 then "left-1.5" else "right-1.5")
                                    )
                                    prop.text text
                                ]
                            ]
                        ]
                    | _ -> Html.none
                    Html.div [
                        prop.className "relative flex"
                        prop.children (List.zip bars (stackedPhoneTexts bars) |> List.mapi (stackedBarButton testId axis.Zero count onSelect))
                    ]
                ]
            ]
        ]
    ]

