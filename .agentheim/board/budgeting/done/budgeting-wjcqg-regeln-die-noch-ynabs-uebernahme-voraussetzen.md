---
id: budgeting-wjcqg
title: "Regeln, die noch von der Übernahme aus YNAB ausgehen"
status: done
type: bug
context: budgeting
created: 2026-12-17
completed:
depends_on: [design-system-001]
blocks: []
tags: [bestandsreview, ohne-ynab]
related_adrs: [0074, 0084, 0088, 0106, 0107, 0112]
related_research: []
prior_art: [budgeting-mz7gg, budgeting-m4r3z, budgeting-sn2sn, budgeting-nyx75, budgeting-w6s2a]
---

## Why
G2 aus dem Bestandsreview budgeting vom 2026-12-17 (`.agentheim/knowledge/reviews/2026-12-17-budgeting.md`), höchste Schwere hoch. Von Roman zur Task gewählt.
Geht um Geld: Eine Kategorie mit Geld in einem künftigen Monat lässt sich deaktivieren.

## What
Ohne YNAB entsteht ein neuer Monat ohne `BudgetTakenOverFromYnab` (ADR 0107, Nachtrag 2026-12-11 Punkt 4). Einige Regeln und
Tests setzen die Übernahme oder YNABs Antwort weiter voraus.

- src/Server/Budgeting/Categories.fs:312 (auch 472, 574) | ADR 0088 Punkt 2, ADR 0107 Nachtrag 2026-12-11 Punkt 4 | hoch | `futureAssignedForOn` soll alle künftigen Monats-Streams mit Ereignissen falten statt nur die übernommenen.
  Geld in einem künftigen Monat ohne Übernahme hindert das Deaktivieren einer Kategorie oder Gruppe nicht. Im betroffenen Monat zeigt BB die Kategorie weiter an, markiert als deaktiviert. Steht seit budgeting-sn2sn in budgeting-h9c3w, dort als Randfall; ohne YNAB betrifft es jeden neuen Monat. Welche Monate in der Produktion übernommen sind, ist ungeprüft.
- src/Server/Budgeting/Assignments.fs:126 (Wirkung Domain.fs:587) | ADR 0107 Nachtrag 2026-12-11 Punkt 4 | mittel | Frage an Roman: Soll ein Monat nach dem Anker ohne Ereignis als Zugewiesen 0 zählen statt als „Zuweisungen der Periode fehlen“?
  „Zurücklegen“ mit Fälligkeit zeigt sonst bis zum Ende der Periode keinen Fehlbetrag, sobald ein Monat leer blieb. ADR 0084 (Nachtrag 2026-12-11, budgeting-m4r3z) legt das so fest; der Grund „BB hat den Monat nie gelesen“ gilt ohne YNAB nicht mehr.
- src/Server/Validation.fs:331 (auch 338, 440, 456, 474) | ADR 0074 Punkt 3 | mittel | Budget-Befehle ohne YNAB-Ziel gegen `Domain.monthWindowWithoutYnab` prüfen und sonst „Monat nicht offen“ melden.
  Bisher zog YNABs 404 die Grenze. Heute hält sie nur der Client ein, erreichbar ist der Fall also nur über einen direkten Aufruf.
- src/Client/Components/Budget/TargetEdit.fs:350 | ADR 0106, ADR 0112 | mittel | „In YNAB nicht gesnoozt“ nur zeigen, wenn BB mit YNAB läuft.
  Der Hinweis hängt nur an Target und Pause und steht deshalb heute an jedem pausierten Target.
- src/Tests/BudgetWithoutYnabTests.fs:592 (dazu 643, 654, 663) | .claude/rules/test-doctrine.md Punkt 4 | mittel | Zuweisen, Verschieben, Ausgleichen und Targets anwenden ohne Ziel je zweimal mit derselben Befehls-Id testen, erwartet ein Ereignis und jede Zeile `Written`.
  Alle Befehle in dieser Datei tragen `CommandId = None`. „Ausgleichen“ (`ToToBeBudgeted`) läuft laut review-tests ohne Ziel in keinem Test.
