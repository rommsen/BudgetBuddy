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
/// Importkonten als JSON-Liste `{ iban, label, kind, ynabAccountId, startDate }`, höchstens zwei.
let importAccountsSettingKey = "ing_import_accounts"
/// Sperre nach Anmeldeablehnung als JSON `{ kind, codes, rejectedAt }`. Fehlt der Schlüssel, ist nichts gesperrt.
let loginBlockSettingKey = "ing_login_block"
/// Die zuletzt gelieferte Kontenliste der ING, mit Depotnummer und Depot-Kennzeichen (banking-import-h6qw5). Gegen sie
/// prüft `saveIngImportAccounts` die gewählten IBANs und löst die Schlüssel der Depots auf.
let knownAccountsSettingKey = "ing_known_accounts"
/// Die gewählten Depots der ING als JSON-Liste der Kassenbuch-Depot-Ids (banking-import-h6qw5). Die Depotnummer steht
/// in `ledger_depots`. Fehlt der Schlüssel, ist kein Depot gewählt.
let depotsSettingKey = "ing_depots"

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

let private accountKindText (kind: IngAccountKind) =
    match kind with
    | IngGiro -> "giro"
    | IngExtra -> "extra"

let private accountKindDecoder : Decoder<IngAccountKind> =
    Decode.string
    |> Decode.andThen (function
        | "giro" -> Decode.succeed IngGiro
        | "extra" -> Decode.succeed IngExtra
        | other -> Decode.fail $"unbekannte Kontoart {other}")

let encodeImportAccounts (accounts: IngImportAccount list) : string =
    accounts
    |> List.map (fun account ->
        let (YnabAccountId ynab) = account.YnabAccountId
        Encode.object [
            "iban", Encode.string account.Iban
            "label", Encode.string account.Label
            "kind", Encode.string (accountKindText account.Kind)
            "ynabAccountId", Encode.guid ynab
            "startDate", Encode.string (isoDay account.StartDate) ])
    |> Encode.list
    |> Encode.toString 0

