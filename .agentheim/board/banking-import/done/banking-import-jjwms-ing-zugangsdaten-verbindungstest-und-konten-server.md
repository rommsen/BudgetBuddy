---
id: banking-import-jjwms
title: "ING-Einstellungen im Server: Zugangsdaten verschlüsselt, Verbindungstest über den Sidecar mit Kontenliste, zwei Importkonten mit YNAB-Ziel und Stichtag, Sperre nach Anmeldeablehnung"
status: done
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

## Outcome

Der Server-Teil der ING-Einstellungen (ADR 0102 Punkte 5 und 6) ist gebaut, dazu der Client auf den FinTS-Dienst. `./verify.sh`: `VERIFY: PASS` (dotnet 5827 grün, node 361 grün). Das README-Delta ist mit `npm run check:readme-delta -- --bc banking-import` geprüft: Exit 0, „Ganz nachlesen: keine Einträge“. Gegen die ING oder den echten Dienst lief nichts.

**Code**
- `src/Server/Ing/FintsSidecarClient.fs`:
  - `SidecarEndpoint` mit eingespeistem `HttpClient`. `endpointFrom` schaltet die ING ohne `FINTS_SIDECAR_URL` oder bei ungültiger Adresse ab.
  - `fetchAccountsWith` und `fetchStatementsWith`. Die IBAN geht großgeschrieben ohne Leerraum hinaus, die Kennung getrimmt, die Tage im ISO-Format.
  - Reine Urteile `judgeAccounts`, `judgeStatements` und `judgeHealth`.
  - `loginRejectionCodes`: eine 9xxx bei `sync` oder `init` ist eine Ablehnung, bei `end` nicht. Das Urteil fällt vor dem Lesen der Daten.
  - `classifyLoginRejection`: 9942 heißt `WrongPassword`, sonst `LoginRefused codes`.
  - Fehlertyp `SidecarError`: `IngLoginRejected`, `IngUnreachable` (502 `bank-unreachable`), `IngTimeout` (502 `bank-timeout` und Zeitlimit des Clients), `IngDialogFailed` mit Codes, `IngRequestInvalid` (400, Problem-Codes), `IngProductIdMissing` (503), `IngOrderRejected`, `IngAccountNotFound`, `SidecarUnreachable` und `IngResponseInvalid` (404, 500, unlesbar). Keiner trägt den Rumpf.
  - Der Live-Client hat ein Zeitlimit von 5 Minuten. Nichts wiederholt einen Aufruf.
- `src/Server/Ing/IngSettings.fs`:
  - Schlüssel `ing_fints_user` und `ing_fints_pin` (verschlüsselt), `ing_import_accounts`, `ing_login_block`.
  - Neu ist `ing_known_accounts`, die zuletzt gelieferte Kontenliste, gegen die `saveIngImportAccounts` prüft. Der Task nannte keinen Speicherort dafür.
  - `saveIngCredentialsWith`, `testIngConnectionWith` und `saveIngImportAccountsWith` über `IngSettingsPorts`, live über `livePorts ()`.
  - Logzeile je Ablehnung: `ING: Anmeldung abgelehnt bei /v1/accounts, Codes …`.
- `src/Server/Validation.fs`:
  - `validateIngCredentials` prüft Kennung und PIN (5 bis 64 Zeichen).
  - `validateIngImportAccounts` prüft alle Regeln und sammelt die Fehler, je Konto mit Position und ohne IBAN.
  - `normalizeIban`.
- `src/Shared/Domain.fs`:
  - Typen: `IngImportAccount`, `IngImportAccountChoice` (Eingabe aus IBAN, YNAB-Konto als Text und optionalem Stichtag; die Bezeichnung setzt der Server aus der Kontenliste), `IngBankAccount`, `IngLoginRejectionKind` (`IngWrongPassword | IngLoginRefused`), `IngLoginBlock`, `IngSettings`, `IngCredentials`, `IngSettingsView`.
  - `ingLoginRejectedText` mit beiden Meldungen wörtlich aus dem Task.
  - `AppSettings.Ing` und `AppSettingsView.Ing`. Der Server liefert immer `Some`.
  - Neue Fälle `SettingsError.IngLoginRejected`, `IngConnectionFailed` und `IngSettingsInvalid`.
- `src/Shared/Api.fs`: `saveIngCredentials`, `testIngConnection` und `saveIngImportAccounts` in `SettingsApi`.
- `src/Server/Api.fs`: verdrahtet die drei Endpunkte. `toSettingsView` bekommt `sidecarConfigured`, `loadAppSettingsFrom` liest die ING-Einstellungen.
- `src/Client/Components/Settings/State.fs`: nur die drei neuen `SettingsError`-Fälle in `settingsErrorToString`, damit das Muster vollständig bleibt. Die Karte ING bleibt bei banking-import-n4z2a.

**Tests je Kriterium**
1. `src/Tests/FintsSidecarContractTests.fs`:
   - Jede Datei aus `fints-sidecar/contract/` wird über den Repo-Pfad gelesen. Ein Test prüft, dass jede Datei im Ordner ein Urteil hat.
   - Abgedeckte Fälle: 3010 und 3997 mit Daten als Erfolg, 9942 als `IngLoginRejected` und `WrongPassword`, 9xxx bei `init` mit Codes, drei 502-Formen, 400, 503, 404 und 500.
   - Zusätzlich: 9xxx bei `end`, fehlende `stage`, Konto ohne HKCAZ, Rumpf der Anfragen, Zeitlimit und nicht erreichbarer Dienst.
