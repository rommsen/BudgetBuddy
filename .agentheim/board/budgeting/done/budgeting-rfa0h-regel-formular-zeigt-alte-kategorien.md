---
id: budgeting-rfa0h
title: "Regel-Formular zeigt alte Kategorien bis zum Neuladen der App"
status: done
type: bug
context: budgeting
created: 2026-12-17
completed:
depends_on: [design-system-001]
blocks: []
tags: [bestandsreview, client, kategorien]
related_adrs: [0088, 0111]
related_research: []
prior_art: [budgeting-h5n8x, budgeting-w9yt4, budgeting-sn2sn]
---

## Why
G3 aus dem Bestandsreview budgeting vom 2026-12-17 (`.agentheim/knowledge/reviews/2026-12-17-budgeting.md`), höchste Schwere mittel. Von Roman zur Task gewählt.
Stört im Alltag: Eine neu angelegte oder umbenannte Kategorie fehlt im Regel-Formular.

## What
- src/Client/State.fs:577 (dazu 984-985; Overview/State.fs:289) | .claude/rules/elmish-state.md „RouteChanged Data-Loading“ | mittel | Die Kategorien der Regeln nach einer Änderung unter „Kategorien verwalten“ als veraltet markieren oder beim Betreten still neu lesen.
  Geladen wird einmal je App-Sitzung. Eine neu angelegte oder umbenannte Kategorie fehlt im Regel-Formular bis zum Neuladen der App. Gleiche Ursache bei der Reihenfolge im Sheet „Angepinnt“.

## Acceptance criteria

Regel-Formular (`src/Client/State.fs`, `RulesMsg LoadCategories`):

- [ ] Die Kategorien der Regeln werden bei jedem Betreten des Tabs „Regeln“ und bei jedem „Regel anlegen“ an einer Buchung neu gelesen, auch wenn schon welche da sind. Der vorhandene Stand bleibt bis zur Antwort stehen, es erscheint kein Ladezustand, und ein offener Entwurf bleibt unverändert.
- [ ] Läuft schon ein Abruf, startet trotzdem ein neuer, und nur die Antwort auf den zuletzt gestarteten zählt (Nummer wie `CategoriesGeneration` im Kassenbuch). Scheitert das Neu-Lesen, bleibt der alte Stand ohne Meldung stehen; ohne alten Stand steht der Fehler wie heute mit „Erneut versuchen“.
- [ ] Regressionstest (Root-`updateWith` mit Port unter .NET, Kommentar nennt den Bug), vor dem Fix rot. GIVEN: Kategorien der Regeln geladen mit „Essen“. WHEN: Unter „Kategorien verwalten“ wird „Essen“ zu „Lebensmittel“, danach Tab „Regeln“ betreten, der Port liefert die neue Liste. THEN: Das Formular bietet „Lebensmittel“ an. Derselbe Fall über „Regel anlegen“ an einer Buchung.
- [ ] Intakt: Direktaufruf des Tabs „Regeln“ lädt die Kategorien, sobald die Einstellungen da sind, und der Fall mit gescheiterten Einstellungen bleibt, wie er ist.

Sheet „Angepinnt“ (`src/Client/Components/Overview/State.fs`):

- [ ] Die Reihenfolge der Kategorien wird bei jedem Öffnen des Sheets neu gelesen. Bis zur Antwort und nach einem Fehler gilt die zuletzt gelesene. Regressionstest, vor dem Fix rot: Sheet öffnen, schließen, wieder öffnen mit geänderter Reihenfolge, die Liste folgt der neuen.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Refinement 2026-12-17: Am Code nachgelesen, der Befund gilt. `rulesCategoriesDue` lädt nur bei `NotAsked` und `Failure`, das Sheet nur bei `CategoryOrder.IsNone`.

- Bei jedem Betreten lesen statt nach einer Änderung als veraltet markieren: Das deckt auch Änderungen auf einem anderen Gerät ab. Die Liste kommt aus BBs Datenbank, ohne YNAB.
- Das Kassenbuch liest seine Kategorien beim Betreten schon neu (`pageLoadCmd Ledger`) und ist Vorbild. Die Frische-Regel mit zwei Minuten (`EnsureCategoriesFresh`) hier nicht übernehmen: In der Zeit fehlte die neue Kategorie weiter.
- `OverviewPinsTests.fs:298` erwartet heute, dass ein zweites Öffnen nicht lädt. Diese Erwartung kehrt sich um. Tests zum einmaligen Laden in `RulesListTests.fs:756` und `LedgerCategoriesAwaitSettingsTests.fs:158` prüfen und anpassen.
- Keine sichtbare Änderung, keine Skizze.

## Outcome

