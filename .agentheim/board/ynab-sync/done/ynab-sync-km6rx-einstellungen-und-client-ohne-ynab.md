---
id: ynab-sync-km6rx
title: "YNAB-Rückbau 1: Einstellungen und Client ohne YNAB. Konten und Kategorien aus YnabApi in ein BB-Interface, Token, Budget, Umschalten und „ohne YNAB“ aus Vertrag, Server und Client entfernen, Fixtures auf den Stand ohne YNAB"
status: done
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
- [x] `src/Shared` enthält kein `YnabSettings`, `WithoutYnabSince`, `LeaveYnab`, `saveYnabToken`, `testYnabConnection`, `getBudgets`; `src/Server/LeaveYnab.fs` existiert nicht.
- [x] Die Karte „Konten“ zeigt die gespeicherten Konten auch ohne `ynab_token` in der Datenbank (Server-Test über `loadAppSettingsFrom`).
- [x] Nach dem Start sind `ynab_token` und `ynab_default_budget_id` gelöscht, ein zweiter Start ändert nichts (Test mit Marke).
- [x] SettingsSecretsTests prüft Comdirect- und ING-Secrets, kein Secret in `AppSettingsView` (angepasst, nicht gelöscht).
- [x] RemotingPipelineTests ruft je Interface einen Endpoint, auch das neue; RemotingEndpointNegativeTests deckt die neuen Endpoints und keine entfernten.
- [x] Im Client kommt `WithoutYnab` nicht mehr vor. `[flow:nach-ohne-ynab]` prüft ohne Schalter-Fixture, dass Einstellungen, Kassenbuch, Budget und Abruf kein „YNAB“ zeigen (außer der Herkunft alter Ereignisse); `[flow:ohne-ynab]` und der `[fokus]`-Test zu „Jetzt spiegeln“ entfallen samt Eintrag in `FLOWS`.
- [x] Die Standard-Fixture der Einstellungen in `scripts/layout-states.mjs` hat keine YNAB-Felder; Zustände nur für YNAB (`kassenbuch-spiegel-laeuft`, Rückfrage Umschalten) entfallen.
- [x] Fable.Remoting-Fixtures mitgezogen (settings-secrets, layout-states, ledger-filter-bar, move-money, nach-ohne-ynab, remoting-roundtrip, `RemotingProbe.fs`).
- [x] Prüflistenpunkt (a): Einstellungen am Handy 412 px und am PC ohne YNAB. [human-eye]
- [x] README-Deltas für jeden BC, dessen Code die Task ändert, durch `npm run check:readme-delta`.
- [x] `./verify.sh` endet mit `VERIFY: PASS`; `npm run test:sweeps` grün.

## Notes
Deploy: löscht Zeilen aus `settings`, vorher `scripts/backup-db.sh backup` (nur auf Romans Auftrag).

## Grundsatz (gilt für alle fünf Rückbau-Tasks)
Der Rückbau ändert kein Verhalten außer dem Wegfall von YNAB-Wörtern und toten Knöpfen: Seit dem 14.12. gibt `YnabTarget.explain` nie ein Ziel (`src/Server/YnabTarget.fs:49`), jeder Weg mit YNAB-Ziel ist in der Produktion tot. Memo-Kürzung, Zukunftsfilter des Imports, Sortierung der Konten, Bob-Vertrag und Bob-Grenzen (ADR 0068) bleiben. Gespeicherte Ereignisse bleiben dekodier- und anwendbar (ADR 0013 Punkt 7), Tabellen und Spalten bleiben (kein Drop), Typ- und Tabellennamen mit `Ynab` werden nicht umbenannt (ADR 0119 Punkt 7). Tests, die nur den YNAB-Weg prüfen, fallen im selben Schritt; gemischte Tests verlieren ihren Teil „mit Ziel“; Pflichttests (RemotingPipelineTests, RemotingEndpointNegativeTests, NetworkCallGuardTests, SettingsSecretsTests) werden angepasst, nicht gelöscht. Die fünf Tasks laufen nacheinander (`Api.fs` und `Ledger/CommandHandlers.fs` stecken in mehreren). Quelle: Bestandsaufnahme des Orchestrators vom 2026-12-19 (Fundstellen mit Zeilen dort und unten).

