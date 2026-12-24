---
id: ledger-k479r
title: "Zahlen, Ziele und Schlangen bleiben nach einer Änderung alt"
status: done
type: bug
context: ledger
created: 2026-12-24
completed:
depends_on: [ledger-qbt3r]
blocks: []
tags: [review, nachladen, durchgehen]
related_adrs: [0048, 0118, 0122]
related_research: []
prior_art: [ledger-etfe2, ledger-q8a02, ledger-g6jy5, ledger-fb961]
---

## Why
Der Client hält Werte neben ihrer Quelle und lädt sie nicht auf jedem Weg nach. Die gespeicherten Daten stimmen, falsch ist die Anzeige.

## What
Sechs Stellen, an denen die Anzeige nach einer Änderung alt bleibt. Nur `src/Client`, kein Server, kein Umbau.

## Acceptance criteria

**Zahl „Ohne Kategorie“**
- [ ] Bekommt eine Buchung ohne Kategorie eine Kategorie oder verliert eine Buchung ihre Kategorie, stimmt die Zahl danach am Chip, im Filter-Sheet und unter „Braucht dich“ im Panel, ohne die Liste neu zu laden. Das gilt für die einzelne Änderung, die Sammelaktion und beide „Rückgängig“.
- [ ] Der Client liest dafür die Zähler mit `RunRefreshTotals` neu und zählt nicht selbst mit. Wechselt eine Buchung nur von einer Kategorie zur anderen, geht keine zusätzliche Abfrage hinaus.
- [ ] Zeilen, Reihenfolge und Scrollstand der Liste bleiben, die Leiste „Neu laden“ erscheint dadurch nicht.
- [ ] Nach einer Kategorie-Änderung im Durchgehen stimmt die Zahl, wenn man ins Kassenbuch zurückkehrt.

**Neues Konto aus „Papier einordnen“**
- [ ] Nach „Neues Konto“ steht das Konto im Kategorie-Picker, im Split-Editor und in „Neue Buchung“ zur Wahl, auch wenn die Übertragsziele in der Sitzung schon geladen waren.
- [ ] Beim Nachladen bleiben die bisherigen Ziele stehen, auch wenn es scheitert.

**Späte Antwort nach einem Seitenwechsel**
- [ ] Kommt die Antwort auf eine Änderung an Kategorie, Betrag, Übertrag oder Aufteilung, auf Löschen, Wiederherstellen oder eines ihrer „Rückgängig“ erst auf der Budget-Seite an, liest der Monat still neu (`QuietReloadRequested`). Auf der Übersicht lädt sie neu (`ReloadRequested`). Sammelaktionen zählen mit.
- [ ] Antworten ohne Änderung, gescheiterte Befehle und reine Memo-Änderungen lösen kein Nachladen aus. Auf der Übersicht lädt je Antwort nur einmal etwas neu, auch wenn die Antwort zugleich die Zahl „zu prüfen“ ändert.
- [ ] Welche Antwort nachlädt, steht an einer Stelle neben `changesReviewStand`. Die Tabelle in `LedgerChangeFollowUpsTests` ordnet jede Antwort ein, eine neue Antwort ohne Eintrag ist rot.

**„Jetzt durchgehen“ bei offenem Durchgehen**
- [ ] Steht das Durchgehen schon da, lädt „Jetzt durchgehen“ im Sheet „Abrufen“ die Schlange neu und beginnt wie beim Betreten. Die neuen Buchungen sind dabei.
- [ ] Ist an der Karte eine Eingabe offen, bleiben Karte und Entwurf, und es erscheint die Meldung mit „Ansehen“ aus `ledger-qbt3r`. „Ansehen“ lädt die Schlange neu.

**Karte und Schlange**
- [ ] Ändert sich der Payee der gezeigten Karte (auch per „Rückgängig“), verschwinden die alten Vorschläge, und die zum neuen Payee erscheinen. Ohne Payee bleiben sie leer. Eine späte Antwort zum alten Payee zählt nicht.
- [ ] Kommt bei „Fragen an dich“ eine Liste an, die vor „Erledigt, weiter“ gelesen wurde, kehrt die erledigte Frage nicht in die Schlange zurück, „i von n“ und die Frage in der Kassenbuch-Zeile stimmen. Eine wirklich neue Frage zur selben Buchung kommt weiter hinten dazu.

**Tests und Doku**
- [ ] Je Punkt ein Regressionstest unter .NET, vor dem Fix rot, mit Kommentar zum Bug (Doktrin Punkt 8). Für die erledigte Frage deckt die Aufzählung in `LedgerQuestionWalkTests` die Reihenfolge ab.
- [ ] Die ledger-README beschreibt das neue Verhalten, wo sie das alte nennt.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Quelle: Bestandsreview vom 2026-12-24, G2, `.agentheim/knowledge/reviews/2026-12-24-ledger.md`. Die Befunde:

