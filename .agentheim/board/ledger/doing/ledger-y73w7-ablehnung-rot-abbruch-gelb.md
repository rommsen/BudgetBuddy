---
id: ledger-y73w7
title: "Kassenbuch, einzelne Buchung: Eine Ablehnung ist überall rot, ein Abbruch gelb und „unklar“, danach liest BB die Buchung neu"
status: doing
type: bug
context: ledger
created: 2026-12-30
completed:
depends_on: [design-system-001]
blocks: [ledger-v8ejy]
tags: [rueckmeldung, detail]
related_adrs: [0098]
related_research: []
prior_art: [ledger-cmd1j, ledger-g6jy5, infrastructure-wk8wp]
---

## Why
Dieselbe Farbe soll in Kassenbuch und Budget dasselbe heißen (Roman, Prüfliste, 2026-12-30: Punkte `w20-cmd1j-gelb-oder-rot` und
`w27-wk8wp-kassenbuch-farbe`). Heute ist es im Kassenbuch zweimal verkehrt:
- Lehnt BB eine Änderung ab, zeigt das neu geöffnete Detail eine gelbe Leiste (`noticeView`), obwohl es ein Fehler ist.
- Bricht der Aufruf ab, steht rot „Nicht geändert: keine Verbindung zum Server“, obwohl die Änderung angekommen sein kann.

## Stand im Code (2026-12-30)
- Der Vertrag trennt beides schon: Eine Ablehnung ist `Ok (Error text)`, ein Abbruch eine Ausnahme. `Ledger/State.fs` macht im
  Fehlerzweig von `Cmd.OfAsync.either` aus beidem `Error (Retry.failureText ex)`. Server und `src/Shared` ändern sich nicht.
- Rückfragen trennen es bereits: `QuestionFailure` (`QuestionRejected`, `QuestionAnswerLost`), `questionFailedNote`, `rereadQuestion`.
  Das Budget hat dafür `CallFailure` (`CallRefused`, `CallBroken`) in `Budget/Balance.fs`, das nach dem Kassenbuch kompiliert.
- Die Zeile im Durchgehen kann Gelb schon: `LastAnswerLost`. `Feedback.rowLost` und `ErrorDisplay.inlineAttention` gibt es auch.
- Kategorie, Memo, Betrag, Payee und Aufteilung senden den Zielwert, kein Delta. Kam die Änderung an, ist ein zweites Senden ohne Wirkung
  („Unchanged“).

## What
**1. Ein Typ.** `CallFailure` zieht an eine Stelle, die vor beiden Bereichen kompiliert (`Client/Types.fs` oder `Retry.fs`). Budget und
Rückfragen nutzen ihn mit, `QuestionFailure` entfällt. `SaveFailure` in Einstellungen und Kategorien bleibt, wie es ist.

**2. Diese Befehle unterscheiden Ablehnung und Abbruch,** jeweils samt „Rückgängig“: Prüfvermerk (Knopf und Wisch), Kategorie,
Übertrag, Memo, Betrag, Payee, Aufteilung (auch mit neuem Betrag), Buchung löschen und wiederherstellen, das Zurücknehmen einer neu
angelegten Buchung.

**3. Ablehnung: rot,** Texte wie heute. Neu rot sind die Leiste im Detail für Prüfvermerk, Kategorie, Rückfrage, Memo und Betrag und der
Hinweis zum Prüfvermerk an der Zeile. `Detail.notice` bekommt dafür einen roten Ton.

**4. Abbruch: gelb,** an demselben Platz wie heute der Fehler (am Feld, im offenen Editor, in der Zeile des Durchgehens, in der Leiste, im
Toast). Satzbau: „Ob die Kategorie geändert ist, ist unklar: <Grund>.“, bei den anderen Befehlen entsprechend. Als Abbruch zählt jede
Ausnahme des Aufrufs, wie im Budget, also auch ein Serverfehler mit Kennung.

**5. Neu lesen nach einem Abbruch.** BB lädt dasselbe nach wie nach einem Erfolg (`afterBookingChange` mit der Art des Befehls), denn die
Änderung kann angekommen sein. Bei Beträgen heißt das auch Kontostände, Liste und Kategorien.

