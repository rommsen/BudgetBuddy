---
id: ledger-t4rk8
title: "Betrag eines Übertrags in BB ändern (Sperre nach Probelauf aufheben)"
status: done
type: feature
context: ledger
created: 2026-11-10
completed:
depends_on: []
blocks: []
tags: [laufend, ynab, betrag, uebertrag]
related_adrs: [0092, 0058]
related_research: []
prior_art: [ledger-m7mye, ledger-m7a9q, ledger-h6mer]
---

## Why
Der Probelauf ledger-m7a9q zeigt: YNAB zieht beim PUT `amount` die Gegenbuchung eines Übertrags mit (von beiden
Seiten), und der Split-Ersatz legt die Gegenbuchung einer Übertrags-Zeile mit dem neuen Betrag an. Die Entscheidung
steht schon in ADR 0092, Nachtrag 2026-11-10. Heute sperrt BB den Betrag jedes Übertrags (`amountTransferReason`,
`amountSplitTransferReason` in `src/Server/Ledger/CommandHandlers.fs`, `amountNotChangeableReason`), Roman muss solche
Beträge in YNAB ändern.

## What
Stand des Codes (geprüft 2026-12-02): Ein ganzer Übertrag ist in BB wechselseitig verknüpft (A.`TransferEntryId` = B
und umgekehrt, `linkTransferCounterpart`). Die Gegenbuchung C einer Split-Übertrags-Zeile hat `TransferEntryId` = S
(die aufgeteilte Ursprungsbuchung), S selbst hat `TransferEntryId` = `None` und C in `SplitTransferCounterparts`. Auf C
allein zeigt nichts, dass sie zu einer Aufteilung gehört; erkennbar ist das nur am Partner (`partner.Splits` nicht
leer).

1. **Sperr-Regel.** `amountNotChangeableReason` bekommt den Partner (`TransferEntryId` aufgelöst, `Entry option`) als
   Parameter und bleibt rein. Neue Reihenfolge der Gründe nach den bestehenden (gelöscht, abgeglichen, nicht in YNAB):
   - Übertrag (`TransferAccountId` gesetzt) ohne Partner in BB: gesperrt, `amountTransferUnlinkedReason` =
     „Die Gegenbuchung ist noch nicht im Kassenbuch, der Betrag lässt sich danach ändern“.
   - Partner ist aufgeteilt (Gegenbuchung einer Split-Übertrags-Zeile, YNAB antwortet dort 400):
     `amountSplitCounterpartReason` = „Gegenbuchung einer Aufteilung, der Betrag ändert sich über die Aufteilung der
     Ursprungsbuchung“.
   - Partner in YNAB gelöscht oder abgeglichen: gesperrt mit `amountDeletedReason` bzw. `amountReconciledReason`
     (YNAB würde den Betrag des Partners mitändern; dieselbe Regel wie für die Buchung selbst).
   - Übertrag mit Tracking-Konto (Buchung oder Partner auf einem Konto außerhalb des Budgets): gesperrt mit
     „Übertrag mit einem Tracking-Konto, der Betrag lässt sich vorerst nur in YNAB ändern“ (Roman, 2026-12-02); Port
     `IsTrackingAccount` in `setEntryAmount`, im Lesepfad über `withTrackingLock`.
   - `amountTransferReason` und `amountSplitTransferReason` entfallen samt Text.
