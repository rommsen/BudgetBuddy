---
id: budgeting-wnkgj
title: "Budget-Ansichten angleichen: Breite am PC, Köpfe, gewählte Zeile, Suche"
status: backlog
type: feature
context: budgeting
created: 2026-11-11
completed:
depends_on: [design-system-cz7w7]
blocks: []
tags: [frontend, budget]
related_adrs: [0087]
related_research: []
prior_art: []
---

## Why
Von der alten Task (Budget-Seite angleichen, Teil D) ist fast alles gebaut (budgeting-ht88a, -h2brj, -yarty, -c9z7h, -xq9zb, -me13q, -px4n7, -hv4t8) oder mit YNAB entfallen. Der Prototyp Version 17 ist durch die Skizzen „Auge führen“ und „Budget-Kopf“ abgelöst. Hier steht der Rest.

## What
1. Historie und Targets prüfen laufen am PC über die volle Breite, Kategorien hat 860 px. Künftig überall 860 px, linksbündig wie Kategorien heute (`max-w-[860px]` in `CategoriesView.fs`), als ein Token statt dreimal derselben Klasse. §7.15 nennt die Zahl noch nicht und bekommt sie.
2. Gewählte Zeile in Budget-Tabelle und Targets prüfen über `ListRoles.selectedRow` (Vorbild `Rules/View.fs`).
3. Kopf der Unterseiten Historie und Kategorien über `PageHeader.top`, Panelköpfe über `Detail.sheetHead`, „Abbrechen“ im Panel als `Button.Outline` (`CategoriesView.fs`, `TargetCheckView.fs`). Targets prüfen nutzt `PageHeader.top` schon.
4. Suche der Budget-Seite über `Input.searchField` mit Lupe.
5. Feld „Name“ unter Kategorien bei Ablehnung mit rotem Rand und `aria-invalid` (`State` und `AriaInvalid` von `Input.text`). Der Satz unter dem Feld bleibt.
6. Platzhalter in Zeilenform statt „Lade Budget ...“ und „Lade Vorschau ...“ (`View.fs`, `TargetsView.fs`), in der Form der Liste, die folgt, ohne Sprung beim Laden.
7. Wörter: „Ohne Empfänger“ (`InspectorView.fs`) wird „ohne Payee“, „Im Minus“ auf der Übersicht (`Overview/View.fs`) wird „Überzogen“ wie der Filter, den es öffnet.

## Acceptance criteria
- [ ] Bei 1440 und 1920 px sind Historie, Targets prüfen und Kategorien höchstens 860 px breit, neben einem Panel wie heute.
- [ ] Am Handy (412 px) ändert sich an der Breite nichts.
- [ ] Die gewählte Zeile sieht in Budget-Tabelle, Targets prüfen und Regeln gleich aus, auch beim Darüberfahren.
- [ ] Köpfe, „Abbrechen“ und Suche wie in What 3 und 4. Tastenwege und Fokus wie vorher (Tasten-Sweep).
- [ ] Ein abgelehnter Name trägt `aria-invalid` und roten Rand, nach der nächsten Eingabe nicht mehr.
- [ ] „Lade Budget“, „Lade Vorschau“, „Ohne Empfänger“ und „Im Minus“ stehen in keinem sichtbaren Text mehr.
- [ ] Screenshots vorher und nachher bei 412, 1440 und 1920 px im Outcome, für die Prüfliste.
- [ ] „<Betrag> anwenden“ bleibt neutral.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`, Sweeps einmal am Endstand.

## Notes
Verfeinert am 2026-12-23, Fundstellen am Code geprüft. Keine neue Skizze: Alle Teile gibt es schon auf anderen Seiten. Nach design-system-cz7w7, beide ändern `PageHeader`, Tokens und Styleguide.

Entschieden (Roman, 2026-12-23, nach Empfehlung des Conductors):
- **w07:** Historie und Targets prüfen am PC auf 860 px begrenzen, wie Kategorien heute.
- **w08:** „<Betrag> anwenden“ im Dialog „Targets anwenden“ bleibt neutral wie in der später freigegebenen Skizze zu budgeting-z3we7 (2026-12-01). Das ersetzt die Antwort vom 2026-11-18.
