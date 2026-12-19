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
open Server.Ing.FintsSidecarClient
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
/// Ausnahmemeldung einer scheiternden Schreibung; darf nie beim Client ankommen.
let private failureMessage = "datenbank-marker-sqlite-locked"

/// Der FinTS-Dienst als Handler: jede Anfrage bekommt `status` und `body`, `Calls` zählt.
type private FakeSidecar(status: HttpStatusCode, body: string) =
    inherit HttpMessageHandler()
    member val Calls = 0 with get, set
    override this.SendAsync(_, _) =
        this.Calls <- this.Calls + 1
        Threading.Tasks.Task.FromResult(new HttpResponseMessage(status, Content = new StringContent(body)))

/// Settings in einem Wörterbuch, dazu Verschlüsselungs-Flags und Log. `FailingWrites`: Schlüssel, deren Schreiben
/// mit `failureMessage` wirft. `MirroredQueries`: jede Liste, nach der das Kassenbuch gefragt wurde. Ein eigenes
/// Gate je Probe, damit parallele Testfälle sich nicht sperren.
type private Probe(initial: (string * string) list, handler: HttpMessageHandler option) =
    let values = Collections.Concurrent.ConcurrentDictionary<string, string>()
    do for key, value in initial do values[key] <- value
    member val Encrypted = Collections.Concurrent.ConcurrentDictionary<string, bool>()
    member val LogLines = Collections.Concurrent.ConcurrentQueue<string>()
    member val HasKey = true with get, set
    member val Mirrored = Set.empty<Guid> with get, set
    member val MirroredQueries = ResizeArray<Guid list>()
    member val FailingWrites = Set.empty<string> with get, set
    member val Gate = IngLoginGate()
    member _.Values = values
    member this.Ports : IngSettingsPorts = {
        GetSetting = fun key -> async { return (match values.TryGetValue key with | true, v -> Some v | _ -> None) }
        SetSetting = fun key value encrypted -> async {
            if this.FailingWrites.Contains key then failwith failureMessage
            values[key] <- value
            this.Encrypted[key] <- encrypted }
        DeleteSetting = fun key -> async { values.TryRemove key |> ignore }
        Sidecar = handler |> Option.map (fun handler -> { Http = new HttpClient(handler); BaseUrl = Uri "http://sidecar.test/" })
        HasEncryptionKey = this.HasKey
        MirroredYnabAccounts = fun accounts -> async {
            this.MirroredQueries.Add accounts
            return accounts |> List.filter this.Mirrored.Contains |> Set.ofList }
        Log = this.LogLines.Enqueue
        Now = fun () -> now
        LoginGate = this.Gate
    }
    member this.Log = String.concat "\n" this.LogLines

let private credentialsStored = [ userSettingKey, userId; pinSettingKey, pin ]

let private probeOn (initial: (string * string) list) (handler: HttpMessageHandler) = Probe(initial, Some handler)
let private probeWithout (initial: (string * string) list) = Probe(initial, None)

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
            let probe = probeWithout []
            Expect.isOk (saveIngCredentialsWith probe.Ports { UserId = $"  {userId} "; Pin = pin } |> run) "gespeichert"
            Expect.equal probe.Values[userSettingKey] userId "Kennung getrimmt"
            Expect.equal probe.Values[pinSettingKey] pin "PIN"
            Expect.isTrue probe.Encrypted[userSettingKey] "Kennung verschlüsselt"
            Expect.isTrue probe.Encrypted[pinSettingKey] "PIN verschlüsselt"
        }

        test "Leere Felder behalten die gespeicherten Werte" {
            let probe = probeWithout credentialsStored
            Expect.isOk (saveIngCredentialsWith probe.Ports { UserId = ""; Pin = "" } |> run) "gespeichert"
            Expect.equal probe.Values[userSettingKey] userId "Kennung behalten"
            Expect.equal probe.Values[pinSettingKey] pin "PIN behalten"
        }

        test "Ohne Verschlüsselungsschlüssel wird nichts gespeichert und das gemeldet" {
            let probe = probeWithout []
            probe.HasKey <- false
            match saveIngCredentialsWith probe.Ports { UserId = userId; Pin = pin } |> run with
            | Error (EncryptionFailed message) -> Expect.stringContains message "BUDGETBUDDY_ENCRYPTION_KEY" "Grund"
            | other -> failtestf "Ablehnung erwartet, war %A" other
            Expect.isEmpty probe.Values "nichts gespeichert"
        }

        test "Eine ungültige Eingabe speichert nichts" {
            let probe = probeWithout []
            Expect.isError (saveIngCredentialsWith probe.Ports { UserId = ""; Pin = "1234" } |> run) "abgelehnt"
            Expect.isEmpty probe.Values "nichts gespeichert"
        }
    ]

