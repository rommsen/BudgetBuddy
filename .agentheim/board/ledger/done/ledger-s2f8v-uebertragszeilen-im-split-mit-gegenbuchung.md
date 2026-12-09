---
id: ledger-s2f8v
title: "Übertragszeilen in einem Split bekommen ohne YNAB-Ziel je eine Gegenbuchung in BB und werden bei einer Änderung, beim Löschen und Wiederherstellen des Splits nachgezogen"
status: done
type: feature
context: ledger
created: 2026-12-06
completed: 2026-12-09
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

## Verifier note (iteration 1)
REASONS:
- One README hand edit violates the acceptance criterion "Jeder Satz sagt, dass der Weg ohne Ziel bis Etappe 4 Punkt 7 keinen Aufrufer in der Produktion hat": OUTCOME, `## Ubiquitous language`, **Übertrag (Paar)**, NEU "die Gegenbuchung einer Split-Zeile gehört nicht dazu, sie folgt ohne YNAB-Ziel der Aufteilung (**Übertragszeile im Split ohne YNAB-Ziel**, ledger-s2f8v)." describes no-target behaviour as live; the target bullet (README line 325) carries no "ohne Aufrufer"/"Etappe 4 Punkt 7".
- Everything else passed: `./verify.sh` VERIFY: PASS (dotnet 6775, node 370), check:readme-delta Exit 0, all ALT/NEU pairs apply exactly once, scope only src/Server/Ledger and src/Tests, with-target paths untouched, codec v1/v2 tested, worker decisions consistent with task and ADR 0113.
SUGGESTED_FIX: Add the no-caller note to that NEU sentence, e.g. "…, sie folgt ohne YNAB-Ziel der Aufteilung (**Übertragszeile im Split ohne YNAB-Ziel**, ledger-s2f8v, ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7)." No code change; the VERIFY: PASS of wip commit 2b1a6332 carries over (CLAUDE.md exception) once `git diff --quiet 2b1a6332 HEAD` and `npm run check:readme-delta` end with Exit 0.
ITERATION_HINT: likely-fixable

## Outcome

Ohne YNAB-Ziel legt BB je Übertragszeile einer Aufteilung eine Gegenbuchung im Kassenbuch-Konto des Zeilenziels an und zieht sie beim Speichern der Aufteilung (`setEntrySplits`, `setEntrySplitsWithAmount`), beim Memo der Buchung, beim Löschen, Verwerfen und Wiederherstellen im selben Anhängen nach, ohne YNAB-Aufruf, ohne Fehlschlag, ohne Spiegel. Wiederverwendet sind nur die vorhandenen Ereignisse (`TransferCounterpartAddedInBb`, `TransferCounterpartMovedInBb`, `TransferCounterpartRemovedInBb`, `TransferCounterpartRestoredInBb`, `EntryAmountChangedInBb`, `EntryMemoChangedInBb`); neu ist nur Version 2 von `EntryRecategorized` mit `SplitTransferCounterparts: Map<string, EntryId> option`. Kein Feld in `src/Shared/`, keine Fixture in `scripts/*.test.mjs` geändert, nichts am Client, keine sichtbare UI-Änderung (der Weg ohne Ziel hat bis Etappe 4 Punkt 7 keinen Aufrufer in der Produktion). Mit YNAB-Ziel ist kein Zweig umgebaut: `pushSplitState` und `linkSplitTransferCounterparts` sind unberührt, `EntryRecategorized` trägt dort `None`.

