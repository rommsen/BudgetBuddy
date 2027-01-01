module IngImportTests

// ING-Abruf mit Buchen je Konto (banking-import-pf5n2, ADR 0102 Punkte 4, 6 und 7). Der FinTS-Dienst ist ein
// gefälschter HttpMessageHandler, der jede Anfrage festhält; YNAB ist ein Fake-Port je Ziel; das Kassenbuch ist die
// In-Memory-SQLite mit dem echten `pushBankImports`. Erfundene Namen, Test-IBANs. Jeder Testfall hat einen eigenen
// Verwendungszweck, damit die Schlüssel (`ING:` aus dem Inhalt) in der geteilten DB eindeutig bleiben.

open System
open System.Globalization
open System.IO
open System.Net
open System.Net.Http
open System.Threading
open Expecto
open Shared.Domain
open Server.BankImport
open Server.Ing.FintsSidecarClient
open Server.Ing.FintsSettings
open Server.Ing.DepotHoldings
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

// ============================================
// CAMT-Dokumente und Antworten des Dienstes
// ============================================

/// Ein gebuchter Umsatz im Beispieldokument. Negativ heißt Lastschrift.
type private Umsatz = { Day: DateTime; Amount: decimal; Party: string; Purpose: string }

let private isoDay (day: DateTime) = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)

let private ntry (u: Umsatz) =
    let indicator, party = if u.Amount < 0m then "DBIT", "Cdtr" else "CRDT", "Dbtr"
    let amount = (abs u.Amount).ToString("0.00", CultureInfo.InvariantCulture)
    $"""<Ntry><Amt Ccy="EUR">{amount}</Amt><CdtDbtInd>{indicator}</CdtDbtInd><Sts>BOOK</Sts><BookgDt><Dt>{isoDay u.Day}</Dt></BookgDt><ValDt><Dt>{isoDay u.Day}</Dt></ValDt><NtryDtls><TxDtls><RltdPties><{party}><Nm>{u.Party}</Nm></{party}></RltdPties><RmtInf><Ustrd>{u.Purpose}</Ustrd></RmtInf></TxDtls></NtryDtls></Ntry>"""

let private camtOf (iban: string) (umsaetze: Umsatz list) =
    let entries = umsaetze |> List.map ntry |> String.concat ""
    $"""<?xml version="1.0" encoding="UTF-8"?><Document xmlns="urn:iso:std:iso:20022:tech:xsd:camt.052.001.02"><BkToCstmrAcctRpt><GrpHdr><MsgId>BEISPIEL</MsgId></GrpHdr><Rpt><Id>BEISPIEL-RPT</Id><Acct><Id><IBAN>{iban}</IBAN></Id></Acct>{entries}</Rpt></BkToCstmrAcctRpt></Document>"""

/// Eine 200-Antwort von `/v1/statements` mit diesen Auftragscodes, Dokumenten als Bytes und, falls angegeben, diesem
/// JSON als `balance`.
let private statementsBodyWith (balance: string option) (orderCodes: string list) (documents: byte[] list) =
    let order = orderCodes |> List.map (fun c -> $"""{{"code":"{c}","text":"Beispiel"}}""") |> String.concat ","
    let docs = documents |> List.map (fun d -> "\"" + Convert.ToBase64String d + "\"") |> String.concat ","
    let balanceField = balance |> Option.map (fun b -> $""","balance":{b}""") |> Option.defaultValue ""
    $"""{{"dialog":[{{"code":"0020","text":"Angemeldet.","stage":"init"}},{{"code":"0100","text":"Dialog beendet.","stage":"end"}}],"order":[{order}],"accountFound":true,"documents":[{docs}]{balanceField}}}"""

/// Eine 200-Antwort von `/v1/statements` mit diesen Auftragscodes und Dokumenten als Bytes, ohne Saldo.
let private statementsBodyOfBytes (orderCodes: string list) (documents: byte[] list) =
    statementsBodyWith None orderCodes documents

/// Eine 200-Antwort von `/v1/statements` mit diesen Auftragscodes und Dokumenten, in UTF-8.
let private statementsBody (orderCodes: string list) (documents: string list) =
    statementsBodyOfBytes orderCodes (documents |> List.map Text.Encoding.UTF8.GetBytes)

let private okFor (iban: string) (umsaetze: Umsatz list) =
    HttpStatusCode.OK, statementsBody [ "0020" ] [ camtOf iban umsaetze ]

/// Wie `okFor`, dazu der Saldo (erfunden) als `balance`, so wie der Dienst ihn schreibt.
let private okWithBalance (iban: string) (umsaetze: Umsatz list) (amount: string) =
    let balance = $"""{{"amount":"{amount}","currency":"EUR","date":"2026-12-04"}}"""
    HttpStatusCode.OK, statementsBodyWith (Some balance) [ "0020" ] [ Text.Encoding.UTF8.GetBytes(camtOf iban umsaetze) ]

/// Die Schlüssel der Umsätze so, wie der Abruf sie bildet (CAMT-Leser und Importschlüssel aus pg8ba).
let private keysOf (iban: string) (umsaetze: Umsatz list) : string list =
    match Server.Ing.Camt052.readString (camtOf iban umsaetze) with
    | Ok entries -> Server.Ing.IngImportKey.bankTransactionsOf entries |> List.map (fun tx -> let (TransactionId k) = tx.Id in k)
    | Error error -> failwithf "Beispieldokument nicht lesbar: %A" error

let private ibanPattern = System.Text.RegularExpressions.Regex("\"iban\":\"([A-Z0-9]+)\"")

/// Der FinTS-Dienst: jede Anfrage bekommt die Antwort von `respond` (Pfad, IBAN). `Requests` hält Pfad und Rumpf fest.
type private FakeSidecar(respond: string -> string -> HttpStatusCode * string) =
    inherit HttpMessageHandler()
    member val Requests = Collections.Concurrent.ConcurrentQueue<string * string>()
    member this.Calls = this.Requests.Count
    member this.StatementBodies = this.Requests |> Seq.filter (fun (p, _) -> p = "/v1/statements") |> Seq.map snd |> List.ofSeq
    override this.SendAsync(request, _) =
        let body = request.Content.ReadAsStringAsync().Result
        let path = request.RequestUri.AbsolutePath
        this.Requests.Enqueue((path, body))
        let iban = ibanPattern.Match body |> fun m -> if m.Success then m.Groups[1].Value else ""
        let status, answer = respond path iban
        Tasks.Task.FromResult(new HttpResponseMessage(status, Content = new StringContent(answer)))

// ============================================
// Ports
// ============================================

let private importAccount (iban: string) (kind: IngAccountKind) (startDate: DateTime) : IngImportAccount =
    { Iban = iban
      Label = (match kind with IngGiro -> "Girokonto" | IngExtra -> "Extra-Konto")
      Kind = kind
      YnabAccountId = YnabAccountId (Guid.NewGuid())
      StartDate = startDate }

/// Ein Übertrag im Kassenbuch (Gegenkonto gesetzt) als Kandidat der Duplikatprüfung.
let private transferCandidate (day: DateTime) (amount: decimal) : Ledger.Persistence.DuplicateCandidate =
    { EntryId = Ledger.Events.newEntryId ()
      Date = day
      Amount = { Amount = amount; Currency = "EUR" }
      Payee = Some "Transfer : Extra-Konto"
      Memo = None
      CategoryId = None
      CategoryName = None
      ImportIds = []
      TransferAccountId = Some (Shared.Domain.LedgerAccountId (Guid.NewGuid()))
      TransferEntryId = None
      YnabTransactionId = None }

/// Ein Ziel je Importkonto: eigenes Kassenbuch-Konto.
type private TargetProbe() =
    member val Ledger = Ledger.Events.newLedgerAccountId ()
    /// Die Kandidaten der Duplikatprüfung für dieses Konto; ohne Angabe das In-Memory-Kassenbuch.
    member val Candidates : Ledger.Persistence.DuplicateCandidate list option = None with get, set
    /// Wie oft die Kandidaten dieses Kontos gelesen wurden.
    member val CandidateReads = ref 0
    /// Scheitert das Auflösen des Ziels, mit diesem Satz.
    member val ResolveFailure : string option = None with get, set
    /// Die Kandidaten je Aufruf von `BookImports` für dieses Konto mit mindestens einem Kandidaten.
    member val Booked = ResizeArray<Ledger.CommandHandlers.ImportCandidate list>()
    member this.Target (account: IngImportAccount) : ImportTarget =
        { Name = "ING " + kindName account.Kind
          Resolve = fun () -> async {
              match this.ResolveFailure with
              | Some reason -> return Error reason
              | None -> return Ok { LedgerAccountId = this.Ledger } } }
    /// Die ImportIds der ins Kassenbuch gegebenen Kandidaten ohne Wartemarke.
    member this.BookedImportIds =
        this.Booked |> Seq.collect id |> Seq.filter (fun c -> c.Hold.IsNone) |> Seq.map (fun c -> c.Prepared.ImportId) |> List.ofSeq

