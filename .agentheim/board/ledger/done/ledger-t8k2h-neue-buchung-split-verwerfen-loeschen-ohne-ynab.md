---
id: ledger-t8k2h
title: "Neue Buchung, Verwerfen, Löschen und Wiederherstellen laufen ohne YNAB-Ziel allein in BB"
status: done
type: feature
context: ledger
created: 2026-12-06
completed:
depends_on: [ledger-p4n7c]
blocks: [ledger-h5d2n]
tags: [etappe-4, ohne-ynab, schreibwege, server, ereignis-version]
related_adrs: ["0112", "0091", "0092", "0021"]
related_research: []
prior_art: [ledger-p4n7c]
---

## Why
Etappe 4 Punkt 4 (ADR 0112 Punkte 3 und 4). Neue Buchung, Verwerfen, Löschen und Wiederherstellen brechen ohne YNAB mit
„YNAB ist nicht vollständig eingerichtet“ ab (`bookingYnabAccess`, `Api.fs` 432). Verwerfen und Löschen gehen zuerst zu
YNAB (ADR 0091, ADR 0092) und verlangen eine Verknüpfung. `EntryDiscardedInBb` und `EntryDeletedInBb` tragen YNABs Id
als Pflichtfeld. Teil 1 von 2; Split und Übertrag folgen in ledger-h5d2n.

## What
Nur für den Fall ohne YNAB-Ziel (`YnabTarget.decide`); mit Ziel bleibt jeder Weg unverändert.

**Ports als Option (Muster ledger-p4n7c)**
- `addCashExpenseWith` (`CommandHandlers.fs` 1102) nimmt `push: (unit -> Async<YnabResult<string>>) option`. `None`:
  `CashExpenseAdded` samt Folge-Ereignissen, kein Push, kein `EntryPushToYnabFailed`, kein Spiegel-Auslöser,
  `Ok entryId`. `addCashExpense` (Bob, 1163) reicht `Some push` durch, `AddCashExpense` bleibt, `BotApi.fs` ändert
  sich nicht.
- `LedgerBookingTools` (2697): `Push` und `FetchPayees` werden Option. `addLedgerBooking` liefert ohne Ziel
  `PushFailure = None`.
- `discardCapturedBooking` (2796) und `deleteEntry` (4047) nehmen `deleteInYnab … option`, `restoreDeletedEntry` (4103)
  `createInYnab … option`. Ohne Ziel: kein Verknüpfungszwang (2818, 4085), kein YNAB-Konto nötig (4126), kein
  `EntryRestoreSentToYnab`, kein Aufruf, kein Spiegel-Auslöser.
- `resolveCategoryRefWith` (`QueryHandlers.fs` 1207) nimmt `fromYnab … option`; ohne Ziel gilt nur BBs Kategorienliste
  (`ledger_categories`), eine unbekannte Kategorie wird ohne Aufruf abgelehnt, mit einem Satz ohne YNAB-Bezug
  („Die Kategorie gibt es nicht mehr.“). Der Satz steht wie heute am Feld Kategorie, nicht als Toast.
- `Api.fs`: `addLedgerBookingWith`, `discardCapturedBookingWith`, `deleteEntryWith`, `restoreDeletedEntryWith` lesen
  `YnabTarget.readWith`; `bookingYnabAccess` und `bookingYnabMissingText` entfallen. `LedgerBookingPorts`,
  `EntryDeletionPorts` und ihre `live*`-Werte bleiben.

**Ereignisse, Schema-Version 2**
- `EntryDiscardedInBb.YnabTransactionId` und `EntryDeletedInBb.YnabTransactionId` werden `string option`;
  `EntryRestoredInBb.OldYnabTransactionId` und `NewYnabTransactionId` ebenso. Version 1 liest sich als `Some`
  (Vorbild `EntryPayeeChangedInBb` Version 1 und 2, `Events.fs` 1778 bis 1781).
- Ohne Ziel schreiben Verwerfen und Löschen `None`, Wiederherstellen beide `None`.
- `apply` von `EntryRestoredInBb` ohne neue Id setzt nur `DeletedInYnab = false` (kein Leeren von `TransferEntryId`,
  `SplitTransferCounterparts`, Fehlschlägen); `linksFrom` stiftet dann nichts, die alte `ynab`-Verknüpfung bleibt die
  aktuelle. `importIdMatchEvents` (Spiegel) setzt `Some`.
- Historie: Verwerfen ohne Id „In BB verworfen (Rückgängig)“; Löschen und Wiederherstellen wie heute.
- Mit Ziel und einem Lösch-Ereignis ohne Id stellt `restoreDeletedEntry` nur in BB wieder her, ohne POST: YNAB hat die
  Buchung nie gelöscht.

**Übertrag ohne Ziel bleibt bis ledger-g6x1m abgelehnt** (feste Sätze nach dem Vorbild
`amountTransferWithoutYnabReason`, ohne Ereignis, ohne Aufruf): Neue Buchung als Übertrag (`BookAsTransfer`);
Verwerfen, Löschen und Wiederherstellen eines ganzen Übertrags (`TransferAccountId` oder `TransferEntryId`, beim
Wiederherstellen auch `TransferAccountId` im Lösch-Ereignis) und einer Buchung mit Übertragszeile im Split. Grund: Ohne
Gegenbuchung in BB stünde das Zielkonto mit falschem Saldo da, oder eine von YNAB gebrachte Gegenbuchung bliebe
verwaist stehen. ledger-g6x1m führt die Gegenbuchung nach und hebt die Ablehnungen auf.

