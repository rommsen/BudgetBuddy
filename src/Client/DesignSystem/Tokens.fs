module Client.DesignSystem.Tokens

/// Design tokens for the Neon Glow Dark Mode Theme.
/// These match the CSS custom properties defined in styles.css and tailwind.config.js.

// ============================================
// Color Tokens
// ============================================

/// Farbrollen (ADR 0087, Palette 2): eine Farbe, eine Bedeutung, auf jeder Seite.
/// Die Werte stehen in styles.css (`@theme`), der Kontrast-Wächter
/// scripts/contrast-guard.test.mjs prüft sie gegen die Flächen.
module Colors =
    // Akzent: Hauptaktion (gefüllter Knopf) und Auswahl/Navigation (Kante, Strich, Fläche).
    let accent = "text-accent"

    // Braucht dich, kein Fehler: zu prüfen, fehlt, ohne Kategorie. Immer mit Wort daneben.
    let attention = "text-attention"

    // Fehler und Minus.
    let error = "text-error"

    // Gelungen: Rückmeldung, alles erledigt.
    let success = "text-success"

    /// Grün gedämpft: Geld da in der Spalte Verfügbar des Budgets, Eingänge im Kassenbuch (design-system-y63wj).
    let successSoft = "text-success-soft"

    // Hinweis.
    let info = "text-info"

    // Text colors (using CSS variable tokens)
    let textPrimary = "text-text-primary"
    let textSecondary = "text-text-secondary"
    let textMuted = "text-text-muted"
    let textDisabled = "text-text-muted/70"  // Increased from 30 for accessibility

    // Dunkler Text auf dem Akzent und auf gefüllten Rollenfarben (Badge-Zahlen, Schrittkreise,
    // Hauptknopf). Der Token `on-accent` ist `bg-app` (styles.css).
    let onAccent = "text-on-accent"
    // Symbole in einem Knopf auf dem Akzent: dieselbe dunkle Farbe wie der Text.
    let onAccentSvg = "[&_svg]:text-on-accent"

/// Background color tokens
module Backgrounds =
    // Dark backgrounds
    let void' = "bg-surface-app"
    let dark = "bg-surface-card"
    let surface = "bg-surface-elevated"
    /// `surface` erst ab 1024 px: eine Fläche, die im Panel (selbst `dark`) eine Stufe heller steht und darunter im Sheet
    /// bei `dark` bleibt (Zeile zum Steckbrief im Kategorie-Detail, factsheets-zpdet).
    let surfaceFromLg = "lg:bg-surface-elevated"
    let elevated = "bg-surface-input"
    let subtle = "bg-surface-input"
    /// Eine Stufe heller als `surface-hover`, ohne `text-muted` und `error` darauf: „Später“ eingerastet (ledger-s2cg3),
    /// Hover eines Budget-Gruppenkopfs und die Zeile unter der Maus in einer Auswahlliste (`RowHover`).
    let hoverStrong = "bg-surface-hover-strong"

    /// Gefüllte Fläche der Hauptaktion (Text darauf `Colors.onAccent`)
    let accent = "bg-accent"

    /// Grün gefüllt. Seit budgeting-hv4t8 ohne Einsatz in einem Knopf („Verteilen“ ist getönt, `distributeFill`).
    let success = "bg-success"

    /// Getönte Fläche des Knopfs „Verteilen“ im grünen Block Zu verteilen (budgeting-hv4t8, `Button.SuccessTint`): 20 %
    /// `success` auf dem Block (13 % `success` auf `bg-app`), deckend gemischt, damit scripts/contrast-guard.test.mjs
    /// `success-soft` darauf prüft. Schrift darauf nur `success-soft`.
    let distributeFill = "bg-distribute-fill"

    // Abgeschwächte Rollenflächen
    let accentSubtle = "bg-accent/10"
    let attentionSubtle = "bg-attention/10"
    let successSubtle = "bg-success/10"
    let errorSubtle = "bg-error/10"

/// Border color tokens
module Borders =
    let subtle = "border-border-subtle"
    let default' = "border-border-default"
    /// Rand, der ein Bedienelement erkennbar macht (Eingabe, Auswahl, Knopf ohne Füllung), 3:1 (ADR 0087 Punkt 5).
    let strong = "border-border-strong"

    // Rollenränder
    let accent = "border-accent"
    let error = "border-error"
    let attention = "border-attention"

/// Glow nur an der Hauptaktion und an Rückmeldungen (ADR 0087 Punkt 6).
module Glows =
    let accent = "shadow-glow-accent"
    let success = "shadow-glow-success"

    // Große Variante für den Hero-Knopf
    let accentLg = "shadow-[0_0_30px_color-mix(in_srgb,var(--color-accent)_40%,transparent)]"
    let accentHoverLg = "hover:shadow-[0_0_50px_color-mix(in_srgb,var(--color-accent)_60%,transparent)]"

// ============================================
// Typography Tokens
// ============================================

/// Font family tokens
module Fonts =
    let sans = "font-sans"       // Outfit - UI text
    let display = "font-display" // Orbitron - Headers
    let mono = "font-mono"       // JetBrains Mono - Numbers/code