/// Einstellungen in einem Wörterbuch, Log, Gate, Dienst und je Konto ein Ziel.
type private Probe(accounts: IngImportAccount list, respond: string -> string -> HttpStatusCode * string) =
    let values = Collections.Concurrent.ConcurrentDictionary<string, string>()
    do
        values[userSettingKey] <- userId
        values[pinSettingKey] <- pin
        values[importAccountsSettingKey] <- encodeImportAccounts accounts
    let targets = accounts |> List.map (fun a -> a.Iban, TargetProbe()) |> Map.ofList
    member val Sidecar = new FakeSidecar(respond)
    member val LogLines = Collections.Concurrent.ConcurrentQueue<string>()
    member val Gate = BankLoginGate()
    member val ImportGate = new SemaphoreSlim(1, 1)
    member val FailingWrites = Set.empty<string> with get, set
    member val FailingReads = Set.empty<string> with get, set
    member val Book = Ledger.CommandHandlers.pushBankImports with get, set
    /// BankstandBeobachten, wie live ins Kassenbuch (ADR 0114).
    member val RecordBalance = Ledger.CommandHandlers.recordBankBalance with get, set
    member val Today = DateTime(2026, 12, 5) with get, set
    /// Die Depots des Kassenbuchs (banking-import-rrvwj); ohne Angabe keine.
    member val LoadDepots : unit -> Async<Ledger.Depot.Depot list> = (fun () -> async.Return []) with get, set
    /// „Depotbestand beobachten“, wie live ins Kassenbuch mit der Zone Europe/Berlin (banking-import-rrvwj).
    member val RecordDepot =
        Ledger.CommandHandlers.recordDepotHoldings (TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin") with get, set
    /// Wie oft der Lauf die gebuchten ING-Buchungen eines Kontos las (eine Abfrage je Konto, kein N+1).
    member val BookedReads = ref 0
    member _.Values = values
    member _.TargetOf (iban: string) = targets[iban]
    member this.Log = String.concat "\n" this.LogLines
    member this.SettingsPorts : IngSettingsPorts = {
        GetSetting = fun key -> async {
            if this.FailingReads.Contains key then failwith "datenbank-gesperrt"
            return (match values.TryGetValue key with | true, v -> Some v | _ -> None) }
        SetSetting = fun key value _ -> async {
            if this.FailingWrites.Contains key then failwith "datenbank-gesperrt"
            values[key] <- value }
        SetPlainSettings = fun pairs -> async {
            if pairs |> List.exists (fst >> this.FailingWrites.Contains) then failwith "datenbank-gesperrt"
            for key, value in pairs do values[key] <- value }
        DeleteSetting = fun key -> async { values.TryRemove key |> ignore }
        Sidecar = Some { Http = new HttpClient(this.Sidecar); BaseUrl = Uri "http://sidecar.test/" }
        HasEncryptionKey = true
        MirroredYnabAccounts = fun _ -> async.Return Set.empty
        LoadDepots = fun () -> this.LoadDepots ()
        LoadLedgerAccounts = fun () -> async.Return []
        SetUpDepot = fun _ -> async.Return (Error [ "kein Kassenbuch im Test" ])
        Log = this.LogLines.Enqueue
        Now = fun () -> now
        LoginGate = this.Gate
    }
    member this.Ports : IngImportPorts = {
        Import = {
            Gate = this.ImportGate
            Ing = fintsNotSetUp
            Consors = fintsNotSetUp
            Sources = { Bank = Unchecked.defaultof<_>; LoadRules = fun () -> async.Return [] }
            Sessions = Unchecked.defaultof<_>
            LoadSettings = fun () -> failwith "der ING-Abruf liest keine Comdirect-Einstellungen"
            Target = Unchecked.defaultof<_>
            BookImports = fun at ledger candidates ->
                match targets |> Map.tryPick (fun _ (t: TargetProbe) -> if t.Ledger = ledger then Some t else None) with
                | Some target when not candidates.IsEmpty -> lock target.Booked (fun () -> target.Booked.Add candidates)
                | _ -> ()
                this.Book at ledger candidates
            LastStart = ref None
            Clock = fun () -> now
            Today = fun () -> this.Today
            DuplicateCandidates = fun account fromDay -> async {
                match targets |> Map.tryPick (fun _ (t: TargetProbe) -> if t.Ledger = account then Some t else None) with
                | Some target ->
                    Interlocked.Increment target.CandidateReads |> ignore
                    match target.Candidates with
                    | Some candidates -> return candidates
                    | None -> return! Ledger.Persistence.loadDuplicateCandidates account fromDay
                | None -> return! Ledger.Persistence.loadDuplicateCandidates account fromDay }
            BankBalance = { Record = (fun account balance -> this.RecordBalance account balance); Log = this.LogLines.Enqueue }
            Log = this.LogLines.Enqueue }
        Settings = this.SettingsPorts
        TargetOf = fun account -> targets[account.Iban].Target account
        BookedOf = fun account days -> async {
            Interlocked.Increment this.BookedReads |> ignore
            return! Ledger.Persistence.loadIngBookedEntries account days.From days.To }
        RecordDepotHoldings = fun observation -> this.RecordDepot observation
    }
    member this.Run (trigger: SyncTrigger) =
        Ledger.Persistence.initializeLedgerSchema ()
        runIngFetchWith this.Ports trigger |> run

let private expectRan (result: IngFetchRun) =
    match result with
    | IngFetchRan (outcomes, _) -> outcomes |> List.map (fun (account, outcome) -> account.Iban, outcome) |> Map.ofList
    | other -> failtestf "IngFetchRan erwartet, war %A" other

let private expectBooked (outcome: IngAccountOutcome) =
    match outcome with
    | IngAccountBooked counts -> counts
    | other -> failtestf "gebucht erwartet, war %A" other

let private entryOf (key: string) =
    Ledger.Persistence.findEntryByLink Ledger.Domain.ImportIdSystem key |> run

let private eventsOf (entryId: Ledger.Events.EntryId) =
    Ledger.Persistence.loadEventsForEntry entryId |> run |> List.map (fun r -> r.Event)

let private typesOf entryId = eventsOf entryId |> List.map (fun e -> Ledger.Events.eventTypeName e.Body)

let private fresh (label: string) = $"{label} {Guid.NewGuid():N}"

let private umsatz (day: DateTime) (amount: decimal) (payee: string) (memo: string) =
    { Day = day; Amount = amount; Party = payee; Purpose = memo }

let private storedBlock (probe: Probe) =
    match probe.Values.TryGetValue loginBlockSettingKey with
    | true, _ -> loadIngSettings ignore probe.SettingsPorts.GetSetting |> run |> fun s -> s.LoginBlock
    | _ -> None

let private statementsOnlyFor (probe: Probe) = probe.Sidecar.StatementBodies

// ============================================
// Rein: Fenster, Stichtag, Schema, Kontoart
// ============================================

[<Tests>]
let pureTests =
    testList "ING-Abruf: Fenster, Stichtag und Schema (rein)" [
        test "Das Fenster ist beim Girokonto 89 Tage, beim Extra-Konto 365, bis heute" {
            let today = DateTime(2026, 11, 22)
            Expect.equal (fetchWindowOf today IngGiro) (DateTime(2026, 8, 25), today) "Girokonto"
            Expect.equal (fetchWindowOf today IngExtra) (DateTime(2025, 11, 22), today) "Extra-Konto"
        }

        test "Am Stichtag bleibt ein Umsatz, am Vortag fällt er weg und wird gezählt" {
            let tx day : BankTransaction =
                { Id = TransactionId (string day); BookingDate = day; Amount = { Amount = -1m; Currency = "EUR" }
                  Payee = None; Memo = ""; Reference = ""; RawData = "" }
            let kept, before = fromStartDate (DateTime(2026, 12, 1)) [ tx (DateTime(2026, 11, 30)); tx (DateTime(2026, 12, 1)) ]
            Expect.equal (kept |> List.map (fun t -> t.BookingDate)) [ DateTime(2026, 12, 1) ] "ab dem Stichtag"
            Expect.equal before 1 "einer davor"
        }

        test "Das ING-Schema nimmt den Schlüssel als import_id, schreibt kein Ref ins Memo und kürzt es auf die YNAB-Grenze" {
            let key = "ING:0123456789abcdef0123456789ab"
            let tx : BankTransaction =
                { Id = TransactionId key; BookingDate = DateTime(2026, 12, 1); Amount = { Amount = -1m; Currency = "EUR" }
                  Payee = Some "Beispiel"; Memo = String.replicate 400 "x"; Reference = ""; RawData = "" }
            Expect.equal (ingScheme.ImportIdOf tx.Id) key "import_id ist der Schlüssel"
            Expect.isNone (ingScheme.ReferenceOf tx) "kein Abgleich übers Memo"
            Expect.equal (ingScheme.OriginOf tx) Ledger.Domain.FromIng "Herkunft ING"
            let memo = ingScheme.MemoOf tx
            Expect.equal memo.Length Server.MemoFormatting.memoLimit "auf die Grenze gekürzt"
            Expect.isFalse (memo.Contains "Ref:") "ohne Ref"
            Expect.equal (ingScheme.MemoOf { tx with Memo = "Einkauf  Beispiel" }) "Einkauf Beispiel" "kurz bleibt, Leerraum zusammengezogen"
        }

        test "Die Kontoart folgt aus der Produktbezeichnung, ohne „Extra“ ist es ein Girokonto" {
            Expect.equal (Server.Validation.ingAccountKindOf "Extra-Konto") IngExtra "Extra-Konto"
            Expect.equal (Server.Validation.ingAccountKindOf "EXTRA KONTO") IngExtra "groß geschrieben"
            Expect.equal (Server.Validation.ingAccountKindOf "Girokonto") IngGiro "Girokonto"
            Expect.equal (Server.Validation.ingAccountKindOf "Future Konto") IngGiro "unbekannt gilt als Girokonto"
        }

        // Importkonten, die vor banking-import-pf5n2 gespeichert wurden, haben kein `kind`.
        test "Ein Importkonto ohne gespeicherte Art bekommt sie aus der Bezeichnung" {
            let old = $"""[{{"iban":"{extraIban}","label":"Extra-Konto","ynabAccountId":"{Guid.NewGuid()}","startDate":"2026-12-01"}}]"""
            let settings = loadIngSettings ignore (fun key -> async { return (if key = importAccountsSettingKey then Some old else None) }) |> run
            Expect.equal (settings.Accounts |> List.map (fun a -> a.Kind)) [ IngExtra ] "Extra-Konto"
        }

        // Die Kodierung des Kontoauszugs steht nur in seiner XML-Deklaration. Ein Umkodieren nach UTF-8 auf dem Weg
        // zum Leser verdirbt die Umlaute eines Latin-1-Dokuments und damit den Schlüssel (banking-import-pf5n2).
        test "Ein Kontoauszug in ISO-8859-1 behält seine Umlaute und ergibt denselben Schlüssel wie in UTF-8" {
            let purpose = "Bäckerei Größe Übermaß"
            let tx = umsatz (DateTime(2026, 12, 2)) -3.2m "Bäckerei" purpose
            let utf8Document = camtOf giroIban [ tx ]
            let latinDocument = utf8Document.Replace("encoding=\"UTF-8\"", "encoding=\"ISO-8859-1\"")
            let latinBytes = Text.Encoding.Latin1.GetBytes latinDocument
            Expect.notEqual latinBytes (Text.Encoding.UTF8.GetBytes latinDocument) "Latin-1-Bytes, nicht UTF-8"
            let parts = (Expect.wantOk (judgeStatements 200 (statementsBodyOfBytes [ "0020" ] [ latinBytes ])) "200 mit Dokument").Documents
            let entries = Expect.wantOk (Server.Ing.Camt052.readParts parts) "lesbar"
            Expect.equal (entries |> List.map (fun e -> e.RemittanceInfo)) [ purpose ] "Umlaute im Verwendungszweck"
            let utf8Entries = Expect.wantOk (Server.Ing.Camt052.readParts [ Text.Encoding.UTF8.GetBytes utf8Document ]) "UTF-8 lesbar"
            let keysOfEntries es = Server.Ing.IngImportKey.bankTransactionsOf es |> List.map (fun (t: BankTransaction) -> t.Id)
            Expect.equal (keysOfEntries entries) (keysOfEntries utf8Entries) "derselbe Schlüssel"
        }

        test "Die gespeicherte Art übersteht die Rundreise" {
            let accounts = [ importAccount giroIban IngGiro now.Date; { importAccount extraIban IngExtra now.Date with Label = "Sparen" } ]
            let text = encodeImportAccounts accounts
            let settings = loadIngSettings ignore (fun key -> async { return (if key = importAccountsSettingKey then Some text else None) }) |> run
            Expect.equal settings.Accounts accounts "gleich"
        }
    ]

// ============================================
// Abruf mit Buchen
// ============================================

[<Tests>]
let fetchTests =
    // Geteilt: die In-Memory-DB. Der Abruf bucht über `pushBankImports` ins echte Kassenbuch, wie die Listen in
    // `BankImportTests`.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "ING-Abruf: je Konto ein Aufruf, gebucht wie Comdirect" [

        testCase "Nur Umsätze ab dem Stichtag werden gebucht, ältere nur gezählt im Log, ohne Inhalt" <| fun () ->
            let memo = fresh "Stichtag"
            let older = [ umsatz (DateTime(2026, 11, 20)) -10m "Altmarkt" memo; umsatz (DateTime(2026, 11, 30)) -11m "Altmarkt" memo ]
            let newer = [ umsatz (DateTime(2026, 12, 1)) -12m "Neumarkt" memo; umsatz (DateTime(2026, 12, 5)) -13m "Neumarkt" memo ]
            let all = older @ newer
            let giro = importAccount giroIban IngGiro (DateTime(2026, 12, 1))
            let probe = Probe([ giro ], fun _ iban -> okFor iban all)
            let outcomes = probe.Run Manual |> expectRan
            let counts = expectBooked outcomes[giroIban]
            Expect.equal counts { emptyFetchCounts with NewEntries = 2; WithoutCategory = 2 } "zwei gebucht, ältere nicht gezählt"
            let keys = keysOf giroIban all
            let olderKeys, newerKeys = List.take 2 keys, List.skip 2 keys
            for key in newerKeys do
                let entryId = Expect.wantSome (entryOf key) "gebucht"
                Expect.equal (typesOf entryId) [ "EntryImportedFromIng" ] "im Kassenbuch entstanden"
                Expect.allEqual (eventsOf entryId |> List.map (fun e -> e.Actor)) Ledger.Events.IngImport "Actor IngImport"
            for key in olderKeys do
                Expect.isNone (entryOf key) "vor dem Stichtag kein Ereignis"
            Expect.equal ((probe.TargetOf giroIban).BookedImportIds |> List.sort) (List.sort newerKeys) "nur die neuen gebucht"
            Expect.stringContains probe.Log "2 vor dem Stichtag" "Anzahl im Log"
            for secret in [ "Altmarkt"; memo; giroIban; userId; pin ] do
                Expect.isFalse (probe.Log.Contains secret) "kein Inhalt im Log"

        testCase "Derselbe Abruf zweimal bucht keine Buchung doppelt" <| fun () ->
            let all = [ umsatz (DateTime(2026, 12, 2)) -20m "Markt" (fresh "zweimal"); umsatz (DateTime(2026, 12, 3)) 5m "Erstattung" (fresh "zweimal") ]
            let giro = importAccount giroIban IngGiro (DateTime(2026, 12, 1))
            let probe = Probe([ giro ], fun _ iban -> okFor iban all)
            Expect.equal (expectBooked (probe.Run Manual |> expectRan).[giroIban]).NewEntries 2 "erster Lauf bucht"
            let second = expectBooked (probe.Run Manual |> expectRan).[giroIban]
            Expect.equal second emptyFetchCounts "zweiter Lauf: nichts Neues"
            Expect.equal (probe.TargetOf giroIban).Booked.Count 1 "einmal ins Kassenbuch gegeben"
            Expect.equal probe.Sidecar.Calls 2 "je Lauf ein Aufruf"

        testCase "Girokonto fragt 89 Tage zurück, Extra-Konto 365, bis heute" <| fun () ->
            let giro = importAccount giroIban IngGiro (DateTime(2026, 11, 1))
            let extra = importAccount extraIban IngExtra (DateTime(2026, 11, 1))
            let probe = Probe([ giro; extra ], fun _ iban -> okFor iban [])
            probe.Today <- DateTime(2026, 11, 22)
            probe.Run Manual |> expectRan |> ignore
            let bodies = statementsOnlyFor probe
            Expect.equal bodies.Length 2 "je Konto ein Aufruf"
            Expect.stringContains bodies[0] $"\"iban\":\"{giroIban}\",\"from\":\"2026-08-25\",\"to\":\"2026-11-22\"" "Girokonto 89 Tage"
            Expect.stringContains bodies[1] $"\"iban\":\"{extraIban}\",\"from\":\"2025-11-22\",\"to\":\"2026-11-22\"" "Extra-Konto 365 Tage"

        testCase "Ein Übertrag im Kassenbuch mit gleichem Betrag am Folgetag lässt die ING-Buchung als unsicheres Duplikat warten" <| fun () ->
            let tx = umsatz (DateTime(2026, 12, 2)) -100m "Eigenes Extra-Konto" (fresh "Übertrag")
            let giro = importAccount giroIban IngGiro (DateTime(2026, 12, 1))
            let probe = Probe([ giro ], fun _ iban -> okFor iban [ tx ])
            (probe.TargetOf giroIban).Candidates <-
                Some [ transferCandidate (DateTime(2026, 12, 3)) -100m ]
            let counts = expectBooked (probe.Run Manual |> expectRan).[giroIban]
            Expect.equal counts.Held 1 "wartet"
            let entryId = Expect.wantSome (entryOf (keysOf giroIban [ tx ]).Head) "im Kassenbuch"
            Expect.equal (typesOf entryId) [ "EntryImportedFromIng"; "EntryHeldAsPossibleDuplicate" ] "wartet"
            Expect.equal (eventsOf entryId |> List.last).Actor Ledger.Events.IngImport "Actor IngImport"

        testCase "Ein Übertrag Girokonto nach Extra-Konto ergibt zwei Buchungen, je eine auf jedem Konto" <| fun () ->
            let memo = fresh "Sparen"
            let giroTx = umsatz (DateTime(2026, 12, 2)) -250m "Max Beispiel" memo
            let extraTx = umsatz (DateTime(2026, 12, 2)) 250m "Max Beispiel" memo
            let giro = importAccount giroIban IngGiro (DateTime(2026, 12, 1))
            let extra = importAccount extraIban IngExtra (DateTime(2026, 12, 1))
            let probe = Probe([ giro; extra ], fun _ iban -> if iban = giroIban then okFor iban [ giroTx ] else okFor iban [ extraTx ])
            let outcomes = probe.Run Manual |> expectRan
            Expect.equal (expectBooked outcomes[giroIban]).NewEntries 1 "Girokonto"
            Expect.equal (expectBooked outcomes[extraIban]).NewEntries 1 "Extra-Konto"
            let accountOf iban tx =
                let entryId = Expect.wantSome (entryOf (keysOf iban [ tx ]).Head) "gebucht"
                match (eventsOf entryId).Head.Body with
                | Ledger.Events.EntryImportedFromIng p -> p.AccountId
                | other -> failtestf "Entstehung erwartet: %A" other
            Expect.equal (accountOf giroIban giroTx) (probe.TargetOf giroIban).Ledger "auf dem Girokonto"
            Expect.equal (accountOf extraIban extraTx) (probe.TargetOf extraIban).Ledger "auf dem Extra-Konto"

        testCase "Die Duplikaterkennung jedes Kontos sieht nur die Buchungen seines eigenen Kassenbuch-Kontos" <| fun () ->
            let day = DateTime(2026, 12, 2)
            let giroTx = umsatz day -30m "Wochenmarkt" (fresh "Ziel")
            let extraTx = umsatz day -31m "Bauernhof" (fresh "Ziel")
            let ynab amount payee = { transferCandidate day amount with TransferAccountId = None; Payee = Some payee }
            let giro = importAccount giroIban IngGiro (DateTime(2026, 12, 1))
            let extra = importAccount extraIban IngExtra (DateTime(2026, 12, 1))
            let probe = Probe([ giro; extra ], fun _ iban -> if iban = giroIban then okFor iban [ giroTx ] else okFor iban [ extraTx ])
            // Im Giro-Ziel stehen Treffer für beide Umsätze, im Extra-Ziel keiner.
            (probe.TargetOf giroIban).Candidates <- Some [ ynab -30m "Wochenmarkt"; ynab -31m "Bauernhof" ]
            let outcomes = probe.Run Manual |> expectRan
            Expect.equal (expectBooked outcomes[giroIban]).Held 1 "Girokonto sieht seinen Treffer"
            let extraCounts = expectBooked outcomes[extraIban]
            Expect.equal (extraCounts.Held, extraCounts.NewEntries) (0, 1) "Extra-Konto sieht den Treffer im Giro-Ziel nicht"
            Expect.equal (probe.TargetOf extraIban).BookedImportIds.Length 1 "Extra-Buchung gebucht"

        testCase "3010 und 3997 neben Daten gelten als gelungener Abruf" <| fun () ->
            let tx = umsatz (DateTime(2026, 12, 2)) -7m "Kiosk" (fresh "Teilausführung")
            let giro = importAccount giroIban IngGiro (DateTime(2026, 12, 1))
            let probe = Probe([ giro ], fun _ iban -> HttpStatusCode.OK, statementsBody [ "3010"; "3997" ] [ camtOf iban [ tx ] ])
            Expect.equal (expectBooked (probe.Run Manual |> expectRan).[giroIban]).NewEntries 1 "gebucht"

        testCase "Alle Teile eines Kontos gehen zusammen durch den Leser: gleiche Umsätze in zwei Teilen bekommen zwei Schlüssel" <| fun () ->
            let tx = umsatz (DateTime(2026, 12, 2)) -4.5m "Automat" (fresh "Teile")
            let giro = importAccount giroIban IngGiro (DateTime(2026, 12, 1))
            let probe = Probe([ giro ], fun _ iban -> HttpStatusCode.OK, statementsBody [ "0020" ] [ camtOf iban [ tx ]; camtOf iban [ tx ] ])
            Expect.equal (expectBooked (probe.Run Manual |> expectRan).[giroIban]).NewEntries 2 "zwei Buchungen"
            Expect.equal (keysOf giroIban [ tx; tx ] |> List.choose entryOf |> List.length) 2 "Nummer 1 und 2"

        testCase "Eine 502 des Dienstes lässt das Konto scheitern, ohne Sperre, das nächste Konto wird gefragt" <| fun () ->
            let giro = importAccount giroIban IngGiro (DateTime(2026, 12, 1))
            let extra = importAccount extraIban IngExtra (DateTime(2026, 12, 1))
            let probe =
                Probe([ giro; extra ], fun _ iban ->
                    if iban = giroIban then HttpStatusCode.BadGateway, contract "error-502.json" else okFor iban [])
            let outcomes = probe.Run Manual |> expectRan
            Expect.equal outcomes[giroIban] (IngAccountFailed (ServiceFailed BankUnreachable)) "Dienst meldet: ING nicht erreicht"
            Expect.stringContains (ingAccountFailureText (ServiceFailed BankUnreachable)) "Die ING ist gerade nicht erreichbar." "Meldung"
            Expect.equal (expectBooked outcomes[extraIban]) emptyFetchCounts "Extra-Konto gefragt"
            Expect.isNone (storedBlock probe) "keine Sperre"
            Expect.equal probe.Sidecar.Calls 2 "zwei Aufrufe"

        testCase "Ohne Antwort der ING (bank-timeout) fragt der Lauf kein weiteres Konto an und setzt keine Sperre" <| fun () ->
            let giro = importAccount giroIban IngGiro (DateTime(2026, 12, 1))
            let extra = importAccount extraIban IngExtra (DateTime(2026, 12, 1))
            let probe = Probe([ giro; extra ], fun _ _ -> HttpStatusCode.BadGateway, contract "error-502-timeout.json")
            let outcomes = probe.Run Manual |> expectRan
            Expect.equal outcomes[extraIban] IngAccountNotAsked "Extra-Konto nicht angefragt"
            Expect.equal probe.Sidecar.Calls 1 "ein Aufruf"
            Expect.isNone (storedBlock probe) "keine Sperre"

        testCase "Ein unlesbarer Kontoauszug lässt nur sein Konto scheitern, das nächste wird gefragt, kein Dokumenttext im Log" <| fun () ->
            let giro = importAccount giroIban IngGiro (DateTime(2026, 12, 1))
            let extra = importAccount extraIban IngExtra (DateTime(2026, 12, 1))
            let probe =
                Probe([ giro; extra ], fun _ iban ->
                    if iban = giroIban then HttpStatusCode.OK, statementsBody [ "0020" ] [ "kein xml" ] else okFor iban [])
            let outcomes = probe.Run Manual |> expectRan
            Expect.equal outcomes[giroIban] (IngAccountFailed (Unreadable Server.Ing.Camt052.NotReadableXml)) "Girokonto unlesbar"
            Expect.equal (expectBooked outcomes[extraIban]) emptyFetchCounts "Extra-Konto gefragt und gebucht"
            Expect.equal probe.Sidecar.Calls 2 "zwei Aufrufe"
            Expect.isFalse (probe.Log.Contains "kein xml") "kein Dokumenttext im Log"
            Expect.isNone (storedBlock probe) "keine Sperre"

        // Der Text einer Ausnahme könnte Bankdaten zitieren (Review banking-import-pf5n2).
        testCase "Eine Ausnahme beim Buchen meldet nur ihren Typ, das Log nennt weder IBAN noch Payee, das nächste Konto wird gefragt" <| fun () ->
            let giroTx = umsatz (DateTime(2026, 12, 2)) -9m "Altmarkt" (fresh "Ausnahme")
            let extraTx = umsatz (DateTime(2026, 12, 2)) 9m "Neumarkt" (fresh "Ausnahme")
            let giro = importAccount giroIban IngGiro (DateTime(2026, 12, 1))
            let extra = importAccount extraIban IngExtra (DateTime(2026, 12, 1))
            let probe = Probe([ giro; extra ], fun _ iban -> if iban = giroIban then okFor iban [ giroTx ] else okFor iban [ extraTx ])
            let real = probe.Book
            let books = ref 0
            probe.Book <- fun at ledger candidates ->
                if Interlocked.Increment books = 1 then failwith $"{giroIban} Altmarkt"
                else real at ledger candidates
            let outcomes = probe.Run Manual |> expectRan
            Expect.equal outcomes[giroIban] (IngAccountFailed (Aborted "Exception")) "nur der Typname"
            Expect.equal (ingAccountFailureText (Aborted "Exception")) "Abruf abgebrochen (Exception)" "Meldung"
            Expect.equal (expectBooked outcomes[extraIban]).NewEntries 1 "Extra-Konto gebucht"
            Expect.equal probe.Sidecar.Calls 2 "zwei Aufrufe"
            for secret in [ giroIban; "Altmarkt" ] do
                Expect.isFalse (probe.Log.Contains secret) $"kein {secret} im Log"

        // Der Grund des Kassenbuch-Schreibens könnte Buchungsinhalte zitieren (Review banking-import-pf5n2).
        testCase "Scheitert das Kassenbuch-Schreiben, nennt die Meldung nur die Anzahl, der Grund steht im Server-Log" <| fun () ->
            let memo = fresh "Schreiben"
            let txs = [ umsatz (DateTime(2026, 12, 2)) -1m "Laden" memo; umsatz (DateTime(2026, 12, 3)) -2m "Laden" memo ]
            let giro = importAccount giroIban IngGiro (DateTime(2026, 12, 1))
            let probe = Probe([ giro ], fun _ iban -> okFor iban txs)
            probe.Book <- fun _ _ candidates -> async {
                return
                    ({ Outcomes =
                         candidates
                         |> List.map (fun c -> c.Prepared.TransactionId, Ledger.CommandHandlers.LedgerWriteFailed "Tabelle events gesperrt")
                         |> Map.ofList
                       BudgetAxis = Ledger.Domain.InBudget } : Ledger.CommandHandlers.ImportPushResult) }
            let outcomes = probe.Run Manual |> expectRan
            match outcomes[giroIban] with
            | IngAccountFailed (NotBooked (BookingFailed (2, _)) as failure) ->
                Expect.equal (ingAccountFailureText failure) "Kassenbuch-Schreiben für 2 Buchungen gescheitert, Grund im Server-Log." "fester Satz mit Anzahl"
            | other -> failtestf "Kassenbuch-Schreiben gescheitert erwartet: %A" other
            Expect.stringContains probe.Log "Tabelle events gesperrt" "Grund im Server-Log"

        // banking-import-rw1j5 (ADR 0110 Punkt 3), banking-import-m7b3z (ADR 0112 Punkt 3), seit banking-import-h71zn der
        // einzige Weg (ADR 0119): beide ING-Konten buchen nur ins Kassenbuch, über das echte `pushBankImports`, gelesen
        // wird je Konto einmal das Kassenbuch.
        for iban, kind in [ giroIban, IngGiro; extraIban, IngExtra ] do
            testCase $"der ING-Abruf ({kindName kind}) bucht nur ins Kassenbuch" <| fun () ->
                let tx = umsatz (DateTime(2026, 12, 2)) -8m "Laden" (fresh "nur BB")
                let probe = Probe([ importAccount iban kind (DateTime(2026, 12, 1)) ], fun _ requested -> okFor requested [ tx ])
                let counts = expectBooked (probe.Run Manual |> expectRan).[iban]
                Expect.equal counts.NewEntries 1 "gebucht"
                let entryId = Expect.wantSome (entryOf (keysOf iban [ tx ]).Head) "im Kassenbuch"
                Expect.equal (typesOf entryId) [ "EntryImportedFromIng" ] "nur die Entstehung"
                Expect.equal (probe.TargetOf iban).CandidateReads.Value 1 "einmal das Kassenbuch gelesen"

        // ledger-xbgv2: derselbe Ablauf wie beim Comdirect-Abruf, hier kommt die ING-Seite nach der Comdirect-Seite. Die
        // Gegenbuchung liegt drei Tage vor dem Umsatz.
        testCase "ein ING-Umsatz auf eine offene Gegenbuchung ersetzt sie statt als „doppelt?“ zu warten" <| fun () ->
            let tx = umsatz (DateTime(2026, 12, 2)) 50m "Max Beispiel" (fresh "Umbuchung")
            let probe = Probe([ importAccount giroIban IngGiro (DateTime(2026, 12, 1)) ], fun _ requested -> okFor requested [ tx ])
            let target = probe.TargetOf giroIban
            let comdirect, comdirectYnab = Ledger.Events.newLedgerAccountId (), YnabAccountId (Guid.NewGuid())
            CounterpartTakeoverFixture.saveAccount comdirect comdirectYnab "Comdirect"
            let pair =
                CounterpartTakeoverFixture.seedPair
                    comdirect comdirectYnab "Comdirect" target.Ledger (YnabAccountId (Guid.NewGuid())) "ING" (DateTime(2026, 11, 29)) -50m
            let before = CounterpartTakeoverFixture.balanceOf target.Ledger
            let counts = expectBooked (probe.Run Manual |> expectRan).[giroIban]
            Expect.equal (counts.NewEntries, counts.Held) (1, 0) "neu gebucht, nicht wartend"
            let imported = Expect.wantSome (entryOf (keysOf giroIban [ tx ]).Head) "im Kassenbuch"
            CounterpartTakeoverFixture.expectReplaced pair imported target.Ledger before

        testCase "Scheitert das Auflösen des Ziels, bucht der ING-Abruf nichts und nennt den Satz" <| fun () ->
            let tx = umsatz (DateTime(2026, 12, 2)) -8m "Laden" (fresh "ohne Ziel")
            let giro = importAccount giroIban IngGiro (DateTime(2026, 12, 1))
            let probe = Probe([ giro ], fun _ iban -> okFor iban [ tx ])
            (probe.TargetOf giroIban).ResolveFailure <- Some "Kein YNAB-Konto für das Girokonto."
            let outcomes = probe.Run Manual |> expectRan
            Expect.equal outcomes[giroIban] (IngAccountFailed (NotBooked (TargetUnavailable "Kein YNAB-Konto für das Girokonto."))) "nicht gebucht"
            Expect.equal (ingAccountFailureText (NotBooked (TargetUnavailable "Kein YNAB-Konto für das Girokonto."))) "Kein YNAB-Konto für das Girokonto." "Satz aus Resolve"
            Expect.isNone (entryOf (keysOf giroIban [ tx ]).Head) "keine Buchung"
            Expect.equal (probe.TargetOf giroIban).CandidateReads.Value 0 "keine Kandidaten gelesen"
    ]

