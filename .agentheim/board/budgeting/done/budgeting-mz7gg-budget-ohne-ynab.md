---
id: budgeting-mz7gg
title: "Budget ohne YNAB: Seite und Übersicht lesen aus der Kette, Befehle ohne YNAB-Ziel nur in BB (Etappe 4 Punkt 1 Stufe 2)"
status: done
type: feature
context: budgeting
created: 2026-12-10
completed:
depends_on: [design-system-001-styleguide]
blocks: [ynab-sync-t62zr]
tags: [etappe-4, ohne-ynab, kette, anker]
related_adrs: [0106, 0107, 0112]
related_research: []
prior_art: [budgeting-q2h9k, budgeting-j5v7a, budgeting-f9m2x]
---

## Why
Etappe 4 Punkt 1 Stufe 2. Startseite und Budget-Seite lesen jeden Monat aus YNAB (`budgetApiWith`, Api.fs um 1816,
`withYnabPortText`); ohne Token zeigen beide „Kein YNAB-Token eingerichtet (Settings)“. Jeder Budget-Befehl liest
zuerst den Monat aus YNAB (Budgeting/CommandHandlers.fs um 400, 426, 499, 576, 656, 1483). Ein neuer Monat beginnt
mit einer Übernahme aus YNAB. Ohne diese Task kann der Schalter `ynab-sync-t62zr` nicht umgelegt werden.

Roman (2026-12-10, Verfeinerung Punkt 7): umschalten auf „ohne YNAB“, sobald alles gebaut ist, ohne Rückweg; Lesen
und Befehle als eine Task (kein Zwischenstand, in dem die Seite aus der Kette liest und die Befehle noch YNAB brauchen).

## What
- Lesen: Budget-Seite und Übersicht nehmen Vortrag und Zu verteilen aus der **Kette ab dem Anker**
  (`QueryHandlers.loadRunningChain`, `Domain.runningChain`), mit den Bezugssummen des Ankers. Namen, Gruppen und
  Reihenfolge aus der Kategorienliste (budgeting-c4t7k), interne Kategorien an der Art (ADR 0111 Punkt 3 und 5).
- Ein neuer Monat entsteht ohne Übernahme aus YNAB.
- Solange ein YNAB-Ziel aktiv ist, bleibt YNAB Vergleich: Hinweise „Vortrag BB: x, YNAB: y“ bleiben.
- Befehle (Zuweisen, Verschieben, Targets anwenden, Pause, Target ändern): ohne YNAB-Ziel (`YnabTarget.readWith`)
  kein Lesen aus YNAB, kein Echo, nur BB; keine Markierung „nicht in YNAB“ am Target. Mit Ziel unverändert, nach
  ADR 0112 (neue Fähigkeit nur ohne Ziel).
- Lesezeit der Seite messen (Kette über alle Monate seit dem Anker).

## Acceptance criteria
Entschieden (Roman, 2026-12-11): BBs Zahlen gelten **ab dem Deploy**, auch solange YNAB läuft; YNAB wird Vergleich,
bei Abweichung steht klein und grau „YNAB: x“ an der Stelle des heutigen „BB rechnet: x“.

- [ ] GIVEN ein Anker im Monat A WHEN `getBudgetMonth` einen Monat nach A liest THEN kommen Zu verteilen sowie Vortrag
      und Verfügbar jeder Kategorie aus der Kette ab dem Anker (`loadRunningChain`), nicht aus dem YNAB-Stand. Monate
      bis einschließlich A bleiben wie heute. Handler-Test mit einem YNAB-Stand, der absichtlich andere Zahlen trägt.
- [ ] Namen, Gruppen, Reihenfolge und interne Kategorien der Seite kommen aus BBs Kategorienliste (budgeting-c4t7k,
      ADR 0111 Punkt 3 und 5). Test: eine Kategorie, die nur in der Liste steht, erscheint mit ihrem Namen.
- [ ] GIVEN kein YNAB-Ziel (`YnabTarget.readWith` ergibt `None`) WHEN Rahmen, Monat und Nachziehen der Seite und der
      Übersicht gelesen werden THEN gibt es keinen YNAB-Aufruf (Port-Probe zählt 0), keine Fehlermeldung zu Token oder
      Budget, und das Nachziehen meldet „unverändert“.
- [ ] GIVEN kein YNAB-Ziel WHEN ein Monat ohne Übernahme zum ersten Mal gelesen wird (etwa Januar 2027) THEN entsteht
      er ohne `BudgetTakenOverFromYnab`: Zugewiesen 0, Vortrag aus der Kette.