/// Font size tokens (mobile-first)
module FontSizes =
    // Headers
    let hero = "text-2xl md:text-5xl"      // Hero headers
    let pageTitle = "text-xl md:text-4xl"  // Page titles
    let sectionTitle = "text-lg md:text-3xl" // Section headers
    let cardTitle = "text-base md:text-2xl"  // Card titles
    let subheading = "text-base md:text-xl"  // Subheadings

    // Body text
    let lg = "text-base md:text-lg"     // Large body
    let body = "text-[15px] md:text-base" // Body text (mobile optimized)
    let sm = "text-sm"                   // Small text
    let xs = "text-xs"                   // Labels, captions
    let micro = "text-[10px]"            // Micro labels: stat captions, status chips, mono glyphs (below the xs scale by design)
    let microPlus = "text-[11px]"        // Slightly larger micro labels (e.g. desktop-only meta strings), Bezeichnungen der Leiste Monatserster, Hinweis „weicht ab“ unter einem Konto (`Money.accountHint`, ledger-j7ke3)
    let brand = "text-[17px]"            // Markenname in der Seitenleiste (Prototyp `.brand`, design-system-k6kfw)
    let compact = "text-[13px]"          // Zwischen xs und sm: Kopf und Werte der Leiste Monatserster (Skizze, budgeting-m3x7f), Satz unter einer Zeile von `Card.sheetResult` (banking-import-kxjj1)
    let placeTitle = "text-xl"           // 20 px: Titel im Kopf eines Orts oder einer Unterseite (Prototyp `.top`, design-system-k6kfw)
    let sheetTitle = "text-[17px]"       // 17 px: Titel im Kopf eines Sheets (`.sheet-header h3`) und im Panel an seiner Stelle (`Detail.sheetHead`)
    let emphasis = "text-base"          // 16 px: Titel des ersten Eintrags in „Zu tun“ und Kopf von `Card.allDone` (Prototyp Version 17, ledger-s1weh), Name und Wert einer Zeile von `Card.sheetResult` (banking-import-kxjj1), Titel eines Abschnitts in einer Karte über `Presets.blockTitle` (banking-import-kqj13)
    let resultTitle = "text-lg"         // 18 px: Kopf des Ergebnisses in `Card.sheetResult` (Skizze ING, Sheet „Abrufen“, banking-import-kxjj1)
    let summary = "text-3xl"           // 30 px: Summe einer Mehrfachauswahl im Panel, Mono (§7.7, Prototyp `selSummary`, ledger-cnaz3)
    let overviewBalance = "text-[28px] leading-[34px]"  // 28 px auf 34 px: Stand des Kontos in der Übersicht im Panel des Kassenbuchs, Mono 600 (Skizze „Kassenbuch am PC“, ledger-rd7gb). Feste Zeilenhöhe, damit der Platzhalter beim Laden gleich hoch ist (`Detail.overviewBalancePlaceholder`); 34 px liegt zwischen text-2xl (24 auf 32) und text-3xl (30 auf 36) der Tailwind-Skala, ohne feste Höhe erbte der Stand 1,5 (42 px)
    let reportTotal = "text-[28px]"      // 28 px: Summe des Reports „Vermögen“, Mono 600 (Skizze ledger-xk67j), ohne feste Zeilenhöhe wie die Skizze
    let overviewBalanceHeight = "h-[34px]"  // Höhe einer Zeile von `overviewBalance`: der Platzhalter des Stands beim Laden (`Detail.overviewBalancePlaceholder`)
    let reportSection = "text-[15px]"     // 15 px: Kopf eines Abschnitts („Einnahmen“, „Ausgaben“) in der Tabelle eines Reports, Display-Schrift (Skizze budgeting-jjy6p)
    let compactFromMd = "text-sm md:text-[13px]" // 14 px am Handy, 13 px ab md: Knöpfe im Kopf eines Reports (Skizze budgeting-jjy6p)
    let compactFromXl = "text-sm xl:text-[13px]" // 14 px im Sheet, 13 px ab xl im Panel: Buchung und Sprung ins Kassenbuch im Report „Ausgabenentwicklung“ (Skizze budgeting-s0shb)
    let rowFigure = "text-[15px] md:text-[13px]" // 15 px am Handy, 13 px ab md: Differenz einer Zeile im Report „Ausgabenentwicklung“, Mono (Skizze budgeting-s0shb)
    let drillAmount = "text-[22px]"      // 22 px: Betrag einer Zelle groß im Panel eines Reports, Mono (Skizze budgeting-rp097, Board B)
    let fieldFigure = "text-[17px]"      // 17 px: Stand im Auswahlfeld mit Betrag (`Input.selectFieldWithAmount`, Feld „Konto“ am Handy), Mono 600 (Skizze „Kassenbuch am Handy“, ledger-gssdy), Betrag einer Kachel der Übersicht im Panel (`Detail.overviewTile`, ledger-rd7gb)
    let fieldName = "text-[15px]"        // 15 px: Wert im Auswahlfeld mit Betrag (`Input.selectFieldWithAmount`, Kontoname im Feld „Konto“, ledger-gssdy)
    let tileInitial = "text-[17px]"      // 17 px: Anfangsbuchstabe in der Kachel 40 px der Karte eines Steckbriefs (`Card.factsheet`), Display-Schrift 600 (Skizze der Steckbriefe, design-system-hcexn)

