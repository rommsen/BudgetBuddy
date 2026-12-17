---
id: budgeting-wjcqg
title: "Regeln, die noch von der Übernahme aus YNAB ausgehen"
status: backlog
type: bug
context: budgeting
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
- [ ] To be defined during refinement.

## Notes
Captured via `quick-capture` on 2026-12-17, raw, unrefined. Needs a `modeling` refine pass before it can be promoted.
Bugfix nur mit Regressionstest, der vor dem Fix rot ist (Test-Doktrin).
Beim Verfeinern mit Roman klären: Zählt ein Monat nach dem Anker ohne Ereignis als Zugewiesen 0 (`Assignments.fs:126`)? ADR 0084 legt heute „nicht gerechnet“ fest.
Das Deaktivieren steht als Randfall auch in budgeting-h9c3w (Kann-Sammlung budgeting), Zeile aus budgeting-sn2sn.
