module Server.Api

open System
open Fable.Remoting.Server
open Fable.Remoting.Giraffe
open Shared.Api
open Shared.Domain
open Persistence
open Server.YnabClient
open Server.ComdirectClient
open Server.ComdirectAuthSession
open Server.RulesEngine
open Server.Validation
open Server.SyncSessionManager
open Server.DuplicateDetection

module RuleCommands = Server.Rules.CommandHandlers

// ============================================
// Helper Functions
// ============================================

/// Die Zone Europe/Berlin der laufenden App für die Werte dieses Moduls, die ohne Parameter
/// leben (`ynabApi`, `syncApi`). `Program.fs` bricht schon beim Start ab, wenn sie fehlt.
let private liveBerlinZone =
    lazy
        match Server.ServerConfig.tryResolveBerlinZone () with
        | Ok zone -> zone
        | Error message -> failwith message

/// Der Kalendertag der laufenden App. Der Produktions-Container läuft auf UTC, die Zeitzone des
/// Prozesses ist also kein Berliner Tag (infrastructure-p747v).
let private liveBerlinDay () : DateTime =
    Ledger.Bot.Domain.berlinDayOf liveBerlinZone.Value DateTime.UtcNow

// ============================================
// Settings API Implementation
// ============================================

/// Das gespeicherte Intervall des automatischen Abrufs, begrenzt auf 60 bis 1440 Minuten wie beim Speichern
/// (`validateSyncSettings`). Ohne Schlüssel gilt die Vorgabe. Ein unlesbarer Wert gilt als Vorgabe, einer außerhalb
/// wird auf die Grenze gezogen; beides kommt mit einer Zeile fürs Log zurück, sonst hieße „5“ alle 5 Minuten
/// (Review-Fund zu banking-import-t4raw).
let autoFetchIntervalFromStored (stored: string option) : int * string option =
    match stored with
    | None -> defaultAutoFetchIntervalMinutes, None
    | Some raw ->
        match Int32.TryParse(raw: string) with
        | true, minutes when minutes >= 60 && minutes <= 1440 -> minutes, None
        | true, minutes ->
            let bounded = max 60 (min 1440 minutes)
            bounded, Some $"sync_auto_fetch_interval_minutes {minutes} liegt außerhalb von 60 bis 1440, es gilt {bounded}"
        | false, _ ->
            defaultAutoFetchIntervalMinutes,
            Some $"sync_auto_fetch_interval_minutes ist keine Zahl, es gilt {defaultAutoFetchIntervalMinutes}"

/// Die gespeicherten Tage des Abrufs. Ohne Schlüssel (Bestand) gilt still die Vorgabe 30. Ein unlesbarer Wert gilt
/// ebenfalls als Vorgabe, kommt aber mit einer Zeile fürs Log ohne den Wert zurück (banking-import-w70sb).
let daysToFetchFromStored (stored: string option) : int * string option =
    let fallback = 30
    match stored with
    | None -> fallback, None
    | Some raw ->
        match Int32.TryParse(raw: string) with
        | true, days -> days, None
        | false, _ -> fallback, Some $"sync_days_to_fetch ist keine Zahl, es gilt {fallback}"

/// Der gespeicherte Schalter des automatischen Abrufs. Ohne Schlüssel (Bestand vor banking-import-t4raw) gilt still
/// die Vorgabe, ein unlesbarer Wert ebenfalls, aber mit einer Zeile fürs Log ohne den Wert (banking-import-w70sb).
let autoFetchEnabledFromStored (stored: string option) : bool * string option =
    match stored with
    | None -> defaultAutoFetchEnabled, None
    | Some raw ->
        match Boolean.TryParse(raw: string) with
        | true, enabled -> enabled, None
        | false, _ ->
            let shown = if defaultAutoFetchEnabled then "an" else "aus"
            defaultAutoFetchEnabled, Some $"sync_auto_fetch_enabled ist weder true noch false, es gilt {shown}"

/// Lädt die Einstellungen samt Secrets. Nur für den Server: startSync und der Comdirect-Import
/// brauchen die echten Zugangsdaten. An den Client geht ausschließlich `readSettingsForClient`.
/// Ein Lesefehler läuft zum Aufrufer durch: er darf nicht wie "nichts gesetzt" aussehen.
let loadAppSettingsFrom (getSetting: string -> Async<string option>) : Async<AppSettings> = async {
    // Load all settings from database
    let! ynabToken = getSetting YnabTarget.TokenSettingKey
    let! ynabDefaultBudgetId = getSetting YnabTarget.BudgetSettingKey
    let! ynabDefaultAccountId = getSetting Ledger.QueryHandlers.importAccountSettingKey
    let! ynabQuickAddAccountId = getSetting "ynab_quickadd_account_id"
    let! comdirectClientId = getSetting ComdirectSettingKeys.clientId
    let! comdirectClientSecret = getSetting ComdirectSettingKeys.clientSecret
    let! comdirectUsername = getSetting ComdirectSettingKeys.username
    let! comdirectPassword = getSetting ComdirectSettingKeys.password
    let! comdirectAccountId = getSetting ComdirectSettingKeys.accountId
    let! syncDaysToFetch = getSetting "sync_days_to_fetch"
    let! autoFetchEnabled = getSetting "sync_auto_fetch_enabled"
    let! autoFetchInterval = getSetting "sync_auto_fetch_interval_minutes"

    let ynabSettings =
        match ynabToken with
        | Some token ->
            Some {
                PersonalAccessToken = token
                DefaultBudgetId = ynabDefaultBudgetId |> Option.map YnabBudgetId
                DefaultAccountId = ynabDefaultAccountId |> Option.bind (fun id -> match Guid.TryParse(id: string) with | true, g -> Some (YnabAccountId g) | _ -> None)
                QuickAddAccountId = ynabQuickAddAccountId |> Option.bind (fun id -> match Guid.TryParse(id: string) with | true, g -> Some (YnabAccountId g) | _ -> None)
            }
        | None -> None

    let comdirectSettings =
        match comdirectClientId, comdirectClientSecret, comdirectUsername, comdirectPassword with
        | Some clientId, Some clientSecret, Some username, Some password ->
            Some {
                ClientId = clientId
                ClientSecret = clientSecret
                Username = username
                Password = password
                AccountId = comdirectAccountId
            }
        | _ -> None

    let! ingSettings = Server.Ing.IngSettings.loadIngSettings (eprintfn "%s") getSetting

    let daysToFetch, daysWarning = daysToFetchFromStored syncDaysToFetch
    let autoFetchEnabledValue, enabledWarning = autoFetchEnabledFromStored autoFetchEnabled
    let autoFetchIntervalMinutes, intervalWarning = autoFetchIntervalFromStored autoFetchInterval
    [ daysWarning; enabledWarning; intervalWarning ] |> List.choose id |> List.iter (eprintfn "%s")

    let syncSettings = {
        DaysToFetch = daysToFetch
        AutoFetchEnabled = autoFetchEnabledValue
        AutoFetchIntervalMinutes = autoFetchIntervalMinutes
    }

    return {
        Ynab = ynabSettings
        Comdirect = comdirectSettings
        Sync = syncSettings
        Ing = ingSettings
    }
}

let private loadAppSettings () = loadAppSettingsFrom Persistence.Settings.getSetting

/// Die Sicht für den Client: kein Secret, nur ob es gesetzt ist. `sidecarConfigured`: der Server kennt einen
/// FinTS-Dienst (`FINTS_SIDECAR_URL`), sonst ist die ING abgeschaltet.
let toSettingsView (sidecarConfigured: bool) (settings: AppSettings) : AppSettingsView =
    { Ynab =
        settings.Ynab
        |> Option.map (fun ynab ->
            { HasToken = not (String.IsNullOrEmpty ynab.PersonalAccessToken)
              DefaultBudgetId = ynab.DefaultBudgetId
              DefaultAccountId = ynab.DefaultAccountId
              QuickAddAccountId = ynab.QuickAddAccountId })
      Comdirect =
        settings.Comdirect
        |> Option.map (fun comdirect ->
            { HasClientId = not (String.IsNullOrEmpty comdirect.ClientId)
              HasClientSecret = not (String.IsNullOrEmpty comdirect.ClientSecret)
              HasUsername = not (String.IsNullOrEmpty comdirect.Username)
              HasPassword = not (String.IsNullOrEmpty comdirect.Password)
              AccountId = comdirect.AccountId })
      Sync = settings.Sync
      Ing = Some (Server.Ing.IngSettings.toIngSettingsView sidecarConfigured settings.Ing)
      WithoutYnabSince = None }

/// Die Sicht für den Client samt „ohne YNAB seit“ (ynab-sync-f21nv): ein Wert, der nicht als Zeitpunkt lesbar ist,
/// zeigt sich als `None`, gilt im Server aber trotzdem als gesetzt (`YnabTarget.isWithoutYnab`).
let readSettingsForClient (getSetting: string -> Async<string option>) : Async<AppSettingsView> = async {
    let! settings = loadAppSettingsFrom getSetting
    let! since = getSetting YnabTarget.WithoutYnabSettingKey
    let view = toSettingsView (Server.Ing.FintsSidecarClient.liveEndpoint ()).IsSome settings
    return
        { view with
            WithoutYnabSince =
                since
                |> Option.filter (fun value -> YnabTarget.isWithoutYnab (Some value))
                |> Option.bind LeaveYnab.parseSince }
}

/// Leere Felder bedeuten "alten Wert behalten" (infrastructure-s1r95, infrastructure-mngfn): der
/// Client kennt die gespeicherten Zugangsdaten nicht und schickt sie ohne neue Eingabe leer.
let mergeStoredComdirectCredentials (getSetting: string -> Async<string option>) (credentials: ComdirectSettings) : Async<ComdirectSettings> = async {
    let keepStored key (entered: string) = async {
        if String.IsNullOrWhiteSpace entered then
            let! stored = getSetting key
            return stored |> Option.defaultValue entered
        else
            return entered
    }
    let! clientId = keepStored ComdirectSettingKeys.clientId credentials.ClientId
    let! clientSecret = keepStored ComdirectSettingKeys.clientSecret credentials.ClientSecret
    let! username = keepStored ComdirectSettingKeys.username credentials.Username
    let! password = keepStored ComdirectSettingKeys.password credentials.Password
    return { credentials with ClientId = clientId; ClientSecret = clientSecret; Username = username; Password = password }
}

/// Fester Satz für den Client, wenn Lesen oder Schreiben der Comdirect-Zugangsdaten scheitert. Die Ausnahme steht im
/// Server-Log, nie in der Antwort: ihr Text könnte einen gespeicherten Wert zitieren (Vorbild `IngSettings.storageFailedText`).
let comdirectCredentialsStorageFailedText =
    "Die Comdirect-Zugangsdaten ließen sich nicht lesen oder speichern. Der Grund steht im Server-Log."

/// Speichert die Comdirect-Zugangsdaten. Validiert wird nach dem Zusammenführen mit den
/// gespeicherten Werten: ist nichts gespeichert, bleibt es beim Validierungsfehler. Geänderte
/// Zugangsdaten trennen die Bankverbindung (ADR 0071 Punkt 2), eine andere Konto-Id nicht. Getrennt
/// wird zuerst: lägen die neuen Daten schon, sähe ein zweiter Versuch keine Änderung mehr, und der
/// nächste Start nähme den alten Wert mit den neuen Schlüsseln wieder auf. Alle vier Zugangsdaten liegen verschlüsselt,
/// Client-ID und Benutzername erst seit banking-import-t76d4 (den Bestand verschlüsselt der Serverstart).
let saveComdirectCredentialsWith
    (getSetting: string -> Async<string option>)
    (setSetting: string -> string -> bool -> Async<unit>)
    (disconnect: unit -> Async<unit>)
    (credentials: ComdirectSettings)
    : Async<SettingsResult<unit>> = async {
    try
        let! merged = mergeStoredComdirectCredentials getSetting credentials
        match validateComdirectSettings merged with
        | Error errors -> return Error (SettingsError.ComdirectCredentialsInvalid ("general", String.concat "; " errors))
        | Ok valid ->
            let! storedClientId = getSetting ComdirectSettingKeys.clientId
            let! storedClientSecret = getSetting ComdirectSettingKeys.clientSecret
            let! storedUsername = getSetting ComdirectSettingKeys.username
            let! storedPassword = getSetting ComdirectSettingKeys.password
            let credentialsChanged =
                (storedClientId, storedClientSecret, storedUsername, storedPassword)
                <> (Some valid.ClientId, Some valid.ClientSecret, Some valid.Username, Some valid.Password)

            if credentialsChanged then
                do! disconnect ()
            do! setSetting ComdirectSettingKeys.clientId valid.ClientId true
            do! setSetting ComdirectSettingKeys.clientSecret valid.ClientSecret true
            do! setSetting ComdirectSettingKeys.username valid.Username true
            do! setSetting ComdirectSettingKeys.password valid.Password true
            match valid.AccountId with
            | Some accountId -> do! setSetting ComdirectSettingKeys.accountId accountId false
            | None -> ()
            return Ok ()
    with ex ->
        BankImport.logOperationFailure "Comdirect" "save_comdirect_credentials" ex
        return Error (SettingsError.DatabaseError ("save_comdirect_credentials", comdirectCredentialsStorageFailedText))
}

/// Der gespeicherte YNAB-Token für „Verbindung testen“ (`YnabTarget.tokenWith`). Fehlt er, steht der Grund deutsch auf
/// der Seite (banking-import-vwhfm); läuft BB ohne YNAB, steht dort „BB läuft ohne YNAB.“ (ynab-sync-t62zr). Der Token
/// selbst geht nie an den Client.
let storedYnabToken (getSetting: string -> Async<string option>) : Async<Result<string, SettingsError>> = async {
    match! YnabTarget.tokenWith getSetting with
    | Ok token -> return Ok token
    // Ein fester Satz für die Seite, wie eine Ablehnung der Validierung (`settingsErrorToString`).
    | Error YnabTarget.NoTarget.WithoutYnab -> return Error (SettingsError.DatabaseError ("validation", YnabTarget.WithoutYnabText))
    | Error _ -> return Error (SettingsError.NotConfigured "YNAB-Token")
}

/// „Verbindung testen“ für YNAB ohne Settings und Netz: Token aus `storedYnabToken`, dann die Budgets samt Konten über
/// `getBudgets` und `getBudgetWithAccounts`. Ohne Token oder ohne YNAB kein YNAB-Aufruf.
let testYnabConnectionWith
    (getSetting: string -> Async<string option>)
    (getBudgets: string -> Async<YnabResult<YnabBudget list>>)
    (getBudgetWithAccounts: string -> YnabBudgetId -> Async<YnabResult<YnabBudgetWithAccounts>>)
    : Async<SettingsResult<YnabBudgetWithAccounts list>> = async {
    match! storedYnabToken getSetting with
    | Error error ->
        return Error error
    | Ok token ->
        match! getBudgets token with
        | Error ynabError ->
            return Error (SettingsError.YnabConnectionFailed (0, ynabErrorText ynabError))
        | Ok budgets ->
            // Die Details je Budget nacheinander, best effort: ein Budget, das nicht lädt, fehlt in der Liste.
            let! details = budgets |> List.map (fun budget -> getBudgetWithAccounts token budget.Id) |> Async.Sequential
            return Ok (details |> Array.choose Result.toOption |> List.ofArray)
}

/// Status und Code eines Comdirect-Fehlers aus den Einstellungen ins Server-Log (`bankErrorLogDetail`, nie ein
/// Antwortrumpf). Die Seite bekommt nur den festen Satz (banking-import-zm271).
let private logComdirectSettingsError (operation: string) (error: ComdirectError) : unit =
    eprintfn "Comdirect: %s gescheitert: %s" operation (BankPort.bankErrorLogDetail error)

/// „Ich habe bestätigt“ der Karte Comdirect. `confirmTan` ist der Port für `ComdirectAuthSession.confirmTan`. Nur
/// abgelehnte Zugangsdaten heißen „ungültig“; eine abgelehnte oder abgelaufene TAN ist ein eigener Fehler, ein Fehler
/// auf dem Weg (Netz, Sitzung, Antwort) trägt den Satz der Bank (banking-import-fw53m). Ein `AuthenticationFailed` mit
/// einem Satz von BB selbst (`ownErrorSentences`, etwa „Es läuft keine Anmeldung …“) ist auch ein Fehler auf dem Weg.
let confirmComdirectTanWith (confirmTan: unit -> Async<ComdirectResult<unit>>) : Async<SettingsResult<unit>> = async {
    match! confirmTan () with
    | Ok () -> return Ok ()
    | Error comdirectError ->
        logComdirectSettingsError "confirm_comdirect_tan" comdirectError
        match comdirectError with
        | ComdirectError.AuthenticationFailed detail when BankPort.ownErrorSentences.Contains detail ->
            return Error (SettingsError.ComdirectConnectionTestFailed detail)
        | ComdirectError.InvalidCredentials
        | ComdirectError.AuthenticationFailed _ ->
            return Error (SettingsError.ComdirectCredentialsInvalid ("tan", BankPort.comdirectErrorToString comdirectError))
        | ComdirectError.TanRejected
        | ComdirectError.TanChallengeExpired ->
            return Error SettingsError.ComdirectTanRejected
        | ComdirectError.NetworkError _
        | ComdirectError.SessionExpired
        | ComdirectError.InvalidResponse _ ->
            return Error (SettingsError.ComdirectConnectionTestFailed (BankPort.comdirectErrorToString comdirectError))
}

