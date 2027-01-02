module Server.Api

open System
open Fable.Remoting.Server
open Fable.Remoting.Giraffe
open Shared.Api
open Shared.Domain
open Persistence
open Server.ComdirectClient
open Server.ComdirectAuthSession
open Server.RulesEngine
open Server.Validation
open Server.SyncSessionManager
open Server.DuplicateDetection
open Server.Users

module RuleCommands = Server.Rules.CommandHandlers
module RuleQueries = Server.Rules.QueryHandlers

// ============================================
// Helper Functions
// ============================================

/// Die Zone Europe/Berlin der laufenden App für die Werte dieses Moduls, die ohne Parameter
/// leben (`bookingSettingsApi`, `syncApi`). `Program.fs` bricht schon beim Start ab, wenn sie fehlt.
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
// Der Urheber einer Anfrage (infrastructure-hndrc, ADR 0121 Punkt 5)
// ============================================

/// Der Nutzer hinter einer Anfrage. Erst ein Schreibbefehl fragt danach, Lesen geht ohne.
type RequestUser = unit -> Async<UserId option>

/// Der Satz, wenn der Header `X-BB-User` fehlt oder BB den Nutzer nicht kennt.
let unknownUserText = "Nicht gespeichert: BudgetBuddy weiß nicht, wer du bist. Bitte die Seite neu laden."

/// Führt einen Schreibbefehl mit dem Nutzer der Anfrage und dem Zeitpunkt aus `utcNow` aus. Ohne Nutzer läuft er nicht,
/// die Antwort ist `refused`. Der Befehl wird erst danach geprüft: ohne Nutzer zählt nur dieser Grund.
let private asUserOr
    (refused: 'E)
    (user: RequestUser)
    (utcNow: unit -> DateTime)
    (command: Decision -> Async<Result<'T, 'E>>)
    : Async<Result<'T, 'E>> =
    async {
        match! user () with
        | None -> return Error refused
        | Some id -> return! command { At = utcNow (); User = id }
    }

/// `asUserOr` für die Befehle, deren Fehler ein Satz ist.
let private asUser (user: RequestUser) (utcNow: unit -> DateTime) (command: Decision -> Async<Result<'T, string>>) =
    asUserOr unknownUserText user utcNow command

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
    let! ynabDefaultAccountId = getSetting Ledger.QueryHandlers.importAccountSettingKey
    let! ynabQuickAddAccountId = getSetting Ledger.QueryHandlers.quickAddAccountSettingKey
    let! comdirectClientId = getSetting ComdirectSettingKeys.clientId
    let! comdirectClientSecret = getSetting ComdirectSettingKeys.clientSecret
    let! comdirectUsername = getSetting ComdirectSettingKeys.username
    let! comdirectPassword = getSetting ComdirectSettingKeys.password
    let! comdirectAccountId = getSetting ComdirectSettingKeys.accountId
    let! syncDaysToFetch = getSetting "sync_days_to_fetch"
    let! autoFetchEnabled = getSetting "sync_auto_fetch_enabled"
    let! autoFetchInterval = getSetting "sync_auto_fetch_interval_minutes"

    // Eine gespeicherte Id, die keine Guid ist, zeigt die Karte wie „kein Konto gewählt“; das Server-Log nennt sie.
    let accountIdOf (stored: string option) =
        stored
        |> Option.bind (fun id ->
            match Guid.TryParse(id: string) with
            | true, g -> Some (YnabAccountId g)
            | _ ->
                eprintfn "Gespeicherte Konto-Id ist keine Guid, die Einstellung gilt als leer: %s" id
                None)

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
        Comdirect = comdirectSettings
        DefaultAccountId = accountIdOf ynabDefaultAccountId
        QuickAddAccountId = accountIdOf ynabQuickAddAccountId
        Sync = syncSettings
        Ing = ingSettings
    }
}

let private loadAppSettings () = loadAppSettingsFrom Persistence.Settings.getSetting

/// Die Sicht für den Client: kein Secret, nur ob es gesetzt ist. `sidecarConfigured`: der Server kennt einen
/// FinTS-Dienst (`FINTS_SIDECAR_URL`), sonst ist die ING abgeschaltet. `ingDepots`: die gewählten Depots der ING ohne
/// Depotnummer (banking-import-h6qw5). `consors`: die fertige Sicht von Consors, dessen Zugangsdaten nie in
/// `AppSettings` stehen.
let toSettingsView
    (sidecarConfigured: bool)
    (ingDepots: ChosenDepot list)
    (consors: ConsorsSettingsView)
    (settings: AppSettings)
    : AppSettingsView =
    { DefaultAccountId = settings.DefaultAccountId
      QuickAddAccountId = settings.QuickAddAccountId
      Comdirect =
        settings.Comdirect
        |> Option.map (fun comdirect ->
            { HasClientId = not (String.IsNullOrEmpty comdirect.ClientId)
              HasClientSecret = not (String.IsNullOrEmpty comdirect.ClientSecret)
              HasUsername = not (String.IsNullOrEmpty comdirect.Username)
              HasPassword = not (String.IsNullOrEmpty comdirect.Password)
              AccountId = comdirect.AccountId })
      Sync = settings.Sync
      Ing = Some (Server.Ing.IngSettings.toIngSettingsView sidecarConfigured ingDepots settings.Ing)
      Consors = Some consors }

