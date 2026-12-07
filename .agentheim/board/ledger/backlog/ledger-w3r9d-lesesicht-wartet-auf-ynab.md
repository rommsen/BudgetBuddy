---
id: ledger-w3r9d
title: "Ohne YNAB-Ziel ist keine Buchung „noch nicht in YNAB“: Marke, Detailleiste, Zu tun, Zähler und Sperren folgen „wartet auf YNAB“"
status: backlog
type: feature
context: ledger
created: 2026-12-06
completed:
depends_on: [ledger-p4n7c]
blocks: []
tags: [etappe-4, ohne-ynab, lesesicht, client]
related_adrs: ["0112", "0106", "0021", "0087"]
related_research: []
prior_art: []
---

## Why
Etappe 4 Punkt 4 (ADR 0112 Punkt 4). „Noch nicht in YNAB“ folgt heute aus `LinkedToYnab`. Ohne YNAB-Ziel wäre jede in BB
angelegte Buchung dauerhaft so markiert, stünde in „Zu tun“, und Betrag und Payee wären an ihr gesperrt; ledger-p4n7c
hat diese beiden Sperren ausdrücklich dieser Task überlassen.

## What
**Abgeleiteter Begriff „wartet auf YNAB“:** nicht verknüpft und YNAB-Ziel aktiv (`YnabTarget.decide`). Er ersetzt
`not LinkedToYnab` in der Lesesicht des Kassenbuchs und in den Sperren für Betrag und Payee. Mit YNAB-Ziel ändert sich
sichtbar nichts.

**Vertrag (`src/Shared/Domain.fs`)**
- `LedgerEntryView.AwaitsYnab: bool` (Pflichtfeld, neben `LinkedToYnab` um 1233). `LinkedToYnab` bleibt für ältere
  Clients im PWA-Cache und behält seine Bedeutung (Verknüpfung).
- `payeeLockReason deletedInYnab awaitsYnab isTransfer` (um 1608): der zweite Parameter heißt `awaitsYnab`, der Satz
  `payeeNotInYnabReason` bleibt.

**Server**
- `ReadModel.toEntryView` (`Ledger/QueryHandlers.fs` um 115) bekommt `ynabTargetActive: bool` und setzt
  `AwaitsYnab = ynabTargetActive && not entry.LinkedToYnab`; `AmountLockReason` und `withAmountLock` (um 169, 193) mit
  demselben Wert.
- `getLedgerEntriesForAccount`, `getLedgerEntry`, `getReviewQueue`, `getLedgerEntriesPage`, `getEntriesNotInYnab` und
  das reine `entriesNotInYnab` bekommen `ynabTargetActive: bool` als ersten Parameter; ohne Ziel liefert
  `entriesNotInYnab` eine leere Liste.
- `Api.fs`: eine Hilfe `ynabTargetActive ()` über `YnabTarget.readWith Persistence.Settings.getSetting` (neben
  `ynabPushWith`, um 1007); die fünf Endpoints (um 1191, 1193, 1200, 1255, 1257) lesen sie je Anfrage einmal.
- `amountNotChangeableReason ynabTargetActive entry partner` (`CommandHandlers.fs` um 3709): Sperre „Noch nicht in
  YNAB“ nur mit Ziel. `amountLockReason`, `setEntryAmount`, `retryAmountWriteBack` übergeben `push.IsSome`;
  `changeSplits` (um 3761) übergibt `true` mit Kommentar „bis ledger-t8k2h“.
- `payeeNotChangeableReason ynabTargetActive entry` (um 4524); `setEntryPayee` und `retryPayeeWriteBack` übergeben
  `push.IsSome`.

**Client** (`Components/Ledger/`)
- `rowStatusMark` (View.fs um 256), `detailNoticeFor` (um 1108), `detailDeleteVisible` (um 1367) und `payeeLockFor`
  (Types.fs um 1151) lesen `AwaitsYnab`.
- `applyPushRetryResult` (State.fs um 560) setzt bei Erfolg `AwaitsYnab = false`; `ReviewConfirmedNew` (um 5487)
  `AwaitsYnab = entry.AwaitsYnab && not linked`. Der Client liest und schreibt `LinkedToYnab` nicht mehr.

**Fixtures:** die beiden Bauer `buildEntryFixture` (`scripts/ledger-filter-bar.mjs` um 32,
`scripts/ledger-status-column.mjs` um 58) setzen `AwaitsYnab: !(overrides.LinkedToYnab ?? <Vorgabe des Bauers>)` vor
`...overrides`, damit jede bestehende Fixture sichtbar gleich bleibt. Weitere Stellen in `scripts/*.mjs`, die eine
Zeile ohne die Bauer bauen, per `grep LinkedToYnab` suchen und mitziehen.

