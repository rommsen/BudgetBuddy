---
id: ynab-sync-km6rx
title: "YNAB-Rückbau 1: Einstellungen und Client ohne YNAB. Konten und Kategorien aus YnabApi in ein BB-Interface, Token, Budget, Umschalten und „ohne YNAB“ aus Vertrag, Server und Client entfernen, Fixtures auf den Stand ohne YNAB"
status: doing
type: refactor
context: ynab-sync
created: 2026-12-19
completed:
depends_on: [design-system-001-styleguide]
blocks: [banking-import-h71zn]
tags: [ynab-rückbau, einstellungen, frontend]
related_adrs: [0119, 0112, 0106, 0056]
related_research: []
prior_art: []
---
## Why
Der Client entscheidet über `WithoutYnabSince` und gilt bis zum Laden der Einstellungen als „mit YNAB“; die Standard-Fixture der Einstellungen zeigt die Oberfläche mit YNAB (`scripts/layout-states.mjs:49`, `:743`). Erst wenn Verträge und Fixtures sauber sind, können die Rückbau-Tasks 2 bis 4 Zweige löschen, ohne Fixtures doppelt anzufassen.

## What
- `YnabApi.getCategories` (liefert die Picker aus BBs Liste, `src/Server/Api.fs:748-755`), `setDefaultAccount` und `setQuickAddAccount` (Comdirect-Importkonto, Konto für Neue Buchung und Bob) ziehen in ein BB-Interface. Setting-Schlüssel und Werte (YNAB-Konto-Id, aufgelöst über `ledger_accounts.ynab_account_id`, bleibt nach ADR 0118 Punkt 3) bleiben.
- `AppSettingsView` liefert die beiden Konten auch ohne Token (heute nur mit lesbarem Token, Kann-Zeile in ynab-sync-k9r4v).
- Weg: `YnabApi.getBudgets/getBudgetDetails/setDefaultBudget`, `saveYnabToken`, `testYnabConnection`, `leaveYnab`, `src/Server/LeaveYnab.fs`, `YnabSettings(View)`, `WithoutYnabSince`, `LeaveYnab*`, `SettingsError.YnabTokenInvalid/YnabConnectionFailed`.
- `ynab_token` und `ynab_default_budget_id` werden einmalig hinter einer Marke aus `settings` gelöscht (Secret, kein Leser). `without_ynab_since` bleibt bis Rückbau 5.
- Client: `WithoutYnab`/`YnabModeKnown` und jeder Zweig „mit YNAB“ fallen weg: Karte „YNAB Verbindung“, Umschalt-Fluss, „Jetzt spiegeln“ und Spiegel beim Öffnen (`Ledger/View.fs:974, 3146, 5238, 5372-5388`, `Ledger/State.fs:2740`), Spiegel-Untertitel, Menü und Dialog „Targets nach YNAB schreiben“, Target-Hinweise, umgeschaltete Wortwahl. Die Karte „Konten“ steht immer, ohne die Zeile „Ohne YNAB seit …“.
- Die Übersicht ruft `getEntriesNotInYnab` nicht mehr auf (`Overview/State.fs:55`).
- Styleguide-Einträge der YNAB-Varianten fallen weg.

## Acceptance criteria
- [ ] `src/Shared` enthält kein `YnabSettings`, `WithoutYnabSince`, `LeaveYnab`, `saveYnabToken`, `testYnabConnection`, `getBudgets`; `src/Server/LeaveYnab.fs` existiert nicht.
- [ ] Die Karte „Konten“ zeigt die gespeicherten Konten auch ohne `ynab_token` in der Datenbank (Server-Test über `loadAppSettingsFrom`).
- [ ] Nach dem Start sind `ynab_token` und `ynab_default_budget_id` gelöscht, ein zweiter Start ändert nichts (Test mit Marke).
- [ ] SettingsSecretsTests prüft Comdirect- und ING-Secrets, kein Secret in `AppSettingsView` (angepasst, nicht gelöscht).
- [ ] RemotingPipelineTests ruft je Interface einen Endpoint, auch das neue; RemotingEndpointNegativeTests deckt die neuen Endpoints und keine entfernten.
- [ ] Im Client kommt `WithoutYnab` nicht mehr vor. `[flow:nach-ohne-ynab]` prüft ohne Schalter-Fixture, dass Einstellungen, Kassenbuch, Budget und Abruf kein „YNAB“ zeigen (außer der Herkunft alter Ereignisse); `[flow:ohne-ynab]` und der `[fokus]`-Test zu „Jetzt spiegeln“ entfallen samt Eintrag in `FLOWS`.
- [ ] Die Standard-Fixture der Einstellungen in `scripts/layout-states.mjs` hat keine YNAB-Felder; Zustände nur für YNAB (`kassenbuch-spiegel-laeuft`, Rückfrage Umschalten) entfallen.
- [ ] Fable.Remoting-Fixtures mitgezogen (settings-secrets, layout-states, ledger-filter-bar, move-money, nach-ohne-ynab, remoting-roundtrip, `RemotingProbe.fs`).
- [ ] Prüflistenpunkt (a): Einstellungen am Handy 412 px und am PC ohne YNAB. [human-eye]
- [ ] README-Deltas für jeden BC, dessen Code die Task ändert, durch `npm run check:readme-delta`.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`; `npm run test:sweeps` grün.

## Notes
Deploy: löscht Zeilen aus `settings`, vorher `scripts/backup-db.sh backup` (nur auf Romans Auftrag).

## Grundsatz (gilt für alle fünf Rückbau-Tasks)
Der Rückbau ändert kein Verhalten außer dem Wegfall von YNAB-Wörtern und toten Knöpfen: Seit dem 14.12. gibt `YnabTarget.explain` nie ein Ziel (`src/Server/YnabTarget.fs:49`), jeder Weg mit YNAB-Ziel ist in der Produktion tot. Memo-Kürzung, Zukunftsfilter des Imports, Sortierung der Konten, Bob-Vertrag und Bob-Grenzen (ADR 0068) bleiben. Gespeicherte Ereignisse bleiben dekodier- und anwendbar (ADR 0013 Punkt 7), Tabellen und Spalten bleiben (kein Drop), Typ- und Tabellennamen mit `Ynab` werden nicht umbenannt (ADR 0119 Punkt 7). Tests, die nur den YNAB-Weg prüfen, fallen im selben Schritt; gemischte Tests verlieren ihren Teil „mit Ziel“; Pflichttests (RemotingPipelineTests, RemotingEndpointNegativeTests, NetworkCallGuardTests, SettingsSecretsTests) werden angepasst, nicht gelöscht. Die fünf Tasks laufen nacheinander (`Api.fs` und `Ledger/CommandHandlers.fs` stecken in mehreren). Quelle: Bestandsaufnahme des Orchestrators vom 2026-12-19 (Fundstellen mit Zeilen dort und unten).
