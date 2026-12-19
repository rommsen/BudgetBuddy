---
id: banking-import-h71zn
title: "YNAB-Rückbau 2: Import ohne YNAB-Code. ImportId, Memo mit Referenz, Payee und Zukunftsfilter aus YnabClient in ein BB-Modul, Push, ImportingToYnab und NotInYnab aus dem Abruf entfernen, tote YNAB-Duplikatprüfung löschen"
status: backlog
type: refactor
context: banking-import
created: 2026-12-19
completed:
depends_on: [ynab-sync-km6rx]
blocks: [ledger-cmd1j]
tags: [ynab-rückbau, import]
related_adrs: [0119, 0112, 0106]
related_research: []
prior_art: []
---
## Why
Der Import baut auch ohne YNAB über YNAB-Code: `Ynab.prepareTransactions` (`src/Server/BankImport.fs:393`), `buildTransactionRequest` und `buildMemoWithReference` (`BankImport.fs:66`, `comdirectScheme`). Sie liefern ImportId, Memo mit `, Ref:`, Payee, Memo-Kürzung und den Filter auf Umsätze in der Zukunft; die Duplikatprüfung findet Comdirect über `Ref:` im Memo (`DuplicateDetection.fs:16`). Solange das so ist, kann `YnabClient.fs` nicht fallen.

## What
- Ein BB-Modul (etwa `ImportPreparation`) übernimmt `prepareTransactions`, `buildTransactionRequest`, `buildMemoWithReference`, `resolvePayeeName` und den Zukunftsfilter mit unverändertem Ergebnis. `ImportCandidate.Prepared` (`Ledger/CommandHandlers.fs:1656`, heute `Ynab.PreparedTransaction`) bekommt einen BB-Typ.
- `pushBankImports` verliert den Push und `resolved.Push`; `TriggerMirror` fällt weg (`BankImport.fs:395-401`), ebenso `sendPrepared` und `resolveTransferPayees`.
- `SyncSessionState.ImportingToYnab` und der Zähler `NotInYnab` verschwinden aus `src/Shared`; die Spalte `not_in_ynab_count` bleibt in der Datenbank.
- `detectDuplicate` und die `matchesBy…`-Funktionen (`DuplicateDetection.fs:48-124`, nur noch von Tests benutzt) werden gelöscht.
- Die ING-Validierung verliert den Parameter `withoutYnab` (`Validation.fs:99-108`).

## Acceptance criteria
- [ ] Für dieselben Comdirect- und ING-Umsätze entstehen ImportId, Memo (mit `, Ref:` und Kürzung), Payee und Zukunftsfilter wie vorher (Regressionstest auf das neue Modul mit den Fällen der bisherigen YnabClient-Tests).
- [ ] Die Duplikatprüfung findet Comdirect weiter über die Referenz im Memo (bestehende Tests grün).
- [ ] `BankImport.fs`, `Ing/*` und `DuplicateDetection.fs` referenzieren `YnabClient`/`Ynab.` nicht mehr.
- [ ] Alte `sync_sessions` mit dem Zustand `ImportingToYnab` und alte `review_steps` bleiben lesbar (Test mit Altzeile).
- [ ] Fixtures mit `NotInYnab` mitgezogen (`scripts/layout-states.mjs:466, 880, 893`, Abruf-Fixtures).
- [ ] banking-import-README ohne Push nach YNAB, ohne `NotInYnab` und `ImportingToYnab`; README-Deltas für jeden betroffenen BC durch `npm run check:readme-delta`.
- [ ] Abschluss-Suche über die READMEs aller BCs, nicht nur die berührten Bullets: kein Satz beschreibt eine mit dieser Task entfallene Fähigkeit als heutigen Zustand. Mindestens gesucht: Push, `NotInYnab`, `ImportingToYnab`, „noch nicht in YNAB“, „nach YNAB“, „Erneut senden“, `YnabTarget`. Jeder Treffer steht im OUTCOME mit „historisch“, „Server-Code ohne Aufrufer bis <task-id>“ oder „nachgezogen“. (Prüfung 7 sieht nur seltene Begriffe ersetzter Bullets; ynab-sync-km6rx brauchte drei Iterationen.)
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Grundsatz (gilt für alle fünf Rückbau-Tasks)
Der Rückbau ändert kein Verhalten außer dem Wegfall von YNAB-Wörtern und toten Knöpfen: Seit dem 14.12. gibt `YnabTarget.explain` nie ein Ziel (`src/Server/YnabTarget.fs:49`), jeder Weg mit YNAB-Ziel ist in der Produktion tot. Memo-Kürzung, Zukunftsfilter des Imports, Sortierung der Konten, Bob-Vertrag und Bob-Grenzen (ADR 0068) bleiben. Gespeicherte Ereignisse bleiben dekodier- und anwendbar (ADR 0013 Punkt 7), Tabellen und Spalten bleiben (kein Drop), Typ- und Tabellennamen mit `Ynab` werden nicht umbenannt (ADR 0119 Punkt 7). Tests, die nur den YNAB-Weg prüfen, fallen im selben Schritt; gemischte Tests verlieren ihren Teil „mit Ziel“; Pflichttests (RemotingPipelineTests, RemotingEndpointNegativeTests, NetworkCallGuardTests, SettingsSecretsTests) werden angepasst, nicht gelöscht. Die fünf Tasks laufen nacheinander (`Api.fs` und `Ledger/CommandHandlers.fs` stecken in mehreren). Quelle: Bestandsaufnahme des Orchestrators vom 2026-12-19 (Fundstellen mit Zeilen dort und unten).