**Bleibt ohne Ziel gesperrt:** abgeglichen (Punkt 5), wartendes Duplikat, offener Ersatz (`replacementPendingText`),
schon gelöscht, Verwerfen nur für in BB erfasste Buchungen.

**Nicht hier:** Split und Übertrag setzen oder aufheben (ledger-h5d2n), Lesesicht und Sperren für Betrag und Payee
(ledger-w3r9d), Bob (ledger-c9j4q), Import-Push (banking-import-m7b3z), „Erneut senden“ und „Ist neu“ (`entryPushWith`).

## Acceptance criteria
- [ ] GIVEN kein YNAB-Ziel und Ports, die bei jedem YNAB-Aufruf werfen, WHEN „Neue Buchung“ auf einem gespiegelten
      Konto mit Kategorie läuft (Befehl und `addLedgerBookingWith` mit `Setting = None`), THEN steht genau
      `CashExpenseAdded` im Stream, kein `EntryPushToYnabFailed`, kein `EntryLinkedToYnab`, Spiegel-Zähler 0,
      `PushFailure = None`, die Buchung steht im Kassenbuch.
- [ ] GIVEN kein Ziel und eine Kategorie nur in `ledger_categories`, THEN gelingt die Buchung mit deren Namen; GIVEN
      eine Kategorie, die die Liste nicht kennt, THEN abgelehnt mit dem neuen Satz (Literal), kein Ereignis,
      `LoadYnabCategories` (wirft) ungerufen. GIVEN ein Ziel, THEN fragt der Rückfall YNAB wie heute (zählender Port).
- [ ] GIVEN kein Ziel, WHEN eine in BB erfasste Buchung verworfen wird, je verknüpft und nicht verknüpft, THEN steht
      `EntryDiscardedInBb` mit `YnabTransactionId = None` im Stream, `Delete` (wirft) ungerufen, Spiegel-Zähler 0, die
      Buchung gilt als gelöscht.
- [ ] GIVEN kein Ziel, WHEN eine Buchung gelöscht und danach wiederhergestellt wird, je verknüpft und nicht verknüpft,
      THEN `EntryDeletedInBb` mit `None` und `EntryRestoredInBb` mit `None`/`None`, `Delete` und `Create` (werfen)
      ungerufen, kein `EntryRestoreSentToYnab`, Spiegel-Zähler 0; die verknüpfte Buchung trägt danach dieselbe
      aktuelle YNAB-Id wie vorher, kein `ynab-superseded`.
- [ ] GIVEN kein Ziel und ein ganzer Übertrag (beide Seiten), eine Buchung mit Übertragszeile im Split und eine Neue
      Buchung mit `BookAsTransfer`, WHEN verworfen, gelöscht, wiederhergestellt oder angelegt wird, THEN abgelehnt mit
      dem jeweiligen Satz (Literal), kein Ereignis, `FetchPayees` (wirft) ungerufen.
- [ ] GIVEN kein Ziel, eine abgeglichene, eine schon gelöschte, eine wartende und eine Buchung mit offenem Ersatz, THEN
      lehnen Verwerfen, Löschen und Wiederherstellen mit den heutigen Sätzen ab.
- [ ] GIVEN ein Ziel und ein Lösch-Ereignis ohne Id, WHEN wiederhergestellt wird, THEN `EntryRestoredInBb` ohne neue
      Id, `Create` (wirft) ungerufen.
- [ ] Codec: Rundreise je Version und Ereignis. Ein JSON-Literal der Version 1 von `EntryDiscardedInBb`,
      `EntryDeletedInBb` und `EntryRestoredInBb` liest sich mit `Some`; Version 2 rundreist mit `None` und mit `Some`;
      `schemaVersion` ist 2. Replay eines alten Logs (Version 1) ergibt denselben Zustand wie vorher.
- [ ] GIVEN ein Ziel, THEN sind alle bestehenden Tests der vier Wege grün; geändert ist nur der Aufbau der Ports
      (`Some …`). Ausnahme mit neuem Sinn: `LedgerEntryDeletionTests` „ohne YNAB-Einrichtung: Fehler ohne Aufruf“ (um
      813) wird „ohne YNAB-Ziel: Löschen gelingt ohne Aufruf“.
- [ ] Pflichtliste der Doktrin: `RemotingEndpointNegativeTests` hat für alle vier Endpoints weiter eine Zeile mit
      ungültiger Eingabe, keine erwartet `bookingYnabMissingText` (grep im Outcome). Die Live-Anschlüsse
      (`liveLedgerBookingPorts`, `liveEntryDeletionPorts`, die vier Endpoint-Einzeiler) sind in `apiWirings` belegt,
      mit Gegenbeweis.
- [ ] Gegenprobe von Hand im Outcome: den `None`-Zweig vor der Verknüpfungsprüfung in `deleteEntry` entfernen, genau
      die Tests „ohne YNAB-Ziel“ werden rot; zurückgesetzt.
