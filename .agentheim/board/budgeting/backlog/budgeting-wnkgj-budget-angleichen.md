---
id: budgeting-wnkgj
title: "Budget-Ansichten angleichen: Breite am PC, Köpfe, gewählte Zeile, Suche"
status: backlog
type: feature
context: budgeting
created: 2026-11-11
completed:
depends_on: []
blocks: []
tags: [frontend, budget]
related_adrs: [0087]
related_research: []
prior_art: []
---

## Why
Von der alten Task (Budget-Seite angleichen, Teil D) ist fast alles gebaut (budgeting-ht88a, -h2brj, -yarty, -c9z7h, -xq9zb, -me13q, -px4n7, -hv4t8) oder mit YNAB entfallen. Der Prototyp Version 17 ist durch die Skizzen „Auge führen“ und „Budget-Kopf“ abgelöst. Hier steht der Rest.

## What
1. Historie und Targets prüfen laufen am PC über die volle Breite, Kategorien hat 860 px. Vorschlag: überall 860 px (Styleguide §7.15).
2. Gewählte Zeile in Budget-Tabelle und Targets prüfen über `ListRoles.selectedRow`.
3. Kopf der Unterseiten Historie und Kategorien über `PageHeader.top`, Panelköpfe über `Detail.sheetHead`, „Abbrechen“ im Panel als `Button.Outline`.
4. Suche der Budget-Seite über `Input.searchField` mit Lupe.
5. Feld „Name“ unter Kategorien bei Ablehnung mit rotem Rand und `aria-invalid`.
6. Platzhalter in Zeilenform statt „Lade Budget ...“ und „Lade Vorschau ...“.
7. Wörter: „Ohne Empfänger“ wird „ohne Payee“, „Im Minus“ auf der Übersicht wird „Überzogen“.

## Acceptance criteria
- [ ] Nach Romans Antworten zu w07 und w08 festlegen.

## Notes
Fragen an Roman:
- **w07:** Historie und Targets prüfen am PC auf 860 px begrenzen, wie Kategorien heute?
- **w08:** „<Betrag> anwenden“ im Dialog „Targets anwenden“ als Hauptknopf (Roman, 2026-11-18) oder neutral wie in der Skizze zu budgeting-z3we7 (freigegeben 2026-12-01)? Heute neutral.
