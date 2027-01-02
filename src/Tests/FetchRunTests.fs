module FetchRunTests

// Ein Abruflauf für alle Banken (banking-import-t7adz, ADR 0103): „Abrufen“ und der automatische Abruf fragen erst die
// ING (Girokonto, dann Extra-Konto), dann Consors (ADR 0126), dann Comdirect, unter einem Gate, eine Sitzung mit Zahlen je
// Bank. Die ING läuft über den echten Weg `ingFetchPortWith` → `runIngFetchWith` mit einem gefälschten FinTS-Dienst,
// Consors (dessen Teil `ConsorsDepotTests` prüft) und Comdirect über einen Fake-Port, je Konto ein Fake-Ziel, das Kassenbuch ist die In-Memory-SQLite mit dem echten `pushBankImports`. Kein
// Testfall erreicht ING oder Comdirect. Erfundene Namen, Test-IBANs, je Testfall eigene Verwendungszwecke.

open System
open System.Globalization
open System.IO
open System.Net
open System.Net.Http
open System.Threading
open System.Threading.Tasks
open Expecto
open Shared.Domain
open Server.ComdirectClient
open Server.BankPort
open Server.BankImport
open Server.Ing.FintsSidecarClient
open Server.Ing.FintsSettings
open Server.Ing.IngSettings
open Server.Ing.IngImport

do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

let private run (work: Async<'T>) = Async.RunSynchronously work

let private repoRoot =
    Directory.GetParent(Directory.GetParent(__SOURCE_DIRECTORY__).FullName).FullName

let private contract (name: string) =
    File.ReadAllText(Path.Combine(repoRoot, "fints-sidecar", "contract", name))

let private userId = "ing-kennung-4711"
let private pin = "ing-geheime-pin-0815"
let private giroIban = "DE02120300000000202051"
let private extraIban = "DE02100100109307118603"
let private now = DateTime(2026, 12, 5, 8, 0, 0, DateTimeKind.Utc)
let private today = DateTime(2026, 12, 5)
let private startDate = DateTime(2026, 12, 1)
let private hangLimit = TimeSpan.FromSeconds 30.0

// ============================================
// FinTS-Dienst
// ============================================

let private isoDay (day: DateTime) = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)

/// Ein CAMT-Dokument mit einer Lastschrift je Verwendungszweck am 3.12.
let private camtOf (iban: string) (purposes: string list) =
    let entry (purpose: string) =
        $"""<Ntry><Amt Ccy="EUR">12.34</Amt><CdtDbtInd>DBIT</CdtDbtInd><Sts>BOOK</Sts><BookgDt><Dt>{isoDay (DateTime(2026, 12, 3))}</Dt></BookgDt><ValDt><Dt>{isoDay (DateTime(2026, 12, 3))}</Dt></ValDt><NtryDtls><TxDtls><RltdPties><Cdtr><Nm>Beispielmarkt</Nm></Cdtr></RltdPties><RmtInf><Ustrd>{purpose}</Ustrd></RmtInf></TxDtls></NtryDtls></Ntry>"""
    let entries = purposes |> List.map entry |> String.concat ""
    $"""<?xml version="1.0" encoding="UTF-8"?><Document xmlns="urn:iso:std:iso:20022:tech:xsd:camt.052.001.02"><BkToCstmrAcctRpt><GrpHdr><MsgId>BEISPIEL</MsgId></GrpHdr><Rpt><Id>BEISPIEL-RPT</Id><Acct><Id><IBAN>{iban}</IBAN></Id></Acct>{entries}</Rpt></BkToCstmrAcctRpt></Document>"""

/// Eine 200-Antwort von `/v1/statements` mit einem Dokument.
let private okFor (iban: string) (purposes: string list) =
    let doc = Convert.ToBase64String(Text.Encoding.UTF8.GetBytes(camtOf iban purposes))
    HttpStatusCode.OK,
    $"""{{"dialog":[{{"code":"0020","text":"Angemeldet.","stage":"init"}},{{"code":"0100","text":"Dialog beendet.","stage":"end"}}],"order":[{{"code":"0020","text":"Beispiel"}}],"accountFound":true,"documents":["{doc}"]}}"""

let private ibanPattern = Text.RegularExpressions.Regex("\"iban\":\"([A-Z0-9]+)\"")

/// Der FinTS-Dienst: `respond` bekommt die IBAN der Anfrage. Jede Anfrage an `/v1/statements` steht in `calls` als
/// „ING <IBAN>“; `During` läuft während der Anfrage.
type private FakeSidecar(calls: Collections.Concurrent.ConcurrentQueue<string>, respond: string -> HttpStatusCode * string) =
    inherit HttpMessageHandler()
    let mutable active = 0
    let mutable maxActive = 0
    member val During : unit -> unit = ignore with get, set
    member _.MaxActive = Volatile.Read(&maxActive)
    override this.SendAsync(request, _) =
        let body = request.Content.ReadAsStringAsync().Result
        let iban = ibanPattern.Match body |> fun m -> if m.Success then m.Groups[1].Value else ""
        if request.RequestUri.AbsolutePath = "/v1/statements" then calls.Enqueue $"ING {iban}"
        let running = Interlocked.Increment(&active)
        lock this (fun () -> maxActive <- max maxActive running)
        try
            this.During ()
            let status, answer = respond iban
            Task.FromResult(new HttpResponseMessage(status, Content = new StringContent(answer)))
        finally
            Interlocked.Decrement(&active) |> ignore

// ============================================
// Comdirect und Ziele
// ============================================

let private challenge : Challenge = { Id = "challenge-kuenstlich"; Type = "P_TAN_PUSH" }

/// Der Comdirect-Port ohne Zustandsautomat: verbunden oder nicht, ein Abruf liefert `FetchAnswer`. Jeder Abruf steht
/// in `calls` als „Comdirect“.
type private ComdirectFake(calls: Collections.Concurrent.ConcurrentQueue<string>) =
    let mutable challenges = 0
    member val Connected = true with get, set
    member val FetchAnswer : ComdirectResult<BankTransaction list> = Ok [] with get, set
    /// Ein Fehler beim Start der Challenge statt der Challenge.
    member val StartAuthError : ComdirectError option = None with get, set
    /// Läuft während des Abrufs, vor der Antwort.
    member val DuringFetch : unit -> unit = ignore with get, set
    /// Läuft während `CompleteAuth`, vor der Antwort.
    member val DuringCompleteAuth : unit -> unit = ignore with get, set
    member _.Challenges = Volatile.Read(&challenges)
    member this.Port : BankPort =
        { Resume = fun () -> async.Return ()
          Status = fun () -> if this.Connected then BankReady else BankAuthRequired
          StartAuth = fun stillWanted _ -> async {
              Interlocked.Increment(&challenges) |> ignore
              match this.StartAuthError with
              | Some error -> return Error error
              | None -> return Ok (if stillWanted () then Some challenge else None) }
          CompleteAuth = fun () -> async {
              this.DuringCompleteAuth ()
              this.Connected <- true
              return Ok () }
          FetchTransactions = fun _ _ _ -> async {
              calls.Enqueue "Comdirect"
              this.DuringFetch ()
              return this.FetchAnswer }
          // Der Bankstand (ADR 0114) prüft `BankImportTests`; hier kennt die Bank das Importkonto nicht.
          FetchBalances = fun () -> async.Return (Ok [])
          DescribeError = fun error -> $"Bankfehler: %A{error}" }

/// Ein Ziel mit eigenem Kassenbuch-Konto.
type private TargetProbe() =
    member val Ledger = Ledger.Events.newLedgerAccountId ()
    member this.Target (_: YnabAccountId) : ImportTarget =
        { Name = "Testziel"
          Resolve = fun () -> async.Return (Ok { LedgerAccountId = this.Ledger }) }
    /// Die Buchungen im Kassenbuch-Konto dieses Ziels.
    member this.BookedCount = Ledger.Persistence.loadEntriesForAccount this.Ledger |> Async.RunSynchronously |> List.length

/// Sitzung im Speicher, wie `SyncSessionManager`. Der echte Manager ist global, Expecto läuft parallel.
type private SessionsProbe() =
    let mutable current : SyncSession option = None
    member val Started = ResizeArray<SyncSession>()
    member val Changed = ResizeArray<SyncSession>()
    member _.Current = current
    member this.Build() : SyncSessions =
        let update f = current <- current |> Option.map f
        { Current = fun () -> current
          StartNew = fun () ->
              let session =
                  { Id = SyncSessionId (Guid.NewGuid()); StartedAt = now; CompletedAt = None; Status = AwaitingBankAuth
                    Trigger = Manual; Counts = emptyFetchCounts; Banks = [] }
              current <- Some session
              session
          SetStatus = fun status -> update (fun s -> { s with Status = status })
          Fail = fun message -> update (fun s -> { s with Status = Failed message; CompletedAt = Some now })
          AddBank = fun bank ->
              update (fun s ->
                  let banks = s.Banks @ [ bank ]
                  { s with Banks = banks; Counts = totalCounts banks })
          Complete = fun () -> update (fun s -> { s with Status = Completed; CompletedAt = Some now })
          ValidateAwaitingTan = fun sessionId ->
              match current with
              | Some session when session.Id = sessionId && session.Status = AwaitingTan -> Ok ()
              | _ -> Error (SyncError.InvalidSessionState ("AwaitingTan", "anders"))
          Clear = fun () -> current <- None
          RecordStarted = fun session -> async { lock this.Started (fun () -> this.Started.Add session) }
          RecordChanged = fun session -> async { lock this.Changed (fun () -> this.Changed.Add session) } }

let private importAccount (iban: string) (kind: IngAccountKind) : IngImportAccount =
    { Iban = iban
      Label = (match kind with IngGiro -> "Girokonto" | IngExtra -> "Extra-Konto")
      Kind = kind
      YnabAccountId = YnabAccountId (Guid.NewGuid())
      StartDate = startDate }

let private comdirectSettings : ComdirectSettings =
    { ClientId = "kuenstliche-id"; ClientSecret = "kuenstliches-secret"; Username = "kuenstlich"; Password = "kuenstlich"
      AccountId = Some "konto-kuenstlich" }

let private comdirectTransaction (reference: string) : BankTransaction =
    { Id = TransactionId reference
      BookingDate = DateTime(2026, 12, 3)
      Amount = { Amount = -7.50m; Currency = "EUR" }
      Payee = Some "Beispielbäcker"
      Memo = "Karte"
      Reference = reference
      RawData = "" }

