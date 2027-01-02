module Server.ComdirectClient

open System
open System.Net.Http
open System.Net.Http.Headers
open Thoth.Json.Net
open FsToolkit.ErrorHandling
open Shared.Domain

// ============================================
// Types
// ============================================

/// OAuth tokens from Comdirect API
type Tokens = {
    Access: string
    Refresh: string
    /// Ablaufzeit des Access-Tokens. None, wenn Comdirect beim Login kein `expires_in` schickt.
    ExpiresAt: DateTimeOffset option
}

/// Urteil über einen gescheiterten Refresh (ADR 0071 Punkt 3). `reason` trägt nur Status und
/// `error`-Code, nie den Antwortrumpf.
type RefreshFailure =
    /// 400, 401 oder ein anderes 4xx: das Refresh-Token ist verbraucht, es braucht eine neue TAN.
    | ReloginRequired of reason: string
    /// Status 0, 429, 5xx oder nicht lesbare Antwort: die Verbindung bleibt, später erneut versuchen.
    | RetryLater of reason: string

/// Push-TAN challenge from Comdirect
type Challenge = {
    Id: string
    Type: string  // "P_TAN_PUSH"
}

/// Request info for Comdirect API calls
type RequestInfo = {
    RequestId: string
    SessionId: string
}
with
    member this.Encode() =
        let requestInfo = {|
            clientRequestId = {|
                sessionId = this.SessionId
                requestId = this.RequestId
            |}
        |}
        Encode.Auto.toString(0, requestInfo)

/// API keys for Comdirect OAuth
type ApiKeys = {
    ClientId: string
    ClientSecret: string
}

/// Complete auth session state
type AuthSession = {
    RequestInfo: RequestInfo
    SessionId: string
    Tokens: Tokens
    SessionIdentifier: string
    Challenge: Challenge option
}

// ============================================
// Constants
// ============================================

let private endpoint = "https://api.comdirect.de/"

// ============================================
// JSON Decoders
// ============================================

/// `expires_in` ist relativ, die Uhr kommt deshalb als Parameter.
let private tokensDecoderAt (now: DateTimeOffset) : Decoder<Tokens> =
    Decode.object (fun get -> {
        Access = get.Required.Field "access_token" Decode.string
        Refresh = get.Required.Field "refresh_token" Decode.string
        ExpiresAt =
            get.Optional.Field "expires_in" Decode.int
            |> Option.map (fun seconds -> now.AddSeconds(float seconds))
    })

let internal challengeDecoder: Decoder<Challenge> =
    Decode.object (fun get -> {
        Id = get.Required.Field "id" Decode.string
        Type = get.Required.Field "typ" Decode.string
    })

/// Eine Zeile im Banktext der Comdirect: zwei Ziffern Zeilennummer, dann 35 Zeichen, mit Leerzeichen aufgefüllt.
let [<Literal>] private RemittanceLineLength = 37

/// Der Banktext ohne Zeilennummern. Die Zeilen stehen ohne Umbruch hintereinander; eine Nummer fällt nur weg, wenn sie
/// am Anfang einer Zeile steht (gezählt am Rohtext) und die erwartete laufende Nummer ist (01, 02, 03 …). Ab der ersten
/// Abweichung bleibt der Rest, wie er ist. Die Zeilen hängen ohne Zeichen dazwischen aneinander, sonst zerfiele ein Wort
/// über die Zeilengrenze (categorization-sr0zs).
let internal removeLineNumberPrefixes (text: string) : string =
    let isLineStart (number: int) (start: int) =
        start + 2 <= text.Length && text.Substring(start, 2) = number.ToString "00"
    let rec linesFrom (number: int) (start: int) =
        if isLineStart number start then
            let next = min text.Length (start + RemittanceLineLength)
            text.Substring(start + 2, next - start - 2) :: linesFrom (number + 1) next
        else
            [ text.Substring start ]
    let withoutNumbers =
        if text.Contains '\n' then
            // Kein Raster: am Zeilenanfang fallen zwei Ziffern vor Buchstabe oder Ziffer weg, ohne Blick auf die laufende Nummer.
            System.Text.RegularExpressions.Regex.Replace(text, @"(^|\n)\d{2}(?=[A-Za-zÄÖÜäöüß0-9])", "$1")
        elif isLineStart 1 0 then
            linesFrom 1 0 |> String.concat ""
        else
            // Beginnt nicht mit 01: nur zwei Ziffern direkt vor einem Buchstaben am Anfang fallen weg.
            System.Text.RegularExpressions.Regex.Replace(text, @"^\d{2}(?=[A-Za-zÄÖÜäöüß])", "")
    withoutNumbers.Trim()

