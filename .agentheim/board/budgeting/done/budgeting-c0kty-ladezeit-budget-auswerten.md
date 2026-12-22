---
id: budgeting-c0kty
title: Ladezeit des Budgets auswerten und entscheiden, was sie senkt (Monat im Client aufheben, eine Anfrage, Readmodel)
status: done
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
- [x] Je Anfrage (`getBudgetMonth`, `getTargetCheck`, `getBudgetFrame`) Median und Maximum von `gesamt_ms` und
      der Schritte, mit Zahl der Zeilen und Zeitraum, im Outcome.
- [x] Der Schritt mit dem größten Anteil ist benannt, und ob er mit Buchungen, Monaten oder Ereignissen wächst
      (Beleg: Verlauf über die Tage).
- [x] Gestrichen (Roman, 2026-12-22: „client egal“): Browserzeit gegen Serverzeit.
- [x] Jeder Kandidat aus „What“ Punkt 4 hat ein Urteil (bauen, später, nicht) mit Begründung aus den Zahlen.
- [x] Je Kandidat „bauen“ eine Folge-Task im Backlog mit Why, What und prüfbaren Kriterien (Zielwert in ms
      aus den gemessenen Zahlen).
- [x] Ist `rest_ms` der größte Posten, ist eine Folge-Task zum Nachmessen angelegt, statt zu raten.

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

## Outcome
Ausgewertet am 2026-12-22 aus 258 Zeilen der neun gesicherten Logs (15. bis 22.12., Zeilen mit Fehler eingeschlossen).

| Anfrage | Zeilen | Median ms | Maximum ms |
|---|---|---|---|
| `getBudgetMonth` | 166 | 864 | 3693 |
| `getTargetCheck` | 50 | 1327 | 2754 |
| `getBudgetFrame` | 42 | 4 | 88 |

Schritte, Median / Maximum in ms (`ereignisse_*` und `kb_*` liegen in `summen` und `monate`):

| Schritt | `getBudgetMonth` | `getTargetCheck` |
|---|---|---|
| `anker` | 7 / 115 | 6 / 74 |
| `summen` | 631 / 2533 | 816 / 2042 |
| `ereignisse_bis_anker` | 69 / 763 | 61 / 180 |
| `monate` | 116 / 414 | 174 / 523 |
| `ereignisse_monate` | 4 / 31 | 5 / 14 |
| `kb_kategorien` | 1 / 37 | 1 / 74 |
| `kb_erste_buchung` | 0 / 29 | 0 / 3 |
| `kb_aktivitaet` | 561 / 1919 | 778 / 2040 |
| `kb_nicht_in_ynab` | 6 / 33 | 9 / 32 |
| `kb_unkategorisiert` | 37 / 134 | 48 / 122 |
| `kb_salden` | 50 / 278 | 73 / 145 |
| `rest` | 87 / 769 | 238 / 826 |

**Größter Schritt:** `kb_aktivitaet`, rund zwei Drittel der Zeit. Über die acht Tage ist kein Wachstum zu sehen (Median
je Log zwischen 730 und 1793 ms ohne Richtung). Nach dem Code wächst er mit Buchungen mal Kategorien:
`getMonthlyActivityByCategory` geht je Kategorie durch alle Buchungen der Historie.

**Benchmark** (Kopie der Entwicklungsdatenbank, 13.443 Buchungen, 167 Kategorien, 96 Monate, Debug-Build, Rechner unter
Last, Median aus 15): gesamt 498 ms, Laden 181 ms, Rechnen je Kategorie 383 ms, derselbe Wert in einem Durchgang 4 ms.
Alle 4178 Werte gleich.

**Urteil je Kandidat:**
- Billige Abhilfe: **bauen**, als ledger-agmkp (Monatsaktivität in einem Durchgang). `EntriesNotInYnab` ist nicht der Hebel (6 ms).
  Die zweite Kette bei Targets prüfen gewinnt durch dieselbe Änderung.
- Monat im Client aufheben: **später**, erst nach der Messung mit ledger-agmkp neu ansehen.
- Rahmen und Monat in einer Anfrage: **nicht**, der Rahmen braucht im Median 4 ms.
- Readmodel für die Summen bis zum Anker: **später**, nur wenn das Laden der Buchungen danach noch stört.
