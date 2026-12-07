---
id: ledger-g6x1m
title: "BB legt die Gegenbuchung eines Übertrags mit YNAB-Ziel selbst an und führt beide Seiten als Paar; der Spiegel verknüpft YNABs Gegenbuchung statt eine zweite anzulegen"
status: backlog
type: feature
context: ledger
created: 2026-12-06
completed:
depends_on: [ledger-h5d2n, ledger-q5p0v]
blocks: []
tags: [etappe-4, ohne-ynab, uebertrag, gegenbuchung, spiegel, server]
related_adrs: ["0112", "0016", "0021", "0089", "0091", "0092", "0106"]
related_research: ["ledger-gegenbuchung-in-bb-taktisches-modell-2026-12-07"]
prior_art: [ledger-a7k4t, ledger-h5d2n]
---

## Why
Etappe 4 Punkt 4 (ADR 0112 Punkt 5, Roman 2026-12-06: ab sofort immer). Setzt BB einen Übertrag, entsteht nur die
Quelle. Die zweite Seite legt YNAB an, der Spiegel bringt sie als neue Buchung ins Zielkonto. Ohne YNAB fehlt sie, der
Saldo des Zielkontos stimmt nicht. Diese Task baut den Kern mit YNAB-Ziel (Teil 1 des Schnitts im Modell). Das
Wiederherstellen folgt in ledger-r8b3k, der Fall ohne YNAB-Ziel in ledger-n2c7d.

## What
- **Paar:** Ein Übertrag ist ein Paar gleichrangiger Buchungen. Die Seite, an der Roman handelt, ist für diese Handlung
  die Ursprungsbuchung, die andere wird im selben Anhängen nachgeführt. Eine reine Funktion (`transferPairEvents` im
  Modell) plant beide Richtungen.
- **Ereignisse:** `TransferCounterpartAddedInBb` (BB legt die Gegenbuchung als neuen Stream an, Actor `UserInBb`,
  Gegenbetrag, Datum der Quelle, `PartnerEntryId`) und `TransferCounterpartRemovedInBb` (BB nimmt die andere Seite weg,
  mit Grund). `EntryTransferTargetSetInBb` Version 2 mit `CounterpartEntryId` und `TransferPayeeId` als Option; Version 1
  liest sich unverändert. Zustandsfeld `AwaitsCounterpartLink` samt Spalte. Nicht `CashExpenseAdded` mit Verweis.
- **Anlegen:** in `setEntryTransfer` und in „Neue Buchung“ als Übertrag (`addLedgerBooking`). Die Gegenbuchung wird nie
  selbst gepusht.
- **Ziel wechseln:** YNAB verschiebt die andere Seite mit derselben Id ins neue Konto (Probelauf ledger-q5p0v). BB
  führt das an jeder der beiden Seiten als Kontowechsel der anderen Seite im selben Anhängen nach, sie bleibt
  verknüpft; kein Wegnehmen und Neuanlegen, kein `AwaitsCounterpartLink` und keine Spiegel-Stufe für den Zielwechsel.
- **Memo:** Ändert Roman das Memo an einer Seite, führt BB es an der anderen im selben Anhängen nach (YNAB tut es
  ebenso, Probelauf).
- **Wegnehmen:** Aufheben, Löschen, Verwerfen an jeder der beiden Seiten nehmen die andere im selben Schritt weg; mit
  YNAB-Ziel ein DELETE bzw. PUT an der Seite, an der Roman handelt, kein zweiter Aufruf an der anderen (404). Aufheben an einer Seite ohne Payee vor dem
  Übertrag setzt „ohne Payee“ (ADR 0089 Punkt 3 fällt, Nachtrag). R1 wie entschieden.
- **Spiegel:** vierte Match-Stufe „Gegenbuchung aus BB“ in `resolveEntry` (kein Nachlauf): Eine Beobachtung mit
  `transfer_transaction_id`, deren andere Seite eine in BB angelegte, noch nicht verknüpfte Gegenbuchung hat, wird mit
  dieser verknüpft. Die Quelle findet die Stufe über die Verknüpfungen oder über die vor der Schleife geplanten Treffer
  des Laufs.
