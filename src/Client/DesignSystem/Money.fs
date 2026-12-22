module Client.DesignSystem.Money

open Feliz
open Client.DesignSystem.Tokens
open Shared.Domain

// ============================================
// Money Display Types
// ============================================

/// Size variants for money display
type MoneySize =
    | Small     // Inline with small text
    | Medium    // Body text size
    | Large     // Featured/highlighted amounts
    | Hero      // Large hero displays

// ============================================
// Money Props
// ============================================

type MoneyProps = {
    Amount: decimal
    Currency: string
    Size: MoneySize
    ShowSign: bool          // Show +/- sign
    ShowCurrency: bool      // Show currency code
    ClassName: string option
}

let defaultProps = {
    Amount = 0m
    Currency = "EUR"
    Size = Medium
    ShowSign = true
    ShowCurrency = true
    ClassName = None
}

// ============================================
// Money Implementation
// ============================================

let private sizeToClass = function
    | Small -> "text-sm md:text-base"
    | Medium -> "text-base md:text-lg"
    | Large -> "text-lg md:text-xl"
    | Hero -> "text-2xl md:text-4xl"

let private getColorClass amount =
    if amount >= 0m then "text-success"
    else "text-error"

// Geld trägt keinen Glow: Glow gibt es nur an der Hauptaktion und an Rückmeldungen (ADR 0087 Punkt 6).

/// Groups the digits of a (non-negative, integer-only) numeric string with `.`
/// every three digits from the right (`21388` -> `21.388`). Deliberately written
/// as plain string/substring arithmetic rather than `CultureInfo` or `Seq.chunkBySize`:
/// .NET's culture-aware number formatting (`"N2"` with `CultureInfo("de-DE")`) does
/// not transpile correctly via Fable — it silently falls back to English grouping
/// regardless of the culture passed in (ledger-x0yga). This is the one place in the
/// app that turns a raw decimal into German-grouped digits; every money display goes
/// through `formatAmountText` below.
let private groupThousands (digits: string) : string =
    let len = digits.Length
    if len <= 3 then
        digits
    else
        let firstGroupLen =
            match len % 3 with
            | 0 -> 3
            | r -> r
        let firstGroup = digits.Substring(0, firstGroupLen)
        let rest = [ for i in firstGroupLen .. 3 .. len - 1 -> digits.Substring(i, 3) ]
        String.concat "." (firstGroup :: rest)

/// Currency code to display symbol. Only EUR is in use today; anything else falls
/// back to the code itself rather than guessing a symbol.
/// Anzahl mit Tausenderpunkt ("12.116"). Reine Funktion; bewusst kein
/// `ToString("N0")`, weil Fable die Kultur ignoriert.
let formatCount (n: int) : string =
    if n < 0 then "-" + groupThousands (string (-(int64 n))) else groupThousands (string n)

let private currencySymbol =
    function
    | "EUR" -> "€"
    | other -> other

/// Formats a signed amount as German-style text (`-48,12 €`, `21.388,85 €`,
/// `0,00 €`): thousands separated with `.`, decimals with `,`, always two decimal
/// places, currency as a trailing symbol. Pure and covered directly by
/// `MoneyFormatTests`; every convenience function below (and every other view that
/// needs plain formatted text, e.g. account balances) builds on this single function.
let formatAmountText (showSign: bool) (showCurrency: bool) (amount: decimal) (currency: string) : string =
    let sign = if showSign && amount >= 0m then "+" else ""
    let signPrefix = if amount < 0m then "-" else sign
    // Deliberately no `.ToString("0.00")`/`"F2"` here: both are format strings whose
    // '.' and ',' are placeholders for the *current culture's* separators, not
    // literal characters — on a machine or CI runner whose OS locale already uses
    // ',' as the decimal separator, `ToString("0.00")` silently returns a
    // comma-decimal string (e.g. `"21388,85"`), which then can't be split on '.'
    // and comes out mangled (caught by `MoneyFormatTests` while writing this fix).
    // Working in whole cents via plain integer arithmetic sidesteps every
    // culture-dependent formatting path, in both the Fable build and `dotnet test`.
    // Die Cent rundet `Shared.Domain.roundHalfUp` kaufmännisch: ein genauer halber Cent
    // geht weg von null (12,345 € wird 12,35 €). Die eingebaute Rundung auf decimal ohne
    // Modus rundete ihn unter .NET und im Fable-Kompilat zur geraden Zahl (infrastructure-k84s2).
    let totalCents = Shared.Domain.roundHalfUp (abs amount * 100m) |> int64
    let integerPart = string (totalCents / 100L)
    let decimalPart = (string (totalCents % 100L)).PadLeft(2, '0')
    let formattedAmount = $"{groupThousands integerPart},{decimalPart}"
    let currencyPart = if showCurrency then $" {currencySymbol currency}" else ""
    $"{signPrefix}{formattedAmount}{currencyPart}"