/// Detects whether a memo originates from a Comdirect Visa-Debitkarte/Kartenzahlung
/// transaction. These memos have no remitter/creditor in the API response, so the
/// merchant name must be extracted from the memo itself.
let internal isCardPaymentMemo (memo: string) : bool =
    memo.Contains("Kartenzahlung") || memo.Contains("Visa-Debitkarte")

/// Extracts the merchant name from a Comdirect card-payment memo.
/// Convention: merchant appears at the very beginning of the memo, followed by a
/// comma and metadata (phone, location, "Karte Nr.", etc.). Without this fallback
/// the YNAB upload sends payee_name="Unknown" which YNAB may convert to a transfer.
let internal extractCardMerchant (memo: string) : string option =
    if not (isCardPaymentMemo memo) then
        None
    else
        let firstComma = memo.IndexOf(',')
        let candidate =
            if firstComma >= 0 then memo.Substring(0, firstComma)
            else memo
        let trimmed = candidate.Trim()
        if String.IsNullOrWhiteSpace(trimmed) then None
        elif trimmed |> Seq.forall (fun c -> Char.IsDigit(c) || Char.IsWhiteSpace(c)) then None
        else Some trimmed

/// Die Logzeile, wenn einem Umsatz `amount.unit` fehlt. Sie nennt nichts aus der Buchung, auch nicht die Reference:
/// die identifiziert eine Buchung (banking-import-w70sb).
let missingCurrencyLogText = "Umsatz ohne Währung, als EUR gelesen"

/// Ein Umsatz aus der Antwort. Fehlt `amount.unit`, gilt EUR, und `log` bekommt `missingCurrencyLogText`; der Abruf
/// scheitert daran nicht.
let private transactionDecoderWith (log: string -> unit) : Decoder<BankTransaction> =
    Decode.object (fun get ->
        // Extract name (can be remitter or creditor)
        let payee =
            match get.Optional.At ["remitter"; "holderName"] Decode.string with
            | Some name -> Some name
            | None -> get.Optional.At ["creditor"; "holderName"] Decode.string

        // Parse booking date
        let bookingDate =
            get.Required.Field "bookingDate" Decode.string
            |> DateTime.Parse

        // Get amount
        let amountValue = get.Required.At ["amount"; "value"] Decode.decimal
        let currency =
            match get.Optional.At ["amount"; "unit"] Decode.string with
            | Some unit -> unit
            | None ->
                log missingCurrencyLogText
                "EUR"

        // Get reference and memo
        let reference = get.Required.Field "reference" Decode.string
        let memo =
            get.Required.Field "remittanceInfo" Decode.string
            |> removeLineNumberPrefixes

        // For Visa-Debitkarte transactions Comdirect omits remitter/creditor —
        // fall back to merchant name from the memo so YNAB doesn't see "Unknown".
        let effectivePayee =
            match payee with
            | Some _ -> payee
            | None -> extractCardMerchant memo

        // Create transaction ID from reference
        let transactionId = TransactionId reference

        {
            Id = transactionId
            BookingDate = bookingDate
            Amount = { Amount = amountValue; Currency = currency }
            Payee = effectivePayee
            Memo = memo
            Reference = reference
            RawData = ""  // TODO: Store raw JSON if needed for debugging
        }
    )

/// Die Umsätze einer Seite (`values`), Logzeilen über `log`.
let internal transactionsDecoderWith (log: string -> unit) : Decoder<BankTransaction list> =
    Decode.field "values" (Decode.list (transactionDecoderWith log))

/// Live schreibt der Decoder ins Server-Log.
let private transactionsDecoder: Decoder<BankTransaction list> =
    transactionsDecoderWith (eprintfn "Comdirect: %s")

