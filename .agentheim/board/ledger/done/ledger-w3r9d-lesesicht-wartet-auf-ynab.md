---
id: ledger-w3r9d
title: "Ohne YNAB-Ziel ist keine Buchung „noch nicht in YNAB“: Marke, Detailleiste, Zu tun, Zähler und Sperren folgen „wartet auf YNAB“"
status: done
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

## Verifier note (iteration 1)
**REASONS:**
- Kriterium README nicht erfüllt. Die acht Bullets sollen „wartet auf YNAB“ nennen, jeweils mit dem Satz, dass der Fall ohne Ziel bis Etappe 4 Punkt 7 keinen Aufrufer hat. Im README_DELTA steht der Satz nur bei „Buchung löschen“, „Buchung nicht in YNAB“, „YNAB-Ziel“ und im neuen Bullet „Wartet auf YNAB“. Ohne ihn beschreiben neues Verhalten ohne Ziel: „Betrag bearbeiten“ („ohne YNAB-Ziel ist der Betrag einer nicht verknüpften Buchung änderbar …“), „Payee ändern“ („ohne YNAB-Ziel ist der Payee … änderbar …“), „Zu tun (Übersicht)“ („(ohne YNAB-Ziel keiner)“), „Erneut senden“ („(ohne YNAB-Ziel gibt es die Leiste nicht)“). Auch „LinkedToYnab“ hat den Satz nicht.
- Code, Tests, Scope, grep, Screenshots, Selektor und Abgrenzung sind in Ordnung; die Gegenproben sind echt.
- Gate im Lauf des Verifiers: ein Ausfall unter Last (`[flow:payee-aendern] Handy`, `scripts/ledger-payee.test.mjs:140`) bei parallelem Gate des anderen Worktrees, allein dreimal grün. Der Conductor lässt vor dem Integrieren ein ungestörtes Gate laufen.

**SUGGESTED_FIX:** Im README_DELTA bei „Betrag bearbeiten“, „Payee ändern“, „Zu tun (Übersicht)“, „Erneut senden“ und „LinkedToYnab“ den Satz ergänzen, dass in der Produktion Token und Budget eingerichtet sind und der Fall ohne YNAB-Ziel dort bis Etappe 4 Punkt 7 (Schalter „ohne YNAB“) keinen Aufrufer hat, oder die Aussagen zum Fall ohne Ziel direkt damit verknüpfen. Danach `npm run check:readme-delta` erneut.

**ITERATION_HINT:** likely-fixable

## Outcome

„Wartet auf YNAB“ (ADR 0112 Punkt 4) ist gebaut. Der Server rechnet je Buchung `LedgerEntryView.AwaitsYnab = ynabTargetActive && not LinkedToYnab` (neues Pflichtfeld in `src/Shared/Domain.fs`, `LinkedToYnab` bleibt mit seiner Bedeutung). Zeilenmarke, Payee-Kennzeichen, Detailleiste, Löschen-Knopf, „Zu tun“ und die Sperren für Betrag und Payee lesen diesen Begriff. In der Produktion ist das YNAB-Ziel eingerichtet, der Fall ohne Ziel hat bis Etappe 4 Punkt 7 keinen Aufrufer.

**Server**
- `src/Server/Ledger/QueryHandlers.fs`: `ReadModel.toEntryView` und `ReadModel.withAmountLock` bekommen `ynabTargetActive` als ersten Parameter, ebenso `getLedgerEntriesForAccount`, `getLedgerEntry`, `getReviewQueue`, `getLedgerEntriesPage`, `getEntriesNotInYnab` und das reine `entriesNotInYnab` (ohne Ziel leere Liste).
- `src/Server/Api.fs`: Hilfe `ynabTargetActive ()` über `YnabTarget.readWith Persistence.Settings.getSetting` neben `ynabPushWith`; die fünf Lese-Endpoints lesen sie je Anfrage einmal.
- `src/Server/Ledger/CommandHandlers.fs`: `amountNotChangeableReason ynabTargetActive entry partner` (Sperre „Noch nicht in YNAB“ nur mit Ziel); `amountLockReason`, `setEntryAmount`, `retryAmountWriteBack` übergeben `push.IsSome`; `changeSplits` übergibt `true` mit Kommentar „bis ledger-t8k2h“. `payeeNotChangeableReason ynabTargetActive entry`, `setEntryPayee` und `retryPayeeWriteBack` übergeben `push.IsSome`.
- `src/Shared/Domain.fs`: `payeeLockReason deletedInYnab awaitsYnab isTransfer`, der Satz `payeeNotInYnabReason` bleibt.