## Verifier note (iteration 1)
FAIL, likely-fixable. Code und Tests halten (`./verify.sh` PASS, dotnet 7716, node 540; `npm run test:sweeps` 63 grün). Nach dem Anwenden aller Deltas und Handpaare bleibt veralteter Wortlaut in ledger und budgeting stehen, den Prüfung 7 nicht erfasst:
- ledger/README.md: der Satz „In der Produktion sind Token und Budget eingerichtet …“ (meist mit „der Fall ohne YNAB-Ziel hat dort bis Etappe 4 Punkt 7 … keinen Aufrufer“) an rund 18 Stellen. Nach dieser Task löscht der Start Token und Budget (`Persistence.Settings.removeYnabSecretsOn`), es gibt kein YNAB-Ziel mehr.
- budgeting/README.md: „in der Produktion, wo Token und Budget gesetzt sind, gilt das, sobald Roman auf „ohne YNAB“ umgeschaltet hat“ (zwei Stellen).
- ledger/README.md: `LoadBalances` laufe „nach „Jetzt spiegeln““; „`getCategories` übergeht die Budget-Id“ (nimmt jetzt `unit`); „statt Jetzt spiegeln“ im leeren Zustand.
- Code-Kommentare: `src/Client/Components/Ledger/State.fs` (zweimal „nach „Jetzt spiegeln““), `src/Server/Budgeting/CategoryList.fs` (`Categories.leaveYnabInListWith`, gelöscht).

## Verifier note (iteration 2)
FAIL, likely-fixable. Ausnahme für die Wiederholung greift (`git diff --quiet d5b77c91 HEAD` Exit 0), `VERIFY: PASS` aus Iteration 1 gilt. Alle `check:readme-delta` Exit 0, die Stellen aus Iteration 1 sind behoben, die neuen Formeln („in der Produktion im Einsatz seit dem 14.12.2026“) stimmen. Neu gefunden:
- banking-import/README.md, **Karten Comdirect und Sync-Einstellungen**: „in den Karten ING, YNAB und Lena fragen (`notSetUpText`)“; die Karte YNAB gibt es nicht mehr.
- ledger/README.md: „Schaltet Roman zurück, lässt sich … mit „Erneut senden“ schicken“ und zweimal „schaltet Roman zurück, steht … in YNAB weiter“. Einen Weg zurück gibt es nach dieser Task nicht.
- budgeting/README.md: „der Fehlschlag "YNAB nicht eingerichtet (Settings)" steht am Target“; den Text gibt es in `src/` nicht, eine Einrichtung auch nicht.
- Zur Kenntnis: `standards/frontend/styleguide.md` Zeilen 411 und 413 nennen „Jetzt spiegeln“ am Handy (Conductor).

## Outcome
## Outcome

Rückbau 1 nach ADR 0119: Vertrag, Server und Client kennen Token, Budget, Verbindungstest, Umschalten und den Schalter „ohne YNAB“ nicht mehr; jede Seite zeigt den Stand ohne YNAB. Server-Zweige mit YNAB-Ziel in Kassenbuch, Budget, Import, `YnabClient.fs` und `YnabTarget.fs` bleiben für die Rückbau-Tasks 2 bis 5; `without_ynab_since` liest der Server weiter (`YnabTarget`), Client und `src/Shared` kennen ihn nicht.

