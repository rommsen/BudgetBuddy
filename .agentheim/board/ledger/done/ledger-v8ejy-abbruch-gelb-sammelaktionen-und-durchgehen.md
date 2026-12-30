---
id: ledger-v8ejy
title: "Kassenbuch, Sammelaktionen, „Neue Buchung“ und Entscheidungen im Durchgehen: Ein Abbruch ist gelb und „unklar“, danach liest BB neu"
status: done
type: bug
context: ledger
created: 2026-12-30
completed:
depends_on: [design-system-001, ledger-y73w7]
blocks: []
tags: [rueckmeldung, detail]
related_adrs: [0098]
related_research: []
prior_art: [ledger-g6jy5, ledger-h5d5q, infrastructure-wk8wp]
---

## Why
Zweiter Teil von `ledger-y73w7` (Farben bei Fehlern an einer einzelnen Buchung): Auch hier steht ein Abbruch heute rot als „Nicht …“, obwohl
die Änderung angekommen sein kann. Bei Sammelaktionen wiegt das schwerer, weil es viele Buchungen betrifft.

## Stand im Code (2026-12-30)
- `ReviewMarkBatchDone`, `CategoryBatchDone` und ihr „Rückgängig“ melden jeden Fehler rot und lesen danach nichts neu. Die Sammelaktion zu
  Rückfragen macht es schon richtig (`questionBatchFailedFeedback`, danach `RefreshEntries`).
- Das „Rückgängig“ der Kategorie sendet je vorheriger Kategorie einen Aufruf nacheinander. Bricht einer ab, gelten heute alle als
  gescheitert, auch die schon geschriebenen.
- „Neue Buchung“ lädt nach einem Fehlschlag Liste und Kontostände neu, zeigt den Grund aber rot (`ServerErrors`).

## What
Mit dem gemeinsamen Typ aus `ledger-y73w7`:
1. **Sammelaktionen** „Geprüft“ und „Kategorie setzen“, jeweils samt „Rückgängig“: Ein Abbruch ergibt Gelb, „Ob die Buchungen geprüft
   sind, ist unklar: <Grund>.“ und entsprechend, ohne Zahl. Danach lädt BB dasselbe nach wie nach einem Erfolg. Die Auswahl bleibt.
2. **„Rückgängig“ der Kategorie:** Die Ergebnisse der Aufrufe vor dem Abbruch bleiben erhalten und werden eingetragen. Nach dem Abbruch sendet
   BB die übrigen nicht mehr.
3. **„Neue Buchung“:** Ein Abbruch steht gelb im Formular, „Ob die Buchung angelegt ist, ist unklar: <Grund>.“ Das Formular bleibt
   offen. Ein zweiter Versuch bucht nicht doppelt (Formular-Id aus `ledger-h5d5q`).
4. **Durchgehen:** „Passt, weiter“, „Ist neu“, „Verwerfen“, dessen „Rückgängig“ und das Aufheben einer übernommenen Gegenbuchung zeigen einen
   Abbruch gelb, wo heute der Fehler steht, mit „Erneut“, wo es das heute gibt. Die Karte bleibt stehen, BB liest die Buchung neu.
   Eine offene Eingabe hält die Karte weiter fest.

Ablehnungen bleiben rot mit den heutigen Texten.

## Acceptance criteria
- [ ] Je Aktion aus Punkt 1, 3 und 4: `Ok (Error …)` ergibt Rot, eine Ausnahme Gelb mit „unklar“. Tests vor der Änderung rot.
- [ ] Nach dem Abbruch einer Sammelaktion lädt die Liste neu, bei Kategorien auch die Beträge der Kategorien. Die Auswahl steht noch.
- [ ] Bricht beim „Rückgängig“ der Kategorie der zweite von drei Aufrufen ab, ist der erste eingetragen, der dritte wird nicht gesendet, die Meldung ist gelb.
- [ ] Kam „Neue Buchung“ trotz Abbruch an, steht die Buchung nach dem Neuladen in der Liste, und ein zweites „Buchung anlegen“ legt keine weitere an.
- [ ] Kam „Passt, weiter“ trotz Abbruch an, zeigt die Karte nach dem Neulesen eine geprüfte Buchung, und „Passt, weiter“ führt zur nächsten Karte.
- [ ] Ein offener Entwurf auf der Karte bleibt nach dem Abbruch und nach dem Neulesen erhalten.
- [ ] Der Struktur-Wächter aus `ledger-y73w7` gilt auch für diese Aktionen.
- [ ] Bei 412 px verdeckt die gelbe Zeile in „Neue Buchung“ und auf der Karte keinen Knopf.

