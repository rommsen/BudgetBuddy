---
id: ynab-sync-k9r4v
title: "Kann-Sammlung ynab-sync"
status: backlog
type: chore
context: ynab-sync
created: 2026-11-14
completed:
depends_on: []
blocks: []
tags: [ynab-sync, review]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Funde aus Reviews, die stimmen, aber die Schwelle für ein eigenes Ticket nicht erreichen (CLAUDE.md, Backlog-Disziplin).
Wird nie automatisch gebaut.

## Funde
1. **Review-Lauf 2026-11-14 (ledger-ea70s)**: `src/Server/YnabClient.fs` `createTransactionFor` (~:1271) hat keinen Aufrufer, der Kommentar an `sharedHttpClient` (~:1226) verweist noch darauf. Löschen und Kommentar anpassen.
2. **Review-Lauf 2026-12-03 (banking-import-c7y43)**: `save_ynab_token` (`src/Server/Api.fs` ~322), `save_sync_settings` (~290) und `save_lena_flag_color` (~302) geben bei einer Ausnahme `SettingsError.DatabaseError (…, ex.Message)` an den Client. Wie in banking-import-c7y43 einen festen Satz nach außen, Text ins Server-Log; ein konkreter Leak ist nicht belegt.
- Refinement 2026-12-05 (design-system-bh4kx): „Token speichern“ in den Einstellungen hat keinen Laufzustand (`Settings/View.fs:269` übergibt fest `false`), ein Doppeltipp speichert zweimal.
