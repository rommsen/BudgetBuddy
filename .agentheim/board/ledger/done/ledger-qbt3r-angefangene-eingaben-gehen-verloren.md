---
id: ledger-qbt3r
title: "Angefangene Eingaben gehen ohne Meldung verloren"
status: done
type: bug
context: ledger
created: 2026-12-24
completed:
depends_on: [design-system-001]
blocks: []
tags: [review, durchgehen, web-push]
related_adrs: [0098, 0122, 0124]
related_research: []
prior_art: [ledger-cyd1t, ledger-g6jy5, ledger-fkbqw]
---

## Why
Ein Kartenwechsel oder Seitenwechsel schließt das Detail und verwirft den offenen Entwurf. Den Schutz gibt es für den Split-Editor
und für „Fragen an dich“, beim Memo im Durchgehen und beim Tipp auf eine Nachricht fehlt er.

## What
Mit „offene Eingabe“ ist ein geöffnetes Feld für Memo, Betrag oder Payee oder ein offener Split-Editor gemeint, auch ohne Änderung
(wie `reviewCardEditing`).

1. **Durchgehen und „Fragen an dich“:** Eine offene Eingabe an der Karte hält die Karte fest. Was die Karte wechselt, ist gesperrt und
   nennt den Grund. Eine späte Antwort wechselt sie auch nicht.
2. **Tipp auf eine Web-Push-Nachricht:** Bei offener Eingabe auf der gezeigten Seite bleibt BB auf der Seite und zeigt eine Meldung mit
   „Ansehen“. Erst „Ansehen“ wechselt.

Beides hat Roman am 2026-12-24 entschieden. Nur `src/Client`, kein Server.

## Acceptance criteria

**Karte im Durchgehen**
- [ ] Mit offener Eingabe an der gezeigten Karte tun „Passt, weiter“, „Später“ und „<Name> fragen“ nichts: Karte, Feld und Entwurf bleiben, kein Aufruf geht hinaus. Das gilt für den Klick, das Wischen und die Nachrichten `ReviewConfirm`, `ReviewSkip`, `ReviewAsk` und `ReviewQuestion (AskUser …)`. Bei offenem Split-Editor ist „fragen“ damit auch im Durchgehen gesperrt, bisher nur bei „Fragen an dich“.
- [ ] „Erledigt“ und „Frage zurücknehmen“ lassen die Karte stehen und bleiben im Durchgehen frei.
- [ ] Die drei Knöpfe sind gedämpft, ihr `title` nennt den Grund: „Erst das Memo speichern oder abbrechen“, „Erst den Betrag speichern oder abbrechen“, „Erst den Payee speichern oder abbrechen“, bei der Aufteilung wie bisher „Erst die Aufteilung speichern oder abbrechen“.
- [ ] Nach Speichern oder Abbrechen der Eingabe sind die Knöpfe wieder frei.
- [ ] Bei „Fragen an dich“ gilt dasselbe für „Erledigt, weiter“, „Später“ und „<Fragender> fragen“.

**Späte Antworten**
- [ ] Läuft „Passt, weiter“ und beginnt vor der Antwort eine Eingabe, bleibt die Karte nach `ReviewConfirmed (_, Ok _)` stehen, der Entwurf auch. Der Prüfvermerk ist gesetzt, die Zeile der letzten Aktion sagt „Passt“.
- [ ] Liest BB die Karte im Durchgehen neu und ist sie inzwischen geprüft, bleibt sie mit offener Eingabe stehen. An einer gelöschten oder zurückgehaltenen Buchung hält nichts, wie bei `editingHoldsQuestionCard`.
- [ ] Nach dem Ende der Eingabe kommt man von so einer stehengebliebenen, schon geprüften Karte mit „Passt, weiter“ und „Später“ weiter.

**Tipp auf eine Nachricht**
- [ ] Ist auf Kassenbuch, Durchgehen oder „Fragen an dich“ eine Eingabe offen und führt die Nachricht auf eine andere Seite (`#/fragen` oder die Übersicht bei der Bankmeldung), wechselt BB die Seite nicht. Der Entwurf bleibt.
- [ ] Es erscheint eine Meldung mit der Aktion „Seite nicht gewechselt“, dem Grund „Eine Eingabe ist noch offen.“ und dem Knopf „Ansehen“. Sie ist neutral, weder rot noch gelb.
- [ ] Der Ort folgt Styleguide §7.13: am Handy bei offenem Detail-Sheet als Zeile im Sheet (die Leiste läge verdeckt darunter), sonst Leiste, am PC Toast.
- [ ] „Ansehen“ wechselt zur Seite der Nachricht. Der Entwurf ist damit verworfen.
- [ ] Ohne offene Eingabe wechselt BB wie bisher sofort. Steht „Fragen an dich“ schon da, kommen neue Fragen wie bisher hinten dazu. „Neue Buchung“ bleibt wie bisher erhalten und löst die Meldung nicht aus.