## Notes
- Keine Skizze, Farben und Satzbau wie in `ledger-y73w7`.
- `ledger-nhaa2` (sechs kleine Änderungen im Kassenbuch) ändert den Text „Diese Buchung steht schon im Kassenbuch.“. Nicht in derselben Welle bauen.

## Verifier note (iteration 1)

**REASONS:** (1) Tippt man nach dem Abbruch von „Verwerfen“ noch einmal, bevor das Neulesen antwortet, springt die Karte weiter, und die Ablehnung danach steht rot zu einer verworfenen Buchung. (2) Der README-Satz „nichts lädt nach“ stimmt für „Neue Buchung“ nicht.
**SUGGESTED_FIX:** Die Karte auch bei laufendem zweitem Versuch halten, die Ablehnung gegen den gelesenen Stand prüfen, dazu ein Test über alle vier Entscheidungen; README-Satz ergänzen.
**ITERATION_HINT:** likely-fixable
**Behoben:** vom Conductor, der Test ist ohne den Fix rot.

## Outcome

Bricht der Aufruf ab, steht jetzt auch bei Sammelaktionen, „Neue Buchung“ und den Entscheidungen im Durchgehen gelb „Ob …, ist unklar: <Grund>.“. Danach liest BB neu. Eine Ablehnung bleibt rot mit dem bisherigen Text.

**Aufbau**
- Entscheidungen im Durchgehen und „Neue Buchung“ laufen über den Weg aus ledger-y73w7 (Farben an einer einzelnen Buchung): `entryAnswerOf` in `src/Client/Components/Ledger/State.fs` kennt sechs weitere Antworten.
- Sammelaktionen haben dieselbe Regel für die ganze Liste: `batchAnswerOf` und das Feld `BatchUnclearSince`. Die Rückfrage für die Auswahl läuft mit.
- `Retry.sendingEach` (`src/Client/Retry.fs`) sendet das „Rückgängig“ der Kategorie Gruppe für Gruppe und hört nach einem Abbruch auf. Die Ergebnisse davor bleiben.

