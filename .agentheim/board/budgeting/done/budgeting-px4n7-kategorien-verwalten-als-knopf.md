---
id: budgeting-px4n7
title: Ohne YNAB „Kategorien verwalten“ als Knopf im Budget-Kopf statt Menü ⋮
status: done
type: feature
context: budgeting
created: 2026-12-14
completed:
depends_on: [design-system-001-styleguide]
blocks: []
tags: [budget, kategorien, ohne-ynab, frontend]
related_adrs: [0088]
related_research: []
prior_art: [budgeting-pscgb]
---

## Why
Ohne YNAB hat das Budget-Menü ⋮ nur noch einen Eintrag, „Kategorien verwalten“. Ein Menü mit einem
einzigen Eintrag kostet einen Tipp mehr und versteckt die Aktion. Roman in der Prüfliste
(e12-oberflaeche-ohne-ynab, 14.12.2026): „Passt alles, aber ‚Kategorien verwalten‘ soll einfach ein
Buttons sein“. BB läuft in der Produktion seit 14.12.2026 ohne YNAB.

## What
Im Kopf der Budget-Seite steht ohne YNAB an der Stelle des Menüs ⋮ ein Knopf „Kategorien verwalten“.
Er öffnet die Seite Kategorien wie heute der Menüeintrag (`OpenCategoryAdmin`). Am Handy ist er ein
Symbolknopf wie die Uhr der Historie, damit der Kopf einzeilig bleibt. Am PC zeigt er Symbol und Text.

Mit YNAB bleibt alles, wie es ist (Menü ⋮ mit „Kategorien verwalten“ und „Targets nach YNAB
schreiben“). Roman auf die Frage danach: „ynab ist aus“, der Weg mit YNAB wird nicht angefasst.

## Acceptance criteria
- [ ] Ohne YNAB (`model.WithoutYnab = true`) rendert der Budget-Kopf keinen Knopf „Weitere Aktionen“
      (⋮), kein `FilterPopover` und kein `BottomSheet` „Budget“ für das Menü.
- [ ] Ohne YNAB steht an derselben Stelle im Kopf (zwischen Historie und Monatserster) ein Knopf mit
      dem Namen „Kategorien verwalten“ (`aria-label`). Ein Klick oder Tipp dispatcht
      `OpenCategoryAdmin` und öffnet die Seite Kategorien wie heute der Menüeintrag.
- [ ] Unter `md` (Handy) zeigt der Knopf nur das Symbol, in Größe und Variante wie der Knopf
      Historie daneben (`Button.Ghost`, `Button.Small`). Ab `md` (PC) zeigt er Symbol und den Text
      „Kategorien“. Der sichtbare Text steht im Namen („Kategorien verwalten“ enthält „Kategorien“).
- [ ] Das Symbol ist ein neues Symbol in `src/Client/DesignSystem/Icons.fs` im Strich der übrigen
      (Umriss, Heroicons-Stil wie `clock` und `rules`), für Kategorien (etwa ein Etikett). Es steht in
      der Zeile **Icons** von `standards/frontend/styleguide.md` mit seinem einzigen Einsatz. Braucht
      der Knopf mit Text erst ab `md` eine neue Variante in `Button`, steht sie in der Zeile **Button**
      des Styleguides und auf der Route `/styleguide`.
- [ ] Die Auswahl „Knopf oder Menü“ hängt an einer reinen Funktion in
      `src/Client/Components/Budget/Types.fs` (Vorbild `budgetMenuEntries`), getestet unter .NET für
      beide Stände (ohne YNAB: Knopf, mit YNAB: Menü mit beiden Einträgen). Die View ruft sie nur auf.
      Der bestehende Test zu `budgetMenuEntries` in `src/Tests/WithoutYnabSurfaceTests.fs` wird
      angepasst oder entfällt, wenn die Funktion entfällt.
- [ ] Mit YNAB ist der Kopf unverändert: Menü ⋮ mit beiden Einträgen, gleiche Tests grün.
- [ ] Layout-Sweep: ein bestehender Zustand der Budget-Seite läuft mit gesetztem `WithoutYnabSince`
      (die Produktion läuft ohne YNAB), sodass der Kopf mit dem neuen Knopf bei 412 px und am PC
      geprüft wird (Kopf einzeilig am Handy laut Sweep, Trefferfläche 48 px am Handy). Kein neuer
      Zustand; welcher Zustand erweitert wurde, steht im Outcome. `npm run test:sweeps` grün.
- [ ] `scripts/nach-ohne-ynab.test.mjs` findet den Knopf weiter (es sucht heute `menuitem` oder
      `button` „Kategorien verwalten“) und ist grün.
- [ ] Der Kopf am Handy (412 px) und am PC wirkt ohne Menü ⋮ aufgeräumt, das Symbol ist als
      „Kategorien“ erkennbar. [human-eye]

