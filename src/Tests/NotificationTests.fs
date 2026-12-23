module NotificationTests

// Nachrichten über ntfy an den Gefragten (ledger-g47hp, ADR 0123):
//
//  * Fälligkeit, Auswahl und Satz, dazu der Takt über einen simulierten Verlauf mit eigener Uhr;
//  * der Rumpf und die Antworten von ntfy über einen eingespeisten `HttpClient` (kein Test erreicht ntfy);
//  * die Einstellungen je Nutzer, die Verschlüsselung und wer das Thema sieht;
//  * der Weg von einer echten Buchung bis zum Rumpf auf der In-Memory-DB, und der Header über `Api.webApp`.

open System
open System.Net
open System.Net.Http
open System.Text.Json
open System.Threading
open System.Threading.Tasks
open Expecto
open Dapper
open Microsoft.Data.Sqlite
open Newtonsoft.Json
open Fable.Remoting.Json
open Shared.Domain
open Shared.Api
open Ledger.Events
open Server.Users
open Server.Notifications
open Server.NtfyWorker

let private run work = Async.RunSynchronously work
/// Uhrzeit (UTC) am 20.12.2026.
let private at (hour: int) (minute: int) = DateTime(2026, 12, 20, hour, minute, 0, DateTimeKind.Utc)
let private kim = UserId (Guid.Parse "9a1d6a52-0000-4000-8000-0000000000bb")
let private names : UserNames = Map.ofList [ romanUserId, "Roman"; lenaUserId, "Lena"; kim, "Kim" ]
let private url = "https://bb.example"
let private lenasTopic = Topic "thema-von-lena-erfunden"

let private askedBy (by: UserId) (asked: UserId) (time: DateTime) : EntryQuestion =
    { QuestionId = Guid.NewGuid (); AskedUserId = asked; AskedByUserId = by; AskedAt = time }
let private toLenaAt = askedBy romanUserId lenaUserId

// ============================================
// Fälligkeit, Auswahl, Satz
// ============================================

[<Tests>]
let ruleTests =
    testList "Nachrichten: Fälligkeit und Satz" [
        testCase "fällig 5 Minuten nach der letzten oder 30 Minuten nach der ersten Frage, auf die Minute" <| fun () ->
            let three = [ toLenaAt (at 10 0); toLenaAt (at 10 2); toLenaAt (at 10 4) ]
            Expect.equal (isDue ((at 10 9).AddTicks -1L) three, isDue (at 10 9) three) (false, true) "nach der letzten"
            let steady = [ for minute in 0 .. 4 .. 28 -> toLenaAt (at 10 minute) ]
            Expect.equal (isDue ((at 10 30).AddTicks -1L) steady, isDue (at 10 30) steady) (false, true) "nach der ersten"
            Expect.isFalse (isDue (at 23 0) []) "ohne Fragen nie"

        testCase "gemeldet wird nur, was an diesen Nutzer ging, seit dem Einschalten und noch nicht gemeldet" <| fun () ->
            let since = at 10 0
            let before, exact, known, other = toLenaAt (since.AddTicks -1L), toLenaAt since, toLenaAt (at 11 0), askedBy lenaUserId romanUserId (at 11 0)
            Expect.equal
                (questionsToReport since (set [ known.QuestionId ]) lenaUserId [ before; exact; known; other ])
                [ exact ]
                "nur die Frage genau zum Einschalten"

        testCase "der Satz nennt Fragende in der Reihenfolge ihrer Fragen und die Zahl" <| fun () ->
            let from = [ romanUserId, 3; kim, 5; lenaUserId, 7 ] |> List.map (fun (by, minute) -> askedBy by lenaUserId (at 10 minute))
            let sentence = questionSentence names
            Expect.equal (sentence [ from[0] ]) "Roman hat dir eine Frage gestellt" "eine"
            Expect.equal (sentence [ from[0]; from[0]; from[0] ]) "Roman hat dir 3 Fragen gestellt" "drei von einem"
            Expect.equal (sentence [ from[1]; from[0]; from[0] ]) "Roman und Kim haben dir 3 Fragen gestellt" "von zweien"
            Expect.equal (sentence (List.rev from)) "Roman, Kim und Lena haben dir 3 Fragen gestellt" "von dreien"

        testCase "ein neues Thema ist gültig für ntfy, jedes Mal anders und steht in keiner Ausgabe" <| fun () ->
            let (Topic text) as topic = newTopic ()
            Expect.isTrue (text.Length >= 22 && text.Length <= 64 && text |> Seq.forall Char.IsAsciiLetterOrDigit) "Zeichen und Länge"
            Expect.notEqual (newTopic ()) topic "Zufall"
            // 22 Zeichen aus einem kleinen Vorrat wären erratbar.
            let used = [ for _ in 1..200 -> newTopic () ] |> List.collect (fun (Topic text) -> List.ofSeq text) |> List.distinct
            Expect.isGreaterThan used.Length 50 "Zeichenvorrat"
            for shown in [ string topic; $"{topic}"; sprintf "%A" topic; sprintf "%A" { Topic = topic; Sentence = "x"; Click = url } ] do
                Expect.isFalse (shown.Contains text) shown
    ]

// ============================================
// Der Takt über einen Verlauf
// ============================================

