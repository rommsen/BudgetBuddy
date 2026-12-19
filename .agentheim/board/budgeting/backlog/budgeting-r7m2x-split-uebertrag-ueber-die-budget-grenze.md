---
id: budgeting-r7m2x
title: "Übertrags-Zeile eines Splits über die Budget-Grenze wirkt im Budget"
status: backlog
type: feature
context: budgeting
created: 2026-12-19
completed:
depends_on: [budgeting-wbvzn]
blocks: []
tags: [budget, uebertrag, budget-achse, split, backend]
related_adrs: [0117]
related_research: []
prior_art: [budgeting-wbvzn]
---

## Why
budgeting-wbvzn lässt nur einen Übertrag der ganzen Buchung über die Budget-Grenze im Budget wirken. Eine Split-Zeile `ToTransfer` auf ein Konto außerhalb des Budgets bleibt neutral. Sobald es ein Konto außerhalb gibt (ledger-zjh7n), verlässt dort Geld das Budget, ohne dass Aktivität, Unkategorisiertes oder Zu verteilen es zeigen. Dann geht die Kontrollsumme der Budget-Konten nicht mehr auf.

## What
Eine `ToTransfer`-Zeile auf ein Konto außerhalb wirkt wie ein ganzer Übertrag: ein Abgang ist eine Ausgabe, ein Zugang ein Zufluss nach Zu verteilen. Offen ist, welche Kategorie ein Abgang trägt, weil eine Übertrags-Zeile heute keine eigene Kategorie hat (Modellierung: Kategorie an der Split-Zeile oder „ohne Kategorie“).

## Acceptance criteria
- [ ] Entscheidung zur Kategorie einer Übertrags-Zeile über die Grenze (mit Roman).
- [ ] Reine Domänentests für Abgang und Zugang als Split-Zeile.
- [ ] Die Kontrollsumme der Budget-Konten geht im Beispiel mit einer solchen Zeile auf.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Gefunden in budgeting-wbvzn (`Ledger.Domain.boundaryCrossing` gibt bei Splits `WithinBudget`). Keine echten Bestände oder Beträge in Code, Tests oder Doku.
