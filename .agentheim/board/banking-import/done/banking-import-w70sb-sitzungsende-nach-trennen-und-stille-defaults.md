---
id: banking-import-w70sb
title: "Abruf im Server: Sitzungsende nach „Trennen“ in der Historie, Fehlernamen nach Fachbegriff, keine stillen Defaults"
status: done
type: bug
context: banking-import
created: 2026-12-12
completed:
depends_on: []
blocks: []
tags: [bestandsreview, abrufen, comdirect, server]
related_adrs: ["0071", "0112"]
related_research: []
prior_art: [banking-import-t4raw, banking-import-bf3v9]
---

## Why
Bestandsreview banking-import vom 2026-12-12, Gruppe G5 (`.agentheim/knowledge/reviews/2026-12-12-banking-import.md`).
„Bank trennen“ bei offener TAN setzt die Sitzung nur im Speicher auf `Failed` (`disconnectBankWith`,
`src/Server/BankImport.fs:887`), ohne `Sessions.RecordChanged`: der Eintrag in `sync_sessions` bleibt `AwaitingTan`
(samt ING-Ergebnis) dauerhaft offen und fehlt in `latestFinishedStartedAt` (README banking-import, **Invariante
Sitzungsende**, **Invariante Trennen**). Dazu deuten mehrere Stellen Werte still um (query-safety.md: kein stiller
Default), die Fehlerfälle des Abrufs tragen noch YNAB-Namen aus der Zeit vor „Kassenbuch zuerst“, und zwei Eingaben
gehen ungeprüft weiter (standards/backend/overview.md: Validierung an der API-Grenze).

## What
**Sitzungsende nach „Trennen“**
- `disconnectBankWith` schreibt nach `Sessions.Fail` den Eintrag fort wie `cancelRunWith` (`Sessions.RecordChanged` mit
  der beendeten Sitzung samt ihren Banken). Danach steht die Sitzung in `sync_sessions` als `Failed` mit „Bank getrennt.
  Sync neu starten.“ und zählt für `latestFinishedStartedAt`. Scheitert das Löschen der Verbindung, bleibt die Sitzung
  unberührt wie heute.
- Der Satz „Bank getrennt. Sync neu starten.“ wird „Bank getrennt. Neu abrufen.“ (Sprache „Abruf“, README).

**Keine stillen Defaults**
- `loadAppSettingsFrom` (`src/Server/Api.fs:118`, `:120`): ein gesetzter, aber unlesbarer Wert unter
  `sync_days_to_fetch` bzw. `sync_auto_fetch_enabled` gilt weiter als Vorgabe (30 bzw. `defaultAutoFetchEnabled`),
  bekommt aber eine Logzeile ohne Wert, wie das Intervall (`autoFetchIntervalFromStored`). Ein fehlender Schlüssel
  bleibt still (Bestand vor banking-import-t4raw).
- Comdirect-Decoder (`src/Server/ComdirectClient.fs:139`): fehlt `amount.unit`, gilt weiter EUR, aber mit einer
  Logzeile ohne Buchungsinhalt (Reference genügt nicht, sie identifiziert eine Buchung; nur „Umsatz ohne Währung, als EUR
  gelesen“). Der Abruf scheitert daran nicht.

**Fehlernamen nach Fachbegriff**
- `TargetUnavailable` und `BookingFailed` werden heute zu `SyncError.YnabImportFailed`, jede Ausnahme im Lauf zu
  `SyncError.DatabaseError` (`BankImport.fs:626`, `669`, `860`). `SyncError` bekommt Fälle nach Fachbegriff (etwa
  `ImportTargetUnavailable`, `LedgerWriteFailed`, `RunAborted`); `YnabImportFailed` bleibt nur, wo wirklich YNAB
  scheitert, oder fällt weg, wenn danach niemand ihn erzeugt. Shared-Typ: Playwright-Fixtures nachziehen (CLAUDE.md,
  Laufzeitfalle Fable.Remoting), Client-Texte über die bestehende Abbildung auf Sätze unverändert.

**Validierung an der Grenze**
- `getSyncHistory` (`Api.fs:957`) begrenzt `count` auf 1 bis 50 (der Client fragt 10), bevor es an `LIMIT` geht.
- Die Comdirect-Konto-Id geht mit `Uri.EscapeDataString` in den URL-Pfad (`ComdirectClient.fs:536` und die anderen
  Stellen mit `accountId` im Pfad). Die Zeile dazu in der Kann-Sammlung banking-import-asr13 (Bestandsreview
  2026-12-03, G7, „Comdirect-Konto-Id im URL-Pfad prüfen und kodieren“) wird beim Integrieren in diesem Teil gestrichen.

**Ein Ort für die Comdirect-Schlüssel**
- Die Settings-Schlüssel der Comdirect (`comdirect_client_id`, `comdirect_client_secret`, `comdirect_username`,
  `comdirect_password`, Konto-Id) stehen als Konstanten an einer Stelle (Vorbild `IngSettings.userSettingKey`), und
  `loadAppSettingsFrom`, `mergeStoredComdirectCredentials`, `saveComdirectCredentialsWith`,
  `testComdirectConnectionWith` und `BankConnectionStore.loadApiKeysFrom` nutzen sie. Keine Verhaltensänderung.

