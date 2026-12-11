module Server.BankPort

open System
open Shared.Domain
open Server.ComdirectClient
open Server.BankConnection
open Server.ComdirectAuthSession

// Schmaler Bank-Port (ADR 0071 Punkt 5) und der Comdirect-Adapter für den Abruf mit Buchen (ADR 0102
// Punkt 7). Der Port bleibt der Comdirect-Verbindungsport für Start, TAN, Wiederaufnahme und Takt; der
// Abruf mit Buchen bekommt nur eine quellneutrale Abruffunktion (`comdirectFetch`). Nur Comdirect
// implementiert den Port, deshalb bleiben die `Comdirect*`-Typen in der Signatur.

// ============================================
// Quellneutraler Abruf
// ============================================

/// Was der Abruf mit Buchen von einer Quelle verlangt: Konto, Tage, Zeitpunkt und Berliner Kalendertag.
type FetchRequest = {
    /// Der Kontoschlüssel in der Sprache der Quelle. Comdirect erwartet ihre Konto-Id (`comdirect_account_id`);
    /// eine künftige Quelle legt hier ihren eigenen Kontoschlüssel ab, ihr Adapter liest ihn.
    AccountId: string
    DaysToFetch: int
    Now: DateTime
    Today: DateTime
}

/// Ein gescheiterter Abruf, schon vom Adapter der Quelle beschrieben: die Meldung für Sitzung und Historie
/// und das Detail fürs Log (Status und Code, nie ein Antwortrumpf, Invariante Fehlertexte).
type SourceFetchError = {
    Message: string
    LogDetail: string
}

// ============================================
// Comdirect: Meldung und Log-Detail eines Bankfehlers
// ============================================

/// Feste Meldung zu bekannten Comdirect-Fehlercodes. Der Code kommt aus `ComdirectClient`,
/// der Antwortrumpf erreicht diese Stelle nicht.
let private knownComdirectCodeMessage (code: string) : string option =
    match code with
    | "TAN_UNGUELTIG" -> Some "Please confirm the TAN in your banking app first."
    | "SESSION_EXPIRED" -> Some "Your session has expired. Please start a new sync."
    | "UNAUTHORIZED" -> Some "Authorization failed. Please check your credentials."
    | _ -> None

/// Converts ComdirectError to a message for the client: status and error code, never a response body.
let comdirectErrorToString (error: ComdirectError) : string =
    match error with
    | ComdirectError.AuthenticationFailed msg -> $"Authentication failed: {msg}"
    | ComdirectError.TanChallengeExpired -> "TAN challenge expired. Please start a new sync and confirm within the time limit."
    | ComdirectError.TanRejected -> "TAN was rejected. Please try again."
    | ComdirectError.SessionExpired -> "Session expired. Please start a new sync."
    | ComdirectError.InvalidCredentials -> "Invalid credentials. Please check your Comdirect settings."
    | ComdirectError.NetworkError (0, _) -> "Network error: Comdirect did not answer."
    | ComdirectError.NetworkError (429, _) ->
        "Comdirect hat zu viele Anfragen in kurzer Zeit abgelehnt. In einer Minute noch einmal abrufen."
    | ComdirectError.NetworkError (status, code) ->
        match knownComdirectCodeMessage code with
        | Some message -> message
        | None when isSafeErrorCode code -> $"Network error (HTTP {status}): {code}"
        | None -> $"Network error (HTTP {status})"
    | ComdirectError.InvalidResponse msg -> $"Invalid response: {msg}"

/// Status und Code eines Bankfehlers fürs Log (Invariante Fehlertexte, ADR 0071 Punkt 3): nie der
/// Antwortrumpf. Ein `NetworkError` trägt schon nur den gefilterten Code, `AuthenticationFailed` schon
/// „HTTP 401“ samt Code. Rein.
let bankErrorLogDetail (error: ComdirectError) : string =
    match error with
    | ComdirectError.NetworkError (status, code) when isSafeErrorCode code -> $"HTTP {status}, Code {code}"
    | ComdirectError.NetworkError (status, _) -> $"HTTP {status}"
    | ComdirectError.AuthenticationFailed detail -> detail
    | ComdirectError.SessionExpired -> "HTTP 403"
    | ComdirectError.TanChallengeExpired -> "TAN abgelaufen"
    | ComdirectError.TanRejected -> "TAN abgelehnt"
    | ComdirectError.InvalidCredentials -> "Zugangsdaten ungültig"
    | ComdirectError.InvalidResponse _ -> "Antwort nicht lesbar"