- [ ] README ledger (`.agentheim/knowledge/contexts/ledger/README.md`; Bullets **Buchung erfassen (Neue Buchung)**
      276, **Erfasste Buchung verwerfen (Rückgängig)** 277, **Buchung löschen (im Detail)** 278, **YNAB-Ziel** 323,
      Key events 349 und 350, Key commands 425 bis 427, Ereignisse 612 und 616) und Nachträge in ADR 0091 und ADR 0092
      beschreiben beide Fälle, den Satz zum Zurückschalten und dass der Fall ohne Ziel bis Etappe 4 Punkt 7 keinen
      Aufrufer hat.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Angelegt am 2026-12-06, verfeinert am 2026-12-07 am Code (Stand 55e78f43) und geteilt: diese Task (Neuanlage,
  Verwerfen, Löschen, Wiederherstellen, Ereignis-Versionen) und ledger-h5d2n (Split, Werkzeuge als Option, Übertrag
  setzen und aufheben).
- Entschieden beim Verfeinern (Conductor, nach dem Muster aus dem Review von ledger-p4n7c): Alles, was einen Übertrag
  ohne Ziel anfasst, lehnt bis ledger-g6x1m mit festem Satz ab, statt ohne Gegenbuchung gebaut zu werden. Das weicht
  vom ersten Task-Text ab („Übertrag setzen und aufheben ohne Verknüpfungszwang“); ohne Wirkung in der Produktion bis
  Punkt 7. Roman ist informiert (Prüfliste).
- Weitere Annahmen: Option am Port wie p4n7c; Ergebnis ohne Ziel über die vorhandenen Typen
  (`LedgerBookingCreated.PushFailure = None`, `Ok ()`), kein Vertrag in `src/Shared/`, keine Fixture; Version 2 auch
  für `EntryRestoredInBb`; Wiederherstellen mit Ziel ohne Lösch-Id nur in BB; Sperren aus YNABs Stand bleiben.
- Rückweg (ADR 0112 Punkt 3), Satz für README und ADR-Nachträge: Ohne YNAB-Ziel erfährt YNAB von Verwerfen, Löschen
  und Wiederherstellen nichts. Schaltet Roman zurück, steht eine ohne Ziel verworfene oder gelöschte, verknüpfte
  Buchung in YNAB weiter, in BB bleibt sie gelöscht (der Spiegel hebt ein Löschen nicht auf, `observe` in `Domain.fs`
  um 1684), und die Salden weichen ab, bis Roman sie in YNAB löscht. Eine ohne Ziel wiederhergestellte Buchung, die
  YNAB schon gelöscht hatte, fehlt in YNAB. Eine ohne Ziel neu angelegte Buchung lässt sich danach mit „Erneut senden“
  schicken.
- Fundstellen `Api.fs`: `bookingYnabMissingText` 429, `bookingYnabAccess` 432, `addLedgerBookingWith` 444 (Abbruch 455,
  Werkzeuge 458 bis 471), `discardCapturedBookingWith` 477 (482), `ledgerBookingPortsOn` 496, `deleteEntryWith` 520
  (525), `restoreDeletedEntryWith` 538 (543), `liveEntryDeletionPorts` 567, Endpoints 1284 bis 1291.
- Fundstellen `Ledger/CommandHandlers.fs`: `importIdMatchEvents` 600 (Restore 627 bis 635), `addCashExpenseWith` 1102
  (Ereignis 1141, Push 1143, Spiegel 1158), `addCashExpense` 1163, `withTransferPayeeFallback` 2488,
  `LedgerBookingTools` 2697, `addLedgerBooking` 2717 (Übertrag 2731, Push 2770), `discardCapturedBooking` 2796
  (Verknüpfung 2818, DELETE 2821), `isWholeTransfer` 3694 (steht nach `discardCapturedBooking`, vorziehen oder lokal
  prüfen), `deletedInBbPayloadOf` 3987, `pendingDeletionIn` 4029, `deleteEntry` 4047 (4085, 4087),
  `restoreDeletedEntry` 4103 (4126, 4138, 4150, 4158).
- Fundstellen sonst: `Events.fs` Payloads 370, 408, 430, `schemaVersion` 803 bis 805, Codecs 1423 bis 1509,
  `decodePayload` 1794 bis 1799; `Ledger/Domain.fs` `apply` 806 bis 831, `linksFrom` 1093 bis 1100; `QueryHandlers.fs`
  Historie 481 bis 483, `resolveCategoryRefWith` 1207, Sätze 1199 bis 1200.
- Tests heute: `LedgerBookingCaptureTests` (Adapter 407 bis 470), `LedgerCashBookingTests` (Kategorie 365 bis 398),
  `LedgerEntryDeletionTests` (Codec 188, nicht verknüpft 414, Adapter 804 bis 819), `LedgerHeldDuplicateTests` 193 bis
  196, `LedgerYnabMergeTests` 871 bis 872, `StructureGuardTests` 765 bis 778, 978 bis 983, 1118 bis 1125.
- Gegenproben (Lehre aus dem Review von ledger-p4n7c): Ablehnungen mit dem Satz als Literal prüfen; jeder Test „ohne
  Ziel“ bekommt werfende YNAB-Ports (Vorbild `LedgerAmountTests.fs` 589 bis 593); je Weg zusätzlich ein Adapter-Test
  über `*With` mit `Setting = None`, weil nur dort `bookingYnabAccess` fällt.
