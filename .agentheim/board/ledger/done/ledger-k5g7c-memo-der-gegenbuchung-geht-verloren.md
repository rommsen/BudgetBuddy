---
id: ledger-k5g7c
title: "Speichern einer Aufteilung überschreibt das eigene Memo der Gegenbuchung"
status: done
type: bug
context: ledger
created: 2026-12-23
completed:
depends_on: []
blocks: []
tags: [daten, uebertrag, aufteilung, server]
related_adrs: []
related_research: []
prior_art: [ledger-s2f8v]
---

## Why
Eine Buchung ist aufgeteilt, eine Zeile ist ein Übertrag. Roman schreibt an der Gegenbuchung im anderen Konto ein eigenes Memo. Ändert er später in der Aufteilung nur eine Kategorie, setzt BB dieses Memo ohne Hinweis auf das der Zeile zurück. Der alte Text steht nur noch in der Historie.

## What
BB zieht das Memo der Gegenbuchung nur nach, wenn sich das Soll-Memo (`splitCounterpartMemo`) gegenüber der alten Aufteilung geändert hat. Heute schickt `memoEvents` in `splitCounterpartEvents` (`src/Server/Ledger/Domain.fs`) `MemoFollowed`, sobald die Memos abweichen.

## Acceptance criteria
- [ ] GIVEN eine Gegenbuchung mit eigenem Memo WHEN nur Kategorie oder Betrag einer Zeile geändert wird THEN bleibt das Memo. Regressionstest, vor dem Fix rot.
- [ ] GIVEN das Memo der Zeile ändert sich THEN zieht die Gegenbuchung nach wie heute. Trägt sie ein eigenes Memo (weicht es vom alten Soll-Memo ab), bleibt es stehen.
- [ ] Der Weg über das Memo der aufgeteilten Buchung (`splitCounterpartMemoEvents`) verhält sich gleich.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
Aus der Backlog-Triage vom 2026-12-23. Am Code gelesen, nicht im Browser nachgestellt.

## Outcome

Beim Speichern einer Aufteilung und beim Ändern des Memos der aufgeteilten Buchung bleibt ein eigenes Memo der Gegenbuchung stehen. Es folgt nur, wenn die Gegenbuchung noch das Soll-Memo ihrer alten Zeile trägt und sich dieses ändert. Als eigenes Memo zählt auch ein geleertes.

- `src/Server/Ledger/Domain.fs`, `splitCounterpartEvents`: bestimmt je Gegenbuchung die alte Zeile über Konto, Betrag und altes Soll-Memo, sonst über Konto und Betrag. Nur im ersten Fall folgt das Memo. Neuer Parameter `newMemo` (Memo der Buchung nach dem Befehl), `split` ist die Buchung davor. `splitCounterpartMemo` nimmt das Memo statt der Buchung.
- Zuordnung der neuen Zeilen, im selben Schritt nachgezogen: Bei zwei Zeilen auf dasselbe Konto geht die Gegenbuchung vor, deren alte Zeile dasselbe Zeilen-Memo trug, und „in Reihenfolge“ heißt die Reihenfolge der alten Zeilen statt der Schlüssel. Sonst hätte ein Speichern ohne Memo-Änderung die Gegenbuchungen zweier Zeilen vertauscht und der einen das Memo der anderen gegeben. Betrag vor Reihenfolge und Konto vor Zielwechsel gelten wie bisher.
- `src/Server/Ledger/CommandHandlers.fs`: beide Aufrufer angepasst (`planSplitCounterparts`, `splitCounterpartMemoEvents`).

Kriterien:
- Eigenes Memo bei geänderter Kategorie, geändertem Betrag und geändertem Zeilen-Memo: „eigenes Memo der Gegenbuchung bleibt, wenn sich Kategorie, Betrag oder Memo der Zeile ändert“. Vor dem Fix rot.
- Ohne eigenes Memo folgt es wie bisher: „Memo: das der Zeile, ohne Zeilen-Memo das der Buchung; beide folgen“ (unverändert grün).
- Memo der aufgeteilten Buchung: „Memo der Buchung: ein eigenes Memo der Gegenbuchung bleibt, auch ein geleertes, die andere folgt“. Vor dem Fix rot.
- Fünf reine Planungs-Tests (zwei gleiche Zeilen samt Umsortieren und Entfernen, zwei Beträge auf einem Konto, Reihenfolge der alten Zeilen, Zielwechsel, unbekannte alte Zeile), alle vor dem Fix rot. Für den Rot-Lauf war nur die Signatur umgestellt, das Verhalten war das alte.
- Angepasster Test: „das Memo folgt der Zeile, ohne Zeilen-Memo der Buchung; gleich ergibt kein Ereignis“ gibt der aufgeteilten Buchung jetzt ihre alte Zeile mit. Ohne alte Zeile folgt nach der neuen Regel kein Memo.
- `./verify.sh`: `VERIFY: PASS` (dotnet 7281, node 473). Protokoll: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/ledger-k5g7c.gate.log`. Danach keine Datei geändert.

Vorsichtige Seite bei Altbestand: Passt eine Gegenbuchung über Konto und Betrag zu keiner alten Zeile, oder weicht ihr Memo schon heute vom Soll-Memo ab (etwa aus YNAB), bleibt es stehen und folgt auch künftig nicht.

Ganzer Übertrag (nicht umgebaut): `setEntryMemo` hat diese Regel nicht. Im Paar mit BBs eigener Gegenbuchung schreibt es das neue Memo immer auf die andere Seite, in beide Richtungen, auch wenn deren Memo abweicht. Ein eigenes Memo entsteht dort über BB nicht, weil jede Änderung sofort beide Seiten trifft; betroffen wäre nur ein abweichendes Memo aus dem Altbestand.

Kann-Sammlung: Wird im selben Speichern eine Übertragszeile entfernt und eine andere auf ein drittes Konto umgestellt, ordnet BB die freien Gegenbuchungen nach Reihenfolge zu. Dann kann die Gegenbuchung der umgestellten Zeile samt eigenem Memo wegfallen und die der entfernten umziehen (Salden stimmen, Zuordnung war schon vorher so).

README, „ganz nachlesen“: SplitSetzen passt; der vom Gate unter ValuationRecorded gemeldete Eintrag passt (gemeinsam ist nur `linkSplitTransferCounterparts`, der Satz dazu ist unverändert). `check:readme-delta` Exit 0. Kein anderer BC berührt.
