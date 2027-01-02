# Styleguide — Visuelle Sprache, Tokens, Komponenten, Muster

> **Das ist das Gate.** Dieses Dokument ist die Single Source of Truth für alle
> UI-Entscheidungen in BudgetBuddy. Jeder neue Frontend-/UI-Task in **jedem** BC wird
> daran gemessen; abweichender View-Code (hartkodierte Farben, inline-Feliz statt
> DS-Komponente, eigene Muster) gilt als **Drift** und gehört korrigiert.
> Es kodifiziert *retroaktiv*, was bereits im Code lebt — es erfindet keine neue Sprache.
>
> **Quelle, nicht Kopie:** Implementierungsdetails (genaue Klassen, Props, Hex-Werte)
> stehen im Code und sind dort autoritativ. Dieses Dokument verlinkt die Quellen und
> beschreibt Bedeutung und Regeln — es dupliziert keine Details, die veralten.
>
> **Verwandt:** [`overview.md`](overview.md) (MVU-Architektur),
> [`src/Client/DesignSystem/`](../../src/Client/DesignSystem/) (Komponenten-API in den
> Komponenten und ihren Doc-Kommentaren).
>
> **Lebendes visuelles Gegenstück:** die In-App-Route **`/styleguide`** (erreichbar in
> der App, dezenter Link in den Einstellungen) rendert die **echten** DS-Komponenten und
> Tokens als Galerie — gegliedert wie dieses Dokument. Dieses Markdown bleibt der
> geschriebene Begleiter (Farbsemantik, „wann nicht", Voice, ADR-Muster); die Route
> zeigt das Aussehen live und kann per Konstruktion nicht driften
> (`src/Client/Components/Styleguide/View.fs`).

---

## 1. Visuelle Sprache: neon-on-dark

Das Look-and-Feel ist **neon-on-dark** — ein dunkler Grund mit hellen Neon-Akzenten und
dezentem Glow. Es trägt direkt das Vision-Ziel "Roman fühlt den Workflow als angenehmer
als YNAB-Web": die Oberfläche soll fokussiert, schnell und ein bisschen "cyber" wirken,
nicht wie eine generische Tabelle.

Die drei tragenden Mittel:

- **Dunkler Grund.** Flächen sind dunkel (`bg-surface-app` / `-card` / `-elevated` /
  `-input`), gestaffelt nach Tiefe. Neon-Farben wirken nur auf dunklem Grund.
- **Glow als Hervorhebung, nicht als Deko.** Glow-Shadows (`shadow-glow-*`,
  `text-glow-*`) markieren das Aktive/Wichtige — primäre CTAs, positive Beträge,
  fokussierte Karten. Glow ist sparsam: alles glüht = nichts glüht.
- **Mono-Font für Zahlen und Daten.** Beträge, Counts, technische Werte stehen in
  JetBrains Mono mit `tabular-nums`, damit Ziffern in Spalten sauber untereinander
  stehen. Fließtext in Outfit (`font-sans`), große Header optional in Orbitron
  (`font-display`).

Quelle der Tokens: [`src/Client/DesignSystem/Tokens.fs`](../../src/Client/DesignSystem/Tokens.fs)
(Modul-Header dort: *"Design tokens for the Neon Glow Dark Mode Theme"*). Die Tokens
spiegeln die CSS-Custom-Properties in `src/Client/styles.css` und die Tailwind-Config.

---

## 2. Farbsemantik

Eine Farbe, eine Bedeutung, auf jeder Seite (ADR 0087, Palette 2). Farbe wird nie dekorativ gewählt,
sie meldet eine Rolle oder einen Zustand. Braucht eine Ansicht eine neue Bedeutung, bekommt sie einen
neuen Token oder bleibt neutral. Die Werte stehen in `src/Client/styles.css` (`@theme`), die Klassen
in `Tokens.fs` (Module `Colors`, `Backgrounds`, `Borders`, `Glows`).

| Farbe | Bedeutung | Token |
|-------|-----------|-------|
| **Akzent** `#28d6df` | Hauptaktion (gefüllter Knopf, Text darauf `bg-app`), Auswahl/Navigation (Kante, Strich, Fläche), Textlinks, Fokusring und die Marke (Schriftzug „Buddy“) | `--color-accent`, `Colors.accent`, `Backgrounds.accent`, `Borders.accent`, `Colors.onAccent` (`--color-on-accent` = `bg-app`), `ListRoles.selectedRow` (gewählte Zeile mit offenem Detail: `selectedFill` und `selectedEdge`, ohne eigene Hover-Fläche; Regeln, Budget-Liste, Targets prüfen) |
| **Gelb** `#cdb27a` | braucht dich, kein Fehler: zu prüfen, fehlt, ohne Kategorie, unsicheres Duplikat, offene Aufgabe, über dem Target, ein Minus in Zu verteilen, das die noch offenen erwarteten Einnahmen decken (budgeting-wht0m; reicht ihre Summe nicht, bleibt es rot), auf der Karte eines Steckbriefs die Plakette „gekündigt“ und ein Termin in den nächsten 30 Tagen, ebenso im Detail und im Panel der Steckbriefe „gekündigt“ im Kopf, der nahe Termin im Termin-Block und in „Nächste Termine“ (dort mit „in N Tagen“ neben dem Datum) („läuft“ bleibt grau; Skizze der Steckbriefe, freigegeben von Roman am 15.12.2026, design-system-hcexn; Detail und Panel Entscheidung Roman im Review-Lauf 16.12.). Immer mit Wort daneben; Ausnahmen sind die Statuskante „zu prüfen“ an der Zeile einer ruhigen Liste, dort steht das Wort nur für Screenreader (Tabelle „Ruhige Listen“), und Buddys Gesicht, siehe unter der Tabelle | `--color-attention`, `Colors.attention`, `ListRoles.missing`, `ListRoles.statusEdge`, `ListRoles.statusEdgeWithAnchor` (Statuskante und Anker in einem Schatten); in der Tabelle eines Reports die Zelle eines Ausreißers: Fläche `surface-report-outlier`, Betrag `attention-soft` (`ReportTones.outlierCell`), „Gelb: deutlich über dem eigenen Ø.“ steht im Satz unter dem Kopf, in der Zelle für Screenreader „deutlich über dem Ø“ (budgeting-jjy6p). Im Report „Ausgabenentwicklung“ heißt Gelb: mehr ausgegeben als davor, Balken in `attention`, Beträge in `attention-soft` (`TrendTones`); die Überschrift „Mehr ausgegeben“ und das Pluszeichen sagen es in Worten (Entscheidung Roman 2026-12-26, budgeting-s0shb) |
| **Rot** `#fd4f75` | Fehler und Minus | `--color-error`, `Colors.error`, `Borders.error` |
| **Grün** `#5be479` | gelungen: Rückmeldung, alles erledigt; Geld da (Pille Verfügbar im Budget, Eingänge im Kassenbuch) in `success-soft` auf getönter Fläche; der Knopf „Verteilen“ im Budget getönt (budgeting-hv4t8); Betrag im Block Zu verteilen in `success` auf `success` 13 % (budgeting-xq9zb) | `--color-success`, `Colors.success`, `Glows.success`; `--color-success-soft` (`#78dc90`, Grün gedämpft), `Colors.successSoft`; Pillen-Flächen `--color-pill-success-fill` (`#192831`, 11 % `success` auf `bg-card`) und `--color-pill-error-fill` (`#2d1831`, 12 % `error` auf `bg-card`) in `Money.availablePill`; getönt `--color-distribute-fill` (`#214b37`, 20 % `success` auf dem grünen Block) über `Backgrounds.distributeFill` in `Button.SuccessTint`, Schrift darauf nur `success-soft` (budgeting-hv4t8, vorher gefüllt, design-system-y63wj, ADR 0087 Nachtrag 2026-12-14). Im Report „Ausgabenentwicklung“ heißt Grün: weniger ausgegeben als davor, Balken und Beträge in `success-soft` (`TrendTones`) unter „Weniger ausgegeben“; die Differenz aller Ausgaben bleibt neutral, Rot gibt es dort nicht (Entscheidung Roman 2026-12-26, budgeting-s0shb) |
| **Blau** `#7ab8ff` | Hinweis | `--color-info`, `Colors.info` |
| **Akzent als Rand und Schrift ohne Füllung** | nur `Button.fab` im ruhigen Zustand: „+ Buchung“, wenn die Ansicht schon eine Hauptaktion hat (§7.14) | `Borders.accent`, `Colors.accent` |
| **Vermögen** `#4a63b5`, `#a98be0` | im Report „Vermögen“ die Segmente der Balken und die Farbfelder der Kacheln: „Im Budget“ und „Außerhalb“ (ledger-xk67j). Nur Flächen, nie Schrift; Name und Betrag stehen daneben | `--color-wealth-budget`, `--color-wealth-outside`, `WealthTones` |
| **border-strong** `#6a6c86` | Rand, der ein Bedienelement erkennbar macht (Eingabefeld, Auswahlfeld, Knopf ohne Füllung) | `--color-border-strong`, `Borders.strong` |
| **Rückfrage** `#c9a7ff` | eine Frage an einen Nutzer (ledger-p2hd0): das Flag-Symbol, immer mit Text daneben („an Lena“, „an dich“, Vorleser „Frage an Lena“), dazu Rand (40 %) und Tönung (10 %) des Blocks „Lena fragt dich“ im Detail. Nie Schrift. Eine feste Farbe, keine Einstellung | `--color-question`, `Icons.Question`, `Badge.questionMark`, `Detail.question`, `ReviewCard.questionNote` |

**Buddys Gesicht** (design-system-de2yr, design-system-jynde, ADR 0087 Nachträge 2026-12-31) zeigt in der Navigation (Leiste
unten, Rail und Seitenleiste) und im Flug den Budgetstatus des laufenden Monats mit denselben Bedeutungen: Grün lächelt (nichts überzogen, kein Target offen), Gelb schaut
neutral (überzogen und Zu verteilen reicht, erwartete Einnahmen decken das Minus, oder einem Target fehlt Geld), Rot ist traurig (Zu verteilen ist im Minus oder
reicht nicht, auch nicht mit den erwarteten Einnahmen). Dort dürfen Gelb und Rot ohne Wort daneben stehen: der Mund trägt die Bedeutung mit, und Zahl und Wort stehen auf
Übersicht und Budget. Die Farben kommen aus den Bildern der Marke, nicht aus den Tokens.

**Erwartete Einnahmen** (budgeting-sctz7, budgeting-wht0m, ADR 0127): Die Marke einer Zeile in der Karte der Einstellungen ist
„offen“ in Gelb, „am <Tag>. gekommen“ in Grün und „ausgeblieben“ in Rot, immer als Wort. Deckt die offene Summe ein Minus in
Zu verteilen, steht jeder Betrag, der sonst rot wäre, gelb: Block im Budget-Kopf (`Button.waitingFigure`), Karte Monat und
die Zeile „Erwartete Einnahmen decken das Minus“ in „Zu tun“, „Noch offen“ in „Minus ausgleichen“, „Zu verteilen danach“ und
„Zu verteilen jetzt“ sowie die Zeile „Zu verteilen“ beim Verschieben. Die Regel ist überall `minusVerdict`. Wo neben dem
Betrag kein sichtbares Wort steht, sagt es der Vorleser (`Money.coveredWord`): das Minuszeichen bleibt, nur das Urteil ist
die Farbe. Den Satz dazu zeigen Übersicht, Budget-Kopf und „Minus ausgleichen“.

Flächen (`bg-*`), Textstufen (`text-*`), `border` und `border-subtle` bleiben neutral. Neutral sind auch die drei Tönungen
der Report-Tabelle (`ReportTones`): `surface-report-running` (Zelle im laufenden Monat), `surface-report-total`
(Summenzeile) und `surface-report-total-running` (beides zugleich); sie heben nur hervor und melden keinen Zustand. Orange, Pink,
Lila und `calm-violet` gibt es nicht mehr, mit einer Ausnahme: `wealth-outside` (`#a98be0`) als Fläche im Report „Vermögen“,
nie als Schrift, Rand oder Zustand; `npm run guard:tokens` meldet sie überall unter
`src/Client/` (Muster `entfallene-farbe`).

**Kontrast** (WCAG 2, `scripts/contrast-guard.test.mjs`): Text und jede Rollenfarbe mindestens 4,5:1
gegen `bg-card`, `bg-elevated` und `bg-hover`; `border-strong` und die Farbe der Rückfrage mindestens 3:1;
`wealth-budget` und `wealth-outside` mindestens 3:1 gegen `bg-card` und `bg-elevated`; der
Text auf dem Akzent mindestens 4,5:1; auf `surface-hover-strong` (`Backgrounds.hoverStrong`, „Später“ eingerastet)
steht nur `text-primary`, mindestens 4,5:1, dazu beim Hover eines Budget-Gruppenkopfs sein Pfeil in `text-secondary`
(5,5:1, design-system-r7e1m) und die Zeile unter der Maus oder per Pfeiltaste markiert in einer Auswahlliste, die ihre
Farben umsetzt (Abschnitt „Auswahl“, design-system-wvcej). Die beiden Pillen-Flächen tragen je nur eine Schriftfarbe: auf
`pill-success-fill` steht nur `success-soft`, auf `pill-error-fill` nur `error`, je mindestens 4,5:1 (`text-muted` fiele auf
der grünen Fläche darunter, deshalb kein Präfix `surface-`). Der Text auf dem Grün (`on-accent` auf `success`) hat
mindestens 4,5:1, `success-soft` auf der Fläche von „Verteilen“ (`distribute-fill`, `Button.SuccessTint`) ebenso. Ein neuer Farbwert, der das unterschreitet, macht `npm run test:scripts` rot.

**Praktische Konsequenzen:**

- Geld als **Einzelbetrag mit Gewicht** (Hero-Saldo, Kennzahl): positiv Grün
  (`Presets.moneyPositive`), negativ Rot (`Presets.moneyNegative`). `Money.view` setzt das anhand des
  Vorzeichens. Nicht manuell überschreiben. Der **Kopf des Buchungs-Details** (`Detail.amount`, `Detail.amountButton`)
  und der Betrag der Karte im Durchgehen (`ReviewCard.amount`) folgen dem Ton der Buchung: ein Eingang in `success-soft`
  Mono 600 mit „+“, eine Ausgabe neutral Mono 500 in `text-primary` (ADR 0049 Nachtrag 2026-12-14, ledger-gssdy).
- Geld **in Listen und Tabellen**: neutral, siehe „Ruhige Listen“ unten (ADR 0049). Ausnahme: in Buchungslisten steht
  ein Eingang einer Buchung Mono 600 in `success-soft` mit „+“ (Ton aus `Money.entryTone`, ADR 0049 Nachtrag
  2026-12-14). Ausnahme ebenso: im Report „Ausgabenentwicklung“ steht eine Differenz gelb (mehr ausgegeben) oder grün
  (weniger), budgeting-s0shb.
- Die **Summe einer Auswahl** (Summenzeile, Leiste unten, Zusammenfassung im Panel) ist neutral in `text-primary`, auch
  wenn sie groß steht: sie fasst zusammen und meldet keinen Zustand (`MultiSelect.amountClassName`, ledger-cnaz3).
- **Kontostände** sind neutral und nur negativ Rot, auch im Fließtext: im Kopf des Kassenbuchs am PC über
  `Money.balanceInline` (ledger-cnaz3), im Feld „Konto“ am Handy groß rechts vor dem Pfeil über
  `Input.selectFieldWithAmount` (ledger-gssdy), in der Übersicht im Panel des Kassenbuchs 28 px auf 34 px über
  `Detail.overviewBalance` (ledger-rd7gb).
- Die **Kacheln „Eingänge im …“ und „Ausgaben im …“** in der Übersicht im Panel des Kassenbuchs sind keine
  Einzelbeträge mit Rot und Grün: Eingänge stehen in `success-soft` mit „+“, Ausgaben neutral in `text-primary` mit „-“,
  wie in der Liste (`Detail.overviewTileAmount`, ledger-rd7gb).
- Gewinn/Verlust einer Position: Plus `success-soft`, Minus Rot, auch in der Liste der Positionen (ledger-qj7tk, Skizze
  freigegeben).
- Hauptaktion einer Ansicht: Akzent gefüllt (`Button.primary`, `Button.hero`). Je Ansicht höchstens eine.
- Sekundär/Abbrechen: neutral mit Rand `border-strong` (`Button.secondary`), auch im Hover. Im Fuß eines
  Formulars neben der Hauptaktion steht „Abbrechen“ ohne Füllung (`Button.Outline`, §5).
- Navigation und Ausgewähltes: Akzent als Kante, Strich oder Fläche (aktiver Nav-Punkt, aktiver Tab,
  gewählte Zeile).
- Fokusring: Akzent, 2 px (`*:focus-visible` in `styles.css`), wie im Prototyp. Eingabefelder zeigen den Fokus mit Rand im Akzent und einem Ring im Akzent mit 30 % Deckkraft (Roman, 2026-11-08). Ein ungültiges Feld zeigt mit Fokus Rand und Ring stattdessen in `error`, der Fehler schlägt den Akzent (`input-invalid-edge`, `select-invalid` in `styles.css`); bei Tastaturfokus ist der Ring 3 px breit wie der Akzentring gültiger Felder.
- Textlinks im Akzent: ein Link gilt als Navigation (Roman, 2026-11-08).
- Die Marke (Schriftzug „Buddy“) steht im Akzent. Das ist die einzige Stelle, an der der Akzent nicht Aktion, Auswahl, Link oder Fokus heißt (Roman, 2026-11-08). Das Zeichen der Marke (`brandMark`) hat keinen Rand (Roman, 2026-12-18, ADR 0087).
- Löschen/Zerstörendes: Rot (`Button.danger`, `Modal.confirmDanger`).
- Eine gesperrte Bank steht an zwei Orten in zwei Farben (Entscheidung Roman, 2026-12-12, banking-import-zm271): im
  Ergebnis eines Laufs (Sheet „Abrufen“) ist „nicht abgerufen“ ein Fehlschlag dieses Laufs und rot, die Karte der Bank
  in den Einstellungen zeigt den dauerhaften Zustand „Gesperrt“ in Gelb (braucht dich). Kein eigener Ton dafür.
- Glow nur an der Hauptaktion und an Rückmeldungen.
- Text-Tonwerte über `Colors.textPrimary/Secondary/Muted`, nicht über Rollenfarben.

### Ruhige Listen (ADR 0049)

Gilt für Listen und Tabellen mit wiederkehrenden Zeilen (Kassenbuch, Import, Regeln, die Bewegungslisten
der Budget-Historie).
Vorbilder sind das Kassenbuch und der Abschnitt 8a in `/styleguide`. In jeder Zeile ist Farbe ein Signal, keine
Dekoration: höchstens ein farbiger Akzent pro Zeile, und der meldet einen Zustand.

Trägt eine Zeile zwei Zustände zugleich, zeigen beide ihre Farbe, jeder mit Wort oder Betrag: etwa Rot
am Verfügbar-Betrag im Minus und `fehlt` in Gelb (gilt im Budget nicht mehr, dort „überzogen“, budgeting-c9z7h).

Eine ausgegraute Zeile (passt nach einer Änderung nicht mehr zum Filter, `.filtered-out-text`) steht mit allen Texten in
`text-muted` bei voller Deckkraft, auch der grüne Betrag eines Eingangs (ledger-gssdy); gelbe Hinweise („zu prüfen“,
„Keine Kategorie“, `text-attention`) und Symbole wie das Flag einer Rückfrage behalten ihre Farbe (Roman, 2026-11-12).

In Buchungslisten (Kassenbuch am PC und am Handy, Buchungen einer Kategorie im Budget-Inspektor, Buchungen eines Betrags
im Report, Neueste Buchungen auf der Übersicht, Durchgehen) kommt der Ton eines Betrags aus der Buchung selbst
(`Money.entryTone`): Eingang, Ausgabe oder neutral (0, gelöscht). Maßgeblich ist der Betrag der Buchung, nicht das
angezeigte Vorzeichen: im Report steht eine Erstattung in einer Kategorie als Minus und ist grün. Trägt eine Zeile
zugleich die Statuskante „zu prüfen“, zeigen beide ihre Farbe (ADR 0049 Nachtrag 2026-12-14).

| Element | PC | Handy |
|---------|----|-------|
| Payee | Inter 500 14px `text-primary` | Inter 500 15px `text-primary` |
| Betrag | Mono 500 14px `tabular-nums` `text-primary`, rechtsbündig, Ausgaben mit „-“; in Buchungslisten Eingänge Mono 600 in `success-soft` mit „+“ (Ton aus `Money`, ADR 0049 Nachtrag 2026-12-14); Summen und Bewegungen zwischen Kategorien neutral, auch positiv mit „+“ | Mono 15px, sonst gleich |
| Datum | Mono 400 12px `text-muted`; bei Sortierung nach Datum nur in der ersten Zeile eines Tages, sonst in jeder Zeile | vorn in Zeile 2 jeder Zeile, bei jeder Sortierung |
| Kategorie | 12px `text-secondary`; „Keine Kategorie“ Gelb; „außerhalb des Budgets“ `text-muted` (`ListRoles.muted`, ledger-hhgab) | gleich; hat in Zeile 2 Vorrang vor dem Memo, kürzt erst bei 62 % der Zeile, nie unter 72 px, außer eine Rückfrage oder ein Zustandswort braucht den Platz (`ListRoles.mobileCategory`, ledger-gssdy): dann darf sie weiter schrumpfen (`ListRoles.mobileCategoryYielding`), damit alles und „zu prüfen“ auch bei 320 px im Bild bleibt; das Konto in „Alle Konten“ kürzt in beiden Fällen als letztes (`ListRoles.mobileAccountLastResort`) |
| Memo | 12px `text-muted`, eine Zeile | gleich; startet mit Breite 0 und nimmt nur den Rest (`ListRoles.mobileMemo`) |
| Zu prüfen | 3px-Kante Gelb links, ohne sichtbares Wort; „zu prüfen“ steht als `sr-only` in der Zeile (seit ledger-cnaz3, Prototyp Version 17). Mit Anker trägt die Zeile beide Kanten in einem Schatten, Gelb außen, Akzent innen (`ListRoles.statusEdgeWithAnchor`) | 3px-Kante Gelb links |
| Tagesgrenze | kein Kopf, keine Tagessumme; bei Sortierung nach Datum 1px-Linie `border` über der ersten Zeile jedes Tages außer der obersten (`ListRoles.dayLine`, `Table.calmDayRow`; ledger-t7k2w, ADR 0049 Punkt 8) | keine, die Liste ist flach |
| Spaltenkopf | Mono 600 10px, `letter-spacing:.12em`, `text-muted`, Höhe 42px | entfällt |
| Zeilenhöhe | 44px | zweizeilig, `padding:11px 16px` |
| Kontostand | `text-primary` (aktiv) oder `text-secondary`; negativ Rot | gleich |

Die Budget-Liste hat drei Besonderheiten:

- **Verfügbar als Pille:** Die Spalte Verfügbar zeigt ihren Zustand immer (`Money.availablePill`): Geld da Grün
  gedämpft, 0 Grau, Minus Rot, auf getönter Fläche. Eine überzogene Zeile trägt dazu „überzogen“ in Rot, eine
  nicht überzogene mit Fehlbetrag „fehlt“ in Gelb; beides zusammen kommt nicht vor. Gruppensummen bleiben neutral.
- **Dritte Zeile am Handy:** Die Kategorie-Zeile trägt das Target als dritte Zeile. Sie hat dieselbe
  Klasse wie die zweite (`ListRoles.mobileLine2`) und fehlt, wenn es weder Target noch Status gibt.
  Das Target steht in `truncate min-w-0`, der Status (überzogen, fehlt, pausiert) in `shrink-0 whitespace-nowrap`:
  wird es eng, kürzt das Target und nie der Status. Der Status ist „überzogen“ (Rot, `ListRoles.overdrawn`) oder
  „fehlt“ (Gelb, `ListRoles.missing`), nie beides. Target und pausiert stehen in `ListRoles.secondary`. Die Beträge der zweiten Zeile tragen
  `tabular-nums`. "erfüllt" steht nicht in der Liste, nur im Tab Target.
- **Dichte Zeile am PC:** Die Zeile misst 40 px (`ListRoles.denseRowHeight`), der Gruppenkopf 40 px mit Fläche
  `bg-hover`, Linien `border`, Name 15 px halbfett in einer Zelle über Kategorie und Target und den Summen der Gruppe, er klappt die Gruppe ein (am Handy
  48 px; `ListRoles.budgetGroupHead`, `budgetGroupName`, `budgetGroupSum`; budgeting-c9z7h). Die Spalte Target bleibt einzeilig: Betrag in Mono, Rhythmus als eigener Span in Inter,
  dahinter pausiert in `ListRoles.secondary`. Der Name kürzt zuerst. Erst wenn ihm neben dem Status
  („überzogen“ oder `fehlt`) weniger als 80 px blieben, rückt der Status in eine zweite Zeile, die Zeile wird dann höher.

#### Auswahl (Picker, `searchableSelect`)

Auswahllisten sind wiederkehrende Zeilen und folgen derselben Ruhe (design-system-zahv9).
Gemeinsame Bausteine in `DesignSystem/PickerParts.fs`, benutzt von `CategoryMultiSelect`
(Popover, Mehrfach) und `CategoryPicker` (Einfach, Popover und Sheet).

| Element | Regel |
|---------|-------|
| Zeile | einzeilig, Name `ListRoles.primary` (15px Handy, 14px PC, 500) mit `truncate`, Betrag rechts in fester Breite |
| Zeile unter der Maus oder per Pfeiltaste markiert | Fläche `surface-hover-strong` über `RowHover.popoverRow` (1,24:1 auf `surface-elevated`, `surface-hover` hätte dort 1,05:1), beides sieht gleich aus. Auf der Fläche steht Gedämpftes in `text-secondary`, ein Minus in `text-primary` (das Vorzeichen bleibt) und der Rand des Kästchens in `text-secondary`, weil `text-muted` (3,9:1), `error` (4,2:1) und `border-strong` (2,7:1) dort zu wenig Kontrast haben. Gewählt zeigt allein der Haken im Akzent. In der Mehrfachauswahl schaltet ein Klick überall auf der Zeile. Gilt für `CategoryPicker`, `PayeePicker` und `CategoryMultiSelect`, `FilterPopover.menuItem` nimmt dieselbe Fläche. Hover auf Karten (`surface-card`) bleibt `surface-hover` (design-system-wvcej) |
| Gruppenkopf | `ListRoles.groupHeader`; „Alle Kategorien“ steht im Sheet nur über „Vorgeschlagen“ oder „Zuletzt verwendet“, nicht bei Suche |
| Verfügbar-Betrag | `Money.available`: Mono 500, `tabular-nums`, kein Glow; positiv `text-primary`, 0 `text-muted`, negativ Rot; auf der markierten Zeile umgesetzt (oben) |
| Zu verteilen | Optional erste Zeile im Kategorie-Picker (`ToBeBudgeted`), mit Betrag rechts in `Money.available`; die Suche findet sie. Gewählt liefert sie `ChoseToBeBudgeted`. Wer die Prop nicht setzt, sieht die Zeile nicht |
| Suchfeld | `Input.Small`: 16px unterhalb `md`, 14px ab `md`, 36px hoch, ein Fokusrand |
| Footer | „Zurücksetzen“ Ghost, „Übernehmen“ kompakt ohne Glow, einzeilig; Zahl nur bei Auswahl („Übernehmen (3)“) |
| Kategorienauswahl eines Reports | `Report.categoryFilter`: Kategorie in `ListRoles.primary`, abgewählt in `text-muted`; die Gruppe in derselben Größe halbfett (Report-Variante, Skizze budgeting-jjy6p Board E); „Alle“ und „Keine“ als `Button.quietAccentLink` |

`searchableSelect` gliedert Optionen der Form „Gruppe: Name“ nach Gruppen (Kopf wie oben,
Zeile nur mit dem Namen); die Suche findet Gruppe und Name. Texte deutsch („Suchen…“,
„Keine Treffer“).

Kategorie-Picker mit Einfachauswahl (`DesignSystem/CategoryPicker.fs`, design-system-gffps): ein
Inhalt, zwei Hüllen. Für „Kategorie setzen“ einer Mehrfachauswahl gibt es ohne Haken `selectionPopover` (über der
Leiste unten, öffnet nach oben) und `selectionPopoverInPanel` (in der Zusammenfassung im Panel, öffnet nach unten und
rückt ins Bild); beide zeigt `/styleguide` nebeneinander. Am PC `CategoryPicker.popover` (Mechanik von `FilterPopover`, 460px breit),
am Handy `CategoryPicker.sheet`. Aus einem offenen Sheet heraus ersetzt `CategoryPicker.sheetContent` den
Inhalt des Sheets und führt nach der Wahl dorthin zurück (§7.15): Sheet einer Regel, Neue Buchung, Kategorie und
Split im Buchungs-Detail, Geld verschieben im Budget. Aufbau von oben: Suchfeld,
Zeile „Ohne Kategorie“, Abschnitt „Vorgeschlagen“ zum Payee (höchstens drei, kein „Zuletzt
verwendet“), „Alle Kategorien“ nur darunter und nicht bei Suche, Gruppen mit Available rechts
(`Money.available`), optional eine Stand-Zeile. Ein Klick übernimmt
sofort, es gibt kein „Übernehmen“. Pfeile bewegen, Enter wählt, Esc schließt nur den Picker.
Ohne Kategorien-Liste ersetzt ein Hinweis die Zeilen (`LoadState`): „Kategorien werden geladen“ mit
Spinner, nach einem Fehler „Kategorien konnten nicht geladen werden“ mit dem Knopf „Erneut versuchen“.
Beim Nachladen mit vorhandener Liste bleibt der Picker unverändert.
Für die Konten gilt dasselbe über `AccountsLoad` (ledger-vq2g8): im Abschnitt „Übertrag auf Konto“ steht
„Übertrag-Ziele werden geladen“ mit Spinner oder „Übertrag-Ziele konnten nicht geladen werden“; die Kategorien bleiben.
Ziel einer Split-Zeile (design-system-bym4m): derselbe Picker mit `Accounts` (Kassenbuch und Import). Unter
den Kategorien steht der Abschnitt „Übertrag auf Konto“ mit Zeilen „→ Name“, die Suche läuft über beides,
das Präfix „Konto:“ zeigt nur die Konten. Konten stehen nie unter „Vorgeschlagen“ oder „Zuletzt verwendet“,
ein Ladehinweis lässt sie wählbar. Ohne `Accounts` zeigt der Picker keine Konten. Es gibt keinen eigenen
Konto-Picker und kein Sync-Symbol am Ziel-Feld.
`CategoryPicker.CategoryChangeCard.view` ist die Karte „Budget nach dem Wechsel“ (alter Wert
durchgestrichen und gedämpft, Pfeil, neuer Wert), eine leere Liste rendert nichts. Beide stehen
in `/styleguide` unter „26. Kategorie-Picker (Einfachauswahl)“, dort auch `sheetContent` in einem Sheet.
Im Buchungs-Detail öffnet `Detail.pickerArrow` (Pfeil `›` rechts an der Kategorie-Zeile, `Detail.fieldRowWith`
macht die ganze Zeile klickbar) den Picker: am PC `CategoryPicker.popoverInPanel` (Breite des
Panels abzüglich Rand), am Handy ersetzt `sheetContent` den Inhalt des Detail-Sheets. Sitzt der Auslöser im Scrollbereich des
Panels (Tab Geld), nimmt man `CategoryPicker.popoverInPanelRevealed`: es rückt beim Öffnen ins Bild und
nimmt die volle Breite des schon eingerückten Inhalts. Der Pfeil ist bei gesperrten Buchungen
gedämpft (`opacity-40`), ohne Wirkung und nennt den Grund im Tooltip. Beide Zeilen stehen in
`/styleguide` bei „Detail: Felder“.
Der Betrag im Detail ist `Detail.amountButton` (Betrag mit Pfeil `›`, öffnet „Betrag“, der
Name nennt Aktion und Betrag); solange ein Aufruf läuft, ist er `aria-disabled`, ohne Hover, der Pfeil
gedämpft (`opacity-40`). Solange daneben eine andere Eingabe offen ist (Memo im Panel am PC, ledger-t5qsd), ist der ganze
Knopf gedämpft und nennt den Grund als `title` (`lockedHint`: „Erst das Memo speichern oder abbrechen“), ebenso „Aufteilen“
(`rowAction`) und die Payee-Zeile (`Detail.fieldRowHeld`: Wert in `text-muted`, damit er lesbar bleibt, Pfeil gedämpft, „alle zeigen“ bleibt; bei einer
aufgeteilten Buchung auch die Kategorie). Der Grund steht dort nur im `title`, ohne Zeile darunter, weil das offene Feld mit
„Speichern“ und „Abbrechen“ danebensteht. Ist der Betrag gesperrt, steht `Detail.amountLocked`: der Betrag ohne Knopf, der
Grund darunter. Beide stehen in `/styleguide` bei „Detail: Betrag im Kopf“. Seit ledger-zfj78 steht der Betrag in
`Detail.amountRow` unter dem Kopf mit dem Payee (`Detail.titleHead`, im Sheet der Kopf von `BottomSheet.view`), rechts
der Prüfstand (`Detail.reviewStatus`: „zu prüfen“ in Gelb, „geprüft“ in Grün, 12 px).
Für die Auswahl-Leiste (Aktion „Kategorie setzen“, ledger-w29y6) gibt es zwei Varianten ohne
markierte Zeile, denn mehrere Buchungen haben keine gemeinsame aktuelle Kategorie: der Picker
öffnet immer ohne Haken, auch bei „Ohne Kategorie“. Am PC `CategoryPicker.selectionPopover`
(`FilterPopover.viewAbove`: öffnet über dem Auslöser, rechtsbündig mit ihm, weil die Leiste
fest am unteren Bildschirmrand sitzt), am Handy `CategoryPicker.selectionSheet` mit der
Unterzeile „n Buchungen · Summe“. Beide stehen in `/styleguide` unter „26. Kategorie-Picker
(Einfachauswahl)“.

Datumsfeld (`DesignSystem/DateField.fs`, design-system-m7z9q): Textfeld „TT.MM.JJJJ“ in
`Input.Small`-Maßen, immer deutsch, daneben ein Kalender-Knopf für den nativen Kalender.
Ungültige Eingabe zeigt den Fehlerzustand mit dem Hinweis „Datum als TT.MM.JJJJ“ und sperrt
„Übernehmen“ (`PickerParts.applyButtonWhen`). `ReadOnly` (budgeting-g2ty9) entspricht `Input.ReadOnly`:
Textfeld `readOnly`, Kalender-Knopf `aria-disabled`, beide behalten den Fokus, gedämpft
(`opacity-60 cursor-default`), etwa solange ein Speichern läuft. `Disabled` setzt `disabled`, gedämpft
(`opacity-50 cursor-not-allowed`). In beiden Zuständen hat der Kalender-Knopf kein Hover. `Id` geht an das
Textfeld, damit ein Label per `for` darauf zeigt (`Input.groupFor`, §5; „Ab (Stichtag)“ der Karte ING mit einer Id je
IBAN, banking-import-gc66m); `None` ohne Id. Der Aufrufer meldet `Invalid` aus seinem Zustand, nie fest `false`: wer
`InvalidDate` verwirft, zeigt keinen Fehlerzustand und speichert still den alten Wert. `Text` (factsheets-n5b2z) ist der
getippte Text, mit dem das Feld beginnt, wenn es neu entsteht (`initialText`): Wer `InvalidDate` hält, gibt ihn mit,
sonst leert ein neu gezeichnetes Feld die Eingabe (Kategorie-Auswahl am Handy, Seitenwechsel); `None` beginnt mit dem
Text des Werts. Den Hinweis „Datum als TT.MM.JJJJ“ zeigt das Feld selbst, die Feldgruppe nicht noch einmal; mit `Id`
trägt er die Id `hintId` und hängt am `aria-describedby` des Textfelds, rot ist das Feld dann mit `aria-invalid`.
`Flagged` (factsheets-n5b2z) ist der Fehlerzustand ohne eigenen Hinweis: roter Rand und `aria-invalid`, die Meldung steht
beim Aufrufer, etwa an der Feldgruppe („läuft bis“ eines Steckbriefs mit einem Jahr außerhalb 1900 bis 2999), und hängt
über `DescribedBy` (wie bei `Input.text`) am Feld. Wer an der Gruppe eine Meldung zeigt, setzt `Flagged`; den Hinweis
gibt es nur bei `Invalid`. Die Zeichen rechnet `fieldMarks`. Zu sehen in `/styleguide` Abschnitt 8a.

- Kein Glow in Listen, keine violetten Kategorien, keine roten Ausgaben.
- Herkunfts- oder Spiegel-Badges gehören in Detail und Historie, nicht in die Zeile.
- Listen-Seiten bekommen einen schlanken Kopf ohne Gradient-Titel und füllen die Breite.
- Rückmeldungen auf Aktionen (Wisch-Geste, Toast, Leiste, Feld) dürfen leuchten.

> **Harte Regel (siehe `.claude/rules/design-tokens.md`):** keine Standard-Tailwind-Farben
> (`red-*`, `green-*`, `blue-*`, `gray-*`, …), keine hartkodierten Hex-Werte
> (`bg-[#…]`, `text-[#…]`), keine inline `style.color`. Immer die semantischen Tokens.
>
> **Durchsetzung:** `npm run guard:tokens` (`scripts/token-guard.mjs`, läuft in
> `npm run test:scripts`; baut den Client einmal, `scripts/run-guards.mjs`) scheitert bei Hex- und rgb-Arbitrary-Werten, Standard-Tailwind-Farben,
> `style.color`/`backgroundColor`/`borderColor`/`fontSize` und `text-[Npx]` in jeder `.fs` unter
> `src/Client/`. Nur die Definitionsschicht `src/Client/DesignSystem/` darf Treffer haben, und
> nur mit Eintrag samt Grund in `scripts/token-guard-exceptions.json`. Feature-Code darf keinen
> Treffer haben: fehlt ein Wert, kommt er zuerst als Token ins Design-System.

### Monatsbalken

`Stats.monthBars` (Tab Historie): Der Betrag unter dem Balken steht immer in `text-secondary`. Überwiegen in
einem Monat die Erstattungen, steht er mit Plus da ("+85") und nicht in Rot: Rot heißt
"im Minus". Über den Balken liegt eine Wertzeile fester Höhe in `font-mono`. Maus, Tipp oder Tab-Taste wählen
einen Balken, die Zeile zeigt dann Monat und genauen Betrag über die ganze Breite (läuft nie über den Rand,
nimmt keinen Tipp an), der Balken wird etwas heller und sein Monatsname steht in `text-primary`, damit auch
ein flacher Balken die Wahl zeigt. Kein Fokus-Ring, die Wahl zeigt den Fokus. Ohne Auswahl bleibt die Zeile
leer. Das `li` ist ein reines Listenelement, den Fokus trägt ein inneres Element mit `role "img"` und
`aria-label`; vorgelesen wird das Label mit Komma statt "·". Die Vorrangregel (Maus vor Fokus vor
Vorwahl) steht in `styles.css` an einer Stelle.

`Stats.sparkBars` (Mini-Balken, Seite Targets prüfen, budgeting-c4ve4): 12 Balken ohne Beschriftung in einer
Listenzeile, die Reihe füllt die Höhe ihres Elternelements (am PC 32 px in einer Spalte von 132 px, am Handy
28 px über die volle Breite), Ecken 2 px (`rounded-[2px]`, nicht `rounded-sm`, das hier 8 px ist), Abstand am Handy
4 px und ab einem Container von 840 px (dieselbe Grenze, an der die Zeile auf vier Spalten wechselt) 3 px wie in
der Skizze, jeder Balken mindestens 2 px hoch. Die Höhe ist relativ zum größten
Wert aus Monatsausgaben und Monatswert des Targets (`checkBars` in `Shared.Budgeting`). Farben: über dem
Monatswert `bg-attention` (ADR 0082 Punkt 6, ohne Spielraum; Gelb: braucht dich), gezählt und nicht darüber gedämpft
`bg-text-muted/45`, vor der letzten Änderung (nicht gezählt) dunkler `bg-text-muted/15`. Bei einem Target liegt
eine gestrichelte Linie in `text-primary/60` auf Höhe des Monatswerts. Für den Screenreader ist die Reihe ein Bild
mit zusammengefasstem `aria-label` ("Ausgaben der letzten 12 Monate, 11 über dem Target"), die Balken sind
verborgen, es gibt keinen Tab-Stopp. Gelb steht hier für
„braucht dich“ wie überall. `Stats.sparkBarsLabelled` ist dieselbe Reihe groß im Panel (56 px
Balken, Ecken 3 px), darunter die Monatskürzel in Mono klein. `Stats.sparkBarsPlaceholder` steht beim Laden an ihrer Stelle, mit denselben Ecken von 2 px.

`Stats.stackedMonthBars` (Report „Vermögen“, ledger-xk67j, Skizze `design/skizzen/ledger-xk67j/`): je Stichtag eine Säule
aus zwei Segmenten, im Budget unten (`wealth-budget`), außerhalb darüber (`wealth-outside`), 2 px Abstand, außen 4 px
gerundet, 180 px hoch am Handy, 240 px ab `md`. Links die Skala mit runden Schritten in Mono 11 px, sie beginnt bei 0. Ist
eine Summe negativ, beginnt sie unter 0 und das Segment hängt von der Nulllinie nach unten. Der gewählte Balken steht auf
`surface-elevated` über die ganze Spalte, sein Name im Akzent und halbfett; der laufende trägt „läuft“. Bei mehr als zwölf
Monaten steht in dieser zweiten Zeile am ersten Balken und an jedem Januar das Jahr (auch statt „läuft“). Am Handy steht bei
zehn bis zwölf Balken jeder zweite Name und der gewählte, darüber jeder dritte, vom Januar an gezählt, dazu der erste und der
gewählte; Texte haben dann drei Balken Abstand, der gewählte räumt die Namen neben sich, das Jahr am Januar bleibt. Weil ein Balken dort schmaler ist als ein Finger, stehen
am Handy bei mehr als zwölf Balken rechts neben dem Namen des Stichtags ‹ und › (`Report.stepButton`, 48 px, „Früherer
Stichtag“, „Späterer Stichtag“), je einen Stichtag weit und an den Enden gesperrt; die Summe bleibt dabei an ihrer Stelle. Bei einer
Skala unter 0 steht die Nulllinie in `border-strong`, die übrigen Linien in `border-subtle`. Eine
senkrechte Linie in `border-strong` mit Text zeigt, ab wann Depotbestände da sind. Jeder Balken ist ein Knopf mit
`aria-label` und `aria-current`; nur der gewählte liegt in der Tab-Folge, ←→, Pos1 und Ende tragen den Fokus, Enter wählt.

---

## 3. Token-Layer — Tokens statt hartkodierter Klassen

UI referenziert **benannte Tokens** aus `Tokens.fs`, nicht rohe Tailwind-Klassen. Der
Token-Layer ist die Indirektionsschicht über Tailwind 4 (kein DaisyUI, ADR 0031): ändert
sich der Look, ändert sich der Token — nicht hunderte Call-Sites.

Module in [`Tokens.fs`](../../src/Client/DesignSystem/Tokens.fs):

- `Colors`, `Backgrounds`, `Borders`, `Glows` — Farbrollen aus §2: `accent`, `attention`,
  `error`, `success`, `info`, dazu `Colors.onAccent` (Text auf dem Akzent) und `Colors.onAccentSvg` (Symbole darauf), `Borders.strong`
  (`border-strong`). Jeder Wert ist ein Theme-Token in `styles.css`; die Klassen in `Tokens.fs` nennen nur
  den Token, nie einen Hex- oder rgba-Wert. Abgeschwächte Varianten über Deckkraft (`bg-accent/10`) oder
  `color-mix` auf den Token.
- `Fonts` (`sans`/`display`/`mono`), `FontSizes` (mobile-first, z. B.
  `pageTitle = "text-xl md:text-4xl"`), `FontWeights`.
- `Spacing`, `Padding`, `Margin` — alle mobile-first (z. B.
  `Padding.cardMobile = "p-4 md:p-6"`).
- `NavWidths` und `PanelWidths` (Breite des Panels rechts neben einer Liste, der rechte Rand der festen Leisten
  daneben und der Innenabstand der Spalte, alle über die CSS-Variable `--panel-w` aus `PanelWidths.panelWidthFor`, §7.6).
- `PageWidths` (`subPage`): Breite einer Unterseite ohne Panel am PC, höchstens 860 px (§7.15, budgeting-wnkgj).
- `BudgetHead` (`rowMinHeight` 58 px und `rowHeight`): Höhe der Kopfzeile der Budget-Seite am PC, eine Quelle für
  den Block Zu verteilen und den Knopf zur Überziehung, Monat und Werkzeuge stehen auf ihrer Mitte (budgeting-hv4t8).
- `Radius`, `ZIndex`, `TouchTargets` (`minSize = "min-h-[48px] min-w-[48px]"`; `minHeight` 48 px nur am Handy;
  `mobileMinHeight` und `mobileSquare` als Handy-Wert, den PC-Wert setzt der Aufrufer mit `md:` dahinter;
  `mobileOverlap` für kleine Knöpfe in einer festen Zeile), `Breakpoints`.
- `Animations`, `StaggerDelays`, `Transitions` — siehe Motion (§6).
- `DisclosureTable` (Spalten und Zellen einer aufklappbaren Tabelle): eine Quelle für Spaltenkopf, `Button.disclosureTableRow`
  und die Zeilen im Block darunter (Regeln nach Kategorie, categorization-k57rh).
- `Presets` — fertige Kombinationen für wiederkehrende Muster.

**Presets sind der bevorzugte Einstieg** (Beispiele aus `Tokens.fs`):

- `Presets.card`, `Presets.glassCard` — Karten-Looks.
- `Presets.pageHeader`, `Presets.sectionHeader` — Header-Typografie.
- `Presets.blockTitle` (`FontSizes.emphasis` in `text-primary`, 16 px) — Titel eines Abschnitts in einer Karte
  (Karte ING).
- `Presets.monoNumber` (`"font-mono font-semibold tabular-nums"`) — Zahlen.
- `Presets.moneyPositive` / `Presets.moneyNegative` — Geld-Farbe (Grün, Rot), ohne Glow.

**Reihenfolge der Wahl:**
1. Gibt es eine **DS-Komponente** für das Ding? → Komponente nutzen (§5).
2. Sonst: gibt es ein **Preset**? → Preset nutzen.
3. Sonst: einzelne **Tokens** kombinieren.
4. Rohe Tailwind-Klassen oder Hex-Werte sind die Ausnahme und gelten als Drift.

**Lage eines `FilterPopover`** gehört zur Komponente, nicht in Klassen am Aufrufer. Neben
`view` (unter dem Auslöser, linksbündig) und `viewAbove` gibt es `viewEnd` (rechtsbündig, für
einen Auslöser am rechten Seitenrand, etwa das Menü der Regelseite) und `viewRevealed` (rückt
beim Öffnen ins Bild, für einen Auslöser im Scrollbereich eines Dialogs). Der Kategorie-Picker
nutzt die zweite Variante über `CategoryPicker.popoverInDialog`.

---

## 4. Typografie- und Spacing-Skala

- **Mobile-first.** Token-Größen tragen die Responsiveness in sich
  (`md:`-Prefix bereits eingebaut, z. B. `FontSizes.body = "text-[15px] md:text-base"`).
  Keine eigenen `text-[Npx]` setzen — das umgeht die Skala (Drift, siehe Rule).
  Zwischen `xs` (12px) und `sm` (14px) liegt `FontSizes.compact` (13px), für Kopf und Werte der Leiste
  Monatserster auf der Budget-Seite (Skizze, budgeting-m3x7f) und den Satz unter einer Zeile von `Card.sheetResult`;
  `FontSizes.microPlus` (11px) trägt dort die Bezeichnungen und den Hinweis „weicht ab“ unter einem Konto in
  Seitenleiste, Kontowahl und Übersicht (`Money.accountHint`, ledger-j7ke3, ledger-t0na2).
  `FontSizes.brand` (17px) gilt nur für den Markennamen in der Seitenleiste; `FontSizes.placeTitle` (20px) ist der
  Titel im Kopf eines Orts oder einer Unterseite (`PageHeader.top`); `FontSizes.emphasis` (16px) der Titel des ersten
  Eintrags in „Zu tun“, der Kopf von `Card.allDone`, Name und Wert einer Zeile von `Card.sheetResult` sowie über
  `Presets.blockTitle` der Titel eines Abschnitts in einer Karte (Karten ING und Consors: „Konten für den Import“ und der Name
  eines Kontos darin);
  `FontSizes.resultTitle` (18px) der Kopf von `Card.sheetResult` (Sheet „Abrufen“, banking-import-kxjj1), der Titel im
  Panel der Buchungen zu einem Betrag (`Report.drillHead`) und der Wert der Kacheln im Sheet einer Zeile
  (`Report.figureTiles`, budgeting-rp097);
  `FontSizes.summary` (30px, Mono) nur die Summe der Zusammenfassung einer Mehrfachauswahl im Panel (§7.7).
  In der Tabelle eines Reports (`DesignSystem/Report.fs`, budgeting-jjy6p) trägt `FontSizes.compact` (13px) Zeilen und
  Beträge am PC; `FontSizes.reportSection` (15px, Display-Schrift) ist der Kopf eines Abschnitts („Einnahmen“,
  „Ausgaben“); `FontSizes.compactFromMd` (14px am Handy, 13px ab `md`) die Menüknöpfe im Kopf eines Reports am PC.
  Im Sheet einer Zeile trägt `FontSizes.compact` (13px) die Monatszeilen (`Report.monthLines`, budgeting-rp097).
  `FontSizes.reportTotal` (28px, Mono 600) ist die Summe des Reports „Vermögen“ (ledger-xk67j) und die Differenz oben im
  Report „Ausgabenentwicklung“ (budgeting-s0shb). Dort trägt `FontSizes.rowFigure` (15px am Handy, 13px ab `md`) die
  Differenz einer Zeile und `FontSizes.compactFromXl` (14px im Sheet, 13px ab `xl` im Panel) die große Buchung und die
  Sprünge ins Kassenbuch.
- **Gekürzter Text** auf einer Zeile über `Truncate.text` (oder `Truncate.textProps` und `Truncate.props`): setzt
  `truncate min-w-0` und `title` mit dem ganzen Text zusammen, damit er beim Zeigen lesbar bleibt.
- **Touch-Targets ≥ 48px** auf Mobile (`TouchTargets.minSize`). Tappables bekommen
  außerdem `touch-action: manipulation`. Am PC dürfen Zeilen dichter sein (§7.15).
- **Hand-Cursor für Klickbares.** Am PC zeigt jeder aktivierte Knopf, jedes `[role="button"]` und jeder Link mit
  `href` den Hand-Cursor (`cursor: pointer`). Das setzt eine globale Regel im Layer `base` von
  `src/Client/styles.css`, ein Baustein braucht dafür kein eigenes `cursor-pointer` (Tailwind 4 setzt es für `button`
  nicht mehr, design-system-mwbje). Gesperrte (`disabled`, `aria-disabled="true"`) behalten ihren Cursor
  (`cursor-not-allowed` oder `cursor-default`, §2), außer „gesperrt mit Grund“ (`rowIconAction` Blocked): dort zeigt ein
  Klick den Grund, der Knopf behält die Hand und trägt `data-blocked-reason`. Invariante 17 des Layout-Sweeps prüft das
  auf allen Seiten.
- **Je Ansicht** höchstens drei Größen aus dieser Skala (§7.14).
- **Zahlen** immer `tabular-nums` (über `Presets.monoNumber` / `Money`).
- **Ein Betrag im Satz** bricht nicht zwischen Zahl und € um: `Money.formatInSentence` („Auf 9,99 € ändern?“).

---

## 5. Komponenten-Inventar

Alle Komponenten liegen unter
[`src/Client/DesignSystem/`](../../src/Client/DesignSystem/). Konkrete API/Props stehen dort in den
Komponenten und ihren Doc-Kommentaren, Live-Beispiele zeigt die Route `/styleguide`. Hier
steht nur **wann welche / wann nicht**. Weitere Bausteine wie `DateField`,
`FilterPopover`, `MultiSelect`, `CategoryMultiSelect`, `PickerParts` und `SplitEditor` haben noch keine
eigene Zeile; §2 und §7 nennen sie, wo sie gelten.

> **Drift-Definition:** Inline-Feliz für etwas, das eine dieser Komponenten abdeckt,
> ist Drift. Erst Komponente suchen, dann bauen.

| Komponente | Wann nutzen | Wann **nicht** |
|------------|-------------|----------------|
| **Button** | Jede klickbare Aktion (dazu `rowIconAction` für ein randloses Symbol am Ende einer Listenzeile, das sofort wirkt, Pause-Symbol in der Vorschau Targets anwenden, budgeting-z3we7: am Handy 48×48 mit Radius 12, ab `md` 32×32 mit Radius 8, Symbol `text-secondary`, Hover nur die Fläche `bg-surface-hover`, Fokusrand 2 px Akzent nach innen; Zustände Idle, Busy (dreht `Icons.spinnerArc`, `aria-busy` und `aria-disabled`, der Fokus bleibt, Label „<Name> wird pausiert“), Locked (`aria-disabled`, ohne Dämpfung) und Blocked (gesperrt mit Grund: gedämpft und `aria-disabled`, Hand-Cursor und `data-blocked-reason`, ein Tipp zeigt den Grund, solange er steht mit `aria-describedby` auf den Hinweis (`ErrorDisplay.attentionNoteSlot` oder `attentionNoteSlotXs`), Löschen einer Person mit Steckbriefen in den Einstellungen, factsheets-pqk6h); `choiceRow` für zwei bis wenige gleichrangige Antworten auf eine Frage, die mit dem Tipp gelten: über die volle Breite, 56 px hoch, Radius 16, Rand `border-strong` auf `surface-elevated`, Name 16 px halbfett links (gekürzt), Pfeil rechts in `text-secondary`, „Wer bist du?“, infrastructure-hndrc; `amountStep` für Schritte neben einem Feld, hält den Fokus; `pill` für eine umrandete runde Pille neben einem Betragsfeld, Rand `border-strong` ohne Fläche, 48 px am Handy, 44 px ab `md`, hält den Fokus im Feld wie `amountStep`, „Rest“ im Sheet „Minus ausgleichen“, budgeting-q8m4z, und in jeder Zeile des Split-Editors, design-system-bh4kx; `pillWhen` und `amountStepWhen` dasselbe mit Sperre, solange der eigene Aufruf läuft: `aria-disabled`, gedämpft, ohne Hover, ein Tipp tut nichts, das Feld daneben steht `ReadOnly`; `figureBlock`, `figureAmount`, `figureAction` und `alertFigure` für den Block Zu verteilen im Kopf der Budget-Seite (budgeting-xq9zb, Skizze „Auge führen“): am PC Radius 10 px, Innenabstand 8 px oben, unten und rechts, 16 px links, 16 px zwischen Text und Knopf; mit `compact` am Handy über die volle Breite, Radius 12 px, 10 px oben, unten und rechts, 16 px links, Inhalt an den Enden. `figureBlock` ist kein Knopf: Ton Geld da (Fläche `success` 13 %, Rand `success` 45 %) oder leer (Fläche `surface-elevated`, Rand `border`); `figureAmount` ist Betrag und Bezeichnung darin, der Betrag Mono 600, am PC 22 px auf 24 px, am Handy 24 px auf 26 px, über 0 `success`, bei 0 `text-muted`, unter 0 `error`, darunter die Bezeichnung 12 px `text-primary`; `figureAction` ist „Verteilen“ darin, getönt wie `SuccessTint` (budgeting-hv4t8), am PC 36 px hoch, 14 px seitlich, Radius 8 px, am Handy 48 px hoch, 18 px seitlich, Radius 10 px, gesperrt gedämpft ohne Hover; `alertFigure` ist derselbe Block als ein Knopf im Minus, rote Kante auf `bg-error/10`, beim Darüberfahren `bg-error/20` wie `danger`, links `figureAmount`, rechts die Aufforderung 12 px `text-primary` mit „›“ („Ausgleichen ›“, der Pfeil mit `aria-hidden`), gesperrt ohne Wirkung und ohne Hover, der Name nennt den Betrag („Zu verteilen -182,90 €, ausgleichen“); `waitingFigure` ist derselbe Knopf in Gelb, wenn erwartete Einnahmen das Minus decken (budgeting-wht0m): Rand `attention` 45 % auf `bg-attention/10`, beim Darüberfahren `bg-attention/20`, Betrag in `attention`, rechts „560,00 € erwartet ›“, das bei Platzmangel nach dem Betrag umbricht, der Name „Zu verteilen -182,90 €, 560,00 € erwartet, Einzelheiten“; `overspentAction` für den Knopf zur Überziehung neben dem Block Zu verteilen (budgeting-hv4t8, Skizze „Budget-Kopf“): Fläche `surface-card`, Rand 1 px `border` (offen `accent`, `aria-expanded`), erste Zeile Betrag Mono 600 in `error` mit dem Wort in `text-primary`, zweite Zeile 12 px `text-secondary`, rechts „›“ in `text-secondary` mit `aria-hidden`; am PC Radius 10 px, so hoch wie der Block (`BudgetHead.rowMinHeight`, 58 px, eine Quelle für beide), 8 px oben und unten, 14 px links, 12 px rechts, erste Zeile 14 px; mit `compact` am Handy über die volle Breite, Radius 12 px, mindestens 56 px hoch, 16 px links, erste Zeile 15 px; `headTool` für ein Werkzeug im Kopf der Budget-Seite (budgeting-hv4t8): ab `md` 36 px hoch, 10 px seitlich, Radius 8 px, ohne Fläche, Hover `bg-surface-hover`, ab 1280 px Symbol in `text-secondary` und Text 14 px in `text-primary` mit 6 px Abstand, darunter nur das Symbol (von 768 bis 1279 px passt die erste Zeile des Kopfs sonst mit fünfstelligem Zu verteilen nicht in die Breite); am Handy nur das Symbol, 48 × 48 px; der Name über `aria-label` enthält den sichtbaren Text, optional `aria-expanded`: Historie, „Kategorien verwalten“ mit `Icons.tag` und Monatserster; `viewBlock` für einen Knopf über die volle Breite auch ab `md` (Raster wie `Form.submitButtonBlock`, der Knopf unten im Sheet und Panel „Minus ausgleichen“); `sideRow` und `sideRowFixed` für die Zeilen `von` und `nach`): `primary` (Hauptaktion, gefüllt im Akzent, ADR 0087), `secondary` (neutral mit grauem Rand, ADR 0075; nur mit Symbol trägt er den Namen in `aria-label` und `title` und steht in einer Zeile, die ihn auf die Höhe der Knöpfe mit Text streckt, „Regeln“ im Kopf des Kassenbuchs von 1024 bis 1279 px, ledger-s7chc), `ghost`, `danger`, `Outline` (Variante über `Button.view`: Rand `border-strong` ohne Füllung, Schrift `text-primary`, Hover `bg-surface-hover`, Prototyp `.btn`; der Knopf ohne Füllung neben der Hauptaktion im Fuß von Panel, Sheet und Dialog, „Abbrechen“ im Regel-Formular, in „Betrag“, im Split-Editor (ledger-gy77x) und in „Neue Buchung“ in Panel, Sheet und Dialog (ledger-zf6zg), und unter einer Liste, „+ Neue Regel“ am Handy in den Regeln; die Aktion einer kleinen Inline-Eingabe in einer Karte ohne eigene Hauptaktion, „Hinzufügen“ und „Speichern“ beim Umbenennen in der Karte „Personen“ (factsheets-pqk6h, Skizze der Steckbriefe); `secondary` hat dagegen die Fläche `bg-surface-elevated` und bleibt überall, wo es heute steht, außer als „Abbrechen“ im Fuß eines Formulars neben der Hauptaktion, §2), `OutlineSelected` (wie `Outline`, Rand und Schrift im Akzent: der Knopf „Filter (n)“ im Kassenbuch bei gesetzten Filtern, ledger-d9z3n), `DangerOutline` (wie `danger`, aber ganz ohne Fläche: Rand `border-error`, Schrift `text-error`, Hover `bg-surface-hover`, Prototyp `.btn.danger`; „Buchung löschen“ ganz unten im Buchungs-Detail, ledger-zfj78; `danger` mit getönter Fläche bleibt, wo es heute steht), `SuccessTint` (Variante über `Button.view`: Fläche `distribute-fill`, Rand 1 px `success` 50 %, Schrift `success-soft`, halbfett, ohne Glow, Hover heller; einziger Einsatz ist „Verteilen“ im Budget über `figureAction`, eine Ausnahme zur Hauptaktion im Akzent, budgeting-hv4t8, vorher gefüllt als `SuccessFill`, design-system-y63wj), `hero`/`heroTeal` (große CTAs), `IsBusy` (der eigene Aufruf läuft: Spinner, `aria-disabled` und `aria-busy`, kein `disabled`, der Fokus bleibt; das ist der einzige Laufzustand eines Knopfs, einen Ladezustand mit `disabled` gibt es nicht. `IsBusy` geht vor `IsDisabled`: rechnet der Aufrufer den eigenen Lauf in seine Sperre ein, dreht trotzdem der Spinner und der Fokus bleibt, design-system-bh4kx), `IsDisabled` (eine fremde Sperre: Pflichtfeld fehlt, ein anderer Aufruf läuft; `disabled`), `KeepsFocus` (der Knopf nimmt dem Feld daneben den Fokus nicht, `preventDefault` auf `mousedown`, am Handy bleibt die Tastatur offen: „Speichern“ im Sheet „Betrag“, im Memo und im Split-Editor, Fehlbetrag, „Holen“/„Abgeben“ und Pause im Tab Geld), `*WithIcon`, `group`, in Listen `selectableListRow` (Zeile, die etwas wählt, gewählt mit `aria-current` und Akzent), `selectableBudgetRow` (wie `selectableListRow` mit 9 px oben und unten: die dreizeilige Kategorie-Zeile der Budget-Liste am Handy, budgeting-c9z7h), `budgetGroupHead` und `budgetGroupToggle` (Gruppenkopf der Budget-Liste zum Einklappen mit `aria-expanded`: am Handy der ganze Kopf 48 px, am PC Pfeil und Name in einer Zelle über Kategorie und Target, die Zeile klappt mit; budgeting-c9z7h; `budgetGroupHeadStatic` derselbe Kopf am Handy ohne Pfeil und ohne Wirkung, wenn Suche oder Filter gesetzt sind; am PC hebt sich der klappbare Kopf, `budgetGroupHead` und am PC die ganze Tabellenzeile, beim Darüberfahren auf `surface-hover-strong` (`RowHover.onHoverSurface`), eine Stufe weiter als die Zeilen in „Braucht dich“, weil seine Fläche schon `surface-hover` ist; der statische Kopf hat kein Hover, design-system-r7e1m), `stepArrow`/`stepArrowGap` (`‹ ›`, der Platz bleibt am Rand frei), `homeLabel` (Name, der nach Hause führt und im Akzent steht, wenn man woanders ist; `homeLabelCompact` schmal für ein kurzes Wort wie „Nov 2026“ im Kopf der Budget-Seite am Handy), `listName` (Name einer Zeile als Knopf, sieht aus wie der Name, am Handy 48 px Trefferfläche ohne höhere Zeile) `listRow` (ganze zweizeilige Listenzeile als Knopf) und `disclosureListRow` (Zeile, die einen Block darunter aufklappt: Chevron in `text-muted` rechts, dreht sich beim Öffnen, `aria-expanded` und `aria-controls`, der Block bleibt zu `hidden` im DOM; `disclosureSectionHead` dasselbe als Kopf eines eingeklappten Abschnitts, mindestens 52 px hoch, Text in `text-secondary`, Linie unten, „Deaktiviert (n)“ der Seite Kategorien), `disclosureLead` (dasselbe mit dem Dreieck „▶“ vorn, offen nach unten gedreht, Skizze der Steckbriefe, factsheets-rxszj: `LeadGroupRow` Gruppe des Eingangskorbs über die volle Breite in `text-primary`, rechts die Zahl in Mono 12 px, auch „Ausgeblendet (n)“; `LeadToggle` Textzeile 13 px in `text-secondary`, „Beendet (n)“ unter den Karten), `disclosureTableRow` (Tabellenzeile, die einen Block darunter aufklappt, Regeln nach Kategorie, categorization-k57rh: Spalten und Zellen aus `DisclosureTable`, ab 560 px Breite der Liste 44 px hoch mit Name, Muster, Datum und Anzahl, darunter zweizeilig; der Chevron wie bei `disclosureListRow`), `rowTextButton` (Kleinknopf am Ende einer Zeile im Eingangskorb der Steckbriefe, 32 px ab `md`, am Handy 48 px, 12 px, `aria-label` nennt die Zeile: `RowMuted` in `text-muted` „Keiner nötig“, `RowSecondary` in `text-secondary` „Zurückholen“, `RowOutlinedAccent` mit Rand `border` und Radius 8 px im Akzent „+ Steckbrief“, `RowAccent` halbfett im Akzent ohne Rand, 48 px bis 1023 px „Umkehren“, „Nur bei 8,99 €“ und „Alle in … im Kassenbuch“ der Regeln; beschäftigt gedämpft mit `aria-busy`), `orderNameRow` (Listenzeile mit dem Namen als Knopf und `orderArrow` hoch und runter rechts, wenn der Nutzer die Reihenfolge selbst setzt; Seite Kategorien), `orderArrow` (Pfeil ohne Rand für die Reihenfolge, nur in `orderNameRow` und in der Liste „Angepinnt“ im Sheet „Angepinnt“; zum Blättern `stepArrow`), `orderArrowGap` (der Platz eines fehlenden `orderArrow`, gleich breit und ohne Wirkung, damit die Pfeile bündig bleiben; erste Zeile im Sheet „Angepinnt“), `removeIcon` (× ohne Rand mit `aria-label`, nimmt etwas aus einer selbst geführten Liste heraus, „Lösen“ im Sheet „Angepinnt“ und „Zeile entfernen“ im Split-Editor; Symbol über `IconColor.Inherit`, damit Hover es färbt; kein Löschen, dafür `danger` mit Bestätigung), `removeIconWhen` (dasselbe mit Sperre: `disabled`, `opacity-50 cursor-not-allowed`, kein Hover, etwa „Zeile entfernen“ bei der letzten Zeile im Split-Editor), `checkRow` (Zeile zum Ankreuzen, wenn mehrere Einträge einer Liste an- oder abgewählt werden: links ein Kästchen 22 px mit Radius 7 px und Rand `border-strong`, angekreuzt gefüllt im Akzent mit Häkchen in `on-accent` (`IconColor.OnAccent`), die ganze Zeile ist der Knopf mit `role="checkbox"` und `aria-checked` und trägt eine Id für `aria-activedescendant` eines Suchfelds, 52 px hoch, die Markierung der Pfeiltasten am PC als Kante im Akzent; Sheet „Angepinnt“), `pinToggle` (Pin-Knopf im Kopf des Kategorie-Details: Umriss in `text-secondary` über `IconColor.Inherit`, beim Darüberfahren `text-primary`, angepinnt gefüllt im Akzent; den Stand sagt allein der wechselnde Name „Auf der Übersicht anpinnen“ oder „Von der Übersicht lösen“, ohne `aria-pressed`; 48 px wie `sheetArrow`), `dueEntry` (Eintrag der Zeile Monatserster, der etwas zu tun hat, budgeting-xq9zb: am PC eine Pille 30 px hoch, Radius 15 px, 12 px seitlich, 13 px Schrift, offen Fläche `attention` 14 %, Rand `attention` 50 %, Schrift `attention`, aktiv Fläche `accent` 12 %, Rand und Schrift `accent` wie der aktive Chip; am Handy mit `compact` offen ein Textknopf 13 px in `attention` ohne Fläche mit „›“ als Zeichen ohne Namen (`aria-hidden`), der Hover-Wechsel auf `text-primary` erst ab `md` (am Handy bliebe er nach dem Tippen stehen), aktiv dieselbe Pille, Trefferfläche 48 px), `dueDone` (erledigter Eintrag „✓ …“ 13 px in `text-secondary`, kein Knopf), `hideIcon` (✕ ohne Rand, 48 × 48 px, Symbol in `text-muted`, Name nur über `aria-label`: „Monatserster ausblenden“ am Handy; kein Herausnehmen aus einer Liste, dafür `removeIcon`) und `quietText` (leiser Textknopf 12 px gedämpft, am Handy mindestens 48 × 48 px, „Heute“ und „Gestern“ am Datum beim Erfassen), `quietMutedText` (`quietText` in `text-muted`: „Ausblenden“ der Zeile Monatserster am PC; ein Knopf am Ende einer Zeile, zentriert, ohne Unterstreichung, das Paar zu `quietMutedLink`), `quietTextFor` (`quietText` mit `aria-label`, wenn derselbe Text mehrfach steht, „Umbenennen“ je Gruppe der Seite Kategorien; der Akzent bleibt der Hauptaktion), `inlineAccentLink` (12 px im Akzent in einer Zeile fester Höhe, die Trefferfläche ragt unsichtbar über die Zeile hinaus: „Heute zeigen“ im Report „Vermögen“, ledger-xk67j); `quietToggle` (`quietText` als Schalter zwischen zwei Ständen, bricht in einer Reihe nicht um und schrumpft nicht; den Stand sagt allein der wechselnde Text wie bei `pinToggle`, ohne `aria-expanded` und `aria-pressed`; „Alle Gruppen aufklappen“ im Kopf eines Reports), `quietAccentText` (leiser Textknopf 12 px im Akzent, nur wenn er in eine Auswahl führt: „Bearbeiten“ im Kopf des Blocks „Angepinnt“ der Übersicht, am Handy 48 px Trefferfläche, der Abschnittskopf bleibt so hoch wie ohne Knopf; `quietAccentTextStart` dasselbe am Anfang einer eigenen Zeile, ohne Ausgleich am rechten Rand, „Erwartete Einnahmen ansehen“ in „Minus ausgleichen“, budgeting-wht0m; `quietAccentLink` dasselbe unterstrichen als Textlink zwischen anderen, „Alle“ und „Keine“ in der Kategorienauswahl eines Reports), `quietMutedLink` (leiser Textlink 12 px `text-muted`, unterstrichen, links ausgerichtet, am Handy 48 px hoch, 36 px ab `md`: „n gelöschte Buchungen zeigen“ unten in der Übersicht im Panel des Kassenbuchs, ledger-rd7gb; `quietMutedText` gilt für einen Knopf am Ende einer Zeile, `quietMutedLink` für einen Link unten im Panel), `keyHintToggle` (Knopf am Ende einer Tastenleiste, der die übrigen Kürzel in einer zweiten Zeile derselben Leiste aufklappt, kein Popover und kein Fokusfang: „Alle Kürzel ▾“, offen „▴“, ab `md` 28 px hoch, seitlich 10 px, Radius 6 px, Rand `border` ohne Fläche, 12 px `text-secondary`, Hover `bg-surface-hover`; das Dreieck mit `aria-hidden`, den Stand sagt `aria-expanded`, der Name ist der sichtbare Text „Alle Kürzel“; Radius über `Radius.keyHint`; Tastenleiste des Kassenbuchs, ledger-dxxj7), `fab` (schwebender runder Knopf, nur für „+ Buchung“ am Handy; gefüllt im Akzent, wenn er die Hauptaktion der Ansicht ist, ruhig mit Rand und Schrift im Akzent ohne Füllung, wenn die Ansicht schon eine Hauptaktion hat, §7.14; die Lage setzt der Aufrufer) und die Größe `ButtonSize.Choice` (zwei gleich breite Entscheidungen nebeneinander auf einer Karte des Durchgehens, „Lena fragen“/„Später“, „Ist neu“/„Ist doppelt, verwerfen“, und „Passt, weiter“: 16 px am Handy, 14 px am PC, Innenabstand `px-3`; unter 640 px bricht ein langer Text um, „Ist doppelt, verwerfen“ bei 320 px auf zwei Zeilen, „Frage zurücknehmen“ bei 320 px auf mehreren Zeilen (die Knopfzeile wird höher, die Karte kürzer, „Passt, weiter“ bleibt im Bild), darüber kein Umbruch; die Höhe setzt der Aufrufer, 52 px, der Hauptknopf 54 px) und die Größe `ButtonSize.Pair` (wie Medium mit seitlich `px-3` wie `Choice`: „Abbrechen“ (`Outline`) und die Hauptaktion im Fuß eines Formulars in einer Karte, wenn der Text der Hauptaktion lang ist; in der TAN-Eingabe der Karte Consors steht „Bearbeiten“ (`Outline`) an der Stelle von „Abbrechen“, banking-import-nqgt0; am Handy wächst jeder Knopf von seinem Text aus (`flex-auto`), am PC gleich breit (`md:flex-1`), damit „Zugangsdaten speichern“ der Karte ING bei 412 px auf einer Zeile steht) und `ButtonProps.Glow` (`false` nur für einen gefüllten Knopf über die volle Breite in einer Karte, „Jetzt durchgehen“ und „Ansehen“ im ersten Eintrag von „Zu tun“, und für die Hauptknöpfe des Durchgehens „Passt, weiter“, „Erledigt, weiter“ (bei „Fragen an dich“) und „Ist doppelt, verwerfen“ direkt unter der Karte sowie für „Erledigt“ im Block `Detail.question`; sonst bleibt der Glow an der Hauptaktion) und `ButtonProps.MenuOpen` (der Knopf öffnet ein Menü, „Fragen“ ab drei Nutzern im Durchgehen, in der Auswahl-Leiste und in der Zusammenfassung: Pfeil ▾ hinter dem Text, `aria-haspopup`, `aria-expanded`) | Navigation zwischen Seiten → `Navigation`; Link nach extern → eigener Anker mit `Icons.externalLink`; `fab` für eine andere Aktion als „+ Buchung“ oder am PC → `primary` im Kopf; `Glow = false` an einer Hauptaktion außerhalb einer Karte; `checkRow` für die Wahl genau eines Eintrags → `selectableListRow`; `quietAccentText` für eine Aktion, die nicht in eine Auswahl führt → `quietText`; `dueEntry` für etwas anderes als einen offenen Punkt der Zeile Monatserster → `ChipBar.chip` oder `quietText`; `figureAction` außerhalb des grünen Blocks → `primary`; ein heutiges `secondary` außerhalb eines Formular-Fußes auf `Outline` umstellen (im Fuß neben der Hauptaktion steht „Abbrechen“ ohne Füllung, §2) oder `Outline` für die Hauptaktion → `primary` (ausgenommen die Aktion einer kleinen Inline-Eingabe in einer Karte ohne eigene Hauptaktion); `SuccessTint` für eine andere Aktion als „Verteilen“ im Budget → `primary`; `overspentAction` für etwas anderes als die Überziehung im Kopf der Budget-Seite → `Button.view`; `headTool` außerhalb eines Seitenkopfs → `ghost` |
| **Card** | Inhaltsblöcke: `standard`, `glass`, `emptyState`, plus `header`/`body`/`footer`; `emptyStatePlain` (`emptyState` ohne Symbol und Aktion, die Überschrift als `h2`: „Noch nichts zu vergleichen“ im Report „Ausgabenentwicklung“, budgeting-s0shb); `noEntriesInMonth` („Keine Buchungen in diesem Monat“ gedämpft, ohne Kopf und Aktion: `NoEntriesCentered` mittig 12 px im Tab „Buchungen“ des Kategorie-Details, `NoEntriesInline` linksbündig 14 px im Panel und Sheet der Buchungen zu einem Betrag eines Reports); `allDone` (Karte mit grünem Punkt, Kopf 16 px halbfett und einem Satz, was hier erscheinen wird: eine Aufgabenliste ist leer, weil alles erledigt ist, „Zu tun“ auf der Übersicht, §7.12); `still` (Karte als `section` ohne Hover und Übergang mit eigenen Klassen für die Anordnung: die Karte ist die ganze Seite, „Wer bist du?“, infrastructure-hndrc); `sheetMessage` (leerer Zustand oder Ergebnis in einem Sheet oder Dialog, ohne Rahmen und Symbol: Kopf halbfett, darunter ein Satz gedämpft, mittig, als `role status` mit `aria-live polite`; ein gelungenes Ergebnis zeigt den Kopf in Grün; die Endansicht des Durchgehens „Alles geprüft“, die wie ein Ergebnis ohne Rahmen auf der Seite steht), `sheetMessageBusy` (dasselbe mit Spinner über dem Kopf, solange etwas läuft: „Rufe ab…“ im Sheet „Abrufen“), `sheetResult` (Ergebnis in einem Sheet oder Dialog mit Zeilen darunter: Karte mit Rahmen, links bündig, Kopf 18 px halbfett, gelungen in Grün, Satz 14 px gedämpft, je Zeile links ein Name, rechts ein Wert in Mono, durch eine Linie getrennt; Ton `Plain`, `Alert` Wert und Satz darunter rot, `Partial` (Teilerfolg) Wert in `text-primary` und nur der Satz darunter rot, weil Rot Fehler und Minus heißt (§2), `Muted` gedämpft mit Grund; `role status` mit `aria-live polite` für das Ganze, die Zeilen ohne eigene Live-Region (kein `role="alert"`, verschachtelt würde der Satz doppelt vorgelesen); Sheet „Abrufen“ mit einer Zeile je Bank, banking-import-kxjj1); Zeile von `sheetResult` im Ton `Attention` (braucht dich, kein Fehler, §2: Wert rechts in `attention`, Satz darunter 13 px in `text-secondary`, darunter mit 10 px Abstand ein Knopf `Secondary` aus `Action`, der dorthin führt, wo es weitergeht: „TAN nötig“ mit „TAN eingeben“ an der Zeile „Consors“ im Sheet „Abrufen“, banking-import-nqgt0; auch bei gelungenem Ergebnis, der Kopf bleibt grün); `bankMatch` (der Kontostand passt zur Bank: eine Zeile ohne Rahmen, 12 px in `text-muted`, davor ✓ in `text-secondary`, „✓ Bank stimmt · heute 21:30“) und `bankDeviation` (er weicht ab: Block mit Rand `attention` 20 % auf `bg-app`, Radius 10 px, oben die Abweichung in `attention` in 14 px (`FontSizes.sm`, im Block nur 14 und 12 px, §7.14), darunter die Zeilen 12 px als Beschreibungsliste (`dl`, `dt`, `dd`): Bezeichnung in `text-muted`, Betrag in Mono rechts in der Farbe `ValueColor`; die Stände „Bank, …“ und „Bestätigt“ wie jeder Kontostand nach §2 hell, negativ Rot (`Money.balanceTextColor`), „Noch nicht bei der Bank“ in `text-secondary`; die Breite gibt der Aufrufer, im Kassenbuch am PC mindestens 340 px, am Handy die volle Breite; ledger-j7ke3); `factsheet` (Karte eines Steckbriefs, ein `button` über die ganze Karte, Skizze der Steckbriefe, design-system-hcexn: Zeile 1 Kachel 40 px mit Radius 10 und dem Anfangsbuchstaben des Anbieters in Display-Schrift halbfett 17 px auf `bg-hover`, daneben Anbieter halbfett mit Ellipse und darunter „Kategorie · Art“ 12 px in `text-secondary`, rechts Betrag Mono halbfett und darunter der Rhythmus 12 px; ohne Target rechts nichts. Zeile 2 Plakette des Zustands 12 px ohne Rand (läuft und beendet grau auf `bg-elevated`, gekündigt in Gelb getönt) und der Termin 12 px, ein Termin in den nächsten 30 Tagen in Gelb mit „in N Tagen“. Gewählt mit Rand im Akzent, der Fläche der gewählten Zeile im Kassenbuch und `aria-current`. Radius 12, Innenabstand 12 px am Handy, 14 px am PC; Werte als Parameter, ohne Abhängigkeit auf `Shared`); `factsheetGroup` (Sammeltopf: gestrichelter Rand `border-strong`, Radius 12, Kopf mit Kategorie halbfett, „Gruppe · N Steckbriefe“ (am Handy ohne Gruppe) und rechts der Betrag einmal mit „Rhythmus, gemeinsam“; darin die Steckbriefe ohne eigenen Betrag als `button`, am PC zwei Spalten mit Kachel 36 px, Anbieter, „läuft auf Person“, Plakette und Termin, am Handy untereinander als kompakte Zeile ohne Rand mit Kachel 32 px, Anbieter und „Person · Termin“, so hoch wie ihre zwei Textzeilen (14 und 12 px) mit 8 px Innenabstand oben und unten, gemessen 54 px). Beide Karten heben sich am PC beim Hover und schrumpfen beim Drücken (`Lift.card`, §6); `valuationGap` (Bewertungslücke eines Wertpapierkontos statt des Bankvergleichs, ledger-qj7tk: derselbe Block wie `bankDeviation` mit Rand `border-subtle`, oben der Satz „Kurswert heute … gegenüber dem Stand“ 14 px in `text-secondary`, darunter die Zeilen 12 px als `dl`; der Wert rechts in Mono oder als Wort wie „Januar“, Farbe vom Aufrufer; Breite vom Aufrufer wie bei `bankDeviation`); `unassignedTrade` (Hinweis „Kauf oder Verkauf nicht zugeordnet“ eines Wertpapierkontos im Budget, ledger-qj7tk: Rand `border-attention/20` auf `bg-app`, Radius 10 px, Titel 14 px in `attention`, Satz 12 px `text-muted`, ab `md` rechts eine Aktion wie „Zur Buchung ›“ als `Button.quietAccentText`, darunter unter dem Satz) | Volle Seiten-Layouts → `Primitives`; modale Inhalte → `Modal`; `allDone` für eine Liste, die leer ist, ohne dass etwas erledigt wurde (Suche ohne Treffer, noch nichts angelegt) → `emptyState`; `sheetMessage` auf einer Seite außerhalb eines Sheets oder Dialogs → `emptyState` |
| **Badge** | Kompakter Status/Label: semantisch (`success`/`warning`/`error`/`info`, `notice` in Gelb für „braucht dich, kein Fehler“, immer mit Wort, ADR 0087 Punkt 3; `neutral`/`neutralSmall` in Grau für einen Stand ohne Wertung, z. B. den Grund der Löschung einer Buchung, ledger-k2p9w; am PC steht dafür in der Payee-Zelle nur das gedämpfte Papierkorb-Symbol in `Badge.Neutral`, das Wort in `title` und `aria-label`), Domänen-Status (`imported`, `pendingReview`, `autoCategorized`, `uncategorized`), `count` | Klickbare Filter → `Button.ghost`/Pills; lange Texte |
| **Input** | Alle Formularelemente: `checkboxNative` (die native Checkbox des Browsers ohne eigene Gestalt, in einem `label` mit der Zeile; Vorschau Targets anwenden nach der Skizze) und `checkboxNativeWhen` (dasselbe mit `disabled`, solange etwas zur Zeile läuft, budgeting-z3we7), `text`/`password`/`email`/`number` (ungültig (`State = Error`) mit rotem Rand, auch mit Fokus (`input-invalid-edge`), dazu der Fehler darunter), `textarea` (mit `Id` für das Label, `DescribedBy` für den Fehler und `Size`: `Small` am Handy 16 px, ab `md` 14 px, Notiz eines Steckbriefs; die Schrift steht als Klasse; `ReadOnly` schreibgeschützt und gedämpft wie bei `text`, solange das Formular eines Steckbriefs speichert, factsheets-grmc9), `AutoGrowTextarea` (mitwachsendes mehrzeiliges Feld für einen Text, der einzeilig gemeint ist, aber umbrechen darf, wie das Memo, design-system-x045q: startet einzeilig, wächst mit dem Text, zeigt beim Öffnen den ganzen Text, über `max-h-32` scrollt es in sich, kein Ziehgriff, Schrift 16 px; die Bildschirmtastatur zeigt „Fertig“, Enter fügt keinen Umbruch ein und ruft `OnEnter`; `ReadOnly`, solange gespeichert wird: `readOnly`, gedämpft wie `text` mit `ReadOnly`, der Fokus bleibt und am Handy die Tastatur offen, ein `disabled` gibt es hier nicht, design-system-bh4kx; für freien Text mit Absätzen → `textarea`), `select`/`selectSimple`, `checkbox`, `toggle`, `searchableSelect`, `searchableSelectWithTrailing` (dasselbe als Kontowahl: rechts neben Wert und Option der Saldo über `Money.balanceInline`, Mono, negativ Rot, sonst gedämpft, §2 und §7.5; Kontonamen mit „: “ bleiben ganz, ohne Gruppen; `aria-label` nennt das Konto, für das gewählt wird; Konto eines Importkontos der Karte ING, banking-import-n4z2a), `pickerField` (Auswahlfeld als Knopf nach §7.5: Bezeichnung klein oben, Wert oder gedämpfter Platzhalter, optional der Saldo, Pfeil rechts; hält den Fokus, eine offene Tastatur bleibt offen; erster Nutzer „Neue Buchung“ im Kassenbuch), `staticField` (dasselbe Feld ohne Auswahl: gleiche Höhe, gleicher Innenabstand und Radius, Rand `border-subtle` ohne Fläche (`.input-static`), gedämpfter Text statt Wert, ohne Pfeil und Tab-Stopp; „außerhalb des Budgets“ im Feld „Kategorie“ von „Neue Buchung“ und im Durchgehen, ledger-hhgab, „Kommt von“ mit dem festen Payee im Formular „Jeden Monat erwarten“, budgeting-sctz7), `pickerSelect` (Auswahlfeld als Knopf, das aussieht wie `select`: Rand, Fläche, Pfeil, Größe `Small` oder `Medium`; das Label steht darüber, der Fehler darunter mit rotem Rand; hält den Fokus wie `pickerField`; öffnet `CategoryPicker`, am PC als Popover, im Sheet als Inhalt; „Kategorie“ im Formular eines Steckbriefs, Entscheidung Roman im Review-Lauf 16.12.), `selectField` (Auswahlfeld mit Pfeil nach unten, Saldo gleich neben dem Wert, 48 px hoch und 12 px Innenabstand seitlich über `.input-select` in `styles.css`, Prototyp `.field`; ledger-d9z3n), `selectFieldWithAmount` (Auswahlfeld mit Betrag, Skizze „Kassenbuch am Handy“, ledger-gssdy: 56 px hoch, Radius 10 px, 14 px seitlich über `.input-select-amount` in `styles.css`, Fläche `bg-input`, Rand `border-strong`; Bezeichnung 11 px `text-secondary` über dem Wert 15 px, rechts vor dem Pfeil der Betrag Mono 17 px halbfett (`FontSizes.fieldFigure`) in `text-primary`, negativ Rot; ohne Betrag nur der Pfeil; das Feld „Konto“ im Kassenbuch unter 1024 px), `requiredSelectField` (Pflicht-Auswahlfeld in der Form von `selectField`: ohne Wert steht der Platzhalter in Gelb, braucht dich, statt eines roten Fehlertexts unter dem Feld; gesperrt gedämpft und nicht antippbar; der Wochentag eines Targets, budgeting-h2brj), `searchField` (Suchfeld mit Lupe, `type=search`), `searchFieldClearable` (dasselbe mit „Suche leeren“, sobald etwas darin steht; Rolle `searchbox` ohne `type=search`, damit der Browser kein zweites ✕ zeigt und Esc nicht leert; am Handy 48 px, am PC Text 14 px und 256 px breit; Budget-Seite, budgeting-wnkgj), `searchFieldCompact` (dasselbe am Ende einer Filterleiste am PC: 36 px hoch, Text 14 px, höchstens 280 px breit und rechtsbündig; Kassenbuch ab 1024 px, ledger-cnaz3), `countSwitchRow` (Schalter als Zeile mit kurzer Bezeichnung und gedämpfter Anzahl, ohne Erklärsatz; Filter-Sheet im Kassenbuch), `valueRow` (Zeile mit Bezeichnung links, Wert 14 px und Pfeil rechts, öffnet eine Auswahl; gesetzt im Akzent; am PC Hover `surface-hover` wie die Zeilen in „Braucht dich“, `RowHover.row`, design-system-r7e1m), `amountFieldClass` (Klasse eines Betragsfelds: Mono, Ziffern gleich breit, `hero` groß wie in „Neue Buchung“ und im Sheet „Betrag“; ungültig mit roten Ziffern und rotem Rand, auch mit Fokus (`input-invalid-edge` wie `text` mit `State = Error`; der Fehler schlägt den Fokusrand im Akzent, wie `select-invalid`), ohne das Schütteln von `InputState.Error`, weil der Fehler teils schon beim Tippen kommt; das Feld trägt dazu `aria-invalid`; Invariante 14 des Layout-Sweeps prüft in beide Richtungen, aber nur für Felder, die ein Zustand aus `scripts/layout-states.mjs` sichtbar zeigt: jedes Feld mit `aria-invalid` hat den roten Rand, und jedes Element mit `input-invalid`, `input-invalid-edge` oder `select-invalid` trägt `aria-invalid`, design-system-r7kfe), `amountFieldEndClass` (wie `amountFieldClass` ohne Hero, dazu rechtsbündig: Betragsfelder in einer Reihe schmaler Felder, 104 px im Sheet „Minus ausgleichen“; ein einzelnes großes Betragsfeld bleibt `amountFieldClass true`), `switchRow` (Schalter als ganze Zeile mit Titel und Erklärsatz, `role switch`, der Satz über `aria-describedby`, aus in `border-strong`; für eine Einstellung mit Folgen wie „Aktiv“ einer Kategorie; ein Schalter mit kurzer Bezeichnung ohne Erklärsatz ist `toggle`, die Checkbox-Form auf einem `input`), plus `group`/`groupWithError`/`groupFor` (wie `groupWithError` für ein Feld mit Id: das Label zeigt per `htmlFor` aufs Feld, der Fehler trägt die Id `fieldErrorId`, die das Feld als `DescribedBy` nennt, bei `select` ebenso, dort setzt `State = Error` zusätzlich `aria-invalid`; Karte ING; `groupForWithHelp` dasselbe mit einem Erklärsatz unter dem Feld, den ein Fehler ersetzt, „Transaktionszeitraum“ der Karte Sync-Einstellungen; `groupForProps` dasselbe mit allen Angaben von `group` (Pflichtmarke, Erklärsatz, Fehler), die Zugangsdaten der Karten Comdirect und ING mit „Gesetzt. Leer lassen, um den Wert zu behalten“ unter einem gesetzten Feld, banking-import-gc66m; `groupForSmallLabel` dasselbe mit einem Label in 12 px normal `text-secondary` und 4 px Abstand zum Feld, für ein Feld unter einer Liste, dessen Label so klein ist wie der Erklärsatz darüber, „Neue Person“ in der Karte Personen, factsheets-pqk6h; `groupForFormLabel` dasselbe mit dem Label am Handy in 13 px und ab `md` in 12 px, Formular eines Steckbriefs nach der Skizze, dort am PC mit `Input.Small` und der Klasse `field-compact` am Formular für Felder 38 px hoch mit 14 px und Innenabstand 8 × 10 px, factsheets-rxszj)/`formSection` | Reine Anzeige; mobiles Kategorie-/Konto-Auswählen → `BottomSheet` (§7) |
| **Modal** | Zentrierte Dialoge auf **Desktop**, nur für eine kurze Frage oder eine Auswahl (§7.6): `simple`, `custom`, `fullScreen`, `confirm`/`confirmDanger` (beide mit "Abbrechen"), `confirmDangerWith` (wie `confirmDanger`, der linke Knopf mit eigenem Text und dem Fokus beim Öffnen, Klick neben den Dialog wirkt wie er, liegt über einem offenen Sheet (`AboveSheet`), `role "alertdialog"` mit `aria-modal`, `aria-labelledby` auf den Titel und `aria-describedby` auf den Text, damit ein Screenreader die Frage mit dem Fokus auf dem Knopf vorliest; Einsatz: „Angefangene Buchung verwerfen?“ mit „Weiter eingeben“ im Kassenbuch, auch unter 1024 px), `alert`, `loading`. Ein Klick neben den Dialog schließt nur `confirmDangerWith`, bei den übrigen tut er nichts. Ein offenes Modal bekommt die Tasten zuerst, Esc schließt nur es (§7.8) | Anzeigen, Bearbeiten oder Neuanlegen eines Dings aus einer Liste → Panel (§7.6); mobile Auswahl-Flows → `BottomSheet` (keyboard-fest); persistente Inhalte |
| **Toast** | Nur ab 1024 px und nur für Meldungen ohne Ort (Platz 3): höchstens einer, geht nach 5 s, mit ✕, aus demselben Zustand wie die Leiste (§7.13); `single` (der eine Toast der App), `success`/`error`/`warning'`/`info'` | Unter 1024 px → `Feedback` (§7.13); Rückmeldung, deren Ergebnis man am Ort sieht, auch am PC → `Feedback` am Ort ohne zusätzlichen Toast; blockierende Fehler → `ErrorDisplay`/`Modal`; persistenter Status → `Badge` |
| **Feedback** | Jede Rückmeldung unter 1024 px nach den Plätzen in §7.13: `bar` (Meldungsleiste über der Navigation, `BarPlacement.Docked` fest, `Preview` im Fluss; trägt auf Seiten mit „+ Buchung“ den Knopf, breit ohne Meldung, rund mit Meldung), `sheetLine` (Zeile im Sheet über dem Hauptknopf), `sheetLineSlot` (der feste Platz dieser Zeile in einem Dialog, immer gerendert, `min-h-12 md:min-h-10`, `aria-live="polite"` am Platz, ein Fehler dazu `role="alert"` am Element, Schrift und Töne wie `sheetLine`, der Knopf lässt sich sperren, ohne getönte Fläche schließt sein Text bündig mit der rechten Kante ab; Vorschau Targets anwenden, budgeting-z3we7), `rowFailure` (der Grund unter einer Listenzeile, deren Aktion scheiterte: `role="alert"`, 13 px in `error`, bricht um, den Einzug setzt der Aufrufer), `rowLost` (dasselbe in `attention`, wenn der Aufruf abbrach und der Ausgang offen ist, infrastructure-wk8wp), `sheetLineSilent` (wie `sheetLine`, aber ohne `role="alert"` und `aria-live`: für eine Meldung, die zugleich in der Leiste steht und dort angesagt wird, budgeting-v7e3k), `sheetLineSilentWrapping` (wie `sheetLineWrapping`, aber ohne Ansage wie `sheetLineSilent`: „Seite nicht gewechselt · Eine Eingabe ist noch offen.“ mit „Ansehen“ im Sheet einer Buchung, ledger-qbt3r), `sheetLineWrapping` (wie `sheetLine`, aber auch die Erfolgszeile bricht um statt mit „…“ gekürzt zu werden; für einen Erfolg, dessen Satz die Aussage ist, „✓ 182,90 € aus 3 Kategorien zurückgenommen · Rückgängig“ im Sheet „Minus ausgleichen“), `line` (die letzte Aktion unter „Passt, weiter“ im Durchgehen, ledger-pz5wv: eine Zeile 12 px, Zeichen ✓ in `success`, ! in `attention` bzw. `error`, die Aktion halbfett und nie gekürzt in `text-primary`, bei Fehler in `error`, danach Name oder Grund in `text-secondary` mit „…“ und `title`, bei einer Warnung laufen beide als ein Satz und brechen auf bis zu drei Zeilen um, die Höhe bleibt, rechts „Rückgängig“ bzw. „Erneut“ im Akzent mit 48 px Trefferfläche; `role="status"`, bei Fehler `role="alert"`; steht in `ReviewCard.foot`), `fieldNote` (Bestätigung unter einem Feld mit „Rückgängig“), `fieldNoteWith` (dasselbe mit Ton: ok „✓ Geändert · Rückgängig“, Warnung gelb, Fehler rot mit `role="alert"`; im Kassenbuch-Detail, ledger-p5y9s), `stateNote` (Zustand einer Buchung mit Aktion, kein Meldungston: Satz und „Rückgängig“ in einer umbrechenden Zeile, 12 px gedämpft wie `fieldNote`, ohne `aria-live`, der Knopf nennt den Satz per `aria-describedby`; laufend gedämpft mit `aria-busy` und `aria-disabled`; „Ersetzt die Gegenbuchung vom 12.03. · Rückgängig“ im Kassenbuch-Detail, ledger-xbgv2), `stateAct` (nur ihr Knopf: Textlink im Akzent, unter 1024 px 48 px hoch und breit, nennt den Satz per `aria-describedby`, laufend gedämpft; auch in `ReviewCard.questionNote`), `outcomeNote` (das Ergebnis einer Aktion unter einem Feld mit „Rückgängig“ oder „Erneut“ im Textfluss dahinter, 12 px: erledigt gedämpft, nach einer Ablehnung rot, bei unklarem Ausgang gelb, beide mit „!“; `aria-live`, ein Fehler `role="alert"`, der Knopf ist `stateAct`; „„Baumarkt“ gewinnt ab jetzt gegen „Markt“.“, „„Videoabo“ gilt jetzt bei 9,99 €.“, categorization-gkrpn), `offerContent` (der Inhalt eines Angebots `Offer` für `Detail.offerRow` und `ReviewCard.offerRow`: Satz 14 px in `text-secondary`, kleiner Zweitknopf, ×; läuft das Annehmen, dreht der Knopf, das × ist gesperrt; ein Fehler steht an derselben Stelle rot oder gelb mit „!“ und „Erneut“ oder nur mit dem ×), `KeepFocus` (gibt den Fokus der Tastatur an ein Feld weiter, wenn ein Block mit ihm darin verschwindet; nach Klick und Tipp nicht), `saved` („✓ Gespeichert“ in der Erfolgsrolle, klein und halbfett, im Kopf einer Karte statt der Statusanzeige oder unter einem Feld, das beim Ändern speichert), `savedLine` (die Zeile der Rückmeldung über den Knöpfen einer Karte: grünes ✓, der Text 13 px in `text-primary`, `role="status"`; der Platz bleibt mit 40 px auch ohne Text frei, damit die Knöpfe nicht springen; Karten ING und Consors in den Einstellungen, banking-import-n4z2a), `flash` (Klasse: Feld, Zeile oder Wert leuchtet kurz; in einer Karte mit `overflow-clip` oder `flashInside` leuchtet die Zeile innen, damit der Ring nicht abgeschnitten wird), `removedRow` („„Regel drei“ gelöscht · Rückgängig“ am Platz; ohne Namen `removedRowUnnamed` „Buchung gelöscht“; `removedRowIn` mit Phase `Removing` „wird gelöscht …“, `Removed`, `Restoring` „wird wiederhergestellt …“, `RestoreFailed` rot mit Grund darunter und „Erneut“, `RestoreUnclear` gelb mit dem ganzen Satz darunter, wenn das Zurückholen abbrach), `stateHint` (Zustand der Seite am Ort, gelb getönt: „! Beträge nicht neu gelesen, sie können veraltet sein.“, darunter kleiner der Grund, rechts „Neu laden“, laufend gedämpft mit `aria-busy`; Budget unter „Zu verteilen“ und im Tab Historie, budgeting-gtrgk). Töne `Ok`, `Warning`, `Error`, `Running`, `Info`. Ab 1024 px die Rückmeldungen am Ort: Bestätigung am Feld, Leuchten, Zeile „gelöscht“ und Zeile im Sheet | Zustand der Seite ohne Aktion → `ErrorDisplay.notice`; blockierende Fehler → `ErrorDisplay`/`Modal`; Fehler zu einer Eingabe → am Feld (`Input.groupWithError`, `ErrorDisplay.inline'`) |
| **Stats** | KPI-/Kennzahl-Kacheln: `withIcon`, `withTrend`, `transactionCount`, `syncCount`, `grid*`, ohne Farbstreifen; Monatsbalken `monthBars`, `monthBarsChosen` (vorgewählter Balken, nur im Styleguide) und `monthBarsPlaceholder` (beim Laden, gleich hoch); Mini-Balken `sparkBars`, `sparkBarsLabelled` und `sparkBarsPlaceholder` (Seite Targets prüfen); gestapelte Balken mit Auswahl `stackedMonthBars` (Report „Vermögen“, ledger-xk67j); Regeln in §2 Monatsbalken; `panelFigure` (Summen-Kachel im Panel ohne Auswahl: Fläche `surface-card`, Rand `border-subtle`, Radius 10 px, 12 px oben und unten, 14 px seitlich, ohne Hover; Bezeichnung 12 px `text-secondary` im normalen Satz, 4 px darunter der Wert in Mono 600, 17 px; die Farbe des Werts setzt der Aufrufer, design-system-y63wj; Werte über `Money.panelFigureValue` und `Money.availableFigure`, budgeting-me13q) | Vollständige Tabellen → `Table`; einzelner Betrag im Fließtext → `Money`; `panelFigure` außerhalb eines Panels → `view` |
| **Money** | **Jede** Geldanzeige, setzt die Vorzeichen-Farbe automatisch, ohne Glow: `available` (Auswahl, §2), `toBeBudgeted` (Zu verteilen an derselben Stelle, ein von erwarteten Einnahmen gedecktes Minus in `attention`, budgeting-wht0m), `afterAmount` (Verfügbar danach: fett, rot unter 0, grün bei genau 0), `simple`, `large`, `hero`, `noSign`, `fromMoney`, `accountChoiceRow` (Zeile der Kontowahl im Sheet: Name und Saldo in Primärtext, Trennlinie, beim gewählten Konto nur Haken und Akzentrahmen, dazu `aria-current="true"`, Fokusrand nach innen; im Sheet „Konto“ optional ein kurzer Hinweis unter dem Namen („weicht ab“, „neues Papier“, „nicht zugeordnet“, ledger-t0na2), die Zeile bleibt 56 px hoch; ledger-d9z3n, seit ledger-zf6zg auch die Kontowahl in „Neue Buchung“, dort ohne Hinweis), `accountHint` (dieser Hinweis, 11 px in `attention`, gleich in Seitenleiste, Kontowahl und an den Konten der Übersicht), `balanceInline` (Kontostand im Fließtext: Mono ohne Plus, negativ Rot, sonst gedämpft oder in der Farbe der Zeile, Größe vom Aufrufer; Kopf am PC im Kassenbuch, ledger-cnaz3, Saldo im Feld der Karte ING in den Einstellungen und, 12 px gedämpft, die Summe am Kopf „Vermögen“ der Kontowahl; das Feld „Konto“ im Kassenbuch zeigt den Stand über `Input.selectFieldWithAmount`), `accountBalance` (Kontostand ohne führendes Plus, für Kontostände-Leiste und -Liste), `entryTone` (Ton einer Buchung aus ihrem eigenen Betrag und gelöscht: Eingang über 0, Ausgabe unter 0, neutral bei 0 und gelöscht; ADR 0049 Nachtrag 2026-12-14, ledger-gssdy), `entryAmountClass` (Klassen des Tons in einer Liste: Eingang Mono 600 `success-soft`, Ausgabe und neutral Mono 500 `text-primary`), `entryAmount` (Betrag einer Buchung in einer Buchungsliste mit „+“ vor Eingängen; `Table.amountCell`, `Detail.amount`, `ReviewCard.amount`, `ReviewCard.matchRow` und `Report.drillEntries` nehmen den Ton von dort; `listAmount` und `signedListAmount` bleiben neutral für Summen und Bewegungen), `balanceUnavailable` (gedämpfter Strich an der Stelle eines Kontostands nach einem Ladefehler; beim Laden steht dort `Loading.amountSkeleton`), `availablePill` (Pille Verfügbar, design-system-y63wj: Mono 600, `tabular-nums`, ohne „+“, mit €, nie gekürzt, 14 px; am Handy 4 px oben und unten, 10 px seitlich, Radius 13 px, ab `md` 3 px und 10 px, Radius 12 px; der Ton kommt aus `availableTone`: Geld da `success-soft` auf `pill-success-fill` mit Kante innen 1 px `success` 32 %, 0 `text-muted` auf `surface-elevated` ohne Kante, Minus `error` auf `pill-error-fill` mit Kante innen 1 px `error` 40 %), `panelFigureValue` (Wert einer Summen-Kachel `Stats.panelFigure`: Text mit €, ohne „+“, ungefärbt, die Kachel stellt Mono 600 17 px und `text-primary`; budgeting-me13q), `availableFigure` (Verfügbar in einer Summen-Kachel als Einzelbetrag nach §2: über 0 `success`, 0 `text-muted`, unter 0 `error`, Ton aus `availableTone` über `availableFigureClass`; budgeting-me13q) | Nicht-monetäre Zahlen → `Presets.monoNumber`; `availablePill` nur in der Spalte Verfügbar der Budget-Liste, Picker, Inspektor und Verschieben behalten `available` |
| **Table** | Dichte tabellarische Daten (Desktop), inkl. `headerCell`/sortierbar/`sticky`; `RowProps.OnClickWithKeys` meldet beim Klick auf die Zeile Strg/Cmd und Umschalt (Mehrfachauswahl §7.7, ein Umschalt-Klick markiert keinen Text); `calmRowTwoLine` (zweizeilige Zeile der ruhigen Tabelle, ledger-qj7tk, Positionen eines Depots: 56 px, je Zelle zwei Zeilen, klickbar; gewählt `bg-surface-hover` mit `aria-selected="true"`, mit Marke „neu“ die gelbe Statuskante `ListRoles.statusEdge`) | Mobile Listen mit Zeilen-Aktionen → Card-Liste + `Swipe`; einfache Key-Value-Paare → `Card` |
| **Report** | Bausteine eines Reports (budgeting-jjy6p, Seite Reports): `stepButton` (‹ „Früherer Zeitraum“, › „Späterer Zeitraum“, im Report „Vermögen“ am Handy auch „Früherer Stichtag“, „Späterer Stichtag“, am PC 36 px, am Handy 48 px, Rand `border-strong`; gesperrt mit `aria-disabled` statt `disabled`, Rand und Fläche bleiben, nur der Pfeil steht in `text-muted`, ein Druck tut nichts und der Fokus bleibt), `menuButton` (öffnet ein Menü, Beschriftung halbfett, Zusatz gedämpft „· Jul – Dez 2026“, Pfeil nach unten; am Handy volle Breite), `periodOptions`/`periodOption` (Radio-Zeilen mit Zeitraum rechts gedämpft, gewählt auf getönter Fläche und mit `aria-current`; in `PickerParts.ShortChoiceFor` eine kurze Auswahl nach §7.9), `monthSelect` („Von“, „Bis“ über `Input.select`), `categoryFilter` (Suche, „Alle“, „Keine“, „<n> von <m>“, je Gruppe ein Kästchen mit Zahl, eingerückt ihre Kategorien, abgewählt grau, wirkt sofort), der Schalter für alle Gruppen im Kopf (budgeting-ys1w7, `Button.quietToggle`: am Handy 48 × 48 px neben dem Kategorien-Knopf, am PC 36 px hinter ihm; „Alle Gruppen aufklappen“, solange eine Gruppe zu ist, sonst „Alle Gruppen zuklappen“, den Stand sagt der Name; nur, wenn die Tabelle eine Gruppe zeigt, nicht beim Laden, nach einem Fehler und im leeren Zustand; wirkt nur auf die Gruppen, „Aufklappen“ öffnet auch einen zugeklappten Abschnitt „Ausgaben“) und `table` (`Wide` am PC in einer Karte, Zeile 34 px, Kopf und erste Spalte fest; `Narrow` am Handy randlos, erste Spalte 136 px fest mit Schatten, Zeile 48 px, die Spalten wischen). Zeilen: `Section` (Display-Schrift 15 px, auf- und zuklappbar), `Group` (halbfett mit Pfeil; der Kopf von `Section` und `Group` klappt über die ganze Zelle samt Innenabstand und hebt sich am PC auf `surface-hover` wie die Zeilen in „Braucht dich“, `RowHover.row`, deckend in der festen Spalte, design-system-r7e1m), `Item` (eingerückt), `Total` (getönt `surface-report-total`, halbfett), `Empty` (leerer Zustand über die ganze Breite mit Satz und Knopf, §7.12: „Keine Kategorie gewählt.“ mit „Alle wählen“). Beträge in Mono mit gleich breiten Ziffern; Töne `Plain`, `Soft`, `Muted` (0,00), `Outlier` (Zelle `surface-report-outlier`, Betrag `attention-soft`), `Gain`/`Loss` nur im Netto; laufender Monat getönt `surface-report-running`. Buchungen zu einem Betrag (budgeting-rp097): ab 768 px ist ein Monatsbetrag einer Zeile mit Buchungen ein Knopf über die ganze Zelle (`CellAction`, beim Zeigen ein leiser Rand `border-strong`, die gewählte mit Rahmen 1,5 px im Akzent `ReportTones.selectedCell` und `aria-current`), am Handy öffnet ein Tipp auf die Zeile (`Row.Open`, der Name ist der Knopf); ab 1280 px (Ausnahme zu §7.6) das Panel in der Hülle `Detail.panelWith` mit `drillHead` (Gruppe und Monat 12 px gedämpft, Name Display 18 px, ×), `drillAmount` (Betrag Mono 22 px `FontSizes.drillAmount`, rechts der Satz zum Ø 12 px, gelb `attention-soft` nur beim Ausreißer, sonst `text-muted`), `drillEntries` (Datum Mono 12 px gedämpft, Payee, Betrag Mono; im Sheet 48 px in 14 px nach Skizze Board D, ab `xl` im Panel 40 px in 13 px; Beträge im Vorzeichen des Reports, eine Einnahme ohne „+“, anders als in den ruhigen Listen) und `ledgerLink` („Im Kassenbuch zeigen →“ im Akzent); unter 1280 px das Sheet (`BottomSheet.viewHeldWithOverline`, die Gruppe klein über dem Titel, nach einem Klick auf einen Monatsbetrag mit diesem Monat) mit `figureTiles` (zwei Kacheln auf `surface-app`, Radius 10 px `Radius.tile`), `monthLines` (je Monat 48 px: Name, Balken 10 px `ReportTones.bar`, der laufende `barRunning`, ein Ausreißer `barOutlier` auf `outlierLine`, Betrag Mono; der gewählte Monat mit Akzentkante `ListRoles.selectedEdge` und `aria-current`, die Fläche `selectedFill`, ein gewählter Ausreißer behält die gelbe) und `monthEntriesHead` („November · 6 Buchungen“ 14 px halbfett, Linie oben). Report „Vermögen“ (ledger-xk67j): `menuButtonFluid` (wie `menuButton`, eine Klassenliste für beide Geräte: am Handy volle Breite ohne Zusatz, bei „Frei“ mit dem Zeitraum als Beschriftung, ab `md` so breit wie der Text mit Zusatz), `changeFigure` (eine Veränderung in Mono mit Vorzeichen: `success-soft`, im Minus rot, bei 0 in der Farbe der Umgebung; unter der Summe und in `legendTile`) und `legendTile` (Kachel auf `surface-app` mit Farbfeld 10 px, Name 12 px, Wert Mono 17 px halbfett, darunter die Veränderung in `success-soft`, im Minus rot, bei 0 neutral, und seit wann; ohne Vergleich nur der Grund; Legende zu `Stats.stackedMonthBars`). Report „Ausgabenentwicklung“ (budgeting-s0shb): `figureTilesBeside` (`figureTiles` neben der Summe einer Karte, ab `md` 320 px breit), `trendHead` (Gruppe 12 px, Name Display 18 px, kompaktes × 32 px), `trendAmount` (Differenz Mono 22 px in Gelb `SpentMore` oder Grün `SpentLess`, daneben „mehr als davor“), dazu `drillEntry` (eine einzelne Buchung aus `drillEntries`) und `ledgerLink` | Eine Liste von Buchungen oder Kategorien mit Auswahl und Panel → `Table` oder ruhige Liste (§2); eine Auswahl mit „Übernehmen“ → `CategoryMultiSelect` |
| **Loading** | Ladezustände: `spinner`, `centered`, Skeletons (`txListSkeleton`, `tableSkeleton`, `statsGridSkeleton`, `cardSkeleton`, `amountSkeleton` für einen Betrag, `bar` für einen Balken mit eigenen Maßen und `barOnElevated` für denselben auf `surface-elevated` oder `surface-hover` (Platzhalter der Budget-Liste und der Vorschau Targets anwenden, budgeting-wnkgj), `firstItemListSkeleton` für eine Liste mit großem ersten Eintrag und Knopf wie „Zu tun“, gleich hoch wie das Ziel mit einem Eintrag mehr als Zeilen, `cardListSkeleton` für eine Karte mit mehrzeiligen Zeilen wie die Regeln am Handy) | Inhalt da → echten Inhalt zeigen; Fehler → `ErrorDisplay` |
| **ErrorDisplay** | Fehlerdarstellung: `inline'` (Feldfehler), `inlineAttention` (wie `inline'` in Gelb mit `Icons.warning`: der Ausgang ist unsicher, weil die Antwort des Servers fehlt, „Antwort auf das Speichern fehlt. …“ in den Karten Comdirect und Sync-Einstellungen; eine Ablehnung des Servers bleibt `inline'`), `fieldProblem` (eins von beiden zu einem `FieldProblem`, `Refused` oder `Unclear`: Suchfeld der Payee-Auswahl, „Buchung löschen“, ledger-y73w7; über „Buchung anlegen“ in Panel und Dialog, ledger-v8ejy), `attentionNote` (Gelb ohne Symbol, Text `attention` 13 px auf getönter Fläche mit kräftigerem Rand: der Grund einer gesperrten Aktion an einer Zeile unter der Liste, „<Name> steht an 3 Steckbriefen. …“ in der Karte Personen, factsheets-pqk6h; auch warum nichts zu tun ist, „Es kommen noch erwartete Einnahmen von 560,00 €. …“ unter dem Status von „Minus ausgleichen“, budgeting-wht0m), `attentionNoteSlot` (der feste Platz dafür: immer gerendert als leere Live-Region mit `aria-live="polite"`, gefüllt erst beim Tipp auf die gesperrte Aktion wie `Feedback.sheetLineSlot`, damit auch der Screenreader den Grund hört; leer ohne Abstand im Stapel), `attentionNoteSlotXs` (derselbe Platz mit Text in 12 px statt 13 px, Fläche, Rand, Farbe, Live-Region und Ziel von `aria-describedby` gleich: wenn die Ansicht sonst über drei Schriftgrößen käme, §7.14; Karte Personen in den Einstellungen, factsheets-f5rb3), `cardCompact`/`card`, `hero` (große Operation), `fullPage`, `forRemoteData`, `notice` (Gelb, braucht dich, kein Fehler, ADR 0087 Punkt 3), `noticeWithLead` (wie `notice` mit fettem Anfang in `text-primary`: „**Push-TAN bestätigen.** Öffne die Comdirect-App …“ im Sheet „Abrufen“ und in der Karte Comdirect), `infoWithLead` (Hinweis in Blau mit fettem Anfang, Aufbau wie `noticeWithLead`, `role="status"`, nichts zu tun: „**Der Abruf läuft noch.** Er dauert länger als 2 Minuten. …“ im Sheet „Abrufen“), `hintWithLink` (Hinweis in Blau mit einem Link nach außen im Satz, Link im Akzent mit `Icons.externalLink`, am Handy 48 px Trefferfläche: „Comdirect API“ in der Karte Comdirect), `pinnedMessages` (die Hülle der Meldungen ohne Feld beim Hauptknopf, §7.13 Platz 2, außerhalb des rollenden Inhalts und damit immer sichtbar, je Meldung ein `inline'` oder `inlineAttention`, 8 px dazwischen: `UnderSheetHead` im festen Bereich von `BottomSheet.withHeadPinned`, 12 px oben und 4 px unten; `AboveButtonBar` am PC zwischen rollendem Inhalt und Knopfleiste eines Panels, 20 px seitlich, 12 px oben und unten; Formular eines Steckbriefs, factsheets-n5b2z; ohne Meldung ruft der Aufrufer sie nicht, nicht für Fehler zu einer Eingabe, die stehen am Feld) | Kurzes Erfolgs-/Info-Feedback → `Feedback` (§7.13); Pflichtfeld-Hinweis → `Input.group*` |
| **Icons** | SVG-Icons mit `Size`×`Color`-Tokens (`Icons.sync MD Accent`, …); `pause` (zwei Striche, Strich 2, runde Enden: Target für den Monat pausieren) und `spinnerArc` (offener Bogen, dreht, ohne Bewegung bei reduced-motion: an der Stelle eines Symbols läuft dessen Aufruf), beide mit Größe `Row` (20 px am Handy, 16 px ab `md`) in `Button.rowIconAction` (budgeting-z3we7); `flagSolid` (gefülltes Flag, nur im Hinweis auf eine offene Rückfrage in `Icons.Question`; vor einem Eintrag in „Zu tun“ steht `flag` in Größe `XS`, ledger-g6jy5), Größe `Mark` (15 px, nur für den Haken in einem Kästchen von `Button`); `pin` (Umriss, nicht angepinnt) und `pinSolid` (gefüllt, angepinnt, im Akzent) im Kopf des Kategorie-Details (`Button.pinToggle`) und im Block „Angepinnt“ der Übersicht; `sync` (zwei Kreispfeile) nur für „Aktualisieren“ im Kopf der Einstellungen und den Sync, `fetch` (Pfeil nach unten in eine Ablage) nur für „Abrufen“, den Comdirect-Abruf mit Push-TAN, damit die beiden im Kopf am Handy ohne Rand und Tooltip auseinanderzuhalten sind; `tag` (Etikett, Umriss) nur für die Kategorien: Knopf „Kategorien verwalten“ im Kopf der Budget-Seite (`Button.headTool`, budgeting-px4n7, budgeting-hv4t8); `idCard` (Ausweis: Rechteck mit Kopf und zwei Linien) nur für den Ort Steckbriefe, groß über „Noch kein Steckbrief“ auf der leeren Seite (factsheets-rxszj) und 16 px (`XS`) vor dem Namen in der Zeile zum Steckbrief im Kategorie-Detail des Budgets (`JumpRow.inspector`, factsheets-zpdet) | Eigene rohe `<svg>` inline (Drift) — fehlt ein Icon, hier ergänzen; `flagSolid` als Schmuck oder in einer anderen Farbe als der Flag-Farbe; `Mark` außerhalb dieses Hakens → `XS`/`SM`; `pin`/`pinSolid` für etwas anderes als das Anpinnen auf der Übersicht |
| **Navigation** | Die fünf Orte (§7.4), einmal in der Haupt-`View.fs`: am Handy `bottomBar` (Leiste unten, gleich breite Spalten, Symbol 22 px über Text 12 px, an der Übersicht Buddys Kopf 36 px statt eines Symbols, 60 px plus Safe-Area, aktiv im Akzent mit `aria-current="page"`, an der Übersicht nur die Beschriftung), von 768 bis 1023 px `rail` (72 px, Symbol über kurzer Beschriftung, an der Übersicht Buddys Kopf 36 px, unten das Zahnrad, keine Konten), ab 1024 px `sidebar` (232 px, Marke, Ort-Zeilen 40 px, Abschnitt „Konten“ mit Zeilen 34 px und Saldo in Mono, gewähltes Konto mit Akzentstrich links, unten „Einstellungen“); dazu `pageContent`/`pageContentFull` (Abstand zur Navigation) und `appWrapper`. Vorschau ohne `fixed`: `bottomBarPreview`, `railPreview`, `sidebarPreview`; `Props.OverviewCount` (die Zahl der zu prüfenden Buchungen an der Übersicht in Rail und Seitenleiste, gelb mit `aria-label` „n zu prüfen“, bei 0 ohne Zahl); `SidebarAccount.Hint` (ein kurzer Hinweis unter dem Kontonamen, 11 px in `attention`, die Zeile wird dafür höher: „weicht ab“, ledger-j7ke3); `userName` (über `Props.UserName` der Name des Nutzers dieses Geräts rechts am Eintrag „Einstellungen“ der Seitenleiste, 12 px `text-muted`, gekürzt, ohne eigenen Klick, infrastructure-hndrc); `brandMark` (Zeichen der Marke: Buddys Kopf aus dem Master als Kachel auf `Backgrounds.void'` (`--bg-app`) ohne Rand, mit Radius `BrandMark.radius`, Größen `MarkSmall` 24 px, `MarkSide` 30 px in der Marke der Seitenleiste, `MarkLarge` 64 px, mit einem von drei Gesichtern `BuddyFace.Green`, `Yellow`, `Red`, in der Seitenleiste das zum Budgetstatus (§2, design-system-de2yr); das Bild bleibt unverändert, design-system-x1abn; die Kachel der Seitenleiste ist der Auslöser für den Flug, der Knopf der Marke hat deshalb `aria-label`, aber keinen `title`; an der Übersicht in Leiste und Rail steht derselbe Kopf freigestellt ohne Kachel, 36 px (`BrandMark.free`), dort löst der Finger auf dem ganzen Ort aus, die Maus nur auf dem Kopf, design-system-jynde); `buddyFlight` (Bühne für Buddys Flug und den Wechsel seines Gesichts, §6: einmal in der Haupt-`View.fs`, sonst unsichtbar, ohne Klicks und für Screenreader verborgen, design-system-bf7ry, design-system-de2yr); `sidebarGroupHead` (Kopf einer Kontengruppe der Seitenleiste, ledger-qj7tk: „Budget“ ohne Summe wie bisher „Konten“, Mono 11 px, Großschrift, `tracking-[0.14em]`, `text-muted`; „Vermögen“ mit der Summe der Konten außerhalb des Budgets rechts in Mono 12 px `tabular-nums` ohne Großschrift; die Gruppen kommen über `SidebarAccountGroups`) | Aktionen innerhalb einer Seite → `Button`; Erfassen, Abrufen oder Sync als Eintrag (§7.4); `OverviewCount` für eine andere Zahl als die zu prüfenden Buchungen oder in der Leiste unten; die ganze Figur in der App (nur im App-Symbol und im Flug), `buddyFlight` für andere Anlässe als die in §6, Grün oder Orange der Figur als UI-Farbe (`standards/frontend/brand/README.md`) |
| **PageHeader** | Seitentitel: `simple`, `withSubtitle`, `withActions`; `Props.SubtitleView` (Untertitel mit eigenem Aufbau in derselben Zeile und Schrift, im Kassenbuch am PC „Konto · Saldo“ mit dem Saldo in Mono, ledger-cnaz3); `top` ist der Kopf eines Orts oder einer Unterseite nach dem Prototyp (optional „Zurück“, Titel 20 px in der Display-Schrift, Untertitel 12 px gedämpft, Aktionen rechts), `topAboveTabs` derselbe Titel ohne Abstand nach unten direkt über einer Tab-Leiste (Seite Reports, ledger-xk67j), `backButton`/`backButtonFor` das „Zurück“ mit Pfeil nach links (am Handy 48 px hoch), `backButtonNamed` dasselbe mit dem Namen des Ausgangspunkts statt „Zurück“ und `aria-label` „Zurück zum …“ (über dem Kopf der Zielseite nach einem Sprung zwischen Budget, Steckbriefen und Kassenbuch: „‹ Budget“, „‹ Steckbriefe“, factsheets-zpdet), `iconButton` der Symbolknopf im Kopf (Symbol 22 px, am Handy 48 × 48 px, am PC 44 × 44 px, etwa „Abrufen“ (`Icons.fetch`) und „Einstellungen“ in der Übersicht, „Abrufen“ im Kassenbuch am Handy). Kein `title` am Symbolknopf, der Name kommt über `aria-label`; das Ausblenden ab einer Breite setzt eine Hülle um den Knopf | Karten-Titel → `Card.header`; Abschnittstitel → `Card.headerSimple`/`Presets.sectionHeader` |
| **JumpRow** | Zeilen, die an einen anderen Ort springen (factsheets-zpdet, Skizze „Budget-Inspektor“): `inspector` die Zeile zum Steckbrief zwischen Kopf und Tabs im Kategorie-Detail des Budgets, 40 px am PC, 48 px am Handy, Radius 8, 13 px, Fläche `surface-card` im Sheet und ab 1024 px eine Stufe heller (`Backgrounds.surfaceFromLg`) im Panel; Zustände `Single` (Ausweis-Symbol 16 px, Name, vorgelesen „Steckbrief: <Name>“, rechts der kurze Termin in `text-secondary`, bald in Gelb, und „›“), `Several` („N Steckbriefe: A, B ›“), `Create` („+ Steckbrief anlegen“, gestrichelter Rand `border-strong`, Schrift im Akzent) und `Pending` (Platzhalter in der Höhe der Zeile, solange das Lesemodell lädt); `detail` die Sprung-Zeile „… ›“ unter den Feldern eines Steckbriefs („Kategorie „X“ im Budget ›“, „Buchungen der Kategorie ›“), Linie `border-subtle` darunter, im Panel am PC 12 px Innenabstand oben und unten, im Sheet 48 px hoch in 15 px; Hover beider Varianten am PC wie die Zeilen in „Braucht dich“: Fläche `bg-surface-hover` mit `transition-colors`, über Tailwinds `hover:` (am Handy ohne Wirkung), design-system-mwbje | Ein Sprung im Kopf einer Seite → `PageHeader.backButtonNamed`; eine Listenzeile, die etwas wählt → `Button.selectableListRow`; eine Aktion ohne Ortswechsel → `Button` |
| **Primitives** | Layout-Bausteine: `Container`, `Stack`/`HStack`, `Grid`, `Spacer`, responsive Sichtbarkeit (`mobileOnly`/`desktopOnly`) | Visuell gestylte Blöcke → `Card`; Token-Klassen reichen für Spacing |
| **Tokens** | Quelle aller Klassen-Konstanten (§3) — überall referenzieren | Niemals umgehen: rohe Tailwind-/Hex-Klassen sind Drift |
| **Form** | Submit-Buttons mit Required-Field-Gating: `submitButton(WithIcon/Secondary)` deaktivieren bei fehlenden Pflichtfeldern und zeigen den eigenen Aufruf über `IsBusy` (Spinner, der Fokus bleibt); `submitButtonBlock` wie `submitButton`, aber ohne Symbol und auch ab `md` über die volle Breite: die rechte Hälfte des Knopfpaars „Abbrechen“ (`Button.Outline`) und Speichern im Fuß von Panel und Sheet (Prototyp `.btnrow`, Regel-Formular), `isLocked` sperrt ihn, solange das Formular eine Frage stellt; `conflictQuestion` für diese Frage am Ende des Formulars („Welche Regel gewinnt?“, categorization-k57rh): gelbe Karte (Rand `attention/40`, Fläche `attention/10`) mit Titel, Sachverhalt, zwei Antworten `conflictOption` als Radio-Gruppe (mindestens 52 px, gewählt mit Rand und Fläche im Akzent, keine vorgewählt, Pfeiltasten wählen, ein Halt für die Tab-Taste, gesperrt gedämpft ohne Hover) und einem Satz, was die Antwort bewirkt; `submitButtonBusy` wie `submitButton` für einen Knopf, der den Fokus haben kann: läuft der eigene Aufruf, gilt `IsBusy` (Spinner, `aria-disabled` und `aria-busy`, kein `disabled`, der Fokus bleibt), eine fremde Sperre setzt `disabled` (erste Einrichtung der Karte Comdirect); `submitState` und `missingFieldsHint` für ein Knopfpaar „Abbrechen“ und Speichern mit Pflichtfeldern (Bearbeiten der Karte Comdirect: der Zustand des Knopfs und der gelbe Hinweis darunter); `buttonPair` für zwei Knöpfe am Ende eines Formulars in Karte, Panel oder Sheet: links der zweite Knopf ohne Füllung (`Button.Outline`, meist „Abbrechen“), rechts die Hauptaktion mit `IsBusy`, beide `Button.Pair`, ab `md` gleich breit, am Handy wächst jeder von seinem Text aus (Karten Comdirect, ING, Consors und Sync-Einstellungen, „Jeden Monat erwarten“, budgeting-sctz7) | Reine Felder → `Input`; freie Buttons → `Button` |
| **Explanation** | Die Erklärung zu einer Zahl im Kopf (budgeting-hv4t8, Skizze „Budget-Kopf: Überziehung erklären“), die Überziehung der Budget-Seite: `popover` ab 1024 px unter seinem Knopf (420 px breit, Fläche `surface-elevated`, Rand `border`, Schatten, Radius 12 px, Innenabstand 18 px, unten 16 px, 12 px zwischen den Teilen, `role="dialog"`; Esc, ✕ und ein Klick daneben schließen; nach Esc und ✕ steht der Fokus wieder auf dem Knopf, nach einem Klick daneben bleibt er, wo geklickt wurde, wie bei `FilterPopover`; der Knopf hält seinen `mousedown` zurück) mit `popoverHead` (Titel Display 17 px halbfett, ✕ 32 px „Schließen“); unter 1024 px derselbe Inhalt in `BottomSheet.view` (Griff, Titel, ✕ 48 px), Esc schließt auch dort über `escapeCloses`. Teile: `sentence` (13 px am PC, 14 px am Handy, Zeilenhöhe 1,5, `text-secondary`), `cause` (Ursache mit Linie oben, Name 14 px, am Handy 15 px, darunter 12 px `text-secondary`, rechts Betrag Mono 600 in `error` und „›“; mindestens 52 px, am Handy 56 px; ohne Wirkung ohne „›“, etwa eine gelöschte Kategorie), `sectionTitle` (zweiter Abschnitt mit Linie darüber), `afterNote` (12 px `text-secondary` mittig unter dem Hauptknopf, am Ende der Betrag; ist er negativ, steht nur er in `error`, budgeting-xzcnk, von erwarteten Einnahmen gedeckt in `attention`, budgeting-wht0m) und `returnFocus` (nach dem Schließen zurück auf den Knopf, §7.8). Hauptknopf `Button.viewBlock` in `Primary`, 40 px am PC, 48 px am Handy; „Zum <Monat> ›“ als `Outline`; das Ergebnis über dem Hauptknopf als `Feedback.sheetLineWrapping` | Eine Auswahl oder ein Filter → `FilterPopover`; eine Frage mit Bestätigung → `Modal` oder `BottomSheet.confirm` |
| **BottomSheet** | **Mobile** Auswahl-/Picker-Flows (keyboard-aware): `view`, `inspector` (immer gerendert, fährt über `IsOpen` ein und aus und hält dabei seinen Inhalt, feste Höhe 500 px, fester Bereich zwischen Kopf und Inhalt, der ab 55 % Höhe in sich scrollt, wird mit Tastatur kleiner; mit `Footer` ein fester Fuß unter dem scrollenden Inhalt (`rule-sheet-footer`), am Handy für einen Hauptknopf, der ohne Scrollen erreichbar bleiben muss: „Target speichern“ im Tab Target und im Sheet „Anpassen …“ auf Targets prüfen, dort mit „Abbrechen“ (`Button.Outline`) links daneben als Paar nach §5, Entscheidung Roman 2026-12-11, budgeting-m4r3z; die anderen Tabs haben keinen Fuß. Eine Rückfrage (`confirm`, `confirmDanger`) steht nie im Fuß, sondern am Ende des scrollenden Inhalts; während `confirm` offen ist, bleibt der Knopf im Fuß gesperrt stehen, während `confirmDanger` offen ist, ist der Fuß leer), `tallInspector` (wie `inspector`, aber nur offen gerendert, ohne Ausfahren und ohne gehaltenen Inhalt, Höhe Viewport minus 72 px, der Untertitel bricht um statt gekürzt zu werden; für eine lange Liste von Feldern, die mehrere Zeilen zugleich zeigen muss: Sheet „Minus ausgleichen“, budgeting-q8m4z. Für einen Inhalt, der beim Blättern stehen bleiben oder ausfahren soll, bleibt `inspector`), `viewHeld` (wie `view`, immer gerendert, fährt über `IsOpen` ein und aus und hält beim Ausfahren seinen letzten Inhalt samt Fuß, zu nicht bedienbar; für ein Sheet, dessen Inhalt beim Schließen wegfällt oder wechselt: Sheet „Angepinnt“, Sheet „Abrufen“), `viewBelowLg` (wie `view` mit `data-testid` am offenen Sheet, nur unter 1024 px (`lg:hidden` an der Hülle, ab 1024 px ohne Sperre des Scrollens): ab 1024 px steht an seiner Stelle ein Panel oder Dialog; Detail einer Position und „Neues Papier im Depot“ im Kassenbuch, ledger-qj7tk. Steht an seiner Stelle ein Dialog mit Feldern, wird je Breite nur eine Hülle gerendert (`Viewport.isInspectorPanelViewport`), sonst gibt es jedes Feld zweimal), `viewWithBack` (wie `view`, mit eigenem Weg für die Zurücktaste am Handy, §7.1 Punkt 5; Filter-Sheet im Kassenbuch, dessen × auch aus einer Auswahl heraus alles schließt), `chipButton`, `chipButtonTouch` (derselbe Chip mit 48 px Trefferfläche am Handy, Zuletzt-Chips beim Erfassen), `sectionTitle`, `confirmDanger` (Rückfrage vor einer zerstörenden Aktion als Block im Sheet, Gegenstück zu `Modal.confirmDanger`: Titel, Text, "Abbrechen" und der rote Knopf, `role "alertdialog"` mit `aria-labelledby`, ohne `aria-modal`, weil sie im Fluss des Sheets steht und den Fokus nicht fängt, beim Öffnen hat "Abbrechen" den Fokus, Escape bricht ab, nach dem Schließen geht der Fokus über `ReturnFocus` auf den Knopf, der sie geöffnet hat: nach "Abbrechen" wieder bedienbar, nach dem Bestätigen mit dem laufenden Aufruf (`IsBusy`). Das nur, wenn der Fokus beim Schließen noch in der Rückfrage lag oder auf `body` gefallen ist (Abbrechen, Escape, Bestätigen); schließt sie, weil im Feld darüber getippt wurde, bleibt der Fokus im Feld; höchstens eine Rückfrage zugleich, solange sie offen ist, warten die übrigen Aktionen des Tabs; ohne Zeitlimit, sie schließt nur über Abbrechen, Escape oder Bestätigen. `confirmDanger` steht auch im Fluss einer Karte außerhalb eines Sheets, am Handy und am PC: „Bank trennen?“ in der Karte Comdirect der Einstellungen, Entscheidung Roman 2026-12-03; dort gilt „Desktop-Dialog → `Modal`“ nicht), `confirm` (dasselbe mit dem Knopf der Hauptaktion vor einer Aktion mit Folgen, Gegenstück zu `Modal.confirm`, etwa der Wechsel der Art eines Targets im Tab Target und im Sheet der Seite Targets prüfen), `withHead` (Sheet fast über den ganzen Bildschirm mit eigenem Kopf statt Titel und Schließen: eine Zeile 56 px mit Linie `border-subtle` darunter, darin `headAction` als Textknopf 48 px hoch in 15 px, `Quiet` in `text-secondary` („‹ Übersicht“, „Abbrechen“), `Lead` im Akzent halbfett („Bearbeiten“, „Speichern“), beschäftigt wie Button `IsBusy` mit Spinner vor dem Text; `headActionLocked` derselbe Knopf gesperrt ohne Spinner (`disabled`, `opacity-50` wie `Detail.panelButton`), etwa „Abbrechen“, solange das Formular eines Steckbriefs speichert oder löscht (factsheets-grmc9); dazu `headTitle` (Titel mittig in der Display-Schrift halbfett, 15 px) oder `headSpacer`; der Titel der Props benennt das Sheet nur für den Screenreader; Detail und Formular eines Steckbriefs am Handy, factsheets-rxszj); `viewPinned` (wie `view`, mit demselben festen Bereich unter dem schlichten Kopf: „Seite nicht gewechselt“ über Payee und Memo der Karte, ledger-qbt3r), `withHeadPinned` (wie `withHead`, dazu ein fester Bereich zwischen Kopf und rollendem Inhalt, `.sheet-pinned`: für Meldungen, die zum Hauptknopf im Kopf gehören und immer sichtbar bleiben müssen, §7.13 Platz 2; Meldungen ohne Feld im Formular eines Steckbriefs, factsheets-n5b2z; nicht für Fehler zu einer Eingabe, die stehen am Feld, und nicht ohne Hauptknopf im Kopf). Tasten: ein offenes Sheet bekommt sie zuerst und verbraucht sie, Esc und die Zurück-Geste schließen nur das Sheet (§7.8); eine Auswahl im Sheet folgt §7.9, am Handy ohne Autofokus | Desktop-Dialog → `Modal`; einfaches Dropdown → `Input.select`; ein zweites Sheet über einem offenen Sheet (§7.15) |
| **CategoryPicker** | Jede Wahl genau einer Kategorie, als Split-Ziel mit Konten (§2 „Auswahl“): am PC `popover` und seine Varianten (`popoverRevealed` in einer Karte, die selbst scrollt: nie höher als der Platz darin, die Liste gibt nach, Suche und Fußzeile bleiben sichtbar, „Fragen an dich“), am Handy `sheet`. Aus einem offenen Sheet heraus `sheetContent`: nur der Inhalt des Pickers, er ersetzt den Inhalt des Sheets, das Sheet stellt Titel (`sheetTitle`) und Schließen, nach der Wahl oder dem Schließen kehrt das Sheet zu seinem Inhalt zurück (§7.15): Sheet einer Regel, Neue Buchung, Buchungs-Detail samt Split, Geld verschieben. Tasten nach §7.9: am PC steht der Fokus beim Öffnen in der Suche, ↑↓ bewegen die Markierung ohne Neuaufbau der Liste, Enter wählt, Esc schließt nur den Picker; am Handy kein Autofokus. Ein Klick übernimmt sofort (§7.1). | Mehrere Kategorien wählen → `CategoryMultiSelect`; Freitext für eine Kategorie (§7.2); `sheet` über einem offenen Sheet (§7.15) → `sheetContent` |
| **PayeePicker** | Die Wahl des Payees einer Buchung im Buchungs-Detail und beim Durchgehen: Suchfeld vorbelegt mit dem heutigen Payee, darunter die passenden Payees nach Zahl der Buchungen (höchstens 50), als erste Zeile „„Eingabe“ übernehmen“, wenn die Eingabe kein vorhandener Payee ist. Hat die Buchung einen Payee, steht ganz unten „Payee entfernen“ (`PickerParts.mutedName`, gedämpft ohne Fehlerfarbe, weil die Änderung ein „Rückgängig“ hat; per ↑↓ erreichbar, Enter ohne Markierung wählt sie nie, ledger-pkrwd). Am Handy im Sheet, am PC im Dialog; geöffnet über `Detail.forwardArrow` (Pfeil `›` rechts an der Payee-Zeile, öffnet eine Auswahl, die den Inhalt ersetzt, gleiche Trefferfläche und Sperre wie `Detail.pickerArrow`). Tasten nach §7.9 wie `CategoryPicker`, am Handy kein Autofokus; ein Klick übernimmt sofort (§7.1) | Wahl einer Kategorie → `CategoryPicker`; ein Pfeil, der eine Auswahl neben dem Feld aufklappt → `Detail.pickerArrow` statt `Detail.forwardArrow` |
| **Detail** | Die Bausteine des Buchungs-Details, gleich in Panel und Sheet, Ordnung nach Prototyp Version 17 (ledger-zfj78): `panel`, `emptyPanel` (das Panel ohne Auswahl: ein gedämpfter Satz in der Mitte, ohne Aktion, §7.12; Regeln ab 1024 px), die Übersicht im Panel des Kassenbuchs ohne gewählte Buchung (ledger-rd7gb, Skizze „Kassenbuch am PC“): `overviewPanel` (Hülle, Innenabstand 20 × 24 px, 20 px zwischen den Abschnitten), `overviewHead` (Kontoname 12 px `text-secondary`, darunter `overviewBalance` Mono 28 px auf 34 px halbfett, negativ Rot, oder `overviewBalancePlaceholder` (so hoch wie der Stand, der Kopf springt beim Laden nicht), darunter „Keine Buchung gewählt“ 12 px `text-muted`), `overviewTiles` mit `overviewTile` (zwei gleich breite Kacheln, 12 px Abstand, `bg-card`, Rand `border-subtle`, Radius 10 px, Innenabstand 12 × 14 px; Beschriftung 12 px `text-secondary`, darunter `overviewTileAmount` Mono 17 px halbfett, Eingänge `success-soft` mit „+“, Ausgaben `text-primary` mit „-“, oder `overviewTilePlaceholder`), `overviewTileText` (der Wert einer Kachel als fertiger Text in eigener Farbe, Mono 17 px halbfett wie `overviewTileAmount`: „Einstand“ neutral ohne Vorzeichen, „Gewinn/Verlust“ grün oder rot mit Vorzeichen in der Übersicht eines Wertpapierkontos, ledger-qj7tk), `overviewSection` (Abschnitt mit Kopf, auf beiden Seiten gleich: Kopf wie `ListRoles.groupHeader`, Mono 10 px halbfett, im Kassenbuch auch „Abruf“; erledigt in `success-soft`, design-system-n7q3d; nur Höhe und Einzug der Zeilen gehen je Seite über `OverviewPage`: `LedgerOverview` ohne Einzug, `BudgetOverview` 4 px eingezogen), die gemeinsamen Zeilen von „Braucht dich“ `overviewPickRow` (Zeile, die ein Ding wählt, 48 px: Name 14 px, Wort 12 px im Ton, rechts ein Wert in Mono 14 px im Ton mit „ ›“ oder nur „›“) und `overviewCheckRowWith` (Prüfzeile 48 oder 44 px mit Stand), `overviewCheckRow` (Prüfzeile des Kassenbuchs, 44 px mit Linie `border-subtle`: das Wort 14 px links, rechts erledigt 13 px in `success-soft` ohne Knopf, offen „<n> offen ›“ 13 px in Gelb (der Pfeil mit `aria-hidden`) und die ganze Zeile als Knopf, beim Laden ein Platzhalter), `overviewAccountRow` (Hülle um `overviewPickRow`: Kontozeile 48 px, Name 14 px, „weicht ab“ 12 px und „›“ in Gelb, wählt das Konto), `overviewFetchRow` (Bankzeile 32 px, 13 px, Name `text-secondary`, Zeit `text-primary`), `overviewWordRow` (offene Zeile des Kassenbuchs mit einem Wort statt einer Zahl, 44 px wie `overviewCheckRow` offen: links das Label 14 px `text-primary`, gekürzt mit `title`, rechts „<Wort> ›“ 13 px in Gelb, die ganze Zeile ein Knopf, optional mit einem längeren Satz als `title`; „Kauf oder Verkauf · nicht zugeordnet“ und je neues Papier „<Name> · neu“ in der Übersicht eines Wertpapierkontos, ledger-qj7tk), die Übersicht im Budget-Panel ohne gewählte Kategorie (budgeting-me13q, Skizze „Auge führen“): `budgetOverview` (Inhalt in der Hülle `panelWith`, Innenabstand 20 × 24 px, 20 px zwischen den Blöcken), `budgetOverviewHead` (Monat in der Display-Schrift 600, 18 px über `FontSizes.resultTitle`, darunter „Keine Kategorie gewählt“ 12 px `text-muted`, kein Heading), die Summen-Kacheln `Stats.panelFigure` in `overviewTiles`, `needsYouSection` (`overviewSection`: Kopf „Braucht dich“ wie `ListRoles.groupHeader`, Mono 10 px, 8 px darunter die Zeilen), `needsYouCategoryRow` (Hülle um `overviewPickRow`: Knopf über die volle Breite, 48 px, 4 px seitlich, Linie `border-subtle`; Name 14 px `text-primary`, dahinter „überzogen“ 12 px in `error` oder „fehlt“ in `attention`, rechts der Betrag in Mono im selben Ton mit „ ›“; Wort und Betrag tragen je einen Ton, die Zeile „<n> Buchungen ohne Kategorie“ hat das Wort in `attention` und den Betrag in `error`, zwei Zustände in einer Zeile nach §2), `needsYouCheckRow` (`overviewCheckRowWith` mit 48 px: „Targets prüfen“, rechts „<n> offen ›“ 13 px in `attention` wie die Prüfzeilen des Kassenbuchs), `needsYouAllRow` („Alle <n> mit Fehlbetrag ›“ 14 px in `text-secondary`, ohne Betrag), `needsYouNothing` („✓ Nichts offen“ 14 px in `success-soft` wie „✓ alles geprüft“ im Kassenbuch, ohne Knopf), `budgetOverviewHint` (der Satz unten, 12 px `text-muted`), `titleHead` (Kopf im Panel: Payee als Titel, gedämpft „ohne Payee“, darunter „<Tag> · <Konto>“ 12 px gedämpft, rechts Schließen als schlichtes Symbol 44 px; im Sheet derselbe Kopf über `BottomSheet.view`), `titleHeadWith` (derselbe Kopf, die Unterzeile aus eigenen Elementen, etwa „WKN <wkn> · ISIN <isin>“ mit WKN und ISIN in Mono im Detail einer Position, ledger-qj7tk), `sheetHead` (Kopf eines Panels, das unter 1024 px ein Sheet ist: Titel wie der Kopf von `BottomSheet` in der Display-Schrift 17 px halbfett, auf Wunsch eine Unterzeile 13 px in `text-secondary`, bricht um, rechts dasselbe Schließen 44 px, per `aria-disabled` gesperrt, solange das Formular speichert; Panel „Minus ausgleichen“ mit Unterzeile, budgeting-q8m4z, Kategorien und Targets prüfen ohne, budgeting-wnkgj), `formHead` (Kopf eines Formulars im Panel, „Neue Buchung“: derselbe Kopf wie `titleHead` ohne Unterzeile und ohne Linie darunter, Titel 17 px halbfett, rechts dasselbe Schließen mit eigenem Namen, „Formular schließen“; während das Formular speichert, ist Schließen per `aria-disabled` gesperrt, ledger-zf6zg), `backRow` (Rückweg oben im Panel, design-system-y63wj: eine Zeile, links „‹ <Ziel>“ 36 px hoch, Rand `border`, 13 px im Akzent, weil er navigiert, Hover `bg-surface-hover`; rechts Schließen mit `Icons.x` in `text-secondary` 36 × 36 px mit eigenem Namen; beide führen zurück, unter `md` je mindestens 48 px; „‹ Dezember 2026“ im Budget, „‹ Übersicht“ im Kassenbuch, „‹ Buchung“ über dem Formular „Jeden Monat erwarten“); `quietBackRow` (leiser Rückweg im Panel der Steckbriefe, Skizze der Steckbriefe, factsheets-rxszj: links „‹ <Ziel>“ als Textknopf 36 px hoch ohne Rand, 14 px in `text-secondary`, Hover `text-primary`, rechts Schließen 36 × 36 px; nur ab 1024 px); `panelButton` (Knopf im Fuß des Panels der Steckbriefe, factsheets-rxszj: 38 px hoch, Radius 8 px, 14 px, ohne Glow; `PanelLead` gefüllt im Akzent mit dunklem Text halbfett, „Speichern“; `PanelPlain` mit Rand `border-strong` ohne Fläche, Text normal, „Abbrechen“ und „Bearbeiten“; `PageHeadLead` wie `PanelLead` mit 36 px, „+ Steckbrief“ im Kopf der Seite; `PanelDanger` Textknopf ohne Rand und Fläche in `error`, Hover unterstrichen, „Löschen“ rechts im Fuß des Formulars; `SheetDanger` dasselbe in der Handy-Form am Ende des Formulars im Sheet, 48 px hoch, 16 px, „Steckbrief löschen“; beschäftigt wie Button `IsBusy` mit Spinner vor dem Text, ohne Hover; Speichern und Abbrechen nur ab 1024 px), `panelFormHead` (Kopf des Formulars im Panel der Steckbriefe, Review-Lauf 16.12. zu factsheets-rxszj: Titel in der Display-Schrift 17 px halbfett wie der Kopf eines Sheets, rechts Schließen 36 × 36 px wie bei `quietBackRow`; solange das Formular speichert oder löscht, per `aria-disabled` gesperrt und gedämpft; nur ab 1024 px), `amountRow` mit `reviewStatus` (Betrag links, Prüfstand rechts; bei einer Buchung, die nicht mehr zählt, ohne Prüfstand, sie ist ein Lesezustand ohne Prüf-Knopf), `notice` (Hinweisleiste unter dem Kopf, Fläche nur getönt, die Aufmerksamkeit trägt das Badge, drei Töne: `NoticeRed` in Rot, ein abgelehnter Befehl, mit `role="alert"`; `NoticeYellow` in Gelb, braucht dich, auch ein Befehl mit unklarem Ausgang; `NoticeNeutral` in Grau mit der Tönung von `Badge.Neutral`, ein Stand ohne Wertung, sichtbar auf Panel und Sheet, z. B. „Gelöscht am …“), `precedenceRow` (Abschnitt „Vorrang“ im Regel-Formular, categorization-k57rh: je Gegenregel eine umrandete Zeile „Gewinnt gegen „Markt“ · Essen/Einkaufen“, rechts „Umkehren“ oder gedämpft der Grund „wegen Betrag“), `ruleHits` (die letzten Treffer einer Regel: Datum Mono 12 px, Payee, darunter „geändert auf …“, rechts der Betrag), `bookingLine` (eine Buchung auf einer Zeile im aufgeklappten Block, „Letzte Buchungen über diese Regeln“), `reviewButton` („Geprüft“ als `primary` über die ganze Breite bei einer ungeprüften Buchung, „Als ungeprüft markieren“ als `Outline`; auch „Geprüft“ ist `Outline`, solange eine Frage an den Nutzer des Geräts offen ist („Erledigt“ ist dann der einzige gefüllte Knopf, ledger-xh9mz), und immer, wenn das Panel neben der Karte im Durchgehen steht (gefüllt ist dann nur „Passt, weiter“ bzw. „Erledigt, weiter“ auf der Karte, ledger-nhaa2); ersetzt den Schalter), `fieldRow`/`fieldRowWith` (Beschriftung links 14 px gedämpft, Wert rechts, Linie unten; `fieldRowHeld`, solange daneben eine andere Eingabe offen ist: Wert in `text-muted`, ohne Wirkung, der Grund als `title`), `fieldRowStacked` (Feldzeile mit zwei Zeilen rechts, mindestens 56 px: oben der Wert, darunter ein Zusatz, beide rechtsbündig untereinander, Bezeichnung und Linie wie `fieldRow`; „Kurs“ mit Kurszeit, „Einstand“ mit „<Betrag> je Stück“ im Detail einer Position, ledger-qj7tk), `fieldBlock` mit `fieldBlockAction`, `blockText` und `blockLockHint` (ein mehrzeiliger Text wie das Memo als Block, design-system-x045q: oben links die Bezeichnung 14 px gedämpft, rechts die Aktion als Text mit Pfeil in `text-muted`, „Bearbeiten ›“ bzw. „hinzufügen ›“, am Handy 48 px hoch; darunter der ganze Text 14 px über die volle Breite, linksbündig, umbrechend, ohne Kürzung; ohne Text nur die Kopfzeile; gesperrt die Aktion gedämpft und der Grund linksbündig unter dem Text; die ganze Fläche öffnet wie die Aktion; Linie unten wie die Feldzeilen), `pickerArrow` und `forwardArrow` (Pfeil `›`), `pickerArrowSpacer` (Platzhalter in der Breite des Pfeils für eine Zeile ohne Klick, der Wert bleibt bündig: „Kategorie“ mit „außerhalb des Budgets“ in `text-muted`, ledger-hhgab), `showAllLink` („alle zeigen“ 12 px im Akzent hinter dem Wert von Kategorie und Payee, setzt einen Filter auf die Liste, Name und Tooltip nennen das volle Ziel, am Handy 48 px hoch), `splitCard` (die Zeilen eines Splits in einer Karte direkt unter der Kategorie, Ziel gedämpft links, Betrag in Mono rechts, 40 px je Zeile), `question` (oben im Detail „Lena fragt dich“ mit Zeitpunkt 12 px in `text-secondary`, weil `text-muted` auf der Tönung unter 4,5:1 liegt, darunter „Erledigt“ als Hauptknopf über die ganze Breite, im Panel neben der Karte im Durchgehen als `Outline` (ledger-nhaa2), neben der Karte „Fragen an dich“ ohne den Knopf (ledger-xh9mz), Rand und Tönung in der Farbe der Rückfrage) und `questionAsked` (eine Zeile „Du hast Lena gefragt“ in `text-secondary` mit Flagge, ledger-p2hd0), `externalLinkRow` („Bestellung bei Amazon“ 12 px gedämpft, Nummer in Mono darunter, rechts „öffnen“ im Akzent mit Pfeil nach außen), `actionRow` mit `rowAction` (Knopfzeile: gleich breite neutrale Knöpfe mit Rand `border-strong` ohne Füllung, „Aufteilen“ und „Lena fragen“ mit Flagge in `Icons.Question` bzw. „Frage zurücknehmen“; ab drei Nutzern „Fragen“ mit Pfeil (`rowActionWith`), darunter die Auswahl `AskMenu`: Rand `border-strong`, je Nutzer „<Name> fragen“ mit Flagge, 48 px am Handy und 36 px ab `md`, der erste Eintrag nimmt den Fokus, der Fokusring liegt nach innen, die Auswahl rückt beim Öffnen ganz ins Bild, ↑ und ↓ wandern, Esc schließt, in der Leiste am PC ohne eigenen Rahmen im Popover, ledger-p2hd0; ein langer Text bricht um; gesperrt gedämpft mit dem Grund als Text darunter, neben einer offenen Eingabe nur als `title`), `historySection` („Historie (n)“ als `Button.disclosureSectionHead`, darunter die Zeilen nach §7.11 aus `HistoryList`, beim Öffnen des Details zu), `originLine` („Herkunft: …“ oder „von Lena erfasst“ 12 px gedämpft, ersetzt das Badge HERKUNFT). `offerRow`: ein Angebot unter einer Feldzeile nach einer Änderung, die Frage 14 px in `text-secondary`, rechts `Button.secondary` klein zum Annehmen und ein × (`Button.ghost` klein) mit eigenem Namen zum Ausblenden, Linie unten wie die Feldzeilen; „Regel für „Rewe“ anlegen?“ mit „Anlegen“ unter der Kategorie; an derselben Stelle „„Videoabo“ gilt nur bei 8,99 €. Auf 9,99 € ändern?“ mit „Ändern“ (categorization-gkrpn), nie beide zugleich | Eine Rückfrage vor einer Aktion mit Folgen → `BottomSheet.confirm` bzw. `Modal.confirm`; ein Hinweis zum Zustand der Buchung → `notice`; ein einzeiliger Wert (Konto, Kategorie, Payee, Betrag) → `fieldRow`, nicht `fieldBlock`; ein Angebot, das ohne vorherige Änderung immer dasteht → eigene Feldzeile mit `forwardArrow` („Regel anlegen“); ein Schalter für den Prüfstand → `reviewButton`; ein Trichter-Knopf zum Filtern → `showAllLink`; `backRow` am Handy (dort schließt das Sheet) und als Ersatz für das Schließen in `titleHead`, `sheetHead` und `formHead` → die bleiben |
| **HistoryList** | Die Historie eines Dings nach §7.11 (ledger-zfj78): `list` (Einträge in der Reihenfolge des Aufrufers, neueste oben), `row` (drei Spalten: Zeitpunkt `TT.MM. HH:MM` 11 px Mono gedämpft, Kürzel `whoTag` 10 px Mono in Großbuchstaben mit dünnem Rand ohne Farbe und der Text 14 px, nach einem Zeilenumbruch ein eigener Block mit 4 px Abstand (Bewertung: je Papier einer, ledger-nhaa2), rechts der Betrag in Mono, falls es einen gibt; Linie zwischen den Zeilen), `empty` („Noch keine Einträge“). Varianten (budgeting-yarty): `rowWithNote` (unter dem Text ein Zusatz 12 px gedämpft, umbrechend: was eine Seite über §7.11 hinaus zeigt, etwa Monat und Stand mit Grund), `disclosureRow` (die ganze Zeile ist ein Knopf mit `aria-expanded`, der Chevron steht am Ende des Zusatzes, damit die Beträge bündig bleiben; darunter der Block, zu `hidden`), `subRow` (Zeile im Block ohne Zeit und Kürzel, unter dem Text der Kopfzeile, Betrag in Mono, Zusatz darunter), `listOf` (fertige Zeilen als Liste). Im Buchungs-Detail, in der Budget-Historie (`#/budget/history`) und im Tab Historie des Kategorie-Details | Farbe für die Herkunft; eine eigene Form der Historie je Seite; Punkte einer Zeitleiste |
| **ReviewCard** | Das Durchgehen Karte für Karte (ledger-v6s7c, Prototyp Version 17 `review()`): `progress` (4 px, Spur in der Rahmenfarbe, Füllung im Akzent, Breite (i−1)/n, Name „Fortschritt“, vorgelesen als „i von n“), `skeleton` (Platzhalter, solange die Schlange lädt: Fortschritt ohne Füllung, Karte mit grauen Balken, drei Knopfflächen), `card` (Radius 14 px wie `Card.allDone`, Innenabstand 18 × 16 px, 12 px zwischen den Zeilen; mit gelbem Rand für die Duplikat-Karte einer wartenden Buchung), `meta` (12 px gedämpft), `metaSecondary` (12 px in `text-secondary`, Tag, Konto und Herkunft auf der Duplikat-Karte), `metaAttention` (12 px in Gelb), `payee` und `amount` (20 px halbfett, Betrag in Mono; Payee mit Tipp als Knopf zur Payee-Auswahl, Name „Payee ändern: <Payee>“; der Platzhalter „ohne Payee“ gedämpft wie in Liste und Detail; `payeeHeld`, solange an der Buchung eine Eingabe offen ist, ledger-t5qsd: derselbe Knopf ohne Wirkung, `aria-disabled`, der Grund als `title`), `field` (Feld „Kategorie“ wie `Input.pickerField`, fehlender Wert in Gelb; „Aufgeteilt“ mit Pfeil öffnet wie `fieldLink` das Detail mit dem Split-Editor, ist Aufteilen gesperrt, ohne Pfeil), `fieldLink` (der Textlink „Aufteilen“ unter dem Feld „Kategorie“ der Normalkarte, ledger-cyd1t: linksbündig, 12 px im Akzent ohne Fläche wie die Links unten in der Karte, am Handy 48 × 48 px Trefferfläche, die je 12 px über die Zeile hinausreicht, das Feld behält die volle Breite; gesperrt (`LinkLocked`) in `text-muted` ohne Wirkung, mit `aria-disabled` statt `disabled` (der Fokus bleibt), der Grund als `title` und darunter 12 px gedämpft, per `aria-describedby` am Link; nicht auf der Duplikat-Karte), `linkRow` (Bestell-Link mit „öffnen“ im Akzent), `memoBlock` (das Memo nur zum Lesen, ledger-wg42w: „Memo“ 12 px gedämpft, darunter der Text über die volle Breite, umbrechend, Linie unten, kein Pfeil, kein Knopf; ohne Memo kein Block. Der Text steht ganz da, solange die Karte nicht überläuft; sonst endet er mit „…“ in der letzten Zeile, die noch passt, mindestens einer, mit dem ganzen Text als `title` (`memoClampLines`, gemessen nach jedem Rendern und per `ResizeObserver` auf dem Scrollbereich der Karte, Markierung `data-review-scroll` an `card` und `cardFill`). Bearbeitet wird das Memo beim Prüfen nur in „Details“, bei „Fragen an dich“ steht statt des Blocks `optionalField`), `note` (Hinweis, Radius 12 px, Text in `text-secondary`, ein Name mit `noteName` in `text-primary` halbfett), `questionNote` (die offene Rückfrage in `note`: Flagge gefüllt in `question`, Name und Satz, „Lena ist gefragt …“ oder „Lena fragt dich“, dort dahinter der Link „Erledigt“ im Akzent, unter 1024 px 48 px hoch, gedämpft gesperrt, solange ein Aufruf läuft, ledger-xh9mz), `sectionHead`/`matchRow` („Schon im Kassenbuch“, Trefferzeile mit Radius 12 px), `askedBy` (oben auf der Karte „Fragen an dich“, ledger-g6jy5: Flagge 16 px in `question`, „Roman fragt dich“ 14 px mittelfett, daneben die Zeit 12 px in `text-muted`), `optionalField` (ein Feld wie `field`, das leer bleiben darf: „Memo“ bei „Fragen an dich“, der Platzhalter „Notiz hinzufügen“ in `text-secondary` statt in Gelb; ein Tipp öffnet den Editor aus „Details“ als Sheet, am PC als Dialog; mit `heldBy`, solange an der Buchung eine Eingabe offen ist: ohne Wirkung, Pfeil gedämpft, der Grund als `title`), `foot` (die Zeile unter dem Hauptknopf am Handy, ledger-s2cg3: feste Höhe 54 px samt Abstand, einzeilig, mittig, 12 px; `FootHint` in `text-secondary` „Wischen: rechts „Passt“, links „Später““, `FootNeed` in `attention` halbfett „Erst Kategorie wählen“, `FootEmpty` unter der Duplikat-Karte und am PC, `FootLast` mit `Feedback.line` für die letzte Aktion am Handy und am PC, linksbündig, ledger-pz5wv; die Knöpfe darüber springen nie), `SwipeStage.ReturnFrom` (eine per „Rückgängig“ zurückgeholte Karte fährt von der Seite herein, zu der sie ging, Skizze `enter-back-l`/`enter-back-r`, unter `prefers-reduced-motion` ohne Bewegung), `cardFill` (die Karte am Handy, bei „Fragen an dich“ auch am PC: füllt den Platz bis zu den Knöpfen, langer Inhalt scrollt in ihr; ihre Zeilen schrumpfen nie), `fieldNeeding` (das Feld „Kategorie“ mit Rand und Ring in `attention`, solange ein Wisch nach rechts ohne Kategorie läuft), `fieldIn` mit `FieldState` (`FieldRest`, `FieldNeed`, `FieldFlash`: das Feld leuchtet nach einer Wahl kurz im Akzent, `Feedback.flash`, ledger-mf2bg), `fieldNote` (die Bestätigung unter dem Feld „Kategorie“ nach Kategorie oder Übertrag auf der Karte, ledger-mf2bg, R3 Punkt 1: 12 px in `text-muted` „<Name> · <Betrag> verfügbar“, der Betrag in Mono in `text-secondary`, ohne Betrag nur der Text, „Kategorie entfernt“, „Gegenbuchung angelegt“ oder „Mit Buchung vom 09.12. verbunden“ (ledger-g4d0b); rechts „Rückgängig“ im Akzent, halbfett, 48 px Trefferfläche; Warnung und Fehler stehen in `foot` mit `Feedback.line`), `stateNote` (`Feedback.stateNote` auf der Karte, nach der Bestätigung am Feld, mit Überstand wie `fieldNote`, damit die Karte nicht höher wird; „Ersetzt die Gegenbuchung vom 12.03. · Rückgängig“, ledger-xbgv2), `conflict` mit `conflictOption` (mehrere Regeln passen auf eine Buchung ohne Kategorie, das Feld zeigt dann „Zwei Regeln passen“ in Gelb, Skizze categorization-k57rh: Frage 12 px in `text-secondary`, je Regel ein Knopf über die volle Breite, 56 px am Handy, 48 px ab `md`, Radius 16 px, Fläche `surface-elevated` mit Rand, oben die Kategorie 16 bzw. 14 px mittelfett, darunter die Regel 12 px, lange Namen mit „…“ und `title`, rechts 12 px in `text-secondary` „gewinnt zurzeit“ an der Regel, die schon gewinnt, darunter 12 px gedämpft „Nur diese Buchung: Kategorie oben wählen.“; ein Tipp wirkt sofort, anders als in `Form.conflictQuestion` gibt es keinen Kreis; solange er läuft, alle gedämpft mit `aria-disabled`; danach steht dort `Feedback.outcomeNote`), `offerRow` (das Angebot aus `Feedback.offerContent` auf der Karte, ohne Linie und Einzug; „Auf 9,99 € ändern?“), `SwipeStage` mit `swipeUnder` (Wischen mit Fläche, Skizze ledger-vf5h6 Option A1: die Karte folgt dem Finger 1:1, die Geste gehört ihr erst nach 12 px überwiegend waagrechtem Weg, nur Touch; darunter eine Fläche über die ganze Karte, Radius 14 px, in Ruhe unsichtbar. Rechts Haken im Kreis über „Passt“, bei „Fragen an dich“ „Erledigt“ (`ConfirmWord`), grün getönt (`success`), links Uhr über „Später“, neutral (`surface-hover`, `text-secondary`), ohne Kategorie nach rechts nur ein „!“ in `attention`; Kreis 34 px mit 2 px Rand, Spalte 56 px mit 16 px Rand zur Kante. Eingerastet an der Grenze von `reviewSwipeOf`: Fläche kräftiger, links `surface-hover-strong` mit `text-primary`, Kreis gefüllt, Symbol in `bg-app`, Spalte 1,08, kurzer Vibrationsimpuls. Darunter federt die Karte zurück (`--sf-spring-out`), darüber fliegt sie hinaus (`ease-in`, `--sf-duration-base`), die nächste blendet sich ein (`reviewCardEnter`); Knöpfe und Tasten bewegen sie genauso über `SwipeLeave`. Unter `prefers-reduced-motion` springt sie, Fläche und Einrasten bleiben; `swipeExample` zeigt die Zustände ruhig auf `/styleguide`), `linksWithDetails` (die letzte Zeile der Karte mit einem zweiten Textlink links neben „Details“, „Regel anlegen“, am unteren Rand der Karte; kein dritter Link) und `keyBar` mit `kbd` (Tastenleiste am PC), `keyHintBar` (Tastenleiste ohne Kästchen, Kassenbuch am PC, ledger-dxxj7: Fläche `surface`, Linie oben, 12 px `text-muted`; Einträge aus `keyHintPlain` mit `KeyHintPart`, Tasten in Mono `text-secondary` ohne Rand, aufeinanderfolgende Tasten samt „+“ als ein `kbd` („⇧+G“), Wörter in der Farbe der Leiste, 14 px Abstand; am Ende rechts `Button.keyHintToggle`, offen eine zweite Zeile; Lage über `KeyHintPlacement`: `KeyHintsAtPageBottom` fest unten ab `md` von der Navigation bis zum Panel, `KeyHintsInline` im Fluss). Drei Schriftgrößen je Ansicht (§7.14): 20 px, 16 px am Handy bzw. 14 px am PC, 12 px; bei „Fragen an dich“ am Handy als vierte die 14 px von `askedBy` (Skizze ledger-g6jy5), ebenso der Satz in `offerRow` (Skizze categorization-k57rh) | Eine Liste vieler Buchungen → ruhige Liste (§2); das Buchungs-Detail → `Detail` |
| **Tabs** | Gleich breite Segmente mit `role=tablist`, aktiv im Akzent, am Handy 48 px Trefferfläche, Pfeiltasten (am Rand bleiben sie stehen) und roving `tabindex`: `bar`, dazu `panel` für `role=tabpanel`. Fokus: Tabs zeigen Auswahl und Tastatur-Fokus mit demselben Strich im Akzent, ohne Ring und ohne Fläche, Filter-Chips (`ChipBar`) zeigen den Fokus als Ring direkt auf dem Rand der Pille, ohne Abstand (beides ungelayert in `styles.css`) | Filter über einer Liste → `ChipBar` |
| **Segmented** | Umschalter zwischen Ansichten derselben Sache oder eine feste Wahl im Formular (Ausgabe/Einnahme im Kassenbuch), nur für eine feste Menge von höchstens vier Optionen (§7.5): Knöpfe mit `aria-pressed`, aktiv im Akzent (ADR 0087), 48 px, erster Nutzer ist der Tab Geld, dazu der Rhythmus im Tab Target. Der Wochentag ist ein Auswahlfeld (`Input.requiredSelectField` mit `PickerParts.ShortChoiceFor`, budgeting-h2brj). `Segment.Disabled` sperrt einen Knopf (`disabled`, `opacity-50 cursor-not-allowed`, kein Hover), etwa den Rhythmus, solange das Speichern läuft. `Segment.KeepsFocus` hält den Fokus im Feld daneben (`preventDefault` auf `mousedown`, wie `Button.KeepsFocus`), am Handy bleibt die Tastatur offen: „Ausgabe“ und „Einnahme“ im Sheet „Betrag“ und in „Neue Buchung“. `Segmented.viewColumns` stellt die Knöpfe in zwei Spalten über mehrere Reihen, wenn ihre Texte nebeneinander bei 320 px nicht sicher passen: die Schnellwahl Zeitraum im Filter des Kassenbuchs (vier Optionen in zwei Reihen). `Segmented.viewCompact` ist die kompakte Leiste nach der Skizze der Steckbriefe: Rand `border` ohne Innenabstand, Radius 8 px am PC und 10 px am Handy, Knöpfe am PC 32 px hoch und normal, am Handy 13 px mit 48 px Trefferfläche, aktiv auf `bg-input` im Akzent; `Fit` so breit wie die Texte, mit Trennlinie zwischen den Knöpfen und 13 px („Sortieren“ neben den Chips der Seite Steckbriefe), `Fill` in gleich breiten Spalten ohne Trennlinie und mit 12 px am PC (Art, Zustand und Einheit der Kündigungsfrist im Formular eines Steckbriefs), factsheets-rxszj | Fünf oder mehr Optionen und alles, was der Nutzer anlegt (Konten, Kategorien, Gruppen, Flags) → Auswahlfeld (§7.5); Bereiche mit eigenem Panel → `Tabs`; zwei Tab-Leisten übereinander stören sich bei den Pfeiltasten |
| **ChipBar** | Filter-Chips über einer Liste: `bar`, `chip`, `chipWith` (Zahl und Pfeil, §7.3, Filterleiste des Kassenbuchs); `chipCompact` und `compactRow` (Filter nach Art der Seite Steckbriefe, Skizze der Steckbriefe, factsheets-rxszj: Pille mit Rand, am PC 32 px hoch und 14 px normal, am Handy 13 px mit 48 px Trefferfläche, Zahl in Mono dahinter in derselben Farbe, aktiv mit Rand und Text im Akzent auf 10 % Akzent, sonst Rand `border` und Text `text-primary`; die Zeile bricht nicht um, am Handy scrollt sie waagrecht, und ist nicht sticky) | Ein Filter mit eigenem Wert zum Entfernen in der Kassenbuch-Leiste → `chip` mit `OnRemove`; eine Wahl zwischen Ansichten → `Segmented` |
| **Swipe** | Wischbare Listenzeilen mit enthüllter Aktion (mobile): `SwipeableRow` nach links, `SwipeableRowRight` nach rechts, optional ein Zeichen vor dem Label (`ActionIcon`, das Häkchen bei „✓ Geprüft“ im Kassenbuch, ledger-gwr9j); ohne Einrasten. Die Karte des Durchgehens wischt mit `ReviewCard.SwipeStage` | Statische Zeilen → Card/`Table`; Desktop-Hover-Aktionen → `Button.iconButton` |
| **Viewport** | Infrastruktur für mobile Sheets (visualViewport→CSS-Vars, Scroll-Lock, Click-Swallow, Haptik) — von `BottomSheet` genutzt; `focusAndReveal` (nach einem abgelehnten Speichern als Effekt aus `update`: Fokus ins Feld, der Feldfehler rollt ins Bild, auch wenn die Tastatur erst danach aufgeht und das Sheet schrumpft; Sheet „Betrag“) | Direkt nur, wenn du ein **neues** Sheet/Overlay baust (dann die Muster aus §7 erben) |

---

## 6. Motion

Bewegung ist subtil, schnell und respektiert Nutzerpräferenzen. Quelle:
`Tokens.fs` (Module `Animations`, `Transitions`, `StaggerDelays`) und
[`src/Client/styles.css`](../../src/Client/styles.css).

**Regeln:**

- **Standard-Transitions** über `Transitions.fast/normal/slow` (150/200/300ms, `ease-out`).
- **Spring-Einfahrt** für Sheets/Overlays über `linear()`-Easing, **hinter
  `@supports`** (Safari 17.2+ / Chrome 113+), mit Fallback auf die bestehende Kurve.
  Token: `--sf-spring-out` in `styles.css` (`@supports (transition-timing-function:
  linear(0, 1))`). Sheet-Einfahrt nutzt diesen Federwert statt mechanischem `ease`.
- **`prefers-reduced-motion: reduce` wird global respektiert** (mehrere
  `@media`-Blöcke in `styles.css`) — Animationen werden dort entschärft/abgeschaltet.
  Neue Animationen müssen das mit abdecken.
- **Skeletons statt Spinner**, wo die Zielform bekannt ist: `Loading.txListSkeleton`
  zeigt transaktionszeilenförmige Platzhalter → **kein Layout-Sprung**, wenn echte
  Zeilen eintreffen. Generischer `spinner` nur, wo die Form unbekannt ist.
  (Beleg: `infrastructure/done/2026-06-11-mobile-polish-sticky-filter-skeleton-springs`.)
- **Stagger** für sequentielle Einblendungen über `StaggerDelays.forIndex i`.
- **Toast am PC: sanfter Ein- und Abgang (zwei Phasen), nur ab 1024 px.** Eingang:
  `.animate-toast-in` (Slide-up und leichtes Scale), bevorzugt den geteilten Federwert
  `--sf-spring-out` hinter `@supports`, Fallback `--transition-spring`. Abgang:
  `.animate-toast-out` (Fade und Slide-down, `ease-in`, 220 ms), der Toast verschwindet
  **nie abrupt**. Zustand ist der eine Meldungsplatz `Model.Feedback` (`State.fs`, §7.13): `StartDismissToast`
  markiert den Toast der aktuellen Meldung als abgehend (`ToastExiting`), `ToastExited` blendet ihn nach
  `Types.Toast.exitDurationMs` (= CSS-Dauer) aus (`ToastHidden`); die Meldung bleibt für die Leiste stehen. Nach 5 s
  und ✕ laufen über denselben Pfad; ein doppeltes ✕ und der Zeitgeber einer schon ersetzten Meldung tun nichts (die
  Zeitgeber tragen die Id der Meldung). Der PWA-Hinweis geht nicht von selbst. Die Leiste unter 1024 px hat
  keinen Abgang (sie wird ersetzt, `msgIn`). Die Animationsklassen sitzen **nur auf dem inneren Toast-Element**, nie
  auf dem fixen Container (`css-animation-safety`). (design-system-004, design-system-gkded.)
- **Toast-Platzierung:** den Toast gibt es nur ab 1024 px, unten rechts, und nur für Meldungen ohne Ort
  (Platz 3 in §7.13). Unter 1024 px steht statt eines Toasts die Meldungsleiste (`Feedback.bar`) über der
  Navigation. Die innere Toast-Fläche ist voll deckend (`bg-surface-card`); der Container ist
  `fixed … pointer-events-none`, nur die Toasts selbst sind klickbar. (ADR 0007, ADR 0098.)
- **Eingang einer Meldung (`msgIn`):** Einblenden und 6 px von unten in 180 ms (`ease-out`), Klasse
  `.feedback-in` auf dem inneren Element der Meldung, nie auf der festen Leiste. Kein Abgang: die nächste Meldung
  ersetzt sie. Mit `prefers-reduced-motion` keine Animation. (ADR 0098.)
- **Leuchten (`Feedback.flash`):** Rand und Ring im Akzent, rund 0,7 s, dann zurück (`.feedback-flash`). Mit
  `prefers-reduced-motion` kein Übergang: der Ring steht, bis die App die Klasse nach der Zeit abnimmt. (ADR 0098.)
- **Karten heben sich beim Hover.** Eine Karte, die als Ganzes klickbar ist (`Card.factsheet` und die Steckbriefe in
  `Card.factsheetGroup`), hebt sich unter dem Mauszeiger um 3 px und bekommt den Schatten `shadow-card-lift` (weich nach
  unten, Ring 1 px in `border`). Übergang wie `Transitions.fast` (150 ms, `ease-out`). Beim Drücken schrumpft sie auf
  99 % (`scale(.99)`, auch am Handy), am PC geht sie dabei zugleich auf die Fläche zurück. Token `Lift.card`. Das
  Anheben wirkt nur mit Maus: Tailwinds `hover:` gilt erst unter `@media (hover: hover)`, am Handy also nie. Mit
  `prefers-reduced-motion: reduce` keine Bewegung (weder Anheben noch Schrumpfen, `motion-safe:`), nur der Schatten.
  **Wann:** klickbare Karten in einem Raster, die ein Ding öffnen (Steckbriefe). **Wann nicht:** Zeilen ruhiger
  Listen und Tabellen (dort nur die Fläche `bg-surface-hover`, in Auswahllisten `surface-hover-strong`, §2 „Auswahl“), Karten ohne eigene Aktion, Knöpfe (die haben ihre eigene
  Hover-Regel). **Quelle:** Roman 2026-12-15 (Skizze der Steckbriefe, Hover „anheben“, Klick `.kt:active{transform:scale(.99)}`),
  design-system-hcexn.
- **Buddys Flug (`Navigation.buddyFlight`): eine von zwei Ausnahmen von „subtil, schnell“.** Buddy klettert aus seinem
  Kopf in der Navigation (Kachel der Seitenleiste, Kopf in Leiste und Rail), fliegt als 3D-Figur über den Bildschirm und landet
  wieder dort. **Wann:** Ruht der Mauszeiger 1 Sekunde auf dem Kopf oder hält der Finger 1 Sekunde auf dem Ort „Übersicht“ in
  Leiste und Rail (der Kopf wird dabei unruhig, unter dem Finger weicht er aus: in der Leiste nach oben, in der Rail nach rechts), fliegt er die „Runde“ (rund 9 s). Loslassen, mehr
  als 10 px Wegziehen oder Scrollen vorher bricht ab, das Loslassen nach dem Start wechselt die Seite nicht. Beim ersten Laden
  nach einem Deploy fliegt er einmal „Nah vorbei“ (rund 8 s). Aus der Leiste unten fliegt er eigene Bahnen fürs Hochformat. Die Bühne liegt über Seite, Navigation und Dialogen
  (`z-[60]`), unter Toast, offenem Sheet und der Rückfrage über einem Sheet. Sie nimmt keine Klicks an und ist für
  Screenreader verborgen, BB bleibt währenddessen bedienbar. **Wann nicht:** ohne sichtbaren
  Kopf (am Handy ausgeblendete Leiste, „Wer bist du?“), mit `prefers-reduced-motion: reduce` und ohne WebGL 2 gibt es keinen
  Flug, auch keinen Ersatz. Verschwindet der Kopf im Flug, endet der Flug. Kein weiterer Auslöser, nie als
  Rückmeldung auf eine Aktion, als Ladeanzeige oder als Hinweis. Neben dem Wechsel des Gesichts (nächster Punkt) gibt es
  keine weitere Animation dieser Art. Die Regeln der Marke dazu stehen in `brand/README.md`. **Quelle:** Roman 2026-12-22,
  Skizze `design/skizzen/design-system-bf7ry/`; Handy und Rail Roman 2026-12-31, Skizze `design/skizzen/design-system-jynde/`.
- **Buddys Gesicht wechselt (`BuddyFlight.showFace`): die zweite Ausnahme.** Ändert sich der Budgetstatus des laufenden
  Monats (§2), wächst der Kopf aus seinem Platz in der Navigation auf 120 px (aus der Leiste unten nach oben, sonst nach unten), blinzelt, tauscht Farbe und Mund, reagiert kurz (Grün hüpft, Gelb
  legt den Kopf schief, Rot sinkt und schüttelt den Kopf) und schrumpft zurück, zusammen 1,5 s. Im Flug wechselt das Gesicht
  mit einem Blinzeln von 300 ms, bei der Landung steht es schon im Kopf der Navigation. **Wann:** einmal je Änderung des Status, auch
  beim Öffnen, wenn er vom zuletzt gezeigten abweicht (je Gerät gemerkt). Ändert er sich im Wechsel erneut, folgt danach einer
  zum letzten Stand. Ein Flug und ein Wechsel laufen nie zugleich. Die Bühne ist dieselbe wie beim Flug, ohne Klicks und für
  Screenreader verborgen. **Wann nicht:** bei neuen Zahlen mit gleichem Status und beim ersten Besuch. Mit
  `prefers-reduced-motion: reduce` wechselt nur das Bild, ebenso, wenn gerade kein Kopf zu sehen ist. Ist der Monat nicht
  lesbar, bleibt das letzte Gesicht ohne Meldung. **Quelle:** Roman 2026-12-31, Skizze `design/skizzen/design-system-de2yr/`,
  design-system-de2yr; Handy und Rail Skizze `design/skizzen/design-system-jynde/`, design-system-jynde.

---

## 7. Muster (projektweite Interaktions-Konventionen)

Muster stehen **oberhalb** einzelner Komponenten: verbindliche Konventionen, die jede
neue Overlay-/Auswahl-UI erbt.

Die Abschnitte 7.4 bis 7.15 setzen ADR 0087 (Punkte 9 bis 24) und die Layout-Regeln der Recherche
`seitenlayout-liste-detail-2026-11-07` (Abschnitt 6) um. Jeder hat eine Regel, ein „Wann“, ein „Wann
nicht“ und eine Quelle. Sie gelten für jede neue und jede umgebaute Ansicht. Wo der Code heute
abweicht, steht das als Zeile im Fahrplan Etappe 3 (`.agentheim/knowledge/fahrplan.md`); diese
Abweichungen sind bekannt und kein Grund, die Regel aufzuweichen. Vorlage für Form und Verhalten ist
der Prototyp (Version 14), den Roman am Handy und am PC freigegeben hat.

„Akzent“ meint in §5 und §7 den Akzent aus ADR 0087 Punkt 2 (`accent`, `#28d6df`, §2): Hauptaktion und
Auswahl/Navigation zugleich. Gelb steht nach ADR 0087 Punkt 3 für „braucht dich, kein Fehler“ (`attention`).

### 7.1 Visual-Viewport-Sheet + Click-Commit (ADR 0005)

Das zentrale Mobile-Muster für **alle** Bottom Sheets / Overlays. Quelle:
[`Viewport.fs`](../../src/Client/DesignSystem/Viewport.fs),
[`BottomSheet.fs`](../../src/Client/DesignSystem/BottomSheet.fs),
`styles.css`, `index.html`. Verbindlich:

1. **Visual-Viewport-Anker.** `Viewport.fs` spiegelt `visualViewport.height/offsetTop`
   in die CSS-Variablen `--vvh` / `--vv-top`. Sheets ankern mit
   `top: calc(var(--vv-top) + var(--vvh))` + `translateY(-100%)` (Fallback `100dvh`).
   `interactive-widget=resizes-content` steht im Viewport-Meta (`index.html`) für
   Android. → Sheet bleibt bei offener Tastatur vollständig sichtbar.
2. **Click-Commit.** Auswahl committet auf echtem `click`, **nie** auf
   `pointerdown`/`touchend`. `onMouseDown → preventDefault()` hält Fokus/Tastatur.
   Beim Schließen einmaliger Click-Swallow-Guard (`Viewport.swallowNextClick`), damit
   der nachgelagerte synthetische Click nicht auf das Element hinter dem geschlossenen
   Sheet durchschlägt (der "Ghost-Click").
3. **Flankierend verbindlich:** gezählter Body-Scroll-Lock (iOS-fest via
   `position: fixed`); Suchfelder ≥ 16px unterhalb `md` (ab `md` sind 14px erlaubt, der
   iOS-Zoom betrifft nur Touch-Geräte) und **oberhalb** der Liste gepinnt (bleibt beim
   Scrollen sichtbar); `touch-action: manipulation` auf
   Tappables; expliziter Close-Button; `autoFocus` **nur bei feinem Pointer**
   (`Viewport.isFinePointer()`).
4. **Stacking:** Sheets werden nicht gestapelt (§7.15): eine Auswahl ersetzt den Inhalt des Sheets
   (`CategoryPicker.sheetContent`) und führt nach Wahl oder Schließen zurück. Eine zweite Ebene
   gibt es nicht mehr (ledger-ea70s), mit einer Ausnahme: die kurze Rückfrage
   `Modal.confirmDangerWith` (`AboveSheet`, §5) liegt über einem offenen Sheet (ledger-p2pgd).
5. **Zurücktaste am Handy** (design-system-b4k7r, [`CloseRequests.fs`](../../src/Client/DesignSystem/CloseRequests.fs)):
   unter 1024 px schließt die Zurücktaste oder Zurück-Geste die oberste offene Ebene und sonst nichts, die Seite
   bleibt. Das gilt für jedes `BottomSheet` und jeden `Modal`, ohne Zutun des Aufrufers. Sie ruft `OnClose` wie ×:
   ersetzt eine Auswahl den Inhalt, führt der erste Druck ins Sheet zurück, der zweite schließt es; lehnt `OnClose` ab
   (laufendes Speichern), bleibt das Sheet offen. Eine Rückfrage (`AboveSheet`, `BottomSheet.confirm` und
   `confirmDanger` im Sheet) bricht zuerst ab. Schließt × aus einer Auswahl heraus das ganze Sheet, gibt der Aufrufer
   den Weg zurück über `BottomSheet.viewWithBack` an (Filter im Kassenbuch). Ohne offene Ebene geht Zurück im Verlauf
   zurück. Technik: eine Liste der offenen Ebenen und genau ein `CloseWatcher` des Browsers, kein Eintrag im Verlauf.
   Kennt der Browser `CloseWatcher` nicht, verlässt Zurück weiter die Seite. Ab 1024 px gibt es keinen.
   Keine Ebene sind Popover, aufgeklappte Auswahlfelder und eine Rückfrage auf einer Karte außerhalb eines Sheets
   („Bank trennen?“): Zurück schließt das Sheet, in dem sie stehen, ohne Sheet verlässt es die Seite.

> Baust du ein neues Sheet/Overlay, baue es über `BottomSheet`/`Viewport` — erfinde den
> Anker- und Commit-Mechanismus nicht neu. Begründung & Root-Causes: **ADR 0005**;
> Beleg: `categorization/done/2026-06-11-mobile-category-picker-keyboard-ghostclick`.

### 7.2 Picker-Auswahl statt Freitext (ADR 0004)

Im Quick-Add-Flow (und analogen Flows) wird **strukturiert ausgewählt**, nicht frei
getippt, wo es eine endliche Menge gibt:

- **Konto:** echter Picker (z. B. über `BottomSheet`/`Input.select`/`searchableSelect`),
  kein Freitextfeld. (ADR 0004 begründet das fachlich: ein konfiguriertes
  Quick-Add-Konto, kein geratener Fallback.)
- **Payee:** **optional** — leere optionale Felder werden weggelassen, nicht leer
  abgesendet. UI macht klar, dass Payee weggelassen werden darf.

> UI-relevanter Teil von ADR 0004; die Backend-/Domain-Details (kein ImportId,
> `uncleared`, eigenes `ynab_quickadd_account_id`) stehen in der ADR und werden hier
> **nicht** dupliziert.

### 7.3 Sticky-Filter über Listen

Filter-Pills bleiben **sticky** unter dem Header (Backdrop-Blur), Date-/Section-Header
darunter neu verankert. Filterwechsel braucht kein Hochscrollen. Beleg:
`infrastructure/done/2026-06-11-mobile-polish-sticky-filter-skeleton-springs`;
Positionierung in `styles.css`. Sticky-Tabellenköpfe analog über `Table` (`Sticky=true`).

Der Kopf der Budget-Seite ist eine sticky Zeile nach der Skizze „Budget-Kopf“ (budgeting-hv4t8, vorher „Auge führen“,
budgeting-m3x7f, budgeting-xq9zb): links `‹ Monat ›`, ab 768 px daneben (20 px) der Block Zu verteilen (`Button.figureBlock`,
`Button.alertFigure`, `Button.waitingFigure`), 16 px weiter der Knopf zur Überziehung
(`Button.overspentAction`, im laufenden Monat und im Folgemonat, solange es eine Überziehung gibt; seine Erklärung am PC
als `Explanation.popover` darunter, am Handy als Sheet), nach freiem Raum rechts Historie (`Icons.clock`), „Kategorien
verwalten“ (`Icons.tag`, am PC „Kategorien“) und Monatserster (`Icons.calendar`, `aria-expanded` sagt, ob die Zeile
steht), alle drei als `Button.headTool`, ab 1280 px mit Text, darunter nur mit Symbol und dem Text als `title`. Ab 1440 px
stehen die drei rechtsbündig in der letzten Spalte des Rasters (`grid-cols-[auto_auto_auto_1fr]`, die Überziehung
rückt in die dritte Spalte der ersten Zeile), darunter in einer eigenen Spalte nach einer freien (ynab-sync-km6rx). Den Knopf
Monatserster gibt es im laufenden und in kommenden Monaten, im vergangenen bleibt er `invisible`, der Kopf springt beim
Blättern nicht. Ab 1440 px steht der Kopf in einer Zeile; von 768 bis 1439 px steht der Knopf zur Überziehung in einer
zweiten Zeile unter dem Block, links bündig mit ihm, alles andere bleibt in der ersten (Raster; bis 1023 px mit 4 px
Spaltenabstand, sonst passt die erste Zeile bei 768 px mit fünfstelligem Betrag nicht). Die Erklärung steht ab
1024 px als Popover unter dem Knopf, darunter als Sheet, je Breite genau eine Hülle. Am Handy hat die
Kopfzeile den kurzen Monat (`Button.homeLabelCompact`) und die drei Symbolknöpfe, je 48 px, und haftet; der Block steht
darunter als eigene Zeile über die volle Breite, 8 px darunter der Knopf zur Überziehung über die volle Breite, beide
scrollen mit. Darunter steht die Zeile Monatserster ohne Karte (am PC
„Monatserster“, je Feld `Button.dueEntry` oder `Button.dueDone`, rechts `Button.quietMutedText` "Ausblenden"; am Handy die
Kurzformen und rechts `Button.hideIcon`; nur die Einträge brechen um), darunter mit 10 px Abstand die Suchzeile: am PC die
Suche (256 px) und die Chips in einer Zeile, am Handy nur die Suche, die Chips liegen in der Liste. Ohne Zeile Monatserster steht die
Suchzeile direkt unter dem Kopf. Von selbst steht die Zeile im laufenden Monat, solange Targets prüfen, Targets
anwenden oder Überzogene decken offen ist und sie für den Monat nicht ausgeblendet ist; über den Kopfknopf steht sie im
laufenden und in kommenden Monaten jederzeit. Der Weg zu Targets prüfen ist Feld 1 der Zeile, der zu Targets anwenden
Feld 2; „Verteilen“ im grünen Block öffnet ebenfalls Targets anwenden. Der Spaltenkopf haftet unter dem Kopf. Der Titel entfällt, die
Navigation nennt die Seite, die `h1` bleibt für den Screenreader (`PageHeader.screenReaderTitle`). Die Seite läuft über
die volle Breite mit dem üblichen Seitenrand, der Zuwachs geht an die Spalte Kategorie, das Panel ist so breit wie in §7.6. Am PC
scrollen Zeile Monatserster, Suche und Chips mit. Am Handy haften die erste Kopfzeile und die Chips, Block Zu verteilen, Zeile Monatserster und Suche scrollen mit.

Die Seite Targets prüfen `#/budget/target-check` hat am Handy und am PC denselben Kopf: `PageHeader.top` mit Zurück und Titel,
darunter ein Satz 13 px in `text-secondary` („Vergleich mit dem Schnitt der letzten 12 Monate. 4 Hinweise · 9 passen“), die Zahlen
ohne eigene Farbe. Gelb steht dort nur am Titel „Gibst du mehr aus?“, an den Balken über dem Target und in deren Legende
(budgeting-ht88a). Die Gruppen sind Karten, jede klappt
auf und zu (`Button.disclosureListRow` in einer `h2`), beim Betreten offen, "Passt" zu. Eine Zeile steht ab 840 px
Breite der Liste (Container-Abfrage) in vier Spalten wie die Skizze (Name und Target, Mini-Balken 132 px, Ø und
Monate, Knöpfe; Name und Ø im Verhältnis 1,3 zu 1, Ø mindestens 10,5 rem), schmaler wie am Handy untereinander. "<Betrag> übernehmen" und "Anpassen …"
sind neutrale Knöpfe (`Button.Secondary`, ADR 0075 Punkt 3). "Anpassen …" öffnet das Target-Formular ab 1024 px als
Panel rechts (Breite nach §7.6), darunter als `BottomSheet.inspector`. In der Budget-Historie `#/budget/history` steht unter Zurück und Titel
das Feld „Zeigen“ (`Input.selectField`), es öffnet die kurze Auswahl „Historie zeigen“ (am Handy Sheet, sonst Dialog);
die Zeilen folgen §7.11 (budgeting-yarty). Die Höhe des Kopfs ist
gemessen (`ResizeObserver`, `--budget-month-bar-height`), weil er umbricht. Ein Halter mit
`overflow-hidden` nimmt dem Spaltenkopf das Haften: dort `overflow-clip`.


### 7.4 Fünf Orte und Navigation

**Regel:** BB hat fünf Orte: Übersicht, Kassenbuch, Budget, Reports (ADR 0115, budgeting-jjy6p) und Steckbriefe
(ADR 0116, factsheets-rxszj, Symbol Ausweis, Route `#/steckbriefe`, ohne Zähler). Die Leiste unten am Handy und die
Seitenleiste links am PC zeigen nur diese Orte, keine Aktionen; ein Ort darf einen Zähler tragen
(offene Buchungen an der Übersicht). In der Leiste unten und in der Rail (768 bis 1023 px) trägt die Übersicht statt eines
Symbols Buddys Kopf, 36 px und freigestellt (Roman, 2026-12-31, design-system-jynde); ob sie der aktive Ort ist, zeigt in der
Leiste nur die Beschriftung im Akzent, in der Rail dazu die Fläche. Die Einstellungen liegen hinter einem Symbol (Zahnrad). Die
Regeln sind eine Unterseite des Kassenbuchs (`#/ledger/rules`): der Knopf „Regeln“ steht im Kopf als erste Aktion in der
Form von „Abrufen“ daneben (ab 1280 px `secondary` mit Symbol und Text, von 1024 bis 1279 px derselbe Knopf nur mit
Symbol, unter 1024 px der Symbolknopf `PageHeader.iconButton`, ledger-s7chc), bei einem Wertpapierkonto fehlt er;
„Zurück“ führt zu den Buchungen mit Konto, Filter, Auswahl und Scrollstand wie vorher. Tabs („Buchungen“, „Positionen“) hat das Kassenbuch nur bei einem Wertpapierkonto. Quick Add ist
kein Ort; sein Versprechen (wenige
Klicks, kluge Vorbelegung) gilt für den Knopf „+ Buchung“ im Kassenbuch und in der Übersicht.
Weitere Seiten hängen unter einem Ort und haben im Kopf „Zurück“ (etwa Targets prüfen unter Budget, Regeln unter Kassenbuch).

Reports hat drei Reports als Tabs unter dem Titel: „Einnahmen und Ausgaben“ (`#/reports`), „Vermögen“
(`#/reports/vermoegen`, ledger-xk67j, ADR 0115 Nachtrag 2026-12-22) und „Ausgabenentwicklung“
(`#/reports/ausgabenentwicklung`, budgeting-s0shb, ADR 0115 Nachtrag 2026-12-26). Jeder Tab ist eine Route, Neuladen und
Zurück behalten ihn; in der Navigation ist an allen dreien „Reports“ aktiv. Die Leiste ist am PC 560 px breit, jeder Name
steht in einer Zeile. Bei 412 px brechen die langen Namen in zwei Zeilen um, „Ausgabenentwicklung“ an einem weichen
Trennstrich (U+00AD); `Tabs.bar` gibt dem Screenreader das Wort ohne ihn.

Was an den Orten steht:

- **Übersicht (Variante A):** zuerst „Zu tun“ als geordnete Liste mit genau einem Hauptknopf (die Zeile „Erwartete
  Einnahmen decken das Minus“ steht immer am Ende und nie groß; steht nur sie da, ist „+ Buchung“ die Hauptaktion, budgeting-wht0m), dann
  der Monat mit fester Höhe, dann Angepinnt (wächst mit), am Handy danach die Konten. Sind mindestens zwei Kategorien
  überzogen, steht vor den einzelnen Einträgen einer für alle (budgeting-c6t9m), auch wenn Zu verteilen dafür nicht
  reicht (budgeting-xzcnk).
- **Durchgehen:** Neue Buchungen geht man von der Übersicht aus durch, Karte für Karte.
- **Fragen an dich:** Offene Fragen an den Nutzer des Geräts stehen zuerst in „Zu tun“ und gehen auf derselben Karte
  durch, älteste zuerst, Hauptknopf „Erledigt, weiter“ ohne Prüfvermerk (ledger-g6jy5).
- **Import direkt:** Abgerufene Umsätze gehen sofort ins Kassenbuch, markiert als „zu
  prüfen“. Nur unsichere Duplikate warten; sie erscheinen beim Durchgehen als eigene Karte. Abrufen
  geht jederzeit von Hand.
- **Angepinnt:** Angepinnte Kategorien stehen auf der Übersicht. Anpinnen und Lösen geht dort und im
  Kategorie-Detail. Das Anpinnen wird als Zustand gespeichert (ADR 0083).

**Wann:** jede neue Seite, jeder Eintrag in der Navigation, jeder Einstieg in einen Ablauf.

**Wann nicht:** Aktionen (Erfassen, Abrufen, Sync) stehen als Knopf in der Ansicht und haben in der
Navigation keinen Platz. Ein sechster Ort braucht eine neue ADR. Die Leiste unten hat fünf gleich breite Spalten,
die Beschriftungen bleiben 12 px.

**Quelle:** ADR 0087 Punkte 9 (samt Nachtrag 2026-12-24), 10, 11, 12 und 14, ADR 0115 (Reports), ADR 0116 (Steckbrief); Recherche Abschnitt 6,
Handy 1 und 10.

### 7.5 Auswahl

**Regel:**

- Ein Umschalter (`Segmented`) steht nur für eine feste Menge von höchstens vier Optionen, die das
  Programm vorgibt (Monat, Woche, Jahr; Zuweisen, Holen, Abgeben).
- Alles, was der Nutzer anlegt (Konten, Kategorien, Gruppen, Flags), wählt man in einem Auswahlfeld
  mit Liste (`Input.searchableSelect`, `CategoryPicker`, am Handy im `BottomSheet`). Das Feld zeigt
  den gewählten Wert, eine Kontowahl zusätzlich den Saldo.
- Höchstens eine seitlich wischende Leiste je Ansicht, nur für Zweitrangiges (etwa die Vorschläge
  „Zuletzt“ beim Erfassen). Ihr Anfang ist nie abgeschnitten, das Ende darf angeschnitten sein, das
  letzte Element ist mit drei bis vier Wischern erreichbar.
- Was den Zustand einer Liste bestimmt (Konto, gesetzte Filter), ist ohne Öffnen eines Menüs
  sichtbar. Gesetzte Filter stehen als Chips mit „×“ über der Liste; eine Zahl am Filter-Knopf allein
  reicht nicht.
- **Kassenbuch am Handy:** oben die Kontowahl als Auswahlfeld mit Saldo, darunter die Suche und ein
  Filter-Knopf, der ein Sheet öffnet; gesetzte Filter als Chips. Das Kassenbuch hat am Handy keine
  seitlich wischende Leiste.

**Wann:** jede Wahl aus einer Menge, jede Filterzeile über einer Liste.

**Wann nicht:** Fünf oder mehr feste Optionen (etwa sieben Wochentage) sind ein Auswahlfeld.
Bereiche mit eigenem Inhalt sind `Tabs` (§5). Freitext, wo es eine endliche Menge gibt, ist Drift
(§7.2).

**Quelle:** ADR 0087 Punkte 13 und 15; Recherche Abschnitt 6, Handy 4 und 5.

### 7.6 Liste mit Panel (PC)

**Regel:** Ab 1024 px Breite (`lg`) stehen Liste und Panel nebeneinander, darunter nur eins von beiden. Das
Panel ist eine feste Spalte rechts mit 30 % der Fensterbreite, mindestens 380 px, höchstens 520 px
(`clamp(380px, 30vw, 520px)` wie im Prototyp Version 17). Die eine Quelle ist `Tokens.PanelWidths.panelWidthFor`:
`Viewport.start` schreibt sie als CSS-Variable `--panel-w`, die Klassen in `Tokens.PanelWidths` lesen sie, und die
Spaltenwahl der Kassenbuch-Tabelle rechnet mit derselben Funktion. Ohne gewählte Buchung zeigt das Panel im
Kassenbuch die Übersicht des Kontos (`Detail.overviewPanel`, ledger-rd7gb): Konto und Stand, Eingänge und Ausgaben im
laufenden Monat, „Braucht dich“, „Abruf“ je Bank und den Knopf zu den Gelöschten. Beim Budget: Ohne Auswahl zeigt das
Panel den Monat mit vier Summen und „Braucht dich“, mit Auswahl oben „‹ <Monat>“ und ✕ (`Detail.backRow`); ein zweiter
Klick auf die gewählte Zeile wählt sie ab (budgeting-me13q). Die übrigen Seiten zeigen dort den Satz des leeren Panels
(§7.12). Die Hülle ist auf jeder Seite dieselbe
(`Detail.panelWith`): sie beginnt unter dem Seitenkopf und haftet dort, mit Rand links und dem Seitenrand rechts, ohne
Karte, wie im Kassenbuch seit ledger-cnaz3. Im Report „Ausgabenentwicklung“ steht sie auf `surface-app` statt auf der
Kartenfläche (`Detail.panelWithAppSurface`, Skizze budgeting-s0shb). Der Prototyp lässt das Panel von oben bis an den Fensterrand reichen; BB
bleibt bei der Hülle des Kassenbuchs (Abweichung (c), Roman 2026-11-15, G12). Reicht die Breite neben dem
Panel nicht, fällt die Liste zurück: Kompaktliste im Kassenbuch, zweizeilige Zeilen in den Regeln (unter 560 px Liste),
Zeilen wie am Handy im Budget (unter 40rem Liste, bei 16 px Grundschrift also erst ab rund 1340 px Fenster die Tabelle;
Abweichung (a), G11), gestapelte Zeilen in Targets prüfen (unter 840 px). Was ein Ding der Liste zeigt, bearbeitet oder neu anlegt, steht
im Panel: Buchung, Regel, Kategorie, Target, die neue Buchung. Nach dem Anlegen zeigt das Panel das
neue Ding. Ein Dialog (`Modal`) ist nur eine kurze Frage (Rückfrage vor dem Löschen) oder eine Auswahl
(Kategorie, Konto, Targets anwenden).

**Wann:** jede Liste am PC, deren Zeilen ein Detail haben (Kassenbuch mit Buchungen und Regeln,
Budget, Targets prüfen, Kategorien). Im Kassenbuch und im Budget steht das Panel immer, in Targets prüfen nach
„Anpassen …“, in Kategorien mit offenem Formular. Das Detail im Durchgehen hat dieselbe Breite.

**Ausnahme Reports:** Die Seite Reports zeigt das Panel der Buchungen zu einem Betrag erst ab 1280 px
(`Components.Reports.Types.ReportPanelMinWidth`), darunter öffnet ein Klick auf einen Monatsbetrag das Sheet mit diesem
Monat. Grund: die Tabelle mit fester Namensspalte braucht neben dem Panel die Breite, bei 1024 px blieb für die Beträge
kaum Platz (Roman, 2026-12-10, Review zu budgeting-rp097). Die Einzelheiten einer Kategorie im Report
„Ausgabenentwicklung“ folgen derselben Grenze (budgeting-s0shb). Inspektor und alle anderen Panels bleiben bei 1024 px.

**Wann nicht:** Unter 1024 px öffnet das Detail als `BottomSheet` (§7.1). Eine Rückfrage oder eine
Auswahl wird kein Panel. Auf einer Seite ohne Liste öffnen „Neue Buchung“ (Übersicht) und „Regel anlegen“ aus dem
Durchgehen ab 1024 px als `Modal` in der Mitte, darunter als Sheet; nach dem Anlegen oder Abbrechen bleibt die Seite stehen
(Roman, 2026-11-11; ledger-hg5m5).

**Quelle:** ADR 0087 Punkt 16; Recherche Abschnitt 6, PC 1 und 2. Die Schwelle 1024 px folgt dem Prototyp (Roman, 2026-11-07); die Recherche nannte 840 px.

### 7.7 Mehrfachauswahl

**Regel:** Am PC wählt Umschalt-Klick einen Bereich ab der zuletzt gewählten Zeile, Strg- oder
Cmd-Klick nimmt eine Zeile dazu oder heraus, Umschalt+↑↓ erweitert die Auswahl um die nächste Zeile,
die Leertaste schaltet die aktuelle Zeile. Am Handy startet langes Drücken auf eine Zeile die
Auswahl, danach schaltet Tippen; die Leiste unten zeigt anstelle der Navigation Anzahl, Summe und die
Sammelaktionen.

Ab zwei Einträgen wird das Panel zur Zusammenfassung: Kopf „n Buchungen ausgewählt“ mit einem Knopf
zum Aufheben, die Summe groß, darunter Ausgaben und Einnahmen, die Aufteilung nach Kategorie (Splits
nach ihren Zeilen) und die Sammelaktionen. Eine Sammelaktion ist die Hauptaktion (etwa „Alle
geprüft“), die übrigen (Kategorie setzen, „Lena fragen“ bzw. „Fragen“, „Frage zurücknehmen“) sind neutral (§7.14).

**Wann:** Listen, auf deren Zeilen eine Aktion für viele Einträge zugleich sinnvoll ist (Kassenbuch).

Die Leiste unten zeigt bei einer gewählten Zeile Anzahl, Summe und alle Sammelaktionen
(`MultiSelect.barDesktop`), ab zwei nur Anzahl, Summe und „Auswahl aufheben“ (`MultiSelect.barDesktopCompact`); die
Zusammenfassung im Panel ist `MultiSelect.summaryPanel` (Kopf wie im Sheet, Summe in Mono 30 px über
`FontSizes.summary`, Karten mit Zeilen wie `.kv`; der Name unter „Nach Kategorie“ im Ton `SummaryTone`: „ohne
Kategorie“ Gelb, „außerhalb des Budgets“ in `text-muted`, sonst `text-primary`, ledger-hhgab), ihr „Kategorie setzen“ öffnet
`CategoryPicker.selectionPopoverInPanel`. Meint die Auswahl sicher nur Buchungen außerhalb des Budgets, ist „Kategorie
setzen“ gesperrt wie „fragen“, solange die Nutzer fehlen: der Grund steht als Tooltip am Knopf, am Handy dazu als Zeile unter den
Knöpfen (`CategoryAction.Reason`, ledger-hhgab). Ab 1024 px endet die Leiste am Panel: den rechten Rand gibt der Aufrufer
mit (`Tokens.PanelWidths.fixedRight`), der Baustein kennt die Seite nicht. Die Filterleiste daneben nutzt `ChipBar.chipWith` (Zahl klein in Mono hinter dem Umschalter, nur über 0, im aktiven Chip im
Akzent; „Zu prüfen“, „An dich“, „An <Name>“ und „Ohne Kategorie“ zeigen bei 0 keine Zahl, ledger-gssdy; Pfeil ▾ am Chip, der eine Auswahl öffnet). Kassenbuch: ledger-cnaz3.

**Wann nicht:** Listen ohne Sammelaktion bekommen keine Mehrfachauswahl. Bei einer einzigen gewählten
Zeile zeigt das Panel ihr Detail.

**Quelle:** ADR 0087 Punkt 17.

### 7.8 Tastatur

**Regel** (am PC, für jede Liste mit Panel; eine reine Regel für alle Seiten ist `ListKeys.actionFor` in
[`ListKeys.fs`](../../src/Client/DesignSystem/ListKeys.fs). Die Seite bildet ihre eigenen Tasten davor ab, etwa das
Kassenbuch G, L, J, K, Leertaste und Enter):

1. **Pfeile gehören der Liste**, auch wenn der Fokus im Suchfeld der Liste steht: ↑↓ wechseln die
   Zeile, ←→ den Tab im Panel. Ohne Auswahl wählt ↓ die erste und ↑ die letzte sichtbare Zeile;
   ←→ bleiben dann beim Cursor im Suchfeld.
2. In allen anderen Feldern (Betrag, Zugewiesen, Text) gehören die Pfeile dem Cursor.
3. Mit Alt, Strg oder Cmd gehört der Pfeil dem Browser (Alt+← zurück). Umschalt+↑↓ erweitert in
   Listen mit Mehrfachauswahl die Auswahl (§7.7), sonst markiert es im Feld.
4. Ein Druck ist ein Schritt. Hat `Tabs` die Taste schon genommen (`defaultPrevented`), reagiert die
   Seite nicht noch einmal.
5. Ein druckbares Zeichen, während kein Feld den Fokus hat, geht in die Suche der Liste
   (`typesIntoSearch`); die Leertaste bleibt beim Knopf mit Fokus und beim Scrollen. **Ausnahme Kassenbuch:**
   dort sind G, L, J und K belegt, getippt wird nicht in die Suche; „/“ setzt den Fokus in die Suche (Roman,
   2026-11-15, F9).
6. **Oberster Dialog zuerst:** Ist ein Dialog, ein Picker oder ein Sheet offen, bekommt er die Tasten
   zuerst und verbraucht sie; die Liste darunter reagiert nicht (`pageKeyActionFor`). Esc schließt nur
   den obersten Dialog und führt dorthin zurück, wo man herkam: der Fokus geht auf den Auslöser, aus
   dem Picker zurück ins Detail. Ohne Dialog schließt Esc zuerst das Panel (Detail, Formular, „Neue Buchung“),
   die Auswahl bleibt stehen; das nächste Esc hebt die Auswahl auf (ADR 0096 Punkt 2, Roman 2026-11-15, F4).
   Esc wirkt auch aus einem Feld, außer das Feld nimmt es selbst (etwa „Abbrechen“ einer Bearbeitung).
   Wer Esc nimmt, ruft `preventDefault`: sonst schließt der Browser unter 1024 px mit demselben Druck auch das Sheet
   (§7.1 Punkt 5). Eine Seite, die Esc am Dokument hört, lässt es unter 1024 px liegen, wenn ein Sheet offen ist, das
   ihre Kette nicht kennt (Kassenbuch: „Konto“, „Sortieren“ am Sortier-Chip, „Abrufen“): der Browser schließt es.

**Tastenleiste im Kassenbuch** (ledger-dxxj7, Skizze „Kassenbuch am PC“): fest am unteren Rand von der Navigation bis
zum Panel, ohne Auswahl. Eine kurze Zeile mit den wichtigsten Kürzeln („↑ ↓ J K bewegen“, „Enter Detail“, „G geprüft“,
„L Lena fragen“ (ab drei Nutzern „L fragen“), „Leertaste auswählen“, „/ suchen“), am Ende rechts „Alle Kürzel ▾“ (`Button.keyHintToggle`, Baustein
`ReviewCard.keyHintBar`). Er klappt
in derselben Leiste eine zweite Zeile mit den übrigen auf („⇧+G ungeprüft“, „⇧+↑ ⇧+↓ Auswahl erweitern“, „Pfeile wirken
auch in der Suche“, „Esc schließen“); der Stand gilt nur für die Sitzung. Die Tasten stehen wie in der Skizze in Mono
`text-secondary` ohne Kästchen, die Wörter in `text-muted`, 14 px Abstand zwischen den Einträgen: mit Tastenkästchen
(`ReviewCard.kbd`, Tastenleiste des Durchgehens) passte die kurze Zeile bei 1440 px nicht in eine Zeile. Die Einträge
kommen aus `keyboardHintShort` und `keyboardHintMore`; die Belegung selbst ändert die Leiste nicht.

**Wann:** Kassenbuch (Buchungen, Positionen eines Wertpapierkontos und Regeln), Budget, Kategorien (↑↓ öffnen die nächste Kategorie im Panel),
jede neue Liste mit Panel. Targets prüfen belegt nur Esc (die Zeilen tragen eigene Knöpfe, F5).

**Wann nicht:** Am Handy gibt es keine Seitentasten; dort schließt Esc nur ein offenes Sheet.

**Quelle:** ADR 0087 Punkte 18 und 19, ADR 0096 Punkt 2; Code `ListKeys.actionFor` und `ListKeys.escapeStep`,
geprüft gegen §7.8 als Aufzählung in `src/Tests/ListKeysTests.fs` und im Browser von
`scripts/key-invariants.test.mjs`. Eine neue Liste mit Panel bekommt dort einen Eintrag in `LISTS`, ein neuer
Auswahl-Dialog einen in `DIALOGS`. Diese Regel ist prose-only (nicht mechanisch erzwungen): kein Test merkt, wenn
eine Liste fehlt.

### 7.9 Auswahl-Dialog

**Regel:** Ein Auswahl-Dialog (Kategorie, Konto, Filter, Gruppe, Flag) hat oben ein Suchfeld. Am PC
steht der Fokus beim Öffnen sofort in der Suche. ↑↓ bewegen die Markierung durch die Optionen, ohne
die Liste neu aufzubauen; die markierte Option rückt ins Bild. Enter wählt die markierte Option, Esc
schließt nur den Dialog (§7.8). Ein Klick übernimmt sofort (Click-Commit, §7.1). Am Handy gibt es
keinen Autofokus, die Tastatur kommt erst beim Tippen ins Suchfeld (`Viewport.isFinePointer()`).

Eine kurze Auswahl (bis etwa sieben Optionen, etwa das Konto in „Neue Buchung“) hat keine Suche: am PC steht der
Fokus beim Öffnen auf der gewählten Option, ↑↓ bewegen ihn, Enter wählt (`PickerParts.ShortChoice`, Roman
2026-11-15, F7). Am Handy steht dieselbe Auswahl als Sheet. Beispiele: das Konto in „Neue Buchung“, die Gruppe in
„Kategorie bearbeiten“ (Feld mit Pfeil wie im Prototyp, G13), der Wochentag eines wöchentlichen Targets (Tab Target und
„Anpassen …“ in Targets prüfen; am PC ein Dialog, am Handy ersetzt die Auswahl den Inhalt des Sheets mit „Zurück“ oben,
budgeting-h2brj).

**Wann:** `CategoryPicker`, `CategoryMultiSelect`, `PayeePicker`, `Input.searchableSelect` und jede neue
Auswahl aus einer Liste.

**Wann nicht:** Ein Formular mit mehreren Feldern ist kein Auswahl-Dialog und steht im Panel (§7.6).

**Quelle:** ADR 0087 Punkt 20; ADR 0005.

### 7.10 Bewegung

**Regel:** Eine Animation hängt am Öffnen: Sheet und Dialog fahren einmal ein, wenn sie aufgehen.
Zeichnet die Seite neu (neuer Wert, Tippen in der Suche, Markierung bewegt), läuft keine Animation
erneut. Die Scrollposition eines offenen Dialogs bleibt beim Neuzeichnen erhalten, ebenso die der
Liste neben dem Panel.

**Wann:** jede Einblendung von Sheet, Dialog, Panel-Inhalt und Rückmeldung.

**Wann nicht:** Eine Animationsklasse, die bei jedem Rendern neu gesetzt wird, ist Drift. Kurven,
Dauer und `prefers-reduced-motion` regelt §6.

**Quelle:** ADR 0087 Punkt 21.

### 7.11 Historie

**Regel:** Buchung und Kategorie zeigen ihre Historie in derselben Form, je Eintrag eine Zeile mit
drei Spalten: links der Zeitpunkt (`TT.MM. HH:MM`, Mono, gedämpft), in der Mitte die Herkunft als
neutrales Kürzel (etwa „ROMAN“, BOB, YNAB; Mono, Großbuchstaben, dünner Rand, ohne Farbe) und der Text,
rechts der Betrag, falls es einen gibt. Der neueste Eintrag steht oben. Ein Filter nach Art ist ein
Auswahlfeld („Zeigen: Alle“).

**Wann:** jede Ansicht, die zeigt, was mit einem Ding passiert ist (Buchung, Kategorie,
Budget-Historie).

**Wann nicht:** Farbe für die Herkunft; eine eigene Form je Seite.

**Quelle:** Prototyp Version 14 (Grundlage von ADR 0087, Abschnitt Context), Historie in Buchung und
Kategorie. Baustein: `HistoryList` (§5), im Buchungs-Detail aufklappbar über `Detail.historySection` (ledger-zfj78);
Budget-Historie und Tab Historie im Kategorie-Detail mit Zusatz (Monat, Stand) über `rowWithNote`, ein Durchlauf
Targets anwenden über `disclosureRow` (budgeting-yarty). Kürzel dort: der Name des Nutzers für Entscheidungen in BB (infrastructure-hndrc, ledger-xh9mz), `YNAB` für
Beobachtetes und Übernommenes aus der Zeit mit YNAB (gespeicherte Ereignisse bis Dezember 2026, ADR 0119).

### 7.12 Leerer Zustand

**Regel:** Ein leerer Zustand hat einen kurzen Kopf und einen Satz, was hier erscheinen wird, und
bietet höchstens eine Aktion an. Beispiele aus dem Prototyp: „Keine Buchungen“ mit „Buchungen
erscheinen hier nach dem nächsten Import.“ und „Abrufen“; nach Suche oder Filter „Kein Treffer“ mit
„Keine Buchung passt zu Suche und Filtern.“ und „Filter löschen“; das leere Panel ohne Aktion, etwa „Regel wählen
oder eine neue anlegen.“ in den Regeln. Im Kassenbuch ist das Panel ohne Auswahl kein leerer Zustand: dort steht die
Übersicht des Kontos (§7.6, ledger-rd7gb). Ebenso im Budget: dort steht ohne Auswahl die Übersicht des Monats mit vier
Summen und „Braucht dich“ statt des gedämpften Satzes (§7.6, budgeting-me13q).

**Wann:** jede Liste, jedes Panel und jede Suche ohne Ergebnis (`Card.emptyState`).

**Wann nicht:** Ein Ladefehler ist kein leerer Zustand (`ErrorDisplay`); beim Laden steht ein
Skeleton (§6).

**Quelle:** Prototyp Version 14 (Grundlage von ADR 0087, Abschnitt Context); §8 Empty States.

### 7.13 Rückmeldung

**Regel:** Eine Rückmeldung verdeckt nie ein Bedienelement. Am Handy (unter 1024 px, auch 768 bis 1023 px mit
Rail) gibt es keinen Toast: jede Rückmeldung hat einen festen Platz (Baustein `Feedback`, §5). Die Plätze in dieser
Reihenfolge:

1. **Ergebnis am Ort sichtbar:** die Stelle bestätigt selbst. Das Feld leuchtet kurz (`Feedback.flash`), darunter
   steht die Bestätigung mit „Rückgängig“ (`Feedback.fieldNote`, „Bahn · 84,20 € verfügbar · Rückgängig“). Wechselt
   ein Knopf sichtbar („Lena fragen“ zu „Frage zurücknehmen“), ist er selbst die Bestätigung.
2. **Sheet offen:** eine Zeile im Sheet über dem Hauptknopf (`Feedback.sheetLine`; ist der Satz des Erfolgs selbst die
   Aussage, `Feedback.sheetLineWrapping`, die umbricht statt zu kürzen), nie darüber. Ausnahme: Steht der Hauptknopf im
   Kopf des Sheets, steht die Zeile direkt unter dem Kopf, fest außerhalb des rollenden Inhalts
   (`BottomSheet.withHeadPinned`; Meldungen ohne Feld im Formular eines Steckbriefs, factsheets-n5b2z). Im Budget steht
   eine Meldung zu einer Kategorie im Sheet dieser Kategorie, sonst an Platz 3 mit ihrem Namen vor dem Grund
   („Nicht zugewiesen“, darunter „Essen: <Grund>“, budgeting-nv1td). Ist dann das Sheet einer anderen Kategorie offen,
   deckt es die Leiste: unter 1024 px steht dieselbe Meldung zusätzlich darin, „Nicht zugewiesen · Essen: <Grund>“, ohne
   Knopf und über der eigenen Zeile der gezeigten Kategorie, falls eine da ist (`Feedback.sheetLineSilent`, die Ansage kommt
   nur aus der Leiste, budgeting-v7e3k). Am PC bleibt es beim Toast. Ebenso „Seite nicht gewechselt · Eine Eingabe ist
   noch offen.“ mit „Ansehen“ nach einem Tipp auf eine Nachricht: im offenen Sheet der Buchung über dem Hauptknopf im Fuß,
   ohne Fuß fest unter dem Kopf (`BottomSheet.viewPinned`), auch über einer gescrollten Auswahl sichtbar, neutral, dazu in der
   Leiste darunter (`Feedback.sheetLineSilentWrapping`, ledger-qbt3r). Tippt man „Jetzt durchgehen“, während das
   Durchgehen mit offener Eingabe schon dasteht, steht dort „Durchgehen nicht neu geladen · Neu laden verwirft die
   offene Eingabe.“ mit „Neu laden“, das die Eingabe verwirft und die Schlange neu lädt (ledger-k479r, ledger-nhaa2).
3. **Sonst:** die Meldungsleiste über der Navigation (`Feedback.bar`). Auf Seiten mit „+ Buchung“ trägt sie den
   Knopf (kein schwebender Knopf, die Liste endet über der Leiste); kommt eine Meldung, wird der Knopf zum runden
   „+“, links steht die Meldung zweizeilig: oben die Aktion (nie gekürzt, sie bricht um), darunter Name oder Grund
   (gekürzt mit „…“), rechts „Rückgängig“ oder „Erneut“. Seiten ohne „+ Buchung“ zeigen die Leiste nur, solange es
   eine Meldung gibt.

Dazu gilt:

- **Eine Meldung.** Gleiche Aktionen hintereinander werden eine („3 geprüft“, „Rückgängig“ nimmt alle zurück), eine
  andere Aktion ersetzt sie.
- **Kein ✕, kein Zeitlimit am Handy.** Die Meldung bleibt bis zur nächsten Aktion oder bis man die Seite verlässt. Ausnahme:
  Die gelbe Meldung nach einem Abbruch an einer Buchung geht, sobald die Buchung neu gelesen ist, nach einer Sammelaktion mit
  der Liste (§8 „Aufruf gescheitert“).
- **Fehler** stehen rot am selben Platz und bleiben bis zur nächsten Aktion; der Grund bricht dort um (höchstens drei
  Zeilen), weil am Handy kein `title` lesbar ist. Warnungen stehen gelb dort. Ausnahme im Durchgehen: Lehnt der Server einen
  zweiten Versuch ab, weil der erste ankam, wird die Zeile grün (§8).
- **Ein Zustand der Seite ist keine Meldung,** sondern ein Hinweis auf der Seite: mit Aktion `Feedback.stateHint`
  („Beträge nicht neu gelesen“ mit „Neu laden“ unter „Zu verteilen“, budgeting-gtrgk), ohne Aktion `ErrorDisplay.notice`.
- **Gelöschtes in einer Liste** hinterlässt am Platz eine Zeile (`Feedback.removedRow`, „„Regel drei“ gelöscht ·
  Rückgängig“) bis zur nächsten Aktion. Solange das Löschen läuft, steht dort „wird gelöscht …“ ohne Knopf, damit die
  Liste nicht springt; scheitert das Zurückholen, wird die Zeile rot mit Grund und „Erneut“, bricht es ab, gelb (`Feedback.removedRowIn`).
  Im Kassenbuch steht sie nach „Buchung löschen“ am Platz der Buchung, auch am PC und auch dann, wenn das Nachladen die
  Buchung aus der Liste nimmt; ohne Payee heißt sie „Buchung gelöscht“ (`Feedback.removedRowUnnamed`). Steht die Buchung
  nicht in der geladenen Liste, meldet die Leiste bzw. am PC der Toast (ledger-k68sd).
- **Aktion an einer Zeile in einem Dialog** (Pause-Symbol in der Vorschau Targets anwenden, budgeting-z3we7): solange
  sie läuft, ist die Zeile gedämpft und das Symbol dreht; scheitert sie, steht der Grund rot unter der Zeile
  (`Feedback.rowFailure`), bricht der Aufruf ab, der Satz gelb (`Feedback.rowLost`), bis zur nächsten Aktion im Dialog. Die Bestätigung mit „Rückgängig“ steht über den Knöpfen
  auf einem festen Platz (`Feedback.sheetLineSlot`), dort auch „wird aufgehoben …“, rot der Fehler
  und gelb der Abbruch („Unklar, ob die Pause bei <Name> aufgehoben ist: …“), beide mit „Erneut“.
  Verschwindet der fokussierte Knopf, geht der Fokus auf den nächsten passenden (§7.8 Punkt 6): nach dem Pausieren auf
  „Rückgängig“, nach dem Aufheben auf das Pause-Symbol der zurückgeholten Zeile.
- **Bestätigung am Feld im Detail** (Kassenbuch, ledger-p5y9s): höchstens eine im Detail, eine neue Aktion im Detail
  ersetzt sie, kein Zeitlimit. Schließt das Detail (Sheet oder Panel) mit offenem „Rückgängig“, wandert sie in die
  Leiste (am PC in den Toast): oben die Aktion („Kategorie geändert“), darunter der Payee, rechts „Rückgängig“. Fehler
  eines Befehls stehen unter dem Feld, solange das Detail offen ist (`Feedback.fieldNoteWith`): eine Ablehnung rot, ein
  Abbruch gelb, bis die Buchung neu gelesen ist (§8 „Aufruf gescheitert“).
- **Am PC (ab 1024 px)** gelten die Plätze 1 und 2 genauso: was man am Ort sieht, bestätigt auch am PC am Ort und ohne
  zusätzlichen Toast (Zeile „gelöscht“, „✓ Gespeichert“ am Feld, Leuchten, Pin-Knopf, Hinweis „nicht neu gelesen“,
  letzte Aktion unter „Passt, weiter“, Rückgängig am Feld). Den Toast unten rechts gibt es am PC nur für Meldungen
  ohne Ort (Platz 3): höchstens einer, er geht nach 5 s und hat ein ✕. Liegt dort eine Leiste (Auswahl-Leiste,
  Fußzeile), steht er darüber.
- **Ein Zustand für beide.** Die App hält genau eine Meldung (`Model.Feedback`, `FeedbackSlot.post` ersetzt oder fasst
  gleiche Wische zusammen). Unter 1024 px zeigt sie die Leiste, ab 1024 px der Toast, getrennt per CSS. Ein
  Seitenwechsel leert den Platz; Kassenbuch, Buchungs-Detail und Regeln gelten als eine Seite. Die Leiste liegt über
  der Navigation unten, ohne sie am unteren Rand, im Auswahl-Modus über der Auswahl-Leiste, von 768 bis 1023 px rechts
  der Rail; ihre Höhe hält die Seitenhülle frei (`--feedback-bar-height`). Ein offenes Sheet deckt sie.
- **Übergang (design-system-gkded, bis die Seiten umgestellt sind):** die Seiten melden weiter mit einem Text
  (`ShowToast`), die App teilt ihn am ersten „: “ oder „ · “ in Aktion und Detail („REWE geprüft“ statt „Geprüft“ /
  „REWE“). Rückmeldungen, die nach den Plätzen 1 und 2 an den Ort oder ins Sheet gehören, stehen bis dahin in der
  Leiste (am Handy nach dem Schließen des Sheets sichtbar) bzw. im Toast am PC. Neue Stellen setzen Aktion und Detail
  getrennt (`ShowFeedback`).

Der Text sagt knapp, was passiert ist („3 geprüft“). Lässt sich die Änderung zurücknehmen, bietet die Rückmeldung
„Rückgängig“.

**Wann:** nach jeder Aktion, deren Ergebnis man sonst nicht sofort sieht oder die man zurücknehmen können soll; am
Ort auch dann, wenn man das Ergebnis sieht (Leuchten, Bestätigung am Feld).

**Wann nicht:** Blockierende Fehler gehören in `ErrorDisplay` oder `Modal` (§5), Fehler zu einer Eingabe an das Feld
(`Input.groupWithError`, `ErrorDisplay.inline'`). Ein Zustand der Seite ist ein Hinweis (`Feedback.stateHint`, ohne Aktion `ErrorDisplay.notice`).
Bewegung regelt §6.

**Quelle:** ADR 0098 (Rückmeldung am Handy ohne Toast) und ADR 0087 Punkt 22.

### 7.14 Seitenaufbau

**Regel:**

- **Eine Hauptaktion je Ansicht**, als gefüllter Knopf im Akzent; alles andere ist neutral.
- Höchstens drei Schriftgrößen je Ansicht und höchstens zwei große Elemente (etwa Seitentitel und
  Saldo). Ausnahme: die Zusammenfassung einer Mehrfachauswahl im Panel (§7.7) hat wie im Prototyp `selSummary` mehr
  Größen, Kopf und Hinweis wie im Sheet, „Summe“ 12px, die Summe 30px (`FontSizes.summary`), in den Karten das Wort
  13px und der Wert 14px (ledger-cnaz3). Ausnahme ebenso: die Tabelle eines Reports hat wie die Skizze (budgeting-jjy6p,
  Board A und C) mehr Größen, Spaltenkopf 12px, Zeilen und Beträge 13px (am Handy die Beträge 12px), der Kopf eines
  Abschnitts 15px in der Display-Schrift. Der Report „Ausgabenentwicklung“ hat wie seine Skizze mehr Größen: Hinweise
  12px, Beträge 13px (am Handy 15px), Zeilen 14px (am Handy 15px), Kacheln 18px, Differenz im Panel 22px, Summe 28px
  (budgeting-s0shb). Die Übersicht im Panel des Kassenbuchs hat wie die Skizze mehr Größen:
  Abschnittskopf 10 px (Gruppenkopf wie im Budget, design-system-n7q3d), Wörter 12 px, Werte
  13 px, Zeilen 14 px, Kacheln 17 px, Stand 28 px (ledger-rd7gb). Das Panel der Budget-Seite ohne Auswahl hat wie die
  Skizze mehr Größen: Monat 18 px, Kacheln 12 px und 17 px, Kopf „Braucht dich“ 10 px, Zeilen 14 px (budgeting-me13q).
  Das Popover der Erklärung (`Explanation.popover`, Überziehung der Budget-Seite) hat wie die Skizze „Budget-Kopf:
  Überziehung erklären“ vier Größen: Titel 17 px, Name einer Ursache 14 px, Satz 13 px, Zeile darunter und Hinweis
  12 px (budgeting-hv4t8). Das Kategorie-Detail der Budget-Seite hat wie die Skizze „Budget-Inspektor“ mehr Größen: am PC
  Rückweg und Zeile zum Steckbrief 13 px, Name und Inhalt der Tabs 14 px, Zeile unter dem Namen und Tabs 12 px, Wörter der
  Kacheln 10 px, Zeiten im Verlauf 11 px; im Sheet dazu der Name 17 px und Beträge 15 px (factsheets-zpdet).
- **Feste Höhe vor variabler Höhe:** Blöcke mit fester Höhe stehen über Blöcken, die wachsen, damit
  ein fester Block immer an derselben Stelle steht.
- Gleiches steht nur einmal da: eine Kontowahl je Ansicht (Auswahlfeld oder Seitenleiste, nie beides).
- Das Wichtigste steht oben und links. Zahlen, die eine Entscheidung tragen, sind größer als Zahlen,
  die nur informieren.

**Wann:** jede Ansicht, auch Panel und Sheet für sich genommen.

**Wann nicht:** eine zweite Hauptaktion „für den Fall“; ein großer Wert ohne Entscheidung dahinter.

**Ausnahme:** Der Knopf „Verteilen“ im Block Zu verteilen der Budget-Seite ist grün getönt (`Button.SuccessTint`), nicht
im Akzent: er gehört zum grünen Block „Geld da“ (Roman, 2026-12-14, budgeting-xq9zb; getönt statt gefüllt, Roman,
2026-12-15, budgeting-hv4t8). Im Akzent steht auf der Seite nur „<Betrag> aus Zu verteilen decken“ in der Erklärung zur
Überziehung.

**Ausnahme:** Der Dialog „Targets anwenden“ hat keinen gefüllten Knopf. „Anwenden“ bleibt `Secondary` wie in der
Skizze, damit der Dialog ruhig bleibt (Roman, Prüfliste `f05-anwenden-hauptaktion`, 2026-12-09, Option A).

**Quelle:** ADR 0087 Punkte 23 und 24; Recherche Abschnitt 6, Handy 3, 6 und 8, PC 9.

### 7.15 Layout-Regeln Handy und PC

**Regel am Handy** (unter 768 px, `md`):

- Trefferfläche jeder Zeile und jedes Knopfs mindestens 48 × 48 px, 8 px Abstand zwischen Zielen
  (`TouchTargets.minSize`, §4).
- Seitenrand 16 px.
- Sheets haben einen sichtbaren Schließen-Knopf, Zurücktaste und Zurück-Geste schließen die oberste offene Ebene,
  eine Stufe je Druck, und verlassen die Seite nicht (§7.1 Punkt 5, dort auch, was keine Ebene ist). Sheets werden
  nicht gestapelt: eine Auswahl aus einem Sheet heraus ersetzt dessen Inhalt und führt nach der Wahl
  dorthin zurück (`CategoryPicker.sheetContent`: Titel und Schließen stellt das Sheet). Einzige Ebene
  über einem Sheet ist die Rückfrage `Modal.confirmDangerWith` (`AboveSheet`, §7.1 Punkt 4).

**Regel am PC** (ab 768 px, `md`; das Panel kommt ab 1024 px, §7.6):

- Freie Breite geht an Spalten und Panel, die Ränder bleiben gleich. Ab etwa 1600 px bekommt die
  Liste eine Höchstbreite oder es kommt eine Spalte dazu.
- Unterseiten mit einer Liste, die keine Spalten gewinnt, sind höchstens 860 px breit, linksbündig
  (`PageWidths.subPage`: Budget-Historie, Targets prüfen, Kategorien, budgeting-wnkgj). Neben einem offenen Panel gilt
  die Grenze nicht, dort nimmt die Liste den Rest neben dem Panel.
- Was am Handy hinter einem Menü liegt, steht am PC offen da: die Konten in der Seitenleiste, die
  Filter als sichtbare Zeile über der Liste. Die Funktion bleibt gleich.
- Ab 768 px steht die Navigation links als Seitenleiste oder Rail.
- Die Mindesthöhe aus §4 gilt am PC nicht, weil der Zeiger kleinere Ziele trifft; Untergrenze ist die
  Lesbarkeit.
- Fließtext im Panel hat höchstens 75 Zeichen je Zeile.
- Gruppen trennt man über Leerraum und Nähe; Rahmen und Karten nur, wo Leerraum nicht reicht.

**Wann:** jede Seite, beim Bauen und beim Vergleich mit Skizze und Prototyp.

**Wann nicht:** Die dichteren Zeilen des PCs gelten unter 768 px nicht, dort bleiben es 48 px.

**Quelle:** Recherche `seitenlayout-liste-detail-2026-11-07` Abschnitt 6, Handy 2, 7 und 9, PC 3 bis
8; ADR 0005 für die Sheets.

---

## 8. Voice / Tonalität (Microcopy)

Die UI spricht **Deutsch, direkt, knapp, ohne Füllwörter** — wie Roman selbst
("Neue Kategorienauswahl ist gut."). Kurzregeln:

- **Deutsch.** UI-Texte auf Deutsch (Code/Token-Namen bleiben Englisch).
- **Aufruf gescheitert** (infrastructure-wk8wp): der Grund kommt aus `Retry.failureText`, nie der Text der Ausnahme:
  „keine Verbindung zum Server“, der Satz des Servers mit Kennung, „Der Server antwortet mit Fehler 502“ oder „Die
  Antwort des Servers ließ sich nicht lesen. BB neu laden.“ Allein stehend beginnt er groß
  (`ErrorDisplay.sentenceStart`), nach „<Aktion>: “ steht er, wie er kommt. Beim Schreiben heißt die Farbe in Kassenbuch
  und Budget dasselbe (ledger-y73w7): eine Ablehnung steht rot („Kategorie nicht geändert“ und der Grund), ein Abbruch gelb,
  weil die Änderung angekommen sein kann: „Ob die Kategorie geändert ist, ist unklar: keine Verbindung zum Server.“ Als
  Abbruch zählt jede Ausnahme des Aufrufs, auch ein Serverfehler mit Kennung. Danach liest BB neu. An einer Buchung im
  Kassenbuch geht der gelbe Hinweis samt Meldung in Leiste oder Toast, sobald ein nach dem Abbruch begonnenes Lesen die
  Buchung bringt, ohne eigene Meldung: man sieht es am Wert. Scheitert das Lesen, bleibt er. In einer offenen Eingabe (Memo,
  Betrag, Payee, Aufteilung, „Neue Buchung“) bleibt er bis zum Speichern oder Abbrechen, in der Zeile des Durchgehens bis zur
  nächsten Aktion. Rückfragen behalten ihren eigenen Satz („Keine Antwort vom Server“). Eine Sammelaktion nennt keine Zahl
  („Ob die Buchungen geprüft sind, ist unklar: …“), ihre Auswahl bleibt, und die Meldung geht mit der neu gelesenen Liste
  (ledger-v8ejy). Im Durchgehen bleibt die Buchung stehen, auch wenn die Entscheidung ankam (nach „Ist neu“ als normale
  Karte): weiter geht es erst mit dem nächsten Tipp. Lehnt der Server einen zweiten Versuch ab, weil der erste ankam, wird
  die rote Zeile grün, sobald die Buchung neu gelesen ist.
- **Knapp.** Buttons als Verb oder Verb+Objekt: "Speichern", "Sync starten",
  "Kategorie wählen". Keine Höflichkeitsfloskeln ("Bitte klicken Sie hier, um …").
- **Direkt & ehrlich.** Fehlertexte benennen, was passiert ist und was zu tun ist —
  kein Beschönigen, kein generisches "Etwas ist schiefgelaufen", wenn die Ursache
  bekannt ist.
- **Beträge sprechen für sich.** Vorzeichen + Farbe (Grün/Rot) tragen die Bedeutung;
  kein "Sie haben X ausgegeben" drumherum nötig.
- **Empty States** sagen, was als Nächstes zu tun ist (`Card.emptyState` mit
  Aktion-Button), statt nur "Keine Daten".
- **Konsistente Begriffe.** Ubiquitous Language der BCs verwenden (Import, Kategorie,
  Sync, Split, Transfer) — nicht synonym variieren.

---

## Quellen (autoritativ — bei Konflikt gewinnt der Code)

- **Design-Tafeln und Handoffs** (`docs/ux/kassenbuch/tafeln/`, `docs/ux/kassenbuch/handoff-ablauf-*.md`)
  legen nur den Ablauf fest (Elemente, Zustände, Reihenfolge, Texte). Ihre Farben und Maße
  sind Stand September 2026 und werden nicht übernommen; die Optik kommt aus diesem
  Styleguide, den DS-Komponenten und `/styleguide`. Mechanisch abgesichert durch den
  Token-Wächter in `npm run test:scripts`.

- [`src/Client/DesignSystem/Tokens.fs`](../../src/Client/DesignSystem/Tokens.fs) — Farb-/Glow-/Spacing-/Preset-Tokens.
- [`src/Client/DesignSystem/`](../../src/Client/DesignSystem/): die Komponenten aus §5.
- [`src/Client/styles.css`](../../src/Client/styles.css) / [`index.html`](../../src/Client/index.html) — Spring-Easing, `prefers-reduced-motion`, visualViewport-Anker, Viewport-Meta.
- Route `/styleguide`: die echten DS-Komponenten als Live-Beispiele, die API steht in deren Doc-Kommentaren.
- `.claude/rules/design-tokens.md` — die harte Token-only-Regel + Grep-Checks.
- ADR 0005 (visual-viewport-Sheets + Click-Commit), ADR 0004 (Quick-Add-Picker).
- Prior art: `categorization/done/2026-06-11-mobile-category-picker-keyboard-ghostclick`,
  `infrastructure/done/2026-06-11-mobile-polish-sticky-filter-skeleton-springs`.

> Drift-Audit und Code-Konsolidierung gegen diesen Styleguide: `design-system-002`.
