/// HTTP-Client auf den FinTS-Dienst (ADR 0102 Punkt 2, banking-import-jjwms). Der Vertrag steht in
/// `fints-sidecar/README.md` und `fints-sidecar/contract/`; die Decoder hier werden an genau diesen Dateien geprüft
/// (`src/Tests/FintsSidecarContractTests.fs`). Das Urteil über die Rückmeldungen der Bank fällt hier, nicht im Dienst.
///
/// Die Aufrufe gehen an die ING oder an die Consorsbank (ADR 0126), jeder ist ein Anmeldeversuch dort. Nichts hier
/// wiederholt einen Aufruf. Fehler tragen nur Codes und feste Sätze, nie Rumpf, Kennung, PIN, TAN, IBAN oder Depotnummer.
module Server.Ing.FintsSidecarClient

open System
open System.Net
open System.Net.Http
open System.Text
open System.Threading.Tasks
open Thoth.Json.Net
open Shared.Domain

// ============================================
// Vertrag
// ============================================

/// Eine Rückmeldung der Bank. `Stage` nur auf Dialogebene: `sync`, `init`, `tan` (die Antwort auf die TAN, nur Consors)
/// oder `end`.
type Feedback = {
    Code: string
    Stage: string option
}

/// Fehler eines Aufrufs. Alle tragen nur Codes oder feste Sätze.
type SidecarError =
    /// Die Bank hat die Anmeldung abgelehnt (`loginRejectionCodes`, bei Consors auch bei `tan`). Codes aus dem Dialog.
    | LoginRejectedAtDialog of codes: string list
    /// 502 `bank-unreachable`: die Bank war nicht erreichbar, die Anmeldung kam nicht an.
    | BankUnreachable
    /// 502 `bank-timeout` oder kein Ende der Antwort: ob die Anmeldung ankam, ist unklar. Nie von selbst wiederholen.
    | BankTimeout
    /// 502 `bank-dialog-failed`: der Dialog brach ohne Ablehnung ab, nur Codes.
    | BankDialogFailed of codes: string list
    /// 400: der Dienst hat die Anfrage abgelehnt, mit seinen Problem-Codes.
    | RequestInvalid of problems: string list
    /// 503 `product-id-missing`: dem Dienst fehlt die Produktnummer.
    | ProductIdMissing
    /// Der Geschäftsvorfall wurde abgelehnt (9xxx auf Auftragsebene), Codes aus dem Auftrag.
    | OrderRejected of codes: string list
    /// Der Umsatzabruf der ING fand das Konto nicht (`accountFound: false`).
    | IngAccountNotFound
    /// Der Depotabruf fand das Depot nicht (`depotFound: false` ohne Ablehnung im Auftrag).
    | DepotNotFound
    /// Nur Consors: das Depot ist bekannt, die Antwort trägt aber keinen MT535-Teil. BB hält das nie für ein leeres
    /// Depot, sonst stünde es im Kassenbuch auf 0.
    | HoldingsNotDelivered
    /// Der Dienst selbst war nicht erreichbar (Verbindung abgelehnt, Name unbekannt).
    | SidecarUnreachable
    /// Antwort nicht lesbar oder unerwarteter Status (404, 500, andere). Die Seite sieht nur den Status;
    /// `serviceError` ist das Feld `error` aus dem Rumpf des Dienstes und gehört nur ins Server-Log.
    | ResponseInvalid of status: int * serviceError: string option

/// Der Saldo in einer Antwort von `/v1/statements` (ADR 0114). Der Dienst holt ihn im selben Dialog wie die Auszüge.
type IngBalanceAnswer =
    /// Betrag mit Vorzeichen und Währung aus `balance`. Das Buchungsdatum des Saldos liest BB nicht.
    | IngBalanceOf of Money
    /// Kein `balance` (oder `null`): die ING bot HKSAL nicht an, lehnte ab oder lieferte keinen Saldo.
    | IngNoBalance
    /// `balance` steht da, ist aber nicht lesbar. Die Dokumente gelten trotzdem.
    | IngBalanceUnreadable

/// Eine gelungene Antwort von `/v1/statements`: die CAMT.052-Dokumente und der Saldo des Kontos.
type IngStatements = {
    Documents: byte[] list
    Balance: IngBalanceAnswer
}

