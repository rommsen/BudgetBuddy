module Components.Styleguide.View

// Lebende Komponenten-Galerie — der VISUELLE Styleguide.
//
// Diese Seite rendert die ECHTEN Design-System-Komponenten und Tokens aus
// `Client.DesignSystem.*`. Sie ist bewusst rein präsentational: kein App-State,
// keine neuen Msg-Fälle. Interaktive Demos (Modal/Toast/BottomSheet/Swipe) nutzen
// lokale `React.useState`-Hooks, damit der Demo-Zustand die App nicht verschmutzt.
//
// Gegliedert analog zum geschriebenen Begleiter `standards/frontend/styleguide.md`
// (§1 visuelle Sprache → §8 Voice). Die ausführlichen Regeln ("wann nicht", ADR-
// Begründungen) stehen dort — hier wird nur gezeigt, nicht dupliziert.
//
// Quelle, nicht Kopie: Da die realen Komponenten gerendert werden, kann diese
// Galerie per Konstruktion nicht von den Komponenten driften.

open System
open Feliz
open Shared.Domain
open Client.DesignSystem

// ============================================
// Layout-Helfer (nur für die Galerie-Struktur)
// ============================================

/// Abschnittsüberschrift einer Galerie-Sektion (z. B. "1. Visuelle Sprache").
/// Der `title` dient zugleich als stabiler `prop.key`, da jede Sektion in der
/// Top-Level-Sektionsliste ein Listen-Kind ist (React verlangt unique keys).
let private section (title: string) (children: ReactElement list) =
    Html.section [
        prop.key title
        prop.className "space-y-4 md:space-y-6 pt-8 md:pt-10 border-t border-border-subtle first:border-t-0 first:pt-0"
        prop.children [
            Html.h2 [
                prop.className (Tokens.Presets.sectionHeader + " " + Tokens.Colors.textPrimary)
                prop.text title
            ]
            yield! children
        ]
    ]

/// Untertitel innerhalb einer Sektion (Komponentenname).
let private subTitle (text: string) =
    Html.h3 [
        prop.className "text-sm font-semibold font-mono text-text-muted uppercase tracking-wide mt-2"
        prop.text text
    ]

/// Kurzer Muster-Hinweis-Text mit Verweis auf den Markdown-Styleguide.
let private note (text: string) =
    Html.p [
        prop.className "text-xs text-text-muted/80 max-w-2xl leading-relaxed"
        prop.text text
    ]

/// Horizontale Zeile mit umbrechenden Demo-Elementen.
/// Die Demo-Elemente stammen aus Design-System-Helfern (Button.*, Badge.*, Icons.*),
/// die keinen eigenen `prop.key` durchreichen. Daher wird jedes Kind in ein
/// `React.KeyedFragment` gehüllt — das vergibt einen stabilen Index-Key, ohne einen
/// zusätzlichen DOM-Knoten einzufügen (kein visueller Unterschied).
let private row (children: ReactElement list) =
    Html.div [
        prop.className "flex flex-wrap items-center gap-3"
        prop.children (children |> List.mapi (fun i child -> React.KeyedFragment (i, [ child ])))
    ]

/// Kleine Bezeichnung unter einem Swatch / einer Probe.
let private caption (text: string) =
    Html.span [
        prop.className "text-xs text-text-muted font-mono"
        prop.text text
    ]

// ============================================
// 1.–3. Farb- und Token-Swatches
// ============================================

/// Ein Farb-Swatch: Hintergrundfläche in der Rollenfarbe + semantisches Label.
let private colorSwatch (bgClass: string) (label: string) (meaning: string) =
    Html.div [
        prop.className "flex flex-col gap-1"
        prop.children [
            Html.div [
                prop.className (bgClass + " h-16 w-full rounded-lg border border-border-subtle")
            ]
            Html.span [ prop.className "text-sm font-semibold text-text-primary"; prop.text label ]
            caption meaning
        ]
    ]

let private colorSection =
    section "1. Farbsemantik: eine Farbe, eine Bedeutung (ADR 0087)" [
        note "Jede Farbe trägt auf jeder Seite dieselbe Bedeutung, Seitenausnahmen gibt es nicht. \
              Quelle: styles.css (@theme) und Tokens.fs (Colors/Backgrounds/Borders/Glows). Tabelle und \
              Regeln: standards/frontend/styleguide.md §2. Kontrast prüft scripts/contrast-guard.test.mjs."
        Primitives.Grid.three [
            colorSwatch Tokens.Backgrounds.accent "Akzent" "Hauptaktion und Auswahl/Navigation"
            colorSwatch "bg-attention" "Gelb" "braucht dich, kein Fehler"
            colorSwatch "bg-error" "Rot" "Fehler und Minus"
            colorSwatch "bg-success" "Grün" "gelungen"
            colorSwatch "bg-info" "Blau" "Hinweis"
            colorSwatch "bg-border-strong" "border-strong" "Rand eines Bedienelements"
        ]

        subTitle "Farbrollen im Einsatz"
        Html.div [
            prop.custom ("data-testid", "farbrollen-beispiele")
            prop.className "flex flex-col gap-4"
            prop.children [
                row [
                    Button.primary "Übernehmen" ignore
                    caption "Hauptaktion: Akzent gefüllt, Text dunkel"
                ]
                row [
                    Html.div [
                        prop.className "w-64"
                        prop.children [
                            Tabs.bar "farbrollen-tabs" "Beispiel Auswahl" [
                                { Label = "Buchungen"; IsActive = true; OnClick = ignore }
                                { Label = "Positionen"; IsActive = false; OnClick = ignore }
                            ]
                        ]
                    ]
                    caption "Auswahl: Akzent als Strich"
                ]
                Html.div [
                    prop.className $"flex items-center justify-between gap-3 rounded-lg bg-surface-card px-4 h-11 {Tokens.ListRoles.statusEdge}"
                    prop.children [
                        Html.span [ prop.className Tokens.ListRoles.primary; prop.text "Rewe" ]
                        Html.span [ prop.className $"{Tokens.FontSizes.microPlus} {Tokens.Colors.attention}"; prop.text "zu prüfen" ]
                    ]
                ]
                caption "Zeile zu prüfen: 3-px-Kante in Gelb, mit dem Wort"
                row [
                    Html.span [ prop.className $"font-mono tabular-nums {Tokens.Colors.error}"; prop.text "−42,10 €" ]
                    caption "Minus und Fehler: Rot"
                ]
                row [
                    Html.span [ prop.className $"text-sm {Tokens.Colors.success}"; prop.text "Gespeichert" ]
                    caption "Rückmeldung: Grün"
                ]
                row [
                    Html.input [ prop.className "input-field max-w-xs"; prop.placeholder "Suchen…"; prop.ariaLabel "Beispielfeld" ]
                    caption "Eingabefeld: Rand border-strong, Fokusring im Akzent"
                ]
            ]
        ]

        subTitle "Backgrounds (gestaffelte Tiefe)"
        Primitives.Grid.three [
            colorSwatch Tokens.Backgrounds.void' "surface-app" "Grund-Ebene"
            colorSwatch Tokens.Backgrounds.dark "surface-card" "Karten"
            colorSwatch Tokens.Backgrounds.surface "surface-elevated" "erhöht"
            colorSwatch Tokens.Backgrounds.hoverStrong "surface-hover-strong" "Zeile unter der Maus in Auswahllisten"
            colorSwatch Tokens.Backgrounds.accentSubtle "accent/10" "Auswahl subtle"
            colorSwatch Tokens.Backgrounds.attentionSubtle "attention/10" "braucht dich subtle"
            colorSwatch Tokens.Backgrounds.successSubtle "success/10" "gelungen subtle"
        ]

        subTitle "Glows (nur Hauptaktion und Rückmeldung)"
        row [
            Html.div [
                prop.className ("bg-surface-card h-16 w-32 rounded-lg border border-accent " + Tokens.Glows.accent)
                prop.children [ Html.div [ prop.className "flex h-full items-center justify-center"; prop.children [ caption "glow-accent" ] ] ]
            ]
            Html.div [
                prop.className ("bg-surface-card h-16 w-32 rounded-lg border border-success " + Tokens.Glows.success)
                prop.children [ Html.div [ prop.className "flex h-full items-center justify-center"; prop.children [ caption "glow-success" ] ] ]
            ]
        ]
        note "Glow nur an der Hauptaktion und an Rückmeldungen (ADR 0087 Punkt 6). \
              Rückfragen: `question` steht am Flag-Symbol und am Block „<Name> fragt dich“, immer mit Text daneben (Punkt 8)."

        subTitle "Rückfrage (Badge.questionMark)"
        row [
            Html.div [
                prop.className "flex items-center gap-3"
                prop.children [ Badge.questionMark "an Lena"; Badge.questionMark "an dich" ]
            ]
            caption "Marke in der Zeile: Flag in question, an wen die Frage geht"
        ]
        row [
            Html.div [
                prop.className "flex items-center gap-3"
                prop.children [ Icons.flag Icons.XS Icons.Question ]
            ]
            caption "Icons.flag XS Question: Marke offener Fragen in „Zu tun“ und über der Karte „Fragen an dich“"
        ]
    ]

// ============================================
// 4. Typografie
// ============================================

let private typographySection =
    section "2. Typografie" [
        note "Fließtext in Outfit (font-sans), große Header optional in Orbitron (font-display), \
              Zahlen/Daten in JetBrains Mono (font-mono) mit tabular-nums. Quelle: Tokens.fs Fonts/FontSizes."

        subTitle "Font-Familien"
        Html.div [
            prop.className "space-y-2"
            prop.children [
                Html.p [ prop.className (Tokens.Fonts.sans + " text-lg text-text-primary"); prop.text "font-sans · Outfit — UI-Fließtext, direkt und knapp." ]
                Html.p [ prop.className (Tokens.Fonts.display + " text-lg text-text-primary"); prop.text "font-display · Orbitron — Hero/Header" ]
                Html.p [ prop.className (Tokens.Fonts.mono + " text-lg text-text-primary"); prop.text "font-mono · JetBrains Mono — 1234,56 €" ]
            ]
        ]

        subTitle "Größenskala (mobile-first)"
        Html.div [
            prop.className "space-y-1"
            prop.children [
                Html.p [ prop.className (Tokens.FontSizes.hero + " " + Tokens.FontWeights.bold + " " + Tokens.Fonts.display); prop.text "Hero" ]
                Html.p [ prop.className (Tokens.FontSizes.pageTitle + " " + Tokens.FontWeights.bold); prop.text "Page Title" ]
                Html.p [ prop.className (Tokens.FontSizes.sectionTitle + " " + Tokens.FontWeights.semibold); prop.text "Section Title" ]
                Html.p [ prop.className (Tokens.FontSizes.cardTitle + " " + Tokens.FontWeights.semibold); prop.text "Card Title" ]
                Html.p [ prop.className Tokens.FontSizes.body; prop.text ("Body: " + Tokens.FontSizes.body) ]
                Html.p [ prop.className (Tokens.FontSizes.xs + " " + Tokens.Colors.textMuted); prop.text "Label / Caption — text-xs" ]
            ]
        ]
    ]

// ============================================
// 5. Statische Komponenten
// ============================================

let private buttonSection =
    section "3. Button" [
        note "Jede klickbare Aktion. Primär (Akzent) max. eine pro Ansicht (ADR 0087 Punkt 24). \
              Navigation zwischen Seiten → Navigation. styleguide.md §5."
        // data-ds-card (s. cardSection) ist der Export-Marker für components-button.html.
        Html.div [
            prop.custom ("data-ds-card", "components-button")
            prop.custom ("data-ds-card-name", "Button")
            prop.custom ("data-ds-card-subtitle", "Primär, Sekundär, Ghost, Danger, Icon-, Loading- und Hero-Varianten")
            prop.custom ("data-ds-group", "Components")
            prop.className "space-y-4"
            prop.children [
                row [
                    Button.primary "Primär" ignore
                    Button.secondary "Sekundär" ignore
                    Button.ghost "Ghost" ignore
                    Button.danger "Löschen" ignore
                ]
                note "Sekundär ist neutral mit dem Rand border-strong, auch im Hover. Der Akzent steht für Hauptaktion und Auswahl (ADR 0087)."
                note "Sekundär nur mit Symbol: der Name steht in aria-label und title. Für sich ist der Knopf niedriger als einer mit Text, darum streckt ihn die Zeile auf die Höhe der Nachbarn. „Regeln“ im Kopf des Kassenbuchs von 1024 bis 1279 px, ab 1280 px mit Text (ledger-s7chc)."
                Html.div [
                    prop.className "flex gap-2"
                    prop.children [
                        Button.view { Button.defaultProps with AriaLabel = Some "Regeln"; Title = Some "Regeln"; Variant = Button.Secondary; Icon = Some (Icons.rules Icons.SM Icons.Default) }
                        Button.view { Button.defaultProps with Text = "Abrufen"; Variant = Button.Secondary; Icon = Some (Icons.fetch Icons.SM Icons.Default) }
                    ]
                ]
                subTitle "Nur Rand"
                note "Outline: Rand border-strong ohne Füllung (Prototyp `.btn`), etwa „Abbrechen“ neben dem Hauptknopf im Fuß von Panel und Sheet und „+ Neue Regel“ unter der Liste am Handy."
                row [
                    Button.view { Button.defaultProps with Text = "Abbrechen"; Variant = Button.Outline }
                    Button.view { Button.defaultProps with Text = "Neue Regel"; Variant = Button.Outline; Icon = Some (Icons.plus Icons.SM Icons.Default) }
                    // OutlineSelected: der Knopf „Filter (n)“ im Kassenbuch bei gesetzten Filtern (ledger-d9z3n).
                    Button.view { Button.defaultProps with Text = "Filter (2)"; Variant = Button.OutlineSelected; Icon = Some (Icons.filter Icons.SM Icons.Default) }
                ]
                subTitle "Grün getönt"
                note "SuccessTint (budgeting-hv4t8, vorher SuccessFill gefüllt): Fläche distribute-fill (20 % success auf dem grünen Block), Rand success 50 %, Schrift success-soft, halbfett, ohne Glow. Einziger Einsatz ist „Verteilen“ im Budget, eine Ausnahme zur Hauptaktion im Akzent. Steht hier im grünen Block, auf dessen Fläche der Ton gemischt ist."
                row [
                    Button.figureBlock "styleguide-success-tint" false Button.FigureMoneyLeft [
                        Button.figureAmount false Button.FigurePositive "78,70 €" "Zu verteilen"
                        Button.figureAction "styleguide-success-tint-action" false "Verteilen" false ignore
                    ]
                ]
                note "DangerOutline: Rand und Schrift in Rot ohne Fläche (Prototyp `.btn.danger`), „Buchung löschen“ ganz unten im Buchungs-Detail. Danger mit getönter Fläche bleibt überall, wo es heute steht."
                row [
                    Button.view { Button.defaultProps with Text = "Buchung löschen"; Variant = Button.DangerOutline; Size = Button.Small }
                    Button.view { Button.defaultProps with Text = "Buchung löschen"; Variant = Button.DangerOutline; Size = Button.Small; IsBusy = true }
                ]
                row [
                    Button.primaryWithIcon "Hinzufügen" (Icons.plus Icons.SM Icons.Primary) ignore
                    Button.view { Button.defaultProps with Text = "Speichern"; Variant = Button.Primary; IsBusy = true }
                    Button.view { Button.defaultProps with Text = "Test"; Variant = Button.Secondary; IsBusy = true }
                ]
                note "IsBusy: der eigene Aufruf läuft. Spinner, aria-disabled und aria-busy, aber kein disabled, der Fokus bleibt. IsBusy geht vor IsDisabled: auch wenn der Aufrufer den eigenen Lauf in seine Sperre einrechnet, dreht der Spinner. Einen Ladezustand mit disabled gibt es nicht mehr. Beispiel: Target pausieren, gesperrt und beschäftigt."
                row [
                    Button.view { Button.defaultProps with Text = "Target pausieren"; Variant = Button.Secondary; IsBusy = true }
                    Button.view { Button.defaultProps with Text = "Fehlbetrag zuweisen"; Variant = Button.Primary; IsBusy = true; IsDisabled = true }
                ]
                note "KeepsFocus: der Knopf nimmt dem Feld daneben den Fokus nicht (preventDefault auf mousedown), am Handy bleibt die Tastatur offen. Beispiel: Speichern im Sheet Betrag, Fehlbetrag und Pause im Tab Geld."
                row [
                    Html.div [
                        prop.className "w-40"
                        prop.children [
                            Input.text
                                { Input.textInputDefaults with
                                    Value = "12,50"
                                    InputMode = Some "decimal"
                                    AriaLabel = Some "Betrag"
                                    ClassName = Some (Input.amountFieldClass false false) }
                        ]
                    ]
                    Button.view { Button.defaultProps with Text = "Speichern"; Variant = Button.Primary; KeepsFocus = true }
                ]
                subTitle "Werkzeuge im Kopf: Symbol am Handy, Text ab md"
                note "headTool (budgeting-hv4t8, Skizze Budget-Kopf): ab md 36 px hoch, Radius 8 px, ohne Fläche, Hover surface-hover, ab 1280 px Symbol in text-secondary und Text 14 px in text-primary mit 6 px Abstand, darunter nur das Symbol; am Handy nur das Symbol mit 48 × 48 px. Der Name (aria-label) enthält den sichtbaren Text, title trägt ihn für die Maus, Monatserster trägt aria-expanded. Historie, „Kategorien verwalten“ und Monatserster im Kopf der Budget-Seite."
                row [
                    Html.div [
                        prop.custom ("data-testid", "styleguide-head-tools")
                        prop.className "flex items-center gap-1"
                        prop.children [
                            Button.headTool "styleguide-head-history" (Icons.clock Icons.Row) "Historie" "Historie" None ignore
                            Button.headTool "styleguide-head-categories" (Icons.tag Icons.Row) "Kategorien" "Kategorien verwalten" None ignore
                            Button.headTool "styleguide-head-month-start" (Icons.calendar Icons.Row) "Monatserster" "Monatserster" (Some true) ignore
                        ]
                    ]
                ]
                subTitle "Hero-CTAs"
                row [
                    Button.hero "Sync starten" ignore
                    Button.heroWithIcon "Sync starten" (Icons.sync Icons.MD Icons.Primary) ignore
                ]
                subTitle "Primär ohne Glow"
                note "Gefüllt im Akzent über die volle Breite einer Karte, ohne Glow (Glow = false), etwa der erste Eintrag in „Zu tun“ auf der Übersicht (Prototyp `.btn.primary.block`)."
                Html.div [
                    prop.className "max-w-sm flex flex-col"
                    prop.children [
                        Button.view { Button.defaultProps with Text = "Prüfen"; Variant = Button.Primary; FullWidth = true; Glow = false }
                    ]
                ]
                subTitle "Schwebender Knopf"
                note "„+ Buchung“ am Handy unten rechts über der Leiste: 52 px hoch, Symbol 20 px. Gefüllt ist er die Hauptaktion; ruhig (Rand und Schrift im Akzent), wenn die Ansicht schon eine hat, etwa „Zu tun“ auf der Übersicht (§7.14)."
                row [
                    Button.fab "styleguide-fab" "Buchung" "Neue Buchung" false ignore
                    Button.fab "styleguide-fab-quiet" "Buchung" "Neue Buchung" true ignore
                ]
                subTitle "Button-Gruppe"
                Button.group [
                    Button.secondary "Abbrechen" ignore
                    Button.primary "Bestätigen" ignore
                ]
                subTitle "Rückfrage in zwei Stufen"
                note "Für folgenreiche Aktionen ohne Dialog. Stufe 1 zeigt die Aktion. Stufe 2 setzt Abbrechen an deren Stelle, \
                      damit ein Doppeltipp den harmlosen Knopf trifft, und fällt nach drei Sekunden zurück."
                row [
                    Button.danger "Bank trennen" ignore
                ]
                row [
                    Button.ghost "Abbrechen" ignore
                    Button.danger "Wirklich trennen" ignore
                ]
                subTitle "Knöpfe in Listen"
                Html.div [
                    prop.className "max-w-sm space-y-4"
                    prop.children [
                        Button.listName "styleguide-list-name" "Lebensmittel, Details" true "Lebensmittel" ignore
                        Button.listRow "styleguide-list-row" "styleguide-list-row" "Supermarkt, im Kassenbuch öffnen" ignore [
                            Html.span [
                                prop.className Tokens.ListRoles.mobileLine1
                                prop.children [
                                    Html.span [ prop.className $"{Tokens.ListRoles.primary} truncate min-w-0"; prop.text "Supermarkt" ]
                                    Money.listAmount -12.5m "EUR"
                                ]
                            ]
                            Html.span [
                                prop.className Tokens.ListRoles.mobileLine2
                                prop.children [
                                    Html.span [ prop.className Tokens.ListRoles.date; prop.text "12.11.2026" ]
                                    Html.span [ prop.className $"{Tokens.ListRoles.secondary} truncate"; prop.text "· Girokonto" ]
                                ]
                            ]
                        ]
                        subTitle "Wählbare Zeile"
                        note "Selectable: die gewählte Zeile trägt aria-current und ListRoles.selectedRow (Grund und Kante im Akzent, ADR 0087). fehlt steht in ListRoles.missing."
                        for selected, name in [ false, "Lebensmittel"; true, "Urlaub" ] do
                            Button.selectableListRow $"styleguide-selectable-{name}" "styleguide-selectable-row" $"{name} wählen" selected ignore [
                                Html.span [
                                    prop.className Tokens.ListRoles.mobileLine1
                                    prop.children [
                                        Html.span [ prop.className $"{Tokens.ListRoles.primary} truncate min-w-0"; prop.text name ]
                                        Money.available 120m "EUR"
                                    ]
                                ]
                                Html.span [
                                    prop.className Tokens.ListRoles.mobileLine2
                                    prop.children [ Html.span [ prop.className Tokens.ListRoles.missing; prop.text "fehlt 12,30 €" ] ]
                                ]
                            ]
                        subTitle "Blättern"
                        note "stepArrow mit 48 px Trefferfläche am Handy. stepArrowGap hält den Platz, wenn am Rand der Pfeil fehlt. homeLabel führt nach Hause und trägt den Akzent, solange woanders. homeLabelCompact ist schmal für ein kurzes Wort (Kopf der Budget-Seite am Handy: Nov 2026)."
                        Html.div [
                            prop.className "flex items-center"
                            prop.children [
                                Button.stepArrowGap ()
                                Button.homeLabel "styleguide-home-label" "Oktober 2026, zum laufenden Monat" false "Oktober 2026" ignore
                                Button.stepArrow "styleguide-step-next" "Nächster Monat" "›" ignore
                            ]
                        ]
                        Html.div [
                            prop.className "flex items-center"
                            prop.children [
                                Button.stepArrow "styleguide-step-previous" "Vorheriger Monat" "‹" ignore
                                Button.homeLabel "styleguide-home-label-away" "September 2026, zum laufenden Monat" true "September 2026" ignore
                                Button.stepArrow "styleguide-step-next-away" "Nächster Monat" "›" ignore
                            ]
                        ]
                        Html.div [
                            prop.className "flex items-center"
                            prop.children [
                                Button.stepArrow "styleguide-step-previous-compact" "Vorheriger Monat" "‹" ignore
                                Button.homeLabelCompact "styleguide-home-label-compact" "November 2026, zum laufenden Monat" false "Nov 2026" ignore
                                Button.stepArrow "styleguide-step-next-compact" "Nächster Monat" "›" ignore
                            ]
                        ]
                        subTitle "Block Zu verteilen"
                        note "figureBlock, figureAmount, figureAction, alertFigure (budgeting-xq9zb, Skizze Auge führen) und waitingFigure (budgeting-wht0m): der Block Zu verteilen im Kopf der Budget-Seite. figureAmount: Betrag Mono 600 in der Farbe des Blocks (grün über 0, gedämpft bei 0, rot unter 0), darunter die Bezeichnung. Geld da grün mit „Verteilen“ (figureAction, grün getönt mit SuccessTint, die einzige Ausnahme zur Hauptaktion im Akzent, budgeting-hv4t8), 0 grau ohne Knopf, Minus rot als ein Knopf mit „Ausgleichen ›“ (alertFigure, der Pfeil ohne Namen), gelb mit ruhigerer Kante und der Summe, wenn erwartete Einnahmen es decken (waitingFigure). compact: am Handy über die volle Breite, Knopf 48 px."
                        Html.div [
                            prop.className "flex flex-col items-start gap-3 max-w-sm"
                            prop.children [
                                Button.figureBlock "styleguide-figure-block" false Button.FigureMoneyLeft [
                                    Button.figureAmount false Button.FigurePositive "1.650,00 €" "Zu verteilen"
                                    Button.figureAction "styleguide-figure-action" false "Verteilen" false ignore
                                ]
                                Button.figureBlock "styleguide-figure-block-empty" false Button.FigureEmpty [
                                    Button.figureAmount false Button.FigureZero "0,00 €" "Zu verteilen"
                                ]
                                Button.alertFigure
                                    "styleguide-alert-figure"
                                    "Zu verteilen -182,90 €, ausgleichen"
                                    false
                                    false
                                    ignore
                                    (Button.figureAmount false Button.FigureNegative "-182,90 €" "Zu verteilen")
                                    "Ausgleichen"
                                Button.waitingFigure
                                    "styleguide-waiting-figure"
                                    "Zu verteilen -182,90 €, 560,00 € erwartet, Einzelheiten"
                                    false
                                    false
                                    ignore
                                    (Button.figureAmount false Button.FigureWaiting "-182,90 €" "Zu verteilen")
                                    "560,00 €"
                                Button.figureBlock "styleguide-figure-block-compact" true Button.FigureMoneyLeft [
                                    Button.figureAmount true Button.FigurePositive "1.650,00 €" "Zu verteilen"
                                    Button.figureAction "styleguide-figure-action-compact" true "Verteilen" false ignore
                                ]
                            ]
                        ]
                        subTitle "Knopf zur Überziehung"
                        note "overspentAction (budgeting-hv4t8, Skizze Budget-Kopf): neben dem Block Zu verteilen, Fläche surface-card, Rand border, offen am PC im Akzent. Erste Zeile mit dem Betrag Mono 600 in Rot, darunter 12 px text-secondary, rechts „›“. Am PC so hoch wie der Block (BudgetHead.rowMinHeight, 58 px); compact am Handy über die volle Breite, mindestens 56 px, der Rand bleibt bei offenem Sheet border. Öffnet die Erklärung (Abschnitt Erklärung)."
                        Html.div [
                            prop.className "flex flex-wrap items-start gap-3"
                            prop.children [
                                Button.overspentAction "styleguide-overspent" false false "" "63,00 €" "überzogen" "geht am 1. Dezember von Zu verteilen ab" ignore
                                Button.overspentAction "styleguide-overspent-open" false true "darin " "20,00 €" "aus November" "bis 30.11. im November deckbar" ignore
                            ]
                        ]
                        Html.div [
                            prop.className "flex flex-col items-stretch gap-3 max-w-sm"
                            prop.children [
                                Button.overspentAction "styleguide-overspent-compact" true false "" "63,00 €" "überzogen" "geht am 1. Dezember von Zu verteilen ab" ignore
                                Button.overspentAction "styleguide-overspent-compact-open" true true "" "63,00 €" "überzogen" "geht am 1. Dezember von Zu verteilen ab" ignore
                            ]
                        ]
                        subTitle "Pille neben einem Betragsfeld"
                        note "pill: umrandet, rund, ohne Fläche, hält den Fokus im Feld daneben („Rest“ im Sheet Minus ausgleichen, budgeting-q8m4z). Das Feld daneben rechtsbündig mit Input.amountFieldEndClass."
                        Html.div [
                            prop.className "flex items-center gap-2.5 max-w-xs"
                            prop.children [
                                Button.pill "styleguide-pill" "Rest für Restaurant" "Rest" ignore
                                Html.div [
                                    prop.className "w-[104px]"
                                    prop.children [
                                        Input.text
                                            { Input.textInputDefaults with
                                                Value = "92,00"
                                                Placeholder = "0,00"
                                                InputMode = Some "decimal"
                                                AriaLabel = Some "Betrag Restaurant"
                                                ClassName = Some (Input.amountFieldEndClass false) }
                                    ]
                                ]
                            ]
                        ]
                        note "Ungültig: amountFieldEndClass true färbt die Ziffern und den Rand rot, auch mit Fokus, ohne Schütteln. pillWhen und amountStepWhen mit locked: gesperrt, solange der eigene Aufruf läuft (aria-disabled, gedämpft, ohne Hover); das Feld steht dann ReadOnly."
                        Html.div [
                            prop.className "flex items-center gap-2.5 max-w-xs"
                            prop.children [
                                Button.pillWhen true "styleguide-pill-locked" "Rest für Drogerie" "Rest" ignore
                                Html.div [
                                    prop.className "w-[104px]"
                                    prop.children [
                                        Input.text
                                            { Input.textInputDefaults with
                                                Value = "50,00"
                                                Placeholder = "0,00"
                                                InputMode = Some "decimal"
                                                AriaLabel = Some "Betrag Drogerie"
                                                AriaInvalid = true
                                                ClassName = Some (Input.amountFieldEndClass true) }
                                    ]
                                ]
                            ]
                        ]
                        Html.div [
                            prop.className "grid grid-cols-6 gap-1 max-w-xs"
                            prop.children [
                                for label in [ "-50"; "-20"; "-10"; "+10"; "+20"; "+50" ] do
                                    Button.amountStepWhen true "styleguide-step-locked" label label ignore
                            ]
                        ]
                        Feedback.sheetLineWrapping
                            ({ Tone = Feedback.Tone.Ok; Action = "182,90 € aus 3 Kategorien zurückgenommen"; Detail = None; Act = Some { Label = "Rückgängig"; OnClick = ignore } } : Feedback.Message)
                        note "viewBlock: ein Knopf über die volle Breite auch ab md (Knopf unten im Panel Minus ausgleichen)."
                        Html.div [
                            prop.className "max-w-sm"
                            prop.children [ Button.viewBlock { Button.defaultProps with Text = "142,00 € zurücknehmen"; OnClick = ignore } ]
                        ]
                        subTitle "Zeile Monatserster und leiser Textknopf"
                        note "dueEntry: Eintrag mit etwas zu tun, am PC Pille 30 px in Gelb (offen) oder im Akzent (aktiv), am Handy (compact) offen ein Textknopf in Gelb mit „›“. dueDone: erledigt „✓ …“ in text-secondary, kein Knopf. hideIcon: ✕ 48 px in text-muted, „Monatserster ausblenden“ am Handy. quietMutedText: „Ausblenden“ am PC, ein Knopf am Zeilenende, zentriert; quietMutedLink ist dagegen ein Link unten im Panel, links und unterstrichen. Zeile Monatserster der Budget-Seite (budgeting-xq9zb). quietText: leiser Textknopf. quietTextFor: dasselbe mit aria-label, wenn der Text mehrfach steht (Umbenennen je Gruppe, Seite Kategorien). quietToggle: dasselbe als Schalter, der Text sagt den Stand, bricht nicht um (Alle Gruppen aufklappen, Karte Report). disclosureSectionHead: Kopf eines eingeklappten Abschnitts. orderNameRow: Name mit Pfeilen für die Reihenfolge."
                        Html.div [
                            prop.className "flex flex-wrap items-center gap-x-2.5"
                            prop.children [
                                Button.dueEntry "styleguide-due-open" false None None Button.DueOpen "28 Targets prüfen" ignore
                                Button.dueEntry "styleguide-due-active" false None None Button.DueActive "1 Überzogene decken" ignore
                                Button.dueDone "styleguide-due-done" false None "✓ Targets angewendet"
                                Button.quietMutedText "styleguide-quiet-muted-text" "Ausblenden" ignore
                            ]
                        ]
                        Html.div [
                            prop.className "flex flex-wrap items-center gap-x-2.5"
                            prop.children [
                                Button.dueEntry "styleguide-due-open-compact" true None None Button.DueOpen "28 Targets prüfen ›" ignore
                                Button.dueDone "styleguide-due-done-compact" true None "✓ angewendet"
                                Button.hideIcon "styleguide-hide-icon" "Monatserster ausblenden" ignore
                            ]
                        ]
                        Button.quietText "styleguide-quiet-text" "Ausblenden" ignore
                        Button.quietTextFor "styleguide-quiet-text-for" "Gruppe umbenennen" "Umbenennen" ignore
                        // ledger-rd7gb: der Knopf zu den Gelöschten unten in der Übersicht im Panel des Kassenbuchs.
                        note "quietMutedLink: leiser Textlink, 12 px text-muted, unterstrichen, links ausgerichtet (n gelöschte Buchungen zeigen, Übersicht im Panel des Kassenbuchs)."
                        Html.div [
                            prop.className "flex flex-col max-w-sm"
                            prop.children [ Button.quietMutedLink "styleguide-quiet-muted-link" "31 gelöschte Buchungen zeigen" ignore ]
                        ]
                        // ledger-dxxj7: der Knopf am Ende der Tastenleiste des Kassenbuchs, zu und offen.
                        note "keyHintToggle: Knopf am Ende einer Tastenleiste, 28 px hoch, Radius 6 px, Rand border, 12 px text-secondary, klappt eine zweite Zeile auf (Alle Kürzel, Tastenleiste des Kassenbuchs); der Name ist der sichtbare Text, den Stand sagen ▾/▴ und aria-expanded."
                        Html.div [
                            prop.className "flex flex-wrap items-center gap-x-2.5"
                            prop.children [
                                Button.keyHintToggle "styleguide-key-hint-toggle" "Alle Kürzel" false ignore
                                Button.keyHintToggle "styleguide-key-hint-toggle-open" "Alle Kürzel" true ignore
                            ]
                        ]
                        // disclosureSectionHead: Kopf eines eingeklappten Abschnitts ("Deaktiviert (n)", Seite Kategorien).
                        Button.disclosureSectionHead "styleguide-section-head" "styleguide-section-block" "Deaktiviert (2)" false ignore
                        // disclosureLead: Dreieck vorn wie in der Skizze der Steckbriefe (factsheets-rxszj), Gruppe des
                        // Eingangskorbs mit Zahl und „Beendet (n)“ als Textzeile.
                        Button.disclosureLead Button.LeadGroupRow "styleguide-lead-group" "styleguide-lead-group-block" "Versicherungen" (Some "3") true ignore
                        Button.disclosureLead Button.LeadToggle "styleguide-lead-toggle" "styleguide-lead-toggle-block" "Beendet (1)" None false ignore
                        // rowTextButton: Kleinknöpfe am Ende einer Zeile im Eingangskorb der Steckbriefe (32 px ab md).
                        Html.div [
                            prop.className "flex flex-wrap items-center gap-2"
                            prop.children [
                                Button.rowTextButton Button.RowMuted "styleguide-row-muted" "Essen: keiner nötig" false "Keiner nötig" ignore
                                Button.rowTextButton Button.RowOutlinedAccent "styleguide-row-accent" "Essen: Steckbrief anlegen" false "+ Steckbrief" ignore
                                Button.rowTextButton Button.RowSecondary "styleguide-row-secondary" "Essen zurückholen" false "Zurückholen" ignore
                                Button.rowTextButton Button.RowAccent "styleguide-row-plain-accent" "Umkehren: Markt" false "Umkehren" ignore
                                Button.rowTextButton Button.RowSecondary "styleguide-row-busy" "Friseur zurückholen" true "Zurückholen" ignore
                            ]
                        ]
                        // orderNameRow: Zeile mit Pfeilen für die Reihenfolge (Seite Kategorien, budgeting-sn2sn), als erste Zeile mit
                        // gedämpftem Pfeil nach oben.
                        Button.orderNameRow "styleguide-order-row" "styleguide-order-row" "Drogerie bearbeiten" "Drogerie" ignore ignore false true ignore ignore
                        // budgeting-z3we7: das Pause-Symbol am Ende einer Zeile der Vorschau Targets anwenden.
                        subTitle "Symbol am Ende einer Zeile"
                        note "rowIconAction: randlos, am Handy 48×48 (Radius 12), ab md 32×32 (Radius 8), Hover nur die Fläche, Fokusrand nach innen. Idle, Busy (dreht, aria-busy und aria-disabled, Label „<Name> wird pausiert“) und Locked (aria-disabled, ohne Dämpfung), Blocked (gedämpft, aria-disabled, ein Tipp zeigt den Grund; aria-describedby auf den Hinweis, solange er steht, hier auf ErrorDisplay.attentionNoteSlot in der Karte ErrorDisplay). Daneben Input.checkboxNativeWhen: gesperrt, solange die Pause der Zeile läuft."
                        Html.div [
                            prop.className "flex items-center gap-2 max-w-sm"
                            prop.children [
                                Input.checkboxNativeWhen true true ignore
                                Html.span [ prop.className "flex-1 text-sm text-text-primary"; prop.text "Kleidung" ]
                                Button.rowIconAction "styleguide-row-icon-idle" "Lebensmittel für Dezember pausieren" Button.RowIconIdle (Icons.pause Icons.Row Icons.Inherit) ignore
                                Button.rowIconAction "styleguide-row-icon-busy" "Kleidung wird pausiert" Button.RowIconBusy (Icons.pause Icons.Row Icons.Inherit) ignore
                                Button.rowIconAction "styleguide-row-icon-locked" "Urlaub für Dezember pausieren" Button.RowIconLocked (Icons.pause Icons.Row Icons.Inherit) ignore
                                Button.rowIconAction "styleguide-row-icon-blocked" "Max Beispiel löschen" (Button.RowIconBlocked (Some "styleguide-attention-slot")) (Icons.x Icons.Row Icons.Inherit) ignore
                            ]
                        ]
                        // infrastructure-hndrc: eine Antwort auf „Wer bist du?“.
                        subTitle "Wahl über die volle Breite"
                        note "choiceRow: 56 px hoch, Rand border-strong auf surface-elevated, Name links, Pfeil rechts. Gilt mit dem Tipp."
                        Html.div [
                            prop.className "max-w-sm"
                            prop.children [ Button.choiceRow "styleguide-choice" "styleguide-choice-row" "Max" ignore ]
                        ]
                        // budgeting-w9yt4: „Bearbeiten“ im Kopf des Blocks Angepinnt, Pin-Knopf im Kategorie-Detail (beide Stände),
                        // Platz eines fehlenden Pfeils, „Lösen“ (×) und Zeilen zum Ankreuzen im Sheet Angepinnt (angekreuzt,
                        // markiert, leer).
                        Button.quietAccentText "styleguide-quiet-accent-text" "Bearbeiten" ignore
                        Button.quietAccentTextStart "styleguide-quiet-accent-text-start" "Erwartete Einnahmen ansehen" ignore
                        Html.div [
                            prop.className "flex items-center gap-2"
                            prop.children [
                                Button.pinToggle "styleguide-pin-off" false ignore
                                Button.pinToggle "styleguide-pin-on" true ignore
                                Button.orderArrowGap ()
                                Button.removeIcon "styleguide-remove-icon" "Lebensmittel lösen" ignore
                                // Gesperrt (`removeIconWhen true`): die einzige Zeile im Split-Editor, die bleiben muss.
                                Button.removeIconWhen true "styleguide-remove-icon-locked" "Zeile entfernen" ignore
                            ]
                        ]
                        Html.div [
                            prop.className "rounded-[14px] border border-border-subtle overflow-hidden"
                            prop.children [
                                Button.checkRow "styleguide-check-row" "styleguide-check-row-1" true false ignore [ Html.span [ prop.className "flex-1"; prop.text "Lebensmittel" ] ]
                                Button.checkRow "styleguide-check-row" "styleguide-check-row-2" false true ignore [ Html.span [ prop.className "flex-1"; prop.text "Drogerie (markiert)" ] ]
                                Button.checkRow "styleguide-check-row" "styleguide-check-row-3" false false ignore [ Html.span [ prop.className "flex-1"; prop.text "Auto" ] ]
                            ]
                        ]
                    ]
                ]
            ]
        ]
    ]

