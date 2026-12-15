---
id: budgeting-me13q
title: Budget-Panel ohne Auswahl mit Monatsübersicht und „Braucht dich“, Rückweg aus dem Detail, Gesamtvergleich mit der Skizze
status: done
type: feature
context: budgeting
created: 2026-12-14
completed:
depends_on: [design-system-001-styleguide, budgeting-px4n7, design-system-y63wj, budgeting-c9z7h, budgeting-xq9zb]
blocks: []
tags: [budget, frontend, skizze, panel, auswahl]
related_adrs: [0049, 0082, 0087]
related_research: []
prior_art: [budgeting-vksa6, budgeting-g8s3w, ledger-cnaz3, budgeting-m3x7f]
---

## Why
Roman am 14.12.2026 im Vergleich mit YNAB: am PC zeigt das Panel ohne Auswahl nur „Kategorie wählen“, viel Fläche
bleibt leer. Aus dem Detail einer Kategorie führt kein sichtbarer Weg zurück, nur Esc.

Diese Task ist der letzte Teil der Aufteilung vom 14.12.2026 (Liste in budgeting-c9z7h, Kopf und Monatserster in
budgeting-xq9zb, Bausteine in design-system-y63wj). Sie trägt auch den Vergleich der ganzen Budget-Seite mit der
Skizze.

## What
Vorlage ist die Skizze https://claude.ai/artifact/DTvgbWCXBrZ6ArsLUD1hQ5, Ansicht „Budget am PC, nichts gewählt“
(`Main.dc.html`, 1440 × 900), für den Gesamtvergleich auch „Budget am Handy“ (`Handy.dc.html`), Stufe „gedämpft“.
Den Rückweg zeichnet die Kassenbuch-Ansicht „Buchung gewählt“ (`KassenbuchPcDetail.dc.html`) mit „‹ Übersicht“.

Von Roman entschieden (14.12.2026):
- **Panel ohne Auswahl (PC)**: Monat, vier Summen (Zugewiesen, Aktivität, Verfügbar, Targets im Monat) und die Liste
  „Braucht dich“ (überzogen, fehlt, Targets prüfen), jede Zeile führt zur Kategorie oder Seite.
- **Rückweg aus dem Detail**: oben im Panel ein Knopf „‹ <Monat>“ (der gezeigte Monat), daneben ✕; Esc wie heute;
  ein zweiter Klick auf die gewählte Zeile wählt sie ab.
- Festlegung des Conductors (R2): **Targets im Monat** = Summe von `monthlyValue` (ADR 0082) über alle Targets, die
  weder pausiert noch deaktiviert sind. Grund: der Monatswert ist die vorhandene Rechnung der Targets-Prüfung,
  pausierte und deaktivierte verlangen in diesem Monat kein Geld.
- Festlegung des Conductors (R4): **„Braucht dich“ höchstens fünf Kategorien**, dann „Alle <n> mit Fehlbetrag ›“.
  Grund: am Monatsanfang fehlt vielen Kategorien Geld, das Panel bliebe sonst eine lange Liste.
- R6 (budgeting-c9z7h): überzogen und fehlt sind getrennt; „fehlt“ gilt nur ohne Minus. „Braucht dich“ folgt dem.

### Stand im Code
- Panel: `InspectorView.inspectorPanel` in der Hülle `Detail.panelWith` (`aria-label` „Kategorie“). Ohne Auswahl
  `emptyPanel`: `PanelHint` zeigt „Kategorie wählen“, `PanelLoading` ein Skeleton (Auswahl beim Laden), `PanelBlank`
  nichts (Ladefehler). Mit Auswahl: Name, „Gruppe · Monat“, Pin-Knopf, Tabs. **Kein ✕**; am PC schließt nur Esc
  (`Inspector.applyPageKey`, `ListKeys.ClearSelection`).
- `CloseInspector` setzt `Selected = None` und läuft als `MsgRoute.Leaves` (`State.fs`).
- `Inspector.selectCategory`: dieselbe Id ändert nichts. Pfeiltasten, `MonthStart.coverOverdrawn` und der Rückweg aus
  dem Kassenbuch nutzen sie; sie bleibt.
