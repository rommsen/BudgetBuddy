/// Bausteine des Buchungs-Details im Kassenbuch (ledger-q1hw2, ADR 0053, geordnet nach Prototyp Version 17 in
/// ledger-zfj78): das Seitenpanel am PC, der Kopf mit Payee, die Betragszeile mit Prüfstand, der Prüf-Knopf, die
/// Hinweisleiste mit Grund und Aktion, die Feldzeile mit „alle zeigen“, die Split-Karte, die Knopfzeile, die
/// Herkunft und die aufklappbare Historie (Zeilen aus `HistoryList`, §7.11). Der Inhalt ist für Panel und
/// BottomSheet derselbe; nur die Hülle unterscheidet sich (`panel` hier, `BottomSheet.view` dort).
/// Darstellung ruhig nach ADR 0049: Farbe nur für das, was Aufmerksamkeit braucht (Hinweisleiste, Prüfstand).
module Client.DesignSystem.Detail

open Fable.Core.JsInterop
open Feliz
open Client.DesignSystem
open Client.DesignSystem.Tokens

// ============================================
// Hülle: Seitenpanel
// ============================================

/// Die Fläche des Seitenpanels.
type private PanelSurface =
    | PanelOnCard
    | PanelOnApp

let private panelOn (surface: PanelSurface) (testId: string) (ariaLabel: string) (children: ReactElement list) : ReactElement =
    let background =
        match surface with
        | PanelOnCard -> Backgrounds.dark
        | PanelOnApp -> Backgrounds.void'
    Html.div [
        prop.className $"hidden md:block absolute inset-y-0 right-0 {PanelWidths.panel}"
        prop.children [
            Html.aside [
                prop.custom ("data-testid", testId)
                prop.custom ("data-list-panel", "")
                prop.ariaLabel ariaLabel
                prop.className (
                    $"list-panel flex {PanelWidths.panel} flex-col overflow-hidden " +
                    $"border-l {Borders.default'} {background}"
                )
                prop.children children
            ]
        ]
    ]

/// Das Seitenpanel rechts neben einer Liste (§7.6), dieselbe Hülle auf jeder Seite (design-system-gcpws, Prototyp
/// Version 17 `.dpanel`): beginnt unter dem Seitenkopf wie im Kassenbuch seit ledger-cnaz3 (Abweichung (c) vom
/// Prototyp, G12), Rand links, ohne Karte, Breite `Tokens.PanelWidths.panel` (30 % des Fensters, 380 bis 520 px). Es haftet unter der Navbar (`.list-panel` in styles.css, die Seite kann den Abstand oben über
/// `--list-panel-top` setzen), scrollt in sich und liegt rechts in der Spalte, die der Aufrufer `relative` hält und
/// mit einem rechten Innenabstand freihält (`PanelWidths.columnInset`, `columnInsetWide`). Nur ab `md`; am Handy
/// öffnet das Detail als BottomSheet. `hidden md:block` ist nur die Grundsichtbarkeit, den Breakpoint 1024 px (§7.6)
/// setzt der Aufrufer. `testId` benennt den Inhalt für Tests, `data-list-panel` die Hülle für den
/// Tasten-Sweep.
let panelWith (testId: string) (ariaLabel: string) (children: ReactElement list) : ReactElement =
    panelOn PanelOnCard testId ariaLabel children

/// `panelWith` auf dem Grund der Seite statt auf der Kartenfläche (Report „Ausgabenentwicklung“, Skizze budgeting-s0shb): ein
/// Block mit eigener Kartenfläche hebt sich darin ab.
let panelWithAppSurface (testId: string) (ariaLabel: string) (children: ReactElement list) : ReactElement =
    panelOn PanelOnApp testId ariaLabel children

/// Das Seitenpanel des Kassenbuchs (Buchung, Auswahl, neue Buchung, Regeln).
let panel (ariaLabel: string) (children: ReactElement list) : ReactElement =
    panelWith "ledger-detail-panel" ariaLabel children

/// Das Panel ohne gewählte Buchung (ledger-cnaz3, §7.6, §7.12, Prototyp Version 17 `.dempty`): ab 1024 px steht
/// es immer da, mittig ein gedämpfter Satz wie „Buchung wählen, um Details zu sehen.“, ohne Aktion.
let emptyPanel (text: string) : ReactElement =
    panel "Detail" [
        Html.div [
            prop.custom ("data-testid", "ledger-panel-empty")
            prop.className $"grid h-full place-items-center p-6 text-center {FontSizes.sm} {Colors.textMuted}"
            prop.text text
        ]
    ]

// ============================================
// Übersicht im Panel (ledger-rd7gb, Skizze „Kassenbuch am PC, nichts gewählt“)
// ============================================

/// Das Panel des Kassenbuchs ohne gewählte Buchung: die Übersicht des Kontos statt des Satzes. Innenabstand 20 × 24 px,
/// zwischen den Abschnitten 20 px, scrollt in sich. Die Kinder baut der Aufrufer aus den Bausteinen unten.
let overviewPanel (children: ReactElement list) : ReactElement =
    panel "Übersicht des Kontos" [
        Html.div [
            prop.custom ("data-testid", "ledger-panel-overview")
            prop.className "flex min-h-0 flex-1 flex-col gap-5 overflow-y-auto px-6 py-5"
            prop.children children
        ]
    ]

/// Der Stand in der Übersicht: Mono 28 px halbfett, `text-primary`, negativ Rot (§2, Kontostand).
let overviewBalance (amount: decimal) (currency: string) : ReactElement =
    Html.div [
        prop.custom ("data-testid", "overview-balance")
        prop.className (
            $"mt-0.5 {Fonts.mono} {FontSizes.overviewBalance} font-semibold tabular-nums whitespace-nowrap "
            + (if amount < 0m then Colors.error else Colors.textPrimary)
        )
        prop.text (Money.formatAmountText false true amount currency)
    ]

/// Platzhalter an der Stelle des Stands, solange die Kontostände laden: so hoch wie eine Zeile von `overviewBalance`
/// (`FontSizes.overviewBalanceHeight`), damit der Kopf beim Laden nicht springt.
let overviewBalancePlaceholder () : ReactElement =
    Html.div [
        prop.custom ("data-testid", "overview-balance-placeholder")
        prop.className $"mt-0.5 flex items-center {FontSizes.overviewBalanceHeight}"
        prop.children [ Loading.amountSkeleton () ]
    ]

/// Der Kopf der Übersicht: Kontoname oder „Alle Konten“ 12 px `text-secondary`, darunter der Stand (`overviewBalance`,
/// `overviewBalancePlaceholder` oder nichts), darunter `note` 12 px `text-muted` („Keine Buchung gewählt“).
let overviewHead (account: string) (balance: ReactElement option) (note: string) : ReactElement =
    Html.div [
        prop.custom ("data-testid", "overview-head")
        prop.children [
            Html.div [ prop.className $"truncate {FontSizes.xs} {Colors.textSecondary}"; prop.title account; prop.text account ]
            match balance with
            | Some element -> element
            | None -> ()
            Html.div [ prop.className $"mt-1 {FontSizes.xs} {Colors.textMuted}"; prop.text note ]
        ]
    ]

/// Der Betrag einer Kachel: Mono 17 px halbfett, ein Eingang in `success-soft` mit „+“, eine Ausgabe `text-primary`
/// mit „-“ (wie in der Liste, ADR 0049 Nachtrag 2026-12-14). Eine Summe von 0 steht neutral ohne Vorzeichen.
let overviewTileAmount (amount: decimal) (currency: string) : ReactElement =
    Html.div [
        prop.className (
            $"mt-1 {Fonts.mono} {FontSizes.fieldFigure} font-semibold tabular-nums whitespace-nowrap "
            + (if amount > 0m then Colors.successSoft else Colors.textPrimary)
        )
        prop.text (Money.entryAmountText amount currency)
    ]

/// Platzhalter an der Stelle des Betrags einer Kachel, solange die Summen laden.
let overviewTilePlaceholder () : ReactElement =
    Html.div [ prop.className "mt-1"; prop.children [ Loading.amountSkeleton () ] ]

/// Eine Kachel der Übersicht: Fläche `bg-card`, Rand `border-subtle`, Radius 10 px, Innenabstand 12 × 14 px; oben die
/// Beschriftung 12 px `text-secondary`, darunter `value` (`overviewTileAmount` oder `overviewTilePlaceholder`).
let overviewTile (testId: string) (label: string) (value: ReactElement) : ReactElement =
    Html.div [
        prop.custom ("data-testid", testId)
        prop.className $"min-w-0 rounded-[10px] border {Borders.subtle} {Backgrounds.dark} px-3.5 py-3"
        prop.children [
            Html.div [ prop.className $"truncate {FontSizes.xs} {Colors.textSecondary}"; prop.title label; prop.text label ]
            value
        ]
    ]

/// Der Wert einer Kachel als fertiger Text mit eigener Farbe (ledger-qj7tk): Mono 17 px halbfett wie
/// `overviewTileAmount`, etwa „Einstand“ neutral ohne Vorzeichen und „Gewinn/Verlust“ grün oder rot mit Vorzeichen.
let overviewTileText (colorClass: string) (text: string) : ReactElement =
    Html.div [
        prop.className ($"mt-1 {Fonts.mono} {FontSizes.fieldFigure} font-semibold tabular-nums whitespace-nowrap " + colorClass)
        prop.text text
    ]

/// Kacheln der Übersicht in zwei gleich breiten Spalten, 12 px Abstand: im Kassenbuch Eingänge und Ausgaben
/// (`overviewTile`), im Budget die vier Summen (`Stats.panelFigure`).
let overviewTiles (tiles: ReactElement list) : ReactElement =
    Html.div [
        prop.className "grid grid-cols-2 gap-3"
        prop.children tiles
    ]

// ============================================
// „Braucht dich“ und die Abschnitte der Übersicht (Kassenbuch ledger-rd7gb, Budget budgeting-me13q)
// ============================================

/// Die Seite, deren Übersicht eine Zeile von „Braucht dich“ zeigt. Sie bestimmt nur Höhe und Einzug der Zeilen
/// (`overviewRowExtra`); Kopf und Erledigt-Farbe sind auf beiden Seiten gleich (design-system-n7q3d).
type OverviewPage =
    | LedgerOverview
    | BudgetOverview

/// Kopf jedes Abschnitts der Übersicht, im Budget wie im Kassenbuch („Braucht dich“, „Abruf“): wie ein Gruppenkopf der
/// ruhigen Liste (`ListRoles.groupHeader`, Mono 10 px halbfett).
let overviewHeadClass : string = ListRoles.groupHeader

/// Was eine Zeile je Seite dazu trägt: im Budget 4 px Einzug und Übergang beim Darüberfahren, im Kassenbuch nichts.
let private overviewRowExtra (page: OverviewPage) : string =
    match page with
    | LedgerOverview -> ""
    | BudgetOverview -> "px-1 transition-colors"

/// Farbe des Erledigt-Stands („✓ alles geprüft“, „✓ Nichts offen“), im Budget wie im Kassenbuch: `success-soft`.
let overviewDoneClass : string = Colors.successSoft

