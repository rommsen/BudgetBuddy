---
id: ledger-w4r8t
title: "Gelöschten Übertrag ohne YNAB-Ziel wiederherstellen: die mit weggenommene Seite kommt zurück"
status: done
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

## Outcome

Ohne YNAB-Ziel holt „Rückgängig“ (`restoreDeletedEntry`) an einem ganzen Übertrag beide Seiten zurück, in einem Anhängen, ohne YNAB-Aufruf, ohne Spiegel-Auslöser, ohne Fehlschlag- oder Sende-Ereignis: `EntryRestoredInBb` ohne YNAB-Ids an der gelöschten Seite und das neue Ereignis `TransferCounterpartRestoredInBb` (Version 1, Actor `UserInBb`, Payload nur `PartnerEntryId`) an der mit weggenommenen. Beide Seiten stehen danach mit Konto, Betrag, Payee, Memo, Prüfvermerk, `import_id`, Bank-Referenz, Verknüpfungen und gegenseitigem `TransferEntryId` wie vor dem Löschen da (im Test per Gleichheit des ganzen Zustands und der Verknüpfungen geprüft). Der Weg ohne Ziel ist ein eigener Zweig (`restoreTransferWithoutYnab`); der Zweig mit Ziel in `restoreDeletedEntry` ist nicht umgebaut, kein Test mit Ziel ist im Verhalten geändert. Keine neue Version von `EntryRestoredInBb`, kein Feld in `src/Shared/`, nichts am Client, keine sichtbare UI-Änderung (der Fall ohne Ziel ist ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7).

Dateien:
- `src/Server/Ledger/Events.fs`: `TransferCounterpartRestoredInBbPayload` (`PartnerEntryId`), Fall `TransferCounterpartRestoredInBb`, `eventTypeName`, `schemaVersion` 1, Codec (`encodeCounterpartRestoredInBb`, `decodeCounterpartRestoredInBb`), Zeile in der Dekodier-Tabelle.
- `src/Server/Ledger/Domain.fs`: `apply` für das neue Ereignis (`DeletedInYnab = false`, sonst nichts; `linksFrom` fällt in den Platzhalter-Zweig und stiftet nichts). Neue reine Funktion `wholeTransferPartnerEvenIfDeleted` (beide Seiten zeigen per `TransferEntryId` aufeinander, keine ist aufgeteilt, gelöscht oder nicht); `wholeTransferPartner` ist jetzt darauf aufgebaut plus „nicht gelöscht“, im Verhalten unverändert. `TransferPairChange` hat die neue Variante `CounterpartRestored`: `transferPairEvents` schreibt `TransferCounterpartRestoredInBb` nur, wenn die andere Seite gelöscht ist.
- `src/Server/Ledger/CommandHandlers.fs`: `restoreTransferWithoutYnab` (privat) statt der Ablehnung im Zweig `| Some deleted, None when touchesTransfer entry || …`. Reihenfolge: Übertragszeile im Lösch-Ereignis, dann `removalRefusalWithoutYnab restoreTransferWithoutYnabReason` (Split-Zeile, Gegenseite, Gegenbuchung einer Zeile mit `restoreTransferWithoutYnabReason`; ganzer Übertrag ohne Partner mit `transferPartnerUnknownReason`), dann Ziel nur im Lösch-Ereignis ohne Partner (`transferPartnerUnknownReason`), dann die andere Seite zurückgehalten (`possibleDuplicateLockedText`), zusammengelegt (`entryRestoreMergedText`), offener Ersatz (`replacementPendingWithoutYnabReason`). Kommentare an `restoreDeletedEntry` und an `restoreTransferWithoutYnabReason` nachgezogen.
- `src/Server/Ledger/QueryHandlers.fs`: Historien-Satz „In BB zurückgeholt: die andere Seite des Übertrags ist wiederhergestellt“; `historyAmountOf` liefert dafür `None` (kein eigener Zweig nötig, Platzhalter).
- Tests: `src/Tests/LedgerTransferPairWithoutYnabTests.fs` (der Fall „Wiederherstellen eines gelöschten Übertrags lehnt weiter ab …“ ist durch zehn neue Fälle ersetzt, Helfer `seedYnabPair`, `restoreWithout`, `lastHistory`). `src/Tests/LedgerEntryDeletionTests.fs`: „ohne YNAB-Ziel lehnen Löschen ohne bekannte andere Seite und Wiederherstellen einen ganzen Übertrag auf beiden Seiten ab“ erwartet beim Wiederherstellen jetzt „BB kennt die andere Seite dieses Übertrags nicht.“; „ohne YNAB-Ziel lehnt Wiederherstellen ab, wenn nur das Lösch-Ereignis einen Übertrag trägt“ erwartet für „Übertrag im Ereignis“ `transferPartnerUnknownReason`, für „Übertragszeile im Ereignis“ weiter `restoreTransferWithoutYnabReason`. Beide Änderungen sind gewollte Verhaltensänderungen ohne Ziel.

