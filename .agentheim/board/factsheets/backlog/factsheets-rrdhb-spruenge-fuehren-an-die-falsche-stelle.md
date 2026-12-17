---
id: factsheets-rrdhb
title: "Sprünge zwischen Steckbrief, Budget und Kassenbuch führen an die falsche Stelle"
status: backlog
type: bug
context: factsheets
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
G3 aus dem Bestandsreview factsheets vom 2026-12-17 (`.agentheim/knowledge/reviews/2026-12-17-factsheets.md`), höchste Schwere hoch. Von Roman zur Task gewählt.
Stört im Alltag: Der Zurück-Knopf führt auf eine andere Seite, als er nennt.

## What
- src/Client/State.fs:703 und 1221 (Auslöser View.fs:225 und 229, State.fs:1324) | README factsheets „Sprünge zwischen Budget, Steckbriefen und Kassenbuch“ | hoch | Den Sprung an die Stelle im Verlauf binden oder Rückwege von Unterseiten als Schritt zurück ausführen.
  Steckbrief, „Buchungen der Kategorie“, Tab „Regeln“, Tab „Buchungen“: „‹ Steckbriefe“ führt zu „Regeln“. Ebenso über „Kategorien verwalten“ im Budget.
- src/Client/Components/Factsheets/Types.fs:858 (Wirkung Budget/State.fs:634-636) | README factsheets „Sprünge“ | mittel | „Kategorie im Budget ›“ nur anbieten, wenn der Monat die Kategorie zeigt, oder im Budget melden, dass sie fehlt.

## Acceptance criteria
- [ ] To be defined during refinement.

## Notes
Captured via `quick-capture` on 2026-12-17, raw, unrefined. Needs a `modeling` refine pass before it can be promoted.
Bugfix nur mit Regressionstest, der vor dem Fix rot ist (Test-Doktrin).