/// Urteil über eine Anmeldeablehnung (ADR 0102, Nachtrag 2026-11-22): 9942 unter den Codes heißt Passwort falsch,
/// alles andere ist eine Ablehnung, deren Codes die Sperre trägt.
let classifyLoginRejection (codes: string list) : LoginRejectionKind =
    if List.contains "9942" codes then WrongPassword else LoginRefused

/// Codes für eine Meldung, mit Komma getrennt.
let joinCodes (codes: string list) : string = String.concat ", " codes

let private isRejectionCode (code: string) = code.StartsWith "9"

/// Die 9xxx-Codes der Dialog-Rückmeldungen an diesen Stufen.
let private rejectionCodesAt (stages: string list) (dialog: Feedback list) : string list =
    dialog
    |> List.filter (fun f -> isRejectionCode f.Code && (f.Stage |> Option.exists (fun stage -> List.contains stage stages)))
    |> List.map (fun f -> f.Code)

/// Die Codes einer abgelehnten Anmeldung: jede 9xxx bei `sync` oder `init`. Eine 9xxx bei `end` lehnt nur das
/// Dialogende ab, die Daten davor gelten. Die Stufe `tan` gibt es nur bei Consors, dort urteilt `judgeConsors`.
let loginRejectionCodes (dialog: Feedback list) : string list = rejectionCodesAt [ "sync"; "init" ] dialog

let private feedbackDecoder (withStage: bool) : Decoder<Feedback> =
    Decode.object (fun get ->
        { Code = get.Required.Field "code" Decode.string
          Stage = if withStage then Some (get.Required.Field "stage" Decode.string) else None })

/// Was ein Eintrag der Kontenliste der ING ist (banking-import-h6qw5). Wählbar ist nur `Depot`: ein Depot mit einer
/// Nummer, die länger ist als ihr Schlüssel (`Server.Validation.depotNumberSelectable`). Ohne Nummer gäbe es keinen
/// Schlüssel, und bei einer kürzeren Nummer wäre der Schlüssel, der zum Client geht, die volle Depotnummer.
type IngListedKind =
    /// Ein Konto (kein HKWPD), mit Kontonummer, falls die ING sie nennt.
    | BankAccount of accountNumber: string option
    /// Ein wählbares Depot mit seiner Depotnummer.
    | Depot of depotNumber: string
    /// Ein Depot ohne Nummer oder mit einer Nummer nicht länger als ihr Schlüssel. Bleibt gespeichert, ist nie wählbar.
    | UnselectableDepot of depotNumber: string option

/// Die Art eines Eintrags aus dem Depot-Kennzeichen (HKWPD) und der Nummer. Eine leere Nummer gilt wie eine fehlende.
/// Eine Regel für den Dienst und die gespeicherte Kontenliste.
let ingListedKindOf (isDepot: bool) (accountNumber: string option) : IngListedKind =
    let number = accountNumber |> Option.filter (String.IsNullOrWhiteSpace >> not)
    match isDepot, number with
    | false, _ -> BankAccount number
    | true, Some depotNumber when Server.Validation.depotNumberSelectable depotNumber -> Depot depotNumber
    | true, _ -> UnselectableDepot number

/// Ein Eintrag der Kontenliste der ING (UPD) im Server (banking-import-h6qw5): das Konto, wie der Client es kennt, dazu
/// die Art mit der Konto- bzw. Depotnummer (`accountNumber`; Depot heißt: die ING erlaubt den Depotbestand, HKWPD). Die
/// Nummer verlässt den Server nie: an den Client geht `Account` (Konten) oder eine Sicht mit den letzten vier Ziffern
/// (Depots).
type IngListedAccount = {
    Account: IngBankAccount
    Kind: IngListedKind
}

/// Die Konto- bzw. Depotnummer eines Eintrags, falls bekannt.
let listedNumberOf (listed: IngListedAccount) : string option =
    match listed.Kind with
    | BankAccount number
    | UnselectableDepot number -> number
    | Depot number -> Some number

/// Ist der Eintrag ein Depot (wählbar oder nicht)?
let isListedDepot (listed: IngListedAccount) : bool =
    match listed.Kind with
    | BankAccount _ -> false
    | Depot _
    | UnselectableDepot _ -> true

