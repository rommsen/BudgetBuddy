---
id: budgeting-xq9zb
title: Budget-Kopf mit Block Zu verteilen und Knopf „Verteilen“, Monatserster als eine Zeile mit drei Feldern
status: done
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

## Verifier note (iteration 1)

**REASONS**
- Check 3 (Umfang): `src/Client/Components/Styleguide/View.fs` (Hunk `@@ -402,113 +402,53 @@` in `buttonSection`) löscht `/styleguide`-Beispiele, die mit dieser Task nichts zu tun haben: „Pille neben einem Betragsfeld“ (`Button.pill`, `styleguide-pill`), `Button.pillWhen` gesperrt (`styleguide-pill-locked`), `Button.amountStepWhen` gesperrt (`styleguide-step-locked`), `Feedback.sheetLineWrapping` und das Beispiel `Feedback.sheetBlock` / `sheetLineInBlock` / `sheetFailure` (`styleguide-sheet-block`). Alle Bausteine sind in der Produktion weiter im Einsatz (BalanceView.fs, TargetsView.fs, SplitEditor.fs, Feedback.fs); `/styleguide` zeigt die echten DS-Bausteine (CLAUDE.md). Erlaubt ist nur das Entfernen des Beispiels `Button.tile`/`TileState`; das und die neuen Beispiele (Block Zu verteilen, Zeile Monatserster) sind richtig.
- Check 2 unvollständig, nicht durchgefallen: dotnet build, Expecto (7347 grün), npm run build, guard:classes, guard:tokens grün; `test:scripts` und `test:sweeps` wurden wegen Check 3 nicht zu Ende geführt.
- Sonst ohne Befund: Kriterien belegt, Abweichungen von der Skizze nur die genannten, keine der 9 Worker-Entscheidungen widerspricht einem Kriterium, README_DELTA Exit 0.

**SUGGESTED_FIX**
Die gelöschten Beispiele in `src/Client/Components/Styleguide/View.fs` genau wie auf 2f6bc739 wiederherstellen (pill, pillWhen/amountStepWhen gesperrt, sheetLineWrapping, sheetBlock mit sheetLineInBlock/sheetFailure). Nur das Entfernen von tile und die neuen Beispiele bleiben. Danach `./verify.sh` bis `VERIFY: PASS` und einmal `npm run test:sweeps`.

**ITERATION_HINT:** likely-fixable

## Verifier note (iteration 2)

**REASONS**
- Kriterium „`Button.tile` und `TileState` entfallen, wenn ohne Aufrufer, samt Zeile im Styleguide und Beispiel auf `/styleguide`“ nicht ganz erfüllt: `standards/frontend/styleguide.md:384`, Zeile **Stats**, letzte Spalte, sagt noch „`panelFigure` außerhalb eines Panels oder als klickbare Kachel → `view` bzw. `Button.tile`“. `Button.tile` ist in diesem Diff entfernt; der Styleguide schickt damit auf einen Baustein, den es nicht mehr gibt. Einziger verbliebener Verweis in Code und Standards.
- Sonst ohne Befund: Fix aus Iteration 1 bestätigt, keine fremden Löschungen mehr, kein `.agentheim/`-Pfad, `./verify.sh` VERIFY: PASS (Expecto 7347, node 469), `npm run test:sweeps` 57/57, README_DELTA Exit 0, Kriterien belegt.

**SUGGESTED_FIX**
In `standards/frontend/styleguide.md:384` (Zeile Stats, Spalte „Nicht verwenden für“) `Button.tile` ersetzen: den Teil „oder als klickbare Kachel → … `Button.tile`“ streichen oder den heute passenden Baustein nennen. Danach `./verify.sh` bis VERIFY: PASS; Sweeps nicht nötig.

**ITERATION_HINT:** likely-fixable

## Merge-conflict note (iteration 3)

- Geschwister-Task: ledger-rd7gb (Kassenbuch-Panel ohne Auswahl zeigt die Übersicht des Kontos), integriert als 39acfe2a.
- Neue Basis: 39acfe2a29919c6ffda62cae2cca17ea12d25bd5
- Allow-Liste: `standards/frontend/styleguide.md`
- Geschwister-Änderung: ledger-rd7gb hat im Styleguide §2, §5 (Zeilen Detail, Button), §7.6, §7.12 und §7.14 Sätze zur Übersicht im Panel ergänzt (`git show 39acfe2a -- standards/frontend/styleguide.md`).

## Outcome

