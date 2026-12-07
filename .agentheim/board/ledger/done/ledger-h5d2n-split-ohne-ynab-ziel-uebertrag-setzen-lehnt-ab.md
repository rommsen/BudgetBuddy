---
id: ledger-h5d2n
title: "Split ohne YNAB-Ziel allein in BB; Übertrag setzen und aufheben lehnen ohne Ziel ausdrücklich ab bis ledger-g6x1m"
status: done
type: feature
context: ledger
created: 2026-12-07
completed:
depends_on: [ledger-t8k2h, ledger-w3r9d]
blocks: [ledger-g6x1m]
tags: [etappe-4, ohne-ynab, schreibwege, server, split, uebertrag]
related_adrs: ["0112", "0058", "0089", "0092"]
related_research: []
prior_art: [ledger-p4n7c]
---

## Why
Etappe 4 Punkt 4 (ADR 0112 Punkt 4). Ohne YNAB-Ziel scheitert der Split an der Prüfung auf ein Tracking-Konto
(`accountCheckFailedText`) und am Verknüpfungszwang. Übertrag setzen schreibt ohne Ziel heute sein Ereignis und danach
einen Fehlschlag, den „Erneut senden“ ohne Ziel nicht behebt. `splitWriteTools` und `transferWriteTools` bauen ohne
Ziel abgelehnte Werkzeuge statt einer Option. Teil 2 von 2 nach ledger-t8k2h.

## What
Nur für den Fall ohne YNAB-Ziel; mit Ziel bleibt jeder Weg unverändert.
- **Werkzeuge als Option:** `splitWriteTools ()` und `transferWriteTools ()` laufen über
  `ynabPushWith Persistence.Settings.getSetting connected…WriteTools` und liefern `… option`. `ynabWriteToolsWith`,
  `refusedSplitWriteTools` und `refusedTransferWriteTools` entfallen.
- **Split:** `changeSplits`, `setEntrySplits`, `setEntrySplitsWithAmount` nehmen `SplitWriteTools option`. `None`: kein
  Verknüpfungszwang, keine Tracking-Prüfung (ohne Ziel gilt kein Konto als Tracking-Konto), nur `EntryRecategorized`
  (und `EntryAmountChangedInBb`), kein Push, kein `EntryCategorizationWriteBackFailed`, `CategoryNotSent`, kein
  Spiegel. Tragen die alten oder neuen Zeilen eine Übertragszeile, abgelehnt mit festem Satz bis ledger-s2f8v.
- **Übertrag:** `setEntryTransfer`, `setEntryCategory` (über `clearTransfer`) und `retryCategorizationOrSplitWriteBack`
  nehmen `TransferWriteTools option`. Ohne Ziel lehnt `setEntryTransfer` mit festem Satz ab, vor Verknüpfung,
  Ziel-Prüfung und YNAB-Rückfall; `transferClearWithoutYnabReason` und `amountTransferWithoutYnabReason` bleiben.
  ledger-g6x1m hebt alle drei auf.
- **Betrag:** `setEntryAmount` nimmt `isTrackingAccount … option` (`None`: kein Tracking-Konto);
  `retryAmountWriteBack` nimmt `SplitWriteTools option`.
- Bleibt gesperrt: abgeglichen, offener Ersatz, Fremd-`import_id` (auch im Lesepfad `splitLocksOf`), wartendes Duplikat.
- Die Sätze der Ablehnungen stehen dort, wo die heutigen Ablehnungen dieser Befehle stehen (am Feld), nicht als Toast.

## Acceptance criteria
- [ ] GIVEN kein Ziel, WHEN eine nicht verknüpfte und eine verknüpfte Buchung auf einem gespiegelten Konto aufgeteilt,
      der Split geändert und aufgehoben wird, THEN je nur `EntryRecategorized`, kein
      `EntryCategorizationWriteBackFailed`, `CategoryNotSent`, Spiegel-Zähler 0 (Review-Hinweis 1 aus ledger-p4n7c:
      ohne Ziel kein Fehlschlag beim Split).
- [ ] Dasselbe für `setEntrySplitsWithAmount` auf einer aufgeteilten Buchung, verknüpft und nicht verknüpft:
      `EntryAmountChangedInBb` und `EntryRecategorized`, kein `EntryAmountWriteBackFailed`.
- [ ] GIVEN kein Ziel und Zeilen mit einer Übertragszeile (neu oder schon vorhanden), THEN abgelehnt mit dem Satz
      (Literal), kein Ereignis.
- [ ] GIVEN kein Ziel, WHEN ein Übertrag gesetzt wird (verknüpft und nicht verknüpft, Ziel mit und ohne bekannte
      Übertrags-Payee), THEN abgelehnt mit dem Satz (Literal), kein Ereignis, kein Fehlschlag. Regressionstest, rot vor
      der Task (heute Ereignis und Fehlschlag).
