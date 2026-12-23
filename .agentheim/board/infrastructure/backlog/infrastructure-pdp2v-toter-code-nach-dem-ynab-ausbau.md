---
id: infrastructure-pdp2v
title: "Toter Code und falsche Sätze nach dem YNAB-Ausbau, zweiter Teil"
status: backlog
type: refactor
context: infrastructure
created: 2026-12-23
completed:
depends_on: []
blocks: []
tags: [aufraeumen, ynab, texte]
related_adrs: [0119]
related_research: []
prior_art: []
---

## Why
Nach ADR 0119 stehen noch Reste, die nichts mehr tun, und vier Sätze, die Roman auf Abläufe verweisen, die es nicht gibt.

## What
**Sätze:** „Jetzt spiegeln“ (`quickAddAccountNotMirroredText`), „Sobald ein Spiegel-Lauf gelaufen ist“ (leerer Zustand im Kassenbuch), „Die Buchung ist schon in YNAB“ (`duplicateAlreadyInYnabText`), das „noch“ in `transferAccountNotBudgetText`, „Inflow: Ready to Assign“ in den Meldungen der Reports. Die Zitate in den READMEs mitziehen.

**Kassenbuch:** `loadBankBalance` (nur Tests), `RemovedInYnab`, `KnownImportDecision.SendImportAgain`, `Segmented.ThreeColumns`, `ChipBar.clearAllButton`, `.split-remainder*`.

**Budget:** `Failed`, `ChangedInYnab` und `WithdrawnInBb` aus den Antworten auf Befehle (Decoder für gespeicherte Ergebnisse bleiben) samt den toten Zweigen in `TargetsView.outcomeLook`, `Moves.moveLine`, `Balance.failureReason`; `EventMigrationProbe.fs` (399 Zeilen, nur Tests); `holdMonthWindowOn`, `EventTypes.targetWrites`, `Month.previewDetailText`; `createYnabReferenceSchemaOn` nicht mehr anlegen (kein Drop).

**Import:** `BankImport.bookFetched`, `BankConnectionBadge.hintFor`, der ungenutzte Parameter `setting` in `liveResolveTargetOfAccountWith` und `liveIngImportTargetWith`, `DuplicateMatchConfig.AmountTolerancePercent`, `getDuplicateDetails` samt `DuplicateDetectionDetails`, die Fälle `ManualCategorized`, `Skipped`, `Imported` von `TransactionStatus`, drei ungenutzte Fixtures in `ComdirectClientTests`.

**Steckbriefe:** `Persistence.tryLoadFactsheetOn`, `FactsheetView.FactsheetsOnCategory`.

## Acceptance criteria
- [ ] Je Eintrag vor dem Löschen eine Suche über `src`, `scripts` und `fints-sidecar`: kein Aufrufer in der Produktion. Hat einer einen Aufrufer, bleibt er und steht im Outcome.
- [ ] Gespeicherte Ereignisse und Ergebnisse mit YNAB-Herkunft bleiben lesbar (ADR 0119), vorhandene Decoder-Tests grün.
- [ ] Die fünf Sätze sagen, was Roman heute tun kann.
- [ ] Kein Verhalten ändert sich sonst. Playwright-Fixtures bei geänderten Records im selben Schritt.
- [ ] Abschluss-Suche der gelöschten Namen über die READMEs aller BCs.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
Aus der Backlog-Triage vom 2026-12-23. Am Code gelesen, nicht im Browser nachgestellt.
- Entscheidung Roman offen: Die Tabellen `sync_transactions` und `import_duplicate_comparisons` liest und schreibt nichts mehr. Am 2026-12-11 sollten sie stehen bleiben. Ohne neues Wort bleiben sie.
- `getAccountBalancesAtMonthEnds` rufen auch nur Tests. Es bleibt, bis entschieden ist, ob der Property-Test zur Geld-Erhaltung kommt (Kann-Sammlung ledger).
