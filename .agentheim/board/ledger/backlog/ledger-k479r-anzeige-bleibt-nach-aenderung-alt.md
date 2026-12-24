---
id: ledger-k479r
title: "Zahlen, Ziele und Schlangen bleiben nach einer Änderung alt"
status: backlog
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
