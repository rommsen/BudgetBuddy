---
id: infrastructure-pdp2v
title: "Toter Code und falsche Sätze nach dem YNAB-Ausbau, zweiter Teil"
status: done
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

## Outcome

Alle Einträge der Task sind entfernt. Die Suche über `src`, `scripts` und `fints-sidecar` lief vor dem Löschen. Kein Eintrag hatte einen Aufrufer mit Wirkung in der Produktion, keiner musste stehen bleiben. Zwei wurden dort noch genannt, ohne etwas zu bewirken: `createYnabReferenceSchemaOn` legte beim Start Tabellen an, die niemand liest, und `FactsheetsOnCategory` füllte der Server für einen Client, der es nicht liest.

**Sätze.** Wortlaut wie in der Task. Konstanten: `quickAddAccountUnknownText`, `duplicateAlreadyTakenOverText`; `transferAccountNotBudgetText` und `NoIncomeCategoryText` behalten ihren Namen.

**Kassenbuch.** `loadBankBalance` ist weg, die Tests lesen über `loadBankBalances`. `KnownImportDecision` hat zwei Fälle; was `SendImportAgain` war, ist `SkipKnownImport` und wurde schon vorher gleich behandelt. `RemovedInYnab` ist weg, die Fixtures in `scripts/ledger-memo.test.mjs`, `ledger-category-change.test.mjs`, `ledger-review-mark.test.mjs` und `ledger-status-column.mjs` nutzen `RemovedDeleted`.

**Budget.** Die Zeile eines Berichts (`ApplyLineResult`) trägt kein `Outcome` mehr, weil nur `Written` übrig blieb. Damit fielen weitere unerreichbare Zweige weg: der Teilfehler von „Minus ausgleichen“ und „decken“, die roten und gelben Zeilen in `Moves.moveLine`, die Sortierung im Bericht von Targets anwenden sowie `writtenCount` und `failedCount`. `LineOutcome` mit allen vier Fällen bleibt für die Historie, ebenso Decoder, Ereignisse und `loadApplication`. Mit `EventMigrationProbe.fs` entfielen der Test „Jeder Leser liefert vor und nach der Migration dasselbe“ in dieser Form, sein Gegenbeweis und die Probe hinter `BUDGET_MIGRATION_PROBE_DB`. Die Zahl der Ereignisse je Typ und das Entfernen der alten Tabellen prüft der Test weiter; Reihenfolge, Zeitpunkte, Ids und Leser decken die übrigen Tests der Liste ab.

**Import und Steckbriefe.** `DuplicateStatus` trägt keine Details mehr, die ING- und Comdirect-Ziele keinen Parameter `setting`. `DuplicateMatchConfig` ist ganz weg, übrig war nur eine Konstante (`DateToleranceDays`).

**Über die Liste hinaus**, weil durch die Änderung ohne Aufrufer: `Feedback.sheetBlock`, `sheetLineInBlock` und `sheetFailure` samt Demo und Styleguide-Zeile, der Typ `Segmented.Columns` (`viewColumns` hat immer zwei Spalten), `emptyDetectionDetails`. Styleguide §7.1 und §7.15 sowie `BottomSheet.fs` und `Modal.fs` sind unberührt.

**Zu beachten beim Deploy.** Zwei Antworten verlieren ein Feld (`Outcome`, `FactsheetsOnCategory`). Ein vor dem Deploy geöffneter Client kann sie bis zum Neuladen nicht lesen; nach einem Budget-Befehl meldet er dann vermutlich einen unklaren Ausgang, obwohl BB geschrieben hat (am Code gefolgert, nicht ausprobiert).

**Prüfungen**
- Gate: `VERIFY: PASS`, Protokoll `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/infrastructure-pdp2v.gate.log`, danach keine Datei geändert.
- Der Layout-Zustand `budget-ausgleichen-teilfehler` konnte nicht mehr entstehen. Er heißt jetzt `budget-ausgleichen-ergebnis` und zeigt die Zeile nach dem Lauf. Einzeln mit `runState` bei 390, 412 und 1280 px gelaufen, ohne Verstoß. Die ganzen Sweeps liefen nicht. Bilder: `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/pdp2v-ausgleichen-390.png`, `-412.png`, `-1280.png`.
- Tests: keine neuen, 1 umgeschrieben (`FactsheetTests`: Folge zweier Steckbriefe an derselben Kategorie statt ihrer Zahl). Tests, die nur gelöschte Fälle prüften, sind entfernt.

**README-Deltas.** infrastructure: keine Änderung. Alle fünf übrigen liefen gemeinsam mit `--also` durch `check:readme-delta`, je Exit 0, ohne `--keep`:
- `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/infrastructure-pdp2v.delta-ledger.iter-1.json` mit `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/infrastructure-pdp2v.hand-ledger.md`
- `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/infrastructure-pdp2v.delta-budgeting.iter-1.json` mit `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/infrastructure-pdp2v.hand-budgeting.md`
- `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/infrastructure-pdp2v.delta-banking-import.iter-1.json`
- `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/infrastructure-pdp2v.delta-categorization.iter-1.json`
- `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/infrastructure-pdp2v.delta-factsheets.iter-1.json`

Die Handänderungen stehen nur in den beiden `hand`-Dateien. Ganz nachlesen (ledger): *BuchungÜbernehmen* nachgezogen; *KategorieÄndern*, *SplitSetzen*, *ÜbertragSetzen*, *EntryDeletedInBb*, *EntryConfirmedAsNewInBb*, `EntryMergedIntoOtherObservedInYnab` (beide Stellen), `EntryDeletionObservedInYnab` und `ValuationRecorded` passen.

Von Hand in `context-map.md`, Abschnitt banking-import, „Core language“: „DuplicateDetectionDetails (Fuzzy-Match Amount/Date/Payee),“ streichen, den Typ gibt es nicht mehr. Ein Delta kann dort nur anhängen.

**Kann-Sammlung**
- ledger: `probeLedgerEventMigrationOn` und `LedgerEventMigrationProbe` rufen auch nur Tests.
- budgeting: `MovementState.Latest` liest in der Produktion niemand mehr, nur Tests zu gespeicherten Ergebnissen.
- ledger: Kommentare in `Ledger/View.fs` und `Ledger/Types.fs` und ein Vorbereitungsschritt in `scripts/ledger-filter-bar.test.mjs` nennen noch „Alle Filter löschen“, der Chip heißt „Filter löschen“.
