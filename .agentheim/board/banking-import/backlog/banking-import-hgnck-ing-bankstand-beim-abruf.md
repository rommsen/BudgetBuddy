---
id: banking-import-hgnck
title: "Der ING-Abruf holt im selben FinTS-Dialog per HKSAL den Saldo jedes Importkontos und legt ihn als Bankstand ab"
status: backlog
type: feature
context: banking-import
created: 2026-12-09
completed:
depends_on: [banking-import-xg30v]
blocks: [ledger-bvw57]
tags: [etappe-4, abgleich, bankstand, ing, fints, sidecar, server]
related_adrs: ["0114", "0102", "0103"]
related_research: [ing-fints-anbindung-2026-11-06]
prior_art: [banking-import-xhvs8, banking-import-pf5n2]
---

## Why
Etappe 4 Punkt 5 (ADR 0114). ING-Girokonto und ING-Tagesgeld sollen wie das Comdirect-Girokonto einen Bankstand haben.
Die ING bietet HKSAL laut UPD an (`fints-sidecar/contract/accounts-ok.json`), ohne TAN (Research ing-fints-anbindung).

## What
- Sidecar (`fints-sidecar/bank.py`, `statements`): im selben Dialog nach den CAMT-Auszügen den Saldo des Kontos holen
  (python-fints `get_balance`), Betrag, Währung und Buchungsdatum des Saldos mitgeben. Kein zweiter Dialog, keine zweite
  PIN-Abfrage. Vertrag (`contract.py`, `contract/`) um das optionale Feld erweitern.
- Server: der ING-Adapter reicht den Saldo an den quellneutralen Weg aus banking-import-xg30v weiter, je Importkonto.
- Liefert die Bank keinen Saldo oder scheitert HKSAL, laufen die Auszüge normal; kein Bankstand, alter bleibt.

## Acceptance criteria
- [ ] Sidecar-Test: ein Dialog mit HKSAL-Antwort liefert Auszüge und Saldo; ohne HKSAL oder mit Ablehnung nur die Auszüge,
      der Dialog gilt als gelungen.
- [ ] Vertragstest Sidecar und Server: das neue Feld ist optional, eine Antwort ohne Feld bleibt gültig.
- [ ] Server-Test: ein ING-Abruf mit Saldo legt den Bankstand für das Kassenbuch-Konto des jeweiligen Importkontos ab.
- [ ] Keine echten Kontodaten in Fixtures.

## Notes
- Bankstand und Abrufzeit: der Zeitpunkt bleibt die Uhr des Abrufs wie bei Comdirect; das Saldodatum der Bank nur, wenn
  der Worker es für die Anzeige braucht, sonst weglassen.
