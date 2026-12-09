---
id: ledger-s2f8v
title: "Übertragszeilen in einem Split bekommen ohne YNAB-Ziel je eine Gegenbuchung in BB und werden bei einer Änderung, beim Löschen und Wiederherstellen des Splits nachgezogen"
status: backlog
type: feature
context: ledger
created: 2026-12-06
completed:
depends_on: [ledger-n2c7d, ledger-w4r8t]
blocks: []
tags: [etappe-4, ohne-ynab, uebertrag, gegenbuchung, split, server]
related_adrs: ["0112", "0113", "0016"]
related_research: [ledger-gegenbuchung-in-bb-taktisches-modell-2026-12-07]
prior_art: [ledger-n2c7d, ledger-w4r8t, ledger-g6x1m]
---

## Why
Etappe 4 Punkt 4 (ADR 0112 Punkt 6, Roman 2026-12-06: jetzt mitbauen). Geht ein Teil einer aufgeteilten Buchung auf
ein anderes Konto, legt heute YNAB je Übertragszeile eine Gegenbuchung an. Ohne YNAB fehlen sie. Romans Fall im Alltag:
Einkauf mit Bargeld (Kartenzahlung im Giro, eine Zeile mit Kategorie, eine Zeile als Übertrag nach Bar).

## What
- Nur ohne YNAB-Ziel (`tools = None`, Roman 2026-12-08). Mit Ziel bleibt der heutige Weg: `pushSplitState`, YNAB legt die
  Gegenbuchung an, der Spiegel verknüpft sie (`linkSplitTransferCounterparts`).
- Beim Speichern eines Splits (`changeSplits`, `setEntrySplits`, `setEntrySplitsWithAmount`) legt BB je Übertragszeile
  eine Gegenbuchung im Zielkonto an und zieht sie bei jeder Änderung nach. Wiederverwendet werden die Ereignisse aus
  ledger-g6x1m, ledger-n2c7d und ledger-w4r8t: `TransferCounterpartAddedInBb`, `TransferCounterpartMovedInBb`,
  `TransferCounterpartRemovedInBb`, `TransferCounterpartRestoredInBb`, `EntryAmountChangedInBb`, `EntryMemoChangedInBb`.
  Keine neue Ereignisart an der Gegenbuchung.
- Eine Split-Zeile hat keine Id (`TransactionSplit` in `src/Shared/Domain.fs`: `Target`, `Amount`, `Memo`), und sie
  bekommt keine (Vertrag mit dem Client, gespeicherte Ereignisse). Zuordnung Zeile zu Gegenbuchung über Zielkonto und
  Betrag: zuerst je Konto bei gleichem Betrag paaren, dann in Reihenfolge; der Rest ist Zielwechsel, Wegnehmen oder Anlegen.
- Die Verknüpfung hält die Split-Buchung in `SplitTransferCounterparts` (vorhandenes Feld), gesetzt von
  `EntryRecategorized` Version 2 mit `SplitTransferCounterparts: Map<string, EntryId> option`. Neue Schlüssel beginnen mit
  `bb:` (keine Kollision mit YNABs Subtransaction-Ids). Die Gegenbuchung zeigt per `TransferEntryId` auf die Buchung, wie
  auf dem Spiegelweg.
- Planung rein in `src/Server/Ledger/Domain.fs` (etwa `splitCounterpartEvents`), Ids und Zeit als Parameter.
- Löschen an der Gegenbuchung einer Zeile nimmt nach F3 (ADR 0113) die ganze Split-Buchung samt aller Gegenbuchungen mit
  (Roman, 2026-12-09), auch wenn die Split-Buchung ein Bankimport ist. Ziel wechseln, Aufheben und Betrag an der
  Gegenbuchung einer Zeile lehnen ab; das ändert man über die Aufteilung der Ursprungsbuchung.
