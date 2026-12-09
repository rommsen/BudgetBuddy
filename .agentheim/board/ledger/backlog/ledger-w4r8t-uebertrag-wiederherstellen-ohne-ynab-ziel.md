---
id: ledger-w4r8t
title: "Gelöschten Übertrag ohne YNAB-Ziel wiederherstellen: die mit weggenommene Seite kommt zurück"
status: backlog
type: feature
context: ledger
created: 2026-12-09
completed:
depends_on: [ledger-n2c7d]
blocks: []
tags: [etappe-4, ohne-ynab, uebertrag, gegenbuchung, wiederherstellen, server]
related_adrs: ["0112", "0113", "0092"]
related_research: ["ledger-gegenbuchung-in-bb-taktisches-modell-2026-12-07"]
prior_art: [ledger-g6x1m, ledger-t8k2h, ledger-n2c7d]
---

## Why
Etappe 4 Punkt 4 (ADR 0112). Löscht Roman eine Seite eines Übertrags, nimmt BB die andere mit (ledger-g6x1m, F3;
ohne YNAB-Ziel seit ledger-n2c7d an jeder Seite). Ohne YNAB-Ziel lehnt „Rückgängig“ danach ab
(`restoreTransferWithoutYnabReason`). Abgeteilt aus ledger-n2c7d am 2026-12-09, weil nur dieser Weg ein neues Ereignis
braucht. Übernommen aus ledger-r8b3k (R2 = A: die mit weggenommene Seite kommt zurück, es entsteht keine neue).

## What
- Ohne YNAB-Ziel holt `restoreDeletedEntry` an einem ganzen Übertrag beide Seiten zurück, in einem Anhängen, ohne
  YNAB-Aufruf, ohne Spiegel-Auslöser: `EntryRestoredInBb` ohne YNAB-Ids an der Seite, an der gelöscht wurde, und ein
  neues Ereignis `TransferCounterpartRestoredInBb` (Version 1, Actor `UserInBb`, Payload nur `PartnerEntryId`) im Stream
  der anderen Seite. `apply` des neuen Ereignisses: `DeletedInYnab = false`, sonst nichts. Die Buchung behält Konto,
  Betrag, Payee, Memo, Prüfvermerk, `import_id`, Bank-Referenz und alle Verknüpfungen; `linksFrom` stiftet nichts.
- Eigener Zweig neben dem Weg mit Ziel (Bauweise wie ledger-n2c7d), der Zweig mit Ziel wird nicht umgebaut. Das neue
  Ereignis trägt keinen YNAB-Begriff (kein `SupersededYnabTransactionId` aus dem Modell von 2026-12-07).
- **Keine neue Version von `EntryRestoredInBb`** (Abweichung vom Schnitt am 2026-12-09, am Code geprüft beim
  Verfeinern): ohne Ziel lässt `EntryDeletedInBb` den Zustand stehen und `EntryRestoredInBb` ohne neue YNAB-Id ändert
  nur `DeletedInYnab` (`Domain.fs`, Zweig `when p.NewYnabTransactionId.IsNone`). Beide Seiten zeigen nach Löschen und
  Wiederherstellen weiter per `TransferEntryId` aufeinander. Das Feld `CounterpartEntryId` aus dem Modell brauchte nur
  der Weg mit Ziel, dessen `apply` die Verknüpfung löst. Welche Buchung zurückkam, steht in
  `TransferCounterpartRestoredInBb.PartnerEntryId`.
- Die andere Seite findet eine neue reine Funktion in `Domain.fs` (Gegenstück zu `wholeTransferPartner`, die gelöschte
  Partner ausfiltert): beide Seiten zeigen per `TransferEntryId` aufeinander, keine ist aufgeteilt. Drei Fälle:
  1. Andere Seite bekannt und gelöscht: beide Ereignisse. Es zählt der Zustand, nicht der Weg, auf dem sie gelöscht
     wurde (mit `TransferCounterpartRemovedInBb` oder, bei einem mit Ziel gelöschten Paar, über die Lösch-Beobachtung
     des Spiegels).
  2. Andere Seite bekannt und nicht gelöscht: nur `EntryRestoredInBb`. Das Paar ist dann wieder vollständig.
  3. Andere Seite unbekannt (Ziel im Zustand oder im Lösch-Ereignis, aber kein Partner, der zurückzeigt, etwa ein
     Alt-Übertrag): Ablehnung ohne Ereignis mit `transferPartnerUnknownReason` („BB kennt die andere Seite dieses
     Übertrags nicht.“), wie die anderen Wege seit ledger-n2c7d. Allein wiederhergestellt stünde eine Seite ohne
     Gegenbuchung im Kassenbuch und der Saldo des anderen Kontos wäre falsch.
