---
id: budgeting-hv4t8
title: Budget-Kopf nach der Prüfliste vom 15.12., Überziehung mit Grund und nächstem Schritt statt grauer Zeilen, „Verteilen“ gedämpfter, Historie und Monatserster am PC beschriftet
status: backlog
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