**Tests und Doku**
- [ ] Regressionstests unter .NET für die beiden hohen Befunde, vor dem Fix rot, mit Kommentar zum Bug (Doktrin Punkt 8).
- [ ] `lenaEvents` in `LedgerReviewClientTests.fs` beschreibt das neue Verhalten: Mit offenem Memo ändern „Später“ und die „Passt“-Antwort weder Karte noch Entwurf. Die Aufzählung aller Reihenfolgen bleibt.
- [ ] ADR 0124 Punkt 12, die Kommentare an `NotificationTapped` und `reviewCardHeld` und die ledger-README (**Durchgehen**, „Fragen an dich“, Nachricht bei neuen Fragen) beschreiben das neue Verhalten.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Quelle: Bestandsreview vom 2026-12-24, G1, `.agentheim/knowledge/reviews/2026-12-24-ledger.md`. Die Befunde:

- src/Client/Components/Ledger/Types.fs:2552 | ledger-README „Fragen an dich“ (offene Eingabe hält die Karte), Schutz wie ledger-cyd1t | hoch | `reviewCardHeld` auch bei offenem Memo-Entwurf wahr machen (über `reviewCardEditing`) und „Später“, „Passt, weiter“ und „fragen“ mit Grund sperren.
  Am PC: „Details“ offen, Memo tippen, dann „Passt, weiter“, „Später“ oder „Lena fragen“ klicken. Der Entwurf ist weg. In „Fragen an dich“ gilt das für „Später“ und Zurückfragen. `lenaEvents` in `src/Tests/LedgerReviewClientTests.fs:961` schreibt den Verlust als erwartet fest und muss mit.
- src/Client/State.fs:809 | ADR 0124 Punkt 12 (eine angefangene Eingabe bleibt) | hoch | Beim Tipp auf eine Nachricht mit offenem Memo-, Betrags-, Payee- oder Split-Entwurf nicht sofort wechseln, sondern eine Meldung mit „Ansehen“ zeigen oder fragen.
  `NavigateTo Questions` führt zu `QuestionsOpened` (Ledger/State.fs:5501), das ruft `closeDetail` und setzt `SplitEditor = None`. „Neue Buchung“ bleibt erhalten. `src/Tests/PwaTests.fs:397` prüft nur die Navigation.
- src/Client/Components/Ledger/State.fs:5729 (auch 5645) | dieselbe Invariante | mittel | Im Durchgehen wie bei „Fragen an dich“ vor `advanceReview` prüfen, ob auf der Karte eine Eingabe offen ist.
  Kommt die Antwort auf „Passt, weiter“ oder ein Neulesen, während im Panel schon ein Memo entsteht, schaltet die Karte weiter. Das Fenster ist klein. Verwandt mit Kann-Sammlung ledger Punkt 8.

- Verworfen von Roman: nur bei geändertem Text sperren, beim Weitergehen speichern, vor dem Wechsel per Dialog fragen, den Entwurf über den Seitenwechsel behalten.
- Vorbild für Sperre und Grund: `reviewCardHeld`, `heldTitle` und `reviewSplitOpenTitle` (ledger-cyd1t). Tasten sind bei offener Eingabe schon gesperrt (`reviewOverlayOpen`).
- „Ansehen“ braucht einen neuen Fall in `ToastActionKind` (`src/Client/Types.fs`), Vorbild `ShowFetchResult`.
- Kann-Sammlung ledger Punkt 8 („Passt“ läuft, „Aufteilen“ öffnet den Editor, die Antwort schließt ihn) ist mit dem Kriterium zu `ReviewConfirmed` erledigt: Punkt dort streichen, ebenso die Ausnahme `not confirming` in `LedgerReviewSplitClientTests`.
- Nicht Teil der Task: Wechsel über die Navigation oder „Zurück“ mit offener Eingabe. Das löst der Nutzer selbst aus.

## Outcome

**Karte.** Eine offene Eingabe an der Karte (`entryInputOpen` in `src/Client/Components/Ledger/Types.fs`: Memo, Betrag, Payee, Split-Editor, auch ohne Änderung) sperrt „Passt, weiter“, „Später“ und „<Name> fragen“ für Klick, Wisch, Taste und Nachricht (`reviewCardHeld`, `reviewAskHeld`, `questionCommandHeld`). Die Knöpfe sind gedämpft, der `title` nennt den Grund (`reviewHeldTitle` in `View.fs`). „Erledigt“ und „Frage zurücknehmen“ bleiben im Durchgehen frei. Bei „Fragen an dich“ gilt dieselbe Sperre.

**Späte Antworten.** Nach `ReviewConfirmed (_, Ok _)` und beim Neulesen einer inzwischen geprüften Karte bleibt sie mit offener Eingabe stehen (`editingHoldsCard`), nicht bei gelöschter oder zurückgehaltener Buchung. Danach führen „Passt, weiter“ (ohne zweiten Aufruf) und „Später“ weiter, auch wenn die geprüfte Karte keine Kategorie hat.