2. **Schreibweg ganzer Übertrag** (`setEntryAmount`): unter der Schreib-Sperre wie heute zuerst
   `EntryAmountChangedInBb` der Buchung, dann `updateAmount` mit ihrer YNAB-Id (ein Aufruf, YNAB zieht den Partner mit).
   Erst nach erfolgreichem Update `EntryAmountChangedInBb` (Actor `UserInBb`) auf dem Partner mit dem neuen Betrag mit
   umgekehrtem Vorzeichen. Scheitert das Update, bekommt nur die Buchung `EntryAmountWriteBackFailed`, der Partner
   bleibt unverändert; ein erfolgreiches `retryAmountWriteBack` zieht den Partner danach nach. Grund für diese
   Reihenfolge: ein vorab geänderter Partner ohne eigenen Fehlschlag würde vom Spiegel auf YNABs alten Betrag
   zurückgesetzt, die beiden Seiten liefen auseinander. Kein neuer Ereignistyp (Vorbild: zwei Ereignisse in einem
   `appendAndApply` bei `EntryTransferCounterpartObservedInYnab`). Rückgängig ist derselbe Befehl mit dem alten Betrag.
3. **Split mit Übertrags-Zeile**: nur die Sperre fällt. Der Ersatz-Weg (`setEntrySplitsWithAmount`, ADR 0058) kann
   Übertrags-Zeilen schon (`classifySplitLines`, `EntryReplacedInYnab` leert `SplitTransferCounterparts`, der Spiegel
   verknüpft danach neu, ledger-h6mer). Die übrigen Sperren dieses Wegs (fremde `import_id`, Tracking-Konto, offener
   Ersatz) bleiben.
4. **Lesepfad**: `LedgerEntryView.AmountLockReason` (`QueryHandlers.fs`) lädt die Partner einer Seite gebündelt
   (eine Abfrage je Seite, kein N+1).
5. **Client**: Ist der Partner in der geladenen Liste (etwa „Alle Konten“), zeigt seine Zeile nach dem Speichern und
   nach Rückgängig den neuen Betrag ohne Neuladen der Seite. Den Weg wählt der Worker (etwa ein Feld
   `CounterpartEntryId: Guid option` in `AmountOutcome` und `RunRefreshEntry` dafür); ein neues Feld in einem
   Shared-Record zieht die Fixtures in `scripts/*.test.mjs` im selben Schritt nach. Sichtbar ändert sich sonst nur:
   der Betrag eines Übertrags ist ein Knopf statt gesperrt, die Sperrgründe haben neue Texte (Ort wie heute, kein
   Toast, Styleguide §5 unverändert).

## Acceptance criteria
Handler-Tests in `src/Tests/LedgerAmountTests.fs` (In-Memory-SQLite, Port-Attrappen nach `AmountProbe`/`SplitProbe`,
eindeutige Ids, Gruppe `TestGroups.InMemoryDb` wie die bestehenden Listen). Je Fall werden Ereignisse, gelesener
Zustand und ausgehende Aufrufe geprüft (Doktrin Punkt 3).

1. [ ] GIVEN A (−12,00) und B (+12,00) wechselseitig verknüpft WHEN `setEntryAmount A` mit −20,00 THEN genau ein
   `updateAmount` mit der YNAB-Id von A und −20000 Milliunits; A trägt `EntryAmountChangedInBb` und −20,00; B trägt
   `EntryAmountChangedInBb` (Actor `UserInBb`) und +20,00; Kontostände beider Konten folgen.
2. [ ] GIVEN wie 1 WHEN `setEntryAmount B` mit +7,50 THEN ein Update mit der YNAB-Id von B, A steht auf −7,50.
3. [ ] GIVEN Fall 1 ist gelaufen WHEN `setEntryAmount A` mit −12,00 (Rückgängig) THEN beide Seiten stehen wieder auf
   −12,00 und +12,00, je ein weiteres `EntryAmountChangedInBb`.
4. [ ] GIVEN wie 1, aber `updateAmount` scheitert WHEN `setEntryAmount A` THEN A trägt `EntryAmountWriteBackFailed`
   und den neuen Betrag, B hat kein neues Ereignis und den alten Betrag. WHEN danach `retryAmountWriteBack A` gelingt
   THEN trägt B `EntryAmountChangedInBb` mit +20,00.
5. [ ] GIVEN Fall 1 ist gelaufen und YNAB zeigt −20,00 und +20,00 WHEN der Spiegel läuft THEN entsteht auf A und B
   kein neues Ereignis.
