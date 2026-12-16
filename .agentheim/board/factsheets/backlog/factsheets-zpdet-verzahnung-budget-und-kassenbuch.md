---
id: factsheets-zpdet
title: "Steckbriefe verzahnen: Zeile im Budget-Inspektor zum Steckbrief (einer, mehrere, keiner), vom Steckbrief zur Kategorie im Budget und zu ihren Buchungen im Kassenbuch, Rückweg an den Ausgangspunkt"
status: backlog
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