/// Ein Abschnitt der Übersicht mit Kopf (`overviewHeadClass`), 8 px Abstand darunter.
let overviewSection (testId: string) (title: string) (children: ReactElement list) : ReactElement =
    Html.section [
        prop.custom ("data-testid", testId)
        prop.ariaLabel title
        prop.children [
            Html.div [ prop.className $"pb-2 {overviewHeadClass}"; prop.text title ]
            yield! children
        ]
    ]

/// Höhe einer Zeile in „Braucht dich“: 48 px (Kategorie- und Kontozeilen, Budget) oder 44 px (Prüfzeilen des Kassenbuchs).
type OverviewRowHeight =
    | RowTall
    | RowShort

/// Farbe einer Zeile in „Braucht dich“: überzogen in `error`, sonst (fehlt, weicht ab, offen) in `attention`.
type NeedsYouTone =
    | NeedsError
    | NeedsAttention

let private needsYouToneClass (tone: NeedsYouTone) : string =
    match tone with
    | NeedsError -> Colors.error
    | NeedsAttention -> Colors.attention

let private overviewRowHeightClass (height: OverviewRowHeight) : string =
    match height with
    | RowTall -> "h-12"
    | RowShort -> "h-11"

/// Form jeder Zeile in „Braucht dich“: Linie `border-subtle` unten, links und rechts an den Enden; dazu die Höhe
/// (`overviewRowHeightClass`) und was die Seite trägt (`overviewRowExtra`).
let private overviewRowShape = $"flex w-full items-center justify-between gap-3 border-b {Borders.subtle}"

/// Klassen eines Knopfs in „Braucht dich“; `quiet` setzt die ganze Zeile 14 px in `text-secondary` („Alle …“).
let private overviewRowButtonText (quiet: bool) : string =
    if quiet then $"{FontSizes.sm} {Colors.textSecondary}" else ""

/// Eine Zeile in „Braucht dich“ als Knopf über die ganze Breite. `title`: ein längerer Satz zur Zeile beim Zeigen.
let private overviewRowButton
    (page: OverviewPage)
    (height: OverviewRowHeight)
    (testId: string)
    (quiet: bool)
    (ariaLabel: string option)
    (title: string option)
    (onClick: unit -> unit)
    (children: ReactElement list)
    : ReactElement =
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", testId)
        match ariaLabel with
        | Some label -> prop.ariaLabel label
        | None -> ()
        match title with
        | Some text -> prop.title text
        | None -> ()
        prop.className (
            $"{overviewRowShape} {overviewRowHeightClass height} {overviewRowExtra page} text-left cursor-pointer " +
            $"touch-manipulation hover:bg-surface-hover {overviewRowButtonText quiet}"
        )
        prop.onClick (fun _ -> onClick ())
        prop.children children
    ]

/// Eine Zeile in „Braucht dich“, die ein Ding wählt (Kategorie, Konto), 48 px hoch: links der Name 14 px
/// `text-primary`, dahinter `word` 12 px im Ton („überzogen“, „fehlt“, „weicht ab“), rechts `value` in Mono 14 px im
/// Ton mit „ ›“, ohne `value` nur „›“ im Ton. Die ganze Zeile ist ein Knopf, der Name sagt Name, Wort, Wert und
/// `action` („Kategorie wählen“).
let overviewPickRowWith
    (page: OverviewPage)
    (testId: string)
    (action: string)
    (name: string)
    (word: string)
    (wordTone: NeedsYouTone)
    (valueTone: NeedsYouTone)
    (value: string option)
    (onClick: unit -> unit)
    : ReactElement =
    let wordClass = needsYouToneClass wordTone
    let toneClass = needsYouToneClass valueTone
    let valueText = value |> Option.map (fun v -> $" {v}") |> Option.defaultValue ""
    overviewRowButton page RowTall testId false (Some $"{name} {word}{valueText}, {action}") None onClick [
        Html.span [
            prop.className "flex min-w-0 items-baseline gap-1.5"
            prop.children [
                Html.span [ prop.className $"truncate {FontSizes.sm} {Colors.textPrimary}"; prop.title name; prop.text name ]
                Html.span [ prop.className $"shrink-0 whitespace-nowrap {FontSizes.xs} {wordClass}"; prop.text word ]
            ]
        ]
        match value with
        | Some v ->
            Html.span [
                prop.className $"shrink-0 whitespace-nowrap {Fonts.mono} tabular-nums {FontSizes.sm} {toneClass}"
                prop.children [
                    Html.text $"{v} "
                    Html.span [ prop.ariaHidden true; prop.text "›" ]
                ]
            ]
        | None -> Html.span [ prop.className $"shrink-0 {toneClass}"; prop.text "›" ]
    ]

/// `overviewPickRowWith` mit einem Ton für Wort und Wert.
let overviewPickRow
    (page: OverviewPage)
    (testId: string)
    (action: string)
    (name: string)
    (word: string)
    (tone: NeedsYouTone)
    (value: string option)
    (onClick: unit -> unit)
    : ReactElement =
    overviewPickRowWith page testId action name word tone tone value onClick

/// Der Stand einer Prüfzeile in „Braucht dich“: lädt noch, erledigt mit Satz („✓ alles geprüft“) oder offen mit Zahl.
type OverviewCheck =
    | CheckPending
    | CheckDone of text: string
    | CheckOpen of count: int

/// Der Text eines offenen Falls: „<n> offen“; dahinter steht in der Zeile „›“ als Zeichen ohne Namen (`aria-hidden`).
let overviewOpenText (count: int) : string = $"{Money.formatCount count} offen"

/// Eine Prüfzeile in „Braucht dich“ mit Linie `border-subtle`: links das Wort 14 px `text-primary`, rechts der Stand
/// 13 px. Erledigt in `success-soft` (`overviewDoneClass`) ohne Knopf; offen „<n> offen ›“ in Gelb, die ganze Zeile ist
/// dann ein Knopf (`onOpen`); solange die Liste lädt, ein Platzhalter an der Stelle der Zahl. Gelb steht nie ohne Wort
/// (§2).
let overviewCheckRowWith
    (page: OverviewPage)
    (height: OverviewRowHeight)
    (testId: string)
    (label: string)
    (state: OverviewCheck)
    (onOpen: unit -> unit)
    : ReactElement =
    let labelElement = Html.span [ prop.className $"truncate {FontSizes.sm} {Colors.textPrimary}"; prop.text label ]
    match state with
    | CheckOpen count ->
        overviewRowButton page height testId false None None onOpen [
            labelElement
            Html.span [
                prop.className $"shrink-0 whitespace-nowrap {FontSizes.compact} {Colors.attention}"
                prop.children [
                    Html.text $"{overviewOpenText count} "
                    Html.span [ prop.ariaHidden true; prop.text "›" ]
                ]
            ]
        ]
    | CheckDone text ->
        Html.div [
            prop.custom ("data-testid", testId)
            prop.className $"{overviewRowShape} {overviewRowHeightClass height} {overviewRowExtra page}"
            prop.children [
                labelElement
                Html.span [ prop.className $"shrink-0 whitespace-nowrap {FontSizes.compact} {overviewDoneClass}"; prop.text text ]
            ]
        ]
    | CheckPending ->
        Html.div [
            prop.custom ("data-testid", testId)
            prop.className $"{overviewRowShape} {overviewRowHeightClass height} {overviewRowExtra page}"
            prop.children [ labelElement; Loading.amountSkeleton () ]
        ]

/// Eine Prüfzeile in „Braucht dich“ des Kassenbuchs, 44 px hoch („Zu prüfen“, „Ohne Kategorie“).
let overviewCheckRow (testId: string) (label: string) (state: OverviewCheck) (onOpen: unit -> unit) : ReactElement =
    overviewCheckRowWith LedgerOverview RowShort testId label state onOpen

/// Eine offene Zeile in „Braucht dich“ des Kassenbuchs mit einem Wort statt einer Zahl (ledger-qj7tk): links `label`
/// 14 px `text-primary`, gekürzt mit `title`, rechts „<word> ›“ 13 px in Gelb, 44 px hoch wie `overviewCheckRow` offen.
/// Die ganze Zeile ist ein Knopf („Kauf oder Verkauf · nicht zugeordnet“, je neues Papier „<Name> · neu“). `title`
/// trägt einen längeren Satz zur Zeile (oder `None`, dann zeigt das Label beim Zeigen seinen ganzen Text).
let overviewWordRow (testId: string) (label: string) (word: string) (title: string option) (onClick: unit -> unit) : ReactElement =
    overviewRowButton LedgerOverview RowShort testId false None title onClick [
        Html.span [
            yield! Truncate.props $"{FontSizes.sm} {Colors.textPrimary}" (title |> Option.defaultValue label)
            prop.text label
        ]
        Html.span [
            prop.className $"shrink-0 whitespace-nowrap {FontSizes.compact} {Colors.attention}"
            prop.children [
                Html.text $"{word} "
                Html.span [ prop.ariaHidden true; prop.text "›" ]
            ]
        ]
    ]

/// Eine Kontozeile in „Braucht dich“ des Kassenbuchs: „<Konto> weicht ab ›“ in Gelb, die Zeile wählt das Konto.
let overviewAccountRow (name: string) (onClick: unit -> unit) : ReactElement =
    overviewPickRow LedgerOverview "overview-deviating-account" "Konto wählen" name "weicht ab" NeedsAttention None onClick

/// Eine Bankzeile im Abschnitt „Abruf“, 32 px hoch, 13 px: links der Name `text-secondary`, rechts die Zeit
/// `text-primary`.
let overviewFetchRow (bank: string) (at: string) : ReactElement =
    Html.div [
        prop.custom ("data-testid", "overview-fetch-row")
        prop.className $"flex h-8 items-center justify-between gap-3 {FontSizes.compact}"
        prop.children [
            Html.span [ prop.className Colors.textSecondary; prop.text bank ]
            Html.span [ prop.className $"whitespace-nowrap {Colors.textPrimary}"; prop.text at ]
        ]
    ]

// ============================================
// Übersicht im Budget-Panel (budgeting-me13q, Skizze „Auge führen“, „Budget am PC, nichts gewählt“)
// ============================================

/// Inhalt des Budget-Panels ohne gewählte Kategorie, in der Hülle `panelWith` des Aufrufers: Innenabstand 20 × 24 px,
/// zwischen den Blöcken 20 px, scrollt in sich.
let budgetOverview (children: ReactElement list) : ReactElement =
    Html.div [
        prop.custom ("data-testid", "budget-panel-overview")
        prop.className "flex min-h-0 flex-1 flex-col gap-5 overflow-y-auto px-6 py-5"
        prop.children children
    ]

/// Kopf der Budget-Übersicht: der gezeigte Monat in der Display-Schrift 600, 18 px (`FontSizes.resultTitle`), darunter
/// `note` 12 px `text-muted` („Keine Kategorie gewählt“). Kein Heading: der Name der Kategorie bleibt das einzige `h2`
/// im Panel.
let budgetOverviewHead (month: string) (note: string) : ReactElement =
    Html.div [
        prop.custom ("data-testid", "budget-overview-head")
        prop.children [
            Html.div [ prop.className $"{Fonts.display} {FontSizes.resultTitle} font-semibold {Colors.textPrimary}"; prop.text month ]
            Html.div [ prop.className $"{FontSizes.xs} {Colors.textMuted}"; prop.text note ]
        ]
    ]

