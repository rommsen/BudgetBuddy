---
id: infrastructure-wqkpe
title: Gemeinsames Messwerkzeug für den Abgleich mit einer Skizze (berechnete Stile je Breite)
status: backlog
type: chore
context: infrastructure
created: 2026-12-16
completed:
depends_on: []
blocks: []
tags: [captured, skizze, werkzeug]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Aus `learn` am 2026-12-16, nach Verifier-FAIL in Iteration 3 bei budgeting-hv4t8 und factsheets-rxszj (früher
design-system-hcexn, factsheets-pqk6h, ledger-dxxj7): Worker und Verifier messen Maße der Skizze mit eigenen
Ad-hoc-Skripten oder lesen sie aus dem F#-Code. Ungeschichtete CSS-Regeln, Inline-Stile, gleiche Flächen vor gleichem
Hintergrund und Breiten zwischen den Sweep-Breiten fallen erst im Verifier auf.

## What
Skript `scripts/skizze-vergleich.mjs`: rendert Ansichten der Skizze (.dc.html mit Props, wie `render-dc.mjs` im
Scratchpad) und dieselben BB-Zustände (`scripts/layout-states.mjs`), misst für je Task festgelegte Paare von
Selektoren die berechneten Stile (Schrift, Größe, Gewicht, Farbe, Höhe, Innenabstand, Rand, Radius, erste nicht
transparente Fläche dahinter) bei 390, 412, 768, 900, 1023, 1024, 1280, 1439, 1440 px und gibt die Unterschiede als
Liste aus. Worker und Verifier nutzen dieselbe Messung; `.claude/rules/skizze-abgleich.md` verweist darauf.

## Acceptance criteria
- [ ] To be defined during refinement.

## Notes
Captured via `quick-capture` on 2026-12-16 — raw, unrefined. Needs a `modeling` refine pass before it can be
promoted. Die Rule `.claude/rules/skizze-abgleich.md` ist im selben Schritt geschärft worden (Messen statt Lesen,
alle Breiten, Fläche samt Hintergrund).
