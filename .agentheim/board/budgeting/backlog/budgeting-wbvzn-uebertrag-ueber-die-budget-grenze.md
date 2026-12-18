---
id: budgeting-wbvzn
title: "Ein Übertrag über die Budget-Grenze wirkt im Budget: ins Konto außerhalb ist eine Ausgabe mit frei wählbarer Kategorie, zurück eine Einnahme nach „Zu verteilen“"
status: backlog
type: feature
context: budgeting
created: 2026-12-18
completed:
depends_on: [ledger-r1w23]
blocks: []
tags: [budget, uebertrag, budget-achse, backend]
related_adrs: [0117, 0016]
related_research: [depots-neben-budget-2026-12-18, consors-depot-und-kursquellen-2026-12-18]
prior_art: [ledger-d3p7v]
---

## Why
Ein Kauf vom Extra-Konto ins Direkt-Depot verlässt das Budget, ein Verkauf zurück kommt hinein (ADR 0117 Punkt 8, Roman 2026-12-18: Kategorie frei wählbar).

## What
Ein Übertrag von einem Konto im Budget auf eines außerhalb zählt als Ausgabe in der Kategorie der Buchung, frei wählbar wie bei einer Ausgabe. Ein Übertrag von außerhalb ins Budget ist eine Einnahme nach „Zu verteilen“. Ein Übertrag zwischen zwei Budget-Konten bleibt neutral.

## Acceptance criteria
- [ ] Reine Domänentests für die drei Fälle.
- [ ] Ohne Kategorie zählt der Übertrag ins Konto außerhalb als „ohne Kategorie“ und steht in „Zu tun“.
- [ ] „Zu verteilen“ und Aktivität je Monat sind gegen ein Beispiel geprüft.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Grundlage: ADR 0117 (Depots als Wertpapierkonten), Spike `ledger-d3p7v`. Keine echten Bestände, ISINs, Depotnummern oder Beträge in Code, Tests, Fixtures oder Doku (Repo öffentlich).
