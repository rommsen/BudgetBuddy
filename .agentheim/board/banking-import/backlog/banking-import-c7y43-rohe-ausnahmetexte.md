---
id: banking-import-c7y43
title: "Rohe Ausnahmetexte erreichen Client und Historie"
status: backlog
type: bug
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
Bestandsreview banking-import vom 2026-12-03, Gruppe G3, von Roman als Task gewählt.

## What
Alle Befunde der Gruppe in Befundform, wörtlich aus dem Bericht `.agentheim/knowledge/reviews/2026-12-03-banking-import.md`:

### G3 Rohe Ausnahmetexte erreichen Client und Historie (mittel, 5 Befunde, banking-import)

Der ING-Weg gibt nur feste Sätze nach außen; Comdirect, Sitzung und Einstellungen geben `ex.Message` weiter.

- src/Server/BankImport.fs:494 | CLAUDE.md Security-Fallen und README **Invariante Fehlertexte** | mittel | `failingSessionOnException` schreibt `ex.Message` in Sitzung, `sync_sessions` und Client (Zeile 498, ebenso 730 `start_sync`); festen deutschen Satz mit Typnamen, Meldung ins Server-Log.
- src/Server/Api.fs:213 | CLAUDE.md Security-Fallen und standards/backend/overview.md | mittel | `saveComdirectCredentialsWith` gibt `ex.Message` beim Schreiben verschlüsselter Zugangsdaten an den Client (ebenso `cancel_sync`, Zeile 769); fester Satz wie `IngSettings.storageFailed`.
- src/Server/Ledger/CommandHandlers.fs:1651 | README **Invariante Sitzungsende** | mittel | `WriteFailed ex.Message` geht beim Comdirect-Abruf ungefiltert in Sitzung und Client; nur Anzahl mit „Grund im Server-Log“. Schon in ledger-h7de3 (Fehlertexte in Ereignissen).
- src/Server/BankImport.fs:649 | standards/backend/overview.md Konventionen | niedrig | „Comdirect credentials not configured …“ geht englisch ins Sheet; deutscher Satz.
- src/Server/Api.fs:784 | review-backend Punkt 7 und ADR 0093 Punkt 8 | niedrig | `loadYnabTransactionsOfAccount` verwirft den `YnabError` ohne Logzeile; mit `ynabErrorText` loggen.

## Acceptance criteria
- [ ] To be defined during refinement.

## Notes
Captured via `quick-capture` on 2026-12-03, raw, unrefined. Needs a `modeling` refine pass before it can be promoted. Der Befund `src/Server/Ledger/CommandHandlers.fs:1651` (`WriteFailed ex.Message`) steckt schon in ledger-h7de3 (Fehlertexte in Ereignissen); dort bauen, nicht doppelt.
