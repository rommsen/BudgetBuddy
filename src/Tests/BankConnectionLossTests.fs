module Tests.BankConnectionLossTests

// banking-import-r9tfx: der Verlust der Bankverbindung als Nachricht auf Romans Geräte. Der Weg läuft von den Ports der
// Verbindung über die Tabelle bis zum Versand, auf einer eigenen Datenbank mit eigener Uhr, ohne Bank und ohne Push-Dienst.
// Wann die Verbindung einen Verlust meldet, prüft `BankConnectionTests.fs`, Abo und Schlüssel `NotificationTests.fs`.

open System
open System.Threading
open Dapper
open Expecto
open Microsoft.Data.Sqlite
open Shared.Domain
open Shared.Api
open Ledger.Events
open Server.BankConnection
open Server.BankConnectionLoss
open Server.BankConnectionStore
open Server.ComdirectAuthSession
open Server.ComdirectClient
open Server.NotificationWorker
open Server.Notifications
open Server.Users

let private run work = Async.RunSynchronously work
let private berlin = Expect.wantOk (Server.ServerConfig.tryResolveBerlinZone ()) "Zeitzone"
let private url = "https://bb.example"
let private limit = TimeSpan.FromSeconds 30.0

/// Berliner Uhrzeit am 20.12.2026 in UTC (Winterzeit, eine Stunde voraus).
let private berlinAt (hour: int) (minute: int) = DateTime(2026, 12, 20, hour, minute, 0, DateTimeKind.Utc).AddHours -1.0

let private questionsOnly : DeviceNotices = { Questions = true; BankLoss = false }
let private bankOnly : DeviceNotices = { Questions = false; BankLoss = true }
let private both : DeviceNotices = { Questions = true; BankLoss = true }

/// Ein erfundenes Abo mit gültigen Schlüsseln.
let private device (name: string) : DeviceSubscription =
    { Endpoint = $"https://fcm.googleapis.com/fcm/send/{name}-erfunden"
      P256dh = (newVapidKeys ()).PublicKey
      Auth = Buffers.Text.Base64Url.EncodeToString (ReadOnlySpan (Array.create 16 7uy)) }
let private phone, private pc, private lenasPhone = device "romans-handy", device "romans-pc", device "lenas-handy"

let private keys : ApiKeys = { ClientId = "id-kuenstlich"; ClientSecret = "geheim-kuenstlich" }
let private tokens (access: string) : Tokens = { Access = access; Refresh = $"{access}-refresh"; ExpiresAt = None }
let private session : AuthSession =
    { RequestInfo = { RequestId = "1"; SessionId = "s" }; SessionId = "s"; Tokens = tokens "alt"; SessionIdentifier = "k"; Challenge = None }
let private connected = Connected { Session = session; Keys = keys; NextRefreshAttempt = None }
let private pendingTan = ChallengePending { Session = session; Keys = keys }

