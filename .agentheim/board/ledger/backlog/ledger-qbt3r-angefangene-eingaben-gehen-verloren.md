---
id: ledger-qbt3r
title: "Angefangene Eingaben gehen ohne Meldung verloren"
status: backlog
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