- src/Tests/CategoryAdminTests.fs:687 (dazu 718, CategoryGroupLayoutTests.fs:529) | .claude/rules/test-doctrine.md Punkt 3 | mittel | Deaktivieren über `categoryApiWith` mit Anker und ohne YNAB-Stand testen.
  Die Endpoint-Tests legen den laufenden Monat als YNAB-Stand an, den es für neue Monate nicht mehr gibt.

## Acceptance criteria

Deaktivieren (`Categories.futureAssignedForOn`):

- [ ] Geld in einem künftigen Monat hindert das Deaktivieren, auch wenn der Monat keine Übernahme aus YNAB hat: Geprüft werden alle Monats-Streams nach dem laufenden Monat mit mindestens einem Ereignis. Das gilt für Kategorie, Gruppe und das Umschalten auf „ohne YNAB“.
- [ ] Regressionstest über `categoryApiWith`, vor dem Fix rot. GIVEN: Anker vorhanden, kein YNAB-Stand für den laufenden Monat, Drogerie hat im laufenden Monat 0 € verfügbar und im Folgemonat 30 € zugewiesen, ohne Übernahme. WHEN: Drogerie oder ihre Gruppe deaktivieren. THEN: abgelehnt mit der vorhandenen Meldung für künftige Monate, nichts geschrieben. Intakt: ohne Geld in künftigen Monaten gelingt beides; ein künftiger Monat mit Übernahme zählt weiter.

Leerer Monat zählt 0 (Entscheidung Roman 2026-12-17, ADR 0084 Nachtrag 2026-12-17):

- [ ] Bei „Zurücklegen“ mit Fälligkeit zählt ein Periodenmonat nach dem Ankermonat ohne Ereignis als Zugewiesen 0. Bis einschließlich des Ankermonats und ohne Anker bleibt er „nicht gerechnet“ mit `PeriodAssignedMissingText`.
- [ ] Regressionstest, vor dem Fix rot. GIVEN: Target 365 € alle 3 Monate, fällig im März, Anker vor Januar, Periode ab Januar, im Januar kein Ereignis. WHEN: Februar gelesen, Vorschau und Targets anwenden. THEN: Fehlbetrag 182,50 € auf der Seite, in der Vorschau und im Bericht. Grenzfall: Ist der leere Monat der Ankermonat selbst, bleibt es bei „nicht gerechnet“.
- [ ] Ist der Anker nicht lesbar, gilt dasselbe wie bei unlesbaren Zuweisungen: Vorschau und Targets anwenden lehnen mit `PeriodAssignedUnreadableText` ab, die Seite zeigt diese Targets als nicht gerechnet und lädt trotzdem.

Monatsfenster ohne YNAB-Ziel:

- [ ] Zuweisen, Verschieben, Ausgleichen, Vorschau, Targets anwenden und Pausieren lehnen ohne YNAB-Ziel einen Monat außerhalb des Fensters mit „Monat nicht offen“ ab und halten nichts fest. Das Fenster ist dasselbe wie im Rahmen der Seite (`monthWindowWithoutYnab` aus gehaltenem Fenster, laufendem und nächstem Monat), aus einer gemeinsamen Stelle; ein nicht lesbares gehaltenes Fenster wirkt wie im Rahmen. Test: übernächster Monat abgelehnt, nächster Monat und ältester Monat des Fensters gehen. Mit YNAB-Ziel ändert sich nichts.

Hinweis am Target:

- [ ] „In YNAB nicht gesnoozt“ erscheint an einem pausierten Target nur, wenn BB mit YNAB läuft (`Model.WithoutYnab` der Budget-Seite, entschieden in `targetYnabHints`). Regressionstest, vor dem Fix rot: pausiert und ohne YNAB, kein Hinweis. Intakt: pausiert mit YNAB zeigt ihn.

Testlücken:

- [ ] Zuweisen, Verschieben, Ausgleichen (`ToToBeBudgeted`) und Targets anwenden laufen ohne Ziel in `BudgetWithoutYnabTests.fs` je zweimal mit derselben Befehls-Id: genau ein Entscheidungsereignis, jede Zeile beide Male `Written`. Wird einer dieser Tests rot, gehört der Fix in diese Task.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Refinement 2026-12-17: Alle sechs Befunde am Code nachgelesen, sie gelten. Eine Task statt mehrerer, die Änderungen sind klein und haben dieselbe Ursache.