/// Verbindungstest (ADR 0071 Punkt 2): bei `Connected` liest er die erste Umsatzseite der
/// konfigurierten Konto-Id ohne Challenge (Nachtrag 2026-11-01), sonst startet er als Handlung von
/// Roman eine Push-TAN.
let testComdirectConnectionWith
    (getSetting: string -> Async<string option>)
    (ports: ComdirectAuthSession.ConnectionPorts)
    (now: DateTimeOffset)
    : Async<SettingsResult<ComdirectConnectionTest>> = async {
    do! ComdirectAuthSession.awaitResumeWith ports now
    match ComdirectAuthSession.connectionState ports with
    | BankConnection.Connected _ ->
        let! accountId = getSetting ComdirectSettingKeys.accountId
        match accountId |> Option.filter (String.IsNullOrWhiteSpace >> not) with
        | None ->
            return Error (SettingsError.ComdirectConnectionTestFailed BankImport.missingAccountIdMessage)
        | Some configuredId ->
            match! ComdirectAuthSession.fetchFirstTransactionsPageWith ports now configuredId with
            | Ok _ -> return Ok BankConnectionActive
            | Error comdirectError ->
                logComdirectSettingsError "test_comdirect_connection" comdirectError
                return Error (SettingsError.ComdirectConnectionTestFailed (BankPort.comdirectErrorToString comdirectError))
    | BankConnection.Disconnected
    | BankConnection.ChallengePending _ ->
        // Get Comdirect credentials from settings
        let! clientId = getSetting ComdirectSettingKeys.clientId
        let! clientSecret = getSetting ComdirectSettingKeys.clientSecret
        let! username = getSetting ComdirectSettingKeys.username
        let! password = getSetting ComdirectSettingKeys.password
        let! accountId = getSetting ComdirectSettingKeys.accountId

        match clientId, clientSecret, username, password with
        | Some cid, Some cs, Some un, Some pw ->
            let credentials: ComdirectSettings = {
                ClientId = cid
                ClientSecret = cs
                Username = un
                Password = pw
                AccountId = accountId
            }
            match! ComdirectAuthSession.startChallengeWith ports credentials with
            | Error comdirectError ->
                logComdirectSettingsError "test_comdirect_connection" comdirectError
                return Error (SettingsError.ComdirectConnectionTestFailed (BankPort.comdirectErrorToString comdirectError))
            | Ok challenge ->
                return Ok (TanChallengeStarted challenge.Id)
        | _ ->
            // Die Seite zeigt im Block Bankverbindung „Comdirect-Zugangsdaten nicht gespeichert“.
            return Error (SettingsError.NotConfigured "Comdirect-Zugangsdaten")
}

/// Fester Grund für den Client, wenn das Speichern einer Einstellung an einer Ausnahme scheitert. Die Seite zeigt
/// „Nicht gespeichert: Datenbankfehler beim Speichern: Der Grund steht im Server-Log.“ Der Text der Ausnahme geht
/// nie an den Client: er könnte einen gespeicherten Wert zitieren, etwa das YNAB-Token (ledger-nt03p).
let settingsSaveFailedText = "Der Grund steht im Server-Log."

/// Schreibt die ganze Ausnahme samt Stack ins Server-Log, wie `remotingErrorResult`.
let private logSettingsSaveFailure (operation: string) (ex: exn) : unit =
    eprintfn "[Einstellungen] %s fehlgeschlagen: %O" operation ex

/// Speichert die Sync-Einstellungen nach der Validierung (alle Fehler gesammelt). Die Schlüssel liest
/// `loadAppSettingsFrom` wieder.
let saveSyncSettingsWith (setSetting: string -> string -> bool -> Async<unit>) (settings: SyncSettings) : Async<SettingsResult<unit>> = async {
    match validateSyncSettings settings with
    | Error errors -> return Error (SettingsError.DatabaseError ("validation", String.concat "; " errors))
    | Ok valid ->
        try
            do! setSetting "sync_days_to_fetch" (string valid.DaysToFetch) false
            do! setSetting "sync_auto_fetch_enabled" (if valid.AutoFetchEnabled then "true" else "false") false
            do! setSetting "sync_auto_fetch_interval_minutes" (string valid.AutoFetchIntervalMinutes) false
            return Ok ()
        with ex ->
            logSettingsSaveFailure "save_sync_settings" ex
            return Error (SettingsError.DatabaseError ("save_sync_settings", settingsSaveFailedText))
}

/// Lena-Farbe speichern über den Befehl `save` (live `Ledger.CommandHandlers.saveLenaFlagColor`).
let saveLenaFlagColorWith
    (save: string option -> Async<Result<unit, string>>)
    (color: string option)
    : Async<SettingsResult<unit>> = async {
    try
        match! save color with
        | Ok () -> return Ok ()
        | Error msg -> return Error (SettingsError.DatabaseError ("validation", msg))
    with ex ->
        logSettingsSaveFailure "save_lena_flag_color" ex
        return Error (SettingsError.DatabaseError ("save_lena_flag_color", settingsSaveFailedText))
}

