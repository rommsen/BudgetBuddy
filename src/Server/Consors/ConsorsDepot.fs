/// Das Depot der Consorsbank (ADR 0126 Punkte 3 bis 7, banking-import-khyrs): Zugangsdaten, Verbinden mit und ohne TAN,
/// Depot wählen und der Depotbestand im Abruflauf. BB holt von Consors nur den Bestand eines Depots, keine Buchungen.
///
/// „TAN nötig“ ist ein gespeicherter Zustand neben der Sperre nach einer abgelehnten Anmeldung. Solange einer von beiden
/// steht, fragt weder der automatische Abruf noch „Abrufen“ die Bank. Jeder Aufruf ist ein Anmeldeversuch, eine Eingabe
/// löst höchstens einen aus. Eine abgelehnte TAN sperrt nie; ein unklarer Ausgang (keine Antwort) ändert weder Sperre
/// noch „TAN nötig“.
///
/// Kennung, PIN, TAN und Depotnummer stehen in keinem Log, keiner Meldung und keiner Antwort an den Client. Die TAN lebt
/// nur im Aufruf.
module Server.Consors.ConsorsDepot

open System
open Thoth.Json.Net
open Shared.Domain
open Server.Ing.FintsSidecarClient
open Server.Ing.FintsSettings
open Server.Ing.DepotHoldings

// ============================================
// Settings-Schlüssel
// ============================================

/// Kontonummer mit Berechtigtennummer, verschlüsselt.
let userSettingKey = "consors_fints_user"
/// PIN, verschlüsselt.
let pinSettingKey = "consors_fints_pin"
/// Sperre nach Anmeldeablehnung (`encodeLoginBlock`). Fehlt der Schlüssel, ist nichts gesperrt.
let loginBlockSettingKey = "consors_login_block"
/// „TAN nötig“ seit diesem Zeitpunkt (`encodeTanNeeded`). Fehlt der Schlüssel, ist keine TAN nötig.
let tanNeededSettingKey = "consors_tan_needed"
/// Die zuletzt gelieferten Depots der Consorsbank mit Depotnummer. Gegen sie löst „Depot speichern“ den Schlüssel auf.
let knownDepotsSettingKey = "consors_known_depots"
/// Das gewählte Depot als Kassenbuch-Depot-Id. Die Depotnummer steht in `ledger_depots`.
let depotSettingKey = "consors_depot"

let encodeTanNeeded (since: DateTime) : string = Encode.datetime (since.ToUniversalTime()) |> Encode.toString 0

let encodeKnownDepots (depots: Server.Validation.ListedDepot list) : string =
    depots
    |> List.map (fun depot ->
        Encode.object [
            "depotNumber", Encode.string depot.ListedNumber
            "productName", Encode.string depot.ListedProduct ])
    |> Encode.list
    |> Encode.toString 0

let private knownDepotsDecoder : Decoder<Server.Validation.ListedDepot list> =
    Decode.list (
        Decode.object (fun get ->
            { ListedNumber = get.Required.Field "depotNumber" Decode.string
              ListedProduct = get.Required.Field "productName" Decode.string }))

let encodeChosenDepot (Ledger.Depot.DepotId id) : string = Encode.guid id |> Encode.toString 0

// ============================================
// Ports
// ============================================

/// Die Umgebung des Consors-Depots. `Sidecar` ist `None` ohne `FINTS_SIDECAR_URL`.
type ConsorsPorts = {
    GetSetting: string -> Async<string option>
    SetSetting: string -> string -> bool -> Async<unit>
    DeleteSetting: string -> Async<unit>
    Sidecar: SidecarEndpoint option
    /// Wahr nur mit gesetztem `BUDGETBUDDY_ENCRYPTION_KEY`; ohne ihn speichert BB keine Zugangsdaten.
    HasEncryptionKey: bool
    LoadDepots: unit -> Async<Ledger.Depot.Depot list>
    LoadLedgerAccounts: unit -> Async<Ledger.Domain.LedgerAccount list>
    /// „Depot einrichten“ im Kassenbuch.
    SetUpDepot: Ledger.Depot.DepotSetUpRequest -> Async<Result<Ledger.Depot.Depot, string list>>
    RecordDepotHoldings: RecordDepotHoldings
    Log: string -> unit
    Now: unit -> DateTime
    /// Gate gegen parallele Anmeldeversuche. Im Server eines je Prozess (`liveConsorsLoginGate`), nie eines je Aufruf.
    LoginGate: BankLoginGate
}