Dateien:
- `src/Server/Ledger/Domain.fs`: reine Planung `splitCounterpartEvents` (Zuordnung über Zielkonto und Betrag: erst je Konto bei gleichem Betrag, dann je Konto in Reihenfolge, dann der Rest in Reihenfolge als Zielwechsel; übrige Zeilen legen mit Ids aus `newIds` an, übrige Gegenbuchungen fallen mit `TransferCleared` weg; Konto, Betrag und Memo folgen nur bei Abweichung), `splitGroupEvents` (Wegnehmen und Zurückholen aller Gegenbuchungen), `bbSplitCounterpartKey` (`bb:<Id>`), `splitTransferLines`, `splitCounterpartMemo` (Memo der Zeile, sonst der Buchung), Typen `SplitLineTarget` und `SplitCounterpartPlan`. `apply` für `EntryRecategorized`: `Some` ersetzt `SplitTransferCounterparts`, `None` lässt sie stehen.
- `src/Server/Ledger/Events.fs`: Feld `SplitTransferCounterparts` im Payload, Codec Version 2 (`splitTransferCounterparts` als Liste `{ key, counterpartEntryId }`, `null` heißt `None`), `decodeRecategorizedV1` liest Version 1 als `None`, `schemaVersion` 2.
- `src/Server/Ledger/CommandHandlers.fs`: `planSplitCounterpartsWithoutYnab` in `changeSplits` (ohne Werkzeuge; die alte Ablehnung `splitTransferWithoutYnabReason` ist entfernt), Gruppe `SplitGroup` mit `loadSplitGroup` (an der aufgeteilten Buchung oder an der Gegenbuchung einer Zeile, Gegenbuchungen per `loadEntries` in einer Abfrage), `liveSplitCounterparts`, `groupMemberLockReason`, `groupRemovalRefusal`, `groupRemovalEvents` (Löschen in `deleteEntry`, Verwerfen in `discardCapturedBooking`), `restoreSplitGroupWithoutYnab` (aus `restoreTransferWithoutYnab` und, für die mit weggenommene Gegenbuchung ohne eigenes Löschen, aus `restoreDeletedEntry`), `splitCounterpartMemoEvents` in `setEntryMemo` (nur ohne Ziel). Neue Sätze `splitCounterpartUnknownReason` („BB kennt die Gegenbuchung dieser Übertragszeile nicht.“) und `splitCounterpartTransferReason` („Diese Gegenbuchung gehört zu einer Aufteilung. Ziel und Betrag ändern sich über die Aufteilung der Ursprungsbuchung.“). Entfernt samt Doc-Kommentaren: `splitTransferWithoutYnabReason`, `discardTransferWithoutYnabReason`, `deleteTransferWithoutYnabReason`, `restoreTransferWithoutYnabReason`. `entryDeleteDeletedText` und `entryRestoreMergedText` stehen jetzt weiter oben in der Datei (unverändert im Wortlaut).
- Tests: neu `src/Tests/LedgerSplitTransferWithoutYnabTests.fs` (25 Fälle: 20 Befehls-Fälle gegen In-Memory-SQLite nach dem Muster von `LedgerTransferPairWithoutYnabTests`, 3 reine Planungs-Fälle, 2 Codec- und `apply`-Fälle), eingetragen in `src/Tests/Tests.fsproj`. Die Invariante prüft die Hilfsfunktion `expectInvariant` nur aus dem gelesenen Zustand (lebende Buchungen in A, B, C, die per `TransferEntryId` auf die Aufteilung zeigen, gegen die Übertragszeilen als Mehrfachmenge (Konto, minus Betrag), und die Zuordnung gegen genau diese Ids).
- Umgestellt als gewollte Verhaltensänderung (je mit Kommentar): `LedgerSplitWriteTests` „ein Zeilenziel außerhalb der Kassenbuch-Konten und eine Übertragszeile ohne bekannte Gegenbuchung werden abgelehnt“ (vorher jede Übertragszeile abgelehnt); `LedgerEntryDeletionTests` „… Löschen und Wiederherstellen eine Buchung mit Übertragszeile ohne bekannte Gegenbuchung ab“ (neuer Satz), „… nur das Lösch-Ereignis einen Übertrag trägt“ (Übertragszeile jetzt `splitCounterpartUnknownReason`), „ohne YNAB-Ziel löscht BB eine Buchung, deren Split-Zuordnung auf keine bekannte Gegenbuchung zeigt, ohne weiteres Ereignis“ (vorher abgelehnt); `LedgerBookingCaptureTests` „… Rückgängig eine Aufteilung mit Übertragszeile ohne bekannte Gegenbuchung ab“ (neuer Satz); `LedgerTransferPairWithoutYnabTests`: der Review-Fall „… Ziel wechseln und Aufheben an der Gegenbuchung der Zeile nennen die Aufteilung“ erwartet `splitCounterpartTransferReason`, die zwei Fälle „Übertragszeile im Split: Löschen … lehnt weiter ab“ und „… Wiederherstellen an Aufteilung, Gegenseite und Gegenbuchung der Zeile lehnt weiter ab“ sind entfernt (Löschen und Wiederherstellen an Aufteilung und Gegenbuchung decken jetzt die Fälle „Löschen an der Gegenbuchung einer Zeile …“, „Wiederherstellen an der Aufteilung oder an einer Gegenbuchung …“ und „Alt-Split mit vom Spiegel verknüpfter Gegenbuchung …“ der neuen Liste; beides waren keine Bugfix-Tests). Mit YNAB-Ziel ist nur eine Prüfung dazugekommen: `LedgerSplitWriteTests` „Aufteilen: ein Recategorized mit NewSplits vor dem Push …“ prüft `SplitTransferCounterparts = None`. `LedgerReviewQueueTests.sampleOf` kennt jetzt leere Maps (sonst kein Beispielwert für das neue Feld). Die übrigen Testdateien setzen in ihren `EntryRecategorized`-Literalen nur `SplitTransferCounterparts = None`.

