---
id: budgeting-hv4t8
title: Budget-Kopf nach der Prüfliste vom 15.12., Überziehung mit Grund und nächstem Schritt statt grauer Zeilen, „Verteilen“ gedämpfter, Historie und Monatserster am PC beschriftet
status: done
type: feature
context: budgeting
created: 2026-12-15
completed:
depends_on: [design-system-001-styleguide]
blocks: []
tags: [budget, frontend, skizze, kopf, ueberziehung, zu-verteilen, monatserster]
related_adrs: [0087, 0104, 0107]
related_research: []
prior_art: [budgeting-v7r2k, budgeting-xq9zb, budgeting-px4n7, budgeting-me13q, budgeting-q8m4z]
---

## Why
Roman hat am 2026-12-15 in der Prüfliste drei Punkte zum Kopf der Budget-Seite als Problem markiert:

1. **Zeilen zur Überziehung** (`v7r2k-zeilen`, budgeting-v7r2k): „ynab x gibt es nicht mehr. aber das sieht nicht schön
   aus und man versteht auch nicht warum überzogen und was die handlungsanweisung ist. das muss anders sein.“
2. **Beschriftung** (`t14b-kategorien-knopf`, budgeting-px4n7): „dann sollte auf dem PC auch bei historie und
   Monatserster daneben stehen, sonst sind nur die Kategorien ausgeschrieben“
3. **„Verteilen“** (`t14d-budget-kopf`, budgeting-xq9zb): „ich würde den button etwas dämpfen“

## What
Vorlage ist die Skizze https://claude.ai/artifact/DcQy5QPTvgFrDMFLyst8mk, von Roman am 2026-12-15 freigegeben. Boards:
„PC 1440: Budget-Kopf“ (`Main.dc.html`), „PC 1440: Überziehung aufgeklappt“ (`PcOffen.dc.html`), „Handy 412:
Budget-Kopf“ (`Handy.dc.html`), „Handy 412: Sheet Überziehung“ (`HandyOffen.dc.html`), dazu „BB heute“ zum Vergleich.
Jedes Board hat die Tweaks Fall, Monat, Form und Verteilen. Es gilt Form „neben dem Block“ und Verteilen „getönt“.

Von Roman entschieden (2026-12-15):
- **R1** Die Überziehung steht als eigener Knopf **neben** dem Block Zu verteilen, nicht im Block.
- **R2** „Verteilen“ ist **getönt** statt gefüllt.
- **R3** Die Erklärung hat den Knopf „<Betrag> aus Zu verteilen decken“, der alle überzogenen Kategorien auf einmal deckt.
- **R4** „Braucht dich“ im Panel bekommt eine Zeile für Buchungen ohne Kategorie.

Vom Conductor festgelegt, weil die Skizze es nicht zeigt:
- **F1** Im laufenden Monat können beide Fälle zugleich auftreten (Abzug aus dem Vormonat und offene Überziehung). Dann
  nennt der Knopf die offene Überziehung, seine zweite Zeile „dazu <Betrag> aus <Vormonat> abgezogen“. Die Erklärung hat
  zwei Abschnitte, zuerst die offene Überziehung, dann den Abzug aus dem Vormonat, jeder mit Satz und eigenen Ursachen.
- **F2** Ausgeblendete und gelöschte Kategorien im Minus stehen in der Erklärung als je eine Zeile mit Name, Betrag und
  zweiter Zeile „ausgeblendet · in Kategorien verwalten“ (gelöscht: „gelöscht“, ohne Ziel). Ein Klick auf eine
  ausgeblendete öffnet Kategorien verwalten. Der Knopf „decken“ deckt sie nicht.
- **F3** Ab 1024 px bis unter 1440 px darf der Kopf umbrechen: dann steht der Knopf zur Überziehung in einer zweiten
  Zeile unter dem Block, links bündig mit ihm. `‹ Monat ›`, Block und die drei Knöpfe rechts bleiben in der ersten Zeile.
- **F4** „decken“ steht nur, wenn Zu verteilen mindestens die Summe der überzogenen Kategorien der Liste deckt. Reicht es
  nicht, fehlt der Knopf (kein Teildecken). Rückgängig gilt für den ganzen Lauf wie bei Ausgleichen (ADR 0104).
- **F5** Die Überziehung erscheint in denselben Monaten wie heute die Zeilen (`toBeBudgetedNotes`): im laufenden Monat H
  und in H+1, sonst nicht.

### Stand im Code (2026-12-15)
- Kopf: `View.head`, `historyButton` (Icon-Knopf), `manageCategoriesButton` (`Button.ghostIconLabelFromMd`),
  `MonthView.monthStartButton` (Icon-Knopf mit `aria-expanded`, im vergangenen Monat unsichtbar statt weg),
  `MonthView.assignFigure` (Block samt Zeilen), `toBeBudgetedBlockView`, `Button.figureAction` (nutzt `SuccessFill`).