- [ ] GIVEN kein Ziel, THEN bleiben Kategorie auf einem Übertrag (`transferClearWithoutYnabReason`, Review-Hinweis 2,
      bis ledger-g6x1m) und Betrag eines ganzen Übertrags (`amountTransferWithoutYnabReason`, Review-Hinweis 3)
      abgelehnt, die Tests bleiben unverändert grün.
- [ ] `splitWriteTools` und `transferWriteTools` sind `… option` über `ynabPushWith` (Review-Hinweis 4); kein
      `refused…WriteTools` mehr im Code (grep im Outcome).
- [ ] Jeder Test ohne Ziel hat werfende Werkzeuge oder `None`; mit Ziel sind alle bestehenden Tests grün, geändert ist
      nur der Aufbau (`Some tools`). Gegenprobe von Hand: den `None`-Zweig vor der Verknüpfungsprüfung in
      `changeSplits` entfernen, genau die neuen Split-Tests werden rot; zurückgesetzt.
- [ ] Pflichtliste der Doktrin: `RemotingEndpointNegativeTests` unverändert (Zeilen prüfen ungültige Eingaben).
      `StructureGuardTests` belegt `splitWriteTools`/`transferWriteTools` mit `ynabPushWith` und Typ `option` sowie
      die Übergabe der Werkzeuge an `setEntrySplits`, `setEntrySplitsWithAmount`, `setEntryTransfer`,
      `setEntryCategory`, `retryCategorizationWriteBack`, `setEntryAmount`, `retryAmountWriteBack`, je mit Gegenbeweis.
- [ ] README ledger (**Split-Schreibweg** 245, **Übertrag in BB setzen** 275, *EntryTransferTargetSetInBb* 348,
      *SplitSetzen* 417, *ÜbertragSetzen* 424) und Nachträge in ADR 0058 und ADR 0089 beschreiben beide Fälle; der
      Fall ohne Ziel hat bis Etappe 4 Punkt 7 keinen Aufrufer.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Angelegt und verfeinert am 2026-12-07 am Code (Stand 55e78f43), abgeteilt aus ledger-t8k2h. Vor dem Promoten die
  Zeilen neu nachsehen: ledger-t8k2h und ledger-w3r9d ändern dieselben Dateien vorher.
- Entschieden beim Verfeinern (Conductor): Übertrag setzen und Übertragszeilen im Split lehnen ohne Ziel mit festem
  Satz ab, bis ledger-g6x1m und ledger-s2f8v die Gegenbuchung bauen. Grund: Ohne Gegenbuchung stünde das Zielkonto mit
  falschem Saldo da, eine geänderte Zeile ließe YNABs alte Gegenbuchung verwaist stehen, und ein Ziel ohne
  Übertrags-Payee bräuchte eine neue Schema-Version von `EntryTransferTargetSetInBb`. ADR 0112 hat nur ein dauerhaftes
  Sperren verworfen. Roman ist informiert (Prüfliste).
- Review-Hinweis 1 genauer: Auf einem gespiegelten Konto bricht der Split ohne Ziel heute vor dem Ereignis ab
  (`CommandHandlers.fs` 3816 bis 3822 mit `Api.fs` 1149); Ereignis und Fehlschlag gibt es nur ohne YNAB-Konto (3817).
  Ohne Tracking-Prüfung wäre es der Normalfall, deshalb das Kriterium.
- Fundstellen `Api.fs`: `ynabPushWith` 1009, `ynabWriteToolsWith` 1112, `connectedSplitWriteTools` 1131,
  `refusedSplitWriteTools` 1147, `splitWriteTools` 1158, `connectedTransferWriteTools` 1163,
  `refusedTransferWriteTools` 1170, `transferWriteTools` 1177, Endpoints `setEntryCategory` 1227, `setEntryTransfer`
  1236, `setEntrySplits` 1246, `retryCategorizationWriteBack` 1268, `setEntryAmount` 1390, `retryAmountWriteBack` 1405,
  `setEntrySplitsWithAmount` 1413.
- Fundstellen `Ledger/CommandHandlers.fs`: `TransferWriteTools` 2444, `withTransferPayeeFallback` 2488,
  `transferClearWithoutYnabReason` 2519, `pushTransfer` 2543, `resolveTransferTarget` 2602, `setEntryTransfer` 2628
  (2645, 2663, 2676), `clearTransfer` 2842, `setEntryCategory` 2887 (2916), `SplitWriteTools` 3133,
  `trackingSplitReason` 3386, `splitLocksOf` 3398, `withMirrorAfterArrival` 3435, `accountCheckFailedText` 3475,
  `pushSplitState` 3507, `amountTransferWithoutYnabReason` 3687, `changeSplits` 3741 (3782, 3809, 3812 bis 3822, 3847,
  3862), `retryCategorizationOrSplitWriteBack` 3910 (3926), `transferTrackingLock` 4765, `setEntryAmount` 4811 (4829
  bis 4834), `retryAmountWriteBack` 4891. `YnabClient.isTrackingAccount` 2304.
