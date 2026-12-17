---
id: factsheets-rrdhb
title: "Sprünge zwischen Steckbrief, Budget und Kassenbuch führen an die falsche Stelle"
status: done
type: bug
context: factsheets
created: 2026-12-17
completed:
depends_on: [design-system-001]
blocks: []
tags: [bestandsreview, client, navigation]
related_adrs: [0116]
related_research: []
prior_art: [factsheets-zpdet]
---

## Why
G3 aus dem Bestandsreview factsheets vom 2026-12-17 (`.agentheim/knowledge/reviews/2026-12-17-factsheets.md`), höchste Schwere hoch. Von Roman zur Task gewählt.
Stört im Alltag: Der Zurück-Knopf führt auf eine andere Seite, als er nennt.

## What
- src/Client/State.fs:703 und 1221 (Auslöser View.fs:225 und 229, State.fs:1324) | README factsheets „Sprünge zwischen Budget, Steckbriefen und Kassenbuch“ | hoch | Den Sprung an die Stelle im Verlauf binden oder Rückwege von Unterseiten als Schritt zurück ausführen.
  Steckbrief, „Buchungen der Kategorie“, Tab „Regeln“, Tab „Buchungen“: „‹ Steckbriefe“ führt zu „Regeln“. Ebenso über „Kategorien verwalten“ im Budget.
- src/Client/Components/Factsheets/Types.fs:858 (Wirkung Budget/State.fs:634-636) | README factsheets „Sprünge“ | mittel | „Kategorie im Budget ›“ nur anbieten, wenn der Monat die Kategorie zeigt, oder im Budget melden, dass sie fehlt.

## Acceptance criteria

Zurück-Knopf nach einem Sprung (`src/Client/State.fs`, `JumpBack`):

- [ ] „‹ Budget“ und „‹ Steckbriefe“ führen immer auf die Seite, die sie nennen, gleich welche Seiten seit dem Sprung besucht wurden. Der Ausgangspunkt steht dort wie heute wieder da (im Budget Monat, Kategorie und Tab, auf Steckbriefe gewählter Steckbrief, Sortierung und Filter), und der Sprung ist vom Stapel.
- [ ] Liegt der Ausgangspunkt im Verlauf direkt davor, geht der Knopf wie heute einen Schritt im Verlauf zurück und legt keinen neuen Eintrag an. Nur wenn seit dem Sprung eine andere Seite dazwischen lag, geht er mit einem neuen Eintrag zum Ausgangspunkt.
- [ ] Nach einem solchen Rückweg mit neuem Eintrag gilt dieselbe Regel auch für die Sprünge darunter im Stapel: Budget, Steckbrief, Buchungen, Tab „Regeln“, Tab „Buchungen“, „‹ Steckbriefe“, „‹ Budget“ endet im Budget.
- [ ] Geste und Browser-Zurück bleiben unverändert: je ein Schritt im Verlauf.
- [ ] Regressionstest, vor dem Fix rot. GIVEN: Steckbrief, „Buchungen der Kategorie ›“, Tab „Regeln“, Tab „Buchungen“. WHEN: „‹ Steckbriefe“. THEN: Die Seite Steckbriefe mit dem gewählten Steckbrief, nicht „Regeln“. Derselbe Test über Steckbrief, „Kategorie im Budget ›“, „Kategorien verwalten“, zurück zum Budget, „‹ Steckbriefe“.
- [ ] Die Aufzählung `jumpStackTests` (`FactsheetsLinkingTests.fs`) bekommt als Schritte den Wechsel zwischen „Buchungen“ und „Regeln“ sowie Budget und „Kategorien verwalten“. Orakel bleibt der nachgebaute Verlauf: Der Knopf führt auf die Seite, die er nennt; der Schritt im Verlauf nur, wenn sie direkt davor liegt.

„Kategorie im Budget ›“:

- [ ] Die Zeile steht nur an einem Steckbrief, dessen Kategorie aktiv ist (`AnchorState.Active`). Bei deaktivierter, in YNAB gelöschter oder fehlender Kategorie fehlt sie. „Buchungen der Kategorie ›“ bleibt in jedem Fall. Test je `AnchorState`, vor dem Fix rot für deaktiviert und gelöscht.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Refinement 2026-12-17: Beide Befunde am Code nachgelesen, sie gelten.

- Ursache: `jumpBackOn` zeigt den Knopf, sobald die aktuelle Seite das Ziel des obersten Sprungs ist. `JumpBack` geht aber blind einen Schritt im Verlauf zurück, und der führt nach einem Umweg auf den Umweg.
- Vorschlag: Der Sprung merkt sich, ob sein Ziel seither verlassen wurde (an `UrlChanged`, wenn nicht zum Ausgangspunkt). Dann nimmt der Knopf `NavigateTo` zum Ausgangspunkt, und die übrigen Sprünge im Stapel gelten ebenfalls als verlassen, weil ihr Platz im Verlauf nicht mehr direkt davor liegt. `afterPageChange` nimmt den Sprung in beiden Fällen vom Stapel und stellt den Stand wieder her.
- Verworfen: die Tabs „Buchungen“ und „Regeln“ im Verlauf ersetzen statt anhängen. Das löst nur diesen einen Umweg und ändert Browser-Zurück im Kassenbuch.
- Der heutige Test verlangt, dass „Zurück“ nie ein `NavigateTo` schickt. Das gilt weiter für den direkten Fall, für den Umweg nicht mehr.
- Eine deaktivierte Kategorie mit Geld zeigt das Budget noch an, die Zeile fehlt am Steckbrief trotzdem. Das ist hingenommen: Deaktivieren geht nur ohne Geld, der Fall ist selten.
- Keine Skizze nötig, der Knopf sieht aus wie heute.
- README beim Integrieren nachziehen: **Sprünge zwischen Budget, Steckbriefen und Kassenbuch**, **Übersicht der Steckbriefe** („fehlt ohne Namen der Kategorie“).

