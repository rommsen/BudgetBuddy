---
id: budgeting-xq9zb
title: Budget-Kopf mit Block Zu verteilen und Knopf „Verteilen“, Monatserster als eine Zeile mit drei Feldern
status: backlog
type: feature
context: budgeting
created: 2026-12-14
completed:
depends_on: [design-system-001-styleguide, design-system-y63wj, budgeting-c9z7h]
blocks: [budgeting-me13q]
tags: [budget, frontend, skizze, farbe, monatserster, kopf]
related_adrs: [0049, 0087, 0104]
related_research: []
prior_art: [budgeting-me13q, budgeting-m3x7f, budgeting-q8m4z, budgeting-baw01, budgeting-px4n7]
---

## Why
Roman am 14.12.2026 im Vergleich mit YNAB: Zu verteilen steht klein oben rechts und noch einmal als Kachel in der
Leiste Monatserster. Die Leiste mit vier Kacheln nimmt viel Platz für wenig Information.

## What
Vorlage ist die Skizze https://claude.ai/artifact/DTvgbWCXBrZ6ArsLUD1hQ5, Ansichten „Budget am PC, nichts gewählt“
(`Main.dc.html`) und „Budget am Handy“ (`Handy.dc.html`), Stufe „gedämpft“. Diese Task deckt Kopf und Monatserster ab.

Von Roman entschieden (14.12.2026):
- **Zu verteilen als Block** neben dem Monat: getönte grüne Fläche, Betrag groß, Knopf „Verteilen“ in Grün (Ausnahme
  zur Hauptaktion im Akzent, kommt in den Styleguide).
- **„Verteilen“ öffnet „Targets anwenden“** (R1). Der Knopf steht nur, wenn Zu verteilen über 0 liegt, der Monat
  Targets erlaubt und es einen Fehlbetrag gibt; sonst grüner Block ohne Knopf.
- **Monatserster als eine Zeile** statt vier Kacheln; die Kachel „verteilen“ entfällt, der Block trägt sie.
- Festlegung des Conductors (R5): der Block **scrollt am Handy mit**, nur die erste Kopfzeile haftet.
- Festlegung des Conductors (R7): der Kopf rechts behält die **Form aus budgeting-px4n7** (Symbole, „Kategorien“ ab
  `md`), steht aber rechts wie in der Skizze.

### Stand im Code
- Kopf: `View.head` mit `headStepper`, `historyButton`, `headAction` (ohne YNAB `manageCategoriesButton` über
  `Button.ghostIconLabelFromMd`, mit YNAB Menü ⋮), `monthStartButton` (Kalender), `assignFigure` (`ml-auto`).
- Zu verteilen über 0 ist heute kein Knopf (`MonthView.toBeBudgeted`), im Minus `Button.alertFigure` mit
  „Ausgleichen ›“ (`balanceButton`, öffnet `OpenBalance`, während eines Monatswechsels gesperrt). Darunter bei
  Abweichung „YNAB: x“ (`ynabToBeBudgetedHint`).
- Leiste: `MonthStart.monthStartFields` mit vier Feldern, `fieldMsg`, `fieldDisabled`; `MonthView.monthStartBarView`
  mit `Button.tile`. Das Feld `DistributeField` tut bei Zu verteilen über 0 nur `SelectFilter AllCategories`, bei 0 ist
  es erledigt, im Minus Alarm mit „ausgleichen“ (`OpenBalance`, budgeting-baw01). Ein Verteilen-Sheet gibt es nicht.
- Vorschau Targets anwenden: `OpenTargets` → `Targets.openTargets` (nur mit geladenem Monat, `targetsAllowed`, nicht
  während eines Monatswechsels). Summe `targetApplicationTotal` (`src/Shared/Budgeting.fs`).
- Tests: `src/Tests/MonthStartClientTests.fs` („Felder der Leiste“, „Was ein Feld tut“).

## Acceptance criteria

### Block Zu verteilen
- [ ] **PC (ab 768 px):** Block direkt rechts neben `‹ Monat ›`, 20 px Abstand. Fläche `success` 13 %, Rand 1 px
      `success` 45 %, Radius 10 px, Innenabstand 8 px oben, unten, rechts, 16 px links, 16 px zwischen Text und Knopf.
      Links der Betrag in Mono 600, 22 px (`FontSizes.drillAmount`), `success`, Zeilenhöhe 1,1, mit €; darunter
      „Zu verteilen“ 12 px `text-primary`. Rechts „Verteilen“ (Button in Grün aus design-system-y63wj), 36 px hoch,
      14 px seitlich, Radius 8 px.
