---
id: infrastructure-pdp2v
title: "Toter Code und falsche Sätze nach dem YNAB-Ausbau, zweiter Teil"
status: backlog
type: refactor
context: infrastructure
created: 2026-12-23
completed:
depends_on: [infrastructure-wk8wp, infrastructure-h9xj7]
blocks: []
tags: [aufraeumen, ynab, texte]
related_adrs: [0119]
related_research: []
prior_art: []
---

## Why
Nach ADR 0119 stehen noch Reste, die nichts mehr tun, und fünf Sätze, die Roman auf Abläufe verweisen, die es nicht gibt.

## What
**Sätze** (neuer Wortlaut, Namen der Konstanten ohne „Mirrored“ und „Ynab“):
- `quickAddAccountNotMirroredText`: „Das Quick-Add-Konto gibt es im Kassenbuch nicht. Wähle es in den Einstellungen neu aus.“
- Leerer Zustand im Kassenbuch (`Ledger/View.fs`, „Sobald ein Spiegel-Lauf gelaufen ist …“): „Hier stehen die Konten und ihre Buchungen, sobald es welche gibt.“
- `duplicateAlreadyInYnabText`: „Die Buchung ist schon übernommen“
- `transferAccountNotBudgetText`: „Ein Konto außerhalb des Budgets kann an keinem Übertrag teilnehmen.“
- `NoIncomeCategoryText` in den Reports: „Die Kategorien sind noch nicht geladen. In ein paar Sekunden erneut laden.“

Der Name der Kategorie „Inflow: Ready to Assign“ selbst bleibt (`readyToAssignCategoryName`), ebenso `InflowCategoryMissingText`. Die Zitate in den READMEs mitziehen.

**Kassenbuch:** `loadBankBalance` (nur Tests), `RemovedInYnab`, `KnownImportDecision.SendImportAgain`, `Segmented.ThreeColumns`, `ChipBar.clearAllButton`, `.split-remainder*`.

**Budget:** `Failed`, `ChangedInYnab` und `WithdrawnInBb` aus den Antworten auf Befehle (Decoder für gespeicherte Ergebnisse bleiben) samt den toten Zweigen in `TargetsView.outcomeLook`, `Moves.moveLine`, `Balance.failureReason`; `EventMigrationProbe.fs` (399 Zeilen, nur Tests); `holdMonthWindowOn`, `EventTypes.targetWrites`, `Month.previewDetailText`; `createYnabReferenceSchemaOn` nicht mehr anlegen (kein Drop).

**Import:** `BankImport.bookFetched`, `BankConnectionBadge.hintFor`, der ungenutzte Parameter `setting` in `liveResolveTargetOfAccountWith` und `liveIngImportTargetWith`, `DuplicateMatchConfig.AmountTolerancePercent`, `getDuplicateDetails` samt `DuplicateDetectionDetails`, die Fälle `ManualCategorized`, `Skipped`, `Imported` von `TransactionStatus`, drei ungenutzte Fixtures in `ComdirectClientTests`.

**Steckbriefe:** `Persistence.tryLoadFactsheetOn`, `FactsheetView.FactsheetsOnCategory`.

## Acceptance criteria
- [ ] Je Eintrag vor dem Löschen eine Suche über `src`, `scripts` und `fints-sidecar`: kein Aufrufer in der Produktion. Hat einer einen Aufrufer, bleibt er und steht im Outcome.
- [ ] Fünf Playwright-Fixtures nutzen `RemovedInYnab` als Beispiel einer gelöschten Buchung (`ledger-memo`, `ledger-category-change`, `ledger-review-mark`, `ledger-status-column`): umgestellt auf `RemovedDeleted`, die Aussage der Tests bleibt.
- [ ] `FactsheetsOnCategory` ist in Server, Client und Fixtures (`factsheet-fixture.mjs`, `layout-states.mjs`) weg. Der Client liest es heute nicht.
- [ ] Gespeicherte Ereignisse und Ergebnisse mit YNAB-Herkunft bleiben lesbar (ADR 0119), vorhandene Decoder-Tests grün.
- [ ] Die fünf Sätze sagen, was Roman heute tun kann.
- [ ] Kein Verhalten ändert sich sonst. Playwright-Fixtures bei geänderten Records im selben Schritt.
- [ ] Abschluss-Suche der gelöschten Namen über die READMEs aller BCs.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
Verfeinert am 2026-12-23, Fundstellen am Code geprüft. Aus der Backlog-Triage vom selben Tag. Nach infrastructure-wk8wp, weil beide `Budget/Moves.fs` und `Ledger/State.fs` ändern, und nach infrastructure-h9xj7, damit Prüfung 9 die READMEs mit abdeckt.
- Die Tabellen `sync_transactions` und `import_duplicate_comparisons` liest und schreibt nichts mehr. Sie bleiben stehen (Roman, 2026-12-11), diese Task fasst sie nicht an.
- `getAccountBalancesAtMonthEnds` rufen auch nur Tests. Es bleibt, bis entschieden ist, ob der Property-Test zur Geld-Erhaltung kommt (Kann-Sammlung ledger).
