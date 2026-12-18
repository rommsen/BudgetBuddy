---
id: ledger-r1w23
title: "Budget-Achse am Konto (im Budget oder außerhalb) und Kontoart Wertpapierkonto ohne „mit Budget-Geld“"
status: backlog
type: feature
context: ledger
created: 2026-12-18
completed:
depends_on: []
blocks: []
tags: [kassenbuch, konto, budget-achse, backend]
related_adrs: [0117, 0016]
related_research: [depots-neben-budget-2026-12-18, consors-depot-und-kursquellen-2026-12-18]
prior_art: [ledger-d3p7v]
---

## Why
Das Konto „Direkt-Depot“ liegt außerhalb des Budgets. Heute ist `OnBudget = true` fest verdrahtet (ADR 0117 Punkt 1).

## What
Feld „im Budget“ am Konto (Zustand); alle bestehenden Konten bleiben im Budget. Die Kontoart heißt `SecuritiesAccount` ohne „mit Budget-Geld“. Lesesichten tragen die Achse.

## Acceptance criteria
- [ ] Die Migration setzt alle bestehenden Konten auf „im Budget“.
- [ ] Kontostände und Bankvergleich sind unverändert (Regressionstest).
- [ ] Ein Konto außerhalb des Budgets erscheint in `getMonthlyActivityByCategory` nicht.
- [ ] Fixtures in `scripts/*.test.mjs` im selben Schritt mitgezogen, falls ein Record aus `src/Shared/` ein Pflichtfeld bekommt.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Grundlage: ADR 0117 (Depots als Wertpapierkonten), Spike `ledger-d3p7v`. Keine echten Bestände, ISINs, Depotnummern oder Beträge in Code, Tests, Fixtures oder Doku (Repo öffentlich).
