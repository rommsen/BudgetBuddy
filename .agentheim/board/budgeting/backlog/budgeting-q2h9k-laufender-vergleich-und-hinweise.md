---
id: budgeting-q2h9k
title: "Laufender Vergleich beim Nachziehen: BBs Vortrag und Zu verteilen gegen YNAB, die Abweichung steht im Kategorie-Detail und am Zu verteilen"
status: backlog
type: feature
context: budgeting
created: 2026-12-04
completed:
depends_on: [budgeting-f9m2x, budgeting-j5v7a]
blocks: []
tags: [etappe-4, ohne-ynab, vortrag, zu-verteilen, parallelrechnung, abweichung, budget-seite]
related_adrs: [0101, 0106, 0107]
related_research: []
prior_art: [budgeting-m5pqn, budgeting-ffjk9, budgeting-m1bce, budgeting-k5q2w]
---

## Why
Etappe 4 Punkt 1 verlangt die Abweichung sichtbar (ADR 0106, ADR 0107 Punkt 5). Der erste echte Monatswechsel mit
eigener Rechnung ist der 1. Januar 2027. An dem Tag muss Roman auf der Budget-Seite sehen, ob BBs Vortrag und Zu
verteilen zu YNAB passen. Vorbild ist der Hinweis „Abweichung Kassenbuch/YNAB“ im Kategorie-Detail.

## What
- Server: nach erfolgreichem `observeIfDueWith` in `QueryHandlers.syncMonthWithLedger` rechnet BB die Kette ab dem
  jüngsten Anker bis zum Monat. Startwert ist `balanceOfAnchor` mit den heutigen Summen (budgeting-j5v7a), damit eine
  Buchung, die nach dem Lesen des Ankers kategorisiert oder gebucht wurde, sofort mitzählt. BB vergleicht mit
  `compareMonth` gegen den frischen YNAB-Stand und schreibt Zeilen der
  Art `laufend` in `budget_balance_comparisons` (Vortrag je Kategorie, Zu verteilen und Kontrollsumme je Monat).
  Fehler gehen nur ins Log.
- Das Lesen (`budgetMonthWith`) rechnet BBs Werte mit und setzt `BudgetCategory.CarryoverByBb` und
  `BudgetMonth.ToBeBudgetedByBb` in `src/Shared/Budgeting.fs`, beide `option` nach dem Muster von `ActivityInYnab`.
  Es schreibt nichts und ruft YNAB nicht.
- Client:
  - reine Funktion `carryoverDeviationHint` neben `Inspector.categoryDeviationHint`, Text „Vortrag BB: x, YNAB: y“
    unter dem vorhandenen Hinweis „Kassenbuch: x, YNAB: y“, gebaut wie dieser (`Html.p` mit `ListRoles.secondary`,
    eigene `data-testid`), ohne Bewertung und ohne Rollenfarbe,
  - unter „Zu verteilen“ im Kopf der Text „BB rechnet: x“ in derselben sekundären Textstufe, nur bei Abweichung.
    Steht dort der Hinweis „YNAB-Stand von …“ (gescheitertes Nachziehen), erscheint „BB rechnet: x“ nicht: Der
    Vergleich liefe dann gegen einen alten Stand, und zwei Hinweise übereinander gibt es nicht.
- Die Seite zeigt weiter die heutigen Werte für Verfügbar und Zu verteilen (ADR 0101 Punkt 4).

## Acceptance criteria
- [ ] GIVEN ein Anker für den Oktober mit Verfügbar(K) = −20, WHEN der November nachgezogen wird und YNABs Vortrag(K)
      0 ist, THEN ist die Zeile gleich. Ist YNABs Vortrag 5, THEN trägt sie die Abweichung 5 mit der Ursache
      „unerklärt“ (Handler-Test, Ports als Funktionswerte).
- [ ] GIVEN Soll und YNABs Zugewiesen weichen bei offener Rückschreibung um 5 ab, THEN trägt die Zeile die Abweichung
      bei Zugewiesen 5 und die Ursache „offene Rückschreibung“.
- [ ] Nachträgliches Kategorisieren über den Monatswechsel: GIVEN ein Anker für den Oktober mit einer
      unkategorisierten Buchung von −10, WHEN die Buchung danach im Kassenbuch die Kategorie K bekommt und YNABs
      frischer November-Stand den Vortrag von K schon um 10 niedriger zeigt, THEN ist die Zeile von K gleich und die
      Zeile für Zu verteilen gleich, ohne dass ein neuer Anker gelesen wurde (Handler-Test).
