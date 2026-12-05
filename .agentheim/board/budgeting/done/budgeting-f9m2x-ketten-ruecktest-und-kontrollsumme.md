---
id: budgeting-f9m2x
title: Rücktest als Kette mit BBs Soll und Kassenbuch gegen die nachgelesenen YNAB-Monate, dazu die Kontrollsumme über alle Konten
status: done
type: feature
context: budgeting
created: 2026-12-04
completed:
depends_on: [ledger-w3n8d, budgeting-r6c4t, budgeting-t6w3b]
blocks: [budgeting-q2h9k, budgeting-j5v7a]
tags: [etappe-4, ohne-ynab, vortrag, zu-verteilen, parallelrechnung, ruecktest, kontrollsumme]
related_adrs: [0084, 0101, 0106, 0107]
related_research: [ynab-zu-verteilen-ueber-monatsgrenzen-2026-12-05]
prior_art: [budgeting-k5q2w, budgeting-hbhzf, budgeting-v7kfw]
---

## Why
Der Ein-Schritt-Rücktest (budgeting-r6c4t) prüft die Regeln mit YNABs eigenen Zahlen. Ob BBs eigene Eingaben tragen,
also Soll und Kassenbuch, zeigt er nicht. Nach dem 2. Februar 2027 rechnet BB nur noch mit diesen Eingaben
(ADR 0106). Die Kette über die Referenzmonate macht Datenlücken sichtbar, solange YNAB noch als Vergleich da ist. Die
Kontrollsumme (ADR 0107 Punkt 2) ist die Prüfung, die auch ohne YNAB bleibt.

Dazu kommt ein Fehler im Ein-Schritt-Rücktest: Er setzt YNABs gemeldetes Zu verteilen des Vormonats als Startwert
ein. Für abgeschlossene Monate ist das ein gedeckelter Wert, deshalb steht die Zeile `to-be-budgeted` in der Produktion
jeden Monat als abweichend (Bericht der Probe budgeting-t6w3b).

## Begriffe (Bericht `research/ynab-zu-verteilen-ueber-monatsgrenzen-2026-12-05.md`)
- **Stand am Monatsende** C(M) = C(M−1) + Zuflüsse auf „Inflow: Ready to Assign“(M) − Summe Zugewiesen(M) +
  Überziehungen(M−1). Das rechnet `stepMonth` heute schon als `ToBeBudgeted`. Kette, Startwerte und Kontrollsumme
  rechnen nur mit C.
- **Kettenende** L: der letzte Monat, den die Kette führt. Für YNABs Zahlen der letzte Eintrag von `GET /months`. Ist P
  der letzte Monat mit Eingaben, ist C ab P+1 gleich (in P+1 ist jedes Verfügbar ≥ 0, es gibt keine Aktivität und
  keinen Zufluss). C(P+1) kann von C(P) um die Überziehungen von P abweichen. Jedes L ≥ P+1 ergibt also dasselbe C(L).
- **YNABs Lesart** gemeldet(M) = min(C(M), max(0, C(L))). Für L gilt gemeldet(L) = C(L). Nur der Vergleich mit
  YNABs `to_be_budgeted` und die Anzeige nutzen sie.

## What
**1. Reine Funktionen in `Domain.fs`** (Milliunits, ohne I/O):
- `MonthBalance.ToBeBudgeted` heißt danach `EndOfMonthToBeBudgeted`. Der Compiler zeigt so jede Stelle, die einen
  Monatswert einsetzt; YNABs gemeldeter Wert taucht nur noch in `toBeBudgetedAsReported` und in der Vergleichszeile
  auf, als lokaler Wert mit eigenem Namen.
- `toBeBudgetedAsReported (chainEnd: int64) (endOfMonth: int64) : int64` = min(endOfMonth, max(0, chainEnd)).
- `overspentOfYnabMonth (month: YnabMonth) : int64`: Summe der Überziehungen aus YNABs Verfügbar, jedes Minus einer
  zählenden Kategorie (auch ausgeblendet und gelöscht) und von Uncategorized, wie `overspentOf`.