- Ist die andere Seite zusammengelegt (`MergedIntoEntryId`), als möglicherweise doppelt zurückgehalten oder hat sie
  einen offenen Ersatz (`PendingReplacement`), lehnt Wiederherstellen ohne Ereignis ab, mit den Sätzen, die für die
  Buchung selbst schon gelten (`entryRestoreMergedText`, `possibleDuplicateLockedText`,
  `replacementPendingWithoutYnabReason`).
- `restoreTransferWithoutYnabReason` gilt danach nur noch für eine Übertragszeile im Split, ihre Gegenseite und die
  Gegenbuchung einer solchen Zeile (bis ledger-s2f8v). Die Unterscheidung ganz oder Split wie in
  `removalRefusalWithoutYnab`.
- Historie (`QueryHandlers.fs`): `TransferCounterpartRestoredInBb` liest sich als „In BB zurückgeholt: die andere Seite
  des Übertrags ist wiederhergestellt“, ohne Betrag in der rechten Spalte (`historyAmountOf`).
- Mit YNAB-Ziel bleibt Wiederherstellen beim Stand nach ledger-g6x1m (am Code geprüft am 2026-12-09):
  `restoreRequestOf` schickt den POST mit dem Ziel, YNAB legt die andere Seite neu an, der Spiegel bringt sie als neue
  Buchung, die mit weggenommene Seite bleibt in BB gelöscht, die Bank-Referenz eines Imports geht dabei verloren
  (hingenommen bis zum Schalter, Roman 2026-12-08).
- Am Client und in `src/Shared/` ändert sich nichts. Keine sichtbare UI-Änderung, der Fall ohne Ziel hat bis Etappe 4
  Punkt 7 keinen Aufrufer in der Produktion.

## Acceptance criteria
- [ ] GIVEN kein YNAB-Ziel, eine Seite eines ganzen Übertrags wurde ohne Ziel gelöscht und die andere mit weggenommen,
      WHEN Roman an der gelöschten Seite „Rückgängig“ wählt, THEN stehen beide Seiten wieder da (`EntryRestoredInBb`
      ohne YNAB-Ids und `TransferCounterpartRestoredInBb` in einem Anhängen), die andere mit Bank-Referenz,
      `import_id`, Payee und Prüfvermerk wie vor dem Löschen; die Salden beider Konten stimmen; kein YNAB-Aufruf, kein
      Spiegel-Auslöser, kein Fehlschlag- oder Sende-Ereignis. Geprüft für das Löschen an der Quelle und an der
      Gegenbuchung, und mit einem Bankimport als anderer Seite.
- [ ] Nach dem Wiederherstellen ist das Paar wieder ein Paar: Löschen, Betrag ändern und Ziel wechseln ohne Ziel gehen
      an beiden Seiten wie vor dem Löschen (ein Test, der nach „Rückgängig“ erneut löscht und erneut zurückholt).
- [ ] GIVEN ein mit YNAB-Ziel gelöschter Übertrag, dessen andere Seite BB als Partner führt und die gelöscht ist (über
      `TransferCounterpartRemovedInBb` oder über die Lösch-Beobachtung des Spiegels), WHEN ohne Ziel „Rückgängig“,
      THEN kommen beide Seiten zurück, die alten `ynab`-Verknüpfungen bleiben die aktuellen, nichts gilt als abgelöst.
- [ ] GIVEN die andere Seite ist bekannt und nicht mehr gelöscht, THEN schreibt BB nur `EntryRestoredInBb`; es gibt
      danach genau zwei lebende Buchungen des Übertrags.
- [ ] GIVEN BB kennt die andere Seite nicht (Alt-Übertrag: nur eine Seite zeigt auf die andere, oder nur das Ziel im
      Lösch-Ereignis), THEN lehnt Wiederherstellen ohne Ziel ohne Ereignis mit „BB kennt die andere Seite dieses
      Übertrags nicht.“ ab, die Buchung bleibt gelöscht. Der bestehende Fall in `LedgerEntryDeletionTests` („… Löschen
      ohne bekannte andere Seite und Wiederherstellen …“) wird auf diesen Satz umgestellt.
- [ ] GIVEN die andere Seite ist zusammengelegt, zurückgehalten oder hat einen offenen Ersatz, THEN Ablehnung ohne
      Ereignis mit dem jeweiligen festen Satz; beide Seiten bleiben gelöscht.