- [ ] Ohne Anker tragen beide Felder `None`, und es entsteht keine Zeile.
- [ ] Ein Fehler im Vergleich ändert die Antwort von `syncBudgetMonth` nicht (werfende Speicherfunktion).
- [ ] `getBudgetMonth` ruft YNAB weiterhin nicht (der vorhandene Test bleibt grün) und schreibt keine Vergleichszeile.
- [ ] `carryoverDeviationHint`: bei gleichen Werten und bei `None` kein Text, bei Abweichung der Text mit beiden
      Beträgen (Client-Test unter .NET).
- [ ] Der Hinweis am Zu verteilen erscheint nur bei Abweichung und nie zusammen mit „YNAB-Stand von …“ (reine
      Funktion, Test unter .NET).
- [ ] Beide Hinweise stehen in der sekundären Textstufe ohne Rollenfarbe (`npm run guard:classes` und
      `guard:tokens` grün).
- [ ] Die Fixtures in `scripts/*.test.mjs` tragen die neuen Felder, ein Fall mit Abweichung ist ergänzt. Der
      Layout-Sweep prüft den Zustand „Zu verteilen mit Hinweis“ bei 412 px.
- [ ] Alle Werte für Verfügbar und Zu verteilen auf der Seite sind gegenüber vorher unverändert (vorhandene Tests
      grün).
- [ ] Alle Zahlen und Namen in Tests sind erfunden.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.
- [ ] Am 1. Januar 2027 nach dem Monatswechsel öffnet Roman Januar und Dezember. Jede Abweichung hat einen bekannten
      Grund, das Ergebnis steht in den Notes. [human-eye]

## Notes
- Deploy-Ziel 22.12.2026.
- Gegen `standards/frontend/styleguide.md` geprüft (2026-12-04): §2 Farbsemantik verlangt für eine neutrale
  Gegenüberstellung Textstufen statt Rollenfarben, Gelb hieße „braucht dich“. Vorbild ist der vorhandene Hinweis
  `detail-deviation` in `InspectorView.fs`. Keine Abweichung vom Styleguide. Der Hinweis „YNAB-Stand von …“ ist ein
  `StaleHint` mit „Neu laden“, die neuen Hinweise haben keine Aktion.
- Entschieden (Roman, 2026-12-04): Der Hinweis „BB rechnet: x“ wird ohne Skizze gebaut, als Text unter dem Wert, weil
  er mit der Umschaltung wieder entfällt. Das ist die ausdrückliche Abweichung von der Regel „Skizze als Vorlage“.
- Entschieden (Roman, 2026-12-04): Umgeschaltet wird, wenn jede Abweichung im Ein-Schritt-Rücktest und am 1. Januar
  einen bekannten Grund hat. Das betrifft die Umschaltung, nicht diese Task.
- Roman, 2026-12-04: Manche Buchung wird erst im Folgemonat kategorisiert, Ergebnisse und Monatsüberträge müssen
  trotzdem stimmen, wie in YNAB. Am 1. Januar ist das der Fall, auf den es ankommt.
- Neue Felder in Records aus `src/Shared/` brechen Playwright-Fixtures und ältere Clients erst zur Laufzeit
  (CLAUDE.md, Laufzeitfallen). Beide Felder sind deshalb `option`, die Fixtures ziehen im selben Schritt mit.
- Die Hinweise entfallen mit der Umschaltung auf BBs Werte (eigene Stufe im Januar, noch nicht verfeinert).
- Entschieden (Roman, 2026-12-05): BB zeigt als Zu verteilen eines vergangenen Monats dasselbe wie YNAB, also nur,
  was auch kein späterer Monat verbraucht hat (bei Roman meist 0). Anlass ist der Befund des Ein-Schritt-Rücktests:
  YNAB meldet `to_be_budgeted` abgeschlossener Monate als 0. Der Vergleich am Zu verteilen und der Hinweis „BB
  rechnet: x“ stellen BBs Wert in derselben Lesart neben YNABs. Die Formel liefert die Probe budgeting-t6w3b, diese
  Task wird danach nachgezogen (sie hängt über budgeting-f9m2x und budgeting-j5v7a ohnehin daran).