- Memo der Gegenbuchung: das Memo der Zeile, hat die Zeile keins, das der Buchung (Roman, 2026-12-09).
- Alte Splits, deren Gegenbuchung BB nicht kennt, lehnen ab. Den Altbestand verknüpft ledger-v7c6q (Altbestand der
  Split-Gegenbuchungen verknüpfen), solange der Spiegel läuft.

## Acceptance criteria
Alle Fälle ohne YNAB-Ziel, sofern nicht anders genannt. Tests in einer neuen Liste
`src/Tests/LedgerSplitTransferWithoutYnabTests.fs` nach dem Muster von `LedgerTransferPairWithoutYnabTests.fs`. Jeder Fall
prüft: kein Spiegel-Auslöser, keine Fehlschlag- und keine Sende-Ereignisse, Salden aller beteiligten Konten.

**Anlegen und Nachziehen**
- [ ] GIVEN Kartenzahlung im Giro, Split mit einer Kategoriezeile und einer Übertragszeile nach Bar, WHEN der Split
      gespeichert wird, THEN steht im Barkonto genau eine `TransferCounterpartAddedInBb` mit `PartnerEntryId` =
      Kartenzahlung, Betrag = minus Zeilenbetrag, Datum der Buchung, Payee „Transfer : <Girokonto>“, und
      `SplitTransferCounterparts` der Kartenzahlung enthält genau diese Id unter einem Schlüssel mit Präfix `bb:`.
- [ ] GIVEN ein Split mit zwei Übertragszeilen auf zwei Konten und einer Kategoriezeile, THEN je Zielkonto genau eine
      Gegenbuchung mit dem Gegenbetrag ihrer Zeile.
- [ ] GIVEN zwei Übertragszeilen auf dasselbe Konto, THEN zwei Gegenbuchungen in diesem Konto. Erneutes Speichern ohne
      Änderung schreibt kein Ereignis an einer Gegenbuchung.
- [ ] WHEN der Betrag einer Übertragszeile geändert wird, THEN `EntryAmountChangedInBb` an derselben Gegenbuchung (gleiche
      Id) mit minus neuem Zeilenbetrag.
- [ ] WHEN das Ziel einer Zeile wechselt, THEN `TransferCounterpartMovedInBb` an derselben Gegenbuchung ins neue Konto,
      bei geändertem Betrag zusätzlich `EntryAmountChangedInBb`. Ein unbekanntes oder geschlossenes Ziel und das eigene
      Konto lehnt `Validation.checkTransferTargetInLedger` mit den bekannten Sätzen ab, ohne Ereignis.
- [ ] WHEN eine Übertragszeile entfernt oder zur Kategoriezeile wird, THEN `TransferCounterpartRemovedInBb` (Grund
      `TransferCleared`) an ihrer Gegenbuchung, ihr Schlüssel fehlt danach in der Map. Eine Kategoriezeile, die zur
      Übertragszeile wird, verhält sich wie eine neue Zeile.
- [ ] WHEN der Split aufgelöst wird (`NewSplits = []`), THEN sind alle Gegenbuchungen weggenommen und die Map ist leer.
- [ ] WHEN `setEntrySplitsWithAmount` Gesamtbetrag und Zeilen ändert, THEN folgen die Gegenbuchungen Zeile für Zeile im
      selben Anhängen.
- [ ] Memo: Die Gegenbuchung trägt das Memo der Zeile, ohne Zeilen-Memo das der Buchung. Ändert sich das Zeilen-Memo beim
      Speichern, oder das Memo der Buchung bei einer Zeile ohne Memo, folgt `EntryMemoChangedInBb` an der Gegenbuchung.
- [ ] Invariante nach jedem Fall: die lebenden Gegenbuchungen der Buchung und ihre Übertragszeilen stimmen als
      Mehrfachmenge (Konto, minus Betrag) überein, keine verwaiste. Geprüft über eine Hilfsfunktion im Test, die den
      Zustand liest und kein Wissen aus dem Handler nutzt.
- [ ] Die Planung ist eine reine Funktion in `Domain.fs` mit eigenen Unit-Tests. Die Ablehnung
      `splitTransferWithoutYnabReason` in `changeSplits` ist entfernt.