Kopf und Leiste Monatserster der Budget-Seite nach der Skizze „Auge führen“ (Stufe gedämpft) umgebaut. `./verify.sh`: VERIFY: PASS (nach dem Merge mit main 39acfe2a: dotnet 7385, node 469). `npm run test:sweeps`: 57 von 57 grün (Layout- und Tasten-Sweep samt Gegenbeweisen, auch auf dem gemergten Stand).

**Block Zu verteilen**
- Reine Regeln in `src/Client/Components/Budget/Month.fs`: `toBeBudgetedBlock : Model -> ToBeBudgetedBlock option` (`MoneyLeft`, `NothingLeft`, `MinusLeft`, aus dem geladenen Monat, beim Monatswechsel bleibt der alte) und `distributeAction : Model -> bool` (Zu verteilen über 0, `targetsAllowed` für den gezeigten Monat, `targetApplicationTotal` über 0).
- View `toBeBudgetedBlockView` und `assignFigure` in `MonthView.fs`: grün mit „Verteilen“ (`budget-distribute`, dispatcht `OpenTargets`, während eines Monatswechsels `disabled`), grau bei 0, rot als ein Knopf mit „Ausgleichen ›“ (`OpenBalance`, `aria-label` aus `toBeBudgetedButtonLabel`, im Wechsel gesperrt). Test-Id `budget-to-be-budgeted` am Block, „YNAB: x“ darunter, gedimmt über `monthChangeClass`.
- Kopf in `View.fs`: PC `‹ Monat ›`, Block (20 px Abstand), rechts Historie, „Kategorien verwalten“ bzw. Menü ⋮, Monatserster; Monat und Knöpfe stehen auf der Mitte des 56 px hohen Blocks. Handy: haftende Kopfzeile mit kurzem Monat und den drei Icon-Knöpfen, der Block darunter in `belowHead` über die volle Breite (scrollt mit).
- DS in `src/Client/DesignSystem/Button.fs`: `figureBlock` (Ton `FigureMoneyLeft`, `FigureEmpty`), `figureAction` („Verteilen“, gefüllt Grün über die Klassen von `SuccessFill`, PC 36 px, Handy 48 px), `alertFigure` hat jetzt dieselbe Blockform.

**Zeile Monatserster**
- `MonthStart.fs`: drei Felder, `DistributeField`, `FieldAlert`, `fieldDisabled`, `UnknownMark` und `MonthStartFigures.ToBeBudgeted` entfallen. `MonthStartFieldView` trägt `Text` (PC) und `ShortText` (Handy) nach der Tabelle der Task; `fieldMsg` gibt `Msg option` zurück, erledigt `None`.
- View `monthStartBarView` in `MonthView.fs`: Zeile ohne Karte, PC „Monatserster“, Einträge, rechts „Ausblenden“; Handy Kurzformen, rechts ✕ „Monatserster ausblenden“. Nur die Einträge brechen um.
- DS: `dueEntry` (offen Pille in Gelb bzw. am Handy Textknopf in Gelb, aktiv Pille im Akzent), `dueDone`, `hideIcon`, `quietTextMuted`. `Button.tile` und `TileState` sind entfernt, samt Zeile im Styleguide und Beispiel auf `/styleguide` (dort neu: Block Zu verteilen und Zeile Monatserster). Das bisherige Beispiel `alertFigure` auf `/styleguide` ersetzt der Abschnitt „Block Zu verteilen“ (zeigt `alertFigure` in der neuen Form mit).

**Iteration 2 (Verifier-FAIL, Umfang):** in `src/Client/Components/Styleguide/View.fs` (`buttonSection`) hatte ich beim Ersetzen des `alertFigure`-Beispiels versehentlich fremde Beispiele mit entfernt. Wiederhergestellt wie auf 2f6bc739: „Pille neben einem Betragsfeld“ (`styleguide-pill`), `pillWhen` gesperrt (`styleguide-pill-locked`), `amountStepWhen` gesperrt (`styleguide-step-locked`), `Feedback.sheetLineWrapping` und das Beispiel `sheetBlock`/`sheetLineInBlock`/`sheetFailure` (`styleguide-sheet-block`). Das Beispiel `quietText` trägt wieder „Ausblenden“. Den übrigen Diff gegen 2f6bc739 habe ich auf weitere ungewollte Löschungen durchgesehen (Button.fs, MonthView.fs, View.fs, layout-states.mjs, styleguide.md): entfernt sind nur `tile`/`TileState`, das alte Feld verteilen, der alte Kopf und die alte Leiste. `./verify.sh`: VERIFY: PASS (dotnet 7347, node 469), `npm run test:sweeps` 57 von 57 grün.

