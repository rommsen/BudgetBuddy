---
id: ynab-sync-k9r4v
title: "Kann-Sammlung ynab-sync"
status: done
type: chore
context: ynab-sync
created: 2026-11-14
completed: 2026-12-20
depends_on: []
blocks: []
tags: [ynab-sync, review]
related_adrs: []
related_research: []
prior_art: []
---

## Why
Funde aus Reviews, die stimmen, aber die Schwelle für ein eigenes Ticket nicht erreichen (CLAUDE.md, Backlog-Disziplin).
Wird nie automatisch gebaut.

## Funde
1. **Review-Lauf 2026-11-14 (ledger-ea70s)**: `src/Server/YnabClient.fs` `createTransactionFor` (~:1271) hat keinen Aufrufer, der Kommentar an `sharedHttpClient` (~:1226) verweist noch darauf. Löschen und Kommentar anpassen.
2. **Review-Lauf 2026-12-03 (banking-import-c7y43)**: `save_ynab_token` (`src/Server/Api.fs` ~322), `save_sync_settings` (~290) und `save_lena_flag_color` (~302) geben bei einer Ausnahme `SettingsError.DatabaseError (…, ex.Message)` an den Client. Wie in banking-import-c7y43 einen festen Satz nach außen, Text ins Server-Log; ein konkreter Leak ist nicht belegt.
- Refinement 2026-12-05 (design-system-bh4kx): „Token speichern“ in den Einstellungen hat keinen Laufzustand (`Settings/View.fs:269` übergibt fest `false`), ein Doppeltipp speichert zweimal.
- Review-Lauf 2026-12-12 (ynab-sync-t62zr, review-backend): Der Zustand „ohne YNAB“ kommt in den Einstellungen als `SettingsError.DatabaseError ("validation", …)` an („Verbindung testen“, Vorbild `saveLenaFlagColorWith`); ein eigener Fall `SettingsError.WithoutYnab` gehört mit ynab-sync-hvgyk dazu, weil sich `src/Shared` dort ohnehin ändert.
3. **Befund aus der Produktion 2026-12-06 (Ketten-Rücktest, budgeting-f9m2x)**: Teilt man in BB eine Buchung in eine Kategorie-Zeile und eine Übertrags-Zeile auf (Fall vom 09.11.: Einkauf mit Bargeld-Auszahlung, 200,00 € auf „Bar“), sendet BB die Übertrags-Zeile wie dokumentiert mit der `transfer_payee_id` als `payee_id` und ohne `category_id` (`encodeSubtransaction`). YNAB legt die Gegenbuchung an, führt sie in der App aber als „Inflow“ mit Payee „Transfer : Girokonto“ und „Category Needed“; die API meldet `transfer_account_id` gesetzt und `transfer_transaction_id` leer. Folge nur in YNAB: der Betrag steht als Aktivität und Verfügbar in „Uncategorized“. BBs Kette rechnet den Übertrag richtig mit 0. Roman stellt die Buchung in YNAB von Hand auf „Transfer“ (bisher bei jedem Fall so gemacht). Ob ein anderer Body den Fehler vermeidet, ist nicht geprüft (wäre eine Probe im Test-Budget). Kein Ticket: YNAB endet am 2. Februar 2027 (ADR 0106), der Fall kam seit Ende Oktober viermal vor.
- Review-Lauf 2026-12-12 (ynab-sync-f21nv, review-backend, review-tests): Ist der gespeicherte Zeitpunkt „ohne YNAB“ nicht lesbar (nur nach einer Handänderung an der Datenbank), zeigt die Karte wieder den Knopf, und jeder Klick endet in „BB läuft ohne YNAB.“ (`LeaveYnab.fs`, `readSettingsForClient` liefert `None`). Anzeige „ohne YNAB (Zeitpunkt unbekannt)“ oder eine Zeile im Server-Log, dazu ein Test.
- Review-Lauf 2026-12-12 (ynab-sync-f21nv, review-backend): `readSince` (`LeaveYnab.fs`) und `figures ()` (`Categories.leaveYnabInListWith`) laufen außerhalb jedes `try`; ein Datenbankfehler geht an den allgemeinen `errorHandler` statt an einen deutschen Satz wie `LeaveYnabNotSavedText`.
- Work-Lauf 2026-12-12 (ynab-sync-hvgyk, Worker): Die Rundungs-Verdrahtung `isOnlyInBb destination` in `moveMoneyIn`/`assignManyIn` hat keinen eigenen Handler-Test (ein Zugewiesen neben dem Raster lässt sich über die Befehle nicht herstellen); geprüft ist nur die reine Planung (`Domain.offGridText`).
- Review-Lauf 2026-12-12 (ynab-sync-hvgyk, review-frontend, review-design): Karte „Konten“ filtert geschlossene Konten heraus; ist das gespeicherte Import- oder Quick-Add-Konto geschlossen, zeigt das Select „Konto wählen…“, obwohl eine Wahl gespeichert ist (`Settings/View.fs` um 248). Das gespeicherte Konto immer in die Optionen nehmen, etwa mit „(geschlossen)“.
- Review-Lauf 2026-12-12 (ynab-sync-hvgyk, review-backend): `quickAddAccountNotMirroredText` und `importAccountNotMirroredText` (`Ledger/QueryHandlers.fs`, `Api.fs`) raten nach dem Umschalten weiter zu „Jetzt spiegeln“, den es dann nicht mehr gibt; selten, weil die Karte „Konten“ nur gespiegelte Konten anbietet. Satz je nach Schalter wie in `Validation.fs` um 137.
- Review-Lauf 2026-12-12 (ynab-sync-hvgyk, Conductor beim Screenshot): `AppSettingsView` liefert `DefaultAccountId` und `QuickAddAccountId` nur, wenn der YNAB-Token lesbar ist (`Api.fs` um 89, `ynabSettings` ist sonst `None`). Fällt der Token weg (Rückbau, Schlüsselwechsel), zeigt die Karte „Konten“ „Konto wählen“ trotz gespeicherter Wahl. Heute ohne Folge, weil der Token nach dem Umschalten gespeichert bleibt; spätestens mit dem Rückbau des Tokens nötig.
- Review-Lauf 2026-12-13 (banking-import-gc66m, review-design): Die Karte heißt „YNAB Verbindung“ ohne Bindestrich, die Bankkarten seit banking-import-gc66m „Comdirect-Verbindung“ und „ING-Verbindung“ (Styleguide §8).