let private loginBlockPortsOf (ports: ConsorsPorts) : LoginBlockPorts =
    { Bank = ImportBank.Consors
      SettingKey = loginBlockSettingKey
      GetSetting = ports.GetSetting
      SetSetting = ports.SetSetting
      DeleteSetting = ports.DeleteSetting
      Log = ports.Log
      Now = ports.Now
      LoginGate = ports.LoginGate }

/// Der Zeitpunkt für einen gesetzten, aber unlesbaren Wert unter `consors_tan_needed`: er gilt als „TAN nötig“, weil BB
/// die Bank sonst ohne Handlung von Roman fragte.
let unreadableTanNeededSince = DateTime(0L, DateTimeKind.Utc)

/// „TAN nötig“: seit wann, `None` ohne den Zustand.
let private readTanNeededWith (log: string -> unit) (getSetting: string -> Async<string option>) : Async<DateTime option> =
    async {
        match! readStored getSetting tanNeededSettingKey Decode.datetimeUtc with
        | Absent -> return None
        | Readable since -> return Some since
        | Unreadable ->
            log $"Consors: gespeicherter Wert {tanNeededSettingKey} ist nicht lesbar und gilt als „TAN nötig“"
            return Some unreadableTanNeededSince
    }

let private readKnownDepotsWith log getSetting : Async<Server.Validation.ListedDepot list> =
    async {
        let! known = readJsonWith ImportBank.Consors log getSetting knownDepotsSettingKey knownDepotsDecoder
        return known |> Option.defaultValue []
    }

let private readChosenDepotIdWith log getSetting : Async<Ledger.Depot.DepotId option> =
    async {
        let! id = readJsonWith ImportBank.Consors log getSetting depotSettingKey Decode.guid
        return id |> Option.map Ledger.Depot.DepotId
    }

/// Das gewählte Depot, wie das Kassenbuch es kennt. Ohne Wahl fragt BB das Kassenbuch nicht. Ein Depot einer anderen
/// Bank zählt nicht: es nähme sonst den Bestand von Consors.
let private loadChosenDepotWith
    (log: string -> unit)
    (getSetting: string -> Async<string option>)
    (loadDepots: unit -> Async<Ledger.Depot.Depot list>)
    : Async<Ledger.Depot.Depot option> =
    async {
        match! readChosenDepotIdWith log getSetting with
        | None -> return None
        | Some id ->
            let! depots = loadDepots ()
            let depot = depots |> List.tryFind (fun d -> d.Id = id && d.Bank = Ledger.Depot.ConsorsBank)
            if depot.IsNone then log "Consors: das gewählte Depot kennt das Kassenbuch nicht, es wird nicht abgerufen"
            return depot
    }

/// Kennung und PIN, nur wenn beide gesetzt sind.
let private readCredentialsWith (getSetting: string -> Async<string option>) : Async<ConsorsCredentials option> =
    async {
        let! userId = getSetting userSettingKey
        let! pin = getSetting pinSettingKey
        match userId |> Option.filter (String.IsNullOrEmpty >> not), pin |> Option.filter (String.IsNullOrEmpty >> not) with
        | Some userId, Some pin -> return Some ({ UserId = userId; Pin = pin } : ConsorsCredentials)
        | _ -> return None
    }

