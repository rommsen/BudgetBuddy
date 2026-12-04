---
id: budgeting-r6c4t
title: BB rechnet Vortrag und Zu verteilen als reine Kette und prüft die Regeln im Ein-Schritt-Rücktest an nachgelesenen YNAB-Monaten
status: done
type: feature
context: budgeting
created: 2026-12-04
completed:
depends_on: []
blocks: [budgeting-f9m2x, budgeting-j5v7a]
tags: [etappe-4, ohne-ynab, vortrag, zu-verteilen, parallelrechnung, ruecktest]
related_adrs: [0083, 0084, 0101, 0106, 0107]
related_research: [ynab-api-targets-zuweisung-2026-10-25]
prior_art: [budgeting-k5q2w, budgeting-hbhzf, budgeting-v7kfw, budgeting-m5pqn, budgeting-dkjc5]
---

## Why
YNAB endet am 2. Februar 2027 (ADR 0106). Vortrag und Zu verteilen kommen heute aus dem YNAB-Stand (ADR 0101). Die
Regeln, nach denen BB sie selbst rechnet, sind zum Teil nur angenommen (ADR 0107 Punkt 1). Ein Vortrag zeigt sich
erst am Monatswechsel, und bis zum Termin bleibt nur der 1. Januar mit Zeit zum Nachbessern. Ein Rücktest über 24
vergangene Monatswechsel prüft die Regeln jetzt. Er rechnet allein mit YNABs eigenen Zahlen und braucht BBs
Kassenbuch nicht.

## What
- Reine Funktionen in `src/Server/Budgeting/Domain.fs`, in Milliunits (`int64`):
  - `stepMonth`: aus dem Stand eines Monats und den Eingaben des Folgemonats (Zugewiesen und Aktivität je Kategorie,
    Zuflüsse, Unkategorisiertes) den Stand des Folgemonats, nach ADR 0107 Punkt 1.
  - `chainMonths`: `stepMonth` über eine Folge von Monaten.
  - `balanceOfYnabMonth`: der Startwert aus einem YNAB-Monat.
  - `compareMonth`: Vergleichszeilen je Kategorie (Vortrag) und je Monat (Zu verteilen) mit Zerlegung und Ursache.
- Die Inflow-Kategorie ist die `internal`-Kategorie mit dem Namen „Inflow: Ready to Assign“. Fehlt sie oder gibt es
  sie zweimal, ist Zu verteilen „nicht gerechnet“ mit Grund.
- Hintergrunddienst „YNAB-Referenz“ nach dem Muster von `TakeoverWorker.fs`, registriert nur in `Program.fs`: liest
  die letzten 24 abgeschlossenen Monate und den laufenden per `FetchMonth`, einen je 30 Sekunden. Er nimmt keine
  Sperre, ruft nicht `observeMonth` auf und schreibt weder in `ynab_month_snapshot*` noch in `events`. Ablage als
  Zustand in `ynab_reference_month` und `ynab_reference_month_categories`, neu gelesen, wenn älter als 7 Tage. Am
  Ende liest er den ersten Monat erneut als Konsistenzprüfung.
- Ein-Schritt-Rücktest, bei jedem Start und nach jedem Nachlesen, ohne YNAB-Aufruf: Für jedes Paar aufeinander
  folgender Referenzmonate rechnet `stepMonth` aus YNABs Vormonat und YNABs Eingaben des Monats und vergleicht mit
  YNABs Monat.
- Ergebnis als Zustand in `budget_balance_comparisons` (Monat, Schlüssel Kategorie-Id oder `to-be-budgeted`, Art
  `Rücktest-Einschritt`, Wert BB, Wert YNAB, Zerlegung, Ursache, `compared_at`), je Monat und Art in einer
  Transaktion ersetzt. Dazu je Monat eine Log-Zeile mit Anzahlen, ohne Beträge.
- Fehler gehen nur ins Log. Die Budget-Seite ändert sich nicht.

