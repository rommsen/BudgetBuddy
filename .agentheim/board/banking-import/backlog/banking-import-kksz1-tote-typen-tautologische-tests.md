---
id: banking-import-kksz1
title: "Tote Typen und tautologische Tests rund um Comdirect und Duplikate"
status: backlog
type: chore
context: banking-import
created: 2026-12-03
completed:
depends_on: []
blocks: []
tags: [bestandsreview, captured]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Bestandsreview banking-import vom 2026-12-03, Gruppe G5, von Roman als Task gewählt.

## What
Alle Befunde der Gruppe in Befundform, wörtlich aus dem Bericht `.agentheim/knowledge/reviews/2026-12-03-banking-import.md`:

### G5 Tote Typen und tautologische Tests rund um Comdirect und Duplikate (mittel, 8 Befunde, banking-import)

Code ohne Aufrufer und Tests, die keinen Produktionscode laufen lassen.

- src/Shared/Domain.fs:825 | .claude/rules/semantic-messaging.md und CLAUDE.md Security-Fallen | mittel | `ComdirectAuthState` mit `Authenticated of accessToken * refreshToken` hat keinen Aufrufer und liegt im Remoting-Bereich; löschen.
- src/Tests/YnabClientTests.fs:706 | test-doctrine.md Punkt 6 | mittel | Sechs Tests (706, 741, 751, 758, 789, 822) rechnen ihr Ergebnis im Test selbst; löschen, das Verhalten decken DuplicateDetectionTests.fs:520 ff. und BankImportTests.fs:1220/1234.
- src/Tests/ComdirectClientTests.fs:82 | test-doctrine.md Punkt 6 | mittel | „Can decode Challenge from JSON“ kodiert einen anonymen Record; als echten Decoder-Test umschreiben oder löschen.
- src/Tests/ComdirectClientTests.fs:97 | test-doctrine.md Punkt 6 und 19 | niedrig | `Contains "requestId"` ist schon durch `clientRequestId` erfüllt; exakter Vergleich, deutscher Name.
- src/Tests/DuplicateDetectionTests.fs:641 | test-doctrine.md Punkt 6 | niedrig | „countDuplicates counts correctly“ mit `countDuplicates` löschen; ebenso „custom date tolerance“ (489).
- src/Tests/DuplicateDetectionTests.fs:448 | test-doctrine.md Punkt 6 | niedrig | Feldkopie (448) und `List.map` auf leer (426) löschen.
- src/Shared/Domain.fs:923 | .claude/rules/semantic-messaging.md | niedrig | `SyncError.TanTimeout` erzeugt der Server nirgends; streichen oder verdrahten.
- src/Server/DuplicateDetection.fs:177 | .claude/rules/semantic-messaging.md | niedrig | `countDuplicates` ohne Aufrufer, englischer Grund in `PossibleDuplicate` (147) nie gezeigt; löschen bzw. weglassen.

## Acceptance criteria
- [ ] To be defined during refinement.

## Notes
Captured via `quick-capture` on 2026-12-03, raw, unrefined. Needs a `modeling` refine pass before it can be promoted.
