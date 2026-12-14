---
id: ledger-gssdy
title: Eingänge grün in allen Buchungslisten, Filter-Chips ohne 0, Kategorie vor Memo am Handy, Kontostand groß im Feld „Konto“
status: backlog
type: feature
context: ledger
created: 2026-12-14
completed:
depends_on: [design-system-001-styleguide, design-system-y63wj]
blocks: []
tags: [kassenbuch, frontend, skizze, farbe, handy, design-system]
related_adrs: [0049, 0087]
related_research: []
prior_art: [ledger-dxxj7, ledger-cnaz3, ledger-d9z3n, ledger-t7k2w, budgeting-rp097, ledger-v6s7c]
---

## Why
Roman am 14.12.2026 im Vergleich mit YNAB: Die Richtung einer Buchung steht in BB nur als Plus oder Minus vor dem
Betrag, das muss man lesen. Zwei Spalten für Eingang und Ausgang kosten rund 110 px und gehen am Handy nicht. Am
Handy wird die Kategorie zu „Be…“ oder „EnP…“ gekürzt, während das Bank-Memo den Platz bekommt, und der Kontostand
steht klein und grau neben dem Kontonamen.

Teil A von dreien aus ledger-dxxj7 (Kassenbuch führt das Auge). Teil B ist ledger-rd7gb (Übersicht im Panel),
Teil C ist ledger-dxxj7 selbst (Rückweg und Tastenleiste, Gesamtvergleich mit der Skizze).

## What
Vorlage ist die Skizze https://claude.ai/artifact/DTvgbWCXBrZ6ArsLUD1hQ5, Ansichten „Kassenbuch am PC, nichts
gewählt“ (`KassenbuchPc.dc.html`), „Kassenbuch am PC, Buchung gewählt“ (`KassenbuchPcDetail.dc.html`) und
„Kassenbuch am Handy“ (`KassenbuchHandy.dc.html`), freigegeben von Roman am 14.12.2026. Dieser Teil übernimmt aus
ihr: die Farbe der Beträge (Zeilen und Detail-Kopf), die Chips am PC, Zeile 2 am Handy und das Feld „Konto“.

Von Roman entschieden (14.12.2026):
- **Eingänge grün und halbfett** im gedämpften Grün `success-soft` (`#78dc90`, Token aus design-system-y63wj),
  Ausgaben bleiben neutral mit Minus. Am Abend ergänzt: **in allen Buchungslisten**, nicht nur im Kassenbuch
  (Kassenbuch am PC und am Handy, Buchungen einer Kategorie im Budget-Inspektor, Panel und Sheet der Buchungen
  im Report, Durchgehen). Die Regel hängt an einer Stelle im DS, nicht je Seite. Summen einer Auswahl und
  Kontostände bleiben neutral wie im Styleguide. Das lockert ADR 0049 Punkt 2.
- **Filter-Chips ohne Zahl**, solange sie 0 ist.
- **Handy**: die Kategorie hat in Zeile 2 Vorrang vor dem Memo und kürzt erst bei 62 % der Zeilenbreite. Der
  Kontostand steht groß im Feld „Konto“.

### Stand im Code (14.12.2026)
- Ein Betrag in einer Listenzeile ist überall `Money.listAmount` bzw. `Money.listAmountClass`
  (`src/Client/DesignSystem/Money.fs`): Mono 500, `text-primary`, „+“ vor Eingängen. Im Kassenbuch rendert
  `entryMoney` (`src/Client/Components/Ledger/View.fs` um Zeile 329) die Handy-Zeile und die Kompaktliste, `tdMoney`
  (um 733) die Tabelle über `Table.amountCell`; gelöschte Buchungen über `Money.transactionDeleted`.
- Der Betrag im Kopf des Details ist `Detail.amount` und `Detail.amountButton` (`Detail.fs` um Zeile 70): neutral
  `text-primary`. Die Skizze zeichnet ihn für einen Eingang grün (`KassenbuchPcDetail.dc.html`, Farbe der Zeile).
- Das Durchgehen zeigt den Betrag über `ReviewCard.amount` (`ReviewCard.fs` um Zeile 99) mit dem Text aus
  `amountText` (`View.fs` um 5518, ohne „+“), dazu `ReviewCard.matchRow` auf der Duplikat-Karte.