- Überschneidung: läuft parallel zu ledger-w3r9d (getrennte Stellen in `CommandHandlers.fs` und `Api.fs`; beide
  erweitern womöglich `apiWirings` in `StructureGuardTests.fs`). Mit ledger-h5d2n gemeinsam nur
  `LedgerHeldDuplicateTests.fs` 188 bis 211 und das README-Bullet **YNAB-Ziel** (nur diese Task ändert es).
- Aus dem Review-Lauf über ledger-p4n7c: Die vier Hinweise (Split ohne Fehlschlag, `clearTransfer`, Betrag eines
  Übertrags, Werkzeuge als Option) sind Kriterien von ledger-h5d2n.

## Outcome

Gebaut nach ADR 0112 Punkte 3 und 4 für den Fall ohne YNAB-Ziel; mit Ziel bleibt jeder Weg unverändert. `./verify.sh` endet mit `VERIFY: PASS` (dotnet 6653 grün, 17 opt-in übersprungen, node 465 grün, Build, Wächter). Lauf 2 war rot im Layout-Sweep (`kassenbuch-erfassen-kategorie @ 412: locator.waitFor: Timeout 20000ms`), während das Gate von ledger-w3r9d parallel lief; die Task ändert keinen Client-Code, `npm run test:scripts -- scripts/layout-invariants.test.mjs` einzeln war 35/35 grün, Lauf 3 des ganzen Gates PASS.

**Ports als Option (Muster ledger-p4n7c).**
- `src/Server/Ledger/CommandHandlers.fs`: `addCashExpenseWith` nimmt `push: (unit -> Async<YnabResult<string>>) option`; `None` schreibt `CashExpenseAdded` samt Folge-Ereignissen, kein Push, kein Spiegel-Auslöser, `Ok entryId`. `addCashExpense` (Bob) reicht `Some push` durch, `BotApi.fs` unverändert. `LedgerBookingTools.Push` und `FetchPayees` sind Option; `addLedgerBooking` lehnt ohne Ziel `BookAsTransfer` als ersten Schritt ab (`bookingTransferWithoutYnabReason`). `discardCapturedBooking` und `deleteEntry` nehmen `deleteInYnab … option`, `restoreDeletedEntry` `createInYnab … option`. Neue Sätze `bookingTransferWithoutYnabReason`, `discardTransferWithoutYnabReason`, `deleteTransferWithoutYnabReason`, `restoreTransferWithoutYnabReason`, Hilfen `hasTransferLine`, `touchesTransfer` (Ziel, Gegenbuchung, Übertragszeile im Split, Split-Gegenbuchungen). `replacementPendingText` steht jetzt vor `discardCapturedBooking` (nur verschoben, Wortlaut gleich).
- `src/Server/Ledger/QueryHandlers.fs`: `resolveCategoryRefWith` nimmt `fromYnab … option`; ohne Ziel `categoryUnknownWithoutYnabText` = „Die Kategorie gibt es nicht mehr.“ ohne Aufruf. Historie: `EntryDiscardedInBb` ohne Id „In BB verworfen (Rückgängig)“.
- `src/Server/Api.fs`: `addLedgerBookingWith`, `discardCapturedBookingWith`, `deleteEntryWith`, `restoreDeletedEntryWith` lesen `YnabTarget.readWith ports.Setting`; `bookingYnabAccess` und `bookingYnabMissingText` sind entfernt. `LedgerBookingPorts`, `EntryDeletionPorts`, `ledgerBookingPortsOn`, `liveLedgerBookingPorts`, `liveEntryDeletionPorts` und die vier Endpoint-Einzeiler sind unverändert.

**Ereignisse, Schema-Version 2** (`src/Server/Ledger/Events.fs`): `EntryDiscardedInBb.YnabTransactionId`, `EntryDeletedInBb.YnabTransactionId`, `EntryRestoredInBb.OldYnabTransactionId` und `NewYnabTransactionId` sind `string option`; `schemaVersion` 2; Decoder V1 (Text, gelesen als `Some`) und V2 (Feld Pflicht, `null` = `None`, Vorbild `EntryPayeeChangedInBb`). `src/Server/Ledger/Domain.fs`: `apply` von `EntryRestoredInBb` ohne neue Id setzt nur `DeletedInYnab = false`; `linksFrom` stiftet dann nichts, mit neuer Id stiftet es wie bisher, `ynabsuperseded` nur bei alter Id. `importIdMatchEvents` setzt `Some`.

**Verhalten ohne Ziel.** Verwerfen und Löschen schreiben `None`, Wiederherstellen `None`/`None` ohne `EntryRestoreSentToYnab`, ohne YNAB-Konto; kein Spiegel-Auslöser. Gesperrt bleiben abgeglichen, schon gelöscht, wartend, offener Ersatz (`replacementPendingText`), Verwerfen nur für in BB erfasste. Mit Ziel und Lösch-Ereignis ohne Id: `restoreDeletedEntry` schreibt `EntryRestoredInBb` ohne Ids, ohne POST.

