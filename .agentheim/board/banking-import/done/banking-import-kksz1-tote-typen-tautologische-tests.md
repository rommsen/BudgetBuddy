---
id: banking-import-kksz1
title: "Tote Typen und tautologische Tests rund um Comdirect und Duplikate"
status: done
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

## Outcome

Tote Typen und Funktionen gelöscht, tautologische Tests entfernt oder durch echte ersetzt. `./verify.sh` im Worktree: `VERIFY: PASS (dotnet 6064 grün, node 393 grün, dotnet build, npm run build, guard:classes, guard:tokens grün)`, Expecto Total 6081, Failed 0, 17 übersprungen (opt-in, requires .env).

**Gelöschter Produktionscode**
- `ComdirectAuthState` mit Kommentarkopf (`src/Shared/Domain.fs`). Kein Aufrufer.
- `SyncError.TanTimeout` (`src/Shared/Domain.fs`) und seine Zweige in `syncErrorToString` (`src/Server/Api.fs`) und `syncErrorText` (`src/Client/Components/Fetch/State.fs`, nur dieser Zweig). Der Kommentar zu `confirmTan` in `src/Shared/Api.fs` nennt nur noch `TransactionFetchFailed, ...`. In `scripts/*.test.mjs` kommt `TanTimeout` nicht vor.
- `countDuplicates` (`src/Server/DuplicateDetection.fs`). Kein Aufrufer.
- Der englische Grund in `PossibleDuplicate` („Similar transaction found: …“). Niemand zeigt ihn: `BankImport.holdOf` hat ihn ignoriert und baut den Grund für das Ereignis aus `possibleDuplicateReason`. Der Fall heißt jetzt `PossibleDuplicate of details: DuplicateDetectionDetails`. Angepasst sind `getDuplicateDetails`, `holdOf` und ein Fixture in `BankImportTests.fs` (nur die Konstruktion `PossibleDuplicate details`). `SyncTransaction` geht nicht über Remoting, Fixtures in `scripts/` verwenden `DuplicateStatus` nicht. Die README-Zeile zu **DuplicateStatus** („jeweils mit DuplicateDetectionDetails“) stimmt weiter, deshalb kein README_DELTA.
- `challengeDecoder` in `src/Server/ComdirectClient.fs` ist jetzt `internal` statt `private`, damit der Test den echten Decoder aufruft.

**Statt `TanTimeout` in den Tests**: `FetchSheetTests.fs` (drei Fälle, gemeinsamer Wert `tanExpired`) und `SyncStartOrderTests.fs` („TAN-Antwort Fehler“) nehmen `SyncError.ComdirectAuthFailed "TAN challenge expired. …"`. Das ist der Satz aus `BankPort.comdirectErrorToString TanChallengeExpired`, mit dem eine abgelaufene TAN heute beim Client ankommt.

**Gelöschte Tests und was das Verhalten deckt** (Doktrin Punkt 6). Gegenproben: die Produktionszeile lokal verändert, Tests.dll gebaut, Test rot gesehen, Datei danach wiederhergestellt (`git diff` auf `YnabClient.fs` leer).
- `YnabClientTests.fs` „uses PayeeOverride when provided“: hat `Option.orElse` im Test selbst gerechnet. Der echte Weg (`buildTransactionRequest` → `resolvePayeeName`) hatte keinen Test. Neu ist „der Payee einer Regel ersetzt im Request den Payee der Bank“ in `prepareTransactionsTests`. Gegenprobe: vertauschte Argumente von `resolvePayeeName` in `YnabClient.fs` → 1 failed.
- „memo with reference fits within 300 char limit“ und „whitespace in memo is compressed“: haben String und Regex im Test gebaut. Deckung: Block „Memo With Reference (Regression Tests)“ in `DuplicateDetectionTests.fs` (Kürzung von vorn, Grenze genau 300, Whitespace, Tabs und Zeilenumbrüche, Trim). Er ruft den echten `Server.YnabClient.buildMemoWithReference` auf.
- „filters out skipped transactions“: hat `List.filter` im Test gerechnet. Deckung: „Skipped-Buchungen werden nie vorbereitet“ in `YnabClientTests.fs` (echtes `prepareTransactions`).
- „uncategorized transactions pass filter (category is optional)“: hat `List.filter` im Test gerechnet. Kein Bugbezug im Kommentar, das Verhalten kam mit dem Feature-Commit 4b78a9fe. Die Gegenprobe nach Punkt 8 ist trotzdem gemacht: den alten Filter `tx.Status <> Skipped && tx.CategoryId.IsSome` in `prepareTransactions` eingesetzt → `BankImportTests.fs` „drei neue Umsätze: je Buchung Entstehung, Kategorisierung, ein Push und die Verknüpfung“ 1 failed (die Buchung ohne Kategorie wird dort gepusht und verknüpft).
- „transaction dated today is not filtered out“: hat `>` im Test gerechnet. Deckung: „zukunftsdatierte Buchungen landen nicht in ToSend, sondern in FutureDatedTransactionIds“ (die heutige Buchung steht in ToSend). Gegenprobe: `>` durch `>=` ersetzt → 1 failed. Dazu kommt `BankImportTests.fs` „eine Buchung vom Berliner Tag wird gebucht, auch wenn die Uhr in UTC noch den Vortag zeigt“.
- `DuplicateDetectionTests.fs` „countDuplicates counts correctly“: kein Produktionscode mehr dahinter (Funktion gelöscht).
- „matchesByDateAmountPayee respects custom date tolerance“: in der Produktion läuft nur `defaultConfig`. Die Toleranz von einem Tag decken „returns true for date within tolerance“ und „returns false for date outside tolerance“.
- „markDuplicates preserves other SyncTransaction fields“: Feldkopie über `{ syncTx with … }`, Sprachverhalten, kein Produktionscode dahinter. Die Statusvergabe deckt „markDuplicates marks all transactions correctly“.
- „markDuplicates returns empty list for empty input“: `List.map` auf leer, Sprachverhalten, kein Produktionscode dahinter.
- Keiner der gelöschten Tests nennt einen Bug oder Fix-Commit.

**Umgeschriebene Tests**
- `ComdirectClientTests.fs`: „Can decode Challenge from JSON“ heißt jetzt „die Challenge aus dem Header wird mit Id und Typ gelesen“ und ruft `Decode.fromString challengeDecoder sampleChallengeJson` mit exaktem Vergleich auf. „RequestInfo.Encode produces valid JSON“ heißt jetzt „der Header x-http-request-info trägt Sitzung und Anfrage unter clientRequestId“ und vergleicht den ganzen JSON-Text exakt.
- `DuplicateDetectionTests.fs` „detectDuplicate returns PossibleDuplicate for fuzzy match“ prüft jetzt `details.FuzzyMatchPayee` statt des gelöschten Grundes.