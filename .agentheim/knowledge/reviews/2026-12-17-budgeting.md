# Bestandsreview budgeting, 2026-12-17

Lauf: `/architecture-review budgeting factsheets`, Stand `main` fb95c4c5. Letztes Bestandsreview des BC am 2026-12-05, seitdem
20 erledigte Tasks. Zweiter Bericht desselben Laufs: `2026-12-17-factsheets.md`.
Agents: review-backend (security, semantik Server), review-frontend (semantik Client), review-tests, review-design, je einer
über beide BCs.
Code: 245 Dateien aus den Commits der erledigten Tasks, Kerndateien zuerst, breite Dateien nur in den Teilen zum Budget.
ADRs: die gültigen mit `scope: budgeting` und `scope: global`.

Befunde: hoch 2, mittel 12, niedrig 6 (20). Ein weiterer zum Budget (`Moves.fs:137`, App-Update) steht in G1 des Berichts
factsheets, weil er dieselbe Ursache hat. Beide hohen und die mittleren aus G1 bis G3 sind am Code nachgelesen, die mittleren
aus G4 und G5 nicht einzeln. Kein Test und kein Build gelaufen, nichts im Browser nachgestellt.

Security: kein Befund. Bobs Grenzen, die Drosselung vor dem Token und `skipPipeline` sind eingehalten.

## G1 Nach „Minus ausgleichen“ und „decken“ rechnet das Feld Zugewiesen mit dem alten Wert (hoch, 2 Befunde, budgeting)

Task: budgeting-tzvbs

Verschieben, Erneut senden und Targets anwenden tragen ihren Bericht sofort in den Monat ein, die beiden Wege über `assignMany`
nicht. Die Zuweisung geht absolut hinaus und nennt den gesehenen Stand nicht, der Server kann den Fehler also nicht erkennen.

src/Client/Components/Budget/State.fs:1016 (dazu 1029-1031, 1055-1071) | README budgeting „Veralteter Monat“, ADR 0078 Punkt 5 | hoch | Berichte aus „Minus ausgleichen“, „decken“ und ihrem Rückgängig vor dem Neu-Lesen mit `withReport` eintragen.
  Bis zum Neu-Lesen zeigt das Feld den alten Wert und ist bedienbar. „+10“ sendet „alt + 10“ und nimmt das Ausgleichen dieser Kategorie zurück. Scheitert das Neu-Lesen, bleibt das Fenster offen.
src/Client/Components/Budget/Moves.fs:56 (dazu State.fs:1257-1258) | ADR 0078 Punkt 5 | mittel | Laufende Aufrufe von „decken“ und „Minus ausgleichen“ in `moveRunning` aufnehmen und beide Wege über `moveGate` starten.
  „decken“ startet auch bei wartender Zuweisungs-Schlange, und das Feld nimmt Eingaben an, während das Decken läuft. Wie oft die Reihenfolge am Server so ausfällt, ist ungeprüft.

## G2 Regeln, die noch von der Übernahme aus YNAB ausgehen (hoch, 6 Befunde, budgeting)

Task: budgeting-wjcqg

Ohne YNAB entsteht ein neuer Monat ohne `BudgetTakenOverFromYnab` (ADR 0107, Nachtrag 2026-12-11 Punkt 4). Einige Regeln und
Tests setzen die Übernahme oder YNABs Antwort weiter voraus.

src/Server/Budgeting/Categories.fs:312 (auch 472, 574) | ADR 0088 Punkt 2, ADR 0107 Nachtrag 2026-12-11 Punkt 4 | hoch | `futureAssignedForOn` soll alle künftigen Monats-Streams mit Ereignissen falten statt nur die übernommenen.
  Geld in einem künftigen Monat ohne Übernahme hindert das Deaktivieren einer Kategorie oder Gruppe nicht. Im betroffenen Monat zeigt BB die Kategorie weiter an, markiert als deaktiviert. Steht seit budgeting-sn2sn in budgeting-h9c3w, dort als Randfall; ohne YNAB betrifft es jeden neuen Monat. Welche Monate in der Produktion übernommen sind, ist ungeprüft.
src/Server/Budgeting/Assignments.fs:126 (Wirkung Domain.fs:587) | ADR 0107 Nachtrag 2026-12-11 Punkt 4 | mittel | Frage an Roman: Soll ein Monat nach dem Anker ohne Ereignis als Zugewiesen 0 zählen statt als „Zuweisungen der Periode fehlen“?
  „Zurücklegen“ mit Fälligkeit zeigt sonst bis zum Ende der Periode keinen Fehlbetrag, sobald ein Monat leer blieb. ADR 0084 (Nachtrag 2026-12-11, budgeting-m4r3z) legt das so fest; der Grund „BB hat den Monat nie gelesen“ gilt ohne YNAB nicht mehr.
src/Server/Validation.fs:331 (auch 338, 440, 456, 474) | ADR 0074 Punkt 3 | mittel | Budget-Befehle ohne YNAB-Ziel gegen `Domain.monthWindowWithoutYnab` prüfen und sonst „Monat nicht offen“ melden.
  Bisher zog YNABs 404 die Grenze. Heute hält sie nur der Client ein, erreichbar ist der Fall also nur über einen direkten Aufruf.
src/Client/Components/Budget/TargetEdit.fs:350 | ADR 0106, ADR 0112 | mittel | „In YNAB nicht gesnoozt“ nur zeigen, wenn BB mit YNAB läuft.
  Der Hinweis hängt nur an Target und Pause und steht deshalb heute an jedem pausierten Target.