- **Wartende Gegenbuchung:** hat die Sperren jeder Buchung, die auf YNAB wartet, wird aber nie gepusht:
  kein „Erneut senden“, nicht in „Buchung nicht in YNAB“ und „Zu tun“, `retryPushToYnab` lehnt ohne Push ab.
- **Spiegel anstoßen:** nach erfolgreichem `setEntryTransfer` (F4).
- Nicht hier: Wiederherstellen bleibt wie heute (ledger-r8b3k). Alle Ablehnungen ohne YNAB-Ziel bleiben stehen
  (ledger-n2c7d). Übertragszeilen im Split (ledger-s2f8v).

## Acceptance criteria
- [ ] GIVEN ein Übertrag von A nach B wird mit YNAB-Ziel gesetzt (Detail und „Neue Buchung“), THEN steht in B sofort eine
      Buchung mit Gegenbetrag, Datum der Quelle, Payee „Transfer : A“, Memo der Quelle, ungeprüft; beide Seiten sind
      verknüpft, die Salden von A und B stimmen.
- [ ] GIVEN danach ein Spiegel-Lauf mit YNABs Gegenbuchung, THEN gibt es in B genau eine Buchung, sie ist mit YNAB
      verknüpft; auch wenn YNABs Gegenbuchung im Batch vor der Quelle kommt und wenn die Quelle erst im selben Lauf
      verknüpft wird (POST-Antwort verloren).
- [ ] GIVEN YNABs Gegenbuchung weicht in Betrag oder Datum ab, THEN wird sie trotzdem verknüpft, YNABs Stand steht als
      Beobachtung in der Historie, das Log nennt die Abweichung.
- [ ] GIVEN Aufheben, Löschen oder Verwerfen an einer der beiden Seiten, THEN ist die andere Seite im selben Schritt
      weggenommen; nach dem nächsten Spiegel-Lauf gibt es keine Dublette und keine lebende verwaiste Buchung.
- [ ] GIVEN Ziel wechseln an einer der beiden Seiten, THEN steht die andere Seite im selben Schritt im neuen Konto,
      dieselbe Buchung, weiter mit YNAB verknüpft; nach dem nächsten Spiegel-Lauf (YNAB liefert dieselbe Id im neuen
      Konto) gibt es keine Dublette, die Salden aller drei Konten stimmen.
- [ ] GIVEN das Memo einer Seite wird geändert, THEN trägt die andere Seite im selben Schritt dasselbe Memo; der
      nächste Spiegel-Lauf schreibt dazu kein weiteres Ereignis.
- [ ] GIVEN Aufheben an einer Seite ohne Payee vor dem Übertrag, THEN wird sie eine normale Buchung „ohne Payee“ mit der
      gewählten Kategorie.
- [ ] GIVEN Ziel wechseln oder Aufheben an einer Seite, deren andere Seite ein Bankimport ist, THEN lehnt BB ohne
      Ereignis und ohne YNAB-Aufruf ab: „Die andere Seite ist ein Bankimport. Ziel und Kategorie bitte dort ändern.“
      Löschen bleibt erlaubt.
- [ ] GIVEN eine Seite wartet auf YNABs Gegenbuchung, THEN bietet BB kein „Erneut senden“, sie fehlt in „Buchung nicht in
      YNAB“ und „Zu tun“, und `retryPushToYnab` lehnt ohne Push ab.
- [ ] GIVEN `setEntryTransfer` gelingt, THEN stößt BB den Spiegel an.
- [ ] GIVEN ein vor dieser Task gesetzter Übertrag (Gegenbuchung vom Spiegel), THEN verhält er sich bis zur nächsten
      Handlung unverändert.
- [ ] Ein Handler-Test zählt Folgen von Handlungen an wahlweise einer der beiden Seiten mit Spiegel-Läufen dazwischen
      gegen ein kleines Fake-YNAB auf und prüft je Konto, dass Zahl und Saldo der lebenden Buchungen mit dem Fake
      übereinstimmen (Abschnitt 6 im Modell).
- [ ] Die Historie beider Buchungen nennt Anlegen und Wegnehmen.
- [ ] Sichtbares: Die Gegenbuchung erscheint sofort im Zielkonto. Screenshot beider Konten vor und nach dem Spiegel-Lauf
      im Outcome (Handy 412 px und PC), für die Prüfliste.
