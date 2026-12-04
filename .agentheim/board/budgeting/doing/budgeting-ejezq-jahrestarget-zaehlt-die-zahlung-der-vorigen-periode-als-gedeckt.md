---
id: budgeting-ejezq
title: "Fehlbetrag mit Fälligkeit: die Zahlung im Monat der vorigen Fälligkeit zählt nicht mehr als gedeckt, ein Jahrestarget stand sonst das ganze Jahr auf erfüllt"
status: doing
type: bug
context: budgeting
created: 2026-12-04
completed:
depends_on: []
blocks: []
tags: [targets, fehlbetrag, periode]
related_adrs: [0084]
related_research: []
prior_art: [budgeting-b9869, budgeting-pf8n7, budgeting-hbhzf, budgeting-r4kqm]
---

## Why
Am 2026-12-04 ging die Jahresprämie einer Versicherung ab (Kategorie in „Versicherungen“, Target jährlich,
NEED „Auffüllen bis“, rund 300 €, fällig 01.12.2026). Auf der Kategorie lagen 0 €. BB zeigte das ganze Jahr
„erfüllt“ mit Fehlbetrag 0, Targets anwenden hat deshalb nie Geld zugewiesen, YNAB vorher genauso. Roman muss
das Geld jetzt aus anderen Kategorien holen.

Ursache (`periodMonthsBefore` in `src/Server/Budgeting/Domain.fs`, seit budgeting-pf8n7): Die laufende Periode
beginnt im Monat der **vorigen Fälligkeit, einschließlich**. Für die Fälligkeit 01.12.2026 sind das die Monate
2025-12 bis 2026-11. Im Dezember 2025 wurde die Prämie des Vorjahres bezahlt. Diese Zahlung zählt als „Ausgaben
der Periode“, also als gedeckt: `ceil((Ziel − (Übertrag + Ausgaben)) / Monate) − Zugewiesen` = 0 in jedem
Monat von Dezember 2025 bis Dezember 2026. Die Zahlung, die eine Periode abschließt, deckt so die nächste gleich
mit. Das trifft jedes wiederkehrende Target mit Fälligkeit, dessen Zahlung im Fälligkeitsmonat abgeht.

pf8n7 hat die Regel eingeführt, weil YNAB so rechnet (30 statt 26 von 32 gleich im Prod-Vergleich). Roman hat
dasselbe Verhalten in YNAB als Fehler gesehen. BB entscheidet hier, YNAB ist kein Maßstab mehr
(budgeting-hbhzf hat den Fehlbetrag auf BB umgeschaltet). Der Fund verfälscht Geld: Targets anwenden weist
zu wenig zu.

## What
- Die laufende Periode beginnt im **Monat nach der vorigen Fälligkeit** (die Regel von budgeting-b9869 vor
  pf8n7). Eine Ausgabe im Monat der vorigen Fälligkeit gehört zur vorigen Periode und zählt nicht.
- **Erste Periode bleibt:** Ist das gespeicherte Datum die erste Fälligkeit (`dueFrom` verschiebt nicht) und
  der Anlegemonat `CreatedIn` bekannt, beginnt die Periode weiter im Anlegemonat, einschließlich (Fall F3 aus
  pf8n7).
- Der gelesene Monat gehört wie bisher nicht zur Periode; ohne Rhythmus zählen weiter keine Ausgaben.
- Bewusste Abweichung von YNAB: Kommentar an `periodMonthsBefore` und README sagen das mit Grund, wie beim
  Weggeschoben (budgeting-pb4wf). Ein Nachtrag zu ADR 0084 Punkt 7 hält die Entscheidung fest.

## Acceptance criteria
- [ ] kaputt, GIVEN ein jährliches NEED „Auffüllen bis“ über 305,81 €, fällig 2026-12-01, angelegt vor
      2025-12, Übertrag 0, Aktivität −305,81 im Dezember 2025 und 0 in Januar bis November 2026, WHEN der
      Fehlbetrag für 2026-12 gerechnet wird, THEN ist er 305,81 (vor dem Fix 0). Test der reinen Funktion
      mit Kommentar zum Bug, vor dem Fix rot. Beträge erfunden.
- [ ] Dasselbe Target im Monat 2026-06 ergibt ceil(305,81 / 7) = 43,69 (vor dem Fix 0).
- [ ] intakt: Eine Ausgabe in einem Monat **nach** dem Monat der vorigen Fälligkeit und vor dem gelesenen
      zählt weiter als gedeckt (Fälle A2, A5, A7 aus b9869 bleiben grün).
- [ ] intakt: Erste Periode ab Anlegemonat zählt eine Ausgabe im Anlegemonat (F3 bleibt 0).
- [ ] Der pf8n7-Test F2 („Ausgabe im Monat der vorigen Fälligkeit zählt als gedeckt“) wird umgedreht: Die
      Ausgabe zählt nicht. Die Grenztests von `periodMonthsBefore` zeigen die neue erste Periode
      (Monat nach der vorigen Fälligkeit) und dass der Monat der vorigen Fälligkeit nicht dazugehört.
- [ ] `periodMonthsNeeded` und `periodCategoriesNeeded` liefern die neuen Monate (ein Monat weniger), damit
      Laden und Rechnen dieselben Monate meinen.
- [ ] README budgeting, Bullet **Ausgaben der Periode**: Periodenbeginn neu, „Wie YNAB“ ersetzt durch die
      bewusste Abweichung mit Grund. ADR 0084 bekommt einen Nachtrag.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.
- [ ] Nach dem Deploy zeigt die Kategorie im Dezember 2026 einen Fehlbetrag in Höhe der Prämie abzüglich
      dessen, was Roman bis dahin zugewiesen hat. [human-eye]

## Notes
- Tests der Periode liegen in `src/Tests/UnderfundedTests.fs` (Liste „Periode ab voriger Fälligkeit und
  Anlegemonat“ aus pf8n7).
- Folge nach dem Deploy: Jedes wiederkehrende Target mit Fälligkeit, dessen letzte Zahlung im
  Fälligkeitsmonat lag, zeigt ab dann einen Fehlbetrag, bei naher Fälligkeit einen großen. Das ist gewollt
  (das Geld fehlt wirklich), Targets anwenden wird danach deutlich mehr verlangen als vorher.
- Bleibt offen und gehört nicht hierher: Eine Zahlung, die vor dem Fälligkeitsmonat abgeht (etwa im November
  für den 01.12.), liegt in der laufenden Periode und zählt richtig. Eine Zahlung nach dem Fälligkeitsmonat
  (verspätet im Januar) würde in die neue Periode fallen und sie decken. Kommt das vor, eigene Task.
- Erfasst 2026-12-04 nach Romans Meldung mit Screenshot der Target-Ansicht (Status „erfüllt“, Fehlbetrag 0).
