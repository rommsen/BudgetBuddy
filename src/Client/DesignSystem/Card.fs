module Client.DesignSystem.Card

open Feliz
open Client.DesignSystem.Tokens

// ============================================
// Card Types
// ============================================

/// Card visual variants
type CardVariant =
    | Standard   // Dark background, subtle border
    | Glass      // Glassmorphism effect with blur
    | Elevated   // Higher elevation with stronger shadow

/// Card size variants (affects padding)
type CardSize =
    | Compact   // Less padding
    | Normal    // Default padding
    | Spacious  // More padding

// ============================================
// Card Props
// ============================================

type CardProps = {
    Variant: CardVariant
    Size: CardSize
    Hoverable: bool
    ClassName: string option
}

let defaultProps = {
    Variant = Standard
    Size = Normal
    Hoverable = true
    ClassName = None
}

// ============================================
// Card Implementation
// ============================================

let private variantToClass = function
    | Standard ->
        "bg-surface-card border border-border-default"
    | Glass ->
        "bg-surface-card/80 backdrop-blur-xl border border-border-default"
    | Elevated ->
        "bg-surface-elevated border border-border-subtle shadow-lg"

let private sizeToClass = function
    | Compact -> "p-3 md:p-4"
    | Normal -> "p-4 md:p-6"
    | Spacious -> "p-5 md:p-8"

let private hoverClass hoverable variant =
    if hoverable then
        match variant with
        | Standard | Elevated ->
            "hover:border-border-default hover:-translate-y-0.5 hover:shadow-lg"
        | Glass ->
            "hover:border-border-default hover:-translate-y-0.5"
    else ""

/// Create a card with children
let view (props: CardProps) (children: ReactElement list) =
    let variantClass = variantToClass props.Variant
    let sizeClass = sizeToClass props.Size
    let hover = hoverClass props.Hoverable props.Variant
    let extraClass = props.ClassName |> Option.defaultValue ""

    Html.div [
        prop.className $"rounded-xl {variantClass} {sizeClass} {hover} transition-all duration-200 {extraClass}"
        prop.children children
    ]

/// Standard card (simple wrapper)
let standard (children: ReactElement list) =
    view defaultProps children

/// Glass card with blur effect
let glass (children: ReactElement list) =
    view { defaultProps with Variant = Glass } children

/// Elevated card
let elevated (children: ReactElement list) =
    view { defaultProps with Variant = Elevated } children

/// Compact card (less padding)
let compact (children: ReactElement list) =
    view { defaultProps with Size = Compact } children

/// Karte als `section` ohne Hover und Übergang, die Klassen für Breite und Anordnung setzt der Aufrufer
/// (infrastructure-hndrc, „Wer bist du?“: die Karte ist die ganze Seite).
let still (testId: string) (extraClass: string) (children: ReactElement list) =
    Html.section [
        prop.custom ("data-testid", testId)
        prop.className $"rounded-xl {variantToClass Standard} {sizeToClass Normal} {extraClass}"
        prop.children children
    ]

/// Non-hoverable card
let static' variant (children: ReactElement list) =
    view { defaultProps with Variant = variant; Hoverable = false } children

// ============================================
// Card Parts
// ============================================

/// Card header section
let header (title: string) (subtitle: string option) (action: ReactElement option) =
    Html.div [
        prop.className "flex items-start justify-between gap-4 mb-4"
        prop.children [
            Html.div [
                prop.className "flex-1 min-w-0"
                prop.children [
                    Html.h3 [
                        prop.className "text-lg md:text-xl font-semibold font-display text-text-primary truncate"
                        prop.text title
                    ]
                    match subtitle with
                    | Some sub ->
                        Html.p [
                            prop.className "text-sm text-text-muted mt-0.5"
                            prop.text sub
                        ]
                    | None -> ()
                ]
            ]
            match action with
            | Some actionEl -> actionEl
            | None -> ()
        ]
    ]

/// Simple card header (title only)
let headerSimple (title: string) =
    header title None None

/// Card body section
let body (children: ReactElement list) =
    Html.div [
        prop.className "space-y-3"
        prop.children children
    ]

/// Card footer section (for actions)
let footer (children: ReactElement list) =
    Html.div [
        prop.className "flex flex-col sm:flex-row gap-2 sm:gap-3 mt-4 pt-4 border-t border-border-subtle"
        prop.children children
    ]

