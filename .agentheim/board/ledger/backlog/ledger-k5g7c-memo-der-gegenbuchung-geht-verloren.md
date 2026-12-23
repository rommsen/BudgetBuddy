---
id: ledger-k5g7c
title: "Speichern einer Aufteilung überschreibt das eigene Memo der Gegenbuchung"
status: backlog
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
- [ ] GIVEN das Memo der Zeile ändert sich THEN zieht die Gegenbuchung nach wie heute. Trägt sie ein eigenes Memo, entscheidet die Verfeinerung, ob es bleibt (Vorschlag: es bleibt).
- [ ] Der Weg über das Memo der aufgeteilten Buchung (`splitCounterpartMemoEvents`) verhält sich gleich.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
Aus der Backlog-Triage vom 2026-12-23. Am Code gelesen, nicht im Browser nachgestellt.
