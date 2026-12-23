---
id: budgeting-v7e3k
title: "Am Handy steht die Ablehnung zu einer anderen Kategorie auch im offenen Sheet, mit deren Namen"
status: done
type: feature
context: budgeting
created: 2026-12-23
completed:
depends_on: [infrastructure-wk8wp]
blocks: []
tags: [budget, rueckmeldung, client]
related_adrs: []
related_research: []
prior_art: [budgeting-nv1td]
---

## Why
Roman ändert am Handy das Zugewiesene von Essen und geht im Sheet mit dem Pfeil zur nächsten Kategorie. Lehnt der Server ab, steht die Meldung seit budgeting-nv1td (Ablehnung geht beim Verlassen verloren) in der Leiste. Das offene Sheet deckt die Leiste, er sieht die Meldung erst nach dem Schließen. Entscheidung Roman, 2026-12-23 (Prüfliste, Option B): Sie steht zusätzlich im offenen Sheet, mit dem Namen der anderen Kategorie.

## What
Gilt eine Warnung oder ein Fehler (`ShowCategoryLine`) einer anderen als der gezeigten Kategorie und ist das Sheet offen, setzt `routeSheetLine` (`src/Client/Components/Budget/State.fs`) den benannten Text aus `namedLine` („Nicht zugewiesen · Essen: <Grund>“) an beide Plätze: in die Leiste wie heute und als Zeile ins Sheet, im Ton der Meldung.

- Die Zeile im Sheet steht nur unter 1024 px. Am PC verdeckt das Panel den Toast nicht, dort bleibt es beim Toast allein.
- Die Zeile endet nach den Regeln, die für jede Zeile im Sheet gelten (nächste Aktion, andere Kategorie, anderer Monat, Schließen). Die Meldung in der Leiste bleibt davon unberührt und ist nach dem Schließen zu sehen.
- Die Zeile steht in jedem Tab des Sheets, der heute eine Zeile zeigt.
- Der Screenreader liest die Meldung nicht doppelt vor.
- Styleguide §7.13 Platz 2 und die README von budgeting beschreiben heute „nur im Sheet dieser Kategorie“. Beides nachziehen.

