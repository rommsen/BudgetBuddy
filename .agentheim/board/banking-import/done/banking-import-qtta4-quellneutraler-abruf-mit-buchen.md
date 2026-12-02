---
id: banking-import-qtta4
title: "Abruf mit Buchen wird quellneutral (ImportScheme, ImportCandidate, BankFetchFailed ohne ComdirectError), Comdirect verhält sich unverändert"
status: done
type: refactor
context: banking-import
created: 2026-11-22
completed:
depends_on: []
blocks: [ledger-jebte, banking-import-pf5n2]
tags: [fints, ing, server, refactor]
related_adrs: [0102, 0093, 0071, 0058, 0021]
related_research: [ing-fints-anbindung-2026-11-06]
prior_art: [banking-import-d0fey, banking-import-r28hx]
---

## Why
Teil von banking-import-r28hx (ING per FinTS). ADR 0102 Punkt 7: `fetchAndBook` bekommt statt `Sources.Bank` eine
quellneutrale Abruffunktion, dazu je Quelle `import_id`-Bildung, Actor und Ziel. Heute ist der Weg an mehreren Stellen
Comdirect-fest (`generateImportId` mit `BB:`, Memo mit `, Ref: <Reference>`, `ComdirectError` im Fehlertyp, ein festes
YNAB-Importkonto). Diese Task zieht die Naht ein, ohne dass sich für Comdirect etwas ändert. Die ING-Teile kommen in
eigenen Tasks dazu.

## What
- `src/Server/BankImport.fs`:
  - Neuer Record `ImportScheme = { ImportIdOf: TransactionId -> string; MemoOf: BankTransaction -> string; OriginOf: BankTransaction -> LedgerCommands.ImportOrigin }`.
    Comdirect: `generateImportId`, Memo mit `, Ref:` wie heute, `FromComdirect reference`.
  - `planImport` nimmt `scheme.ImportIdOf` statt `generateImportId`; `candidatesOf` nimmt `scheme.OriginOf`.
  - `fetchAndBook` trennt Abruf und Buchen: der Abruf ist eine Funktion `FetchRequest -> Async<Result<BankTransaction list, SourceFetchError>>`,
    das Buchen (`bookFetched`) bekommt Schema und Ziel. Das Ziel (`ImportTarget`) trägt die YNAB-Buchungen seines eigenen
    Kontos (`LoadYnabTransactions` je Ziel), weil die ING zwei Zielkonten hat.
  - `FetchFailure.BankFetchFailed of ComdirectError` wird `BankFetchFailed of SourceFetchError` mit
    `{ Message: string; LogDetail: string }`, gebaut im Comdirect-Adapter. `DescribeBankError` und `bankErrorLogDetail`
    wandern in den Comdirect-Adapter. `fetchOrRequireTan` entscheidet weiter über `Bank.Status ()`.
  - `Sources.Bank` (`BankPort`) bleibt für `startSync`, `confirmTan`, Wiederaufnahme und Tick.
- `src/Server/Ledger/CommandHandlers.fs`: `ComdirectImportCandidate` wird `ImportCandidate`, `ComdirectReference: string`
  wird `Origin: ImportOrigin` (`FromComdirect of reference`, der Fall `FromIng` kommt mit ledger-jebte).
  `pushComdirectImports` wird `pushBankImports`, `recordComdirectPush` wird `recordImportPush`, `ComdirectPushOutcome` wird
  `ImportPushOutcome`, `knownComdirectImports` wird `knownImports`. Der Actor kommt aus dem Kandidaten (heute fest
  `ComdirectImport` an drei Stellen).
- `src/Server/YnabClient.fs`: `prepareTransactions` nimmt `ImportIdOf` und `MemoOf` statt fester `generateImportId` und
  `, Ref:`-Bildung. `src/Server/DuplicateDetection.fs`: `matchesByImportId` nimmt `ImportIdOf` statt des Präfixes `BB:`.
- `src/Server/Api.fs`: `importTargetWith` bekommt das YNAB-Konto als Parameter; Comdirect bindet weiter
  `ynab_default_account_id`. Token und Budget bleiben gemeinsam. Die Reihenfolge der Fehler (YNAB nicht erreichbar vor
  fehlendem Ziel) bleibt.

