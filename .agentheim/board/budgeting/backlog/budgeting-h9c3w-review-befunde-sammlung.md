---
id: budgeting-h9c3w
title: "Kann-Sammlung budgeting"
status: backlog
type: chore
context: budgeting
created: 2026-11-04
completed:
depends_on: []
blocks: []
tags: [budget, review, ux, test, a11y, design, pause, bug]
related_adrs: [0075, 0080, 0049]
related_research: []
prior_art: [budgeting-c6vn4, budgeting-g2ty9, budgeting-f4k9n]
---

## Why
Sammelstelle für Befunde, die stimmen, aber die Schwelle der Backlog-Disziplin (CLAUDE.md) nicht erfüllen. Nichts davon wird automatisch gebaut.
Am 2026-12-23 am Code durchgesehen und neu geschrieben. Die früheren Einträge stehen im Git-Verlauf dieser Datei.

## Kann
1. `Categories.writeLayout` meldet gescheitertes Schreiben als `LocalReadFailed` statt `LocalWriteFailed`.
2. Die Übersicht liest den ganzen Budget-Monat samt Kette (`getBudgetMonth`, am 2026-12-22 im Median 574 ms). Nach der nächsten Messung entscheiden, ob sie einen Weg ohne Kette braucht.
3. Reports, Kategorien-Menü: Der Gruppenknopf schaltet bei aktiver Suche auch die ausgeblendeten Kategorien der Gruppe.
4. README budgeting, Bullet „Targets prüfen“: „Zurück“ statt „← Budget“.
5. Bewegungen und Pausen der Budget-Historie zeigen nach dem Umbenennen einer Kategorie den alten Namen, Target-Zeilen seit budgeting-nnn6y den heutigen.
6. „Minus ausgleichen“ am PC: Nach einer verlorenen Antwort wird der Knopf gesperrt, der Tastaturfokus geht dabei vermutlich verloren (am Code gelesen). Der Fehlbetrag-Knopf hat dasselbe Muster.
7. Scheitert auf dem Server nach dem Schreiben das Lesen des Berichts (`reportWith` in `recordPlan`), meldet „Minus ausgleichen“ „Nicht zurückgenommen“, obwohl geschrieben ist, und liest nicht neu. Setzt einen Lesefehler der lokalen Datenbank voraus.
8. Kategorien verwalten: Kommt eine Ablehnung, während das Formular offen und die Seite verlassen ist, steht sie nur im Formular (`Categories.failedIn`). Aus budgeting-nv1td, am Code gelesen.
9. Zwei Satzmuster für einen Abbruch: „Ob …, ist unklar: <Grund>“ fast überall, „Unklar, ob …: <Grund>“ bei „Minus ausgleichen“ (`Balance.fs`) und beim Aufheben einer Pause in der Vorschau (`TargetsPause.previewPauseLostAwayText` und Zeile). Aus dem Review von infrastructure-wk8wp.

**Umbau, wenn die Stelle ohnehin angefasst wird**

10. Ein gemeinsamer Lauf für „Minus ausgleichen“ und „decken“ (`Balance.fs`, `Overspent.fs`).
11. Monat nach dem Ankermonat unverändert aus der Kette zeigen, `bbMonthOf` nur für den gespeicherten Stand.
12. Target-Formular und Pause mit einer Nachricht samt Herkunft statt doppelt, nach Romans Antworten unten.
13. `MovementState.Latest` liest in der Produktion niemand mehr, nur Tests zu gespeicherten Ergebnissen. Dann fallen `MovementState` und `stateOf` weg, und die Leser liefern `Movement list`; `loadApplication` rufen auch nur Tests. Die Prüfung des jüngsten Ergebnisses in `TargetsApplyTests` zieht zum Leser der Historie um (Worker und Review infrastructure-pdp2v).
14. Am Handy ist die Zeile im Sheet verdeckt, solange „Target entfernen?“ oder die Auswahl der Gegenseite offen ist, und beide Antworten beenden sie ungesehen. In der Leiste steht die Meldung zu einer anderen Kategorie weiter, die eigene Zeile nicht (`lineOnTop` in `InspectorView.fs`, Review budgeting-v7e3k).
15. Der Platzhalter von Targets prüfen hat niedrigere Zeilen als die Liste, wenn dort Texte umbrechen, die Liste springt dann beim Laden (Worker budgeting-wnkgj).
16. Beim Laden der Budget-Seite am PC bleibt das Panel rechts leer (`emptyPanel` in `InspectorView.fs`), und der Block „Zu verteilen“ hat keinen Platzhalter (`MonthView.fs`). Beides war schon so, fällt aber neben dem neuen Platzhalter der Liste auf (Review budgeting-wnkgj).
17. Bei 390 px bricht die Leiste Monatserster mit „<Betrag> anwenden ›“ in zwei Reihen um, der Platzhalter hält eine, die Liste rutscht beim Laden 48 px. Ausnahme zu Invariante 9 im Layout-Zustand `budget-kopf-minus` (Review budgeting-wnkgj). Bei 768 und 769 px dasselbe mit großen Beträgen, dort 24 px, auch mit rotem Block (budgeting-wht0m).
18. Der Knopf im Panelkopf heißt für Screenreader bei Targets prüfen „Panel schließen“, bei Kategorien und „Minus ausgleichen“ „Schließen“ (Review budgeting-wnkgj).