let private cardSection =
    section "4. Card" [
        note "Inhaltsblöcke. emptyState sagt was als Nächstes zu tun ist. styleguide.md §5."
        // data-ds-card markiert die Sektion für den Export-Bundle-Build
        // (scripts/export-design-system.mjs, design-system-t82sg): das Skript
        // schneidet dieses Element aus der gerenderten Route heraus und schreibt es
        // 1:1 nach dist/design-system/preview/components-card.html.
        Html.div [
            prop.custom ("data-ds-card", "components-card")
            prop.custom ("data-ds-card-name", "Card")
            prop.custom ("data-ds-card-subtitle", "Standard-, Glas- und Leerzustand-Karten")
            prop.custom ("data-ds-group", "Components")
            prop.className "space-y-4"
            prop.children [
                Primitives.Grid.two [
                    Card.standard [
                        Card.headerSimple "Standard"
                        Card.body [ Html.p [ prop.className "text-sm text-text-secondary"; prop.text "Der Default-Inhaltsblock." ] ]
                    ]
                    Card.glass [
                        Card.headerSimple "Glass"
                        Card.body [ Html.p [ prop.className "text-sm text-text-secondary"; prop.text "Blur-Hintergrund." ] ]
                    ]
                ]
                Card.emptyState
                    (Icons.banknotes Icons.XL Icons.Default)
                    "Noch keine Transaktionen"
                    "Starte einen Sync, um Transaktionen zu importieren."
                    (Some (Button.primary "Sync starten" ignore))
                Html.div [
                    prop.className "max-w-[208px]"
                    prop.children [ Card.emptyStateCompact "Keine Konten" "Im Kassenbuch steht noch kein Konto." ]
                ]
                Html.div [
                    prop.className "max-w-sm"
                    prop.children [ Card.allDone "styleguide-all-done" "Alles erledigt" "Neue Aufgaben erscheinen nach dem nächsten Import." ]
                ]
                // still: Karte ohne Hover, wenn sie die ganze Seite ist („Wer bist du?“, infrastructure-hndrc).
                Html.div [
                    prop.className "max-w-sm"
                    prop.children [
                        Card.still "styleguide-card-still" "flex flex-col gap-2" [
                            Html.p [ prop.className "text-sm text-text-secondary"; prop.text "still: ohne Hover und Übergang." ]
                        ]
                    ]
                ]
                // sheetMessage: leerer Zustand oder Ergebnis in einem Sheet, ohne Rahmen (Sheet „Abrufen“, banking-import-d0fey);
                // ein gelungenes Ergebnis zeigt den Kopf in Grün.
                Primitives.Grid.two [
                    // Der laufende Abruf mit Spinner wie im Sheet „Abrufen“ (`sheetMessageBusy`).
                    Card.sheetMessageBusy "styleguide-sheet-message" "Rufe ab…" "Umsätze werden geladen und mit Regeln kategorisiert."
                    Card.sheetMessage "styleguide-sheet-message-success" true "3 neue Buchungen" "2 per Regel kategorisiert, 1 ohne Kategorie."
                ]
                // sheetResult: Ergebnis mit Rahmen und einer Zeile je Bank (Sheet „Abrufen“, banking-import-kxjj1): normal,
                // mit Problem rot samt Satz, Teilerfolg mit der Zahl normal und dem Satz rot, übersprungen gedämpft samt Grund,
                // „braucht dich“ gelb mit Satz und Knopf („TAN nötig“, banking-import-nqgt0).
                Primitives.Grid.two [
                    Card.sheetResult
                        "styleguide-sheet-result"
                        true
                        "5 neue Buchungen"
                        "3 per Regel kategorisiert, 2 ohne Kategorie."
                        [ { Label = "ING"; Value = "3 neu"; Tone = Card.ResultRowTone.Plain; Note = None; Action = None }
                          { Label = "Comdirect"; Value = "2 neu"; Tone = Card.ResultRowTone.Plain; Note = None; Action = None } ]
                    Card.sheetResult
                        "styleguide-sheet-result-problem"
                        false
                        "Nichts Neues"
                        "Seit dem letzten Abruf gibt es keine neuen Umsätze."
                        [ { Label = "ING"; Value = "nicht abgerufen"; Tone = Card.ResultRowTone.Alert
                            Note = Some "Die ING hat die Anmeldung abgelehnt (Code 9800)."; Action = None }
                          { Label = "Comdirect"; Value = "übersprungen"; Tone = Card.ResultRowTone.Muted; Note = Some "nicht eingerichtet"; Action = None } ]
                    Card.sheetResult
                        "styleguide-sheet-result-partial"
                        true
                        "3 neue Buchungen"
                        "3 per Regel kategorisiert."
                        [ { Label = "ING"; Value = "3 neu"; Tone = Card.ResultRowTone.Partial
                            Note = Some "Das Tagesgeldkonto ließ sich nicht abrufen."; Action = None } ]
                    Card.sheetResult
                        "styleguide-sheet-result-attention"
                        true
                        "3 neue Buchungen"
                        "2 per Regel kategorisiert, 1 ohne Kategorie."
                        [ { Label = "ING"; Value = "3 neu"; Tone = Card.ResultRowTone.Plain; Note = None; Action = None }
                          { Label = "Consors"; Value = "TAN nötig"; Tone = Card.ResultRowTone.Attention
                            Note = Some "Die Consorsbank verlangt eine TAN."; Action = Some ("TAN eingeben", ignore) } ]
                ]
                // Bankvergleich im Kassenbuch (ledger-j7ke3): unter der Kopfzeile eines Kontos mit Bankstand. Passt er,
                // bankMatch; weicht er ab, bankDeviation mit der Abweichung in Gelb und den Zeilen Bank, Bestätigt, Noch
                // nicht bei der Bank. Die Stände folgen §2 (hell, negativ Rot), „Noch nicht bei der Bank“ bleibt gedämpft.
                // Am PC mindestens 340 px, am Handy volle Breite. In der Seitenleiste dazu „weicht ab“ (SidebarAccount.Hint).
                note "Bankvergleich: Card.bankMatch, wenn der Stand zur Bank passt; Card.bankDeviation, wenn er abweicht (rechts mit negativen Ständen in Rot)."
                Card.bankMatch "styleguide-bank-match" "Bank stimmt · heute 21:30"
                Html.div [
                    prop.className "flex flex-wrap gap-4"
                    prop.children [
                        Card.bankDeviation "styleguide-bank-deviation" "min-w-[340px]" "Weicht um +12,40 € von der Bank ab" [
                            { Label = "Bank, heute 21:30"; Value = "3.237,67 €"; ValueColor = Tokens.Colors.textPrimary }
                            { Label = "Bestätigt"; Value = "3.225,27 €"; ValueColor = Tokens.Colors.textPrimary }
                            { Label = "Noch nicht bei der Bank"; Value = "-45,00 €"; ValueColor = Tokens.Colors.textSecondary }
                        ]
                        Card.bankDeviation "styleguide-bank-deviation-negative" "min-w-[340px]" "Weicht um -20,00 € von der Bank ab" [
                            { Label = "Bank, gestern 07:05"; Value = "-312,40 €"; ValueColor = Tokens.Colors.error }
                            { Label = "Bestätigt"; Value = "-292,40 €"; ValueColor = Tokens.Colors.error }
                            { Label = "Noch nicht bei der Bank"; Value = "-20,00 €"; ValueColor = Tokens.Colors.textSecondary }
                        ]
                    ]
                ]
                // Depot-Ansicht (ledger-qj7tk): bei einem Wertpapierkonto steht an der Stelle des Bankvergleichs die
                // Bewertungslücke, neutral grau (im Budget mit dem Betrag für „Zu verteilen“, außerhalb mit dem Monat der
                // nächsten Bewertung). Ist ein Kauf oder Verkauf nicht zugeordnet, darüber der Hinweis mit „Zur Buchung ›“.
                subTitle "Card.valuationGap / Card.unassignedTrade"
                note "Depot: Card.valuationGap, wenn Kurswert und Stand zwischen zwei Bewertungen auseinanderliegen (im Budget, außerhalb und im Budget mit einem Übertrag, zu dem sich im Bestand noch nichts geändert hat); Card.unassignedTrade, wenn ein Kauf oder Verkauf nicht zugeordnet ist (mit und ohne Kauf-Kandidat)."
                Html.div [
                    prop.className "flex flex-wrap gap-4"
                    prop.children [
                        Card.valuationGap "styleguide-valuation-gap" "min-w-[340px]" "Kurswert heute +162,83 € gegenüber dem Stand" [
                            { Label = "Kurswert, 18.12. 17:30"; Value = "44.349,13 €"; ValueColor = Tokens.Colors.textPrimary; Mono = true }
                            { Label = "Stand, bewertet am 01.12."; Value = "44.186,30 €"; ValueColor = Tokens.Colors.textPrimary; Mono = true }
                            { Label = "Mit der nächsten Bewertung nach „Zu verteilen“"; Value = "+162,83 €"; ValueColor = Tokens.Colors.successSoft; Mono = true }
                        ]
                        Card.valuationGap "styleguide-valuation-gap-outside" "min-w-[340px]" "Kurswert heute +1.009,33 € gegenüber dem Stand" [
                            { Label = "Kurswert, 18.12. 17:30"; Value = "19.159,73 €"; ValueColor = Tokens.Colors.textPrimary; Mono = true }
                            { Label = "Stand, bewertet am 01.12."; Value = "18.150,40 €"; ValueColor = Tokens.Colors.textPrimary; Mono = true }
                            { Label = "Nächste Bewertung, ohne Budget-Wirkung"; Value = "Januar"; ValueColor = Tokens.Colors.textSecondary; Mono = false }
                        ]
                        Card.valuationGap "styleguide-valuation-gap-transfer" "min-w-[340px]" "Kurswert heute -4.837,17 € gegenüber dem Stand" [
                            { Label = "Kurswert, 18.12. 17:30"; Value = "44.349,13 €"; ValueColor = Tokens.Colors.textPrimary; Mono = true }
                            { Label = "Stand, bewertet am 01.12."; Value = "49.186,30 €"; ValueColor = Tokens.Colors.textPrimary; Mono = true }
                            { Label = "Übertrag ohne Änderung im Bestand"; Value = "-5.000,00 €"; ValueColor = Tokens.Colors.textSecondary; Mono = true }
                            { Label = "Mit der nächsten Bewertung nach „Zu verteilen“"; Value = "+162,83 €"; ValueColor = Tokens.Colors.successSoft; Mono = true }
                        ]
                    ]
                ]
                Card.unassignedTrade
                    "styleguide-unassigned-trade"
                    "Kauf oder Verkauf nicht zugeordnet"
                    "Welt-ETF Beispiel: 10 Stück mehr als bei der Bewertung am 01.12. Ordne die Buchung vom Extra-Konto als Übertrag zu, dann bewertet BB den vollen Kurswert."
                    (Some (Button.quietAccentText "styleguide-unassigned-trade-jump" "Zur Buchung ›" ignore))
                Card.unassignedTrade
                    "styleguide-unassigned-trade-plain"
                    "Kauf oder Verkauf nicht zugeordnet"
                    "Geldmarkt-ETF Beispiel: 12 Stück, noch nicht bewertet. Setze den Kauf als Übertrag auf dieses Konto, dann bewertet BB den vollen Kurswert."
                    None
                // Steckbriefe (design-system-hcexn, Skizze der Steckbriefe): Karte mit Kachel und Sammeltopf mit
                // gemeinsamem Betrag. Am PC heben sich die Karten beim Hover (§6), am Handy nicht. Ausgedachte Daten.
                subTitle "Card.factsheet / Card.factsheetGroup"
                note "Steckbriefe: Karte mit Termin bald (Gelb mit „in N Tagen“), gekündigt, ohne Target (rechts kein Betrag), gewählt; Sammeltopf mit dem Betrag einmal für zwei Steckbriefe. Am PC heben sich die Karten beim Hover."
                Html.div [
                    prop.className "grid grid-cols-1 gap-2.5 md:grid-cols-2"
                    prop.children [
                        Html.div [
                            prop.className "md:col-span-2"
                            prop.children [
                                Card.factsheetGroup {
                                    TestId = "styleguide-factsheet-group"
                                    Category = "Handy"
                                    Group = "Alltag"
                                    Amount = "49,98 €"
                                    Rhythm = "im Monat"
                                    Members = [
                                        { TestId = "styleguide-factsheet-group-a"; Provider = "Wellenfunk Mobil"; Person = "Roman"
                                          State = Card.FactsheetState.Running; Due = "Kündigung bis 02.03.2027"; DaysUntilDue = Some 77
                                          Selected = false; OnSelect = ignore }
                                        { TestId = "styleguide-factsheet-group-b"; Provider = "Funkfeld"; Person = "Lena"
                                          State = Card.FactsheetState.Running; Due = "Kündigung bis 19.08.2027"; DaysUntilDue = Some 247
                                          Selected = false; OnSelect = ignore }
                                    ]
                                }
                            ]
                        ]
                        Card.factsheet {
                            TestId = "styleguide-factsheet-soon"; Provider = "Lindwurm Versicherung"; Category = "Haftpflicht"
                            Kind = "Versicherung"; Amount = Some "118,00 €"; Rhythm = "im Jahr"; State = Card.FactsheetState.Running
                            Due = "Kündigung bis 31.12.2026"; DaysUntilDue = Some 16; Selected = false; OnSelect = ignore }
                        Card.factsheet {
                            TestId = "styleguide-factsheet-selected"; Provider = "Kinoflux"; Category = "Streaming"; Kind = "Abo"
                            Amount = Some "12,99 €"; Rhythm = "im Monat"; State = Card.FactsheetState.Running
                            Due = "jederzeit kündbar · frühestens 15.01.2027"; DaysUntilDue = None; Selected = true; OnSelect = ignore }
                        Card.factsheet {
                            TestId = "styleguide-factsheet-cancelled"; Provider = "Glasnetz Süd"; Category = "Internet"
                            Kind = "sonstiger Vertrag"; Amount = Some "49,99 €"; Rhythm = "im Monat"; State = Card.FactsheetState.Cancelled
                            Due = "endet am 31.01.2027"; DaysUntilDue = None; Selected = false; OnSelect = ignore }
                        Card.factsheet {
                            TestId = "styleguide-factsheet-no-target"; Provider = "Bücherei Nord"; Category = "Bildung"; Kind = "frei"
                            Amount = None; Rhythm = ""; State = Card.FactsheetState.Running; Due = "kein Termin"
                            DaysUntilDue = None; Selected = false; OnSelect = ignore }
                    ]
                ]
            ]
        ]
    ]

let private badgeSection =
    section "5. Badge" [
        note "Kompakter Status/Label. Semantisch + Domänen-Status. styleguide.md §5."
        // data-ds-card (s. cardSection) ist der Export-Marker für components-badge.html.
        Html.div [
            prop.custom ("data-ds-card", "components-badge")
            prop.custom ("data-ds-card-name", "Badge")
            prop.custom ("data-ds-card-subtitle", "Semantische Status-Badges und Zähler")
            prop.custom ("data-ds-group", "Components")
            prop.className "space-y-3"
            prop.children [
                row [
                    Badge.success "Aktiv"
                    Badge.warning "Review"
                    Badge.warning "in YNAB geändert"
                    Badge.error "Fehler"
                    Badge.info "Neu"
                ]
                row [
                    Badge.imported ()
                    Badge.pendingReview ()
                    Badge.autoCategorized ()
                    Badge.uncategorized ()
                    Badge.count 5
                ]
                note "Neutral trägt einen Stand ohne Wertung."
                row [
                    Badge.neutral "Neutral"
                ]
                note "Klein, für den Stand in einer Listenzeile (Tab Historie). In YNAB geändert und teilweise geschrieben in Gelb: braucht dich (ADR 0087). Teilweise geschrieben: eine Target-Änderung, deren Datum in Schritt 2 nicht gesetzt ist."
                row [
                    Badge.errorSmall "fehlgeschlagen"
                    Badge.warningSmall "in YNAB geändert"
                    Badge.warningSmall "teilweise geschrieben"
                    Badge.neutralSmall "noch offen"
                    Badge.neutralSmall "in BB ersetzt"
                ]
                note "In BB ersetzt (budgeting-dgrp7): eine Rückschreibung, die eine spätere Entscheidung in BB zurückgezogen hat. Neutral, ohne Wertung: nichts ist schiefgegangen, die neuere Entscheidung gilt."
                note "Marke einer Buchung, die nicht mehr zählt (ledger-k2p9w): das Wort ihres Grunds, neutral wie jeder Stand ohne Wertung."
                row [
                    for removal in allRemovalViews do
                        Badge.neutralSmall (removalWord removal)
                ]
                note "Am PC steht in der Payee-Zelle der Tabelle nur das gedämpfte Papierkorb-Symbol, damit der Name Platz behält; das Wort des Grunds steht in title und aria-label, Hover zeigt es."
                row [
                    for removal in allRemovalViews do
                        Components.Ledger.View.removedStatusIcon removal
                ]
                note "Stand der Bankverbindung (BankConnectionBadge) in der Karte Comdirect-Verbindung. „Nicht verbunden“ ist gelb, wenn Comdirect eingerichtet ist (Zugangsdaten und Konto-Id gesetzt, der nächste Abruf braucht dich), ohne Einrichtung grau (banking-import-gc66m)."
                row [
                    Components.BankConnectionBadge.view true BankConnected
                    Components.BankConnectionBadge.view true BankChallengePending
                    Components.BankConnectionBadge.view true BankDisconnected
                    Components.BankConnectionBadge.view false BankDisconnected
                    Components.BankConnectionBadge.unreadable ()
                ]
            ]
        ]
    ]

let private moneySection =
    section "6. Money" [
        note "Jede Geldanzeige. Die Vorzeichen-Farbe wird automatisch gesetzt (positiv Grün, negativ Rot), ohne Glow; nicht manuell überschreiben. styleguide.md §2/§5."
        // data-ds-card (s. cardSection) ist der Export-Marker für components-money.html.
        Html.div [
            prop.custom ("data-ds-card", "components-money")
            prop.custom ("data-ds-card-name", "Money")
            prop.custom ("data-ds-card-subtitle", "Beträge klein bis groß, positiv, negativ und null")
            prop.custom ("data-ds-group", "Components")
            prop.className "space-y-3"
            prop.children [
                Primitives.HStack.md [
                    Html.div [ prop.className "flex flex-col gap-1"; prop.children [ Money.simple 1234.56m "EUR"; caption "positiv (simple)" ] ]
                    Html.div [ prop.className "flex flex-col gap-1"; prop.children [ Money.simple -89.90m "EUR"; caption "negativ (simple)" ] ]
                ]
                Primitives.HStack.md [
                    Html.div [ prop.className "flex flex-col gap-1"; prop.children [ Money.large 2500.00m "EUR"; caption "large" ] ]
                ]
                Html.div [ prop.className "flex flex-col gap-1"; prop.children [ Money.hero 4280.42m "EUR"; caption "hero (Balance)" ] ]
                Html.div [
                    prop.className "flex flex-col gap-1"
                    prop.children [
                        Primitives.HStack.md [
                            Money.availablePill 312.40m "EUR"
                            Money.availablePill 0m "EUR"
                            Money.availablePill -18.20m "EUR"
                        ]
                        caption "availablePill: Geld da, 0, Minus. Nur in der Spalte Verfügbar der Budget-Liste. Am Handy 4 px oben und unten, Radius 13 px, ab md 3 px und Radius 12 px (design-system-y63wj)"
                    ]
                ]
                Html.div [
                    prop.className "flex flex-col gap-1"
                    prop.children [ Money.transactionDeleted -89.90m "EUR"; caption "transactionDeleted (Buchung zählt nicht mehr, ledger-p3n8k)" ]
                ]
                Html.div [
                    prop.className "flex flex-col gap-1"
                    prop.children [ Money.accountBalance 1250.40m "EUR"; caption "accountBalance (ohne führendes Plus, ledger-x0yga)" ]
                ]
                Html.div [
                    prop.className "max-w-sm space-y-1"
                    prop.children [
                        ErrorDisplay.cardCompactWith "Erneut laden" "Kontostände konnten nicht geladen werden" (Some ignore)
                        Primitives.HStack.md [ Loading.amountSkeleton (); Money.balanceUnavailable () ]
                        caption "Kontostand: lädt (Loading.amountSkeleton) und gescheitert (balanceUnavailable), darüber cardCompactWith (ledger-vq2g8)"
                    ]
                ]
            ]
        ]
    ]

let private statsSection =
    section "7. Stats" [
        note "KPI-/Kennzahl-Kacheln. Vollständige Tabellen → Table. styleguide.md §5."
        // data-ds-card (s. cardSection) ist der Export-Marker für components-stats.html.
        Html.div [
            prop.custom ("data-ds-card", "components-stats")
            prop.custom ("data-ds-card-name", "Stats")
            prop.custom ("data-ds-card-subtitle", "Kennzahlen-Kacheln mit Icon, Trend und Raster")
            prop.custom ("data-ds-group", "Components")
            prop.children [
                Html.div [
                    prop.className "grid max-w-md grid-cols-2 gap-3 mb-4"
                    prop.children [
                        Stats.panelFigure "Zugewiesen" (Money.panelFigureValue 1250.00m "EUR")
                        Stats.panelFigure "Verfügbar" (Money.availableFigure 830.40m "EUR")
                        Stats.panelFigure "Verfügbar" (Money.availableFigure 0m "EUR")
                        Stats.panelFigure "Verfügbar" (Money.availableFigure -42.10m "EUR")
                    ]
                ]
                caption "Stats.panelFigure: Summen-Kachel im Panel ohne Auswahl, ohne Hover (design-system-y63wj). Der Wert ist Money.panelFigureValue (neutral) oder Money.availableFigure (über 0 success, 0 text-muted, unter 0 error, budgeting-me13q)"
                Stats.grid [
                    Stats.withIcon "Transaktionen" "1.234" (Icons.banknotes Icons.MD Icons.Default)
                    Stats.withTrend "Importe" "42" (Stats.Trend.Up 12.5m)
                    Stats.syncCount 8
                ]
                subTitle "Monatsbalken"
                note "Stats.monthBars: je Monat ein Balken mit Monat und Betrag, ohne waagrechtes Scrollen. Der laufende Monat ist neutral gestrichelt und trägt \"läuft\", der Akzent bleibt für Ausgewähltes (ADR 0087). Ein Monat ohne Wert zeigt einen flachen Balken. Überwiegen Erstattungen, steht der Betrag neutral mit Plus da, Rot heißt auf der Budget-Seite \"im Minus\". Darüber die Wertzeile: Maus, Tipp oder Tab-Taste wählen einen Balken, die Zeile zeigt Monat und genauen Betrag und der Balken wird etwas heller, ohne Fokus-Ring. Ohne Auswahl bleibt die Zeile leer und hält ihre Höhe. Für Screenreader eine Liste, je Balken ein Label mit demselben Inhalt, getrennt mit Komma statt \"·\". Der gewählte Balken hebt zusätzlich seinen Monatsnamen hervor."
                Html.div [
                    prop.className "max-w-sm space-y-4"
                    prop.children [
                        let bar key month amount percent label : Stats.MonthBar =
                            { Key = key
                              Label = label
                              MonthText = month
                              AmountText = amount
                              Percent = percent
                              Running = false }
                        let bars =
                            [ bar "2026-05-01" "Mai" "320" 64 "Mai 2026 · 320,40 €"
                              bar "2026-06-01" "Jun" "0" 0 "Juni 2026 · 0,00 €"
                              bar "2026-07-01" "Jul" "500" 100 "Juli 2026 · 499,90 €"
                              bar "2026-08-01" "Aug" "+20" 0 "August 2026 · +20,40 €"
                              bar "2026-09-01" "Sep" "410" 82 "September 2026 · 410,15 €"
                              { bar "2026-10-01" "Okt" "150" 30 "Oktober 2026 · 150,00 € · läuft noch" with Running = true } ]
                        Stats.monthBars "Ausgaben der letzten 6 Monate" bars
                        caption "Stats.monthBars: laufender Monat, Null und Erstattungsüberschuss mit Plus. Maus darüber, Tipp oder Tab-Taste füllt die Wertzeile"
                        Html.div [
                            prop.custom ("data-testid", "styleguide-month-bars-chosen")
                            prop.children [ Stats.monthBarsChosen "Ausgaben der letzten 6 Monate, Juli gewählt" "2026-07-01" bars ]
                        ]
                        caption "Stats.monthBarsChosen: Juli gewählt, die Wertzeile zeigt Monat und genauen Betrag"
                        Stats.monthBarsPlaceholder 6
                        caption "Stats.monthBarsPlaceholder: beim Laden, gleich hoch"
                        let stacked key label running selected lower upper : Stats.StackedBar =
                            { Key = key
                              Label = label
                              Year = None
                              AriaLabel = $"{label}: im Budget und außerhalb"
                              Running = running
                              Selected = selected
                              Lower = lower
                              Upper = upper }
                        Stats.stackedMonthBars
                            "styleguide-wealth"
                            "Vermögen je Monatsende"
                            { Ticks = [ "0", 0.0; "20.000", 25.0; "40.000", 50.0; "60.000", 75.0; "80.000", 100.0 ]; Zero = 0.0 }
                            (Some (2, "Depot ab Okt 2026"))
                            [ stacked "aug" "Aug" false false 61.0 0.0
                              stacked "sep" "Sep" false false 62.0 0.0
                              stacked "okt" "Okt" false false 63.0 19.0
                              stacked "nov" "Nov" false false 64.0 22.0
                              stacked "dez" "Dez" true true 65.0 24.0 ]
                            ignore
                        caption "Stats.stackedMonthBars: Report „Vermögen“, im Budget unten, außerhalb darüber. Der gewählte Balken auf getönter Spalte, ←→ tragen den Fokus, Enter wählt"
                        Stats.stackedMonthBars
                            "styleguide-wealth-minus"
                            "Vermögen je Monatsende, einmal im Minus"
                            { Ticks = [ "-50.000", 0.0; "0", 33.33; "50.000", 66.67; "100.000", 100.0 ]; Zero = 33.33 }
                            None
                            [ stacked "aug" "Aug" false false -15.0 0.0
                              stacked "sep" "Sep" false false 32.0 0.0
                              stacked "okt" "Okt" false true 34.0 12.0 ]
                            ignore
                        caption "Stats.stackedMonthBars mit negativer Summe: die Skala beginnt unter 0, das Segment hängt nach unten"
                        let spark i percent tone : Stats.SparkBar =
                            { Key = $"spark-{i}"; Percent = percent; Tone = tone; MonthText = [| "Nov"; "Dez"; "Jan"; "Feb"; "Mär"; "Apr"; "Mai"; "Jun"; "Jul"; "Aug"; "Sep"; "Okt" |].[i] }
                        let sparks =
                            [ for i, (percent, tone) in
                                  List.indexed
                                      [ 30, Stats.SparkMuted; 40, Stats.SparkMuted; 88, Stats.SparkOver; 67, Stats.SparkOver
                                        50, Stats.SparkOver; 100, Stats.SparkOver; 75, Stats.SparkOver; 38, Stats.SparkWithin
                                        96, Stats.SparkOver; 0, Stats.SparkWithin; 67, Stats.SparkOver; 96, Stats.SparkOver ] ->
                                  spark i percent tone ]
                        // Die PC-Fassung braucht einen Container ab 840 px, erst dort greift der Abstand von 3 px.
                        Html.div [
                            prop.className "overflow-x-auto"
                            prop.children [
                                Html.div [
                                    prop.custom ("data-testid", "styleguide-spark-bars-wide")
                                    prop.className "@container w-[840px]"
                                    prop.children [
                                        Html.div [
                                            prop.className "h-8 w-[132px]"
                                            prop.children [ Stats.sparkBars "Ausgaben der letzten 12 Monate, 8 über dem Target" (Some 42) sparks ]
                                        ]
                                    ]
                                ]
                            ]
                        ]
                        caption "Stats.sparkBars am PC: Mini-Balken einer Listenzeile (Seite Targets prüfen), 32 px hoch in einer Spalte von 132 px, in einem Container ab 840 px mit 3 px Abstand. Gelb über dem Target, gedämpft darunter, dunkler vor der letzten Änderung, gestrichelt die Target-Linie. Ein Bild ohne Tab-Stopp"
                        Html.div [
                            prop.className "@container h-7 w-full"
                            prop.children [ Stats.sparkBars "Ausgaben der letzten 12 Monate, 8 über dem Target" (Some 42) sparks ]
                        ]
                        caption "Stats.sparkBars am Handy: 28 px hoch über die volle Breite, 4 px Abstand"
                        Html.div [
                            prop.className "@container h-8 w-[132px]"
                            prop.children [
                                Stats.sparkBars
                                    "Ausgaben der letzten 12 Monate, 11 mit Ausgaben"
                                    None
                                    (sparks |> List.map (fun b -> { b with Tone = Stats.SparkWithin }))
                            ]
                        ]
                        caption "Stats.sparkBars ohne Target: keine Linie, alle gezählten Monate gedämpft"
                        Html.div [
                            prop.className "h-8 w-[132px]"
                            prop.children [ Stats.sparkBarsPlaceholder () ]
                        ]
                        caption "Stats.sparkBarsPlaceholder: beim Laden an ihrer Stelle, Ecken 2 px"
                        Stats.sparkBarsLabelled "Ausgaben der letzten 12 Monate, 8 über dem Target" (Some 42) sparks
                        caption "Stats.sparkBarsLabelled: groß im Panel, darunter die Monatskürzel"
                    ]
                ]
            ]
        ]
    ]

let private tableSection =
    // Hand-gebaute Tabelle: zwei verschachtelte Listen-Ebenen (Zeilen in <tbody>,
    // Zellen in jeder <tr>/<thead>). Die Table.*-Helfer (shared Design-System) reichen
    // keinen `prop.key` durch, daher wird jede Zelle und jede Zeile in ein
    // `React.KeyedFragment` gehüllt — ein Fragment erzeugt keinen DOM-Knoten, die
    // <th>/<td>/<tr>-Struktur bleibt also unverändert (kein visueller Unterschied).
    let keyed (els: ReactElement list) =
        els |> List.mapi (fun i el -> React.KeyedFragment (i, [ el ]))
    section "8. Table" [
        note "Dichte tabellarische Daten (Desktop). Mobile Listen mit Zeilen-Aktionen → Card-Liste + Swipe. styleguide.md §5."
        // data-ds-card (s. cardSection) ist der Export-Marker für components-table.html.
        Html.div [
            prop.custom ("data-ds-card", "components-table")
            prop.custom ("data-ds-card-name", "Table")
            prop.custom ("data-ds-card-subtitle", "Tabelle mit Kopfzeile und Datenzeilen")
            prop.custom ("data-ds-group", "Components")
            prop.children [
                Table.simple [
                    Table.thead (keyed [
                        Table.th "Payee"
                        Table.th "Kategorie"
                        Table.thRight "Betrag"
                    ])
                    Table.tbody (keyed [
                        Table.tr (keyed [ Table.td "REWE"; Table.td "Lebensmittel"; Table.tdRight "-42,90 €" ])
                        Table.tr (keyed [ Table.td "Gehalt"; Table.td "Einkommen"; Table.tdRight "+2.500,00 €" ])
                        Table.tr (keyed [ Table.td "Netflix"; Table.td "Abos"; Table.tdRight "-12,99 €" ])
                    ])
                ]
            ]
        ]
    ]