/// Der gebuchte Saldo eines Kontos aus der Saldo-Antwort (REST-Doku, Objekt `AccountBalance`, ADR 0114). `balance` ist
/// laut Doku der „Aktuelle Kontostand (Saldo)“. `availableCashAmount` (Kontostand plus Kreditlinie minus vorgemerkte
/// Beträge, der Verfügungsrahmen) liest BB nicht. `Balance` ist `None`, wenn der Eintrag das Konto nennt, sein Saldo
/// aber nicht lesbar ist: so bleibt „Konto fehlt“ von „Saldo unlesbar“ unterscheidbar.
type ComdirectAccountBalance = {
    AccountId: string
    Balance: Money option
}

/// Die Konto-Id eines Eintrags: laut Doku in `accountId`, ersatzweise in `account.accountId`.
let private balanceAccountIdDecoder: Decoder<string> =
    Decode.oneOf [ Decode.field "accountId" Decode.string; Decode.at [ "account"; "accountId" ] Decode.string ]

/// Der gebuchte Saldo eines Eintrags, `None`, wenn `balance` fehlt oder nicht lesbar ist.
let private bookedBalanceDecoder: Decoder<Money option> =
    Decode.oneOf [
        Decode.field "balance" (
            Decode.object (fun get ->
                Some { Amount = get.Required.Field "value" Decode.decimal
                       Currency = get.Required.Field "unit" Decode.string }))
        Decode.succeed None ]

/// Die Salden aller Konten (`values`). Ein Eintrag ohne lesbare Konto-Id fällt weg: ein fremdes Konto in der Antwort
/// soll den Saldo des Importkontos nicht verhindern. Ein Eintrag mit Konto-Id, aber ohne lesbaren Saldo bleibt mit
/// `Balance = None` stehen.
let internal accountBalancesDecoder: Decoder<ComdirectAccountBalance list> =
    let entry =
        Decode.oneOf [
            Decode.map2 (fun id balance -> Some { AccountId = id; Balance = balance }) balanceAccountIdDecoder bookedBalanceDecoder
            Decode.succeed None ]
    Decode.field "values" (Decode.list entry) |> Decode.map (List.choose id)

/// Was die Saldo-Antwort über ein Konto sagt.
type AccountBalanceLookup =
    | BalanceFound of Money
    /// Das Konto steht in der Antwort, sein Saldo ist nicht lesbar.
    | BalanceUnreadable
    /// Das Konto steht nicht in der Antwort.
    | AccountNotInAnswer

/// Der Saldo des Kontos mit dieser Konto-Id (`comdirect_account_id`) aus den Salden aller Konten. Rein.
let balanceOfAccount (accountId: string) (balances: ComdirectAccountBalance list) : AccountBalanceLookup =
    match balances |> List.tryFind (fun b -> b.AccountId = accountId) with
    | Some { Balance = Some balance } -> BalanceFound balance
    | Some { Balance = None } -> BalanceUnreadable
    | None -> AccountNotInAnswer

// ============================================
// HTTP Helper Functions
// ============================================

let private createHttpClient() =
    let client = new HttpClient()
    client.DefaultRequestHeaders.Accept.Add(MediaTypeWithQualityHeaderValue("application/json"))
    client

/// Ein Fehlercode ist ein kurzes Wort aus Buchstaben und Unterstrichen (`invalid_grant`,
/// `TAN_UNGUELTIG`). Alles andere, etwa ein Wert mit Ziffern, könnte ein Token sein.
let internal isSafeErrorCode (text: string) : bool =
    System.Text.RegularExpressions.Regex.IsMatch(text, @"^[A-Za-z_]{1,40}$")

/// Zieht aus einem Fehlerrumpf nur den Code (OAuth `error`, Comdirect-API `code`). Der Rumpf
/// selbst verlässt diese Funktion nie: er kann Tokens und Kontodaten tragen (ADR 0071 Punkt 3).
let private errorCodeOf (content: string) : string option =
    let decoder = Decode.oneOf [ Decode.field "error" Decode.string; Decode.field "code" Decode.string ]
    match Decode.fromString decoder content with
    | Ok code when isSafeErrorCode code -> Some code
    | _ -> None

/// Status und, falls vorhanden, `error`-Code für Meldung und Log.
let private describeFailure (status: int) (content: string) : string =
    match errorCodeOf content with
    | Some code -> sprintf "HTTP %d: %s" status code
    | None -> sprintf "HTTP %d" status

/// Fester Text statt der Decoder-Meldung: Thoth zitiert darin den gelesenen Wert.
let private unreadableResponse (status: int) : string =
    sprintf "HTTP %d: Antwort nicht lesbar" status