/// YNAB-Token prüfen, gegen YNAB testen (`getBudgets`) und verschlüsselt speichern. Läuft BB ohne YNAB
/// (`withoutYnab`, ynab-sync-t62zr), antwortet es „BB läuft ohne YNAB.“ wie „Verbindung testen“: kein YNAB-Aufruf,
/// nichts gespeichert, denn keine Stelle liest den Token dann noch.
let saveYnabTokenWith
    (withoutYnab: unit -> Async<bool>)
    (getBudgets: string -> Async<YnabResult<'budgets>>)
    (setSetting: string -> string -> bool -> Async<unit>)
    (token: string)
    : Async<SettingsResult<unit>> = async {
    match validateYnabToken token with
    | Error errors -> return Error (SettingsError.YnabTokenInvalid (String.concat "; " errors))
    | Ok validToken ->
        match! withoutYnab () with
        | true -> return Error (SettingsError.DatabaseError ("validation", YnabTarget.WithoutYnabText))
        | false ->
            match! getBudgets validToken with
            | Error ynabError ->
                return Error (SettingsError.YnabConnectionFailed (0, ynabErrorText ynabError))
            | Ok _ ->
                try
                    do! setSetting YnabTarget.TokenSettingKey validToken true
                    return Ok ()
                with ex ->
                    logSettingsSaveFailure "save_ynab_token" ex
                    return Error (SettingsError.DatabaseError ("save_ynab_token", settingsSaveFailedText))
}


// ============================================
// Buchung im Kassenbuch erfassen (ledger-at63w)
// ============================================

/// Die Umgebung von "Neue Buchung" und "Rückgängig": Einstellungen, die YNAB-Aufrufe
/// (Kategorien als Rückfall, Einzel-Post, Löschen), die Id der neuen Buchung und der
/// Spiegel-Auslöser. Tests setzen hier Fälschungen ein, damit kein Fall YNAB erreicht. Konto und
/// Übertrags-Ziel kommen aus `ledger_accounts` (ledger-a7k4t); YNABs Payee-Liste nur als Rückfall für ein Ziel ohne
/// gespeicherte Übertrags-Payee.
type LedgerBookingPorts = {
    Setting: string -> Async<string option>
    LoadYnabCategories: string -> YnabBudgetId -> Async<YnabResult<YnabCategory list>>
    LoadYnabPayees: string -> YnabBudgetId -> Async<YnabResult<YnabPayee list>>
    /// Der Einzel-Post ohne `import_id` (ledger-ay81j, in BB erfasst): Übertrags-Payee, Token,
    /// Budget, Konto, Request.
    Push: string option -> string -> YnabBudgetId -> YnabAccountId -> ManualTransactionRequest -> Async<YnabResult<string>>
    Delete: string -> YnabBudgetId -> string -> Async<YnabResult<unit>>
    NewEntryId: unit -> Ledger.Events.EntryId
    TriggerMirror: unit -> unit
}

/// "Neue Buchung" nach der Prüfung an der API-Grenze (`Validation.validateLedgerBooking`, alle
/// Fehler gesammelt): das YNAB-Ziel (`YnabTarget.readWith`), dann `Ledger.CommandHandlers.addLedgerBooking` mit der
/// Kategorie-Auflösung aus den gespiegelten Stammdaten (YNAB nur als Rückfall, `resolveCategoryRefWith`). Ohne Ziel
/// (ADR 0112 Punkt 3, ledger-t8k2h) bekommt der Befehl keine YNAB-Werkzeuge und schreibt nur in BB.
let addLedgerBookingWith
    (ports: LedgerBookingPorts)
    (today: DateTime)
    (now: DateTime)
    (request: LedgerBookingRequest)
    : Async<Result<LedgerBookingCreated, string>> =
    async {
        match Validation.validateLedgerBooking today request with
        // Die Sätze stehen über „Buchung anlegen“, durch ein Leerzeichen getrennt wie bei `setEntrySplitsWithAmount`.
        | Error errors -> return Error (String.concat " " errors)
        | Ok valid ->
            let! target = YnabTarget.readWith ports.Setting
            let ynab (withTarget: string -> YnabBudgetId -> 'a) : 'a option =
                target |> Option.map (fun t -> withTarget t.Token t.Budget)
            let tools : Ledger.CommandHandlers.LedgerBookingTools = {
                LedgerAccounts = Ledger.Persistence.loadAccounts
                ImportAccount = fun () -> Ledger.QueryHandlers.importYnabAccountWith ports.Setting
                TransferAccounts = Ledger.CommandHandlers.loadTransferAccounts
                FetchPayees = ynab (fun token budget () -> ports.LoadYnabPayees token budget)
                ResolveCategory =
                    Ledger.QueryHandlers.resolveCategoryRefWith
                        Ledger.Persistence.loadCategoryNames
                        (ynab (fun token budget () -> ports.LoadYnabCategories token budget))
                Push =
                    ynab (fun token budget account transferPayee request ->
                        ports.Push transferPayee token budget account request)
                TriggerMirror = ports.TriggerMirror
            }
            return! Ledger.CommandHandlers.addLedgerBooking now (ports.NewEntryId ()) tools valid
    }

/// "Rückgängig" nach dem Erfassen: `Ledger.CommandHandlers.discardCapturedBooking` mit dem
/// YNAB-Löschen aus dem YNAB-Ziel (`YnabTarget.readWith`); ohne Ziel ohne YNAB (ledger-t8k2h).
let discardCapturedBookingWith (ports: LedgerBookingPorts) (now: DateTime) (entryId: Guid) : Async<Result<unit, string>> =
    async {
        if entryId = Guid.Empty then
            return Error "Die Buchung fehlt."
        else
            let! target = YnabTarget.readWith ports.Setting
            return!
                Ledger.CommandHandlers.discardCapturedBooking
                    now
                    Ledger.Persistence.loadEntryOrigin
                    (target |> Option.map (fun t -> ports.Delete t.Token t.Budget))
                    ports.TriggerMirror
                    (Ledger.Events.EntryId entryId)
    }

/// Die Umgebung von "Neue Buchung" und "Rückgängig" mit dem `HttpClient` des Einzel-Posts
/// (ledger-ay81j): der Push geht ohne `import_id` und ohne Flag hinaus.
let ledgerBookingPortsOn (http: System.Net.Http.HttpClient) : LedgerBookingPorts = {
    Setting = Persistence.Settings.getSetting
    LoadYnabCategories = YnabClient.getCategories
    LoadYnabPayees = YnabClient.getPayees
    Push = YnabClient.createTransactionOn http None None
    Delete = YnabClient.deleteTransaction
    NewEntryId = Ledger.Events.newEntryId
    TriggerMirror = Ledger.CommandHandlers.triggerMirrorInBackground
}

/// Die Umgebung des laufenden Servers für "Neue Buchung" und "Rückgängig".
let liveLedgerBookingPorts : LedgerBookingPorts = ledgerBookingPortsOn YnabClient.sharedHttpClient

/// Die Ports von "Buchung löschen" und dessen "Rückgängig" (ledger-z6sya, ADR 0092): Settings,
/// YNAB-DELETE und YNAB-POST der Neuanlage (Token, Budget, Anfrage) und der Spiegel-Auslöser.
type EntryDeletionPorts = {
    Setting: string -> Async<string option>
    Delete: string -> YnabBudgetId -> string -> Async<YnabResult<unit>>
    Create: string -> YnabBudgetId -> YnabClient.SplitReplacement -> Async<YnabResult<string>>
    TriggerMirror: unit -> unit
}

/// "Buchung löschen" im Detail: `Ledger.CommandHandlers.deleteEntry` mit dem YNAB-Löschen aus
/// dem YNAB-Ziel (`YnabTarget.readWith`); ohne Ziel ohne YNAB (ledger-t8k2h). Eine leere Buchungs-Id ist ein
/// Fehler ohne Aufruf.
let deleteEntryWith (ports: EntryDeletionPorts) (now: DateTime) (entryId: Guid) : Async<Result<unit, string>> =
    async {
        if entryId = Guid.Empty then
            return Error "Die Buchung fehlt."
        else
            let! target = YnabTarget.readWith ports.Setting
            return!
                Ledger.CommandHandlers.deleteEntry
                    now
                    (target |> Option.map (fun t -> ports.Delete t.Token t.Budget))
                    ports.TriggerMirror
                    (Ledger.Events.EntryId entryId)
    }

/// "Rückgängig" nach "Buchung löschen": `Ledger.CommandHandlers.restoreDeletedEntry` mit der
/// Neuanlage in YNAB aus dem YNAB-Ziel (`YnabTarget.readWith`); ohne Ziel ohne YNAB (ledger-t8k2h). Eine leere
/// Buchungs-Id ist ein Fehler.
let restoreDeletedEntryWith (ports: EntryDeletionPorts) (now: DateTime) (entryId: Guid) : Async<Result<unit, string>> =
    async {
        if entryId = Guid.Empty then
            return Error "Die Buchung fehlt."
        else
            let! target = YnabTarget.readWith ports.Setting
            return!
                Ledger.CommandHandlers.restoreDeletedEntry
                    now
                    (target |> Option.map (fun t -> ports.Create t.Token t.Budget))
                    ports.TriggerMirror
                    (Ledger.Events.EntryId entryId)
    }

/// Die Neuanlage in YNAB mit den Übertrags-Payees aus `ledger_accounts`; YNABs Payee-Liste nur als Rückfall
/// (ledger-a7k4t, `YnabClient.transferPayeesWith`).
let private createReplacementWithLedgerPayees
    (token: string)
    (budget: YnabBudgetId)
    (replacement: YnabClient.SplitReplacement)
    : Async<YnabResult<string>> =
    async {
        let! known = Ledger.CommandHandlers.loadKnownTransferPayees ()
        return! YnabClient.createReplacement known token budget replacement
    }

/// Die Umgebung des laufenden Servers für "Buchung löschen" und dessen "Rückgängig".
let liveEntryDeletionPorts : EntryDeletionPorts = {
    Setting = Persistence.Settings.getSetting
    Delete = YnabClient.deleteTransaction
    Create = createReplacementWithLedgerPayees
    TriggerMirror = Ledger.CommandHandlers.triggerMirrorInBackground
}

// ============================================
// Import-Push: Ziel aus den Settings (ledger-bk3q8)
// ============================================

let importNotConfiguredText = "YNAB ist nicht vollständig eingerichtet. Token, Budget und Import-Konto in den Settings unter YNAB setzen."
/// Der Satz ohne YNAB-Ziel, wenn das Import-Konto fehlt (banking-import-m7b3z): Token und Budget braucht der Abruf dann
/// nicht.
let importAccountMissingText = "Kein Import-Konto eingerichtet. Wähle es in den Einstellungen aus."
let importAccountInvalidText = "Das Import-Konto ist ungültig eingerichtet. Wähle es in den Einstellungen neu aus."
let importAccountNotMirroredText =
    "Kein gespiegeltes Kassenbuch-Konto für das Import-Konto. Einmal \"Jetzt spiegeln\" ausführen, dann erneut versuchen."

/// Das Ziel des Import-Pushs mit dem YNAB-Konto als Text (die ING nennt es je Importkonto, banking-import-t7adz);
/// `importTargetWith` liest es über einen Settings-Schlüssel. Das YNAB-Ziel kommt aus `YnabTarget.readWith` (ADR 0112
/// Punkt 1 und 8): ohne Ziel ist es `None`, das Kassenbuch-Konto löst trotzdem auf (banking-import-m7b3z).
let importTargetOfAccountWith
    (setting: string -> Async<string option>)
    (defaultAccountIdOpt: string option)
    : Async<Result<YnabTarget.YnabTarget option * YnabAccountId * Ledger.Domain.LedgerAccount, string>> =
    async {
        let! target = YnabTarget.readWith setting

        match target, defaultAccountIdOpt with
        | Some _, None -> return Error importNotConfiguredText
        | None, None -> return Error importAccountMissingText
        | _, Some accountIdText ->
            match Guid.TryParse(accountIdText: string) with
            | false, _ -> return Error importAccountInvalidText
            | true, accountGuid ->
                let ynabAccountId = YnabAccountId accountGuid
                match! Ledger.Persistence.findAccountByYnabAccountId ynabAccountId with
                | None -> return Error importAccountNotMirroredText
                | Some ledgerAccount -> return Ok (target, ynabAccountId, ledgerAccount)
    }

/// YNAB-Ziel, YNAB-Konto und Kassenbuch-Konto des Import-Pushs (Abruf mit Buchen,
/// `liveImportTargetWith`). Das YNAB-Ziel ist für alle Quellen gemeinsam, das YNAB-Konto nennt der
/// Aufrufer über seinen Settings-Schlüssel (Comdirect: `Ledger.QueryHandlers.importAccountSettingKey`). Fehlt das
/// Import-Konto, ist die Konto-Id keine Guid oder fehlt das gespiegelte Kassenbuch-Konto,
/// ist das ein Fehler mit deutschem Satz, bevor irgendetwas geschrieben oder YNAB
/// gefragt wird (ADR 0021: erst Kassenbuch, dann Push; kein erfundenes Konto).
let importTargetWith
    (setting: string -> Async<string option>)
    (ynabAccountSetting: string)
    : Async<Result<YnabTarget.YnabTarget option * YnabAccountId * Ledger.Domain.LedgerAccount, string>> =
    async {
        let! defaultAccountIdOpt = setting ynabAccountSetting
        return! importTargetOfAccountWith setting defaultAccountIdOpt
    }

// ============================================
// YNAB API Implementation
// ============================================

/// Fester Satz für den Client, wenn Standard-Budget, Import-Konto oder Quick-Add-Konto nicht gespeichert werden. Die
/// Seite zeigt „Nicht gespeichert: Datenbankfehler, der Grund steht im Server-Log.“ (ledger-nt03p).
let ynabSettingSaveFailedText = "Datenbankfehler, der Grund steht im Server-Log."

/// Schreibt eine Einstellung der YNAB-Zuordnung (Standard-Budget, Import-Konto, Quick-Add-Konto). Eine Ausnahme geht
/// samt Stack ins Server-Log, an den Client nur `ynabSettingSaveFailedText`.
let private setYnabSettingWith
    (setSetting: string -> string -> bool -> Async<unit>)
    (operation: string)
    (key: string)
    (value: string)
    : Async<YnabResult<unit>> = async {
    try
        do! setSetting key value false
        return Ok ()
    with ex ->
        logSettingsSaveFailure operation ex
        return Error (YnabError.LocalWriteFailed ynabSettingSaveFailedText)
}

let setDefaultBudgetWith (setSetting: string -> string -> bool -> Async<unit>) (YnabBudgetId id) : Async<YnabResult<unit>> =
    setYnabSettingWith setSetting "set_default_budget" YnabTarget.BudgetSettingKey id

let setDefaultAccountWith (setSetting: string -> string -> bool -> Async<unit>) (YnabAccountId id) : Async<YnabResult<unit>> =
    setYnabSettingWith setSetting "set_default_account" Ledger.QueryHandlers.importAccountSettingKey (id.ToString())

let setQuickAddAccountWith (setSetting: string -> string -> bool -> Async<unit>) (YnabAccountId id) : Async<YnabResult<unit>> =
    setYnabSettingWith setSetting "set_quick_add_account" "ynab_quickadd_account_id" (id.ToString())

/// Die Lese-Quellen des Kassenbuchs für den Ketten-Rücktest (budgeting-f9m2x).
let liveLedgerInputPort : Server.Budgeting.QueryHandlers.LedgerInputPort =
    { KnownCategories = fun () -> async { let! names = Ledger.Persistence.loadCategoryNames () in return names |> Map.keys |> List.ofSeq }
      MonthlyActivity = Ledger.QueryHandlers.getMonthlyActivityByCategory
      EntriesNotInYnab = Ledger.Persistence.loadEntriesNotLinkedToYnab
      UncategorizedByMonth = Ledger.QueryHandlers.getUncategorizedByMonth
      UncategorizedCountByMonth = Ledger.QueryHandlers.getUncategorizedCountByMonth
      InflowFromOutsideByMonth = Ledger.QueryHandlers.getInflowFromOutsideByMonth
      BalancesAtMonthEnds = Ledger.QueryHandlers.getAccountBalancesAtMonthEnds
      FirstEntryDate = Ledger.Persistence.loadFirstEntryDate }

/// Die Quellen von BBs Kette ab dem Anker im laufenden Server (budgeting-q2h9k, ADR 0107 Punkt 5): Datenbank der
/// Anwendung und das Kassenbuch über `liveLedgerInputPort`. Aufrufer sind das Nachziehen der Budget-Seite, die Befehle ohne YNAB-Ziel (`bbChainSource`) und die
/// Kategorie-Picker.
let liveRunningChainPort : Server.Budgeting.QueryHandlers.RunningChainPort =
    Server.Budgeting.QueryHandlers.runningChainPortWith Persistence.getConnection liveLedgerInputPort

/// BBs Kette ab dem Anker aus den Quellen `port` für den Berliner Tag `today` (budgeting-mz7gg): der laufende Monat
/// bestimmt das Kettenende BB.
let bbChainSourceWith (port: Server.Budgeting.QueryHandlers.RunningChainPort) (today: DateOnly) : Server.Budgeting.QueryHandlers.RunningChainSource =
    { Port = port; CurrentMonth = Server.Budgeting.Domain.currentMonthKey today }

/// `bbChainSourceWith` mit den Quellen aus `liveRunningChainPort`.
let bbChainSource (today: DateOnly) : Server.Budgeting.QueryHandlers.RunningChainSource =
    bbChainSourceWith liveRunningChainPort today

/// Die Kette wie `bbChainSource`, gemessen mit `timer` (budgeting-j0n8b): Datenbank der Anwendung und das Kassenbuch über
/// `liveLedgerInputPort`, jeder Schritt mit Zeit. Je Anfrage `getBudgetMonth` und `getTargetCheck` ein eigener Timer.
let timedBbChainSource (timer: Server.Budgeting.ReadTiming.ReadTimer) (today: DateOnly) : Server.Budgeting.QueryHandlers.RunningChainSource =
    bbChainSourceWith
        (Server.Budgeting.QueryHandlers.runningChainPortTimedWith
            timer
            Persistence.getConnection
            (Server.Budgeting.QueryHandlers.timedLedgerInput timer liveLedgerInputPort))
        today

/// BBs Kette ab dem Anker auf der Datenbank hinter `connect` mit dem Kassenbuch `ledgerInput`, laufender Monat
/// `currentMonth` (budgeting-mz7gg): für die Zahlen der Kategorie-Picker und das Deaktivieren auf der Seite Kategorien.
let private chainSourceOn
    (ledgerInput: Server.Budgeting.QueryHandlers.LedgerInputPort)
    (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection)
    (currentMonth: string)
    : Server.Budgeting.QueryHandlers.RunningChainSource =
    { Port = Server.Budgeting.QueryHandlers.runningChainPortWith connect ledgerInput; CurrentMonth = currentMonth }

/// Verfügbar und Zu verteilen des Monats `monthKey` für Kategorie-Picker und Deaktivieren (budgeting-mz7gg): nach dem
/// Ankermonat aus BBs Kette (`chainSourceOn` mit `ledgerInput`), sonst aus dem gespeicherten Stand
/// (`QueryHandlers.pickerFiguresWith`, Aktivität über `ledger`).
let private pickerFiguresOn
    (ledgerInput: Server.Budgeting.QueryHandlers.LedgerInputPort)
    (ledger: Server.Budgeting.CommandHandlers.LedgerActivityPort)
    (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection)
    (monthKey: string)
    : Async<Server.Budgeting.QueryHandlers.PickerFigures option> =
    Server.Budgeting.QueryHandlers.pickerFiguresWith (Some (chainSourceOn ledgerInput connect monthKey)) ledger connect monthKey

/// Die Optionen der Kategorie-Picker (budgeting-h5n8x, ADR 0111 Punkt 5): BBs Kategorienliste auf `connect`, BBs
/// Deaktivieren und Reihenfolge, Verfügbar und Zu verteilen des laufenden Monats nach Berliner Kalender wie auf der
/// Budget-Seite: nach dem Ankermonat aus BBs Kette, sonst aus dem gespeicherten Stand (`pickerFiguresOn`, Kassenbuch
/// über `ledgerInput` und `ledger`, budgeting-mz7gg). Kein Token, kein YNAB: ohne beides fehlen nur die Zahlen. `now`
/// ist der Zeitpunkt (UTC).
let categoryPickerWith
    (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection)
    (ledgerInput: Server.Budgeting.QueryHandlers.LedgerInputPort)
    (ledger: Server.Budgeting.CommandHandlers.LedgerActivityPort)
    (now: DateTime)
    (berlinZone: TimeZoneInfo)
    : Async<YnabResult<YnabCategory list>> =
    let monthKey = Server.Budgeting.Domain.currentMonthKey (Server.Budgeting.Domain.berlinToday berlinZone now)
    Server.Budgeting.Categories.pickerOptionsWith
        (fun () -> Server.Budgeting.CategoryList.loadWith connect)
        (fun () -> pickerFiguresOn ledgerInput ledger connect monthKey)
        (fun () -> Budgeting.Persistence.loadCategoryLayoutWith connect)

/// Ein Aufruf der Einstellungen, der nur den YNAB-Token braucht (Budget-Liste, Budget-Details), ohne Settings und
/// Netz: Token aus `YnabTarget.tokenWith`, dann `run`. Ohne Token wie bisher `Unauthorized`, ohne YNAB der Satz „BB
/// läuft ohne YNAB.“ (ynab-sync-t62zr); beide ohne YNAB-Aufruf.
let withYnabToken
    (setting: string -> Async<string option>)
    (run: string -> Async<YnabResult<'a>>)
    : Async<YnabResult<'a>> =
    async {
        match! YnabTarget.tokenWith setting with
        | Ok token -> return! run token
        | Error YnabTarget.NoTarget.WithoutYnab -> return Error (YnabError.RefusedByBb YnabTarget.WithoutYnabText)
        | Error _ -> return Error (YnabError.Unauthorized "No YNAB token configured")
    }

let ynabApi : YnabApi = {
    getBudgets = fun () -> withYnabToken Persistence.Settings.getSetting YnabClient.getBudgets

    getBudgetDetails = fun budgetId ->
        withYnabToken Persistence.Settings.getSetting (fun token -> YnabClient.getBudgetWithAccounts token budgetId)

    // Aus BBs Kategorienliste, ohne Token und ohne YNAB (budgeting-h5n8x, ADR 0111 Punkt 5). Die Budget-Id bleibt im
    // Vertrag, damit Client und Fixtures unverändert bleiben.
    getCategories = fun _ ->
        categoryPickerWith
            Persistence.getConnection
            liveLedgerInputPort
            Server.Budgeting.CommandHandlers.liveLedgerActivityPort
            DateTime.UtcNow
            liveBerlinZone.Value

    setDefaultBudget = setDefaultBudgetWith Persistence.Settings.setSetting

    setDefaultAccount = setDefaultAccountWith Persistence.Settings.setSetting

    setQuickAddAccount = setQuickAddAccountWith Persistence.Settings.setSetting
}

// ============================================
// Rules API Implementation
// ============================================

/// Die Kategorien der Regeln aus BBs Kategorienliste auf der Datenbank der Anwendung (budgeting-h5n8x).
let private liveRuleCategories : RuleCommands.CategorySource =
    RuleCommands.categoryListSource (fun () -> Server.Budgeting.CategoryList.loadWith Persistence.getConnection)

let rulesApi : RulesApi = {
    getAllRules = fun () -> async {
        return! Persistence.Rules.getAllRules()
    }

    getRule = fun ruleId -> async {
        try
            match! Persistence.Rules.getRuleById ruleId with
            | Some rule -> return Ok rule
            | None ->
                let (RuleId id) = ruleId
                return Error (RulesError.RuleNotFound id)
        with ex ->
            return Error (RulesError.DatabaseError ("get_rule", ex.Message))
    }

    createRule = fun request -> RuleCommands.createRule liveRuleCategories DateTime.UtcNow request

    updateRule = fun request -> RuleCommands.changeRule liveRuleCategories DateTime.UtcNow request

    deleteRule = fun ruleId -> async {
        try
            do! Persistence.Rules.deleteRule ruleId
            return Ok ()
        with ex ->
            return Error (RulesError.DatabaseError ("delete_rule", ex.Message))
    }

    reorderRules = fun ruleIds -> async {
        try
            do! Persistence.Rules.updatePriorities ruleIds
            return Ok ()
        with ex ->
            return Error (RulesError.DatabaseError ("reorder_rules", ex.Message))
    }

    restoreRule = RuleCommands.restoreRule

    testRule = fun (pattern, patternType, targetField, testInput) -> async {
        match compileRule (ruleOfPattern pattern patternType targetField) with
        | Error reason -> return Error (RulesError.InvalidPattern (pattern, reason))
        | Ok compiled ->
            // Der Testtext steht in Payee und Memo zugleich, gelesen wird das gewählte Feld.
            let matchText = getMatchText (entryProbe testInput testInput) targetField
            return Ok (compiled.Regex.IsMatch(matchText))
    }

    testRuleOnEntry = fun (pattern, patternType, targetField, payee, memo) -> async {
        return
            patternMatchesEntry pattern patternType targetField payee memo
            |> Result.mapError (fun reason -> RulesError.InvalidPattern (pattern, reason))
    }

    ruleCategoryFor = fun (payee, memo) -> async {
        let! rules = Persistence.Rules.getAllRules ()
        return ruleCategoryFor rules payee memo
    }
}

// ============================================
// Sync API Implementation
// ============================================

/// Bricht den Sync ab, auch während eines laufenden Abrufs, ohne auf ihn zu warten. Die Sitzung geht
/// zuerst (`endSyncSession`, live `BankImport.cancelRunWith`): Ab dann startet der Ablauf keine Challenge mehr, das
/// Verwerfen danach fängt eine Challenge ab, die schon unterwegs ist. Eine aktive Bankverbindung bleibt stehen (ADR 0071
/// Punkt 2).
let cancelSyncWith
    (validateSession: SyncSessionId -> Result<'Session, SyncError>)
    (discardPendingChallenge: unit -> Async<unit>)
    (endSyncSession: unit -> Async<unit>)
    (sessionId: SyncSessionId)
    : Async<SyncResult<unit>> = async {
    match validateSession sessionId with
    | Error err -> return Error err
    | Ok _ ->
        try
            do! endSyncSession ()
            do! discardPendingChallenge ()
            return Ok ()
        with ex ->
            BankImport.logOperationFailure "Abruf" "cancel_sync" ex
            return Error (SyncError.DatabaseError ("cancel_sync", BankImport.cancelFailedText ex))
}

/// „Historie“: die jüngsten Sitzungen, `count` vor dem Lesen auf 1 bis 50 begrenzt (`syncHistoryCountOf`). Sonst
/// ginge etwa -1 an `LIMIT` und läse die ganze Historie (banking-import-w70sb).
let getSyncHistoryWith (read: int -> Async<SyncSession list>) (count: int) : Async<SyncSession list> =
    read (syncHistoryCountOf count)

/// Das aufgelöste Ziel des Buchens zu einem YNAB-Konto als Text (ING je Importkonto), mit dem echten Push;
/// ohne YNAB-Ziel ohne Push (ADR 0112 Punkt 8, banking-import-m7b3z). `liveResolveTargetWith` liest das Konto über
/// einen Settings-Schlüssel.
let liveResolveTargetOfAccountWith (setting: string -> Async<string option>) (accountIdOpt: string option) : Async<Result<BankImport.ResolvedTarget, string>> =
    async {
        match! importTargetOfAccountWith setting accountIdOpt with
        | Error message -> return Error message
        | Ok (target, ynabAccountId, ledgerAccount) ->
            return
                Ok {
                    LedgerAccountId = ledgerAccount.Id
                    YnabAccountId = ynabAccountId
                    Push = target |> Option.map (fun t -> sendPrepared t.Token t.Budget)
                }
    }

/// Das aufgelöste Ziel des Buchens aus den Settings (`importTargetWith`), mit dem echten Push, ohne YNAB-Ziel ohne Push.
let liveResolveTargetWith (setting: string -> Async<string option>) (ynabAccountSetting: string) : Async<Result<BankImport.ResolvedTarget, string>> =
    async {
        let! accountIdOpt = setting ynabAccountSetting
        return! liveResolveTargetOfAccountWith setting accountIdOpt
    }

/// Das Ziel eines Abrufs zum YNAB-Konto unter `ynabAccountSetting`: Kassenbuch-Konto und, mit YNAB-Ziel, Push. Comdirect bindet
/// `Ledger.QueryHandlers.importAccountSettingKey`.
let liveImportTargetWith (setting: string -> Async<string option>) (ynabAccountSetting: string) : BankImport.ImportTarget = {
    Name = "Comdirect"
    Resolve = fun () -> liveResolveTargetWith setting ynabAccountSetting
}

/// Das Ziel eines ING-Importkontos (banking-import-t7adz, ADR 0102 Punkt 7): sein YNAB-Konto aus dem Importkonto, nicht
/// aus einem Settings-Schlüssel. Das YNAB-Ziel ist dasselbe wie bei Comdirect, ohne Ziel ohne Push.
let liveIngImportTargetWith (setting: string -> Async<string option>) (account: IngImportAccount) : BankImport.ImportTarget =
    let (YnabAccountId accountGuid) = account.YnabAccountId
    let accountIdOpt = Some (accountGuid.ToString())
    { Name = "ING " + Server.Ing.IngImport.kindName account.Kind
      Resolve = fun () -> liveResolveTargetOfAccountWith setting accountIdOpt }

let private liveImportSessions : BankImport.SyncSessions = {
    Current = SyncSessionManager.getCurrentSession
    StartNew = SyncSessionManager.startNewSession
    SetStatus = SyncSessionManager.updateSessionStatus
    Fail = SyncSessionManager.failSession
    AddBank = SyncSessionManager.addBank
    Complete = SyncSessionManager.completeSession
    ValidateAwaitingTan = fun sessionId ->
        SyncSessionManager.validateSessionStatus sessionId AwaitingTan |> Result.map ignore
    Clear = SyncSessionManager.clearSession
    RecordStarted = Persistence.SyncSessions.createSession
    RecordChanged = Persistence.SyncSessions.updateSession
}

/// Die Ports des Abrufs ohne die ING: der ING-Abruf bucht über sie (`IngImportPorts.Import`), der Abruflauf
/// (`liveImportPorts`) setzt die ING darauf. Ein Gate für beide.
let private liveImportPortsWithoutIng : BankImport.ImportPorts = {
    Gate = new System.Threading.SemaphoreSlim(1, 1)
    Ing = BankImport.ingNotSetUp
    Sources = {
        Bank = BankPort.comdirectBankPort ComdirectAuthSession.livePorts (fun () -> DateTimeOffset.UtcNow)
        LoadRules = Persistence.Rules.getAllRules
    }
    Sessions = liveImportSessions
    LoadSettings = fun () -> async {
        let! settings = loadAppSettings ()
        return { Comdirect = settings.Comdirect; DaysToFetch = settings.Sync.DaysToFetch }
    }
    Target = liveImportTargetWith Persistence.Settings.getSetting Ledger.QueryHandlers.importAccountSettingKey
    TriggerMirror = Ledger.CommandHandlers.triggerMirrorInBackground
    BookImports = Ledger.CommandHandlers.pushBankImports
    LastStart = ref None
    Clock = fun () -> DateTime.UtcNow
    Today = liveBerlinDay
    DuplicateCandidates = Ledger.Persistence.loadDuplicateCandidates
    BankBalance = { Record = Ledger.CommandHandlers.recordBankBalance; Log = eprintfn "%s" }
    Log = eprintfn "%s"
}

/// Die Ports des ING-Abrufs, je Aufruf gebaut: der FinTS-Dienst kommt je Aufruf aus der Umgebung
/// (`IngSettings.livePorts`).
let internal liveIngImportPorts () : Server.Ing.IngImport.IngImportPorts = {
    Import = liveImportPortsWithoutIng
    Settings = Server.Ing.IngSettings.livePorts ()
    TargetOf = liveIngImportTargetWith Persistence.Settings.getSetting
    BookedOf = fun account days -> Ledger.Persistence.loadIngBookedEntries account days.From days.To
}

/// Der Abruflauf über beide Banken (ADR 0103): „Abrufen“, TAN, Trennen und der automatische Abruf. Die ING läuft vor
/// Comdirect über `runIngFetchWith` (`ingFetchPortWith`).
let internal liveImportPorts : BankImport.ImportPorts =
    { liveImportPortsWithoutIng with Ing = Server.Ing.IngImport.ingFetchPortWith liveIngImportPorts }

/// Der automatische Abruf mit den Live-Ports (banking-import-t4raw, ADR 0093 Punkt 9): dasselbe Gate und
/// derselbe Abruf wie „Abrufen“. Nur der Dienst aus `Program.fs` ruft `runAutoFetch` auf.
let internal liveAutoFetchPorts : BankImport.AutoFetchPorts = {
    Import = liveImportPorts
    LoadSchedule = fun () -> async {
        let! settings = loadAppSettings ()
        return { Enabled = settings.Sync.AutoFetchEnabled; IntervalMinutes = settings.Sync.AutoFetchIntervalMinutes }
    }
    LatestFetch = Persistence.SyncSessions.latestFinishedStartedAt
    Log = eprintfn "%s"
}

let runAutoFetch () : Async<unit> = BankImport.runAutoFetchWith liveAutoFetchPorts |> Async.Ignore

let syncApi : SyncApi = {
    // ============================================
    // Session management
    // ============================================

    startSync = fun () -> BankImport.startSyncWith liveImportPorts

    getCurrentSession = fun () -> async {
        return SyncSessionManager.getCurrentSession()
    }

    cancelSync =
        cancelSyncWith
            SyncSessionManager.validateSession
            ComdirectAuthSession.discardPendingChallenge
            (fun () -> BankImport.cancelRunWith liveImportPorts)

    getBankConnectionStatus = fun () -> async.Return (ComdirectAuthSession.connectionStatus ())

    disconnectBank = fun () -> BankImport.disconnectBankWith liveImportPorts ComdirectAuthSession.disconnect

    // ============================================
    // Comdirect auth flow
    // ============================================

    confirmTan = BankImport.confirmTanWith liveImportPorts

    // ============================================
    // History
    // ============================================

    getSyncHistory = getSyncHistoryWith Persistence.SyncSessions.getRecentSessions
}

// ============================================
// Ledger API (Kassenbuch)
// ============================================

/// Der Push nach YNAB, wenn ein YNAB-Ziel aktiv ist (`YnabTarget.readWith`, ADR 0112 Punkt 1): mit Ziel baut
/// `connected` den Push aus Token und Budget, ohne Ziel `None`. Der Befehl schreibt dann nur in BB (ADR 0112 Punkt 3).
let ynabPushWith
    (setting: string -> Async<string option>)
    (connected: string -> YnabBudgetId -> 'push)
    : Async<'push option> =
    async {
        let! target = YnabTarget.readWith setting
        return target |> Option.map (fun t -> connected t.Token t.Budget)
    }

/// Ist ein YNAB-Ziel aktiv (`YnabTarget.readWith`, ADR 0112 Punkt 1)? Die Lese-Endpoints des Kassenbuchs fragen es
/// je Anfrage einmal: nur mit Ziel wartet eine nicht verknüpfte Buchung auf YNAB (Punkt 4, ledger-w3r9d).
let private ynabTargetActive () : Async<bool> =
    async {
        let! target = YnabTarget.readWith Persistence.Settings.getSetting
        return target.IsSome
    }

/// Der Push des Prüfvermerks (ADR 0050). Ohne YNAB-Ziel `None`, der Befehl schreibt dann nur in BB (ADR 0112).
let private reviewMarkPush () : Async<Ledger.CommandHandlers.ReviewMarkPush option> =
    ynabPushWith Persistence.Settings.getSetting (fun token budgetId -> YnabClient.updateReviewMark token budgetId)

/// Der Push der Kategorie (ledger-k2rbn, ADR 0055), wie `reviewMarkPush`.
let private categoryPush () : Async<Ledger.CommandHandlers.CategoryPush option> =
    ynabPushWith Persistence.Settings.getSetting (fun token budgetId -> YnabClient.updateCategory token budgetId)

/// Der Push des Flags (ledger-xfjcp, ADR 0056), wie `reviewMarkPush`. Sendet nur die Farbe.
let private flagPush () : Async<Ledger.CommandHandlers.FlagPush option> =
    ynabPushWith Persistence.Settings.getSetting (fun token budgetId -> YnabClient.updateFlag token budgetId)

/// Der Push des Memos (ledger-fa1fp, ADR 0062), wie `reviewMarkPush`. Sendet nur `memo`.
let private memoPush () : Async<Ledger.CommandHandlers.MemoPush option> =
    ynabPushWith Persistence.Settings.getSetting (fun token budgetId -> YnabClient.updateMemo token budgetId)

/// Der Push des Payees (ledger-fxt09), wie `reviewMarkPush`. Sendet nur `payee_id` (null) und `payee_name`.
let private payeePush () : Async<Ledger.CommandHandlers.PayeePush option> =
    ynabPushWith Persistence.Settings.getSetting (fun token budgetId -> YnabClient.updatePayee token budgetId)

/// Der Push des Betrags (ledger-m7mye, ADR 0092), wie `reviewMarkPush`. Sendet nur `amount`.
let private amountPush () : Async<Ledger.CommandHandlers.AmountPush option> =
    ynabPushWith Persistence.Settings.getSetting (fun token budgetId -> YnabClient.updateAmount token budgetId)

/// Der Sammel-Push des Flags (ledger-y54gr), wie `reviewMarkPush`.
let private flagBatchPush () : Async<Ledger.CommandHandlers.FlagBatchPush option> =
    ynabPushWith Persistence.Settings.getSetting (fun token budgetId -> YnabClient.updateFlagBatch token budgetId)

/// Der Sammel-Push des Prüfvermerks (ledger-nhwrt), wie `reviewMarkPush`.
let private reviewMarkBatchPush () : Async<Ledger.CommandHandlers.ReviewMarkBatchPush option> =
    ynabPushWith Persistence.Settings.getSetting (fun token budgetId -> YnabClient.updateReviewMarkBatch token budgetId)

/// Der Sammel-Push der Kategorie (ledger-w29y6), wie `reviewMarkPush`.
let private categoryBatchPush () : Async<Ledger.CommandHandlers.CategoryBatchPush option> =
    ynabPushWith Persistence.Settings.getSetting (fun token budgetId -> YnabClient.updateCategoryBatch token budgetId)

/// Der YNAB-Aufruf des Einzel-Pushs: `import_id`, Flag-Farbe, Übertrags-Payee, Token, Budget,
/// Konto, Request.
type EntryPushCreate =
    string option -> string option -> string option -> string -> YnabBudgetId -> YnabAccountId -> ManualTransactionRequest -> Async<YnabResult<string>>

/// Der Einzel-Push einer nicht verknüpften Buchung (ledger-cks06) mit Token und
/// Standard-Budget aus `setting`. Was hinausgeht, baut die reine Funktion
/// `Ledger.CommandHandlers.planEntryPush` (ledger-bk3q8), geladen über `loadEntryPushPlan`
/// samt Übertrags-Payee (ledger-at63w); hier werden nur Token, Budget und
/// `create` angebunden. Fehlt die YNAB-Verknüpfung des Kontos, liefert der Push einen Fehler
/// statt zu werfen.
let entryPushOf (create: EntryPushCreate) (token: string) (budgetId: YnabBudgetId) : Ledger.CommandHandlers.EntryPush =
    fun entry -> async {
        match! Ledger.CommandHandlers.loadEntryPushPlan entry with
        | Ok plan ->
            return! create plan.ImportId plan.FlagColor plan.TransferPayeeId token budgetId plan.YnabAccountId plan.Request
        // Der Satz der Push-Planung geht unverändert als Grund in `EntryPushToYnabFailed`.
        | Error reason -> return Error (YnabError.RefusedByBb reason)
    }

/// Der Einzel-Push für „Erneut senden“ zum YNAB-Ziel (`YnabTarget.resolveWith`, `entryPushOf`). Ohne Ziel liefert der
/// Push einen Fehler statt zu werfen, ohne YNAB-Aufruf: ohne Token `Unauthorized`, ohne Budget `BudgetNotFound`, ohne
/// YNAB „BB läuft ohne YNAB.“ (ynab-sync-t62zr; `retryPushToYnabWith` fragt dann gar nicht).
let entryPushFor (create: EntryPushCreate) (target: Result<YnabTarget.YnabTarget, YnabTarget.NoTarget>) : Ledger.CommandHandlers.EntryPush =
    match target with
    | Ok target -> entryPushOf create target.Token target.Budget
    | Error YnabTarget.NoTarget.TokenMissing ->
        fun _ -> async { return Error (YnabError.Unauthorized "No YNAB token configured") }
    | Error YnabTarget.NoTarget.BudgetMissing ->
        fun _ -> async { return Error (YnabError.BudgetNotFound "Kein Standard-Budget konfiguriert (Settings)") }
    | Error YnabTarget.NoTarget.WithoutYnab ->
        fun _ -> async { return Error (YnabError.RefusedByBb YnabTarget.WithoutYnabText) }

/// „Ist neu“ an einer wartenden Buchung (ledger-r7h2w, ADR 0093 Punkt 4) mit dem Einzel-Push aus dem YNAB-Ziel
/// (`ynabPushWith`, ADR 0112 Punkt 1): mit Ziel `entryPushOf` wie „Erneut senden“, ohne Ziel kein Push, der
/// Befehl schreibt dann nur in BB (banking-import-m7b3z).
let confirmEntryIsNewWith
    (setting: string -> Async<string option>)
    (create: EntryPushCreate)
    (triggerMirror: unit -> unit)
    (now: DateTime)
    (entryId: Guid)
    : Async<Result<PushToYnabWriteBack, string>> =
    async {
        let! push = ynabPushWith setting (entryPushOf create)
        return! Ledger.CommandHandlers.confirmEntryIsNew now push triggerMirror (Ledger.Events.EntryId entryId)
    }

/// "Erneut senden" am Hinweis "Noch nicht in YNAB" mit Push, Ursprung und Spiegel des laufenden
/// Servers (ledger-ay81j): eine in BB erfasste Buchung lässt vorher `mirrorYnabBudget` laufen. Das YNAB-Ziel wird je
/// Aufruf einmal gelesen (`resolveTarget`) und entscheidet über beides: läuft BB ohne YNAB (ynab-sync-t62zr), antwortet
/// es „BB läuft ohne YNAB.“ ohne Push, Spiegel und Ereignis; sonst baut `pushFor` den Push aus demselben Ergebnis (ohne
/// Token oder Budget wie bisher ein Push, der mit Fehler endet).
let retryPushToYnabWith
    (resolveTarget: unit -> Async<Result<YnabTarget.YnabTarget, YnabTarget.NoTarget>>)
    (pushFor: Result<YnabTarget.YnabTarget, YnabTarget.NoTarget> -> Ledger.CommandHandlers.EntryPush)
    (runMirrorNow: unit -> Async<Result<MirrorRunSummary, string>>)
    (entryId: Guid)
    : Async<Result<PushToYnabWriteBack, string>> =
    async {
        match! resolveTarget () with
        | Error YnabTarget.NoTarget.WithoutYnab -> return Error YnabTarget.WithoutYnabText
        | target ->
            return!
                Ledger.CommandHandlers.retryPushToYnab
                    DateTime.UtcNow
                    Ledger.Persistence.loadEntryOrigin
                    runMirrorNow
                    (pushFor target)
                    Ledger.CommandHandlers.triggerMirrorInBackground
                    (Ledger.Events.EntryId entryId)
    }

/// Die YNAB-Aufrufe des Split-Schreibwegs (ledger-kxme4, ADR 0058) für ein YNAB-Ziel.
let private connectedSplitWriteTools (token: string) (budget: YnabBudgetId) : Ledger.CommandHandlers.SplitWriteTools =
    {
        IsTrackingAccount = fun account -> YnabClient.isTrackingAccount token budget account
        PutCategory = fun ynabTransactionId categoryId -> YnabClient.updateCategory token budget ynabTransactionId categoryId
        PutSplits =
            fun ynabTransactionId splits ->
                async {
                    let! known = Ledger.CommandHandlers.loadKnownTransferPayees ()
                    return! YnabClient.updateSplits known token budget ynabTransactionId splits
                }
        Delete = fun ynabTransactionId -> YnabClient.deleteTransaction token budget ynabTransactionId
        Create = fun replacement -> createReplacementWithLedgerPayees token budget replacement
        TriggerMirror = Ledger.CommandHandlers.triggerMirrorInBackground
    }

/// Die Split-Werkzeuge mit den echten Einstellungen (`ynabPushWith`, ADR 0112 Punkt 1). Ohne YNAB-Ziel `None`, die
/// Befehle schreiben dann nur in BB (ledger-h5d2n).
let private splitWriteTools () : Async<Ledger.CommandHandlers.SplitWriteTools option> =
    ynabPushWith Persistence.Settings.getSetting connectedSplitWriteTools

/// Der YNAB-Aufruf des Übertrags-Schreibwegs (ledger-qvjvs) für ein YNAB-Ziel. Die Ziele prüft der Befehl gegen
/// `ledger_accounts` (ledger-a7k4t).
let private connectedTransferWriteTools (token: string) (budget: YnabBudgetId) : Ledger.CommandHandlers.TransferWriteTools =
    {
        Push = fun ynabTransactionId write -> YnabClient.updateTransfer token budget ynabTransactionId write
        FetchPayees = fun () -> YnabClient.getPayees token budget
    }

/// Die Übertrags-Werkzeuge mit den echten Einstellungen (`ynabPushWith`, ADR 0112 Punkt 1). Ohne YNAB-Ziel `None`:
/// Übertrag setzen und aufheben schreiben dann nur in BB (ledger-n2c7d).
let private transferWriteTools () : Async<Ledger.CommandHandlers.TransferWriteTools option> =
    ynabPushWith Persistence.Settings.getSetting connectedTransferWriteTools

let ledgerApi : LedgerApi = {
    // Der manuelle Ausloeser "Jetzt spiegeln" (ADR 0014, Punkt 3). Frische-Kriterium
    // und Lauf nach Push sind Folge-Arbeit.
    mirrorYnabBudget = fun () -> Ledger.CommandHandlers.mirrorYnabBudget ()

    getLastMirrorRun = fun () -> Ledger.CommandHandlers.loadLastMirrorRun ()

    // Die Sichten der Kassenbuch-Seite (ledger-q5w9c). Sie lesen die Zustandstabellen;
    // nur die Historie einer einzelnen Buchung greift auf das Ereignis-Log zu.
    getLedgerAccounts = fun () -> Ledger.QueryHandlers.getLedgerAccounts ()

    getLedgerEntriesForAccount = fun accountId -> async {
        let! active = ynabTargetActive ()
        let! withoutYnab = YnabTarget.withoutYnabNow ()
        return! Ledger.QueryHandlers.getLedgerEntriesForAccount active withoutYnab accountId
    }

    getLedgerEntriesPage = fun query -> async {
        let! active = ynabTargetActive ()
        let! withoutYnab = YnabTarget.withoutYnabNow ()
        return! Ledger.QueryHandlers.getLedgerEntriesPage active withoutYnab query
    }

    getLedgerPayeeSuggestions = fun query -> Ledger.QueryHandlers.getLedgerPayeeSuggestions query
    getPayeeCategorySuggestions = fun payee current -> Ledger.QueryHandlers.getPayeeCategorySuggestions payee current

    getLedgerAccountBalances = fun () -> Ledger.QueryHandlers.getLedgerAccountBalances ()
    getBankComparison = fun () -> Ledger.QueryHandlers.getBankComparison ()

    getLedgerMonthFlow = Ledger.QueryHandlers.getLedgerMonthFlow

    getEntriesNotInYnab = fun () -> async {
        let! active = ynabTargetActive ()
        return! Ledger.QueryHandlers.getEntriesNotInYnab active
    }

    getEntryHistory = fun entryId -> Ledger.QueryHandlers.getEntryHistory entryId

    // Prüfvermerk setzen und nach YNAB zurückschreiben (ledger-r777c, ADR 0050).
    // Kassenbuch zuerst, dann der Push; ohne YNAB-Ziel (`reviewMarkPush` liefert `None`)
    // schreibt der Befehl nur in BB und antwortet `ReviewMarkNotSent` (ADR 0112).
    setReviewMark = fun entryId target -> async {
        let! push = reviewMarkPush ()
        return!
            Ledger.CommandHandlers.setReviewMark DateTime.UtcNow push (Ledger.Events.EntryId entryId) target
    }

    restoreReviewMark = fun entryId previous -> async {
        let! push = reviewMarkPush ()
        return!
            Ledger.CommandHandlers.restoreReviewMark DateTime.UtcNow push (Ledger.Events.EntryId entryId) previous
    }

    retryReviewMarkWriteBack = fun entryId -> async {
        let! push = reviewMarkPush ()
        return!
            Ledger.CommandHandlers.retryReviewMarkWriteBack DateTime.UtcNow push (Ledger.Events.EntryId entryId)
    }

    // Kategorie ändern und nach YNAB zurückschreiben (ledger-k2rbn, ADR 0055). Kassenbuch
    // zuerst, dann der Push, beides unter der Schreib-Sperre gegen den Spiegel-Lauf.
    setEntryCategory = fun entryId target -> async {
        let! push = categoryPush ()
        let! transfer = transferWriteTools ()
        return!
            Ledger.CommandHandlers.setEntryCategory DateTime.UtcNow push transfer (Ledger.Events.EntryId entryId) target
    }

    // Buchung zum Übertrag machen oder das Ziel wechseln (ledger-qvjvs): Kassenbuch zuerst,
    // dann der PUT, unter der Schreib-Sperre. Nach erfolgreichem PUT der Spiegel (F4, ledger-g6x1m).
    setEntryTransfer = fun entryId target -> async {
        match Validation.validateTransferRequest entryId target with
        | Error errors -> return Error (String.concat " " errors)
        | Ok () ->
            let! transfer = transferWriteTools ()
            return!
                Ledger.CommandHandlers.setEntryTransfer
                    DateTime.UtcNow
                    transfer
                    Ledger.CommandHandlers.triggerMirrorInBackground
                    (Ledger.Events.EntryId entryId)
                    target
    }

    // Split setzen oder aufheben und nach YNAB zurückschreiben (ledger-kxme4, ADR 0058).
    setEntrySplits = fun entryId lines -> async {
        let! tools = splitWriteTools ()
        return!
            Ledger.CommandHandlers.setEntrySplits DateTime.UtcNow tools (Ledger.Events.EntryId entryId) lines
    }

    // Die Kontenwahl aus `ledger_accounts`, ohne YNAB-Aufruf (ledger-a7k4t, ADR 0111 Punkt 11).
    getBudgetAccounts = fun () -> Ledger.QueryHandlers.getBudgetAccounts ()

    getLedgerEntry = fun entryId -> async {
        let! active = ynabTargetActive ()
        let! withoutYnab = YnabTarget.withoutYnabNow ()
        return! Ledger.QueryHandlers.getLedgerEntry active withoutYnab entryId
    }

    getReviewQueue = fun () -> async {
        let! active = ynabTargetActive ()
        let! withoutYnab = YnabTarget.withoutYnabNow ()
        return! Ledger.QueryHandlers.getReviewQueue active withoutYnab
    }

    getCategoryMonthEntries = fun query -> async {
        match Validation.validateCategoryMonthQuery query with
        | Error errors -> return Error (String.concat " " errors)
        | Ok firstDay ->
            let! entries = Ledger.QueryHandlers.getCategoryMonthEntries (YnabCategoryId query.CategoryId) firstDay
            return Ok entries
    }

    // "Erneut senden" gilt für Kategorie und Split (ADR 0058, Punkt 3).
    retryCategorizationWriteBack = fun entryId -> async {
        let! push = categoryPush ()
        let! tools = splitWriteTools ()
        let! transfer = transferWriteTools ()
        return!
            Ledger.CommandHandlers.retryCategorizationOrSplitWriteBack
                DateTime.UtcNow
                push
                tools
                transfer
                (Ledger.Events.EntryId entryId)
    }

    // "Erneut senden" am Hinweis "Noch nicht in YNAB" (ledger-cks06): sofortiger Push
    // dieser einen Buchung, danach der Spiegel.
    // Buchung im Kassenbuch erfassen (ledger-at63w).
    addLedgerBooking = fun request -> addLedgerBookingWith liveLedgerBookingPorts (liveBerlinDay ()) DateTime.UtcNow request

    discardCapturedBooking = fun entryId -> discardCapturedBookingWith liveLedgerBookingPorts DateTime.UtcNow entryId

    // Buchung löschen im Detail und Rückgängig (ledger-z6sya, ADR 0092).
    deleteEntry = fun entryId -> deleteEntryWith liveEntryDeletionPorts DateTime.UtcNow entryId

    restoreDeletedEntry = fun entryId -> restoreDeletedEntryWith liveEntryDeletionPorts DateTime.UtcNow entryId

    // Wartende Buchung (ledger-r7h2w, ADR 0093 Punkt 4): „Ist neu“ pusht mit YNAB-Ziel über den Einzel-Push wie
    // „Erneut senden“, ohne Ziel nicht (banking-import-m7b3z). Verwerfen und Rückgängig rufen YNAB nicht.
    confirmEntryIsNew = fun entryId ->
        confirmEntryIsNewWith
            Persistence.Settings.getSetting
            (YnabClient.createTransactionOn YnabClient.sharedHttpClient)
            Ledger.CommandHandlers.triggerMirrorInBackground
            DateTime.UtcNow
            entryId

    discardDuplicateEntry = fun entryId ->
        Ledger.CommandHandlers.discardDuplicateEntry DateTime.UtcNow (Ledger.Events.EntryId entryId)

    restoreDiscardedDuplicate = fun entryId ->
        Ledger.CommandHandlers.restoreDiscardedDuplicate DateTime.UtcNow (Ledger.Events.EntryId entryId)

    revokeCounterpartTakeover = fun entryId ->
        Ledger.CommandHandlers.revokeCounterpartTakeover DateTime.UtcNow (Ledger.Events.EntryId entryId)

    getLedgerBookingDefaults = fun () ->
        Ledger.QueryHandlers.getLedgerBookingDefaultsWith Persistence.Settings.getSetting liveBerlinZone.Value DateTime.UtcNow

    getBookingCategoryForPayee = fun payee ->
        Ledger.QueryHandlers.getBookingCategoryForPayeeWith
            Ledger.Persistence.loadLastPayeeCategory
            Persistence.Rules.getAllRules
            payee

    retryPushToYnab =
        fun entryId ->
            retryPushToYnabWith
                (fun () -> YnabTarget.resolveWith Persistence.Settings.getSetting)
                (entryPushFor (YnabClient.createTransactionOn YnabClient.sharedHttpClient))
                Ledger.CommandHandlers.mirrorYnabBudget
                entryId

    // "Geprüft" für eine ganze Auswahl und das gemeinsame "Rückgängig" (ledger-nhwrt):
    // ein Ereignis je Buchung, ein Sammel-PATCH an YNAB.
    setReviewMarkBatch = fun selection -> async {
        let! push = reviewMarkBatchPush ()
        return! Ledger.CommandHandlers.setReviewMarkBatch DateTime.UtcNow push selection
    }

    restoreReviewMarkBatch = fun items -> async {
        let! push = reviewMarkBatchPush ()
        return! Ledger.CommandHandlers.restoreReviewMarkBatch DateTime.UtcNow push items
    }

    // Kategorie für eine ganze Auswahl und das gemeinsame "Rückgängig" (ledger-w29y6):
    // ein Ereignis je Buchung, ein Sammel-PATCH an YNAB, unter der Schreib-Sperre.
    setEntryCategoryBatch = fun selection target -> async {
        let! push = categoryBatchPush ()
        return! Ledger.CommandHandlers.setEntryCategoryBatch DateTime.UtcNow push selection target
    }

    // Lena fragen: Flag setzen, zurücknehmen und nach YNAB zurückschreiben (ledger-xfjcp,
    // ADR 0056). Kassenbuch zuerst, dann der Push (nur `flag_color`), unter der Schreib-Sperre.
    setLenaFlag = fun entryId target -> async {
        let! push = flagPush ()
        let! lenaColor = Persistence.Settings.getSetting Ledger.CommandHandlers.lenaFlagColorSettingKey
        return!
            Ledger.CommandHandlers.setLenaFlag DateTime.UtcNow push lenaColor (Ledger.Events.EntryId entryId) target
    }

    restoreFlag = fun entryId previous -> async {
        let! push = flagPush ()
        return! Ledger.CommandHandlers.restoreFlag DateTime.UtcNow push (Ledger.Events.EntryId entryId) previous
    }

    retryFlagWriteBack = fun entryId -> async {
        let! push = flagPush ()
        return! Ledger.CommandHandlers.retryFlagWriteBack DateTime.UtcNow push (Ledger.Events.EntryId entryId)
    }

    // Memo bearbeiten (ledger-fa1fp, ADR 0062): Kassenbuch zuerst, dann der Push (nur `memo`),
    // unter der Schreib-Sperre. Das Rückgängig läuft über denselben Befehl.
    setEntryMemo = fun entryId text -> async {
        let! push = memoPush ()
        return! Ledger.CommandHandlers.setEntryMemo DateTime.UtcNow push (Ledger.Events.EntryId entryId) text
    }

    retryMemoWriteBack = fun entryId -> async {
        let! push = memoPush ()
        return! Ledger.CommandHandlers.retryMemoWriteBack DateTime.UtcNow push (Ledger.Events.EntryId entryId)
    }

    // Payee ändern (ledger-fxt09) und entfernen (ledger-pkrwd, `None`): Prüfung an der Grenze, dann
    // Kassenbuch zuerst und der Push (`payee_id` null und `payee_name`, beim Entfernen auch null),
    // unter der Schreib-Sperre. Das Rückgängig läuft über denselben Befehl.
    setEntryPayee = fun entryId payee -> async {
        match Validation.validatePayeeChange entryId payee with
        | Error errors -> return Error (String.concat " " errors)
        | Ok target ->
            let! push = payeePush ()
            return! Ledger.CommandHandlers.setEntryPayee DateTime.UtcNow push (Ledger.Events.EntryId entryId) target
    }

    retryPayeeWriteBack = fun entryId -> async {
        let! push = payeePush ()
        return! Ledger.CommandHandlers.retryPayeeWriteBack DateTime.UtcNow push (Ledger.Events.EntryId entryId)
    }

    // Betrag ändern (ledger-m7mye, ADR 0092): Prüfung an der Grenze, dann Kassenbuch zuerst und der
    // Push (nur `amount`), unter der Schreib-Sperre. Das Rückgängig läuft über denselben Befehl.
    setEntryAmount = fun entryId request -> async {
        match Validation.validateAmountChange request with
        | Error errors -> return Error (String.concat " " errors)
        | Ok amount ->
            let! push = amountPush ()
            let! tools = splitWriteTools ()
            return!
                Ledger.CommandHandlers.setEntryAmount
                    DateTime.UtcNow
                    push
                    (tools |> Option.map (fun t -> t.IsTrackingAccount))
                    (Ledger.Events.EntryId entryId)
                    amount
    }

    retryAmountWriteBack = fun entryId -> async {
        let! push = amountPush ()
        let! tools = splitWriteTools ()
        return!
            Ledger.CommandHandlers.retryAmountWriteBack DateTime.UtcNow push tools (Ledger.Events.EntryId entryId)
    }

    // Betrag und Aufteilung einer aufgeteilten Buchung zusammen, als ein Ersatz (ADR 0092 Punkt 3).
    setEntrySplitsWithAmount = fun entryId request -> async {
        match Validation.validateAmountChange request.Amount with
        | Error errors -> return Error (String.concat " " errors)
        | Ok amount ->
            let! tools = splitWriteTools ()
            return!
                Ledger.CommandHandlers.setEntrySplitsWithAmount
                    DateTime.UtcNow
                    tools
                    (Ledger.Events.EntryId entryId)
                    request.Lines
                    amount
    }

    // Lena fragen für eine ganze Auswahl und das gemeinsame "Rückgängig" (ledger-y54gr):
    // ein Ereignis je Buchung, ein Sammel-PATCH mit nur `flag_color`, unter der Schreib-Sperre.
    setLenaFlagBatch = fun selection target -> async {
        let! push = flagBatchPush ()
        let! lenaColor = Persistence.Settings.getSetting Ledger.CommandHandlers.lenaFlagColorSettingKey
        return! Ledger.CommandHandlers.setLenaFlagBatch DateTime.UtcNow push lenaColor selection target
    }

    restoreFlagBatch = fun items -> async {
        let! push = flagBatchPush ()
        return! Ledger.CommandHandlers.restoreFlagBatch DateTime.UtcNow push items
    }
}

// ============================================
// Budget (budgeting-k7wmd)
// ============================================

/// Die Meldung ohne YNAB-Token in den Settings.
[<Literal>]
let NoYnabToken = "Kein YNAB-Token eingerichtet (Settings)"

/// Die Meldung ohne Standard-Budget in den Settings.
[<Literal>]
let NoYnabBudgetText = "Kein Standard-Budget konfiguriert (Settings)"

/// Der Satz, wenn es kein YNAB-Ziel gibt (`YnabTarget.resolveWith`): ohne Token, ohne Budget oder „BB läuft ohne
/// YNAB.“ (ynab-sync-t62zr).
let noYnabTargetText (reason: YnabTarget.NoTarget) : string =
    match reason with
    | YnabTarget.NoTarget.TokenMissing -> NoYnabToken
    | YnabTarget.NoTarget.BudgetMissing -> NoYnabBudgetText
    | YnabTarget.NoTarget.WithoutYnab -> YnabTarget.WithoutYnabText

/// Wie `withYnabPort`, für einen Befehl, der seine Fehler schon als Satz meldet (Targets nach YNAB,
/// budgeting-e2z7v): ohne Ziel der Satz zum Grund (`noYnabTargetText`), sonst `run` mit dem Port.
let withYnabPortText
    (target: Result<YnabTarget.YnabTarget, YnabTarget.NoTarget>)
    (portFor: string -> YnabBudgetId -> 'port)
    (run: 'port -> Async<Result<'a, string>>)
    : Async<Result<'a, string>> =
    async {
        match target with
        | Error reason -> return Error (noYnabTargetText reason)
        | Ok target -> return! run (portFor target.Token target.Budget)
    }

/// Der Weg über ein vorhandenes YNAB-Ziel ohne Settings und Netz: den Port bauen (`portFor token budgetId`) und `run`
/// damit ausführen. YNAB-Fehler werden lesbar (`ynabErrorText`). Den Fall ohne Ziel haben die Aufrufer vorher
/// entschieden. Generisch über den Port: Budget-Monat, "Targets anwenden" und der Rahmen nutzen ihn.
let withYnabPort
    (target: YnabTarget.YnabTarget)
    (portFor: string -> YnabBudgetId -> 'port)
    (run: 'port -> Async<Result<'a, YnabError>>)
    : Async<Result<'a, string>> =
    async {
        match! run (portFor target.Token target.Budget) with
        | Ok value -> return Ok value
        | Error e -> return Error (ynabErrorText e)
    }

/// Die Lese-Quellen des Rahmens ohne YNAB-Ziel (budgeting-mz7gg): Fenster, BBs Layout und das Ausblenden der Leiste
/// Monatserster aus der Datenbank der Anwendung; jeder YNAB-Aufruf lehnt ab, ohne Netz.
let internal localFramePort : Server.Budgeting.QueryHandlers.BudgetFramePort =
    let refused () = async { return Error (YnabError.RefusedByBb "Ohne YNAB-Ziel fragt BB YNAB nicht.") }
    { FetchMonths = refused
      FetchCategoryPlacements = refused
      LoadMonthWindow = Budgeting.Persistence.loadMonthWindowWith Persistence.getConnection
      HoldMonthWindow = Budgeting.Persistence.holdMonthWindowWith Persistence.getConnection
      LoadCategoryCatalog = Budgeting.Persistence.loadCategoryCatalogWith Persistence.getConnection
      HoldCategoryCatalog = Budgeting.Persistence.holdCategoryCatalogWith Persistence.getConnection
      LoadCategoryLayout = Budgeting.Persistence.loadCategoryLayout
      LoadMonthStartHidden = Server.Budgeting.QueryHandlers.loadMonthStartHidden }

/// Der Rahmen der Budget-Seite (budgeting-g8s3w): mit YNAB-Ziel (`YnabTarget.readWith`) `QueryHandlers.frame` mit dem
/// Port aus `framePortFor`, ohne Ziel `QueryHandlers.frameWithoutYnab` auf `localFramePort` ohne YNAB-Aufruf
/// (budgeting-mz7gg), die Platzierung aus BBs Kategorienliste.
let budgetFrameFor
    (target: YnabTarget.YnabTarget option)
    (framePortFor: string -> YnabBudgetId -> Server.Budgeting.QueryHandlers.BudgetFramePort)
    (today: DateOnly)
    (now: DateTime)
    : Async<Result<Shared.Budgeting.BudgetFrame, string>> =
    async {
        match target with
        | Some target ->
            return! withYnabPort target framePortFor (fun port -> Server.Budgeting.QueryHandlers.frame port today now)
        | None ->
            let! frame =
                Server.Budgeting.QueryHandlers.frameWithoutYnab
                    localFramePort
                    (fun () -> Server.Budgeting.CategoryList.loadWith Persistence.getConnection)
                    today
            return frame |> Result.mapError ynabErrorText
    }

/// Wohin ein Budget-Befehl schreibt (ADR 0112 Punkt 1, budgeting-mz7gg): mit YNAB-Ziel (`YnabTarget.readWith`) der
/// YNAB-Port aus `portFor`, ohne Ziel BBs Monat aus der Kette ab dem Anker mit den Quellen
/// `chainPort` auf der Datenbank hinter `connect` (`QueryHandlers.bbMonthOrStandWith`, laufender Monat aus dem Berliner
/// Tag `today`). Ohne Ziel zieht BB die Grenze, die sonst YNABs 404 zieht (budgeting-wjcqg, ADR 0074 Punkt 3): Ein Monat
/// außerhalb des Fensters der Seite (`QueryHandlers.openMonthsWithoutYnab`) ist `MonthNotOpen`, der Befehl hält nichts
/// fest.
let destinationWith
    (chainPort: Server.Budgeting.QueryHandlers.RunningChainPort)
    (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection)
    (target: YnabTarget.YnabTarget option)
    (portFor: string -> YnabBudgetId -> Server.Budgeting.CommandHandlers.YnabPort)
    (today: DateOnly)
    : Server.Budgeting.CommandHandlers.WriteDestination =
    match target with
    | Some ynab -> Server.Budgeting.CommandHandlers.WithYnab (portFor ynab.Token ynab.Budget)
    | None ->
        Server.Budgeting.CommandHandlers.OnlyInBb (fun monthKey ->
            async {
                let! openMonths =
                    Server.Budgeting.QueryHandlers.openMonthsWithoutYnab (Budgeting.Persistence.loadMonthWindowWith connect) today
                if List.contains monthKey openMonths then
                    return! Server.Budgeting.QueryHandlers.bbMonthOrStandWith (bbChainSourceWith chainPort today) connect monthKey
                else
                    return Error (YnabError.MonthNotOpen monthKey)
            })

/// `destinationWith` auf der Datenbank der Anwendung mit den Quellen aus `liveRunningChainPort`.
let destinationFor
    (target: YnabTarget.YnabTarget option)
    (portFor: string -> YnabBudgetId -> Server.Budgeting.CommandHandlers.YnabPort)
    (today: DateOnly)
    : Server.Budgeting.CommandHandlers.WriteDestination =
    destinationWith liveRunningChainPort Persistence.getConnection target portFor today

/// Führt einen Budget-Befehl mit seinem Ziel aus und macht YNAB-Fehler lesbar (`ynabErrorText`).
let private inDestination
    (destination: Server.Budgeting.CommandHandlers.WriteDestination)
    (run: Server.Budgeting.CommandHandlers.WriteDestination -> Async<Result<'a, YnabError>>)
    : Async<Result<'a, string>> =
    async {
        match! run destination with
        | Ok value -> return Ok value
        | Error e -> return Error (ynabErrorText e)
    }

/// Der Weg der Budget-Seite ohne Settings und Netz: Monat prüfen, dann lesen. Ein abgelehnter Monat
/// fragt YNAB nicht. `now` stempelt Übernahme und Beobachtungen des Lesens (UTC, budgeting-dgrp7), `today` ist der
/// Berliner Kalendertag, sein Monat entscheidet, ob die Target-Übernahme läuft (budgeting-wyhhr). `chain` sind die
/// Quellen von BBs Kette ab dem Anker (budgeting-q2h9k). Ohne YNAB-Ziel (`YnabTarget.readWith`) liest es BBs Monat ohne
/// YNAB-Aufruf (`QueryHandlers.budgetMonthWithoutYnab`, budgeting-mz7gg). Die Kette ist Pflicht: ohne sie fiele der Weg
/// ohne Ziel still auf die Meldung zu Token und Budget zurück.
let budgetMonthFor
    (target: YnabTarget.YnabTarget option)
    (monthKeyText: string)
    (portFor: string -> YnabBudgetId -> Server.Budgeting.CommandHandlers.YnabPort)
    (chain: Server.Budgeting.QueryHandlers.RunningChainSource)
    (today: DateOnly)
    (now: DateTime)
    : Async<Result<Shared.Budgeting.BudgetMonth, string>> =
    async {
        match Validation.validateMonthKey monthKeyText with
        | Error message -> return Error message
        | Ok key ->
            match target with
            | None ->
                let! month =
                    Server.Budgeting.QueryHandlers.budgetMonthWithoutYnab
                        chain
                        Server.Budgeting.CommandHandlers.liveLedgerActivityPort
                        Persistence.getConnection
                        key
                return month |> Result.mapError ynabErrorText
            | Some target ->
                return! withYnabPort target portFor (fun port -> Server.Budgeting.QueryHandlers.budgetMonth (Some chain) port now (Server.Budgeting.Domain.currentMonthKey today) key)
    }

/// Das Nachziehen der Budget-Seite ohne Settings und Netz (budgeting-ffjk9): Monat prüfen, dann
/// `QueryHandlers.syncMonth` mit YNAB-Port und Rahmen-Port. Ein abgelehnter Monat fragt YNAB nicht. `now` ist die Uhr
/// der Frische (UTC) und stempelt das Beobachten, `today` ist der Berliner Kalendertag für die Target-Übernahme
/// (budgeting-wyhhr). `chain` sind die Quellen des laufenden Vergleichs (budgeting-q2h9k). Ohne YNAB-Ziel meldet es
/// „unverändert“ ohne YNAB-Aufruf (budgeting-mz7gg).
let syncBudgetMonthFor
    (target: YnabTarget.YnabTarget option)
    (monthKeyText: string)
    (portFor: string -> YnabBudgetId -> Server.Budgeting.CommandHandlers.YnabPort)
    (framePortFor: string -> YnabBudgetId -> Server.Budgeting.QueryHandlers.BudgetFramePort)
    (chain: Server.Budgeting.QueryHandlers.RunningChainSource)
    (today: DateOnly)
    (now: DateTime)
    : Async<Result<Shared.Budgeting.BudgetMonthSync, string>> =
    async {
        match Validation.validateMonthKey monthKeyText with
        | Error message -> return Error message
        | Ok key ->
            match target with
            | None ->
                // Ohne YNAB-Ziel gibt es nichts nachzuziehen (budgeting-mz7gg): kein YNAB-Aufruf, die Seite behält ihren
                // Stand.
                return Ok Shared.Budgeting.MonthUnchanged
            | Some target ->
                return!
                    withYnabPort target (fun token budgetId -> portFor token budgetId, framePortFor token budgetId) (fun (port, framePort) ->
                        Server.Budgeting.QueryHandlers.syncMonth (Some chain) port framePort now (Server.Budgeting.Domain.currentMonthKey today) key)
    }

/// Prüft den Monat von "Targets anwenden" gegen den laufenden Monat.
let private targetsMonthKey (today: DateOnly) (monthKeyText: string) : Result<string, string> =
    Validation.validateTargetsMonth (Server.Budgeting.Domain.currentMonthKey today) monthKeyText

/// Vorschau von "Targets anwenden" ohne Settings und Netz. Der Monat wird zuerst geprüft: ein
/// abgelehnter Monat fragt YNAB nicht.
let previewTargetsWith
    (target: YnabTarget.YnabTarget option)
    (portFor: string -> YnabBudgetId -> Server.Budgeting.CommandHandlers.YnabPort)
    (today: DateOnly)
    (now: DateTime)
    (monthKeyText: string)
    : Async<Result<Shared.Budgeting.TargetPreview, string>> =
    async {
        match targetsMonthKey today monthKeyText with
        | Error message -> return Error message
        | Ok key ->
            return!
                inDestination (destinationFor target portFor today) (fun destination ->
                    Server.Budgeting.CommandHandlers.previewIn
                        Server.Budgeting.CommandHandlers.liveLedgerActivityPort
                        Persistence.getConnection
                        destination
                        now
                        (Server.Budgeting.Domain.currentMonthKey today)
                        key)
    }

/// "Übernehmen" von "Targets anwenden" ohne Settings und Netz, Prüfung wie `previewTargetsWith` und dazu die
/// Befehls-Id der Vorschau.
/// `today` ist der Kalendertag in Berlin für die Monatsart, `now` stempelt die Bewegung (UTC).
let applyTargetsWith
    (target: YnabTarget.YnabTarget option)
    (portFor: string -> YnabBudgetId -> Server.Budgeting.CommandHandlers.YnabPort)
    (today: DateOnly)
    (now: DateTime)
    (monthKeyText: string)
    (shown: Shared.Budgeting.TargetPreview)
    : Async<Result<Shared.Budgeting.ApplyResult, string>> =
    async {
        let current = Server.Budgeting.Domain.currentMonthKey today
        match Validation.validateTargetsApply current monthKeyText shown with
        | Error errors -> return Error (String.concat " " errors)
        | Ok key ->
            return!
                inDestination (destinationFor target portFor today) (fun destination ->
                    Server.Budgeting.CommandHandlers.applyIn
                        Server.Budgeting.CommandHandlers.liveLedgerActivityPort
                        Persistence.getConnection
                        destination
                        now
                        current
                        key
                        shown)
    }

/// "Erneut senden" von "Targets anwenden" ohne Settings und Netz: die Id der Anwendung prüfen, dann
/// `CommandHandlers.retryFailedIn` mit dem Ziel aus `destinationFor` (ohne YNAB-Ziel nur der Bericht aus BB,
/// budgeting-mz7gg). `today` ist der Berliner Kalendertag, `now` die Uhr (UTC).
let retryFailedTargetsWith
    (target: YnabTarget.YnabTarget option)
    (portFor: string -> YnabBudgetId -> Server.Budgeting.CommandHandlers.YnabPort)
    (today: DateOnly)
    (now: DateTime)
    (applicationIdText: string)
    : Async<Result<Shared.Budgeting.ApplyReport, string>> =
    async {
        match Validation.parseApplicationId applicationIdText with
        | Error message -> return Error message
        | Ok applicationId ->
            return!
                inDestination (destinationFor target portFor today) (fun destination ->
                    Server.Budgeting.CommandHandlers.retryFailedIn Persistence.getConnection destination now applicationId)
    }

/// Der Weg von "Verschieben" ohne Settings und Netz. Der Monat kommt vom Client (`BudgetMonth.Month`,
/// budgeting-nfrds): der Server löst ihn nicht über die Uhr auf, sonst schriebe ein Sheet, das über
/// den Monatswechsel offen stand, in einen anderen Monat, als es zeigt. Geprüft wird vor allem
/// anderen: was hier scheitert, liest YNAB nicht und hält nichts fest. `today` (Berliner Kalendertag) bestimmt nur, ob
/// die Target-Übernahme beim Planen läuft (budgeting-wyhhr), nicht den Monat des Auftrags.
let moveMoneyWith
    (target: YnabTarget.YnabTarget option)
    (portFor: string -> YnabBudgetId -> Server.Budgeting.CommandHandlers.YnabPort)
    (today: DateOnly)
    (now: DateTime)
    (monthKeyText: string)
    (request: Shared.Budgeting.MoveRequest)
    : Async<Result<Shared.Budgeting.ApplyReport, string>> =
    async {
        match Validation.validateMoveRequest monthKeyText request with
        | Error errors -> return Error (String.concat " " errors)
        | Ok () ->
            let! result =
                inDestination (destinationFor target portFor today) (fun destination ->
                    Server.Budgeting.CommandHandlers.moveMoneyIn Persistence.getConnection destination now (Server.Budgeting.Domain.currentMonthKey today) monthKeyText request)
            return result |> Result.bind id
    }

/// Der Weg von Zuweisen ohne Settings und Netz (ADR 0078). `today` wie bei `moveMoneyWith`.
let assignMoneyWith
    (target: YnabTarget.YnabTarget option)
    (portFor: string -> YnabBudgetId -> Server.Budgeting.CommandHandlers.YnabPort)
    (today: DateOnly)
    (now: DateTime)
    (monthKeyText: string)
    (request: Shared.Budgeting.AssignRequest)
    : Async<Result<Shared.Budgeting.ApplyReport, string>> =
    async {
        match Validation.validateAssignRequest monthKeyText request with
        | Error errors -> return Error (String.concat " " errors)
        | Ok () ->
            let! result =
                inDestination (destinationFor target portFor today) (fun destination ->
                    Server.Budgeting.CommandHandlers.assignMoneyIn Persistence.getConnection destination now (Server.Budgeting.Domain.currentMonthKey today) monthKeyText request)
            return result |> Result.bind id
    }

/// Der Weg von Ausgleichen ohne Settings und Netz (budgeting-q8m4z, ADR 0104). Der Monat kommt vom Client wie bei
/// `moveMoneyWith`; geprüft wird vor allem anderen. `today` wie bei `moveMoneyWith`.
let assignManyWith
    (target: YnabTarget.YnabTarget option)
    (portFor: string -> YnabBudgetId -> Server.Budgeting.CommandHandlers.YnabPort)
    (today: DateOnly)
    (now: DateTime)
    (monthKeyText: string)
    (request: Shared.Budgeting.AssignManyRequest)
    : Async<Result<Shared.Budgeting.ApplyReport, string>> =
    async {
        match Validation.validateAssignManyRequest monthKeyText request with
        | Error errors -> return Error (String.concat " " errors)
        | Ok () ->
            let! result =
                inDestination (destinationFor target portFor today) (fun destination ->
                    Server.Budgeting.CommandHandlers.assignManyIn Persistence.getConnection destination now (Server.Budgeting.Domain.currentMonthKey today) monthKeyText request)
            return result |> Result.bind id
    }

/// Der Weg von Target pausieren und Pause aufheben ohne Settings und Netz (budgeting-t6p8z, ADR 0079).
/// Geprüft wird vor allem anderen, ein vergangener Monat liest YNAB nicht. `today` ist der Kalendertag in
/// Berlin für die Monatsart, `now` stempelt das Ereignis (UTC).
let setTargetPauseWith
    (target: YnabTarget.YnabTarget option)
    (portFor: string -> YnabBudgetId -> Server.Budgeting.CommandHandlers.YnabPort)
    (today: DateOnly)
    (now: DateTime)
    (monthKeyText: string)
    (request: Shared.Budgeting.TargetPauseRequest)
    : Async<Result<Shared.Budgeting.PauseSource option, string>> =
    async {
        let current = Server.Budgeting.Domain.currentMonthKey today
        match Validation.validateTargetPauseRequest current monthKeyText request with
        | Error errors -> return Error (String.concat " " errors)
        | Ok () ->
            let! result =
                inDestination (destinationFor target portFor today) (fun destination ->
                    Server.Budgeting.CommandHandlers.setTargetPauseIn
                        Persistence.getConnection
                        Budgeting.Persistence.loadPausedCategories
                        destination
                        now
                        current
                        monthKeyText
                        request)
            return result |> Result.bind id
    }

/// Der Weg von Target ändern und entfernen (budgeting-k8wq3, ADR 0080). Seit budgeting-eh8xe nur in BB: kein
/// YNAB, deshalb auch keine Einrichtung nötig. Geprüft wird vor allem anderen. `today` ist der Kalendertag in
/// Berlin für die Monatsart, `now` stempelt die Target-Änderung (UTC).
let changeCategoryTargetWith
    (change: DateTime -> string -> string -> Shared.Budgeting.TargetChangeRequest -> Async<Result<Result<Shared.Budgeting.TargetChangeResult, string>, YnabError>>)
    (today: DateOnly)
    (now: DateTime)
    (monthKeyText: string)
    (request: Shared.Budgeting.TargetChangeRequest)
    : Async<Result<Shared.Budgeting.TargetChangeResult, string>> =
    async {
        let current = Server.Budgeting.Domain.currentMonthKey today
        match Validation.validateTargetChange current monthKeyText request with
        | Error errors -> return Error (String.concat " " errors)
        | Ok () ->
            match! change now current monthKeyText request with
            | Error e -> return Error (ynabErrorText e)
            | Ok result -> return result
    }

/// Der Tab Historie ohne feste Lese-Quellen (budgeting-dyn8g). Die Grenze prüft wie beim
/// Kategorie-Detail und meldet alle Fehler zugleich; eine unbekannte Kategorie ist kein Fehler, sie hat
/// keine Bewegungen und keine Ausgaben. Das YNAB-Ziel (`YnabTarget.readWith`, ADR 0112 Punkt 1) liest sie je Anfrage
/// einmal aus `setting`: ohne Ziel heißt ein fehlendes Ergebnis „geschrieben“ (budgeting-h4r7n).
let categoryHistoryWith
    (setting: string -> Async<string option>)
    (port: Server.Budgeting.QueryHandlers.HistoryPort)
    (query: CategoryMonthQuery)
    : Async<Result<Shared.Budgeting.CategoryHistory, string>> =
    async {
        match Validation.validateCategoryMonthQuery query with
        | Error errors -> return Error (String.concat " " errors)
        | Ok firstDay ->
            let! ynabTargetActive = YnabTarget.activeWith setting
            return! Server.Budgeting.QueryHandlers.categoryHistory port ynabTargetActive query.CategoryId firstDay
    }

/// Die allgemeine Historie (budgeting-h7q4v) mit dem YNAB-Ziel aus `setting`, je Anfrage einmal gelesen, wie
/// `categoryHistoryWith`.
let budgetHistoryWith
    (setting: string -> Async<string option>)
    (port: Server.Budgeting.QueryHandlers.HistoryPort)
    : Async<Result<Shared.Budgeting.HistoryEntry list, string>> =
    async {
        let! ynabTargetActive = YnabTarget.activeWith setting
        return! Server.Budgeting.QueryHandlers.budgetHistory port ynabTargetActive
    }

/// Der Report „Einnahmen und Ausgaben“ ohne feste Lese-Quellen (budgeting-t5ke3): Zeitraum an der Grenze prüfen, alle
/// Fehler zugleich, dann lesen. `today` ist der Berliner Kalendertag. Kein YNAB.
let incomeExpenseReportWith
    (port: Server.Budgeting.QueryHandlers.IncomeExpensePort)
    (today: DateOnly)
    (query: Shared.Budgeting.IncomeExpenseQuery)
    : Async<Result<Shared.Budgeting.IncomeExpenseReport, string>> =
    async {
        match Validation.validateIncomeExpenseQuery query with
        | Error errors -> return Error (String.concat " " errors)
        | Ok (first, last) -> return! Server.Budgeting.QueryHandlers.incomeExpenseReportWith port today first last
    }

/// Targets prüfen ohne Settings und Netz (budgeting-p2zr6): über Token und Budget den Port bauen, dann
/// lesen. `today` ist der Berliner Kalendertag.
/// Ohne YNAB-Ziel (`YnabTarget.readWith`, budgeting-mz7gg) liest es über `withoutYnab`, ohne YNAB-Aufruf.
let targetCheckWith
    (target: YnabTarget.YnabTarget option)
    (portFor: string -> YnabBudgetId -> Server.Budgeting.QueryHandlers.TargetCheckPort)
    (withoutYnab: Server.Budgeting.QueryHandlers.TargetCheckPort)
    (today: DateOnly)
    : Async<Result<Shared.Budgeting.TargetCheckData, string>> =
    async {
        match target with
        | None -> return! Server.Budgeting.QueryHandlers.targetCheck withoutYnab today
        | Some target ->
            let! result =
                withYnabPort target portFor (fun port ->
                    async {
                        let! data = Server.Budgeting.QueryHandlers.targetCheck port today
                        return Ok data
                    })
            return result |> Result.bind id
    }

/// Der YNAB-Port der Server-Abläufe: echter Client für Lesen, Zuweisen und die Goals der Target-Übernahme.
let private livePort (token: string) (budgetId: YnabBudgetId) : Server.Budgeting.CommandHandlers.YnabPort =
    { FetchMonth = fun monthKey -> YnabClient.getMonth token budgetId monthKey
      SetAssigned = fun monthKey categoryId milliunits -> YnabClient.setAssigned token budgetId monthKey categoryId milliunits
      WriteGoal = fun categoryId patch -> YnabClient.patchCategoryGoal token budgetId categoryId patch
      FetchCategoryGoals = fun () -> YnabClient.getCategoryGoals token budgetId }

/// Die Lese-Quellen des Rahmens (budgeting-g8s3w, budgeting-yx51n): Fenster, Platzierung, BBs Layout und das
/// Ausblenden der Leiste Monatserster aus der Datenbank der Anwendung, der echte Client für Monatsfenster und
/// Platzierung nur ohne YNAB-Stand. `internal` für den Test der Verdrahtung (ohne YNAB-Aufruf).
let internal liveFramePort (token: string) (budgetId: YnabBudgetId) : Server.Budgeting.QueryHandlers.BudgetFramePort =
    { FetchMonths = fun () -> YnabClient.getMonths token budgetId
      FetchCategoryPlacements = fun () -> YnabClient.getCategoryPlacements token budgetId
      LoadMonthWindow = Budgeting.Persistence.loadMonthWindowWith Persistence.getConnection
      HoldMonthWindow = Budgeting.Persistence.holdMonthWindowWith Persistence.getConnection
      LoadCategoryCatalog = Budgeting.Persistence.loadCategoryCatalogWith Persistence.getConnection
      HoldCategoryCatalog = Budgeting.Persistence.holdCategoryCatalogWith Persistence.getConnection
      LoadCategoryLayout = Budgeting.Persistence.loadCategoryLayout
      LoadMonthStartHidden = Server.Budgeting.QueryHandlers.loadMonthStartHidden }

/// "Ausblenden" an der Leiste Monatserster ohne Netz (budgeting-m3x7f): Monat prüfen (laufender oder kommender, gemessen
/// am Berliner `today`), dann über `CommandHandlers.hideMonthStartWith` festhalten. `connect` liefert die Datenbank,
/// `now` stempelt den Zeitpunkt (UTC).
let hideMonthStartWith
    (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection)
    (today: DateOnly)
    (now: DateTime)
    (monthKeyText: string)
    : Async<Result<unit, string>> =
    async {
        match Validation.validateMonthStartMonth (Server.Budgeting.Domain.currentMonthKey today) monthKeyText with
        | Error message -> return Error message
        | Ok key -> return! Server.Budgeting.CommandHandlers.hideMonthStartWith connect now key
    }

/// Token und Budget der Übernahme, Referenz und Anker im Hintergrund nach der einen Entscheidung „YNAB-Ziel“
/// (`YnabTarget.resolveWith`), ohne Ziel der Grund: fehlt, leer, nur Leerzeichen, oder BB läuft ohne YNAB
/// (ynab-sync-t62zr).
let ynabAccessWith
    (setting: string -> Async<string option>)
    : Async<Result<Server.Budgeting.TakeoverWorker.YnabAccess, YnabTarget.NoTarget>> =
    async {
        let! target = YnabTarget.resolveWith setting
        return target |> Result.map (fun t -> { Token = t.Token; Budget = t.Budget } : Server.Budgeting.TakeoverWorker.YnabAccess)
    }

/// Die Ports der Übernahme im Hintergrund (budgeting-dkjc5): echte Settings, echter Client für Monatsfenster und
/// Monat, echte Datenbank. `Program.fs` übergibt ihn an `TakeoverWorker`; Tests nutzen eigene Ports.
let liveTakeoverPort : Server.Budgeting.TakeoverWorker.TakeoverPort =
    { Settings = fun () -> ynabAccessWith Persistence.Settings.getSetting
      FetchMonths = fun token budgetId -> YnabClient.getMonths token budgetId
      FetchMonth = fun token budgetId monthKey -> YnabClient.getMonth token budgetId monthKey
      LoadTakenOver = Budgeting.Persistence.loadTakenOverMonths
      EnsureTakenOver = Server.Budgeting.CommandHandlers.ensureTakenOver }

/// Die Ports der YNAB-Referenz im laufenden Server (budgeting-r6c4t, budgeting-f9m2x, ADR 0107 Punkt 3): Datenbank
/// der Anwendung, Settings wie die Übernahme, das Kettenende per `GET /months`, ein Monat per `GET /months/{m}`, das
/// Kassenbuch über `liveLedgerInputPort`.
let liveReferencePort : Server.Budgeting.ReferenceWorker.ReferencePort =
    Server.Budgeting.ReferenceWorker.referencePortWith
        Persistence.getConnection
        (fun () -> ynabAccessWith Persistence.Settings.getSetting)
        (fun token budgetId monthKey -> YnabClient.getMonth token budgetId monthKey)
        (fun token budgetId -> YnabClient.getMonths token budgetId)
        liveLedgerInputPort

/// Der laufende Monat am Berliner Kalendertag des Zeitpunkts `now` (UTC). Gemeinsam für Budget-Seite und Kategorien.
let private berlinMonthKey (berlinZone: TimeZoneInfo) (now: DateTime) : string =
    Server.Budgeting.Domain.currentMonthKey (Server.Budgeting.Domain.berlinToday berlinZone now)

/// Die Budget-Seite ohne Settings, Netz und Uhr: liest den Monat live aus YNAB. Nur "Targets
/// anwenden" und "Verschieben" schreiben (nach YNAB und in die Budget-Bewegungen), "Target pausieren"
/// schreibt nur in BB. "Verschieben"
/// braucht keinen Berliner Tag: der Monat kommt vom Client, die Uhr stempelt nur die Bewegung.
let budgetApiWith
    (setting: string -> Async<string option>)
    (portFor: string -> YnabBudgetId -> Server.Budgeting.CommandHandlers.YnabPort)
    (framePortFor: string -> YnabBudgetId -> Server.Budgeting.QueryHandlers.BudgetFramePort)
    (utcNow: unit -> DateTime)
    (berlinZone: TimeZoneInfo)
    : BudgetApi =
    // Die eine Entscheidung „YNAB-Ziel“ je Anfrage (ADR 0112 Punkt 1): mit dem Schalter „ohne YNAB“ gibt es kein Ziel
    // (ynab-sync-t62zr).
    let ynabTarget () = YnabTarget.readWith setting
    let today () = Server.Budgeting.Domain.berlinToday berlinZone (utcNow ())
    // Liest die Uhr einmal: UTC-Zeitpunkt und Berliner Tag aus demselben Aufruf. So fallen in der Sekunde des
    // Berliner Monatswechsels Kettenende und Monat der Target-Übernahme nicht auseinander.
    let clock () =
        let now = utcNow ()
        Server.Budgeting.Domain.berlinToday berlinZone now, now
    // BBs Kette ab dem Anker für das Nachziehen (budgeting-q2h9k): dieselbe Quelle wie die Befehle ohne YNAB-Ziel
    // (`bbChainSource`), der laufende Monat bestimmt das Kettenende BB. Lesen und Targets prüfen nehmen dieselbe Kette
    // gemessen (`timedBbChainSource`, budgeting-j0n8b).
    let runningChain (day: DateOnly) : Server.Budgeting.QueryHandlers.RunningChainSource = bbChainSource day

    // Ladezeit im Server-Log (budgeting-j0n8b): je Anfrage ein eigener Timer, nach der Anfrage genau eine Zeile.
    // `gesamt_ms` beginnt erst hier, ohne das Lesen des YNAB-Ziels davor (`ynabTarget ()`) und ohne die Serialisierung
    // durch Fable.Remoting danach.
    let newTimer () = Server.Budgeting.ReadTiming.ReadTimer(Diagnostics.Stopwatch.GetTimestamp, Diagnostics.Stopwatch.Frequency)
    let timedRead timer request shape (target: YnabTarget.YnabTarget option) work =
        Server.Budgeting.ReadTiming.timedRead (eprintfn "%s") timer request shape target.IsSome work
    { getBudgetFrame = fun () -> async {
        let! target = ynabTarget ()
        return!
            timedRead (newTimer ()) "getBudgetFrame" Server.Budgeting.ReadTiming.TotalOnly target (fun () ->
                budgetFrameFor target framePortFor (today ()) (utcNow ()))
      }

      getBudgetMonth = fun monthKeyText -> async {
        let! target = ynabTarget ()
        let day, now = clock ()
        let timer = newTimer ()
        let month = Server.Budgeting.ReadTiming.monthOfValidated (Validation.validateMonthKey monthKeyText)
        return!
            timedRead timer "getBudgetMonth" (Server.Budgeting.ReadTiming.ChainRead month) target (fun () ->
                budgetMonthFor target monthKeyText portFor (timedBbChainSource timer day) day now)
      }

      syncBudgetMonth = fun monthKeyText -> async {
        let! target = ynabTarget ()
        let day, now = clock ()
        return! syncBudgetMonthFor target monthKeyText portFor framePortFor (runningChain day) day now
      }

      previewTargets = fun monthKeyText -> async {
        let! target = ynabTarget ()
        return! previewTargetsWith target portFor (today ()) (utcNow ()) monthKeyText
      }

      applyTargets = fun monthKeyText shown -> async {
        let! target = ynabTarget ()
        return! applyTargetsWith target portFor (today ()) (utcNow ()) monthKeyText shown
      }

      retryFailedTargets = fun applicationIdText -> async {
        let! target = ynabTarget ()
        return! retryFailedTargetsWith target portFor (today ()) (utcNow ()) applicationIdText
      }

      moveMoney = fun monthKeyText request -> async {
        let! target = ynabTarget ()
        return! moveMoneyWith target portFor (today ()) (utcNow ()) monthKeyText request
      }

      assignMoney = fun monthKeyText request -> async {
        let! target = ynabTarget ()
        return! assignMoneyWith target portFor (today ()) (utcNow ()) monthKeyText request
      }

      assignMany = fun monthKeyText request -> async {
        let! target = ynabTarget ()
        return! assignManyWith target portFor (today ()) (utcNow ()) monthKeyText request
      }

      setTargetPause = fun monthKeyText request -> async {
        let! target = ynabTarget ()
        return! setTargetPauseWith target portFor (today ()) (utcNow ()) monthKeyText request
      }

      changeCategoryTarget = fun monthKeyText request -> async {
        // BB führt: ohne YNAB-Ziel gilt das Target nur in BB, ohne Senden und ohne Fehlschlag (budgeting-mz7gg).
        let! target = ynabTarget ()
        let goals = target |> Option.map (fun target -> portFor target.Token target.Budget)
        return! changeCategoryTargetWith (Server.Budgeting.CommandHandlers.changeTargetIn Persistence.getConnection goals) (today ()) (utcNow ()) monthKeyText request
      }

      retryTargetToYnab = fun categoryId -> async {
        match Validation.validateTargetRetry categoryId with
        | Error errors -> return Error (String.concat " " errors)
        | Ok () ->
            let! target = YnabTarget.resolveWith setting
            return!
                withYnabPortText target portFor (fun port ->
                    Server.Budgeting.CommandHandlers.retryTargetWrite port (utcNow ()) categoryId)
      }

      writeAllTargetsToYnab = fun () -> async {
        let! target = YnabTarget.resolveWith setting
        return!
            withYnabPortText target portFor (fun port ->
                Server.Budgeting.CommandHandlers.writeAllTargets port (utcNow ()))
      }

      getRecentMoveCategories = fun () -> Server.Budgeting.QueryHandlers.recentMoveCategories ()

      getCategoryHistory = categoryHistoryWith setting Server.Budgeting.QueryHandlers.liveHistoryPort

      getBudgetHistory = fun () -> budgetHistoryWith setting Server.Budgeting.QueryHandlers.liveHistoryPort

      getTargetCheck = fun () -> async {
        let! target = ynabTarget ()
        let portFor token budgetId =
            Server.Budgeting.QueryHandlers.liveTargetCheckPort (portFor token budgetId) utcNow (fun () -> berlinMonthKey berlinZone (utcNow ()))
        let day = today ()
        let timer = newTimer ()
        let month = Server.Budgeting.Domain.currentMonthKey day
        return!
            timedRead timer "getTargetCheck" (Server.Budgeting.ReadTiming.ChainRead month) target (fun () ->
                targetCheckWith target portFor (Server.Budgeting.QueryHandlers.bbTargetCheckPort (timedBbChainSource timer day)) day)
      }

      getIncomeExpenseReport =
        fun query -> incomeExpenseReportWith Server.Budgeting.QueryHandlers.liveIncomeExpensePort (today ()) query

      hideMonthStart = fun monthKeyText -> hideMonthStartWith Persistence.getConnection (today ()) (utcNow ()) monthKeyText

      getPinnedCategories = fun () -> Server.Budgeting.Categories.pinnedCategoriesWith Persistence.getConnection

      setPinnedCategories =
        fun categoryIds ->
            Server.Budgeting.Categories.setPinnedCategoriesWith
                Persistence.getConnection
                (fun () -> async {
                    let! names = Ledger.Persistence.loadCategoryNames ()
                    return names |> Map.keys |> Set.ofSeq })
                (utcNow ())
                categoryIds }

/// Die Budget-Seite mit den echten YNAB-Ports. Die Settings kommen als Parameter, damit der
/// Integrationstest den Live-Anschluss ohne Eintrag in der Datenbank prüfen kann.
let liveBudgetApi (setting: string -> Async<string option>) (berlinZone: TimeZoneInfo) : BudgetApi =
    budgetApiWith setting livePort liveFramePort (fun () -> DateTime.UtcNow) berlinZone

/// Die Budget-Seite der laufenden App. `berlinZone` wie in `webApp`.
let budgetApi (berlinZone: TimeZoneInfo) : BudgetApi =
    liveBudgetApi Persistence.Settings.getSetting berlinZone

// ============================================
// Kategorien verwalten (budgeting-pscgb, ADR 0088 Punkt 1)
// ============================================

/// Der YNAB-Port der Seite Kategorien: die vier Schreibaufrufe des echten Clients (budgeting-w6s2a). Gelesen wird nur
/// BBs Kategorienliste. `internal` für den Strukturwächter der Verdrahtung (ohne YNAB-Aufruf).
let internal liveCategoryAdminPort (token: string) (budgetId: YnabBudgetId) : Server.Budgeting.Categories.CategoryPort =
    { CreateCategory = fun groupId name -> YnabClient.createCategory token budgetId groupId name
      UpdateCategory = fun categoryId patch -> YnabClient.patchCategory token budgetId categoryId patch
      CreateGroup = fun name -> YnabClient.createCategoryGroup token budgetId name
      UpdateGroup = fun groupId name -> YnabClient.updateCategoryGroup token budgetId groupId name }

/// Die Seite Kategorien ohne Settings und Netz. Name und Ziel prüfen die Befehle gegen BBs Kategorienliste und melden
/// alle Gründe zusammen, bevor YNAB gefragt wird (`Validation.validateCategorySave`). `connect` ist die Datenbank für BBs Kategorienliste, `ledger_categories`, BBs Deaktivieren
/// und Reihenfolge und den gespeicherten Stand des laufenden Monats; `ledger` liefert die Aktivität des Kassenbuchs für
/// BBs Verfügbar beim Deaktivieren (`QueryHandlers.pickerFiguresWith`, budgeting-w6s2a). Das YNAB-Ziel der Schreibwege
/// entscheidet allein `Categories.ynabTarget` aus dem Ziel (`YnabTarget.readWith`); ohne Ziel schreibt BB nur lokal. `newId` vergibt die
/// Id ohne YNAB-Ziel, `utcNow` ist die Uhr, `berlinZone` bestimmt den laufenden Monat.
let categoryApiWith
    (setting: string -> Async<string option>)
    (portFor: string -> YnabBudgetId -> Server.Budgeting.Categories.CategoryPort)
    (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection)
    (ledger: Server.Budgeting.CommandHandlers.LedgerActivityPort)
    (newId: unit -> Guid)
    (utcNow: unit -> DateTime)
    (berlinZone: TimeZoneInfo)
    : CategoryApi =
    let local run =
        async {
            match! run with
            | Ok value -> return Ok value
            | Error e -> return Error (ynabErrorText e)
        }
    let withTarget run =
        async {
            let! target = YnabTarget.readWith setting
            return! local (run (Server.Budgeting.Categories.ynabTarget target portFor))
        }
    let refused (errors: string list) = async { return Error (String.concat " " errors) }
    let currentMonth () = berlinMonthKey berlinZone (utcNow ())
    let figures monthKey () = pickerFiguresOn liveLedgerInputPort ledger connect monthKey
    { getCategoryGroups = fun () -> local (Server.Budgeting.Categories.groupsWith connect)
      saveCategory =
        fun save -> withTarget (fun target -> Server.Budgeting.Categories.saveCategory connect target newId (utcNow ()) save)
      saveCategoryGroup =
        fun save -> withTarget (fun target -> Server.Budgeting.Categories.saveCategoryGroup connect target newId (utcNow ()) save)
      setCategoryActive =
        fun save ->
            match Validation.validateCategoryActiveSave save with
            | Error errors -> refused errors
            | Ok () ->
                let month = currentMonth ()
                local (Server.Budgeting.Categories.setCategoryActiveWith connect (figures month) month (utcNow ()) save)
      setCategoryOrder = fun save -> local (Server.Budgeting.Categories.setCategoryOrderWith connect (utcNow ()) save)
      setCategoryGroupActive =
        fun save ->
            match Validation.validateCategoryGroupActiveSave save with
            | Error errors -> refused errors
            | Ok () ->
                let month = currentMonth ()
                local (Server.Budgeting.Categories.setCategoryGroupActiveWith connect (figures month) month (utcNow ()) save) }

/// Die Seite Kategorien der laufenden App.
let categoryApi (berlinZone: TimeZoneInfo) : CategoryApi =
    categoryApiWith
        Persistence.Settings.getSetting
        liveCategoryAdminPort
        Persistence.getConnection
        Server.Budgeting.CommandHandlers.liveLedgerActivityPort
        Guid.NewGuid
        (fun () -> DateTime.UtcNow)
        berlinZone

// ============================================
// HTTP Handler
// ============================================

open Giraffe

let private routeBuilder typeName methodName = $"/api/{typeName}/{methodName}"

/// Was der Fehlerhandler von Fable.Remoting aus einer Ausnahme macht (infrastructure-vp308): Methode,
/// Kennung und die ganze Ausnahme mit Stacktrace gehen ins Server-Log, an den Client geht nur ein fester
/// Satz mit der Kennung. Vorher kam `Propagate ex`, der Rumpf trug Typ, Meldung und Stacktrace mit
/// Dateipfaden des Servers. `newId` liefert die Kennung, `log` schreibt eine Zeile ins Server-Log.
let remotingErrorResult (newId: unit -> string) (log: string -> unit) (methodName: string) (ex: exn) : ErrorResult =
    let id = newId ()
    log $"Fable.Remoting ERROR in {methodName} (Kennung {id}): {ex}"
    Propagate $"Interner Fehler im Server (Kennung {id}), Details stehen im Server-Log."

/// Eine kurze Kennung je Ausnahme, damit sich Meldung im Browser und Zeile im Log finden.
let private newErrorId () : string = Guid.NewGuid().ToString("N").Substring(0, 8)

let private errorHandler (ex: exn) (routeInfo: RouteInfo<'a>) =
    remotingErrorResult newErrorId (printfn "%s") routeInfo.methodName ex

// ============================================
// Umschalten auf „ohne YNAB“ (ynab-sync-f21nv)
// ============================================

/// Das Umschalten auf „ohne YNAB“ ohne Settings und Netz: der Zeitpunkt aus `utcNow`, der laufende Monat nach Berliner
/// Kalender, Verfügbar beim Deaktivieren wie auf der Seite Kategorien (`pickerFiguresOn`, Kassenbuch über `ledger`),
/// der letzte Spiegel-Lauf über `lastMirror` (live `Ledger.CommandHandlers.mirrorYnabBudget`, der Weg von „Jetzt
/// spiegeln“). Den Ablauf trägt `LeaveYnab.leaveYnabWith`.
let leaveYnabApiWith
    (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection)
    (lastMirror: unit -> Async<Result<'summary, string>>)
    (ledger: Server.Budgeting.CommandHandlers.LedgerActivityPort)
    (utcNow: unit -> DateTime)
    (berlinZone: TimeZoneInfo)
    (withLastMirror: bool)
    : Async<Result<LeaveYnabResult, LeaveYnabError>> =
    let now = utcNow ()
    let month = berlinMonthKey berlinZone now
    LeaveYnab.leaveYnabWith
        connect
        lastMirror
        (fun () -> pickerFiguresOn liveLedgerInputPort ledger connect month)
        month
        now
        withLastMirror

/// Die Einstellungen der laufenden App. `berlinZone` bestimmt beim Umschalten auf „ohne YNAB“ den laufenden Monat.
let settingsApi (berlinZone: TimeZoneInfo) : SettingsApi = {
    getLenaFlagSettings = fun () -> Ledger.QueryHandlers.getLenaFlagSettings ()

    saveLenaFlagColor = saveLenaFlagColorWith Ledger.CommandHandlers.saveLenaFlagColor

    getSettings = fun () -> readSettingsForClient Persistence.Settings.getSetting

    saveYnabToken = saveYnabTokenWith (fun () -> YnabTarget.withoutYnabWith Persistence.Settings.getSetting) YnabClient.getBudgets Persistence.Settings.setSetting

    saveComdirectCredentials =
        saveComdirectCredentialsWith
            Persistence.Settings.getSetting
            Persistence.Settings.setSetting
            ComdirectAuthSession.disconnect

    saveSyncSettings = saveSyncSettingsWith Persistence.Settings.setSetting

    testYnabConnection = fun () -> testYnabConnectionWith Persistence.Settings.getSetting YnabClient.getBudgets YnabClient.getBudgetWithAccounts

    leaveYnab =
        fun withLastMirror ->
            leaveYnabApiWith
                Persistence.getConnection
                Ledger.CommandHandlers.mirrorYnabBudget
                Server.Budgeting.CommandHandlers.liveLedgerActivityPort
                (fun () -> DateTime.UtcNow)
                berlinZone
                withLastMirror

    testComdirectConnection = fun () ->
        testComdirectConnectionWith
            Persistence.Settings.getSetting
            ComdirectAuthSession.livePorts
            DateTimeOffset.UtcNow

    confirmComdirectTan = fun () -> confirmComdirectTanWith ComdirectAuthSession.confirmTan

    saveIngCredentials = fun credentials ->
        Server.Ing.IngSettings.saveIngCredentialsWith (Server.Ing.IngSettings.livePorts ()) credentials

    testIngConnection = fun () -> Server.Ing.IngSettings.testIngConnectionWith (Server.Ing.IngSettings.livePorts ())

    saveIngImportAccounts = fun choices -> async {
        let! comdirectImportAccount = Server.Ing.IngSettings.comdirectImportAccountWith Persistence.Settings.getSetting
        return!
            Server.Ing.IngSettings.saveIngImportAccountsWith
                (Server.Ing.IngSettings.livePorts ())
                comdirectImportAccount
                choices
    }
}


// ============================================
// Steckbriefe (factsheets-bzan0, ADR 0116)
// ============================================

/// Die Steckbriefe auf `connect`, mit Ids aus `newId` und der Uhr `utcNow`. „Heute“ für die Terminregel und der Monat
/// der Targets sind der Berliner Kalendertag (`berlinZone`).
let factsheetApiWith
    (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection)
    (newId: unit -> Guid)
    (utcNow: unit -> DateTime)
    (berlinZone: TimeZoneInfo)
    : FactsheetApi =
    let today () =
        (Server.Budgeting.Domain.berlinToday berlinZone (utcNow ())).ToDateTime TimeOnly.MinValue
    { getFactsheetOverview = fun () -> Server.Factsheets.QueryHandlers.loadOverviewWith connect (today ())
      saveFactsheet = fun save -> Server.Factsheets.CommandHandlers.saveFactsheetWith connect (utcNow ()) save
      deleteFactsheet = Server.Factsheets.CommandHandlers.deleteFactsheetWith connect
      getPersons = fun () -> Server.Factsheets.QueryHandlers.loadPersonsWith connect
      addPerson = Server.Factsheets.CommandHandlers.addPersonWith connect newId
      renamePerson = Server.Factsheets.CommandHandlers.renamePersonWith connect
      removePerson = Server.Factsheets.CommandHandlers.removePersonWith connect
      markNoFactsheetNeeded = fun categoryId -> Server.Factsheets.CommandHandlers.markNoFactsheetNeededWith connect (utcNow ()) categoryId
      unmarkNoFactsheetNeeded = Server.Factsheets.CommandHandlers.unmarkNoFactsheetNeededWith connect }

/// Die Steckbriefe der laufenden App.
let factsheetApi (berlinZone: TimeZoneInfo) : FactsheetApi =
    factsheetApiWith Persistence.getConnection Guid.NewGuid (fun () -> DateTime.UtcNow) berlinZone

/// `berlinZone` ist die beim Start aufgelöste Zeitzone Europe/Berlin (Bob-Tagesgrenze).
let webApp (berlinZone: System.TimeZoneInfo) =
    // Die Bot-Schnittstelle (ADR 0066) steht vor Fable.Remoting; Pfade außerhalb von
    // /bot/ gibt sie unverändert weiter. Ein Vorschau-Speicher je Prozess.
    let botDeps = BotApi.liveDeps berlinZone
    printfn "%s" (Server.ServerConfig.botMaxAmountLogLine (System.Environment.GetEnvironmentVariable Server.ServerConfig.botMaxAmountVariable))
    choose [
        BotApi.handler botDeps

        Remoting.createApi()
        |> Remoting.withRouteBuilder routeBuilder
        |> Remoting.withErrorHandler errorHandler
        |> Remoting.fromValue (settingsApi berlinZone)
        |> Remoting.buildHttpHandler

        Remoting.createApi()
        |> Remoting.withRouteBuilder routeBuilder
        |> Remoting.withErrorHandler errorHandler
        |> Remoting.fromValue ynabApi
        |> Remoting.buildHttpHandler

        Remoting.createApi()
        |> Remoting.withRouteBuilder routeBuilder
        |> Remoting.withErrorHandler errorHandler
        |> Remoting.fromValue rulesApi
        |> Remoting.buildHttpHandler

        Remoting.createApi()
        |> Remoting.withRouteBuilder routeBuilder
        |> Remoting.withErrorHandler errorHandler
        |> Remoting.fromValue syncApi
        |> Remoting.buildHttpHandler

        Remoting.createApi()
        |> Remoting.withRouteBuilder routeBuilder
        |> Remoting.withErrorHandler errorHandler
        |> Remoting.fromValue ledgerApi
        |> Remoting.buildHttpHandler

        Remoting.createApi()
        |> Remoting.withRouteBuilder routeBuilder
        |> Remoting.withErrorHandler errorHandler
        |> Remoting.fromValue (budgetApi berlinZone)
        |> Remoting.buildHttpHandler

        Remoting.createApi()
        |> Remoting.withRouteBuilder routeBuilder
        |> Remoting.withErrorHandler errorHandler
        |> Remoting.fromValue (categoryApi berlinZone)
        |> Remoting.buildHttpHandler

        Remoting.createApi()
        |> Remoting.withRouteBuilder routeBuilder
        |> Remoting.withErrorHandler errorHandler
        |> Remoting.fromValue (factsheetApi berlinZone)
        |> Remoting.buildHttpHandler
    ]
