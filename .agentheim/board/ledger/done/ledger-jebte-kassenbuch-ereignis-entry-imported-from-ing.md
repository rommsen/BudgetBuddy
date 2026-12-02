---
id: ledger-jebte
title: "Kassenbuch-Ereignis `EntryImportedFromIng` mit Actor `IngImport`, Herkunft „ING-Import“ und `ING:`-Schlüssel überall als BB-eigene import_id"
status: done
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

## Verifier note (iteration 1)

**REASONS:**
- Prüfung 5 (README_DELTA gegen den Code), Op `replace` Anker „Herkunft“: der Body streicht „(dahinter ING-Import,“ bei *YNAB-Spiegel*. Das stimmt nach diesem Diff weiter: kein Produktionscode baut `ImportOrigin.FromIng` (nur Typ, `importActorOf`, Zweig in `recordImportPush`, kein Aufrufer). Der ING-Abruf ist banking-import-pf5n2, noch in `todo/`. Heute kommt jede ING-Buchung über den YNAB-Spiegel (`EntryObservedInYnab`, Actor `YnabMirror`). Die README sagt unter **Führung** (Zeile 49) weiter „Heute YNAB-geführt: … ING“, das widerspräche dem Bullet.
- Prüfung 5, neuer Bullet **ING-Import (Kassenbuch)**: „eine ING-Buchung entsteht im Kassenbuch mit dem eigenen Ereignis `EntryImportedFromIng`“ klingt, als passiere das heute. Der Bullet soll sagen, dass die Kassenbuch-Seite bereit ist und das Ereignis erst geschrieben wird, wenn der ING-Abruf da ist (banking-import-pf5n2), und dass ING-Buchungen bis dahin über den YNAB-Spiegel kommen. Alle übrigen Sätze des Deltas und der Handänderungen a) bis g) stimmen mit dem Code.
- OUTCOME, Liste „Ganz nachlesen“, *BuchungÜbernehmen*: „der ING-Abruf selbst kommt mit banking-import-r28hx“ nennt die falsche Id, richtig ist banking-import-pf5n2.
- Optional: README Zeile 762 (Notiz zu ADR 0032) sagt „die drei Entstehungs-Ereignisse tragen den Prüfstand in Schema-Version 2“; `EntryImportedFromIng` ist ein viertes, mit `cleared`/`approved` in Version 1.
- Prüfungen 1 bis 4 bestanden, `./verify.sh` mit `VERIFY: PASS` (dotnet 5774, node 361).

**SUGGESTED_FIX:** Code und Tests bleiben unverändert, nur der RESULT-Block ändert sich (Regel in CLAUDE.md: `VERIFY: PASS` aus Iteration 1 gilt weiter). Im Herkunft-Body „(dahinter ING-Import, …)“ bei *YNAB-Spiegel* lassen, bis banking-import-pf5n2 kommt. Im Bullet **ING-Import (Kassenbuch)** sagen, dass das Ereignis erst mit dem ING-Abruf (banking-import-pf5n2) geschrieben wird und ING-Buchungen bis dahin über den YNAB-Spiegel kommen. r28hx im OUTCOME zu pf5n2. `npm run check:readme-delta` neu.

**ITERATION_HINT:** likely-fixable

## Outcome

Die Kassenbuch-Seite für ING-Buchungen aus dem eigenen Abruf ist bereit: eigenes Ereignis, eigener Actor, und dort, wo bisher Wildcards oder der feste Präfix `BB:` standen, laufen sie wie Comdirect-Buchungen. Heute baut noch kein Produktionscode `FromIng`; das tut erst der ING-Abruf (banking-import-pf5n2). Bis dahin kommen ING-Buchungen über den YNAB-Spiegel (`EntryObservedInYnab`, Actor `YnabMirror`).