- `coverOverdrawn` wählt die erste überzogene Zeile mit `Tab = MoneyTab`, `syncMoneyTab`, `switchMode AssignMode`.
- `BudgetMonth` trägt keine Summen; `Shared.Budgeting.monthlyValue`, `isPaused`, `isDeactivated` gibt es.
- Aus budgeting-c9z7h: `listStatus` (überzogen, fehlt, nichts), `expandGroupOf`, Filter Fehlt ohne überzogene.
- Aus design-system-y63wj: `Detail.backRow`, `Stats.panelFigure`.
- Aus `MonthStart`: `CheckHints` (`HintsKnown n`, `HintsPending`, `HintsUnreadable`), `displayedMonthKind`.

## Acceptance criteria

### Panel ohne Auswahl (ab 1024 px)
- [ ] Ohne gewählte Kategorie und mit geladenem Monat zeigt `inspectorPanel` statt „Kategorie wählen“ von oben,
      Innenabstand 20 px oben und unten, 24 px seitlich, 20 px zwischen den Blöcken:
      1. der gezeigte Monat in der Display-Schrift 600, 18 px (`monthLabel`), darunter „Keine Kategorie gewählt“ 12 px
         `text-muted`;
      2. vier `Stats.panelFigure` in zwei Spalten, 12 px Abstand: „Zugewiesen“, „Aktivität“, „Verfügbar“, „Targets im
         Monat“; Zugewiesen, Aktivität, Targets im Monat in `text-primary`, Verfügbar nach Vorzeichen als Einzelbetrag
         mit Gewicht (über 0 `success`, unter 0 `error`, 0 `text-muted`; §2 „Praktische Konsequenzen“);
      3. Kopf „BRAUCHT DICH“ (Mono 10 px, gesperrt, `text-muted`, wie `ListRoles.groupHeader`), 8 px darunter die Zeilen;
      4. unten „Eine Kategorie in der Liste wählen, um Geld, Buchungen, Historie und Target zu sehen.“ 12 px
         `text-muted`.
      Hülle und `aria-label` bleiben.
- [ ] **Summen des Monats** als reine Funktion in `Month.fs` (etwa `monthTotals : BudgetMonth -> MonthTotals`):
      Zugewiesen, Aktivität, Verfügbar über alle Kategorien des Monats (unabhängig von Suche, Filter und Einklappen);
      Targets im Monat = Summe `monthlyValue` aller Kategorien mit Target, nicht pausiert, nicht deaktiviert, Arten ohne
      Monatswert zählen nicht. Ungerundet summiert, gerundet nur in der Anzeige (kein `Math.Round` im Client). Tests
      unter .NET je Regel: pausiert zählt nicht, deaktiviert zählt nicht, „alle 3 Monate“ zählt ein Drittel, Art ohne
      Monatswert zählt nicht, Filter und Suche ändern nichts.
- [ ] **Zeilen „Braucht dich“** als reine Funktion (etwa `needsYou : MonthKind option -> CheckHints -> BudgetMonth ->
      NeedsYouRow list`), Reihenfolge der Liste: zuerst jede überzogene Kategorie (`listStatus` = überzogen), immer alle;
      dann Kategorien mit „fehlt“, bis zusammen fünf Kategorie-Zeilen stehen; bleiben Kategorien mit „fehlt“ übrig, folgt
      „Alle <n> mit Fehlbetrag ›“ (n = Zahl des Filters Fehlt); zuletzt „Targets prüfen“, wenn die Zahl bekannt und über
      0 ist und der Monat nicht vergangen ist. Tests unter .NET: Reihenfolge, eine überzogene erscheint nicht als fehlt,
      pausiert ohne Minus erscheint nicht, Grenze fünf mit der Zeile „Alle …“ samt n, mehr als fünf überzogene stehen alle
      da, Targets prüfen nur mit bekannter Zahl über 0 und nicht im vergangenen Monat, leer ergibt [].
- [ ] **Aussehen einer Zeile:** Knopf über die volle Breite, 48 px hoch, 4 px seitlich, Linie 1 px `border-subtle`
      darunter; links der Name in `text-primary` 14 px, dahinter das Wort 12 px („überzogen“ in `error`, „fehlt“ in
      `attention`); rechts in Mono mit „ ›“: überzogen Verfügbar in `error` mit Minus, fehlt den Fehlbetrag in
      `attention`. „Targets prüfen“ ohne Wort, rechts „<n> ›“ in `attention`. „Alle <n> mit Fehlbetrag ›“ als Text in
      `text-secondary` ohne Betrag.
