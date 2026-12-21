---
id: ledger-tfcyr
title: "Geldmarkt-ETF und Direkt-Depot glattziehen: Einstand vom Extra-Konto übertragen, Anfangsbuchung des Direkt-Depots, erste Bewertung, danach stimmt der Bankvergleich aller drei Konten"
status: backlog
type: chore
context: ledger
created: 2026-12-18
completed:
depends_on: [ledger-zhcmq, banking-import-rrvwj, ledger-nwd34, ledger-qj7tk]
blocks: []
tags: [kassenbuch, depot, glattziehen, extra-konto]
related_adrs: [0117, 0016]
related_research: [depots-neben-budget-2026-12-18, consors-depot-und-kursquellen-2026-12-18]
prior_art: [ledger-d3p7v]
---

## Why
Das Kassenbuch-Konto des Extra-Kontos weicht vom Bankstand genau um den Einstand des Geldmarkt-ETF ab (Befund 2026-12-18, ADR 0117 Punkt 9).

## What
Mit Roman, nachdem er die Papiere in der Depot-Ansicht eingeordnet hat (ledger-qj7tk; den Geldmarkt-ETF als „Neues Budget-Konto“, die übrigen als „Vermögen“): ein Übertrag vom Extra-Konto ins Konto „Geldmarkt-ETF“ in Höhe Σ Stück × Einstandskurs aus dem ersten Depotbestand, datiert auf den ersten Abruf, Memo „Einstand Geldmarkt-ETF übernommen“. Die Bewertungen schreibt danach der nächste Abruf von selbst (ledger-nwd34: ohne Eintrag rechnet der nächste Bestand im Monat neu). Das Direkt-Depot braucht keine Anfangsbuchung und keinen Übertrag: seine erste Bewertung bucht den ganzen Marktwert ohne Budget-Wirkung (ADR 0117 Nachtrag 2026-12-21 Punkt 4). Geht der Übertrag über die vorhandene Oberfläche, ist kein Code nötig, sonst Bounce mit Grund.

## Acceptance criteria
- [ ] Der Bankvergleich des Extra-Kontos zeigt „Bank stimmt“.
- [ ] Der Bankvergleich von „Geldmarkt-ETF“ und „Direkt-Depot“ zeigt nach der ersten Bewertung „Bank stimmt“.
- [ ] „Zu verteilen“ ändert sich nur um die erste Bewertung des Geldmarkt-ETF (die Bewertung des Direkt-Depots wirkt nicht aufs Budget).
- [ ] Ein Punkt (d) in der Prüfliste mit Anleitung zum Nachstellen.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Grundlage: ADR 0117 (Depots als Wertpapierkonten), Spike `ledger-d3p7v`. Keine echten Bestände, ISINs, Depotnummern oder Beträge in Code, Tests, Fixtures oder Doku (Repo öffentlich).

Anfangsbuchung des Direkt-Depots (2026-12-20): `ledger-fb961` lässt die Buchung ohne Ziel auf einem BB-eigenen Konto
außerhalb des Budgets zu (Handler-Test, ohne Anteil an „ohne Kategorie“), `ledger-zhcmq` bietet das Konto in der
Konto-Auswahl von „Neue Buchung“ an.

Nachtrag 2026-12-21 (Verfeinerung ledger-nwd34, Blick in eine Lesekopie der Produktion): die Abweichung des Extra-Kontos
ist genau der Einstand des Geldmarkt-ETF; die Aktienkäufe ins Direkt-Depot stehen schon als Ausgaben „Depot“ auf dem
Extra-Konto. Die Anfangsbuchung des Direkt-Depots entfällt (Roman). Alle Papiere tragen heute die Marke „neu“; sie
zählen in der Bewertung nicht, bis Roman sie einordnet, deshalb hängt diese Task an ledger-qj7tk.