/// Beide Banken eines Laufs. `IngAccounts` und `IngAnswer` bestimmen die ING, `Comdirect` und `ComdirectSettings`
/// Comdirect. `Calls` hält die Reihenfolge der Bankaufrufe fest.
type private Lauf(ingAccounts: IngImportAccount list) =
    let values = Collections.Concurrent.ConcurrentDictionary<string, string>()
    do
        values[userSettingKey] <- userId
        values[pinSettingKey] <- pin
        values[importAccountsSettingKey] <- encodeImportAccounts ingAccounts
    let calls = Collections.Concurrent.ConcurrentQueue<string>()
    let targets = Collections.Concurrent.ConcurrentDictionary<YnabAccountId, TargetProbe>()
    let targetOf (account: YnabAccountId) = targets.GetOrAdd(account, fun _ -> TargetProbe())
    let comdirectYnab = YnabAccountId (Guid.NewGuid())
    member val IngAnswer : string -> HttpStatusCode * string = (fun iban -> okFor iban []) with get, set
    member val Comdirect = ComdirectFake(calls)
    member val ComdirectSettings : ComdirectSettings option = Some comdirectSettings with get, set
    member val Sessions = SessionsProbe()
    member val LogLines = Collections.Concurrent.ConcurrentQueue<string>()
    member val Gate = new SemaphoreSlim(1, 1)
    member val LoginGate = BankLoginGate()
    /// Was der Consors-Teil ergibt, `None`: nicht eingerichtet. Jede Frage an ihn steht in `Calls` als „Consors“.
    member val ConsorsOutcome : BankOutcome option = None with get, set
    /// Läuft während des Consors-Teils.
    member val DuringConsors : unit -> unit = ignore with get, set
    member private this.Consors : FintsFetchPort =
        { IsSetUp = fun () -> async { return this.ConsorsOutcome.IsSome }
          Run = fun _ -> async {
              match this.ConsorsOutcome with
              | None -> return BankSkipped NotSetUp
              | Some outcome ->
                  calls.Enqueue "Consors"
                  this.DuringConsors ()
                  return outcome } }
    member val Sidecar : FakeSidecar option = None with get, set
    member _.Values = values
    member _.Calls = List.ofSeq calls
    member _.IngTarget (account: IngImportAccount) = targetOf account.YnabAccountId
    member _.ComdirectTarget = targetOf comdirectYnab
    member this.RemoveIngCredentials () =
        values.TryRemove userSettingKey |> ignore
        values.TryRemove pinSettingKey |> ignore
    member this.Build() : ImportPorts =
        Ledger.Persistence.initializeLedgerSchema ()
        let sidecar = new FakeSidecar(calls, fun iban -> this.IngAnswer iban)
        this.Sidecar <- Some sidecar
        let settingsPorts : IngSettingsPorts =
            { GetSetting = fun key -> async { return (match values.TryGetValue key with | true, v -> Some v | _ -> None) }
              SetSetting = fun key value _ -> async { values[key] <- value }
              SetPlainSettings = fun pairs -> async { for key, value in pairs do values[key] <- value }
              DeleteSetting = fun key -> async { values.TryRemove key |> ignore }
              Sidecar = Some { Http = new HttpClient(sidecar); BaseUrl = Uri "http://sidecar.test/" }
              HasEncryptionKey = true
              MirroredYnabAccounts = fun _ -> async.Return Set.empty
              LoadDepots = fun () -> async.Return []
              LoadLedgerAccounts = fun () -> async.Return []
              SetUpDepot = fun _ -> async.Return (Error [ "kein Kassenbuch im Test" ])
              Log = this.LogLines.Enqueue
              Now = fun () -> now
              LoginGate = this.LoginGate }
        let withoutIng : ImportPorts =
            { Gate = this.Gate
              Ing = fintsNotSetUp
              Consors = this.Consors
              Sources = { Bank = this.Comdirect.Port; LoadRules = fun () -> async.Return { Server.RulesEngine.RuleSet.Rules = []; Precedences = [] } }
              Sessions = this.Sessions.Build()
              LoadSettings = fun () -> async.Return { Comdirect = this.ComdirectSettings; DaysToFetch = 14 }
              Target = (targetOf comdirectYnab).Target comdirectYnab
              BookImports = Ledger.CommandHandlers.pushBankImports
              LastStart = ref None
              Clock = fun () -> now
              Today = fun () -> today
              DuplicateCandidates = Ledger.Persistence.loadDuplicateCandidates
              BankBalance = { Record = (fun _ _ -> async.Return ()); Log = ignore }
              Log = ignore }
        let ingPorts : IngImportPorts =
            { Import = withoutIng
              Settings = settingsPorts
              TargetOf = fun account -> (targetOf account.YnabAccountId).Target account.YnabAccountId
              BookedOf = fun account days -> Ledger.Persistence.loadIngBookedEntries account days.From days.To
              RecordDepotHoldings = fun _ -> async.Return (Error "kein Depot in diesem Test") }
        { withoutIng with Ing = ingFetchPortWith (fun () -> ingPorts) }

let private wrongPasswordText =
    ingLoginRejectedText { Kind = WrongPassword; Codes = [ "9942" ]; RejectedAt = now }

let private fresh (label: string) = $"{label} {Guid.NewGuid():N}"

let private countsOf (outcome: BankOutcome) =
    match outcome with
    | BankRan (counts, _) -> counts
    | other -> failtestf "gelaufen erwartet: %A" other

let private bankOf (bank: ImportBank) (session: SyncSession) =
    session.Banks |> List.find (fun b -> b.Bank = bank) |> fun b -> b.Outcome

let private expectFetched (result: SyncResult<SyncStart>) =
    match result with
    | Ok (Fetched session) -> session
    | other -> failtestf "Fetched erwartet, bekam %A" other

let private expectTanRequired (result: SyncResult<SyncStart>) =
    match result with
    | Ok (TanRequired session) -> session
    | other -> failtestf "TanRequired erwartet, bekam %A" other

/// `cancelSync`, wie der Server ihn verdrahtet: `Api.cancelSyncWith` mit `cancelRunWith` auf denselben Ports.
let private cancelOn (ports: ImportPorts) (sessionId: SyncSessionId) : SyncResult<unit> =
    Server.Api.cancelSyncWith Ok (fun () -> async.Return ()) (fun () -> cancelRunWith ports) sessionId |> run

let private currentId (lauf: Lauf) : SyncSessionId =
    lauf.Sessions.Current |> Option.map (fun s -> s.Id) |> Option.defaultWith (fun () -> failtest "Sitzung erwartet")

let private autoFetchPorts (ports: ImportPorts) (log: Collections.Concurrent.ConcurrentQueue<string>) : AutoFetchPorts =
    { Import = ports
      LoadSchedule = fun () -> async.Return { Enabled = true; IntervalMinutes = 360 }
      LatestFetch = fun () -> async.Return None
      Log = log.Enqueue }

// ============================================
// Rein: Endstand und ING als Bank
// ============================================

[<Tests>]
let pureTests =
    testList "Abruflauf: Endstand und ING als Bank (rein)" [
        testCase "Scheitern beide Banken, nennt die Meldung jede Bank mit ihrem Problem" <| fun () ->
            let banks =
                [ { Bank = ImportBank.Ing; Outcome = BankRan (emptyFetchCounts, Some "Die ING ist gerade nicht erreichbar.") }
                  { Bank = ImportBank.Comdirect; Outcome = BankRan (emptyFetchCounts, Some "Bankfehler") } ]
            Expect.equal (runStatusOf banks) (Failed "ING: Die ING ist gerade nicht erreichbar. Comdirect: Bankfehler") "beide"

        testCase "Scheitert nur die gelaufene Bank, ist ihr Problem die Meldung ohne Namen" <| fun () ->
            let banks =
                [ { Bank = ImportBank.Ing; Outcome = BankSkipped NotSetUp }
                  { Bank = ImportBank.Comdirect; Outcome = BankRan (emptyFetchCounts, Some "Bankfehler") } ]
            Expect.equal (runStatusOf banks) (Failed "Bankfehler") "wie vor ADR 0103"

        testCase "Lief keine Bank, nennt die Meldung die Sperre der ING" <| fun () ->
            let banks =
                [ { Bank = ImportBank.Ing; Outcome = BankSkipped (LoginBlocked wrongPasswordText) }
                  { Bank = ImportBank.Comdirect; Outcome = BankSkipped NotSetUp } ]
            Expect.equal (runStatusOf banks) (Failed wrongPasswordText) "die Sperre"

        // banking-import-khyrs: ein Lauf nur mit Consors bei „TAN nötig“.
        testCase "Lief keine Bank und Consors braucht eine TAN, sagt die Meldung das" <| fun () ->
            let consors = { Bank = ImportBank.Consors; Outcome = BankSkipped TanNeeded }
            let ing outcome = { Bank = ImportBank.Ing; Outcome = outcome }
            Expect.equal (runStatusOf [ ing (BankSkipped NotSetUp); consors ]) (Failed consorsTanNeededText) "nur Consors"
            Expect.equal
                (runStatusOf [ ing (BankSkipped (LoginBlocked wrongPasswordText)); consors ])
                (Failed $"ING: {wrongPasswordText} Consors: {consorsTanNeededText}")
                "mit der Sperre der ING, je mit Namen"
            Expect.equal
                (runStatusOf [ ing (BankRan (emptyFetchCounts, None)); consors ])
                Completed
                "die ING lief, die fehlende TAN ist kein Problem des Laufs"

        // README **Invariante ein Lauf, alle Banken**: „lief keine Bank, mit dem Satz zur Sperre der ING oder „In diesem
        // Abruf wurde keine Bank gefragt.““ Der zweite Fall: übersprungen ohne Sperre (banking-import-j1jy8).
        testCase "Lief keine Bank und keine ist gesperrt, sagt die Meldung, dass keine Bank gefragt wurde" <| fun () ->
            let banks =
                [ { Bank = ImportBank.Ing; Outcome = BankSkipped NotSetUp }
                  { Bank = ImportBank.Comdirect; Outcome = BankSkipped NotConnected } ]
            Expect.equal (runStatusOf banks) (Failed noBankAskedText) "keine Bank gefragt"

        // README **Invariante ein Lauf, alle Banken**: „`Completed`, wenn eine gelaufene Bank ohne Problem ist“, auch wenn
        // die andere ein Problem hat, gleich in welcher Reihenfolge (banking-import-j1jy8).
        testCase "Läuft eine Bank ohne Problem und die andere mit, ist der Lauf beendet" <| fun () ->
            let ohneProblem = BankRan ({ emptyFetchCounts with NewEntries = 1 }, None)
            let mitProblem = BankRan (emptyFetchCounts, Some "Bankfehler")
            for ing, comdirect in [ ohneProblem, mitProblem; mitProblem, ohneProblem ] do
                let banks =
                    [ { Bank = ImportBank.Ing; Outcome = ing }
                      { Bank = ImportBank.Comdirect; Outcome = comdirect } ]
                Expect.equal (runStatusOf banks) Completed $"ING %A{ing}, Comdirect %A{comdirect}"

        testCase "Die ING zählt die gebuchten Konten zusammen und nennt jedes Problem einmal" <| fun () ->
            let giro = importAccount giroIban IngGiro
            let extra = importAccount extraIban IngExtra
            let booked = { emptyFetchCounts with NewEntries = 2; WithoutCategory = 1 }
            Expect.equal
                (ingBankOutcomeOf (IngFetchRan ([ giro, IngAccountBooked booked; extra, IngAccountBooked booked ], [])))
                (BankRan ({ emptyFetchCounts with NewEntries = 4; WithoutCategory = 2 }, None))
                "Summe"
            Expect.equal
                (ingBankOutcomeOf (IngFetchRan ([ giro, IngAccountFailed (ServiceFailed BankUnreachable); extra, IngAccountFailed (ServiceFailed BankUnreachable) ], [])))
                (BankRan (emptyFetchCounts, Some (sidecarErrorText ImportBank.Ing BankUnreachable)))
                "dasselbe Problem einmal"
            Expect.equal
                (ingBankOutcomeOf (IngFetchRan ([ giro, IngAccountBooked booked; extra, IngAccountFailed NoAnswer ], [])))
                (BankRan (booked, Some (sidecarErrorText ImportBank.Ing BankTimeout)))
                "gebucht und gescheitert"
            Expect.equal
                (ingBankOutcomeOf (IngFetchBlocked { Kind = WrongPassword; Codes = [ "9942" ]; RejectedAt = now }))
                (BankSkipped (LoginBlocked wrongPasswordText))
                "gesperrt"
            Expect.equal (ingBankOutcomeOf (IngFetchNotConfigured ingNotConfiguredText)) (BankSkipped NotSetUp) "nicht eingerichtet"
            Expect.equal (ingBankOutcomeOf IngFetchBusy) (BankRan (emptyFetchCounts, Some ingBusyText)) "Verbindungstest lief"
    ]