/// Abschnitt „Braucht dich“ der Budget-Übersicht, Kopf wie ein Gruppenkopf der ruhigen Liste (`overviewSection`).
let needsYouSection (children: ReactElement list) : ReactElement =
    overviewSection "budget-needs-you" "Braucht dich" children

/// Eine Kategorie-Zeile in „Braucht dich“ des Budgets: Name, `word` im Ton `wordTone` („überzogen“, „fehlt“), rechts
/// `value` in Mono im Ton `valueTone` mit „ ›“; die Zeile wählt die Kategorie. Zwei Töne nur für zwei Zustände in einer
/// Zeile (§2): „ohne Kategorie“ in `attention`, der Betrag in `error`.
let needsYouCategoryRow
    (name: string)
    (word: string)
    (wordTone: NeedsYouTone)
    (valueTone: NeedsYouTone)
    (value: string)
    (onClick: unit -> unit)
    : ReactElement =
    overviewPickRowWith BudgetOverview "needs-you-category" "Kategorie wählen" name word wordTone valueTone (Some value) onClick

/// „Targets prüfen“ in „Braucht dich“ des Budgets, 48 px hoch: rechts „<n> offen ›“ in `attention` wie die Prüfzeilen
/// des Kassenbuchs (Gelb nie ohne Wort, §2).
let needsYouCheckRow (label: string) (count: int) (onClick: unit -> unit) : ReactElement =
    overviewCheckRowWith BudgetOverview RowTall "needs-you-check" label (CheckOpen count) onClick

/// „Alle <n> mit Fehlbetrag ›“ in „Braucht dich“: Textzeile 14 px in `text-secondary` ohne Betrag, 48 px hoch, ein Knopf.
let needsYouAllRow (text: string) (onClick: unit -> unit) : ReactElement =
    overviewRowButton BudgetOverview RowTall "needs-you-all" true None None onClick [
        Html.span [
            prop.className "truncate"
            prop.children [
                Html.text $"{text} "
                Html.span [ prop.ariaHidden true; prop.text "›" ]
            ]
        ]
    ]

/// Nichts offen in „Braucht dich“: der Satz 14 px in `success-soft` (`overviewDoneClass`) unter dem Kopf, ohne Linie und ohne
/// Knopf.
let needsYouNothing (text: string) : ReactElement =
    Html.div [
        prop.custom ("data-testid", "needs-you-nothing")
        prop.className $"py-1 {FontSizes.sm} {overviewDoneClass}"
        prop.text text
    ]

/// Der Hinweis unten in der Budget-Übersicht: ein Satz 12 px `text-muted`.
let budgetOverviewHint () : ReactElement =
    Html.p [
        prop.className ListRoles.muted
        prop.text "Eine Kategorie in der Liste wählen, um Geld, Buchungen, Historie und Target zu sehen."
    ]

/// Der scrollende Bereich unter dem Kopf (Hinweisleiste, Felder, Historie).
let scrollBody (children: ReactElement list) : ReactElement =
    Html.div [
        prop.className "min-h-0 flex-1 overflow-y-auto"
        prop.children children
    ]

// ============================================
// Kopf
// ============================================

/// Klassen des Betrags im Kopf: Mono, ein Eingang 600 in `success-soft`, eine Ausgabe 500 neutral; gedämpft für eine
/// Buchung, die nicht mehr zählt (Lesezustand).
let amountClass (value: decimal) (muted: bool) : string =
    // Farbe aus dem Ton der Buchung (ADR 0049 Nachtrag 2026-12-14, ledger-gssdy): ein Eingang in `success-soft`, eine
    // Ausgabe 500 neutral (ADR 0049 Nachtrag 2026-12-14). Gesperrt (gelöscht) gedämpft, nie grün.
    match muted, Money.entryTone value false with
    | true, _ -> $"font-mono font-semibold tabular-nums whitespace-nowrap text-xl md:text-2xl {Colors.textMuted}"
    | false, Money.Incoming -> $"font-mono font-semibold tabular-nums whitespace-nowrap text-xl md:text-2xl {Colors.successSoft}"
    | false, _ -> $"font-mono font-medium tabular-nums whitespace-nowrap text-xl md:text-2xl {Colors.textPrimary}"

/// Der Betrag im Kopf mit „+“ vor einem Eingang, in der Farbe aus `amountClass`.
let amount (value: decimal) (currency: string) (muted: bool) : ReactElement =
    Html.span [
        prop.custom ("data-testid", "detail-amount")
        prop.className (amountClass value muted)
        prop.text (Money.entryAmountText value currency)
    ]

/// Der Betrag im Kopf als Knopf (ledger-m7mye, ADR 0092, Prototyp Version 17): derselbe Betrag wie
/// `amount`, dahinter der Pfeil `›`; ein Tipp öffnet das Sheet "Betrag". Trefferfläche mindestens
/// 44 px hoch (am Handy 48 px über `TouchTargets.mobileMinHeight`). Der Name nennt Aktion und
/// Betrag ("Betrag bearbeiten, -42,80 €"), damit der Screenreader den Betrag nicht verliert.
/// `onClick = None` sperrt den Knopf vorübergehend (etwa solange ein Aufruf läuft): `aria-disabled`,
/// ohne Wirkung und ohne Hover, der Pfeil gedämpft wie beim gesperrten `pickerArrow` (`opacity-40`).
/// Der Fokus bleibt, deshalb kein `disabled`.
/// `lockedHint`: gesperrt, solange daneben eine andere Eingabe offen ist (ledger-t5qsd): der ganze Knopf gedämpft wie
/// `rowAction`, ohne Wirkung, der Grund als `title`; der Name bleibt.
let amountButton (value: decimal) (currency: string) (label: string) (lockedHint: string option) (onClick: (unit -> unit) option) : ReactElement =
    let name = $"{label}, {Money.entryAmountText value currency}"
    let held = lockedHint.IsSome
    let disabled = held || onClick.IsNone
    Html.button [
        prop.type'.button
        prop.custom ("data-testid", "detail-amount-edit")
        prop.ariaLabel name
        prop.title (lockedHint |> Option.defaultValue name)
        prop.custom ("aria-disabled", (if disabled then "true" else "false"))
        prop.className (
            $"-ml-1 inline-flex {TouchTargets.mobileMinHeight} md:min-h-11 items-center gap-2 rounded-lg px-1 " +
            "transition-colors touch-manipulation " +
            (if disabled then "cursor-not-allowed" else "hover:bg-surface-hover") +
            (if held then " opacity-40" else "")
        )
        prop.onClick (fun e ->
            e.stopPropagation ()
            if not disabled then onClick |> Option.iter (fun click -> click ()))
        prop.children [
            amount value currency false
            Html.span [
                prop.className (Colors.textMuted + (if disabled && not held then " opacity-40" else ""))
                prop.ariaHidden true
                prop.children [ Icons.chevronRight Icons.SM Icons.Default ]
            ]
        ]
    ]

/// Ein gesperrter Betrag im Kopf: der Betrag ohne Knopf, darunter der Grund wie bei der Kategorie
/// (`fieldLockHint`), links bündig unter dem Betrag.
let amountLocked (value: decimal) (currency: string) (muted: bool) (reason: string) : ReactElement =
    Html.div [
        prop.children [
            amount value currency muted
            Html.p [
                prop.custom ("data-testid", "detail-amount-lock-hint")
                prop.className $"mt-1 {ListRoles.muted}"
                prop.text reason
            ]
        ]
    ]

/// Schließen rechts im Kopf; `label` ist der Name für den Screenreader („Detail schließen“, „Aufteilen schließen“,
/// „Formular schließen“), `testId` die Test-Id. `locked` sperrt den Knopf per `aria-disabled` (kein `disabled`, der
/// Fokus bleibt erreichbar): gedämpft, ohne Hover, ein Klick tut nichts (§5 Detail).
let private closeButton (label: string) (testId: string) (locked: bool) (onClose: unit -> unit) : ReactElement =
    Html.button [
        prop.type'.button
        prop.ariaLabel label
        prop.title "Schließen"
        prop.custom ("data-testid", testId)
        if locked then prop.ariaDisabled true
        prop.className (
            $"-mr-2 inline-flex {TouchTargets.mobileSquare} md:h-11 md:w-11 shrink-0 items-center justify-center rounded-xl " +
            $"{Colors.textSecondary} transition-colors touch-manipulation " +
            (if locked then "opacity-40 cursor-not-allowed" else "hover:bg-surface-hover hover:text-text-primary")
        )
        prop.onClick (fun _ -> if not locked then onClose ())
        prop.children [ Icons.x Icons.SM Icons.Default ]
    ]

/// Rückweg oben im Panel (design-system-y63wj, Skizze „Kassenbuch am PC, Buchung gewählt“): eine Zeile, links ein
/// Knopf „‹ <label>“ (36 px hoch, Rand `border`, 13 px im Akzent, weil er navigiert, §2), rechts Schließen mit `Icons.x`
/// in `text-secondary` (36 × 36 px, `closeLabel` als Name für den Screenreader, endet wie bei den anderen
/// Schließen-Knöpfen auf „schließen“, etwa „Panel schließen“). Beide rufen `onBack`. Das Zeichen „‹“ ist nur Bild und
/// gehört nicht zum Namen des Knopfs. Am Handy wird
/// der Baustein nicht eingesetzt (dort schließt das Sheet); unter `md` gilt trotzdem das Mindestmaß 48 px.
/// Die Schließen-Knöpfe von `titleHead`, `sheetHead` und `formHead` bleiben daneben bestehen.
let backRow (label: string) (closeLabel: string) (onBack: unit -> unit) : ReactElement =
    Html.div [
        prop.className "flex items-center justify-between gap-3 px-4 pt-3.5 pb-1"
        prop.children [
            Html.button [
                prop.type'.button
                prop.custom ("data-testid", "detail-back")
                prop.className (
                    $"inline-flex items-center gap-1 {TouchTargets.mobileMinHeight} md:min-h-0 md:h-9 pl-2 pr-3 rounded-lg border " +
                    $"{Borders.default'} {FontSizes.compact} {Colors.accent} whitespace-nowrap transition-colors " +
                    "touch-manipulation hover:bg-surface-hover"
                )
                prop.onClick (fun _ -> onBack ())
                prop.children [
                    Html.span [ prop.ariaHidden true; prop.text "‹" ]
                    Html.span [ prop.text label ]
                ]
            ]
            Html.button [
                prop.type'.button
                prop.ariaLabel closeLabel
                prop.title "Schließen"
                prop.custom ("data-testid", "detail-back-close")
                prop.className (
                    $"-mr-2 md:mr-0 inline-flex {TouchTargets.mobileSquare} md:h-9 md:w-9 shrink-0 items-center justify-center " +
                    $"rounded-lg {Colors.textSecondary} transition-colors touch-manipulation hover:bg-surface-hover hover:text-text-primary"
                )
                prop.onClick (fun _ -> onBack ())
                prop.children [ Icons.x Icons.SM Icons.Default ]
            ]
        ]
    ]


