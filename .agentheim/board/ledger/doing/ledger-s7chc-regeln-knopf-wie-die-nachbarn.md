---
id: ledger-s7chc
title: "Kassenbuch: „Regeln“ im Kopf sieht aus wie die Knöpfe daneben (am PC mit Rand wie „Abrufen“, am Handy derselbe Symbolknopf)"
status: doing
type: feature
context: ledger
created: 2026-12-31
completed:
depends_on: [design-system-001-styleguide]
blocks: []
tags: [frontend, kassenbuch, kopf, regeln, design]
related_adrs: [0075, 0087]
related_research: []
prior_art: [ledger-cnaz3, ledger-gy77x, ledger-d9z3n]
---

## Why
Roman in der Prüfliste (w29-eap1c-regeln-seite, 2026-12-30): „Regeln sind kein Knopf wie die andern“. Seit categorization-eap1c (Regeln als eigene Seite) steht „Regeln“ als `Button.headTool` im Kopf des Kassenbuchs: Text und Symbol ohne Rand und Fläche, 36 px hoch. Daneben stehen „Abrufen“ und „<n> durchgehen“ als `Button.Secondary` mit Rand und Fläche, höher. Am Handy ist das Symbol 20 px groß, das von „Abrufen“ daneben 22 px. `headTool` stammt aus dem Kopf der Budget-Seite, wo alle Werkzeuge so aussehen.

## What
Im Kopf des Kassenbuchs bekommt „Regeln“ je Breite die Form von „Abrufen“ (Vorschlag von Claude, Roman hat am 2026-12-31 zugestimmt):

- **Ab 1280 px:** `Button.view` mit `Variant = Secondary`, Symbol `Icons.rules` in der Größe wie bei „Abrufen“ (`Icons.SM`) und Text „Regeln“.
- **1024 bis 1279 px:** derselbe Knopf mit Rand und Fläche, nur mit Symbol. `aria-label` und `title` sind „Regeln“. Der Text fehlt dort wie heute, weil der Kopf neben einem langen Kontonamen am engsten ist.
- **Unter 1024 px:** `PageHeader.iconButton "Regeln" Icons.rules`, wie „Abrufen“ daneben.

Unverändert bleiben: „Regeln“ ist die erste Aktion, fehlt bei einem Wertpapierkonto (`offersRules`), öffnet `#/ledger/rules` und merkt vorher den Scrollstand (`BookingsScrollRemembered`). `Button.headTool` selbst und der Kopf der Budget-Seite ändern sich nicht.

## Acceptance criteria
- [ ] Bei 1440 px haben „Regeln“ und „Abrufen“ dieselbe Höhe, denselben Rand, dieselbe Fläche, denselben Radius und dieselbe Schrift (gemessen im Browser), die Hülle mit `self-center` um „Regeln“ entfällt.
- [ ] Bei 1024 px steht „Regeln“ mit Rand und Fläche nur als Symbol, so hoch wie „Abrufen“ (gemessen, ein Knopf ohne Text wäre sonst niedriger), mit `aria-label` und `title` „Regeln“. Mit dem langen Kontonamen aus dem Zustand `kassenbuch` ragt im Kopf nichts über den Rand, und kein Knopf überdeckt die Kontozeile.
- [ ] Bei 412 px sind „Regeln“ und „Abrufen“ beide `PageHeader.iconButton`: Fläche 48 × 48 px, Symbol 22 px, gleiche Farbe.
- [ ] Auf jeder Breite ist genau ein Knopf mit dem Namen „Regeln“ sichtbar und per Tastatur erreichbar.
- [ ] Reihenfolge und Bedingung bleiben: „Regeln“ steht zuerst und fehlt bei einem Wertpapierkonto, auch solange die Art des Kontos offen ist. Die Tests in `src/Tests/LedgerPcOrderTests.fs` gelten weiter, bei neuen Namen in `LedgerHeaderAction` nachgezogen.
- [ ] „Regeln“ und dann „Zurück“ setzt den Scrollstand wie vorher, auf jeder der drei Formen. `scripts/regeln-tab.test.mjs` bleibt grün (Fokus-Test mit 412 px, Scroll-Test mit 1440 px über `data-testid="ledger-rules-button"`), ebenso der Zustand `kassenbuch` in `scripts/layout-states.mjs`, der bei 1024 px auf den sichtbaren Knopf wartet.
- [ ] Der Kopf der Budget-Seite sieht aus wie vorher: `Button.headTool` ist in Klassen und Verhalten unverändert.
- [ ] Route `/styleguide`: „Regeln“ steht nicht mehr in der Reihe der Werkzeuge (`styleguide-head-rules`) und nicht mehr in deren Text. Die neue Form ohne Text ist dort zu sehen, falls es sie bei `Secondary` noch nicht gibt.
- [ ] `standards/frontend/styleguide.md` (§7.4 und jede Stelle, die „Regeln“ als `Button.headTool` nennt) und die Kommentare in `Button.fs` und `Ledger/View.fs` sind nachgezogen.
- [ ] README ledger: „Kassenbuch unter 1024 px“ und „Kassenbuch am PC“ nennen die neue Form, als Delta. README categorization („Seite Regeln“) gegen den Diff geprüft.
- [ ] Screenshots vom Kopf des Kassenbuchs bei 412, 1024 (langer Kontoname) und 1440 px, je vorher und nachher.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`, Sweeps einmal am Endstand.

## Notes
- Vorbild im Code ist „Abrufen“: `FetchIcon` und `FetchButton` in `LedgerHeaderAction`, getrennt über `lg:hidden` und `hidden lg:inline-flex` (`src/Client/Components/Ledger/View.fs`). Möglich sind zwei `Button.view` mit `hidden lg:inline-flex xl:hidden` und `hidden xl:inline-flex`.
- Keine Skizze: Es gibt nur vorhandene Bausteine, das Vorbild steht daneben.
- `Styleguide/View.fs` und `standards/frontend/styleguide.md` ändert auch budgeting-xzcnk (überzogene Kategorien decken auch ins Minus). Den Worktree erst nach dessen Integration und Review anlegen.
- Nach dem Bau ein Punkt in die Prüfliste (Sichtprüfung am PC und am Handy, vorher und nachher).
- Vorher-Bilder mit erfundenen Daten: `.worktrees/.results/categorization-eap1c-shots/`.
