---
id: banking-import-zm271
title: "Ergebnis von „Abrufen“: kein „Nichts Neues“ bei nicht abgerufener Bank, einheitliche Wörter und feste deutsche Sätze"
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
Bestandsreview banking-import vom 2026-12-12, Gruppe G4 (Ergebnis von „Abrufen“: „Nichts Neues“ trotz nicht abgerufener Bank, uneinheitliche Wörter (hoch, 8 Befunde, banking-import)). Kopf und Satz des Ergebnisses sprechen für alle Banken, auch wenn eine nicht abgerufen wurde, und dieselben Zustände heißen und färben sich je Seite anders.

## What
Alle Befunde der Gruppe G4 aus `.agentheim/knowledge/reviews/2026-12-12-banking-import.md` beheben. Befunde mit „(asr13)“ stehen auch in der Kann-Sammlung banking-import-asr13 und werden dort mit dieser Task gestrichen.

- src/Client/Components/Fetch/Types.fs:266 | standards/frontend/styleguide.md §8 (Direkt & ehrlich) | hoch | Bei 0 neuen Buchungen steht „Nichts Neues“ und „Seit dem letzten Abruf gibt es keine neuen Umsätze.“ (253, 267), auch wenn eine Bank `BankLineFailed` hat; Kopf und Satz auf die erfolgreichen Banken beschränken. Berührt banking-import-h6m2w (Satz der Bank in der Meldung), dort geht es um die Meldung bei geschlossenem Sheet.
- src/Client/Components/Fetch/Types.fs:169 | standards/frontend/styleguide.md §2 (eine Farbe, eine Bedeutung), ADR 0087 Punkt 3 | mittel | Die ING-Sperre steht im Ergebnis rot „nicht abgerufen“, in der Karte ING gelb „Gesperrt“ (Settings/Types.fs:654); eine Rolle auf beiden Seiten.
- src/Client/Components/Ledger/View.fs:534 | standards/frontend/styleguide.md §8 (Konsistente Begriffe) | mittel | Das unsichere Duplikat heißt „doppelt?“, „Vielleicht doppelt.“ (1081), „Möglicherweise doppelt“ (1086) und „unsicheres … wartet auf dich“ (Fetch/Types.fs:286); Kurz- und Langform festlegen.
- src/Server/BankImport.fs:670 | README banking-import, Invariante Fehlertexte (nach außen nur ein fester Satz) | mittel | `describeFailure` gibt bei `BookingFailed` `ex.Message` aus `Ledger/CommandHandlers.fs:1838` an Sitzung und Client; wie `IngImport.ingAccountFailureText` nur Anzahl und „Grund im Server-Log“.
- src/Server/BankPort.fs:43 | standards/backend/overview.md Konventionen (konkrete Meldungen auf Deutsch) | mittel | Englische Sätze aus `knownComdirectCodeMessage`, `comdirectErrorToString`, `ComdirectClient.fs:450/453`, `ComdirectAuthSession.fs:191/223` gehen an Sitzung, Sheet und Einstellungen; feste deutsche Sätze (asr13).
- src/Client/Components/Fetch/View.fs:84 | standards/frontend/styleguide.md §7.13 (Fehler mit „Erneut“) | niedrig | Der Fehlerzustand bietet nur „Schließen“; „Erneut abrufen“ anbieten, wenn der Fehler nicht an einer TAN hängt.
- src/Client/Components/BankConnectionBadge.fs:29 | BC-README banking-import, **Abrufen** (die Seite Sync gibt es nicht mehr) | niedrig | „Nächster Sync ohne TAN“ und „braucht eine TAN“ in „Abruf“ ändern, Kommentar in Zeile 9 („SyncFlow“) mitziehen.
- src/Client/Components/Fetch/Types.fs:6 | BC-README banking-import, Abruf ohne YNAB-Ziel | niedrig | Kommentar „bucht … ins Kassenbuch und nach YNAB“ in „und mit YNAB-Ziel nach YNAB“ ändern.

## Acceptance criteria
- [ ] Im Refinement festzulegen.

## Notes
Angelegt per `quick-capture` am 2026-12-12 aus `/architecture-review banking-import`, roh und unverfeinert. Bewusst groß; kleiner geschnitten wird im Refinement (`agentheim:modeling`), wenn Roman das will. Bericht: `.agentheim/knowledge/reviews/2026-12-12-banking-import.md`.