/// Die Sicht für den Client, ohne Kennung, PIN und Depotnummer. Unlesbare Werte meldet `log` ohne Inhalt.
let readConsorsViewWith
    (sidecarConfigured: bool)
    (log: string -> unit)
    (getSetting: string -> Async<string option>)
    (loadDepots: unit -> Async<Ledger.Depot.Depot list>)
    (loadAccounts: unit -> Async<Ledger.Domain.LedgerAccount list>)
    : Async<ConsorsSettingsView> =
    async {
        let isSet (stored: string option) = stored |> Option.exists (String.IsNullOrEmpty >> not)
        let! userId = getSetting userSettingKey
        let! pin = getSetting pinSettingKey
        let! block = readLoginBlockWith ImportBank.Consors loginBlockSettingKey log getSetting
        let! tanNeeded = readTanNeededWith log getSetting
        let! chosen = loadChosenDepotWith log getSetting loadDepots
        let! depot = async {
            match chosen with
            | None -> return None
            | Some depot ->
                let! known = readKnownDepotsWith log getSetting
                let! accounts = loadAccounts ()
                return Some (chosenDepotOf known accounts depot)
        }
        return
            { HasUser = isSet userId
              HasPin = isSet pin
              Depot = depot
              LoginBlock = block
              TanNeededSince = tanNeeded
              SidecarConfigured = sidecarConfigured }
    }

/// Fester Satz für den Client, wenn Lesen oder Schreiben scheitert. Ins Server-Log kommt nur der Typ der Ausnahme: ihr
/// Text könnte einen gespeicherten Wert zitieren.
let storageFailedText = "Die Consors-Einstellungen ließen sich nicht lesen oder speichern. Der Grund steht im Server-Log."

let private storageFailed (ports: ConsorsPorts) (operation: string) (ex: exn) : SettingsError =
    ports.Log $"Consors: {operation} fehlgeschlagen ({ex.GetType().Name})"
    SettingsError.DatabaseError (operation, storageFailedText)

// ============================================
// Zugangsdaten speichern
// ============================================

let encryptionKeyMissingText =
    "BUDGETBUDDY_ENCRYPTION_KEY ist auf dem Server nicht gesetzt. Ohne ihn speichert BB keine Consors-Zugangsdaten."

/// Speichert Kennung und PIN verschlüsselt, Regeln wie bei der ING (`IngSettings.saveIngCredentialsWith`): leere Felder
/// behalten den gespeicherten Wert, ohne Schlüssel wird nichts gespeichert. Neue Zugangsdaten (eine eingegebene PIN oder
/// eine andere Kennung) verwerfen die Sperre und „TAN nötig“; ein Speichern ohne neue Eingabe lässt beides stehen.
let saveConsorsCredentialsWith (ports: ConsorsPorts) (credentials: ConsorsCredentials) : Async<SettingsResult<unit>> =
    async {
        try
            let! storedUserId = ports.GetSetting userSettingKey
            let! storedPin = ports.GetSetting pinSettingKey
            let enteredUserId = Server.Validation.normalizeConsorsUserId credentials.UserId
            let pinEntered = not (String.IsNullOrWhiteSpace credentials.Pin)
            let merged : ConsorsCredentials =
                { UserId = if enteredUserId = "" then storedUserId |> Option.defaultValue "" else enteredUserId
                  Pin = if pinEntered then credentials.Pin else storedPin |> Option.defaultValue "" }
            match Server.Validation.validateConsorsCredentials merged with
            | Error errors -> return Error (ConsorsSettingsInvalid errors)
            | Ok _ when not ports.HasEncryptionKey -> return Error (EncryptionFailed encryptionKeyMissingText)
            | Ok valid ->
                do! ports.SetSetting userSettingKey valid.UserId true
                do! ports.SetSetting pinSettingKey valid.Pin true
                if pinEntered || Some valid.UserId <> storedUserId then
                    do! ports.DeleteSetting loginBlockSettingKey
                    do! ports.DeleteSetting tanNeededSettingKey
                    ports.LoginGate.ForgetRejections()
                return Ok ()
        with ex ->
            return Error (storageFailed ports "save_consors_credentials" ex)
    }