- [ ] **Was eine Zeile tut:** Kategorie-Zeile wählt die Kategorie mit Tab Geld im Modus Zuweisen (wie die erste Zeile bei
      „Überzogene decken“, ohne den Filter zu ändern) und klappt ihre Gruppe auf (`expandGroupOf`); „Targets prüfen“
      dispatcht `OpenTargetCheck`; „Alle … ›“ setzt den Filter Fehlt. Tests über das echte `update` unter .NET (Cmds mit
      `Client.Api` hinter Lambdas).
- [ ] **Nichts offen:** leere Liste zeigt unter dem Kopf „✓ Nichts offen“ in `text-secondary`.
- [ ] Ohne geladenen Monat bleibt das Panel leer wie heute (`PanelBlank`), mit Auswahl beim Laden das Skeleton. Beim
      Monatswechsel bleibt die Übersicht des alten Monats gedimmt (`monthChangeClass`). Steht „Minus ausgleichen“,
      ersetzt es das Panel wie heute. Unter 1024 px gibt es keine Übersicht.

### Rückweg aus dem Detail
- [ ] Mit gewählter Kategorie steht im Panel über dem heutigen Kopf (Name, „Gruppe · Monat“, Pin) `Detail.backRow` mit
      Beschriftung `monthLabel` des gezeigten Monats („‹ Dezember 2026“) und `closeLabel` „Detail schließen“. Beide
      Knöpfe dispatchen `CloseInspector`; danach zeigt das Panel die Übersicht.
- [ ] Esc schließt am PC wie heute.
- [ ] **Zweiter Klick:** ein Klick auf die schon gewählte Zeile (PC-Tabelle und Zeilen wie am Handy neben dem Panel)
      wählt ab und geht denselben Weg wie `CloseInspector` (auch `MsgRoute.Leaves`). Neue Nachricht für den Zeilenklick
      (etwa `CategoryRowClicked of Guid`), `SelectCategory` und `selectCategory` bleiben für Pfeiltasten, Rückweg und
      `coverOverdrawn`. Tests über das echte `update`: zweimal dieselbe Zeile ergibt keine Auswahl, A dann B ergibt B,
      der zweite Klick mit offener Eingabe im Tab Geld ergibt dasselbe Modell und dieselbe Route wie `CloseInspector`.
- [ ] Am Handy öffnet ein Tipp das Sheet wie heute; dort kommt kein Rückweg-Knopf dazu.

### Styleguide, README, Tests, Vergleich
- [ ] `standards/frontend/styleguide.md` §7.6 beim Budget: „Ohne Auswahl zeigt das Panel den Monat mit vier Summen und
      „Braucht dich“, mit Auswahl oben „‹ <Monat>“ und ✕ (`Detail.backRow`); ein zweiter Klick auf die gewählte Zeile
      wählt sie ab.“ §7.12 (Leerer Zustand) nennt das Budget-Panel als Ausnahme vom gedämpften Satz. §7.14 neue
      Ausnahme: „Das Panel der Budget-Seite ohne Auswahl hat wie die Skizze mehr Größen: Monat 18 px, Kacheln 12 px und
      17 px, Kopf „Braucht dich“ 10 px, Zeilen 14 px (budgeting-me13q).“
- [ ] **README_DELTA** `budgeting`: Bullets **Inspektor** und **Budget-Seite** (Panel ohne Auswahl, Rückweg, zweiter
      Klick), geprüft mit `npm run check:readme-delta -- --bc budgeting`, Prüfung 7 beachten („Kategorie wählen“).
- [ ] Browser-Wächter, die „Kategorie wählen“ oder das leere Panel erwarten (`scripts/category-detail.test.mjs`,
      `scripts/budget-page.test.mjs`, Tasten-Sweep), ziehen mit. Keine neuen Browser-Tests; Esc und Fokus nach dem
      Schließen deckt der Tasten-Sweep.
- [ ] **Layout-Sweep ohne neuen Zustand** (63 von 63): `budget` bei 1440 zeigt das Panel ohne Auswahl mit fünfstelligen
      Summen und „Braucht dich“ (Mock mit mindestens sechs Kategorien mit „fehlt“, damit die Zeile „Alle …“ steht);
      `budget-buchungen` oder `budget-historie-tab` bei PC-Breite zeigt die Zeile Rückweg über dem Kopf des Details.
      Kommentare nennen budgeting-me13q. `npm run test:sweeps` grün.