// ============================================
// „Abrufen“ und TAN
// ============================================

[<Tests>]
let manualTests =
    // Geteilt: die In-Memory-DB. Die ING und Comdirect buchen über `pushBankImports` ins echte Kassenbuch.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Abruflauf: „Abrufen“ fragt erst die ING, dann Comdirect" [

        testCase "Alle eingerichtet: Girokonto, Extra-Konto, Consors, Comdirect, drei Ergebnisse und die Summe" <| fun () ->
            let giro = importAccount giroIban IngGiro
            let extra = importAccount extraIban IngExtra
            let lauf = Lauf([ giro; extra ])
            lauf.IngAnswer <- fun iban -> okFor iban [ fresh "Einkauf" ]
            lauf.ConsorsOutcome <- Some (BankRan (emptyFetchCounts, None))
            lauf.Comdirect.FetchAnswer <- Ok [ comdirectTransaction (fresh "ref") ]
            let session = startSyncWith (lauf.Build()) |> run |> expectFetched
            Expect.equal lauf.Calls [ $"ING {giroIban}"; $"ING {extraIban}"; "Consors"; "Comdirect" ] "Reihenfolge"
            Expect.equal
                (session.Banks |> List.map (fun b -> b.Bank))
                [ ImportBank.Ing; ImportBank.Consors; ImportBank.Comdirect ]
                "drei Banken"
            Expect.equal (countsOf (bankOf ImportBank.Ing session)).NewEntries 2 "ING als Summe beider Konten"
            Expect.equal (countsOf (bankOf ImportBank.Comdirect session)).NewEntries 1 "Comdirect"
            Expect.equal session.Counts (totalCounts session.Banks) "Counts ist die Summe"
            Expect.equal session.Counts.NewEntries 3 "drei Buchungen"
            Expect.equal session.Status Completed "beendet"
            Expect.equal (lauf.IngTarget giro).BookedCount 1 "Girokonto in sein Ziel"
            Expect.equal (lauf.IngTarget extra).BookedCount 1 "Extra-Konto in sein Ziel"
            Expect.equal (Seq.last lauf.Sessions.Changed).Banks session.Banks "gespeichert mit den Banken"

        testCase "Die ING lehnt ab, Comdirect gelingt: beendet, die ING mit Problem, Comdirect mit Zahlen" <| fun () ->
            let lauf = Lauf([ importAccount giroIban IngGiro ])
            lauf.IngAnswer <- fun _ -> HttpStatusCode.OK, contract "login-rejected-9942.json"
            lauf.Comdirect.FetchAnswer <- Ok [ comdirectTransaction (fresh "ref") ]
            let session = startSyncWith (lauf.Build()) |> run |> expectFetched
            Expect.equal session.Status Completed "beendet"
            Expect.equal (bankOf ImportBank.Ing session) (BankRan (emptyFetchCounts, Some wrongPasswordText)) "Meldung der Ablehnung"
            Expect.equal (countsOf (bankOf ImportBank.Comdirect session)).NewEntries 1 "Comdirect gebucht"

        testCase "Comdirect braucht eine TAN: die ING hat schon gebucht, nach der TAN fragt BB ING und Consors nicht erneut" <| fun () ->
            let giro = importAccount giroIban IngGiro
            let lauf = Lauf([ giro ])
            lauf.IngAnswer <- fun iban -> okFor iban [ fresh "Einkauf" ]
            lauf.ConsorsOutcome <- Some (BankRan (emptyFetchCounts, None))
            lauf.Comdirect.Connected <- false
            lauf.Comdirect.FetchAnswer <- Ok [ comdirectTransaction (fresh "ref") ]
            let ports = lauf.Build()
            let waiting = startSyncWith ports |> run |> expectTanRequired
            Expect.equal waiting.Status AwaitingTan "wartet auf die TAN"
            Expect.equal (waiting.Banks |> List.map (fun b -> b.Bank)) [ ImportBank.Ing; ImportBank.Consors ] "beide stehen schon darin"
            Expect.equal (countsOf (bankOf ImportBank.Ing waiting)).NewEntries 1 "gebucht"
            Expect.equal (lauf.IngTarget giro).BookedCount 1 "schon im Kassenbuch"
            Expect.equal (Seq.last lauf.Sessions.Changed).Banks waiting.Banks "die ING steht in der Historie"
            let finished =
                match confirmTanWith ports waiting.Id |> run with
                | Ok session -> session
                | Error error -> failtestf "beendet erwartet: %A" error
            Expect.equal lauf.Calls [ $"ING {giroIban}"; "Consors"; "Comdirect" ] "ING und Consors einmal, Comdirect nach der TAN"
            Expect.equal
                (finished.Banks |> List.map (fun b -> b.Bank))
                [ ImportBank.Ing; ImportBank.Consors; ImportBank.Comdirect ]
                "alle"
            Expect.equal finished.Counts.NewEntries 2 "Summe"
            Expect.equal finished.Status Completed "beendet"

        // banking-import-khyrs, ADR 0126 Punkt 6.
        testCase "Nur Consors eingerichtet: der Lauf fragt nur Consors und steht mit ihm in der Historie" <| fun () ->
            for outcome, status in
                [ BankRan (emptyFetchCounts, None), Completed
                  BankRan (emptyFetchCounts, Some "Bestand fehlt"), Failed "Bestand fehlt"
                  BankSkipped TanNeeded, Failed consorsTanNeededText ] do
                let lauf = Lauf([])
                lauf.RemoveIngCredentials ()
                lauf.ComdirectSettings <- None
                lauf.ConsorsOutcome <- Some outcome
                startSyncWith (lauf.Build()) |> run |> ignore
                Expect.equal lauf.Calls [ "Consors" ] $"{status}: nur Consors"
                let entry = Seq.last lauf.Sessions.Changed
                Expect.equal entry.Status status $"{status}: Endstand"
                Expect.equal
                    entry.Banks
                    [ { Bank = ImportBank.Ing; Outcome = BankSkipped NotSetUp }
                      { Bank = ImportBank.Consors; Outcome = outcome }
                      { Bank = ImportBank.Comdirect; Outcome = BankSkipped NotSetUp } ]
                    $"{status}: Banken"

        testCase "Nur die ING eingerichtet: die ING läuft, Comdirect übersprungen, nicht eingerichtet" <| fun () ->
            let lauf = Lauf([ importAccount giroIban IngGiro ])
            lauf.ComdirectSettings <- None
            lauf.IngAnswer <- fun iban -> okFor iban [ fresh "Einkauf" ]
            let session = startSyncWith (lauf.Build()) |> run |> expectFetched
            Expect.equal (bankOf ImportBank.Comdirect session) (BankSkipped NotSetUp) "Comdirect nicht eingerichtet"
            Expect.equal (countsOf (bankOf ImportBank.Ing session)).NewEntries 1 "ING gebucht"
            Expect.equal lauf.Calls [ $"ING {giroIban}" ] "nur die ING"
            Expect.equal lauf.Comdirect.Challenges 0 "keine Challenge"

        // README **Invariante Konto-Id**: „Fehlt sie … ist die ING eingerichtet, läuft sie, und Comdirect steht ohne
        // Challenge als `BankSkipped` `NotSetUp` in der Sitzung.“ Verbunden würde Comdirect sonst abgerufen, getrennt
        // bekäme sie eine Challenge (banking-import-j1jy8).
        for label, accountId in [ "fehlt", None; "ist nur Leerzeichen", Some "  " ] do
            for verbindung, connected in [ "verbunden", true; "getrennt", false ] do
                testCase $"Comdirect-Konto-Id {label}, Comdirect {verbindung}, die ING eingerichtet: die ING bucht, Comdirect nicht eingerichtet, keine Challenge" <| fun () ->
                    let lauf = Lauf([ importAccount giroIban IngGiro ])
                    lauf.ComdirectSettings <- Some { comdirectSettings with AccountId = accountId }
                    lauf.Comdirect.Connected <- connected
                    lauf.Comdirect.FetchAnswer <- Ok [ comdirectTransaction (fresh "ref") ]
                    lauf.IngAnswer <- fun iban -> okFor iban [ fresh "Einkauf" ]
                    let session = startSyncWith (lauf.Build()) |> run |> expectFetched
                    Expect.equal session.Status Completed "beendet"
                    Expect.equal (countsOf (bankOf ImportBank.Ing session)).NewEntries 1 "die ING gebucht"
                    Expect.equal (bankOf ImportBank.Comdirect session) (BankSkipped NotSetUp) "Comdirect nicht eingerichtet"
                    Expect.equal lauf.Calls [ $"ING {giroIban}" ] "Comdirect nicht gefragt"
                    Expect.equal lauf.Comdirect.Challenges 0 "keine Challenge"

        testCase "Keine Bank eingerichtet: der Fehler vor der Sitzung wie vor ADR 0103" <| fun () ->
            let lauf = Lauf([ importAccount giroIban IngGiro ])
            lauf.ComdirectSettings <- None
            lauf.RemoveIngCredentials ()
            match startSyncWith (lauf.Build()) |> run with
            | Error (SyncError.ComdirectAuthFailed _) -> ()
            | other -> failtestf "Fehler vor der Sitzung erwartet: %A" other
            Expect.isEmpty lauf.Sessions.Started "keine Sitzung"
            Expect.isEmpty lauf.Calls "keine Bank gefragt"
            let ohneKonto = Lauf([])
            ohneKonto.ComdirectSettings <- Some { comdirectSettings with AccountId = None }
            match startSyncWith (ohneKonto.Build()) |> run with
            | Error (SyncError.TransactionFetchFailed message) -> Expect.equal message missingAccountIdMessage "Konto-Id fehlt"
            | other -> failtestf "Fehler vor der Sitzung erwartet: %A" other

        // Lief auch die ING, bekommt der Aufrufer die Meldung des Laufs mit beiden Banken; lief nur Comdirect, ihren
        // Fehlertyp wie vor ADR 0103.
        testCase "Comdirect scheitert beim Start der Challenge: mit gelaufener ING die Meldung des Laufs, ohne ING der Fehler von Comdirect" <| fun () ->
            let mitIng = Lauf([ importAccount giroIban IngGiro ])
            mitIng.IngAnswer <- fun _ -> HttpStatusCode.BadGateway, contract "error-502.json"
            mitIng.Comdirect.Connected <- false
            mitIng.Comdirect.StartAuthError <- Some (ComdirectError.AuthenticationFailed "HTTP 401")
            let result = startSyncWith (mitIng.Build()) |> run
            let sessionMessage =
                match mitIng.Sessions.Current with
                | Some { Status = Failed message } -> message
                | other -> failtestf "gescheiterte Sitzung erwartet: %A" other
            Expect.equal result (Error (SyncError.TransactionFetchFailed sessionMessage)) "die Meldung des Laufs"
            Expect.stringContains sessionMessage "ING: " "nennt die ING"
            Expect.stringContains sessionMessage "Comdirect: " "nennt Comdirect"
            let ohneIng = Lauf([ importAccount giroIban IngGiro ])
            ohneIng.RemoveIngCredentials ()
            ohneIng.Comdirect.Connected <- false
            ohneIng.Comdirect.StartAuthError <- Some (ComdirectError.AuthenticationFailed "HTTP 401")
            match startSyncWith (ohneIng.Build()) |> run with
            | Error (SyncError.ComdirectAuthFailed _) -> ()
            | other -> failtestf "Fehler von Comdirect erwartet: %A" other
            // banking-import-khyrs: Consors zählt als gelaufene Bank wie die ING.
            let mitConsors = Lauf([ importAccount giroIban IngGiro ])
            mitConsors.RemoveIngCredentials ()
            mitConsors.ConsorsOutcome <- Some (BankRan (emptyFetchCounts, Some "Bestand fehlt."))
            mitConsors.Comdirect.Connected <- false
            mitConsors.Comdirect.StartAuthError <- Some (ComdirectError.AuthenticationFailed "HTTP 401")
            match startSyncWith (mitConsors.Build()) |> run with
            | Error (SyncError.TransactionFetchFailed message) ->
                Expect.stringContains message "Consors: Bestand fehlt." "nennt Consors"
                Expect.stringContains message "Comdirect: " "nennt Comdirect"
            | other -> failtestf "Meldung des Laufs erwartet: %A" other
    ]

