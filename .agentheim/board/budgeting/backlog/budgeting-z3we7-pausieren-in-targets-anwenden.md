---
id: budgeting-z3we7
title: "Pausieren in Targets anwenden: jede Zeile der Vorschau kann ihr Target für den Monat pausieren, die Zeile verschwindet danach"
status: backlog
type: feature
context: budgeting
created: 2026-12-01
completed:
depends_on: [design-system-001]
blocks: []
tags: [targets, pause, vorschau]
related_adrs: [0073, 0079]
related_research: []
prior_art: [budgeting-h2zfn, budgeting-m3x7f, budgeting-k7wmd]
---

## Why
In der Vorschau von Targets anwenden sieht Roman Kategorien, deren Target er diesen Monat nicht erfüllen
will. Abwählen lässt die Zeile nur diesmal aus, danach steht der Fehlbetrag weiter als gelbes „fehlt“ da.
Zum Pausieren muss er heute die Vorschau schließen, die Kategorie öffnen, pausieren und Targets anwenden
neu öffnen. Er will es dort entscheiden, wo er den Fehlbetrag sieht.

## What
- Jede Zeile der Vorschau bekommt eine Aktion „Pausieren“. Sie pausiert das Target der Kategorie für den
  gelesenen Monat mit dem bestehenden Befehl (`TargetPaused`, ADR 0079), sofort, nicht erst beim Anwenden.
- Danach verschwindet die Zeile, weil die Vorschau pausierte Kategorien nicht zeigt. Summe und „Zu
  verteilen danach“ folgen. Die Abwahl der übrigen Zeilen bleibt.
- Die Kategorie zählt danach wie jede pausierte: kein Fehlbetrag in Fehlt und Frei.

## Acceptance criteria
- [ ] Pausieren aus der Vorschau schreibt dasselbe Ereignis wie Pausieren im Inspektor (Test auf der
      Handler-Ebene).
- [ ] Nach dem Pausieren fehlt die Zeile in der Vorschau, Summe und „Zu verteilen danach“ sind ohne sie
      gerechnet, die Abwahl anderer Zeilen bleibt (Client-`update` unter .NET).
- [ ] Anwenden nach einem Pausieren lehnt nicht mit „Stand hat sich geändert“ ab (die pausierte Kategorie
      ist keine gewählte Zeile mehr).
- [ ] Schlägt das Pausieren fehl, bleibt die Zeile stehen und der Fehler steht an der Zeile, nicht als Toast
      (`.claude/rules/task-ui-vorgaben.md`).
- [ ] Die Aktion ist am Handy (412 px) mit 48 px Trefferfläche erreichbar, ohne seitliches Scrollen
      (Zustand im Layout-Sweep).
- [ ] Seite neben der Skizze verglichen, Abweichungen nur die genannten.

## Notes
- Offen bis zur Freigabe: Skizze der Vorschau-Zeile mit Pause-Aktion (claude.ai-Artifact, Vorlage
  budgeting-m3x7f). Form der Aktion (Text, Symbol, Menü) aus dem Styleguide; gibt es keinen passenden
  DS-Baustein, wird es eine neue DS-Variante.
- Rückgängig: Eine Pause lässt sich heute im Inspektor aufheben (`TargetPauseLifted`). Ob die Vorschau
  dafür eine eigene Rückgängig-Zeile braucht, entscheidet die Skizze.
- Nur im laufenden und in künftigen Monaten; in vergangenen gibt es Targets anwenden ohnehin nicht
  (Monatsart, ADR 0074).
- Abgrenzung: Pausieren in vergangenen Monaten bleibt gesperrt. Roman hat das am 2026-12-01 für unnötig
  erklärt, weil budgeting-pb4wf den Fall Beate im November auf „fehlt 60 €“ zurückführt.