// ============================================
// Ein Aufruf und was er über die Anmeldung sagt
// ============================================

/// Warum ein Aufruf nichts lieferte, nachdem BB Sperre und „TAN nötig“ nachgezogen hat.
type private NotDelivered =
    /// Anmeldung abgelehnt, die Sperre ist gesetzt.
    | Rejected of BankLoginBlock
    /// „TAN nötig“ steht; `tanRejected`: die mitgeschickte TAN war falsch.
    | AwaitingTanInput of since: DateTime * tanRejected: bool
    | Unanswered of SidecarError

/// Setzt „TAN nötig“; steht der Zustand schon, bleibt sein Zeitpunkt.
let private markTanNeeded (ports: ConsorsPorts) : Async<DateTime> =
    async {
        match! readTanNeededWith ports.Log ports.GetSetting with
        | Some since -> return since
        | None ->
            let since = ports.Now ()
            do! ports.SetSetting tanNeededSettingKey (encodeTanNeeded since) false
            return since
    }

/// Zieht Sperre und „TAN nötig“ nach einem Aufruf nach. Gelang die Anmeldung, auch wenn die Bank danach den Auftrag
/// ablehnte, gilt keines von beiden mehr. Nach einem unklaren Ausgang bleibt alles, wie es war.
let private settle
    (ports: ConsorsPorts)
    (access: string)
    (endpoint: string)
    (answer: Result<'T, ConsorsError>)
    : Async<Result<'T, NotDelivered>> =
    async {
        let loginSucceeded = async {
            do! liftLoginBlockWith (loginBlockPortsOf ports) access
            do! ports.DeleteSetting tanNeededSettingKey
        }
        match answer with
        | Ok value ->
            do! loginSucceeded
            return Ok value
        | Error TanDemanded ->
            ports.Log $"Consors: TAN nötig bei {endpoint}"
            let! since = markTanNeeded ports
            return Error (AwaitingTanInput (since, false))
        | Error (TanRejected codes) ->
            ports.Log $"Consors: TAN abgelehnt bei {endpoint}, Codes {joinCodes codes}"
            let! since = markTanNeeded ports
            return Error (AwaitingTanInput (since, true))
        | Error (ConsorsCallFailed (LoginRejectedAtDialog codes)) ->
            let! block = recordLoginRejectionWith (loginBlockPortsOf ports) access endpoint codes
            return Error (Rejected block)
        | Error (ConsorsCallFailed error) ->
            sidecarErrorLogLine ImportBank.Consors endpoint error |> Option.iter ports.Log
            if provesLogin error then do! loginSucceeded
            return Error (Unanswered error)
    }

/// Der Zugang, für den Gate und gemerkte Ablehnung gelten: die gespeicherte Kennung.
let private loginAccessWith (ports: ConsorsPorts) : Async<string> =
    async {
        let! userId = ports.GetSetting userSettingKey
        return Server.Validation.normalizeConsorsUserId (userId |> Option.defaultValue "")
    }

// ============================================
// Verbinden, ohne und mit TAN
// ============================================

let sidecarNotConfiguredText = "Consors-Abruf auf diesem Server nicht eingerichtet."

/// Meldung, wenn für denselben Zugang schon ein Anmeldeversuch läuft (`BankLoginGate`), auch der eines Abrufs.
let loginBusyText = "Eine Anmeldung bei der Consorsbank läuft schon."

/// Ein Anmeldeversuch hinter dem Gate. Mit TAN und gewähltem Depot holt der eine Aufruf den Bestand (die TAN gilt nur
/// für ihn), die Depots zur Auswahl kommen dann aus der gespeicherten Liste.
let private attemptConnection
    (ports: ConsorsPorts)
    (endpoint: SidecarEndpoint)
    (access: string)
    (tan: string option)
    : Async<SettingsResult<ConsorsConnection>> =
    async {
        let connected (known: Server.Validation.ListedDepot list) (holdings: ConsorsHoldings) = async {
            let! depots = ports.LoadDepots ()
            let! accounts = ports.LoadLedgerAccounts ()
            return Ok (ConsorsConnected (depotOffersOf Ledger.Depot.ConsorsBank known depots accounts, holdings))
        }
        let notConnected (reason: NotDelivered) : SettingsResult<ConsorsConnection> =
            match reason with
            | Rejected block -> Error (ConsorsLoginRejected block)
            | AwaitingTanInput (since, true) -> Ok (ConsorsTanRejected since)
            | AwaitingTanInput (since, false) -> Ok (ConsorsTanNeeded since)
            | Unanswered error -> Error (ConsorsConnectionFailed (sidecarErrorText ImportBank.Consors error))
        let! block = loginBlockBehindGateWith (loginBlockPortsOf ports) access
        let! tanNeeded = readTanNeededWith ports.Log ports.GetSetting
        let! credentials = readCredentialsWith ports.GetSetting
        match block, tanNeeded, tan, credentials with
        | Some ({ Kind = WrongPassword } as block), _, _, _ -> return Error (ConsorsLoginRejected block)
        | _, Some since, None, _ -> return Ok (ConsorsTanNeeded since)
        | _, _, _, None -> return Error (NotConfigured "Consors-Zugangsdaten")
        | _, _, _, Some { UserId = userId; Pin = pin } ->
            let! chosen =
                if tan.IsSome then loadChosenDepotWith ports.Log ports.GetSetting ports.LoadDepots else async.Return None
            match chosen with
            | None ->
                let! answer = fetchConsorsDepotsWith endpoint userId pin tan
                match! settle ports access "/v1/accounts" answer with
                | Ok listed ->
                    do! ports.SetSetting knownDepotsSettingKey (encodeKnownDepots listed) false
                    return! connected listed HoldingsNotAsked
                | Error reason -> return notConnected reason
            | Some depot ->
                let! answer = fetchConsorsHoldingsWith endpoint userId pin tan depot.DepotNumber
                let! known = readKnownDepotsWith ports.Log ports.GetSetting
                match! settle ports access "/v1/holdings" answer with
                | Ok parts ->
                    match! recordHoldingsWith ImportBank.Consors ports.Log ports.RecordDepotHoldings depot.Id (ports.Now ()) parts with
                    | Ok _ -> return! connected known HoldingsRecorded
                    | Error problem -> return! connected known (HoldingsFailed (holdingsProblemText ImportBank.Consors problem))
                | Error (Unanswered error) when provesLogin error ->
                    return! connected known (HoldingsFailed (holdingsNotFetchedText ImportBank.Consors error))
                | Error reason -> return notConnected reason
    }

let private connectWith (ports: ConsorsPorts) (tan: string option) : Async<SettingsResult<ConsorsConnection>> =
    async {
        match ports.Sidecar with
        | None -> return Error (ConsorsConnectionFailed sidecarNotConfiguredText)
        | Some endpoint ->
            try
                let! access = loginAccessWith ports
                return!
                    ports.LoginGate.TryRun(
                        access,
                        Error (ConsorsConnectionFailed loginBusyText),
                        attemptConnection ports endpoint access tan)
            with ex ->
                return Error (storageFailed ports "connect_consors" ex)
    }

/// „Verbindung testen“: ein Aufruf der Kontenliste ohne TAN. Kein Aufruf ohne Dienst, während ein anderer Versuch läuft,
/// nach einer 9942 und bei „TAN nötig“. Eine andere Sperre hält ihn nicht auf, gelingt er, fällt sie.
let testConsorsConnectionWith (ports: ConsorsPorts) : Async<SettingsResult<ConsorsConnection>> = connectWith ports None

/// „Mit TAN anmelden“: genau ein Aufruf mit dieser TAN, auch wenn „TAN nötig“ nicht steht. Kann die Eingabe keine TAN
/// sein, kein Aufruf.
let connectConsorsWithTanWith (ports: ConsorsPorts) (tan: string) : Async<SettingsResult<ConsorsConnection>> =
    async {
        match Server.Validation.validateConsorsTan tan with
        | Error message -> return Error (ConsorsSettingsInvalid [ message ])
        | Ok tan -> return! connectWith ports (Some tan)
    }

// ============================================
// Depot wählen
// ============================================

/// Wählt das eine Depot, dessen Bestand BB abruft, geprüft gegen die zuletzt gelieferte Liste (`validateDepotChoices`,
/// wie bei der ING). Ein Depot, das das Kassenbuch unter Consors schon kennt, wird übernommen, sonst „Depot einrichten“.
/// `None` wählt ab, Depot und Konto bleiben im Kassenbuch.
let saveConsorsDepotWith (ports: ConsorsPorts) (choice: DepotChoice option) : Async<SettingsResult<unit>> =
    async {
        try
            match choice with
            | None ->
                do! ports.DeleteSetting depotSettingKey
                return Ok ()
            | Some choice ->
                let! known = readKnownDepotsWith ports.Log ports.GetSetting
                let! depots = ports.LoadDepots ()
                let! accounts = ports.LoadLedgerAccounts ()
                match Server.Validation.validateDepotChoices Ledger.Depot.ConsorsBank known depots accounts [ choice ] with
                | Error errors -> return Error (ConsorsSettingsInvalid errors)
                | Ok [] -> return Error (ConsorsSettingsInvalid [ "Kein Depot gewählt." ])
                | Ok (decision :: _) ->
                    match! carryOutDepotDecision ports.SetUpDepot decision with
                    | Error errors -> return Error (ConsorsSettingsInvalid errors)
                    | Ok depotId ->
                        do! ports.SetSetting depotSettingKey (encodeChosenDepot depotId) false
                        return Ok ()
        with ex ->
            return Error (storageFailed ports "save_consors_depot" ex)
    }

// ============================================
// Der Depotbestand im Abruflauf (ADR 0126 Punkt 6)
// ============================================

/// Fester Satz, wenn während des Laufs eine Anmeldung aus den Einstellungen lief.
let consorsBusyText = "Eine Anmeldung bei der Consorsbank lief gerade, die Consorsbank wurde in diesem Abruf nicht gefragt."

/// Fester Satz, wenn der Lauf an einer Ausnahme scheitert.
let consorsFetchFailedText = "Der Consors-Abruf ist abgebrochen. Der Grund steht im Server-Log."

/// Der Teil von Consors in einem Lauf hinter dem Gate: höchstens ein Aufruf, ohne TAN.
let private fetchHoldingsInRun (ports: ConsorsPorts) (endpoint: SidecarEndpoint) (access: string) : Async<BankOutcome> =
    async {
        let failed (problem: string) = BankRan (emptyFetchCounts, Some problem)
        let! credentials = readCredentialsWith ports.GetSetting
        let! chosen = loadChosenDepotWith ports.Log ports.GetSetting ports.LoadDepots
        let! block = loginBlockBehindGateWith (loginBlockPortsOf ports) access
        let! tanNeeded = readTanNeededWith ports.Log ports.GetSetting
        match credentials, chosen, block, tanNeeded with
        | None, _, _, _
        | _, None, _, _ -> return BankSkipped NotSetUp
        | _, _, Some block, _ -> return BankSkipped (LoginBlocked (consorsLoginRejectedText block))
        | _, _, _, Some _ -> return BankSkipped TanNeeded
        | Some { UserId = userId; Pin = pin }, Some depot, None, None ->
            let! answer = fetchConsorsHoldingsWith endpoint userId pin None depot.DepotNumber
            match! settle ports access "/v1/holdings" answer with
            | Ok parts ->
                match! recordHoldingsWith ImportBank.Consors ports.Log ports.RecordDepotHoldings depot.Id (ports.Now ()) parts with
                | Ok _ -> return BankRan (emptyFetchCounts, None)
                | Error problem -> return failed (holdingsProblemText ImportBank.Consors problem)
            | Error (AwaitingTanInput _) -> return BankSkipped TanNeeded
            | Error (Rejected block) -> return failed (consorsLoginRejectedText block)
            | Error (Unanswered error) -> return failed (holdingsNotFetchedText ImportBank.Consors error)
    }

/// Der Teil von Consors in einem Lauf. Eine Sperre jeder Art und „TAN nötig“ verhindern den Aufruf, auch bei „Abrufen“
/// von Hand: es ruft alle Banken ab und ist keine Handlung für Consors.
let runConsorsFetchWith (ports: ConsorsPorts) : Async<BankOutcome> =
    async {
        match ports.Sidecar with
        | None -> return BankSkipped NotSetUp
        | Some endpoint ->
            let! access = loginAccessWith ports
            return!
                ports.LoginGate.TryRun(
                    access,
                    BankRan (emptyFetchCounts, Some consorsBusyText),
                    fetchHoldingsInRun ports endpoint access)
    }

/// Ob Consors eingerichtet ist: FinTS-Dienst, Kennung, PIN und ein gewähltes Depot. Fragt weder Bank noch Kassenbuch.
/// Lässt sich das nicht lesen, gilt es als eingerichtet; der Lauf meldet dann `consorsFetchFailedText`.
let consorsIsSetUpWith (ports: ConsorsPorts) : Async<bool> =
    async {
        try
            let! credentials = readCredentialsWith ports.GetSetting
            let! chosen = readChosenDepotIdWith ports.Log ports.GetSetting
            return ports.Sidecar.IsSome && credentials.IsSome && chosen.IsSome
        with ex ->
            ports.Log $"Consors: Einrichtung nicht lesbar ({ex.GetType().Name}), der Abruf versucht es"
            return true
    }

/// Consors als Bank im Abruflauf (`BankImport.FintsFetchPort`). Der Auslöser spielt keine Rolle. `Run` wirft nie.
let consorsFetchPortWith (portsOf: unit -> ConsorsPorts) : Server.BankImport.FintsFetchPort = {
    IsSetUp = fun () -> consorsIsSetUpWith (portsOf ())
    Run = fun _ -> async {
        try
            return! runConsorsFetchWith (portsOf ())
        with ex ->
            // Nur der Typ: der Text der Ausnahme könnte eine Depotnummer oder einen gespeicherten Wert zitieren.
            eprintfn "Consors-Abruf abgebrochen: %s" (ex.GetType().Name)
            return BankRan (emptyFetchCounts, Some consorsFetchFailedText) }
}

// ============================================
// Live
// ============================================

/// Das Gate für Consors im laufenden Server, eines je Prozess und getrennt von dem der ING.
let liveConsorsLoginGate = BankLoginGate()

/// Die Ports des laufenden Servers. Dienst und Schlüssel werden je Aufruf aus der Umgebung gelesen.
let livePorts (recordDepotHoldings: RecordDepotHoldings) : ConsorsPorts = {
    GetSetting = Persistence.Settings.getSetting
    SetSetting = Persistence.Settings.setSetting
    DeleteSetting = Persistence.Settings.deleteSetting
    Sidecar = liveEndpoint ()
    HasEncryptionKey = Persistence.Encryption.hasConfiguredKey Environment.GetEnvironmentVariable
    LoadDepots = Ledger.Persistence.loadDepots
    LoadLedgerAccounts = Ledger.Persistence.loadAccounts
    SetUpDepot = Ledger.CommandHandlers.setUpDepot
    RecordDepotHoldings = recordDepotHoldings
    Log = eprintfn "%s"
    Now = fun () -> DateTime.UtcNow
    LoginGate = liveConsorsLoginGate
}