- Tests heute: `LedgerSplitWriteTests`, `LedgerTransferTests`, `LedgerCategoryChangeTests` (521 bis 600),
  `LedgerAmountTests` (549 bis 620), `LedgerHeldDuplicateTests` 188 bis 211, `YnabTargetTests` 48 bis 66 (entfallen mit
  `ynabWriteToolsWith`, `ynabPushWith` ist in `LedgerPayeeTests` belegt), `StructureGuardTests` 668 bis 687, 825 bis
  828, 1012, 1163 bis 1164.
- Reihenfolge: nach ledger-t8k2h und ledger-w3r9d. w3r9d gibt `amountNotChangeableReason` einen Parameter
  `ynabTargetActive` und übergibt in `changeSplits` vorläufig `true`; diese Task ersetzt das durch `tools.IsSome`.
  ledger-g6x1m hängt an dieser Task.
- Nachgesehen am 2026-12-07 nach ledger-t8k2h und ledger-w3r9d (Stand 6e3271d8). Die Zeilen in den beiden
  Fundstellen-Bullets oben sind verschoben; Funktionen per Namen suchen. Aktuell: `Api.fs` `ynabPushWith` 994,
  `ynabWriteToolsWith` 1105, `connectedSplitWriteTools` 1124, `refusedSplitWriteTools` 1140,
  `connectedTransferWriteTools` 1156, `refusedTransferWriteTools` 1163. `Ledger/CommandHandlers.fs`
  `TransferWriteTools` 2450, `transferClearWithoutYnabReason` 2525, `pushTransfer` 2549, `resolveTransferTarget` 2608,
  `setEntryTransfer` 2634, `SplitWriteTools` 3192, `splitLocksOf` 3450, `withMirrorAfterArrival` 3487,
  `accountCheckFailedText` 3527, `amountTransferWithoutYnabReason` 3739, `amountNotChangeableReason` 3762,
  `changeSplits` 3794 (`amountNotChangeableReason true` in 3816, Kommentar nennt diese Task),
  `retryCategorizationOrSplitWriteBack` 3965, `transferTrackingLock` 4870, `setEntryAmount` 4917,
  `retryAmountWriteBack` 4997. README ledger: **Übertrag in BB setzen** und *ÜbertragSetzen* per grep suchen,
  **Split-Schreibweg** 245, *SplitSetzen* 418.
- Aus ledger-t8k2h vorhanden und wiederzuverwenden: `touchesTransfer` (2744) und `hasTransferLine` für „trägt einen
  Übertrag“, die festen Sätze `bookingTransferWithoutYnabReason`, `discardTransferWithoutYnabReason`,
  `deleteTransferWithoutYnabReason`, `restoreTransferWithoutYnabReason`, `replacementPendingWithoutYnabReason` (2724).
  Neue Sätze für Übertrag setzen und Übertragszeile im Split im selben Stil daneben. Ein offener Ersatz lehnt ohne Ziel
  auch eine Änderung der Aufteilung mit `replacementPendingWithoutYnabReason` ab (mit Ziel bleibt
  `replacementPendingText`).
- Aus ledger-w3r9d: `amountNotChangeableReason` nimmt `ynabTargetActive` als ersten Parameter; in `changeSplits` wird
  `true` zum Ziel (`tools.IsSome`). Damit ist Split mit Betrag an einer nicht verknüpften Buchung ohne Ziel nicht mehr
  über „Noch nicht in YNAB“ gesperrt (Kriterium 2 gilt für verknüpft und nicht verknüpft).
- Kann-Zeile dazu (Kann-Sammlung ledger): `addLedgerBooking` hat einen nicht erreichbaren Zweig `FetchPayees = None`
  bei `BookAsTransfer`; fällt er beim Umbau der Werkzeuge zur Option von selbst weg, mitnehmen, sonst lassen.

## Verifier note (iteration 1)
**REASONS:**
- README-Abgleich nicht erfüllt. Das Bullet **Betrag bearbeiten** sagt „`setEntrySplitsWithAmount` prüft bis ledger-h5d2n wie mit Ziel“. Diese Task ändert genau das: `changeSplits` ruft `amountNotChangeableReason tools.IsSome` statt des festen `true`. Ohne Ziel ist Split mit Betrag an einer nicht verknüpften Buchung nicht mehr über „Noch nicht in YNAB“ gesperrt und schreibt nur `EntryAmountChangedInBb` und `EntryRecategorized`. Das README_DELTA (drei replace-Ops) fasst das Bullet nicht an, der OUTCOME nennt es nicht. Dasselbe Bullet beschreibt `setEntrySplitsWithAmount` zudem nur als „ein Ersatz per DELETE und POST“, ohne den Fall ohne Ziel. `check:readme-delta` meldet die Stelle nicht, weil das Bullet nicht ersetzt wird.
- Code, Tests, Scope, grep und Abgrenzung (Bob, `isBotPushWired`) sind in Ordnung. Gate des Verifiers `VERIFY: PASS` (dotnet 6678, node 465) im ersten Lauf.