**Vom Worker entschieden** (Task ließ es offen):
- Verwerfen ohne Ziel lehnt einen offenen Ersatz mit `replacementPendingText` ab (mit Ziel prüft Verwerfen das weiter nicht). Wiederherstellen ohne Ziel lehnt ein offenes Wiederherstellen (`PendingReplacement`) mit demselben Satz ab, statt nur in BB wiederherzustellen: der Spiegel fände die Ersatzbuchung sonst später und schriebe ein zweites `EntryRestoredInBb`. Mit Ziel sendet es wie bisher erneut.
- Löschen ohne Ziel schreibt auch bei halbem Split-Ersatz (`YnabDeletedTransactionId`) `None`, wie die Task es für „ohne Ziel“ verlangt.
- Die Sätze: „Ein Übertrag lässt sich ohne YNAB noch nicht erfassen.“, „Eine Buchung mit Übertrag lässt sich ohne YNAB noch nicht verwerfen.“ / „… löschen.“ / „… wiederherstellen.“ (je ein Satz für ganzen Übertrag und Übertragszeile im Split).
- Kommentar an `transferClearWithoutYnabReason` von „Den Weg baut ledger-t8k2h“ auf ledger-g6x1m korrigiert (h5d2n hält die Ablehnung fest, g6x1m hebt sie auf); ebenso im README-Bullet **YNAB-Ziel**.

**Tests** (24 neu, 2 mit neuem Sinn):
- `src/Tests/LedgerCashBookingTests.fs`: ohne Ziel aus BBs Liste; unbekannt ohne Ziel mit dem Satz als Literal, zählender YNAB-Port bleibt 0 (YNAB kennte die Kategorie).
- `src/Tests/LedgerBookingCaptureTests.fs`, Listen „Buchung erfassen ohne YNAB-Ziel“ und „Rückgängig ohne YNAB-Ziel“: Befehl ohne Ziel (nur `CashExpenseAdded`, Spiegel 0, `PushFailure = None`); Adapter mit `Setting` ohne Token/Budget und werfenden Ports `LoadYnabCategories`, `LoadYnabPayees`, `Push`, `Delete`, `TriggerMirror` (Kategorie nur in `ledger_categories` gelingt, unbekannte abgelehnt mit Literal, kein Ereignis); Adapter mit Ziel fragt den Rückfall genau einmal (zählender Port); `BookAsTransfer` im Befehl und im Adapter mit Literal, kein Ereignis; Verwerfen verknüpft und nicht verknüpft (`None`, gelöscht, Spiegel 0), Adapter mit werfenden Ports; Übertrag und Übertragszeile im Split mit Literal; abgeglichen, schon gelöscht, wartend, offener Ersatz mit den heutigen Sätzen.
- `src/Tests/LedgerEntryDeletionTests.fs`: Codec V2 rundreist je Ereignis mit `Some` und `None`, `schemaVersion` 2; V2 ohne Feld ist ein Fehler; JSON-Literale V1 aller drei lesen sich mit `Some`, V1 mit `null` ist ein Fehler; Replay eines alten V1-Logs gibt denselben Zustand und dieselben Verknüpfungen wie die direkt gebauten Ereignisse. Domäne: Restore ohne Id gleich Zustand vor dem Löschen (Gegenbuchung, Split-Gegenbuchung, Fehlschlag bleiben), `linksFrom` leer, Historie. Befehle ohne Ziel: Löschen und Wiederherstellen je verknüpft und nicht verknüpft (`None`, `None`/`None`, kein `EntryRestoreSentToYnab`, gleiche aktuelle YNAB-Id, kein `ynabsuperseded`, Spiegel 0); ganzer Übertrag beide Seiten (Quelle mit Ziel, Gegenseite nur über `TransferEntryId`) und Übertragszeile im Split bei Löschen und Wiederherstellen mit Literal; abgeglichen, schon gelöscht, nicht gelöscht, wartend, offener Ersatz bei Löschen und Wiederherstellen; mit Ziel und Lösch-Ereignis ohne Id kein POST (werfender `Create`).
- Neuer Sinn: Codec-Test „Rundreise“ prüft jetzt Version 2; `LedgerEntryDeletionTests` „ohne YNAB-Einrichtung: Fehler ohne Aufruf“ ist „ohne YNAB-Ziel: Löschen und Wiederherstellen gelingen ohne Aufruf“ (werfende `Delete`, `Create`, `TriggerMirror`).
- Mit Ziel: alle bestehenden Tests der vier Wege grün, geändert ist nur der Aufbau (`Some …` an den Ports, `Some "…"` in Payload-Literalen) in `LedgerBookingCaptureTests`, `LedgerEntryDeletionTests`, `LedgerHeldDuplicateTests`, `LedgerMirrorBatchTests`, `LedgerSplitWriteTests`, `LedgerYnabMergeTests`.

**Pflichtliste.** `grep -rn "bookingYnabMissingText\|bookingYnabAccess" src scripts`: kein Treffer (Exit 1). `RemotingEndpointNegativeTests` hat für `addLedgerBooking`, `discardCapturedBooking`, `deleteEntry`, `restoreDeletedEntry` weiter je eine Zeile mit ungültiger Eingabe (Betrag 0, leere Id), unverändert. Live-Anschlüsse in `apiWirings` (`src/Tests/StructureGuardTests.fs`) mit Gegenbeweis: die vier Endpoint-Einzeiler, `ledgerBookingPortsOn`, `liveLedgerBookingPorts`, `liveEntryDeletionPorts` wie bisher; geändert nur das Muster für den Payee-Rückfall auf `FetchPayees = ynab (fun token budget () -> ports.LoadYnabPayees token budget)`, samt Beispielquelle und Gegenbeweis „Erfassen ohne Payee-Rückfall“. Dass die `*With` das Ziel über `ports.Setting` lesen, belegen die Adapter-Tests mit und ohne Ziel.