- [ ] **PC rechts:** nach freiem Raum Historie, „Kategorien verwalten“ (mit YNAB das Menü ⋮) und Monatserster in dieser
      Reihenfolge am rechten Rand, Form wie budgeting-px4n7. Ab 1024 px eine Zeile, auch mit fünfstelligem Betrag.
- [ ] **Handy (unter 768 px):** Kopfzeile `‹ Dez 2026 ›`, freier Raum, Historie, „Kategorien verwalten“ (Symbol),
      Monatserster, je 48 px; sie haftet wie heute. Darunter der Block über die volle Breite, Seitenrand 16 px, scrollt
      mit: Fläche und Rand wie am PC, Radius 12 px, Innenabstand 10 px oben, unten, rechts, 16 px links, Inhalt an den
      Enden; Betrag Mono 600, 24 px, `success`; „Zu verteilen“ 12 px; „Verteilen“ 48 px hoch, 18 px seitlich, Radius
      10 px.
- [ ] **Zustand nach Zu verteilen** (reine Funktion, etwa `toBeBudgetedBlock : Model -> BlockState`, Test je Fall unter
      .NET): über 0 grüner Block; genau 0 Block in Grau (Fläche `surface-elevated`, Rand `border`, „0,00 €“ in
      `text-muted`, ohne Knopf); unter 0 der Block in Rot als ein Knopf wie heute (`Button.alertFigure`, Rand `error`,
      Fläche `error` 10 %, Hover 20 %), Betrag in `error`, „Zu verteilen“, rechts „Ausgleichen ›“; öffnet „Minus
      ausgleichen“ (`OpenBalance`), gesperrt während eines Monatswechsels, `aria-label` wie heute
      (`toBeBudgetedButtonLabel`). Maße und Lage wie der grüne Block.
- [ ] **„Verteilen“ (R1):** reine Funktion (etwa `distributeAction : Model -> bool` oder ein Typ), Knopf nur bei Zu
      verteilen über 0, `targetsAllowed` für den gezeigten Monat und `targetApplicationTotal` über 0. Klick dispatcht
      `OpenTargets`; während eines Monatswechsels `disabled`. Tests unter .NET: über 0 mit Fehlbetrag Knopf, über 0 ohne
      Fehlbetrag kein Knopf, vergangener Monat kein Knopf, 0 und Minus kein Knopf; ein Klick öffnet die Vorschau
      (Zustand `PreviewLoading` über das echte `update`, der Remoting-Cmd hinter einem Lambda wie bei den bestehenden
      Tests).
- [ ] Hinweise bleiben und stehen unter dem Block: „YNAB: x“ (`budget-to-be-budgeted-in-ynab`), „nicht neu gelesen“,
      „YNAB-Stand von <Uhrzeit>“ an ihrem heutigen Ort. Beim Monatswechsel bleibt der Block des alten Monats gedimmt
      (`monthChangeClass`).
- [ ] Test-Id `budget-to-be-budgeted` bleibt am Block, der Knopf trägt `budget-distribute`.

### Monatserster als eine Zeile
- [ ] Die Karte mit vier Kacheln entfällt; an ihrer Stelle (zwischen Kopf und Suchzeile, 10 px darüber) eine Zeile ohne
      Karte. Wann sie steht, bleibt (`monthStartStands`, `anyFieldOpen`, Kopfknopf, Ausblenden je Monat, nie im
      vergangenen Monat).
- [ ] **PC:** „Monatserster“ 13 px halbfett `text-primary`, dann je Feld ein Eintrag, 10 px Abstand, 13 px
      `text-secondary`; rechts nach freiem Raum „Ausblenden“ (`Button.quietText`, `month-start-hide`) in `text-muted`.
- [ ] **Handy:** ohne „Monatserster“; Einträge in Kurzform, je Trefferfläche 48 px; rechts ✕ 48 × 48 px in
      `text-muted`, `aria-label` „Monatserster ausblenden“, wirkt wie „Ausblenden“. Reicht die Breite nicht, bricht die
      Zeile um, sie scrollt nie seitlich.