**SUGGESTED_FIX:** Vierte replace-Op mit Anker „Betrag bearbeiten“: den Satz durch das heutige Verhalten ohne Ziel ersetzen (auch nicht verknüpft änderbar, nur `EntryAmountChangedInBb` und `EntryRecategorized`, kein Ersatz, kein Fehlschlag), ausdrücklich mit „kein Aufrufer bis Etappe 4 Punkt 7“. Danach `check:readme-delta` und die Liste „ganz nachlesen“ im OUTCOME ergänzen. Kein Code.

**ITERATION_HINT:** likely-fixable

## Outcome

Ohne YNAB-Ziel schreiben `setEntrySplits` und `setEntrySplitsWithAmount` nur in BB, Übertrag setzen und Übertragszeilen im Split lehnen ab. Mit Ziel bleibt jeder Weg unverändert (alle bestehenden Tests grün, geändert ist nur der Aufbau `Some tools`).

- `src/Server/Api.fs`: `splitWriteTools ()` und `transferWriteTools ()` laufen über `ynabPushWith Persistence.Settings.getSetting connected…WriteTools` und liefern `… option`. `ynabWriteToolsWith`, `refusedSplitWriteTools` und `refusedTransferWriteTools` sind entfallen; `setEntryAmount` bekommt `tools |> Option.map (fun t -> t.IsTrackingAccount)`. Grep `refused\w*WriteTools\|ynabWriteToolsWith` über `src` und `scripts`: 0 Treffer.
- `src/Server/Ledger/CommandHandlers.fs`: `changeSplits`, `setEntrySplits`, `setEntrySplitsWithAmount`, `retryCategorizationOrSplitWriteBack`, `retryAmountWriteBack` nehmen `SplitWriteTools option`, `setEntryTransfer`, `setEntryCategory`, `retryCategorizationOrSplitWriteBack` `TransferWriteTools option`, `setEntryAmount` `isTrackingAccount … option`, `withMirrorAfterArrival` die Option (ohne Werkzeuge kein Spiegel). `changeSplits` ohne Ziel: kein Verknüpfungszwang, keine Tracking-Prüfung, `amountNotChangeableReason tools.IsSome` (statt des vorläufigen `true` aus ledger-w3r9d), nur `EntryRecategorized` (und `EntryAmountChangedInBb`), `CategoryNotSent`. Neue Sätze `splitTransferWithoutYnabReason` („Eine Aufteilung mit Übertrag lässt sich ohne YNAB noch nicht ändern.“, bis ledger-s2f8v) und `transferTargetWithoutYnabReason` („Ein Übertrag lässt sich ohne YNAB noch nicht setzen.“, bis ledger-g6x1m); ein offener Ersatz lehnt ohne Ziel mit `replacementPendingWithoutYnabReason` ab. Abgeglichen, fremde `import_id` und wartendes Duplikat bleiben gesperrt. `setEntryTransfer` lehnt ohne Ziel nach Duplikat-, Lösch- und Split-Sperren ab, vor Verknüpfung, Ziel-Prüfung und Payee-Rückfall. Die Sätze erscheinen im Client dort, wo die heutigen Ablehnungen dieser Befehle stehen (Detail-Hinweis am Feld Kategorie, z. B. „Übertrag nicht gesetzt“); am Client ist nichts geändert.
- Tests: `LedgerSplitWriteTests` neue Liste „Ledger Split-Schreibweg ohne YNAB-Ziel (ledger-h5d2n)“ (5 Fälle: aufteilen, ändern, aufheben verknüpft und nicht verknüpft auf gespiegeltem Konto; BB-eigenes Konto `BbOwned`; Betrag und Aufteilung verknüpft und nicht verknüpft ohne `EntryAmountWriteBackFailed`; Übertragszeile neu und vorhanden mit dem Satz als Literal, auch mit Betrag; abgeglichen, fremde `import_id`, offener Ersatz mit Satz als Literal). `LedgerTransferTests` Regressionstest „ohne YNAB-Ziel: Übertrag setzen abgelehnt …“ (verknüpft und nicht verknüpft, Ziel mit und ohne Übertrags-Payee, Satz als Literal, kein Ereignis, kein Fehlschlag). `LedgerHeldDuplicateTests` vier Fälle „ohne YNAB-Ziel“ (`setEntrySplits`, `setEntrySplitsWithAmount`, `setEntryTransfer`, `setEntryCategory`). Alle Tests ohne Ziel geben `None` oder werfende Werkzeuge. Die Tests zu `transferClearWithoutYnabReason` und `amountTransferWithoutYnabReason` sind bis auf den Aufbau (`None` statt `noTransfer`/`noTracking`) unverändert und grün. Der Spiegel-Zähler entfällt im Fall ohne Ziel: der Anstoß hängt an `SplitWriteTools.TriggerMirror`, ohne Werkzeuge gibt es keinen.
- `YnabTargetTests`: die zwei Fälle zu `ynabWriteToolsWith` sind mit der Funktion entfallen; `ynabPushWith` ist in `LedgerPayeeTests` belegt (mit Ziel genau Token und Budget, ohne Ziel `None` mit werfendem `connected`), Leerzeichen-Budget in `YnabTarget.decide`.
- `StructureGuardTests`: `splitWriteTools`/`transferWriteTools` als `… option` über `ynabPushWith … connected…WriteTools`, dazu `ledgerToolEndpoints` mit der Übergabe der Werkzeuge an `setEntryCategory`, `setEntryTransfer`, `setEntrySplits`, `setEntrySplitsWithAmount`, `retryCategorizationWriteBack`, `setEntryAmount`, `retryAmountWriteBack`. Gegenbeweise im bestehenden Test: Werkzeuge ohne Settings, nie verbunden, ohne Option; je Endpoint `None` an Stelle jeder Werkzeug-Bindung und die Bindung ohne Fabrik (`async.Return None`). `RemotingEndpointNegativeTests` unverändert. In `StructureGuardTests` sind nur die Muster der Split- und Übertrags-Werkzeuge geändert, `isBotPushWired` und seine Fälle nicht.
- `scripts/remoting-roundtrip.test.mjs`: nur der Kommentar zu „ohne Token“ nachgezogen.

