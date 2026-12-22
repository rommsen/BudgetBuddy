# Bestandsreview budgeting, 2026-12-22

Lauf: `/architecture-review ledger budgeting`, Stand `main` 457cb440. Letztes Bestandsreview des BC am 2026-12-17, seitdem
6 erledigte Tasks. Zweiter Bericht desselben Laufs, dort stehen auch die Befunde, die beide BCs treffen: `2026-12-22-ledger.md`.
Agents: review-backend, review-frontend, review-tests, review-design über beide BCs, dazu testweise review-complexity (neu).
Code: 240 Dateien aus den Commits der erledigten Tasks, breite Dateien nur in Teilen. Die Reports hat der Komplexitäts-Agent
nicht gelesen.

Befunde: hoch 0, mittel 3, niedrig 10 (13). Kein hoher. G1 und die tragenden Aussagen aus G3 sind am Code nachgelesen, der Rest nicht einzeln. Kein
Test und kein Build gelaufen. Zeilenersparnisse sind Schätzungen des Agents.

## G1 „Zu verteilen“ und der Monat werden auf zwei Wegen gerechnet (mittel, 3 Befunde, budgeting)

Task: keine, Kann-Sammlung budgeting (budgeting-h9c3w)

- src/Server/Budgeting/QueryHandlers.fs:357 (auch 376, 434, 467; Domain.fs:846, 862) | ADR 0107 Nachtrag Stufe 2, review-complexity 3 | mittel | Nach dem Ankermonat den Monat aus `monthOfChain` unverändert zeigen, `bbMonthOf` und `derivedToBeBudgeted` nur für den gespeicherten YNAB-Stand.
  Von review-backend und review-complexity unabhängig gefunden. Steht eine Kategorie mit Soll nicht in der Kategorienliste, wird ihr Soll zweimal abgezogen. Ein heutiger Weg in diesen Zustand ist nicht gefunden.
- src/Server/Budgeting/CommandHandlers.fs:249 (Aufrufer 608, 628, 675, 715) | review-complexity 6 und 2 | mittel | Zuweisen, Verschieben, Ausgleichen und Pausieren nur mit Soll, Kategorienliste und Targets planen.
  Der Kommentar verspricht, ein Lesefehler im Kassenbuch halte sie nicht auf. Seit der Monat aus der Kette kommt, gibt `bbPlanMonthWith` den Fehler weiter. Vorher ADR 0107 Nachtrag Stufe 2 gegenlesen.
- src/Server/Budgeting/QueryHandlers.fs:919 (mit 854, Persistence.fs:1636) | ADR 0107 Punkt 4 | niedrig | In den Summen bis zum Anker auch Monate ohne Übernahme zählen oder Zuweisen dort ablehnen.

## G2 Geld bewegen: zwei Automaten für denselben Befehl (mittel, 1 Befund, budgeting)

Task: keine, Kann-Sammlung budgeting (budgeting-h9c3w)

- src/Client/Components/Budget/Overspent.fs:239 (dazu Balance.fs:140, Types.fs:417, 419, 479, 482, 486, 490, State.fs:959, 996) | review-complexity 3 und 4 | mittel | Ein gemeinsamer Lauf für „Minus ausgleichen“ und „decken“, die laufende Bewegung in einem Feld.
  Laut Agent mussten Korrekturen doppelt gebaut werden (0db54cdd, ee35404b), eine kam bei „decken“ erst später (24abf155, 8611a771). Rund 250 bis 300 Zeilen weniger.

## G3 Reste von YNAB im Budget (niedrig, 4 Befunde, budgeting)

Task: keine, Kann-Sammlung budgeting (budgeting-h9c3w)

- src/Shared/Budgeting.fs:372 (dazu 968, 1136, Domain.fs:1484, TargetsView.fs:179, Moves.fs:438, Balance.fs:312) | ADR 0119 Punkt 1 und 2, review-complexity 1 | niedrig | Antworten auf Befehle ohne `Failed`, `ChangedInYnab`, `WithdrawnInBb`, tote Client-Zweige löschen. Rund 200 bis 250 Zeilen weniger (teilweise bekannt, budgeting-h9c3w).
- src/Server/Budgeting/EventMigrationProbe.fs:310 (dazu EventMigration.fs) | review-complexity 1 | niedrig | Die Probe löschen (396 Zeilen, nur Tests rufen sie), die Startmigration erst nach einer Prüfung der Sicherungen.
- src/Client/Components/Budget/Month.fs:383 (dazu 389, State.fs:38, 414, 808, 979, 1014) | review-complexity 1, budgeting-README | niedrig | Das Nachlesen des Rahmens nach einer Bewegung im letzten Monat streichen. Kein Weg in der Produktion schreibt das gehaltene Fenster (`holdMonthWindowOn` nur aus Tests).
- src/Tests/TargetChangeTests.fs:215 (auch 233) | .claude/rules/test-doctrine.md Punkt 6 | niedrig | Zusicherung gegen `targetWrites` streichen, danach `EventTypes.targetWrites` löschen.

## G4 Target-Formular und Pause doppelt (niedrig, 2 Befunde, budgeting)

Task: keine, Kann-Sammlung budgeting (budgeting-h9c3w)

- src/Client/Components/Budget/Types.fs:697 (dazu 644, TargetCheck.fs `changePanel`, TargetEdit.fs `changeForm`) | review-complexity 3 | niedrig | Die doppelten Nachrichten des Target-Formulars zu einer mit Herkunft zusammenlegen. Rund 120 bis 150 Zeilen weniger.
- src/Client/Components/Budget/TargetsPause.fs:1 (dazu Types.fs:37, 427) | review-complexity 3 und 4 | niedrig | Pausieren aus Inspektor und Vorschau über eine Antwort mit Herkunft. Rund 60 bis 80 Zeilen weniger.

## G5 Kleinkram (niedrig, 3 Befunde, budgeting)

Task: keine, Kann-Sammlung budgeting (budgeting-h9c3w)

- src/Client/Components/Reports/Types.fs:762 | standards/frontend/styleguide.md §8, ADR 0119 | niedrig | „Die Einnahmen sind noch nicht geladen. In ein paar Sekunden erneut laden.“ statt „Inflow: Ready to Assign“.
- src/Server/Budgeting/Categories.fs:316 | src/Shared/Domain.fs:866 | niedrig | `LocalWriteFailed` statt `LocalReadFailed` (bekannt, G5 vom 2026-12-17 in budgeting-h9c3w).
- src/Server/Budgeting/QueryHandlers.fs:96 (auch Persistence.fs:1518, 1557) | .claude/rules/partielle-zugriffe.md | niedrig | `List.reduce` durch `sumMoney`, `List.exactlyOne` durch ein `match` ersetzen.

## Fragen an Roman aus dem Komplexitäts-Review

1. Soll das Blättern im Budget mit Mai 2026 beginnen statt mit leeren Monaten davor? Das kostet fast nichts. Oder mit Dezember 2026: dann fällt der Rechenweg für den YNAB-Stand weg, und die Budget-Ansicht von Mai bis November auch.
2. Brauchst du das Pausieren in der Vorschau von „Targets anwenden“? Abwählen verhindert die Zuweisung schon, pausieren geht im Inspektor. Der zweite Ort kostet rund 300 Zeilen und 500 Zeilen Tests.
3. Darf „Anpassen …“ auf „Targets prüfen“ den Tab Target der Kategorie öffnen statt ein zweites Formular (ADR 0082 Punkt 11, Targets prüfen als eigene Seite)? Rund 250 bis 350 Zeilen weniger, dafür verlässt du die Liste.
