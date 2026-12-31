module SettingsSecretsTests

// Regression infrastructure-s1r95: `getSettings` lieferte YNAB-Token, Comdirect-Secret und
// PIN im Klartext an den Client (das YNAB-Token gibt es seit ynab-sync-km6rx nicht mehr).
// Regression infrastructure-mngfn: dasselbe für Benutzername und Client-ID. Die Serverfälle laufen über Funktionswerte statt über die
// geteilte In-Memory-DB: `RemotingEndpointNegativeTests` verlangt, dass dort keine
// Zugangsdaten stehen.

open Expecto
open Shared.Domain
open Server.Api

let private run (a: Async<'T>) = Async.RunSynchronously a

let private clientSecret = "comdirect-geheimes-secret"
let private password = "geheime-pin-9876"
let private storedConnection = "gespeicherter-verbindungswert-aus-adr-0071"

let private storedClientId = "gespeicherte-client-id-5150"
let private storedUsername = "gespeicherte-zugangsnummer-7788"
// banking-import-jjwms: Kennung und PIN der ING (ADR 0102 Punkt 5).
let private ingUser = "ing-kennung-geheim-3141"
let private ingPin = "ing-pin-geheim-2718"
// banking-import-khyrs: Kennung, PIN und Depotnummer der Consorsbank (ADR 0126).
let private consorsUser = "314159265001"
let private consorsPin = "consors-pin-geheim-1618"
let private consorsDepotNumber = "9900012345"

let private storedSettings =
    [ "comdirect_client_id", storedClientId
      "comdirect_client_secret", clientSecret
      "comdirect_username", storedUsername
      "comdirect_password", password
      "comdirect_account_id", "konto-1"
      Server.BankConnectionStore.connectionSettingKey, storedConnection
      Server.Ing.IngSettings.userSettingKey, ingUser
      Server.Ing.IngSettings.pinSettingKey, ingPin
      Server.Consors.ConsorsDepot.userSettingKey, consorsUser
      Server.Consors.ConsorsDepot.pinSettingKey, consorsPin
      Server.Consors.ConsorsDepot.knownDepotsSettingKey,
      Server.Consors.ConsorsDepot.encodeKnownDepots [ { ListedNumber = consorsDepotNumber; ListedProduct = "Depot" } ] ]

/// Port-Paar auf einem Wörterbuch. `writes` hält Schlüssel, Wert und Verschlüsselungs-Flag fest, `IsEncrypted` die
/// Spalte `encrypted` des letzten Schreibens (banking-import-t76d4). `Get` liefert wie `getSetting` den Klartext.
type private SettingsProbe(initial: (string * string) list) =
    let values = System.Collections.Generic.Dictionary<string, string>()
    let encrypted = System.Collections.Generic.Dictionary<string, bool>()
    do for key, value in initial do values[key] <- value
    member val Writes = ResizeArray<string * string * bool>()
    member _.Get(key: string) =
        async { return (match values.TryGetValue key with | true, v -> Some v | _ -> None) }
    member this.Set (key: string) (value: string) (isEncrypted: bool) =
        async {
            values[key] <- value
            encrypted[key] <- isEncrypted
            this.Writes.Add((key, value, isEncrypted))
        }
    member _.Stored(key: string) = values[key]
    member _.IsEncrypted(key: string) = match encrypted.TryGetValue key with | true, e -> e | _ -> false

let private save (probe: SettingsProbe) credentials =
    saveComdirectCredentialsWith probe.Get probe.Set (fun () -> async.Return ()) credentials |> run

let private formWithoutSecrets : ComdirectSettings =
    { ClientId = storedClientId
      ClientSecret = ""
      Username = "neuer-name"
      Password = ""
      AccountId = Some "konto-1" }

/// Eine leere Consors-Sicht für `toSettingsView`; die echte liest `readSettingsForClient`.
let private consorsView : ConsorsSettingsView =
    { HasUser = false; HasPin = false; Depot = None; LoginBlock = None; TanNeeded = false; SidecarConfigured = false }

let private settingsWithEverything : AppSettings =
    { DefaultAccountId = None
      QuickAddAccountId = None
      Comdirect =
        Some { ClientId = storedClientId
               ClientSecret = clientSecret
               Username = storedUsername
               Password = password
               AccountId = Some "konto-1" }
      Sync = { DaysToFetch = 30; AutoFetchEnabled = true; AutoFetchIntervalMinutes = 360 }
      Ing = { UserId = None; Pin = None; Accounts = []; LoginBlock = None } }

[<Tests>]
let settingsSecretsServerTests =
    testList "Einstellungen: Secrets bleiben auf dem Server" [
        test "Die Antwort an den Client enthält keine Zugangsdaten und nicht den Verbindungswert" {
            let probe = SettingsProbe storedSettings
            let answer = sprintf "%A" (readSettingsForClient probe.Get |> run)
            for secret in [ clientSecret; password; storedClientId; storedUsername; storedConnection; ingUser; ingPin; consorsUser; consorsPin; consorsDepotNumber ] do
                Expect.isFalse (answer.Contains secret) $"'{secret}' darf nicht in der Antwort stehen"
        }

        // ynab-sync-km6rx (Kann-Zeile in ynab-sync-k9r4v): die Karte „Konten“ zeigte die gespeicherten Konten nur mit
        // lesbarem YNAB-Token, ohne Token fehlten beide in der Sicht.
        test "Die Sicht nennt Import-Konto und Konto für Neue Buchung auch ohne jedes Secret" {
            let importAccount = System.Guid.Parse "0195e900-0000-7000-8000-00000000c701"
            let quickAdd = System.Guid.Parse "0195e900-0000-7000-8000-00000000c702"
            let probe =
                SettingsProbe
                    [ Ledger.QueryHandlers.importAccountSettingKey, importAccount.ToString()
                      "ynab_quickadd_account_id", quickAdd.ToString() ]
            let internalSettings = loadAppSettingsFrom probe.Get |> run
            Expect.equal internalSettings.DefaultAccountId (Some (YnabAccountId importAccount)) "Import-Konto intern"
            Expect.equal internalSettings.QuickAddAccountId (Some (YnabAccountId quickAdd)) "Konto für Neue Buchung intern"
            let view = readSettingsForClient probe.Get |> run
            Expect.equal view.DefaultAccountId (Some (YnabAccountId importAccount)) "Import-Konto"
            Expect.equal view.QuickAddAccountId (Some (YnabAccountId quickAdd)) "Konto für Neue Buchung"
            let unreadable = SettingsProbe [ Ledger.QueryHandlers.importAccountSettingKey, "keine-guid" ]
            Expect.isNone (readSettingsForClient unreadable.Get |> run).DefaultAccountId "eine unlesbare Id fehlt"
        }

        test "Die ING-Sicht meldet Kennung und PIN nur als gesetzt" {
            let probe = SettingsProbe storedSettings
            let ing = Expect.wantSome (readSettingsForClient probe.Get |> run).Ing "ING-Sicht"
            Expect.isTrue ing.HasUser "Kennung gesetzt"
            Expect.isTrue ing.HasPin "PIN gesetzt"
            let internalIng = (loadAppSettingsFrom probe.Get |> run).Ing
            Expect.equal (internalIng.UserId, internalIng.Pin) (Some ingUser, Some ingPin) "intern die echten Werte"
        }

        // Review banking-import-jjwms (T1): im Testlauf fehlt `FINTS_SIDECAR_URL`, die ING ist abgeschaltet.
        test "Ohne FinTS-Dienst meldet die ING-Sicht den Dienst als nicht eingerichtet" {
            let probe = SettingsProbe storedSettings
            let ing = Expect.wantSome (readSettingsForClient probe.Get |> run).Ing "ING-Sicht"
            Expect.isFalse ing.SidecarConfigured "kein Dienst"
        }

        // Review banking-import-jjwms (T2): nach der Comdirect-Vorlage unten, je Feld einzeln.
        test "Die ING-Sicht meldet Kennung und PIN einzeln als nicht gesetzt" {
            let flags (settings: IngSettings) =
                let view = Server.Ing.IngSettings.toIngSettingsView false [] settings
                view.HasUser, view.HasPin
            let both = { UserId = Some "kennung"; Pin = Some "pin-12345"; Accounts = []; LoginBlock = None }
            Expect.equal (flags both) (true, true) "beide gesetzt"
            Expect.equal (flags { both with UserId = None }) (false, true) "Kennung fehlt"
            Expect.equal (flags { both with Pin = None }) (true, false) "PIN fehlt"
        }

        // banking-import-khyrs: die Zugangsdaten von Consors stehen auch intern nicht in `AppSettings`.
        test "Die Consors-Sicht meldet Kennung und PIN einzeln nur als gesetzt, dazu Sperre und „TAN nötig“" {
            let viewOf (stored: (string * string) list) =
                let view = readSettingsForClient (SettingsProbe stored).Get |> run
                Expect.wantSome view.Consors "Consors-Sicht"
            let user = Server.Consors.ConsorsDepot.userSettingKey, consorsUser
            let pin = Server.Consors.ConsorsDepot.pinSettingKey, consorsPin
            let flags (view: ConsorsSettingsView) = view.HasUser, view.HasPin
            Expect.equal (flags (viewOf [ user; pin ])) (true, true) "beide gesetzt"
            Expect.equal (flags (viewOf [ user ])) (true, false) "PIN fehlt"
            Expect.equal (flags (viewOf [ pin ])) (false, true) "Kennung fehlt"
            Expect.equal (viewOf []) consorsView "nichts eingerichtet, kein Dienst im Testlauf"
            let since = System.DateTime(2026, 12, 31, 8, 0, 0, System.DateTimeKind.Utc)
            let block = { Kind = WrongPassword; Codes = [ "9942" ]; RejectedAt = since }
            let stopped =
                viewOf
                    [ Server.Consors.ConsorsDepot.tanNeededSettingKey, "true"
                      Server.Consors.ConsorsDepot.loginBlockSettingKey, Server.Ing.FintsSettings.encodeLoginBlock block ]
            Expect.equal (stopped.TanNeeded, stopped.LoginBlock) (true, Some block) "beide Zustände getrennt"
            // Die Schlüssel als Literal: mit den Konstanten fiele ein gemeinsamer Schlüssel nicht auf.
            for key, expected in [ "consors_login_block", (None, Some block); "ing_login_block", (Some block, None) ] do
                let settings = readSettingsForClient (SettingsProbe [ key, Server.Ing.FintsSettings.encodeLoginBlock block ]).Get |> run
                let ingBlock = settings.Ing |> Option.bind (fun ing -> ing.LoginBlock)
                let consorsBlock = settings.Consors |> Option.bind (fun consors -> consors.LoginBlock)
                Expect.equal (ingBlock, consorsBlock) expected $"{key} sperrt nur seine Bank"
        }

        test "Die interne Sicht behält die echten Zugangsdaten für den Comdirect-Import" {
            let probe = SettingsProbe storedSettings
            let settings = loadAppSettingsFrom probe.Get |> run
            let comdirect = Expect.wantSome settings.Comdirect "Comdirect eingerichtet"
            Expect.equal comdirect.ClientSecret clientSecret "Secret"
            Expect.equal comdirect.Password password "PIN"
        }

        test "Die Sicht meldet jedes gesetzte Feld als gesetzt" {
            let client = toSettingsView false [] consorsView settingsWithEverything
            let comdirect = Expect.wantSome client.Comdirect "Comdirect eingerichtet"
            Expect.isTrue comdirect.HasClientId "Client-ID"
            Expect.isTrue comdirect.HasClientSecret "Client-Secret"
            Expect.isTrue comdirect.HasUsername "Benutzername"
            Expect.isTrue comdirect.HasPassword "PIN"
        }

        test "Die Sicht meldet jedes leere Feld einzeln als nicht gesetzt" {
            let comdirectWith change =
                let settings = { settingsWithEverything with Comdirect = settingsWithEverything.Comdirect |> Option.map change }
                Expect.wantSome (toSettingsView false [] consorsView settings).Comdirect "Comdirect eingerichtet"
            let flags (view: ComdirectSettingsView) =
                view.HasClientId, view.HasClientSecret, view.HasUsername, view.HasPassword
            Expect.equal (flags (comdirectWith (fun c -> { c with ClientId = "" }))) (false, true, true, true) "Client-ID"
            Expect.equal (flags (comdirectWith (fun c -> { c with ClientSecret = "" }))) (true, false, true, true) "Client-Secret"
            Expect.equal (flags (comdirectWith (fun c -> { c with Username = "" }))) (true, true, false, true) "Benutzername"
            Expect.equal (flags (comdirectWith (fun c -> { c with Password = "" }))) (true, true, true, false) "PIN"
        }

        test "Ohne Einrichtung liefert die Sicht kein Comdirect und keine Konten" {
            let client = toSettingsView false [] consorsView { settingsWithEverything with DefaultAccountId = None; QuickAddAccountId = None; Comdirect = None }
            Expect.isNone client.DefaultAccountId "Import-Konto"
            Expect.isNone client.QuickAddAccountId "Konto für Neue Buchung"
            Expect.isNone client.Comdirect "Comdirect"
        }

        // Bug banking-import-t76d4: Client-ID und Benutzername lagen im Klartext, Secret und PIN verschlüsselt.
        test "Neue Comdirect-Zugangsdaten liegen alle vier verschlüsselt und lesen sich als Klartext" {
            let probe = SettingsProbe []
            let form : ComdirectSettings =
                { ClientId = "neue-client-id-4242"
                  ClientSecret = "neues-secret-4343"
                  Username = "neue-zugangsnummer-4444"
                  Password = "neue-pin-4545"
                  AccountId = None }
            Expect.isOk (save probe form) "Speichern gelingt"
            for key in [ "comdirect_client_id"; "comdirect_client_secret"; "comdirect_username"; "comdirect_password" ] do
                Expect.isTrue (probe.IsEncrypted key) $"{key} verschlüsselt"
            let comdirect = Expect.wantSome (loadAppSettingsFrom probe.Get |> run).Comdirect "Comdirect eingerichtet"
            Expect.equal comdirect.ClientId form.ClientId "Client-ID als Klartext"
            Expect.equal comdirect.ClientSecret form.ClientSecret "Secret als Klartext"
            Expect.equal comdirect.Username form.Username "Benutzername als Klartext"
            Expect.equal comdirect.Password form.Password "PIN als Klartext"
        }

        test "Speichern ohne Secret-Eingabe ändert die anderen Felder und behält die Secrets" {
            let probe = SettingsProbe storedSettings
            Expect.isOk (save probe formWithoutSecrets) "Speichern gelingt"
            Expect.equal (probe.Stored "comdirect_username") "neuer-name" "Benutzername geändert"
            Expect.equal (probe.Stored "comdirect_client_secret") clientSecret "Secret behalten"
            Expect.equal (probe.Stored "comdirect_password") password "PIN behalten"
            Expect.contains probe.Writes ("comdirect_client_secret", clientSecret, true) "Secret bleibt verschlüsselt"
            Expect.contains probe.Writes ("comdirect_password", password, true) "PIN bleibt verschlüsselt"
        }

        test "Eine neue Eingabe ersetzt nur das eingegebene Secret" {
            let probe = SettingsProbe storedSettings
            Expect.isOk (save probe { formWithoutSecrets with Password = "neue-pin" }) "Speichern gelingt"
            Expect.equal (probe.Stored "comdirect_password") "neue-pin" "PIN ersetzt"
            Expect.equal (probe.Stored "comdirect_client_secret") clientSecret "Secret behalten"
        }

        test "Ohne gespeichertes Secret bleibt die leere Eingabe ein Validierungsfehler und schreibt nichts" {
            let probe = SettingsProbe []
            Expect.isError (save probe formWithoutSecrets) "Validierungsfehler"
            Expect.isEmpty probe.Writes "nichts gespeichert"
        }

        // Bug infrastructure-mngfn: der Client kennt Username und ClientId nicht mehr und schickt
        // sie ohne neue Eingabe leer. Sie dürfen dann nicht verloren gehen.
        test "Leere Felder für Benutzername und Client-ID behalten die gespeicherten Werte" {
            let probe = SettingsProbe storedSettings
            let result = save probe { formWithoutSecrets with ClientId = ""; Username = "" }
            Expect.isOk result "Speichern gelingt"
            Expect.equal (probe.Stored "comdirect_client_id") storedClientId "Client-ID behalten"
            Expect.equal (probe.Stored "comdirect_username") storedUsername "Benutzername behalten"
        }

        test "Ein neuer Wert ersetzt Benutzername und Client-ID" {
            let probe = SettingsProbe storedSettings
            let result = save probe { formWithoutSecrets with ClientId = "neue-client-id"; Username = "neuer-name" }
            Expect.isOk result "Speichern gelingt"
            Expect.equal (probe.Stored "comdirect_client_id") "neue-client-id" "Client-ID ersetzt"
            Expect.equal (probe.Stored "comdirect_username") "neuer-name" "Benutzername ersetzt"
        }

        test "Ein Formular ohne jede Eingabe trennt die Bankverbindung nicht" {
            let probe = SettingsProbe storedSettings
            let disconnects = ref 0
            let form = { formWithoutSecrets with ClientId = ""; Username = "" }
            let result =
                saveComdirectCredentialsWith probe.Get probe.Set (fun () -> async { disconnects.Value <- disconnects.Value + 1 }) form
                |> run
            Expect.isOk result "Speichern gelingt"
            Expect.equal disconnects.Value 0 "nichts geändert, also nichts getrennt"
        }

        test "Ohne gespeicherten Benutzernamen bleibt das leere Feld ein Validierungsfehler" {
            let probe = SettingsProbe (storedSettings |> List.filter (fun (key, _) -> key <> "comdirect_username"))
            Expect.isError (save probe { formWithoutSecrets with Username = "" }) "Validierungsfehler"
            Expect.isEmpty probe.Writes "nichts gespeichert"
        }

        test "Ohne gespeicherte Client-ID bleibt das leere Feld ein Validierungsfehler" {
            let probe = SettingsProbe (storedSettings |> List.filter (fun (key, _) -> key <> "comdirect_client_id"))
            Expect.isError (save probe { formWithoutSecrets with ClientId = "" }) "Validierungsfehler"
            Expect.isEmpty probe.Writes "nichts gespeichert"
        }

        // Bug infrastructure-mngfn: `loadAppSettingsFrom` fing jede Ausnahme und meldete leere
        // Einstellungen, ein Datenbankfehler sah aus wie "nichts gesetzt".
        test "Ein Lesefehler erreicht den Aufrufer als Fehler" {
            let probe = SettingsProbe storedSettings
            let failing key =
                if key = "comdirect_password" then raise (System.InvalidOperationException "Datenbank nicht lesbar")
                else probe.Get key
            Expect.throwsT<System.InvalidOperationException>
                (fun () -> loadAppSettingsFrom failing |> run |> ignore)
                "loadAppSettingsFrom"
            Expect.throwsT<System.InvalidOperationException>
                (fun () -> readSettingsForClient failing |> run |> ignore)
                "readSettingsForClient"
        }
    ]

// ---------------- Client ----------------

open Types
open Components.Settings.Types

let private updateSettings msg model =
    let updated, _ = Components.Settings.State.update msg model
    updated

let private view : AppSettingsView =
    { DefaultAccountId = None
      QuickAddAccountId = None
      Comdirect =
        Some { HasClientId = true
               HasClientSecret = true
               HasUsername = true
               HasPassword = true
               AccountId = Some "konto-1" }
      Sync = { DaysToFetch = 30; AutoFetchEnabled = true; AutoFetchIntervalMinutes = 360 }; Ing = None; Consors = None }

let private loaded settings =
    let model, _ = Components.Settings.State.init ()
    updateSettings (SettingsLoaded (Ok settings)) model

[<Tests>]
let settingsSecretsClientTests =
    testList "Einstellungen: Formular mit gesetzten Secrets" [
        test "Gesetzte Zugangsdaten sind keine Pflichtfelder" {
            let required = comdirectRequiredFields (loaded view) |> List.map fst
            Expect.equal required [ "Konto-ID" ] "nur die Konto-ID"
        }

        test "Ohne Einrichtung bleiben alle Zugangsdaten Pflichtfelder" {
            let empty = loaded { view with DefaultAccountId = None; QuickAddAccountId = None; Comdirect = None }
            let required = comdirectRequiredFields empty |> List.map fst
            Expect.equal required [ "Client-ID"; "Client-Secret"; "Benutzername"; "PIN"; "Konto-ID" ] "alle Felder"
        }

        test "Nach dem Speichern merkt sich der Client nur, dass die Zugangsdaten gesetzt sind" {
            let model =
                { loaded { view with Comdirect = None } with
                    ComdirectClientIdInput = "neue-client-id"
                    ComdirectClientSecretInput = "neues-secret"
                    ComdirectUsernameInput = "neuer-name"
                    ComdirectPasswordInput = "neue-pin" }
            let updated = updateSettings (ComdirectCredentialsSaved (comdirectCredentialsFromForm model, Ok ())) model
            Expect.equal updated.ComdirectPasswordInput "" "PIN-Eingabe geleert"
            Expect.equal updated.ComdirectClientSecretInput "" "Secret-Eingabe geleert"
            Expect.equal updated.ComdirectClientIdInput "" "Client-ID-Eingabe geleert"
            Expect.equal updated.ComdirectUsernameInput "" "Benutzername-Eingabe geleert"
            Expect.isTrue (comdirectPasswordIsSet updated) "PIN gesetzt"
            Expect.isTrue (comdirectClientSecretIsSet updated) "Secret gesetzt"
            Expect.isTrue (comdirectClientIdIsSet updated) "Client-ID gesetzt"
            Expect.isTrue (comdirectUsernameIsSet updated) "Benutzername gesetzt"
        }

        // Bug infrastructure-mngfn: `CancelEditing` ließ die Eingaben stehen. Der verworfene
        // Entwurf ging beim nächsten Speichern mit und überschrieb das gesetzte Secret.
        test "Ein abgebrochener Comdirect-Entwurf überschreibt beim nächsten Speichern nichts" {
            let draft =
                { loaded view with
                    EditingSection = Some ComdirectSection
                    ComdirectClientIdInput = "entwurf-client-id"
                    ComdirectClientSecretInput = "entwurf-secret"
                    ComdirectUsernameInput = "entwurf-name"
                    ComdirectPasswordInput = "entwurf-pin" }
            let reopened = draft |> updateSettings CancelEditing |> updateSettings (StartEditing ComdirectSection)
            let probe = SettingsProbe storedSettings
            Expect.isOk (save probe (comdirectCredentialsFromForm reopened)) "Speichern gelingt"
            Expect.equal (probe.Stored "comdirect_client_id") storedClientId "Client-ID unverändert"
            Expect.equal (probe.Stored "comdirect_client_secret") clientSecret "Secret unverändert"
            Expect.equal (probe.Stored "comdirect_username") storedUsername "Benutzername unverändert"
            Expect.equal (probe.Stored "comdirect_password") password "PIN unverändert"
        }
    ]

// banking-import-t4raw (ADR 0093 Punkt 9): Schalter und Intervall des automatischen Abrufs als Zustand in `settings`.
[<Tests>]
let autoFetchSettingsTests =
    testList "Einstellungen: automatisch abrufen" [
        test "gespeicherte Einstellungen ohne die neuen Schlüssel laden an und 360 Minuten" {
            let probe = SettingsProbe [ "sync_days_to_fetch", "14" ]
            let sync = (readSettingsForClient probe.Get |> run).Sync
            Expect.equal sync { DaysToFetch = 14; AutoFetchEnabled = true; AutoFetchIntervalMinutes = 360 } "Vorgaben"
        }

        test "gespeichert, kommen Schalter und Intervall unverschlüsselt und ohne Secrets in getSettings zurück" {
            let probe = SettingsProbe storedSettings
            let saved = { DaysToFetch = 21; AutoFetchEnabled = false; AutoFetchIntervalMinutes = 120 }
            Expect.equal (saveSyncSettingsWith probe.Set saved |> run) (Ok ()) "gespeichert"
            Expect.isTrue (probe.Writes |> Seq.forall (fun (_, _, encrypted) -> not encrypted)) "kein Secret"
            let view = readSettingsForClient probe.Get |> run
            Expect.equal view.Sync saved "wie gespeichert"
            let answer = sprintf "%A" view
            for secret in [ clientSecret; password ] do
                Expect.isFalse (answer.Contains secret) $"'{secret}' darf nicht in der Antwort stehen"
        }

        // Review-Fund zu banking-import-t4raw: ein gespeicherter Wert außerhalb ging ungeprüft an den Zeitplan,
        // „5“ hätte alle 5 Minuten abgerufen.
        test "ein gespeichertes Intervall außerhalb von 60 bis 1440 Minuten gilt als Grenze, ein unlesbares als Vorgabe" {
            for stored, expected in [ "5", 60; "59", 60; "60", 60; "1440", 1440; "1441", 1440; "abc", 360 ] do
                let probe = SettingsProbe [ "sync_auto_fetch_interval_minutes", stored ]
                let settings = loadAppSettingsFrom probe.Get |> run
                Expect.equal settings.Sync.AutoFetchIntervalMinutes expected $"gespeichert {stored}"
        }

        test "ein ungültiges gespeichertes Intervall kommt mit einer Zeile fürs Log zurück, ein gültiges ohne" {
            for stored in [ Some "5"; Some "1441"; Some "abc" ] do
                let _, warning = autoFetchIntervalFromStored stored
                Expect.isSome warning $"%A{stored}"
            for stored in [ None; Some "60"; Some "360"; Some "1440" ] do
                let _, warning = autoFetchIntervalFromStored stored
                Expect.isNone warning $"%A{stored}"
        }

        // banking-import-w70sb: ein unlesbarer Wert unter `sync_days_to_fetch` oder `sync_auto_fetch_enabled` galt still als
        // Vorgabe (query-safety.md: kein stiller Default).
        test "unlesbare Tage und Schalter gelten als Vorgabe und kommen mit einer Zeile fürs Log ohne den Wert zurück" {
            let days, daysWarning = daysToFetchFromStored (Some "abc")
            Expect.equal days 30 "Vorgabe 30 Tage"
            match daysWarning with
            | Some line ->
                Expect.stringContains line "sync_days_to_fetch" "nennt den Schlüssel"
                Expect.isFalse (line.Contains "abc") "ohne den Wert"
            | None -> failtest "Logzeile erwartet"
            let enabled, enabledWarning = autoFetchEnabledFromStored (Some "vielleicht")
            Expect.equal enabled defaultAutoFetchEnabled "Vorgabe des Schalters"
            match enabledWarning with
            | Some line ->
                Expect.stringContains line "sync_auto_fetch_enabled" "nennt den Schlüssel"
                Expect.isFalse (line.Contains "vielleicht") "ohne den Wert"
            | None -> failtest "Logzeile erwartet"
        }

        test "fehlende Tage und Schalter gelten still als Vorgabe, lesbare ohne Logzeile" {
            Expect.equal (daysToFetchFromStored None) (30, None) "ohne Schlüssel still"
            Expect.equal (autoFetchEnabledFromStored None) (defaultAutoFetchEnabled, None) "ohne Schlüssel still"
            Expect.equal (daysToFetchFromStored (Some "14")) (14, None) "lesbar"
            Expect.equal (autoFetchEnabledFromStored (Some "false")) (false, None) "lesbar"
        }

        test "ein unlesbarer Wert unter den Abruf-Einstellungen lädt die Vorgaben" {
            let probe = SettingsProbe [ "sync_days_to_fetch", "abc"; "sync_auto_fetch_enabled", "vielleicht" ]
            let sync = (loadAppSettingsFrom probe.Get |> run).Sync
            Expect.equal (sync.DaysToFetch, sync.AutoFetchEnabled) (30, defaultAutoFetchEnabled) "Vorgaben"
        }

        test "ein abgelehntes Intervall schreibt nichts" {
            let probe = SettingsProbe []
            let result = saveSyncSettingsWith probe.Set { DaysToFetch = 21; AutoFetchEnabled = true; AutoFetchIntervalMinutes = 1441 } |> run
            Expect.isError result "abgelehnt"
            Expect.isEmpty probe.Writes "nichts geschrieben"
        }
    ]

// banking-import-w70sb (Review): `loadAppSettingsFrom` schreibt die Warnungen zu unlesbaren Abruf-Einstellungen per
// `eprintfn`; bisher belegte kein Test, dass die Zeilen das Server-Log erreichen.
[<Tests>]
let syncSettingsServerLogTests =
    testList "Abruf-Einstellungen: unlesbare Werte im Server-Log" [
        test "unlesbare Tage und ein unlesbarer Schalter stehen beim Laden im Server-Log" {
            let probe = SettingsProbe [ "sync_days_to_fetch", "abc"; "sync_auto_fetch_enabled", "vielleicht" ]
            let _, log = Tests.ServerLog.capture (fun () -> loadAppSettingsFrom probe.Get |> run)
            Expect.stringContains log "sync_days_to_fetch" "Warnung zu den Tagen"
            Expect.stringContains log "sync_auto_fetch_enabled" "Warnung zum Schalter"
        }
    ]

// ---------------- Bestand beim Serverstart (banking-import-t76d4) ----------------

/// Settings-Tabelle als Wörterbuch: Schlüssel auf Wert und Spalte `encrypted`. „Verschlüsseln“ setzt ein Präfix,
/// damit der Test den Klartext hinter dem verschlüsselten Wert wiederfindet.
type private StoredIdentityProbe(initial: (string * string * bool) list, encrypt: string -> Result<string, string>) =
    let rows = System.Collections.Generic.Dictionary<string, string * bool>()
    do for key, value, isEncrypted in initial do rows[key] <- (value, isEncrypted)
    member val Writes = ResizeArray<string>()
    member val Logs = ResizeArray<string>()
    member this.Ports : Persistence.Settings.PlainSettingEncryptionPorts =
        { ReadPlain = fun key ->
            async { return (match rows.TryGetValue key with | true, (v, false) -> Some v | _ -> None) }
          WriteEncrypted = fun key plain cipher ->
            async {
                match rows.TryGetValue key with
                | true, (v, false) when v = plain ->
                    rows[key] <- (cipher, true)
                    this.Writes.Add key
                | _ -> ()
            }
          Encrypt = encrypt
          Log = fun line -> this.Logs.Add line }
    member _.Row(key: string) = rows[key]

let private fakeEncrypt (plain: string) : Result<string, string> = Ok ("verschlüsselt:" + plain)
let private decryptFake (cipher: string) = cipher.Substring("verschlüsselt:".Length)

let private encryptStored (probe: StoredIdentityProbe) =
    Persistence.Settings.encryptPlainSettingsWith probe.Ports Persistence.Settings.comdirectIdentityKeys |> run

[<Tests>]
let storedComdirectIdentityTests =
    testList "Comdirect-Kennung im Bestand wird beim Start verschlüsselt" [
        test "Unverschlüsselte Client-ID und Benutzername werden verschlüsselt, der Klartext bleibt" {
            let probe =
                StoredIdentityProbe(
                    [ "comdirect_client_id", storedClientId, false
                      "comdirect_username", storedUsername, false
                      "comdirect_client_secret", "verschlüsselt:" + clientSecret, true ],
                    fakeEncrypt)
            encryptStored probe
            let clientIdValue, clientIdEncrypted = probe.Row "comdirect_client_id"
            let usernameValue, usernameEncrypted = probe.Row "comdirect_username"
            Expect.isTrue clientIdEncrypted "Client-ID verschlüsselt"
            Expect.isTrue usernameEncrypted "Benutzername verschlüsselt"
            Expect.equal (decryptFake clientIdValue) storedClientId "Client-ID unverändert"
            Expect.equal (decryptFake usernameValue) storedUsername "Benutzername unverändert"
            Expect.equal (probe.Row "comdirect_client_secret") ("verschlüsselt:" + clientSecret, true) "Secret unberührt"
            Expect.isEmpty probe.Logs "keine Warnung"
        }

        test "Ein zweiter Lauf schreibt nichts" {
            let probe =
                StoredIdentityProbe(
                    [ "comdirect_client_id", storedClientId, false
                      "comdirect_username", storedUsername, false ],
                    fakeEncrypt)
            encryptStored probe
            let afterFirst = probe.Writes.Count
            let rowsAfterFirst = probe.Row "comdirect_client_id", probe.Row "comdirect_username"
            encryptStored probe
            Expect.equal afterFirst 2 "erster Lauf schreibt beide"
            Expect.equal probe.Writes.Count afterFirst "zweiter Lauf schreibt nichts"
            Expect.equal (probe.Row "comdirect_client_id", probe.Row "comdirect_username") rowsAfterFirst "Werte unverändert"
        }

        test "Ein schon verschlüsselter Wert bleibt unberührt" {
            let probe =
                StoredIdentityProbe(
                    [ "comdirect_client_id", "verschlüsselt:" + storedClientId, true
                      "comdirect_username", storedUsername, false ],
                    fakeEncrypt)
            encryptStored probe
            Expect.equal (List.ofSeq probe.Writes) [ "comdirect_username" ] "nur der Benutzername"
            Expect.equal (probe.Row "comdirect_client_id") ("verschlüsselt:" + storedClientId, true) "Client-ID unberührt"
        }

        test "Ohne Schlüssel bleiben beide Werte, eine Logzeile ohne Wert, kein Wurf" {
            let probe =
                StoredIdentityProbe(
                    [ "comdirect_client_id", storedClientId, false
                      "comdirect_username", storedUsername, false ],
                    (fun _ -> Error "kein Schlüssel"))
            encryptStored probe
            Expect.equal (probe.Row "comdirect_client_id") (storedClientId, false) "Client-ID bleibt"
            Expect.equal (probe.Row "comdirect_username") (storedUsername, false) "Benutzername bleibt"
            Expect.isEmpty probe.Writes "nichts geschrieben"
            Expect.equal probe.Logs.Count 1 "genau eine Logzeile"
            let line = probe.Logs[0]
            Expect.isFalse (line.Contains storedClientId) "Logzeile ohne Client-ID"
            Expect.isFalse (line.Contains storedUsername) "Logzeile ohne Benutzername"
        }

        test "Ein Lesefehler wirft nicht und nennt keinen Wert" {
            let probe = StoredIdentityProbe([ "comdirect_username", storedUsername, false ], fakeEncrypt)
            let failing =
                { probe.Ports with
                    ReadPlain = fun _ -> async { return raise (System.InvalidOperationException "Datenbank nicht lesbar") } }
            Persistence.Settings.encryptPlainSettingsWith failing Persistence.Settings.comdirectIdentityKeys |> run
            Expect.equal probe.Logs.Count 1 "genau eine Logzeile"
            Expect.isFalse (probe.Logs[0].Contains storedUsername) "Logzeile ohne Wert"
        }

        test "Ohne gespeicherte Kennung passiert nichts" {
            let probe = StoredIdentityProbe([], fakeEncrypt)
            encryptStored probe
            Expect.isEmpty probe.Writes "nichts geschrieben"
            Expect.isEmpty probe.Logs "keine Logzeile"
        }
    ]

// Die Ports auf der Settings-Tabelle (`livePlainSettingEncryptionPorts`) schreiben in die geteilte In-Memory-DB, jeder
// Testfall mit eigenem Schlüssel. Die Umgebung ist eingespeist, der Testlauf stellt sie nicht um.
let private withDatabase (test: unit -> unit) = fun () ->
    Persistence.initializeDatabase ()
    test ()

let private freshIdentityKey () = $"test_comdirect_kennung_{System.Guid.NewGuid():N}"

[<Tests>]
let storedComdirectIdentityLiveTests =
    // Geteilt: die In-Memory-DB (Tabelle `settings`, siehe `TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Comdirect-Kennung im Bestand: Ports auf der Settings-Tabelle" [
        testCase "Mit Schlüssel liegt der Wert danach verschlüsselt und liest sich als derselbe Klartext" <| withDatabase (fun () ->
            let key = freshIdentityKey ()
            Persistence.Settings.setSetting key storedUsername false |> run
            let ports = Persistence.Settings.livePlainSettingEncryptionPorts (fun _ -> "gesetzt")
            Persistence.Settings.encryptPlainSettingsWith ports [ key ] |> run
            Expect.equal (Persistence.Settings.readEncryptedSetting key |> run) (Persistence.Settings.SettingDecrypted storedUsername) "verschlüsselt, Klartext gleich"
            Persistence.Settings.encryptPlainSettingsWith ports [ key ] |> run
            Expect.equal (Persistence.Settings.readEncryptedSetting key |> run) (Persistence.Settings.SettingDecrypted storedUsername) "zweiter Lauf ändert nichts"
            Persistence.Settings.deleteSetting key |> run)

        testCase "Ohne Schlüssel bleibt der Wert im Klartext" <| withDatabase (fun () ->
            let key = freshIdentityKey ()
            Persistence.Settings.setSetting key storedUsername false |> run
            let ports = Persistence.Settings.livePlainSettingEncryptionPorts (fun _ -> null)
            Persistence.Settings.encryptPlainSettingsWith { ports with Log = ignore } [ key ] |> run
            Expect.equal (Persistence.Settings.getPlainOn (Persistence.getConnection ()) key) (Some storedUsername) "Klartext bleibt"
            Persistence.Settings.deleteSetting key |> run)
    ]