/// Ein Verlauf mit eigener Uhr: offene Fragen, was in der Datenbank als gemeldet steht, und die Antworten von ntfy (danach
/// nimmt es alles an). `Minutes` lässt den Takt je Minute laufen.
type private Story() =
    member val Now = at 9 0 with get, set
    member val EnabledSince = at 9 0 with get, set
    member val Topic = lenasTopic with get, set
    member val Open : EntryQuestion list = [] with get, set
    member val Reported : Set<Guid> = Set.empty with get, set
    member val Memory = DeliveryMemory () with get, set
    member val Answers : SendResult list = [] with get, set
    member val MarkFails = false with get, set
    member val Attempts = ResizeArray<string * string> ()
    member val LogLines = ResizeArray<string> ()
    member this.Ports : ReportPorts = {
        UtcNow = fun () -> this.Now
        LoadPending = fun () -> async {
            return
                { Recipients = [ { UserId = lenaUserId; Topic = this.Topic; EnabledSince = this.EnabledSince } ]
                  OpenQuestions = this.Open; Reported = this.Reported; Names = names } }
        StillCurrent = fun _ -> async.Return true
        MarkNotified = fun _ ids -> async {
            if this.MarkFails then failwith "Datenbank gesperrt"
            this.Reported <- Set.union this.Reported (Set.ofList ids) }
        Send = fun message -> async {
            this.Attempts.Add (this.Now.ToString "HH:mm", message.Sentence)
            match this.Answers with
            | next :: rest ->
                this.Answers <- rest
                return next
            | [] -> return Delivered }
        Log = this.LogLines.Add }
    /// Läuft minutenweise bis einschließlich `until`. `asked` stellt Fragen, sobald ihre Zeit erreicht ist.
    member this.Until (until: DateTime, ?asked: EntryQuestion list) =
        let mutable waiting = defaultArg asked []
        while this.Now <= until do
            let now, later = waiting |> List.partition (fun q -> q.AskedAt <= this.Now)
            this.Open <- this.Open @ now
            waiting <- later
            reportQuestionsWith (Some url) this.Memory this.Ports |> run
            this.Now <- this.Now.AddMinutes 1.0
    member this.Restart () = this.Memory <- DeliveryMemory ()
    member this.Sent = List.ofSeq this.Attempts

