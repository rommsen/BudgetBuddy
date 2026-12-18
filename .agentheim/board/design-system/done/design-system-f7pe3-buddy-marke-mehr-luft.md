---
id: design-system-f7pe3
title: Buddy-Marke ohne Akzentrand
status: done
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

## Outcome

Die Kachel der Marke hat keinen Rand mehr. Der Akzent steht als Marke nur noch im Schriftzug „Buddy“ (ADR 0087,
Nachtrag 2026-12-18).

Code
- `src/Client/DesignSystem/Navigation.fs`: `brandMark` ohne `border` und ohne `Borders.accent`, gilt für alle drei
  Größen. Grund (`Backgrounds.void'`), Radius (`BrandMark.radius`), Größe und Bild unverändert. Doc-Kommentar nennt
  jetzt „ohne Rand“ und den Nachtrag 2026-12-18.

Doku
- `standards/frontend/styleguide.md`: Farbtabelle Zeile **Akzent** nennt als Marke nur „Schriftzug „Buddy““; die Regel
  zur Marke nennt nur den Schriftzug und hat den Zusatz „Das Zeichen der Marke (`brandMark`) hat keinen Rand (Roman,
  2026-12-18, ADR 0087).“; Inventar **Navigation** beschreibt `brandMark` „ohne Rand, mit Radius“.
  `grep -n "Rand des Logos" standards/frontend/styleguide.md` ohne Treffer, geprüft mit `git diff --word-diff`.
- `standards/frontend/brand/README.md`: die Regel „als Kachel auf `#08081a` mit Akzentrand“ hieß sonst falsch, jetzt
  „ohne Rand“. Diese Datei nennt die Task nicht ausdrücklich; sie beschreibt aber dieselbe Kachel und wäre sonst veraltet.
- Favicon, App-Symbol und Splash nicht angefasst.

Messung (Playwright, `getComputedStyle` an der Kachel `span[aria-hidden]` mit `img[src="/brand/buddy-kopf-64.png"]`,
Vite aus dem Worktree, 1440 × 900, Pixeldichte 2; API für `#/` abgebrochen, die Seitenleiste steht trotzdem)
- Vorher, `/styleguide` (Vorschau der Seitenleiste 30 px, Zeile „Zeichen der Marke“ 24, 30, 64 px, zweite
  Seitenleisten-Vorschau 30 px) und `#/` Seitenleiste 1440 px (30 px): jeweils `border-width` 1px an allen Seiten,
  Randfarbe rgb(40, 214, 223), Radius 8px, Grund rgb(8, 8, 26).
- Nachher, dieselben fünf Kacheln auf `/styleguide` und die Kachel der Seitenleiste bei 1440 px: `border-width`
  0px an allen Seiten, Größen 24, 30, 64 und 30 px unverändert, Radius 8px, Grund rgb(8, 8, 26).
- Folge von `box-sizing: border-box`: Das Bild füllt jetzt die volle Kachel (30 statt 28 px in der Seitenleiste).
  Der Kopf steht damit wie im Bild auf 94 % der Kante, ohne Rand gerechnet.
- Screenshots: /private/tmp/claude-501/s/480032059240/scratchpad/f7pe3/vorher-app-1440-marke.png,
  /private/tmp/claude-501/s/480032059240/scratchpad/f7pe3/nachher-app-1440-marke.png,
  /private/tmp/claude-501/s/480032059240/scratchpad/f7pe3/vorher-styleguide.png,
  /private/tmp/claude-501/s/480032059240/scratchpad/f7pe3/nachher-styleguide.png. In der Seitenleiste fällt die
  Kante der Kachel nahezu weg, nur der Kopf steht (laut Task gewollt).

Prüfung
- `./verify.sh` aus dem Worktree: `VERIFY: PASS` (dotnet 7738 grün, node 542 grün).
- `npm run test:sweeps`: 63 Tests, 63 grün, Exit 0.
- `npm run check:readme-delta -- --bc design-system --delta <delta>`: Exit 0, „Ganz nachlesen: keine Einträge“.
- Offen für Roman [human-eye]: Luft der Ohren und Ruhe der Kachel in der Seitenleiste am PC ab 1024 px.