// ============================================
// Bankstand (ADR 0114)
// ============================================

let private bankBalanceOf (probe: Probe) (iban: string) =
    Ledger.Persistence.loadBankBalances () |> run |> Map.tryFind (probe.TargetOf iban).Ledger

[<Tests>]
let bankBalanceTests =
    // Geteilt: die In-Memory-DB. Der Abruf bucht und legt den Bankstand im echten Kassenbuch ab.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "ING-Abruf: Saldo als Bankstand je Importkonto" [

        testCase "Ein Abruf mit Saldo legt Betrag, Währung und Zeitpunkt des Abrufs für das Kassenbuch-Konto jedes Importkontos ab" <| fun () ->
            let giro = importAccount giroIban IngGiro (DateTime(2026, 12, 1))
            let extra = importAccount extraIban IngExtra (DateTime(2026, 12, 1))
            let giroTx = umsatz (DateTime(2026, 12, 2)) -12m "Bäckerei" (fresh "Saldo")
            let probe =
                Probe([ giro; extra ], fun _ iban ->
                    if iban = giroIban then okWithBalance iban [ giroTx ] "-87.65" else okWithBalance iban [] "1234.50")
            let outcomes = probe.Run Manual |> expectRan
            Expect.equal (expectBooked outcomes[giroIban]).NewEntries 1 "Girokonto gebucht"
            expectBooked outcomes[extraIban] |> ignore
            Expect.equal
                (bankBalanceOf probe giroIban)
                (Some { Amount = { Amount = -87.65m; Currency = "EUR" }; ObservedAt = now })
                "Girokonto: Saldo mit der Uhr des Abrufs, nicht dem Saldodatum der Bank"
            Expect.equal
                (bankBalanceOf probe extraIban)
                (Some { Amount = { Amount = 1234.50m; Currency = "EUR" }; ObservedAt = now })
                "Extra-Konto: eigener Saldo auf dem eigenen Kassenbuch-Konto"
            Expect.equal probe.Sidecar.Calls 2 "je Konto ein Aufruf, kein zweiter für den Saldo"
            for secret in [ "87.65"; "87,65"; "1234"; giroIban; extraIban; pin ] do
                Expect.isFalse (probe.Log.Contains secret) $"{secret} nicht im Log"

        testCase "Ohne Saldo oder mit unlesbarem Saldo wird gebucht, der alte Bankstand bleibt, genau eine Log-Zeile mit dem Grund und ohne Betrag" <| fun () ->
            let unreadable iban umsaetze =
                HttpStatusCode.OK,
                statementsBodyWith
                    (Some """{"amount":"-87,65","currency":"EUR"}""") [ "0020" ] [ Text.Encoding.UTF8.GetBytes(camtOf iban umsaetze) ]
            let cases = [ "ohne Saldo", okFor, ingBalanceMissingDetail; "unlesbar", unreadable, ingBalanceUnreadableDetail ]
            for name, answer, detail in cases do
                let giro = importAccount giroIban IngGiro (DateTime(2026, 12, 1))
                let tx = umsatz (DateTime(2026, 12, 3)) -5m "Kiosk" (fresh name)
                let withBalance = ref true
                let probe =
                    Probe([ giro ], fun _ iban -> if withBalance.Value then okWithBalance iban [] "-87.65" else answer iban [ tx ])
                probe.Run Manual |> expectRan |> ignore
                // Derselbe Probe, also dasselbe Kassenbuch-Konto, jetzt ohne lesbaren Saldo in der Antwort.
                withBalance.Value <- false
                let outcomes = probe.Run Manual |> expectRan
                Expect.equal (expectBooked outcomes[giroIban]).NewEntries 1 $"{name}: gebucht"
                let lines = probe.LogLines |> Seq.filter (fun l -> l.Contains "Bankstand") |> List.ofSeq
                Expect.equal lines [ $"Bankstand ING Girokonto nicht abgerufen ({detail}), der alte Stand bleibt." ] $"{name}: eine Zeile"
                Expect.isFalse (probe.Log.Contains "87") $"{name}: kein Betrag im Log"
                Expect.equal
                    (bankBalanceOf probe giroIban)
                    (Some { Amount = { Amount = -87.65m; Currency = "EUR" }; ObservedAt = now })
                    $"{name}: der alte Stand bleibt"

        testCase "Bucht der Abruf nicht (Ziel nicht aufgelöst), wird kein Saldo abgelegt" <| fun () ->
            let giro = importAccount giroIban IngGiro (DateTime(2026, 12, 1))
            let probe = Probe([ giro ], fun _ iban -> okWithBalance iban [ umsatz (DateTime(2026, 12, 2)) -8m "Laden" (fresh "ohne Ziel") ] "-87.65")
            (probe.TargetOf giroIban).ResolveFailure <- Some "Kein YNAB-Konto."
            let outcomes = probe.Run Manual |> expectRan
            Expect.equal outcomes[giroIban] (IngAccountFailed (NotBooked (TargetUnavailable "Kein YNAB-Konto."))) "nicht gebucht"
            Expect.isNone (bankBalanceOf probe giroIban) "kein Bankstand"

        testCase "Scheitert das Ablegen, ist das Konto trotzdem gebucht und im Log steht nur der Typ der Ausnahme" <| fun () ->
            let giro = importAccount giroIban IngGiro (DateTime(2026, 12, 1))
            let probe = Probe([ giro ], fun _ iban -> okWithBalance iban [ umsatz (DateTime(2026, 12, 2)) -9m "Markt" (fresh "Ablegen") ] "-87.65")
            probe.RecordBalance <- fun _ _ -> async { return raise (InvalidOperationException "geheimer-ausnahmetext") }
            let outcomes = probe.Run Manual |> expectRan
            Expect.equal (expectBooked outcomes[giroIban]).NewEntries 1 "gebucht"
            Expect.stringContains probe.Log "Bankstand ING Girokonto nicht abgelegt (InvalidOperationException), der alte Stand bleibt." "Typ im Log"
            Expect.isFalse (probe.Log.Contains "geheimer-ausnahmetext") "kein Ausnahmetext"
    ]

// ============================================
// Anmeldung: Ablehnung, Sperre, Gate
// ============================================

/// Gespeicherte Sperre in den Einstellungen.
type private StoredBlock =
    | StoredNone
    | StoredRefused
    | StoredWrongPassword
    | StoredUnreadable

/// Im `BankLoginGate` gemerkte Ablehnung.
type private RememberedBlock =
    | RememberedNone
    | RememberedRefused
    | RememberedWrongPassword

/// Was für den Abruf gilt, unabhängig vom Produktionscode bestimmt.
type private Situation =
    | Free
    | Refused
    | PasswordRejected

/// Orakel 1: gespeichert × gemerkt → Lage. Passwort falsch (auch unlesbar gespeichert) geht vor.
let private situationTable : ((StoredBlock * RememberedBlock) * Situation) list = [
    (StoredNone, RememberedNone), Free
    (StoredNone, RememberedRefused), Refused
    (StoredNone, RememberedWrongPassword), PasswordRejected
    (StoredRefused, RememberedNone), Refused
    (StoredRefused, RememberedRefused), Refused
    (StoredRefused, RememberedWrongPassword), PasswordRejected
    (StoredWrongPassword, RememberedNone), PasswordRejected
    (StoredWrongPassword, RememberedRefused), PasswordRejected
    (StoredWrongPassword, RememberedWrongPassword), PasswordRejected
    (StoredUnreadable, RememberedNone), PasswordRejected
    (StoredUnreadable, RememberedRefused), PasswordRejected
    (StoredUnreadable, RememberedWrongPassword), PasswordRejected
]