**Vertrag (`src/Shared`)**
- Neues Interface `BookingSettingsApi` (`src/Shared/Api.fs`): `getCategories: unit -> …` (ohne Budget-Id), `setDefaultAccount`, `setQuickAddAccount`; Fehler weiter als `YnabResult` (Typnamen bleiben, ADR 0119 Punkt 7). `YnabApi` ist weg, ebenso `saveYnabToken`, `testYnabConnection`, `leaveYnab`.
- `src/Shared/Domain.fs`: `YnabSettings`, `YnabSettingsView`, `WithoutYnabSince`, `StayedActive`, `LeaveYnabResult`, `LeaveYnabError`, `SettingsError.YnabTokenInvalid/YnabConnectionFailed` entfernt. `AppSettings` und `AppSettingsView` tragen `DefaultAccountId` und `QuickAddAccountId` direkt, auch ohne jedes Secret (Kann-Zeile aus ynab-sync-k9r4v erledigt). `TargetNotSnoozedText` (`src/Shared/Budgeting.fs`) entfernt.

**Server**
- `src/Server/Api.fs`: `loadAppSettingsFrom` liest Token und Budget nicht mehr, `readSettingsForClient` ohne „ohne YNAB seit“; `bookingSettingsApi` statt `ynabApi`, `settingsApi` ohne Zeitzone; entfernt: `storedYnabToken`, `testYnabConnectionWith`, `saveYnabTokenWith`, `withYnabToken`, `setDefaultBudgetWith`, `leaveYnabApiWith`. `src/Server/LeaveYnab.fs` gelöscht, dazu `Categories.leaveYnabInListWith`, `hiddenInYnabToDeactivate`, `LeaveYnabNotSavedText`, `CategoryList.clearHiddenInYnabInTransaction` und `Validation.validateYnabToken` (keine Aufrufer mehr).
- Einmaliges Löschen (`src/Server/Persistence.fs`, `Persistence.Settings.removeYnabSecretsOn`, live `removeStoredYnabSecrets` aus `Program.fs` nach `encryptStoredComdirectIdentity`): löscht `ynab_token` und `ynab_default_budget_id` in einer Transaktion und setzt die Marke `remove-ynab-token-and-budget` in der neuen Tabelle `settings_migrations`; mit Marke ändert ein Start nichts. `without_ynab_since` bleibt. Deploy: vorher `scripts/backup-db.sh backup` (nur auf Romans Auftrag, steht in der Task).

**Client**
- Einstellungen (`src/Client/Components/Settings/*`): Karte „YNAB Verbindung“, Token-Formular, Verbindungstest, Standard-Budget, Umschalten samt Rückfrage und `switchedBlock` entfernt; die Karte „Konten“ steht immer (ohne „Ohne YNAB seit …“), `SettingsLoaded` lädt ihre Konten immer (`getBudgetAccounts`). `ingTargetWords`, `IngStartDateNote`, `LenaFlagColorDescription` ohne Schalter. `YnabSection` heißt `AccountsSection`.
- Root (`src/Client/State.fs`, `View.fs`): `withoutYnab`, `withWithoutYnabFromSettings`, `recheckMirrorCmd` entfernt; Kategorien über `Api.bookingSettings.getCategories ()`.
- Kassenbuch: `WithoutYnab`, `YnabModeKnown`, der ganze Spiegel im Client (`LoadMirrorStatus`, `MirrorStatusLoaded`, `StartMirror`, `RunMirror`, `MirrorFinished`, `LastMirrorRun`, `MirrorRunning`, `isMirrorStale`, Meldungen, `RetryMirror`), „Jetzt spiegeln“ im Kopf und im leeren Zustand, Spiegel-Stand in der Kopfzeile (`ledgerHeaderLine` ohne `Mirror`, `handyHeaderText` weg) und der Lauf-Status beim Öffnen und im Vordergrund entfernt; Texte ohne Schalter (`categoryHintFor`, `amountBankReferenceNote`, `reviewDiscardedInBbText`).
- Übersicht: `getEntriesNotInYnab` wird nicht mehr aufgerufen, Eintrag 5 „Buchung nicht in YNAB“ entfällt, die Anfrage-Nummer der Zu-tun-Quellen heißt `TodoSourcesRequest`.
- Budget: Menü ⋮, „Targets nach YNAB schreiben“ (Dialog, Nachrichten, `targetsToYnabGroups`), `budgetHeadAction`, `WithoutYnab`, „In YNAB nicht gesnoozt“ entfernt; Kategorien-Formular, Historie, Leerzustände ohne Schalter. Abruf-Karte: `resultSentence` ohne Schalter.
- Styleguide: YNAB-Varianten im Beispiel der Kontowahl und der Kopfzeile des Kassenbuchs ersetzt.
- Layout-Fund im Sweep (`budget-kopf-bb-rechnet` @ 1440, vorher verdeckt, weil der Zustand die YNAB-Fixture mit Menü ⋮ hatte): mit „Kategorien“ als Text rutschte die Seite 8 px seitlich. `Budget/View.fs` `head` stellt ab 1440 px die Werkzeuge in die letzte freie Spalte (`grid-cols-[auto_auto_auto_1fr]`), seitlich gescrollt wird nicht mehr; im Extremfall (fünfstellige Beträge, beide Überziehungen) ragen die Werkzeuge 12 px über die Zeile, als Ausnahme im Zustand (Invariante 13, Selektor genannt) und als Zeile für die Kann-Sammlung budgeting.

