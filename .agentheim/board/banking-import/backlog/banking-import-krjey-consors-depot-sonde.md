---
id: banking-import-krjey
title: "Spike: Consors-Depot-Sonde mit Roman und der Consors-App klärt, ob die Consorsbank HKWPD und HKWDU anbietet und wie oft eine TAN nötig ist"
status: backlog
type: spike
context: banking-import
created: 2026-12-18
completed:
depends_on: []
blocks: []
tags: [fints, consors, depot, sonde]
related_adrs: [0117, 0016]
related_research: [depots-neben-budget-2026-12-18, consors-depot-und-kursquellen-2026-12-18]
prior_art: [ledger-d3p7v]
---

## Why
Laut Research verlangt die Consorsbank beim FinTS-Log-in eine TAN. Ob sie Depotbestand und Depotumsätze liefert, zeigt nur ein eigener Dialog (ADR 0117 Punkt 10). Bis dahin steht Consors nicht in BB (Roman 2026-12-18).

## What
Mit Roman und der Consors-App ein Dialog-Init mit python-fints außerhalb des Repos, wie `banking-import-y7m4r` bei der ING: BPD und UPD lesen, HKWPD einmal, HIPINS und TAN-Häufigkeit notieren, keine Daten ins Repo.

Stop-Loss: Zeigt sich mitten im Spike, dass die Lösung schon bekannt und günstig ist, wird sie festgehalten und der Spike endet. Verlangt schon der Log-in eine TAN je Dialog und gibt es kein entkoppeltes Verfahren, endet der Spike mit „kein automatischer Abruf“ und den Optionen (Abruf von Hand mit TAN, CSV-Import, Wert von Hand). Nach höchstens einer Sitzung mit Roman endet er in jedem Fall mit Befund.

## Acceptance criteria
- [ ] Befund in der README von `banking-import`, ohne Kennung und Bestände.
- [ ] Entscheidungsvorlage mit Optionen für Roman.
- [ ] Folge-Task oder Zeile in der Kann-Sammlung von `banking-import`.

## Notes
Grundlage: ADR 0117 (Depots als Wertpapierkonten), Spike `ledger-d3p7v`. Keine echten Bestände, ISINs, Depotnummern oder Beträge in Code, Tests, Fixtures oder Doku (Repo öffentlich).
