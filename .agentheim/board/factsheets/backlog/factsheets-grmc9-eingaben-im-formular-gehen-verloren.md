---
id: factsheets-grmc9
title: "Eingaben und Antworten im Steckbrief-Formular gehen still verloren"
status: backlog
type: bug
context: factsheets
created: 2026-12-17
completed:
depends_on: []
blocks: []
tags: [captured, bestandsreview]
related_adrs: []
related_research: []
prior_art: []
---

## Why
G1 aus dem Bestandsreview factsheets vom 2026-12-17 (`.agentheim/knowledge/reviews/2026-12-17-factsheets.md`), höchste Schwere hoch. Von Roman zur Task gewählt.
Daten gehen verloren oder werden doppelt angelegt.

## What
Das Formular ist nur gegen „Abbrechen“ und Schließen geschützt. Andere Wege ersetzen es, und eine Antwort, die danach kommt,
findet ihr Formular nicht mehr.

- src/Client/State.fs:468 (Rückgabe 496-497) | ADR 0057 Punkt 3 | hoch | `isInputActive` um ein offenes Steckbrief-Formular ergänzen, mit Fall in `PwaTests`.
  Wartet eine neue App-Version, lädt BB beim Zurückkehren in die App neu. Das halb ausgefüllte Formular zählt nicht als Eingabe und ist weg.
- [budgeting] src/Client/Components/Budget/Moves.fs:137 | ADR 0057 Punkt 3 | mittel | `inputActive` um die Entwürfe in Target, Targets prüfen, Kategorien und „Minus ausgleichen“ ergänzen.
- src/Client/Components/Factsheets/State.fs:203 (dazu 207, 218-224, Auslöser 156-159, 169-175) | standards/frontend/overview.md „Späte Antworten“ | hoch | `Saved` und `Deleted` an ihr Formular binden, bei fremdem Panel trotzdem neu lesen und Fehler melden, `CardClicked` und `StartNew` während des Speicherns sperren.
  Am PC während des Speicherns eine andere Karte anklicken: Danach liest die Seite nicht neu, und eine Ablehnung verschwindet samt Eingaben. Mit „+ Steckbrief“ landet der Fehler im neuen, leeren Formular.
- src/Client/Components/Factsheets/State.fs:85-88, 156-159, 169-175 | Absicht im Code (State.fs:81) | mittel | Bei geändertem Formular nachfragen oder den Entwurf behalten, auf jedem Weg.
  Der Sprung aus dem Budget steht schon in factsheets-y7vwa Punkt 11, Karte und „+ Steckbrief“ noch nicht.
- src/Client/Components/Factsheets/State.fs:32 (Aufruf 193-200; Server CommandHandlers.fs:57-61) | standards/frontend/styleguide.md §8, ADR 0084 Punkt 8 sinngemäß | mittel | Beim Anlegen die Id im Client vergeben oder nach fehlender Antwort erst neu lesen.
  Geht nur die Antwort verloren, rät BB zum erneuten Speichern, und der Server legt einen zweiten Steckbrief an.
- src/Client/Components/Factsheets/View.fs:635 (Felder bis 832, dazu 999) | standards/frontend/styleguide.md §5 Input `ReadOnly` | mittel | Felder während des Speicherns nur lesend zeigen, „Abbrechen“ im Sheet dämpfen; heute ist danach Getipptes ohne Hinweis weg.
- src/Tests/FactsheetsPageTests.fs:671 (dazu 520) | .claude/rules/test-doctrine.md Punkt 20 | mittel | Die Aufzählung um das erneute Betreten während Bearbeiten, Speichern und Löschen erweitern.

## Acceptance criteria
- [ ] To be defined during refinement.

## Notes
Captured via `quick-capture` on 2026-12-17, raw, unrefined. Needs a `modeling` refine pass before it can be promoted.
Bugfix nur mit Regressionstest, der vor dem Fix rot ist (Test-Doktrin).
Enthält einen Befund zu den Budget-Formularen (`Moves.fs:137`), gleiche Ursache beim App-Update.
Der Sprung aus dem Budget steht auch in factsheets-y7vwa (Kann-Sammlung factsheets) Punkt 11.