**Gegenprobe von Hand.** In `deleteEntry` den Zweig `| None, _, _ -> return! record None` ersetzt durch die Verknüpfungsprüfung (`| None, _, None -> return Error entryDeleteNotLinkedText` und `| None, _, Some id -> return! record (Some id)`). Ganzer Lauf: genau vier rot, alle „ohne YNAB-Ziel“: „Löschen und Wiederherstellen schreiben nur in BB (verknüpft)“, „(nicht verknüpft)“, Adapter „ohne YNAB-Ziel: Löschen und Wiederherstellen gelingen ohne Aufruf“, „mit YNAB-Ziel stellt BB eine ohne YNAB gelöschte Buchung nur in BB wieder her, ohne POST“ (errored: werfender POST). Zurückgesetzt, danach 6653 grün. Kein Satz „kein Überlebender“ über andere Mutanten.

**README.** `npm run check:readme-delta -- --bc ledger --delta <datei>`: Exit 0, ohne `--keep`. Ersetzt: **Buchung erfassen (Neue Buchung)**, **Erfasste Buchung verwerfen (Rückgängig)**, **Buchung löschen (im Detail)**, **YNAB-Ziel**. „Ganz nachlesen“: BuchungÜbernehmen passt; SplitSetzen passt; ÜbertragSetzen passt (`TransferWriteTools.FetchPayees` unverändert); BuchungErfassen nachgezogen (von Hand, unten); BuchungLöschen nachgezogen (von Hand, unten); WartendeÜbernehmen passt (`entryPushWith` unverändert).

**Von Hand nachzuziehen (README ledger, Bullets ohne fetten Kopf, per replace nicht erreichbar).** Jeweils den ganzen Bullet ersetzen:

Unter `## Key events`, Bullet `*EntryDiscardedInBb*`:
- *EntryDiscardedInBb* (ledger-at63w): eine in BB erfasste Buchung wurde mit "Rückgängig" verworfen, mit YNAB-Ziel nachdem YNAB sie gelöscht hat (Payload `YnabTransactionId`, Actor `UserInBb`; seit ledger-t8k2h Version 2: `None`, wenn ohne YNAB-Ziel verworfen, Version 1 liest sich als `Some`). `apply` setzt `DeletedInYnab`; eine spätere Lösch-Beobachtung des Spiegels ändert nichts mehr. Historie: "In BB verworfen (Rückgängig), in YNAB gelöscht", ohne YNAB-Id "In BB verworfen (Rückgängig)".

Unter `## Key events`, Bullet `*EntryDeletedInBb* / *EntryRestoredInBb*`:
- *EntryDeletedInBb* / *EntryRestoredInBb* (ledger-z6sya, ADR 0092): Roman hat eine Buchung im Detail gelöscht, mit YNAB-Ziel nachdem YNAB sie gelöscht hat (Payload: die gelöschte `YnabTransactionId` und der Stand vor dem Löschen: `Date`, `Amount`, `Payee`, `Memo`, `Category`, `Splits`, `TransferAccountId`, `FlagColor`, `Cleared`, `Approved`, `ImportId`), bzw. das Löschen mit "Rückgängig" aufgehoben, mit YNAB-Ziel nachdem YNAB sie neu angelegt hat (Payload `OldYnabTransactionId`, `NewYnabTransactionId`, `NewImportId`). Beide seit ledger-t8k2h Version 2: die YNAB-Ids sind `None`, wenn ohne YNAB-Ziel gelöscht oder wiederhergestellt wurde, Version 1 liest sich als `Some`. Actor `UserInBb`. `apply`: Löschen setzt `DeletedInYnab`, eine spätere Lösch-Beobachtung des Spiegels ändert nichts mehr; Wiederherstellen mit neuer Id setzt es zurück und leert Gegenbuchung, Split-Übertrags-Zuordnung und Fehlschläge (der Spiegel verknüpft die neuen), ohne neue Id setzt es nur `DeletedInYnab` zurück. `linksFrom` von `EntryRestoredInBb` stiftet die neue YNAB-Id, die alte als `ynabsuperseded` und die neue `import_id`; ohne neue Id nichts, die alte Verknüpfung bleibt die aktuelle. Historie: "In BB gelöscht", "In BB wiederhergestellt".

Unter `## Key commands`, Bullet `*BuchungErfassen*`:
- *BuchungErfassen*: `Ledger.CommandHandlers.addLedgerBooking` (ledger-at63w), API `addLedgerBooking` über `Server.Api.addLedgerBookingWith` (Ports `LedgerBookingPorts`, live `liveLedgerBookingPorts`; Prüfung `Validation.validateLedgerBooking`; YNAB-Ziel über `YnabTarget.readWith`, ledger-t8k2h), Werkzeuge `LedgerBookingTools` (Kassenbuch-Konten, Import-Konto, Übertrags-Ziele `TransferAccounts` aus `ledger_accounts` über `loadTransferAccounts` ohne YNAB-Aufruf (ledger-a7k4t), `FetchPayees` für ein offenes Ziel ohne gespeicherte Payee, Kategorie-Auflösung, Einzel-Post `YnabClient.createTransactionFor`; ohne YNAB-Ziel sind `FetchPayees` und `Push` `None` und die Kategorie-Auflösung fragt YNAB nicht). Lesen: `getLedgerBookingDefaults` (`QueryHandlers.getLedgerBookingDefaultsWith`) und `getBookingCategoryForPayee` (`getBookingCategoryForPayeeWith`).

