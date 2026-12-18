---
id: design-system-f7pe3
title: Buddy-Marke ohne Akzentrand
status: backlog
type: feature
context: design-system
created: 2026-12-18
completed:
depends_on: [design-system-001]
blocks: []
tags: [design-system, marke]
related_adrs: [0087]
related_research: []
prior_art: [design-system-x1abn]
---

## Why
Roman in der Prüfliste (Punkt w17-x1abn-marke, 18.12.): „ohren etwas nah am akzentrand. vllt akzentrand weg? launcher
pass“. Beim Verfeinern entschieden (Roman, 18.12.): der Akzentrand fällt weg, der Kopf bleibt auf 94 % der Kante.
Festgehalten im Nachtrag 2026-12-18 zu ADR 0087.

## What
`Navigation.brandMark` (`src/Client/DesignSystem/Navigation.fs`) zeichnet die Kachel ohne `border` und ohne
`Borders.accent`, in allen drei Größen (24, 30, 64 px). Grund (`Backgrounds.void'`), Radius (`BrandMark.radius`),
Größe und Bild bleiben. Der Akzent steht als Marke nur noch im Schriftzug „Buddy“.

Styleguide (`standards/frontend/styleguide.md`) zieht nach: Zeile **Akzent** der Farbtabelle (§2, „Rand des Logos“)
und die Regel „Die Marke (Schriftzug „Buddy“, Rand des Logos in der Navigation) steht im Akzent …“ nennen nur noch
den Schriftzug; der Eintrag **Navigation** im Komponenten-Inventar beschreibt die Kachel ohne Rand, falls er den Rand
nennt. Der Doc-Kommentar von `brandMark` („mit dem Grund der App und Akzentrand“) wird angepasst.

Nicht in dieser Task: Favicon, App-Symbol und Splash (`scripts/brand-icons.mjs`); sie hatten nie einen Rand, das
App-Symbol passt laut Roman.

## Acceptance criteria
- [ ] `brandMark` rendert in allen drei Größen ohne Rand: im Browser misst `getComputedStyle` an der Kachel
      `border-width` 0 bei 1440 px (Seitenleiste) und auf `/styleguide` (alle drei Größen). Beleg im OUTCOME.
- [ ] Größe der Kachel (24, 30, 64 px), Radius und Grund bleiben wie vor der Task (gemessen, im OUTCOME vorher und nachher).
- [ ] Styleguide: kein Satz nennt mehr den „Rand des Logos“ (`grep -n "Rand des Logos" standards/frontend/styleguide.md`
      ohne Treffer), die Regel zur Marke nennt den Schriftzug „Buddy“ als einzige dekorative Verwendung des Akzents;
      geprüft mit `git diff --word-diff -- standards/frontend/styleguide.md`.
- [ ] `npm run test:sweeps` grün, `./verify.sh` endet mit `VERIFY: PASS`.
- [ ] In der Seitenleiste am PC haben die Ohren Luft, die Kachel wirkt auf dem Grund der Seitenleiste ruhig. [human-eye]

## Notes
- Sichtbare Änderung: nach dem work-Lauf ein Punkt in der Prüfliste (PC ab 1024 px, Seitenleiste oben links).
- Steht der Grund der Kachel gleich dem Grund der Seitenleiste, verschwindet ihre Kante ganz und nur der Kopf bleibt.
  Das ist gewollt und keine Abweichung.