- Zeilen: `toBeBudgetedNotes` und `ynabToBeBudgetedHint` in `Components/Budget/Month.fs`, gezeigt über `figureNote`.
- Server: `BudgetMonth.MonthOverspent` und `PreviousMonthOverspent` (`src/Shared/Budgeting.fs`), gerechnet über
  `overspentByBb` und `overspentOf` (`src/Server/Budgeting/Domain.fs`, `MonthBalance.UncategorizedAvailable`), in den
  Monat getragen von `withOverspent` (`QueryHandlers.fs`). „Uncategorized“, ausgeblendete und gelöschte Kategorien
  fehlen in `BudgetMonth.Groups`, der Client kann die Summe deshalb nicht selbst aufteilen.
- Decken: `assignMany` mit `AssignDirection.FromToBeBudgeted` (`AssignManyRequest`, ADR 0104), im Client vorhanden für
  Ausgleichen (`Components/Budget/Balance.fs`, `State.assignManyCmdWith`).
- Sprung ins Kassenbuch: der Report nutzt `LedgerMsg (PresetFilters filters)` plus `NavigateTo Ledger`
  (`src/Client/State.fs`, `ShowDrillInLedger`, Filter aus `Reports.Types.ledgerFilters` mit Chip „Ohne Kategorie“ und
  Zeitraum des Monats).
- „Braucht dich“: `PanelOverview.needsYou`, `needsYouRowMsg`, `InspectorView`.
- Bausteine: `FilterPopover` (PC), `BottomSheet` (Handy), `Detail.overview*`-Zeilen.

## Acceptance criteria

### Daten vom Server
- [ ] `BudgetMonth` bekommt ein optionales Feld mit den Teilen der Überziehung für O(M) und eines für O(M−1), je:
      Betrag und Zahl der Buchungen ohne Kategorie im Monat, die überzogenen Kategorien außerhalb der Liste (Name,
      Betrag, ausgeblendet oder gelöscht). Überzogene Kategorien der Liste liest der Client aus `Groups`. `None` wie
      bei `MonthOverspent`. Die Playwright-Fixtures in `scripts/*.test.mjs` sind im selben Schritt mitgezogen,
      `scripts/remoting-roundtrip.test.mjs` bleibt grün.
- [ ] Domain-Test: Fall vom 15.12. (eine Buchung ohne Kategorie −152,91 €, zwei überzogene Kategorien −58,00 € und
      −5,00 €) ergibt Teile, deren Summe mit Kategorien der Liste −215,91 € ist (`MonthOverspent`). Dazu ein Fall mit
      einer ausgeblendeten Kategorie im Minus, die im Feld steht und mitzählt. Handler-Test über `bbMonthWith`.

### Kopf am PC (ab 1024 px)
- [ ] Reihenfolge: `‹ Monat ›`, Block Zu verteilen, 16 px Abstand, Knopf zur Überziehung (R1), freier Raum, rechts
      Historie, Kategorien, Monatserster. Ab 1440 px eine Zeile, darunter F3.
- [ ] Knopf zur Überziehung: Fläche `surface` (`#111128` der Skizze), Rand 1 px `border` (aufgeklappt `accent`),
      Radius 10 px, Höhe wie der Block (mindestens 56 px), Innenabstand 8 px oben und unten, 14 px links, 12 px rechts.
      Erste Zeile 14 px: Betrag Mono 600 in `error`, dahinter das Wort in `text-primary`; zweite Zeile 12 px
      `text-secondary`; rechts „›“ in `text-secondary`.
- [ ] Texte des Knopfs (reine Funktion mit Test je Fall unter .NET, ersetzt `toBeBudgetedNotes`):
      laufender Monat mit offener Überziehung „<Betrag> überzogen“ / „geht am 1. <Folgemonat> von Zu verteilen ab“;
      Folgemonat H+1 „darin <Betrag> aus <Monat>“ / „bis <letzter Tag>. im <Monat> deckbar“ (Skizze „bis 31.12. im
      Dezember deckbar“); laufender Monat nur mit Abzug aus dem Vormonat „<Betrag> aus <Vormonat> abgezogen“ /
      „<Vormonat> überzogen geblieben“; beides zusammen nach F1. Ohne Überziehung kein Knopf. Monatsnamen ohne Jahr,
      Beträge ohne Vorzeichen, über den Jahreswechsel richtig.
- [ ] Die grauen Zeilen unter dem Block und „YNAB: x“ entfallen ohne YNAB-Ziel. Mit YNAB-Ziel steht „YNAB: x“ weiter
      darunter wie heute (Rückbau von YNAB ist nicht Teil dieser Task).