## Acceptance criteria
- [ ] Kaputt: GIVEN eine Sitzung in `AwaitingTan` mit ING-Ergebnis, WHEN `disconnectBankWith` gelingt (ImportPorts mit
      Fakes, `RecordChanged` mitgeschrieben), THEN ist genau ein `RecordChanged` mit Status `Failed`, dem neuen Satz und
      den Banken der Sitzung geschrieben. Rot vor dem Fix.
- [ ] Intakt: GIVEN das Löschen scheitert, THEN kein `RecordChanged`, die Sitzung bleibt; GIVEN keine wartende Sitzung,
      THEN kein `RecordChanged`.
- [ ] GIVEN `sync_days_to_fetch = "abc"` bzw. `sync_auto_fetch_enabled = "vielleicht"`, THEN gelten die Vorgaben und je
      eine Logzeile ohne den Wert; GIVEN der Schlüssel fehlt, THEN keine Logzeile.
- [ ] GIVEN ein Comdirect-Umsatz ohne `amount.unit`, THEN liest der Decoder ihn als EUR und meldet eine Logzeile ohne
      Inhalt der Buchung; mit `unit` keine Logzeile (Decoder-Test, Log als Port oder umgeleitetes `stderr` in der
      Gruppe `TestGroups.InMemoryDb`).
- [ ] `describeFailure` und die Ausnahme im Lauf liefern die neuen `SyncError`-Fälle (Test je Fall); kein Erzeuger von
      `YnabImportFailed` ohne YNAB-Bezug bleibt.
- [ ] `getSyncHistory -1` und `getSyncHistory 1000` lesen höchstens 50 und mindestens 1 Eintrag (Zeile in
      `RemotingEndpointNegativeTests.fs` angepasst, Test über die Grenzfunktion).
- [ ] Eine Konto-Id mit `/` oder `?` landet kodiert im Pfad der Umsatz- und Saldo-Anfragen (Test über den gebauten
      Request in `ComdirectHttpTests.fs`).
- [ ] Die Comdirect-Schlüssel stehen als String nur noch an einer Stelle in `src/Server` (grep im OUTCOME).
- [ ] Playwright-Fixtures mit `SyncError`-Antworten sind nachgezogen.
- [ ] README banking-import (**Invariante Sitzungsende**, **Invariante Trennen**, Fehlerfälle) beschreibt den neuen
      Stand; `npm run check:readme-delta` endet mit Exit 0.
- [ ] `./verify.sh` endet mit `VERIFY: PASS`.

## Notes
- Verfeinert am 2026-12-12. Quelle: Bestandsreview `.agentheim/knowledge/reviews/2026-12-12-banking-import.md`, G5.
- Aus G5 gehört `syncErrorToString`/`combineErrors` zu banking-import-zm271 (dort gelöscht), nicht hierher.
- Keine sichtbare UI-Änderung außer dem Satz „Bank getrennt. Neu abrufen.“ in der Historie; kein Prüflisten-Punkt nötig.
- `SyncError` ist ein Shared-Typ; banking-import-zm271 und banking-import-fw53m ändern Sätze daneben. Keine
  Abhängigkeit, wer zweit kommt, zieht nach.

## Outcome

Umgesetzt im Server, Gate `./verify.sh` mit `VERIFY: PASS` (dotnet 7175 grün, 17 übersprungen wie vorher (Integrationstests), node 465 grün).

**Sitzungsende nach „Trennen“** (`src/Server/BankImport.fs`, `disconnectBankWith`): nach `Sessions.Fail bankDisconnectedText` schreibt `recordCurrent` den Eintrag fort, wie `cancelRunWith`. Live setzt `SyncSessionManager.failSession` dabei `CompletedAt`. Der Satz ist jetzt die Konstante `bankDisconnectedText` = „Bank getrennt. Neu abrufen.“. Scheitert das Löschen, bleibt alles wie bisher. Tests in `src/Tests/BankImportTests.fs`, Liste „Bank trennen: die Sync-Sitzung“: wartende Sitzung mit ING-Ergebnis ergibt genau ein `RecordChanged` mit `Failed`, dem Satz und den Banken (vor dem Fix rot: `genau ein Eintrag erwartet: []`); gescheitertes Löschen sowie keine Sitzung oder eine beendete Sitzung schreiben nichts.

**Keine stillen Defaults**: `daysToFetchFromStored` und `autoFetchEnabledFromStored` in `src/Server/Api.fs` (Muster `autoFetchIntervalFromStored`). Ein unlesbarer Wert gilt als Vorgabe, die Logzeile nennt den Schlüssel, aber nicht den Wert; ein fehlender Schlüssel bleibt still. `loadAppSettingsFrom` schreibt die Zeilen per `eprintfn`. Comdirect-Decoder (`src/Server/ComdirectClient.fs`): `transactionsDecoderWith log` (internal) meldet bei fehlendem `amount.unit` `missingCurrencyLogText` = „Umsatz ohne Währung, als EUR gelesen“, ohne Reference und ohne Inhalt der Buchung; live mit Präfix `Comdirect: ` ins Server-Log. Der Log läuft als Port, ein umgeleitetes stderr war nicht nötig. Tests in `SettingsSecretsTests.fs` und `ComdirectHttpTests.fs`.