/// Ton eines Knopfs im Fuß eines Panels (`panelButton`).
type PanelButtonTone =
    /// Gefüllt im Akzent, Text dunkel und halbfett („Speichern“).
    | PanelLead
    /// Rand `border-strong` ohne Fläche, Text `text-primary` normal („Abbrechen“, „Bearbeiten“).
    | PanelPlain
    /// Wie `PanelLead`, aber 36 px hoch: Hauptknopf im Kopf der Seite Steckbriefe („+ Steckbrief“, Skizze `Main.dc.html`).
    | PageHeadLead
    /// Textknopf ohne Rand und Fläche in `error`, 38 px hoch, unterstrichen beim Hover: „Löschen“ rechts im Fuß des
    /// Formulars eines Steckbriefs (Skizze `Main.dc.html`, eine Rückfrage folgt).
    | PanelDanger
    /// Die Handy-Form von `PanelDanger` am Ende des Formulars im Sheet: 48 px hoch, 16 px, links ausgerichtet
    /// („Steckbrief löschen“, Skizze `HandyBearbeiten.dc.html`).
    | SheetDanger

/// Knopf im Fuß des Panels der Steckbriefe (factsheets-rxszj, Skizze der Steckbriefe): 38 px hoch (`PageHeadLead` im
/// Kopf der Seite 36 px, `SheetDanger` im Sheet 48 px), Radius 8 px, 14 px, ohne Glow. `busy`: der Aufruf läuft, wie
/// `Button.view` mit `IsBusy` (§5): Spinner vor dem Text, `aria-busy` und `aria-disabled`, kein Hover, ein Klick tut
/// nichts, der Fokus bleibt. `disabled`: eine fremde Sperre. Speichern und Abbrechen stehen nur im Panel ab 1024 px; am
/// Handy im Kopf des Sheets (`BottomSheet.headAction`).
let panelButton (tone: PanelButtonTone) (label: string) (busy: bool) (disabled: bool) (onClick: unit -> unit) : ReactElement =
    Html.button [
        prop.type'.button
        if busy then prop.ariaBusy true
        if busy then prop.ariaDisabled true
        prop.disabled (disabled && not busy)
        prop.onClick (fun _ -> if not busy then onClick ())
        prop.className (
            "inline-flex items-center gap-1.5 aria-disabled:cursor-wait disabled:opacity-50 "
            + (match tone with
               | PanelLead -> $"h-[38px] rounded-[8px] px-4 {FontSizes.sm} {FontWeights.semibold} {Backgrounds.accent} {Colors.onAccent}"
               | PageHeadLead -> $"h-9 rounded-[8px] px-3.5 {FontSizes.sm} {FontWeights.semibold} {Backgrounds.accent} {Colors.onAccent}"
               | PanelPlain -> $"h-[38px] rounded-[8px] border {Borders.strong} bg-transparent px-3.5 {FontSizes.sm} {FontWeights.regular} {Colors.textPrimary}"
               | PanelDanger -> $"h-[38px] px-2.5 {FontSizes.sm} {Colors.error}"
               | SheetDanger -> $"{TouchTargets.alwaysMinHeight} self-start px-1 {FontSizes.body} {Colors.error}")
            // Beschäftigt ohne Hover: ein Klick tut nichts, er soll nicht danach aussehen (wie `Button.variantClassFor`).
            + (if busy then ""
               else
                   match tone with
                   | PanelLead | PageHeadLead -> " hover:brightness-110"
                   | PanelPlain -> " hover:bg-surface-hover"
                   | PanelDanger -> " hover:underline"
                   | SheetDanger -> "")
        )
        prop.children [
            if busy then Html.span [ prop.className "proto-spinner sm" ]
            Html.span [ prop.text label ]
        ]
    ]

/// Leiser Rückweg oben im Panel (factsheets-rxszj, Skizze der Steckbriefe, Panel „Steckbrief gewählt“): links ein
/// Textknopf „‹ <label>“ ohne Rand, 36 px hoch, 14 px in `text-secondary`, rechts Schließen mit `Icons.x` (36 × 36 px,
/// `closeLabel` als Name). Beide rufen `onBack`. Nur im Panel ab 1024 px; am Handy schließt das Sheet.
let quietBackRow (label: string) (closeLabel: string) (onBack: unit -> unit) : ReactElement =
    Html.div [
        prop.className "flex items-center justify-between gap-3 pl-2 pr-3 pt-2.5"
        prop.children [
            Html.button [
                prop.type'.button
                prop.custom ("data-testid", "detail-back")
                prop.className $"inline-flex h-9 items-center gap-1 rounded-lg px-2 {FontSizes.sm} {Colors.textSecondary} whitespace-nowrap transition-colors hover:text-text-primary"
                prop.onClick (fun _ -> onBack ())
                prop.children [
                    Html.span [ prop.ariaHidden true; prop.text "‹" ]
                    Html.span [ prop.text label ]
                ]
            ]
            Html.button [
                prop.type'.button
                prop.ariaLabel closeLabel
                prop.title "Schließen"
                prop.custom ("data-testid", "detail-back-close")
                prop.className $"inline-flex h-9 w-9 shrink-0 items-center justify-center rounded-lg {Colors.textSecondary} transition-colors hover:bg-surface-hover hover:text-text-primary"
                prop.onClick (fun _ -> onBack ())
                prop.children [ Icons.x Icons.SM Icons.Default ]
            ]
        ]
    ]
/// Wie `titleHead`, die Unterzeile aus eigenen Elementen, etwa mit Teilen in Mono („WKN <wkn> · ISIN <isin>“ im Detail
/// einer Position, ledger-qj7tk).
let titleHeadWith (title: string) (muted: bool) (subtitle: ReactElement list) (onClose: (unit -> unit) option) : ReactElement =
    Html.div [
        prop.className "flex items-start justify-between gap-3 px-4 pt-3.5 pb-2"
        prop.children [
            Html.div [
                prop.className "min-w-0"
                prop.children [
                    Html.h2 [
                        prop.custom ("data-testid", "detail-title")
                        prop.className (
                            $"break-words {FontSizes.lg} font-semibold "
                            + (if muted then Colors.textMuted else Colors.textPrimary)
                        )
                        prop.text title
                    ]
                    Html.p [
                        prop.custom ("data-testid", "detail-subtitle")
                        prop.className $"mt-0.5 {FontSizes.xs} {Colors.textMuted}"
                        prop.children subtitle
                    ]
                ]
            ]
            match onClose with
            | Some close -> closeButton "Detail schließen" "detail-close" false close
            | None -> ()
        ]
    ]

/// Der Kopf des Details im Panel (ledger-zfj78, Prototyp Version 17 `sh-head`): der Payee als Titel (17 px
/// halbfett, gedämpft ohne Payee), darunter „<Tag> · <Konto>“ gedämpft, rechts Schließen. Im Sheet stellt
/// `BottomSheet.view` denselben Kopf (Titel und Unterzeile). Der Titel trägt `data-testid="detail-title"`.
let titleHead (title: string) (muted: bool) (subtitle: string) (onClose: (unit -> unit) option) : ReactElement =
    titleHeadWith title muted [ Html.text subtitle ] onClose

/// Der Kopf eines Panels, das unter 1024 px ein Sheet ist (Sheet „Minus ausgleichen“, budgeting-q8m4z): Titel und
/// Unterzeile wie im Kopf von `BottomSheet` (Titel in der Display-Schrift 17 px halbfett, Unterzeile 13 px in
/// `text-secondary`, bricht um), rechts derselbe Schließen-Knopf 44 px wie `titleHead` mit `closeLabel` als Namen. Ohne
/// `subtitle` steht der Titel mittig neben dem Knopf (Panels unter Kategorien und Targets prüfen, budgeting-wnkgj).
/// `closing = true` (das Formular speichert) setzt `aria-disabled`, ein Klick wirkt nicht.
let sheetHead (title: string) (subtitle: string option) (closeLabel: string) (testId: string) (closing: bool) (onClose: unit -> unit) : ReactElement =
    let align = if subtitle.IsSome then "items-start" else "items-center"
    Html.div [
        prop.className $"flex {align} justify-between gap-3 px-4 pt-3.5 pb-2"
        prop.children [
            Html.div [
                prop.className "min-w-0"
                prop.children [
                    Html.h2 [
                        prop.className $"break-words {Fonts.display} {FontSizes.sheetTitle} font-semibold {Colors.textPrimary}"
                        prop.text title
                    ]
                    match subtitle with
                    | Some text -> Html.p [ prop.className $"mt-0.5 {FontSizes.compact} {Colors.textSecondary}"; prop.text text ]
                    | None -> ()
                ]
            ]
            closeButton closeLabel testId closing onClose
        ]
    ]

/// Der Kopf eines Formulars im Panel („Neue Buchung“, ledger-zf6zg): derselbe Kopf wie `titleHead`, ohne
/// Unterzeile und ohne Linie darunter. Titel 17 px halbfett, rechts derselbe Schließen-Knopf mit `closeLabel` als
/// Namen und `data-testid="capture-close"`. `closing = true` (während das Formular speichert) setzt `aria-disabled`.
let formHead (title: string) (closeLabel: string) (closing: bool) (onClose: unit -> unit) : ReactElement =
    Html.div [
        // Ohne Unterzeile steht der Titel mittig neben dem Knopf.
        prop.className "flex items-center justify-between gap-3 px-4 pt-3.5 pb-2"
        prop.children [
            Html.h2 [
                prop.className $"min-w-0 break-words {FontSizes.lg} font-semibold {Colors.textPrimary}"
                prop.text title
            ]
            closeButton closeLabel "capture-close" closing onClose
        ]
    ]

/// Der Kopf eines Formulars im Panel der Steckbriefe (factsheets-rxszj, Skizze `Main.dc.html`, „Neuer Steckbrief“ und
/// „Steckbrief bearbeiten“): Titel in der Display-Schrift 17 px halbfett wie der Kopf eines Sheets, rechts Schließen
/// mit `Icons.x` 36 × 36 px in `text-secondary` wie bei `quietBackRow`, `closeLabel` als Name. `closing = true` (das
/// Formular speichert oder löscht) setzt `aria-disabled` und dämpft den Knopf, ein Klick wirkt nicht. Nur im Panel ab
/// 1024 px; am Handy stellt `BottomSheet.withHead` den Kopf.
let panelFormHead (title: string) (closeLabel: string) (closing: bool) (onClose: unit -> unit) : ReactElement =
    Html.div [
        prop.className "flex items-center gap-3 pl-5 pr-3 pt-3.5 pb-1.5"
        prop.children [
            Html.h2 [
                prop.className $"min-w-0 flex-1 truncate {Fonts.display} {FontSizes.sheetTitle} {FontWeights.semibold} {Colors.textPrimary}"
                prop.title title
                prop.text title
            ]
            Html.button [
                prop.type'.button
                prop.ariaLabel closeLabel
                prop.title "Schließen"
                prop.custom ("data-testid", "panel-form-close")
                if closing then prop.ariaDisabled true
                prop.className (
                    $"inline-flex h-9 w-9 shrink-0 items-center justify-center rounded-lg {Colors.textSecondary} transition-colors "
                    + (if closing then "opacity-40 cursor-not-allowed" else "hover:bg-surface-hover hover:text-text-primary")
                )
                prop.onClick (fun _ -> if not closing then onClose ())
                prop.children [ Icons.x Icons.SM Icons.Default ]
            ]
        ]
    ]

