module FintsSidecarContractTests

// Vertrag des FinTS-Dienstes (ADR 0102 Punkt 2, banking-import-jjwms): BBs Decoder an genau den Dateien, gegen die
// der Dienst in seinen eigenen Tests seine Antworten vergleicht (`fints-sidecar/contract/`). Ändert sich dort eine
// Datei oder kommt eine dazu, wird diese Liste rot, bevor BB eine Antwort falsch liest.

open System
open System.IO
open System.Net
open System.Net.Http
open Expecto
open Thoth.Json.Net
open Shared.Domain
open Server.Ing.FintsSidecarClient
open Server.Ing.Mt535

let private repoRoot =
    Directory.GetParent(Directory.GetParent(__SOURCE_DIRECTORY__).FullName).FullName

let private contractDir = Path.Combine(repoRoot, "fints-sidecar", "contract")

let private contract (name: string) = File.ReadAllText(Path.Combine(contractDir, name))

/// Je Vertragsdatei: Status laut `fints-sidecar/README.md` und das erwartete Urteil.
let private judgedByAccounts : (string * int * Result<IngListedAccount list, SidecarError>) list =
    [ "accounts-ok.json", 200,
      Ok [ { Account = { Iban = "DE02120300000000202051"; ProductName = "Girokonto"; StatementsAllowed = true }
             Kind = BankAccount (Some "0000202051") }
           { Account = { Iban = "DE02100100109307118603"; ProductName = "Extra-Konto"; StatementsAllowed = true }
             Kind = BankAccount (Some "9307118603") } ]
      "login-rejected-9942.json", 200, Error (LoginRejectedAtDialog [ "9800"; "9942" ])
      "error-400.json", 400, Error (IngRequestInvalid [ "pin-too-short" ])
      "error-404.json", 404, Error (IngResponseInvalid (404, Some "not-found"))
      "error-500.json", 500, Error (IngResponseInvalid (500, Some "internal"))
      "error-502.json", 502, Error IngUnreachable
      "error-502-timeout.json", 502, Error IngTimeout
      "error-502-dialog.json", 502, Error (IngDialogFailed [ "0010"; "3060" ])
      "error-503.json", 503, Error IngProductIdMissing ]

/// Depotbestand (`/v1/holdings`, banking-import-vypb5): Status laut `fints-sidecar/README.md` und das erwartete
/// Urteil. `holdings-ok.json` liest der MT535-Leser (banking-import-g8j9q) im eigenen Test unten.
let private judgedByHoldings : (string * int * Result<byte[] list, SidecarError>) list =
    [ "holdings-depot-unbekannt.json", 200, Error IngDepotNotFound
      "holdings-abgelehnt.json", 200, Error (IngOrderRejected [ "9210" ])
      "holdings-login-rejected.json", 200, Error (LoginRejectedAtDialog [ "9800"; "9942" ])
      "holdings-timeout.json", 502, Error IngTimeout ]

/// Antworten der Consorsbank (banking-import-x8aj9, ADR 0126). BB fragt Consors erst mit banking-import-khyrs an. Bis
/// dahin darf keiner der beiden Leser eine solche Antwort für eine leere Kontenliste oder ein unbekanntes Depot halten.
let private consorsAnswers =
    [ "consors-accounts-ok.json"; "consors-tan-noetig.json"; "consors-tan-abgelehnt.json" ]

let private camtOf (name: string) =
    match judgeStatements 200 (contract name) with
    | Ok { Documents = [ document ] } -> Text.Encoding.UTF8.GetString document
    | other -> failwithf "%s: ein Dokument erwartet, war %A" name other

let private balanceOf (body: string) =
    match judgeStatements 200 body with
    | Ok statements -> statements.Balance
    | other -> failwithf "Dokumente erwartet, war %A" other

/// `statements-mit-saldo.json` mit diesem Wert für `balance` statt des Saldos der Datei.
let private withBalance (balanceJson: string) =
    let body = contract "statements-mit-saldo.json"
    let start = body.IndexOf "\"balance\""
    let finish = body.IndexOf('}', start)
    body.Substring(0, start) + "\"balance\": " + balanceJson + body.Substring(finish + 1)

