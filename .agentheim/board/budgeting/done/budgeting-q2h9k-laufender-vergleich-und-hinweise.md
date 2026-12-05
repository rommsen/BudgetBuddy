---
id: budgeting-q2h9k
title: "Laufender Vergleich beim Nachziehen: BBs Vortrag und Zu verteilen gegen YNAB, die Abweichung steht im Kategorie-Detail und am Zu verteilen"
status: done
type: feature
context: budgeting
created: 2026-12-04
completed:
depends_on: [budgeting-f9m2x, budgeting-j5v7a, design-system-001]
blocks: []
tags: [etappe-4, ohne-ynab, vortrag, zu-verteilen, parallelrechnung, abweichung, budget-seite]
related_adrs: [0101, 0106, 0107]
related_research: [ynab-zu-verteilen-ueber-monatsgrenzen-2026-12-05]
prior_art: [budgeting-m5pqn, budgeting-ffjk9, budgeting-m1bce, budgeting-k5q2w]
---

## Why
Etappe 4 Punkt 1 verlangt die Abweichung sichtbar (ADR 0106, ADR 0107 Punkt 5). Der erste echte Monatswechsel mit
eigener Rechnung ist der 1. Januar 2027. An dem Tag muss Roman auf der Budget-Seite sehen, ob BBs Vortrag und Zu
verteilen zu YNAB passen. Vorbild ist der Hinweis „Abweichung Kassenbuch/YNAB“ im Kategorie-Detail.

## What
- **BBs Kette ab dem Anker** (reine Funktion in `Domain.fs`, aufgerufen von Nachziehen und Lesen): Startwert ist
  `balanceOfAnchor` des jüngsten Ankers mit den heutigen Summen (budgeting-j5v7a), damit eine Buchung, die nach dem
  Lesen des Ankers kategorisiert oder gebucht wurde, sofort mitzählt. Danach `chainMonths` mit BBs Eingaben bis zum
  **Kettenende BB**: der Monat nach max(laufender Monat, P_BB), P_BB = der letzte Monat mit BB-Eingaben (Soll ≠ 0,
  Kassenbuch-Aktivität, Zuflüsse oder Unkategorisiertes). Die Kette rechnet damit immer mindestens einen Schritt über
  den laufenden Monat hinaus, sonst fehlten im Kettenende die Überziehungen des laufenden Monats. Das Monatsfenster aus
  YNAB (`ynab_month_window`) zählt nicht: Nach dem Begriff „Kettenende“ in budgeting-f9m2x ist jedes L ≥ P+1 gleich,
  und die Regel gilt auch nach dem Ende von YNAB.
- **BBs Zu verteilen in YNABs Lesart** für einen Monat M nach dem Ankermonat:
  `toBeBudgetedAsReported C_BB(Kettenende) C_BB(M)` (budgeting-f9m2x). Der laufende Monat und jeder Monat mit
  C_BB(M) < 0 zeigen damit C_BB(M), ein vergangener Monat im Plus den Wert gedeckelt durch das Kettenende.
- Server: nach erfolgreichem `observeIfDueWith` in `QueryHandlers.syncMonthWithLedger` rechnet BB die Kette und
  vergleicht mit `compareMonth` (Kettenende C_BB) gegen den frischen YNAB-Stand des Monats. Zeilen der Art `laufend`
  in `budget_balance_comparisons`: Vortrag je Kategorie, Zu verteilen in YNABs Lesart und je Monat `control-sum`
  (`controlSumGap` gegen C_BB(M), wie in budgeting-f9m2x). Fehler gehen nur ins Log.
- Das Lesen (`budgetMonthWith`) rechnet BBs Werte mit und setzt `BudgetCategory.CarryoverByBb` und
  `BudgetMonth.ToBeBudgetedByBb` (BBs Zu verteilen in YNABs Lesart) in `src/Shared/Budgeting.fs`, beide `option` nach
  dem Muster von `ActivityInYnab`. Es schreibt nichts und ruft YNAB nicht. Für Monate bis einschließlich des
  Ankermonats und ohne Anker sind beide `None`.
