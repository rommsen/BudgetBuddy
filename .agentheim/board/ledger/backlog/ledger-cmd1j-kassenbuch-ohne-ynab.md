---
id: ledger-cmd1j
title: "YNAB-Rückbau 3: Kassenbuch ohne YNAB. Spiegel, Push, Rückschreibung, „Erneut senden“, „wartet auf YNAB“ und Weichen mit YNAB-Ziel entfernen, die Wege ohne Ziel werden der einzige Weg, Bob ohne Push mit unverändertem Vertrag"
status: backlog
type: refactor
context: ledger
created: 2026-12-19
completed:
depends_on: [banking-import-h71zn]
blocks: [budgeting-tehy1, ledger-pjqs6, ledger-fb961]
tags: [ynab-rückbau, kassenbuch, bob]
related_adrs: [0119, 0112, 0106, 0013, 0066, 0068, 0114, 0118]
related_research: []
prior_art: []
---
## Why
In der Produktion laufen nur noch die `…WithoutYnab`-Zweige (ADR 0112). Der Rest kostet in jeder Task Zeit und zwingt ledger-pjqs6 und ledger-fb961 zu Übersetzungen an einer YNAB-Grenze, die es nicht mehr gibt (ADR 0118 Punkt 1 und 7).

## What
- Weg (Fundstellen in `src/Server/Ledger/CommandHandlers.fs` = CH, `DomainOps` = DO, `QueryHandlers.fs` = QH):
  - Spiegel: `runMirrorWith` CH:776, `runMirrorGuarded` CH:1103, `liveMirrorFetchers` CH:2086, `mirrorYnabBudgetWith` CH:2097, `triggerMirrorInBackground` CH:2146, Match-Stufen CH:490/536/614, Merge DO:2348/2384, `DO.observe` DO:2583, `syncAccounts` CH:190, `compareAccountsInShadow` CH:241, Cursor und Lauf-Status CH:80-188, jeder `TriggerMirror`-Parameter (Api.fs, BotApi.fs:717), `YnabObservations.fs`.
  - Push und „Erneut senden“: `pushEntryAndRecord` CH:1403, `retryPushToYnab` CH:1450, `entryPushFor`/`retryPushToYnabWith` Api.fs:1083/1113, Zweig `Some push` in `addCashExpenseWith` CH:1265.
  - Import-Push-Reste: `pushBankImports` CH:1840, `importResendRequest` CH:1733, `pushFailed` CH:1957 (soweit nicht schon in Rückbau 2).
  - Feld-Pushes und Fehlschläge: `sendReviewMark`, `pushCategory`, `pushFlag`, `pushMemo`, `pushPayee`, `pushAmount`, Batches, `retry…WriteBack` (Api.fs), `transferTrackingLock` CH:6126, `describe…PushError`.
  - Split-Push: `pushSplitState` CH:4453, Ersatz-Logik CH:4213/4344, `planEntryPush`/`transferPayeeIdFor` CH:4137-4211, `connectedSplitWriteTools` Api.fs:1134.
  - Übertrag mit Ziel: Zweig `Some tools` in `setEntryTransfer` CH:3169-3230, `pushTransfer` CH:2807, `withTransferPayeeFallback` CH:2743, `clearTransfer` CH:3702, `transferAccountsOf` CH:2707, `VAL.checkTransferTarget` (Validation.fs:850); `checkTransferTargetInLedger` wird der einzige Prüfer.
  - YNAB-Zweige in `deleteEntry` CH:5139, `discardCapturedBooking` CH:3614, `restoreDeletedEntry` CH:5348.
  - Lesesicht: `AwaitsYnab` QH:184, `amountNotChangeableReason`/`payeeNotChangeableReason` (YNAB-Teile), `getEntriesNotInYnab` QH:761, Parameter `ynabTargetActive`/`withoutYnab`.
- Endpoints weg: `mirrorYnabBudget`, `getLastMirrorRun`, `retryPushToYnab`, `getEntriesNotInYnab`, die sechs `retry…WriteBack`. `LedgerEntryView` verliert `AwaitsYnab`, `LinkedToYnab`, `PushToYnabFailure`, `*WriteBackFailure`; der Client die Hinweise mit „Erneut senden“.
- Die `…WithoutYnab`-Zweige behalten ihre Logik und dürfen den Namenszusatz verlieren.
- Alte Fehlschläge und `PendingReplacement`: In der Produktion gibt es keine (Zählung 2026-12-19, ADR 0119). Die Lesesicht zeigt sie nicht mehr, Sperren, die nur aus ihnen folgen, entfallen; der Zustand bleibt für den Replay. `AwaitsCounterpartLink` (2 Buchungen) verliert jede Wirkung und bleibt nur im Zustand.
- Bob: `pushed_to_ynab` konstant `false`, `push_error` `null`; `botPushOn`, `getYnabPushState` und das Lesen des Ziels fallen weg. ADR 0066 und 0068 unverändert.
- Bleibt: alle Ereignisse mit YNAB-Herkunft oder -Rückschreibung als „nur Lesen“ (Decoder, Upcaster, `apply`; Liste in ADR 0119 und in der ledger-README), Upcaster `YnabAccountResolution` (Events:34, Persistence.fs:127-142), Spalte `ynab_account_id` samt eindeutigem Index, `LedgerAccountLink.YnabMirrored`, Reconciled-Sperren (ADR 0114), `ynab_position` als eingefrorener Sortierschlüssel von `getBudgetAccounts`.

