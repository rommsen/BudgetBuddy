---
id: ledger-y73w7
title: "Kassenbuch, einzelne Buchung: Eine Ablehnung ist überall rot, ein Abbruch gelb und „unklar“, danach liest BB die Buchung neu"
status: done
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

## Verifier note (iteration 1)

**REASONS:** Bricht das Speichern von Memo oder Betrag ab, kam die Änderung aber an, und tippt der Nutzer danach „Speichern“, schließt der Editor ohne Aufruf, räumt aber `MemoRows` und `AmountRows` nicht auf. Im Detail steht dann wieder die gelbe Leiste „Unklar“ über dem richtigen Wert (Punkte 6 und 7). Ein Test dazu fehlte. Alles Übrige ist geprüft und in Ordnung.
**SUGGESTED_FIX:** Beim Schließen ohne Aufruf und beim Öffnen der Aufteilung aus „Betrag“ die Zeile entfernen, dazu Tests.
**ITERATION_HINT:** likely-fixable
**Behoben:** vom Conductor, zwei Tests vorher rot. Dazu ein README-Satz zum gescheiterten Wiederherstellen ohne Zeile.

## Outcome

Ein Befehl an einer einzelnen Buchung scheitert jetzt auf zwei erkennbare Arten: abgelehnt rot mit dem Grund des Servers (Texte wie bisher), abgebrochen gelb mit „Ob die Kategorie geändert ist, ist unklar: <Grund>.“. Nach einem Abbruch liest BB neu, der gelbe Hinweis geht mit diesem Lesen.

**Aufbau (für ledger-v8ejy):**
- `src/Client/Retry.fs`: `CallFailure` (`CallRefused`, `CallBroken`), aus `Budget/Balance.fs` hierher gezogen. `Retry.sending` trennt Ablehnung und Ausnahme an einer Stelle, alle Einzelbefehle und die Rückfragen laufen darüber. `QuestionFailure` ist weg.
- `src/Client/Types.fs`: `FailureLine` (Ton, Titel, Grund) mit `ofFailure`, `sentence`, `note`: aus einem Fehlschlag werden Farbe und Satz, einmal für alle Plätze.
- `src/Client/Components/Ledger/State.fs`: `brokenCallOf` ordnet jeder abgebrochenen Antwort Buchung und mögliche Folge zu, `update` merkt den Abbruch (`noteBrokenCall`) und lädt nach (`afterBrokenCall`). `settleUnclear` nimmt die gelben Hinweise beim Lesen weg. `BrokenCalls` zählt die Abbrüche, jedes Lesen trägt die Zahl seines Starts, so zählt eine ältere Antwort nicht.
- ledger-v8ejy ergänzt Messages in `brokenCallOf`, die Liste `entryCommands` im Wächter und streicht `notYetSeparated`.