// ============================================
// Abbrechen: der Eintrag in der Historie endet
// ============================================

[<Tests>]
let cancelTests =
    // Geteilt: die In-Memory-DB. Die ING bucht über `pushBankImports` ins echte Kassenbuch.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Abruflauf: ein abgebrochener Lauf endet in der Historie als abgebrochen" [

        // Bug (Review-Fund zu banking-import-t7adz): `cancelSync` während des ING-Abrufs ließ den Eintrag so stehen,
        // wie `RecordStarted` ihn schrieb (offen, ohne Banken), obwohl die ING schon gebucht hatte.
        testCase "Abbrechen während die ING bucht: der Eintrag endet gescheitert mit „Abruf abgebrochen.“ und dem Ergebnis der ING" <| fun () ->
            let giro = importAccount giroIban IngGiro
            let lauf = Lauf([ giro ])
            lauf.IngAnswer <- fun iban -> okFor iban [ fresh "Einkauf" ]
            lauf.Comdirect.FetchAnswer <- Ok [ comdirectTransaction (fresh "ref") ]
            lauf.ConsorsOutcome <- Some (BankRan (emptyFetchCounts, None))
            let ports = lauf.Build()
            let reached = new ManualResetEventSlim(false)
            let release = new ManualResetEventSlim(false)
            lauf.Sidecar.Value.During <- fun () ->
                reached.Set()
                release.Wait hangLimit |> ignore
            let start = startSyncWith ports |> Async.StartAsTask
            Expect.isTrue (reached.Wait hangLimit) "die ING wird gefragt"
            Expect.equal (cancelOn ports (currentId lauf)) (Ok ()) "abgebrochen, ohne auf den Abruf zu warten"
            release.Set()
            Expect.isTrue (start.Wait hangLimit) "„Abrufen“ endet"
            match start.Result with
            | Error (SyncError.SessionNotFound _) -> ()
            | other -> failtestf "SessionNotFound erwartet: %A" other
            let entry = Seq.last lauf.Sessions.Changed
            Expect.equal entry.Id (Seq.exactlyOne lauf.Sessions.Started).Id "derselbe Eintrag"
            Expect.equal entry.Status (Failed cancelledRunText) "abgebrochen"
            Expect.isSome entry.CompletedAt "beendet"
            Expect.equal (entry.Banks |> List.map (fun b -> b.Bank)) [ ImportBank.Ing ] "die ING, sonst keine"
            Expect.equal (countsOf (bankOf ImportBank.Ing entry)).NewEntries 1 "das Gebuchte der ING"
            Expect.equal entry.Counts (totalCounts entry.Banks) "Summe"
            Expect.equal (lauf.IngTarget giro).BookedCount 1 "die ING hat gebucht"
            Expect.equal lauf.Calls [ $"ING {giroIban}" ] "weder Consors noch Comdirect gefragt"

        testCase "Abbrechen während Consors gefragt wird: der Eintrag endet gescheitert mit ING und Consors, ohne Comdirect" <| fun () ->
            let lauf = Lauf([])
            lauf.RemoveIngCredentials ()
            lauf.ConsorsOutcome <- Some (BankRan (emptyFetchCounts, None))
            let ports = lauf.Build()
            lauf.DuringConsors <- fun () -> cancelOn ports (currentId lauf) |> ignore
            match startSyncWith ports |> run with
            | Error (SyncError.SessionNotFound _) -> ()
            | other -> failtestf "SessionNotFound erwartet: %A" other
            let entry = Seq.last lauf.Sessions.Changed
            Expect.equal entry.Status (Failed cancelledRunText) "abgebrochen"
            Expect.equal (entry.Banks |> List.map (fun b -> b.Bank)) [ ImportBank.Ing; ImportBank.Consors ] "die gefragten Banken"
            Expect.equal lauf.Calls [ "Consors" ] "Comdirect nicht gefragt"

        // Bug (Review-Fund zu banking-import-t7adz): nach dem Abbrechen der Push-TAN blieb der Eintrag für immer `AwaitingTan`.
        testCase "Abbrechen bei der Push-TAN: der Eintrag endet gescheitert mit „Abruf abgebrochen.“ und der ING" <| fun () ->
            let lauf = Lauf([ importAccount giroIban IngGiro ])
            lauf.IngAnswer <- fun iban -> okFor iban [ fresh "Einkauf" ]
            lauf.Comdirect.Connected <- false
            let ports = lauf.Build()
            let waiting = startSyncWith ports |> run |> expectTanRequired
            Expect.equal (cancelOn ports waiting.Id) (Ok ()) "abgebrochen"
            Expect.isNone lauf.Sessions.Current "die Sitzung ist weg"
            let entry = Seq.last lauf.Sessions.Changed
            Expect.equal entry.Id waiting.Id "derselbe Eintrag"
            Expect.equal entry.Status (Failed cancelledRunText) "abgebrochen"
            Expect.isSome entry.CompletedAt "beendet"
            Expect.equal entry.Banks waiting.Banks "die ING wie vor der TAN"
            let written = lauf.Sessions.Changed.Count
            match confirmTanWith ports waiting.Id |> run with
            | Error (SyncError.InvalidSessionState _) -> ()
            | other -> failtestf "kein Abruf mehr erwartet: %A" other
            Expect.equal lauf.Sessions.Changed.Count written "die TAN danach schreibt nichts mehr"

        testCase "Abbrechen während Comdirect nach der TAN abruft: der Eintrag endet gescheitert mit der ING von vor der TAN" <| fun () ->
            let lauf = Lauf([ importAccount giroIban IngGiro ])
            lauf.IngAnswer <- fun iban -> okFor iban [ fresh "Einkauf" ]
            lauf.Comdirect.Connected <- false
            lauf.Comdirect.FetchAnswer <- Ok [ comdirectTransaction (fresh "ref") ]
            let ports = lauf.Build()
            let waiting = startSyncWith ports |> run |> expectTanRequired
            lauf.Comdirect.DuringFetch <- fun () -> cancelOn ports waiting.Id |> ignore
            match confirmTanWith ports waiting.Id |> run with
            | Error (SyncError.SessionNotFound _) -> ()
            | other -> failtestf "SessionNotFound erwartet: %A" other
            let entry = Seq.last lauf.Sessions.Changed
            Expect.equal entry.Id waiting.Id "derselbe Eintrag"
            Expect.equal entry.Status (Failed cancelledRunText) "abgebrochen"
            Expect.equal entry.Banks waiting.Banks "die ING, Comdirect nicht"
            Expect.equal lauf.ComdirectTarget.BookedCount 0 "Comdirect bucht nach dem Abbruch nicht"

        // banking-import-q7vd2: die Sitzung steht während `CompleteAuth` schon bei `FetchingTransactions`. `cancelRunWith`
        // schreibt deshalb keinen Eintrag, den schreibt `confirmTanWith`, genau einmal.
        testCase "Abbrechen während der Abschluss der Anmeldung läuft: genau ein Eintrag, gescheitert mit der ING von vor der TAN" <| fun () ->
            let lauf = Lauf([ importAccount giroIban IngGiro ])
            lauf.IngAnswer <- fun iban -> okFor iban [ fresh "Einkauf" ]
            lauf.Comdirect.Connected <- false
            lauf.Comdirect.FetchAnswer <- Ok [ comdirectTransaction (fresh "ref") ]
            let ports = lauf.Build()
            let waiting = startSyncWith ports |> run |> expectTanRequired
            let fetchesBefore = lauf.Calls.Length
            lauf.Comdirect.DuringCompleteAuth <- fun () -> cancelOn ports waiting.Id |> ignore
            match confirmTanWith ports waiting.Id |> run with
            | Error (SyncError.SessionNotFound _) -> ()
            | other -> failtestf "SessionNotFound erwartet: %A" other
            Expect.equal lauf.Calls.Length fetchesBefore "kein Abruf nach dem Abbruch"
            let failedEntries =
                lauf.Sessions.Changed |> Seq.filter (fun e -> e.Id = waiting.Id && e.Status <> AwaitingTan) |> List.ofSeq
            Expect.equal failedEntries.Length 1 "genau ein Eintrag zum Ende"
            let entry = List.exactlyOne failedEntries
            Expect.equal entry.Status (Failed cancelledRunText) "abgebrochen"
            Expect.isSome entry.CompletedAt "beendet"
            Expect.equal entry.Banks waiting.Banks "die ING wie vor der TAN"
            Expect.equal lauf.ComdirectTarget.BookedCount 0 "Comdirect bucht nach dem Abbruch nicht"

        // Bug (Review-Fund zu banking-import-q7vd2): bricht Roman während `CompleteAuth` ab und wirft `CompleteAuth` danach,
        // fand `failingSessionOnException` keine Sitzung mehr und schrieb nichts. Der Eintrag blieb offen bei `AwaitingTan`.
        testCase "Abbrechen während der Abschluss der Anmeldung läuft, danach eine Ausnahme: genau ein Eintrag, gescheitert mit der ING von vor der TAN" <| fun () ->
            let lauf = Lauf([ importAccount giroIban IngGiro ])
            lauf.IngAnswer <- fun iban -> okFor iban [ fresh "Einkauf" ]
            lauf.Comdirect.Connected <- false
            let ports = lauf.Build()
            let waiting = startSyncWith ports |> run |> expectTanRequired
            lauf.Comdirect.DuringCompleteAuth <- fun () ->
                cancelOn ports waiting.Id |> ignore
                failwith "Verbindung abgerissen"
            match confirmTanWith ports waiting.Id |> run with
            | Error (SyncError.SessionNotFound _) -> ()
            | other -> failtestf "SessionNotFound erwartet: %A" other
            let endEntries =
                lauf.Sessions.Changed |> Seq.filter (fun e -> e.Id = waiting.Id && e.Status <> AwaitingTan) |> List.ofSeq
            Expect.equal endEntries.Length 1 "genau ein Eintrag zum Ende"
            let entry = List.exactlyOne endEntries
            Expect.equal entry.Status (Failed cancelledRunText) "abgebrochen"
            Expect.isSome entry.CompletedAt "beendet"
            Expect.equal entry.Banks waiting.Banks "die ING wie vor der TAN"

        // Derselbe Bug im Abruf nach der TAN: Abbruch während Comdirect abruft, danach wirft der Abruf.
        testCase "Abbrechen während Comdirect nach der TAN abruft, danach eine Ausnahme: genau ein Eintrag, gescheitert mit der ING von vor der TAN" <| fun () ->
            let lauf = Lauf([ importAccount giroIban IngGiro ])
            lauf.IngAnswer <- fun iban -> okFor iban [ fresh "Einkauf" ]
            lauf.Comdirect.Connected <- false
            let ports = lauf.Build()
            let waiting = startSyncWith ports |> run |> expectTanRequired
            lauf.Comdirect.DuringFetch <- fun () ->
                cancelOn ports waiting.Id |> ignore
                failwith "Verbindung abgerissen"
            match confirmTanWith ports waiting.Id |> run with
            | Error (SyncError.SessionNotFound _) -> ()
            | other -> failtestf "SessionNotFound erwartet: %A" other
            let endEntries =
                lauf.Sessions.Changed |> Seq.filter (fun e -> e.Id = waiting.Id && e.Status <> AwaitingTan) |> List.ofSeq
            Expect.equal endEntries.Length 1 "genau ein Eintrag zum Ende"
            let entry = List.exactlyOne endEntries
            Expect.equal entry.Status (Failed cancelledRunText) "abgebrochen"
            Expect.equal entry.Banks waiting.Banks "die ING wie vor der TAN"

        // Intakt: eine Ausnahme ohne Abbruch beendet die Sitzung weiter über `failingSessionOnException`.
        testCase "Ausnahme beim Abschluss der Anmeldung ohne Abbruch: der Eintrag endet gescheitert mit dem festen Satz" <| fun () ->
            let lauf = Lauf([ importAccount giroIban IngGiro ])
            lauf.IngAnswer <- fun iban -> okFor iban [ fresh "Einkauf" ]
            lauf.Comdirect.Connected <- false
            let ports = lauf.Build()
            let waiting = startSyncWith ports |> run |> expectTanRequired
            lauf.Comdirect.DuringCompleteAuth <- fun () -> failwith "Verbindung abgerissen"
            match confirmTanWith ports waiting.Id |> run with
            | Error (SyncError.RunAborted ("confirm_tan", _)) -> ()
            | other -> failtestf "RunAborted erwartet: %A" other
            let entry = Seq.last lauf.Sessions.Changed
            Expect.equal entry.Id waiting.Id "derselbe Eintrag"
            // banking-import-c7y43: der Text der Ausnahme geht nur ins Server-Log, die Historie bekommt den festen Satz.
            Expect.equal entry.Status (Failed "Der Abruf brach mit einem internen Fehler ab (Exception). Der Grund steht im Server-Log.") "gescheitert mit dem festen Satz"
            Expect.isSome entry.CompletedAt "beendet"
    ]

