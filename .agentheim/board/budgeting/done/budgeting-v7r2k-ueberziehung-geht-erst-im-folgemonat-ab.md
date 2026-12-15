---
id: budgeting-v7r2k
title: Zu verteilen wie YNAB, eine Überziehung im laufenden Monat geht erst im Folgemonat ab, dazu ein Hinweis unter „Zu verteilen“
status: done
type: bug
context: budgeting
created: 2026-12-15
completed:
depends_on: []
blocks: []
tags: [budget, zu-verteilen, kette, ueberziehung, uncategorized, ohne-ynab]
related_adrs: [0107]
related_research: [ynab-zu-verteilen-ueber-monatsgrenzen-2026-12-05]
prior_art: [budgeting-mz7gg, budgeting-xq9zb, budgeting-me13q]
---

## Why
Am 15.12. stand „Zu verteilen“ im Dezember auf genau 0, obwohl Geld frei war. Nachgerechnet auf einer Kopie der
Produktion: C(Dez) = 78,70 €, die Überziehungen im Dezember zusammen −215,91 € (eine Buchung ohne Kategorie −152,91 €
und zwei überzogene Kategorien −58 € und −5 €). Der Januar hat keine Zuweisungen und steht bei C(Jan) = −137,21 €.
BB zeigt den Dezember als min(C(Dez), max(0, C(L))) mit L = Januar, also 0. Roman kann im laufenden Monat nichts mehr
zuweisen und sieht das freie Geld nicht, auch nicht, um die Überziehungen damit zu decken.

Ursache: `bbChainEnd` (`src/Server/Budgeting/Domain.fs`) legt das Kettenende auf den Monat nach max(laufender Monat,
letzter Monat mit Eingaben). C(L) enthält damit schon den Abzug der Überziehung des laufenden Monats, und die Deckelung
in `toBeBudgetedByBb` drückt den laufenden Monat auf 0. Das war bewusst so (ADR 0107, Nachtrag Stufe 2, Punkt 6
„Lesart bleibt“, 2026-12-10). Roman hat am 2026-12-15 entschieden: die Regel unten samt beiden Hinweiszeilen und dem
Abzug im Folgemonat schon vor dem Monatswechsel (Modell und Abwägung im claude.ai-Artifact „Zu verteilen bei
Überziehung“; ADR 0107, Nachtrag 2026-12-15).

## What
**Regel** (ADR 0107, Nachtrag 2026-12-15). BBs Zu verteilen eines Monats nach dem Anker ist
Z(M) = min(C(M), max(0, K)) mit dem **Deckel** K = C(L) − O(H): C(L) der Stand am Kettenende BB (`bbChainEnd`,
unverändert), O(H) die **offene Überziehung**, also die Summe aller Verfügbar unter 0 im laufenden Monat H (zählende
Kategorien samt ausgeblendeten und gelöschten und „Uncategorized“, `overspentOf`). Nur O(H) fällt aus dem Deckel.
Überziehungen späterer Monate bleiben drin: dort gibt es keine Aktivität, ein Minus stammt aus einer Zuweisung unter
den Vortrag und wäre sonst Geld, das es nie gab. H kommt wie heute als Parameter (Berliner Kalendermonat). Die Kette
C, Startwerte, Kontrollsumme und die Rücktests gegen YNAB (`toBeBudgetedRow`, `chainMonthRows`) rechnen unverändert.

Folgen:
- Der laufende Monat zeigt sein freies Geld (Fall 15.12.: 78,70 € statt 0).
- Der Folgemonat zeigt den Abzug sofort (−137,21 €), wie YNABs API (Probe Stand 6 und 7).
- Eine Zuweisung in einem späteren Monat senkt frühere Monate weiter (50 € im Januar: Dezember 28,70 €).
- Am Ersten (00:00 Europe/Berlin) zählt die Überziehung des Vormonats voll im Deckel; der abgeschlossene Monat zeigt
  wieder YNABs Lesart (Fall 15.12. ohne Deckung: Dezember 0, Januar −137,21 €).
