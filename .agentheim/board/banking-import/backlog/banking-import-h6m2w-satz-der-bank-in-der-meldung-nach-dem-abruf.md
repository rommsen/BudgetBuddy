---
id: banking-import-h6m2w
title: "Abruf bei geschlossenem Sheet: die Meldung nennt den Satz der Bank mit dem Problem"
status: backlog
type: feature
context: banking-import
created: 2026-12-09
completed:
depends_on: []
blocks: []
tags: [handy, pc, abrufen, rueckmeldung, ing, comdirect]
related_adrs: []
related_research: []
prior_art: [banking-import-kxjj1, banking-import-t7adz, banking-import-ns4re]
---

## Why
Roman hat am 09.12. in der Prüfliste (Punkt `f02-toast-problem`) „ja“ gesagt: Hat eine Bank beim Abruf ein Problem und
das Sheet „Abrufen“ ist zu, soll die Meldung auch den Satz der Bank nennen. Heute steht am Handy in der Leiste oben rot
„ING nicht abgerufen“, darunter die Zahl des Abrufs und „Ansehen“; am PC der Toast „ING nicht abgerufen · 2 neue
Buchungen“. Den Satz („ING: <Satz>“) sieht man nur im Sheet (`Components/Fetch/State.fs`, `resultMessage`; Kommentar
dort: „nie der lange Satz“, Skizze `SheetProblem` aus banking-import-kxjj1).

## What
Die Meldung nach einem Abruf mit Problem einer Bank trägt den festen Satz dieser Bank, am Handy in der Leiste und am
PC im Toast. „Ansehen“ bleibt.

## Acceptance criteria
- [ ] Noch zu verfeinern.

## Notes
- Romans Antwort weicht von der Skizze `SheetProblem` ab (dort kurz, ohne Satz). Beim Verfeinern klären und als
  Abweichung in der Task festhalten: Wo steht der Satz am Handy (zweite Zeile statt der Zahl, oder beides)? Wie lang
  darf er bei 412 px werden (die Leiste kürzt die zweite Zeile mit „…“)? Was steht bei zwei Banken mit Problem?
- Die Frage in der Prüfliste nannte das als Übergang bis banking-import-kxjj1; kxjj1 ist gebaut, die Antwort gilt
  trotzdem für den heutigen Stand.
- Quelle: Prüfliste `f02-toast-problem`, banking-import-t7adz.