/// BB mit einer eigenen Datenbank. `Start` ist ein Neustart: Verbindung, Schreiber und Gedächtnis sind neu, die Datenbank bleibt.
type private World() =
    let text = $"Data Source=verlust-{Guid.NewGuid():N};Mode=Memory;Cache=Shared"
    let anchor = new SqliteConnection (text)
    do
        anchor.Open ()
        Server.UserStore.createSchemaOn anchor
        EventStore.createSchemaOn anchor
        Ledger.Persistence.initializeLedgerSchemaOn anchor
        createSchemaOn anchor
        anchor.Execute (
            "INSERT INTO push_keys (id, public_key, private_key) VALUES (1, 'oeffentlich', @key)",
            {| key = Expect.wantOk (Persistence.Encryption.encrypt (newVapidKeys ()).PrivateKey) "Schlüssel" |}
        )
        |> ignore
    member val Now = berlinAt 10 0 with get, set
    member val Connect : unit -> SqliteConnection = (fun () -> new SqliteConnection (text)) with get, set
    member val Refresh : Result<Tokens, RefreshFailure> = Error (ReloginRequired "HTTP 401: invalid_token") with get, set
    member val Fetch : ComdirectResult<BankTransaction list> = Ok [] with get, set
    member val Confirm : ComdirectResult<Tokens> = Ok (tokens "bestaetigt") with get, set
    member val Stored = NothingStored with get, set
    member val ClearFails = false with get, set
    member val Answer : PushNotice -> SendResult = (fun _ -> Delivered) with get, set
    member val Sent = ResizeArray<string * PushNotice> ()
    member val LogLines = ResizeArray<string> ()
    member val Memory = DeliveryMemory () with get, set
    member val Losses : LossLog = Unchecked.defaultof<_> with get, set
    member val Ports : ConnectionPorts = Unchecked.defaultof<_> with get, set
    member this.Log (line: string) = lock this.LogLines (fun () -> this.LogLines.Add line)
    member this.Start (state: BankConnectionState) =
        let cell = newConnectionCell ()
        cell.State.Value <- state
        this.Memory <- DeliveryMemory ()
        this.Losses <- LossLog ((fun () -> this.Connect ()), (fun () -> this.Now), this.Log)
        this.Ports <-
            { Cell = cell
              Login = fun _ _ -> failwith "keine Anmeldung"
              CompleteAuth = fun _ _ -> async { return this.Confirm }
              Refresh = fun _ _ _ -> async { return this.Refresh }
              FetchTransactions = fun _ _ _ _ _ -> async { return this.Fetch }
              FetchFirstTransactionsPage = fun _ _ _ -> failwith "kein Verbindungstest"
              FetchBalances = fun _ _ -> failwith "kein Saldo"
              ReportLoss = this.Losses.Lost
              ResolveLoss = this.Losses.Resolved
              Store =
                { Load = fun () -> async { return this.Stored }
                  Save = fun _ -> async.Return ()
                  Clear = fun () -> async { if this.ClearFails then failwith "Löschen scheitert" else this.Stored <- NothingStored } }
              LoadKeys = fun () -> async { return Some keys } }
    member this.Written () = Expect.isTrue (this.Losses.Written().Wait limit) "geschrieben"
    member this.Tick () = tick this.Ports (DateTimeOffset this.Now) |> run
    member this.Resume () = resumeConnectionWith this.Ports (DateTimeOffset this.Now) |> run
    member this.FetchNow () = fetchTransactionsWith this.Ports (DateTimeOffset this.Now) "konto" 7 this.Now |> run
    /// Verliert die Verbindung im Takt.
    member this.Lose () =
        this.Start connected
        this.Tick ()
        this.Written ()
    member this.Api (user: UserId) : NotificationsApi =
        Server.Api.notificationsApiWith
            this.Connect this.Log this.Memory this.Send (Some url) (fun () -> this.Now) (fun () -> async.Return (Some user))
    member this.Subscribe (user: UserId) (subscription: DeviceSubscription) (notices: DeviceNotices) : NotificationSettings =
        Expect.wantOk ((this.Api user).subscribeDevice subscription notices |> run) "gespeichert"
    member this.Send (notice: PushNotice) : Async<SendResult> =
        async {
            this.Sent.Add ((TimeZoneInfo.ConvertTimeFromUtc (this.Now, berlin)).ToString "HH:mm", notice)
            return this.Answer notice
        }
    /// Die Ports des Takts mit den echten Wegen zur Datenbank.
    member this.ReportPorts : ReportPorts =
        let connect () = this.Connect ()
        { UtcNow = fun () -> this.Now
          LoadPending = loadPendingWith connect
          StillCurrent = isCurrentWith connect
          MarkNotified = markNotifiedWith connect
          LoadPendingLoss = loadPendingLossWith connect
          LossStillCurrent = isLossCurrentWith connect
          MarkLossNotified = markLossNotifiedWith connect
          RemoveDevice = removeDeviceWith connect
          Send = this.Send
          Log = this.Log }
    member this.Report () = reportAllWith (Some url) berlin this.Memory this.ReportPorts |> run
    /// Lässt den Takt je Minute laufen, bis einschließlich `until`.
    member this.Until (until: DateTime) =
        while this.Now <= until do
            this.Report ()
            this.Now <- this.Now.AddMinutes 1.0
    /// Berliner Uhrzeit und Gerät je Versuch.
    member this.Targets = this.Sent |> Seq.map (fun (time, notice) -> time, notice.Subscription) |> List.ofSeq
    member this.Times = this.Targets |> List.map fst
    /// Je Verlust: gemeldet, erledigt.
    member _.Rows : (bool * bool) list =
        anchor.Query<string> "SELECT (notified_at IS NOT NULL) || '-' || (resolved_at IS NOT NULL) FROM bank_connection_losses ORDER BY lost_at"
        |> Seq.map (fun row -> row.StartsWith "1", row.EndsWith "1")
        |> List.ofSeq
    member _.Devices = anchor.ExecuteScalar<int> "SELECT COUNT(*) FROM push_subscriptions"
    member _.BankSwitches = anchor.ExecuteScalar<int> "SELECT COUNT(*) FROM push_subscriptions WHERE bank_loss <> 0"
    member _.Execute (sql: string) = anchor.Execute sql |> ignore
    interface IDisposable with
        member _.Dispose () = anchor.Dispose ()