- [ ] GIVEN kein YNAB-Ziel WHEN Zuweisen, Mehrfach-Zuweisen, Verschieben, Targets anwenden, „Erneut senden“, Pause
      oder Target ändern laufen THEN liest und schreibt keiner YNAB, die Ereignisse stehen in BB, es entsteht keine
      offene Rückschreibung (`OpenWriteBack = None`) und keine Markierung „nicht in YNAB“ am Target
      (`TargetInYnab = None`). Je Befehl ein Handler-Test nach dem Muster von ledger-p4n7c.
- [ ] Mit YNAB-Ziel bleiben alle Befehle wie heute (bestehende Tests grün, kein Test gelöscht).
- [ ] Mit YNAB-Ziel trägt der Monat YNABs Zu verteilen und je Kategorie YNABs Vortrag aus dem YNAB-Stand als
      Vergleichswerte. Die Seite zeigt BBs Wert und darunter grau „YNAB: x“, wenn er um 1 Cent oder mehr abweicht;
      sonst nichts. Ohne Ziel nie. Sichtbarkeit als reine Funktion mit Test (Doktrin Punkt 1).
- [ ] Übersicht (Zu verteilen, Angepinnt), Leiste Monatserster, Targets prüfen und das Verfügbar im Picker zeigen
      dieselben Zahlen wie die Budget-Seite.
- [ ] Ein Minus ohne Kategorie und eine Überziehung senken Zu verteilen sofort (Lesart bleibt, siehe Notes).
- [ ] Lesezeit von `getBudgetMonth` mit 24 Monaten Kette seit dem Anker gemessen und im OUTCOME genannt. Über 300 ms:
      Zwischenspeicher der Kette in dieser Task.
- [ ] Nach dem Deploy zeigt der Dezember BBs Wert; nach dem Kategorisieren der PayPal-Buchung vom 09.12. stimmen BB
      und YNAB überein und kein „YNAB: x“ steht da. [human-eye]
- [ ] Neue Pflichtfelder in `src/Shared/` ziehen die Fixtures in `scripts/*.test.mjs` im selben Schritt mit. README
      budgeting und ein Nachtrag zu ADR 0107 (Stufe 2) beschreiben das Verhalten. `./verify.sh` zeigt
      `VERIFY: PASS`, `npm run test:sweeps` grün.

## Notes
Befund Produktion 2026-12-10 abends (Conductor, `getBudgetMonth` und `getLedgerEntriesPage` lesend über die Seite):
- Dezember: Vortrag und Aktivität stimmen in jeder Kategorie zwischen Kette, Kassenbuch und YNAB-Stand auf den Cent.
  Oktober und November haben keine BB-Werte (Ankermonat und davor). Januar ist nicht vergleichbar, der YNAB-Stand
  dort ist vom 04.12.
- Einzige Abweichung: Zu verteilen Dezember, YNAB 225,65 €, BB 219,70 €, Differenz 5,95 €. Ursache ist genau eine
  unkategorisierte Buchung (PayPal, 09.12., −5,95 €); keine Kategorie ist überzogen. YNAB lässt das Minus im
  laufenden Monat in Unkategorisiert stehen und zieht es erst im Folgemonat von Zu verteilen ab (Bericht
  `research/ynab-unkategorisiert-am-monatsende-2026-12-04.md`). BBs Lesart `toBeBudgetedAsReported`
  (min(C(M), max(0, C(L)))) nimmt es über das Kettenende L schon im laufenden Monat mit.
- Entschieden (Roman, 2026-12-10): Ein Minus ohne Kategorie und eine Überziehung senken Zu verteilen **sofort**, wie
  BBs Lesart heute rechnet. Bis zum Schalter weicht BB darin bewusst von YNAB ab, der Hinweis „BB rechnet“ zeigt es.
  Keine Korrektur der Lesart. Ob das Lesen aus der
Kette auch mit aktivem Ziel gilt oder erst ohne Ziel, entscheidet die Verfeinerung.
Bestandsaufnahme der YNAB-Stellen: Verfeinerung Punkt 7 am 2026-12-10 (Protokoll).
Wahrscheinlich ADR 0107 als Nachtrag (Stufe 2).

## Verifier note (iteration 1)

