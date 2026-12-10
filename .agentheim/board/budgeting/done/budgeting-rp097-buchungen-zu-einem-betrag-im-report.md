---
id: budgeting-rp097
title: Report „Einnahmen und Ausgaben“ zeigt die Buchungen zu einem Betrag, am PC im Panel rechts, am Handy im Sheet einer Kategorie mit Balken je Monat
status: done
type: feature
context: budgeting
created: 2026-12-10
completed: 2026-12-10
depends_on: [budgeting-jjy6p]
blocks: []
tags: [report, drilldown, etappe-4]
related_adrs: []
related_research: [reports-apps-im-vergleich-2026-12-10, reports-muster-handy-nutzerstimmen-2026-12-10]
prior_art: [budgeting-m1bce]
---

## Why
Der Klick von der Zahl in die Buchungen ist in den verglichenen Apps Standard (YNAB, PocketSmith, Banktivity) und
wurde bei Actual ausdrücklich verlangt (Research 2026-12-10). Ohne ihn bleibt ein Ausreißer im Report eine Zahl ohne
Erklärung.

## What
Nach der freigegebenen Skizze https://claude.ai/artifact/WSsLp9mZvWhuwJ8Y7GZxag, Board B (PC) und D (Handy), freigegeben
von Roman am 2026-12-10.

**PC (ab 1024 px, Board B):** Ein Klick auf einen Monatsbetrag einer Kategorie- oder Payee-Zeile öffnet rechts ein
nicht modales Panel (380 px), die Tabelle bleibt daneben stehen, die gewählte Zelle trägt einen Rahmen im Akzent.
Im Panel:
- oben klein „<Gruppe> · <Monat Jahr>“ (bei Einnahmen „Einnahmen · <Monat Jahr>“), darunter der Name als Titel, rechts ×.
- der Betrag groß in Mono, rechts daneben „<Differenz> € über Ø <Ø> €“ in Gelb bei einem Ausreißer, sonst „<Differenz> €
  über/unter Ø <Ø> €“ gedämpft; ohne Durchschnitt fehlt der Satz.
- die Buchungen des Monats: Datum, Payee, Betrag, neueste zuerst, bei Split nur der Anteil (wie im Tab Buchungen des
  Inspektors). Ein Klick öffnet die Buchung im Kassenbuch (`#/ledger/entry/<id>`).
- „Im Kassenbuch zeigen →“: öffnet das Kassenbuch mit Filter Kategorie und Zeitraum des Monats (bei einer Payee-Zeile
  Kategorie „Inflow: Ready to Assign“, Zeitraum und Suche nach dem Payee).
- Klick auf eine andere Zelle tauscht den Inhalt, × oder Esc schließt.
Summen-, Gruppen-, Ø- und Netto-Zellen öffnen nichts.

**Handy (Board D):** Ein Tipp auf eine Kategorie- oder Payee-Zeile öffnet ein Sheet von unten:
- oben die Gruppe klein, darunter der Name als Titel, rechts ×.
- zwei Kacheln „Ø <n> volle Monate“ und „Summe <Zeitraum>“.
- je Monat eine Zeile mit Monatsname, Balken (Länge relativ zum größten Monat) und Betrag; volle Monate neueste
  zuerst, der laufende als letzte Zeile gedämpft mit „· läuft“; ein Ausreißer mit gelbem Balken und gelb hinterlegter Zeile.
- darunter „<Monat> · <n> Buchungen“ mit der Differenz zum Ø, die ersten drei Buchungen (Datum, Payee, Betrag) und
  „Alle <n> im Kassenbuch zeigen →“. Start: der neueste volle Monat; ein Tipp auf einen Monat zeigt dessen Buchungen.

## Acceptance criteria
- [ ] PC: Klick auf einen Monatsbetrag einer Kategorie öffnet das Panel mit Kopf, Betrag, Satz zum Ø und den Buchungen
      wie oben; die Tabelle bleibt bedienbar, die Zelle ist markiert.
- [ ] PC: Klick auf einen Monatsbetrag einer Payee-Zeile zeigt die Einnahmen dieses Payees im Monat.
- [ ] PC: Summen-, Gruppen-, Ø- und Netto-Zellen öffnen nichts; Esc und × schließen das Panel.
- [ ] Handy: Tipp auf eine Zeile öffnet das Sheet mit Kacheln, Balken je Monat und den Buchungen des neuesten vollen
      Monats; Tipp auf einen Monat wechselt die Buchungen.
- [ ] Eine Buchung öffnet sich im Kassenbuch; „Im Kassenbuch zeigen“ öffnet das Kassenbuch mit Kategorie und Monat
      gefiltert (Payee: zusätzlich Suche).