/// Romans Handy mit eingeschalteter Bankmeldung.
let private withPhone () =
    let world = new World ()
    world.Start Disconnected
    world.Subscribe romanUserId phone bankOnly |> ignore
    world

let private toRoman (asked: DateTime) : EntryQuestion =
    { QuestionId = Guid.NewGuid (); AskedUserId = romanUserId; AskedByUserId = lenaUserId; AskedAt = asked }

[<Tests>]
let dueTests =
    testList "Verlust der Bankverbindung: Fälligkeit" [
        testCase "fällig ist der Verlust nach genau 5 Minuten, nachts erst um 8 Uhr, auch über die Zeitumstellung" <| fun () ->
            let utc (text: string) = DateTime.Parse (text, null, Globalization.DateTimeStyles.AdjustToUniversal)
            for lost, expected in
                [ "2026-12-20T10:00:00+01:00", "2026-12-20T10:05:00+01:00"
                  "2026-12-20T21:54:00+01:00", "2026-12-20T21:59:00+01:00"
                  "2026-12-20T21:55:00+01:00", "2026-12-21T08:00:00+01:00"
                  "2026-12-20T21:58:00+01:00", "2026-12-21T08:00:00+01:00"
                  "2026-12-20T23:10:00+01:00", "2026-12-21T08:00:00+01:00"
                  "2026-12-21T07:55:00+01:00", "2026-12-21T08:00:00+01:00"
                  "2026-12-21T07:58:00+01:00", "2026-12-21T08:03:00+01:00"
                  // Die Nacht mit 11 Stunden (Ende der Sommerzeit) und die mit 9 (ihr Anfang).
                  "2026-10-24T23:10:00+02:00", "2026-10-25T08:00:00+01:00"
                  "2027-03-27T23:10:00+01:00", "2027-03-28T08:00:00+02:00" ] do
                let lostAt = utc lost
                let first = Seq.initInfinite (fun minute -> lostAt.AddMinutes (float minute)) |> Seq.find (fun now -> isLossDue berlin now lostAt)
                Expect.equal first (utc expected) lost
                Expect.isFalse (isLossDue berlin (first.AddTicks -1L) lostAt) $"{lost}: keinen Moment früher"
    ]