let private handledFiles =
    Set.ofList [
        yield! judgedByAccounts |> List.map (fun (name, _, _) -> name)
        "statements-ok.json"; "statements-3010-mit-daten.json"; "statements-mit-saldo.json"; "login-rejected-9xxx.json"
        "health-ok.json"; "health-503.json"
        yield! judgedByHoldings |> List.map (fun (name, _, _) -> name)
        "holdings-ok.json"
        yield! consorsAnswers ]

/// Ein Handler, der jede Anfrage mit `status` und `body` beantwortet und sie festhält.
type private FakeSidecar(status: HttpStatusCode, body: string) =
    inherit HttpMessageHandler()
    member val Requests = ResizeArray<string * string>()
    override this.SendAsync(request, _) =
        let content = request.Content.ReadAsStringAsync().Result
        this.Requests.Add((request.RequestUri.AbsolutePath, content))
        Threading.Tasks.Task.FromResult(new HttpResponseMessage(status, Content = new StringContent(body)))

/// Ein Handler, der wie ein nicht erreichbarer oder hängender Dienst wirft.
type private ThrowingSidecar(error: exn) =
    inherit HttpMessageHandler()
    override _.SendAsync(_, _) = raise error

let private endpointOn (handler: HttpMessageHandler) =
    { Http = new HttpClient(handler); BaseUrl = Uri "http://sidecar.test/" }