## Acceptance criteria
- [ ] 1. Alle bestehenden Tests zu Abruf, Push, Duplikaten, automatischem Abruf und `import_id` (darunter
      `src/Tests/ComdirectHttpTests.fs`, Invariante Importschlüssel) laufen ohne inhaltliche Änderung ihrer Erwartungen grün.
      Geändert werden nur Namen und Aufrufe.
- [ ] 2. GIVEN ein Fake-Schema mit `ImportIdOf = fun id -> "X:" + id` WHEN `planImport` eine im Kassenbuch bekannte
      `X:`-Buchung sieht THEN wird sie nach `knownImportDecision` eingeordnet (übersprungen, erneut gesendet, schon importiert)
      und nicht neu gebucht. Gegenprobe: mit `generateImportId` im selben Test wäre sie neu.
- [ ] 3. GIVEN ein Fake-Schema WHEN `prepareTransactions` vorbereitet THEN tragen `import_id` und Memo des Requests die
      Werte aus `ImportIdOf` und `MemoOf`; für das Comdirect-Schema sind sie Zeichen für Zeichen wie heute (fester Wert im Test).
- [ ] 4. GIVEN zwei Ziele mit verschiedenen YNAB-Konten WHEN `bookFetched` für Ziel B läuft THEN liest die
      Duplikaterkennung nur die YNAB-Buchungen von Ziel B (Port-Aufrufe im Test gezählt).
- [ ] 5. Der Comdirect-Adapter bildet Meldung und Log-Detail eines Bankfehlers wie heute (`comdirectErrorToString`,
      `bankErrorLogDetail`), belegt durch die vorhandenen Tests am neuen Ort.
- [ ] 6. Jede Stelle, die einen Live-Port anschließt (`liveImportPorts`, `liveAutoFetchPorts`, Endpunkte in `Api.fs`,
      `Program.fs`), steht im Outcome mit ihrem Beleg (Verhalten oder Strukturwächter), Test-Doktrin Punkt 3.
- [ ] 7. README `banking-import` (**Abruf mit Buchen**, Invariante Importschlüssel) und README `ledger` (Import-Push,
      `knownComdirectImports`) nennen die neuen Namen, geprüft mit `npm run check:readme-delta`.
