module RuhigeListenTests

// design-system-q7rkm (ADR 0049, Ruhige Listen): reine Klassenfunktionen der neuen
// DS-Bausteine. Feliz-Elemente lassen sich unter .NET nicht inspizieren, deshalb
// liegt jede Rolle als Klassenzeichenkette in einer öffentlichen Funktion.

open System.IO
open Expecto
open Client.DesignSystem
open Client.DesignSystem.Tokens

let private repoRoot =
    Directory.GetParent(Directory.GetParent(__SOURCE_DIRECTORY__).FullName).FullName

let private readDs (file: string) =
    File.ReadAllText(Path.Combine(repoRoot, "src", "Client", "DesignSystem", file))

let private has (needle: string) (cls: string) = cls.Split(' ') |> Array.contains needle

let private tests =
    testList "Ruhige Listen (ADR 0049)" [
        testList "Money.listAmountClass" [
            test "negativ: text-primary, kein Rot, kein Glow" {
                let cls = Money.listAmountClass -48.12m
                Expect.isTrue (has Colors.textPrimary cls) cls
                Expect.isFalse (cls.Contains "error") cls
                Expect.isFalse (cls.Contains "success") cls
                Expect.isFalse (cls.Contains "text-shadow") cls
            }
            test "null: text-primary" {
                let cls = Money.listAmountClass 0m
                Expect.isTrue (has Colors.textPrimary cls) cls
            }
            // ADR 0087 Punkt 2: der Akzent heißt Hauptaktion und Auswahl, ein Eingang ist neutral wie im Prototyp.
            test "positiv: text-primary, weder Akzent noch Grün noch Glow" {
                let cls = Money.listAmountClass 4000m
                Expect.isTrue (has Colors.textPrimary cls) cls
                Expect.isFalse (has Colors.accent cls) cls
                Expect.isFalse (cls.Contains "success") cls
                Expect.isFalse (cls.Contains "text-shadow") cls
            }
            test "Mono, Gewicht 500, tabular-nums, Primär-Größe" {
                let cls = Money.listAmountClass -1m
                for c in [ "font-mono"; "font-medium"; "tabular-nums" ] do
                    Expect.isTrue (has c cls) $"{c} fehlt: {cls}"
                Expect.isTrue (cls.Contains ListRoles.primarySize) cls
            }
        ]

        // ledger-gssdy (ADR 0049 Nachtrag 2026-12-14): der Ton einer Buchung kommt aus ihrem eigenen Betrag.
        testList "Money.entryTone" [
            test "positiv ist Eingang, negativ Ausgabe, 0 neutral, gelöscht neutral" {
                Expect.equal (Money.entryTone 12.5m false) Money.Incoming "positiv"
                Expect.equal (Money.entryTone -12.5m false) Money.Outgoing "negativ"
                Expect.equal (Money.entryTone 0m false) Money.NeutralEntry "null"
                Expect.equal (Money.entryTone 12.5m true) Money.NeutralEntry "gelöscht und positiv"
                Expect.equal (Money.entryTone -12.5m true) Money.NeutralEntry "gelöscht und negativ"
            }
            test "Eingang Mono 600 in success-soft, Ausgabe und neutral Mono 500 text-primary" {
                let incoming = Money.entryAmountClass Money.Incoming
                for c in [ "font-mono"; "font-semibold"; "tabular-nums"; Colors.successSoft ] do
                    Expect.isTrue (has c incoming) $"{c} fehlt: {incoming}"
                Expect.isFalse (has Colors.textPrimary incoming) incoming
                for tone in [ Money.Outgoing; Money.NeutralEntry ] do
                    let cls = Money.entryAmountClass tone
                    for c in [ "font-mono"; "font-medium"; "tabular-nums"; Colors.textPrimary ] do
                        Expect.isTrue (has c cls) $"{c} fehlt: {cls}"
                    Expect.isFalse (cls.Contains "success") cls
            }
            test "der Listenbaustein setzt „+“ vor einen Eingang, „-“ vor eine Ausgabe" {
                Expect.equal (Money.entryAmountText 12.5m "EUR") "+12,50 €" "Eingang"
                Expect.equal (Money.entryAmountText -12.5m "EUR") "-12,50 €" "Ausgabe"
                Expect.equal (Money.entryAmountText 0m "EUR") "0,00 €" "null ohne Zeichen"
            }
            test "Detail-Kopf und Karte des Durchgehens: Eingang 600 in success-soft, Ausgabe 500 neutral" {
                let incoming = Detail.amountClass 20m false
                Expect.isTrue (has Colors.successSoft incoming) incoming
                Expect.isTrue (has "font-semibold" incoming) incoming
                let outgoing = Detail.amountClass -20m false
                Expect.isTrue (has Colors.textPrimary outgoing) "Ausgabe neutral"
                Expect.isTrue (has "font-medium" outgoing) "Ausgabe 500"
                Expect.isFalse (has "font-semibold" outgoing) "Ausgabe nicht halbfett"
                Expect.isTrue (has Colors.textMuted (Detail.amountClass 20m true)) "gesperrt gedämpft"
                Expect.isFalse ((Detail.amountClass 20m true).Contains "success") "gelöscht nicht grün"
                let card = ReviewCard.amountClass 20m
                Expect.isTrue (has Colors.successSoft card) card
                Expect.isTrue (has "font-semibold" card) "Karte Eingang 600"
                let cardOut = ReviewCard.amountClass -20m
                Expect.isTrue (has Colors.textPrimary cardOut) "Ausgabe neutral"
                Expect.isTrue (has "font-medium" cardOut) "Karte Ausgabe 500"
                Expect.isFalse (has "font-semibold" cardOut) "Karte Ausgabe nicht halbfett"
                let matchIn = ReviewCard.matchAmountClass 20m
                Expect.isTrue (has Colors.successSoft matchIn) "Treffer Eingang"
                Expect.isTrue (has "font-semibold" matchIn) "Treffer Eingang 600"
                let matchOut = ReviewCard.matchAmountClass -20m
                Expect.isTrue (has Colors.textPrimary matchOut) "Treffer Ausgabe"
                Expect.isTrue (has "font-medium" matchOut) "Treffer Ausgabe 500"
                Expect.isFalse (has "font-semibold" matchOut) "Treffer Ausgabe nicht halbfett"
            }
            test "Report: Ton der Zeile aus der Buchung, Text im Vorzeichen des Reports" {
                let incoming = Report.drillEntryAmountClass Money.Incoming
                Expect.isTrue (has Colors.successSoft incoming) "Eingang"
                Expect.isTrue (has "font-semibold" incoming) "Eingang 600"
                let outgoing = Report.drillEntryAmountClass Money.Outgoing
                Expect.isTrue (has Colors.textPrimary outgoing) "Ausgabe"
                Expect.isTrue (has "font-medium" outgoing) "Ausgabe 500"
                Expect.isFalse (has "font-semibold" outgoing) "Ausgabe nicht halbfett"
            }
        ]

        // budgeting-v6m3z: Ein Monat mit Erstattungsüberschuss ist kein Problem, Rot heißt auf der
        // Budget-Seite "im Minus" (ADR 0075). Der Balkenbetrag kennt deshalb nur eine Farbe.
        // budgeting-v6m3z, budgeting-r3wq8: der Betrag einer Bewegung ist neutral, das Vorzeichen sagt die
        // Richtung. Schrift wie `listAmountClass`, ohne Akzent.
        testList "Money.signedListAmountClass" [
            test "Eine Bewegung ist immer text-primary ohne Rollenfarbe, Schrift wie ein Listenbetrag" {
                let cls = Money.signedListAmountClass
                Expect.equal cls (Money.listAmountClass 0m) "wie der neutrale Listenbetrag"
                // budgeting-c6vn4 (Q2): der Name verspricht text-primary, also wird es geprüft.
                Expect.isTrue (has Colors.textPrimary cls) cls
                Expect.isFalse (has Colors.accent cls) cls
            }
        ]

        // budgeting-r3wq8: der Screenreader liest je Balken das Label mit Komma statt "·".
        testList "Stats.monthBarAriaLabel" [
            test "Der Name eines Balkens trennt mit Komma, sichtbar bleibt der Punkt" {
                let bar : Stats.MonthBar =
                    { Key = "2026-11-01"; Label = "November 2026 · 12,00 € · läuft noch"; MonthText = "Nov"; AmountText = "12"; Percent = 10; Running = true }
                Expect.equal (Stats.monthBarAriaLabel bar) "November 2026, 12,00 €, läuft noch" "vorgelesen"
            }
        ]

        testList "Stats.monthBarAmountClass" [
            test "Der Balkenbetrag ist immer text-secondary, nie Rot" {
                let cls = Stats.monthBarAmountClass
                Expect.isTrue (has Colors.textSecondary cls) cls
                Expect.isFalse (has Colors.error cls) cls
            }
        ]

        testList "Money.accountBalanceClass" [
            test "positiver Saldo ist nicht mehr grün" {
                for isActive in [ true; false ] do
                    let cls = Money.accountBalanceClass isActive 1250.40m
                    Expect.isFalse (cls.Contains "success") cls
                    Expect.isFalse (cls.Contains "error") cls
            }
            test "aktiv text-primary, inaktiv text-secondary" {
                Expect.isTrue (has Colors.textPrimary (Money.accountBalanceClass true 10m)) "aktiv"
                Expect.isTrue (has Colors.textSecondary (Money.accountBalanceClass false 10m)) "inaktiv"
            }
            test "negativer Saldo ist Rot, aktiv wie inaktiv" {
                for isActive in [ true; false ] do
                    let cls = Money.accountBalanceClass isActive -173.28m
                    Expect.isTrue (has Colors.error cls) cls
                    Expect.isFalse (has Colors.textPrimary cls) cls
            }
        ]

        testList "Table Ausrichtung" [
            test "cell: left, right, center ergeben die wörtlichen Klassen" {
                // Regression: `$"text-{a}"` stand nie als ganze Zeichenkette im Quelltext,
                // der Tailwind-Scan erzeugte `text-right` deshalb nicht und der Betrag
                // stand linksbündig, obwohl Align = Some "right" gesetzt war.
                Expect.equal (Table.cellAlignClass (Some "right")) "text-right" "right"
                Expect.equal (Table.cellAlignClass (Some "left")) "text-left" "left"
                Expect.equal (Table.cellAlignClass (Some "center")) "text-center" "center"
            }
            test "headerCell: left, right, center, Vorgabe links" {
                // Regression: gleiche Ursache wie bei cell (Tailwind-Scan findet kein `text-{a}`).
                Expect.equal (Table.headerAlignClass (Some "right")) "text-right" "right"
                Expect.equal (Table.headerAlignClass (Some "left")) "text-left" "left"
                Expect.equal (Table.headerAlignClass (Some "center")) "text-center" "center"
                Expect.equal (Table.headerAlignClass None) "text-left" "Vorgabe"
            }
            test "Table.fs enthält die Klassen wörtlich und kein $\"text-{ mehr" {
                let src = readDs "Table.fs"
                for c in [ "\"text-right\""; "\"text-left\""; "\"text-center\"" ] do
                    Expect.isTrue (src.Contains c) $"{c} steht nicht wörtlich in Table.fs"
                Expect.isFalse (src.Contains "$\"text-{") "interpolierte text-{..}-Klasse in Table.fs"
            }
        ]

        testList "Table Zellrollen" [
            test "Payee: primär 15px/14px, 500, text-primary" {
                let cls = Table.cellRoleClass Table.Payee
                for c in [ "text-[15px]"; "md:text-sm"; "font-medium"; Colors.textPrimary ] do
                    Expect.isTrue (has c cls) $"{c} fehlt: {cls}"
            }
            test "Datum: Mono 12px, 400, text-muted" {
                let cls = Table.cellRoleClass Table.DateCell
                for c in [ "font-mono"; "text-xs"; "font-normal"; Colors.textMuted ] do
                    Expect.isTrue (has c cls) $"{c} fehlt: {cls}"
            }
            test "Sekundär: 12px, text-secondary" {
                let cls = Table.cellRoleClass Table.Secondary
                for c in [ "text-xs"; Colors.textSecondary ] do
                    Expect.isTrue (has c cls) $"{c} fehlt: {cls}"
            }
            test "Gedämpft: 12px, text-muted" {
                let cls = Table.cellRoleClass Table.Muted
                for c in [ "text-xs"; Colors.textMuted ] do
                    Expect.isTrue (has c cls) $"{c} fehlt: {cls}"
            }
            // ledger-gssdy: die Zelle trägt den Ton der Buchung (ADR 0049 Nachtrag 2026-12-14).
            test "Betrag: rechtsbündig, Ton der Buchung aus Money" {
                let cls = Table.amountCellClass -5m
                Expect.isTrue (has "text-right" cls) cls
                Expect.isTrue (cls.Contains (Money.entryAmountClass Money.Outgoing)) cls
                Expect.isTrue (Table.amountCellClass 5m |> has Colors.successSoft) "Eingang grün"
                Expect.isFalse (Table.amountCellClass 5m |> has Colors.accent) "positiv ohne Akzent"
            }
            test "Kopfzelle: Mono 600 10px, gesperrt, text-muted, Höhe 42px" {
                let cls = Table.calmHeaderClass (Some "right")
                for c in [ "font-mono"; "font-semibold"; "text-[10px]"; "tracking-[0.12em]"; Colors.textMuted; "h-[42px]"; "text-right" ] do
                    Expect.isTrue (has c cls) $"{c} fehlt: {cls}"
            }
            test "Zeilenhöhe der ruhigen Tabelle ist 44px" {
                Expect.isTrue (has "h-11" (Table.calmRowClass false)) (Table.calmRowClass false)
            }
        ]

        testList "Statuskante" [
            test "Table.rowClass mit StatusEdge: 3px-Kante in Gelb als inset-Schatten, keine Spalte" {
                let on = Table.rowClass { Table.defaultRowProps with StatusEdge = true }
                let off = Table.rowClass Table.defaultRowProps
                Expect.isTrue (on.Contains ListRoles.statusEdge) on
                Expect.isFalse (off.Contains ListRoles.statusEdge) off
                Expect.isTrue (ListRoles.statusEdge.Contains "inset_3px_0_0_0") ListRoles.statusEdge
                Expect.isTrue (ListRoles.statusEdge.Contains "var(--color-attention)") ListRoles.statusEdge
            }
        ]

        testList "Container und PageHeader" [
            test "Container.fullClass hat keine Breitenbegrenzung, aber die Seitenränder von view" {
                Expect.isFalse (Primitives.Container.fullClass.Contains "max-w-") Primitives.Container.fullClass
                Expect.isTrue (Primitives.Container.fullClass.Contains "px-4 md:px-6") Primitives.Container.fullClass
                Expect.isTrue (Primitives.Container.viewClass.Contains "px-4 md:px-6") Primitives.Container.viewClass
                Expect.isTrue (Primitives.Container.viewClass.Contains "max-w-7xl") "view bleibt begrenzt"
            }
            test "PageHeader Calm: 20px, 600, ohne Verlauf und ohne md:text-4xl" {
                let cls = PageHeader.titleClass PageHeader.Calm
                for c in [ "text-xl"; "font-semibold"; "font-display"; Colors.textPrimary ] do
                    Expect.isTrue (has c cls) $"{c} fehlt: {cls}"
                Expect.isFalse (cls.Contains "gradient") cls
                Expect.isFalse (cls.Contains "md:text-4xl") cls
            }
            test "PageHeader Calm: Untertitel klein und gedämpft, Aktionen in derselben Zeile" {
                let sub = PageHeader.subtitleClass PageHeader.Calm
                Expect.isTrue (has "text-xs" sub && has Colors.textMuted sub) sub
                let box = PageHeader.containerClass PageHeader.Calm
                Expect.isFalse (box.Contains "flex-col") box
            }
            test "PageHeader Calm: Fußabstand mb-4 zur Liste (ledger-m23nz)" {
                Expect.isTrue ((PageHeader.containerClass PageHeader.Calm).Contains "mb-4") "mb-4"
                Expect.isFalse ((PageHeader.containerClass PageHeader.Standard).Contains "mb-4") "Standard unverändert"
            }
        ]
        testList "Button.callerSetsDisplay (design-system-qz7b6)" [
            test "ohne eigene Anzeige-Klasse bleibt inline-flex (Aufrufer setzt keine)" {
                Expect.isFalse (Button.callerSetsDisplay "") "leer"
                Expect.isFalse (Button.callerSetsDisplay "md:hidden") "nur Breakpoint-Klasse"
                Expect.isFalse (Button.callerSetsDisplay "mt-2 w-full") "ohne Anzeige"
            }
            test "hidden ohne Breakpoint verdrängt das konkurrierende inline-flex" {
                // Ursache des Handy-Fehlers: inline-flex gewann im erzeugten CSS gegen hidden.
                Expect.isTrue (Button.callerSetsDisplay "hidden md:inline-flex") "hidden md:inline-flex"
            }
            test "andere Anzeige-Klassen ohne Breakpoint verdrängen inline-flex ebenfalls" {
                Expect.isTrue (Button.callerSetsDisplay "block") "block"
                Expect.isTrue (Button.callerSetsDisplay "flex md:hidden") "flex"
            }
        ]
    ]

[<Tests>]
let allTests = tests
