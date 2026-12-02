---
id: banking-import-jjwms
title: "ING-Einstellungen im Server: Zugangsdaten verschlüsselt, Verbindungstest über den Sidecar mit Kontenliste, zwei Importkonten mit YNAB-Ziel und Stichtag, Sperre nach Anmeldeablehnung"
status: doing
type: feature
context: banking-import
created: 2026-11-22
completed:
depends_on: [banking-import-xhvs8]
blocks: [banking-import-pf5n2, banking-import-n4z2a]
tags: [fints, ing, settings, security, server, remoting]
related_adrs: [0102, 0071]
related_research: []
prior_art: [banking-import-v8n3k, banking-import-vwhfm]
---

## Why
Teil von banking-import-r28hx (ING per FinTS). Roman (2026-11-22): Einrichtung über eine Karte ING wie die Karte
Comdirect: Benutzer und Passwort verschlüsselt gespeichert, Verbindungstest, danach zwei Konten aus der Liste der ING
wählen, je mit YNAB-Zielkonto und Stichtag. Nur Girokonto und Extra-Konto, die anderen sieben Konten erscheinen in BB
nicht. Diese Task baut den Server-Teil und den Sidecar-Client; die Karte im Client ist banking-import-n4z2a.

## What
- `src/Server/Ing/FintsSidecarClient.fs`: HTTP-Client mit eingespeistem `HttpClient` auf `FINTS_SIDECAR_URL`, Decoder des
  Vertrags (`fints-sidecar/contract/`), Urteil über Rückmeldungen: 3010 und 3997 neben Daten sind Erfolg, eine Ablehnung im
  Dialogaufbau (9xxx) wird `IngLoginRejected of codes`, dazu `IngUnreachable` (502, Netz), `IngRequestInvalid` (400),
  `IngResponseInvalid`. Rein: `classifyLoginRejection codes = WrongPassword | LoginRefused of codes`, 9942 in den Codes
  heißt `WrongPassword`.
- Ohne `FINTS_SIDECAR_URL` ist die ING abgeschaltet: kein Aufruf, `IngSettingsView.SidecarConfigured = false`.
- Settings-Schlüssel: `ing_fints_user`, `ing_fints_pin` verschlüsselt (`Persistence.Encryption`, ohne
  `BUDGETBUDDY_ENCRYPTION_KEY` wird nichts gespeichert); `ing_import_accounts` als JSON-Liste aus
  `{ iban, label, ynabAccountId, startDate }`, höchstens zwei; `ing_login_block` als JSON `{ kind, codes, rejectedAt }`.
  Leere Eingabe behält einen gespeicherten Wert (wie `mergeStoredComdirectCredentials`).
- `src/Shared/Domain.fs`: `IngImportAccount = { Iban; Label; YnabAccountId; StartDate }`,
  `IngLoginBlock = { Kind: WrongPassword | LoginRefused; Codes: string list; RejectedAt: DateTime }`,
  `IngSettingsView = { HasUser; HasPin; Accounts; LoginBlock: IngLoginBlock option; SidecarConfigured }`,
  `AppSettingsView.Ing: IngSettingsView option`; server-seitig `AppSettings.Ing` mit Kennung und PIN.
- `SettingsApi` (kein neues Interface): `saveIngCredentials` (PIN 5 bis 64 Zeichen, Kennung nicht leer, in
  `src/Server/Validation.fs`, alle Fehler gesammelt; hebt die Sperre auf), `testIngConnection` (ruft `/v1/accounts`, liefert
  die Konten mit IBAN, Produktbezeichnung und ob HKCAZ erlaubt ist; Erfolg hebt die Sperre auf, Ablehnung setzt sie),
  `saveIngImportAccounts` (höchstens zwei, IBAN aus der zuletzt gelieferten Liste mit HKCAZ, keine doppelt, YNAB-Konto als
  Guid, verschieden vom Comdirect-Importkonto und voneinander, mit gespiegeltem Kassenbuch-Konto, Stichtag Pflicht, alle
  Fehler gesammelt).
- Sperre bei `WrongPassword` (9942): `testIngConnection` ruft die ING nicht an und meldet die 9942-Meldung, bis neue
  Zugangsdaten gespeichert sind (Roman, 2026-11-22). Bei `LoginRefused` hebt ein Verbindungstest die Sperre auf.
- Meldungen (`SettingsError`-Fälle):
  - 9942: „Die ING hat das Passwort abgelehnt (Code 9942). Trag das Passwort fürs Online-Banking neu ein und speichere es.
    Bis dahin fragt BB die ING nicht an, damit kein weiterer Fehlversuch den Zugang sperrt.“
  - andere Ablehnung: „Die ING hat die Anmeldung abgelehnt (Code <c1, c2>). Meist fehlt ein Log-in in der ING-App oder im
    Online-Banking in den letzten 90 Tagen. Melde dich dort einmal an und tippe danach auf „Verbindung testen“ oder
    „Abrufen“. Bis dahin ruft BB die ING nicht automatisch ab.“
  - nicht erreichbar: „Die ING ist gerade nicht erreichbar. Später noch einmal versuchen.“
- Server-Log je Ablehnung: eine Zeile mit Endpunkt und Codes, ohne Kennung, PIN, IBAN, Produktnummer.
- `src/Tests/NetworkCallGuardTests.fs`: `FintsSidecarClient` in `clientModules`, `fints.ing.de` und `budgetbuddy-fints` als
  Host-Marker. Eine Live-Sonde nur hinter `RUN_INTEGRATION_TESTS` und `ING_PROBE` (Prozess-Variable), weil jeder Aufruf ein
  Anmeldeversuch ist.