- src/Client/Components/Ledger/State.fs:1210 | ledger-README „Braucht dich“, Kommentar an `afterBookingChange` (Folgen an einer Stelle) | hoch | Nach `EntryCategorySet`, `EntryCategoryRestored` und den Sammelbefehlen zur Kategorie `RunRefreshTotals` schicken, wenn sich „ohne Kategorie“ geändert haben kann.
  Wer einer Buchung ohne Kategorie eine gibt, sieht weiter „Ohne Kategorie 5“ am Chip, im Filter-Sheet und im Panel, bis die Liste neu lädt. Tritt jedes Mal auf, ohne Wettlauf. Ausnahme: Die Liste ist nach Kategorie sortiert.
- src/Client/Components/Ledger/State.fs:1554 (Auslöser 2790) | review-complexity 4 Zustand, der sich ableiten ließe | hoch | Übertragsziele aus `model.Accounts` filtern statt eigens laden, oder als kleiner Fix nach dem Einordnen `RunLoadTransferTargets` mitschicken.
  Nach „Papier einordnen, Neues Konto“ fehlt das neue Konto als Übertragsziel, wenn die Ziele in der Sitzung schon geladen waren. Es erscheint erst nach einem Neuladen der App. Selten. Der Umbau spart rund 120 Zeilen, die Ziele stehen dann nach Name.
- src/Client/State.fs:1235 | ledger-README „Übersicht“, Muster ledger-etfe2 | mittel | Späte Antworten, die Kategorie oder Geld ändern, auch auf der Übersicht (`ReloadRequested`) und im Budget (`QuietReloadRequested`) nachladen lassen.
  Kategorie in der Buchung ändern und sofort zurück ins Budget: Der Monat zeigt den alten Betrag, auch nach „Rückgängig“ in der Leiste. Nur bei langsamer Antwort.
- src/Client/State.fs:693 | ledger-README „Durchgehen“ | mittel | Steht die Seite schon auf `Review`, bei `OpenReview` die Schlange neu laden (`ReviewOpened`).
  Abruf endet, während das Durchgehen offen ist, „Jetzt durchgehen“ im Sheet tut dann nichts. Die neuen Buchungen fehlen, am Ende steht „Alles geprüft“.
- src/Client/Components/Ledger/State.fs:4268 | ledger-README „Durchgehen“, Vorschläge zum Payee | niedrig | Nach `PayeeSet` und `PayeeRestored` auf der gezeigten Karte `RunReviewSuggestions` mit dem neuen Payee schicken und alte Vorschläge leeren.
- src/Client/Components/Ledger/State.fs:5590 | standards/frontend/overview.md „Späte Antworten“ | niedrig | In `NewQuestionsLoaded` Buchungen auslassen, deren Frage sich seit dem Start der Abfrage geändert hat.
  Sonst hängt eine eben erledigte Frage noch einmal hinten an der Schlange, bis die Karte gezeigt wird.

- Abgetrennt am 2026-12-24 in die Kann-Sammlung ledger (Punkte 30 bis 32), weil ohne sichtbaren Nutzen: Fragen-Zähler nur vom Server, ein gemeinsamer Weg zum Neulesen einer Buchung, Übertragsziele aus der Kontenliste. Hier reicht zu den Übertragszielen das Nachladen nach dem Einordnen.
- `RunLoadTransferTargets` setzt heute `Loading` und nähme die bisherigen Ziele weg.
- Abhängig von `ledger-qbt3r` wegen der Meldung mit „Ansehen“ und weil beide dieselben Stellen in `Ledger/State.fs` ändern.

## Verifier note (iteration 1)

VERDICT: FAIL, ITERATION_HINT: likely-fixable

- „Fragen an dich“: Laufen zwei Abfragen neuer Fragen gleichzeitig (zwei Tipps kurz nacheinander), kehrt eine Frage zurück, die erst nach dem
  Start der zweiten in die Schlange kam und inzwischen erledigt ist. `addNewQuestions` vergleicht nur mit den Fragen beim Start der Abfrage.
- Testlücke: Die Aufzählung in `LedgerQuestionWalkTests` startet mit genau einer Abfrage.

SUGGESTED_FIX: In der Sitzung die Ids der schon gesehenen Fragen merken, eine durchgegangene Buchung kommt nur mit einer nie gesehenen Frage
wieder dran. Test mit zwei überlappenden Abfragen, vor dem Fix rot. Den Satz zu `newQuestionsAnswer` im ledger-Delta nachziehen.

## Outcome

Nur `src/Client`, kein Server.

**Zahl „Ohne Kategorie“.** Bekommt eine Buchung eine Kategorie oder verliert sie ihre, schicken `applyCategoryResult` und `applyCategoryBatch` in `src/Client/Components/Ledger/State.fs` einmal `RunRefreshTotals`, auch bei „Rückgängig“ und wenn die Buchung nicht mehr geladen ist. Grundlage ist die vorherige Kategorie aus der Antwort (`uncategorizedMoved`). Zeilen, Scrollstand und `OrderStale` bleiben. Scheitert diese Abfrage, erscheint wie bei jeder Summenabfrage die Leiste „Neu laden“, weil die Zahl dann nicht stimmt.