// ynab-sync-km6rx (ADR 0119 Punkt 4): YNAB-Token und Standard-Budget werden beim Start einmal gelöscht, hinter einer
// Marke. Eigene Datenbank je Fall (`Data Source=:memory:`), damit die geteilte In-Memory-DB unberührt bleibt.
[<Tests>]
let ynabSecretsRemovalTests =
    let valueOf (conn: Microsoft.Data.Sqlite.SqliteConnection) (key: string) : string option =
        use cmd = new Microsoft.Data.Sqlite.SqliteCommand("SELECT value FROM settings WHERE key = @key", conn)
        cmd.Parameters.AddWithValue("@key", key) |> ignore
        match cmd.ExecuteScalar() with
        | :? string as value -> Some value
        | _ -> None
    let store (conn: Microsoft.Data.Sqlite.SqliteConnection) (key: string) (value: string) =
        use cmd =
            new Microsoft.Data.Sqlite.SqliteCommand(
                "INSERT OR REPLACE INTO settings (key, value, encrypted, updated_at) VALUES (@key, @value, 0, '2026-12-19T00:00:00Z')",
                conn)
        cmd.Parameters.AddWithValue("@key", key) |> ignore
        cmd.Parameters.AddWithValue("@value", value) |> ignore
        cmd.ExecuteNonQuery() |> ignore
    let at = System.DateTime(2026, 12, 19, 8, 0, 0, System.DateTimeKind.Utc)
    testList "Einstellungen: YNAB-Token und Standard-Budget beim Start löschen" [
        test "Der erste Start löscht Token und Budget-Id, die übrigen Einstellungen bleiben" {
            use conn = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:")
            Persistence.initializeDatabaseOn conn
            store conn "ynab_token" "token-kuenstlich"
            store conn "ynab_default_budget_id" "budget-kuenstlich"
            store conn "ynab_quickadd_account_id" "0195e900-0000-7000-8000-00000000c702"
            Expect.isTrue (Persistence.Settings.removeYnabSecretsOn conn at) "gelöscht"
            Expect.isNone (valueOf conn "ynab_token") "Token weg"
            Expect.isNone (valueOf conn "ynab_default_budget_id") "Budget-Id weg"
            Expect.isSome (valueOf conn "ynab_quickadd_account_id") "Konto für Neue Buchung bleibt"
        }

        test "Ein zweiter Start ändert nichts: die Marke steht" {
            use conn = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:")
            Persistence.initializeDatabaseOn conn
            store conn "ynab_token" "token-kuenstlich"
            Expect.isTrue (Persistence.Settings.removeYnabSecretsOn conn at) "erster Start"
            // Ein Wert unter dem Schlüssel nach dem ersten Lauf zeigt, ob der zweite Lauf noch einmal löscht.
            store conn "ynab_token" "danach-geschrieben"
            Expect.isFalse (Persistence.Settings.removeYnabSecretsOn conn (at.AddDays 1.0)) "zweiter Start ohne Lauf"
            Expect.equal (valueOf conn "ynab_token") (Some "danach-geschrieben") "nichts gelöscht"
        }

        test "Ohne Token und Budget-Id setzt der erste Start trotzdem die Marke" {
            use conn = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:")
            Persistence.initializeDatabaseOn conn
            Expect.isTrue (Persistence.Settings.removeYnabSecretsOn conn at) "erster Start"
            store conn "ynab_default_budget_id" "danach-geschrieben"
            Expect.isFalse (Persistence.Settings.removeYnabSecretsOn conn at) "zweiter Start"
            Expect.isSome (valueOf conn "ynab_default_budget_id") "bleibt"
        }
    ]