**Fehlernamen nach Fachbegriff** (`src/Shared/Domain.fs`): `SyncError.YnabImportFailed` ist entfernt (ohne YNAB-Bezug gab es keinen Erzeuger mehr). Neu sind `ImportTargetUnavailable of message` (`TargetUnavailable`), `LedgerBookingFailed of failedCount * message` (`BookingFailed`) und `RunAborted of operation * message` (Ausnahme in `failingSessionOnException` und vor der Sitzung in `startSyncWith`). Den Namen `LedgerBookingFailed` statt des vorgeschlagenen `LedgerWriteFailed` habe ich gewählt, weil `Ledger.CommandHandlers.LedgerWriteFailed` schon existiert und sich die Fälle je nach `open`-Reihenfolge verdecken würden. `DatabaseError` bleibt für `disconnect_bank` und `cancel_sync`, dort scheitert wirklich ein Speicherzugriff. `zm271`s Sätze und Logzeilen sind unverändert. Der Client (`src/Client/Components/Fetch/State.fs`, `syncErrorText`) bildet die neuen Fälle auf ihren Satz ab, die Texte bleiben gleich. Test „describeFailure liefert je Fehlerfall den Fehler nach Fachbegriff“ und die angepassten Erwartungen in `BankImportTests.fs`, `FetchRunTests.fs`, `FetchSheetTests.fs`. Playwright-Fixtures: kein Skript unter `scripts/` liefert eine `SyncError`-Antwort (grep nach `YnabImportFailed`, `TransactionFetchFailed`, `ComdirectAuthFailed`, `SyncError`: keine Treffer; `remoting-roundtrip.test.mjs` prüft nur `SettingsError.DatabaseError`). Es gab also nichts nachzuziehen, `npm run test:scripts` ist grün.

**Validierung an der Grenze**: `Validation.syncHistoryCountOf` begrenzt auf 1 bis `syncHistoryMaxCount` (50), `Api.getSyncHistoryWith` wendet die Grenze vor dem Lesen an, `syncApi.getSyncHistory` nutzt sie. Test über die Grenzfunktion (-1, 0 → 1; 1000 → 50) und die angepasste Zeile in `RemotingEndpointNegativeTests.fs` („negative Anzahl liest höchstens einen Eintrag“). Die Konto-Id geht mit `Uri.EscapeDataString` in den Pfad der Umsatzanfrage (`getTransactionsPage`, die einzige Stelle mit `accountId` im Pfad). Die Saldoanfrage (`api/banking/clients/user/v2/accounts/balances`) hat keine Konto-Id im Pfad. Test in `ComdirectHttpTests.fs`: `kon/to?x=1` landet als `/api/banking/v1/accounts/kon%2Fto%3Fx%3D1/transactions`, die Abfrage bleibt unverändert.

**Ein Ort für die Comdirect-Schlüssel**: `Persistence.ComdirectSettingKeys` (`clientId`, `clientSecret`, `username`, `password`, `accountId`) in `src/Server/Persistence.fs`, genutzt von `loadAppSettingsFrom`, `mergeStoredComdirectCredentials`, `saveComdirectCredentialsWith`, `testComdirectConnectionWith`, `BankConnectionStore.loadApiKeysFrom` und `Persistence.Settings.comdirectIdentityKeys` (t76d4). Keine Verhaltensänderung. grep `grep -rn '"comdirect_' src/Server`:
```
src/Server/BankConnectionStore.fs:13:let connectionSettingKey = "comdirect_bank_connection"
src/Server/Persistence.fs:619:    let clientId = "comdirect_client_id"
src/Server/Persistence.fs:620:    let clientSecret = "comdirect_client_secret"
src/Server/Persistence.fs:621:    let username = "comdirect_username"
src/Server/Persistence.fs:622:    let password = "comdirect_password"
src/Server/Persistence.fs:623:    let accountId = "comdirect_account_id"
```
(`comdirect_bank_connection` ist der Schlüssel der gespeicherten Bankverbindung und stand schon vorher nur an einer Stelle.)

**Für den Conductor**: In der Kann-Sammlung banking-import-asr13 die Zeile „Comdirect-Konto-Id im URL-Pfad prüfen und kodieren“ (Bestandsreview 2026-12-03, G7) streichen, erledigt mit dieser Task.

README_DELTA geprüft mit `npm run check:readme-delta -- --bc banking-import --delta <datei>`: Exit 0, „Ganz nachlesen: keine Einträge“. Keine Handänderungen (keine ALT/NEU-Paare). Sichtbar ändert sich nur der Satz „Bank getrennt. Neu abrufen.“ in der Historie, laut Task gibt es dafür keinen Prüflisten-Punkt.
