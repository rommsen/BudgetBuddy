---
id: ledger-p2pgd
title: "Angefangene „Neue Buchung“ und Filter gehen beim Wechsel der Sicht still verloren"
status: backlog
type: bug
context: ledger
created: 2026-12-10
completed:
depends_on: []
blocks: []
tags: [client, kassenbuch, bestandsreview]
related_adrs: []
related_research: []
prior_art: []
---

## Why
G1 aus dem Bestandsreview ledger vom 2026-12-10 (`.agentheim/knowledge/reviews/2026-12-10-ledger.md`), höchste
Schwere mittel. Zwei Übergänge im Kassenbuch-Client verwerfen ohne Nachfrage, was Roman eingegeben oder eingestellt
hat. Als Ticket beim Backlog-Grooming 2026-12-10 (Roman).

## What
- `src/Client/Components/Ledger/State.fs:5907`: Am PC verwirft ein Klick auf eine Zeile, Enter oder eine
  Einzelauswahl eine angefangene „Neue Buchung“ (Betrag, Payee, Memo) still, nur `Saving` schützt. Bei
  `Capture.inputStarted` (`src/Client/State.fs:429`) das Detail nicht öffnen oder nachfragen.
- `src/Client/Components/Ledger/State.fs:1859`: `presetQuickFilter` lässt `IncludeDeleted` und `Sort` stehen.
  „Lena“ aus der Übersicht zeigt dann gelöschte Buchungen mit und weicht vom Zähler ab. Auf `clearAllFilters`
  (State.fs:368) aufbauen.

## Acceptance criteria
- [ ] To be defined during refinement.

## Notes
Bugfix nur mit Regressionstest, der vor dem Fix rot ist (Test-Doktrin). Beim Verfeinern klären: nachfragen oder
das Öffnen des Details sperren.