- `endOfMonthToBeBudgeted (months: YnabMonth list) : Map<string, BudgetFigure>`: Rückrechnung ab dem letzten Monat.
  Eingabe ist die Referenz, ältester zuerst, der letzte Monat ist L. C(L) = YNABs `to_be_budgeted` von L, dann
  rückwärts C(K−1) = C(K) − Zuflüsse(K) + Summe Zugewiesen(K) − Überziehungen(K−1). Zuflüsse und Zugewiesen kommen
  aus `inputsOfYnabMonth`, Überziehungen aus `overspentOfYnabMonth` des Vormonats. Jeder gegebene Monat steht im
  Ergebnis: gerechnet für den lückenlosen Schwanz bis L, sonst „nicht gerechnet“ mit Grund (Lücke in der Monatsfolge,
  doppelter Monat, keine eindeutige Inflow-Kategorie in Monat K: dann alle Monate vor K). Zu verteilen wird nie
  gerundet.
- `balanceOfYnabMonth` bekommt den Stand am Monatsende als Parameter (`BudgetFigure`) und setzt ihn als
  `EndOfMonthToBeBudgeted`. YNABs gemeldeter Wert ist nie mehr Startwert.
- `compareMonth` bekommt das Kettenende C(L) als Parameter (`BudgetFigure`). Die Zeile `to-be-budgeted` trägt als Wert
  BB `toBeBudgetedAsReported C(L) C_BB(M)` und als Wert YNAB `to_be_budgeted`. Die Zerlegung bekommt dazu
  „Zu verteilen BB am Monatsende“ C_BB(M) und „Kettenende BB“ C(L); „Überziehungen Vormonat“ bleibt darin (eine
  Kategorie nur im Kassenbuch wirkt über ihre Überziehung auf das Kettenende). Ist C(L) oder C_BB(M) nicht gerechnet,
  ist die Zeile „nicht gerechnet“ mit dem Grund. Die Kategorie-Zeilen bleiben, wie sie sind.
- `controlSumGap (accountBalancesAtMonthEnd: int64) (balance: MonthBalance) : BudgetFigure` = Salden aller Konten bis
  Monatsende − `totalAvailable balance` − C(M). Ist `balance.ToBeBudgeted` nicht gerechnet, ist die Lücke es auch.

**2. Referenz bis zum Kettenende** (`ReferenceWorker.fs`): Der Dienst liest vor den Monaten `GET /months`
(`YnabClient.getMonths`, gibt es schon, liefert die Monatsschlüssel ohne gelöschte Monate) als neuen Port
`FetchMonths`. L ist der späteste Monat daraus. Zusätzlich zu `referenceMonths` liest er die Monate nach dem laufenden
bis L (`FetchMonth`, gleicher Abstand) und hält sie in derselben Referenz fest. Liegt L mehr als zwölf Monate hinter
dem laufenden, liest er keinen Folgemonat und schreibt eine Log-Zeile mit Grund; die Rückrechnung ist dann für jeden
Monat „nicht gerechnet“. Aufrufe je Lauf: 25 Monate, `GET /months`, die Folgemonate (im Normalfall einer,
L = laufender + 1), der erste Monat erneut: im Normalfall 28, höchstens 39. Ein Fehler bei `GET /months` behandelt der
Lauf wie einen Fehler bei `FetchMonth` (`ynabOutcome`). Trägt L Zugewiesen, Aktivität oder ein negatives Verfügbar,
schreibt der Lauf eine Log-Zeile ohne Betrag, die den Fall nennt (siehe Notes, offene Frage a).

**3. Ein-Schritt-Rücktest in YNABs Lesart** (Bugfix): `oneStepBacktest` rechnet zuerst `endOfMonthToBeBudgeted` über
die Referenz und setzt als Zu verteilen des Vormonats C(M−1) ein, das Kettenende ist C(L). Weil C(M−1) aus denselben
Eingaben rückwärts gerechnet ist, prüft die Zeile `to-be-budgeted` hier nur YNABs Lesart an jedem Referenzmonat, nicht
die Kettenformel; sie zählt nicht als Beleg für die Kette. Die Kategorie-Zeilen prüfen wie bisher die Regeln.

