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
Ursache: `PageLeft` lässt die Auswahl stehen, `sheetOpen` bleibt wahr, und `routeSheetLine` legt die Zeile in ein Panel, das niemand sieht. `enterPage` setzt die Auswahl danach zurück.

Das Modell weiß, ob die Budget-Seite steht (gesetzt beim Betreten, gelöscht in `PageLeft`, auch wenn der Inspektor beschäftigt ist). Ist sie verlassen, geht jede Ablehnung und jeder unklare Ausgang als Meldung in den Meldungsplatz (am Handy die Leiste, am PC der Toast). Eine Meldung zu einer nicht gezeigten Kategorie nennt deren Namen.
Fundstellen: `Budget/State.fs` (`PageLeft`, `sheetOpen`, `routeSheetLine`), `Inspector.fs` (`enterPage`), `TargetCheck.fs` (`targetAnswerFeedback`). Auf Targets prüfen steht die Antwort als `InCheckRow` in der Zeile. Bei verlassener Seite geht sie stattdessen in den Meldungsplatz (`checkNoteMovedText` nennt schon den Namen).

Der Sonderfall `RejectedAway` entfällt. Folge für „Geld verschieben“: Die Absage kommt sofort als Meldung statt erst beim Wiederkommen. Beim Wiederkommen beginnt die Seite wie sonst, der Tab wird nicht mehr festgehalten.

Damit eine Meldung die richtige Kategorie nennt, trägt jede Antwort ihre Kategorie, nicht die gerade gewählte. Pause und Target tun das schon (`categoryId` in der Nachricht), bei Zuweisen und Verschieben kommt sie aus dem laufenden Auftrag. Der Name steht auch bei „Nicht pausiert“ und „Target nicht gespeichert“, wenn die Kategorie nicht gezeigt wird.

## Acceptance criteria
- [ ] GIVEN eine Zuweisung läuft und Roman verlässt die Seite WHEN der Server ablehnt THEN sieht er auf der neuen Seite eine Meldung mit Kategorie und Grund.
- [ ] Dasselbe bei Abbruch des Aufrufs, bei Pause, Verschieben und „übernehmen“ auf Targets prüfen.
- [ ] GIVEN er hat nur die Kategorie gewechselt THEN steht die Ablehnung nicht als Zeile der neuen Kategorie da, und sie nennt die richtige.
- [ ] Verlässt er die Seite, während eine Antwort Erfolg meldet, kommt keine neue Meldung dazu.
- [ ] Verlässt und betritt er die Seite, bevor die Antwort da ist, gilt die Regel zum Zeitpunkt der Antwort: Steht das Panel dieser Kategorie, dann Zeile, sonst Meldung mit Namen.
- [ ] `RejectedAway` kommt in `src` nicht mehr vor.
- [ ] Bleibt er auf der Kategorie, ändert sich nichts.
- [ ] Je Fall ein Regressionstest über `update`, vor dem Fix rot. `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
Verfeinert am 2026-12-23, Fundstellen am Code geprüft. Aus der Backlog-Triage vom selben Tag, nicht im Browser nachgestellt. Farbe der Meldung bleibt, wie sie heute ist, gelb für den unklaren Ausgang kommt mit infrastructure-wk8wp. Vor infrastructure-wk8wp (deutsche Fehlertexte) bauen, beide ändern `Budget/State.fs`.