[<Tests>]
let tickTests =
    testList "Nachrichten: der Takt" [
        testCase "drei Fragen um 10:00, 10:02 und 10:04 kommen in einer Nachricht um 10:09" <| fun () ->
            let story = Story ()
            story.Until (at 12 0, [ toLenaAt (at 10 0); toLenaAt (at 10 2); toLenaAt (at 10 4) ])
            Expect.equal story.Sent [ "10:09", "Roman hat dir 3 Fragen gestellt" ] "eine Nachricht"

        testCase "bei einer neuen Frage alle 4 Minuten kommt die Nachricht nach 30 Minuten" <| fun () ->
            let story = Story ()
            story.Until (at 10 32, [ for minute in 0 .. 4 .. 56 -> toLenaAt (at 10 minute) ])
            Expect.equal story.Sent [ "10:30", "Roman hat dir 8 Fragen gestellt" ] "um 10:30"

        testCase "eine vorher erledigte Frage zählt nicht, sind alle erledigt, kommt nichts" <| fun () ->
            let first, second = toLenaAt (at 10 0), toLenaAt (at 10 1)
            let story = Story ()
            story.Until (at 10 3, [ first; second ])
            story.Open <- [ second ]
            story.Until (at 11 0)
            Expect.equal story.Sent [ "10:06", "Roman hat dir eine Frage gestellt" ] "eine von zwei"
            let quiet = Story ()
            quiet.Until (at 10 3, [ first; second ])
            quiet.Open <- []
            quiet.Until (at 11 0)
            Expect.isEmpty quiet.Sent "alle erledigt"

        testCase "nach einem Neustart vor dem Senden geht die Nachricht raus, nach dem Eintragen keine zweite" <| fun () ->
            let story = Story ()
            story.Until (at 10 3, [ toLenaAt (at 10 0) ])
            story.Restart ()
            story.Until (at 10 20)
            Expect.equal (story.Sent |> List.map fst) [ "10:05" ] "nach dem Neustart"
            story.Restart ()
            story.Until (at 12 0)
            Expect.equal story.Sent.Length 1 "keine zweite"

        testCase "gemeldet, erledigt und wieder geöffnet gibt keine zweite Nachricht" <| fun () ->
            let question = toLenaAt (at 10 0)
            let story = Story ()
            story.Until (at 10 10, [ question ])
            story.Open <- []
            story.Until (at 10 20)
            story.Open <- [ question ]
            story.Until (at 12 0)
            Expect.equal story.Sent.Length 1 "eine"

        testCase "nimmt ntfy nichts an, versucht BB es nach 1, 5, 15 und je 60 Minuten mit der dann aktuellen Zahl" <| fun () ->
            let first, second = toLenaAt (at 10 0), toLenaAt (at 10 7)
            let story = Story ()
            story.Answers <- [ NotAccepted 500; NoAnswer "HttpRequestException"; NotAccepted 429; NotAccepted 502; NoAnswer "TaskCanceledException" ]
            story.Until (at 15 0, [ first; second ])
            Expect.equal
                (story.Sent |> List.map fst)
                [ "10:05"; "10:06"; "10:12"; "10:27"; "11:27"; "12:27" ]
                "die Pausen, danach angenommen und Ruhe"
            Expect.equal (story.Sent |> List.last |> snd) "Roman hat dir 2 Fragen gestellt" "mit der späteren Frage"
            Expect.equal story.Reported (set [ first.QuestionId; second.QuestionId ]) "beide eingetragen"

        testCase "nach einem Erfolg beginnen die Pausen wieder bei einer Minute" <| fun () ->
            let story = Story ()
            story.Answers <- [ NotAccepted 500; NotAccepted 500; Delivered; NotAccepted 500 ]
            story.Until (at 13 0, [ toLenaAt (at 10 0); toLenaAt (at 12 0) ])
            Expect.equal (story.Sent |> List.map fst) [ "10:05"; "10:06"; "10:11"; "12:05"; "12:06" ] "neu gezählt"

        testCase "nach einer Ablehnung mit 4xx ruht der Versand, bis sich das Thema ändert oder BB sie vergisst" <| fun () ->
            let blocked () =
                let story = Story ()
                story.Answers <- [ Rejected 403 ]
                story.Until (at 12 0, [ toLenaAt (at 10 0) ])
                Expect.equal (story.Sent |> List.map fst) [ "10:05" ] "kein zweiter Versuch"
                Expect.equal (story.Memory.RefusedStatus (lenaUserId, lenasTopic)) (Some 403) "für die Einstellungen"
                story
            let renewed = blocked ()
            renewed.Topic <- Topic "neues-thema"
            renewed.Until (at 12 5)
            Expect.equal (renewed.Sent |> List.map fst) [ "10:05"; "12:01" ] "neues Thema"
            let forgotten = blocked ()
            forgotten.Memory.Forget lenaUserId
            forgotten.Until (at 12 5)
            Expect.equal (forgotten.Sent |> List.map fst) [ "10:05"; "12:01" ] "vergessen"

        testCase "lässt sich eine gesendete Frage nicht eintragen, geht sie nicht noch einmal raus und wird nachgetragen" <| fun () ->
            let question = toLenaAt (at 10 0)
            let story = Story ()
            story.MarkFails <- true
            story.Until (at 10 30, [ question ])
            Expect.equal (story.Sent |> List.map fst) [ "10:05" ] "eine Nachricht"
            Expect.isEmpty story.Reported "noch nicht eingetragen"
            Expect.isNonEmpty story.LogLines "gemeldet"
            Expect.allEqual story.LogLines "Gemeldete Fragen nicht eingetragen: Exception" "nur der Typ im Log"
            story.MarkFails <- false
            story.Until (at 10 32)
            Expect.equal (story.Reported, story.Memory.Unsaved) (set [ question.QuestionId ], Set.empty) "nachgetragen"

        testCase "eine Frage, die während des Sendens dazukommt, bleibt offen für die nächste Nachricht" <| fun () ->
            let story = Story ()
            let late = toLenaAt (at 10 5)
            story.Until (at 10 4, [ toLenaAt (at 10 0) ])
            let ports =
                { story.Ports with
                    Send = fun message -> async {
                        story.Open <- story.Open @ [ late ]
                        return! story.Ports.Send message } }
            reportQuestionsWith (Some url) story.Memory ports |> run
            story.Now <- story.Now.AddMinutes 1.0
            story.Until (at 11 0)
            Expect.equal
                story.Sent
                [ "10:05", "Roman hat dir eine Frage gestellt"; "10:10", "Roman hat dir eine Frage gestellt" ]
                "je einmal"

        testCase "eine Ablehnung bei einem Nutzer hält den anderen nicht auf und bleibt, wenn der andere eine Nachricht bekommt" <| fun () ->
            let story = Story ()
            let romansTopic = Topic "thema-von-roman-erfunden"
            let sent = ResizeArray<string * UserId> ()
            let ports =
                { story.Ports with
                    LoadPending = fun () -> async {
                        let! pending = story.Ports.LoadPending ()
                        let roman = { UserId = romanUserId; Topic = romansTopic; EnabledSince = story.EnabledSince }
                        // Die dritte Frage gibt es erst ab 10:20.
                        let asked = pending.OpenQuestions |> List.filter (fun q -> q.AskedAt <= story.Now)
                        return { pending with Recipients = roman :: pending.Recipients; OpenQuestions = asked } }
                    Send = fun message -> async {
                        let toRoman = message.Topic = romansTopic
                        sent.Add (story.Now.ToString "HH:mm", (if toRoman then romanUserId else lenaUserId))
                        return if toRoman then Rejected 403 else Delivered } }
            story.Open <- [ askedBy lenaUserId romanUserId (at 10 0); toLenaAt (at 10 0); toLenaAt (at 10 20) ]
            for minute in 5 .. 40 do
                story.Now <- at 10 minute
                reportQuestionsWith (Some url) story.Memory ports |> run
            Expect.equal
                (List.ofSeq sent)
                [ "10:05", romanUserId; "10:05", lenaUserId; "10:25", lenaUserId ]
                "Roman ruht nach der Ablehnung, Lena bekommt beide"
            Expect.equal (story.Memory.RefusedStatus (romanUserId, romansTopic)) (Some 403) "Romans Ablehnung steht noch"

        // Der Stand gilt für alle Empfänger eines Takts, die Sendungen laufen nacheinander: bis zu zehn Sekunden je Hänger.
        testCase "wer während der Nachricht an einen anderen ausschaltet oder das Thema ersetzt, bekommt keine an das alte" <| fun () ->
            let story = Story ()
            let romansTopic = Topic "thema-von-roman-erfunden"
            let mutable romanChanged = false
            let ports =
                { story.Ports with
                    LoadPending = fun () -> async {
                        let! pending = story.Ports.LoadPending ()
                        let roman = { UserId = romanUserId; Topic = romansTopic; EnabledSince = story.EnabledSince }
                        return { pending with Recipients = pending.Recipients @ [ roman ] } }
                    StillCurrent = fun recipient -> async { return recipient.UserId <> romanUserId || not romanChanged }
                    Send = fun message -> async {
                        Expect.notEqual message.Topic romansTopic "nichts an das alte Thema"
                        romanChanged <- true
                        return Delivered } }
            let toRoman = askedBy lenaUserId romanUserId (at 10 0)
            story.Open <- [ toLenaAt (at 10 0); toRoman ]
            story.Now <- at 10 5
            reportQuestionsWith (Some url) story.Memory ports |> run
            Expect.isTrue romanChanged "Lena bekam ihre Nachricht"
            Expect.isFalse (story.Reported.Contains toRoman.QuestionId) "Romans Frage bleibt für das neue Thema offen"

        testCase "ein Fehler der Datenbank steht mit seinem Code im Log, nie mit seinem Text" <| fun () ->
            Expect.equal (errorName (Microsoft.Data.Sqlite.SqliteException ("geheim", 5))) "SqliteException, Code 5" "gesperrt"
            Expect.equal (errorName (InvalidOperationException "geheim")) "InvalidOperationException" "sonst nur der Typ"

        testCase "ohne Adresse von BB liest und sendet der Takt nichts" <| fun () ->
            let story = Story ()
            story.Open <- [ toLenaAt (at 9 0) ]
            story.Now <- at 12 0
            let ports = { story.Ports with LoadPending = fun () -> failwith "liest nicht" }
            reportQuestionsWith None story.Memory ports |> run
            Expect.isEmpty story.Sent "nichts"

        testCase "das Log nennt Status oder Typ, nie Thema oder Satz" <| fun () ->
            let story = Story ()
            story.Answers <- [ NotAccepted 500; NoAnswer "HttpRequestException"; Rejected 403 ]
            story.Until (at 11 0, [ toLenaAt (at 10 0) ])
            Expect.equal
                (List.ofSeq story.LogLines)
                [ "ntfy hat eine Nachricht nicht angenommen: Status 500"
                  "Keine Antwort von ntfy: HttpRequestException"
                  "ntfy hat eine Nachricht abgelehnt: Status 403" ]
                "drei Zeilen"

        testCase "ein gescheiterter Takt beendet den Dienst nicht" <| fun () ->
            let second = TaskCompletionSource ()
            let calls = ref 0
            let failing () = async {
                if Interlocked.Increment calls = 2 then second.TrySetResult () |> ignore
                failwith "Takt scheitert" }
            use worker = new NtfyWorker (failing, TimeSpan.FromMilliseconds 1.0)
            worker.StartAsync(CancellationToken.None).Wait ()
            Expect.isTrue (second.Task.Wait (TimeSpan.FromSeconds 10.0)) "der zweite Takt läuft"
            worker.StopAsync(CancellationToken.None).Wait ()

        testCase "das Beenden bricht einen hängenden Takt ab" <| fun () ->
            let reached, cancelled, never = TaskCompletionSource (), TaskCompletionSource (), TaskCompletionSource ()
            let hanging () = async {
                use! _ = Async.OnCancel (fun () -> cancelled.TrySetResult () |> ignore)
                reached.TrySetResult () |> ignore
                do! never.Task |> Async.AwaitTask }
            use worker = new NtfyWorker (hanging, TimeSpan.FromMilliseconds 1.0)
            worker.StartAsync(CancellationToken.None).Wait ()
            Expect.isTrue (reached.Task.Wait (TimeSpan.FromSeconds 10.0)) "der Takt läuft"
            Expect.isTrue (worker.StopAsync(CancellationToken.None).Wait (TimeSpan.FromSeconds 10.0)) "das Beenden kehrt zurück"
            Expect.isTrue (cancelled.Task.Wait (TimeSpan.FromSeconds 10.0)) "der Takt bekommt den Abbruch"
    ]