Für den Worker:

- `queryTakenOverMonths` nicht ändern: `TakeoverWorker` und die Bezugssummen des Ankers (`loadMonthEventsUntilWith`) brauchen genau die übernommenen Monate. Für das Deaktivieren eine eigene Abfrage über die Monats-Streams, ohne N+1.
- Vortrag und Zu verteilen rechnen einen leeren Monat nach dem Anker schon als 0 (`bbMonthsWith` gibt `None`, `Domain.fs:1454` macht daraus eine leere Faltung). Die Änderung gleicht den Fehlbetrag daran an. Ort: `periodAssignedOf` bekommt den geltenden Ankermonat als Parameter, `loadPeriodAssigned` liest ihn. Seite und Befehle gehen beide darüber. `periodAssignedSum` bleibt streng.
- Das Fenster gehört in `Api.destinationWith` (Zweig ohne Ziel), nicht in `Validation.fs`: Es braucht die Datenbank. Der Anschluss in `destinationFor` ist durch einen Strukturwächter festgelegt (`StructureGuardTests.fs:856`). Fehler: `YnabError.MonthNotOpen`.
- Target ändern läuft nicht über ein Ziel (`changeCategoryTargetWith`) und bleibt, wie es ist. „Erneut senden“ liest ohne Ziel nur den Bericht und braucht keine Prüfung.
- `figures` in `categoryApiWith` liest die Kette über `liveLedgerInputPort`; der Test braucht deshalb Anker und Kategorienliste auf der übergebenen Datenbank und kommt ohne YNAB-Stand aus.
- Die Endpoint-Tests mit YNAB-Stand (`CategoryAdminTests.fs:687`, `CategoryGroupLayoutTests.fs:529`) bleiben für den Weg bis zum Ankermonat, der neue Test kommt dazu.
- README beim Integrieren nachziehen: **Zurücklegen oder Auffüllen bis**, **KategorieAktivSetzen**, **GruppeAktivSetzen**, **Budget ohne YNAB-Ziel**, **Pausiert**; dazu der Kommentar an `PeriodAssignedMissingText`.

Welche Monate in der Produktion übernommen sind, ist ungeprüft; für den Fix spielt es keine Rolle, beide Fälle sind abgedeckt.
Der Randfall aus budgeting-h9c3w (Zeile aus budgeting-sn2sn) ist mit dieser Task erledigt.

## Outcome

Die Regeln, die noch eine Übernahme aus YNAB voraussetzten, gelten jetzt auch für Monate ohne Übernahme. `./verify.sh` endet mit `VERIFY: PASS` (dotnet 7669 grün, node 539 grün). `check:readme-delta` endet mit Exit 0, „Ganz nachlesen: keine Einträge“.

**Deaktivieren.** `Categories.futureAssignedForOn` faltet alle Monats-Streams nach dem laufenden Monat mit mindestens einem Ereignis (neu: `Persistence.queryMonthsWithEventsAfter`, eine Abfrage nur über `stream_id`). Das gilt für Kategorie, Gruppe und das Umschalten auf „ohne YNAB“. `queryTakenOverMonths` ist unverändert.

**Leerer Monat zählt 0.** `Assignments.periodAssignedOf` bekommt den Monat des geltenden Ankers, `CommandHandlers.loadPeriodAssigned` liest ihn. Seite, Vorschau und Targets anwenden gehen darüber. `periodAssignedSum` bleibt streng.

**Monatsfenster.** `QueryHandlers.openMonthsWithoutYnab` ist die gemeinsame Stelle für den Rahmen der Seite (`frameWithoutYnab`) und die Befehle. `Api.destinationWith` gibt im Zweig ohne Ziel außerhalb des Fensters `YnabError.MonthNotOpen` zurück. Mit YNAB-Ziel ändert sich nichts.

**Hinweis am Target.** `TargetEdit.targetYnabHints` bekommt `Model.WithoutYnab`; ohne YNAB entfällt „In YNAB nicht gesnoozt“. `Components/Budget/State.fs` und `Moves.fs` sind nicht angefasst.

