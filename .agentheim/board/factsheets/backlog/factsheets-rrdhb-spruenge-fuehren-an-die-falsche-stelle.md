---
id: factsheets-rrdhb
title: "Sprünge zwischen Steckbrief, Budget und Kassenbuch führen an die falsche Stelle"
status: backlog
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
