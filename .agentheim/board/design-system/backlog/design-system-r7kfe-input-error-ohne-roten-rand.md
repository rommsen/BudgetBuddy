---
id: design-system-r7kfe
title: Input.Error zeigt keinen roten Feldrand, weil border-error im Tailwind-Layer gegen .input-field ohne Layer verliert
status: backlog
type: bug
context: design-system
created: 2026-11-30
completed:
depends_on: []
blocks: []
tags: [captured]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Styleguide §2 und §5: ein Fehler an einer Eingabe steht rot am Feld. Ohne roten Rand fällt ein Feldfehler nur über den Text darunter auf.

## What
In `src/Client/DesignSystem/Input.fs` (`stateToClass`, Zeile ~41) setzt der Fehlerzustand `border-error focus:border-error …`. Diese Klassen stehen im Tailwind-Layer und verlieren gegen die Regel `.input-field` ohne Layer in `src/Client/styles.css` (~874). Das ist dasselbe Problem, für das `.select-invalid` und jetzt `.input-invalid-edge` (budgeting-q8m4z) gebaut wurden. Betroffen vermutlich alle Felder mit `Input.Error`: Neue Buchung, Einstellungen, Regeln, DateField.

## Acceptance criteria
- [ ] To be defined during refinement.

## Notes
Captured via `quick-capture` on 2026-11-30 — raw, unrefined. Needs a `modeling` refine pass before it can be promoted.
Fund aus dem Review-Lauf zu budgeting-q8m4z, am Bildschirm noch nicht bestätigt. Fix vermutlich über eine Regel ohne Layer wie `.input-invalid-edge`, mit Layout-Zustand als Regressionstest.