- [ ] Die Buchungen kommen aus `LedgerApi.getCategoryMonthEntries` (bei Payee mit der Kategorie „Inflow: Ready to
      Assign“, im Client gefiltert nach Payee, „ohne Payee“ nach fehlendem Payee), ohne YNAB-Aufruf; späte Antworten
      nach einem Wechsel der Zelle gelten nicht (Lade-Nummer, mit Test).
- [ ] Die Zeile „Ohne Kategorie“ öffnet Panel und Sheet wie eine Kategorie; die Buchungen kommen aus der Buchungsliste
      des Kassenbuchs mit Chip „Ohne Kategorie“ und dem Zeitraum des Monats (`getLedgerEntriesPage`, ohne neuen
      Endpoint), „Im Kassenbuch zeigen“ setzt denselben Chip und Zeitraum.
- [ ] „Im Kassenbuch zeigen“ ersetzt die Filter des Kassenbuchs (Konto „Alle Konten“, übrige Filter und Chips
      zurückgesetzt) und lädt die Liste neu; Zurück im Browser führt auf die Reports.
- [ ] Seite neben der Skizze verglichen (Board B und D), Abweichungen nur die genannten, Screenshot-Vergleich im Outcome.
- [ ] Layout-Sweep: Zustände mit offenem Panel (PC) und offenem Sheet (Handy 412 px); welcher Zustand dafür wegfällt
      oder warum keiner, steht im Outcome.

## Notes
- Skizzen-Dateien: `/private/tmp/claude-501/s/315239858202/scratchpad/skizze-rp097/project/PC-Drilldown.dc.html` und
  `Handy-Detail.dc.html`; Screenshots unter `/private/tmp/claude-501/s/315239858202/scratchpad/skizze-rp097/static/`
  (`PC-Drilldown.png`, `Handy-Detail.png`).
- Abweichung von der Skizze: die Buchungen stehen neueste zuerst (Skizze: älteste zuerst), wie im Tab Buchungen des
  Inspektors, damit beide Listen derselben Kategorie gleich sortiert sind.
- Die Skizze zeigt die Zeile „Ohne Kategorie“ nicht; ihr Verhalten
  (Kriterium oben) hat der Conductor beim Verfeinern festgelegt, weil der Report sie zeigt und ein Ausreißer dort
  genauso eine Erklärung braucht. Punkt (b) in der Prüfliste nach dem Lauf.
- „ohne Payee“: „Im Kassenbuch zeigen“ setzt Kategorie und Zeitraum ohne Suche (nach einem leeren Payee kann die
  Suche nicht filtern), die Liste zeigt also auch Einnahmen mit Payee.
- Einen Einstieg ins Kassenbuch mit vorgegebenem Filter gibt es heute nicht (`#/ledger` trägt keine Filter in der
  URL). Gebraucht wird eine Nachricht, die den Filterzustand des Kassenbuchs setzt und auf `Ledger` navigiert; Filter
  in der URL sind nicht verlangt. Felder: `LedgerEntryPageQuery.CategoryIds`, `DateFrom`, `DateTo`, `Search`,
  `WithoutCategory` (`src/Shared/Domain.fs`).
- Die Kategorie-Id von „Inflow: Ready to Assign“ kennt der Client über den Namen (`readyToAssignCategoryName`,
  `src/Shared/Domain.fs`); die Einnahmen im Report rechnet der Server aus genau dieser Kategorie
  (`Server/Budgeting/Domain.fs`, `IncomeExpenseInputs.Income`).
- Bestehendes Muster für Buchungen eines Kategorie-Monats mit Lade-Nummer: Inspektor-Tab Buchungen in
  `src/Client/Components/Budget/State.fs` (um Zeile 453).

## Verifier note (iteration 1)

REASONS:
- Check 5 (README sync): Der Satz im README_DELTA-Append „Buchungen zu einem Betrag“ („Am Handy und unter 1024 px öffnet ein Tipp auf die Zeile (unter 1024 px auch ein Klick auf einen Monatsbetrag, dann mit diesem Monat) ein Sheet …“) passt nicht zum Code: ein Tipp auf die Zeile öffnet nur im Layout `Narrow` (unter 768 px) etwas; von 768 bis 1023 px ist die Tabelle `Wide`, dort öffnet nur ein Klick auf einen Monatsbetrag das Sheet mit diesem Monat.
- Im selben Body: „× oder Esc schließen es (der Fokus geht zurück auf die Zelle)“; nur Esc gibt den Fokus zurück (`DrillDismissedByEscape`), × (`CloseDrill`) bewegt keinen Fokus.
- Alles andere bestanden: Kriterien mit Tests, `BB_VERIFY_FULL=1 ./verify.sh` VERIFY: PASS (dotnet 6943, node 459), `npm run test:sweeps` 56 grün, Layout-Zustand und `MAX_LAYOUT_STATES` 63 begründet, Invariante 6 mit Gegenbeweis, Skizzen-Abweichungen begründet; der fehlende graue Satz im Panel gehört in die Prüfliste (b).