/// Create a money display with the specified props
let view (props: MoneyProps) =
    let sizeClass = sizeToClass props.Size
    let colorClass = getColorClass props.Amount
    let extraClass = props.ClassName |> Option.defaultValue ""
    let formatted = formatAmountText props.ShowSign props.ShowCurrency props.Amount props.Currency

    Html.span [
        prop.className $"font-mono font-semibold tabular-nums whitespace-nowrap {sizeClass} {colorClass} {extraClass}"
        prop.text formatted
    ]

/// Create from Money domain type
let fromMoney (money: Money) =
    view {
        defaultProps with
            Amount = money.Amount
            Currency = money.Currency
    }

// ============================================
// Convenience Functions
// ============================================

/// Simple money display with default settings
let simple amount currency =
    view { defaultProps with Amount = amount; Currency = currency }

/// Money display without currency symbol
let amountOnly amount =
    view {
        defaultProps with
            Amount = amount
            ShowCurrency = false
    }

/// Small inline money display
let small amount currency =
    view {
        defaultProps with
            Amount = amount
            Currency = currency
            Size = Small
    }

/// Large featured money display
let large amount currency =
    view {
        defaultProps with
            Amount = amount
            Currency = currency
            Size = Large
    }

/// Hero-sized money display
let hero amount currency =
    view {
        defaultProps with
            Amount = amount
            Currency = currency
            Size = Hero
    }

/// Money display without sign prefix
let noSign amount currency =
    view {
        defaultProps with
            Amount = amount
            Currency = currency
            ShowSign = false
    }

/// Money display from domain Money type
let money (m: Money) =
    fromMoney m

/// Klassen des Verfügbar-Betrags in einer Auswahlzeile (ADR 0049): Mono 500,
/// `tabular-nums`, Größe wie der Zeilenname, kein Glow. Positiv neutral,
/// null gedämpft, nur negativ Rot.
let availableClass (amount: decimal) : string =
    let color =
        if amount > 0m then Colors.textPrimary
        elif amount < 0m then "text-error"
        else Colors.textMuted
    $"font-mono font-medium tabular-nums whitespace-nowrap {ListRoles.primarySize} {color}"

/// Verfügbar-Betrag für die Kategorie-Auswahlen. Kein führendes "+", die Rechtsbündigkeit
/// liegt beim Aufrufer (siehe `PickerParts.row`).
let available (amount: decimal) (currency: string) =
    Html.span [
        prop.className (availableClass amount)
        prop.text (formatAmountText false true amount currency)
    ]

/// Ton der Pille Verfügbar (design-system-y63wj): Geld da über 0, gedämpft bei genau 0, Minus unter 0.
type AvailableTone =
    | HasMoney
    | Zero
    | Minus

/// Der Ton der Pille aus dem Betrag. Rein, die View ruft es nur auf.
let availableTone (amount: decimal) : AvailableTone =
    if amount > 0m then HasMoney
    elif amount < 0m then Minus
    else Zero