// ============================================
// Versand über eine Attrappe
// ============================================

/// Antwortet mit `answer` und hält Methode, Adresse und Rumpf fest.
type private FakeNtfy(answer: CancellationToken -> Task<HttpResponseMessage>) =
    inherit HttpMessageHandler()
    member val Requests = ResizeArray<HttpMethod * Uri * string> ()
    override this.SendAsync (request, stopping) =
        task {
            let! body = request.Content.ReadAsStringAsync ()
            this.Requests.Add (request.Method, request.RequestUri, body)
            return! answer stopping
        }

let private answering (status: int) =
    // Der Rumpf wiederholt das Thema, wie es eine Fehlermeldung von ntfy könnte.
    new FakeNtfy (fun _ -> Task.FromResult (new HttpResponseMessage (enum<HttpStatusCode> status, Content = new StringContent "thema-von-lena-erfunden")))

let private message = { Topic = lenasTopic; Sentence = "Roman hat dir eine Frage gestellt"; Click = url }

/// Die Felder des Rumpfs.
let private fieldsOf (body: string) : (string * string) list =
    use parsed = JsonDocument.Parse body
    [ for field in parsed.RootElement.EnumerateObject () -> field.Name, field.Value.GetString () ] |> List.sort

[<Tests>]
let sendTests =
    testList "Nachrichten: Versand an ntfy" [
        testCase "der Rumpf hat genau Thema, Satz und Adresse, die Anfrage-Adresse nennt das Thema nicht" <| fun () ->
            use ntfy = answering 200
            use client = httpClientOn ntfy
            Expect.equal (sendWith client message |> run) Delivered "angenommen"
            let meth, address, body = Seq.exactlyOne ntfy.Requests
            Expect.equal (meth, address.Scheme, address.PathAndQuery) (HttpMethod.Post, "https", "/") "POST an die Wurzel"
            Expect.equal
                (fieldsOf body)
                [ "click", url; "message", "Roman hat dir eine Frage gestellt"; "topic", "thema-von-lena-erfunden" ]
                "drei Felder"

        testCase "2xx ist angenommen, 4xx außer 429 abgelehnt, alles andere nicht angenommen" <| fun () ->
            for status, expected in
                [ 200, Delivered; 204, Delivered; 302, NotAccepted 302; 400, Rejected 400; 403, Rejected 403; 429, NotAccepted 429
                  499, Rejected 499; 500, NotAccepted 500; 503, NotAccepted 503 ] do
                use client = httpClientOn (answering status)
                Expect.equal (sendWith client message |> run) expected $"{status}"

        testCase "ohne Antwort nennt das Ergebnis nur den Typ der Ausnahme" <| fun () ->
            use broken = httpClientOn (new FakeNtfy (fun _ -> raise (HttpRequestException "thema-von-lena-erfunden")))
            Expect.equal (sendWith broken message |> run) (NoAnswer "HttpRequestException") "Netzfehler"
            use silent =
                httpClientOn (new FakeNtfy (fun stopping -> task {
                    do! Task.Delay (Timeout.Infinite, stopping)
                    return new HttpResponseMessage () }))
            silent.Timeout <- TimeSpan.FromMilliseconds 50.0
            match sendWith silent message |> run with
            | NoAnswer _ -> ()
            | other -> failtest $"keine Antwort erwartet: {other}"
    ]

