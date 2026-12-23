---
id: infrastructure-h9xj7
title: "check:readme-delta Prüfung 9: Namen in den READMEs, die es im Code nicht mehr gibt"
status: done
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
- (a) Bezeichner in Backticks (camelCase und PascalCase) aus allen READMEs unter `.agentheim/knowledge/contexts/`, die in `src`, `scripts` und `fints-sidecar` nicht als ganzes Wort vorkommen (`addCashBooking` gilt als gelöscht, obwohl es `addCashBookingWith` gibt), ergeben Exit 1 mit Datei, Zeile und Satz. Ausnahme: Der Satz sagt „nicht mehr“, „entfallen“, „gelöscht“, „bis <Datum oder Task>“, oder `--keep` mit Grund. Gemeldet wird nur, was auf dem Stand nach dem Delta fehlt: Das Gate läuft im Worktree, der den Code der Task schon enthält.
- (b) Die eigene Task-Id nach „erst mit“ oder „erst ab“ ergibt Exit 1: Nach der Integration ist der Satz falsch.

## Acceptance criteria
- [ ] Gegenbeweise in `scripts/readme-delta-check.test.mjs`: ein gelöschter Bezeichner in einer fremden README (Fall ledger-fb961) Exit 1, mit „ist entfallen“ Exit 0, mit `--keep` Exit 0; ein Bezeichner, der noch im Code steht, wird nicht gemeldet.
- [ ] Die eigene Task-Id nach „erst mit“ oder „erst ab“ ergibt Exit 1, eine fremde Exit 0.
- [ ] Prüfung 9 läuft auf dem heutigen Bestand mit Exit 0, sonst wäre sie ab der nächsten Task rot. Namen, die nur in der Geschichte stehen, bekommen einen Vermerk oder verschwinden, keine Liste von Ausnahmen im Skript.
- [ ] Der Bestand ist bereinigt: heute 168 Namen ohne Code, 44 davon ohne Vermerk. Vier wirken wirklich veraltet, alle in der README von ledger: `keyboardHintItemsFor`, `ToggleKeyHints`, `addCashBooking`, `categoryUnknownWithoutYnabText`. Zahlen vom 2026-12-23, der Worker zählt neu. README-Änderungen außerhalb des eigenen BC gehen als Handänderungen (`ALT`/`NEU`) ins OUTCOME.
- [ ] `CLAUDE.md`, Abschnitt README-Deltas, beschreibt Prüfung 9.
- [ ] `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
Verfeinert am 2026-12-23, Fundstellen am Code geprüft. Zusammengelegt aus infrastructure-h9xj7 (gelöschte Bezeichner) und infrastructure-p8pt8 (entfernte Begriffe). infrastructure-p4wa4 (Liste „ganz nachlesen“ über die ganze README) ist verworfen: Bei ledger-wy10y blieben schon 37 Listeneinträge ohne Urteil, eine längere Liste hilft nicht. Das Suchen entfernter UI-Texte bleibt draußen, das Rauschen ist nicht gemessen.

## Verifier note (iteration 1)
FAIL, nur README: Das letzte Paar in der Handänderung für ledger ließ im Bullet „Filter-Chips und Summenzeile über dem Treffer“ falsche Sätze stehen (Chip-Leiste „auf beiden Geräten“, „fünf Such-Filter“, Payee und Memo als eigene Filter, `isDesktopViewport`, `BottomSheet`). Code, Tests und Gate ohne Fund. Behoben vom Conductor in derselben Datei, Gate danach Exit 0.

## Outcome

`scripts/readme-delta-check.mjs` hat Prüfung 9. Sie läuft bei jedem Aufruf über die READMEs aller BCs auf dem Stand nach Delta und Handänderungen (ein Aufruf dauert ein bis zwei Sekunden).

- **Namen ohne Code:** Ein Name in Backticks aus mehreren Teilen (camelCase, PascalCase), der im Code nicht als ganzes Wort steht, ergibt Exit 1 mit Datei, Zeile und Satz. „nicht mehr“, „entfallen“, „gelöscht“ und „bis <Datum oder Task>“ im selben Satz nehmen ihn aus, `--keep` für einen Lauf.
- **Eigene Task-Id** nach „erst mit“ oder „erst ab“ ergibt Exit 1. Die Id kommt aus `--task`, sonst aus Worktree-Verzeichnis, Dateinamen oder `TASK_ID`. Ist sie unbekannt, sagt die Ausgabe das, und dieser Teil bleibt ungeprüft.
- **Tests:** `scripts/readme-delta-check.test.mjs`, elf der neuen Tests waren vor der Umsetzung rot. `P9` läuft jetzt auf einer Kopie der ledger-README, sonst wäre er in jedem Worktree rot, der einen Namen löscht, bevor die README auf `main` folgt.

Entscheidungen, die nicht in der Task stehen:
- `--also <bc>=<datei>` rechnet Delta oder Handänderungen eines anderen BC mit. Ohne diese Option wäre jeder Aufruf rot, wenn eine Task die READMEs mehrerer BCs korrigiert.
- `vite.config.js` zählt als Code. Die README nennt dessen Schlüssel (`globIgnores`, `runtimeCaching`), sie sind in Gebrauch.
- Markdown und die Tests dieses Gates (`readme-delta-*`) zählen nicht als Code, weil sie README-Text zitieren.
- Einteilige Namen wie `Push` prüft das Gate nicht, sie sind zu mehrdeutig.

**Bestand:** Neu gezählt 172 Namen ohne Code, 73 davon in mindestens einem Satz ohne einen der vier Vermerke (die Task nannte 168 und 44). Alle sind bereinigt, meist durch Kürzen. In der ledger-README stimmten dabei auch Schema-Versionen nicht: `TransferCounterpartLinkedInBb`, `TransferCounterpartAddedInBb`, `EntryTookOverTransferCounterpartOnImport` und `TransferCounterpartUnlinkedInBb` sind laut `schemaVersion` Version 2.

**Handänderungen je BC** (Paare ALT/NEU):
- infrastructure: 2 Paare, `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/infrastructure-h9xj7.hand-infrastructure.md`
- ledger: 39 Paare, `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/infrastructure-h9xj7.hand-ledger.md`
- banking-import: 5 Paare, `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/infrastructure-h9xj7.hand-banking-import.md`
- budgeting: 4 Paare, `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/infrastructure-h9xj7.hand-budgeting.md`
- categorization: 1 Paare, `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/infrastructure-h9xj7.hand-categorization.md`
- design-system: 10 Paare, `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/infrastructure-h9xj7.hand-design-system.md`
- ynab-sync: 5 Paare, `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/infrastructure-h9xj7.hand-ynab-sync.md`

**Integration:** Das Delta steht im Block `README_DELTA`. Bis alle Handänderungen auf `main` stehen, ist Prüfung 9 dort rot, auch für andere Tasks. Geprüft mit Exit 0, eigenes Delta samt allen Handänderungen:

`npm run check:readme-delta -- --bc infrastructure --delta <delta.json> --hand /Users/romansachse/src/BudgetBuddy/.worktrees/.results/infrastructure-h9xj7.hand-infrastructure.md --also ledger=/Users/romansachse/src/BudgetBuddy/.worktrees/.results/infrastructure-h9xj7.hand-ledger.md --also banking-import=/Users/romansachse/src/BudgetBuddy/.worktrees/.results/infrastructure-h9xj7.hand-banking-import.md --also budgeting=/Users/romansachse/src/BudgetBuddy/.worktrees/.results/infrastructure-h9xj7.hand-budgeting.md --also categorization=/Users/romansachse/src/BudgetBuddy/.worktrees/.results/infrastructure-h9xj7.hand-categorization.md --also design-system=/Users/romansachse/src/BudgetBuddy/.worktrees/.results/infrastructure-h9xj7.hand-design-system.md --also ynab-sync=/Users/romansachse/src/BudgetBuddy/.worktrees/.results/infrastructure-h9xj7.hand-ynab-sync.md --task infrastructure-h9xj7`

**Gate:** `./verify.sh` mit `VERIFY: PASS`, Protokoll `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/infrastructure-h9xj7.gate.log`. Danach keine Datei im Worktree geändert.
