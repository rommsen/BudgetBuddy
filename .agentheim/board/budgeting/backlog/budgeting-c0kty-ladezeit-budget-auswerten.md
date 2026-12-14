---
id: budgeting-c0kty
title: Ladezeit des Budgets auswerten und entscheiden, was sie senkt (Monat im Client aufheben, eine Anfrage, Readmodel)
status: backlog
type: spike
context: budgeting
created: 2026-12-14
completed:
depends_on: [budgeting-j0n8b]
blocks: []
tags: [budget, ladezeit, readmodel, ohne-ynab]
related_adrs: [0083, 0107]
related_research: []
prior_art: [budgeting-vksa6, budgeting-mz7gg, budgeting-q2h9k]
---

## Why
Roman am 14.12.2026: Das Budget brauche gefühlt immer länger zum Laden; YNAB lade beim Start lange, sei danach
aber sofort da, in BB müsse das Budget jedes Mal neu geladen werden. Er fragt, ob Readmodels Sinn ergeben.
budgeting-j0n8b schreibt je Anfrage `getBudgetMonth`, `getTargetCheck` und `getBudgetFrame` eine Zeile
`Budget-Ladezeit:` mit Zeit je Schritt und Anzahlen ins Server-Log der Produktion. Diese Task liest die Zahlen
nach einigen Tagen Alltag und entscheidet.

## What
Erst lesen, dann entscheiden. Ergebnis ist eine Empfehlung mit Zahlen und die Folge-Tasks dazu.

1. Zahlen holen: `ssh docker-host "docker logs budgetbuddy-app 2>&1 | grep 'Budget-Ladezeit:'"`, dazu die vor
   jedem Deploy der Messtage gesicherten Auszüge (das Container-Log überlebt keinen Deploy). Auszüge nur im
   Scratchpad, nie ins Repo.
2. Je Anfrage Median und Maximum von `gesamt_ms` und jedem Schritt, dazu der Verlauf über die Tage gegen
   `buchungen_nicht_in_ynab`, `kette_monate` und `ereignisse_*`: welcher Schritt wächst?
3. Die Zeit im Browser einmal von Hand am PC (DevTools, Netzwerk: Start bis Antwort `getBudgetMonth`, Kaltstart
   und Wiederkommen) gegen `gesamt_ms` legen: Wie viel davon ist Server, wie viel Netz und Client?
4. Die Kandidaten an den Zahlen bewerten, in dieser Reihenfolge:
   - billige Abhilfen aus den Beobachtungen in budgeting-j0n8b (Notes): doppelte Abfragen, `EntriesNotInYnab`
     ohne YNAB weglassen oder einschränken, eine statt zwei Ketten beim Betreten (`getTargetCheck`);
   - den zuletzt gezeigten Monat im Client aufheben, beim Start sofort zeigen und im Hintergrund neu lesen;
   - Rahmen und Monat in einer Anfrage holen;
   - ein Readmodel: der Stand je abgeschlossenem Monat als Startpunkt der Kette, nur wenn die Rechnung auf dem
     Server die Zeit frisst.

Stop-Loss: Ist mitten im Spike die Abhilfe schon bekannt und billig, wird sie festgehalten und der Spike
endet dort.

## Acceptance criteria
- [ ] Je Anfrage (`getBudgetMonth`, `getTargetCheck`, `getBudgetFrame`) Median und Maximum von `gesamt_ms` und
      der Schritte, mit Zahl der Zeilen und Zeitraum, im Outcome.
- [ ] Der Schritt mit dem größten Anteil ist benannt, und ob er mit Buchungen, Monaten oder Ereignissen wächst
      (Beleg: Verlauf über die Tage).
- [ ] Browserzeit gegen Serverzeit für Kaltstart und Wiederkommen, einmal von Hand gemessen, im Outcome.
- [ ] Jeder Kandidat aus „What“ Punkt 4 hat ein Urteil (bauen, später, nicht) mit Begründung aus den Zahlen.
- [ ] Je Kandidat „bauen“ eine Folge-Task im Backlog mit Why, What und prüfbaren Kriterien (Zielwert in ms
      aus den gemessenen Zahlen).
- [ ] Ist `rest_ms` der größte Posten, ist eine Folge-Task zum Nachmessen angelegt, statt zu raten.

## Notes
- Wartet auf Zahlen: erst nach dem Deploy von budgeting-j0n8b und rund einer Woche Alltag (Kaltstart am Handy
  und am PC) nach `todo`. Der Conductor sichert vor jedem Deploy der Messtage den Auszug des Logs in den
  Scratchpad.
- Geld ist Ereignis, alles andere Zustand (ADR 0083): ein Readmodel wäre abgeleiteter Zustand und muss sich
  aus den Ereignissen neu aufbauen lassen.
- Was im Client aufgehoben wird, enthält Beträge. Der Speicherort (etwa `localStorage`) ist beim Verfeinern
  der Folge-Task eine eigene Frage; BB läuft nur über Tailscale.
- Animationen kommen nach dem Messen: sie überdecken Wartezeit, kürzer wird sie davon nicht.
- `getBudgetMonth` ruft auch die Übersicht; ihre Zeilen sind von denen der Budget-Seite nicht zu unterscheiden.
- Zahlen im Outcome nur als Zeiten und Anzahlen, keine Beträge (öffentliches Repo).