// ============================================
// Comdirect-Port
// ============================================

/// Was der Abruf über die Bankverbindung wissen muss. Eine offene Challenge gibt keine Daten frei.
type BankLinkStatus =
    | BankReady
    | BankAuthRequired

type BankPort = {
    /// Nimmt eine gespeicherte Verbindung auf, falls keine aktiv ist. Läuft vor `Status`, wenn ein
    /// Sync startet. Nie eine Challenge.
    Resume: unit -> Async<unit>
    Status: unit -> BankLinkStatus
    /// Startet eine Challenge, solange die Bedingung gilt, sonst `Ok None` ohne Bankkontakt. Geprüft
    /// wird direkt vor der Anmeldung. Nur eine Handlung von Roman ruft das auf.
    StartAuth: (unit -> bool) -> ComdirectSettings -> Async<ComdirectResult<Challenge option>>
    CompleteAuth: unit -> Async<ComdirectResult<unit>>
    /// Konto-Id, Tage, heutiger Kalendertag.
    FetchTransactions: string -> int -> DateTime -> Async<ComdirectResult<BankTransaction list>>
    /// Die Salden aller Konten in derselben Sitzung, ohne TAN (ADR 0114).
    FetchBalances: unit -> Async<ComdirectResult<ComdirectAccountBalance list>>
    /// Die Meldung eines Bankfehlers für Sitzung, Historie und Aufrufer (live `comdirectErrorToString`).
    DescribeError: ComdirectError -> string
}

let comdirectBankPort (ports: ConnectionPorts) (clock: unit -> DateTimeOffset) : BankPort =
    { Resume = fun () -> awaitResumeWith ports (clock ())
      Status = fun () ->
        match connectionState ports with
        | Connected _ -> BankReady
        | Disconnected
        | ChallengePending _ -> BankAuthRequired
      StartAuth = startChallengeWhileWith ports
      CompleteAuth = fun () -> confirmChallengeWith ports
      FetchTransactions = fun accountId days today -> fetchTransactionsWith ports (clock ()) accountId days today
      FetchBalances = fun () -> fetchBalancesWith ports
      DescribeError = comdirectErrorToString }

/// Der Comdirect-Fehler als quellneutraler Abruffehler: Meldung über den Port, Log-Detail mit Status und Code.
let comdirectFetchError (bank: BankPort) (error: ComdirectError) : SourceFetchError =
    { Message = bank.DescribeError error
      LogDetail = bankErrorLogDetail error }

/// Die quellneutrale Abruffunktion des Comdirect-Ports für den Abruf mit Buchen (ADR 0102 Punkt 7).
let comdirectFetch (bank: BankPort) (request: FetchRequest) : Async<Result<BankTransaction list, SourceFetchError>> =
    async {
        match! bank.FetchTransactions request.AccountId request.DaysToFetch request.Today with
        | Ok transactions -> return Ok transactions
        | Error error -> return Error (comdirectFetchError bank error)
    }

/// Der Satz fürs Log, wenn die Saldo-Antwort das Importkonto nicht enthält.
let balanceAccountMissingDetail = "Importkonto nicht in der Saldo-Antwort"

/// Der Satz fürs Log, wenn die Saldo-Antwort das Importkonto nennt, sein Saldo aber nicht lesbar ist.
let balanceUnreadableDetail = "Saldo des Importkontos nicht lesbar"

/// Der Satz fürs Log, wenn beim Saldoabruf keine Verbindung besteht. Dann gab es keinen Bankkontakt, also auch keinen
/// HTTP-Status.
let balanceNotConnectedDetail = "keine Verbindung zur Bank, kein Saldoabruf"

/// Der quellneutrale Saldoabruf des Comdirect-Ports (ADR 0114): der gebuchte Saldo des Kontos aus
/// `request.AccountId`, oder das Log-Detail, warum er fehlt (Status und Code, nie ein Antwortrumpf).
let comdirectFetchBalance (bank: BankPort) (request: FetchRequest) : Async<Result<Money, string>> =
    async {
        match bank.Status () with
        | BankAuthRequired -> return Error balanceNotConnectedDetail
        | BankReady ->
            match! bank.FetchBalances () with
            | Error error -> return Error (bankErrorLogDetail error)
            | Ok balances ->
                match balanceOfAccount request.AccountId balances with
                | BalanceFound balance -> return Ok balance
                | BalanceUnreadable -> return Error balanceUnreadableDetail
                | AccountNotInAnswer -> return Error balanceAccountMissingDetail
    }
