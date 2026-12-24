---
id: ledger-t5qsd
title: "Betrag oder Payee öffnen verwirft ein offenes Memo ohne Meldung"
status: backlog
type: bug
context: ledger
created: 2026-12-24
completed:
depends_on: [design-system-001]
blocks: []
tags: [review, detail]
related_adrs: [0062, 0092]
related_research: []
prior_art: [ledger-qbt3r, ledger-cyd1t]
---

## Why
Getipptes geht ohne Meldung verloren, wie bei `ledger-qbt3r`, nur auf einem anderen Weg.

## What
Am PC steht das Memo-Feld im Panel, die übrigen Felder bleiben daneben und auf der Karte im Durchgehen erreichbar. Drei Wege verwerfen
den Entwurf still (am Code geprüft, 2026-12-24):

1. **Betrag oder Payee:** `OpenAmountEdit` und `OpenPayeeEdit` setzen `MemoEdit = None`.
2. **Aufteilen:** `OpenSplitEditor` lässt das Memo offen, der Editor verdeckt es. × und Esc verwerfen dann zuerst das unsichtbare Memo
   (`detailCloseStep`, `KeyLeave`), erst der zweite Druck schließt den Editor.
3. **Memo noch einmal:** `StartMemoEdit` bei schon offenem Memo setzt den Entwurf auf den gespeicherten Text zurück. Erreichbar über das
   Memo-Feld der Karte „Fragen an dich“, während das Memo im Panel offen ist.

Regel wie bei `ledger-qbt3r`: Solange an der Buchung eine Eingabe offen ist (`entryInputOpen`, auch ohne Änderung), öffnet keine zweite.
Der Knopf ist gesperrt und nennt den Grund. Nur `src/Client`, kein Server.

## Acceptance criteria

**Verhalten**
- [ ] Ist eine Eingabe offen (Memo, Betrag, Payee oder Split-Editor), tun `OpenAmountEdit`, `OpenPayeeEdit`, `OpenSplitEditor` und `StartMemoEdit` nichts: Feld und Entwurf bleiben, es geht kein Aufruf hinaus. Das gilt im Kassenbuch, im Durchgehen und bei „Fragen an dich“.
- [ ] `StartMemoEdit` bei schon offenem Memo derselben Buchung lässt den Entwurf stehen.
- [ ] Nach Speichern oder Abbrechen öffnen alle vier wieder wie bisher.
- [ ] „Speichern“ im Betrag einer aufgeteilten Buchung öffnet weiter den Split-Editor mit dem neuen Betrag (`AmountSaveOpensSplitEditor`).

**Anzeige am PC bei offenem Memo**
- [ ] Im Panel sind der Betrag, die Payee-Zeile samt Pfeil und „Aufteilen“ bzw. „Ändern“ gedämpft und ohne Wirkung, ihr `title` nennt den Grund „Erst das Memo speichern oder abbrechen“. Bei einer aufgeteilten Buchung gilt das auch für die Kategorie-Zeile samt Pfeil, weil sie den Split-Editor öffnet.
- [ ] Der Grund kommt aus derselben Funktion wie an den Knöpfen der Karte (heute `reviewHeldTitle`), kein zweiter Satz Texte.
- [ ] Hat ein Feld eine eigene Sperre (abgeglichen, Übertrag, gelöscht), bleibt deren Grund stehen und hat Vorrang.
- [ ] Der Payee auf der Karte im Durchgehen und bei „Fragen an dich“ wirkt bei offener Eingabe nicht.
- [ ] Die Kategorie-Auswahl einer nicht aufgeteilten Buchung, „Geprüft“, „fragen“ im Panel des Kassenbuchs, „alle zeigen“, „Regel anlegen“ und die Historie bleiben, wie sie sind.

**Tests und Doku**
- [ ] Regressionstests unter .NET, vor dem Fix rot, mit Kommentar zum Bug (Doktrin Punkt 8): je Weg aus „What“ einer mit getipptem Entwurf, dazu die Kombinationen aus offener Eingabe und öffnender Nachricht als Tabelle.
- [ ] Neue Zustände eines DS-Bausteins (Betrag mit Sperrgrund) stehen im Styleguide-Text und unter `/styleguide`.
- [ ] Die ledger-README beschreibt die Sperre.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Quelle: zwei Agents im Review-Lauf zu ledger-qbt3r. Weg 2 und 3 sind beim Verfeinern am Code dazugekommen.

- Ansatz: eine gemeinsame Prüfung in `State.fs` (`amountEditOpenable` und `payeeEditOpenable` prüfen heute nur `SplitEditor.IsNone`), dazu `OpenSplitEditor` und `StartMemoEdit`. Die Zeilen `MemoEdit = None` und `AmountEdit = None` in den Öffnen-Zweigen sind danach überflüssig und fallen weg.
- `Detail.amountButton` kennt keinen Sperrgrund, `pickerArrow`, `forwardArrow`, `fieldBlockAction` und `rowAction` schon (`lockedHint`).
- Der Grund steht nur im `title`, ohne Textzeile unter dem Feld: Das offene Memo mit „Speichern“ und „Abbrechen“ steht direkt daneben, und Zeilen, die beim Öffnen aufgehen, schöben das Panel. Beim Verfeinern entschieden, Punkt für die Prüfliste.
- Am Handy ersetzt die Eingabe den Inhalt des Sheets, dort ist keiner der drei Wege erreichbar. Sichtbar ändert sich nur der PC.
- Nicht Teil: Klick auf eine andere Buchung in der Liste, „alle zeigen“, Navigation und „Zurück“ mit offener Eingabe. Das löst der Nutzer selbst aus (Abgrenzung wie bei `ledger-qbt3r`).