REASONS:
- Kriterium 3 („keine Fehlermeldung zu Token oder Budget“) ist für den Weg Monat auf API-Ebene nicht belegt. Der Test in `src/Tests/BudgetWithoutYnabTests.fs:267` ruft `Server.Api.budgetMonthFor None (Some "b") ...` und verwirft das Ergebnis (`| Ok _ | Error _ -> ()`). Mutant: den neuen Zweig `| None, Some source -> budgetMonthWithoutYnab ...` in `Api.budgetMonthFor` löschen, dann liefert `getBudgetMonth` ohne YNAB-Ziel wieder „Kein YNAB-Token eingerichtet (Settings)“; er überlebt jeden Test. Doktrin Punkt 3: jeder Anschluss durch sein Verhalten belegt.
- Der Kopfkommentar in `src/Tests/BudgetWithoutYnabTests.fs:13-14` behauptet, `Api.budgetMonthFor` sei ohne Ziel durch Verhalten geprüft; das stimmt nicht.

SUGGESTED_FIX: Den verwerfenden Aufruf durch eine echte Prüfung ersetzen: `Api.budgetMonthFor` ohne Ziel (None/Some "b", Some "t"/None, " "/Some "b") mit Kettenquelle auf einer Datenbank mit Anker, `Ok` mit BBs Zahlen erwarten (oder mindestens: nicht der Satz zu Token oder Budget). Alternativ eine Zeile `getBudgetMonth` über `budgetWithSettings []` in `RemotingEndpointNegativeTests`. Danach den Kopfkommentar richtigstellen.

ITERATION_HINT: likely-fixable

## Outcome

Etappe 4 Punkt 1 Stufe 2 gebaut, Lesen und Befehle in einer Task. Nachtrag zu ADR 0107 (Stufe 2) als geänderter Volltext von ADR 0107 im ADRS-Block, keine neue Nummer.

**Lesen.** Nach dem Ankermonat baut BB den Monat aus der Kette ab dem Anker und der Kategorienliste (`QueryHandlers.bbMonthWith`, rein `Domain.monthOfChain`): Namen, Gruppen und Art aus der Liste (ADR 0111 Punkt 3 und 5), Zugewiesen und Aktivität aus BBs Eingaben, Verfügbar = Vortrag aus der Kette + Soll + Aktivität, Zu verteilen in YNABs Lesart. Mit YNAB-Ziel (`budgetMonthWithChain`, Nachziehen) tragen `ToBeBudgetedInYnab` und `CarryoverInYnab` (umbenannt aus `ToBeBudgetedByBb`/`CarryoverByBb`, Fixtures in `scripts/*.test.mjs` und `scripts/layout-states.mjs` im selben Schritt) YNABs Werte als Vergleich (`Domain.withYnabComparison`). Der Client zeigt „YNAB: x“ an der Stelle des früheren „BB rechnet: x“ (reine Funktion `Month.ynabToBeBudgetedHint`, Test in `BudgetMonthSyncClientTests`), der Vortrags-Hinweis im Detail vergleicht jetzt BBs gezeigten Vortrag mit `CarryoverInYnab`. Ohne YNAB-Ziel: `QueryHandlers.budgetMonthWithoutYnab`, `frameWithoutYnab` (Fenster: gehaltenes plus laufender und nächster Monat, `Domain.monthWindowWithoutYnab`; Reihenfolge aus der Liste), Nachziehen antwortet `MonthUnchanged` (`Api.budgetMonthFor`, `Api.syncBudgetMonthFor`, `Api.budgetFrameFor` mit `Api.localFramePort`). Picker (`pickerFiguresWith` mit Kette, angeschlossen in `Api.categoryPickerWith` und `categoryApiWith`) und Targets prüfen (`QueryHandlers.bbTargetCheckPort` ohne Ziel) lesen dieselben Zahlen; Übersicht und Leiste Monatserster lesen im Client über `getBudgetMonth`.

**Neuer Monat.** `Assignments.foldMonth` faltet einen Stream ohne Übernahme von Anfang an (Soll 0), siehe ADR-Nachtrag Punkt 4 (vom Worker entschieden).

**Befehle.** `CommandHandlers.BudgetTarget` (`WithYnab port` | `OnlyInBb loadMonth`) mit `assignMoneyIn`, `assignManyIn`, `moveMoneyIn`, `previewIn`, `applyIn`, `retryFailedIn`, `setTargetPauseIn`, `changeTargetIn` (Ziel `None`: kein Senden, kein Fehlschlag); die alten `*With` delegieren mit `WithYnab`, mit Ziel bleibt alles wie vorher (alle bestehenden Tests grün, keiner gelöscht). Ohne Ziel: `Assignments.withoutOpenWriteBacks` (nichts offen), Bericht mit `Written` für Zeilen ohne Ergebnis (vom Worker entschieden, ADR-Nachtrag Punkt 5). `Api.budgetTargetFor` entscheidet über `YnabTarget.decide`; `Api.unconfiguredPort` ist entfallen.