// ============================================
// Automatisch abrufen
// ============================================

[<Tests>]
let autoFetchTests =
    // Geteilt: die In-Memory-DB (Kassenbuch über `pushBankImports`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Abruflauf: der automatische Abruf überspringt je Bank" [

        testCase "Comdirect getrennt, die ING eingerichtet: die ING läuft, Comdirect übersprungen, der Lauf steht in der Historie" <| fun () ->
            let lauf = Lauf([ importAccount giroIban IngGiro ])
            lauf.Comdirect.Connected <- false
            lauf.IngAnswer <- fun iban -> okFor iban [ fresh "Einkauf" ]
            let outcome = runAutoFetchWith (autoFetchPorts (lauf.Build()) lauf.LogLines) |> run
            Expect.equal outcome (AutoFetchRan (Ok { emptyFetchCounts with NewEntries = 1; WithoutCategory = 1 })) "die ING gebucht"
            let entry = Seq.exactlyOne lauf.Sessions.Changed
            Expect.equal entry.Trigger Scheduled "automatisch"
            Expect.equal (bankOf ImportBank.Comdirect entry) (BankSkipped NotConnected) "Comdirect nicht verbunden"
            Expect.equal lauf.Sessions.Started.Count 1 "ein Eintrag"
            Expect.equal lauf.Comdirect.Challenges 0 "keine Challenge"
            Expect.equal lauf.Calls [ $"ING {giroIban}" ] "nur die ING"

        // README **Invariante Konto-Id** („An die Bank geht nie eine leere Konto-Id“) und **Automatisch abrufen**:
        // „Comdirect … ohne Zugangsdaten oder Konto-Id (`NotSetUp`)“. Comdirect ist verbunden und würde sonst abgerufen
        // (banking-import-j1jy8).
        for label, accountId in [ "fehlt", None; "ist nur Leerzeichen", Some "  " ] do
            testCase $"Comdirect-Konto-Id {label}, Comdirect verbunden, die ING eingerichtet: der automatische Lauf bucht die ING, Comdirect nicht eingerichtet" <| fun () ->
                let lauf = Lauf([ importAccount giroIban IngGiro ])
                lauf.ComdirectSettings <- Some { comdirectSettings with AccountId = accountId }
                lauf.Comdirect.FetchAnswer <- Ok [ comdirectTransaction (fresh "ref") ]
                lauf.IngAnswer <- fun iban -> okFor iban [ fresh "Einkauf" ]
                let outcome = runAutoFetchWith (autoFetchPorts (lauf.Build()) lauf.LogLines) |> run
                Expect.equal outcome (AutoFetchRan (Ok { emptyFetchCounts with NewEntries = 1; WithoutCategory = 1 })) "die ING gebucht"
                let entry = Seq.exactlyOne lauf.Sessions.Changed
                Expect.equal (bankOf ImportBank.Comdirect entry) (BankSkipped NotSetUp) "Comdirect nicht eingerichtet"
                Expect.equal lauf.Calls [ $"ING {giroIban}" ] "Comdirect nicht gefragt"
                Expect.equal lauf.Comdirect.Challenges 0 "keine Challenge"

        // Ersetzt den Fall aus IngImportTests, seit `runIngFetchWith` das Gate nicht mehr selbst nimmt.
        testCase "Hält ein Abruf von Hand das Gate, fragt der automatische Lauf die ING nicht und schreibt nichts" <| fun () ->
            let lauf = Lauf([ importAccount giroIban IngGiro ])
            lauf.IngAnswer <- fun iban -> okFor iban [ fresh "Einkauf" ]
            let ports = lauf.Build()
            Expect.isTrue (lauf.Gate.Wait 0) "das Gate gehört dem Test"
            try
                let outcome = runAutoFetchWith (autoFetchPorts ports lauf.LogLines) |> run
                Expect.equal outcome (AutoFetchSkipped FetchRunning) "übersprungen"
            finally
                lauf.Gate.Release() |> ignore
            Expect.isEmpty lauf.Calls "keine Bank gefragt"
            Expect.isEmpty lauf.Sessions.Started "kein Eintrag"
            Expect.isEmpty lauf.Sessions.Changed "kein Eintrag"

        testCase "Beide übersprungen: nichts in der Historie, der Lauf bleibt fällig" <| fun () ->
            let lauf = Lauf([ importAccount giroIban IngGiro ])
            lauf.Comdirect.Connected <- false
            lauf.RemoveIngCredentials ()
            let outcome = runAutoFetchWith (autoFetchPorts (lauf.Build()) lauf.LogLines) |> run
            Expect.equal outcome (AutoFetchSkipped BankNotConnected) "übersprungen"
            Expect.isEmpty lauf.Sessions.Started "kein Eintrag"
            Expect.isEmpty lauf.Sessions.Changed "kein Eintrag"
            Expect.isEmpty lauf.Calls "keine Bank gefragt"

        testCase "Eine ING-Sperre ohne 9942 hebt der automatische Abruf nicht auf, er fragt die ING nicht und startet keine Challenge" <| fun () ->
            let lauf = Lauf([ importAccount giroIban IngGiro ])
            lauf.Comdirect.Connected <- false
            let block = { Kind = LoginRefused; Codes = [ "9800" ]; RejectedAt = now.AddDays -1.0 }
            lauf.Values[loginBlockSettingKey] <- encodeLoginBlock block
            let outcome = runAutoFetchWith (autoFetchPorts (lauf.Build()) lauf.LogLines) |> run
            Expect.equal outcome (AutoFetchSkipped BankNotConnected) "übersprungen"
            Expect.isEmpty lauf.Calls "die ING nicht gefragt"
            Expect.equal lauf.Values[loginBlockSettingKey] (encodeLoginBlock block) "die Sperre steht"
            Expect.equal lauf.Comdirect.Challenges 0 "keine Challenge"
            Expect.isEmpty lauf.Sessions.Started "kein Eintrag"

        testCase "Ein laufender automatischer Lauf hält das Gate: „Abrufen“ wartet, keine Bank wird zugleich zweimal gefragt" <| fun () ->
            let giro = importAccount giroIban IngGiro
            let purpose = fresh "Einkauf"
            let lauf = Lauf([ giro ])
            lauf.IngAnswer <- fun iban -> okFor iban [ purpose ]
            lauf.Comdirect.FetchAnswer <- Ok []
            let ports = lauf.Build()
            let reached = new ManualResetEventSlim(false)
            let release = new ManualResetEventSlim(false)
            let first = ref 0
            lauf.Sidecar.Value.During <- fun () ->
                if Interlocked.Increment(first) = 1 then
                    reached.Set()
                    release.Wait hangLimit |> ignore
            let scheduled = runAutoFetchWith (autoFetchPorts ports lauf.LogLines) |> Async.StartAsTask
            Expect.isTrue (reached.Wait hangLimit) "der automatische Lauf fragt die ING"
            let manual = startSyncWith ports |> Async.StartAsTask
            Expect.isFalse (manual.Wait 200) "„Abrufen“ wartet am Gate"
            Expect.equal lauf.Calls [ $"ING {giroIban}" ] "während des Wartens fragt „Abrufen“ keine Bank"
            release.Set()
            Expect.isTrue (scheduled.Wait hangLimit) "der automatische Lauf endet"
            Expect.isTrue (manual.Wait hangLimit) "„Abrufen“ endet"
            Expect.equal lauf.Calls [ $"ING {giroIban}"; "Comdirect"; $"ING {giroIban}"; "Comdirect" ] "nacheinander, je Lauf jede Bank einmal"
            Expect.equal lauf.Sidecar.Value.MaxActive 1 "nie zwei ING-Aufrufe zugleich"
            Expect.equal (lauf.IngTarget giro).BookedCount 1 "die Buchung einmal im Kassenbuch"
            let session = expectFetched manual.Result
            Expect.equal (countsOf (bankOf ImportBank.Ing session)).NewEntries 0 "schon im Kassenbuch"
    ]