- **Neu lesen nach einer Zuweisung in einem späteren Monat:** Eine Zuweisung in Monat N senkt YNABs Wert jedes früheren
  Monats mit C(M) > max(0, C(L)). BBs Werte rechnet das Lesen jedes Mal neu, da ist nichts zu tun. YNABs Stand eines
  früheren Monats bliebe aber bis zu 60 Sekunden alt, und der Hinweis zeigte kurz eine falsche Abweichung. Deshalb
  markiert ein Budget-Befehl auf N die Stände aller anderen Monate als veraltet, nicht nur die nach N
  (`Persistence.markMonthsAfterStaleOn` wird zu einer Markierung aller Monate außer N, Name nach der neuen Bedeutung).
  Das kostet beim nächsten Öffnen eines solchen Monats einen `FetchMonth` beim Nachziehen. Die eigentliche Absicherung
  bleibt die 60-Sekunden-Regel (`Domain.monthSyncDue`): YNABs Werte früherer Monate ändern sich auch ohne Budget-Befehl,
  etwa durch eine importierte Buchung mit Überziehung im laufenden Monat.
- Client:
  - reine Funktion `carryoverDeviationHint` neben `Inspector.categoryDeviationHint`, Text „Vortrag BB: x, YNAB: y“
    unter dem vorhandenen Hinweis „Kassenbuch: x, YNAB: y“, gebaut wie dieser (`Html.p` mit `ListRoles.secondary`,
    eigene `data-testid`), ohne Bewertung und ohne Rollenfarbe,
  - reine Funktion für den Hinweis am Zu verteilen: unter „Zu verteilen“ im Kopf der Text „BB rechnet: x“ in derselben
    sekundären Textstufe, nur bei Abweichung, also wenn `ToBeBudgetedByBb` um 10 Milliunits oder mehr vom gezeigten
    Zu verteilen abweicht. Steht dort der Hinweis „YNAB-Stand von …“ (gescheitertes Nachziehen), erscheint „BB rechnet:
    x“ nicht: Der Vergleich liefe dann gegen einen alten Stand, und zwei Hinweise übereinander gibt es nicht.
- Die Seite zeigt weiter die heutigen Werte für Verfügbar und Zu verteilen (ADR 0101 Punkt 4). YNABs Lesart für die
  Anzeige selbst gilt erst mit der Umschaltung; bis dahin steht sie nur im Hinweis und im Vergleich.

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
- [ ] Zu verteilen in YNABs Lesart (Handler-Test, erfundene Zahlen): GIVEN Anker Oktober mit C = 300, im November
      Soll 200, im Dezember (laufend) Soll 140, YNAB meldet den November mit 0, THEN ist `ToBeBudgetedByBb` des
      Novembers 0 und die Zeile für Zu verteilen gleich. Ohne die Zuweisung im Dezember ist `ToBeBudgetedByBb` des
      Novembers 100.
- [ ] Kettenende über den laufenden Monat hinaus: GIVEN der November endet mit C = 100, im Dezember (laufend) ist K um
      150 überzogen und nichts zugewiesen, THEN ist `ToBeBudgetedByBb` des Novembers 0 (Kettenende −50). Mit einem Soll
      von 30 im Januar ist das Kettenende der Februar und der Wert bleibt 0 (Domain-Test, Gegenprobe: ein Kettenende im
      laufenden Monat ergäbe 100).
- [ ] Neu lesen: GIVEN der YNAB-Stand des Novembers ist frisch, WHEN ein Zuweisen im Dezember festgehalten wird, THEN
      ist der Stand des Novembers als veraltet markiert und das nächste Nachziehen des Novembers liest YNAB
      (Handler-Test). Die Stände nach dem Dezember werden weiter markiert, der Stand des Dezembers selbst nicht.
- [ ] Ohne Anker tragen beide Felder `None`, und es entsteht keine Zeile.
- [ ] Ein Fehler im Vergleich ändert die Antwort von `syncBudgetMonth` nicht (werfende Speicherfunktion).
- [ ] `getBudgetMonth` ruft YNAB weiterhin nicht (der vorhandene Test bleibt grün) und schreibt keine Vergleichszeile.
- [ ] `carryoverDeviationHint`: bei gleichen Werten und bei `None` kein Text, bei Abweichung der Text mit beiden
      Beträgen (Client-Test unter .NET).
