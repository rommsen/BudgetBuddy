---
id: budgeting-rp097
title: Report „Einnahmen und Ausgaben“ zeigt die Buchungen zu einem Betrag, am PC im Panel rechts, am Handy im Sheet einer Kategorie mit Balken je Monat
status: doing
type: feature
context: budgeting
created: 2026-12-10
completed:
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
