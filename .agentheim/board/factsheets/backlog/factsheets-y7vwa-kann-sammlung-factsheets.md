---
id: factsheets-y7vwa
title: "Kann-Sammlung factsheets"
status: backlog
type: chore
context: factsheets
created: 2026-12-15
completed:
depends_on: []
blocks: []
tags: [factsheets, review]
related_adrs: [0116]
related_research: []
prior_art: []
---

## Why
Sammelstelle für Befunde, die stimmen, aber die Schwelle der Backlog-Disziplin (CLAUDE.md) nicht erfüllen. Nichts davon wird automatisch gebaut.
Am 2026-12-23 am Code durchgesehen und neu geschrieben. Die früheren Einträge stehen im Git-Verlauf dieser Datei.

## Kann
1. Leere Liste nach Wegfall des Filters: Ist nach einer Art gefiltert und der letzte Steckbrief dieser Art wird gelöscht oder beendet, fehlt ihr Chip, der Filter gilt weiter, und die Liste ist ohne Text leer, bis Roman „Alle“ tippt. Nach `OverviewLoaded` auf „Alle“ stellen, wenn `kindChips` den Filter nicht mehr enthält.
2. „Bearbeiten ersetzt den ganzen Steckbrief“ (`FactsheetTests.fs`) prüft Verlängerung, Kündigungsfrist und Person nicht. Jedes Feld ändern und den ganzen Record vergleichen.