/// Die Sicht für den Client (`toSettingsView`), die Konten auch ohne jedes Secret (ynab-sync-km6rx). Die gewählten
/// Depots von ING und Consors liest sie mit Namen aus dem Kassenbuch (banking-import-h6qw5). Ist ein Depot gewählt, muss
/// das Lesen des Kassenbuchs gelingen, sonst scheitert `getSettings` ganz. Das ist bewusst kein Best-Effort: eine Sicht
/// ohne die gewählten Depots ließe die Karte ING sie beim nächsten „Konten speichern“ still abwählen.
let readSettingsForClient (getSetting: string -> Async<string option>) : Async<AppSettingsView> = async {
    let! settings = loadAppSettingsFrom getSetting
    let! ingDepots =
        Server.Ing.IngSettings.readChosenDepotsWith
            (eprintfn "%s")
            getSetting
            Ledger.Persistence.loadDepots
            Ledger.Persistence.loadAccounts
    let sidecarConfigured = (Server.Ing.FintsSidecarClient.liveEndpoint ()).IsSome
    let! consors =
        Server.Consors.ConsorsDepot.readConsorsViewWith
            sidecarConfigured
            (eprintfn "%s")
            getSetting
            Ledger.Persistence.loadDepots
            Ledger.Persistence.loadAccounts
    return toSettingsView sidecarConfigured ingDepots consors settings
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
/// nie an den Client: er könnte einen gespeicherten Wert zitieren, etwa ein Passwort (ledger-nt03p).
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

// ============================================
// Buchung im Kassenbuch erfassen (ledger-at63w)
// ============================================

/// Die Umgebung von "Neue Buchung" und "Rückgängig": Einstellungen und die Id einer Buchung, deren Aufruf keine nennt. Konto und
/// Übertrags-Ziel kommen aus `ledger_accounts` (ledger-a7k4t).
type LedgerBookingPorts = {
    Setting: string -> Async<string option>
    NewEntryId: unit -> Ledger.Events.EntryId
}

/// "Neue Buchung" nach der Prüfung an der API-Grenze (`Validation.validateLedgerBooking`, alle Fehler gesammelt), dann
/// `Ledger.CommandHandlers.addLedgerBooking` mit der Kategorie-Auflösung aus BBs Kategorienliste
/// (`resolveCategoryRefWith`). Schreibt nur in BB (ADR 0119).
let addLedgerBookingWith
    (ports: LedgerBookingPorts)
    (today: DateTime)
    (by: Decision)
    (request: LedgerBookingRequest)
    : Async<Result<LedgerBookingCreated, string>> =
    async {
        match Validation.validateLedgerBooking today request with
        // Die Sätze stehen über „Buchung anlegen“, durch ein Leerzeichen getrennt wie bei `setEntrySplitsWithAmount`.
        | Error errors -> return Error (String.concat " " errors)
        | Ok valid ->
            let tools : Ledger.CommandHandlers.LedgerBookingTools = {
                LedgerAccounts = Ledger.Persistence.loadAccounts
                ImportAccount = fun () -> Ledger.QueryHandlers.importYnabAccountWith ports.Setting
                ResolveCategory = Ledger.QueryHandlers.resolveCategoryRefWith Ledger.Persistence.loadCategoryNames
            }
            // Die Id aus dem Formular, damit ein zweites Absenden dieselbe Buchung meint (ledger-h5d5q).
            let entryId = valid.EntryId |> Option.map Ledger.Events.EntryId |> Option.defaultWith ports.NewEntryId
            return! Ledger.CommandHandlers.addLedgerBooking by entryId tools valid
    }

/// "Rückgängig" nach dem Erfassen: `Ledger.CommandHandlers.discardCapturedBooking`. Eine leere Buchungs-Id ist ein
/// Fehler.
let discardCapturedBookingWith (by: Decision) (entryId: Guid) : Async<Result<unit, string>> =
    async {
        if entryId = Guid.Empty then
            return Error "Die Buchung fehlt."
        else
            return!
                Ledger.CommandHandlers.discardCapturedBooking
                    by
                    Ledger.Persistence.loadEntryOrigin
                    (Ledger.Events.EntryId entryId)
    }

/// Die Umgebung des laufenden Servers für "Neue Buchung".
let liveLedgerBookingPorts : LedgerBookingPorts = {
    Setting = Persistence.Settings.getSetting
    NewEntryId = Ledger.Events.newEntryId
}

/// "Buchung löschen" im Detail: `Ledger.CommandHandlers.deleteEntry` (ledger-z6sya, ADR 0092). Eine leere Buchungs-Id ist
/// ein Fehler.
let deleteEntryWith (by: Decision) (entryId: Guid) : Async<Result<unit, string>> =
    async {
        if entryId = Guid.Empty then
            return Error "Die Buchung fehlt."
        else
            return! Ledger.CommandHandlers.deleteEntry by (Ledger.Events.EntryId entryId)
    }

/// "Rückgängig" nach "Buchung löschen": `Ledger.CommandHandlers.restoreDeletedEntry`. Eine leere Buchungs-Id ist ein
/// Fehler.
let restoreDeletedEntryWith (by: Decision) (entryId: Guid) : Async<Result<unit, string>> =
    async {
        if entryId = Guid.Empty then
            return Error "Die Buchung fehlt."
        else
            return! Ledger.CommandHandlers.restoreDeletedEntry by (Ledger.Events.EntryId entryId)
    }

// ============================================
// Import-Ziel aus den Settings (ledger-bk3q8)
// ============================================

/// Der Satz, wenn das Import-Konto fehlt (banking-import-m7b3z).
let importAccountMissingText = "Kein Import-Konto eingerichtet. Wähle es in den Einstellungen aus."
let importAccountInvalidText = "Das Import-Konto ist ungültig eingerichtet. Wähle es in den Einstellungen neu aus."
let importAccountUnknownText =
    "Zum Import-Konto gibt es kein Kassenbuch-Konto. Wähle es in den Einstellungen neu aus."

/// Das Import-Ziel zur gespeicherten Konto-Id als Text (gespeichert als YNAB-Konto-Id, ADR 0118 Punkt 3; die ING nennt
/// sie je Importkonto, banking-import-t7adz). Fehlt das Import-Konto, ist die Konto-Id keine Guid oder fehlt das
/// Kassenbuch-Konto, ist das ein Fehler mit deutschem Satz, bevor irgendetwas geschrieben wird (kein erfundenes Konto).
let importTargetOfAccountWith
    (defaultAccountIdOpt: string option)
    : Async<Result<Ledger.Domain.LedgerAccount, string>> =
    async {
        match defaultAccountIdOpt with
        | None -> return Error importAccountMissingText
        | Some accountIdText ->
            match Guid.TryParse(accountIdText: string) with
            | false, _ -> return Error importAccountInvalidText
            | true, accountGuid ->
                match! Ledger.Persistence.findAccountByYnabAccountId (YnabAccountId accountGuid) with
                | None -> return Error importAccountUnknownText
                | Some ledgerAccount -> return Ok ledgerAccount
    }

// ============================================
// Buchungs-Einstellungen (ynab-sync-km6rx)
// ============================================

/// Fester Satz für den Client, wenn Import-Konto oder Quick-Add-Konto nicht gespeichert werden. Die
/// Seite zeigt „Nicht gespeichert: Datenbankfehler, der Grund steht im Server-Log.“ (ledger-nt03p).
let accountSettingSaveFailedText = "Datenbankfehler, der Grund steht im Server-Log."

/// Schreibt eine Konto-Einstellung (Import-Konto, Quick-Add-Konto), gespeichert als YNAB-Konto-Id (ADR 0118 Punkt 3). Eine Ausnahme geht
/// samt Stack ins Server-Log, an den Client nur `accountSettingSaveFailedText`.
let private setAccountSettingWith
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
        return Error (YnabError.LocalWriteFailed accountSettingSaveFailedText)
}

let setDefaultAccountWith (setSetting: string -> string -> bool -> Async<unit>) (YnabAccountId id) : Async<YnabResult<unit>> =
    setAccountSettingWith setSetting "set_default_account" Ledger.QueryHandlers.importAccountSettingKey (id.ToString())

let setQuickAddAccountWith (setSetting: string -> string -> bool -> Async<unit>) (YnabAccountId id) : Async<YnabResult<unit>> =
    setAccountSettingWith setSetting "set_quick_add_account" Ledger.QueryHandlers.quickAddAccountSettingKey (id.ToString())

/// Die Lese-Quellen des Kassenbuchs für BBs Kette ab dem Anker (budgeting-f9m2x).
let liveLedgerInputPort : Server.Budgeting.QueryHandlers.LedgerInputPort =
    { KnownCategories = fun () -> async { let! names = Ledger.Persistence.loadCategoryNames () in return names |> Map.keys |> List.ofSeq }
      MonthlyActivity = Ledger.QueryHandlers.getMonthlyActivityByCategory
      UncategorizedByMonth = Ledger.QueryHandlers.getUncategorizedByMonth
      UncategorizedCountByMonth = Ledger.QueryHandlers.getUncategorizedCountByMonth
      InflowFromOutsideByMonth = Ledger.QueryHandlers.getInflowFromOutsideByMonth
      FirstEntryDate = Ledger.Persistence.loadFirstEntryDate }

/// Die Quellen von BBs Kette ab dem Anker im laufenden Server (budgeting-q2h9k, ADR 0107 Punkt 5): Datenbank der
/// Anwendung und das Kassenbuch über `liveLedgerInputPort`. Aufrufer in der Produktion ist `destinationFor` (die
/// Budget-Befehle).
let liveRunningChainPort : Server.Budgeting.QueryHandlers.RunningChainPort =
    Server.Budgeting.QueryHandlers.runningChainPortWith Persistence.getConnection liveLedgerInputPort

/// BBs Kette ab dem Anker aus den Quellen `port` für den Berliner Tag `today` (budgeting-mz7gg): der laufende Monat
/// bestimmt das Kettenende BB.
let bbChainSourceWith (port: Server.Budgeting.QueryHandlers.RunningChainPort) (today: DateOnly) : Server.Budgeting.QueryHandlers.RunningChainSource =
    { Port = port; CurrentMonth = Server.Budgeting.Domain.currentMonthKey today }

/// BBs Kette der Anwendung (`bbChainSourceWith` über `liveRunningChainPort`), gemessen mit `timer` (budgeting-j0n8b):
/// Datenbank der Anwendung und das Kassenbuch über `liveLedgerInputPort`, jeder Schritt mit Zeit. Je Anfrage
/// `getBudgetMonth` und `getTargetCheck` ein eigener Timer.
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

let bookingSettingsApi : BookingSettingsApi = {
    // Aus BBs Kategorienliste, ohne Token und ohne YNAB (budgeting-h5n8x, ADR 0111 Punkt 5).
    getCategories = fun () ->
        categoryPickerWith
            Persistence.getConnection
            liveLedgerInputPort
            Server.Budgeting.CommandHandlers.liveLedgerActivityPort
            DateTime.UtcNow
            liveBerlinZone.Value

    setDefaultAccount = setDefaultAccountWith Persistence.Settings.setSetting

    setQuickAddAccount = setQuickAddAccountWith Persistence.Settings.setSetting
}