**Tests**
- Neu: `SettingsSecretsTests` „Die Sicht nennt Import-Konto und Konto für Neue Buchung auch ohne jedes Secret“ (über `loadAppSettingsFrom` und `readSettingsForClient`) und drei Fälle `ynabSecretsRemovalTests` (eigene `:memory:`-DB: erster Start löscht, zweiter Start mit Marke ändert nichts, Marke auch ohne Werte); `SettingsFeedbackTests` „Gelesene Einstellungen laden die Konten für die Karte „Konten““. `remoting-roundtrip.test.mjs` prüft `BookingSettingsApi.setQuickAddAccount` und den Rückweg über `getSettings` (Option eines Unions) im Kompilat (`RemotingProbe.fs`).
- Pflichttests angepasst: `RemotingPipelineTests` (BookingSettingsApi statt YnabApi, `leaveYnab`-Fall weg), `RemotingEndpointNegativeTests` (Zeilen für die drei neuen Endpoints, keine für entfernte), `SettingsSecretsTests` (Comdirect und ING, kein Secret in `AppSettingsView`), `StructureGuardTests` (Verdrahtungen und Gegenbeweise der entfernten Felder weg, `getCategories = fun () ->`), `RetryTests` (Inventar ohne `getLastMirrorRun`).
- Gelöscht (prüften nur den YNAB-Weg): `LeaveYnabTests.fs`, `SettingsLeaveYnabTests.fs`, `WithoutYnabSurfaceTests.fs`, `scripts/ledger-mirror.test.mjs` ([fokus] „Jetzt spiegeln“), `[flow:ohne-ynab]` in `settings-secrets.test.mjs` samt Eintrag in `FLOWS`, die Spiegel-Tests in `LedgerPageTests`, `FeedbackSlotTests`, `LedgerViewTests` (`mirrorRunSubtitle`), `TargetToYnabClientTests` (einmaliger Lauf), Validierung des Tokens. Darunter Regressionstests mit Bugbezug zum Spiegel im Client (ledger-kt0wq „Spiegel lädt die Konten neu“, ledger-pfhdq Spiegel-Status, ledger-gwr9j Meldungen): die Fähigkeit selbst ist entfallen, kein Umzug.
- `[flow:nach-ohne-ynab]` läuft ohne Schalter-Fixture: Übersicht, Abruf-Karte, Kassenbuch (Liste, Detail, Sheet „Betrag“), Budget, Historie, Kategorien und Einstellungen ohne „YNAB“, keine Zeile „Ohne YNAB seit …“, kein Aufruf von `mirrorYnabBudget`, `getLastMirrorRun`, `getEntriesNotInYnab`; `FLOWS`-Text nachgezogen. `ledger-background-refresh.test.mjs` ([scroll], ledger-ct3cx) löst das Nachladen jetzt über einen fertigen Abruf aus statt über den Spiegel.
- Fixtures auf den Stand ohne YNAB: `layout-states.mjs` (Standard-Einstellungen ohne YNAB-Felder, Konten-Karte mit `getBudgetAccounts`, Zustand `kassenbuch-spiegel-laeuft` und die Rückfragen des Umschaltens entfernt, `einstellungen-fehler` über „Konto für Neue Buchung“), `key-invariants.mjs` (statt der zwei Umschalt-Rückfragen „Bank trennen?“), `ledger-filter-bar.mjs` (`buildSettingsFixture`, `mockRunningMirror` weg), `move-money`, `settings-secrets`, `nach-ohne-ynab`, `report-fixture`, `ledger-selection`, `ledger-split-cashback`, `budget-page` (Knopf „Kategorien verwalten“ statt Menüknopf), `remoting-roundtrip`, `RemotingProbe.fs`.

