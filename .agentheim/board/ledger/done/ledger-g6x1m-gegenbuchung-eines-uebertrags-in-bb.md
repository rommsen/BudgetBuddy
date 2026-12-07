---
id: ledger-g6x1m
title: "BB legt die Gegenbuchung eines Übertrags mit YNAB-Ziel selbst an und führt beide Seiten als Paar; der Spiegel verknüpft YNABs Gegenbuchung statt eine zweite anzulegen"
status: done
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

## Verifier note (iteration 1)
**REASONS:**
- ADR 0113 („Consequences / Negative“) und zwei Kann-Zeilen im OUTCOME behaupten, nach einem gescheiterten PUT eines Zielwechsels bzw. Memo-Push ziehe der nächste Spiegel-Lauf die andere Seite auf YNABs Stand zurück. Der Code tut das nicht: Der Spiegel liest nur das Delta, YNAB hat nach dem gescheiterten Aufruf nichts geändert, also liefert kein Lauf die andere Seite. Sie bleibt in BB im neuen Konto bzw. mit dem neuen Memo, bis „Erneut senden“ an der handelnden Seite gelingt. Zurückgezogen wird sie nur, wenn YNAB die Buchung aus anderem Grund im Delta liefert.
- README_DELTA-Bullet **Wartet auf YNABs Gegenbuchung** sagt „scheitert der PUT, wartet sie bis zum „Erneut senden“ an der Ursprungsbuchung“. `retryCategorizationOrSplitWriteBack` stößt aber keinen Spiegel an: Sie wartet bis zum ersten Spiegel-Lauf nach einem gelungenen „Erneut senden“.
- Kein FAIL-Grund allein: Der Doc-Kommentar von `restoreDeletedEntry` nennt weiter „bis ledger-g6x1m“ statt ledger-n2c7d (Code, wird im Review-Lauf behoben).
- Code, Tests, Scope, Fake-YNAB gegen den Probelauf, zwei eigene Gegenproben (Stufe aus, Wegnehmen aus: rot) und Gate (`VERIFY: PASS`, dotnet 6715, node 465) in Ordnung. Überlebender Mutant: die Kontobedingung in `bbCounterpartOf` (Kann-Zeile).

**SUGGESTED_FIX:** Den Negative-Punkt in ADR 0113 und die zwei Kann-Zeilen so schreiben, wie der Code sich verhält; den Satz im Delta-Bullet auf „bis zum ersten Spiegel-Lauf nach einem gelungenen „Erneut senden““ ändern. Reine RESULT-Änderung.

**ITERATION_HINT:** likely-fixable

## Outcome

BB legt die Gegenbuchung eines Übertrags mit YNAB-Ziel selbst an und führt beide Seiten als Paar. Übertrag setzen im
Detail (`setEntryTransfer`) und „Neue Buchung“ als Übertrag (`addLedgerBooking`) schreiben im selben Anhängen
`EntryTransferTargetSetInBb` (Version 2 mit `CounterpartEntryId`, `TransferPayeeId` als Option) und
`TransferCounterpartAddedInBb` an der neuen Seite im Zielkonto (Gegenbetrag, Datum und Memo der Quelle, Payee
„Transfer : <Konto>“, `uncleared`, `approved` wie YNAB, wartet auf YNABs Gegenbuchung). Der Spiegel verknüpft YNABs
Gegenbuchung über die vierte Match-Stufe „Gegenbuchung aus BB“ (`MatchedByBbCounterpart` in `resolveEntry`, kein
Nachlauf), auch wenn sie im Batch vor der Quelle kommt und die Quelle erst im selben Lauf verknüpft wird. Ziel wechseln
verschiebt die andere Seite (`TransferCounterpartMovedInBb`), Aufheben, Löschen und Verwerfen nehmen sie weg
(`TransferCounterpartRemovedInBb`), das Memo folgt; alles an jeder der beiden Seiten, mit genau einem YNAB-Aufruf an der
Seite, an der Roman handelt. R1, „ohne Payee“ beim Aufheben, die Ausnahmen für die wartende Gegenbuchung und F4 sind gebaut.
Wiederherstellen, alle Ablehnungen ohne YNAB-Ziel und Übertragszeilen im Split sind unverändert.

Dateien:
- `src/Server/Ledger/Events.fs`: drei neue Ereignisse samt Codec (`TransferCounterpartAddedInBb`,
  `TransferCounterpartRemovedInBb` mit `TransferCounterpartRemovalReason`, `TransferCounterpartMovedInBb`),
  `EntryTransferTargetSetInBb` Version 2 (Decoder Version 1 `decodeTransferTargetSetInBbV1`), `categorySettingEventTypes`
  um die neue Entstehung ergänzt.
- `src/Server/Ledger/Domain.fs`: `Entry.AwaitsCounterpartLink`, `apply` der neuen Ereignisse, `isCreationEvent`,
  `EntryLinkedToYnab` beendet das Warten, `EntryTransferTargetSetInBb` setzt `TransferEntryId`; reine Planung
  `transferPairEvents` mit `TransferPairChange`, `wholeTransferPartner`, `isBankImport`, `transferPayeeOf`.
- `src/Server/Ledger/Persistence.fs`: Spalte `awaits_counterpart_link` (CREATE TABLE und Startmigration in
  `migrateLedgerEntryColumns`, Vorgabe 0), Zeile, Lesen, Schreiben.
- `src/Server/Ledger/CommandHandlers.fs`: Stufe 4 (`sideOfYnabId`, `bbCounterpartCandidate`, `bbCounterpartOf`,
  `MirrorBatchState` mit `BatchImportIds`, `Resolution`, `CounterpartsLinkedInRun`, gebündeltes Laden der anderen Seiten),
  Log-Zeilen für Abweichung und zwei Kandidaten, `survivorBeforeRun`; `retryRefusal` mit `retryCounterpartAwaitsText`;
  `setEntryTransfer` mit `triggerMirror` (F4), `targetPairEvents`, R1 (`transferPartnerBankImportReason`);
  `addCashExpenseWith` mit `pairEventsOf`; `clearTransfer`, `discardCapturedBooking`, `deleteEntry`, `setEntryMemo` mit
  `loadPairPartner` und `transferPairEvents`.
- `src/Server/Ledger/QueryHandlers.fs`: `AwaitsYnab` und `entriesNotInYnab` ohne wartende Gegenbuchung, Historien-Sätze,
  Betrag in der Historie beim Anlegen.
- `src/Server/Api.fs`: `setEntryTransfer` bekommt `Ledger.CommandHandlers.triggerMirrorInBackground` (Einzeiler, der den
  Live-Port anschließt; das Verhalten belegt der Handler-Test mit Probe, der Endpoint ist nur die Übergabe).
- Tests: neu `src/Tests/LedgerTransferPairTests.fs` (21 Tests: 5 Domäne, 15 Befehle und Spiegel gegen ein Fake-YNAB nach
  dem Probelauf, 1 Aufzählung der Folgen), eingetragen in `src/Tests/Tests.fsproj`.