Unter `## Key commands`, Bullet `*ErfassteBuchungVerwerfen*`:
- *ErfassteBuchungVerwerfen*: `Ledger.CommandHandlers.discardCapturedBooking` (ledger-at63w), API `discardCapturedBooking` über `Server.Api.discardCapturedBookingWith`: mit YNAB-Ziel unter der Schreib-Sperre das YNAB-DELETE (`YnabClient.deleteTransaction`), danach `EntryDiscardedInBb`; Ablehnung ohne Aufruf und ohne Ereignis, als erster Zweig für eine wartende Buchung (`possibleDuplicateLockedText`, ledger-vfr4h), sonst für eine nicht in BB erfasste, nicht verknüpfte, gelöschte oder abgeglichene Buchung. Nach Erfolg stößt der Befehl den Spiegel an. Ohne YNAB-Ziel (`deleteInYnab = None`, ledger-t8k2h) ohne Verknüpfungszwang, ohne Aufruf und ohne Spiegel `EntryDiscardedInBb` mit `None`; zusätzlich abgelehnt werden ein offener Ersatz (`replacementPendingText`) und eine Buchung mit Übertrag (`discardTransferWithoutYnabReason`, bis ledger-g6x1m).

Unter `## Key commands`, Bullet `*BuchungLöschen* / *GelöschteBuchungWiederherstellen*`:
- *BuchungLöschen* / *GelöschteBuchungWiederherstellen*: `Ledger.CommandHandlers.deleteEntry` und `restoreDeletedEntry` (ledger-z6sya, ADR 0092), API `deleteEntry` und `restoreDeletedEntry` über `Server.Api.deleteEntryWith` und `restoreDeletedEntryWith` (Ports `EntryDeletionPorts`, live `YnabClient.deleteTransaction` und `YnabClient.createReplacement`; YNAB-Ziel über `YnabTarget.readWith`, ledger-t8k2h). Löschen: mit YNAB-Ziel unter der Schreib-Sperre das YNAB-DELETE, danach `EntryDeletedInBb`; Ablehnung ohne Aufruf und ohne Ereignis für abgeglichene, schon gelöschte und nicht verknüpfte Buchungen. Wiederherstellen: mit YNAB-Ziel unter der Schreib-Sperre der POST aus dem letzten noch offenen `EntryDeletedInBb` (`restoreRequestOf`), danach `EntryRestoredInBb`; trägt das Lösch-Ereignis keine YNAB-Id, nur `EntryRestoredInBb` ohne POST; Ablehnung ohne Aufruf, als erster Zweig für eine wartende Buchung (`possibleDuplicateLockedText`, ledger-vfr4h), sonst wenn die Buchung nicht in BB gelöscht ist. Nach Erfolg stoßen beide den Spiegel an. Ohne YNAB-Ziel (Port `None`) ohne Verknüpfungszwang, ohne Aufruf und ohne Spiegel: `EntryDeletedInBb` mit `None`, `EntryRestoredInBb` mit `None`/`None`; zusätzlich abgelehnt werden eine Buchung mit Übertrag (`deleteTransferWithoutYnabReason`, `restoreTransferWithoutYnabReason`, bis ledger-g6x1m) und beim Wiederherstellen ein offener Ersatz (`replacementPendingText`).

Unter `## Ereignisse`, Bullet `` `EntryDiscardedInBb` `` (vier Zeilen):
- `EntryDiscardedInBb`: eine in BB erfasste Buchung wurde mit "Rückgängig" verworfen, mit YNAB-Ziel nachdem YNAB sie gelöscht hat (ledger-at63w, ADR
  0091). Payload `YnabTransactionId` (die gelöschte YNAB-Id, `null` ohne YNAB-Ziel). Schema-Version 2 (ledger-t8k2h; Version 1 mit
  Text liest sich als `Some`), Actor `UserInBb`. `apply` setzt `DeletedInYnab`; eine spätere Lösch-Beobachtung des Spiegels erzeugt kein
  Ereignis mehr. Historien-Satz: "In BB verworfen (Rückgängig), in YNAB gelöscht", ohne YNAB-Id "In BB verworfen (Rückgängig)".

Unter `## Ereignisse`, Bullet `` `EntryDeletedInBb` / `EntryRestoredInBb` `` (drei Zeilen):
- `EntryDeletedInBb` / `EntryRestoredInBb`: Buchung im Detail gelöscht, mit YNAB-Ziel nachdem YNAB sie gelöscht hat, bzw. mit "Rückgängig"
  wiederhergestellt, mit YNAB-Ziel nachdem YNAB sie neu angelegt hat (ledger-z6sya, ADR 0092). Payload wie unter Key events. Schema-Version 2
  (ledger-t8k2h: YNAB-Ids `null` ohne YNAB; Version 1 liest sich als `Some`), Actor `UserInBb`. Historien-Sätze: "In BB gelöscht", "In BB wiederhergestellt".