## Acceptance criteria
- [ ] GIVEN Verfügbar(K, Oktober) = −20 und Zu verteilen(Oktober) = 100, WHEN der November ohne Soll, Aktivität und
      Zufluss gerechnet wird, THEN ist Vortrag(K, November) = 0 und Zu verteilen(November) = 80 (Domain-Test).
- [ ] GIVEN Verfügbar(K, Oktober) = 30, WHEN der November Zugewiesen 10 und Aktivität −5 hat, THEN ist der Vortrag 30
      und Verfügbar 35.
- [ ] GIVEN Zu verteilen(Oktober) = 35,45, WHEN der November ohne Eingaben gerechnet wird, THEN bleibt es 35,45.
- [ ] GIVEN Zugewiesen(K, Dezember) = 7, WHEN die Kette bis Dezember läuft, THEN ist Zu verteilen(November)
      unverändert.
- [ ] GIVEN Zufluss(November) = 500 und Summe Zugewiesen(November) = 400, THEN steigt Zu verteilen um 100.
- [ ] Eine Verschiebung zwischen zwei Kategorien ändert Zu verteilen nicht.
- [ ] GIVEN ein Verfügbar von 12345 Milliunits, THEN rechnet BB 12350, und eine Differenz unter 10 Milliunits trägt
      die Ursache „Rundung“.
- [ ] Ausgeblendete und gelöschte Kategorien zählen in die Summe Verfügbar, `internal` zählt nicht.
- [ ] Unkategorisiertes zählt wie eine interne Kategorie mit Überziehungsregel: GIVEN unkategorisiert −10 im Oktober,
      THEN sinkt Zu verteilen(November) um 10.
- [ ] Nachträgliches Kategorisieren: GIVEN im Oktober eine unkategorisierte Buchung von −10, WHEN die Kette mit den
      Eingaben nach dem Kategorisieren in K neu läuft (Aktivität von K im Oktober −10, unkategorisiert 0), THEN sind
      Verfügbar(K, Oktober), Vortrag(K, November) und Zu verteilen(November) dieselben, als wäre die Buchung von
      Anfang an in K gewesen. Die Kette hält keinen Zwischenstand fest.
- [ ] Ohne oder mit doppelter Inflow-Kategorie ist Zu verteilen „nicht gerechnet“ mit Grund. Der Vortrag je Kategorie
      wird trotzdem gerechnet.
- [ ] Eine `internal`-Kategorie mit Aktivität, die weder die Inflow- noch die Uncategorized-Kategorie ist, steht im
      Vergleich mit eigener Ursache und fehlt nicht still.
- [ ] Der Dienst ruft je Lauf höchstens 26 `FetchMonth` auf, im Abstand von mindestens 30 Sekunden (Port und Uhr als
      Parameter). Er ruft nie `observeMonth` auf und schreibt nie in `ynab_month_snapshot*` oder `events`
      (Handler-Test zählt Aufrufe und Zeilen).
- [ ] Weicht der erneut gelesene erste Monat ab, wird nichts verglichen, und das Log nennt den Grund.
- [ ] Nach 429 oder 401 wartet der Dienst wie `TakeoverWorker` (`nextDelay`).
- [ ] Ein Fehler im Vergleich oder beim Speichern lässt `getBudgetMonth` und `syncBudgetMonth` unverändert antworten
      (Handler-Test mit werfender Speicherfunktion).
- [ ] Der Live-Anschluss jedes Ports ist benannt und per Verhalten belegt (Test-Doktrin Punkt 3).
- [ ] Alle Zahlen und Namen in Tests sind erfunden.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.
- [ ] Nach dem Deploy geht der Conductor die Liste des Ein-Schritt-Rücktests mit Roman durch. Jede Abweichung hat
      einen bekannten Grund, oder es entsteht eine Korrektur-Task vor dem 20.12.2026. Das Ergebnis steht in den
      Notes. [human-eye]

