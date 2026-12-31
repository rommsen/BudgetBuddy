/// Was die Einstellungen der Banken per FinTS teilen (ING und Consors): gespeicherte JSON-Werte, die Sperre nach
/// Anmeldeablehnung (ADR 0102 Punkt 6, ADR 0126 Punkt 5) und die Depots, die BB dem Client ohne Depotnummer zeigt.
/// Schlüssel, Zugangsdaten und Abrufe hat jede Bank für sich (`IngSettings`, `Server.Consors.ConsorsDepot`).
module Server.Ing.FintsSettings

open System
open System.Globalization
open Thoth.Json.Net
open Shared.Domain
open Server.Ing.FintsSidecarClient

// ============================================
// Gespeicherte JSON-Werte
// ============================================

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
let readJsonWith
    (bank: ImportBank)
    (log: string -> unit)
    (getSetting: string -> Async<string option>)
    (key: string)
    (decoder: Decoder<'T>)
    : Async<'T option> =
    async {
        match! readStored getSetting key decoder with
        | Absent -> return None
        | Readable value -> return Some value
        | Unreadable ->
            log $"{importBankName bank}: gespeicherter Wert {key} ist nicht lesbar und gilt als nicht gesetzt"
            return None
    }

// ============================================
// Sperre nach Anmeldeablehnung
// ============================================

let private kindText (kind: LoginRejectionKind) =
    match kind with
    | WrongPassword -> "wrong-password"
    | LoginRefused -> "login-refused"

let encodeLoginBlock (block: BankLoginBlock) : string =
    Encode.object [
        "kind", Encode.string (kindText block.Kind)
        "codes", (block.Codes |> List.map Encode.string |> Encode.list)
        "rejectedAt", Encode.string (block.RejectedAt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture)) ]
    |> Encode.toString 0

let private loginBlockDecoder : Decoder<BankLoginBlock> =
    Decode.object (fun get ->
        { Kind =
            get.Required.Field "kind" (
                Decode.string
                |> Decode.andThen (function
                    | "wrong-password" -> Decode.succeed WrongPassword
                    | "login-refused" -> Decode.succeed LoginRefused
                    | other -> Decode.fail $"unbekannte Art {other}"))
          Codes = get.Required.Field "codes" (Decode.list Decode.string)
          RejectedAt = get.Required.Field "rejectedAt" Decode.datetimeUtc })

/// Die Sperre für einen gesetzten, aber unlesbaren Wert: sie sperrt wie eine 9942 (fail closed), weil BB nicht weiß, ob
/// die Bank zuletzt das Passwort abgelehnt hat. Nur „Zugangsdaten speichern“ mit neuen Daten hebt sie auf. Ohne Codes
/// und mit dem kleinsten Zeitpunkt, weil beides unbekannt ist.
let unreadableLoginBlock : BankLoginBlock =
    { Kind = WrongPassword; Codes = []; RejectedAt = DateTime(0L, DateTimeKind.Utc) }

/// Liest die Sperre einer Bank unter ihrem Schlüssel. Die eine Regel für Sicht, Verbindungstest und Abruf: ein
/// unlesbarer Wert sperrt wie eine 9942 (`unreadableLoginBlock`), mit einer Logzeile ohne Inhalt.
let readLoginBlockWith
    (bank: ImportBank)
    (key: string)
    (log: string -> unit)
    (getSetting: string -> Async<string option>)
    : Async<BankLoginBlock option> =
    async {
        match! readStored getSetting key loginBlockDecoder with
        | Absent -> return None
        | Readable block -> return Some block
        | Unreadable ->
            log $"{importBankName bank}: gespeicherter Wert {key} ist nicht lesbar und sperrt wie eine 9942, bis neue Zugangsdaten gespeichert sind"
            return Some unreadableLoginBlock
    }

/// Wo eine Bank ihre Sperre hält: ihr Settings-Schlüssel und ihr Anmelde-Gate.
type LoginBlockPorts = {
    Bank: ImportBank
    SettingKey: string
    GetSetting: string -> Async<string option>
    SetSetting: string -> string -> bool -> Async<unit>
    DeleteSetting: string -> Async<unit>
    Log: string -> unit
    Now: unit -> DateTime
    LoginGate: BankLoginGate
}

/// Die Sperre, die hinter dem Gate gilt: die gespeicherte (unlesbar heißt Passwort falsch) oder die im Gate gemerkte
/// Ablehnung, falls das Schreiben der Sperre gescheitert war.
let loginBlockBehindGateWith (ports: LoginBlockPorts) (access: string) : Async<BankLoginBlock option> =
    async {
        let! stored = readLoginBlockWith ports.Bank ports.SettingKey ports.Log ports.GetSetting
        return effectiveLoginBlock stored (ports.LoginGate.RememberedRejection access)
    }

