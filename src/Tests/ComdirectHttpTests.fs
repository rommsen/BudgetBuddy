module Tests.ComdirectHttpTests

// Comdirect-Client gegen einen Fake-`HttpMessageHandler` (banking-import-cx4b7): Refresh-Urteil,
// Formular-Kodierung und Fehlertexte ohne Antwortrumpf. Kein echter Aufruf, alle Werte künstlich.

open System
open System.Net
open System.Net.Http
open Expecto
open Server.ComdirectClient
open Server.Api
open Server.BankPort
open Shared.Domain

type private FakeBank(respond: unit -> HttpResponseMessage) =
    inherit HttpMessageHandler()
    member val Calls = ResizeArray<string * string>()
    member val Queries = ResizeArray<string>()
    override this.SendAsync(request: HttpRequestMessage, _ct: Threading.CancellationToken) =
        task {
            let! body =
                if isNull request.Content then Threading.Tasks.Task.FromResult ""
                else request.Content.ReadAsStringAsync()
            this.Calls.Add((request.RequestUri.AbsolutePath, body))
            this.Queries.Add request.RequestUri.Query
            return respond ()
        }

let private bankAnswering (status: int) (body: string) =
    new FakeBank(fun () ->
        new HttpResponseMessage(enum<HttpStatusCode> status, Content = new StringContent(body)))

let private bankFailingWith (ex: exn) = new FakeBank(fun () -> raise ex)