**6. Wann der gelbe Hinweis geht.** Er geht, sobald BB die Buchung nach dem Abbruch neu gelesen hat, egal auf welchem Weg (Neulesen der
Buchung oder der Liste, auch bei Rückkehr in den Vordergrund). Das Feld zeigt dann den Stand des Servers. Scheitert das Lesen, bleibt er
stehen. Eine Antwort, die vor dem Abbruch gestartet wurde, zählt nicht.
In der Zeile des Durchgehens bleibt der Hinweis mit „Erneut“ bis zur nächsten Aktion, wie heute bei Rückfragen.

**7. Offene Eingaben.** Memo, Betrag, Payee-Auswahl und Aufteilung bleiben nach Ablehnung und Abbruch mit dem Entwurf offen. Das Neulesen
ändert die Buchung dahinter, nie den Entwurf, auch wenn schon weitergetippt wurde. Der gelbe Hinweis im Editor bleibt dabei stehen, bis
gespeichert oder abgebrochen wird. „Speichern“ sendet den Entwurf noch einmal.

Gelb bleiben „doppelt?“ (`PossibleDuplicateNotice`) und „Liste nicht mehr aktuell“. „Seite nicht gewechselt“ bleibt neutral.

**Nicht hier:** Sammelaktionen, „Neue Buchung“ und die Entscheidungen im Durchgehen (ledger-v8ejy).

## Acceptance criteria
- [ ] Es gibt einen Typ für Ablehnung und Abbruch. Kassenbuch und Budget nutzen ihn, `QuestionFailure` gibt es nicht mehr.
- [ ] Je Befehl aus Punkt 2 und je „Rückgängig“: `Ok (Error …)` ergibt Rot, eine Ausnahme Gelb mit „unklar“. Tests in den `Ledger*ClientTests.fs`, vor der Änderung rot.
- [ ] Ein Struktur-Wächter schlägt an, wenn ein Befehl aus Punkt 2 seine Ausnahme wieder als Ablehnung weitergibt, mit Gegenbeweis.
- [ ] Das neu geöffnete Detail zeigt eine Ablehnung rot und einen Abbruch gelb, „doppelt?“ weiter gelb.
- [ ] Der Hinweis zum Prüfvermerk an der Zeile der Liste ist bei einer Ablehnung rot, bei einem Abbruch gelb.
- [ ] Nach einem Abbruch werden Buchung und, bei bewegtem Geld, Kontostände, Liste und Kategorien neu gelesen.
- [ ] Kam die Änderung an, zeigt das Feld nach dem Neulesen den neuen Wert, und der gelbe Hinweis ist weg. Kam sie nicht an, steht der alte Wert da, ebenfalls ohne Hinweis.
- [ ] Scheitert das Neulesen, bleibt der gelbe Hinweis. Liest BB später die Liste mit dieser Buchung, geht er.
- [ ] Eine Leseantwort von vor dem Abbruch entfernt den Hinweis nicht.
- [ ] Bricht das Speichern von Memo, Betrag, Payee oder Aufteilung ab und tippt der Nutzer weiter, bleibt der Entwurf beim Neulesen unverändert.
- [ ] Kam ein Löschen trotz Abbruch an, zeigt die Liste die Buchung nach dem Neulesen nicht mehr als vorhanden, und das Detail bietet kein zweites Löschen an.
- [ ] `/styleguide` zeigt `Detail.notice` in Rot. `standards/frontend/styleguide.md` (Regel „Aufruf gescheitert“) nennt die Farben für Kassenbuch und Budget und das Verschwinden des Hinweises.
- [ ] Der längste gelbe Satz bricht bei 412 px um und ragt nicht heraus, auch im Memo-Editor und im Sheet „Betrag“.
- [ ] Die Farben wirken im Detail so wie im Budget, Rot nicht zu laut. [human-eye]

## Notes
- Keine Skizze: Farben und Satzbau kommen aus dem Budget.
- Beim Verfeinern festgelegt, gehört nach dem Bau als Punkt (b) in die Prüfliste: Der gelbe Hinweis verschwindet nach dem Neulesen ohne eigene
  Meldung, ob die Änderung ankam. Man sieht es am Wert.
- Ein Teil ersetzt Zeile 22 der Kann-Sammlung ledger-k4n2s.