// ============================================
// Zustandsfälle über alle Kombinationen (Test-Doktrin Punkt 20 sinngemäß)
// ============================================

type private ComdirectLage =
    | CNotSetUp
    | CConnected
    | CTanNeeded
    | CDisconnected
    | CError

type private ConsorsLage =
    | KNotSetUp
    | KSucceeds
    | KTanNeeded
    | KBlocked
    | KFails

type private IngLage =
    | INotSetUp
    | ISucceeds
    | IRejected
    | IBlocked
    | IUnreachable

/// Das Ergebnis einer Bank, grob: das Orakel kennt nur diese Arten.
type private Art =
    | LiefOhneProblem
    | LiefMitProblem
    | NichtEingerichtet
    | NichtVerbunden
    | Gesperrt
    | BrauchtTan

let private artOf (outcome: BankOutcome) =
    match outcome with
    | BankRan (_, None) -> LiefOhneProblem
    | BankRan (_, Some _) -> LiefMitProblem
    | BankSkipped NotSetUp -> NichtEingerichtet
    | BankSkipped NotConnected -> NichtVerbunden
    | BankSkipped (LoginBlocked _) -> Gesperrt
    | BankSkipped TanNeeded -> BrauchtTan

/// Consors ergibt von Hand und automatisch dasselbe (ADR 0126 Punkt 4).
let private consorsArt (consors: ConsorsLage) : Art =
    match consors with
    | KNotSetUp -> NichtEingerichtet
    | KSucceeds -> LiefOhneProblem
    | KTanNeeded -> BrauchtTan
    | KBlocked -> Gesperrt
    | KFails -> LiefMitProblem

let private consorsOutcomeOf (consors: ConsorsLage) : BankOutcome option =
    match consors with
    | KNotSetUp -> None
    | KSucceeds -> Some (BankRan (emptyFetchCounts, None))
    | KTanNeeded -> Some (BankSkipped TanNeeded)
    | KBlocked -> Some (BankSkipped (LoginBlocked "gesperrt"))
    | KFails -> Some (BankRan (emptyFetchCounts, Some "Bestand fehlt"))

/// Endstand grob: ohne Meldung.
type private Endstand =
    | KeineSitzung
    | Beendet
    | Gescheitert
    | WartetAufTan

/// Orakel „Abrufen“: unabhängig vom Code aus ADR 0103 Punkt 3 abgeleitet.
let private manualOracle (comdirect: ComdirectLage) (ing: IngLage) (consors: ConsorsLage) : Endstand * (ImportBank * Art) list =
    let ingArt =
        match ing with
        | INotSetUp -> NichtEingerichtet
        | ISucceeds -> LiefOhneProblem
        | IRejected | IUnreachable -> LiefMitProblem
        // Von Hand ruft auch eine Sperre „Passwort falsch“ nicht an.
        | IBlocked -> Gesperrt
    let consorsArt = consorsArt consors
    match comdirect, ing, consors with
    | CNotSetUp, INotSetUp, KNotSetUp -> KeineSitzung, []
    | CTanNeeded, _, _ -> WartetAufTan, [ ImportBank.Ing, ingArt; ImportBank.Consors, consorsArt ]
    | _ ->
        let comdirectArt =
            match comdirect with
            | CNotSetUp -> NichtEingerichtet
            | CConnected -> LiefOhneProblem
            | CError -> LiefMitProblem
            | CTanNeeded | CDisconnected -> failwith "nicht in dieser Aufzählung"
        let endstand = if List.contains LiefOhneProblem [ ingArt; consorsArt; comdirectArt ] then Beendet else Gescheitert
        endstand, [ ImportBank.Ing, ingArt; ImportBank.Consors, consorsArt; ImportBank.Comdirect, comdirectArt ]

/// Orakel automatischer Abruf: Comdirect ohne Verbindung und jede ING-Sperre überspringen; lief keine Bank, kein Eintrag.
let private scheduledOracle (comdirect: ComdirectLage) (ing: IngLage) (consors: ConsorsLage) : Endstand * (ImportBank * Art) list =
    let ingArt =
        match ing with
        | INotSetUp -> NichtEingerichtet
        | ISucceeds -> LiefOhneProblem
        | IRejected | IUnreachable -> LiefMitProblem
        | IBlocked -> Gesperrt
    let comdirectArt =
        match comdirect with
        | CNotSetUp -> NichtEingerichtet
        | CConnected -> LiefOhneProblem
        | CError -> LiefMitProblem
        | CDisconnected -> NichtVerbunden
        | CTanNeeded -> failwith "nicht in dieser Aufzählung"
    let banks = [ ImportBank.Ing, ingArt; ImportBank.Consors, consorsArt consors; ImportBank.Comdirect, comdirectArt ]
    let arten = banks |> List.map snd
    if List.contains LiefOhneProblem arten then Beendet, banks
    elif List.contains LiefMitProblem arten then Gescheitert, banks
    else KeineSitzung, []

/// Ein Lauf in der Lage: die ING mit einem Girokonto, Consors und Comdirect wie verlangt.
let private laufIn (comdirect: ComdirectLage) (ing: IngLage) (consors: ConsorsLage) (block: BankLoginBlock) : Lauf =
    let lauf = Lauf([ importAccount giroIban IngGiro ])
    lauf.ConsorsOutcome <- consorsOutcomeOf consors
    match ing with
    | INotSetUp -> lauf.RemoveIngCredentials ()
    | ISucceeds -> lauf.IngAnswer <- fun iban -> okFor iban [ fresh "Einkauf" ]
    | IRejected -> lauf.IngAnswer <- fun _ -> HttpStatusCode.OK, contract "login-rejected-9942.json"
    | IBlocked -> lauf.Values[loginBlockSettingKey] <- encodeLoginBlock block
    | IUnreachable -> lauf.IngAnswer <- fun _ -> HttpStatusCode.BadGateway, contract "error-502.json"
    match comdirect with
    | CNotSetUp -> lauf.ComdirectSettings <- None
    | CConnected -> lauf.Comdirect.FetchAnswer <- Ok [ comdirectTransaction (fresh "ref") ]
    | CTanNeeded
    | CDisconnected -> lauf.Comdirect.Connected <- false
    | CError -> lauf.Comdirect.FetchAnswer <- Error (ComdirectError.NetworkError (503, "service_unavailable"))
    lauf

/// Welche Banken ein Lauf fragt, in der Reihenfolge ING, Consors, Comdirect (ADR 0126 Punkt 6). Den Consors-Teil ruft der
/// Lauf auch bei „TAN nötig“ und Sperre auf, der fragt dann selbst nicht bei der Bank an (`ConsorsDepotTests`).
let private callsExpected (comdirect: ComdirectLage) (ing: IngLage) (consors: ConsorsLage) : string list =
    [ if ing <> INotSetUp && ing <> IBlocked then $"ING {giroIban}"
      if consors <> KNotSetUp then "Consors"
      if comdirect = CConnected || comdirect = CError then "Comdirect" ]

/// Was das Sheet „Abrufen“ aus der Antwort von `startSync` macht, wenn es nach einem Fehler `session` liest
/// (banking-import-nqgt0).
let private sheetAfter (answer: SyncResult<SyncStart>) (session: SyncSession option) : Components.Fetch.Types.SheetScreen =
    let never () = Async.FromContinuations(fun _ -> ())
    let ports : Components.Fetch.State.FetchPorts =
        { GetCurrentSession = never; StartSync = never; ConfirmTan = (fun _ -> never ()); CancelSync = (fun _ -> never ()) }
    let step msg model = let next, _, _ = Components.Fetch.State.updateWith ports msg model in next
    let starting =
        { Components.Fetch.Types.init with
            IsOpen = true
            Session = Types.Success None
            Phase = Components.Fetch.Types.FetchStarting None }
    let answered = starting |> step (Components.Fetch.Types.SyncStarted answer)
    answered
    |> step (Components.Fetch.Types.SessionReadAnswered (answered.SessionReadVersion, Ok session))
    |> Components.Fetch.Types.sheetScreen

let private ingLagen = [ INotSetUp; ISucceeds; IRejected; IBlocked; IUnreachable ]
let private consorsLagen = [ KNotSetUp; KSucceeds; KTanNeeded; KBlocked; KFails ]