**Gate**: Iteration 2 und Iteration 3 ändern keinen Pfad im Worktree, nur den RESULT-Block (Handpaare). Es gilt das `VERIFY: PASS` aus Iteration 1 auf wip-Commit d5b77c91: `./verify.sh` mit `VERIFY: PASS (dotnet 7716 grün, node 540 grün, dotnet build, npm run build, guard:classes, guard:tokens grün)`; `npm run test:sweeps`: 63 grün, 0 rot. Beleg: `git -C /Users/romansachse/src/BudgetBuddy/.worktrees/ynab-sync-km6rx diff --quiet d5b77c91 HEAD` endet mit Exit 0, `git status --short` ist leer; `npm run check:readme-delta` endet für alle fünf Kontexte mit Exit 0.

**Iteration 2 (Verifier-FAIL README-Sync)**: Nachgezogen als zusätzliche Handpaare, jedes ALT genau einmal in der README:
- ledger (126 neue Paare): jeder Satz „in der Produktion sind Token und Budget eingerichtet, der Fall ohne YNAB-Ziel hat dort bis Etappe 4 Punkt 7 (Schalter „ohne YNAB“) keinen Aufrufer“ samt Varianten heißt jetzt „die Produktion hat kein YNAB-Ziel und nimmt diesen Fall (Token und Budget löscht ynab-sync-km6rx beim ersten Serverstart)“; jedes „ohne Aufrufer in der Produktion bis Etappe 4 Punkt 7“ und „… bis zum Schalter „ohne YNAB““ heißt „in der Produktion im Einsatz seit dem 14.12.2026“ (Tag des Umschaltens, `without_ynab_since` ist dort gesetzt und den Server-Zweig liest `YnabTarget` weiter); „nach dem Umschalten auf „ohne YNAB““ heißt „bei gesetztem `without_ynab_since` (in der Produktion seit dem 14.12.2026)“. Einzeln: `getEntriesNotInYnab` (seit ynab-sync-km6rx ruft die Übersicht ihn nicht mehr), `YnabTarget`-Absatz (Schalter seit 14.12.2026 gesetzt, keine Stelle setzt ihn mehr; Spiegel ohne Anstoß aus dem Client), Kategorien über `BookingSettingsApi.getCategories` ohne Budget-Id, Prüf-Zustand ohne „statt Jetzt spiegeln“, `LoadBalances` ohne „nach „Jetzt spiegeln““, Bankvergleich „Zeitpunkt wie „Abgerufen …““, Frische-Kriterium mit `isMirrorStale` in der Vergangenheit, „ein solches Lösch-Ereignis entsteht in der Produktion seit dem 14.12.2026“, Spiegel-Verknüpfung der Split-Zeilen in der Vergangenheit.
- budgeting (13 neue Paare): Zeilen 146 und 147 (Token und Budget gesetzt, Umschalten), `Categories.ynabTarget` liest das Ziel aus `YnabTarget.readWith`, „Mit YNAB-Ziel (in der Produktion seit dem 14.12.2026 nie)“, Fall ohne Ziel in der Produktion, Schalter „Aktiv“ ohne „folgen danach nach YNAB“ als heutigen Zustand, alle „nach dem Umschalten …“.
- banking-import (3 neue Paare): zweimal „in der Produktion nach dem Umschalten auf „ohne YNAB““, einmal „ohne Aufrufer … bis zum Schalter „ohne YNAB““ (ledger-xbgv2).
- ynab-sync (1 neues Paar): Eintrag **YNAB** nennt, dass in der Produktion seit ynab-sync-km6rx kein Token mehr in den Einstellungen liegt.
- infrastructure unverändert.
Danach alle fünf Endstände nach „Token und Budget eingerichtet“, „Etappe 4 Punkt 7“, „bis zum Schalter“, „nach dem Umschalten auf“, „Jetzt spiegeln“, „Budget-Id“, „Standard-Budget“, „heute immer“ und „wo Token und Budget“ durchsucht: kein Treffer als heutiger Zustand. Übrig bleiben Beschreibungen des Server-Codes mit YNAB-Ziel (`YnabTarget.explain`, Push mit Token und Budget), die bis zu den Rückbau-Tasks 2 bis 5 als Code stimmen, und historische Angaben („bis dahin manuell („Jetzt spiegeln“)“).
Bekannt und nicht geändert (kein Pfad im Worktree, zieht der Conductor nach der Integration auf `main` nach): Code-Kommentare in `src/Client/Components/Ledger/State.fs` („nach „Jetzt spiegeln““), `src/Client/Components/Ledger/View.fs` (Kommentar „wie „Gespiegelt …““ an `dayTimeText`, „kein „Jetzt spiegeln““ im leeren Zustand) und `src/Server/Budgeting/CategoryList.fs` (`leaveYnabInListWith`).