let private run (work: Async<'T>) = Async.RunSynchronously work

/// Tests warten nie wirklich (banking-import-xmn6m).
let private noWait (_: TimeSpan) : Async<unit> = async.Return ()

let private now = DateTimeOffset(2026, 10, 30, 12, 0, 0, TimeSpan.Zero)
let private keys = { ClientId = "kuenstliche-id"; ClientSecret = "kuenstliches-secret" }
let private oldTokens = { Access = "alt-access"; Refresh = "alt-refresh"; ExpiresAt = None }
let private requestInfo = { RequestId = "123456789"; SessionId = "sitzung-kuenstlich" }

/// Erkennbar künstlicher Text, der in keiner Meldung und keinem Log landen darf.
let private tokenText = "GEHEIMES-TOKEN-KUENSTLICH-4711"
let private bodyWithToken =
    $$"""{"error":"invalid_grant","error_description":"token {{tokenText}}","access_token":"{{tokenText}}"}"""

let private credentials (password: string) : ComdirectSettings =
    { ClientId = keys.ClientId; ClientSecret = keys.ClientSecret
      Username = "kunde"; Password = password; AccountId = None }

let private refreshWith (bank: FakeBank) =
    use client = new HttpClient(bank, disposeHandler = false)
    refreshTokens client keys now oldTokens |> run

let private pagingToday = DateTime(2026, 1, 14)

/// Eine Umsatzseite aus (Buchungsdatum, Reference).
let private pageOf (bookings: (string * string) list) : string =
    let booking (date: string, reference: string) =
        $"""{{"bookingDate":"{date}","amount":{{"value":"-1.00","unit":"EUR"}},"reference":"{reference}","remittanceInfo":"01Text"}}"""
    let values = bookings |> List.map booking |> String.concat ","
    $"""{{"values":[{values}]}}"""

let private withClient (bank: FakeBank) (call: HttpClient -> Async<'T>) =
    use client = new HttpClient(bank, disposeHandler = false)
    call client |> run

/// Eine Bank, die die Seiten der Reihe nach ausliefert.
let private bankWithPages (pages: string list) =
    let remaining = Collections.Generic.Queue pages
    new FakeBank(fun () ->
        new HttpResponseMessage(HttpStatusCode.OK, Content = new StringContent(remaining.Dequeue ())))

let private fetchPaged (bank: FakeBank) =
    withClient bank (fun c -> getTransactionsWith noWait c requestInfo oldTokens "konto" 7 pagingToday)

let private expectReferences (bank: FakeBank) (expected: string list) =
    match fetchPaged bank with
    | Ok transactions -> Expect.equal (transactions |> List.map (fun t -> t.Reference)) expected "Buchungen im Zeitraum"
    | other -> failtestf "Buchungen erwartet: %A" other

let private expectInvalidResponse (bank: FakeBank) =
    match fetchPaged bank with
    | Error (ComdirectError.InvalidResponse _) -> ()
    | other -> failtestf "InvalidResponse erwartet: %A" other

[<Tests>]
let refreshTests =
    testList "Comdirect-Client gegen Fake-Bank: Refresh" [
        testCase "200 liefert neues Access-Token, neues Refresh-Token und die Ablaufzeit" <| fun () ->
            use bank = bankAnswering 200 """{"access_token":"neu-access","refresh_token":"neu-refresh","expires_in":599}"""
            match refreshWith bank with
            | Ok tokens ->
                Expect.equal tokens.Access "neu-access" "Access-Token"
                Expect.equal tokens.Refresh "neu-refresh" "Refresh-Token"
                Expect.equal tokens.ExpiresAt (Some (now.AddSeconds 599.)) "Ablaufzeit aus der Uhr und expires_in"
            | other -> failtestf "Ok erwartet: %A" other
            let path, form = Seq.exactlyOne bank.Calls
            Expect.equal path "/oauth/token" "Token-Endpunkt"
            Expect.stringContains form "grant_type=refresh_token" "Grant"
            Expect.stringContains form "refresh_token=alt-refresh" "das bisherige Refresh-Token geht hinaus"

        for status in [ 400; 401; 404 ] do
            testCase $"Status {status} heißt neu anmelden" <| fun () ->
                use bank = bankAnswering status bodyWithToken
                match refreshWith bank with
                | Error (ReloginRequired reason) ->
                    Expect.stringContains reason (string status) "Status in der Meldung"
                    Expect.stringContains reason "invalid_grant" "error-Code in der Meldung"
                | other -> failtestf "ReloginRequired erwartet: %A" other

        for status in [ 429; 500; 503 ] do
            testCase $"Status {status} heißt später nochmal" <| fun () ->
                use bank = bankAnswering status "<html>Wartung</html>"
                match refreshWith bank with
                | Error (RetryLater reason) -> Expect.stringContains reason (string status) "Status in der Meldung"
                | other -> failtestf "RetryLater erwartet: %A" other

        testCase "Abbruch der Verbindung heißt später nochmal" <| fun () ->
            use bank = bankFailingWith (HttpRequestException "keine Verbindung")
            match refreshWith bank with
            | Error (RetryLater _) -> ()
            | other -> failtestf "RetryLater erwartet: %A" other

        testCase "Zeitüberschreitung heißt später nochmal" <| fun () ->
            use bank = bankFailingWith (Threading.Tasks.TaskCanceledException "Zeit abgelaufen")
            match refreshWith bank with
            | Error (RetryLater _) -> ()
            | other -> failtestf "RetryLater erwartet: %A" other

        for body in [ "kein JSON"; """{"access_token":"nur-access"}"""; """{"access_token":"a","refresh_token":"r"}""" ] do
            testCase $"200 mit nicht verwertbarem Rumpf heißt später nochmal: {body}" <| fun () ->
                use bank = bankAnswering 200 body
                match refreshWith bank with
                | Error (RetryLater _) -> ()
                | other -> failtestf "RetryLater erwartet: %A" other

        testCase "kein Urteil enthält den Antwortrumpf" <| fun () ->
            for status in [ 200; 400; 503 ] do
                use bank = bankAnswering status bodyWithToken
                let text = sprintf "%A" (refreshWith bank |> Result.map ignore)
                Expect.isFalse (text.Contains tokenText) $"kein Token-Text bei Status {status}"
    ]

[<Tests>]
let formTests =
    testList "Comdirect-Client gegen Fake-Bank: Token-Formular" [
        // Bug: das Formular entstand per sprintf, `&` oder `+` im Passwort zerlegte es.
        testCase "Passwort mit & und + wird korrekt kodiert" <| fun () ->
            use bank = bankAnswering 200 """{"access_token":"a","refresh_token":"r"}"""
            withClient bank (fun client -> initOAuthWith client (credentials "ab&grant_type=x+1") keys) |> ignore
            let _, form = Seq.exactlyOne bank.Calls
            Expect.stringContains form "password=ab%26grant_type%3Dx%2B1" "Passwort bleibt ein Wert"
            Expect.stringContains form "&grant_type=password" "Grant bleibt unverändert"

        testCase "Secret mit & und + wird beim Zweitfaktor-Token korrekt kodiert" <| fun () ->
            use bank = bankAnswering 200 """{"access_token":"a","refresh_token":"r"}"""
            let trickyKeys = { keys with ClientSecret = "s&e+c" }
            withClient bank (fun client -> getExtendedTokensWith client trickyKeys oldTokens) |> ignore
            let _, form = Seq.exactlyOne bank.Calls
            Expect.stringContains form "client_secret=s%26e%2Bc" "Secret bleibt ein Wert"

        testCase "alphanumerische Werte bleiben im Formular unverändert" <| fun () ->
            use bank = bankAnswering 200 """{"access_token":"a","refresh_token":"r"}"""
            withClient bank (fun client -> initOAuthWith client (credentials "abc123") keys) |> ignore
            let _, form = Seq.exactlyOne bank.Calls
            Expect.equal
                form
                "client_id=kuenstliche-id&client_secret=kuenstliches-secret&username=kunde&password=abc123&grant_type=password"
                "dieselbe Anfrage wie bisher"
    ]

[<Tests>]
let statusTests =
    testList "Comdirect-Client gegen Fake-Bank: Status beim Lesen" [
        // Bug: getSessionIdentifier meldete 401 und 403 als NetworkError.
        testCase "Sitzungskennung: 401 ist eine gescheiterte Anmeldung" <| fun () ->
            use bank = bankAnswering 401 bodyWithToken
            match withClient bank (fun c -> getSessionIdentifierWith c requestInfo oldTokens) with
            | Error (ComdirectError.AuthenticationFailed _) -> ()
            | other -> failtestf "AuthenticationFailed erwartet: %A" other

        testCase "Sitzungskennung: 403 ist eine abgelaufene Sitzung" <| fun () ->
            use bank = bankAnswering 403 bodyWithToken
            match withClient bank (fun c -> getSessionIdentifierWith c requestInfo oldTokens) with
            | Error ComdirectError.SessionExpired -> ()
            | other -> failtestf "SessionExpired erwartet: %A" other

        // Auf diese Fälle stützt sich `isAuthRejection`: nur sie lösen Refresh und Wiederholung aus.
        testCase "erste Umsatzseite: 401 ist eine gescheiterte Anmeldung" <| fun () ->
            use bank = bankAnswering 401 bodyWithToken
            match withClient bank (fun c -> getFirstTransactionsPageWith c requestInfo oldTokens "konto") with
            | Error (ComdirectError.AuthenticationFailed _) -> ()
            | other -> failtestf "AuthenticationFailed erwartet: %A" other

        testCase "erste Umsatzseite: 403 ist eine abgelaufene Sitzung" <| fun () ->
            use bank = bankAnswering 403 bodyWithToken
            match withClient bank (fun c -> getFirstTransactionsPageWith c requestInfo oldTokens "konto") with
            | Error ComdirectError.SessionExpired -> ()
            | other -> failtestf "SessionExpired erwartet: %A" other
    ]

[<Tests>]
let errorTextTests =
    testList "Comdirect-Client gegen Fake-Bank: Fehlertexte ohne Antwortrumpf" [
        // Sequentiell: `Console.SetOut` gilt prozessweit.
        testSequenced <| testList "Rumpf" [
            for status in [ 200; 400; 401; 403; 500 ] do
                testCase $"Status {status}: weder Fehlerwert noch Meldung noch Konsole enthalten den Rumpf" <| fun () ->
                    let console = new IO.StringWriter()
                    let original = Console.Out
                    // Der Rumpf kommt hier als gültiges JSON ohne Pflichtfelder: so zitiert der
                    // Decoder bei 200 den Wert in seiner Fehlermeldung.
                    use bank = bankAnswering status bodyWithToken
                    Console.SetOut console
                    let results =
                        try
                            [ sprintf "%A" (withClient bank (fun c -> getFirstTransactionsPageWith c requestInfo oldTokens "konto"))
                              sprintf "%A" (withClient bank (fun c -> getSessionIdentifierWith c requestInfo oldTokens))
                              sprintf "%A" (withClient bank (fun c -> initOAuthWith c (credentials "abc") keys)) ]
                        finally
                            Console.SetOut original
                    for result in results do
                        Expect.isFalse (result.Contains tokenText) "kein Token-Text im Fehlerwert"
                    Expect.isFalse (console.ToString().Contains tokenText) "kein Token-Text auf der Konsole"
        ]

        // banking-import-zm271: der Status steht nur im Log, der sichere Code darf im Satz stehen.
        testCase "die Meldung nennt den error-Code, der Status steht nur im Log-Detail" <| fun () ->
            use bank = bankAnswering 500 bodyWithToken
            match withClient bank (fun c -> getSessionIdentifierWith c requestInfo oldTokens) with
            | Error err ->
                let text = comdirectErrorToString err
                Expect.stringContains text "invalid_grant" "error-Code"
                Expect.isFalse (text.Contains "500") "kein Status im Satz"
                Expect.stringContains (bankErrorLogDetail err) "500" "Status im Log"
            | other -> failtestf "Fehler erwartet: %A" other

        testCase "ein error-Wert, der wie ein Token aussieht, wird nicht als Code übernommen" <| fun () ->
            use bank = bankAnswering 500 $$"""{"error":"{{tokenText}}"}"""
            match withClient bank (fun c -> getSessionIdentifierWith c requestInfo oldTokens) with
            | Error err -> Expect.isFalse ((comdirectErrorToString err).Contains tokenText) "kein Token-Text"
            | other -> failtestf "Fehler erwartet: %A" other

        testCase "comdirectErrorToString gibt auch einen fremden Text im NetworkError nicht aus" <| fun () ->
            let text = comdirectErrorToString (ComdirectError.NetworkError (500, bodyWithToken))
            Expect.isFalse (text.Contains tokenText) "kein Token-Text"
            Expect.equal text "Comdirect hat gerade eine Störung. Später noch einmal abrufen." "fester Satz ohne Code"

        // Bewahrt den früheren Fix: Comdirect-Fehler erschienen als rohes JSON in der Oberfläche.
        testCase "TAN noch nicht freigegeben bleibt eine verständliche Meldung" <| fun () ->
            use bank = bankAnswering 422 """{"code":"TAN_UNGUELTIG","messages":[{"message":"Text der Bank"}]}"""
            match withClient bank (fun c -> getSessionIdentifierWith c requestInfo oldTokens) with
            | Error err ->
                Expect.equal
                    (comdirectErrorToString err)
                    "Comdirect meldet die TAN als nicht bestätigt. Erst in der Comdirect-App bestätigen, dann noch einmal abrufen."
                    "feste Meldung zum Code"
            | other -> failtestf "Fehler erwartet: %A" other

        // ADR 0071 Punkt 5 und banking-import-cyg94: feste Werte. Wer Decoder oder `generateImportId`
        // ändert, importiert bereits gebuchte Umsätze doppelt nach YNAB.
        testCase "TransactionId und import_id bleiben für eine feste Reference exakt gleich" <| fun () ->
            let page =
                """{"values":[{"bookingDate":"2026-01-10","amount":{"value":"-48.12","unit":"EUR"},"reference":"3F2A-91C0-XK7Z","remittanceInfo":"01Text"},{"bookingDate":"2025-12-01","amount":{"value":"-1.00","unit":"EUR"},"reference":"zu-alt","remittanceInfo":"01Text"}]}"""
            use bank = bankAnswering 200 page
            match withClient bank (fun c -> getTransactionsWith noWait c requestInfo oldTokens "konto" 7 (DateTime(2026, 1, 14))) with
            | Ok [ transaction ] ->
                Expect.equal transaction.Id (TransactionId "3F2A-91C0-XK7Z") "TransactionId ist die Reference, unverändert"
                Expect.equal transaction.Reference "3F2A-91C0-XK7Z" "Reference unverändert"
                Expect.equal (generateImportId transaction.Id) "BB:3F2A91C0XK7Z" "Präfix BB, Bindestriche entfernt"
            | other -> failtestf "eine Buchung erwartet: %A" other

        testCase "der Abruf zählt die Tage ab dem übergebenen Datum" <| fun () ->
            let booking (date: string) (reference: string) =
                $"""{{"bookingDate":"{date}","amount":{{"value":"-1.00","unit":"EUR"}},"reference":"{reference}","remittanceInfo":"01Text"}}"""
            let page = $"""{{"values":[{booking "2026-01-10" "innen"},{booking "2026-01-07" "grenze"},{booking "2026-01-06" "aussen"}]}}"""
            use bank = bankAnswering 200 page
            let today = DateTime(2026, 1, 14)
            match withClient bank (fun c -> getTransactionsWith noWait c requestInfo oldTokens "konto" 7 today) with
            | Ok transactions ->
                Expect.equal (transactions |> List.map (fun t -> t.Reference)) [ "innen"; "grenze" ] "nur Buchungen im Zeitraum"
                Expect.equal bank.Calls.Count 1 "eine Seite, ältere Buchungen beenden das Blättern"
            | other -> failtestf "Buchungen erwartet: %A" other

        // ADR 0071, Nachtrag 2026-11-01: die Seite liegt ganz im Zeitraum, der Import würde weiterblättern.
        testCase "erste Umsatzseite: genau eine Anfrage, dieselbe wie zu Beginn des Imports" <| fun () ->
            use bank = bankWithPages [ pageOf [ "2026-01-10", "neu-1"; "2026-01-09", "neu-2" ] ]
            match withClient bank (fun c -> getFirstTransactionsPageWith c requestInfo oldTokens "konto") with
            | Ok transactions -> Expect.equal transactions.Length 2 "die Seite kommt an"
            | other -> failtestf "Buchungen erwartet: %A" other
            Expect.equal bank.Calls.Count 1 "kein Blättern"
            Expect.equal (fst bank.Calls[0]) "/api/banking/v1/accounts/konto/transactions" "Umsatzpfad"
            Expect.equal bank.Queries[0] "?transactionState=BOOKED&paging-first=0" "Offset 0, ohne paging-count"

        // Bug: liefert die Bank immer dieselbe Seite im Zeitraum, blätterte die Schleife ohne Ende und
        // hielt das Bank-Gate, bis das Token ablief und ein falscher Verlust samt Challenge entstand.
        testCase "Kaputt: die Bank liefert immer dieselbe Seite: der Abruf endet mit einem Fehler ohne Ablehnung" <| fun () ->
            use bank = bankAnswering 200 (pageOf [ "2026-01-10", "gleich-1"; "2026-01-09", "gleich-2" ])
            match withClient bank (fun c -> getTransactionsWith noWait c requestInfo oldTokens "konto" 7 pagingToday) with
            | Error (ComdirectError.InvalidResponse _) -> ()
            | other -> failtestf "InvalidResponse erwartet: %A" other
            Expect.equal bank.Calls.Count 2 "die zweite gleiche Seite beendet den Abruf"

        testCase "Kaputt: die Bank liefert ohne Ende neue Seiten: der Abruf endet an der Obergrenze" <| fun () ->
            let served = ref 0
            use bank =
                new FakeBank(fun () ->
                    served.Value <- served.Value + 1
                    let body = pageOf [ "2026-01-10", $"neu-{served.Value}" ]
                    new HttpResponseMessage(HttpStatusCode.OK, Content = new StringContent(body)))
            match withClient bank (fun c -> getTransactionsWith noWait c requestInfo oldTokens "konto" 7 pagingToday) with
            | Error (ComdirectError.InvalidResponse _) -> ()
            | other -> failtestf "InvalidResponse erwartet: %A" other
            Expect.equal bank.Calls.Count MaxTransactionPages "Obergrenze"

        testCase "Intakt: mehrere echte Seiten kommen vollständig an" <| fun () ->
            let pages =
                Collections.Generic.Queue [
                    pageOf [ "2026-01-13", "a"; "2026-01-12", "b" ]
                    pageOf [ "2026-01-11", "c"; "2026-01-10", "d" ]
                    pageOf [ "2026-01-09", "e"; "2025-12-01", "zu-alt" ] ]
            use bank =
                new FakeBank(fun () ->
                    new HttpResponseMessage(HttpStatusCode.OK, Content = new StringContent(pages.Dequeue ())))
            match withClient bank (fun c -> getTransactionsWith noWait c requestInfo oldTokens "konto" 7 pagingToday) with
            | Ok transactions ->
                Expect.equal (transactions |> List.map (fun t -> t.Reference)) [ "a"; "b"; "c"; "d"; "e" ] "alle Buchungen im Zeitraum"
            | other -> failtestf "Buchungen erwartet: %A" other

        // Datenende: Das träfe jedes Konto, dessen Daten im Zeitraum enden, bei jedem Sync.
        testCase "Intakt: eine leere Folgeseite beendet den Abruf mit allen Buchungen" <| fun () ->
            use bank = bankWithPages [ pageOf [ "2026-01-13", "a"; "2026-01-12", "b" ]; """{"values":[]}""" ]
            expectReferences bank [ "a"; "b" ]
            Expect.equal bank.Calls.Count 2 "die leere Seite ist die letzte"

        testCase "Intakt: ein Konto ohne Buchungen liefert ein leeres Ergebnis" <| fun () ->
            use bank = bankWithPages [ """{"values":[]}""" ]
            expectReferences bank []
            Expect.equal bank.Calls.Count 1 "eine leere erste Seite beendet das Blättern"

        // Fehlalarm: Eine neue Buchung verschiebt zwischen zwei Abrufen die letzte Buchung auf die
        // nächste Seite, die Bank liefert dort nur noch Bekanntes.
        testCase "Intakt: eine kürzere Seite ohne neue Reference ist das Datenende, ohne Dopplung" <| fun () ->
            use bank = bankWithPages [ pageOf [ "2026-01-13", "a"; "2026-01-12", "b" ]; pageOf [ "2026-01-12", "b" ] ]
            expectReferences bank [ "a"; "b" ]
            Expect.equal bank.Calls.Count 2 "die kürzere Seite ist die letzte"

        testCase "Intakt: das Datenende misst die Länge an der ersten Seite, nicht an der vorigen" <| fun () ->
            let shortPage = pageOf [ "2026-01-11", "d"; "2026-01-10", "e" ]
            use bank =
                bankWithPages [
                    pageOf [ "2026-01-13", "a"; "2026-01-12", "b"; "2026-01-12", "c" ]
                    shortPage
                    shortPage ]
            expectReferences bank [ "a"; "b"; "c"; "d"; "e" ]

        testCase "Intakt: eine kürzere Seite mit neuer Reference ist kein Datenende, die Buchung kommt an" <| fun () ->
            use bank =
                bankWithPages [
                    pageOf [ "2026-01-13", "a"; "2026-01-12", "b"; "2026-01-12", "c" ]
                    pageOf [ "2026-01-12", "c"; "2026-01-11", "d" ]
                    """{"values":[]}""" ]
            match fetchPaged bank with
            | Ok transactions ->
                Expect.contains (transactions |> List.map (fun t -> t.Reference)) "d" "die neue Buchung fehlt nicht"
            | other -> failtestf "Buchungen erwartet: %A" other
            Expect.equal bank.Calls.Count 3 "es wird weitergeblättert"

        testCase "Intakt: eine doppelte Reference innerhalb einer Seite bleibt am Datenende erhalten" <| fun () ->
            use bank =
                bankWithPages [
                    pageOf [ "2026-01-13", "a"; "2026-01-13", "a"; "2026-01-12", "b" ]
                    pageOf [ "2026-01-12", "b" ] ]
            expectReferences bank [ "a"; "a"; "b" ]

        testCase "Kaputt: eine gleich lange Seite ohne neue Reference bleibt ein Fehler" <| fun () ->
            use bank =
                bankWithPages [
                    pageOf [ "2026-01-13", "a"; "2026-01-12", "b" ]
                    pageOf [ "2026-01-12", "b"; "2026-01-13", "a" ] ]
            expectInvalidResponse bank

        testCase "Kaputt: eine längere Seite ohne neue Reference bleibt ein Fehler" <| fun () ->
            use bank =
                bankWithPages [
                    pageOf [ "2026-01-13", "a"; "2026-01-12", "b" ]
                    pageOf [ "2026-01-13", "a"; "2026-01-12", "b"; "2026-01-12", "b" ] ]
            expectInvalidResponse bank
    ]

// ============================================
// Saldo (banking-import-xg30v, ADR 0114)
// ============================================

/// Eine Saldo-Antwort in der Form der REST-Doku (4.1.1 und 4.2.2): `paging` und `values` mit `AccountBalance`,
/// Beträge als Text. Alle Werte künstlich. Das Importkonto steht in der Mitte, sein Verfügungsrahmen
/// (`availableCashAmount`) und `balanceEUR` weichen vom Saldo ab; der dritte Eintrag hat keinen Saldo, der vierte eine
/// andere Währung, der fünfte keine Konto-Id.
let private balancesFixture =
    """{
  "paging": { "index": 0, "matches": 3 },
  "values": [
    { "account": { "accountId": "KONTO-TAGESGELD", "currency": "EUR", "accountType": { "key": "DAS", "text": "Tagesgeld" } },
      "accountId": "KONTO-TAGESGELD",
      "balance": { "value": "5000.00", "unit": "EUR" },
      "balanceEUR": { "value": "5000.00", "unit": "EUR" },
      "availableCashAmount": { "value": "5000.00", "unit": "EUR" },
      "availableCashAmountEUR": { "value": "5000.00", "unit": "EUR" } },
    { "account": { "accountId": "KONTO-GIRO", "currency": "EUR", "accountType": { "key": "CA", "text": "Girokonto" } },
      "accountId": "KONTO-GIRO",
      "balance": { "value": "-123.45", "unit": "EUR" },
      "balanceEUR": { "value": "-999.99", "unit": "EUR" },
      "availableCashAmount": { "value": "876.55", "unit": "EUR" },
      "availableCashAmountEUR": { "value": "876.55", "unit": "EUR" } },
    { "accountId": "KONTO-OHNE-SALDO" },
    { "accountId": "KONTO-USD", "balance": { "value": "10.00", "unit": "USD" } },
    { "balance": { "value": "1.00", "unit": "EUR" } }
  ]
}"""

[<Tests>]
let balanceTests =
    testList "Comdirect-Client gegen Fake-Bank: Saldo" [

        testCase "der Decoder liest den gebuchten Saldo des Importkontos aus mehreren Konten" <| fun () ->
            match Thoth.Json.Net.Decode.fromString accountBalancesDecoder balancesFixture with
            | Ok balances ->
                Expect.equal (balanceOfAccount "KONTO-GIRO" balances) (BalanceFound { Amount = -123.45m; Currency = "EUR" }) "balance, nicht availableCashAmount und nicht balanceEUR"
                Expect.equal (balanceOfAccount "KONTO-TAGESGELD" balances) (BalanceFound { Amount = 5000.00m; Currency = "EUR" }) "das andere Konto"
                Expect.equal (balanceOfAccount "KONTO-USD" balances) (BalanceFound { Amount = 10.00m; Currency = "USD" }) "die Währung aus unit"
                Expect.equal (balanceOfAccount "KONTO-UNBEKANNT" balances) AccountNotInAnswer "ein unbekanntes Konto steht nicht in der Antwort"
                // Review banking-import-xg30v: ein unlesbarer Eintrag des Importkontos hieß im Log „nicht in der Antwort“.
                Expect.equal (balanceOfAccount "KONTO-OHNE-SALDO" balances) BalanceUnreadable "ein Eintrag ohne Saldo ist unlesbar, nicht fehlend"
                Expect.equal (List.length balances) 4 "der Eintrag ohne Konto-Id fällt weg"
            | Error _ -> failtest "die Antwort ist lesbar"

        testCase "ohne accountId auf oberster Ebene gilt account.accountId" <| fun () ->
            let json = """{"values":[{"account":{"accountId":"KONTO-GIRO"},"balance":{"value":"1.50","unit":"EUR"}}]}"""
            match Thoth.Json.Net.Decode.fromString accountBalancesDecoder json with
            | Ok balances -> Expect.equal (balanceOfAccount "KONTO-GIRO" balances) (BalanceFound { Amount = 1.50m; Currency = "EUR" }) "Saldo"
            | Error _ -> failtest "die Antwort ist lesbar"

        testCase "der Saldoabruf fragt die Salden aller Konten unter dem Pfad der REST-Doku" <| fun () ->
            use bank = bankAnswering 200 balancesFixture
            let result = withClient bank (fun client -> getAccountBalancesWith noWait client requestInfo oldTokens)
            Expect.equal (bank.Calls |> Seq.map fst |> List.ofSeq) [ "/api/banking/clients/user/v2/accounts/balances" ] "ein GET auf den Pfad"
            match result with
            | Ok balances -> Expect.equal (balanceOfAccount "KONTO-GIRO" balances) (BalanceFound { Amount = -123.45m; Currency = "EUR" }) "Saldo"
            | Error error -> failtestf "Salden erwartet: %A" error

        testCase "der Saldoabruf meldet einen Fehlerstatus ohne Antwortrumpf" <| fun () ->
            use bank = bankAnswering 401 bodyWithToken
            match withClient bank (fun client -> getAccountBalancesWith noWait client requestInfo oldTokens) with
            | Error error ->
                Expect.isFalse ((sprintf "%A" error).Contains tokenText) "kein Token im Fehler"
                Expect.isFalse ((bankErrorLogDetail error).Contains tokenText) "kein Token im Log-Detail"
            | Ok _ -> failtest "Fehler erwartet"
    ]

// banking-import-w70sb: ein Umsatz ohne `amount.unit` galt still als EUR (query-safety.md: kein stiller Default), und die
// Konto-Id ging ungeprüft in den URL-Pfad.
[<Tests>]
let currencyAndAccountPathTests =
    testList "Comdirect-Client: Währung und Konto-Id im Pfad" [

        testCase "ein Umsatz ohne Währung gilt als EUR und meldet eine Logzeile ohne Inhalt der Buchung" <| fun () ->
            let json = """{"values":[{"bookingDate":"2026-01-10","amount":{"value":"-12.34"},"reference":"REF-OHNE-UNIT","remittanceInfo":"01Laden Nord"}]}"""
            let lines = ResizeArray<string>()
            match Thoth.Json.Net.Decode.fromString (transactionsDecoderWith lines.Add) json with
            | Ok [ transaction ] ->
                Expect.equal transaction.Amount { Amount = -12.34m; Currency = "EUR" } "als EUR gelesen"
                Expect.equal (List.ofSeq lines) [ "Umsatz ohne Währung, als EUR gelesen" ] "eine Logzeile"
                for content in [ "REF-OHNE-UNIT"; "Laden"; "12.34"; "2026" ] do
                    Expect.isFalse (lines |> Seq.exists (fun l -> l.Contains content)) $"'{content}' steht nicht im Log"
            | other -> failtestf "ein Umsatz erwartet: %A" other

        testCase "ein Umsatz mit Währung meldet nichts" <| fun () ->
            let lines = ResizeArray<string>()
            match Thoth.Json.Net.Decode.fromString (transactionsDecoderWith lines.Add) (pageOf [ "2026-01-10", "REF-MIT-UNIT" ]) with
            | Ok [ transaction ] ->
                Expect.equal transaction.Amount.Currency "EUR" "aus unit"
                Expect.isEmpty lines "keine Logzeile"
            | other -> failtestf "ein Umsatz erwartet: %A" other

        testCase "eine Konto-Id mit / und ? landet kodiert im Pfad der Umsatzanfrage" <| fun () ->
            use bank = bankAnswering 200 """{"values":[]}"""
            withClient bank (fun c -> getFirstTransactionsPageWith c requestInfo oldTokens "kon/to?x=1") |> ignore
            Expect.equal
                (bank.Calls |> Seq.map fst |> List.ofSeq)
                [ "/api/banking/v1/accounts/kon%2Fto%3Fx%3D1/transactions" ]
                "die Konto-Id als ein Pfadsegment"
            Expect.equal (List.ofSeq bank.Queries) [ "?transactionState=BOOKED&paging-first=0" ] "die Abfrage unverändert"
    ]

/// Antwort 429 (zu viele Anfragen), wahlweise mit `Retry-After`.
let private tooManyRequests (retryAfter: Headers.RetryConditionHeaderValue option) () =
    let response = new HttpResponseMessage(enum<HttpStatusCode> 429, Content = new StringContent(""))
    retryAfter |> Option.iter (fun value -> response.Headers.RetryAfter <- value)
    response

let private answer (status: int) (body: string) () =
    new HttpResponseMessage(enum<HttpStatusCode> status, Content = new StringContent(body))

/// Eine Bank, die die Antworten der Reihe nach gibt.
let private bankAnsweringInTurn (responses: (unit -> HttpResponseMessage) list) =
    let remaining = Collections.Generic.Queue responses
    new FakeBank(fun () -> remaining.Dequeue () ())

/// Merkt sich jede Pause, statt zu warten.
let private recordingWait () =
    let pauses = ResizeArray<TimeSpan>()
    pauses, (fun (pause: TimeSpan) -> async { pauses.Add pause })

let private retryAfterSeconds (seconds: float) =
    Some (Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds seconds))

let private onePage = pageOf [ "2026-01-13", "a"; "2025-12-01", "zu-alt" ]

let private fetchWith (wait: TimeSpan -> Async<unit>) (bank: FakeBank) =
    withClient bank (fun c -> getTransactionsWith wait c requestInfo oldTokens "konto" 7 pagingToday)

let private balancesWith (wait: TimeSpan -> Async<unit>) (bank: FakeBank) =
    withClient bank (fun c -> getAccountBalancesWith wait c requestInfo oldTokens)

/// Der Fehlerwert ohne Wiederholung: 500 als NetworkError, 401 als AuthenticationFailed.
let private expectedError (status: int) (result: ComdirectResult<'T>) =
    match status, result with
    | 500, Error (ComdirectError.NetworkError (500, _)) -> ()
    | 401, Error (ComdirectError.AuthenticationFailed _) -> ()
    | _ -> failtestf "Fehler zu Status %d erwartet: %A" status result

[<Tests>]
let rateLimitTests =
    testList "Comdirect-Client gegen Fake-Bank: Ratenlimit (429)" [

        // Bug banking-import-xmn6m: Comdirect lehnte eine Umsatzseite mit 429 ab, der Abruf scheiterte mit
        // „Network error (HTTP 429)“ und die Umsätze dieses Laufs fehlten. Ein zweiter Versuch kurz danach klappt.
        testCase "Regression: eine Umsatzseite mit 429 wird nach einer Pause wiederholt, alle Umsätze kommen an" <| fun () ->
            use bank = bankAnsweringInTurn [ tooManyRequests None; answer 200 onePage ]
            let pauses, wait = recordingWait ()
            match fetchWith wait bank with
            | Ok transactions -> Expect.equal (transactions |> List.map (fun t -> t.Reference)) [ "a" ] "Umsätze im Zeitraum"
            | other -> failtestf "Buchungen erwartet: %A" other
            Expect.equal bank.Calls.Count 2 "die Seite wurde zweimal gefragt"
            Expect.equal (List.ofSeq bank.Queries) [ "?transactionState=BOOKED&paging-first=0"; "?transactionState=BOOKED&paging-first=0" ] "dieselbe Seite"
            Expect.equal (List.ofSeq pauses) [ TimeSpan.FromSeconds 1.0 ] "eine Pause"

        testCase "eine Folgeseite mit 429 wird wiederholt, das Blättern geht weiter" <| fun () ->
            use bank =
                bankAnsweringInTurn [
                    answer 200 (pageOf [ "2026-01-13", "a"; "2026-01-12", "b" ])
                    tooManyRequests None
                    answer 200 (pageOf [ "2026-01-11", "c"; "2025-12-01", "zu-alt" ]) ]
            let _, wait = recordingWait ()
            match fetchWith wait bank with
            | Ok transactions -> Expect.equal (transactions |> List.map (fun t -> t.Reference)) [ "a"; "b"; "c" ] "alle Umsätze"
            | other -> failtestf "Buchungen erwartet: %A" other
            Expect.equal (List.ofSeq bank.Queries |> List.skip 1) [ "?transactionState=BOOKED&paging-first=2"; "?transactionState=BOOKED&paging-first=2" ] "die zweite Seite zweimal"

        testCase "der Saldo mit 429 wird nach einer Pause wiederholt und kommt an" <| fun () ->
            use bank = bankAnsweringInTurn [ tooManyRequests None; answer 200 balancesFixture ]
            let pauses, wait = recordingWait ()
            match balancesWith wait bank with
            | Ok balances -> Expect.equal (balanceOfAccount "KONTO-GIRO" balances) (BalanceFound { Amount = -123.45m; Currency = "EUR" }) "Saldo"
            | Error error -> failtestf "Salden erwartet: %A" error
            Expect.equal bank.Calls.Count 2 "der Saldo wurde zweimal gefragt"
            Expect.equal pauses.Count 1 "eine Pause"

        testCase "dreimal 429 bei den Umsätzen: nach zwei Wiederholungen bleibt der Fehler, genau drei Anfragen" <| fun () ->
            use bank = bankAnswering 429 ""
            let pauses, wait = recordingWait ()
            match fetchWith wait bank with
            | Error (ComdirectError.NetworkError (429, _)) -> ()
            | other -> failtestf "NetworkError 429 erwartet: %A" other
            Expect.equal bank.Calls.Count 3 "eine Anfrage und zwei Wiederholungen"
            Expect.equal pauses.Count 2 "zwei Pausen"

        testCase "dreimal 429 beim Saldo: nach zwei Wiederholungen bleibt der Fehler, genau drei Anfragen" <| fun () ->
            use bank = bankAnswering 429 ""
            let pauses, wait = recordingWait ()
            match balancesWith wait bank with
            | Error (ComdirectError.NetworkError (429, _)) -> ()
            | other -> failtestf "NetworkError 429 erwartet: %A" other
            Expect.equal bank.Calls.Count 3 "eine Anfrage und zwei Wiederholungen"
            Expect.equal pauses.Count 2 "zwei Pausen"

        for name, retryAfter, expected in
            [ "Retry-After 2 s: die Pause ist 2 s", retryAfterSeconds 2.0, TimeSpan.FromSeconds 2.0
              "Retry-After 5 s: die Pause ist 5 s", retryAfterSeconds 5.0, TimeSpan.FromSeconds 5.0
              "ohne Retry-After: die Pause ist 1 s", None, TimeSpan.FromSeconds 1.0
              "Retry-After über 5 s: die Pause ist 1 s", retryAfterSeconds 6.0, TimeSpan.FromSeconds 1.0
              "Retry-After als Datum: die Pause ist 1 s", Some (Headers.RetryConditionHeaderValue(DateTimeOffset(2026, 1, 14, 12, 0, 0, TimeSpan.Zero))), TimeSpan.FromSeconds 1.0
              // Review banking-import-xmn6m: mit 0 s gingen beide Wiederholungen sofort hinterher und liefen wieder ins Limit.
              "Retry-After 0 s: die Pause ist 1 s", retryAfterSeconds 0.0, TimeSpan.FromSeconds 1.0 ] do
            testCase name <| fun () ->
                use bank = bankAnsweringInTurn [ tooManyRequests retryAfter; answer 200 onePage ]
                let pauses, wait = recordingWait ()
                fetchWith wait bank |> ignore
                Expect.equal (List.ofSeq pauses) [ expected ] "Pause aus dem eingespeisten Warten"

        for status in [ 500; 401 ] do
            testCase $"Status {status} bei den Umsätzen wird nicht wiederholt" <| fun () ->
                use bank = bankAnsweringInTurn [ answer status ""; answer 200 onePage ]
                let pauses, wait = recordingWait ()
                fetchWith wait bank |> expectedError status
                Expect.equal bank.Calls.Count 1 "eine Anfrage"
                Expect.isEmpty pauses "keine Pause"

            testCase $"Status {status} beim Saldo wird nicht wiederholt" <| fun () ->
                use bank = bankAnsweringInTurn [ answer status ""; answer 200 balancesFixture ]
                let pauses, wait = recordingWait ()
                balancesWith wait bank |> expectedError status
                Expect.equal bank.Calls.Count 1 "eine Anfrage"
                Expect.isEmpty pauses "keine Pause"

        testCase "der Verbindungstest wiederholt nach 429 nicht und meldet das Ratenlimit sofort" <| fun () ->
            use bank = bankAnsweringInTurn [ tooManyRequests None; answer 200 onePage ]
            match withClient bank (fun c -> getFirstTransactionsPageWith c requestInfo oldTokens "konto") with
            | Error (ComdirectError.NetworkError (429, _)) -> ()
            | other -> failtestf "NetworkError 429 erwartet: %A" other
            Expect.equal bank.Calls.Count 1 "eine Anfrage"

        testCase "comdirectErrorToString nennt bei 429 das Ratenlimit auf Deutsch" <| fun () ->
            let sentence = "Comdirect hat zu viele Anfragen in kurzer Zeit abgelehnt. In einer Minute noch einmal abrufen."
            Expect.equal (comdirectErrorToString (ComdirectError.NetworkError (429, ""))) sentence "ohne Code"
            Expect.equal (comdirectErrorToString (ComdirectError.NetworkError (429, "rate_limit"))) sentence "mit Code"

        // banking-import-zm271: Comdirect-Fehler gingen als englische Sätze an Sitzung, Sheet und Einstellungen.
        testCase "jeder Comdirect-Fehler und jeder bekannte Code ergibt einen festen deutschen Satz" <| fun () ->
            let english = [ "error"; "failed"; "please"; "network"; "invalid"; "session"; "authentication"; "http"; "missing"; "supported" ]
            let cases =
                [ "Anmeldung abgelehnt mit Status", ComdirectError.AuthenticationFailed "HTTP 401: invalid_grant"
                  "Anmeldung abgelehnt ohne Code", ComdirectError.AuthenticationFailed "HTTP 401"
                  "nur Push-TAN", ComdirectError.AuthenticationFailed pushTanOnlyText
                  "keine Challenge in der Sitzung", ComdirectError.AuthenticationFailed noChallengeInSessionText
                  "keine Challenge erhalten", ComdirectError.AuthenticationFailed Server.ComdirectAuthSession.noChallengeReceivedText
                  "keine offene Anmeldung", ComdirectError.AuthenticationFailed Server.ComdirectAuthSession.noActiveSessionText
                  "TAN abgelaufen", ComdirectError.TanChallengeExpired
                  "TAN abgelehnt", ComdirectError.TanRejected
                  "Sitzung abgelaufen", ComdirectError.SessionExpired
                  "Zugangsdaten", ComdirectError.InvalidCredentials
                  "keine Antwort", ComdirectError.NetworkError (0, "HttpRequestException")
                  "Ratenlimit", ComdirectError.NetworkError (429, "")
                  "TAN_UNGUELTIG", ComdirectError.NetworkError (422, "TAN_UNGUELTIG")
                  "SESSION_EXPIRED", ComdirectError.NetworkError (400, "SESSION_EXPIRED")
                  "UNAUTHORIZED", ComdirectError.NetworkError (400, "UNAUTHORIZED")
                  "Störung ohne Code", ComdirectError.NetworkError (500, "")
                  "Störung mit Code", ComdirectError.NetworkError (503, "busy")
                  "abgelehnt ohne Code", ComdirectError.NetworkError (400, "")
                  "Code wie ein Token", ComdirectError.NetworkError (400, bodyWithToken)
                  "Antwort nicht lesbar", ComdirectError.InvalidResponse "HTTP 200: Antwort nicht lesbar"
                  "Kopfzeile fehlt", ComdirectError.InvalidResponse missingChallengeHeaderText
                  "dieselbe Seite", ComdirectError.InvalidResponse repeatedPageText
                  "zu viele Seiten", ComdirectError.InvalidResponse tooManyPagesText ]
            for name, error in cases do
                let text = comdirectErrorToString error
                let lower = text.ToLowerInvariant()
                for word in english do
                    Expect.isFalse (lower.Contains word) $"{name}: kein „{word}“ in „{text}“"
                Expect.isFalse (text.Contains tokenText) $"{name}: kein Antwortrumpf"
                Expect.isTrue (text.EndsWith ".") $"{name}: ein ganzer Satz: „{text}“"
            Expect.equal
                (comdirectErrorToString (ComdirectError.NetworkError (503, "busy")))
                "Comdirect hat gerade eine Störung (Code busy). Später noch einmal abrufen."
                "ein sicherer Code darf im Satz stehen"
            Expect.equal
                (comdirectErrorToString (ComdirectError.AuthenticationFailed pushTanOnlyText))
                pushTanOnlyText
                "ein eigener Satz geht unverändert durch"
            Expect.equal
                (comdirectErrorToString (ComdirectError.AuthenticationFailed "HTTP 401: invalid_grant"))
                "Comdirect hat die Anmeldung abgelehnt. Benutzer, PIN, Client-ID und Secret in den Einstellungen prüfen."
                "ein fremder Text wird zum festen Satz"
    ]
