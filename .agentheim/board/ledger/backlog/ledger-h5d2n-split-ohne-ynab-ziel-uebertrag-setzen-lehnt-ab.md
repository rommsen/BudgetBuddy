---
id: ledger-h5d2n
title: "Split ohne YNAB-Ziel allein in BB; Übertrag setzen und aufheben lehnen ohne Ziel ausdrücklich ab bis ledger-g6x1m"
status: backlog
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
