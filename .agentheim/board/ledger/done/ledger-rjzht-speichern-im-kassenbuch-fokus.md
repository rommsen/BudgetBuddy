---
id: ledger-rjzht
title: "Duplikat-Karte im Durchgehen: Spinner am falschen Knopf"
status: done
type: bug
context: ledger
created: 2026-12-05
completed:
depends_on: [design-system-001]
blocks: []
tags: [bestandsreview, durchgehen, duplikat]
related_adrs: [0093, 0098]
related_research: []
prior_art: []
---

## Why
Bestandsreview ledger vom 2026-12-05, Gruppe G2. Roman hat die Gruppe als Task gewählt.

## What
Alle Befunde der Gruppe in Befundform, wörtlich aus dem Bericht `.agentheim/knowledge/reviews/2026-12-05-ledger.md`:

### G2 Speichern im Kassenbuch: Spinner am falschen Knopf, Fokus und Tastatur gehen verloren (hoch, 7 Befunde, ledger, design-system)
Während ein Speichern läuft, setzen Felder und Knöpfe `disabled` (über `Disabled` oder `IsLoading`) statt `ReadOnly`
und `IsBusy`. Am Handy schließt die Tastatur. Dasselbe Muster steht im Bericht budgeting unter G3.

- src/Client/Components/Ledger/View.fs:5596 | standards/frontend/styleguide.md §5 Button (`IsBusy` am Knopf des eigenen Aufrufs) und §7.13 | hoch | `review.Deciding` wird von „Ist neu“ und von „Ist doppelt, verwerfen“ gesetzt (State.fs:5302 und :5355). Nach einem Tipp auf „Ist neu“ wird dieser Knopf `disabled`, den Spinner zeigt „Ist doppelt, verwerfen“ (Zeile 5606, `IsBusy = deciding`). Im Zustand festhalten, welche Entscheidung läuft, nur deren Knopf `IsBusy` geben, den anderen über `aria-disabled` sperren.

Die übrigen sechs Befunde der Gruppe (`SplitEditor.fs:161`, `:170`, `:274`, `Detail.fs:297`, `:608`, `Ledger/View.fs:524`) stehen seit dem Refinement in design-system-bh4kx (Laufender Aufruf hält Fokus und Tastatur).

## Acceptance criteria

- [ ] `ReviewSession.Deciding` hält Buchung und Entscheidung fest, etwa `(Guid * DuplicateDecision) option` mit den Fällen „ist neu“ und „verwerfen“.
- [ ] Eine reine Funktion bestimmt den Zustand beider Knöpfe (frei, beschäftigt, gesperrt), die View ruft sie nur auf (Doktrin Punkt 1).
- [ ] Nach „Ist neu“ dreht der Spinner an „Ist neu“ (`IsBusy`, der Fokus bleibt), „Ist doppelt, verwerfen“ ist ohne Spinner gesperrt. Nach „Ist doppelt, verwerfen“ ist es umgekehrt. Läuft keine Entscheidung, sind beide frei. „Erneut“ in der Fußzeile setzt den Spinner an den Knopf der wiederholten Entscheidung.
- [ ] Der jeweils andere Knopf ist `IsDisabled` (fremde Sperre nach Styleguide §5 `Form.submitButtonBusy`). Abweichung vom Befund, der `aria-disabled` vorschlug. Grund: der andere Knopf hat nie den Fokus, und §5 sieht für eine fremde Sperre `disabled` vor.
- [ ] Regressionstest unter .NET, vor dem Fix rot. Kaputt: GIVEN Duplikat-Karte, WHEN `ReviewConfirmNew` durch das echte `update`, THEN „Ist neu“ ist beschäftigt und „Ist doppelt, verwerfen“ gesperrt (heute ist „verwerfen“ beschäftigt). Intakt: `ReviewDiscard` macht „verwerfen“ beschäftigt. Nach `ReviewConfirmedNew` und `ReviewDiscarded` (jeweils `Ok` und `Error`) sind beide frei. Der Kommentar nennt den Bug.
- [ ] Die Aufzählung in `src/Tests/LedgerReviewClientTests.fs` (Walk um Zeile 366 bis 433) führt die Entscheidung im Orakel mit und prüft in jedem Schritt die Knopfzustände (Doktrin Punkt 20).
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes

Refinement 2026-12-05: Der Befund am Code auf `main` nachgelesen, er gilt (`View.fs:5575` `deciding = review.Deciding = Some entry.Id`, „Ist neu“ `IsDisabled`, „Ist doppelt, verwerfen“ `IsBusy`; beide Nachrichten setzen dasselbe `Deciding`, `State.fs:5302` und `:5355`; „Erneut“ in der Fußzeile läuft über beide Wege, `State.fs:5559-5560`). Keine Frage an Roman offen.