SUGGESTED_FIX: README_DELTA-Body so schreiben, wie der Code es tut: unter 768 px öffnet ein Tipp auf die Zeile das Sheet mit dem neuesten vollen Monat; von 768 bis 1023 px öffnet ein Klick auf einen Monatsbetrag das Sheet mit diesem Monat; den Fokus gibt nur Esc an die Zelle zurück. Danach `npm run check:readme-delta -- --bc budgeting --delta <datei>`. Ändert sich nur der RESULT-Block, gilt das VERIFY: PASS weiter (Ausnahme in CLAUDE.md).

ITERATION_HINT: likely-fixable

## Outcome

Die Seite Reports zeigt die **Buchungen zu einem Betrag** nach Skizze Board B (PC) und D (Handy), ohne neuen Endpoint
und ohne Änderung an `src/Shared/`.

Wichtige Dateien:
- `src/Client/Components/Reports/Types.fs`: reine Logik. `DrillSubject` je Zeile (`TableRow.Subject`), `drillRow`,
  `startMonth` (neuester voller Monat), `amountIn`, `deviationText` („171,78 € über Ø 140,62 €“, „… unter Ø …“, „genau Ø“,
  gelb nur beim Ausreißer), `monthBars` (volle Monate neueste zuerst, der laufende zuletzt, Breite relativ zum größten
  Monat, negative ohne Balken), `entriesOfMonth` (Payee getrimmt wie der Server, „ohne Payee“, Vorzeichen des Reports,
  neueste zuerst), `entriesOfPage` („Ohne Kategorie“), `drillRequest` (`getCategoryMonthEntries`, für Payees mit der Id
  von „Inflow: Ready to Assign“, sonst `getLedgerEntriesPage` mit `WithoutCategory` und Monatsgrenzen), `ledgerFilters`,
  `incomeCategoryOf` (Id über `readyToAssignCategoryName` aus BBs Kategorienliste), `drillEscapeTarget`, `cellKey`,
  `cellSelector`; `noteText` endet am PC mit „Ein Klick auf einen Betrag zeigt seine Buchungen.“ (Skizze Board B).
- `src/Client/Components/Reports/State.fs`: `OpenDrill`, `ChooseDrillMonth`, `DrillLoaded` mit eigener Lade-Nummer
  `DrillLoad`, `RetryDrill`, `CloseDrill`, `DrillDismissedByEscape` (Fokus zurück auf die Zelle); ein anderer Zeitraum
  schließt die Buchungen.
- `src/Client/Components/Reports/View.fs`: Panel in der Hülle `Detail.panelWith` ab 1024 px, Sheet darunter
  (`BottomSheet.viewHeldWithOverline`), Esc über `PageKeys.OnDocument` nur bei offenem Panel und ohne offenes Menü. Der
  Aufbau der Seite bleibt mit und ohne Panel gleich, damit die Tabelle nicht neu entsteht (sonst fiel der Fokus nach
  Esc auf `body`, gefunden vom Tasten-Sweep T10).
- `src/Client/State.fs`: `ReportsMsg ShowDrillInLedger` setzt über die neue Ledger-Nachricht `PresetFilters` (`presetFilters`
  in `Components/Ledger/State.fs`, gemeinsamer Kern mit `presetQuickFilter`) alle Konten, genau die Filter und leert
  Chips und Felder, dann `NavigateTo Ledger` (neuer Verlaufseintrag, Zurück führt auf die Reports); `OpenDrillEntry` öffnet
  `#/ledger/entry/<id>`. Das Betreten der Reports lädt BBs Kategorienliste nach (`EnsureCategoriesFresh`, ohne YNAB).
- DS: `Report.fs` (`CellAction` und `Row.Open` in der Tabelle, `drillHead`, `drillAmount`, `drillEntries`, `ledgerLink`,
  `figureTiles`, `MonthLine`/`monthLines`, `monthEntriesHead`), `BottomSheet.viewHeldWithOverline` (Gruppe klein über dem
  Titel, CSS `.sheet-overline`), Tokens `FontSizes.drillAmount` (22 px), `ReportTones.bar|barRunning|barOutlier|outlierLine|selectedCell`,
  in `styles.css` `--color-report-bar` und `--color-report-bar-running` (im Kontrastwächter als Grafik ohne Text
  ausgenommen). Styleguide §5 Zeile „Report“ und `/styleguide` Abschnitt 28 zeigen die neuen Bausteine.

