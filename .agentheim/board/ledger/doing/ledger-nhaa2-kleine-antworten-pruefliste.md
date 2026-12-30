---
id: ledger-nhaa2
title: "Kassenbuch: sechs kleine Änderungen aus der Prüfliste (Historie der Bewertung, Panel am Depot, doppelte Buchung, Durchgehen, Herkunft, „Neu laden“)"
status: doing
type: feature
context: ledger
created: 2026-12-30
completed:
depends_on: [design-system-001]
blocks: []
tags: [pruefliste, detail, durchgehen]
related_adrs: [0117, 0122]
related_research: []
prior_art: [ledger-nwd34, ledger-k4d2r, ledger-h5d5q, ledger-xh9mz, ledger-k479r]
---

## Why
Roman hat die Vorschläge am 2026-12-30 freigegeben. Sie sind klein und liegen alle im Kassenbuch, deshalb eine Task.

## What
1. **Historie einer Bewertung** (`describeValuationRecorded`, `Ledger/QueryHandlers.fs`): Der Satz nennt Marktwert und Kontostand davor,
   darunter steht je Papier eine eigene Zeile, statt alles mit „; “ in einem Satz. Kein neues Pflichtfeld in `src/Shared`.
2. **Panel am Depot** (`panelOverview`): Auf einem Konto außerhalb des Budgets fehlt die Zeile „Ohne Kategorie ✓ keine“.
3. **Doppelt gesendete „Neue Buchung“** (`bookingAlreadyRecordedText`): „Diese Buchung steht schon im Kassenbuch. Für eine weitere das
   Formular schließen und neu öffnen.“
4. **Durchgehen am PC mit offenen Details:** Fragt jemand den Nutzer etwas, ist „Erledigt“ im Detail neben der Karte ein Rahmenknopf.
   „Passt, weiter“ bleibt der einzige gefüllte Knopf. Außerhalb des Durchgehens bleibt „Erledigt“ gefüllt.
5. **Herkunft:** Unten im Detail und oben auf der Karte im Durchgehen steht „von Lena erfasst“ statt nur „Lena“ (im Detail ohne
   vorangestelltes „Herkunft:“). Das gilt für `DecidedInBb` und `AddedViaQuickAdd` mit bekanntem Namen. Die Historie zeigt weiter nur den Namen.
6. **„Durchgehen nicht neu geladen“** (`FeedbackSlot.queueKept`): Der Knopf heißt „Neu laden“. „Seite nicht gewechselt“ behält „Ansehen“.

## Acceptance criteria
- [ ] Eine Bewertung mit zwei Papieren ergibt einen Kopfsatz und zwei Papierzeilen, jede mit Name, ISIN, Stück, Kurs und Kurszeit. Der Hinweis „nur Kursänderung, Kauf oder Verkauf nicht zugeordnet“ bleibt erhalten.
- [ ] Bei 412 px bricht keine Papierzeile seitlich aus.
- [ ] Am Depot fehlt „Ohne Kategorie“ im Panel, auf Budget-Konten und in „Alle im Budget“ steht die Zeile wie bisher.
- [ ] Der Server liefert beim zweiten Senden derselben Buchung den neuen Text und bucht nichts. Am Handy ist er ganz lesbar.
- [ ] Im Durchgehen am PC mit offenen Details und einer Frage an den Nutzer ist genau ein Knopf gefüllt.
- [ ] Detail und Karte zeigen „von <Name> erfasst“. Ohne bekannten Namen, bei Import, Regel, Bob und Bewertung bleibt der heutige Text.
- [ ] Die Historie zeigt weiter nur den Namen.
- [ ] „Durchgehen nicht neu geladen“ trägt „Neu laden“, und der Knopf lädt die Schlange neu.

## Notes
Keine Skizze, nur Texte und vorhandene Bausteine. Prüfliste: `w21-nwd34-historie-lang`, `w22-k4d2r-panel`, `w22b-h5d5q-doppelt`,
`w24-xh9mz-durchgehen-details`, `w24-xh9mz-herkunft`, `w28-k479r-ansehen-neu-laden`.
