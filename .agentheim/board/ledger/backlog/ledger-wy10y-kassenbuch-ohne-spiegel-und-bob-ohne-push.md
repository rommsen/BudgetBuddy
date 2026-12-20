---
id: ledger-wy10y
title: "YNAB-Rückbau 3a: Kassenbuch ohne Spiegel, Bob ohne Push. Spiegel-Lauf, Beobachtungen, Kontenabgleich und YnabObservations entfernen, Endpoints mirrorYnabBudget und getLastMirrorRun weg, Bob antwortet mit unverändertem Vertrag"
status: backlog
type: refactor
context: ledger
created: 2026-12-20
completed:
depends_on: [banking-import-h71zn]
blocks: [ledger-cmd1j]
tags: [ynab-rückbau, kassenbuch, bob]
related_adrs: [0119, 0112, 0013, 0014, 0066, 0068, 0111, 0118]
related_research: []
prior_art: []
---
## Why
ledger-cmd1j (Kassenbuch ohne YNAB) ist mit rund 980 YNAB-Stellen in `Ledger/CommandHandlers.fs` und etwa 40 gemischten Testdateien zu groß für einen Worker-Lauf. Die Task sah die Teilung selbst vor: zuerst „Spiegel und Bob“, danach „Push, Rückschreibung, Weichen und Lesesicht“ (ledger-cmd1j). Der Spiegel läuft seit dem 14.12. nicht mehr (`YnabTarget.explain` gibt nie ein Ziel), der Client stößt ihn seit ynab-sync-km6rx nicht mehr an.

## What
Fundstellen von der Bestandsaufnahme 2026-12-19, vor ynab-sync-km6rx und banking-import-h71zn; Zeilen können verschoben sein (CH = `src/Server/Ledger/CommandHandlers.fs`, DO = `DomainOps`).
- Spiegel weg: `runMirrorWith` (CH:776), `runMirrorGuarded` (CH:1103), `liveMirrorFetchers` (CH:2086), `mirrorYnabBudgetWith` (CH:2097), `triggerMirrorInBackground` (CH:2146), die Match-Stufen (CH:490/536/614), Merge (DO:2348/2384), `DO.observe` (DO:2583), `syncAccounts` (CH:190), `compareAccountsInShadow` (CH:241), Cursor und Lauf-Status (CH:80-188), jeder `TriggerMirror`-Parameter und jeder Aufruf von `triggerMirrorInBackground` oder `arrivalTriggersMirror` (Api.fs, BotApi.fs:717, die Push-Wege in CH), `src/Server/YnabObservations.fs`, die Spiegel-Teile in `YnabClient.fs` (`getTransactionsDelta`, `mirrorEarliestDate`, Konten- und Kategorien-Abruf für den Spiegel), soweit nur der Spiegel sie nutzt.
- Kategorie-Stammdaten aus dem Spiegel (`ledger_categories` füllen am Ende des Laufs) entfallen mit dem Lauf; die Tabelle und ihre Leser bleiben.
- Endpoints weg: `mirrorYnabBudget`, `getLastMirrorRun`.
- Bob: `pushed_to_ynab` konstant `false`, `push_error` `null`; `botPushOn`, `getYnabPushState` und das Lesen des Ziels fallen weg. ADR 0066 und 0068 unverändert. Eine Bob-Buchung entsteht wie heute ohne Ziel (`CashExpenseAdded`, ohne Push, ohne Spiegel-Auslöser).
- Bleibt: die Ereignisse des Spiegels als „nur Lesen“ (`EntryObservedInYnab` und Verwandte, Decoder, Upcaster, `apply`; Liste in ADR 0119 und in der ledger-README), Upcaster `YnabAccountResolution` (Events:34, Persistence.fs:127-142), Spalte `ynab_account_id` samt eindeutigem Index, `LedgerAccountLink.YnabMirrored`, `ynab_position` als eingefrorener Sortierschlüssel von `getBudgetAccounts`, Tabellen `ledger_mirror_*` (kein Drop).
- Nicht in dieser Task (bleibt für ledger-cmd1j): Push, „Erneut senden“, Feld-Pushes und Rückschreibung, Split-Push, Übertrag mit Ziel, YNAB-Zweige in Löschen, Verwerfen und Wiederherstellen, Lesesicht (`AwaitsYnab`, `getEntriesNotInYnab`, `LedgerEntryView`-Felder), die `retry…`-Endpoints, `WithoutYnabFixture`.

