---
id: budgeting-j5v7a
title: "Anker: BB hält YNABs Vormonat täglich als Ereignis BudgetAnchoredFromYnab fest, mit Bezugssummen für die Zeit nach YNAB"
status: backlog
type: feature
context: budgeting
created: 2026-12-04
completed:
depends_on: [ledger-w3n8d, budgeting-r6c4t]
blocks: [budgeting-q2h9k]
tags: [etappe-4, ohne-ynab, vortrag, zu-verteilen, anker, ereignis]
related_adrs: [0083, 0084, 0106, 0107]
related_research: []
prior_art: [budgeting-dgrp7, budgeting-dkjc5]
---

## Why
Nach dem 2. Februar 2027 gibt es keinen YNAB-Wert mehr (ADR 0106). Der Startwert der eigenen Rechnung muss vorher als
Geld-Ereignis in `events` liegen (ADR 0083, ADR 0107 Punkt 4). Ein Anker kurz hinter dem laufenden Monat sorgt dafür,
dass Lücken im Kassenbuch aus früheren Jahren nicht in die Rechnung danach wirken.

## What
- Ereignis `BudgetAnchoredFromYnab` im Stream `budgeting:anchor:<YYYY-MM>` (neuer Fall in `BudgetStream`, Codec in
  `Events.fs`). Inhalt:
  - Monat, Zeitpunkt des Lesens, YNABs Zu verteilen, die Id der Inflow-Kategorie,
  - je Kategorie außer `internal` (auch ausgeblendete und gelöschte): Id, Name, YNABs Verfügbar mit Vorzeichen,
  - Bezugssummen zum Lesezeitpunkt: je Kategorie die Summe der Kassenbuch-Aktivität und die Summe des Solls aller
    Monate bis einschließlich des Ankermonats, dazu die Summe der Zuflüsse und die Summe des Unkategorisierten bis
    dahin.
- Der Dienst aus budgeting-r6c4t liest einmal täglich den Vormonat (ein `FetchMonth`, reines Lesen ohne Echo und ohne
  Übernahme) und hängt einen Anker an, wenn für den Monat noch keiner da ist oder YNABs Werte vom jüngsten Anker des
  Monats abweichen. Es gilt der jüngste Anker des jüngsten Monats.
- Die Faltung des Monats, die Listen der Ereignisse aus YNAB und die Historie ignorieren den neuen Fall.

## Acceptance criteria
- [ ] GIVEN kein Anker für den November, WHEN der Lauf den November liest, THEN entsteht genau ein
      `BudgetAnchoredFromYnab` mit allen nicht-internen Kategorien (auch ausgeblendete und gelöschte), Zu verteilen,
      Inflow-Id und Bezugssummen (Handler-Test, In-Memory-SQLite, Port statt YNAB).
- [ ] GIVEN ein Anker für den November, WHEN derselbe Stand erneut gelesen wird, THEN entsteht kein zweites Ereignis.
      WHEN sich ein Verfügbar geändert hat, THEN entsteht ein neues Ereignis, und das Lesen des jüngsten Ankers
      liefert dieses.
- [ ] Die Bezugssummen stimmen mit dem Kassenbuch und dem Soll zum Lesezeitpunkt überein: GIVEN Buchungen und
      Zuweisungen in zwei Monaten bis zum Ankermonat und eine Buchung danach, THEN zählen nur die bis zum Monatsende
      des Ankermonats.
- [ ] Codec-Rundlauf des Ereignisses: Encode, Decode, gleich.
- [ ] Ein Anker ändert weder das Soll noch offene Rückschreibungen noch die Allgemeine Historie (Handler-Test über
      Faltung und `getBudgetHistory`).
- [ ] Der Lauf nimmt keine Monatssperre und ruft nie `observeMonth` auf.
- [ ] Höchstens ein `FetchMonth` je Tag für den Anker (Uhr als Parameter).
- [ ] Der Live-Anschluss jedes Ports ist benannt und per Verhalten belegt (Test-Doktrin Punkt 3).
- [ ] Alle Zahlen und Namen in Tests sind erfunden.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
- Deploy-Ziel 22.12.2026. Der Anker für den November muss vor dem 1. Januar liegen, der für den Dezember entsteht am
  1. Januar, der für den Januar am 1. Februar, dem letzten Tag mit YNAB.
- Geschrieben wird der Anker ab dieser Task. Gelesen wird er erst vom laufenden Vergleich (budgeting-q2h9k) und
  später von der Umschaltung. Die Bezugssummen wendet erst die Umschaltung an.
- Eigener Stream statt Monats-Stream: Der Anker soll weder an der Sperre je Monat noch an der Faltung des Solls
  hängen (ADR 0107, Alternatives).
- Die Task wartet im Backlog auf Romans Blick auf den Schnitt (ADR 0107).
