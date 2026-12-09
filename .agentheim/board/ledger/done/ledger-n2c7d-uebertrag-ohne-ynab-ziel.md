---
id: ledger-n2c7d
title: "Überträge ohne YNAB-Ziel: BB führt beide Seiten allein, die Ablehnungen „ohne YNAB noch nicht“ fallen bis auf Wiederherstellen"
status: done
type: feature
context: ledger
created: 2026-12-07
completed:
depends_on: [ledger-g6x1m]
blocks: [ledger-w4r8t, ledger-s2f8v]
tags: [etappe-4, ohne-ynab, uebertrag, gegenbuchung, server]
related_adrs: ["0112", "0016", "0021", "0089", "0091", "0092", "0106", "0113"]
related_research: ["ledger-gegenbuchung-in-bb-taktisches-modell-2026-12-07"]
prior_art: [ledger-a7k4t, ledger-h5d2n]
---

## Why
Etappe 4 Punkt 4 (ADR 0112). Seit ledger-p4n7c, ledger-t8k2h und ledger-h5d2n lehnt ohne YNAB-Ziel alles ab, was einen
ganzen Übertrag anfasst, weil die Gegenbuchung fehlte. Mit ledger-g6x1m führt BB beide Seiten selbst.
Diese Task hebt die Ablehnungen auf, bis auf Wiederherstellen (ledger-w4r8t).

## What
- Ohne YNAB-Ziel schreiben Übertrag setzen, Ziel wechseln, Aufheben, Betrag ändern, „Neue Buchung“ als Übertrag,
  Verwerfen und Löschen die Ereignisse beider Seiten in einem Anhängen, ohne YNAB-Aufruf, ohne Fehlschlag, ohne
  Spiegel-Auslöser. Der Betrag der anderen Seite folgt im selben Anhängen. Es entstehen keine neuen Ereignisarten und
  keine neuen Ereignis-Versionen: die Paar-Ereignisse aus ledger-g6x1m (`transferPairEvents`) reichen.
- Die Sätze `transferTargetWithoutYnabReason`, `transferClearWithoutYnabReason`, `amountTransferWithoutYnabReason`,
  `bookingTransferWithoutYnabReason`, `discardTransferWithoutYnabReason` und `deleteTransferWithoutYnabReason`
  entfallen für ganze Überträge. `restoreTransferWithoutYnabReason` bleibt bis ledger-w4r8t.
- Ziel-Auflösung (Roman, 2026-12-09): Ohne Ziel löst BB das Zielkonto nur aus der eigenen Kontenliste auf
  (`Ledger.Persistence.loadAccounts`), ohne YNABs Payee-Liste. Schlüssel des Ziels bleibt die YNAB-Konto-Id, wie in
  Ereignissen, Vertrag und Client; der Umstieg auf BBs Konto-Id gehört zu „Konto anlegen ohne YNAB“. Ein unbekanntes
  oder geschlossenes Ziel und das eigene Konto lehnen mit festem Satz am Feld ab.
- Wartemarke (Roman, 2026-12-09): `TransferCounterpartAddedInBb` und sein Fold bleiben unverändert, auch
  `AwaitsCounterpartLink`. Ohne Ziel hat die Marke keine sichtbare Folge; ein Test belegt das. Sie fällt beim Rückbau
  mit dem Spiegel weg.
- Bauweise (Roman, 2026-12-09): Der Weg ohne Ziel ist ein eigener Zweig neben dem Weg mit Ziel. Der Code des Wegs mit
  Ziel (PUT, `resolveTransferTarget` über YNABs Payees, Spiegel-Auslöser, Fehlschlag-Ereignisse) wird nicht umgebaut
  und nicht mit dem neuen Zweig verschränkt, damit der Rückbau am Schalter Zweige löscht statt umzubauen. Gemeinsam
  genutzt werden nur reine Funktionen, die schon heute beide Fälle tragen.
- Kennt BB die andere Seite nicht (Alt-Übertrag ohne Verweis), lehnen Ziel wechseln, Aufheben, Betrag ändern, Löschen
  und Verwerfen ohne Ziel mit festem Satz ab.
- R1 gilt auch ohne Ziel. Übertragszeilen im Split lehnen weiter ab (ledger-s2f8v).
- Mit YNAB-Ziel ändert sich nichts.

## Acceptance criteria
- [ ] GIVEN kein YNAB-Ziel, WHEN Roman an einer Seite einen Übertrag setzt, das Ziel wechselt, aufhebt, löscht,
      verwirft, den Betrag ändert oder eine neue Buchung als Übertrag erfasst, THEN schreibt BB die Ereignisse beider
      Seiten in einem Schritt, ohne YNAB-Aufruf, ohne Fehlschlag, ohne Spiegel-Auslöser; die Salden beider Konten
      stimmen sofort. Je Weg ein Test an beiden Seiten des Paars, wo der Weg an beiden Seiten geht.
- [ ] GIVEN kein YNAB-Ziel und eine von BB angelegte Gegenbuchung, THEN zeigt ihre Sicht keinen Hinweis „nicht in
      YNAB“ und keinen Fehlschlag (`AwaitsYnab` falsch), und Memo, Prüfvermerk, Betrag und Löschen gehen an ihr.
- [ ] GIVEN kein YNAB-Ziel und ein Ziel, das BB nicht als offenes Konto kennt, oder das eigene Konto, THEN lehnt
      Übertrag setzen mit festem Satz ab, ohne Ereignis und ohne Aufruf von YNAB.
- [ ] GIVEN kein YNAB-Ziel und eine Seite, deren andere Seite BB nicht kennt, THEN lehnen Ziel wechseln, Aufheben,
      Betrag ändern, Löschen und Verwerfen mit festem Satz ab, ohne Ereignis.