- [ ] Der Hinweis am Zu verteilen erscheint nur bei einer Abweichung von 10 Milliunits oder mehr und nie zusammen mit
      „YNAB-Stand von …“ (reine Funktion, Test unter .NET).
- [ ] Beide Hinweise stehen in der sekundären Textstufe ohne Rollenfarbe (`npm run guard:classes` und
      `guard:tokens` grün).
- [ ] Die Fixtures in `scripts/*.test.mjs` tragen die neuen Felder, ein Fall mit Abweichung ist ergänzt. Der
      Layout-Sweep prüft den Zustand „Zu verteilen mit Hinweis“ bei 412 px.
- [ ] Alle Werte für Verfügbar und Zu verteilen auf der Seite sind gegenüber vorher unverändert (vorhandene Tests
      grün).
- [ ] Der Live-Anschluss jedes Ports ist benannt und per Verhalten belegt (Test-Doktrin Punkt 3).
- [ ] Alle Zahlen und Namen in Tests sind erfunden.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.
- [ ] Am 1. Januar 2027 nach dem Monatswechsel öffnet Roman Januar und Dezember. Jede Abweichung hat einen bekannten
      Grund, das Ergebnis steht in den Notes. [human-eye]

- [ ] GIVEN eine Buchung im Kassenbuch mit Datum im Monat nach dem laufenden, WHEN der laufende Vergleich rechnet,
      THEN zählt sie als Eingabe ihres Monats, die Kette rechnet bis einen Monat dahinter, und es entsteht kein
      Fehler (Handler-Test, erfundene Daten).

## Notes
- Deploy-Ziel 22.12.2026.
- **Stand nach der Probe budgeting-t6w3b** (Bericht `research/ynab-zu-verteilen-ueber-monatsgrenzen-2026-12-05.md`,
  Abschnitt „Was sich in den Tasks ändert“): übernommen sind BBs Zu verteilen eines vergangenen Monats nach der Formel
  min(C(M), max(0, C(L))), der Vergleich und der Hinweis „BB rechnet: x“ in dieser Lesart und das Neulesen früherer
  Monate nach einer Zuweisung. Genauer als der Bericht: L ist für BB der Monat nach max(laufender Monat, letzter Monat
  mit BB-Eingaben), damit die Überziehungen des laufenden Monats im Kettenende stehen; der Bericht sagt nur „der
  letzte Monat, den BB führt“. Die Markierung „veraltet“ geht über alle anderen Monate statt nur die früheren, weil
  das einfacher ist und nur beim Öffnen eines Monats einen Aufruf kostet.
- Offen: ob das Kassenbuch Buchungen mit Datum in der Zukunft haben kann. Sie verschieben P_BB und damit das
  Kettenende. Das Kettenende bleibt dann richtig, solange YNAB dieselbe Buchung im selben Monat führt; eine Abweichung
  zeigt der Vergleich.
- Gegen `standards/frontend/styleguide.md` geprüft (2026-12-04, Form nach der Probe unverändert): §2 Farbsemantik
  verlangt für eine neutrale Gegenüberstellung Textstufen statt Rollenfarben, Gelb hieße „braucht dich“. Vorbild ist
  der vorhandene Hinweis `detail-deviation` in `InspectorView.fs`. Keine Abweichung vom Styleguide. Der Hinweis
  „YNAB-Stand von …“ ist ein `StaleHint` mit „Neu laden“, die neuen Hinweise haben keine Aktion. Die Probe ändert nur
  den Wert, der im Hinweis steht.
- Entschieden (Roman, 2026-12-04): Der Hinweis „BB rechnet: x“ wird ohne Skizze gebaut, als Text unter dem Wert, weil
  er mit der Umschaltung wieder entfällt. Das ist die ausdrückliche Abweichung von der Regel „Skizze als Vorlage“.