- [ ] **Ganze Budget-Seite neben der Skizze verglichen, Abweichungen nur die genannten (hier und in
      budgeting-c9z7h, budgeting-xq9zb, design-system-y63wj):** Screenshots von BB im Zustand der Skizze (PC 1440 ohne
      Auswahl, Handy 390 und 412) neben den Skizzen-Screenshots des Conductors, dazu PC mit gewählter Kategorie neben der
      Kassenbuch-Ansicht „Buchung gewählt“ für den Rückweg. Das Outcome nennt die Pfade und je Ansicht jede Abweichung
      mit der Task, die sie erlaubt.
- [ ] [human-eye] Die Übersicht im Panel hilft beim Öffnen der Seite, „Braucht dich“ ist mit echten Daten nicht zu lang
      (PC 1440, laufender Monat, Monatsanfang und Monatsmitte).
- [ ] `./verify.sh` mit `VERIFY: PASS`.

## Gilt weiter
- Inspektor mit Tabs Geld, Buchungen, Historie, Target, Pin-Knopf, Name und „Gruppe · Monat“; am Handy das Sheet mit
  Blättern zwischen Kategorien und Schließen-Knopf.
- Esc schließt am PC, Pfeiltasten wechseln die Kategorie, Enter und Tabs wie heute.
- Panel „Minus ausgleichen“ an der Stelle des Inspektors (budgeting-q8m4z).
- Offene Verschiebungen mit „Erneut senden“ im Panel und auf der Seite.
- Panel-Hülle `Detail.panelWith` (30 %, 380 bis 520 px, unter dem Seitenkopf).

## Abweichungen von der Skizze (mit Grund)
1. **Panel-Breite und Hülle** bleiben `Detail.panelWith`; die Skizze zeichnet 432 px von oben bis unten. Grund: §7.6
   Abweichung (c).
2. **„✓ Nichts offen“** und die Zeile **„Alle <n> mit Fehlbetrag ›“** zeigt die Skizze nicht (R4, Festlegung des
   Conductors). Prüflisten-Punkt nach (b).
3. **Rückweg im Budget** ist nicht gezeichnet; Form aus der Kassenbuch-Ansicht mit dem Monat statt „Übersicht“
   (Romans Entscheidung). Prüflisten-Punkt nach (b).
4. **Targets im Monat** rechnet nach `monthlyValue` (R2, Festlegung des Conductors); die Skizze zeigt nur eine Zahl.

## Notes
- Werte der Skizze: Panel Innenabstand 20/24 px, Abstand 20 px; Monat Display 18 px 600, Unterzeile 12 px `#8787a5`;
  Kacheln Fläche `#111128`, Rand `#1c1c38`, Radius 10 px, 12/14 px Innenabstand, Bezeichnung 12 px `#a3a3bd`, Wert Mono
  17 px 600, Verfügbar `#5be479`; Kopf „BRAUCHT DICH“ Mono 10 px, `.12em`, `#8787a5`; Zeilen 48 px, Linie `#1c1c38`,
  „überzogen“ und Betrag `#fd4f75`, „fehlt“ und Betrag `#cdb27a`; Hinweis unten 12 px `#8787a5`. Rückweg (Kassenbuch):
  36 px, Rand `#2a2a4a`, Schrift `#28d6df` 13 px, ✕ in `#a3a3bd`.
- Skizze: Quelltext unter `/private/tmp/claude-501/s/444968196774/scratchpad/skizze-final/` (kann nach einem Neustart
  fehlen; der Conductor legt die Dateien vor dem work-Lauf neu ab). Screenshots besorgt der Conductor vor dem work-Lauf.
  Die Skizze kommt nicht ins Repo, sie enthält echte Buchungen. Die Zustände dort sind Beispiele, keine Beträge oder
  Namen übernehmen.
- Schwester im Kassenbuch: ledger-dxxj7 (Panel mit Kontoübersicht, „‹ Übersicht“ mit demselben `Detail.backRow`, zweiter
  Klick nach demselben Muster).