/// Klassen der Pille je Ton (Skizze „Auge führen“, Stufe „gedämpft“): Geld da in `success-soft` auf der grünen
/// Pillen-Fläche mit Kante innen 1 px `success` 32 %, 0 in `text-muted` auf `surface-elevated` ohne Kante, Minus in
/// `error` auf der roten Pillen-Fläche mit Kante innen 1 px `error` 40 %. Die Flächen prüft der Kontrast-Wächter
/// jeweils nur für ihre eine Schriftfarbe.
let availablePillToneClass (tone: AvailableTone) : string =
    match tone with
    | HasMoney -> $"bg-pill-success-fill {Colors.successSoft} ring-1 ring-inset ring-success/32"
    | Zero -> $"bg-surface-elevated {Colors.textMuted}"
    | Minus -> $"bg-pill-error-fill {Colors.error} ring-1 ring-inset ring-error/40"

/// Pille Verfügbar, nur in der Spalte Verfügbar der Budget-Liste (design-system-y63wj). Mono 600, `tabular-nums`, ohne
/// „+“, mit Währung, nie gekürzt. 14 px; am Handy 4 px oben und unten, 10 px seitlich, Radius 13 px; ab `md` 3 px und
/// 10 px, Radius 12 px. Picker, Inspektor und Verschieben behalten `available`.
let availablePill (amount: decimal) (currency: string) =
    Html.span [
        prop.className (
            $"inline-block font-mono font-semibold tabular-nums whitespace-nowrap {FontSizes.sm} px-2.5 py-1 rounded-[13px] " +
            $"md:py-[3px] md:rounded-xl {availablePillToneClass (availableTone amount)}"
        )
        prop.text (formatAmountText false true amount currency)
    ]

/// Wert einer Summen-Kachel (`Stats.panelFigure`, budgeting-me13q): nur Text mit Währung, ohne „+“. Schrift, Gewicht und
/// `text-primary` stellt die Kachel; dieser Baustein färbt nicht.
let panelFigureValue (amount: decimal) (currency: string) =
    Html.span [ prop.text (formatAmountText false true amount currency) ]

/// Farbe von Verfügbar in einer Summen-Kachel als Einzelbetrag (§2 „Praktische Konsequenzen“): über 0 `success`, 0
/// `text-muted`, unter 0 `error`. Der Ton kommt aus `availableTone` wie bei der Pille.
let availableFigureClass (tone: AvailableTone) : string =
    match tone with
    | HasMoney -> Colors.success
    | Zero -> Colors.textMuted
    | Minus -> Colors.error

/// Verfügbar in einer Summen-Kachel (`Stats.panelFigure`, budgeting-me13q): Text mit Währung, ohne „+“, gefärbt nach
/// `availableFigureClass`. Gewicht 600 und Mono stellt die Kachel.
let availableFigure (amount: decimal) (currency: string) =
    Html.span [
        prop.className (availableFigureClass (availableTone amount))
        prop.text (formatAmountText false true amount currency)
    ]

/// "Verfügbar danach": fett, rot unter 0, grün bei genau 0, sonst neutral.
let afterAmount (amount: decimal) (currency: string) =
    let color =
        if amount < 0m then Colors.error
        elif amount = 0m then Colors.success
        else Colors.textPrimary
    Html.span [
        prop.className $"font-mono font-semibold tabular-nums whitespace-nowrap {ListRoles.primarySize} {color}"
        prop.text (formatAmountText false true amount currency)
    ]

// ============================================
// Money in Context
// ============================================

/// Money with label (for stat-like displays)
let withLabel (label: string) amount currency =
    Html.div [
        prop.className "flex flex-col gap-1"
        prop.children [
            Html.span [
                prop.className "text-xs md:text-sm font-medium text-text-muted/70 uppercase tracking-wider"
                prop.text label
            ]
            large amount currency
        ]
    ]