- Entschieden (Roman, 2026-12-04): Umgeschaltet wird, wenn jede Abweichung im Ein-Schritt-Rücktest und am 1. Januar
  einen bekannten Grund hat. Das betrifft die Umschaltung, nicht diese Task.
- Roman, 2026-12-04: Manche Buchung wird erst im Folgemonat kategorisiert, Ergebnisse und Monatsüberträge müssen
  trotzdem stimmen, wie in YNAB. Am 1. Januar ist das der Fall, auf den es ankommt.
- Neue Felder in Records aus `src/Shared/` brechen Playwright-Fixtures und ältere Clients erst zur Laufzeit
  (CLAUDE.md, Laufzeitfallen). Beide Felder sind deshalb `option`, die Fixtures ziehen im selben Schritt mit.
- Die Hinweise entfallen mit der Umschaltung auf BBs Werte (eigene Stufe im Januar, noch nicht verfeinert).
- README-Delta (CLAUDE.md, Abschnitt README-Deltas): Ab dieser Task liest der laufende Vergleich den Anker
  (`balanceOfAnchor` hat dann einen Aufrufer in der Produktion); den Satz dazu aus budgeting-j5v7a nachziehen. Der
  Bullet **Veralteter YNAB-Stand** ändert sich (alle anderen Monate statt nur die nach M). Die Budget-Seite zeigt
  weiter die Werte nach ADR 0101, YNABs Lesart steht nur im Hinweis.
- Entschieden (Roman, 2026-12-05): BB zeigt als Zu verteilen eines vergangenen Monats dasselbe wie YNAB. Anlass ist der
  Befund des Ein-Schritt-Rücktests: YNAB meldet `to_be_budgeted` abgeschlossener Monate als 0. Die Formel hat die Probe
  budgeting-t6w3b geliefert (siehe oben).
- Entschieden (Roman, 2026-12-05): Ein Budget-Befehl auf einem Monat markiert die YNAB-Stände aller anderen Monate
  als veraltet. Beim nächsten Öffnen liest BB einen solchen Monat einmal neu.
- Roman, 2026-12-05: Buchungen mit Datum in der Zukunft kommen im Kassenbuch nicht vor. Die Frage oben ist damit
  beantwortet. Taucht doch eine auf, zählt sie als Eingabe ihres Monats und verschiebt das Kettenende BB; dafür
  steht ein Kriterium in dieser Task (Handler-Test mit einer Buchung im Folgemonat des laufenden Monats: die Kette
  rechnet bis einen Monat dahinter, kein Fehler).
- Stand nach dem Bau von budgeting-j5v7a (geprüft 2026-12-05): Den jüngsten Anker liest
  `Persistence.loadLatestAnchorWith`, die heutigen Summen für `balanceOfAnchor` liefert
  `QueryHandlers.anchorTotalsWith` (bisher nur vom Anker-Lauf aufgerufen). Alle im What genannten Funktionen stehen
  unter diesen Namen auf `main`. UI-Task, hängt deshalb an design-system-001 (Styleguide-Gate).

## Outcome

BB rechnet Vortrag und Zu verteilen ab dem jüngsten Anker selbst und vergleicht beim Nachziehen gegen YNAB. Die Seite zeigt weiter die Werte nach ADR 0101, BBs Werte stehen nur in zwei Hinweisen.

**Domäne** (`src/Server/Budgeting/Domain.fs`, Abschnitt „Laufender Vergleich ab dem Anker“): `RunningComparisonKind` („laufend“), `runningChainMonths` (A+1 bis zwölf Monate nach max(laufend, gezeigt)), `bbChainEnd` (Monat nach max(laufender Monat, P_BB); P_BB: Soll ≠ 0, Kassenbuch-Aktivität, Zuflüsse oder Unkategorisiertes), `RunningChain` und `runningChain` (Start `balanceOfAnchor`, dann `chainMonths` bis zum späteren von Kettenende und gezeigtem Monat, fehlende Monate ohne Eingaben), `toBeBudgetedByBb` (`toBeBudgetedAsReported` C_BB(L) C_BB(M)), `carryoverByBb`, `withRunningChain` (trägt beide Felder in den Monat der Seite ein) und `runningComparison`. Neu `inputsOfBbMonthFor` (Inflow-Id und `internal`-Ids als Parameter); `inputsOfBbMonth` des Ketten-Rücktests ruft sie jetzt auf, Verhalten unverändert.

