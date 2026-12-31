---
id: ledger-s7chc
title: "Kassenbuch: „Regeln“ im Kopf sieht aus wie die Knöpfe daneben (am PC mit Rand wie „Abrufen“, am Handy derselbe Symbolknopf)"
status: done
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

## Outcome

„Regeln“ im Kopf des Kassenbuchs hat je Breite die Form von „Abrufen“ daneben. `LedgerHeaderAction` in `src/Client/Components/Ledger/View.fs` kennt dafür `RulesIcon` (unter 1024 px, `PageHeader.iconButton`), `RulesCompactButton` (1024 bis 1279 px, `Button.Secondary` nur mit Symbol, `aria-label` und `title` „Regeln“) und `RulesButton` (ab 1280 px, mit Text). Alle drei merken den Scrollstand und öffnen `#/ledger/rules` über dieselbe Funktion. Die Hülle mit `self-center` ist entfallen.

Gemessen im Browser (Zustand `kassenbuch`, erfundene Daten), „Regeln“ gegen „Abrufen“:

| Breite | vorher „Regeln“ | nachher „Regeln“ | „Abrufen“ |
|---|---|---|---|
| 1440 px | 36 px hoch, ohne Rand und Fläche, Radius 8 px, 14 px/400, Symbol 16 px | 42 px hoch, Rand 1 px rgb(106, 108, 134), Fläche rgb(26, 26, 54), Radius 16 px, 14 px/600 Inter, Symbol 20 px | gleich |
| 1024 px | 36 × 36 px, ohne Rand und Fläche | 58 × 42 px, Rand, Fläche, Radius und Symbol wie bei 1440 px | 42 px hoch, sonst gleich |
| 412 px | 48 × 48 px, Symbol 20 px, Radius 8 px | 48 × 48 px, Symbol 22 px, Radius 12 px, rgb(163, 163, 189) | gleich |

- **Höhe ohne Text:** Die Zeile der Aktionen in `PageHeader.view` streckt ihre Kinder, darum ist der Knopf bei 1024 px ohne eigenen Höhenwert so hoch wie „Abrufen“.
- **Langer Kontoname bei 1024 px:** Die Kontozeile endet bei x = 501, „Regeln“ beginnt bei x = 544, der Kopf ist 744 von 744 px breit. Nichts ragt über den Rand, kein Knopf überdeckt die Kontozeile.
- **Genau ein Knopf:** Bei 412, 900, 1024, 1279, 1280 und 1440 px ist je ein Knopf „Regeln“ sichtbar und mit Tab erreichbar. „Regeln“ und dann „Zurück“ setzt auf allen sechs Breiten den Scrollstand wie vorher.
- **Tests:** In `src/Tests/LedgerPcOrderTests.fs` sind zwei Tests auf die neuen Namen nachgezogen, beide waren rot, solange nur eine der drei Formen in der Liste stand. Der Test zur offenen Art des Kontos vergleicht jetzt die ganze Liste. Kein neuer dauerhafter Browser-Test. In `scripts/regeln-tab.test.mjs` klickt der Scroll-Test den sichtbaren Knopf, weil `ledger-rules-button` ab 1024 px zweimal im DOM steht; der Symbolknopf unter 1024 px trägt keine `data-testid`, wie der von „Abrufen“. Alle fünf Tests der Datei sind grün, der Zustand `kassenbuch` einzeln über alle seine Breiten auch. `scripts/layout-states.mjs` filterte schon auf den sichtbaren Knopf und ist unverändert.
- **Budget-Seite:** An `Button.headTool` ist nur der Kommentar geändert.
- **Styleguide:** „Regeln“ steht nicht mehr in der Reihe der Werkzeuge und in deren Text. Neu ist „Sekundär nur mit Symbol“ neben „Abrufen“ (beide 42 px). `standards/frontend/styleguide.md` ist in der Zeile Button und in §7.4 nachgezogen.
- **READMEs:** Delta für ledger („Kassenbuch unter 1024 px“, „Kassenbuch am PC“), `check:readme-delta` Exit 0, „Ganz nachlesen“ ohne Einträge. categorization („Seite Regeln“) nennt nur den Knopf „Regeln“ im Kopf, ohne Form, und stimmt weiter. design-system nennt den Knopf nicht. Keine weiteren Deltas.
- **Bilder:** `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-s7chc-shots/` mit `vorher-` und `nachher-` je `412.png`, `1024.png` (langer Kontoname) und `1440.png`, dazu `styleguide-1440.png`. Die Vorher-Bilder sind vor der Änderung neu aufgenommen.
- **Gate:** `VERIFY: PASS` (dotnet 7962, node 600), Protokoll `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-s7chc.gate.log`. Danach keine Datei geändert. Offen sind die Sweeps am Endstand und der Punkt in der Prüfliste, beides beim Conductor.
