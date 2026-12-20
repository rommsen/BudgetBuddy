---
id: ledger-cmd1j
title: "YNAB-Rückbau 3b: Kassenbuch ohne YNAB. Push, Rückschreibung, „Erneut senden“, „wartet auf YNAB“ und Weichen mit YNAB-Ziel entfernen, die Wege ohne Ziel werden der einzige Weg"
status: backlog
type: refactor
context: ledger
created: 2026-12-19
completed:
depends_on: [ledger-wy10y]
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
  - Spiegel und Bob: erledigt mit ledger-wy10y (Kassenbuch ohne Spiegel, Bob ohne Push).
  - Push und „Erneut senden“: `pushEntryAndRecord` CH:1403, `retryPushToYnab` CH:1450, `entryPushFor`/`retryPushToYnabWith` Api.fs:1083/1113, Zweig `Some push` in `addCashExpenseWith` CH:1265.
  - Import-Push-Reste: `pushBankImports` CH:1840, `importResendRequest` CH:1733, `pushFailed` CH:1957 (soweit nicht schon in Rückbau 2).
  - Feld-Pushes und Fehlschläge: `sendReviewMark`, `pushCategory`, `pushFlag`, `pushMemo`, `pushPayee`, `pushAmount`, Batches, `retry…WriteBack` (Api.fs), `transferTrackingLock` CH:6126, `describe…PushError`.
  - Split-Push: `pushSplitState` CH:4453, Ersatz-Logik CH:4213/4344, `planEntryPush`/`transferPayeeIdFor` CH:4137-4211, `connectedSplitWriteTools` Api.fs:1134.
  - Übertrag mit Ziel: Zweig `Some tools` in `setEntryTransfer` CH:3169-3230, `pushTransfer` CH:2807, `withTransferPayeeFallback` CH:2743, `clearTransfer` CH:3702, `transferAccountsOf` CH:2707, `VAL.checkTransferTarget` (Validation.fs:850); `checkTransferTargetInLedger` wird der einzige Prüfer.
  - YNAB-Zweige in `deleteEntry` CH:5139, `discardCapturedBooking` CH:3614, `restoreDeletedEntry` CH:5348.
  - Lesesicht: `AwaitsYnab` QH:184, `amountNotChangeableReason`/`payeeNotChangeableReason` (YNAB-Teile), `getEntriesNotInYnab` QH:761, Parameter `ynabTargetActive`/`withoutYnab`.
- Endpoints weg: `retryPushToYnab`, `getEntriesNotInYnab`, die sechs `retry…WriteBack`. `LedgerEntryView` verliert `AwaitsYnab`, `LinkedToYnab`, `PushToYnabFailure`, `*WriteBackFailure`; der Client die Hinweise mit „Erneut senden“.
- Die `…WithoutYnab`-Zweige behalten ihre Logik und dürfen den Namenszusatz verlieren.
- Alte Fehlschläge und `PendingReplacement`: In der Produktion gibt es keine (Zählung 2026-12-19, ADR 0119). Die Lesesicht zeigt sie nicht mehr, Sperren, die nur aus ihnen folgen, entfallen; der Zustand bleibt für den Replay. `AwaitsCounterpartLink` (2 Buchungen) verliert jede Wirkung und bleibt nur im Zustand.
- Bleibt: alle Ereignisse mit YNAB-Herkunft oder -Rückschreibung als „nur Lesen“ (Decoder, Upcaster, `apply`; Liste in ADR 0119 und in der ledger-README), Upcaster `YnabAccountResolution` (Events:34, Persistence.fs:127-142), Spalte `ynab_account_id` samt eindeutigem Index, `LedgerAccountLink.YnabMirrored`, Reconciled-Sperren (ADR 0114), `ynab_position` als eingefrorener Sortierschlüssel von `getBudgetAccounts`.

## Acceptance criteria
- [ ] `src/Server/Ledger/**`, `BotApi.fs` und `Validation.fs` rufen weder `YnabClient` noch `YnabTarget`.
- [ ] Replay-Test: ein Log mit jedem Ereignistyp der Liste „nur Lesen“ zu Push und Rückschreibung (alle Schema-Versionen) ergibt denselben Zustand wie vorher (die Spiegel-Ereignisse deckt ledger-wy10y).
- [ ] Alle Befehle verhalten sich wie heute ohne YNAB-Ziel (die Tests „ohne Ziel“ bleiben grün; `WithoutYnabFixture` entfällt, weil der Normalfall dasselbe ist).
- [ ] Bob-Commit weiter mit `pushed_to_ynab: false` und `push_error: null`, Grenzen aus ADR 0068 unverändert (BotApiTests grün, Pflicht 13).
- [ ] Eine Buchung mit altem Fehlschlag oder `PendingReplacement` im Zustand zeigt keinen Hinweis und sperrt weder Split noch Löschen (je Fall ein Test).
- [ ] RemotingEndpointNegativeTests und RemotingPipelineTests ohne die entfernten Endpoints; StructureGuardTests mit einem Wächter samt Gegenbeweis, dass `src/Server/Ledger/**` keinen `YnabClient` referenziert.
- [ ] Fixtures mitgezogen (Entry-View-Felder, gemockte NotInYnab- und `retry…`-Endpoints).
- [ ] ledger-README: Push, Rückschreibung und „wartet auf YNAB“ entfallen, die Ereignisse `…InYnab` stehen als historisch (Delta und Handänderungen durch `npm run check:readme-delta`).
- [ ] Abschluss-Suche über die READMEs aller BCs, nicht nur die berührten Bullets: kein Satz beschreibt eine mit dieser Task entfallene Fähigkeit als heutigen Zustand. Mindestens gesucht: Push, Rückschreibung, „wartet auf YNAB“, `awaits_counterpart_link`, „Erneut senden“, „mit YNAB-Ziel“, `YnabTarget`. Jeder Treffer steht im OUTCOME mit „historisch“, „Server-Code ohne Aufrufer bis <task-id>“ oder „nachgezogen“. (Prüfung 7 sieht nur seltene Begriffe ersetzter Bullets; ynab-sync-km6rx brauchte drei Iterationen.)
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Größte der fünf Tasks (rund 980 YNAB-Stellen in CH, etwa 40 gemischte Testdateien). Am 2026-12-20 an der Grenze „Spiegel und Bob“ (ledger-wy10y) gegen „Push, Rückschreibung, Weichen und Lesesicht“ (diese Task) geteilt; beide Hälften halten das Gate grün. Auch `## Key events`, `## Key commands` und `## Ereignisse` jedes BC in der Abschluss-Suche durchgehen (banking-import-h71zn: Geschwister-Einträge blieben stehen).