**Kriterien und Belege** (`src/Tests/LedgerBrokenCallClientTests.fs`, wenn nicht anders genannt)
- Rot und Gelb je Aktion: `batchTests`, `captureTests`, `decisionTests` und die Tabelle `commands`. Vor der Änderung rot: 59 Tests, Liste in `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-v8ejy.red.txt`. Dafür waren die Typen schon umgestellt, das Verhalten war das alte.
- Liste, Beträge der Kategorien und Auswahl nach dem Abbruch einer Sammelaktion: `batchTests`.
- „Rückgängig“ der Kategorie, zweiter von drei Aufrufen bricht ab: zwei Tests, einer für die gesendeten Aufrufe, einer für das Eingetragene, die gelbe Meldung und die Auswahl.
- „Neue Buchung“ kam an: Die Buchung steht nach dem Neulesen in der Liste, der zweite Versuch trägt dieselbe Id. Dass der Server unter ihr nur einmal bucht, prüft weiter `LedgerBookingCaptureTests`.
- „Passt, weiter“ kam an: Die Karte zeigt die geprüfte Buchung, „Passt, weiter“ oder „Erneut“ führt ohne Aufruf zur nächsten.
- Offener Entwurf: Memo, Betrag, Payee und Aufteilung nach Abbruch, Weitertippen und Neulesen, die Karte bleibt.
- Struktur-Wächter: kennt die neuen Befehle, `notYetSeparated` ist weg, Gegenbeweis erweitert.
- 412 px: Die Zustände `kassenbuch-erfassen-feldfehler` und `durchgehen-karte` prüfen den längsten gelben Satz auf Umbruch, Lage im Bild und freie Knöpfe. Einzeln gelaufen, ohne Verstoß; danach änderten sich nur Kommentare und der Styleguide. Beide Zustände enden wie vorher. Die ganzen Sweeps liefen nicht.
- Reihenfolgen (aus dem Review von ledger-y73w7): `orderTests` geht für alle 25 Befehle an einer Buchung, eine Buchung auf der nächsten Seite und die vier Sammelaktionen jede Folge von Abbruch, Lesen und „Weitere laden“ durch, Tiefe 4 bzw. 5, zusammen unter 3 s. Vier Gegenproben: drei macht die Aufzählung rot. Die vierte (die Meldung einer Sammelaktion geht mit jeder gelesenen Liste) überlebt dort, weil jeder Abbruch ein älteres Lesen sofort ablöst; dafür gibt es den Test „ein Lesen von vor dem Abbruch …“ in `batchTests`, gegen diese Gegenprobe nicht eigens gelaufen.
- Bilder für 412 px und PC in `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-v8ejy-shots/` (`<412|pc>-gelb-<lang|kurz>-<sammelaktion|neue-buchung|durchgehen-passt|durchgehen-verwerfen>.png`). Angesehen habe ich die vier langen bei 412 px, „Passt“ kurz bei 412 px und am PC „Neue Buchung“, „Verwerfen“ und Sammelaktion lang. Der Toast auf dem PC-Bild der Sammelaktion ist beim Einblenden aufgenommen und deshalb blass.

**Selbst entschieden, für die Prüfliste**
- „Neue Buchung“, zweiter Versuch nach einer angekommenen Buchung: Der gelbe Satz geht, dann steht rot „Nicht angelegt“ mit dem Satz des Servers „Diese Buchung steht schon im Kassenbuch. Für eine weitere das Formular schließen und neu öffnen.“ Das Formular bleibt offen. In Panel und Dialog steht wie bisher nur der Grund.
- Kam „Verwerfen“ trotz Abbruch an, bleibt die Karte stehen, obwohl an ihr nichts zu sehen ist. Der nächste Tipp auf „Verwerfen“ oder „Erneut“ geht ohne Aufruf weiter, mit „Verworfen“ und „Rückgängig“.
- „Erneut“ sendet nichts, wenn die neu gelesene Buchung zeigt, dass die Entscheidung ankam. Lehnt der Server einen zweiten Versuch ab, weil der erste ankam, wird die rote Zeile nach dem Neulesen grün.
- „Passt“ an einer schon geprüften Buchung hat kein „Rückgängig“ mehr: Es hätte nichts zurückgenommen.
- Die gelbe Meldung einer Sammelaktion geht mit der neu gelesenen Liste, auch bei der Rückfrage für die Auswahl. Scheitert das Lesen, bleibt sie und geht „Liste nicht aktualisiert“ vor. Dieser Meldung fehlt dann das „Erneut“.
- Nach dem Abbruch einer Sammelaktion lädt die Liste auch bei Sortierung nach Kategorie neu und kann sich umsortieren. Anders wäre nicht zu sehen, was ankam.

**Gate:** `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-v8ejy.gate.log`, `VERIFY: PASS (dotnet 7954 grün, node 600 grün, dotnet build, npm run build, guard:classes, guard:tokens grün)`. Danach keine Datei geändert.