- Der Report zeigt die Buchungen eines Betrags über `Report.drillEntries` mit Text (`DrillEntryLine.Amount`,
  `Report.fs` um Zeile 630). Die Beträge stehen dort im Vorzeichen des Reports: in einer Kategorie und in „Ohne
  Kategorie“ ist eine Ausgabe positiv und eine Erstattung negativ (`entriesOfMonth`, `entriesOfPage` in
  `src/Client/Components/Reports/Types.fs` um 715). Die Richtung der Buchung steckt also nicht im angezeigten
  Vorzeichen.
- Chips am PC: `pcChipCount` (`View.fs` um 3473) liefert für „Zu prüfen“, „Lena“, „Ohne Kategorie“ immer eine
  Zahl, auch 0; `ChipBar.chipWith` zeigt sie klein in Mono.
- Handy-Zeile 2 (`entryRow`, `View.fs` um 598, `ListRoles.mobileLine2`): Datum `shrink-0`, Konto in „Alle
  Konten“ `shrink-0 max-w-1/3`, Kategorie `min-w-0 max-w-3/5`, Lena-Marke, Memo `shrink-8`, Zustandswörter,
  „zu prüfen“ rechts. Weil Kategorie und Memo beide mit der Breite ihres Inhalts starten, verliert die Kategorie
  bei langem Memo trotzdem Platz.
- Feld „Konto“ (`accountField`, `View.fs` um 3660): `Input.selectField` mit dem Saldo über
  `Money.balanceInline … true "text-xs whitespace-nowrap"` klein und gedämpft direkt neben dem Namen.

### Stellen, an denen Eingänge grün werden
Am Code gesucht (`Money.listAmount`, `Table.amountCell`, `Detail.amount`, `ReviewCard.amount`, `Report.drillEntries`):
1. Kassenbuch, Tabelle am PC: `tdMoney` über `Table.amountCell` (`View.fs`).
2. Kassenbuch, Handy-Zeile und Kompaktliste: `entryMoney` (`View.fs`).
3. Kassenbuch, Kopf des Details in Panel und Sheet: `Detail.amount`, `Detail.amountButton` (wie die Skizze).
4. Budget, Buchungen einer Kategorie im Inspektor: `detailEntryLine` (`src/Client/Components/Budget/InspectorView.fs`
   um Zeile 56).
5. Report, Buchungen eines Betrags in Panel und Sheet: `Report.drillEntries` über `entryLines`
   (`src/Client/Components/Reports/View.fs` um Zeile 104).
6. Durchgehen, Betrag der Karte und der Duplikat-Karte: `ReviewCard.amount` (`View.fs` um 5559 und 5721) und
   der Betrag in `ReviewCard.matchRow` („Schon im Kassenbuch“).
7. Übersicht, „Neueste Buchungen“: `recentBlock` (`src/Client/Components/Overview/View.fs` um Zeile 328). Roman nannte
   sie nicht ausdrücklich, sie ist aber eine Buchungsliste („alle Buchungslisten“).

Neutral bleiben (keine Buchung oder eine Summe): Summenzeile der Treffer (`summaryRow`, `Money.listAmount
model.TotalAmount`), Summe der Auswahl (`MultiSelect`), Summe im Inspektor (`detail-total`), Betrag einer Zelle im
Report (`Report.drillAmount`) und die Tabelle des Reports, Kontostände (Seitenleiste, Kopf, Feld „Konto“,
Kontowahl), Bewegungen der Budget-Historie und des Inspektors (`signedListAmount`, Geld zwischen Kategorien),
Split-Zeilen im Detail, Historie (`HistoryList`), Bankvergleich, gelöschte Buchungen (`transactionDeleted`).

### Regel an einer Stelle
In `Money.fs` entscheidet eine reine Funktion den Ton einer Buchung aus ihrem eigenen Betrag (Vorzeichen der
Buchung, nicht der Anzeige) und ob sie gelöscht ist: Eingang (Betrag > 0, nicht gelöscht), Ausgabe (< 0), neutral
(0 oder gelöscht). Dazu die Klassen des Tons (Eingang: Mono 600 `success-soft`; Ausgabe und neutral: Mono 500
`text-primary`) und ein Listenbaustein für eine Buchung (etwa `Money.entryAmount`), der „+“ vor Eingängen setzt.
`Table.amountCell`, `Detail.amount`, `Detail.amountButton`, `ReviewCard.amount`, `ReviewCard.matchRow` und
`Report.drillEntries` nehmen den Ton von dort. Wo der Text ein anderes Vorzeichen trägt als die Buchung (Report),
bekommt die Zeile den Ton aus der Buchung: `DrillEntry` und `DrillEntryLine` tragen dafür die Richtung der Buchung
(Client-Typen, kein Feld in `src/Shared/`). Eine Erstattung in einer Kategorie steht im Report also als „−12,00 €“
in Grün (Entscheidung des Refine, Grund: Grün heißt „Geld kam herein“, das gilt für die Erstattung; Punkt für die
Sichtprüfung unten).

