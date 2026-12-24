---
id: ledger-qbt3r
title: "Angefangene Eingaben gehen ohne Meldung verloren"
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
Ein Kartenwechsel oder Seitenwechsel schließt das Detail und verwirft den offenen Entwurf. Den Schutz gibt es für den Split-Editor
und für „Fragen an dich“, beim Memo im Durchgehen und beim Tipp auf eine Nachricht fehlt er.

## What
Befunde der Gruppe G1 aus dem Bestandsreview vom 2026-12-24, Bericht: `.agentheim/knowledge/reviews/2026-12-24-ledger.md`.

- src/Client/Components/Ledger/Types.fs:2552 | ledger-README „Fragen an dich“ (offene Eingabe hält die Karte), Schutz wie ledger-cyd1t | hoch | `reviewCardHeld` auch bei offenem Memo-Entwurf wahr machen (über `reviewCardEditing`) und „Später“, „Passt, weiter“ und „fragen“ mit Grund sperren.
  Am PC: „Details“ offen, Memo tippen, dann „Passt, weiter“, „Später“ oder „Lena fragen“ klicken. Der Entwurf ist weg. In „Fragen an dich“ gilt das für „Später“ und Zurückfragen. `lenaEvents` in `src/Tests/LedgerReviewClientTests.fs:961` schreibt den Verlust als erwartet fest und muss mit.
- src/Client/State.fs:809 | ADR 0124 Punkt 12 (eine angefangene Eingabe bleibt) | hoch | Beim Tipp auf eine Nachricht mit offenem Memo-, Betrags-, Payee- oder Split-Entwurf nicht sofort wechseln, sondern eine Meldung mit „Ansehen“ zeigen oder fragen.
  `NavigateTo Questions` führt zu `QuestionsOpened` (Ledger/State.fs:5501), das ruft `closeDetail` und setzt `SplitEditor = None`. „Neue Buchung“ bleibt erhalten. `src/Tests/PwaTests.fs:397` prüft nur die Navigation.
- src/Client/Components/Ledger/State.fs:5729 (auch 5645) | dieselbe Invariante | mittel | Im Durchgehen wie bei „Fragen an dich“ vor `advanceReview` prüfen, ob auf der Karte eine Eingabe offen ist.
  Kommt die Antwort auf „Passt, weiter“ oder ein Neulesen, während im Panel schon ein Memo entsteht, schaltet die Karte weiter. Das Fenster ist klein. Verwandt mit Kann-Sammlung ledger Punkt 8.

## Acceptance criteria
- [ ] Wird im Refinement festgelegt.

## Notes
Erfasst über `quick-capture` am 2026-12-24 nach Romans Auswahl, roh und nicht verfeinert. Die Task ist bewusst groß, kleiner geschnitten wird im Refinement.