- [ ] **Drei Felder**, `DistributeField` entfällt samt Alarm (das trägt der rote Block). Texte aus `monthStartFields`
      (angepasst, mit Gerät als Parameter oder zwei Texten je Feld):
      | Feld | offen, PC | offen, Handy | erledigt, PC | erledigt, Handy |
      |---|---|---|---|---|
      | Targets prüfen | „<n> Targets prüfen“ | „<n> Targets prüfen ›“ | „✓ Targets geprüft“ | „✓ geprüft“ |
      | Targets anwenden | „<Betrag> Targets anwenden“ | „<Betrag> anwenden ›“ | „✓ Targets angewendet“ | „✓ angewendet“ |
      | Überzogene decken | „<n> Überzogene decken“ | „<n> Überzogene ›“ | „✓ Überzogene gedeckt“ | „✓ gedeckt“ |
      Betrag ohne € (`fieldAmountText`). Zahl von Targets prüfen nicht bekannt: „Targets prüfen“ ohne Zahl als offener
      Eintrag, Meldung als Tooltip wie heute; im kommenden Monat Tooltip und `aria-label` „Hinweise für den laufenden
      Monat“ wie heute.
- [ ] **Aussehen:** offen am PC eine Pille 30 px hoch, Radius 15 px, 12 px seitlich, Fläche `attention` 14 %, Rand 1 px
      `attention` 50 %, Schrift `attention`; offen am Handy ein Textknopf 13 px in `attention` mit „›“, ohne Fläche;
      erledigt „✓ …“ in `text-secondary`, kein Knopf; aktiv (Filter Überzogen steht, Vorschau offen) Fläche `accent`
      12 %, Rand und Schrift `accent` wie der aktive Chip. Sieht kein DS-Baustein gleich aus (`ChipBar.chip` prüfen),
      wird die offene Pille eine neue Variante mit Zeile im Styleguide (§5) und Beispiel auf `/styleguide`.
- [ ] Was ein Eintrag tut, bleibt (`fieldMsg` ohne `DistributeField`): Targets prüfen öffnet die Seite, Targets anwenden
      die Vorschau, Überzogene decken setzt Filter und am PC die erste Zeile. Erledigt tut nichts.
- [ ] `src/Tests/MonthStartClientTests.fs` angepasst: drei Felder, Texte je Zustand und Gerät, was ein Feld tut; die
      Fälle zu `DistributeField` entfallen (der Block hat eigene Tests oben).
- [ ] `Button.tile` und `TileState` entfallen, wenn ohne Aufrufer, samt Zeile im Styleguide und Beispiel auf
      `/styleguide`.

### Styleguide, README, Tests, Vergleich
- [ ] `standards/frontend/styleguide.md` §7.14, neue Ausnahme: „Der Knopf „Verteilen“ im Block Zu verteilen der
      Budget-Seite ist gefüllt Grün, nicht im Akzent: er gehört zum grünen Block „Geld da“ (Roman, 2026-12-14,
      budgeting-xq9zb). Die Seite hat damit keinen Knopf im Akzent.“ Der Absatz zum Kopf der Budget-Seite (aus
      budgeting-px4n7) beschreibt die neue Ordnung (Block links neben dem Monat, Knöpfe rechts, Block am Handy als
      eigene Zeile).
- [ ] **README_DELTA** `budgeting`: Bullets **Budget-Seite** (Kopf) und **Leiste Monatserster** (eine Zeile, drei
      Felder, „verteilen“ entfällt, Alarm im roten Block), mit `npm run check:readme-delta -- --bc budgeting` geprüft;
      Prüfung 7 beachten (`DistributeField`, `Button.tile`, `TileAlert`, „verteilen“).
- [ ] Browser-Wächter ziehen mit, wo sie `month-start-distribute`, `month-start-bar`, Kacheln oder den alten Kopf
      ansprechen (`scripts/budget-page.test.mjs`, `scripts/targets-apply.test.mjs`, `scripts/target-check.test.mjs`,
      `scripts/move-money.test.mjs`, `scripts/nach-ohne-ynab.test.mjs`, weitere per Suche). Keine neuen Browser-Tests.
- [ ] **Layout-Sweep ohne neuen Zustand** (63 von 63): `budget` (412, 1440) wartet statt auf `month-start-distribute` im
      Alarm auf den roten Block mit fünfstelligem Minus und die Zeile Monatserster mit offenen Einträgen.
      `budget-kopf-bb-rechnet` bekommt ein positives fünfstelliges Zu verteilen, wartet auf `budget-distribute`, Breiten
      390, 412, 1024, 1440: grüner Block mit Knopf und „YNAB: x“. `budget-kopf-minus` (390, 412, 1024, 1280) bleibt der
      rote Block mit dreistelligem Minus. `budgetHeadRow` (`oneRow`) prüft am Handy die erste Kopfzeile ohne Block, ab
      1024 px die ganze Kopfzeile mit Block. Kommentare nennen budgeting-xq9zb. `npm run test:sweeps` grün.
