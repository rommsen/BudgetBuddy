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