Je Kriterium (alle in „Übertragszeilen im Split ohne YNAB-Ziel (ledger-s2f8v)“, jeder Befehls-Fall prüft Salden aller beteiligten Konten, `noFailure` an Aufteilung und Gegenbuchungen; Löschen, Verwerfen und Wiederherstellen zählen den Spiegel-Auslöser, die Split-Befehle haben ohne Werkzeuge keinen):
- Kartenzahlung mit Übertragszeile nach Bar: „Kartenzahlung mit Übertragszeile nach Bar: genau eine Gegenbuchung im Barkonto, unter einem Schlüssel mit bb:“ (Payload, Zuordnung, `EntryRecategorized` mit `Some`).
- Zwei Konten: „zwei Übertragszeilen auf zwei Konten …“. Dasselbe Konto und erneutes Speichern: „zwei Übertragszeilen auf dasselbe Konto …“.
- Betrag: „Betrag einer Übertragszeile geändert …“. Ziel: „Ziel einer Zeile gewechselt …“ und „Zeilenziel unbekannt, geschlossen oder das eigene Konto: fester Satz, kein Ereignis“.
- Entfernen, zur Kategorie, Kategorie zur Übertragszeile: „Übertragszeile entfernt oder zur Kategorie …“. Auflösen: „Split aufgelöst …“. Betrag und Zeilen: „Betrag und Zeilen zusammen …“. Memo: „Memo: das der Zeile, ohne Zeilen-Memo das der Buchung; beide folgen“.
- Invariante: `expectInvariant` in jedem Fall, der Gegenbuchungen anlegt oder ändert.
- Planung rein: Liste „Planung der Gegenbuchungen einer Aufteilung (ledger-s2f8v)“.
- Codec: „Version 2 mit und ohne Zuordnung kommt unverändert zurück, Version 1 liest sich ohne“, „apply: Some ersetzt die Zuordnung, None lässt sie stehen“. `None` mit Ziel: Prüfung in `LedgerSplitWriteTests` (oben); in `setEntryCategory` und `setEntryCategoryBatch`: „Kategorie setzen schreibt EntryRecategorized ohne Zuordnung, einzeln und im Stapel“.
- Löschen, Verwerfen: „Löschen an der Aufteilung nimmt jede Gegenbuchung mit (PartnerDeleted)“, „Verwerfen einer erfassten Aufteilung …“, „Löschen an der Gegenbuchung einer Zeile nimmt die Aufteilung samt aller Gegenbuchungen mit, auch einen Bankimport“.
- Wiederherstellen: „Wiederherstellen an der Aufteilung oder an einer Gegenbuchung holt die ganze Gruppe wie vor dem Löschen zurück“ (Gleichheit von Zustand und Verknüpfungen aller Seiten), Sperren: „ist eine Gegenbuchung zurückgehalten, zusammengelegt oder hat einen offenen Ersatz, lehnt Wiederherstellen ab, alle bleiben gelöscht“ (an der Aufteilung und an der Gegenbuchung).
- An der Gegenbuchung einer Zeile: „… Ziel wechseln, Aufheben und Betrag lehnen ab; Memo, Prüfvermerk und Flag gehen“.
- Sperren beim Ändern: „müsste die Aufteilung eine gesperrte Gegenbuchung ändern, lehnt sie mit dem Satz der Buchung ab, ohne Ereignis“ (wegnehmen, verschieben, Betrag; je zurückgehalten, offener Ersatz, zusammengelegt).
- Alt-Splits: „Alt-Split mit vom Spiegel verknüpfter Gegenbuchung: sie folgt wie eine neue, ihr Schlüssel bleibt“ (dazu Löschen an ihr und Wiederherstellen), „Alt-Split mit mehr Übertragszeilen als bekannten Gegenbuchungen: Ändern, Löschen, Verwerfen und Wiederherstellen lehnen ab“ (aus YNAB ohne Verknüpfung, und eine in BB angelegte Gegenbuchung, die danach gelöscht gesehen wurde).
- Mit YNAB-Ziel unverändert: alle Tests mit Ziel in `LedgerSplitWriteTests` grün, keiner im Verhalten geändert.

