---
id: ledger-p4n7c
title: "Eine Entscheidung „YNAB-Ziel“ fürs Kassenbuch: Kategorie, Memo, Payee, Betrag, Prüfvermerk und Lena fragen schreiben ohne YNAB-Ziel nur in BB"
status: backlog
type: feature
context: ledger
created: 2026-12-06
completed:
depends_on: []
blocks: []
tags: [etappe-4, ohne-ynab, schreibwege, server, ynab-ziel]
related_adrs: ["0112", "0106", "0021", "0111"]
related_research: []
prior_art: [ledger-a7k4t]
---
## Why
Etappe 4 Punkt 4 (ADR 0112 Punkte 1 bis 3). Jeder Feld-Schreibweg des Kassenbuchs schreibt sein Ereignis und pusht
dann zu YNAB. Ohne YNAB entsteht an jeder Änderung ein Fehlschlag („nicht in YNAB“). Neun Push-Fabriken in `Api.fs`
lesen Token und Budget je selbst, eine gemeinsame Stelle fehlt. Das ist die erste Task des Punkts, alle weiteren bauen
auf ihrer Entscheidung auf.

## What
**Eine Entscheidung „YNAB-Ziel aktiv“**
- Neue Datei `src/Server/YnabTarget.fs` (Modul `Server.YnabTarget`), im `Server.fsproj` direkt hinter `Persistence.fs`,
  damit `Ledger/CommandHandlers.fs`, `Budgeting/Categories.fs`, `BotApi.fs` und `Api.fs` sie rufen können.
  `type YnabTarget = { Token: string; Budget: YnabBudgetId }`, `decide tokenOpt budgetOpt : YnabTarget option` (beide
  gesetzt, nicht leer, nicht nur Leerzeichen), `settingsWith setting` und `readWith setting : Async<YnabTarget option>`.
  Die Schlüssel `ynab_token` und `ynab_default_budget_id` stehen dort als Konstanten.
- `Budgeting.Categories.ynabTarget` ruft `decide` (Signatur bleibt). `Api.ynabSettingsWith` ruft
  `YnabTarget.settingsWith`.

**Push als Option**
- `ynabPushWith` (`Api.fs` um 1065) bekommt die Form `setting -> (string -> YnabBudgetId -> 'push) -> Async<'push option>`
  und liest über `YnabTarget.readWith`. Der Parameter `refused` und `refusedPush` entfallen.
- Alle neun Fabriken laufen über `ynabPushWith`: `reviewMarkPush`, `reviewMarkBatchPush`, `categoryPush`,
  `categoryBatchPush`, `flagPush`, `flagBatchPush`, `memoPush`, `payeePush`, `amountPush`.
- Jeder Befehl bekommt `push: XPush option`.

**Ohne Ziel (`push = None`)**
- Einzelbefehle (`setReviewMark`, `restoreReviewMark`, `setEntryCategory` ohne Übertrag, `setLenaFlag`, `restoreFlag`,
  `setEntryMemo`, `setEntryPayee`, `setEntryAmount`): nur das Entscheidungs-Ereignis, kein `…WriteBackFailed`, Ergebnis
  die vorhandene Variante `…NotSent`. In den sechs Kernen (`sendReviewMark`, `pushCategory`, `pushFlag`, `pushMemo`,
  `pushPayee`, `pushAmount`) steht der Fall `None` vor `tryYnabTransactionId`, sonst entsteht wieder der Fehlschlag
  „nicht verknüpft“.
- Auswahl-Befehle (`setReviewMarkBatch`, `restoreReviewMarkBatch`, `setEntryCategoryBatch`, `setLenaFlagBatch`,
  `restoreFlagBatch`): je Buchung nur das Entscheidungs-Ereignis, kein Aufruf, jedes `WriteBack` ist NotSent. Falle:
  `changeReviewMarkBatch` schreibt den Fehlvermerk „nicht verknüpft“ im selben `appendAndApply` wie die Änderung (um
  2214); ohne Ziel darf er nicht entstehen.
- „Erneut senden“ (die sechs `retry…WriteBack`): `Ok …NotSent`, kein Ereignis, kein Aufruf, kein Spiegel-Auslöser, auch
  die Split- und Übertrags-Werkzeuge werden nicht gerufen. Ein alter Fehlschlag aus der Zeit mit Ziel bleibt stehen
  (keine Vormerkung und kein Aufräumen, ADR 0112 Punkt 3).
