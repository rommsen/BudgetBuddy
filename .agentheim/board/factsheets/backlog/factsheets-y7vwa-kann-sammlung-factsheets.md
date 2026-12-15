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
Sammelstelle für Befunde, die stimmen, aber die Schwelle der Backlog-Disziplin (CLAUDE.md) nicht erfüllen. Angelegt mit factsheets-bzan0 am 2026-12-15. Roman priorisiert und schneidet; nichts davon wird automatisch gebaut.

## Kann

1. **Reihenfolge der Personen** (Worker factsheets-bzan0, 2026-12-15): Die Reihenfolge lässt sich nicht ändern, neue Personen kommen ans Ende. Einen Endpoint zum Umsortieren gibt es erst, wenn die Seite ihn braucht.
2. **Eindeutiger Index auf den Personennamen** (review-backend factsheets-bzan0, 2026-12-15): `factsheet_persons.name` hat keine Eindeutigkeit in der Datenbank, die einzige Sperre ist `validatePersonName`. Ein `UNIQUE INDEX … (name COLLATE NOCASE)` wäre eine zweite Sperre. Dafür müssen NOCASE und `ToLowerInvariant` bei Nicht-ASCII-Zeichen zusammenpassen.