Die übrigen sechs Befunde der Gruppe (Split-Editor, Memo-Editor, Hinweisleiste, „Erneut senden“ an der Zeile) sind nach design-system-bh4kx (Laufender Aufruf hält Fokus und Tastatur) gewandert, weil sie DS-Dateien und die Knopf-Semantik ändern. Diese Task wartet nicht auf sie.

Für den Worker:

- Stellen: `Ledger/Types.fs:1531` und `:1561`, `Ledger/State.fs:1751`, `:1762`, `:1999` (`releaseDeciding`), `:5301`, `:5354`, `:5559-5560`, `Ledger/View.fs:5575` bis `5606`.
- Tests: `LedgerReviewClientTests.fs` um 366 bis 433, 495 bis 501 und 685 vergleichen `Deciding` heute als `Guid option`.
- Kein Browser-Test (Doktrin Punkt 1, die Knopfzustände sind reine Logik).
- `IsBusy` an „Ist neu“ nutzen, nicht `IsLoading` (das Feld fällt mit der DS-Task weg).
- `src/Shared` bleibt unverändert.
- README_DELTA ledger nur, falls die README `Deciding` oder die Sperre der Duplikat-Karte beschreibt.
- Läuft parallel zu ledger-mmh7k, ledger-dgf6p und der DS-Task: gleiche Dateien, andere Stellen (`Ledger/View.fs` hier nur 5560 bis 5615).

## Outcome

Auf der Duplikat-Karte im Durchgehen dreht der Spinner jetzt am Knopf der laufenden Entscheidung. Vorher setzten „Ist neu“ und „Ist doppelt, verwerfen“ dasselbe `Deciding` ohne Entscheidung, nach „Ist neu“ wurde dieser Knopf `disabled` (Fokus und Tastatur weg) und „verwerfen“ zeigte den Spinner.

- `src/Client/Components/Ledger/Types.fs`: neuer Typ `DuplicateDecision` (`DecisionConfirmNew`, `DecisionDiscard`), `ReviewSession.Deciding: (Guid * DuplicateDecision) option`. Reine Funktion `duplicateButtons review entryId` liefert `DuplicateButtons { ConfirmNew; Discard }` mit `DuplicateButtonFree | DuplicateButtonBusy | DuplicateButtonLocked`.
- `src/Client/Components/Ledger/State.fs`: `ReviewConfirmNew` und `ReviewDiscard` halten ihre Entscheidung fest, `releaseDeciding` vergleicht nur die Buchung. „Erneut“ (`RetryConfirmNew`, `RetryDiscard`) geht weiter über diese beiden Nachrichten und setzt so den Spinner an den richtigen Knopf.
- `src/Client/Components/Ledger/View.fs` (`reviewDuplicateCard`): ruft nur `duplicateButtons` auf. Busy wird `IsBusy`, Locked wird `IsDisabled` (fremde Sperre nach Styleguide §5, wie in der Task festgelegt).
- `src/Tests/LedgerReviewClientTests.fs`: Regressionstest „der Spinner dreht am Knopf der laufenden Entscheidung, der andere ist gesperrt“ (kaputt: `ReviewConfirmNew` durch das echte `update`, „Ist neu“ beschäftigt, „verwerfen“ gesperrt; intakt: `ReviewDiscard`; nach `ReviewConfirmedNew`/`ReviewDiscarded` mit `Ok` und `Error` beide frei) und „Erneut setzt den Spinner an den Knopf der wiederholten Entscheidung“. Die Aufzählung `walkTests` führt im Orakel `Deciding` mit der Entscheidung (`DuplicateDecision` statt des privaten `Decision`) und prüft in jedem Schritt die Knopfzustände (`observedButtons`/`expectedButtons`). Rot vor dem Fix nachgewiesen: mit der alten Zuordnung in `duplicateButtons` (Spinner immer an „verwerfen“) schlugen beide neuen Tests und die Aufzählung fehl, danach wiederhergestellt.
- Gate: `VERIFY: PASS (dotnet 6457 grün, node 464 grün, dotnet build, npm run build, guard:classes, guard:tokens grün)`.
- README-Delta geprüft mit `npm run check:readme-delta` (Exit 0). Ganz nachlesen: `## Key commands` WartendeVerwerfen passt, `## Key events` EntryHeldAsPossibleDuplicate passt. Der Satz in **Zeilen-Sperre** zu `Review.Deciding` gilt unverändert.
- Screenshots: keine. Der Zustand ist nur sichtbar, solange die Antwort auf „Ist neu“ oder „verwerfen“ aussteht, `npm run screenshot:route` hält diesen Moment nicht fest. Kein Browser-Test nach Task (Doktrin Punkt 1).

Vom Worker entschieden: keine offenen Punkte, die Task legte Typ, Funktion und Sperrart fest.