Gegenproben (je eingebaut, Tests gebaut, die Liste „Übertragszeilen im Split“ gelaufen, Datei danach zurückgesetzt; Skript im Scratchpad):
M1 Ereignisse an den Gegenbuchungen beim Speichern weggelassen: 5 rot, 14 Fehler. M2 Phase „gleicher Betrag“ aus: 1 rot. M3 Prüfung „unbekannte Gegenbuchung“ beim Löschen und Verwerfen aus: 1 rot. M4 Wiederherstellen ohne `TransferCounterpartRestoredInBb`: 2 rot. M5 Memo der Buchung folgt nicht: 1 rot. M6 `None` leert die Zuordnung: 1 rot. M7 Sperre der Gegenbuchung beim Ändern aus: 1 rot. M8 Zuordnung nicht ins Ereignis: 17 rot. M9 Löschen an der Gegenbuchung nur bei Aktion an der Aufteilung: 3 rot. M10 Wiederherstellen an der Gegenbuchung aus: 2 rot. M11 Sperre der Gegenbuchungen beim Wiederherstellen aus: 1 rot. M12 Memo der Zeile ignoriert: 3 rot. Kein Überlebender, nur für diese zwölf Mutanten.

Gate: `./verify.sh` endet mit `VERIFY: PASS (dotnet 6775 grün, node 370 grün, Browser-Tests außer [fable] übersprungen, dotnet build, npm run build, guard:classes, guard:tokens grün)`. Die ersten beiden Läufe waren rot an einem Test in `LedgerReviewQueueTests` („genau die Ereignisse der Liste ändern Kategorie oder Splits …“): sein Reflection-Helfer `sampleOf` kannte keinen Beispielwert für das neue `Map`-Feld; jetzt baut er eine leere Map. Kein Expecto-Abbruch. Auf 5081/5181 lief nichts.

Iteration 2 (Verifier-FAIL in Iteration 1 nur am RESULT-Block): jeder Satz von README_DELTA und Handänderungen, der den Weg ohne Ziel beschreibt, nennt jetzt „ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7“ (nachgezogen in **Übertrag (Paar)** wie vom Verifier verlangt, dazu nach erneuter Prüfung in **Split-Schreibweg**, **Erfasste Buchung verwerfen (Rückgängig)**, **Buchung löschen (im Detail)** (zwei Sätze), **Betrag bearbeiten**, **YNAB-Ziel** (erster Satz), **Andere Seite nachführen**, *KategorieÄndern*, *SplitSetzen*, *ÜbertragSetzen*, *BuchungLöschen* (erster Satz) und im Kopf des angehängten Bullets **Übertragszeile im Split ohne YNAB-Ziel**). Kein Pfad im Worktree geändert: `git -C /Users/romansachse/src/BudgetBuddy/.worktrees/ledger-s2f8v diff --quiet 2b1a6332 HEAD` endet mit Exit 0, `git status --porcelain` ist leer; damit gilt das `VERIFY: PASS` von wip-Commit 2b1a6332 weiter (Ausnahme in CLAUDE.md, Abschnitt „Gate“). `npm run check:readme-delta -- --bc ledger --delta -` mit dem README_DELTA dieser Iteration endet mit Exit 0, ohne `--keep`.

### Was am Schalter wegfällt (Etappe 4 Punkt 7)
- `changeSplits`: der Zweig `Some _ -> async.Return (Ok None)` der Planung; `counterpartPlan` ist dann immer `Some`, `pushSplitState` und das Laden für den Push fallen wie bisher weg. `EntryRecategorized` trägt dann immer `Some`.
- `setEntryMemo`: die Weiche `match push with None -> splitCounterpartMemoEvents …`, es bleibt der Aufruf.
- `deleteEntry`, `restoreDeletedEntry`: die Abfrage `match deleteInYnab/createInYnab with None -> loadSplitGroup …` verliert ihr `Some _`.
- `linkSplitTransferCounterparts` und `EntrySplitTransferCounterpartObservedInYnab` haben danach keinen Erzeuger mehr; Schlüssel aus YNAB bleiben in der Zuordnung stehen und werden wie `bb:`-Schlüssel behandelt.