/// Orakel 2: Lage × Auslöser → ruft an? Sperre danach? Von Hand hebt nur eine Sperre ohne 9942 auf; ein gelungener
/// Abruf lässt keine Sperre zurück, auch keine gemerkte.
let private callTable : ((Situation * SyncTrigger) * (bool * LoginRejectionKind option)) list = [
    (Free, Manual), (true, None)
    (Free, Scheduled), (true, None)
    (Refused, Manual), (true, None)
    (Refused, Scheduled), (false, Some LoginRefused)
    (PasswordRejected, Manual), (false, Some WrongPassword)
    (PasswordRejected, Scheduled), (false, Some WrongPassword)
]

let private lookup key table = table |> List.find (fun (k, _) -> k = key) |> snd

[<Tests>]
let loginTests =
    // Geteilt: die In-Memory-DB (das Kassenbuch-Schema wird je Lauf angelegt, gebucht wird hier kaum).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "ING-Abruf: ein Anmeldeversuch je Konto, keiner nach einer Ablehnung" [

        testCase "9942 beim Girokonto: das Extra-Konto wird nicht angefragt, die Sperre steht mit Passwort falsch, das Log nennt nur den Code" <| fun () ->
            let giro = importAccount giroIban IngGiro (DateTime(2026, 12, 1))
            let extra = importAccount extraIban IngExtra (DateTime(2026, 12, 1))
            let probe = Probe([ giro; extra ], fun _ _ -> HttpStatusCode.OK, contract "login-rejected-9942.json")
            let outcomes = probe.Run Manual |> expectRan
            Expect.equal probe.Sidecar.Calls 1 "ein Aufruf"
            Expect.equal outcomes[extraIban] IngAccountNotAsked "Extra-Konto nicht angefragt"
            match outcomes[giroIban] with
            | IngAccountFailed (Rejected _ as failure) -> Expect.stringContains (ingAccountFailureText failure) "Code 9942" "9942-Meldung"
            | other -> failtestf "Ablehnung erwartet: %A" other
            let block = Expect.wantSome (storedBlock probe) "Sperre gespeichert"
            Expect.equal block.Kind WrongPassword "Passwort falsch"
            let line = probe.LogLines |> Seq.find (fun l -> l.Contains "9942")
            Expect.stringContains line "/v1/statements" "Endpunkt"
            for secret in [ userId; pin; giroIban; extraIban ] do
                Expect.isFalse (probe.Log.Contains secret) "keine Kennung, PIN oder IBAN im Log"

        testCase "Sperre ohne 9942: automatisch kein Aufruf, von Hand wird sie aufgehoben und angefragt" <| fun () ->
            let giro = importAccount giroIban IngGiro (DateTime(2026, 12, 1))
            let probe = Probe([ giro ], fun _ iban -> okFor iban [])
            probe.Values[loginBlockSettingKey] <- encodeLoginBlock { Kind = LoginRefused; Codes = [ "9800"; "9070" ]; RejectedAt = now.AddDays -1.0 }
            match probe.Run Scheduled with
            | IngFetchBlocked block -> Expect.equal block.Kind LoginRefused "gesperrt"
            | other -> failtestf "gesperrt erwartet: %A" other
            Expect.equal probe.Sidecar.Calls 0 "automatisch kein Aufruf"
            probe.Run Manual |> expectRan |> ignore
            Expect.equal probe.Sidecar.Calls 1 "von Hand angefragt"
            Expect.isNone (storedBlock probe) "Sperre aufgehoben"

        testCase "Sperre Passwort falsch: auch von Hand kein Aufruf, die 9942-Meldung" <| fun () ->
            let giro = importAccount giroIban IngGiro (DateTime(2026, 12, 1))
            let probe = Probe([ giro ], fun _ iban -> okFor iban [])
            probe.Values[loginBlockSettingKey] <- encodeLoginBlock { Kind = WrongPassword; Codes = [ "9942" ]; RejectedAt = now.AddDays -1.0 }
            for trigger in [ Manual; Scheduled ] do
                match probe.Run trigger with
                | IngFetchBlocked block -> Expect.stringContains (ingLoginRejectedText block) "Code 9942" "9942-Meldung"
                | other -> failtestf "gesperrt erwartet: %A" other
            Expect.equal probe.Sidecar.Calls 0 "kein Aufruf"

        testCase "Eine unlesbare Sperre sperrt den Abruf wie Passwort falsch" <| fun () ->
            let probe = Probe([ importAccount giroIban IngGiro (DateTime(2026, 12, 1)) ], fun _ iban -> okFor iban [])
            probe.Values[loginBlockSettingKey] <- "kein json"
            match probe.Run Manual with
            | IngFetchBlocked block -> Expect.equal block.Kind WrongPassword "wie 9942"
            | other -> failtestf "gesperrt erwartet: %A" other
            Expect.equal probe.Sidecar.Calls 0 "kein Aufruf"

        // Roman, 2026-12-02: scheitert das Schreiben der Sperre, sendete der nächste Versuch dasselbe Passwort.
        testCase "Scheitert das Schreiben der Sperre, rufen nächster Abruf und nächster Verbindungstest nicht an, bis neue Zugangsdaten gespeichert sind" <| fun () ->
            let rejectAll = ref true
            let giro = importAccount giroIban IngGiro (DateTime(2026, 12, 1))
            let probe =
                Probe([ giro ], fun path iban ->
                    if rejectAll.Value then HttpStatusCode.OK, contract "login-rejected-9942.json"
                    elif path = "/v1/accounts" then HttpStatusCode.OK, contract "accounts-ok.json"
                    else okFor iban [])
            probe.FailingWrites <- Set.ofList [ loginBlockSettingKey ]
            probe.Run Manual |> expectRan |> ignore
            Expect.equal probe.Sidecar.Calls 1 "die Ablehnung"
            Expect.isNone (storedBlock probe) "Sperre nicht gespeichert"
            Expect.stringContains probe.Log "Sperre nach Anmeldeablehnung nicht gespeichert" "Logzeile"
            rejectAll.Value <- false
            match probe.Run Manual with
            | IngFetchBlocked block -> Expect.equal block.Kind WrongPassword "im Gate gemerkt"
            | other -> failtestf "gesperrt erwartet: %A" other
            Expect.isError (testIngConnectionWith probe.SettingsPorts |> run) "Verbindungstest abgelehnt"
            Expect.equal probe.Sidecar.Calls 1 "kein weiterer Aufruf"
            Expect.isOk (saveIngCredentialsWith probe.SettingsPorts { UserId = ""; Pin = "" } |> run) "leeres Speichern"
            probe.Run Manual |> ignore
            Expect.equal probe.Sidecar.Calls 1 "leeres Speichern hebt nichts auf"
            Expect.isOk (saveIngCredentialsWith probe.SettingsPorts { UserId = ""; Pin = "neue-pin-4242" } |> run) "neue PIN"
            probe.Run Manual |> expectRan |> ignore
            Expect.equal probe.Sidecar.Calls 2 "mit neuen Zugangsdaten angefragt"

        testCase "Gespeicherte und gemerkte Sperre zusammen entscheiden, ob der Abruf anruft und welche Sperre danach gilt" <| fun () ->
            let refused codes = { Kind = LoginRefused; Codes = codes; RejectedAt = now.AddDays -1.0 }
            let wrongPassword = { Kind = WrongPassword; Codes = [ "9942" ]; RejectedAt = now.AddDays -1.0 }
            let wrong =
                [ for (stored, remembered), situation in situationTable do
                    for trigger in [ Manual; Scheduled ] do
                        let probe = Probe([ importAccount giroIban IngGiro (DateTime(2026, 12, 1)) ], fun _ iban -> okFor iban [])
                        let access = loginAccessWith probe.SettingsPorts.GetSetting |> run
                        match stored with
                        | StoredNone -> ()
                        | StoredRefused -> probe.Values[loginBlockSettingKey] <- encodeLoginBlock (refused [ "9800" ])
                        | StoredWrongPassword -> probe.Values[loginBlockSettingKey] <- encodeLoginBlock wrongPassword
                        | StoredUnreadable -> probe.Values[loginBlockSettingKey] <- "kein json"
                        match remembered with
                        | RememberedNone -> ()
                        | RememberedRefused -> probe.Gate.RememberRejection(access, refused [ "9070" ])
                        | RememberedWrongPassword -> probe.Gate.RememberRejection(access, wrongPassword)
                        let expectedCall, expectedAfter = lookup (situation, trigger) callTable
                        let result = probe.Run trigger
                        let called = probe.Sidecar.Calls = 1
                        let after = loginBlockBehindGateWith (loginBlockPortsOf probe.SettingsPorts) access |> run |> Option.map (fun b -> b.Kind)
                        let resultFits =
                            match result, expectedAfter with
                            | IngFetchRan _, _ when expectedCall -> true
                            | IngFetchBlocked block, Some kind when not expectedCall -> block.Kind = kind
                            | _ -> false
                        if called <> expectedCall || after <> expectedAfter || not resultFits then
                            yield $"%A{stored} × %A{remembered} × %A{trigger}: ruft an {called}, Sperre danach %A{after}, Ergebnis %A{result}" ]
            Expect.isEmpty wrong "abweichend vom Orakel"

        // Leitlinie: BB schickt nie ein zweites Mal ein Passwort, das die ING abgelehnt haben könnte (Review
        // banking-import-pf5n2). Weiter geht es nur, wenn der Fehler eine gelungene Anmeldung belegt oder der Dienst
        // meldet, dass er die ING nicht erreicht hat.
        testCase "Nach einem Fehler beim ersten Konto fragt der Lauf das nächste nur, wenn die Anmeldung gelang oder die ING nicht erreicht wurde" <| fun () ->
            let accountNotFound =
                """{"dialog":[{"code":"0020","text":"Angemeldet.","stage":"init"}],"order":[],"accountFound":false,"documents":[]}"""
            // Fall, Antwort für das Girokonto, nächstes Konto gefragt?
            let cases : (string * (unit -> HttpStatusCode * string) * bool) list = [
                "ING nicht erreicht (502 bank-unreachable)", (fun () -> HttpStatusCode.BadGateway, contract "error-502.json"), true
                "Konto unbekannt (accountFound false)", (fun () -> HttpStatusCode.OK, accountNotFound), true
                "Auftrag abgelehnt (9xxx im Auftrag)", (fun () -> HttpStatusCode.OK, statementsBody [ "9010" ] []), true
                "keine Antwort der ING (502 bank-timeout)", (fun () -> HttpStatusCode.BadGateway, contract "error-502-timeout.json"), false
                "Dialog abgebrochen (502 bank-dialog-failed)", (fun () -> HttpStatusCode.BadGateway, contract "error-502-dialog.json"), false
                "Anfrage abgelehnt (400)", (fun () -> HttpStatusCode.BadRequest, contract "error-400.json"), false
                "Produktnummer fehlt (503)", (fun () -> HttpStatusCode.ServiceUnavailable, contract "error-503.json"), false
                "Fehler im Dienst (500)", (fun () -> HttpStatusCode.InternalServerError, contract "error-500.json"), false
                "Antwort nicht lesbar (200 ohne JSON)", (fun () -> HttpStatusCode.OK, "kein json"), false
                "Dienst nicht erreichbar", (fun () -> raise (HttpRequestException "Verbindung abgelehnt")), false
                "Verbindung abgebrochen",
                (fun () -> raise (HttpRequestException("Verbindung abgebrochen", IOException "Verbindung zurückgesetzt"))), false
                "Ausnahme vor der Antwort", (fun () -> raise (IOException "Verbindung zurückgesetzt")), false
            ]
            let wrong =
                [ for name, giroAnswer, nextAsked in cases do
                    let giro = importAccount giroIban IngGiro (DateTime(2026, 12, 1))
                    let extra = importAccount extraIban IngExtra (DateTime(2026, 12, 1))
                    let probe = Probe([ giro; extra ], fun _ iban -> if iban = giroIban then giroAnswer () else okFor iban [])
                    let access = loginAccessWith probe.SettingsPorts.GetSetting |> run
                    let outcomes = probe.Run Manual |> expectRan
                    let giroFailed = match outcomes[giroIban] with IngAccountFailed _ -> true | _ -> false
                    let extraFits =
                        match outcomes[extraIban] with
                        | IngAccountBooked _ -> nextAsked
                        | IngAccountNotAsked -> not nextAsked
                        | IngAccountFailed _ -> false
                    let calls = probe.Sidecar.Calls
                    let blocked = (storedBlock probe).IsSome || (probe.Gate.RememberedRejection access).IsSome
                    if calls <> (if nextAsked then 2 else 1) || not giroFailed || not extraFits || blocked then
                        yield $"{name}: {calls} Aufrufe, Girokonto %A{outcomes[giroIban]}, Extra-Konto %A{outcomes[extraIban]}, Sperre {blocked}" ]
            Expect.isEmpty wrong "falsch entschieden"

        testCase "Eine Ausnahme beim Lesen der Einstellungen beendet den Lauf mit festem Satz, beide Gates sind danach frei" <| fun () ->
            let probe = Probe([ importAccount giroIban IngGiro (DateTime(2026, 12, 1)) ], fun _ iban -> okFor iban [])
            probe.FailingReads <- Set.ofList [ pinSettingKey ]
            Expect.equal (probe.Run Manual) (IngFetchFailed ingFetchFailedText) "fester Satz, keine Ausnahme"
            Expect.equal probe.Sidecar.Calls 0 "kein Aufruf"
            Expect.stringContains probe.Log "datenbank-gesperrt" "Grund im Server-Log"
            probe.FailingReads <- Set.empty
            probe.Run Scheduled |> expectRan |> ignore
            Expect.equal probe.Sidecar.Calls 1 "beide Gates wieder frei"

        testCase "Läuft für denselben Zugang schon ein Anmeldeversuch, ruft der Abruf nicht an" <| fun () ->
            let probe = Probe([ importAccount giroIban IngGiro (DateTime(2026, 12, 1)) ], fun _ iban -> okFor iban [])
            let access = loginAccessWith probe.SettingsPorts.GetSetting |> run
            let result = probe.Gate.TryRun(access, IngFetchNotConfigured "frei", async { return probe.Run Manual }) |> run
            Expect.equal result IngFetchBusy "Anmelde-Gate besetzt"
            Expect.equal probe.Sidecar.Calls 0 "kein Aufruf"

        testCase "Ohne Dienst, ohne Importkonten oder ohne Kennung oder PIN kein Aufruf" <| fun () ->
            let probe = Probe([], fun _ iban -> okFor iban [])
            Expect.equal (probe.Run Manual) (IngFetchNotConfigured ingNotConfiguredText) "keine Konten"
            let without = { probe.Ports with Settings = { probe.SettingsPorts with Sidecar = None } }
            Expect.equal (runIngFetchWith without Manual |> run) (IngFetchNotConfigured sidecarNotConfiguredText) "kein Dienst"
            Expect.equal probe.Sidecar.Calls 0 "kein Aufruf"
            for missing in [ userSettingKey; pinSettingKey ] do
                let withAccount = Probe([ importAccount giroIban IngGiro (DateTime(2026, 12, 1)) ], fun _ iban -> okFor iban [])
                withAccount.Values.TryRemove missing |> ignore
                Expect.equal (withAccount.Run Manual) (IngFetchNotConfigured ingNotConfiguredText) $"ohne {missing}"
                Expect.equal withAccount.Sidecar.Calls 0 $"ohne {missing} kein Aufruf"
    ]

// ============================================
// Depotabruf im Lauf (banking-import-rrvwj, ADR 0117 Punkt 4, ADR 0103)
// ============================================
// Der Dienst antwortet auf `/v1/holdings` mit den Vertragsdateien (erfundene ISINs, Stückzahlen und Werte); das Depot
// ist im In-Memory-Kassenbuch eingerichtet, „Depotbestand beobachten“ läuft echt mit Europe/Berlin.

/// Die erfundenen Werte aus `holdings-ok.json`.
let private okIsins = [ "XX0000000010"; "XX0000000028" ]

/// Richtet ein Depot im Kassenbuch ein (erfundene Depotnummer je Fall) und wählt es in den Einstellungen der Probe.
let private chooseDepots (probe: Probe) (count: int) : Ledger.Depot.Depot list =
    let depots =
        [ for _ in 1..count do
            let number = $"9{Random.Shared.Next(100000000, 999999999)}"
            match Ledger.CommandHandlers.setUpDepot { Bank = Ledger.Depot.IngBank; DepotNumber = number; Name = fresh "Depot rrvwj" } |> run with
            | Ok depot -> depot
            | Error errors -> failtestf "Depot nicht eingerichtet: %A" errors ]
    probe.Values[depotsSettingKey] <- encodeChosenDepots (depots |> List.map (fun d -> d.Id))
    probe.LoadDepots <- fun () -> async.Return depots
    depots

