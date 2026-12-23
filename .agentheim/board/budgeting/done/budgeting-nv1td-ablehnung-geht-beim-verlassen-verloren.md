---
id: budgeting-nv1td
title: "Lehnt BB eine Zuweisung ab, nachdem Roman die Budget-Seite oder die Kategorie gewechselt hat, erfährt er es nicht"
status: done
type: bug
context: budgeting
created: 2026-12-23
completed:
depends_on: []
blocks: []
tags: [budget, rueckmeldung, client]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Roman tippt am PC ein neues Zugewiesen ins Panel und klickt auf „Kassenbuch“. `PageLeft` speichert und sendet. Lehnt der Server ab oder bricht der Aufruf ab, steht „Nicht zugewiesen: …“ im Panel einer Seite, die er nicht sieht. Kommt er zurück, ist die Zeile weg und der alte Betrag steht da. Pause, Verschieben (bei Abbruch) und „übernehmen“ auf Targets prüfen verhalten sich gleich.
Wechselt er nur die Kategorie, steht die Ablehnung im Panel der neuen Kategorie, ohne Namen.

## What
Ursache: `PageLeft` lässt die Auswahl stehen, `sheetOpen` bleibt wahr, und `routeSheetLine` legt die Zeile in ein Panel, das niemand sieht. `enterPage` setzt die Auswahl danach zurück.

Das Modell weiß, ob die Budget-Seite steht (gesetzt beim Betreten, gelöscht in `PageLeft`, auch wenn der Inspektor beschäftigt ist). Ist sie verlassen, geht jede Ablehnung und jeder unklare Ausgang als Meldung in den Meldungsplatz (am Handy die Leiste, am PC der Toast). Eine Meldung zu einer nicht gezeigten Kategorie nennt deren Namen.
Fundstellen: `Budget/State.fs` (`PageLeft`, `sheetOpen`, `routeSheetLine`), `Inspector.fs` (`enterPage`), `TargetCheck.fs` (`targetAnswerFeedback`). Auf Targets prüfen steht die Antwort als `InCheckRow` in der Zeile. Bei verlassener Seite geht sie stattdessen in den Meldungsplatz (`checkNoteMovedText` nennt schon den Namen).

Der Sonderfall `RejectedAway` entfällt. Folge für „Geld verschieben“: Die Absage kommt sofort als Meldung statt erst beim Wiederkommen. Beim Wiederkommen beginnt die Seite wie sonst, der Tab wird nicht mehr festgehalten.

Damit eine Meldung die richtige Kategorie nennt, trägt jede Antwort ihre Kategorie, nicht die gerade gewählte. Pause und Target tun das schon (`categoryId` in der Nachricht), bei Zuweisen und Verschieben kommt sie aus dem laufenden Auftrag. Der Name steht auch bei „Nicht pausiert“ und „Target nicht gespeichert“, wenn die Kategorie nicht gezeigt wird.