let private sidecarAccountDecoder : Decoder<IngListedAccount> =
    Decode.object (fun get ->
        let operations = get.Required.Field "operations" (Decode.list Decode.string)
        { Account =
            { Iban = get.Required.Field "iban" Decode.string
              ProductName = get.Required.Field "productName" Decode.string
              StatementsAllowed = List.contains "HKCAZ" operations }
          // Ein Konto ohne `accountNumber` bleibt lesbar; leer gilt wie fehlend.
          Kind = ingListedKindOf (List.contains "HKWPD" operations) (get.Optional.Field "accountNumber" Decode.string) })

type private Feedbacks = { Dialog: Feedback list; Order: Feedback list }

let private feedbacksDecoder : Decoder<Feedbacks> =
    Decode.object (fun get ->
        { Dialog = get.Required.Field "dialog" (Decode.list (feedbackDecoder true))
          Order = get.Required.Field "order" (Decode.list (feedbackDecoder false)) })

let private accountsPayload : Decoder<IngListedAccount list> =
    Decode.field "accounts" (Decode.list sidecarAccountDecoder)

let private currencyPattern = RegularExpressions.Regex("^[A-Z]{3}$")

/// Betrag als Text mit Vorzeichen und Punkt, ohne Exponent und ohne Tausendertrenner, wie der Dienst ihn schreibt
/// (`format(…, "f")` in `fints-sidecar/contract.py`). `"+5"` ist erlaubt, `"1E+3"` bewusst nicht.
let private balanceAmountOf (text: string) : decimal option =
    match
        Decimal.TryParse(
            text,
            Globalization.NumberStyles.AllowLeadingSign ||| Globalization.NumberStyles.AllowDecimalPoint,
            Globalization.CultureInfo.InvariantCulture)
    with
    | true, amount -> Some amount
    | _ -> None

let private balanceDecoder : Decoder<Money> =
    Decode.object (fun get -> get.Required.Field "amount" Decode.string, get.Required.Field "currency" Decode.string)
    |> Decode.andThen (fun (amount, currency) ->
        match balanceAmountOf amount with
        | Some value when currencyPattern.IsMatch currency -> Decode.succeed { Amount = value; Currency = currency }
        | _ -> Decode.fail "Saldo nicht lesbar")

/// `balance` ist optional. Ein unlesbarer Saldo macht die Antwort nicht unlesbar, die Dokumente gelten.
let private balanceAnswerDecoder : Decoder<IngBalanceAnswer> =
    Decode.oneOf [ balanceDecoder |> Decode.map IngBalanceOf; Decode.succeed IngBalanceUnreadable ]

let private statementsPayload : Decoder<bool * string list * IngBalanceAnswer> =
    Decode.object (fun get ->
        get.Required.Field "accountFound" Decode.bool,
        get.Required.Field "documents" (Decode.list Decode.string),
        get.Optional.Field "balance" balanceAnswerDecoder |> Option.defaultValue IngNoBalance)

/// Fehlerrumpf des Dienstes: `error`, optional `codes` und `problems`. `message` wird nie gelesen.
type private ErrorBody = { Error: string; Codes: string list; Problems: string list }

let private errorBodyDecoder : Decoder<ErrorBody> =
    Decode.object (fun get ->
        { Error = get.Required.Field "error" Decode.string
          Codes = get.Optional.Field "codes" (Decode.list Decode.string) |> Option.defaultValue []
          Problems = get.Optional.Field "problems" (Decode.list Decode.string) |> Option.defaultValue [] })

let private unreadable (status: int) = ResponseInvalid (status, None)

/// Fehlerstatus des Dienstes nach Vertrag.
let private judgeError (status: int) (body: string) : SidecarError =
    match Decode.fromString errorBodyDecoder body with
    | Error _ -> unreadable status
    | Ok error ->
        match status, error.Error with
        | 400, _ -> RequestInvalid error.Problems
        | 502, "bank-unreachable" -> BankUnreachable
        | 502, "bank-timeout" -> BankTimeout
        | 502, "bank-dialog-failed" -> BankDialogFailed error.Codes
        | 503, "product-id-missing" -> ProductIdMissing
        | _ -> ResponseInvalid (status, Some error.Error)

