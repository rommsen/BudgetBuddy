---
id: ledger-h5d5q
title: "„Neue Buchung“: ungültiges Datum und doppeltes Absenden kommen still durch, Bob bucht auf gesperrte Konten"
status: done
type: bug
context: ledger
created: 2026-12-22
completed:
depends_on: [design-system-001-styleguide, ledger-t7ghn]
blocks: []
tags: [client, kassenbuch, bot, bestandsreview]
related_adrs: [0066, 0068, 0084]
related_research: []
prior_art: [ledger-at63w, ledger-p2pgd, ledger-hhgab, banking-import-gc66m]
---

## Why
Gruppe G2 aus dem Bestandsreview ledger vom 2026-12-22 (Bericht: `.agentheim/knowledge/reviews/2026-12-22-ledger.md`), Teil „Buchung anlegen“. Der Teil „Aufteilung“ ist eine eigene Task (ledger-p507t).

## What
### 1. Datum
`src/Client/Components/Ledger/View.fs:5094` verwirft eine ungültige oder leere Eingabe. Im Feld steht dann etwa „31.02.2026“, gebucht wird das alte Datum (meist heute). Künftig hält das Formular die Eingabe, zeigt sie rot mit Hinweis, und „Buchung anlegen“ lehnt mit einem Fehler am Feld ab. Muster ist das Datumsfeld in der Karte ING (banking-import-gc66m).

### 2. Doppeltes Absenden
Geht am Handy die Antwort verloren, bleibt das Formular offen, und ein zweiter Tipp bucht noch einmal (`src/Server/Ledger/CommandHandlers.fs:1233`). Künftig trägt `LedgerBookingRequest` eine Id, die das Formular beim Öffnen bekommt und bis zum Erfolg behält. Der Server nimmt sie als Id der Buchung. Gibt es sie schon, lehnt er ab: „Diese Buchung steht schon im Kassenbuch.“ Er vergleicht keine Inhalte, damit auch eine nach dem Fehler geänderte Eingabe keine zweite Buchung anlegt. Nach jedem Fehlschlag lädt der Client Liste und Kontostände nach, damit eine doch angelegte Buchung zu sehen ist.

### 3. Bobs Zielkonto
`botTargetOf` (`src/Server/BotApi.fs:39`) lehnt auch ein geschlossenes Konto und das Import-Konto ab, mit denselben Sätzen wie „Neue Buchung“ (`bookingAccountClosedText`, `bookingImportAccountText`). Die Grenzen aus ADR 0068 (Bobs Tagesgrenze) bleiben unverändert.