**Ereignis und Codec**
- [ ] `EntryRecategorized` Version 2 trägt `SplitTransferCounterparts` als Option. Bei `Some` ersetzt `apply` die Map, bei
      `None` und in Version 1 bleibt sie stehen. Rundlauf-Test: v2 mit `Some` und `None` kommen unverändert zurück, ein
      v1-Ereignis liest sich als `None`.
- [ ] Mit YNAB-Ziel und in `setEntryCategory` oder `setEntryCategoryBatch` schreibt BB immer `None`.
- [ ] In `src/Shared/` kommt kein Feld dazu; die Fixtures in `scripts/*.test.mjs` bleiben unberührt.

**Löschen, Verwerfen, Wiederherstellen**
- [ ] WHEN `deleteEntry` an der Split-Buchung, THEN `EntryDeletedInBb` und je lebender Gegenbuchung
      `TransferCounterpartRemovedInBb` (`PartnerDeleted`), in einem Anhängen. `discardCapturedBooking` ebenso mit
      `PartnerDiscarded`.
- [ ] WHEN `deleteEntry` an der Gegenbuchung einer Zeile, THEN wird die Split-Buchung gelöscht und mit ihr jede ihrer
      Gegenbuchungen, in einem Anhängen (F3), auch wenn die Split-Buchung ein Bankimport ist.
- [ ] WHEN `restoreDeletedEntry` an der gelöschten Split-Buchung oder an einer ihrer mit weggenommenen Gegenbuchungen,
      THEN `EntryRestoredInBb` ohne YNAB-Ids an der Split-Buchung und je weggenommener Gegenbuchung
      `TransferCounterpartRestoredInBb`. Zustand und Verknüpfungen aller Seiten gleichen dem vor dem Löschen (Vergleich
      des ganzen Zustands). Die Ablehnung über `hasTransferLine deleted.Splits` in `restoreTransferWithoutYnab` ist entfernt.
- [ ] Ist eine beteiligte Gegenbuchung zurückgehalten, zusammengelegt oder hat einen offenen Ersatz, lehnt Wiederherstellen
      mit dem jeweiligen festen Satz ab (`possibleDuplicateLockedText`, `entryRestoreMergedText`,
      `replacementPendingWithoutYnabReason`), ohne Ereignis; alle Seiten bleiben gelöscht.

**An der Gegenbuchung einer Zeile**
- [ ] `setTransferWithoutYnab` und `clearTransferWithoutYnab` lehnen an ihr mit einem neuen festen Satz ab, ohne Ereignis:
      „Diese Gegenbuchung gehört zu einer Aufteilung. Ziel und Betrag ändern sich über die Aufteilung der
      Ursprungsbuchung.“ Der Betrag lehnt weiter mit `amountSplitCounterpartReason` ab. Memo, Prüfvermerk und Flag gehen.

**Sperren**
- [ ] Müsste eine Split-Änderung eine Gegenbuchung wegnehmen, verschieben oder im Betrag ändern, die zurückgehalten,
      zusammengelegt oder mit offenem Ersatz ist, lehnt `changeSplits` mit dem Satz ab, der für die Buchung selbst gilt.
      Kein Ereignis an der Buchung und an keiner Gegenbuchung. Eine abgeglichene Gegenbuchung verhält sich wie die
      abgeglichene andere Seite beim einfachen Übertrag ohne Ziel (Kann-Zeile in ledger-k4n2s, Punkt 5).

**Alt-Splits**
- [ ] GIVEN ein Split, dessen Gegenbuchung der Spiegel verknüpft hat (Map aus
      `EntrySplitTransferCounterpartObservedInYnab`), THEN folgt sie wie eine neue; ihr Schlüssel (Subtransaction-Id) bleibt.
