---
id: budgeting-wks7m
title: "„Minus ausgleichen“ nimmt nach einem abgebrochenen Aufruf den Betrag ein zweites Mal zurück"
status: done
type: bug
context: budgeting
created: 2026-12-23
completed:
depends_on: []
blocks: []
tags: [geld, budget, client]
related_adrs: [0104, 0084]
related_research: []
prior_art: []
---

## Why
Roman tippt „92,00 € zurücknehmen“, der Server schreibt, die Antwort geht verloren (Funkloch). Das Sheet zeigt einen unklaren Ausgang, die Felder stehen noch, der Knopf ist frei. Tippt er erneut, bevor der Monat neu gelesen ist, geht derselbe Betrag mit neuer Befehls-Id hinaus. Der Server rechnet relativ und nimmt noch einmal 92,00 €.

## What
„Zurücknehmen“ geht erst wieder, wenn der Monat neu gelesen ist, wie bei „decken“ (`canCover` in `Moves.fs`).
Heute prüft `submitButton` (`Components/Budget/Balance.fs`) nur `sheet.Call = BalanceIdle`, und `planAssignMany` (`src/Server/Budgeting/Domain.fs`) prüft Verfügbar bewusst nicht (ADR 0104).

## Acceptance criteria
- [ ] GIVEN der Aufruf ist abgebrochen (`CallLost`) und der Monat noch nicht neu gelesen WHEN Roman „zurücknehmen“ tippt THEN geht kein zweiter Auftrag hinaus. Regressionstest über `update`, vor dem Fix rot.
- [ ] Scheitert auch das Neu-Lesen, bleibt der Knopf gesperrt, und das Sheet sagt, dass erst neu geladen werden muss.
- [ ] Nach gelungenem Neu-Lesen ist der Knopf frei, die Kandidaten zeigen den neuen Stand.
- [ ] Dasselbe gilt für „Rückgängig“ im Sheet nach `UndoLost`, oder das Outcome belegt, warum es dort nicht nötig ist.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
Aus der Backlog-Triage vom 2026-12-23. Am Code gelesen, nicht im Browser nachgestellt. Fund aus der Kann-Sammlung budgeting-h9c3w.

## Verifier note (iteration 1)
README budgeting, Bullet „Veralteter Monat“, sagte „nur der Fehlbetrag-Knopf ist gesperrt“. Seit dieser Task ist auch „Zurücknehmen“ gesperrt. Code und Tests in Ordnung. Vom Conductor im Delta behoben.

## Verifier note (iteration 2)
README budgeting, Bullet „Zurücknehmen“: Die Klammer mit den Sperrgründen nannte den nicht neu gelesenen Monat nicht. PASS unter der Bedingung, dass genau diese Klammer ergänzt wird und `check:readme-delta` grün bleibt. Beides vom Conductor erledigt.

## Outcome

„Zurücknehmen“ geht nur noch aus einem neu gelesenen Monat hinaus (`Freshness = MonthRead`, wie `Moves.canCover`). Nach `CallLost` bleibt der Knopf gesperrt, bis das Neu-Lesen gelingt, auch nach neuer Eingabe und nach Schließen und Öffnen des Sheets.

**Umsetzung**
- `Balance.fs`: `BalanceContext.Fresh`, `submitButton` und `submitHint` bekommen `fresh`. `Submit` prüft dieselbe Sperre wie der Knopf. Neuer Hinweis über dem Knopf: „Zurücknehmen geht erst wieder, wenn die Beträge neu geladen sind.“
- `Month.balanceStaleHint` und `BalanceView.fs`: Scheitert das Neu-Lesen, steht der Hinweis „Beträge nicht neu gelesen, sie können veraltet sein.“ mit Grund und „Neu laden“ (`Feedback.stateHint`, `RereadStale`) auch im Sheet. Am Handy läge der Hinweis der Seite darunter verdeckt. Am PC steht er damit zweimal, auf der Seite und im Panel.
- `State.fs`: `balanceContext` füllt `Fresh`. `Types.fs`: nur ein Kommentar.

**Kriterien**
1. Kein zweiter Auftrag: Test „Vor dem Neu-Lesen und nach einem gescheiterten geht kein zweiter Auftrag hinaus“ über `Budget.State.update` mit sechs Wegen. Vor dem Fix rot („Zurücknehmen, sofort: vor dem Neu-Lesen“, erwartet 0, war 1).
2. Neu-Lesen gescheitert: Knopf gesperrt, Hinweis und „Neu laden“ im Sheet. Test „Das Sheet nennt die Sperre, bietet nach gescheitertem Neu-Lesen „Neu laden“ und zeigt danach den neuen Stand“.
3. Nach gelungenem Neu-Lesen ist der Knopf frei und die Zeilen zeigen den neuen Stand: derselbe Test und „Nach gelungenem Neu-Lesen geht wieder genau ein Auftrag hinaus“.
4. Rückgängig: `UndoLost` setzt `FollowUp`, `undoOffered` ist danach falsch, ein zweites Rückgängig gibt es nicht (vorhandener Test „Bricht das Rückgängig ab …“). Ein neues Zurücknehmen nach `UndoLost` ist genauso gesperrt (zwei der sechs Wege). „Rückgängig“ nach einem bekannten Bericht bleibt ohne Warten möglich, es nimmt genau diesen Bericht zurück.
5. Gate: `VERIFY: PASS` (dotnet 7278, node 567), Protokoll `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/budgeting-wks7m.gate.log`. Danach keine Datei geändert.

**Folge der Regel:** Der Knopf wartet auch nach einem gelungenen oder teilweisen Lauf, wenn sofort eine neue Eingabe folgt, bis das stille Neu-Lesen da ist. Dasselbe gilt für jedes andere stille Neu-Lesen (Betreten der Seite mit geladenem Monat, Rückkehr in den Vordergrund, nach „Abrufen“). „Fertig“ und „Rückgängig“ warten nicht. Der vorhandene Test „Bricht das Senden ab …“ verlangte einen sofort freien Knopf und ist angepasst.

**Im Browser geprüft** mit gemockten Antworten bei 412 px und 1440 px (nicht mit echtem Funkloch): warten, gescheitert, „Neu laden“, frei. Ein Tipp auf den gesperrten Knopf sendete nichts. Bilder: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/wks7m-{handy,pc}-{wartet,gescheitert,frei}.png`. Der Browser-Test `[flow:minus-ausgleichen]` ist grün. Sweeps nicht gelaufen (sichtbare UI-Änderung, also am Endstand); der neue Zustand steht nicht in `scripts/layout-states.mjs`.

README-Delta: Der Satz „nur der Fehlbetrag-Knopf ist gesperrt“ im Bullet „Veralteter Monat“ ist nach dem Verifier-FAIL in Iteration 1 nachgezogen (Conductor). `check:readme-delta` für budgeting mit Exit 0, keine Einträge zum Nachlesen, kein anderer BC betroffen.

**Kann-Sammlung:** Die gelbe Zeile „Unklar, ob zurückgenommen wurde … Der Stand wird neu gelesen.“ bleibt bis zur nächsten Eingabe stehen, auch wenn das Neu-Lesen schon gelungen oder gescheitert ist (`Balance.failureLine`).