- Geteilt am 14.12.2026 nach Romans Antworten R1 bis R7; die Abschnitte A bis D der früheren Fassung stehen jetzt in
  design-system-y63wj, budgeting-c9z7h und budgeting-xq9zb.
- Nachtrag Conductor, 14.12.2026: Screenshots und Quelltext der Skizze liegen dauerhaft unter
  `~/my_apps/budgetbuddy-dev/skizzen/auge-fuehren/` (`Main.png`, `Handy.png`, `KassenbuchPc.png`,
  `KassenbuchPcDetail.png`, `KassenbuchHandy.png`, je 2x, dazu die `.dc.html`). Das ersetzt frühere Sätze, die
  Screenshots fehlten. Außerhalb des Repos, weil die Skizze echte Buchungen zeigt; nichts davon ins Repo kopieren.

## Outcome

Das Budget-Panel zeigt ab 1024 px ohne gewählte Kategorie die Übersicht des Monats statt „Kategorie wählen“. Mit Auswahl steht über dem Kopf des Details der Rückweg „‹ <Monat>“ mit ✕. Ein zweiter Klick auf die gewählte Zeile wählt sie ab. `./verify.sh`: VERIFY: PASS (dotnet 7408, node 469). `npm run test:sweeps`: 57 von 57 grün.

**Reine Regeln**
- `monthTotals : BudgetMonth -> MonthTotals` in `src/Client/Components/Budget/Month.fs`: Zugewiesen, Aktivität und Verfügbar über alle Kategorien des Monats. Targets im Monat ist die Summe von `monthlyValue` aller Targets, die weder pausiert noch deaktiviert sind. Ungerundet summiert.
- Neue Datei `src/Client/Components/Budget/PanelOverview.fs` (nach `MonthStart.fs`, wegen `CheckHints`):
  - `NeedsYouRow` (`NeedsOverdrawn`, `NeedsMissing`, `NeedsAllMissing n`, `NeedsTargetCheck n`), `needsYou kind hints month`, `needsYouOf model`.
  - `selectNeedsYouCategory`: wählt mit Tab Geld im Modus Zuweisen und klappt die Gruppe auf (`expandGroupOf`, hat damit seinen Aufrufer). Der Filter bleibt. Während eines Monatswechsels tut die Funktion nichts, wie `coverOverdrawn`.
- `Inspector.rowClickMsg`: ein Klick auf die gewählte Zeile ergibt `CloseInspector`, sonst `SelectCategory`.

**Nachrichten**
- `CategoryRowClicked of Guid`: `update` übersetzt sie vor allem anderen über `rowClickMsg`, damit Modell und Route genau denen von `CloseInspector` bzw. `SelectCategory` gleichen.
- `NeedsYouCategoryClicked of Guid`: Route `Leaves`, schließt „Minus ausgleichen“ wie `SelectCategory`.
- `SelectCategory` und `selectCategory` bleiben unverändert (Pfeiltasten, Rückweg, `coverOverdrawn`).
- „Targets prüfen“ dispatcht `OpenTargetCheck`, „Alle …“ dispatcht `SelectFilter MissingOnly`.

**View**
- `InspectorView.emptyPanel` hat jetzt `PanelOverview of BudgetMonth` statt `PanelHint`: ohne Auswahl mit Monat (auch beim Monatswechsel gedimmt über `monthChangeClass`). Ohne Monat oder nach einem Fehler gilt `PanelBlank`, beim Laden mit Auswahl das Skeleton.
- `overviewView`: Hülle und `aria-label` „Kategorie“ bleiben.
- `Detail.backRow (monthLabel month.Month) "Detail schließen"` steht über Name, „Gruppe · Monat“ und Pin. Beide Knöpfe dispatchen `CloseInspector`.
- `MonthView.fs`: die PC-Zeile (`tr`) und die Zeilen wie am Handy dispatchen `CategoryRowClicked`. Der Namensknopf `Button.listName` in der PC-Zeile dispatcht nichts mehr, sein Klick (auch per Enter) steigt zur Zeile auf. Sonst hätte ein Klick auf den Namen zweimal geschaltet.
- Am Handy hat das Sheet keinen Rückweg.