- Kein neues Feld und keine neue Variante im Vertrag (`src/Shared/`): Der Client behandelt `…NotSent` schon wie einen
  Erfolg ohne Hinweis.

**Mit Ziel unverändert**, mit einer Ausnahme: Ein Token oder Budget nur aus Leerzeichen gilt jetzt als „kein Ziel“
(vorher hielten die Fabriken auch einen leeren Wert für verbunden und scheiterten erst am Aufruf).

**Bewusst nicht in dieser Task**
- Betrag und Payee auf einer nicht verknüpften Buchung bleiben abgelehnt wie heute (`amountNotInYnabReason`,
  `payeeLockReason`), bis ledger-w3r9d die Sperren umstellt.
- Betrag eines Übertrags (fragt `IsTrackingAccount`, zieht die Gegenbuchung nach), Kategorie auf einem Übertrag
  (`clearTransfer`), Übertrag setzen, Split, Neue Buchung, „Ist neu“, `retryPushToYnab`, Verwerfen, Löschen,
  Wiederherstellen: ledger-t8k2h und ledger-g6x1m. Ohne Ziel lehnen diese Wege weiter ab.
- Lesesicht und Sperren (ledger-w3r9d), Bob (ledger-c9j4q), Import (banking-import-m7b3z).

## Acceptance criteria
- [ ] GIVEN Token oder Budget fehlt, ist leer oder nur Leerzeichen, WHEN `YnabTarget.decide` oder `readWith` läuft,
      THEN `None`; mit beiden gesetzt `Some` mit Token und Budget (Erwartung als Literal). `Categories.ynabTarget` ruft
      `decide`, die Tests in `CategoryAdminTests.fs` zum YNAB-Ziel bleiben grün.
- [ ] GIVEN kein Ziel, WHEN `ynabPushWith` läuft, THEN `None`, und `connected` (wirft) wird nicht gerufen.
- [ ] GIVEN `push = None`, WHEN `setReviewMark`, `restoreReviewMark`, `setEntryCategory` (kein Übertrag),
      `setLenaFlag`, `restoreFlag` und `setEntryMemo` je auf einer verknüpften und einer nicht verknüpften Buchung
      laufen, THEN steht nur das Entscheidungs-Ereignis im Stream (`EntryReviewMarkChangedInBb`, `EntryRecategorized`,
      `EntryFlagChangedInBb`, `EntryMemoChangedInBb`), kein `…WriteBackFailed`, und das Ergebnis ist `…NotSent`.
- [ ] Dasselbe für `setEntryPayee` und `setEntryAmount` auf einer verknüpften Buchung. Auf einer nicht verknüpften
      bleiben beide ohne Ereignis abgelehnt, mit dem heutigen Satz.
- [ ] GIVEN `push = None`, WHEN `setReviewMarkBatch`, `restoreReviewMarkBatch`, `setEntryCategoryBatch`,
      `setLenaFlagBatch` und `restoreFlagBatch` über verknüpfte und nicht verknüpfte Buchungen laufen, THEN gibt es je
      Buchung nur das Entscheidungs-Ereignis, jedes `WriteBack` ist NotSent, kein Fehlvermerk.
- [ ] GIVEN `push = None` und ein offener alter Fehlschlag, WHEN eines der sechs „Erneut senden“ läuft, THEN
      `Ok …NotSent`, kein Ereignis, die Split- und Übertrags-Werkzeuge (werfen) werden nicht gerufen, der Spiegel wird
      nicht ausgelöst (Zähler 0), der Fehlschlag bleibt.
- [ ] GIVEN ein Ziel, THEN sind alle bestehenden Tests dieser Befehle grün; geändert ist nur der Aufbau der Ports
      (`Some push`).
- [ ] Der Strukturwächter `apiWirings` (`StructureGuardTests.fs`) belegt alle neun Fabriken mit `ynabPushWith` und dem
      richtigen `YnabClient.update*`, jede mit Gegenbeweis.