**Server** (`src/Server/Budgeting/QueryHandlers.fs`): Port `RunningChainPort` (Anker, heutige Summen, BBs Eingaben, Vergleichszeilen speichern), `RunningChainSource` (Port und laufender Monat), `loadRunningChain`, `runningChainPortWith connect ledger`. `budgetMonthWithChain` und `syncMonthWithChain` sind die neuen Wege; `budgetMonthWithLedger`, `budgetMonthWith` und `syncMonthWithLedger` rufen sie ohne Kette auf (Tests unverändert). `budgetMonth` und `syncMonth` nehmen die Quelle als Parameter. Das Lesen rechnet die Kette nach bestem Bemühen (Fehler ins Log, Felder `None`), schreibt nichts und ruft YNAB nicht. Das Nachziehen rechnet nach `MonthObserved` die Kette einmal, ersetzt die Zeilen `laufend` des Monats und trägt BBs Werte in `MonthChanged` ein; jeder Fehler und jede Ausnahme dabei geht nur ins Log. `src/Server/Budgeting/Persistence.fs`: `markMonthsAfterStaleOn` heißt jetzt `markOtherMonthsStaleOn` und markiert alle Monate außer M (`month <> @month`). `src/Server/Api.fs`: `liveRunningChainPort` (`runningChainPortWith Persistence.getConnection liveLedgerInputPort`), `budgetMonthFor` und `syncBudgetMonthFor` haben den Parameter `chain`, `budgetApiWith` übergibt `Some { Port = liveRunningChainPort; CurrentMonth = currentMonthKey (today ()) }` (Berliner Monat).

**Shared** (`src/Shared/Budgeting.fs`): `BudgetCategory.CarryoverByBb: Money option`, `BudgetMonth.ToBeBudgetedByBb: Money option`. Alle Record-Konstruktionen in den Tests und die Fixtures in `scripts/*.test.mjs` und `scripts/layout-states.mjs` tragen die Felder.

**Client**: `Inspector.carryoverDeviationHint` und im Detail (`InspectorView.detailTotal`) der Hinweis unter „Kassenbuch: x, YNAB: y“ (`Html.p`, `ListRoles.secondary`, `detail-carryover-deviation`). `Month.bbToBeBudgetedHint` (Abweichung ≥ 0,01 €, nie mit „YNAB-Stand von …“) und in `MonthView.assignFigure` unter Zu verteilen der Text (`ListRoles.secondary whitespace-nowrap`, `budget-to-be-budgeted-by-bb`); der Wrapper ist dafür `flex flex-col items-end`.

**Tests**: `src/Tests/BudgetRunningComparisonTests.fs` (neu, 14 Fälle: 7 Domain, 7 Handler mit eigener In-Memory-DB, `runningChainPortWith` mit Fake-Kassenbuch und Fake-YNAB). Je Kriterium: Vortrag −20/0/5 (gleich, abweichend mit „Abweichung Vortrag=-5000“); offene Rückschreibung (Domain, `runningComparison`, Ursache `OpenWriteBack`, „Abweichung Zugewiesen“ 5000); nachträglich kategorisiert (K, Uncategorized und Zu verteilen gleich, ein Anker); Zu verteilen in YNABs Lesart (November 0 mit Dezember-Soll 140, sonst 100); Kettenende über den laufenden Monat (−50, mit Januar-Soll Februar und −80, November 0); Buchung im Folgemonat des laufenden (50 statt 100, kein Fehler); ohne Anker und im Ankermonat `None` und keine Zeile; werfende und scheiternde Speicherfunktion und werfender Anker ändern die Antwort nicht; `getBudgetMonth` ohne YNAB-Aufruf und ohne Zeile, Verfügbar und Zu verteilen aus dem Stand. `BudgetMonthSyncTests`: der Test „Ein Zuweisen in M markiert …“ prüft jetzt M-1, M+1, M+2 veraltet, M aktuell und je ein `FetchMonth` für M-1 und M+1. `BudgetMonthSyncClientTests`: 3 Fälle für beide Hinweise (Grenze 9/10 Milliunits, nie mit „YNAB-Stand von …“, Vortrag gleich/abweichend/`None`). Layout-Sweep: neue Zustände `budget-kopf-bb-rechnet` (mit `oneRow: budgetHeadRow`) und `budget-detail-vortrag-bb`, je 412 px und 1440 px, mit `mockBudgetByBb` als Fixture mit Abweichung.