/// Typografie-Rollen für ruhige Listen (ADR 0049, Styleguide §2 "Ruhige Listen").
/// Arbiträre Größen (`text-[15px]`, `text-[10px]`) stehen nur hier, nicht in Views.
module ListRoles =
    /// Payee und Betrag: 15px am Handy, 14px ab md
    let primarySize = "text-[15px] md:text-sm"
    let primary = "text-[15px] md:text-sm font-medium text-text-primary"
    /// Platzhalter statt eines Payees („ohne Payee“): wie `primary`, gedämpft (ledger-pkrwd).
    let primaryMissing = "text-[15px] md:text-sm font-medium text-text-muted"
    /// Kategorie: 12px, gedämpft
    let secondary = "text-xs text-text-secondary"
    /// Memo: 12px, noch stärker gedämpft
    let muted = "text-xs text-text-muted"
    /// Klein in Gelb: braucht dich, kein Fehler (`fehlt`, ADR 0087 Punkt 3).
    let missing = "text-xs text-attention"
    /// Klein in Rot: die Kategorie ist überzogen („überzogen“ neben der roten Pille Verfügbar, budgeting-c9z7h).
    let overdrawn = "text-xs text-error"
    /// Datum: Mono 12px
    let date = "font-mono text-xs font-normal text-text-muted"
    /// Gruppenkopf ruhiger Listen (Picker, Budget, Regeln): Mono 600 10px, gesperrt
    let groupHeader = "font-mono text-[10px] font-semibold tracking-[0.16em] uppercase text-text-muted"
    /// Spaltenkopf: Mono 600 10px, gesperrt, Höhe 42px
    let columnHeader = "font-mono text-[10px] font-semibold tracking-[0.12em] uppercase text-text-muted h-[42px]"
    /// Zeilenhöhe der ruhigen Tabelle (44px)
    let rowHeight = "h-11"
    /// Die dichte Zeile der Budget-Liste: 40px, die Linie unter der Zeile zählt mit
    let denseRowHeight = "h-[39px] [&>td]:py-1"
    /// Zweizeilige Handy-Zeile: Innenabstand 11px/16px
    let mobileRowPadding = "px-4 py-[11px]"
    /// Zeile 1 der zweizeiligen Handy-Zeile: Payee links, Betrag rechts, feste Höhe
    let mobileLine1 = "flex items-center justify-between gap-3 h-5"
    /// Zeile 2: Kategorie, Memo, Kennzeichen; gleiche feste Höhe und gleicher Abstand
    /// zu Zeile 1 in jeder Zeile, auch mit Kennzeichen
    let mobileLine2 = "flex items-center gap-2 h-5 mt-0.5 min-w-0"
    /// Kategorie in Zeile 2 (ledger-gssdy, Skizze „Kassenbuch am Handy“): hat Vorrang vor dem Memo. Sie startet mit der
    /// Breite ihres Namens, höchstens 62 % der Zeile, und schrumpft nie unter 72 px; ein kürzerer Name behält seine
    /// Breite. Die Untergrenze ist die Mindestbreite des Inhalts: der sichtbare Text bricht an jedem Zeichen
    /// (`mobileCategoryText`), ein unsichtbarer Platzhalter (`mobileCategoryFloor`) ist so breit wie der Name, höchstens
    /// 72 px. CSS kennt kein `min-width: min(72px, max-content)`, deshalb der Platzhalter.
    let mobileCategory = "flex flex-col shrink-[10] grow-0 max-w-[62%]"
    /// Der sichtbare Name der Kategorie: eine Zeile mit Ellipse, darf an jedem Zeichen kürzen.
    let mobileCategoryText = "line-clamp-1 break-all"
    /// Der Platzhalter für die Untergrenze: Breite des Namens, höchstens 72 px, ohne Höhe, für niemanden sichtbar.
    let mobileCategoryFloor = "invisible h-0 overflow-hidden w-max max-w-[72px]"
    /// Kategorie in Zeile 2 ohne Untergrenze (eine Zeile mit Rückfrage oder Zustandswort): höchstens 62 % der Zeile,
    /// schrumpft, damit Kennzeichen und „zu prüfen“ auch bei 320 px im Bild bleiben.
    let mobileCategoryYielding = "min-w-0 shrink-[10] max-w-[62%]"
    /// Konto in Zeile 2 („Alle Konten“): schrumpft als letztes, wenn die Zeile sonst überliefe (320 px, langer
    /// Kontoname, Rückfrage oder Zustandswort). Die Kategorie schrumpft mit dem zehnfachen Gewicht (`shrink-[10]`) und
    /// hat so den Vortritt. Das Konto selbst behält das Gewicht 1: ein Gewicht unter 1 (vorher `shrink-[0.1]`) nimmt nach
    /// CSS nur diesen Anteil des Überhangs, sobald die Kategorie an ihrer Untergrenze steht, und der Rest ragte hinaus.
    let mobileAccountLastResort = "shrink"
    /// Memo in Zeile 2: startet mit Breite 0 und nimmt nur den Platz, den die Kategorie übrig lässt.
    let mobileMemo = "flex-1 basis-0 min-w-0"
    /// Statuskante "zu prüfen": 3px in Gelb links (braucht dich, ADR 0087 Punkt 3), als inset-Schatten,
    /// damit die Zellinhalte nicht verrutschen. Gilt für Tabellenzeile und Handy-Zeile.
    let statusEdge = "shadow-[inset_3px_0_0_0_var(--color-attention)]"
    /// Tagesgrenze ruhiger Listen (ADR 0049 Nachtrag 2026-12-04, ledger-t7k2w): 1-px-Linie in
    /// `border` über der ersten Zeile eines Tages, außer ganz oben. Einen Tageskopf gibt es nicht.
    let dayLine = "border-t border-border-default"
    /// Gewählte Zeile: blasser Akzent als Grund (wie die gewählte Buchung im Kassenbuch).
    let selectedFill = "bg-accent/[0.07]"
    /// Akzentkante links, 2 px als inset-Schatten: die Zeile, deren Detail offen ist (wie der Anker der Buchungen).
    let selectedEdge = "shadow-[inset_2px_0_0_0_var(--color-accent)]"
    /// Anker und Statuskante "zu prüfen" zugleich: ein Schatten mit zwei Kanten, Gelb außen (3 px), Akzent innen
    /// (2 px). Zwei getrennte Schatten-Klassen überschreiben sich, dann verschwände die gelbe Kante (ledger-cnaz3).
    let statusEdgeWithAnchor = "shadow-[inset_3px_0_0_0_var(--color-attention),inset_5px_0_0_0_var(--color-accent)]"
    /// Die Zeile, deren Detail im Panel oder Sheet offen ist: Grund und Kante wie die gewählte Buchung
    /// (`selectableRowClassName` mit Anker im Kassenbuch). Regeln (categorization-n3sxw), Budget-Liste und Targets
    /// prüfen (budgeting-wnkgj). Ohne Hover-Fläche: die gewählte Zeile sieht beim Darüberfahren gleich aus.
    let selectedRow = $"{selectedFill} {selectedEdge}"
    /// Gruppenkopf der Budget-Liste (budgeting-c9z7h, Skizze „Auge führen“): eigene Fläche `bg-hover`, Linie 1 px
    /// `border` oben und unten. Am PC 40 px als Tabellenzeile, am Handy 48 px.
    let budgetGroupHead = "bg-surface-hover border-y border-border-default"
    /// Name im Gruppenkopf der Budget-Liste am PC: Inter 600 15 px.
    let budgetGroupName = "font-sans text-[15px] font-semibold text-text-primary"
    /// Name im Gruppenkopf der Budget-Liste am Handy (und bei Zeilen wie am Handy am PC): Inter 600 16 px.
    let budgetGroupNameMobile = "font-sans text-base font-semibold text-text-primary"
    /// Summe im Gruppenkopf der Budget-Liste: Mono 600 13 px, neutral auch im Minus.
    let budgetGroupSum = "font-mono text-[13px] font-semibold tabular-nums whitespace-nowrap text-text-primary"
    /// Summe Zugewiesen im Gruppenkopf am Handy: Mono 600 12 px.
    let budgetGroupSumSmall = "font-mono text-xs font-semibold tabular-nums whitespace-nowrap text-text-primary"
    /// Innenabstand der dreizeiligen Kategorie-Zeile der Budget-Liste am Handy: 9 px oben und unten, 16 px seitlich.
    let budgetRowPadding = "px-4 py-[9px]"
    /// Waagerechter Zellabstand der Tabelle (liest die Variable von `Table.view`), für
    /// Zeilen, die keine `Table.cell` sind, etwa die Zeile einer gelöschten Buchung
    let cellPaddingX = "px-[var(--table-cell-px,0.75rem)]"

