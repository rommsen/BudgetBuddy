---
id: ledger-tfcyr
title: "Geldmarkt-ETF und Direkt-Depot glattziehen: Einstand vom Extra-Konto übertragen, Anfangsbuchung des Direkt-Depots, erste Bewertung, danach stimmt der Bankvergleich aller drei Konten"
status: backlog
type: chore
context: ledger
created: 2026-12-18
completed:
depends_on: [ledger-zhcmq, banking-import-rrvwj, ledger-nwd34]
blocks: []
tags: [kassenbuch, depot, glattziehen, extra-konto]
related_adrs: [0117, 0016]
related_research: [depots-neben-budget-2026-12-18, consors-depot-und-kursquellen-2026-12-18]
prior_art: [ledger-d3p7v]
---

## Why
Das Kassenbuch-Konto des Extra-Kontos weicht vom Bankstand genau um den Einstand des Geldmarkt-ETF ab (Befund 2026-12-18, ADR 0117 Punkt 9).

## What
Mit Roman nach dem ersten Depotabruf: ein Übertrag vom Extra-Konto ins Konto „Geldmarkt-ETF“ in Höhe Σ Stück × Einstandskurs aus dem ersten Depotbestand, datiert auf den ersten Abruf, Memo „Einstand Geldmarkt-ETF übernommen“; Anfangsbuchung des Direkt-Depots in Höhe seines Einstands ohne Budget-Wirkung; danach die erste Bewertung. Geht der Übertrag über die vorhandene Oberfläche, ist kein Code nötig, sonst Bounce mit Grund.

## Acceptance criteria
- [ ] Der Bankvergleich des Extra-Kontos zeigt „Bank stimmt“.
- [ ] Der Bankvergleich von „Geldmarkt-ETF“ und „Direkt-Depot“ zeigt nach der ersten Bewertung „Bank stimmt“.
- [ ] „Zu verteilen“ ändert sich nur um die erste Bewertung des Geldmarkt-ETF.
- [ ] Ein Punkt (d) in der Prüfliste mit Anleitung zum Nachstellen.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Grundlage: ADR 0117 (Depots als Wertpapierkonten), Spike `ledger-d3p7v`. Keine echten Bestände, ISINs, Depotnummern oder Beträge in Code, Tests, Fixtures oder Doku (Repo öffentlich).

Anfangsbuchung des Direkt-Depots (2026-12-20): baut auf `ledger-fb961` auf, dort entfällt die Sperre für BB-eigene
Konten beim Erfassen, und ein Kriterium prüft die Buchung ohne Budget-Wirkung über „Neue Buchung“. Meldet der Worker
dort eine Lücke, steht sie als Follow-up vor dieser Task.
