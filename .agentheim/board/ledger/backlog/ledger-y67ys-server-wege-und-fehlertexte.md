---
id: ledger-y67ys
title: "Server: „Geprüft“ per Sammelaktion ohne Ereignis, englische und rohe Fehlertexte, vier Rundungen für Milliunits"
status: backlog
type: chore
context: ledger
created: 2026-12-05
completed:
depends_on: []
blocks: []
tags: [captured, review]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Bestandsreview ledger vom 2026-12-05, Gruppe G3. Roman hat die Gruppe als Task gewählt.

## What
Alle Befunde der Gruppe in Befundform, wörtlich aus dem Bericht `.agentheim/knowledge/reviews/2026-12-05-ledger.md`:

### G3 Server: „Geprüft“ per Sammelaktion ohne Ereignis, englische und rohe Fehlertexte, vier Rundungen für Milliunits (mittel, 8 Befunde, ledger)
Die Fehlertexte berühren ledger-h7de3 (Fehlertexte in Ereignissen), die dort genannten Stellen sind hier nicht wiederholt.

- src/Server/Ledger/CommandHandlers.fs:2128 | ADR 0050 Punkt 12 | mittel | `changeReviewMarkBatch` zählt eine nicht verknüpfte Buchung als gescheitert, ohne Ereignis; der Einzelweg (`sendReviewMark`) und die anderen Sammelwege (`setEntryCategoryBatch`, `changeFlagBatch`) schreiben das Ereignis und `EntryReviewMarkWriteBackFailed`. Angleichen.
- src/Server/Validation.fs:263 | standards/backend/overview.md „Konventionen“ (konkrete Meldungen auf Deutsch) | mittel | `validateManualTransaction` liefert englische Sätze („Amount must be greater than zero“, „Date cannot be in the future“, „Date is too far in the past“, „Amount is unreasonably large“), die „Neue Buchung“ als Serverfehler zeigt. Deutsche Sätze, etwa die `Amount*Text`-Konstanten aus Zeile 676.
- src/Server/Api.fs:638 | standards/backend/overview.md „Konventionen“, Kommentar `remotingErrorResult` Api.fs:2122 (infrastructure-vp308) | mittel | `setDefaultBudget`, `setDefaultAccount`, `setQuickAddAccount` (638, 647, 656) und `saveLenaFlagColor` (301) geben rohen `ex.Message` an den Client. Fester deutscher Satz, die Ausnahme ins Log.
- src/Server/Validation.fs:260 | standards/backend/overview.md „Konventionen“ (Validierung an der API-Grenze) | niedrig | „Neue Buchung“ prüft nicht auf höchstens zwei Nachkommastellen, anders als `validateAmountChange` (Zeile 696) und Bob (Zeile 570). Ergänzen und mit den übrigen Fehlern sammeln.
- src/Server/YnabClient.fs:1869 | standards/backend/overview.md „Konventionen“ (Beträge als Milliunits) | niedrig | Vier Umrechnungen Euro nach Milliunits: abgeschnitten (`milliunitsOf`, YnabClient.fs:835 und 894, CommandHandlers.fs:1502), kaufmännisch (`Shared.Budgeting.toMilliunits`), zur geraden Zahl (`manualTransactionMilliunits`). Eine Funktion.
- src/Server/Api.fs:321 | .claude/rules/test-doctrine.md Punkt 14, Vorbild `comdirectCredentialsStorageFailedText` Api.fs:177 | niedrig | `saveYnabToken` gibt beim Speichern `ex.Message` an den Client. Fester Satz wie beim Comdirect-Weg.
- src/Server/Ledger/CommandHandlers.fs:1793 | CLAUDE.md „Sprache“ (echte Umlaute) | niedrig | „Kein Standard-Budget gewaehlt“ geht von „Jetzt spiegeln“ an den Client. „gewählt“.
- src/Server/BotApi.fs:325 | ADR 0097 Gründe (alle Bot-Antworten als JSON über `respond`/`errorBody`) | niedrig | `previewHandler` und `categoriesHandler` fangen keine Ausnahme; in der Produktion kommt ein leeres 500 statt JSON. Wie im `commitHandler` mit festem Satz und Log-Zeile antworten.

## Acceptance criteria
- [ ] To be defined during refinement.

## Notes
Captured via `quick-capture` on 2026-12-05, raw, unrefined. Braucht einen Refine-Lauf in `modeling`, bevor sie nach todo geht. Überschneidet sich mit ledger-h7de3 (Fehlertexte in Ereignissen); die dort genannten Stellen nicht doppelt bauen.