## Notes
Herkunft: ynab-sync-hvgyk (YNAB verschwindet aus der Oberfläche), Frage 1 im Prüflisten-Punkt
e12-oberflaeche-ohne-ynab. Die Fragen 2 (offener Ersatz im Kassenbuch ohne eigenen Ausweg) und 3
(„Lena fragen“ setzt das Flag ohne YNAB nur in BB) hat Roman mit „passt alles“ beantwortet, sie bleiben
wie gebaut und sind nicht Teil dieser Task.

Entscheidungen Roman im Refine am 14.12.2026:
- Form: Symbol am Handy, Symbol und Text am PC (statt „nur Symbol überall“ oder „Text überall“, weil
  der Kopf am Handy laut Kommentar in `head` gerade einzeilig passt).
- Mit YNAB: „ynab ist aus“, also nicht anfassen.

Abweichung von der Skizze: Prototyp Version 17 zeigt im Budget-Kopf ein Menü „⋯“ (budgeting-pscgb).
Ohne YNAB ersetzt es der Knopf, auf Romans Wunsch in der Prüfliste. Mit YNAB gilt die Skizze weiter.

Code heute: `budgetMenu` und `head` in `src/Client/Components/Budget/View.fs` (Menü ⋮ um Zeile 160),
`budgetMenuEntries` in `src/Client/Components/Budget/Types.fs` (Zeile 823), Knopf Historie als Vorbild
(`historyButton`, View.fs Zeile 63). Die Budget-Zustände in `scripts/layout-states.mjs` setzen heute
`WithoutYnabSince: null`.

## Outcome

Ohne YNAB (`model.WithoutYnab = true`) steht im Kopf der Budget-Seite zwischen Historie und Monatserster der Knopf „Kategorien verwalten“ statt des Menüs ⋮; es gibt dann weder „Weitere Aktionen“ noch `FilterPopover` oder `BottomSheet` „Budget“. Ein Klick dispatcht `OpenCategoryAdmin`. Mit YNAB ist der Kopf unverändert (Menü ⋮ mit beiden Einträgen).

- Reine Wahl in `src/Client/Components/Budget/Types.fs`: `budgetHeadAction` (`ManageCategoriesButton` oder `BudgetMenu [ManageCategories; WriteTargetsToYnab]`) ersetzt `budgetMenuEntries`, dazu `offersTargetsToYnab` für den Dialog „Targets nach YNAB schreiben“. Die View (`headAction`, `manageCategoriesButton`, `budgetMenu entries` in `src/Client/Components/Budget/View.fs`) ruft sie nur auf.
- Tests: `src/Tests/WithoutYnabSurfaceTests.fs`, der Test zu `budgetMenuEntries` wurde zu „Kopf: ohne YNAB der Knopf … mit YNAB das Menü mit beiden Einträgen“, neu „Dialog … nur mit dem Menüeintrag“.
- DS: neues Symbol `Icons.tag` (Etikett, Heroicons-Umriss wie `clock`) und neue Variante `Button.ghostIconLabelFromMd` (Ghost, Small, am Handy nur Symbol mit 48 × 48 px, ab `md` mit Text in `hidden md:inline`, Name über `aria-label`, ohne `title`). Beide stehen in `standards/frontend/styleguide.md` (Zeilen **Icons** und **Button**, dazu der Absatz zum Kopf der Budget-Seite) und auf `/styleguide` (Abschnitt Button „Symbol am Handy, Text ab md“, Icons-Raster mit Bildunterschrift).
- `scripts/nach-ohne-ynab.test.mjs`: prüft jetzt, dass ohne YNAB kein „Weitere Aktionen“ da ist, klickt den Knopf „Kategorien verwalten“ und wartet auf die Seite Kategorien. Grün.
- Layout-Sweep: der bestehende Zustand `budget-kopf-minus` (390, 412, 1024, 1280 px, mit `oneRow: budgetHeadRow`) läuft jetzt mit gesetztem `WithoutYnabSince` und wartet auf `budget-categories-button`. `npm run test:sweeps` grün (57 von 57: layout 37, fokus 4, tastatur 16).
- Gate: `./verify.sh` mit `VERIFY: PASS` (dotnet 7311 grün, node 465 grün).
- Screenshots ohne YNAB (Zustand `budget-kopf-minus`): /private/tmp/claude-501/s/686414635635/scratchpad/px4n7/budget-ohne-ynab-handy-412.png, /private/tmp/claude-501/s/686414635635/scratchpad/px4n7/budget-ohne-ynab-handy-412-kopf.png, /private/tmp/claude-501/s/686414635635/scratchpad/px4n7/budget-ohne-ynab-pc-1280.png, /private/tmp/claude-501/s/686414635635/scratchpad/px4n7/budget-ohne-ynab-pc-1280-kopf.png. Am Handy: `‹ Nov 2026 ›`, Uhr, Etikett, Kalender in einer Zeile, Zu verteilen im Minus darunter wie bisher. Am PC: „Kategorien“ neben dem Etikett.
- Das Kriterium [human-eye] (Kopf wirkt aufgeräumt, Symbol als „Kategorien“ erkennbar) bleibt für Roman.
- README-Delta mit `npm run check:readme-delta -- --bc budgeting` geprüft: Exit 0, „Ganz nachlesen: keine Einträge“.
