---
id: design-system-r7e1m
title: Hover aus „Braucht dich“ für alle ganz klickbaren Zeilen ohne Hover
status: backlog
type: feature
context: design-system
created: 2026-12-18
completed:
depends_on: []
blocks: []
tags: [captured]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Roman in der Prüfliste (Punkt w17-mwbje-ohne-hover, 18.12.): „alle“. Diese Zeilen sind als Ganzes klickbar und zeigen seit design-system-mwbje die Hand, heben sich am PC beim Darüberfahren aber nicht.

## What
Alle folgenden Zeilen bekommen das Hover aus „Braucht dich“:
- Budget am Handy: Gruppenkopf der Liste (ganze Zeile)
- Budget am PC: Pfeil und Name im Gruppenkopf der Tabelle
- Kategorien: Name als Knopf über die Zeilenbreite
- Kassenbuch, Filter-Sheet: Zeile „Kategorie  alle ›“
- Report: Kopf eines Abschnitts oder einer Gruppe (Auf- und Zuklappen)
- Kategorie-Auswahl und Mehrfachauswahl: Kopfzeile „Ausgeblendet“

## Acceptance criteria
- [ ] To be defined during refinement.

## Notes
Captured via `quick-capture` on 2026-12-18 — raw, unrefined. Needs a `modeling` refine pass before
it can be promoted. Liste aus der Sichtung des Workers in design-system-mwbje (Punkt 4 der Task).