[<Tests>]
let lossTests =
    testList "Verlust der Bankverbindung: von der Verbindung bis zur Nachricht" [
        // Dass jede Art einen Verlust meldet, prüft `BankConnectionTests.fs`. Hier zählt der ganze Weg bis zu beiden Geräten.
        testCase "jede Art von Verlust gibt je Gerät eine Nachricht, auch über einen Neustart hinweg" <| fun () ->
            let stored = StoredReadable { RequestInfo = session.RequestInfo; SessionId = "s"; SessionIdentifier = "k"; Tokens = tokens "alt" }
            for name, state, prepare, lose in
                [ "Refresh abgelehnt", connected, ignore, (fun (world: World) -> world.Tick ())
                  "401 auch nach dem Refresh", connected,
                  (fun (world: World) ->
                      world.Refresh <- Ok { tokens "neu" with ExpiresAt = Some (DateTimeOffset (world.Now.AddHours 1.0)) }
                      world.Fetch <- Error (ComdirectError.AuthenticationFailed "HTTP 401")),
                  (fun world -> world.FetchNow () |> ignore)
                  "403 auch nach dem Refresh", connected,
                  (fun world ->
                      world.Refresh <- Ok { tokens "neu" with ExpiresAt = Some (DateTimeOffset (world.Now.AddHours 1.0)) }
                      world.Fetch <- Error ComdirectError.SessionExpired),
                  (fun world -> world.FetchNow () |> ignore)
                  "gespeicherter Wert unbrauchbar", Disconnected, (fun world -> world.Stored <- StoredUnreadable), (fun world -> world.Resume ())
                  "gespeicherter Wert abgelehnt", Disconnected, (fun world -> world.Stored <- stored), (fun world -> world.Resume ()) ] do
                use world = withPhone ()
                world.Subscribe romanUserId pc both |> ignore
                world.Start state
                prepare world
                lose world
                world.Written ()
                world.Until (berlinAt 10 3)
                world.Start Disconnected
                world.Until (berlinAt 10 20)
                world.Start Disconnected
                world.Until (berlinAt 13 0)
                Expect.equal world.Targets [ "10:05", phone; "10:05", pc ] $"{name}: beide Geräte einmal"
                for _, notice in world.Sent do
                    Expect.equal
                        (notice.Sentence, notice.Target, notice.Tag, notice.Sender)
                        ("Bankverbindung verloren. Beim nächsten Abrufen ist eine TAN nötig.", "#/", "bb-bank", url)
                        name

        testCase "lässt sich der gespeicherte Wert nicht löschen, bleibt es über drei Starts bei einem Verlust und einer Nachricht" <| fun () ->
            use world = withPhone ()
            world.Stored <- StoredUnreadable
            world.ClearFails <- true
            for start in [ berlinAt 10 0; berlinAt 11 0; berlinAt 12 0 ] do
                world.Now <- start
                world.Start Disconnected
                world.Resume ()
                world.Written ()
                world.Until (start.AddMinutes 30.0)
            Expect.equal (world.Times, world.Rows) ([ "10:05" ], [ true, false ]) "einmal"

        testCase "ein weiterer Verlust vor der Fälligkeit schiebt die Nachricht nicht hinaus" <| fun () ->
            use world = withPhone ()
            world.Lose ()
            world.Now <- berlinAt 10 3
            world.Lose ()
            world.Until (berlinAt 11 0)
            Expect.equal (world.Times, world.Rows) ([ "10:05" ], [ true, false ]) "5 Minuten nach dem ersten"

        testCase "verbindet Roman neu oder trennt er die Bank vor der Fälligkeit, entfällt die Nachricht" <| fun () ->
            for name, state, finish in
                [ "TAN bestätigt", pendingTan, (fun (world: World) -> confirmChallengeWith world.Ports |> run |> ignore)
                  "Refresh gelungen", connected, (fun world -> world.Refresh <- Ok (tokens "neu"); world.Tick ())
                  "getrennt", Disconnected, (fun world -> disconnectWith world.Ports |> run) ] do
                use world = withPhone ()
                world.Lose ()
                world.Now <- berlinAt 10 4
                world.Start state
                finish world
                world.Written ()
                world.Until (berlinAt 12 0)
                Expect.equal (world.Times, world.Rows) ([], [ false, true ]) name

        testCase "eine gescheiterte TAN erledigt einen offenen Verlust nicht, eine neue Verbindung erlaubt den nächsten" <| fun () ->
            use world = withPhone ()
            world.Lose ()
            world.Start pendingTan
            world.Confirm <- Error (ComdirectError.AuthenticationFailed "abgelehnt")
            confirmChallengeWith world.Ports |> run |> ignore
            world.Written ()
            world.Until (berlinAt 10 30)
            Expect.equal world.Times [ "10:05" ] "gemeldet"
            world.Start pendingTan
            world.Confirm <- Ok (tokens "bestaetigt")
            confirmChallengeWith world.Ports |> run |> ignore
            world.Written ()
            world.Lose ()
            world.Until (berlinAt 11 0)
            Expect.equal (world.Times, world.Rows) ([ "10:05"; "10:36" ], [ true, true; true, false ]) "zwei Verluste, zwei Nachrichten"

        testCase "nachts wartet die Nachricht bis 8 Uhr, auch nach einem Fehlschlag am Abend" <| fun () ->
            use world = withPhone ()
            world.Now <- berlinAt 23 10
            world.Lose ()
            world.Until ((berlinAt 9 0).AddDays 1.0)
            Expect.equal world.Times [ "08:00" ] "23:10 Uhr"
            use evening = withPhone ()
            evening.Now <- berlinAt 21 54
            evening.Answer <- fun _ -> if evening.Sent.Count = 1 then NotAccepted 500 else Delivered
            evening.Lose ()
            evening.Until ((berlinAt 9 0).AddDays 1.0)
            Expect.equal evening.Times [ "21:59"; "08:00" ] "der zweite Versuch läge in der Nacht"

        testCase "scheitert das Vormerken, stehen Typ und Code der Datenbank im Log, nie ihr Text, und der Abruf geht" <| fun () ->
            use world = withPhone ()
            world.Connect <- fun () -> raise (SqliteException ("geheim", 5))
            world.Lose ()
            world.Start connected
            world.Refresh <- Ok (tokens "neu")
            Expect.equal (world.FetchNow ()) (Ok []) "Abruf"
            world.Written ()
            Expect.equal
                (List.ofSeq world.LogLines)
                [ "Bankverbindung verloren: HTTP 401: invalid_token"
                  "Verlust der Bankverbindung nicht vorgemerkt: SqliteException, Code 5"
                  "Verlust der Bankverbindung nicht als erledigt eingetragen: SqliteException, Code 5" ]
                "Log"

        testCase "hängt das Vormerken, halten Verlust und Abruf das Gate nicht, und die Reihenfolge bleibt" <| fun () ->
            use world = withPhone ()
            use release = new ManualResetEventSlim false
            let connect = world.Connect
            world.Connect <- fun () -> release.Wait limit |> ignore; connect ()
            world.Start connected
            let lost = Async.StartAsTask (tick world.Ports (DateTimeOffset world.Now))
            Expect.isTrue (lost.Wait (TimeSpan.FromSeconds 10.0)) "der Verlust ist gemeldet"
            world.Ports.Cell.State.Value <- pendingTan
            let confirmed = Async.StartAsTask (confirmChallengeWith world.Ports)
            Expect.isTrue (confirmed.Wait (TimeSpan.FromSeconds 10.0)) "die neue Verbindung steht"
            Expect.equal world.Ports.Cell.Gate.CurrentCount 1 "Gate frei"
            Expect.isEmpty world.Rows "noch nichts geschrieben"
            release.Set ()
            world.Written ()
            Expect.equal world.Rows [ false, true ] "erst verloren, dann erledigt"

        testCase "hängt der Versand, laufen Verbindung und Abruf weiter" <| fun () ->
            use world = withPhone ()
            world.Lose ()
            let cell = world.Ports.Cell
            world.Now <- berlinAt 10 5
            use stopping = new CancellationTokenSource ()
            use reached = new ManualResetEventSlim false
            let hang _ =
                async {
                    reached.Set ()
                    do! Async.Sleep Timeout.Infinite
                    return Delivered
                }
            let hanging = { world.ReportPorts with Send = hang }
            Async.Start (reportLossWith (Some url) berlin world.Memory hanging, stopping.Token)
            Expect.isTrue (reached.Wait limit) "der Versand hängt"
            Expect.equal cell.Gate.CurrentCount 1 "Gate frei"
            cell.State.Value <- connected
            world.Refresh <- Ok (tokens "neu")
            Expect.equal (world.FetchNow ()) (Ok []) "Abruf"
            world.Written ()
            Expect.equal world.Rows [ false, true ] "die neue Verbindung ist eingetragen"
            stopping.Cancel ()

        testCase "erledigt sich der Verlust während der Nachricht an ein anderes Gerät, bekommt das nächste keine mehr" <| fun () ->
            use world = withPhone ()
            world.Subscribe romanUserId pc bankOnly |> ignore
            world.Lose ()
            world.Answer <- fun _ -> world.Losses.Resolved (); world.Written (); Delivered
            world.Until (berlinAt 10 10)
            Expect.equal world.Targets [ "10:05", phone ] "nur das erste"

        testCase "schaltet ein Gerät die Bankmeldung aus oder geht es an Lena, während ein anderes seine bekommt, bekommt es keine mehr" <| fun () ->
            for user, notices in [ romanUserId, questionsOnly; lenaUserId, both ] do
                use world = withPhone ()
                world.Subscribe romanUserId pc both |> ignore
                world.Lose ()
                world.Answer <- fun _ -> world.Subscribe user pc notices |> ignore; Delivered
                world.Until (berlinAt 10 10)
                Expect.equal world.Targets [ "10:05", phone ] $"{notices}: nur das erste"
    ]