Tests: `src/Tests/ReportsDrillClientTests.fs` (27 Fälle: Zeile, Satz zum Ø, Monate und Balken, Kacheln und Texte,
Subjekte und Schlüssel der Zeilen, Payee-Filter, Vorzeichen, Anfragen, Filter fürs Kassenbuch, Lade-Nummer in beiden
Reihenfolgen, Monatswechsel im Sheet, Schließen, Fehler und Erneut laden, Esc mit und ohne Menü, und durch das
Root-`update` das Kassenbuch mit ersetzten Filtern und Chips, Suchfeld, neu ladender Liste und `NavigateTo`);
`ReportsClientTests.fs` (Satz unter dem Kopf); `LedgerKeyboardTests.fs` (Reports als Nutzer von `PageKeys.OnDocument`);
`scripts/reports.test.mjs` `[flow:report-buchungen]` (neue Zeile in `FLOWS`: Klick, Panel mit sechs Buchungen und
Rahmen, Zelle wechseln, „Im Kassenbuch zeigen“ lädt die Liste mit Kategorie, allen Konten und Monatsersten, Zurück auf
die Reports); Fixture `scripts/report-fixture.mjs` mit `getCategoryMonthEntries` und einer Kategorienliste mit
„Inflow: Ready to Assign“.

Gate: `./verify.sh` VERIFY: PASS (Log `/private/tmp/claude-501/s/315239858202/scratchpad/rp097-verify3.log`). `npm run test:sweeps` 56 grün, 0 rot (Log
`/private/tmp/claude-501/s/315239858202/scratchpad/rp097-sweeps5.log`), mit 15-Minuten-Wächter gestartet.

Layout-Sweep: neuer Zustand `reports-buchungen` (PC 1440: Panel neben der Tabelle mit markierter Zelle; Handy 412: Sheet
der Zeile „Lebensmittel“ mit Kacheln, Balken und Buchungen, eine mit langem Payee). Dafür fiel kein Zustand weg: `reports`
misst Popover und Tabelle, Panel und Sheet der Seite zeigte kein Zustand; `MAX_LAYOUT_STATES` von 62 auf 63 (Kommentar
in `scripts/gate-scope.mjs`). Invariante 6 misst seitdem nur den sichtbaren Teil eines festen Kopfs (abgeschnitten von
Behältern mit `overflow`): die Spaltenköpfe der seitlich scrollenden Tabelle rechts außerhalb ihrer Karte lagen sonst
„unter“ dem Panel. Gegenbeweis in `scripts/layout-invariants.test.mjs`: reicht die Karte 300 px unter das Panel, meldet
Invariante 6 die Überlappung. Der Zustand klickt am PC mit `page.mouse.click` auf die Mitte der Zelle: Playwrights
`click()` rollte die Karte vorher senkrecht ans Ende (ein Mausklick an derselben Stelle rollt nichts, nachgestellt mit
`/private/tmp/claude-501/s/315239858202/scratchpad/rp097-shots/dbg.mjs`), dann gleiten die festen Zeilenköpfe unter die feste Ecke, was Invariante 6 zählt.
Tasten-Sweep: neuer Eintrag „Reports: Buchungen“ in `POPOVERS` (T10, bei 1024 und 1440 px, mit der Tastatur und nach
einem Klick in den Kopf des Panels): Auslöser mit Tab erreichbar, Esc schließt, Fokus danach auf der Zelle. Er war im
ersten Lauf rot („nach Esc steht der Fokus nicht auf dem Auslöser, sondern auf BODY“, Log `/private/tmp/claude-501/s/315239858202/scratchpad/rp097-sweeps.log`), weil
die Tabelle beim Schließen neu entstand; seit dem festen Aufbau grün. Ebenso behoben: der Knopf einer Zelle füllte nur
19,5 der 34 px, jetzt 33 px.

Der Lauf `npm run test:sweeps -- --test-name-pattern …` hing (vom Conductor nach 19 min beendet). Ursache nicht belegt;
derselbe Hänger trat schon bei budgeting-jjy6p mit `--test-name-pattern` über `run-guards` auf. Ohne Muster liefen die
Sweeps dreimal in rund 200 s durch (Logs `rp097-sweeps3.log` bis `rp097-sweeps5.log`); Läufe nur noch mit äußerem Wächter.

