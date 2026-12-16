---
id: factsheets-zpdet
title: "Steckbriefe verzahnen: Zeile im Budget-Inspektor zum Steckbrief (einer, mehrere, keiner), vom Steckbrief zur Kategorie im Budget und zu ihren Buchungen im Kassenbuch, Rückweg an den Ausgangspunkt"
status: done
type: feature
context: factsheets
created: 2026-12-14
completed:
depends_on: [design-system-001-styleguide, factsheets-rxszj]
blocks: []
tags: [steckbrief, frontend, budget, kassenbuch, navigation]
related_adrs: [0116, 0087]
related_research: []
prior_art: [factsheets-rxszj, factsheets-aa7y2]
---

## Why
Entschieden ist die Navigation in beide Richtungen: Kategorie, Steckbrief, Buchungen (Vision, Revision 2026-12-14).
Ohne die Sprünge ist die Übersicht eine Insel, und im Budget sieht man nicht, dass es zu einer Kategorie einen
Steckbrief gibt.

## What
**Vorlage ist die freigegebene Skizze** (Roman 2026-12-15): https://claude.ai/artifact/6i7bi28thGbaACxkyKgtCW, Artboard
„Budget-Inspektor“. Datei `/private/tmp/claude-501/s/523154514984/scratchpad/skizze-steckbriefe/project/Inspektor.dc.html`,
Screenshot `/private/tmp/claude-501/s/523154514984/scratchpad/skizze-steckbriefe/screenshots/Inspektor.png`. Für die
Gegenrichtung `Main-sammeltopf-gewaehlt.png` (PC-Panel) und `HandyDetail.png` (die beiden Zeilen unter den Feldern).
Ältere Skizze als Artifact: Fehlt der Scratchpad zur Zeit des Baus, liest der Conductor das Artifact neu und gibt
Worker, Verifier und `review-design` die neuen Pfade mit (CLAUDE.md, Ablauf).

### Budget zum Steckbrief (Inspektor, PC-Panel und Handy-BottomSheet)
- Eine Zeile zwischen Kopf (Name, „<Gruppe> · <Monat>“, Anpinnen) und Tabs, kein fünfter Tab. Die Tabs und die feste
  Höhe des Panels bleiben, der Inhalt unter den Tabs wird um Zeile und Abstand kürzer (Skizze: 50 px).
- Gezählt werden die Steckbriefe der Kategorie, die nicht beendet sind.
- Genau ein Steckbrief: Ausweis-Symbol 16 px, Anbieter (ein freier Steckbrief ohne Anbieter heißt wie seine
  Kategorie), rechts der Termin kurz, „›“. Führt zum Steckbrief, gewählt im Panel der Seite Steckbriefe (am Handy im
  Sheet).
- Termin kurz, aus `Shared.Factsheets.Deadline` des Lesemodells: `CancelBy` „kündigen bis 31.12.“, in den nächsten
  30 Tagen in `warning` (dieselbe Schwelle wie die Seite Steckbriefe); `CancelAnytime` „jederzeit kündbar“;
  `EndsOn` „endet 31.01.“; `ExpiredOn` „abgelaufen“; `NoDeadline` ohne Text rechts. Das Jahr fehlt im laufenden
  Kalenderjahr und steht sonst dabei („kündigen bis 02.03.2027“).
- Mehrere: „N Steckbriefe: <Anbieter>, <Anbieter>“ und „›“. **Entschieden beim Verfeinern** (Roman 2026-12-16, die
  Skizze sagt „Übersicht, gefiltert“, einen Filter nach Kategorie hat die Seite nicht): führt zur Übersicht der
  Steckbriefe ohne Filter und Sortierwechsel, die zum Sammeltopf der Kategorie scrollt und ihn kurz hervorhebt. Kein
  neuer Filter.
