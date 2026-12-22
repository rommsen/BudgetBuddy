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

**Ort (Entscheidung Roman 2026-12-22):** zweiter Report unter „Reports“. Kein neuer Ort der Navigation. ADR 0115 Punkt 2 sieht für den zweiten Report eine Übersicht mit Kacheln vor; die Skizze nimmt zwei Tabs, dafür bekommt ADR 0115 mit dieser Task einen Nachtrag.

**Skizze (2026-12-22, wartet auf Freigabe):** `design/skizzen/ledger-xk67j/`
- `vermoegen.html`: zwölf Monate, heute gewählt, Depot ab Juli dabei
- `vermoegen-monat.html`: ein Monat vor dem ersten Depotbestand gewählt
- `vermoegen-anfang.html`: erster Depotbestand im laufenden Monat (Zustand direkt nach dem Bau)
- `vermoegen-alles.html`: Zeitraum über 24 Monate, Balken je Jahresende
- `einnahmen-und-ausgaben.html`: der bestehende Report mit Titel „Reports“ und Tabs, sonst unverändert

Regeln, die die Skizze zeigt:
- Ein Balken je Monatsende, gestapelt: im Budget unten, außerhalb darüber. Der laufende Monat zeigt den Stand von heute. Ein Klick auf einen Balken setzt Summe, Kacheln und Konten auf diesen Monat, „Heute zeigen“ geht zurück.
- Verglichen werden nur Summen mit denselben Konten. Beginnt das Depot innerhalb des Zeitraums, trägt die Gesamtsumme keinen Vergleich, jede Kachel vergleicht mit ihrem eigenen ersten Monatsende.
- Der Beginn der Depotbestände steht als Linie mit Text im Diagramm. Davor steht beim Depot „–“ und „noch kein Bestand“, nie 0,00 €.
- Über 24 Monate steht ein Balken je Jahresende.

**Offen bis zur Freigabe:**
1. Wert eines Depots: letzter Kurs aus dem Depotbestand (Skizze) oder gebuchter Stand wie in der Seitenleiste.
2. Balken je Jahresende über 24 Monate.
3. Neue Tokens `--color-wealth-budget` (#4a63b5) und `--color-wealth-outside` (#a98be0), neue Bausteine `Stats.stackedMonthBars` und `Report.legendTile`.

## Acceptance criteria
- [ ] Skizze je Ansicht unter `design/skizzen/ledger-xk67j/` (Handy 412 px und PC), von Roman freigegeben. [human-eye]
- [ ] `npm run skizze:vergleich -- ledger-xk67j` endet mit Exit 0, Abweichungen nur die genannten.
- [ ] Jedes sichtbare Element der freigegebenen Skizze steht als Kriterium in dieser Task (beim Verfeinern nach der Freigabe nachgetragen).
- [ ] Lesesicht ohne N+1, die Rechnung als reine Funktion getestet.
- [ ] Monate vor dem ersten Depotbestand zeigen keinen Depotwert und sind gekennzeichnet.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Grundlage: ADR 0117 (Depots als Wertpapierkonten), Spike `ledger-d3p7v`. Keine echten Bestände, ISINs, Depotnummern oder Beträge in Code, Tests, Fixtures oder Doku (Repo öffentlich).

Beim Verfeinern nach der Freigabe noch zu klären, die Skizze zeigt es nicht: Laden, Fehler und leerer Zustand; geschlossene Konten mit Stand in früheren Monaten; eine negative Summe im Budget; ein Monat ohne Abruf (kein Bestand trotz früherem Bestand); Tasten im Diagramm (§7.8); wohin ein Klick auf eine Kontozeile führt (Vorschlag: das Konto im Kassenbuch).

`getAccountBalancesAtMonthEnds` rechnet Salden je Monatsende, zählt aber nur Konten im Budget und liefert nur die Summe (heute ohne Aufrufer in der Produktion).
