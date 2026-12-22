---
id: ledger-xk67j
title: "Vermögen gesamt und Verlauf: Summe aller Konten getrennt nach im Budget und außerhalb, Verlauf je Monatsende aus Kontoständen und Depotbeständen"
status: backlog
type: feature
context: ledger
created: 2026-12-18
completed:
depends_on: [design-system-001-styleguide, ledger-nwd34]
blocks: []
tags: [vermoegen, net-worth, verlauf, frontend, skizze]
related_adrs: [0117, 0016, 0115]
related_research: [depots-neben-budget-2026-12-18, consors-depot-und-kursquellen-2026-12-18]
prior_art: [ledger-d3p7v, ledger-qj7tk, ledger-k4v9p]
---

## Why
Roman will das Vermögen auf einen Blick und seinen Verlauf über die Zeit (ADR 0117, Fahrplan „Net Worth“).

## What
Lesesicht Vermögen: Summe aller Konten, getrennt nach im Budget und außerhalb, je Konto mit Stand. Verlauf je Monatsende aus Kontoständen (Buchungen) und Depotbeständen (Schnappschüsse).

**Entscheidungen Roman 2026-12-22 (Skizze freigegeben):**
- Zweiter Report unter „Reports“ mit zwei Tabs, kein neuer Ort der Navigation (ADR 0115, Nachtrag 2026-12-22).
- Ein Depot zählt mit dem letzten Kurs aus dem Depotbestand. Die Seitenleiste zeigt weiter den gebuchten Stand, beide können bis zu einem Monat auseinanderliegen.
- Über 24 Monate steht ein Balken je Jahresende statt je Monatsende.
- Neue Tokens `--color-wealth-budget` (#4a63b5) und `--color-wealth-outside` (#a98be0), neue Bausteine `Stats.stackedMonthBars` und `Report.legendTile`.

**Skizze:** `design/skizzen/ledger-xk67j/`
- `vermoegen.html`: zwölf Monate, heute gewählt, Depot ab Juli dabei
- `vermoegen-monat.html`: ein Monat vor dem ersten Depotbestand gewählt
- `vermoegen-anfang.html`: erster Depotbestand im laufenden Monat
- `vermoegen-alles.html`: Zeitraum über 24 Monate, Balken je Jahresende
- `einnahmen-und-ausgaben.html`: der bestehende Report mit neuem Kopf, sonst unverändert

**Rechnung (rein, Stichtag und heute als Parameter):** Stand eines Kontos zu einem Stichtag (Monats- oder Jahresende, im laufenden Zeitraum heute):
- Bankkonto und Bar: Summe der Buchungen bis zum Stichtag.
- Wertpapierkonto: Summe der Positionswerte seiner Papiere aus dem jüngsten Depotbestand bis zum Stichtag, Papiere mit der Marke „neu“ eingeschlossen. Fehlt in einem Monat ein Abruf, gilt der letzte Bestand davor mit seinem Kursdatum.
- Wertpapierkonto vor seinem ersten Depotbestand: Summe der Buchungen. Ist sie 0, gilt das Konto als „noch kein Bestand“. So verschwindet kein Geld, das per Übertrag schon im Konto liegt.

## Acceptance criteria

### Server
- [ ] Ein Endpoint liefert zum Zeitraum je Stichtag Summe, „Im Budget“, „Außerhalb“ und je Konto den Stand oder „noch kein Bestand“, dazu das Kursdatum und den ersten Tag mit Depotbestand. Der Zeitraum wird in `Validation.fs` geprüft (von nicht nach bis, nicht in der Zukunft).
- [ ] Die Rechnung oben ist eine reine Funktion mit Tests: Monatsende, laufender Monat, Bestand fehlt in einem Monat, Konto vor dem ersten Bestand mit und ohne Buchungen, Papier „neu“, Kreditkarte im Minus.
- [ ] Ein Konto ohne Zeile in `ledger_accounts` zählt wie eines im Budget (README **Konto**). Ein geschlossenes Konto erscheint an den Stichtagen, an denen sein Stand nicht 0 ist, sonst nicht. Tests.
- [ ] Kein N+1: die Zahl der Abfragen hängt nicht von der Zahl der Monate oder Konten ab, höchstens von der Zahl der Depots. Test über die Persistenz.
- [ ] Bis zu 24 Monate ein Stichtag je Monat, darüber einer je Jahresende plus heute. Test an der Grenze 24 und 25.

### Kopf beider Reports
- [ ] Titel „Reports“, darunter die Tabs „Einnahmen und Ausgaben“ und „Vermögen“ (`Tabs.bar`). „Vermögen“ hat eine eigene Route (`#/reports/vermoegen`), `#/reports` öffnet weiter „Einnahmen und Ausgaben“; Neuladen und Zurück behalten den Tab. In der Navigation ist an beiden „Reports“ aktiv.
- [ ] „Einnahmen und Ausgaben“ behält unter den Tabs alles: Zeitraum, Kategorien, Gruppen aufklappen, Hinweis, Tabelle, Buchungen in Panel und Sheet.

### Seite „Vermögen“ (Elemente der Skizze)
- [ ] Zeitraum-Zeile mit ‹, Menüknopf und › wie im bestehenden Report, dieselben Optionen, eigener Zeitraum, vorbelegt „Letzte 12 Monate“. Ohne Knopf für Kategorien.
- [ ] Hinweiszeile „Stand je Monatsende, Dezember zeigt heute. Depots zum letzten Kurs des Monats.“ mit dem laufenden Monat; über 24 Monate der Satz zum Jahresende aus `vermoegen-alles.html`. Liegt der laufende Monat nicht im Zeitraum, fällt „… zeigt heute“ weg.
- [ ] Karte oben links: „Heute“ oder „Ende Mai 2026“, darunter die Summe in 28 px, darunter der Satz zum Depot („Vor Jul 2026 ohne Depot.“ oder „Ohne Depot, Bestände gibt es erst ab Jul 2026.“). Ist ein früherer Stichtag gewählt, steht daneben „Heute zeigen“.
- [ ] Beginnt das Depot nicht innerhalb des Zeitraums, steht statt des Satzes die Veränderung der Summe seit dem ersten Stichtag („+4.073,45 € seit Ende Jan“). Beginnt es darin, trägt die Summe keinen Vergleich. Ergänzung zur Skizze, die diesen Fall nicht zeigt.
- [ ] Zwei Kacheln „Im Budget“ und „Außerhalb“ mit Farbfeld, Wert und Veränderung seit dem eigenen ersten Stichtag im Zeitraum (grün, im Minus rot, 0 neutral). Ohne Bestand „–“ und „noch kein Bestand“.
- [ ] Balken je Stichtag, im Budget unten, außerhalb darüber, 2 px Abstand, Skala links ab 0 mit runden Schritten, Beschriftung darunter, laufender Monat mit „läuft“, gewählter Balken auf getönter Spalte und im Akzent. Am Handy steht bei mehr als neun Balken jeder zweite Name, der gewählte immer.
- [ ] Der Beginn der Depotbestände steht als senkrechte Linie mit „Depot ab <Monat Jahr>“, wenn er im Zeitraum liegt.
- [ ] Ein Klick auf einen Balken setzt Summe, Kacheln und Kontenliste auf diesen Stichtag, ohne neue Anfrage. Jeder Balken ist ein Knopf mit `aria-label` (Monat, Summe, im Budget, außerhalb) und `aria-current`; ←→ wechseln den Balken, Enter wählt, nur der gewählte liegt in der Tab-Folge.
- [ ] Kontenliste mit „Im Budget“ und „Außerhalb des Budgets“ samt Summe, je Konto Name und Stand, bei Wertpapierkonten der Kurszeitpunkt. Ab 1280 px rechts neben der Karte, darunter unter ihr. Ein Klick öffnet das Konto im Kassenbuch (`OpenLedgerAccount`).
- [ ] Ist eine Summe negativ, beginnt die Skala unter 0 und das Segment hängt nach unten; der Betrag steht rot. Test der reinen Funktion für die Höhen.
- [ ] Laden: Skeleton an der Stelle von Karte und Liste. Fehler: `ErrorDisplay.cardCompactWith` mit „Erneut laden“. Ohne Konten: `Card.emptyState` wie auf der Übersicht. Nicht in der Skizze, Bausteine wie im bestehenden Report.
- [ ] Tokens und Bausteine stehen im Styleguide (§2, §5) und auf `/styleguide`; §7.4 nennt den zweiten Report.

### Abschluss
- [ ] Skizze je Ansicht freigegeben (Roman, 2026-12-22). [human-eye]
- [ ] `npm run skizze:vergleich -- ledger-xk67j` endet mit Exit 0, Abweichungen nur die genannten. In `einnahmen-und-ausgaben` gilt der Vergleich für den Kopf (`reports-head`).
- [ ] READMEs ledger (Lesesicht Vermögen) und, soweit berührt, budgeting (Reports) nachgezogen.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`; danach einmal `npm run test:sweeps` (sichtbare UI-Änderung).

## Notes
- Grundlage: ADR 0117, Spike `ledger-d3p7v`. Keine echten Bestände, ISINs, Depotnummern oder Beträge in Code, Tests, Fixtures oder Doku (Repo öffentlich).
- `loadDatedAmountsUntil` liefert alle Beträge je Konto in einer Abfrage, `loadDepotSnapshots` alle Bestände eines Depots in zwei (heute nur von Tests gerufen). `getAccountBalancesAtMonthEnds` zählt nur Konten im Budget und liefert nur die Summe.
- Ein Papier, das von „neu“ in ein eigenes Konto wechselt, zählt rückwirkend dort: die Zuordnung ist Zustand ohne Historie. Die Gesamtsumme ändert das nicht.
- `MAX_LAYOUT_STATES` steht bei 66: Zustände für den Vergleich gehören in `vergleich.mjs`; braucht der Sweep einen neuen Zustand, die Zahl vorher prüfen.