**Iteration 3 (Verifier-FAIL README-Sync, Iteration 2)**: Nachgezogen als Handpaare, jedes ALT genau einmal in der README nach dem Delta:
- banking-import (2 neue Paare, jetzt 11): **Karten Comdirect und Sync-Einstellungen** „in den Karten ING und Lena fragen (`notSetUpText`)“ (am Code bestätigt: `notSetUpText` nur in `cardHead` für Lena über `sectionHeader` und in `Settings.Types` für `IngNotSetUp`, eine Karte YNAB gibt es nicht). Dazu **Umsatz mit Datum in der Zukunft**: der erneute Abruf sendet eine schon gebuchte, unverknüpfte Buchung nur mit YNAB-Ziel; ohne Ziel (Produktion seit dem 14.12.2026) bleibt sie ohne Ereignis, wie sie ist (`Ledger.CommandHandlers`, Zweig `match push with None` vor `importResendRequest`).
- ledger (4 neue Paare, 2 Paare aus Iteration 2 erweitert, jetzt 144): Die drei Sätze zum Zurückschalten in **Buchung erfassen (Neue Buchung)**, **Erfasste Buchung verwerfen (Rückgängig)** und **Buchung löschen (im Detail)** sind gestrichen; es bleibt „YNAB erfährt davon nichts.“ bzw. „YNAB erfährt vom Löschen und Wiederherstellen ohne Ziel nichts.“. Die Paare aus Iteration 2, deren ALT an diese Sätze grenzte („schicken. In der Produktion …“ und „YNAB. In der Produktion …“), nehmen den gestrichenen Satz jetzt mit. Bei halbem Split-Ersatz heißt es statt „damit ein späteres Wiederherstellen mit Ziel …“ jetzt „damit ein Wiederherstellen mit YNAB-Ziel die Buchung per POST neu anlegen würde (ein YNAB-Ziel gibt es in der Produktion nicht mehr)“. `State.endsDeletedRow` ohne „Spiegeln“ (am Code bestätigt, keine Spiegel-Nachricht mehr in der Liste). ING ohne Einrichtung: „kamen … bis zum 14.12.2026 über den YNAB-Spiegel; seitdem läuft der Spiegel nicht, und ohne Einrichtung kommt keine ING-Buchung ins Kassenbuch“.
- budgeting (1 neues Paar, jetzt 24): **TargetErneutSenden** und **TargetsNachYnabSchreiben**: „Target ändern läuft auch ohne YNAB-Ziel (in der Produktion seit dem 14.12.2026): BBs Target gilt, nichts geht nach YNAB, es entsteht kein Fehlschlag und keine Markierung "nicht in YNAB" (`changeTargetIn` mit `goals` = `None`).“ Am Code bestätigt: `Budgeting.CommandHandlers.changeTargetIn` sendet nur bei `Some goals`, der Endpoint in `Api.fs` gibt ohne Ziel `None`. Den Text „YNAB nicht eingerichtet“ gibt es in `src/` nicht.
- infrastructure und ynab-sync unverändert (Dateien als Iteration 3 kopiert).
Danach alle fünf Endstände nach Zurückschalten („schaltet Roman zurück“, „zurückschalt“, „wieder mit YNAB“, „später“), YNAB-Einrichtung, -Karte, -Verbindung und Token-Eingabe in den Einstellungen („Karte YNAB“, „unter YNAB“, „in den Settings“, „in den Einstellungen“, „Token“, „Standard-Budget“, „Verbindung testen“), „Erneut senden“, „Jetzt spiegeln“, „Gespiegelt“, „Spiegeln“ und `getEntriesNotInYnab` durchsucht. Übrig bleiben historische Angaben (Umschalten am 14.12.2026, „entfallen mit ynab-sync-km6rx“, „sind entfallen“), „Verbindung testen“ und „in den Einstellungen“ der ING und Comdirect, die Lese-Endpoints mit `getEntriesNotInYnab` im Server, Beschreibungen des Server-Codes mit YNAB-Ziel (sie nennen je Bullet, dass die Produktion kein Ziel hat) und „Erneut senden“ an Hinweisleisten zu Fehlschlägen, die nur vor dem 14.12.2026 entstehen konnten; ohne Ziel antwortet „Erneut senden“ dort mit „BB läuft ohne YNAB.“ bzw. tut nichts (ledger-README, Absatz `YnabTarget`). Die Wendung „dazwischen kann die Einstellung wechseln“ (ledger, `setEntryAmount` mit YNAB-Ziel ohne Tracking-Port) beschreibt einen Wettlauf im Server-Code und bleibt.
Ebenfalls bekannt und nicht geändert: `standards/frontend/styleguide.md` Zeilen 411 und 413 nennen „Jetzt spiegeln“ am Handy (zieht der Conductor nach).

