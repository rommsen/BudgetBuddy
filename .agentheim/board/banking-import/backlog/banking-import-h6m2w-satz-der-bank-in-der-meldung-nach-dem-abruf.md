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
tags: [abrufen, rueckmeldung, ing, comdirect]
related_adrs: []
related_research: []
prior_art: [banking-import-kxjj1, banking-import-t7adz]
---

## Why
Roman hat am 2026-12-09 in der Prüfliste (Punkt `f02-toast-problem`) „ja“ gesagt: Hat eine Bank beim Abruf ein Problem und das Sheet „Abrufen“ ist zu, soll die Meldung auch deren Satz nennen. Heute steht dort „ING nicht abgerufen“ und die Zahl neuer Buchungen, der Satz nur im Sheet (`resultMessage` in `Components/Fetch/State.fs`).

## What
Unter „ING nicht abgerufen“ steht der Satz der Bank, die Zahl davor nur, wenn es neue Buchungen gab. Er bricht auf höchstens drei Zeilen um (`DetailWraps` gibt es schon), „Ansehen“ bleibt.

## Acceptance criteria
- [ ] GIVEN eine Bank mit Problem, eine ohne, Sheet zu THEN nennt die Meldung am Handy (412 px) und am PC den Satz der Bank.
- [ ] GIVEN neue Buchungen der anderen Bank THEN steht die Zahl davor.
- [ ] GIVEN ein Sperrsatz der ING (200 bis 300 Zeichen) THEN ist er nach drei Zeilen gekürzt, „Ansehen“ zeigt ihn ganz.
- [ ] Der automatische Abruf meldet weiter nichts.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`, Sweeps einmal am Endstand.

## Notes
Abweichung von der Skizze `SheetProblem` (banking-import-kxjj1), Entscheidung Roman. „Zwei Banken mit Problem“ kommt in der Meldung nicht vor: Scheitern alle, springt das Sheet mit dem vollen Satz auf.
