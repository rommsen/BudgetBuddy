---
id: ledger-agmkp
title: "Budget lädt schneller: Monatsaktivität je Kategorie in einem Durchgang statt je Kategorie über alle Buchungen"
status: done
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

## Outcome

`getMonthlyActivityByCategory` summiert die Anteile aller angefragten Kategorien in einem Durchgang über die geladenen
Buchungen. Name, Signatur und Ergebnis sind gleich geblieben, die Aufrufer sind unverändert.

- `src/Server/Ledger/QueryHandlers.fs`: Die neue reine Funktion `monthlyActivityByCategory` nimmt je Buchung nur deren
  eigene Kategorien (`shareCategoryIds`: Zeilen des Splits, sonst die Kategorie der Buchung). Wie groß ein Anteil ist, sagt
  weiter allein `categoryShare` (über `monthlyShare`). Die Summe je Monat samt Währung aus dem ersten Anteil steht in
  `sumByMonth`, das auch `monthlyActivity` benutzt.
- `src/Tests/CategoryMonthEntriesTests.fs`, Liste „Aktivität je Monat für mehrere Kategorien“, 3 Tests ohne Datenbank:
  Vergleich mit `monthlyActivity` je Kategorie, feste Beträge, doppelt angefragte Kategorie. Die Testdaten enthalten einen
  Split mit zwei Zeilen derselben Kategorie, Übertrags-Zeile, Zeile ohne Kategorie, Erstattung, Kategorie ohne Buchung,
  nicht angefragte Kategorie, zwei Währungen in einem Monat und einen Monat mit Summe 0.
  Gegen einen leeren Stub waren die ersten beiden rot. Der dritte war dort noch grün (leer gleich leer) und vergleicht
  seitdem mit festen Beträgen; mit dieser Fassung lief er nur gegen den fertigen Code.
- `.claude/rules/partielle-zugriffe.md`: Das Beispiel für `List.head` nach `List.groupBy` nennt jetzt `sumByMonth`, weil der
  Zugriff dorthin gewandert ist.

**Messung** (14.000 erfundene Buchungen, jede zwölfte ein Split mit drei Zeilen, 167 Kategorien, 96 Monate, In-Memory-SQLite,
Debug-Build, 15 Läufe je Zeile; alle 10.222 Monatswerte vorher und nachher gleich):

| | Median | min | max |
|---|---|---|---|
| Rechnen vorher (je Kategorie) | 245 ms | 128 ms | 960 ms |
| Rechnen nachher (ein Durchgang) | 30 ms | 18 ms | 63 ms |
| Laden der Buchungen | 214 ms | 104 ms | 372 ms |
| Ganzer Aufruf vorher | 967 ms | 608 ms | 1604 ms |
| Ganzer Aufruf nachher | 196 ms | 137 ms | 425 ms |

Die Werte streuen stark (min und max), die Verhältnisse sind grob zu lesen. „Ganzer Aufruf vorher“ ist nachgestellt: Laden
plus die alte Schleife über `monthlyActivity`, ohne das Lesen der Konten für die Budget-Grenze. Skript:
`/private/tmp/claude-501/s/490747829789/scratchpad/bench.fsx`.
Nach der Änderung besteht der Aufruf überwiegend aus dem Laden. Ob `kb_aktivitaet_ms` in der Produktion unter 250 ms liegt,
zeigt erst das Log nach dem Deploy.

**Gate:** `./verify.sh` endet mit `VERIFY: PASS` (dotnet 6900 grün, node 467 grün, 4 Integrationstests hinter `.env`
übersprungen, Browser-Tests außer `[fable]` nach Umfang übersprungen). Protokoll:
`/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-agmkp.gate.log`. Seitdem ist keine Datei geändert.

**READMEs:** kein Delta für ledger und budgeting. Die Stellen zu `getMonthlyActivityByCategory` beschreiben Ergebnis und
Zahl der Abfragen, beides ist unverändert.