- [ ] GIVEN kein YNAB-Ziel und die wegfallende Seite ist ein Bankimport, THEN lehnen Ziel wechseln und Aufheben wie mit
      Ziel ab (R1).
- [ ] GIVEN kein YNAB-Ziel und ein gelöschter Übertrag, THEN lehnt Wiederherstellen weiter mit
      `restoreTransferWithoutYnabReason` ab (bis ledger-w4r8t).
- [ ] Übertragszeilen im Split lehnen weiter ab.
- [ ] Mit YNAB-Ziel ändert sich nichts: bestehende Tests nur im Aufbau geändert, der Diff berührt die Zweige mit Ziel
      nicht über das Durchreichen hinaus. Im Outcome steht je Befehl, welche Zeilen am Schalter wegfallen.
- [ ] Keine neue Ereignisart, keine neue Ereignis-Version, kein neues Feld in `src/Shared/`.
- [ ] README ledger nachgezogen, jeder Satz zum Fall ohne Ziel mit „ohne Aufrufer in der Produktion bis Etappe 4
      Punkt 7“. Nachträge in ADR 0112 und ADR 0113.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Verfeinert am 2026-12-09 mit Roman. Maßstab: keine zusätzliche Komplexität für YNAB, das am Schalter zurückgebaut
  wird. Geschnitten: Wiederherstellen ohne Ziel ist ledger-w4r8t. Die Punkte „Offen fürs Verfeinern“ unten sind damit
  entschieden (siehe „What“).
- 2026-12-08 (Roman): Neue Fähigkeiten werden nur noch für den Fall ohne YNAB-Ziel gebaut, mit Ziel bleibt der heutige
  Stand (ADR 0112, Nachtrag 2026-12-08). ledger-r8b3k (Wiederherstellen mit Ziel samt Spiegel-Verknüpfung) ist deshalb
  gestrichen, sein BB-Teil steht hier. Vor dem Promoten verfeinern und an den Zeilen nach ledger-g6x1m nachsehen.
- Am Code nachgesehen am 2026-12-09 (`main` bei 45cb6127, nach ledger-g6x1m und seinem Review-Lauf), noch nicht mit
  Roman verfeinert. Alle Stellen in `src/Server/Ledger/CommandHandlers.fs`, Funktionen per Namen suchen:
  - Ablehnungen ohne Ziel heute: `setEntryTransfer` (`transferTargetWithoutYnabReason`, vor Verknüpfung und
    Ziel-Prüfung), Aufheben im Kategorie-Befehl (`transferClearWithoutYnabReason`), `setEntryAmount`
    (`amountTransferWithoutYnabReason`, wenn `isWholeTransfer`), „Neue Buchung“ (`bookingTransferWithoutYnabReason` bei
    `BookAsTransfer`), Verwerfen (`discardTransferWithoutYnabReason`), `deleteEntry`
    (`deleteTransferWithoutYnabReason`, wenn `touchesTransfer`), `restoreDeletedEntry`
    (`restoreTransferWithoutYnabReason`, wenn die Buchung oder das Lösch-Ereignis einen Übertrag oder eine
    Übertragszeile trägt).
  - Die Paar-Ereignisse sind schon unabhängig von YNAB: `transferPairEvents` in `Domain.fs` (rein) liefert
    `TransferCounterpartAddedInBb`, `TransferCounterpartMovedInBb`, `TransferCounterpartRemovedInBb` und das
    nachgezogene Memo. `deleteEntry` hängt sie im Zweig ohne Ziel schon an (`record None`), nur die Ablehnung davor
    verhindert es.
  - Offen fürs Verfeinern, Ziel-Auflösung: `setEntryTransfer` nimmt das Ziel als `YnabAccountId` und löst es über
    `resolveTransferTarget tools.FetchPayees` auf (YNABs Payee-Liste). Ohne Ziel braucht es eine Auflösung nur aus
    `Ledger.Persistence.loadAccounts`. Ein Konto ohne YNAB-Konto-Id gibt es bis „Konto anlegen ohne YNAB“ nicht; bis
    dahin bleibt die YNAB-Konto-Id der Schlüssel des Ziels.
  - Offen fürs Verfeinern, Wartemarke: `TransferCounterpartAddedInBb` setzt im Fold `AwaitsCounterpartLink = true`
    (`Domain.fs`). Ohne Ziel verknüpft nie ein Spiegel. Heute folgt daraus: `AwaitsYnab` bleibt falsch
    (`QueryHandlers.fs`, weil kein Ziel aktiv ist), „Erneut senden“ lehnt an der Gegenbuchung mit
    `retryCounterpartAwaitsText` ab. Vorschlag: Das Ereignis trägt in einer neuen Version, ob die Gegenbuchung auf eine
    Verknüpfung wartet; Version 1 liest sich als wartend.
  - Wiederherstellen mit Ziel heute, wie in „What“ beschrieben: `restoreRequestOf` schickt den POST mit
    `TransferAccountId` der gelöschten Seite, YNAB legt die andere Seite neu an, der Spiegel bringt sie als neue
    Buchung; die mit weggenommene Seite (`TransferCounterpartRemovedInBb`, Grund `PartnerDeleted`) bleibt in BB
    gelöscht. `EntryRestoredInBb` trägt heute `OldYnabTransactionId`, `NewYnabTransactionId`, `NewImportId`.
  - „Rückgängig“ gibt es nur an der Seite mit `EntryDeletedInBb` (`pendingDeletionIn`). An der mit weggenommenen Seite
    lehnt `restoreDeletedEntry` mit `entryRestoreNotDeletedInBbText` ab.
  - Vorschlag zum Schnitt: Wiederherstellen ohne Ziel (neue Ereignis-Version, neues Ereignis
    `TransferCounterpartRestoredInBb`, Fold, Historie) als eigene Task hinter dieser; bis dahin bleibt
    `restoreTransferWithoutYnabReason` stehen. Die übrigen sieben Wege nutzen nur vorhandene Ereignisse.