**Tests.** Neu `src/Tests/BudgetWithoutYnabTests.fs` (13 Fälle: 3 Domain, 6 Lesen, 4 Befehle je mit Prüfung, dass keine Übernahme, kein Echo, keine Rückschreibung und kein Fehlschlag in `events` steht, `OpenWriteBack = None`, `TargetInYnab = None`), 2 neue Faltungsfälle in `BudgetAssignmentsTests`. Angepasst, weil sie das alte Verhalten festhielten: `BudgetRunningComparisonTests` (Seite zeigt BBs Werte, ein YNAB-Stand mit absichtlich anderen Zahlen 90/5 gegen BBs 80/0), `BudgetMonthSyncClientTests` (Hinweis „YNAB: x“), Sätze ohne Token in `MoveMoneyTests`, `TargetsApplyTests`, `TargetPauseTests`, `RemotingPipelineTests`, `RemotingEndpointNegativeTests` (Rahmen, Nachziehen und Targets prüfen ohne Einrichtung jetzt ohne Fehler zu Token). Der Strukturwächter `StructureGuardTests` blieb unverändert grün.

**Lesezeit** von `getBudgetMonth` mit 24 Monaten Kette seit dem Anker: 16 bis 17 ms (drei Läufe, eigene In-Memory-Datenbank mit 48 Entscheidungen, Kassenbuch als Fake, Test „Mit 24 Monaten Kette …“ mit Grenze 2 s). Unter 300 ms, deshalb kein Zwischenspeicher. Die echten Kassenbuch-Abfragen in der Produktion sind darin nicht gemessen.

**Gate:** `./verify.sh` VERIFY: PASS (dotnet 6981 grün, node 459 grün); `npm run test:sweeps` grün (ohne Namensmuster, Exit 0). README-Delta per `npm run check:readme-delta -- --bc budgeting` geprüft (Exit 0, Prüfung 8 für ynab-sync-t62zr, „Ganz nachlesen: keine Einträge“).

**Offen für Roman [human-eye]:** Nach dem Deploy zeigt der Dezember BBs Zu verteilen (219,70 € statt YNABs 225,65 €, darunter grau „YNAB: 225,65 €“); nach dem Kategorisieren der PayPal-Buchung vom 09.12. sollen BB und YNAB übereinstimmen und kein „YNAB: x“ dastehen.

**Sichtbare Änderung:** Route `/budget`, Handy und PC: unter „Zu verteilen“ steht nach dem Ankermonat bei Abweichung „YNAB: x“ statt „BB rechnet: x“, und die großen Zahlen sind BBs.

Follow-up: budgeting-h4r7n (Historie zeigt ohne YNAB-Ziel Bewegungen ohne Ergebnis als „noch offen“, blockt ynab-sync-t62zr). Für die Kann-Sammlung budgeting: eine Kategorie, die nur in der Kette steht und in der Kategorienliste fehlt, erscheint nach dem Anker nicht auf der Seite (in der Produktion zieht der Spiegel jede Kategorie in die Liste); das Nachziehen mit Ziel rechnet die Kette zweimal (Vergleich und Monat).

**Iteration 2 (Verifier-Fund).** Der Weg ohne YNAB-Ziel in `Api.budgetMonthFor` war nicht per Verhalten belegt (das Ergebnis wurde verworfen). Jetzt prüft der Test „Ohne YNAB-Ziel lesen Monat, Rahmen und Nachziehen …“ in `src/Tests/BudgetWithoutYnabTests.fs` je ohne Token, ohne Budget und mit Token aus Leerzeichen (Port-Fabrik wirft), dass `Ok` mit dem Monat, Zu verteilen 50,00 € aus BBs Kette und ohne Vergleichswert kommt; der Kopfkommentar der Datei nennt die Stellen jetzt richtig. Gegenprobe: Zweig `| None, Some source -> budgetMonthWithoutYnab …` per `when false` stillgelegt, der Test wurde rot („Monat erwartet, kam Kein YNAB-Token eingerichtet (Settings)“), danach zurückgesetzt. Sonst nichts geändert. `./verify.sh` erneut VERIFY: PASS; die Sweeps liefen in Iteration 1 grün, Iteration 2 berührt keine Client- oder Skript-Pfade.