let private importAccountsDecoder : Decoder<IngImportAccount list> =
    Decode.list (
        Decode.object (fun get ->
            let label = get.Required.Field "label" Decode.string
            { Iban = get.Required.Field "iban" Decode.string
              Label = label
              // Vor banking-import-pf5n2 gespeichert ohne `kind`: die Art folgt dann aus der Bezeichnung, wie beim Speichern.
              Kind =
                get.Optional.Field "kind" accountKindDecoder
                |> Option.defaultWith (fun () -> Server.Validation.ingAccountKindOf label)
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

let encodeKnownAccounts (accounts: IngListedAccount list) : string =
    accounts
    |> List.map (fun listed ->
        Encode.object [
            "iban", Encode.string listed.Account.Iban
            "productName", Encode.string listed.Account.ProductName
            "statementsAllowed", Encode.bool listed.Account.StatementsAllowed
            "accountNumber", Encode.option Encode.string (listedNumberOf listed)
            "depot", Encode.bool (isListedDepot listed) ])
    |> Encode.list
    |> Encode.toString 0

/// Vor banking-import-h6qw5 gespeichert ohne `accountNumber` und `depot`: die Liste bleibt lesbar, ohne Depots. Die
/// Art folgt derselben Regel wie beim Dienst (`ingListedKindOf`, eine leere Nummer gilt wie eine fehlende).
let private knownAccountsDecoder : Decoder<IngListedAccount list> =
    Decode.list (
        Decode.object (fun get ->
            { Account =
                { Iban = get.Required.Field "iban" Decode.string
                  ProductName = get.Required.Field "productName" Decode.string
                  StatementsAllowed = get.Required.Field "statementsAllowed" Decode.bool }
              Kind =
                ingListedKindOf
                    (get.Optional.Field "depot" Decode.bool |> Option.defaultValue false)
                    (get.Optional.Field "accountNumber" Decode.string) }))

/// Liest die gespeicherte Kontenliste der ING; fehlt sie oder ist sie unlesbar, `None`. Für Tests der alten Form.
let decodeKnownAccounts (text: string) : IngListedAccount list option =
    match Decode.fromString knownAccountsDecoder text with
    | Ok accounts -> Some accounts
    | Error _ -> None

let encodeChosenDepots (depots: Ledger.Depot.DepotId list) : string =
    depots |> List.map (fun (Ledger.Depot.DepotId id) -> Encode.guid id) |> Encode.list |> Encode.toString 0

let private chosenDepotsDecoder : Decoder<Ledger.Depot.DepotId list> =
    Decode.list (Decode.guid |> Decode.map Ledger.Depot.DepotId)

/// Die wählbaren Depots der Kontenliste, für die Prüfung beim Speichern (`IngListedKind.Depot`).
let listedDepotsOf (accounts: IngListedAccount list) : Server.Validation.IngListedDepot list =
    accounts
    |> List.choose (fun listed ->
        match listed.Kind with
        | Depot number -> Some { Server.Validation.ListedNumber = number; Server.Validation.ListedProduct = listed.Account.ProductName }
        | BankAccount _
        | UnselectableDepot _ -> None)

/// Das Depot des Kassenbuchs zur ING-Depotnummer, falls es eingerichtet ist.
let private ledgerDepotFor (depots: Ledger.Depot.Depot list) (number: string) : Ledger.Depot.Depot option =
    Ledger.Depot.tryFindDepot Ledger.Depot.IngBank number depots

/// Der Name des Kontos eines Depots im Kassenbuch: das Auffangkonto, ohne es der Name des Depots.
let private depotAccountName (accounts: Ledger.Domain.LedgerAccount list) (depot: Ledger.Depot.Depot) : string =
    accounts
    |> List.tryFind (fun a -> a.Id = depot.CatchAllAccountId)
    |> Option.map (fun a -> a.Name)
    |> Option.defaultValue depot.Name

/// Die Antwort des Verbindungstests an den Client: die Konten ohne die Depots, die Depots als Sicht ohne Depotnummer und
/// IBAN (letzte vier Ziffern, Produktname, Name des Kontos im Kassenbuch, falls eingerichtet). Rein.
let connectionTestOf
    (listed: IngListedAccount list)
    (depots: Ledger.Depot.Depot list)
    (accounts: Ledger.Domain.LedgerAccount list)
    : IngConnectionTest =
    { BankAccounts = listed |> List.filter (isListedDepot >> not) |> List.map (fun l -> l.Account)
      OfferedDepots =
        listedDepotsOf listed
        |> List.map (fun depot ->
            ({ Key = Server.Validation.ingDepotKeyOf depot.ListedNumber
               Product = depot.ListedProduct
               LedgerAccountName = ledgerDepotFor depots depot.ListedNumber |> Option.map (depotAccountName accounts) }
             : IngDepotOffer)) }

/// Die gewählten Depots für die Sicht der Einstellungen, ohne Depotnummer: Produktname aus der Kontenliste („Depot“
/// ohne Eintrag dort), letzte vier Ziffern, Name des Kontos. Eine Id, die das Kassenbuch nicht mehr kennt, fällt weg.
/// Rein.
let chosenDepotsOf
    (chosen: Ledger.Depot.DepotId list)
    (listed: IngListedAccount list)
    (depots: Ledger.Depot.Depot list)
    (accounts: Ledger.Domain.LedgerAccount list)
    : IngChosenDepot list =
    let listedDepots = listedDepotsOf listed
    chosen
    |> List.choose (fun id -> depots |> List.tryFind (fun d -> d.Id = id))
    |> List.map (fun depot ->
        let label =
            listedDepots
            |> List.tryFind (fun l -> Ledger.Depot.normalizeDepotNumber l.ListedNumber = depot.DepotNumber)
            |> Option.map (fun l -> l.ListedProduct)
            |> Option.defaultValue "Depot"
        { DepotLabel = label
          DepotKey = Server.Validation.ingDepotKeyOf depot.DepotNumber
          DepotAccountName = depotAccountName accounts depot })

// ============================================
// Ports
// ============================================

/// Die Umgebung der ING-Einstellungen. `Sidecar` ist `None` ohne `FINTS_SIDECAR_URL`.
type IngSettingsPorts = {
    GetSetting: string -> Async<string option>
    SetSetting: string -> string -> bool -> Async<unit>
    /// Mehrere unverschlüsselte Werte in einer Transaktion: alle oder keiner (Importkonten und Depots, banking-import-h6qw5).
    SetPlainSettings: (string * string) list -> Async<unit>
    DeleteSetting: string -> Async<unit>
    Sidecar: SidecarEndpoint option
    /// Wahr nur mit gesetztem `BUDGETBUDDY_ENCRYPTION_KEY`; ohne ihn speichert BB keine Zugangsdaten.
    HasEncryptionKey: bool
    /// Die YNAB-Konten unter den genannten, die ein gespiegeltes Kassenbuch-Konto haben.
    MirroredYnabAccounts: Guid list -> Async<Set<Guid>>
    /// Die Depots des Kassenbuchs (banking-import-h6qw5).
    LoadDepots: unit -> Async<Ledger.Depot.Depot list>
    /// Alle Konten des Kassenbuchs, auch geschlossene: Name eines Depot-Kontos und die Regel „Name vergeben“.
    LoadLedgerAccounts: unit -> Async<Ledger.Domain.LedgerAccount list>
    /// „Depot einrichten“ im Kassenbuch.
    SetUpDepot: Ledger.Depot.DepotSetUpRequest -> Async<Result<Ledger.Depot.Depot, string list>>
    /// Server-Log. Zeilen tragen nie Kennung, PIN, IBAN oder Produktnummer.
    Log: string -> unit
    Now: unit -> DateTime
    /// Gate gegen parallele Anmeldeversuche. Im Server eines je Prozess (`liveLoginGate`), nie eines je Aufruf.
    LoginGate: IngLoginGate
}

/// Ein gespeicherter JSON-Wert: fehlt, lesbar oder gesetzt und unlesbar.
type private Stored<'T> =
    | Absent
    | Readable of 'T
    | Unreadable

let private readStored (getSetting: string -> Async<string option>) (key: string) (decoder: Decoder<'T>) : Async<Stored<'T>> =
    async {
        match! getSetting key with
        | None -> return Absent
        | Some text ->
            match Decode.fromString decoder text with
            | Ok value -> return Readable value
            | Error _ -> return Unreadable
    }

/// Liest einen JSON-Wert. Ein unlesbarer Wert gilt als nicht gesetzt und kommt mit einer Logzeile ohne Inhalt.
let private readJsonWith (log: string -> unit) (getSetting: string -> Async<string option>) (key: string) (decoder: Decoder<'T>) : Async<'T option> =
    async {
        match! readStored getSetting key decoder with
        | Absent -> return None
        | Readable value -> return Some value
        | Unreadable ->
            log $"ING: gespeicherter Wert {key} ist nicht lesbar und gilt als nicht gesetzt"
            return None
    }

/// Die Sperre für einen gesetzten, aber unlesbaren Wert unter `ing_login_block`: sie sperrt wie eine 9942 (fail
/// closed), weil BB nicht weiß, ob die ING zuletzt das Passwort abgelehnt hat. Nur „Zugangsdaten speichern“ mit neuen
/// Daten hebt sie auf. Ohne Codes und mit dem kleinsten Zeitpunkt, weil beides unbekannt ist.
let unreadableLoginBlock : IngLoginBlock =
    { Kind = IngWrongPassword; Codes = []; RejectedAt = DateTime(0L, DateTimeKind.Utc) }

/// Liest die Sperre nach Anmeldeablehnung. Die eine Regel für Sicht und Verbindungstest: ein unlesbarer Wert sperrt
/// wie eine 9942 (`unreadableLoginBlock`), mit einer Logzeile ohne Inhalt.
let readLoginBlockWith (log: string -> unit) (getSetting: string -> Async<string option>) : Async<IngLoginBlock option> =
    async {
        match! readStored getSetting loginBlockSettingKey loginBlockDecoder with
        | Absent -> return None
        | Readable block -> return Some block
        | Unreadable ->
            log $"ING: gespeicherter Wert {loginBlockSettingKey} ist nicht lesbar und sperrt wie eine 9942, bis neue Zugangsdaten gespeichert sind"
            return Some unreadableLoginBlock
    }

/// Die ING-Einstellungen samt Zugangsdaten, nur für den Server. Unlesbare Werte meldet `log` ohne Inhalt.
let loadIngSettings (log: string -> unit) (getSetting: string -> Async<string option>) : Async<IngSettings> =
    async {
        let! userId = getSetting userSettingKey
        let! pin = getSetting pinSettingKey
        let! accounts = readJsonWith log getSetting importAccountsSettingKey importAccountsDecoder
        let! block = readLoginBlockWith log getSetting
        return
            { UserId = userId |> Option.filter (String.IsNullOrEmpty >> not)
              Pin = pin |> Option.filter (String.IsNullOrEmpty >> not)
              Accounts = accounts |> Option.defaultValue []
              LoginBlock = block }
    }

/// Die gewählten Depots (`ing_depots`) als Kassenbuch-Depot-Ids, leer ohne Wahl. Ein unlesbarer Wert gilt als keine
/// Wahl und kommt mit einer Logzeile ohne Inhalt.
let readChosenDepotIdsWith (log: string -> unit) (getSetting: string -> Async<string option>) : Async<Ledger.Depot.DepotId list> =
    async {
        let! chosen = readJsonWith log getSetting depotsSettingKey chosenDepotsDecoder
        return chosen |> Option.defaultValue []
    }

/// Die gewählten Depots für die Sicht der Einstellungen (`chosenDepotsOf`). Ohne gewähltes Depot fragt sie das
/// Kassenbuch nicht. Unlesbare Werte meldet `log` ohne Inhalt.
let readChosenDepotsWith
    (log: string -> unit)
    (getSetting: string -> Async<string option>)
    (loadDepots: unit -> Async<Ledger.Depot.Depot list>)
    (loadAccounts: unit -> Async<Ledger.Domain.LedgerAccount list>)
    : Async<IngChosenDepot list> =
    async {
        match! readJsonWith log getSetting depotsSettingKey chosenDepotsDecoder with
        | None
        | Some [] -> return []
        | Some chosen ->
            let! listed = readJsonWith log getSetting knownAccountsSettingKey knownAccountsDecoder
            let! depots = loadDepots ()
            let! accounts = loadAccounts ()
            return chosenDepotsOf chosen (listed |> Option.defaultValue []) depots accounts
    }

/// Die Sicht für den Client: nur ob Kennung und PIN gesetzt sind, dazu die gewählten Depots ohne Depotnummer.
let toIngSettingsView (sidecarConfigured: bool) (depots: IngChosenDepot list) (settings: IngSettings) : IngSettingsView =
    { HasUser = settings.UserId.IsSome
      HasPin = settings.Pin.IsSome
      Accounts = settings.Accounts
      LoginBlock = settings.LoginBlock
      SidecarConfigured = sidecarConfigured
      Depots = depots }

/// Fester Satz für den Client, wenn Lesen oder Schreiben der Einstellungen scheitert. Die Ausnahme steht im
/// Server-Log, nie in der Antwort.
let storageFailedText = "Die ING-Einstellungen ließen sich nicht lesen oder speichern. Der Grund steht im Server-Log."

let private storageFailed (ports: IngSettingsPorts) (operation: string) (ex: exn) : SettingsError =
    ports.Log $"ING: {operation} fehlgeschlagen: {ex.GetType().Name}: {ex.Message}"
    SettingsError.DatabaseError (operation, storageFailedText)

// ============================================
// Zugangsdaten speichern
// ============================================

let encryptionKeyMissingText =
    "BUDGETBUDDY_ENCRYPTION_KEY ist auf dem Server nicht gesetzt. Ohne ihn speichert BB keine ING-Zugangsdaten."

/// Speichert Kennung und PIN verschlüsselt. Leere Felder behalten den gespeicherten Wert. Ohne Schlüssel wird
/// nichts gespeichert. Die Sperre fällt nur mit neuen Zugangsdaten (Roman, 2026-11-22): eine eingegebene PIN oder
/// eine Kennung, die sich vom gespeicherten Wert unterscheidet. Ein Speichern mit leeren Feldern schickte sonst
/// beim nächsten Verbindungstest dasselbe abgelehnte Passwort noch einmal an die ING.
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
            let! storedUserId = ports.GetSetting userSettingKey
            let enteredUserId = Server.Validation.normalizeIngUserId credentials.UserId
            let newCredentials =
                not (String.IsNullOrWhiteSpace credentials.Pin)
                || (enteredUserId <> "" && Some enteredUserId <> (storedUserId |> Option.map Server.Validation.normalizeIngUserId))
            let! userId = keepStored userSettingKey credentials.UserId
            let! pin = keepStored pinSettingKey credentials.Pin
            match Server.Validation.validateIngCredentials { UserId = userId; Pin = pin } with
            | Error errors -> return Error (IngSettingsInvalid errors)
            | Ok _ when not ports.HasEncryptionKey -> return Error (EncryptionFailed encryptionKeyMissingText)
            | Ok valid ->
                do! ports.SetSetting userSettingKey valid.UserId true
                do! ports.SetSetting pinSettingKey valid.Pin true
                if newCredentials then
                    do! ports.DeleteSetting loginBlockSettingKey
                    ports.LoginGate.ForgetRejections()
                return Ok ()
        with ex ->
            return Error (storageFailed ports "save_ing_credentials" ex)
    }

// ============================================
// Verbindungstest
// ============================================

let sidecarNotConfiguredText = "ING-Abruf auf diesem Server nicht eingerichtet."

/// Meldung, wenn schon ein Anmeldeversuch für denselben Zugang läuft (`IngLoginGate`).
let loginBusyText = "Ein Verbindungstest zur ING läuft schon."

/// Der Zugang, für den Gate und gemerkte Ablehnung gelten: die gespeicherte Kennung, normalisiert.
let loginAccessWith (getSetting: string -> Async<string option>) : Async<string> =
    async {
        let! userId = getSetting userSettingKey
        return Server.Validation.normalizeIngUserId (userId |> Option.defaultValue "")
    }

/// Die Sperre, die hinter dem Gate gilt: die gespeicherte (unlesbar heißt Passwort falsch) oder die im Gate gemerkte
/// Ablehnung, falls das Schreiben der Sperre gescheitert war.
let loginBlockBehindGateWith (ports: IngSettingsPorts) (access: string) : Async<IngLoginBlock option> =
    async {
        let! stored = readLoginBlockWith ports.Log ports.GetSetting
        return effectiveLoginBlock stored (ports.LoginGate.RememberedRejection access)
    }

/// Hält eine Ablehnung fest: im Gate (immer) und in den Einstellungen. Scheitert das Schreiben, steht eine Logzeile
/// ohne Inhalt da, und das Gate verhindert den nächsten Versuch mit denselben Zugangsdaten trotzdem.
let recordLoginRejectionWith (ports: IngSettingsPorts) (access: string) (endpoint: string) (codes: string list) : Async<IngLoginBlock> =
    async {
        let block = { Kind = classifyLoginRejection codes; Codes = codes; RejectedAt = ports.Now () }
        ports.Log $"ING: Anmeldung abgelehnt bei {endpoint}, Codes {joinCodes codes}"
        ports.LoginGate.RememberRejection(access, block)
        try
            do! ports.SetSetting loginBlockSettingKey (encodeLoginBlock block) false
        with ex ->
            ports.Log $"ING: Sperre nach Anmeldeablehnung nicht gespeichert ({ex.GetType().Name})"
        return block
    }

/// Hebt die Sperre auf, gespeichert und im Gate gemerkt.
let liftLoginBlockWith (ports: IngSettingsPorts) (access: string) : Async<unit> =
    async {
        do! ports.DeleteSetting loginBlockSettingKey
        ports.LoginGate.ForgetRejection access
    }

/// Ein Anmeldeversuch hinter dem Gate: Sperre prüfen, Zugangsdaten lesen, anrufen, Ergebnis festhalten.
let private attemptConnection (ports: IngSettingsPorts) (access: string) (endpoint: SidecarEndpoint) : Async<SettingsResult<IngConnectionTest>> =
    async {
        match! loginBlockBehindGateWith ports access with
        | Some ({ Kind = IngWrongPassword } as block) -> return Error (SettingsError.IngLoginRejected block)
        | _ ->
            let! userId = ports.GetSetting userSettingKey
            let! pin = ports.GetSetting pinSettingKey
            match userId |> Option.filter (String.IsNullOrWhiteSpace >> not),
                  pin |> Option.filter (String.IsNullOrEmpty >> not) with
            | Some user, Some secret ->
                match! fetchAccountsWith endpoint user secret with
                | Ok accounts ->
                    do! liftLoginBlockWith ports access
                    do! ports.SetSetting knownAccountsSettingKey (encodeKnownAccounts accounts) false
                    // Das Kassenbuch nur fragen, wenn die Kontenliste ein Depot nennt.
                    let hasDepots = not (listedDepotsOf accounts).IsEmpty
                    let! depots = if hasDepots then ports.LoadDepots () else async.Return []
                    let! ledgerAccounts = if hasDepots then ports.LoadLedgerAccounts () else async.Return []
                    return Ok (connectionTestOf accounts depots ledgerAccounts)
                | Error (LoginRejectedAtDialog codes) ->
                    // Die Ablehnung geht an die Seite, auch wenn die Sperre nicht gespeichert werden kann.
                    let! block = recordLoginRejectionWith ports access "/v1/accounts" codes
                    return Error (SettingsError.IngLoginRejected block)
                | Error error ->
                    sidecarErrorLogLine "/v1/accounts" error |> Option.iter ports.Log
                    return Error (IngConnectionFailed (sidecarErrorText error))
            | _ -> return Error (NotConfigured "ING-Zugangsdaten")
    }

/// Verbindungstest ING (ADR 0102 Punkt 6): ein Aufruf von `/v1/accounts`, also ein Anmeldeversuch.
/// - Ohne Dienst kein Aufruf.
/// - Läuft für denselben Zugang schon ein Versuch, kein Aufruf (`IngLoginGate`).
/// - Eine 9942-Sperre verhindert den Aufruf, bis neue Zugangsdaten gespeichert sind, auch eine nur im Gate gemerkte.
/// - Erfolg hebt jede Sperre auf und merkt sich die Kontenliste; eine Ablehnung setzt die Sperre.
/// - An den Client gehen die Konten und getrennt davon die Depots ohne Depotnummer und IBAN (`connectionTestOf`).
let testIngConnectionWith (ports: IngSettingsPorts) : Async<SettingsResult<IngConnectionTest>> =
    async {
        match ports.Sidecar with
        | None -> return Error (IngConnectionFailed sidecarNotConfiguredText)
        | Some endpoint ->
            try
                let! access = loginAccessWith ports.GetSetting
                return! ports.LoginGate.TryRun(access, Error (IngConnectionFailed loginBusyText), attemptConnection ports access endpoint)
            with ex ->
                return Error (storageFailed ports "test_ing_connection" ex)
    }

// ============================================
// Importkonten speichern
// ============================================

/// Speichert Importkonten und Depots nach der Prüfung gegen die zuletzt gelieferte Kontenliste, das
/// Comdirect-Importkonto, die gespiegelten Kassenbuch-Konten und die Depots und Konten des Kassenbuchs (alle Fehler
/// gesammelt, `validateIngImportAccounts` und `validateIngDepots`). Das Kassenbuch wird höchstens nach
/// `ingMaxImportAccounts` Konten gefragt; mehr Konten lehnt die Validierung ab.
/// Erst wenn alles gültig ist, wird geschrieben: je neues Depot „Depot einrichten“, dann die Importkonten und die Ids
/// der gewählten Depots (`ing_depots`) in einer Transaktion. Ein Depot, das es im Kassenbuch schon gibt, wird
/// übernommen; scheitert ein „Depot einrichten“ oder das Schreiben nach einem eingerichteten Depot, bleiben beide
/// Settings, wie sie waren, und das nächste Speichern übernimmt das eingerichtete Depot. Abwählen nimmt ein Depot nur aus
/// `ing_depots`, Depot und Konto bleiben im Kassenbuch.
let saveIngImportAccountsWith
    (ports: IngSettingsPorts)
    (comdirectImportAccount: Guid option)
    (selection: IngImportSelection)
    : Async<SettingsResult<unit>> =
    async {
        try
            let choices = selection.ImportAccounts
            let! knownListed = readJsonWith ports.Log ports.GetSetting knownAccountsSettingKey knownAccountsDecoder
            let known = knownListed |> Option.map (List.map (fun l -> l.Account))
            let candidates =
                choices
                |> List.truncate Server.Validation.ingMaxImportAccounts
                |> List.choose (fun choice -> Server.Validation.parseYnabAccountId choice.YnabAccountId)
                |> List.distinct
            let! mirrored = if candidates.IsEmpty then async.Return Set.empty else ports.MirroredYnabAccounts candidates
            // Das Kassenbuch nur fragen, wenn ein Depot gewählt ist.
            let! depots = if selection.ImportDepots.IsEmpty then async.Return [] else ports.LoadDepots ()
            let! ledgerAccounts = if selection.ImportDepots.IsEmpty then async.Return [] else ports.LoadLedgerAccounts ()
            let accountsChecked =
                Server.Validation.validateIngImportAccounts (known |> Option.defaultValue []) comdirectImportAccount mirrored choices
            let depotsChecked =
                Server.Validation.validateIngDepots
                    (listedDepotsOf (knownListed |> Option.defaultValue []))
                    depots
                    ledgerAccounts
                    selection.ImportDepots
            match accountsChecked, depotsChecked with
            | Ok accounts, Ok decisions ->
                let! depotIds =
                    decisions
                    |> List.map (fun decision -> async {
                        match decision with
                        | Server.Validation.AdoptDepot depot -> return Ok depot.Id
                        | Server.Validation.SetUpIngDepot request ->
                            match! ports.SetUpDepot request with
                            | Ok depot -> return Ok depot.Id
                            | Error errors ->
                                let prefix = ingDepotErrorPrefix (Server.Validation.ingDepotKeyOf request.DepotNumber)
                                return Error (errors |> List.map (fun e -> prefix + e)) })
                    |> Async.Sequential
                match depotIds |> Array.toList |> List.collect (function Error e -> e | Ok _ -> []) with
                | [] ->
                    let ids = depotIds |> Array.toList |> List.choose (function Ok id -> Some id | Error _ -> None)
                    do!
                        ports.SetPlainSettings [
                            importAccountsSettingKey, encodeImportAccounts accounts
                            depotsSettingKey, encodeChosenDepots ids ]
                    return Ok ()
                | errors -> return Error (IngSettingsInvalid errors)
            | accountsResult, depotsResult ->
                let errorsOf = function Error e -> e | Ok _ -> []
                return Error (IngSettingsInvalid (errorsOf accountsResult @ errorsOf depotsResult))
        with ex ->
            return Error (storageFailed ports "save_ing_import_accounts" ex)
    }

// ============================================
// Live
// ============================================

/// Die YNAB-Konten mit gespiegeltem Kassenbuch-Konto, je Konto eine Abfrage über `findAccount`.
let mirroredYnabAccountsWith
    (findAccount: YnabAccountId -> Async<Ledger.Domain.LedgerAccount option>)
    (accounts: Guid list)
    : Async<Set<Guid>> =
    async {
        let! found =
            accounts
            |> List.map (fun guid -> async {
                let! account = findAccount (YnabAccountId guid)
                return if account.IsSome then Some guid else None })
            |> Async.Sequential
        return found |> Array.choose id |> Set.ofArray
    }

/// Die YNAB-Konten mit gespiegeltem Kassenbuch-Konto, live über das Kassenbuch.
let private liveMirroredYnabAccounts = mirroredYnabAccountsWith Ledger.Persistence.findAccountByYnabAccountId

/// Die Ports des laufenden Servers. Dienst und Schlüssel werden je Aufruf aus der Umgebung gelesen, das Gate ist
/// eines je Prozess.
let livePorts () : IngSettingsPorts = {
    GetSetting = Persistence.Settings.getSetting
    SetSetting = Persistence.Settings.setSetting
    SetPlainSettings = Persistence.Settings.setPlainSettings
    DeleteSetting = Persistence.Settings.deleteSetting
    Sidecar = liveEndpoint ()
    HasEncryptionKey = Persistence.Encryption.hasConfiguredKey Environment.GetEnvironmentVariable
    MirroredYnabAccounts = liveMirroredYnabAccounts
    LoadDepots = Ledger.Persistence.loadDepots
    LoadLedgerAccounts = Ledger.Persistence.loadAccounts
    SetUpDepot = Ledger.CommandHandlers.setUpDepot
    Log = eprintfn "%s"
    Now = fun () -> DateTime.UtcNow
    LoginGate = liveLoginGate
}

/// Das YNAB-Importkonto der Comdirect, damit kein ING-Konto dasselbe Ziel bekommt.
let comdirectImportAccountWith (getSetting: string -> Async<string option>) : Async<Guid option> =
    async {
        let! account = Ledger.QueryHandlers.importYnabAccountWith getSetting
        return account |> Option.map (fun (YnabAccountId guid) -> guid)
    }