Code:
- `src/Server/Ledger/Events.fs`: `EntryImportedFromIngPayload` (`AccountId`, `ImportId`, `Date`, `Amount`, `Payee`, `Memo`, `Cleared`, `Approved`; keine Flag-Felder, keine IBAN), Fall `EntryImportedFromIng`, Typname, Schema-Version 1, Codec (`encodeImportedFromIng`, `decodeImportedFromIng`), `decodePayload` für Version 1, `categorySettingEventTypes`. Actor `IngImport` in `Actor`, `actorToColumns`, `actorFromColumns`.
- `src/Server/Ledger/Domain.fs`: `LinkSystem.IngSystem` („ing“); `isCreationEvent` mit vier Entstehungen; `apply` legt die Buchung ohne Flag und ohne Kategorie an; `linksFrom` stiftet `importid` und `ing`, beide mit dem Schlüssel; `ImportOrigin.FromIng` (liegt seit banking-import-qtta4 in `Ledger.Domain`, nicht in `CommandHandlers`), `importActorOf FromIng = IngImport`, `recordImportPush` mit eigenem Zweig (die Lena-Farbe wird bei der ING nicht gelesen); neue Funktion `isBbOwnImportId` (`BB:` oder `ING:`); `mergeRejection` sieht `comdirect` oder `ing` als Bankimport. Der Grund `NotTransferIntoComdirectImport` heißt jetzt `NotTransferIntoBankImport`, die Log-Zeile „BB legt nur einen Bankimport (Comdirect oder ING) in einen Übertrag zusammen“ (`CommandHandlers.fs`).
- `src/Server/Ledger/CommandHandlers.fs`: `splitLocksOf` und der Ersatzweg in `setEntrySplits` fragen `isBbOwnImportId`. `pushBankImports` war schon quellneutral (`importActorOf`), Wartemarke, Fehlschlag und Verknüpfung tragen damit `IngImport`.
- `src/Shared/Domain.fs`: `LedgerOrigin.ImportedFromIng`, `originLabel` „ING-Import“. `src/Server/Ledger/QueryHandlers.fs`: `originOf IngImport`, Historien-Satz „ING-Import angelegt: <Payee>, <Betrag>“, `historyAmountOf`. `src/Client/Components/Ledger/View.fs`: `historyWhoTag` „IMPORT“ wie Comdirect.