[<Tests>]
let contractTests =
    testList "FinTS-Dienst: BB liest jede Vertragsdatei richtig" [

        test "Jede Datei im Vertragsordner hat hier ein Urteil" {
            let files = Directory.GetFiles(contractDir, "*.json") |> Array.map Path.GetFileName |> Set.ofArray
            Expect.equal files handledFiles "jede Vertragsdatei, keine erfundene"
        }

        for name, status, expected in judgedByAccounts do
            test $"Kontenliste: {name} mit HTTP {status} wird richtig eingeordnet" {
                Expect.equal (judgeAccounts status (contract name)) expected name
            }

        for name, status, expected in judgedByHoldings do
            test $"Depotbestand: {name} mit HTTP {status} wird richtig eingeordnet" {
                Expect.equal (judgeHoldings status (contract name)) expected name
            }

        for name in consorsAnswers do
            test $"Consors: {name} gilt den Lesern der ING als unlesbar, nie als Erfolg" {
                let unreadable = IngResponseInvalid (200, None)
                Expect.equal (judgeAccounts 200 (contract name)) (Error unreadable) "Kontenliste"
                Expect.equal (judgeHoldings 200 (contract name)) (Error unreadable) "Depotbestand"
            }

        test "Consors: TAN nötig, TAN abgelehnt, PIN abgelehnt und Erfolg sind am Vertrag zu unterscheiden" {
            // Die Felder, an denen banking-import-khyrs urteilt: `tanRequired`, die 9xxx je Stufe und die Daten.
            let feedback = Decode.map2 (fun code stage -> code, stage) (Decode.field "code" Decode.string) (Decode.field "stage" Decode.string)
            let read (name: string) =
                let decoder =
                    Decode.object (fun get ->
                        get.Optional.Field "tanRequired" Decode.bool,
                        get.Required.Field "dialog" (Decode.list feedback)
                        |> List.filter (fun (code, stage) -> code.StartsWith "9" && stage <> "end"),
                        get.Optional.Field "accounts" (Decode.list Decode.value) |> Option.map List.length)
                Expect.wantOk (Decode.fromString decoder (contract name)) name
            Expect.equal (read "consors-tan-noetig.json") (Some true, [], None) "TAN nötig"
            Expect.equal (read "consors-tan-abgelehnt.json") (Some true, [ "9050", "tan"; "9941", "tan" ], None) "TAN abgelehnt"
            Expect.equal (read "login-rejected-9942.json") (None, [ "9800", "sync"; "9942", "sync" ], Some 0) "PIN abgelehnt"
            Expect.equal (read "consors-accounts-ok.json") (None, [], Some 3) "Erfolg"
        }

        test "Depotbestand: zwei MT535-Teile ergeben die Positionen beider Teile mit Stichtag und Gesamtwert" {
            let parts = Expect.wantOk (judgeHoldings 200 (contract "holdings-ok.json")) "Teile"
            let holdings =
                match readParts parts with
                | Ok holdings -> holdings
                | Error e -> failtestf "MT535 nicht lesbar: %s" (describeError e)
            let euro amount = Some { Amount = amount; Currency = "EUR" }
            Expect.equal
                holdings
                { StatementTime = Some (PricedAt (DateTime(2026, 12, 18, 12, 0, 0)))
                  Total = euro 1545.96m
                  Positions =
                    [ { Isin = "XX0000000010"; Wkn = Some "TEST01"; Name = "ERFUNDENER GELDMARKTFONDS Ä"
                        Quantity = 12.345m; Price = Some (PriceAmount { Amount = 101.23m; Currency = "EUR" })
                        MarketPlace = None; PriceTime = Some (PricedAt (DateTime(2026, 12, 18, 17, 30, 0)))
                        Value = euro 1249.68m; CostPrice = euro 100.5m }
                      { Isin = "XX0000000028"; Wkn = Some "TEST02"; Name = "ERFUNDENER WELTFONDS"
                        Quantity = 3m; Price = Some (PriceAmount { Amount = 98.76m; Currency = "EUR" })
                        MarketPlace = None; PriceTime = Some (PricedAt (DateTime(2026, 12, 18, 17, 30, 0)))
                        Value = euro 296.28m; CostPrice = None } ] }
                "Bestand aus der Vertragsdatei"
            Expect.isNone (consistencyLogLine holdings) "Summe passt zum Gesamtwert"
        }

        test "Depotbestand: ein Teil, der kein Base64 ist, ergibt eine unlesbare Antwort" {
            let body = (contract "holdings-ok.json").Replace("\"DQo6MTZSOkdFTkwNCjoyOEU6Mi9", "\"%%%DQo6MTZSOkdFTkwNCjoyOEU6Mi9")
            Expect.equal (judgeHoldings 200 body) (Error (IngResponseInvalid (200, None))) "kein Base64"
        }

        test "Umsätze: eine Antwort mit Auftrag ausgeführt liefert das CAMT-Dokument als Text" {
            let document = camtOf "statements-ok.json"
            Expect.stringContains document "camt.052.001.02" "CAMT.052"
            Expect.stringContains document "Bäckerei Beispiel" "UTF-8 mit Umlaut"
        }

        test "Umsätze mit Saldo: Betrag mit Vorzeichen und Währung aus balance, die Dokumente wie ohne Saldo" {
            Expect.equal
                (judgeStatements 200 (contract "statements-mit-saldo.json"))
                (Ok { Documents = (Expect.wantOk (judgeStatements 200 (contract "statements-ok.json")) "ohne Saldo").Documents
                      Balance = IngBalanceOf { Amount = -87.65m; Currency = "EUR" } })
                "Saldo neben den Dokumenten"
        }

        test "Umsätze mit Saldo: die Währung kommt aus balance, nicht fest EUR" {
            Expect.equal
                (balanceOf (withBalance """{"amount": "10.00", "currency": "USD", "date": "2026-11-30"}"""))
                (IngBalanceOf { Amount = 10.00m; Currency = "USD" })
                "USD bleibt USD"
        }

        test "Umsätze: eine Antwort ohne balance oder mit null bleibt gültig und hat keinen Saldo" {
            Expect.equal (balanceOf (contract "statements-ok.json")) IngNoBalance "ohne Feld"
            Expect.equal (balanceOf (contract "statements-3010-mit-daten.json")) IngNoBalance "ohne Feld, mit 3010"
            Expect.equal (balanceOf (withBalance "null")) IngNoBalance "null"
        }

        test "Umsätze: ein unlesbarer Saldo verhindert die Dokumente nicht" {
            let cases = [
                "Betrag als Zahl", """{"amount": -87.65, "currency": "EUR", "date": "2026-11-30"}"""
                "Betrag mit Komma", """{"amount": "-87,65", "currency": "EUR", "date": "2026-11-30"}"""
                "Betrag mit Exponent", """{"amount": "1E+3", "currency": "EUR", "date": "2026-11-30"}"""
                "ohne Betrag", """{"currency": "EUR", "date": "2026-11-30"}"""
                "Währung klein", """{"amount": "-87.65", "currency": "eur", "date": "2026-11-30"}"""
                "ohne Währung", """{"amount": "-87.65", "date": "2026-11-30"}"""
                "kein Objekt", "\"-87.65 EUR\"" ]
            for name, balanceJson in cases do
                match judgeStatements 200 (withBalance balanceJson) with
                | Ok statements ->
                    Expect.equal statements.Balance IngBalanceUnreadable name
                    Expect.equal statements.Documents.Length 1 $"{name}: Dokument bleibt"
                | other -> failtestf "%s: Dokumente erwartet, war %A" name other
        }

        test "Umsätze: 3010 und 3997 neben Daten sind ein Erfolg" {
            Expect.stringContains (camtOf "statements-3010-mit-daten.json") "<Ntry>" "Daten trotz Teilausführung"
        }

        test "Umsätze: eine 9xxx beim Aufbau des Arbeitsdialogs ist eine Anmeldeablehnung mit allen Codes" {
            Expect.equal
                (judgeStatements 200 (contract "login-rejected-9xxx.json"))
                (Error (LoginRejectedAtDialog [ "9800"; "9070" ]))
                "Ablehnung bei init"
        }

        test "Umsätze: die Fehlerformen gelten wie bei der Kontenliste" {
            Expect.equal (judgeStatements 502 (contract "error-502-timeout.json")) (Error IngTimeout) "Zeitlimit"
            Expect.equal (judgeStatements 400 (contract "error-400.json")) (Error (IngRequestInvalid [ "pin-too-short" ])) "400"
        }

        test "Umsätze: ein nicht gefundenes Konto ist kein Erfolg" {
            let body = (contract "statements-ok.json").Replace("\"accountFound\": true", "\"accountFound\": false")
            Expect.equal (judgeStatements 200 body) (Error IngAccountNotFound) "Konto fehlt"
        }

        test "Umsätze: eine 9xxx auf Auftragsebene ist eine Ablehnung des Auftrags, keine Anmeldeablehnung" {
            let body = (contract "statements-ok.json").Replace("\"code\": \"0020\",\n      \"text\": \"Auftrag ausgeführt.\"", "\"code\": \"9210\",\n      \"text\": \"Auftrag abgelehnt.\"")
            Expect.equal (judgeStatements 200 body) (Error (IngOrderRejected [ "9210" ])) "Auftrag abgelehnt"
        }

        test "Eine 9xxx beim Dialogende ist keine Anmeldeablehnung, die Konten gelten" {
            let body = (contract "accounts-ok.json").Replace("\"code\": \"0100\"", "\"code\": \"9800\"")
            Expect.isOk (judgeAccounts 200 body) "Ablehnung nur des Dialogendes"
        }

        test "Eine Dialog-Rückmeldung ohne Stufe ist eine unlesbare Antwort" {
            let body = (contract "accounts-ok.json").Replace(",\n      \"stage\": \"end\"", "")
            Expect.equal (judgeAccounts 200 body) (Error (IngResponseInvalid (200, None))) "ohne stage"
        }

        test "Ein Konto ohne HKCAZ ist für den Umsatzabruf nicht erlaubt" {
            let body = (contract "accounts-ok.json").Replace("\"HKCAZ\",\n        \"HKKAZ\",\n        \"HKSAL\"\n", "\"HKKAZ\",\n        \"HKSAL\"\n")
            match judgeAccounts 200 body with
            | Ok [ giro; extra ] ->
                Expect.isTrue giro.Account.StatementsAllowed "Girokonto mit HKCAZ"
                Expect.isFalse extra.Account.StatementsAllowed "Extra-Konto ohne HKCAZ"
            | other -> failtestf "zwei Konten erwartet, war %A" other
        }

        // banking-import-h6qw5: die Kontenliste nennt Depots mit HKWPD, ohne HKCAZ, unterscheidbar nur an der
        // Depotnummer (`accountNumber`). Erfundene Nummer.
        test "Ein Konto mit HKWPD ist ein Depot, seine Depotnummer liest BB aus accountNumber" {
            let depot =
                "{\n      \"iban\": \"DE00000000009999123456\",\n      \"accountNumber\": \"9999123456\",\n      \"productName\": \"Direkt-Depot\",\n      \"operations\": [\"HKWPD\", \"HKSAL\"]\n    },\n    {"
            let body = (contract "accounts-ok.json").Replace("\"accounts\": [\n    {", "\"accounts\": [\n    " + depot)
            match judgeAccounts 200 body with
            | Ok [ listed; giro; _ ] ->
                Expect.equal listed.Kind (Depot "9999123456") "HKWPD heißt Depot, Depotnummer gelesen"
                Expect.isFalse listed.Account.StatementsAllowed "ohne HKCAZ kein Umsatzabruf"
                Expect.equal giro.Kind (BankAccount (Some "0000202051")) "das Girokonto ist kein Depot"
            | other -> failtestf "drei Einträge erwartet, war %A" other
        }

        test "Ein Konto ohne accountNumber bleibt lesbar" {
            let body = (contract "accounts-ok.json").Replace("\"accountNumber\": \"0000202051\",\n      ", "")
            match judgeAccounts 200 body with
            | Ok [ giro; extra ] ->
                Expect.equal giro.Kind (BankAccount None) "ohne Nummer"
                Expect.equal giro.Account.Iban "DE02120300000000202051" "das Konto selbst ist da"
                Expect.equal extra.Kind (BankAccount (Some "9307118603")) "das andere Konto behält seine"
            | other -> failtestf "zwei Konten erwartet, war %A" other
        }

        test "Eine leere accountNumber gilt wie eine fehlende" {
            let body = (contract "accounts-ok.json").Replace("\"accountNumber\": \"0000202051\"", "\"accountNumber\": \"\"")
            match judgeAccounts 200 body with
            | Ok [ giro; _ ] -> Expect.equal giro.Kind (BankAccount None) "ohne Nummer"
            | other -> failtestf "zwei Konten erwartet, war %A" other
        }

        test "Bereitschaft: health ok und 503 ohne Produktnummer werden unterschieden" {
            Expect.equal (judgeHealth 200 (contract "health-ok.json")) (Ok SidecarReady) "bereit"
            Expect.equal (judgeHealth 503 (contract "health-503.json")) (Ok SidecarNotReady) "nicht bereit"
        }

        test "Ein Rumpf, der kein JSON ist, ergibt eine unlesbare Antwort ohne den Rumpf" {
            match judgeAccounts 200 "<html>geheimer-rumpf</html>" with
            | Error (IngResponseInvalid _ as error) ->
                Expect.isFalse ((sidecarErrorText error).Contains "geheimer-rumpf") "kein Rumpf in der Meldung"
            | other -> failtestf "unlesbar erwartet, war %A" other
        }
    ]

