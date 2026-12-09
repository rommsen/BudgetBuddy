---
id: ledger-n2c7d
title: "Überträge ohne YNAB-Ziel: BB führt beide Seiten allein, die Ablehnungen „ohne YNAB noch nicht“ fallen bis auf Wiederherstellen"
status: doing
type: feature
context: ledger
created: 2026-12-07
completed:
depends_on: [ledger-g6x1m]
blocks: [ledger-w4r8t, ledger-s2f8v]
tags: [etappe-4, ohne-ynab, uebertrag, gegenbuchung, server]
related_adrs: ["0112", "0016", "0021", "0089", "0091", "0092", "0106"]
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
