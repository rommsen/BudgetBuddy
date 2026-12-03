---
id: banking-import-kksz1
title: "Tote Typen und tautologische Tests rund um Comdirect und Duplikate"
status: backlog
type: chore
context: banking-import
created: 2026-12-03
completed:
depends_on: []
blocks: []
tags: [bestandsreview, tests, aufraeumen]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Bestandsreview banking-import vom 2026-12-03, Gruppe G5, von Roman als Task gewählt.

## What
Alle Befunde der Gruppe in Befundform, wörtlich aus dem Bericht `.agentheim/knowledge/reviews/2026-12-03-banking-import.md`:

### G5 Tote Typen und tautologische Tests rund um Comdirect und Duplikate (mittel, 8 Befunde, banking-import)

Code ohne Aufrufer und Tests, die keinen Produktionscode laufen lassen.

- src/Shared/Domain.fs:825 | .claude/rules/semantic-messaging.md und CLAUDE.md Security-Fallen | mittel | `ComdirectAuthState` mit `Authenticated of accessToken * refreshToken` hat keinen Aufrufer und liegt im Remoting-Bereich; löschen.
- src/Tests/YnabClientTests.fs:706 | test-doctrine.md Punkt 6 | mittel | Sechs Tests (706, 741, 751, 758, 789, 822) rechnen ihr Ergebnis im Test selbst; löschen, das Verhalten decken DuplicateDetectionTests.fs:520 ff. und BankImportTests.fs:1220/1234.
- src/Tests/ComdirectClientTests.fs:82 | test-doctrine.md Punkt 6 | mittel | „Can decode Challenge from JSON“ kodiert einen anonymen Record; als echten Decoder-Test umschreiben oder löschen.
- src/Tests/ComdirectClientTests.fs:97 | test-doctrine.md Punkt 6 und 19 | niedrig | `Contains "requestId"` ist schon durch `clientRequestId` erfüllt; exakter Vergleich, deutscher Name.
- src/Tests/DuplicateDetectionTests.fs:641 | test-doctrine.md Punkt 6 | niedrig | „countDuplicates counts correctly“ mit `countDuplicates` löschen; ebenso „custom date tolerance“ (489).
- src/Tests/DuplicateDetectionTests.fs:448 | test-doctrine.md Punkt 6 | niedrig | Feldkopie (448) und `List.map` auf leer (426) löschen.
- src/Shared/Domain.fs:923 | .claude/rules/semantic-messaging.md | niedrig | `SyncError.TanTimeout` erzeugt der Server nirgends; streichen oder verdrahten.
- src/Server/DuplicateDetection.fs:177 | .claude/rules/semantic-messaging.md | niedrig | `countDuplicates` ohne Aufrufer, englischer Grund in `PossibleDuplicate` (147) nie gezeigt; löschen bzw. weglassen.

## Acceptance criteria

Tote Typen und Funktionen:

- [ ] `ComdirectAuthState` (`src/Shared/Domain.fs:825`) ist gelöscht.
- [ ] `SyncError.TanTimeout` (`src/Shared/Domain.fs:923`) ist gelöscht, mit seinen Zweigen in `src/Server/Api.fs:45` und `src/Client/Components/Fetch/State.fs:14`. Die Tests, die ihn als Beispielfehler nutzen (`FetchSheetTests.fs` 390, 414, 421; `SyncStartOrderTests.fs` 141), nehmen einen Fehler, den der Server wirklich erzeugt.
- [ ] `countDuplicates` (`src/Server/DuplicateDetection.fs:177`) ist gelöscht, ebenso der englische Grund in `PossibleDuplicate` (Zeile 147), falls er nirgends gezeigt wird; sonst deutsch.
- [ ] `src/Shared/Api.fs:196` nennt im Kommentar `TanTimeout` nicht mehr.

Tautologische Tests (Doktrin Punkt 6):

- [ ] Die sechs Tests in `src/Tests/YnabClientTests.fs` (706, 741, 751, 758, 789, 822), die ihr Ergebnis selbst rechnen, sind gelöscht. Vorher im Outcome belegt, dass `DuplicateDetectionTests.fs` ab 520 und `BankImportTests.fs` 1220/1234 dasselbe Verhalten decken. Hat einer davon Bugbezug, gilt Doktrin Punkt 8 (Fix zurückdrehen, neuer Ort wird rot).
- [ ] „Can decode Challenge from JSON“ (`ComdirectClientTests.fs:82`) ruft den echten Decoder mit einem JSON-Text auf, oder ist gelöscht, falls ein anderer Test den Decoder schon so prüft.
- [ ] `ComdirectClientTests.fs:97` vergleicht exakt statt `Contains "requestId"`, mit deutschem Namen.
- [ ] In `DuplicateDetectionTests.fs` sind gelöscht: „countDuplicates counts correctly“ (641), „custom date tolerance“ (489), die Feldkopie (448) und `List.map` auf leer (426).
- [ ] Kein gelöschter Test hinterlässt Verhalten ohne Test: je gelöschtem Test im Outcome der deckende Test oder „kein Produktionscode dahinter“.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes

Refinement 2026-12-03: Aufrufer per grep geprüft. `ComdirectAuthState` und `countDuplicates` haben keinen Aufrufer außer Tests; `TanTimeout` erzeugt der Server nirgends, er steht nur in zwei Fehlertexten und als Beispiel in Tests. Entscheidung Conductor: löschen statt verdrahten (CLAUDE.md: was nicht gebraucht wird, fliegt raus). Ein TAN-Timeout kommt heute als anderer Fehler beim Bestätigen an.

Ein gelöschter Fall in `SyncError` ändert `src/Shared/`. Ältere Clients bekommen den Fall nie, deshalb kein Laufzeitrisiko; Fixtures in `scripts/*.test.mjs` trotzdem nach `TanTimeout` durchsuchen.

Kann parallel zu banking-import-j1jy8 (Invarianten ohne Test) laufen: kksz1 liest `BankImportTests.fs` nur, j1jy8 ergänzt dort Tests.
