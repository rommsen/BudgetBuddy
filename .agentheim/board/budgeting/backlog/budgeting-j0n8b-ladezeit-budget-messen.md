---
id: budgeting-j0n8b
title: Ladezeit des Budgets messen und entscheiden, was sie senkt (Monat im Client aufheben, eine Anfrage, Readmodel)
status: backlog
type: spike
context: budgeting
created: 2026-12-14
completed:
depends_on: []
blocks: []
tags: [budget, ladezeit, readmodel, ohne-ynab]
related_adrs: [0083]
related_research: []
prior_art: [budgeting-vksa6, budgeting-mz7gg, budgeting-q2h9k]
---

## Why
Roman am 14.12.2026: Das Budget brauche gefühlt immer länger zum Laden. YNAB lade beim Start lange, sei
danach aber sofort da; in BB müsse das Budget jedes Mal neu geladen werden. Er fragt, ob Readmodels Sinn
ergeben.

Stand im Code am 14.12.2026:
- Innerhalb einer Sitzung bleibt der geladene Monat beim Wiederkommen stehen und wird still neu gelesen
  (budgeting-vksa6).
- Beim Kaltstart hebt der Client nichts auf. Er lädt erst den Rahmen (`getBudgetFrame`), dann den Monat
  (`getBudgetMonth`), also zwei Anfragen nacheinander (`PageEntered`, `FrameLoaded` mit `MonthFollows` in
  `src/Client/Components/Budget/State.fs`).
- Der Server rechnet bei jedem Lesen die Kette ab dem Anker neu (`loadRunningChain`,
  `budgetMonthWithoutYnab` in `src/Server/Budgeting/QueryHandlers.fs`): Ereignisse aller Monate seit dem
  Anker und die Summen aus dem Kassenbuch. Das wächst mit jedem Monat und ist seit dem 14.12.2026 (ohne
  YNAB) der einzige Weg.

Gemessen ist nichts. Die lokale Datenbank ist vom 8. November und läuft noch über den Weg mit YNAB.

## What
Erst messen, dann entscheiden. Ergebnis ist eine Empfehlung mit Zahlen und die Folge-Tasks dazu.

1. Zeit je Schritt für `getBudgetFrame` und `getBudgetMonth` in der Produktion (oder auf einer Kopie der
   Produktions-Datenbank, nur auf Romans Auftrag): Anker lesen, Summen, Ereignisse der Monate, Faltung,
   Aktivität aus dem Kassenbuch, Antwortgröße. Dazu die Zeit im Browser vom Start bis zur ersten Zeile.
2. Die Kandidaten an den Zahlen bewerten, in dieser Reihenfolge:
   - den zuletzt gezeigten Monat im Client aufheben, beim Start sofort zeigen und im Hintergrund neu lesen;
   - Rahmen und Monat in einer Anfrage holen;
   - ein Readmodel: der Stand je abgeschlossenem Monat als Startpunkt der Kette, nur wenn die Rechnung auf
     dem Server die Zeit frisst.

Stop-Loss: Ist mitten im Spike die Abhilfe schon bekannt und billig, wird sie festgehalten und der Spike
endet dort.

## Acceptance criteria
- [ ] Noch offen, beim Verfeinern: wo gemessen wird (Produktion über das Server-Log oder Kopie der
      Produktions-Datenbank) und ob eine dauerhafte Zeitmessung im Log bleibt.

## Notes
- Geld ist Ereignis, alles andere Zustand (ADR 0083): ein Readmodel wäre abgeleiteter Zustand und muss sich
  aus den Ereignissen neu aufbauen lassen.
- Was im Client aufgehoben wird, enthält Beträge. Der Speicherort (etwa `localStorage`) ist beim Verfeinern
  eine eigene Frage, BB läuft nur über Tailscale.
- Animationen kommen nach dem Messen: sie überdecken Wartezeit, kürzer wird sie davon nicht.