**Bewusst nicht in dieser Task**
- `getYnabPushState` und Bobs wiederholter Commit: ledger-c9j4q.
- Zähler „nicht in YNAB“ nach dem Abruf (`BankImport.countsOf`): banking-import-m7b3z (ohne Ziel gibt es vorher keinen
  Abruf).
- Abbrüche im Befehl für Verwerfen, Löschen, Wiederherstellen, Split, Übertrag: ledger-t8k2h. Der Löschen-Knopf
  erscheint ohne Ziel schon; bis t8k2h lehnt der Befehl ab (ohne Aufrufer in der Produktion).
- Texte der wartenden Buchung („Möglicherweise doppelt · noch nicht in YNAB“, „Geht erst nach deiner Entscheidung nach
  YNAB.“): hängen an `PossibleDuplicate` und bleiben unverändert bis Punkt 7.
- `loadEntriesNotLinkedToYnab`, Budget-Vergleich, Spiegel, Duplikat- und Import-Entscheidungen meinen die Verknüpfung
  und bleiben.

## Acceptance criteria
- [ ] GIVEN eine nicht verknüpfte, nicht gelöschte, nicht wartende Buchung, WHEN `toEntryView false` und
      `toEntryView true` laufen, THEN ist `AwaitsYnab` `false` bzw. `true` und `AmountLockReason` `None` bzw.
      `Some amountNotInYnabReason`; eine verknüpfte Buchung mit Ziel hat `AwaitsYnab = false` (Gegenprobe: dieselbe
      Buchung, nur das Ziel wechselt).
- [ ] Je Leser (`getLedgerEntriesPage`, `getLedgerEntry`, `getLedgerEntriesForAccount`, `getReviewQueue`) ein
      Handler-Test: ohne Ziel `AwaitsYnab = false` an der nicht verknüpften Buchung, mit Ziel `true`.
- [ ] GIVEN eine nicht verknüpfte Buchung mit offenem Push-Fehlschlag und eine ohne bekannten Ausgang, WHEN
      `getEntriesNotInYnab false` läuft, THEN leere Liste; mit `true` beide in der heutigen Folge (bestehende Tests
      `LedgerCashBookingTests` grün mit `true`).
- [ ] GIVEN `push = None` und eine nicht verknüpfte Buchung, WHEN `setEntryPayee` bzw. `setEntryAmount` laufen, THEN
      `PayeeChanged`/`AmountChanged` mit `…NotSent`, im Stream nur `EntryPayeeChangedInBb` bzw.
      `EntryAmountChangedInBb`, kein Fehlschlag (ersetzt die Erwartung in `LedgerPayeeTests` um 380 und
      `LedgerAmountTests` um 563). Ein ganzer Übertrag ohne Ziel bleibt mit `amountTransferWithoutYnabReason` abgelehnt.
- [ ] GIVEN ein Ziel (`Some probe.Push`), THEN bleiben Payee und Betrag an einer nicht verknüpften Buchung ohne
      Ereignis abgelehnt mit den heutigen Sätzen (Tabelle `LedgerAmountTests` um 640 bis 670, `LedgerPayeeTests` um
      362, 479).
- [ ] `payeeLockReason`: Tabelle mit `awaitsYnab` (gelöscht, wartet, Übertrag, frei), Literal-Erwartungen.
- [ ] Client unter .NET: GIVEN `LinkedToYnab = false, AwaitsYnab = false`, THEN `rowStatusMark` ist `RowOtherStates`,
      `payeeMarks` ohne `PayeeNotInYnab`, `detailNoticeFor` ohne `NotInYnabNotice`, `detailDeleteVisible` true,
      `payeeLockFor` None (Gegenprobe gegen „liest noch `LinkedToYnab`“); GIVEN `AwaitsYnab = true`, THEN wie heute.
      `applyPushRetryResult` mit `PushToYnabSent` und `ReviewConfirmedNew` setzen `AwaitsYnab = false`.
- [ ] Strukturwächter `apiWirings` (`src/Tests/StructureGuardTests.fs` um 692): die fünf Lese-Endpoints lesen das Ziel
      über `YnabTarget.readWith Persistence.Settings.getSetting`, je Muster mit Gegenbeweis.
- [ ] GIVEN ein YNAB-Ziel, THEN zeigen Liste, Detail und „Zu tun“ dasselbe wie vorher: alle bestehenden Tests und
      Browser-Tests grün, nur der Aufbau geändert (`true` als Ziel). Im Outcome Screenshots der Zeile „Nicht in YNAB
      und zu prüfen“ (`scripts/layout-states.mjs` um 538) samt offenem Detail, vorher und nachher, bei 412 px und
      1280 px, ohne Unterschied.