- [ ] Im Outcome: `grep -n "ynab_token\|ynab_default_budget_id" src/Server` mit jeder verbleibenden Fundstelle und
      ihrem Grund. Erwartet bleiben nur Einstellungen (`Api.fs` um 76, 224, 330, 652, 678, 686), der Spiegel
      (`CommandHandlers.fs` um 1853), `YnabTarget.fs` selbst und die Stellen späterer Tasks (`bookingYnabAccess`,
      `entryPushWith`, `splitWriteTools`, `transferWriteTools`, `importTargetOfAccountWith`, Duplikatprüfung,
      `BotApi.fs`).
- [ ] README ledger nennt `YnabTarget.decide` als die eine Entscheidungsstelle und sagt ausdrücklich, dass der Fall
      ohne YNAB-Ziel in der Produktion bis Etappe 4 Punkt 7 keinen Aufrufer hat.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Verfeinert am 2026-12-06 am Code. Entschieden ohne Rückfrage: Ort und Form der Entscheidung (`YnabTarget.fs`, Record
  mit Token und Budget), `…NotSent` als Ergebnis ohne Ziel (kein neuer Vertrag), „Erneut senden“ ohne Ziel tut nichts
  und lässt alte Fehlschläge stehen, ein Wert nur aus Leerzeichen gilt als kein Ziel.
- Bekannte Folge für die Prüfliste: Hat eine Buchung noch einen alten Fehlschlag aus der Zeit mit Ziel, blendet der
  Client ihn nach einer Änderung ohne Ziel nur lokal aus; nach dem Neuladen steht der Hinweis wieder da. Das räumt der
  Rückbau in Punkt 7 auf. Im Outcome nennen.
- Fundstellen `Api.fs`: `reviewMarkPush` 1010, `categoryPush` 1028, `flagPush` 1046, `ynabPushWith` 1065, `memoPush`
  1086, `payeePush` 1091, `amountPush` 1096, `flagBatchPush` 1113, `reviewMarkBatchPush` 1248, `categoryBatchPush` 1265,
  Verdrahtung in `ledgerApi` 1307 bis 1538, `ynabSettingsWith` 1857.
- Fundstellen `Ledger/CommandHandlers.fs`: `sendReviewMark` 1959, `setReviewMark` 2039, `restoreReviewMark` 2049,
  `retryReviewMarkWriteBack` 2062, `changeReviewMarkBatch` 2161, `pushCategory` 2347, `setEntryCategory` 2860,
  `setEntryCategoryBatch` 2940, `retryCategorizationOrSplitWriteBack` 3863 (Spiegel über `withMirrorAfterArrival` 3391),
  `pushFlag` 4162, `setLenaFlag` 4271, `retryFlagWriteBack` 4294, `pushMemo` 4341, `setEntryMemo` 4382, `pushPayee`
  4482, `setEntryPayee` 4528, `pushAmount` 4631, `setEntryAmount` 4744, `retryAmountWriteBack` 4815, Auswahl für Lena um
  4877 bis 5020.
- Tests heute: `LedgerReviewMarkTests`, `LedgerReviewMarkBatchTests`, `LedgerCategoryChangeTests`,
  `LedgerCategoryBatchTests`, `LedgerLenaFlagTests`, `LedgerLenaFlagBatchTests`, `LedgerMemoTests` (Vorbild `MemoProbe`),
  `LedgerPayeeTests` (Tests zu `ynabPushWith` um 923), `LedgerAmountTests`; mitbetroffen `LedgerHeldDuplicateTests`,
  `LedgerSplitWriteTests`, `LedgerTransferTests`. Rund 127 Aufrufe werden mechanisch auf `Some probe.Push` umgestellt;
  der neue Fall steht je Datei neben dem Fall „ohne YNAB-Verknüpfung“.
- `RemotingEndpointNegativeTests` ändert sich nicht (alle Zeilen scheitern vor dem Push). Playwright-Fixtures sind
  nicht betroffen, der Vertrag bleibt.
- Größe: an der Grenze eines Worker-Laufs, überwiegend mechanisch. Reicht es nicht, bouncen und teilen in (A)
  `YnabTarget`, `ynabPushWith`, Prüfvermerk, Kategorie, Lena und (B) Memo, Payee, Betrag.
- Rückweg (ADR 0112 Punkt 3, Roman): keine Vormerkung, Änderungen aus dem Probelauf gehen beim Zurückschalten verloren.
