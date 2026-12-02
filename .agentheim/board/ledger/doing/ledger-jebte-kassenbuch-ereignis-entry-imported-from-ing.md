---
id: ledger-jebte
title: "Kassenbuch-Ereignis `EntryImportedFromIng` mit Actor `IngImport`, Herkunft „ING-Import“ und `ING:`-Schlüssel überall als BB-eigene import_id"
status: doing
type: feature
context: ledger
created: 2026-11-22
completed:
depends_on: [banking-import-qtta4]
blocks: [banking-import-pf5n2]
tags: [fints, ing, events, money, server]
related_adrs: [0102, 0083, 0093, 0058, 0032, 0021]
related_research: []
prior_art: [banking-import-d0fey, ledger-nnd2f]
---

## Why
Teil von banking-import-r28hx (ING per FinTS). ADR 0102 Punkt 7 empfiehlt ein eigenes Ereignis statt einer neuen
Payload-Version des Comdirect-Ereignisses; der tactical-modeler hat das bestätigt. Beim Lesen fielen Stellen auf, an denen
ING-Buchungen still falsch liefen, weil dort Wildcards oder der feste Präfix `BB:` stehen: ohne `importid`-Verknüpfung bucht
jeder Abruf neu, Split und Ersatz wären gesperrt, und die Zusammenlegung mit YNAB-Überträgen fände sie nicht.

## What
- `src/Server/Ledger/Events.fs`: Ereignis `EntryImportedFromIng`, Schema-Version 1, Payload
  `{ AccountId; ImportId; Date; Amount; Payee; Memo; Cleared; Approved }` (Payee und Memo wie im vorbereiteten Request,
  `Cleared = Uncleared`, `Approved = false`; keine Flag-Felder, keine IBAN). Actor `IngImport` in `Actor`,
  `actorToColumns`, `actorFromColumns`. `categorySettingEventTypes` nachziehen.
- `src/Server/Ledger/Domain.fs`: Entstehungs-Zweig in `apply` wie für `EntryImportedFromComdirect` (`FlagColor = None`);
  `isCreationEvent` (Wildcard `| _ -> false`) und `linksFrom` (Wildcard) bekommen den Fall; neue Verknüpfung
  `EntryLinkSystem.IngSystem` („ing“, Wert gleich `import_id`) neben `importid`. `mergeRejection` behandelt „Bankimport“ als
  `ComdirectSystem` oder `IngSystem`.
- `src/Server/Ledger/CommandHandlers.fs`: `ImportOrigin.FromIng`; `recordImportPush` wählt Ereignis und Actor aus `Origin`;
  `EntryHeldAsPossibleDuplicate`, `EntryPushToYnabFailed` und `EntryLinkedToYnab` aus dem Push tragen bei ING den Actor
  `IngImport`. `splitLocksOf` und der Ersatzweg halten `BB:` und `ING:` für BB-eigen (eine Hilfsfunktion
  `isBbOwnImportId` in `Shared.Domain` oder `Ledger.Domain`).
- `src/Shared/Domain.fs`: `LedgerOrigin.ImportedFromIng`, `originLabel` „ING-Import“. `QueryHandlers.originOf`, der
  Historien-Satz „ING-Import angelegt: <Payee>, <Betrag>“ (Vorbild `describeImportedFromComdirect`) mit Betrag in der
  Betragsspalte, der Badge im Kassenbuch („IMPORT“ wie Comdirect, `src/Client/Components/Ledger/View.fs`).

## Acceptance criteria
- [ ] 1. GIVEN ein leeres Konto WHEN `EntryImportedFromIng` angewendet wird THEN entsteht eine Buchung mit Datum, Betrag,
      Payee, Memo, unbestätigt, ohne Flag, Herkunft `ImportedFromIng`. GIVEN dieselbe Buchung WHEN ein zweites
      Entstehungs-Ereignis (jedes der vier) kommt THEN lehnt `apply` laut ab (Test je Paar ING/anderes).
- [ ] 2. GIVEN eine ING-Buchung im Kassenbuch WHEN `knownImports` mit ihrem Schlüssel fragt THEN findet es sie über die
      `importid`-Verknüpfung ohne Konto. Regressionsnähe: mit der alten Wildcard in `linksFrom` ist der Test rot (lokal gezeigt).
- [ ] 3. GIVEN eine ING-Buchung mit `ING:`-Schlüssel WHEN Roman sie in BB aufteilt oder ein Ersatz geschrieben wird THEN
      ist das erlaubt wie bei einer `BB:`-Buchung, und die Ersatz-`import_id` ist `ING:…:r1`. GIVEN eine `YNAB:`- oder
      fremde `import_id` THEN bleibt die Sperre wie heute (intakt-Szenario).
- [ ] 4. GIVEN eine ING-Buchung und eine YNAB-Beobachtung, die sie als Übertragsseite zeigt WHEN der Spiegel zusammenlegt
      THEN behandelt `mergeRejection` sie wie eine Comdirect-Buchung (Fall aus ledger-nnd2f mit ING nachgebildet).
- [ ] 5. `actorFromColumns` liest `IngImport` rund (schreiben, lesen, gleich); ein unbekannter Actor bleibt `Error`.
- [ ] 6. GIVEN ein `ImportCandidate` mit `FromIng` WHEN `pushBankImports` läuft (Fake-Push wie in den Comdirect-Tests)
      THEN stehen `EntryImportedFromIng`, die Regel-Kategorisierung und je nach Ausgang `EntryLinkedToYnab`,
      `EntryPushToYnabFailed` oder `EntryHeldAsPossibleDuplicate` mit Actor `IngImport` im Log, dieselben Ausgangsfälle wie
      die Comdirect-Vorlage (Test-Doktrin Punkt 4).
- [ ] 7. Historie zeigt „ING-Import angelegt: <Payee>, <Betrag>“, die Herkunft im Detail heißt „ING-Import“
      (Test über `QueryHandlers`, nicht im Browser).
- [ ] 8. README `ledger`: Actor-Liste, **Entstehung** (vier Ereignisse), Ereignis `EntryImportedFromIng`, Herkunft, Verknüpfung
      `ing`; geprüft mit `npm run check:readme-delta`, Liste „ganz nachlesen“ im Outcome abgearbeitet.
- [ ] 9. `LedgerOrigin` ist ein DU in `src/Shared`: kein neues Pflichtfeld, Fixtures in `scripts/*.test.mjs` brauchen keine
      Änderung; das Outcome bestätigt es mit `grep` nach `originLabel`/`Origin` in den Fixtures.
- [ ] 10. `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
- Folge für den Deploy: Nach dem ersten ING-Ereignis kann ein älteres Image das Kassenbuch nicht mehr lesen
  (`Ledger/Persistence.fs` macht aus einem unbekannten Actor `failwith`). Ein Rollback geht dann nicht mehr ohne Löschen der
  ING-Ereignisse. Steht in infrastructure-kdrft.
- Lena beim Import gibt es für die ING nicht, wie bei Comdirect.