**Live-Anschluss (Test-Doktrin Punkt 3)**: `runningChainPortWith` belegen die Handler-Tests per Verhalten. `Api.liveRunningChainPort`, die Übergabe `Some { Port = liveRunningChainPort; CurrentMonth = … (today ()) }`, `budgetMonthFor … (runningChain ())`, `syncBudgetMonthFor … (runningChain ())`, `QueryHandlers.budgetMonth chain` und `QueryHandlers.syncMonth chain` prüft `findMissingApiWirings` mit acht Gegenbeweisen (`StructureGuardTests.fs`). Grund: ein Verhaltenstest über `budgetApiWith` bräuchte einen Anker in der geteilten Test-DB, der dort für alle Tests der jüngste Anker wäre.

**Gegenproben** (von Hand, danach zurückgesetzt): `bbChainEnd` ohne `nextMonthKey` → 4 Tests rot (Domain-Kettenende, Folgemonat-Buchung u. a.). `markOtherMonthsStaleOn` mit `month > @month` → „Ein Zuweisen in M markiert M-1 …“ rot. `balanceOfAnchor anchor anchor.Totals` statt heutiger Summen → „Nachträglich kategorisiert …“ rot. `bbToBeBudgetedHint` ohne Prüfung auf „YNAB-Stand von …“ → „nie zusammen mit …“ rot. Laufender Vergleich nicht gespeichert → 5 Handler-Tests rot.

**Gate**: `./verify.sh` → `VERIFY: PASS` (dotnet 6275 grün, 17 opt-in übersprungen, node 462 grün), erster Lauf, ohne Wiederholung. README-Delta: `npm run check:readme-delta -- --bc budgeting` Exit 0, „Ganz nachlesen: keine Einträge“. Nachgezogen sind die Bullets **Nachziehen**, **Veralteter YNAB-Stand**, **YNABs Lesart**, **Kettenende**, **Startwert aus dem Anker** (Satz aus budgeting-j5v7a) und das Ereignis **BudgetAnchoredFromYnab**.

**Sichtbare Änderungen (für die Prüfliste)**:
1. Route `/budget`, Handy 412 px und PC 1440 px: unter „Zu verteilen“ im Kopf steht „BB rechnet: x“ in grauer Sekundärschrift, rechtsbündig, nur wenn BBs Zu verteilen (YNABs Lesart) um 1 Cent oder mehr abweicht und kein „YNAB-Stand von …“ steht. Sichtbar erst mit einem Anker (der Anker-Lauf hängt täglich einen an) und für Monate nach dem Ankermonat. Screenshots: /private/tmp/claude-501/s/681002595153/scratchpad/q2h9k/budget-kopf-bb-rechnet-412.png, /private/tmp/claude-501/s/681002595153/scratchpad/q2h9k/budget-kopf-bb-rechnet-1440.png (mit Fixture-Daten). Frage zum Eindruck: steht der Hinweis unter dem roten Knopf „Ausgleichen ›“ ruhig genug?
2. Route `/budget`, Kategorie öffnen, Tab „Buchungen“, unter „Summe“ (Handy im Sheet, PC im Panel): „Vortrag BB: x, YNAB: y“ unter dem vorhandenen Hinweis „Kassenbuch: x, YNAB: y“, nur bei abweichendem Vortrag. Screenshots: /private/tmp/claude-501/s/681002595153/scratchpad/q2h9k/budget-detail-vortrag-bb-412.png, /private/tmp/claude-501/s/681002595153/scratchpad/q2h9k/budget-detail-vortrag-bb-1440.png (Liste bis zum Hinweis gescrollt).