2. Keine Secrets an den Client:
   - `src/Tests/SettingsSecretsTests.fs`: ING-Kennung und PIN liegen in den gespeicherten Settings. Die Antwort von `readSettingsForClient` enthält sie nicht, die Sicht meldet `HasUser` und `HasPin`.
   - `src/Tests/IngSettingsTests.fs`, „Ablehnung und 502 tragen weder PIN noch Rumpf des Dienstes“: 9942, 9xxx und drei 502-Formen, mit Marker im Rumpf.
3. `src/Tests/StructureGuardTests.fs` `productIdGuardTests`: kein Quelltext in `src/Server` oder `src/Shared` nennt die Produktnummer außerhalb von Kommentaren. Der Gegenbeweis nutzt ein Umgebungs-Lesen und einen Bezeichner.
4. `IngSettingsTests`, „Eine 9942 steht mit Endpunkt und Codes im Log …“: in `testSequencedGroup TestGroups.InMemoryDb`, das Log über `Console.SetError` umgeleitet, ohne Kennung, PIN und IBAN.
5. `IngSettingsTests` Validierung, je Regel ein Fall:
   - PIN mit 4 und 65 Zeichen abgelehnt, 5 und 64 gehen.
   - leere Kennung, drei Konten, doppelte IBAN, unbekannte IBAN, Konto ohne HKCAZ.
   - Comdirect-Importkonto als Ziel, gleiches YNAB-Ziel, Konto ohne Kassenbuch-Konto, keine Guid, fehlender Stichtag.
   - mehrere Fehler zusammen. Ein Stichtag in der Zukunft ist erlaubt.
6. `IngSettingsTests` Sperre:
   - Bei einer 9942-Sperre ruft der Test nicht an (der Fake zählt 0).
   - `saveIngCredentials` hebt sie auf, der nächste Test ruft an.
   - Ein gelungener Test hebt eine `LoginRefused`-Sperre auf.
   - Nach einem Neustart rufen neue Ports auf denselben Settings nicht an.
7. Ohne Dienst: `IngSettingsTests` „Ohne FINTS_SIDECAR_URL …“ und `FintsSidecarContractTests` zu `endpointFrom`. `SidecarConfigured` steht in der Sicht.
8. `IngSettingsTests`, „Ohne Verschlüsselungsschlüssel wird nichts gespeichert und das gemeldet“.
9. `src/Tests/RemotingEndpointNegativeTests.fs`: je eine Zeile für die drei Endpunkte.
10. Fixtures mit `Ing` nachgezogen. `npm run test:scripts`: 361 grün.
    - `scripts/layout-states.mjs` an zwei Stellen. Die Settings-Seite hat `SidecarConfigured: false`.
    - `scripts/ledger-filter-bar.mjs` in `buildSettingsFixture`. Darüber laufen auch `scripts/ledger-selection.test.mjs` und `scripts/ledger-split-cashback.test.mjs`.
    - `scripts/move-money.test.mjs` und `scripts/settings-secrets.test.mjs`.
11. README-Delta: **ING-Einstellungen**, **Verbindungstest ING** und **Sperre nach Anmeldeablehnung** unter Ubiquitous language, **Invariante Ablehnung** unter Aggregates.
12. `VERIFY: PASS`.

**Anschlüsse des Live-Ports** (Test-Doktrin Punkt 3)
- `IngSettings.livePorts` und die drei Endpunkte in `Api.fs` hält `ingWiringGuardTests` in `src/Tests/StructureGuardTests.fs` fest. Der Gegenbeweis hat zehn Ersetzungen.
- Netzwächter: `FintsSidecarClient` und `IngSettings` stehen in `clientModules` (Quelle unter `src/Server/Ing/`), `fints.ing.de` und `budgetbuddy-fints` sind Host-Marker. Die Ableitung zählt `liveEndpoint` und `livePorts` zu den Netzfunktionen, die `*With`-Funktionen nicht.
- Eine Live-Sonde hinter `RUN_INTEGRATION_TESTS` und `ING_PROBE` ist nicht gebaut. Kein Kriterium verlangt sie, und jeder Aufruf ist ein Anmeldeversuch.

**Bewusste Entscheidungen**
- Ein unlesbarer gespeicherter Wert unter `ing_login_block` gilt als keine Sperre. Dazu kommt eine Logzeile ohne Inhalt.
- Nach `bank-timeout` setzt der Verbindungstest keine Sperre, er ist ohnehin eine Handlung von Roman. Dass der automatische Abruf danach nicht wiederholt, gehört zu banking-import-pf5n2.
- `liveMirroredYnabAccounts` fragt das Kassenbuch je gewähltem Konto ab. Das sind höchstens zwei Abfragen.

**Kann-Sammlung banking-import**
- Der README-Bullet **FinTS-Sidecar** nennt `bank-timeout`, die `stage` je Dialog-Rückmeldung und 503, 404 und 500 noch nicht. Er hat den Stand von vor dem Review-Lauf zu banking-import-xhvs8.

Nachtrag Conductor: Der Punkt aus der Kann-Sammlung des Workers (README-Bullet **FinTS-Sidecar** auf dem Stand vor dem Review-Lauf zu banking-import-xhvs8) ist bei der Integration nachgezogen.

Nachtrag Review-Lauf 2026-12-02: Die Entscheidung „Ein unlesbarer gespeicherter Wert unter `ing_login_block` gilt als keine Sperre.“ ist umgedreht (fail closed, 4b84506d): ein unlesbarer Wert sperrt wie Passwort falsch.