Je Kriterium:
- Beide Seiten zurück, an Quelle und Gegenbuchung: „Wiederherstellen an der gelöschten Seite holt die andere Seite im selben Schritt zurück, an der Quelle und an der Gegenbuchung“ (Ereignisse beider Seiten, Zustand und Verknüpfungen gleich wie vor dem Löschen, Salden −100/+100, Spiegel-Zähler 0, `noFailure` an allen vier Buchungen, Historie beider Seiten). Bankimport als andere Seite: „Wiederherstellen an der Gegenbuchung eines Bankimports holt den Import mit Bank-Referenz, import_id, Payee und Prüfvermerk zurück“ (Prüfvermerk vorher gesetzt, Zustand und Verknüpfungen gleich, `isBankImport`, Salden).
- Paar wieder ein Paar: „nach dem Wiederherstellen ist das Paar wieder ein Paar: Betrag, Ziel wechseln, Löschen und erneutes Wiederherstellen“ (Betrag an beiden Seiten, Ziel an beiden Seiten, Löschen an der Gegenbuchung nimmt die Quelle mit, erneutes Zurückholen).
- Mit Ziel gelöscht: „ein mit YNAB-Ziel gelöschter Übertrag kommt ohne Ziel an beiden Seiten zurück, die alten Verknüpfungen bleiben die aktuellen“ (Variante 1 `deleteEntry` mit Ziel, also `TransferCounterpartRemovedInBb`; Variante 2 `EntryDeletedInBb` mit YNAB-Id und Lösch-Beobachtung des Spiegels an der anderen Seite; Verknüpfungen beider Seiten unverändert, also nichts als `ynabsuperseded`).
- Andere Seite lebt: „lebt die andere Seite, schreibt Wiederherstellen nur an der gelöschten Seite, danach zwei lebende Buchungen“.
- Andere Seite unbekannt: „kennt BB die andere Seite nicht, lehnt Wiederherstellen ohne Ereignis ab und die Buchung bleibt gelöscht“ (Alt-Übertrag und erfasste Buchung ohne Gegenbuchung) und die zwei umgestellten Fälle in `LedgerEntryDeletionTests` (nur eine Seite zeigt auf die andere; nur das Ziel im Lösch-Ereignis).
- Zusammengelegt, zurückgehalten, offener Ersatz: „ist die andere Seite zusammengelegt, zurückgehalten oder hat einen offenen Ersatz, lehnt Wiederherstellen ohne Ereignis ab“ (je fester Satz, kein Ereignis an beiden Seiten, beide bleiben gelöscht).
- Mit weggenommene Seite: „an der mit weggenommenen Seite lehnt Wiederherstellen ab, sie ist nicht in BB gelöscht“ (`entryRestoreNotDeletedInBbText`).
- Split: „Übertragszeile im Split: Wiederherstellen an Aufteilung, Gegenseite und Gegenbuchung der Zeile lehnt weiter ab“ (mit Ziel gelöscht, ohne Ziel `restoreTransferWithoutYnabReason`), dazu weiter grün „ohne YNAB-Ziel lehnen Löschen und Wiederherstellen eine Buchung mit Übertragszeile im Split ab“ und der Fall „Übertragszeile im Ereignis“.
- Rundlauf: „TransferCounterpartRestoredInBb kommt unverändert aus dem Log zurück, Version 1; EntryRestoredInBb bleibt bei Version 2“. Der Codec von `EntryRestoredInBb` ist nicht geändert.
- Historie: im ersten Fall, „In BB wiederhergestellt“ an der gelöschten Seite, der neue Satz an der anderen, beide ohne Betrag.
- Mit Ziel unverändert: kein Test mit Ziel geändert, alle grün; der Arm `Some deleted, Some createInYnab` ist unberührt.

