---
id: budgeting-j5v7a
title: "Anker: BB hält YNABs Vormonat täglich als Ereignis BudgetAnchoredFromYnab fest und führt spätere Änderungen an alten Buchungen über Bezugssummen nach"
status: backlog
type: feature
context: budgeting
created: 2026-12-04
completed:
depends_on: [ledger-w3n8d, budgeting-r6c4t, budgeting-t6w3b]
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

Roman kategorisiert manche Buchung erst im Folgemonat, und die Monatsüberträge müssen trotzdem stimmen (Roman,
2026-12-04). Ein Anker friert aber den Stand zum Lesezeitpunkt ein. Deshalb trägt er Bezugssummen, und BB führt jede
spätere Änderung an Buchungen und Zuweisungen bis zum Ankermonat nach. Solange YNAB läuft, lässt sich genau das am
Monatswechsel gegen YNAB prüfen.

## What
- Ereignis `BudgetAnchoredFromYnab` im Stream `budgeting:anchor:<YYYY-MM>` (neuer Fall in `BudgetStream`, Codec in
  `Events.fs`). Inhalt:
  - Monat, Zeitpunkt des Lesens, YNABs Zu verteilen, die Id der Inflow-Kategorie,
  - je Kategorie außer `internal` (auch ausgeblendete und gelöschte): Id, Name, YNABs Verfügbar mit Vorzeichen,
  - YNABs Wert für Unkategorisiertes im Ankermonat (die interne Kategorie, mit Vorzeichen),
  - Bezugssummen zum Lesezeitpunkt aus BBs Daten: je Kategorie die Summe der Kassenbuch-Aktivität und die Summe des
    Solls aller Monate bis einschließlich des Ankermonats, dazu die Summe der Zuflüsse und die Summe des
    Unkategorisierten bis dahin.
- Der Dienst aus budgeting-r6c4t liest einmal täglich den Vormonat (ein `FetchMonth`, reines Lesen ohne Echo und ohne
  Übernahme) und hängt einen Anker an, wenn für den Monat noch keiner da ist oder YNABs Werte vom jüngsten Anker des
  Monats abweichen. Es gilt der jüngste Anker des jüngsten Monats.
- Reine Funktion `balanceOfAnchor` in `Domain.fs`: der Startwert der Kette aus dem Anker und den heutigen Summen bis
  zum Ankermonat. Die Differenz zwischen heutiger Summe und Bezugssumme wird nachgeführt:
  - Verfügbar je Kategorie um die Differenz bei Aktivität und Soll,
  - Unkategorisiertes um seine Differenz,
  - Zu verteilen um die Differenz bei den Zuflüssen, abzüglich der Differenz beim Soll über alle Kategorien.
- Das Laden der heutigen Summen (Soll, Aktivität, Zuflüsse aus dem Kassenbuch, Unkategorisiertes aus der Abfrage von
  ledger-w3n8d) als Port in `QueryHandlers.fs`.
- Die Faltung des Monats, die Listen der Ereignisse aus YNAB und die Historie ignorieren den neuen Fall.

## Acceptance criteria
- [ ] GIVEN kein Anker für den November, WHEN der Lauf den November liest, THEN entsteht genau ein
      `BudgetAnchoredFromYnab` mit allen nicht-internen Kategorien (auch ausgeblendete und gelöschte), Zu verteilen,
      Inflow-Id, dem Wert für Unkategorisiertes und den Bezugssummen (Handler-Test, In-Memory-SQLite, Port statt
      YNAB).
- [ ] GIVEN ein Anker für den November, WHEN derselbe Stand erneut gelesen wird, THEN entsteht kein zweites Ereignis.
      WHEN sich ein Verfügbar geändert hat, THEN entsteht ein neues Ereignis, und das Lesen des jüngsten Ankers
      liefert dieses.
- [ ] Die Bezugssummen stimmen mit dem Kassenbuch und dem Soll zum Lesezeitpunkt überein: GIVEN Buchungen und
      Zuweisungen in zwei Monaten bis zum Ankermonat und eine Buchung danach, THEN zählen nur die bis zum Monatsende
      des Ankermonats.
