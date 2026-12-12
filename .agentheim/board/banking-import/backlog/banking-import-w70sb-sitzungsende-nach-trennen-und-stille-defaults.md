---
id: banking-import-w70sb
title: "Abruf im Server: Sitzungsende nach „Trennen“ in der Historie, Fehlernamen nach Fachbegriff, keine stillen Defaults"
status: backlog
type: bug
context: banking-import
created: 2026-12-12
completed:
depends_on: []
blocks: []
tags: [captured, bestandsreview]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Bestandsreview banking-import vom 2026-12-12, Gruppe G5 (Abruf im Server: Sitzungsende nach Trennen fehlt in der Historie, Fehlernamen und stille Defaults (mittel, 8 Befunde, banking-import)). Ein Trennen bei offener TAN schreibt das Ende der Sitzung nicht fort, und Fehlerfälle und Einstellungen werden still umgedeutet.

## What
Alle Befunde der Gruppe G5 aus `.agentheim/knowledge/reviews/2026-12-12-banking-import.md` beheben. Befunde mit „(asr13)“ stehen auch in der Kann-Sammlung banking-import-asr13 und werden dort mit dieser Task gestrichen.

- src/Server/BankImport.fs:887 | README banking-import, Invariante Sitzungsende und Invariante Trennen | mittel | `disconnectBankWith` setzt die Sitzung nur im Speicher auf `Failed`, ohne `Sessions.RecordChanged`; der Eintrag bleibt in `sync_sessions` offen und fehlt in `latestFinishedStartedAt`, wie in `cancelRunWith` fortschreiben.
- src/Server/BankImport.fs:669 | .claude/rules/semantic-messaging.md (Namen nach Absicht und Fachbegriff) | niedrig | `TargetUnavailable` und `BookingFailed` werden zu `YnabImportFailed`, jede Ausnahme zu `DatabaseError` (626, 860); Fälle nach Fachbegriff einführen.
- src/Server/Api.fs:118 | .claude/rules/query-safety.md (kein stiller Default in Konvertern) | niedrig | Unlesbares `sync_days_to_fetch` wird still 30, `sync_auto_fetch_enabled` (120) still „an“; Log-Zeile wie bei `autoFetchIntervalFromStored`.
- src/Server/ComdirectClient.fs:139 | .claude/rules/query-safety.md (kein stiller Default); README Anticorruption layer Comdirect | niedrig | Fehlendes `amount.unit` wird still „EUR“; als Pflicht lesen oder den Umsatz als unlesbar melden.
- src/Server/Api.fs:957 | standards/backend/overview.md (Validierung an der API-Grenze) | niedrig | `getSyncHistory` reicht `count` ungeprüft an `LIMIT`, negativ liefert alles; an der Grenze begrenzen.
- src/Server/Api.fs:41 | .claude/rules/semantic-messaging.md (nicht verdrahtet wird gelöscht) | niedrig | `syncErrorToString` und `combineErrors` (37) ohne Aufrufer löschen (asr13).
- src/Server/Api.fs:285 | standards/backend/overview.md (vorhandene Helfer nutzen) | niedrig | Die Comdirect-Zugangsdaten werden ein drittes Mal mit eigenen String-Schlüsseln gelesen; Schlüssel als Konstanten wie in `IngSettings.fs` bündeln.
- src/Server/ComdirectClient.fs:536 | standards/backend/overview.md (Validierung an der API-Grenze); `Validation.fs:45` | niedrig | Die Konto-Id geht ungeprüft per `sprintf` in den URL-Pfad; `Uri.EscapeDataString` oder Formatprüfung beim Speichern (asr13).

## Acceptance criteria
- [ ] Im Refinement festzulegen.

## Notes
Angelegt per `quick-capture` am 2026-12-12 aus `/architecture-review banking-import`, roh und unverfeinert. Bewusst groß; kleiner geschnitten wird im Refinement (`agentheim:modeling`), wenn Roman das will. Bericht: `.agentheim/knowledge/reviews/2026-12-12-banking-import.md`.