**4. Ketten-Rücktest** (neu), bei jedem Start und nach jedem Nachlesen der Referenz, im selben Dienst und ohne
YNAB-Aufruf:
- Startwert ist der älteste Referenzmonat mit gerechnetem C: `balanceOfYnabMonth` mit C_YNAB dieses Monats aus
  `endOfMonthToBeBudgeted`. Danach `chainMonths` mit BBs Eingaben für jeden folgenden Referenzmonat bis L. Weil die
  Referenz bis L ≥ laufender + 1 reicht, rechnet die Kette mindestens einen Schritt über den laufenden Monat hinaus;
  nur so enthält das Kettenende die Überziehungen des laufenden Monats. Das Kettenende im Vergleich ist C_BB(L) aus
  BBs Kette, nicht C_YNAB(L), damit die Zeile BBs eigene Abweichung zeigt.
- BBs Eingaben, geladen in `QueryHandlers.fs`, Ports als Funktionswerte, ohne Logik:
  - Soll je Monat aus `Assignments.foldMonth` (auch für Monate nach dem laufenden),
  - Aktivität je Kategorie und Monat aus `Ledger.QueryHandlers.getMonthlyActivityByCategory`, die Zuflüsse als
    Aktivität der Inflow-Kategorie (Id aus der Referenz, Kategorie mit `internal` und dem Namen „Inflow: Ready to
    Assign“, wie `inputsOfYnabMonth`),
  - Unkategorisiertes je Monat aus `Ledger.QueryHandlers.getUncategorizedByMonth`,
  - Salden aller Konten je Monatsende aus `Ledger.QueryHandlers.getAccountBalancesAtMonthEnds` (ledger-w3n8d).
- Vergleich je Monat mit `compareMonth` gegen die Referenz.
- Zeilen der Art `Rücktest-Kette` in `budget_balance_comparisons`, dazu je Monat eine Zeile mit dem Schlüssel
  `control-sum`: Wert BB ist Salden − Summe Verfügbar, Wert YNAB bleibt leer, Zerlegung Salden, Summe Verfügbar, C_BB(M)
  und Lücke, Ursache gleich, Rundung, unerklärt oder „nicht gerechnet“ mit Grund. Die Kategorie-Zeilen tragen die
  Zerlegung (Abweichung bei Zugewiesen, Aktivität, Vortrag, Zuflüssen) und eine Ursache: offene Rückschreibung, noch
  nicht in YNAB, Rundung, Kategorie unbekannt oder unerklärt.
- Je Monat eine Log-Zeile mit Anzahlen, ohne Beträge. Fehler gehen nur ins Log.

## Acceptance criteria
Domain-Tests (erfundene Zahlen, Milliunits wie im Code):
- [ ] `toBeBudgetedAsReported` an vier Ketten (C je Monat, letzter = L), erwartet in YNABs Lesart:
      300/200/0/0 ergibt 0/0/0/0; 300/200/−40/−40 ergibt 0/0/−40/−40; Minus im Zwischenmonat bei Plus am Ende
      300/−100/150/150 ergibt 150/−100/150/150; tieferer Zwischenmonat 300/80/250/250 ergibt 250/80/250/250. Die
      letzten beiden Fälle widerlegen die alte Deutung (min über alle späteren Monate) und schlagen mit ihr fehl.
- [ ] `endOfMonthToBeBudgeted` an YNAB-Monaten mit erfundenen Zahlen: Ist L im Minus und meldet YNAB für den ersten
      Monat 0, liefert die Rückrechnung für ihn den vollen Stand am Monatsende (etwa 300, wenn danach 200 und 140
      zugewiesen wurden und L −40 meldet). Eine Überziehung von −50 im Monat vor L geht in die Rückrechnung ein
      (C dieses Monats ist um 50 höher als gemeldet(L) ohne Zuweisung dazwischen). Eine Lücke in der Monatsfolge macht
      alle älteren Monate „nicht gerechnet“ mit Grund, ebenso eine fehlende Inflow-Kategorie in einem Monat K alle
      Monate vor K. Eine gelöschte Kategorie mit −20 im ersten Monat zählt als Überziehung mit. Ein unkategorisierter
      Zufluss von 30 ist kein Zufluss: Er ändert C nicht, ein Minus von Uncategorized zählt als Überziehung.