/// Spalten und Zellen einer Tabelle mit aufklappbaren Zeilen (Regeln nach Kategorie, categorization-k57rh): ab 560 px Breite
/// der Liste (`@container`) fünf Spalten in einer Zeile, darunter zweizeilig mit Name und Anzahl oben, Muster und Datum unten.
/// Kopf, aufklappbare Zeile (`Button.disclosureTableRow`) und Zeilen im Block teilen sie, sonst stünden die Spalten
/// nicht untereinander.
module DisclosureTable =
    let columns = "w-full grid-cols-[minmax(0,1fr)_auto_20px] gap-x-3 gap-y-0.5 items-center @min-[560px]:grid-cols-[minmax(0,11rem)_minmax(0,1fr)_92px_56px_20px] px-4"
    /// Der Spaltenkopf, nur ab 560 px. Dazu `columns`.
    let head = $"hidden @min-[560px]:grid h-[34px] border-b border-border-subtle {ListRoles.groupHeader}"
    /// Eine Zeile als Knopf: 44 px ab 560 px, darunter zwei Zeilen mit 11 px Abstand oben und unten. Dazu `columns`.
    let row = "grid py-[11px] @min-[560px]:h-11 @min-[560px]:py-0 text-left cursor-pointer touch-manipulation"
    let title = $"col-start-1 row-start-1 truncate min-w-0 {ListRoles.primarySize} font-medium"
    let detail = "col-start-1 row-start-2 @min-[560px]:col-start-2 @min-[560px]:row-start-1 min-w-0 truncate text-xs"
    let date = "col-start-2 row-start-2 @min-[560px]:col-start-3 @min-[560px]:row-start-1 font-mono text-xs text-text-muted text-right whitespace-nowrap"
    let count = "col-start-2 row-start-1 @min-[560px]:col-start-4 font-mono text-xs tabular-nums text-text-secondary text-right"
    let trailing = "col-start-3 row-start-1 row-span-2 @min-[560px]:col-start-5 @min-[560px]:row-span-1 inline-flex"