let private expectDepots (result: IngFetchRun) =
    match result with
    | IngFetchRan (_, depots) -> depots |> List.map snd
    | other -> failtestf "IngFetchRan erwartet, war %A" other

let private pathsOf (probe: Probe) = probe.Sidecar.Requests |> Seq.map fst |> List.ofSeq

/// `holdings-ok.json` mit einem anderen Gesamtwert (`:19A::HOLP`), damit die Summe der Positionswerte abweicht.
let private holdingsWithOtherTotal () =
    let ok = contract "holdings-ok.json"
    let parts = Expect.wantOk (judgeHoldings 200 ok) "holdings-ok.json lesbar"
    let lastPart = Text.Encoding.Latin1.GetString(List.last parts)
    Expect.stringContains lastPart "HOLP//EUR1545,96" "Gesamtwert im zweiten Teil"
    let changed = Text.Encoding.Latin1.GetBytes(lastPart.Replace("HOLP//EUR1545,96", "HOLP//EUR1545,97"))
    ok.Replace(Convert.ToBase64String(List.last parts), Convert.ToBase64String changed)

/// Das Depot ist bekannt, die ING schickt aber kein Dokument, nur einen Hinweis.
let private holdingsWithoutDocument =
    """{"dialog":[{"code":"0020","text":"Angemeldet.","stage":"init"}],"order":[{"code":"3955","text":"Hinweis."}],"depotFound":true,"parts":[]}"""

/// Ein Dokument ohne eine Position (`FIN`).
let private holdingsWithoutPosition =
    let document = [ ""; ":16R:GENL"; ":28E:1/ONLY"; ":13A::STAT//535"; ":98C::STAT//20261218120000"; ":16S:GENL"; "-" ]
    let part = Convert.ToBase64String(Text.Encoding.Latin1.GetBytes(String.concat "\r\n" document))
    $"""{{"dialog":[],"order":[],"depotFound":true,"parts":["{part}"]}}"""

[<Tests>]
let depotFetchTests =
    // Das Kassenbuch-Schema je Fall vor „Depot einrichten“, in der Closure (infra-sdad8).
    let testCase name body =
        testCase name (fun () ->
            Ledger.Persistence.initializeLedgerSchema ()
            body ())
    // Geteilt: die In-Memory-DB (Kassenbuch mit Depots, Depotbestand, Bankstand); Depots und Konten je Fall frisch.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "ING-Abruf: Depotbestand nach den Konten" [

        testCase "Konto und Depot: der Bestand liegt im Kassenbuch, das Auffangkonto hat die Summe der Positionswerte als Bankstand" <| fun () ->
            let giro = importAccount giroIban IngGiro (DateTime(2026, 12, 1))
            let probe =
                Probe([ giro ], fun path iban ->
                    if path = "/v1/holdings" then HttpStatusCode.OK, contract "holdings-ok.json"
                    else okFor iban [ umsatz (DateTime(2026, 12, 3)) -4.2m "Bäckerei" (fresh "Depotlauf") ])
            let depot = chooseDepots probe 1 |> List.exactlyOne
            let result = probe.Run Manual
            let counts = expectBooked ((expectRan result)[giroIban])
            match expectDepots result with
            | [ IngDepotRecorded recorded ] ->
                Expect.equal (recorded.NewSecurities |> List.map (fun a -> a.Isin)) okIsins "beide Papiere neu im Auffangkonto"
            | other -> failtestf "Depot abgelegt erwartet: %A" other
            Expect.equal (pathsOf probe) [ "/v1/statements"; "/v1/holdings" ] "erst das Konto, dann das Depot"
            let holdingsBody = probe.Sidecar.Requests |> Seq.find (fun (p, _) -> p = "/v1/holdings") |> snd
            Expect.stringContains holdingsBody $"\"depotNumber\":\"{depot.DepotNumber}\"" "Depotnummer an den Dienst"
            Expect.stringContains holdingsBody $"\"pin\":\"{pin}\"" "dieselben Zugangsdaten"
            let snapshot = Ledger.Persistence.loadDepotSnapshots depot.Id |> run |> List.exactlyOne
            // Die Positionen ganz: `observationOf` überträgt auch Kurs, Kurszeitpunkt, WKN und Einstandskurs.
            let euro amount : Money = { Amount = amount; Currency = "EUR" }
            let pricedAt = Some (Ledger.Depot.HeldAt (DateTime(2026, 12, 18, 17, 30, 0)))
            Expect.equal snapshot.Observation.Positions
                [ { Isin = "XX0000000010"; Wkn = Some "TEST01"; Name = "ERFUNDENER GELDMARKTFONDS Ä"; Quantity = 12.345m
                    Price = Some (Ledger.Depot.PricePerUnit (euro 101.23m)); PriceTime = pricedAt
                    Value = Some (euro 1249.68m); CostPrice = Some (euro 100.5m) }
                  { Isin = "XX0000000028"; Wkn = Some "TEST02"; Name = "ERFUNDENER WELTFONDS"; Quantity = 3m
                    Price = Some (Ledger.Depot.PricePerUnit (euro 98.76m)); PriceTime = pricedAt
                    Value = Some (euro 296.28m); CostPrice = None } ]
                "Positionen"
            Expect.equal snapshot.Observation.Total (Some { Amount = 1545.96m; Currency = "EUR" }) "Gesamtwert"
            let balance = Expect.wantSome (Ledger.Persistence.loadBankBalances () |> run |> Map.tryFind depot.CatchAllAccountId) "Bankstand"
            Expect.equal balance.Amount { Amount = 1545.96m; Currency = "EUR" } "Summe der Positionswerte"
            // Stichtag 18.12.2026 12:00 Berliner Zeit, als UTC.
            Expect.equal balance.ObservedAt (DateTime(2026, 12, 18, 11, 0, 0, DateTimeKind.Utc)) "Datum ist der Stichtag"
            Expect.equal (ingBankOutcomeOf result) (BankRan (counts, None)) "kein Problem"
            // Kein Bestand im Log: keine ISIN, Stückzahl, kein Wert, keine Depotnummer.
            for text in okIsins @ [ "12,345"; "12.345"; "1249,68"; "1249.68"; "296,28"; "296.28"; "1545,96"; "1545.96"; depot.DepotNumber ] do
                Expect.isFalse (probe.Log.Contains text) $"nicht im Log: {text}"

        testCase "Weicht die Summe der Positionswerte vom Gesamtwert ab, steht der feste Satz im Log, ohne Werte" <| fun () ->
            let probe = Probe([], fun path _ -> if path = "/v1/holdings" then HttpStatusCode.OK, holdingsWithOtherTotal () else HttpStatusCode.NotFound, "")
            let depot = chooseDepots probe 1 |> List.exactlyOne
            match probe.Run Manual |> expectDepots with
            | [ IngDepotRecorded _ ] -> ()
            | other -> failtestf "Depot abgelegt erwartet: %A" other
            Expect.contains (List.ofSeq probe.LogLines) "ING: Depotbestand gelesen, die Summe der Positionswerte weicht vom Gesamtwert ab." "Satz im Log"
            for text in okIsins @ [ "1545,97"; "1545.97"; "1545,96"; depot.DepotNumber ] do
                Expect.isFalse (probe.Log.Contains text) $"nicht im Log: {text}"

        testCase "Lehnt die ING die Anmeldung beim Konto ab, bleibt das Depot nicht angefragt, kein Aufruf an /v1/holdings" <| fun () ->
            let giro = importAccount giroIban IngGiro (DateTime(2026, 12, 1))
            let probe = Probe([ giro ], fun _ _ -> HttpStatusCode.OK, contract "login-rejected-9942.json")
            let depot = chooseDepots probe 1 |> List.exactlyOne
            Expect.equal (probe.Run Manual |> expectDepots) [ IngDepotNotAsked ] "Depot nicht angefragt"
            Expect.equal (pathsOf probe) [ "/v1/statements" ] "kein Aufruf an /v1/holdings"
            Expect.isEmpty (Ledger.Persistence.loadDepotSnapshots depot.Id |> run) "kein Bestand"

        // Das erste Konto ist gebucht und belegt die Anmeldung; erst die Zeitüberschreitung beim zweiten hält den Lauf an.
        testCase "Bleibt beim zweiten Konto unklar, ob die Anmeldung ankam, wird das Depot nicht angefragt, obwohl das erste Konto gebucht ist" <| fun () ->
            let giro = importAccount giroIban IngGiro (DateTime(2026, 12, 1))
            let extra = importAccount extraIban IngExtra (DateTime(2026, 12, 1))
            let probe =
                Probe([ giro; extra ], fun path iban ->
                    if path = "/v1/holdings" then HttpStatusCode.OK, contract "holdings-ok.json"
                    elif iban = giroIban then okFor iban [ umsatz (DateTime(2026, 12, 3)) -2.4m "Bäcker" (fresh "vor Zeitüberschreitung") ]
                    else HttpStatusCode.BadGateway, contract "error-502-timeout.json")
            chooseDepots probe 1 |> ignore
            let result = probe.Run Manual
            let outcomes = expectRan result
            expectBooked (outcomes[giroIban]) |> ignore
            Expect.equal outcomes[extraIban] (IngAccountFailed NoAnswer) "keine Antwort beim Extra-Konto"
            Expect.equal (expectDepots result) [ IngDepotNotAsked ] "Depot nicht angefragt"
            Expect.equal (pathsOf probe) [ "/v1/statements"; "/v1/statements" ] "kein Aufruf an /v1/holdings"

        testCase "Kennt die ING das Konto nicht, ist die Anmeldung belegt und das Depot wird gefragt" <| fun () ->
            let accountNotFound =
                """{"dialog":[{"code":"0020","text":"Angemeldet.","stage":"init"}],"order":[],"accountFound":false,"documents":[]}"""
            let giro = importAccount giroIban IngGiro (DateTime(2026, 12, 1))
            let probe =
                Probe([ giro ], fun path _ ->
                    if path = "/v1/holdings" then HttpStatusCode.OK, contract "holdings-ok.json" else HttpStatusCode.OK, accountNotFound)
            chooseDepots probe 1 |> ignore
            let result = probe.Run Manual
            Expect.equal ((expectRan result)[giroIban]) (IngAccountFailed (ServiceFailed IngAccountNotFound)) "Konto unbekannt"
            match expectDepots result with
            | [ IngDepotRecorded _ ] -> ()
            | other -> failtestf "Depot abgelegt erwartet: %A" other
            Expect.equal (pathsOf probe) [ "/v1/statements"; "/v1/holdings" ] "das Depot wird gefragt"

        testCase "Antwortet die ING beim ersten Depot nicht, wird das zweite nicht angefragt und der Satz steht im Ergebnis" <| fun () ->
            let probe = Probe([], fun _ _ -> HttpStatusCode.BadGateway, contract "holdings-timeout.json")
            chooseDepots probe 2 |> ignore
            let result = probe.Run Manual
            Expect.equal (expectDepots result) [ IngDepotFailed DepotNoAnswer; IngDepotNotAsked ] "erstes ohne Antwort, zweites nicht angefragt"
            Expect.equal (pathsOf probe) [ "/v1/holdings" ] "genau ein Aufruf an /v1/holdings"
            Expect.equal (ingBankOutcomeOf result) (BankRan (emptyFetchCounts, Some (ingDepotFailureText DepotNoAnswer))) "Satz im Ergebnis"
            Expect.isNone (storedBlock probe) "keine Sperre"

        testCase "Legt das Kassenbuch den Bestand nicht ab, steht der feste Satz im Ergebnis und keine ISIN im Log" <| fun () ->
            let failures : (string * (Ledger.Depot.DepotHoldingsObservation -> Async<Result<Ledger.Depot.DepotHoldingsRecorded, string>>)) list = [
                "Ablehnung", fun _ -> async.Return (Error "Das Depot ist nicht bekannt.")
                "Ausnahme", fun _ -> async { return raise (InvalidOperationException "Papier XX0000000010 doppelt") } ]
            for name, recordDepot in failures do
                let probe = Probe([], fun _ _ -> HttpStatusCode.OK, contract "holdings-ok.json")
                chooseDepots probe 1 |> ignore
                probe.RecordDepot <- recordDepot
                let result = probe.Run Manual
                Expect.equal (expectDepots result) [ IngDepotFailed (DepotNotStored HoldingsNotRecorded) ] $"{name}: nicht abgelegt"
                Expect.equal (ingBankOutcomeOf result) (BankRan (emptyFetchCounts, Some (holdingsProblemText ImportBank.Ing HoldingsNotRecorded))) $"{name}: fester Satz"
                for isin in okIsins do
                    Expect.isFalse (probe.Log.Contains isin) $"{name}: keine ISIN im Log"

        testCase "Belegt kein Konto die Anmeldung (ING nicht erreicht), wird das Depot nicht angefragt" <| fun () ->
            let giro = importAccount giroIban IngGiro (DateTime(2026, 12, 1))
            let probe = Probe([ giro ], fun _ _ -> HttpStatusCode.BadGateway, contract "error-502.json")
            chooseDepots probe 1 |> ignore
            Expect.equal (probe.Run Manual |> expectDepots) [ IngDepotNotAsked ] "Depot nicht angefragt"
            Expect.equal (pathsOf probe) [ "/v1/statements" ] "kein Aufruf an /v1/holdings"

        testCase "Scheitert das Depot, gelten die Konten und das Problem steht als fester Satz im Ergebnis der ING" <| fun () ->
            let giro = importAccount giroIban IngGiro (DateTime(2026, 12, 1))
            let probe =
                Probe([ giro ], fun path iban ->
                    if path = "/v1/holdings" then HttpStatusCode.OK, contract "holdings-depot-unbekannt.json"
                    else okWithBalance iban [ umsatz (DateTime(2026, 12, 3)) -5.5m "Laden" (fresh "Depot scheitert") ] "100.00")
            let depot = chooseDepots probe 1 |> List.exactlyOne
            let result = probe.Run Manual
            let counts = expectBooked ((expectRan result)[giroIban])
            Expect.equal counts.NewEntries 1 "Konto gebucht"
            Expect.isSome (bankBalanceOf probe giroIban) "Bankstand des Kontos abgelegt"
            Expect.equal (expectDepots result) [ IngDepotFailed (DepotServiceFailed DepotNotFound) ] "Depot gescheitert"
            Expect.equal (ingBankOutcomeOf result) (BankRan (counts, Some (ingDepotFailureText (DepotServiceFailed DepotNotFound)))) "Problem im Ergebnis"
            Expect.isEmpty (Ledger.Persistence.loadDepotSnapshots depot.Id |> run) "kein Bestand"
            Expect.isNone (Ledger.Persistence.loadBankBalances () |> run |> Map.tryFind depot.CatchAllAccountId) "kein Bankstand des Depots"

        testCase "Scheitert ein Depot mit unlesbarem MT535, läuft das nächste Depot" <| fun () ->
            let calls = ref 0
            let broken = """{"dialog":[{"code":"0020","text":"Angemeldet.","stage":"init"}],"order":[],"depotFound":true,"parts":["S2VpbiBNVDUzNQ=="]}"""
            let probe =
                Probe([], fun path _ ->
                    if path = "/v1/holdings" then
                        (if Interlocked.Increment calls = 1 then HttpStatusCode.OK, broken else HttpStatusCode.OK, contract "holdings-ok.json")
                    else HttpStatusCode.NotFound, "")
            chooseDepots probe 2 |> ignore
            match probe.Run Manual |> expectDepots with
            | [ IngDepotFailed (DepotNotStored (HoldingsUnreadable _)); IngDepotRecorded _ ] -> ()
            | other -> failtestf "erstes unlesbar, zweites abgelegt erwartet: %A" other

        // Bug (banking-import-k8j3r): null Teile galten bei der ING als leeres Depot. BB hätte den Bankstand jedes Kontos
        // auf 0 gesetzt und zum Monatswechsel den ganzen Depotwert abgebucht.
        testCase "Schickt die ING zu einem Depot kein Dokument, ist das ein Fehler: der letzte Bestand bleibt stehen, das nächste Depot läuft" <| fun () ->
            let calls = ref 0
            let probe =
                Probe([], fun _ _ ->
                    HttpStatusCode.OK, (if Interlocked.Increment calls = 3 then holdingsWithoutDocument else contract "holdings-ok.json"))
            let first = chooseDepots probe 2 |> List.head
            let stored () =
                (Ledger.Persistence.loadDepotSnapshots first.Id |> run |> List.exactlyOne).Observation,
                Ledger.Persistence.loadBankBalances () |> run |> Map.tryFind first.CatchAllAccountId
            probe.Run Scheduled |> ignore
            let before = stored ()
            Expect.equal (fst before).Positions.Length 2 "der erste Lauf legt den Bestand ab"
            let result = probe.Run Scheduled
            match expectDepots result with
            | [ IngDepotFailed (DepotServiceFailed HoldingsNotDelivered); IngDepotRecorded _ ] -> ()
            | other -> failtestf "erstes nicht geliefert, zweites abgelegt erwartet: %A" other
            Expect.equal
                (ingBankOutcomeOf result)
                (BankRan (emptyFetchCounts, Some "Depotbestand nicht abgerufen: Die ING hat keinen Bestand geliefert."))
                "Satz im Ergebnis"
            Expect.equal (stored ()) before "Bestand und Bankstand unverändert"
            Expect.isNone (storedBlock probe) "keine Sperre"

        testCase "Ein Dokument ohne Position ist ein leeres Depot: kein Papier, Bankstand 0" <| fun () ->
            let calls = ref 0
            let probe =
                Probe([], fun _ _ ->
                    HttpStatusCode.OK, (if Interlocked.Increment calls = 2 then holdingsWithoutPosition else contract "holdings-ok.json"))
            let depot = chooseDepots probe 1 |> List.exactlyOne
            probe.Run Scheduled |> ignore
            Expect.equal (ingBankOutcomeOf (probe.Run Scheduled)) (BankRan (emptyFetchCounts, None)) "kein Problem"
            Expect.isEmpty (Ledger.Persistence.loadDepotSnapshots depot.Id |> run |> List.exactlyOne).Observation.Positions "keine Position"
            let balance = Expect.wantSome (Ledger.Persistence.loadBankBalances () |> run |> Map.tryFind depot.CatchAllAccountId) "Bankstand"
            Expect.equal balance.Amount { Amount = 0m; Currency = "EUR" } "Bankstand 0"

        // banking-import-khyrs: ein Depot der Consorsbank nimmt nie einen Bestand der ING.
        testCase "Ein Depot der Consorsbank unter den gewählten Depots wird bei der ING nicht abgerufen" <| fun () ->
            let probe = Probe([], fun _ _ -> HttpStatusCode.OK, contract "holdings-ok.json")
            let ing = chooseDepots probe 1 |> List.exactlyOne
            let consors = { ing with Id = Ledger.Depot.DepotId (Guid.NewGuid()); Bank = Ledger.Depot.ConsorsBank }
            probe.LoadDepots <- fun () -> async.Return [ consors; ing ]
            probe.Values[depotsSettingKey] <- encodeChosenDepots [ consors.Id; ing.Id ]
            match probe.Run Manual with
            | IngFetchRan ([], [ depot, IngDepotRecorded _ ]) -> Expect.equal depot.Id ing.Id "nur das Depot der ING"
            | other -> failtestf "nur das ING-Depot erwartet: %A" other
            Expect.equal probe.Sidecar.Calls 1 "ein Aufruf"

        testCase "Ohne Importkonto ist das Depot der erste Aufruf" <| fun () ->
            let probe = Probe([], fun path _ -> if path = "/v1/holdings" then HttpStatusCode.OK, contract "holdings-ok.json" else HttpStatusCode.NotFound, "")
            let depot = chooseDepots probe 1 |> List.exactlyOne
            match probe.Run Manual with
            | IngFetchRan ([], [ _, IngDepotRecorded _ ]) -> ()
            | other -> failtestf "nur das Depot erwartet: %A" other
            Expect.equal (pathsOf probe) [ "/v1/holdings" ] "das Depot ist der erste und einzige Aufruf"
            Expect.equal (Ledger.Persistence.loadDepotSnapshots depot.Id |> run).Length 1 "Bestand abgelegt"

        testCase "Lehnt die ING die Anmeldung beim ersten Depot ab, ist die Sperre gesetzt und das zweite Depot nicht angefragt" <| fun () ->
            let probe = Probe([], fun _ _ -> HttpStatusCode.OK, contract "holdings-login-rejected.json")
            chooseDepots probe 2 |> ignore
            let result = probe.Run Manual
            match expectDepots result with
            | [ IngDepotFailed (DepotRejected block); IngDepotNotAsked ] -> Expect.equal block.Codes [ "9800"; "9942" ] "Codes"
            | other -> failtestf "Ablehnung, dann nicht angefragt erwartet: %A" other
            Expect.equal (pathsOf probe) [ "/v1/holdings" ] "ein Aufruf"
            let block = Expect.wantSome (storedBlock probe) "Sperre gespeichert"
            Expect.equal block.Kind WrongPassword "Passwort falsch"
            Expect.stringContains (probe.LogLines |> Seq.find (fun l -> l.Contains "9942")) "/v1/holdings" "Endpunkt im Log"
            // Der nächste Lauf fragt nicht mehr an.
            match probe.Run Scheduled with
            | IngFetchBlocked _ -> ()
            | other -> failtestf "gesperrt erwartet: %A" other
            Expect.equal probe.Sidecar.Calls 1 "kein zweiter Versuch"

        testCase "Unbekanntes Depot und abgelehnter Auftrag (9210 mit depotFound false) haben verschiedene Sätze" <| fun () ->
            let failureFor file =
                let probe = Probe([], fun _ _ -> HttpStatusCode.OK, contract file)
                chooseDepots probe 1 |> ignore
                match probe.Run Manual |> expectDepots with
                | [ IngDepotFailed failure ] -> failure
                | other -> failtestf "%s: gescheitert erwartet: %A" file other
            let unknown = failureFor "holdings-depot-unbekannt.json"
            let rejected = failureFor "holdings-abgelehnt.json"
            Expect.equal unknown (DepotServiceFailed DepotNotFound) "unbekanntes Depot"
            Expect.equal rejected (DepotServiceFailed (OrderRejected [ "9210" ])) "Ablehnung im Auftrag"
            Expect.notEqual (ingDepotFailureText unknown) (ingDepotFailureText rejected) "verschiedene Sätze"
            Expect.stringContains (ingDepotFailureText unknown) "kennt das Depot" "Satz zum unbekannten Depot"
            Expect.stringContains (ingDepotFailureText rejected) "Code 9210" "Satz zur Ablehnung"

        // Bug aus dem Review zu banking-import-rrvwj: warf das Laden der Depots, endete der ganze Lauf in
        // `IngFetchFailed` und kein Konto wurde gebucht.
        testCase "Scheitert das Laden der Depots, werden die Konten trotzdem gebucht, im Log steht nur der Typ der Ausnahme" <| fun () ->
            let giro = importAccount giroIban IngGiro (DateTime(2026, 12, 1))
            let probe =
                Probe([ giro ], fun path iban ->
                    if path = "/v1/holdings" then HttpStatusCode.OK, contract "holdings-ok.json"
                    else okFor iban [ umsatz (DateTime(2026, 12, 3)) -3.1m "Kiosk" (fresh "Depots unlesbar") ])
            chooseDepots probe 1 |> ignore
            probe.LoadDepots <- fun () -> async { return raise (InvalidOperationException "kassenbuch-geheim") }
            match probe.Run Manual with
            | IngFetchRan ([ _, IngAccountBooked counts ], []) -> Expect.equal counts.NewEntries 1 "Konto gebucht"
            | other -> failtestf "Konto gebucht, keine Depots erwartet: %A" other
            Expect.equal (pathsOf probe) [ "/v1/statements" ] "kein Aufruf an /v1/holdings"
            Expect.stringContains probe.Log "InvalidOperationException" "Typ der Ausnahme im Log"
            Expect.isFalse (probe.Log.Contains "kassenbuch-geheim") "keine Meldung der Ausnahme im Log"

        testCase "Scheitert das Laden der Depots ohne Importkonto, endet der Lauf mit dem festen Satz, nicht mit fehlender Einrichtung" <| fun () ->
            let probe = Probe([], fun _ _ -> HttpStatusCode.OK, contract "holdings-ok.json")
            chooseDepots probe 1 |> ignore
            probe.LoadDepots <- fun () -> async { return raise (InvalidOperationException "kassenbuch-geheim") }
            Expect.equal (probe.Run Manual) (IngFetchFailed ingFetchFailedText) "fester Satz"
            Expect.equal probe.Sidecar.Calls 0 "kein Aufruf"

        testCase "Ohne Importkonto, aber mit gewähltem Depot ist die ING eingerichtet, ohne beides nicht" <| fun () ->
            let probe = Probe([], fun _ _ -> HttpStatusCode.OK, contract "holdings-ok.json")
            Expect.isFalse (ingIsSetUpWith probe.SettingsPorts |> run) "ohne Konto und Depot nicht eingerichtet"
            Expect.equal (probe.Run Manual) (IngFetchNotConfigured ingNotConfiguredText) "ohne beides kein Lauf"
            chooseDepots probe 1 |> ignore
            Expect.isTrue (ingIsSetUpWith probe.SettingsPorts |> run) "mit Depot eingerichtet"
            Expect.equal probe.Sidecar.Calls 0 "die Prüfung ruft die ING nicht an"
    ]