/// Money with inline label
let withInlineLabel (label: string) amount currency =
    Html.div [
        prop.className "flex items-center gap-2"
        prop.children [
            Html.span [
                prop.className "text-sm text-text-secondary"
                prop.text label
            ]
            simple amount currency
        ]
    ]

/// Balance display with prominent styling
let balance amount currency =
    Html.div [
        prop.className "flex flex-col items-center gap-1"
        prop.children [
            Html.span [
                prop.className "text-xs text-text-muted/70 uppercase tracking-wider"
                prop.text "Balance"
            ]
            hero amount currency
        ]
    ]

/// Net change display (income - expenses)
let netChange income expenses currency =
    let net = income - expenses
    Html.div [
        prop.className "flex flex-col gap-2"
        prop.children [
            Html.div [
                prop.className "flex items-center justify-between text-sm"
                prop.children [
                    Html.span [ prop.className "text-text-secondary"; prop.text "Income" ]
                    view {
                        defaultProps with
                            Amount = income
                            Currency = currency
                            Size = Small
                    }
                ]
            ]
            Html.div [
                prop.className "flex items-center justify-between text-sm"
                prop.children [
                    Html.span [ prop.className "text-text-secondary"; prop.text "Expenses" ]
                    view {
                        defaultProps with
                            Amount = -expenses
                            Currency = currency
                            Size = Small
                            ShowSign = false
                    }
                ]
            ]
            Html.div [
                prop.className "border-t border-border-default pt-2 flex items-center justify-between"
                prop.children [
                    Html.span [ prop.className "text-text-primary font-medium"; prop.text "Net" ]
                    view {
                        defaultProps with
                            Amount = net
                            Currency = currency
                            Size = Medium
                    }
                ]
            ]
        ]
    ]

// ============================================
// Ruhige Listen (ADR 0049)
// ============================================

/// Klassen eines neutralen Betrags in einer Listenzeile: Mono 500, `tabular-nums`, kein Glow, `text-primary`, auch
/// positiv. Für Summen (Treffer, Inspektor); der Betrag einer Buchung nimmt `entryAmount` (ADR 0049 Nachtrag
/// 2026-12-14).
let listAmountClass (_amount: decimal) : string =
    $"font-mono font-medium tabular-nums whitespace-nowrap {ListRoles.primarySize} {Colors.textPrimary}"

/// Neutraler Betrag für Listenzeilen und Tabellenzellen (ADR 0049), etwa die Summe der Treffer.
let listAmount (amount: decimal) (currency: string) =
    Html.span [
        prop.className (listAmountClass amount)
        prop.text (formatAmountText (amount > 0m) true amount currency)
    ]

/// Ton einer Buchung in einer Buchungsliste (ADR 0049 Nachtrag 2026-12-14, ledger-gssdy): Eingang, Ausgabe oder
/// neutral. Maßgeblich ist der Betrag der Buchung, nicht das angezeigte Vorzeichen (im Report steht eine Erstattung
/// als Minus und ist ein Eingang).
type EntryTone =
    | Incoming
    | Outgoing
    | NeutralEntry

/// Der Ton einer Buchung aus ihrem eigenen Betrag: über 0 Eingang, unter 0 Ausgabe, 0 und gelöscht neutral. Rein, an
/// dieser einen Stelle; jede Buchungsliste nimmt den Ton von hier.
let entryTone (amount: decimal) (isDeleted: bool) : EntryTone =
    if isDeleted then NeutralEntry
    elif amount > 0m then Incoming
    elif amount < 0m then Outgoing
    else NeutralEntry

