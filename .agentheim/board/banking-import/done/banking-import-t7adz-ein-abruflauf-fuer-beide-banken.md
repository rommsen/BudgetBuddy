---
id: banking-import-t7adz
title: "Ein Abruflauf für beide Banken: „Abrufen“ und „Automatisch abrufen“ holen erst die ING, dann Comdirect, mit Zahlen je Bank"
status: done
type: feature
context: banking-import
created: 2026-11-22
completed:
depends_on: [banking-import-pf5n2]
blocks: [banking-import-kxjj1, banking-import-n4z2a]
tags: [fints, ing, comdirect, sync, server, remoting]
related_adrs: [0102, 0093, 0083, 0071, 0103]
related_research: []
prior_art: [banking-import-t4raw, banking-import-d0fey]
---

## Why
Teil von banking-import-r28hx (ING per FinTS). Roman (2026-11-22): Takt gemeinsam mit Comdirect. „Abrufen“ und
„Automatisch abrufen“ holen beide Banken nacheinander, ein Schalter, ein Intervall, ein Ergebnis mit Zahlen je Bank. Eine
Bank ohne Einrichtung wird übersprungen.

## What
- Reihenfolge: ING (Girokonto, dann Extra-Konto), danach Comdirect, alles unter einem `ImportPorts.Gate`. Die ING braucht
  keine TAN und ist fertig, bevor Comdirect eventuell auf die TAN wartet. `confirmTan` macht danach nur Comdirect.
- Shared (ADR 0103): `ImportBank = Comdirect | Ing`,
  `BankSkipReason = NotSetUp | NotConnected | LoginBlocked of message`,
  `BankOutcome = BankRan of counts: FetchCounts * problem: string option | BankSkipped of BankSkipReason`,
  `BankFetch = { Bank: ImportBank; Outcome: BankOutcome }`, `SyncSession.Banks: BankFetch list` (neues Pflichtfeld).
  `Counts` bleibt die Summe (reine Funktion `totalCounts`), damit `resultSentence` und die Spalten in `sync_sessions` gelten.
- Persistenz: neue Tabelle `sync_session_banks` (`session_id`, `bank`, `outcome`, Zählspalten, PK `session_id, bank`),
  wiederholbar über `initializeDatabase`; unbekannte Bank ist `failwith`. Ein Lauf bleibt eine Zeile in `sync_sessions`;
  `isAutoFetchDue` und `latestFinishedStartedAt` bleiben.
- Status des Laufs: `Completed`, wenn mindestens eine gelaufene Bank ohne Problem ist; Comdirect braucht eine TAN:
  `AwaitingTan`, die ING steht schon in `Banks`; `Failed` nur, wenn jede gelaufene Bank ein Problem hat. Ohne eingerichtete
  Bank der Fehler vor der Sitzung wie heute.
- `startSyncWith` bricht ohne Comdirect-Zugangsdaten nicht mehr ab, wenn die ING eingerichtet ist (heute
  `BankImport.fs`, Fall `settings.Comdirect = None`).
- `runAutoFetchWith` überspringt je Bank (Comdirect nicht `Connected`, ING gesperrt oder nicht eingerichtet) und schreibt nur,
  wenn mindestens eine Bank lief. Ist Comdirect nicht verbunden, läuft die ING trotzdem (bewusste Verhaltensänderung).
- Schalter und Intervall bleiben `SyncSettings.AutoFetchEnabled` und `AutoFetchIntervalMinutes`; sie gelten für beide Banken.
  Der Text am Schalter („… Eine Push-TAN fragt es nie an.“) bleibt richtig.

## Acceptance criteria
- [ ] 1. GIVEN ING und Comdirect eingerichtet und verbunden WHEN „Abrufen“ THEN ruft BB erst Girokonto, dann Extra-Konto,
      dann Comdirect (Reihenfolge der Fake-Aufrufe im Test), und die Sitzung trägt drei Zahlenblöcke in zwei `BankFetch`
      (ING als Summe beider Konten) und `Counts` als Summe.
- [ ] 2. GIVEN die ING lehnt ab und Comdirect gelingt WHEN „Abrufen“ THEN `Completed`, `Banks` hat ING mit `BankRan` und
      Problem (Meldung aus banking-import-jjwms) und Comdirect mit Zahlen.
- [ ] 3. GIVEN Comdirect braucht eine TAN WHEN „Abrufen“ THEN hat die ING schon gebucht, die Sitzung ist `AwaitingTan`; WHEN
      `confirmTan` THEN fragt BB die ING nicht erneut.
