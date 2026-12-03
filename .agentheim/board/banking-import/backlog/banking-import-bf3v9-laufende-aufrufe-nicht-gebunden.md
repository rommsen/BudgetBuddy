---
id: banking-import-bf3v9
title: "Laufende Aufrufe nicht gebunden: Sheet „Abrufen“ hängt, Karte Comdirect startet eine zweite Push-TAN"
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
Bestandsreview banking-import vom 2026-12-03, Gruppe G1, von Roman als Task gewählt.

## What
Alle Befunde der Gruppe in Befundform, wörtlich aus dem Bericht `.agentheim/knowledge/reviews/2026-12-03-banking-import.md`:

### G1 Laufende Aufrufe nicht gebunden: Sheet „Abrufen“ hängt, Karte Comdirect startet eine zweite Push-TAN (hoch, 9 Befunde, banking-import)

Aufrufe des Sheets und der Karte Comdirect sind nicht an einen Laufzustand gebunden; Doppeltipps und späte Antworten führen zu falschen Zuständen.

- src/Client/Components/Fetch/State.fs:172 | README banking-import **Abrufen** und **Invariante verlorene Antwort** | hoch | Liest „Abrufen“ eine laufende Sitzung (zweites Gerät, Neuladen, Nachlesen), setzt `| _ ->` die Phase auf `FetchIdle` ohne weiterzulesen und das Sheet steht ohne Ende bei „Rufe ab…“; mit derselben Kette nachlesen wie `FetchRecovering`.
- src/Client/Components/Settings/View.fs:521 | standards/frontend/overview.md „Gelerntes“ und ADR 0071 | hoch | „Verbindung testen“ ist bei offener TAN und während `ComdirectConnectionValid = Loading` bedienbar, `TestComdirectConnection` (State.fs:659) hat keinen Wächter, ein zweiter Tipp entwertet die erste Push-TAN; Knopf sperren und im `update` abweisen.
- src/Client/Components/Settings/State.fs:684 | standards/frontend/overview.md „Gelerntes“ | mittel | „TAN bestätigt“ bleibt während `confirmComdirectTan` bedienbar, der zweite Aufruf schreibt einen roten Fehler neben „Verbunden“; bei `Loading` abweisen und sperren.
- src/Client/Components/Settings/State.fs:690 | .claude/rules/elmish-state.md und README **Invariante verlorene Antwort** | mittel | Eine verlorene Antwort von `confirmComdirectTan` erscheint als „Comdirect-Zugangsdaten ungültig“, obwohl die TAN gelungen sein kann; als Verbindungsabbruch mit eigenem Satz melden.
- src/Client/Components/Settings/View.fs:580 | standards/frontend/overview.md „Gelerntes“ und .claude/rules/elmish-state.md | mittel | „Zugangsdaten speichern“ (Comdirect) hat keinen Laufzustand, ein Doppeltipp speichert zweimal und trennt die Bankverbindung zweimal; `RemoteData<unit>` führen und sperren.
- src/Client/Components/Settings/State.fs:455 | Frontend-Review Punkt 3 (Antwort trägt das Ergebnis) | mittel | `ComdirectCredentialsSaved (Ok _)` nimmt die Konto-Id aus der Eingabe beim Eintreffen; die gesendeten `ComdirectSettings` in die Antwort legen.
- src/Client/Components/Settings/State.fs:490 | Frontend-Review Punkt 3 | mittel | `SyncSettingsSaved (Ok _)` setzt `DaysToFetch` aus der Eingabe beim Eintreffen, „Einstellungen speichern“ ist währenddessen nicht gesperrt; gesendeten Wert tragen und sperren.
- src/Client/Components/Settings/Types.fs:122 | .claude/rules/elmish-state.md „Verboten“ (kein Boolean für Async-Zustand) | mittel | `AutoFetchSaving: bool` als Laufzustand der Sync-Karte führen, gemeinsam mit dem Speichern der Tage.
- src/Client/Components/Settings/State.fs:442 | Frontend-Review Punkt 3 | niedrig | Ein Transportfehler beim Speichern erscheint als „Datenbankfehler beim Speichern“ (auch State.fs:129, :90); eigenen Satz für „Antwort fehlt“.

## Acceptance criteria
- [ ] To be defined during refinement.

## Notes
Captured via `quick-capture` on 2026-12-03, raw, unrefined. Needs a `modeling` refine pass before it can be promoted.