Skizzenvergleich (Zahlen der Skizze über `scripts/report-fixture.mjs`, Skript `/private/tmp/claude-501/s/315239858202/scratchpad/rp097-shots/shoot.mjs`):
`/private/tmp/claude-501/s/315239858202/scratchpad/rp097-shots/pc-1440-panel.png` neben Board B (`PC-Drilldown.png`), `/private/tmp/claude-501/s/315239858202/scratchpad/rp097-shots/pc-1024-panel.png`,
`/private/tmp/claude-501/s/315239858202/scratchpad/rp097-shots/handy-412-sheet.png` neben Board D (`Handy-Detail.png`). Kopf, Betrag, Satz zum Ø in Gelb, Buchungsraster,
Link, Rahmen der Zelle, Kacheln, Balken (gelb, blau, laufender dunkel), gelbe Zeile, „November · 6 Buchungen“ mit „171,78 €
über Ø“ stimmen. Abweichungen:
- Die in der Task genannte: Buchungen neueste zuerst.
- Panelbreite aus der gemeinsamen Hülle `Detail.panelWith` (30 % des Fensters, 380 bis 520 px, Styleguide §7.6 „dieselbe
  Hülle auf jeder Seite“) statt fest 380 px; das Panel beginnt unter dem Seitenkopf (§7.6, Abweichung (c) G12), Kopf und
  Satz stehen über die volle Breite.
- Der gedämpfte Satz unten im Panel der Skizze („Die Tabelle bleibt daneben stehen. Eine Buchung antippen öffnet sie im
  Kassenbuch.“) ist als Erklärung der Skizze gelesen und fehlt.
- Sheet-Kopf aus dem gemeinsamen `BottomSheet` (Titel 17 px statt 20 px, Rand 20 px statt 16 px, Fläche `bg-elevated`);
  die Gruppe steht wie in der Skizze klein über dem Titel (neue Variante `viewHeldWithOverline`).
- Monatszeilen und Buchungen im Sheet 48 px statt 40 und 44 px (Trefferfläche §4, Sweep-Invariante 2).
- Ein Split-Anteil trägt kein Abzeichen (die Skizze zeigt keins); der Betrag ist nur der Anteil.

Entscheidungen, die Skizze und Task offen ließen (für die Prüfliste, Punkt (b)):
- Zwischen 768 und 1023 px (breite Tabelle, kein Platz fürs Panel, §7.6) öffnet ein Klick auf einen Monatsbetrag das
  Sheet mit genau diesem Monat statt des neuesten vollen.
- Der gewählte Monat im Sheet steht halbfett in `text-primary`; die Skizze zeigt die Wahl nur über die gelbe Zeile des
  Ausreißers.
- Gleich dem Ø heißt der Satz „genau Ø 140,62 €“; ohne Buchung im Monat „Keine Buchungen in diesem Monat“; der Weg im
  Sheet heißt beim Laden und ohne Buchung „Im Kassenbuch zeigen →“.
- Kopf bei „Ohne Kategorie“: „Ausgaben · <Monat Jahr>“, bei Einnahmen „Einnahmen · …“ wie in der Task.
- Ein Payee, solange die Kategorienliste fehlt: das Panel zeigt „Die Kategorie „Inflow: Ready to Assign“ ist nicht
  bekannt.“ und keinen Weg ins Kassenbuch.

Iteration 2 (Verifier-FAIL nur im README_DELTA): geändert ist nur der RESULT-Block. Der Body „Buchungen zu einem Betrag“
sagt jetzt, dass unter 768 px ein Tipp auf die Zeile das Sheet mit dem neuesten vollen Monat öffnet, von 768 bis 1023 px
ein Klick auf einen Monatsbetrag das Sheet mit diesem Monat, und dass nur Esc den Fokus an die Zelle zurückgibt (×
nicht). Kein Pfad im Worktree geändert, `npm run check:readme-delta` Exit 0.

Kann-Sammlung budgeting (Zeilen, keine eigenen Tickets):
- Bei 1024 px kann die gewählte Zelle nach dem Öffnen rechts außerhalb der schmaleren Karte liegen; sie ins Bild rollen.
- Invariante 6 zählt feste Zeilenköpfe, die bei senkrecht gerollter Karte des Reports unter die feste Ecke gleiten
  (gewollte Stapelung); der Sweep rollt die Karte heute nicht, Playwrights `click()` tat es.
- Ursache des Hängers von `test:sweeps` mit `--test-name-pattern` klären (budgeting-jjy6p und budgeting-rp097).