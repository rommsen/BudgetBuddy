module Tests.ConsorsDepotTests

// Das Depot der Consorsbank im Server (banking-import-khyrs, ADR 0126 Punkte 3 bis 7): Zugangsdaten, „TAN nötig“ und die
// Sperre als zwei getrennte Zustände, Verbinden ohne und mit TAN, Depot wählen und der Bestand im Abruflauf. Settings in
// einem Wörterbuch, der FinTS-Dienst als gefälschter Handler mit den Vertragsdateien, der jede Anfrage festhält. Kein Fall
// erreicht die Consorsbank. Kennungen, Depotnummern, TANs und Namen sind erfunden.

open System

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open System.IO
open System.Net
open System.Net.Http
open System.Threading
open Expecto
open Shared.Domain
open Ledger.Depot
open Server.Ing.FintsSidecarClient
open Server.Ing.FintsSettings
open Server.Ing.DepotHoldings
open Server.Consors.ConsorsDepot

let private run (a: Async<'T>) = Async.RunSynchronously a

let private repoRoot =
    Directory.GetParent(Directory.GetParent(__SOURCE_DIRECTORY__).FullName).FullName

let private contract (name: string) =
    File.ReadAllText(Path.Combine(repoRoot, "fints-sidecar", "contract", name))

let private userId = "314159265001"
let private pin = "consors-geheime-pin-0815"
let private tan = "271828"
let private now = DateTime(2026, 12, 18, 20, 0, 0, DateTimeKind.Utc)
let private earlier = now.AddDays -3.0
/// Ausnahmemeldung einer scheiternden Schreibung; darf nie beim Client oder im Log ankommen.
let private failureMessage = "datenbank-marker-sqlite-locked"
let private hangLimit = TimeSpan.FromSeconds 30.0

// Die Depotnummer aus `consors-accounts-ok.json` und ihr Schlüssel.
let private listedNumber = "9900012345"
let private listedKey = "2345"

let private accountsOk = HttpStatusCode.OK, contract "consors-accounts-ok.json"
let private holdingsOk = HttpStatusCode.OK, contract "holdings-ok.json"
let private tanDemanded = HttpStatusCode.OK, contract "consors-tan-noetig.json"
let private tanRejected = HttpStatusCode.OK, contract "consors-tan-abgelehnt.json"
let private pinRejected = HttpStatusCode.OK, contract "login-rejected-9942.json"
let private otherRejection = HttpStatusCode.OK, contract "login-rejected-9xxx.json"
/// Das Depot ist bekannt, die Bank schickt aber kein Dokument, nur einen Hinweis.
let private noDocument =
    HttpStatusCode.OK,
    """{"dialog":[{"code":"0020","text":"Angemeldet.","stage":"init"}],"order":[{"code":"3955","text":"Hinweis."}],"depotFound":true,"parts":[]}"""
/// Ein Dokument ohne eine Position (`FIN`).
let private noPosition =
    let document = [ ""; ":16R:GENL"; ":28E:1/ONLY"; ":13A::STAT//535"; ":98C::STAT//20261218120000"; ":16S:GENL"; "-" ]
    let part = Convert.ToBase64String(Text.Encoding.Latin1.GetBytes(String.concat "\r\n" document))
    HttpStatusCode.OK, $"""{{"dialog":[],"order":[],"depotFound":true,"parts":["{part}"]}}"""
let private noDocumentText = "Depotbestand nicht abgerufen: Die Consorsbank hat keinen Bestand geliefert."
let private noAnswer = HttpStatusCode.BadGateway, contract "error-502-timeout.json"

/// Antworten, nach denen unklar ist, ob die Anmeldung ankam, oder die Bank gar nicht erreicht wurde.
let private unclearAnswers =
    [ "keine Antwort", noAnswer
      "nicht erreichbar", (HttpStatusCode.BadGateway, contract "error-502.json")
      "Dialog abgebrochen", (HttpStatusCode.BadGateway, contract "error-502-dialog.json")
      "Fehler im Dienst", (HttpStatusCode.InternalServerError, contract "error-500.json")
      "unlesbare Antwort", (HttpStatusCode.OK, "{}") ]

/// Der FinTS-Dienst: `Answer` bekommt den Pfad, `Requests` hält Pfad und Rumpf jeder Anfrage fest.
type private FakeSidecar(answer: string -> HttpStatusCode * string) =
    inherit HttpMessageHandler()
    member val Requests = Collections.Concurrent.ConcurrentQueue<string * string>()
    member val During : unit -> unit = ignore with get, set
    override this.SendAsync(request, _) =
        this.Requests.Enqueue((request.RequestUri.AbsolutePath, request.Content.ReadAsStringAsync().Result))
        this.During ()
        let status, body = answer request.RequestUri.AbsolutePath
        Tasks.Task.FromResult(new HttpResponseMessage(status, Content = new StringContent(body)))

/// Consors mit Wörterbuch-Settings und einem Kassenbuch im Speicher; `RealLedger` nimmt das echte (In-Memory-DB).
type private Probe(answer: string -> HttpStatusCode * string) =
    let values = Collections.Concurrent.ConcurrentDictionary<string, string>()
    let depots = ResizeArray<Depot>()
    do
        values[userSettingKey] <- userId
        values[pinSettingKey] <- pin
    member val Encrypted = Collections.Concurrent.ConcurrentDictionary<string, bool>()
    member val LogLines = Collections.Concurrent.ConcurrentQueue<string>()
    member val Sidecar = new FakeSidecar(answer)
    member val HasSidecar = true with get, set
    member val HasKey = true with get, set
    member val FailingWrites = Set.empty<string> with get, set
    member val FailingReads = Set.empty<string> with get, set
    member val FailingDeletes = Set.empty<string> with get, set
    member val Gate = BankLoginGate() with get, set
    member val SetUps = ResizeArray<DepotSetUpRequest>()
    member val Recorded = ResizeArray<DepotHoldingsObservation>()
    member val RealLedger = false with get, set
    /// Ersetzt „Depotbestand beobachten“.
    member val Record : RecordDepotHoldings option = None with get, set
    member _.Values = values
    member _.Depots = depots
    member this.Calls = List.ofSeq this.Sidecar.Requests
    member this.Log = String.concat "\n" this.LogLines
    member this.Ports : ConsorsPorts = {
        GetSetting = fun key -> async {
            if this.FailingReads.Contains key then failwith failureMessage
            return (match values.TryGetValue key with | true, v -> Some v | _ -> None) }
        SetSetting = fun key value encrypted -> async {
            if this.FailingWrites.Contains key then failwith failureMessage
            values[key] <- value
            this.Encrypted[key] <- encrypted }
        DeleteSetting = fun key -> async {
            if this.FailingDeletes.Contains key then failwith failureMessage
            values.TryRemove key |> ignore }
        Sidecar =
            if this.HasSidecar then
                Some { Http = new HttpClient(this.Sidecar, false); BaseUrl = Uri "http://sidecar.test/" }
            else None
        HasEncryptionKey = this.HasKey
        LoadDepots = fun () -> if this.RealLedger then Ledger.Persistence.loadDepots () else async.Return (List.ofSeq depots)
        LoadLedgerAccounts = fun () -> if this.RealLedger then Ledger.Persistence.loadAccounts () else async.Return []
        SetUpDepot = fun request ->
            this.SetUps.Add request
            if this.RealLedger then Ledger.CommandHandlers.setUpDepot request
            else
                let depot =
                    { Id = DepotId (Guid.NewGuid()); Bank = request.Bank; DepotNumber = request.DepotNumber
                      Name = request.Name; CatchAllAccountId = Ledger.Events.newLedgerAccountId () }
                depots.Add depot
                async.Return (Ok depot)
        RecordDepotHoldings = fun observation ->
            this.Recorded.Add observation
            match this.Record with
            | Some record -> record observation
            | None when this.RealLedger -> Ledger.CommandHandlers.recordDepotHoldings (TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin") observation
            | None -> async.Return (Ok { NewSecurities = []; Balances = []; Valuations = [] })
        Log = this.LogLines.Enqueue
        Now = fun () -> now
        LoginGate = this.Gate
    }
    /// Wählt ein eingerichtetes Depot der Consorsbank.
    member this.ChooseDepot(?number: string) : Depot =
        let request = { Bank = ConsorsBank; DepotNumber = defaultArg number listedNumber; Name = $"khyrs-{Guid.NewGuid()} Depot" }
        let depot = Expect.wantOk (this.Ports.SetUpDepot request |> run) "Depot eingerichtet"
        values[depotSettingKey] <- encodeChosenDepot depot.Id
        depot
    member this.MarkTanNeeded() = values[tanNeededSettingKey] <- "true"
    member this.Block(kind: LoginRejectionKind) : BankLoginBlock =
        let block = { Kind = kind; Codes = (if kind = WrongPassword then [ "9942" ] else [ "9800"; "9070" ]); RejectedAt = earlier }
        values[loginBlockSettingKey] <- encodeLoginBlock block
        block
    member this.View : ConsorsSettingsView =
        let ports = this.Ports
        readConsorsViewWith true ports.Log ports.GetSetting ports.LoadDepots ports.LoadLedgerAccounts |> run
    /// „TAN nötig“ und Sperre, wie die Karte sie sähe.
    member this.State : bool * LoginRejectionKind option =
        let view = this.View
        view.TanNeeded, view.LoginBlock |> Option.map (fun b -> b.Kind)
    member this.Test() = testConsorsConnectionWith this.Ports |> run
    member this.Connect(tan: string) = connectConsorsWithTanWith this.Ports tan |> run
    /// Der Consors-Teil eines Laufs über den Port des Abruflaufs.
    member this.Run(trigger: SyncTrigger) = (consorsFetchPortWith (fun () -> this.Ports)).Run trigger |> run

let private always (answer: HttpStatusCode * string) = Probe(fun _ -> answer)

/// Kontenliste und Bestand gelingen.
let private working () = Probe(fun path -> if path = "/v1/holdings" then holdingsOk else accountsOk)

let private body (calls: (string * string) list) = calls |> List.exactlyOne |> snd
let private pathsOf (probe: Probe) = probe.Calls |> List.map fst

/// Die Antwort, wie Fable.Remoting sie an den Client schreibt.
let private asJson (value: obj) =
    Newtonsoft.Json.JsonConvert.SerializeObject(value, Fable.Remoting.Json.FableJsonConverter())

let private entry (userId: string) (pin: string) : ConsorsCredentials = { UserId = userId; Pin = pin }

let private offer : DepotOffer = { Key = listedKey; Product = "Depot"; LedgerAccountName = None }

[<Tests>]
let credentialTests =
    testList "Consors: Zugangsdaten speichern" [
        testCase "Kennung und PIN liegen verschlüsselt, Leerzeichen der Kennung fallen weg" <| fun () ->
            let probe = working ()
            probe.Values.Clear()
            Expect.isOk (saveConsorsCredentialsWith probe.Ports (entry " 314159265 001 " pin) |> run) "gespeichert"
            Expect.equal probe.Values[userSettingKey] userId "ohne Leerzeichen"
            Expect.equal probe.Values[pinSettingKey] pin "PIN"
            Expect.isTrue probe.Encrypted[userSettingKey] "Kennung verschlüsselt"
            Expect.isTrue probe.Encrypted[pinSettingKey] "PIN verschlüsselt"
            Expect.isEmpty probe.Calls "Speichern fragt die Bank nicht"

        testCase "Ohne Verschlüsselungsschlüssel wird nichts gespeichert und das gemeldet" <| fun () ->
            let probe = working ()
            probe.Values.Clear()
            probe.HasKey <- false
            match saveConsorsCredentialsWith probe.Ports (entry userId pin) |> run with
            | Error (EncryptionFailed message) -> Expect.stringContains message "BUDGETBUDDY_ENCRYPTION_KEY" "Grund"
            | other -> failtestf "Ablehnung erwartet, war %A" other
            Expect.isEmpty probe.Values "nichts gespeichert"

        testCase "Eine ungültige Eingabe nennt alle Gründe ohne die Eingabe und speichert nichts" <| fun () ->
            for entered, expected in
                [ entry "" "", [ consorsUserIdMissingText; "Das Passwort hat mindestens 5 Zeichen." ]
                  entry "12345-001" "1234", [ consorsUserIdInvalidText; "Das Passwort hat mindestens 5 Zeichen." ]
                  entry "١٢٣٤٥" pin, [ consorsUserIdInvalidText ]
                  entry userId (String('9', 65)), [ "Das Passwort hat höchstens 64 Zeichen." ] ] do
                let probe = working ()
                probe.Values.Clear()
                Expect.equal
                    (saveConsorsCredentialsWith probe.Ports entered |> run)
                    (Error (ConsorsSettingsInvalid expected))
                    "alle Gründe"
                Expect.isEmpty probe.Values "nichts gespeichert"

        testCase "Neue Zugangsdaten verwerfen Sperre und „TAN nötig“, der nächste Versuch fragt die Bank" <| fun () ->
            for entered in [ entry "" "neue-pin-12345"; entry "271828182001" "" ] do
                let probe = always pinRejected
                Expect.isError (probe.Test()) "abgelehnt, auch im Gate gemerkt"
                probe.MarkTanNeeded()
                Expect.isOk (saveConsorsCredentialsWith probe.Ports entered |> run) "gespeichert"
                Expect.equal probe.State (false, None) "beide Zustände weg"
                probe.Test() |> ignore
                Expect.equal probe.Calls.Length 2 "ein neuer Aufruf"

        testCase "Speichern ohne neue Eingabe behält Zugangsdaten, Sperre und „TAN nötig“" <| fun () ->
            for entered in [ entry "" ""; entry userId "" ] do
                let probe = working ()
                probe.MarkTanNeeded()
                probe.Block WrongPassword |> ignore
                Expect.isOk (saveConsorsCredentialsWith probe.Ports entered |> run) "gespeichert"
                Expect.equal (probe.Values[userSettingKey], probe.Values[pinSettingKey]) (userId, pin) "Zugangsdaten behalten"
                Expect.equal probe.State (true, Some WrongPassword) "beide Zustände bleiben"

        testCase "Scheitert das Speichern, nennt weder Antwort noch Log den Text der Ausnahme" <| fun () ->
            let probe = working ()
            probe.FailingWrites <- Set.ofList [ pinSettingKey ]
            Expect.equal
                (saveConsorsCredentialsWith probe.Ports (entry userId pin) |> run)
                (Error (SettingsError.DatabaseError ("save_consors_credentials", storageFailedText)))
                "fester Satz"
            Expect.isFalse (probe.Log.Contains failureMessage) "nur der Typ im Log"
    ]

[<Tests>]
let connectionTests =
    testList "Consors: Verbindung testen ohne TAN" [
        testCase "Erfolg liefert die Depots mit den letzten vier Ziffern und merkt sich die Liste" <| fun () ->
            let probe = working ()
            Expect.equal (probe.Test()) (Ok (ConsorsConnected ([ offer ], HoldingsNotAsked))) "das Depot zur Auswahl"
            Expect.equal (pathsOf probe) [ "/v1/accounts" ] "ein Aufruf der Kontenliste"
            Expect.isFalse ((body probe.Calls).Contains "\"tan\"") "ohne TAN"
            Expect.isOk (saveConsorsDepotWith probe.Ports (Some { ChoiceKey = listedKey; ChoiceName = "Consors-Depot" }) |> run) "danach wählbar"

        testCase "Auch mit gewähltem Depot fragt der Test nur die Kontenliste" <| fun () ->
            let probe = working ()
            probe.ChooseDepot() |> ignore
            Expect.isOk (probe.Test()) "verbunden"
            Expect.equal (pathsOf probe) [ "/v1/accounts" ] "kein Bestand ohne TAN-Eingabe"

        testCase "Verlangt die Bank eine TAN, steht „TAN nötig“, der nächste Test fragt die Bank nicht" <| fun () ->
            let probe = always tanDemanded
            Expect.equal (probe.Test()) (Ok ConsorsTanNeeded) "TAN nötig"
            Expect.equal probe.State (true, None) "Zustand, keine Sperre"
            probe.Gate <- BankLoginGate()
            Expect.equal (probe.Test()) (Ok ConsorsTanNeeded) "auch nach einem Neustart"
            Expect.equal probe.Calls.Length 1 "ein Aufruf"

        testCase "Ohne Dienst oder ohne Zugangsdaten kein Aufruf" <| fun () ->
            let withoutSidecar = working ()
            withoutSidecar.HasSidecar <- false
            Expect.equal (withoutSidecar.Test()) (Error (ConsorsConnectionFailed sidecarNotConfiguredText)) "kein Dienst"
            for missing in [ userSettingKey; pinSettingKey ] do
                let probe = working ()
                probe.Values.TryRemove missing |> ignore
                Expect.equal (probe.Test()) (Error (NotConfigured "Consors-Zugangsdaten")) missing
                Expect.isEmpty probe.Calls $"{missing}: kein Aufruf"

        testCase "Eine 9942 sperrt, danach fragt weder der Test noch eine TAN die Bank" <| fun () ->
            let probe = always pinRejected
            let block = { Kind = WrongPassword; Codes = [ "9800"; "9942" ]; RejectedAt = now }
            Expect.equal (probe.Test()) (Error (ConsorsLoginRejected block)) "abgelehnt"
            Expect.equal probe.State (false, Some WrongPassword) "Sperre, kein „TAN nötig“"
            Expect.equal (probe.Test()) (Error (ConsorsLoginRejected block)) "gesperrt"
            Expect.equal (probe.Connect tan) (Error (ConsorsLoginRejected block)) "auch mit TAN"
            Expect.equal probe.Calls.Length 1 "ein Aufruf"

        testCase "Eine Sperre ohne 9942 hält den Test nicht auf, ein Erfolg hebt sie auf" <| fun () ->
            let probe = working ()
            probe.Block LoginRefused |> ignore
            Expect.isOk (probe.Test()) "verbunden"
            Expect.equal probe.State (false, None) "Sperre weg"

        // Bug aus dem Review zu banking-import-khyrs: beide Zustände blieben stehen, die Sperre ging in Karte und Lauf vor,
        // und ihr Satz („tippe auf Verbindung testen“) half nicht, weil der Test bei „TAN nötig“ die Bank nicht fragt.
        testCase "Verlangt die Bank nach einer Sperre ohne 9942 eine TAN, ersetzt „TAN nötig“ die Sperre" <| fun () ->
            let probe = always tanDemanded
            probe.ChooseDepot() |> ignore
            probe.Block LoginRefused |> ignore
            Expect.equal (probe.Test()) (Ok ConsorsTanNeeded) "TAN nötig"
            Expect.equal probe.State (true, None) "die alte Ablehnung ist überholt"
            Expect.equal (probe.Run Manual) (BankSkipped TanNeeded) "auch der Lauf nennt die TAN"

        testCase "Lässt sich die Sperre nicht speichern, verhindert die gemerkte Ablehnung den nächsten Aufruf" <| fun () ->
            let probe = always pinRejected
            probe.FailingWrites <- Set.ofList [ loginBlockSettingKey ]
            for _ in 1..2 do
                match probe.Test() with
                | Error (ConsorsLoginRejected { Kind = WrongPassword }) -> ()
                | other -> failtestf "9942-Ablehnung erwartet, war %A" other
            Expect.equal probe.Calls.Length 1 "ein Aufruf"

        testCase "Unerwartete Werte halten die Bank an: die Sperre wie eine 9942, „TAN nötig“ wie gesetzt" <| fun () ->
            let blocked = working ()
            blocked.Values[loginBlockSettingKey] <- "kein json"
            Expect.equal (blocked.Test()) (Error (ConsorsLoginRejected unreadableLoginBlock)) "gesperrt"
            let waiting = working ()
            waiting.Values[tanNeededSettingKey] <- "kein json"
            Expect.equal (waiting.Test()) (Ok ConsorsTanNeeded) "TAN nötig"
            Expect.isEmpty (blocked.Calls @ waiting.Calls) "kein Aufruf"

        testCase "Läuft schon ein Anmeldeversuch, kommt ein zweiter ohne Aufruf zurück" <| fun () ->
            let probe = working ()
            let reached = new ManualResetEventSlim(false)
            let release = new ManualResetEventSlim(false)
            probe.Sidecar.During <- fun () ->
                reached.Set()
                release.Wait hangLimit |> ignore
            let first = testConsorsConnectionWith probe.Ports |> Async.StartAsTask
            Expect.isTrue (reached.Wait hangLimit) "der erste läuft"
            Expect.equal (probe.Connect tan) (Error (ConsorsConnectionFailed loginBusyText)) "zweiter abgewiesen"
            Expect.equal (probe.ChooseDepot() |> ignore; probe.Run Manual) (BankRan (emptyFetchCounts, Some consorsBusyText)) "auch der Lauf"
            release.Set()
            Expect.isTrue (first.Wait hangLimit) "der erste endet"
            Expect.equal probe.Calls.Length 1 "ein Aufruf"
    ]

[<Tests>]
let tanTests =
    testList "Consors: mit TAN anmelden" [
        testCase "Ohne gewähltes Depot liefert der eine Aufruf die Depots und beendet „TAN nötig“" <| fun () ->
            let probe = working ()
            probe.MarkTanNeeded()
            Expect.equal (probe.Connect "271 828") (Ok (ConsorsConnected ([ offer ], HoldingsNotAsked))) "verbunden"
            Expect.equal (pathsOf probe) [ "/v1/accounts" ] "ein Aufruf"
            Expect.stringContains (body probe.Calls) $"\"tan\":\"{tan}\"" "mit der TAN ohne Leerzeichen"
            Expect.equal probe.State (false, None) "TAN nicht mehr nötig"

        testCase "Mit gewähltem Depot holt der eine Aufruf den Bestand, die Depots kommen aus der gespeicherten Liste" <| fun () ->
            let probe = working ()
            probe.Test() |> ignore
            let depot = probe.ChooseDepot()
            probe.MarkTanNeeded()
            let before = probe.Calls.Length
            match probe.Connect tan with
            | Ok (ConsorsConnected ([ { Key = key; LedgerAccountName = Some name } ], HoldingsRecorded)) ->
                Expect.equal (key, name) (listedKey, depot.Name) "das eingerichtete Depot"
            | other -> failtestf "verbunden mit Bestand erwartet, war %A" other
            let path, request = probe.Calls |> List.skip before |> List.exactlyOne
            Expect.equal path "/v1/holdings" "nur der Bestand, die TAN gilt für einen Aufruf"
            Expect.stringContains request $"\"tan\":\"{tan}\",\"depotNumber\":\"{listedNumber}\"" "TAN und Depot"
            Expect.equal (probe.Recorded |> Seq.map (fun o -> o.DepotId) |> List.ofSeq) [ depot.Id ] "Bestand für dieses Depot"
            Expect.equal probe.State (false, None) "TAN nicht mehr nötig"

        testCase "Eine abgelehnte TAN lässt „TAN nötig“ stehen, sperrt nicht und wird nicht wiederholt" <| fun () ->
            for withDepot in [ false; true ] do
                let probe = always tanRejected
                if withDepot then probe.ChooseDepot() |> ignore
                probe.MarkTanNeeded()
                Expect.equal (probe.Connect tan) (Ok ConsorsTanRejected) "abgelehnt"
                Expect.equal probe.State (true, None) "TAN nötig, keine Sperre"
                Expect.equal probe.Calls.Length 1 "genau ein Aufruf"
                Expect.isEmpty probe.Recorded "kein Bestand"

        testCase "Nach einer abgelehnten TAN geht die nächste mit genau einem weiteren Aufruf raus" <| fun () ->
            let answers = Collections.Concurrent.ConcurrentQueue [ tanRejected; accountsOk ]
            let probe = Probe(fun _ -> match answers.TryDequeue() with | true, answer -> answer | _ -> failtest "ein Aufruf zu viel")
            probe.MarkTanNeeded()
            Expect.equal (probe.Connect "111111") (Ok ConsorsTanRejected) "erste abgelehnt"
            Expect.isOk (probe.Connect "222222") "zweite angenommen"
            Expect.equal (probe.Calls |> List.map (fun (_, b) -> b.Contains "111111", b.Contains "222222")) [ true, false; false, true ] "je Eingabe ein Aufruf"
            Expect.equal probe.State (false, None) "TAN nicht mehr nötig"

        testCase "Eine abgelehnte PIN sperrt auch beim Anmelden mit TAN" <| fun () ->
            let probe = always pinRejected
            probe.MarkTanNeeded()
            match probe.Connect tan with
            | Error (ConsorsLoginRejected { Kind = WrongPassword }) -> ()
            | other -> failtestf "9942-Ablehnung erwartet, war %A" other
            Expect.equal probe.Calls.Length 1 "ein Aufruf"
            Expect.equal probe.State (false, Some WrongPassword) "die Sperre ersetzt „TAN nötig“"

        // Bug aus dem Review zu banking-import-khyrs, die andere Richtung.
        testCase "Lehnt die Bank die Anmeldung mit TAN ohne 9942 ab, ersetzt die Sperre „TAN nötig“, und der Verbindungstest fragt wieder" <| fun () ->
            let answers = Collections.Concurrent.ConcurrentQueue [ otherRejection; accountsOk ]
            let probe = Probe(fun _ -> match answers.TryDequeue() with | true, answer -> answer | _ -> failtest "ein Aufruf zu viel")
            probe.MarkTanNeeded()
            match probe.Connect tan with
            | Error (ConsorsLoginRejected { Kind = LoginRefused }) -> ()
            | other -> failtestf "Ablehnung ohne 9942 erwartet, war %A" other
            Expect.equal probe.State (false, Some LoginRefused) "nur die Sperre"
            Expect.isOk (probe.Test()) "der Test hilft, wie der Satz zur Sperre sagt"
            Expect.equal probe.State (false, None) "danach frei"

        testCase "Schickt die Bank kein Dokument, gilt die TAN als angenommen und der Bestand als nicht geliefert" <| fun () ->
            let probe = always noDocument
            probe.ChooseDepot() |> ignore
            probe.MarkTanNeeded()
            Expect.equal (probe.Connect tan) (Ok (ConsorsConnected ([], HoldingsFailed noDocumentText))) "eigener Satz"
            Expect.equal probe.State (false, None) "angemeldet"
            Expect.isEmpty probe.Recorded "kein leerer Bestand"

        // Bug aus dem Review zu banking-import-khyrs: das Lesen lag zwischen Antwort und Sperre. Scheiterte es, ging eine 9942
        // verloren, und dieselbe PIN wäre noch einmal rausgegangen.
        testCase "Lässt sich die gespeicherte Depotliste nicht lesen, geht weder PIN noch TAN raus" <| fun () ->
            let probe = always pinRejected
            probe.ChooseDepot() |> ignore
            probe.FailingReads <- Set.ofList [ knownDepotsSettingKey ]
            Expect.equal (probe.Connect tan) (Error (SettingsError.DatabaseError ("connect_consors", storageFailedText))) "fester Satz"
            Expect.isEmpty probe.Calls "kein Aufruf"

        // Bug aus dem Review zu banking-import-khyrs: die TAN war verbraucht, der Bestand verloren.
        testCase "Lässt sich „TAN nötig“ nach der Anmeldung nicht löschen, liegt der Bestand trotzdem im Kassenbuch" <| fun () ->
            let probe = always holdingsOk
            let depot = probe.ChooseDepot()
            probe.MarkTanNeeded()
            probe.FailingDeletes <- Set.ofList [ tanNeededSettingKey; loginBlockSettingKey ]
            Expect.equal (probe.Connect tan) (Ok (ConsorsConnected ([], HoldingsRecorded))) "verbunden mit Bestand"
            Expect.equal (probe.Recorded |> Seq.map (fun o -> o.DepotId) |> List.ofSeq) [ depot.Id ] "abgelegt"
            Expect.stringContains probe.Log "nicht gespeichert (Exception)" "der Grund steht im Log"
            Expect.isFalse (probe.Log.Contains failureMessage) "ohne Text der Ausnahme"

        testCase "Lässt sich „TAN nötig“ nicht speichern, bekommt Roman trotzdem die Antwort der Bank" <| fun () ->
            let probe = always tanDemanded
            probe.FailingWrites <- Set.ofList [ tanNeededSettingKey ]
            Expect.equal (probe.Test()) (Ok ConsorsTanNeeded) "TAN nötig"

        // Entscheidung nach dem Vorbild der ING (ADR 0102 Punkt 6): unklar heißt keine Sperre, keine Wiederholung.
        testCase "Ein unklarer Ausgang ändert weder „TAN nötig“ noch die Sperre" <| fun () ->
            for name, answer in unclearAnswers do
                let states : ((Probe -> unit) * (bool * LoginRejectionKind option)) list =
                    [ ignore, (false, None)
                      (fun p -> p.MarkTanNeeded()), (true, None)
                      (fun p -> p.Block LoginRefused |> ignore), (false, Some LoginRefused) ]
                for prepare, expected in states do
                    let probe = always answer
                    prepare probe
                    match probe.Connect tan with
                    | Error (ConsorsConnectionFailed _) -> ()
                    | other -> failtestf "%s: Fehler erwartet, war %A" name other
                    Expect.equal probe.State expected $"{name}: unverändert"
                    Expect.equal probe.Calls.Length 1 $"{name}: ein Aufruf"
            Expect.equal
                ((always noAnswer).Connect tan)
                (Error (ConsorsConnectionFailed "Die Consorsbank hat nicht rechtzeitig geantwortet. Ob die Anmeldung angekommen ist, ist unklar. BB versucht es nicht von selbst noch einmal."))
                "der Satz nennt die Unklarheit"

        testCase "Eine Eingabe, die keine TAN sein kann, bekommt einen eigenen Satz ohne die Eingabe und keinen Aufruf" <| fun () ->
            for entered in [ ""; "   "; null; "123"; "1234567890"; "12a456"; "１２３４５" ] do
                let probe = working ()
                probe.MarkTanNeeded()
                Expect.equal (probe.Connect entered) (Error (ConsorsSettingsInvalid [ "Die TAN besteht aus 4 bis 9 Ziffern." ])) $"„{entered}“"
                Expect.isEmpty probe.Calls "kein Aufruf"
                Expect.equal probe.State (true, None) "unverändert"
            for entered in [ "1234"; "123456789" ] do
                Expect.isOk ((working ()).Connect entered) $"{entered} geht raus"

        testCase "Lehnt die Bank nur den Depotabruf ab, ist die Anmeldung gelungen und „TAN nötig“ beendet" <| fun () ->
            for name, problem in
                [ "holdings-abgelehnt.json", "Depotbestand nicht abgerufen: Die Consorsbank hat den Auftrag abgelehnt (Code 9210)."
                  "holdings-depot-unbekannt.json", "Depotbestand nicht abgerufen: Die Consorsbank kennt das Depot unter diesen Zugangsdaten nicht." ] do
                let probe = always (HttpStatusCode.OK, contract name)
                probe.ChooseDepot() |> ignore
                probe.MarkTanNeeded()
                Expect.equal (probe.Connect tan) (Ok (ConsorsConnected ([], HoldingsFailed problem))) name
                Expect.equal probe.State (false, None) $"{name}: angemeldet"
                Expect.isEmpty probe.Recorded $"{name}: nichts ins Kassenbuch"

        testCase "Gilt die TAN, der Bestand landet aber nicht im Kassenbuch, sagt die Antwort das und „TAN nötig“ ist beendet" <| fun () ->
            let unreadable = HttpStatusCode.OK, """{"dialog":[],"order":[],"depotFound":true,"parts":["a2VpbiBNVDUzNQ=="]}"""
            let refuse : RecordDepotHoldings = fun _ -> async.Return (Error depotUnknownText)
            for answer, record, problem in
                [ unreadable, None, "Der Depotbestand der Consorsbank ist kein MT535-Dokument."
                  holdingsOk, Some refuse, "Der Depotbestand ließ sich nicht im Kassenbuch ablegen. Der Grund steht im Server-Log." ] do
                let probe = always answer
                probe.ChooseDepot() |> ignore
                probe.MarkTanNeeded()
                probe.Record <- record
                Expect.equal (probe.Connect tan) (Ok (ConsorsConnected ([], HoldingsFailed problem))) problem
                Expect.equal probe.State (false, None) $"{problem}: angemeldet"

        testCase "Nach keinem Ausgang stehen TAN, Kennung, PIN oder Depotnummer in Log oder Antwort, die TAN auch nicht in den Einstellungen" <| fun () ->
            let answers = [ accountsOk; holdingsOk; tanDemanded; tanRejected; pinRejected; otherRejection; noDocument; yield! unclearAnswers |> List.map snd ]
            let ways : (string * (Probe -> string)) list =
                [ "TAN ohne Depot", fun p -> asJson (p.Connect tan)
                  "TAN mit Depot", fun p -> p.ChooseDepot() |> ignore; asJson (p.Connect tan)
                  "Lauf", fun p -> p.ChooseDepot() |> ignore; asJson (p.Run Scheduled) ]
            for answer, (way, call) in List.allPairs answers ways do
                let probe = always answer
                let shown = call probe
                Expect.equal probe.Calls.Length 1 $"{way}: ein Aufruf"
                for KeyValue(key, value) in probe.Values do
                    Expect.isFalse (value.Contains tan) $"{way}: nicht gespeichert unter {key}"
                for secret in [ tan; userId; pin; listedNumber ] do
                    Expect.isFalse (probe.Log.Contains secret) $"{way}: nicht im Log"
                    Expect.isFalse (shown.Contains secret) $"{way}: nicht in der Antwort"
            // Zitiert der Dienst im Fehlerrumpf eine Kennung, erreicht sie den Client trotzdem nicht.
            let quoting = always (HttpStatusCode.InternalServerError, $"""{{"error":"{userId} {listedNumber}"}}""")
            quoting.ChooseDepot() |> ignore
            let shown = asJson (quoting.Connect tan) + asJson (quoting.Run Scheduled)
            for secret in [ userId; listedNumber ] do
                Expect.isFalse (shown.Contains secret) "nicht in der Antwort"
    ]

[<Tests>]
let runTests =
    testList "Consors: der Bestand im Abruflauf" [
        testCase "Ein gelungener Abruf fragt einmal ohne TAN und gibt den Bestand weiter" <| fun () ->
            let probe = working ()
            let depot = probe.ChooseDepot()
            Expect.equal (probe.Run Scheduled) (BankRan (emptyFetchCounts, None)) "ohne Problem, keine Buchungen"
            Expect.equal (pathsOf probe) [ "/v1/holdings" ] "ein Aufruf"
            Expect.isFalse ((body probe.Calls).Contains "\"tan\"") "ohne TAN"
            let observation = Seq.exactlyOne probe.Recorded
            Expect.equal (observation.DepotId, observation.ObservedAt, observation.Positions.Length) (depot.Id, now, 2) "der Bestand"

        // ADR 0126 Punkt 4 und 5: „Abrufen“ von Hand hebt anders als bei der ING auch eine Sperre ohne 9942 nicht auf.
        testCase "Bei „TAN nötig“ und bei jeder Sperre fragt weder der automatische Abruf noch „Abrufen“ die Bank" <| fun () ->
            for trigger in [ Manual; Scheduled ] do
                let waiting = working ()
                waiting.ChooseDepot() |> ignore
                waiting.MarkTanNeeded()
                Expect.equal (waiting.Run trigger) (BankSkipped TanNeeded) $"{trigger}: TAN nötig"
                Expect.equal waiting.State (true, None) $"{trigger}: der Zustand bleibt"
                Expect.isEmpty waiting.Calls $"{trigger}: kein Aufruf"
                for kind in [ WrongPassword; LoginRefused ] do
                    for tanNeeded in [ false; true ] do
                        let blocked = working ()
                        blocked.ChooseDepot() |> ignore
                        let block = blocked.Block kind
                        if tanNeeded then blocked.MarkTanNeeded()
                        Expect.equal (blocked.Run trigger) (BankSkipped (LoginBlocked (consorsLoginRejectedText block))) $"{trigger}, {kind}: gesperrt"
                        Expect.equal (snd blocked.State) (Some kind) $"{trigger}, {kind}: die Sperre bleibt"
                        Expect.isEmpty blocked.Calls $"{trigger}, {kind}: kein Aufruf"

        testCase "Verlangt die Bank im Lauf eine TAN, steht „TAN nötig“, weitere Läufe fragen sie nicht" <| fun () ->
            let probe = always tanDemanded
            probe.ChooseDepot() |> ignore
            for trigger in [ Scheduled; Scheduled; Manual ] do
                Expect.equal (probe.Run trigger) (BankSkipped TanNeeded) "TAN nötig, kein Problem"
            Expect.equal probe.State (true, None) "Zustand, keine Sperre"
            Expect.equal probe.Calls.Length 1 "ein Aufruf über drei Läufe"
            Expect.isEmpty probe.Recorded "kein Bestand"

        testCase "Eine Ablehnung der Anmeldung im Lauf sperrt, weitere Läufe fragen die Bank nicht" <| fun () ->
            for answer, kind in [ pinRejected, WrongPassword; otherRejection, LoginRefused ] do
                let probe = always answer
                probe.ChooseDepot() |> ignore
                match probe.Run Scheduled, probe.View.LoginBlock with
                | BankRan (_, Some problem), Some block ->
                    Expect.equal block.Kind kind "Art"
                    Expect.equal problem (consorsLoginRejectedText block) "Satz der Ablehnung"
                    Expect.equal (probe.Run Manual) (BankSkipped (LoginBlocked problem)) "danach gesperrt"
                | other -> failtestf "Ablehnung mit Sperre erwartet, war %A" other
                Expect.equal probe.Calls.Length 1 "ein Aufruf über zwei Läufe"

        testCase "Ein unklarer Ausgang ist ein Problem ohne Sperre und ohne „TAN nötig“, der nächste Lauf fragt wieder" <| fun () ->
            for name, answer in unclearAnswers do
                let probe = always answer
                probe.ChooseDepot() |> ignore
                for _ in 1..2 do
                    match probe.Run Scheduled with
                    | BankRan (counts, Some problem) ->
                        Expect.equal counts emptyFetchCounts $"{name}: nichts gebucht"
                        Expect.stringStarts problem "Depotbestand nicht abgerufen: " name
                    | other -> failtestf "%s: Problem erwartet, war %A" name other
                Expect.equal probe.State (false, None) $"{name}: kein Zustand"
                Expect.equal probe.Calls.Length 2 $"{name}: je Lauf ein Aufruf"
                Expect.isEmpty probe.Recorded $"{name}: kein Bestand"

        // Ein leerer Bestand setzte alle Papiere im Kassenbuch auf 0.
        testCase "Lehnt die Bank den Depotabruf ab, geht kein leerer Bestand ins Kassenbuch" <| fun () ->
            for name, problem in
                [ "holdings-abgelehnt.json", "Depotbestand nicht abgerufen: Die Consorsbank hat den Auftrag abgelehnt (Code 9210)."
                  "holdings-depot-unbekannt.json", "Depotbestand nicht abgerufen: Die Consorsbank kennt das Depot unter diesen Zugangsdaten nicht." ] do
                let probe = always (HttpStatusCode.OK, contract name)
                probe.ChooseDepot() |> ignore
                Expect.equal (probe.Run Manual) (BankRan (emptyFetchCounts, Some problem)) name
                Expect.isEmpty probe.Recorded $"{name}: kein Bestand"

        // Bug aus dem Review zu banking-import-khyrs: null Teile galten als leeres Depot. BB hätte den Bankstand jedes
        // Kontos auf 0 gesetzt und zum Monatswechsel den ganzen Depotwert abgebucht.
        testCase "Schickt die Bank kein Dokument, geht kein leerer Bestand ins Kassenbuch" <| fun () ->
            let probe = always noDocument
            probe.ChooseDepot() |> ignore
            Expect.equal (probe.Run Scheduled) (BankRan (emptyFetchCounts, Some noDocumentText)) "nicht geliefert"
            Expect.isEmpty probe.Recorded "kein Bestand"

        testCase "Ein unlesbares Dokument nennt die Consorsbank, nicht die ING" <| fun () ->
            let broken = """{"dialog":[],"order":[],"depotFound":true,"parts":["a2VpbiBNVDUzNQ=="]}"""
            let probe = always (HttpStatusCode.OK, broken)
            probe.ChooseDepot() |> ignore
            Expect.equal
                (probe.Run Manual)
                (BankRan (emptyFetchCounts, Some "Der Depotbestand der Consorsbank ist kein MT535-Dokument."))
                "die Bank des Dokuments"
            Expect.isFalse (probe.Log.Contains "ING") "auch im Log"

        testCase "Legt das Kassenbuch den Bestand nicht ab, steht der feste Satz da, ohne Inhalt" <| fun () ->
            let failures : (string * RecordDepotHoldings) list =
                [ "Ablehnung", fun _ -> async.Return (Error depotUnknownText)
                  "Ausnahme", fun _ -> async { return raise (InvalidOperationException "Papier XX0000000010 doppelt") } ]
            for name, record in failures do
                let probe = working ()
                probe.ChooseDepot() |> ignore
                probe.Record <- Some record
                Expect.equal
                    (probe.Run Manual)
                    (BankRan (emptyFetchCounts, Some (holdingsProblemText ImportBank.Consors HoldingsNotRecorded)))
                    name
                Expect.isFalse (probe.Log.Contains "XX0000000010") $"{name}: keine ISIN im Log"

        testCase "Eingerichtet ist Consors mit Dienst, Kennung, PIN und gewähltem Depot, sonst überspringt der Lauf es" <| fun () ->
            let isSetUp (probe: Probe) = (consorsFetchPortWith (fun () -> probe.Ports)).IsSetUp () |> run
            let complete = working ()
            complete.ChooseDepot() |> ignore
            Expect.isTrue (isSetUp complete) "alles da"
            let cases : (string * (Probe -> unit)) list =
                [ "ohne Dienst", fun p -> p.HasSidecar <- false
                  "ohne Kennung", fun p -> p.Values.TryRemove userSettingKey |> ignore
                  "ohne PIN", fun p -> p.Values.TryRemove pinSettingKey |> ignore
                  "ohne Depot", fun p -> p.Values.TryRemove depotSettingKey |> ignore ]
            for name, change in cases do
                let probe = working ()
                probe.ChooseDepot() |> ignore
                probe.MarkTanNeeded()
                change probe
                Expect.isFalse (isSetUp probe) name
                Expect.equal (probe.Run Manual) (BankSkipped NotSetUp) $"{name}: übersprungen, auch bei „TAN nötig“"
                Expect.isEmpty probe.Calls $"{name}: kein Aufruf"

        testCase "Ein Depot der ING unter „gewähltes Depot“ bekommt nie einen Bestand von Consors" <| fun () ->
            let probe = working ()
            let ing = Expect.wantOk (probe.Ports.SetUpDepot { Bank = IngBank; DepotNumber = listedNumber; Name = "ING" } |> run) "ING-Depot"
            probe.Values[depotSettingKey] <- encodeChosenDepot ing.Id
            Expect.equal (probe.Run Manual) (BankSkipped NotSetUp) "kein Consors-Depot"
            Expect.isEmpty probe.Calls "kein Aufruf"
            Expect.isNone probe.View.Depot "auch nicht in der Sicht"

        testCase "Lassen sich die Einstellungen nicht lesen, läuft Consors und endet mit festem Satz ohne Aufruf" <| fun () ->
            let probe = working ()
            probe.ChooseDepot() |> ignore
            probe.FailingReads <- Set.ofList [ pinSettingKey ]
            Expect.isTrue ((consorsFetchPortWith (fun () -> probe.Ports)).IsSetUp () |> run) "gilt als eingerichtet"
            let outcome, log = Tests.ServerLog.capture (fun () -> probe.Run Manual)
            Expect.equal outcome (BankRan (emptyFetchCounts, Some consorsFetchFailedText)) "fester Satz"
            Expect.isFalse ((probe.Log + log).Contains failureMessage) "kein Text der Ausnahme im Log"
            Expect.isEmpty probe.Calls "kein Aufruf"
    ]

/// Antwort von `/v1/accounts` mit einem Depot dieser Nummer.
let private accountsWith (number: string) = HttpStatusCode.OK, (contract "consors-accounts-ok.json").Replace(listedNumber, number)

/// Eine erfundene Depotnummer mit diesen letzten vier Ziffern, je Aufruf eine andere: die In-Memory-DB ist geteilt.
let private depotNumber (tail: string) = $"9{Random.Shared.Next(100000, 999999)}{tail}"

let private depotsWith (number: string) =
    Ledger.Persistence.loadDepots () |> run |> List.filter (fun d -> d.DepotNumber = number)

/// Was vor dem Aufruf gespeichert ist.
type private Before =
    | Nothing
    | TanSet
    /// Ein Wert, den BB so nie schreibt.
    | TanUnexpected
    | Refused
    | WrongPin
    | BlockUnreadable

type private Way =
    | TestConnection
    | TanWithoutDepot
    | TanWithDepot
    | ScheduledRun
    | ManualRun

type private Answer =
    | Delivers
    | DemandsTan
    | RejectsTan
    | RejectsPin
    | RejectsLogin
    | StaysUnclear

/// Aus ADR 0126 Punkt 4 und 5 samt Nachtrag abgeleitet: Geht ein Aufruf raus? Nach 9942 nie. Eine TAN sonst immer. Bei „TAN
/// nötig“ sonst nichts, bei einer Sperre ohne 9942 nur der Verbindungstest.
let private callExpected (before: Before) (way: Way) : bool =
    match before, way with
    | (WrongPin | BlockUnreadable), _ -> false
    | _, (TanWithoutDepot | TanWithDepot) -> true
    | (TanSet | TanUnexpected), _ -> false
    | Refused, TestConnection -> true
    | Refused, _ -> false
    | Nothing, _ -> true

/// „TAN nötig“ und Sperre danach: die Antwort der Bank ersetzt beide, ohne klare Antwort bleibt alles.
let private stateExpected (before: Before) (called: bool) (answer: Answer) : bool * LoginRejectionKind option =
    let unchanged =
        match before with
        | Nothing -> false, None
        | TanSet | TanUnexpected -> true, None
        | Refused -> false, Some LoginRefused
        | WrongPin | BlockUnreadable -> false, Some WrongPassword
    match called, answer with
    | false, _
    | true, StaysUnclear -> unchanged
    | true, Delivers -> false, None
    | true, (DemandsTan | RejectsTan) -> true, None
    | true, RejectsPin -> false, Some WrongPassword
    | true, RejectsLogin -> false, Some LoginRefused

[<Tests>]
let stateTests =
    testList "Consors: „TAN nötig“ und Sperre über alle Wege" [
        testCase "Jeder Zustand vorher mal jeder Weg mal jede Antwort: Aufruf und Zustand danach wie im ADR" <| fun () ->
            for before, way in
                List.allPairs
                    [ Nothing; TanSet; TanUnexpected; Refused; WrongPin; BlockUnreadable ]
                    [ TestConnection; TanWithoutDepot; TanWithDepot; ScheduledRun; ManualRun ] do
                for answer in [ Delivers; DemandsTan; RejectsTan; RejectsPin; RejectsLogin; StaysUnclear ] do
                    let label = $"{before} × {way} × {answer}"
                    let probe =
                        match answer with
                        | Delivers -> working ()
                        | DemandsTan -> always tanDemanded
                        | RejectsTan -> always tanRejected
                        | RejectsPin -> always pinRejected
                        | RejectsLogin -> always otherRejection
                        | StaysUnclear -> always noAnswer
                    match before with
                    | Nothing -> ()
                    | TanSet -> probe.MarkTanNeeded()
                    | TanUnexpected -> probe.Values[tanNeededSettingKey] <- "kein json"
                    | Refused -> probe.Block LoginRefused |> ignore
                    | WrongPin -> probe.Block WrongPassword |> ignore
                    | BlockUnreadable -> probe.Values[loginBlockSettingKey] <- "kein json"
                    match way with
                    | TestConnection -> probe.Test() |> ignore
                    | TanWithoutDepot -> probe.Connect tan |> ignore
                    | TanWithDepot ->
                        probe.ChooseDepot() |> ignore
                        probe.Connect tan |> ignore
                    | ScheduledRun
                    | ManualRun ->
                        probe.ChooseDepot() |> ignore
                        probe.Run (if way = ManualRun then Manual else Scheduled) |> ignore
                    let called = callExpected before way
                    Expect.equal probe.Calls.Length (if called then 1 else 0) $"{label}: Aufruf"
                    Expect.equal probe.State (stateExpected before called answer) $"{label}: Zustand danach"

        // Roman, 2026-12-02, wie bei der ING: sonst schickte jeder automatische Lauf dieselbe abgelehnte PIN.
        testCase "Scheitert das Speichern der Sperre, fragt auch der nächste Lauf die Bank nicht, bis neue Zugangsdaten gespeichert sind" <| fun () ->
            for trigger in [ Scheduled; Manual ] do
                let probe = always pinRejected
                probe.ChooseDepot() |> ignore
                probe.FailingWrites <- Set.ofList [ loginBlockSettingKey ]
                probe.Run Scheduled |> ignore
                Expect.isNone probe.View.LoginBlock $"{trigger}: nicht gespeichert"
                match probe.Run trigger with
                | BankSkipped (LoginBlocked _) -> ()
                | other -> failtestf "%A: gesperrt erwartet, war %A" trigger other
                Expect.equal probe.Calls.Length 1 $"{trigger}: kein zweiter Aufruf"
                Expect.isOk (saveConsorsCredentialsWith probe.Ports (entry "" "neue-pin-4242") |> run) "neue PIN"
                probe.Run trigger |> ignore
                Expect.equal probe.Calls.Length 2 $"{trigger}: mit der neuen PIN gefragt"

        // Die festen Sätze an den Client verweisen auf dieses Log.
        testCase "Der Grund steht im Server-Log: Endpunkt mit Codes oder der Typ der Ausnahme" <| fun () ->
            for answer, line in
                [ tanDemanded, "Consors: TAN nötig bei /v1/holdings"
                  tanRejected, "Consors: TAN abgelehnt bei /v1/holdings, Codes 9050, 9941"
                  pinRejected, "Consors: Anmeldung abgelehnt bei /v1/holdings, Codes 9800, 9942"
                  (HttpStatusCode.InternalServerError, contract "error-500.json"), "Consors: FinTS-Dienst meldet bei /v1/holdings HTTP 500, Fehler internal" ] do
                let probe = always answer
                probe.ChooseDepot() |> ignore
                probe.Connect tan |> ignore
                Expect.contains (List.ofSeq probe.LogLines) line line
            let unsaved = working ()
            unsaved.FailingWrites <- Set.ofList [ pinSettingKey ]
            Expect.isError (saveConsorsCredentialsWith unsaved.Ports (entry userId pin) |> run) "nicht gespeichert"
            Expect.contains (List.ofSeq unsaved.LogLines) "Consors: save_consors_credentials fehlgeschlagen (Exception)" "Speichern"
            let aborted = working ()
            aborted.ChooseDepot() |> ignore
            aborted.FailingReads <- Set.ofList [ pinSettingKey ]
            let _, log = Tests.ServerLog.capture (fun () -> aborted.Run Manual)
            Expect.stringContains log "Consors-Abruf abgebrochen: Exception" "abgebrochener Lauf"

        testCase "Der Satz zur Ablehnung nennt die Consorsbank, ihre Codes und was hilft" <| fun () ->
            let text kind codes = consorsLoginRejectedText { Kind = kind; Codes = codes; RejectedAt = now }
            Expect.equal
                (text WrongPassword [ "9942" ])
                "Die Consorsbank hat das Passwort abgelehnt (Code 9942). Trag das Passwort fürs Online-Banking neu ein und speichere es. Bis dahin fragt BB die Consorsbank nicht an, damit kein weiterer Fehlversuch den Zugang sperrt."
                "Passwort"
            Expect.equal
                (text LoginRefused [ "9800"; "9070" ])
                "Die Consorsbank hat die Anmeldung abgelehnt (Code 9800, 9070). Prüfe den Zugang im Online-Banking und tippe danach in den Einstellungen auf „Verbindung testen“. Bis dahin ruft BB das Depot nicht ab."
                "andere Ablehnung"

        testCase "„Depot speichern“ scheitert im Kassenbuch oder beim Schreiben: nichts gewählt, das nächste Speichern übernimmt das Depot" <| fun () ->
            let probe = working ()
            probe.Test() |> ignore
            let choice = Some { ChoiceKey = listedKey; ChoiceName = "Consors-Depot" }
            let refusing = { probe.Ports with SetUpDepot = fun _ -> async.Return (Error [ "Kassenbuch gesperrt." ]) }
            Expect.equal
                (saveConsorsDepotWith refusing choice |> run)
                (Error (ConsorsSettingsInvalid [ $"Depot …{listedKey}: Kassenbuch gesperrt." ]))
                "Meldung am Depot"
            probe.FailingWrites <- Set.ofList [ depotSettingKey ]
            Expect.equal
                (saveConsorsDepotWith probe.Ports choice |> run)
                (Error (SettingsError.DatabaseError ("save_consors_depot", storageFailedText)))
                "fester Satz"
            Expect.isNone probe.View.Depot "nichts gewählt"
            probe.FailingWrites <- Set.empty
            Expect.equal (saveConsorsDepotWith probe.Ports choice |> run) (Ok ()) "zweites Speichern"
            Expect.equal probe.SetUps.Count 1 "einmal eingerichtet"
            Expect.isSome probe.View.Depot "gewählt"
    ]

[<Tests>]
let ledgerTests =
    // Das Schema je Fall in der Closure (infra-sdad8).
    let testCase name body =
        testCase name (fun () ->
            Ledger.Persistence.initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            body ())
    let ledgerProbe (number: string) =
        let probe = Probe(fun path -> if path = "/v1/holdings" then holdingsOk else accountsWith number)
        probe.RealLedger <- true
        probe
    let choose (probe: Probe) (name: string) =
        saveConsorsDepotWith probe.Ports (Some { ChoiceKey = "4321"; ChoiceName = name }) |> run
    // Geteilt: die In-Memory-DB (Kassenbuch mit Depots, Bestand, Bankstand); Depotnummern und Namen je Fall eindeutig.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Consors: Depot wählen und Bestand im Kassenbuch" [
        testCase "Ein neues Depot bekommt ein Wertpapierkonto außerhalb des Budgets, die Sicht zeigt es ohne Depotnummer" <| fun () ->
            let number = depotNumber "4321"
            let name = $"khyrs-{Guid.NewGuid()} Consors-Depot"
            let probe = ledgerProbe number
            let answer = probe.Test()
            Expect.equal answer (Ok (ConsorsConnected ([ { Key = "4321"; Product = "Depot"; LedgerAccountName = None } ], HoldingsNotAsked))) "zur Auswahl"
            Expect.equal (choose probe name) (Ok ()) "gespeichert"
            let depot = depotsWith number |> List.exactlyOne
            Expect.equal (depot.Bank, depot.Name) (ConsorsBank, name) "Depot der Consorsbank"
            let account = Ledger.Persistence.loadAccounts () |> run |> List.find (fun a -> a.Id = depot.CatchAllAccountId)
            Expect.equal (account.Kind, account.BudgetAxis) (Ledger.Domain.SecuritiesAccount, Ledger.Domain.OutsideBudget) "außerhalb des Budgets"
            Expect.equal probe.View.Depot (Some { DepotLabel = "Depot"; DepotKey = "4321"; DepotAccountName = name }) "gewählt"
            // Der Fall mit Depotnummer in Settings und Kassenbuch: keine Antwort trägt sie.
            for answer in [ asJson answer; asJson (probe.Test()); asJson (probe.Connect tan); asJson probe.View; asJson (choose probe name) ] do
                for secret in [ number; userId; pin; tan ] do
                    Expect.isFalse (answer.Contains secret) "kein Geheimnis und keine Depotnummer an den Client"
            Expect.isFalse (probe.Log.Contains number) "auch nicht im Log"

        testCase "Verbindungstest und Einstellungen nennen das Konto im Kassenbuch, nicht das Depot, und keine Depotnummer" <| fun () ->
            let number = depotNumber "4321"
            let probe = ledgerProbe number
            probe.Test() |> ignore
            Expect.equal (choose probe $"khyrs-{Guid.NewGuid()} Depot") (Ok ()) "gewählt"
            let depot = depotsWith number |> List.exactlyOne
            let account = Ledger.Persistence.loadAccounts () |> run |> List.find (fun a -> a.Id = depot.CatchAllAccountId)
            let renamed = $"khyrs-{Guid.NewGuid()} Konto"
            Ledger.Persistence.saveAccount { account with Name = renamed } |> run
            match probe.Test() with
            | Ok (ConsorsConnected ([ offered ], _)) -> Expect.equal offered.LedgerAccountName (Some renamed) "Verbindungstest"
            | other -> failtestf "ein Depot erwartet, war %A" other
            let settings = Server.Api.readSettingsForClient probe.Ports.GetSetting |> run
            let consors = Expect.wantSome settings.Consors "Consors-Sicht"
            Expect.equal consors.Depot (Some { DepotLabel = "Depot"; DepotKey = "4321"; DepotAccountName = renamed }) "getSettings"
            Expect.isFalse ((asJson settings).Contains number) "keine Depotnummer"

        testCase "Dieselbe Depotnummer bei ING und Consors sind zwei Depots, der Bestand geht nur an das der Bank" <| fun () ->
            let number = depotNumber "4321"
            let ing =
                Expect.wantOk
                    (Ledger.CommandHandlers.setUpDepot { Bank = IngBank; DepotNumber = number; Name = $"khyrs-{Guid.NewGuid()} ING" } |> run)
                    "ING-Depot"
            let probe = ledgerProbe number
            match probe.Test() with
            | Ok (ConsorsConnected ([ { LedgerAccountName = None } ], _)) -> ()
            | other -> failtestf "bei Consors noch ohne Konto erwartet, war %A" other
            Expect.equal (choose probe $"khyrs-{Guid.NewGuid()} Consors") (Ok ()) "gespeichert"
            Expect.equal (depotsWith number |> List.map (fun d -> d.Bank) |> List.sort) [ IngBank; ConsorsBank ] "zwei Depots"
            Expect.equal (probe.Run Manual) (BankRan (emptyFetchCounts, None)) "abgerufen"
            let snapshots (depot: Depot) = Ledger.Persistence.loadDepotSnapshots depot.Id |> run |> List.length
            let consors = depotsWith number |> List.find (fun d -> d.Bank = ConsorsBank)
            Expect.equal (snapshots consors, snapshots ing) (1, 0) "nur das Depot der Consorsbank"

        testCase "Ein schon eingerichtetes Depot der Consorsbank wird übernommen, Abwählen lässt es im Kassenbuch" <| fun () ->
            let number = depotNumber "4321"
            let probe = ledgerProbe number
            probe.Test() |> ignore
            Expect.equal (choose probe $"khyrs-{Guid.NewGuid()} Depot") (Ok ()) "gewählt"
            Expect.equal (saveConsorsDepotWith probe.Ports None |> run) (Ok ()) "abgewählt"
            Expect.isNone probe.View.Depot "keins gewählt"
            Expect.equal (choose probe "") (Ok ()) "wieder gewählt, ohne Namen"
            Expect.equal probe.SetUps.Count 1 "einmal eingerichtet"
            Expect.isSome probe.View.Depot "dasselbe Depot"

        testCase "Unbekanntes und mehrdeutiges Depot, fehlender und vergebener Name werden abgelehnt, nichts wird gewählt" <| fun () ->
            let number = depotNumber "4321"
            let probe = ledgerProbe number
            let unknown = "Depot …4321: das Depot steht nicht in der Kontenliste der Consorsbank. Erst „Verbindung testen“, dann wählen."
            Expect.equal (choose probe "Depot") (Error (ConsorsSettingsInvalid [ unknown ])) "ohne Verbindungstest"
            probe.Test() |> ignore
            let taken = $"khyrs-{Guid.NewGuid()}"
            Expect.isOk (Ledger.CommandHandlers.setUpDepot { Bank = IngBank; DepotNumber = depotNumber "0000"; Name = taken } |> run) "Name vergeben"
            Expect.equal (choose probe " ") (Error (ConsorsSettingsInvalid [ "Depot …4321: Kein Name für das Depot angegeben." ])) "ohne Namen"
            Expect.equal (choose probe taken) (Error (ConsorsSettingsInvalid [ "Depot …4321: Ein Konto mit diesem Namen gibt es schon." ])) "vergeben"
            let twin = $"8{number.Substring 1}"
            probe.Values[knownDepotsSettingKey] <-
                encodeKnownDepots [ for listed in [ number; twin ] -> { ListedNumber = listed; ListedProduct = "Depot" } ]
            Expect.equal
                (choose probe "Depot")
                (Error (ConsorsSettingsInvalid [ "Depot …4321: mehr als ein Depot der Consorsbank endet auf diese Ziffern, BB kann es nicht zuordnen." ]))
                "zwei Depots mit denselben letzten vier Ziffern"
            Expect.isNone probe.View.Depot "nichts gewählt"
            Expect.isEmpty probe.SetUps "nichts eingerichtet"

        testCase "Der Bestand liegt je Tag im Kassenbuch, das Auffangkonto trägt die Summe als Bankstand, bewertet wird einmal im Monat" <| fun () ->
            let number = depotNumber "4321"
            let probe = ledgerProbe number
            probe.Test() |> ignore
            Expect.equal (choose probe $"khyrs-{Guid.NewGuid()} Depot") (Ok ()) "gewählt"
            let depot = depotsWith number |> List.exactlyOne
            Expect.equal (probe.Run Scheduled) (BankRan (emptyFetchCounts, None)) "abgerufen"
            let balance = Expect.wantSome (Ledger.Persistence.loadBankBalances () |> run |> Map.tryFind depot.CatchAllAccountId) "Bankstand"
            Expect.equal balance.Amount { Amount = 1545.96m; Currency = "EUR" } "Summe der Positionswerte aus holdings-ok.json"
            for isin in [ "XX0000000010"; "XX0000000028" ] do
                Expect.isOk (Ledger.CommandHandlers.classifySecurity { DepotId = depot.Id; Isin = isin; Choice = KeepAsWealth } |> run) isin
            let valuations () =
                Ledger.Persistence.loadAccountHistory depot.CatchAllAccountId
                |> run
                |> snd
                |> List.filter (fun (_, event) -> match event.Body with Ledger.Events.ValuationRecorded _ -> true | _ -> false)
                |> List.length
            Expect.equal (valuations ()) 0 "neue Papiere zählen erst nach dem Einordnen"
            probe.Run Scheduled |> ignore
            probe.Run Manual |> ignore
            Expect.equal (valuations ()) 1 "eine Bewertung im Monat"
            Expect.equal (Ledger.Persistence.loadDepotSnapshots depot.Id |> run |> List.length) 1 "ein Bestand je Tag"

        testCase "Ein Dokument ohne Position ist ein leeres Depot: kein Papier, Bankstand 0" <| fun () ->
            let answer = ref holdingsOk
            let probe = Probe(fun _ -> answer.Value)
            probe.RealLedger <- true
            let depot = probe.ChooseDepot(depotNumber "4321")
            probe.Run Scheduled |> ignore
            answer.Value <- noPosition
            Expect.equal (probe.Run Scheduled) (BankRan (emptyFetchCounts, None)) "kein Problem"
            Expect.isEmpty (Ledger.Persistence.loadDepotSnapshots depot.Id |> run |> List.exactlyOne).Observation.Positions "keine Position"
            let balance = Expect.wantSome (Ledger.Persistence.loadBankBalances () |> run |> Map.tryFind depot.CatchAllAccountId) "Bankstand"
            Expect.equal balance.Amount { Amount = 0m; Currency = "EUR" } "Bankstand 0"
    ]
