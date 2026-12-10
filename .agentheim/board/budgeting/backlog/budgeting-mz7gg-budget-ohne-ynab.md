---
id: budgeting-mz7gg
title: "Budget ohne YNAB: Seite und Übersicht lesen aus der Kette, Befehle ohne YNAB-Ziel nur in BB (Etappe 4 Punkt 1 Stufe 2)"
status: backlog
type: feature
context: budgeting
created: 2026-12-10
completed:
depends_on: []
blocks: [ynab-sync-t62zr]
tags: [etappe-4, ohne-ynab, kette, anker]
related_adrs: [0106, 0107, 0112]
related_research: []
prior_art: [budgeting-q2h9k, budgeting-j5v7a, budgeting-f9m2x]
---

## Why
Etappe 4 Punkt 1 Stufe 2. Startseite und Budget-Seite lesen jeden Monat aus YNAB (`budgetApiWith`, Api.fs um 1816,
`withYnabPortText`); ohne Token zeigen beide „Kein YNAB-Token eingerichtet (Settings)“. Jeder Budget-Befehl liest
zuerst den Monat aus YNAB (Budgeting/CommandHandlers.fs um 400, 426, 499, 576, 656, 1483). Ein neuer Monat beginnt
mit einer Übernahme aus YNAB. Ohne diese Task kann der Schalter `ynab-sync-t62zr` nicht umgelegt werden.

Roman (2026-12-10, Verfeinerung Punkt 7): umschalten auf „ohne YNAB“, sobald alles gebaut ist, ohne Rückweg; Lesen
und Befehle als eine Task (kein Zwischenstand, in dem die Seite aus der Kette liest und die Befehle noch YNAB brauchen).

## What
- Lesen: Budget-Seite und Übersicht nehmen Vortrag und Zu verteilen aus der **Kette ab dem Anker**
  (`QueryHandlers.loadRunningChain`, `Domain.runningChain`), mit den Bezugssummen des Ankers. Namen, Gruppen und
  Reihenfolge aus der Kategorienliste (budgeting-c4t7k), interne Kategorien an der Art (ADR 0111 Punkt 3 und 5).
- Ein neuer Monat entsteht ohne Übernahme aus YNAB.
- Solange ein YNAB-Ziel aktiv ist, bleibt YNAB Vergleich: Hinweise „Vortrag BB: x, YNAB: y“ bleiben.
- Befehle (Zuweisen, Verschieben, Targets anwenden, Pause, Target ändern): ohne YNAB-Ziel (`YnabTarget.readWith`)
  kein Lesen aus YNAB, kein Echo, nur BB; keine Markierung „nicht in YNAB“ am Target. Mit Ziel unverändert, nach
  ADR 0112 (neue Fähigkeit nur ohne Ziel).
- Lesezeit der Seite messen (Kette über alle Monate seit dem Anker).

## Acceptance criteria
- [ ] To be defined during refinement.

## Notes
Befund Produktion 2026-12-10 abends (Conductor, `getBudgetMonth` und `getLedgerEntriesPage` lesend über die Seite):
- Dezember: Vortrag und Aktivität stimmen in jeder Kategorie zwischen Kette, Kassenbuch und YNAB-Stand auf den Cent.
  Oktober und November haben keine BB-Werte (Ankermonat und davor). Januar ist nicht vergleichbar, der YNAB-Stand
  dort ist vom 04.12.
- Einzige Abweichung: Zu verteilen Dezember, YNAB 225,65 €, BB 219,70 €, Differenz 5,95 €. Ursache ist genau eine
  unkategorisierte Buchung (PayPal, 09.12., −5,95 €); keine Kategorie ist überzogen. YNAB lässt das Minus im
  laufenden Monat in Unkategorisiert stehen und zieht es erst im Folgemonat von Zu verteilen ab (Bericht
  `research/ynab-unkategorisiert-am-monatsende-2026-12-04.md`). BBs Lesart `toBeBudgetedAsReported`
  (min(C(M), max(0, C(L)))) nimmt es über das Kettenende L schon im laufenden Monat mit.
- Beim Verfeinern entscheiden: Zeigt BB nach dem Umstellen den Wert mit dem Minus schon im laufenden Monat (ehrlicher,
  weicht von YNAB ab) oder wie YNAB erst ab dem Folgemonat? Im zweiten Fall ist die Lesart für ein Minus in
  Unkategorisiert (und vermutlich jede Überziehung) im laufenden Monat zu korrigieren, mit Regressionstest. Ob das Lesen aus der
Kette auch mit aktivem Ziel gilt oder erst ohne Ziel, entscheidet die Verfeinerung.
Bestandsaufnahme der YNAB-Stellen: Verfeinerung Punkt 7 am 2026-12-10 (Protokoll).
Wahrscheinlich ADR 0107 als Nachtrag (Stufe 2).