/// Card footer with right-aligned actions
let footerRight (children: ReactElement list) =
    Html.div [
        prop.className "flex flex-col sm:flex-row sm:justify-end gap-2 sm:gap-3 mt-4 pt-4 border-t border-border-subtle"
        prop.children children
    ]

// ============================================
// Specialized Cards
// ============================================

/// Wo der Satz „Keine Buchungen in diesem Monat“ steht: mittig unter den Tabs des Kategorie-Details (Budget) oder
/// linksbündig unter Betrag und Satz zum Ø im Panel und im Sheet eines Reports.
type NoEntriesLayout =
    | NoEntriesCentered
    | NoEntriesInline

/// Keine Buchung eines Monats in einer Liste von Buchungen (Kategorie-Detail Tab „Buchungen“, Buchungen zu einem
/// Betrag im Report, budgeting-rp097): ein Satz gedämpft, ohne Kopf und ohne Aktion, weil der Monat schlicht leer ist.
let noEntriesInMonth (testId: string) (layout: NoEntriesLayout) =
    Html.p [
        prop.custom ("data-testid", testId)
        prop.className (
            match layout with
            | NoEntriesCentered -> $"{ListRoles.muted} px-4 py-8 text-center"
            | NoEntriesInline -> "py-4 text-sm text-text-muted"
        )
        prop.text "Keine Buchungen in diesem Monat"
    ]

/// Empty state card
/// Kurzer leerer Zustand für schmale Spalten (Seitenleiste): Kopf und ein Satz, ohne Symbol und Aktion (§7.12).
let emptyStateCompact (title: string) (description: string) =
    Html.div [
        prop.className "rounded-lg border border-border-default border-dashed px-3 py-3"
        prop.children [
            Html.p [ prop.className "text-sm font-semibold text-text-secondary"; prop.text title ]
            Html.p [ prop.className "text-xs text-text-muted mt-0.5"; prop.text description ]
        ]
    ]

/// Nichts mehr zu tun (Prototyp Version 17 `todoList`, ledger-s1weh): eine Karte mit grünem Punkt, Kopf halbfett und
/// ein Satz, was hier erscheinen wird (§7.12). Grün heißt gelungen, alles erledigt (§2).
let allDone (testId: string) (title: string) (description: string) =
    Html.div [
        prop.custom ("data-testid", testId)
        prop.className $"flex items-center gap-3 rounded-[14px] border {Borders.subtle} {Backgrounds.dark} {Padding.md}"
        prop.children [
            Html.span [ prop.ariaHidden true; prop.className $"w-2.5 h-2.5 shrink-0 {Radius.full} bg-success" ]
            Html.div [
                prop.className "min-w-0"
                prop.children [
                    Html.p [ prop.className $"{FontSizes.emphasis} {FontWeights.semibold} {Colors.textPrimary}"; prop.text title ]
                    Html.p [ prop.className $"{FontSizes.compact} {Colors.textSecondary}"; prop.text description ]
                ]
            ]
        ]
    ]

let private sheetMessageWith (testId: string) (busy: bool) (success: bool) (title: string) (description: string) =
    Html.div [
        prop.custom ("data-testid", testId)
        // Der Wechsel von „Rufe ab…“ zum Ergebnis wird vorgelesen (Review-Fund zu banking-import-d0fey).
        prop.role "status"
        prop.custom ("aria-live", "polite")
        prop.className "flex flex-col items-center gap-2 px-5 py-9 text-center"
        prop.children [
            if busy then Loading.spinner Loading.MD Loading.Accent
            Html.p [
                prop.className $"""{FontSizes.emphasis} {FontWeights.semibold} {(if success then Colors.success else Colors.textPrimary)}"""
                prop.text title
            ]
            // 36ch: das längste Ergebnis bleibt am Handy bei höchstens sechs Zeilen.
            Html.p [ prop.className $"{FontSizes.compact} {Colors.textMuted} max-w-[36ch]"; prop.text description ]
        ]
    ]

/// Leerer Zustand oder Ergebnis in einem Sheet oder Dialog, ohne Rahmen und Symbol (Prototyp Version 17
/// `.empty`, Sheet „Abrufen“, banking-import-d0fey): Kopf halbfett, darunter ein Satz, mittig, als
/// `role status`. Ein gelungenes Ergebnis zeigt den Kopf in Grün (§2).
let sheetMessage (testId: string) (success: bool) (title: string) (description: string) =
    sheetMessageWith testId false success title description

