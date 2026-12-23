---
id: infrastructure-h9xj7
title: "check:readme-delta Prüfung 9: Namen in den READMEs, die es im Code nicht mehr gibt"
status: backlog
type: feature
context: infrastructure
created: 2026-12-20
completed:
depends_on: []
blocks: []
tags: [readme-gate, learn]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Von 70 Verifier-FAILs seit dem 2026-12-01 hatten 21 (auch) einen Satz in einer README als Grund, der stehen geblieben war. Jeder kostet eine Runde. Prüfung 7 sieht nur Begriffe aus den ersetzten Bullets. Die Prüfung hier fände 8 der 21, nach dem YNAB-Rückbau 3 von 6. Der Rest beschreibt Verhalten ohne gelöschten Namen und bleibt Aufgabe des Verifiers.

## What
In `scripts/readme-delta-check.mjs`:
- (a) Bezeichner in Backticks (camelCase und PascalCase) aus allen READMEs unter `.agentheim/knowledge/contexts/`, die in `src`, `scripts` und `fints-sidecar` nicht vorkommen, ergeben Exit 1 mit Datei, Zeile und Satz. Ausnahme: Der Satz sagt „nicht mehr“, „entfallen“, „gelöscht“, „bis <Datum oder Task>“, oder `--keep` mit Grund.
- (b) Die eigene Task-Id nach „erst mit“ oder „erst ab“ ergibt Exit 1: Nach der Integration ist der Satz falsch.

## Acceptance criteria
- [ ] Gegenbeweise in `scripts/readme-delta-check.test.mjs`: ein gelöschter Bezeichner in einer fremden README (Fall ledger-fb961) Exit 1, mit „ist entfallen“ Exit 0, mit `--keep` Exit 0; ein Bezeichner, der noch im Code steht, wird nicht gemeldet.
- [ ] Der Bestand ist bereinigt: heute 168 Namen ohne Code, 44 davon ohne Vermerk. Vier wirken wirklich veraltet, alle in der README von ledger: `keyboardHintItemsFor`, `ToggleKeyHints`, `addCashBooking`, `categoryUnknownWithoutYnabText`.
- [ ] `CLAUDE.md`, Abschnitt README-Deltas, beschreibt Prüfung 9.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
Am 2026-12-23 zusammengelegt aus infrastructure-h9xj7 (gelöschte Bezeichner) und infrastructure-p8pt8 (entfernte Begriffe). infrastructure-p4wa4 (Liste „ganz nachlesen“ über die ganze README) ist verworfen: Bei ledger-wy10y blieben schon 37 Listeneinträge ohne Urteil, eine längere Liste hilft nicht. Das Suchen entfernter UI-Texte bleibt draußen, das Rauschen ist nicht gemessen.