- [ ] Rundlauf: `chainMonths` ab `balanceOfYnabMonth` des ältesten Monats mit C aus der Rückrechnung, mit YNABs
      Eingaben, ergibt in jedem Monat genau das C der Rückrechnung.
- [ ] `controlSumGap`: Salden 1000, Summe Verfügbar 900, Stand am Monatsende 100 ergibt 0; fehlt eine unkategorisierte
      Buchung von −10, ist die Lücke 10. Im Minus: Salden 500, Summe Verfügbar 700, Stand am Monatsende −200 ergibt 0.
      „Inflow: Ready to Assign“ mit einem Verfügbar von 400 ändert die Lücke nicht.
- [ ] Regressionstest Ein-Schritt-Rücktest (Bugfix, Kommentar nennt den Bug: Zeile `to-be-budgeted` jeden Monat
      abweichend, weil YNABs gedeckelter Wert als Startwert diente), vor dem Fix rot: GIVEN Referenzmonate, in denen YNAB
      jeden abgeschlossenen Monat mit 0 meldet, der laufende Monat und L im Minus, die Kette in den abgeschlossenen
      Monaten über 0, WHEN `oneStepBacktest`, THEN ist keine Zeile `to-be-budgeted` abweichend. Intakt-Szenario:
      meldet YNAB für einen abgeschlossenen Monat 25 statt 0, ist genau dieser Monat abweichend.
- [ ] Ein-Schritt-Rücktest mit L im Plus: GIVEN die Fälle „Minus im Zwischenmonat bei Plus am Ende“ und „tieferer
      Zwischenmonat“ als YNAB-Monate, THEN ist keine Zeile `to-be-budgeted` abweichend.

Handler-Tests (In-Memory-SQLite, Ports als Funktionswerte, erfundene Daten):
- [ ] Referenzlauf mit L = laufender Monat + 1: der Lauf ruft `FetchMonths` einmal und `FetchMonth` für 25 Monate,
      den Folgemonat und den ersten erneut, die Referenz hält 26 Monate. Mit einer Überziehung im laufenden Monat und
      L = laufender + 2 (leerer Zwischenmonat) ergibt die Rückrechnung für jeden Monat bis zum laufenden dasselbe C wie
      mit L = laufender + 1, und die Überziehung ist darin enthalten. Mit L = laufender + 13 liest der Lauf keinen
      Folgemonat und das Log nennt den Grund. Trägt L ein Zugewiesen, nennt eine Log-Zeile den Fall ohne Betrag.
- [ ] Überziehung im laufenden Monat (Fall aus der Probe, erfundene Zahlen): GIVEN Kassenbuch und Soll passen zur
      Referenz, der Vormonat endet mit C = 300, im laufenden Monat werden 200 zugewiesen und K ist um 150 überzogen,
      YNAB meldet den Vormonat daher mit 0 (Kettenende −50), THEN ist die Zeile `to-be-budgeted` des Vormonats im
      Ketten-Rücktest gleich. Ohne den Schritt über den laufenden Monat hinaus stünde BB bei 100 (Gegenprobe).
- [ ] GIVEN Referenzmonate Oktober und November und ein Kassenbuch und Soll, die dazu passen, WHEN der
      Ketten-Rücktest läuft, THEN sind alle Zeilen des Novembers gleich, auch `to-be-budgeted` und `control-sum`.
- [ ] GIVEN im November fehlt im Kassenbuch eine Buchung von −15 in Kategorie K, THEN trägt die Zeile von K im
      November die Abweichung bei der Aktivität, und der Dezember zeigt sie als Abweichung beim Vortrag.
- [ ] GIVEN Soll und YNABs Zugewiesen weichen bei offener Rückschreibung um 5 ab, THEN trägt die Zeile die Abweichung
      bei Zugewiesen 5 und die Ursache „offene Rückschreibung“.
- [ ] Eine Kategorie, die nur im Kassenbuch vorkommt, bekommt die Ursache „Kategorie unbekannt“.
- [ ] Fehlt für einen Monat der Kette die Übernahme, beginnt die Kette beim Monat danach, und das Log nennt den Grund.
- [ ] Scheitert das Lesen der Kontosalden, ist `control-sum` „nicht gerechnet“ mit Grund. Vortrag und Zu verteilen
      werden trotzdem verglichen.
