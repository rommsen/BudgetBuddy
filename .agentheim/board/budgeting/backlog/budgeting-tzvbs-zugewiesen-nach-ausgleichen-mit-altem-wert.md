---
id: budgeting-tzvbs
title: "Nach „Minus ausgleichen“ und „decken“ rechnet das Feld Zugewiesen mit dem alten Wert"
status: backlog
type: bug
context: budgeting
created: 2026-12-17
completed:
depends_on: [design-system-001]
blocks: []
tags: [bestandsreview, client, minus-ausgleichen]
related_adrs: [0078, 0098, 0104]
related_research: []
prior_art: [budgeting-c5w2n, budgeting-q8m4z, budgeting-vk926, budgeting-hv4t8]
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

Bericht sofort im Monat (`src/Client/Components/Budget/State.fs`, `BalanceMsg` und `ExplanationMsg`):

- [ ] Jeder Bericht aus „Minus ausgleichen“ (Zurücknehmen, „Erneut senden“ im Sheet, Rückgängig) und aus „decken“ (Decken, Rückgängig) steht mit seinen geschriebenen Zeilen sofort im Monat (`withReport`), bevor das Neu-Lesen startet. Das gilt auch, wenn Sheet oder Erklärung schon zu ist. Gehört der Bericht zu einem anderen als dem geladenen Monat, ändert er die Zahlen nicht.
- [ ] Regressionstest (Client-`update` unter .NET, Kommentar nennt den Bug), vor dem Fix rot. GIVEN: Restaurant mit Zugewiesen 100 €, 92 € per „Minus ausgleichen“ zurückgenommen, Antwort `Written` mit neuem Zugewiesen 8 €, das Neu-Lesen hat noch nicht geantwortet. WHEN: Restaurant wählen, „+10“, Feld verlassen. THEN: Die Zuweisung in der Schlange lautet 18 €, nicht 110 €. Derselbe Fall, wenn das Neu-Lesen scheitert. Derselbe Test für „decken“ und für beide Rückgängig.

Sperre während des Aufrufs (`Moves.fs`, `State.fs`):

- [ ] Solange ein Aufruf von „Minus ausgleichen“ oder „decken“ läuft, nimmt das Feld Zugewiesen keine Eingabe an (Tippen, Schritte), und keine andere Bewegung startet (Holen, Abgeben, Fehlbetrag-Knopf, Targets anwenden, Erneut senden, der jeweils andere `assignMany`-Weg). Das gilt auch, wenn das Sheet oder die Erklärung während des Aufrufs geschlossen wurde, und es endet mit der Antwort oder dem Abbruch genau dieses Aufrufs.
- [ ] Zurücknehmen, „Erneut senden“ im Sheet, „decken“ und beide Rückgängig starten nur, wenn Zuweisen ruht, nach derselben Regel wie Holen und Abgeben (`moveGate`, `startMove`): Eine offene Eingabe wird zuerst gespeichert, bei wartender Schlange geht kein Auftrag hinaus und die gelbe Zeile `moveBlockedText` erscheint. Eingaben im Sheet bleiben dabei stehen. „Fertig“, Schließen, Suche, Felder und „Rest“ hängen nicht an dieser Regel.
- [ ] Intakt: Schließen, Monatswechsel, Kategorie wählen und Verlassen der Seite bleiben während dieser Aufrufe möglich (Entscheidung Roman 2026-12-05, budgeting-vk926), und die Antwort steht danach am nächsten Platz wie heute. Die Sperre für „Verlassen“ (`inspectorBusy` in `update`) darf diese Aufrufe also nicht mitzählen.
- [ ] Die App lädt nicht neu, solange ein solcher Aufruf läuft (`inputActive`).
- [ ] Aufzählung aller Reihenfolgen nach Doktrin Punkt 20: `moveWays` in `src/Tests/MoveMoneyClientTests.fs` bekommt „decken“ und „Minus ausgleichen“ als Wege, mit dem vorhandenen Orakel (keine Zuweisung während der Bewegung, keine von einem alten Stand). Vor dem Fix rot.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Refinement 2026-12-17: Beide Befunde am Code nachgelesen, sie gelten.

- **Nicht einfach `moveRunning` erweitern.** `inspectorBusy` liest `moveGate`, und `update` verwirft damit jede Nachricht der Route `Leaves` (Monat, Kategorie, Schließen). Dann ginge der Monatswechsel während „Minus ausgleichen“ nicht mehr, gegen budgeting-vk926; die Tests dort würden rot. Feld und Bewegungen sperren, Verlassen nicht: zwei getrennte Fragen.
- `CoverPending` merkt sich den laufenden Aufruf von „decken“ schon über das Schließen hinaus. Für „Minus ausgleichen“ fehlt das Gegenstück: `BalanceCalls` zählt nur, und `Balance = None` vergisst den Aufruf. Vorbild ist `CoverPending`.
- „Eine Antwort gilt nur ihrem Aufruf, auch wenn das Sheet im selben Monat wieder offen ist und neu sendet“ (`BalanceClientTests.fs:547`) sendet einen zweiten Lauf, während der erste noch läuft. Über die Seite geht das nach dem Fix nicht mehr. Die Aussage (Nummer je Aufruf) am reinen `Balance.update` weiter prüfen, nicht streichen.
- `BalanceMsg` und `ExplanationMsg` laufen heute über die Route `Free`; nur die startenden Nachrichten gehören auf `StartsMove`.
- Keine neue Meldung, kein neuer Text, keine Skizze nötig. Der Server bleibt unverändert.
- README beim Integrieren nachziehen: **Veralteter Monat** (`withReport` gilt auch für `assignMany`), **Ausgleichen**, **Decken aus Zu verteilen**.
- Wie oft die Reihenfolge am Server heute so ausfällt, dass das Decken verloren geht, ist ungeprüft.