/// Klassen des Betrags einer Buchung in einer Listenzeile: Mono, `tabular-nums`, Primär-Größe; Eingang halbfett (600)
/// im gedämpften Grün `success-soft`, Ausgabe und neutral 500 in `text-primary`. Die übrigen Stellen (Detail-Kopf,
/// Karte, Report) schreiben ihre Arme ebenso als Literale je Ton: der Klassen-Wächter löst Aufrufe in einem Loch nicht
/// auf.
let entryAmountClass (tone: EntryTone) : string =
    match tone with
    | Incoming -> $"font-mono tabular-nums whitespace-nowrap {ListRoles.primarySize} font-semibold {Colors.successSoft}"
    | Outgoing -> $"font-mono tabular-nums whitespace-nowrap {ListRoles.primarySize} font-medium {Colors.textPrimary}"
    | NeutralEntry -> $"font-mono tabular-nums whitespace-nowrap {ListRoles.primarySize} font-medium {Colors.textPrimary}"

/// Der Text des Betrags einer Buchung: „+“ vor einem Eingang, „-“ vor einer Ausgabe.
let entryAmountText (amount: decimal) (currency: string) : string =
    formatAmountText (amount > 0m) true amount currency

/// Betrag einer Buchung in einer Buchungsliste (Kassenbuch, Inspektor, Neueste Buchungen): Eingang grün mit „+“,
/// Ausgabe neutral mit „-“. Eine gelöschte Buchung zeigt `transactionDeleted`.
let entryAmount (amount: decimal) (currency: string) =
    Html.span [
        prop.className (entryAmountClass (entryTone amount false))
        prop.text (entryAmountText amount currency)
    ]

/// Klassen einer Bewegung in einer ruhigen Liste (Historie der Budget-Seite, budgeting-v6m3z): wie
/// `listAmountClass`, neutral in `text-primary`. Das Vorzeichen sagt die Richtung.
let signedListAmountClass = listAmountClass 0m

/// Der Text einer Bewegung mit Vorzeichen ("+20,00 €", "-20,00 €").
let signedListAmountText (amount: decimal) (currency: string) : string = formatAmountText true true amount currency

/// Eine Bewegung mit Vorzeichen in einer ruhigen Liste, neutral (ADR 0049).
let signedListAmount (amount: decimal) (currency: string) =
    Html.span [ prop.className signedListAmountClass; prop.text (signedListAmountText amount currency) ]

// ============================================
// Transaction Amount Display
// ============================================

/// Format amount for transaction lists (compact, no currency by default)
let transaction amount =
    view {
        defaultProps with
            Amount = amount
            Size = Small
            ShowCurrency = false
    }

/// Format amount for transaction lists with currency
let transactionWithCurrency amount currency =
    view {
        defaultProps with
            Amount = amount
            Currency = currency
            Size = Small
    }

/// Betrag einer Buchung, die nicht mehr zählt (ledger-p3n8k, ledger-k2p9w): in Größe und Gewicht wie
/// `listAmount` (`ListRoles.primarySize`, `font-medium`), gedämpft und
/// durchgestrichen statt in der roten/grünen Betrags-Farbe (so ist ohne Lesen
/// des Kennzeichens klar, dass der Betrag nicht mehr mitzählt). Eigene Funktion statt
/// eines Flags an `view`: die Rot/Grün-Farbsemantik (`getColorClass`) soll hier gar
/// nicht erst greifen.
let transactionDeleted (amount: decimal) (currency: string) =
    Html.span [
        prop.className $"font-mono font-medium tabular-nums whitespace-nowrap {ListRoles.primarySize} line-through {Colors.textMuted}"
        prop.text (formatAmountText false true amount currency)
    ]

// ============================================
// Account Balances (Kontostände-Leiste, ledger-b1xwe / ledger-x0yga)
// ============================================

/// Farbklasse eines Kontostands (ADR 0049): neutral, aktiv `text-primary`, inaktiv
/// `text-secondary`; nur ein negativer Stand ist Red.
let accountBalanceClass (isActive: bool) (amount: decimal) : string =
    let color =
        if amount < 0m then Colors.error
        elif isActive then Colors.textPrimary
        else Colors.textSecondary
    $"font-mono font-semibold tabular-nums whitespace-nowrap text-sm md:text-base {color}"