Gegenproben (je eingebaut, neu gebaut, die Liste „Übertrag ohne YNAB-Ziel (ledger-n2c7d)“ und alle Testfälle mit „ohne YNAB-Ziel lehn“ im Namen gelaufen, danach per Dateivergleich zurückgesetzt):
- M1 Ereignis der anderen Seite weglassen (`:: []` statt `transferPairEvents … CounterpartRestored`): 4 rot.
- M2 andere Seite auch zurückholen, wenn sie lebt (`when o.DeletedInYnab` entfernt): 1 rot.
- M3 Prüfung „andere Seite unbekannt“ aus (`transferPartnerUnknownReason` aus der Ablehnung gefiltert, Prüfung am Ziel im Lösch-Ereignis entfernt): 1 rot in der neuen Liste, 2 rot in `LedgerEntryDeletionTests`.
- M4 Split-Ablehnung aus (Prüfung der Zeile im Lösch-Ereignis entfernt, `removalRefusalWithoutYnab` mit `transferPartnerUnknownReason` statt des Split-Satzes): 1 rot in der neuen Liste, 2 rot in `LedgerEntryDeletionTests`.
- M5 nur die Prüfung „Ziel nur im Lösch-Ereignis“ entfernt: 0 rot in der neuen Liste, 1 rot in `LedgerEntryDeletionTests` („… wenn nur das Lösch-Ereignis einen Übertrag trägt“).
- M6 Prüfung offener Ersatz der anderen Seite aus: 1 rot. M7 zusammengelegt aus: 1 rot. M8 zurückgehalten aus: 1 rot.
Kein Überlebender, nur für diese acht Mutanten.

Gate: `./verify.sh` endet mit `VERIFY: PASS (dotnet 6753 grün, node 370 grün, Browser-Tests außer [fable] übersprungen, dotnet build, npm run build, guard:classes, guard:tokens grün)`. Kein Expecto-Abbruch. Auf 5081/5181 lief nichts.

### Was am Schalter in `restoreDeletedEntry` wegfällt (Etappe 4 Punkt 7)
- Der Arm `| Some deleted, Some createInYnab ->` ganz: `ynabAccountOf`, `pushNotPossibleReason`, `restoreRequestOf` samt Ersatz-`import_id` (`replacementImportId`, `replacementBaseImportId`, damit `capturedInBb`/`originOf` in diesem Befehl), `EntryRestoreSentToYnab`, der POST, `singlePushArrival`/`ArrivedWithoutId`, `EntryRestoredInBb` mit neuer Id.
- `sentToYnab` und `if Result.isOk result && sentToYnab.Value then triggerMirror ()`, damit die Parameter `createInYnab` und `triggerMirror`.
- In der Weiche entfällt die zweite Spalte (`createInYnab`); es bleiben `None -> entryRestoreNotDeletedInBbText`, der offene Ersatz (`replacementPendingWithoutYnabReason`, für Altbestand), `restoreTransferWithoutYnab` für Buchungen mit Übertrag und `restoredInBbOnly`.
- Nicht in diesem Befehl, aber mit ihm hängend: der Satz unter **Buchung löschen (im Detail)**, dass mit Ziel die mit weggenommene Seite gelöscht bleibt und der Spiegel YNABs neue Gegenbuchung bringt.