/// Wie `sheetMessage`, während etwas läuft: ein Spinner über dem Kopf („Rufe ab…“).
let sheetMessageBusy (testId: string) (title: string) (description: string) =
    sheetMessageWith testId true false title description

/// Ton einer Zeile in `sheetResult`: normal, Problem (Wert und Satz darunter rot), Teilerfolg (Wert normal, nur der Satz
/// darunter rot: die Zahl ist kein Fehler und kein Minus, §2), gedämpft (übersprungen) oder „braucht dich“ (Wert gelb, Satz
/// darunter gedämpft: „TAN nötig“, banking-import-nqgt0).
[<RequireQualifiedAccess>]
type ResultRowTone =
    | Plain
    | Alert
    | Partial
    | Muted
    | Attention

/// Eine Zeile unter Kopf und Satz von `sheetResult`: links `Label`, rechts `Value` in Mono, darunter optional `Note` und
/// `Action`, ein Knopf mit Text und Klick, der dorthin führt, wo es weitergeht.
type ResultRow = {
    Label: string
    Value: string
    Tone: ResultRowTone
    Note: string option
    Action: (string * (unit -> unit)) option
}

/// Farbe des Werts rechts.
let private resultValueColor (tone: ResultRowTone) =
    match tone with
    | ResultRowTone.Plain | ResultRowTone.Partial -> Colors.textPrimary
    | ResultRowTone.Alert -> Colors.error
    | ResultRowTone.Muted -> Colors.textSecondary
    | ResultRowTone.Attention -> Colors.attention

/// Farbe des Satzes darunter.
let private resultNoteColor (tone: ResultRowTone) =
    match tone with
    | ResultRowTone.Plain -> Colors.textPrimary
    | ResultRowTone.Alert | ResultRowTone.Partial -> Colors.error
    | ResultRowTone.Muted | ResultRowTone.Attention -> Colors.textSecondary

let private resultRow (row: ResultRow) =
    Html.div [
        prop.key row.Label
        prop.custom ("data-testid", "sheet-result-row")
        prop.className $"flex min-h-10 flex-col gap-1 border-t {Borders.default'} pt-2.5"
        prop.children [
            Html.div [
                prop.className "flex items-baseline justify-between gap-3"
                prop.children [
                    Html.span [ prop.className $"{FontSizes.emphasis} {Colors.textPrimary} min-w-0 break-words"; prop.text row.Label ]
                    Html.span [
                        prop.custom ("data-testid", "sheet-result-value")
                        prop.className $"{FontSizes.emphasis} {Fonts.mono} tabular-nums shrink-0 {resultValueColor row.Tone}"
                        prop.text row.Value
                    ]
                ]
            ]
            match row.Note with
            | Some note ->
                Html.p [
                    prop.custom ("data-testid", "sheet-result-note")
                    prop.className $"{FontSizes.compact} {resultNoteColor row.Tone} break-words"
                    prop.text note
                ]
            | None -> Html.none
            match row.Action with
            | Some (text, onClick) -> Html.div [ prop.className "pt-1.5"; prop.children [ Button.secondary text onClick ] ]
            | None -> Html.none
        ]
    ]

/// Ergebnis in einem Sheet oder Dialog mit Zeilen darunter (Skizze ING, Board `SheetBeide`, banking-import-kxjj1): eine
/// Karte mit Rahmen, links bündig, Kopf 18 px halbfett (gelungen in Grün, §2), darunter der Satz 14 px gedämpft, dann je
/// Zeile links ein Name und rechts ein Wert in Mono, durch eine Linie getrennt. Eine Zeile mit Problem ist rot, bei einem
/// Teilerfolg nur ihr Satz darunter, eine übersprungene gedämpft; braucht eine Zeile Roman, ist ihr Wert gelb und darunter
/// steht ein Knopf. Ein leerer Satz entfällt. Das Ganze ist `role status`
/// mit `aria-live polite`, wie `sheetMessage`, damit der Wechsel von „Rufe ab…“ zum Ergebnis vorgelesen wird. Die Zeilen tragen keine eigene
/// Live-Region (`role="alert"`): verschachtelt in der äußeren würde ihr Satz doppelt vorgelesen.
let sheetResult (testId: string) (success: bool) (title: string) (description: string) (rows: ResultRow list) =
    Html.div [
        prop.custom ("data-testid", testId)
        prop.role "status"
        prop.custom ("aria-live", "polite")
        prop.className $"flex flex-col gap-2.5 rounded-2xl border {Borders.default'} {Backgrounds.dark} p-4"
        prop.children [
            Html.p [
                prop.className $"""{FontSizes.resultTitle} {FontWeights.semibold} {(if success then Colors.success else Colors.textPrimary)}"""
                prop.text title
            ]
            // Ohne Satz („Nichts abgerufen“, banking-import-zm271) kein leerer Absatz: er hielte nur den Abstand.
            if description <> "" then
                Html.p [ prop.className $"{FontSizes.sm} {Colors.textSecondary}"; prop.text description ]
            yield! rows |> List.map resultRow
        ]
    ]

