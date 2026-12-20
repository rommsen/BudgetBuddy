---
id: infrastructure-h9xj7
title: "readme-delta-check findet Bezeichner, die der Code-Diff löscht, in allen READMEs: Prüfung 9 mit --removed-from <ref>"
status: backlog
type: feature
context: infrastructure
created: 2026-12-20
completed:
depends_on: []
blocks: []
tags: [captured, readme-gate, learn]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Vier Verifier-FAILs (ledger-fb961, ledger-pjqs6, zwei frühere laut Protokoll) hatten dieselbe Ursache: ein im Code
gelöschter Bezeichner (`bookingAccountBbOwnedText`, `openOnBudgetAccounts`, `loadEntriesNotLinkedToYnab`,
`isOpenCapture`) blieb in einer README außerhalb der ersetzten Bullets stehen. Prüfung 7 von
`scripts/readme-delta-check.mjs` sieht nur die Begriffe der ersetzten Bullets.

## What
- Neue Option `--removed-from <git-ref>` in `scripts/readme-delta-check.mjs`: Bezeichner aus den Minus-Zeilen von
  `git diff <ref> -- src/`, die danach in `src/` nirgends mehr vorkommen, werden in allen READMEs unter
  `.agentheim/knowledge/contexts/` gesucht (die README des `--bc` nach dem Delta).
- Ein Treffer ist Exit 1 mit Datei, Zeile und Satz, außer der Satz sagt ausdrücklich, dass der Bezeichner weg ist
  („entfallen“, „gelöscht“, „gibt es nicht mehr“, „bis <task-id>“) oder er steht per `--keep` mit Grund im OUTCOME.
- CLAUDE.md, Abschnitt README-Deltas: Worker, Verifier und Conductor rufen das Gate mit `--removed-from <Merge-Basis>`.

## Acceptance criteria
- [ ] To be defined during refinement. Vorschlag aus dem learn-Lauf: Test in `scripts/readme-delta-check.test.mjs` mit
      dem Fall ledger-fb961 (gelöschter Bezeichner in fremder README ohne Delta Exit 1, mit „ist entfallen“ Exit 0, mit
      `--keep` Exit 0); ein Bezeichner, der noch woanders in `src/` vorkommt, gilt nicht als gelöscht; CLAUDE.md-Satz
      und Gate-Kopplung nachgezogen; `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Captured via `quick-capture` on 2026-12-20 — raw, unrefined. Needs a `modeling` refine pass before it can be promoted.
Quelle: learn-Skill 2026-12-20 nach dem Verifier-FAIL in ledger-fb961 Iteration 1, Diff von Roman freigegeben. Fundstellen
im Protokoll: „Verification failed“ mit Reasons zu `bookingAccountBbOwnedText` (ledger-fb961), `openOnBudgetAccounts`
(ledger-pjqs6), `loadEntriesNotLinkedToYnab`, `mergeObservedInYnab`/`isOpenCapture`.
