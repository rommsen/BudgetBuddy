---
id: factsheets-zpdet
title: "Steckbriefe verzahnen: vom Inspektor der Budget-Seite zum Steckbrief der Kategorie und vom Steckbrief zur Kategorie im Budget und zu ihren Buchungen"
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
Wird nach der Freigabe der Skizze (factsheets-mww7f) verfeinert. Umriss:

- **Budget zum Steckbrief:** Im Inspektor der Budget-Seite steht bei einer Kategorie mit Steckbrief ein Sprung zum
  Steckbrief (bei mehreren zur Übersicht, gefiltert auf die Kategorie), bei einer Kategorie ohne Steckbrief „Steckbrief
  anlegen“ mit vorbelegter Kategorie. Stelle und Form nach der Skizze.
- **Steckbrief zur Kategorie:** Sprung zur Kategorie auf der Budget-Seite, der Inspektor öffnet sich auf ihr.
- **Steckbrief zu den Buchungen:** Sprung zu den Buchungen der Kategorie. Beim Verfeinern wird geklärt, wohin: der Tab
  Buchungen im Inspektor (zeigt den gewählten Monat) oder das Kassenbuch gefiltert auf die Kategorie über alle Monate.
  Für die Frage „wird das noch abgebucht“ zählt der Blick über mehrere Monate.
- **Zurück:** Der Rückweg führt dorthin, woher man kam (vorhandenes Muster der Rückweg-Namen in `Navigation`).

`budgeting` bekommt keine Abhängigkeit auf `factsheets` im Modell (Context Map): Der Inspektor fragt den Kontext
`factsheets` nach den Steckbriefen der Kategorie, die Kategorie selbst kennt sie nicht.

## Acceptance criteria
Vorläufig, bis die Skizze freigegeben ist:
- [ ] Im Inspektor einer Kategorie mit genau einem Steckbrief führt ein Sprung zu diesem Steckbrief, bei mehreren zur
      auf die Kategorie gefilterten Übersicht, ohne Steckbrief zum Anlegen mit vorbelegter Kategorie.
- [ ] Vom Steckbrief führt ein Sprung zur Kategorie im Budget (Inspektor offen auf ihr) und einer zu ihren Buchungen.
- [ ] Der Rückweg nach jedem der Sprünge führt an den Ausgangspunkt, mit dem passenden Namen im Zurück-Knopf.
- [ ] Der Inspektor lädt ohne Steckbrief-Daten genauso schnell wie heute: Ein Fehler oder eine Verzögerung des
      Steckbrief-Lesens sperrt weder Tab noch Knöpfe des Inspektors.
- [ ] Browser-Test für den Weg Budget, Steckbrief, Buchungen und zurück, unter der Kennung des Flows aus
      factsheets-rxszj oder einer eigenen.
- [ ] Seite neben der Skizze verglichen, Abweichungen nur die genannten (Screenshot-Vergleich im Outcome).
- [ ] `npm run test:sweeps` grün, `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Nicht nach `todo`, bevor factsheets-mww7f freigegeben und diese Task daraus verfeinert ist.
- Der Inspektor hat heute die Tabs Geld, Buchungen, Historie und Target mit fester Höhe (budgeting-g8s3w). Ein fünfter
  Tab ist nicht gemeint, eher eine Zeile oder ein Link, die Skizze entscheidet.
- Nach dem Bau: ein Punkt in der Prüfliste (Budget am Handy und am PC, Kategorie mit und ohne Steckbrief).