- [ ] GIVEN ein Split mit mehr Übertragszeilen als bekannten lebenden Gegenbuchungen, THEN lehnen Split ändern, Löschen,
      Verwerfen und Wiederherstellen ohne Ereignis ab: „BB kennt die Gegenbuchung dieser Übertragszeile nicht.“
- [ ] Mit YNAB-Ziel ändert sich nichts. `pushSplitState`, `linkSplitTransferCounterparts` und die Tests mit Ziel in
      `LedgerSplitWriteTests` bleiben im Verhalten gleich (nur im Aufbau geändert).

**Abschluss**
- [ ] `splitTransferWithoutYnabReason` und die Sätze „… lässt sich ohne YNAB noch nicht löschen/verwerfen/wiederherstellen.“
      sind samt Doc-Kommentaren entfernt, soweit kein Aufrufer bleibt. Tests, die sie erwarten (`LedgerSplitWriteTests`,
      `LedgerEntryDeletionTests`, `LedgerBookingCaptureTests`, `LedgerTransferPairWithoutYnabTests`), sind als gewollte
      Verhaltensänderung umgestellt.
- [ ] README ledger ist nachgezogen, auch der veraltete Satz „die Gegenbuchung selbst trägt keine Rückreferenz“ (um
      Zeile 218). Jeder Satz sagt, dass der Weg ohne Ziel bis Etappe 4 Punkt 7 keinen Aufrufer in der Produktion hat.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- 2026-12-09, verfeinert (Orchestrator mit tactical-modeler, Daten aus der Dev-Datenbank bis 2026-11-08, nur Summen):
  426 Splits, 198 mit Übertragszeile (207 Zeilen), 9 mit zwei Übertragszeilen, alle auf dasselbe Konto; kein Split mit
  zwei verschiedenen Zielkonten; 7 nur aus Übertragszeilen; nur 2 Zielkonten. Keiner dieser Splits wurde im Log (ab
  2026-09) geändert oder gelöscht. Bei 1 von 198 kennt BB die Gegenbuchung, daher ledger-v7c6q.
- Roman, 2026-12-09: Altbestand einmal verknüpfen (ledger-v7c6q); Löschen an der Gegenbuchung einer Zeile nimmt alles mit
  (F3); Memo der Zeile, sonst der Buchung; alles in einer Task.
- Vom Conductor beim Verfeinern festgelegt: Ziel wechseln und Aufheben an der Gegenbuchung einer Zeile lehnen ab (Roman
  hat nur Löschen nach F3 gewählt; ein Zielwechsel dort hieße, die Zeile des Splits von der anderen Seite aus umzubauen);
  Wiederherstellen an einer Gegenbuchung holt die ganze Gruppe zurück, wie beim einfachen Übertrag.
- Kein Befehl ändert das Datum einer Buchung, dieser Fall entfällt. `changeSplits` ist ohne Ziel der einzige Schreibweg für
  Split-Zeilen: `setEntryCategory` und `setEntryTransfer` überspringen Splits (`SkipSplit`), `RulesEngine` erzeugt keine
  Übertragszeilen.
- `EntrySplitTransferCounterpartObservedInYnab` wird nicht wiederverwendet (YNAB-Pflichtfelder, Actor `YnabMirror`).
- Nicht als Quelle nehmen: `ledger_entry_split_transfers` hat den Primärschlüssel `(entry_id, transfer_account_id)`, zwei
  Zeilen auf dasselbe Konto ergeben dort eine.
- Code: `CommandHandlers.fs` `changeSplits` (um 4200), `removalRefusalWithoutYnab` (2810), `setTransferWithoutYnab`
  (2833), `clearTransferWithoutYnab` (3305), `deleteEntry` (4534), `restoreTransferWithoutYnab` (4606),
  `transferAmountWithoutYnab` (5400), `linkSplitTransferCounterparts` (606); `Domain.fs` `transferPairEvents` (1248),
  `SplitTransferCounterparts` (262); `Events.fs` Codec `EntryRecategorized` (865).
- Prüfliste: der erste echte Einkauf mit Bargeld nach dem Schalter.