## Acceptance criteria
- [ ] GIVEN eine Zuweisung läuft und Roman verlässt die Seite WHEN der Server ablehnt THEN sieht er auf der neuen Seite eine Meldung mit Kategorie und Grund.
- [ ] Dasselbe bei Abbruch des Aufrufs, bei Pause, Verschieben und „übernehmen“ auf Targets prüfen.
- [ ] GIVEN er hat nur die Kategorie gewechselt THEN steht die Ablehnung nicht als Zeile der neuen Kategorie da, und sie nennt die richtige.
- [ ] Verlässt er die Seite, während eine Antwort Erfolg meldet, kommt keine neue Meldung dazu.
- [ ] Verlässt und betritt er die Seite, bevor die Antwort da ist, gilt die Regel zum Zeitpunkt der Antwort: Steht das Panel dieser Kategorie, dann Zeile, sonst Meldung mit Namen.
- [ ] `RejectedAway` kommt in `src` nicht mehr vor.
- [ ] Bleibt er auf der Kategorie, ändert sich nichts.
- [ ] Je Fall ein Regressionstest über `update`, vor dem Fix rot. `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
Verfeinert am 2026-12-23, Fundstellen am Code geprüft. Aus der Backlog-Triage vom selben Tag, nicht im Browser nachgestellt. Farbe der Meldung bleibt, wie sie heute ist, gelb für den unklaren Ausgang kommt mit infrastructure-wk8wp. Vor infrastructure-wk8wp (deutsche Fehlertexte) bauen, beide ändern `Budget/State.fs`.

## Verifier note (iteration 1)
FAIL, nur README: Drei Sätze versprachen eine Meldung, wo es keine gibt (Erfolg von „decken“ und „Minus ausgleichen“ nach dem Verlassen mit gewählter Kategorie), einer nannte bei beiden fälschlich den Kategorienamen. Code und Kriterien ohne Fund. Vom Conductor im Delta und in den Handänderungen behoben.

## Outcome

Kommt eine Ablehnung oder ein unklarer Ausgang, nachdem Roman die Budget-Seite, Targets prüfen oder nur die Kategorie gewechselt hat, steht die Meldung sofort mit Namen und Grund im Meldungsplatz: am Handy in der Leiste, am PC als Toast („Essen: Nicht zugewiesen: <Grund>“). Es zählt, was beim Eintreffen der Antwort steht.

**Umsetzung** (`src/Client/Components/Budget/`)
- `Model.OnPage` (`BudgetPageShown`, `TargetCheckShown`, `OtherPageShown`): gesetzt in `enterPage` und `enterTargetCheck`, gelöscht in `PageLeft` und `abandonTargetCheck`, auch bei beschäftigtem Inspektor. `sheetOpen` verlangt die Budget-Seite.
- `ShowCategoryLine` (neuer Fall von `ExternalMsg`) trägt die Kategorie der Antwort. `routeSheetLine` setzt die Zeile nur ins Panel dieser Kategorie, sonst geht sie mit Namen in den Meldungsplatz. Bei Zuweisen kommt die Kategorie aus der laufenden Zuweisung, bei Fehlbetrag, Holen, Abgeben und Rückgängig aus `SentMove.CategoryId` (neu), bei Pause und Target aus der Nachricht.
- `Model.LeftNames` merkt sich Namen eines ersetzten Monats oder einer ersetzten Prüfung. Ohne das fehlte der Name, wenn der Monat beim Wiederkommen gerade lädt oder die Kategorie wegfiel.
- `RejectedAway`, der Typ `Submission`, `MoveCallRunningAway` und `backOnPage` sind entfernt.

**Jede Antwort des Budgets geprüft**
- Zuweisen, Fehlbetrag, Holen, Abgeben, Rückgängig, Pause, Target speichern, „übernehmen“ und „Anpassen …“: behoben, je Ablehnung und Abbruch.
- Targets anwenden: Bei verlassener Seite stand das Ergebnis nur im Dialog. Jetzt kommt zusätzlich eine Meldung („Targets nicht angewendet: …“ bzw. „Ob Targets angewendet wurden, ist unklar: …“). Der Dialog steht beim Wiederkommen noch da.
- Pause aus der Vorschau: ebenso, mit Namen.
- „decken“ und „Minus ausgleichen“: Die Antwort landete im unsichtbaren Panel, wenn beim Verlassen eine Kategorie gewählt war. Behoben über `sheetOpen` für Ablehnung und unklaren Ausgang; ein Erfolg meldet nach dem Verlassen mit gewählter Kategorie weiter nichts.

**Kriterien und Tests** (`src/Tests/BudgetAnswerPlaceTests.fs`, 14 Tests, alle durch `Budget.State.update`)
1. und 2. „Hat er die Seite verlassen …“ (sieben Aufrufe, vier Wege hinaus, Ablehnung und Abbruch), „Das Feld Zugewiesen speichert beim Verlassen …“, „übernehmen“ und „Anpassen“.
3. „Hat er nur die Kategorie gewechselt oder geschlossen …“.
4. „Meldet die Antwort Erfolg …“: keine Meldung.
5. „Ist er vor der Antwort zurück …“, dazu „Lädt der Monat beim Wiederkommen neu …“.
6. `RejectedAway` kommt in `src` nicht mehr vor.
7. „Bleibt Roman auf der Kategorie …“.
8. Vor dem Fix liefen 13 Tests der Datei: 12 rot, grün nur „Bleibt Roman auf der Kategorie“ (der Test, der das Bleibende sichert). Der 14. (Antwort an „decken“ und „Minus ausgleichen“) und die Prüfung „Nicht pausiert.“ kamen nach dem Fix dazu, ihr Rot vor dem Fix ist nicht belegt. Dazu ein neuer Test in `MoveMoneyClientTests.fs` (Kategorie fällt bei verlassener Seite weg). Drei Tests zu `RejectedAway` sind entfernt.

Gate: `VERIFY: PASS (dotnet 7344 grün, node 567 grün, dotnet build, npm run build, guard:classes, guard:tokens grün)`, Protokoll `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-nv1td.gate.log`. Danach keine Datei geändert. Es ist der zweite volle Lauf: Der erste (`/Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-nv1td.gate-lauf1.log`, gleicher Stand) hatte einen roten Servertest, „Targets prüfen: Handler über den Port, Lesefehler im Kassenbuch …“ mit „Cannot write to a closed TextWriter“. Ursache: `handlerTests` in `TargetCheckQueryTests.fs` schreibt ins Server-Log, steht aber nicht in `TestGroups.InMemoryDb`, während andere Listen `Console.SetError` umleiten und den Writer schließen. Mein Diff berührt das nicht. Sweeps nicht gelaufen (sichtbare UI-Änderung, also am Endstand).

**Bestehende Tests angepasst:** Elf erwarteten eine Meldung zu einer anderen Kategorie im Panel der neuen oder ohne Namen. Die übrigen Änderungen setzen `OnPage` in den Fixtures.

**Im Browser geprüft** mit gemockten Antworten (Zuweisen Essen, Ablehnung nach Wechsel zur Übersicht), 412 px und 1440 px:
- `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/nv1td-handy.png`, `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/nv1td-pc.png`
- Kategorie gewechselt: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/nv1td-pc-kategorie.png`, `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/nv1td-handy-kategorie.png` (Sheet offen), `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/nv1td-handy-kategorie-geschlossen.png` (Sheet zu)