## Acceptance criteria
- [ ] `src/Server/Ledger/**`, `BotApi.fs` und `Validation.fs` rufen weder `YnabClient` noch `YnabTarget`; `YnabObservations.fs` existiert nicht.
- [ ] Replay-Test: ein Log mit jedem Ereignistyp der Liste „nur Lesen“ (alle Schema-Versionen) ergibt denselben Zustand wie vorher.
- [ ] Alle Befehle verhalten sich wie heute ohne YNAB-Ziel (die Tests „ohne Ziel“ bleiben grün; `WithoutYnabFixture` entfällt, weil der Normalfall dasselbe ist).
- [ ] Bob-Commit antwortet mit `pushed_to_ynab: false` und `push_error: null`; Grenzen aus ADR 0068 unverändert (BotApiTests, Pflicht 13).
- [ ] Eine Buchung mit altem Fehlschlag oder `PendingReplacement` im Zustand zeigt keinen Hinweis und sperrt weder Split noch Löschen (je Fall ein Test).
- [ ] Reihenfolge der Konten in `getBudgetAccounts` unverändert (Regressionstest).
- [ ] RemotingEndpointNegativeTests und RemotingPipelineTests ohne die entfernten Endpoints; StructureGuardTests ohne die Wächter für Spiegel-Ziel und `botPushOn`, mit einem Wächter samt Gegenbeweis, dass `src/Server/Ledger/**` keinen `YnabClient` referenziert.
- [ ] Fixtures mitgezogen (Entry-View-Felder, gemockte Spiegel- und NotInYnab-Endpoints, darunter ledger-mirror, ledger-background-refresh, remoting-roundtrip). Die beiden `[scroll]`-Tests „nach dem Spiegel-Lauf“ bekommen einen anderen Auslöser oder entfallen mit Grund im Outcome.
- [ ] ledger-README: Spiegel, Push, Rückschreibung und „wartet auf YNAB“ entfallen, die Ereignisse `…InYnab` stehen als historisch (Delta und Handänderungen durch `npm run check:readme-delta`).
- [ ] Abschluss-Suche über die READMEs aller BCs, nicht nur die berührten Bullets: kein Satz beschreibt eine mit dieser Task entfallene Fähigkeit als heutigen Zustand. Mindestens gesucht: Spiegel, „Jetzt spiegeln“, Push, Rückschreibung, „wartet auf YNAB“, `awaits_counterpart_link`, „Erneut senden“, „mit YNAB-Ziel“, `YnabTarget`. Jeder Treffer steht im OUTCOME mit „historisch“, „Server-Code ohne Aufrufer bis <task-id>“ oder „nachgezogen“. (Prüfung 7 sieht nur seltene Begriffe ersetzter Bullets; ynab-sync-km6rx brauchte drei Iterationen.)
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Größte der fünf Tasks (rund 980 YNAB-Stellen in CH, etwa 40 gemischte Testdateien). Wird sie beim Verfeinern geteilt, dann an der Grenze „Spiegel und Bob“ gegen „Push, Rückschreibung, Weichen und Lesesicht“; beide Hälften halten das Gate grün.

## Grundsatz (gilt für alle fünf Rückbau-Tasks)
Der Rückbau ändert kein Verhalten außer dem Wegfall von YNAB-Wörtern und toten Knöpfen: Seit dem 14.12. gibt `YnabTarget.explain` nie ein Ziel (`src/Server/YnabTarget.fs:49`), jeder Weg mit YNAB-Ziel ist in der Produktion tot. Memo-Kürzung, Zukunftsfilter des Imports, Sortierung der Konten, Bob-Vertrag und Bob-Grenzen (ADR 0068) bleiben. Gespeicherte Ereignisse bleiben dekodier- und anwendbar (ADR 0013 Punkt 7), Tabellen und Spalten bleiben (kein Drop), Typ- und Tabellennamen mit `Ynab` werden nicht umbenannt (ADR 0119 Punkt 7). Tests, die nur den YNAB-Weg prüfen, fallen im selben Schritt; gemischte Tests verlieren ihren Teil „mit Ziel“; Pflichttests (RemotingPipelineTests, RemotingEndpointNegativeTests, NetworkCallGuardTests, SettingsSecretsTests) werden angepasst, nicht gelöscht. Die fünf Tasks laufen nacheinander (`Api.fs` und `Ledger/CommandHandlers.fs` stecken in mehreren). Quelle: Bestandsaufnahme des Orchestrators vom 2026-12-19 (Fundstellen mit Zeilen dort und unten).