**Tipp auf eine Nachricht.** `NotificationTapped` in `src/Client/State.fs` prüft `entryInputShown` und setzt sonst die neutrale Meldung `FeedbackSlot.pageKept`. „Ansehen“ ist `ToastActionKind.LeaveInputFor of Page`, die Wurzel macht daraus `LeaveInputTo`: Entwurf verwerfen, dann `NavigateTo`. Ein weiteres Ziel ist ein weiterer Wert bzw. ein weiterer Fall in `toastActionMsg`. Im Handy-Sheet steht die Zeile über dem Hauptknopf (`Feedback.sheetLineSilentWrapping`, neue Variante, in Galerie und Styleguide §5 und §7.13 eingetragen), auch in den Sheets Payee und Memo direkt über der Karte.

**Beim Umsetzen entschieden**
- Kommt die Antwort auf „Passt“, während die Aufteilung oder Kategorie der Karte noch gespeichert wird, bleibt die Karte ebenfalls stehen. Ohne das war die Aufzählung in `LedgerReviewSplitClientTests` ohne die Ausnahme `not confirming` rot (Details, Passt, Aufteilen, Speichern, Detail schließen, Antwort).
- Die Antwort auf „Rückgängig“ nach dem Verwerfen holt die Duplikat-Karte bei offener Eingabe nicht zurück, die Zeile sagt dann „Rückgängig“ mit dem Payee.
- Scheiterte die Rücknahme von „Passt“, schickt „Passt, weiter“ den Aufruf wie bisher, weil der Stand am Server offen ist.
- „Erneut“ nach einer verlorenen Frage tut bei offener Eingabe auf derselben Karte nichts, die Zeile bleibt.
- Endet die Eingabe, bevor „Ansehen“ getippt ist, bleibt die Meldung mit „Ansehen“, aber ohne den Grund (`shownFeedback`), weil er nicht mehr stimmt.

**Bekannt, nicht geändert.** Am Handy liegt die Leiste im Durchgehen nach dem Schließen des Sheets über der unteren Kante von „Passt, weiter“ (Bild `handy-meldung-leiste-nach-schliessen.png`). Das ist der Befund aus G4 (`.review-page-fit` zieht `--feedback-bar-height` nicht ab), den Roman in die Kann-Sammlung gelegt hat. Mit dieser Meldung kommt er häufiger vor. Am PC geht der Toast nach 5 s wie jeder andere (§7.13), danach ist „Ansehen“ dort weg.

**Tests.** Vor dem Fix rot, mit Kommentar zum Bug: `openInputTests` und `lenaWalkTests` in `src/Tests/LedgerReviewClientTests.fs`, `tapTests` in `src/Tests/PwaTests.fs`. `lenaEvents` beschreibt das neue Verhalten, die Aufzählung bleibt. In `LedgerReviewSplitClientTests` ist die Ausnahme `not confirming` weg. `LedgerQuestionWalkTests` prüft die Sperre bei „Fragen an dich“ für alle vier Eingaben. Browser: der bestehende `[fokus]`-Test in `scripts/durchgehen.test.mjs` prüft zusätzlich, dass das Memo den Fokus behält, wenn die Meldung erscheint. Der Sweep-Zustand `durchgehen-aufteilen-editor` enthält die Meldung am Handy (kein neuer Zustand). Der volle Sweep lief nicht, nur das Öffnen dieses Zustands bei 412 und 1440 px.

**Gate:** `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-qbt3r.gate.log` (`VERIFY: PASS`).

**Bilder** in `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-qbt3r-shots/`: `pc-durchgehen-memo-offen.png` (gesperrte Knöpfe), `pc-meldung-ansehen.png`, `pc-aufteilen-meldung.png`, `pc-payee-meldung.png`, `handy-durchgehen-memo-offen.png` (am Handy verdeckt das Sheet die gesperrten Knöpfe), `handy-meldung-ansehen.png`, `handy-meldung-im-detail.png`, `handy-meldung-leiste-nach-schliessen.png`, `handy-aufteilen-meldung.png`, `handy-payee-meldung.png`, `handy-kassenbuch-betrag-meldung.png`.

**Doku für den Conductor**
- ADR 0124 Punkt 12, neue Fassung wörtlich: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-qbt3r.adr-0124-nachtrag.md`.
- Weitere README-Deltas: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-qbt3r.delta-infrastructure.iter-1.json` und `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-qbt3r.delta-banking-import.iter-1.json`. Das ledger-Delta liegt zusätzlich als `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-qbt3r.delta-ledger.iter-1.json`. Alle drei sind durch `check:readme-delta`, wegen Prüfung 9 (`editingHoldsQuestionCard` in der ledger-README) brauchen infrastructure und banking-import `--also ledger=<ledger-Delta>`, solange das ledger-Delta nicht angewendet ist.
- Ganz nachgelesen: WartendeVerwerfen passt, EntryHeldAsPossibleDuplicate passt.
- Kann-Sammlung ledger Punkt 8 ist erledigt und kann dort gestrichen werden.