- [ ] `grep -rn "LinkedToYnab" src/Client` liefert keine Treffer (im Outcome).
- [ ] Fixtures in `scripts/*.mjs` mitgezogen (beide Bauer); `npm run test:scripts` grün.
- [ ] README ledger (`.agentheim/knowledge/contexts/ledger/README.md`): neues Bullet **Wartet auf YNAB**;
      **LinkedToYnab** (um 232), **Erneut senden (Noch nicht in YNAB)** (259), **Buchung löschen (im Detail)** (278),
      **Betrag bearbeiten** (279), **Zu tun (Übersicht)** (281), **Buchung nicht in YNAB** (282), **Payee ändern**
      (283) und **YNAB-Ziel** (323) nennen „wartet auf YNAB“ statt „nicht verknüpft“, mit dem Satz, dass der Fall ohne
      Ziel bis Etappe 4 Punkt 7 keinen Aufrufer hat.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Angelegt am 2026-12-06, verfeinert am 2026-12-07 am Code (Stand 55e78f43).
- Feldform: Pflicht-Bool `AwaitsYnab` je Buchung, vom Server gerechnet. Grund: eine Wahrheit beim Server, der die
  Sperren für Betrag und Payee im Befehl ohnehin braucht und `AmountLockReason` schon rechnet. Ein Feld am Rahmen gäbe
  zwei Wahrheiten und einen neuen Ladezug; `LinkedToYnab` umzudeuten hieße, das Feld falsch zu benennen. `bool option`
  scheidet aus, weil `None` wieder auf `LinkedToYnab` zurückfiele. Ältere Clients kennen das neue Feld nicht und lesen
  `LinkedToYnab` wie bisher, mit Ziel identisch (dass Fable.Remoting unbekannte Felder überliest, ist angenommen; der
  Worker belegt es oder nennt es im Outcome).
- Fundstellen Server:
  - `QueryHandlers.fs`: `toEntryView` 115, `AmountLockReason` 169, `LinkedToYnab` 171, `withAmountLock` 193,
    `getLedgerEntriesForAccount` 559, `getLedgerEntry` 591, `getReviewQueue` 614, `getYnabPushState` 645 (nicht hier),
    `entriesNotInYnab` 661, `getEntriesNotInYnab` 685, `getLedgerEntriesPage` 764.
  - `CommandHandlers.fs`: `amountNotInYnabReason` 3673, `amountNotChangeableReason` 3709 (Bedingung 3726),
    `changeSplits` 3761, `payeeNotChangeableReason` 4524, `setEntryPayee` 4605, `retryPayeeWriteBack` 4652,
    `amountLockReason` 4789, `setEntryAmount` 4826 bis 4834, `retryAmountWriteBack` 4919.
  - `Api.fs`: `ynabPushWith` 1009, Lese-Endpoints 1191, 1193, 1200, 1255, 1257.
- Fundstellen Client:
  - `View.fs`: `rowStatusMark` 253, Marke 618 bis 620 und 824, `detailNoticeFor` 1099, Leiste 1247,
    `detailDeleteVisible` 1367, Knopf 1952.
  - `Types.fs`: `amountLockFor` 1037, `payeeLockFor` 1148.
  - `State.fs`: `applyPushRetryResult` 560, `ReviewConfirmedNew` 5478.
- Bestehende Tests: `LedgerNotInYnabClientTests` (43 bis 131), `LedgerEntryDeletionClientTests` (69 bis 75),
  `LedgerPayeeClientTests` (187), `LedgerPayeeTests` (152 bis 155, 362, 380, 479), `LedgerAmountTests` (563, 640 bis
  670), `LedgerCashBookingTests` (892 bis 990).
- Mechanisch: rund 180 Testaufrufe bekommen `true` (`getLedgerEntriesPage` 96, `toEntryView` 39, `getLedgerEntry` 15,
  `entriesNotInYnab`/`getEntriesNotInYnab` 14, `getReviewQueue` 10, `getLedgerEntriesForAccount` 8), rund 26
  `LedgerEntryView`-Konstruktionen in Tests meldet der Compiler. Reicht ein Worker-Lauf nicht, bouncen und teilen in
  (A) Vertrag, Server und Fixtures, (B) Client.
- Abgrenzung zu ledger-t8k2h: gemeinsam nur `CommandHandlers.fs` 3761 (`true` wird in t8k2h zum eigenen Signal) und
  ein Aufruf in `LedgerSplitWriteTests.fs`; in `Api.fs` verschiedene Zeilen; `StructureGuardTests.apiWirings` ggf.
  beide. `Validation.fs`, `Events.fs`, Codecs nicht hier. Wer als Zweiter landet, löst die eine Zeile auf.
- Kein neues sichtbares Element; Styleguide nur für den unveränderten Fall mit Ziel relevant.
- Ein Browser-Test für die Zeile ohne Ziel entfällt (Doktrin Punkt 1: reine Funktion, unter .NET prüfbar).