## Outcome

`./verify.sh` endet mit `VERIFY: PASS (dotnet 7657 grün, node 539 grün, dotnet build, npm run build, guard:classes, guard:tokens grün)`. Das README_DELTA besteht `npm run check:readme-delta -- --bc factsheets` mit Exit 0 („ganz nachlesen“: keine Einträge).

**Zurück-Knopf** (`src/Client/State.fs`)
- Ursache wie im Refinement: `JumpBack` ging blind einen Schritt im Verlauf zurück, nach einem Umweg auf den Umweg.
- Die Wurzel führt mit, was sie über den Browser-Verlauf weiß: `HistoryTrail` in `State.Linking` (Seiten davor und dahinter, angekündigter Wechsel). `NavigateTo` kündigt jeden Wechsel an (Eintrag dazu oder ersetzt, aus `routeNavigation`), `UrlChanged` rechnet den Verlauf über die reine Funktion `trailAfter` nach. Ein Wechsel ohne Ankündigung ist ein Schritt zurück oder vorwärts; passt keins oder ist die Richtung nicht zu erkennen (dieselbe Seite davor und dahinter), gilt nichts als bekannt.
- `JumpBack`: Steht der Ausgangspunkt des obersten Sprungs sicher direkt davor, `Cmd.navigateBack` wie bisher, sonst `NavigateTo` zum Ausgangspunkt (neuer Eintrag). `afterPageChange` nimmt den Sprung in beiden Fällen vom Stapel und stellt den Stand wieder her (unverändert). Nach dem Rückweg mit neuem Eintrag liegt davor der Umweg, also gehen die Sprünge darunter ebenfalls mit neuem Eintrag. Geste und Browser-Zurück sind unverändert.
- Vom Worker entschieden: statt des Vorschlags im Refinement (Sprung merkt sich „verlassen“) der nachgerechnete Verlauf. Grund: mit der Markierung hätte der Knopf auch nach Umweg und anschließendem Browser-Zurück (oder nach „‹ Budget“ aus einer Buchung, Budget-Historie, Target-Check) einen neuen Eintrag angelegt, obwohl der Ausgangspunkt direkt davor liegt; Kriterium 2 verlangt dort den Schritt.

**„Kategorie im Budget ›“** (`src/Client/Components/Factsheets/Types.fs`, `jumpRowsOf`): nur bei `AnchorState.Active` mit Namen. „Buchungen der Kategorie ›“ bleibt immer.

**Tests** (`src/Tests/FactsheetsLinkingTests.fs`)
- `jumpStackTests` mit neuen Schritten „Regeln“, „Buchungen“, „Kategorien verwalten“, zurück zum Budget und Browser-Vorwärts. Orakel ist der nachgebaute Verlauf (jeder `NavigateTo` legt einen Eintrag an, auch auf dieselbe Seite, wie Feliz.Router): der Knopf führt auf die Seite, die er nennt; direkt davor ein Schritt, sonst ein neuer Eintrag; ist die Richtung eines Browser-Schritts nicht zu erkennen, darf der Knopf statt des Schritts einen neuen Eintrag anlegen, nie aber auf eine andere Seite gehen. Zwei Läufe: mit Navigation Tiefe 5, ohne Navigation Tiefe 7 (ein Umweg samt beiden Rückwegen braucht 6).
- Regressionstests, vor dem Fix rot: „Nach einem Umweg über „Regeln“ oder „Kategorien verwalten“ führt „‹ Steckbriefe“ zum gewählten Steckbrief“ (rot: landete auf `LedgerRules` statt `Factsheets`); „Budget, Steckbrief, Buchungen, „Regeln“, „Buchungen“, „‹ Steckbriefe“, „‹ Budget“ endet im Budget …“ (rot: nach dem ersten Zurück stand man auf „Regeln“ ohne Knopf); „Ist die Stelle im Verlauf nicht eindeutig, führt der Knopf trotzdem auf die genannte Seite“ (rot: `BudgetCategories` statt `Factsheets`); die Aufzählung (rot: Knopf-Schritt auf den Umweg). „Im Detail des Steckbriefs: zur Kategorie im Budget nur bei aktiver Kategorie, zu den Buchungen immer“ war rot für „in BB deaktiviert“ (und gelöscht).
- Gegenprobe in `trailAfter`, je Mutant rot: Zweig „dieselbe Seite davor und dahinter“ entfernt; Zweig „vorwärts“ entfernt; bei Mehrdeutigkeit den Rest der Seiten behalten statt nur der verlassenen Seite.

Kann: Ein Sprung über mehrere Einträge auf einmal (langes Drücken auf Browser-Zurück) oder eine von Hand getippte URL kann der App eine falsche Stelle im Verlauf vortäuschen, wenn dieselbe Seite mehrfach im Verlauf steht; der Knopf ginge dann einen Schritt auf eine andere Seite. Heute ebenso, sehr selten, in der PWA ohne Browser-Leiste kaum erreichbar.