- Decken im abgeschlossenen Monat nach dem Ersten folgt der Kette: Verschieben von einer Kategorie mit Geld auf die
  überzogene oder Kategorisieren einer Buchung ohne Kategorie in eine Kategorie mit Geld macht O(Vormonat) kleiner und
  hebt Zu verteilen im laufenden Monat um den Betrag (der Vortrag der Quellkategorie sinkt um denselben Betrag).
  Zuweisen aus Zu verteilen im Vormonat hebt Zugewiesen und O gleich viel und lässt den laufenden Monat gleich.
  Keine Sonderregel nötig, der Test belegt es.

**Felder.** `BudgetMonth` (`src/Shared/Budgeting.fs`) bekommt zwei optionale Felder: Überziehung des Monats O(M)
und des Vormonats O(M−1), aus der Kette, `None` bis einschließlich des Ankermonats und ohne Kette. Der Client kann
sie nicht selbst rechnen: „Uncategorized“, ausgeblendete und gelöschte Kategorien fehlen im `BudgetMonth` (im Fall
oben fehlten 152,91 € von 215,91 €). Die Playwright-Fixtures in `scripts/*.test.mjs` werden im selben Schritt
mitgezogen.

**Zeilen unter „Zu verteilen“** (reine Funktion `toBeBudgetedNotes` im Client neben `ynabToBeBudgetedHint` in
`Components/Budget/Month.fs`, gedämpft wie „YNAB: x“, keine neue Farbe, Betrag ohne Vorzeichen über `moneyText`,
Monatsname ausgeschrieben ohne Jahr), höchstens zwei, in dieser Reihenfolge:
- laufender Monat H, wenn O(H−1) < 0: „215,91 € Überziehung aus November abgezogen“
- laufender Monat H, wenn O(H) < 0: „215,91 € überzogen, geht im Januar ab“
- Folgemonat H+1, wenn O(H) < 0: „215,91 € Überziehung aus Dezember abgezogen“
- abgeschlossene Monate und Monate ab H+2: keine Zeile.
Mit YNAB-Ziel folgt „YNAB: x“ darunter wie heute.

**Befehle.** Kein Befehl ohne YNAB-Ziel sperrt eine Zuweisung über Zu verteilen (`planAssign`, `planMove`,
`planAssignMany`; README: „Negatives Zu verteilen sperrt nichts“). Sie bekommen den neuen Wert über
`bbMonthOrStandWith` und lesen ihn nur für Vorschau (`planTargetApplication`), Bericht (`reportOf`) und die
Veraltet-Prüfung (`chosenLinesIfCurrent`). Im Client nutzen `Moves.missingAction` („Nur noch x zu verteilen“),
`distributeAction` (Knopf „Verteilen“) und Ausgleichen den neuen Wert.

**Stellen, die den Wert lesen**: Budget-Seite, Monatsübersicht und „Braucht dich“, Block „Zu verteilen“ mit
„Verteilen“, Kategorie-Picker (`pickerFiguresWith`), Übersicht „Zu tun“, die Befehle ohne YNAB-Ziel. Achtung:
`ChainEndToBeBudgeted` gibt es zweimal (`RunningChain` und `AnchorDerivation`), nur der erste ist betroffen.

## Acceptance criteria
- [ ] Regressionstest auf der Domain-Ebene, vor dem Fix rot (kaputt-Szenario): GIVEN Anker, laufender Monat mit
      C = 78,70 €, eine Buchung ohne Kategorie −152,91 €, zwei überzogene Kategorien −58 € und −5 €, Folgemonat ohne
      Eingaben, WHEN BBs Zu verteilen gelesen wird, THEN laufender Monat 78,70 € (vor dem Fix 0), Folgemonat
      −137,21 €. Kommentar nennt den Bug (Überziehung des laufenden Monats drückte ihn über das Kettenende auf 0).
      Testdaten ohne echte Namen.
- [ ] Nach dem Fix: im selben Aufbau 50 € im Folgemonat zugewiesen ergibt laufend 28,70 €, Folgemonat −187,21 €.
- [ ] Intakt, grün vor und nach dem Fix: ohne Überziehung, laufender Monat C = 100 €, Folgemonat leer: beide zeigen
      100 €; 60 € im Folgemonat zugewiesen: beide 40 €.
- [ ] Intakt, grün vor und nach dem Fix: derselbe Aufbau wie der Regressionstest mit „heute“ am 1. des Folgemonats:
      Vormonat 0, laufender Monat −137,21 €.