- [ ] 8. `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
- Verhaltensneutral: kein Shared-Record ändert sich, die Playwright-Fixtures bleiben unberührt.
- Der tactical-modeler hat beim Lesen Stellen gefunden, an denen ING-Buchungen still falsch liefen (`linksFrom`,
  `splitLocksOf`, Ersatzweg, `mergeRejection`). Die gehören zu ledger-jebte, nicht hierher.
- Der Worker darf `BankPort` in einen Comdirect-Namen umbenennen (ADR 0102 Punkt 7), muss aber nicht.

## Verifier note (iteration 1)

**REASONS:**
- Prüfung 5 (README-Delta wahr, Kriterium 7): der neue ledger-Bullet **Import-Kandidat** sagt, die Herkunft bestimme „den Actor jedes Ereignisses, das der Push für die Buchung schreibt (`importActorOf`, für Comdirect `ComdirectImport`: Entstehung, Wartemarke, Verknüpfung, Fehlschlag)“. `recordImportPush` (src/Server/Ledger/Domain.fs, `toEvent`, um Zeile 1120-1135) schreibt aber zusätzlich je Review-Schritt ein Ereignis mit eigenem Actor: `Rule ruleId` (EntryCategorizedByRule), `UserInBb` und `OrderIdMatch orderId` (EntryRecategorized). Nur Entstehung, Wartemarke, Verknüpfung und Push-Fehlschlag nehmen `importActorOf`. „jedes Ereignis“ ist falsch, und ledger-jebte (ING) liest diesen Bullet.
- Dieselbe falsche Aussage in drei Doc-Kommentaren: `ImportCandidate.Origin` in src/Server/Ledger/CommandHandlers.fs („Actor (`importActorOf`) aller Ereignisse, die der Import-Push für sie schreibt“), die Doku von `pushBankImports` („Jedes Ereignis einer Buchung trägt den Actor ihrer Herkunft“) und `importActorOf` in src/Server/Ledger/Domain.fs („Der Actor aller Ereignisse, die der Import-Push für eine Buchung dieser Herkunft schreibt“).
- Alles andere bestanden: Kriterien 1 bis 6 mit Tests belegt, Erwartungen bestehender Tests unverändert, Comdirect-Verhalten gleich, `./verify.sh` mit `VERIFY: PASS` (dotnet 5724, node 360), `check:readme-delta` Exit 0 für banking-import, categorization und (mit den fünf Handänderungen) ledger.

**SUGGESTED_FIX:** Den Bullet Import-Kandidat im ledger-Delta und die drei Doc-Kommentare auf das eingrenzen, was der Code tut: die Herkunft bestimmt das Entstehungs-Ereignis und den Actor von Entstehung, Wartemarke, Verknüpfung und Push-Fehlschlag; Ereignisse der Review-Schritte behalten ihren Actor (Rule, UserInBb, OrderIdMatch). Weil Quelldateien sich ändern, läuft das volle `./verify.sh` noch einmal.

**ITERATION_HINT:** likely-fixable

## Outcome

Abruf mit Buchen quellneutral (ADR 0102 Punkt 7), Comdirect unverändert. `./verify.sh` auf dem Stand von Iteration 2: VERIFY: PASS (dotnet 5724 grün, 16 übersprungen wie bisher nur die Integrationstests hinter `RUN_INTEGRATION_TESTS`, node 360 grün).

**Iteration 2 (Verifier-Fund)**
- Die Herkunft (`ImportOrigin`, `importActorOf`) bestimmt das Entstehungs-Ereignis und den Actor von Entstehung, Wartemarke, Verknüpfung und Push-Fehlschlag. Die Ereignisse der Review-Schritte aus `recordImportPush` behalten ihren eigenen Actor (`Rule`, `UserInBb`, `OrderIdMatch`). So stehen jetzt die Doc-Kommentare von `importActorOf` (`src/Server/Ledger/Domain.fs`), `ImportCandidate.Origin` und `pushBankImports` (`src/Server/Ledger/CommandHandlers.fs`), dazu derselbe Satz am `ImportScheme` (`src/Server/BankImport.fs`), der Bullet **Import-Kandidat** im ledger-Delta, der Bullet **Importschema** im banking-import-Delta und Handänderung 5 unten. Nur Kommentare und Doku geändert, kein Verhalten.
- README-Deltas für ledger und categorization liegen als Dateien (gleiche Form wie `README_DELTA`, Dokument jeweils `README.md` des genannten BC):
  - ledger: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-qtta4.delta-ledger.json`
  - categorization: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-qtta4.delta-categorization.json`

**Code (Iteration 1)**
- `src/Server/BankPort.fs` ist zusätzlich der Comdirect-Adapter: `FetchRequest` und `SourceFetchError { Message; LogDetail }` (quellneutral), `comdirectErrorToString` (aus `Api.fs` verschoben), `bankErrorLogDetail` (aus `BankImport.fs`), `comdirectFetchError`, `comdirectFetch`. `BankPort` hat das Feld `DescribeError` (live `comdirectErrorToString`), es ersetzt `ImportPorts.DescribeBankError`. Der Name `BankPort` bleibt.
- `src/Server/BankImport.fs`: `ImportScheme` mit `comdirectScheme`, `ImportTarget { LoadYnabTransactions; Resolve }` mit `ResolvedTarget`, `ImportSource { Fetch; Scheme; Target }`, `comdirectSource`; `fetchAndBook ports source request beforeBooking` ruft die Abruffunktion und `bookFetched`. `FetchFailure.BankFetchFailed of SourceFetchError`. `ImportPorts.LoadTarget` ist `ImportPorts.Target`, `FetchSources` hat nur `Bank` und `LoadRules`.
- Das Ziel ist zweistufig, damit es die YNAB-Buchungen seines Kontos trägt (Kriterium 4) und die Reihenfolge bleibt: fehlende YNAB-Einstellungen ergeben weiter `ynabUnavailableMessage`, ein fehlendes Kassenbuch-Konto erst danach (`Resolve` nach dem Abgleich und nach `beforeBooking`).
- `src/Server/Ledger/Domain.fs`: `ImportOrigin = FromComdirect of reference`, `importActorOf`, `ImportPushInput` mit `Origin`, `recordImportPush`. `ImportOrigin` liegt in `Ledger.Domain`, weil `recordImportPush` es braucht und vor `CommandHandlers` kompiliert.
- `src/Server/Ledger/CommandHandlers.fs`: `ImportCandidate` (mit `Origin`), `ImportPushOutcome`, `ImportPushResult`, `pushBankImports`, `knownImports`; die drei festen `Actor = ComdirectImport` (Wartemarke, Fehlschlag, Verknüpfung) über `importActorOf candidate.Origin`.
- `src/Server/YnabClient.fs`: `prepareTransactions importIdOf memoOf …`, `buildTransactionRequest` mit Memo-Parameter. `src/Server/DuplicateDetection.fs`: `matchesByImportId importIdOf`, `detectDuplicate config importIdOf …`, `markDuplicates importIdOf …`.
- `src/Server/Api.fs`: `importTargetWith setting ynabAccountSetting count`, `loadYnabTransactionsForImport ynabAccountSetting`, `liveResolveTargetWith`, `liveImportTargetWith`; Comdirect bindet `ynab_default_account_id`, Token und Budget gemeinsam.

**Tests (Iteration 1, unverändert)**
- Kriterium 1: bestehende Tests nur mit neuen Namen und Aufrufen, Erwartungen gleich.
- Kriterium 2: `BankImportTests` „Abruf mit Buchen quellneutral…“, je Entscheidung ein Fall mit Fake-Schema `X:` und Gegenprobe mit `comdirectScheme`, dazu Duplikaterkennung gegen YNAB mit `X:`.
- Kriterium 3: `YnabClientTests`, Fake-Schema und Comdirect fest (`BB:ab12cd`, `Test, Ref: ab-12-cd`).
- Kriterium 4: „bucht der Abruf in Ziel B, liest die Duplikaterkennung nur die YNAB-Buchungen von Ziel B“ (Zähler 0 und 1).
- Kriterium 5: „der Comdirect-Adapter beschreibt einen Bankfehler mit Meldung und Log-Detail aus Status und Code“; `ComdirectHttpTests` am neuen Ort.
- Mutationsgegenprobe M1 (`planImport` mit `generateImportId`, 3 rot), M2 (`DescribeError` fest, 1 rot), M3 (Memo fest mit `, Ref:`, 1 rot); „kein Überlebender“ gilt nur für diese drei.

**Kriterium 6: Stellen mit Live-Port und ihr Beleg**
- `Sources.Bank = BankPort.comdirectBankPort ComdirectAuthSession.livePorts …`: Strukturwächter (unverändert).
- `comdirectBankPort` mit `DescribeError = comdirectErrorToString`: Verhalten, Test zu Kriterium 5.
- `comdirectSource`: Verhalten über alle `BankImportTests`.
- `Target = liveImportTargetWith Persistence.Settings.getSetting "ynab_default_account_id"`: Strukturwächter mit Gegenbeweis; das Literal nur als Platzhalter (Lexer, wie `Log = eprintfn "%s"`).
- `LoadYnabTransactions = loadYnabTransactionsForImport ynabAccountSetting`, `Resolve = fun () -> liveResolveTargetWith setting ynabAccountSetting`, `getSetting ynabAccountSetting`, `match! importTargetWith setting ynabAccountSetting 0 with`: Strukturwächter mit Gegenbeweisen; `importTargetWith` selbst über `LedgerCashBookingTests`.
- `BookImports = Ledger.CommandHandlers.pushBankImports`, `Push = sendPrepared token budgetId`, `TriggerMirror`, `Complete`, `Today`: Strukturwächter. `LoadRules`: unverändert ohne eigene Regel.
- `liveAutoFetchPorts`, `startSync`, `confirmTan`, `disconnectBank`: Strukturwächter (unverändert). `Program.fs` nicht geändert.

**README (Kriterium 7)**
- banking-import: `README_DELTA` unten, `npm run check:readme-delta -- --bc banking-import` Exit 0, keine Einträge zum Nachlesen.
- categorization: Delta-Datei oben, Exit 0, keine Einträge zum Nachlesen.
- ledger: Delta-Datei oben (**Schreib-Sperre**, **Import-Push unter der Schreib-Sperre**, neu **Import-Kandidat**). Unter `## Key commands` haben die Bullets keinen fetten Kopf. **Für den Conductor, von Hand, vor dem Delta** (ledger-README auf main, jeder Satz genau einmal):
  1. „schreibt `Ledger.CommandHandlers.pushComdirectImports` zuerst“ wird zu „schreibt `Ledger.CommandHandlers.pushBankImports` zuerst“
  2. „aus der Review-Spur (`recordComdirectPush`, `categorization-gdrx8`:“ wird zu „aus der Review-Spur (`recordImportPush`, `categorization-gdrx8`:“
  3. „`Server.BankImport.fetchAndBook` `Ledger.CommandHandlers.pushComdirectImports` (Port `BookImports`)“ wird zu „`Server.BankImport.fetchAndBook` `Ledger.CommandHandlers.pushBankImports` (Port `BookImports`)“
  4. „ebenso `ComdirectImportCandidate.ExistingEntryImportId`.“ wird zu „ebenso `ExistingEntryImportId` des Kandidaten.“
  5. „`knownComdirectImports` liest dieselbe Entscheidung vorab für den ganzen Abruf in zwei Abfragen (`findEntriesByLinks`, `loadEntries`).“ wird zu „`knownImports` liest dieselbe Entscheidung vorab für den ganzen Abruf in zwei Abfragen (`findEntriesByLinks`, `loadEntries`). Seit banking-import-qtta4 (ADR 0102 Punkt 7) heißen Kandidat, Ausgang, Ergebnis und Befehl quellneutral (**Import-Kandidat**: `ImportCandidate` mit `Origin` statt `ComdirectReference`, `ImportPushOutcome`, `ImportPushResult`, `pushBankImports`, `recordImportPush`, `knownImports`), Entstehung, Wartemarke, Verknüpfung und Push-Fehlschlag tragen den Actor der Herkunft (`importActorOf`), die Review-Schritte ihren eigenen.“
  Mit diesen Handänderungen endet `npm run check:readme-delta -- --bc ledger` mit Exit 0 (in Iteration 2 erneut in einer Kopie geprüft). „Ganz nachlesen“: BuchungÜbernehmen (gemeinsam `WrittenNotLinked`) nachgezogen (Handänderungen 1 und 2); BuchungÜbernehmen (Comdirect-Import-Push) nachgezogen (Handänderungen 3 bis 5); BuchungÄndern, PrüfvermerkSetzen, SplitSetzen, KategorieFürAuswahlSetzen, Lesen für eine Auswahl, ÜbertragSetzen, BuchungErfassen und PayeeÄndern passt (gemeinsam nur Begriffe aus **Schreib-Sperre**, dort ändert sich allein der Name des Import-Pushs).

**Für pf5n2 und ledger-jebte (Hinweis, kein Ticket)**
- `ImportOrigin` hat nur `FromComdirect`; `recordImportPush` zerlegt es per Einzelfall-Muster, der Compiler meldet die Stelle, sobald `FromIng` dazukommt.
- `matchesByReference` (Duplikat über `Ref:` im YNAB-Memo) gilt für jede Quelle; für ING-Buchungen ohne Referenz bei pf5n2 prüfen.

**Für die Kann-Sammlung banking-import**
- `Shared.Domain.matchesImportId` wird im Server nicht mehr aufgerufen, nur noch in `YnabClientTests`.
- `loadYnabTransactionsForImport` liest über `Persistence.Settings.getSetting`, nicht über den `setting`-Parameter von `liveImportTargetWith` (wie vorher).