Gegenproben (je gebaut, gelaufen, zurückgesetzt; Skript `mutate.py` im Scratchpad):
- Verknüpfungsprüfung in `changeSplits` ohne `tools.IsSome &&` (der `None`-Zweig vor der Verknüpfung entfernt), ganze Suite: genau die neuen Split-Tests rot (3 failed, 1 errored: aufteilen/ändern/aufheben, BB-eigenes Konto, Betrag und Aufteilung, „es bleiben gesperrt“), sonst alles grün; der Fall Übertragszeile bleibt grün, weil er vorher ablehnt.
- Ablehnung der Übertragszeile ausgeschaltet: genau „eine Übertragszeile … wird mit dem Satz abgelehnt“ rot.
- `amountNotChangeableReason true` statt `tools.IsSome`: genau „Betrag und Aufteilung zusammen …“ rot.
- `setEntryTransfer` ohne Ziel mit den alten abgelehnten Werkzeugen (Zustand vor der Task): der Regressionstest rot (vorher Ereignis und Fehlschlag bzw. „nicht verknüpft“).

Gate: `./verify.sh` `VERIFY: PASS` (dotnet 6678 grün, node 465 grün). Der erste Lauf war rot: der neue Fall „es bleiben gesperrt“ nutzte dieselbe `import_id` „YNAB:-12000:2026-10-01:7“ wie `LedgerSplitReadTests` (geteilte In-Memory-DB); jetzt mit eindeutiger Id. `npm run check:readme-delta -- --bc ledger --delta <datei>`: Exit 0.

### README: Bullets ohne fetten Kopf, von Hand nachzuziehen (voller neuer Wortlaut)

Unter `## Key events`:

- *EntryTransferTargetSetInBb* / *EntryTransferTargetClearedInBb* (ledger-qvjvs): Roman hat in BB eine Buchung zum Übertrag gemacht oder ihr Ziel gewechselt (seit ledger-at63w auch bei "Neue Buchung" mit einem Konto als Ziel, im selben Schritt hinter `CashExpenseAdded`) (Payload `OldCategory`, `OldPayee`, `OldTransferAccountId`, `NewTransferAccountId`, `NewTransferAccountName`, `TransferPayeeId`, `NewPayee` = "Transfer : <Kontoname>") bzw. den Übertrag wieder zur normalen Buchung gemacht (Payload `OldTransferAccountId`, `NewCategory` als Option, `OldPayee`, `NewPayee` = Payee aus BB vor dem Übertrag). Version 1, Actor `UserInBb`. `apply`: zum Übertrag ohne Kategorie und ohne Split, `TransferAccountId` gesetzt, `TransferEntryId` leer (der Spiegel verknüpft die neue Gegenbuchung), `PayeeBeforeTransfer` nur aus einer Buchung, die noch kein Übertrag war; zurück mit Kategorie, Payee aus BB, ohne Ziel und Gegenbuchung. Historien-Sätze: "In BB zum Übertrag gemacht: Übertrag → <Konto>", "Übertrags-Ziel in BB geändert: Übertrag → <Konto>", "Übertrag in BB aufgehoben: Kategorie <Name>". Ein gescheiterter Push schreibt `EntryCategorizationWriteBackFailed` mit dem optionalen Feld `BaselineTransferAccountId` (das Ziel, das YNAB vermutlich noch hat; nur geschrieben, wenn gesetzt, Version 1 bleibt lesbar). Bei offenem Fehlschlag vergleicht `observe` dann zusätzlich das Übertrags-Ziel, sobald die Baseline ein Ziel trägt oder der BB-Stand ein in BB gesetzter Übertrag ist; sonst bleibt der Kategorie-Vergleich wie bisher. Ohne YNAB-Ziel (ledger-h5d2n; in der Produktion sind Token und Budget eingerichtet, der Fall ohne YNAB-Ziel hat dort bis Etappe 4 Punkt 7 (Schalter „ohne YNAB“) keinen Aufrufer) schreibt kein Befehl diese beiden Ereignisse: Neue Buchung mit einem Konto als Ziel, `setEntryTransfer` und die Kategorie auf einem Übertrag (`setEntryCategory`) lehnen ab, bis ledger-g6x1m die Gegenbuchung in BB baut.

Unter `## Key commands`, *SplitSetzen*:

- *SplitSetzen*: `Ledger.CommandHandlers.setEntrySplits` (eine Buchung, `TransactionSplit list`) und `retryCategorizationOrSplitWriteBack` ("Erneut senden" für Kategorie und Split, die API-Methode `retryCategorizationWriteBack` ruft es, ADR 0058, `ledger-kxme4`). Reihenfolge wie bei `KategorieÄndern`: erst `EntryRecategorized` (mit `NewSplits`, beim Aufheben mit `NewCategory`), dann der Push; Fehlschlag mit Baseline wie ADR 0055. Abgelehnt werden (Fehler, kein Ereignis, kein schreibender YNAB-Aufruf): leere Liste, einzelne Übertrags-Zeile, Summe ungleich Betrag, unbekannte Kategorie, in YNAB gelöscht, nicht mit YNAB verknüpft, Übertrag zwischen Budget-Konten, Tracking-Konto (Prüfung über `GET .../accounts`), `Reconciled`, Ändern oder Aufheben mit fremder `import_id`. Ziel gleich Ist: `CategoryUnchanged`. Läuft unter der Schreib-Sperre. Ohne YNAB-Ziel (ledger-h5d2n; in der Produktion sind Token und Budget eingerichtet, der Fall ohne YNAB-Ziel hat dort bis Etappe 4 Punkt 7 (Schalter „ohne YNAB“) keinen Aufrufer) gibt es `None` statt der Werkzeuge (`SplitWriteTools option`, ebenso `setEntrySplitsWithAmount`): die Ablehnungen „nicht mit YNAB verknüpft“ und Tracking-Konto entfallen, es bleibt beim Ereignis ohne Push und ohne Fehlschlag (`CategoryNotSent`), eine Übertragszeile in den alten oder neuen Zeilen lehnt der Befehl mit „Eine Aufteilung mit Übertrag lässt sich ohne YNAB noch nicht ändern.“ ab (bis ledger-s2f8v), einen offenen Ersatz mit `replacementPendingWithoutYnabReason`, und `retryCategorizationOrSplitWriteBack` tut nichts.

Unter `## Key commands`, *ÜbertragSetzen*:

- *ÜbertragSetzen*: `Ledger.CommandHandlers.setEntryTransfer` (eine Buchung, `YnabAccountId`, ledger-qvjvs), API `setEntryTransfer` (Validierung `Server.Validation.validateTransferRequest`). Das Ziel prüft der Befehl gegen die Kassenbuch-Konten (`loadTransferAccounts`: `ledger_accounts` mit der `transfer_payee_id` aus dem Spiegel, ohne YNAB-Aufruf, ledger-a7k4t); Werkzeuge als Port `TransferWriteTools`: `Push` (`YnabClient.updateTransfer`) und `FetchPayees` (`YnabClient.getPayees`, nur für ein offenes Ziel ohne gespeicherte Payee). Abgelehnt werden (Fehler, kein Ereignis, kein PUT): unbekannte oder in YNAB gelöschte Buchung, Split-Buchung oder Split-Baseline im offenen Fehlschlag (wie `setEntryCategory`), nicht mit YNAB verknüpft, das eigene Konto, ein Konto, das in `ledger_accounts` fehlt oder geschlossen ist („Das Zielkonto ist kein offenes Budget-Konto“), ein Konto, für das weder `ledger_accounts` noch YNABs Payee-Liste eine Übertrags-Payee kennt. Ziel gleich Ist: `CategoryUnchanged`. Sonst zuerst `EntryTransferTargetSetInBb`, dann der PUT mit `payee_id` = `transfer_payee_id` des Ziels und ohne `category_id` (`TransferWrite.MakeTransfer`; ein 200 ohne `transfer_account_id` gilt als Fehlschlag). Der Weg zurück läuft über `setEntryCategory`: bei einem Übertrag zwischen Budget-Konten schreibt es `EntryTransferTargetClearedInBb` und sendet `category_id`, `payee_id` = null und `payee_name` = Payee aus BB (`TransferWrite.BackToCategory`); `setEntryCategory` lehnt einen solchen Übertrag damit nicht mehr ab. "Erneut senden" (`retryCategorizationOrSplitWriteBack`) sendet bei einem Übertrags-Fehlschlag den BB-Stand über dieselben Wege. Beide laufen unter der Schreib-Sperre. Ohne YNAB-Ziel (ledger-h5d2n; in der Produktion sind Token und Budget eingerichtet, der Fall ohne YNAB-Ziel hat dort bis Etappe 4 Punkt 7 (Schalter „ohne YNAB“) keinen Aufrufer) sind die Werkzeuge `None` (`TransferWriteTools option`): der Befehl lehnt nach den Sperren der Buchung ohne Ereignis und ohne Fehlschlag ab („Ein Übertrag lässt sich ohne YNAB noch nicht setzen.“, vor Verknüpfung, Ziel-Prüfung und Payee-Rückfall), der Weg zurück über `setEntryCategory` mit „Ein Übertrag lässt sich ohne YNAB noch nicht aufheben.“, beides bis ledger-g6x1m.

Unter `## Key commands`, *BetragSetzen*:

- *BetragSetzen* (ledger-m7mye, ADR 0092): `Ledger.CommandHandlers.setEntryAmount` (eine unaufgeteilte Buchung, Betrag mit Vorzeichen), `retryAmountWriteBack` und `setEntrySplitsWithAmount` (Betrag und Zeilen einer aufgeteilten Buchung zusammen, gemeinsamer Ablauf mit `setEntrySplits` in `changeSplits`), API `setEntryAmount: Guid -> AmountChangeRequest -> Async<Result<AmountOutcome, string>>`, `retryAmountWriteBack`, `setEntrySplitsWithAmount: Guid -> SplitsWithAmountRequest -> ...`. Prüfung an der Grenze `Server.Validation.validateAmountChange` (Betrag ohne Vorzeichen, `None` heißt leer, größer 0, höchstens zwei Nachkommastellen, höchstens 1.000.000; Richtung `outflow` oder `inflow`; alle Fehler gesammelt). Unter der Schreib-Sperre zuerst `EntryAmountChangedInBb` (beim Split danach `EntryRecategorized`), dann der Push (`YnabClient.updateAmount`, PUT mit nur `amount`, bzw. der Ersatz); unverändert ohne Ereignis und ohne Aufruf, gesperrt ohne Ereignis und ohne Aufruf (`amountNotChangeableReason` mit der Gegenbuchung als Partner; bei einem Übertrag in `setEntryAmount` und in `retryAmountWriteBack` zusätzlich der Port `IsTrackingAccount`). Bei einem ganzen Übertrag nach erfolgreichem Update zusätzlich `EntryAmountChangedInBb` auf der Gegenbuchung (ledger-t4rk8). Ohne YNAB-Ziel (ledger-h5d2n; in der Produktion sind Token und Budget eingerichtet, der Fall ohne YNAB-Ziel hat dort bis Etappe 4 Punkt 7 (Schalter „ohne YNAB“) keinen Aufrufer) ist der Port `IsTrackingAccount` in `setEntryAmount` `None` (kein Konto gilt als Tracking-Konto, ein ganzer Übertrag ist dann ohnehin mit „Der Betrag eines Übertrags lässt sich ohne YNAB noch nicht ändern.“ abgelehnt), `setEntrySplitsWithAmount` schreibt nur `EntryAmountChangedInBb` und `EntryRecategorized` ohne Ersatz und ohne Fehlschlag, auch an einer nicht verknüpften Buchung, und `retryAmountWriteBack` tut nichts.

Ganz nachlesen (Liste des Gates, Iteration 2): *BuchungÜbernehmen* passt; *KategorieÄndern* passt (der Satz zur Kategorie auf einem Übertrag ohne Ziel steht unter **YNAB-Ziel**, das Verhalten ist unverändert); *SplitSetzen* nachgezogen (oben); *ErfassteBuchungVerwerfen* passt; *BuchungLöschen* passt; *BetragSetzen* nachgezogen (oben); *WartendeÜbernehmen* passt.