## Acceptance criteria
- [ ] 1. Decoder-Tests in `src/Tests/FintsSidecarContractTests.fs` lesen jede Datei aus `fints-sidecar/contract/` über den
      Repo-Pfad und ordnen sie ein: Konten, CAMT mit 3010/3997 als Erfolg, 9942 als `WrongPassword`, andere 9xxx als
      `LoginRefused` mit Codes, 502 als `IngUnreachable`, 400 als `IngRequestInvalid`.
- [ ] 2. Keine Secrets an den Client (Pflichtliste 14, Vorbild `src/Tests/SettingsSecretsTests.fs`): GIVEN gespeicherte
      Kennung und PIN WHEN `getSettings` THEN enthält die serialisierte Antwort weder Kennung noch PIN, nur `HasUser`/`HasPin`.
      GIVEN eine Ablehnung oder ein 502 WHEN `testIngConnection` THEN enthält der Fehler weder PIN noch Rumpf des Sidecars.
- [ ] 3. Produktnummer nie im Server: ein Strukturwächter mit Gegenbeweis wird rot, wenn `FINTS_PRODUCT_ID` in
      `src/Server/**` oder `src/Shared/**` gelesen wird.
- [ ] 4. Passwort nie im Log: GIVEN eine Ablehnung mit 9942 WHEN `testIngConnection` läuft und das Server-Log umgeleitet ist
      THEN steht dort eine Zeile mit „9942“ und weder Kennung noch PIN noch IBAN (Gruppe `TestGroups.InMemoryDb`).
- [ ] 5. Validierung: PIN mit 4 und 65 Zeichen, leere Kennung, drei Konten, doppelte IBAN, unbekannte IBAN, IBAN ohne HKCAZ,
      YNAB-Konto gleich Comdirect-Importkonto, zwei Konten mit gleichem YNAB-Ziel, YNAB-Konto ohne Kassenbuch-Konto, fehlender
      Stichtag: jede Regel ein Fall, mehrere Fehler werden zusammen gemeldet. Ein Stichtag in der Zukunft ist erlaubt.
- [ ] 6. Sperre: GIVEN eine 9942-Sperre WHEN `testIngConnection` THEN kein Sidecar-Aufruf (Fake zählt 0) und die 9942-Meldung.
      WHEN `saveIngCredentials` THEN ist die Sperre weg und der nächste Test ruft an. GIVEN eine `LoginRefused`-Sperre WHEN
      `testIngConnection` gelingt THEN ist die Sperre weg. Die Sperre übersteht einen Neustart (aus `settings` gelesen).
- [ ] 7. Ohne `FINTS_SIDECAR_URL`: `testIngConnection` meldet „ING-Abruf auf diesem Server nicht eingerichtet“ ohne
      Netzaufruf, `SidecarConfigured = false`.
- [ ] 8. Ohne `BUDGETBUDDY_ENCRYPTION_KEY` speichert `saveIngCredentials` nichts und meldet das.
- [ ] 9. `src/Tests/RemotingEndpointNegativeTests.fs`: je neuer Endpunkt eine Zeile (ungültige Eingabe, fehlende Einrichtung).
- [ ] 10. Fable.Remoting: `AppSettingsView.Ing` ist ein neues Feld; alle Fixtures in `scripts/*.test.mjs` und
      `scripts/layout-states.mjs`, die `getSettings` mocken, ziehen im selben Schritt mit (Liste im Outcome), `npm run test:scripts` grün.
- [ ] 11. README `banking-import`: Begriffe **ING-Einstellungen**, **Sperre nach Anmeldeablehnung**, **Verbindungstest ING**,
      **Invariante Ablehnung**; geprüft mit `npm run check:readme-delta`.
- [ ] 12. `./verify.sh` zeigt `VERIFY: PASS`.

## Notes
- Die IBAN geht an den Client (Kontenwahl). Sie ist kein Zugangsgeheimnis und wird nur über Tailscale ausgeliefert; nie im
  Log, nie in Tests, Fixtures oder Doku außer Test-IBANs.
- Entschieden zur 9942-Sperre (Roman, 2026-11-22): nur „Zugangsdaten speichern“ hebt sie auf, weil
  Verbindungstest und Abrufen dasselbe falsche Passwort noch einmal senden würden. - ADR 0102 Punkt 6 sagt noch „eine Meldung für beide Ursachen“. Romans Entscheidung (9942 eigene Meldung) steht im Nachtrag
  vom 2026-11-22 zu ADR 0102.
- Hinweis aus dem Review-Lauf zu banking-import-xhvs8 (2026-12-02), Vertrag des Sidecars geändert, Stand in
  `fints-sidecar/README.md` und `fints-sidecar/contract/`:
  - Jede Rückmeldung unter `dialog` trägt `stage` (`init`, `sync`, `end`). Der Sidecar speichert keine Kundensystem-ID,
    jeder Aufruf beginnt mit einem Synchronisierungsdialog; eine abgelehnte PIN kommt bei der ING meist mit
    `stage: "sync"`. Eine 9xxx bei `sync` oder `init` ist eine abgelehnte Anmeldung, bei `end` nur das Dialogende
    (dann kommen die Daten mit).
  - Neue Fehlerform 502 `bank-timeout` (Lesen ohne Antwort, ob die Anmeldung ankam, ist unklar): BB wiederholt danach
    nicht automatisch. Weitere Formen: 502 `bank-dialog-failed` mit `codes`, 503 `product-id-missing`, 500, 404.
  - Die IBAN muss großgeschrieben und ohne Leerzeichen kommen, die Kennung ohne Leerraum außen, sonst antwortet der
    Sidecar 400. BB normalisiert vor dem Aufruf.