let emptyState (icon: ReactElement) (title: string) (description: string) (action: ReactElement option) =
    Html.div [
        prop.className "rounded-xl bg-surface-card border border-border-default border-dashed p-8 md:p-12 text-center"
        prop.children [
            Html.div [
                prop.className "flex justify-center mb-4 text-text-muted"
                prop.children [ icon ]
            ]
            Html.h3 [
                prop.className "text-lg font-semibold text-text-secondary mb-2"
                prop.text title
            ]
            Html.p [
                prop.className "text-sm text-text-muted/70 mb-4 max-w-sm mx-auto"
                prop.text description
            ]
            match action with
            | Some a -> a
            | None -> ()
        ]
    ]

/// `emptyState` ohne Symbol und Aktion, mit eigener `data-testid` und der Überschrift als `h2` direkt unter dem Seitentitel
/// (Report „Ausgabenentwicklung“, Skizze budgeting-s0shb).
let emptyStatePlain (testId: string) (title: string) (description: string) : ReactElement =
    Html.div [
        prop.custom ("data-testid", testId)
        prop.className "rounded-xl bg-surface-card border border-border-default border-dashed p-8 md:p-12 text-center"
        prop.children [
            Html.h2 [ prop.className "text-lg font-semibold text-text-secondary mb-2"; prop.text title ]
            Html.p [ prop.className "text-sm text-text-muted mb-4 max-w-sm mx-auto"; prop.text description ]
        ]
    ]

// ============================================
// Bankvergleich (ledger-j7ke3, Skizze Board B und D)
// ============================================

/// Eine Zeile im Block `bankDeviation`: links die Bezeichnung in `text-muted`, rechts der Betrag in Mono in der Farbe
/// `ValueColor` (ein Farb-Token aus `Colors`). Kontostände („Bank, …“, „Bestätigt“) folgen §2: hell, negativ Rot; „Noch
/// nicht bei der Bank“ steht gedämpft in `text-secondary`. Die Farbe wählt der Aufrufer, weil `Money` nach dieser Datei
/// kompiliert.
type BankComparisonRow = {
    Label: string
    Value: string
    ValueColor: string
}

/// Der Kontostand passt zur Bank: eine kleine Zeile ohne Rahmen, 12 px in `text-muted`, davor ein Haken in
/// `text-secondary` („✓ Bank stimmt · heute 21:30“).
let bankMatch (testId: string) (text: string) =
    Html.p [
        prop.custom ("data-testid", testId)
        prop.className $"flex items-center gap-1.5 {FontSizes.xs} {Colors.textMuted}"
        prop.children [
            Html.span [ prop.ariaHidden true; prop.className Colors.textSecondary; prop.text "✓" ]
            Html.span [ prop.text text ]
        ]
    ]

/// Der Kontostand weicht von der Bank ab: ein kleiner Block mit gedämpftem gelbem Rand auf `bg-app`, Radius 10 px,
/// oben die Abweichung in `attention` (braucht dich, kein Fehler, §2, mit Wort) in 14 px (`FontSizes.sm`,
/// Entscheidung Roman), darunter die Zeilen 12 px als Beschreibungsliste (`dl`,
/// Bezeichnung `dt`, Betrag `dd`). Keine eigene Größe im Kopf des Kassenbuchs (§7.14). Die Breite gibt der Aufrufer
/// (`extraClass`): am PC mindestens 340 px links bündig, am Handy die volle Breite.
let bankDeviation (testId: string) (extraClass: string) (headline: string) (rows: BankComparisonRow list) =
    Html.div [
        prop.custom ("data-testid", testId)
        // `gap-[3px]` und `pb-0.5` liegen neben der Abstandsskala: die Werte der freigegebenen Skizze (Board B und D,
        // ledger-j7ke3), damit Abweichung und Zeilen so dicht stehen wie dort.
        prop.className $"flex flex-col gap-[3px] rounded-[10px] border border-attention/20 {Backgrounds.void'} px-3 py-2 {extraClass}"
        prop.children [
            Html.p [ prop.className $"{FontSizes.sm} {Colors.attention} pb-0.5"; prop.text headline ]
            Html.dl [
                prop.className "flex flex-col gap-[3px]"
                prop.children (
                    rows
                    |> List.map (fun row ->
                        Html.div [
                            prop.key row.Label
                            prop.className $"flex items-baseline justify-between gap-3 {FontSizes.xs} {Colors.textMuted}"
                            prop.children [
                                Html.dt [ prop.className "min-w-0"; prop.text row.Label ]
                                Html.dd [
                                    prop.className ($"{Fonts.mono} tabular-nums whitespace-nowrap " + row.ValueColor)
                                    prop.text row.Value
                                ]
                            ]
                        ])
                )
            ]
        ]
    ]

