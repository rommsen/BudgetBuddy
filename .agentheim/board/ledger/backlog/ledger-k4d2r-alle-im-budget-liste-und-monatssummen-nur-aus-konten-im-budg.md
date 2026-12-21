---
id: ledger-k4d2r
title: "„Alle im Budget“: Liste und Monatssummen nur aus Konten im Budget"
status: backlog
type: feature
context: ledger
created: 2026-12-21
completed:
depends_on: [ledger-qj7tk]
blocks: []
tags: [kassenbuch, depot]
related_adrs: [0117]
related_research: []
prior_art: [ledger-qj7tk]
---

## Why
Seit ledger-qj7tk heißt die Gesamtsicht „Alle im Budget“ und ihr Stand summiert nur die Konten im Budget. Die Buchungsliste, Trefferzahl und die Kacheln „Eingänge/Ausgaben im <Monat>“ dieser Sicht kommen aber weiter aus allen Konten (`AccountId = None`), auch aus dem Direkt-Depot außerhalb des Budgets. Name und Inhalt passen nicht zusammen.

## What
Entscheiden und bauen, ob „Alle im Budget“ nur Buchungen der Konten im Budget listet und summiert (Server-Abfrage `getLedgerEntriesPage`/`getLedgerMonthFlow` mit Filter auf die Budget-Achse) oder ob eine eigene Sicht „Alle Konten“ bleibt.

## Acceptance criteria
- [ ] Entscheidung Roman zur Liste der Gesamtsicht.
- [ ] Liste, Trefferzahl und Monatssummen der Gesamtsicht passen zum Namen.
- [ ] README ledger beschreibt Liste und Summen der Gesamtsicht passend.
