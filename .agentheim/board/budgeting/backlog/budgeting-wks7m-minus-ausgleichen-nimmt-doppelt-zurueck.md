---
id: budgeting-wks7m
title: "„Minus ausgleichen“ nimmt nach einem abgebrochenen Aufruf den Betrag ein zweites Mal zurück"
status: backlog
type: bug
context: budgeting
created: 2026-12-23
completed:
depends_on: []
blocks: []
tags: [geld, budget, client]
related_adrs: [0104, 0084]
related_research: []
prior_art: []
---

## Why
Roman tippt „92,00 € zurücknehmen“, der Server schreibt, die Antwort geht verloren (Funkloch). Das Sheet zeigt einen unklaren Ausgang, die Felder stehen noch, der Knopf ist frei. Tippt er erneut, bevor der Monat neu gelesen ist, geht derselbe Betrag mit neuer Befehls-Id hinaus. Der Server rechnet relativ und nimmt noch einmal 92,00 €.

## What
„Zurücknehmen“ geht erst wieder, wenn der Monat neu gelesen ist, wie bei „decken“ (`canCover` in `Moves.fs`).
Heute prüft `submitButton` (`Components/Budget/Balance.fs`) nur `sheet.Call = BalanceIdle`, und `planAssignMany` (`src/Server/Budgeting/Domain.fs`) prüft Verfügbar bewusst nicht (ADR 0104).

## Acceptance criteria
- [ ] GIVEN der Aufruf ist abgebrochen (`CallLost`) und der Monat noch nicht neu gelesen WHEN Roman „zurücknehmen“ tippt THEN geht kein zweiter Auftrag hinaus. Regressionstest über `update`, vor dem Fix rot.
- [ ] Scheitert auch das Neu-Lesen, bleibt der Knopf gesperrt, und das Sheet sagt, dass erst neu geladen werden muss.
- [ ] Nach gelungenem Neu-Lesen ist der Knopf frei, die Kandidaten zeigen den neuen Stand.
- [ ] Dasselbe gilt für „Rückgängig“ im Sheet nach `UndoLost`, oder das Outcome belegt, warum es dort nicht nötig ist.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
Aus der Backlog-Triage vom 2026-12-23. Am Code gelesen, nicht im Browser nachgestellt. Fund aus der Kann-Sammlung budgeting-h9c3w.
