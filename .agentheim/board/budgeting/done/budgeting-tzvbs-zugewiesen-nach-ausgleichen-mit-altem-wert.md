---
id: budgeting-tzvbs
title: "Nach „Minus ausgleichen“ und „decken“ rechnet das Feld Zugewiesen mit dem alten Wert"
status: done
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

## Outcome

Beide Befunde aus G1 sind behoben. Der Server ist unverändert, es gibt keinen neuen Text, keine neue Meldung und keine Skizze. `./verify.sh` im Worktree auf dem Endstand: `VERIFY: PASS (dotnet 7670 grün, node 539 grün, dotnet build, npm run build, guard:classes, guard:tokens grün)`. README_DELTA: `npm run check:readme-delta -- --bc budgeting` endet mit Exit 0, „Ganz nachlesen: keine Einträge“.

**Bericht sofort im Monat** (`src/Client/Components/Budget/State.fs`)
- `settleAssignMany` trägt jeden Bericht aus `BalanceMsg` und `ExplanationMsg` (Zurücknehmen, „Erneut senden“ im Sheet, beide Rückgängig, Decken) mit `withReport` in den Monat ein, bevor `rereadMonth` startet. Das gilt auch bei geschlossenem Sheet oder geschlossener Erklärung. Ein Bericht für einen anderen Monat ändert nichts (`withReport` prüft den Monat).
- Welcher Aufruf mit welchem Ergebnis endet, liefern die reinen Funktionen `Balance.answeredCall` und `Overspent.answeredCall`. Daraus kommen auch `frameDue` und die Freigabe des laufenden Aufrufs (`pendingAfter`).

**Sperre während des Aufrufs** (`Moves.fs`, `Types.fs`, `State.fs`)
- Neues Feld `BalancePending` nach dem Vorbild von `CoverPending`: der laufende Aufruf des Sheets, der auch das Schließen überdauert. Frei gibt ihn nur die Antwort mit seiner Nummer.
- `moveRunning` zählt jetzt auch `BalancePending` und `CoverPending`. Darüber sperren `moveGate`, `canStartMove`, `canSend` und `canCover` alle anderen Bewegungen: Holen, Abgeben, Fehlbetrag, Targets anwenden, Erneut senden und den jeweils anderen `assignMany`-Weg. Auch `inputActive` zählt sie, die App lädt also nicht neu.
- `inspectorBusy` rechnet über `gateWhile holdingMoveRunning`, ohne die beiden `assignMany`-Wege. Wie die Notes verlangen, bleiben Monat, Kategorie, Schließen und Seite also frei (budgeting-vk926). Das Feld sperrt die neue Funktion `assignFieldWaits` (Route `TouchesField` in `update`) zusammen mit `assignFieldReadOnly`.
- `routeOf`: Nur die startenden Nachrichten laufen auf `StartsMove`, also `Balance.startsCall` (Submit vor dem Lauf, RetryFailedLines, UndoRun) und `Overspent.startsCall` (Cover, UndoCover). Damit gilt für sie `startMove`: Eine offene Eingabe wird zuerst gespeichert. Wartet die Schlange, geht nichts hinaus und `moveBlockedText` erscheint gelb. „Fertig“, Schließen, Suche, Felder, „Rest“ und Antworten bleiben `Free`. Ist der Bericht von Targets anwenden offen, startet kein `assignMany` (`canSend`, wie bei Holen). `endsSheetLine` beendet die gelbe Zeile mit dem nächsten Tipp auf „decken“.

**Abbruch eines `assignMany`**: Ein Abbruch setzt `Freshness = MonthUnclear` (neuer Fall in `MonthFreshness`). Bis ein Neu-Lesen gelingt, ist das Feld Zugewiesen schreibgeschützt (`editEntry`, `assignFieldReadOnly`). `awaitFreshMonth` hält den unklaren Stand, und `pauseNeedsReread` prüft jetzt `<> MonthRead`.