**README:** Nur die ledger-README ist betroffen, alle Änderungen sind Handänderungen, das Delta ist leer (`/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-v8ejy.delta-ledger.iter-1.json`, `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-v8ejy.hand-ledger.md`). `check:readme-delta` mit `--hand` und `--task ledger-v8ejy`: Exit 0, „Ganz nachlesen“ ohne Einträge. Die READMEs der anderen BCs beschreiben nichts, was sich geändert hat (nach Abbruch, Sammelaktion und den alten Meldungen durchsucht).

**ADR 0098 (Rückmeldung am Handy ohne Toast):** Vorschlag für den Nachtrag vom 2026-12-30 in `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-v8ejy.hand-adr-0098.md`, dazu `ledger-v8ejy` in `related_tasks`. Eine eigene ADR braucht es nicht.

Handänderungen ledger-README:
- ALT: (ledger-y73w7, infrastructure-wk8wp): ein Befehl an einer einzelnen Buchung scheitert auf zwei Arten
  NEU: (ledger-y73w7, ledger-v8ejy, infrastructure-wk8wp): ein ändernder Befehl im Kassenbuch, an einer Buchung oder für die Auswahl, scheitert auf zwei Arten
- ALT: Aufteilung, Löschen, Wiederherstellen und die Rücknahme einer angelegten Buchung, je samt „Rückgängig“; der Aufruf läuft über `Retry.sending` (Wächter in `StructureGuardTests`).
  NEU: Aufteilung, Löschen, Wiederherstellen, die Rücknahme einer angelegten Buchung, „Neue Buchung“, die Entscheidungen im Durchgehen („Passt“, „Ist neu“, „Verwerfen“, Gegenbuchung zurückholen) und die Sammelaktionen „Geprüft“ und „Kategorie setzen“, je samt „Rückgängig“; der Aufruf läuft über `Retry.sending`, das „Rückgängig“ der Kategorie für die Auswahl über `Retry.sendingEach` (Wächter in `StructureGuardTests`).
- ALT: Sammelaktionen zu Prüfvermerk und Kategorie, „Neue Buchung“ und die Entscheidungen im Durchgehen („Passt“, „Ist neu“, „Verwerfen“, „Gegenbuchung zurückholen“) zeigen auch einen Abbruch rot, bis ledger-v8ejy. Nach einem Abbruch lädt dasselbe
  NEU: Nach einem Abbruch an einer Buchung lädt dasselbe
- ALT: Scheitert das Lesen, bleibt er; das Öffnen der Buchung liest dann neu.
  NEU: Scheitert das Lesen, bleibt er; das Öffnen der Buchung liest dann neu. **Sammelaktion** (ledger-v8ejy): Bricht sie ab, steht am Meldungsplatz gelb ohne Zahl „Ob die Buchungen geprüft sind, ist unklar: <Grund>.“, beim Setzen „Ob die Kategorien geändert sind“, beim „Rückgängig“ „Ob die Prüfvermerke bzw. die Kategorien zurückgesetzt sind“. Die Auswahl bleibt, BB liest die Liste neu, bei Kategorien auch das Verfügbare, dazu die Buchung im offenen Detail (`batchAnswerOf`, `afterBrokenBatch`). Die Meldung geht erst mit der ganzen Liste aus einem danach begonnenen Lesen (`BatchUnclearSince`, `settleWholeRead`), „Weitere laden“ allein reicht nicht; scheitert das Lesen, bleibt sie und geht der Meldung „Liste nicht aktualisiert“ vor. Für die Rückfrage für die Auswahl gilt dasselbe mit ihrem eigenen Satz. Antwortet eine Sammelaktion, während etwas noch unklar ist, liest BB es neu.
- ALT: In einer offenen Eingabe (Memo, Betrag, Payee, Aufteilung) bleiben Entwurf und Hinweis bis zum Speichern oder Abbrechen, oder bis das Detail schließt (`closeFieldEdits`), Tippen nimmt nur eine Ablehnung weg;
  NEU: In einer offenen Eingabe (Memo, Betrag, Payee, Aufteilung) bleiben Entwurf und Hinweis bis zum Speichern oder Abbrechen, oder bis das Detail schließt (`closeFieldEdits`), Tippen nimmt nur eine Ablehnung weg, in „Neue Buchung“ bleiben beide bis zum nächsten „Buchung anlegen“ oder bis das Formular schließt;
