---
id: budgeting-baw01
title: Leiste Monatserster bietet bei Minus „Ausgleichen“ statt ✓
status: backlog
type: bug
context: budgeting
created: 2026-12-05
completed:
depends_on: []
blocks: []
tags: [captured]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Ist Zu verteilen negativ, zeigt Feld 4 „verteilen“ der Leiste Monatserster ein ✓, als wäre nichts zu tun
(budgeting-m3x7f, `monthStartFields` in `src/Client/Components/Budget/MonthStart.fs`). Roman (Prüfliste
f30-monatserster, 2026-12-05): „Ausgleichen“.

## What
Bei negativem Zu verteilen bietet Feld 4 „Ausgleichen“ an. Es öffnet dasselbe Sheet „Minus ausgleichen“ wie der
Knopf im Budget-Kopf (budgeting-q8m4z).

## Acceptance criteria
- [ ] To be defined during refinement.

## Notes
Captured via `quick-capture` on 2026-12-05 — raw, unrefined. Needs a `modeling` refine pass before it can be
promoted.