- [ ] Neuer ADR (scope ledger) mit Ereignissen, Stufe und Invarianten; Nachträge in ADR 0016, ADR 0089 (Punkt 3) und
      ADR 0112; README ledger und ynab-sync nachgezogen.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Angelegt am 2026-12-06. Verfeinert am 2026-12-07 mit taktischem Modell und sechs Antworten von Roman, in vier Tasks
  geschnitten: ledger-q5p0v (Probelauf), diese (Kern mit YNAB-Ziel), ledger-r8b3k (Wiederherstellen beider Seiten),
  ledger-n2c7d (ohne YNAB-Ziel).
- Ergebnis von ledger-q5p0v am 2026-12-07 eingearbeitet (Abschnitt „Probelauf 2026-12“ in der Research-Datei; er geht
  den Abschnitten 1 bis 6 des Modells vor): Ziel wechseln verschiebt mit derselben Id (S5 „verschiebt“, S13
  widerlegt), Memo wird nachgeführt, DELETE und Aufheben nehmen die andere Seite mit (M7 und S16 entfallen), die
  Gegenbuchung ist `uncleared`, `approved` true, ohne Flag, ohne `import_id`, ohne Kategorie. Test 5 und das Fake-YNAB
  in Test 11 des Modells entsprechend bauen. Heute schon in der Produktion: Ziel wechseln an der Gegenseite eines
  Bankimports verschiebt den Import samt `import_id` in ein anderes Konto; R1 schließt das. Muss
  in einem Stück kommen: Anlegen ohne die Stufe erzeugt Dubletten, Anlegen ohne Wegnehmen verwaiste Buchungen.
- Risiko (ADR 0112): Ein Fehler in der Verknüpfung zeigt sich als doppelte Buchung im Zielkonto mit echten Daten.
  Prüfliste nach dem Bau: einen Übertrag setzen, spiegeln, beide Konten ansehen.
- Bekanntes Restrisiko, nicht Teil dieser Task: S10 (Lena hebt in YNAB einen Übertrag auf, bevor die Gegenbuchung
  verknüpft ist; die Lücke gibt es heute schon, Kann-Sammlung), M5 (Betrag an einer Seite ändert den Betrag eines
  Bankimports; gibt es heute schon).
- Modell: `.agentheim/knowledge/research/ledger-gegenbuchung-in-bb-taktisches-modell-2026-12-07.md` (Ist-Befund mit
`datei:zeile`, Ereignisse, Invarianten, Spiegel-Stufe, Szenarien S1 bis S16, Risiken M1 bis M7, Tests in Abschnitt 6).
Der Worker liest es ganz. Zeilennummern gelten für `main` bei 23197a8c, Funktionen per Namen suchen.

Entschieden von Roman am 2026-12-07:
- F1: Die Gegenbuchung sieht aus wie YNABs: Payee „Transfer : <Konto der anderen Seite>“, Memo der Ursprungsbuchung,
  ungeprüft, sie zählt in „Zu prüfen“.
- F2: Weicht YNABs Gegenbuchung beim Verknüpfen in Betrag oder Datum ab, verknüpft BB trotzdem, YNABs Stand gilt, mit
  Beobachtung in der Historie und Log-Zeile.
- F3: An der Gegenbuchung geht alles wie an der Ursprungsbuchung, die andere Seite folgt (wie YNAB). Ein Übertrag ist
  ein Paar gleichrangiger Buchungen. Löschen einer Seite nimmt die andere mit, auch einen Bankimport.
- F4: Nach dem Setzen eines Übertrags stößt BB den Spiegel an.
- R1: Ziel wechseln und Aufheben gehen an beiden Seiten, außer die wegfallende Seite ist ein Bankimport (Comdirect,
  ING). Dann lehnt BB ohne Ereignis ab: „Die andere Seite ist ein Bankimport. Ziel und Kategorie bitte dort ändern.“
  Ausdrückliches Löschen bleibt erlaubt.
- R2: Beim Wiederherstellen kommt die mit weggenommene Seite zurück, mit Bank-Referenz, `import_id`, Payee und
  Prüfvermerk.