### Vom Worker entschieden
- Löschen an der Gegenbuchung einer Zeile schreibt `EntryDeletedInBb` an der Aufteilung und `TransferCounterpartRemovedInBb` an jeder Gegenbuchung, auch an der, an der Roman handelt; `PartnerEntryId` ist immer die Aufteilung. Grund: „Rückgängig“ an der Aufteilung findet so ihr eigenes Löschen, und die Gegenbuchungen lassen sich nicht allein zurückholen. „Rückgängig“ an einer mit weggenommenen Gegenbuchung (ohne eigenes Löschen) holt deshalb die Gruppe über das Löschen der Aufteilung zurück.
- Zusammengelegte Gegenbuchung: in `changeSplits` lehnt BB mit „Die Buchung ist in YNAB gelöscht“ ab (der Satz, mit dem `splitNotChangeableReason` die Buchung selbst ablehnt, die dann als gelöscht gilt), beim Löschen, Verwerfen und Wiederherstellen mit `entryRestoreMergedText`. Zurückgehalten und offener Ersatz überall mit `possibleDuplicateLockedText` bzw. `replacementPendingWithoutYnabReason`.
- Gesperrt prüft BB beim Ändern nur Gegenbuchungen, an denen ein Ereignis stünde (auch ein Memo); beim Löschen, Verwerfen und Wiederherstellen jede Buchung der Gruppe außer der, an der Roman handelt (deren Sperren prüft der Befehl vorher).
- Die Planung läuft auf den eingegangenen Zeilen vor `classifySplitLines` (die Namensauflösung ändert Übertragszeilen nicht). Folge: eine Übertragszeile ohne bekannte Gegenbuchung oder ein ungültiges Zeilenziel lehnt vor einem Summenfehler ab, und ein unverändertes Speichern eines Alt-Splits lehnt ab statt `CategoryUnchanged`.
- Das Zeilenziel prüft BB für jede Übertragszeile, auch für eine unveränderte (siehe Kann-Zeile).
- Beim Speichern ohne Ziel fällt ein Eintrag der Zuordnung heraus, der auf keine lebende, zurückzeigende Gegenbuchung zeigt; eine Buchung mit solcher Zuordnung, aber ohne Übertragszeile lässt sich ohne Ziel löschen (vorher abgelehnt, Test in `LedgerEntryDeletionTests` umgestellt).
- Wiederherstellen zählt Übertragszeilen aus Zustand und Lösch-Ereignis (die größere Zahl) gegen alle bekannten Gegenbuchungen der Zuordnung, gelöscht oder nicht.
- Hat die Gegenbuchung einer Zeile ein eigenes Löschen (nur aus dem Weg mit YNAB-Ziel möglich) und lebt die Aufteilung, lehnt „Rückgängig“ ohne Ziel mit `splitCounterpartUnknownReason` ab, statt sie allein zurückzuholen (sonst könnte neben ihr eine vom Spiegel neu verknüpfte stehen).

### Für einen Nachtrag zu ADR 0113 (Klarstellung, keine neue Entscheidung)
Ohne YNAB-Ziel steht beim Löschen einer Aufteilung mit Übertragszeilen `EntryDeletedInBb` immer an der aufgeteilten Buchung, auch wenn Roman an der Gegenbuchung einer Zeile löscht; jede Gegenbuchung bekommt `TransferCounterpartRemovedInBb` mit `PartnerEntryId` = aufgeteilte Buchung. „Rückgängig“ an einer mit weggenommenen Gegenbuchung holt die Gruppe über dieses Löschen zurück. Als bekannt zählt eine Gegenbuchung, wenn sie in `SplitTransferCounterparts` steht und per `TransferEntryId` auf die aufgeteilte Buchung zeigt; ob sie BB angelegt oder der Spiegel verknüpft hat, zählt nicht. Eine zusammengelegte Gegenbuchung gilt beim Ändern als gesperrt, nicht als unbekannt.