- [ ] Ohne Änderung seit dem Lesen liefert `balanceOfAnchor` genau YNABs Werte aus dem Anker (Domain-Test).
- [ ] Nachträgliches Kategorisieren: GIVEN ein Anker für den Oktober mit Verfügbar(K) = 50 und Unkategorisiertem −10,
      WHEN die Buchung danach die Kategorie K bekommt, THEN liefert `balanceOfAnchor` Verfügbar(K) = 40 und
      Unkategorisiertes 0, und die Kette ergibt für den November Vortrag(K) = 40 und ein um 10 höheres Zu verteilen
      als mit dem unveränderten Anker (Domain-Test).
- [ ] Späte Buchung: GIVEN ein Anker für den Oktober, WHEN danach eine Buchung von −15 in K mit Datum im Oktober ins
      Kassenbuch kommt, THEN ist Verfügbar(K) im Startwert um 15 niedriger.
- [ ] Späte Zuweisung: GIVEN ein Anker für den Oktober, WHEN das Soll von K im Oktober danach um 20 steigt, THEN ist
      Verfügbar(K) im Startwert um 20 höher und Zu verteilen um 20 niedriger.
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
- Geschrieben wird der Anker ab dieser Task. `balanceOfAnchor` hat in dieser Task nur Tests als Aufrufer, gelesen
  wird der Anker in der Produktion erst vom laufenden Vergleich (budgeting-q2h9k) und später von der Umschaltung. Das
  README-Delta sagt das ausdrücklich.
- Annahme beim Nachführen: Die Differenz wird im Ankermonat angesetzt. Betrifft eine späte Änderung einen früheren
  Monat und lag die Kategorie dazwischen im Minus, weicht das von YNABs Neurechnung ab. Solange YNAB läuft, ersetzt
  der tägliche Lauf den Anker ohnehin.
- Wie YNAB Unkategorisiertes am Monatsende führt, klärt die Probe budgeting-n4k8s im Test-Budget. Ändert sie die
  Regel, wird diese Task nachgezogen.
- Eigener Stream statt Monats-Stream: Der Anker soll weder an der Sperre je Monat noch an der Faltung des Solls
  hängen (ADR 0107, Alternatives).
- Roman hat den Schnitt am 2026-12-04 bestätigt.
- **Befund aus dem ersten Lauf des Ein-Schritt-Rücktests in der Produktion (2026-12-05, budgeting-r6c4t):** YNAB meldet
  `to_be_budgeted` für jeden abgeschlossenen Monat als 0, nur der laufende Monat trägt einen Wert (Einzelheiten in
  budgeting-f9m2x und budgeting-t6w3b). Der Anker liest den Vormonat, also einen abgeschlossenen Monat. „YNABs Zu
  verteilen“ im Ereignis wäre damit 0, obwohl am Monatsende Geld bereitlag, und die Kette danach begänne falsch.
- **Folge für diese Task, nach der Probe budgeting-t6w3b nachzuziehen:** Der Anker trägt als Startwert den Stand am
  Monatsende. Zwei Wege stehen zur Wahl, die Probe empfiehlt einen: (a) aus YNABs laufendem Monat zurückgerechnet
  (dessen Wert, minus die Zuflüsse und plus die Summe Zugewiesen des laufenden Monats, minus die Überziehungen des
  Ankermonats; gilt nur, solange kein späterer Monat Zuweisungen trägt, und kostet einen zweiten `FetchMonth` je Lauf), (b) über die Kontrollsumme (Summe der Kontosalden am Monatsende minus Summe Verfügbar, ADR 0107 Punkt 2).
  Betroffen sind der Inhalt des Ereignisses, das erste Kriterium, `balanceOfAnchor` (Zu verteilen im Startwert), das
  Kriterium „höchstens ein `FetchMonth` je Tag“ und die Frage, ob der Anker YNABs gemeldeten Monatswert zusätzlich
  für den Vergleich festhält.
- Entschieden (Roman, 2026-12-05): Probe zuerst. Diese Task bleibt im Backlog, bis der Bericht der Probe da ist.
