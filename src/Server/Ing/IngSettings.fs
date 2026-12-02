/// ING-Einstellungen im Server (ADR 0102 Punkte 5 und 6, banking-import-jjwms): Zugangsdaten verschlüsselt, der
/// Verbindungstest über den FinTS-Dienst, die Importkonten und die Sperre nach Anmeldeablehnung. Alles über Ports,
/// damit Tests weder den Dienst noch die geteilte Datenbank brauchen.
module Server.Ing.IngSettings

open System
open System.Globalization
open Thoth.Json.Net
open Shared.Domain
open Server.Ing.FintsSidecarClient

// ============================================
// Settings-Schlüssel
// ============================================

/// Benutzerkennung, verschlüsselt.
let userSettingKey = "ing_fints_user"
/// PIN, verschlüsselt.
let pinSettingKey = "ing_fints_pin"
/// Importkonten als JSON-Liste `{ iban, label, ynabAccountId, startDate }`, höchstens zwei.
let importAccountsSettingKey = "ing_import_accounts"
/// Sperre nach Anmeldeablehnung als JSON `{ kind, codes, rejectedAt }`. Fehlt der Schlüssel, ist nichts gesperrt.
let loginBlockSettingKey = "ing_login_block"
/// Die zuletzt gelieferte Kontenliste der ING. Gegen sie prüft `saveIngImportAccounts` die gewählten IBANs.
let knownAccountsSettingKey = "ing_known_accounts"

// ============================================
// JSON der gespeicherten Werte
// ============================================

let private isoDay (day: DateTime) = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)

let private dayDecoder : Decoder<DateTime> =
    Decode.string
    |> Decode.andThen (fun text ->
        match DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None) with
        | true, day -> Decode.succeed day
        | _ -> Decode.fail $"kein Kalendertag")

let encodeImportAccounts (accounts: IngImportAccount list) : string =
    accounts
    |> List.map (fun account ->
        let (YnabAccountId ynab) = account.YnabAccountId
        Encode.object [
            "iban", Encode.string account.Iban
            "label", Encode.string account.Label
            "ynabAccountId", Encode.guid ynab
            "startDate", Encode.string (isoDay account.StartDate) ])
    |> Encode.list
    |> Encode.toString 0

let private importAccountsDecoder : Decoder<IngImportAccount list> =
    Decode.list (
        Decode.object (fun get ->
            { Iban = get.Required.Field "iban" Decode.string
              Label = get.Required.Field "label" Decode.string
              YnabAccountId = YnabAccountId (get.Required.Field "ynabAccountId" Decode.guid)
              StartDate = get.Required.Field "startDate" dayDecoder }))

let private kindText (kind: IngLoginRejectionKind) =
    match kind with
    | IngWrongPassword -> "wrong-password"
    | IngLoginRefused -> "login-refused"

let encodeLoginBlock (block: IngLoginBlock) : string =
    Encode.object [
        "kind", Encode.string (kindText block.Kind)
        "codes", (block.Codes |> List.map Encode.string |> Encode.list)
        "rejectedAt", Encode.string (block.RejectedAt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture)) ]
    |> Encode.toString 0

let private loginBlockDecoder : Decoder<IngLoginBlock> =
    Decode.object (fun get ->
        { Kind =
            get.Required.Field "kind" (
                Decode.string
                |> Decode.andThen (function
                    | "wrong-password" -> Decode.succeed IngWrongPassword
                    | "login-refused" -> Decode.succeed IngLoginRefused
                    | other -> Decode.fail $"unbekannte Art {other}"))
          Codes = get.Required.Field "codes" (Decode.list Decode.string)
          RejectedAt = get.Required.Field "rejectedAt" Decode.datetimeUtc })

let encodeKnownAccounts (accounts: IngBankAccount list) : string =
    accounts
    |> List.map (fun account ->
        Encode.object [
            "iban", Encode.string account.Iban
            "productName", Encode.string account.ProductName
            "statementsAllowed", Encode.bool account.StatementsAllowed ])
    |> Encode.list
    |> Encode.toString 0

let private knownAccountsDecoder : Decoder<IngBankAccount list> =
    Decode.list (
        Decode.object (fun get ->
            { Iban = get.Required.Field "iban" Decode.string
              ProductName = get.Required.Field "productName" Decode.string
              StatementsAllowed = get.Required.Field "statementsAllowed" Decode.bool }))

// ============================================
// Ports
// ============================================