**Vom Worker entschieden (Task offen)**:
1. Der laufende Vergleich nutzt die Zeilen des Ketten-Rücktests (Verfügbar BB gegen YNAB mit Zerlegung und Ursachen) statt `compareMonth` (Vortrag). Vorher: Task nannte `compareMonth`. Nachher: `runningComparison` über `chainMonthRows`. Grund: das Kriterium „Abweichung bei Zugewiesen 5 und Ursache offene Rückschreibung“ gibt es nur dort; Vortrag steht als „Abweichung Vortrag“ in der Zerlegung. `control-sum` kommt so mit.
2. BBs Eingaben lädt die Kette von A+1 bis zwölf Monate nach dem späteren von laufendem und gezeigtem Monat (wie `MaxMonthsAfterCurrent` der Referenz). Eine Buchung noch später verschiebt das Kettenende nicht.
3. Die heutigen Summen fragt die Kette mit den Kategorien des Ankers ab, wie der Anker-Lauf beim Festhalten der Bezugssummen; die `internal`-Ids kommen aus dem YNAB-Stand des gezeigten Monats.
4. Der Hinweis „BB rechnet“ steht als `Html.p` unter Zu verteilen in derselben rechtsbündigen Spalte, auch unter dem roten Knopf „Ausgleichen ›“; der Kopf bleibt im Sweep eine Zeile.
5. „Vortrag BB“ vergleicht gegen den Vortrag, den der Aufbau von Verfügbar zeigt (Verfügbar − Zugewiesen − Aktivität der Seite, `availableBuildup`), Gleichheit auf den Cent.

**Nachtrag ADR 0107** (Vorschlag, Überschrift „Nachtrag 2026-12-05, Bau budgeting-q2h9k“):
1. Der laufende Vergleich (Art `laufend`) nutzt die Zeilen des Ketten-Rücktests: je Kategorie Verfügbar BB gegen YNAB mit Zerlegung nach Vortrag, Zugewiesen und Aktivität, dazu `to-be-budgeted` in YNABs Lesart mit C_BB(L) und `control-sum`. Grund: nur so ist „offene Rückschreibung“ im selben Monat als Ursache sichtbar.
2. BBs Kette lädt die Eingaben von A+1 bis zwölf Monate nach dem späteren von laufendem und gezeigtem Monat; das Kettenende BB ist der Monat nach max(laufender Monat, P_BB) innerhalb dieses Fensters.
3. Das Lesen der Budget-Seite rechnet die Kette bei jedem Aufruf neu (ohne Schreiben, ohne YNAB), das Nachziehen einmal je Beobachten. Der Anker wird damit seit budgeting-q2h9k in der Produktion gelesen.
4. Ein Budget-Befehl auf N markiert die YNAB-Stände aller anderen Monate als veraltet (`markOtherMonthsStaleOn`).

**Offen**: das Kriterium [human-eye] am 1. Januar 2027 (Januar und Dezember öffnen, jede Abweichung braucht einen bekannten Grund; Zeilen `laufend` in `budget_balance_comparisons`).

**Für die Kann-Sammlung**:
- Das Lesen der Seite lädt je Aufruf die Summen bis zum Ankermonat ab der ersten Buchung (`anchorTotalsWith`) und BBs Eingaben für rund 14 Monate samt Salden aller Konten (`bbMonthsWith`, die Salden braucht nur der Vergleich). Die Last ist nicht gemessen; eine Variante ohne Salden für das Lesen spart einen Ladevorgang.
- `budget_balance_comparisons` hat keine Ansicht in BB; die Zeilen `laufend` liest man heute nur in der Datenbank.
- Ein Verhaltenstest für `budgetApiWith` mit Kette bräuchte eine eigene Datenbank für `budgetApiWith` (heute fest `Persistence.getConnection`).
