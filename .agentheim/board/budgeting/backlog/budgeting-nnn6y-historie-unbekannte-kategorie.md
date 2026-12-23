---
id: budgeting-nnn6y
title: "Budget-Historie nennt in BB angelegte Targets „unbekannte Kategorie“"
status: backlog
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