- [ ] An der mit weggenommenen Seite selbst lehnt „Rückgängig“ weiter mit `entryRestoreNotDeletedInBbText` ab.
- [ ] Übertragszeile im Split, ihre Gegenseite und die Gegenbuchung einer solchen Zeile lehnen beim Wiederherstellen
      ohne Ziel weiter mit „Eine Buchung mit Übertrag lässt sich ohne YNAB noch nicht wiederherstellen.“ ab (bis
      ledger-s2f8v).
- [ ] `TransferCounterpartRestoredInBb` hat einen Rundlauf-Test (kodieren, dekodieren, Name und Version 1).
      `EntryRestoredInBb` bleibt bei Version 2, sein Codec ist nicht geändert.
- [ ] Die Historie der anderen Seite nennt das Zurückholen mit dem Satz aus „What“, die der wiederhergestellten Seite
      „In BB wiederhergestellt“.
- [ ] Mit YNAB-Ziel ändert sich nichts: kein Test mit Ziel ist im Verhalten geändert, der Zweig mit Ziel in
      `restoreDeletedEntry` ist nicht umgebaut.
- [ ] Gegenproben mit Mutantenliste im Outcome, mindestens: das Ereignis der anderen Seite weglassen; die andere Seite
      auch dann zurückholen, wenn sie lebt; die Prüfung „andere Seite unbekannt“ aus; die Split-Ablehnung aus.
- [ ] Das Outcome nennt, was am Schalter (Etappe 4 Punkt 7) in `restoreDeletedEntry` wegfällt.
- [ ] README ledger nachgezogen, jeder Satz zum Fall ohne Ziel mit „ohne Aufrufer in der Produktion bis Etappe 4
      Punkt 7“; kein „bis ledger-w4r8t“ und kein „mit ledger-w4r8t“ bleibt stehen. Nachtrag in ADR 0113 (neues Ereignis,
      keine Version 3 von `EntryRestoredInBb` ohne Ziel, mit Grund) und eine Zeile in ADR 0112.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Abgeteilt aus ledger-n2c7d am 2026-12-09 (Roman). Verfeinert am 2026-12-09 am Code nach ledger-n2c7d (35dd23df,
  60e78725).
- Beim Verfeinern entschieden, Roman kann widersprechen: (1) keine Version 3 von `EntryRestoredInBb`, Grund in „What“;
  (2) andere Seite unbekannt lehnt ab statt allein wiederherzustellen oder eine neue Gegenbuchung anzulegen (das Modell
  von 2026-12-07 sah dafür `TransferCounterpartAddedInBb` vor; verworfen, weil eine vom Spiegel gelöschte alte andere
  Seite daneben stehen könnte und die anderen Wege ohne Ziel denselben Fall seit ledger-n2c7d ablehnen). Die Sackgasse
  am Alt-Übertrag steht schon als Kann-Zeile in ledger-k4n2s.
- „Rückgängig“ gibt es nur an der Seite mit `EntryDeletedInBb` (`pendingDeletionIn`); an der mit weggenommenen Seite
  lehnt `restoreDeletedEntry` mit `entryRestoreNotDeletedInBbText` ab. Das bleibt so.
- Heutige Prüfung im Zweig ohne Ziel (`CommandHandlers.fs`, `restoreDeletedEntry`): `touchesTransfer entry ||
  deleted.TransferAccountId.IsSome || hasTransferLine deleted.Splits`. Zustand und Lösch-Ereignis können sich
  unterscheiden (Kommentar dort), beide bleiben Quelle der Entscheidung ganz, Split oder kein Übertrag.
- Jede Stelle, die `TransferCounterpartRemovedInBb` auswertet, auf das neue Ereignis prüfen (`Domain.fs` `apply` und
  `linksFrom`, `QueryHandlers.fs` Historie und `historyAmountOf`, `Events.fs` Name, Version, Codec, Dekodier-Tabelle).
  Stellen mit Platzhalter-Zweig (`| _ ->`) meldet der Compiler nicht.
- Tests in `src/Tests/LedgerTransferPairWithoutYnabTests.fs` (dort steht „Wiederherstellen eines gelöschten Übertrags
  lehnt weiter ab …“, wird zum Fall des ersten Kriteriums).
- Modell: `.agentheim/knowledge/research/ledger-gegenbuchung-in-bb-taktisches-modell-2026-12-07.md` (R2, Ereignis 3,
  Szenarien S14, S15, M1).