### Kann-Zeilen (Kann-Sammlung ledger, ledger-k4n2s)
- Speichern einer Aufteilung ohne Ziel setzt das Memo jeder Gegenbuchung auf das Soll-Memo (Zeile, sonst Buchung), auch wenn sich nur eine Kategoriezeile geändert hat; ein an der Gegenbuchung selbst geändertes Memo geht dabei verloren.
- Das Zeilenziel prüft BB beim Speichern für jede Übertragszeile, auch für eine unveränderte; ist ihr Zielkonto inzwischen geschlossen, lässt sich die Aufteilung ohne Ziel erst ändern, wenn die Zeile ein anderes Ziel bekommt.
- Eine Gegenbuchung einer Zeile mit eigenem Löschen aus dem Weg mit Ziel lehnt „Rückgängig“ ohne Ziel mit „BB kennt die Gegenbuchung dieser Übertragszeile nicht.“ ab, solange die Aufteilung lebt; der Satz trifft den Fall nur halb.
- Löschen an der Gegenbuchung einer Zeile prüft nicht, ob die Aufteilung abgeglichen ist (wie beim ganzen Übertrag, Punkt 5 der Kann-Sammlung).

### README
README_DELTA ersetzt **Split-Zeilen-Übertrag** (auch der veraltete Satz „die Gegenbuchung selbst trägt keine Rückreferenz“) und **Split-Übertrags-Verknüpfung** und hängt **Übertragszeile im Split ohne YNAB-Ziel** an `## Ubiquitous language` an. `npm run check:readme-delta -- --bc ledger --delta <datei>` endet mit Exit 0, ohne `--keep`. Ganz nachlesen (Liste des Gates): `## Ereignisse` *EntryTransferCounterpartObservedInYnab* passt, *EntrySplitTransferCounterpartObservedInYnab* passt, *EntryReplacedInYnab* passt (alle drei beschreiben den Weg mit Ziel).

Von Hand (je ALT genau einmal in der README, geprüft an einer Kopie nach dem Delta: danach steht weder „bis ledger-s2f8v“ noch „mit ledger-s2f8v“, keiner der vier entfallenen Sätze, keiner der vier entfallenen Bezeichner und nicht „keine Rückreferenz“ in der README):

`## Ubiquitous language`, **Split-Schreibweg**:
- ALT: nur `EntryRecategorized` (mit Betrag davor `EntryAmountChangedInBb`), kein Push, kein Fehlschlag, kein Spiegel, Antwort `CategoryNotSent`; eine Übertragszeile in den alten oder neuen Zeilen lehnen sie ohne Ereignis ab („Eine Aufteilung mit Übertrag lässt sich ohne YNAB noch nicht ändern.“, bis ledger-s2f8v), einen offenen Ersatz mit
  NEU: nur `EntryRecategorized` (mit Betrag davor `EntryAmountChangedInBb`; seit ledger-s2f8v in Version 2 mit der neuen Zuordnung der Gegenbuchungen) und im selben Anhängen die Ereignisse an den Gegenbuchungen der Übertragszeilen (**Übertragszeile im Split ohne YNAB-Ziel**, ledger-s2f8v, ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7), kein Push, kein Fehlschlag, kein Spiegel, Antwort `CategoryNotSent`; eine Übertragszeile, zu der BB keine Gegenbuchung kennt, lehnen sie ohne Ereignis ab („BB kennt die Gegenbuchung dieser Übertragszeile nicht.“), ein Zeilenziel außerhalb der offenen Kassenbuch-Konten mit den festen Sätzen von `Validation.checkTransferTargetInLedger`, einen offenen Ersatz mit

`## Ubiquitous language`, **Erfasste Buchung verwerfen (Rückgängig)**:
- ALT: eine Übertragszeile im Split („Eine Buchung mit Übertrag lässt sich ohne YNAB noch nicht verwerfen.“, bis ledger-s2f8v) und ein ganzer Übertrag
  NEU: eine Übertragszeile im Split, zu der BB keine Gegenbuchung kennt („BB kennt die Gegenbuchung dieser Übertragszeile nicht.“; eine Aufteilung mit bekannten Gegenbuchungen verwirft BB samt diesen, `PartnerDiscarded`, ledger-s2f8v, ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7) und ein ganzer Übertrag