// ============================================
// Einstellungen je Nutzer
// ============================================

/// Eine eigene Datenbank mit Nutzern und Nachrichten.
let private ownDb () : SqliteConnection * (unit -> SqliteConnection) =
    let text = $"Data Source=notifications-{Guid.NewGuid():N};Mode=Memory;Cache=Shared"
    let anchor = new SqliteConnection (text)
    anchor.Open ()
    Server.UserStore.createSchemaOn anchor
    createSchemaOn anchor
    anchor, (fun () -> new SqliteConnection (text))

/// Der Endpoint eines Nutzers auf `connect`; `send` ersetzt ntfy.
let private apiWith connect memory send publicUrl now (user: UserId option) : NotificationsApi =
    Server.Api.notificationsApiWith connect memory send publicUrl (fun () -> now) (fun () -> async.Return user)

let private okOf (result: Result<'T, 'E>) : 'T = Expect.wantOk result "Ok erwartet"
let private neverSend (_: NtfyMessage) : Async<SendResult> = failwith "sendet nicht"
let private topicOf (settings: NotificationSettings) = Expect.wantSome settings.Topic "Thema"

[<Tests>]
let settingsTests =
    testList "Nachrichten: Einstellungen" [
        testCase "zuerst aus und ohne Thema, einschalten erzeugt eines, ausschalten behält es und zeigt es nicht" <| fun () ->
            let anchor, connect = ownDb ()
            use _ = anchor
            let api = apiWith connect (DeliveryMemory ()) neverSend (Some url) (at 9 0) (Some lenaUserId)
            let off = { Configured = true; Enabled = false; Topic = None; Problem = None }
            Expect.equal (api.getNotificationSettings () |> run) (Ok off) "am Anfang"
            Expect.equal (api.setNotificationsEnabled false |> run) (Ok off) "ausschalten ohne Zeile"
            let on = api.setNotificationsEnabled true |> run |> okOf
            Expect.isTrue on.Enabled "an"
            Expect.equal (api.getNotificationSettings () |> run) (Ok on) "gespeichert"
            Expect.equal (api.setNotificationsEnabled false |> run) (Ok off) "aus"
            Expect.equal (api.setNotificationsEnabled true |> run) (Ok on) "wieder an mit demselben Thema"

        testCase "einschalten gilt ab jetzt, ein zweites Einschalten verschiebt es nicht, aus und an schon" <| fun () ->
            let anchor, connect = ownDb ()
            use _ = anchor
            let enable now enabled =
                (apiWith connect (DeliveryMemory ()) neverSend (Some url) now (Some lenaUserId)).setNotificationsEnabled enabled |> run |> okOf |> ignore
            let since () =
                use conn = connect ()
                conn.Query<string> "SELECT enabled_since FROM user_notifications" |> Seq.exactlyOne
            enable (at 9 0) true
            enable (at 10 0) true
            Expect.equal (since ()) "2026-12-20T09:00:00.0000000Z" "bleibt"
            enable (at 11 0) false
            enable (at 12 0) true
            Expect.equal (since ()) "2026-12-20T12:00:00.0000000Z" "neu"

        testCase "ein neues Thema ersetzt das alte und lässt den Zeitpunkt stehen" <| fun () ->
            let anchor, connect = ownDb ()
            use _ = anchor
            let api now = apiWith connect (DeliveryMemory ()) neverSend (Some url) now (Some lenaUserId)
            let old = (api (at 9 0)).setNotificationsEnabled true |> run |> okOf
            let renewed = (api (at 11 0)).renewNotificationTopic () |> run |> okOf
            Expect.notEqual (topicOf renewed) (topicOf old) "anderes Thema"
            use conn = connect ()
            Expect.equal (conn.Query<string> "SELECT enabled_since FROM user_notifications" |> Seq.exactlyOne) "2026-12-20T09:00:00.0000000Z" "Zeitpunkt"

        testCase "nach dem Ausschalten oder einem neuen Thema gilt der gelesene Empfänger nicht mehr" <| fun () ->
            let anchor, connect = ownDb ()
            use _ = anchor
            let api = apiWith connect (DeliveryMemory ()) neverSend (Some url) (at 9 0) (Some lenaUserId)
            let recipientOf (settings: NotificationSettings) =
                { UserId = lenaUserId; Topic = Topic (topicOf settings); EnabledSince = at 9 0 }
            let first = api.setNotificationsEnabled true |> run |> okOf |> recipientOf
            Expect.isTrue (isCurrentWith connect first |> run) "unverändert"
            let second = api.renewNotificationTopic () |> run |> okOf |> recipientOf
            Expect.equal (isCurrentWith connect first |> run, isCurrentWith connect second |> run) (false, true) "neues Thema"
            api.setNotificationsEnabled false |> run |> okOf |> ignore
            Expect.isFalse (isCurrentWith connect second |> run) "ausgeschaltet"

        testCase "jeder Nutzer bekommt nur sein eigenes Thema, ohne Nutzer gibt es keines" <| fun () ->
            let anchor, connect = ownDb ()
            use _ = anchor
            let memory = DeliveryMemory ()
            let api = apiWith connect memory neverSend (Some url) (at 9 0)
            let topics = [ for user in [ romanUserId; lenaUserId ] -> (api (Some user)).setNotificationsEnabled true |> run |> okOf |> topicOf ]
            Expect.equal [ for user in [ romanUserId; lenaUserId ] -> (api (Some user)).getNotificationSettings () |> run |> okOf |> topicOf ] topics "je das eigene"
            Expect.notEqual topics[0] topics[1] "zwei Themen"
            let nobody = api None
            Expect.equal (nobody.getNotificationSettings () |> run) (Error Server.Api.noUserText) "lesen"
            Expect.equal (nobody.setNotificationsEnabled true |> run) (Error Server.Api.unknownUserText) "einschalten"
            Expect.equal (nobody.renewNotificationTopic () |> run) (Error Server.Api.unknownUserText) "neues Thema"
            Expect.equal (nobody.sendTestMessage () |> run) (Error (TestNotSent Server.Api.noUserText)) "Testnachricht"

        testCase "das Thema liegt verschlüsselt, Nutzerliste und Einstellungen nennen es nicht" <| fun () ->
            let anchor, connect = ownDb ()
            use _ = anchor
            let topic = (apiWith connect (DeliveryMemory ()) neverSend (Some url) (at 9 0) (Some lenaUserId)).setNotificationsEnabled true |> run |> okOf |> topicOf
            use conn = connect ()
            let stored = conn.Query<string> "SELECT topic FROM user_notifications" |> Seq.exactlyOne
            Expect.isFalse (stored.Contains topic) "nicht im Klartext"
            Expect.equal (Persistence.Encryption.decrypt stored) (Ok topic) "entschlüsselbar"
            let users = (Server.Api.usersApiWith connect Guid.NewGuid).getUsers () |> run |> okOf
            Expect.isFalse ((sprintf "%A" users).Contains topic) "Nutzerliste"

        testCase "ein nicht lesbares Thema meldet sich in den Einstellungen und lässt sich ersetzen" <| fun () ->
            let anchor, connect = ownDb ()
            use _ = anchor
            let sent = ResizeArray<NtfyMessage> ()
            let api = apiWith connect (DeliveryMemory ()) (fun m -> sent.Add m; async.Return Delivered) (Some url) (at 9 0) (Some lenaUserId)
            api.setNotificationsEnabled true |> run |> ignore
            use conn = connect ()
            conn.Execute "UPDATE user_notifications SET topic = 'kaputt'" |> ignore
            Expect.equal
                (api.getNotificationSettings () |> run)
                (Ok { Configured = true; Enabled = true; Topic = None; Problem = Some topicUnreadableText })
                "Hinweis"
            Expect.equal (api.sendTestMessage () |> run) (Error (TestNotSent topicUnreadableText)) "keine Testnachricht"
            Expect.isEmpty (loadPendingWith connect () |> run).Recipients "der Takt überspringt ihn"
            Expect.isEmpty sent "nichts gesendet"
            Expect.isNone (api.renewNotificationTopic () |> run |> okOf).Problem "neues Thema"

        testCase "ohne Adresse von BB ist alles aus, auch ein eingeschaltetes Thema bleibt auf dem Server" <| fun () ->
            let anchor, connect = ownDb ()
            use _ = anchor
            (apiWith connect (DeliveryMemory ()) neverSend (Some url) (at 9 0) (Some lenaUserId)).setNotificationsEnabled true |> run |> ignore
            let api = apiWith connect (DeliveryMemory ()) neverSend None (at 9 0) (Some lenaUserId)
            Expect.equal (api.getNotificationSettings () |> run) (Ok { Configured = false; Enabled = false; Topic = None; Problem = None }) "Stand"
            Expect.equal (api.setNotificationsEnabled false |> run) (Error notConfiguredText) "schalten"
            Expect.equal (api.renewNotificationTopic () |> run) (Error notConfiguredText) "neues Thema"
            Expect.equal (api.sendTestMessage () |> run) (Error (TestNotSent notConfiguredText)) "Testnachricht"

        testCase "die Testnachricht geht an das eigene Thema, hebt eine Ablehnung auf und nennt ihren Ausgang" <| fun () ->
            let anchor, connect = ownDb ()
            use _ = anchor
            let memory = DeliveryMemory ()
            let api send = apiWith connect memory send (Some url) (at 9 0) (Some lenaUserId)
            Expect.equal ((api neverSend).sendTestMessage () |> run) (Error (TestNotSent notEnabledText)) "ausgeschaltet"
            let topic = (api neverSend).setNotificationsEnabled true |> run |> okOf |> topicOf
            memory.Refused (lenaUserId, Topic topic, 403)
            Expect.equal ((api neverSend).getNotificationSettings () |> run |> okOf).Problem (Some (refusedText 403)) "steht in den Einstellungen"
            for answer, expected in
                [ Rejected 403, TestNotSent "ntfy hat die Testnachricht abgelehnt (Status 403)."
                  NotAccepted 500, TestNotSent "ntfy nimmt gerade nichts an (Status 500). Bitte später noch einmal."
                  NoAnswer "TaskCanceledException", TestAnswerMissing ] do
                Expect.equal ((api (fun _ -> async.Return answer)).sendTestMessage () |> run) (Error expected) $"{answer}"
            Expect.isSome ((api neverSend).getNotificationSettings () |> run |> okOf).Problem "die Ablehnung bleibt stehen"
            let sent = ResizeArray<NtfyMessage> ()
            let answered = (api (fun m -> sent.Add m; async.Return Delivered)).sendTestMessage () |> run |> okOf
            Expect.equal (List.ofSeq sent) [ { Topic = Topic topic; Sentence = testSentence; Click = url } ] "eine Nachricht"
            Expect.isNone answered.Problem "in der Antwort"
            Expect.isNone ((api neverSend).getNotificationSettings () |> run |> okOf).Problem "und beim nächsten Lesen"

        testCase "eine Änderung hebt eine Ablehnung auf" <| fun () ->
            let anchor, connect = ownDb ()
            use _ = anchor
            let memory = DeliveryMemory ()
            let api = apiWith connect memory neverSend (Some url) (at 9 0) (Some lenaUserId)
            let topic = api.setNotificationsEnabled true |> run |> okOf |> topicOf
            memory.Refused (lenaUserId, Topic topic, 403)
            api.setNotificationsEnabled false |> run |> ignore
            Expect.isNone (api.setNotificationsEnabled true |> run |> okOf).Problem "aus und an"
    ]