## Acceptance criteria
- [ ] GIVEN eine Zuweisung zu Essen läuft und am Handy steht das Sheet der nächsten Kategorie offen WHEN der Server ablehnt THEN steht im Sheet „Nicht zugewiesen · Essen: <Grund>“ in Rot, und nach dem Schließen steht die Meldung in der Leiste.
- [ ] Dasselbe bei Abbruch (gelb), Verschieben, Pause und Target.
- [ ] Am PC steht die Meldung nur im Toast, nicht zusätzlich im Panel.
- [ ] Gilt die Ablehnung der gezeigten Kategorie, steht sie wie bisher nur im Sheet und ohne Namen.
- [ ] Ist kein Sheet offen oder die Seite verlassen, ändert sich nichts.
- [ ] Wechselt Roman danach die Kategorie oder schließt das Sheet, ist die Zeile im Sheet weg.
- [ ] Tests über `update` in `src/Tests/BudgetAnswerPlaceTests.fs`, vor der Änderung rot. Screenshots bei 412 px und 1440 px mit gemockter Ablehnung.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`, Sweeps einmal am Endstand.

## Notes
Nach infrastructure-wk8wp (deutsche Fehlertexte) bauen, beide ändern `Budget/State.fs` und `BudgetAnswerPlaceTests.fs`. Der Test „Hat er nur die Kategorie gewechselt oder geschlossen …“ verlangt heute, dass das Sheet leer bleibt, und ändert sich mit dieser Task. Der Kasten der Zeile ist `sheetLineView` in `MovesView.fs`.

## Verifier note (iteration 1)
FAIL: Ein README-Satz zu Targets prüfen nannte das Sheet einer anderen Kategorie nicht, und ein Testkommentar behauptete, während einer Verschiebung führe kein Weg zu einer anderen Kategorie. Vom Conductor behoben, dazu das Hinrollen bei zwei Zeilen (Browser-Test vorher rot).

## Outcome

Kommt am Handy eine Ablehnung (rot) oder ein Abbruch (gelb) zu einer anderen als der gezeigten Kategorie, steht „Nicht zugewiesen · Essen: <Grund>“ jetzt auch im offenen Sheet. Die Meldung in der Leiste bleibt und ist nach dem Schließen zu sehen. Am PC steht sie nur im Toast.

**Umsetzung** (`src/Client/Components/Budget/`)
- Neues Feld `Model.OtherLine` neben `SheetLine`. `routeSheetLine` setzt den Text aus `namedLine` dort und in die Leiste, wenn ein Sheet offen ist. `namedLine` nimmt der Meldung ein „Rückgängig“ immer ab.
- `endSheetLines` (`Moves.fs`) beendet beide Zeilen: nächste Aktion, andere Kategorie, anderer Monat, Schließen, Verlassen, „Rückgängig“ und der Tipp auf den Pin.
- `update` kennt die Breite nicht. Wie sonst im Budget liest die View sie beim Rendern (`Viewport.isInspectorPanelViewport`), `otherLineShown` entscheidet daraus rein. Das Panel zeigt die Zeile deshalb nie, auch wenn das Fenster nach der Antwort breiter wird.
- `sheetLinesView` steht im Tab Geld (alle drei Modi) über dem Hauptknopf, in Buchungen, Historie und Target ohne Formular oben. Mit Formular steht die Zeile über „Target speichern“ und verdrängt dort keine Absage des Formulars.
- `Feedback.sheetLineSilent`: Aussehen wie `sheetLine`, ohne Ansage. Kein neuer Baustein, nur der vorhandene Schalter der Zeile nach außen gegeben.
- Styleguide §7.13 Platz 2 und die Liste in §5 sind nachgezogen.

**Kriterien und Tests** (`src/Tests/BudgetAnswerPlaceTests.fs`, 22 Tests, alle durch `update`)
1. und 2. „Hat er nur die Kategorie gewechselt …“ und „In jeder Reihenfolge der Wege …“: Zuweisen, Pause und Target, je Ablehnung und Abbruch mit Ton. Verschieben: Eine laufende Verschiebung hält den Inspektor fest. Von außen (Übersicht, angepinnte Kategorie, Steckbrief) öffnet BB trotzdem eine andere Kategorie, auf diesen drei Wegen ist der Fall geprüft.
3. `otherLineShown` in denselben Tests, dazu im Browser bei 1440 px.
4. „Bleibt Roman auf der Kategorie …“ (unverändert).
5. „Hat er die Seite verlassen …“ und der Fall „geschlossen“: keine Zeile, die Meldung wie bisher.
6. „Sie endet mit der nächsten Aktion …“: 13 beendende Nachrichten nach je zwei von fünf, die sie stehen lassen. Dazu „Zurück auf der ursprünglichen Kategorie …“ und in `OverviewPinsTests.fs` der Pin.
7. Vor der Änderung rot (Felder angelegt, noch ohne Wirkung), 7 von 21 Tests der Datei und der Pin-Test:
   - „Hat er nur die Kategorie gewechselt …“, „In jeder Reihenfolge …“, „Eine ungültige Eingabe fällt …“
   - „Sie endet mit der nächsten Aktion …“, „Die Ablehnung einer dritten Kategorie …“, „Steht dort „Rückgängig“ …“, „Eine Ablehnung zur gezeigten Kategorie danach …“
   - Grün war schon vorher „Zurück auf der ursprünglichen Kategorie …“. Der Test zur Verschiebung kam nach der Änderung dazu, sein Rot davor ist nicht belegt.
8. Gate: `VERIFY: PASS (dotnet 7412 grün, node 589 grün, dotnet build, npm run build, guard:classes, guard:tokens grün)`, Protokoll `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-v7e3k.gate.log`. Es galt vor der Nachbesserung, das volle Gate läuft am Endstand auf `main`. Sweeps nicht gelaufen, sie gehören an den Endstand (sichtbare UI-Änderung).

**Im Browser geprüft** (gemockte Antworten, Zuweisung zu Essen, dann Kleidung gezeigt)
- 412 px, Sheet offen: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/v7e3k-handy-ablehnung.png`, `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/v7e3k-handy-abbruch.png`, `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/v7e3k-handy-lang.png` (ein langer Grund bricht auf vier Zeilen um, nichts gekürzt), `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/v7e3k-handy-tab-target.png`
- 412 px, danach geschlossen: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/v7e3k-handy-ablehnung-geschlossen.png`, `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/v7e3k-handy-abbruch-geschlossen.png`, `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/v7e3k-handy-lang-geschlossen.png`
- 1440 px: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/v7e3k-pc-ablehnung.png`, `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/v7e3k-pc-abbruch.png`
- Breite gewechselt: Von 1440 auf 412 px steht die Zeile nach dem nächsten Rendern im Sheet, zurück auf 1440 px ist sie im Panel weg. Wird das Fenster breiter, ohne dass etwas neu rendert, bleibt das ganze Sheet samt Zeile bis zum nächsten Rendern stehen, wie heute.
- Beide Zeilen zugleich: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/v7e3k-handy-zwei-zeilen.png`

**Nachgebessert nach dem Verifier (Iteration 1, vom Conductor):** Ein Satz der README zu Targets prüfen nannte das Sheet einer anderen Kategorie nicht, und der Test zur Verschiebung begründete seinen Fall falsch. Dazu ein Fund am Bild: Standen beide Zeilen da, rollte das Sheet nur bis zur eigenen, der Hauptknopf lag 56 px unter dem Rand. Jetzt zählt der Knopf (`RevealedLine`), Browser-Test `[scroll]` in `budget-money-tab.test.mjs`, vorher rot.

**Screenreader:** Die Leiste trägt `aria-live="polite"` und bei einer Ablehnung dazu `role="alert"`. Das offene Sheet macht sie weder `inert` noch `aria-hidden`. Die eigene Zeile im Sheet (`sheetLine`) trägt dieselben Rollen, zwei davon hätten doppelt angesagt. Die Zeile zur anderen Kategorie trägt deshalb keine, im gerenderten DOM geprüft. Angesagt wird nur die Leiste: „Nicht zugewiesen“, „Essen: <Grund>“. Mit einem echten Screenreader habe ich es nicht gehört. Beim Schließen ändert sich an der Leiste nichts.

**Selbst entschieden** (für die Prüfliste)
- Steht im Sheet schon eine Zeile der gezeigten Kategorie, etwa ein grünes „Rückgängig“, bleibt sie, und die Meldung zur anderen Kategorie steht darüber. Ersetzte sie die eigene Zeile, wäre das Angebot still weg, und am PC verschwände es, obwohl dort nichts Neues im Panel steht. Bliebe sie weg, sähe Roman die Ablehnung wieder erst nach dem Schließen. Die nächste Aktion beendet beide.
- Eine zweite Ablehnung zu einer dritten Kategorie ersetzt die erste, wie in der Leiste.
- Auch die verworfene ungültige Eingabe („Zugewiesen nicht gespeichert · Essen: keine gültige Rechnung“, gelb) steht beim Wechsel der Kategorie jetzt im neuen Sheet. Sie ist eine Warnung nach derselben Regel.

**README:** `check:readme-delta` für budgeting mit `--hand` endet mit Exit 0, keine Einträge zum Nachlesen. design-system (Code in `Feedback.fs`): Die README nennt `Feedback.sheetLine` für Platz 2, das bleibt richtig, kein Delta. Zwei Handänderungen (`/Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-v7e3k.hand-budgeting.md`), die erste, weil der Anker „Rückgängig“ mehrfach vorkommt, die zweite aus der Nachbesserung (Targets prüfen):

- ALT: sonst mit ihrem Namen in der Leiste (`previewPauseAwayText`),
  NEU: sonst mit ihrem Namen in der Leiste und am Handy dazu im offenen Sheet einer anderen Kategorie (`previewPauseAwayText`, budgeting-v7e3k),
- ALT: auf der Budget-Seite bei offenem Sheet dieser Kategorie in dessen Zeile ohne Namen; ein festgehaltenes Target
  NEU: auf der Budget-Seite bei offenem Sheet dieser Kategorie in dessen Zeile ohne Namen, bei offenem Sheet einer anderen Kategorie am Handy zusätzlich in diesem mit Namen (budgeting-v7e3k); ein festgehaltenes Target

**Kann-Sammlung (design-system):** Der Toast am PC (`Toast.single`) trägt weder `role` noch `aria-live`, ein Screenreader sagt dort keine Meldung an. Das war schon vorher so.