- [ ] Decken nach dem Ersten (Roman, 2026-12-15), „heute“ am 3. des Folgemonats im Aufbau des Regressionstests, dazu
      im Vormonat eine Kategorie mit 200 € Verfügbar: (1) 63 € von ihr auf die zwei überzogenen Kategorien
      verschoben ergibt im laufenden Monat Zu verteilen −74,21 € (+63) und ihren Vortrag 137 € (−63); (2) die
      Buchung ohne Kategorie in sie kategorisiert ergibt −137,21 + 152,91 = 15,70 € und Vortrag 47,09 €; (3) 63 € aus
      Zu verteilen im Vormonat auf die überzogenen Kategorien zugewiesen lässt den laufenden Monat bei −137,21 €.
- [ ] Intakt, grün vor und nach dem Fix: Probe-Stand 8 (Minus im laufenden Monat durch Zuweisung, Plus im
      Folgemonat): Vormonat 218,50 €, laufend −231,50 €, Folgemonat 218,50 €.
- [ ] Intakt, grün vor und nach dem Fix: Minus im Folgemonat aus einer Zuweisung unter den Vortrag (Vortrag 20 €,
      −100 € zugewiesen) erhöht den Deckel nicht: Folgemonat zeigt 20 €.
- [ ] Kontrollsumme, Ein-Schritt- und Ketten-Rücktest und laufender Vergleich: bestehende Tests unverändert grün;
      das Outcome nennt, dass `toBeBudgetedRow` und `chainMonthRows` bei YNABs Lesart bleiben.
- [ ] Handler-Test über `bbMonthWith`: Fall oben liefert im laufenden Monat 78,70 € und die Überziehung −215,91 €,
      im Folgemonat −137,21 € und als Überziehung des Vormonats −215,91 €.
- [ ] Befehl ohne YNAB-Ziel (Zuweisen über `CommandHandlers.OnlyInBb`): im Fall oben gehen 70 € auf eine nicht
      überzogene Kategorie durch, danach zeigt der laufende Monat 8,70 €; 80 € gehen ebenfalls durch (BB sperrt
      nicht), danach −1,30 € im roten Block.
- [ ] `toBeBudgetedNotes` mit Tests unter .NET: offene Überziehung im laufenden Monat ergibt „… überzogen, geht im
      <Folgemonat> ab“; Überziehung des Vormonats ergibt im laufenden und im Folgemonat „… Überziehung aus <Monat>
      abgezogen“; beides zusammen zwei Zeilen in dieser Reihenfolge; ohne Überziehung, im abgeschlossenen Monat, ab
      H+2 und bei `None` keine Zeile; Dezember ergibt „Januar“ und im Januar „aus Dezember“ über den Jahreswechsel.
- [ ] Die neuen Felder sind optional; Fixtures in `scripts/*.test.mjs` sind mitgezogen,
      `scripts/remoting-roundtrip.test.mjs` bleibt grün.
- [ ] Die Zeilen stehen am PC und am Handy (412 px) unter dem Betrag, ohne „Verteilen“ zu verschieben oder
      abzuschneiden; `npm run test:sweeps` bleibt grün, der bestehende Zustand mit Budget-Kopf ist um den Fall mit
      zwei Zeilen erweitert (kein neuer Zustand).
- [ ] Die Zeilen wirken ruhig neben dem grünen und dem roten Block und fallen trotzdem auf. [human-eye]
- [ ] README budgeting nachgezogen: **Zu verteilen**, **YNABs Lesart**, **Kettenende**, **Kette ab dem Anker**,
      neue Begriffe **Offene Überziehung** und **Deckel**; Gate `npm run check:readme-delta` endet mit Exit 0.
- [ ] Doc-Kommentar von `monthOfChain` („senken … schon im laufenden Monat“) ist nachgezogen.
- [ ] Das Outcome listet jede Aufrufstelle von `toBeBudgetedByBb`, `monthOfChain` und `RunningChain.ChainEndToBeBudgeted`
      und belegt je Stelle, dass sie den neuen Wert bekommt oder bewusst bei YNABs Lesart bleibt.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Nachgerechnet am 2026-12-15 mit BBs eigener `bbMonthWith` auf einer lesenden Kopie der Produktions-DB (Kopie danach
  gelöscht). Im Repo stehen nur die Beträge, keine Payees.