[<Tests>]
let deviceTests =
    testList "Verlust der Bankverbindung: Geräte und Schalter" [
        testCase "wer die Bankmeldung einschaltet, während die Bank schon getrennt ist, bekommt sie im nächsten Takt" <| fun () ->
            use world = new World ()
            world.Lose ()
            world.Now <- berlinAt 11 0
            world.Subscribe romanUserId phone bankOnly |> ignore
            world.Until (berlinAt 12 0)
            Expect.equal world.Times [ "11:00" ] "der Verlust besteht noch"

        testCase "Pausen und Ablehnungen gelten wie bei Fragen, das Log nennt weder Adresse noch Schlüssel" <| fun () ->
            use world = withPhone ()
            world.Lose ()
            let answers = System.Collections.Generic.Queue [ NotAccepted 500; NoAnswer "HttpRequestException"; Rejected 403 ]
            world.Answer <- fun _ -> answers.Dequeue ()
            world.Until (berlinAt 12 0)
            Expect.equal world.Times [ "10:05"; "10:06"; "10:11" ] "1 und 5 Minuten, dann Ruhe"
            Expect.equal world.Rows [ false, false ] "nicht gemeldet"
            for line in world.LogLines do
                for secret in [ phone.Endpoint; phone.P256dh; phone.Auth ] do
                    Expect.isFalse (line.Contains secret) line

        testCase "nimmt ein Gerät an und das andere nicht, gilt der Verlust als gemeldet" <| fun () ->
            use world = withPhone ()
            world.Subscribe romanUserId pc bankOnly |> ignore
            world.Lose ()
            world.Answer <- fun notice -> if notice.Subscription = phone then NotAccepted 500 else Delivered
            world.Until (berlinAt 12 0)
            Expect.equal (world.Targets, world.Rows) ([ "10:05", phone; "10:05", pc ], [ true, false ]) "wie bei Fragen"

        testCase "lässt sich der gemeldete Verlust nicht eintragen, geht er nicht noch einmal raus und wird nachgetragen" <| fun () ->
            use world = withPhone ()
            world.Lose ()
            let mutable broken = true
            let ports =
                { world.ReportPorts with
                    MarkLossNotified = fun now id -> if broken then failwith "Datenbank gesperrt" else world.ReportPorts.MarkLossNotified now id }
            for minute in 5 .. 9 do
                world.Now <- berlinAt 10 minute
                reportLossWith (Some url) berlin world.Memory ports |> run
            Expect.equal (world.Times, world.Rows) ([ "10:05" ], [ false, false ]) "eine Nachricht, noch nicht eingetragen"
            Expect.contains world.LogLines "Gemeldeter Verlust der Bankverbindung nicht eingetragen: Exception" "Log"
            broken <- false
            reportLossWith (Some url) berlin world.Memory ports |> run
            Expect.equal (world.Rows, world.Memory.UnsavedLosses.Ids) ([ true, false ], Set.empty) "nachgetragen"

        testCase "kennt der Push-Dienst das Abo nicht mehr, ist es gelöscht" <| fun () ->
            use world = withPhone ()
            world.Lose ()
            world.Answer <- fun _ -> Gone
            world.Until (berlinAt 11 0)
            Expect.equal world.Times [ "10:05" ] "ein Versuch"
            Expect.isEmpty (Expect.wantSome (loadPendingLossWith world.Connect () |> run) "noch offen").Recipients "kein Gerät mehr"

        testCase "ohne Adresse von BB sendet der Takt nichts" <| fun () ->
            use world = withPhone ()
            world.Lose ()
            world.Now <- berlinAt 12 0
            reportAllWith None berlin world.Memory world.ReportPorts |> run
            Expect.isEmpty world.Sent "nichts"

        testCase "scheitert die eine Art, geht die andere trotzdem raus" <| fun () ->
            for loadsQuestions in [ true; false ] do
                use world = withPhone ()
                world.Subscribe romanUserId phone both |> ignore
                world.Lose ()
                let question = toRoman (berlinAt 10 0)
                let ports =
                    { world.ReportPorts with
                        LoadPending = fun () -> async {
                            if not loadsQuestions then failwith "kaputt"
                            let! pending = world.ReportPorts.LoadPending ()
                            return { pending with OpenQuestions = [ question ] } }
                        LoadPendingLoss = fun () -> if loadsQuestions then failwith "kaputt" else world.ReportPorts.LoadPendingLoss () }
                world.Now <- berlinAt 10 5
                reportAllWith (Some url) berlin world.Memory ports |> run
                Expect.equal (world.Sent |> Seq.map (fun (_, notice) -> notice.Tag) |> List.ofSeq) [ (if loadsQuestions then "bb-fragen" else "bb-bank") ] "die andere"
                Expect.contains world.LogLines "Takt der Nachrichten gescheitert: Exception" "Log"

        testCase "jede Kombination der zwei Schalter wirkt nur auf ihre Nachricht" <| fun () ->
            for notices, expected in
                [ questionsOnly, [ "bb-fragen", "#/fragen" ]; bankOnly, [ "bb-bank", "#/" ]
                  both, [ "bb-fragen", "#/fragen"; "bb-bank", "#/" ]; DeviceNotices.none, [] ] do
                use world = new World ()
                world.Start Disconnected
                world.Subscribe romanUserId phone both |> ignore
                let settings = world.Subscribe romanUserId phone notices
                Expect.equal (settings.Notices, settings.BankLossOffered) (notices, true) $"{notices}: Einstellungen"
                Expect.equal world.Devices (if DeviceNotices.any notices then 1 else 0) $"{notices}: ohne Nachricht kein gespeichertes Abo"
                world.Lose ()
                let question = toRoman (berlinAt 10 0)
                let ports =
                    { world.ReportPorts with
                        LoadPending = fun () -> async {
                            let! pending = world.ReportPorts.LoadPending ()
                            return { pending with OpenQuestions = [ question ] } } }
                for minute in 0 .. 30 do
                    world.Now <- berlinAt 10 minute
                    reportAllWith (Some url) berlin world.Memory ports |> run
                Expect.equal (world.Sent |> Seq.map (fun (_, notice) -> notice.Tag, notice.Target) |> List.ofSeq) expected $"{notices}"

        testCase "Lenas Geräte bekommen nie eine Bankmeldung, auch nicht mit eingeschaltetem Schalter in der Datenbank" <| fun () ->
            use world = new World ()
            world.Start Disconnected
            let answered = world.Subscribe lenaUserId lenasPhone both
            Expect.equal (answered.Notices, answered.BankLossOffered) (questionsOnly, false) "der Server schaltet sie nicht ein"
            Expect.equal world.BankSwitches 0 "auch nicht in der Datenbank"
            Expect.equal (world.Subscribe lenaUserId lenasPhone bankOnly).Notices DeviceNotices.none "auch allein nicht"
            Expect.equal world.Devices 0 "dann bleibt kein Abo gespeichert"
            world.Subscribe lenaUserId lenasPhone questionsOnly |> ignore
            world.Execute "UPDATE push_subscriptions SET bank_loss = 1"
            world.Lose ()
            world.Until (berlinAt 12 0)
            Expect.isEmpty world.Sent "nichts an Lena"
            Expect.equal (Expect.wantOk ((world.Api lenaUserId).getNotificationSettings (Some lenasPhone.Endpoint) |> run) "Stand").Notices questionsOnly "nichts zu sehen"

        testCase "wechselt ein Gerät den Nutzer, ist die Bankmeldung aus, auch zurück bei Roman" <| fun () ->
            use world = new World ()
            world.Start Disconnected
            world.Subscribe romanUserId phone both |> ignore
            Expect.equal (world.Subscribe lenaUserId phone both).Notices questionsOnly "bei Lena"
            Expect.equal (world.Subscribe romanUserId phone both).Notices questionsOnly "wieder bei Roman"
            Expect.equal (world.Subscribe romanUserId phone both).Notices both "bis er sie selbst einschaltet"

        testCase "Fragen gelten ab ihrem Einschalten, der andere Schalter verschiebt den Zeitpunkt nicht" <| fun () ->
            use world = new World ()
            world.Start Disconnected
            let since () = (loadPendingWith world.Connect () |> run).Recipients |> List.map (fun recipient -> recipient.EnabledSince)
            world.Subscribe romanUserId phone bankOnly |> ignore
            Expect.isEmpty (since ()) "ohne Fragen kein Empfänger"
            world.Now <- berlinAt 11 0
            world.Subscribe romanUserId phone both |> ignore
            Expect.equal (since ()) [ berlinAt 11 0 ] "Fragen von vorher meldet BB nicht"
            world.Now <- berlinAt 12 0
            world.Subscribe romanUserId phone questionsOnly |> ignore
            world.Subscribe romanUserId phone both |> ignore
            Expect.equal (since ()) [ berlinAt 11 0 ] "bleibt"

        testCase "wer nur die Bankmeldung umschaltet, während eine Frage unterwegs ist, bekommt die Frage trotzdem" <| fun () ->
            use world = new World ()
            world.Start Disconnected
            world.Subscribe romanUserId phone questionsOnly |> ignore
            let recipient = (loadPendingWith world.Connect () |> run).Recipients |> List.exactlyOne
            world.Subscribe romanUserId phone both |> ignore
            Expect.isTrue (isCurrentWith world.Connect recipient |> run) "gilt noch"
            world.Subscribe romanUserId phone bankOnly |> ignore
            Expect.isFalse (isCurrentWith world.Connect recipient |> run) "Fragen aus"

        testCase "die Testnachricht öffnet auf einem Gerät nur mit Bankmeldung die Übersicht" <| fun () ->
            use world = withPhone ()
            Expect.isOk ((world.Api romanUserId).sendTestMessage phone.Endpoint |> run) "gesendet"
            let _, notice = Seq.exactlyOne world.Sent
            Expect.equal (notice.Sentence, notice.Target, notice.Tag) (testSentence, "#/", "bb-bank") "Ziel und Kennung"

        testCase "ein Abo aus der Tabelle von vor der Bankmeldung meldet weiter Fragen und keine Bank" <| fun () ->
            use conn = new SqliteConnection ($"Data Source=verlust-alt-{Guid.NewGuid():N};Mode=Memory;Cache=Shared")
            conn.Open ()
            let connect () = new SqliteConnection (conn.ConnectionString)
            conn.Execute (
                """CREATE TABLE push_subscriptions (
                       endpoint      TEXT NOT NULL PRIMARY KEY,
                       user_id       TEXT NOT NULL,
                       p256dh        TEXT NOT NULL,
                       auth          TEXT NOT NULL,
                       enabled_since TEXT NOT NULL
                   );
                   INSERT INTO push_subscriptions VALUES (@endpoint, @user, @p256dh, @auth, '2026-12-20T09:00:00.0000000Z')""",
                {| endpoint = phone.Endpoint; user = userIdText romanUserId; p256dh = phone.P256dh; auth = phone.Auth |}
            )
            |> ignore
            Server.UserStore.createSchemaOn conn
            EventStore.createSchemaOn conn
            Ledger.Persistence.initializeLedgerSchemaOn conn
            // Zweimal: jeder Start legt das Schema an.
            createSchemaOn conn
            createSchemaOn conn
            Expect.equal
                (loadPendingWith connect () |> run).Recipients
                [ { UserId = romanUserId; Subscription = phone; EnabledSince = berlinAt 10 0; Notices = questionsOnly } ]
                "Fragen an, Zeitpunkt unverändert"
            recordOn conn (berlinAt 10 0)
            Expect.isEmpty (Expect.wantSome (loadPendingLossWith connect () |> run) "Verlust").Recipients "Bank aus"
    ]

[<Tests>]
let liveTests =
    // Geteilt: die In-Memory-DB der Anwendung und darin der eine offene Verlust, den nur dieser Fall schreibt.
    testSequencedGroup TestGroups.InMemoryDb
    <| testCase "Verlust der Bankverbindung: der Schreiber des Servers schreibt in die Datenbank der Anwendung" (fun () ->
        initializeNotificationsSchema ()
        use conn = global.Persistence.getConnection ()
        let unreported () = loadUnreportedOn conn
        let before = DateTime.UtcNow
        try
            live.Lost "HTTP 401: Testfall"
            Expect.isTrue (live.Written().Wait limit) "geschrieben"
            let loss = Expect.wantSome (unreported ()) "vorgemerkt"
            Expect.isTrue (loss.LostAt >= before && loss.LostAt <= DateTime.UtcNow) "mit der Uhr des Servers"
            live.Resolved ()
            Expect.isTrue (live.Written().Wait limit) "geschrieben"
            Expect.isNone (unreported ()) "erledigt"
        finally
            conn.Execute "DELETE FROM bank_connection_losses" |> ignore)