Was die Tests belegen (je Kriterium):
- Setzen im Detail und „Neue Buchung“: sofort eine Buchung in B mit Gegenbetrag, Datum, Payee „Transfer : A“, Memo,
  ungeprüft, gegenseitig verknüpft, Salden A und B; nach dem Lauf genau eine, mit YNAB verknüpft, zweiter Lauf ohne
  Ereignisse. „Neue Buchung“ zweimal: mit Antwort und mit verlorener POST-Antwort, beide Male liefert das Fake-YNAB
  die Gegenbuchung vor der Quelle.
- F2: Betrag und Datum abweichend, verknüpft, `EntryDetailsChangeObservedInYnab` in der Historie, Log-Zeile.
- Wegnehmen: Löschen an Quelle und an Gegenbuchung, Löschen vor dem Verknüpfen, Verwerfen, Aufheben an beiden Seiten;
  jeweils Ereignis und Historien-Satz an der anderen Seite und nach dem Lauf das Orakel.
- Ziel wechseln an beiden Seiten: andere Seite im selben Schritt in C, dieselbe YNAB-Verknüpfung, nach dem Lauf keine
  neue Buchung, Salden aller drei Konten.
- Memo an beiden Seiten: andere Seite trägt es, der Lauf schreibt kein Ereignis.
- Aufheben an der Gegenbuchung ohne Payee davor: PUT `BackToCategory (K, None)`, Payee leer, Kategorie K, Quelle weggenommen.
- R1: Ziel wechseln und Aufheben an der Gegenbuchung eines Comdirect-Imports abgelehnt, kein PUT, kein Ereignis; an der
  Quelle (dem Import) wandert nur die Gegenbuchung; Löschen an der Gegenbuchung nimmt den Import mit.
- Wartend: `AwaitsYnab = false`, nicht in `getEntriesNotInYnab`, `retryPushToYnab` lehnt ab ohne Push und ohne Spiegel.
- F4: Anstoß nach erfolgreichem PUT, keiner bei gescheitertem PUT und bei unverändertem Ziel.
- Alt-Übertrag: echtes Version-1-Literal, Spiegel bringt YNABs Gegenbuchung wie heute, das Löschen danach nimmt sie mit.
- Zwei Kandidaten: die erste gewinnt, die zweite wird neu angelegt, Log-Zeile.
- Aufzählung (Abschnitt 6, Test 11): Folgen aus Spiegel, Ziel an beiden Seiten, Aufheben an beiden Seiten, Löschen an
  beiden Seiten und Memo an der anderen Seite, alle bis Länge zwei, Länge drei nur mit mindestens einem Spiegel-Lauf (241
  Folgen), je ab „Detail“ und ab „Neue Buchung“, mit abschließendem Lauf. Orakel nach jedem Lauf: je Konto Zahl und Saldo
  der lebenden Buchungen gleich dem Fake-YNAB, jede lebende BB-Buchung mit genau einer lebenden YNAB-Buchung im selben
  Konto verknüpft. Laufzeit rund 1 s. Nicht aufgezählt: Memo an der Quelle, Verwerfen, Betrag, Wiederherstellen
  (ledger-r8b3k), gescheiterte Pushes, ein Bankimport als Seite und Handlungen in YNAB; Verwerfen, Memo an der Quelle und
  der Bankimport stehen als Einzelfälle oben.

Gegenproben (je eingebaut, gelaufen, zurückgesetzt):
- Stufe aus (`bbCounterpartOf` liefert `None`): rot ja. 9 von 21 neuen Tests rot, darunter Setzen („keine zweite
  Buchung“), Neue Buchung, Ziel wechseln, Löschen, R1, die Aufzählung („Detail: Spiegel: Zahl der lebenden Buchungen in
  Bar“, Dublette sichtbar) und der angepasste `LedgerTransferTests`-Fall.
- Wegnehmen aus (`CounterpartRemoved` plant nichts): rot ja. 7 Befehls-Tests und die Aufzählung („Detail:
  Ziel(Origin) → Aufheben(Origin) → Spiegel: Zahl der lebenden Buchungen in Tagesgeld“, verwaiste Buchung sichtbar).
- Verschieben aus: rot ja (Ziel wechseln, R1, Aufzählung „Detail: Ziel(Origin) → Spiegel“).
- Memo folgt nicht: rot ja (Memo an jeder Seite).
- Vorab geplante Treffer aus (`sideOfYnabId` nur über die Verknüpfung): rot ja („Neue Buchung … Antwort verloren: Zahl der
  lebenden Buchungen in Bar“).
- Nicht als Mutante gelaufen: R1, `retryRefusal`, `AwaitsYnab`-Filter, F4; ihre Tests prüfen den Satz bzw. die Zahl der
  Aufrufe direkt.
- Überlebend (Verifier, Iteration 1): die Kontobedingung in `bbCounterpartOf` entfernt, kein Test rot (Kann-Zeile unten).

Geänderte Erwartungen in bestehenden Tests:
- `LedgerTransferTests`, „nach dem Push verknüpft der Spiegel die Gegenbuchung und legt keine fremde zweite Buchung an“:
  `NewEntries` jetzt 0 statt 1 und auf der Quelle kein `EntryTransferCounterpartObservedInYnab` mehr, weil BB die
  Gegenbuchung beim Setzen anlegt und gegenseitig verknüpft; neu geprüft, dass YNABs Gegenbuchung mit genau dieser von BB
  angelegten verknüpft ist. Im Aufbau trägt YNABs Gegenbuchung `Cleared = Uncleared` wie im Probelauf. Die Aussage des
  Tests (keine fremde zweite Buchung, beide Seiten kennen sich, zweiter Lauf legt nichts an) ist strenger geworden.
- Sonst nur Aufbau: `setEntryTransfer` mit `ignore` als Spiegel-Auslöser (`LedgerTransferTests`, `LedgerHeldDuplicateTests`),
  Payload-Literale mit `TransferPayeeId = Some …` und `CounterpartEntryId = None` (`LedgerTransferTests`,
  `LedgerCategoryChangeTests`, `LedgerCategoryBatchTests`, `LedgerCashBookingTests`), Erwartung `p.TransferPayeeId` als
  `Some` (Typänderung, gleicher Wert), Entry-Literale mit `AwaitsCounterpartLink = false` (sieben Dateien).
- `LedgerReviewQueueTests` („aus Bestellnummer: welche Ereignisse die Kategorie setzen“) unverändert; er zählte die neue
  Entstehung als kategoriesetzend, deshalb steht `TransferCounterpartAddedInBb` jetzt in `categorySettingEventTypes`.

Client: kein neues Feld in `src/Shared`, keine Fixture geändert. Der Client liest „nicht in YNAB“, Hinweisleiste,
„Erneut senden“ und den Löschen-Knopf über `LedgerEntryView.AwaitsYnab`; der Server rechnet es für die wartende
Gegenbuchung als `false`. Der Client zeigt sie damit als gewöhnliche Übertrags-Zeile („Transfer : <Konto>“, Übertrag,
„zu prüfen“). Betrag und Payee bleiben über die Sperrgründe des Servers gesperrt; der Löschen-Knopf erscheint, das Löschen
lehnt der Server bis zum Verknüpfen ab („Die Buchung ist noch nicht in YNAB“).