Iteration 2 (Verifier-FAIL, nur README_DELTA): Das Delta hat zwei weitere Ersetzungen. **Betrag bearbeiten** ersetzt den veralteten Satz „`setEntrySplitsWithAmount` prüft bis ledger-h5d2n wie mit Ziel“ und nennt den Fall ohne Ziel beim Ersatz. **Split-Sperren (Lesepfad)** sagt jetzt, dass der Befehl nur mit YNAB-Ziel live auf ein Tracking-Konto prüft. Eine Suche in der README nach „ledger-h5d2n“ und nach dem alten Verhalten von Split, Split mit Betrag und Übertrag setzen oder aufheben ohne Ziel ergab sonst nur die schon ersetzten Bullets und *BetragSetzen* (oben). Kein Pfad im Worktree ist geändert: `git diff --quiet eafd225d HEAD` endet mit Exit 0, `git status --short` ist leer. Damit gilt das `VERIFY: PASS` aus Iteration 1. `npm run check:readme-delta -- --bc ledger --delta <datei>` endet mit Exit 0.

### ADR-Nachträge

An ADR 0058 anhängen:

## Nachtrag 2026-12-07 (ledger-h5d2n)
Ohne YNAB-Ziel (ADR 0112 Punkt 3 und 4) bekommt der Split-Schreibweg keine Werkzeuge (`SplitWriteTools option`, `None`). `setEntrySplits` und `setEntrySplitsWithAmount` schreiben dann nur `EntryRecategorized` (mit Betrag davor `EntryAmountChangedInBb`): kein Verknüpfungszwang, keine Prüfung auf ein Tracking-Konto, kein PUT, kein DELETE und POST, kein Fehlschlag, kein Spiegel-Anstoß, Antwort `CategoryNotSent`. Gesperrt bleiben abgeglichene Buchungen, Ändern und Aufheben mit fremder `import_id`, ein offener Ersatz (ohne Ziel mit „Der Ersatz ist in YNAB noch nicht bestätigt. Das geht erst wieder mit YNAB.“) und eine wartende Buchung. Trägt die alte oder die neue Aufteilung eine Übertragszeile, lehnt der Befehl ohne Ziel ab („Eine Aufteilung mit Übertrag lässt sich ohne YNAB noch nicht ändern.“), bis ledger-s2f8v die Gegenbuchungen der Zeilen in BB anlegt (ADR 0112 Punkt 6). „Erneut senden“ tut ohne Ziel nichts. Mit YNAB-Ziel bleibt der Weg dieses ADR unverändert. In der Produktion sind Token und Budget eingerichtet, der Fall ohne Ziel hat dort bis Etappe 4 Punkt 7 (Schalter „ohne YNAB“) keinen Aufrufer.

An ADR 0089 anhängen:

## Nachtrag 2026-12-07 (ledger-h5d2n)
Ohne YNAB-Ziel (ADR 0112) sind die Übertrags-Werkzeuge `None` (`TransferWriteTools option`). `setEntryTransfer` lehnt dann nach den Sperren der Buchung ohne Ereignis und ohne Fehlschlag ab („Ein Übertrag lässt sich ohne YNAB noch nicht setzen.“), vor Verknüpfung, Ziel-Prüfung und dem Rückfall auf YNABs Payee-Liste; der Weg zurück über `setEntryCategory` lehnt wie seit ledger-p4n7c ab („Ein Übertrag lässt sich ohne YNAB noch nicht aufheben.“). Grund: ohne Gegenbuchung in BB stünde das Zielkonto mit falschem Saldo da, und ein Ziel ohne Übertrags-Payee bräuchte eine neue Schema-Version von `EntryTransferTargetSetInBb`. ADR 0112 Punkt 5 und ledger-g6x1m heben die Ablehnung auf. Mit YNAB-Ziel bleibt der Weg dieses ADR unverändert. In der Produktion sind Token und Budget eingerichtet, der Fall ohne Ziel hat dort bis Etappe 4 Punkt 7 (Schalter „ohne YNAB“) keinen Aufrufer.

### Kann-Zeilen (Kann-Sammlung ledger)
- `addLedgerBooking` hat weiter den nicht erreichbaren Zweig `FetchPayees = None` bei `BookAsTransfer`; er hängt an `LedgerBookingTools`, nicht an `TransferWriteTools`, und fiel beim Umbau nicht von selbst weg, deshalb gelassen.
- `setEntryTransfer` und `retryCategorizationOrSplitWriteBack` sind mit einem eingerückten inneren `match tools with` gebaut, um den Diff klein zu halten; ein späterer Umbau könnte den Weg mit Ziel in eine eigene Funktion ziehen.