Tests (erfundene Daten), je Kriterium:
1. `LedgerIngImportTests` „EntryImportedFromIng legt eine unbestätigte Buchung ohne Flag und ohne Kategorie an“; Paare: `LedgerTests` „zwei Entstehungs-Ereignisse auf derselben Buchung schlagen fehl“ um ING erweitert (alle 4x4 Paare).
2. `LedgerIngImportTests` „knownImports findet eine ING-Buchung über ihren Schlüssel ohne Konto“. Lokal gezeigt: mit `linksFrom` ohne ING-Fall (wie die alte Wildcard) rot, ebenso der ING-Spiegel-Lauf und der ING-Ersatz.
3. `LedgerSplitReadTests` „eine Split-Buchung mit ING-Schlüssel ist änderbar wie eine mit BB-import_id“, `LedgerSplitWriteTests` „Ändern einer aufgeteilten ING-Buchung: DELETE, danach POST mit import_id ING:…:r1“. Intakt: die bestehenden `YNAB:`-Tests („Sperre: Ändern und Aufheben einer Split-Buchung mit import_id YNAB:“, „fremde import_id sperrt nur Ändern und Aufheben einer Split-Buchung“) bleiben grün. Mutant `isBbOwnImportId` nur mit `BB:`: beide ING-Tests rot.
4. `LedgerYnabMergeTests` „Übertrag, aufgenommene ist ein ING-Import, legt zusammen; ohne Übertrag nicht“ (rein) und „von YNAB abgeglichener ING-Import bleibt nicht doppelt im Kassenbuch“ (Spiegel-Lauf, Fall aus ledger-nkwqb/ledger-nnd2f mit ING, `ingIncident`). Mutant `mergeRejection` nur mit `comdirect`: beide rot.
5. `LedgerIngImportTests` „IngImport übersteht die Persistenzform, ein unbekannter Actor bleibt ein Fehler“; `LedgerTests` „Actor ueberlebt die Persistenzform“ um `IngImport` (und `Bob`) erweitert.
6. `LedgerIngImportTests`, Gruppe „Befehle und Sichten“: verknüpft (Entstehung, Regel, Korrektur, Verknüpfung mit `IngImport`, `Rule`, `UserInBb`, `IngImport`), Push-Fehler (`EntryPushToYnabFailed` mit `IngImport`), YNAB kennt die import_id schon (nur die Entstehung), unsicheres Duplikat (`EntryHeldAsPossibleDuplicate` mit `IngImport`, kein Push). Dazu rein `recordImportPush` mit `FromIng`.
7. `LedgerIngImportTests` „Historie: ING-Import angelegt mit Payee und Betrag, …“ (`ReadModel.toHistoryLine`), „die Herkunft einer ING-Buchung heißt ING-Import, die Historie zeigt IMPORT“ und „die Herkunft im Detail einer ING-Buchung heißt ING-Import“ (`getLedgerEntry`).
8. README-Delta (ledger) geprüft mit `npm run check:readme-delta -- --bc ledger`, Exit 0. Liste „ganz nachlesen“:
   - `## Key events` *EntryHeldAsPossibleDuplicate* (`importActorOf`): nachgezogen, Handänderung b).
   - `## Key events` *EntryMergedIntoOtherObservedInYnab* (`comdirect`): passt (bei einer ING-Buchung ist `AbsorbedComdirectReference` `None`, der Satz fällt auf Payee, Datum und Betrag zurück).
   - `## Key commands` *BuchungÜbernehmen* (`recordImportPush`): passt (der ING-Abruf selbst kommt mit banking-import-pf5n2).
   - `## Key commands` *SplitSetzen* (`Reconciled`, „fremder `import_id`“): passt, fremd heißt jetzt nicht `isBbOwnImportId`.
   - `## Key commands` *BuchungÜbernehmen (Comdirect-Import-Push)*: passt (seit qtta4 quellneutral beschrieben).
   - `## Ereignisse` `EntryReplacedInYnab` (`:r<n>`): passt.

   Handänderungen für den Conductor (Bullets und Absätze ohne fetten Kopf in der ledger-README auf main), wörtlich. Jede nennt `IngImport` bzw. `EntryImportedFromIng` als erst ab banking-import-pf5n2 geschrieben. Geprüft: Handänderungen a) bis h) auf eine Kopie der README angewendet, darauf `node scripts/readme-delta-check.mjs --bc ledger --delta <Delta>` (gleich `npm run check:readme-delta`), Exit 0.
   a) `## Key events`, *EntryPushToYnabFailed*: alt „Actor `ComdirectImport`, `QuickAdd`, `Bob` bzw. `UserInBb` (Erneut senden“ neu „Actor `ComdirectImport`, `IngImport` (ab banking-import-pf5n2), `QuickAdd`, `Bob` bzw. `UserInBb` (Erneut senden“ (Zeilenumbrüche wie im Original, „\n“ hier als Leerzeichen gelesen).
   b) `## Key events`, *EntryHeldAsPossibleDuplicate* (1): alt „hält eine neu gebuchte Comdirect-Buchung als unsicheres Duplikat zurück“ neu „hält eine neu gebuchte Bank-Buchung (Comdirect, ab banking-import-pf5n2 auch ING) als unsicheres Duplikat zurück“ (Zeilenumbrüche wie im Original, „\n“ hier als Leerzeichen gelesen).
   b) `## Key events`, *EntryHeldAsPossibleDuplicate* (2): alt „Version 1, Actor `ComdirectImport`. `apply` setzt `Entry.PossibleDuplicate`“ neu „Version 1, Actor der Herkunft (`importActorOf`: `ComdirectImport`, ab banking-import-pf5n2 auch `IngImport`). `apply` setzt `Entry.PossibleDuplicate`“ (Zeilenumbrüche wie im Original, „\n“ hier als Leerzeichen gelesen).
   c) `## Ereignisse`, Absatz **Actor:**: alt „**Actor:** `YnabMirror | ComdirectImport | Rule of RuleId | UserInBb | QuickAdd | Bob | OrderIdMatch of orderId: string`.“ neu „**Actor:** `YnabMirror | ComdirectImport | IngImport | Rule of RuleId | UserInBb | QuickAdd | Bob | OrderIdMatch of orderId: string`. `IngImport` (ADR 0102, ledger-jebte) ist der Urheber der Buchungen aus dem ING-Import, Anzeigename „ING-Import“ (`Shared.Domain.originLabel ImportedFromIng`), additiv ohne Schema-Änderung. Geschrieben wird er erst mit dem ING-Abruf (banking-import-pf5n2), bis dahin kommen ING-Buchungen über den Spiegel (`YnabMirror`); ein älteres Image liest ihn nicht.“ (Zeilenumbrüche wie im Original, „\n“ hier als Leerzeichen gelesen).
   d) `## Ereignisse`, Absatz **Entstehung:**: alt „**Entstehung:** Eine Buchung entsteht mit genau einem von `EntryObservedInYnab`, `EntryImportedFromComdirect`, `CashExpenseAdded`.“ neu „**Entstehung:** Eine Buchung entsteht mit genau einem von `EntryObservedInYnab`, `EntryImportedFromComdirect`, `EntryImportedFromIng`, `CashExpenseAdded`.“ (Zeilenumbrüche wie im Original, „\n“ hier als Leerzeichen gelesen).
   e) `## Ereignisse`, **Entscheidungen**, neuer Punkt nach `EntryImportedFromComdirect` (der Text ab „- `EntryImportedFromIng`“ ist ein eigener Listenpunkt in neuer Zeile): alt „(ADR 0064). Historie: "Lena gefragt beim Import".“ neu „(ADR 0064). Historie: "Lena gefragt beim Import". - `EntryImportedFromIng` (ledger-jebte, ADR 0102 Punkt 7): ING-Buchung beim Push angelegt, ohne Kategorie, Schema-Version 1, Actor `IngImport`. Payload `accountId`, `importId` (der `ING:`-Schlüssel), `date`, `amount`, `payee`, `memo`, `cleared` (immer `Uncleared`), `approved` (immer `false`); keine Flag-Felder, keine Comdirect-Reference, keine IBAN. `linksFrom` stiftet `importid` und `ing`. Historie: „ING-Import angelegt: <Payee>, <Betrag>“. Geschrieben erst mit dem ING-Abruf (banking-import-pf5n2), bis dahin kommen ING-Buchungen als `EntryObservedInYnab` über den Spiegel.“ (Zeilenumbrüche wie im Original, „\n“ hier als Leerzeichen gelesen).
   f) `## Ereignisse`, Punkt `EntryPushToYnabFailed`: alt „Schema-Version 1, Actor `ComdirectImport`, `QuickAdd`, `Bob` bzw.“ neu „Schema-Version 1, Actor `ComdirectImport`, `IngImport` (ab banking-import-pf5n2), `QuickAdd`, `Bob` bzw.“ (Zeilenumbrüche wie im Original, „\n“ hier als Leerzeichen gelesen).
   g) `## Ereignisse`, Absatz **Verknüpfung:**: alt „aus der Push-Antwort (Actor `ComdirectImport`, `QuickAdd` bzw. `Bob`,“ neu „aus der Push-Antwort (Actor `ComdirectImport`, `IngImport` ab banking-import-pf5n2, `QuickAdd` bzw. `Bob`,“ (Zeilenumbrüche wie im Original, „\n“ hier als Leerzeichen gelesen).
   h) Abschnitt mit den Konzept-Voraussetzungen, Punkt **Prüfvermerk und Flags im Spiegel** (Notiz zu ADR 0032): alt „die drei   Entstehungs-Ereignisse tragen den Prüfstand in Schema-Version 2.“ neu „die drei   Entstehungs-Ereignisse von damals tragen den Prüfstand in Schema-Version 2, das vierte,   `EntryImportedFromIng` (ledger-jebte), trägt `cleared` und `approved` seit seiner Version 1.“ (Zeilenumbrüche wie im Original, „\n“ hier als Leerzeichen gelesen).
   Kein Delta für einen anderen BC.
9. `LedgerOrigin` ist ein DU, kein neues Pflichtfeld. `grep -rlE "ImportedFromComdirect|originLabel|Origin:" scripts/*.mjs` findet `budget-history.test.mjs`, `layout-states.mjs`, `ledger-filter-bar.mjs`, `ledger-status-column.mjs`; dort stehen nur bestehende Fälle (`ImportedFromComdirect` einmal, `Origin: { Decision: origin }` dreimal aus budgeting). Keine Fixture-Änderung nötig.
10. `./verify.sh`: VERIFY: PASS (dotnet 5774 grün, 16 opt-in übersprungen, node 361 grün).

Kein neues ADR: die Wahl eines eigenen Ereignisses steht in ADR 0102 Punkt 7. Die Deploy-Folge (kein Rollback nach dem ersten ING-Ereignis) steht in infrastructure-kdrft und im neuen README-Bullet **ING-Import (Kassenbuch)**.

Iteration 2 (Verifier-Fund, nur RESULT-Block): Herkunft behält „(dahinter ING-Import, …)“ beim YNAB-Spiegel, *ING-Import* steht daneben mit „entsteht erst mit dem ING-Abruf banking-import-pf5n2“; der Bullet **ING-Import (Kassenbuch)** sagt, dass die Kassenbuch-Seite bereit ist und das Ereignis erst mit banking-import-pf5n2 geschrieben wird; `ing`-Verknüpfung, Ersatz und Import-Kandidat nennen pf5n2 ebenso; Handänderungen a) bis g) entsprechend, neu h) (viertes Entstehungs-Ereignis in der Notiz zu ADR 0032). Code und Tests unverändert, `VERIFY: PASS` aus Iteration 1 gilt.
