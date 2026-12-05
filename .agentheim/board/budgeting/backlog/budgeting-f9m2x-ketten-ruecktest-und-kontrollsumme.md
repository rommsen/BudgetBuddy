---
id: budgeting-f9m2x
title: Rücktest als Kette mit BBs Soll und Kassenbuch gegen die nachgelesenen YNAB-Monate, dazu die Kontrollsumme über alle Konten
status: backlog
type: feature
context: budgeting
created: 2026-12-04
completed:
depends_on: [ledger-w3n8d, budgeting-r6c4t, budgeting-t6w3b]
blocks: [budgeting-q2h9k]
tags: [etappe-4, ohne-ynab, vortrag, zu-verteilen, parallelrechnung, ruecktest, kontrollsumme]
related_adrs: [0084, 0101, 0106, 0107]
related_research: []
prior_art: [budgeting-k5q2w, budgeting-hbhzf, budgeting-v7kfw]
---

## Why
Der Ein-Schritt-Rücktest (budgeting-r6c4t) prüft die Regeln mit YNABs eigenen Zahlen. Ob BBs eigene Eingaben tragen,
also Soll und Kassenbuch, zeigt er nicht. Nach dem 2. Februar 2027 rechnet BB nur noch mit diesen Eingaben
(ADR 0106). Die Kette über die Referenzmonate macht Datenlücken sichtbar, solange YNAB noch als Vergleich da ist. Die
Kontrollsumme (ADR 0107 Punkt 2) ist die Prüfung, die auch ohne YNAB bleibt.

## What
- Laden der Eingaben in `QueryHandlers.fs`, Ports als Funktionswerte, ohne Logik:
  - Soll je Monat aus `Assignments.foldMonth`,
  - Aktivität je Kategorie und Monat aus `Ledger.QueryHandlers.getMonthlyActivityByCategory`, die Zuflüsse über die
    Id der Inflow-Kategorie,
  - unkategorisierte Summe je Monat und Summe aller Kontosalden je Monatsende aus den Abfragen von ledger-w3n8d.
- Reine Funktion `controlSumGap` in `Domain.fs`: Summe aller Kontosalden minus Summe Verfügbar minus Zu verteilen.
  In Romans Budget liegt jedes Konto im Budget (Roman, 2026-12-04).
- Ketten-Rücktest, bei jedem Start und nach jedem Nachlesen der Referenz, ohne YNAB-Aufruf: Startwert ist YNABs
  ältester Referenzmonat (`balanceOfYnabMonth`), danach `chainMonths` mit BBs Eingaben. Vergleich je Monat gegen die
  Referenz mit `compareMonth`.
- Zeilen der Art `Rücktest-Kette` in `budget_balance_comparisons`, dazu je Monat eine Zeile mit dem Schlüssel
  `control-sum`. Jede Zeile trägt die Zerlegung (Abweichung bei Zugewiesen, Aktivität, Vortrag, Zuflüssen) und eine
  Ursache: offene Rückschreibung, noch nicht in YNAB, Rundung, Kategorie unbekannt oder unerklärt.
- Je Monat eine Log-Zeile mit Anzahlen, ohne Beträge. Fehler gehen nur ins Log.

## Acceptance criteria
- [ ] GIVEN Summe aller Kontosalden 1000, Summe Verfügbar 900 und Zu verteilen 100, THEN ist die Lücke der
      Kontrollsumme 0. Fehlt eine unkategorisierte Buchung von −10, ist die Lücke 10 (Domain-Test).
- [ ] GIVEN Referenzmonate Oktober und November und ein Kassenbuch und Soll, die dazu passen, WHEN der Ketten-Rücktest
      läuft, THEN sind alle Zeilen des Novembers gleich (Handler-Test, In-Memory-SQLite, erfundene Daten).
- [ ] GIVEN im November fehlt im Kassenbuch eine Buchung von −15 in Kategorie K, THEN trägt die Zeile von K im
      November die Abweichung bei der Aktivität, und der Dezember zeigt sie als Abweichung beim Vortrag.