src/Tests/BudgetWithoutYnabTests.fs:592 (dazu 643, 654, 663) | .claude/rules/test-doctrine.md Punkt 4 | mittel | Zuweisen, Verschieben, Ausgleichen und Targets anwenden ohne Ziel je zweimal mit derselben Befehls-Id testen, erwartet ein Ereignis und jede Zeile `Written`.
  Alle Befehle in dieser Datei tragen `CommandId = None`. „Ausgleichen“ (`ToToBeBudgeted`) läuft laut review-tests ohne Ziel in keinem Test.
src/Tests/CategoryAdminTests.fs:687 (dazu 718, CategoryGroupLayoutTests.fs:529) | .claude/rules/test-doctrine.md Punkt 3 | mittel | Deaktivieren über `categoryApiWith` mit Anker und ohne YNAB-Stand testen.
  Die Endpoint-Tests legen den laufenden Monat als YNAB-Stand an, den es für neue Monate nicht mehr gibt.

## G3 Regel-Formular zeigt alte Kategorien (mittel, 1 Befund, budgeting, categorization)

Task: budgeting-rfa0h

src/Client/State.fs:577 (dazu 984-985; Overview/State.fs:289) | .claude/rules/elmish-state.md „RouteChanged Data-Loading“ | mittel | Die Kategorien der Regeln nach einer Änderung unter „Kategorien verwalten“ als veraltet markieren oder beim Betreten still neu lesen.
  Geladen wird einmal je App-Sitzung. Eine neu angelegte oder umbenannte Kategorie fehlt im Regel-Formular bis zum Neuladen der App. Gleiche Ursache bei der Reihenfolge im Sheet „Angepinnt“.

## G4 Budget-Ansichten uneinheitlich (mittel, 6 Befunde, budgeting)

Task: keine, Kann-Sammlung budgeting (budgeting-h9c3w)

Überwiegend schon bekannt: „Abbrechen“, Köpfe und „Ohne Empfänger“ stehen in budgeting-h9c3w (G4 vom 2026-12-05), der
Unterseiten-Kopf dort auch einzeln, die Suche mit Lupe und die Zahl am Chip in budgeting-wnkgj. Neu sind die Befunde zum Feld
„Name“ und zum Platzhalter.

src/Client/Components/Budget/CategoriesView.fs:331 | standards/frontend/styleguide.md §5 Input | mittel | Das Feld „Name“ über `Input.groupFor` bauen und `State`, `AriaInvalid` und `DescribedBy` aus `nameError` setzen.
src/Client/Components/Budget/CategoriesView.fs:408, TargetCheckView.fs:388 | standards/frontend/styleguide.md §2 und §5 Button | mittel | „Abbrechen“ neben der Hauptaktion als `Button.Outline` setzen.
src/Client/Components/Budget/CategoriesView.fs:75 (auch 428), HistoryView.fs:158, TargetCheckView.fs:405 | standards/frontend/styleguide.md §4 und §5 Detail | mittel | Unterseiten über `PageHeader.top`, Panelköpfe über die Köpfe aus `Detail` bauen.
src/Client/Components/Budget/InspectorView.fs:48 | standards/frontend/styleguide.md §8 | niedrig | „Ohne Empfänger“ durch „ohne Payee“ ersetzen.
src/Client/Components/Budget/View.fs:322, TargetsView.fs:291 | standards/frontend/styleguide.md §6 | niedrig | Platzhalter in Zeilenform statt Spinner, „…“ statt drei Punkten.
src/Client/Components/Budget/MonthView.fs:498 (auch 526) | standards/frontend/styleguide.md §5 Input `searchField` | niedrig | Suche über `Input.searchField`, Zahl der Chips über `ChipBar.chipWith`.

## G5 Kleinkram: Tests und Meldungen (mittel, 5 Befunde, budgeting)

Task: keine, Kann-Sammlung budgeting (budgeting-h9c3w)

scripts/layout-states.mjs:1243 (dazu 1134) | .claude/rules/test-doctrine.md Punkt 5 und 8 | mittel | `budget-kopf-bb-rechnet` auf den Betrieb ohne YNAB umstellen; den heutigen Kopf bei 1440 px mit Überziehung misst kein Zustand.
scripts/reports.test.mjs:138 | .claude/rules/test-doctrine.md Punkt 2 und 5 | mittel | `[flow:report-gruppen]` löschen, das Verhalten prüft `ReportsClientTests.fs:279` schon durch `update`.
scripts/layout-states.mjs:101 (und neun weitere Dateien) | CLAUDE.md „Laufzeitfallen“ | niedrig | Eine gemeinsame Budget-Fixture nach dem Muster von `scripts/factsheet-fixture.mjs`.
scripts/move-money.test.mjs:223 (dazu layout-states.mjs:1191, budget-page.test.mjs:360) | ADR 0112 Punkt 3 | niedrig | Tests zu „Erneut senden“ beim Rückbau von YNAB mitlöschen.
src/Server/Budgeting/Categories.fs:351 | standards/backend/overview.md Konventionen | niedrig | Bei gescheitertem Schreiben `LocalWriteFailed` statt `LocalReadFailed`, ohne doppeltes „Nicht gespeichert: “ (schon in budgeting-h9c3w, G7 vom 2026-12-05).
