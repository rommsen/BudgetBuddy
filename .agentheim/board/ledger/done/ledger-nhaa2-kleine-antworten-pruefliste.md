---
id: ledger-nhaa2
title: "Kassenbuch: sechs kleine Änderungen aus der Prüfliste (Historie der Bewertung, Panel am Depot, doppelte Buchung, Durchgehen, Herkunft, „Neu laden“)"
status: done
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

## Verifier note (iteration 1)

**REASONS:** Die README von banking-import (Zeile 39, „Jetzt durchgehen“) nennt an der Meldung weiter „Ansehen“, der Knopf heißt jetzt „Neu laden“. Kein Delta zieht den Satz nach. Alle Kriterien sind belegt.
**SUGGESTED_FIX:** Eine README-Handänderung für banking-import, kein Code.
**ITERATION_HINT:** likely-fixable
**Behoben:** vom Conductor als Handänderung (`ledger-nhaa2.hand-banking-import.md`).

## Outcome

Alle sechs Punkte stimmten mit dem Code überein, keiner war schon erledigt.

**Was sich ändert**
1. **Historie der Bewertung:** `describeValuationRecorded` (`src/Server/Ledger/QueryHandlers.fs`) liefert Kopfsatz und Papierzeilen, getrennt durch `\n`. Der Hinweis „nur Kursänderung, Kauf oder Verkauf nicht zugeordnet“ steht am Ende des Kopfsatzes. `HistoryList` zeigt jede Zeile als eigenen Block mit 4 px Abstand. Kein neues Feld in `src/Shared`. Der Satz entsteht beim Lesen, gespeicherte Bewertungen zeigen ihn also auch. Ein älterer Client zeigt den Umbruch als Leerzeichen.
2. **Panel am Depot:** `PanelOverview.WithoutCategory` ist eine Option, `None` auf jedem gewählten Konto außerhalb des Budgets, auch während die Liste lädt.
3. **Doppelt gesendet:** neuer Text in `bookingAlreadyRecordedText`. Er stimmt: jedes Öffnen von „Neue Buchung“ zieht eine neue Id (`openCapture`).
4. **Durchgehen am PC:** „Erledigt“ im Detail ist neben der Karte ein Rahmenknopf (`detailResolvePrimary`, `detailBesideReviewCard`). Am Handy und außerhalb des Durchgehens bleibt er gefüllt. „Fragen an dich“ bleibt, wie es war: am PC fehlt „Erledigt“ im Detail, gefüllt ist nur „Erledigt, weiter“.
5. **Herkunft:** `entryOriginText` (Karte, auch die Duplikat-Karte) und `detailOriginText` (Detail) zeigen „von Lena erfasst“. Die Historie nutzt weiter `historyWhoTag`.
6. **„Neu laden“:** nur die Beschriftung in `FeedbackSlot.queueKept` ist neu, das Neuladen gab es schon.

**Beim Umsetzen entschieden (für die Prüfliste)**
- „Geprüft“ ist im Durchgehen am PC neben der Karte immer ein Rahmenknopf, auch ohne Frage. Vorher war es dort ohne Frage gefüllt und wäre nach „Erledigt“ neben „Passt, weiter“ wieder gefüllt worden. Bild: `4-durchgehen-details-1440.png`.
- Wer im Panel neben der Karte den Betrag bearbeitet oder aufteilt, sieht dort weiter ein gefülltes „Speichern“. „Passt, weiter“ ist solange gesperrt. Nicht geändert.

