---
id: budgeting-tzvbs
title: "Nach „Minus ausgleichen“ und „decken“ rechnet das Feld Zugewiesen mit dem alten Wert"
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
G1 aus dem Bestandsreview budgeting vom 2026-12-17 (`.agentheim/knowledge/reviews/2026-12-17-budgeting.md`), höchste Schwere hoch. Von Roman zur Task gewählt.
Geht um Geld: Eine Eingabe im Feld Zugewiesen kann das Ausgleichen einer Kategorie zurücknehmen.

## What
Verschieben, Erneut senden und Targets anwenden tragen ihren Bericht sofort in den Monat ein, die beiden Wege über `assignMany`
nicht. Die Zuweisung geht absolut hinaus und nennt den gesehenen Stand nicht, der Server kann den Fehler also nicht erkennen.

- src/Client/Components/Budget/State.fs:1016 (dazu 1029-1031, 1055-1071) | README budgeting „Veralteter Monat“, ADR 0078 Punkt 5 | hoch | Berichte aus „Minus ausgleichen“, „decken“ und ihrem Rückgängig vor dem Neu-Lesen mit `withReport` eintragen.
  Bis zum Neu-Lesen zeigt das Feld den alten Wert und ist bedienbar. „+10“ sendet „alt + 10“ und nimmt das Ausgleichen dieser Kategorie zurück. Scheitert das Neu-Lesen, bleibt das Fenster offen.
- src/Client/Components/Budget/Moves.fs:56 (dazu State.fs:1257-1258) | ADR 0078 Punkt 5 | mittel | Laufende Aufrufe von „decken“ und „Minus ausgleichen“ in `moveRunning` aufnehmen und beide Wege über `moveGate` starten.
  „decken“ startet auch bei wartender Zuweisungs-Schlange, und das Feld nimmt Eingaben an, während das Decken läuft. Wie oft die Reihenfolge am Server so ausfällt, ist ungeprüft.

## Acceptance criteria
- [ ] To be defined during refinement.

## Notes
Captured via `quick-capture` on 2026-12-17, raw, unrefined. Needs a `modeling` refine pass before it can be promoted.
Bugfix nur mit Regressionstest, der vor dem Fix rot ist (Test-Doktrin).
