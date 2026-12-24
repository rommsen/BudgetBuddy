---
id: ledger-k479r
title: "Zahlen, Ziele und Schlangen bleiben nach einer Änderung alt"
status: backlog
type: bug
context: ledger
created: 2026-12-24
completed:
depends_on: []
blocks: []
tags: [captured, review]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Der Client hält Werte neben ihrer Quelle und lädt sie nicht auf jedem Weg nach. Die gespeicherten Daten stimmen, falsch ist die Anzeige.

## What
Befunde der Gruppe G2 aus dem Bestandsreview vom 2026-12-24, Bericht: `.agentheim/knowledge/reviews/2026-12-24-ledger.md`.

- src/Client/Components/Ledger/State.fs:1210 | ledger-README „Braucht dich“, Kommentar an `afterBookingChange` (Folgen an einer Stelle) | hoch | Nach `EntryCategorySet`, `EntryCategoryRestored` und den Sammelbefehlen zur Kategorie `RunRefreshTotals` schicken, wenn sich „ohne Kategorie“ geändert haben kann.
  Wer einer Buchung ohne Kategorie eine gibt, sieht weiter „Ohne Kategorie 5“ am Chip, im Filter-Sheet und im Panel, bis die Liste neu lädt. Tritt jedes Mal auf, ohne Wettlauf. Ausnahme: Die Liste ist nach Kategorie sortiert.
- src/Client/Components/Ledger/State.fs:1554 (Auslöser 2790) | review-complexity 4 Zustand, der sich ableiten ließe | hoch | Übertragsziele aus `model.Accounts` filtern statt eigens laden, oder als kleiner Fix nach dem Einordnen `RunLoadTransferTargets` mitschicken.
  Nach „Papier einordnen, Neues Konto“ fehlt das neue Konto als Übertragsziel, wenn die Ziele in der Sitzung schon geladen waren. Es erscheint erst nach einem Neuladen der App. Selten. Der Umbau spart rund 120 Zeilen, die Ziele stehen dann nach Name.
- src/Client/State.fs:1235 | ledger-README „Übersicht“, Muster ledger-etfe2 | mittel | Späte Antworten, die Kategorie oder Geld ändern, auch auf der Übersicht (`ReloadRequested`) und im Budget (`QuietReloadRequested`) nachladen lassen.
  Kategorie in der Buchung ändern und sofort zurück ins Budget: Der Monat zeigt den alten Betrag, auch nach „Rückgängig“ in der Leiste. Nur bei langsamer Antwort.
- src/Client/State.fs:693 | ledger-README „Durchgehen“ | mittel | Steht die Seite schon auf `Review`, bei `OpenReview` die Schlange neu laden (`ReviewOpened`).
  Abruf endet, während das Durchgehen offen ist, „Jetzt durchgehen“ im Sheet tut dann nichts. Die neuen Buchungen fehlen, am Ende steht „Alles geprüft“.
- src/Client/Components/Ledger/State.fs:970 | review-complexity 4 Zustand, der sich ableiten ließe | mittel | `QuestionCounts` nur noch vom Server nehmen, das lokale Mitzählen samt `questionRunning` und `recountAfterReread` entfällt.
  Der Zähler zählte schon doppelt (Fix 835c6286), zwei weitere Commits zogen nach. Rund 60 Zeilen weniger, die Zahl stimmt eine Antwort später.
- src/Client/Components/Ledger/State.fs:4911 | review-complexity 3 Mehrere Wege für dasselbe | mittel | `RunRefreshEntry`, `RunRereadQuestion` und `RunReviewRefresh` zu einem Weg über `applyEntryReread` zusammenlegen.
  Alle drei lesen dieselbe Buchung neu und prüfen verschieden, ob die Antwort veraltet ist. Rund 50 Zeilen weniger, Risiko mittel.
- src/Client/Components/Ledger/State.fs:4268 | ledger-README „Durchgehen“, Vorschläge zum Payee | niedrig | Nach `PayeeSet` und `PayeeRestored` auf der gezeigten Karte `RunReviewSuggestions` mit dem neuen Payee schicken und alte Vorschläge leeren.
- src/Client/Components/Ledger/State.fs:5590 | standards/frontend/overview.md „Späte Antworten“ | niedrig | In `NewQuestionsLoaded` Buchungen auslassen, deren Frage sich seit dem Start der Abfrage geändert hat.
  Sonst hängt eine eben erledigte Frage noch einmal hinten an der Schlange, bis die Karte gezeigt wird.

## Acceptance criteria
- [ ] Wird im Refinement festgelegt.

## Notes
Erfasst über `quick-capture` am 2026-12-24 nach Romans Auswahl, roh und nicht verfeinert. Die Task ist bewusst groß, kleiner geschnitten wird im Refinement.