`## Ubiquitous language`, **Buchung löschen (im Detail)**:
- ALT: beim Löschen dazu eine Übertragszeile im Split („Eine Buchung mit Übertrag lässt sich ohne YNAB noch nicht löschen.“, bis ledger-s2f8v) und ein ganzer Übertrag
  NEU: beim Löschen dazu eine Übertragszeile im Split, zu der BB keine Gegenbuchung kennt („BB kennt die Gegenbuchung dieser Übertragszeile nicht.“, ledger-s2f8v, ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7), und ein ganzer Übertrag
- ALT: beim Wiederherstellen eine Übertragszeile im Split, ihre Gegenseite und die Gegenbuchung einer solchen Zeile, auch wenn nur das Lösch-Ereignis die Zeile trägt („Eine Buchung mit Übertrag lässt sich ohne YNAB noch nicht wiederherstellen.“, bis ledger-s2f8v), ein ganzer Übertrag
  NEU: beim Wiederherstellen eine Übertragszeile im Split, zu der BB keine Gegenbuchung kennt, auch wenn nur das Lösch-Ereignis die Zeile trägt („BB kennt die Gegenbuchung dieser Übertragszeile nicht.“, ledger-s2f8v, ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7), ein ganzer Übertrag
- ALT: Ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7 (ledger-w4r8t). Einen ganzen Übertrag löscht
  NEU: Ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7 (ledger-w4r8t). Eine Aufteilung mit Übertragszeilen löscht BB ohne Ziel samt jeder lebenden Gegenbuchung ihrer Zeilen, auch wenn Roman an der Gegenbuchung einer Zeile löscht, und „Rückgängig“ an der Aufteilung oder an einer mit weggenommenen Gegenbuchung holt die ganze Gruppe zurück (ledger-s2f8v, **Übertragszeile im Split ohne YNAB-Ziel**, ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7). Einen ganzen Übertrag löscht

`## Ubiquitous language`, **Betrag bearbeiten**:
- ALT: eine Übertragszeile in alter oder neuer Aufteilung abgelehnt mit „Eine Aufteilung mit Übertrag lässt sich ohne YNAB noch nicht ändern.“ und ein offener Ersatz
  NEU: die Gegenbuchungen der Übertragszeilen folgen Zeile für Zeile im selben Anhängen (ledger-s2f8v, ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7), eine Übertragszeile ohne bekannte Gegenbuchung abgelehnt mit „BB kennt die Gegenbuchung dieser Übertragszeile nicht.“ und ein offener Ersatz

`## Ubiquitous language`, **YNAB-Ziel**:
- ALT: eine Übertragszeile im Split lehnt ab (bis ledger-s2f8v), und die Übernahme wartet
  NEU: die Gegenbuchungen der Übertragszeilen im Split führt BB nur in BB (ledger-s2f8v, ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7), und die Übernahme wartet