### Gilt weiter und ist in der Skizze nicht gezeichnet
- Statuskante „zu prüfen“ (gelb, mit `sr-only`-Wort), Kennzeichen hinter dem Payee (Lena-Marke, „doppelt?“, „nicht in
  YNAB“, Gelöscht-Zeichen), ausgegraute Zeilen (`.filtered-out-text`: Texte `text-muted`; der grüne Betrag einer
  ausgegrauten Zeile wird ebenfalls `text-muted`, wie jeder Text der Zeile außer gelben Hinweisen und Lena-Flag).
- Mehrfachauswahl, Summenzeile, Sortieren, Spaltenstufen, Kompaktliste: unverändert.
- Handy: Datum vorn, Konto in „Alle Konten“, Lena-Marke, Zustandswörter, „zu prüfen“ in Gelb rechts in Zeile 2,
  Wisch „Geprüft“, Auswahl-Modus.
- Filter-Sheet am Handy zeigt die Anzahlen wie heute, auch 0 (Romans Entscheidung betrifft die Chips am PC).
- Prüfstand „geprüft“ im Detail bleibt in `success`.

### Abweichungen von der Skizze (Standard des Conductors, 14.12.2026)
- (c) Filter-Chips bleiben in der Gestalt von `ChipBar.chipWith` (12 px halbfett, `text-secondary`) statt 14 px und
  teils `text-primary` wie gezeichnet. Grund: Romans Entscheidung betrifft nur die Zahl, die Chip-Gestalt ist seit
  ledger-cnaz3 (Prototyp Version 17) im DS.
- (f) Kategorie am Handy in `text-secondary` (`#a3a3bd`) wie im Styleguide (Ruhige Listen: Kategorie „gleich“ am
  Handy) statt `#c4c4d8`, für das es keinen Token und keine Bedeutung gibt. Den Vorrang vor dem Memo gibt die Breite.

## Acceptance criteria

### Ton der Buchung, an einer Stelle
- [ ] In `src/Client/DesignSystem/Money.fs` gibt es die reine Funktion für den Ton einer Buchung (Eingang, Ausgabe,
      neutral) aus Betrag der Buchung und gelöscht, die Klassen je Ton und einen Listenbaustein mit „+“ vor
      Eingängen. Test unter .NET: positiv ist Eingang, negativ Ausgabe, 0 neutral, gelöscht und positiv neutral.
- [ ] Alle sieben Stellen aus „Stellen, an denen Eingänge grün werden“ nehmen ihren Ton von dort: ein Eingang steht
      Mono 600 in `success-soft` mit „+“, eine Ausgabe Mono 500 `text-primary` mit „-“ (im Report mit dem
      Vorzeichen des Reports, Ton aus der Buchung). Größen bleiben je Stelle wie heute (Liste 14/15 px, Detail
      `text-xl md:text-2xl`, Karte des Durchgehens 20 px, Report 13/14 px). Das Durchgehen zeigt vor einem Eingang
      jetzt „+“ wie die Liste.
- [ ] `Money.listAmount`, `signedListAmount` und alle Stellen unter „Neutral bleiben“ sind unverändert neutral.
- [ ] Report: die Richtung der Buchung kommt in `DrillEntry` aus dem Betrag der Buchung vor dem Umdrehen des
      Vorzeichens (`entriesOfMonth`, `entriesOfPage`). Test unter .NET: in einer Kategorie ist eine Ausgabe nicht
      grün und eine Erstattung grün, bei einem Payee der Einnahmen ist der Eingang grün.
- [ ] Eine ausgegraute Zeile (`.filtered-out-text`) zeigt den Betrag in `text-muted` wie ihre übrigen Texte; die
      Regel im Styleguide (Ruhige Listen, ausgegraute Zeile) nennt den grünen Betrag ausdrücklich.
