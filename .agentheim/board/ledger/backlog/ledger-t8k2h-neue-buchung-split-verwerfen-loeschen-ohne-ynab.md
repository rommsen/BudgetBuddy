---
id: ledger-t8k2h
title: "Neue Buchung, Verwerfen, Löschen und Wiederherstellen laufen ohne YNAB-Ziel allein in BB"
status: backlog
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