[<Tests>]
let rejectionTests =
    testList "FinTS-Dienst: Urteil über Anmeldeablehnungen" [
        test "9942 unter den Codes heißt Passwort falsch" {
            Expect.equal (classifyLoginRejection [ "9800"; "9942" ]) IngWrongPassword "9942"
        }
        test "Jede andere Ablehnung ist eine abgelehnte Anmeldung" {
            Expect.equal (classifyLoginRejection [ "9800"; "9070" ]) IngLoginRefused "andere 9xxx"
        }
        test "Eine 9xxx bei sync oder init ist eine Ablehnung, bei end nicht" {
            let feedback code stage = { Code = code; Stage = Some stage }
            Expect.equal (loginRejectionCodes [ feedback "9942" "sync" ]) [ "9942" ] "sync"
            Expect.equal (loginRejectionCodes [ feedback "9070" "init" ]) [ "9070" ] "init"
            Expect.equal (loginRejectionCodes [ feedback "0020" "init"; feedback "9800" "end" ]) [] "end"
        }
    ]

[<Tests>]
let requestTests =
    testList "FinTS-Dienst: Anfragen mit eingespeistem Client" [
        test "Die Kontenliste schickt Kennung außen getrimmt und PIN unverändert an /v1/accounts" {
            let fake = new FakeSidecar(HttpStatusCode.OK, contract "accounts-ok.json")
            let result = fetchAccountsWith (endpointOn fake) "  kennung-1 " " pin mit leerzeichen " |> Async.RunSynchronously
            Expect.isOk result "Konten"
            let path, body = Seq.exactlyOne fake.Requests
            Expect.equal path "/v1/accounts" "Pfad"
            Expect.equal body """{"bank":"ing","userId":"kennung-1","pin":" pin mit leerzeichen "}""" "Rumpf"
        }

        test "Der Depotabruf schickt die Bank, die Kennung und die Depotnummer an /v1/holdings" {
            let fake = new FakeSidecar(HttpStatusCode.OK, contract "holdings-ok.json")
            let result = fetchHoldingsWith (endpointOn fake) " kennung-1 " "pin-12345" "9900012345" |> Async.RunSynchronously
            Expect.isOk result "Bestand"
            let path, body = Seq.exactlyOne fake.Requests
            Expect.equal path "/v1/holdings" "Pfad"
            Expect.equal body """{"bank":"ing","userId":"kennung-1","pin":"pin-12345","depotNumber":"9900012345"}""" "Rumpf"
        }

        test "Der Umsatzabruf schickt die IBAN großgeschrieben ohne Leerzeichen und die Tage als ISO-Datum" {
            let fake = new FakeSidecar(HttpStatusCode.OK, contract "statements-ok.json")
            let result =
                fetchStatementsWith (endpointOn fake) "kennung-1" "pin-12345" "de02 1203 0000 0000 2020 51" (DateTime(2026, 9, 1)) (DateTime(2026, 11, 30))
                |> Async.RunSynchronously
            Expect.isOk result "Dokumente"
            let path, body = Seq.exactlyOne fake.Requests
            Expect.equal path "/v1/statements" "Pfad"
            Expect.equal
                body
                """{"userId":"kennung-1","pin":"pin-12345","iban":"DE02120300000000202051","from":"2026-09-01","to":"2026-11-30"}"""
                "Rumpf"
        }

        test "Ein Dienst ohne Pfad in der Adresse bekommt die Pfade unter /v1" {
            let fake = new FakeSidecar(HttpStatusCode.OK, contract "accounts-ok.json")
            let endpoint = Expect.wantSome (endpointFrom (fun _ -> "http://sidecar.test:5091") (new HttpClient(fake))) "eingerichtet"
            fetchAccountsWith endpoint "k" "pin-12345" |> Async.RunSynchronously |> ignore
            Expect.equal (fst (Seq.exactlyOne fake.Requests)) "/v1/accounts" "Pfad"
        }

        test "Ohne FINTS_SIDECAR_URL oder mit einer ungültigen Adresse ist die ING abgeschaltet" {
            let http = new HttpClient(new FakeSidecar(HttpStatusCode.OK, "{}"))
            Expect.isNone (endpointFrom (fun _ -> null) http) "nicht gesetzt"
            Expect.isNone (endpointFrom (fun _ -> "  ") http) "leer"
            Expect.isNone (endpointFrom (fun _ -> "sidecar-ohne-schema:5091") http) "ohne Schema"
            Expect.isNone (endpointFrom (fun _ -> "ftp://sidecar.test/") http) "anderes Schema"
        }

        test "Ein nicht erreichbarer Dienst und ein abgelaufenes Zeitlimit werden unterschieden" {
            let unreachable = endpointOn (new ThrowingSidecar(HttpRequestException "Verbindung abgelehnt"))
            let hanging = endpointOn (new ThrowingSidecar(Threading.Tasks.TaskCanceledException "Zeitlimit"))
            Expect.equal (fetchAccountsWith unreachable "k" "pin-12345" |> Async.RunSynchronously) (Error SidecarUnreachable) "Dienst weg"
            Expect.equal (fetchAccountsWith hanging "k" "pin-12345" |> Async.RunSynchronously) (Error IngTimeout) "Zeitlimit"
        }
    ]