**Neues Konto.** Nach „Neues Konto“ laden die Übertragsziele neu, wenn sie schon einmal geladen wurden, sonst holt sie der erste Picker. Die bisherigen bleiben stehen, auch nach einem Fehler. Die Antwort trägt eine Nummer (`TransferTargetsGeneration`), damit ein früheres Laden das neue Konto nicht überschreibt.

**Späte Antwort.** `changesBudgetStand` steht neben `changesReviewStand`. Die Wurzel schickt auf der Budget-Seite `QuietReloadRequested`, auf der Übersicht genau einmal `ReloadRequested` und dort dann kein `CountsNeeded`. Die Tabelle in `LedgerChangeFollowUpsTests` hat dafür eine eigene Spalte.

**„Jetzt durchgehen“.** Steht das Durchgehen schon da, lädt `fetchExternalCmd` die Schlange wie beim Betreten. Mit offener Eingabe bleibt die Karte, und die Meldung aus ledger-qbt3r erscheint. `LeaveInputTo` lädt die Seite neu, wenn das Ziel die gezeigte ist.

**Karte und Schlange.** Trägt dieselbe Karte nach einem Schritt einen anderen Payee, leert `update` die Vorschläge und lädt die zum neuen. Eine Antwort zum alten Payee zählt nicht. `newQuestionsAnswer` merkt sich beim Start die Fragen der Schlange: bringt die Liste nur diese, obwohl BB die Frage inzwischen als erledigt kennt, bleibt sie draußen.

**Beim Umsetzen entschieden**
- Wortlaut der Meldung: „Durchgehen nicht neu geladen“ mit dem Grund „Eine Eingabe ist noch offen.“ und „Ansehen“. „Seite nicht gewechselt“ stimmte hier nicht, die Seite sollte nicht wechseln. In Styleguide §7.13 eingetragen.
- Auch „+ Buchung“ samt „Rückgängig“, die Entscheidungen zu Dubletten und „Gegenbuchung zurückholen“ laden Budget und Übersicht nach. Die Task nennt sie nicht, sie ändern aber Geld wie die übrigen.
- Die Vorschläge folgen jedem Wechsel des Payees auf der Karte, auch durch Neulesen oder einen Übertrag.

**Tests.** Je Punkt ein Regressionstest mit Kommentar zum Bug: `lateAnswerTests` und `withoutCategoryCountTests` in `LedgerChangeFollowUpsTests`, dazu je einer in `LedgerDepotViewClientTests`, `PwaTests`, `LedgerReviewClientTests` und `LedgerQuestionWalkTests`. Die Tests entstanden nach dem Code. Rot ohne den Fix belegt: die Änderungen in drei Läufen wieder herausgenommen, die zugehörigen Tests schlugen jeweils fehl. Die Aufzählung in `LedgerQuestionWalkTests` beginnt zusätzlich mit einer schon laufenden Abfrage neuer Fragen und prüft in jedem Zustand Schlange und Frage in der Kassenbuch-Zeile, ohne den Fix ebenfalls rot.

**Gate:** `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-k479r.gate.log` (`VERIFY: PASS`). Sweeps liefen nicht.

**Bilder** in `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-k479r-shots/`: `handy-durchgehen-nicht-neu-geladen.png`, `pc-durchgehen-nicht-neu-geladen.png`, `handy-nach-ansehen.png`, `pc-nach-ansehen.png`. Das Sheet „Abrufen“ ist dafür per Skript über das Durchgehen gelegt, die Daten sind Fixtures.

**README-Deltas.** ledger im Block (auch `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-k479r.delta-ledger.iter-1.json`), dazu `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-k479r.delta-budgeting.iter-1.json` und `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-k479r.delta-banking-import.iter-1.json`. Alle drei sind durch `check:readme-delta`. Ganz nachgelesen: ValuationRecorded passt.

**Kann-Sammlung**
- `QuietReloadRequested` tut nichts, solange der Monat zum ersten Mal lädt (so festgelegt in ledger-etfe2, mit Test). Las der Server den Monat vor dem Speichern und kommt die Antwort auf die Änderung während dieses Ladens an, bleibt der alte Betrag bis zum nächsten Lesen.
- Eine Sammelaktion „ohne Kategorie“, deren „Rückgängig“ mehrere Kategorien zurückbringt, schickt je Kategorie eine Summenabfrage. Nur die letzte zählt.

**Nachbesserung nach Verifier-FAIL (Conductor, Iteration 2).** Bei zwei Abfragen neuer Fragen nebeneinander brachte die zweite eine Frage zurück, die erst nach ihrem Start in die Schlange kam und inzwischen erledigt war. `ReviewSession.SeenQuestions` merkt sich jetzt die schon gezeigten Fragen; eine davon kommt nur wieder, wenn sich die Frage der Buchung seit dem Start der Abfrage nicht geändert hat (etwa nach „Rückgängig“ an einem anderen Gerät). Ein eigener Test und ein weiterer Start der Aufzählung in `LedgerQuestionWalkTests`, beide vor dem Fix rot.