/// Gemeinsames Urteil über eine 200-Antwort: erst die Anmeldung, dann der Auftrag, zuletzt die Daten. Eine
/// Ablehnung gilt auch, wenn die Daten fehlen. 3010 und 3997 sind keine Ablehnung (3xxx), sie stehen neben Daten.
let private judgeAnswer (status: int) (body: string) (payload: Decoder<'T>) : Result<'T, SidecarError> =
    if status <> 200 then Error (judgeError status body)
    else
        match Decode.fromString feedbacksDecoder body with
        | Error _ -> Error (unreadable status)
        | Ok answer ->
            match loginRejectionCodes answer.Dialog with
            | _ :: _ as codes -> Error (LoginRejectedAtDialog codes)
            | [] ->
                match answer.Order |> List.filter (fun f -> isRejectionCode f.Code) with
                | _ :: _ as rejected -> Error (OrderRejected (rejected |> List.map (fun f -> f.Code)))
                | [] ->
                    match Decode.fromString payload body with
                    | Ok value -> Ok value
                    | Error _ -> Error (unreadable status)

/// Urteil über eine Antwort von `POST /v1/accounts`: die Konten aus der UPD.
let judgeAccounts (status: int) (body: string) : Result<IngListedAccount list, SidecarError> =
    judgeAnswer status body accountsPayload

/// Urteil über eine Antwort von `POST /v1/statements`: die CAMT.052-Dokumente als Bytes aus Base64, unverändert, und
/// der Saldo, falls die Antwort einen trägt. Die Kodierung steht in der XML-Deklaration, `Camt052.readParts` liest sie
/// dort.
let judgeStatements (status: int) (body: string) : Result<IngStatements, SidecarError> =
    match judgeAnswer status body statementsPayload with
    | Error error -> Error error
    | Ok (false, _, _) -> Error IngAccountNotFound
    | Ok (true, documents, balance) ->
        try Ok { Documents = documents |> List.map Convert.FromBase64String; Balance = balance }
        with :? FormatException -> Error (unreadable status)

let private holdingsPayload : Decoder<bool * string list> =
    Decode.object (fun get ->
        get.Required.Field "depotFound" Decode.bool, get.Required.Field "parts" (Decode.list Decode.string))

/// Urteil über eine Antwort von `POST /v1/holdings` (ADR 0117 Punkt 4): die MT535-Teile als Bytes aus Base64,
/// unverändert und in Reihenfolge; `Mt535.readParts` liest sie als Latin-1. Eine 9xxx im Auftrag ist eine Ablehnung
/// (`OrderRejected`), auch wenn `depotFound` dann `false` ist; nur ohne Ablehnung heißt `false`, dass die Bank das
/// Depot unter diesen Zugangsdaten nicht kennt. Für die ING direkt, für Consors über `judgeConsorsHoldings`.
let judgeHoldings (status: int) (body: string) : Result<byte[] list, SidecarError> =
    match judgeAnswer status body holdingsPayload with
    | Error error -> Error error
    | Ok (false, _) -> Error DepotNotFound
    | Ok (true, parts) ->
        try Ok (parts |> List.map Convert.FromBase64String)
        with :? FormatException -> Error (unreadable status)

// ============================================
// Consors: Urteil mit TAN (ADR 0126, `fints-sidecar/README.md`, „TAN bei Consors“)
// ============================================

/// Warum ein Aufruf bei Consors keine Daten brachte.
type ConsorsError =
    /// Die Bank verlangt eine TAN, die Anfrage trug keine.
    | TanDemanded
    /// Die Bank hat die mitgeschickte TAN abgelehnt, mit ihren Codes. Keine abgelehnte PIN.
    | TanRejected of codes: string list
    /// Alles andere wie bei der ING, auch die abgelehnte Anmeldung (`LoginRejectedAtDialog`).
    | ConsorsCallFailed of SidecarError

/// Das Urteil über `tanRequired` vor allem anderen: eine solche Antwort trägt keine Daten. Eine 9xxx bei `tan` daneben
/// lehnt die TAN ab, ohne `tanRequired` die Anmeldung. Danach urteilt `judge` wie bei der ING.
let private judgeConsors (judge: int -> string -> Result<'T, SidecarError>) (status: int) (body: string) : Result<'T, ConsorsError> =
    let tanRequired = Decode.object (fun get -> get.Optional.Field "tanRequired" Decode.bool |> Option.defaultValue false)
    let judged () = judge status body |> Result.mapError ConsorsCallFailed
    match status, Decode.fromString tanRequired body, Decode.fromString feedbacksDecoder body with
    | 200, Ok required, Ok answer ->
        match required, rejectionCodesAt [ "tan" ] answer.Dialog with
        | true, [] -> Error TanDemanded
        | true, codes -> Error (TanRejected codes)
        | false, [] -> judged ()
        | false, codes -> Error (ConsorsCallFailed (LoginRejectedAtDialog codes))
    | _ -> judged ()

/// Die wählbaren Depots aus der UPD: erlaubt HKWPD und eine Nummer, die länger ist als ihr Schlüssel. Konten zählen
/// nicht, BB holt bei Consors nur den Depotbestand. Die IBAN liest BB nicht, ein Depot hat dort keine.
let private consorsDepotsPayload : Decoder<Server.Validation.ListedDepot list> =
    let entry : Decoder<Server.Validation.ListedDepot option> =
        Decode.object (fun get ->
            let operations = get.Required.Field "operations" (Decode.list Decode.string)
            let product = get.Required.Field "productName" Decode.string
            get.Optional.Field "accountNumber" Decode.string
            |> Option.filter (fun number -> List.contains "HKWPD" operations && Server.Validation.depotNumberSelectable number)
            |> Option.map (fun number -> { ListedNumber = number; ListedProduct = product }))
    Decode.field "accounts" (Decode.list entry) |> Decode.map (List.choose id)

/// Urteil über die Kontenliste von Consors (`POST /v1/accounts`): die wählbaren Depots.
let judgeConsorsDepots : int -> string -> Result<Server.Validation.ListedDepot list, ConsorsError> =
    judgeConsors (fun status body -> judgeAnswer status body consorsDepotsPayload)

/// Urteil über den Depotbestand von Consors (`POST /v1/holdings`), hinter der TAN wie `judgeHoldings`. Eine Antwort ohne
/// einen einzigen Teil ist anders als bei der ING kein leeres Depot (`HoldingsNotDelivered`).
let judgeConsorsHoldings : int -> string -> Result<byte[] list, ConsorsError> =
    judgeConsors (fun status body ->
        match judgeHoldings status body with
        | Ok [] -> Error HoldingsNotDelivered
        | judged -> judged)

/// Bereitschaft des Dienstes (`GET /health`), ohne Bankkontakt.
type SidecarHealth =
    | SidecarReady
    | SidecarNotReady

/// Urteil über eine Antwort von `GET /health`. Der Satz des Dienstes wird nicht übernommen.
let judgeHealth (status: int) (body: string) : Result<SidecarHealth, SidecarError> =
    let statusDecoder = Decode.field "status" Decode.string
    match status, Decode.fromString statusDecoder body with
    | 200, Ok "ok" -> Ok SidecarReady
    | 503, Ok "error" -> Ok SidecarNotReady
    | _ -> Error (unreadable status)

// ============================================
// Anfragen
// ============================================

/// Der Dienst und sein HTTP-Client. Tests speisen einen Client mit eigenem Handler ein.
type SidecarEndpoint = {
    Http: HttpClient
    BaseUrl: Uri
}

/// Der Dienst aus `FINTS_SIDECAR_URL` auf `http`. Ohne Wert oder mit einer Adresse, die keine absolute http-URL
/// ist, sind ING und Consors abgeschaltet (`None`).
let endpointFrom (readEnvironment: string -> string) (http: HttpClient) : SidecarEndpoint option =
    let raw = readEnvironment "FINTS_SIDECAR_URL"
    if String.IsNullOrWhiteSpace raw then None
    else
        let text = raw.Trim()
        let withSlash = if text.EndsWith "/" then text else text + "/"
        match Uri.TryCreate(withSlash, UriKind.Absolute) with
        | true, uri when uri.Scheme = Uri.UriSchemeHttp || uri.Scheme = Uri.UriSchemeHttps ->
            Some { Http = http; BaseUrl = uri }
        | _ -> None

/// Ein Aufruf. `callFailed` nimmt einen Fehler ohne Antwort in den Fehlertyp des Urteils auf.
let private postWith
    (callFailed: SidecarError -> 'Error)
    (endpoint: SidecarEndpoint)
    (path: string)
    (body: string)
    (judge: int -> string -> Result<'T, 'Error>)
    : Async<Result<'T, 'Error>> =
    async {
        try
            use content = new StringContent(body, Encoding.UTF8, "application/json")
            use! response = endpoint.Http.PostAsync(Uri(endpoint.BaseUrl, path), content) |> Async.AwaitTask
            let! text = response.Content.ReadAsStringAsync() |> Async.AwaitTask
            return judge (int response.StatusCode) text
        with
        | :? TaskCanceledException
        | :? OperationCanceledException -> return Error (callFailed BankTimeout)
        | :? HttpRequestException -> return Error (callFailed SidecarUnreachable)
        | :? AggregateException as ex when (ex.InnerException :? TaskCanceledException) -> return Error (callFailed BankTimeout)
        | :? AggregateException as ex when (ex.InnerException :? HttpRequestException) -> return Error (callFailed SidecarUnreachable)
    }

let private post endpoint path body judge = postWith id endpoint path body judge

/// Der Schlüssel der ING im Vertrag, Pflicht bei der Kontenliste und beim Depotbestand. Umsätze gibt es nur bei der ING,
/// dort nimmt der Dienst das Feld nicht an.
let private ingBank = "bank", Encode.string "ing"

/// Die Kontenliste der ING (`POST /v1/accounts`). Ein Anmeldeversuch.
let fetchAccountsWith (endpoint: SidecarEndpoint) (userId: string) (pin: string) : Async<Result<IngListedAccount list, SidecarError>> =
    let body =
        Encode.object [
            ingBank
            "userId", Encode.string (Server.Validation.normalizeIngUserId userId)
            "pin", Encode.string pin ]
        |> Encode.toString 0
    post endpoint "v1/accounts" body judgeAccounts

/// Die CAMT.052-Dokumente und der Saldo eines Kontos (`POST /v1/statements`), Von und Bis als Kalendertage. Ein
/// Anmeldeversuch.
let fetchStatementsWith
    (endpoint: SidecarEndpoint)
    (userId: string)
    (pin: string)
    (iban: string)
    (fromDay: DateTime)
    (toDay: DateTime)
    : Async<Result<IngStatements, SidecarError>> =
    let body =
        Encode.object [
            "userId", Encode.string (Server.Validation.normalizeIngUserId userId)
            "pin", Encode.string pin
            "iban", Encode.string (Server.Validation.normalizeIban iban)
            "from", Encode.string (fromDay.ToString("yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture))
            "to", Encode.string (toDay.ToString("yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture)) ]
        |> Encode.toString 0
    post endpoint "v1/statements" body judgeStatements

/// Der Depotbestand eines Depots (`POST /v1/holdings`, ADR 0117 Punkt 4): die MT535-Teile, beurteilt von
/// `judgeHoldings`. Ein Anmeldeversuch. Aufrufer ist der ING-Abruf (`IngImport.runIngFetchWith`).
let fetchHoldingsWith
    (endpoint: SidecarEndpoint)
    (userId: string)
    (pin: string)
    (depotNumber: string)
    : Async<Result<byte[] list, SidecarError>> =
    let body =
        Encode.object [
            ingBank
            "userId", Encode.string (Server.Validation.normalizeIngUserId userId)
            "pin", Encode.string pin
            "depotNumber", Encode.string depotNumber ]
        |> Encode.toString 0
    post endpoint "v1/holdings" body judgeHoldings

/// Eine Anfrage an Consors mit Zugangsdaten und der TAN, falls Roman eine eingegeben hat. Ein Anmeldeversuch.
let private postConsors endpoint path (userId: string) (pin: string) (tan: string option) fields judge =
    let body =
        Encode.object [
            "bank", Encode.string "consors"
            "userId", Encode.string userId
            "pin", Encode.string pin
            yield! tan |> Option.map (fun tan -> "tan", Encode.string tan) |> Option.toList
            yield! fields ]
        |> Encode.toString 0
    postWith ConsorsCallFailed endpoint path body judge

/// Die Depots der Consorsbank (`POST /v1/accounts`). Ein Anmeldeversuch.
let fetchConsorsDepotsWith
    (endpoint: SidecarEndpoint)
    (userId: string)
    (pin: string)
    (tan: string option)
    : Async<Result<Server.Validation.ListedDepot list, ConsorsError>> =
    postConsors endpoint "v1/accounts" userId pin tan [] judgeConsorsDepots

/// Der Depotbestand eines Depots der Consorsbank (`POST /v1/holdings`): die MT535-Teile. Ein Anmeldeversuch.
let fetchConsorsHoldingsWith
    (endpoint: SidecarEndpoint)
    (userId: string)
    (pin: string)
    (tan: string option)
    (depotNumber: string)
    : Async<Result<byte[] list, ConsorsError>> =
    postConsors endpoint "v1/holdings" userId pin tan [ "depotNumber", Encode.string depotNumber ] judgeConsorsHoldings

/// Ein Client für den Dienst. Großzügiges Zeitlimit: der Dienst liest je Bankantwort bis zu 60 Sekunden, ein
/// Umsatzabruf blättert über mehrere Antworten. Läuft es ab, gilt der Aufruf als `BankTimeout`.
let private liveHttp =
    lazy (
        let client = new HttpClient()
        client.Timeout <- TimeSpan.FromMinutes 5.0
        client)

/// Der Dienst des laufenden Servers, `None` ohne `FINTS_SIDECAR_URL`.
let liveEndpoint () : SidecarEndpoint option =
    endpointFrom Environment.GetEnvironmentVariable liveHttp.Value

/// Belegt der Fehler, dass die Anmeldung gelang? Nur ein beurteiltes Konto, Depot oder ein abgelehnter Auftrag. Ohne
/// Platzhalter, damit ein neuer Fehler eine Entscheidung verlangt.
let provesLogin (error: SidecarError) : bool =
    match error with
    | IngAccountNotFound
    | DepotNotFound
    | HoldingsNotDelivered
    | OrderRejected _ -> true
    | BankUnreachable
    | LoginRejectedAtDialog _
    | BankTimeout
    | BankDialogFailed _
    | RequestInvalid _
    | ProductIdMissing
    | SidecarUnreachable
    | ResponseInvalid _ -> false

/// Die Meldung zu einem Fehler außer der Anmeldeablehnung, als fester Satz für die Seite, mit der Bank des Aufrufs.
let sidecarErrorText (bank: ImportBank) (error: SidecarError) : string =
    let name = importBankInSentence bank
    match error with
    | LoginRejectedAtDialog codes -> $"Die {name} hat die Anmeldung abgelehnt (Code {joinCodes codes})."
    | BankUnreachable -> $"Die {name} ist gerade nicht erreichbar. Später noch einmal versuchen."
    | BankTimeout ->
        $"Die {name} hat nicht rechtzeitig geantwortet. Ob die Anmeldung angekommen ist, ist unklar. "
        + "BB versucht es nicht von selbst noch einmal."
    | BankDialogFailed codes -> $"Der Dialog mit der {name} ist abgebrochen (Code {joinCodes codes})."
    | RequestInvalid problems -> $"Der FinTS-Dienst hat die Anfrage abgelehnt ({joinCodes problems})."
    | ProductIdMissing -> "Dem FinTS-Dienst fehlt die Produktnummer. Sie gehört in die .env des Servers."
    | OrderRejected codes -> $"Die {name} hat den Auftrag abgelehnt (Code {joinCodes codes})."
    | IngAccountNotFound -> $"Die {name} kennt das Konto unter diesen Zugangsdaten nicht."
    | DepotNotFound -> $"Die {name} kennt das Depot unter diesen Zugangsdaten nicht."
    | HoldingsNotDelivered -> $"Die {name} hat keinen Bestand geliefert."
    | SidecarUnreachable -> "Der FinTS-Dienst auf dem Server antwortet nicht."
    | ResponseInvalid (status, None) -> $"Antwort des FinTS-Dienstes nicht lesbar (HTTP {status})."
    | ResponseInvalid (status, Some _) -> $"Der FinTS-Dienst meldet einen Fehler (HTTP {status})."

/// Die Logzeile zu einem Fehler, falls er mehr weiß als die Seite: das Feld `error` aus dem Rumpf des Dienstes. Nie
/// Kennung, PIN oder IBAN, die stehen in keinem Fehlerrumpf.
let sidecarErrorLogLine (bank: ImportBank) (endpoint: string) (error: SidecarError) : string option =
    match error with
    | ResponseInvalid (status, Some serviceError) ->
        Some $"{importBankName bank}: FinTS-Dienst meldet bei {endpoint} HTTP {status}, Fehler {serviceError}"
    | _ -> None

// ============================================
// Gate gegen parallele Anmeldeversuche
// ============================================

/// Gate gegen parallele Anmeldeversuche, je Zugang (Kennung) ein `SemaphoreSlim(1)`, je Bank eine eigene Instanz. Jeder
/// Aufruf des Dienstes ist ein Anmeldeversuch, und drei Fehlversuche sperren den Zugang bei der Bank. Zwei gleichzeitige
/// Versuche mit demselben falschen Passwort zählen doppelt, bevor die erste Ablehnung die Sperre in BB setzt. Läuft
/// schon ein Versuch, kommt sofort `busy` zurück, ohne Aufruf und ohne Warten.
///
/// Die eine Stelle für alle Wege, die eine Bank anrufen: bei der ING der Verbindungstest
/// (`IngSettings.testIngConnectionWith`) und der Abruf (`IngImport.runIngFetchWith`), im Server `liveLoginGate`; bei
/// Consors Verbindungstest, Anmelden mit TAN und Abruf (`Server.Consors.ConsorsDepot`). Prüfung der Sperre und Aufruf
/// gehören beide in `work`, damit ein zweiter Versuch die Sperre aus dem ersten schon sieht.
///
/// Dazu merkt sich das Gate jede Ablehnung im Speicher (Roman, 2026-12-02): scheitert das Schreiben der Sperre in die
/// Einstellungen, ruft der nächste Versuch die Bank trotzdem nicht mit demselben Passwort an. Die Erinnerung gilt
/// bis „Zugangsdaten speichern“ mit neuen Daten (`ForgetRejections`) oder bis ein Weg die Sperre aufhebt, der das
/// auch bei einer gespeicherten Sperre darf (`ForgetRejection`).
type BankLoginGate() =
    let gates = Collections.Concurrent.ConcurrentDictionary<string, Threading.SemaphoreSlim>(StringComparer.Ordinal)
    let rejections = Collections.Concurrent.ConcurrentDictionary<string, BankLoginBlock>(StringComparer.Ordinal)

    /// Merkt sich die Ablehnung für `access`, unabhängig davon, ob die Sperre gespeichert werden konnte.
    member _.RememberRejection(access: string, block: BankLoginBlock) : unit = rejections[access] <- block

    /// Die gemerkte Ablehnung für `access`, falls es eine gibt.
    member _.RememberedRejection(access: string) : BankLoginBlock option =
        match rejections.TryGetValue access with
        | true, block -> Some block
        | _ -> None

    /// Vergisst die Ablehnung für `access` (gelungener Verbindungstest, „Abrufen“ von Hand nach einer Ablehnung ohne 9942).
    member _.ForgetRejection(access: string) : unit = rejections.TryRemove access |> ignore

    /// Vergisst alle Ablehnungen: neue Zugangsdaten sind gespeichert.
    member _.ForgetRejections() : unit = rejections.Clear()

    /// Führt `work` aus, wenn für `access` gerade kein anderer Versuch läuft, sonst `busy`.
    member _.TryRun(access: string, busy: 'T, work: Async<'T>) : Async<'T> =
        async {
            let gate = gates.GetOrAdd(access, fun _ -> new Threading.SemaphoreSlim(1, 1))
            if not (gate.Wait 0) then return busy
            else
                try return! work
                finally gate.Release() |> ignore
        }

/// Die Sperre, die gilt: die gespeicherte oder die im Gate gemerkte. Passwort falsch geht vor, sonst die gespeicherte.
let effectiveLoginBlock (stored: BankLoginBlock option) (remembered: BankLoginBlock option) : BankLoginBlock option =
    match stored, remembered with
    | Some ({ Kind = WrongPassword } as block), _
    | _, Some ({ Kind = WrongPassword } as block) -> Some block
    | Some block, _
    | None, Some block -> Some block
    | None, None -> None

/// Das Gate der ING im laufenden Server, eines je Prozess.
let liveLoginGate = BankLoginGate()
