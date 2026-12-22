---
id: ledger-eaab1
title: "Depotbewertung bucht in Randfällen falsche Beträge"
status: backlog
type: bug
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
Gruppe G3 aus dem Bestandsreview ledger vom 2026-12-22, von Roman zur Task gewählt.

## What
Bericht: `.agentheim/knowledge/reviews/2026-12-22-ledger.md`, Gruppe G3.

- src/Server/Ledger/Depot.fs:511 (mit 376) | ADR 0117 Punkt 5 und Nachtrag 2026-12-21 Punkt 1 | hoch | Im Budget-Konto nicht voll ausgleichen, wenn seit der Basis ein Übertrag ohne passende Stückänderung steht; Test und ADR-Nachtrag dazu.
  Basis 10 Stück und 1.000 €, Übertrag +500 €, Papier noch nicht im Bestand: BB bucht −500 € nach „Zu verteilen“. Der Code folgt dem Wortlaut des ADR, also entscheidet Roman. Ob die ING Käufe später im Bestand als auf dem Konto zeigt, ist nicht belegt.
- src/Server/Ledger/CommandHandlers.fs:2147 | ADR 0117 Punkt 5, Takt | niedrig | Das Wiederherstellen einer Bewertung ablehnen, wenn das Konto schon eine neuere hat.
- src/Server/Ledger/Depot.fs:546 (Testlücke src/Tests/LedgerValuationTests.fs:272) | .claude/rules/test-doctrine.md Punkt 1 und 4 | mittel | Je ein Fall „nach der Basis verschoben“ und „nach der Basis verbunden“.
- src/Server/Ledger/Depot.fs:492 (Testlücke LedgerValuationTests.fs) | .claude/rules/test-doctrine.md Punkt 4 | mittel | Komplettverkauf mit und ohne Übertrag hinaus testen.
- src/Client/Components/Ledger/View.fs:3745 (auch 3753) | standards/frontend/styleguide.md §8 | niedrig | Bei weniger Stück „Setze den Verkauf als Übertrag von diesem Konto.“
- src/Server/Ledger/CommandHandlers.fs:2667 | .claude/rules/semantic-messaging.md | niedrig | `recordDepotSecurities` löschen, nur Tests rufen es.

Beim Verfeinern zu klären: Zeigt die ING einen Kauf im Bestand später als auf dem Konto? Und was soll BB in der Lücke tun, Bewertung auslassen oder nur den Kurseffekt buchen (Entscheidung Roman, Nachtrag zu ADR 0117, Depots als Wertpapierkonten)?

## Acceptance criteria
- [ ] To be defined during refinement.

## Notes
Captured via `quick-capture` on 2026-12-22, raw, unrefined. Needs a `modeling` refine pass before it can be promoted. Die Task ist bewusst groß, kleiner geschnitten wird beim Verfeinern.
