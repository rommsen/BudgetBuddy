---
id: ledger-t7ghn
title: "Kassenbuch: Reste von YNAB und Code, den nur Tests rufen, streichen"
status: backlog
type: refactor
context: ledger
created: 2026-12-22
completed:
depends_on: []
blocks: []
tags: [captured]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Gruppe G5 aus dem Bestandsreview ledger vom 2026-12-22, von Roman zur Task gewählt.

## What
Bericht: `.agentheim/knowledge/reviews/2026-12-22-ledger.md`, Gruppe G5.

- src/Shared/Domain.fs:1259 (auch 1276, 1307, 1430, 1517, 1598, 1652, 1694) | ADR 0119 Punkt 1, review-complexity 1 | niedrig | `…WriteBack`, `PushToYnabWriteBack` und `PushFailure` samt Client-Zweigen und Tests streichen, Decoder bleiben.
  Der Server erzeugt keinen Fehlschlag mehr, der Client hat 33 Zeilen dafür. Rund 350 Zeilen weniger. Einzeln bekannt (ledger-k4n2s). Zuerst bauen, G1 und G6 werden dadurch kleiner.
- src/Shared/Api.fs:219 (dazu `RemoveSearch`, `reviewMarkActionFor`, `SplitEditor.isBalanced`) | review-complexity 1 | niedrig | Endpunkt `getLedgerEntriesForAccount`, Nachricht und Funktionen ohne Aufrufer streichen (Endpunkt bekannt, ledger-k4n2s).
- src/Tests/LedgerCashBookingTests.fs:203 | .claude/rules/test-doctrine.md Punkt 2 und 6 | mittel | `Api.importTargetWith` (Api.fs:458) löschen, die Fälle über `liveImportTargetWith` prüfen.
- src/Tests/LedgerPageTests.fs:488 | .claude/rules/test-doctrine.md Punkt 6 | mittel | `Shared.Domain.ledgerBalance` und seine vier Tests löschen, die Produktion rechnet mit `ledgerBalancesByAccount`.
- src/Tests/ValidationTests.fs:624 (auch 646, 650) | .claude/rules/test-doctrine.md Punkt 6 | niedrig | `splitErrorText`, `validateTargetRetry`, `parseApplicationId` samt Tests löschen.
- src/Tests/SplitTransactionTests.fs:102 (auch LedgerReviewMarkClientTests.fs:115, LedgerSplitEditorClientTests.fs:255) | .claude/rules/test-doctrine.md Punkt 6 | niedrig | `buildCashbackSplit`, `reviewMarkActionFor`, `isBalanced` samt Tests löschen.

Verhalten bleibt gleich, Decoder gespeicherter Ereignisse bleiben. Remoting-Vertrag: Fixtures in `scripts/*.test.mjs` im selben Schritt mitziehen. Sinnvoll vor der Task zu G1 (alte Stände).

## Acceptance criteria
- [ ] To be defined during refinement.

## Notes
Captured via `quick-capture` on 2026-12-22, raw, unrefined. Needs a `modeling` refine pass before it can be promoted. Die Task ist bewusst groß, kleiner geschnitten wird beim Verfeinern.
