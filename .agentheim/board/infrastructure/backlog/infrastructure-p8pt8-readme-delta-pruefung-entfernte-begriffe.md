---
id: infrastructure-p8pt8
title: "check:readme-delta Prüfung 9: Begriffe, die der Diff aus src entfernt, in der README melden"
status: backlog
type: chore
context: infrastructure
created: 2026-12-19
completed:
depends_on: []
blocks: []
tags: [captured]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Ein README-Delta zieht die ersetzten Bullets nach, lässt aber in unberührten Bullets Sätze stehen, die eine entfallene Fähigkeit als heutigen Zustand beschreiben. Prüfung 7 sucht nur seltene Begriffe ersetzter Bullets. Fälle: ynab-sync-km6rx (zwei Verifier-FAIL: „Token und Budget eingerichtet“, „schaltet Roman zurück“, Karte YNAB), budgeting-wbvzn, banking-import-gc66m.

## What
Neue Prüfung in `scripts/readme-delta-check.mjs`, mit Gegenbeweis in `scripts/readme-delta-check.test.mjs`: Bezeichner und UI-Texte, die im Diff (gegen die Merge-Basis) aus `src/` verschwinden und danach nirgends in `src/` mehr stehen, in den READMEs aller BCs suchen. Treffer ohne „entfallen“, „bis“, „gibt es nicht“ oder „historisch“ im selben Satz melden (Exit 1, Ausnahme per `--keep` mit Grund).

## Acceptance criteria
- [ ] To be defined during refinement.

## Notes
Captured via `quick-capture` on 2026-12-19 — raw, unrefined. Needs a `modeling` refine pass before it can be promoted. Aus dem learn-Lauf 2026-12-19, von Roman freigegeben. Bis dahin tragen die Rückbau-Tasks banking-import-h71zn, ledger-cmd1j, budgeting-tehy1 und ynab-sync-h9s8f ein Kriterium „Abschluss-Suche über die READMEs aller BCs“.