- [ ] Der Ketten-Rücktest und der Ein-Schritt-Rücktest rufen YNAB nie auf (Handler-Test zählt die Aufrufe beider
      Ports beim Start mit gehaltener Referenz).
- [ ] Ein Fehler im Vergleich oder beim Speichern lässt `getBudgetMonth` und `syncBudgetMonth` unverändert antworten.

Allgemein:
- [ ] Der Live-Anschluss jedes Ports ist benannt und per Verhalten belegt (Test-Doktrin Punkt 3), auch `FetchMonths`
      (`YnabClient.getMonths` in `Program.fs`).
- [ ] Alle Zahlen und Namen in Tests sind erfunden.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.
- [ ] Nach dem Deploy: Im ersten Referenzlauf der Produktion ist keine Zeile `to-be-budgeted` des Ein-Schritt-Rücktests
      abweichend (Log-Zeilen je Monat). Der Conductor geht die Ketten-Liste und die Kontrollsumme mit Roman durch. Jede
      Datenlücke ist benannt (etwa fehlende Startsalden oder gelöschte Buchungen). Das Ergebnis steht in den Notes.
      [human-eye]

## Notes
- Deploy-Ziel 22.12.2026.
- **Stand nach der Probe budgeting-t6w3b** (Bericht `research/ynab-zu-verteilen-ueber-monatsgrenzen-2026-12-05.md`,
  ADR 0107 Nachtrag 2026-12-05 zur Probe): übernommen sind die Kette als Stand am Monatsende, YNABs Lesart
  min(C(M), max(0, C(L))), die Rückrechnung ab L als Startwert, `controlSumGap` gegen C(M) und der Ausschluss von
  „Inflow: Ready to Assign“ aus der Summe Verfügbar (er ist tragend, die Kategorie trägt die Summe aller Zuflüsse als
  Verfügbar). Die Änderung am Ein-Schritt-Rücktest aus budgeting-r6c4t gehört in diese Task.
- Abweichung vom Bericht: Die Referenz holt L per `GET /months/{L}` und nicht aus den Zahlen von `GET /months`, weil
  `YnabClient.getMonths` nur die Monatsschlüssel dekodiert und die Zuflüsse aus der Inflow-Kategorie kommen sollen
  (Bericht: ob `income` unkategorisierte Zuflüsse zählt, ist nicht geprüft). Daher 28 statt 27 Aufrufe je Lauf.
- Abweichung vom Bericht: Grenze für L bei laufender + 12 (höchstens 39 Aufrufe je Lauf). Eine engere Grenze spart
  kaum Aufrufe, würde aber am 1. Februar beim Anker (budgeting-j5v7a, gleiche Grenze) jeden Startwert verhindern,
  falls Roman weit vorausplant.
- Offene Frage b, welcher Monat L ist: YNABs Fenster endet einen Monat hinter der letzten Zuweisung (README, „Wie
  weit reichen die Monate?“), also L ≥ P+1 (siehe Begriffe). „Letzter Eintrag von `GET /months`“ und „Monat nach dem
  letzten mit Eingaben“ ergeben deshalb dasselbe C(L). Das Handler-Kriterium mit Überziehung im laufenden Monat und
  L = laufender + 1 gegen L = laufender + 2 belegt das an der kritischen Stelle.
- Offene Frage a, ob YNAB eine Überziehung in L schon in C(L) einrechnet: C(M) für M < L hängt nicht an einer
  Überziehung in L (die Summe der Überziehungen läuft nur bis L−1), ungeprüft ist allein, ob gemeldet(L) sie enthält.
  Nach der Fensterregel hat L keine Eingaben. Trägt L doch Zugewiesen, Aktivität oder ein negatives Verfügbar, hat
  sich YNABs Fenster geändert: BB rechnet trotzdem mit C(L) = gemeldet(L) und schreibt eine Log-Zeile ohne Betrag, die
  den Fall nennt. Die Kontrollsumme des Ketten-Rücktests zeigt eine etwaige Abweichung.
