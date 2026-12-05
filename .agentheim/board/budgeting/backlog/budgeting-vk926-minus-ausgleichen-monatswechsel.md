---
id: budgeting-vk926
title: "Minus ausgleichen: Sheet überlebt den Monatswechsel und verliert Antworten"
status: backlog
type: bug
context: budgeting
created: 2026-12-05
completed:
depends_on: [design-system-001]
blocks: []
tags: [bestandsreview, client, minus-ausgleichen]
related_adrs: [0098, 0104]
related_research: []
prior_art: []
---

## Why
Bestandsreview budgeting vom 2026-12-05, Gruppe G1. Roman hat die Gruppe als Task gewählt.

## What
Alle Befunde der Gruppe in Befundform, wörtlich aus dem Bericht `.agentheim/knowledge/reviews/2026-12-05-budgeting.md`:

### G1 Minus ausgleichen: Sheet überlebt den Monatswechsel und verliert Antworten (hoch, 4 Befunde, budgeting)
Das Sheet hängt an seinem Monat, die Seite rechnet aber mit dem gezeigten Monat. Rückt der gezeigte Monat weiter oder
schließt das Sheet während eines Aufrufs, passen Rechnung, Auftrag und Rückmeldung nicht mehr zusammen.

- src/Client/Components/Budget/State.fs:504 | ADR 0104 (Ausgleichen an den Monat des Sheets), .claude/rules/elmish-state.md (Zustand nur gültig in einer Kombination) | hoch | `closesBalance` schließt das Sheet bei `SelectMonth`, aber nicht, wenn `FrameRefreshed` (State.fs:588) den gezeigten Monat weiterrückt (Seite offen über den Monatsersten). Danach rechnet `Balance.update` mit `ctx.Month` (neuer Monat), `Submit` (Balance.fs:507) schickt den Auftrag an `sheet.Month` (alter Monat): Beträge aus dem neuen Monat werden im alten zurückgenommen. Das Sheet schließen, sobald `shownMonth` nicht mehr `sheet.Month` ist, und in `Balance.input` nur arbeiten, wenn `month.Month = sheet.Month`.
- src/Client/Components/Budget/Balance.fs:527 | ADR 0098 (jede Rückmeldung hat einen festen Platz, Fehler bleiben bis zur nächsten Aktion) | mittel | `Close` und jedes `closesBalance` schließen das Sheet auch während `BalanceSending`. Die Antwort fällt in `discarded` (Balance.fs:407-415) und bringt nur `MonthStale`: Ablehnung, Abbruch oder gescheiterte Zeilen mit „Erneut senden“ erscheinen nirgends. Schließen sperren, solange `Call <> BalanceIdle`, oder die verworfene Antwort als `ShowLine` in die Leiste geben.
- src/Client/Components/Budget/State.fs:689 | standards/frontend/overview.md „Gelerntes“ (späte Antworten) | niedrig | `recentCmd` startet aus `OpenPicker`, `OpenBalance` und `BalanceFromOverview`, `RecentCounterpartsLoaded` trägt keine Generation; eine ältere Antwort kann eine neuere überschreiben. Lese-Nummer mitgeben wie `MonthStartCheckGeneration`.
- src/Client/Components/Budget/Moves.fs:726 | .claude/rules/elmish-state.md (jede Failure wird angezeigt) | niedrig | `RecentCounterparts = Failure` wird still zu einer leeren Liste, auch im Sheet (`balanceContext`, State.fs:488). Den Ausfall als kurzen Satz zeigen oder die Ausnahme in der README festhalten.

## Acceptance criteria

Sheet und Monat (`src/Client/Components/Budget/State.fs`, `Balance.fs`):

- [ ] Rückt der gezeigte Monat weiter, während „Minus ausgleichen“ offen ist (Seite offen über den Monatsersten, kein Monat gewählt), schließt das Sheet. Das gilt auch, wenn ein Rahmen nach „Wiederholen“ den Monat weiterrückt. Kein Weg zeigt ein Sheet, dessen Monat nicht der gezeigte ist (eine Prüfung am Ende von `update` über `shownMonth`, kein weiterer Fall in `closesBalance`).
- [ ] `Balance.update` nimmt eine Eingabe (Tippen, Schritte, „Rest“, Zurücknehmen, Rückgängig, Erneut senden) nur an, wenn der Monat im Kontext der Monat des Sheets ist. Sonst ändert sich nichts, und es geht kein Auftrag hinaus.
- [ ] Regressionstest (Client-`update` unter .NET, `src/Tests/BalanceClientTests.fs`, der Kommentar nennt den Bug), vor dem Fix rot. GIVEN: Monat 2026-11 geladen, Zu verteilen −182,90 €, kein Monat gewählt, Sheet offen, Restaurant 92 eingetragen. WHEN: `FrameRefreshed` mit laufendem Monat 2026-12, danach `Loaded` mit Dezember, danach `Submit`. THEN: Das Sheet ist zu, und kein `assignMany` ging an 2026-11. Dazu ein Test auf `Balance.update`: Kontext-Monat Dezember, Sheet November, dann bleiben `TextChanged` und `Submit` ohne Wirkung und ohne `SendRun`.
- [ ] Intakt, bleibt grün: Ein `FrameRefreshed`, der den gezeigten Monat nicht ändert, lässt das Sheet offen, samt Eingabe und laufendem Aufruf. Mit gewähltem vergangenem Monat bleibt das Sheet über den Monatsersten offen. Die bestehenden Tests zum Schließen bei Monatswechsel und Verlassen der Seite bleiben grün.