- [ ] Historie, Kategorien und Monatserster stehen ab `md` mit Symbol und Text (Ghost Small, Symbol `text-secondary`,
      Text 14 px `text-primary`, 6 px Abstand), am Handy als Symbolknöpfe mit 48 px. `aria-label` enthält den
      sichtbaren Text, Monatserster behält `aria-expanded` und bleibt im vergangenen Monat unsichtbar statt weg.
- [ ] „Verteilen“ getönt (R2): Fläche `success` 20 %, Rand 1 px `success` 50 %, Schrift `success-soft`, halbfett;
      Maße wie heute (PC 36 px hoch, Handy 48 px). Neue Variante im Token-Layer statt `SuccessFill`, Kontrast der
      Schrift mindestens 4,5:1 (Wächter in `npm run test:scripts`).

### Erklärung (PC als Popover, Handy als Sheet)
- [ ] Ein Klick auf den Knopf öffnet am PC ein Popover unter dem Knopf (420 px breit, Fläche `surface-elevated`,
      Rand, Schatten, Radius 12 px, Innenabstand 18 px), am Handy ein Sheet. Esc, ✕ und ein Klick daneben schließen,
      der Fokus geht zurück auf den Knopf (Styleguide §7.8).
- [ ] Inhalt: Titel 17 px Display („215,91 € überzogen im Dezember“, „Darin … aus Dezember“, „… aus Dezember
      abgezogen“), darunter ein Satz 13 px (Handy 14 px) `text-secondary` mit dem Wortlaut der Skizze je Monat; im
      laufenden Monat nennt er den erwarteten Stand des Folgemonats („Stand heute stehen im Januar dann −137,21 € zu
      verteilen.“).
- [ ] Je Ursache eine Zeile mit Linie oben, mindestens 52 px (Handy 56 px): Name 14 px (Handy 15 px), darunter 12 px
      `text-secondary`, rechts Betrag Mono 600 in `error` und „›“. „Ohne Kategorie“ / „<n> Buchung(en) · im Kassenbuch
      Kategorie setzen“ öffnet das Kassenbuch über alle Konten mit Chip „Ohne Kategorie“ und dem Monat (Weg wie im
      Report). Jede überzogene Kategorie / „überzogen · Geld hineinlegen“ wählt sie mit Tab Geld im Modus Zuweisen wie
      „Braucht dich“. Ausgeblendete und gelöschte nach F2. Reihenfolge: ohne Kategorie, Kategorien der Liste in
      Listenfolge, ausgeblendete, gelöschte.
- [ ] Knopf „<Betrag> aus Zu verteilen decken“ (R3, F4): Hauptaktion im Akzent, 40 px (Handy 48 px), darunter 12 px
      `text-secondary` „deckt <n> Kategorien, Zu verteilen danach <Betrag>“. Er schickt einen `assignMany`
      `FromToBeBudgeted` mit je einer Zeile pro überzogener Kategorie der Liste über ihren Fehlbetrag. Danach
      „✓ <Betrag> in <n> Kategorien · Rückgängig“ in der Erklärung, Rückgängig nimmt den ganzen Lauf zurück. Lehnt der
      Server ab, steht rot „Nicht gedeckt: <Grund>“ über dem Knopf (Muster „Nicht verschoben“, budgeting-kyxjj), fehlt
      die Antwort, gelb wie bei Ausgleichen; kein Toast, solange die Erklärung offen ist. Nur im
      laufenden Monat. Reine Funktion für Sichtbarkeit und Zeilen mit Tests (genug, zu wenig, nur ausgeblendete,
      keine Kategorie überzogen).
- [ ] In H+1 und im laufenden Monat mit Abzug aus dem Vormonat steht statt „decken“ der Knopf „Zum <Vormonat> ›“
      (umrandet), er wechselt in den Vormonat.

### Handy (412 px)
- [ ] Kopfzeile wie heute mit drei Symbolknöpfen. Darunter der Block (Seitenrand 16 px), darunter mit 8 px Abstand der
      Knopf zur Überziehung über die volle Breite: Radius 12 px, mindestens 56 px hoch, erste Zeile 15 px, zweite 12 px.
      Beides scrollt mit, nur die Kopfzeile haftet.
- [ ] Sheet mit Griff, Titel, Satz, Ursachen, „decken“ (48 px) bzw. „Zum <Vormonat> ›“, ✕ mit 48 px.

### „Braucht dich“ (R4)
- [ ] Im laufenden Monat steht nach den überzogenen Kategorien eine Zeile „<n> Buchung(en) ohne Kategorie“ mit Betrag
      in `error` und „›“. Klick wie die Ursache „Ohne Kategorie“. `PanelOverview.needsYou` mit Test, auch dass die
      Zeile ohne solche Buchungen fehlt und im vergangenen Monat nicht steht.

### Abschluss
- [ ] Seite neben der Skizze verglichen (PC 1440 und 1024 px, Handy 412 px; Fälle beide Ursachen, nur Kategorien, nur
      ohne Kategorie, keine Überziehung; Monate Dezember, Januar als Folgemonat, Januar nach dem Ersten), Abweichungen
      nur die hier genannten; Screenshot-Vergleich im Outcome.