## Notes
- Deploy-Ziel 12.12.2026. Der Rücktest ist der Beleg für die Regeln und muss vor dem 1. Januar gelesen sein.
- Die Ketten-Prüfung mit BBs Soll und Kassenbuch und die Kontrollsumme sind budgeting-f9m2x. `compareMonth` hat in
  dieser Task nur den Ein-Schritt-Rücktest als Aufrufer.
- Vorbild für die Vergleichstabelle: `underfunded_comparisons` aus budgeting-v7kfw, mit budgeting-hbhzf wieder
  entfernt. Auch diese Tabellen fallen beim Rückbau nach dem Termin weg.
- YNAB-Aufrufe: der Lauf ist gedrosselt und bleibt neben Nachziehen und Spiegel unter 200 je Stunde. Ein normaler
  Testlauf ruft YNAB nie auf.
- Belegt für den API-Wert: Zuweisen in einem künftigen Monat ändert nur dessen `to_be_budgeted`, und `balance` wird
  auf Cent gerundet (`research/ynab-api-targets-zuweisung-2026-10-25.md`, Abschnitt 3).
- Vor dem Deploy kann der Rücktest lokal gegen eine Kopie der Produktion laufen (nur GET bei YNAB), nur nach
  Rücksprache mit Roman.
- Roman, 2026-12-04: Manche Buchung wird erst im Folgemonat kategorisiert, Ergebnisse und Monatsüberträge müssen
  trotzdem stimmen, wie in YNAB. Die Kette rechnet deshalb immer aus den heutigen Eingaben. Der Rücktest kann die
  Regel für Unkategorisiertes am Monatsende nicht prüfen, weil vergangene Monate inzwischen kategorisiert sind. Das
  klärt die Probe budgeting-n4k8s im Test-Budget; ändert sie die Regel, wird diese Task nachgezogen.
- In Romans Budget liegt jedes Konto im Budget, Regeln für Tracking-Konten braucht die Kette nicht.
- Roman hat den Schnitt am 2026-12-04 bestätigt. Das Maß für das spätere Umschalten: Jede Abweichung im
  Ein-Schritt-Rücktest und am 1. Januar hat einen bekannten Grund.

## Nachtrag aus der Probe budgeting-n4k8s (Conductor, 2026-12-04)
Die Probe im Test-Budget hat ADR 0107 Punkt 1 für Unkategorisiertes belegt und an zwei Stellen korrigiert
(`research/ynab-unkategorisiert-am-monatsende-2026-12-04.md`). Wie in den Notes vorgesehen, wird die Task
nachgezogen. Diese Kriterien ersetzen bzw. ergänzen die gleichnamigen oben:
- [ ] Ausgeblendete und gelöschte Kategorien zählen in die Summe Verfügbar. „Inflow: Ready to Assign“ zählt nicht,
      Uncategorized zählt mit Vorzeichen.
- [ ] `stepMonth` führt Uncategorized als eigene Kategorie ohne Zuweisung, mit Verfügbar und Vortrag
      (`max(0, Verfügbar des Vormonats)`), nicht nur als Aktivität des Monats.
- [ ] Fall Minus (bleibt): GIVEN unkategorisiert −10 im Oktober, THEN sinkt Zu verteilen(November) um 10.
- [ ] Fall Plus (neu): GIVEN unkategorisiert +10 im Oktober (Verfügbar am Monatsende +10), THEN ist der Vortrag von
      Uncategorized im November 10 und Zu verteilen(November) unverändert. Ein unkategorisierter Zufluss ist kein
      Zufluss auf „Inflow: Ready to Assign“.
- `internal`-Kategorien erkennt BB am Feld `internal` der Kategorie, nicht am Feld der Gruppe (das ist in
  `GET /categories` für alle Gruppen `true`).

## Outcome

BB rechnet Vortrag und Zu verteilen als reine Kette in Milliunits und prüft die Regeln im Ein-Schritt-Rücktest an nachgelesenen YNAB-Monaten. Der Nachtrag aus der Probe budgeting-n4k8s ist eingebaut.