- ALT: eine Übertragszeile im Split lehnen sie bis ledger-s2f8v ab (Einzelheiten unter
  NEU: eine Aufteilung mit Übertragszeilen verwerfen, löschen und holen sie samt den Gegenbuchungen ihrer Zeilen nur in BB zurück (ledger-s2f8v, ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7; Einzelheiten unter

`## Ubiquitous language`, **Übertrag (Paar)**:
- ALT: die Gegenbuchung einer Split-Zeile gehört nicht dazu, Übertragszeilen im Split folgen mit ledger-s2f8v.
  NEU: die Gegenbuchung einer Split-Zeile gehört nicht dazu, sie folgt ohne YNAB-Ziel der Aufteilung (**Übertragszeile im Split ohne YNAB-Ziel**, ledger-s2f8v, ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7).

`## Ubiquitous language`, **Andere Seite nachführen**:
- ALT: an der Gegenbuchung einer Übertragszeile im Split Ziel wechseln und Aufheben mit `splitTransferWithoutYnabReason`, der Betrag mit `amountTransferUnlinkedReason`;
  NEU: an der Gegenbuchung einer Übertragszeile im Split Ziel wechseln und Aufheben mit „Diese Gegenbuchung gehört zu einer Aufteilung. Ziel und Betrag ändern sich über die Aufteilung der Ursprungsbuchung.“ (`splitCounterpartTransferReason`, ledger-s2f8v, ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7), der Betrag mit `amountSplitCounterpartReason`;

`## Key commands`, *KategorieÄndern*:
- ALT: die Gegenbuchung einer Übertragszeile im Split mit `splitTransferWithoutYnabReason`,
  NEU: die Gegenbuchung einer Übertragszeile im Split mit `splitCounterpartTransferReason` (ledger-s2f8v, ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7),

`## Key commands`, *SplitSetzen*:
- ALT: eine Übertragszeile in den alten oder neuen Zeilen lehnt der Befehl mit „Eine Aufteilung mit Übertrag lässt sich ohne YNAB noch nicht ändern.“ ab (bis ledger-s2f8v), einen offenen Ersatz
  NEU: die Gegenbuchungen der Übertragszeilen plant `planSplitCounterpartsWithoutYnab` (über `Ledger.Domain.splitCounterpartEvents`) und schreibt sie hinter `EntryRecategorized` Version 2 mit der neuen Zuordnung (ledger-s2f8v, ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7), eine Übertragszeile ohne bekannte Gegenbuchung lehnt der Befehl mit `splitCounterpartUnknownReason` ab, eine gesperrte Gegenbuchung mit `groupMemberLockReason`, einen offenen Ersatz

`## Key commands`, *ÜbertragSetzen*:
- ALT: (an der Gegenbuchung einer Übertragszeile im Split mit `splitTransferWithoutYnabReason`)
  NEU: (an der Gegenbuchung einer Übertragszeile im Split mit `splitCounterpartTransferReason`, ledger-s2f8v, ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7)

`## Key commands`, *ErfassteBuchungVerwerfen*:
- ALT: und eine Übertragszeile im Split (`discardTransferWithoutYnabReason`, bis ledger-s2f8v; `removalRefusalWithoutYnab`).
  NEU: und eine Übertragszeile im Split ohne bekannte Gegenbuchung oder mit gesperrter Gegenbuchung (`groupRemovalRefusal`: `splitCounterpartUnknownReason`, `groupMemberLockReason`); eine Aufteilung mit bekannten Gegenbuchungen verwirft BB samt diesen (`groupRemovalEvents`, `PartnerDiscarded`, ledger-s2f8v, ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7).

`## Key commands`, *BuchungLöschen* / *GelöschteBuchungWiederherstellen*:
- ALT: und eine Übertragszeile im Split (`deleteTransferWithoutYnabReason`, bis ledger-s2f8v), beim Wiederherstellen eine Übertragszeile im Split, ihre Gegenseite und die Gegenbuchung einer Zeile (`restoreTransferWithoutYnabReason`, bis ledger-s2f8v), ein ganzer Übertrag
  NEU: und eine Übertragszeile im Split ohne bekannte Gegenbuchung oder mit gesperrter Buchung der Gruppe (`groupRemovalRefusal`, ledger-s2f8v, ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7), beim Wiederherstellen eine Übertragszeile ohne bekannte Gegenbuchung, auch nur im Lösch-Ereignis (`splitCounterpartUnknownReason`), und eine gesperrte Buchung der Gruppe (`restoreSplitGroupWithoutYnab`), ein ganzer Übertrag
- ALT: beim Löschen eines ganzen Übertrags nimmt `TransferCounterpartRemovedInBb` die andere Seite im selben Anhängen weg (ledger-n2c7d, ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7);
  NEU: beim Löschen eines ganzen Übertrags nimmt `TransferCounterpartRemovedInBb` die andere Seite im selben Anhängen weg (ledger-n2c7d, ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7); eine Aufteilung mit Übertragszeilen löscht `deleteEntry` samt jeder lebenden Gegenbuchung, auch an der Gegenbuchung einer Zeile (`loadSplitGroup`, `groupRemovalEvents`), und `restoreDeletedEntry` holt sie an der Aufteilung oder an einer mit weggenommenen Gegenbuchung samt Gegenbuchungen zurück (`restoreSplitGroupWithoutYnab`; ledger-s2f8v, ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7);

`## Ereignisse`, `EntryRecategorized` (Bullet ohne fetten Kopf):
- ALT: (Ziel und Betrag je Zeile, ledger-fa1fp).
  NEU: (Ziel und Betrag je Zeile, ledger-fa1fp). Seit ledger-s2f8v Schema-Version 2 mit `SplitTransferCounterparts` (Option, die Zuordnung Schlüssel zu Gegenbuchung): `Some` ersetzt `Entry.SplitTransferCounterparts` (nur ohne YNAB-Ziel beim Speichern einer Aufteilung, ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7), `None` lässt sie stehen (mit YNAB-Ziel, Kategorie setzen einzeln und im Stapel, Order-ID-Abgleich); Version 1 liest sich als `None`.