/// Der Kopf über dem Split-Editor: Betrag, Unterzeile und der Schließen-Knopf. Schließen führt zurück ins Detail
/// (ledger-hme9k) und heißt für den Screenreader „Aufteilen schließen“.
let head
    (amountElement: ReactElement)
    (subtitle: string)
    (onClose: (unit -> unit) option)
    : ReactElement =
    Html.div [
        prop.className $"flex items-start justify-between gap-3 px-4 py-4 border-b {Borders.subtle}"
        prop.children [
            Html.div [
                prop.className "min-w-0"
                prop.children [
                    amountElement
                    Html.p [
                        prop.className $"mt-1.5 {FontSizes.xs} {Colors.textMuted}"
                        prop.text subtitle
                    ]
                ]
            ]
            match onClose with
            | Some close -> closeButton "Aufteilen schließen" "detail-close" false close
            | None -> ()
        ]
    ]

// ============================================
// Hinweisleiste mit Grund und Aktion
// ============================================

/// Ton der Hinweisleiste nach Farbrolle (ADR 0087): Rot ein Fehler, Gelb braucht dich, Grau ein Stand ohne Wertung.
type NoticeTone =
    /// Rot: ein abgelehnter Befehl („Kategorie nicht geändert“, ledger-y73w7).
    | NoticeRed
    /// Gelb: braucht dich, kein Fehler, auf jeder Seite.
    | NoticeYellow
    /// Grau: ein Stand ohne Wertung, etwa eine gelöschte, verworfene oder zusammengelegte Buchung (ledger-k2p9w).
    | NoticeNeutral

/// Die Aktion einer Hinweisleiste; `Busy` zeigt den eigenen Lauf und sperrt sie, `Disabled` sperrt sie
/// ohne Spinner, etwa solange ein anderer Aufruf läuft.
type NoticeAction = {
    Label: string
    Busy: bool
    Disabled: bool
    OnClick: unit -> unit
}

type NoticeProps = {
    Tone: NoticeTone
    /// Das Wort im Badge, z. B. "Vielleicht doppelt".
    Badge: string
    Reason: string
    Action: NoticeAction option
}

/// Die Hinweisleiste direkt unter dem Kopf: ein Badge, der Grund darunter und, wenn eine
/// Aktion wirkt, genau diese eine. Die Fläche ist nur getönt (ADR 0049), die Aufmerksamkeit
/// trägt das Badge.
let notice (props: NoticeProps) : ReactElement =
    let surface, variant, badgeClass =
        match props.Tone with
        // Das Badge ohne eigene Füllung: Rot auf zwei roten Tönungen käme am Handy nur auf 4,3:1 (`contrast-guard`).
        | NoticeRed -> "bg-error/[0.07]", Badge.Error, Some "bg-transparent!"
        | NoticeYellow -> "bg-attention/[0.07]", Badge.Warning, None
        // Grau mit der Tönung von `Badge.Neutral`: `bg-surface-elevated` war am Handy die Fläche des Sheets selbst
        // und die Leiste damit unsichtbar.
        | NoticeNeutral -> "bg-text-muted/10", Badge.Neutral, None

    Html.div [
        prop.role (if props.Tone = NoticeRed then "alert" else "status")
        prop.custom ("data-testid", "detail-notice")
        prop.className $"px-4 py-3 border-b {Borders.subtle} {surface}"
        prop.children [
            Badge.view { Badge.defaultProps with Text = props.Badge; Variant = variant; Size = Badge.Small; ClassName = badgeClass }
            Html.p [
                prop.className $"mt-2 {FontSizes.xs} {Colors.textSecondary} leading-normal"
                prop.text props.Reason
            ]
            match props.Action with
            | Some action ->
                Html.div [
                    prop.className "mt-3"
                    prop.children [
                        Button.view {
                            Button.defaultProps with
                                Text = action.Label
                                Variant = Button.Secondary
                                Size = Button.Small
                                IsBusy = action.Busy
                                IsDisabled = action.Disabled
                                OnClick = action.OnClick
                        }
                    ]
                ]
            | None -> ()
        ]
    ]

// ============================================
// Felder
// ============================================

/// Eine Feldzeile: Bezeichnung links, Wert rechts, optional ein Knopf dahinter
/// (Filter-Knopf, ab v2 der Pfeil des Kategorie-Pickers). `testId` benennt die Zeile. `heldBy`: daneben ist eine andere
/// Eingabe offen (ledger-t5qsd), die Zeile nennt den Grund als `title` und wirkt nicht. Den Wert gibt der Aufrufer dann in
/// `text-muted` (lesbar, keine Deckkraft), und was dahinter steht („alle zeigen“, Pfeil), sperrt er selbst.
let fieldRowHeld
    (heldBy: string option)
    (onClick: (unit -> unit) option)
    (testId: string)
    (label: string)
    (value: ReactElement)
    (trailing: ReactElement option)
    : ReactElement =
    Html.div [
        prop.custom ("data-testid", testId)
        prop.className (
            $"flex min-h-14 items-center gap-3 px-4 detail-inset detail-line py-2 border-b {Borders.subtle}"
            + (if heldBy.IsSome then " cursor-not-allowed" elif onClick.IsSome then " cursor-pointer" else "")
        )
        match heldBy with
        | Some reason -> prop.title reason
        | None -> ()
        match onClick with
        | Some click when heldBy.IsNone ->
            prop.onClick (fun _ -> click ())
            // Ein offenes Popover schließt bei einem Mausdruck außerhalb. Gehört der Druck zu
            // dieser Zeile, soll der Klick es schalten und nicht erst schließen und neu öffnen.
            prop.onMouseDown (fun e -> e.stopPropagation ())
        | _ -> ()
        prop.children [
            Html.span [ prop.className $"shrink-0 {FontSizes.sm} {Colors.textMuted}"; prop.text label ]
            Html.div [
                prop.className "flex min-w-0 flex-1 items-center justify-end gap-1 text-right"
                prop.children [
                    value
                    match trailing with
                    | Some button -> button
                    | None -> ()
                ]
            ]
        ]
    ]

/// `fieldRowHeld` ohne Sperre.
let fieldRowWith onClick testId label value trailing : ReactElement =
    fieldRowHeld None onClick testId label value trailing

let fieldRow (testId: string) (label: string) (value: ReactElement) (trailing: ReactElement option) : ReactElement =
    fieldRowWith None testId label value trailing

/// Eine Feldzeile mit zwei Zeilen rechts (ledger-qj7tk, Detail einer Position): oben `value`, darunter `detail`, beide
/// rechtsbündig untereinander („98,46 €“ über „18.12. 17:30“). Bezeichnung und Zeile wie `fieldRow`.
let fieldRowStacked (testId: string) (label: string) (value: ReactElement) (detail: ReactElement) : ReactElement =
    Html.div [
        prop.custom ("data-testid", testId)
        prop.className $"flex min-h-14 items-center gap-3 px-4 detail-inset detail-line py-2 border-b {Borders.subtle}"
        prop.children [
            Html.span [ prop.className $"shrink-0 {FontSizes.sm} {Colors.textMuted}"; prop.text label ]
            Html.div [
                prop.className "flex min-w-0 flex-1 flex-col items-end text-right"
                prop.children [ value; detail ]
            ]
        ]
    ]

/// Der Pfeil neben einem Feld, der eine Auswahl öffnet (Kategorie-Picker, ledger-sfab0).
/// `lockedHint`: gesperrt, der Knopf ist gedämpft, wirkt nicht und nennt den Grund als
/// Tooltip. Die Trefferfläche ist mindestens 44 px hoch.
let pickerArrow (label: string) (isOpen: bool) (lockedHint: string option) (onClick: unit -> unit) : ReactElement =
    let locked = lockedHint.IsSome
    Html.button [
        prop.type'.button
        prop.title (lockedHint |> Option.defaultValue label)
        prop.ariaLabel (lockedHint |> Option.defaultValue label)
        prop.custom ("aria-disabled", (if locked then "true" else "false"))
        prop.custom ("aria-expanded", (if isOpen then "true" else "false"))
        prop.custom ("data-testid", "detail-category-arrow")
        prop.className (
            $"inline-flex {TouchTargets.mobileSquare} md:h-11 md:w-8 shrink-0 items-center justify-center rounded-lg {Colors.textMuted} transition-colors touch-manipulation "
            + (if locked then "opacity-40 cursor-not-allowed" else "hover:text-text-primary hover:bg-surface-hover")
        )
        prop.onMouseDown (fun e -> e.stopPropagation ())
        prop.onClick (fun e ->
            e.stopPropagation ()
            if not locked then onClick ())
        prop.children [ Icons.chevronRight Icons.SM Icons.Default ]
    ]

/// Der Pfeil `›` neben einem Feld, das eine eigene Auswahl öffnet, die den Inhalt ersetzt (Payee,
/// ledger-fxt09). Gleiche Trefferfläche und Sperre wie `pickerArrow`; `testId` benennt den Knopf.
let forwardArrow (testId: string) (label: string) (lockedHint: string option) (onClick: unit -> unit) : ReactElement =
    let locked = lockedHint.IsSome
    Html.button [
        prop.type'.button
        prop.title (lockedHint |> Option.defaultValue label)
        prop.ariaLabel (lockedHint |> Option.defaultValue label)
        prop.custom ("aria-disabled", (if locked then "true" else "false"))
        prop.custom ("data-testid", testId)
        prop.className (
            $"inline-flex {TouchTargets.mobileSquare} md:h-11 md:w-8 shrink-0 items-center justify-center rounded-lg {Colors.textMuted} transition-colors touch-manipulation "
            + (if locked then "opacity-40 cursor-not-allowed" else "hover:text-text-primary hover:bg-surface-hover")
        )
        prop.onMouseDown (fun e -> e.stopPropagation ())
        prop.onClick (fun e ->
            e.stopPropagation ()
            if not locked then onClick ())
        prop.children [ Icons.chevronRight Icons.SM Icons.Default ]
    ]

/// Ein unsichtbarer Platzhalter in der Breite des Pfeils: eine Feldzeile ohne Klick („Kategorie“ auf einem Konto
/// außerhalb des Budgets, ledger-hhgab) hält damit ihren Wert bündig mit den Zeilen mit Pfeil.
let pickerArrowSpacer () : ReactElement =
    Html.span [ prop.className $"{TouchTargets.mobileSquare} md:h-11 md:w-8 shrink-0"; prop.ariaHidden true ]

/// Der Wert einer Feldzeile als Text; `className` trägt die Farbe (Kategorie) oder
/// `Colors.textMuted` für einen Platzhalter.
let valueText (className: string) (text: string) : ReactElement =
    Html.span [
        prop.className ($"min-w-0 break-words {FontSizes.sm} " + className)
        prop.text text
    ]