// ============================================
// Rules API Implementation
// ============================================

/// Was Anlegen und Ändern einer Regel lesen, auf der Datenbank der Anwendung: BBs Kategorienliste (budgeting-h5n8x) und
/// die gezählten Buchungen ohne Überträge (ADR 0128).
let private liveRuleSources : RuleCommands.RuleSources = {
    Categories = RuleCommands.categoryListSource (fun () -> Server.Budgeting.CategoryList.loadWith Persistence.getConnection)
    LoadEntries = Ledger.Persistence.loadRuleCheckEntries
}

let rulesApi : RulesApi = {
    getAllRules = fun () -> async {
        return! Persistence.Rules.getAllRules()
    }

    createRule = fun request -> RuleCommands.createRule liveRuleSources DateTime.UtcNow request

    updateRule = fun request -> RuleCommands.changeRule liveRuleSources DateTime.UtcNow request

    deleteRule = fun ruleId -> async {
        try
            do! Persistence.Rules.deleteRule ruleId
            return Ok ()
        with ex ->
            return Error (RuleCommands.storageFailed "delete_rule" ex)
    }

    restoreRule = RuleCommands.restoreRule

    getRuleHits = fun () -> RuleQueries.getRuleHits liveBerlinZone.Value

    getRulePrecedences = Persistence.Rules.getPrecedences

    setRulePrecedence = RuleCommands.setPrecedence

    undoRulePrecedence = RuleCommands.undoPrecedence

    getRuleConflicts = RuleQueries.getRuleConflicts

    testRule = fun (pattern, patternType, targetField, testInput) -> async {
        match compileRule (ruleOfPattern pattern patternType targetField) with
        | Error reason -> return Error (RulesError.InvalidPattern (pattern, reason))
        | Ok compiled ->
            // Der Testtext steht in Payee und Memo zugleich, gelesen wird das gewählte Feld.
            let matchText = getMatchText (entryProbe testInput testInput noAmount) targetField
            return Ok (compiled.Regex.IsMatch(matchText))
    }

    testRuleOnEntry = fun check -> async {
        match validateRuleAmount check.RuleAmount with
        | Some error -> return Error (RulesError.ValidationFailed [ error ])
        | None ->
            return
                patternMatchesEntry check
                |> Result.mapError (fun reason -> RulesError.InvalidPattern (check.Pattern, reason))
    }

    ruleVerdictFor = RuleQueries.ruleVerdictFor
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

/// Das aufgelöste Ziel des Buchens zu einem Import-Konto als Text (gespeichert als YNAB-Konto-Id, ADR 0118 Punkt 3; ING
/// je Importkonto): das Kassenbuch-Konto (seit banking-import-h71zn ohne Push, ADR 0119). `liveResolveTargetWith` liest
/// das Konto über einen Settings-Schlüssel.
let liveResolveTargetOfAccountWith (accountIdOpt: string option) : Async<Result<BankImport.ResolvedTarget, string>> =
    async {
        match! importTargetOfAccountWith accountIdOpt with
        | Error message -> return Error message
        | Ok ledgerAccount -> return Ok { LedgerAccountId = ledgerAccount.Id }
    }

/// Das aufgelöste Ziel des Buchens: das Konto aus dem Settings-Schlüssel `ynabAccountSetting` (Comdirect:
/// `Ledger.QueryHandlers.importAccountSettingKey`), aufgelöst über `liveResolveTargetOfAccountWith`.
let liveResolveTargetWith (setting: string -> Async<string option>) (ynabAccountSetting: string) : Async<Result<BankImport.ResolvedTarget, string>> =
    async {
        let! accountIdOpt = setting ynabAccountSetting
        return! liveResolveTargetOfAccountWith accountIdOpt
    }

/// Das Ziel eines Abrufs zum Import-Konto unter `ynabAccountSetting`: das Kassenbuch-Konto. Comdirect bindet
/// `Ledger.QueryHandlers.importAccountSettingKey`.
let liveImportTargetWith (setting: string -> Async<string option>) (ynabAccountSetting: string) : BankImport.ImportTarget = {
    Name = "Comdirect"
    Resolve = fun () -> liveResolveTargetWith setting ynabAccountSetting
}

/// Das Ziel eines ING-Importkontos (banking-import-t7adz, ADR 0102 Punkt 7): sein YNAB-Konto aus dem Importkonto, nicht
/// aus einem Settings-Schlüssel.
let liveIngImportTargetWith (account: IngImportAccount) : BankImport.ImportTarget =
    let (YnabAccountId accountGuid) = account.YnabAccountId
    let accountIdOpt = Some (accountGuid.ToString())
    { Name = "ING " + Server.Ing.IngImport.kindName account.Kind
      Resolve = fun () -> liveResolveTargetOfAccountWith accountIdOpt }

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

/// Die Ports des Abrufs ohne ING und Consors: der ING-Abruf bucht über sie (`IngImportPorts.Import`), der Abruflauf
/// (`liveImportPorts`) setzt beide darauf. Ein Gate für alle.
let private liveImportPortsWithoutFints : BankImport.ImportPorts = {
    Gate = new System.Threading.SemaphoreSlim(1, 1)
    Ing = BankImport.fintsNotSetUp
    Consors = BankImport.fintsNotSetUp
    Sources = {
        Bank = BankPort.comdirectBankPort ComdirectAuthSession.livePorts (fun () -> DateTimeOffset.UtcNow)
        LoadRules = RuleQueries.loadRuleSet
    }
    Sessions = liveImportSessions
    LoadSettings = fun () -> async {
        let! settings = loadAppSettings ()
        return { Comdirect = settings.Comdirect; DaysToFetch = settings.Sync.DaysToFetch }
    }
    Target = liveImportTargetWith Persistence.Settings.getSetting Ledger.QueryHandlers.importAccountSettingKey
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
    Import = liveImportPortsWithoutFints
    Settings = Server.Ing.IngSettings.livePorts ()
    TargetOf = liveIngImportTargetWith
    BookedOf = fun account days -> Ledger.Persistence.loadIngBookedEntries account days.From days.To
    RecordDepotHoldings = Ledger.CommandHandlers.recordDepotHoldings liveBerlinZone.Value
}

/// Die Ports des Consors-Depots, je Aufruf gebaut wie die der ING (ADR 0126).
let internal liveConsorsPorts () : Server.Consors.ConsorsDepot.ConsorsPorts =
    Server.Consors.ConsorsDepot.livePorts (Ledger.CommandHandlers.recordDepotHoldings liveBerlinZone.Value)

/// Der Abruflauf über alle Banken (ADR 0103): „Abrufen“, TAN, Trennen und der automatische Abruf. Die ING läuft zuerst
/// (`ingFetchPortWith`), dann Consors (`consorsFetchPortWith`), dann Comdirect.
let internal liveImportPorts : BankImport.ImportPorts =
    { liveImportPortsWithoutFints with
        Ing = Server.Ing.IngImport.ingFetchPortWith liveIngImportPorts
        Consors = Server.Consors.ConsorsDepot.consorsFetchPortWith liveConsorsPorts }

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

/// Führt einen Befehl auf Übertrag oder Aufteilung aus und gibt mit der Antwort die Buchung und alle anderen Seiten von
/// davor und danach mit ihrem neuen Stand zurück (`ChangedEntries`, ledger-etfe2). Scheitert das Lesen nach dem Schreiben,
/// bleibt die Antwort ein Erfolg ohne sie: die Änderung steht, der Client lädt ohnehin nach.
let private withChangedEntries
    (entryGuid: Guid)
    (command: unit -> Async<Result<CategoryChangeOutcome, string>>)
    : Async<Result<CategoryChangeOutcome, string>> =
    async {
        let entryId = Ledger.Events.EntryId entryGuid
        let! before = Ledger.QueryHandlers.otherSidesOf entryId
        match! command () with
        | Ok outcome when outcome.Change = CategoryChanged ->
            try
                let! after = Ledger.QueryHandlers.otherSidesOf entryId
                match List.distinct (before @ after) with
                // Weder davor noch danach eine andere Seite (Kategorie einer einfachen Buchung, Aufteilung ohne
                // Übertragszeile): der Client liest die Buchung selbst neu.
                | [] -> return Ok outcome
                | others ->
                    let! views = Ledger.QueryHandlers.getLedgerEntriesByIds (entryId :: others)
                    return Ok { outcome with ChangedEntries = Some views }
            with ex ->
                eprintfn "Buchung nach dem Ändern nicht gelesen: %s" ex.Message
                return Ok outcome
        | result -> return result
    }

/// `asUser` mit der Uhr des Servers, für das Kassenbuch.
let private decideNow (user: RequestUser) (command: Decision -> Async<Result<'T, string>>) =
    asUser user (fun () -> DateTime.UtcNow) command

/// `decideNow` mit den Namen der bekannten Nutzer, für die Befehle zur Rückfrage (ledger-p2hd0).
let private withUserNames (user: RequestUser) (command: Decision -> UserNames -> Async<Result<'T, string>>) =
    decideNow user (fun by -> async {
        let! names = Server.UserStore.loadUserNames ()
        return! command by names
    })

/// Das Kassenbuch für eine Anfrage von `user`. Jeder schreibende Endpoint läuft über `decideNow`, nur „Papier einordnen“
/// über `asUserOr`, weil sein Fehler eine Liste ist.
let ledgerApi (user: RequestUser) : LedgerApi = {
    // Die Sichten der Kassenbuch-Seite (ledger-q5w9c). Sie lesen die Zustandstabellen;
    // nur die Historie einer einzelnen Buchung greift auf das Ereignis-Log zu.
    getLedgerAccounts = fun () -> Ledger.QueryHandlers.getLedgerAccounts ()

    getLedgerEntriesPage = Ledger.QueryHandlers.getLedgerEntriesPage

    getLedgerPayeeSuggestions = fun query -> Ledger.QueryHandlers.getLedgerPayeeSuggestions query
    getPayeeCategorySuggestions = fun payee current -> Ledger.QueryHandlers.getPayeeCategorySuggestions payee current

    getLedgerAccountBalances = fun () -> Ledger.QueryHandlers.getLedgerAccountBalances ()
    getBankComparison = fun () -> Ledger.QueryHandlers.getBankComparison ()

    // Vermögen (ledger-xk67j, ADR 0117): Zeitraum an der Grenze prüfen, alle Fehler zugleich, dann lesen.
    getWealth = fun query ->
        async {
            let today = DateOnly.FromDateTime (liveBerlinDay ())
            match Validation.validateWealthQuery today query with
            | Error errors -> return Error (String.concat " " errors)
            | Ok (first, last) ->
                let! wealth = Ledger.QueryHandlers.getWealthWith Ledger.QueryHandlers.liveWealthPort today first last
                return Ok wealth
        }

    // Depot-Ansicht (ledger-be7st, ADR 0117): Lesesicht je Wertpapierkonto und „Papier einordnen“. Die Prüfung an der
    // Grenze (`Validation.validateSecurityClassification`, alle Fehler gesammelt) macht der Befehl vor der Sperre.
    getDepotAccountView = fun accountId -> Ledger.QueryHandlers.getDepotAccountView liveBerlinZone.Value accountId
    classifySecurity = fun input ->
        asUserOr [ unknownUserText ] user (fun () -> DateTime.UtcNow) (fun _ -> async {
            let choice =
                match input.Choice with
                | ClassifyAsWealth -> Ledger.Depot.KeepAsWealth
                | ClassifyIntoNewAccount name -> Ledger.Depot.OpenBudgetAccount name
            let request : Ledger.Depot.SecurityClassificationRequest =
                { DepotId = Ledger.Depot.DepotId input.DepotId; Isin = input.Isin; Choice = choice }
            match! Ledger.CommandHandlers.classifySecurity request with
            | Ok outcome ->
                return Ok { OpenedAccountId = outcome.OpenedAccount |> Option.map (fun a -> let (LedgerAccountId id) = a.Id in id) }
            | Error errors -> return Error errors
        })

    getLedgerMonthFlow = Ledger.QueryHandlers.getLedgerMonthFlow

    getEntryHistory = fun entryId -> Ledger.QueryHandlers.getEntryHistory entryId

    // Prüfvermerk setzen (ledger-r777c, ADR 0050), unter der Schreib-Sperre.
    setReviewMark = fun entryId target ->
        decideNow user (fun by -> Ledger.CommandHandlers.setReviewMark by (Ledger.Events.EntryId entryId) target)

    restoreReviewMark = fun entryId previous ->
        decideNow user (fun by -> Ledger.CommandHandlers.restoreReviewMark by (Ledger.Events.EntryId entryId) previous)

    // Kategorie ändern (ledger-k2rbn, ADR 0055), bei einem Übertrag der Weg zurück, unter der Schreib-Sperre.
    setEntryCategory = fun entryId target ->
        decideNow user (fun by ->
            withChangedEntries entryId (fun () ->
                Ledger.CommandHandlers.setEntryCategory by (Ledger.Events.EntryId entryId) target))

    // Buchung zum Übertrag machen oder das Ziel wechseln (ledger-qvjvs), unter der Schreib-Sperre.
    setEntryTransfer = fun entryId target -> decideNow user (fun by -> async {
        match Validation.validateTransferRequest entryId target with
        | Error errors -> return Error (String.concat " " errors)
        | Ok () ->
            return!
                withChangedEntries entryId (fun () ->
                    Ledger.CommandHandlers.setEntryTransfer by (Ledger.Events.EntryId entryId) target)
    })

    // Split setzen oder aufheben (ledger-kxme4, ADR 0058).
    setEntrySplits = fun entryId lines ->
        decideNow user (fun by ->
            withChangedEntries entryId (fun () ->
                Ledger.CommandHandlers.setEntrySplits by (Ledger.Events.EntryId entryId) lines))

    // Die Kontenwahl aus `ledger_accounts`, ohne YNAB-Aufruf (ledger-a7k4t, ADR 0111 Punkt 11).
    getBudgetAccounts = fun () -> Ledger.QueryHandlers.getBudgetAccounts ()

    // Die Sicht „Übertragsziele“ für den Split-Editor (ledger-pjqs6, ADR 0118).
    getTransferTargets = fun () -> Ledger.QueryHandlers.getTransferTargets ()

    getLedgerEntry = Ledger.QueryHandlers.getLedgerEntry

    getReviewQueue = Ledger.QueryHandlers.getReviewQueue

    getOpenQuestionEntries = Ledger.QueryHandlers.getOpenQuestionEntries

    getCategoryMonthEntries = fun query -> async {
        match Validation.validateCategoryMonthQuery query with
        | Error errors -> return Error (String.concat " " errors)
        | Ok firstDay ->
            let! entries = Ledger.QueryHandlers.getCategoryMonthEntries (YnabCategoryId query.CategoryId) firstDay
            return Ok entries
    }

    // Buchung im Kassenbuch erfassen (ledger-at63w).
    addLedgerBooking = fun request ->
        decideNow user (fun by -> addLedgerBookingWith liveLedgerBookingPorts (liveBerlinDay ()) by request)

    discardCapturedBooking = fun entryId -> decideNow user (fun by -> discardCapturedBookingWith by entryId)

    // Buchung löschen im Detail und Rückgängig (ledger-z6sya, ADR 0092).
    deleteEntry = fun entryId -> decideNow user (fun by -> deleteEntryWith by entryId)

    restoreDeletedEntry = fun entryId -> decideNow user (fun by -> restoreDeletedEntryWith by entryId)

    // Wartende Buchung (ledger-r7h2w, ADR 0093 Punkt 4): „Ist neu“, Verwerfen und Rückgängig.
    confirmEntryIsNew = fun entryId ->
        decideNow user (fun by -> Ledger.CommandHandlers.confirmEntryIsNew by (Ledger.Events.EntryId entryId))

    discardDuplicateEntry = fun entryId ->
        decideNow user (fun by -> Ledger.CommandHandlers.discardDuplicateEntry by (Ledger.Events.EntryId entryId))

    restoreDiscardedDuplicate = fun entryId ->
        decideNow user (fun by -> Ledger.CommandHandlers.restoreDiscardedDuplicate by (Ledger.Events.EntryId entryId))

    revokeCounterpartTakeover = fun entryId ->
        decideNow user (fun by -> Ledger.CommandHandlers.revokeCounterpartTakeover by (Ledger.Events.EntryId entryId))

    getLedgerBookingDefaults = fun () ->
        Ledger.QueryHandlers.getLedgerBookingDefaultsWith Persistence.Settings.getSetting liveBerlinZone.Value DateTime.UtcNow

    getBookingCategoryForPayee = fun payee ->
        Ledger.QueryHandlers.getBookingCategoryForPayeeWith
            Ledger.Persistence.loadLastPayeeCategory
            RuleQueries.loadRuleSet
            payee

    // "Geprüft" für eine ganze Auswahl und das gemeinsame "Rückgängig" (ledger-nhwrt): ein Ereignis je Buchung.
    setReviewMarkBatch = fun selection -> decideNow user (fun by -> Ledger.CommandHandlers.setReviewMarkBatch by selection)

    restoreReviewMarkBatch = fun items -> decideNow user (fun by -> Ledger.CommandHandlers.restoreReviewMarkBatch by items)

    // Kategorie für eine ganze Auswahl (ledger-w29y6): ein Ereignis je Buchung, unter der Schreib-Sperre.
    setEntryCategoryBatch = fun selection target ->
        decideNow user (fun by -> Ledger.CommandHandlers.setEntryCategoryBatch by selection target)

    // Rückfrage an einen Nutzer (ledger-p2hd0): fragen, erledigen, zurücknehmen und „Rückgängig“, unter der Schreib-Sperre.
    askUser = fun entryId asked -> withUserNames user (fun by names ->
        Ledger.CommandHandlers.askUser by names Guid.NewGuid (Ledger.Events.EntryId entryId) asked)

    resolveQuestion = fun entryId questionId -> withUserNames user (fun by names ->
        Ledger.CommandHandlers.resolveQuestion by names (Ledger.Events.EntryId entryId) questionId)

    withdrawQuestion = fun entryId questionId -> withUserNames user (fun by names ->
        Ledger.CommandHandlers.withdrawQuestion by names (Ledger.Events.EntryId entryId) questionId)

    undoQuestion = fun undo -> withUserNames user (fun by names -> Ledger.CommandHandlers.undoQuestion by names undo)

    // Memo bearbeiten (ledger-fa1fp, ADR 0062), unter der Schreib-Sperre. Das Rückgängig läuft über denselben Befehl.
    setEntryMemo = fun entryId text ->
        decideNow user (fun by -> Ledger.CommandHandlers.setEntryMemo by (Ledger.Events.EntryId entryId) text)

    // Payee ändern (ledger-fxt09) und entfernen (ledger-pkrwd, `None`): Prüfung an der Grenze, dann das Kassenbuch,
    // unter der Schreib-Sperre. Das Rückgängig läuft über denselben Befehl.
    setEntryPayee = fun entryId payee -> decideNow user (fun by -> async {
        match Validation.validatePayeeChange entryId payee with
        | Error errors -> return Error (String.concat " " errors)
        | Ok target -> return! Ledger.CommandHandlers.setEntryPayee by (Ledger.Events.EntryId entryId) target
    })

    // Betrag ändern (ledger-m7mye, ADR 0092): Prüfung an der Grenze, dann das Kassenbuch, unter der Schreib-Sperre.
    setEntryAmount = fun entryId request -> decideNow user (fun by -> async {
        match Validation.validateAmountChange request with
        | Error errors -> return Error (String.concat " " errors)
        | Ok amount -> return! Ledger.CommandHandlers.setEntryAmount by (Ledger.Events.EntryId entryId) amount
    })

    // Betrag und Aufteilung einer aufgeteilten Buchung zusammen (ADR 0092 Punkt 3).
    setEntrySplitsWithAmount = fun entryId request -> decideNow user (fun by -> async {
        match Validation.validateAmountChange request.Amount with
        | Error errors -> return Error (String.concat " " errors)
        | Ok amount ->
            return!
                withChangedEntries entryId (fun () ->
                    Ledger.CommandHandlers.setEntrySplitsWithAmount
                        by
                        (Ledger.Events.EntryId entryId)
                        request.Lines
                        amount)
    })

    // Rückfrage für eine ganze Auswahl und das gemeinsame „Rückgängig“ (ledger-p2hd0): ein Ereignis je Buchung.
    askUserBatch = fun selection asked -> withUserNames user (fun by names ->
        Ledger.CommandHandlers.askUserBatch by names Guid.NewGuid selection asked)

    withdrawQuestionBatch = fun selection -> withUserNames user (fun by names ->
        Ledger.CommandHandlers.withdrawQuestionBatch by names selection)

    undoQuestionBatch = fun items -> withUserNames user (fun by names ->
        Ledger.CommandHandlers.undoQuestionBatch by names items)
}

// ============================================
// Budget (budgeting-k7wmd)
// ============================================

/// Die Lese-Quellen des Rahmens (budgeting-mz7gg): Fenster, BBs Layout und das Ausblenden der Leiste Monatserster aus
/// der Datenbank der Anwendung.
let internal localFramePort : Server.Budgeting.QueryHandlers.BudgetFramePort =
    { LoadMonthWindow = Budgeting.Persistence.loadMonthWindowWith Persistence.getConnection
      LoadCategoryLayout = Budgeting.Persistence.loadCategoryLayout
      LoadMonthStartHidden = Server.Budgeting.QueryHandlers.loadMonthStartHidden }

/// Der Rahmen der Budget-Seite (budgeting-g8s3w): `QueryHandlers.frameWithoutYnab` auf `localFramePort`, die
/// Platzierung aus BBs Kategorienliste (budgeting-mz7gg).
let budgetFrameFor (today: DateOnly) : Async<Result<Shared.Budgeting.BudgetFrame, string>> =
    async {
        let! frame =
            Server.Budgeting.QueryHandlers.frameWithoutYnab
                localFramePort
                (fun () -> Server.Budgeting.CategoryList.loadWith Persistence.getConnection)
                today
        return frame |> Result.mapError ynabErrorText
    }

/// Wohin ein Budget-Befehl schreibt (budgeting-mz7gg, budgeting-tehy1): BBs Monat aus der Kette ab dem Anker mit den
/// Quellen `chainPort` auf der Datenbank hinter `connect` (`QueryHandlers.bbMonthOrStandWith`, laufender Monat aus dem
/// Berliner Tag `today`). BB zieht die Grenze des Fensters selbst (budgeting-wjcqg, ADR 0074 Punkt 3): Ein Monat
/// außerhalb des Fensters der Seite (`QueryHandlers.openMonthsWithoutYnab`) ist `MonthNotOpen`, der Befehl hält nichts
/// fest.
let destinationWith
    (chainPort: Server.Budgeting.QueryHandlers.RunningChainPort)
    (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection)
    (today: DateOnly)
    : Server.Budgeting.CommandHandlers.WriteDestination =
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
let destinationFor (today: DateOnly) : Server.Budgeting.CommandHandlers.WriteDestination =
    destinationWith liveRunningChainPort Persistence.getConnection today

/// Führt einen Budget-Befehl auf BBs Monat aus und macht Fehler lesbar (`ynabErrorText`).
let private inDestination
    (destination: Server.Budgeting.CommandHandlers.WriteDestination)
    (run: Server.Budgeting.CommandHandlers.WriteDestination -> Async<Result<'a, YnabError>>)
    : Async<Result<'a, string>> =
    async {
        match! run destination with
        | Ok value -> return Ok value
        | Error e -> return Error (ynabErrorText e)
    }

/// Der Weg der Budget-Seite ohne Netz: Monat prüfen, dann BBs Monat lesen (`QueryHandlers.budgetMonthWithoutYnab`,
/// budgeting-mz7gg). `chain` sind die Quellen von BBs Kette ab dem Anker (budgeting-q2h9k).
let budgetMonthFor
    (monthKeyText: string)
    (chain: Server.Budgeting.QueryHandlers.RunningChainSource)
    : Async<Result<Shared.Budgeting.BudgetMonth, string>> =
    async {
        match Validation.validateMonthKey monthKeyText with
        | Error message -> return Error message
        | Ok key ->
            let! month =
                Server.Budgeting.QueryHandlers.budgetMonthWithoutYnab
                    chain
                    Server.Budgeting.CommandHandlers.liveLedgerActivityPort
                    Persistence.getConnection
                    key
            return month |> Result.mapError ynabErrorText
    }

/// Prüft den Monat von "Targets anwenden" gegen den laufenden Monat.
let private targetsMonthKey (today: DateOnly) (monthKeyText: string) : Result<string, string> =
    Validation.validateTargetsMonth (Server.Budgeting.Domain.currentMonthKey today) monthKeyText

/// Vorschau von "Targets anwenden" ohne Netz. Der Monat wird zuerst geprüft: ein abgelehnter Monat liest nichts.
let previewTargetsWith
    (destination: Server.Budgeting.CommandHandlers.WriteDestination)
    (today: DateOnly)
    (monthKeyText: string)
    : Async<Result<Shared.Budgeting.TargetPreview, string>> =
    async {
        match targetsMonthKey today monthKeyText with
        | Error message -> return Error message
        | Ok key ->
            return!
                inDestination destination (fun destination ->
                    Server.Budgeting.CommandHandlers.previewIn
                        Server.Budgeting.CommandHandlers.liveLedgerActivityPort
                        Persistence.getConnection
                        destination
                        key)
    }

/// "Übernehmen" von "Targets anwenden" ohne Netz, Prüfung wie `previewTargetsWith` und dazu die Befehls-Id der
/// Vorschau. `today` ist der Kalendertag in Berlin für die Monatsart, `by` nennt Nutzer und Zeitpunkt (UTC) für die Bewegung.
let applyTargetsWith
    (destination: Server.Budgeting.CommandHandlers.WriteDestination)
    (today: DateOnly)
    (by: Decision)
    (monthKeyText: string)
    (shown: Shared.Budgeting.TargetPreview)
    : Async<Result<Shared.Budgeting.ApplyResult, string>> =
    async {
        let current = Server.Budgeting.Domain.currentMonthKey today
        match Validation.validateTargetsApply current monthKeyText shown with
        | Error errors -> return Error (String.concat " " errors)
        | Ok key ->
            return!
                inDestination destination (fun destination ->
                    Server.Budgeting.CommandHandlers.applyIn
                        Server.Budgeting.CommandHandlers.liveLedgerActivityPort
                        Persistence.getConnection
                        destination
                        by
                        key
                        shown)
    }

/// Der Weg von "Verschieben" ohne Netz. Der Monat kommt vom Client (`BudgetMonth.Month`, budgeting-nfrds): der Server
/// löst ihn nicht über die Uhr auf, sonst schriebe ein Sheet, das über den Monatswechsel offen stand, in einen anderen
/// Monat, als es zeigt. Geprüft wird vor allem anderen: was hier scheitert, liest nichts und hält nichts fest.
let moveMoneyWith
    (destination: Server.Budgeting.CommandHandlers.WriteDestination)
    (today: DateOnly)
    (by: Decision)
    (monthKeyText: string)
    (request: Shared.Budgeting.MoveRequest)
    : Async<Result<Shared.Budgeting.ApplyReport, string>> =
    async {
        match Validation.validateMoveRequest monthKeyText request with
        | Error errors -> return Error (String.concat " " errors)
        | Ok () ->
            let! result =
                inDestination destination (fun destination ->
                    Server.Budgeting.CommandHandlers.moveMoneyIn Persistence.getConnection destination by monthKeyText request)
            return result |> Result.bind id
    }

/// Der Weg von Zuweisen ohne Netz (ADR 0078), wie `moveMoneyWith`.
let assignMoneyWith
    (destination: Server.Budgeting.CommandHandlers.WriteDestination)
    (today: DateOnly)
    (by: Decision)
    (monthKeyText: string)
    (request: Shared.Budgeting.AssignRequest)
    : Async<Result<Shared.Budgeting.ApplyReport, string>> =
    async {
        match Validation.validateAssignRequest monthKeyText request with
        | Error errors -> return Error (String.concat " " errors)
        | Ok () ->
            let! result =
                inDestination destination (fun destination ->
                    Server.Budgeting.CommandHandlers.assignMoneyIn Persistence.getConnection destination by monthKeyText request)
            return result |> Result.bind id
    }

/// Der Weg von Ausgleichen ohne Netz (budgeting-q8m4z, ADR 0104), wie `moveMoneyWith`.
let assignManyWith
    (destination: Server.Budgeting.CommandHandlers.WriteDestination)
    (today: DateOnly)
    (by: Decision)
    (monthKeyText: string)
    (request: Shared.Budgeting.AssignManyRequest)
    : Async<Result<Shared.Budgeting.ApplyReport, string>> =
    async {
        match Validation.validateAssignManyRequest monthKeyText request with
        | Error errors -> return Error (String.concat " " errors)
        | Ok () ->
            let! result =
                inDestination destination (fun destination ->
                    Server.Budgeting.CommandHandlers.assignManyIn Persistence.getConnection destination by monthKeyText request)
            return result |> Result.bind id
    }

/// Der Weg von Target pausieren und Pause aufheben ohne Netz (budgeting-t6p8z, ADR 0079). Geprüft wird vor allem
/// anderen. `today` ist der Kalendertag in Berlin für die Monatsart, `by` nennt Nutzer und Zeitpunkt (UTC) für das Ereignis.
let setTargetPauseWith
    (destination: Server.Budgeting.CommandHandlers.WriteDestination)
    (today: DateOnly)
    (by: Decision)
    (monthKeyText: string)
    (request: Shared.Budgeting.TargetPauseRequest)
    : Async<Result<Shared.Budgeting.PauseSource option, string>> =
    async {
        let current = Server.Budgeting.Domain.currentMonthKey today
        match Validation.validateTargetPauseRequest current monthKeyText request with
        | Error errors -> return Error (String.concat " " errors)
        | Ok () ->
            let! result =
                inDestination destination (fun destination ->
                    Server.Budgeting.CommandHandlers.setTargetPauseIn
                        Persistence.getConnection
                        Budgeting.Persistence.loadPausedCategories
                        destination
                        by
                        current
                        monthKeyText
                        request)
            return result |> Result.bind id
    }

/// Der Weg von Target ändern und entfernen (budgeting-k8wq3, ADR 0080), nur in BB. Geprüft wird vor allem anderen.
/// `today` ist der Kalendertag in Berlin für die Monatsart, `by` nennt Nutzer und Zeitpunkt (UTC) für die Target-Änderung.
let changeCategoryTargetWith
    (change: Decision -> string -> string -> Shared.Budgeting.TargetChangeRequest -> Async<Result<Result<Shared.Budgeting.TargetChangeResult, string>, YnabError>>)
    (today: DateOnly)
    (by: Decision)
    (monthKeyText: string)
    (request: Shared.Budgeting.TargetChangeRequest)
    : Async<Result<Shared.Budgeting.TargetChangeResult, string>> =
    async {
        let current = Server.Budgeting.Domain.currentMonthKey today
        match Validation.validateTargetChange current monthKeyText request with
        | Error errors -> return Error (String.concat " " errors)
        | Ok () ->
            match! change by current monthKeyText request with
            | Error e -> return Error (ynabErrorText e)
            | Ok result -> return result
    }

/// Der Tab Historie ohne feste Lese-Quellen (budgeting-dyn8g). Die Grenze prüft wie beim Kategorie-Detail und meldet
/// alle Fehler zugleich; eine unbekannte Kategorie ist kein Fehler, sie hat keine Bewegungen und keine Ausgaben. Ein
/// fehlendes Ergebnis heißt „geschrieben“ (budgeting-h4r7n).
let categoryHistoryWith
    (port: Server.Budgeting.QueryHandlers.HistoryPort)
    (query: CategoryMonthQuery)
    : Async<Result<Shared.Budgeting.CategoryHistory, string>> =
    async {
        match Validation.validateCategoryMonthQuery query with
        | Error errors -> return Error (String.concat " " errors)
        | Ok firstDay -> return! Server.Budgeting.QueryHandlers.categoryHistory port query.CategoryId firstDay
    }

/// Der Report „Einnahmen und Ausgaben“ ohne feste Lese-Quellen (budgeting-t5ke3): Zeitraum an der Grenze prüfen, alle
/// Fehler zugleich, dann lesen. `today` ist der Berliner Kalendertag.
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

/// Der Report „Ausgabenentwicklung“ ohne feste Lese-Quellen (budgeting-cjv3s): Zeitraum an der Grenze prüfen, alle Fehler
/// zugleich, dann lesen. `today` ist der Berliner Kalendertag.
let spendingTrendReportWith
    (port: Server.Budgeting.QueryHandlers.SpendingTrendPort)
    (today: DateOnly)
    (query: Shared.Budgeting.SpendingTrendQuery)
    : Async<Result<Shared.Budgeting.SpendingTrendReport, string>> =
    async {
        match Validation.validateSpendingTrendQuery today query with
        | Error errors -> return Error (String.concat " " errors)
        | Ok (first, last) -> return! Server.Budgeting.QueryHandlers.spendingTrendReportWith port first last
    }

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

/// Der laufende Monat am Berliner Kalendertag des Zeitpunkts `now` (UTC). Gemeinsam für Budget-Seite und Kategorien.
let private berlinMonthKey (berlinZone: TimeZoneInfo) (now: DateTime) : string =
    Server.Budgeting.Domain.currentMonthKey (Server.Budgeting.Domain.berlinToday berlinZone now)

/// Die Budget-Seite ohne Uhr: liest BBs Monat aus der Datenbank, alle Befehle schreiben nur in BB. `destinationOf`
/// baut für den Berliner Tag den Monat der Befehle (in der Produktion `destinationFor`). Jeder schreibende Endpoint läuft
/// über `asUser` mit dem Nutzer der Anfrage, auch die, die nur Zustand schreiben.
let budgetApiWith
    (user: RequestUser)
    (destinationOf: DateOnly -> Server.Budgeting.CommandHandlers.WriteDestination)
    (utcNow: unit -> DateTime)
    (berlinZone: TimeZoneInfo)
    : BudgetApi =
    let today () = Server.Budgeting.Domain.berlinToday berlinZone (utcNow ())
    let decide command = asUser user utcNow command
    // Ladezeit im Server-Log (budgeting-j0n8b): je Anfrage ein eigener Timer, nach der Anfrage genau eine Zeile.
    // `gesamt_ms` endet vor der Serialisierung durch Fable.Remoting.
    let newTimer () = Server.Budgeting.ReadTiming.ReadTimer(Diagnostics.Stopwatch.GetTimestamp, Diagnostics.Stopwatch.Frequency)
    let timedRead timer request shape work =
        Server.Budgeting.ReadTiming.timedRead (eprintfn "%s") timer request shape work
    { getBudgetFrame = fun () ->
        timedRead (newTimer ()) "getBudgetFrame" Server.Budgeting.ReadTiming.TotalOnly (fun () -> budgetFrameFor (today ()))

      getBudgetMonth = fun monthKeyText ->
        let day = today ()
        let timer = newTimer ()
        let month = Server.Budgeting.ReadTiming.monthOfValidated (Validation.validateMonthKey monthKeyText)
        timedRead timer "getBudgetMonth" (Server.Budgeting.ReadTiming.ChainRead month) (fun () ->
            budgetMonthFor monthKeyText (timedBbChainSource timer day)
            |> Server.Budgeting.ExpectedIncomes.withOpenExpectedIncome
                timer
                Persistence.getConnection
                Server.Budgeting.ExpectedIncomes.currentEntries
                day)

      previewTargets = fun monthKeyText ->
        let day = today ()
        previewTargetsWith (destinationOf day) day monthKeyText

      applyTargets = fun monthKeyText shown ->
        decide (fun by ->
            let day = today ()
            applyTargetsWith (destinationOf day) day by monthKeyText shown)

      moveMoney = fun monthKeyText request ->
        decide (fun by ->
            let day = today ()
            moveMoneyWith (destinationOf day) day by monthKeyText request)

      assignMoney = fun monthKeyText request ->
        decide (fun by ->
            let day = today ()
            assignMoneyWith (destinationOf day) day by monthKeyText request)

      assignMany = fun monthKeyText request ->
        decide (fun by ->
            let day = today ()
            assignManyWith (destinationOf day) day by monthKeyText request)

      setTargetPause = fun monthKeyText request ->
        decide (fun by ->
            let day = today ()
            setTargetPauseWith (destinationOf day) day by monthKeyText request)

      changeCategoryTarget = fun monthKeyText request ->
        decide (fun by ->
            changeCategoryTargetWith (Server.Budgeting.CommandHandlers.changeTargetIn Persistence.getConnection) (today ()) by monthKeyText request)

      getRecentMoveCategories = fun () -> Server.Budgeting.QueryHandlers.recentMoveCategories ()

      getCategoryHistory = categoryHistoryWith Server.Budgeting.QueryHandlers.liveHistoryPort

      getBudgetHistory = fun () -> Server.Budgeting.QueryHandlers.budgetHistory Server.Budgeting.QueryHandlers.liveHistoryPort

      getTargetCheck = fun () ->
        let day = today ()
        let timer = newTimer ()
        let month = Server.Budgeting.Domain.currentMonthKey day
        timedRead timer "getTargetCheck" (Server.Budgeting.ReadTiming.ChainRead month) (fun () ->
            Server.Budgeting.QueryHandlers.targetCheck (Server.Budgeting.QueryHandlers.bbTargetCheckPort (timedBbChainSource timer day)) day)

      getIncomeExpenseReport =
        fun query -> incomeExpenseReportWith Server.Budgeting.QueryHandlers.liveIncomeExpensePort (today ()) query

      getSpendingTrendReport =
        fun query -> spendingTrendReportWith Server.Budgeting.QueryHandlers.liveSpendingTrendPort (today ()) query

      hideMonthStart = fun monthKeyText ->
        decide (fun by -> hideMonthStartWith Persistence.getConnection (today ()) by.At monthKeyText)

      getPinnedCategories = fun () -> Server.Budgeting.Categories.pinnedCategoriesWith Persistence.getConnection

      setPinnedCategories =
        fun categoryIds ->
            decide (fun by ->
                Server.Budgeting.Categories.setPinnedCategoriesWith
                    Persistence.getConnection
                    (fun () -> async {
                        let! names = Ledger.Persistence.loadCategoryNames ()
                        return names |> Map.keys |> Set.ofSeq })
                    by.At
                    categoryIds)

      getExpectedIncomes = fun () -> Server.Budgeting.ExpectedIncomes.expectedIncomesWith Persistence.getConnection (today ())

      getIncomeCandidates = fun () -> Server.Budgeting.ExpectedIncomes.incomeCandidatesWith Persistence.getConnection (today ())

      saveExpectedIncome =
        fun save ->
            asUserOr [ unknownUserText ] user utcNow (fun by ->
                Server.Budgeting.ExpectedIncomes.saveExpectedIncomeWith Persistence.getConnection by.At save)

      removeExpectedIncome =
        fun id -> decide (fun _ -> Server.Budgeting.ExpectedIncomes.removeExpectedIncomeWith Persistence.getConnection id) }

/// Die Budget-Seite der laufenden App für eine Anfrage von `user`. `berlinZone` wie in `webApp`.
let budgetApi (user: RequestUser) (berlinZone: TimeZoneInfo) : BudgetApi =
    budgetApiWith user destinationFor (fun () -> DateTime.UtcNow) berlinZone

// ============================================
// Kategorien verwalten (budgeting-pscgb, ADR 0088 Punkt 1)
// ============================================

/// Die Seite Kategorien ohne Netz. Name und Ziel prüfen die Befehle gegen BBs Kategorienliste und melden alle Gründe
/// zusammen (`Validation.validateCategorySave`). `connect` ist die Datenbank für BBs Kategorienliste,
/// `ledger_categories`, BBs Deaktivieren und Reihenfolge und den gespeicherten Stand des laufenden Monats; `ledger`
/// liefert die Aktivität des Kassenbuchs für BBs Verfügbar beim Deaktivieren (`QueryHandlers.pickerFiguresWith`,
/// budgeting-w6s2a). Die Schreibwege schreiben nur in BB, `newId` vergibt die Id einer neuen Kategorie oder Gruppe.
/// `utcNow` ist die Uhr, `berlinZone` bestimmt den laufenden Monat. Die Schreibwege laufen über `asUser`: sie schreiben nur
/// Zustand, ohne bekannten Nutzer der Anfrage lehnen sie trotzdem ab.
let categoryApiWith
    (user: RequestUser)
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
    let refused (errors: string list) = async { return Error (String.concat " " errors) }
    let decide command = asUser user utcNow command
    let currentMonth () = berlinMonthKey berlinZone (utcNow ())
    let figures monthKey () = pickerFiguresOn liveLedgerInputPort ledger connect monthKey
    { getCategoryGroups = fun () -> local (Server.Budgeting.Categories.groupsWith connect)
      saveCategory = fun save -> decide (fun by -> local (Server.Budgeting.Categories.saveCategory connect newId by.At save))
      saveCategoryGroup = fun save -> decide (fun by -> local (Server.Budgeting.Categories.saveCategoryGroup connect newId by.At save))
      setCategoryActive =
        fun save ->
            decide (fun by ->
                match Validation.validateCategoryActiveSave save with
                | Error errors -> refused errors
                | Ok () ->
                    let month = currentMonth ()
                    local (Server.Budgeting.Categories.setCategoryActiveWith connect (figures month) month by.At save))
      setCategoryOrder = fun save -> decide (fun by -> local (Server.Budgeting.Categories.setCategoryOrderWith connect by.At save))
      setCategoryGroupActive =
        fun save ->
            decide (fun by ->
                match Validation.validateCategoryGroupActiveSave save with
                | Error errors -> refused errors
                | Ok () ->
                    let month = currentMonth ()
                    local (Server.Budgeting.Categories.setCategoryGroupActiveWith connect (figures month) month by.At save)) }

/// Die Seite Kategorien der laufenden App für eine Anfrage von `user`.
let categoryApi (user: RequestUser) (berlinZone: TimeZoneInfo) : CategoryApi =
    categoryApiWith
        user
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

/// Die Einstellungen der laufenden App.
let settingsApi : SettingsApi = {
    getSettings = fun () -> readSettingsForClient Persistence.Settings.getSetting

    saveComdirectCredentials =
        saveComdirectCredentialsWith
            Persistence.Settings.getSetting
            Persistence.Settings.setSetting
            ComdirectAuthSession.disconnect

    saveSyncSettings = saveSyncSettingsWith Persistence.Settings.setSetting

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

    saveConsorsCredentials = fun credentials ->
        Server.Consors.ConsorsDepot.saveConsorsCredentialsWith (liveConsorsPorts ()) credentials

    testConsorsConnection = fun () -> Server.Consors.ConsorsDepot.testConsorsConnectionWith (liveConsorsPorts ())

    connectConsorsWithTan = fun tan -> Server.Consors.ConsorsDepot.connectConsorsWithTanWith (liveConsorsPorts ()) tan

    saveConsorsDepot = fun choice -> Server.Consors.ConsorsDepot.saveConsorsDepotWith (liveConsorsPorts ()) choice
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

/// Auskunft über den laufenden Server (design-system-bf7ry): nur die Version, keine weitere Angabe aus der Umgebung.
let serverInfoApi : ServerInfoApi = {
    getServerVersion = fun () -> async {
        return
            Server.ServerConfig.resolveServerVersion (
                System.Environment.GetEnvironmentVariable Server.ServerConfig.serverVersionVariable
            )
    }
}

/// Die Nutzer auf `connect`, mit Ids aus `newId`. Ohne Header nutzbar: „Wer bist du?“ liest die Liste vor der Wahl.
let usersApiWith (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection) (newId: unit -> Guid) : UsersApi = {
    getUsers = fun () -> UserStore.getUsersWith connect
    addUser = UserStore.addUserWith connect newId
    renameUser = UserStore.renameUserWith connect
}

/// Die Nutzer der laufenden App.
let usersApi : UsersApi = usersApiWith Persistence.getConnection Guid.NewGuid

/// Der Satz, wenn eine Anfrage ohne bekannten Nutzer nichts gespeichert hätte.
let noUserText = "BudgetBuddy weiß nicht, wer du bist. Bitte die Seite neu laden."

/// Die Nachrichten für den Nutzer der Anfrage, je Gerät (ledger-fkbqw).
let notificationsApiWith
    (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection)
    (log: string -> unit)
    (memory: Notifications.DeliveryMemory)
    (send: Notifications.PushNotice -> Async<Notifications.SendResult>)
    (publicUrl: string option)
    (utcNow: unit -> DateTime)
    (user: RequestUser)
    : NotificationsApi = {
    getNotificationSettings = fun endpoint ->
        asUserOr noUserText user utcNow (fun by -> Notifications.getSettingsWith connect log memory publicUrl by.User endpoint)
    subscribeDevice = fun device notices ->
        asUser user utcNow (fun by -> Notifications.subscribeWith connect log memory publicUrl by.At by.User device notices)
    unsubscribeDevice = fun endpoint ->
        asUser user utcNow (fun by -> Notifications.unsubscribeWith connect log memory publicUrl by.User endpoint)
    sendTestMessage = fun endpoint ->
        asUserOr (TestNotSent noUserText) user utcNow (fun by ->
            Notifications.sendTestMessageWith connect log memory send publicUrl by.User endpoint)
}

/// Die Nachrichten der laufenden App.
let notificationsApi (user: RequestUser) : NotificationsApi =
    notificationsApiWith
        Persistence.getConnection (eprintfn "%s") Notifications.liveMemory Notifications.liveSend (Notifications.livePublicUrl ())
        (fun () -> DateTime.UtcNow) user

/// Der Nutzer der Anfrage aus dem Header `X-BB-User`, geprüft gegen die Liste in `users`.
let private requestUser (ctx: Microsoft.AspNetCore.Http.HttpContext) : RequestUser =
    let header =
        match ctx.Request.Headers.TryGetValue UserHeader with
        | true, values -> Some (values.ToString ())
        | false, _ -> None
    fun () ->
        async {
            use conn = Persistence.getConnection ()
            return userOfHeader (UserStore.loadUsersOn conn) header
        }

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
        |> Remoting.fromValue settingsApi
        |> Remoting.buildHttpHandler

        Remoting.createApi()
        |> Remoting.withRouteBuilder routeBuilder
        |> Remoting.withErrorHandler errorHandler
        |> Remoting.fromValue bookingSettingsApi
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
        |> Remoting.fromContext (fun ctx -> ledgerApi (requestUser ctx))
        |> Remoting.buildHttpHandler

        Remoting.createApi()
        |> Remoting.withRouteBuilder routeBuilder
        |> Remoting.withErrorHandler errorHandler
        |> Remoting.fromContext (fun ctx -> budgetApi (requestUser ctx) berlinZone)
        |> Remoting.buildHttpHandler

        Remoting.createApi()
        |> Remoting.withRouteBuilder routeBuilder
        |> Remoting.withErrorHandler errorHandler
        |> Remoting.fromContext (fun ctx -> categoryApi (requestUser ctx) berlinZone)
        |> Remoting.buildHttpHandler

        Remoting.createApi()
        |> Remoting.withRouteBuilder routeBuilder
        |> Remoting.withErrorHandler errorHandler
        |> Remoting.fromValue (factsheetApi berlinZone)
        |> Remoting.buildHttpHandler

        Remoting.createApi()
        |> Remoting.withRouteBuilder routeBuilder
        |> Remoting.withErrorHandler errorHandler
        |> Remoting.fromValue serverInfoApi
        |> Remoting.buildHttpHandler

        Remoting.createApi()
        |> Remoting.withRouteBuilder routeBuilder
        |> Remoting.withErrorHandler errorHandler
        |> Remoting.fromValue usersApi
        |> Remoting.buildHttpHandler

        Remoting.createApi()
        |> Remoting.withRouteBuilder routeBuilder
        |> Remoting.withErrorHandler errorHandler
        |> Remoting.fromContext (fun ctx -> notificationsApi (requestUser ctx))
        |> Remoting.buildHttpHandler
    ]