**Client** (`src/Client/Components/Ledger/`): `rowStatusMark`, `detailNoticeFor`, `detailDeleteVisible` (View.fs) und `payeeLockFor` (Types.fs) lesen `AwaitsYnab`; `applyPushRetryResult` setzt bei Erfolg `AwaitsYnab = false`, `ReviewConfirmedNew` setzt `AwaitsYnab = entry.AwaitsYnab && not linked` (State.fs). `grep -rn "LinkedToYnab" src/Client` liefert keine Treffer (0 Zeilen).

**Tests** (neu, je Kriterium)
- `toEntryView` mit `false`/`true` an derselben nicht verknüpften Buchung, dazu eine verknüpfte mit Ziel: `src/Tests/LedgerFilterButtonTests.fs` („toEntryView setzt AwaitsYnab und die Betragssperre nur mit YNAB-Ziel“).
- Je Leser (`getLedgerEntriesPage`, `getLedgerEntry`, `getLedgerEntriesForAccount`, `getReviewQueue`) ein Handler-Test auf der In-Memory-DB, dieselbe Buchung ohne und mit Ziel: `src/Tests/LedgerCashBookingTests.fs`, Liste „Wartet auf YNAB: die Leser des Kassenbuchs“.
- `entriesNotInYnab false` leer, mit `true` Fehlschlag vor unbekannt; `getEntriesNotInYnab false` auf derselben Datenbank leer (`LedgerCashBookingTests`, bestehende Tests mit `true` grün).
- `setEntryPayee`/`setEntryAmount` mit `push = None` an einer nicht verknüpften Buchung: `PayeeChanged`/`AmountChanged`, `…NotSent`, nur `EntryPayeeChangedInBb` bzw. `EntryAmountChangedInBb`, kein Fehlschlag (ersetzt die Erwartung in `LedgerPayeeTests` und `LedgerAmountTests`). Der ganze Übertrag ohne Ziel bleibt mit `amountTransferWithoutYnabReason` abgelehnt (bestehender Test grün). Mit `Some probe.Push` bleiben die Ablehnungen mit den heutigen Sätzen (Tabellen in `LedgerAmountTests` und `LedgerPayeeTests` unverändert grün).
- `payeeLockReason`: Tabelle mit `awaitsYnab` (gelöscht, wartet, Übertrag, frei) und Literal-Erwartungen (`LedgerPayeeTests`).
- Client unter .NET (`src/Tests/LedgerNotInYnabClientTests.fs`, Liste „Wartet auf YNAB: die Lesesicht folgt AwaitsYnab, nicht LinkedToYnab“): `LinkedToYnab = false, AwaitsYnab = false` ergibt `RowOtherStates`, kein `PayeeNotInYnab`, keine Leiste, Löschen sichtbar, `payeeLockFor` None; dieselbe Buchung mit `AwaitsYnab = true` wie heute. `applyPushRetryResult` mit `PushToYnabSent` setzt `AwaitsYnab = false` und lässt `LinkedToYnab` unberührt. `ReviewConfirmedNew`: `LedgerReviewClientTests` prüft `AwaitsYnab` false nach Erfolg, true nach Fehlschlag.
- Strukturwächter `src/Tests/StructureGuardTests.fs`: eigener Block `ledgerReadEndpoints`/`ledgerReadWirings` (in `apiWirings` per `@ ledgerReadWirings` eingehängt) für die Hilfe und die fünf Endpoints, Gegenbeweis-Test „Lese-Endpoints des Kassenbuchs ohne das echte YNAB-Ziel werden gemeldet“ (leere Settings, `return true`, `IsNone`, je Endpoint festes `true`/`false` und ohne Hilfe, nur im Kommentar).

Mechanisch: rund 180 Testaufrufe bekommen `true` als Ziel, die `LedgerEntryView`-Konstruktionen und die Kopien `with LinkedToYnab = …` in Client-Tests setzen `AwaitsYnab` passend (Fall mit Ziel).

**Fixtures:** `buildEntryFixture` in `scripts/ledger-filter-bar.mjs` und `scripts/ledger-status-column.mjs` setzen `AwaitsYnab: !(overrides.LinkedToYnab ?? <Vorgabe>)` vor `...overrides`. Alle übrigen Stellen in `scripts/*.mjs` bauen ihre Zeilen über diese beiden Bauer (geprüft per `grep -rn LinkedToYnab scripts/`). `scripts/remoting-roundtrip.test.mjs` wurde rot: Der echte Server dort hat kein YNAB-Ziel, die nicht verknüpfte „Bäckerei Probe“ wartet nicht mehr, ihr Betrag ist im Detail änderbar, und `getByRole("button", { name: /^Betrag/ }).first()` traf „Betrag bearbeiten“ statt des Filters. Der Selektor schließt das jetzt aus (`/^Betrag(?! bearbeiten)/`), mit Kommentar.