- [ ] **Kopf und Monatserster neben der Skizze verglichen, Abweichungen nur die genannten:** Screenshots von BB (PC
      1440, Handy 390 und 412) neben den Skizzen-Screenshots des Conductors, Pfade und Abweichungen im Outcome.
- [ ] [human-eye] (R5) Roman vergleicht am Handy Skizze und BB nebeneinander: der Block scrollt mit; führt er das Auge,
      ohne dass die Liste zu weit nach unten rückt?
- [ ] [human-eye] (R7) Roman vergleicht am PC Skizze und BB nebeneinander: Kopf rechts mit Symbolen aus px4n7 statt
      Rand-Knöpfen mit Text.
- [ ] `./verify.sh` mit `VERIFY: PASS`.

## Gilt weiter
- „Ausgleichen ›“ und Sheet bzw. Panel „Minus ausgleichen“ (budgeting-q8m4z), jetzt im roten Block.
- Hinweise „YNAB: x“, „nicht neu gelesen“, „YNAB-Stand von <Uhrzeit>“.
- Kalender-Symbol Monatserster (öffnet und schließt die Zeile, im vergangenen Monat unsichtbar mit freiem Platz),
  Historie als Uhr, „Kategorien verwalten“ nach budgeting-px4n7, mit YNAB Menü ⋮ samt „Targets nach YNAB schreiben“.
- Monatsname als Knopf zum laufenden Monat, im Akzent außerhalb; am Rand fehlt der Pfeil mit freiem Platz.
- Regeln der Leiste: von selbst nur im laufenden Monat, Ausblenden je Monat auf dem Server, Überzogene decken wählt am
  PC die erste überzogene Zeile.

## Abweichungen von der Skizze (mit Grund)
1. **Kopf rechts (R7):** Historie als Uhr, „Kategorien verwalten“ als Ghost mit Etikett und „Kategorien“ ab `md`, dazu
   das Kalender-Symbol; die Skizze zeichnet Rand-Knöpfe mit Text und kein Kalender-Symbol, am Handy „Historie“ als Text
   und ⋮. Grund: budgeting-px4n7 ist Romans jüngere Entscheidung; übernommen wird die Lage rechts. Sichtprüfung nach dem
   Bau.
2. **Block am Handy scrollt mit (R5):** die Skizze ist statisch. Grund: zwei haftende Zeilen nähmen rund 130 von
   844 px. Sichtprüfung nach dem Bau.
3. **„Verteilen“ nur mit Fehlbetrag, Block bei 0 und im Minus:** zeigt die Skizze nicht, Form abgeleitet (R1, rot wie
   q8m4z). Prüflisten-Punkt nach (b).
4. **Kurzformen und erledigt-Texte der Zeile Monatserster** außer „✓ angewendet“, „✓ gedeckt“ und „Targets prüfen“ sind
   ergänzt (Tabelle oben). Prüflisten-Punkt nach (b).
5. **Suchfeld** bleibt 256 px und 36 px hoch (Skizze 240 px, 38 px). Grund: DS-Größe `Input.Small`.

## Notes
- Werte der Skizze: Block Fläche `rgba(91,228,121,.13)`, Rand `rgba(91,228,121,.45)`, Betrag und Knopf `#5be479`,
  Knopftext `#08081a`; Monatserster offen Fläche `rgba(205,178,122,.14)`, Rand `rgba(205,178,122,.5)`, Schrift
  `#cdb27a`, 30 px, Radius 15 px; „Ausblenden“ `#8787a5`.
- Skizze: Quelltext unter `/private/tmp/claude-501/s/444968196774/scratchpad/skizze-final/` (kann nach einem Neustart
  fehlen; der Conductor legt die Dateien vor dem work-Lauf neu ab). Screenshots besorgt der Conductor vor dem work-Lauf.
  Die Skizze kommt nicht ins Repo, sie enthält echte Buchungen; keine Beträge daraus übernehmen.
- Herkunft: budgeting-me13q (geteilt am 14.12.2026). Läuft nach budgeting-c9z7h, weil beide `View.fs`, `MonthView.fs`
  und den Zustand `budget` im Sweep ändern.
- Nachtrag Conductor, 14.12.2026: Screenshots und Quelltext der Skizze liegen dauerhaft unter
  `~/my_apps/budgetbuddy-dev/skizzen/auge-fuehren/` (`Main.png`, `Handy.png`, `KassenbuchPc.png`,
  `KassenbuchPcDetail.png`, `KassenbuchHandy.png`, je 2x, dazu die `.dc.html`). Das ersetzt frühere Sätze, die
  Screenshots fehlten. Außerhalb des Repos, weil die Skizze echte Buchungen zeigt; nichts davon ins Repo kopieren.