/// Eine Zeile im Block `valuationGap`: links die Bezeichnung in `text-muted`, rechts der Wert in der Farbe `ValueColor`
/// (ein Farb-Token aus `Colors`), als Betrag in Mono (`Mono = true`) oder als Wort („Januar“).
type ValuationGapRow = {
    Label: string
    Value: string
    ValueColor: string
    Mono: bool
}

/// Die Bewertungslücke eines Wertpapierkontos (ledger-qj7tk, ADR 0117 Punkt 5): Kurswert und Stand liegen zwischen zwei
/// Bewertungen auseinander, das ist erwartet und braucht niemanden. Derselbe Block wie `bankDeviation`, aber neutral:
/// Rand `border-subtle`, oben der Satz in `text-secondary` 14 px, darunter die Zeilen 12 px als Beschreibungsliste.
/// Die Breite gibt der Aufrufer (`extraClass`) wie bei `bankDeviation`.
let valuationGap (testId: string) (extraClass: string) (headline: string) (rows: ValuationGapRow list) =
    Html.div [
        prop.custom ("data-testid", testId)
        prop.className $"flex flex-col gap-[3px] rounded-[10px] border {Borders.subtle} {Backgrounds.void'} px-3 py-2 {extraClass}"
        prop.children [
            Html.p [ prop.className $"{FontSizes.sm} {Colors.textSecondary} pb-0.5"; prop.text headline ]
            Html.dl [
                prop.className "flex flex-col gap-[3px]"
                prop.children (
                    rows
                    |> List.map (fun row ->
                        Html.div [
                            prop.key row.Label
                            prop.className $"flex items-baseline justify-between gap-3 {FontSizes.xs} {Colors.textMuted}"
                            prop.children [
                                Html.dt [ prop.className "min-w-0"; prop.text row.Label ]
                                Html.dd [
                                    prop.className (
                                        (if row.Mono then $"{Fonts.mono} tabular-nums " else "")
                                        + "whitespace-nowrap " + row.ValueColor
                                    )
                                    prop.text row.Value
                                ]
                            ]
                        ])
                )
            ]
        ]
    ]

/// Der Hinweis „Kauf oder Verkauf nicht zugeordnet“ eines Wertpapierkontos im Budget (ledger-qj7tk, ADR 0117 Punkt 5):
/// gedämpfter gelber Rand auf `bg-app`, Radius 10 px; oben der Titel in `attention` 14 px, darunter `text` 12 px
/// `text-muted`. `action` (etwa „Zur Buchung ›“ als `Button.quietAccentText`) steht ab `md` rechts, darunter unter dem
/// Text; ohne `action` nur der Text.
let unassignedTrade (testId: string) (title: string) (text: string) (action: ReactElement option) =
    Html.div [
        prop.custom ("data-testid", testId)
        prop.className (
            $"flex flex-col gap-1 rounded-[10px] border border-attention/20 {Backgrounds.void'} px-3 py-2 "
            + "md:flex-row md:items-center md:justify-between md:gap-4"
        )
        prop.children [
            Html.div [
                prop.className "min-w-0"
                prop.children [
                    Html.p [ prop.className $"{FontSizes.sm} {Colors.attention}"; prop.text title ]
                    Html.p [ prop.className $"{FontSizes.xs} {Colors.textMuted}"; prop.text text ]
                ]
            ]
            match action with
            | Some element -> Html.div [ prop.className "shrink-0 self-start md:self-center"; prop.children [ element ] ]
            | None -> ()
        ]
    ]