- Keiner: „+ Steckbrief anlegen“ (gestrichelter Rand, Akzent). Öffnet „Neuer Steckbrief“ mit vorbelegter Kategorie
  (derselbe Weg wie „+ Steckbrief“ im Eingangskorb). Ist die Kategorie als „Keiner nötig“ markiert (factsheets-aa7y2),
  fehlt die Zeile. Eine Kategorie, an der nur beendete Steckbriefe hängen, zählt als keiner (Anbieterwechsel: der
  neue Vertrag wird angelegt). **Entschieden beim Verfeinern**, die Skizze lässt es offen.
- Ist die Kategorie keine, an die ein Steckbrief darf (Art nicht `Normal`, in YNAB gelöscht, nicht in BBs Liste),
  fehlt die Zeile.
- Höhe der Zeile 40 px am PC, 48 px am Handy. Fläche wie `bg-card`, Radius 8.
- Die Auswahl des Falls (einer mit Termin, mehrere, keiner, keine Zeile) und der kurze Termintext sind reine
  Funktionen aus Kategorie-Id, Lesemodell und Berliner „heute“, mit Tests unter .NET.

### Daten für die Zeile
- Der Inspektor liest kein eigenes Endpoint: Die Wurzel liest beim Betreten der Budget-Seite
  `FactsheetApi.getFactsheetOverview` (dasselbe Lesemodell wie die Seite Steckbriefe) und reicht der Budget-Ansicht
  die fertige Zeile je Kategorie herein. `budgeting` bekommt keine Abhängigkeit auf `factsheets` im Modell (Context
  Map), die Kategorie kennt ihre Steckbriefe nicht.
- Solange das Lesemodell lädt, hält der Inspektor den Platz der Zeile frei (Skeleton in ihrer Höhe), damit Tabs und
  Inhalt beim Eintreffen nicht springen. Scheitert das Lesen, fehlt die Zeile, ohne Meldung; Tabs und Knöpfe bleiben
  in jedem Zustand bedienbar.

### Steckbrief zur Kategorie und zu den Buchungen
- Im Detail eines Steckbriefs (PC-Panel und Handy-Sheet) unter den Feldern die beiden Zeilen der Skizze, je 48 px am
  Handy, im Panel wie in der Skizze.
- „Kategorie „<Name>“ im Budget ›“: Budget-Seite im laufenden Monat, Inspektor offen auf der Kategorie, Tab Geld. Nach
  dem vorhandenen Muster `EntryAction` der Budget-Seite (Vorbild `OpenPinnedFromOverview`, budgeting-w9yt4). Fehlt der
  Name der Kategorie im Lesemodell (nicht in BBs Liste), fehlt die Zeile.
- „Buchungen der Kategorie ›“: das Kassenbuch, alle Konten, gefiltert nur auf die Kategorie (vorhandener Filter
  `Filters.CategoryIds`, Weg wie der Drill der Reports über `PresetFilters`), ohne Zeitraum, also über alle Monate.
  Für die Frage „wird das noch abgebucht“ zählt der Blick über mehrere Monate; der Tab Buchungen im Inspektor zeigt
  nur einen. **Entschieden beim Verfeinern** (die Skizze lässt es offen).

### Rückweg
**Entschieden beim Verfeinern** (Roman 2026-12-16): Knopf und Geste. Heute haben die Orte Budget, Kassenbuch und
Steckbrief kein „Zurück“ (`Types.backTarget` liefert dort `None`, nur Einstellungen und Styleguide haben eins); das ist
neu und steht nicht in der Skizze.
- Nach einem Sprung dieser Task steht im Kopf der Zielseite ein Zurück-Knopf mit dem Namen des Ausgangspunkts:
  „‹ Budget“ oder „‹ Steckbriefe“. Gebaut als Variante von `PageHeader.backButtonFor` (heute fester Text „Zurück“),
  die den Namen statt „Zurück“ zeigt, sonst gleiche Klassen; `aria-label` aus `backLabel` („Zurück zum Budget“).
  Eintrag im Komponenten-Inventar des Styleguides.