- [ ] 4. GIVEN nur die ING eingerichtet WHEN „Abrufen“ THEN läuft die ING, Comdirect `BankSkipped NotSetUp`. GIVEN keine Bank
      eingerichtet THEN der Fehler vor der Sitzung wie heute.
- [ ] 5. Automatischer Abruf: GIVEN Comdirect `Disconnected` und die ING eingerichtet WHEN fällig THEN läuft die ING, Comdirect
      `BankSkipped NotConnected`, der Lauf steht in der Historie. GIVEN beide übersprungen THEN schreibt er nichts und bleibt
      fällig (wie heute). Der automatische Abruf hebt keine ING-Sperre auf und startet nie eine Challenge.
- [ ] 6. GIVEN ein laufender automatischer Lauf hält das Gate WHEN „Abrufen“ THEN wartet es und fragt keine Bank doppelt
      (Invariante ein Abruf zur Zeit).
- [ ] 7. `sync_session_banks` wird auf einer bestehenden Datenbank angelegt, ohne alte Zeilen zu verändern; alte Sitzungen
      lesen sich mit `Banks = [Comdirect, BankRan Counts]`.
- [ ] 8. Fable.Remoting: `SyncSession.Banks` ist ein neues Pflichtfeld; jede Fixture in `scripts/*.test.mjs` und
      `scripts/layout-states.mjs` mit einer `SyncSession` zieht im selben Schritt mit (Liste im Outcome), `npm run test:scripts` grün.
- [ ] 9. Zustandsfälle über alle Reihenfolgen (Test-Doktrin Punkt 20 sinngemäß auf dem Server): Aufzählung der Kombinationen
      Comdirect {nicht eingerichtet, verbunden, TAN nötig, Fehler} mal ING {nicht eingerichtet, gelingt, Ablehnung, gesperrt,
      nicht erreichbar} gegen ein Orakel für Status und `Banks`.
- [ ] 10. README `banking-import`: **Sync-Sitzung**, **Automatisch abrufen**, **Abruf mit Buchen**, **Invariante ein Abruf zur
      Zeit**, **Invariante automatischer Abruf**, neue **Invariante ein Lauf, alle Banken**; geprüft mit
      `npm run check:readme-delta`, Liste „ganz nachlesen“ im Outcome.