// ============================================
// Steckbriefe (design-system-hcexn, Skizze der Steckbriefe, ADR 0116)
// ============================================

/// Zustand eines Steckbriefs auf seiner Karte. Eigener Typ im DS, damit die Karte nicht von `Shared` abhängt.
[<RequireQualifiedAccess>]
type FactsheetState =
    | Running
    | Cancelled
    | Ended

/// Das Wort auf der Plakette.
let factsheetStateLabel (state: FactsheetState) =
    match state with
    | FactsheetState.Running -> "läuft"
    | FactsheetState.Cancelled -> "gekündigt"
    | FactsheetState.Ended -> "beendet"

/// Bis wie viele Tage ein Termin als bald gilt und in Gelb steht.
let private dueSoonDays = 30

/// Der Termin einer Karte und ob er bald ist: liegt er in den nächsten 30 Tagen (heute eingeschlossen), hängt
/// „in N Tagen“ an (an einem Tag „in 1 Tag“, am selben Tag „heute“) und die Karte zeigt ihn in Gelb (braucht dich, §2).
/// Ein vergangener Termin oder keiner bleibt wie er ist.
let factsheetDue (due: string) (daysUntil: int option) : string * bool =
    match daysUntil with
    | Some 0 -> $"{due} · heute", true
    | Some 1 -> $"{due} · in 1 Tag", true
    | Some days when days > 1 && days <= dueSoonDays -> $"{due} · in {days} Tagen", true
    | _ -> due, false

/// Der Anfangsbuchstabe des Anbieters für die Kachel, groß.
let factsheetInitial (provider: string) =
    let trimmed = provider.Trim()
    if trimmed = "" then "" else trimmed.Substring(0, 1).ToUpperInvariant()

/// Plakette des Zustands, 12 px ohne Rand: läuft und beendet grau auf `bg-elevated`, gekündigt in Gelb getönt.
let private factsheetStatePill (state: FactsheetState) =
    let tone =
        match state with
        | FactsheetState.Cancelled -> $"{Backgrounds.attentionSubtle} {Colors.attention}"
        | FactsheetState.Running | FactsheetState.Ended -> $"{Backgrounds.surface} {Colors.textSecondary}"
    Html.span [
        prop.className $"shrink-0 {Radius.full} px-2 py-0.5 {FontSizes.xs} {tone}"
        prop.text (factsheetStateLabel state)
    ]

/// Zeile 2 einer Karte: Plakette und Termin 12 px, ein Termin in den nächsten 30 Tagen in Gelb.
let private factsheetStateLine (state: FactsheetState) (due: string) (daysUntil: int option) =
    let text, soon = factsheetDue due daysUntil
    Html.span [
        prop.className $"flex min-w-0 items-center gap-2 {FontSizes.xs}"
        prop.children [
            factsheetStatePill state
            Html.span [
                prop.className $"""min-w-0 truncate {(if soon then Colors.attention else Colors.textSecondary)}"""
                prop.title text
                prop.text text
            ]
        ]
    ]

/// Kachel mit dem Anfangsbuchstaben: Fläche `bg-hover`, Display-Schrift halbfett.
let private factsheetTile (sizeClass: string) (provider: string) =
    Html.span [
        prop.ariaHidden true
        prop.className $"grid shrink-0 place-items-center {sizeClass} bg-surface-hover {Fonts.display} {FontWeights.semibold} {Colors.textPrimary}"
        prop.text (factsheetInitial provider)
    ]

/// Rand und Fläche einer Karte: gewählt mit Rand im Akzent und der Fläche der gewählten Zeile im Kassenbuch
/// (`ListRoles.selectedFill`, 7 % Akzent, hier als Verlauf über der Kartenfläche, damit die Karte nicht dunkler wird
/// als ihre Nachbarn).
let private factsheetSurface (selected: bool) =
    if selected then $"{Borders.accent} {Backgrounds.dark} bg-linear-to-r from-accent/[0.07] to-accent/[0.07]"
    else $"{Borders.subtle} {Backgrounds.dark}"

/// Am Handy steht ein Steckbrief im Sammeltopf ohne Rand (Skizze), gewählt behält er den Rand im Akzent.
let private groupMemberMobileBorder (selected: bool) =
    if selected then "" else "max-md:border-transparent"