**Vom Worker entschieden** (für die Prüfliste)
- Am Handy deckt das offene Sheet der neuen Kategorie die Leiste (Styleguide §7.13). Wechselt Roman im Sheet mit dem Pfeil zur nächsten Kategorie, sieht er die Ablehnung erst nach dem Schließen. Das folgt dem Kriterium „nicht als Zeile der neuen Kategorie“. Vorher stand sie sofort im Sheet, aber ohne Namen. Die Alternative wäre die Zeile mit Namen im offenen Sheet.
- Die verworfene ungültige Eingabe („Zugewiesen nicht gespeichert: keine gültige Rechnung“) folgt derselben Regel und nennt beim Verlassen und beim Kategoriewechsel den Namen.
- „Pause bei Essen nicht aufgehoben: …“ heißt außerhalb des Dialogs jetzt „Essen: Pause nicht aufgehoben: …“, im Panel der Kategorie ohne Namen. So steht der Name überall an derselben Stelle.
- Eine Antwort ohne Wirkung auf die Pause aus der Vorschau („Nicht pausiert.“, „Die Pause besteht weiter.“) meldet sich jetzt auch bei geschlossenem Dialog. Vorher kam dort nichts.
- Kommt Roman aus der allgemeinen Historie oder von Targets prüfen zurück, steht eine inzwischen gelungene Verschiebung nicht mehr mit „Rückgängig“ in der Zeile. Das folgt der Regel der README, dass das Angebot mit dem Verlassen endet. Nach dem Sprung zu einer Buchung im Kassenbuch meldet die Leiste den Erfolg wie bisher.

Farben unverändert, auch die gelbe Target-Ablehnung bei geschlossenem Tab (infrastructure-wk8wp).

**README:** `check:readme-delta` für budgeting mit `--hand` endet mit Exit 0, auch mit Prüfung 9 aus infrastructure-h9xj7 gegen die READMEs von `main` (5383409d) und meinen Code, keine Einträge zum Nachlesen, kein anderer BC betroffen. Eine Handänderung, weil der Anker „Rückgängig“ mehrfach vorkommt (Bullet „Rückgängig (Pause in der Vorschau)“):

- ALT: eine Ablehnung oder ein Abbruch meldet sich dann wie im Inspektor in der Zeile im Sheet oder der Leiste.
  NEU: eine Ablehnung, ein Abbruch oder eine Antwort ohne Wirkung („Nicht pausiert.“, „Die Pause besteht weiter.“) meldet sich dann wie im Inspektor in der Zeile im Sheet der Kategorie, sonst mit ihrem Namen in der Leiste (`previewPauseAwayText`). Dasselbe gilt bei offenem Dialog, wenn die Budget-Seite verlassen ist (budgeting-nv1td).

**Kann-Sammlung:** Kategorien verwalten: Kommt die Ablehnung, während das Formular offen und die Seite verlassen ist, steht sie nur im Formular (`Categories.failedIn`). Am Code gelesen, nicht nachgestellt.

**Kann-Sammlung (infrastructure):** `handlerTests` in `src/Tests/TargetCheckQueryTests.fs` gehört in `testSequencedGroup TestGroups.InMemoryDb`, sonst wird das Gate gelegentlich rot (siehe oben).
