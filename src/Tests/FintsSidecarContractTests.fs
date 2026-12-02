module FintsSidecarContractTests

// Vertrag des FinTS-Dienstes (ADR 0102 Punkt 2, banking-import-jjwms): BBs Decoder an genau den Dateien, gegen die
// der Dienst in seinen eigenen Tests seine Antworten vergleicht (`fints-sidecar/contract/`). Ändert sich dort eine
// Datei oder kommt eine dazu, wird diese Liste rot, bevor BB eine Antwort falsch liest.

open System
open System.IO
open System.Net
open System.Net.Http
open Expecto
open Shared.Domain
open Server.Ing.FintsSidecarClient

let private repoRoot =
    Directory.GetParent(Directory.GetParent(__SOURCE_DIRECTORY__).FullName).FullName

let private contractDir = Path.Combine(repoRoot, "fints-sidecar", "contract")

let private contract (name: string) = File.ReadAllText(Path.Combine(contractDir, name))

/// Je Vertragsdatei: Status laut `fints-sidecar/README.md` und das erwartete Urteil.
let private judgedByAccounts : (string * int * Result<IngBankAccount list, SidecarError>) list =
    [ "accounts-ok.json", 200,
      Ok [ { Iban = "DE02120300000000202051"; ProductName = "Girokonto"; StatementsAllowed = true }
           { Iban = "DE02100100109307118603"; ProductName = "Extra-Konto"; StatementsAllowed = true } ]
      "login-rejected-9942.json", 200, Error (IngLoginRejected [ "9800"; "9942" ])
      "error-400.json", 400, Error (IngRequestInvalid [ "pin-too-short" ])
      "error-404.json", 404, Error (IngResponseInvalid "Der FinTS-Dienst meldet einen Fehler (HTTP 404, not-found).")
      "error-500.json", 500, Error (IngResponseInvalid "Der FinTS-Dienst meldet einen Fehler (HTTP 500, internal).")
      "error-502.json", 502, Error IngUnreachable
      "error-502-timeout.json", 502, Error IngTimeout
      "error-502-dialog.json", 502, Error (IngDialogFailed [ "0010"; "3060" ])
      "error-503.json", 503, Error IngProductIdMissing ]

let private camtOf (name: string) =
    match judgeStatements 200 (contract name) with
    | Ok [ document ] -> document
    | other -> failwithf "%s: ein Dokument erwartet, war %A" name other

let private handledFiles =
    Set.ofList [
        yield! judgedByAccounts |> List.map (fun (name, _, _) -> name)
        "statements-ok.json"; "statements-3010-mit-daten.json"; "login-rejected-9xxx.json"
        "health-ok.json"; "health-503.json" ]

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

        test "Umsätze: eine Antwort mit Auftrag ausgeführt liefert das CAMT-Dokument als Text" {
            let document = camtOf "statements-ok.json"
            Expect.stringContains document "camt.052.001.02" "CAMT.052"
            Expect.stringContains document "Bäckerei Beispiel" "UTF-8 mit Umlaut"
        }

        test "Umsätze: 3010 und 3997 neben Daten sind ein Erfolg" {
            Expect.stringContains (camtOf "statements-3010-mit-daten.json") "<Ntry>" "Daten trotz Teilausführung"
        }

        test "Umsätze: eine 9xxx beim Aufbau des Arbeitsdialogs ist eine Anmeldeablehnung mit allen Codes" {
            Expect.equal
                (judgeStatements 200 (contract "login-rejected-9xxx.json"))
                (Error (IngLoginRejected [ "9800"; "9070" ]))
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
            Expect.equal (judgeAccounts 200 body) (Error (IngResponseInvalid "Antwort des FinTS-Dienstes nicht lesbar (HTTP 200).")) "ohne stage"
        }

        test "Ein Konto ohne HKCAZ ist für den Umsatzabruf nicht erlaubt" {
            let body = (contract "accounts-ok.json").Replace("\"HKCAZ\",\n        \"HKKAZ\",\n        \"HKSAL\"\n", "\"HKKAZ\",\n        \"HKSAL\"\n")
            match judgeAccounts 200 body with
            | Ok [ giro; extra ] ->
                Expect.isTrue giro.StatementsAllowed "Girokonto mit HKCAZ"
                Expect.isFalse extra.StatementsAllowed "Extra-Konto ohne HKCAZ"
            | other -> failtestf "zwei Konten erwartet, war %A" other
        }

        test "Bereitschaft: health ok und 503 ohne Produktnummer werden unterschieden" {
            Expect.equal (judgeHealth 200 (contract "health-ok.json")) (Ok SidecarReady) "bereit"
            Expect.equal (judgeHealth 503 (contract "health-503.json")) (Ok SidecarNotReady) "nicht bereit"
        }

        test "Ein Rumpf, der kein JSON ist, ergibt eine unlesbare Antwort ohne den Rumpf" {
            match judgeAccounts 200 "<html>geheimer-rumpf</html>" with
            | Error (IngResponseInvalid reason) -> Expect.isFalse (reason.Contains "geheimer-rumpf") "kein Rumpf in der Meldung"
            | other -> failtestf "unlesbar erwartet, war %A" other
        }
    ]

[<Tests>]
let rejectionTests =
    testList "FinTS-Dienst: Urteil über Anmeldeablehnungen" [
        test "9942 unter den Codes heißt Passwort falsch" {
            Expect.equal (classifyLoginRejection [ "9800"; "9942" ]) WrongPassword "9942"
        }
        test "Jede andere Ablehnung trägt ihre Codes" {
            Expect.equal (classifyLoginRejection [ "9800"; "9070" ]) (LoginRefused [ "9800"; "9070" ]) "andere 9xxx"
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
            Expect.equal body """{"userId":"kennung-1","pin":" pin mit leerzeichen "}""" "Rumpf"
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