## Acceptance criteria
- [ ] `src/Server/YnabObservations.fs` existiert nicht; `src/Server/Ledger/**`, `Api.fs` und `BotApi.fs` rufen keinen Spiegel-Lauf mehr auf (kein `runMirror…`, `mirrorYnabBudget…`, `triggerMirrorInBackground`, `TriggerMirror`).
- [ ] Replay-Test: ein Log mit jedem Spiegel-Ereignistyp der Liste „nur Lesen“ (alle Schema-Versionen) ergibt denselben Zustand wie vorher.
- [ ] Reihenfolge der Konten in `getBudgetAccounts` unverändert (Regressionstest).
- [ ] Bob-Commit antwortet mit `pushed_to_ynab: false` und `push_error: null`; Grenzen aus ADR 0068 unverändert (BotApiTests, Pflicht 13).
- [ ] RemotingEndpointNegativeTests und RemotingPipelineTests ohne `mirrorYnabBudget` und `getLastMirrorRun`; StructureGuardTests ohne die Wächter für das Spiegel-Ziel und `botPushOn`.
- [ ] Fixtures mitgezogen (gemockte Spiegel-Endpoints, darunter ledger-background-refresh und remoting-roundtrip, tote Mocks von `getLastMirrorRun`/`mirrorYnabBudget` in `scripts/*.test.mjs`, Kann-Zeile ledger-k4n2s vom 2026-12-19). Die `[scroll]`-Tests „nach dem Spiegel-Lauf“ bekommen einen anderen Auslöser oder entfallen mit Grund im Outcome.
- [ ] ledger-README und ynab-sync-README: Spiegel-Lauf, Beobachtung, Kontenabgleich und Lauf-Status entfallen bzw. stehen als historisch; die Spiegel-Ereignisse stehen als historisch (Deltas und Handänderungen durch `npm run check:readme-delta`).
- [ ] Abschluss-Suche über die READMEs aller BCs, nicht nur die berührten Bullets: kein Satz beschreibt eine mit dieser Task entfallene Fähigkeit als heutigen Zustand. Mindestens gesucht: Spiegel, Spiegel-Lauf, „Jetzt spiegeln“, gespiegelt, Beobachtung, `YnabObservation`, `server_knowledge`, Schattenvergleich, `TriggerMirror`, `pushed_to_ynab`, `botPushOn`. Jeder Treffer steht im OUTCOME mit „historisch“, „Server-Code ohne Aufrufer bis ledger-cmd1j“ oder „nachgezogen“. Auch `## Key events`, `## Key commands` und `## Ereignisse` jedes BC durchgehen (banking-import-h71zn: Geschwister-Einträge blieben stehen).
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
Aus ledger-cmd1j geteilt am 2026-12-20 (Grenze laut deren Notes). Danach ledger-cmd1j mit dem Rest.

## Grundsatz (gilt für alle Rückbau-Tasks)
Der Rückbau ändert kein Verhalten außer dem Wegfall von YNAB-Wörtern und toten Knöpfen: Seit dem 14.12. gibt `YnabTarget.explain` nie ein Ziel (`src/Server/YnabTarget.fs`), jeder Weg mit YNAB-Ziel ist in der Produktion tot. Memo-Kürzung, Zukunftsfilter des Imports, Sortierung der Konten, Bob-Vertrag und Bob-Grenzen (ADR 0068) bleiben. Gespeicherte Ereignisse bleiben dekodier- und anwendbar (ADR 0013 Punkt 7), Tabellen und Spalten bleiben (kein Drop), Typ- und Tabellennamen mit `Ynab` werden nicht umbenannt (ADR 0119 Punkt 7). Tests, die nur den YNAB-Weg prüfen, fallen im selben Schritt; gemischte Tests verlieren ihren Teil „mit Ziel“; Pflichttests (RemotingPipelineTests, RemotingEndpointNegativeTests, NetworkCallGuardTests, SettingsSecretsTests) werden angepasst, nicht gelöscht.
