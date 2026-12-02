---
id: banking-import-qtta4
title: "Abruf mit Buchen wird quellneutral (ImportScheme, ImportCandidate, BankFetchFailed ohne ComdirectError), Comdirect verhält sich unverändert"
status: doing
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