### Vom Worker entschieden
- Prüfungen der anderen Seite (zurückgehalten, zusammengelegt, offener Ersatz) gelten auch, wenn sie lebt. Vorher: Task sagt es nicht. Nachher: Ablehnung in beiden Fällen. Grund: eine solche andere Seite ist kein normaler Partner; lieber ablehnen als ein Paar mit gesperrter anderer Seite herstellen. Reihenfolge wie bei der Buchung selbst (zurückgehalten, zusammengelegt, offener Ersatz).
- Trägt nur das Lösch-Ereignis ein ganzes Übertrags-Ziel (Zustand ohne Übertrag), lehnt BB mit `transferPartnerUnknownReason` ab, nicht mehr mit `restoreTransferWithoutYnabReason`. Vorher: Split-Satz für jeden Übertrag. Nachher: der Satz von „andere Seite unbekannt“, wie die Task es für „Ziel im Lösch-Ereignis, aber kein Partner“ vorgibt. Der Fall in `LedgerEntryDeletionTests` ist entsprechend umgestellt.
- Name der neuen reinen Funktion: `wholeTransferPartnerEvenIfDeleted`; `wholeTransferPartner` baut darauf auf, statt die Bedingungen doppelt zu führen. Die Planung läuft über eine neue Variante `CounterpartRestored` in `transferPairEvents`, wie alle anderen Folgen an der anderen Seite.
- README: der Eintrag unter `## Ereignisse` geht von Hand, weil das Gate ein `append` dort ablehnt (Prüfung 3: Einfügepunkt liegt hinter Fließtext).

### Kann-Zeilen (Kann-Sammlung ledger)
- Ist die andere Seite mit eigenem `EntryDeletedInBb` gelöscht (nicht über das Wegnehmen), holt `TransferCounterpartRestoredInBb` sie zurück, ihr eigenes Löschen bleibt laut `pendingDeletionIn` aber offen. „Rückgängig“ an ihr lehnt dann mit `entryRestoreNotDeletedInBbText` ab, was stimmt, nur ist der Log-Zustand unschön. Heute nicht erreichbar, weil Löschen die andere Seite immer mitnimmt.

### README
README_DELTA ersetzt die Bullets **YNAB-Ziel** und **Andere Seite nachführen**. `npm run check:readme-delta -- --bc ledger --delta <datei>` endet mit Exit 0, ohne `--keep`. Ganz nachlesen (Liste des Gates): *BuchungÜbernehmen* passt, *KategorieÄndern* passt, *ÜbertragSetzen* passt, *BetragSetzen* passt, *WartendeÜbernehmen* passt (keiner nennt das Wiederherstellen).

Von Hand (je Satz ALT und NEU, jeder ALT-Text steht genau einmal im genannten Bullet; geprüft an einer Kopie der README nach Anwenden des Deltas: danach steht weder „bis ledger-w4r8t“ noch „mit ledger-w4r8t“ in der README).

`## Ubiquitous language`, **Buchung löschen (im Detail)**:
- ALT: (Zurückholen der anderen Seite nur ohne YNAB-Ziel, mit ledger-w4r8t)
  NEU: (ohne YNAB-Ziel holt BB sie zurück, ledger-w4r8t)
- ALT: , beim Wiederherstellen jede Buchung mit Übertrag, ganz (Ziel oder Gegenbuchung, auch das Ziel im Lösch-Ereignis) oder als Zeile einer Aufteilung („Eine Buchung mit Übertrag lässt sich ohne YNAB noch nicht wiederherstellen.“, bis ledger-w4r8t).
  NEU: , beim Wiederherstellen eine Übertragszeile im Split, ihre Gegenseite und die Gegenbuchung einer solchen Zeile, auch wenn nur das Lösch-Ereignis die Zeile trägt („Eine Buchung mit Übertrag lässt sich ohne YNAB noch nicht wiederherstellen.“, bis ledger-s2f8v), ein ganzer Übertrag, dessen andere Seite BB nicht kennt, auch wenn nur das Lösch-Ereignis das Ziel trägt („BB kennt die andere Seite dieses Übertrags nicht.“), und ein Übertrag, dessen andere Seite zusammengelegt, zurückgehalten ist oder einen offenen Ersatz hat (mit den Sätzen, die für die Buchung selbst gelten; beide Seiten bleiben gelöscht). Einen ganzen Übertrag holt „Rückgängig“ ohne Ziel an beiden Seiten im selben Anhängen zurück: `EntryRestoredInBb` ohne YNAB-Ids an der gelöschten Seite, `TransferCounterpartRestoredInBb` an der mit weggenommenen; beide stehen mit Konto, Betrag, Payee, Memo, Prüfvermerk, Verknüpfungen und gegenseitigem Verweis wie vor dem Löschen wieder da, auch ein Bankimport und eine mit YNAB-Ziel gelöschte Seite (die alte `ynab`-Verknüpfung bleibt die aktuelle). Lebt die andere Seite, schreibt BB nur `EntryRestoredInBb`. An der mit weggenommenen Seite selbst gibt es kein „Rückgängig“ (`entryRestoreNotDeletedInBbText`). Ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7 (ledger-w4r8t).