Iteration 2 (Verifier-FAIL, nur RESULT-Block): geändert sind ADR 0113 (Consequences/Negative, Punkt 7), die Delta-Bullets
**Wartet auf YNABs Gegenbuchung**, **Übertrag in BB setzen** und **Memo bearbeiten** (je der Satz zum gescheiterten Push),
„Vom Worker entschieden“ (Memo), die Kann-Zeilen und der Abschnitt zur Aufzählung. Kein Pfad im Worktree geändert:
`git diff --quiet 2950e783 HEAD` Exit 0 und `git status --short` leer in `.worktrees/ledger-g6x1m`; damit gilt das
`VERIFY: PASS` aus Iteration 1. `npm run check:readme-delta -- --bc ledger --delta <datei>` erneut Exit 0.

Gate: `./verify.sh` `VERIFY: PASS` (dotnet 6715 grün, node 465 grün), Log
`/private/tmp/claude-501/s/006986525880/scratchpad/verify-g6x1m.log`. `npm run check:readme-delta -- --bc ledger --delta
<datei>`: Exit 0. `--bc ynab-sync` mit dem Bullet unten als Delta: Exit 0, „Ganz nachlesen: keine Einträge“.

### Screenshots (Handy 412 px und PC 1440 px)
Mit einer Spiel-Datenbank aus dem Scratchpad (zwei Konten Girokonto und Bar, eine Abhebung 50 € im Giro als Übertrag
nach Bar gesetzt, die Gegenbuchung durch `transferPairEvents`; „nach“ zusätzlich `EntryLinkedToYnab` wie vom Spiegel),
Server und Vite über die Helfer aus `scripts/screenshot-route.mjs`, Konto über die gemerkte Kontowahl. Ohne YNAB-Token
(kein Live-Aufruf), deshalb steht „Spiegeln gescheitert“ bzw. „Spiegel läuft“ im Bild. Vor und nach dem Lauf sehen die
Konten gleich aus: die wartende Gegenbuchung zeigt keine Marke.
- `/private/tmp/claude-501/s/006986525880/scratchpad/g6x1m-shots/handy-412-giro-vor-spiegel.png`
- `/private/tmp/claude-501/s/006986525880/scratchpad/g6x1m-shots/handy-412-bar-vor-spiegel.png`
- `/private/tmp/claude-501/s/006986525880/scratchpad/g6x1m-shots/handy-412-giro-nach-spiegel.png`
- `/private/tmp/claude-501/s/006986525880/scratchpad/g6x1m-shots/handy-412-bar-nach-spiegel.png`
- `/private/tmp/claude-501/s/006986525880/scratchpad/g6x1m-shots/pc-1440-giro-vor-spiegel.png`
- `/private/tmp/claude-501/s/006986525880/scratchpad/g6x1m-shots/pc-1440-bar-vor-spiegel.png`
- `/private/tmp/claude-501/s/006986525880/scratchpad/g6x1m-shots/pc-1440-giro-nach-spiegel.png`
- `/private/tmp/claude-501/s/006986525880/scratchpad/g6x1m-shots/pc-1440-bar-nach-spiegel.png`
Mit YNAB-Ziel und echtem Spiegel-Lauf ist das nur nach dem Deploy zu sehen (Prüfliste unten).

### Vom Worker entschieden
- Zielwechsel als eigenes Ereignis `TransferCounterpartMovedInBb` (die Task nennt zwei neue Ereignisse). Vorher (Modell):
  Wegnehmen plus Neuanlegen. Nachher: die andere Seite zieht mit Ereignis ins neue Konto, bleibt dieselbe Buchung mit
  derselben YNAB-Verknüpfung. Grund: der Probelauf zeigt, dass YNAB sie mit derselben Id verschiebt; kein vorhandenes
  Entscheidungs-Ereignis ändert das Konto (`EntryDetailsChangeObservedInYnab` ist eine Beobachtung mit Actor `YnabMirror`).
- R1 beim Zielwechsel: „wegfallend“ heißt „wandernd“. BB lehnt ab, wenn die andere Seite ein Bankimport ist, gleich an
  welcher Seite Roman handelt. Am Import selbst geht der Zielwechsel, denn dort wandert nur die Gegenbuchung. Grund:
  Probelauf I6, der Import zöge samt `import_id` in ein anderes Konto und das Bankkonto wiche von der Bank ab.
- Die Gegenbuchung entsteht mit `approved = true` und `uncleared`, wie YNAB sie liefert (Probelauf); „ungeprüft“ (F1)
  kommt aus `uncleared`, sie zählt in „Zu prüfen“. Mit `approved = false` hätte der erste Lauf eine Beobachtung geschrieben.
- Das Memo folgt im selben Anhängen vor dem Push (Kriterium „im selben Schritt“), nicht erst nach Erfolg wie der Betrag.
  Scheitert der Push, steht „Memo nicht in YNAB“ nur an der handelnden Seite, die andere behält in BB das neue Memo, bis
  „Erneut senden“ dort gelingt; der Spiegel liefert sie ohne Änderung in YNAB nicht (Kann-Zeile). Das Memo folgt auch ohne
  YNAB-Ziel (ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7).
- Als andere Seite zählt nur eine gegenseitig verknüpfte, ungeteilte, lebende Buchung. Die Gegenbuchung einer Split-Zeile
  und ein Übertrag, dessen andere Seite BB nicht kennt, verhalten sich wie vorher; Aufheben ohne Payee davor lehnt dort
  weiter mit „BB kennt den Payee vor dem Übertrag nicht, bitte in YNAB ändern“ ab.
- Wortlaut der Historie: „In BB als Gegenbuchung angelegt: Übertrag mit <Konto>“, „In BB weggenommen: die andere Seite des
  Übertrags ist gelöscht“ (bzw. „… ist verworfen“, „In BB weggenommen: der Übertrag ist an der anderen Seite aufgehoben“),
  „In BB verschoben nach <Konto>: Ziel an der anderen Seite gewechselt“. Satz bei „Erneut senden“ an der wartenden
  Gegenbuchung: „Die Gegenbuchung kommt mit dem Übertrag aus YNAB, sie wird nicht selbst gesendet“ (im Client nicht
  erreichbar, der Knopf fehlt).
- Die wartende Gegenbuchung zeigt den Löschen-Knopf (Folge von `AwaitsYnab = false`), der Server lehnt bis zum
  Verknüpfen ab. Vorher hätte sie Marke, Leiste und „Erneut senden“ gezeigt. Grund: Lösung am Server ohne neues Feld in
  `src/Shared`; das Fenster ist mit F4 Sekunden lang.

### Für die Prüfliste
- (a) Kassenbuch, Handy 412 px und PC: einen Übertrag im Detail setzen (Kategorie-Picker, „Übertrag auf Konto“). Sofort
  steht im Zielkonto eine Buchung „Transfer : <Quellkonto>“ mit Gegenbetrag, „zu prüfen“, ohne „nicht in YNAB“.
  Screenshots oben.
- (a) Dieselbe Gegenbuchung, Detail, Historie: „In BB als Gegenbuchung angelegt: Übertrag mit <Konto>“, nach dem Lauf
  „Mit YNAB verknüpft: …“.
- (b) Löschen-Knopf an der wartenden Gegenbuchung in den Sekunden bis zum Spiegel-Lauf sichtbar, Löschen lehnt dann ab.
  Wirkt das störend?
