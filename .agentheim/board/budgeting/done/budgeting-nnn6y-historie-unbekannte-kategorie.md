---
id: budgeting-nnn6y
title: "Budget-Historie nennt in BB angelegte Targets „unbekannte Kategorie“"
status: done
type: bug
context: budgeting
created: 2026-12-23
completed:
depends_on: []
blocks: []
tags: [budget, historie, server]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Legt Roman ein Target für eine Kategorie an, die nie ein Target aus YNAB hatte (jede neue Kategorie), steht in der Historie „Target angelegt, 50,00 € monatlich, unbekannte Kategorie“. Bei übernommenen Targets steht nach dem Umbenennen der Kategorie weiter der alte Name.

## What
Die Historie nimmt den Namen aus BBs Kategorienliste. `categoryNameIn` (`src/Server/Budgeting/Persistence.fs`) liest ihn heute nur aus `TargetTakenOverFromYnab` und `YnabGoalChangedFromBb`, den Ersatztext setzt `generalHistoryRows` (`src/Shared/Budgeting.fs`).

## Acceptance criteria
- [ ] GIVEN ein `TargetSet` ohne Übernahme THEN nennt die Historie die Kategorie beim Namen. Regressionstest, vor dem Fix rot.
- [ ] GIVEN eine umbenannte Kategorie THEN steht der heutige Name da, wie bei den übrigen Zeilen der Historie.
- [ ] „unbekannte Kategorie“ bleibt nur für eine Id, die in der Liste fehlt.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
Aus der Backlog-Triage vom 2026-12-23. Am Code gelesen, nicht im Browser nachgestellt.

## Outcome

Target-Änderungen der Historie nehmen den Namen aus BBs Kategorienliste, zu sehen in der allgemeinen Historie (der Tab Historie bekommt ihn auch, zeigt aber keinen Kategorienamen): `CategoryList.loadCategoryNamesOn` liest ihn, `targetChangesIn` in `src/Server/Budgeting/Persistence.fs` setzt ihn. Das gilt für in BB angelegte Targets, für übernommene und für den Altbestand.

- Kriterium 1: Test „Ein in BB angelegtes Target ohne Übernahme nennt die Kategorie beim Namen“, vor dem Fix rot („unbekannte Kategorie“ statt „Haustier“).
- Kriterium 2: Test „Nach dem Umbenennen steht an übernommenem Target und Altbestand der heutige Name“, vor dem Fix rot („Reise“ statt „Urlaub“).
- Kriterium 3: Test „Fehlt die Id in der Liste, steht der gespeicherte Name, ohne ihn „unbekannte Kategorie““. Er war schon vor dem Fix grün und hält das Verhalten fest.
- Kriterium 4: `VERIFY: PASS`, Protokoll `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-nnn6y.gate.log`. Browser-Tests ohne `[fable]` liefen nicht, weil der Diff keine Client-Pfade berührt.

Die Tests stehen in `src/Tests/BudgetGeneralHistoryTests.fs` (`targetNameTests`), je auf einer eigenen In-Memory-Datenbank. `BudgetEventsFixture.isolatedDb` legt dafür die Kategorienliste an.

Abweichungen von der Annahme der Task:
- Bewegungen und Pausen zeigen den Namen aus dem Ereignis, nicht den heutigen. Sie sind unverändert. Nach einem Umbenennen stehen in der Historie also Target-Zeilen mit neuem und ältere Bewegungen und Pausen mit altem Namen.
- Fehlt die Id in der Liste, aber das Ereignis trägt einen Namen, steht der gespeicherte Name statt „unbekannte Kategorie“ (wie `liveCategoryName` im Kassenbuch).

Ist die Kategorienliste nicht lesbar, meldet die Historie „Target-Änderungen nicht lesbar“, wie bei jedem anderen Lesefehler dieser Quelle. Im Browser nicht nachgestellt.

Kann-Sammlung: Bewegungen und Pausen der Budget-Historie zeigen nach dem Umbenennen einer Kategorie den alten Namen.
