---
id: ledger-k4v9p
title: "Salden je Monatsende (Kontrollsumme) ohne Konten außerhalb des Budgets"
status: done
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
## Outcome

`Ledger.QueryHandlers.getAccountBalancesAtMonthEnds` zählt nur Buchungen auf Konten im Budget (ADR 0117 Punkt 1). Ein Konto außerhalb des Budgets fehlt in der Summe je Monatsende, ein Konto ohne Zeile in `ledger_accounts` zählt wie eines im Budget, wie bei `getMonthlyActivityByCategory`.

- `src/Server/Ledger/QueryHandlers.fs`: neue reine Hilfsfunktion `outsideBudgetAccountIds`, die `inBudgetEntries` und `getAccountBalancesAtMonthEndsWith` gemeinsam nutzen. `getAccountBalancesAtMonthEndsWith` nimmt jetzt zusätzlich `loadAccounts` und filtert die geladenen Beträge nach Konto; der Live-Anschluss `getAccountBalancesAtMonthEnds` gibt `Ledger.Persistence.loadAccounts` mit. Die Signatur von `getAccountBalancesAtMonthEnds` bleibt gleich, `Api.liveLedgerInputPort` und sein Strukturwächter sind unverändert.
- `src/Server/Ledger/Persistence.fs`: `loadDatedAmountsUntil` liefert je Buchung zusätzlich das Konto (`LedgerAccountId * DateTime * Money`), weiterhin eine SQL-Abfrage. Einziger Aufrufer ist `getAccountBalancesAtMonthEnds`.
- Test (In-Memory-SQLite) in `src/Tests/LedgerBudgetAxisTests.fs`: „ein Konto außerhalb fehlt im Saldo je Monatsende, im Budget und ohne Zeile zählen weiter“ (-30 im Budget, -500 außerhalb, -4 ohne Zeile, März 2062 minus Februar 2062 = -34). Vor dem Fix rot mit -534, danach grün. Deckt Kriterium 1 und 2; der bestehende Test aus ledger-w3n8d in `LedgerMonthSumsTests.fs` (Konten ohne Zeile) bleibt grün. Die beiden `*With`-Tests in `src/Tests/LedgerMonthSumsTests.fs` sind auf die neue Signatur nachgezogen.
- Kriterium 3: gebaut vor ledger-zjh7n (Depot einrichten), das noch nicht gebaut ist.
- `./verify.sh`: `VERIFY: PASS` (dotnet 7749 grün, node 465 grün).
- README-Delta mit `npm run check:readme-delta -- --bc ledger --delta <datei>` geprüft, Exit 0, „Ganz nachlesen: keine Einträge“.

Hinweis für den Conductor (außerhalb des ledger-BC, nicht von mir geändert): Die budgeting-README nennt in „Kontrollsumme“ noch „Salden aller Konten bis Monatsende“. Das stimmt, solange es kein Konto außerhalb gibt, sollte aber mit budgeting-wbvzn (Übertrag über die Budget-Grenze) oder spätestens mit ledger-zjh7n „Salden der Konten im Budget“ heißen. ADR 0107, Nachtrag 2026-12-04 Punkt 2 („Kommt je ein Tracking-Konto dazu, braucht das Kassenbuch die Eigenschaft dann“) ist hiermit für die Kontrollsumme umgesetzt; ein Verweis dort auf ADR 0117 Punkt 1 und ledger-k4v9p wäre sinnvoll.

Integration (Conductor, 2026-12-19): budgeting-wbvzn kam vorher auf `main` und hat den Bullet **Konto** der ledger-README umgeschrieben. Das Delta passte deshalb nicht mehr (Gate Exit 1, Prüfung 1). Die Ergänzung „nicht in den Saldo zum Monatsende (`getAccountBalancesAtMonthEnds`, ledger-k4v9p)“ steht jetzt von Hand im neuen Text, danach Gate Exit 0. Der Satz über die Aufrufer ist am Code geprüft: einziger Aufrufer bleibt die Kontrollsumme des Ketten-Rücktests über `Api.liveLedgerInputPort`. Hinweis des Workers umgesetzt: In der budgeting-README rechnet „Kontrollsumme“ jetzt mit den Salden der Konten im Budget, und ADR 0107 hat einen Nachtrag vom 2026-12-19. `./verify.sh` lief auf `main` über den gemeinsamen Stand von budgeting-wbvzn und ledger-k4v9p.