/// Ein externer Link im Buchungs-Detail (ledger-rjhwp, geordnet nach Prototyp Version 17 `orderLink` in
/// ledger-zfj78): links der Titel („Bestellung bei Amazon“) klein und gedämpft, darunter die Nummer in Mono, rechts
/// „öffnen“ im Akzent mit Pfeil nach außen. Die ganze Zeile ist der Link und öffnet in einem neuen Tab; am Handy
/// mindestens 52 px hoch wie die Feldzeilen. Dieselbe Form wie `ReviewCard.linkRow` mit dem Rand des Details.
let externalLinkRow (title: string) (detail: string option) (url: string) : ReactElement =
    Html.a [
        prop.key url
        prop.custom ("data-testid", "detail-external-link")
        prop.href url
        prop.target "_blank"
        prop.rel "noopener noreferrer"
        prop.className (
            $"flex min-h-14 w-full items-center justify-between gap-3 border-b {Borders.subtle} px-4 detail-inset detail-line py-2 "
            + "touch-manipulation hover:bg-surface-hover"
        )
        prop.children [
            Html.span [
                prop.className "flex min-w-0 flex-col"
                prop.children [
                    Html.span [ prop.className $"{FontSizes.xs} {Colors.textMuted}"; prop.text title ]
                    match detail with
                    | Some d -> Truncate.text $"{FontSizes.xs} {Fonts.mono} {Colors.textMuted}" d
                    | None -> ()
                ]
            ]
            Html.span [
                prop.className $"inline-flex shrink-0 items-center gap-1 text-base md:text-sm {Colors.accent}"
                prop.children [ Html.span [ prop.text "öffnen" ]; Icons.externalLink Icons.XS Icons.Accent ]
            ]
        ]
    ]

/// Ein Angebot unter einer Feldzeile, nach einer Änderung (ledger-hg5m5, „Regel für „Rewe“ anlegen?“): die Frage
/// gedämpft, rechts ein kleiner Zweitknopf, der das Angebot annimmt, und ein ×, das es ausblendet. Steht in Panel
/// und Sheet gleich. `dismissLabel` benennt das ×, nicht „Schließen“: das Sheet hat schon einen Knopf so.
let offerRow
    (testId: string)
    (text: string)
    (acceptLabel: string)
    (onAccept: unit -> unit)
    (dismissLabel: string)
    (onDismiss: unit -> unit)
    : ReactElement =
    Html.div [
        prop.custom ("data-testid", testId)
        prop.className $"flex items-center gap-2 px-4 detail-inset detail-line py-2 border-b {Borders.subtle}"
        prop.children [
            Html.p [
                prop.className $"min-w-0 flex-1 {FontSizes.sm} {Colors.textSecondary}"
                prop.text text
            ]
            Button.view {
                Button.defaultProps with
                    Text = acceptLabel
                    Variant = Button.Secondary
                    Size = Button.Small
                    OnClick = onAccept
            }
            Button.view {
                Button.defaultProps with
                    Icon = Some (Icons.x Icons.SM Icons.Default)
                    Variant = Button.Ghost
                    Size = Button.Small
                    AriaLabel = Some dismissLabel
                    Title = Some dismissLabel
                    OnClick = onDismiss
            }
        ]
    ]

/// Ein mehrzeiliges Feld als Block (Skizze ledger-vf5h6 Bild 11 `.memo-stack`, design-system-x045q): oben links die
/// Bezeichnung, rechts die Aktion (`fieldBlockAction`), darunter der ganze Text über die volle Breite, linksbündig und
/// umbrechend, Linie unten wie die Feldzeilen. `onClick`: die ganze Fläche öffnet dasselbe wie die Aktion. Für
/// einzeilige Werte bleibt `fieldRowWith` (Bezeichnung links, Wert rechts).
let fieldBlock
    (onClick: (unit -> unit) option)
    (testId: string)
    (label: string)
    (action: ReactElement)
    (content: ReactElement list)
    : ReactElement =
    Html.div [
        prop.custom ("data-testid", testId)
        prop.className (
            $"flex flex-col gap-1 px-4 detail-inset detail-line pb-3 md:pt-3 border-b {Borders.subtle}"
            + (if onClick.IsSome then " cursor-pointer" else "")
        )
        match onClick with
        | Some click ->
            prop.onClick (fun _ -> click ())
            prop.onMouseDown (fun e -> e.stopPropagation ())
        | None -> ()
        prop.children [
            Html.div [
                prop.className $"flex {TouchTargets.mobileMinHeight} md:min-h-0 items-center justify-between gap-3"
                prop.children [
                    Html.span [ prop.className $"shrink-0 {FontSizes.sm} {Colors.textMuted}"; prop.text label ]
                    action
                ]
            ]
            yield! content
        ]
    ]

/// Die Aktion rechts im Kopf eines `fieldBlock` als Text mit Pfeil („Bearbeiten ›“, „hinzufügen ›“), in
/// `text-muted`. `label` ist der Name für Screenreader und enthält den sichtbaren Text. `lockedHint`: gesperrt wie
/// `forwardArrow`, gedämpft, ohne Wirkung, der Grund als Tooltip. Am Handy 48 px Trefferfläche.
let fieldBlockAction
    (testId: string)
    (text: string)
    (label: string)
    (lockedHint: string option)
    (onClick: unit -> unit)
    : ReactElement =
    let locked = lockedHint.IsSome
    Html.button [
        prop.type'.button
        prop.title (lockedHint |> Option.defaultValue label)
        prop.ariaLabel label
        prop.custom ("aria-disabled", (if locked then "true" else "false"))
        prop.custom ("data-testid", testId)
        prop.className (
            $"inline-flex {TouchTargets.mobileMinHeight} min-w-[48px] md:min-h-0 md:min-w-0 shrink-0 items-center justify-end gap-0.5 rounded-lg {FontSizes.sm} {Colors.textMuted} transition-colors touch-manipulation "
            + (if locked then "opacity-40 cursor-not-allowed" else "hover:text-text-primary")
        )
        prop.onMouseDown (fun e -> e.stopPropagation ())
        prop.onClick (fun e ->
            e.stopPropagation ()
            if not locked then onClick ())
        prop.children [
            Html.span [ prop.text text ]
            Icons.chevronRight Icons.SM Icons.Default
        ]
    ]

/// Der Text eines `fieldBlock`: über die volle Breite, linksbündig, umbrechend, ohne Kürzung. `className` trägt die
/// Farbe (gedämpft bei einer gelöschten Buchung).
let blockText (className: string) (text: string) : ReactElement =
    Html.p [
        prop.className ($"min-w-0 break-words text-left {FontSizes.sm} " + className)
        prop.text text
    ]

/// Der Grund einer Sperre im `fieldBlock`, linksbündig unter dem Text.
let blockLockHint (testId: string) (text: string) : ReactElement =
    Html.p [
        prop.custom ("data-testid", testId)
        prop.className $"mt-1 text-left {ListRoles.muted}"
        prop.text text
    ]

/// Der Grund, aus dem der Knopf einer Feldzeile gesperrt ist, als gedämpfter Text unter dem Wert.
let fieldLockHint (testId: string) (text: string) : ReactElement =
    Html.p [
        prop.custom ("data-testid", testId)
        prop.className $"mt-1 text-right {ListRoles.muted}"
        prop.text text
    ]

/// Das Eingabefeld des Memos im Detail (ledger-fa1fp, ADR 0062, Tafeln 5.2 und 7.8): eine Zeile
/// mit der Bezeichnung, darunter das mitwachsende mehrzeilige Feld (`Input.AutoGrowTextarea`, design-system-x045q), der Zähler gegen die Grenze von YNAB, ein Grund
/// bei zu langem Text und die Knöpfe "Speichern" und "Abbrechen". Enter speichert, Esc bricht ab
/// (das Ereignis erreicht das Dokument nicht, das Detail bleibt offen). `Busy`: der Aufruf läuft, das Feld ist
/// `ReadOnly` und „Speichern“ `IsBusy`, der Fokus bleibt im Feld (design-system-bh4kx).
type MemoEditorProps = {
    Value: string
    OnChange: string -> unit
    OnSave: unit -> unit
    OnCancel: unit -> unit
    Busy: bool
    /// Warum Speichern gesperrt ist (zu lang) oder der Befehl scheiterte, gelb nach einem Abbruch; `None`: nichts zu melden.
    Problem: ErrorDisplay.FieldProblem option
    /// Die Grenze von YNAB in Zeichen, für den Zähler.
    MaxLength: int
    /// Speichern ist gesperrt (Problem, oder der Aufruf läuft).
    SaveDisabled: bool
}

let memoEditor (props: MemoEditorProps) : ReactElement =
    let save () = if not props.SaveDisabled then props.OnSave ()
    Html.div [
        prop.custom ("data-testid", "detail-memo-editor")
        prop.className $"flex flex-col gap-2 px-4 detail-inset detail-line py-3 border-b {Borders.subtle}"
        prop.onKeyDown (fun e ->
            if e.key = "Enter" then
                e.preventDefault ()
                e.stopPropagation ()
                save ()
            elif e.key = "Escape" then
                // Auch für den Browser genommen: sonst schließt sein Watcher am Handy das Sheet mit (`CloseRequests`).
                e.preventDefault ()
                e.stopPropagation ()
                if not props.Busy then props.OnCancel ())
        prop.children [
            Html.label [
                prop.className $"{FontSizes.sm} {Colors.textMuted}"
                prop.text "Memo"
            ]
            // Mehrzeilig, wächst mit (design-system-x045q); Enter der Bildschirmtastatur speichert über `OnEnter`.
            Input.AutoGrowTextarea
                { Value = props.Value
                  OnChange = props.OnChange
                  Placeholder = "Memo"
                  State = (match props.Problem with Some (ErrorDisplay.FieldProblem.Refused _) -> Input.Error "" | _ -> Input.Normal)
                  ReadOnly = props.Busy
                  OnEnter = save
                  AriaLabel = Some "Memo" }
            Html.div [
                prop.className "flex items-center justify-between gap-3"
                prop.children [
                    Html.span [
                        prop.custom ("data-testid", "detail-memo-counter")
                        prop.className $"{Fonts.mono} {ListRoles.muted}"
                        prop.text $"{props.Value.Length} / {props.MaxLength}"
                    ]
                    Html.div [
                        prop.className "flex items-center gap-2"
                        prop.children [
                            // Beide Knöpfe halten den Fokus: der Tipp trifft den Knopf, bevor die Tastatur zugeht
                            // und das Sheet springt (Vorbild „Speichern“ im Sheet „Betrag“, §5 Button).
                            Button.view
                                { Button.defaultProps with
                                    Text = "Abbrechen"
                                    Variant = Button.Ghost
                                    IsDisabled = props.Busy
                                    KeepsFocus = true
                                    OnClick = props.OnCancel
                                    Title = Some "Abbrechen (Esc)" }
                            Button.view
                                { Button.defaultProps with
                                    Text = "Speichern"
                                    Variant = Button.Secondary
                                    IsBusy = props.Busy
                                    IsDisabled = props.SaveDisabled
                                    KeepsFocus = true
                                    OnClick = props.OnSave
                                    Title = Some "Speichern (Enter)" }
                        ]
                    ]
                ]
            ]
            match props.Problem with
            | Some problem ->
                let color, text =
                    match problem with
                    | ErrorDisplay.FieldProblem.Refused text -> Colors.error, text
                    | ErrorDisplay.FieldProblem.Unclear text -> Colors.attention, text
                Html.p [
                    prop.custom ("data-testid", "detail-memo-problem")
                    prop.role "alert"
                    prop.className $"break-words {FontSizes.sm} {color}"
                    prop.text text
                ]
            | None -> ()
        ]
    ]