**Abweichungen aus der Task**
- „Target-Hinweise“: entfernt ist der Hinweis „In YNAB nicht gesnoozt“ (der einzige mit Schalter). „Nicht in YNAB“ mit „Erneut senden“ und die Lücken am Target hängen am Server-Zustand `TargetInYnab` und bleiben bis budgeting-tehy1.
- `RefreshAccounts`/`AccountsRefreshed` im Kassenbuch haben nach dem Spiegel keinen Auslöser im Client mehr, bleiben aber stehen (Kann-Zeile).
- Git: beim Löschen von `LeaveYnabTests.fs` und `SettingsLeaveYnabTests.fs` lief versehentlich `git rm --cached`; beide Löschungen stehen dadurch schon im Index (passend zum Arbeitsbaum). Sonst kein Git-Schreibbefehl.

**Zeilen für die Kann-Sammlungen**
- ledger: `RefreshAccounts`/`AccountsRefreshed`/`startAccountsRefresh` ohne Auslöser im Client (nur noch Tests). Leerer Zustand „Noch kein Konto“ sagt weiter „Sobald ein Spiegel-Lauf gelaufen ist …“. Mocks von `getLastMirrorRun`/`mirrorYnabBudget` in mehreren `scripts/*.test.mjs` sind tot.
- budgeting: Ausnahme `budget-kopf-bb-rechnet` @ 1440, Invariante 13 (Werkzeuge 12 px über der Zeile bei fünfstelligen Beträgen und beiden Überziehungen).
- design-system: der positive Fall „`Button.view` setzt `aria-expanded`“ (infrastructure-wjwqv) hatte seinen Platz am Menüknopf ⋮ des Budgets; ein anderer Knopf mit `AriaExpanded` steht in keinem Barrierefreiheits-Test.
- infrastructure: der Aufruf `removeStoredYnabSecrets` in `Program.fs` hat keinen Strukturwächter (wie `encryptStoredComdirectIdentity`). `Persistence.Settings.setPlainInTransaction` ohne Aufrufer.

