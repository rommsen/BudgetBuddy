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
tags: [bestandsreview, tests]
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

Neue Tests auf Handler-Ebene mit Ports und In-Memory-SQLite (Doktrin Punkt 3), jeder mit einem Kommentar, welchen README-Satz er hält:

- [ ] **Invariante Konto-Id**, vor dem Abruf: Comdirect ohne Konto-Id (`None` und nur Leerzeichen) bei eingerichteter ING. „Abrufen“ bucht die ING, Comdirect steht als `BankSkipped NotSetUp`, es entsteht keine Challenge. Dasselbe für den automatischen Abruf (`src/Tests/FetchRunTests.fs`, bei Zeile 401).
- [ ] **Invariante Konto-Id**, nach der TAN („Fehlt sie erst nach der TAN …“): Die Konto-Id fehlt nach der TAN, die ING lief ohne Problem. Comdirect trägt den Satz aus der README, die Sitzung ist `Completed` (`src/Tests/BankImportTests.fs`, bei Zeile 671).
- [ ] **Sync-Sitzung** („in einer Transaktion“): Scheitert das Schreiben in `sync_session_banks`, bleibt `sync_sessions` unverändert. Eigene In-Memory-DB mit einem Trigger, der das Schreiben in `sync_session_banks` abbricht (`BudgetEventsFixture.isolatedDb` oder `Data Source=:memory:`).
- [ ] **Invariante ein Lauf, alle Banken**, `runStatusOf`: alle Banken übersprungen ohne Sperre ergibt `Failed noBankAskedText`; eine Bank ohne Problem und eine mit Problem ergibt `Completed`. Dieselben Verhaltensfälle wie die vorhandenen Fälle von `runStatusOf` (Doktrin Punkt 4).
- [ ] Gegenprobe je Test: die gehaltene Zeile im Produktionscode lokal brechen (etwa die Transaktion entfernen, die Prüfung auf leere Konto-Id streichen), der Test wird rot; Mutantenliste mit Ergebnis im Outcome.
- [ ] Testnamen deutsch als fachlicher Satz (Doktrin Punkt 19), DB-Tests in der passenden `testSequencedGroup` mit Kommentar.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes

Refinement 2026-12-03: Reine Testarbeit, kein Produktionscode. Wird ein Test rot, weil der Code den README-Satz nicht hält, ist das ein Bug: Fix in dieser Task, wenn er klein ist, sonst Rückmeldung als Follow-up (Backlog-Disziplin).

Kann parallel zu banking-import-c7y43 (rohe Ausnahmetexte) laufen; beide berühren `BankImportTests.fs` an verschiedenen Stellen.