6. [ ] Ablehnungen ohne Ereignis und ohne YNAB-Aufruf, je mit dem genannten Text im Ergebnis von `setEntryAmount` und
   in `AmountLockReason` des Lesepfads: (a) C mit aufgeteiltem Partner S → `amountSplitCounterpartReason`;
   (b) `TransferAccountId` gesetzt, kein Partner in BB → `amountTransferUnlinkedReason`; (c) Partner abgeglichen →
   `amountReconciledReason`; (d) Partner in YNAB gelöscht → `amountDeletedReason`; (e) Buchung oder Partner auf einem
   Tracking-Konto → „Übertrag mit einem Tracking-Konto, der Betrag lässt sich vorerst nur in YNAB ändern“.
7. [ ] Die Tabelle der Sperrgründe in `LedgerAmountTests.fs` (heute Zeilen `transfer, amountTransferReason` und
   `splitTransfer, amountSplitTransferReason`) wird auf die neue Regel umgestellt: ganzer Übertrag mit Partner und
   Split mit Übertrags-Zeile ergeben `None`; jede Ablehnungsregel aus 6 hat eine Zeile (Doktrin Punkt 4).
8. [ ] GIVEN eine Split-Buchung S mit Kategorie-Zeile und Übertrags-Zeile WHEN `setEntrySplitsWithAmount` mit neuem
   Betrag und neuen Zeilen THEN DELETE und POST (Ersatz mit Ersatz-`import_id`), Ereignisse `EntryAmountChangedInBb`,
   `EntryRecategorized`, `EntryReplacementSentToYnab`, `EntryReplacedInYnab`, `SplitTransferCounterparts` ist danach
   leer. Ersetzt den Test „Split mit Übertrags-Zeile bleibt gesperrt“.
9. [ ] Intakt: fremde `import_id`, offener Ersatz und Tracking-Konto sperren `setEntrySplitsWithAmount` weiter
   (bestehende Tests grün); eine gewöhnliche Buchung ohne Übertrag verhält sich wie vorher (bestehende Tests grün).
10. [ ] Lesepfad: GIVEN eine Seite mit A, B und C (Partner S aufgeteilt) WHEN die Seite gelesen wird THEN
    `AmountLockReason` ist bei A und B `None`, bei C `amountSplitCounterpartReason`; die Partner werden mit einer
    Abfrage je Seite geladen (Test zählt die Abfragen oder belegt es über die Funktion, die die Seite lädt).
11. [ ] Client (`update` unter .NET, Cmds mit `Client.Api` hinter einem Lambda, Doktrin Punkt 1): GIVEN A und B in
    der geladenen Liste WHEN die Antwort von `setEntryAmount` für A mit geändertem Betrag eintrifft THEN zeigt die
    Zeile von B danach den neuen Betrag (direkt oder über das ausgelöste Nachladen der Zeile); dasselbe nach
    Rückgängig.
12. [ ] Jede Stelle, die `amountNotChangeableReason` oder den Live-Port aufruft (`setEntryAmount`,
    `setEntrySplitsWithAmount`/`changeSplits`, `retryAmountWriteBack`, `QueryHandlers`, Einzeiler in
    `src/Server/Api.fs`), steht im OUTCOME mit dem Test, der sie belegt (Doktrin Punkt 3).
13. [ ] Ändert sich ein Record in `src/Shared/`, sind die Fixtures in `scripts/*.test.mjs` im selben Schritt
    nachgezogen (`scripts/layout-states.mjs` nennt `AmountOutcome`-Felder), und `npm run test:scripts` ist grün.
