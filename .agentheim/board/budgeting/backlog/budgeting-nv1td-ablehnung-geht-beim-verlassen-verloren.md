---
id: budgeting-nv1td
title: "Lehnt BB eine Zuweisung ab, nachdem Roman die Budget-Seite oder die Kategorie gewechselt hat, erfährt er es nicht"
status: backlog
type: bug
context: budgeting
created: 2026-12-23
completed:
depends_on: []
blocks: []
tags: [budget, rueckmeldung, client]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Roman tippt am PC ein neues Zugewiesen ins Panel und klickt auf „Kassenbuch“. `PageLeft` speichert und sendet. Lehnt der Server ab oder bricht der Aufruf ab, steht „Nicht zugewiesen: …“ im Panel einer Seite, die er nicht sieht. Kommt er zurück, ist die Zeile weg und der alte Betrag steht da. Pause, Verschieben (bei Abbruch) und „übernehmen“ auf Targets prüfen verhalten sich gleich.
Wechselt er nur die Kategorie, steht die Ablehnung im Panel der neuen Kategorie, ohne Namen.

## What
Das Modell weiß, ob die Budget-Seite steht. Ist sie verlassen, geht jede Ablehnung und jeder unklare Ausgang als Meldung in den Meldungsplatz (am Handy die Leiste, am PC der Toast). Eine Meldung zu einer nicht gezeigten Kategorie nennt deren Namen.
Fundstellen: `Budget/State.fs` (`PageLeft`, `sheetOpen`, `routeSheetLine`), `Inspector.fs` (`enterPage`), `TargetCheck.fs` (`targetAnswerFeedback`). Der Sonderfall `RejectedAway` soll dabei entfallen.

## Acceptance criteria
- [ ] GIVEN eine Zuweisung läuft und Roman verlässt die Seite WHEN der Server ablehnt THEN sieht er auf der neuen Seite eine Meldung mit Kategorie und Grund.
- [ ] Dasselbe bei Abbruch des Aufrufs, bei Pause, Verschieben und „übernehmen“ auf Targets prüfen.
- [ ] GIVEN er hat nur die Kategorie gewechselt THEN steht die Ablehnung nicht als Zeile der neuen Kategorie da, und sie nennt die richtige.
- [ ] Bleibt er auf der Kategorie, ändert sich nichts.
- [ ] Je Fall ein Regressionstest über `update`, vor dem Fix rot. `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
Aus der Backlog-Triage vom 2026-12-23. Am Code gelesen, nicht im Browser nachgestellt. Vor infrastructure-wk8wp (deutsche Fehlertexte) bauen, beide ändern `Budget/State.fs`.