// ============================================
// Von der Buchung bis zum Rumpf, auf der geteilten DB
// ============================================

/// Ein Takt mit den echten Lese- und Schreibwegen der Datenbank, der Uhr `now` und `client` statt ntfy.
let private tickOn (client: HttpClient) (memory: DeliveryMemory) (now: DateTime) : unit =
    let connect = global.Persistence.getConnection
    reportQuestionsWith (Some url) memory {
        UtcNow = fun () -> now
        LoadPending = loadPendingWith connect
        StillCurrent = isCurrentWith connect
        MarkNotified = markNotifiedWith connect
        Send = sendWith client
        Log = ignore }
    |> run

/// Ein eigener Nutzer mit eingeschalteten Nachrichten seit `since`; danach ist er wieder weg.
let private withListener (since: DateTime) (body: User -> string -> unit) : unit =
    RemotingPipelineTests.withTestHost ignore
    let connect = global.Persistence.getConnection
    let user : User = { Id = UserId (Guid.NewGuid ()); Name = $"Test {Guid.NewGuid():N}".Substring (0, 20) }
    use conn = connect ()
    conn.Execute ("INSERT INTO users (user_id, name, position) VALUES (@id, @name, 99)", {| id = userIdText user.Id; name = user.Name |}) |> ignore
    try
        let topic = (apiWith connect (DeliveryMemory ()) neverSend (Some url) since (Some user.Id)).setNotificationsEnabled true |> run |> okOf |> topicOf
        body user topic
    finally
        conn.Execute (
            "DELETE FROM user_notifications WHERE user_id = @id; DELETE FROM users WHERE user_id = @id",
            {| id = userIdText user.Id |}
        )
        |> ignore

