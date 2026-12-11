---
id: budgeting-m4r3z
title: "Target mit Fälligkeit: „Zurücklegen“ oder „Auffüllen bis“ in BB wählbar, und der Fehlbetrag rechnet nach dieser Wahl"
status: backlog
type: bug
context: budgeting
created: 2026-12-11
completed:
depends_on: [design-system-001-styleguide]
blocks: []
tags: [budget, target, fehlbetrag, frontend]
related_adrs: [0084]
related_research: []
prior_art: [budgeting-ejezq]
---

## Why
BB und YNAB sind sich beim Fehlbetrag eines Targets mit Fälligkeit nicht einig. Beobachtet im Dezember 2026 an
„Grundsteuern, Abfall, Abwasser“: NEED „Set Aside Another 365 € alle 3 Monate, fällig 1.2.2027“, Übertrag
175,16 €, im Dezember zugewiesen 63,28 €.

- BB: ceil((365 − 175,16) / 3) − 63,28 = 0, also erfüllt.
- YNAB: 365 / 3 − 63,28 = 58,39, also unterfinanziert.

YNAB zeigt insgesamt 143,30 € Underfunded, BB keinen Fehlbetrag. Die restlichen 84,91 € kommen vermutlich aus
anderen Kategorien mit derselben Art Target (Set Aside, Rhythmus, Datum, Übertrag aus der vorigen Periode).

Ursachen im Code:
- `underfundedRuleOf` (`src/Server/Budgeting/Domain.fs`) wertet `NeedsWholeAmount` nur bei Targets ohne Datum
  aus. Mit Datum gilt immer `DueDateRule`, und die zählt Übertrag plus Ausgaben der Periode als gedeckt, also wie
  „Auffüllen bis“. YNAB zählt bei „Zurücklegen“ (`goal_needs_whole_amount = true`) nur die Zuweisungen der Periode.
- Das Target-Formular hat keine Wahl zwischen „Zurücklegen“ und „Auffüllen bis“. `targetAfter`
  (`src/Shared/Budgeting.fs`) übernimmt den Wert beim Ändern, ein neues Target bekommt `NeedsWholeAmount = None`.
- BB führt das Target nach der Übernahme. Eine Umstellung in YNAB übernimmt BB nicht (`planTargetTakeover`
  überspringt geführte Kategorien), und `planGoalWrite` (`src/Server/Budgeting/TargetRules.fs`) schreibt beim
  nächsten Schreiben aus BB `goal_needs_whole_amount` mit BBs altem Wert zurück. `goalGaps` vergleicht das Flag
  nicht, eine Lücke zeigt BB also auch nicht.

Roman will für Grundsteuer „Auffüllen bis“ (am Stichtag 365 € in der Kategorie). Bis diese Task gebaut ist, stellt
er das Target in YNAB auf „Refill up to“ um und ändert es in BB nicht.

## What
1. Im Target-Formular (anlegen und ändern, NEED) wählt man „Zurücklegen“ oder „Auffüllen bis“. Die Wahl ist Teil
   von BBs Regel (`TargetSet`) und geht über `planGoalWrite` als `goal_needs_whole_amount` zu YNAB.
2. Der Fehlbetrag eines Targets mit Fälligkeit richtet sich nach der Wahl:
   - „Auffüllen bis“: wie heute, (Betrag − (Übertrag + Ausgaben der Periode)) / verbleibende Monate − Zugewiesen.
   - „Zurücklegen“: gedeckt sind die Zuweisungen in den Monaten der Periode vor dem gelesenen Monat; der Übertrag
     zählt nicht. (Betrag − Zuweisungen der Periode) / verbleibende Monate − Zugewiesen.
3. Nachtrag zu ADR 0084 (Formeltabelle Punkt 7): die Zeile „NEED und TBD mit Fälligkeit“ getrennt nach der Wahl.

## Acceptance criteria
- [ ] Regressionstest kaputt (Domain, vor dem Fix rot): NEED „Zurücklegen“ 365 € alle 3 Monate, fällig
      1.2.2027, gelesener Monat Dezember 2026, Übertrag 175,16, Zugewiesen 63,28, keine Zuweisung in früheren
      Monaten der Periode → Fehlbetrag 58,39.
- [ ] Intakt-Test: dasselbe Target mit „Auffüllen bis“ → Fehlbetrag 0 (Formel wie heute).
- [ ] „Zurücklegen“ mit Zuweisungen in früheren Monaten der Periode: diese zählen als gedeckt (Test mit Zahlen).
- [ ] Fehlt die Zuweisung eines Periodenmonats, ist das Ergebnis „nicht gerechnet“ mit Grund (wie heute bei
      fehlender Aktivität).
- [ ] Ein Target ohne Wahl (`NeedsWholeAmount = None`) mit Datum rechnet wie heute; die Task nennt im Outcome,
      wie YNAB `null` auslegt.
- [ ] Das Target-Formular zeigt die Wahl, vorbelegt mit dem Wert der Regel; Speichern legt ein `TargetSet` mit
      dem gewählten Wert an (Test am Handler).
- [ ] `planGoalWrite` schickt `goal_needs_whole_amount` mit dem gewählten Wert, wenn er von YNAB abweicht (Test).
- [ ] Nachtrag zu ADR 0084 mit der getrennten Formel.
- [ ] Die Wahl im Formular passt zu Styleguide und Skizze (Romans Blick auf Handy 412 px und PC). [human-eye]

## Notes
- Offen beim Verfeinern: Woher kommen die Zuweisungen der früheren Periodenmonate? BBs Faltung der
  Budget-Ereignisse hat sie ab der Übernahme; davor YNABs `budgeted` je Monat? Gleiche Frage wie bei
  `category_month_activity` (budgeting-k5q2w).
- Offen: Periodenbeginn. BB beginnt im Monat nach der vorigen Fälligkeit (ADR 0084, Nachtrag 2026-12-04), YNAB im
  Monat der Fälligkeit. Bei „Zurücklegen“ zählt YNAB eine Zuweisung im Fälligkeitsmonat zur neuen Periode.
- Offen: Soll `goalGaps` eine abweichende Wahl in YNAB als Lücke zeigen?
- Für das Formular braucht es nach CLAUDE.md eine Skizze zur Freigabe, bevor die Task nach `todo/` geht.
