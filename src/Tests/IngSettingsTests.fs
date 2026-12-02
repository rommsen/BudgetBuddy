module IngSettingsTests

// ING-Einstellungen im Server (ADR 0102 Punkte 5 und 6, banking-import-jjwms): Zugangsdaten, Verbindungstest über den
// FinTS-Dienst, Importkonten und die Sperre nach Anmeldeablehnung. Settings über ein Wörterbuch, der Dienst über einen
// eingespeisten HttpClient mit gefälschtem Handler; kein Fall erreicht die ING oder die geteilte Datenbank.

open System
open System.IO
open System.Net
open System.Net.Http
open Expecto
open Shared.Domain
open Server.Ing.IngSettings

let private run (a: Async<'T>) = Async.RunSynchronously a

let private repoRoot =
    Directory.GetParent(Directory.GetParent(__SOURCE_DIRECTORY__).FullName).FullName

let private contract (name: string) =
    File.ReadAllText(Path.Combine(repoRoot, "fints-sidecar", "contract", name))

let private userId = "ing-kennung-4711"
let private pin = "ing-geheime-pin-0815"
let private giroIban = "DE02120300000000202051"
let private extraIban = "DE02100100109307118603"
let private now = DateTime(2026, 12, 2, 8, 0, 0, DateTimeKind.Utc)

/// Der FinTS-Dienst als Handler: jede Anfrage bekommt `status` und `body`, `Calls` zählt.
type private FakeSidecar(status: HttpStatusCode, body: string) =
    inherit HttpMessageHandler()
    member val Calls = 0 with get, set
    override this.SendAsync(_, _) =
        this.Calls <- this.Calls + 1
        Threading.Tasks.Task.FromResult(new HttpResponseMessage(status, Content = new StringContent(body)))

/// Settings in einem Wörterbuch, dazu Verschlüsselungs-Flags und Log.
type private Probe(initial: (string * string) list, sidecar: FakeSidecar option) =
    let values = Collections.Generic.Dictionary<string, string>()
    do for key, value in initial do values[key] <- value
    member val Encrypted = Collections.Generic.Dictionary<string, bool>()
    member val LogLines = ResizeArray<string>()
    member val HasKey = true with get, set
    member val Mirrored = Set.empty<Guid> with get, set
    member _.Values = values
    member this.Ports : IngSettingsPorts = {
        GetSetting = fun key -> async { return (match values.TryGetValue key with | true, v -> Some v | _ -> None) }
        SetSetting = fun key value encrypted -> async { values[key] <- value; this.Encrypted[key] <- encrypted }
        DeleteSetting = fun key -> async { values.Remove key |> ignore }
        Sidecar = sidecar |> Option.map (fun handler -> { Http = new HttpClient(handler); BaseUrl = Uri "http://sidecar.test/" })
        HasEncryptionKey = this.HasKey
        MirroredYnabAccounts = fun accounts -> async { return accounts |> List.filter this.Mirrored.Contains |> Set.ofList }
        Log = this.LogLines.Add
        Now = fun () -> now
    }

let private credentialsStored = [ userSettingKey, userId; pinSettingKey, pin ]

let private blockOf kind codes = encodeLoginBlock { Kind = kind; Codes = codes; RejectedAt = now.AddDays -1.0 }

let private rejected9942 () = new FakeSidecar(HttpStatusCode.OK, contract "login-rejected-9942.json")
let private accountsOk () = new FakeSidecar(HttpStatusCode.OK, contract "accounts-ok.json")

let private expectWrongPassword (result: SettingsResult<'T>) =
    match result with
    | Error (SettingsError.IngLoginRejected block) ->
        Expect.equal block.Kind IngWrongPassword "Passwort falsch"
        Expect.stringContains (ingLoginRejectedText block) "Code 9942" "9942-Meldung"
    | other -> failtestf "9942-Ablehnung erwartet, war %A" other

[<Tests>]
let credentialTests =
    testList "ING: Zugangsdaten speichern" [
        test "Kennung und PIN werden verschlüsselt gespeichert, die Kennung außen getrimmt" {
            let probe = Probe([], None)
            Expect.isOk (saveIngCredentialsWith probe.Ports { UserId = $"  {userId} "; Pin = pin } |> run) "gespeichert"
            Expect.equal probe.Values[userSettingKey] userId "Kennung getrimmt"
            Expect.equal probe.Values[pinSettingKey] pin "PIN"
            Expect.isTrue probe.Encrypted[userSettingKey] "Kennung verschlüsselt"
            Expect.isTrue probe.Encrypted[pinSettingKey] "PIN verschlüsselt"
        }

        test "Leere Felder behalten die gespeicherten Werte" {
            let probe = Probe(credentialsStored, None)
            Expect.isOk (saveIngCredentialsWith probe.Ports { UserId = ""; Pin = "" } |> run) "gespeichert"
            Expect.equal probe.Values[userSettingKey] userId "Kennung behalten"
            Expect.equal probe.Values[pinSettingKey] pin "PIN behalten"
        }

        test "Ohne Verschlüsselungsschlüssel wird nichts gespeichert und das gemeldet" {
            let probe = Probe([], None)
            probe.HasKey <- false
            match saveIngCredentialsWith probe.Ports { UserId = userId; Pin = pin } |> run with
            | Error (EncryptionFailed message) -> Expect.stringContains message "BUDGETBUDDY_ENCRYPTION_KEY" "Grund"
            | other -> failtestf "Ablehnung erwartet, war %A" other
            Expect.isEmpty probe.Values "nichts gespeichert"
        }

        test "Eine ungültige Eingabe speichert nichts" {
            let probe = Probe([], None)
            Expect.isError (saveIngCredentialsWith probe.Ports { UserId = ""; Pin = "1234" } |> run) "abgelehnt"
            Expect.isEmpty probe.Values "nichts gespeichert"
        }
    ]

[<Tests>]
let connectionTests =
    testList "ING: Verbindungstest und Sperre nach Anmeldeablehnung" [
        test "Erfolg liefert die Konten mit HKCAZ und merkt sich die Liste" {
            let sidecar = accountsOk ()
            let probe = Probe(credentialsStored, Some sidecar)
            match testIngConnectionWith probe.Ports |> run with
            | Ok accounts ->
                Expect.equal (accounts |> List.map (fun a -> a.Iban, a.ProductName, a.StatementsAllowed))
                    [ giroIban, "Girokonto", true; extraIban, "Extra-Konto", true ] "Konten"
            | other -> failtestf "Konten erwartet, war %A" other
            Expect.isTrue (probe.Values.ContainsKey knownAccountsSettingKey) "Liste gemerkt"
        }

        test "Ohne FINTS_SIDECAR_URL kein Netzaufruf und eine klare Meldung" {
            let probe = Probe(credentialsStored, None)
            Expect.equal (testIngConnectionWith probe.Ports |> run) (Error (IngConnectionFailed "ING-Abruf auf diesem Server nicht eingerichtet.")) "abgeschaltet"
        }

        test "Ohne gespeicherte Zugangsdaten kein Aufruf" {
            let sidecar = accountsOk ()
            let probe = Probe([], Some sidecar)
            Expect.equal (testIngConnectionWith probe.Ports |> run) (Error (NotConfigured "ING-Zugangsdaten")) "fehlt"
            Expect.equal sidecar.Calls 0 "kein Aufruf"
        }

        test "Eine 9942 setzt die Sperre Passwort falsch" {
            let probe = Probe(credentialsStored, Some (rejected9942 ()))
            expectWrongPassword (testIngConnectionWith probe.Ports |> run)
            Expect.isTrue (probe.Values.ContainsKey loginBlockSettingKey) "Sperre gespeichert"
        }

        test "Bei einer 9942-Sperre ruft der Verbindungstest die ING nicht an" {
            let sidecar = accountsOk ()
            let probe = Probe(credentialsStored @ [ loginBlockSettingKey, blockOf IngWrongPassword [ "9800"; "9942" ] ], Some sidecar)
            expectWrongPassword (testIngConnectionWith probe.Ports |> run)
            Expect.equal sidecar.Calls 0 "kein Aufruf"
        }

        test "Neue Zugangsdaten heben die 9942-Sperre auf, der nächste Test ruft an" {
            let sidecar = accountsOk ()
            let probe = Probe(credentialsStored @ [ loginBlockSettingKey, blockOf IngWrongPassword [ "9942" ] ], Some sidecar)
            Expect.isOk (saveIngCredentialsWith probe.Ports { UserId = ""; Pin = "neue-pin-12345" } |> run) "gespeichert"
            Expect.isFalse (probe.Values.ContainsKey loginBlockSettingKey) "Sperre weg"
            Expect.isOk (testIngConnectionWith probe.Ports |> run) "Test gelingt"
            Expect.equal sidecar.Calls 1 "ein Aufruf"
        }

        test "Bei einer anderen Ablehnung ruft der Test an, ein Erfolg hebt die Sperre auf" {
            let sidecar = accountsOk ()
            let probe = Probe(credentialsStored @ [ loginBlockSettingKey, blockOf IngLoginRefused [ "9800"; "9070" ] ], Some sidecar)
            Expect.isOk (testIngConnectionWith probe.Ports |> run) "Test gelingt"
            Expect.equal sidecar.Calls 1 "ein Aufruf"
            Expect.isFalse (probe.Values.ContainsKey loginBlockSettingKey) "Sperre weg"
        }

        test "Eine andere Ablehnung setzt die Sperre mit Codes und der 90-Tage-Meldung" {
            let body = contract "login-rejected-9xxx.json"
            let probe = Probe(credentialsStored, Some (new FakeSidecar(HttpStatusCode.OK, body)))
            match testIngConnectionWith probe.Ports |> run with
            | Error (SettingsError.IngLoginRejected block) ->
                Expect.equal block { Kind = IngLoginRefused; Codes = [ "9800"; "9070" ]; RejectedAt = now } "Sperre"
                Expect.stringContains (ingLoginRejectedText block) "(Code 9800, 9070)" "Codes in der Meldung"
                Expect.stringContains (ingLoginRejectedText block) "90 Tagen" "90-Tage-Hinweis"
            | other -> failtestf "Ablehnung erwartet, war %A" other
        }

        test "Die Sperre übersteht einen Neustart: neue Ports auf denselben Settings rufen nicht an" {
            let first = Probe(credentialsStored, Some (rejected9942 ()))
            testIngConnectionWith first.Ports |> run |> ignore
            let sidecar = accountsOk ()
            let restarted = Probe([ for KeyValue (k, v) in first.Values -> k, v ], Some sidecar)
            expectWrongPassword (testIngConnectionWith restarted.Ports |> run)
            Expect.equal sidecar.Calls 0 "kein Aufruf nach Neustart"
        }

        test "Die Seite sieht die Sperre in den Einstellungen" {
            let probe = Probe(credentialsStored @ [ loginBlockSettingKey, blockOf IngLoginRefused [ "9070" ] ], None)
            let view = toIngSettingsView true (loadIngSettings probe.Ports.GetSetting |> run)
            Expect.equal (view.LoginBlock |> Option.map (fun b -> b.Kind, b.Codes)) (Some (IngLoginRefused, [ "9070" ])) "Sperre"
            Expect.isTrue view.HasUser "Kennung gesetzt"
            Expect.isTrue view.HasPin "PIN gesetzt"
            Expect.isTrue view.SidecarConfigured "Dienst eingerichtet"
        }

        test "Ein nicht erreichbarer Dienst ändert keine Sperre und meldet die ING als nicht erreichbar" {
            let probe = Probe(credentialsStored, Some (new FakeSidecar(HttpStatusCode.BadGateway, contract "error-502.json")))
            Expect.equal
                (testIngConnectionWith probe.Ports |> run)
                (Error (IngConnectionFailed "Die ING ist gerade nicht erreichbar. Später noch einmal versuchen."))
                "502"
            Expect.isFalse (probe.Values.ContainsKey loginBlockSettingKey) "keine Sperre"
        }
    ]

[<Tests>]
let secretTests =
    testList "ING: keine Zugangsdaten an den Client und in Meldungen" [
        test "Ablehnung und 502 tragen weder PIN noch Rumpf des Dienstes" {
            let marker = "rumpf-marker-des-dienstes"
            for status, body in
                [ HttpStatusCode.OK, (contract "login-rejected-9942.json").Replace("Log-in fehlgeschlagen", marker)
                  HttpStatusCode.OK, (contract "login-rejected-9xxx.json").Replace("erfundener Testtext", marker)
                  HttpStatusCode.BadGateway, (contract "error-502.json").Replace("Die ING ist nicht erreichbar.", marker)
                  HttpStatusCode.BadGateway, (contract "error-502-timeout.json").Replace("Die ING hat nicht", marker)
                  HttpStatusCode.BadGateway, (contract "error-502-dialog.json").Replace("Der Bankdialog", marker) ] do
                let probe = Probe(credentialsStored, Some (new FakeSidecar(status, body)))
                let result = testIngConnectionWith probe.Ports |> run
                Expect.isError result "Fehler"
                let text =
                    match result with
                    | Error (SettingsError.IngLoginRejected block) -> ingLoginRejectedText block + sprintf "%A" result
                    | _ -> sprintf "%A" result
                for secret in [ pin; userId; marker ] do
                    Expect.isFalse (text.Contains secret) $"'{secret}' steht nicht im Fehler ({int status})"
        }
    ]

/// Fängt, was der Server ins Fehler-Log schreibt, während `work` läuft.
let private stderrOf (work: unit -> 'a) : 'a * string =
    let original = Console.Error
    use writer = new StringWriter()
    Console.SetError writer
    try
        let result = work ()
        result, writer.ToString()
    finally
        Console.SetError original

[<Tests>]
let logTests =
    // Geteilt: das Server-Log über `Console.SetError` (siehe `TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "ING: Ablehnung im Server-Log" [
        test "Eine 9942 steht mit Endpunkt und Codes im Log, ohne Kennung, PIN und IBAN" {
            let stored =
                credentialsStored
                @ [ importAccountsSettingKey,
                    encodeImportAccounts [ { Iban = giroIban; Label = "Girokonto"; YnabAccountId = YnabAccountId (Guid.NewGuid()); StartDate = DateTime(2026, 12, 1) } ] ]
            let probe = Probe(stored, Some (rejected9942 ()))
            let ports = { probe.Ports with Log = eprintfn "%s" }
            let _, log = stderrOf (fun () -> testIngConnectionWith ports |> run)
            let line = Expect.wantSome (log.Split('\n') |> Array.tryFind (fun l -> l.Contains "9942")) "Zeile mit 9942"
            Expect.stringContains line "/v1/accounts" "Endpunkt"
            for secret in [ userId; pin; giroIban ] do
                Expect.isFalse (log.Contains secret) $"'{secret}' steht nicht im Log"
        }
    ]

let private ynabA = Guid "aaaaaaaa-0000-0000-0000-000000000001"
let private ynabB = Guid "bbbbbbbb-0000-0000-0000-000000000002"
let private ynabComdirect = Guid "cccccccc-0000-0000-0000-000000000003"

let private known : IngBankAccount list =
    [ { Iban = giroIban; ProductName = "Girokonto"; StatementsAllowed = true }
      { Iban = extraIban; ProductName = "Extra-Konto"; StatementsAllowed = true }
      { Iban = "DE89370400440532013000"; ProductName = "Depot"; StatementsAllowed = false } ]

let private choice iban (ynab: Guid) : IngImportAccountChoice =
    { Iban = iban; YnabAccountId = string ynab; StartDate = Some (DateTime(2026, 12, 1)) }

let private validate choices =
    Server.Validation.validateIngImportAccounts known (Some ynabComdirect) (Set.ofList [ ynabA; ynabB; ynabComdirect ]) choices

let private errorsOf result =
    match result with
    | Error errors -> errors
    | Ok _ -> failtest "Ablehnung erwartet"

[<Tests>]
let validationTests =
    testList "ING: Validierung an der API-Grenze" [
        test "PIN mit 4 und 65 Zeichen wird abgelehnt, 5 und 64 gehen" {
            let check p = Server.Validation.validateIngCredentials { UserId = "k"; Pin = p }
            Expect.equal (check (String('x', 4))) (Error [ "Die PIN hat mindestens 5 Zeichen." ]) "4"
            Expect.equal (check (String('x', 65))) (Error [ "Die PIN hat höchstens 64 Zeichen." ]) "65"
            Expect.isOk (check (String('x', 5))) "5"
            Expect.isOk (check (String('x', 64))) "64"
        }

        test "Leere Kennung und zu kurze PIN werden zusammen gemeldet" {
            Expect.equal
                (Server.Validation.validateIngCredentials { UserId = "  "; Pin = "123" })
                (Error [ "Die Benutzerkennung fehlt."; "Die PIN hat mindestens 5 Zeichen." ])
                "beide"
        }

        test "Zwei gültige Konten werden mit Bezeichnung aus der Liste und normalisierter IBAN übernommen" {
            match validate [ choice "de02 1203 0000 0000 2020 51" ynabA; choice extraIban ynabB ] with
            | Ok [ giro; extra ] ->
                Expect.equal giro { Iban = giroIban; Label = "Girokonto"; YnabAccountId = YnabAccountId ynabA; StartDate = DateTime(2026, 12, 1) } "Girokonto"
                Expect.equal extra.Label "Extra-Konto" "Extra-Konto"
            | other -> failtestf "zwei Konten erwartet, war %A" other
        }

        test "Ein Stichtag in der Zukunft ist erlaubt" {
            Expect.isOk (validate [ { choice giroIban ynabA with StartDate = Some (DateTime(2030, 1, 1)) } ]) "Zukunft"
        }

        test "Drei Konten werden abgelehnt" {
            Expect.contains (errorsOf (validate [ choice giroIban ynabA; choice extraIban ynabB; choice giroIban ynabA ]))
                "Höchstens 2 ING-Konten, gewählt sind 3." "drei"
        }

        test "Dieselbe IBAN zweimal wird abgelehnt" {
            Expect.equal (errorsOf (validate [ choice giroIban ynabA; choice giroIban ynabB ]))
                [ "Konto 2: dieses ING-Konto ist schon gewählt." ] "doppelt"
        }

        test "Eine IBAN außerhalb der Liste wird abgelehnt" {
            Expect.equal (errorsOf (validate [ choice "DE75512108001245126199" ynabA ]))
                [ "Konto 1: das Konto steht nicht in der Kontenliste der ING. Erst „Verbindung testen“, dann wählen." ] "unbekannt"
        }

        test "Ein Konto ohne HKCAZ wird abgelehnt" {
            Expect.equal (errorsOf (validate [ choice "DE89370400440532013000" ynabA ]))
                [ "Konto 1: für dieses Konto erlaubt die ING keinen Umsatzabruf (HKCAZ)." ] "ohne HKCAZ"
        }

        test "Das Comdirect-Importkonto als Ziel wird abgelehnt" {
            Expect.equal (errorsOf (validate [ choice giroIban ynabComdirect ]))
                [ "Konto 1: das YNAB-Konto ist schon das Importkonto der Comdirect." ] "Comdirect-Ziel"
        }

        test "Zwei Konten mit demselben YNAB-Ziel werden abgelehnt" {
            Expect.equal (errorsOf (validate [ choice giroIban ynabA; choice extraIban ynabA ]))
                [ "Konto 2: dieses YNAB-Konto ist schon Ziel eines anderen ING-Kontos." ] "gleiches Ziel"
        }

        test "Ein YNAB-Konto ohne Kassenbuch-Konto wird abgelehnt" {
            Expect.equal (errorsOf (validate [ choice giroIban (Guid "dddddddd-0000-0000-0000-000000000004") ]))
                [ "Konto 1: zum YNAB-Konto gibt es kein gespiegeltes Kassenbuch-Konto. Einmal „Jetzt spiegeln“ ausführen." ] "ohne Spiegel"
        }

        test "Ein YNAB-Konto, das keine Guid ist, wird abgelehnt" {
            Expect.equal (errorsOf (validate [ { choice giroIban ynabA with YnabAccountId = "kein-konto" } ]))
                [ "Konto 1: das YNAB-Konto fehlt oder ist keine gültige Id." ] "keine Guid"
        }

        test "Ein fehlender Stichtag wird abgelehnt" {
            Expect.equal (errorsOf (validate [ { choice giroIban ynabA with StartDate = None } ]))
                [ "Konto 1: der Stichtag fehlt." ] "Stichtag"
        }

        test "Mehrere Fehler werden zusammen gemeldet" {
            let errors =
                errorsOf (validate [ { choice "DE75512108001245126199" ynabComdirect with StartDate = None } ])
            Expect.equal errors.Length 3 "unbekannte IBAN, Comdirect-Ziel und Stichtag"
        }
    ]

[<Tests>]
let importAccountTests =
    testList "ING: Importkonten speichern" [
        test "Gewählte Konten werden gegen die zuletzt gelieferte Liste geprüft und gespeichert" {
            let sidecar = accountsOk ()
            let probe = Probe(credentialsStored, Some sidecar)
            probe.Mirrored <- Set.ofList [ ynabA ]
            testIngConnectionWith probe.Ports |> run |> ignore
            Expect.isOk (saveIngImportAccountsWith probe.Ports (Some ynabComdirect) [ choice giroIban ynabA ] |> run) "gespeichert"
            let stored = (loadIngSettings probe.Ports.GetSetting |> run).Accounts
            Expect.equal stored [ { Iban = giroIban; Label = "Girokonto"; YnabAccountId = YnabAccountId ynabA; StartDate = DateTime(2026, 12, 1) } ] "gelesen"
        }

        test "Ohne Verbindungstest ist keine IBAN bekannt, nichts wird gespeichert" {
            let probe = Probe(credentialsStored, None)
            probe.Mirrored <- Set.ofList [ ynabA ]
            match saveIngImportAccountsWith probe.Ports None [ choice giroIban ynabA ] |> run with
            | Error (IngSettingsInvalid [ message ]) -> Expect.stringContains message "Kontenliste" "Grund"
            | other -> failtestf "Ablehnung erwartet, war %A" other
            Expect.isFalse (probe.Values.ContainsKey importAccountsSettingKey) "nichts gespeichert"
        }

        test "Das Kassenbuch wird nach dem gewählten YNAB-Konto gefragt" {
            let probe = Probe(credentialsStored, Some (accountsOk ()))
            testIngConnectionWith probe.Ports |> run |> ignore
            match saveIngImportAccountsWith probe.Ports None [ choice giroIban ynabA ] |> run with
            | Error (IngSettingsInvalid [ message ]) -> Expect.stringContains message "Kassenbuch-Konto" "ohne Spiegel"
            | other -> failtestf "Ablehnung erwartet, war %A" other
        }
    ]