## Aufgelöst mit ynab-sync-h9s8f (2026-12-20)
- Punkt 1 `createTransactionFor`: erledigt, `YnabClient.fs` ist gelöscht.
- Punkt 2 Leaks: `save_ynab_token` gegenstandslos (entfallen mit ynab-sync-km6rx); `save_sync_settings` und `save_lena_flag_color` erledigt, sie geben seit ynab-sync-km6rx den festen Satz `settingsSaveFailedText` und loggen (`src/Server/Api.fs` 325, 339). Nichts zieht nach infrastructure.
- Laufzustand „Token speichern“, Fall `SettingsError.WithoutYnab`, unlesbarer Zeitpunkt „ohne YNAB“, `readSince`/`figures` außerhalb `try`, Karte „YNAB Verbindung“: gegenstandslos (mit ynab-sync-km6rx entfallen).
- Punkt 3 Übertragszeile als „Inflow“ in YNAB: gegenstandslos, BB pusht nichts.
- Rundungs-Verdrahtung `isOnlyInBb`: gegenstandslos, die Funktion gibt es seit budgeting-tehy1 nicht mehr.
- `AppSettingsView` liefert Konten nur mit Token: erledigt (`Api.fs` 84 und 132 lesen die Konten ohne Token).
- `importAccountNotMirroredText` rät zu „Jetzt spiegeln“: erledigt. `quickAddAccountNotMirroredText` (`Ledger/QueryHandlers.fs` 1275) sagt es noch: zieht nach Kann-Sammlung ledger.
- Select der Karte „Konten“ mit geschlossenem gespeichertem Konto: zieht nach Kann-Sammlung ledger.