- [ ] Layout-Sweep: der bestehende Zustand mit Budget-Kopf ist um Überziehung mit offener Erklärung erweitert (PC und
      Handy), kein neuer Zustand; `npm run test:sweeps` grün.
- [ ] Styleguide: Budget-Kopf, Ausnahme „Verteilen“ (jetzt getönt) und die neuen Bausteine; /styleguide zeigt sie.
- [ ] README budgeting: **Offene Überziehung** (Anzeige im Kopf statt Zeilen), **Braucht dich**, **Zu verteilen**
      nachgezogen; `npm run check:readme-delta` endet mit Exit 0.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.
- [ ] Man versteht ohne Vorwissen, warum etwas überzogen ist und was zu tun ist. [human-eye]

## Notes
- Skizze freigegeben am 2026-12-15 (Antworten auf der orangen Notiz im Canvas). Dateien: nach einem Neustart aus dem
  Artifact lesen (`project/*.dc.html`); in dieser Sitzung liegen sie unter
  `/private/tmp/claude-501/s/121023646217/scratchpad/skizze-kopf/project/`. Screenshots je Ansicht legt der Conductor
  beim Start des work-Laufs dazu.
- Rechnung nicht ändern: Regel und Deckel aus budgeting-v7r2k (ADR 0107, Nachtrag 2026-12-15) bleiben. Die Erklärung
  sagt deshalb nur, dass Kategorisieren in eine Kategorie mit Rest oder Geld aus einer anderen Kategorie den Folgemonat
  hebt; Decken aus Zu verteilen senkt den laufenden Monat und lässt den Folgemonat gleich.
- Die Beispielzahlen der Skizze sind die vom 15.12.; Testdaten im Repo ohne echte Namen und Payees.
- Nach dem work-Lauf Punkte in die Prüfliste: Erklärung am Handy mit echter Überziehung, Breite bei 1024 px.

## Verifier note (iteration 1)

**REASONS**
- Von 768 bis 1023 px erscheint die Erklärung zweimal: `View.head` rendert ab 768 px den Kopf mit `OverspentView.overspentHead false`, der bei offener Erklärung das Popover anhängt (OverspentView.fs:200-213), und `View.view` rendert im Zweig `not isPanel` (unter 1024 px) zusätzlich `explanationSheet` (View.fs:408). Im Browser bei 800 und 900 px: zwei `[data-testid=budget-explanation]`, das Sheet über dem Popover (probe/w800.png). Verstößt gegen „am PC ein Popover, am Handy ein Sheet“ und ADR 0043 (genau eine Hülle). Der Sweep besucht nur 390, 412, 1024 und 1440 px.
- „Esc, ✕ und ein Klick daneben schließen, der Fokus geht zurück auf den Knopf“ hat keinen Browser-Test. T10 in `scripts/key-invariants.mjs` (`POPOVERS`) ist der passende Mechanismus, das Erklärungs-Popover fehlt dort.
- `Ledger.QueryHandlers.monthlyUncategorizedCount` und `getUncategorizedCountByMonthWith` (QueryHandlers.fs:1155-1182) sind neuer Produktionscode ohne Test; alle Tests ersetzen den Port durch Fakes. „Split mit mehreren Zeilen ohne Kategorie zählt einmal“ und „Monat ohne steht mit 0“ prüft nichts (Doktrin Punkt 3/4, Vorbild `getUncategorizedByMonthWith`).

**SUGGESTED_FIX**
Popover an `isPanel` (ab 1024 px), Sheet an alles darunter, je Breite genau eine Hülle. Eine Breite zwischen 768 und 1023 px in den Zustand `budget-kopf-bb-rechnet` aufnehmen. Erklärungs-Popover in `POPOVERS` (T10) eintragen. `monthlyUncategorizedCount` mit Tests für Split mit zwei Zeilen ohne Kategorie, Monat ohne Buchungen und kategorisierte Buchungen. Danach `./verify.sh` und `npm run test:sweeps`.

**ITERATION_HINT:** likely-fixable

Weitere Befunde (kein FAIL-Grund): Abweichungen 1 bis 5 und 8 vertretbar, 6 und 9 für die Prüfliste, 7 durch den Doppel-Render nicht haltbar. `Button.figureAction` nutzt `rounded-lg` (16 px im Theme), Skizze und Docstring sagen 8 px: „Verteilen“ wirkt wie eine Pille (älterer Fehler, crop-a.png gegen crop-b.png). Ein Klick daneben setzt den Fokus auf den Knopf zurück und nimmt ihn dem angeklickten Feld weg (Frage für Roman).

## Verifier note (iteration 2)