/// Die Farbe eines Kontostands im Fließtext (§2 „Kontostände negativ Rot“): negativ Rot, sonst gedämpft
/// (`muted`, etwa neben dem Kontonamen im Feld „Konto“) oder die Farbe der umgebenden Zeile (Kopf am PC).
let balanceTextColor (muted: bool) (amount: decimal) : string =
    if amount < 0m then Colors.error
    elif muted then Colors.textMuted
    else ""

/// Ein Kontostand im Fließtext (Kopf am PC, Feld „Konto“ am Handy, ledger-cnaz3): Mono, ohne `+`, in der Farbe aus
/// `balanceTextColor`. Größe und Umbruch gibt der Aufrufer in `extraClass`.
let balanceInline (testId: string) (muted: bool) (extraClass: string) (amount: decimal) (currency: string) =
    Html.span [
        prop.custom ("data-testid", testId)
        prop.className $"{Fonts.mono} tabular-nums {balanceTextColor muted amount} {extraClass}"
        prop.text (formatAmountText false true amount currency)
    ]

/// Kontostand für eine Zeile, die aktiv sein kann (`accountListRow`, ledger-x0yga).
let accountBalanceFor (isActive: bool) (amount: decimal) (currency: string) =
    Html.span [
        prop.className (accountBalanceClass isActive amount)
        prop.text (formatAmountText false true amount currency)
    ]

/// Kontostand ohne führendes `+`, ruhig (ADR 0049): neutral, nur negativ Red. Für die
/// Handy-Karte (dort ist die Karte selbst aktiv oder nicht, der Betrag bleibt `text-primary`).
let accountBalance (amount: decimal) (currency: string) =
    accountBalanceFor true amount currency

/// Compact list row for the PC Kontostände-Liste (ledger-x0yga): account name on the
/// left, colour-coded balance on the right, no card chrome. Replaces the tall
/// gradient-topped `Stats` card the PC view used before — that shape is right for
/// KPI tiles, not for a scannable list of accounts. Active account gets the same
/// Akzent highlight as the desktop nav's active tab (`Navigation.desktopNavItem`).
let accountListRowWith (label: string) (value: ReactElement) (isActive: bool) (onClick: unit -> unit) =
    Html.button [
        prop.type' "button"
        prop.onClick (fun _ -> onClick ())
        // Die gewählte Option: auf ihr steht der Fokus, wenn eine kurze Auswahl öffnet (`PickerParts.ShortChoice`, §7.9).
        if isActive then prop.custom ("aria-current", "true")
        prop.className (
            // Am Handy 48 px Trefferfläche (Konto-Auswahl im Sheet, ledger-ea70s), ab md die kompakte Liste.
            $"w-full flex items-center justify-between gap-3 rounded-lg px-3 py-2 {Tokens.TouchTargets.mobileMinHeight} md:min-h-0 text-left transition-colors border-l-2 "
            // Aktiv: erhoehte Flaeche + Akzentlinie links, dieselbe Kombination
            // wie `Table.row`s `IsSelected`-Zeile (`bg-accent/10 border-l-2
            // border-l-accent`) — Tokens statt der Hex-Literale aus dem
            // Claude-Design-Handoff (`#1a1a36` / `inset 2px 0 0` in Akzent).
            + if isActive then
                  $"{Tokens.Backgrounds.surface} border-l-accent"
              else
                  // `hover:bg-surface-hover` steht als Literal (nicht interpoliert):
                  // Tailwind scannt den Quelltext nach ganzen Klassennamen, eine
                  // zusammengesetzte Variante faellt beim Scan durch (vgl.
                  // `Components.Ledger.View.entryRow`).
                  "border-l-transparent hover:bg-surface-hover"
        )
        prop.children [
            Truncate.text
                (if isActive then $"text-sm font-semibold {Tokens.Colors.textPrimary}" else $"text-sm {Tokens.Colors.textSecondary}")
                label
            value
        ]
    ]