**DS**
- `src/Client/DesignSystem/Detail.fs`: `budgetOverview`, `budgetOverviewHead`, `panelFigures`, `needsYouSection`, `NeedsYouTone`, `needsYouCategoryRow`, `needsYouCheckRow`, `needsYouAllRow`, `needsYouNothing`.
- `src/Client/DesignSystem/Money.fs`: `panelFigureValue` (neutral), `availableFigureClass` und `availableFigure` (über 0 `success`, 0 `text-muted`, unter 0 `error`, Ton aus `availableTone`). Damit ist die offene Kann-Notiz zu `Stats.panelFigure` (roher Inhalt) entschieden.
- `/styleguide`: die Karte Stats zeigt `panelFigure` mit den neuen Money-Bausteinen in drei Tönen. Neue Karte „Budget: Übersicht im Panel“ (`components-detail-budget-overview`).

**Styleguide** `standards/frontend/styleguide.md`:
- §7.6 Satz zum Budget wie in der Task.
- §7.12 nennt das Budget-Panel als Ausnahme.
- §7.14 Ausnahme im Wortlaut der Task.
- §5 Zeilen Detail, Money und Stats nennen die neuen Bausteine.

**Tests**
- `src/Tests/BudgetPanelOverviewTests.fs`, 20 neue Tests:
  - Summen: ungerundet, pausiert, deaktiviert, ein Drittel bei 3 Monaten, Art ohne Monatswert, Filter/Suche/Einklappen ändern nichts, leer.
  - „Braucht dich“: Reihenfolge, überzogen statt fehlt, pausiert ohne Minus fehlt, Grenze fünf mit „Alle 6“ samt Zahl des Filters, genau fünf ohne „Alle“, sechs überzogene alle, Targets prüfen nur mit bekannter Zahl über 0 und nicht im vergangenen Monat, leer.
  - Klicks über das echte `update`: Zeile wählt mit Tab Geld und Zuweisen und klappt auf, Filter bleibt, nichts im Monatswechsel, `OpenTargetCheck` und Filter Fehlt.
  - `emptyPanel` in jedem Zustand.
  - Zweiter Klick: zweimal dieselbe Zeile, A dann B, mit offener Eingabe im Tab Geld dasselbe Modell und dieselbe Meldung wie `CloseInspector`, gespeicherte Eingabe.
- Angepasst: `BudgetPageTests` („Das Panel zeigt ohne Auswahl die Übersicht …“).
- Keine neuen Browser-Tests.

**Sweeps** ohne neuen Zustand (63 bleiben), `scripts/layout-states.mjs`:
- Die Fixture gibt Kategorie 25 bis 30 einen Fehlbetrag.
- `budget` wartet ab 1024 px auf die Summe „14.245,67 €“ und „Alle 7 mit Fehlbetrag“ im Panel.
- `budget-buchungen` wartet am PC auf „‹ November 2026“.
- Kommentare nennen budgeting-me13q.

`scripts/key-invariants.mjs`, T1/T2: der Klick auf die zweite Zeile entfällt, wenn sie schon gewählt ist. Sonst wählte der Klick im Gegenbeweis T2 (Doppelschritt) jetzt ab, und der Gegenbeweis schlug falsch an. Der Tasten-Sweep deckt Esc und den Fokus nach dem Schließen weiter. „budget @ 900“: das Warten auf das Panel gilt erst ab 1024 px.

**Hinweis zum Gate:** Im ersten Lauf von `./verify.sh` war ein fremder Test rot („Der Saldo zum Monatsende zählt alle Konten …“, Kassenbuch SQLite). Einzeln ist er grün, und im zweiten vollen Lauf war er auch grün. Vermutlich ein Flake in der geteilten In-Memory-DB, nicht von dieser Task berührt.

**Vergleich mit der Skizze** (`~/my_apps/budgetbuddy-dev/skizzen/auge-fuehren/Main.png`, `Handy.png`, `KassenbuchPcDetail.png`). BB-Screenshots, 2x:
- PC 1440 ohne Auswahl: /private/tmp/claude-501/s/247924101962/scratchpad/budgeting-me13q/bb-pc-1440-nichts-gewaehlt.png
- PC 1440 mit gewählter Kategorie (Rückweg): /private/tmp/claude-501/s/247924101962/scratchpad/budgeting-me13q/bb-pc-1440-kategorie-gewaehlt.png
- PC 1440 nach dem zweiten Klick auf „Urlaub“: /private/tmp/claude-501/s/247924101962/scratchpad/budgeting-me13q/bb-pc-1440-zweiter-klick.png
- Handy 390: /private/tmp/claude-501/s/247924101962/scratchpad/budgeting-me13q/bb-handy-390.png
- Handy 412: /private/tmp/claude-501/s/247924101962/scratchpad/budgeting-me13q/bb-handy-412.png

