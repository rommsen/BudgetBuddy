---
id: banking-import-bf3v9
title: "Laufende Aufrufe nicht gebunden: Sheet „Abrufen“ hängt, Karte Comdirect startet eine zweite Push-TAN"
status: backlog
type: bug
context: banking-import
created: 2026-12-03
completed:
depends_on: []
blocks: [banking-import-kqj13]
tags: [bestandsreview, settings, fetch-sheet]
related_adrs: [0071]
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

Sheet „Abrufen“ (`src/Client/Components/Fetch/State.fs`):

- [ ] Liest der Auftrag „Abrufen“ eine laufende Sitzung (Status `Running`, etwa vom zweiten Gerät oder nach Neuladen), bleibt das Sheet bei „Rufe ab…“ und liest im selben Takt nach wie das Nachlesen nach einem verlorenen Start (`FetchRecovering`). Wird die Sitzung `AwaitingTan`, `Completed` oder `Failed`, zeigt das Sheet TAN, Ergebnis oder Fehler wie bei einem eigenen Start. Endet das Nachlesen nach derselben Höchstzahl ohne Ende der Sitzung, steht ein Satz da, dass der Abruf noch läuft (gelb, kein Fehler); Wortlaut nach Styleguide §8, im Outcome genannt.
- [ ] Regressionstest im Client-`update` unter .NET, vor dem Fix rot (kaputt: laufende Sitzung beim Öffnen, heute `FetchIdle` mit ewigem „Rufe ab…“). Intakt-Szenarien bleiben grün: ohne Sitzung oder mit beendeter Sitzung startet „Abrufen“; eine Sitzung mit `AwaitingTan` zeigt die TAN.

Karte Comdirect (`src/Client/Components/Settings/`):

- [ ] „Verbindung testen“ ist gesperrt, solange `ComdirectConnectionValid = Loading` ist oder eine TAN offen ist (`ComdirectAuthPending`). `TestComdirectConnection` wird in beiden Fällen im `update` abgewiesen, es geht kein zweiter Aufruf raus.
- [ ] „TAN bestätigt“ ist gesperrt, solange `confirmComdirectTan` läuft; ein zweites `ConfirmComdirectTan` wird im `update` abgewiesen.
- [ ] Geht die Antwort von `confirmComdirectTan` verloren (Transportfehler), meldet die Karte einen eigenen Satz zum Verbindungsabbruch, der sagt, dass die TAN gelungen sein kann, und liest den Stand der Bankverbindung neu. Nicht mehr „Comdirect-Zugangsdaten ungültig“.
- [ ] „Zugangsdaten speichern“ (Comdirect) führt einen Laufzustand als `RemoteData`, der Knopf ist währenddessen gesperrt, ein zweites `SaveComdirectCredentials` wird abgewiesen.
- [ ] `ComdirectCredentialsSaved (Ok …)` übernimmt die Konto-Id aus den gesendeten `ComdirectSettings`, die in der Nachricht stehen, nicht aus dem Eingabefeld beim Eintreffen.

Karte Sync-Einstellungen:

- [ ] `SyncSettingsSaved (Ok …)` übernimmt `DaysToFetch` aus dem gesendeten Wert in der Nachricht. „Einstellungen speichern“ ist gesperrt, solange das Speichern der Tage läuft.
- [ ] `AutoFetchSaving: bool` ist durch einen Laufzustand ersetzt (`RemoteData` oder eigener Typ), den das Speichern von „Automatisch abrufen“ und das Speichern der Tage gemeinsam nutzen. Die heutige gegenseitige Sperre (`syncSaveLocked`) bleibt erhalten.

Meldungen:

- [ ] Ein Transportfehler beim Speichern der Comdirect- und Sync-Einstellungen (State.fs:442, :129, :90) erscheint mit einem eigenen Satz für „Antwort fehlt“, nicht als „Datenbankfehler beim Speichern“.

Tests:

- [ ] Die Sperren der Karte Comdirect sind als Aufzählung aller Reihenfolgen durch das echte `update` getestet (Doktrin Punkt 20, Vorbild `moveWays` in `src/Tests/MoveMoneyClientTests.fs`): Test, TAN, Speichern, Antworten in jeder Reihenfolge, Orakel unabhängig vom Code. Höchstens ein Aufruf je Aktion läuft gleichzeitig.
- [ ] Die Sperrlogik der Knöpfe steht in reinen Funktionen, die View ruft sie nur auf (Doktrin Punkt 1).
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes

Refinement 2026-12-03: Alle neun Befunde am Code auf `main` nachgelesen, sie gelten.

- Die gesperrten Knöpfe zeigen den Laufzustand wie die Karte ING (Spinner im Knopf über `Button.view` mit `IsLoading`, sofern vorhanden, sonst `IsDisabled`). Wie die Knöpfe danach angeordnet sind, regelt banking-import-kqj13 (Bankeinstellungen nach DS-Muster); diese Task ändert nur Sperren und Zustände.
- Bei offener TAN bleibt die Karte bedienbar über „TAN bestätigt“: scheitert die Bestätigung, ist die TAN geschlossen und „Verbindung testen“ wieder frei. Nach Neuladen kennt der Client die offene TAN nicht, dann ist der Test frei wie heute.
- Neue Pflichtfelder in Nachrichten betreffen nur den Client. Ändert sich ein Record in `src/Shared/`, Fixtures in `scripts/*.test.mjs` im selben Schritt nachziehen (CLAUDE.md Laufzeitfallen).
- README banking-import: **Invariante verlorene Antwort** um den Fall der Karte Comdirect ergänzen, falls dort nur das Sheet steht.