/// Feste deutsche Sätze für Fehler, die BB selbst erkennt (banking-import-zm271). `BankPort.comdirectErrorToString`
/// gibt nur Sätze aus `ownErrorSentences` unverändert weiter, jeder andere Text im Fehler (Status, Code) bleibt im Log.
let pushTanOnlyText =
    "Comdirect hat ein anderes TAN-Verfahren als Push-TAN angeboten. BB kann nur Push-TAN: in der Comdirect-App Push-TAN als Verfahren wählen."
let missingChallengeHeaderText = "Comdirect hat die Anfrage zur TAN ohne ihre Angaben geschickt. Noch einmal abrufen."
let noChallengeInSessionText = "Zur Anmeldung bei Comdirect fehlt die Push-TAN. Noch einmal abrufen."
let repeatedPageText = "Die Bank liefert dieselbe Umsatzseite erneut, der Abruf wäre unvollständig."
let tooManyPagesText = "Der Zeitraum umfasst zu viele Umsatzseiten, der Abruf wäre unvollständig."

/// Ausnahmen tragen nur ihren Typnamen weiter, ihr Text kann die Anfrage-URL enthalten.
let private transportError (ex: exn) : ComdirectError =
    ComdirectError.NetworkError (0, ex.GetType().Name)

let private httpError (status: int) (content: string) : ComdirectError =
    match status with
    | 401 -> ComdirectError.AuthenticationFailed (describeFailure status content)
    | 403 -> ComdirectError.SessionExpired
    | _ -> ComdirectError.NetworkError (status, errorCodeOf content |> Option.defaultValue "")

let private handleResponse<'T> (decoder: Decoder<'T>) (response: HttpResponseMessage) : Async<ComdirectResult<'T>> =
    async {
        let! content = response.Content.ReadAsStringAsync() |> Async.AwaitTask
        let status = int response.StatusCode

        if response.IsSuccessStatusCode then
            match Decode.fromString decoder content with
            | Ok value -> return Ok value
            | Error _ -> return Error (ComdirectError.InvalidResponse (unreadableResponse status))
        else
            return Error (httpError status content)
    }

/// Comdirect lehnt zu viele Anfragen in kurzer Zeit mit 429 ab (banking-import-xmn6m). Eine Datenanfrage im Abruf
/// wird dann höchstens so oft wiederholt.
let [<Literal>] RateLimitRetries = 2

/// Pause vor einer Wiederholung nach 429: der Wert aus `Retry-After` in Sekunden, wenn er über 0 und höchstens 5 s
/// beträgt, sonst 1 s. Ein Datum statt Sekunden gilt als fehlender Wert. Mit 0 s liefen die Wiederholungen sofort
/// wieder ins Limit.
let internal rateLimitPause (retryAfter: RetryConditionHeaderValue) : TimeSpan =
    let fallback = TimeSpan.FromSeconds 1.0
    if isNull retryAfter || not retryAfter.Delta.HasValue then fallback
    else
        let delta = retryAfter.Delta.Value
        if delta > TimeSpan.Zero && delta <= TimeSpan.FromSeconds 5.0 then delta else fallback

