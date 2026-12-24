---
id: ledger-t5qsd
title: "Betrag oder Payee öffnen verwirft ein offenes Memo ohne Meldung"
status: done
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

## Outcome

**Verhalten.** `OpenAmountEdit`, `OpenPayeeEdit`, `OpenSplitEditor` und `StartMemoEdit` tun nichts, solange `entryInputOpen` gilt (`src/Client/Components/Ledger/State.fs`), auch ein zweites Öffnen desselben Memos. Nach Speichern oder Abbrechen öffnen alle vier wieder. „Speichern“ im Betrag einer aufgeteilten Buchung wechselt weiter in den Split-Editor.

**Anzeige am PC.** Betrag, Payee-Zeile mit Pfeil und „Aufteilen“ bzw. „Ändern“ sind gedämpft (`opacity-40`), bei einer aufgeteilten Buchung auch die Kategorie-Zeile. Der Grund steht im `title` und kommt aus `inputHeldTitle` (`Types.fs`). Das ist das bisherige `reviewHeldTitle`, verschoben und umbenannt, weil es jetzt auch das Panel bedient. Eine eigene Sperre des Felds hat Vorrang (`payeeLockHint`, `splitActionLockHint`, `memoLockHint`, `categoryHeldTitle` in `View.fs`).

**Neue Zustände im Design-System.** `Detail.amountButton` mit `lockedHint`, `Detail.fieldRowHeld`, `ReviewCard.payeeHeld` und `ReviewCard.optionalFieldHeld`. Alle vier stehen in `standards/frontend/styleguide.md` und unter `/styleguide`.

**Beim Umsetzen entschieden**
- Payee und Memo-Feld der Karte bleiben bei offener Eingabe Knöpfe mit `aria-disabled`. Als reiner Text verlöre der Payee am Handy hinter dem Sheet seine Höhe von 48 px, und der Fokus fände nach dem Schließen nicht zurück. Beide tragen den Grund als `title` (nicht verlangt). Am Memo-Feld ist der Pfeil gedämpft, der Payee sieht aus wie vorher.
- In den gesperrten Zeilen des Panels ist nur der Wert mit dem Pfeil gedämpft, Bezeichnung und „alle zeigen“ bleiben.

**Tests.** 10 neue. Rot vor dem Fix waren 8: 6 der 8 in `secondInputTests` (`src/Tests/LedgerMemoClientTests.fs`: je Weg aus „What“, die Tabelle offene Eingabe mal öffnende Nachricht, die Gründe an den Feldern), je einer in `LedgerReviewClientTests.fs` und `LedgerQuestionWalkTests.fs`. Schon vorher grün waren „nach dem Speichern öffnen alle vier wieder“ und „die eigene Sperre hat Vorrang“, sie sichern bestehendes Verhalten ab. Der Vorrang-Test wurde danach umgeschrieben (feste Erwartungen statt Bedingungen).

**Bestehender Test angepasst.** `LedgerBudgetScopeTests`, „Die Payee-Vorschläge folgen der Sicht“: Er öffnete die Payee-Auswahl zweimal ohne Schließen, jetzt schickt er dazwischen `CancelPayeeEdit`. Die Erwartungen sind unverändert.

**Im Browser geprüft** (Chromium, 1440 px, gemockte API): Bei offenem Memo ließen Klicks auf die gesperrten Felder von Panel und Karte den Entwurf stehen, kein Dialog ging auf, und die Höhen der Felder blieben gleich. Am Handy nicht eigens angesehen. Die Sweeps liefen nicht.

**Gate:** `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-t5qsd.gate.log` (`VERIFY: PASS`), danach keine Datei geändert.

**Bilder** in `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-t5qsd-shots/`: `pc-kassenbuch-memo-offen.png`, `pc-kassenbuch-aufgeteilt-memo-offen.png`, `pc-durchgehen-memo-offen.png`, `pc-fragen-memo-offen.png`, `styleguide-components-detail-amount.png`, `styleguide-components-detail-fields.png`. In den beiden Kassenbuch-Bildern ist „Fragen“ gedämpft, weil im Fixture die Nutzer fehlen, das kommt nicht von dieser Änderung.

**README.** Neues Bullet „Eine Eingabe zur Zeit“ im Delta, dazu drei Handänderungen (auch in `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-t5qsd.hand-ledger.md`). `check:readme-delta` mit `--hand` endet mit Exit 0, „ganz nachlesen“ ist leer.

- ALT: („Erst das Memo speichern oder abbrechen“, `reviewHeldTitle`)
  NEU: („Erst das Memo speichern oder abbrechen“, `inputHeldTitle`)
- ALT: bzw. „Frage zurücknehmen“; gesperrte Knöpfe nennen ihren Grund darunter. Auf einem Konto außerhalb des Budgets fehlt der linke Knopf
  NEU: bzw. „Frage zurücknehmen“; gesperrte Knöpfe nennen ihren Grund darunter, bei einer offenen Eingabe steht er nur im `title` (**Eine Eingabe zur Zeit**, ledger-t5qsd). Auf einem Konto außerhalb des Budgets fehlt der linke Knopf
- ALT: am PC als Dialog, das Ergebnis steht in der Zeile unter dem Hauptknopf mit „Rückgängig“.
  NEU: am PC als Dialog, das Ergebnis steht in der Zeile unter dem Hauptknopf mit „Rückgängig“; ist schon eine Eingabe offen, tut der Tipp nichts (`ReviewCard.optionalFieldHeld`, ledger-t5qsd).