- `endOfMonthToBeBudgeted` und `toBeBudgetedAsReported` nutzt auch der Anker (budgeting-j5v7a) und der laufende
  Vergleich (budgeting-q2h9k). Deshalb blockt diese Task budgeting-j5v7a.
- Datenlücken vor dem Anker blockieren die Umschaltung nicht (ADR 0107, Consequences), müssen aber erklärt sein.
- Eine Lücke in der Kontrollsumme, die sich nicht aus Vortrag und Zu verteilen erklärt, wäre ein Hinweis auf ein
  Konto außerhalb des Budgets. Dann greift der Nachtrag in ADR 0107.
- README-Delta (CLAUDE.md, Abschnitt README-Deltas): Jeder Satz beschreibt, was der Code nach dieser Task in der
  Produktion tut. Nachzuziehen sind mindestens die Bullets **Kette** (der Satz „`chainMonths` und `totalAvailable`
  haben einen Aufrufer erst mit budgeting-f9m2x“ wird ersetzt: Aufrufer ist der Ketten-Rücktest im Dienst
  „YNAB-Referenz“), **YNAB-Referenz** (`GET /months`, Monate bis L, Aufrufzahl) und **Ein-Schritt-Rücktest**
  (Startwert C aus der Rückrechnung, Zeile `to-be-budgeted` in YNABs Lesart), dazu ein Begriff für den Stand am
  Monatsende und YNABs Lesart. Die Budget-Seite zeigt nach dieser Task weiter die Werte nach ADR 0101; das sagt das
  Delta so.
- Roman hat den Schnitt am 2026-12-04 bestätigt.
- **Befund aus dem ersten Lauf des Ein-Schritt-Rücktests in der Produktion (2026-12-05, budgeting-r6c4t):** 25 Monate
  gelesen, alle Kategorie-Zeilen gleich (Vortrag, Überziehungsregel und Rundung sind damit bestätigt). In jedem Monat
  weicht genau eine Zeile ab, immer `to-be-budgeted`: YNAB meldet `to_be_budgeted` für jeden abgeschlossenen Monat als
  0, nur der laufende Monat trägt einen Wert. Die Probe budgeting-t6w3b hat die Regel geklärt (siehe oben); der
  Conductor hat an den gespeicherten Vergleichszeilen nachgeprüft, dass die Formel den Befund für alle 25 Monate
  erklärt (laufender Monat im Minus).
- Entschieden (Roman, 2026-12-05): BB zeigt als Zu verteilen eines vergangenen Monats dasselbe wie YNAB.
- Entschieden (Roman, 2026-12-05): Die Task wird nicht geteilt. budgeting-j5v7a (Anker) läuft danach.

## Outcome

Zu verteilen wird jetzt als Stand am Monatsende C(M) geführt (`MonthBalance.EndOfMonthToBeBudgeted`). Für YNABs Zahlen wird C ab dem Kettenende L zurückgerechnet, und YNABs Wert wird nur noch in YNABs Lesart verglichen. Die YNAB-Referenz liest bis L, und der neue Ketten-Rücktest prüft BBs Soll und Kassenbuch samt Kontrollsumme. Die Budget-Seite bleibt unverändert (ADR 0101).

**Domäne** (`src/Server/Budgeting/Domain.fs`): `toBeBudgetedAsReported`, `overspentOfYnabMonth`, `endOfMonthToBeBudgeted` (Rückrechnung; Gründe für „nicht gerechnet“: Lücke, doppelter Monat, fehlende Inflow-Kategorie), `endOfMonthOfReference` (ohne erreichtes Kettenende ist jeder Monat „nicht gerechnet“), `controlSumGap`, `monthsUntilChainEnd` (Grenze 12), `chainEndInputs` (Fallnamen ohne Betrag), `inputsOfBbMonth`, `chainBacktest` mit den Ursachen `OpenWriteBack`, `NotYetInYnab` und `CategoryUnknown`, `ComparisonKey.ControlSum`. `balanceOfYnabMonth` und `compareMonth` haben den neuen Parameter. `oneStepBacktest` bekommt jetzt die ganze `YnabReference`. `YnabReference` hat das Feld `ChainEnd`, und `referenceIsFresh` verlangt es.