**Kriterien und Belege** (neue Tests in `src/Tests/LedgerBrokenCallClientTests.fs`, wenn nicht anders genannt):
- Ein Typ, `QuestionFailure` weg: Compiler, `BalanceClientTests`, `LedgerQuestionClientTests`.
- Je Befehl und je „Rückgängig“ rot oder gelb mit „unklar“: Tabelle über 20 Antworten mit offenem und geschlossenem Detail, dazu Karte und Editoren. Rot vorher: 97 der damals 144 Tests rot, als Ablehnung und Abbruch noch gleich behandelt wurden (Typen schon umgestellt, Verhalten wie vor der Task), Namen in `.worktrees/.results/ledger-y73w7.red.txt`.
- Struktur-Wächter mit Gegenbeweis: `StructureGuardTests`, „Einzelbefehle des Kassenbuchs trennen Ablehnung und Abbruch“.
- Leiste im Detail rot, gelb, „doppelt?“ gelb: `detailNoticeProps`-Tests. Hinweis an der Zeile rot oder gelb: `reviewMarkHintFor`-Test und Bilder.
- Neu gelesen werden Buchung und bei bewegtem Geld Kontostände, Liste, Kategorien. Seitenleiste, Budget und Übersicht folgen wie nach einem Erfolg (`LedgerChangeFollowUpsTests`).
- Angekommen, nicht angekommen, Lesen gescheitert, spätere Liste, ältere Antwort, Löschen angekommen: je Befehl gegen einen gespielten Server.
- Entwürfe bleiben beim Neulesen und Weitertippen: Memo, Betrag, Payee, Aufteilung.
- `/styleguide` zeigt `Detail.notice` in Rot, `standards/frontend/styleguide.md` §8 „Aufruf gescheitert“ nennt Farben und Verschwinden, §5 und §7.13 sind nachgezogen.
- 412 px: Der Sweep-Zustand `kassenbuch-betrag-feldfehler` (erweitert, kein neuer) prüft den längsten gelben Satz im Memo-Editor und im Sheet „Betrag“ auf Umbruch und Überstand. Einzeln gelaufen, ohne Verstoß; danach änderten sich nur der Hinweis unter dem Feld und ein Satz zum Prüfvermerk. Die ganzen Sweeps liefen nicht.
- [human-eye] offen für Roman. Bilder für 412 px und PC in `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-y73w7-shots/` (`<412|pc>-<rot|gelb|gelb-lang>-<detail-feld|detail-leiste|memo|betrag|liste|durchgehen>.png`), selbst angesehen: Rot ist nur getönt.

**Selbst entschieden, für die Prüfliste:**
- Auch die gelbe Meldung in Leiste und Toast geht mit dem Neulesen (`WithdrawFeedback`), eine neuere Meldung bleibt. ADR 0098 sagt „bis zur nächsten Aktion“, die Task nennt als Ausnahme nur die Zeile im Durchgehen.
- In der Leiste des Details und an der Zeile steht nach einem Abbruch „Unklar“ und dahinter der ganze Satz.
- Tippen nimmt nur eine Ablehnung weg, der gelbe Hinweis bleibt bis Speichern oder Abbrechen.
- Steht Memo oder Betrag im Editor offen, zeigt die Leiste des Details dessen Fehler nicht zusätzlich. Vorher stand er dort ein zweites Mal, auch nach einer Ablehnung.
- Der Grund an der Zeile der Liste bricht um statt mit „…“ zu enden. In der Zeile des Durchgehens laufen gelbe Sätze auf bis zu drei Zeilen, die Höhe bleibt.
- Die Zeile „gelöscht“ steht nach einem unklaren Wiederherstellen gelb und danach wieder als „gelöscht“ oder als Buchung.

**Rückfragen:** Texte unverändert. Neu ist, dass ihr gelber Hinweis im Detail und in der Leiste mit dem Neulesen geht. Bei „Fragen an dich“ räumt weiter `settleQuestionWalk` auf.

**Unverändert für ledger-v8ejy:** Sammelaktionen zu Prüfvermerk und Kategorie, „Neue Buchung“, „Passt“, „Ist neu“, „Verwerfen“ und „Gegenbuchung zurückholen“ zeigen einen Abbruch weiter rot. „Rückgängig“ nach „Passt“ nutzt den Prüfvermerk-Befehl und ist umgestellt.

**Gate:** `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-y73w7.gate.log`, `VERIFY: PASS` (Expecto 7826, node 595). Danach keine Datei geändert.