let accountListRow (label: string) (amount: decimal) (currency: string) (isActive: bool) (onClick: unit -> unit) =
    accountListRowWith label (accountBalanceFor isActive amount currency) isActive onClick

/// Strich an der Stelle eines Kontostands, der nicht geladen werden konnte (ledger-vq2g8):
/// gedämpft, in der Ziffernschrift des Betrags, damit die Zeile ihre Form behält.
/// Der Strich ist für Screenreader verborgen, sie lesen stattdessen den Text daneben.
let balanceUnavailable () =
    Html.span [
        prop.className $"font-mono tabular-nums whitespace-nowrap text-sm md:text-base {Colors.textMuted}"
        prop.children [
            Html.span [ prop.ariaHidden true; prop.text "—" ]
            Html.span [ prop.className "sr-only"; prop.text "Kontostand nicht geladen" ]
        ]
    ]

/// Der kurze Hinweis unter einem Kontonamen („weicht ab“, „neues Papier“, „nicht zugeordnet“): 11 px in `attention`,
/// gleich in Seitenleiste, Kontowahl und Übersicht (ledger-j7ke3, ledger-t0na2).
let accountHint (testId: string) (text: string) =
    Html.span [
        prop.custom ("data-testid", testId)
        prop.className $"block {Tokens.FontSizes.microPlus} {Tokens.Colors.attention}"
        prop.text text
    ]

/// Eine Zeile der Kontowahl im Sheet (ledger-d9z3n, Prototyp Sheet „Konto“): links der Name, rechts der Saldo
/// (negativ in Rot) und beim gewählten Konto ein Haken im Akzent. Name und Saldo stehen auf jeder Zeile in Primärtext,
/// die Zeilen trennt eine Linie. Die gewählte Zeile trägt einen Akzentrahmen, die übrigen einen Rahmen gleicher Stärke,
/// der nur unten sichtbar ist, damit nichts springt. 56 px hoch wie die Zeile im Prototyp, auch mit `hint` unter dem
/// Namen (ledger-t0na2). Der Aufrufer legt die Karte darum (`rounded-xl border border-border-subtle bg-surface-card`).
let accountChoiceRow (testId: string) (label: string) (hint: string option) (value: ReactElement) (isActive: bool) (onClick: unit -> unit) =
    Html.button [
        prop.type' "button"
        prop.custom ("data-testid", testId)
        // Das gewählte Konto ist der aktuelle Eintrag einer Liste, kein Umschalter (`aria-current`, nicht `aria-pressed`).
        if isActive then prop.custom ("aria-current", "true")
        prop.onClick (fun _ -> onClick ())
        prop.className (
            // Alle Zeilen in Primärtext mit Trennlinie (Prototyp `.row`: 56 px, 500); das gewählte Konto
            // markieren nur Haken und Akzentrahmen (ledger-d9z3n, Iteration 2).
            "account-choice-row w-full flex items-center gap-3 px-3 py-2 min-h-14 text-left transition-colors hover:bg-surface-hover first:rounded-t-xl last:rounded-b-xl "
            + if isActive then $"border rounded-xl {Tokens.Borders.accent}" else "border border-transparent border-b-border-subtle last:border-b-transparent"
        )
        prop.children [
            Html.span [
                prop.className "flex-1 min-w-0"
                prop.children [
                    Truncate.text $"block text-sm font-medium {Tokens.Colors.textPrimary}" label
                    match hint with
                    | Some text -> accountHint "account-choice-hint" text
                    | None -> ()
                ]
            ]
            Html.span [ prop.className "shrink-0"; prop.children [ value ] ]
            Html.span [
                prop.className "w-[18px] shrink-0 flex items-center"
                prop.children [ if isActive then Client.DesignSystem.Icons.check Client.DesignSystem.Icons.SM Client.DesignSystem.Icons.Accent ]
            ]
        ]
    ]