**Mit YNAB-Ziel unverändert:** alle bestehenden Tests und Browser-Tests grün. Screenshots der Zeile „Nicht in YNAB und zu prüfen“ (Zustand `kassenbuch` aus `scripts/layout-states.mjs`) samt offenem Detail, vorher (Bundle vom Stand 1ec4d202) und nachher:
- /private/tmp/claude-501/s/006986525880/scratchpad/shots-w3r9d/vorher-zeile-412.png, /private/tmp/claude-501/s/006986525880/scratchpad/shots-w3r9d/nachher-zeile-412.png
- /private/tmp/claude-501/s/006986525880/scratchpad/shots-w3r9d/vorher-detail-412.png, /private/tmp/claude-501/s/006986525880/scratchpad/shots-w3r9d/nachher-detail-412.png
- /private/tmp/claude-501/s/006986525880/scratchpad/shots-w3r9d/vorher-zeile-1280.png, /private/tmp/claude-501/s/006986525880/scratchpad/shots-w3r9d/nachher-zeile-1280.png
- /private/tmp/claude-501/s/006986525880/scratchpad/shots-w3r9d/vorher-detail-1280.png, /private/tmp/claude-501/s/006986525880/scratchpad/shots-w3r9d/nachher-detail-1280.png
Pixelvergleich (`/private/tmp/claude-501/s/006986525880/scratchpad/diff-w3r9d.mjs`): Liste, Marke „nicht in YNAB“, Leiste „Noch nicht in YNAB“ mit „Erneut senden“ und das ganze Detail sind gleich. Unterschiede nur im Seitenkopf (y 10 bis 56: Uhrzeit „Gespiegelt heute …“ und Kopfleiste). Ein zweiter Lauf mit dem alten Bundle (`/private/tmp/claude-501/s/006986525880/scratchpad/shots-w3r9d/vorher2-*.png`) zeigt gegen nachher denselben Kopf-Unterschied, er kommt also vom Zeitpunkt des Laufs, nicht vom Code.

**Ältere Clients:** Dass Fable.Remoting im PWA-Cache das unbekannte Feld `AwaitsYnab` überliest, ist angenommen und nicht belegt; mit Ziel ist `LinkedToYnab` für sie gleichbedeutend.

**README-Delta:** `npm run check:readme-delta -- --bc ledger` Exit 0, kein `--keep`. „Ganz nachlesen“: BuchungÜbernehmen passt, SplitSetzen passt, PushErneutSenden passt (meint die Verknüpfung), BuchungErfassen passt, BetragSetzen passt (nennt `amountNotChangeableReason`), PayeeÄndern passt (nennt `payeeLockReason`), PayeeEntfernen passt, ValuationRecorded passt.

`./verify.sh`: VERIFY: PASS (dotnet 6639 grün, node 465 grün). Iteration 2 ändert nur das README_DELTA: Bei „LinkedToYnab“, „Erneut senden (Noch nicht in YNAB)“, „Betrag bearbeiten“, „Zu tun (Übersicht)“ und „Payee ändern“ ist jede Aussage zum Fall ohne YNAB-Ziel jetzt direkt mit dem Satz verknüpft, dass in der Produktion Token und Budget eingerichtet sind und der Fall dort bis Etappe 4 Punkt 7 keinen Aufrufer hat. Der Worktree ist unverändert gegenüber dem wip-Commit a85dd2c6, das `VERIFY: PASS` der Iteration 1 gilt weiter; `npm run check:readme-delta` Exit 0, die Liste „ganz nachlesen“ ist dieselbe (alle „passt“). Der erste Lauf war rot nur durch den Selektor in `remoting-roundtrip.test.mjs` (oben).

**Kann-Zeilen** (Kann-Sammlung ledger, kein eigenes Ticket):
- `src/Tests/LedgerEntryDeletionClientTests.fs` und `LedgerPayeeClientTests.fs` prüfen den Fall „wartet“ nur mit `AwaitsYnab = true`; die Gegenprobe ohne Ziel steht gebündelt in `LedgerNotInYnabClientTests`.
- Der Strukturwächter prüft die Übergabe von `active` je Endpoint per Muster; ein Verhaltenstest über die Record-Felder in `Api.fs` mit gesetzten Einstellungen wäre billiger zu lesen, braucht aber die geteilte Settings-Tabelle.
