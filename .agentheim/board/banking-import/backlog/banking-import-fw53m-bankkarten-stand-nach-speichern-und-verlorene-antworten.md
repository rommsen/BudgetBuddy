---
id: banking-import-fw53m
title: "Karten Comdirect und ING: Stand nach dem Speichern nachlesen, verlorene Antworten gelb statt rot"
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
Bestandsreview banking-import vom 2026-12-12, Gruppe G2 (Karten Comdirect und ING: Stand nach Speichern falsch, verlorene Antworten rot statt gelb (hoch, 9 Befunde, banking-import)). Nach Aktionen in den Einstellungen liest der Client den Stand der Bankverbindung oder der ING nicht nach, und eine fehlende Antwort erscheint als roter technischer Fehler.

## What
Alle Befunde der Gruppe G2 aus `.agentheim/knowledge/reviews/2026-12-12-banking-import.md` beheben. Befunde mit „(asr13)“ stehen auch in der Kann-Sammlung banking-import-asr13 und werden dort mit dieser Task gestrichen.

- src/Client/Components/Settings/State.fs:516 | README banking-import, Invariante Abbruch (geänderte Zugangsdaten trennen die Verbindung) | hoch | `ComdirectCredentialsSaved (_, Ok _)` lädt den Stand nicht neu, die Karte zeigt weiter „Verbunden“, obwohl der Server getrennt hat (`Api.fs:216`); im Ok-Zweig `LoadBankStatus` mitschicken.
- src/Client/State.fs:610 | README banking-import, Karte Comdirect: Laufzustände | mittel | Nach `FetchFinished` und `TanRequired` aus „Abrufen“ liest der Root den Stand der Einstellungen nicht neu; steht die Seite auf Einstellungen, `SettingsMsg LoadBankStatus` mitschicken.
- src/Client/Components/Settings/State.fs:734 | README banking-import, Invariante verlorene Antwort (gelb `SettingsNote.Uncertain`) | mittel | Eine verlorene Antwort von `testComdirectConnection` wird rot „Verbindungstest gescheitert: <ex.Message>“, obwohl eine Push-TAN laufen kann; eigene Nachricht mit gelbem Satz wie `ComdirectTanAnswerLost`.
- src/Client/Components/Settings/State.fs:290 | README banking-import, Invariante verlorene Antwort | mittel | Verlorene Antwort von `saveIngCredentials` erscheint als `DatabaseError`; `SaveFailure.AnswerMissing` mit `saveAnswerMissingText` nutzen.
- src/Client/Components/Settings/State.fs:358 | README banking-import, Invariante verlorene Antwort | mittel | Dasselbe für `saveIngImportAccounts`.
- src/Client/Components/Settings/State.fs:324 | README banking-import, Invariante verlorene Antwort und Sperre nach Anmeldeablehnung | mittel | Verlorene Antwort von `testIngConnection` wird rot mit technischem Text, die ING-Sicht wird nicht neu gelesen; gelber Satz und danach `reloadIngCmd`, damit eine Sperre sichtbar wird.
- src/Client/Components/Settings/State.fs:294 | standards/frontend/overview.md Gelerntes (späte Antworten), Vorbild `ComdirectCredentialsSaved of ComdirectSettings * …` | mittel | `IngCredentialsSaved (Ok ())` urteilt über die Eingabe beim Eintreffen und leert sie; die gesendeten `IngCredentials` in der Antwort tragen.
- src/Server/Api.fs:2211 | .claude/rules/semantic-messaging.md (keine Logik inline in `Api.fs`); standards/backend/overview.md (konkrete Meldungen) | mittel | `confirmComdirectTan` meldet jeden Fehler, auch Netzfehler, als „Comdirect-Zugangsdaten ungültig“; in eine `*With`-Funktion ziehen und nur `TanRejected`/`InvalidCredentials` als ungültig melden.
- src/Client/Components/Settings/Types.fs:548 | .claude/rules/elmish-state.md (Antwort-Nachrichten tragen das Ergebnis als Result) | niedrig | `bankDisconnectNote` erkennt die fehlende Antwort am Textvergleich; eigener Fall wie `LeaveFailure.AnswerMissing` (asr13).

## Acceptance criteria
- [ ] Im Refinement festzulegen.

## Notes
Angelegt per `quick-capture` am 2026-12-12 aus `/architecture-review banking-import`, roh und unverfeinert. Bewusst groß; kleiner geschnitten wird im Refinement (`agentheim:modeling`), wenn Roman das will. Bericht: `.agentheim/knowledge/reviews/2026-12-12-banking-import.md`.
