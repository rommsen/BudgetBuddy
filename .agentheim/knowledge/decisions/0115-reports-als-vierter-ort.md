---
id: ADR-0115
title: Reports als vierter Ort der Navigation
scope: global
status: accepted
date: 2026-12-10
supersedes: []
superseded_by: []
related_tasks: [budgeting-jjy6p, budgeting-rp097, ledger-xk67j, budgeting-s0shb]
related_adrs: [0087, 0086]
related_research: [reports-apps-im-vergleich-2026-12-10, reports-muster-handy-nutzerstimmen-2026-12-10]
---
# ADR-0115: Reports als vierter Ort der Navigation

## Context
ADR 0087 Punkt 9 legt drei Orte fest (Übersicht, Kassenbuch, Budget), der Styleguide §7.4 sagt: „Ein vierter Ort
braucht eine neue ADR.“ Roman öffnet YNAB heute noch für den Report „Income v Expense“; ab dem 2. Februar 2027 gibt es
YNAB nicht mehr, BB braucht den Report selbst (budgeting-jjy6p). Roman hat am 2026-12-10 entschieden: eine eigene Seite
„Reports“ in der Navigation, kein Tab im Budget.

## Decision
1. **Reports ist der vierte Ort** (`#/reports`), nach Übersicht, Kassenbuch und Budget, in der Leiste unten am Handy
   (vier gleich breite Spalten), in der Rail und in der Seitenleiste am PC, mit einem Balken-Symbol.
2. Bis zu einem zweiten Report öffnet der Ort direkt den Report „Einnahmen und Ausgaben“; eine Übersicht mit Kacheln
   kommt erst mit einem zweiten Report.
3. Die übrigen Regeln aus ADR 0087 Punkt 9 gelten weiter: unten und links nur Orte, keine Aktionen. Ein fünfter Ort
   braucht wieder eine ADR.

## Consequences
### Positive
- Der Report ist mit einem Tipp erreichbar, wie in YNAB; spätere Reports haben einen Platz.

### Negative
- Die Leiste unten am Handy hat vier statt drei Einträge, jeder ist schmaler (412 px: rund 103 px).

### Neutral
- Styleguide §7.4 heißt „Vier Orte und Navigation“; `Types.Place` hat `ReportsPlace`, `Navigation.NavPage` hat `Reports`.

## Nachtrag 2026-12-22, zweiter Report mit Tabs (Roman, ledger-xk67j)
Ersetzt in Punkt 2 die Übersicht mit Kacheln. Mit dem zweiten Report „Vermögen“ heißt die Seite „Reports“ und hat zwei
Tabs, „Einnahmen und Ausgaben“ und „Vermögen“. `#/reports` öffnet weiter „Einnahmen und Ausgaben“. Grund: bei zwei
Reports wäre eine Kachelseite ein Tipp mehr ohne eigenen Inhalt. Wächst die Zahl der Reports über das hinaus, was am
Handy in eine Tab-Leiste passt, wird die Frage neu entschieden.

## Nachtrag 2026-12-26, dritter Report „Ausgabenentwicklung“ (Roman, budgeting-s0shb)
Beantwortet die offene Frage aus dem Nachtrag 2026-12-22. Die Seite „Reports“ hat jetzt drei Tabs, „Einnahmen und Ausgaben“,
„Vermögen“ und „Ausgabenentwicklung“, auch am Handy bei 412 px. `#/reports` öffnet weiter „Einnahmen und Ausgaben“, der dritte
Report hat die Route `#/reports/ausgabenentwicklung`. Am PC stehen die Namen in einer Zeile (Leiste 560 px), bei 412 px brechen
die langen Namen in zwei Zeilen um, „Ausgabenentwicklung“ an einem weichen Trennstrich. Grund: drei Tabs passen so noch in die
Leiste, eine Kachelseite wäre ein Tipp mehr ohne eigenen Inhalt. Ein vierter Report braucht wieder eine Entscheidung.