/// GET einer Datenanfrage, die nach 429 bis zu `retries`-mal wiederholt wird. Gewartet wird über `wait`, live
/// `Async.Sleep`. Jeder Versuch baut eine neue Anfrage, eine gesendete lässt sich nicht erneut senden. Alle anderen
/// Status gehen unverändert an `handleResponse`, eine 429 nach der letzten Wiederholung ebenfalls.
let private getRetryingOnRateLimit<'T>
    (wait: TimeSpan -> Async<unit>) (retries: int) (client: HttpClient) (decoder: Decoder<'T>)
    (newRequest: unit -> HttpRequestMessage) : Async<ComdirectResult<'T>> =
    let rec attempt retriesLeft =
        async {
            let! outcome =
                async {
                    try
                        use request = newRequest ()
                        use! response = client.SendAsync(request) |> Async.AwaitTask
                        if int response.StatusCode = 429 && retriesLeft > 0 then
                            return Choice2Of2 (rateLimitPause response.Headers.RetryAfter)
                        else
                            let! result = handleResponse decoder response
                            return Choice1Of2 result
                    with
                    | ex -> return Choice1Of2 (Error (transportError ex))
                }
            match outcome with
            | Choice1Of2 result -> return result
            | Choice2Of2 pause ->
                do! wait pause
                return! attempt (retriesLeft - 1)
        }
    attempt retries

/// Anfrage an den OAuth-Endpunkt. `FormUrlEncodedContent` kodiert jeden Wert, ein `&` oder `+`
/// im Passwort bleibt damit Teil des Werts.
let private tokenRequest (fields: (string * string) list) : HttpRequestMessage =
    let request = new HttpRequestMessage(HttpMethod.Post, endpoint + "oauth/token")
    request.Headers.Accept.Add(MediaTypeWithQualityHeaderValue("application/json"))
    request.Content <-
        new FormUrlEncodedContent(fields |> List.map System.Collections.Generic.KeyValuePair)
    request

/// GET mit Sitzungs-Headern je Anfrage: ein eingespeister Client bleibt unverändert und
/// lässt sich wiederverwenden.
let private sessionGet (requestInfo: RequestInfo) (tokens: Tokens) (url: string) : HttpRequestMessage =
    let request = new HttpRequestMessage(HttpMethod.Get, url)
    request.Headers.Accept.Add(MediaTypeWithQualityHeaderValue("application/json"))
    request.Headers.Authorization <- AuthenticationHeaderValue("Bearer", tokens.Access)
    request.Headers.Add("x-http-request-info", requestInfo.Encode())
    request

// ============================================
// OAuth Flow Functions
// ============================================

/// Step 1: Initialize OAuth with client credentials and user credentials
let initOAuthWith (client: HttpClient) (credentials: ComdirectSettings) (apiKeys: ApiKeys) : Async<ComdirectResult<Tokens>> =
    async {
        use request =
            tokenRequest [
                "client_id", apiKeys.ClientId
                "client_secret", apiKeys.ClientSecret
                "username", credentials.Username
                "password", credentials.Password
                "grant_type", "password"
            ]

        try
            let! response = client.SendAsync(request) |> Async.AwaitTask
            return! handleResponse (tokensDecoderAt DateTimeOffset.UtcNow) response
        with
        | ex -> return Error (transportError ex)
    }

let initOAuth (credentials: ComdirectSettings) (apiKeys: ApiKeys) : Async<ComdirectResult<Tokens>> =
    async {
        use client = createHttpClient()
        return! initOAuthWith client credentials apiKeys
    }

/// Step 2: Get session identifier
let getSessionIdentifierWith (client: HttpClient) (requestInfo: RequestInfo) (tokens: Tokens) : Async<ComdirectResult<string>> =
    async {
        // Decode the first item in the array and get the identifier field
        let identifierDecoder = Decode.index 0 (Decode.field "identifier" Decode.string)

        try
            use request = sessionGet requestInfo tokens (endpoint + "api/session/clients/user/v1/sessions")
            let! response = client.SendAsync(request) |> Async.AwaitTask
            return! handleResponse identifierDecoder response
        with
        | ex -> return Error (transportError ex)
    }

let getSessionIdentifier (requestInfo: RequestInfo) (tokens: Tokens) : Async<ComdirectResult<string>> =
    async {
        use client = createHttpClient()
        return! getSessionIdentifierWith client requestInfo tokens
    }

/// Erneuert die Tokens ohne TAN (ADR 0071 Punkt 3). Der Client kommt von außen, die Uhr ebenso.
/// Eine 200-Antwort ohne `expires_in` gilt als nicht lesbar: ohne Ablaufzeit lässt sich der
/// nächste Refresh nicht planen.
let refreshTokens (client: HttpClient) (apiKeys: ApiKeys) (now: DateTimeOffset) (tokens: Tokens) : Async<Result<Tokens, RefreshFailure>> =
    async {
        try
            use request =
                tokenRequest [
                    "client_id", apiKeys.ClientId
                    "client_secret", apiKeys.ClientSecret
                    "grant_type", "refresh_token"
                    "refresh_token", tokens.Refresh
                ]

            let! response = client.SendAsync(request) |> Async.AwaitTask
            let! content = response.Content.ReadAsStringAsync() |> Async.AwaitTask
            let status = int response.StatusCode

            if response.IsSuccessStatusCode then
                match Decode.fromString (tokensDecoderAt now) content with
                | Ok refreshed when refreshed.ExpiresAt.IsSome -> return Ok refreshed
                | _ -> return Error (RetryLater (unreadableResponse status))
            elif status >= 400 && status < 500 && status <> 429 then
                return Error (ReloginRequired (describeFailure status content))
            else
                return Error (RetryLater (describeFailure status content))
        with
        | ex -> return Error (RetryLater (sprintf "Status 0: %s" (ex.GetType().Name)))
    }

let refreshTokensLive (apiKeys: ApiKeys) (now: DateTimeOffset) (tokens: Tokens) : Async<Result<Tokens, RefreshFailure>> =
    async {
        use client = createHttpClient()
        return! refreshTokens client apiKeys now tokens
    }

/// Step 3: Request TAN challenge (Push-TAN)
let requestTanChallenge (requestInfo: RequestInfo) (tokens: Tokens) (sessionIdentifier: string) : Async<ComdirectResult<Challenge>> =
    async {
        use client = createHttpClient()

        client.DefaultRequestHeaders.Authorization <- AuthenticationHeaderValue("Bearer", tokens.Access)
        client.DefaultRequestHeaders.Add("x-http-request-info", requestInfo.Encode())

        let sessionPayload = {| identifier = sessionIdentifier; sessionTanActive = true; activated2FA = true |}
        let json = Encode.Auto.toString(0, sessionPayload)

        use content = new StringContent(json)
        content.Headers.ContentType <- MediaTypeHeaderValue("application/json")

        try
            let url = sprintf "%sapi/session/clients/user/v1/sessions/%s/validate" endpoint sessionIdentifier
            let! response = client.PostAsync(url, content) |> Async.AwaitTask

            if response.IsSuccessStatusCode then
                // Challenge info is in the x-once-authentication-info header
                let headerName = "x-once-authentication-info"

                if response.Headers.Contains(headerName) then
                    let headerValue = response.Headers.GetValues(headerName) |> Seq.head

                    match Decode.fromString challengeDecoder headerValue with
                    | Ok challenge ->
                        // Verify it's a Push-TAN challenge
                        if challenge.Type = "P_TAN_PUSH" then
                            return Ok challenge
                        else
                            return Error (ComdirectError.AuthenticationFailed pushTanOnlyText)
                    | Error _ -> return Error (ComdirectError.InvalidResponse (unreadableResponse (int response.StatusCode)))
                else
                    return Error (ComdirectError.InvalidResponse missingChallengeHeaderText)
            else
                let! content = response.Content.ReadAsStringAsync() |> Async.AwaitTask
                return Error (ComdirectError.NetworkError (int response.StatusCode, errorCodeOf content |> Option.defaultValue ""))
        with
        | ex -> return Error (transportError ex)
    }

/// Step 4: Activate session after TAN confirmation
let activateSession (requestInfo: RequestInfo) (tokens: Tokens) (sessionIdentifier: string) (challengeId: string) : Async<ComdirectResult<unit>> =
    async {
        use client = createHttpClient()

        client.DefaultRequestHeaders.Authorization <- AuthenticationHeaderValue("Bearer", tokens.Access)
        client.DefaultRequestHeaders.Add("x-http-request-info", requestInfo.Encode())

        // Add TAN challenge headers
        let authInfo = {| id = challengeId |}
        client.DefaultRequestHeaders.Add("x-once-authentication-info", Encode.Auto.toString(0, authInfo))
        client.DefaultRequestHeaders.Add("x-once-authentication", "000000")

        let sessionPayload = {| identifier = sessionIdentifier; sessionTanActive = true; activated2FA = true |}
        let json = Encode.Auto.toString(0, sessionPayload)

        use content = new StringContent(json)
        content.Headers.ContentType <- MediaTypeHeaderValue("application/json")

        try
            let url = sprintf "%sapi/session/clients/user/v1/sessions/%s" endpoint sessionIdentifier
            let request = new HttpRequestMessage(new HttpMethod("PATCH"), url)
            request.Content <- content

            // Copy headers manually for PATCH request
            request.Headers.Authorization <- AuthenticationHeaderValue("Bearer", tokens.Access)
            request.Headers.Add("x-http-request-info", requestInfo.Encode())
            request.Headers.Add("x-once-authentication-info", Encode.Auto.toString(0, authInfo))
            request.Headers.Add("x-once-authentication", "000000")

            let! response = client.SendAsync(request) |> Async.AwaitTask

            if response.IsSuccessStatusCode then
                return Ok ()
            else
                let! content = response.Content.ReadAsStringAsync() |> Async.AwaitTask

                match int response.StatusCode with
                | 403 -> return Error ComdirectError.TanRejected
                | 408 -> return Error ComdirectError.TanChallengeExpired
                | code -> return Error (ComdirectError.NetworkError (code, errorCodeOf content |> Option.defaultValue ""))
        with
        | ex -> return Error (transportError ex)
    }

/// Step 5: Get extended permissions (needed for transaction access)
let getExtendedTokensWith (client: HttpClient) (apiKeys: ApiKeys) (tokens: Tokens) : Async<ComdirectResult<Tokens>> =
    async {
        use request =
            tokenRequest [
                "client_id", apiKeys.ClientId
                "client_secret", apiKeys.ClientSecret
                "token", tokens.Access
                "grant_type", "cd_secondary"
            ]

        try
            let! response = client.SendAsync(request) |> Async.AwaitTask
            return! handleResponse (tokensDecoderAt DateTimeOffset.UtcNow) response
        with
        | ex -> return Error (transportError ex)
    }

let getExtendedTokens (tokens: Tokens) (apiKeys: ApiKeys) : Async<ComdirectResult<Tokens>> =
    async {
        use client = createHttpClient()
        return! getExtendedTokensWith client apiKeys tokens
    }

// ============================================
// Transaction Fetching
// ============================================

/// Fetch transactions for an account starting at a specific offset
let private getTransactionsPage (wait: TimeSpan -> Async<unit>) (retries: int) (client: HttpClient) (requestInfo: RequestInfo) (tokens: Tokens) (accountId: string) (offset: int) : Async<ComdirectResult<BankTransaction list>> =
    // Die Konto-Id kommt aus den Einstellungen: kodiert bleibt sie ein Pfadsegment, auch mit `/` oder `?`.
    let url = sprintf "%sapi/banking/v1/accounts/%s/transactions?transactionState=BOOKED&paging-first=%d" endpoint (Uri.EscapeDataString accountId) offset
    getRetryingOnRateLimit wait retries client transactionsDecoder (fun () -> sessionGet requestInfo tokens url)

/// Für eine Anfrage ohne Wiederholung nach 429: es wird nie gewartet.
let private noRateLimitRetry : (TimeSpan -> Async<unit>) * int = (fun _ -> async.Return ()), 0

/// Nur die erste Seite, ohne Blättern: dieselbe Anfrage, mit der auch der Import beginnt. Reicht dem
/// Verbindungstest als Beweis, dass die Verbindung Daten liefert. Ohne Wiederholung nach 429: der Test meldet das
/// Ergebnis sofort.
let getFirstTransactionsPageWith (client: HttpClient) (requestInfo: RequestInfo) (tokens: Tokens) (accountId: string) : Async<ComdirectResult<BankTransaction list>> =
    let wait, retries = noRateLimitRetry
    getTransactionsPage wait retries client requestInfo tokens accountId 0

let getFirstTransactionsPage (requestInfo: RequestInfo) (tokens: Tokens) (accountId: string) : Async<ComdirectResult<BankTransaction list>> =
    async {
        use client = createHttpClient()
        return! getFirstTransactionsPageWith client requestInfo tokens accountId
    }

/// Obergrenze je Abruf. Die Schleife hält das Bank-Gate, ein Abruf ohne Ende sperrte jeden Sync.
let [<Literal>] MaxTransactionPages = 100

/// Fetch all transactions for the last N days, gezählt ab `today`. Eine vollständig im Zeitraum
/// liegende Seite ohne neue Reference, die kürzer ist als die erste Seite, ist das Datenende: Sie
/// fällt weg, das bisher Gesammelte ist das Ergebnis. Ist sie nicht kürzer, ist das ein Fehler, ebenso
/// das Erreichen der Obergrenze: Der Zeitraum wäre sonst still unvollständig. Beide Fehler zählen
/// nicht als Ablehnung, die Bankverbindung bleibt also unberührt. Eine Seite mit 429 wird nach einer Pause über
/// `wait` wiederholt (`getRetryingOnRateLimit`).
let getTransactionsWith (wait: TimeSpan -> Async<unit>) (client: HttpClient) (requestInfo: RequestInfo) (tokens: Tokens) (accountId: string) (days: int) (today: DateTime) : Async<ComdirectResult<BankTransaction list>> =
    let dateCutoff = today.AddDays(float -days)

    let rec fetchWithPaging pageNumber firstPageLength offset (accumulated: BankTransaction list) =
        asyncResult {
            let! transactions = getTransactionsPage wait RateLimitRetries client requestInfo tokens accountId offset

            // Take transactions that are within the date range
            let txInRange = transactions |> List.filter (fun tx -> tx.BookingDate >= dateCutoff)
            let firstPageLength = if pageNumber = 1 then List.length transactions else firstPageLength

            // If we got a full page and all transactions are within range, fetch more
            if not (List.isEmpty transactions) && List.length transactions = List.length txInRange then
                let known = accumulated |> List.map (fun tx -> tx.Reference) |> Set.ofList
                if txInRange |> List.forall (fun tx -> known.Contains tx.Reference) then
                    if List.length transactions < firstPageLength then
                        return accumulated
                    else
                        return! Error (ComdirectError.InvalidResponse repeatedPageText)
                elif pageNumber >= MaxTransactionPages then
                    return! Error (ComdirectError.InvalidResponse tooManyPagesText)
                else
                    return! fetchWithPaging (pageNumber + 1) firstPageLength (offset + List.length transactions) (accumulated @ txInRange)
            else
                // We've reached transactions outside our range, stop
                return accumulated @ txInRange
        }

    fetchWithPaging 1 0 0 []

let getTransactions (requestInfo: RequestInfo) (tokens: Tokens) (accountId: string) (days: int) (today: DateTime) : Async<ComdirectResult<BankTransaction list>> =
    async {
        use client = createHttpClient()
        return! getTransactionsWith Async.Sleep client requestInfo tokens accountId days today
    }

// ============================================
// Salden
// ============================================

/// Die Salden aller Konten des Kunden (REST-Doku 4.1.1, `GET /banking/clients/{clientId}/v2/accounts/balances` mit
/// `clientId` = `user`). Läuft in derselben Sitzung wie der Umsatzabruf, ohne eigene TAN. Nach 429 wie eine Umsatzseite
/// wiederholt.
let getAccountBalancesWith (wait: TimeSpan -> Async<unit>) (client: HttpClient) (requestInfo: RequestInfo) (tokens: Tokens) : Async<ComdirectResult<ComdirectAccountBalance list>> =
    getRetryingOnRateLimit wait RateLimitRetries client accountBalancesDecoder (fun () ->
        sessionGet requestInfo tokens (endpoint + "api/banking/clients/user/v2/accounts/balances"))

let getAccountBalances (requestInfo: RequestInfo) (tokens: Tokens) : Async<ComdirectResult<ComdirectAccountBalance list>> =
    async {
        use client = createHttpClient()
        return! getAccountBalancesWith Async.Sleep client requestInfo tokens
    }

// ============================================
// High-Level Auth Flow
// ============================================

/// Complete OAuth flow up to TAN challenge
let startAuthFlow (credentials: ComdirectSettings) (apiKeys: ApiKeys) : Async<ComdirectResult<AuthSession>> =
    asyncResult {
        // Create request info with timestamp-based request ID
        let requestInfo = {
            RequestId = DateTimeOffset.Now.ToUnixTimeSeconds().ToString().Substring(0, 9)
            SessionId = Guid.NewGuid().ToString()
        }

        // Step 1: Get initial tokens
        let! tokens = initOAuth credentials apiKeys

        // Step 2: Get session identifier
        let! sessionIdentifier = getSessionIdentifier requestInfo tokens

        // Step 3: Request TAN challenge
        let! challenge = requestTanChallenge requestInfo tokens sessionIdentifier

        return {
            RequestInfo = requestInfo
            SessionId = requestInfo.SessionId
            Tokens = tokens
            SessionIdentifier = sessionIdentifier
            Challenge = Some challenge
        }
    }

/// Complete auth flow after TAN confirmation
let completeAuthFlow (session: AuthSession) (apiKeys: ApiKeys) : Async<ComdirectResult<Tokens>> =
    asyncResult {
        match session.Challenge with
        | None -> return! Error (ComdirectError.AuthenticationFailed noChallengeInSessionText)
        | Some challenge ->
            // Step 4: Activate session
            do! activateSession session.RequestInfo session.Tokens session.SessionIdentifier challenge.Id

            // Step 5: Get extended permissions
            return! getExtendedTokens session.Tokens apiKeys
    }