**Bugfix Ein-Schritt-Rücktest:** Der Startwert ist C(M−1) aus der Rückrechnung, verglichen wird in YNABs Lesart mit C(L). Der Regressionstest „Ein-Schritt-Rücktest: meldet YNAB abgeschlossene Monate mit 0 und L im Minus, weicht to-be-budgeted nicht ab“ hat ein Kaputt- und ein Intakt-Szenario, dazu kommt „… mit L im Plus …“. Rot vor dem Fix: Ich habe in `oneStepBacktest` den alten Startwert `BudgetFigure.Computed (milli previous.ToBeBudgeted)` eingesetzt. Dann waren 3 Tests rot (beide Regressionstests und „liegt L mehr als zwölf Monate …“), danach habe ich den Fix wiederhergestellt.

**Dienst** (`src/Server/Budgeting/ReferenceWorker.fs`): Neue Ports `FetchMonths` und `LoadBbMonths`. Ein Lauf liest `GET /months` (danach 30 s Pause), die 25 Monate, die Folgemonate bis L und den ersten Monat erneut, im Normalfall 28 Aufrufe. Das Kettenende steht in der neuen Tabelle `ynab_reference_chain_end` (`Budgeting/Persistence.fs`, `CREATE TABLE IF NOT EXISTS`). Weil eine Referenz von vor dem Deploy kein Kettenende hat, gilt sie als veraltet: Der erste Lauf nach dem Deploy liest sofort neu und wartet nicht bis zu 7 Tage. `backtest` rechnet zuerst den Ein-Schritt-Rücktest und dann den Ketten-Rücktest; ein Fehler im einen hält den anderen nicht auf.

**BBs Eingaben** (`src/Server/Budgeting/QueryHandlers.fs`): `LedgerInputPort` und `bbMonthsWith`. Das Soll kommt aus `Persistence.loadMonthsEventsWith` mit `Assignments.foldMonth`, `None` ohne Übernahme. Scheitern die Salden, bekommt jeder Monat einen Grund; jeder andere Fehler ist ein `Error`. Live-Anschluss in `src/Server/Api.fs`: `liveLedgerInputPort` (`loadCategoryNames`, `getMonthlyActivityByCategory`, `loadEntriesNotLinkedToYnab`, `getUncategorizedByMonth`, `getAccountBalancesAtMonthEnds`) und `liveReferencePort` (zusätzlich `YnabClient.getMonths`). Beide prüft der Wächter `findMissingApiWirings` mit einem Gegenbeweis je Feld (`src/Tests/StructureGuardTests.fs`). Kommentare der beiden Ledger-Abfragen in `src/Server/Ledger/QueryHandlers.fs` nennen den Aufrufer.

**Tests** (`src/Tests/BudgetBalanceChainTests.fs`): 28 neue Tests, alle Kriterien als Domain- oder Handler-Test (In-Memory-SQLite, Fake-Kassenbuch `ledgerOf`, echte Übernahme-Ereignisse). Die bestehenden Dienst-Tests rechnen jetzt mit 27 Monatsaufrufen und 26 Monaten in der Referenz. Der API-Test belegt, dass ein Fehler beim Speichern oder im Ketten-Rücktest `getBudgetMonth` und `syncBudgetMonth` nicht ändert. Alle Zahlen und Namen sind erfunden.

**Gate:** `./verify.sh` endet mit `VERIFY: PASS` (dotnet 6172 grün, node 458 grün). Der erste Lauf war rot: `[fokus] Beim Fokus ist der Inhalt des Felds markiert` (`scripts/budget-money-tab.test.mjs`). Der Test ist allein grün, und diese Task ändert keinen Client-Code. Ein zweiter, voller Lauf war grün. README-Delta: `npm run check:readme-delta -- --bc budgeting` endet mit Exit 0, „ganz nachlesen“: keine Einträge.