- Modell mit Invarianten und Beispielen (tactical-modeler über den Orchestrator, Beispiele vom Conductor nachgerechnet)
  im Artifact „Zu verteilen bei Überziehung“ (https://claude.ai/artifact/UaSKchHcFLCSwbMBXK1Vtk); Worker und Verifier
  brauchen es nicht, die Task trägt alles.
- Sprache für das README-Delta: **Offene Überziehung**: O(H), die Summe aller Verfügbar unter 0 im laufenden Monat
  (zählende Kategorien samt ausgeblendeten und gelöschten und „Uncategorized“), geht erst am Ersten des Folgemonats ab
  (00:00 Europe/Berlin) und zählt bis dahin nicht im **Deckel**. **Deckel**: K = C(L) − O(H); kein Monat mit
  C(M) ≥ 0 zeigt mehr Zu verteilen als max(0, K). Die Rücktests behalten YNABs Lesart mit C(L).
- Nach dem work-Lauf ein Punkt in die Prüfliste: Hinweiszeilen am Handy und am PC mit echter Überziehung ansehen.

## Outcome

BBs Zu verteilen eines Monats nach dem Anker ist jetzt min(C(M), max(0, K)) mit dem Deckel K = C(L) − O(H) (ADR 0107, Nachtrag 2026-12-15). Die offene Überziehung des laufenden Monats H zählt bis zum Ersten nicht im Deckel, Überziehungen späterer Monate zählen weiter. Kette C, Kettenende BB, Startwerte und Kontrollsumme sind unverändert.

**Code**
- `src/Server/Budgeting/Domain.fs`: `RunningChain.CurrentMonth` (neu, aus `runningChain`), `openOverspent` (privat, O(H) aus dem Stand von H oder dem Ankermonat, 0 vor dem Anker), `toBeBudgetedByBb` mit `atEnd - openOverspent chain`, neu `overspentByBb` (O(M), O(M−1)), Doc-Kommentar von `monthOfChain` nachgezogen („senken … schon im laufenden Monat“ ersetzt).
- `src/Server/Budgeting/QueryHandlers.fs`: `bbMonthWith` liefert `BbChainMonth` (`ChainMonth`, `MonthOverspent`, `PreviousMonthOverspent`); `withOverspent` trägt beide Werte in den Monat der Seite (`pageWithYnab`, `budgetMonthWithoutYnab`).
- `src/Shared/Budgeting.fs`: `BudgetMonth.MonthOverspent` und `PreviousMonthOverspent` (beide `Money option`, `None` bis einschließlich Ankermonat und ohne Kette); `monthNameOf` öffentlich.
- `src/Client/Components/Budget/Month.fs`: reine Funktion `toBeBudgetedNotes currentMonth month` (höchstens zwei Zeilen, Betrag ohne Vorzeichen über `moneyText`, Monatsname ohne Jahr, Jahreswechsel über `shiftedMonth`). `MonthView.assignFigure` rendert sie als `budget-to-be-budgeted-note` in `ListRoles.secondary` über „YNAB: x“.
- Fixtures: alle `BudgetMonth`-Fixtures in `scripts/*.test.mjs` und `src/Tests/*.fs` mit den zwei neuen Feldern; `scripts/layout-states.mjs` erweitert den bestehenden Zustand `budget-kopf-bb-rechnet` um beide Zeilen (kein neuer Zustand).

**Tests** (Regressionstest rot vor dem Fix gezeigt: Domain-Rechnung auf `atEnd` zurückgesetzt, dann waren „Überziehung im laufenden Monat …“ und „… 50 € im Folgemonat …“ in `BudgetRunningComparisonTests` und die drei Handler-Tests in `BudgetWithoutYnabTests` rot, die Intakt-Fälle grün)
- `src/Tests/BudgetRunningComparisonTests.fs` (Domain): Regression 78,70 € / −137,21 € samt `overspentByBb`; 50 € im Folgemonat (28,70 € / −187,21 €); ohne Überziehung 100/100 und 40/40; am Ersten 0 / −137,21 €; Decken nach dem Ersten (1) −74,21 € und Vortrag 137 €, (2) 15,70 € und Vortrag 47,09 €, (3) −137,21 €; Probe-Stand 8 (218,50 / −231,50 / 218,50); Minus aus Zuweisung unter den Vortrag (20 €). Der bestehende Fall „Überzieht K im laufenden Dezember um 150 …“ hielt die alte Regel fest (November 0); er ist auf die neue Regel umgestellt (November 100 €, mit Soll im Januar 70 €).
- `src/Tests/BudgetWithoutYnabTests.fs` (Handler): `bbMonthWith` im Fall oben (Dezember 78,70 € und −215,91 €, Januar −137,21 € und Vormonat −215,91 €, dazu die Felder auf der Seite); Befehl über `CommandHandlers.OnlyInBb`: 70 € auf eine nicht überzogene Kategorie ergibt 8,70 €, 80 € gehen ebenfalls durch und ergeben −1,30 €. Der Fall „Kriterium 9 (Lesart bleibt)“ ist auf die neue Regel umgestellt (laufender Monat 100 €, Folgemonat 92,05 €).
- `src/Tests/BudgetMonthSyncClientTests.fs` (Client unter .NET): fünf Fälle für `toBeBudgetedNotes` (offene Überziehung, Vormonat im laufenden und im Folgemonat, beide Zeilen in Reihenfolge, keine Zeile ohne Überziehung / abgeschlossen / H+2 / `None`, Jahreswechsel Dezember/Januar).
- Kontrollsumme, Ein-Schritt- und Ketten-Rücktest und laufender Vergleich: bestehende Tests unverändert grün. `toBeBudgetedRow` und `chainMonthRows` bleiben bei YNABs Lesart mit C(L).

**Aufrufstellen**
- `toBeBudgetedByBb`: einziger Produktionsaufrufer `Domain.monthOfChain` (neuer Wert). Sonst nur Tests.
- `monthOfChain`: einziger Aufrufer `QueryHandlers.bbMonthWith`. Darüber bekommen den neuen Wert: `bbMonthOrStandWith` (alle Befehle ohne YNAB-Ziel über `CommandHandlers.OnlyInBb`: `planAssign`, `planMove`, `planAssignMany`, Vorschau `planTargetApplication`, Bericht `reportOf`, Veraltet-Prüfung `chosenLinesIfCurrent`; dazu Targets prüfen über `bbTargetCheckPortWith`), `pageWithYnab` (Lesen `budgetMonthWithChain` und Nachziehen), `budgetMonthWithoutYnab`, `pickerFiguresWith` (Kategorie-Picker, Deaktivieren, Umschalten auf „ohne YNAB“; alle drei Aufrufer in `Api.fs` geben den Berliner laufenden Monat als `CurrentMonth`). Im Client lesen Budget-Seite, Monatsübersicht/„Braucht dich“, Block „Zu verteilen“ mit „Verteilen“ (`distributeAction`), `Moves.missingAction`, Ausgleichen und Übersicht „Zu tun“ `BudgetMonth.ToBeBudgeted`, also den neuen Wert.
- `RunningChain.ChainEndToBeBudgeted`: `toBeBudgetedByBb` (neuer Wert, minus O(H)) und `runningComparison` → `chainMonthRows` (bleibt bewusst bei YNABs Lesart mit C(L), Vergleich mit YNAB). `AnchorDerivation.ChainEndToBeBudgeted` ist nicht berührt.

**Anzeige**: Screenshots von `budget-kopf-bb-rechnet` bei 412, 1024 und 1440 px (`/private/tmp/claude-501/s/303066063834/scratchpad/shots/kopf-412.png`, `kopf-1024.png`, `kopf-1440.png`): beide Zeilen stehen unter dem Block über „YNAB: x“, „Verteilen“ bleibt an seiner Stelle und wird nicht abgeschnitten. Ob die Zeilen ruhig genug wirken, bleibt Romans Urteil (human-eye, Punkt für die Prüfliste).

**Gate**: `./verify.sh` endet mit `VERIFY: PASS` (dotnet 7430 grün, node 469 grün). `npm run test:sweeps` grün (58/58). `npm run check:readme-delta -- --bc budgeting` mit dem README_DELTA endet mit Exit 0, „Ganz nachlesen: keine Einträge“.