**REASONS**
- Regression bei 768 px durch das neue Raster: `View.head` (View.fs:217) setzt ab 768 px `grid grid-cols-[auto_auto_1fr_auto]`. Mit fünfstelligem Betrag (`budget-kopf-bb-rechnet`) ragt die Werkzeugspalte bis x=773, Monatserster wird abgeschnitten, 5 px seitliches Scrollen (Invariante 1, verif2/closed-768.png). Ab 780 px weg. Der Sweep besucht 768 px nicht.
- Das Sheet der Erklärung (unter 1024 px) schließt nicht mit Esc: die Seitentasten lassen Esc liegen (`LayerOpen`, Inspector.fs:131), `BottomSheet.view` hat keinen Esc-Handler. Verstößt gegen das Kriterium und §7.8 „Wann nicht“. Der README_DELTA-Satz zur **Offene Überziehung** behauptet Esc für beide Hüllen.
- Klick daneben ohne Fokus-Rückgabe widerspricht dem Wortlaut der Task (§7.8 regelt den Klick daneben nicht) und steht nicht in der Liste der Abweichungen.

**SUGGESTED_FIX**
Bei 768 px darf der Kopf nicht überlaufen (Raster erst ab passender Breite oder schrumpfende Spalten), 768 px in die Breiten von `budget-kopf-bb-rechnet`. Esc schließt das Sheet (Fokus zurück auf den Knopf), README_DELTA nach echtem Verhalten. Danach Gate, Sweeps, README-Gate.

**ITERATION_HINT:** likely-fixable

Weitere Befunde: Gründe aus Iteration 1 behoben (eine Hülle je Breite, T10, Tests für den Zähler). Unter 1440 px steht der Knopf zur Überziehung bei x=328, der Block bei x=332 (4 px Versatz zu „links bündig“, F3).

## Verifier note (iteration 3)

**REASONS**
- Kriterium „Knopf zur Überziehung: … Höhe wie der Block (mindestens 56 px)“ nicht erfüllt: `Button.overspentAction` setzt `min-h-14` (56 px), der Block Zu verteilen misst in jedem Kopf-Zustand 58 px (bei 768, 900, 1023, 1024, 1440 px gemessen). Ab 1440 px liegen die Unterkanten 2 px auseinander (ver3-probe/closed-1440.png). Die Skizze setzt `min-height: 58px` (Main.dc.html:63).
- Abweichung 11 im OUTCOME beruht auf der falschen Annahme, der Block sei 56 px hoch.
- Sonst behoben und grün: kein Überlauf von 412 bis 1440 px, eine Hülle je Breite, Esc/✕/Klick daneben mit Fokus zurück, Knopf und Block bündig, VERIFY: PASS, Sweeps 58/58, README-Gate Exit 0.

**SUGGESTED_FIX**
Knopf so hoch wie der Block (58 px, am besten aus einer gemeinsamen Quelle), Abweichung 11 streichen, Gate und Sweeps.

**ITERATION_HINT:** likely-fixable

## Salvage note

Eskaliert nach Iteration 3 (2026-12-16). Worktree und Branch bleiben: `/Users/romansachse/src/BudgetBuddy/.worktrees/budgeting-hv4t8` (`aw/budgeting-hv4t8`, enthält `main` mit design-system-n7q3d). Gesicherter Diff gegen `main`: `/Users/romansachse/src/BudgetBuddy/.agentheim/salvage/budgeting-hv4t8-escalated-iter3.patch`. Gesicherte Buchführung des Workers (README_DELTA, OUTCOME aus Iteration 3): `/Users/romansachse/src/BudgetBuddy/.agentheim/salvage/budgeting-hv4t8-escalated-iter3.bookkeeping.md`.

## Entscheidung Roman nach der Eskalation (2026-12-16)

„Nachbessern“: eine kurze Runde im selben Worktree, Knopf zur Überziehung auf die Höhe des Blocks (58 px aus gemeinsamer Quelle), danach ein neuer Verifier.

## Outcome

Umgesetzt nach der Skizze „Budget-Kopf: Überziehung erklären“ (Form „neben dem Block“, Verteilen „getönt“) mit R1 bis R4 und F1 bis F5.

