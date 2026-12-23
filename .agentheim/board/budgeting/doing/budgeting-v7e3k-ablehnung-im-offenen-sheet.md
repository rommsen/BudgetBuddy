---
id: budgeting-v7e3k
title: "Am Handy steht die Ablehnung zu einer anderen Kategorie auch im offenen Sheet, mit deren Namen"
status: doing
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