- (b) R1-Satz am Feld Kategorie, wenn an der Gegenbuchung eines Comdirect-Imports (Geldautomat) das Ziel gewechselt oder
  eine Kategorie gewählt wird: „Die andere Seite ist ein Bankimport. Ziel und Kategorie bitte dort ändern.“
- (b) Aufheben an einer Seite ohne Payee davor ergibt eine Buchung „ohne Payee“ mit der gewählten Kategorie.
- (d) Nach dem Deploy mit echten Daten: einen Übertrag Giro nach Bar setzen, Spiegel abwarten (stößt sich selbst an),
  dann in beiden Konten genau eine Buchung je Seite, Salden wie in YNAB. Danach an der Bar-Seite das Ziel wechseln und
  prüfen, dass die Giro-Seite im neuen Konto steht und nirgends eine Dublette.

### Kann-Zeilen (Kann-Sammlung ledger)
- Zielwechsel mit gescheitertem PUT: die andere Seite steht in BB schon im neuen Konto, in YNAB noch im alten. Der Spiegel
  liest nur das Delta, YNAB hat an der Buchung nichts geändert, also bleibt sie in BB im neuen Konto, bis „Erneut senden“ an
  der handelnden Seite gelingt; der Hinweis steht nur dort. Liefert YNAB die andere Seite aus anderem Grund im Delta, zieht
  `observe` sie auf YNABs Konto zurück, nach dem Retry wandert sie wieder. Möglich: Verschieben erst nach erfolgreichem PUT,
  wie beim Betrag.
- Memo mit gescheitertem Push: die andere Seite trägt in BB das neue Memo, YNAB an beiden Seiten das alte; der Hinweis steht
  nur an der handelnden Seite, angeglichen wird erst mit „Erneut senden“ dort.
- Scheitert der PUT beim Setzen, wartet die Gegenbuchung bis zum ersten Spiegel-Lauf nach einem gelungenen „Erneut senden“;
  `retryCategorizationOrSplitWriteBack` stößt bei einem Übertrag keinen Spiegel an.
- Wartende Gegenbuchung: Löschen-Knopf sichtbar, Memo, Flag und Prüfvermerk erlaubt, deren Push scheitert mangels
  Verknüpfung (Modell Abschnitt 2, „Vor dem Verknüpfen“). Ein so entstandener `MemoWriteBackFailure` bzw.
  Prüfvermerk-Fehlschlag bleibt nach dem Verknüpfen stehen (`EntryLinkedToYnab` beendet nur `PushToYnabFailure`), bis
  „Erneut senden“; die Partnerseite, die das Memo mitbekommen hat, setzt der Verknüpfungslauf auf YNABs altes Memo zurück.
  Möglich: eigene Sperre über `AwaitsCounterpartLink`.
- Überlebender Mutant (Verifier, Iteration 1): die Kontobedingung `counterpart.AccountId = account` in `bbCounterpartOf`
  lässt sich entfernen, ohne dass ein Test rot wird. Im einzigen erreichbaren Fall (Ziel in YNAB geändert, bevor die
  Gegenbuchung verknüpft ist) erzeugt die Bedingung eine lebende verwaiste Gegenbuchung im alten Konto und eine neue im
  neuen. Fenster von Sekunden wegen des Spiegel-Auslösers, verwandt mit S10 im Modell.
- `scripts/screenshot-route.mjs` nimmt das Handy mit 390 px auf, Romans Gerät hat 412 px; ein Viewport-Parameter fehlt.
- Aufzählung ohne Betrag und ohne Wiederherstellen (Wiederherstellen kommt mit ledger-r8b3k).

### README: Bullets ohne fetten Kopf, von Hand nachzuziehen (voller neuer Wortlaut)

Unter `## Key events`:

- *EntryTransferTargetSetInBb* / *EntryTransferTargetClearedInBb* (ledger-qvjvs): Roman hat in BB eine Buchung zum Übertrag gemacht oder ihr Ziel gewechselt (seit ledger-at63w auch bei "Neue Buchung" mit einem Konto als Ziel, im selben Schritt hinter `CashExpenseAdded`) (Payload `OldCategory`, `OldPayee`, `OldTransferAccountId`, `NewTransferAccountId`, `NewTransferAccountName`, `TransferPayeeId`, `NewPayee` = "Transfer : <Kontoname>", seit ledger-g6x1m Version 2 mit `CounterpartEntryId` und `TransferPayeeId` als Option; Version 1 liest sich mit `CounterpartEntryId = None`) bzw. den Übertrag wieder zur normalen Buchung gemacht (Payload `OldTransferAccountId`, `NewCategory` als Option, `OldPayee`, `NewPayee` = Payee aus BB vor dem Übertrag). Das Setzen schreibt Version 2, das Aufheben Version 1, Actor `UserInBb`. `apply`: zum Übertrag ohne Kategorie und ohne Split, `TransferAccountId` gesetzt, `TransferEntryId` = `CounterpartEntryId` (die im selben Schritt angelegte oder verschobene andere Seite in BB, **Gegenbuchung in BB**; ohne sie leer, dann verknüpft der Spiegel YNABs Gegenbuchung), `PayeeBeforeTransfer` nur aus einer Buchung, die noch kein Übertrag war; zurück mit Kategorie, Payee aus BB (ohne Payee davor „ohne Payee“, ledger-g6x1m), ohne Ziel und Gegenbuchung; die andere Seite nimmt im selben Schritt `TransferCounterpartRemovedInBb` weg. Historien-Sätze: "In BB zum Übertrag gemacht: Übertrag → <Konto>", "Übertrags-Ziel in BB geändert: Übertrag → <Konto>", "Übertrag in BB aufgehoben: Kategorie <Name>". Ein gescheiterter Push schreibt `EntryCategorizationWriteBackFailed` mit dem optionalen Feld `BaselineTransferAccountId` (das Ziel, das YNAB vermutlich noch hat; nur geschrieben, wenn gesetzt, Version 1 bleibt lesbar). Bei offenem Fehlschlag vergleicht `observe` dann zusätzlich das Übertrags-Ziel, sobald die Baseline ein Ziel trägt oder der BB-Stand ein in BB gesetzter Übertrag ist; sonst bleibt der Kategorie-Vergleich wie bisher. Ohne YNAB-Ziel (ledger-h5d2n; in der Produktion sind Token und Budget eingerichtet, der Fall ohne YNAB-Ziel hat dort bis Etappe 4 Punkt 7 (Schalter „ohne YNAB“) keinen Aufrufer) schreibt kein Befehl diese beiden Ereignisse: Neue Buchung mit einem Konto als Ziel, `setEntryTransfer` und die Kategorie auf einem Übertrag (`setEntryCategory`) lehnen ab, bis ledger-n2c7d (die Gegenbuchung in BB legt BB seit ledger-g6x1m mit YNAB-Ziel an).

Unter `## Key commands`, *KategorieÄndern*:

- *KategorieÄndern*: `Ledger.CommandHandlers.setEntryCategory` (eine Buchung, `YnabCategoryId option`, `None` heißt ohne Kategorie) und `retryCategorizationWriteBack` (ADR 0055, `ledger-k2rbn`). Reihenfolge wie beim Prüfvermerk: erst `EntryRecategorized` per `appendAndApply`, dann der Push (`YnabClient.updateCategory`, PUT mit nur `category_id`). Abgelehnt werden (Fehler, kein Ereignis): unbekannte oder in YNAB gelöschte Buchung, Split-Buchung, unbekannte Kategorie-Id, eine Buchung, deren offener Fehlschlag noch einen Split als Baseline trägt (ADR 0059 Punkt 3). Ziel gleich Ist (`categorizationIdentity`): kein Ereignis, kein Push, `CategoryUnchanged`. Das Rückgängig an der Bestätigung am Feld (nach dem Schließen des Details in der Leiste) ist derselbe Befehl mit `Previous` aus der Antwort. Bei einem Übertrag zwischen Budget-Konten (ohne Kategorie, ohne Split-Zeilen) ist der Befehl seit ledger-qvjvs der Weg zurück zur normalen Buchung (`clearTransfer`, ADR 0089): `EntryTransferTargetClearedInBb`, dann der PUT mit `category_id`, `payee_id` = null und `payee_name` = Payee aus BB vor dem Übertrag (`Entry.PayeeBeforeTransfer`), ohne ihn `null` („ohne Payee“, ledger-g6x1m, ADR 0089 Punkt 3 fällt); im selben Anhängen nimmt `TransferCounterpartRemovedInBb` (`TransferCleared`) die andere Seite weg, an jeder der beiden Seiten eines Übertrags. Die Antwort nennt das Ziel davor (`PreviousTransferAccountId`). Abgelehnt werden dabei eine andere Seite, die ein Bankimport ist (`transferPartnerBankImportReason`, R1), eine nicht mit YNAB verknüpfte Buchung (`transferNotLinkedReason`) und ein Übertrag, dessen andere Seite und Payee davor BB nicht kennt (`transferUnknownPayeeReason`: "BB kennt den Payee vor dem Übertrag nicht, bitte in YNAB ändern"). Läuft unter der Schreib-Sperre.

Unter `## Key commands`, *PushErneutSenden*:

- *PushErneutSenden*: `Ledger.CommandHandlers.retryPushToYnab` (ledger-cks06), API `LedgerApi.retryPushToYnab: Guid -> Async<Result<PushToYnabWriteBack, string>>`. "Erneut senden" am Hinweis "Noch nicht in YNAB": lädt die Buchung und pusht sie über den injizierten Einzel-Push (`EntryPush`, in `Server.Api.entryPushWith` über `YnabClient.createTransactionOn`). Ein Comdirect-Import geht ohne Spiegel und mit seiner `import_id`. Eine in BB erfasste Buchung lässt vorher außerhalb der Sperre den Spiegel laufen (`runMirrorNow`, live `Ledger.CommandHandlers.mirrorYnabBudget`, ledger-ay81j): scheitert er, liefert der Befehl `Error retryMirrorUnavailableText`, ohne Push und ohne Ereignis; verknüpft er die Buchung als **Offene Erfassung**, liefert er `Ok PushToYnabSent` ohne Push; sonst geht genau ein Push ohne `import_id` hinaus, auch bei einer alten `BB:`-Verknüpfung. Eine Buchung ohne Kategorie und ohne Split mit Übertrags-Ziel (`EntryPushPlan.TransferAccountId`, ledger-at63w) geht wieder als Übertrag hinaus: `payee_id` ist die Übertrags-Payee aus dem letzten `EntryTransferTargetSetInBb` mit diesem Ziel im Log (`transferPayeeIdFor`), ohne `category_id` und ohne `payee_name`. Findet sich keine, geht nichts hinaus und der Push scheitert mit dem Satz `transferPayeeUnknownReason` ("Für das Übertrags-Ziel kennt BB keinen Übertrags-Payee"), der als Grund in `EntryPushToYnabFailed` steht. Abgelehnt ohne Push (`Error`) wird eine unbekannte, in YNAB gelöschte oder schon verknüpfte Buchung und eine **Gegenbuchung in BB**, die auf YNABs wartet (`retryCounterpartAwaitsText`, ledger-g6x1m), diese auch ohne Spiegel-Lauf. Erfolg schreibt `EntryLinkedToYnab` (Actor `UserInBb`), stößt den Spiegel an und liefert `PushToYnabSent`. Ein Fehlschlag schreibt `EntryPushToYnabFailed` (Actor `UserInBb`, neuer Grund und Zeitpunkt ersetzen den alten) und liefert `PushToYnabFailed reason`. Kein Rollback, die Buchung bleibt unverknüpft stehen. Läuft unter der Schreib-Sperre, der Spiegel-Auslöser erst nach der Freigabe (ledger-kfd5m). Was hinausgeht, baut die reine Funktion `planEntryPush` (ledger-bk3q8).

Unter `## Key commands`, *ÜbertragSetzen*:

- *ÜbertragSetzen*: `Ledger.CommandHandlers.setEntryTransfer` (eine Buchung, `YnabAccountId`, ledger-qvjvs), API `setEntryTransfer` (Validierung `Server.Validation.validateTransferRequest`). Das Ziel prüft der Befehl gegen die Kassenbuch-Konten (`loadTransferAccounts`: `ledger_accounts` mit der `transfer_payee_id` aus dem Spiegel, ohne YNAB-Aufruf, ledger-a7k4t); Werkzeuge als Port `TransferWriteTools`: `Push` (`YnabClient.updateTransfer`) und `FetchPayees` (`YnabClient.getPayees`, nur für ein offenes Ziel ohne gespeicherte Payee). Abgelehnt werden (Fehler, kein Ereignis, kein PUT): unbekannte oder in YNAB gelöschte Buchung, Split-Buchung oder Split-Baseline im offenen Fehlschlag (wie `setEntryCategory`), nicht mit YNAB verknüpft, das eigene Konto, ein Konto, das in `ledger_accounts` fehlt oder geschlossen ist („Das Zielkonto ist kein offenes Budget-Konto“), ein Konto, für das weder `ledger_accounts` noch YNABs Payee-Liste eine Übertrags-Payee kennt. Ziel gleich Ist: `CategoryUnchanged`. Ist die andere Seite ein Bankimport, lehnt der Befehl ab (`transferPartnerBankImportReason`, R1, ledger-g6x1m). Sonst zuerst `EntryTransferTargetSetInBb` (Version 2) und im selben Anhängen die andere Seite (`targetPairEvents`, ledger-g6x1m): war die Buchung noch kein Übertrag, legt BB die Gegenbuchung im Kassenbuch-Konto des Ziels an (`TransferCounterpartAddedInBb`); kennt BB die andere Seite, verschiebt `TransferCounterpartMovedInBb` sie dorthin; ein Übertrag, dessen andere Seite BB nicht kennt, bleibt ohne. Dann der PUT mit `payee_id` = `transfer_payee_id` des Ziels und ohne `category_id` (`TransferWrite.MakeTransfer`; ein 200 ohne `transfer_account_id` gilt als Fehlschlag). Der Weg zurück läuft über `setEntryCategory`: bei einem Übertrag zwischen Budget-Konten schreibt es `EntryTransferTargetClearedInBb` und sendet `category_id`, `payee_id` = null und `payee_name` = Payee aus BB (`TransferWrite.BackToCategory`); `setEntryCategory` lehnt einen solchen Übertrag damit nicht mehr ab. "Erneut senden" (`retryCategorizationOrSplitWriteBack`) sendet bei einem Übertrags-Fehlschlag den BB-Stand über dieselben Wege. Beide laufen unter der Schreib-Sperre. Nach erfolgreichem PUT stößt `setEntryTransfer` den Spiegel an (Port `triggerMirror`, live `triggerMirrorInBackground` im Endpoint, F4, ledger-g6x1m), nach der Freigabe; nicht bei gescheitertem PUT und nicht bei unverändertem Ziel. Ohne YNAB-Ziel (ledger-h5d2n; in der Produktion sind Token und Budget eingerichtet, der Fall ohne YNAB-Ziel hat dort bis Etappe 4 Punkt 7 (Schalter „ohne YNAB“) keinen Aufrufer) sind die Werkzeuge `None` (`TransferWriteTools option`): der Befehl lehnt nach den Sperren der Buchung ohne Ereignis und ohne Fehlschlag ab („Ein Übertrag lässt sich ohne YNAB noch nicht setzen.“, vor Verknüpfung, Ziel-Prüfung und Payee-Rückfall), der Weg zurück über `setEntryCategory` mit „Ein Übertrag lässt sich ohne YNAB noch nicht aufheben.“, beides bis ledger-n2c7d.