Antwort nach dem Schließen (entschieden von Roman am 2026-12-05: Schließen bleibt möglich):

- [ ] Schließen bleibt während eines Aufrufs möglich (Schließen, Wischen, Esc, Monatswechsel, Verlassen der Seite). Kommt die Antwort, nachdem das Sheet zu ist, steht sie am nächsten Platz nach Styleguide §7.13: im offenen Inspektor als Zeile im Sheet, sonst in der Leiste, am PC als Toast (`routeSheetLine`). Die Texte sind die des Sheets:
  - Ablehnung rot: „Nicht zurückgenommen: <Grund>“
  - Abbruch gelb: „Unklar, ob zurückgenommen wurde: <Meldung>. Der Stand wird neu gelesen.“
  - alles geschrieben, grün ohne „Rückgängig“: „✓ <Summe> aus <n> Kategorien zurückgenommen“
  - Teilfehler gelb: „<k> von <n> zurückgenommen, <Betrag>“, darunter die gescheiterten Kategorien, ohne Knopf „Erneut“
  - Für Rückgängig und Erneut senden gelten die Texte des Sheets entsprechend („Nicht zurückgeholt: …“, „Unklar, ob zurückgeholt wurde …“, „Rückgängig: …“, „Nicht gesendet: …“, „Unklar, ob erneut gesendet wurde …“).
  - Der Monat wird wie heute neu gelesen.
- [ ] Die späte Antwort eines früheren Sheets, während ein neues Sheet offen ist, ändert das offene Sheet nicht (wie heute) und geht als Meldung in die Leiste.
- [ ] Nach „Seite verlassen“ während eines Aufrufs kommt die Antwort als Meldung in der Leiste der neuen Seite an, wie `pauseRejectedAwayText`.
- [ ] Regressionstest (Client-`update` unter .NET), vor dem Fix rot. GIVEN: Sheet offen, Restaurant 92, Zurücknehmen gesendet. WHEN: `Close`, dann `Answered (call, Error "Monat nicht lesbar")`. THEN: Die Meldung „Nicht zurückgenommen: Monat nicht lesbar“ geht rot hinaus (heute `NoOp`). Derselbe Test läuft je Ende (`Close`, `SelectMonth`, `PageLeft`, weiterrückender `FrameRefreshed`) und je Antwortart (Ablehnung, Abbruch, Teilfehler, alles geschrieben).
- [ ] Intakt, bleibt grün: Eine Antwort an das offene Sheet steht weiter als Ergebnis über dem Knopf und nicht zusätzlich in der Leiste. Die Aufzählung „in allen Reihenfolgen“ (`walkBalance`) bleibt grün: Doppeltipp gesperrt, höchstens ein Aufruf je Nachricht, eine fremde Antwort ändert das Sheet nicht.

Zuletzt verwendet:

- [ ] „Zuletzt verwendet“ übernimmt nur die Antwort auf die zuletzt gestartete Abfrage (Lese-Nummer wie `MonthStartCheckGeneration`). Regressionstest (Client-`update`), vor dem Fix rot: Abfrage 1 aus dem Picker, dann Abfrage 2 beim Öffnen des Sheets. Die Antwort auf 2 kommt mit Liste, danach die Antwort auf 1 mit Fehler. Die Liste aus 2 bleibt stehen.
- [ ] Scheitert „Zuletzt verwendet“, fehlt der Abschnitt im Picker und im Sheet ohne Meldung, die Zeilen stehen in ihren Gruppen. Das steht als Ausnahme in der README (Bullet **Zuletzt verwendet**).

Abschluss:

- [ ] Am Handy (412 px) während „Zurücknehmen“ das Sheet herunterwischen: Die Antwort steht danach lesbar in der Leiste (Aktion oben, Grund darunter, beim Teilfehler die Kategorien nicht abgeschnitten). [human-eye]
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes

Refinement 2026-12-05: Alle vier Befunde am Code auf `main` nachgelesen, sie gelten. Roman hat entschieden: Schließen bleibt während eines Aufrufs möglich, die Antwort geht in die Leiste.