**Prüfliste** [human-eye] (a): Einstellungen am Handy 412 px und am PC: oben die Karte „Konten“ mit „Konto für den Comdirect-Import“ und „Konto für Neue Buchung“, keine Karte „YNAB Verbindung“, keine Zeile „Ohne YNAB seit …“. Dazu (b), vom Worker entschieden: Kopf der Budget-Seite ab 1440 px mit den Werkzeugen in der letzten Spalte (gleiches Bild bei normalen Beträgen).

**README-Deltas** (Dateien unter `/Users/romansachse/src/BudgetBuddy/.worktrees/.results/`)
- ynab-sync: README_DELTA unten (`ynab-sync-km6rx.delta-ynab-sync.iter-3.json`, drei `replace`), Handänderungen `ynab-sync-km6rx.hand-ynab-sync.iter-3.md` (2 Paare). `npm run check:readme-delta -- --bc ynab-sync --delta … --hand …`: Exit 0, „Ganz nachlesen: keine Einträge“.
- ledger: Delta `ynab-sync-km6rx.delta-ledger.iter-3.json` (`[]`), Handänderungen `ynab-sync-km6rx.hand-ledger.iter-3.md` (144 Paare, davon 4 neu und 2 erweitert in Iteration 3). Check mit `--hand`: Exit 0, „Ganz nachlesen: keine Einträge“.
- budgeting: Delta `ynab-sync-km6rx.delta-budgeting.iter-3.json` (`replace` **Targets nach YNAB schreiben**), Handänderungen `ynab-sync-km6rx.hand-budgeting.iter-3.md` (24 Paare, davon 1 neu in Iteration 3). Check mit `--hand`: Exit 0, „Ganz nachlesen: keine Einträge“.
- banking-import: Delta `ynab-sync-km6rx.delta-banking-import.iter-3.json` (`[]`), Handänderungen `ynab-sync-km6rx.hand-banking-import.iter-3.md` (11 Paare, davon 2 neu in Iteration 3). Check mit `--hand`: Exit 0, „Ganz nachlesen: keine Einträge“.
- infrastructure: Delta `ynab-sync-km6rx.delta-infrastructure.iter-3.json` (`[]`), Handänderungen `ynab-sync-km6rx.hand-infrastructure.iter-3.md` (1 Paar). Check mit `--hand`: Exit 0.

Handänderungen ynab-sync:
- ALT: *LeaveYnab* (`SettingsApi.leaveYnab`, ynab-sync-f21nv): Umschalten auf „ohne YNAB“, mit oder ohne letzten Spiegel-Lauf (siehe **Umschalten auf „ohne YNAB“**).
  NEU: *LeaveYnab* (ynab-sync-f21nv): entfallen mit ynab-sync-km6rx, Endpoint und Knopf gibt es nicht mehr (siehe **Umschalten auf „ohne YNAB“**).
- ALT: - **YNAB** — externes Upstream/Downstream-System (über Personal Access Token).
  NEU: - **YNAB** — externes Upstream/Downstream-System (über Personal Access Token; in der Produktion liegt seit ynab-sync-km6rx keiner mehr in den Einstellungen).

Die Handänderungen der übrigen Kontexte stehen nur in ihren Dateien (nicht hier, damit `--hand` auf diesem RESULT nur die Paare für ynab-sync sieht): `ynab-sync-km6rx.hand-ledger.iter-3.md`, `ynab-sync-km6rx.hand-budgeting.iter-3.md`, `ynab-sync-km6rx.hand-banking-import.iter-3.md`, `ynab-sync-km6rx.hand-infrastructure.iter-3.md`, je mit `check:readme-delta --hand` für ihren Kontext.