- Abgeteilt aus ledger-g6x1m am 2026-12-07 (Teil 3 des Schnitts im Modell). Risiko niedrig, der Fall ohne Ziel hat bis
  Etappe 4 Punkt 7 keinen Aufrufer in der Produktion.
- Aus dem Review-Lauf über ledger-p4n7c: `setEntryAmount` lehnt den Betrag eines ganzen Übertrags ohne YNAB-Ziel ab,
  weil `followTransferCounterpart` nur bei `AmountSent` läuft. Hier: ohne Ziel zieht der Betrag die andere Seite in BB
  nach.
- Bekannt und hingenommen (ADR 0112): Rückweg nach einem Probelauf ohne YNAB (S11 im Modell).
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

## Outcome

Ohne YNAB-Ziel führt BB beide Seiten eines Übertrags allein. Übertrag setzen, Ziel wechseln, Aufheben, Betrag ändern, „Neue Buchung“ als Übertrag, Verwerfen und Löschen schreiben die Ereignisse beider Seiten in einem Anhängen, ohne YNAB-Aufruf, ohne Fehlschlag, ohne Spiegel-Auslöser. Je Befehl ist der Weg ohne Ziel ein eigener Zweig neben dem Weg mit Ziel; der Code mit Ziel ist nicht umgebaut. Gemeinsam genutzt werden nur `transferPairEvents`, `targetPairEvents` (rein), `wholeTransferPartner`, `amountNotChangeableReason` und der Kern `addCashExpenseWith`, der seit ledger-t8k2h beide Fälle trägt. Keine neue Ereignisart, keine neue Ereignis-Version, kein neues Feld in `src/Shared/`. Keine sichtbare UI-Änderung (am Client ist nichts geändert; der Fall ohne Ziel hat bis Etappe 4 Punkt 7 keinen Aufrufer in der Produktion).

Dateien:
- `src/Server/Ledger/CommandHandlers.fs`: neue Zweige `setTransferWithoutYnab` (in `setEntryTransfer`), `clearTransferWithoutYnab` (in `setEntryCategory`), `transferAmountWithoutYnab` (in `setEntryAmount`), `addTransferBookingWithoutYnab` (in `addLedgerBooking`), `removalRefusalWithoutYnab` (in `discardCapturedBooking` und `deleteEntry`, deren Ereignisse samt Wegnehmen der anderen Seite schon seit ledger-g6x1m im Zweig ohne Ziel standen). Neuer Satz `transferPartnerUnknownReason` („BB kennt die andere Seite dieses Übertrags nicht.“). Entfallen: `transferTargetWithoutYnabReason`, `transferClearWithoutYnabReason`, `amountTransferWithoutYnabReason`, `bookingTransferWithoutYnabReason`. `discardTransferWithoutYnabReason` und `deleteTransferWithoutYnabReason` gelten nur noch für Übertragszeilen im Split (bis ledger-s2f8v), `restoreTransferWithoutYnabReason` unverändert (bis ledger-w4r8t).
- `src/Server/Validation.fs`: `checkTransferTargetInLedger` (rein): Ziel nur gegen `Ledger.Persistence.loadAccounts`, ohne Übertrags-Payee; eigenes Konto „Ein Übertrag auf das eigene Konto geht nicht“, unbekannt oder geschlossen „Das Zielkonto ist kein offenes Budget-Konto“ (dieselben festen Sätze wie mit Ziel). Schlüssel bleibt die YNAB-Konto-Id.
- `src/Server/Api.fs`, `src/Server/Ledger/Events.fs`: nur Kommentare nachgezogen.
- Tests: neu `src/Tests/LedgerTransferPairWithoutYnabTests.fs` (13 Fälle, eingetragen in `src/Tests/Tests.fsproj`). Umgestellt, weil sich das Verhalten ohne Ziel absichtlich ändert (Regressionsabsicht jeweils erhalten, im Kommentar genannt): `LedgerTransferTests` „ohne YNAB-Ziel: Übertrag gesetzt ohne Fehlschlag …“ (ledger-h5d2n: kein Fehlschlag), `LedgerCategoryChangeTests` „… Übertrag ohne bekannte andere Seite abgelehnt, kein Ereignis“ (Review ledger-p4n7c: kein Ereignis, kein Fehlschlag), `LedgerAmountTests` „ohne YNAB-Ziel: Betrag eines ganzen Übertrags an jeder Seite, die andere folgt im selben Schritt“ (Review ledger-p4n7c: Paar ausgeglichen, jetzt an einem Paar aus YNAB), `LedgerBookingCaptureTests` „API-Adapter ohne YNAB-Ziel: Neue Buchung als Übertrag steht mit Gegenbuchung …“ (Push, Payees, Kategorien, Spiegel werfen) und „… lehnt Rückgängig eine Aufteilung mit Übertragszeile ab“ (der Fall ganzer Übertrag ist in die neue Datei gewandert), `LedgerEntryDeletionTests` „… Löschen ohne bekannte andere Seite und Wiederherstellen …“. Kein Test mit YNAB-Ziel ist geändert.