/// Font weight tokens
module FontWeights =
    let regular = "font-normal"   // 400
    let medium = "font-medium"    // 500
    let semibold = "font-semibold" // 600
    let bold = "font-bold"        // 700

// ============================================
// Spacing Tokens
// ============================================

/// Gap/spacing tokens (mobile-first)
module Spacing =
    let xs = "gap-1"   // 4px
    let sm = "gap-2"   // 8px
    let md = "gap-4"   // 16px
    let lg = "gap-6"   // 24px
    let xl = "gap-8"   // 32px
    let xxl = "gap-10 md:gap-12" // 40px/48px

/// Padding tokens
module Padding =
    let xs = "p-1"
    let sm = "p-2"
    let md = "p-4"
    let lg = "p-6"

    // Responsive padding
    let cardMobile = "p-4 md:p-6"
    let containerMobile = "px-4 md:px-6"

/// Margin tokens
module Margin =
    let xs = "m-1"
    let sm = "m-2"
    let md = "m-4"
    let lg = "m-6"

    // Section margins (mobile-first)
    let sectionMobile = "mb-4 md:mb-6"

// ============================================
// Border Radius Tokens
// ============================================

module Radius =
    // Die Stufen `rounded-md`, `rounded-lg` und `rounded-xl` setzt styles.css (`--radius-md` 12 px, `--radius-lg` 16 px,
    // `--radius-xl` 24 px), nicht die Tailwind-Vorgabe.
    let sm = "rounded-md"   // 12px - Small elements
    let md = "rounded-lg"   // 16px - Buttons, inputs
    /// 6px: Knopf „Alle Kürzel“ am Ende der Tastenleiste (`Button.keyHintToggle`, Skizze „Kassenbuch am PC“, ledger-dxxj7).
    let keyHint = "rounded-[6px]"
    /// 10px: Kacheln (Report-Kacheln im Sheet einer Zeile, budgeting-rp097).
    let tile = "rounded-[10px]"
    /// 8px: kleine Kachel (32 px) eines Steckbriefs im Sammeltopf am Handy (Skizze der Steckbriefe, design-system-hcexn).
    /// Ein eigener Wert, weil styles.css `--radius-sm` (8 px) nur in `:root` setzt, nicht im Tailwind-Theme.
    let tileSmall = "rounded-[8px]"
    /// Steckbrief im Sammeltopf: 8 px am Handy (`tileSmall`), 10 px am PC (`tile`). Steht als ganzes Literal, weil
    /// Tailwind nur vollständige Klassennamen im Quelltext findet (`md:{tile}` erzeugte keine Klasse).
    let groupMember = "rounded-[8px] md:rounded-[10px]"
    let lg = "rounded-xl"   // 24px - Cards
    let xl = "rounded-2xl"  // 16px (Tailwind-Vorgabe, styles.css setzt `--radius-2xl` nicht) - Modals
    let full = "rounded-full" // Pills, circles

// ============================================
// Animation Tokens
// ============================================

module Animations =
    let fadeIn = "animate-fade-in"
    let slideUp = "animate-slide-up"
    let scaleIn = "animate-scale-in"
    let pageEnter = "animate-page-enter"
    let shake = "animate-shake"
    let successPop = "animate-success-pop"
    let checkmark = "animate-checkmark"
    let slideInRight = "animate-slide-in-right"
    let slideOutRight = "animate-slide-out-right"
    let bounceSubtle = "animate-bounce-subtle"
    let glowPulse = "animate-glow-pulse"

    // Easing curves
    let easeOutQuad = "ease-out-quad"
    let easeOutCubic = "ease-out-cubic"
    let easeOutQuart = "ease-out-quart"
    let easeOutQuint = "ease-out-quint"
    let easeInOutCubic = "ease-in-out-cubic"

/// Stagger delays for sequential animations
module StaggerDelays =
    let stagger1 = "stagger-1"
    let stagger2 = "stagger-2"
    let stagger3 = "stagger-3"
    let stagger4 = "stagger-4"
    let stagger5 = "stagger-5"
    let stagger6 = "stagger-6"
    let stagger7 = "stagger-7"
    let stagger8 = "stagger-8"
    let stagger9 = "stagger-9"
    let stagger10 = "stagger-10"

    /// Get stagger class for index (0-based)
    let forIndex (i: int) =
        match i % 10 with
        | 0 -> stagger1
        | 1 -> stagger2
        | 2 -> stagger3
        | 3 -> stagger4
        | 4 -> stagger5
        | 5 -> stagger6
        | 6 -> stagger7
        | 7 -> stagger8
        | 8 -> stagger9
        | _ -> stagger10

