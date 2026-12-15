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
prior_art: []
---

## Why
Entschieden ist die Navigation in beide Richtungen: Kategorie, Steckbrief, Buchungen (Vision, Revision 2026-12-14).
Ohne die Sprünge ist die Übersicht eine Insel, und im Budget sieht man nicht, dass es zu einer Kategorie einen
Steckbrief gibt.

## What
**Vorlage ist die freigegebene Skizze** (Roman 2026-12-15): https://claude.ai/artifact/6i7bi28thGbaACxkyKgtCW, Artboard
„Budget-Inspektor“. Datei `/private/tmp/claude-501/s/523154514984/scratchpad/skizze-steckbriefe/project/Inspektor.dc.html`,
Screenshot `/private/tmp/claude-501/s/523154514984/scratchpad/skizze-steckbriefe/screenshots/Inspektor.png`. Für die
Gegenrichtung `Main-steckbrief-gewaehlt.png` und `HandyDetail.png` (die beiden Zeilen unter den Feldern).

### Budget zum Steckbrief (Inspektor, PC-Panel und Handy-BottomSheet)
- Eine Zeile zwischen Kopf (Name, „<Gruppe> · <Monat>“, Anpinnen) und Tabs, kein fünfter Tab. Die Tabs und die feste
  Höhe des Panels bleiben, der Inhalt unter den Tabs wird um die Zeile kürzer.
- Genau ein Steckbrief: Ausweis-Symbol 16 px, Anbieter, rechts der Termin kurz („kündigen bis 31.12.“, bald in
  `warning`), „›“. Führt zum Steckbrief, gewählt im Panel der Seite Steckbriefe.
- Mehrere: „N Steckbriefe: <Anbieter>, <Anbieter>“ und „›“. Führt zur Übersicht, gefiltert auf die Kategorie.
- Keiner: „+ Steckbrief anlegen“ (gestrichelter Rand, Akzent). Öffnet „Neuer Steckbrief“ mit vorbelegter Kategorie.
  Ist die Kategorie als „Keiner nötig“ markiert (factsheets-aa7y2), fehlt die Zeile.
- Höhe der Zeile 40 px am PC, 48 px am Handy. Fläche wie `bg-card`, Radius 8.

### Steckbrief zur Kategorie und zu den Buchungen
- „Kategorie „<Name>“ im Budget ›“: Budget-Seite im laufenden Monat, Inspektor offen auf der Kategorie.
- „Buchungen der Kategorie ›“: das Kassenbuch, gefiltert auf die Kategorie (vorhandener Kategoriefilter,
  `Filters.CategoryIds`), über alle Monate. Für die Frage „wird das noch abgebucht“ zählt der Blick über mehrere
  Monate. Der Tab Buchungen im Inspektor zeigt nur einen Monat. **Entschieden beim Verfeinern** (die Skizze lässt es
  offen), daher ein Punkt in der Prüfliste nach dem Bau.
- Beide Zeilen 48 px am Handy, im Panel wie in der Skizze.

### Rückweg
- Nach jedem Sprung führt der Rückweg an den Ausgangspunkt, mit dem passenden Namen im Zurück-Knopf (vorhandenes
  Muster der Rückweg-Namen in `Navigation`): „‹ Budget“, „‹ Steckbriefe“, „‹ Kassenbuch“.

`budgeting` bekommt keine Abhängigkeit auf `factsheets` im Modell (Context Map). Der Inspektor fragt den Kontext
`factsheets` nach den Steckbriefen der Kategorie, die Kategorie selbst kennt sie nicht.

## Acceptance criteria
- [ ] Inspektor neben der Skizze verglichen (PC und 412 px), Abweichungen nur mit Grund im Outcome.
- [ ] Die Zeile zeigt bei einem Steckbrief den Anbieter mit Termin, bei mehreren die Zahl mit Anbietern, ohne
      Steckbrief „+ Steckbrief anlegen“. Bei „Keiner nötig“ fehlt sie. Die Auswahl des Falls ist eine reine Funktion mit
      Tests unter .NET.
- [ ] Jeder Sprung (Steckbrief, gefilterte Übersicht, Anlegen, Kategorie im Budget, Buchungen im Kassenbuch)
      landet am richtigen Ziel, der Rückweg führt zurück, mit passendem Namen.
- [ ] Der Inspektor lädt ohne Steckbrief-Daten genauso schnell wie heute: Ein Fehler oder eine Verzögerung des
      Steckbrief-Lesens sperrt weder Tabs noch Knöpfe, die Zeile fehlt dann.
- [ ] Die Höhe des Inspektors bleibt fest, kein Springen beim Nachladen der Zeile (Sweep, Invariante „kein Sprung beim
      Nachladen“).
- [ ] Browser-Test für den Weg Budget, Steckbrief, Buchungen und zurück, unter der Kennung `[flow:steckbrief]` oder
      einer eigenen in `FLOWS`.
- [ ] `npm run test:sweeps` grün, `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Freigabe der Skizze: Roman 2026-12-15.
- Der Inspektor hat heute die Tabs Geld, Buchungen, Historie und Target mit fester Höhe (budgeting-g8s3w).
- Nach dem Bau Punkte in der Prüfliste: Budget am Handy und am PC, Kategorie mit einem, mehreren und keinem Steckbrief,
  dazu die Entscheidung „Buchungen im Kassenbuch über alle Monate“ (Punkt b).