**README:** Budgeting braucht kein Delta, der Typ stand dort nicht und das Verhalten ist gleich. Design-System: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-y73w7.delta-design-system.iter-1.json`. Handänderungen je BC in `ledger-y73w7.hand-ledger.md` und `ledger-y73w7.hand-design-system.md` im selben Ordner. Prüfung mit Exit 0, beide Aufrufe brauchen die Handdatei des anderen BC per `--also`, weil `saveErrorMessage` in beiden READMEs stand. „Ganz nachlesen“: keine Einträge.

Handänderungen ledger-README:
- ALT: oder ein gescheiterter Befehl zu Prüfvermerk, Kategorie, Rückfrage, Memo oder Betrag;
  NEU: oder ein gescheiterter Befehl zu Prüfvermerk, Kategorie, Rückfrage, Memo oder Betrag, abgelehnt rot, unklar gelb (**Ablehnung und Abbruch**; `detailNoticeOf`: solange der Editor von Memo oder Betrag offen ist, steht dessen Fehler nur dort);
- ALT: kein Toast; ein abgelehntes Speichern steht nur im Editor (`Problem`).
  NEU: kein Toast; ein gescheitertes Speichern steht nur im Editor (`Problem`), abgelehnt rot, abgebrochen gelb (**Ablehnung und Abbruch**).
- ALT: Eine Ablehnung zeigt der Client rot als „Rückgängig nicht möglich“ mit dem Grund.
  NEU: Eine Ablehnung zeigt der Client rot als „Rückgängig nicht möglich“ mit dem Grund, einen Abbruch gelb als „Ob die Buchung zurückgenommen ist, ist unklar: <Grund>.“ (**Ablehnung und Abbruch**).
- ALT: der Grund steht rot unter dem Knopf („Nicht gelöscht: <Grund>“, `ErrorDisplay.inline'`, `Model.DeleteFailure`, kein Toast, ledger-k68sd).
  NEU: der Grund steht rot unter dem Knopf („Nicht gelöscht: <Grund>“, `ErrorDisplay.fieldProblem`, `Model.DeleteFailure`, kein Toast, ledger-k68sd). Bricht der Aufruf ab, steht dort gelb „Ob die Buchung gelöscht ist, ist unklar: <Grund>.“, und BB liest Buchung und Liste neu: kam das Löschen an, ist die Buchung aus der Liste, und das Detail zeigt sie als gelöscht ohne den Knopf (ledger-y73w7).
- ALT: Ein Fehler macht die Zeile rot mit Grund, „Rückgängig“ bleibt;
  NEU: Eine Ablehnung macht die Zeile rot mit Grund, ein Abbruch gelb mit „Ob die Buchung wiederhergestellt ist, ist unklar: <Grund>.“, bis die Liste oder die Buchung neu gelesen ist, dann steht die Buchung wieder da oder die Zeile sagt wieder „gelöscht“ (ledger-y73w7); „Rückgängig“ bleibt;
- ALT: Ein abgelehnter Payee steht bei offener Auswahl als Feldfehler unter der Suche, sonst rot unter „Payee“.
  NEU: Ein abgelehnter Payee steht bei offener Auswahl als Feldfehler unter der Suche, sonst rot unter „Payee“, ein abgebrochenes Speichern gelb an derselben Stelle (**Ablehnung und Abbruch**).
- ALT: als `SplitEditorState.SaveError` über "Speichern" im Fuß (`Feedback.sheetLine` über `SplitEditor.saveErrorMessage`: „Aufteilung nicht gespeichert“ vorne, der Grund dahinter, Panel und Sheet), ohne Toast; ist der Editor zur Antwort schon zu, kommt der Toast. Die nächste Eingabe oder das nächste Speichern nimmt den Fehler zurück.
  NEU: als `SplitEditorState.SaveError` über "Speichern" im Fuß (`Feedback.sheetLine` über `failureSheetLine`: „Aufteilung nicht gespeichert“ vorne, der Grund dahinter, Panel und Sheet), ohne Toast; ist der Editor zur Antwort schon zu, kommt der Toast. Die nächste Eingabe oder das nächste Speichern nimmt den Fehler zurück. Ein abgebrochenes Speichern steht dort gelb („Ob die Aufteilung gespeichert ist, ist unklar: …“) und bleibt beim Tippen (ledger-y73w7).
- ALT: Prüfvermerk: rot „Nicht geprüft“ mit Grund (die Zeile bleibt „zu prüfen“);
  NEU: Prüfvermerk: rot „Nicht geprüft“ mit Grund (die Zeile bleibt „zu prüfen“), nach einem Abbruch gelb „Ob der Prüfvermerk gesetzt ist, ist unklar:“ mit Grund, bis die Buchung neu gelesen ist (ledger-y73w7); darunter an der Zeile der Buchung derselbe Fehler in derselben Farbe (`reviewMarkHintFor`);