**Rot vor dem Fix** (je Test eine Zeile):
- `CategoryAdminTests`, „Geld in einem künftigen Monat ohne Übernahme hindert Kategorie und Gruppe am Deaktivieren“: erwartet die Ablehnung mit 30,00 €, kam `Ok ()`.
- `CategoryAdminTests`, „Ein künftiger Monat mit Übernahme zählt neben einem ohne Übernahme weiter“: der Februar fehlte in der Meldung.
- `LeaveYnabTests`, „eine ausgeblendete Kategorie mit BBs Soll in einem künftigen Monat ohne Übernahme bleibt aktiv“: Miete stand nicht unter den aktiv gebliebenen.
- `BudgetWithoutYnabTests`, „Bei Zurücklegen zählt ein leerer Periodenmonat nach dem Anker 0, …“: erwartet 182,50 €, kam kein Fehlbetrag.
- `BudgetAssignmentsTests`, „Ein Monat ohne Ereignis zählt nach dem Ankermonat als 0, …“: der Dezember fehlte.
- `BudgetWithoutYnabTests`, „Ist der Anker nicht lesbar, …“: die Vorschau kam mit `Ok` statt `PeriodAssignedUnreadableText`.
- `BudgetWithoutYnabTests`, „Ohne YNAB-Ziel lehnt jeder Befehl einen Monat außerhalb des Fensters …“: Zuweisen gelang.
- `BudgetWithoutYnabTests`, „Ohne gehaltenes oder mit unlesbarem Fenster …“: Zuweisen im Vormonat gelang.
- `TargetToYnabClientTests`, „Läuft BB ohne YNAB, steht an einem pausierten Target kein Hinweis zum Snooze in YNAB“: der Hinweis stand da.

Dazu intakt: Deaktivieren ohne Geld in künftigen Monaten, leerer Ankermonat bleibt nicht gerechnet, pausiert mit YNAB zeigt den Hinweis.

**Testlücken.** Zuweisen, Verschieben, Ausgleichen (`ToToBeBudgeted`) und Targets anwenden laufen ohne Ziel je zweimal mit derselben Befehls-Id. Alle vier waren sofort grün, kein Fix nötig.

**Angepasste bestehende Tests.**
- Monat jetzt außerhalb des Fensters, erwartet „Monat nicht offen“: `TargetPauseTests`, `TargetsApplyTests`, `RemotingPipelineTests` (je ein Fall, echte Uhr).
- Uhr auf den geprüften Monat gestellt, Erwartung unverändert: `MoveMoneyTests` (zwei Fälle), `WithoutYnabSwitchTests`.
- `BudgetWithoutYnabTests`, „… bis zum Kettenende …“: hält ein Fenster, das den Dezember des Folgejahrs enthält.
- `UnderfundedTests`, „Zurücklegen ohne gefalteten früheren Periodenmonat …“: eigene Datenbank, sonst hinge das Ergebnis an Ankern anderer Tests.

**Vom Worker entschieden.**
- Der Anker wird gelesen, sobald ein Target Periodenmonate braucht, auch wenn keiner davon leer ist. Ist er unlesbar, lehnt BB also immer ab.
- README: In **KategorieAktivSetzen** und **GruppeAktivSetzen** ist auch die Quelle von Verfügbar nachgezogen (nach dem Ankermonat aus der Kette, seit budgeting-mz7gg).

**Einschränkung beim unlesbaren Anker.** Ohne YNAB-Ziel braucht schon der Monat selbst den Anker. Ist er unlesbar, melden Seite, Vorschau und Targets anwenden wie bisher vorher „BBs Zahlen für diesen Monat sind nicht lesbar.“ Die Ablehnung mit `PeriodAssignedUnreadableText` und die Seite ohne Fehlbetrag greifen nur, wenn der Monat aus YNAB oder dem gespeicherten Stand kommt. So prüft es auch der Test, mit dem Monat aus dem Stand.

Kann: „Erneut senden“ ohne YNAB-Ziel liest Zu verteilen über denselben Weg. Liegt der Monat der Entscheidung außerhalb des Fensters, kommt der Bericht ohne Zu verteilen.

Der Randfall aus budgeting-h9c3w (Zeile aus budgeting-sn2sn) ist erledigt.