// ============================================
// Abschnitte, Knopfzeile, Herkunft und Historie (ledger-zfj78)
// ============================================

/// Die Überschrift eines Abschnitts im Detail ("AUFTEILEN" über dem Split-Editor).
let sectionLabel (text: string) : ReactElement =
    Html.div [
        prop.className $"{ListRoles.groupHeader} px-4 pt-4 pb-2"
        prop.text text
    ]


/// Ein Block mit dem Rand der Feldzeilen (`px-4`): Betragszeile, Prüf-Knopf, Knopfzeile, Herkunft, Löschen.
let block (testId: string) (extra: IReactProperty list) (children: ReactElement list) : ReactElement =
    Html.div [
        prop.custom ("data-testid", testId)
        prop.className "px-4 detail-inset py-2"
        yield! extra
        prop.children children
    ]

/// Der Prüfstand rechts neben dem Betrag (Prototyp Version 17): „zu prüfen“ in Gelb oder „geprüft“ in Grün, 12 px.
let reviewStatus (needsReview: bool) : ReactElement =
    Html.span [
        prop.custom ("data-testid", "detail-review-status")
        prop.className (
            $"shrink-0 whitespace-nowrap {FontSizes.xs} "
            + (if needsReview then Colors.attention else Colors.success)
        )
        prop.text (if needsReview then "zu prüfen" else "geprüft")
    ]

/// Die Zeile unter dem Kopf: links der Betrag (`amountButton` oder `amountLocked`), rechts der Prüfstand, auf der
/// Grundlinie ausgerichtet wie im Prototyp.
let amountRow (amountElement: ReactElement) (status: ReactElement) : ReactElement =
    Html.div [
        prop.custom ("data-testid", "detail-amount-row")
        prop.className "flex items-baseline justify-between gap-3 px-4 detail-inset pt-3 pb-1"
        prop.children [ amountElement; status ]
    ]

/// Der Knopf „Geprüft“ bzw. „Als ungeprüft markieren“ über die ganze Breite (Prototyp `.btn.block`): `primary` als
/// Hauptaktion bei einer ungeprüften Buchung, sonst neutral mit Rand (`Outline`), auch „Geprüft“ neben einem anderen Hauptknopf (ledger-xh9mz). `busy`: der Aufruf läuft.
let reviewButton (label: string) (primary: bool) (busy: bool) (onClick: unit -> unit) : ReactElement =
    block "detail-reviewed" [] [
        Button.view {
            Button.defaultProps with
                Text = label
                Variant = (if primary then Button.Primary else Button.Outline)
                IsBusy = busy
                // 40 px ab `md`: der Rand von `Outline` machte den Knopf sonst 2 px höher als gefüllt.
                ClassName = Some "w-full md:h-10"
                OnClick = onClick
        }
    ]

/// „alle zeigen“ hinter einem Wert (Prototyp Version 17, Payee und Kategorie): 12 px im Akzent, setzt einen Filter
/// auf die Liste. Name und Tooltip nennen das volle Ziel („Nur Buchungen von REWE zeigen“). Am Handy 48 px hoch.
let showAllLink (label: string) (onClick: unit -> unit) : ReactElement =
    Html.button [
        prop.type'.button
        prop.title label
        prop.ariaLabel label
        prop.custom ("data-testid", "detail-filter")
        prop.className (
            $"inline-flex {TouchTargets.mobileMinHeight} md:min-h-11 shrink-0 items-center rounded-lg px-1 {FontSizes.xs} {Colors.accent} "
            + "whitespace-nowrap hover:underline touch-manipulation"
        )
        prop.onMouseDown (fun e -> e.stopPropagation ())
        prop.onClick (fun e ->
            e.stopPropagation ()
            onClick ())
        prop.text "alle zeigen"
    ]

/// Die Zeilen eines Splits in einer Karte direkt unter der Kategorie (Prototyp `.card` mit `.kv`, 40 px je Zeile):
/// links Kategorie oder Konto, rechts der Betrag in Mono.
let splitCard (lines: (string * string) list) : ReactElement =
    Html.div [
        prop.className "px-4 detail-inset py-2"
        prop.children [
            Html.div [
                prop.custom ("data-testid", "detail-split-lines")
                prop.className $"rounded-xl border {Borders.subtle} {Backgrounds.dark} px-3 py-1"
                prop.children [
                    for (target, amountText) in lines ->
                        Html.div [
                            prop.key (target + amountText)
                            prop.className $"flex min-h-10 items-center justify-between gap-3 border-b {Borders.subtle} last:border-b-0"
                            prop.children [
                                Truncate.text $"{FontSizes.sm} {Colors.textMuted}" target
                                Html.span [
                                    prop.className $"shrink-0 font-mono tabular-nums {FontSizes.sm} {Colors.textPrimary}"
                                    prop.text amountText
                                ]
                            ]
                        ]
                ]
            ]
        ]
    ]

/// Ein Knopf der Knopfzeile (Prototyp `.btnrow .btn.sm`): neutral mit Rand `border-strong`, ohne Füllung, füllt
/// seine Spalte. `icon` steht vor dem Text (Flagge bei „Lena fragen“). `menuOpen`: der Knopf öffnet die Auswahl darunter
/// (`askMenu`) und trägt einen Pfeil; `None` ohne Auswahl. `lockedHint`: gesperrt, gedämpft, ohne Wirkung,
/// der Grund als Tooltip (und als Text unter der Zeile, `fieldLockHint`). `busy`: der Aufruf läuft. Der Fokus bleibt,
/// deshalb `aria-disabled` statt `disabled`.
let rowActionWith
    (menuOpen: bool option)
    (testId: string)
    (label: string)
    (icon: ReactElement option)
    (lockedHint: string option)
    (busy: bool)
    (onClick: unit -> unit)
    : ReactElement =
    let inactive = lockedHint.IsSome || busy
    Html.button [
        prop.type'.button
        prop.title (lockedHint |> Option.defaultValue label)
        prop.custom ("aria-disabled", (if inactive then "true" else "false"))
        match menuOpen with
        | Some isOpen ->
            prop.custom ("aria-haspopup", "menu")
            prop.ariaExpanded isOpen
        | None -> ()
        prop.custom ("data-testid", testId)
        prop.className (
            $"inline-flex {TouchTargets.mobileMinHeight} md:min-h-9 w-full min-w-0 items-center justify-center gap-1.5 rounded-lg border {Borders.strong} py-1 " +
            $"bg-transparent px-3 {FontSizes.sm} font-medium {Colors.textPrimary} transition-colors touch-manipulation " +
            (if inactive then "opacity-40 cursor-not-allowed" else "hover:bg-surface-hover active:scale-[0.98]")
        )
        prop.onMouseDown (fun e -> e.stopPropagation ())
        prop.onClick (fun e ->
            e.stopPropagation ()
            if not inactive then onClick ())
        prop.children [
            match icon with
            | Some i -> Html.span [ prop.className "inline-flex shrink-0"; prop.ariaHidden true; prop.children [ i ] ]
            | None -> ()
            // Ein langer Text bricht bei schmaler Breite um (320 px, „Frage zurücknehmen“), statt abzuschneiden.
            Html.span [ prop.className "min-w-0 text-center leading-tight"; prop.text label ]
            if menuOpen.IsSome then Icons.chevronDown Icons.XS Icons.Default
        ]
    ]

/// `rowActionWith` ohne Auswahl.
let rowAction testId label icon lockedHint busy onClick : ReactElement =
    rowActionWith None testId label icon lockedHint busy onClick

/// Ein Eintrag der Auswahl „Fragen“ (`askMenu`): „<Name> fragen“.
type AskMenuItem = { Key: string; Label: string; OnClick: unit -> unit }

/// Die Auswahl „Fragen“ ab drei Nutzern (ledger-p2hd0): ein Eintrag je Nutzer mit Flag, unter dem Knopf, der sie öffnet
/// (im Detail, auf der Karte, in der Zusammenfassung), oder ohne Rahmen (`framed = false`) in einem Popover. Beim Öffnen nimmt
/// der erste Eintrag den Fokus, ↑ und ↓ wandern, Esc schließt; beim Schließen geht der Fokus an den Knopf zurück, von dem
/// er kam. Diese Tasten bleiben in der Auswahl, die Seite dahinter wertet sie nicht.
/// Ohne `takesFocus` (Styleguide) bleibt der Fokus, wo er ist.
[<ReactComponent>]
let AskMenu (framed: bool) (takesFocus: bool) (items: AskMenuItem list) (onClose: unit -> unit) =
    let menu = React.useRef<Browser.Types.HTMLElement option> None
    let entries () : Browser.Types.HTMLElement list =
        match menu.current with
        | Some element ->
            let found = element.querySelectorAll "[role='menuitem']"
            [ for i in 0 .. found.length - 1 -> found.[i] :?> Browser.Types.HTMLElement ]
        | None -> []
    React.useEffectOnce (fun () ->
        let opener = Browser.Dom.document.activeElement
        if takesFocus then
            entries () |> List.tryHead |> Option.iter (fun first -> first.focus ())
            // In einem Scrollbereich rückt die ganze Auswahl ins Bild, nicht nur der erste Eintrag (`FilterPopover.viewRevealed`).
            menu.current |> Option.iter (fun element -> element?scrollIntoView (createObj [ "block" ==> "nearest" ]) |> ignore)
        { new System.IDisposable with
            member _.Dispose() =
                // Nur wenn der Fokus mit der Auswahl verschwand, nicht wenn er schon woanders steht.
                let active = Browser.Dom.document.activeElement
                let lost = isNull active || active = (Browser.Dom.document.body :> Browser.Types.Element)
                if lost && not (isNull opener) && Browser.Dom.document.contains opener then
                    (opener :?> Browser.Types.HTMLElement).focus () })
    let move (delta: int) =
        let all = entries ()
        let active = Browser.Dom.document.activeElement
        let at = all |> List.tryFindIndex (fun e -> (e :> Browser.Types.Element) = active) |> Option.defaultValue 0
        if not all.IsEmpty then all.[(at + delta + all.Length) % all.Length].focus ()
    Html.div [
        prop.ref menu
        prop.role "menu"
        prop.custom ("data-testid", "ask-menu")
        prop.className (
            if framed then $"mt-2 overflow-hidden rounded-lg border {Borders.strong} {Backgrounds.surface} py-1" else "overflow-hidden"
        )
        prop.onKeyDown (fun e ->
            let handled =
                match e.key with
                | "Escape" -> onClose (); true
                | "ArrowDown" -> move 1; true
                | "ArrowUp" -> move -1; true
                // Enter und Leertaste lösen den Eintrag aus, die Liste dahinter soll sie nicht auch werten.
                | "Enter" | " " -> e.stopPropagation (); false
                | _ -> false
            if handled then
                e.preventDefault ()
                e.stopPropagation ())
        prop.children [
            for item in items ->
                Html.button [
                    prop.key item.Key
                    prop.type'.button
                    prop.role "menuitem"
                    prop.custom ("data-testid", "ask-menu-user")
                    prop.className (
                        $"flex w-full {TouchTargets.mobileMinHeight} md:min-h-9 items-center gap-2 px-3 text-left {FontSizes.sm} {Colors.textPrimary} " +
                        "touch-manipulation hover:bg-surface-hover"
                    )
                    prop.onClick (fun e ->
                        e.stopPropagation ()
                        item.OnClick ())
                    prop.children [ Icons.flag Icons.XS Icons.Question; Html.span [ prop.text item.Label ] ]
                ]
        ]
    ]