- [ ] GIVEN Soll und YNABs Zugewiesen weichen bei offener Rückschreibung um 5 ab, THEN trägt die Zeile die Abweichung
      bei Zugewiesen 5 und die Ursache „offene Rückschreibung“.
- [ ] Eine Kategorie, die nur im Kassenbuch vorkommt, bekommt die Ursache „Kategorie unbekannt“.
- [ ] Fehlt für einen Monat der Kette die Übernahme, beginnt die Kette beim Monat danach, und das Log nennt den Grund.
- [ ] Scheitert das Lesen der Kontosalden, ist die Kontrollsumme „nicht gerechnet“ mit Grund. Vortrag und Zu
      verteilen werden trotzdem verglichen.
- [ ] Der Ketten-Rücktest ruft YNAB nie auf (Handler-Test zählt die Aufrufe des Ports).
- [ ] Ein Fehler im Vergleich oder beim Speichern lässt `getBudgetMonth` und `syncBudgetMonth` unverändert antworten.
- [ ] Der Live-Anschluss jedes Ports ist benannt und per Verhalten belegt (Test-Doktrin Punkt 3).
- [ ] Alle Zahlen und Namen in Tests sind erfunden.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.
- [ ] Nach dem Deploy geht der Conductor die Ketten-Liste und die Kontrollsumme mit Roman durch. Jede Datenlücke ist
      benannt (etwa fehlende Startsalden oder gelöschte Buchungen). Das Ergebnis steht in den Notes. [human-eye]

## Notes
- Deploy-Ziel 22.12.2026.
- Datenlücken vor dem Anker blockieren die Umschaltung nicht (ADR 0107, Consequences), müssen aber erklärt sein.
- Eine Lücke in der Kontrollsumme, die sich nicht aus Vortrag und Zu verteilen erklärt, wäre ein Hinweis auf ein
  Konto außerhalb des Budgets. Dann greift der Nachtrag in ADR 0107.
- Roman hat den Schnitt am 2026-12-04 bestätigt.
- **Befund aus dem ersten Lauf des Ein-Schritt-Rücktests in der Produktion (2026-12-05, budgeting-r6c4t):** 25 Monate
  gelesen, alle Kategorie-Zeilen gleich (Vortrag, Überziehungsregel und Rundung sind damit bestätigt). In jedem Monat
  weicht genau eine Zeile ab, immer `to-be-budgeted`: YNAB meldet `to_be_budgeted` für jeden abgeschlossenen Monat als
  0, nur der laufende Monat trägt einen Wert. Deutung des Conductors, nicht belegt: YNAB meldet je Monat nur, was
  auch kein späterer Monat verbraucht. Die fortlaufende Kette aus BBs Monatswerten bleibt in jedem abgeschlossenen
  Monat bei 0 oder darüber, trifft einmal genau 0 und ergibt für den laufenden Monat genau YNABs Wert.
- **Folge für diese Task, nach der Probe budgeting-t6w3b nachzuziehen:** Für Zu verteilen taugt der Vergleich Monat
  gegen YNABs Monatswert nicht. Die Kette führt den Stand am Monatsende fortlaufend und vergleicht gegen YNABs
  Monatswert erst nach der Umrechnung in YNABs Lesart (Formel aus dem Bericht der Probe). Der Startwert der Kette für
  Zu verteilen ist nicht `to_be_budgeted` des ältesten Referenzmonats (das ist 0), der Weg dorthin kommt aus der
  Probe. Die Kontrollsumme (`controlSumGap`) rechnet mit dem Stand am Monatsende, nicht mit YNABs Monatswert. Dazu
  ein Kriterium: Der Ein-Schritt-Rücktest aus budgeting-r6c4t meldet `to-be-budgeted` nicht mehr jeden Monat als
  abweichend.
- Entschieden (Roman, 2026-12-05): Probe zuerst. BB zeigt als Zu verteilen eines vergangenen Monats dasselbe wie
  YNAB. Diese Task bleibt im Backlog, bis der Bericht der Probe da ist; dann werden What und Kriterien nachgezogen.