**Belege je Kriterium**
- Zwei Papiere, Hinweis: `LedgerValuationTests`, „Bewertung in der Historie (rein)“, zwei Fälle, sie ersetzen den bisherigen Test mit dem alten Satz.
- 412 px: Zustand `kassenbuch-detail` in `scripts/layout-states.mjs` trägt eine Bewertung mit zwei langen Papieren und bricht ab, wenn ein Papier keine eigene Zeile hat oder über seine Spalte ragt. Einzeln gelaufen mit `durchgehen-karte` und `durchgehen-details-payee`: 10 Läufe ohne Befund. Gemessen 0 px Überstand, Gegenprobe mit `nowrap` 661 px. Kein neuer Zustand.
- Depot: `LedgerPanelOverviewTests`, mit Bankkonto außerhalb, Wertpapierkonto im Budget, Girokonto und „Alle im Budget“.
- Doppelt: `LedgerBookingCaptureTests` (Text, kein weiteres Ereignis). Am Handy prüft `scripts/ledger-capture.test.mjs`, dass der ganze Text im Bild über den Knöpfen steht.
- Ein gefüllter Knopf: `LedgerQuestionWalkTests`, mit Handy und „außerhalb des Durchgehens“. Im Browser bei 1440 px gezählt: nur „Passt, weiter“.
- Herkunft und Historie: `LedgerDetailTests`, alle neun Herkünfte mit und ohne Namen.
- „Neu laden“: `PwaTests`. Im Browser bei 412 und 1440 px las der Klick die Schlange genau einmal neu. „Seite nicht gewechselt“ behält „Ansehen“ (bestehender Test).
- Rot vor der Änderung: 8 Tests, alle wegen der erwarteten Werte.

**Angepasster Test:** `scripts/regel-aus-buchung.test.mjs` nutzt dieselbe Fixture und war im ersten vollen Gate rot. Durch die längere Historie lag „Regel anlegen“ am Ende des Inhalts über dem Bild, der Tipp rollte selbst (55 statt 554). Der Test rollt die Zeile jetzt in die Mitte. Die Aussage (Scrollstand bleibt nach Schließen) ist gleich.

**Gate:** `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-nhaa2.gate.log`, `VERIFY: PASS (dotnet 7847 grün, node 600 grün, …)`. Es ist der zweite volle Lauf, der erste war rot wie oben beschrieben. Danach keine Datei im Worktree geändert. Die Sweeps sind nicht gelaufen, sie sind bei dieser sichtbaren Änderung nach dem Review-Lauf fällig.

**Bilder** (erfundene Daten, 412 und 1440 px): `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-nhaa2-shots/`, nummeriert nach den Punkten. Das Panel (Punkt 2) gibt es nur am PC. Die Bewertung steht im Bild an einer Amazon-Buchung, weil die Fixture sie dort trägt.

**README**
- ledger: Block `README_DELTA`, dieselbe Fassung in `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-nhaa2.delta-ledger.iter-1.json`, dazu die Handänderung unten (`/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-nhaa2.hand-ledger.md`).
- design-system: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-nhaa2.delta-design-system.iter-1.json` (`Detail.question` mit Rahmenknopf).
- `check:readme-delta` für beide Exit 0. Für ledger mit `--keep "Ansehen"`: Das Wort steht noch zu Recht in Zeile 256 („Ansehen“ in „Zu tun“) und 330 („Seite nicht gewechselt“).
- Ganz nachgelesen: BuchungÜbernehmen passt, BuchungErfassen passt, EntryQuestionAsked passt, EntryDetailsChangeObservedInYnab passt, EntryFlagChangedInBb passt, ValuationRecorded nachgezogen.

Handänderung ledger-README:
- ALT: Historien-Satz „Bewertung angelegt: Marktwert <Betrag>, Kontostand davor <Betrag>; <Name> (<ISIN>): <Stück> Stück, Kurs <Kurs> vom <Kurszeitpunkt>“, bei `PriceEffectOnly` dazu „nur Kursänderung, Kauf oder Verkauf nicht zugeordnet“, auch bei einem Übertrag ohne Stücke im Bestand
  NEU: Historien-Satz mit mehreren Zeilen (`\n`, ledger-nhaa2): der Kopfsatz „Bewertung angelegt: Marktwert <Betrag>, Kontostand davor <Betrag>“, bei `PriceEffectOnly` dahinter „; nur Kursänderung, Kauf oder Verkauf nicht zugeordnet“, auch bei einem Übertrag ohne Stücke im Bestand, darunter je Papier eine Zeile „<Name> (<ISIN>): <Stück> Stück, Kurs <Kurs> vom <Kurszeitpunkt>“

**Kann-Sammlung ledger:** Am Depot steht über der Liste weiter der Filter „Ohne Kategorie“, obwohl dort keine Buchung eine Kategorie haben kann.