// ============================================
// Live-Sonde (Test-Doktrin Punkt 12)
// ============================================

/// `.env` im Repo-Wurzelverzeichnis, wie in `YnabIntegrationTests`.
let private dotEnv () : Map<string, string> =
    let path = Path.Combine(repoRoot, ".env")
    if not (File.Exists path) then Map.empty
    else
        File.ReadAllLines path
        |> Array.filter (fun line -> not (String.IsNullOrWhiteSpace line) && not (line.TrimStart().StartsWith "#"))
        |> Array.choose (fun line ->
            match line.Split('=', 2) with
            | [| key; value |] -> Some (key.Trim(), value.Trim())
            | _ -> None)
        |> Map.ofArray

let private shouldRunIntegrationTests () =
    (dotEnv ()).TryFind "RUN_INTEGRATION_TESTS" |> Option.exists (fun v -> v.ToLowerInvariant() = "true")
    || Environment.GetEnvironmentVariable "RUN_INTEGRATION_TESTS" = "true"

/// `ING_PROBE` zählt nur aus der Prozess-Umgebung, nie aus `.env`: jeder Lauf der Sonde ist ein Anmeldeversuch.
let private ingProbeSelected () = Environment.GetEnvironmentVariable "ING_PROBE" = "1"

[<Tests>]
let liveProbeTests =
    // Geteilt: die In-Memory-DB (Kassenbuch-Abgleich über `knownImports`); gebucht wird nichts.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "ING-Abruf: Live-Sonde gegen den lokalen FinTS-Dienst (requires .env)" [
        // Doktrin Punkt 3: Beleg für den Weg Dienst, CAMT-Leser, Schlüssel und Stichtag mit echten Daten. Nie mit
        // falschem Passwort: lehnt die ING die Kontenliste ab, endet die Sonde ohne weiteren Versuch.
        testCase "Ein Abruf mit den Zugangsdaten aus .env meldet je Konto nur Zählungen und bucht nichts" <| fun () ->
            if not (shouldRunIntegrationTests ()) then
                Tests.skiptest "RUN_INTEGRATION_TESTS nicht gesetzt: keine Sonde"
            if not (ingProbeSelected ()) then
                Tests.skiptest "ING_PROBE=1 nicht gesetzt: kein Anmeldeversuch bei der ING"
            let env = dotEnv ()
            match env.TryFind "ING_FINTS_USER", env.TryFind "ING_FINTS_PIN" with
            | Some user, Some secret ->
                let url = env.TryFind "FINTS_SIDECAR_URL" |> Option.defaultValue "http://127.0.0.1:5091"
                let http = new HttpClient()
                http.Timeout <- TimeSpan.FromMinutes 5.0
                let endpoint = Expect.wantSome (endpointFrom (fun _ -> url) http) "Adresse des Dienstes"
                match fetchAccountsWith endpoint user secret |> run with
                | Error (LoginRejectedAtDialog codes) -> failtestf "Anmeldung abgelehnt (Code %s), die Sonde versucht es nicht noch einmal" (joinCodes codes)
                | Error error -> failtestf "Kontenliste: %s" (sidecarErrorText ImportBank.Ing error)
                | Ok bankAccounts ->
                    let chosen =
                        bankAccounts
                        |> List.map (fun listed -> listed.Account)
                        |> List.filter (fun a -> a.StatementsAllowed)
                        |> List.groupBy (fun a -> Server.Validation.ingAccountKindOf a.ProductName)
                        |> List.map (fun (kind, accounts) ->
                            { Iban = accounts.Head.Iban
                              Label = accounts.Head.ProductName
                              Kind = kind
                              YnabAccountId = YnabAccountId (Guid.NewGuid())
                              StartDate = DateTime(2000, 1, 1) })
                    let values = Collections.Concurrent.ConcurrentDictionary<string, string>()
                    values[userSettingKey] <- user
                    values[pinSettingKey] <- secret
                    values[importAccountsSettingKey] <- encodeImportAccounts chosen
                    let settingsPorts : IngSettingsPorts = {
                        GetSetting = fun key -> async { return (match values.TryGetValue key with | true, v -> Some v | _ -> None) }
                        SetSetting = fun key value _ -> async { values[key] <- value }
                        SetPlainSettings = fun pairs -> async { for key, value in pairs do values[key] <- value }
                        DeleteSetting = fun key -> async { values.TryRemove key |> ignore }
                        Sidecar = Some endpoint
                        HasEncryptionKey = true
                        MirroredYnabAccounts = fun _ -> async.Return Set.empty
                        LoadDepots = fun () -> async.Return []
                        LoadLedgerAccounts = fun () -> async.Return []
                        SetUpDepot = fun _ -> async.Return (Error [ "kein Kassenbuch im Test" ])
                        Log = printfn "%s"
                        Now = fun () -> DateTime.UtcNow
                        LoginGate = BankLoginGate() }
                    // Kassenbuch als Fake: jeder Kandidat gilt als gebucht oder wartend, nichts wird geschrieben.
                    let bookNothing _ _ (candidates: Ledger.CommandHandlers.ImportCandidate list) = async {
                        let outcomes =
                            candidates
                            |> List.map (fun c ->
                                c.Prepared.TransactionId,
                                match c.Hold with
                                | Some _ -> Ledger.CommandHandlers.HeldAsPossibleDuplicate (Ledger.Events.newEntryId ())
                                | None -> Ledger.CommandHandlers.BookedInBbOnly (Ledger.Events.newEntryId ()))
                            |> Map.ofList
                        return ({ Outcomes = outcomes; BudgetAxis = Ledger.Domain.InBudget } : Ledger.CommandHandlers.ImportPushResult) }
                    let today = DateTime.Today
                    let ports : IngImportPorts = {
                        Import = {
                            Gate = new SemaphoreSlim(1, 1)
                            Sources = { Bank = Unchecked.defaultof<_>; LoadRules = fun () -> async.Return [] }
                            Ing = fintsNotSetUp
                            Consors = fintsNotSetUp
                            Sessions = Unchecked.defaultof<_>
                            LoadSettings = fun () -> failwith "der ING-Abruf liest keine Comdirect-Einstellungen"
                            Target = Unchecked.defaultof<_>
                            BookImports = bookNothing
                            LastStart = ref None
                            Clock = fun () -> DateTime.UtcNow
                            Today = fun () -> today
                            DuplicateCandidates = fun _ _ -> async.Return []
                            BankBalance = { Record = (fun _ _ -> async.Return ()); Log = ignore }
                            Log = ignore }
                        Settings = settingsPorts
                        TargetOf = fun account ->
                            { Name = "ING " + kindName account.Kind
                              Resolve = fun () -> async {
                                  return Ok { LedgerAccountId = Ledger.Events.newLedgerAccountId () } } }
                        BookedOf = fun account days -> Ledger.Persistence.loadIngBookedEntries account days.From days.To
                        RecordDepotHoldings = fun _ -> async.Return (Error "die Sonde schreibt keinen Depotbestand") }
                    Ledger.Persistence.initializeLedgerSchema ()
                    match runIngFetchWith ports Manual |> run with
                    | IngFetchRan (outcomes, _) ->
                        for account, outcome in outcomes do
                            printfn "ING-Sonde %A (%s Tage): %A" account.Kind (string (windowDaysOf account.Kind)) outcome
                        Expect.all outcomes (fun (_, o) -> match o with IngAccountBooked _ -> true | _ -> false) "jedes Konto gelesen"
                    | other -> failtestf "Lauf: %A" other
            | _ -> Tests.skiptest "ING_FINTS_USER oder ING_FINTS_PIN fehlt in .env"
    ]

