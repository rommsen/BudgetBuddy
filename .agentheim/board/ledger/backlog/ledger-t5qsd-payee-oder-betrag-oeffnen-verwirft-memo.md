---
id: ledger-t5qsd
title: "Betrag oder Payee öffnen verwirft ein offenes Memo ohne Meldung"
status: backlog
type: bug
context: ledger
created: 2026-12-24
completed:
depends_on: []
blocks: []
tags: [captured, review]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Getipptes geht ohne Meldung verloren, wie bei `ledger-qbt3r`, nur auf einem anderen Weg.

## What
Am PC steht das Memo-Feld im Panel, „Betrag“ und „Payee“ bleiben daneben und auf der Karte erreichbar. Ein Klick darauf schließt das
Memo und verwirft den Entwurf: `OpenAmountEdit` und `OpenPayeeEdit` in `src/Client/Components/Ledger/State.fs` setzen
`MemoEdit = None`. Zwei Agents im Review-Lauf zu ledger-qbt3r haben es am Code gefunden, im Browser ist es nicht nachgestellt.
Der Fehler ist älter als `ledger-qbt3r`.

## Acceptance criteria
- [ ] Wird im Refinement festgelegt.

## Notes
Erfasst über `quick-capture` am 2026-12-24, roh und nicht verfeinert. Naheliegend ist dieselbe Regel wie an der Karte: gesperrt mit
Grund, solange eine Eingabe offen ist.
