---
id: ledger-t0na2
title: "Konten in Übersicht und Kontowahl am Handy: Summe passt nicht zur Liste, Hinweise fehlen"
status: backlog
type: bug
context: ledger
created: 2026-12-22
completed:
depends_on: []
blocks: []
tags: [captured]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Gruppe G4 aus dem Bestandsreview ledger vom 2026-12-22, von Roman zur Task gewählt.

## What
Bericht: `.agentheim/knowledge/reviews/2026-12-22-ledger.md`, Gruppe G4.

- src/Client/Components/Overview/View.fs:246 | standards/frontend/styleguide.md §7.14, ledger-README „Kontowahl in Gruppen“ | mittel | Den Block „Konten“ aus `buildAccountGroups` bauen, „Budget“ und „Vermögen“ mit eigener Summe.
  Der Kopf nennt die Summe der Konten im Budget, darunter stehen alle Konten samt Depot.
- src/Client/Components/Ledger/View.fs:3838 (auch Overview/View.fs:233) | standards/frontend/styleguide.md §7.15 | mittel | „weicht ab“, „neues Papier“ und „nicht zugeordnet“ auch am Handy an der Kontozeile zeigen.
  Unter 1024 px fehlt jeder Hinweis. Ob das gewollt ist, entscheidet Roman.

Beim Verfeinern zu klären: Sollen „weicht ab“, „neues Papier“ und „nicht zugeordnet“ am Handy an der Kontozeile stehen (Entscheidung Roman)?

## Acceptance criteria
- [ ] To be defined during refinement.

## Notes
Captured via `quick-capture` on 2026-12-22, raw, unrefined. Needs a `modeling` refine pass before it can be promoted. Die Task ist bewusst groß, kleiner geschnitten wird beim Verfeinern.
