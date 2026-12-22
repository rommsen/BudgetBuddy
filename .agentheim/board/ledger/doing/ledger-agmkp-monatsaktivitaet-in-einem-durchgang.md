---
id: ledger-agmkp
title: "Budget lädt schneller: Monatsaktivität je Kategorie in einem Durchgang statt je Kategorie über alle Buchungen"
status: doing
type: refactor
context: ledger
created: 2026-12-22
completed:
depends_on: []
blocks: []
tags: [budget, ladezeit]
related_adrs: [0083]
related_research: []
prior_art: []
---

## Why
Das Budget braucht auf dem Server im Median 864 ms, 561 ms davon stecken in der Aktivität je Kategorie
(budgeting-c0kty, Ladezeit ausgewertet). `getMonthlyActivityByCategory` (`src/Server/Ledger/QueryHandlers.fs`) geht für
jede Kategorie erneut durch alle Buchungen, bei der Kette ab dem Anker über die ganze Historie.

## What
Die Anteile aller Kategorien in einem Durchgang über die Buchungen summieren. Ergebnis und Signatur bleiben gleich,
alle Aufrufer (Budget, Targets prüfen, Report, Befehle) profitieren ohne Änderung.

## Acceptance criteria
- [ ] `getMonthlyActivityByCategory` geht je Aufruf einmal durch die geladenen Buchungen, unabhängig von der Zahl der
      Kategorien.
- [ ] Gleiches Ergebnis wie `monthlyActivity` je Kategorie, als Test: Split mit zwei Zeilen derselben Kategorie,
      Übertrags-Zeile, Erstattung, Kategorie ohne Buchung (fehlt in der Map), nicht angefragte Kategorie (fehlt).
- [ ] Die Währung der Beträge bleibt wie heute.
- [ ] Messung mit rund 14.000 Buchungen und 167 Kategorien vorher und nachher im OUTCOME.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Benchmark in budgeting-c0kty: Rechnen je Kategorie 383 ms, ein Durchgang 4 ms, 4178 gleiche Werte.
- Nach dem Deploy im Log prüfen: Median von `kb_aktivitaet_ms` bei `getBudgetMonth` unter 250 ms (heute 561 ms). Der
  Rest ist das Laden der Buchungen. Reicht das nicht, ist das Readmodel für die Summen bis zum Anker der nächste Schritt.