**Iteration 3 (Verifier-FAIL, veralteter Verweis):** `standards/frontend/styleguide.md` Zeile **Stats**, Spalte „Nicht verwenden für“: „`panelFigure` außerhalb eines Panels oder als klickbare Kachel → `view` bzw. `Button.tile`“ lautet jetzt „`panelFigure` außerhalb eines Panels → `view`“; einen heutigen Baustein für eine klickbare Kachel gibt es nicht. `git grep -n 'Button\.tile\|TileState\|DistributeField\|FieldAlert' -- src standards scripts` findet danach nichts mehr. `./verify.sh`: VERIFY: PASS (dotnet 7347, node 469).

**Merge mit main (ledger-rd7gb, 39acfe2a):** ein Konfliktblock in `standards/frontend/styleguide.md`, §5 Zeile **Button**. Aufgelöst als eine Zeile mit beiden Ständen: meine Einträge (figureBlock, figureAction, alertFigure als Block, dueEntry, dueDone, hideIcon, quietTextMuted, tile entfernt) und der Eintrag `quietMutedLink` der Schwester-Task an ihrer Stelle hinter `quietAccentLink`. Keine Konfliktmarker mehr. Die automatisch gemergten Teile (übrige Absätze des Styleguides mit „Übersicht im Panel“, beide Ausnahmen in §7.14, `Button.fs`) stehen ohne Doppelung nebeneinander. Hinweis: `Button.quietTextMuted` (diese Task, „Ausblenden“ der Zeile Monatserster, Textknopf zentriert, ohne Unterstrich, Hover `text-primary`) und `Button.quietMutedLink` (ledger-rd7gb, „n gelöschte Buchungen zeigen“, unterstrichen, links ausgerichtet, Hover `text-secondary`) sind ähnlich, beide 12 px `text-muted` mit 48 px Trefferfläche am Handy; zusammengelegt habe ich sie nicht. README_DELTA unverändert, `npm run check:readme-delta -- --bc budgeting` auf der gemergten README: Exit 0.

**Tests**: `src/Tests/MonthStartClientTests.fs` angepasst (drei Felder, Texte je Zustand und Gerät, was ein Feld tut, erledigt tut nichts), neue Liste „Block Zu verteilen“ (vier Fälle: Zustände samt Cent-Grenzen, alter Block im Monatswechsel, `distributeAction` mit Fehlbetrag, ohne Fehlbetrag, vergangener Monat, 0, Minus, ohne Monat; Klick öffnet `PreviewLoading` über das echte `update`). Die Fälle zu `DistributeField` sind entfallen; ihre Aussagen (Minus öffnet „Minus ausgleichen“, im Wechsel gesperrt) trägt jetzt der rote Block, dessen Verhalten weiter `OpenBalance` und `monthChanging` sind (BalanceClientTests unverändert grün).
- Browser: `scripts/budget-page.test.mjs` erwartet am Handy „-12,34 € Zu verteilen Ausgleichen ›“. Keine neuen Browser-Tests.
- Sweep (63 von 63, kein neuer Zustand): `budget` wartet auf den roten Block mit „-12.345,67 €“ und die Zeile mit offenem „Targets anwenden“; `budget-kopf-bb-rechnet` hat Zu verteilen 12.345,67 €, wartet auf `budget-distribute` und „YNAB: x“, Breiten 390, 412, 1024, 1440; `budget-kopf-minus` unverändert; `budgetHeadRow` prüft alle Kinder des Kopfs (am Handy steht der Block außerhalb). Gegenbeweis Invariante 13 in `layout-invariants.test.mjs` bricht jetzt das zweite Kind (den Block) um.
- Gefunden im Tasten-Sweep (T7 bei 1024 px): mit Zeilenhöhe 1,1 war der haftende Kopf 66,19 px hoch, eine Zeile am unteren Rand stand nach dem Scrollen 0,19 px aus dem Bild. Betrag deshalb mit ganzen Zeilenhöhen (24 px am PC, 26 px am Handy).

**Styleguide** `standards/frontend/styleguide.md`: §5 Zeile Button (figureBlock, figureAction, alertFigure, dueEntry, dueDone, hideIcon, quietTextMuted, tile entfernt), §7.3 Absatz zum Kopf der Budget-Seite (Block links neben dem Monat, Knöpfe rechts, Block am Handy als eigene Zeile, Zeile Monatserster), §7.14 neue Ausnahme „Verteilen“ im Wortlaut der Task.

**README_DELTA** geprüft mit `npm run check:readme-delta -- --bc budgeting --delta <datei>`: Exit 0, Prüfung 7 ohne Treffer, „Ganz nachlesen: keine Einträge“. Ersetzt: **Budget-Seite**, **Leiste Monatserster**, **Ausgleichen** (Ubiquitous language), **Targets anwenden** (Weg über „Verteilen“). Den Begriff „Leiste Monatserster“ habe ich als Name behalten (viele Verweise in der README), der Bullet beschreibt sie als Zeile.