Unter `## Key commands`, *ErfassteBuchungVerwerfen*:

- *ErfassteBuchungVerwerfen*: `Ledger.CommandHandlers.discardCapturedBooking` (ledger-at63w), API `discardCapturedBooking` über `Server.Api.discardCapturedBookingWith`: mit YNAB-Ziel unter der Schreib-Sperre das YNAB-DELETE (`YnabClient.deleteTransaction`), danach `EntryDiscardedInBb`, bei einem Übertrag im selben Anhängen `TransferCounterpartRemovedInBb` (`PartnerDiscarded`) an der anderen Seite (ledger-g6x1m); Ablehnung ohne Aufruf und ohne Ereignis, als erster Zweig für eine wartende Buchung (`possibleDuplicateLockedText`, ledger-vfr4h), sonst für eine nicht in BB erfasste, nicht verknüpfte, gelöschte oder abgeglichene Buchung. Nach Erfolg stößt der Befehl den Spiegel an. Ohne YNAB-Ziel (`deleteInYnab = None`, ledger-t8k2h; ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7, Schalter „ohne YNAB“) ohne Verknüpfungszwang, ohne Aufruf und ohne Spiegel `EntryDiscardedInBb` mit `None`; zusätzlich abgelehnt werden ein offener Ersatz (`replacementPendingWithoutYnabReason`) und eine Buchung mit Übertrag (`discardTransferWithoutYnabReason`, bis ledger-n2c7d).

Unter `## Key commands`, *BuchungLöschen* / *GelöschteBuchungWiederherstellen*:

- *BuchungLöschen* / *GelöschteBuchungWiederherstellen*: `Ledger.CommandHandlers.deleteEntry` und `restoreDeletedEntry` (ledger-z6sya, ADR 0092), API `deleteEntry` und `restoreDeletedEntry` über `Server.Api.deleteEntryWith` und `restoreDeletedEntryWith` (Ports `EntryDeletionPorts`, live `YnabClient.deleteTransaction` und `YnabClient.createReplacement`; YNAB-Ziel über `YnabTarget.readWith`, ledger-t8k2h). Löschen: mit YNAB-Ziel unter der Schreib-Sperre das YNAB-DELETE, danach `EntryDeletedInBb`, bei einem Übertrag im selben Anhängen `TransferCounterpartRemovedInBb` (`PartnerDeleted`) an der anderen Seite, auch an einem Bankimport (ledger-g6x1m, F3; kein zweites DELETE, YNAB löscht sie mit); Ablehnung ohne Aufruf und ohne Ereignis für abgeglichene, schon gelöschte und nicht verknüpfte Buchungen und bei offenem Ersatz (`replacementPendingText`). Wiederherstellen: mit YNAB-Ziel unter der Schreib-Sperre der POST aus dem letzten noch offenen `EntryDeletedInBb` (`restoreRequestOf`), danach `EntryRestoredInBb`; eine mit weggenommene andere Seite bleibt weggenommen, YNABs neue Gegenbuchung bringt der Spiegel als neue Buchung (Zurückholen erst mit ledger-r8b3k); trägt das Lösch-Ereignis keine YNAB-Id, nur `EntryRestoredInBb` ohne POST und ohne Spiegel-Auslöser (ein solches Lösch-Ereignis entsteht in der Produktion heute nicht, weil dort nur mit YNAB-Ziel gelöscht wird); Ablehnung ohne Aufruf, als erster Zweig für eine wartende Buchung (`possibleDuplicateLockedText`, ledger-vfr4h), sonst wenn die Buchung nicht in BB gelöscht ist. Nach Erfolg stößt Löschen mit YNAB-Ziel den Spiegel an, Wiederherstellen nur, wenn ein POST hinausging. Ohne YNAB-Ziel (Port `None`; ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7, Schalter „ohne YNAB“) ohne Verknüpfungszwang, ohne Aufruf und ohne Spiegel: `EntryDeletedInBb` mit `None` (bei halbem Split-Ersatz mit der in YNAB schon gelöschten Id), `EntryRestoredInBb` mit `None`/`None`; zusätzlich abgelehnt werden eine Buchung mit Übertrag (`deleteTransferWithoutYnabReason`, `restoreTransferWithoutYnabReason`, bis ledger-n2c7d), und ein offener Ersatz lehnt Löschen und Wiederherstellen mit `replacementPendingWithoutYnabReason` ab.

Unter `## Ereignisse`, **Entscheidungen**, den Eintrag `EntryTransferTargetSetInBb` (sieben Zeilen) ersetzen durch:

- `EntryTransferTargetSetInBb`: Roman hat in BB eine Buchung zum Übertrag auf ein anderes Budget-Konto gemacht oder ihr Ziel gewechselt (ledger-qvjvs),
  oder "Neue Buchung" bucht auf ein Konto als Ziel (ledger-at63w, im selben Schritt hinter `CashExpenseAdded`). Payload `OldCategory`, `OldPayee`,
  `OldTransferAccountId` (Optionen), `NewTransferAccountId`, `NewTransferAccountName`, `TransferPayeeId` (die `transfer_payee_id` des Ziels, die der
  Push braucht, seit Version 2 eine Option), `NewPayee` ("Transfer : <Kontoname>", wie YNAB den Payee eines Übertrags nennt), `CounterpartEntryId`
  (seit ledger-g6x1m, Version 2: die andere Seite in BB, angelegt mit `TransferCounterpartAddedInBb` oder verschoben mit `TransferCounterpartMovedInBb`
  im selben Anhängen; `None`, wenn BB sie nicht kennt). Geschrieben wird Version 2; Version 1 liest sich mit `CounterpartEntryId = None` und der
  Übertrags-Payee als `Some`. Actor `UserInBb`. `apply`: ohne Kategorie und ohne Split, `TransferAccountId` gesetzt, `TransferEntryId` =
  `CounterpartEntryId` (ohne andere Seite leer, dann verknüpft der Spiegel YNABs Gegenbuchung), Payee `NewPayee`; `PayeeBeforeTransfer` wird der
  bisherige Payee, wenn die Buchung noch kein Übertrag war, ein Zielwechsel behält ihn. Historien-Sätze: "In BB zum Übertrag gemacht: Übertrag →
  <Konto>" (ohne altes Ziel), "Übertrags-Ziel in BB geändert: Übertrag → <Konto>".