/// Hält eine Ablehnung fest: im Gate (immer) und in den Einstellungen. Scheitert das Schreiben, steht eine Logzeile
/// ohne Inhalt da, und das Gate verhindert den nächsten Versuch mit denselben Zugangsdaten trotzdem.
let recordLoginRejectionWith (ports: LoginBlockPorts) (access: string) (endpoint: string) (codes: string list) : Async<BankLoginBlock> =
    async {
        let block = { Kind = classifyLoginRejection codes; Codes = codes; RejectedAt = ports.Now () }
        let name = importBankName ports.Bank
        ports.Log $"{name}: Anmeldung abgelehnt bei {endpoint}, Codes {joinCodes codes}"
        ports.LoginGate.RememberRejection(access, block)
        try
            do! ports.SetSetting ports.SettingKey (encodeLoginBlock block) false
        with ex ->
            ports.Log $"{name}: Sperre nach Anmeldeablehnung nicht gespeichert ({ex.GetType().Name})"
        return block
    }

/// Hebt die Sperre auf, gespeichert und im Gate gemerkt.
let liftLoginBlockWith (ports: LoginBlockPorts) (access: string) : Async<unit> =
    async {
        do! ports.DeleteSetting ports.SettingKey
        ports.LoginGate.ForgetRejection access
    }

// ============================================
// Depots ohne Depotnummer (ADR 0117 Punkt 2)
// ============================================

/// Der Name des Kontos eines Depots im Kassenbuch: das Auffangkonto, ohne es der Name des Depots.
let private depotAccountName (accounts: Ledger.Domain.LedgerAccount list) (depot: Ledger.Depot.Depot) : string =
    accounts
    |> List.tryFind (fun a -> a.Id = depot.CatchAllAccountId)
    |> Option.map (fun a -> a.Name)
    |> Option.defaultValue depot.Name

/// Die Depots der Kontenliste als Angebot an den Client: letzte vier Ziffern, Produktname und der Name des Kontos im
/// Kassenbuch, falls das Depot dieser Bank dort eingerichtet ist. Rein.
let depotOffersOf
    (bank: Ledger.Depot.DepotBank)
    (listed: Server.Validation.ListedDepot list)
    (depots: Ledger.Depot.Depot list)
    (accounts: Ledger.Domain.LedgerAccount list)
    : DepotOffer list =
    listed
    |> List.map (fun depot ->
        { Key = Server.Validation.depotKeyOf depot.ListedNumber
          Product = depot.ListedProduct
          LedgerAccountName =
            Ledger.Depot.tryFindDepot bank depot.ListedNumber depots |> Option.map (depotAccountName accounts) })

/// Ein gewähltes Depot für die Sicht der Einstellungen: Produktname aus der Kontenliste („Depot“ ohne Eintrag dort),
/// letzte vier Ziffern, Name des Kontos. Rein.
let chosenDepotOf
    (listed: Server.Validation.ListedDepot list)
    (accounts: Ledger.Domain.LedgerAccount list)
    (depot: Ledger.Depot.Depot)
    : ChosenDepot =
    { DepotLabel =
        listed
        |> List.tryFind (fun l -> Ledger.Depot.normalizeDepotNumber l.ListedNumber = depot.DepotNumber)
        |> Option.map (fun l -> l.ListedProduct)
        |> Option.defaultValue "Depot"
      DepotKey = Server.Validation.depotKeyOf depot.DepotNumber
      DepotAccountName = depotAccountName accounts depot }

/// Führt die Entscheidung über ein gewähltes Depot aus: übernehmen oder „Depot einrichten“ im Kassenbuch. Eine
/// Ablehnung des Kassenbuchs kommt mit „Depot …1234: “.
let carryOutDepotDecision
    (setUpDepot: Ledger.Depot.DepotSetUpRequest -> Async<Result<Ledger.Depot.Depot, string list>>)
    (decision: Server.Validation.DepotDecision)
    : Async<Result<Ledger.Depot.DepotId, string list>> =
    async {
        match decision with
        | Server.Validation.AdoptDepot depot -> return Ok depot.Id
        | Server.Validation.SetUpNewDepot request ->
            match! setUpDepot request with
            | Ok depot -> return Ok depot.Id
            | Error errors ->
                let prefix = depotErrorPrefix (Server.Validation.depotKeyOf request.DepotNumber)
                return Error (errors |> List.map (fun e -> prefix + e))
    }