**Vergleich mit der Skizze** (Skizze: `~/my_apps/budgetbuddy-dev/skizzen/auge-fuehren/Main.png`, `Handy.png`). BB-Screenshots, 2x:
- PC 1440, grün mit „Verteilen“ und „YNAB: x“: /private/tmp/claude-501/s/247924101962/scratchpad/budgeting-xq9zb/budget-kopf-bb-rechnet-1440.png
- PC 1440, rot mit fünfstelligem Minus und offenen Einträgen: /private/tmp/claude-501/s/247924101962/scratchpad/budgeting-xq9zb/budget-1440.png
- PC 1024: /private/tmp/claude-501/s/247924101962/scratchpad/budgeting-xq9zb/budget-kopf-bb-rechnet-1024.png, /private/tmp/claude-501/s/247924101962/scratchpad/budgeting-xq9zb/budget-kopf-minus-1024.png
- Handy 390: /private/tmp/claude-501/s/247924101962/scratchpad/budgeting-xq9zb/budget-kopf-bb-rechnet-390.png, /private/tmp/claude-501/s/247924101962/scratchpad/budgeting-xq9zb/budget-390.png
- Handy 412: /private/tmp/claude-501/s/247924101962/scratchpad/budgeting-xq9zb/budget-kopf-bb-rechnet-412.png, /private/tmp/claude-501/s/247924101962/scratchpad/budgeting-xq9zb/budget-412.png
Abweichungen: nur die in der Task genannten (1 Kopf rechts nach px4n7 mit Kalender, 2 Block scrollt am Handy mit, 3 Verteilen nur mit Fehlbetrag, grau bei 0, rot im Minus, 4 Kurzformen, 5 Suchfeld 256 px) und die Entscheidungen unten. Mit den großen Testbeträgen bricht die Zeile Monatserster am Handy bei 390 px auf zwei Zeilen um (erlaubt, ✕ bleibt oben rechts); mit Beträgen wie in der Skizze passt sie in eine Zeile.

**Prüfliste (b), vom Worker entschieden** (Skizze und BB nebeneinander: Skizzen-PNG oben, BB-Screenshots oben):
1. Aktiver Eintrag am Handy: vorher Kachel mit Akzent-Rand; jetzt dieselbe Pille wie am PC (Akzent 12 %, Rand und Schrift im Akzent), Trefferfläche 48 px. Grund: die Task nennt „aktiv“ ohne Gerät, ein Textknopf ohne Fläche zeigte den Zustand nicht.
2. „Ausblenden“ in `text-muted` über neuen `Button.quietTextMuted` statt `quietText`: vorher `text-secondary`; jetzt `text-muted` wie die Skizze (#8787a5). Grund: `quietText` steht auch an „Heute“ und „Gestern“, die sollen nicht leiser werden.
3. ✕ und „Ausblenden“ bleiben rechts in der ersten Zeile, nur die Einträge brechen um. Grund: sonst stand das ✕ bei 390 px allein in einer zweiten Zeile.
4. Schrift „Verteilen“: 14 px am PC, 16 px am Handy, halbfett (die Task nennt nur Höhe, Abstand und Radius). Grund: so hoch wie die Skizze ihn zeichnet, Größen aus der Skala.
5. Zeilenhöhe des Betrags 24 px (PC) und 26 px (Handy) statt genau 1,1. Grund: Tasten-Sweep T7, siehe oben; sichtbar kein Unterschied.
6. Am PC stehen Monat und Knöpfe auf der Mitte des Blocks (56 px), „YNAB: x“ hängt darunter und macht nur die Spalte des Blocks höher. Vorher wanderte der Monat mit dem Hinweis nach unten.
7. Betrag im Block auch am Handy mit € (vorher ohne €, damit der Kopf in eine Zeile passte). Grund: Skizze zeigt „78,70 €“, der Block hat am Handy eine eigene Zeile.
8. Im kommenden Monat lautet das `aria-label` von Targets prüfen „3 Targets prüfen, Hinweise für den laufenden Monat“ (erledigt „Targets geprüft, …“, ohne Zahl „Targets prüfen, Zahl nicht bekannt, …“), damit der Name den sichtbaren Text enthält. Tooltip unverändert.
9. Erledigte Einträge sind am Handy 48 px hoch (ohne Wirkung), damit die Zeile beim Wechsel von offen zu erledigt nicht springt.

[human-eye] R5 und R7 bleiben für Roman (Prüfliste (a)).