[<Tests>]
let enumerationTests =
    // Geteilt: die In-Memory-DB (Kassenbuch über `pushBankImports`). Viel Datenbankarbeit (200 Läufe), trotzdem keine eigene
    // Datenbank (Doktrin Punkt 16): das Kassenbuch schreibt und liest (`pushBankImports`, `knownImports`) nur über die
    // globale Verbindung, `BudgetEventsFixture.isolatedDb` erreicht es nicht. Isolation über eigene Verwendungszwecke und
    // Kassenbuch-Konten je Lauf.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Abruflauf: Zustandsfälle über alle Kombinationen" [

        testCase "„Abrufen“: Comdirect {nicht eingerichtet, verbunden, TAN nötig, Fehler} mal ING {nicht eingerichtet, gelingt, Ablehnung, gesperrt, nicht erreichbar} mal Consors {nicht eingerichtet, gelingt, TAN nötig, gesperrt, Fehler}" <| fun () ->
            let wrongPassword = { Kind = WrongPassword; Codes = [ "9942" ]; RejectedAt = now.AddDays -1.0 }
            for comdirect in [ CNotSetUp; CConnected; CTanNeeded; CError ] do
                for ing, consors in List.allPairs ingLagen consorsLagen do
                    let label = $"{comdirect} × {ing} × {consors}"
                    let lauf = laufIn comdirect ing consors wrongPassword
                    let result = startSyncWith (lauf.Build()) |> run
                    let endstand, banks = manualOracle comdirect ing consors
                    let actual =
                        match result, lauf.Sessions.Current with
                        | Error _, None -> KeineSitzung
                        | Ok (Fetched s), Some { Status = Completed } when s.Status = Completed -> Beendet
                        | Error _, Some { Status = Failed _ } -> Gescheitert
                        | Ok (TanRequired s), Some { Status = AwaitingTan } when s.Status = AwaitingTan -> WartetAufTan
                        | other -> failtestf "%s: unerwartet %A" label other
                    Expect.equal actual endstand $"{label}: Endstand"
                    match lauf.Sessions.Current with
                    | Some session ->
                        Expect.equal (session.Banks |> List.map (fun b -> b.Bank, artOf b.Outcome)) banks $"{label}: Banken"
                        Expect.equal session.Counts (totalCounts session.Banks) $"{label}: Summe"
                        Expect.equal (Seq.last lauf.Sessions.Changed).Banks session.Banks $"{label}: gespeichert"
                    | None -> Expect.isEmpty banks $"{label}: keine Sitzung"
                    // Der Fehler trägt keine Banken: das Sheet zeigt „TAN nötig“ nur, wenn der Server die Sitzung samt Banken
                    // behält.
                    match sheetAfter result lauf.Sessions.Current, endstand with
                    | Components.Fetch.Types.DoneScreen (_, shown), (Beendet | Gescheitert) when endstand = Beendet || consors = KTanNeeded ->
                        Expect.equal (shown |> List.map (fun b -> b.Bank, artOf b.Outcome)) banks $"{label}: Zeilen im Sheet"
                    | Components.Fetch.Types.TanScreen, WartetAufTan -> ()
                    | Components.Fetch.Types.ErrorScreen _, (Gescheitert | KeineSitzung) when consors <> KTanNeeded -> ()
                    | screen, _ -> failtestf "%s: Sheet zeigt %A" label screen
                    Expect.equal lauf.Comdirect.Challenges (if comdirect = CTanNeeded then 1 else 0) $"{label}: Challenge nur bei TAN"
                    Expect.equal lauf.Calls (callsExpected comdirect ing consors) $"{label}: Reihenfolge der Aufrufe"

        testCase "Automatisch: Comdirect {nicht eingerichtet, verbunden, getrennt, Fehler} mal ING {nicht eingerichtet, gelingt, Ablehnung, gesperrt, nicht erreichbar} mal Consors {nicht eingerichtet, gelingt, TAN nötig, gesperrt, Fehler}" <| fun () ->
            let refused = { Kind = LoginRefused; Codes = [ "9800" ]; RejectedAt = now.AddDays -1.0 }
            for comdirect in [ CNotSetUp; CConnected; CDisconnected; CError ] do
                for ing, consors in List.allPairs ingLagen consorsLagen do
                    let label = $"{comdirect} × {ing} × {consors}"
                    let lauf = laufIn comdirect ing consors refused
                    let outcome = runAutoFetchWith (autoFetchPorts (lauf.Build()) lauf.LogLines) |> run
                    let endstand, banks = scheduledOracle comdirect ing consors
                    let actual =
                        match outcome with
                        | AutoFetchSkipped _ -> KeineSitzung
                        | AutoFetchRan (Ok _) -> Beendet
                        | AutoFetchRan (Error _) -> Gescheitert
                        | other -> failtestf "%s: unerwartet %A" label other
                    Expect.equal actual endstand $"{label}: Endstand"
                    match endstand with
                    | KeineSitzung ->
                        Expect.isEmpty lauf.Sessions.Started $"{label}: kein Eintrag"
                        Expect.isEmpty lauf.Sessions.Changed $"{label}: kein Eintrag"
                    | _ ->
                        let entry = Seq.exactlyOne lauf.Sessions.Changed
                        Expect.equal (entry.Banks |> List.map (fun b -> b.Bank, artOf b.Outcome)) banks $"{label}: Banken"
                        Expect.equal entry.Counts (totalCounts entry.Banks) $"{label}: Summe"
                        Expect.equal entry.Trigger Scheduled $"{label}: automatisch"
                        Expect.equal lauf.Sessions.Started.Count 1 $"{label}: ein Eintrag"
                    Expect.equal lauf.Comdirect.Challenges 0 $"{label}: nie eine Challenge"
                    Expect.equal lauf.Calls (callsExpected comdirect ing consors) $"{label}: Reihenfolge der Aufrufe"
                    if ing = IBlocked then
                        Expect.equal lauf.Values[loginBlockSettingKey] (encodeLoginBlock refused) $"{label}: die Sperre steht"
    ]

// ============================================
// Keine Geheimnisse in der Sitzung
// ============================================

[<Tests>]
let secretsTests =
    // Geteilt: die In-Memory-DB (Kassenbuch über `pushBankImports`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Abruflauf: keine Kennung, PIN oder IBAN in der Sitzung" [
        // Test-Doktrin Punkt 14: `SyncSession` geht über `startSync`, `confirmTan`, `getCurrentSession` und
        // `getSyncHistory` an den Client. Die Produktnummer kennt der Server nicht (ADR 0102 Punkt 5).
        testCase "Jedes Scheitern der ING steht als fester Satz in Banks, ohne Kennung, PIN oder IBAN" <| fun () ->
            let answers : (string * (string -> HttpStatusCode * string)) list =
                [ "Ablehnung 9942", (fun _ -> HttpStatusCode.OK, contract "login-rejected-9942.json")
                  "andere Ablehnung", (fun _ -> HttpStatusCode.OK, contract "login-rejected-9xxx.json")
                  "nicht erreichbar", (fun _ -> HttpStatusCode.BadGateway, contract "error-502.json")
                  "keine Antwort", (fun _ -> HttpStatusCode.BadGateway, contract "error-502-timeout.json")
                  "Dialogfehler", (fun _ -> HttpStatusCode.BadGateway, contract "error-502-dialog.json")
                  "Dienstfehler", (fun _ -> HttpStatusCode.InternalServerError, contract "error-500.json")
                  "unlesbarer Auszug", (fun _ -> HttpStatusCode.OK, """{"dialog":[{"code":"0020","text":"Angemeldet.","stage":"init"}],"order":[{"code":"0020","text":"Beispiel"}],"accountFound":true,"documents":["a2VpbiB4bWw="]}""")
                  // Fremdtext mit Kennung und IBAN im Fehlerrumpf: ginge er durch, stünde er in der Sitzung.
                  "Fehlerrumpf mit Kennung und IBAN", (fun _ ->
                      HttpStatusCode.InternalServerError,
                      $"""{{"error":"login {userId} {giroIban}","message":"Kennung {userId} für {giroIban} abgelehnt"}}""") ]
            for label, answer in answers do
                let lauf = Lauf([ importAccount giroIban IngGiro; importAccount extraIban IngExtra ])
                lauf.ComdirectSettings <- None
                lauf.IngAnswer <- answer
                let result = startSyncWith (lauf.Build()) |> run
                let session = lauf.Sessions.Current |> Option.defaultWith (fun () -> failtestf "%s: Sitzung erwartet" label)
                match bankOf ImportBank.Ing session with
                | BankRan (_, Some _) -> ()
                | other -> failtestf "%s: Problem erwartet, war %A" label other
                // Das Ergebnis von `startSync` geht so an den Client.
                let shown = $"%A{result}" + $"%A{session}" + $"%A{Seq.toList lauf.Sessions.Changed}"
                for secret in [ userId; pin; giroIban; extraIban ] do
                    Expect.isFalse (shown.Contains secret) $"{label}: kein Geheimnis in der Sitzung"
    ]

// ============================================
// Speichern: sync_session_banks
// ============================================

let private sessionWith (status: SyncSessionStatus) (banks: BankFetch list) : SyncSession =
    { Id = SyncSessionId (Guid.NewGuid())
      StartedAt = DateTime(2000, 2, 1, 9, 0, 0, DateTimeKind.Utc)
      CompletedAt = None
      Status = status
      Trigger = Manual
      Counts = totalCounts banks
      Banks = banks }