**Server.** `BudgetMonth` trägt `MonthOverspentParts` und `PreviousMonthOverspentParts` (`OverspentParts`: Minus ohne Kategorie, Zahl der Buchungen ohne Kategorie, überzogene Kategorien mit Ort `OverspentListed`/`OverspentHidden`/`OverspentDeleted`, `src/Shared/Budgeting.fs`). Gerechnet rein in `Domain.overspentPartsOf`/`overspentPartsByBb` aus dem Stand der Kette, Name und Ort aus BBs Kategorienliste; `bbMonthWith` liest die Zahl der Buchungen ohne Kategorie nur für Monate mit einem Minus ohne Kategorie (`uncategorizedCountMonths`, neuer Port `RunningChainPort.LoadUncategorizedCounts` über `LedgerInputPort.UncategorizedCountByMonth` = `Ledger.QueryHandlers.getUncategorizedCountByMonth`, angeschlossen in `Api.liveLedgerInputPort`, Strukturwächter in `StructureGuardTests` nachgezogen). Die Teile nennen auch die Kategorien der Liste, weil der Client für den Vormonat keine `Groups` hat; für den gezeigten Monat liest der Client sie aus `Groups` (nach einem Decken schon mit dem neuen Stand). Tests: `BudgetWithoutYnabTests` (Fall vom 15.12. über `bbMonthWith`: −152,91 € mit 1 Buchung, Essen −58 €, Miete −5 €, Summe −215,91 € = `MonthOverspent`, im Januar dieselben Teile als Vormonat, Seite Dezember; ausgeblendete Kategorie im Minus steht in den Teilen, zählt mit und fehlt in `Groups`; `overspentPartsOf` mit gelöschter und unbekannter Kategorie). Fixtures in `scripts/*.test.mjs` und `scripts/layout-states.mjs` mitgezogen, `scripts/remoting-roundtrip.test.mjs` grün.

**Client, rein.** `src/Client/Components/Budget/Overspent.fs`: `overspentCase`/`overspentButton` (ersetzt `toBeBudgetedNotes`, F1, F5), `explanation` (Titel und Sätze nach der Skizze, zwei Abschnitte nach F1, erwarteter Stand des Folgemonats = Zu verteilen heute + O(H)), `causes` (Folge ohne Kategorie, Liste in Listenfolge, ausgeblendet, gelöscht; F2), `coverPlan` (F4, kein Teildecken), Lauf und Rückgängig (`update`, `Effect`, `undoRequest`, ADR 0104 Punkt 6). `PanelOverview.needsYou` mit `NeedsUncategorized` (R4). Seite: `ToggleExplanation`, `CloseExplanation`, `ExplanationMsg`, `CauseClicked`, `ExplanationGoToMonth` in `State.fs`; die Erklärung schließt bei Monatswechsel und jedem Weg hinaus; „Ohne Kategorie“ führt über `ShowUncategorizedInLedger` wie der Report ins Kassenbuch (alle Konten, Chip „Ohne Kategorie“, Monat, `src/Client/State.fs`). Bei offener Erklärung lassen die Tasten der Seite Esc liegen (`LayerOpen`). Tests: `src/Tests/LedgerMonthSumsTests.fs` (`monthlyUncategorizedCount`/`getUncategorizedCountByMonthWith`: Split mit zwei Zeilen ohne Kategorie zählt einmal, kategorisierte Buchung und Übertrag zählen nicht, Monat ohne Buchungen mit 0, ein Ladeaufruf über alle Monate, ohne Monat kein Aufruf); `src/Tests/OverspentClientTests.fs` (28 Fälle: Texte je Fall samt Jahreswechsel und Februar, Erklärung, Ursachen, decken genug/genau/zu wenig/nur ausgeblendete/keine Kategorie, Lauf, Ablehnung, fehlende Antwort, fremde Antwort, Antwort nach Schließen, Braucht dich mit/ohne/vergangen, Öffnen/Schließen/Monatswechsel, Ursachen-Ziele, Esc).