Je Kriterium:
- Sieben Wege ohne Ziel, Salden sofort, an beiden Seiten, wo es geht: „Übertrag setzen: beide Seiten in einem Schritt …“ (gespiegelte und in BB erfasste, nicht verknüpfte Quelle; Zielkonto ohne Übertrags-Payee), „Ziel wechseln an jeder Seite …“ (auch gleiches Ziel: `CategoryUnchanged`), „Aufheben an jeder Seite …“ (Payee zurück bzw. „ohne Payee“), „Betrag ändern an jeder Seite …“, „Neue Buchung als Übertrag …“, „Verwerfen nimmt die Gegenbuchung mit; an der Gegenbuchung gibt es kein Verwerfen“ (sie ist nicht erfasst, `discardNotCapturedText`), „Löschen an jeder Seite …“. Jeder Fall prüft: Spiegel-Zähler 0, keine Fehlschlag- und keine Sende-Ereignisse, Salden beider Konten. Ein YNAB-Aufruf ist ohne Ziel nicht möglich (Werkzeuge `None`; bei „Neue Buchung“ `Push = None`, `FetchPayees = None`).
- Von BB angelegte Gegenbuchung: „eine von BB angelegte Gegenbuchung: kein Hinweis „nicht in YNAB“, Memo, Prüfvermerk, Betrag und Löschen gehen“ (`getLedgerEntry false`: `AwaitsYnab` falsch, `AmountLockReason` leer, nicht in `getEntriesNotInYnab false`; Wartemarke bleibt gesetzt; Memo und Betrag an der Quelle nachgeführt; Löschen nimmt die Quelle mit).
- Ziel unbekannt, geschlossen, eigenes Konto: „Übertrag setzen auf ein unbekanntes, ein geschlossenes und das eigene Konto: fester Satz, kein Ereignis“ (Setzen und „Neue Buchung“).
- Andere Seite unbekannt: „kennt BB die andere Seite nicht, lehnen Ziel wechseln, Aufheben, Betrag, Löschen und Verwerfen ohne Ereignis ab“ (Alt-Übertrag mit Version 2 ohne `CounterpartEntryId`; Betrag mit `amountTransferUnlinkedReason`, dem Satz, den der Lesepfad schon als Sperre zeigt; die anderen vier mit `transferPartnerUnknownReason`).
- R1 ohne Ziel: „R1: Ziel wechseln und Aufheben an der Gegenbuchung eines Bankimports lehnen ab, Löschen nimmt den Import mit“.
- Wiederherstellen: „Wiederherstellen eines gelöschten Übertrags lehnt weiter ab, beide Seiten bleiben gelöscht“ (`restoreTransferWithoutYnabReason`).
- Übertragszeilen im Split: neu „Übertragszeile im Split: Löschen an der Aufteilung und an der Gegenbuchung der Zeile lehnt weiter ab“; unverändert grün die bestehenden Split-Tests (`LedgerSplitWriteTests` mit `splitTransferWithoutYnabReason`, `LedgerEntryDeletionTests` Split-Zeile und Gegenseite, `LedgerBookingCaptureTests` Verwerfen mit Übertragszeile).
- Mit Ziel unverändert: alle bestehenden Tests mit Ziel grün und nicht geändert.

Gegenproben (je eingebaut, nur die neue Liste gelaufen, zurückgesetzt): R1 beim Setzen aus: 1 rot. Prüfung „andere Seite unbekannt“ beim Setzen aus: 1 rot. Aufheben ohne Wegnehmen der anderen Seite: 1 rot. Löschen mit unbekannter anderer Seite erlaubt: 1 rot. Betrag ohne Ereignis an der anderen Seite: 2 rot. Split-Grund an der Gegenbuchung einer Zeile verloren: zuerst 0 rot (Lücke), dann mit dem neuen Split-Fall 1 rot. Nur für diese sechs Mutanten.

Gate: `./verify.sh` endet mit `VERIFY: PASS (dotnet 6733 grün, node 370 grün, Browser-Tests außer [fable] übersprungen, dotnet build, npm run build, guard:classes, guard:tokens grün)`. Kein Expecto-Abbruch. Auf 5081/5181 lief nichts.

### Was am Schalter je Befehl wegfällt (Etappe 4 Punkt 7)
- `setEntryTransfer`: der Zweig `| Some tools ->` (Verknüpfungsprüfung `transferNotLinkedReason`, `resolveTransferTarget` mit `withTransferPayeeFallback` über `FetchPayees`, Ereignis mit `TransferPayeeId = Some`, `pushTransfer`) und der Anstoß `triggerMirror` nach der Sperre (F4). Es bleibt `setTransferWithoutYnab`.
- `setEntryCategory` auf einem Übertrag: `| Some transfer -> clearTransfer …` samt `clearTransfer`. Es bleibt `clearTransferWithoutYnab`. (Die Weiche fragt seit dieser Task nur noch `transfer`, vorher `push` und `transfer` zusammen; `clearTransfer` nutzt `push` nicht.)
- `setEntryAmount`: am ganzen Übertrag bleibt nur der Zweig `transferAmountWithoutYnab`; im übrigen Weg fallen `pushAmount`, `followTransferCounterpart` (nach `AmountSent`) und die Tracking-Prüfung `amountLockReason`/`transferTrackingLock` weg.
- `addLedgerBooking`: im Zweig `| _ ->` die Übertrags-Auflösung über `TransferAccounts` und `withTransferPayeeFallback`, der Übertrag im Push (`transferPayee`) und der Push selbst. Für einen Übertrag bleibt `addTransferBookingWithoutYnab`, für jede andere Buchung der Zweig ohne Push.
- `discardCapturedBooking`: der Zweig `| Some deleteInYnab ->` (Verknüpfung, DELETE) und `if … deleteInYnab.IsSome then triggerMirror ()`. Es bleiben `removalRefusalWithoutYnab` und `record None`.
- `deleteEntry`: die Arme `Some _, …` der Weiche (halber Split-Ersatz mit Ziel, `entryDeleteNotLinkedText`, DELETE) und der Spiegel-Anstoß; die Auswahl `refusalWithoutYnab` verliert ihr `Some _ -> None`.