/// Die offene Frage an den Nutzer dieses Geräts oben im Detail (ledger-p2hd0): „Lena fragt dich“ mit Zeitpunkt, darunter
/// „Erledigt“ (`act`) über die ganze Breite; ohne `act` steht nur der Satz, neben der Karte „Fragen an dich“, die den Knopf
/// trägt (ledger-xh9mz). Der Zeitpunkt steht in `text-secondary`: `text-muted` hat auf der Tönung nur 4,00:1
/// (Abweichung von der Skizze, Review zu ledger-p2hd0). `primary`: gefüllt, sonst ein Rahmenknopf neben der Karte im
/// Durchgehen, deren „Passt, weiter“ die Hauptaktion ist (ledger-nhaa2). `busy`: ein Aufruf zur Frage läuft.
let question (text: string) (time: string) (act: Feedback.Act option) (primary: bool) (busy: bool) : ReactElement =
    Html.div [
        prop.className "px-4 detail-inset py-2"
        prop.children [
            Html.div [
                prop.custom ("data-testid", "detail-question")
                prop.className "flex flex-col gap-2 rounded-lg border border-question/40 bg-question/10 p-3"
                prop.children [
                    Html.p [
                        prop.className $"flex items-center gap-1.5 {FontSizes.sm} font-medium {Colors.textPrimary}"
                        prop.children [
                            Icons.flag Icons.XS Icons.Question
                            Html.span [ prop.text text ]
                            Html.span [ prop.className $"{FontSizes.xs} font-normal {Colors.textSecondary}"; prop.text time ]
                        ]
                    ]
                    match act with
                    | Some a ->
                        Button.view {
                            Button.defaultProps with
                                Text = a.Label
                                Variant = (if primary then Button.Primary else Button.Outline)
                                Glow = false
                                IsBusy = busy
                                ClassName = Some "w-full"
                                TestId = Some "detail-question-done"
                                OnClick = a.OnClick
                        }
                    | None -> ()
                ]
            ]
        ]
    ]

/// Die offene Frage an jemand anderen (ledger-p2hd0): eine Zeile „Du hast Lena gefragt“ mit Zeitpunkt.
let questionAsked (text: string) (time: string) : ReactElement =
    Html.p [
        prop.custom ("data-testid", "detail-question-asked")
        prop.className $"px-4 detail-inset py-2 flex items-center gap-1.5 {FontSizes.sm} {Colors.textSecondary}"
        prop.children [
            Icons.flag Icons.XS Icons.Question
            Html.span [ prop.text text ]
            Html.span [ prop.className $"{FontSizes.xs} {Colors.textMuted}"; prop.text time ]
        ]
    ]

/// Die Knopfzeile (Prototyp `.btnrow`): Knöpfe gleich breit nebeneinander, darunter die Gründe gesperrter Knöpfe.
/// `menu`: die Auswahl eines Knopfs, direkt unter der Zeile (`AskMenu`).
/// `hints`: (testId, Grund) je gesperrtem Knopf, gedämpft unter der Zeile.
/// `notes`: weitere Zeilen unter den Gründen, etwa die Bestätigung unter „Lena fragen“ (`Feedback.fieldNoteWith`,
/// ledger-enjex), je mit demselben Abstand.
let actionRowWith
    (menu: ReactElement option)
    (actions: ReactElement list)
    (hints: (string * string) list)
    (notes: ReactElement list)
    : ReactElement =
    block "detail-actions" [] [
        yield Html.div [
            prop.className "grid auto-cols-fr grid-flow-col gap-2"
            prop.children actions
        ]
        match menu with
        | Some view -> yield view
        | None -> ()
        for (testId, text) in hints do
            yield Html.p [
                prop.key testId
                prop.custom ("data-testid", testId)
                prop.className $"mt-1.5 {ListRoles.muted}"
                prop.text text
            ]
        for note in notes do
            yield Html.div [ prop.className "mt-1.5"; prop.children [ note ] ]
    ]

/// Die Knopfzeile ohne Auswahl und weitere Zeilen (`actionRowWith`).
let actionRow (actions: ReactElement list) (hints: (string * string) list) : ReactElement =
    actionRowWith None actions hints []

/// Die Herkunft als kleine gedämpfte Zeile („Herkunft: Comdirect“, Prototyp Version 17; „von Lena erfasst“, ledger-nhaa2).
let originLine (text: string) : ReactElement =
    Html.p [
        prop.custom ("data-testid", "detail-origin")
        prop.className $"px-4 detail-inset py-2 {FontSizes.xs} {Colors.textMuted}"
        prop.text text
    ]

/// Die Historie im Detail: eine aufklappbare Zeile „Historie (n)“ (`Button.disclosureSectionHead`), darunter der
/// Block, zu `hidden`. `content`: die Einträge (`HistoryList.list`), der Leerzustand oder Laden und Fehler.
let historySection (label: string) (isOpen: bool) (onToggle: unit -> unit) (content: ReactElement) : ReactElement =
    Html.div [
        prop.className "px-4 detail-inset detail-history"
        prop.children [
            Button.disclosureSectionHead "detail-history-toggle" "detail-history" label isOpen onToggle
            Html.div [
                prop.id "detail-history"
                prop.custom ("data-testid", "detail-history")
                prop.hidden (not isOpen)
                prop.children [ content ]
            ]
        ]
    ]

// ============================================
// Regel im Panel und Sheet (categorization-k57rh)
// ============================================

/// Was rechts in einer Zeile „Vorrang“ steht.
type PrecedenceAction =
    /// „Umkehren“, `Busy` solange das Formular speichert.
    | Reversible of onReverse: (unit -> unit) * busy: bool
    /// Ein gedämpftes Wort, warum es nichts umzukehren gibt („wegen Betrag“).
    | Fixed of reason: string

type PrecedenceRow = {
    /// „Gewinnt gegen“ oder „Verliert gegen“.
    Outcome: string
    Key: string
    Name: string
    Category: string
    Action: PrecedenceAction
}

/// Der Abschnitt „Vorrang“ im Regel-Formular: je Gegenregel eine umrandete Zeile mit Ausgang, Name und Kategorie, rechts
/// „Umkehren“ oder der Grund.
let precedenceRow (rows: PrecedenceRow list) : ReactElement =
    Html.div [
        prop.custom ("data-testid", "rule-precedence")
        prop.children [
            Html.span [ prop.className $"mb-1 block {FontSizes.xs} {Colors.textSecondary}"; prop.text "Vorrang" ]
            for index, row in List.indexed rows do
                Html.div [
                    prop.key row.Key
                    prop.className (
                        $"flex items-center gap-2 rounded-lg border {Borders.default'} pl-4 pr-2 py-1.5 min-h-[48px] md:min-h-11"
                        + (if index > 0 then " mt-1.5" else "")
                    )
                    prop.children [
                        Html.p [
                            prop.className $"min-w-0 flex-1 {FontSizes.sm} {Colors.textPrimary}"
                            prop.children [
                                Html.text $"{row.Outcome} „{row.Name}“ "
                                Html.span [ prop.className Colors.textMuted; prop.text $"· {row.Category}" ]
                            ]
                        ]
                        match row.Action with
                        | Reversible (onReverse, busy) ->
                            Button.rowTextButton Button.RowAccent "rule-precedence-swap" $"Umkehren: {row.Name}" busy "Umkehren" onReverse
                        | Fixed reason -> Html.span [ prop.className $"shrink-0 px-1 {FontSizes.xs} {Colors.textMuted}"; prop.text reason ]
                    ]
                ]
        ]
    ]

/// Eine Buchung in `ruleHits` und in `bookingLine`.
type HitRow = {
    /// „12.12.“
    Date: string
    /// `None`: „ohne Payee“, gedämpft.
    Payee: string option
    /// „geändert auf <Kategorie>“ unter dem Payee.
    Note: string option
    Amount: decimal
    Currency: string
}

let private hitAmount (row: HitRow) =
    Html.span [
        prop.className (
            match Money.entryTone row.Amount false with
            | Money.Incoming -> $"shrink-0 font-mono {FontSizes.sm} font-semibold tabular-nums {Colors.successSoft}"
            | Money.Outgoing
            | Money.NeutralEntry -> $"shrink-0 font-mono {FontSizes.sm} font-medium tabular-nums {Colors.textPrimary}"
        )
        prop.text (Money.entryAmountText row.Amount row.Currency)
    ]

let private hitPayee (row: HitRow) : string * string =
    match row.Payee with
    | Some payee -> Colors.textPrimary, payee
    | None -> Colors.textMuted, "ohne Payee"

/// Die letzten Treffer einer Regel im Formular: Datum, Payee, darunter die geänderte Kategorie, rechts der Betrag.
let ruleHits (rows: HitRow list) : ReactElement =
    Html.div [
        prop.custom ("data-testid", "rule-hits")
        prop.children [
            Html.p [ prop.className $"mb-1 block {FontSizes.xs} {Colors.textSecondary}"; prop.text "Letzte Treffer" ]
            for index, row in List.indexed rows do
                let color, payee = hitPayee row
                Html.div [
                    prop.key (string index)
                    prop.className $"flex items-start gap-3 border-t {Borders.subtle} first-of-type:border-t-0 py-2"
                    prop.children [
                        Html.span [ prop.className $"w-12 shrink-0 pt-0.5 font-mono {FontSizes.xs} {Colors.textMuted}"; prop.text row.Date ]
                        Html.span [
                            prop.className "flex min-w-0 flex-1 flex-col"
                            prop.children [
                                Html.span [ prop.className $"truncate {FontSizes.sm} {color}"; prop.title payee; prop.text payee ]
                                match row.Note with
                                | Some note -> Html.span [ prop.className $"{FontSizes.xs} {Colors.textMuted}"; prop.text note ]
                                | None -> ()
                            ]
                        ]
                        hitAmount row
                    ]
                ]
        ]
    ]

/// Eine Buchung auf einer Zeile in einem aufgeklappten Block: Datum, Payee, Betrag („Letzte Buchungen über diese Regeln“).
let bookingLine (key: string) (row: HitRow) : ReactElement =
    let color, payee = hitPayee row
    Html.div [
        prop.key key
        prop.className "flex items-center gap-3 py-1.5"
        prop.children [
            Html.span [ prop.className $"w-12 shrink-0 font-mono {FontSizes.xs} {Colors.textMuted}"; prop.text row.Date ]
            Html.span [ prop.className $"min-w-0 flex-1 truncate {FontSizes.sm} {color}"; prop.title payee; prop.text payee ]
            hitAmount row
        ]
    ]