`## Key events`, *TransferCounterpartAddedInBb* / *TransferCounterpartRemovedInBb* / *TransferCounterpartMovedInBb*:
- ALT: / *TransferCounterpartMovedInBb* (ledger-g6x1m, ADR 0113)
  NEU: / *TransferCounterpartMovedInBb* / *TransferCounterpartRestoredInBb* (ledger-g6x1m, ADR 0113; das letzte ledger-w4r8t)
- ALT: bzw. beim Zielwechsel an der Partnerseite ins neue Konto verschoben (Payload `PartnerEntryId`, `OldAccountId`, `NewAccountId`, `NewAccountName`).
  NEU: beim Zielwechsel an der Partnerseite ins neue Konto verschoben (Payload `PartnerEntryId`, `OldAccountId`, `NewAccountId`, `NewAccountName`) bzw. die mit weggenommene andere Seite beim Wiederherstellen ihrer Partnerseite ohne YNAB-Ziel zurückgeholt (Payload nur `PartnerEntryId`; ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7).
- ALT: „In BB verschoben nach <Konto>: Ziel an der anderen Seite gewechselt“.
  NEU: „In BB verschoben nach <Konto>: Ziel an der anderen Seite gewechselt“, „In BB zurückgeholt: die andere Seite des Übertrags ist wiederhergestellt“.

`## Key commands`, *BuchungLöschen* / *GelöschteBuchungWiederherstellen*:
- ALT: (Zurückholen nur ohne YNAB-Ziel, mit ledger-w4r8t)
  NEU: (ohne YNAB-Ziel holt BB sie zurück, ledger-w4r8t)
- ALT: `EntryRestoredInBb` mit `None`/`None`;
  NEU: `EntryRestoredInBb` mit `None`/`None`, bei einem ganzen Übertrag mit gelöschter anderer Seite im selben Anhängen `TransferCounterpartRestoredInBb` an ihr (`restoreTransferWithoutYnab`, andere Seite über `wholeTransferPartnerEvenIfDeleted`; ledger-w4r8t, ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7);
- ALT: beim Wiederherstellen jede Buchung mit Übertrag (`restoreTransferWithoutYnabReason`, bis ledger-w4r8t), und ein offener Ersatz
  NEU: beim Wiederherstellen eine Übertragszeile im Split, ihre Gegenseite und die Gegenbuchung einer Zeile (`restoreTransferWithoutYnabReason`, bis ledger-s2f8v), ein ganzer Übertrag ohne bekannte andere Seite (`transferPartnerUnknownReason`) und einer, dessen andere Seite zusammengelegt, zurückgehalten ist oder einen offenen Ersatz hat (`entryRestoreMergedText`, `possibleDuplicateLockedText`, `replacementPendingWithoutYnabReason`), und ein offener Ersatz

`## Ereignisse`, direkt nach dem Bullet `TransferCounterpartRemovedInBb` (nach seiner letzten Zeile „  Lösch-Beobachtung ändert nichts). Wiederherstellen an dieser Seite lehnt ab, weil sie kein `EntryDeletedInBb` trägt.“) einfügen, mit dieser Einrückung:
```
- `TransferCounterpartRestoredInBb`: BB hat die mit weggenommene andere Seite eines Übertrags zurückgeholt, weil Roman ihre Partnerseite ohne
  YNAB-Ziel wiederhergestellt hat (ledger-w4r8t, ADR 0113; ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7), im selben Anhängen wie
  `EntryRestoredInBb` ohne YNAB-Ids an der Partnerseite. Payload nur `PartnerEntryId`, kein YNAB-Begriff. Schema-Version 1, Actor `UserInBb`.
  `apply`: `DeletedInYnab = false`, sonst nichts (Konto, Betrag, Gegenbuchung, Prüfvermerk und Verknüpfungen sind beim Wegnehmen stehen
  geblieben). `linksFrom`: nichts. Historien-Satz „In BB zurückgeholt: die andere Seite des Übertrags ist wiederhergestellt“, ohne Betrag.
  `EntryRestoredInBb` bleibt bei Version 2: ohne YNAB-Ziel lassen Löschen und Wiederherstellen `TransferEntryId` stehen.
```