// ynab-sync-h9s8f (ADR 0119): die Einstellung „ohne YNAB seit“ (`without_ynab_since`) wird beim Start einmal gelöscht,
// hinter einer eigenen Marke. Keine Stelle liest sie mehr.
[<Tests>]
let withoutYnabSinceRemovalTests =
    let valueOf (conn: Microsoft.Data.Sqlite.SqliteConnection) (key: string) : string option =
        use cmd = new Microsoft.Data.Sqlite.SqliteCommand("SELECT value FROM settings WHERE key = @key", conn)
        cmd.Parameters.AddWithValue("@key", key) |> ignore
        match cmd.ExecuteScalar() with
        | :? string as value -> Some value
        | _ -> None
    let store (conn: Microsoft.Data.Sqlite.SqliteConnection) (key: string) (value: string) =
        use cmd =
            new Microsoft.Data.Sqlite.SqliteCommand(
                "INSERT OR REPLACE INTO settings (key, value, encrypted, updated_at) VALUES (@key, @value, 0, '2026-12-20T00:00:00Z')",
                conn)
        cmd.Parameters.AddWithValue("@key", key) |> ignore
        cmd.Parameters.AddWithValue("@value", value) |> ignore
        cmd.ExecuteNonQuery() |> ignore
    let at = System.DateTime(2026, 12, 20, 8, 0, 0, System.DateTimeKind.Utc)
    testList "Einstellungen: „ohne YNAB seit“ beim Start löschen" [
        test "Der erste Start löscht without_ynab_since, die übrigen Einstellungen bleiben" {
            use conn = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:")
            Persistence.initializeDatabaseOn conn
            store conn "without_ynab_since" "2026-12-14T09:00:00.0000000Z"
            store conn "ynab_quickadd_account_id" "0195e900-0000-7000-8000-00000000c702"
            Expect.isTrue (Persistence.Settings.removeWithoutYnabSinceOn conn at) "gelöscht"
            Expect.isNone (valueOf conn "without_ynab_since") "„ohne YNAB seit“ weg"
            Expect.isSome (valueOf conn "ynab_quickadd_account_id") "Konto für Neue Buchung bleibt"
        }

        test "Ein zweiter Start ändert nichts: die Marke steht" {
            use conn = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:")
            Persistence.initializeDatabaseOn conn
            store conn "without_ynab_since" "2026-12-14T09:00:00.0000000Z"
            Expect.isTrue (Persistence.Settings.removeWithoutYnabSinceOn conn at) "erster Start"
            // Ein Wert unter dem Schlüssel nach dem ersten Lauf zeigt, ob der zweite Lauf noch einmal löscht.
            store conn "without_ynab_since" "danach-geschrieben"
            Expect.isFalse (Persistence.Settings.removeWithoutYnabSinceOn conn (at.AddDays 1.0)) "zweiter Start ohne Lauf"
            Expect.equal (valueOf conn "without_ynab_since") (Some "danach-geschrieben") "nichts gelöscht"
        }

        test "Die Marke ist unabhängig vom Löschen von Token und Budget-Id" {
            use conn = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:")
            Persistence.initializeDatabaseOn conn
            store conn "without_ynab_since" "2026-12-14T09:00:00.0000000Z"
            // Token und Budget-Id waren auf der Produktion schon gelöscht (ynab-sync-km6rx), die Marke steht also.
            Expect.isTrue (Persistence.Settings.removeYnabSecretsOn conn at) "Token-Lauf"
            Expect.isSome (valueOf conn "without_ynab_since") "der Token-Lauf lässt sie stehen"
            Expect.isTrue (Persistence.Settings.removeWithoutYnabSinceOn conn at) "eigener Lauf trotz Token-Marke"
            Expect.isNone (valueOf conn "without_ynab_since") "weg"
        }

        // ledger-p2hd0: die Flag-Farbe für „Lena fragen“ hinter eigener Marke, nach demselben Muster.
        test "Der erste Start löscht lena_flag_color einmal, die übrigen Einstellungen bleiben, die Marke hält den zweiten ab" {
            use conn = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:")
            Persistence.initializeDatabaseOn conn
            store conn "lena_flag_color" "purple"
            store conn "ynab_quickadd_account_id" "0195e900-0000-7000-8000-00000000c702"
            Expect.isTrue (Persistence.Settings.removeWithoutYnabSinceOn conn at) "die ältere Marke steht schon"
            Expect.isTrue (Persistence.Settings.removeLenaFlagColorOn conn at) "erster Start"
            Expect.isNone (valueOf conn "lena_flag_color") "Farbe weg"
            Expect.isSome (valueOf conn "ynab_quickadd_account_id") "Konto für Neue Buchung bleibt"
            store conn "lena_flag_color" "danach-geschrieben"
            Expect.isFalse (Persistence.Settings.removeLenaFlagColorOn conn (at.AddDays 1.0)) "zweiter Start ohne Lauf"
            Expect.equal (valueOf conn "lena_flag_color") (Some "danach-geschrieben") "nichts gelöscht"
        }
    ]