**Selbst entschieden (Task offen):**
- Die Kategorie-Zeilen des Ketten-Rücktests vergleichen Verfügbar, nicht den Vortrag. Nur so trägt der Monat, in dem die Buchung oder die Zuweisung abweicht, die Abweichung und die Ursache („offene Rückschreibung“ im selben Monat). Die Zerlegung nennt die Abweichung bei Vortrag, Zugewiesen und Aktivität einzeln. `compareMonth` und der Ein-Schritt-Rücktest vergleichen weiter den Vortrag.
- Ob eine Kategorie nur im Kassenbuch steht, prüft BB an den Kategorien, die das Kassenbuch kennt (`ledger_categories`), zusätzlich zu Referenz und Soll. Eine Buchung mit einer Kategorie-Id außerhalb von `ledger_categories` sieht der Ketten-Rücktest nicht.
- „Noch nicht in YNAB“ gilt, wenn die Abweichung bei der Aktivität genau der Summe der Buchungen aus `loadEntriesNotLinkedToYnab` in Kategorie und Monat entspricht. Belegt ist das nur mit einem Domain-Test; das Umrechnen der Buchungen in `bbMonthsWith` nutzt `Ledger.QueryHandlers.monthlyActivity`.
- Der Ketten-Rücktest vergleicht den Startmonat nicht, nur die Monate danach bis L.

**Nachtrag für ADR 0107** (der Conductor setzt ihn ein, Überschrift „Nachtrag 2026-12-05, Bau budgeting-f9m2x“):
1. Die Kategorie-Zeilen des Ketten-Rücktests vergleichen Verfügbar BB gegen YNAB mit einer Zerlegung nach Abweichung bei Vortrag, Zugewiesen und Aktivität; die Zeilen des Ein-Schritt-Rücktests vergleichen weiter den Vortrag. Grund: So steht eine Abweichung schon in dem Monat, in dem sie entsteht, und eine offene Rückschreibung ist im selben Monat als Ursache sichtbar.
2. Die Referenz hält ihr Kettenende L in `ynab_reference_chain_end`. Eine Referenz ohne Kettenende gilt als veraltet, damit der erste Lauf nach dem Deploy bis L liest.
3. „Kategorie unbekannt“ prüft BB an Referenz, Soll und den Kategorien aus `ledger_categories`.

**Für den Conductor:**
- Die Ledger-README (Zeilen zu „Unkategorisiertes je Monat“ und „Saldo aller Konten zum Monatsende“) sagt noch „Noch ohne Aufrufer in der Produktion, angeschlossen erst mit budgeting-f9m2x …“. Aufrufer ist jetzt der Ketten-Rücktest (`Api.liveLedgerInputPort`); bei `getUncategorizedByMonth` folgt budgeting-j5v7a noch. Das ist eine fremde README, ich habe sie nicht als Delta geliefert.
- Offen ist das Kriterium [human-eye] nach dem Deploy: Im ersten Referenzlauf der Produktion darf keine Zeile `to-be-budgeted` des Ein-Schritt-Rücktests abweichen. Danach die Ketten-Liste und die Kontrollsumme mit Roman durchgehen und die Datenlücken benennen.

**Für die Kann-Sammlung budgeting:**
- Die Zeilen `control-sum` und `to-be-budgeted` im Ketten-Rücktest zeigen eine fehlende Buchung doppelt (Kategorie und Kontrollsumme), wenn die Salden aus demselben Kassenbuch kommen. Die Lücke ist dann 0, und nur die Kategorie-Zeile weicht ab. Das ist so gewollt, eine Erklärung in der späteren Anzeige (budgeting-q2h9k) würde helfen.
- `bbMonthsWith` lädt alle Buchungen, die nicht in YNAB sind, ohne Datumsfilter. Das reicht heute, weil es wenige sind.

**Verifier (Iteration 1, PASS):** eigener Lauf von `./verify.sh` im Worktree auf Anhieb `VERIFY: PASS` (dotnet 6172, node 458), der wacklige `[fokus]`-Test fiel dort nicht. Der Regressionstest ist per Lesen als rot vor dem Fix bestätigt. Der Nachtrag steht in ADR 0107 („Nachtrag 2026-12-05, Bau budgeting-f9m2x“), die Ledger-README nennt den Aufrufer, sechs Zeilen stehen in der Kann-Sammlung budgeting.