let private calmListSection =
    let keyed (els: ReactElement list) =
        els |> List.mapi (fun i el -> React.KeyedFragment (i, [ el ]))
    // Tagesgrenze ohne Kopf (ADR 0049, Punkt 8; ledger-t7k2w): bei Sortierung nach Datum steht das
    // Datum nur in der ersten Zeile eines Tages, über ihr eine 1-px-Linie in `border`, außer ganz oben.
    // Die Kennzeichen stehen hinter dem Payee (ledger-cnaz3): ein Wort in Gelb („doppelt?“) oder die Rückfrage.
    let markWord (colorClass: string) (text: string) =
        Html.span [ prop.className ($"shrink-0 whitespace-nowrap {Tokens.FontSizes.xs} " + colorClass); prop.text text ]
    let noCategory =
        Table.tdContent [ Html.span [ prop.className $"text-xs {Tokens.Colors.attention}"; prop.text "Keine Kategorie" ] ]
    let dataRow (dayLine: bool) (edge: bool) (date: string) (payee: string) (marks: ReactElement list) (category: ReactElement) (memo: string) (amount: decimal) =
        let cells =
            keyed [
                Table.roleCell Table.DateCell [ Html.text date ]
                Table.roleCell Table.Payee [
                    Html.div [ prop.className "flex min-w-0 items-center gap-2"; prop.children (Html.span [ prop.text payee ] :: marks) ]
                ]
                category
                Table.roleCell Table.Muted [ Html.text memo ]
                Table.amountCell amount "EUR"
            ]
        Table.calmDayRow edge dayLine cells
    let cat (text: string) = Table.roleCell Table.Secondary [ Html.text text ]
    // Zweizeilige Handy-Zeile: Kante links über dieselbe Klasse wie die Tabellenzeile
    // Zeile 2 beginnt mit dem Datum, bei jeder Sortierung (ledger-t7k2w).
    let mobileRow (edge: bool) (date: string) (payee: string) (amount: decimal) (second: ReactElement) =
        Html.div [
            prop.className (
                $"{Tokens.ListRoles.mobileRowPadding} border-b border-border-subtle "
                + if edge then Tokens.ListRoles.statusEdge else ""
            )
            prop.children [
                Html.div [
                    prop.className Tokens.ListRoles.mobileLine1
                    prop.children [
                        Html.span [ prop.className Tokens.ListRoles.primary; prop.text payee ]
                        Money.entryAmount amount "EUR"
                    ]
                ]
                Html.div [
                    prop.className Tokens.ListRoles.mobileLine2
                    prop.children [ Html.span [ prop.className $"{Tokens.ListRoles.muted} shrink-0"; prop.text date ]; second ]
                ]
            ]
        ]
    // Zweizeilige Zeile der ruhigen Tabelle (ledger-qj7tk, Table.calmRowTwoLine): Positionen eines Depots, 56 px, je
    // Zelle zwei Zeilen; die zweite Zeile gewählt, die dritte mit Marke „neu“ und gelber Kante.
    let twoLineDemo =
        let cell (right: bool) (top: ReactElement) (bottom: string) =
            Html.td [
                prop.className (if right then "px-3 py-2 text-right" else "pl-[20px] pr-3 py-2")
                prop.children [ top; Html.div [ prop.className $"{Tokens.Fonts.mono} {Tokens.FontSizes.xs} {Tokens.Colors.textMuted}"; prop.text bottom ] ]
            ]
        let name (text: string) (isNew: bool) =
            Html.div [
                prop.className "flex min-w-0 items-center gap-2"
                prop.children [
                    Html.span [ prop.className $"min-w-0 truncate {Tokens.FontSizes.sm} font-medium {Tokens.Colors.textPrimary}"; prop.text text ]
                    if isNew then Badge.warningSmall "neu"
                ]
            ]
        let value (text: string) = Html.div [ prop.className $"{Tokens.Fonts.mono} tabular-nums {Tokens.FontSizes.sm} {Tokens.Colors.textPrimary}"; prop.text text ]
        Html.table [
            prop.className "w-full table-fixed rounded-xl border border-border-subtle bg-surface-card"
            prop.children [
                Html.tbody [
                    Table.calmRowTwoLine false false ignore [ prop.key "a" ] [ cell false (name "Welt-ETF Beispiel (Acc)" false) "XX0A1B"; cell true (value "14.997,23 €") "12.051,40 €" ]
                    Table.calmRowTwoLine false true ignore [ prop.key "b" ] [ cell false (name "Nordwerk AG" false) "XX0N7W"; cell true (value "2.448,00 €") "2.192,00 €" ]
                    Table.calmRowTwoLine true false ignore [ prop.key "c" ] [ cell false (name "Beispiel Geldmarkt Fonds" true) "XX0F3G"; cell true (value "1.254,00 €") "1.214,40 €" ]
                ]
            ]
        ]
    section "8a. Ruhige Listen" [
        note "Farbe ist ein Signal: Payee hell, Rest gedämpft, Kante in Gelb nur bei zu prüfen, Gelb bei Keine Kategorie, Beträge neutral, nur der Eingang einer Buchung grün in success-soft. ADR 0049 mit Nachtrag 2026-12-14, ADR 0087, styleguide.md §2."
        Html.div [
            prop.custom ("data-ds-card", "components-ruhige-listen")
            prop.custom ("data-ds-card-name", "Ruhige Listen")
            prop.custom ("data-ds-card-subtitle", "Tabelle, Handy-Zeile, Listenbetrag und schlanker Seitenkopf")
            prop.custom ("data-ds-group", "Components")
            prop.className "space-y-6"
            prop.children [
                note "Table.calmRowTwoLine (ledger-qj7tk): zweizeilige Zeile der ruhigen Tabelle, 56 px, Positionen eines Depots; gewählt bg-surface-hover, mit Marke „neu“ die gelbe Kante."
                twoLineDemo
                PageHeader.calm "Kassenbuch" (Some "Abgerufen heute 22:24") [
                    Button.secondary "Sync" ignore
                ]
                note "SubtitleView (ledger-cnaz3): der Untertitel mit eigenem Aufbau, im Kassenbuch am PC Konto und Saldo in Mono."
                PageHeader.view
                    { PageHeader.defaultProps with
                        Title = "Kassenbuch"
                        SubtitleView =
                            Some (
                                Html.span [
                                    Html.span [ prop.text "Alle im Budget · " ]
                                    Html.span [ prop.className $"{Tokens.Fonts.mono} tabular-nums"; prop.text "4.300,00 €" ]
                                ]
                            )
                        Actions = [ Button.secondary "Abrufen" ignore; Button.primary "Buchung" ignore ]
                        TitleStyle = PageHeader.Calm }
                note "Sortierbare Kopfzelle (ledger-bn913): aktiv aufsteigend, aktiv absteigend, nicht aktiv. Der Pfeil steht nur am aktiven Kopf, aria-sort trägt die Richtung."
                Table.view { Table.defaultTableProps with Variant = Table.Hover } [
                    Table.thead (keyed [
                        Table.calmSortableHeaderCell "Betrag aufsteigend" None Table.Ascending ignore
                        Table.calmSortableHeaderCell "Datum absteigend" None Table.Descending ignore
                        Table.calmSortableHeaderCell "Payee ohne Sortierung" None Table.Unsorted ignore
                    ])
                ]
                note "Ausnahmen der Budget-Seite: am Handy eine dritte Zeile, in der das Target kürzt und nie der Status; am PC die dichte Zeile mit 40 px (denseRowHeight), Betrag in Mono und Rhythmus in Inter in einer Zeile."
                Html.div [
                    prop.className $"{Tokens.ListRoles.mobileRowPadding} border-b border-border-subtle max-w-sm"
                    prop.children [
                        Html.div [
                            prop.className Tokens.ListRoles.mobileLine1
                            prop.children [
                                Html.span [ prop.className Tokens.ListRoles.primary; prop.text "Lebensmittel" ]
                                Money.listAmount 120m "EUR"
                            ]
                        ]
                        Html.div [
                            prop.className Tokens.ListRoles.mobileLine2
                            prop.children [ Html.span [ prop.className $"{Tokens.ListRoles.muted} truncate"; prop.text "Zugewiesen 400,00 € · Aktivität -280,00 €" ] ]
                        ]
                        Html.div [
                            prop.className Tokens.ListRoles.mobileLine2
                            prop.children [
                                Html.span [ prop.className $"{Tokens.ListRoles.secondary} truncate min-w-0"; prop.text "Target 600,00 €/Monat" ]
                                Html.span [ prop.className $"{Tokens.ListRoles.secondary} shrink-0 whitespace-nowrap"; prop.text "· fehlt 200,00 €" ]
                            ]
                        ]
                    ]
                ]
                Html.div [
                    prop.className "flex flex-col items-end w-fit"
                    prop.children [
                        Html.span [
                            prop.className "whitespace-nowrap"
                            prop.children [
                                Html.span [
                                    prop.className $"font-mono font-medium tabular-nums {Tokens.ListRoles.primarySize} {Tokens.Colors.textSecondary}"
                                    prop.text "600,00 €"
                                ]
                                Html.span [
                                    prop.className $"font-sans {Tokens.ListRoles.primarySize} {Tokens.Colors.textSecondary}"
                                    prop.text "/Monat"
                                ]
                            ]
                        ]
                        Html.span [ prop.className $"{Tokens.ListRoles.secondary} whitespace-nowrap"; prop.text "fehlt 200,00 €" ]
                    ]
                ]
                note "Button.disclosureTableRow (categorization-k57rh): eine Tabellenzeile, die einen Block darunter aufklappt, Spalten und Zellen aus DisclosureTable. Ab 560 px Breite der Liste eine Zeile mit Name, Muster, Datum und Anzahl, darunter zweizeilig. Gezeigt: offen mit einer Zeile und Detail.bookingLine im Block, und zu."
                Html.div [
                    prop.className "@container max-w-2xl"
                    prop.children [
                        Html.div [
                            prop.className "rounded-xl border border-border-default bg-surface-card overflow-hidden"
                            prop.children [
                                Button.disclosureTableRow "styleguide-disclosure-table" "styleguide-disclosure-table-open" true
                                    { Title = "Essen/Einkaufen"; Detail = "musterkauf, markt"; Date = "30.12."; Count = "121" } ignore
                                Html.div [
                                    prop.id "styleguide-disclosure-table-open"
                                    prop.className $"{Tokens.Backgrounds.void'} border-t border-border-subtle pl-7 pr-4 py-2"
                                    prop.children [
                                        Detail.bookingLine "1" { Date = "30.12."; Payee = Some "Musterkauf Filiale 12"; Note = None; Amount = -48.15m; Currency = "EUR" }
                                        Detail.bookingLine "2" { Date = "29.12."; Payee = None; Note = None; Amount = 12.5m; Currency = "EUR" }
                                    ]
                                ]
                                Button.disclosureTableRow "styleguide-disclosure-table" "styleguide-disclosure-table-closed" false
                                    { Title = "Vereine"; Detail = "turnverein musterstadt"; Date = "keiner"; Count = "0" } ignore
                                Html.div [ prop.id "styleguide-disclosure-table-closed"; prop.hidden true ]
                            ]
                        ]
                    ]
                ]
                note "Button.disclosureListRow (budgeting-c6vn4): eine Zeile, die Einzelzeilen darunter aufklappt, etwa ein Durchlauf Targets anwenden in der Budget-Historie. Rechts ein Chevron in text-muted, der sich beim Öffnen dreht (aus unter prefers-reduced-motion), aria-expanded und aria-controls auf den Block darunter. Der Betrag steht rechts in Mono. Ein Teil-Fehlschlag steht ganz im roten Badge, am Handy kurz (\"1 von 2\"). Gezeigt: zu, offen und fehlgeschlagen."
                Html.div [
                    prop.className "max-w-sm rounded-xl border border-border-subtle bg-surface-card overflow-clip"
                    prop.children (keyed [
                        let runRow (key: string) (isOpen: bool) (status: ReactElement) (lines: ReactElement list) =
                            Html.div [
                                prop.className "border-b border-border-subtle last:border-b-0"
                                prop.children [
                                    Button.disclosureListRow key "styleguide-disclosure-row" $"styleguide-disclosure-{key}" isOpen ignore [
                                        Html.span [
                                            prop.className Tokens.ListRoles.mobileLine1
                                            prop.children [
                                                Html.span [ prop.className $"{Tokens.ListRoles.primary} truncate min-w-0"; prop.text "Targets anwenden, 2 Kategorien" ]
                                                Money.signedListAmount 860m "EUR"
                                            ]
                                        ]
                                        Html.span [
                                            prop.className Tokens.ListRoles.mobileLine2
                                            prop.children [
                                                Html.span [ prop.className Tokens.ListRoles.date; prop.text "03.11. 09:30" ]
                                                Html.span [ prop.className Tokens.ListRoles.secondary; prop.text "Nov. 2026" ]
                                                status
                                            ]
                                        ]
                                    ]
                                    Html.div [
                                        prop.id $"styleguide-disclosure-{key}"
                                        prop.hidden (not isOpen)
                                        prop.children lines
                                    ]
                                ]
                            ]
                        let line (name: string) (amount: decimal) (status: ReactElement) =
                            Html.div [
                                prop.key name
                                prop.className $"{Tokens.ListRoles.mobileRowPadding} border-b border-border-subtle last:border-b-0 bg-surface-elevated"
                                prop.children [
                                    Html.div [
                                        prop.className Tokens.ListRoles.mobileLine1
                                        prop.children [
                                            Html.span [ prop.className Tokens.ListRoles.secondary; prop.text name ]
                                            Money.signedListAmount amount "EUR"
                                        ]
                                    ]
                                    Html.div [ prop.className Tokens.ListRoles.mobileLine2; prop.children [ status ] ]
                                ]
                            ]
                        let written = Html.span [ prop.className Tokens.ListRoles.muted; prop.text "geschrieben" ]
                        runRow "zu" false written []
                        runRow "offen" true written [ line "Miete" 800m written; line "Strom" 60m written ]
                        runRow "fehlgeschlagen" true
                            (Badge.errorSmall "1 von 2 fehlgeschlagen")
                            [ line "Miete" 800m written
                              Html.div [
                                  prop.key "Strom"
                                  prop.className $"{Tokens.ListRoles.mobileRowPadding} bg-surface-elevated"
                                  prop.children [
                                      Html.div [
                                          prop.className Tokens.ListRoles.mobileLine1
                                          prop.children [
                                              Html.span [ prop.className Tokens.ListRoles.secondary; prop.text "Strom" ]
                                              Money.signedListAmount 60m "EUR"
                                          ]
                                      ]
                                      Html.div [ prop.className Tokens.ListRoles.mobileLine2; prop.children [ Badge.errorSmall "fehlgeschlagen" ] ]
                                      Html.p [ prop.className $"{Tokens.ListRoles.secondary} line-clamp-2 mt-0.5"; prop.text "Rate-Limit (HTTP 429), erneut in 60 Sekunden" ]
                                  ]
                              ] ]
                    ])
                ]
                Table.view { Table.defaultTableProps with Variant = Table.Hover } [
                    Table.thead (keyed [
                        Table.calmHeaderCell "Datum" None
                        Table.calmHeaderCell "Payee" None
                        Table.calmHeaderCell "Kategorie" None
                        Table.calmHeaderCell "Memo" None
                        Table.calmHeaderCell "Betrag" (Some "right")
                    ])
                    Table.tbody (keyed [
                        dataRow false true "Heute" "REWE Mitte" [ Badge.questionMark "an Lena" ] (cat "Alltag: Essen/Einkaufen") "Wocheneinkauf" -48.12m
                        dataRow false false "" "Bäckerei Krause" [ markWord Tokens.Colors.attention "doppelt?" ] (cat "Alltag: Essen/Einkaufen") "" -6.40m
                        dataRow true false "Gestern" "Arbeitgeber GmbH" [] (cat "Ready to Assign") "Gehalt Oktober" 3412.80m
                        dataRow false true "" "Amazon Marketplace" [] noCategory "" -37.45m
                    ])
                ]
                Html.div [
                    prop.className "max-w-sm rounded-xl border border-border-subtle bg-surface-card overflow-hidden"
                    prop.children (keyed [
                        mobileRow true "Heute" "REWE Mitte" -48.12m (
                            Html.div [
                                prop.className "flex gap-2"
                                prop.children [
                                    Html.span [ prop.className Tokens.ListRoles.secondary; prop.text "Alltag: Essen/Einkaufen" ]
                                    Html.span [ prop.className Tokens.ListRoles.muted; prop.text "Wocheneinkauf" ]
                                ]
                            ])
                        mobileRow false "Gestern" "Arbeitgeber GmbH" 3412.80m (
                            Html.span [ prop.className Tokens.ListRoles.secondary; prop.text "Ready to Assign" ])
                        mobileRow true "Gestern" "Amazon Marketplace" -37.45m (
                            Html.span [ prop.className $"text-xs {Tokens.Colors.attention}"; prop.text "Keine Kategorie" ])
                    ])
                ]
                Html.div [
                    prop.className "flex flex-col gap-1"
                    prop.children [
                        Money.listAmount -48.12m "EUR"
                        Money.listAmount 0m "EUR"
                        Money.listAmount 4000m "EUR"
                        caption "Money.listAmount: Summen und Bewegungen neutral, das Vorzeichen sagt die Richtung"
                    ]
                ]
                // ledger-gssdy: der Ton einer Buchung aus Money.entryTone. Eingang, Ausgabe, gelöscht, ausgegraut.
                Html.div [
                    prop.custom ("data-testid", "styleguide-entry-tones")
                    prop.className "max-w-sm rounded-xl border border-border-subtle bg-surface-card overflow-hidden"
                    prop.children [
                        let toneRow (key: string) (filteredOut: bool) (payee: string) (amount: ReactElement) =
                            Html.div [
                                prop.key key
                                prop.className (
                                    $"{Tokens.ListRoles.mobileRowPadding} border-b border-border-subtle last:border-b-0"
                                    + (if filteredOut then " filtered-out-text" else "")
                                )
                                prop.children [
                                    Html.div [
                                        prop.className Tokens.ListRoles.mobileLine1
                                        prop.children [ Html.span [ prop.className Tokens.ListRoles.primary; prop.text payee ]; amount ]
                                    ]
                                ]
                            ]
                        toneRow "eingang" false "Eingang: Erstattung" (Money.entryAmount 12m "EUR")
                        toneRow "ausgabe" false "Ausgabe: Wocheneinkauf" (Money.entryAmount -48.12m "EUR")
                        toneRow "geloescht" false "Gelöscht" (Money.transactionDeleted 12m "EUR")
                        toneRow "ausgegraut" true "Ausgegraut: Eingang" (Money.entryAmount 12m "EUR")
                    ]
                ]
                caption "Money.entryAmount (ledger-gssdy): in Buchungslisten ein Eingang Mono 600 in success-soft mit „+“, eine Ausgabe neutral; gelöscht gedämpft und durchgestrichen; ausgegraut alles in text-muted"
                // budgeting-c9z7h: die Budget-Liste am Handy mit Gruppenkopf offen, zu und ohne Pfeil, Zeilen mit Pille
                // Verfügbar, „überzogen“ in Rot und „fehlt“ in Gelb; darunter der Gruppenkopf am PC mit dem Knopf in der
                // Zelle über Kategorie und Target. Nur Demodaten.
                Html.div [
                    prop.custom ("data-testid", "styleguide-budget-list")
                    prop.className "max-w-sm rounded-xl border border-border-subtle bg-surface-card overflow-hidden"
                    prop.children [
                        let arrow (isOpen: bool) =
                            Html.span [
                                prop.ariaHidden true
                                prop.className (
                                    if isOpen then $"inline-flex shrink-0 rotate-0 {Tokens.FontSizes.microPlus} {Tokens.Colors.textSecondary}"
                                    else $"inline-flex shrink-0 -rotate-90 {Tokens.FontSizes.microPlus} {Tokens.Colors.textSecondary}"
                                )
                                prop.text "▼"
                            ]
                        let headContent (isOpen: bool option) (name: string) (assigned: string) (available: string) =
                            [ Html.span [
                                  prop.className "flex min-w-0 flex-1 items-center gap-2"
                                  prop.children [
                                      match isOpen with
                                      | Some o -> arrow o
                                      | None -> ()
                                      Truncate.text Tokens.ListRoles.budgetGroupNameMobile name
                                  ]
                              ]
                              Html.span [ prop.className $"w-[88px] shrink-0 text-right {Tokens.ListRoles.budgetGroupSumSmall}"; prop.text assigned ]
                              Html.span [ prop.className $"w-[112px] shrink-0 pr-2.5 text-right {Tokens.ListRoles.budgetGroupSum}"; prop.text available ] ]
                        let row (key: string) (name: string) (available: decimal) (figures: string) (status: ReactElement option) =
                            Button.selectableBudgetRow key "styleguide-budget-row" $"{name} wählen" false ignore [
                                Html.span [
                                    prop.className Tokens.ListRoles.mobileLine1
                                    prop.children [
                                        Truncate.text Tokens.ListRoles.primary name
                                        Html.span [ prop.className "shrink-0"; prop.children [ Money.availablePill available "EUR" ] ]
                                    ]
                                ]
                                Html.span [
                                    prop.className Tokens.ListRoles.mobileLine2
                                    prop.children [ Truncate.text $"{Tokens.ListRoles.muted} tabular-nums" figures ]
                                ]
                                match status with
                                | Some badge -> Html.span [ prop.className Tokens.ListRoles.mobileLine2; prop.children [ badge ] ]
                                | None -> ()
                            ]
                        Button.budgetGroupHead true ignore (headContent (Some true) "Alltag" "1.250,00 €" "312,40 €")
                        row "essen" "Essen" -18.20m "Zugewiesen 400,00 € · Ausgaben -418,20 €" (
                            Some (Html.span [ prop.className $"{Tokens.ListRoles.overdrawn} shrink-0 whitespace-nowrap"; prop.text "überzogen" ]))
                        row "kino" "Kino" 0m "Zugewiesen 0,00 € · Ausgaben 0,00 €" (
                            Some (Html.span [ prop.className $"{Tokens.ListRoles.missing} shrink-0 whitespace-nowrap"; prop.text "fehlt 20,00 €" ]))
                        row "drogerie" "Drogerie" 330.60m "Zugewiesen 850,00 € · Ausgaben -519,40 €" None
                        Button.budgetGroupHead false ignore (headContent (Some false) "Wohnen" "980,00 €" "0,00 €")
                        Button.budgetGroupHeadStatic (headContent None "Rücklagen (Suche gesetzt)" "300,00 €" "2.400,00 €")
                        Html.div [
                            prop.className $"flex h-10 items-center {Tokens.ListRoles.cellPaddingX} {Tokens.ListRoles.budgetGroupHead}"
                            prop.children [
                                Button.budgetGroupToggle true ignore [
                                    arrow true
                                    Truncate.text $"min-w-0 {Tokens.ListRoles.budgetGroupName}" "Rücklagen (PC)"
                                ]
                            ]
                        ]
                    ]
                ]
                caption "Budget-Liste (budgeting-c9z7h): Button.budgetGroupHead offen und zu, Button.budgetGroupHeadStatic ohne Pfeil (Suche oder Filter), Button.selectableBudgetRow mit Money.availablePill, „überzogen“ in ListRoles.overdrawn, „fehlt“ in ListRoles.missing; am PC Button.budgetGroupToggle in der Zelle über Kategorie und Target"
                Html.div [
                    prop.custom ("data-ds-card", "components-auswahl")
                    prop.custom ("data-ds-card-name", "Auswahl")
                    prop.custom ("data-ds-card-subtitle", "Picker-Zeile, Gruppenkopf, Verfügbar-Betrag, Suchfeld und Footer")
                    prop.custom ("data-ds-group", "Components")
                    prop.className "max-w-sm space-y-3"
                    prop.children [
                        PickerParts.searchField "" ignore "Kategorie suchen…"
                        Html.div [
                            prop.children [
                                PickerParts.groupHeader "Alltag"
                                PickerParts.row (CategoryMultiSelect.rowClassFor false) [ prop.key "r1" ]
                                    (Input.checkboxListRow true ignore "Essen/Einkaufen")
                                    (Some (212.40m, "EUR"))
                                PickerParts.row (CategoryMultiSelect.rowClassFor true) [ prop.key "r2" ]
                                    (Input.checkboxListRow false ignore "Eine sehr lange Kategorie, die gekürzt werden muss")
                                    (Some (0m, "EUR"))
                                PickerParts.groupHeader "Fixkosten"
                                PickerParts.row (CategoryMultiSelect.rowClassFor false) [ prop.key "r3" ]
                                    (Input.checkboxListRow false ignore "Miete")
                                    (Some (-35.00m, "EUR"))
                            ]
                        ]
                        PickerParts.footer 1 ignore ignore
                        caption "Zeile unter der Maus oder per Pfeiltaste markiert (hier die mittlere): Fläche surface-hover-strong (RowHover.popoverRow), Gedämpftes und der Rand des Kästchens in text-secondary, ein Minus in text-primary. Gewählt zeigt nur der Haken."
                        Html.div [
                            prop.className "rounded-2xl border border-border-subtle bg-surface-card overflow-clip"
                            prop.children [
                                // Ohne `ShortChoice` drumherum: die setzt beim Öffnen den Fokus, hier soll die Seite stehen bleiben.
                                PickerParts.shortChoiceRow "Alltag" (Some "2 Kategorien") true ignore
                                PickerParts.shortChoiceRow "Fixkosten" (Some "4 Kategorien") false ignore
                                PickerParts.shortChoiceRow "Eine Gruppe mit einem langen Namen, der gekürzt werden muss" (Some "1 Kategorie") false ignore
                            ]
                        ]
                        caption "PickerParts.shortChoiceRow: Zeile einer kurzen Auswahl ohne Suche (in ShortChoiceFor, §7.9), etwa die Gruppe in „Kategorie bearbeiten“; die gewählte mit Haken, auf ihr steht beim Öffnen der Fokus"
                        Html.div [
                            prop.className "space-y-2"
                            prop.children [
                                DateField.view { Value = None; OnChange = ignore; Invalid = false; Disabled = false; ReadOnly = false; Label = "Leer"; Id = None; Text = None; Flagged = false; DescribedBy = None }
                                DateField.view { Value = Some (System.DateTime(2026, 10, 7)); OnChange = ignore; Invalid = false; Disabled = false; ReadOnly = false; Label = "Gefüllt"; Id = None; Text = None; Flagged = false; DescribedBy = None }
                                DateField.view { Value = None; OnChange = ignore; Invalid = true; Disabled = false; ReadOnly = false; Label = "Fehler"; Id = None; Text = None; Flagged = false; DescribedBy = None }
                                DateField.view { Value = Some (System.DateTime(3000, 1, 1)); OnChange = ignore; Invalid = false; Disabled = false; ReadOnly = false; Label = "Fehler beim Aufrufer"; Id = None; Text = None; Flagged = true; DescribedBy = None }
                                DateField.view { Value = Some (System.DateTime(2027, 6, 1)); OnChange = ignore; Invalid = false; Disabled = false; ReadOnly = true; Label = "Nur lesend"; Id = None; Text = None; Flagged = false; DescribedBy = None }
                                DateField.view { Value = None; OnChange = ignore; Invalid = false; Disabled = true; ReadOnly = false; Label = "Gesperrt"; Id = None; Text = None; Flagged = false; DescribedBy = None }
                                caption "Datumsfeld: leer, gefüllt, Fehler (Hinweis, Übernehmen gesperrt), Fehler beim Aufrufer (Flagged: roter Rand und aria-invalid ohne eigenen Hinweis, die Meldung steht an der Feldgruppe), nur lesend (readOnly und aria-disabled, Fokus bleibt, etwa während ein Speichern läuft), gesperrt (disabled, gedämpft, kein Hover)"
                            ]
                        ]
                        caption "Picker-Bausteine: Name 14/15px 500, Betrag neutral (Rot nur negativ), Übernehmen ohne Glow"
                    ]
                ]
            ]
        ]
    ]

let private loadingSection =
    section "9. Loading" [
        note "Skeletons statt Spinner, wo die Zielform bekannt ist, dann springt das Layout nicht. Generischer Spinner nur bei unbekannter Form. styleguide.md §6."
        // data-ds-card (s. cardSection) ist der Export-Marker für components-loading.html.
        Html.div [
            prop.custom ("data-ds-card", "components-loading")
            prop.custom ("data-ds-card-name", "Loading")
            prop.custom ("data-ds-card-subtitle", "Spinner und Skeleton-Platzhalter")
            prop.custom ("data-ds-group", "Feedback")
            prop.className "space-y-3"
            prop.children [
                row [
                    Loading.spinner Loading.MD Loading.Accent
                ]
                subTitle "Skeletons"
                Loading.tableSkeleton 3 3
                Html.div [
                    prop.className "max-w-sm"
                    prop.children [ Loading.firstItemListSkeleton 1 ]
                ]
                caption "firstItemListSkeleton: großer erster Eintrag mit Knopf und eine Zeile, „Zu tun“ beim Laden (ledger-s1weh)"
                Html.div [ prop.className "max-w-sm rounded-xl bg-surface-card p-4"; prop.children [ Loading.bar "h-4 w-40" ] ]
                Html.div [ prop.className "max-w-sm rounded-xl bg-surface-elevated p-4"; prop.children [ Loading.barOnElevated "h-4 w-40" ] ]
                caption "bar auf einer Karte, barOnElevated auf surface-elevated (Budget-Liste und Vorschau beim Laden, budgeting-wnkgj)"
            ]
        ]
    ]

let private errorSection =
    section "10. ErrorDisplay" [
        note "Fehlerdarstellung — direkt und ehrlich, benennt was passiert ist. Eine Rückmeldung nach einer Aktion → Feedback. styleguide.md §5, §7.13 und §8."
        // data-ds-card (s. cardSection) ist der Export-Marker für components-errordisplay.html.
        Html.div [
            prop.custom ("data-ds-card", "components-errordisplay")
            prop.custom ("data-ds-card-name", "ErrorDisplay")
            prop.custom ("data-ds-card-subtitle", "Inline-Fehler, Fehlerkarten, Hinweise und Erfolg")
            prop.custom ("data-ds-group", "Feedback")
            prop.className "space-y-3"
            prop.children [
                ErrorDisplay.inline' "Ungültige E-Mail-Adresse"
                // Gelb am Ort: der Ausgang ist unsicher, die Antwort fehlt (banking-import-gjm4f).
                ErrorDisplay.inlineAttention "Antwort auf das Speichern fehlt. BB liest den gespeicherten Stand neu."
                // Grund einer gesperrten Aktion unter einer Liste (Karte Personen, factsheets-pqk6h).
                ErrorDisplay.attentionNote "styleguide-attention-note" "" "Max Beispiel steht an 3 Steckbriefen. Erst dort eine andere Person wählen, dann löschen."
                // Derselbe Hinweis auf seinem festen Platz: leere Live-Region, gefüllt erst beim Tipp (Karte Personen).
                ErrorDisplay.attentionNoteSlot "styleguide-attention-slot" (Some "Max Beispiel steht an 3 Steckbriefen. Erst dort eine andere Person wählen, dann löschen.")
                // Derselbe Platz mit Text in 12 px, damit die Karte Personen bei drei Schriftgrößen bleibt (factsheets-f5rb3).
                ErrorDisplay.attentionNoteSlotXs "styleguide-attention-slot-xs" (Some "Max Beispiel steht an 3 Steckbriefen. Erst dort eine andere Person wählen, dann löschen.")
                ErrorDisplay.cardCompact "Einstellungen konnten nicht geladen werden" (Some ignore)
                ErrorDisplay.notice "Stand hat sich geändert, es wurde nichts geschrieben."
                ErrorDisplay.noticeWithLead "Push-TAN bestätigen." "Öffne die Comdirect-App und gib den Zugriff frei."
                // Blauer Hinweis mit fettem Anfang, nichts zu tun (Sheet „Abrufen“, banking-import-gjm4f).
                ErrorDisplay.infoWithLead "Der Abruf läuft noch." "Er dauert länger als 2 Minuten. Öffne „Abrufen“ später wieder, dann steht hier das Ergebnis."
                ErrorDisplay.success "Zugangsdaten erfolgreich verifiziert!"
                // Blauer Hinweis mit Link nach außen (Karte Comdirect, banking-import-kqj13).
                ErrorDisplay.hintWithLink
                    "Du benötigst Zugang zur Comdirect API. Besuche "
                    "Comdirect API"
                    "https://www.comdirect.de/cms/kontakt-zugaenge-api.html"
                    ", um Zugang zu beantragen."
            ]
        ]
    ]

let private iconsSection =
    section "11. Icons" [
        note "SVG-Icons mit Size×Color-Tokens. Eigene rohe <svg> inline gelten als Drift — fehlt ein Icon, in Icons.fs ergänzen. styleguide.md §5."
        // data-ds-card (s. cardSection) ist der Export-Marker für components-icons.html.
        Html.div [
            prop.custom ("data-ds-card", "components-icons")
            prop.custom ("data-ds-card-name", "Icons")
            prop.custom ("data-ds-card-subtitle", "Icon-Satz in allen Größen und Farben")
            prop.custom ("data-ds-group", "Components")
            prop.children [
                row [
                    Icons.sync Icons.MD Icons.Accent
                    Icons.plus Icons.MD Icons.Primary
                    Icons.check Icons.MD Icons.Success
                    Icons.x Icons.MD Icons.Default
                    Icons.trash Icons.MD Icons.Error
                    Icons.edit Icons.MD Icons.Default
                    Icons.settings Icons.MD Icons.Default
                    Icons.warning Icons.MD Icons.Warning
                    Icons.info Icons.MD Icons.Info
                    Icons.banknotes Icons.MD Icons.Success
                    Icons.creditCard Icons.MD Icons.Primary
                    Icons.search Icons.MD Icons.Default
                    Icons.externalLink Icons.MD Icons.Accent
                    Icons.flag Icons.MD Icons.Default
                    Icons.flagSolid Icons.MD Icons.Default
                    Icons.pin Icons.MD Icons.Default
                    Icons.pinSolid Icons.MD Icons.Accent
                    Icons.fetch Icons.MD Icons.Default
                    Icons.tag Icons.MD Icons.Default
                    Icons.idCard Icons.MD Icons.Default
                ]
                row [ Icons.pause Icons.Row Icons.Default; Icons.spinnerArc Icons.Row Icons.Default ]
                caption "Icons.pause und Icons.spinnerArc in der Größe Row (20 px am Handy, 16 px ab md): Pause-Symbol in der Vorschau Targets anwenden und sein Lauf (Button.rowIconAction)"
                caption "Icons.sync (zwei Kreispfeile) heißt „Aktualisieren“ (Kopf der Einstellungen) und steht an der Zahl der Syncs, Icons.fetch (Pfeil nach unten in eine Ablage) heißt „Abrufen“, der Comdirect-Abruf mit Push-TAN"
                caption "Icons.pin (Umriss, nicht angepinnt) und Icons.pinSolid (gefüllt, angepinnt, im Akzent): Kategorie-Detail und Block „Angepinnt“"
                caption "Icons.tag (Etikett) heißt „Kategorien“: Knopf „Kategorien verwalten“ im Kopf der Budget-Seite"
                caption "Icons.idCard (Ausweis) heißt „Steckbriefe“: groß über „Noch kein Steckbrief“ auf der leeren Seite"
            ]
        ]
    ]

let private pageHeaderSection =
    section "12. PageHeader" [
        note "Seitentitel. Karten-Titel → Card.header; Abschnittstitel → Card.headerSimple. styleguide.md §5."
        // data-ds-card (s. cardSection) ist der Export-Marker für components-pageheader.html.
        Html.div [
            prop.custom ("data-ds-card", "components-pageheader")
            prop.custom ("data-ds-card-name", "PageHeader")
            prop.custom ("data-ds-card-subtitle", "Seitenkopf mit Untertitel und Aktionen")
            prop.custom ("data-ds-group", "Components")
            prop.className "space-y-4"
            prop.children [
                PageHeader.withSubtitle "Einstellungen" "Verbindungen und Präferenzen konfigurieren."
                PageHeader.calm "Kassenbuch" (Some "Zuletzt gespiegelt vor 5 Minuten") []
            ]
        ]
    ]

let private primitivesSection =
    section "13. Primitives (Layout)" [
        note "Layout-Bausteine: Container/Stack/Grid/Spacer, responsive Sichtbarkeit. Visuell gestylte Blöcke → Card. styleguide.md §5."
        // data-ds-card (s. cardSection) ist der Export-Marker für components-primitives.html.
        Html.div [
            prop.custom ("data-ds-card", "components-primitives")
            prop.custom ("data-ds-card-name", "Primitives")
            prop.custom ("data-ds-card-subtitle", "Layout-Bausteine: Container, Stack und Raster")
            prop.custom ("data-ds-group", "Components")
            prop.className "space-y-4"
            prop.children [
                subTitle "HStack"
                Primitives.HStack.md [
                    Badge.info "A"; Badge.info "B"; Badge.info "C"
                ]
                subTitle "Grid (drei Spalten)"
                Primitives.Grid.three [
                    Card.compact [ Html.p [ prop.className "text-sm text-text-secondary"; prop.text "Eins" ] ]
                    Card.compact [ Html.p [ prop.className "text-sm text-text-secondary"; prop.text "Zwei" ] ]
                    Card.compact [ Html.p [ prop.className "text-sm text-text-secondary"; prop.text "Drei" ] ]
                ]
            ]
        ]
    ]

// ============================================
// Interaktive Komponenten (lokaler React.useState)
// ============================================