/// Die Umgebung der ING-Einstellungen. `Sidecar` ist `None` ohne `FINTS_SIDECAR_URL`.
type IngSettingsPorts = {
    GetSetting: string -> Async<string option>
    SetSetting: string -> string -> bool -> Async<unit>
    DeleteSetting: string -> Async<unit>
    Sidecar: SidecarEndpoint option
    /// Wahr nur mit gesetztem `BUDGETBUDDY_ENCRYPTION_KEY`; ohne ihn speichert BB keine Zugangsdaten.
    HasEncryptionKey: bool
    /// Die YNAB-Konten unter den genannten, die ein gespiegeltes Kassenbuch-Konto haben.
    MirroredYnabAccounts: Guid list -> Async<Set<Guid>>
    /// Server-Log. Zeilen tragen nie Kennung, PIN, IBAN oder Produktnummer.
    Log: string -> unit
    Now: unit -> DateTime
}

/// Liest einen JSON-Wert. Ein unlesbarer Wert gilt als nicht gesetzt und kommt mit einer Logzeile ohne Inhalt.
let private readJson (ports: IngSettingsPorts) (key: string) (decoder: Decoder<'T>) : Async<'T option> =
    async {
        match! ports.GetSetting key with
        | None -> return None
        | Some text ->
            match Decode.fromString decoder text with
            | Ok value -> return Some value
            | Error _ ->
                ports.Log $"ING: gespeicherter Wert {key} ist nicht lesbar und gilt als nicht gesetzt"
                return None
    }

/// Die ING-Einstellungen samt Zugangsdaten, nur für den Server.
let loadIngSettings (getSetting: string -> Async<string option>) : Async<IngSettings> =
    async {
        let! userId = getSetting userSettingKey
        let! pin = getSetting pinSettingKey
        let decode key decoder = async {
            match! getSetting key with
            | Some text -> return (match Decode.fromString decoder text with Ok value -> Some value | Error _ -> None)
            | None -> return None
        }
        let! accounts = decode importAccountsSettingKey importAccountsDecoder
        let! block = decode loginBlockSettingKey loginBlockDecoder
        return
            { UserId = userId |> Option.filter (String.IsNullOrEmpty >> not)
              Pin = pin |> Option.filter (String.IsNullOrEmpty >> not)
              Accounts = accounts |> Option.defaultValue []
              LoginBlock = block }
    }

/// Die Sicht für den Client: nur ob Kennung und PIN gesetzt sind.
let toIngSettingsView (sidecarConfigured: bool) (settings: IngSettings) : IngSettingsView =
    { HasUser = settings.UserId.IsSome
      HasPin = settings.Pin.IsSome
      Accounts = settings.Accounts
      LoginBlock = settings.LoginBlock
      SidecarConfigured = sidecarConfigured }

// ============================================
// Zugangsdaten speichern
// ============================================

let encryptionKeyMissingText =
    "BUDGETBUDDY_ENCRYPTION_KEY ist auf dem Server nicht gesetzt. Ohne ihn speichert BB keine ING-Zugangsdaten."

/// Speichert Kennung und PIN verschlüsselt. Leere Felder behalten den gespeicherten Wert. Ohne Schlüssel wird
/// nichts gespeichert. Hebt jede Sperre auf, auch die nach 9942 (Roman, 2026-11-22).
let saveIngCredentialsWith (ports: IngSettingsPorts) (credentials: IngCredentials) : Async<SettingsResult<unit>> =
    async {
        try
            let keepStored key (entered: string) = async {
                if String.IsNullOrWhiteSpace entered then
                    let! stored = ports.GetSetting key
                    return stored |> Option.defaultValue ""
                else
                    return entered
            }
            let! userId = keepStored userSettingKey credentials.UserId
            let! pin = keepStored pinSettingKey credentials.Pin
            match Server.Validation.validateIngCredentials { UserId = userId; Pin = pin } with
            | Error errors -> return Error (IngSettingsInvalid errors)
            | Ok _ when not ports.HasEncryptionKey -> return Error (EncryptionFailed encryptionKeyMissingText)
            | Ok valid ->
                do! ports.SetSetting userSettingKey valid.UserId true
                do! ports.SetSetting pinSettingKey valid.Pin true
                do! ports.DeleteSetting loginBlockSettingKey
                return Ok ()
        with ex ->
            return Error (SettingsError.DatabaseError ("save_ing_credentials", ex.Message))
    }

// ============================================
// Verbindungstest
// ============================================

let sidecarNotConfiguredText = "ING-Abruf auf diesem Server nicht eingerichtet."

/// Verbindungstest ING (ADR 0102 Punkt 6): ein Aufruf von `/v1/accounts`, also ein Anmeldeversuch.
/// - Ohne Dienst kein Aufruf.
/// - Eine 9942-Sperre verhindert den Aufruf, bis neue Zugangsdaten gespeichert sind.
/// - Erfolg hebt jede Sperre auf und merkt sich die Kontenliste; eine Ablehnung setzt die Sperre.
let testIngConnectionWith (ports: IngSettingsPorts) : Async<SettingsResult<IngBankAccount list>> =
    async {
        match ports.Sidecar with
        | None -> return Error (IngConnectionFailed sidecarNotConfiguredText)
        | Some endpoint ->
            match! readJson ports loginBlockSettingKey loginBlockDecoder with
            | Some ({ Kind = IngWrongPassword } as block) -> return Error (SettingsError.IngLoginRejected block)
            | _ ->
                let! userId = ports.GetSetting userSettingKey
                let! pin = ports.GetSetting pinSettingKey
                match userId |> Option.filter (String.IsNullOrWhiteSpace >> not),
                      pin |> Option.filter (String.IsNullOrEmpty >> not) with
                | Some user, Some secret ->
                    match! fetchAccountsWith endpoint user secret with
                    | Ok accounts ->
                        do! ports.DeleteSetting loginBlockSettingKey
                        do! ports.SetSetting knownAccountsSettingKey (encodeKnownAccounts accounts) false
                        return Ok accounts
                    | Error (FintsSidecarClient.IngLoginRejected codes) ->
                        let kind =
                            match classifyLoginRejection codes with
                            | WrongPassword -> IngWrongPassword
                            | LoginRefused _ -> IngLoginRefused
                        let block = { Kind = kind; Codes = codes; RejectedAt = ports.Now () }
                        ports.Log $"ING: Anmeldung abgelehnt bei /v1/accounts, Codes {joinCodes codes}"
                        do! ports.SetSetting loginBlockSettingKey (encodeLoginBlock block) false
                        return Error (SettingsError.IngLoginRejected block)
                    | Error error ->
                        return Error (IngConnectionFailed (sidecarErrorText error))
                | _ -> return Error (NotConfigured "ING-Zugangsdaten")
    }

// ============================================
// Importkonten speichern
// ============================================

/// Speichert die Importkonten nach der Prüfung gegen die zuletzt gelieferte Kontenliste, das Comdirect-Importkonto
/// und die gespiegelten Kassenbuch-Konten (alle Fehler gesammelt).
let saveIngImportAccountsWith
    (ports: IngSettingsPorts)
    (comdirectImportAccount: Guid option)
    (choices: IngImportAccountChoice list)
    : Async<SettingsResult<unit>> =
    async {
        try
            let! known = readJson ports knownAccountsSettingKey knownAccountsDecoder
            let candidates =
                choices
                |> List.choose (fun choice ->
                    match Guid.TryParse((choice.YnabAccountId |> Option.ofObj |> Option.defaultValue "").Trim()) with
                    | true, guid -> Some guid
                    | _ -> None)
                |> List.distinct
            let! mirrored = if candidates.IsEmpty then async.Return Set.empty else ports.MirroredYnabAccounts candidates
            match Server.Validation.validateIngImportAccounts (known |> Option.defaultValue []) comdirectImportAccount mirrored choices with
            | Error errors -> return Error (IngSettingsInvalid errors)
            | Ok accounts ->
                do! ports.SetSetting importAccountsSettingKey (encodeImportAccounts accounts) false
                return Ok ()
        with ex ->
            return Error (SettingsError.DatabaseError ("save_ing_import_accounts", ex.Message))
    }

// ============================================
// Live
// ============================================

/// Die YNAB-Konten mit gespiegeltem Kassenbuch-Konto, live über das Kassenbuch.
let private liveMirroredYnabAccounts (accounts: Guid list) : Async<Set<Guid>> =
    async {
        let! found =
            accounts
            |> List.map (fun guid -> async {
                let! account = Ledger.Persistence.findAccountByYnabAccountId (YnabAccountId guid)
                return if account.IsSome then Some guid else None })
            |> Async.Sequential
        return found |> Array.choose id |> Set.ofArray
    }

/// Die Ports des laufenden Servers. Dienst und Schlüssel werden je Aufruf aus der Umgebung gelesen.
let livePorts () : IngSettingsPorts = {
    GetSetting = Persistence.Settings.getSetting
    SetSetting = Persistence.Settings.setSetting
    DeleteSetting = Persistence.Settings.deleteSetting
    Sidecar = liveEndpoint ()
    HasEncryptionKey = Persistence.Encryption.hasConfiguredKey Environment.GetEnvironmentVariable
    MirroredYnabAccounts = liveMirroredYnabAccounts
    Log = eprintfn "%s"
    Now = fun () -> DateTime.UtcNow
}

/// Das YNAB-Importkonto der Comdirect, damit kein ING-Konto dasselbe Ziel bekommt.
let comdirectImportAccountWith (getSetting: string -> Async<string option>) : Async<Guid option> =
    async {
        let! account = Ledger.QueryHandlers.importYnabAccountWith getSetting
        return account |> Option.map (fun (YnabAccountId guid) -> guid)
    }