- ALT: Ein Rückgängig stellt den Vorzustand des ganzen Stapels her; danach lädt die Liste neu.
  NEU: Ein Rückgängig stellt den Vorzustand des ganzen Stapels her; danach lädt die Liste neu. Scheitert eines von beiden, bleibt die Auswahl: abgelehnt rot „Nicht geprüft“ bzw. „Rückgängig nicht möglich“ mit Grund, abgebrochen gelb (**Ablehnung und Abbruch**).
- ALT: und trägt ein "Rückgängig" für alle.
  NEU: und trägt ein "Rückgängig" für alle: je vorheriger Kategorie ein Aufruf nacheinander. Bricht einer ab, sind die Ergebnisse davor eingetragen, die übrigen gehen nicht mehr hinaus, und die Meldung ist gelb (ledger-v8ejy); eine Ablehnung hält die übrigen nicht auf. Scheitert die Aktion selbst, bleibt die Auswahl, abgelehnt rot, abgebrochen gelb (**Ablehnung und Abbruch**).
- ALT: Fehler des Servers stehen gesammelt über "Buchung anlegen" (`ServerErrors`), im Sheet fest im Fuß über den Knöpfen als „Nicht angelegt“ mit dem Grund (`Feedback.sheetLine`, sichtbar ohne Scrollen), in Panel und Dialog am Ende des Formulars,
  NEU: Ein gescheiterter Aufruf steht über "Buchung anlegen" (`CaptureState.SubmitFailure`), abgelehnt rot, im Sheet fest im Fuß über den Knöpfen als „Nicht angelegt“ mit dem Grund (`Feedback.sheetLine`, sichtbar ohne Scrollen), in Panel und Dialog am Ende des Formulars nur mit dem Grund, abgebrochen an denselben Stellen gelb „Ob die Buchung angelegt ist, ist unklar: <Grund>.“ (ledger-v8ejy, **Ablehnung und Abbruch**),
- ALT: Nach jedem Fehlschlag laden Liste und Kontostände nach, damit eine trotz verlorener Antwort angelegte Buchung zu sehen ist.
  NEU: Nach jedem Fehlschlag laden Liste und Kontostände nach, nach einem Abbruch auch die Kategorien, damit eine trotz verlorener Antwort angelegte Buchung zu sehen ist. Kam sie an, lehnt der Server den zweiten Versuch ab, und statt des gelben Satzes steht rot sein Grund „Diese Buchung steht schon im Kassenbuch. …“ (ledger-v8ejy).
- ALT: steht rot „Nicht angelegt“ mit dem Grund am Meldungsplatz; ein noch offenes Formular trägt den Fehler zusätzlich,
  NEU: steht rot „Nicht angelegt“ mit dem Grund am Meldungsplatz, nach einem Abbruch gelb der ganze Satz, bis BB neu gelesen hat; ein noch offenes Formular trägt den Fehler zusätzlich,
- ALT: scheitert der Aufruf, bleibt die Karte und die Zeile nennt rot den Grund mit „Erneut“; gesperrt wie „Später“, der Wisch ebenso).
  NEU: scheitert der Aufruf, bleibt die Karte und die Zeile nennt mit „Erneut“ eine Ablehnung rot, einen Abbruch gelb; kam „Passt“ trotz Abbruch an, zeigt die Karte nach dem Neulesen die geprüfte Buchung, und erst „Passt, weiter“ oder „Erneut“ geht ohne weiteren Aufruf weiter, ledger-v8ejy; gesperrt wie „Später“, der Wisch ebenso).
- ALT: eine inzwischen geprüfte, gelöschte oder unbekannte wird übersprungen (`reviewSkipsEntry`).
  NEU: eine inzwischen geprüfte, gelöschte oder unbekannte wird übersprungen (`reviewSkipsEntry`), außer an ihr brach gerade ein Befehl ab: dann bleibt sie als geprüfte bzw. nach „Verwerfen“ als verworfene Karte stehen, bis zum nächsten Tipp (ledger-v8ejy).