/// Die Werte einer Karte eines Steckbriefs. `Amount` ist der fertig formatierte Betrag aus dem Target, `None` ohne
/// Target (dann steht rechts nichts). `Due` ist der Termin als Satz („Kündigung bis 31.12.2026“), `DaysUntilDue` die
/// Tage bis dahin.
type FactsheetCard = {
    TestId: string
    Provider: string
    Category: string
    Kind: string
    Amount: string option
    Rhythm: string
    State: FactsheetState
    Due: string
    DaysUntilDue: int option
    Selected: bool
    OnSelect: unit -> unit
}

/// Karte eines Steckbriefs (Skizze der Steckbriefe): ein `button` über die ganze Karte. Zeile 1 Kachel 40 px mit dem
/// Anfangsbuchstaben, Anbieter halbfett mit Ellipse, darunter „Kategorie · Art“ 12 px, rechts Betrag Mono halbfett und
/// Rhythmus 12 px. Zeile 2 Plakette und Termin. Gewählt mit Rand im Akzent (`aria-current`). Am PC hebt sie sich beim
/// Hover und schrumpft beim Drücken (`Lift.card`, §6). Innenabstand 12 px am Handy, 14 px am PC.
let factsheet (card: FactsheetCard) =
    Html.button [
        prop.type'.button
        prop.custom ("data-testid", card.TestId)
        if card.Selected then prop.custom ("aria-current", "true")
        prop.onClick (fun _ -> card.OnSelect ())
        prop.className
            $"flex w-full flex-col gap-2 md:gap-2.5 {Radius.sm} border p-3 md:p-3.5 text-left {Colors.textPrimary} {factsheetSurface card.Selected} {Lift.card}"
        prop.children [
            Html.span [
                prop.className "flex w-full items-center gap-3"
                prop.children [
                    factsheetTile $"h-10 w-10 {Radius.tile} {FontSizes.tileInitial}" card.Provider
                    Html.span [
                        prop.className "min-w-0 flex-1"
                        prop.children [
                            Html.span [
                                prop.className $"block truncate {ListRoles.primarySize} {FontWeights.semibold}"
                                prop.title card.Provider
                                prop.text card.Provider
                            ]
                            Html.span [
                                prop.className $"block truncate {FontSizes.xs} {Colors.textSecondary}"
                                prop.title $"{card.Category} · {card.Kind}"
                                prop.text $"{card.Category} · {card.Kind}"
                            ]
                        ]
                    ]
                    match card.Amount with
                    | Some amount ->
                        Html.span [
                            prop.className "shrink-0 text-right"
                            prop.children [
                                Html.span [
                                    prop.className $"block whitespace-nowrap {ListRoles.primarySize} {Presets.monoNumber}"
                                    prop.text amount
                                ]
                                Html.span [ prop.className $"block {FontSizes.xs} {Colors.textSecondary}"; prop.text card.Rhythm ]
                            ]
                        ]
                    | None -> Html.none
                ]
            ]
            factsheetStateLine card.State card.Due card.DaysUntilDue
        ]
    ]

/// Ein Steckbrief im Sammeltopf: ohne eigenen Betrag, dafür die Person, auf die er läuft.
type FactsheetGroupMember = {
    TestId: string
    Provider: string
    Person: string
    State: FactsheetState
    Due: string
    DaysUntilDue: int option
    Selected: bool
    OnSelect: unit -> unit
}

/// Die Werte eines Sammeltopfs: eine Kategorie, deren Betrag einmal für mehrere Steckbriefe gilt.
type FactsheetGroup = {
    TestId: string
    Category: string
    Group: string
    Amount: string
    Rhythm: string
    Members: FactsheetGroupMember list
}

