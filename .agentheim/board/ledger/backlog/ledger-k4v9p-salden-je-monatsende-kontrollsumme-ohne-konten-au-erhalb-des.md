---
id: ledger-k4v9p
title: "Salden je Monatsende (Kontrollsumme) ohne Konten außerhalb des Budgets"
status: backlog
type: feature
context: ledger
created: 2026-12-18
completed:
depends_on: [ledger-r1w23]
blocks: []
tags: [kassenbuch, konto, budget-achse, backend]
related_adrs: [0117, 0107]
related_research: []
prior_art: [ledger-r1w23]
---

## Why
`Ledger.QueryHandlers.getAccountBalancesAtMonthEnds` summiert die Salden aller Konten je Monatsende („Alle Konten zählen“, ADR 0107 Nachtrag). Diese Summe ist die Kontrollsumme des Ketten-Rücktests im Budget (`Api.liveLedgerInputPort`, `BalancesAtMonthEnds`). Sobald es ein Konto außerhalb des Budgets gibt (ab ledger-zjh7n, Direkt-Depot), fließt dessen Vermögen in diese Summe. Die Kontrollsumme weicht dann vom Budget ab. ledger-r1w23 hat nur `getMonthlyActivityByCategory` auf die Budget-Achse umgestellt.

## What
`getAccountBalancesAtMonthEnds` zählt nur Buchungen auf Konten im Budget (Budget-Achse, ADR 0117 Punkt 1). Ein Konto ohne Zeile in `ledger_accounts` zählt wie eines im Budget, wie in `getMonthlyActivityByCategory`.

## Acceptance criteria
- [ ] Ein Konto außerhalb des Budgets fehlt in der Summe je Monatsende (Test gegen In-Memory-SQLite).
- [ ] Konten im Budget und Konten ohne Zeile zählen wie bisher (Regressionstest).
- [ ] Vor ledger-zjh7n oder zusammen damit gebaut, damit die Kontrollsumme nie ein Konto außerhalb mitzählt.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Gefunden in ledger-r1w23. Mit budgeting-wbvzn abstimmen: Ein Übertrag über die Budget-Grenze ändert die Summe der Budget-Konten, und die Kontrollsumme muss genau das abbilden.