Unter `## Ereignisse`, **Entscheidungen**, den Eintrag `EntryTransferTargetClearedInBb` (fünf Zeilen) ersetzen durch:

- `EntryTransferTargetClearedInBb`: Roman hat einen Übertrag wieder zur normalen Buchung gemacht (ledger-qvjvs, über `setEntryCategory`; seit
  ledger-g6x1m an jeder Seite eines Übertrags, dessen andere Seite BB kennt). Payload `OldTransferAccountId`, `NewCategory` (Option, `None` für ohne
  Kategorie), `OldPayee`, `NewPayee` (der Payee aus BB vor dem Übertrag, ohne ihn `None`, „ohne Payee“). Schema-Version 1, Actor `UserInBb`. `apply`:
  Kategorie `NewCategory`, ohne Split, ohne Übertrags-Ziel und Gegenbuchung, Payee `NewPayee`, `PayeeBeforeTransfer` leer. Im selben Anhängen nimmt
  `TransferCounterpartRemovedInBb` die andere Seite weg. Historien-Sätze: "Übertrag in BB aufgehoben: Kategorie <Name>", "Übertrag in BB aufgehoben:
  ohne Kategorie".

Unter `## Ereignisse`, **Entscheidungen**, direkt hinter `EntryTransferTargetClearedInBb` neu:

- `TransferCounterpartAddedInBb`: BB hat die Gegenbuchung eines Übertrags selbst angelegt (ledger-g6x1m, ADR 0113), im selben Anhängen wie `EntryTransferTargetSetInBb` an der Partnerseite. Entstehungs-Ereignis (`isCreationEvent`). Payload `AccountId` (Kassenbuch-Konto des Ziels), `PartnerEntryId`, `PartnerYnabAccountId` (wird `TransferAccountId`), `PartnerAccountName`, `Date`, `Amount` (Gegenbetrag), `Payee` („Transfer : <Konto der Partnerseite>“), `Memo`, `Cleared` (`Uncleared`), `Approved` (`true`). Schema-Version 1, Actor `UserInBb`. `apply`: neue Buchung ohne Kategorie, Split und Flag, `TransferEntryId` = Partnerseite, `LinkedToYnab = false`, `AwaitsCounterpartLink = true`. `linksFrom`: nichts. Historien-Satz „In BB als Gegenbuchung angelegt: Übertrag mit <Konto>“, Betrag in der Spalte.
- `TransferCounterpartRemovedInBb`: BB hat die andere Seite eines Übertrags weggenommen, weil Roman an der Partnerseite gelöscht, verworfen oder den Übertrag aufgehoben hat (ledger-g6x1m). Payload `PartnerEntryId`, `Reason` (`PartnerDeleted` | `PartnerDiscarded` | `TransferCleared`), `Amount` und `Date` für die Historie. Schema-Version 1, Actor `UserInBb`. `apply`: `DeletedInYnab = true` (die Seite gilt als gelöscht, eine spätere Lösch-Beobachtung ändert nichts). Wiederherstellen an dieser Seite lehnt ab, weil sie kein `EntryDeletedInBb` trägt.
- `TransferCounterpartMovedInBb`: BB hat die andere Seite eines Übertrags ins Kassenbuch-Konto des neuen Ziels verschoben, weil Roman an der Partnerseite das Ziel gewechselt hat (ledger-g6x1m; YNAB verschiebt sie mit derselben Id, Probelauf ledger-q5p0v). Payload `PartnerEntryId`, `OldAccountId`, `NewAccountId`, `NewAccountName`. Schema-Version 1, Actor `UserInBb`. `apply`: `AccountId = NewAccountId`, Verknüpfung, Gegenkonto und alles andere bleiben. Historien-Satz „In BB verschoben nach <Konto>: Ziel an der anderen Seite gewechselt“.

Unter `## Ereignisse`, Absatz **Entstehung:** (erste Zeile):

**Entstehung:** Eine Buchung entsteht mit genau einem von `EntryObservedInYnab`, `EntryImportedFromComdirect`, `EntryImportedFromIng`, `CashExpenseAdded`, `TransferCounterpartAddedInBb` (ledger-g6x1m). Ein zweites Entstehungs-Ereignis auf

Unter `## Ereignisse`, Absatz **Verknüpfung:** ersetzen durch:

**Verknüpfung:** `EntryLinkedToYnab` (Payload: YNAB-Transaction-Id). Die YNAB-Id ist
bekannt geworden, aus der Push-Antwort (Actor `ComdirectImport`, `IngImport`, `QuickAdd` bzw. `Bob`, beim erneuten Senden aus dem Detail `UserInBb`) oder vom
Spiegel über die ImportId, als offene Erfassung oder als Gegenbuchung aus BB (Actor `YnabMirror`, ADR 0021, ledger-ay81j, ledger-g6x1m). Setzt `Entry.LinkedToYnab`, löst einen offenen `Entry.PushToYnabFailure` auf und beendet `Entry.AwaitsCounterpartLink`; die
Verknüpfung selbst liegt in der Fremd-Id-Tabelle (ADR 0015). Ob ein Aufruf auf eine
bereits verknüpfte Buchung ein Fehler oder still idempotent ist, entscheidet der Aufrufer
(`appendAndApply`-Fassade), nicht `apply`.

Unter `## Ereignisse`, Absatz **Übertrags-Verknüpfung:** am Ende ergänzen (voller neuer Wortlaut):

**Übertrags-Verknüpfung:** Die Buchung-zu-Buchung-Verknüpfung aus ADR 0015 entsteht
nicht beim Entstehungs-Ereignis. `EntryObservedInYnab` trägt nur YNABs Fremd-Ids
(`TransferAccountId`, `TransferYnabTransactionId`), und die Gegenbuchung ist beim ersten
Sehen oft noch nicht angelegt. Aufgelöst wird sie im Spiegel-Lauf, nachdem die
Beobachtung geschrieben ist: findet der Lookup die Gegenseite, schreibt der Lauf
`EntryTransferCounterpartObservedInYnab` für beide Buchungen, sonst nichts. Zeigt eine
Seite bereits auf die andere, entsteht kein weiteres Ereignis (Idempotenz wie bei allen
Beobachtungen: unveränderte Daten ergeben kein Ereignis). `apply` selbst setzt das Feld
ohne Rückfrage auf den Wert der Payload: eine spätere Umverknüpfung ist in YNAB möglich
und darf keinen Lauf abbrechen. Laut abgelehnt wird nur die Verknüpfung einer Buchung
mit sich selbst, die in keinem gültigen Log vorkommt. Der Spiegel-Lauf baut ein solches
Ereignis inzwischen gar nicht erst (ledger-v5hkt): `linkTransferCounterpart` prüft die
aufgelöste Gegenbuchungs-Id vor dem Bau des Ereignisses, überspringt den Selbstbezug wie
den Fall „Gegenbuchung nicht gefunden“ (kein Ereignis, kein abgebrochener Lauf),
schreibt eine Warnzeile über `printfn` und läuft weiter; der `invalidOp` daneben deckt
seitdem nur noch einen Programmierfehler im Erzeuger ab, keinen Datenfehler mehr. Das
Aufheben eines Übertrags in YNAB ist heute nicht modelliert: die Verknüpfung bleibt dann
stehen, bis die zusammengefasste Übertrags-Sicht in v2 kommt.
Seit ledger-g6x1m entsteht die Verknüpfung bei einem in BB gesetzten Übertrag schon beim Setzen: die Gegenbuchung in BB
und die Seite zeigen gegenseitig aufeinander, der Spiegel verknüpft YNABs Gegenbuchung mit der Gegenbuchung in BB
(**Gegenbuchung aus BB (Match-Stufe)**), und `linkTransferCounterpart` findet beide Seiten schon verknüpft (kein Ereignis).