- Die Sprünge sind ein Stapel: Budget, Steckbrief, Buchungen zeigt im Kassenbuch „‹ Steckbriefe“, von dort zurück
  „‹ Budget“. Jeder Tipp geht einen Schritt zurück. Ein Tipp in der Navigation (Seitenleiste, Leiste am Handy) leert
  den Stapel, der Knopf verschwindet.
- Die Zurück-Geste am Handy und Browser-Zurück führen an dieselbe Stelle wie der Knopf: Jeder Sprung legt einen
  Eintrag im Verlauf an (kein `replace`), und der Knopf geht über den Verlauf zurück, damit Knopf und Geste nicht
  auseinanderlaufen. Vorbild für Verlauf und Esc ist der Weg Budget, Buchung, zurück (`[flow:budget-zur-buchung]`,
  infrastructure-b3t9k, infrastructure-jc1y1).
- Zurück steht der Ausgangspunkt wieder da: im Budget derselbe Monat, Inspektor (am Handy das Sheet) offen auf der
  Kategorie mit demselben Tab; auf der Seite Steckbriefe derselbe Steckbrief gewählt, dieselbe Sortierung und
  derselbe Filter nach Art.

## Acceptance criteria
- [ ] Inspektor und Detail des Steckbriefs neben der Skizze verglichen (PC und 412 px, gemessen nach
      `.claude/rules/skizze-abgleich.md`, Abschnitt „Ältere Skizzen als claude.ai-Artifact“), Abweichungen nur die in
      dieser Task genannten oder mit Grund im Outcome.
- [ ] Reine Funktion für die Zeile, Tests unter .NET: ein laufender Steckbrief mit Anbieter und kurzem Termin, ein
      freier ohne Anbieter mit dem Namen der Kategorie, zwei laufende als „2 Steckbriefe: A, B“, keiner als „+ Steckbrief
      anlegen“, nur beendete als keiner, „Keiner nötig“ ohne Zeile, nicht anheftbare Kategorie ohne Zeile.
- [ ] Reine Funktion für den kurzen Termin, Tests unter .NET: je Fall von `Deadline` der Text, `warning` genau bis
      30 Tage, Jahr nur außerhalb des laufenden Kalenderjahrs.
- [ ] Jeder Sprung landet am richtigen Ziel, geprüft im Client-`update` unter .NET: Steckbrief gewählt, Übersicht mit
      Ziel Sammeltopf, „Neuer Steckbrief“ mit vorbelegter Kategorie, Budget im laufenden Monat mit offenem Inspektor auf
      der Kategorie, Kassenbuch mit genau `CategoryIds = [Kategorie]` und ohne Zeitraum.
- [ ] Stapel des Rückwegs im Client-`update` unter .NET als Aufzählung der Reihenfolgen (Sprung, Sprung, Zurück,
      Navigation, Browser-Zurück) mit eigenem Orakel (Test-Doktrin Punkt 20): Name im Knopf, Ziel, leerer Stapel nach
      Navigation.
- [ ] Zurück stellt den Ausgangspunkt wieder her (Monat, Kategorie, Tab im Budget; gewählter Steckbrief, Sortierung,
      Filter nach Art auf der Seite Steckbriefe), geprüft unter .NET.
- [ ] Scheitert oder dauert das Lesen der Steckbriefe, bleiben Tabs und Knöpfe des Inspektors bedienbar; bei
      Fehler fehlt die Zeile. Geprüft unter .NET (Zustand der Zeile je `RemoteData`).
- [ ] Kein Sprung beim Nachladen der Zeile: ein bestehender Zustand des Inspektors in `scripts/layout-states.mjs`
      wird um das Eintreffen des Lesemodells mit einem Steckbrief erweitert (Invariante 9), kein neuer Zustand.