let private ask (by: Decision) (user: User) (entry: EntryId) : QuestionOutcome =
    let known = Map.add user.Id user.Name knownUsers
    Ledger.CommandHandlers.askUser by known Guid.NewGuid entry user.Id |> run |> okOf

[<Tests>]
let bookingTests =
    // Geteilt: die In-Memory-DB (Buchungen, Nutzer) und die Umgebungsvariable der Adresse. Die DB-Listen laufen
    // nacheinander in dieser Gruppe, parallel zum Rest (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Nachrichten: von der Buchung bis zum Rumpf" [
        testCase "eine Buchung mit Payee, Memo, Betrag und Kategorie: davon steht nichts in der Nachricht" <| fun () ->
            withListener (at 9 0) (fun user topic ->
                // Payee „Markt“, Memo „Einkauf“, 50 €, Kategorie `DecisionCommandTests.food`.
                let entry = DecisionCommandTests.cash ()
                let shown = Ledger.Persistence.loadEntry entry |> run |> Option.get
                let question = (ask (romanAt (at 10 0)) user entry).Question.Value
                use ntfy = answering 200
                use client = httpClientOn ntfy
                tickOn client (DeliveryMemory ()) (at 10 4)
                Expect.isEmpty ntfy.Requests "noch nicht fällig"
                tickOn client (DeliveryMemory ()) (at 10 5)
                let _, _, body = Seq.exactlyOne ntfy.Requests
                Expect.equal
                    (fieldsOf body)
                    [ "click", url; "message", "Roman hat dir eine Frage gestellt"; "topic", topic ]
                    "Thema, Satz und Adresse"
                let (UserId userId), (EntryId entryId) = user.Id, entry
                for secret in
                    [ shown.Payee.Value; shown.Memo.Value; shown.Category.Value.CategoryName; string shown.Category.Value.CategoryId; "50"
                      user.Name; string entryId; string question.QuestionId; string userId ] do
                    // Ein Thema aus Zufall kann „50“ nicht enthalten (kein „0“ im Alphabet).
                    Expect.isFalse (body.Contains secret) $"„{secret}“ steht nicht in der Nachricht"
                tickOn client (DeliveryMemory ()) (at 11 0)
                Expect.equal ntfy.Requests.Count 1 "nach einem Neustart keine zweite")

        testCase "gelöschte Buchungen, Fragen von vorher und übernommene Lena-Flags melden sich nicht" <| fun () ->
            withListener (at 9 0) (fun user _ ->
                let deletedLater, before = DecisionCommandTests.cash (), DecisionCommandTests.cash ()
                ask (romanAt (at 10 0)) user deletedLater |> ignore
                Ledger.CommandHandlers.deleteEntry (romanAt (at 10 1)) deletedLater |> run |> okOf |> ignore
                ask (romanAt (at 8 0)) user before |> ignore
                use ntfy = answering 200
                use client = httpClientOn ntfy
                tickOn client (DeliveryMemory ()) (at 12 0)
                Expect.isEmpty ntfy.Requests "keine Nachricht")
            // Ein Lena-Flag trägt den Zeitpunkt seines Ereignisses und liegt damit vor jedem Einschalten.
            let id = newEntryId ()
            let flagged =
                Ledger.Domain.replay [
                    { EntryId = id; OccurredAt = at 8 0; Actor = ComdirectImport
                      Body =
                        EntryImportedFromComdirect {
                            AccountId = newLedgerAccountId (); ImportId = "BB:x"; ComdirectReference = "x"; Date = at 0 0
                            Amount = { Amount = -5m; Currency = "EUR" }; Payee = None; Memo = None; Cleared = Uncleared; Approved = false
                            FlagColor = Some "purple"; FlagName = Some "Lena" } } ]
            let question = flagged |> Option.bind (fun e -> e.OpenQuestion) |> Option.get
            Expect.isEmpty (questionsToReport (at 9 0) Set.empty lenaUserId [ question ]) "übernommenes Flag"

        testCase "gemeldet, erledigt und Rückgängig gibt keine zweite Nachricht" <| fun () ->
            withListener (at 9 0) (fun user _ ->
                let entry = DecisionCommandTests.cash ()
                let question = (ask (romanAt (at 10 0)) user entry).Question.Value
                use ntfy = answering 200
                use client = httpClientOn ntfy
                tickOn client (DeliveryMemory ()) (at 10 5)
                let known = Map.add user.Id user.Name knownUsers
                let resolved =
                    Ledger.CommandHandlers.resolveQuestion { At = at 10 6; User = user.Id } known entry question.QuestionId |> run |> okOf
                Ledger.CommandHandlers.undoQuestion { At = at 10 7; User = user.Id } known resolved.Undo.Value |> run |> okOf |> ignore
                tickOn client (DeliveryMemory ()) (at 12 0)
                Expect.equal ntfy.Requests.Count 1 "eine Nachricht")

        // Über `Api.webApp`: Der Header wählt den Nutzer, das Thema eines anderen kommt nicht mit. „Testnachricht“ ruft dieser Fall
        // nie auf, sie ginge mit gesetzter Adresse an ntfy.
        testCase "über den Server gibt es das Thema nur zum eigenen Header" <| fun () ->
            let variable = Server.ServerConfig.publicUrlVariable
            let call client user endpoint args =
                RemotingPipelineTests.sendAs user client (HttpMethod.Post, $"/api/NotificationsApi/{endpoint}", Some args) |> snd
            let settingsOf (answer: string) =
                JsonConvert.DeserializeObject<Result<NotificationSettings, string>> (answer, FableJsonConverter ())
            Environment.SetEnvironmentVariable (variable, url)
            try
                RemotingPipelineTests.withTestHost (fun client ->
                    let headers = [ romanUserId; lenaUserId ] |> List.map (userIdText >> Some)
                    let topics = [ for user in headers -> call client user "setNotificationsEnabled" "[true]" |> settingsOf |> okOf |> topicOf ]
                    Expect.notEqual topics[0] topics[1] "zwei Themen"
                    Expect.equal
                        [ for user in headers -> call client user "getNotificationSettings" "[]" |> settingsOf |> okOf |> topicOf ]
                        topics
                        "je das eigene"
                    for user in [ None; Some "kein-nutzer"; Some (string (Guid.NewGuid ())) ] do
                        Expect.equal (call client user "getNotificationSettings" "[]" |> settingsOf) (Error Server.Api.noUserText) $"{user}"
                    for endpoint in [ "SettingsApi/getSettings"; "UsersApi/getUsers" ] do
                        let answer = RemotingPipelineTests.sendAs headers[1] client (HttpMethod.Post, $"/api/{endpoint}", Some "[]") |> snd
                        for topic in topics do
                            Expect.isFalse (answer.Contains topic) $"{endpoint} nennt kein Thema")
            finally
                Environment.SetEnvironmentVariable (variable, null)
                use conn = global.Persistence.getConnection ()
                conn.Execute "DELETE FROM user_notifications" |> ignore
    ]