### Vom Worker entschieden
- Satz für „andere Seite unbekannt“: „BB kennt die andere Seite dieses Übertrags nicht.“ (`transferPartnerUnknownReason`), ein Satz für Ziel wechseln, Aufheben, Löschen und Verwerfen. Beim Betrag gilt der vorhandene Sperrsatz `amountTransferUnlinkedReason`, den auch der Lesepfad (`AmountLockReason`) zeigt, damit Feld und Befehl denselben Satz nennen.
- Übertragszeilen im Split: Löschen und Verwerfen behalten dort `deleteTransferWithoutYnabReason` bzw. `discardTransferWithoutYnabReason`; das gilt auch für die Gegenbuchung einer Zeile (sie zeigt auf eine aufgeteilte Buchung).
- Die Weiche in `setEntryCategory` entscheidet nur über `transfer` (vorher `push` und `transfer`): die beiden Werkzeuge liest der Endpoint getrennt, ein Wechsel der Einstellung dazwischen hätte vorher mit einem Satz abgelehnt, den es nicht mehr gibt.

### Kann-Zeilen (Kann-Sammlung ledger)
- `amountTransferUnlinkedReason` („… der Betrag lässt sich danach ändern“) verspricht ohne YNAB-Ziel ein „danach“, das ohne Spiegel nie kommt. Ein eigener Satz ohne Ziel bräuchte auch den Lesepfad.
- An einem Alt-Übertrag ohne bekannte andere Seite bietet BB ohne Ziel keinen Ausweg (Ziel wechseln, Aufheben, Löschen, Betrag lehnen ab). Vor dem Schalter könnte der Spiegel die Paare noch verknüpfen; danach bliebe ein solcher Übertrag fest.
- Ziel wechseln und Aufheben an der Gegenbuchung einer Split-Übertragszeile nennen ohne Ziel `transferPartnerUnknownReason`, Löschen dort den Split-Satz.

### README
README_DELTA ersetzt die Bullets **Erfasste Buchung verwerfen (Rückgängig)**, **Gegenbuchung in BB**, **Wartet auf YNABs Gegenbuchung** und **Andere Seite nachführen**. `npm run check:readme-delta -- --bc ledger --delta <datei>` endet mit Exit 0, ohne `--keep`. Ganz nachlesen (Liste des Gates): *KategorieÄndern* nachgezogen (unten), *ÜbertragSetzen* nachgezogen (unten), `## Ereignisse` *ValuationRecorded* passt.

Von Hand (unten, je Satz ALT und NEU, jeder ALT-Text steht genau einmal im Bullet): **Übertrag in BB setzen**, **Buchung erfassen (Neue Buchung)**, **Buchung löschen (im Detail)** und **YNAB-Ziel** unter `## Ubiquitous language`, dazu die Bullets ohne fetten Kopf unter `## Key events` und `## Key commands`. Grund für die vier Bullets mit fettem Kopf: zusammen rund 22.000 Zeichen; als `replace` mit `expected` und `body` wäre der RESULT-Block über 90.000 Zeichen lang geworden, und der Rückkanal kürzt lange Blöcke. Geprüft im Scratch an einer Kopie der README: nach allen Ersetzungen steht keiner der entfallenen Sätze („… noch nicht setzen.“, „… aufheben.“, „… erfassen.“, „Der Betrag eines Übertrags lässt sich ohne YNAB noch nicht ändern.“), kein „bis ledger-n2c7d“ und kein „mit ledger-n2c7d“ mehr in der README; vorher gelaufen: `npm run check:readme-delta` mit allen Ersetzungen als `replace` (Exit 0 mit `--keep` nur für die Treffer unter `## Key commands`, die ebenfalls von Hand ersetzt werden). Die übrigen Einträge der damaligen Liste „ganz nachlesen“: *BuchungÜbernehmen* passt, *SplitSetzen* passt (Übertragszeile ohne Ziel lehnt weiter ab), *BuchungErfassen* passt (nennt nur `FetchPayees` und `Push` ohne Ziel `None`), *BuchungLöschen* nachgezogen (unten), *WartendeÜbernehmen* passt, *EntryCategorizationWriteBackFailed* passt.

#### README von Hand: Sätze ersetzen

`## Ubiquitous language`, **Übertrag in BB setzen**:
- ALT: Ohne **YNAB-Ziel** (ledger-h5d2n; in der Produktion sind Token und Budget eingerichtet, der Fall ohne YNAB-Ziel hat dort bis Etappe 4 Punkt 7 (Schalter „ohne YNAB“) keinen Aufrufer) lehnt `setEntryTransfer` nach den Sperren der Buchung ohne Ereignis und ohne Fehlschlag ab („Ein Übertrag lässt sich ohne YNAB noch nicht setzen.“, vor Verknüpfung, Ziel-Prüfung und Payee-Rückfall, bis ledger-n2c7d), der Client zeigt den Satz wie jede Ablehnung dieses Befehls am Feld Kategorie („Übertrag nicht gesetzt“).
  NEU: Ohne **YNAB-Ziel** (ledger-n2c7d; in der Produktion sind Token und Budget eingerichtet, der Fall ohne YNAB-Ziel ist ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7, Schalter „ohne YNAB“) setzt `setEntryTransfer` nach den Sperren der Buchung den Übertrag nur in BB (`setTransferWithoutYnab`): das Ziel prüft BB nur gegen die eigene Kontenliste (`Validation.checkTransferTargetInLedger`, ohne Übertrags-Payee und ohne YNABs Payee-Liste, Schlüssel bleibt die YNAB-Konto-Id; ein unbekanntes oder geschlossenes Ziel lehnt mit „Das Zielkonto ist kein offenes Budget-Konto“ ab, das eigene Konto mit „Ein Übertrag auf das eigene Konto geht nicht“), eine Verknüpfung braucht es nicht, `EntryTransferTargetSetInBb` ohne `TransferPayeeId` und die Gegenbuchung stehen im selben Anhängen, kein PUT, kein Fehlschlag, kein Spiegel. Ziel wechseln und Aufheben gehen ohne Ziel ebenso nur in BB, an beiden Seiten, mit R1 (ledger-n2c7d, ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7); kennt BB die andere Seite eines Übertrags nicht, lehnen sie mit „BB kennt die andere Seite dieses Übertrags nicht.“ ab (`transferPartnerUnknownReason`). Der Client zeigt jede Ablehnung dieses Befehls am Feld Kategorie („Übertrag nicht gesetzt“).