// ============================================
// Bei der ING geändert? (banking-import-qyasr, ADR 0102 Punkt 4)
// ============================================

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

/// Eine gebuchte ING-Buchung, wie die Lesesicht sie liefert.
let private bookedEntry (key: string) (day: DateTime) (amount: decimal) (payee: string) : Ledger.Persistence.IngBookedEntry =
    { EntryId = Ledger.Events.newEntryId ()
      ImportId = key
      BookingDate = day
      Amount = eur amount
      Payee = Some payee
      YnabTransactionId = Some $"ynab-{key}"
      MergedInYnab = false }

/// Ein neuer Umsatz mit diesem Schlüssel, so wie `planImport` ihn in `ToBook` liefert.
let private freshTx (key: string) (day: DateTime) (amount: decimal) : SyncTransaction =
    { Transaction =
        { Id = TransactionId key; BookingDate = day; Amount = eur amount; Payee = Some "Neu"; Memo = ""; Reference = ""; RawData = "" }
      Status = Pending
      CategoryId = None
      CategoryName = None
      MatchedRuleId = None
      PayeeOverride = None
      ExternalLinks = []
      DuplicateStatus =
        NotDuplicate
      Splits = None
      SuggestedByOrderId = None
      ReviewSteps = [] }

let private checkNov = { From = DateTime(2026, 9, 1); To = DateTime(2026, 11, 22) }

[<Tests>]
let changedAtIngPureTests =
    testList "Bei der ING geändert? (rein)" [
        test "Fehlt der Schlüssel einer gebuchten Buchung und kommt eine neue mit gleichem Tag und Betrag, wartet die neue mit der alten als Treffer" {
            let old = bookedEntry "ING:a" (DateTime(2026, 11, 10)) -12.30m "Bäckerei Beispiel"
            let result = changedAtIng checkNov [ old ] (Set.ofList [ "ING:b" ]) [ freshTx "ING:b" (DateTime(2026, 11, 10)) -12.30m ]
            Expect.equal result.VanishedKeys 1 "ein Schlüssel verschwunden"
            let hold = Expect.wantSome (result.Holds.TryFind (TransactionId "ING:b")) "B wartet"
            Expect.equal hold.MatchEntryId (Some old.EntryId) "die alte ist der Treffer"
            Expect.equal hold.MatchYnabTransactionId "ynab-ING:a" "YNAB-Id der alten"
            Expect.equal
                hold.Reason
                "Bei der ING geändert? Die ING liefert die Buchung vom 10.11.2026 über -12,30 € (Bäckerei Beispiel) nicht mehr, diese hier hat denselben Tag und Betrag."
                "Grund"
            Expect.equal (hold.Match.Date, hold.Match.Amount, hold.Match.Payee) (old.BookingDate, old.Amount, old.Payee) "Schnappschuss der alten"
        }

        test "Der Grund schreibt einen Betrag ab 1.000 € mit Tausenderpunkt" {
            let old = bookedEntry "ING:a" (DateTime(2026, 11, 10)) -1234.5m "Möbelhaus Beispiel"
            Expect.equal
                (changedAtIngReason old)
                "Bei der ING geändert? Die ING liefert die Buchung vom 10.11.2026 über -1.234,50 € (Möbelhaus Beispiel) nicht mehr, diese hier hat denselben Tag und Betrag."
                "Grund"
        }

        test "Beim Extra-Konto beginnt der Prüfbereich am Tag nach dem ältesten Tag des Jahresfensters" {
            let today = DateTime(2026, 11, 22)
            let extra = importAccount extraIban IngExtra (DateTime(2020, 1, 1))
            Expect.equal (checkDaysOf today extra) { From = DateTime(2025, 11, 23); To = today } "365 Tage zurück, ohne den ältesten"
        }

        test "Eine alte ohne YNAB-Id ergibt einen leeren Treffer in YNAB, ohne Payee steht „ohne Payee“" {
            let old = { bookedEntry "ING:a" (DateTime(2026, 11, 10)) -5m "x" with YnabTransactionId = None; Payee = None }
            let result = changedAtIng checkNov [ old ] Set.empty [ freshTx "ING:b" (DateTime(2026, 11, 10)) -5m ]
            let hold = result.Holds[TransactionId "ING:b"]
            Expect.equal hold.MatchYnabTransactionId "" "leer"
            Expect.stringContains hold.Reason "(ohne Payee)" "ohne Payee"
        }

        test "Anderer Tag oder anderer Betrag ist kein Treffer, gezählt wird der verschwundene Schlüssel trotzdem" {
            let old = bookedEntry "ING:a" (DateTime(2026, 11, 10)) -12.30m "x"
            let fresh = [ freshTx "ING:b" (DateTime(2026, 11, 11)) -12.30m; freshTx "ING:c" (DateTime(2026, 11, 10)) -12.31m ]
            let result = changedAtIng checkNov [ old ] Set.empty fresh
            Expect.isEmpty result.Holds "kein Treffer"
            Expect.equal result.VanishedKeys 1 "gezählt"
        }

        test "Am ältesten Tag des Fensters und vor dem Stichtag zählt nichts und wartet nichts, am Tag danach schon" {
            let today = DateTime(2026, 11, 22)
            let oldest = fst (fetchWindowOf today IngGiro)
            let giroFrom (start: DateTime) = importAccount giroIban IngGiro start
            let farBack = checkDaysOf today (giroFrom (DateTime(2026, 1, 1)))
            Expect.equal farBack { From = oldest.AddDays 1.0; To = today } "ab dem Tag nach dem ältesten"
            for day, expected in [ oldest, 0; oldest.AddDays 1.0, 1 ] do
                let result = changedAtIng farBack [ bookedEntry "ING:a" day -7m "x" ] Set.empty [ freshTx "ING:b" day -7m ]
                Expect.equal (result.VanishedKeys, result.Holds.Count) (expected, expected) $"am {day:d}"
            let stichtag = DateTime(2026, 11, 1)
            let fromStart = checkDaysOf today (giroFrom stichtag)
            Expect.equal fromStart { From = stichtag; To = today } "ab dem Stichtag"
            for day, expected in [ stichtag.AddDays -1.0, 0; stichtag, 1 ] do
                let result = changedAtIng fromStart [ bookedEntry "ING:a" day -7m "x" ] Set.empty [ freshTx "ING:b" day -7m ]
                Expect.equal (result.VanishedKeys, result.Holds.Count) (expected, expected) $"am {day:d}"
        }

        test "Zwei verschwundene und eine neue mit gleichem Tag und Betrag: die neue wartet einmal, gepaart mit der ersten nach Schlüssel" {
            let day = DateTime(2026, 11, 10)
            let first = bookedEntry "ING:1" day -9m "erste"
            let second = bookedEntry "ING:2" day -9m "zweite"
            let result = changedAtIng checkNov [ second; first ] Set.empty [ freshTx "ING:9" day -9m ]
            Expect.equal result.VanishedKeys 2 "beide gezählt"
            Expect.equal (result.Holds |> Map.toList |> List.map (fun (id, h) -> id, h.MatchEntryId)) [ TransactionId "ING:9", Some first.EntryId ] "einmal, mit der ersten"
        }

        test "Zwei verschwundene und zwei neue paaren sich in fester Reihenfolge, je eine mit einer" {
            let day = DateTime(2026, 11, 10)
            let first = bookedEntry "ING:1" day -9m "erste"
            let second = bookedEntry "ING:2" day -9m "zweite"
            let result = changedAtIng checkNov [ second; first ] Set.empty [ freshTx "ING:y" day -9m; freshTx "ING:x" day -9m ]
            Expect.equal (result.Holds[TransactionId "ING:x"]).MatchEntryId (Some first.EntryId) "x mit der ersten"
            Expect.equal (result.Holds[TransactionId "ING:y"]).MatchEntryId (Some second.EntryId) "y mit der zweiten"
        }

        test "Eine in YNAB zusammengelegte verschwundene wird gezählt, ist aber kein Treffer" {
            let day = DateTime(2026, 11, 10)
            let merged = { bookedEntry "ING:a" day -4m "x" with MergedInYnab = true }
            let result = changedAtIng checkNov [ merged ] Set.empty [ freshTx "ING:b" day -4m ]
            Expect.equal result.VanishedKeys 1 "gezählt"
            Expect.isEmpty result.Holds "kein Treffer"
        }

        // intakt: eine echte zweite Buchung mit gleichem Tag und Betrag darf nicht warten, solange nichts verschwand.
        test "Ist kein Schlüssel verschwunden, wartet auch eine neue Buchung mit gleichem Tag und Betrag nicht" {
            let day = DateTime(2026, 11, 10)
            let old = bookedEntry "ING:a" day -3m "x"
            let result = changedAtIng checkNov [ old ] (Set.ofList [ "ING:a"; "ING:b" ]) [ freshTx "ING:b" day -3m ]
            Expect.equal result { Holds = Map.empty; VanishedKeys = 0 } "nichts"
        }
    ]

let private discardNow = DateTime(2026, 12, 5, 9, 0, 0, DateTimeKind.Utc)

let private appendEvent (entryId: Ledger.Events.EntryId) (body: Ledger.Events.LedgerEventBody) =
    Ledger.Persistence.appendAndApply [ { EntryId = entryId; OccurredAt = discardNow; Actor = romanInBb; Body = body } ] |> run

let private heldPayloadOf (entryId: Ledger.Events.EntryId) =
    eventsOf entryId
    |> List.pick (fun e -> match e.Body with Ledger.Events.EntryHeldAsPossibleDuplicate p -> Some p | _ -> None)

/// Eine eigene In-Memory-Datenbank mit `events` und den Kassenbuch-Tabellen, getrennt von der geteilten Testdatenbank:
/// für die Aufzählung der Lesesicht und für ein unlesbares Ereignis (es träfe sonst jeden Leser des ganzen Logs, etwa
/// `replayAll`). Die Lesesicht wird dort über `loadIngBookedEntriesOn` gelesen.
let private isolatedLedgerDb () =
    let anchor, connect = BudgetEventsFixture.isolatedDb ()
    Ledger.Persistence.createLedgerSchemaOn anchor
    anchor, connect

/// Hängt ein Ereignis mit Zeitpunkt `at` (UTC) auf der Verbindung `conn` an.
let private appendOn (conn: Microsoft.Data.Sqlite.SqliteConnection) (entryId: Ledger.Events.EntryId) (actor: Ledger.Events.Actor) (at: DateTime) (body: Ledger.Events.LedgerEventBody) =
    Ledger.Persistence.appendAndApplyOn conn [ { EntryId = entryId; OccurredAt = at; Actor = actor; Body = body } ]

let private freshIngKey () = "ING:" + Guid.NewGuid().ToString("N").Substring(0, 28)

let private freshYnabId (label: string) = $"ynab-{Guid.NewGuid():N}-{label}"

let private utc (y: int) (m: int) (d: int) (h: int) (min: int) = DateTime(y, m, d, h, min, 0, DateTimeKind.Utc)

/// Legt eine ING-Buchung an, wie der Abruf sie importiert, zum Zeitpunkt `importedAt`.
let private importIngOn conn (account: Shared.Domain.LedgerAccountId) (day: DateTime) (amount: decimal) (payee: string) (importedAt: DateTime) =
    let entryId = Ledger.Events.newEntryId ()
    let key = freshIngKey ()
    appendOn conn entryId Ledger.Events.IngImport importedAt (
        Ledger.Events.EntryImportedFromIng
            { AccountId = account; ImportId = key; Date = day; Amount = eur amount; Payee = Some payee; Memo = None
              Cleared = Ledger.Events.Uncleared; Approved = false })
    entryId, key

let private execOn (conn: Microsoft.Data.Sqlite.SqliteConnection) (sql: string) (parameters: (string * obj) list) =
    use command = conn.CreateCommand()
    command.CommandText <- sql
    for name, value in parameters do command.Parameters.AddWithValue(name, value) |> ignore
    command.ExecuteNonQuery() |> ignore