Beim Nachlesen gefunden, gehört zur Task:

- `BalanceView.balanceSheet` und `balancePanel` (`BalanceView.fs:243-295`) zeigen das Sheet mit `model.Month`, egal welcher Monat das ist.
- `FrameLoaded` mit `frameMovesMonth` (`Month.fs:298`) rückt den Monat genauso weiter, ohne dass `closesBalance` greift (heute nur über `Load` nach gescheitertem Monat mit stehendem Sheet erreichbar).
- Der Bug tritt nur ohne gewählten Monat auf (`ChosenMonth = None`), also im laufenden Monat über den Monatsersten.
- Dieselbe Lücke wie bei „Zurücknehmen“ gilt für Antworten auf Rückgängig (`UndoAnswered`, `UndoLost`) und Erneut senden (`Retried`, `RetryLost`).
- `PageLeft` und ein weiterrückender Monat lassen sich nicht sperren, der Weg in die Leiste ist deshalb in jedem Fall nötig.

Entschieden aus den Quellen, ohne Frage an Roman:

- Leiste statt Verwerfen: Styleguide §7.13 Platz 3, ADR 0098.
- Erfolg nach dem Schließen wird gemeldet (grüne Zeile), weil jede Rückmeldung einen Platz hat (§7.13, ADR 0098).
- Kein „Rückgängig“ nach dem Schließen: README budgeting, **Rückgängig (Ausgleichen)**, „Das Angebot endet mit Schließen“.
- Kein „Erneut“ in der Leiste beim Teilfehler: Der vorhandene Weg `RetryBudgetMove` startet nur, wenn der gezeigte Monat die offene Rückschreibung trägt, nach einem Monatswechsel wäre der Knopf ohne Wirkung. Erneut senden läuft über die Markierung „noch nicht in YNAB“ an der Kategorie (**Offene Rückschreibung**).
- „Zuletzt verwendet“ scheitert ohne Meldung: Kommentar `Moves.fs:723` und §7.13 („Ein Zustand der Seite ist keine Meldung“). Die im Befund zitierte Regel („jede Failure wird angezeigt“) steht so nicht in `.claude/rules/elmish-state.md`.

Für den Worker:

- `walkBalance` (`BalanceClientTests.fs:401`) zählt jeden Effekt außer `MonthStale` als gestarteten Aufruf. Ein neuer Effekt für die Meldung nach dem Schließen muss dort herausgefiltert werden, sonst wird die Aufzählung rot.
- Die Texte nicht neu erfinden: `result`, `failureLine` und `partial` (`Balance.fs:321-358`) so schneiden, dass sie aus Bericht oder Fehler allein entstehen. Ein geschlossenes Sheet hat keinen `Run` mehr.
- Die Meldung geht als `ShowLine` hinaus, damit `routeSheetLine` den Platz wählt, nicht direkt als Toast. Das Teilen am ersten „: “ beachten, damit Aktion und Grund richtig in den zwei Zeilen landen.
- Die Prüfung „Monat passt“ gehört ans Ende von `State.update`, nachdem `transition` gelaufen ist. `closesBalance` wird vorher ausgewertet und kennt den neuen Rahmen nicht. Schließt diese Prüfung das Sheet, gilt für eine laufende Antwort derselbe Weg in die Leiste.
- `RecentCounterpartsLoaded` bekommt eine Nummer, dadurch ändern sich die Msg-Form und alle Aufrufer in `src/Tests/MoveMoneyClientTests.fs`. Die Tests dort zu `FrameRefreshed` (um 858 bis 869 und 1646) müssen grün bleiben.
- Kein Fable.Remoting-Record ist betroffen, an den Playwright-Fixtures ändert sich nichts.
- README_DELTA budgeting: **Rückgängig (Ausgleichen)** (der Satz „Eine Antwort an ein geschlossenes Sheet … wird verworfen“ wird ersetzt: das Sheet schließt, wenn der gezeigte Monat weiterrückt, eine Antwort nach dem Schließen steht in der Leiste, ohne Rückgängig), **Zurücknehmen** (Halbsatz zur Meldung nach dem Schließen), **Zuletzt verwendet** (scheitert die Abfrage, fehlt der Abschnitt ohne Meldung, eine ältere Antwort wird verworfen). Prüfung 7 betrifft „verworfen“ und „geschlossenes Sheet“. Vorher `npm run check:readme-delta -- --bc budgeting`.
- Kein ADR nötig, das Verhalten folgt aus ADR 0098 und §7.13, ADR 0104 bleibt unberührt.
- budgeting-kyxjj (Rückmeldungen im Budget) berührt ebenfalls `Budget/State.fs`: möglicher Merge-Konflikt, keine Abhängigkeit.
- Prüfliste nach dem Bau: ein Punkt zur Leiste nach dem Schließen (Sichtprüfung am Handy).
