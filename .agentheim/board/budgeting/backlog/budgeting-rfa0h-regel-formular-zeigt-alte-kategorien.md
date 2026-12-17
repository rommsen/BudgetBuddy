---
id: budgeting-rfa0h
title: "Regel-Formular zeigt alte Kategorien bis zum Neuladen der App"
status: backlog
type: bug
context: budgeting
created: 2026-12-17
completed:
depends_on: []
blocks: []
tags: [captured, bestandsreview]
related_adrs: []
related_research: []
prior_art: []
---

## Why
G3 aus dem Bestandsreview budgeting vom 2026-12-17 (`.agentheim/knowledge/reviews/2026-12-17-budgeting.md`), höchste Schwere mittel. Von Roman zur Task gewählt.
Stört im Alltag: Eine neu angelegte oder umbenannte Kategorie fehlt im Regel-Formular.

## What
- src/Client/State.fs:577 (dazu 984-985; Overview/State.fs:289) | .claude/rules/elmish-state.md „RouteChanged Data-Loading“ | mittel | Die Kategorien der Regeln nach einer Änderung unter „Kategorien verwalten“ als veraltet markieren oder beim Betreten still neu lesen.
  Geladen wird einmal je App-Sitzung. Eine neu angelegte oder umbenannte Kategorie fehlt im Regel-Formular bis zum Neuladen der App. Gleiche Ursache bei der Reihenfolge im Sheet „Angepinnt“.

## Acceptance criteria
- [ ] To be defined during refinement.

## Notes
Captured via `quick-capture` on 2026-12-17, raw, unrefined. Needs a `modeling` refine pass before it can be promoted.
Bugfix nur mit Regressionstest, der vor dem Fix rot ist (Test-Doktrin).