14. [ ] README_DELTA für `.agentheim/knowledge/contexts/ledger/README.md`: **Betrag bearbeiten** (Sperrliste neu, die
    Übertrags-Sperre und der Verweis „die Sperre fällt mit ledger-t4rk8“ entfallen, Partner-Regeln und Texte
    rein), **Betrag nicht in YNAB** („Erneut senden“ zieht die Gegenbuchung nach), der Ereignis-Eintrag
    `EntryAmountChangedInBb` (entsteht nach erfolgreichem Update auch auf der Gegenbuchung). `npm run
    check:readme-delta -- --bc ledger --delta <datei>` endet mit Exit 0; jeder Eintrag aus „ganz nachlesen“ (laut
    Modellierung mindestens **Übertrag**, Key events `EntryAmountChangedInBb`) steht im OUTCOME mit „passt“ oder
    „nachgezogen“.
15. [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Entschieden (Roman, 2026-12-02)
- Überträge mit einem Tracking-Konto bleiben gesperrt (Option A). Der Probelauf mit Tracking-Konto in
  `src/Tests/YnabIntegrationTests.fs` wird eine Zeile in der Kann-Sammlung ledger.

## Notes
- Historie der Gegenbuchung: derselbe Satz „Betrag geändert auf <neu>, vorher <alt>“ mit Herkunft „Roman in BB“,
  kein eigener Zusatz (kein neuer Ereignistyp, kein neues Payload-Feld).
- Die Sperrtexte oben sind Vorschläge des Verfeinerns im Ton der bestehenden (`amountDeletedReason` usw.); sie stehen
  am Betrag wie heute (`amountLockFor`), kein Toast (`.claude/rules/task-ui-vorgaben.md`).
- Taktische Analyse beim Verfeinern (2026-12-02): Partner nur über `TransferEntryId` erkennbar; YNABs
  `transfer_transaction_id` der Gegenbuchung einer Split-Zeile ist `null` und steht nur im Payload von
  `EntryObservedInYnab`, nicht im `Entry`.
- Probelauf-Ergebnisse im Outcome von ledger-m7a9q.

## Outcome

Betrag eines Übertrags in BB ändern gebaut (ADR 0092 Nachtrag 2026-11-10). `./verify.sh` im Worktree: VERIFY: PASS (dotnet 5987 grün, 17 opt-in übersprungen, node 384 grün). Dev-Server liefen nicht, nichts gestoppt.

**Server**
- `Ledger.CommandHandlers.amountNotChangeableReason entry partner` (rein, Partner = aufgelöstes `TransferEntryId`). Reihenfolge: gelöscht, abgeglichen, Noch nicht in YNAB, dann bei einem Übertrag: ohne Partner `amountTransferUnlinkedReason`, Partner aufgeteilt `amountSplitCounterpartReason`, Partner gelöscht `amountDeletedReason`, Partner abgeglichen `amountReconciledReason`; zuletzt `amountSplitPendingReason`. `amountTransferReason` und `amountSplitTransferReason` sind samt Text entfernt. Neuer Text `amountTrackingTransferReason` („Übertrag mit einem Tracking-Konto, der Betrag lässt sich vorerst nur in YNAB ändern“).
- `setEntryAmount now push isTrackingAccount entryId amount`: neuer Port (Tracking-Prüfung nur bei einem Übertrag, eigenes Konto und Konto des Partners, `transferTrackingLock`). Unter der Schreib-Sperre zuerst `EntryAmountChangedInBb` der Buchung, dann `updateAmount` mit ihrer YNAB-Id; nur bei `AmountSent` schreibt `followTransferCounterpart` `EntryAmountChangedInBb` (Actor `UserInBb`, Betrag mit umgekehrtem Vorzeichen) auf den Partner. `AmountOutcome.CounterpartEntryId` nennt ihn.
- `retryAmountWriteBack`: nach erfolgreichem Update zieht derselbe `followTransferCounterpart` den Partner nach.
- `changeSplits` (`setEntrySplitsWithAmount`) lädt den Partner und ruft die Regel mit ihm; ein Split mit Übertrags-Zeile ist frei, die übrigen Sperren (fremde `import_id`, offener Ersatz, Tracking) bleiben unverändert.
- Lesepfad: `QueryHandlers.loadTransferPartners` (eine `loadEntries`-Abfrage je Seite), `ReadModel.withAmountLock` in `getLedgerEntriesForAccount`, `getLedgerEntry`, `getReviewQueue`, `getLedgerEntriesPage`; `toEntryView` allein rechnet ohne Partner. Tracking im Lesepfad: `ReadModel.withTransferTrackingLock` und `ReadModel.trackingYnabAccounts`, aufgerufen in `Server.Api.withTrackingLocks` neben `withTrackingLock` (eigene Funktion statt Erweiterung von `withTrackingLock`, dessen Signatur in Tests genutzt wird).
- `Server.Api.setEntryAmount` reicht `splitWriteTools().IsTrackingAccount` als Port durch.

**Shared / Client**
- `AmountOutcome.CounterpartEntryId: Guid option` (neues Optionsfeld). `State.applyAmountResult` setzt die geladene Zeile der Gegenbuchung auf den Betrag mit umgekehrtem Vorzeichen, für `AmountSet` und `AmountRestored`, ohne Neuladen. Fixture nachgezogen: `scripts/layout-states.mjs` (die eine `AmountOutcome`-Antwort, `CounterpartEntryId: null`); weitere Fixtures in `scripts/*.test.mjs` nennen `AmountOutcome` nicht.

**Kriterien und Tests** (`src/Tests/LedgerAmountTests.fs`, Liste „Betrag: Übertrag (ledger-t4rk8)“ und „Betrag: Übertrag und Spiegel (ledger-t4rk8)“; Client in `src/Tests/LedgerAmountClientTests.fs`)
1. „Seite A ändern: …“ (ein Update mit Id von A und −20,00, Ereignisse und Zustand beider Seiten, Kontostände beider Konten, `CounterpartEntryId`).
2. „Seite B ändern: …“.
3. „Rückgängig ist derselbe Befehl: …“ (je zwei `EntryAmountChangedInBb`).
4. „Update scheitert: nur A trägt den Fehlschlag, B bleibt; Erneut senden zieht B danach nach“.
5. „nach dem Ändern zeigt YNAB beide Seiten auf dem neuen Betrag: der Spiegel schreibt auf A und B nichts“ (echter `runMirror` mit Fake-Fetchern, zweimal).
6. (a)–(d) Zeilen in „abgelehnt ohne Ereignis und ohne Aufruf: je Sperrgrund eine Zeile …“ (Befehl und `getLedgerEntry`); (e) „Tracking-Konto auf einer der beiden Seiten …“ (Befehl, beide Seiten) und „Lesepfad Tracking …“ (`withTransferTrackingLock`).
7. Dieselbe Tabelle: Zeilen je Ablehnungsregel, dazu A, B und Split mit Übertrags-Zeile mit `AmountLockReason = None`.
8. „Split mit Übertrags-Zeile: Ersatz mit neuem Betrag, die Verknüpfung der Gegenbuchung ist danach leer“ (ersetzt „Split mit Übertrags-Zeile bleibt gesperrt“).
9. Bestehende Tests grün (fremde `import_id`, offener Ersatz, Tracking in `LedgerSplitWriteTests.fs`, gewöhnliche Buchung in `LedgerAmountTests.fs`); dazu „eine gewöhnliche Buchung fragt den Tracking-Port nicht“.
10. „Lesepfad: die Seiten von A, B und C …“ (`getLedgerEntriesPage`, dazu `getLedgerEntriesForAccount` und `getReviewQueue`; die Partner aus `loadTransferPartners` mit einem Aufruf für A, B, C).
11. „die geladene Gegenbuchung zeigt nach Speichern und nach Rückgängig den Betrag mit umgekehrtem Vorzeichen“ (Aufzählung über das echte `update`: `AmountSet`/`AmountRestored` je mit und ohne `CounterpartEntryId`).
12. Aufrufstellen: `setEntryAmount` → Tests 1–4, 6, 9; `changeSplits`/`setEntrySplitsWithAmount` → Test 8 und Tabellen-Zeile Split; `retryAmountWriteBack` → Test 4; `QueryHandlers` (`getLedgerEntry`, `getLedgerEntriesPage`, `getLedgerEntriesForAccount`, `getReviewQueue`) → Tabelle und Test 10; `Server.Api.setEntryAmount` (Einzeiler mit Live-Port `IsTrackingAccount`) → nur `RemotingEndpointNegativeTests.fs` „LedgerApi.setEntryAmount ungültige Eingabe“, der Live-Port selbst läuft nie in einem normalen Testlauf; `Server.Api.withTrackingLocks` braucht die YNAB-Kontenliste und ist wie bisher nur über die reinen Bausteine belegt.
13. Fixture `scripts/layout-states.mjs` nachgezogen, `npm run test:scripts` grün (384).
Gesehen rot: mit abgeschaltetem Nachziehen (Befehl und Erneut senden), abgeschalteter Tracking-Sperre, `withAmountLock` als Identität und ohne `withCounterpart` im Client waren 10 der neuen bzw. umgestellten Tests rot.

**README**
- `npm run check:readme-delta -- --bc ledger --delta <datei>`: Exit 0. Ganz nachlesen: `## Key commands` BetragSetzen nachgezogen (Hand), `## Ereignisse` EntryImportedFromIng passt, EntryAmountWriteBackFailed passt, EntryAmountWrittenBackToYnab passt. Aus der Task: **Übertrag** (Ubiquitous language und Aggregates, „Beträge spiegelbildlich“) passt; Key events `EntryAmountChangedInBb` nachgezogen (Hand).
- Handänderungen an Bullets ohne fetten Kopf (je Treffer 1), auch als JSON in `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-t4rk8.delta-ledger-hand.json`:
  1. `## Ereignisse`, `EntryAmountChangedInBb`: alt „  und leert `AmountWriteBackFailure`. Historien-Satz: "Betrag geändert auf <neu>, vorher <alt>".“ neu: derselbe Text plus „ Nach einem erfolgreichen Update eines ganzen Übertrags (`setEntryAmount`, "Erneut senden") entsteht ein zweites auf der Gegenbuchung mit dem Betrag mit umgekehrtem Vorzeichen, Actor `UserInBb`, derselbe Historien-Satz (ledger-t4rk8).“
  2. `## Key events`: alt „Auch *BuchungGeändert* umfasst damit den Betrag.“ neu: derselbe Satz plus „ Nach einem erfolgreichen Update eines ganzen Übertrags trägt auch die Gegenbuchung ein `EntryAmountChangedInBb` (ledger-t4rk8).“
  3. `## Key commands` *BetragSetzen*: alt „gesperrt ohne Ereignis und ohne Aufruf (`amountNotChangeableReason`).“ neu: „gesperrt ohne Ereignis und ohne Aufruf (`amountNotChangeableReason` mit der Gegenbuchung als Partner; bei einem Übertrag in `setEntryAmount` zusätzlich der Port `IsTrackingAccount`). Bei einem ganzen Übertrag nach erfolgreichem Update zusätzlich `EntryAmountChangedInBb` auf der Gegenbuchung (ledger-t4rk8).“

**Kann-Sammlung ledger** (Zeilen für die bestehende Kann-Sammlung):
- Probelauf mit Tracking-Konto in `src/Tests/YnabIntegrationTests.fs`: zieht YNAB beim PUT `amount` die Gegenbuchung auf einem Tracking-Konto mit? Danach könnte `amountTrackingTransferReason` fallen (Roman, 2026-12-02, Abschnitt „Entschieden“).
- Nach „Erneut senden“ an einem ganzen Übertrag zeigt die geladene Zeile der Gegenbuchung den neuen Betrag erst nach dem nächsten Laden (`retryAmountWriteBack` liefert nur `AmountWriteBack`, keine `CounterpartEntryId`).