/// Ein Steckbrief im Sammeltopf, ein `button`. Am PC eine kleine Karte (Kachel 36 px, Anbieter, „läuft auf Person“,
/// darunter Plakette und Termin), am Handy eine kompakte Zeile ohne Rand (Kachel 32 px, Anbieter, „Person · Termin“).
/// Ihre Höhe (gemessen 54 px) ergibt sich aus den zwei Textzeilen (14 und 12 px), die höher sind als die Kachel, plus
/// 8 px Innenabstand oben und unten und dem Rand.
let private factsheetGroupMember (m: FactsheetGroupMember) =
    let dueText, soon = factsheetDue m.Due m.DaysUntilDue
    Html.button [
        prop.key m.TestId
        prop.type'.button
        prop.custom ("data-testid", m.TestId)
        if m.Selected then prop.custom ("aria-current", "true")
        prop.onClick (fun _ -> m.OnSelect ())
        prop.className
            $"flex w-full min-w-0 {Radius.groupMember} border px-1.5 py-2 md:p-3 text-left {Colors.textPrimary} {factsheetSurface m.Selected} {groupMemberMobileBorder m.Selected} {Lift.card}"
        prop.children [
            // Handy: kompakte Zeile.
            Html.span [
                prop.className "flex w-full min-w-0 items-center gap-2.5 md:hidden"
                prop.children [
                    factsheetTile $"h-8 w-8 {Radius.tileSmall} {FontSizes.sm}" m.Provider
                    Html.span [
                        prop.className "min-w-0 flex-1"
                        prop.children [
                            Html.span [
                                prop.className $"block truncate {FontSizes.sm} {FontWeights.semibold}"
                                prop.title m.Provider
                                prop.text m.Provider
                            ]
                            Html.span [
                                prop.className $"block truncate {FontSizes.xs} {Colors.textSecondary}"
                                prop.title $"{m.Person} · {dueText}"
                                prop.children [
                                    Html.text $"{m.Person} · "
                                    Html.span [ prop.className (if soon then Colors.attention else ""); prop.text dueText ]
                                ]
                            ]
                        ]
                    ]
                ]
            ]
            // PC: kleine Karte.
            Html.span [
                prop.className "hidden w-full min-w-0 flex-col gap-2 md:flex"
                prop.children [
                    Html.span [
                        prop.className "flex w-full min-w-0 items-center gap-2.5"
                        prop.children [
                            factsheetTile $"h-9 w-9 {Radius.tile} {FontSizes.sm}" m.Provider
                            Html.span [
                                prop.className "min-w-0 flex-1"
                                prop.children [
                                    Html.span [
                                        prop.className $"block truncate {FontSizes.sm} {FontWeights.semibold}"
                                        prop.title m.Provider
                                        prop.text m.Provider
                                    ]
                                    Html.span [
                                        prop.className $"block truncate {FontSizes.xs} {Colors.textSecondary}"
                                        prop.title $"läuft auf {m.Person}"
                                        prop.text $"läuft auf {m.Person}"
                                    ]
                                ]
                            ]
                        ]
                    ]
                    factsheetStateLine m.State m.Due m.DaysUntilDue
                ]
            ]
        ]
    ]

/// Die Zahl im Kopf eines Sammeltopfs: „1 Steckbrief“, sonst „N Steckbriefe“ (auch bei 0).
let factsheetCountLabel (count: int) =
    if count = 1 then "1 Steckbrief" else $"{count} Steckbriefe"

/// Sammeltopf (Skizze der Steckbriefe): gestrichelter Rand `border-strong`, Radius 12 px. Kopf mit der Kategorie
/// halbfett, „Gruppe · N Steckbriefe“ 12 px (am Handy ohne Gruppe, wie die Skizze) und rechts der Betrag einmal mit
/// „Rhythmus, gemeinsam“. Darin die Steckbriefe ohne eigenen Betrag, am PC in zwei Spalten, am Handy untereinander.
let factsheetGroup (group: FactsheetGroup) =
    let countText = factsheetCountLabel (List.length group.Members)
    Html.div [
        prop.custom ("data-testid", group.TestId)
        prop.className $"flex flex-col gap-1.5 md:gap-2 {Radius.sm} border border-dashed {Borders.strong} p-2.5"
        prop.children [
            Html.div [
                prop.className "flex flex-wrap items-baseline gap-x-2 md:gap-x-2.5 gap-y-0.5 px-0.5 md:px-1"
                prop.children [
                    Html.span [ prop.className $"{ListRoles.primarySize} {FontWeights.semibold}"; prop.text group.Category ]
                    Html.span [
                        prop.className $"{FontSizes.xs} {Colors.textSecondary}"
                        prop.children [
                            Html.span [ prop.className "hidden md:inline"; prop.text $"{group.Group} · " ]
                            Html.text countText
                        ]
                    ]
                    Html.span [ prop.className "flex-1" ]
                    Html.span [ prop.className $"whitespace-nowrap {ListRoles.primarySize} {Presets.monoNumber}"; prop.text group.Amount ]
                    Html.span [ prop.className $"{FontSizes.xs} {Colors.textSecondary}"; prop.text $"{group.Rhythm}, gemeinsam" ]
                ]
            ]
            Html.div [
                prop.className "flex flex-col gap-1.5 md:grid md:grid-cols-2 md:gap-2"
                prop.children (group.Members |> List.map factsheetGroupMember)
            ]
        ]
    ]