`## Ubiquitous language`, **Buchung erfassen (Neue Buchung)**:
- ALT: ; ein Konto als Ziel lehnt BB ohne Ereignis und ohne Aufruf mit „Ein Übertrag lässt sich ohne YNAB noch nicht erfassen.“ ab (`bookingTransferWithoutYnabReason`, bis ledger-n2c7d).
  NEU: ; ein Konto als Ziel prüft BB ohne Ziel nur gegen die Kassenbuch-Konten (`Validation.checkTransferTargetInLedger`, ohne Übertrags-Payee, ohne YNABs Payee-Liste), und `addTransferBookingWithoutYnab` schreibt `CashExpenseAdded`, `EntryTransferTargetSetInBb` ohne `TransferPayeeId` und die Gegenbuchung im Konto des Ziels in einem Anhängen, ohne Aufruf und ohne Spiegel (ledger-n2c7d, ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7).

`## Ubiquitous language`, **Buchung löschen (im Detail)**:
- ALT: (Zurückholen der anderen Seite nur ohne YNAB-Ziel, mit ledger-n2c7d)
  NEU: (Zurückholen der anderen Seite nur ohne YNAB-Ziel, mit ledger-w4r8t)
- ALT: , dazu jede Buchung mit Übertrag, ganz (Ziel oder Gegenbuchung, beim Wiederherstellen auch das Ziel im Lösch-Ereignis) oder als Zeile einer Aufteilung („Eine Buchung mit Übertrag lässt sich ohne YNAB noch nicht löschen.“, „Eine Buchung mit Übertrag lässt sich ohne YNAB noch nicht wiederherstellen.“, bis ledger-n2c7d).
  NEU: , beim Löschen dazu eine Übertragszeile im Split („Eine Buchung mit Übertrag lässt sich ohne YNAB noch nicht löschen.“, bis ledger-s2f8v) und ein ganzer Übertrag, dessen andere Seite BB nicht kennt („BB kennt die andere Seite dieses Übertrags nicht.“), beim Wiederherstellen jede Buchung mit Übertrag, ganz (Ziel oder Gegenbuchung, auch das Ziel im Lösch-Ereignis) oder als Zeile einer Aufteilung („Eine Buchung mit Übertrag lässt sich ohne YNAB noch nicht wiederherstellen.“, bis ledger-w4r8t). Einen ganzen Übertrag löscht BB ohne Ziel an jeder Seite samt anderer Seite im selben Anhängen (`TransferCounterpartRemovedInBb`, ledger-n2c7d, ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7).

`## Ubiquitous language`, **YNAB-Ziel**:
- ALT: Ohne Ziel lehnt `setEntryAmount` den Betrag eines ganzen Übertrags ohne Ereignis ab („Der Betrag eines Übertrags lässt sich ohne YNAB noch nicht ändern.“, bis ledger-n2c7d), und `setEntryCategory` lehnt die Kategorie auf einem Übertrag ohne Ereignis ab („Ein Übertrag lässt sich ohne YNAB noch nicht aufheben.“, bis ledger-n2c7d).
  NEU: Ohne Ziel ändert `setEntryAmount` den Betrag eines ganzen Übertrags an beiden Seiten im selben Anhängen (`transferAmountWithoutYnab`), und `setEntryCategory` hebt einen Übertrag nur in BB auf (`clearTransferWithoutYnab`), beides seit ledger-n2c7d und ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7.
- ALT: Übertrag setzen lehnt ab („Ein Übertrag lässt sich ohne YNAB noch nicht setzen.“, bis ledger-n2c7d), eine Übertragszeile im Split ebenso (bis ledger-s2f8v)
  NEU: Übertrag setzen schreibt beide Seiten nur in BB (ledger-n2c7d), eine Übertragszeile im Split lehnt ab (bis ledger-s2f8v)