/// Transition tokens
module Transitions =
    let fast = "transition-all duration-150 ease-out"
    let normal = "transition-all duration-200 ease-out"
    let slow = "transition-all duration-300 ease-out"
    let spring = "transition-all duration-500 ease-[cubic-bezier(0.34,1.56,0.64,1)]"

/// Karten heben sich beim Hover (§6, design-system-hcexn): nur mit Maus (Tailwinds `hover:` gilt erst unter
/// `@media (hover: hover)`, am Handy also nie), 3 px nach oben mit dem Schatten `card-lift`, Übergang `Transitions.fast`.
/// Beim Drücken schrumpft die Karte auf 99 % (Skizze `.kt:active{transform:scale(.99)}`), auch ohne Hover, also auch am
/// Handy; am PC geht sie dabei zugleich auf die Fläche zurück. Mit `prefers-reduced-motion: reduce` keine Bewegung, nur
/// der Schatten.
module Lift =
    let card = "transition-all duration-150 ease-out hover:shadow-card-lift motion-safe:hover:-translate-y-[3px] motion-safe:active:translate-y-0 motion-safe:active:scale-[0.99]"

/// Hover einer Zeile, die als Ganzes klickbar ist, wie die Zeilen in „Braucht dich“ (`Detail.overviewRowButton`,
/// design-system-r7e1m): Fläche `surface-hover`, Übergang der Farbe. Tailwinds `hover:` gilt nur unter
/// `@media (hover: hover)`, am Handy bleibt die Zeile, wie sie ist.
module RowHover =
    let row = "touch-manipulation hover:bg-surface-hover transition-colors"
    /// Für eine Zeile, die selbst schon auf `surface-hover` steht (Gruppenkopf des Budgets, `ListRoles.budgetGroupHead`):
    /// eine Stufe weiter auf `surface-hover-strong`, sonst sähe man das Hover nicht.
    let onHoverSurface = "touch-manipulation hover:bg-surface-hover-strong transition-colors"
    /// Zeile einer Auswahlliste auf `surface-elevated` (Popover, Sheet) unter der Maus (design-system-wvcej):
    /// `surface-hover` hob sich dort mit 1,05:1 nicht ab. Auf der helleren Fläche hätten `text-muted` (3,9:1) und
    /// `error` (4,2:1) zu wenig Kontrast, der Rand des Kästchens (2,7:1) auch. Die Zeile setzt diese Farben deshalb für
    /// ihren Inhalt um: gedämpft wird `text-secondary`, ein Minus `text-primary` (das Vorzeichen bleibt), der Rand
    /// `text-secondary`. Die Werte prüft scripts/contrast-guard.test.mjs.
    let inPopover = "hover:bg-surface-hover-strong hover:[--color-text-muted:var(--color-text-secondary)] hover:[--color-error:var(--color-text-primary)] hover:[--border-strong:var(--text-secondary)]"
    /// Dieselbe Zeile, per Pfeiltaste markiert: gleiches Aussehen wie unter der Maus.
    let markedInPopover = "bg-surface-hover-strong [--color-text-muted:var(--color-text-secondary)] [--color-error:var(--color-text-primary)] [--border-strong:var(--text-secondary)]"
    /// Fläche einer Zeile im Popover: markiert oder mit Hover.
    let popoverRow (isMarked: bool) = if isMarked then markedInPopover else inPopover

// ============================================
// Responsive Breakpoints (for reference)
// ============================================

/// Breakpoint reference - use Tailwind prefixes (sm:, md:, lg:, xl:)
module Breakpoints =
    // sm: 640px  - Small tablets
    // md: 768px  - Tablets/small laptops
    // lg: 1024px - Laptops/desktops
    // xl: 1280px - Large desktops

    // Mobile-first means no prefix = mobile
    // Then add md: or lg: for larger screens
    let mobileOnly = "md:hidden"
    let desktopOnly = "hidden md:block"
    let tabletUp = "sm:block"

// ============================================
// Navigation links (design-system-k6kfw)
// ============================================

/// Zeichen der Marke: Buddys Kopf als Kachel auf dem Grund der App (design-system-x1abn, Styleguide §1). Das Bild
/// bleibt unverändert, Rand und Grund kommen aus `Borders.accent` und `Backgrounds.void'`. Je Größe die Klasse und
/// die Anzeigegröße in px (für `sizes` am Bild), damit beide an einer Stelle stehen.
module BrandMark =
    let small = "w-6 h-6"
    let smallPx = 24
    let side = "w-[30px] h-[30px]"     // Seitenleiste
    let sidePx = 30
    let large = "w-16 h-16"
    let largePx = 64
    /// Der freigestellte Kopf in Leiste und Rail (design-system-jynde): 36 px, der Rand zieht ihn auf die 22 px der Symbole
    /// daneben zurück, damit die Beschriftungen auf einer Höhe stehen.
    let free = "w-9 h-9 -my-[7px]"
    /// Die runden Ecken des früheren Felds „B“ (`rounded-sm`, 8 px aus `--radius-sm` in styles.css).
    let radius = "rounded-sm"

