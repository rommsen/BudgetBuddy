---
id: banking-import-c7y43
title: "Rohe Ausnahmetexte erreichen Client und Historie"
status: done
type: bug
context: banking-import
created: 2026-12-03
completed:
depends_on: []
blocks: []
tags: [bestandsreview, security, fehlertexte]
related_adrs: [0093]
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

- [ ] `failingSessionOnException` (`src/Server/BankImport.fs:494`) schreibt in Sitzung, `sync_sessions` und Antwort an den Client einen festen deutschen Satz mit dem Typnamen der Ausnahme, etwa „Der Abruf brach mit einem internen Fehler ab (InvalidOperationException). Der Grund steht im Server-Log.“ `ex.Message` geht nur ins Server-Log. Dasselbe gilt für `start_sync` (Zeile 730).
- [ ] `saveComdirectCredentialsWith` (`src/Server/Api.fs:213`) und `cancel_sync` (Zeile 769) geben bei einer Ausnahme einen festen Satz zurück, nach dem Vorbild `IngSettings.storageFailedText`; `ex.Message` nur ins Server-Log.
- [ ] Fehlen die Comdirect-Zugangsdaten (`comdirectSetupOf`, BankImport.fs:649), lautet der Satz deutsch und nutzt das Wort aus banking-import-kqj13: „Comdirect ist nicht eingerichtet. Richte die Zugangsdaten in den Einstellungen ein.“ (Wortlaut im Outcome, falls angepasst).
- [ ] `loadYnabTransactionsOfAccount` (`src/Server/Api.fs:784`) schreibt beim verworfenen `YnabError` eine Logzeile mit `ynabErrorText`; das Verhalten nach außen bleibt.
- [ ] Je Stelle ein Test auf der billigsten Ebene (Handler mit Ports bzw. API-Adapter): ein Port wirft eine Ausnahme mit einem erkennbaren Geheimtext; der Text steht weder in der Antwort noch in der gelesenen Sitzung, der feste Satz schon, und das Server-Log enthält ihn (Log-Umleitung in `testSequencedGroup TestGroups.InMemoryDb`, Doktrin Punkt 16). Die Tests sind vor dem Fix rot.
- [ ] README banking-import: **Invariante Fehlertexte** sagt, dass auch Ausnahmen in Sitzung, Einstellungen und Abbruch nur feste Sätze nach außen geben.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes

Refinement 2026-12-03: Befunde am Code nachgelesen, sie gelten.

Nicht Teil dieser Task: `WriteFailed ex.Message` in `src/Server/Ledger/CommandHandlers.fs:1651`. Der Befund steckt in ledger-h7de3 (Fehlertexte in Ereignissen) und wird dort gebaut.

Hängt an banking-import-kqj13 (Bankeinstellungen nach DS-Muster) nur wegen des Worts „nicht eingerichtet“; läuft der Satz aus BankImport.fs:649 vorher, gilt das Wort trotzdem, weil Roman es am 2026-12-03 festgelegt hat. Darum kein `depends_on`.

Prüfliste CLAUDE.md Security-Fallen: Comdirect-Zugangsdaten verlassen den Server nicht, auch nicht in Fehlermeldungen (Doktrin Punkt 14). Der Test für `saveComdirectCredentialsWith` belegt das mit einem Geheimtext in der Ausnahme.

## Outcome

Ausnahmen geben nach außen nur feste Sätze, der Text der Ausnahme steht nur im Server-Log (`eprintfn` mit Operation, Typname und Meldung).

- `src/Server/BankImport.fs`: `internalFailureText` liefert „Der Abruf brach mit einem internen Fehler ab (<Typname>). Der Grund steht im Server-Log.“. `failingSessionOnException` (start_sync, confirm_tan) schreibt diesen Satz in Sitzung, `sync_sessions` (`RecordChanged`) und Antwort. Der äußere Fang von `startSyncWith` (Ausnahme vor der Sitzung) gibt denselben Satz zurück. `comdirectNotSetUpText` = „Comdirect ist nicht eingerichtet. Richte die Zugangsdaten in den Einstellungen ein.“ (Wortlaut wie in der Task) ersetzt den englischen Satz in `comdirectSetupOf`.
- `src/Server/Api.fs`: `saveComdirectCredentialsWith` meldet `comdirectCredentialsStorageFailedText` („Die Comdirect-Zugangsdaten ließen sich nicht lesen oder speichern. Der Grund steht im Server-Log.“, Vorbild `IngSettings.storageFailedText`). `cancelSyncWith` meldet „Der Abruf ließ sich nicht abbrechen (<Typname>). Der Grund steht im Server-Log.“. Neu ist `ynabTransactionsOrLogged`: bei einem `YnabError` steht `ynabErrorText` im Server-Log, nach außen bleibt es bei `None`. Live angeschlossen ist sie an genau einer Stelle, in `loadYnabTransactionsOfAccount`, das Comdirect (`loadYnabTransactionsForImport`, `liveImportTargetWith`) und die ING (`liveIngImportTargetWith`) nutzen. Dort ersetzt sie das frühere `match` direkt, es gibt keinen zweiten Weg.
- Tests: neue Liste „Fehlertexte: Ausnahmen geben nur feste Sätze nach außen“ (`exceptionTextTests` in `src/Tests/BankImportTests.fs`, eigener Block zwischen `startSyncAfterRestartTests` und `retryLaterSyncTests`, `testSequencedGroup TestGroups.InMemoryDb` wegen geteilter DB und `Console.SetError`). Sie hat sechs Fälle: Abruf wirft, Ausnahme vor der Sitzung, fehlende Zugangsdaten, Speichern der Zugangsdaten wirft, Abbruch wirft, YNAB-Fehler beim Lesen. Jeder Fall mit Ausnahme nutzt einen eindeutigen Geheimtext. Geprüft wird: der Text steht nicht in Antwort und Historie, der feste Satz schon, und der Geheimtext steht im Server-Log. Vor dem Fix waren alle sechs rot (Assertion, kein Compile-Fehler). Drei bestehende Tests erwarteten den rohen Ausnahmetext und prüfen jetzt den festen Satz: `BankImportTests.fs` Zeilen 421 und 669 und `FetchRunTests.fs` „Ausnahme beim Abschluss der Anmeldung ohne Abbruch …“ (Name angepasst auf „… mit dem festen Satz“).
- Nicht angefasst: `WriteFailed ex.Message` in `src/Server/Ledger/CommandHandlers.fs` (ledger-h7de3).
- README-Delta mit `npm run check:readme-delta -- --bc banking-import` geprüft: Exit 0, „Ganz nachlesen: keine Einträge“, kein `--keep`.
- `./verify.sh`: VERIFY: PASS (dotnet 6046 grün, 17 opt-in übersprungen, node 393 grün, Build, npm run build, guard:classes, guard:tokens grün).