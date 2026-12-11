---
id: budgeting-h4r7n
title: "Historie ohne YNAB-Ziel: Bewegungen ohne Ergebnis nicht als „noch offen“ zeigen"
status: backlog
type: bug
context: budgeting
created: 2026-12-11
completed:
depends_on: [budgeting-mz7gg]
blocks: [ynab-sync-t62zr]
tags: [etappe-4, ohne-ynab]
related_adrs: [0107, 0112]
related_research: []
prior_art: [budgeting-mz7gg, budgeting-dyn8g, budgeting-h7q4v]
---

## Why
Seit budgeting-mz7gg schreiben die Budget-Befehle ohne YNAB-Ziel nur ihre Entscheidung in BB, ohne Ergebnis-Ereignis
(`AssignmentWrittenBackToYnab`). Der Bericht nach dem Befehl zählt eine solche Zeile ohne Ziel als `Written`, der Tab
Historie und die Allgemeine Historie lesen aber `HistoryMovement.Latest = None` und zeigen „noch offen“
(`Shared.Budgeting.historyStatus`, `Inspector.historyStatusText`). Nach dem Schalter ynab-sync-t62zr stünde jede neue
Bewegung dauerhaft als „noch offen“ da, im Alltag sichtbar.

## What
- Ohne YNAB-Ziel zeigt die Historie eine Bewegung ohne Ergebnis nicht als „noch offen“ (etwa wie „geschrieben“ oder
  ganz ohne Status), mit YNAB-Ziel bleibt alles wie heute.
- Entscheidung, wo das Ziel in die Lesesicht kommt (Endpoint `getCategoryHistory`/`getBudgetHistory` mit
  `YnabTarget.readWith`, analog „wartet auf YNAB“ im Kassenbuch nach ADR 0112 Punkt 4).

## Acceptance criteria
- [ ] GIVEN kein YNAB-Ziel WHEN eine Zuweisung ohne Ergebnis-Ereignis in der Historie steht THEN zeigt sie keinen
      Status „noch offen“. Handler-Test auf eigener Datenbank.
- [ ] GIVEN ein YNAB-Ziel WHEN eine Zeile ohne Ergebnis steht THEN bleibt „noch offen“ (bestehende Tests grün).
## Notes (Review-Lauf 2026-12-11)
review-backend zu budgeting-mz7gg: `unsentOutcome` gilt für jeden gespeicherten Bericht, auch für eine Entscheidung,
die noch unter YNAB-Ziel festgehalten und nie gesendet wurde; sie steht nach dem Umschalten als `Written` im Bericht.
Eine alte Zeile `Failed` bleibt dagegen für immer `Failed`, „Erneut senden“ (`retryFailedIn` mit `OnlyInBb`) ändert
daran nichts. Beim Verfeinern mitbedenken.