- [ ] 11. `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
- Entschieden (Roman, 2026-11-22): eine Sitzung je Lauf mit Zahlen je Bank, ADR 0103 angenommen.
- Die Anzeige im Client (Sheet, Übersicht, Zu tun) ist banking-import-kxjj1, der Platz des Schalters banking-import-n4z2a.

## Outcome

„Abrufen“ und „Automatisch abrufen“ sind ein Lauf über beide Banken (ADR 0103): erst die ING (Girokonto, dann Extra-Konto) über `runIngFetchWith`, dann Comdirect, unter einem `ImportPorts.Gate`, eine Sitzung mit `Banks` je Bank und `Counts` als Summe. `runIngFetchWith` hat damit seinen Aufrufer in der Produktion. `./verify.sh`: VERIFY: PASS (dotnet 5951 grün, 17 opt-in übersprungen; node 384 grün).

**Code**
- `src/Shared/Domain.fs`: `ImportBank = Comdirect | Ing`, `BankSkipReason = NotSetUp | NotConnected | LoginBlocked of message`, `BankOutcome = BankRan of counts * problem | BankSkipped of BankSkipReason`, `BankFetch`, neues Pflichtfeld `SyncSession.Banks`, rein `addFetchCounts` und `totalCounts`.
- `src/Server/BankImport.fs`:
  - Port `IngFetchPort` (`IsSetUp`, `Run: SyncTrigger -> Async<BankOutcome>`) als Feld `ImportPorts.Ing`, dazu `ingNotSetUp`. Als Funktionswerte, weil `Ing/IngImport.fs` nach `BankImport.fs` kompiliert.
  - `SyncSessions`: neu `AddBank`, `Complete` ohne Zahlen (die Summe hält `AddBank`).
  - Rein `runStatusOf`: Endstand aus den Banken. Dazu `bankName` und `noBankAskedText`.
  - `startSyncWith`: ohne eingerichtete Bank der Fehler vor der Sitzung wie bisher. Sonst `runManual`: ING, dann Comdirect (`requireTan`, `fetchOrRequireTan` liefern jetzt ein `ComdirectLeg`), Ende über `finishRun`. Lief nur Comdirect, bekommt der Aufrufer ihren Fehlertyp wie bisher, lief auch die ING, `TransactionFetchFailed` mit der Meldung der Sitzung. Bei `AwaitingTan` wird die Sitzung mit dem ING-Ergebnis gespeichert.
  - `confirmTanWith`: nur Comdirect, Ende über `finishRun`.
  - `runAutoFetchWith`: erst `Ing.Run Scheduled`, dann Comdirect (`autoFetchComdirect`), je Bank übersprungen; der Eintrag in der Historie entsteht, sobald die erste Bank lief; lief keine, nichts geschrieben (`AutoFetchSkipped` mit dem Grund von Comdirect).
- `src/Server/Ing/IngImport.fs`: `runIngFetchWith` hält das `ImportPorts.Gate` nicht mehr selbst, der Abruflauf hält es (`ImportGateBusy` entfällt, `IngFetchBusy` ohne Feld, Satz `ingBusyText`). Neu `ingIsSetUpWith`, rein `ingBankOutcomeOf`, `ingFetchPortWith`.
- `src/Server/Persistence.fs`: Tabelle `sync_session_banks` (PK `session_id, bank`, Ergebnis, Satz, Zählspalten), Spalte `sync_sessions.banks_recorded` (alte Zeilen 0). Lesen in einer Abfrage `IN @Ids`, Schreiben mit der Sitzung in einer Transaktion. Unbekannte Bank und unbekanntes Ergebnis sind `failwith`. `initializeDatabaseOn conn` aus `initializeDatabase` gezogen (für den Migrationstest).
- `src/Server/SyncSessionManager.fs`: `addBank`, `completeSession ()`.
- `src/Server/Api.fs`: `importTargetOfAccountWith`, `loadYnabTransactionsOfAccount`, `liveResolveTargetOfAccountWith` (YNAB-Konto als Text statt Settings-Schlüssel), `liveIngImportTargetWith`, `liveImportPortsWithoutIng`, `liveIngImportPorts ()` und `liveImportPorts` mit `Ing = ingFetchPortWith liveIngImportPorts`.

**Stellen mit Live-Port (Test-Doktrin Punkt 3)**
- `liveImportPorts.Ing`, `liveIngImportPorts` (Import, `IngSettings.livePorts ()`, Ziel), `liveIngImportTargetWith` (YNAB-Abgleich und Ziel aus dem Importkonto) und `AddBank = SyncSessionManager.addBank`: neuer Strukturwächter `ingFetchRunWiringGuardTests` in `src/Tests/StructureGuardTests.fs`, mit zehn Ersetzungen als Gegenbeweis und auskommentiert.
- `startSync`, `confirmTan` und `runAutoFetch` (`Import = liveImportPorts`) belegt der bestehende `apiWirings`.
- `ingFetchPortWith` → `runIngFetchWith` ist per Verhalten belegt, die Tests bauen die ING genau darüber.

**Tests** (`src/Tests/FetchRunTests.fs`, 20 Fälle). Echter Weg `ingFetchPortWith` → `runIngFetchWith` mit gefälschtem FinTS-Dienst, Comdirect-Fake-Port, Fake-YNAB-Ziele, In-Memory-Kassenbuch.
- Kriterium 1: Reihenfolge der Aufrufe `ING Giro`, `ING Extra`, `Comdirect`; zwei `BankFetch`, ING als Summe beider Konten, `Counts` gleich `totalCounts`.
- Kriterium 2: 9942 bei der ING, Comdirect gelingt: `Completed`, ING `BankRan` mit dem 9942-Satz.
- Kriterium 3: TAN: ING gebucht und in der gespeicherten Sitzung, `AwaitingTan`; nach `confirmTan` keine zweite ING-Anfrage.
- Kriterium 4: nur ING (Comdirect `BankSkipped NotSetUp`, keine Challenge); keine Bank: Fehler vor der Sitzung, auch die Konto-Id-Meldung.
- Kriterium 5: Comdirect getrennt, die ING läuft, ein Eintrag `Scheduled`; beide übersprungen, nichts geschrieben; Sperre ohne 9942 bleibt im automatischen Abruf stehen, kein Aufruf, keine Challenge.
- Kriterium 6: automatischer Lauf hält das Gate mitten im ING-Aufruf. „Abrufen“ wartet und fragt in der Zeit keine Bank, danach je Lauf jede Bank einmal, nie zwei ING-Aufrufe zugleich, die Buchung einmal in YNAB.
- Kriterium 7: Migration auf einer alten `sync_sessions` (isolierte DB, zweimal `initializeDatabaseOn`, alte Zeile unverändert, `banks_recorded` 0). Alte Sitzungen lesen sich als `[Comdirect, BankRan Counts]`, gescheiterte mit ihrer Meldung. Rundreise aller Ergebnisarten. Unbekannte Bank wird gemeldet.
- Kriterium 9: zwei Aufzählungen gegen ein Orakel aus ADR 0103 (Endstand und Art je Bank).
  - „Abrufen“: Comdirect {nicht eingerichtet, verbunden, TAN nötig, Fehler} × ING {nicht eingerichtet, gelingt, Ablehnung, gesperrt, nicht erreichbar}.
  - Automatisch: Comdirect {nicht eingerichtet, verbunden, getrennt, Fehler} × dieselben ING-Lagen, dazu „nie eine Challenge“ und „die Sperre steht“.
- Secrets (Doktrin 14): sieben Fehlerarten der ING (9942, andere Ablehnung, 502, Timeout, Dialogfehler, 500, unlesbarer Auszug). Weder in der Sitzung noch in der gespeicherten Historie stehen Kennung, PIN oder IBAN. Probleme sind feste Sätze.
- Rein: `runStatusOf` (Namen bei zwei Banken, ohne Namen bei einer, Sperre wenn keine lief) und `ingBankOutcomeOf`.
- Mutationsgegenprobe, je lokal angewendet und zurückgedreht: ING in „Abrufen“ nie gefragt (7 rot), ING im automatischen Abruf nie gefragt (3 rot), `runStatusOf` immer `Completed` (4 rot), Historien-Eintrag auch ohne gelaufene ING (3 rot). Die Aussage gilt nur für diese vier Mutanten.
- Angepasst: `BankImportTests` (Sitzungs-Probe mit `AddBank`, `Ing = ingNotSetUp`), `IngImportTests` (`IngFetchBusy` ohne Feld; der Fall „Hält ein anderer Abruf das Gate, überspringt der automatische Lauf“ ist entfallen, weil `runIngFetchWith` das Gate nicht mehr nimmt; das Verhalten prüfen jetzt „ein Abruf von Hand hält das Gate“ in `BankImportTests` und Kriterium 6), `Banks` in den Sitzungen von `FetchSheetTests`, `OverviewTodoTests`, `PwaTests`, `SyncStartOrderTests`, `PersistenceTypeConversionTests`.

**Fable.Remoting-Fixtures (Kriterium 8)**: Alle Fixtures mit einer `SyncSession` laufen über `syncSession` in `scripts/layout-states.mjs`, jetzt mit `Banks` (ING `BankSkipped NotSetUp`, Comdirect `BankRan` mit den Zahlen, bei `AwaitingTan` nur die ING). Genutzt von den Zuständen in `layout-states.mjs` und von `scripts/sync-start.test.mjs`. Andere Fixtures mit `SyncSession` gibt es nicht (`grep` nach `Trigger`, `StartedAt`, `getSyncHistory`, `getCurrentSession`; sonst liefern sie `null` oder `[]`). Der Client liest `Banks` nicht (Anzeige: banking-import-kxjj1), er kompiliert unverändert.

**Entscheidungen beim Bau** (innerhalb ADR 0103, kein eigenes ADR)
- Comdirect mit Zugangsdaten, aber ohne Konto-Id, gilt als nicht eingerichtet. Ist die ING eingerichtet, läuft sie, und Comdirect steht als `NotSetUp`; ohne ING der Fehler vor der Sitzung wie bisher.
- Lief keine Bank (etwa ING mit Sperre 9942, Comdirect nicht eingerichtet), endet „Abrufen“ `Failed` mit dem Satz zur Sperre.
- Ein laufender Verbindungstest (`IngFetchBusy`) zählt als gelaufene ING mit Problem (`ingBusyText`). `BankSkipReason` hat laut ADR keinen Fall dafür.
- Nach `bank-timeout` pausiert der automatische Abruf nicht (offen aus banking-import-pf5n2): keine Sperre, der nächste fällige Lauf fragt die ING wieder, höchstens ein Versuch je Intervall.
- Alte Sitzungen erkennt BB an `banks_recorded = 0`, nicht an fehlenden Zeilen. So liest sich eine neue Sitzung ohne Zeilen nie als Comdirect-Abruf.
- Hinweis für Roman: Nach dem Deploy holt BB die ING selbst, sobald in den Einstellungen Zugangsdaten und Importkonten der ING gespeichert sind und `FINTS_SIDECAR_URL` gesetzt ist. Läuft YNABs eigener ING-Abruf parallel weiter, fängt die Duplikaterkennung gegen YNAB die schon dort liegenden Buchungen als unsichere Duplikate ab; Doppelte in YNAB vermeidet erst das Abschalten von YNABs ING-Verbindung.
- Hinweis zum Build: Nach dem Wechsel von `private` auf öffentlich (`SyncSessions.bankFromString`) kopierte MSBuild die F#-Referenzassembly `obj/.../ref/Server.dll` nicht neu, und Tests meldeten FS1094. Gelöscht und neu gebaut, danach grün. Auf einem frischen Checkout tritt das nicht auf.

**README (Kriterium 10)**
- banking-import: `README_DELTA` unten. `npm run check:readme-delta -- --bc banking-import`: Exit 0, „Ganz nachlesen: keine Einträge“.
  - Ersetzt: **Sync-Sitzung**, **Abruf mit Buchen**, **Automatisch abrufen**, **Importschema**, **Verbindungstest ING**, **Sperre nach Anmeldeablehnung**, **ING-Abruf**, **Invariante Konto-Id:**, **Invariante ein Abruf zur Zeit:**, **Invariante Sitzungsende:**, **Invariante YNAB-Abgleich:**, **Invariante automatischer Abruf:**, **Invariante Ablehnung:**, **Invariante Stichtag**, **Invariante Abruffenster ING** und unter „Open questions“ **ING**.
  - Neu: **Invariante ein Lauf, alle Banken**.
- Treffer `t7adz` in der banking-import-README auf main, je nachgezogen:
  - **Importschema**: nachgezogen.
  - **Verbindungstest ING**: nachgezogen.
  - **Sperre nach Anmeldeablehnung**: nachgezogen.
  - **ING-Abruf**: nachgezogen, die Task-Id bleibt als „angeschlossen mit banking-import-t7adz“.
  - **Invariante Ablehnung:**: nachgezogen.
  - **Invariante Stichtag**: nachgezogen.
  - **Invariante Abruffenster ING**: nachgezogen.
  - Open questions **ING**: nachgezogen.
  - Die neue **Invariante ein Lauf, alle Banken** nennt die Task-Id als Herkunft.
- ledger (anderer BC): Das Delta liegt in `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-t7adz.delta-ledger.json`. Es ersetzt unter `## Ubiquitous language` **Herkunft**, **Fremd-Id-Verknüpfung**, **Import-Kandidat** und **ING-Import (Kassenbuch)**. Die Handänderungen liegen zusätzlich als JSON in `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/banking-import-t7adz.delta-ledger-hand.json`.
  - **Vor dem Delta von Hand** auf der ledger-README von main anwenden, jede Zeile mit der genannten Trefferzahl:
    1. alt „`IngImport` (ING-Abruf banking-import-pf5n2, heute nur in Tests und der Live-Sonde; in der Produktion ab banking-import-t7adz)“ neu „`IngImport` (ING-Abruf in „Abrufen“ und im automatischen Abruf)“. Zwei Treffer: *EntryPushToYnabFailed* unter `## Key events` und `EntryPushToYnabFailed` unter `## Ereignisse`.
    2. alt „(Comdirect, mit dem ING-Abruf banking-import-pf5n2 auch ING; in der Produktion erst ab banking-import-t7adz)“ neu „(Comdirect oder ING)“, in *EntryHeldAsPossibleDuplicate*.
    3. alt „(`importActorOf`: `ComdirectImport` oder `IngImport`, Letzteres heute nur in Tests und der Live-Sonde; in der Produktion ab banking-import-t7adz)“ neu „(`importActorOf`: `ComdirectImport` oder `IngImport`)“, in *EntryHeldAsPossibleDuplicate*.
    4. alt „Geschrieben wird er vom ING-Abruf (`runIngFetchWith`, banking-import-pf5n2); bis dieser mit banking-import-t7adz an „Abrufen“ angeschlossen ist, kommen ING-Buchungen in der Produktion über den Spiegel (`YnabMirror`);“ neu „Geschrieben wird er vom ING-Abruf (`runIngFetchWith`) in „Abrufen“ und im automatischen Abruf; ohne eingerichtete ING (Zugangsdaten und Importkonten) kommen ING-Buchungen weiter über den Spiegel (`YnabMirror`);“, im Absatz **Actor:**.
    5. alt „Geschrieben vom ING-Abruf (`runIngFetchWith`, banking-import-pf5n2); bis zu dessen Anschluss an „Abrufen“ (banking-import-t7adz) kommen ING-Buchungen in der Produktion als `EntryObservedInYnab` über den Spiegel.“ neu „Geschrieben vom ING-Abruf (`runIngFetchWith`) in „Abrufen“ und im automatischen Abruf; ohne eingerichtete ING (Zugangsdaten und Importkonten) kommen ING-Buchungen weiter als `EntryObservedInYnab` über den Spiegel.“, in `EntryImportedFromIng`.
    6. alt „*BuchungÜbernehmen* — aus dem Abruf mit Buchen (Comdirect + Kategorie, ADR 0093) oder von Bob.“ neu „*BuchungÜbernehmen* — aus dem Abruf mit Buchen (Comdirect oder ING, mit Kategorie aus den Regeln, ADR 0093) oder von Bob.“
    7. alt „(Actor `ComdirectImport`, `IngImport` (heute nur in Tests und der Live-Sonde; in der Produktion ab banking-import-t7adz), `QuickAdd` bzw. `Bob`,“ neu „(Actor `ComdirectImport`, `IngImport`, `QuickAdd` bzw. `Bob`,“, im Absatz **Verknüpfung:**.
  - Geprüft auf einer Kopie der ledger-README aus dem Worktree (Stand main) mit den Handänderungen 1 bis 7: `node scripts/readme-delta-check.mjs --bc ledger --delta <Datei>` endet mit Exit 0.
  - Treffer `t7adz` in der ledger-README, je nachgezogen:
    - Zeile 35 **Herkunft**: Delta.
    - Zeile 76 **Fremd-Id-Verknüpfung**: Delta.
    - Zeile 313 **Import-Kandidat**, zwei Stellen: Delta.
    - Zeile 314 **ING-Import (Kassenbuch)**: Delta, die Task-Id bleibt als Herkunft der Einrichtungsbedingung.
    - Zeile 334 *EntryPushToYnabFailed*: Hand 1.
    - Zeile 344 *EntryHeldAsPossibleDuplicate*, zwei Stellen: Hand 2 und 3.
    - Zeile 444 **Actor:**: Hand 4.
    - Zeile 509 `EntryImportedFromIng`: Hand 5.
    - Zeile 522 `EntryPushToYnabFailed`: Hand 1.
    - Zeile 627 **Verknüpfung:**: Hand 7.
  - Liste „ganz nachlesen“ (ledger):
    - `## Key commands` BuchungÜbernehmen (`recordImportPush`): nachgezogen (Hand 6).
    - `## Key commands` BuchungÜbernehmen (Comdirect-Import-Push): passt. Quellneutral beschrieben; `fetchAndBook` ruft `pushBankImports` weiter, die ING über `bookFetched`.
    - `## Key events` EntryHeldAsPossibleDuplicate (`importActorOf`): nachgezogen (Hand 2 und 3).
    - `## Key events` EntryMergedIntoOtherObservedInYnab (`comdirect`): passt, betrifft die Comdirect-Verknüpfung, nicht den Abruf.
- Jeden Satz beider Deltas habe ich gefragt, wer ihn heute in der Produktion aufruft. „Abrufen“ (`startSync` → `startSyncWith liveImportPorts`) und der Dienst `AutoFetchWorker` (`runAutoFetch`) rufen die ING über `liveImportPorts.Ing` → `ingFetchPortWith` → `runIngFetchWith`. Nur die Anzeige von `Banks` im Client fehlt noch, das sagt **Sync-Sitzung** mit banking-import-kxjj1.

**Kann-Sammlung banking-import** (kein eigenes Ticket)
- `IngFetchBusy` (Verbindungstest parallel zum automatischen Abruf) zählt als gelaufene ING mit Problem. Lief Comdirect nicht, entsteht ein gescheiterter Eintrag, der als jüngster Abruf zählt. Folge: höchstens ein Intervall Verzug.
- `AutoFetchSkip` hat keinen Grund „ING gesperrt“. Sind beide Banken übersprungen, nennt das Ergebnis nur den Grund von Comdirect. Das Ergebnis liest nur das Log.
- `liveIngImportTargetWith` ist nur per Strukturwächter belegt. `Resolve` ließe sich mit Fake-Settings per Verhalten prüfen, wie `adapterTests` für Comdirect.