Abweichungen je Ansicht:
- PC ohne Auswahl:
  - Hülle und Breite des Panels: Task Abweichung 1.
  - Zeile „Alle 7 mit Fehlbetrag ›“ (hier mit den Daten der Fixture), „✓ Nichts offen“ nur auf `/styleguide`: Task Abweichung 2.
  - Targets im Monat nach `monthlyValue`: Task Abweichung 4.
  - „Targets prüfen“ fehlt in diesem Bild, weil die Fixture „✓ Targets geprüft“ hat; die Zeile zeigt `/styleguide`. Das sind Daten.
  - Ein langer Name kürzt mit Ellipse und `title` vor „fehlt“. Die Skizze hat nur kurze Namen.
  - Kopf und Liste: Abweichungen aus budgeting-c9z7h und budgeting-xq9zb (Kopf rechts mit Icon-Knöpfen nach px4n7, Leiste Monatserster mit „Ausblenden“, Gruppenname gekürzt). Monat, Kacheln, Kopf „BRAUCHT DICH“, Zeilen und Hinweis stehen wie in der Skizze.
- PC mit Auswahl neben `KassenbuchPcDetail.png`: „‹ November 2026“ statt „‹ Übersicht“ (Task Abweichung 3). Form wie im Kassenbuch (36 px, Rand, Akzent, ✕ rechts). Die übrige Panel-Ordnung (Name, „Gruppe · Monat“, Pin, Tabs) bleibt nach „Gilt weiter“.
- Handy 390 und 412 neben `Handy.png`: von dieser Task unverändert. Abweichungen nur aus budgeting-c9z7h und budgeting-xq9zb (Kurzform des Kopfs, Block als eigene Zeile, Liste randlos).

**Prüfliste (b), vom Worker entschieden** (Bild: Skizze `Main.png` neben `bb-pc-1440-nichts-gewaehlt.png`):
1. Wert in `Stats.panelFigure`. Vorher roh. Jetzt `Money.panelFigureValue` (neutral) und `Money.availableFigure` (Ton aus `availableTone`: `success` / `text-muted` / `error`). Grund: offene DS-Notiz und Farbe aus §2 an einer Stelle.
2. Kopf „BRAUCHT DICH“ 10 px über `ListRoles.groupHeader` (600, 0,16 em). Die Skizze zeigt 0,12 em ohne Gewicht, das Kassenbuch hat 11 px (b1 in ledger-rd7gb). Grund: die Task nennt „wie `ListRoles.groupHeader`“.
3. Betrag rechts in einer Zeile 14 px Mono (die Skizze gibt keine Größe an, Grundschrift 14 px).
4. Eine Zeile in „Braucht dich“ tut während eines Monatswechsels nichts (wie „Überzogene decken“). Grund: sie stammt aus dem alten Monat.
5. „Targets prüfen“ steht ohne bekannte Monatsart nicht da (nur „nicht vergangen“ war vorgegeben).
6. Der Monat in der Übersicht ist kein Heading (`h2` bleibt der Name der Kategorie). Grund: Tasten-Sweep und Screenreader lesen das `h2` als gezeigte Kategorie.
7. Der Namensknopf in der PC-Zeile dispatcht nicht mehr selbst. Grund: Name und Zeile hätten sonst zweimal geschaltet.

[human-eye] bleibt für Roman (Prüfliste (a)): Übersicht beim Öffnen der Seite, Länge von „Braucht dich“ mit echten Daten (PC 1440, Monatsanfang und Monatsmitte).

**README_DELTA**: `npm run check:readme-delta -- --bc budgeting --delta <datei>` endet mit Exit 0. Prüfung 7 ohne Treffer („Kategorie wählen“ stand nicht in der README). Ganz nachlesen: keine Einträge. Ersetzt: **Budget-Seite** (Panel ohne Auswahl, zweiter Klick, `expandGroupOf` angeschlossen) und **Inspektor** (Esc, Rückweg). Keine Handänderungen.