/// Breite von Rail (768 bis 1023 px, 72 px) und Seitenleiste (ab 1024 px, 232 px) und der Abstand, den Inhalt und
/// feste Leisten unten davon halten. Wörtliche Klassen, weil Tailwind nur Literale findet.
module NavWidths =
    let rail = "w-[72px]"
    let sidebar = "w-[232px]"
    /// Rand links des Seiteninhalts.
    let contentOffset = "md:ml-[72px] lg:ml-[232px]"
    /// Linke Kante einer festen Leiste am unteren Rand.
    let fixedLeft = "md:left-[72px] lg:left-[232px]"

/// Breite einer Seite ohne Panel daneben (Styleguide §7.15).
module PageWidths =
    /// 860 px, linksbündig: die Unterseiten des Budgets (Historie, Targets prüfen, Kategorien), solange kein Panel offen
    /// ist. Neben einem Panel gilt stattdessen der Innenabstand aus `PanelWidths`.
    let subPage = "max-w-[860px]"

/// Breite des Seitenpanels rechts neben einer Liste (§7.6, ab 1024 px) und was Spalte und feste Leisten daneben frei
/// halten (design-system-gcpws, Prototyp Version 17 `--panel-w`). Das Panel nimmt 30 % der Fensterbreite, mindestens
/// 380 px, höchstens 520 px. Die eine Quelle ist `panelWidthFor`: `Viewport.start` schreibt sie als CSS-Variable
/// `--panel-w` auf das Dokument, die Klassen unten lesen die Variable, und die Spaltenwahl im Kassenbuch rechnet mit
/// derselben Funktion. Wörtliche Klassen, weil Tailwind nur Literale findet.
module PanelWidths =
    /// Mindest- und Höchstbreite des Panels und sein Anteil an der Fensterbreite.
    let minWidth = 380.0
    let maxWidth = 520.0
    let share = 0.3

    /// Die Breite des Panels in Pixeln bei dieser Fensterbreite: `clamp(380px, 30vw, 520px)`.
    let panelWidthFor (windowWidth: float) : float = max minWidth (min maxWidth (share * windowWidth))

    /// Der Name der CSS-Variable, die `Viewport.start` setzt.
    let cssVariable = "--panel-w"

    /// Die Breite des Panels.
    let panel = "w-[var(--panel-w)]"
    /// Der rechte Rand einer festen Leiste unten, die ab 1024 px am Panel endet: Panel und der rechte Seitenrand
    /// `px-6` (ledger-cnaz3, Prototyp `dselbar`).
    let fixedRight = "lg:right-[calc(var(--panel-w)+1.5rem)]"
    /// Der rechte Innenabstand der Spalte, in der das Panel liegt: Panel und 4 px, damit die Filterleiste mit Platz
    /// für den Fokusring (`-mx-1`) nicht unter das Panel reicht (Layout-Sweep, Invariante 6). Kassenbuch und Regeln.
    let columnInset = "md:pr-[calc(var(--panel-w)+4px)]"
    /// Was `columnInset` zusätzlich zum Panel frei hält, in Pixeln (Spaltenwahl im Kassenbuch).
    let columnInsetGap = 4.0
    /// Der rechte Innenabstand der Spalte auf den Budget-Seiten (Budget, Targets prüfen, Kategorien): Panel und 16 px
    /// Abstand zwischen Liste und Panel.
    let columnInsetWide = "md:pr-[calc(var(--panel-w)+1rem)]"
    /// Die Breite des Inhalts im Panel: Panel minus 2 × 16 px Rand (Popover „Kategorie setzen“ in der Zusammenfassung).
    let panelContent = "w-[calc(var(--panel-w)-2rem)]"
    /// Der rechte Innenabstand ohne Breakpoint, für eine Seite, die ihn nur am PC setzt (Detail im Durchgehen, F8).
    let columnInsetPlain = "pr-[var(--panel-w)]"
    /// Der rechte Rand eines Kopfs über der Spalte, der wie die Liste am Panel endet (Regeln: Panel und `pr-6`).
    let headInset = "lg:pr-[calc(var(--panel-w)+1.5rem)]"

// ============================================
// Z-Index Tokens
// ============================================

module ZIndex =
    let dropdown = "z-10"
    let sticky = "z-20"
    let fixed' = "z-30"
    let modal = "z-40"
    let toast = "z-50"

// ============================================
// Touch Target Tokens
// ============================================

/// Die Kopfzeile der Budget-Seite am PC (budgeting-hv4t8, Skizze „Budget-Kopf“ `min-height: 58px`): eine Quelle für den Block
/// Zu verteilen (`Button.figureBlock`, `Button.alertFigure`) und den Knopf zur Überziehung (`Button.overspentAction`), damit
/// beide gleich hoch stehen; `rowHeight` für Monat und Werkzeuge daneben, die auf ihrer Mitte stehen. Am Handy gelten eigene
/// Höhen (Block 70 px, Knopf 56 px wie in der Skizze).
module BudgetHead =
    let rowMinHeight = "min-h-[58px]"
    let rowHeight = "h-[58px]"