- [ ] Browser-Test für den Weg Budget, Steckbrief, Buchungen und zweimal zurück am Handy unter einem neuen Flow
      `[flow:steckbrief-verzahnt]` mit Zeile in `FLOWS` (`[flow:steckbrief]` ist vergeben). Das Scrollen zum
      Sammeltopf, falls nur im Browser prüfbar, unter `[scroll]`.
- [ ] Variante des Zurück-Knopfs im Styleguide-Inventar und auf `/styleguide` eingetragen.
- [ ] `npm run test:sweeps` grün, `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Freigabe der Skizze: Roman 2026-12-15. Rückweg „Knopf und Geste“ und „Mehrere scrollt zum Sammeltopf“: Roman
  2026-12-16 beim Verfeinern.
- Der Inspektor hat heute die Tabs Geld, Buchungen, Historie und Target mit fester Höhe (budgeting-g8s3w).
- Vorbilder im Code: `OpenPinnedCategory` und `EntryAction.OpenPinnedFromOverview` (Sprung ins Budget mit offenem
  Inspektor), `ReportsMsg OpenDrill…` mit `Ledger.PresetFilters` (Sprung ins Kassenbuch mit Filter), `Types.backTarget`
  und `backLabel` (Namen der Ziele), `PageHeader.backButtonFor`.
- Nach dem Bau Punkte in der Prüfliste: Budget am Handy und am PC mit einem, mehreren und keinem Steckbrief, der
  Zurück-Knopf auf Steckbriefe und Kassenbuch (a). Dazu als (b): Buchungen über alle Monate, nur beendete zählen als
  keiner, kurzer Termintext je Fall, Skeleton während des Ladens.

## Verifier note (iteration 1)
REASONS:
- Check 5 (README_DELTA gegen das Verhalten in der Produktion): Im Bullet **Sprünge zwischen Budget, Steckbriefen und Kassenbuch** ist „Ein Tipp in der Navigation leert den Stapel.“ für die Konten der Seitenleiste falsch. `View.fs` `sidebarAccounts` schickt `OpenLedgerAccount`; `State.fs:1229-1237` navigiert von jeder Seite mit `NavigateTo Ledger` und leert `Linking.Jumps` nie. Nur `NavigateFromMenu` leert, und das schicken nur Orte, Marke und Zahnrad. Das OUTCOME nennt es als Abweichung 9, die README sagt das Gegenteil.
- Gegen die Task: „Ein Tipp in der Navigation (Seitenleiste, Leiste am Handy) leert den Stapel, der Knopf verschwindet“. Die Konten gehören zur Seitenleiste (Styleguide, Navigation, Abschnitt Konten). Der Grund „sie wechseln nur das Konto im Kassenbuch“ stimmt nicht, von Budget oder Steckbriefen navigieren sie ins Kassenbuch. Die Aufzählung des Stapels in `FactsheetsLinkingTests.fs` kennt nur Schritte `Menu`, der Weg ist ungetestet.
- Check 5, zweiter Satz: **Zeile im Kategorie-Detail** sagt „Keiner, auch nur beendete: „+ Steckbrief anlegen““ und „Ohne Zeile: „Keiner nötig“, eine Kategorie, an die kein Steckbrief darf, oder ein gescheitertes Lesen.“ Eine in BB deaktivierte Kategorie ohne Steckbrief darf einen tragen (`anchorCategoryIds` in `src/Server/Factsheets/QueryHandlers.fs`), bekommt aber keine Zeile, weil `overviewOf` deaktivierte nicht in den Eingangskorb nimmt und `inspectorRowOf` dann `NoRow` liefert. Im Budget stehen solche Kategorien bei Aktivität oder verfügbarem Betrag. Die README verspricht „+ Steckbrief anlegen“, die Produktion zeigt nichts. Abweichung 8 im OUTCOME, nicht in der README.
- Sonst sauber: `./verify.sh` VERIFY: PASS (dotnet 7649, node 527), `npm run test:sweeps` 62/62, `check:readme-delta` Exit 0, Skizzenabgleich hält, Abweichungen 1 und 2 plausibel, kein `.agentheim/`-Pfad, Umfang passt.
SUGGESTED_FIX: Entweder die Konten der Seitenleiste leeren den Stapel wie in der Task (`OpenLedgerAccount` aus der Seitenleiste über den leerenden Weg, Schritt „Konto tippen“ in die Aufzählung), oder das Verhalten bleibt und der README-Satz nennt die Ausnahme. Dazu „eine in BB deaktivierte Kategorie ohne Steckbrief“ in die Liste „Ohne Zeile“ von **Zeile im Kategorie-Detail**, dann `npm run check:readme-delta` neu.
ITERATION_HINT: likely-fixable

## Outcome

Gebaut nach der freigegebenen Skizze (Artboard „Budget-Inspektor“, dazu `Main-sammeltopf-gewaehlt.png` und `HandyDetail.png`) und den Entscheidungen beim Verfeinern. `./verify.sh` endet mit `VERIFY: PASS (dotnet 7649 grün, node 527 grün, dotnet build, npm run build, guard:classes, guard:tokens grün)`, `npm run test:sweeps` 62 von 62 grün. Das README_DELTA besteht `npm run check:readme-delta -- --bc factsheets` mit Exit 0.

**Budget zum Steckbrief**
- Reine Funktionen in `src/Client/Components/Factsheets/Types.fs`: `shortDayText`, `shortDeadline` (kurzer Termin je `Deadline`, gelb über dieselbe Regel wie die Seite, `isDueSoon`, 30 Tage), `InspectorRow` mit `inspectorRowOf` (einer, mehrere, keiner, keine Zeile aus Kategorie-Id, Lesemodell und Berliner Tag) und `inspectorRow` (je `RemoteData`: lädt und noch nicht gefragt ergibt den Platzhalter, Fehler keine Zeile).
- Die Wurzel liest `FactsheetApi.getFactsheetOverview` bei jedem Betreten der Budget-Seite (`LoadInspectorFactsheets` aus `pageLoadCmd Budget`, Port `UpdatePorts.LoadFactsheetOverview`, Antwort mit Nummer gegen Überholtes, ein geladener Stand bleibt beim Nachlesen stehen) in `State.Linking` und reicht der Budget-Ansicht `factsheetRow: Guid -> ReactElement option` herein (`src/Client/View.fs`). `budgeting` kennt die Steckbriefe nicht.
- Darstellung `Components.Factsheets.View.inspectorRowView`, eingesetzt in `InspectorView.inspectorPanel` (zwischen Kopf und Tabs, der Kopf rückt mit Zeile auf 12 px Innenabstand unten) und `inspectorSheet` (fester Bereich vor den Tabs). Die Tabs und die feste Höhe bleiben.
- Sprung aus der Zeile: `JumpFromInspector` mit `EntryTarget` (`OpenFactsheet`, `ShowPot`, `NewFactsheetFor`); die Seite Steckbriefe verbraucht das Ziel beim Betreten (`Components.Factsheets.State`). Der Sammeltopf rollt in die Mitte und leuchtet kurz (`PotTarget`, `Feedback.flash`, danach `PotRevealed`/`PotHighlightEnded`).

**Steckbrief zu Kategorie und Buchungen**
- Unter den Feldern im Panel und im Sheet „Kategorie „<Name>“ im Budget ›“ (fehlt ohne Namen) und „Buchungen der Kategorie ›“ (`jumpRows` in `Components/Factsheets/View.fs`).
- Ins Budget: `EntryAction.OpenFromFactsheet` (wie `OpenPinnedFromOverview`, laufender Monat, Tab Geld). Ins Kassenbuch: `PresetFilters (State.categoryEntriesFilters id)`, alle Konten, nur `CategoryIds = [Kategorie]`, ohne Zeitraum.

**Rückweg**
- Stapel `State.Linking.Jumps` (`Jump = { Origin; Target }`), jeder Sprung über `NavigateTo` mit Eintrag im Verlauf. `afterPageChange` nimmt den obersten Sprung vom Stapel, wenn ein Seitenwechsel vom Ziel an den Ausgangspunkt führt (Knopf `JumpBack` = `Cmd.navigateBack`, Geste, Browser-Zurück). `NavigateFromMenu` (Leiste unten, Rail, Orte der Seitenleiste, Marke, Zahnrad) und `OpenLedgerAccountFromMenu` (Konten der Seitenleiste, danach wie bisher `OpenLedgerAccount`) leeren den Stapel über `clearJumps`; wartet das Budget noch, bekommt es `ReturnAbandoned`.
- Wiederherstellen: das Budget über `Inspector.leaveForEntry` (`ReturnPending`, `KeptPage` behält Monat, Kategorie, Tab); die Seite Steckbriefe über `EntryTarget.BackToPage` (gewählter Steckbrief, Sortierung, Filter, Klappen bleiben, der Stand bleibt stehen und wird still neu gelesen).
- Neue DS-Variante `PageHeader.backButtonNamed` (gleiche Klassen wie `backButtonFor`, Text = Name, `aria-label` aus `backLabel`), Inventar in `standards/frontend/styleguide.md` (Zeile PageHeader, hinter `backButton`/`backButtonFor`, geprüft mit `git diff --word-diff`) und Demo auf `/styleguide` (Abschnitt mit „Kopf einer Unterseite“).

**Tests**
- `src/Tests/FactsheetsLinkingTests.fs` (26 Fälle): kurzer Termin je Fall samt Grenze 30/31 Tage und Jahr; Zeile (einer mit Termin, frei ohne Anbieter mit Kategoriename, gekündigt zählt, „2 Steckbriefe: A, B“ mit beendetem daneben, keiner, nur beendete, „Keiner nötig“, nicht anheftbar, deaktiviert mit Steckbrief, je `RemoteData`); jeder Sprung im Root-`update` (gewählt, Sammeltopf ohne Filter nach Kategorie, „Neuer Steckbrief“ vorbelegt, Budget laufender Monat Tab Geld, Kassenbuch genau die Kategorie ohne Zeitraum); Stapel als Aufzählung aller Folgen bis Tiefe 5 aus Sprung, Zurück, Navigation (Orte und Konto der Seitenleiste), Browser-Zurück gegen einen nachgebauten Browser-Verlauf als eigenes Orakel (Name im Knopf, Ziel von Zurück, leerer Stapel nach Navigation); Wiederherstellen in Budget und Steckbriefen samt Gegenprobe; Lesemodell (lädt, Fehler ohne Zeile, Überholtes, Nachlesen ohne Platzhalter). Gegenprobe mit vier Mutanten in `State.fs` (kein Pop in `afterPageChange`, Navigation leert nicht, Konto der Seitenleiste leert nicht, kein `BackToPage`): je mindestens ein Test rot. Die Tests entstanden nach dem Code, deshalb die Gegenprobe mit Mutanten (auch im Sweep, siehe unten) statt eines roten Laufs vor dem Code. `BudgetPageTests` „Der Seitenaufruf läuft über das Betreten“ prüft jetzt nur die Budget-Nachrichten von `pageLoadCmd`.
- Browser: `scripts/steckbrief-verzahnt.test.mjs` mit `[flow:steckbrief-verzahnt]` (Zeile in `FLOWS`): 412 px Touch, Budget, Zeile, Steckbrief, „Buchungen der Kategorie“, Knopf „‹ Steckbriefe“, dann Zurück-Geste bis ins Budget mit offenem Detail. `[scroll]`: mehrere Steckbriefe rollen zum Sammeltopf.
- Sweep: Zustand `budget-buchungen` um `deferred` mit dem Lesemodell erweitert (ein Steckbrief an „Essen“, langer Anbieter), kein neuer Zustand. Gegenprobe: ohne Platzhalter meldet Invariante 9 die Buchungen um 58 px verschoben. Der erste Sweep fand bei langem Anbieter ein Hinausragen (Invariante 1 und 4), behoben mit einer Hülle für den Abstand. `mockApp` in `scripts/layout-states.mjs` antwortet für alle Zustände mit leerem Lesemodell.

**Neben der Skizze verglichen** (gemessen mit `getComputedStyle` bei 390, 412, 768, 900, 1023, 1024, 1280, 1439, 1440 px, Skript `/private/tmp/claude-501/s/316614800071/scratchpad/zpdet/measure.mjs`, Ergebnis `/private/tmp/claude-501/s/316614800071/scratchpad/zpdet/measure.txt`; kein seitliches Scrollen an keiner Breite):
- `Inspektor.png` neben `/private/tmp/claude-501/s/316614800071/scratchpad/zpdet/budget-Essen-1440.png` und `/private/tmp/claude-501/s/316614800071/scratchpad/zpdet/budget-Kleidung-1440.png`: Zeile 40 px, 13 px, Radius 8 px, Innenabstand 0 × 10 px, Abstand 16 px seitlich und 10 px unten, Ausweis-Symbol 16 px in `text-secondary`, Anbieter `text-primary`, Termin in Gelb (rgb 205,178,122), „›“ `text-secondary`; „+ Steckbrief anlegen“ gestrichelt, Akzent.
- Handy neben `/private/tmp/claude-501/s/316614800071/scratchpad/zpdet/budget-Essen-412.png`: dieselbe Zeile im Sheet 48 px vor den Tabs.
- `Main-sammeltopf-gewaehlt.png` neben `/private/tmp/claude-501/s/316614800071/scratchpad/zpdet/steckbrief-1440.png`: Linie darüber, zwei Zeilen mit 12 px Innenabstand oben und unten, 14 px, Linie `border-subtle` darunter, „›“ `text-secondary`.
- `HandyDetail.png` neben `/private/tmp/claude-501/s/316614800071/scratchpad/zpdet/steckbrief-412-unten.png`: zwei Zeilen je 48 px, 15 px, ohne Linie darüber, unter den Link-Knöpfen.
- Rückweg (nicht in der Skizze): `/private/tmp/claude-501/s/316614800071/scratchpad/zpdet/kassenbuch-412.png`, `/private/tmp/claude-501/s/316614800071/scratchpad/zpdet/kassenbuch-1440.png`, „‹ Budget“ in `/private/tmp/claude-501/s/316614800071/scratchpad/zpdet/steckbrief-1440.png`.

**Abweichungen von Skizze und Task, mit Grund**
1. Fläche der Zeile am PC `bg-surface-elevated` (rgb 26,26,54) statt `bg-card`: das Panel ist in BB selbst `bg-card` (rgb 17,17,40), die Zeile wäre unsichtbar gewesen (gemessen). Eine Stufe heller wie „Ergibt“ der Seite Steckbriefe (factsheets-rxszj, Iteration 4, Entscheidung Roman). Im Sheet (`bg-elevated`) bleibt sie `bg-card`, abgehoben wie in der Skizze.
2. Gestrichelter Rand `border-strong` (#6a6c86) statt #3a3a5e: dafür gibt es kein Token; ein Rand, der ein Bedienelement erkennbar macht, ist nach ADR 0087 Punkt 5 `border-strong` (wie der Sammeltopf).
3. Ein Termin ohne „bald“ steht in `text-secondary`; die Skizze zeigt nur den gelben Fall.
4. Kopf des Panels: BB behält oben 16 px und nimmt unten mit Zeile 4 px weg (16 auf 12), wie die Skizze (12 auf 8).
5. Der Zurück-Knopf steht in einer eigenen Zeile über dem Kopf der Zielseite (Budget, Kassenbuch, Steckbriefe), nicht in der Titelzeile: das Raster des Budget-Kopfs (Monat, Zu verteilen, Werkzeuge) und `PageHeader.view` im Kassenbuch haben keinen Platz dafür, die Lage ist so auf allen drei Seiten gleich. Die Skizze zeigt den Knopf nicht.
6. Am Handy deckt nach einem Sprung das offene Sheet den Knopf (Detail des Steckbriefs, Kategorie-Detail im Budget); dort geht es mit der Geste zurück, nach dem Schließen des Sheets steht der Knopf. Punkt für die Prüfliste.
7. Die Sprung-Zeilen im Sheet stehen von 768 bis 1023 px in 16 px (`FontSizes.body`, wie die Link-Knöpfe darüber).
8. Eine in BB deaktivierte Kategorie ohne Steckbrief hat keine Zeile, steht so auch in der README unter „Ohne Zeile“: das Lesemodell führt sie nicht (`overviewOf` nimmt deaktivierte nicht in den Eingangskorb), und die Wurzel kann aus dem Budget-Monat nicht verlässlich ablesen, ob die Kategorie in BBs Liste steht, Art `Normal` hat und nicht in YNAB gelöscht ist. Dafür bräuchte `FactsheetOverview` eine neue Liste (neues Pflichtfeld in `src/Shared`, Server, alle Fixtures), das geht über diese Task hinaus. Mit Steckbrief zeigt sie ihn.
9. „Mehrere“ führt zur Übersicht und rollt zum Sammeltopf statt „gefiltert auf Handy“ (Entscheidung Roman 2026-12-16, in der Task).

**Iteration 2 (Verifier-FAIL):** Die Konten der Seitenleiste leeren den Stapel jetzt wie die Orte (`OpenLedgerAccountFromMenu` in `src/Client/View.fs` `sidebarAccounts`, `clearJumps` in `src/Client/State.fs`); die Aufzählung in `FactsheetsLinkingTests.fs` hat den Schritt „Konto der Seitenleiste“ und wurde ohne den Fix rot (Mutant oben). Die frühere Abweichung 9 (Konten der Seitenleiste) und ihre Kann-Zeile entfallen, die Nummern danach rücken auf. Die deaktivierte Kategorie ohne Steckbrief bleibt ohne Zeile (Begründung in Abweichung 8) und steht jetzt in der README unter „Ohne Zeile“. Jeder Satz des README_DELTA am Code geprüft, `npm run check:readme-delta -- --bc factsheets` Exit 0. Gate und Sweeps danach: `./verify.sh` `VERIFY: PASS (dotnet 7649 grün, node 527 grün, dotnet build, npm run build, guard:classes, guard:tokens grün)`, `npm run test:sweeps` 62 von 62 grün (`src/Client/View.fs` änderte nur die Nachricht der Konten).

Für die Prüfliste: (a) Budget am Handy und PC mit einem, mehreren und keinem Steckbrief; „‹ Steckbriefe“ im Kassenbuch und „‹ Budget“ auf der Seite Steckbriefe; (b) Buchungen über alle Monate, nur beendete zählen als keiner, kurzer Termintext je Fall, Platzhalter beim Laden, Abweichungen 1, 5 und 6.

Kann-Sammlung factsheets (Zeilen für den Conductor): am Handy deckt ein offenes Sheet den Zurück-Knopf nach einem Sprung; deaktivierte Kategorie ohne Steckbrief bekommt keine Zeile „+ Steckbrief anlegen“. Hinweis: das README von `budgeting` nennt die neue `EntryAction` `OpenFromFactsheet` und die Zeile im Kategorie-Detail noch nicht (fremder Kontext, nicht von dieser Task geändert).
