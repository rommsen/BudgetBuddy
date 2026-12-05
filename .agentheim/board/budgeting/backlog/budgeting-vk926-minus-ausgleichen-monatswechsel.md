---
id: budgeting-vk926
title: "Minus ausgleichen: Sheet überlebt den Monatswechsel und verliert Antworten"
status: backlog
type: bug
context: budgeting
created: 2026-12-05
completed:
depends_on: []
blocks: []
tags: [captured, review]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Bestandsreview budgeting vom 2026-12-05, Gruppe G1. Roman hat die Gruppe als Task gewählt.

## What
Alle Befunde der Gruppe in Befundform, wörtlich aus dem Bericht `.agentheim/knowledge/reviews/2026-12-05-budgeting.md`:

### G1 Minus ausgleichen: Sheet überlebt den Monatswechsel und verliert Antworten (hoch, 4 Befunde, budgeting)
Das Sheet hängt an seinem Monat, die Seite rechnet aber mit dem gezeigten Monat. Rückt der gezeigte Monat weiter oder
schließt das Sheet während eines Aufrufs, passen Rechnung, Auftrag und Rückmeldung nicht mehr zusammen.

- src/Client/Components/Budget/State.fs:504 | ADR 0104 (Ausgleichen an den Monat des Sheets), .claude/rules/elmish-state.md (Zustand nur gültig in einer Kombination) | hoch | `closesBalance` schließt das Sheet bei `SelectMonth`, aber nicht, wenn `FrameRefreshed` (State.fs:588) den gezeigten Monat weiterrückt (Seite offen über den Monatsersten). Danach rechnet `Balance.update` mit `ctx.Month` (neuer Monat), `Submit` (Balance.fs:507) schickt den Auftrag an `sheet.Month` (alter Monat): Beträge aus dem neuen Monat werden im alten zurückgenommen. Das Sheet schließen, sobald `shownMonth` nicht mehr `sheet.Month` ist, und in `Balance.input` nur arbeiten, wenn `month.Month = sheet.Month`.
- src/Client/Components/Budget/Balance.fs:527 | ADR 0098 (jede Rückmeldung hat einen festen Platz, Fehler bleiben bis zur nächsten Aktion) | mittel | `Close` und jedes `closesBalance` schließen das Sheet auch während `BalanceSending`. Die Antwort fällt in `discarded` (Balance.fs:407-415) und bringt nur `MonthStale`: Ablehnung, Abbruch oder gescheiterte Zeilen mit „Erneut senden“ erscheinen nirgends. Schließen sperren, solange `Call <> BalanceIdle`, oder die verworfene Antwort als `ShowLine` in die Leiste geben.
- src/Client/Components/Budget/State.fs:689 | standards/frontend/overview.md „Gelerntes“ (späte Antworten) | niedrig | `recentCmd` startet aus `OpenPicker`, `OpenBalance` und `BalanceFromOverview`, `RecentCounterpartsLoaded` trägt keine Generation; eine ältere Antwort kann eine neuere überschreiben. Lese-Nummer mitgeben wie `MonthStartCheckGeneration`.
- src/Client/Components/Budget/Moves.fs:726 | .claude/rules/elmish-state.md (jede Failure wird angezeigt) | niedrig | `RecentCounterparts = Failure` wird still zu einer leeren Liste, auch im Sheet (`balanceContext`, State.fs:488). Den Ausfall als kurzen Satz zeigen oder die Ausnahme in der README festhalten.

## Acceptance criteria
- [ ] To be defined during refinement.

## Notes
Captured via `quick-capture` on 2026-12-05, raw, unrefined. Braucht einen Refine-Lauf in `modeling`, bevor sie nach todo geht.