Unter `## Ubiquitous language` der README **ynab-sync** am Ende anhängen (eigenes Delta war im Format nicht vorgesehen,
der Block `README_DELTA` trägt nur die ledger-README; geprüft mit `npm run check:readme-delta -- --bc ynab-sync`, Exit 0):

- **Gegenbuchung beim Übertrags-Push** (ledger-g6x1m, ADR 0113, ADR 0112 Punkt 5): ein PUT oder POST mit Übertrags-Payee geht nur für die Seite hinaus, an der Roman in BB handelt; die andere Seite legt YNAB selbst an (Gegenbetrag, Datum und Memo der Quelle, Payee „Transfer : <Konto>“, `uncleared`, `approved`, ohne Flag und ohne `import_id`, Probelauf ledger-q5p0v). BB hat sie im Kassenbuch schon angelegt und pusht sie nie; der Spiegel verknüpft YNABs Gegenbuchung über `transfer_transaction_id` mit ihr (Stufe „Gegenbuchung aus BB“ im `ledger`). Ein Zielwechsel per PUT verschiebt die andere Seite in YNAB mit derselben Id ins neue Konto, Aufheben (PUT mit `category_id`) und DELETE nehmen sie mit; BB schickt an die andere Seite keinen zweiten Aufruf (YNAB antwortet 404). Ein Memo-PUT an einer Seite ändert in YNAB beide Seiten.

Ganz nachlesen (Liste des Gates): *BuchungÜbernehmen* passt; *BuchungÄndern* passt; *PrüfvermerkSetzen* passt;
*KategorieÄndern* nachgezogen (oben); *SplitSetzen* passt; *KategorieFürAuswahlSetzen* passt (die Sammelaktion überspringt
Überträge wie bisher); *PushErneutSenden* nachgezogen (oben); *Lesen für eine Auswahl* passt; *BuchungErfassen* passt (das
Anlegen der Gegenbuchung steht unter **Buchung erfassen (Neue Buchung)** im Delta); *BuchungLöschen* nachgezogen (oben);
*BetragSetzen* passt (Betrag folgt unverändert erst nach erfolgreichem Update); *PayeeÄndern* passt; *WartendeÜbernehmen*
passt; Ereignisse `EntryImportedFromIng` passt; `EntryCategorizationWriteBackFailed` passt. Dazu von Hand gesucht nach
„bis ledger-g6x1m“, „YNAB entfernt die Gegenbuchung“, „kennt BB diesen Payee nicht“, „der Spiegel verknüpft die neue
Gegenbuchung“, „YNAB löscht die Gegenbuchung mit“: jede Stelle steht im Delta oder oben. Kein `--keep`.

### ADR-Nachträge

An ADR 0016 anhängen:

## Nachtrag 2026-12-07 (ledger-g6x1m)
Ein Übertrag ist im Kassenbuch ein Paar gleichrangiger Buchungen in zwei Konten (ADR 0113). Die Gegenbuchung eines in BB
gesetzten Übertrags legt BB selbst im Kassenbuch-Konto des Ziels an (`TransferCounterpartAddedInBb`); das Ziel löst BB über
`ledger_accounts` auf (Konto mit `YnabMirrored` auf das Ziel). Ziel wechseln verschiebt die andere Seite in das Kassenbuch-Konto
des neuen Ziels (`TransferCounterpartMovedInBb`); eine Buchung wechselt damit erstmals durch eine Entscheidung in BB das Konto,
bisher nur durch eine Beobachtung aus YNAB. Ein BB-eigenes Konto ist weiter kein Übertragsziel.

An ADR 0089 anhängen:

## Nachtrag 2026-12-07 (ledger-g6x1m)
Punkt 3 fällt (Roman, F3 und R1, 2026-12-07): Kennt BB die andere Seite eines Übertrags, geht der Weg zurück an jeder der
beiden Seiten, auch ohne Payee vor dem Übertrag; die Buchung wird dann „ohne Payee“ (`NewPayee = None`, PUT mit
`category_id`, `payee_id` und `payee_name` null), und BB nimmt die andere Seite im selben Schritt weg
(`TransferCounterpartRemovedInBb`). Ist die andere Seite ein Bankimport, lehnt BB ab („Die andere Seite ist ein Bankimport.
Ziel und Kategorie bitte dort ändern.“). Nur ohne bekannte andere Seite und ohne Payee davor bleibt die Ablehnung „BB kennt
den Payee vor dem Übertrag nicht, bitte in YNAB ändern“. `EntryTransferTargetSetInBb` schreibt Version 2 mit
`CounterpartEntryId` und `TransferPayeeId` als Option; Version 1 bleibt lesbar. Das Setzen legt die Gegenbuchung in BB an,
ein Zielwechsel verschiebt sie (ADR 0113). Ohne YNAB-Ziel lehnen Setzen und Aufheben weiter ab, bis ledger-n2c7d.

An ADR 0112 anhängen:

## Nachtrag 2026-12-07 (ledger-g6x1m)
Punkt 5 ist mit YNAB-Ziel gebaut (ADR 0113): BB legt die Gegenbuchung beim Setzen und bei „Neue Buchung“ als Übertrag
selbst an, pusht sie nie, und der Spiegel verknüpft YNABs Gegenbuchung über die vierte Match-Stufe „Gegenbuchung aus BB“.
Nachgeführt werden Ziel wechseln (die andere Seite wird verschoben, YNAB behält die Id, Probelauf ledger-q5p0v), Aufheben,
Löschen, Verwerfen und das Memo, an jeder der beiden Seiten; der Betrag wie bisher nach erfolgreichem Update. Mit YNAB-Ziel
geht genau ein Aufruf an die Seite, an der Roman handelt. Wiederherstellen folgt mit ledger-r8b3k, der Fall ohne YNAB-Ziel
mit ledger-n2c7d, Übertragszeilen im Split mit ledger-s2f8v. Die Ausnahme von Punkt 2 („mit YNAB-Ziel bleibt jeder
Schreibweg unverändert“) umfasst damit auch R1 (Ziel wechseln und Aufheben lehnen ab, wenn die andere Seite ein Bankimport
ist) und F4 (`setEntryTransfer` stößt nach erfolgreichem PUT den Spiegel an).
