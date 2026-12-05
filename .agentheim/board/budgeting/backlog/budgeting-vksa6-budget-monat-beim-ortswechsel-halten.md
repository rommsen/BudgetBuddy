---
id: budgeting-vksa6
title: "Budget-Seite hält den Monat beim Ortswechsel: Rückkehr aus Kassenbuch, Übersicht oder Einstellungen zeigt den geladenen Monat sofort und liest still nach"
status: backlog
type: feature
context: budgeting
created: 2026-11-20
completed:
depends_on: [budgeting-m5pqn, budgeting-ffjk9]
blocks: []
tags: [budget-seite, client, performance]
related_adrs: [0101]
related_research: []
prior_art: [budgeting-r7t3k, budgeting-ffjk9]
---

## Why
Teil 4 von 4 nach ADR 0101 (Ursprung budgeting-m5pqn, Roman 2026-11-20: „Die Seite muss instant da sein.“). Heute setzt
jedes normale Betreten (`FreshEntry`, `Inspector.enterPage`, `Month.beginLoad`) `Month = Loading`, auch wenn der Monat
schon im Model liegt. Dann steht eine Ladeanzeige da, selbst wenn der Server sofort antwortet.

## What
- Bei `FreshEntry` (`PageEntered` in `Components/Budget/State.fs`) bleibt ein geladener Monat stehen, wenn er der zu
  zeigende Monat ist (laufender Monat). Statt `beginLoad` nimmt das Betreten dann den Weg des stillen Nachlesens
  (`rereadMonth`, `QuietReread`), wie heute schon bei `KeptPage`. Nach der Antwort startet das Nachziehen aus YNAB wie
  nach jedem Lesen (`startYnabSync`, `syncBudgetMonth`, seit budgeting-ffjk9).
- Der Rahmen (`frameCmd`) und die Prüfung für die Leiste Monatserster (`rereadMonthStartCheck`) laufen beim Betreten
  wie heute.
- Der Rest von `enterPage` (Suche, Filter, Auswahl, Tab zurücksetzen) bleibt.
- Ein anderer Monat wird wie heute geladen (`Loading`).
- Ein Eintrag aus „Zu tun“ (`EntryAction`) wirkt wie heute erst nach einem frisch gelesenen Monat
  (`Freshness = MonthRead`), also nach der Antwort des stillen Nachlesens, nicht auf dem stehenden alten Stand.

## Acceptance criteria
- [ ] Client-`update` unter .NET: `PageEntered` mit geladenem laufendem Monat lässt `Month` auf `Success` mit
      unveränderten Gruppen und schickt ein stilles Nachlesen; mit geladenem anderem Monat (etwa Dezember gewählt,
      dann verlassen) wird der laufende Monat neu geladen (`Loading`).
- [ ] Client-`update`: Nach der Antwort des stillen Nachlesens beim Betreten startet das Nachziehen
      (`syncBudgetMonth`) für den gelesenen Monat, genau einmal.
- [ ] Client-`update`: Ein Eintrag aus „Zu tun“ (etwa `BalanceFromOverview`) bei geladenem laufendem Monat öffnet erst
      nach der Antwort des stillen Nachlesens, nicht vorher; scheitert das Nachlesen, verfällt er wie heute.
- [ ] Client-`update`: Aufzählung aller Reihenfolgen von `PageEntered`, `PageLeft`, `SelectMonth` und Antworten des
      stillen Nachlesens und des Nachziehens (Doktrin Punkt 20): keine Reihenfolge zeigt eine Antwort für einen
      verlassenen Monat.
- [ ] Scheitert das stille Nachlesen beim Betreten, bleibt der alte Stand stehen und der Hinweis „Beträge nicht neu
      gelesen“ erscheint wie nach einem gescheiterten Nachlesen sonst.
- [ ] Bestehende `[flow]`-Tests der Budget-Seite mit Ladezustand angepasst, kein neuer Browser-Test (Doktrin
      Punkt 1, unter .NET prüfbar).
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.
- [ ] Seitenwechsel Kassenbuch → Budget am Handy wirkt sofort, ohne Ladeanzeige. [human-eye]

## Notes
- Verfeinert am 2026-12-05: budgeting-ffjk9 (Nachziehen beim Öffnen) ist seit dem 21.11. gebaut. Das Betreten mit
  stehendem Monat nutzt deshalb den vorhandenen Weg `rereadMonth` mit `QuietReread`, der das Nachziehen nach der
  Antwort schon startet. Neu dazu: das Verhalten des Eintrags aus „Zu tun“ und der Fall des gescheiterten Nachlesens.
- Nur Client (`src/Client/Components/Budget/State.fs`, `Inspector.fs`, `Month.fs`, Tests). Kein Servercode.
- Hängt an budgeting-m5pqn (schneller Lesepfad, erledigt).
- Prior art: budgeting-r7t3k (Rückkehr aus dem Kassenbuch).