- ALT: und alles, was einen Übertrag anfasst, lehnen sie bis ledger-n2c7d ab (
  NEU: einen ganzen Übertrag erfassen, verwerfen und löschen sie samt anderer Seite nur in BB (ledger-n2c7d), Wiederherstellen lehnt einen Übertrag bis ledger-w4r8t ab, eine Übertragszeile im Split bis ledger-s2f8v (

`## Key events`, *EntryTransferTargetSetInBb* / *EntryTransferTargetClearedInBb*:
- ALT: Ohne YNAB-Ziel (ledger-h5d2n; in der Produktion sind Token und Budget eingerichtet, der Fall ohne YNAB-Ziel hat dort bis Etappe 4 Punkt 7 (Schalter „ohne YNAB“) keinen Aufrufer) schreibt kein Befehl diese beiden Ereignisse: Neue Buchung mit einem Konto als Ziel, `setEntryTransfer` und die Kategorie auf einem Übertrag (`setEntryCategory`) lehnen ab, bis ledger-n2c7d (die Gegenbuchung in BB legt BB seit ledger-g6x1m mit YNAB-Ziel an).
  NEU: Ohne YNAB-Ziel (ledger-n2c7d; in der Produktion sind Token und Budget eingerichtet, der Fall ohne YNAB-Ziel ist ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7, Schalter „ohne YNAB“) schreiben Neue Buchung mit einem Konto als Ziel, `setEntryTransfer` und die Kategorie auf einem Übertrag (`setEntryCategory`) beide Ereignisse nur in BB, `EntryTransferTargetSetInBb` ohne `TransferPayeeId`, mit der anderen Seite im selben Anhängen und ohne Fehlschlag.

`## Key commands`, *ÜbertragSetzen*:
- ALT: Ohne YNAB-Ziel (ledger-h5d2n; in der Produktion sind Token und Budget eingerichtet, der Fall ohne YNAB-Ziel hat dort bis Etappe 4 Punkt 7 (Schalter „ohne YNAB“) keinen Aufrufer) sind die Werkzeuge `None` (`TransferWriteTools option`): der Befehl lehnt nach den Sperren der Buchung ohne Ereignis und ohne Fehlschlag ab („Ein Übertrag lässt sich ohne YNAB noch nicht setzen.“, vor Verknüpfung, Ziel-Prüfung und Payee-Rückfall), der Weg zurück über `setEntryCategory` mit „Ein Übertrag lässt sich ohne YNAB noch nicht aufheben.“, beides bis ledger-n2c7d.
  NEU: Ohne YNAB-Ziel (ledger-n2c7d; in der Produktion sind Token und Budget eingerichtet, der Fall ohne YNAB-Ziel ist ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7, Schalter „ohne YNAB“) sind die Werkzeuge `None` (`TransferWriteTools option`): nach den Sperren der Buchung prüft `setTransferWithoutYnab` das Ziel nur gegen `Ledger.Persistence.loadAccounts` (`Validation.checkTransferTargetInLedger`: das eigene Konto, ein unbekanntes oder geschlossenes lehnen ab, keine Übertrags-Payee nötig), braucht keine Verknüpfung, lehnt bei einem Übertrag ohne bekannte andere Seite mit „BB kennt die andere Seite dieses Übertrags nicht.“ ab und hält R1; dann `EntryTransferTargetSetInBb` ohne `TransferPayeeId` mit der neuen oder verschobenen anderen Seite im selben Anhängen, kein PUT, kein Fehlschlag, kein Spiegel, `CategoryNotSent`. Der Weg zurück über `setEntryCategory` läuft ohne Werkzeuge in `clearTransferWithoutYnab`: dieselben Ablehnungen (andere Seite unbekannt, R1), dann `EntryTransferTargetClearedInBb` und das Wegnehmen der anderen Seite im selben Anhängen.

`## Key commands`, *ErfassteBuchungVerwerfen*:
- ALT: zusätzlich abgelehnt werden ein offener Ersatz (`replacementPendingWithoutYnabReason`) und eine Buchung mit Übertrag (`discardTransferWithoutYnabReason`, bis ledger-n2c7d).
  NEU: bei einem ganzen Übertrag nimmt `TransferCounterpartRemovedInBb` die andere Seite im selben Anhängen weg (ledger-n2c7d, ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7); zusätzlich abgelehnt werden ein offener Ersatz (`replacementPendingWithoutYnabReason`), ein ganzer Übertrag ohne bekannte andere Seite (`transferPartnerUnknownReason`) und eine Übertragszeile im Split (`discardTransferWithoutYnabReason`, bis ledger-s2f8v; `removalRefusalWithoutYnab`).

`## Key commands`, *BuchungLöschen* / *GelöschteBuchungWiederherstellen*:
- ALT: (Zurückholen nur ohne YNAB-Ziel, mit ledger-n2c7d)
  NEU: (Zurückholen nur ohne YNAB-Ziel, mit ledger-w4r8t)
- ALT: zusätzlich abgelehnt werden eine Buchung mit Übertrag (`deleteTransferWithoutYnabReason`, `restoreTransferWithoutYnabReason`, bis ledger-n2c7d), und ein offener Ersatz
  NEU: beim Löschen eines ganzen Übertrags nimmt `TransferCounterpartRemovedInBb` die andere Seite im selben Anhängen weg (ledger-n2c7d, ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7); zusätzlich abgelehnt werden beim Löschen ein ganzer Übertrag ohne bekannte andere Seite (`transferPartnerUnknownReason`) und eine Übertragszeile im Split (`deleteTransferWithoutYnabReason`, bis ledger-s2f8v), beim Wiederherstellen jede Buchung mit Übertrag (`restoreTransferWithoutYnabReason`, bis ledger-w4r8t), und ein offener Ersatz

`## Key commands`, *BetragSetzen*:
- ALT: ist der Port `IsTrackingAccount` in `setEntryAmount` `None` (kein Konto gilt als Tracking-Konto, ein ganzer Übertrag ist dann ohnehin mit „Der Betrag eines Übertrags lässt sich ohne YNAB noch nicht ändern.“ abgelehnt),
  NEU: ist der Port `IsTrackingAccount` in `setEntryAmount` `None` (kein Konto gilt als Tracking-Konto), einen ganzen Übertrag ändert `transferAmountWithoutYnab` an beiden Seiten im selben Anhängen ohne Push (`AmountNotSent`, `CounterpartEntryId` der anderen Seite; gesperrt wie im Lesepfad über `amountNotChangeableReason`, ohne bekannte andere Seite mit `amountTransferUnlinkedReason`; ledger-n2c7d, ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7),

`## Key commands`, *KategorieÄndern*: ans Ende des Bullets anhängen:
- NEU: Ohne Übertrags-Werkzeuge (ohne YNAB-Ziel, ledger-n2c7d, ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7) läuft der Weg zurück in `clearTransferWithoutYnab`: ohne Verknüpfungszwang und ohne PUT, R1 wie oben, ein Übertrag ohne bekannte andere Seite lehnt mit „BB kennt die andere Seite dieses Übertrags nicht.“ ab (`transferPartnerUnknownReason`), sonst `EntryTransferTargetClearedInBb` mit dem Payee von vor dem Übertrag (ohne ihn „ohne Payee“) und das Wegnehmen der anderen Seite im selben Anhängen, `CategoryNotSent`.

### Nachtrag für ADR 0112

## Nachtrag 2026-12-09 (ledger-n2c7d): Übertrag ohne YNAB-Ziel
Ohne YNAB-Ziel führt BB beide Seiten eines Übertrags allein. Übertrag setzen, Ziel wechseln, Aufheben, Betrag ändern, „Neue Buchung“ als Übertrag, Verwerfen und Löschen schreiben die Ereignisse beider Seiten in einem Anhängen, ohne YNAB-Aufruf, ohne Fehlschlag und ohne Spiegel-Auslöser; der Betrag der anderen Seite folgt im selben Anhängen. Das Ziel prüft BB nur gegen die eigene Kontenliste (`Ledger.Persistence.loadAccounts`, `Validation.checkTransferTargetInLedger`), ohne Übertrags-Payee und ohne YNABs Payee-Liste; ein unbekanntes oder geschlossenes Ziel und das eigene Konto lehnen mit den festen Sätzen wie mit Ziel ab. Schlüssel des Ziels bleibt die YNAB-Konto-Id, der Umstieg auf BBs Konto-Id gehört zu „Konto anlegen ohne YNAB“. `EntryTransferTargetSetInBb` steht dann in Version 2 ohne `TransferPayeeId`; es gibt keine neue Ereignisart und keine neue Version. Je Befehl ist der Weg ohne Ziel ein eigener Zweig neben dem Weg mit Ziel (`setTransferWithoutYnab`, `clearTransferWithoutYnab`, `transferAmountWithoutYnab`, `addTransferBookingWithoutYnab`, in Verwerfen und Löschen `removalRefusalWithoutYnab`), damit am Schalter Zweige wegfallen statt umgebaut zu werden. Die Sätze „Ein Übertrag lässt sich ohne YNAB noch nicht setzen/aufheben/erfassen.“ und „Der Betrag eines Übertrags lässt sich ohne YNAB noch nicht ändern.“ sind entfallen; „… verwerfen.“ und „… löschen.“ gelten nur noch für Übertragszeilen im Split (bis ledger-s2f8v), „… wiederherstellen.“ für jeden Übertrag bis ledger-w4r8t. Kennt BB die andere Seite nicht (Alt-Übertrag ohne Verweis), lehnen Ziel wechseln, Aufheben, Löschen und Verwerfen mit „BB kennt die andere Seite dieses Übertrags nicht.“ ab, der Betrag mit dem Sperrsatz des Lesepfads (`amountTransferUnlinkedReason`). R1 gilt auch ohne Ziel. Mit YNAB-Ziel bleibt jeder Weg unverändert. In der Produktion sind Token und Budget eingerichtet, der Fall ohne Ziel hat dort bis Etappe 4 Punkt 7 (Schalter „ohne YNAB“) keinen Aufrufer.

### Nachtrag für ADR 0113

## Nachtrag 2026-12-09 (ledger-n2c7d): das Paar ohne YNAB-Ziel
Ohne YNAB-Ziel gelten Punkt 1 (Paar, Planung `transferPairEvents`), Punkt 5 (Handlungen an jeder der beiden Seiten) und Punkt 6 (R1) ohne YNAB-Aufruf: BB legt die Gegenbuchung beim Setzen und bei „Neue Buchung“ an, verschiebt sie beim Zielwechsel, nimmt sie beim Aufheben, Löschen und Verwerfen weg und führt das Memo nach; I2 gilt sofort im selben Anhängen, weil es kein Update gibt, auf das der Betrag warten müsste. Punkt 4 ändert sich im Verhalten nicht: `TransferCounterpartAddedInBb` setzt `AwaitsCounterpartLink` auch ohne Ziel, die Marke bleibt gesetzt, weil kein Spiegel verknüpft, und hat keine sichtbare Folge (`AwaitsYnab` ist ohne Ziel immer `false`, ohne Ziel wartet keine Buchung auf YNAB); Memo, Prüfvermerk, Betrag, Ziel wechseln, Aufheben und Löschen gehen an ihr ohne Sperre. Sie fällt beim Rückbau mit dem Spiegel weg. Kennt BB die andere Seite nicht, lehnen Ziel wechseln, Aufheben, Löschen und Verwerfen ohne Ziel ab („BB kennt die andere Seite dieses Übertrags nicht.“), statt sich wie vor ledger-g6x1m zu verhalten. Der Satz unter „Neutral“, alle Ablehnungen ohne YNAB-Ziel blieben bis ledger-n2c7d, ist damit erledigt; offen bleiben Wiederherstellen ohne Ziel (R2, ledger-w4r8t) und Übertragszeilen im Split (ledger-s2f8v). In der Produktion hat der Fall ohne Ziel bis Etappe 4 Punkt 7 keinen Aufrufer.
