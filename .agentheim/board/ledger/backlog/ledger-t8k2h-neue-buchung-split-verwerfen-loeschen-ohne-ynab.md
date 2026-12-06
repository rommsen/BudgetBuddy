---
id: ledger-t8k2h
title: "Neue Buchung, Split, Übertrag setzen, Verwerfen, Löschen und Wiederherstellen laufen ohne YNAB-Ziel allein in BB"
status: backlog
type: feature
context: ledger
created: 2026-12-06
completed:
depends_on: [ledger-p4n7c]
blocks: []
tags: [etappe-4, ohne-ynab, schreibwege, server]
related_adrs: ["0112", "0091", "0021", "0016"]
related_research: []
prior_art: []
---

## Why
Etappe 4 Punkt 4 (ADR 0112 Punkte 3 und 4). Neue Buchung, Verwerfen, Löschen und Wiederherstellen brechen ohne YNAB
mit „YNAB ist nicht vollständig eingerichtet“ ab, Split und Betrag eines Übertrags scheitern an einer Kontoprüfung
gegen YNAB. Verwerfen und Löschen gehen zuerst zu YNAB (ADR 0091).

## What
Alles nur für den Fall ohne YNAB-Ziel (Entscheidung aus ledger-p4n7c); mit Ziel bleibt jeder Weg unverändert.
- **Neue Buchung** (Kern `addCashExpenseWith`, `CommandHandlers.fs` um 1102): `CashExpenseAdded`, kein Push, kein
  `EntryPushToYnabFailed`, kein Spiegel-Auslöser. Der Abbruch über `bookingYnabAccess` (`Api.fs` um 432) entfällt.
- **Verwerfen einer Erfassung und Löschen:** direkt in BB, ohne YNAB-Aufruf und ohne Verknüpfungszwang.
  `EntryDiscardedInBb` und `EntryDeletedInBb` tragen YNABs Id dann nicht (optionales Feld, neue Schema-Version, alte
  Einträge lesbar).
- **Wiederherstellen:** ohne POST zu YNAB.
- **Split:** ohne Verknüpfungszwang und ohne `IsTrackingAccount` (ohne Ziel gilt kein Konto als Tracking-Konto).
- **Übertrag setzen und aufheben:** ohne Verknüpfungszwang; ein Ziel braucht keine Übertrags-Payee
  (`checkTransferTarget`, `Validation.fs` um 796), BB fragt YNAB nicht danach. Die Gegenbuchung selbst kommt mit
  ledger-g6x1m.
- **Unbekannte Kategorie bei Neuer Buchung** (`resolveCategoryRefWith`, `QueryHandlers.fs` um 1207): kein Rückfall auf
  YNAB, es gilt BBs Kategorienliste.
- Nachträge in ADR 0091 (Verwerfen) und im ADR zum Löschen.
- Nicht hier: die Sperren durch `Reconciled` (Punkt 5), Bob (ledger-c9j4q), Import-Push (banking-import-m7b3z), „Erneut
  senden“ und „Ist neu“ nur soweit sie den Kern teilen.

## Acceptance criteria
- [ ] GIVEN kein YNAB-Ziel und ein YNAB-Port, der wirft, WHEN eine Buchung über „Neue Buchung“ angelegt wird, THEN
      steht `CashExpenseAdded` im Stream, kein Fehlschlag, kein Push, und die Buchung erscheint im Kassenbuch.
- [ ] GIVEN kein YNAB-Ziel, WHEN eine Erfassung verworfen, eine Buchung gelöscht und wiederhergestellt wird, je
      verknüpft und nicht verknüpft, THEN gelingt es ohne YNAB-Aufruf; die Ereignisse sind lesbar, auch alte Einträge
      der vorigen Schema-Version (Rundreise-Test je Version).
- [ ] GIVEN kein YNAB-Ziel, WHEN eine nicht verknüpfte Buchung aufgeteilt und ein Split geändert wird, THEN gelingt es
      ohne Kontoprüfung gegen YNAB.
- [ ] GIVEN kein YNAB-Ziel, WHEN ein Übertrag auf ein Konto ohne bekannte Übertrags-Payee gesetzt und wieder
      aufgehoben wird, THEN gelingt es ohne YNAB-Aufruf.
- [ ] GIVEN kein YNAB-Ziel und eine Kategorie, die nur BBs Liste kennt, WHEN eine Buchung mit ihr angelegt wird, THEN
      gelingt es; eine unbekannte Kategorie wird ohne YNAB-Aufruf abgelehnt.
- [ ] GIVEN ein YNAB-Ziel, THEN verhalten sich alle Wege wie vor der Task (bestehende Tests unverändert grün bis auf
      den Aufbau der Ports).
- [ ] Die Pflichtliste der Test-Doktrin für die betroffenen Endpoints ist nachgezogen (`RemotingEndpointNegativeTests`:
      ohne Token kein Abbruch mehr, dafür ungültige Eingabe).
- [ ] README ledger und die ADR-Nachträge beschreiben beide Fälle; der Fall ohne Ziel ist als ohne Aufrufer bis Punkt
      7 gekennzeichnet.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Angelegt am 2026-12-06 aus der Bestandsaufnahme, noch nicht verfeinert. Die Task ist groß; beim Verfeinern prüfen, ob
  sie in „Neuanlage und Verwerfen/Löschen/Wiederherstellen“ und „Split und Übertrag setzen“ geteilt wird.
- Fundstellen in `CommandHandlers.fs`: `addLedgerBooking` 2691, `discardCapturedBooking` 2770, `changeSplits` 3735
  (Kontoprüfung 3767), `deleteEntry` 3997, `restoreDeletedEntry` 4053, `setEntryTransfer` 2619, `clearTransfer` 2827,
  Übertrags-Payee 2465. In `Api.fs`: Abbrüche 455, 482, 525, 543, `splitWriteTools` 1184, `transferWriteTools` 1223.
- `Reconciled` sperrt weiter Split, Betrag, Löschen und Verwerfen; ohne YNAB friert der letzte Stand ein (Punkt 5).
- Aus dem Review-Lauf über ledger-p4n7c (2026-12-06), als Kriterien aufnehmen beim Verfeinern:
  - Split ohne Ziel schreibt heute das Ereignis und danach einen Fehlschlag aus den abgelehnten `splitWriteTools`;
    „Erneut senden“ tut ohne Ziel nichts, der Fehlschlag bleibt. Ohne Ziel darf beim Split kein Fehlschlag entstehen.
  - Kategorie auf einem Übertrag (`clearTransfer`) lehnt seit dem Review ohne Ziel ausdrücklich ab. Diese Task hebt
    die Ablehnung auf und baut den Weg.
  - Betrag eines ganzen Übertrags lehnt seit dem Review ohne Ziel ausdrücklich ab (vorher nur über den Nebeneffekt
    von `IsTrackingAccount`). Fällt hier die Tracking-Prüfung, bleibt diese Ablehnung stehen, bis ledger-g6x1m die
    Gegenbuchung nachzieht.
  - `splitWriteTools` und `transferWriteTools` lesen seit dem Review über `YnabTarget.readWith`, lehnen ohne Ziel aber
    noch ab; hier werden sie zur Option.