**Aus dem Review von budgeting-sctz7 (erwartete Einnahmen)**

19. Erwartete Einnahmen: Ein Bankumsatz ohne Payee heißt im Kassenbuch „Unknown“ und steht damit zur Auswahl. Wer ihn hinterlegt, sieht „gekommen“ bei jedem Eingang ohne Payee.
20. Erwartete Einnahmen: Der Name hat keine Obergrenze, andere Namen haben eine.
21. Erwartete Einnahmen: „Einnahme hinzufügen“, abbrechen und gleich wieder öffnen: Scheitert die erste Anfrage spät, ersetzt ihr Fehler die schon gezeigte Auswahl (`CandidatesLoaded` ohne Nummer).
22. Ein Tipp auf eine Nachricht verwirft den Entwurf von „Jeden Monat erwarten“ und „Regel anlegen“ ohne „Seite nicht gewechselt“ (`entryInputShown`).
23. Das Formular „Jeden Monat erwarten“ hat am Handy „Speichern“ im scrollenden Inhalt statt im Fuß des Sheets, bei offener Tastatur liegt der Knopf außer Bild (so in der Skizze).
24. Ohne Test: `isPageReady` wartet auf die erwarteten Einnahmen, `Errors = []` beim erneuten Speichern, Enter im Betrag speichert nur am PC.

**Aus dem Review von budgeting-wht0m (gedecktes Minus gelb statt rot)**

25. Kommt eine erwartete Einnahme zusammen mit Ausgaben an, und beides hat noch keine Kategorie, zählt sie für den Budgetstatus doppelt: in der offenen Summe und als Ausgleich der Ausgaben ohne Kategorie (`MonthOverspent` zählt dort das Netto). Buddy kann dann gelb statt rot sein, bis der Eingang kategorisiert ist. Kein Betrag ist falsch. Genau ginge es nur mit einem weiteren Wert vom Server (`budgetStatus`, `openExpectedIncome`).
26. Ändert man den Payee einer Buchung, kann BB sie danach als erwartete Einnahme erkennen. Buddy zeigt das erst beim nächsten Lesen, `Ledger.State.changesBudgetStand` lässt Payee-Änderungen aus.
27. Der Link zu den erwarteten Einnahmen in „Minus ausgleichen“ verwirft schon eingetippte Beträge ohne Hinweis, wie ✕ auch.
28. `QuietReloadRequested` tut nichts, solange der Monat zum ersten Mal lädt. Kommt die Antwort auf ein Speichern in den Einstellungen genau dann, zeigt das Budget bis zum nächsten Lesen den alten Stand. Gilt auch für späte Antworten aus dem Kassenbuch.

## Zu prüfen
- **Kann Geld betreffen:** Ein Target „Zurücklegen“ mit Fälligkeit rechnet BB nicht, wenn seine Periode einen Monat bis November 2026 ohne Ereignis enthält (`NotComputed`). „Targets anwenden“ lässt es dann still weg. Ob es solche Targets gibt, zeigt nur eine Abfrage in einer Sicherung der Produktion. Bei Treffern wird es eine eigene Bug-Task, sonst streichen.

## Fragen an Roman (Bestandsreview 2026-12-22)
- Blättern im Budget ab Mai oder erst ab Dezember 2026?
- Pausieren in „Targets anwenden“ streichen (rund 300 Zeilen)?
- „Anpassen …“ aus Targets prüfen in den Tab Target verlegen (rund 250 bis 350 Zeilen)?