Die Kategorien des Regel-Formulars und die Reihenfolge im Sheet „Angepinnt“ werden nicht mehr einmal je App-Sitzung gelesen. `./verify.sh` endet mit `VERIFY: PASS` (dotnet 7704 grün, node 539 grün). README-Delta mit `npm run check:readme-delta -- --bc budgeting` geprüft (Exit 0, „ganz nachlesen“: keine Einträge).

**Regel-Formular**
- `src/Client/State.fs`, Zweig `RulesMsg LoadCategories`: liest bei Einstellungen `Success` immer neu, mit neuer Nummer (`Rules.CategoriesGeneration + 1`, Vorbild `CategoriesGeneration` im Kassenbuch). Ein vorhandener `Success` bleibt bis zur Antwort stehen, sonst `Loading`. Bei gescheiterten Einstellungen bleibt ein vorhandener Stand (`RemoteData.lateFailure`), ohne Stand der Fehler wie bisher, dazu `LoadSettings`. Betreten des Tabs (`pageLoadCmd LedgerRules`) und „Regel anlegen“ (`OpenRuleForEntry`) schicken diese Nachricht schon heute, sie lädt jetzt jedes Mal.
- `rulesCategoriesDue` bleibt nur für das Nachholen in `SettingsLoaded` (Direktaufruf des Tabs mit wartenden Einstellungen), Kommentar angepasst.
- `src/Client/Components/Rules/Types.fs` und `State.fs`: Feld `CategoriesGeneration`, Nachricht `CategoriesLoaded of generation * Result`; eine Antwort mit älterer Nummer fällt weg. Ein gescheitertes Neu-Lesen lässt den Stand ohne Meldung stehen (`lateFailure`, wie bisher), ohne Stand Fehler mit „Erneut versuchen“. Ein offener Entwurf (`Panel`) wird nicht angefasst.

**Sheet „Angepinnt“**
- `src/Client/Components/Overview/State.fs`: `PinSheetOpened` gibt immer `LoadCategoryOrder` zurück. `CategoryOrderLoaded (Error _)` lässt die zuletzt gelesene Reihenfolge stehen (wie bisher), bis zur Antwort gilt sie ebenfalls.

**Tests**
- Neu `src/Tests/RulesCategoriesReloadTests.fs` (Root-`updateWith` mit Port unter .NET): Umbenennung „Essen“ zu „Lebensmittel“ über Betreten des Tabs (`UrlChanged ["ledger"; "rules"]`) und über „Regel anlegen“ an einer Buchung (`RuleFromEntryRequested`, Entwurf bleibt gleich); zwei Abrufe, ältere Antwort kommt zuletzt und ersetzt nicht; gescheitertes Neu-Lesen ohne Meldung; ohne Stand Fehler; gescheiterte Einstellungen lassen den Stand stehen.
- `src/Tests/OverviewPinsTests.fs`: neuer Fall „Jedes Öffnen liest die Reihenfolge neu, bis zur Antwort und nach einem Fehler gilt die zuletzt gelesene“; im alten Fall entfällt die Erwartung „schon bekannt“ (zweites Öffnen lädt nicht).
- Angepasst: `RulesListTests.fs` (Test zum einmaligen Laden heißt jetzt „Die Kategorien laden bei jedem Aufruf neu, ein vorhandener Stand bleibt stehen, auch ohne YNAB“), `CategoriesLoaded (0, …)` dort, `LedgerCategoriesAwaitSettingsTests.fs` erwartet `CategoriesLoaded (1, Ok [])`.
- Rot vor dem Fix: 5 der 6 neuen Rules-Tests, etwa „Nach einer Umbenennung bietet das Formular beim Betreten des Tabs Regeln den neuen Namen an“ mit „keine passende Nachricht innerhalb von 3000 ms“ (kein Abruf bei vorhandenem Stand); „Scheitern die Einstellungen, bleibt ein vorhandener Stand stehen …“ rot, weil der Stand durch `Failure` ersetzt wurde. Der Pins-Test war rot an „zweites Öffnen liest neu“ (`NoPinEffect` statt `LoadCategoryOrder`). Der sechste Test (ohne Stand Fehler) ist ein Intakt-Fall und war vorher grün.

**Vom Worker entschieden**
- Gescheiterte Einstellungen bei vorhandenem Stand: der Stand bleibt (`lateFailure`) statt eines Fehlers in der Auswahl. Grund: Kriterium „Scheitert das Neu-Lesen, bleibt der alte Stand ohne Meldung stehen“.
- Für die Reihenfolge im Sheet gibt es keine Abrufnummer (die Task verlangt sie nur für das Formular). Kann: zwei schnelle Öffnungen mit vertauschten Antworten könnten die ältere Reihenfolge zeigen.
- Kann: Laden die Einstellungen gerade (`Loading`), während ein Stand da ist und der Tab betreten wird, liest BB nicht neu, und `SettingsLoaded` holt bei vorhandenem Stand nichts nach. Selten (nur direkt nach Speichern unter Einstellungen).

Keine sichtbare Änderung, keine Skizze.