- Reine Regeln in `src/Server/Budgeting/Domain.fs` (Abschnitt „Vortrag und Zu verteilen als Kette“): `inputsOfYnabMonth`, `balanceOfYnabMonth`, `stepMonth`, `chainMonths`, `compareMonth`, `totalAvailable`, `roundToCent`, `oneStepBacktest`, `referenceMonths`, `referenceIsFresh`, `sameYnabMonth`, `backtestLogLine`. Uncategorized ist eine eigene Kategorie ohne Zuweisung (`UncategorizedCarryover`, `UncategorizedAvailable`): ein Minus senkt Zu verteilen im Folgemonat, ein Plus wird Vortrag und lässt Zu verteilen gleich. Die Inflow-Kategorie und Uncategorized erkennt BB am Feld `internal` der Kategorie plus Namen. Fehlt die Inflow-Kategorie oder gibt es sie mehrfach, ist Zu verteilen `NotComputed` mit Grund, der Vortrag wird trotzdem gerechnet.
- Vergleich je Kategorie über den Vortrag. YNABs Vortrag ist zurückgerechnet (Verfügbar − Zugewiesen − Aktivität). Dazu je Monat Zu verteilen, jede Zeile mit Zerlegung und Ursache (gleich, Rundung unter 10 Milliunits, abweichend, nicht gerechnet, interne Kategorie mit Aktivität, fehlt in YNAB).
- Zustand in `src/Server/Budgeting/Persistence.fs`: `ynab_reference_month`, `ynab_reference_month_categories` und `budget_balance_comparisons` (angelegt in `initializeBudgetingSchema`). Die Referenz wird ganz ersetzt, der Vergleich je Monat und Art, jeweils in einer Transaktion.
- Dienst `src/Server/Budgeting/ReferenceWorker.fs` nach dem Muster von `TakeoverWorker`: Rücktest beim Start ohne YNAB. Ist die Referenz 7 Tage alt oder enthält sie den laufenden Monat nicht, liest er 25 Monate (einen je 30 s) und am Ende den ersten erneut. Weicht der ab: nichts festgehalten, nichts verglichen, der Grund steht im Log. Ein 404 lässt den Monat weg. Nach 429, 401 und anderen YNAB-Fehlern wartet er nach `nextDelay`, sonst 6 h bis zur nächsten Prüfung. Er nimmt keine Sperre, ruft nicht `observeMonth` auf und schreibt nicht in `ynab_month_snapshot*` oder `events`.
- Live-Anschluss: `Api.liveReferencePort` (Wächter `findMissingApiWirings` mit Gegenbeweisen „YNAB-Referenz auf fremder Datenbank“ und „YNAB-Referenz ohne YNAB“), `Program.fs` (Wächter `isReferenceWorkerWired` mit Gegenbeweis), `referencePortWith` belegt per Verhalten: die Dienst-Tests bauen ihren Port damit auf einer eigenen Datenbank.
- Tests in `src/Tests/BudgetBalanceChainTests.fs` (31 Fälle: Kette, Vergleich, Dienst mit simulierter Uhr, API-Weg mit werfender Speicherfunktion gegen `getBudgetMonth` und `syncBudgetMonth`), dazu 2 Wächter in `src/Tests/StructureGuardTests.fs`. Alle Zahlen und Namen sind erfunden. `./verify.sh`: VERIFY: PASS (dotnet 6116 grün, node 434 grün).
- Auslegung AC 2: „Verfügbar 30, Zugewiesen 10, Aktivität −5“ wird in Euro gelesen (30000 / 10000 / −5000 Milliunits). Roh in Milliunits ergäbe die Rundung auf Cent 40 statt 35.
- README-Gate: `npm run check:readme-delta` Exit 0, „Ganz nachlesen: keine Einträge“.
- Offen ist das Kriterium [human-eye]: Nach dem Deploy geht der Conductor die Liste des Ein-Schritt-Rücktests (`budget_balance_comparisons`, Art `Rücktest-Einschritt`) mit Roman durch.