- [ ] ADR 0049 bekommt den Nachtrag:
      „## Nachtrag 2026-12-14: Eingänge in Buchungslisten grün (ledger-gssdy)
      Punkt 2 gilt für Eingänge nicht mehr (Entscheidung Roman 2026-12-14 nach dem Vergleich mit YNAB). In jeder
      Liste von Buchungen (Kassenbuch am PC und am Handy, Buchungen einer Kategorie im Budget-Inspektor, Buchungen
      eines Betrags im Report, Neueste Buchungen auf der Übersicht, Durchgehen) und im Kopf des Buchungs-Details steht
      ein Eingang halbfett (600) im gedämpften Grün `success-soft` (#78dc90) mit „+“, eine Ausgabe bleibt neutral in
      `text-primary` 500 mit „-“. Maßgeblich ist die Richtung der Buchung, nicht das angezeigte Vorzeichen (im Report
      steht eine Erstattung als Minus und ist grün). Grund: die Richtung stand nur im Vorzeichen und musste gelesen
      werden; zwei Spalten für Eingang und Ausgang kosten rund 110 px und passen am Handy nicht. Das Grün meldet „Geld
      kam herein“. Trägt eine Zeile zugleich die Statuskante „zu prüfen“, zeigen beide ihre Farbe. Neutral bleiben
      Summen (Treffer, Auswahl, Zelle eines Reports), Kontostände, Bewegungen zwischen Kategorien und gelöschte
      Buchungen. Die Regel steht an einer Stelle in `Money`.“
- [ ] Styleguide §2, Tabelle „Ruhige Listen“, Zeile **Betrag** lautet: „Mono 500 14px `tabular-nums` `text-primary`,
      rechtsbündig, Ausgaben mit „-“; in Buchungslisten Eingänge Mono 600 in `success-soft` mit „+“ (Ton aus
      `Money`, ADR 0049 Nachtrag 2026-12-14); Summen und Bewegungen zwischen Kategorien neutral, auch positiv mit „+““
      | „Mono 15px, sonst gleich“. §2 „Praktische Konsequenzen“: der Punkt „Geld in Listen und Tabellen: neutral“
      nennt die Ausnahme für Eingänge von Buchungen, der Punkt zum Einzelbetrag mit Gewicht nennt den Kopf des
      Buchungs-Details (Eingang `success-soft`, Ausgabe neutral) statt Grün/Rot. §5 Zeile **Money** nennt den neuen
      Baustein und die Funktion des Tons. `/styleguide` Abschnitt 8a zeigt eine Liste mit Eingang, Ausgabe,
      gelöschter und ausgegrauter Zeile.

### Filter-Chips am PC
- [ ] „Zu prüfen“, „Lena“ und „Ohne Kategorie“ zeigen ihre Zahl nur über 0 (`pcChipCount` liefert bei 0 `None`).
      Test unter .NET je Chip für 0 und 1. Styleguide §7.7 (Absatz zu `ChipBar.chipWith`) und die README-Stelle
      „Kassenbuch am PC“ („Zu prüfen n“, „Lena n“, „Ohne Kategorie n“) sagen „Zahl nur über 0“.

### Handy
- [ ] Zeile 2 der Handy-Zeile: die Kategorie nimmt die Breite ihres Namens, höchstens 62 % der Zeile, und schrumpft
      nicht unter 72 px (kürzere Namen behalten ihre eigene Breite); das Memo startet mit Breite 0 und nimmt nur den
      Rest. Datum, Konto, Lena-Marke, Zustandswörter und „zu prüfen“ bleiben, wie sie sind, „zu prüfen“ bleibt auch
      bei 320 px im Bild. Die Klassen stehen in `Tokens.ListRoles` (keine Breitenwerte im Feature-Code), die Regel im
      Styleguide (Ruhige Listen, Zeile Kategorie, Spalte Handy: „hat in Zeile 2 Vorrang vor dem Memo, kürzt erst bei
      62 % der Zeile, nie unter 72 px“). Gilt für das Kassenbuch; der Inspektor nutzt `mobileLine2` ebenfalls und
      bekommt dieselbe Aufteilung, wenn er Kategorie und Memo zeigt, sonst bleibt er.
- [ ] Feld „Konto“ wie die Skizze: Bezeichnung „Konto“ 11 px `text-secondary` über dem Namen (15 px), der Stand
      rechts vor dem Pfeil in Mono 17 px halbfett, `text-primary`, negativ Rot (§2 Kontostand), Feld 56 px hoch,
      Radius 10 px, Fläche `bg-input`, Rand `border-strong`. Neue Variante in `src/Client/DesignSystem/Input.fs`
      (etwa `Input.selectFieldWithAmount`) mit Zeile **Input** im Styleguide §5 und Eintrag auf `/styleguide`; die
      Größe 17 px als Token in `Tokens.FontSizes` mit Kommentar, kein `text-[Npx]` im Feature-Code. §2
      „Kontostände“ nennt für das Feld „Konto“ die neue Variante statt `balanceInline`. Beim Laden und nach einem
      Fehler steht kein Stand wie heute.

### Sweep, Vergleich, Gate
- [ ] Layout-Sweep ohne neuen Zustand (`MAX_LAYOUT_STATES` = 63 ist erreicht): der Handy-Teil des Zustands
      `kassenbuch` bekommt in seinem Mock eine Zeile mit langer Kategorie und langem Memo und einen Eingang
      (Kommentar mit ledger-gssdy). Welcher Zustand wie erweitert wurde, steht im Outcome. `npm run test:sweeps` grün.
- [ ] Ändert sich ein Pflichtfeld eines Records in `src/Shared/` (geplant ist keins), werden die Fixtures in
      `scripts/*.test.mjs` und `scripts/layout-states.mjs` im selben Schritt mitgezogen.
- [ ] Ausschnitt neben der Skizze verglichen, Abweichungen nur die genannten: Screenshots von BB bei 1440 × 900 (Liste
      mit Eingängen, Chips ohne 0, Detail eines Eingangs) und 390 × 844 (Zeile 2, Feld „Konto“) neben den
      Screenshots der Skizze (Pfade gibt der Conductor mit), im Outcome mit Pfaden und den Unterschieden; jeder ist
      (c), (f) oder Daten. Dazu je ein Screenshot der übrigen Stellen 4 bis 7 mit einem Eingang.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.
- [ ] README des Kontexts über `README_DELTA`, geprüft mit `npm run check:readme-delta -- --bc ledger`: Betrag in der
      Zeile und im Detail-Kopf, Chips, Handy-Zeile, Feld „Konto“. Die Stellen in budgeting (Inspektor, Report) nennt
      das Outcome; ihre README-Sätze zieht der Conductor nach, falls dort Beträge als neutral beschrieben sind.

### Sichtprüfung durch Roman (Prüfliste nach dem Bau)
- [ ] Am PC (1440 px) und am Handy (412 px): Eingänge springen beim Überfliegen heraus, ohne die Liste laut zu
      machen. [human-eye]
- [ ] Report, Buchungen einer Kategorie mit einer Erstattung: wirkt „−12,00 €“ in Grün richtig? (Entscheidung des
      Refine, siehe „Regel an einer Stelle“.) [human-eye]
- [ ] Am Handy ist die Kategorie bei langem Bank-Memo lesbar, der Stand im Feld „Konto“ ist auf einen Blick da.
      [human-eye]

## Notes
- Skizze: Quelltext unter `/private/tmp/claude-501/s/444968196774/scratchpad/skizze-final/` (kann nach einem
  Neustart weg sein; der Conductor legt die Dateien vor dem work-Lauf neu ab, Artifact
  https://claude.ai/artifact/DTvgbWCXBrZ6ArsLUD1hQ5). Screenshots der Skizze besorgt der Conductor vor dem work-Lauf
  von Roman. Die Skizze kommt nicht ins Repo, sie enthält echte Buchungen: daraus nur Farben, Maße und Texte der
  Oberfläche.
- Farben der Skizze auf Tokens: `#78dc90` = `success-soft`, `#e8e8f0`/`#a3a3bd`/`#8787a5` = text primary/secondary/
  muted, `#16162e` = `bg-input`, `#6a6c86` = `border-strong`.
- Der Token `success-soft` kommt aus design-system-y63wj; diese Task legt ihn nicht an. Fehlt er beim Bauen, geht die
  Task zurück (Abhängigkeit nicht erfüllt).
- Dateien, die auch ledger-rd7gb (Teil B) anfasst: `src/Client/Components/Ledger/View.fs`, `Detail.fs`,
  `standards/frontend/styleguide.md`, `scripts/layout-states.mjs`. Deshalb läuft B nach A.
- Nachtrag Conductor, 14.12.2026: Screenshots und Quelltext der Skizze liegen dauerhaft unter
  `~/my_apps/budgetbuddy-dev/skizzen/auge-fuehren/` (`Main.png`, `Handy.png`, `KassenbuchPc.png`,
  `KassenbuchPcDetail.png`, `KassenbuchHandy.png`, je 2x, dazu die `.dc.html`). Das ersetzt frühere Sätze, die
  Screenshots fehlten. Außerhalb des Repos, weil die Skizze echte Buchungen zeigt; nichts davon ins Repo kopieren.
