---
id: banking-import-j1jy8
title: "Invarianten der README ohne Test: Konto-Id und Transaktion der Sync-Sitzung"
status: done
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

## Outcome

Reine Testarbeit plus eine kleine Naht im Produktionscode. Kein Test wurde rot, weil der Code einen README-Satz nicht hält: es gibt keinen Bugfix.

**Neue Tests** (10, jeder nennt im Kommentar den README-Satz, den er hält):

- `src/Tests/FetchRunTests.fs`, `pureTests` (rein, **Invariante ein Lauf, alle Banken**, Doktrin Punkt 4):
  - „Lief keine Bank und keine ist gesperrt, sagt die Meldung, dass keine Bank gefragt wurde“ (ING `NotSetUp`, Comdirect `NotConnected` → `Failed noBankAskedText`).
  - „Läuft eine Bank ohne Problem und die andere mit, ist der Lauf beendet“ (beide Reihenfolgen → `Completed`).
- `src/Tests/FetchRunTests.fs`, `manualTests` (In-Memory-DB-Gruppe, **Invariante Konto-Id** vor dem Abruf): vier Fälle „Comdirect-Konto-Id {fehlt | ist nur Leerzeichen}, Comdirect {verbunden | getrennt}, die ING eingerichtet: die ING bucht, Comdirect nicht eingerichtet, keine Challenge“. Prüft Status `Completed`, ING mit 1 neuer Buchung, Comdirect `BankSkipped NotSetUp`, Bankaufrufe nur `ING <IBAN>`, 0 Challenges.
- `src/Tests/FetchRunTests.fs`, `autoFetchTests` (In-Memory-DB-Gruppe, **Invariante Konto-Id** und **Automatisch abrufen**): zwei Fälle „Comdirect-Konto-Id {fehlt | ist nur Leerzeichen}, Comdirect verbunden, die ING eingerichtet: der automatische Lauf bucht die ING, Comdirect nicht eingerichtet“.
- `src/Tests/FetchRunTests.fs`, `persistenceTests` (**Sync-Sitzung**, „geschrieben mit der Sitzung in einer Transaktion“): „Scheitert das Schreiben der Banken, bleibt die Sitzung in sync_sessions unverändert“. Eigene In-Memory-DB (`Data Source=sync-tx-<guid>;Mode=Memory;Cache=Shared`, Schema über `initializeDatabaseOn`), Trigger `BEFORE INSERT ON sync_session_banks … RAISE(ABORT)`. Update scheitert: `sync_sessions` und `sync_session_banks` zeilengleich wie vorher (auch das vorangehende `DELETE` der Bankzeilen ist zurückgerollt); Anlegen scheitert: keine neue Zeile in `sync_sessions`.
- `src/Tests/BankImportTests.fs`, neue eigene Liste `accountIdAfterTanTests` („confirmTan: die Konto-Id fehlt nach der TAN, die ING lief“, In-Memory-DB-Gruppe, getrennt von `confirmTanTests`, damit banking-import-c7y43 nicht kollidiert; keine Prüfung auf Ausnahmetexte): „Fehlt die Konto-Id erst nach der TAN und lief die ING ohne Problem, trägt Comdirect die Meldung und der Lauf ist beendet“. Echter Weg `startSyncWith` (Comdirect getrennt → TAN), dann Konto-Id entfernt, `confirmTanWith`: Status `Completed`, Banks = ING mit ihren Zahlen, Comdirect `BankRan (leer, Some missingAccountIdMessage)`, 0 Abrufe bei Comdirect, Endstand `Completed` gespeichert.

**Produktionscode** (`src/Server/Persistence.fs`): `SyncSessions.writeSession` bekommt die Verbindung als `connect: unit -> SqliteConnection`; neu `createSessionOn`/`updateSessionOn`, `createSession`/`updateSession` sind Einzeiler mit `getConnection` (Muster wie `Budgeting.Persistence.*On`). Live angeschlossen bleiben unverändert `Api.fs` Zeilen 844/845 (`RecordStarted = Persistence.SyncSessions.createSession`, `RecordChanged = Persistence.SyncSessions.updateSession`); deren Verhalten belegen die bestehenden Persistenzfälle („Jedes Ergebnis einer Bank übersteht Speichern und Lesen …“) über die geteilte DB. Die Task sagte „kein Produktionscode“; ohne diese Naht ließ sich das Kriterium „eigene In-Memory-DB mit Trigger“ nicht erfüllen, weil `writeSession` fest an `getConnection` hing.

**Gegenproben** (Mutant lokal eingesetzt, Tests gebaut und laufen lassen, danach Original zurückkopiert):

| Mutant (Produktionszeile) | rot geworden |
|---|---|
| A: `configuredAccountId` ohne `Option.filter (String.IsNullOrWhiteSpace >> not)` | manuell „ist nur Leerzeichen“ verbunden und getrennt, automatisch „ist nur Leerzeichen“ |
| B: in `comdirectSetupOf` die Zeile `Some _ when (configuredAccountId settings).IsNone -> Error …` gelöscht | manuell „fehlt“ verbunden und getrennt (dazu der bestehende Fall „Keine Bank eingerichtet“) |
| C: in `autoFetchComdirect` `configuredAccountId settings \|> Option.orElse (Some "")` | automatisch „fehlt“ |
| D: in `fetchIntoSession` `None -> return Booked emptyFetchCounts` statt `FetchFailed AccountIdMissing` | Konto-Id nach der TAN (BankImportTests) |
| E1: in `runStatusOf` `[] -> Failed ""` statt `Failed noBankAskedText` | „Lief keine Bank und keine ist gesperrt …“ |
| E2: in `runStatusOf` `List.exists … IsNone` → `not ran.IsEmpty && List.forall … IsNone` | „Läuft eine Bank ohne Problem und die andere mit …“, Konto-Id nach der TAN |
| F: in `writeSession` ohne `BeginTransaction` (Transaktion `null`) und ohne `Commit` | „Scheitert das Schreiben der Banken, bleibt die Sitzung in sync_sessions unverändert“ |

A bis F außer E2 liefen zusammen in einem Build; jeder neue Test wird darin von genau einem Mutanten getroffen (Zuordnung oben). E2 lief allein. Kein neuer Test blieb grün.

**Gate:** `./verify.sh` im Worktree: `VERIFY: PASS (dotnet 6050 grün, node 393 grün, dotnet build, npm run build, guard:classes, guard:tokens grün)`.

**Beobachtung zum Gate:** Die ersten beiden Expecto-Läufe (einer davon über `verify.sh`) blieben bei hoher Maschinenlast (Load um 20 bis 27, drei Worker parallel) stehen: Prozess bei 1 bis 3 % CPU, keine Ausgabe mehr, unter den offenen Fällen auch reine (etwa „Lena fragen: Ereignisse.Rundreise des Codecs …“). Ein Lauf mit dem Stand von HEAD ohne diese Änderungen hing genauso. Der dritte Lauf bei Load um 7 ging in einem Zug durch. Die Ursache ist nicht geklärt, vermutlich hängt eine Initialisierung oder ein Lock, wenn die Maschine stark belastet ist. Follow-up siehe BACKLOG_ITEMS.