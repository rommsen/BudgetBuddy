---
id: banking-import-j1jy8
title: "Invarianten der README ohne Test: Konto-Id und Transaktion der Sync-Sitzung"
status: backlog
type: chore
context: banking-import
created: 2026-12-03
completed:
depends_on: []
blocks: []
tags: [bestandsreview, captured]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Bestandsreview banking-import vom 2026-12-03, Gruppe G4, von Roman als Task gewählt.

## What
Alle Befunde der Gruppe in Befundform, wörtlich aus dem Bericht `.agentheim/knowledge/reviews/2026-12-03-banking-import.md`:

### G4 Invarianten der README ohne Test (mittel, 4 Befunde, banking-import)

Drei Sätze der README würden bei einem Bruch keinen Test rot machen.

- src/Tests/FetchRunTests.fs:401 | README **Invariante Konto-Id** | mittel | Comdirect ohne Konto-Id (None und „  “) bei eingerichteter ING: „Abrufen“ bucht die ING, Comdirect `BankSkipped NotSetUp`, keine Challenge; automatischer Abruf ebenso.
- src/Tests/BankImportTests.fs:671 | README **Invariante Konto-Id** („Fehlt sie erst nach der TAN …“) | mittel | Konto-Id fehlt nach der TAN, die ING lief ohne Problem: Comdirect trägt den Satz, Sitzung `Completed`.
- src/Tests/FetchRunTests.fs:924 | README **Sync-Sitzung** („in einer Transaktion“) | mittel | Scheitern beim Schreiben in `sync_session_banks` lässt `sync_sessions` unverändert (eigene In-Memory-DB mit Trigger).
- src/Tests/FetchRunTests.fs:312 | test-doctrine.md Punkt 4 und README **Invariante ein Lauf, alle Banken** | niedrig | `runStatusOf`: alle übersprungen ohne Sperre → `Failed noBankAskedText`; eine Bank ohne Problem, eine mit → `Completed`.

## Acceptance criteria
- [ ] To be defined during refinement.

## Notes
Captured via `quick-capture` on 2026-12-03, raw, unrefined. Needs a `modeling` refine pass before it can be promoted.