**ADR-Nachträge** (vom Conductor anzuhängen, kein neuer ADR):

An `0091-erfasste-buchung-verwerfen-ynab-zuerst.md`:

## Nachtrag 2026-12-07 (ledger-t8k2h)
Ohne YNAB-Ziel (ADR 0112 Punkte 3 und 4) gilt „YNAB zuerst“ nicht: „Rückgängig“ nach dem Erfassen schreibt `EntryDiscardedInBb` ohne YNAB-Id (Schema-Version 2, `YnabTransactionId = None`), ohne DELETE, ohne Verknüpfungszwang und ohne Spiegel-Auslöser. Gesperrt bleiben abgeglichen, gelöscht, wartend und „nur in BB erfasst“, dazu ein offener Ersatz und jede Buchung mit Übertrag, ganz oder als Zeile einer Aufteilung („Eine Buchung mit Übertrag lässt sich ohne YNAB noch nicht verwerfen.“, bis ledger-g6x1m die Gegenbuchung in BB nachführt). Mit YNAB-Ziel bleibt alles wie oben. Rückweg: YNAB erfährt vom Verwerfen ohne Ziel nichts. Schaltet Roman zurück, steht eine so verworfene, verknüpfte Buchung in YNAB weiter, in BB bleibt sie gelöscht (der Spiegel hebt ein Löschen nicht auf), und die Salden weichen ab, bis Roman sie in YNAB löscht. In der Produktion hat der Fall ohne YNAB-Ziel bis Etappe 4 Punkt 7 (Schalter „ohne YNAB“) keinen Aufrufer.

An `0092-buchung-loeschen-und-betrag-aendern-in-bb.md`:

## Nachtrag 2026-12-07 (ledger-t8k2h)
Ohne YNAB-Ziel (ADR 0112 Punkte 3 und 4) laufen Löschen und Wiederherstellen allein in BB: `EntryDeletedInBb` mit `YnabTransactionId = None`, `EntryRestoredInBb` mit `OldYnabTransactionId = None` und `NewYnabTransactionId = None` (beide Schema-Version 2, Version 1 liest sich als `Some`), ohne DELETE, ohne POST, ohne `EntryRestoreSentToYnab`, ohne Verknüpfungszwang und ohne Spiegel-Auslöser. Ein Wiederherstellen ohne neue Id setzt nur `DeletedInYnab` zurück; Gegenbuchung, Split-Gegenbuchungen und Fehlschläge bleiben, die bisherige `ynab`-Verknüpfung bleibt die aktuelle. Gesperrt bleiben abgeglichen, schon gelöscht, wartend und offener Ersatz (ohne Ziel auch beim Wiederherstellen), dazu jede Buchung mit Übertrag, ganz oder als Zeile einer Aufteilung, beim Wiederherstellen auch nach dem Ziel im Lösch-Ereignis („Eine Buchung mit Übertrag lässt sich ohne YNAB noch nicht löschen.“, „Eine Buchung mit Übertrag lässt sich ohne YNAB noch nicht wiederherstellen.“, bis ledger-g6x1m). Mit YNAB-Ziel bleibt Punkt 1 und 2 unverändert, mit einer Ergänzung: trägt das Lösch-Ereignis keine YNAB-Id, stellt BB nur in BB wieder her, ohne POST, denn YNAB hat die Buchung nie gelöscht. Rückweg: YNAB erfährt vom Löschen und Wiederherstellen ohne Ziel nichts. Schaltet Roman zurück, steht eine so gelöschte, verknüpfte Buchung in YNAB weiter, in BB bleibt sie gelöscht, und die Salden weichen ab, bis Roman sie in YNAB löscht; eine ohne Ziel wiederhergestellte Buchung, die YNAB schon gelöscht hatte, fehlt in YNAB. In der Produktion hat der Fall ohne YNAB-Ziel bis Etappe 4 Punkt 7 keinen Aufrufer.

**Für die Prüfliste.** Keine sichtbare Änderung, solange Token und Budget eingerichtet sind. Einziger Unterschied mit Ziel: Neue Buchung, Verwerfen, Löschen und Wiederherstellen werten ein Token oder Budget nur aus Leerzeichen jetzt als kein Ziel (vorher Push mit Fehlschlag). Entscheidungen nach (b): die zwei Punkte unter „Vom Worker entschieden“ zum offenen Ersatz.

**Kann-Zeilen (ledger):**
- `addLedgerBooking` hat einen Zweig `FetchPayees = None` bei `BookAsTransfer`, der wegen der Ablehnung davor nicht erreichbar ist; ein Typ, der `Push` und `FetchPayees` zusammen als ein optionales YNAB-Werkzeug führt, machte ihn überflüssig (passt zu ledger-h5d2n, „Werkzeuge als Option“).
- `LedgerBookingCaptureTests` und `LedgerEntryDeletionTests` haben je einen eigenen Satz Helfer „ohne Ziel“ (`portsWithoutTarget`, `deleteWithoutTarget`); bei weiteren Wegen ohne Ziel lohnt ein gemeinsamer Test-Helfer.