## Acceptance criteria
- [ ] Regressionstest, vor dem Fix rot: Mit ungültigem und mit leerem Datum schickt „Buchung anlegen“ nichts ab, der Fehler steht am Datumsfeld, die Eingabe bleibt stehen.
- [ ] Das Feld trägt bei ungültiger Eingabe roten Rand, Hinweis und `aria-invalid` (Styleguide §2 „Datumsfeld“), gleich in Panel, Dialog und Sheet. „Heute“ und „Gestern“ ersetzen auch eine ungültige Eingabe.
- [ ] Eine ungültige Datumseingabe zählt als angefangene Eingabe (`Capture.inputStarted`). Test.
- [ ] Regressionstest, vor dem Fix rot: Derselbe Aufruf zweimal legt eine Buchung an, bei einem Übertrag samt genau einer Gegenbuchung. Der zweite endet mit „Diese Buchung steht schon im Kassenbuch.“ Ebenso mit geändertem Betrag und gleicher Id.
- [ ] Zwei nacheinander geöffnete Formulare haben verschiedene Ids, auch mit gleichen Werten entstehen zwei Buchungen. Test.
- [ ] Das neue Feld ist optional, ein Aufruf ohne Id bucht wie heute. Die Fixtures in `scripts/` sind angepasst.
- [ ] Nach einem Fehlschlag lädt der Client Liste und Kontostände nach. Test.
- [ ] Bobs Vorschau lehnt geschlossenes Konto und Import-Konto ab, ohne eine Vorschau anzulegen. Je ein Test, vor dem Fix rot.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`; die ledger-README beschreibt den neuen Stand (`npm run check:readme-delta`). Sichtbare UI-Änderung, also dazu einmal die Sweeps.

## Notes
Verfeinert am 2026-12-22. Zeilennummern gelten für Stand 457cb440.
Die Id entsteht in einem Effekt oder kommt als Parameter, nicht in `update`. Fehlertext und roter Rand nutzen den vorhandenen Baustein `DateField`, keine neue Skizze.

## Outcome

**Datum.** Das Formular hält jede Eingabe (`CaptureForm.Date` als `DateField.DateEntry`, `src/Client/Components/Ledger/Capture.fs`). Ist sie ungültig oder leer, ist das Feld sofort rot mit „Datum als TT.MM.JJJJ“ und `aria-invalid`, in Panel, Dialog und Sheet über dieselben `captureFields`. „Buchung anlegen“ schickt dann nichts und legt den Fokus ins Datumsfeld (`RevealCaptureDateError`), bei einem Fehler am Betrag zuerst dorthin. „Heute“ und „Gestern“ ersetzen auch eine ungültige Eingabe. Nach der Kontowahl am Handy steht die ungültige Eingabe wieder im Feld. Eine ungültige Eingabe zählt als angefangen (`Capture.inputStarted`), ein nur geleertes Feld nicht, weil dabei nichts Getipptes verloren geht.

**Doppeltes Absenden.** `LedgerBookingRequest.EntryId` (Option) kommt beim Öffnen aus einem Effekt (`CaptureIdDrawn`) und bleibt bis zum Erfolg. `Ledger.CommandHandlers.addLedgerBooking` prüft als Erstes, ob die Id schon im Kassenbuch steht, und lehnt mit „Diese Buchung steht schon im Kassenbuch.“ ab, ohne Inhalte zu vergleichen. Prüfen und Schreiben laufen unter einer Schreib-Sperre, auch gleichzeitige Aufrufe buchen einmal; dafür nimmt der Kern `recordCashExpense` (vorher `addCashExpenseWith`) die Sperre nicht mehr selbst, das tun `addCashExpense` und `addLedgerBooking`. Eine leere Guid lehnt `validateLedgerBooking` ab. Nach jedem Fehlschlag schickt der Client `RefreshEntries` und `LoadBalances`, auch bei geschlossenem Formular.

**Bob.** `botTargetOf` bekommt das Import-Konto als Parameter und lehnt es wie ein geschlossenes Konto mit den Sätzen von „Neue Buchung“ ab (422 `no_quick_add_account`). Die Grenzen aus ADR 0068 sind unverändert.

**Rot vor dem Fix.** Das alte Verhalten nach dem Bau an fünf Stellen vorübergehend zurückgesetzt (Datum verworfen, keine Id aus dem Formular, Server ohne Id aus dem Aufruf, kein Nachladen, `botTargetOf` ohne die zwei Zweige), damit die Tests kompilieren:
- Datum: „kein Aufruf, nur Fokus ins Datumsfeld bei '31.02.2026'“, tatsächlich `RunSubmitCapture`. Angefangene Eingabe: „ungültiges Datum, Klick auf die Zeile: Formular unverändert“.
- Id: „Id am Aufruf. Expected Some _, was None.“ Server: „erster Aufruf unter der Id“ falsch, bei gleichzeitigen Aufrufen „ein Erfolg. expected: 1, actual: 5“, durch den Host „zweites Mal abgelehnt“ mit `Ok`.
- Nachladen: „expected: [RefreshEntries; LoadBalances], actual: []“.
- Bob: echte Umgebung „expected: Error "Das Konto ist geschlossen.", actual: Ok …“. Die zwei Vorschau-Tests brachen mit `KeyNotFoundException` ab, weil die Vorschau ohne `message` durchkam; danach prüfen sie den Status zuerst. Diese geänderte Reihenfolge lief nicht noch einmal gegen den alten Stand.

**Geänderte Erwartung.** `LedgerBackgroundRefreshTests` verlangte, dass auch ein gescheitertes „Buchung anlegen“ nicht nachlädt. Die Zeile ist entfernt, weil diese Task das Gegenteil verlangt.

**Fixtures.** Der Mock in `scripts/ledger-capture-fixture.mjs` nimmt jeden Rumpf an und brauchte keine Änderung; `scripts/ledger-capture.test.mjs` prüft jetzt die Id am Aufruf.

**Screenshots** (erfundene Daten, für die Prüfliste): `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-h5d5q-shots/datum-rot-412.png` und `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-h5d5q-shots/datum-rot-1440.png`, beide direkt nach dem abgelehnten „Buchung anlegen“ mit „31.02.2026“. Den Dialog der Übersicht habe ich nicht eigens aufgenommen.

**Gate.** `VERIFY: PASS`, Protokoll `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-h5d5q.gate.log`. Es war der zweite volle Lauf: der erste war rot an der oben genannten alten Erwartung in `LedgerBackgroundRefreshTests`. Kein Browser-Test lief in einen Timeout. Die Sweeps sind nicht gelaufen, sie macht der Conductor.

**Berührung mit ledger-etfe2.** Das Nachladen nach dem Fehlschlag steht im Zweig `CaptureSubmitted (Error …)` in `State.fs`, der Zweig `Ok` ist unverändert.

Kann: Der Commit einer schon angelegten Vorschau prüft das Konto nicht noch einmal; schließt Roman das Konto in den 15 Minuten dazwischen, bucht Bob noch darauf (die Task verlangt nur die Vorschau).

**README:** Das Delta ist leer, alle Änderungen stehen als Handänderungen (Teilsätze in langen Bullets, die auch die beiden anderen Worker berühren können). `check:readme-delta` mit `--hand`: Exit 0, 9 Paare, „Ganz nachlesen“ leer. Kein anderer BC betroffen.

### Handänderungen README ledger

- ALT: `addLedgerBooking` über `addCashExpenseWith`, *BuchungErfassen*, ledger-at63w; Konten und Kategorie löst der Befehl vor der Sperre auf)
  NEU: `addLedgerBooking`, *BuchungErfassen*, ledger-at63w; seit ledger-h5d5q läuft der ganze Befehl unter der Sperre: erst die Prüfung, ob die Id der Buchung schon im Kassenbuch steht, dann Konten, Kategorie und Schreiben)
- ALT: stünde es außerhalb des Budgets, lehnte die Vorschau mit 422 `no_quick_add_account` und `botAccountOutsideBudgetText` ab, weil Bobs Buchung immer eine Kategorie trägt, `botTargetOf`, ledger-hhgab; heute wählbar sind nur gespiegelte Konten, alle im Budget)
  NEU: ist es geschlossen oder das Import-Konto (`ynab_default_account_id`), lehnt die Vorschau mit 422 `no_quick_add_account` und den Sätzen von „Neue Buchung“ ab (`bookingAccountClosedText`, `bookingImportAccountText`, ledger-h5d5q), ohne eine Vorschau anzulegen; der Commit einer schon angelegten Vorschau prüft das Konto nicht noch einmal; stünde es außerhalb des Budgets, lehnte sie mit `botAccountOutsideBudgetText` ab, weil Bobs Buchung immer eine Kategorie trägt, ledger-hhgab; alles in `botTargetOf`; heute wählbar sind nur gespiegelte Konten, alle im Budget)
- ALT: „Konto fehlt“ steht unter dem Feld "Konto" (`AccountError`, ohne Fokus).
  NEU: „Konto fehlt“ steht unter dem Feld "Konto" (`AccountError`, ohne Fokus). Das Datumsfeld hält jede Eingabe (`CaptureForm.Date` als `DateField.DateEntry`, ledger-h5d5q): ist sie ungültig („31.02.2026“) oder leer, ist das Feld sofort rot mit „Datum als TT.MM.JJJJ“ und `aria-invalid` (`Capture.dateInvalid`), "Buchung anlegen" schickt nichts und legt den Fokus ins Datumsfeld (`RevealCaptureDateError`), bei einem Fehler am Betrag zuerst dorthin. "Heute" und "Gestern" ersetzen auch eine ungültige Eingabe.
- ALT: und der Kern von `addCashExpense` (`addCashExpenseWith`) wie bei der Barbuchung, nur ins Kassenbuch
  NEU: und der Kern von `addCashExpense` (`recordCashExpense`) wie bei der Barbuchung, nur ins Kassenbuch
- ALT: Payee höchstens 200, Memo höchstens 500 Zeichen; jede Ablehnung ohne Ereignis.
  NEU: Payee höchstens 200, Memo höchstens 500 Zeichen; jede Ablehnung ohne Ereignis. Gegen doppeltes Absenden (ledger-h5d5q) trägt der Aufruf die Id der Buchung (`LedgerBookingRequest.EntryId`): das Formular bekommt sie beim Öffnen (`CaptureIdDrawn`) und behält sie bis zum Erfolg, der Server bucht unter ihr. Steht sie schon im Kassenbuch, auch gelöscht oder verworfen, lehnt er mit „Diese Buchung steht schon im Kassenbuch.“ ab (`bookingAlreadyRecordedText`), ohne die Inhalte zu vergleichen; auch ein nach dem Fehler geänderter Betrag legt also keine zweite Buchung an. Ohne Id (ein älterer Client) vergibt der Server eine neue. Nach jedem Fehlschlag laden Liste und Kontostände nach, damit eine trotz verlorener Antwort angelegte Buchung zu sehen ist.
- ALT: Eine angefangene Eingabe (Betrag, Payee, Memo, ein selbst gewähltes Ziel oder ein laufendes "Buchung anlegen", `Capture.inputStarted`)
  NEU: Eine angefangene Eingabe (Betrag, Payee, Memo, ein selbst gewähltes Ziel, ein ungültig getipptes Datum oder ein laufendes "Buchung anlegen", `Capture.inputStarted`)
- ALT: (ledger-y8xrr: „Buchung anlegen“, „Rückgängig“ nach dem Anlegen,
  NEU: (ledger-y8xrr: „Buchung anlegen“, seit ledger-h5d5q auch nach einem Fehlschlag, „Rückgängig“ nach dem Anlegen,
- ALT: Der Aufrufer reicht die `EntryId` hinein ("Neue Buchung" über den Port `NewEntryId`, Bot-Commit je Vorschau).
  NEU: Der Aufrufer reicht die `EntryId` hinein (Bot-Commit je Vorschau; "Neue Buchung" schreibt über `addLedgerBooking` mit der Id aus dem Aufruf, ohne sie über den Port `NewEntryId`, ledger-h5d5q).
- ALT: Konto und Übertrags-Ziel löst `Validation.resolveLedgerBookingAccounts` auf und lehnt eine Kategorie auf einem Konto außerhalb des Budgets ab (ledger-hhgab).
  NEU: Die Id der Buchung kommt aus `LedgerBookingRequest.EntryId`, nur ohne sie aus `NewEntryId`; steht sie schon im Kassenbuch, lehnt der Befehl als Erstes ab (`bookingAlreadyRecordedText`, ledger-h5d5q), geprüft und geschrieben wird unter einer Sperre. Konto und Übertrags-Ziel löst `Validation.resolveLedgerBookingAccounts` auf und lehnt eine Kategorie auf einem Konto außerhalb des Budgets ab (ledger-hhgab).
