---
id: banking-import-vypb5
title: "FinTS-Sidecar: Depotbestand per HKWPD als rohes MT535 über einen eigenen Endpunkt /v1/holdings"
status: backlog
type: feature
context: banking-import
created: 2026-12-18
completed:
depends_on: []
blocks: []
tags: [fints, sidecar, depot, hkwpd, mt535, backend]
related_adrs: [0117, 0016]
related_research: [depots-neben-budget-2026-12-18, consors-depot-und-kursquellen-2026-12-18]
prior_art: [ledger-d3p7v]
---

## Why
BB braucht den Depotbestand samt Kurszeitpunkt. python-fints verliert den Kurszeitpunkt (`valuation_date` leer), er steht nur im rohen MT535 (`:98C::PRIC`). ADR 0117 Punkt 4.

## What
Endpunkt `POST /v1/holdings` im Sidecar (Kennung, PIN, Depotnummer). Antwort: `dialog`, `order`, `depotFound` und die MT535-Teile unverändert als Base64, über alle Aufsetzpunkte gesammelt. Fehler und Status wie `/v1/statements`. Vorab am Quelltext von python-fints 5.0.1 klären, wie das rohe HIWPD ohne private API abgegriffen wird und wie ein Depot ohne IBAN angesprochen wird (die Wegwerf-Sonde `depot.py` unter `<DATA_DIR>/fints-probe/sonden/` nutzt `_fetch_with_touchdowns`; das ist der Notbehelf, nicht das Ziel).

## Acceptance criteria
- [ ] Kontraktdateien `fints-sidecar/contract/holdings-*.json` für ok, Depot unbekannt, Ablehnung und Timeout, mit erfundenen Daten.
- [ ] `npm run test:fints-sidecar` grün, auch für „Miniparser wirft nach dem Sammeln“ und „zwei Teile“.
- [ ] Das Bankziel bleibt fest im Sidecar; unbekannte Felder im Rumpf ergeben 400.
- [ ] Kein Log enthält Bestand, ISIN, Depotnummer, Kennung oder PIN (Test).
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Grundlage: ADR 0117 (Depots als Wertpapierkonten), Spike `ledger-d3p7v`. Keine echten Bestände, ISINs, Depotnummern oder Beträge in Code, Tests, Fixtures oder Doku (Repo öffentlich).