[<Tests>]
let changedAtIngFetchTests =
    // Geteilt: die In-Memory-DB. Je Probe ein eigenes Kassenbuch-Konto, je Fall eigene Verwendungszwecke.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Bei der ING geändert? im ING-Abruf" [

        testCase "Liefert die ING A nicht mehr, aber B mit gleichem Tag und Betrag, wartet B mit A als Treffer, auch vor einem Treffer der Duplikatprüfung" <| fun () ->
            let day = DateTime(2026, 12, 2)
            let a = umsatz day -12.30m "Bäckerei Beispiel" (fresh "Text alt")
            let b = umsatz day -12.30m "Bäckerei Beispiel" (fresh "Text neu")
            let giro = importAccount giroIban IngGiro (DateTime(2026, 12, 1))
            let mutable statement = [ a ]
            let probe = Probe([ giro ], fun _ iban -> okFor iban statement)
            Expect.equal (expectBooked (probe.Run Manual |> expectRan).[giroIban]).VanishedKeys 0 "erster Lauf: nichts verschwunden"
            let keyA = (keysOf giroIban [ a ]).Head
            let entryA = Expect.wantSome (entryOf keyA) "A gebucht"
            // A selbst ist für B ein Treffer der Duplikatprüfung im Kassenbuch (gleicher Betrag, Tag und Payee):
            // „Bei der ING geändert?“ behält den Vorrang (banking-import-rw1j5).
            statement <- [ b ]
            let counts = expectBooked (probe.Run Manual |> expectRan).[giroIban]
            Expect.equal (counts.NewEntries, counts.Held, counts.VanishedKeys) (1, 1, 1) "B neu und wartend, ein Schlüssel verschwunden"
            let entryB = Expect.wantSome (entryOf (keysOf giroIban [ b ]).Head) "B im Kassenbuch"
            Expect.equal (typesOf entryB) [ "EntryImportedFromIng"; "EntryHeldAsPossibleDuplicate" ] "wartet"
            let held = heldPayloadOf entryB
            Expect.equal held.MatchEntryId (Some entryA) "A ist der Treffer"
            Expect.equal held.MatchYnabTransactionId "" "A ist nicht mit YNAB verknüpft"
            Expect.stringStarts held.Reason "Bei der ING geändert? Die ING liefert die Buchung vom 02.12.2026 über -12,30 € (Bäckerei Beispiel)" "Grund"
            Expect.contains
                (List.ofSeq probe.LogLines)
                "ING-Abruf Girokonto: 1 verschwundene Schlüssel, wartend als „Bei der ING geändert?“: 1"
                "beide Zahlen im Log"
            for secret in [ "Bäckerei"; keyA; giroIban ] do
                Expect.isFalse (probe.Log.Contains secret) "nur die Zahl im Log"

        // ledger-xbgv2 (Review): ein Umsatz mit Wartemarke aus der Prüfung der Quelle ersetzt keine offene Gegenbuchung
        // (`MayReplaceCounterpart` in `BankImport.candidatesOf`), er wartet als „Bei der ING geändert?“.
        testCase "wartet B als „Bei der ING geändert?“, ersetzt B die offene Gegenbuchung nicht" <| fun () ->
            let day = DateTime(2026, 12, 4)
            let a = umsatz day 75m "Max Beispiel" (fresh "Umbuchung alt")
            let b = umsatz day 75m "Max Beispiel" (fresh "Umbuchung neu")
            let giro = importAccount giroIban IngGiro (DateTime(2026, 12, 1))
            let mutable statement = [ a ]
            let probe = Probe([ giro ], fun _ iban -> okFor iban statement)
            let target = probe.TargetOf giroIban
            probe.Run Manual |> expectRan |> ignore
            let entryA = Expect.wantSome (entryOf (keysOf giroIban [ a ]).Head) "A gebucht"
            let comdirect, comdirectYnab = Ledger.Events.newLedgerAccountId (), YnabAccountId (Guid.NewGuid())
            CounterpartTakeoverFixture.saveAccount comdirect comdirectYnab "Comdirect"
            let pair =
                CounterpartTakeoverFixture.seedPair comdirect comdirectYnab "Comdirect" target.Ledger (YnabAccountId (Guid.NewGuid())) "ING" day -75m
            statement <- [ b ]
            let counts = expectBooked (probe.Run Manual |> expectRan).[giroIban]
            Expect.equal (counts.NewEntries, counts.Held) (1, 1) "B neu und wartend"
            let entryB = Expect.wantSome (entryOf (keysOf giroIban [ b ]).Head) "B im Kassenbuch"
            Expect.equal (typesOf entryB) [ "EntryImportedFromIng"; "EntryHeldAsPossibleDuplicate" ] "wartet, ersetzt nicht"
            let held = heldPayloadOf entryB
            Expect.equal held.MatchEntryId (Some entryA) "A ist der Treffer"
            Expect.stringStarts held.Reason "Bei der ING geändert?" "Grund der Quelle"
            Expect.isNone (CounterpartTakeoverFixture.entryOf pair.Counterpart).Removal "Gegenbuchung lebt"
            Expect.equal (CounterpartTakeoverFixture.entryOf pair.Partner).TransferEntryId (Some pair.Counterpart) "Partnerseite unverändert"

        testCase "Hat Roman den Betrag von A in BB geändert, vergleicht das Netz mit dem importierten Betrag" <| fun () ->
            let day = DateTime(2026, 12, 3)
            let a = umsatz day -40m "Tankstelle" (fresh "Betrag alt")
            let b = umsatz day -40m "Tankstelle" (fresh "Betrag neu")
            let giro = importAccount giroIban IngGiro (DateTime(2026, 12, 1))
            let mutable statement = [ a ]
            let probe = Probe([ giro ], fun _ iban -> okFor iban statement)
            probe.Run Manual |> expectRan |> ignore
            let entryA = Expect.wantSome (entryOf (keysOf giroIban [ a ]).Head) "A gebucht"
            appendEvent entryA (Ledger.Events.EntryAmountChangedInBb { OldAmount = eur -40m; NewAmount = eur -45m })
            statement <- [ b ]
            let counts = expectBooked (probe.Run Manual |> expectRan).[giroIban]
            Expect.equal counts.Held 1 "B wartet trotz geändertem Betrag von A"
            Expect.equal (heldPayloadOf (Expect.wantSome (entryOf (keysOf giroIban [ b ]).Head) "B")).Match.Amount (eur -40m) "importierter Betrag"

        testCase "Eine verworfene A wird gezählt und ist Treffer" <| fun () ->
            let day = DateTime(2026, 12, 2)
            let a = umsatz day -100m "Eigenes Extra-Konto" (fresh "verworfen alt")
            let b = umsatz day -100m "Eigenes Extra-Konto" (fresh "verworfen neu")
            let giro = importAccount giroIban IngGiro (DateTime(2026, 12, 1))
            let mutable statement = [ a ]
            let probe = Probe([ giro ], fun _ iban -> okFor iban statement)
            // A wartet über einen Übertrag im Kassenbuch und wird dann verworfen; danach ist sie kein Kandidat mehr.
            (probe.TargetOf giroIban).Candidates <- Some [ transferCandidate day -100m ]
            probe.Run Manual |> expectRan |> ignore
            let entryA = Expect.wantSome (entryOf (keysOf giroIban [ a ]).Head) "A wartet"
            Expect.isOk (Ledger.CommandHandlers.discardDuplicateEntry (romanAt discardNow) entryA |> run) "verworfen"
            (probe.TargetOf giroIban).Candidates <- None
            statement <- [ b ]
            let counts = expectBooked (probe.Run Manual |> expectRan).[giroIban]
            Expect.equal (counts.Held, counts.VanishedKeys) (1, 1) "B wartet, A gezählt"
            Expect.equal (heldPayloadOf (Expect.wantSome (entryOf (keysOf giroIban [ b ]).Head) "B")).MatchEntryId (Some entryA) "verworfene A ist Treffer"

        testCase "Eine in YNAB zusammengelegte C wird gezählt und ist kein Treffer" <| fun () ->
            let day = DateTime(2026, 12, 2)
            let c = umsatz day -60m "Versand" (fresh "zusammengelegt alt")
            let d = umsatz day -60m "Versand" (fresh "zusammengelegt neu")
            let mutable statement = [ c ]
            let probe = Probe([ importAccount giroIban IngGiro (DateTime(2026, 12, 1)) ], fun _ iban -> okFor iban statement)
            probe.Run Manual |> expectRan |> ignore
            let entryC = Expect.wantSome (entryOf (keysOf giroIban [ c ]).Head) "C gebucht"
            appendEvent
                entryC
                (Ledger.Events.EntryMergedIntoOtherObservedInYnab
                    { SurvivorEntryId = Ledger.Events.newEntryId (); SurvivorYnabTransactionId = "ynab-bleibt"
                      AbsorbedYnabTransactionId = "ynab-weg"; SurvivorPayee = None; SurvivorDate = day })
            statement <- [ d ]
            let merged = expectBooked (probe.Run Manual |> expectRan).[giroIban]
            Expect.equal (merged.Held, merged.VanishedKeys, merged.NewEntries) (0, 1, 1) "D gebucht ohne Warten, C gezählt"

        testCase "Je Konto und Lauf liest das Netz das Kassenbuch einmal, egal wie viele Buchungen" <| fun () ->
            let memo = fresh "eine Abfrage"
            let many = [ for i in 1 .. 5 -> umsatz (DateTime(2026, 12, 2)) (decimal -i) "Markt" memo ]
            let giro = importAccount giroIban IngGiro (DateTime(2026, 12, 1))
            let extra = importAccount extraIban IngExtra (DateTime(2026, 12, 1))
            let probe = Probe([ giro; extra ], fun _ iban -> okFor iban many)
            probe.Run Manual |> expectRan |> ignore
            Expect.equal probe.BookedReads.Value 2 "erster Lauf: je Konto eine Abfrage"
            probe.Run Manual |> expectRan |> ignore
            Expect.equal probe.BookedReads.Value 4 "zweiter Lauf: wieder je Konto eine"

        // Review-Fund banking-import-qyasr: ein unlesbares `EntryImportedFromIng` stoppt das Konto in jedem Lauf. Die
        // Meldung nennt die Buchungs-Id, damit die Ursache auffindbar ist, aber nie den Payload (Payee, Zweck). Das
        // unlesbare Ereignis liegt in einer eigenen Datenbank, der Lauf liest sie über `BookedOf`.
        testCase "Ein unlesbarer ING-Import nennt in Ausnahme und Log seine Buchungs-Id, aber keine Bankdaten" <| fun () ->
            let anchor, connect = isolatedLedgerDb ()
            use _anchor = anchor
            let ledger = Ledger.Events.newLedgerAccountId ()
            let day = DateTime(2026, 12, 2)
            let (Ledger.Events.EntryId entryGuid), _ = importIngOn anchor ledger day -7m "Kiosk Geheim" (utc 2026 12 2 11 0)
            let entryText = entryGuid.ToString()
            // Ein zweites Entstehungs-Ereignis derselben Buchung, dessen Payload der Decoder nicht lesen kann.
            execOn anchor
                """INSERT INTO events (event_id, context, stream_id, stream_version, occurred_at, actor_kind, actor_ref,
                                       event_type, schema_version, payload, command_id)
                   SELECT $eventId, context, stream_id, 2, occurred_at, actor_kind, actor_ref, event_type, schema_version,
                          $payload, NULL
                   FROM events WHERE event_type = 'EntryImportedFromIng' AND stream_id LIKE $pattern"""
                [ "$eventId", box (Guid.NewGuid().ToString())
                  "$payload", box """{"payee":"Kiosk Geheim","memo":"Kiosk Geheim"}"""
                  "$pattern", box ("%" + entryText) ]
            let readIsolated () =
                use conn = connect ()
                conn.Open()
                Ledger.Persistence.loadIngBookedEntriesOn conn ledger (DateTime(2026, 12, 1)) (DateTime(2026, 12, 5))
            let thrown = try readIsolated () |> ignore; None with ex -> Some ex
            let ex = Expect.wantSome thrown "die Lesesicht wirft"
            Expect.stringContains ex.Message entryText "Buchungs-Id in der Meldung"
            Expect.isFalse (ex.Message.Contains "Kiosk") "kein Payee in der Meldung"

            let a = umsatz day -7m "Kiosk Geheim" (fresh "unlesbar")
            let probe = Probe([ importAccount giroIban IngGiro (DateTime(2026, 12, 1)) ], fun _ iban -> okFor iban [ a ])
            Ledger.Persistence.initializeLedgerSchema ()
            let ports = { probe.Ports with BookedOf = fun _ _ -> async { return readIsolated () } }
            match runIngFetchWith ports Manual |> run |> expectRan |> Map.find giroIban with
            | IngAccountFailed (Aborted _) -> ()
            | other -> failtestf "abgebrochen erwartet, war %A" other
            Expect.stringContains probe.Log entryText "Buchungs-Id im Log"
            Expect.isFalse (probe.Log.Contains "Kiosk") "kein Payee im Log"
    ]

// ============================================
// Lesesicht `loadIngBookedEntries` (banking-import-qyasr)
// ============================================

[<Tests>]
let ingBookedReadTests =
    // Eigene Datenbank je Fall (`isolatedLedgerDb`), deshalb ohne Gruppe der geteilten In-Memory-DB.
    testList "Bei der ING geändert? Lesesicht der gebuchten ING-Buchungen" [

        testCase "Die Lesesicht liefert jede ING-Buchung des Kontos im Bereich mit importiertem Stand, in jedem Zustand" <| fun () ->
            let anchor, _ = isolatedLedgerDb ()
            use conn = anchor
            let importIng = importIngOn conn
            let appendAt = appendOn conn
            let linkYnab entryId at ynabId =
                appendAt entryId Ledger.Events.IngImport at (Ledger.Events.EntryLinkedToYnab { YnabTransactionId = ynabId })
            let holdAsDuplicate entryId at (day: DateTime) (amount: decimal) =
                appendAt entryId Ledger.Events.IngImport at (
                    Ledger.Events.EntryHeldAsPossibleDuplicate
                        { Reason = "Beispiel"; MatchYnabTransactionId = ""; MatchEntryId = None
                          Match = { Date = day; Amount = eur amount; Payee = None; CategoryName = None } })
            let account = Ledger.Events.newLedgerAccountId ()
            let fromDay, toDay = DateTime(2026, 11, 10), DateTime(2026, 11, 20)
            // Zeitpunkt des Imports: am Buchungstag mittags (UTC).
            let noonOf (day: DateTime) = utc day.Year day.Month day.Day 11 0
            let expected = ResizeArray<string * Ledger.Persistence.IngBookedEntry>()
            let expect label (entryId, key) (day: DateTime) amount payee ynab merged =
                expected.Add(
                    label,
                    { EntryId = entryId; ImportId = key; BookingDate = day; Amount = eur amount; Payee = Some payee
                      YnabTransactionId = ynab; MergedInYnab = merged })

            // gebucht
            let day = DateTime(2026, 11, 12)
            let booked = importIng account day -10m "Gebucht" (noonOf day)
            let ynabBooked = freshYnabId "gebucht"
            linkYnab (fst booked) (noonOf day) ynabBooked
            expect "gebucht" booked day -10m "Gebucht" (Some ynabBooked) false

            // wartend
            let waiting = importIng account day -11m "Wartend" (noonOf day)
            holdAsDuplicate (fst waiting) (noonOf day) day -11m
            expect "wartend" waiting day -11m "Wartend" None false

            // verworfen
            let discarded = importIng account day -12m "Verworfen" (noonOf day)
            holdAsDuplicate (fst discarded) (noonOf day) day -12m
            appendAt (fst discarded) romanInBb (noonOf day) (
                Ledger.Events.EntryDiscardedAsDuplicateInBb { MatchedYnabTransactionId = None; MatchedEntryId = None })
            expect "verworfen" discarded day -12m "Verworfen" None false

            // gelöscht in YNAB
            let deleted = importIng account day -13m "Gelöscht" (noonOf day)
            let ynabDeleted = freshYnabId "geloescht"
            linkYnab (fst deleted) (noonOf day) ynabDeleted
            appendAt (fst deleted) Ledger.Events.YnabMirror (noonOf day) Ledger.Events.EntryDeletionObservedInYnab
            expect "gelöscht in YNAB" deleted day -13m "Gelöscht" (Some ynabDeleted) false

            // zusammengelegt in YNAB
            let merged = importIng account day -14m "Zusammengelegt" (noonOf day)
            let ynabMerged = freshYnabId "zusammengelegt"
            linkYnab (fst merged) (noonOf day) ynabMerged
            appendAt (fst merged) Ledger.Events.YnabMirror (noonOf day) (
                Ledger.Events.EntryMergedIntoOtherObservedInYnab
                    { SurvivorEntryId = Ledger.Events.newEntryId (); SurvivorYnabTransactionId = freshYnabId "bleibt"
                      AbsorbedYnabTransactionId = ynabMerged; SurvivorPayee = None; SurvivorDate = day })
            expect "zusammengelegt" merged day -14m "Zusammengelegt" (Some ynabMerged) true

            // Betrag in BB und Tag in YNAB geändert: die Lesesicht bleibt beim importierten Stand.
            let changed = importIng account day -15m "Geändert" (noonOf day)
            let ynabChanged = freshYnabId "geaendert"
            linkYnab (fst changed) (noonOf day) ynabChanged
            appendAt (fst changed) romanInBb (noonOf day) (
                Ledger.Events.EntryAmountChangedInBb { OldAmount = eur -15m; NewAmount = eur -16m })
            appendAt (fst changed) Ledger.Events.YnabMirror (noonOf day) (
                Ledger.Events.EntryDetailsChangeObservedInYnab
                    { OldDate = day; NewDate = DateTime(2026, 11, 25); OldAmount = eur -16m; NewAmount = eur -17m
                      OldPayee = Some "Geändert"; NewPayee = Some "Anders"; OldMemo = None; NewMemo = None
                      OldAccountId = account; NewAccountId = account })
            expect "Betrag und Tag geändert" changed day -15m "Geändert" (Some ynabChanged) false

            // YNAB-Verknüpfung abgelöst, mit neuer: die neue. Die alte sortiert zuerst, damit ein Fehlen der
            // Ablöse-Prüfung sie lieferte.
            let replaced = importIng account day -18m "Abgelöst" (noonOf day)
            let stem = Guid.NewGuid().ToString("N")
            let ynabOld, ynabNew = $"ynab-{stem}-1-alt", $"ynab-{stem}-2-neu"
            linkYnab (fst replaced) (noonOf day) ynabOld
            appendAt (fst replaced) romanInBb (noonOf day) (
                Ledger.Events.EntryReplacedInYnab { OldYnabTransactionId = ynabOld; NewYnabTransactionId = ynabNew; NewImportId = None })
            expect "abgelöst mit neuer" replaced day -18m "Abgelöst" (Some ynabNew) false

            // YNAB-Verknüpfung nur noch abgelöst: keine YNAB-Id.
            let onlySuperseded = importIng account day -19m "Nur abgelöst" (noonOf day)
            let ynabOnly = freshYnabId "nur-abgeloest"
            linkYnab (fst onlySuperseded) (noonOf day) ynabOnly
            let (Ledger.Events.EntryId onlyGuid) = fst onlySuperseded
            execOn conn
                "INSERT INTO ledger_entry_links (entry_id, system, value) VALUES ($entry, 'ynabsuperseded', $value)"
                [ "$entry", box (onlyGuid.ToString()); "$value", box ynabOnly ]
            expect "nur abgelöst" onlySuperseded day -19m "Nur abgelöst" None false

            // Grenzen: genau am ersten Tag, kurz nach Mitternacht in Berlin importiert (in UTC noch der Vortag), und
            // genau am letzten Tag gehören dazu; der Tag davor und der danach nicht.
            let first = importIng account fromDay -20m "Erster Tag" (utc 2026 11 9 23 30)
            expect "erster Tag" first fromDay -20m "Erster Tag" None false
            let last = importIng account toDay -21m "Letzter Tag" (noonOf toDay)
            expect "letzter Tag" last toDay -21m "Letzter Tag" None false
            importIng account (fromDay.AddDays -1.0) -22m "Tag davor" (noonOf (fromDay.AddDays -1.0)) |> ignore
            importIng account (toDay.AddDays 1.0) -23m "Tag danach" (noonOf (toDay.AddDays 1.0)) |> ignore

            // Ein anderes Konto gehört nicht dazu.
            importIng (Ledger.Events.newLedgerAccountId ()) day -24m "Anderes Konto" (noonOf day) |> ignore

            let read = Ledger.Persistence.loadIngBookedEntriesOn conn account fromDay toDay
            let byKey = read |> List.map (fun r -> r.ImportId, r) |> Map.ofList
            for label, entry in expected do
                Expect.equal (byKey.TryFind entry.ImportId) (Some entry) label
            Expect.equal read.Length expected.Count "keine weiteren Buchungen"
    ]