/// Input-Demos mit lokalem State (text/select/toggle/checkbox/searchableSelect).
[<ReactComponent>]
let private InputDemo () =
    let textValue, setTextValue = React.useState ""
    let selectValue, setSelectValue = React.useState ""
    let toggleValue, setToggleValue = React.useState true
    let checkValue, setCheckValue = React.useState false
    let nativeValue, setNativeValue = React.useState true
    let searchValue, setSearchValue = React.useState ""

    let categoryOptions = [
        "groceries", "Lebensmittel"
        "rent", "Miete"
        "subscriptions", "Abos"
        "income", "Einkommen"
    ]

    let groupedOptions = [
        "groceries", "Alltag: Lebensmittel"
        "rent", "Fixkosten: Miete"
        "subscriptions", "Fixkosten: Abos"
        "income", "Einkommen"
    ]

    section "14. Input" [
        note "Alle Formularelemente. Mobiles Kategorie-/Konto-Auswählen → BottomSheet (keyboard-fest). styleguide.md §5/§7.2."
        // data-ds-card (s. cardSection) ist der Export-Marker für components-input.html.
        Html.div [
            prop.custom ("data-ds-card", "components-input")
            prop.custom ("data-ds-card-name", "Input")
            prop.custom ("data-ds-card-subtitle", "Textfelder, Auswahl, Schalter und Feldgruppen")
            prop.custom ("data-ds-group", "Forms")
            prop.className "space-y-3"
            prop.children [
                Primitives.Grid.two [
                    Input.groupSimple "Text" (Input.textSimple textValue setTextValue "REWE, Netflix …")
                    Input.groupSimple "Select" (Input.selectWithPlaceholder selectValue setSelectValue "Kategorie wählen…" categoryOptions)
                ]
                Input.groupSimple "Searchable Select" (Input.searchableSelect searchValue setSearchValue "Kategorie suchen…" groupedOptions)
                // Ungültiges Textfeld (`State = Error`): roter Rand, auch mit Fokus (`input-invalid-edge`), Fehler darunter.
                Input.groupFor "styleguide-input-invalid" "Passwort" (Some "Das Passwort hat mindestens 5 Zeichen.") (
                    Input.text {
                        Input.textInputDefaults with
                            Id = Some "styleguide-input-invalid"
                            Type = "password"
                            Value = "abcd"
                            State = Input.Error "Das Passwort hat mindestens 5 Zeichen."
                            AriaInvalid = true
                            DescribedBy = Some (Input.fieldErrorId "styleguide-input-invalid")
                            ClassName = Some "w-full"
                    })
                // Label in 12 px wie der Erklärsatz darüber: „Neue Person“ in der Karte Personen (factsheets-pqk6h).
                Input.groupForSmallLabel "styleguide-input-small-label" "Neue Person" None (
                    Input.text {
                        Input.textInputDefaults with
                            Id = Some "styleguide-input-small-label"
                            Placeholder = "Name"
                            ClassName = Some "w-full"
                    })
                // Label am Handy 13 px, ab md 12 px; unter `field-compact` am PC 38 px und 14 px wie im Formular eines
                // Steckbriefs (factsheets-rxszj).
                Html.div [
                    prop.className "field-compact"
                    prop.children [
                        Input.groupForFormLabel "styleguide-input-form-label" "Anbieter" None (
                            Input.text {
                                Input.textInputDefaults with
                                    Id = Some "styleguide-input-form-label"
                                    Value = "Lindwurm Versicherung"
                                    Size = Input.Small
                                    ClassName = Some "w-full"
                            })
                    ]
                ]
                // Kontowahl mit Saldo rechts (§7.5), negativ Rot (§2), Namen mit „: “ bleiben ganz; Karte ING (banking-import-n4z2a).
                Input.groupSimple "Searchable Select mit Saldo" (
                    Input.searchableSelectWithTrailing
                        "styleguide-searchable-balance"
                        "Konto für Girokonto …4711"
                        "ing-giro"
                        ignore
                        "Konto wählen"
                        [ "ing-giro", "ING Girokonto"; "tagesgeld", "Tagesgeld ING"; "karte", "Kreditkarte: Visa" ]
                        [ "ing-giro", Money.balanceInline "styleguide-balance" true "" 97.84m "EUR"
                          "tagesgeld", Money.balanceInline "styleguide-balance" true "" 28125.79m "EUR"
                          "karte", Money.balanceInline "styleguide-balance" true "" -312.40m "EUR" ])
                // pickerField: Auswahlfeld als Knopf (Formular "Neue Buchung", ledger-at63w), leer, mit Wert, mit Saldo.
                Input.pickerField "styleguide-picker-empty" "Kategorie" None "wählen" None false ignore
                // pickerSelect: sieht aus wie Input.select, öffnet aber eine eigene Auswahl (Kategorie im Formular eines
                // Steckbriefs, factsheets-rxszj); Label darüber, Fehler darunter.
                Input.groupForFormLabel
                    "styleguide-picker-select"
                    "Kategorie"
                    None
                    (Input.pickerSelect
                        { Id = "styleguide-picker-select"; TestId = "styleguide-picker-select"; Size = Input.Small
                          Value = Some "Versicherungen · Hausrat"; Placeholder = "Kategorie wählen"; Invalid = false
                          DescribedBy = None; IsOpen = false; Locked = false; OnClick = ignore })
                // textarea mit Id und Size: das Label zeigt per htmlFor darauf; Small ab md 14 px (Notiz eines Steckbriefs).
                Input.groupForFormLabel
                    "styleguide-textarea-small"
                    "Notiz"
                    None
                    (Input.textarea { Input.textareaDefaults with Id = Some "styleguide-textarea-small"; Size = Input.Small; Rows = 2; Value = "Selbstbeteiligung 150 €"; ClassName = Some "w-full" })
                // textarea mit ReadOnly: schreibgeschützt und gedämpft, solange das Formular eines Steckbriefs speichert
                // (factsheets-grmc9), wie die Reihe „Nur lesend“ beim Datumsfeld.
                Input.groupForFormLabel
                    "styleguide-textarea-readonly"
                    "Notiz, nur lesend"
                    None
                    (Input.textarea { Input.textareaDefaults with Id = Some "styleguide-textarea-readonly"; Size = Input.Small; Rows = 2; Value = "Selbstbeteiligung 150 €"; ReadOnly = true; ClassName = Some "w-full" })
                Input.groupForFormLabel
                    "styleguide-picker-select-empty"
                    "Kategorie"
                    (Some "Bitte eine Kategorie wählen.")
                    (Input.pickerSelect
                        { Id = "styleguide-picker-select-empty"; TestId = "styleguide-picker-select-empty"; Size = Input.Medium
                          Value = None; Placeholder = "Kategorie wählen"; Invalid = true
                          DescribedBy = Some (Input.fieldErrorId "styleguide-picker-select-empty"); IsOpen = false; Locked = false; OnClick = ignore })
                Input.pickerField "styleguide-picker-value" "Kategorie" (Some "Lebensmittel") "wählen" None false ignore
                Input.pickerField "styleguide-picker-balance" "Konto" (Some "Girokonto") "wählen" (Some (Money.accountBalance 1250.40m "EUR")) false ignore
                // staticField: das Feld ohne Auswahl, „Kategorie“ auf einem Konto außerhalb des Budgets (ledger-hhgab).
                Input.staticField "styleguide-static-field" "Kategorie" "außerhalb des Budgets"
                // selectField: Kontowahl im Kassenbuch unter 1024 px (ledger-d9z3n), Saldo neben dem Namen, Pfeil nach unten.
                Input.selectField
                    "styleguide-select-field"
                    "Konto"
                    "Alle im Budget"
                    (Some (Html.span [ prop.className $"{Tokens.FontSizes.xs} {Tokens.Fonts.mono} {Tokens.Colors.textMuted}"; prop.text "4.300,00 €" ]))
                    false
                    ignore
                // selectFieldWithAmount: Feld „Konto“ im Kassenbuch am Handy (ledger-gssdy, Skizze): der Stand groß rechts vor
                // dem Pfeil, negativ Rot; ohne Stand (Laden, Fehler) nur der Pfeil.
                Input.selectFieldWithAmount "styleguide-select-amount" "Konto" "Girokonto" (Some (3263.28m, "3.263,28 €")) false ignore
                Input.selectFieldWithAmount "styleguide-select-amount-negative" "Konto" "Kreditkarte" (Some (-412.5m, "-412,50 €")) false ignore
                Input.selectFieldWithAmount "styleguide-select-amount-none" "Konto" "Tagesgeld" None false ignore
                // requiredSelectField: Pflicht-Auswahlfeld (budgeting-h2brj, Wochentag eines Targets): ohne Wert der
                // Platzhalter in Gelb, mit Wert wie selectField, gesperrt gedämpft.
                Input.requiredSelectField false "styleguide-required-select-empty" "Wochentag" None "Wochentag wählen" false ignore
                Input.requiredSelectField false "styleguide-required-select-value" "Wochentag" (Some "Montag") "Wochentag wählen" false ignore
                Input.requiredSelectField true "styleguide-required-select-locked" "Wochentag" (Some "Montag") "Wochentag wählen" false ignore
                // searchField: Suche mit Lupe (Kassenbuch, ledger-d9z3n).
                Input.searchField "styleguide-search-field" "Buchungen durchsuchen" "Suchen…" "" ignore
                // searchFieldClearable: dieselbe Suche mit „Suche leeren“ (Budget-Seite, budgeting-wnkgj), am Handy und am PC.
                Input.searchFieldClearable false "styleguide-search-clearable" "Kategorie suchen" "Kategorie suchen…" "Haus" ignore ignore
                Input.searchFieldClearable true "styleguide-search-clearable-compact" "Kategorie suchen" "Kategorie suchen…" "Haus" ignore ignore
                // countSwitchRow und valueRow: Zeilen des Filter-Sheets im Kassenbuch (ledger-d9z3n).
                Html.div [
                    prop.children [
                        Input.countSwitchRow "styleguide-count-switch" "Zu prüfen" (Some 4) true ignore
                        Input.valueRow "styleguide-value-row" "Kategorie" "alle" false ignore
                    ]
                ]
                // accountChoiceRow: Zeile im Sheet „Konto“, die gewählte mit Haken und Akzentrahmen (ledger-d9z3n), die
                // dritte mit Hinweis unter dem Namen (ledger-t0na2).
                Html.div [
                    prop.className "flex flex-col overflow-hidden rounded-xl border border-border-subtle bg-surface-card"
                    prop.children [
                        Money.accountChoiceRow "styleguide-account-choice" "Girokonto" None (Money.accountBalanceFor true 1250.40m "EUR") true ignore
                        Money.accountChoiceRow "styleguide-account-choice" "Kreditkarte" None (Money.accountBalanceFor true -312.55m "EUR") false ignore
                        Money.accountChoiceRow "styleguide-account-choice" "Tagesgeld" (Some "weicht ab") (Money.accountBalanceFor true 8400m "EUR") false ignore
                    ]
                ]
                // input-amount-hero: der große Betrag im Formular "Neue Buchung" (Mono, rechtsbündig, 30 px).
                Input.text
                    { Input.textInputDefaults with
                        Value = "12,50"
                        Placeholder = "0,00 €"
                        Size = Input.Large
                        InputMode = Some "decimal"
                        AriaLabel = Some "Betrag"
                        ClassName = Some (Input.amountFieldClass true false) }
                // Ungültiges Hero-Betragsfeld (design-system-r7kfe): amountFieldClass true true färbt Ziffern und Rand
                // rot, auch mit Fokus, ohne Schütteln; der Fehler steht darunter wie in „Neue Buchung“.
                Html.div [
                    prop.custom ("data-testid", "styleguide-amount-invalid")
                    prop.children [
                        Input.text
                            { Input.textInputDefaults with
                                Value = ""
                                Placeholder = "0,00 €"
                                Size = Input.Large
                                InputMode = Some "decimal"
                                AriaLabel = Some "Betrag"
                                DescribedBy = Some "styleguide-amount-invalid-error"
                                AriaInvalid = true
                                ClassName = Some (Input.amountFieldClass true true) }
                        Html.div [
                            prop.id "styleguide-amount-invalid-error"
                            prop.children [ ErrorDisplay.inline' "Betrag fehlt" ]
                        ]
                    ]
                ]
                // Dasselbe mit einem unlesbaren Wert: erst mit Eingabe sind auch die Ziffern rot (Styleguide §5).
                Html.div [
                    prop.custom ("data-testid", "styleguide-amount-invalid-text")
                    prop.children [
                        Input.text
                            { Input.textInputDefaults with
                                Value = "12,5x"
                                Placeholder = "0,00 €"
                                Size = Input.Large
                                InputMode = Some "decimal"
                                AriaLabel = Some "Betrag"
                                DescribedBy = Some "styleguide-amount-invalid-text-error"
                                AriaInvalid = true
                                ClassName = Some (Input.amountFieldClass true true) }
                        Html.div [
                            prop.id "styleguide-amount-invalid-text-error"
                            prop.children [ ErrorDisplay.inline' Components.Ledger.Capture.amountInvalidText ]
                        ]
                    ]
                ]
                note "Ungültig: amountFieldClass true true hält den Rand auch mit Fokus rot und schüttelt nicht. Leer zeigt das Feld nur Rand und Text, mit Eingabe sind auch die Ziffern rot."
                Input.toggle toggleValue setToggleValue (Some "Auto-Kategorisierung aktiv")
                // switchRow: Schalter als Zeile mit Erklärung (Schalter "Aktiv" der Seite Kategorien, budgeting-sn2sn).
                Input.switchRow "styleguide-switch-row" "Aktiv" "Deaktiviert verschwindet sie aus Auswahl und Budget. Buchungen und Historie bleiben." toggleValue false setToggleValue
                Input.checkbox checkValue setCheckValue "Bestätigt"
                // checkboxNative: die native Checkbox, in einem label mit der Zeile (Vorschau Targets anwenden).
                Html.label [
                    prop.custom ("data-testid", "styleguide-checkbox-native")
                    prop.className "flex items-center gap-2.5 text-sm text-text-primary cursor-pointer"
                    prop.children [
                        Input.checkboxNative nativeValue setNativeValue
                        Html.span [ prop.text "Lebensmittel (checkboxNative)" ]
                    ]
                ]
            ]
        ]
    ]

/// Form-Demo: submitButton-Gating bei fehlendem Pflichtfeld.
[<ReactComponent>]
let private FormDemo () =
    let nameValue, setNameValue = React.useState ""
    let conflictWins, setConflictWins = React.useState (None: bool option)

    section "15. Form (Required-Field-Gating)" [
        note "Submit-Buttons deaktivieren bei fehlenden Pflichtfeldern. Tippe etwas, um den Button zu aktivieren. styleguide.md §5."
        // data-ds-card (s. cardSection) ist der Export-Marker für components-form.html.
        Html.div [
            prop.custom ("data-ds-card", "components-form")
            prop.custom ("data-ds-card-name", "Form")
            prop.custom ("data-ds-card-subtitle", "Formular mit Pflichtfeld-Gating des Speichern-Buttons")
            prop.custom ("data-ds-group", "Forms")
            prop.className "space-y-3"
            prop.children [
                Input.groupRequired "Name" (Input.textSimple nameValue setNameValue "Pflichtfeld…")
                Form.submitButton "Speichern" ignore false [ ("Name", nameValue) ]
                note "submitButtonBlock: ohne Symbol und auch ab md über die volle Breite, die rechte Hälfte des Knopfpaars im Fuß von Panel und Sheet. Links Abbrechen als Button.Outline."
                Html.div [
                    prop.custom ("data-ds-demo", "form-submit-button-block")
                    prop.className "grid w-full max-w-sm grid-cols-2 items-start gap-3"
                    prop.children [
                        Button.view { Button.defaultProps with Text = "Abbrechen"; Variant = Button.Outline; FullWidth = true }
                        Form.submitButtonBlock "styleguide-submit-block" "Speichern" ignore false false [ ("Name", nameValue) ]
                    ]
                ]
                note "conflictQuestion und conflictOption: eine Frage, die das Speichern aufhält (Vorrang zweier Regeln, categorization-k57rh). Gelbe Karte am Ende des Formulars, zwei Antworten als Radio-Gruppe, keine vorgewählt; bis zur Antwort sperrt submitButtonBlock (isLocked). Die Pfeiltasten wählen die andere Antwort."
                Html.div [
                    prop.custom ("data-ds-demo", "form-conflict-question")
                    prop.className "max-w-sm space-y-3"
                    prop.children [
                        Form.conflictQuestion
                            { Key = "styleguide-market"
                              Title = "„Markt“ passt auch"
                              Text = "4 Buchungen passen auf beide Regeln, zuletzt Baumarkt Nord am 12.12. Welche Regel gewinnt?"
                              Options =
                                [ { Title = "Haus & Garten"; Detail = "„Baumarkt“, die neue Regel"; IsChosen = (conflictWins = Some true); OnChoose = fun () -> setConflictWins (Some true) }
                                  { Title = "Essen/Einkaufen"; Detail = "„Markt“"; IsChosen = (conflictWins = Some false); OnChoose = fun () -> setConflictWins (Some false) } ]
                              Note = "Gilt nur für diese zwei Regeln und neue Importe."
                              Locked = false }
                        Form.conflictQuestion
                            { Key = "styleguide-locked"
                              Title = "„Kiosk“ passt auch (gesperrt, solange es speichert)"
                              Text = "1 Buchung passt auf beide Regeln, Kiosk am Eck am 03.12. Welche Regel gewinnt?"
                              Options =
                                [ { Title = "Haus & Garten"; Detail = "„Baumarkt“, die neue Regel"; IsChosen = true; OnChoose = ignore }
                                  { Title = "Essen auswärts"; Detail = "„Kiosk“"; IsChosen = false; OnChoose = ignore } ]
                              Note = "Gilt nur für diese zwei Regeln und neue Importe."
                              Locked = true }
                        Form.submitButtonBlock "styleguide-submit-locked" "Regel anlegen" ignore false conflictWins.IsNone []
                    ]
                ]
                note "submitButtonBusy: der eigene Aufruf läuft (IsBusy). Spinner, aria-disabled und aria-busy, aber kein disabled, der Fokus bleibt. Eine fremde Sperre setzt disabled. Beispiel: Zugangsdaten speichern der Karte Comdirect."
                Html.div [
                    prop.custom ("data-ds-demo", "form-submit-button-busy")
                    prop.children [ Form.submitButtonBusy "Zugangsdaten speichern" ignore true false [ ("Name", "x") ] ]
                ]
            ]
        ]
    ]

/// Modal-Demo (Desktop-Dialog) per useState.
[<ReactComponent>]
let private ModalDemo () =
    let isOpen, setOpen = React.useState false
    let isAsking, setAsking = React.useState false

    section "16. Modal (Desktop-Dialog)" [
        note "Zentrierte Dialoge auf Desktop. Mobile Auswahl-Flows → BottomSheet (keyboard-fest). styleguide.md §5/§7.1."
        // data-ds-card-trigger: Export-Skript öffnet das Modal über diesen stabilen
        // Selektor, bevor es components-modal.html schreibt. Modal.view portalt nach
        // document.body (wie BottomSheet), ein umschließendes data-ds-card würde das
        // Modal also nicht mit erfassen.
        Html.span [
            prop.custom ("data-ds-card-trigger", "components-modal")
            prop.custom ("data-ds-card-name", "Modal")
            prop.custom ("data-ds-card-subtitle", "Zentrierter Desktop-Dialog mit Abbrechen und OK")
            prop.children [ Button.secondary "Modal öffnen" (fun () -> setOpen true) ]
        ]
        Modal.simple isOpen "Verbindung testen" (fun () -> setOpen false) [
            Modal.body [ Html.p [ prop.className "text-sm text-text-secondary"; prop.text "Beispiel-Dialog. Schließen über einen Knopf oder Esc, ein Klick daneben schließt ihn nicht." ] ]
            Modal.footer [
                Button.secondary "Abbrechen" (fun () -> setOpen false)
                Button.primary "OK" (fun () -> setOpen false)
            ]
        ]
        note "confirmDangerWith: wie confirmDanger, der linke Knopf mit eigenem Text und dem Fokus beim Öffnen. Ein Klick neben den Dialog wirkt wie er."
        Button.secondary "Rückfrage öffnen" (fun () -> setAsking true)
        Modal.confirmDangerWith
            { IsOpen = isAsking
              Title = "Angefangene Buchung verwerfen?"
              Message = "Deine Eingaben in „Neue Buchung“ gehen verloren."
              CancelText = "Weiter eingeben"
              ConfirmText = "Verwerfen"
              OnConfirm = fun () -> setAsking false
              OnCancel = fun () -> setAsking false
              TestId = None }
    ]

/// Toast-Demo per useState: der eine Toast am PC (`Toast.single`, ab 1024 px). Ein neuer Toast ersetzt den alten,
/// "Schließen" markiert ihn als exiting (Exit-Animation) und blendet ihn erst nach `Types.Toast.exitDurationMs` aus.
/// Dieselbe Zwei-Phasen-Mechanik wie in der App (State.fs), hier lokal nachgebaut, da die Galerie keinen App-State
/// berührt. Unter 1024 px zeigt die App dieselbe Meldung in der Leiste (Abschnitt 17a).
[<ReactComponent>]
let private ToastDemo () =
    let current, setCurrent = React.useState (None: Toast.ToastItem option)
    let currentRef = React.useRef current
    currentRef.current <- current

    let fire variant message action () =
        setCurrent (Some { Id = Guid.NewGuid(); Message = message; Variant = variant; Exiting = false; Action = action })
    // Phase 1: markiere exiting (Exit-Animation startet); Phase 2: blende nach Ablauf aus.
    let dismiss (id: Guid) =
        match currentRef.current with
        | Some item when item.Id = id && not item.Exiting ->
            setCurrent (Some { item with Exiting = true })
            Fable.Core.JS.setTimeout
                (fun () ->
                    match currentRef.current with
                    | Some shown when shown.Id = id -> setCurrent None
                    | _ -> ())
                Types.Toast.exitDurationMs
            |> ignore
        | _ -> ()

    section "17. Toast" [
        note "Nur ab 1024 px und nur für Meldungen ohne Ort: höchstens einer, ein neuer ersetzt den alten, geht nach 5 s, mit ✕. Unter 1024 px die Leiste (17a). styleguide.md §5/§6/§7.13."
        row [
            // data-ds-card-trigger: Export-Skript klickt hier, damit ein Toast sichtbar ist, bevor
            // components-toast.html geschrieben wird. Der Toast ist nicht portalt, das data-ds-card unten erfasst ihn.
            Html.span [
                prop.custom ("data-ds-card-trigger", "components-toast")
                prop.children [ Button.secondary "Erfolg" (fire Toast.Success "Gespeichert" None) ]
            ]
            Button.secondary "Fehler" (fire Toast.Error "Nicht gespeichert: Datenbankfehler, der Grund steht im Server-Log." None)
            Button.secondary "Info" (fire Toast.Info "3 Buchungen abgerufen" None)
            Button.secondary "Mit Rückgängig" (fire Toast.Success "REWE Mitte geprüft" (Some { Label = "Rückgängig" }))
        ]
        Html.div [
            prop.custom ("data-ds-card", "components-toast")
            prop.custom ("data-ds-card-name", "Toast")
            prop.custom ("data-ds-card-subtitle", "Flüchtige Rückmeldung am PC als Erfolg, Fehler oder Info")
            prop.custom ("data-ds-group", "Feedback")
            // Im Fluss der Galerie statt `Toast.single` (fest, erst ab 1024 px): so steht der Toast auf jeder Breite.
            prop.children [
                Html.div [
                    prop.className "flex w-full max-w-sm flex-col"
                    prop.children [
                        match current with
                        | Some item ->
                            Toast.toast
                                { Id = item.Id
                                  Message = item.Message
                                  Variant = item.Variant
                                  Title = None
                                  Exiting = item.Exiting
                                  OnDismiss = dismiss
                                  Action = item.Action
                                  OnAction = dismiss }
                        | None -> Html.none
                    ]
                ]
            ]
        ]
    ]

/// Rückmeldung am Handy ohne Toast (Regel R3, ADR 0098, §7.13): die echten Bausteine aus `Feedback`, als Vorschau
/// im Fluss der Seite. Die Demo „Meldung“ setzt nacheinander die Töne und zeigt Wechsel, Ersetzen und Eingang.
[<ReactComponent>]
let private FeedbackDemo () =
    let undo : Feedback.Act = { Label = "Rückgängig"; OnClick = ignore }
    let retry : Feedback.Act = { Label = "Erneut"; OnClick = ignore }
    let add quiet testId : Feedback.Add =
        { TestId = testId
          Label = "Buchung"
          AriaLabel = "Neue Buchung"
          Quiet = quiet
          OnClick = ignore
          HideFrom = Feedback.AddBreakpoint.FromLg }
    let msg tone action detail act : Feedback.Message =
        { Tone = tone; Action = action; Detail = detail; Act = act }
    let examples : (string * Feedback.Message) list =
        [ "Ok mit Rückgängig", msg Feedback.Tone.Ok "Geprüft" (Some "REWE Markt GmbH Filiale Leipzig-Gohlis") (Some undo)
          "Zusammengefasst", msg Feedback.Tone.Ok "3 geprüft" (Some "REWE, Bäckerei Schmidt, Tankstelle") (Some undo)
          "Läuft", msg Feedback.Tone.Running "Abrufen läuft …" None None
          "Ok ohne Knopf", msg Feedback.Tone.Ok "Abgerufen" (Some "3 neu, 1 geändert") None
          "Fehler", msg Feedback.Tone.Error "Abrufen gescheitert" (Some "Comdirect antwortet nicht") (Some retry)
          // Wie „Geprüft“ für eine Auswahl mit einer wartenden Buchung (`reviewBatchFeedback`).
          "Warnung", msg Feedback.Tone.Warning "2 geprüft" (Some "1 vielleicht doppelt") (Some undo)
          "Info", msg Feedback.Tone.Info "Regeln neu geladen" (Some "12 Regeln aus rules.yml") None ]
    let step, setStep = React.useState 0
    let current = snd examples.[step % examples.Length]
    let preview (children: ReactElement list) =
        Html.div [ prop.className "max-w-sm"; prop.children children ]
    let flashOn, setFlashOn = React.useState 0
    React.useEffect (
        (fun () ->
            if flashOn > 0 then
                let timer = Fable.Core.JS.setTimeout (fun () -> setFlashOn 0) 700
                FsReact.createDisposable (fun () -> Fable.Core.JS.clearTimeout timer)
            else
                FsReact.createDisposable ignore),
        [| box flashOn |]
    )

    section "17a. Rückmeldung (Feedback)" [
        note "Am Handy (unter 1024 px) kein Toast. Jede Rückmeldung hat einen festen Platz: am Ort (Feld leuchtet, Bestätigung darunter, Zeile „gelöscht“), bei offenem Sheet eine Zeile über dem Hauptknopf, sonst die Meldungsleiste über der Navigation. Immer nur eine Meldung, ohne ✕ und ohne Zeitlimit. styleguide.md §7.13, ADR 0098."
        Html.div [
            prop.custom ("data-testid", "styleguide-feedback")
            prop.className "space-y-4"
            prop.children [
                subTitle "Leiste in Ruhe mit „+ Buchung“ (gefüllt und ruhig)"
                preview [ Feedback.bar Feedback.BarPlacement.Preview None (Some (add false "styleguide-feedback-add")) ]
                preview [ Feedback.bar Feedback.BarPlacement.Preview None (Some (add true "styleguide-feedback-add-quiet")) ]
                subTitle "Leiste mit Meldung, „+ Buchung“ rund"
                for label, m in examples do
                    React.KeyedFragment (label, [
                        caption label
                        preview [ Feedback.bar Feedback.BarPlacement.Preview (Some m) (Some (add false $"styleguide-feedback-add-{label}")) ]
                    ])
                subTitle "Leiste ohne „+ Buchung“ (nur solange eine Meldung steht)"
                preview [
                    Feedback.bar
                        Feedback.BarPlacement.Preview
                        (Some (msg Feedback.Tone.Ok "Regel gespeichert" (Some "Bäckerei Schmidt → Lebensmittel") (Some undo)))
                        None
                ]
                subTitle "Lange Aktion: bricht um, die Leiste wächst mit"
                preview [
                    Feedback.bar
                        Feedback.BarPlacement.Preview
                        (Some (msg Feedback.Tone.Ok "Kategorie geändert, Prüfvermerk gesetzt" (Some "Ein Zahlungsempfänger mit einem sehr langen Namen, der in keine Zeile passt") (Some undo)))
                        (Some (add false "styleguide-feedback-add-long"))
                ]
                subTitle "Demo: Meldung wechseln"
                row [
                    Button.secondary "Meldung" (fun () -> setStep (step + 1))
                ]
                preview [ Feedback.bar Feedback.BarPlacement.Preview (Some current) (Some (add false "styleguide-feedback-add-demo")) ]
                subTitle "Zeile im Sheet über dem Hauptknopf"
                preview [
                    Html.div [
                        prop.className "space-y-2"
                        prop.children [
                            Feedback.sheetLine (msg Feedback.Tone.Ok "50,00 € nach Reise" None (Some undo))
                            // Beim Tipp auf eine Nachricht mit offener Eingabe im Sheet der Buchung, ohne eigene Ansage (ledger-qbt3r).
                            Feedback.sheetLineSilentWrapping
                                (msg Feedback.Tone.Info "Seite nicht gewechselt" (Some "Eine Eingabe ist noch offen.") (Some { Label = "Ansehen"; OnClick = ignore }))
                            Feedback.sheetLine (msg Feedback.Tone.Warning Components.Budget.Moves.moveBlockedText None None)
                            Feedback.sheetLine
                                (msg
                                    Feedback.Tone.Error
                                    "Nicht verschoben:"
                                    (Some "Der Monat ist nicht lesbar. Das Geld steht noch in Lebensmittel.")
                                    None)
                        ]
                    ]
                ]
                // budgeting-v7e3k: am Handy die Ablehnung zu einer anderen Kategorie mit deren Namen, darunter die eigene Zeile.
                subTitle "Zwei Zeilen: oben eine andere Kategorie mit Namen, darunter die gezeigte"
                preview [
                    Html.div [
                        prop.className "space-y-2"
                        prop.children [
                            Feedback.sheetLineSilent (msg Feedback.Tone.Error "Nicht zugewiesen · Essen: Der Monat ist nicht offen." None None)
                            Feedback.sheetLine (msg Feedback.Tone.Ok "50,00 € nach Reise" None (Some undo))
                        ]
                    ]
                ]
                // budgeting-z3we7: der feste Platz über den Knöpfen eines Dialogs und der Grund unter einer Zeile.
                subTitle "Platz über den Knöpfen eines Dialogs, Grund unter einer Zeile"
                preview [
                    Html.div [
                        prop.className "max-w-[412px] space-y-1"
                        prop.children [
                            Feedback.sheetLineSlot "styleguide-slot-empty" false None
                            Feedback.sheetLineSlot "styleguide-slot-ok" false (Some (msg Feedback.Tone.Ok "Kleidung für Dezember pausiert" None (Some undo)))
                            Feedback.sheetLineSlot "styleguide-slot-locked" true (Some (msg Feedback.Tone.Ok "Kleidung für Dezember pausiert" None (Some undo)))
                            Feedback.sheetLineSlot "styleguide-slot-running" true (Some (msg Feedback.Tone.Running "Pause bei Kleidung wird aufgehoben …" None None))
                            Feedback.sheetLineSlot
                                "styleguide-slot-error"
                                false
                                (Some (msg Feedback.Tone.Error "Pause bei Kleidung nicht aufgehoben:" (Some "Die Pause besteht weiter.") (Some retry)))
                            Feedback.sheetLineSlot
                                "styleguide-slot-lost"
                                false
                                (Some
                                    (msg
                                        Feedback.Tone.Warning
                                        "Unklar, ob die Pause bei Kleidung aufgehoben ist:"
                                        (Some "keine Verbindung zum Server.")
                                        (Some retry)))
                            Feedback.rowFailure "Nicht pausiert: Kleidung hat kein Target."
                            Feedback.rowLost "Ob die Pause gespeichert ist, ist unklar: keine Verbindung zum Server. Der Stand wird gleich neu gelesen."
                        ]
                    ]
                ]
                // ledger-pz5wv: die Zeile der letzten Aktion unter „Passt, weiter“ im Durchgehen (in `ReviewCard.foot`).
                subTitle "Zeile der letzten Aktion (Durchgehen)"
                preview [
                    Html.div [
                        prop.className "max-w-[412px] space-y-1"
                        prop.children [
                            for m in
                                [ msg Feedback.Tone.Ok "Passt" (Some "Stadtwerke Leipzig") (Some undo)
                                  msg Feedback.Tone.Ok "Passt" (Some "REWE Markt GmbH Filiale Leipzig-Gohlis Georg-Schumann-Straße") (Some undo)
                                  msg Feedback.Tone.Error "Nicht geprüft" (Some "Buchung nicht gefunden") (Some retry)
                                  msg Feedback.Tone.Warning "Ob die Kategorie geändert ist, ist unklar:" (Some "keine Verbindung zum Server.") (Some retry)
                                  msg Feedback.Tone.Ok "Als neu übernommen" (Some "Bäckerei Schmidt") None ] ->
                                ReviewCard.foot "review" (ReviewCard.FootLast m)
                        ]
                    ]
                ]
                subTitle "Feld mit Leuchten und Bestätigung"
                row [ Button.secondary "Leuchten" (fun () -> setFlashOn (flashOn + 1)) ]
                preview [
                    Html.div [
                        prop.className "space-y-1"
                        prop.children [
                            Html.div [
                                prop.className (if flashOn > 0 then Feedback.flash else "")
                                prop.children [
                                    Input.pickerField "styleguide-feedback-field" "Kategorie" (Some "Bahn") "Kategorie wählen" None false ignore
                                ]
                            ]
                            Feedback.fieldNote "Bahn · 84,20 € verfügbar" (Some undo)
                            // ledger-p5y9s: mit Ton, wie im Detail des Kassenbuchs.
                            Feedback.fieldNoteWith Feedback.Tone.Ok "Geändert" (Some undo)
                            // Gelb wie die gesperrte Verschiebung im Budget (`Moves.moveBlockedText`).
                            Feedback.fieldNoteWith Feedback.Tone.Warning Components.Budget.Moves.moveBlockedText None
                            Feedback.fieldNoteWith Feedback.Tone.Error "Nicht geändert: Interner Fehler im Server (Kennung 3f9a1c2e), Details stehen im Server-Log." None
                            // „✓ Gespeichert“ in der Erfolgsrolle (Einstellungen, banking-import-vwhfm).
                            Feedback.saved "Gespeichert"
                            // Zeile über den Knöpfen einer Karte, Platz bleibt frei (Karte ING, banking-import-n4z2a).
                            Feedback.savedLine (Some "2 Konten gespeichert")
                        ]
                    ]
                ]
                subTitle "Zustand der Buchung mit Aktion unter einem Feld (Feedback.stateNote)"
                preview [
                    Html.div [
                        prop.className "space-y-1"
                        prop.children [
                            // ledger-xbgv2: wie fieldNote, aber keine Meldung (ohne aria-live); laufend gedämpft.
                            Feedback.stateNote "styleguide-feedback-state-note" "Ersetzt die Gegenbuchung vom 09.12." undo false
                            Feedback.stateNote "styleguide-feedback-state-note-running" "Ersetzt die Gegenbuchung vom 09.12." undo true
                        ]
                    ]
                ]
                subTitle "Zeile „gelöscht“ am Platz"
                preview [
                    Html.div [
                        prop.className "space-y-2"
                        prop.children [
                            Feedback.removedRowIn "Regel drei" Feedback.RemovedPhase.Removing
                            Feedback.removedRow "Regel drei" undo
                            Feedback.removedRowUnnamed "Buchung" (Feedback.RemovedPhase.Removed undo)
                            Feedback.removedRowIn "Eine Regel mit einem sehr langen Namen für die Zeile" Feedback.RemovedPhase.Restoring
                            Feedback.removedRowIn
                                "Regel drei"
                                (Feedback.RemovedPhase.RestoreFailed ("Datenbankfehler bei restore_rule: gesperrt", { undo with Label = "Erneut" }))
                            Feedback.removedRowIn
                                "Rewe"
                                (Feedback.RemovedPhase.RestoreUnclear ("Ob die Buchung wiederhergestellt ist, ist unklar: keine Verbindung zum Server.", undo))
                        ]
                    ]
                ]
                subTitle "Hinweis zum Zustand der Seite (nicht neu gelesen)"
                preview [
                    Html.div [
                        prop.className "space-y-2"
                        prop.children [
                            Feedback.stateHint
                                "styleguide-feedback-state"
                                "Beträge nicht neu gelesen, sie können veraltet sein."
                                [ "Server antwortet nicht (503)" ]
                                (Some { Label = "Neu laden"; OnClick = ignore })
                                false
                            Feedback.stateHint
                                "styleguide-feedback-state-running"
                                "Historie nicht neu gelesen, sie kann veraltet sein."
                                []
                                (Some { Label = "Neu laden"; OnClick = ignore })
                                true
                        ]
                    ]
                ]
            ]
        ]
    ]

/// BottomSheet-Demo (mobiles Picker-Muster, ADR 0005) per useState.
[<ReactComponent>]
let private BottomSheetDemo () =
    let isOpen, setOpen = React.useState false
    let inspectorOpen, setInspectorOpen = React.useState false
    let tallOpen, setTallOpen = React.useState false
    let chosen, setChosen = React.useState ""
    let confirmOpen, setConfirmOpen = React.useState false
    let changeOpen, setChangeOpen = React.useState false
    let belowLgOpen, setBelowLgOpen = React.useState false
    let backOpen, setBackOpen = React.useState false
    let backChoosing, setBackChoosing = React.useState false
    let closeBack () =
        setBackOpen false
        setBackChoosing false

    section "18. BottomSheet (mobiles Picker-Muster)" [
        note "Mobile Auswahl-/Picker-Flows (keyboard-aware, visual-viewport-Anker, Click-Commit). Baust du ein neues Sheet, erbe das Muster — erfinde Anker/Commit nicht neu. ADR 0005, styleguide.md §7.1."
        row [
            // data-ds-card-trigger: Export-Skript (design-system-t82sg) öffnet das Sheet
            // über diesen stabilen Selektor, bevor es components-bottomsheet.html schreibt.
            // BottomSheet.view portalt nach document.body, ein umschließendes data-ds-card
            // würde das Sheet also nicht mit erfassen.
            Html.span [
                prop.custom ("data-ds-card-trigger", "components-bottomsheet")
                prop.custom ("data-ds-card-name", "BottomSheet")
                prop.custom ("data-ds-card-subtitle", "Mobiles Auswahl-Sheet für die Kontowahl")
                prop.children [ Button.secondary "Konto wählen" (fun () -> setOpen true) ]
            ]
            if chosen <> "" then Badge.info chosen
        ]
        // Options-Zeile (ledger-skpcx): gewählt mit Haken, ungewählt ohne. Sortier-Sheet im Kassenbuch.
        Html.div [
            prop.custom ("data-ds-card-name", "BottomSheet.optionRow")
            prop.className "max-w-sm"
            prop.children [
                BottomSheet.sectionTitle "Options-Zeile (Sortieren)"
                BottomSheet.optionRow "Neueste zuerst" true ignore
                BottomSheet.optionRow "Älteste zuerst" false ignore
            ]
        ]
        subTitle "Kopf eines Sheets (BottomSheet.withHead)"
        note "Sheet fast über den ganzen Bildschirm mit eigenem Kopf statt Titel und Schließen (factsheets-rxszj): Detail eines Steckbriefs mit „‹ Übersicht“ und „Bearbeiten“, Formular mit „Abbrechen“, Titel und „Speichern“. Hier nur die Kopfzeilen."
        Html.div [
            prop.custom ("data-ds-card-name", "BottomSheet.withHead")
            prop.className "flex max-w-sm flex-col gap-2"
            prop.children [
                Html.div [
                    prop.className $"flex min-h-14 items-center gap-1 border-b {Tokens.Borders.subtle} px-1 py-1"
                    prop.children [
                        BottomSheet.headAction "styleguide-head-back" BottomSheet.Quiet "‹ Übersicht" false ignore
                        BottomSheet.headSpacer ()
                        BottomSheet.headAction "styleguide-head-edit" BottomSheet.Lead "Bearbeiten" false ignore
                    ]
                ]
                Html.div [
                    prop.className $"flex min-h-14 items-center gap-1 border-b {Tokens.Borders.subtle} px-1 py-1"
                    prop.children [
                        BottomSheet.headAction "styleguide-head-cancel" BottomSheet.Quiet "Abbrechen" false ignore
                        BottomSheet.headTitle "Steckbrief bearbeiten"
                        BottomSheet.headAction "styleguide-head-save" BottomSheet.Lead "Speichern" false ignore
                    ]
                ]
                // Laufzustand: Spinner vor dem Text, aria-busy, ein Tipp tut nichts. „Abbrechen“ ist derweil gesperrt
                // (`headActionLocked`, gedämpft ohne Spinner, factsheets-grmc9).
                Html.div [
                    prop.className $"flex min-h-14 items-center gap-1 border-b {Tokens.Borders.subtle} px-1 py-1"
                    prop.children [
                        BottomSheet.headActionLocked "styleguide-head-cancel-busy" BottomSheet.Quiet "Abbrechen" true ignore
                        BottomSheet.headTitle "Steckbrief bearbeiten"
                        BottomSheet.headAction "styleguide-head-save-busy" BottomSheet.Lead "Speichern" true ignore
                    ]
                ]
            ]
        ]
        subTitle "Fester Bereich unter dem Kopf (BottomSheet.withHeadPinned)"
        note "Wie withHead, dazu ein fester Bereich zwischen Kopf und rollendem Inhalt (.sheet-pinned, factsheets-n5b2z). Für Meldungen, die zum Hauptknopf im Kopf gehören und immer sichtbar bleiben müssen (§7.13 Platz 2): Meldungen ohne Feld im Formular eines Steckbriefs, ohne Antwort gelb, eine Ablehnung rot. Nicht für Fehler zu einer Eingabe, die stehen am Feld. Hier Kopf und fester Bereich."
        Html.div [
            prop.custom ("data-ds-card-name", "BottomSheet.withHeadPinned")
            prop.className "flex max-w-sm flex-col"
            prop.children [
                Html.div [
                    prop.className $"flex min-h-14 items-center gap-1 border-b {Tokens.Borders.subtle} px-1 py-1"
                    prop.children [
                        BottomSheet.headAction "styleguide-pinned-cancel" BottomSheet.Quiet "Abbrechen" false ignore
                        BottomSheet.headTitle "Neuer Steckbrief"
                        BottomSheet.headAction "styleguide-pinned-save" BottomSheet.Lead "Speichern" false ignore
                    ]
                ]
                Html.div [
                    prop.className "sheet-pinned"
                    prop.children [
                        ErrorDisplay.pinnedMessages
                            ErrorDisplay.UnderSheetHead
                            "styleguide-pinned-messages"
                            [ ErrorDisplay.inlineAttention "Keine Antwort vom Server. Die Eingaben sind noch da. Noch einmal speichern."
                              ErrorDisplay.inline' "Der Steckbrief ließ sich nicht löschen." ]
                    ]
                ]
            ]
        ]
        subTitle "Meldungen beim Hauptknopf (ErrorDisplay.pinnedMessages)"
        note "Die Hülle der Meldungen ohne Feld, außerhalb des rollenden Inhalts (§7.13 Platz 2, factsheets-n5b2z). Am Handy UnderSheetHead im festen Bereich von withHeadPinned (oben), am PC AboveButtonBar zwischen rollendem Inhalt und Knopfleiste eines Panels (hier). Ohne Antwort gelb (inlineAttention), eine Ablehnung rot (inline'). Ohne Meldung keine Hülle."
        Html.div [
            prop.custom ("data-ds-card-name", "ErrorDisplay.pinnedMessages")
            prop.className $"flex max-w-md flex-col {Tokens.Radius.sm} border {Tokens.Borders.subtle}"
            prop.children [
                ErrorDisplay.pinnedMessages
                    ErrorDisplay.AboveButtonBar
                    "styleguide-pinned-messages-panel"
                    [ ErrorDisplay.inlineAttention "Keine Antwort vom Server. Die Eingaben sind noch da. Noch einmal speichern."
                      ErrorDisplay.inline' "Der Steckbrief ließ sich nicht löschen." ]
                Html.div [
                    prop.className $"flex items-center gap-2 border-t {Tokens.Borders.subtle} px-5 py-3"
                    prop.children [
                        Detail.panelButton Detail.PanelLead "Speichern" false false ignore
                        Detail.panelButton Detail.PanelPlain "Abbrechen" false false ignore
                    ]
                ]
            ]
        ]
        subTitle "Rückfrage im Sheet (BottomSheet.confirmDanger)"
        note "Vor einer zerstörenden Aktion am Handy, das Gegenstück zu Modal.confirmDanger. Steht als Block im Sheet, role alertdialog mit aria-labelledby, ohne aria-modal (im Fluss des Sheets, keine Fokusfalle). Beim Öffnen hat Abbrechen den Fokus, Escape bricht ab. Nach dem Schließen geht der Fokus auf den Knopf, der die Rückfrage geöffnet hat (ReturnFocus): nach Abbrechen ist er wieder bedienbar, nach dem Bestätigen dreht er mit dem laufenden Aufruf. Das nur, wenn der Fokus beim Schließen noch in der Rückfrage lag oder auf body gefallen ist; schließt sie, weil im Feld darüber getippt wurde, bleibt der Fokus im Feld. Höchstens eine Rückfrage zugleich. Beispiel: Target entfernen. Steht auch außerhalb eines Sheets im Fluss einer Karte: „Bank trennen“ der Karte Comdirect."
        Html.div [
            prop.custom ("data-ds-card-name", "BottomSheet.confirmDanger")
            prop.className "max-w-sm"
            prop.children [
                if confirmOpen then
                    BottomSheet.confirmDanger
                        { Title = "Target entfernen?"
                          Message = "Das Target wird entfernt. Der Fehlbetrag entfällt."
                          ConfirmText = "Entfernen"
                          OnConfirm = fun () -> setConfirmOpen false
                          OnCancel = fun () -> setConfirmOpen false
                          ReturnFocus = Some "[data-ds-card-name='BottomSheet.confirmDanger'] button" }
                else
                    Button.danger "Target entfernen" (fun () -> setConfirmOpen true)
            ]
        ]
        subTitle "Rückfrage im Sheet (BottomSheet.confirm)"
        note "Vor einer Aktion mit Folgen am Handy, das Gegenstück zu Modal.confirm: wie confirmDanger, der Knopf im Akzent. Beispiel: der Wechsel der Art eines Targets."
        Html.div [
            prop.custom ("data-ds-card-name", "BottomSheet.confirm")
            prop.className "max-w-sm"
            prop.children [
                if changeOpen then
                    BottomSheet.confirm
                        { Title = "Rhythmus wechseln?"
                          Message = "Der Tag des Targets geht verloren."
                          ConfirmText = "Wechseln"
                          OnConfirm = fun () -> setChangeOpen false
                          OnCancel = fun () -> setChangeOpen false
                          ReturnFocus = Some "[data-ds-card-name='BottomSheet.confirm'] button" }
                else
                    Button.primary "Target speichern" (fun () -> setChangeOpen true)
            ]
        ]
        subTitle "Chip mit Trefferfläche (BottomSheet.chipButtonTouch)"
        note "Wie chipButton, am Handy 48 px hoch, ab md 36 px. Hält den Fokus im Feld, die Tastatur bleibt offen. Zuletzt-Chips im Formular \"Neue Buchung\"."
        Html.div [
            prop.className "flex flex-wrap gap-2"
            prop.children [
                for label in [ "REWE · Lebensmittel"; "Bäcker · Lebensmittel" ] ->
                    React.KeyedFragment (label, [ BottomSheet.chipButtonTouch label ignore ])
            ]
        ]
        subTitle "Fast ganzer Bildschirm (BottomSheet.tallInspector)"
        note "Nur offen gerendert, Höhe Viewport minus 72 px, wird mit offener Tastatur kleiner. Der Untertitel bricht um. Für eine lange Liste von Feldern, die mehrere Zeilen zugleich zeigt (Sheet „Minus ausgleichen“)."
        row [ Button.secondary "Hohes Sheet" (fun () -> setTallOpen true) ]
        if tallOpen then
            BottomSheet.tallInspector
                { IsOpen = true
                  OnClose = fun () -> setTallOpen false
                  Title = "Minus ausgleichen"
                  Subtitle = Some "Geld aus Kategorien nach „Zu verteilen“ zurücknehmen"
                  Footer = Some [ Button.primaryFullWidth "Zurücknehmen" ignore ] }
                []
                [ Html.p [ prop.className "text-sm text-text-secondary pb-2"; prop.text "Fester Bereich" ] ]
                [ Html.p [ prop.className "text-sm text-text-muted"; prop.text "Scrollender Inhalt" ] ]
        subTitle "Nur unter 1024 px (BottomSheet.viewBelowLg)"
        note "Wie BottomSheet.view mit data-testid am offenen Sheet, aber nur unter 1024 px (lg:hidden an der Hülle): ab 1024 px steht an seiner Stelle ein Panel oder Dialog (Detail einer Position, „Neues Papier im Depot“ im Kassenbuch, ledger-qj7tk). Steht an seiner Stelle ein Dialog mit Feldern, rendert die Seite je Breite nur eine Hülle. Hier ab 1024 px unsichtbar."
        row [ Button.secondary "Sheet unter 1024 px" (fun () -> setBelowLgOpen true) ]
        BottomSheet.viewBelowLg
            "styleguide-sheet-below-lg"
            { IsOpen = belowLgOpen
              OnClose = fun () -> setBelowLgOpen false
              Title = "Welt-ETF Beispiel (Acc)"
              Subtitle = Some "WKN XX0A1B · ISIN XX0000A1B014"
              Footer = None }
            [ Detail.fieldRow "styleguide-sheet-below-lg-quantity" "Stück" (Detail.valueText Tokens.Colors.textPrimary "152,318") None ]
        subTitle "Zurücktaste am Handy (BottomSheet.viewWithBack)"
        note "Unter 1024 px schließt die Zurücktaste jedes Sheet wie ×, ohne Zutun des Aufrufers (§7.1 Punkt 5). viewWithBack ist für ein Sheet, in dem × aus einer Auswahl heraus alles schließt: Zurück führt dort erst zum Inhalt, der nächste Druck schließt das Sheet (Filter im Kassenbuch)."
        row [ Button.secondary "Sheet mit Auswahl" (fun () -> setBackOpen true) ]
        BottomSheet.viewWithBack
            (if backChoosing then Some (fun () -> setBackChoosing false) else None)
            { IsOpen = backOpen
              OnClose = closeBack
              Title = (if backChoosing then "Sortieren" else "Filter")
              Subtitle = None
              Footer = None }
            [ if backChoosing then
                  BottomSheet.optionRow "Neueste zuerst" true (fun () -> setBackChoosing false)
                  BottomSheet.optionRow "Älteste zuerst" false (fun () -> setBackChoosing false)
              else
                  Button.secondary "Sortieren" (fun () -> setBackChoosing true) ]
        subTitle "Feste Höhe (BottomSheet.inspector)"
        note "500 px hoch, wird mit offener Tastatur kleiner. Der feste Bereich bleibt stehen, nur der Inhalt scrollt. Im Kopf stehen sheetArrow neben Schließen, je 48 px, am Rand hält sheetArrowGap den Platz. Titel und Unterzeile kürzen."
        row [ Button.secondary "Sheet mit fester Höhe" (fun () -> setInspectorOpen true) ]
        BottomSheet.inspector
            { IsOpen = inspectorOpen
              OnClose = fun () -> setInspectorOpen false
              Title = "Lebensmittel"
              Subtitle = Some "Alltag · Oktober 2026"
              Footer = None }
            [ Button.sheetArrowGap ()
              Button.sheetArrow "styleguide-sheet-next" "Nächste Kategorie" (Icons.chevronDown Icons.SM Icons.Default) ignore ]
            [ Html.p [ prop.className "text-sm text-text-secondary pb-2"; prop.text "Fester Bereich" ] ]
            [ Html.p [ prop.className "text-sm text-text-muted"; prop.text "Scrollender Inhalt" ] ]
        BottomSheet.view
            {
                IsOpen = isOpen
                OnClose = fun () -> setOpen false
                Title = "Konto wählen"
                Subtitle = Some "Strukturiert auswählen statt frei tippen (ADR 0004)"
                Footer = None
            }
            [
                BottomSheet.sectionTitle "Konten"
                Html.div [
                    prop.className "flex flex-wrap gap-2 p-2"
                    // Mapped Chip-Liste: jeder Chip braucht einen stabilen Key. chipButton
                    // (shared) reicht keinen `prop.key` durch → keyed-Fragment je Konto-Name.
                    prop.children (
                        [ "Girokonto"; "Bar"; "Kreditkarte" ]
                        |> List.map (fun acc ->
                            React.KeyedFragment (acc, [
                                BottomSheet.chipButton acc false (fun () ->
                                    setChosen acc
                                    setOpen false)
                            ]))
                    )
                ]
            ]
    ]

/// Gemeinsames Beispiel-Fixture für die Kategorien-Demos (Einzelauswahl-Picker und
/// Mehrfachauswahl): fünf erfundene, plausible Kategorien in zwei Gruppen
/// (Id, Gruppe, Name, Available).
let private demoCategoryData : (string * string * string * decimal) list = [
    "lebensmittel", "Lebenshaltung", "Lebensmittel", 128.40m
    "freizeit", "Lebenshaltung", "Freizeit", -32.10m
    "sonstiges", "Lebenshaltung", "Sonstiges", 0m
    "miete", "Fixkosten", "Miete", 850.00m
    "versicherung", "Fixkosten", "Versicherung", -15.50m
]

/// Kategorienauswahl-Demo (design-system-y6gkd): das Sheet von `CategoryPicker` mit erfundenen Beispieldaten,
/// Vorschläge, Zuletzt verwendet und die Gruppenliste mit Available rechts. Der alte Picker
/// `BottomSheet.categoryPicker` ist mit ledger-ea70s entfallen; die Karte `components-categorypicker` zeigt den
/// einen Picker, den alle Stellen nutzen.
[<ReactComponent>]
let private CategoryPickerDemo () =
    let isOpen, setOpen = React.useState false
    let chosen, setChosen = React.useState ""

    let guidOf (i: int) = Guid.Parse ("00000000-0000-0000-0000-" + (string (1900 + i)).PadLeft(12, '0'))
    let categories : YnabCategory list =
        demoCategoryData
        |> List.mapi (fun i (_, group, name, amount) ->
            { Id = YnabCategoryId (guidOf (i + 1))
              Name = name
              GroupName = group
              Available = Some { Amount = amount; Currency = "EUR" } })
    let nameOf (id: YnabCategoryId option) =
        categories |> List.tryFind (fun c -> Some c.Id = id) |> Option.map (fun c -> c.Name) |> Option.defaultValue ""
    let props : CategoryPicker.CategoryPickerProps =
        { Categories = categories
          Current = None
          Suggested = [ YnabCategoryId (guidOf 1); YnabCategoryId (guidOf 2) ]
          Recent = [ YnabCategoryId (guidOf 4) ]
          Accounts = []
          CurrentAccount = None
          AccountsLoad = CategoryPicker.PickerReady
          OfferWithout = true
          ToBeBudgeted = None
          StandLabel = None
          LoadState = CategoryPicker.PickerReady
          OnRetry = ignore
          OnSelect =
            CategoryPicker.categoryChoice (fun choice ->
                setChosen (nameOf choice)
                setOpen false)
          OnClose = fun () -> setOpen false }

    section "19. Kategorienauswahl (Kategorie ändern)" [
        note "Kategorie ändern im Kassenbuch (Ablauf 4, ledger-xbrht): Vorschläge und Zuletzt \
              verwendet zuerst, darunter alle Kategorien nach Gruppe mit Available rechts. Am Handy \
              als Sheet; aus einem offenen Sheet heraus ersetzt der Picker dessen Inhalt (sheetContent, \
              §7.15). ADR 0004, ADR 0005, styleguide.md §7.1/§7.2."
        row [
            // data-ds-card-trigger: Export-Skript öffnet den Picker über diesen stabilen
            // Selektor, bevor es components-categorypicker.html schreibt. Das Sheet portalt
            // nach document.body, ein umschließendes data-ds-card würde es nicht erfassen.
            Html.span [
                prop.custom ("data-ds-card-trigger", "components-categorypicker")
                prop.custom ("data-ds-card-name", "Kategorienauswahl")
                prop.custom ("data-ds-card-subtitle", "Sheet mit Vorschlägen, Zuletzt verwendet und Gruppenliste mit Available")
                prop.children [ Button.secondary "Kategorie wählen" (fun () -> setOpen true) ]
            ]
            if chosen <> "" then Badge.info chosen
        ]
        CategoryPicker.sheet isOpen (Some "REWE Markt") props
    ]

/// Kategorie-Picker mit Einfachauswahl (design-system-gffps): Popover (PC) und Sheet (Handy)
/// zeigen denselben Inhalt, dazu die Karte "Budget nach dem Wechsel". Erfundene Beispieldaten.
[<ReactComponent>]
let private CategoryPickerSingleDemo () =
    let popoverOpen, setPopoverOpen = React.useState false
    let sheetOpen, setSheetOpen = React.useState false
    let current, setCurrent = React.useState (Some (YnabCategoryId (Guid.Parse "00000000-0000-0000-0000-000000002002")))
    let chosenText, setChosenText = React.useState ""
    let plainOpen, setPlainOpen = React.useState false
    let loadingOpen, setLoadingOpen = React.useState false
    let failedOpen, setFailedOpen = React.useState false
    let retryCount, setRetryCount = React.useState 0
    let aboveOpen, setAboveOpen = React.useState false
    let inPanelOpen, setInPanelOpen = React.useState false
    let toBeBudgetedOpen, setToBeBudgetedOpen = React.useState false
    let selectionSheetOpen, setSelectionSheetOpen = React.useState false
    // Sheet einer Regel: die Auswahl der Kategorie ersetzt den Inhalt des Sheets (sheetContent, §7.15).
    let ruleSheetOpen, setRuleSheetOpen = React.useState false
    let rulePickerOpen, setRulePickerOpen = React.useState false
    // Zählt die OnSelect-Aufrufe, damit "genau einmal pro Klick" an der Galerie prüfbar ist.
    let selectCount, setSelectCount = React.useState 0
    let selectCounter = React.useRef 0

    let guidOf (i: int) = Guid.Parse ("00000000-0000-0000-0000-" + (string (2000 + i)).PadLeft(12, '0'))

    let categories : YnabCategory list =
        (demoCategoryData
         |> List.mapi (fun i (_, group, name, amount) ->
             { Id = YnabCategoryId (guidOf (i + 1))
               Name = name
               GroupName = group
               Available = Some { Amount = amount; Currency = "EUR" } }))

    let nameOf (id: YnabCategoryId option) =
        match id with
        | None -> CategoryPicker.withoutCategoryLabel
        | Some i -> categories |> List.tryFind (fun c -> c.Id = i) |> Option.map (fun c -> c.Name) |> Option.defaultValue ""

    let pickerProps (close: unit -> unit) : CategoryPicker.CategoryPickerProps =
        { Categories = categories
          Current = current
          Suggested = [ YnabCategoryId (guidOf 1); YnabCategoryId (guidOf 3); YnabCategoryId (guidOf 2) ]
          Recent = []
          Accounts = []
          CurrentAccount = None
          AccountsLoad = CategoryPicker.PickerReady
          OfferWithout = true
          ToBeBudgeted = None
          StandLabel = Some "Stand 14:02"
          LoadState = CategoryPicker.PickerReady
          OnRetry = ignore
          OnSelect =
            CategoryPicker.categoryChoice (fun choice ->
                selectCounter.current <- selectCounter.current + 1
                setSelectCount selectCounter.current
                setCurrent choice
                setChosenText (nameOf choice)
                close ())
          OnClose = close }

    section "26. Kategorie-Picker (Einfachauswahl)" [
        note "Kategorie ändern im Buchungs-Detail (Ablauf 4): Suche, Abschnitt Vorgeschlagen zum Payee \
              (höchstens drei), Zeile Ohne Kategorie, Gruppen mit Available rechts. Ein Klick übernimmt \
              sofort, Pfeile und Enter wählen, Esc schließt nur den Picker. Am PC als Popover am Auslöser, \
              am Handy als Sheet. Darunter die Karte Budget nach dem Wechsel. ADR 0005, ADR 0053, \
              styleguide.md §7.1."
        row [
            Html.div [
                prop.className "relative"
                prop.children [
                    Html.span [
                        prop.custom ("data-ds-demo", "category-picker-popover-trigger")
                        prop.children [ Button.secondary "Popover öffnen (PC)" (fun () -> setPopoverOpen (not popoverOpen)) ]
                    ]
                    Html.div [
                        prop.custom ("data-ds-demo", "category-picker-with-stand")
                        prop.children [ CategoryPicker.popover popoverOpen (pickerProps (fun () -> setPopoverOpen false)) ]
                    ]
                ]
            ]
            Html.div [
                prop.className "relative"
                prop.custom ("data-ds-demo", "category-picker-plain")
                prop.children [
                    Html.span [
                        prop.custom ("data-ds-demo", "category-picker-plain-trigger")
                        prop.children [ Button.secondary "Popover ohne Stand-Zeile" (fun () -> setPlainOpen (not plainOpen)) ]
                    ]
                    CategoryPicker.popover plainOpen { pickerProps (fun () -> setPlainOpen false) with StandLabel = None }
                ]
            ]
            Html.div [
                prop.className "relative"
                prop.custom ("data-ds-demo", "category-picker-loading")
                prop.children [
                    Html.span [
                        prop.custom ("data-ds-demo", "category-picker-loading-trigger")
                        prop.children [ Button.secondary "Popover lädt" (fun () -> setLoadingOpen (not loadingOpen)) ]
                    ]
                    CategoryPicker.popover
                        loadingOpen
                        { pickerProps (fun () -> setLoadingOpen false) with
                            Categories = []
                            LoadState = CategoryPicker.PickerLoading }
                ]
            ]
            Html.div [
                prop.className "relative"
                prop.custom ("data-ds-demo", "category-picker-failed")
                prop.children [
                    Html.span [
                        prop.custom ("data-ds-demo", "category-picker-failed-trigger")
                        prop.children [ Button.secondary "Popover fehlgeschlagen" (fun () -> setFailedOpen (not failedOpen)) ]
                    ]
                    CategoryPicker.popover
                        failedOpen
                        { pickerProps (fun () -> setFailedOpen false) with
                            Categories = []
                            LoadState = CategoryPicker.PickerFailed None
                            OnRetry = fun () -> setRetryCount (retryCount + 1) }
                ]
            ]
            Html.div [
                prop.custom ("data-ds-demo", "money-available")
                prop.className "flex items-center gap-4"
                prop.children [
                    Money.available 35.45m "EUR"
                    Money.available -12.5m "EUR"
                    Money.available 0m "EUR"
                ]
            ]
            Html.div [
                prop.className "relative"
                prop.custom ("data-ds-demo", "category-picker-to-be-budgeted")
                prop.children [
                    Html.span [
                        prop.custom ("data-ds-demo", "category-picker-to-be-budgeted-trigger")
                        prop.children [ Button.secondary "Popover mit Zu verteilen" (fun () -> setToBeBudgetedOpen (not toBeBudgetedOpen)) ]
                    ]
                    CategoryPicker.popover
                        toBeBudgetedOpen
                        { pickerProps (fun () -> setToBeBudgetedOpen false) with
                            OfferWithout = false
                            ToBeBudgeted = Some { Amount = { Amount = 35.45m; Currency = "EUR" }; Covered = false }
                            OnSelect = fun _ -> setToBeBudgetedOpen false }
                ]
            ]
            Html.div [
                prop.className "relative"
                prop.custom ("data-ds-demo", "category-picker-above")
                prop.children [
                    Html.span [
                        prop.custom ("data-ds-demo", "category-picker-above-trigger")
                        prop.children [ Button.secondary "Popover der Auswahl (PC, nach oben, ohne Haken)" (fun () -> setAboveOpen (not aboveOpen)) ]
                    ]
                    CategoryPicker.selectionPopover aboveOpen { pickerProps (fun () -> setAboveOpen false) with Current = None }
                ]
            ]
            Html.div [
                prop.className "relative"
                prop.custom ("data-ds-demo", "category-picker-in-panel")
                prop.children [
                    Html.span [
                        prop.custom ("data-ds-demo", "category-picker-in-panel-trigger")
                        prop.children [
                            Button.secondary "Popover der Auswahl im Panel (PC, nach unten, ohne Haken)" (fun () -> setInPanelOpen (not inPanelOpen))
                        ]
                    ]
                    CategoryPicker.selectionPopoverInPanel inPanelOpen { pickerProps (fun () -> setInPanelOpen false) with Current = None }
                ]
            ]
            Html.span [
                prop.custom ("data-ds-demo", "category-picker-selection-sheet-trigger")
                prop.children [ Button.secondary "Sheet der Auswahl (Handy, ohne Haken)" (fun () -> setSelectionSheetOpen true) ]
            ]
            Html.span [
                prop.custom ("data-ds-demo", "category-picker-retry-count")
                prop.className "text-xs text-text-muted"
                prop.text (string retryCount)
            ]
            Html.span [
                prop.custom ("data-ds-demo", "category-picker-sheet-trigger")
                prop.children [ Button.secondary "Sheet öffnen (Handy)" (fun () -> setSheetOpen true) ]
            ]
            if chosenText <> "" then Badge.info chosenText
            Html.span [
                prop.custom ("data-ds-demo", "category-picker-select-count")
                prop.className "text-xs text-text-muted"
                prop.text (string selectCount)
            ]
        ]
        CategoryPicker.sheet sheetOpen (Some "REWE Markt · -42,10 €") (pickerProps (fun () -> setSheetOpen false))
        subTitle "Auswahl ersetzt den Inhalt des Sheets"
        note "sheetContent: aus einem offenen Sheet heraus ersetzt der Picker dessen Inhalt, Titel und Schließen stellt das Sheet. Nach der Wahl oder beim Schließen kehrt das Sheet zu seinem Inhalt zurück (§7.15). So arbeiten Neue Buchung, Buchungs-Detail, Split und Geld verschieben."
        Html.span [
            prop.custom ("data-ds-demo", "category-picker-sheet-content-trigger")
            prop.children [ Button.secondary "Sheet einer Regel öffnen (Handy)" (fun () -> setRuleSheetOpen true) ]
        ]
        if ruleSheetOpen && rulePickerOpen then
            BottomSheet.view
                { IsOpen = true
                  OnClose = fun () -> setRulePickerOpen false
                  Title = CategoryPicker.sheetTitle []
                  Subtitle = None
                  Footer = None }
                [ CategoryPicker.sheetContent (pickerProps (fun () -> setRulePickerOpen false)) ]
        else
            BottomSheet.view
                { IsOpen = ruleSheetOpen
                  OnClose = fun () -> setRuleSheetOpen false
                  Title = "Regel bearbeiten"
                  Subtitle = None
                  Footer = None }
                [ Html.div [
                      prop.className "py-2"
                      prop.custom ("data-ds-demo", "category-picker-sheet-content")
                      prop.children [
                          Input.pickerField
                              "styleguide-rule-category"
                              "Kategorie"
                              (Some (nameOf current))
                              "Kategorie wählen"
                              None
                              rulePickerOpen
                              (fun () -> setRulePickerOpen true)
                      ]
                  ] ]
        CategoryPicker.selectionSheet
            selectionSheetOpen
            (Some "12 Buchungen · -340,20 €")
            { pickerProps (fun () -> setSelectionSheetOpen false) with Current = None }
        Html.div [
            prop.className "max-w-sm pt-4"
            prop.children [
                CategoryPicker.CategoryChangeCard.view [
                    { Label = "Alltag: Haushalt"; OldText = Some "412,10 €"; NewText = Some "494,00 €" }
                    { Label = "Wohnen: Möbel"; OldText = Some "120,00 €"; NewText = Some "38,10 €" }
                ]
            ]
        ]
    ]

/// Payee-Auswahl (ledger-fxt09): Suchfeld mit dem heutigen Payee, „„…“ übernehmen“ für eine neue
/// Eingabe, darunter die Payees nach Zahl der Buchungen. Ein Klick übernimmt sofort. Erfundene
/// Beispieldaten, Zustand lokal. Im Kassenbuch steht sie im Sheet (Handy) oder im Dialog (PC).
[<ReactComponent>]
let private PayeePickerDemo () =
    let chosen, setChosen = React.useState<string option> (Some "REWE SAGT DANKE 4711")
    let error, setError = React.useState<ErrorDisplay.FieldProblem option> None
    section "Payee-Auswahl" [
        note "Ein Auswahl-Dialog nach §7.9 für einen frei wählbaren Text: oben die Suche, vorbelegt mit dem heutigen Payee. Passt die Eingabe zu keinem vorhandenen Payee, steht „„Eingabe“ übernehmen“ als erste Zeile. Ein leerer oder zu langer Payee steht als Feldfehler unter dem Suchfeld. Hat die Buchung einen Payee, steht unter den Vorschlägen „Payee entfernen“ in ruhigem Text."
        Html.div [
            prop.custom ("data-ds-demo", "payee-picker")
            prop.className "max-w-sm"
            prop.children [
                PayeePicker.view
                    { Current = chosen
                      Suggestions = [ "Rewe", 42; "REWE SAGT DANKE 4711", 7; "Edeka Center", 18; "Bäckerei Krume", 25 ]
                      Loading = false
                      LoadError = None
                      FieldError = error
                      FocusSearch = false
                      Busy = false
                      OnPick =
                        fun payee ->
                            match Shared.Domain.normalizePayeeTarget payee with
                            | Ok trimmed ->
                                setError None
                                setChosen trimmed
                            | Error reason -> setError (Some (ErrorDisplay.FieldProblem.Refused reason))
                      OnSearchChanged = fun () -> setError None
                      OnClose = ignore }
            ]
        ]
        caption $"""Gewählt: {chosen |> Option.defaultValue "ohne Payee"}"""
    ]

/// Split-Editor (ledger-pafkp): Summe, Zeilen, Knopfzeile "Zeile hinzufügen" und "Barabhebung", Fußleisten und der
/// gemeinsame Ziel-Picker mit dem Abschnitt "Übertrag auf Konto" (design-system-bym4m). Erfundene Beispieldaten, Zustand lokal.
[<ReactComponent>]
let private SplitEditorDemo () =
    let amountA, setAmountA = React.useState "23,40"
    // Vorbelegt mit einem Tippfehler: die Zeile zeigt den Fehlerzustand, der Rest bleibt offen (gelb).
    let amountB, setAmountB = React.useState "12,5o"
    let targetPopoverOpen, setTargetPopoverOpen = React.useState false
    let targetSheetOpen, setTargetSheetOpen = React.useState false
    let chosenTarget, setChosenTarget = React.useState ""

    let total = 81.90m
    let parse (text: string) =
        match Types.parseAmountInput text with
        | Some v -> v
        | None -> 0m
    let rest = total - parse amountA - parse amountB
    let balanced = rest = 0m
    let text (value: decimal) = Money.formatAmountText false true value "EUR"

    let accounts : CategoryPicker.PickerAccount list =
        [ "Tagesgeld"; "Bargeld"; "Gemeinschaftskonto" ]
        |> List.mapi (fun i name ->
            { Id = LedgerAccountId (Guid.Parse ("00000000-0000-0000-0000-" + (string (3000 + i)).PadLeft(12, '0')))
              Name = name })

    let categories : YnabCategory list =
        [ "Möbel"; "Haushalt"; "Lebensmittel" ]
        |> List.mapi (fun i name ->
            { Id = YnabCategoryId (Guid.Parse ("00000000-0000-0000-0000-" + (string (3100 + i)).PadLeft(12, '0')))
              Name = name
              GroupName = "Alltag"
              Available = Some { Amount = 120m; Currency = "EUR" } })

    let refused : Feedback.Message =
        { Tone = Feedback.Tone.Error
          Action = "Aufteilung nicht gespeichert"
          Detail = Some "Die Buchung ist inzwischen gelöscht."
          Act = None }
    let unclear : Feedback.Message =
        { Tone = Feedback.Tone.Warning
          Action = "Ob die Aufteilung gespeichert ist, ist unklar:"
          Detail = Some "Interner Fehler im Server (Kennung 3f9a1c2e), Details stehen im Server-Log."
          Act = None }

    let targetProps (close: unit -> unit) : CategoryPicker.CategoryPickerProps =
        { Categories = categories
          Current = None
          Suggested = []
          Recent = []
          Accounts = accounts
          CurrentAccount = None
          AccountsLoad = CategoryPicker.PickerReady
          OfferWithout = true
          ToBeBudgeted = None
          StandLabel = None
          LoadState = CategoryPicker.PickerReady
          OnRetry = ignore
          OnSelect =
            fun choice ->
                match choice with
                | CategoryPicker.ChoseAccount id ->
                    accounts
                    |> List.tryFind (fun a -> a.Id = id)
                    |> Option.iter (CategoryPicker.accountLabel >> setChosenTarget)
                | CategoryPicker.ChoseCategory (Some id) ->
                    categories
                    |> List.tryFind (fun c -> c.Id = id)
                    |> Option.iter (fun c -> setChosenTarget c.Name)
                | CategoryPicker.ChoseCategory None -> setChosenTarget CategoryPicker.withoutCategoryLabel
                | CategoryPicker.ChoseToBeBudgeted -> ()
                close ()
          OnClose = close }

    let lineProps (index: int) (label: string) (chosen: bool) (amount: string) (setAmount: string -> unit) : SplitEditor.LineProps =
        { Index = index
          TargetLabel = label
          TargetChosen = chosen
          AmountText = amount
          AmountError =
            if Components.Ledger.SplitEditor.lineAmountInvalid amount then Some Components.Ledger.Capture.amountInvalidText else None
          Memo = ""
          Locked = false
          CanRemove = true
          OnPickTarget = fun () -> setTargetPopoverOpen (not targetPopoverOpen)
          OnAmount = setAmount
          OnMemo = ignore
          OnRest = fun () -> setAmount (Components.Ledger.SplitEditor.amountText (total - parse amountA - parse amountB + parse amount))
          OnRemove = ignore }

    section "27. Split-Editor (Buchung aufteilen)" [
        note "Der Editor im Buchungs-Detail (Ablauf 4): Gesamtbetrag und Rest über den Zeilen, je Zeile \
              Kategorie oder Übertrag-Ziel, Betrag mit Rest als Pille (pillWhen, hält den Fokus im Betragsfeld) und Memo. Der Rest ist neutral bei \
              0,00 €, gelb, solange noch etwas offen ist, und rot, wenn zu viel verteilt ist. Ein unlesbarer \
              Betrag zeigt rote Ziffern und aria-invalid. Zeile entfernen ist ein removeIcon, bei einer \
              einzigen Zeile gesperrt. Speichern ist erst bei Rest 0,00 € aktiv, Zeile hinzufügen \
              dann ausgegraut. Ein abgelehntes Speichern steht als Feedback.sheetLine über Speichern im Fuß, kein Toast. Beim Speichern sind Betrag und Memo ReadOnly, das Ziel per aria-disabled gesperrt, Speichern dreht (IsBusy) und hält den Fokus (KeepsFocus). Genau eine primäre Aktion (Speichern). Das Ziel einer Zeile wählt ein \
              einziger Picker: Kategorien und darunter der Abschnitt Übertrag auf Konto, die Suche läuft \
              über beides, das Präfix Konto: zeigt nur Konten. Am PC als Popover, am Handy ersetzt er den \
              Inhalt des Sheets (sheetContent, §7.15). ADR 0005, ADR 0006, ADR 0049."
        Html.div [
            prop.custom ("data-ds-demo", "split-editor")
            prop.className "max-w-md rounded-xl border border-border-subtle overflow-hidden"
            prop.children [
                SplitEditor.summary
                    { TotalText = text total
                      RestText = text rest
                      Rest =
                        if rest > 0m then SplitEditor.RestOpen
                        elif rest < 0m then SplitEditor.RestOver
                        else SplitEditor.RestBalanced }
                Html.div [
                    prop.className "relative"
                    prop.children [
                        SplitEditor.line (lineProps 0 "Wohnen: Möbel" true amountA setAmountA)
                        CategoryPicker.popoverInPanel targetPopoverOpen (targetProps (fun () -> setTargetPopoverOpen false))
                    ]
                ]
                SplitEditor.line (lineProps 1 "Kategorie oder Konto wählen" false amountB setAmountB)
                SplitEditor.lineActions (not balanced) ignore true ignore
                SplitEditor.footer None balanced false ignore ignore
            ]
        ]
        row [
            Html.span [
                prop.custom ("data-ds-demo", "split-target-picker-sheet-trigger")
                prop.children [ Button.secondary "Ziel-Picker als Sheet (Handy)" (fun () -> setTargetSheetOpen true) ]
            ]
            if chosenTarget <> "" then Badge.info chosenTarget
        ]
        CategoryPicker.sheet targetSheetOpen None (targetProps (fun () -> setTargetSheetOpen false))
        // design-system-bh4kx: der Editor beim Speichern. Die Zeile ist gesperrt (Betrag und Memo ReadOnly, Ziel und
        // „Rest“ per aria-disabled), „Speichern“ dreht (IsBusy).
        Html.div [
            prop.custom ("data-ds-demo", "split-editor-saving")
            prop.className "max-w-md rounded-xl border border-border-subtle overflow-hidden"
            prop.children [
                SplitEditor.line
                    { lineProps 0 "Wohnen: Möbel" true "23,40" ignore with
                        Memo = "Regal"
                        Locked = true }
                SplitEditor.footer None true true ignore ignore
            ]
        ]
        // design-system-bh4kx: ein gescheitertes Speichern als Feedback.sheetLine über „Speichern“, im Fuß des Panels (PC) eine
        // Ablehnung, im Fuß des Sheets ein unklarer Ausgang (ledger-y73w7).
        Html.div [
            prop.custom ("data-ds-demo", "split-editor-save-error")
            prop.className "max-w-md rounded-xl border border-border-subtle overflow-hidden"
            prop.children [
                SplitEditor.footer (Some refused) true false ignore ignore
            ]
        ]
        Html.div [
            prop.custom ("data-ds-demo", "split-editor-mobile-save")
            prop.className "max-w-sm"
            prop.children [
                SplitEditor.sheetFooter (Some unclear) balanced false ignore
            ]
        ]
    ]

/// Swipe-Demo: eine wischbare Listenzeile (mobile).
[<ReactComponent>]
let private SwipeDemo () =
    let swiped, setSwiped = React.useState false

    section "20. Swipe (wischbare Listenzeile, mobile)" [
        note "Wischbare Listenzeilen mit enthüllter Aktion (mobile). Der Swipe ist ein Accelerator — Buttons bleiben der accessible Pfad. styleguide.md §5/§7.1."
        // data-ds-card (s. cardSection) ist der Export-Marker für components-swipe.html.
        // Erfasst die Ruhelage (kein Drag): das Playwright-Skript simuliert keine
        // Touch-Geste, die enthüllte Aktion bleibt eine visuelle Doku-Lücke.
        Html.div [
            prop.custom ("data-ds-card", "components-swipe")
            prop.custom ("data-ds-card-name", "Swipe")
            prop.custom ("data-ds-card-subtitle", "Wischbare Listenzeile für mobile Ansichten")
            prop.custom ("data-ds-group", "Components")
            prop.children [
                Swipe.SwipeableRow {
                    ActionLabel = "Überspringen"
                    ActionIcon = None
                    ActionClass = "skip"
                    OnCommit = fun () -> setSwiped true
                    Children =
                        Html.div [
                            prop.className "tx-row flex items-center justify-between bg-surface-card border border-border-subtle rounded-lg p-4"
                            prop.children [
                                Html.div [
                                    prop.className "flex flex-col"
                                    prop.children [
                                        Html.span [ prop.className "text-sm font-semibold text-text-primary"; prop.text "REWE Markt" ]
                                        Html.span [ prop.className "text-xs text-text-muted"; prop.text "Nach links wischen zum Überspringen" ]
                                    ]
                                ]
                                Money.simple -42.90m "EUR"
                            ]
                        ]
                }
                // ledger-gwr9j: nach rechts mit Zeichen vor dem Label, wie „✓ Geprüft“ im Kassenbuch.
                Swipe.SwipeableRowRight {
                    ActionLabel = "Geprüft"
                    ActionIcon = Some (Icons.check Icons.XS Icons.Success)
                    ActionClass = "reviewed"
                    OnCommit = fun () -> setSwiped true
                    Children =
                        Html.div [
                            prop.className "tx-row mt-2 flex items-center justify-between bg-surface-card border border-border-subtle rounded-lg p-4"
                            prop.children [
                                Html.div [
                                    prop.className "flex flex-col"
                                    prop.children [
                                        Html.span [ prop.className "text-sm font-semibold text-text-primary"; prop.text "Stadtwerke" ]
                                        Html.span [ prop.className "text-xs text-text-muted"; prop.text "Nach rechts wischen zum Prüfen" ]
                                    ]
                                ]
                                Money.simple -84.20m "EUR"
                            ]
                        ]
                }
            ]
        ]
        if swiped then Badge.success "Gewischt (Demo)"
    ]

// ============================================
// Navigation
// ============================================

/// Navigation-Sektion (design-system-t82sg, design-system-k6kfw): Leiste unten am Handy und Seitenleiste ab
/// 1024 px als Vorschau ohne `fixed` (`Navigation.bottomBarPreview`, `railPreview`, `sidebarPreview`). Rein
/// präsentational, es gibt keine echte Navigation von hier aus.
let private navigationSection =
    let demoProps : Navigation.Props =
        { Current = Some Navigation.Ledger
          OnNavigate = ignore
          SettingsActive = false
          OnSettings = ignore
          UserName = Some "Roman"
          OnBrand = ignore
          // Zwei Gruppen (ledger-qj7tk, Navigation.sidebarGroupHead): „Budget“ ohne Summe im Kopf, „Vermögen“ mit Summe.
          Accounts =
            Navigation.SidebarAccountsShown
                { Budget =
                    [ { Key = "alle"; Label = "Alle im Budget"; Value = Navigation.AccountAmount (4300m, "EUR"); IsActive = false; Hint = None; OnClick = ignore }
                      { Key = "giro"; Label = "Girokonto"; Value = Navigation.AccountAmount (2418.07m, "EUR"); IsActive = true; Hint = Some "weicht ab"; OnClick = ignore }
                      { Key = "karte"; Label = "Kreditkarte"; Value = Navigation.AccountAmount (-312.40m, "EUR"); IsActive = false; Hint = None; OnClick = ignore }
                      { Key = "etf"; Label = "Geldmarkt-ETF"; Value = Navigation.AccountAmount (2194.33m, "EUR"); IsActive = false; Hint = Some "nicht zugeordnet"; OnClick = ignore } ]
                  Wealth =
                    Some (
                        Navigation.AccountAmount (18150.40m, "EUR"),
                        [ { Key = "depot"; Label = "Direkt-Depot"; Value = Navigation.AccountAmount (18150.40m, "EUR"); IsActive = false; Hint = Some "neues Papier"; OnClick = ignore } ]
                    ) }
          OverviewCount = 4
          HideBottomBar = false }
    section "21. Navigation" [
        note "Fünf Orte (Styleguide §7.4): Leiste unten am Handy, Rail links von 768 bis 1023 px, Seitenleiste mit Konten ab 1024 px. Einstellungen hinter dem Zahnrad. In der App fix positioniert; hier als Vorschau eingebettet."
        // data-ds-card (s. cardSection) ist der Export-Marker für components-navigation.html.
        Html.div [
            prop.custom ("data-ds-card", "components-navigation")
            prop.custom ("data-ds-card-name", "Navigation")
            prop.custom ("data-ds-card-subtitle", "Hauptnavigation der App")
            prop.custom ("data-ds-group", "Components")
            prop.className "space-y-4"
            prop.children [
                // design-system-x1abn: Buddys Kopf aus dem Master, als Kachel; die Marke mit Schriftzug steht in der Seitenleiste darunter.
                subTitle "Zeichen der Marke (Navigation.brandMark): Buddys Kopf in 24, 30 und 64 px"
                Html.div [
                    prop.className "flex items-end gap-6"
                    prop.children [
                        for size, label in [ Navigation.MarkSmall, "24 px"; Navigation.MarkSide, "30 px, Seitenleiste"; Navigation.MarkLarge, "64 px" ] do
                            Html.div [
                                prop.key label
                                prop.className "flex flex-col items-start gap-2"
                                prop.children [ Navigation.brandMark size BuddyFace.Green; caption label ]
                            ]
                    ]
                ]
                // design-system-de2yr: Buddys Gesicht zeigt den Budgetstatus des laufenden Monats.
                subTitle "Buddys Gesicht je Budgetstatus (BuddyFace.Face), in der Größe der Seitenleiste und in 64 px"
                Html.div [
                    prop.className "flex flex-wrap items-end gap-6"
                    prop.children [
                        for face, label in
                            [ BuddyFace.Green, "Grün: alles gedeckt"
                              BuddyFace.Yellow, "Gelb: Target offen oder überzogen, Geld reicht"
                              BuddyFace.Red, "Rot: Geld reicht nicht oder Zu verteilen im Minus" ] do
                            Html.div [
                                prop.key label
                                prop.className "flex flex-col items-start gap-2"
                                prop.children [
                                    Html.div [
                                        prop.className "flex items-end gap-2"
                                        prop.children [ Navigation.brandMark Navigation.MarkSide face; Navigation.brandMark Navigation.MarkLarge face ]
                                    ]
                                    caption label
                                ]
                            ]
                    ]
                ]
                note "Ändert sich der Status, kommt der Kopf kurz groß aus der echten Navigation (Leiste unten, Rail, Seitenleiste) und tauscht das Gesicht. Bei reduzierter Bewegung wechselt nur das Bild."
                note "Ruht der Mauszeiger 1 Sekunde auf Buddys Kopf in der echten Navigation oder hält der Finger 1 Sekunde auf „Übersicht“ in Leiste oder Rail, fliegt Buddy eine Runde (Navigation.buddyFlight), bei reduzierter Bewegung nicht. Regeln in styleguide.md §6."
                subTitle "Seitenleiste (ab 1024 px)"
                Navigation.sidebarPreview demoProps
                note "In Rail und Leiste unten steht an der Übersicht Buddys Kopf freigestellt, 36 px. Ob sie aktiv ist, zeigt in der Leiste nur die Beschriftung."
                subTitle "Rail (768 bis 1023 px)"
                Navigation.railPreview demoProps
                subTitle "Leiste unten (Handy)"
                Html.div [
                    prop.className "max-w-sm"
                    prop.children [ Navigation.bottomBarPreview demoProps ]
                ]
                subTitle "Kopf eines Orts"
                PageHeader.top
                    None
                    "Übersicht"
                    None
                    [ PageHeader.iconButton "Abrufen" Icons.fetch ignore
                      PageHeader.iconButton "Einstellungen" Icons.gear ignore ]
                subTitle "Kopf einer Unterseite"
                PageHeader.top (Some (PageHeader.backButton ignore)) "Targets prüfen" None []
                subTitle "Zurück mit Namen nach einem Sprung (backButtonNamed, über dem Kopf der Zielseite)"
                Html.div [
                    prop.className "flex items-center gap-4"
                    prop.children [
                        PageHeader.backButtonNamed "Budget" "Zurück zum Budget" ignore
                        PageHeader.backButtonNamed "Steckbriefe" "Zurück zu den Steckbriefen" ignore
                    ]
                ]
                // factsheets-zpdet: die echten Funktionen der Seite Steckbriefe (`inspectorRowView`, `JumpRow.detail`).
                subTitle "Zeile zum Steckbrief im Kategorie-Detail (JumpRow.inspector): einer mit Termin, mehrere, keiner, Platzhalter; links im Panel, rechts im Sheet (die Fläche wechselt mit der Breite)"
                let demoCategory = Guid.Parse "00000000-0000-0000-0000-000000002950"
                let inspectorRows =
                    [ Components.Factsheets.Types.OneFactsheet (Guid.Parse "00000000-0000-0000-0000-000000002951", "Lindwurm Versicherung", Some { Text = "kündigen bis 31.12."; Soon = true })
                      Components.Factsheets.Types.SeveralFactsheets "2 Steckbriefe: Wellenfunk Mobil, Funkfeld"
                      Components.Factsheets.Types.CreateFactsheet
                      Components.Factsheets.Types.RowLoading ]
                    |> List.map (fun row -> Components.Factsheets.View.inspectorRowView demoCategory row ignore)
                Html.div [
                    prop.className "grid gap-4 md:grid-cols-2"
                    prop.children [
                        Html.div [ prop.className $"{Tokens.Backgrounds.dark} {Tokens.Radius.sm} pt-4"; prop.children inspectorRows ]
                        Html.div [ prop.className $"{Tokens.Backgrounds.surface} {Tokens.Radius.sm} p-4"; prop.children inspectorRows ]
                    ]
                ]
                subTitle "Sprung-Zeilen unter den Feldern eines Steckbriefs (JumpRow.detail): links im Panel am PC, rechts im Sheet"
                Html.div [
                    prop.className "grid gap-4 md:grid-cols-2"
                    prop.children [
                        for wide in [ true; false ] do
                            Html.div [
                                prop.className $"flex flex-col {Tokens.Backgrounds.dark} {Tokens.Radius.sm} px-4"
                                prop.children [
                                    JumpRow.detail wide "styleguide-jump-budget" "Kategorie „Haftpflicht“ im Budget" ignore
                                    JumpRow.detail wide "styleguide-jump-entries" "Buchungen der Kategorie" ignore
                                ]
                            ]
                    ]
                ]
            ]
        ]
    ]

// ============================================
// 8. Voice / Muster-Hinweise
// ============================================

let private voiceSection =
    section "22. Voice & Muster" [
        note "Die UI spricht Deutsch, direkt, knapp, ohne Füllwörter. Beträge sprechen für sich (Vorzeichen + Farbe). \
              Empty States sagen, was als Nächstes zu tun ist. Ubiquitous Language der BCs (Import, Kategorie, Sync, Split, Transfer) \
              konsistent verwenden. Vollständige Regeln & ADR-Begründungen: standards/frontend/styleguide.md §7/§8 \
              (ADR 0004 Picker-statt-Freitext, ADR 0005 Visual-Viewport-Sheet + Click-Commit)."
    ]

// ============================================
// Filterleiste (ledger-j8xq4, design-system-bz0gn)
// ============================================

/// Tabs: gleich breite Segmente, der aktive im Akzent. Hält den gewählten Tab selbst, damit die Karte
/// ohne Msg-Fälle bedienbar ist.
[<ReactComponent>]
let private TabsDemo () =
    let active, setActive = React.useState "Geld"
    let tab label : Tabs.Tab =
        { Label = label; IsActive = (active = label); OnClick = fun () -> setActive label }
    section "23a. Tabs" [
        note "Bereiche einer Sache in fester Höhe, erster Nutzer ist der Inspektor der Budget-Seite. Auswahl und Tastatur-Fokus zeigt derselbe Akzent-Strich, ohne Ring und ohne Fläche: Pfeiltasten wählen sofort. styleguide.md §5."
        Html.div [
            prop.custom ("data-ds-card", "components-tabs")
            prop.custom ("data-ds-card-name", "Tabs")
            prop.custom ("data-ds-card-subtitle", "Gleich breite Segmente, aktiv im Akzent")
            prop.className "max-w-sm"
            prop.children [
                Tabs.bar "demo-tabs" "Beispiel" [ tab "Geld"; tab "Buchungen"; tab "Historie"; tab "Target" ]
            ]
        ]
    ]

/// Segmented und die Bausteine des Tabs Geld (budgeting-c5w2n). Hält den Modus selbst, wie `TabsDemo`.
[<ReactComponent>]
let private SegmentedDemo () =
    let active, setActive = React.useState "Zuweisen"
    let amount, setAmount = React.useState 20m
    let isOutflow, setIsOutflow = React.useState true
    let draft, setDraft = React.useState "12,50"
    let segment label =
        Segmented.segment label (active = label) (fun () -> setActive label)
    section "23b. Segmented, Schritte und Zeilen von und nach" [
        note "Umschalter mit aria-pressed, aktiv im Akzent. Schritte halten den Fokus im Feld daneben, Segmente mit KeepsFocus auch. Die wählbare Zeile ersetzt am Handy den Inhalt des Sheets (sheetContent), im Panel CategoryPicker.popoverInPanelRevealed. styleguide.md §5."
        Html.div [
            prop.custom ("data-ds-card", "components-segmented")
            prop.custom ("data-ds-card-name", "Segmented")
            prop.custom ("data-ds-card-subtitle", "Modi, Schritte, Zeilen von und nach")
            prop.className "flex flex-col gap-3 max-w-sm"
            prop.children [
                Segmented.view "demo-segmented" "Beispiel" [ segment "Zuweisen"; segment "Holen"; segment "Abgeben" ]
                Segmented.view
                    "demo-segmented-disabled"
                    "Beispiel gesperrt"
                    [ for label in [ "Monat"; "Woche"; "Jahr" ] do
                          { Segmented.segment label (label = "Monat") ignore with Disabled = true } ]
                caption "Gesperrt: disabled, gedämpft, kein Hover (Rhythmus im Tab Target, solange das Speichern läuft)"
                Segmented.viewColumns
                    "demo-segmented-columns"
                    "Schnellwahl"
                    [ for label in [ "Dieser Monat"; "Letzter Monat"; "Dieses Jahr"; "12 Monate" ] do
                          Segmented.segment label (label = "Dieser Monat") ignore ]
                caption "viewColumns: vier Optionen in zwei Reihen, wenn sie nebeneinander bei 320 px nicht sicher passen (Schnellwahl Zeitraum im Filter des Kassenbuchs)"
                Segmented.view
                    "demo-segmented-keeps-focus"
                    "Ausgabe oder Einnahme"
                    [ { Segmented.segment "Ausgabe" isOutflow (fun () -> setIsOutflow true) with KeepsFocus = true }
                      { Segmented.segment "Einnahme" (not isOutflow) (fun () -> setIsOutflow false) with KeepsFocus = true } ]
                Input.text
                    { Input.textInputDefaults with
                        Value = draft
                        OnChange = setDraft
                        Placeholder = "0,00"
                        Size = Input.Large
                        InputMode = Some "decimal"
                        AriaLabel = Some "Betrag im Beispiel"
                        ClassName = Some (Input.amountFieldClass true false) }
                caption "KeepsFocus: das Segment nimmt dem Betragsfeld den Fokus nicht (preventDefault auf mousedown), am Handy bleibt die Tastatur offen. Ausgabe oder Einnahme im Sheet Betrag und in Neue Buchung."
                Segmented.viewCompact
                    "demo-segmented-compact"
                    "Sortieren"
                    Segmented.Fit
                    [ Segmented.segment "nach Kategorie" true ignore; Segmented.segment "nächste Kündigung" false ignore ]
                Segmented.viewCompact
                    "demo-segmented-compact-fill"
                    "Art"
                    Segmented.Fill
                    [ for label in [ "Versicherung"; "Abo"; "Vertrag"; "frei" ] do
                          Segmented.segment label (label = "Versicherung") ignore ]
                caption "viewCompact: kompakte Leiste der Steckbriefe, am PC 32 px und normal, am Handy 48 px. Fit mit Trennlinie und 13 px für „Sortieren“ neben den Chips, Fill ohne Trennlinie und mit 12 px für Art, Zustand und Fristeinheit im Formular."
                Html.div [
                    prop.className "grid grid-cols-6 gap-1"
                    prop.children [
                        for label, delta in [ "-50", -50m; "-20", -20m; "-10", -10m; "+10", 10m; "+20", 20m; "+50", 50m ] do
                            Button.amountStep "demo-step" label label (fun () -> setAmount (amount + delta))
                    ]
                ]
                Money.afterAmount amount "EUR"
                Button.sideRow "demo-side" "von: Kategorie wählen" false ignore [
                    Html.span [ prop.text "von Kleidung" ]
                    Money.available 30m "EUR"
                ]
                Button.sideRowFixed "demo-side-fixed" [
                    Html.span [ prop.text "nach Urlaub" ]
                    Money.available -10m "EUR"
                ]
            ]
        ]
    ]

/// ChipBar: aktive und inaktive Chips, mit und ohne "×".
let private chipBarSection =
    section "23. ChipBar" [
        note "Filterleiste des Kassenbuchs: jeder Chip ist ein Rahmen mit zwei Knöpfen \
              (Auswahl öffnen, Filter entfernen mit ×). Aktive Chips im Akzent, inaktive \
              gedämpft. Der Tastatur-Fokus liegt als Ring direkt auf dem Rand der Pille, \
              am aktiven Chip als eine dickere Akzent-Linie. ADR 0043, styleguide.md §5 und §7.3."
        Html.div [
            prop.custom ("data-ds-card", "components-chipbar")
            prop.custom ("data-ds-card-name", "ChipBar")
            prop.custom ("data-ds-card-subtitle", "Filter-Chips mit Entfernen-Knopf")
            prop.custom ("data-ds-group", "Components")
            prop.children [
                ChipBar.bar None [
                    ChipBar.chip { Label = "Konto: Girokonto"; IsActive = true; OnClick = ignore; OnRemove = Some ignore }
                    ChipBar.chip { Label = "Kategorie (2)"; IsActive = true; OnClick = ignore; OnRemove = Some ignore }
                    ChipBar.chip { Label = "Zeitraum"; IsActive = false; OnClick = ignore; OnRemove = Some ignore }
                    ChipBar.chip { Label = "Zu prüfen"; IsActive = true; OnClick = ignore; OnRemove = None }
                    ChipBar.chip { Label = "Ohne Kategorie"; IsActive = false; OnClick = ignore; OnRemove = None }
                ]
                // chipWith (ledger-cnaz3): Filterleiste am PC mit Zahl hinter dem Umschalter und Pfeil am Chip
                // „Kategorie“, „Filter löschen“ als Chip und die Suche rechtsbündig (Prototyp Version 17).
                ChipBar.bar None [
                    ChipBar.chipWith None None (Some 4) false { Label = "Zu prüfen"; IsActive = true; OnClick = ignore; OnRemove = None }
                    ChipBar.chipWith None None (Some 2) false { Label = "An dich"; IsActive = false; OnClick = ignore; OnRemove = None }
                    ChipBar.chipWith None None (Some 1) false { Label = "Ohne Kategorie"; IsActive = false; OnClick = ignore; OnRemove = None }
                    ChipBar.chipWith None None None true { Label = "Kategorie"; IsActive = false; OnClick = ignore; OnRemove = Some ignore }
                    ChipBar.chipWith None None None true { Label = "Kategorie: Strom"; IsActive = true; OnClick = ignore; OnRemove = Some ignore }
                    ChipBar.chip { Label = "Filter löschen"; IsActive = false; OnClick = ignore; OnRemove = None }
                    Input.searchFieldCompact "styleguide-search-compact" "Buchungen durchsuchen" "Suchen…" "" ignore
                ]
                // chipCompact (factsheets-rxszj): Filter nach Art der Seite Steckbriefe, eine Zeile ohne Umbruch.
                ChipBar.compactRow
                    "styleguide-chips-compact"
                    [ ChipBar.chipCompact (Some 8) { Label = "Alle"; IsActive = true; OnClick = ignore; OnRemove = None }
                      ChipBar.chipCompact (Some 1) { Label = "Versicherung"; IsActive = false; OnClick = ignore; OnRemove = None }
                      ChipBar.chipCompact (Some 4) { Label = "sonstiger Vertrag"; IsActive = false; OnClick = ignore; OnRemove = None } ]
            ]
        ]
    ]

/// Report (budgeting-jjy6p): Kopf mit Pfeilen und Menüknöpfen, Zeitraum- und Kategorienauswahl, die Tabelle mit
/// Abschnitt, Gruppe, Zeilen, Summe und Netto, laufendem Monat und Ausreißer.
[<ReactComponent>]
let private ReportDemo () =
    let groupOpen, setGroupOpen = React.useState true
    let chosen, setChosen = React.useState 1
    let foodOn, setFoodOn = React.useState true
    let cell text tone : Report.Cell = { Text = text; Tone = tone }
    let demoRow (key: string) (label: string) (kind: Report.RowKind) (cells: Report.Cell list) : Report.Row =
        { Key = key; Label = label; Kind = kind; Cells = cells; Open = None; CellActions = [] }
    let columns : Report.Column list =
        [ { Key = "okt"; Label = "Okt 2026"; Note = None; Running = false; Divider = false; Title = None }
          { Key = "nov"; Label = "Nov 2026"; Note = None; Running = false; Divider = false; Title = None }
          { Key = "dez"; Label = "Dez"; Note = Some "· läuft"; Running = true; Divider = false; Title = None }
          { Key = "avg"; Label = "Ø 2 Mon."; Note = None; Running = false; Divider = true; Title = Some "Durchschnitt über Okt bis Nov" }
          { Key = "sum"; Label = "Summe"; Note = None; Running = false; Divider = false; Title = None } ]
    let demoItems : Report.Row list =
        [ demoRow "a" "Essen auswärts" (Report.Item 2) [ cell "98,00" Report.Plain; cell "312,40" Report.Outlier; cell "31,00" Report.Soft; cell "205,20" Report.Soft; cell "441,40" Report.Plain ]
          demoRow "b" "Gesundheit" (Report.Item 2) [ cell "0,00" Report.Muted; cell "−120,00" Report.Soft; cell "0,00" Report.Muted; cell "−60,00" Report.Soft; cell "−120,00" Report.Soft ] ]
    let rows : Report.Row list =
        [ demoRow "i" "Einnahmen" (Report.Section (false, ignore)) [ cell "5.105,00" Report.Plain; cell "5.105,00" Report.Plain; cell "255,00" Report.Soft; cell "5.105,00" Report.Plain; cell "10.465,00" Report.Plain ]
          demoRow "s" "Ausgaben" (Report.Section (true, ignore)) []
          demoRow "g" "Alltag" (Report.Group (groupOpen, fun () -> setGroupOpen (not groupOpen))) [ cell "98,00" Report.Plain; cell "312,40" Report.Plain; cell "31,00" Report.Soft; cell "205,20" Report.Plain; cell "441,40" Report.Plain ]
          if groupOpen then
              yield! demoItems
          demoRow "e" "Summe Ausgaben" Report.Total [ cell "2.250,89" Report.Plain; cell "2.465,69" Report.Plain; cell "1.590,49" Report.Soft; cell "2.358,29" Report.Plain; cell "6.307,07" Report.Plain ]
          demoRow "t" "Netto" (Report.Total) [ cell "+2.854,11" Report.Gain; cell "+2.639,31" Report.Gain; cell "−1.335,49" Report.Loss; cell "+2.746,71" Report.Gain; cell "+4.158,00" Report.Gain ] ]
    // Am Handy: Ø zuerst, dann die Monate neueste zuerst, am Ende die Summe (Skizze Board C).
    let narrowColumns : Report.Column list =
        [ { Key = "avg"; Label = "Ø 2 Mon."; Note = None; Running = false; Divider = false; Title = Some "Durchschnitt über Okt bis Nov" }
          { Key = "dez"; Label = "Dez"; Note = Some "· läuft"; Running = true; Divider = false; Title = None }
          { Key = "nov"; Label = "Nov 2026"; Note = None; Running = false; Divider = false; Title = None }
          { Key = "okt"; Label = "Okt 2026"; Note = None; Running = false; Divider = false; Title = None }
          { Key = "sum"; Label = "Summe"; Note = None; Running = false; Divider = false; Title = None } ]
    let reorder (cells: Report.Cell list) =
        match cells with
        | [ okt; nov; dez; avg; sum ] -> [ avg; dez; nov; okt; sum ]
        | other -> other
    let narrowRows = rows |> List.map (fun r -> { r with Cells = reorder r.Cells })
    section "28. Report" [
        note "Bausteine eines Reports (Einnahmen und Ausgaben): Pfeile ‹ › neben dem Zeitraum (› gesperrt: Rand und Fläche \
              bleiben, der Pfeil gedämpft), Menüknöpfe mit Pfeil, die Auswahl des Zeitraums mit „Von“ und „Bis“, die \
              Auswahl der Kategorien (wirkt sofort) und die Tabelle: zugeklappter Abschnitt mit Summe, Gruppe, \
              Summenzeile, Netto. Am PC Kopf und erste Spalte fest, am Handy (schmaler Rahmen) die erste Spalte fest mit \
              Schatten, Ø zuerst, die Monate neueste zuerst. Gelb heißt ansehen (Ausreißer), Rot nur im Netto. Darunter die \
              Buchungen zu einem Betrag: Kopf, Betrag mit Satz zum Ø, Buchungen und der Weg ins Kassenbuch (Panel am PC), \
              Kacheln und Balken je Monat (Sheet am Handy)."
        Html.div [
            prop.custom ("data-ds-card", "components-report")
            prop.custom ("data-ds-card-name", "Report")
            prop.custom ("data-ds-card-subtitle", "Kopf mit Zeitraum, Kategorien und Schalter für alle Gruppen, Auswahl, Tabelle mit Abschnitten und Gruppen")
            prop.custom ("data-ds-group", "Components")
            prop.className "flex flex-col gap-4"
            prop.children [
                Html.div [
                    prop.className "flex flex-wrap items-center gap-2"
                    prop.children [
                        Report.stepButton "demo-earlier" "Früherer Zeitraum" Report.Earlier false ignore
                        Report.menuButton "demo-period" "Letzte 6 Monate" (Some "Jul – Dez 2026") false false ignore
                        Report.stepButton "demo-later" "Späterer Zeitraum" Report.Later true ignore
                        Report.menuButton "demo-categories" "Alle Kategorien" None false false ignore
                        Button.quietToggle "demo-groups-toggle" "Alle Gruppen aufklappen" ignore
                    ]
                ]
                Html.div [
                    prop.className "grid gap-4 md:grid-cols-2"
                    prop.children [
                        Html.div [
                            prop.className "flex flex-col gap-3"
                            prop.children [
                                Report.periodOptions [
                                    for i, (label, hint) in List.indexed [ "Letzte 3 Monate", "Okt – Dez"; "Letzte 6 Monate", "Jul – Dez"; "Alles", "ab Jan 2021" ] do
                                        Report.periodOption "demo-period-option" label hint (chosen = i) (fun () -> setChosen i)
                                ]
                                Html.div [
                                    prop.className "flex gap-2"
                                    prop.children [
                                        Report.monthSelect "demo-period-from" "Von" "2026-07-01" [ "2026-07-01", "Jul 2026"; "2026-08-01", "Aug 2026" ] ignore
                                        Report.monthSelect "demo-period-to" "Bis" "2026-12-01" [ "2026-11-01", "Nov 2026"; "2026-12-01", "Dez 2026" ] ignore
                                    ]
                                ]
                            ]
                        ]
                        Report.categoryFilter
                            ""
                            ignore
                            (if foodOn then "2 von 2" else "1 von 2")
                            (fun () -> setFoodOn true)
                            (fun () -> setFoodOn false)
                            [ Report.GroupChoice ("g", "Alltag", (if foodOn then MultiSelect.Checked else MultiSelect.Partial), (if foodOn then "2" else "1 von 2"), fun () -> setFoodOn (not foodOn))
                              Report.CategoryChoice ("a", "Lebensmittel", foodOn, fun () -> setFoodOn (not foodOn))
                              Report.CategoryChoice ("b", "Drogerie", true, ignore) ]
                    ]
                ]
                Html.div [
                    prop.className "flex max-w-[420px] items-center gap-2"
                    prop.children [
                        Report.menuButtonFluid "demo-period-fluid" "Letzte 12 Monate" "Letzte 12 Monate" "Jan – Dez 2026" false ignore
                        Button.inlineAccentLink "demo-inline-link" "Heute zeigen" true ignore
                    ]
                ]
                Html.div [
                    prop.className "grid max-w-[340px] grid-cols-2 gap-2.5"
                    prop.children [
                        Report.legendTile
                            { TestId = "demo-legend-budget"
                              Label = "Im Budget"
                              Swatch = Report.BudgetSwatch
                              Value = "52.297,57 €"
                              IsNegative = false
                              Change = Some (4073.45m, "+4.073,45 €")
                              Since = "seit Ende Jan" }
                        Report.legendTile
                            { TestId = "demo-legend-outside"
                              Label = "Außerhalb"
                              Swatch = Report.OutsideSwatch
                              Value = "–"
                              IsNegative = false
                              Change = None
                              Since = "noch kein Bestand" }
                    ]
                ]
                Report.table "demo-report-table" Report.Wide "Kategorie" columns rows
                // Die Handy-Tabelle in einem schmalen Rahmen: die erste Spalte steht fest mit Schatten, die übrigen wischen.
                Html.div [
                    prop.className "max-w-[412px] overflow-hidden rounded-xl border border-border-subtle px-4"
                    prop.children [ Report.table "demo-report-table-narrow" Report.Narrow "Kategorie" narrowColumns narrowRows ]
                ]
                // Buchungen zu einem Betrag (budgeting-rp097): links der Inhalt des Panels am PC, rechts der des Sheets am
                // Handy.
                let entries : Report.DrillEntryLine list =
                    // Die dritte Zeile ist eine Erstattung: im Vorzeichen des Reports ein Minus, als Buchung ein Eingang und
                    // deshalb grün (ledger-gssdy).
                    [ for key, date, payee, amount, tone in
                          [ "1", "29.11.", "Pizzeria Roma", "78,20 €", Money.Outgoing
                            "2", "22.11.", "Sushi Bar", "64,30 €", Money.Outgoing
                            "3", "03.11.", "Trattoria Sole", "-12,00 €", Money.Incoming ] ->
                          { Key = key; Date = date; Payee = payee; Amount = amount; Tone = tone; Label = $"{payee}, {amount}"; OnClick = ignore } ]
                let month key label running amount width outlier selected : Report.MonthLine =
                    { Key = key; Month = label; Running = running; Amount = amount; Width = width; Outlier = outlier; Selected = selected; Label = label; OnClick = ignore }
                Html.div [
                    prop.className "grid gap-4 md:grid-cols-2"
                    prop.children [
                        Html.div [
                            prop.className "flex flex-col gap-3.5 rounded-xl border border-border-subtle bg-surface-card p-5"
                            prop.children [
                                Report.drillHead "Alltag · November 2026" "Essen auswärts" ignore
                                Report.drillAmount "312,40 €" (Some ("171,78 € über Ø 140,62 €", true))
                                Report.drillEntries entries
                                Report.ledgerLink "report-drill-ledger" "Im Kassenbuch zeigen →" ignore
                            ]
                        ]
                        Html.div [
                            prop.className "flex max-w-[412px] flex-col gap-3 overflow-hidden rounded-xl border border-border-subtle bg-surface-elevated px-5 py-4"
                            prop.children [
                                Report.figureTiles [ "Ø 5 volle Monate", "140,62 €"; "Summe Jul – Dez", "734,10 €" ]
                                Report.monthLines [
                                    month "nov" "Nov" false "312,40" 100.0 true true
                                    month "okt" "Okt" false "98,00" 31.0 false false
                                    month "dez" "Dez · läuft" true "31,00" 10.0 false false
                                ]
                                Report.monthEntriesHead "November · 6 Buchungen" (Some ("171,78 € über Ø", true))
                                Report.drillEntries entries
                                Report.ledgerLink "report-drill-ledger" "Alle 6 im Kassenbuch zeigen →" ignore
                            ]
                        ]
                    ]
                ]
                // Ausgabenentwicklung (budgeting-s0shb): Kacheln neben der Summe, Kopf und Differenz in Gelb (mehr) und Grün
                // (weniger), eine einzelne Buchung und der Sprung ins Kassenbuch in einer Klassenliste für Sheet und Panel.
                Report.figureTilesBeside "demo-trend-tiles" [
                    "Davor", "Davor · Dez 2024 – Nov 2025", "21.564,46 €"
                    "Jetzt", "Jetzt · Dez 2025 – Nov 2026", "24.062,70 €"
                ]
                Html.div [
                    prop.className "flex max-w-[412px] flex-col gap-3.5 rounded-xl border border-border-subtle bg-surface-app p-5"
                    prop.children [
                        Report.trendHead "Wohnen" "Haushaltsgeräte" ignore
                        Report.trendAmount "demo-trend-more" Report.SpentMore "+748,16 €" "mehr als davor"
                        Report.trendAmount "demo-trend-less" Report.SpentLess "-492,22 €" "weniger als davor"
                        Report.drillEntry
                            "demo-trend-entry"
                            { Key = "1"
                              Date = "14.06."
                              Payee = "Elektro Beispiel"
                              Amount = "649,00 €"
                              Tone = Money.Outgoing
                              Label = "Elektro Beispiel, 649,00 €"
                              OnClick = ignore }
                        Report.ledgerLink "demo-trend-ledger" "Dez 2025 – Nov 2026 im Kassenbuch zeigen →" ignore
                    ]
                ]
                Card.emptyStatePlain "demo-trend-empty" "Noch nichts zu vergleichen" "Buchungen gibt es erst ab Jan 2026, für Dez 2024 – Nov 2025 keine."
            ]
        ]
    ]

/// FilterPopover: ein Chip mit offenem Popover, Platzhalter-Inhalt.
[<ReactComponent>]
let private FilterPopoverDemo () =
    let isOpen, setOpen = React.useState true

    section "24. FilterPopover" [
        note "PC-Popover unter seinem Chip (am Handy hängt stattdessen ein BottomSheet, ADR 0043). \
              Klick außerhalb und Esc schließen es im Kassenbuch, ohne zu filtern. In dieser Demo \
              bleibt es offen (sonst würde der Export es beim Einsammeln der anderen Karten \
              schließen), der Chip schaltet es um."
        Html.div [
            prop.custom ("data-ds-card", "components-filterpopover")
            prop.custom ("data-ds-card-name", "FilterPopover")
            prop.custom ("data-ds-card-subtitle", "Popover unter einem Filter-Chip, schließt per Esc oder Klick außerhalb")
            prop.custom ("data-ds-group", "Components")
            // Das Popover ist absolut positioniert und zählt nicht zur Höhe des Wrappers.
            prop.className "min-h-[14rem]"
            prop.children [
                ChipBar.bar None [
                    ChipBar.chipWithPopover
                        (ChipBar.chip {
                            Label = "Zeitraum"
                            IsActive = isOpen
                            OnClick = fun () -> setOpen (not isOpen)
                            OnRemove = None })
                        (FilterPopover.view
                            { IsOpen = isOpen; OnClose = ignore; WidthClassName = FilterPopover.categoryWidthClass }
                            [
                                Html.p [
                                    prop.className "text-sm text-text-secondary"
                                    prop.text "Platzhalter-Inhalt des Popovers."
                                ]
                            ])
                ]
            ]
        ]
    ]

/// FilterPopover als kleines Aktionsmenü: `menuItem` im Popover (kommt aus dem Zellmenü
/// "Nach X filtern", ledger-rfq5p; das Kassenbuch nutzt es seit ADR 0053 nicht mehr).
[<ReactComponent>]
let private FilterPopoverMenuDemo () =
    let isOpen, setOpen = React.useState true

    Html.div [
        prop.custom ("data-ds-card", "components-filterpopover-menuitem")
        prop.custom ("data-ds-card-name", "FilterPopover menuItem")
        prop.custom ("data-ds-card-subtitle", "Kleines Aktionsmenü: eine volle Zeile je Eintrag, role=menuitem, auf eine Zeile gekürzt")
        prop.custom ("data-ds-group", "Components")
        prop.className "min-h-[10rem]"
        prop.children [
            Html.div [
                prop.className "relative inline-block"
                prop.children [
                    Html.button [
                        prop.type'.button
                        prop.className "text-left text-text-primary hover:brightness-125 cursor-pointer"
                        prop.custom ("aria-haspopup", "menu")
                        prop.custom ("aria-expanded", (if isOpen then "true" else "false"))
                        prop.text "REWE Mitte"
                        prop.onClick (fun _ -> setOpen (not isOpen))
                    ]
                    FilterPopover.view
                        { IsOpen = isOpen; OnClose = ignore; WidthClassName = FilterPopover.menuWidthClass }
                        [
                            FilterPopover.menuItem "Nach REWE Mitte filtern" ignore
                            FilterPopover.menuItem "Nach Alltag: Lebensmittel mit einem sehr langen Namen filtern" ignore
                        ]
                ]
            ]
        ]
    ]

/// Ein Angebot mit „Angebot ausblenden“ (`Feedback.Offer`), für Detail und ReviewCard.
let private demoOffer (tone: Feedback.Tone) (text: string) (accept: string option) (running: bool) : Feedback.Offer =
    { Tone = tone
      Text = text
      Accept = accept |> Option.map (fun label -> { Label = label; OnClick = ignore })
      Running = running
      DismissLabel = "Angebot ausblenden"
      OnDismiss = ignore }

/// Buchungs-Detail (ledger-q1hw2, ADR 0053, geordnet nach Prototyp Version 17 in ledger-zfj78): die Bausteine des
/// Panels und des Sheets im Kassenbuch. Prüf-Knopf und Historie haben lokalen Zustand.
[<ReactComponent>]
let private DetailDemo () =
    let reviewed, setReviewed = React.useState false
    let historyOpen, setHistoryOpen = React.useState true

    let card (id: string) (name: string) (subtitle: string) (children: ReactElement list) =
        Html.div [
            prop.custom ("data-ds-card", id)
            prop.custom ("data-ds-card-name", name)
            prop.custom ("data-ds-card-subtitle", subtitle)
            prop.custom ("data-ds-group", "Components")
            prop.className "mb-6 overflow-hidden rounded-xl border border-border-subtle"
            prop.children children
        ]

    section "25. Buchungs-Detail" [
        note "Das Detail einer Buchung: Seitenpanel (30 % der Fensterbreite, 380 bis 520 px) am PC, BottomSheet am Handy und in der \
              Kompaktliste. Kopf mit Payee, Betrag mit Prüfstand, Hinweisleiste mit Grund (im Kassenbuch ohne Aktion), \
              Prüf-Knopf, Feldzeilen mit „alle zeigen“, offene Frage, Knopfzeile Aufteilen und Fragen, aufklappbare Historie nach \
              §7.11, Herkunft. Farbe nur für Hinweis und Prüfstand (ADR 0049, ADR 0053, Prototyp Version 17)."

        card "components-detail-notice" "Detail: Hinweisleiste" "Neutral ohne Aktion, Gelb ohne Aktion, Rot ohne Aktion, Gelb mit Aktion" [
            Detail.notice
                { Tone = Detail.NoticeNeutral
                  Badge = removalWordAtStart RemovedDeleted
                  Reason = "Gelöscht am 11.09.2026 08:20. Zählt nicht zum Kontostand."
                  Action = None }
            // Gelb ohne Aktion: die wartende Buchung (ADR 0093) und ein Befehl im Kassenbuch, dessen Ausgang unklar ist.
            Detail.notice
                { Tone = Detail.NoticeYellow
                  Badge = Components.Ledger.View.possibleDuplicateNoticeBadge
                  Reason = Components.Ledger.View.possibleDuplicateNoticeReason
                  Action = None }
            Detail.notice
                { Tone = Detail.NoticeYellow
                  Badge = Components.Ledger.Types.unclearHintTitle
                  Reason = "Ob die Kategorie geändert ist, ist unklar: keine Verbindung zum Server."
                  Action = None }
            // Rot ohne Aktion: ein abgelehnter Befehl im Kassenbuch (ledger-y73w7).
            Detail.notice
                { Tone = Detail.NoticeRed
                  Badge = "Kategorie nicht geändert"
                  Reason = "Unbekannte Kategorie"
                  Action = None }
            // Gelb mit Aktion: braucht dich, etwa die Regeln, wenn die Liste nicht neu gelesen ist (ADR 0087).
            Detail.notice
                { Tone = Detail.NoticeYellow
                  Badge = Components.Rules.View.staleLoadBadge
                  Reason = Components.Rules.View.staleLoadReason "Zeitüberschreitung"
                  Action = Some { Label = "Neu laden"; Busy = false; Disabled = false; OnClick = ignore } }
        ]

        card "components-detail-external-links" "Detail: Bestell-Link" "„Bestellung bei Amazon“ mit Nummer darunter und „öffnen“, ein anderer Link mit seiner Beschriftung; öffnen in neuem Tab" [
            Detail.externalLinkRow "Bestellung bei Amazon" (Some "304-1234567-7654321") "https://www.amazon.de/gp/your-account/order-details?ie=UTF8&orderID=304-1234567-7654321"
            Detail.externalLinkRow "PayPal Activity" None "https://www.paypal.com/activities"
        ]
        card "components-detail-head" "Detail: Kopf, Betrag mit Prüfstand, Prüf-Knopf" "Payee als Titel mit „<Tag> · <Konto>“, Kopf eines Formulars („Neue Buchung“), Kopf eines Panels, das am Handy ein Sheet ist („Minus ausgleichen“), Betrag mit „zu prüfen“ oder „geprüft“, „Geprüft“ als Hauptaktion bzw. „Als ungeprüft markieren“ neutral" [
            Detail.titleHead "REWE Mitte" false "Gestern · Girokonto" (Some ignore)
            Detail.titleHead "ohne Payee" true "10.09.2026 · Girokonto" (Some ignore)
            // Kopf mit eigener Unterzeile (ledger-qj7tk, Detail einer Position): WKN und ISIN in Mono.
            Detail.titleHeadWith
                "Welt-ETF Beispiel (Acc)"
                false
                [ Html.text "WKN "
                  Html.span [ prop.className Tokens.Fonts.mono; prop.text "XX0A1B" ]
                  Html.text " · ISIN "
                  Html.span [ prop.className Tokens.Fonts.mono; prop.text "XX0000A1B014" ] ]
                None
            // Kopf eines Formulars im Panel („Neue Buchung“, ledger-zf6zg): ohne Unterzeile, Schließen mit eigenem Namen.
            Detail.formHead "Neue Buchung" "Formular schließen" false ignore
            // Kopf eines Panels, das am Handy ein Sheet ist (Minus ausgleichen, budgeting-q8m4z): wie der Kopf von BottomSheet.
            Detail.sheetHead "Minus ausgleichen" (Some "Geld aus Kategorien nach „Zu verteilen“ zurücknehmen") "Schließen" "styleguide-sheet-head-close" false ignore
            // Ohne Unterzeile, Schließen gesperrt, solange das Formular speichert (Kategorien, Targets prüfen, budgeting-wnkgj).
            Detail.sheetHead "Kategorie bearbeiten" None "Schließen" "styleguide-sheet-head-closing" true ignore
            // Rückweg oben im Panel (design-system-y63wj): zurück zur Monatsübersicht im Budget und zur Übersicht im Kassenbuch.
            Detail.backRow "Dezember 2026" "Panel schließen" ignore
            Detail.backRow "Übersicht" "Panel schließen" ignore
            // Leiser Rückweg im Panel der Steckbriefe (factsheets-rxszj): Textknopf ohne Rand in text-secondary.
            Detail.quietBackRow "Übersicht" "Panel schließen" ignore
            // Kopf des Formulars im Panel der Steckbriefe (factsheets-rxszj): Display-Schrift 17 px, Schließen 36 px.
            Detail.panelFormHead "Steckbrief bearbeiten" "Formular schließen" false ignore
            Detail.panelFormHead "Neuer Steckbrief" "Formular schließen" true ignore
            // Knöpfe im Fuß des Panels der Steckbriefe (factsheets-rxszj): 38 px, Radius 8 px, ohne Glow; „Löschen“ als
            // Textknopf in error, die Handy-Form 48 px; beschäftigt mit Spinner.
            Html.div [
                prop.className "flex flex-wrap items-center gap-2 px-4"
                prop.children [
                    Detail.panelButton Detail.PanelLead "Speichern" false false ignore
                    Detail.panelButton Detail.PanelPlain "Abbrechen" false false ignore
                    Detail.panelButton Detail.PageHeadLead "+ Steckbrief" false false ignore
                    Detail.panelButton Detail.PanelDanger "Löschen" false false ignore
                    Detail.panelButton Detail.PanelLead "Speichern" true false ignore
                    Detail.panelButton Detail.PanelDanger "Löschen" true false ignore
                ]
            ]
            Html.div [
                prop.className "flex px-4"
                prop.children [ Detail.panelButton Detail.SheetDanger "Steckbrief löschen" false false ignore ]
            ]
            Detail.amountRow (Detail.amountButton -48.12m "EUR" "Betrag bearbeiten" None (Some ignore)) (Detail.reviewStatus (not reviewed))
            Detail.reviewButton
                (if reviewed then "Als ungeprüft markieren" else "Geprüft")
                (not reviewed)
                false
                (fun () -> setReviewed (not reviewed))
            Detail.reviewButton "Geprüft" true true ignore
            // Rahmenknopf, solange eine Frage an dich offen ist (ledger-xh9mz).
            Detail.reviewButton "Geprüft" false false ignore
        ]
        card "components-detail-fields" "Detail: Felder mit „alle zeigen“" "Kategorie mit Pfeil, gesperrt und ohne Klick, Payee neben einer offenen Eingabe (Grund im Tooltip), Split-Karte, Angebot, Memo als Block, Payee mit „alle zeigen“ und Pfeil, gesperrte Zeilen" [
            // Kategorie: „alle zeigen“ setzt den Filter, der Pfeil öffnet den Picker (ledger-sfab0, ledger-zfj78).
            Detail.fieldRowWith
                (Some ignore)
                "styleguide-detail-category"
                "Kategorie"
                (Detail.valueText Tokens.Colors.textPrimary "Alltag: Lebensmittel")
                (Some (
                    React.Fragment [
                        Detail.showAllLink "Nur Buchungen in Alltag: Lebensmittel zeigen" ignore
                        Detail.pickerArrow "Kategorie ändern" false None ignore
                    ]
                ))
            Detail.fieldRowWith
                (Some ignore)
                "styleguide-detail-category-missing"
                "Kategorie"
                (Detail.valueText Tokens.Colors.attention "ohne Kategorie")
                (Some (Detail.pickerArrow "Kategorie ändern" false None ignore))
            Detail.fieldRow
                "styleguide-detail-category-locked"
                "Kategorie"
                (Detail.valueText Tokens.Colors.textMuted "Keine Kategorie")
                (Some (Detail.pickerArrow "Kategorie ändern" false (Some (removedLockReason RemovedDiscarded "die Kategorie lässt sich nicht ändern")) ignore))
            Detail.fieldRow
                "styleguide-detail-category-split"
                "Kategorie"
                (Detail.valueText Tokens.Colors.textPrimary "Aufgeteilt")
                (Some (Detail.pickerArrow "Kategorie ändern" false (Some "Aufgeteilt, die Kategorie steht je Zeile") ignore))
            // Neben einer offenen Eingabe (ledger-t5qsd): Wert und Pfeil gedämpft, „alle zeigen“ bleibt, der Grund im `title`.
            Detail.fieldRowHeld
                (Some "Erst das Memo speichern oder abbrechen")
                None
                "styleguide-detail-payee-held"
                "Payee"
                (Detail.valueText Tokens.Colors.textMuted "REWE Mitte")
                (Some (
                    React.Fragment [
                        Detail.showAllLink "Buchungen von REWE Mitte zeigen" ignore
                        Detail.forwardArrow "styleguide-detail-payee-held-arrow" "Payee ändern" (Some "Erst das Memo speichern oder abbrechen") ignore
                    ]
                ))
            // Ohne Klick und Pfeil (ledger-hhgab): auf einem Konto außerhalb des Budgets gibt es nichts zu wählen.
            Detail.fieldRow
                "styleguide-detail-category-outside"
                "Kategorie"
                (Detail.valueText Tokens.Colors.textMuted "außerhalb des Budgets")
                (Some (Detail.pickerArrowSpacer ()))
            Detail.splitCard [ "Wohnen: Möbel", "-23,40 €"; "Übertrag: Tagesgeld", "-58,50 €" ]
            // Zwei Zeilen rechts (ledger-qj7tk, Detail einer Position): Kurs mit Kurszeit darunter.
            Detail.fieldRowStacked
                "styleguide-detail-stacked"
                "Kurs"
                (Html.span [ prop.className $"{Tokens.Fonts.mono} {Tokens.FontSizes.sm} {Tokens.Colors.textPrimary}"; prop.text "98,46 €" ])
                (Html.span [ prop.className $"{Tokens.FontSizes.xs} {Tokens.Colors.textMuted}"; prop.text "18.12. 17:30" ])
            // Angebot unter der Kategorie nach einer Änderung (ledger-hg5m5): annehmen oder ausblenden.
            Detail.offerRow "styleguide-detail-offer" (demoOffer Feedback.Tone.Info "Regel für „REWE Mitte“ anlegen?" (Some "Anlegen") false)
            // Memo als Block (design-system-x045q, Skizze ledger-vf5h6 Bild 11): ohne Memo nur die Kopfzeile, mit
            // langem Memo der ganze Text über die volle Breite, gesperrt mit dem Grund darunter.
            Detail.fieldBlock
                (Some ignore)
                "styleguide-detail-memo"
                "Memo"
                (Detail.fieldBlockAction "styleguide-detail-memo-action" "hinzufügen" "Memo hinzufügen" None ignore)
                []
            Detail.fieldBlock
                (Some ignore)
                "styleguide-detail-memo-set"
                "Memo"
                (Detail.fieldBlockAction "styleguide-detail-memo-action-set" "Bearbeiten" "Bearbeiten" None ignore)
                [ Detail.blockText Tokens.Colors.textPrimary "Wocheneinkauf fürs Grillfest am Samstag, dazu Getränke, Kohle und die Torte für den Geburtstag" ]
            Detail.fieldBlock
                None
                "styleguide-detail-memo-locked"
                "Memo"
                (Detail.fieldBlockAction
                    "styleguide-detail-memo-action-locked"
                    "Bearbeiten"
                    "Bearbeiten"
                    (Some (removedLockReason RemovedDiscarded "das Memo lässt sich nicht ändern"))
                    ignore)
                [ Detail.blockText Tokens.Colors.textMuted "Werkzeug + Lampe"
                  Detail.blockLockHint "styleguide-detail-memo-lock-hint" (removedLockReason RemovedDiscarded "das Memo lässt sich nicht ändern") ]
            // Payee mit „alle zeigen“ (setzt die Suche) und Pfeil `›` (ledger-fxt09): forwardArrow öffnet eine eigene
            // Auswahl, die den Inhalt ersetzt; änderbar und gesperrt mit Hinweistext am Knopf.
            Detail.fieldRowWith
                (Some ignore)
                "styleguide-detail-payee"
                "Payee"
                (Detail.valueText Tokens.Colors.textPrimary "REWE Mitte")
                (Some (
                    React.Fragment [
                        Detail.showAllLink "Nur Buchungen von REWE Mitte zeigen" ignore
                        Detail.forwardArrow "styleguide-detail-payee-arrow" "Payee ändern" None ignore
                    ]
                ))
            Detail.fieldRow
                "styleguide-detail-payee-locked"
                "Payee"
                (Detail.valueText Tokens.Colors.textMuted "REWE Mitte")
                (Some (Detail.forwardArrow "styleguide-detail-payee-arrow-locked" "Payee ändern" (Some (payeeRemovedReason RemovedMerged)) ignore))
        ]
        card "components-detail-question" "Detail: offene Frage" "An dich: Block mit Erledigt über die ganze Breite, neben der Karte im Durchgehen als Rahmenknopf, neben der Karte „Fragen an dich“ ohne den Knopf; an jemand anderen: eine Zeile" [
            Detail.question "Lena fragt dich" "heute 20:14" (Some { Label = "Erledigt"; OnClick = ignore }) true false
            Detail.question "Lena fragt dich" "heute 20:14" (Some { Label = "Erledigt"; OnClick = ignore }) false false
            Detail.question "Lena fragt dich" "heute 20:14" None false false
            Detail.questionAsked "Du hast Lena gefragt" "heute 20:14"
        ]

        card "components-detail-actions" "Detail: Knopfzeile, Herkunft" "Aufteilen und Lena fragen gleich breit, ab drei Nutzern Fragen mit Auswahl, Frage zurücknehmen, gesperrt mit Grund darunter; Herkunft als kleine Zeile" [
            let flag () = Some (Icons.flag Icons.SM Icons.Question)
            Detail.actionRow
                [ Detail.rowAction "styleguide-detail-split-action" "Aufteilen" None None false ignore
                  Detail.rowAction "styleguide-detail-ask" "Lena fragen" (flag ()) None false ignore ]
                []
            Detail.actionRowWith
                (Some (
                    Detail.AskMenu true false [ { Key = "lena"; Label = "Lena fragen"; OnClick = ignore }; { Key = "max"; Label = "Max fragen"; OnClick = ignore } ] ignore))
                [ Detail.rowAction "styleguide-detail-split-menu" "Aufteilen" None None false ignore
                  Detail.rowActionWith (Some true) "styleguide-detail-ask-menu" "Fragen" (flag ()) None false ignore ]
                []
                []
            Detail.actionRow
                [ Detail.rowAction "styleguide-detail-split-change" "Ändern" None None false ignore
                  Detail.rowAction "styleguide-detail-ask-withdraw" "Frage zurücknehmen" (flag ()) None false ignore ]
                []
            Detail.actionRow
                [ Detail.rowAction "styleguide-detail-split-locked" "Aufteilen" None (Some "Abgeglichene Buchungen lassen sich nicht aufteilen") false ignore
                  Detail.rowAction "styleguide-detail-ask-locked" "Fragen" (flag ()) (Some "Die Nutzer sind noch nicht geladen") false ignore ]
                [ "styleguide-detail-split-lock-hint", "Abgeglichene Buchungen lassen sich nicht aufteilen"
                  "styleguide-detail-ask-lock-hint", "Die Nutzer sind noch nicht geladen" ]
            Detail.originLine "Herkunft: Comdirect-Import"
            Detail.originLine "von Lena erfasst"
        ]

        card "components-detail-memo" "Detail: Memo bearbeiten" "Mehrzeiliges Feld, wächst mit dem Text, mit Zähler, Abbrechen und Speichern; kurzer, langer und zu langer Text, beim Speichern; Hinweis Memo nicht geändert" [
            Detail.memoEditor
                { Value = "Werkzeug + Lampe"
                  OnChange = ignore
                  OnSave = ignore
                  OnCancel = ignore
                  Busy = false
                  Problem = None
                  MaxLength = ynabMemoMaxLength
                  SaveDisabled = false }
            Detail.memoEditor
                { Value = "Wocheneinkauf fürs Grillfest am Samstag, dazu Getränke, Kohle und die Torte für den Geburtstag"
                  OnChange = ignore
                  OnSave = ignore
                  OnCancel = ignore
                  Busy = false
                  Problem = None
                  MaxLength = ynabMemoMaxLength
                  SaveDisabled = false }
            Detail.memoEditor
                { Value = String('x', ynabMemoMaxLength + 3)
                  OnChange = ignore
                  OnSave = ignore
                  OnCancel = ignore
                  Busy = false
                  Problem = Some (ErrorDisplay.FieldProblem.Refused memoTooLongReason)
                  MaxLength = ynabMemoMaxLength
                  SaveDisabled = true }
            // design-system-bh4kx: beim Speichern ist das Feld ReadOnly (der Fokus bleibt, am Handy die Tastatur), Speichern dreht.
            Detail.memoEditor
                { Value = "Werkzeug + Lampe"
                  OnChange = ignore
                  OnSave = ignore
                  OnCancel = ignore
                  Busy = true
                  Problem = None
                  MaxLength = ynabMemoMaxLength
                  SaveDisabled = false }
            Detail.memoEditor
                { Value = "Werkzeug + Lampe"
                  OnChange = ignore
                  OnSave = ignore
                  OnCancel = ignore
                  Busy = false
                  Problem = Some (ErrorDisplay.FieldProblem.Unclear "Ob das Memo geändert ist, ist unklar: keine Verbindung zum Server.")
                  MaxLength = ynabMemoMaxLength
                  SaveDisabled = false }
            Detail.notice
                { Tone = Detail.NoticeRed
                  Badge = "Memo nicht geändert"
                  Reason = "Buchung nicht gefunden"
                  Action = None }
        ]

        card "components-detail-rule" "Detail: Regel" "Vorrang gegen eine andere Regel und die letzten Treffer im Regel-Formular (categorization-k57rh)" [
            Detail.precedenceRow
                [ { Outcome = "Gewinnt gegen"; Key = "Markt"; Name = "Markt"; Category = "Essen/Einkaufen"; Action = Detail.Reversible (ignore, false) }
                  { Outcome = "Gewinnt gegen"; Key = "Appshop"; Name = "Appshop"; Category = "Spiele"; Action = Detail.Fixed "wegen Betrag" } ]
            Detail.ruleHits
                [ { Date = "12.12."; Payee = Some "Baumarkt Nord"; Note = None; Amount = -37.9m; Currency = "EUR" }
                  { Date = "21.11."; Payee = Some "Baumarkt Café"; Note = Some "geändert auf Essen auswärts"; Amount = -8.2m; Currency = "EUR" }
                  { Date = "03.11."; Payee = Some "Baumarkt Süd"; Note = None; Amount = 64m; Currency = "EUR" } ]
        ]

        card "components-detail-history" "Detail: Historie (§7.11)" "Aufklappbare Zeile „Historie (n)“, je Eintrag Zeitpunkt, Kürzel der Herkunft und Text, rechts der Betrag, falls es einen gibt; neueste oben" [
            Detail.historySection
                "Historie (5)"
                historyOpen
                (fun () -> setHistoryOpen (not historyOpen))
                (HistoryList.list
                    "styleguide-history"
                    [ { Key = "5"; When = "11.09. 08:20"; Who = "YNAB"; Text = "In YNAB gelöscht"; Amount = None }
                      { Key = "4"; When = "10.09. 18:10"; Who = "Roman"; Text = "In BB als geprüft markiert"; Amount = None }
                      { Key = "3"; When = "10.09. 17:55"; Who = "REGEL"; Text = "Regel: Kategorie Lebensmittel gesetzt"; Amount = None }
                      { Key = "2"; When = "10.09. 17:55"; Who = "IMPORT"; Text = "Comdirect-Import: Buchung erfasst"; Amount = Some "-48,12 €" }
                      { Key = "1"; When = "10.09. 17:50"; Who = "BOB"; Text = "Barbuchung angelegt"; Amount = Some "-12,00 €" } ])
            Html.div [ prop.className "px-4"; prop.children [ HistoryList.empty "Noch keine Einträge" ] ]
        ]

        // budgeting-yarty: die Budget-Historie und der Tab Historie im Kategorie-Detail zeigen über §7.11 hinaus Monat
        // und Stand als Zusatz und klappen einen Durchlauf Targets anwenden zu seinen Kategorien auf.
        card "components-history-note" "HistoryList: Zusatz und Aufklappen" "rowWithNote (Zusatz unter dem Text: Monat, Stand, Grund), disclosureRow (die ganze Zeile klappt auf, Chevron am Ende des Zusatzes) mit subRow je Kategorie" [
            Html.div [
                prop.className "px-3"
                prop.children [
                    HistoryList.listOf "styleguide-history-note" [
                        HistoryList.rowWithNote
                            { Key = "3"; When = "05.11. 12:02"; Who = "Roman"; Text = "Target 120,00 € → 150,00 €, Restaurant"; Amount = None }
                            [ Html.span [ prop.text "November 2026" ] ]
                        HistoryList.rowWithNote
                            { Key = "2"; When = "04.11. 07:55"; Who = "YNAB"; Text = "In YNAB zugewiesen, Auto"; Amount = Some "+20,00 €" }
                            [ Html.span [ prop.text "November 2026" ] ]
                        HistoryList.disclosureRow
                            { Key = "1"; When = "01.11. 08:12"; Who = "Roman"; Text = "Targets anwenden, 2 Kategorien"; Amount = Some "+860,00 €" }
                            [ Html.span [ prop.text "November 2026" ]; Badge.errorSmall "1 von 2 fehlgeschlagen" ]
                            "styleguide-history-note-lines"
                            true
                            ignore
                            [ HistoryList.subRow "1a" "01.11. 08:12" "Miete" "+800,00 €" [ Html.span [ prop.text "geschrieben" ] ]
                              HistoryList.subRow "1b" "01.11. 08:12" "Strom" "+60,00 €" [ Badge.errorSmall "fehlgeschlagen"; Html.span [ prop.text "Rate-Limit" ] ] ]
                    ]
                ]
            ]
        ]

        // Betrag im Kopf (ledger-m7mye): als Knopf mit Pfeil, vorübergehend gesperrt (ein Aufruf läuft)
        // und gesperrt mit Grund darunter.
        card "components-detail-amount" "Detail: Betrag im Kopf" "Betrag, Betrag als Knopf mit Pfeil (öffnet „Betrag“), Knopf während eines Aufrufs, Knopf neben einer offenen Eingabe (gedämpft, Grund im Tooltip), gesperrt mit Grund; ein Eingang grün mit „+“ (ledger-gssdy)" [
            Html.div [
                prop.className "flex flex-col gap-4"
                prop.children [
                    Detail.amount -48.12m "EUR" false
                    Detail.amount 120m "EUR" false
                    Detail.amountButton -48.12m "EUR" "Betrag bearbeiten" None (Some ignore)
                    Detail.amountButton 120m "EUR" "Betrag bearbeiten" None (Some ignore)
                    Detail.amountButton -48.12m "EUR" "Betrag bearbeiten" None None
                    // Daneben ist eine andere Eingabe offen (ledger-t5qsd), der Grund steht im `title`.
                    Detail.amountButton -48.12m "EUR" "Betrag bearbeiten" (Some "Erst das Memo speichern oder abbrechen") None
                    Detail.amountLocked -48.12m "EUR" false "Abgeglichen, der Betrag lässt sich nicht ändern"
                ]
            ]
        ]

        card "components-detail-panel" "Detail: Seitenpanel" "Kopf mit Payee und „<Tag> · <Konto>“, Betrag mit Prüfstand, Prüf-Knopf, Feldzeilen (ab md sichtbar)" [
            Html.div [
                prop.className "relative h-[28rem] overflow-hidden"
                prop.children [
                    Detail.panel
                        "Detail REWE Mitte"
                        [ Detail.titleHead "REWE Mitte" false "Gestern · Girokonto Comdirect" (Some ignore)
                          Detail.scrollBody [
                              Detail.amountRow (Detail.amountButton -48.12m "EUR" "Betrag bearbeiten" None (Some ignore)) (Detail.reviewStatus true)
                              Detail.reviewButton "Geprüft" true false ignore
                              Detail.fieldRowWith
                                  (Some ignore)
                                  "styleguide-detail-panel-category"
                                  "Kategorie"
                                  (Detail.valueText Tokens.Colors.textPrimary "Alltag: Lebensmittel")
                                  (Some (
                                      React.Fragment [
                                          Detail.showAllLink "Nur Buchungen in Alltag: Lebensmittel zeigen" ignore
                                          Detail.pickerArrow "Kategorie ändern" false None ignore
                                      ]
                                  ))
                              Detail.fieldBlock
                                  (Some ignore)
                                  "styleguide-detail-panel-memo"
                                  "Memo"
                                  (Detail.fieldBlockAction "styleguide-detail-panel-memo-action" "Bearbeiten" "Bearbeiten" None ignore)
                                  [ Detail.blockText Tokens.Colors.textPrimary "Wocheneinkauf" ]
                              Detail.originLine "Herkunft: Regel"
                          ] ]
                ]
            ]
        ]
    ]

/// Kategorienauswahl mit Mehrfachauswahl, Zustand lokal.
[<ReactComponent>]
let private CategoryMultiSelectDemo () =
    let selected, setSelected = React.useState (Set.ofList [ Guid.Parse "00000000-0000-0000-0000-000000001001" ])
    let search, setSearch = React.useState ""
    let guidOf (i: int) = Guid.Parse ("00000000-0000-0000-0000-" + (string (1000 + i)).PadLeft(12, '0'))

    let categories : YnabCategory list =
        (demoCategoryData
         |> List.mapi (fun i (_, group, name, amount) ->
             { Id = YnabCategoryId (guidOf (i + 1))
               Name = name
               GroupName = group
               Available = Some { Amount = amount; Currency = "EUR" } }))

    section "25. Kategorienauswahl mit Mehrfachauswahl" [
        note "Inhalt des Kategorie-Filters im Kassenbuch: Suchfeld, Gruppenliste mit Checkbox und \
              Available rechts. \
              Click-Commit: erst \"Übernehmen\" schreibt den Entwurf in den Filter. Nicht zu \
              verwechseln mit der Einzelauswahl in Sektion 19. ADR 0005, styleguide.md §7.1."
        Html.div [
            prop.custom ("data-ds-card", "components-categorymultiselect")
            prop.custom ("data-ds-card-name", "Kategorienauswahl (Mehrfachauswahl)")
            prop.custom ("data-ds-card-subtitle", "Kategorien-Filter mit Suche, Checkboxen und Available")
            prop.custom ("data-ds-group", "Components")
            prop.className "max-w-sm"
            prop.children [
                CategoryMultiSelect.view {
                    Categories = categories
                    Selected = selected
                    Search = search
                    Recent = []
                    ApplyDisabled = false
                    OnToggle = fun g -> setSelected (if Set.contains g selected then Set.remove g selected else Set.add g selected)
                    OnSearchChange = setSearch
                    OnReset = fun () -> setSelected Set.empty
                    OnApply = ignore
                }
            ]
        ]
    ]

// ============================================
// Mehrfachauswahl in Listen (ledger-fa1fp)
// ============================================

/// Ein Rahmen, in dem die feste Auswahl-Leiste in der Galerie an ihrem Platz bleibt: eine
/// Umwandlung (`transform`) macht den Rahmen zum Bezugspunkt für `position: fixed`.
let private barFrame (children: ReactElement list) =
    Html.div [
        prop.className "relative h-40 overflow-hidden transform-gpu"
        prop.children children
    ]

/// Die Leisten der Galerie in je einem Helfer: ändert sich die Signatur der Bausteine, ist hier
/// die einzige Stelle zum Nachziehen.
let private demoAsk () : MultiSelect.AskAction =
    { Label = "Lena fragen"; IsBusy = false; IsLocked = false; Reason = None; OnClick = ignore; MenuOpen = None; Menu = Html.none }

let private demoWithdraw () : MultiSelect.AskAction =
    { Label = "Frage zurücknehmen"; IsBusy = false; IsLocked = false; Reason = None; OnClick = ignore; MenuOpen = None; Menu = Html.none }

let private demoBarMobile (sum: Money) (category: MultiSelect.CategoryAction) =
    MultiSelect.barMobile "3 ausgewählt" sum "Alle 34" false ignore "Geprüft" false false ignore category (demoAsk ()) (demoWithdraw ()) "Auswahl aufheben" ignore

let private demoBarDesktop (sum: Money) (category: MultiSelect.CategoryAction) =
    MultiSelect.barDesktop Tokens.PanelWidths.fixedRight "3 ausgewählt" sum "Geprüft" false false ignore category (demoAsk ()) (demoWithdraw ()) "Auswahl aufheben" "Esc" ignore

let private multiSelectSection =
    let sum = { Amount = -143.49m; Currency = "EUR" }
    let category : MultiSelect.CategoryAction =
        { Label = "Kategorie setzen"
          IsBusy = false
          IsLocked = false
          Reason = None
          OnClick = ignore
          Popover = Html.none
          Sheet = Html.none }

    let card (id: string) (name: string) (subtitle: string) (children: ReactElement list) =
        Html.div [
            prop.custom ("data-ds-card", id)
            prop.custom ("data-ds-card-name", name)
            prop.custom ("data-ds-card-subtitle", subtitle)
            prop.custom ("data-ds-group", "Components")
            prop.className "mb-6 overflow-hidden rounded-xl border border-border-subtle"
            prop.children children
        ]

    // Die Zusammenfassung im Panel mit Beispielzahlen, `note` als Satz unter „Nach Kategorie“.
    let summaryPanelDemo (note: string option) =
        Html.div [
            prop.className $"flex h-[620px] {Tokens.PanelWidths.panel} max-w-full flex-col border-l border-border-default bg-surface-card"
            prop.children (
                MultiSelect.summaryPanel {
                    Title = "4 Buchungen ausgewählt"
                    Hint = "Umschalt-Klick wählt einen Bereich, Strg- oder Cmd-Klick einzelne"
                    SumLabel = "Summe"
                    Sum = { Amount = 23.81m; Currency = "EUR" }
                    Figures = [ "Ausgaben", "-96,19 €"; "Einnahmen", "120,00 €"; "Davon zu prüfen", "3" ]
                    CategoryHeading = "Nach Kategorie"
                    Categories =
                        [ { Label = "Lebensmittel"; Amount = { Amount = -42.80m; Currency = "EUR" }; Tone = MultiSelect.SummaryPlain }
                          { Label = "Geschenke"; Amount = { Amount = -34.99m; Currency = "EUR" }; Tone = MultiSelect.SummaryPlain }
                          { Label = "ohne Kategorie"; Amount = { Amount = -18.40m; Currency = "EUR" }; Tone = MultiSelect.SummaryNeedsYou }
                          { Label = "außerhalb des Budgets"; Amount = { Amount = 120m; Currency = "EUR" }; Tone = MultiSelect.SummaryMuted } ]
                    Note = note
                    ReviewedLabel = "Alle geprüft"
                    ReviewedBusy = false
                    Locked = false
                    OnReviewed = ignore
                    Category = category
                    Ask = demoAsk ()
                    Withdraw = Some (demoWithdraw ())
                    ClearLabel = "Auswahl aufheben"
                    OnClear = ignore
                }
            )
        ]

    section "28. Mehrfachauswahl in Listen" [
        note "Die Bausteine der Auswahl im Kassenbuch (`DesignSystem/MultiSelect.fs`): das Kästchen \
              mit drei Zuständen, die Summenzeile im Auswahl-Zustand und die Auswahl-Leiste am \
              unteren Rand. Das Kästchen in der Kopfzeile wählt den ganzen Treffer und zeigt eine \
              Teilauswahl mit einem Strich (ADR 0053)."

        card "components-multiselect-checkbox" "Mehrfachauswahl: Kästchen" "Leer, gesetzt, Teilauswahl; Handy 20 px, PC 17 px; Kopfzeilen-Kästchen" [
            Html.div [
                prop.className "flex flex-wrap items-center gap-6 px-4 py-4"
                prop.children [
                    for state, label in
                        [ MultiSelect.Unchecked, "leer"
                          MultiSelect.Checked, "gesetzt"
                          MultiSelect.Partial, "Teilauswahl" ] do
                        Html.div [
                            prop.key label
                            prop.className "flex items-center gap-3"
                            prop.children [
                                MultiSelect.box state true
                                MultiSelect.box state false
                                caption label
                            ]
                        ]
                ]
            ]
            Html.div [
                prop.custom ("data-testid", "styleguide-multiselect-header")
                prop.className $"flex items-center gap-4 border-t px-5 py-2 {Tokens.Borders.subtle} {Tokens.Backgrounds.dark}"
                prop.children [
                    MultiSelect.boxButton MultiSelect.Partial "Alle Buchungen des Treffers auswählen" ignore
                    Html.span [ prop.className Tokens.ListRoles.columnHeader; prop.text "Payee" ]
                ]
            ]
        ]

        card "components-multiselect-summary" "Mehrfachauswahl: Summenzeile" "Akzent-Kante links, Beschriftung im Akzent, Summe der Auswahl rechts" [
            MultiSelect.summaryRow "Auswahl: 3 von 34 Buchungen" sum
        ]

        card "components-multiselect-bar-mobile" "Mehrfachauswahl: Leiste am Handy" "Zwei Reihen: Anzahl und Summe, dann Alle, Geprüft, Kategorie setzen, Auswahl aufheben (nur unter md sichtbar). Darunter gesperrt mit Grund: nur Buchungen außerhalb des Budgets gewählt" [
            barFrame [ demoBarMobile sum category ]
            barFrame [ demoBarMobile sum { category with Reason = Some "Außerhalb des Budgets gibt es keine Kategorien" } ]
        ]

        card "components-multiselect-bar-desktop" "Mehrfachauswahl: Leiste am PC" "Eine Buchung: Anzahl und Summe links, rechts Geprüft, Kategorie setzen, Lena fragen mit Flag, Frage zurücknehmen, Auswahl aufheben mit Taste (ab md sichtbar, ab 1024 px endet sie am Panel)" [
            barFrame [ demoBarDesktop sum category ]
        ]

        card "components-multiselect-bar-desktop-compact" "Mehrfachauswahl: Leiste am PC ab zwei" "Nur Anzahl, Summe und Auswahl aufheben; die Aktionen stehen im Panel (ledger-cnaz3)" [
            barFrame [ MultiSelect.barDesktopCompact Tokens.PanelWidths.fixedRight "3 ausgewählt" sum "Auswahl aufheben" "Esc aufheben" ignore ]
        ]

        card "components-multiselect-summary-panel" "Mehrfachauswahl: Zusammenfassung im Panel" "Ab zwei gewählten Buchungen: Summe, Ausgaben, Einnahmen, Davon zu prüfen, nach Kategorie, Alle geprüft (§7.7, Prototyp selSummary)" [
            summaryPanelDemo None
        ]

        // ledger-fp4wn: unter `Picked` steht unter „Nach Kategorie“ der Hinweis auf gewählte Buchungen, die das Nachladen
        // aus dem geladenen Fenster geschoben hat; die Zahlen der Karte rechnen sie mit.
        card "components-multiselect-summary-panel-note" "Mehrfachauswahl: Zusammenfassung mit nicht geladenen" "Eine gewählte Buchung ist gerade nicht in der Liste: der Satz unter „Nach Kategorie“ nennt sie, Summe, Ausgaben, Einnahmen und Kategorien rechnen sie mit (ledger-fp4wn)" [
            summaryPanelDemo (Some "und 1 weitere, gerade nicht in der Liste")
        ]

        // budgeting-me13q: die Übersicht im Budget-Panel ohne gewählte Kategorie, jede Art Zeile in „Braucht dich“.
        card "components-detail-budget-overview" "Budget: Übersicht im Panel" "Ohne gewählte Kategorie: Monat (Display 18 px), vier Summen-Kacheln, Braucht dich (überzogen, fehlt, Alle mit Fehlbetrag, Targets prüfen mit „3 offen“; leer „✓ Nichts offen“), gebaut aus denselben Zeilen wie im Kassenbuch (Detail.overviewPickRow, Detail.overviewCheckRowWith) mit Höhe und Einzug der Zeilen des Budgets (Detail.BudgetOverview); Kopf als Gruppenkopf und „✓ Nichts offen“ in success-soft wie im Kassenbuch. Dazu der Hinweis unten (Skizze „Auge führen“, Budget am PC, nichts gewählt)" [
            Html.div [
                prop.className "relative h-[640px] max-w-md overflow-hidden border border-border-default transform-gpu"
                prop.children [
                    Detail.budgetOverview [
                        Detail.budgetOverviewHead "Dezember 2026" "Keine Kategorie gewählt"
                        Detail.overviewTiles [
                            Stats.panelFigure "Zugewiesen" (Money.panelFigureValue 12480.00m "EUR")
                            Stats.panelFigure "Aktivität" (Money.panelFigureValue -8215.37m "EUR")
                            Stats.panelFigure "Verfügbar" (Money.availableFigure 4264.63m "EUR")
                            Stats.panelFigure "Targets im Monat" (Money.panelFigureValue 11362.18m "EUR")
                        ]
                        Detail.needsYouSection [
                            Detail.needsYouCategoryRow "Essen" "überzogen" Detail.NeedsError Detail.NeedsError "-38,20 €" ignore
                            Detail.needsYouCategoryRow "1 Buchung" "ohne Kategorie" Detail.NeedsAttention Detail.NeedsError "-152,91 €" ignore
                            Detail.needsYouCategoryRow "Kleidung" "fehlt" Detail.NeedsAttention Detail.NeedsAttention "60,00 €" ignore
                            Detail.needsYouAllRow "Alle 7 mit Fehlbetrag" ignore
                            Detail.needsYouCheckRow "Targets prüfen" 3 ignore
                        ]
                        Detail.budgetOverviewHint ()
                    ]
                ]
            ]
            Html.div [
                prop.className "mt-4 max-w-md"
                prop.children [ Detail.needsYouSection [ Detail.needsYouNothing "✓ Nichts offen" ] ]
            ]
        ]

        card "components-detail-empty-panel" "Panel ohne Auswahl" "Ab 1024 px steht das Panel immer; ohne Auswahl ein gedämpfter Satz ohne Aktion (§7.6, §7.12). Das Budget zeigt dort die Übersicht des Monats (Karte darüber), das Kassenbuch die Übersicht des Kontos (Karte darunter)." [
            Html.div [
                prop.className "relative h-72 overflow-hidden transform-gpu"
                prop.children [ Detail.emptyPanel "Regel wählen oder eine neue anlegen." ]
            ]
        ]

        // ledger-rd7gb: die Übersicht im Panel des Kassenbuchs ohne gewählte Buchung, jeder Baustein in jedem Zustand.
        card "components-detail-overview-panel" "Kassenbuch: Übersicht im Panel" "Ohne gewählte Buchung: Konto und Stand (28 px), die Kacheln Eingänge und Ausgaben im Monat (17 px), Braucht dich (erledigt, offen, Konto weicht ab), Abruf je Bank und der Knopf zu den Gelöschten (Skizze „Kassenbuch am PC“; Abschnittsköpfe wie im Budget als Gruppenkopf, Mono 10 px halbfett, erledigt in success-soft wie im Budget)" [
            Html.div [
                prop.className "relative h-[620px] overflow-hidden transform-gpu"
                prop.children [
                    Detail.overviewPanel [
                        Detail.overviewHead "Alle im Budget" (Some (Detail.overviewBalance 27318.31m "EUR")) "Keine Buchung gewählt"
                        Detail.overviewTiles [
                            Detail.overviewTile "styleguide-overview-inflow" "Eingänge im Dezember" (Detail.overviewTileAmount 835.90m "EUR")
                            Detail.overviewTile "styleguide-overview-outflow" "Ausgaben im Dezember" (Detail.overviewTileAmount -6862.99m "EUR")
                        ]
                        Detail.overviewSection "styleguide-overview-needs-you" "Braucht dich" [
                            Detail.overviewCheckRow "styleguide-overview-done" "Zu prüfen" (Detail.CheckDone "✓ alles geprüft") ignore
                            Detail.overviewCheckRow "styleguide-overview-open" "Ohne Kategorie" (Detail.CheckOpen 4) ignore
                            Detail.overviewAccountRow "Tagesgeld" ignore
                        ]
                        Detail.overviewSection "styleguide-overview-fetch" "Abruf" [
                            Detail.overviewFetchRow "Comdirect" "heute 16:42"
                            Detail.overviewFetchRow "ING" "heute 16:42"
                        ]
                        Button.quietMutedLink "styleguide-overview-deleted" "31 gelöschte Buchungen zeigen" ignore
                    ]
                ]
            ]
        ]

        // ledger-qj7tk: die Teile der Übersicht eines Wertpapierkontos.
        card "components-detail-overview-depot" "Kassenbuch: Übersicht eines Wertpapierkontos" "Kacheln „Einstand“ neutral und „Gewinn/Verlust“ grün mit Vorzeichen (Detail.overviewTileText), in Braucht dich offene Zeilen mit einem Wort statt einer Zahl (Detail.overviewWordRow): „Kauf oder Verkauf · nicht zugeordnet“ mit dem Satz als title, je neues Papier „<Name> · neu“, ein langer Name gekürzt mit title" [
            Html.div [
                prop.className "flex flex-col gap-5 max-w-md"
                prop.children [
                    Detail.overviewTiles [
                        Detail.overviewTile "styleguide-overview-cost" "Einstand" (Detail.overviewTileText Tokens.Colors.textPrimary "16.110,30 €")
                        Detail.overviewTile "styleguide-overview-gain" "Gewinn/Verlust" (Detail.overviewTileText Tokens.Colors.successSoft "+3.049,43 €")
                    ]
                    Detail.overviewSection "styleguide-overview-depot-needs-you" "Braucht dich" [
                        Detail.overviewWordRow
                            "styleguide-overview-unassigned"
                            "Kauf oder Verkauf"
                            "nicht zugeordnet"
                            (Some "Welt-ETF Beispiel: 10 Stück mehr als bei der Bewertung am 01.12. Setze den Kauf als Übertrag auf dieses Konto.")
                            ignore
                        Detail.overviewWordRow "styleguide-overview-new" "Beispiel Geldmarkt Fonds mit einem sehr langen Namen (Acc) EUR" "neu" None ignore
                    ]
                ]
            ]
        ]

        card "components-detail-overview-loading" "Kassenbuch: Übersicht beim Laden" "Stand, Kacheln und die Zahlen in Braucht dich als Platzhalter (der des Stands so hoch wie der Stand); der Stand negativ in Rot" [
            Html.div [
                prop.className "flex flex-col gap-5 max-w-md"
                prop.children [
                    Detail.overviewHead "Girokonto" (Some (Detail.overviewBalance -312.40m "EUR")) "Keine Buchung gewählt"
                    Detail.overviewHead "Tagesgeld" (Some (Detail.overviewBalancePlaceholder ())) "Keine Buchung gewählt"
                    Detail.overviewTiles [
                        Detail.overviewTile "styleguide-overview-inflow-loading" "Eingänge im Dezember" (Detail.overviewTilePlaceholder ())
                        Detail.overviewTile "styleguide-overview-outflow-loading" "Ausgaben im Dezember" (Detail.overviewTilePlaceholder ())
                    ]
                    Detail.overviewSection "styleguide-overview-needs-you-loading" "Braucht dich" [
                        Detail.overviewCheckRow "styleguide-overview-pending" "Zu prüfen" Detail.CheckPending ignore
                        Detail.overviewCheckRow "styleguide-overview-pending-category" "Ohne Kategorie" Detail.CheckPending ignore
                    ]
                ]
            ]
        ]
    ]

// ============================================
// 30. Erklärung (budgeting-hv4t8)
// ============================================

/// Die Teile einer Erklärung, wie sie im Popover und im Sheet stehen. `compact`: die Größen am Handy.
let private explanationParts (compact: bool) (suffix: string) =
    [ Explanation.sentence compact "Im November ist mehr ausgegeben als zugewiesen. Was offen bleibt, geht am 1. Dezember von Zu verteilen ab."
      Html.div [
          prop.children [
              Explanation.cause compact $"styleguide-explanation-cause{suffix}" "Restaurant" "überzogen · Geld hineinlegen" "-43,00 €" (Some ignore)
              Explanation.cause compact $"styleguide-explanation-cause-deleted{suffix}" "Gelöschte Kategorie" "2 Buchungen · ohne Wirkung" "-20,00 €" None
          ]
      ]
      Html.div [
          prop.className "flex flex-col gap-1.5"
          prop.children [
              Button.viewBlock { Button.defaultProps with Text = "63,00 € aus Zu verteilen decken"; Variant = Button.Primary; OnClick = ignore }
              Explanation.afterNote "deckt 2 Kategorien, Zu verteilen danach" "1.587,00 €" "" false
          ]
      ]
      Explanation.sectionTitle "20,00 € aus Oktober abgezogen"
      Explanation.sentence compact "Im Oktober blieb eine Überziehung offen, sie ging am 1. November von Zu verteilen ab."
      Button.viewBlock { Button.defaultProps with Text = "Zum Oktober ›"; Variant = Button.Outline; ClassName = Some "md:h-10 md:py-0"; OnClick = ignore } ]

[<ReactComponent>]
let private ExplanationDemo () =
    let isOpen, setOpen = React.useState false
    section "30. Erklärung (Explanation)" [
        note "Die Erklärung zur Überziehung im Kopf der Budget-Seite (budgeting-hv4t8, Skizze „Budget-Kopf: Überziehung erklären“). Ab 1024 px popover unter dem Knopf (420 px, surface-elevated, Rand border, Radius 12 px) mit popoverHead (Titel Display 17 px, ✕ 32 px); darunter in BottomSheet.view mit demselben Inhalt. Teile: sentence (13 px, am Handy 14 px), cause mit Wirkung (Betrag Rot und „›“) und ohne Wirkung (ohne „›“, etwa eine gelöschte Kategorie), sectionTitle (zweiter Abschnitt mit Linie), Hauptknopf Button.viewBlock in Primary, afterNote (12 px mittig, ein negativer Betrag am Ende in Rot, in Gelb, wenn erwartete Einnahmen ihn decken). Vier Größen nach der Skizze (§7.14)."
        subTitle "popover (ab 1024 px)"
        Html.div [
            prop.className "relative inline-block"
            prop.children [
                Button.overspentAction "styleguide-explanation-trigger" false isOpen "" "63,00 €" "überzogen" "geht am 1. Dezember von Zu verteilen ab" (fun () -> setOpen (not isOpen))
                if isOpen then
                    Explanation.popover "styleguide-explanation" "63,00 € überzogen im November" (fun () -> setOpen false) (fun () -> setOpen false) [
                        Explanation.popoverHead "63,00 € überzogen im November" (fun () -> setOpen false)
                        yield! explanationParts false ""
                    ]
            ]
        ]
        subTitle "Inhalt am PC (ohne Hülle)"
        Html.div [
            prop.className $"flex max-w-[420px] flex-col gap-3 {Tokens.Radius.sm} border {Tokens.Borders.default'} bg-surface-elevated px-[18px] pt-[18px] pb-4"
            prop.children [
                Explanation.popoverHead "63,00 € überzogen im November" ignore
                yield! explanationParts false "-static"
            ]
        ]
        subTitle "Inhalt im Sheet (compact, unter 1024 px)"
        Html.div [
            prop.className "flex max-w-sm flex-col gap-3"
            prop.children (explanationParts true "-compact")
        ]
        subTitle "afterNote mit negativem Betrag (Zu verteilen geht durch das Decken ins Minus)"
        Html.div [
            prop.className "flex max-w-sm flex-col gap-1.5"
            prop.children [
                Button.viewBlock { Button.defaultProps with Text = "22,54 € aus Zu verteilen decken"; Variant = Button.Primary; OnClick = ignore }
                Explanation.afterNote "deckt 2 Kategorien, Zu verteilen danach" "-12,54 €" Tokens.Colors.error false
                Explanation.afterNote "deckt 2 Kategorien, Zu verteilen danach" "-12,54 €" Tokens.Colors.attention true
            ]
        ]
    ]

// ============================================
// 29. Durchgehen (ledger-v6s7c)
// ============================================

let private reviewCardSection =
    section "29. Durchgehen (Karte für Karte)" [
        note "ReviewCard: Fortschritt 4 px (Spur border, Füllung Akzent), die Karte des Durchgehens (Radius 14 px, Hinweis und Trefferzeile 12 px) mit Payee und Betrag in 20 px, die Duplikat-Karte mit gelbem Rand („braucht dich“) und die Tastenleiste am PC mit kbd-Kästchen. Drei Schriftgrößen je Ansicht (§7.14): 20 px, 16 px am Handy bzw. 14 px am PC, 12 px. Bei „Fragen an dich“ kommt am Handy als vierte die Zeile „Roman fragt dich“ mit 14 px dazu (ReviewCard.askedBy, Skizze), ebenso der Satz eines Angebots (ReviewCard.offerRow, Skizze)."
        subTitle "ReviewCard.progress"
        Html.div [ prop.className "max-w-md"; prop.children [ ReviewCard.progress "review" 30.0 (Some "4 von 10") ] ]
        subTitle "ReviewCard.skeleton"
        note "Solange Schlange oder Karte laden: Fortschritt ohne Füllung, die Karte mit grauen Balken in der Höhe ihrer Zeilen und die drei Knopfflächen darunter (§6, Skeleton statt Spinner)."
        Html.div [ prop.className "max-w-md"; prop.children [ ReviewCard.skeleton () ] ]
        subTitle "ReviewCard.card (normal)"
        Html.div [
            prop.className "max-w-md flex flex-col gap-3"
            prop.children [
                ReviewCard.card false [] [
                    ReviewCard.meta "review" "Heute · Girokonto · Comdirect-Import"
                    ReviewCard.payee "review" "Amazon" false "Payee ändern" (Some ignore)
                    ReviewCard.amount "review" -21.50m "EUR"
                    ReviewCard.field "demo-review-category" "Kategorie" (Some "Kinderkram") "Kategorie wählen" false (Some ignore)
                    ReviewCard.caption "demo-review-order" "aus Bestellnummer"
                    ReviewCard.linkRow "Bestellung bei Amazon" (Some "302-1234567-2222222") "https://www.amazon.de/gp/your-account/order-history"
                    ReviewCard.memoBlock "demo-review-memo" "Abschlag November"
                    ReviewCard.questionNote "demo-review-note" "Lena" "ist gefragt. Die Buchung bleibt offen, bis Lena oder du sie prüft." None false
                    ReviewCard.questionNote "demo-review-note-me" "Lena" "fragt dich" (Some { Label = "Erledigt"; OnClick = ignore }) false
                    ReviewCard.linksWithDetails "review" "demo-review-rule" "Regel anlegen" ignore ignore
                ]
                ReviewCard.card false [] [
                    ReviewCard.meta "review" "Gestern · Bar · von Lena erfasst"
                    ReviewCard.payee "review" "Markt" false "" None
                    ReviewCard.amount "review" -42.80m "EUR"
                    ReviewCard.field "demo-review-missing" "Kategorie" None "Kategorie wählen" false (Some ignore)
                ]
                // „Fragen an dich“ (ledger-g6jy5).
                ReviewCard.card false [] [
                    ReviewCard.askedBy "demo-questions-from" "Roman fragt dich" "heute 20:14"
                    ReviewCard.payee "review" "Buchladen am Markt" false "" None
                    ReviewCard.optionalField None "demo-questions-memo" "Memo" None "Notiz hinzufügen" false (Some ignore)
                ]
                // Dieselbe Karte neben einer offenen Eingabe (ledger-t5qsd): Payee und Memo wirken nicht.
                ReviewCard.card false [] [
                    ReviewCard.payeeHeld (Some "Erst das Memo speichern oder abbrechen") "review" "Buchladen am Markt" false "Payee ändern" (Some ignore)
                    ReviewCard.optionalField (Some "Erst das Memo speichern oder abbrechen") "demo-questions-memo-held" "Memo" None "Notiz hinzufügen" false (Some ignore)
                ]
                ReviewCard.foot "review" (ReviewCard.FootHint "Wischen: rechts „Passt“, links „Später“")
                ReviewCard.foot "review" (ReviewCard.FootNeed "Erst Kategorie wählen")
                ReviewCard.foot "review" ReviewCard.FootEmpty
            ]
        ]
        subTitle "ReviewCard.fieldLink (Aufteilen unter dem Feld)"
        note "Der Textlink „Aufteilen“ unter dem Feld „Kategorie“ der Normalkarte (ledger-cyd1t): linksbündig, 12 px im Akzent ohne Fläche wie „Regel anlegen“, am Handy 48 px Trefferfläche, das Feld behält die volle Breite. Ein Tipp öffnet das Detail mit offenem Split-Editor. Gesperrt gedämpft in text-muted, ohne Wirkung und mit aria-disabled (der Fokus bleibt), der Grund darunter 12 px gedämpft, per aria-describedby am Link und als title. Bei einer aufgeteilten Buchung trägt „Aufgeteilt“ einen Pfeil und tut dasselbe. Nicht auf der Duplikat-Karte."
        Html.div [
            prop.className "max-w-md flex flex-col gap-3"
            prop.children [
                ReviewCard.card false [] [
                    ReviewCard.amount "review" -86.40m "EUR"
                    ReviewCard.field "demo-review-split-field" "Kategorie" None "Kategorie wählen" false (Some ignore)
                    ReviewCard.fieldLink "demo-review-split" "Aufteilen" (ReviewCard.LinkFree ignore)
                ]
                ReviewCard.card false [] [
                    ReviewCard.amount "review" -150.00m "EUR"
                    ReviewCard.field "demo-review-split-locked-field" "Kategorie" (Some "Sparen") "Kategorie wählen" false (Some ignore)
                    ReviewCard.fieldLink "demo-review-split-locked" "Aufteilen" (ReviewCard.LinkLocked "Auf einem Tracking-Konto lassen sich Buchungen nicht aufteilen")
                ]
                ReviewCard.card false [] [
                    ReviewCard.amount "review" -86.40m "EUR"
                    ReviewCard.field "demo-review-split-done" "Kategorie" (Some "Aufgeteilt") "" false (Some ignore)
                    ReviewCard.fieldLink "demo-review-split-again" "Aufteilen" (ReviewCard.LinkFree ignore)
                ]
            ]
        ]
        subTitle "ReviewCard.fieldIn und ReviewCard.fieldNote (Kategorie am Feld bestätigt)"
        note "Nach einer Kategorie oder einem Übertrag auf der Karte (ledger-mf2bg, R3 Punkt 1): das Feld leuchtet kurz (FieldFlash, Rand und Ring im Akzent, 0,7 s, ohne Bewegung steht der Ring), darunter 12 px gedämpft „<Name> · <Betrag> verfügbar“, der Betrag in Mono in text-secondary, rechts „Rückgängig“ im Akzent mit 48 px Trefferfläche. Ohne bekannten Betrag nur der Name, sonst „Kategorie entfernt“, „Gegenbuchung angelegt“ oder, wenn BB eine vorhandene Buchung im Zielkonto verbunden hat (ledger-g4d0b), „Mit Buchung vom <dd.MM.> verbunden“. Warnung und Fehler stehen in der Zeile unter „Passt, weiter“ (Feedback.line). Kein Toast. Darunter ein Zustand der Buchung mit Aktion (ReviewCard.stateNote, ledger-xbgv2): „Ersetzt die Gegenbuchung vom 09.12. · Rückgängig“ in einer umbrechenden Zeile, ohne aria-live, „Rückgängig“ nennt den Satz per aria-describedby."
        Html.div [
            prop.className "max-w-md flex flex-col gap-3"
            prop.children [
                ReviewCard.card false [] [
                    ReviewCard.payee "review" "Amazon Payments" false "" None
                    ReviewCard.fieldIn ReviewCard.FieldFlash "demo-review-flash" "Kategorie" (Some "Bahn") "Kategorie wählen" false (Some ignore)
                    ReviewCard.fieldNote "Bahn" (Some "84,20 €") { Label = "Rückgängig"; OnClick = ignore }
                    ReviewCard.caption "demo-review-suggested" "Vorgeschlagen"
                ]
                ReviewCard.card false [] [
                    ReviewCard.fieldIn ReviewCard.FieldRest "demo-review-transfer" "Kategorie" (Some "→ Tagesgeld") "Kategorie wählen" false (Some ignore)
                    ReviewCard.fieldNote "Gegenbuchung angelegt" None { Label = "Rückgängig"; OnClick = ignore }
                ]
                // ledger-g4d0b: BB hat eine vorhandene Buchung im Zielkonto als andere Seite verbunden.
                ReviewCard.card false [] [
                    ReviewCard.fieldIn ReviewCard.FieldRest "demo-review-transfer-linked" "Kategorie" (Some "→ Tagesgeld") "Kategorie wählen" false (Some ignore)
                    ReviewCard.fieldNote "Mit Buchung vom 09.12. verbunden" None { Label = "Rückgängig"; OnClick = ignore }
                ]
                // ledger-xbgv2: der Abruf hat mit der Buchung die Gegenbuchung eines Übertrags ersetzt (ReviewCard.stateNote).
                ReviewCard.card false [] [
                    ReviewCard.fieldIn ReviewCard.FieldRest "demo-review-takeover-field" "Kategorie" (Some "→ Tagesgeld") "Kategorie wählen" false (Some ignore)
                    ReviewCard.stateNote "demo-review-takeover" "Ersetzt die Gegenbuchung vom 09.12." { Label = "Rückgängig"; OnClick = ignore } false
                ]
            ]
        ]
        subTitle "ReviewCard.conflict und Feedback.outcomeNote (mehrere Regeln passen)"
        note "Passen auf eine Buchung ohne Kategorie mehrere Regeln, steht im Feld „Zwei Regeln passen“ in Gelb und darunter die Frage (categorization-gkrpn, ADR 0128): je Regel ein Knopf ohne Kreis (conflictOption, 56 px am Handy, 48 px ab md), oben die Kategorie, darunter die Regel, lange Namen mit „…“ und title. Ein Tipp wirkt sofort. Solange er läuft, sind alle Knöpfe gedämpft (aria-disabled, der Fokus bleibt). Danach steht dort outcomeNote: „„Baumarkt“ gewinnt ab jetzt gegen „Markt“.“ mit „Rückgängig“, nach einer Ablehnung rot, bei unklarem Ausgang gelb, beide mit „!“, Grund und „Erneut“. Verschwindet der Block mit dem Fokus der Tastatur darin, geht der Fokus ans Feld „Kategorie“ (Feedback.KeepFocus)."
        Html.div [
            prop.className "max-w-md flex flex-col gap-3"
            prop.children [
                let options : ReviewCard.ConflictOption list =
                    [ { Key = "1"; Title = "Haus & Garten"; Detail = "Regel „Baumarkt“"; Note = Some "gewinnt zurzeit"; OnChoose = ignore }
                      { Key = "2"; Title = "Essen/Einkaufen"; Detail = "Regel „Markt“"; Note = None; OnChoose = ignore } ]
                for locked in [ false; true ] do
                    ReviewCard.card false [] [
                        ReviewCard.field $"demo-review-conflict-field-{locked}" "Kategorie" None "Zwei Regeln passen" false (Some ignore)
                        ReviewCard.conflict (if locked then "demo-review-conflict-locked" else "demo-review-conflict") "Welche Regel gewinnt? BB merkt es sich für diese zwei." options "Nur diese Buchung: Kategorie oben wählen." locked
                    ]
                ReviewCard.card false [] [
                    ReviewCard.field "demo-review-conflict-done-field" "Kategorie" (Some "Haus & Garten") "" false (Some ignore)
                    Feedback.outcomeNote Feedback.Tone.Info "demo-review-conflict-done" "demo-review-conflict-undo" "„Baumarkt“ gewinnt ab jetzt gegen „Markt“." { Label = "Rückgängig"; OnClick = ignore } false
                    Feedback.outcomeNote Feedback.Tone.Warning "demo-review-conflict-unclear" "demo-review-conflict-retry" "Ob der Vorrang gespeichert ist, ist unklar: keine Verbindung zum Server." { Label = "Erneut"; OnClick = ignore } false
                    Feedback.outcomeNote Feedback.Tone.Error "demo-review-conflict-failed" "demo-review-conflict-again" "Vorrang nicht gespeichert: BB konnte die Regeln nicht speichern." { Label = "Erneut"; OnClick = ignore } false
                ]
            ]
        ]
        subTitle "ReviewCard.offerRow (neuer Preis)"
        note "Weicht nach der Wahl einer Kategorie nur der Betrag einer Regel ab, bietet BB an, ihn zu ändern (categorization-gkrpn): Satz 14 px gedämpft, „Ändern“ als kleiner Zweitknopf und ×, ohne Linie und Einzug; im Detail trägt Detail.offerRow beides. „Ändern“ dreht, solange es läuft, das × ist dann gesperrt. Ein Fehler steht an derselben Stelle, rot oder gelb mit „Erneut“; hülfe ein zweiter Versuch nicht (offener Konflikt), bleibt nur das ×. Danach steht dort outcomeNote."
        Html.div [
            prop.className "max-w-md flex flex-col gap-3"
            prop.children [
                ReviewCard.card false [] [
                    ReviewCard.offerRow "demo-review-offer" (demoOffer Feedback.Tone.Info "„Videoabo“ gilt nur bei 8,99 €. Auf 9,99 € ändern?" (Some "Ändern") false)
                    ReviewCard.offerRow "demo-review-offer-running" (demoOffer Feedback.Tone.Info "„Videoabo“ gilt nur bei 8,99 €. Auf 9,99 € ändern?" (Some "Ändern") true)
                    ReviewCard.offerRow "demo-review-offer-unclear" (demoOffer Feedback.Tone.Warning "Ob der Betrag geändert ist, ist unklar: keine Verbindung zum Server." (Some "Erneut") false)
                    ReviewCard.offerRow "demo-review-offer-undecided" (demoOffer Feedback.Tone.Error "Betrag nicht geändert. Noch offen, welche Regel gewinnt: „Musikabo“ (Hobby) passt auch auf 2 Buchungen." None false)
                    Feedback.outcomeNote Feedback.Tone.Info "demo-review-offer-done" "demo-review-offer-undo" "„Videoabo“ gilt jetzt bei 9,99 €." { Label = "Rückgängig"; OnClick = ignore } false
                ]
            ]
        ]
        subTitle "ReviewCard.memoBlock"
        note "Das Memo auf der Karte nur zum Lesen (ledger-wg42w): „Memo“ in 12 px gedämpft, darunter der Text über die volle Breite, Linie unten, kein Pfeil, kein Knopf; ohne Memo fehlt der Block. Der Text steht ganz da, solange die Karte nicht überläuft; sonst endet er mit „…“ in der letzten Zeile, die noch passt (mindestens eine), und trägt den ganzen Text als title. Bearbeiten geht nur in „Details“. Unten: kurz, und lang in einer niedrigen Karte (gekürzt)."
        Html.div [
            prop.className "max-w-md flex flex-col gap-3"
            prop.children [
                ReviewCard.card false [] [
                    ReviewCard.payee "review" "Stadtwerke" false "" None
                    ReviewCard.memoBlock "demo-review-memo-short" "Abschlag November"
                ]
                Html.div [
                    prop.custom ("data-testid", "demo-review-memo-low")
                    prop.className "flex h-72 flex-col"
                    prop.children [
                        ReviewCard.cardFill false [] [
                            ReviewCard.meta "review" "Heute · Girokonto · Comdirect-Import"
                            ReviewCard.payee "review" "Amazon" false "" None
                            ReviewCard.amount "review" -21.50m "EUR"
                            ReviewCard.memoBlock
                                "demo-review-memo-long"
                                "Wocheneinkauf fürs Grillfest am Samstag, dazu Getränke, Kohle, Servietten und die Torte für den Geburtstag von Oma am Sonntagnachmittag, außerdem Pappteller, Grillanzünder und zwei Kisten Wasser für die Nachbarn"
                            ReviewCard.detailsLink "review" ignore
                        ]
                    ]
                ]
            ]
        ]
        subTitle "ReviewCard.foot"
        note "Die Zeile unter dem Hauptknopf: 54 px samt Abstand, einzeilig, mittig, 12 px. Hinweis in text-secondary, „Erst Kategorie wählen“ in attention halbfett, unter der Duplikat-Karte leer. Die Höhe ist immer dieselbe, die Knöpfe springen nie."
        subTitle "ReviewCard.SwipeStage (Wischen mit Fläche)"
        note "Am Handy: die Karte folgt dem Finger 1:1, darunter die Fläche über die ganze Karte. Rechts Haken über „Passt“ (grün getönt), links Uhr über „Später“ (neutral). Eingerastet ab der Grenze von reviewSwipeOf (90 px): Fläche kräftiger, Kreis gefüllt, Spalte etwas größer, kurzer Vibrationsimpuls. Ohne Kategorie nach rechts nur ein gelbes „!“, die Karte geht ab 72 px zäh mit und rastet nie ein. Unter der Grenze federt sie zurück, darüber fliegt sie hinaus; die nächste Karte blendet sich ein. Ruhige Beispiele der Zustände:"
        let demoCard =
            ReviewCard.cardFill false [] [
                ReviewCard.meta "review" "Heute · Girokonto · Comdirect-Import"
                ReviewCard.payee "review" "Amazon" false "" None
                ReviewCard.amount "review" -21.50m "EUR"
            ]
        Html.div [
            prop.className "max-w-md flex flex-col gap-3"
            prop.children [
                ReviewCard.caption "demo-swipe-rest" "Ruhe"
                ReviewCard.swipeExample ReviewCard.SurfaceRest 0.0 demoCard
                ReviewCard.caption "demo-swipe-right" "Rechts unter der Grenze"
                ReviewCard.swipeExample (ReviewCard.SurfaceConfirm false) 60.0 demoCard
                ReviewCard.caption "demo-swipe-right-armed" "Rechts eingerastet"
                ReviewCard.swipeExample (ReviewCard.SurfaceConfirm true) 110.0 demoCard
                ReviewCard.caption "demo-swipe-left-armed" "Links eingerastet"
                ReviewCard.swipeExample (ReviewCard.SurfaceSkip true) -110.0 demoCard
                ReviewCard.caption "demo-swipe-no-target" "Ohne Kategorie"
                ReviewCard.swipeExample ReviewCard.SurfaceNoTarget 76.0 demoCard
            ]
        ]
        subTitle "ReviewCard.card (Duplikat, gelber Rand)"
        Html.div [
            prop.className "max-w-md"
            prop.children [
                ReviewCard.card true [] [
                    ReviewCard.metaAttention "Vielleicht doppelt"
                    ReviewCard.payee "review" "Markt" false "" None
                    ReviewCard.amount "review" -42.80m "EUR"
                    ReviewCard.metaSecondary "Heute · Girokonto · Comdirect-Import"
                    ReviewCard.sectionHead "Schon im Kassenbuch"
                    ReviewCard.matchRow "Markt" "Heute · Girokonto · Lebensmittel" -42.80m "EUR"
                    ReviewCard.caption "demo-review-reason" "Gleicher Betrag, gleicher Tag, gleicher Payee, aber eine andere Bank-Referenz."
                ]
            ]
        ]
        subTitle "ReviewCard mit Eingang (grün mit „+“, ledger-gssdy)"
        Html.div [
            prop.className "max-w-md"
            prop.children [
                ReviewCard.card true [] [
                    ReviewCard.metaAttention "Vielleicht doppelt"
                    ReviewCard.payee "review" "Versandhandel" false "" None
                    ReviewCard.amount "review" 24.99m "EUR"
                    ReviewCard.metaSecondary "Heute · Girokonto · Comdirect-Import"
                    ReviewCard.sectionHead "Schon im Kassenbuch"
                    ReviewCard.matchRow "Versandhandel" "Heute · Girokonto · Kleidung" 24.99m "EUR"
                ]
            ]
        ]
        subTitle "Button.Choice"
        note "Zwei gleich breite Entscheidungen nebeneinander auf einer Karte: 16 px am Handy, 14 px am PC, wenig Innenabstand (px-3). Unter 640 px bricht ein langer Text auf zwei Zeilen um, darüber kein Umbruch. Die Höhe setzt der Aufrufer (52 px, der Hauptknopf „Passt, weiter“ 54 px)."
        Html.div [
            prop.className "max-w-md grid grid-cols-2 gap-2"
            prop.children [
                Button.view
                    { Button.defaultProps with
                        Text = "Ist neu"
                        Variant = Button.Secondary
                        Size = Button.Choice
                        ClassName = Some "min-h-[52px]"
                        FullWidth = true }
                Button.view
                    { Button.defaultProps with
                        Text = "Ist doppelt, verwerfen"
                        Variant = Button.Primary
                        Size = Button.Choice
                        ClassName = Some "min-h-[52px]"
                        FullWidth = true
                        Glow = false }
            ]
        ]
        subTitle "Form.buttonPair (Button.Pair)"
        note "„Abbrechen“ (Outline) und die Hauptaktion im Fuß eines Formulars in einer Karte: wie Medium, seitlich px-3 wie Choice. Am Handy wächst jeder Knopf von seinem Text aus (flex-auto), am PC gleich breit (md:flex-1). Karte ING."
        Html.div [
            prop.className "max-w-sm"
            prop.children [
                Form.buttonPair { Label = "Abbrechen"; Locked = false; OnClick = ignore } "Zugangsdaten speichern" false false ignore
            ]
        ]
        subTitle "ReviewCard.keyBar"
        Html.div [
            prop.className "max-w-xl"
            prop.children [ ReviewCard.keyBar [ "Enter", "passt"; "S", "später"; "K", "Kategorie"; "L", "Lena"; "Esc", "zurück" ] ]
        ]
        // ledger-dxxj7: die Tastenleiste des Kassenbuchs ohne Kästchen, zu und offen.
        subTitle "ReviewCard.keyHintBar"
        note "Tastenleiste ohne Kästchen (Kassenbuch am PC): Tasten Mono text-secondary, Wörter text-muted, „⇧+G“ als ein kbd; am Ende „Alle Kürzel“ (Button.keyHintToggle), offen eine zweite Zeile."
        let short =
            [ [ ReviewCard.HintKey "↑"; ReviewCard.HintKey "↓"; ReviewCard.HintWord "bewegen" ]
              [ ReviewCard.HintKey "Enter"; ReviewCard.HintWord "Detail" ]
              [ ReviewCard.HintKey "/"; ReviewCard.HintWord "suchen" ] ]
        let more =
            [ [ ReviewCard.HintKey "⇧"; ReviewCard.HintWord "+"; ReviewCard.HintKey "G"; ReviewCard.HintWord "ungeprüft" ]
              [ ReviewCard.HintKey "Esc"; ReviewCard.HintWord "schließen" ] ]
        Html.div [
            prop.className "flex max-w-xl flex-col gap-3"
            prop.children [
                ReviewCard.keyHintBar "styleguide-key-hints" ReviewCard.KeyHintsInline "Alle Kürzel" false ignore short more
                ReviewCard.keyHintBar "styleguide-key-hints-open" ReviewCard.KeyHintsInline "Alle Kürzel" true ignore short more
            ]
        ]
    ]

// ============================================
// Seite
// ============================================

/// `back`: „Zurück“ zu den Einstellungen, unter denen der Styleguide liegt (design-system-k6kfw).
let view (back: ReactElement) =
    Html.div [
        prop.className "space-y-2 max-w-4xl mx-auto pb-16"
        prop.children [
            PageHeader.top
                (Some back)
                "Styleguide"
                (Some "Lebende Galerie der echten Design-System-Komponenten & Tokens. Geschriebener Begleiter: standards/frontend/styleguide.md.")
                []

            Html.div [
                prop.className "space-y-10"
                // Top-Level-Sektionsliste: gemischt aus statischen `Html.section`-Werten und
                // `[<ReactComponent>]`-Aufrufen (InputDemo, FormDemo, …). Der innere
                // `prop.key` einer Komponente propagiert NICHT auf das Komponenten-Element in
                // der Eltern-Liste — daher jeden Eintrag hier per Index in ein
                // `React.KeyedFragment` hüllen (kein DOM-Knoten, kein visueller Unterschied).
                prop.children (
                    [
                        colorSection
                        typographySection
                        buttonSection
                        cardSection
                        badgeSection
                        moneySection
                        statsSection
                        tableSection
                        calmListSection
                        loadingSection
                        errorSection
                        iconsSection
                        pageHeaderSection
                        primitivesSection
                        InputDemo()
                        FormDemo()
                        ModalDemo()
                        ToastDemo()
                        FeedbackDemo()
                        BottomSheetDemo()
                        CategoryPickerDemo()
                        CategoryPickerSingleDemo()
                        PayeePickerDemo()
                        SplitEditorDemo()
                        SwipeDemo()
                        navigationSection
                        voiceSection
                        chipBarSection
                        TabsDemo ()
                        SegmentedDemo ()
                        FilterPopoverDemo()
                        FilterPopoverMenuDemo()
                        DetailDemo()
                        multiSelectSection
                        CategoryMultiSelectDemo()
                        ReportDemo()
                        reviewCardSection
                        ExplanationDemo()
                    ]
                    |> List.mapi (fun i sectionEl -> React.KeyedFragment (i, [ sectionEl ]))
                )
            ]
        ]
    ]