## Grundsatz (gilt für alle fünf Rückbau-Tasks)
Der Rückbau ändert kein Verhalten außer dem Wegfall von YNAB-Wörtern und toten Knöpfen: Seit dem 14.12. gibt `YnabTarget.explain` nie ein Ziel (`src/Server/YnabTarget.fs:49`), jeder Weg mit YNAB-Ziel ist in der Produktion tot. Memo-Kürzung, Zukunftsfilter des Imports, Sortierung der Konten, Bob-Vertrag und Bob-Grenzen (ADR 0068) bleiben. Gespeicherte Ereignisse bleiben dekodier- und anwendbar (ADR 0013 Punkt 7), Tabellen und Spalten bleiben (kein Drop), Typ- und Tabellennamen mit `Ynab` werden nicht umbenannt (ADR 0119 Punkt 7). Tests, die nur den YNAB-Weg prüfen, fallen im selben Schritt; gemischte Tests verlieren ihren Teil „mit Ziel“; Pflichttests (RemotingPipelineTests, RemotingEndpointNegativeTests, NetworkCallGuardTests, SettingsSecretsTests) werden angepasst, nicht gelöscht. Die fünf Tasks laufen nacheinander (`Api.fs` und `Ledger/CommandHandlers.fs` stecken in mehreren). Quelle: Bestandsaufnahme des Orchestrators vom 2026-12-19 (Fundstellen mit Zeilen dort und unten).

## Aus ledger-wy10y (2026-12-20)
- ledger: `Ledger.Persistence.saveMirroredAccount` hat in der Produktion nur noch den Aufrufer `saveAccount` (ohne Payee und Stelle); beim Rückbau mit ledger-cmd1j oder ynab-sync-h9s8f auf `saveAccount` zusammenziehen.
- ledger: Kommentare in den Push-Wegen von `CommandHandlers.fs` nennen den Spiegel noch („der Spiegel verknüpft …“), ebenso die Texte `replacementPendingText` und `splitPushUnreadableText`; fallen mit ledger-cmd1j.
- Review-Lauf ledger-wy10y (review-backend): Der Port `AddCashExpense` (Bob, `BotApi.liveDeps`) trägt noch `(unit -> Async<YnabResult<string>>) option` und `Async<YnabResult<EntryId>>`, `addCashBookingWith` übergibt fest `None`; `bookWithinBotLimits` macht aus einem `Error` per `failwith (ynabErrorText err)` einen 500. Mit dem Wegfall des Zweigs `Some push` in `addCashExpenseWith` den Port auf `Actor -> DateTime -> EntryId -> CashExpenseInput -> Async<EntryId>` verengen, `failwith` und `ynabErrorText` in BotApi entfallen (BotApiTests Zeilen um 130, 202, 793 mitziehen). `BotTarget.YnabAccountId` hat keinen Leser mehr, löschen. Bob-Grenzen (ADR 0068) dabei nicht anfassen.
- Review-Lauf ledger-wy10y (review-backend): „Erneut senden“ mit YNAB-Ziel schickt eine in BB erfasste Buchung seit ledger-wy10y ohne den Spiegel-Lauf davor; die Schutzwirkung von ledger-ay81j und ledger-f8bjm gegen einen doppelten POST ist weg. In der Produktion unerreichbar; fällt mit dieser Task.
- Review-Lauf ledger-wy10y (review-tests): Bis zu ihrem Löschen in dieser Task ungetestet sind der Ersatz-POST mit 409 (`CommandHandlers.fs` um 3140, `CategorySent`, kein `:r2`), das zweite Wiederherstellen mit 409 (um 3997, dieselbe `:r1`) und die Ablehnung „wartende Gegenbuchung wird nicht selbst gesendet“ (um 333, `retryCounterpartAwaitsText`). Die Tests zu ledger-f8bjm fielen in ledger-wy10y mit ihrem Spiegel-Teil.