**Tests**
- `src/Tests/BalanceClientTests.fs`, neue Listen „Der Bericht steht sofort im Monat“ und „Start nur bei ruhendem Zuweisen“.
- `src/Tests/OverspentClientTests.fs`, neue Liste „Der Bericht steht sofort im Monat“.
- `src/Tests/MoveMoneyClientTests.fs`: `moveWays` hat die Wege „decken“ und „Minus ausgleichen“ mit dem vorhandenen Orakel. `MoveWay` trägt dafür `Moved`, ein `Landed`/`Lost` mit Modell (Nummer des Aufrufs) und `Extra` (Sheet zu und auf). Neu sind außerdem ein Test zu `inputActive` und einer zum offenen Bericht von Targets anwenden.
- Der Test „Eine Antwort gilt nur ihrem Aufruf …“ (`BalanceClientTests.fs`) prüft die Nummer je Aufruf jetzt am reinen `Balance.update`, wie die Notes verlangen.

**Rot vor dem Fix** (Lauf mit den neuen Tests, ohne Produktionsänderung, 22 rot):
- „100 € zugewiesen, 92 € zurückgenommen, dann „+10“: 18 €, nicht 110 €“: expected 18M, actual 110M.
- „58 € gedeckt, dann „+10“: 68 €, nicht 10 €“: expected 68M, actual 10M.
- Beide Rückgängig: expected 110M, actual 18M bzw. expected 10M, actual 68M.
- „Keine Reihenfolge schreibt einen Wert, der von einem Stand vor der Bewegung rechnet“ für „decken“: „Eingabe beim Start: Schritt, …, Start“.
- Dazu die Sperr- und Gate-Tests („kein Auftrag“, „Ein zweiter Lauf startet nicht …“, „Jede laufende Bewegung zählt …“).

**Gegenprobe** (je Mutant zurückgedreht und neu gebaut, alle getötet):
- `withReport` entfernt: 6 rot.
- `canSend`-Guard entfernt: 1 rot.
- `inspectorBusy` mit `moveRunning`: 5 rot, darunter die Intakt-Tests aus budgeting-vk926.
- `inputActive` ohne `moveRunning`: 1 rot.
- Feld wartet nicht auf `assignMany`: 3 rot.

**Vom Worker entschieden**
- Abbruch eines `assignMany`: Liste und Sheet bleiben stehen, der Monat ist `MonthUnclear`, das Feld ist bis zum Neu-Lesen schreibgeschützt. Die Task ließ offen, ob statt dessen wie bei anderen Abbrüchen `Loading` kommt. Mit `Loading` verschwände das Sheet samt gelber Zeile „Unklar, ob …“ und käme erst nach dem Neu-Lesen wieder, bei Netzausfall stünde die Fehlerkarte. Die Task verlangt „die Antwort steht danach am nächsten Platz wie heute“. Im README unter **Veralteter Monat** als Ausnahme festgehalten. Holen und Abgeben (relativ) sind nach dem Abbruch frei, der Fehlbetrag-Knopf nicht (`MonthRead`).
- Die gelbe Sperrmeldung aus Sheet und Erklärung geht wie bei jeder Bewegung über `lineOf` an den nächsten Platz: im offenen Inspektor als Zeile, sonst in der Leiste, am PC als Toast.

**Kann:**
- Am Handy liegt die Leiste unter dem Sheet „Minus ausgleichen“ und unter dem Sheet der Erklärung (styles.css: Sheets z 60). Die gelbe Sperrmeldung nach einem Tipp bei wartender Zuweisung ist dort erst nach dem Schließen zu sehen. Selten, weil die Schlange beim Öffnen meist leer ist.
- Nach einem abgebrochenen „Zurücknehmen“ ist der Knopf im Sheet bis zum Neu-Lesen wieder frei, ein zweiter Tipp nähme relativ ein zweites Mal zurück. Das war schon vor dieser Task so.