**Client, Sicht und DS.** `OverspentView.fs` (Knopf, Popover, Sheet), `Explanation.fs` (neu im DS: `popover`, `popoverHead`, `sentence`, `cause`, `sectionTitle`, `afterNote`, `returnFocus`), `Button.overspentAction`, `Button.headTool` (ersetzt `ghostIconLabelFromMd`), Variante `SuccessTint` statt `SuccessFill` mit Token `--color-distribute-fill` (#214b37, `success-soft` darauf 5,85:1, neuer Fall im Kontrast-Wächter). Kopf ab 768 px als Raster (`View.head`), F3 unter 1440 px. Die Erklärung steht ab 1024 px (`Viewport.isInspectorPanelViewport`, wie das Panel) als Popover, darunter als Sheet, je Breite genau eine Hülle (ADR 0043). Esc, ✕ und ein Klick daneben schließen Popover und Sheet, danach steht der Fokus auf dem Knopf (Sheet: `Explanation.escapeCloses`, weil `BottomSheet.view` Esc nicht hört). Unter 1440 px steht der Knopf zur Überziehung links bündig mit dem Block (beide 4 px eingerückt), bis 1023 px mit 4 px Spaltenabstand, damit der Kopf bei 768 px mit fünfstelligem Betrag nicht überläuft. Betrag und „›“ einer Ursache sind so groß wie ihr Name (Skizze `.mono` erbt), „Zum <Vormonat> ›“ ist am PC 40 px hoch. „Verteilen“ am PC mit Radius 8 px (`rounded-[8px]`, Skizze `border-radius: 8px`; vorher `rounded-lg` = 16 px im Theme), am Handy 10 px wie bisher. Styleguide: Inventar (Button, Explanation, Icons, Grün, Kontrast), Absatz Budget-Kopf, Ausnahme „Verteilen“; `/styleguide` zeigt `SuccessTint` im grünen Block und die drei `headTool`.

**Abweichungen von der Skizze oder Task, mit Grund** (je ein Punkt für die Prüfliste nach (b)):
1. Historie, Kategorien und Monatserster stehen erst ab 1280 px mit Text (Task: ab `md`). Mit fünfstelligem Zu verteilen passt die erste Kopfzeile bei 1024 px mit Texten nicht in die Breite (Sweep: 84 px seitliches Scrollen, Invariante 1, 4 und 13 in `budget-kopf-minus` und `budget-kopf-bb-rechnet`), F3 verlangt die drei Knöpfe dort in der ersten Zeile. Darunter nur Symbole.
2. Am Handy bleibt der Rand des Knopfs bei offenem Sheet `border` (die Skizze Handy setzt keinen Akzent; am PC offen `accent` wie in der Skizze).
3. „deckt 2 Kategorien, …“ nach dem Wortlaut der Task statt „deckt beide Kategorien“ der Skizze.
4. „decken“ behält den Glow der Hauptaktion (Styleguide: `Glow = false` außerhalb einer Karte verboten), die Skizze zeigt keinen Schatten.
5. Das Popover ist höchstens Fensterhöhe minus 12 rem hoch und scrollt darüber (bei 1024 px reichte die Erklärung mit zwei Abschnitten unter den Bildrand, Invariante 5).
6. Eine Kategorie der Liste im Abschnitt des Vormonats wird gewählt (Tab Geld, Zuweisen) und dann in den Vormonat gewechselt; die Skizze lässt das Ziel offen.
7. Von 768 bis 1023 px gilt dieselbe Ordnung wie bis 1439 px (Raster, Knopf zur Überziehung in der zweiten Zeile, Werkzeuge nur mit Symbol), mit 4 px statt 16 px Spaltenabstand (sonst 5 px Überlauf bei 768 px, Monat und Block stehen dadurch 8 px statt 20 px auseinander), und die Erklärung steht als Sheet; die Task regelt nur ab 1024 px.
8. Mit YNAB-Ziel steht wie heute das Menü ⋮ statt „Kategorien“ (die Skizze zeigt den Kopf ohne YNAB).
9. Der Satz „Das fehlt in Kategorien des <Monats>…“ steht wie in der Skizze auch, wenn nur Buchungen ohne Kategorie überzogen sind; der erwartete Stand des Folgemonats rechnet ohne Zuweisungen im Folgemonat.
10. Rand des Popovers `border` (#2a2a4a, nächster Token, Task: „Rand“), die Skizze hat #3a3a5c; Fläche `surface-elevated` (#1a1a36) nach der Task, die Skizze #16162e.
11. Mit dem fünfstelligen Betrag des Layout-Zustands bricht die zweite Zeile einer Ursache im Popover um (Zeile 65 px statt 52 px); mit den Zahlen der Skizze bleibt sie einzeilig.

**Vergleich mit der Skizze.** BB-Bilder derselben Zustände unter `/private/tmp/claude-501/s/109918918769/scratchpad/shots-hv4t8/` (`Main`, `Main1024`, `Handy`, je `-offen` und Fall `dez-beide-Ursachen`, `dez-nur-Kategorien`, `dez-nur-ohne-Kategorie`, `dez-keine-Überziehung`, `Januar--Folgemonat-`, `Januar--nach-dem-Ersten-`), Skizze unter `/private/tmp/claude-501/s/109918918769/scratchpad/skizze-kopf/screenshots/` mit denselben Namen. Gerendert mit `/private/tmp/claude-501/s/109918918769/scratchpad/render-bb-hv4t8.mjs` (Fallzahlen der Skizze, erfundene Namen). Abgleich: Reihenfolge, Knopf (Fläche, Rand, Radius, Zeilen, Farben, „›“), Popover (Breite, Titel, Satz, Ursachen-Zeilen, Knopf, Zeile darunter, „Zum Dezember ›“ umrandet), Sheet am Handy, Block mit getöntem „Verteilen“, Braucht dich mit „1 Buchung ohne Kategorie“ und F3 bei 1024 px stimmen; Abweichungen nur die oben genannten.

**Breiten-Prüfung Iteration 3.** Bei 390, 412, 768, 800, 900, 1023, 1024, 1280, 1439 und 1440 px mit fünfstelligem Betrag (`budget-kopf-bb-rechnet` und `budget-kopf-minus`, Skript `/private/tmp/claude-501/s/109918918769/scratchpad/probe-hv4t8.mjs`): kein seitliches Scrollen; genau eine Hülle (Sheet bis 1023 px, Popover ab 1024 px); Esc, ✕ und Klick daneben schließen, der Fokus steht danach auf `budget-overspent`; Knopf und Block links bündig unter 1440 px (x gleich). Berechnete Stile gegen die Skizze (`/private/tmp/claude-501/s/109918918769/scratchpad/probe2.mjs`): Knopf 58 px (Handy 56,5 px), Radius 10/12 px, Fläche #111128, Rand #2a2a4a, Innenabstand 8 12 8 14 (Handy 16), Zeile 1 14/15 px, Betrag Mono 600 #fd4f75, Zeile 2 12 px #a3a3bd; Popover 420 px, Radius 12 px, Innenabstand 18 18 16; Titel 17 px Space Grotesk 600; Satz 13/14 px #a3a3bd, Zeilenhöhe 1,5; „decken“ 40/48 px #28d6df; „Zum Dezember ›“ 40/48 px, Rand #6a6c86; „Verteilen“ Radius 8/10 px, Fläche #214b37, Schrift #78dc90, Rand success 50 %, 36/48 px.

**Höhe Iteration 4.** Knopf zur Überziehung und Block Zu verteilen haben am PC eine gemeinsame Höhe aus `Tokens.BudgetHead.rowMinHeight` (58 px, Skizze `min-height: 58px`), Monat und Werkzeuge daneben `BudgetHead.rowHeight` (58 px) und stehen auf der Mitte des Blocks. Gemessen (`/private/tmp/claude-501/s/109918918769/scratchpad/probe3.mjs`) bei 768, 900, 1023, 1024, 1280, 1439 und 1440 px: Block 58 px, Knopf 58 px (vorher 56 px laut Verifier), bei 1440 px gleiche Ober- und Unterkante, Mitte der Werkzeuge = Mitte des Blocks. Am Handy (390, 412 px) Block 70 px und Knopf 56,5 px, wie Handy.dc.html (Block `min-height: 70px`, Knopf `min-height: 56px`). Ein Browser-Test für diese Höhe entfällt nach Doktrin Punkt 5 (feste Designwerte stehen im Styleguide, nicht im Sweep).

**Gate.** `./verify.sh`: VERIFY: PASS (dotnet 7579 grün, node 470 grün). `npm run test:sweeps`: grün (Layout und Tasten). Regressionstests Iteration 3: `budget-kopf-bb-rechnet` läuft zusätzlich bei 768 px, mit dem Stand von Iteration 2 rot (Invariante 1: 773 > 768, Invariante 13), nach dem Fix grün; neuer T10-Eintrag „Budget: Erklärung zur Überziehung als Sheet“ bei 900 px, mit dem Stand von Iteration 2 rot („Esc schloss das Popover nicht“, beide Wege), nach dem Fix grün. Der Layout-Zustand `budget-kopf-bb-rechnet` ist um den Knopf mit offener Erklärung erweitert (PC und Handy, beide Abschnitte, ausgeblendet, gelöscht, ohne Kategorie) und läuft jetzt auch bei 900 px, kein neuer Zustand. Regressionstest Iteration 2: mit dem Stand von Iteration 1 bricht der Zustand bei 900 px ab (zwei `budget-explanation` sichtbar, Popover und Sheet), nach dem Fix grün. Das Popover steht in `POPOVERS` (T10, `scripts/key-invariants.mjs`): Tab erreichbar, Esc schließt nach Öffnen per Tastatur und nach Klick auf den Titel, der Fokus steht danach auf dem Knopf, bei 1024 und 1440 px; der Gegenbeweis zu T10 läuft über denselben Eintrag; `budgetHeadRow` prüft unter 1440 px die erste Zeile ohne die zweite (F3). Der Gegenbeweis zu Invariante 13 bricht den Block jetzt auch im Raster um (`grid-row-start: 2`). `LedgerKeyboardTests` nennt `DesignSystem/Explanation.fs` als Nutzer von `PageKeys.OnDocument` (nur Esc, nur ungenommen). `.claude/rules/skizze-abgleich.md` trägt dieselbe Frontmatter wie auf `main` (b325be7d), sonst war `claude-harness-check` rot.

**README-Delta.** `npm run check:readme-delta -- --bc budgeting --delta <delta>` endet mit Exit 0; ganz nachlesen: keine Einträge. Ersetzt: Zu verteilen, Budget-Seite (Kopf, Braucht dich, Verteilen getönt), Offene Überziehung; neu: Decken aus Zu verteilen.

Der Radius von „Verteilen“ ist ein fester Designwert, nach Doktrin Punkt 6 ohne eigenen Test (Styleguide und Skizze, Vergleichsbild).

**Für die Prüfliste.** Erklärung am Handy mit echter Überziehung; Breite bei 1024 px (zweite Zeile, nur Symbole rechts); die Abweichungen 1, 6 und 9; Frage an Roman: „Fokus nach Klick daneben beim angeklickten Feld lassen?“ (heute geht er nach der Task zurück auf den Knopf).
