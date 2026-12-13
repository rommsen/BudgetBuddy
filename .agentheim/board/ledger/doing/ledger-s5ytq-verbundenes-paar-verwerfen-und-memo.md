---
id: ledger-s5ytq
title: "Verbundenes Paar: Verwerfen einer Erfassung löst die Verbindung statt die vorhandene Buchung wegzunehmen, und das Memo folgt nicht auf eine vorhandene Buchung (ohne YNAB-Ziel)"
status: doing
type: bug
context: ledger
created: 2026-12-13
completed:
depends_on: [ledger-g4d0b, ledger-xbgv2]
blocks: []
tags: [uebertrag, gegenbuchung, ohne-ynab, memo, verwerfen]
related_adrs: ["0113", "0091", "0062"]
related_research: []
prior_art: [ledger-g4d0b, ledger-xbgv2, ledger-g6x1m, ledger-n2c7d]
---

## Why
Zwei Funde aus `/code-review 6af28b74..HEAD` (2026-12-13), beide nach ledger-g4d0b und ledger-xbgv2. Seitdem kann die
andere Seite eines Übertrags eine Buchung sein, die schon vorher im Kassenbuch stand (verbunden beim Setzen, oder ein
Import, der BBs Gegenbuchung ersetzt hat). Zwei Wege behandeln sie noch wie BBs eigene Gegenbuchung:

1. **Verwerfen nimmt eine echte Buchung mit (Geld).** `discardCapturedBooking` (`src/Server/Ledger/CommandHandlers.fs`
   um Zeile 3554) gibt der anderen Seite immer `CounterpartRemoved PartnerDiscarded`. Beispiel: Tagesgeld hat einen
   importierten Eingang +200 €. Roman erfasst −200 € auf dem Girokonto, setzt „Übertrag auf Tagesgeld“, BB verbindet den
   Import. Roman verwirft die Erfassung: der Bankimport ist weg, der Tagesgeld-Saldo 200 € zu niedrig.
2. **Memo überschreibt den Verwendungszweck.** `setEntryMemo` (um Zeile 5689) gibt der anderen Seite immer
   `MemoFollowed newMemo`. Bei einer verbundenen vorhandenen Buchung oder einem Import überschreibt das ihr Memo (etwa
   den Verwendungszweck der Bank), und nach dem Aufheben kommt es nicht zurück.

Roman hat am 2026-12-13 beide Fixes freigegeben, für 2 den Vorschlag „Memo folgt nur auf BBs eigene Gegenbuchung“.
Damit ändert sich die Festlegung aus ledger-g4d0b („danach wie bei jedem Paar“) für das Memo.

## What
Ohne YNAB-Ziel unterscheiden Verwerfen und Memo-Folge, ob die andere Seite **BBs eigene Gegenbuchung** ist (erstes
Ereignis `TransferCounterpartAddedInBb`) oder eine **vorhandene Buchung** (verbunden über `TransferCounterpartLinkedInBb`
oder ein Import, der eine Gegenbuchung ersetzt hat):

- **Verwerfen** einer Erfassung, deren andere Seite eine vorhandene Buchung ist, löst die Verbindung
  (`TransferPairChange.CounterpartUnlinked`, `TransferCounterpartUnlinkedInBb`, mit der Kategorie von vor dem Verbinden,
  wie Aufheben in ledger-g4d0b) statt sie wegzunehmen. Die vorhandene Buchung lebt weiter, ist kein Übertrag mehr, trägt
  ihren Payee, ihr Memo und ihre Kategorie von davor. Bei BBs eigener Gegenbuchung bleibt es beim Wegnehmen.
- **Memo-Folge** (`MemoFollowed`) gibt es nur noch, wenn die andere Seite BBs eigene Gegenbuchung ist. Eine vorhandene
  Buchung behält ihr Memo, egal an welcher Seite Roman das Memo ändert.
- Löschen bleibt wie heute (F3). Mit YNAB-Ziel ändert sich nichts.

## Acceptance criteria
- [ ] Regressionstest, vor dem Fix rot: Erfassung (Bargeld) mit Übertrag, verbunden mit einem Bankimport im Zielkonto;
      Verwerfen schreibt an der Erfassung das Verwerfen und an der anderen Seite `TransferCounterpartUnlinkedInBb`, kein
      `TransferCounterpartRemovedInBb`; der Import lebt, ist kein Übertrag, Payee, Memo und Kategorie von davor; Saldo des
      Zielkontos unverändert. Test im CommandHandler gegen die Speicher-Datenbank.
- [ ] Dasselbe, wenn die andere Seite eine Erfassung ist (verbunden, kein Bankimport), und wenn sie ein Import ist, der
      eine Gegenbuchung ersetzt hat (ledger-xbgv2).
- [ ] Verwerfen einer Erfassung, deren andere Seite BBs eigene Gegenbuchung ist, nimmt sie weiter weg (bestehender Test
      bleibt grün, sonst einer dazu).
- [ ] Regressionstest, vor dem Fix rot: Memo ändern an einer Seite eines verbundenen Paars lässt das Memo der vorhandenen
      Buchung unverändert, von beiden Seiten aus; nach dem Aufheben steht ihr ursprüngliches Memo noch da.
- [ ] Memo ändern an einer Seite, deren andere Seite ein Import ist, der eine Gegenbuchung ersetzt hat: das Memo des
      Imports bleibt (Test).
- [ ] Memo ändern an einer Seite, deren andere Seite BBs eigene Gegenbuchung ist: die Gegenbuchung trägt das neue Memo wie
      bisher (bestehender Test bleibt grün).
- [ ] Die Unterscheidung „BBs eigene Gegenbuchung oder vorhandene Buchung“ ist eine reine Funktion im Domain-Modul mit
      eigenem Test, und beide Wege nutzen sie.
- [ ] Gibt die Antwort des Verwerfens dem Client die andere Seite zurück (wie `OtherSideEntryId` in ledger-g4d0b), lädt
      der Client sie neu, wenn sie geladen ist; sonst ein Test, der zeigt, dass die Liste nach dem Verwerfen den neuen
      Stand der anderen Seite zeigt.
- [ ] README ledger: **Andere Seite nachführen**, **Erfasste Buchung verwerfen (Rückgängig)** und **Übertrag (Paar)**
      nennen beide Regeln; Nachtrag in ADR 0113 (Memo-Folge nur auf BBs eigene Gegenbuchung, Verwerfen löst bei einer
      vorhandenen Buchung). Delta durch `npm run check:readme-delta` mit `--unwired ledger-s5ytq` (ohne Aufrufer in der
      Produktion bis zum Schalter „ohne YNAB“).

## Notes
- Code-Orte: `discardCapturedBooking` und `setEntryMemo` in `src/Server/Ledger/CommandHandlers.fs`,
  `transferPairEvents`, `linkedPairCategoryOnUnlink`, `TransferPairChange` in `src/Server/Ledger/Domain.fs`.
- Dritter Fund aus demselben Review (Lösen bei Konten, die nur in BB geführt werden) steht schon in der Kann-Sammlung
  ledger und gehört nicht hierher.
- Keine sichtbare Oberfläche neu: Verwerfen meldet wie heute (Rückgängig an „✓ Angelegt“).