- ALT: Jeder Fehler eines Rückgängig heißt rot „Rückgängig nicht möglich“.
  NEU: Jedes abgelehnte Rückgängig heißt rot „Rückgängig nicht möglich“; bricht es an einer einzelnen Buchung ab, steht gelb „Ob … zurückgesetzt ist, ist unklar“ (**Ablehnung und Abbruch**).
- ALT: rot bei einem Befehlsfehler („Nicht geändert: Grund“, „Rückgängig nicht möglich: Grund“; dann ohne zweite Zeile in der Hinweisleiste).
  NEU: rot bei einer Ablehnung („Nicht geändert: Grund“, „Rückgängig nicht möglich: Grund“), gelb bei einem Abbruch („Ob die Kategorie geändert ist, ist unklar: Grund.“, **Ablehnung und Abbruch**), beide ohne zweite Zeile in der Hinweisleiste.
- ALT: Ein Befehlsfehler von Memo, Betrag, Payee oder Rückfrage geht über `fieldCommandFailed`,
  NEU: Ein gescheiterter Befehl zu Memo, Betrag, Payee oder Rückfrage geht über `fieldCommandFailed`,
- ALT: „Frage nicht geändert“ hat kein „Erneut“, das steht bei einer Frage nur nach verlorener Antwort (gelb);
  NEU: Brechen Kategorie, Übertrag, Payee oder ein „Rückgängig“ ab, steht gelb der ganze Satz „Ob …, ist unklar: <Grund>.“ mit „Erneut“, auf bis zu drei Zeilen; er bleibt auch nach dem Neulesen (ledger-y73w7). „Frage nicht geändert“ hat kein „Erneut“, das steht bei einer Frage nur nach verlorener Antwort (gelb);
- ALT: Scheitert der Befehl, behält das Feld den alten Wert und die Zeile zeigt rot „Kategorie nicht geändert“,
  NEU: Bricht der Befehl ab, steht die Zeile gelb, und die Karte liest die Buchung neu (**Ablehnung und Abbruch**). Lehnt der Server ab, behält das Feld den alten Wert und die Zeile zeigt rot „Kategorie nicht geändert“,
- ALT: eine überholte Antwort fällt weg, eine gescheiterte Änderung liest die Zahl nicht neu.
  NEU: eine überholte Antwort fällt weg, eine abgelehnte Änderung liest die Zahl nicht neu, eine an einer einzelnen Buchung abgebrochene schon (ledger-y73w7).
- ALT: eine Antwort ohne Änderung, ein Fehler, Memo und Payee tun das nicht.
  NEU: eine Antwort ohne Änderung, eine Ablehnung, Memo und Payee tun das nicht. Bricht einer dieser Befehle an einer einzelnen Buchung ab, gelten dieselben Folgen wie nach einem Erfolg, dazu liest die Buchung immer neu; brachte das Lesen eine andere Kategorie oder einen anderen Prüfvermerk, lesen auch die Zähler neu, bei der Kategorie auch das Verfügbare (`reloadsAfterUnclear`, ledger-y73w7).
- ALT: Das Neulesen lässt den Prüfvermerk in Liste und Detail, wie er dasteht,
  NEU: Das Neulesen lässt den Prüfvermerk in Liste und Detail, wie er dasteht (nach einem Abbruch an der Buchung gilt der gelesene, wenn an ihm seit dem Start nichts lief),

**Kann-Sammlung ledger:** Scheitert ein Wisch und die Zeile bleibt stehen, wird die Seite in der Handy-Emulation von Chromium breiter als 412 px (464 px), bis zum nächsten Neuzeichnen: Während des Wischs ragt `.tx-swipe-content` über den Rand, `.tx-swipe-wrap` schneidet nicht ab. Das Wisch-Markup hat diese Task nicht geändert, gegen `main` habe ich nicht verglichen, am echten Gerät auch nicht.