[<Tests>]
let connectionTests =
    testList "ING: Verbindungstest und Sperre nach Anmeldeablehnung" [
        test "Erfolg liefert die Konten mit HKCAZ und merkt sich die Liste" {
            let sidecar = accountsOk ()
            let probe = probeOn credentialsStored sidecar
            match testIngConnectionWith probe.Ports |> run with
            | Ok accounts ->
                Expect.equal (accounts |> List.map (fun a -> a.Iban, a.ProductName, a.StatementsAllowed))
                    [ giroIban, "Girokonto", true; extraIban, "Extra-Konto", true ] "Konten"
            | other -> failtestf "Konten erwartet, war %A" other
            Expect.isTrue (probe.Values.ContainsKey knownAccountsSettingKey) "Liste gemerkt"
        }

        test "Ohne FINTS_SIDECAR_URL kein Netzaufruf und eine klare Meldung" {
            let probe = probeWithout credentialsStored
            Expect.equal (testIngConnectionWith probe.Ports |> run) (Error (IngConnectionFailed "ING-Abruf auf diesem Server nicht eingerichtet.")) "abgeschaltet"
        }

        test "Ohne gespeicherte Zugangsdaten kein Aufruf" {
            let sidecar = accountsOk ()
            let probe = probeOn [] sidecar
            Expect.equal (testIngConnectionWith probe.Ports |> run) (Error (NotConfigured "ING-Zugangsdaten")) "fehlt"
            Expect.equal sidecar.Calls 0 "kein Aufruf"
        }

        test "Eine 9942 setzt die Sperre Passwort falsch" {
            let probe = probeOn credentialsStored (rejected9942 ())
            expectWrongPassword (testIngConnectionWith probe.Ports |> run)
            Expect.isTrue (probe.Values.ContainsKey loginBlockSettingKey) "Sperre gespeichert"
        }

        test "Bei einer 9942-Sperre ruft der Verbindungstest die ING nicht an" {
            let sidecar = accountsOk ()
            let probe = probeOn (credentialsStored @ [ loginBlockSettingKey, blockOf IngWrongPassword [ "9800"; "9942" ] ]) sidecar
            expectWrongPassword (testIngConnectionWith probe.Ports |> run)
            Expect.equal sidecar.Calls 0 "kein Aufruf"
        }

        test "Neue Zugangsdaten heben die 9942-Sperre auf, der nächste Test ruft an" {
            let sidecar = accountsOk ()
            let probe = probeOn (credentialsStored @ [ loginBlockSettingKey, blockOf IngWrongPassword [ "9942" ] ]) sidecar
            Expect.isOk (saveIngCredentialsWith probe.Ports { UserId = ""; Pin = "neue-pin-12345" } |> run) "gespeichert"
            Expect.isFalse (probe.Values.ContainsKey loginBlockSettingKey) "Sperre weg"
            Expect.isOk (testIngConnectionWith probe.Ports |> run) "Test gelingt"
            Expect.equal sidecar.Calls 1 "ein Aufruf"
        }

        test "Bei einer anderen Ablehnung ruft der Test an, ein Erfolg hebt die Sperre auf" {
            let sidecar = accountsOk ()
            let probe = probeOn (credentialsStored @ [ loginBlockSettingKey, blockOf IngLoginRefused [ "9800"; "9070" ] ]) sidecar
            Expect.isOk (testIngConnectionWith probe.Ports |> run) "Test gelingt"
            Expect.equal sidecar.Calls 1 "ein Aufruf"
            Expect.isFalse (probe.Values.ContainsKey loginBlockSettingKey) "Sperre weg"
        }

        test "Eine andere Ablehnung setzt die Sperre mit Codes und der 90-Tage-Meldung" {
            let body = contract "login-rejected-9xxx.json"
            let probe = probeOn credentialsStored (new FakeSidecar(HttpStatusCode.OK, body))
            match testIngConnectionWith probe.Ports |> run with
            | Error (SettingsError.IngLoginRejected block) ->
                Expect.equal block { Kind = IngLoginRefused; Codes = [ "9800"; "9070" ]; RejectedAt = now } "Sperre"
                Expect.stringContains (ingLoginRejectedText block) "(Code 9800, 9070)" "Codes in der Meldung"
                Expect.stringContains (ingLoginRejectedText block) "90 Tagen" "90-Tage-Hinweis"
            | other -> failtestf "Ablehnung erwartet, war %A" other
        }

        test "Die Sperre übersteht einen Neustart: neue Ports auf denselben Settings rufen nicht an" {
            let first = probeOn credentialsStored (rejected9942 ())
            testIngConnectionWith first.Ports |> run |> ignore
            let sidecar = accountsOk ()
            let restarted = probeOn ([ for KeyValue (k, v) in first.Values -> k, v ]) sidecar
            expectWrongPassword (testIngConnectionWith restarted.Ports |> run)
            Expect.equal sidecar.Calls 0 "kein Aufruf nach Neustart"
        }

        test "Die Seite sieht die Sperre in den Einstellungen" {
            let probe = probeWithout (credentialsStored @ [ loginBlockSettingKey, blockOf IngLoginRefused [ "9070" ] ])
            let view = toIngSettingsView true (loadIngSettings probe.LogLines.Enqueue probe.Ports.GetSetting |> run)
            Expect.equal (view.LoginBlock |> Option.map (fun b -> b.Kind, b.Codes)) (Some (IngLoginRefused, [ "9070" ])) "Sperre"
            Expect.isTrue view.HasUser "Kennung gesetzt"
            Expect.isTrue view.HasPin "PIN gesetzt"
        }

        test "Ein nicht erreichbarer Dienst ändert keine Sperre und meldet die ING als nicht erreichbar" {
            let probe = probeOn credentialsStored (new FakeSidecar(HttpStatusCode.BadGateway, contract "error-502.json"))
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
                let probe = probeOn credentialsStored (new FakeSidecar(status, body))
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
                    encodeImportAccounts [ { Iban = giroIban; Label = "Girokonto"; Kind = IngGiro; YnabAccountId = YnabAccountId (Guid.NewGuid()); StartDate = DateTime(2026, 12, 1) } ] ]
            let probe = probeOn stored (rejected9942 ())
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
    Server.Validation.validateIngImportAccounts false known (Some ynabComdirect) (Set.ofList [ ynabA; ynabB; ynabComdirect ]) choices

let private errorsOf result =
    match result with
    | Error errors -> errors
    | Ok _ -> failtest "Ablehnung erwartet"

[<Tests>]
let validationTests =
    testList "ING: Validierung an der API-Grenze" [
        test "PIN mit 4 und 65 Zeichen wird abgelehnt, 5 und 64 gehen" {
            let check p = Server.Validation.validateIngCredentials { UserId = "k"; Pin = p }
            Expect.equal (check (String('x', 4))) (Error [ "Das Passwort hat mindestens 5 Zeichen." ]) "4"
            Expect.equal (check (String('x', 65))) (Error [ "Das Passwort hat höchstens 64 Zeichen." ]) "65"
            Expect.isOk (check (String('x', 5))) "5"
            Expect.isOk (check (String('x', 64))) "64"
        }

        test "Leere Kennung und zu kurze PIN werden zusammen gemeldet" {
            Expect.equal
                (Server.Validation.validateIngCredentials { UserId = "  "; Pin = "123" })
                (Error [ "Die Benutzerkennung fehlt."; "Das Passwort hat mindestens 5 Zeichen." ])
                "beide"
        }

        test "Zwei gültige Konten werden mit Bezeichnung aus der Liste und normalisierter IBAN übernommen" {
            match validate [ choice "de02 1203 0000 0000 2020 51" ynabA; choice extraIban ynabB ] with
            | Ok [ giro; extra ] ->
                Expect.equal giro { Iban = giroIban; Label = "Girokonto"; Kind = IngGiro; YnabAccountId = YnabAccountId ynabA; StartDate = DateTime(2026, 12, 1) } "Girokonto"
                Expect.equal (extra.Label, extra.Kind) ("Extra-Konto", IngExtra) "Extra-Konto, Art aus der Produktbezeichnung"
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

        // ynab-sync-hvgyk: Wortlaut ohne YNAB.
        test "Ohne YNAB heißt das Ziel „Konto“, der Hinweis auf den Spiegel entfällt" {
            let validateWithout choices =
                errorsOf (Server.Validation.validateIngImportAccounts true known (Some ynabComdirect) (Set.ofList [ ynabA; ynabB; ynabComdirect ]) choices)
            Expect.equal (validateWithout [ choice giroIban ynabComdirect ]) [ "Konto 1: das Konto ist schon das Importkonto der Comdirect." ] "Comdirect-Ziel"
            Expect.equal (validateWithout [ choice giroIban ynabA; choice extraIban ynabA ]) [ "Konto 2: dieses Konto ist schon Ziel eines anderen ING-Kontos." ] "gleiches Ziel"
            Expect.equal
                (validateWithout [ choice giroIban (Guid "dddddddd-0000-0000-0000-000000000004") ])
                [ "Konto 1: zum Konto gibt es kein Kassenbuch-Konto." ]
                "ohne Kassenbuch-Konto"
            Expect.equal (validateWithout [ { choice giroIban ynabA with YnabAccountId = "kein-konto" } ]) [ "Konto 1: das Konto fehlt oder ist keine gültige Id." ] "keine Guid"
        }

        test "Mehrere Fehler werden zusammen gemeldet" {
            Expect.equal
                (errorsOf (validate [ { choice "DE75512108001245126199" ynabComdirect with StartDate = None } ]))
                [ "Konto 1: das Konto steht nicht in der Kontenliste der ING. Erst „Verbindung testen“, dann wählen."
                  "Konto 1: das YNAB-Konto ist schon das Importkonto der Comdirect."
                  "Konto 1: der Stichtag fehlt." ]
                "unbekannte IBAN, Comdirect-Ziel und Stichtag"
        }

        // infrastructure-hmg3f: die Prüfung läuft je Wahl; die Höchstzahl steht vorn, danach die Fehler je Konto in
        // der Reihenfolge der Wahl, ein fehlerfreies Konto trägt nichts bei.
        test "Zu viele Konten und zwei fehlerhafte Wahlen werden in fester Reihenfolge gemeldet" {
            Expect.equal
                (errorsOf (validate [ { choice "DE75512108001245126199" ynabA with StartDate = None }
                                      { choice giroIban ynabA with YnabAccountId = "kein-konto" }
                                      choice extraIban ynabB ]))
                [ "Höchstens 2 ING-Konten, gewählt sind 3."
                  "Konto 1: das Konto steht nicht in der Kontenliste der ING. Erst „Verbindung testen“, dann wählen."
                  "Konto 1: der Stichtag fehlt."
                  "Konto 2: das YNAB-Konto fehlt oder ist keine gültige Id." ]
                "Höchstzahl, dann Konto 1, dann Konto 2"
        }
    ]

[<Tests>]
let importAccountTests =
    testList "ING: Importkonten speichern" [
        test "Gewählte Konten werden gegen die zuletzt gelieferte Liste geprüft und gespeichert" {
            let sidecar = accountsOk ()
            let probe = probeOn credentialsStored sidecar
            probe.Mirrored <- Set.ofList [ ynabA ]
            testIngConnectionWith probe.Ports |> run |> ignore
            Expect.isOk (saveIngImportAccountsWith probe.Ports (Some ynabComdirect) [ choice giroIban ynabA ] |> run) "gespeichert"
            let stored = (loadIngSettings probe.LogLines.Enqueue probe.Ports.GetSetting |> run).Accounts
            Expect.equal stored [ { Iban = giroIban; Label = "Girokonto"; Kind = IngGiro; YnabAccountId = YnabAccountId ynabA; StartDate = DateTime(2026, 12, 1) } ] "gelesen"
        }

        test "Ohne Verbindungstest ist keine IBAN bekannt, nichts wird gespeichert" {
            let probe = probeWithout credentialsStored
            probe.Mirrored <- Set.ofList [ ynabA ]
            match saveIngImportAccountsWith probe.Ports None [ choice giroIban ynabA ] |> run with
            | Error (IngSettingsInvalid [ message ]) -> Expect.stringContains message "Kontenliste" "Grund"
            | other -> failtestf "Ablehnung erwartet, war %A" other
            Expect.isFalse (probe.Values.ContainsKey importAccountsSettingKey) "nichts gespeichert"
        }

        test "Das Kassenbuch wird nach dem gewählten YNAB-Konto gefragt" {
            let probe = probeOn credentialsStored (accountsOk ())
            testIngConnectionWith probe.Ports |> run |> ignore
            match saveIngImportAccountsWith probe.Ports None [ choice giroIban ynabA ] |> run with
            | Error (IngSettingsInvalid [ message ]) -> Expect.stringContains message "Kassenbuch-Konto" "ohne Spiegel"
            | other -> failtestf "Ablehnung erwartet, war %A" other
        }

        // ynab-sync-hvgyk: Wortlaut ohne YNAB.
        test "Mit gesetztem Schalter „ohne YNAB“ nennt das Speichern das Konto ohne YNAB und ohne Spiegel" {
            let probe = probeOn credentialsStored (accountsOk ())
            testIngConnectionWith probe.Ports |> run |> ignore
            probe.Values[Server.YnabTarget.WithoutYnabSettingKey] <- "2026-12-12T08:00:00Z"
            match saveIngImportAccountsWith probe.Ports None [ choice giroIban ynabA ] |> run with
            | Error (IngSettingsInvalid [ message ]) -> Expect.equal message "Konto 1: zum Konto gibt es kein Kassenbuch-Konto." "ohne YNAB"
            | other -> failtestf "Ablehnung erwartet, war %A" other
        }

        // Review banking-import-jjwms (W5): bei mehr als zwei Konten fragte der Server das Kassenbuch nach jedem.
        test "Bei drei Konten fragt der Server das Kassenbuch nach höchstens zwei und meldet nur die Höchstzahl" {
            let probe = probeOn credentialsStored (accountsOk ())
            probe.Mirrored <- Set.ofList [ ynabA; ynabB ]
            testIngConnectionWith probe.Ports |> run |> ignore
            let third = Guid "dddddddd-0000-0000-0000-000000000004"
            match saveIngImportAccountsWith probe.Ports None [ choice giroIban ynabA; choice extraIban ynabB; choice extraIban third ] |> run with
            | Error (IngSettingsInvalid errors) ->
                Expect.contains errors "Höchstens 2 ING-Konten, gewählt sind 3." "Höchstzahl"
                Expect.isFalse (errors |> List.exists (fun e -> e.Contains "Kassenbuch-Konto")) "kein Spiegel-Fehler für Konto 3"
            | other -> failtestf "Ablehnung erwartet, war %A" other
            Expect.isTrue (probe.MirroredQueries |> Seq.forall (fun q -> q.Length <= 2)) $"höchstens zwei Konten je Frage: %A{probe.MirroredQueries}"
        }

        // Review banking-import-jjwms (S2): die Ausnahmemeldung der Datenbank ging als `DatabaseError` an den Client.
        test "Scheitert das Speichern, kommt ein fester Satz beim Client an und die Ausnahme nur ins Log" {
            let probe = probeOn credentialsStored (accountsOk ())
            probe.Mirrored <- Set.ofList [ ynabA ]
            testIngConnectionWith probe.Ports |> run |> ignore
            probe.FailingWrites <- Set.ofList [ importAccountsSettingKey; userSettingKey ]
            let importResult = saveIngImportAccountsWith probe.Ports None [ choice giroIban ynabA ] |> run
            let credentialResult = saveIngCredentialsWith probe.Ports { UserId = userId; Pin = "neue-pin-12345" } |> run
            Expect.equal importResult (Error (SettingsError.DatabaseError ("save_ing_import_accounts", storageFailedText))) "Importkonten"
            Expect.equal credentialResult (Error (SettingsError.DatabaseError ("save_ing_credentials", storageFailedText))) "Zugangsdaten"
            Expect.stringContains probe.Log failureMessage "Ausnahme im Server-Log"
            Expect.isFalse (probe.Log.Contains "neue-pin-12345") "keine PIN im Log"
        }
    ]

// ============================================================================
// Review-Funde zu banking-import-jjwms: die Sperre hält
// ============================================================================

/// Ein Dienst, dessen erste Anfrage hängt, bis `Release` gesetzt ist. `Entered` meldet, dass sie angekommen ist.
type private BlockingSidecar(body: string) =
    inherit HttpMessageHandler()
    let mutable calls = 0
    member val Entered = new Threading.ManualResetEventSlim(false)
    member val Release = new Threading.ManualResetEventSlim(false)
    member _.Calls = calls
    override this.SendAsync(_, _) =
        Threading.Interlocked.Increment(&calls) |> ignore
        this.Entered.Set()
        Threading.Tasks.Task.Run(fun () ->
            this.Release.Wait(TimeSpan.FromSeconds 10.0) |> ignore
            new HttpResponseMessage(HttpStatusCode.OK, Content = new StringContent(body)))

let private storedKind (probe: Probe) =
    match probe.Values.TryGetValue loginBlockSettingKey with
    | true, _ -> (loadIngSettings ignore probe.Ports.GetSetting |> run).LoginBlock |> Option.map (fun b -> b.Kind)
    | _ -> None

/// Die Sperre über alle Kombinationen aus Sperre vorher und Antwort der ING, mit unabhängig notiertem Ergebnis:
/// ruft BB an, und welche Sperre steht danach. Passwort falsch vorher heißt nie ein Aufruf.
let private blockTable : (string * IngLoginRejectionKind option * string * (unit -> FakeSidecar) * bool * IngLoginRejectionKind option) list =
    let konten () = accountsOk ()
    let pw () = rejected9942 ()
    let refused () = new FakeSidecar(HttpStatusCode.OK, contract "login-rejected-9xxx.json")
    let down () = new FakeSidecar(HttpStatusCode.BadGateway, contract "error-502.json")
    [ "keine", None, "Konten", konten, true, None
      "keine", None, "9942", pw, true, Some IngWrongPassword
      "keine", None, "9xxx", refused, true, Some IngLoginRefused
      "keine", None, "502", down, true, None
      "LoginRefused", Some IngLoginRefused, "Konten", konten, true, None
      "LoginRefused", Some IngLoginRefused, "9942", pw, true, Some IngWrongPassword
      "LoginRefused", Some IngLoginRefused, "9xxx", refused, true, Some IngLoginRefused
      "LoginRefused", Some IngLoginRefused, "502", down, true, Some IngLoginRefused
      "WrongPassword", Some IngWrongPassword, "Konten", konten, false, Some IngWrongPassword
      "WrongPassword", Some IngWrongPassword, "9942", pw, false, Some IngWrongPassword
      "WrongPassword", Some IngWrongPassword, "9xxx", refused, false, Some IngWrongPassword
      "WrongPassword", Some IngWrongPassword, "502", down, false, Some IngWrongPassword ]

[<Tests>]
let loginBlockHoldsTests =
    testList "ING: die Sperre nach Anmeldeablehnung hält" [
        for before, kindBefore, answer, sidecar, expectCall, kindAfter in blockTable do
            test $"Sperre vorher {before}, Antwort {answer}: Aufruf {expectCall}, Sperre danach {kindAfter}" {
                let fake = sidecar ()
                let codesOf kind = if kind = IngWrongPassword then [ "9942" ] else [ "9070" ]
                let initial = credentialsStored @ [ for kind in Option.toList kindBefore -> loginBlockSettingKey, blockOf kind (codesOf kind) ]
                let probe = probeOn initial fake
                testIngConnectionWith probe.Ports |> run |> ignore
                Expect.equal (fake.Calls = 1) expectCall "Aufruf"
                Expect.equal (storedKind probe) kindAfter "Sperre danach"
            }

        // Review banking-import-jjwms (K1): Speichern mit leeren Feldern hob die 9942-Sperre auf, der nächste Test
        // schickte dasselbe abgelehnte Passwort noch einmal an die ING.
        test "Leere Felder speichern lässt eine 9942-Sperre stehen, der nächste Test ruft nicht an" {
            let sidecar = accountsOk ()
            let probe = probeOn (credentialsStored @ [ loginBlockSettingKey, blockOf IngWrongPassword [ "9942" ] ]) sidecar
            Expect.isOk (saveIngCredentialsWith probe.Ports { UserId = ""; Pin = "" } |> run) "gespeichert"
            Expect.isOk (saveIngCredentialsWith probe.Ports { UserId = $" {userId} "; Pin = "  " } |> run) "dieselbe Kennung"
            expectWrongPassword (testIngConnectionWith probe.Ports |> run)
            Expect.equal sidecar.Calls 0 "kein Aufruf"
        }

        test "Eine neue Kennung ohne PIN hebt die 9942-Sperre auf" {
            let probe = probeOn (credentialsStored @ [ loginBlockSettingKey, blockOf IngWrongPassword [ "9942" ] ]) (accountsOk ())
            Expect.isOk (saveIngCredentialsWith probe.Ports { UserId = "andere-kennung-1234"; Pin = "" } |> run) "gespeichert"
            Expect.equal (storedKind probe) None "Sperre weg"
        }

        // Review banking-import-jjwms (W1): ein unlesbarer Wert unter `ing_login_block` galt als keine Sperre.
        test "Ein unlesbarer Sperr-Wert sperrt wie eine 9942, bis neue Zugangsdaten gespeichert sind" {
            let sidecar = accountsOk ()
            let probe = probeOn (credentialsStored @ [ loginBlockSettingKey, "{kaputt" ]) sidecar
            Expect.equal (testIngConnectionWith probe.Ports |> run) (Error (SettingsError.IngLoginRejected unreadableLoginBlock)) "gesperrt"
            Expect.equal sidecar.Calls 0 "kein Aufruf"
            Expect.stringContains probe.Log "ing_login_block ist nicht lesbar" "Logzeile"
            Expect.isFalse (probe.Log.Contains "kaputt") "ohne Inhalt"
            Expect.isOk (saveIngCredentialsWith probe.Ports { UserId = ""; Pin = "" } |> run) "leer gespeichert"
            Expect.equal sidecar.Calls 0 "leere Felder heben nichts auf"
            testIngConnectionWith probe.Ports |> run |> ignore
            Expect.equal sidecar.Calls 0 "weiter kein Aufruf"
            Expect.isOk (saveIngCredentialsWith probe.Ports { UserId = ""; Pin = "neue-pin-12345" } |> run) "neue PIN"
            Expect.isOk (testIngConnectionWith probe.Ports |> run) "Test gelingt"
            Expect.equal sidecar.Calls 1 "ein Aufruf"
        }

        // Review banking-import-jjwms (W2): die Sicht las unlesbare Werte still als nicht gesetzt, anders als der Test.
        test "Die Sicht zeigt einen unlesbaren Sperr-Wert als Sperre und meldet unlesbare Werte im Log" {
            let probe = probeWithout (credentialsStored @ [ loginBlockSettingKey, "{kaputt"; importAccountsSettingKey, "[kaputt" ])
            let settings = loadIngSettings probe.LogLines.Enqueue probe.Ports.GetSetting |> run
            Expect.equal settings.LoginBlock (Some unreadableLoginBlock) "Sperre wie 9942"
            Expect.isEmpty settings.Accounts "Konten nicht gesetzt"
            Expect.stringContains probe.Log "ing_login_block ist nicht lesbar" "Sperre im Log"
            Expect.stringContains probe.Log "ing_import_accounts ist nicht lesbar" "Konten im Log"
            Expect.isFalse (probe.Log.Contains "kaputt") "ohne Inhalt"
        }

        // Review banking-import-jjwms (W3): zwei gleichzeitige Tests schickten dasselbe Passwort zweimal.
        test "Läuft schon ein Verbindungstest, ruft ein zweiter nicht an und meldet das" {
            let sidecar = new BlockingSidecar(contract "login-rejected-9942.json")
            let probe = probeOn credentialsStored sidecar
            let first = testIngConnectionWith probe.Ports |> Async.StartAsTask
            Expect.isTrue (sidecar.Entered.Wait(TimeSpan.FromSeconds 10.0)) "erster Aufruf angekommen"
            let second = testIngConnectionWith probe.Ports |> run
            sidecar.Release.Set()
            expectWrongPassword first.Result
            Expect.equal second (Error (IngConnectionFailed "Ein Verbindungstest zur ING läuft schon.")) "zweiter abgewiesen"
            Expect.equal sidecar.Calls 1 "ein Aufruf"
            testIngConnectionWith probe.Ports |> run |> ignore
            Expect.equal sidecar.Calls 1 "danach greift die Sperre"
        }

        // Review banking-import-jjwms (W4): scheiterte das Schreiben der Sperre, ging die Ausnahme statt der
        // Ablehnung an die Seite.
        test "Scheitert das Speichern der Sperre, meldet der Test trotzdem die Ablehnung und schreibt eine Logzeile" {
            let probe = probeOn credentialsStored (rejected9942 ())
            probe.FailingWrites <- Set.ofList [ loginBlockSettingKey ]
            expectWrongPassword (testIngConnectionWith probe.Ports |> run)
            Expect.stringContains probe.Log "Sperre nach Anmeldeablehnung nicht gespeichert" "Logzeile"
            Expect.isFalse (probe.Log.Contains failureMessage) "ohne Inhalt"
        }

        // Review banking-import-jjwms (S1): `IngResponseInvalid` trug das Fehlerfeld des Dienstes bis zur Seite.
        test "Ein unerwarteter Fehler des Dienstes nennt der Seite nur den Status, das Fehlerfeld steht im Log" {
            let body = (contract "error-500.json").Replace("\"internal\"", "\"dienst-fehler-marker\"")
            let probe = probeOn credentialsStored (new FakeSidecar(HttpStatusCode.InternalServerError, body))
            Expect.equal
                (testIngConnectionWith probe.Ports |> run)
                (Error (IngConnectionFailed "Der FinTS-Dienst meldet einen Fehler (HTTP 500)."))
                "fester Satz"
            Expect.stringContains probe.Log "dienst-fehler-marker" "Fehlerfeld im Log"
        }
    ]