### ADR-Nachträge

Datei `.agentheim/knowledge/decisions/0113-gegenbuchung-eines-uebertrags-in-bb-paar-und-spiegel-stufe.md`, am Ende anfügen:

## Nachtrag 2026-12-09 (ledger-w4r8t): Wiederherstellen ohne YNAB-Ziel
R2 ist ohne YNAB-Ziel umgesetzt als A: die mit weggenommene andere Seite kommt zurück, es entsteht keine neue. „Rückgängig“ an der gelöschten Seite eines ganzen Übertrags schreibt `EntryRestoredInBb` ohne YNAB-Ids an ihr und das neue Ereignis `TransferCounterpartRestoredInBb` (Version 1, Actor `UserInBb`, Payload nur `PartnerEntryId`) an der anderen Seite, in einem Anhängen. `apply` setzt nur `DeletedInYnab = false`, `linksFrom` stiftet nichts. Die andere Seite findet `wholeTransferPartnerEvenIfDeleted` (beide zeigen per `TransferEntryId` aufeinander, keine ist aufgeteilt); es zählt, ob sie gelöscht ist, nicht der Weg (Wegnehmen in BB oder Lösch-Beobachtung des Spiegels). Lebt sie, schreibt BB nur `EntryRestoredInBb`. Abweichend vom Modell vom 2026-12-07 gibt es keine Version 3 von `EntryRestoredInBb` mit `CounterpartEntryId` und kein `SupersededYnabTransactionId`: ohne Ziel lassen `EntryDeletedInBb` und `EntryRestoredInBb` ohne neue Id den Zustand samt `TransferEntryId` stehen, beide Seiten zeigen nach Löschen und Wiederherstellen weiter aufeinander; das Feld brauchte nur der Weg mit Ziel, dessen `apply` die Verknüpfung löst, und ein YNAB-Begriff hat in einem Ereignis ohne Ziel keinen Inhalt. Kennt BB die andere Seite nicht, auch wenn nur das Lösch-Ereignis das Ziel trägt, lehnt Wiederherstellen ohne Ziel mit „BB kennt die andere Seite dieses Übertrags nicht.“ ab, statt eine Seite allein oder mit neuer Gegenbuchung (`TransferCounterpartAddedInBb`) wiederherzustellen: allein stünde eine Seite ohne Gegenbuchung im Kassenbuch, und neben einer neuen Gegenbuchung könnte eine vom Spiegel gelöschte alte stehen. Ist die andere Seite zusammengelegt, zurückgehalten oder hat sie einen offenen Ersatz, lehnt BB mit den Sätzen ab, die für die Buchung selbst gelten. Übertragszeilen im Split lehnen weiter ab (bis ledger-s2f8v). Mit YNAB-Ziel bleibt Wiederherstellen beim Stand nach ledger-g6x1m. In der Produktion hat der Fall ohne Ziel bis Etappe 4 Punkt 7 keinen Aufrufer.

Datei `.agentheim/knowledge/decisions/0112-schreibwege-ohne-ynab-ein-ynab-ziel-fuers-kassenbuch.md`, am Ende anfügen:

## Nachtrag 2026-12-09 (ledger-w4r8t): Wiederherstellen eines Übertrags ohne YNAB-Ziel
Ohne YNAB-Ziel holt Wiederherstellen einen ganzen Übertrag an beiden Seiten in einem Anhängen zurück (`EntryRestoredInBb` ohne YNAB-Ids und `TransferCounterpartRestoredInBb`, ADR 0113 Nachtrag ledger-w4r8t), als eigener Zweig `restoreTransferWithoutYnab` neben dem Weg mit Ziel; „Eine Buchung mit Übertrag lässt sich ohne YNAB noch nicht wiederherstellen.“ gilt nur noch für Übertragszeilen im Split, ihre Gegenseite und die Gegenbuchung einer Zeile (bis ledger-s2f8v), ein Übertrag ohne bekannte andere Seite lehnt mit „BB kennt die andere Seite dieses Übertrags nicht.“ ab. Ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7.