/// Minimum touch target size for mobile (48px)
module TouchTargets =
    let minHeight = "min-h-[48px] md:min-h-0"
    /// Im Sheet, das bis 1023 px gilt: 48 px bis dorthin, darüber im Panel frei.
    let sheetMinHeight = "min-h-[48px] lg:min-h-0"
    /// 48 px auf jeder Breite.
    let alwaysMinHeight = "min-h-[48px]"
    let minSize = "min-h-[48px] min-w-[48px]"
    /// 48 px Mindesthöhe nur als Handy-Wert: der Aufrufer setzt den PC-Wert mit `md:min-h-…` dahinter.
    let mobileMinHeight = "min-h-[48px]"
    /// 48 × 48 px als Handy-Wert: der Aufrufer setzt den PC-Wert mit `md:h-… md:w-…` dahinter.
    let mobileSquare = "h-[48px] w-[48px]"
    /// 48 × 48 px am Handy, ohne das umgebende Element höher zu machen (der negative Rand gleicht die Höhe aus); ab md
    /// ohne Mindestmaß und ohne Rand. Für kleine Knöpfe in einer festen Zeile wie im Toast.
    let mobileOverlap = "min-h-[48px] min-w-[48px] -my-3 md:min-h-0 md:min-w-0 md:my-0"

/// Tönungen und Maße des Reports „Einnahmen und Ausgaben“ (budgeting-jjy6p, Skizze Board A und C). Alle Flächen sind
/// deckend, weil Kopfzeile und erste Spalte beim Scrollen über den Zellen stehen.
module ReportTones =
    /// Zelle im laufenden Monat (2,5 % Text auf der Karte).
    let runningCell = "bg-surface-report-running"
    /// Summenzeile („Summe Einnahmen“, „Summe Ausgaben“, „Netto“).
    let totalRow = "bg-surface-report-total"
    /// Zelle im laufenden Monat auf einer Summenzeile.
    let totalRunningCell = "bg-surface-report-total-running"
    /// Ausreißer: Zelle gelb hinterlegt, Betrag hell-gelb (Gelb heißt „ansehen“, ADR 0087 Punkt 3).
    let outlierCell = "bg-surface-report-outlier text-attention-soft"
    /// Gewöhnliche Zelle auf der Karte (deckend für die feste erste Spalte und den festen Kopf).
    let plainCell = "bg-surface-card"
    /// Schatten der festen ersten Spalte am Handy.
    let stickyColumnShadow = "shadow-sticky-column"
    /// Balken eines vollen Monats im Sheet einer Zeile (budgeting-rp097).
    let bar = "bg-report-bar"
    /// Balken des laufenden Monats, dunkler.
    let barRunning = "bg-report-bar-running"
    /// Balken eines Ausreißers: Gelb heißt ansehen.
    let barOutlier = "bg-attention"
    /// Zeile eines Ausreißers im Sheet, gelb hinterlegt (10 % attention, Skizze Board D).
    let outlierLine = "bg-attention/10"
    /// Die gewählte Zelle, deren Buchungen das Panel zeigt: Rahmen im Akzent (Skizze Board B).
    let selectedCell = "ring-[1.5px] ring-inset ring-accent"

/// Die zwei Farben des Reports „Vermögen“ (ledger-xk67j): Balken und Farbfeld, nie Schrift.
module WealthTones =
    /// Im Budget, unten im Balken.
    let budget = "bg-wealth-budget"
    /// Außerhalb des Budgets, darüber.
    let outside = "bg-wealth-outside"

/// Die Farben des Reports „Ausgabenentwicklung“ (budgeting-s0shb, Roman 2026-12-26): mehr ausgegeben gelb, weniger
/// ausgegeben grün, in Balken und Beträgen; je Monat der Zeitraum davor im Ton der Report-Balken, der jetzige heller.
module TrendTones =
    let moreBar = "bg-attention"
    let moreText = "text-attention-soft"
    let lessBar = "bg-success-soft"
    let lessText = "text-success-soft"
    let monthBefore = "bg-report-bar"
    let monthNow = "bg-text-secondary"

// ============================================
// Common Utility Combinations
// ============================================

/// Pre-built class combinations for common patterns
module Presets =
    /// Card with neon theme styling
    let card = "bg-surface-card border border-border-default rounded-xl p-4 md:p-6 transition-all hover:border-border-default"

    /// Glass card effect
    let glassCard = "bg-surface-card/80 backdrop-blur-xl border border-border-default rounded-xl p-4 md:p-6"

    /// Page header styling
    let pageHeader = "text-xl md:text-3xl font-bold font-display mb-4 md:mb-6"

    /// Section header styling
    let sectionHeader = "text-lg md:text-2xl font-semibold font-display mb-3 md:mb-4"

    /// Titel eines Abschnitts in einer Karte, 16 px in `text-primary` (Skizze ING `.lab`): „Konten für den Import“ der
    /// Karte ING und der Name eines Kontos darin (banking-import-kqj13).
    let blockTitle = $"{FontSizes.emphasis} text-text-primary"

    /// Monospace number display
    let monoNumber = "font-mono font-semibold tabular-nums"

    /// Positive money amount
    let moneyPositive = "font-mono font-semibold text-success"

    /// Negative money amount
    let moneyNegative = "font-mono font-semibold text-error"