- ALT: Verlässt man das Durchgehen vor der Antwort, melden sich beide noch als Toast (`ToastActionKind.UndoDiscardDuplicate`);
  NEU: Scheitert eines davon, bleibt die Karte stehen (**Zeile der letzten Aktion (Durchgehen)**). Kam „Verwerfen“ trotz Abbruch an, führt der nächste Tipp darauf oder auf „Erneut“ ohne Aufruf weiter, mit „Verworfen“ und „Rückgängig“; kam „Ist neu“ an, steht an derselben Stelle schon die normale Karte (ledger-v8ejy). Verlässt man das Durchgehen vor der Antwort, melden sich beide noch als Toast (`ToastActionKind.UndoDiscardDuplicate`), nach einem Abbruch gelb;
- ALT: Prüfvermerk: rot „Nicht geprüft“ mit Grund (die Zeile bleibt „zu prüfen“),
  NEU: Prüfvermerk an einer Buchung: rot „Nicht geprüft“ mit Grund (die Zeile bleibt „zu prüfen“),
- ALT: bricht es an einer einzelnen Buchung ab, steht gelb „Ob … zurückgesetzt ist, ist unklar“ (**Ablehnung und Abbruch**).
  NEU: bricht es ab, steht gelb „Ob … zurückgesetzt ist, ist unklar“, nach einer Sammelaktion „Ob … zurückgesetzt sind, ist unklar“, bis BB neu gelesen hat (**Ablehnung und Abbruch**).
- ALT: Brechen Kategorie, Übertrag, Payee oder ein „Rückgängig“ ab, steht gelb der ganze Satz „Ob …, ist unklar: <Grund>.“ mit „Erneut“, auf bis zu drei Zeilen; er bleibt auch nach dem Neulesen (ledger-y73w7).
  NEU: Bricht einer dieser Befehle, Kategorie oder Übertrag ab, steht gelb der ganze Satz „Ob …, ist unklar: <Grund>.“ mit „Erneut“, auf bis zu drei Zeilen; er bleibt auch nach dem Neulesen (ledger-y73w7, ledger-v8ejy). Zeigt die neu gelesene Buchung, dass „Passt“, „Ist neu“, „Verwerfen“ oder das Zurückholen der Gegenbuchung ankam, sendet „Erneut“ nichts mehr, die Zeile wird grün, „Verworfen“ mit „Rückgängig“ (`arrivedLast`); lehnte der Server einen zweiten Versuch deshalb ab, wird sie es mit dem Neulesen von selbst. Kam das „Rückgängig“ von „Verworfen“ an, holt „Erneut“ nur die Karte zurück (`RetryShowCard`). War die Buchung bei „Passt“ schon geprüft, hat die Zeile kein „Rückgängig“.
- ALT: eine Antwort ohne Änderung, eine Ablehnung, Memo und Payee tun das nicht. Bricht einer dieser Befehle an einer einzelnen Buchung ab,
  NEU: eine Antwort ohne Änderung, eine Ablehnung, Memo und Payee tun das nicht. Bricht einer dieser Befehle an einer Buchung oder „Neue Buchung“ ab,
- ALT: eine an einer einzelnen Buchung abgebrochene schon (ledger-y73w7).
  NEU: eine abgebrochene schon, auch „Geprüft“ für die Auswahl (ledger-y73w7, ledger-v8ejy).
- ALT: nach einem gescheiterten Anlegen (ledger-h5d5q), nach „Rückgängig“ auf „Geprüft“ für die Auswahl
  NEU: nach einem gescheiterten Anlegen (ledger-h5d5q), nach dem Abbruch einer Sammelaktion (ledger-v8ejy), nach „Rückgängig“ auf „Geprüft“ für die Auswahl