[<Tests>]
let persistenceTests =
    // Geteilt: die In-Memory-DB (`sync_sessions`, `sync_session_banks`). Isolation über neue Ids; die Zeiten liegen im Jahr
    // 2000, vor jeder anderen Sitzung, damit `latestFinishedStartedAt` anderer Fälle sie nie als jüngste sieht.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Abruflauf: die Sitzung mit ihren Banken in sync_session_banks" [

        testCase "Jedes Ergebnis einer Bank übersteht Speichern und Lesen, ein Update ersetzt die Banken" <| fun () ->
            global.Persistence.initializeDatabase ()
            let counts = { emptyFetchCounts with NewEntries = 3; ByRule = 1; ByOrderId = 1; WithoutCategory = 1; SafeDuplicatesSkipped = 2; Held = 1; FutureDated = 1; VanishedKeys = 2 }
            let started =
                sessionWith FetchingTransactions [ { Bank = ImportBank.Ing; Outcome = BankSkipped (LoginBlocked wrongPasswordText) } ]
            global.Persistence.SyncSessions.createSession started |> run
            let read () = global.Persistence.SyncSessions.getSessionById started.Id |> run |> Option.get
            Expect.equal (read ()).Banks started.Banks "gesperrt mit Satz"
            for banks in
                [ [ { Bank = ImportBank.Ing; Outcome = BankRan (counts, Some "Die ING ist gerade nicht erreichbar.") }
                    { Bank = ImportBank.Comdirect; Outcome = BankRan (counts, None) } ]
                  // Ein Lauf von vor banking-import-khyrs hat keine Zeile für Consors, wie der Fall darüber.
                  [ { Bank = ImportBank.Ing; Outcome = BankSkipped NotSetUp }
                    { Bank = ImportBank.Consors; Outcome = BankSkipped TanNeeded }
                    { Bank = ImportBank.Comdirect; Outcome = BankSkipped NotSetUp } ]
                  [ { Bank = ImportBank.Ing; Outcome = BankSkipped NotSetUp }
                    { Bank = ImportBank.Consors; Outcome = BankRan (emptyFetchCounts, Some "Bestand fehlt") }
                    { Bank = ImportBank.Comdirect; Outcome = BankRan (counts, None) } ]
                  [ { Bank = ImportBank.Ing; Outcome = BankSkipped NotSetUp }
                    { Bank = ImportBank.Comdirect; Outcome = BankSkipped NotConnected } ] ] do
                let changed = { started with Status = Completed; Banks = banks; Counts = totalCounts banks }
                global.Persistence.SyncSessions.updateSession changed |> run
                Expect.equal (read ()).Banks banks "Banken in der Reihenfolge des Laufs"
                Expect.equal (read ()).Counts (totalCounts banks) "Summe"
            let recent = global.Persistence.SyncSessions.getRecentSessions 100000 |> run
            Expect.equal (recent |> List.find (fun s -> s.Id = started.Id)).Banks (read ()).Banks "auch in der Historie"

        // README **Sync-Sitzung**: je Bank eine Zeile in `sync_session_banks`, „geschrieben mit der Sitzung in einer
        // Transaktion“. Eigene Datenbank: der Trigger, der jedes Schreiben in `sync_session_banks` abbricht, träfe auf der
        // geteilten DB jeden anderen Lauf (banking-import-j1jy8).
        testCase "Scheitert das Schreiben der Banken, bleibt die Sitzung in sync_sessions unverändert" <| fun () ->
            let connectionString = $"Data Source=sync-tx-{Guid.NewGuid():N};Mode=Memory;Cache=Shared"
            use anchor = new Microsoft.Data.Sqlite.SqliteConnection(connectionString)
            anchor.Open()
            global.Persistence.initializeDatabaseOn anchor
            let connect () = new Microsoft.Data.Sqlite.SqliteConnection(connectionString)
            let exec (sql: string) =
                use cmd = anchor.CreateCommand()
                cmd.CommandText <- sql
                cmd.ExecuteNonQuery() |> ignore
            let rows (sql: string) =
                use cmd = anchor.CreateCommand()
                cmd.CommandText <- sql
                use reader = cmd.ExecuteReader()
                [ while reader.Read() do
                      yield [ for i in 0 .. reader.FieldCount - 1 -> string (reader.GetValue i) ] ]
            let sessions () = rows "SELECT * FROM sync_sessions ORDER BY id"
            let banks () = rows "SELECT * FROM sync_session_banks ORDER BY session_id, bank"
            let ing = { Bank = ImportBank.Ing; Outcome = BankRan ({ emptyFetchCounts with NewEntries = 2 }, None) }
            let started = sessionWith FetchingTransactions [ ing ]
            global.Persistence.SyncSessions.createSessionOn connect started |> run
            let sessionsBefore = sessions ()
            let banksBefore = banks ()
            exec "CREATE TRIGGER bank_write_fails BEFORE INSERT ON sync_session_banks BEGIN SELECT RAISE(ABORT, 'kuenstlich'); END"
            let comdirect = { Bank = ImportBank.Comdirect; Outcome = BankRan ({ emptyFetchCounts with NewEntries = 1 }, None) }
            let changed = { started with Status = Completed; Banks = [ ing; comdirect ]; Counts = totalCounts [ ing; comdirect ] }
            Expect.throws (fun () -> global.Persistence.SyncSessions.updateSessionOn connect changed |> run) "das Update scheitert"
            Expect.equal (sessions ()) sessionsBefore "Status und Zahlen der Sitzung unverändert"
            Expect.equal (banks ()) banksBefore "die Zeile der ING steht noch"
            let another = sessionWith FetchingTransactions [ ing ]
            Expect.throws (fun () -> global.Persistence.SyncSessions.createSessionOn connect another |> run) "das Anlegen scheitert"
            Expect.equal (sessions ()) sessionsBefore "keine neue Sitzung"

        testCase "Eine Sitzung von vor ADR 0103 liest sich als Comdirect mit ihren Zahlen" <| fun () ->
            global.Persistence.initializeDatabase ()
            let insertOld (status: string) =
                let id = Guid.NewGuid()
                use conn = global.Persistence.getConnection ()
                conn.Open()
                use cmd = conn.CreateCommand()
                cmd.CommandText <-
                    "INSERT INTO sync_sessions (id, started_at, status, new_count, held_count) VALUES (@id, '2000-01-05T09:00:00.0000000Z', @status, 4, 1)"
                cmd.Parameters.AddWithValue("@id", id.ToString()) |> ignore
                cmd.Parameters.AddWithValue("@status", status) |> ignore
                cmd.ExecuteNonQuery() |> ignore
                global.Persistence.SyncSessions.getSessionById (SyncSessionId id) |> run |> Option.get
            let counts = { emptyFetchCounts with NewEntries = 4; Held = 1 }
            Expect.equal (insertOld "Completed").Banks [ { Bank = ImportBank.Comdirect; Outcome = BankRan (counts, None) } ] "beendet"
            Expect.equal (insertOld "Failed:Bankfehler").Banks [ { Bank = ImportBank.Comdirect; Outcome = BankRan (counts, Some "Bankfehler") } ] "gescheitert"

        // Eine neue Sitzung ohne Zeilen je Bank (vor dem ersten Ergebnis) darf sich nicht als Comdirect-Abruf von vor
        // ADR 0103 lesen: BB erkennt alte Sitzungen an `banks_recorded = 0`, nicht an fehlenden Zeilen.
        testCase "Eine neue Sitzung ohne Banken liest sich ohne Banken, nicht als Comdirect" <| fun () ->
            global.Persistence.initializeDatabase ()
            let started = sessionWith AwaitingBankAuth []
            global.Persistence.SyncSessions.createSession started |> run
            let read = global.Persistence.SyncSessions.getSessionById started.Id |> run |> Option.get
            Expect.equal read.Banks [] "keine Bank"

        // Rein statt über die geteilte DB: eine kaputte Zeile ließe dort jedes Lesen der Historie scheitern.
        testCase "Eine unbekannte Bank, ein unbekanntes Ergebnis und eine Sperre ohne Satz in sync_session_banks werden gemeldet" <| fun () ->
            Expect.throws (fun () -> global.Persistence.SyncSessions.bankFromString "Sparkasse" |> ignore) "unbekannte Bank"
            let row outcome message : global.Persistence.SyncSessions.SyncSessionBankRow =
                { session_id = "s"; bank = "Ing"; outcome = outcome; message = message; new_count = 0L; by_rule_count = 0L
                  by_order_id_count = 0L; without_category_count = 0L; safe_duplicate_count = 0L; held_count = 0L
                  not_in_ynab_count = 0L; future_dated_count = 0L; vanished_key_count = 0L }
            Expect.equal
                (global.Persistence.SyncSessions.bankFromRow (row "SkippedLoginBlocked" (Some "gesperrt")))
                { Bank = ImportBank.Ing; Outcome = BankSkipped (LoginBlocked "gesperrt") }
                "Sperre mit Satz"
            Expect.throwsC
                (fun () -> global.Persistence.SyncSessions.bankFromRow (row "Vielleicht" None) |> ignore)
                (fun ex -> Expect.stringContains ex.Message "Unbekanntes Ergebnis" "unbekanntes Ergebnis")
            Expect.throwsC
                (fun () -> global.Persistence.SyncSessions.bankFromRow (row "SkippedLoginBlocked" None) |> ignore)
                (fun ex -> Expect.stringContains ex.Message "Sperre einer Bank ohne Satz" "Sperre ohne Satz mit eigenem Grund")

        testCase "Auf einer bestehenden Datenbank entsteht sync_session_banks, alte Zeilen bleiben unverändert" <| fun () ->
            let connectionString = $"Data Source=sync-{Guid.NewGuid():N};Mode=Memory;Cache=Shared"
            use conn = new Microsoft.Data.Sqlite.SqliteConnection(connectionString)
            conn.Open()
            let exec (sql: string) =
                use cmd = conn.CreateCommand()
                cmd.CommandText <- sql
                cmd.ExecuteNonQuery() |> ignore
            // Der Stand vor banking-import-t7adz: `sync_sessions` mit den Spalten aus banking-import-d0fey.
            exec """CREATE TABLE sync_sessions (
                        id TEXT PRIMARY KEY, started_at TEXT NOT NULL, completed_at TEXT, status TEXT NOT NULL,
                        transaction_count INTEGER NOT NULL DEFAULT 0, imported_count INTEGER NOT NULL DEFAULT 0,
                        skipped_count INTEGER NOT NULL DEFAULT 0, triggered_by TEXT,
                        new_count INTEGER NOT NULL DEFAULT 0, by_rule_count INTEGER NOT NULL DEFAULT 0,
                        by_order_id_count INTEGER NOT NULL DEFAULT 0, without_category_count INTEGER NOT NULL DEFAULT 0,
                        safe_duplicate_count INTEGER NOT NULL DEFAULT 0, held_count INTEGER NOT NULL DEFAULT 0,
                        not_in_ynab_count INTEGER NOT NULL DEFAULT 0, future_dated_count INTEGER NOT NULL DEFAULT 0)"""
            exec "INSERT INTO sync_sessions (id, started_at, status, triggered_by, new_count) VALUES ('alt', '2026-11-01T09:00:00Z', 'Completed', 'Scheduled', 7)"
            let rowOf () =
                use cmd = conn.CreateCommand()
                cmd.CommandText <- "SELECT id, started_at, status, triggered_by, new_count FROM sync_sessions"
                use reader = cmd.ExecuteReader()
                [ while reader.Read() do
                      yield [ for i in 0 .. reader.FieldCount - 1 -> string (reader.GetValue i) ] ]
            let before = rowOf ()
            global.Persistence.initializeDatabaseOn conn
            global.Persistence.initializeDatabaseOn conn
            Expect.equal (rowOf ()) before "alte Zeile unverändert, auch beim zweiten Start"
            use cmd = conn.CreateCommand()
            cmd.CommandText <- "SELECT banks_recorded FROM sync_sessions WHERE id = 'alt'"
            Expect.equal (cmd.ExecuteScalar() :?> int64) 0L "alte Sitzung ohne Zeilen je Bank"
            cmd.CommandText <- "SELECT COUNT(*) FROM sync_session_banks"
            Expect.equal (cmd.ExecuteScalar() :?> int64) 0L "die Tabelle ist da und leer"

        // banking-import-qyasr: `vanished_key_count` kommt auf einer bestehenden `sync_session_banks` dazu.
        testCase "Auf einer bestehenden sync_session_banks entsteht vanished_key_count, alte Zeilen lesen sich mit 0" <| fun () ->
            let connectionString = $"Data Source=banks-{Guid.NewGuid():N};Mode=Memory;Cache=Shared"
            use conn = new Microsoft.Data.Sqlite.SqliteConnection(connectionString)
            conn.Open()
            let exec (sql: string) =
                use cmd = conn.CreateCommand()
                cmd.CommandText <- sql
                cmd.ExecuteNonQuery() |> ignore
            // Der Stand von banking-import-t7adz: `sync_session_banks` ohne `vanished_key_count`.
            exec """CREATE TABLE sync_session_banks (
                        session_id TEXT NOT NULL, bank TEXT NOT NULL, outcome TEXT NOT NULL, message TEXT,
                        new_count INTEGER NOT NULL DEFAULT 0, by_rule_count INTEGER NOT NULL DEFAULT 0,
                        by_order_id_count INTEGER NOT NULL DEFAULT 0, without_category_count INTEGER NOT NULL DEFAULT 0,
                        safe_duplicate_count INTEGER NOT NULL DEFAULT 0, held_count INTEGER NOT NULL DEFAULT 0,
                        not_in_ynab_count INTEGER NOT NULL DEFAULT 0, future_dated_count INTEGER NOT NULL DEFAULT 0,
                        PRIMARY KEY (session_id, bank))"""
            exec "INSERT INTO sync_session_banks (session_id, bank, outcome, new_count) VALUES ('alt', 'Ing', 'Ran', 3)"
            global.Persistence.initializeDatabaseOn conn
            global.Persistence.initializeDatabaseOn conn
            let rows =
                Dapper.SqlMapper.Query<global.Persistence.SyncSessions.SyncSessionBankRow>(conn, "SELECT * FROM sync_session_banks")
                |> List.ofSeq
            Expect.equal
                (rows |> List.map global.Persistence.SyncSessions.bankFromRow)
                [ { Bank = ImportBank.Ing; Outcome = BankRan ({ emptyFetchCounts with NewEntries = 3 }, None) } ]
                "alte Zeile mit 0 verschwundenen Schlüsseln, auch beim zweiten Start"
    ]
