---
id: budgeting-rfa0h
title: "Regel-Formular zeigt alte Kategorien bis zum Neuladen der App"
status: backlog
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
