module NotificationTests

// Nachrichten über Web-Push an den Gefragten (ledger-fkbqw, ADR 0124; Fälligkeit und Satz aus ledger-g47hp):
//
//  * Fälligkeit, Auswahl und Satz, dazu der Takt über einen simulierten Verlauf mit eigener Uhr, auch mit zwei Geräten;
//  * die Anfrage an den Push-Dienst über einen eingespeisten `HttpClient`, ihr Rumpf im Test entschlüsselt (kein Test
//    erreicht einen Push-Dienst);
//  * das Abo je Gerät, BBs Schlüsselpaar und wer was sieht;
//  * der Weg von einer echten Buchung bis zum Rumpf auf der In-Memory-DB, und der Header über `Api.webApp`.

open System
open System.Net
open System.Net.Http
open System.Security.Cryptography
open System.Text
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
open Server.NotificationWorker

let private run work = Async.RunSynchronously work
/// Uhrzeit (UTC) am 20.12.2026.
let private at (hour: int) (minute: int) = DateTime(2026, 12, 20, hour, minute, 0, DateTimeKind.Utc)
let private kim = UserId (Guid.Parse "9a1d6a52-0000-4000-8000-0000000000bb")
let private names : UserNames = Map.ofList [ romanUserId, "Roman"; lenaUserId, "Lena"; kim, "Kim" ]
let private url = "https://bb.example"

// ============================================
// Ein Browser mit Abo
// ============================================

let private base64Url (bytes: byte[]) = Buffers.Text.Base64Url.EncodeToString (ReadOnlySpan bytes)
let private bytesOf (text: string) = Buffers.Text.Base64Url.DecodeFromChars (text.AsSpan ())
let private pointOf (key: ECDiffieHellman) =
    let q = (key.ExportParameters false).Q
    Array.concat [ [| 4uy |]; q.X; q.Y ]

/// Ein Gerät mit einem erfundenen Abo: der private Schlüssel bleibt hier und entschlüsselt, was BB sendet (RFC 8291).
type private Browser(endpoint: string) =
    let key = ECDiffieHellman.Create ECCurve.NamedCurves.nistP256
    let auth = RandomNumberGenerator.GetBytes 16
    member _.Device : DeviceSubscription = { Endpoint = endpoint; P256dh = base64Url (pointOf key); Auth = base64Url auth }
    member _.Decrypt (body: byte[]) : string =
        let salt, sender, cipher = body[0..15], body[21..85], body[86..]
        let other = ECParameters (Curve = ECCurve.NamedCurves.nistP256, Q = ECPoint (X = sender[1..32], Y = sender[33..64]))
        use other = ECDiffieHellman.Create other
        let secret = key.DeriveRawSecretAgreement other.PublicKey
        let derive (ikm: byte[]) (salt: byte[]) (length: int) (info: byte[]) = HKDF.DeriveKey (HashAlgorithmName.SHA256, ikm, length, salt, info)
        let shared = derive secret auth 32 (Array.concat [ Encoding.ASCII.GetBytes "WebPush: info\000"; pointOf key; sender ])
        let contentKey = derive shared salt 16 (Encoding.ASCII.GetBytes "Content-Encoding: aes128gcm\000")
        let nonce = derive shared salt 12 (Encoding.ASCII.GetBytes "Content-Encoding: nonce\000")
        let plain = Array.zeroCreate<byte> (cipher.Length - 16)
        use gcm = new AesGcm (contentKey, 16)
        gcm.Decrypt (nonce, cipher[.. cipher.Length - 17], cipher[cipher.Length - 16 ..], plain)
        // Nach dem Inhalt steht das Ende-Zeichen 2, dahinter nur Auffüllung mit 0.
        let length = Array.FindLastIndex (plain, fun b -> b <> 0uy)
        Expect.equal plain[length] 2uy "Ende-Zeichen"
        Encoding.UTF8.GetString (plain, 0, length)

let private lenasPhone = Browser "https://fcm.googleapis.com/fcm/send/lenas-handy-erfunden"
let private lenasPc = Browser "https://updates.push.services.mozilla.com/wpush/v2/lenas-pc-erfunden"
let private romansPhone = Browser "https://fcm.googleapis.com/fcm/send/romans-handy-erfunden"
let private phone = lenasPhone.Device
let private onlyQuestions : DeviceNotices = { Questions = true; BankLoss = false }
/// Nichts davon darf in Log, Fehlertext oder Antwort stehen.
let private secretsOf (browser: Browser) = [ browser.Device.Endpoint; browser.Device.P256dh; browser.Device.Auth ]
let private deviceOf (user: UserId) (since: DateTime) (browser: Browser) : Recipient =
    { UserId = user; Subscription = browser.Device; EnabledSince = since; Notices = onlyQuestions }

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

        testCase "Abo und Schlüssel stehen in keiner Ausgabe" <| fun () ->
            let keys = newVapidKeys ()
            let notice = { Subscription = phone; Sentence = "x"; Target = questionsTarget; Tag = questionsTag; Sender = url }
            for shown in [ string phone; sprintf "%A" phone; sprintf "%A" notice; sprintf "%A" (deviceOf lenaUserId (at 9 0) lenasPhone); string keys; sprintf "%A" keys ] do
                for secret in keys.PrivateKey :: secretsOf lenasPhone do
                    Expect.isFalse (shown.Contains secret) shown
    ]

// ============================================
// Der Takt über einen Verlauf
// ============================================

/// Ein Verlauf mit eigener Uhr: offene Fragen, was in der Datenbank als gemeldet steht, und die Antworten des Push-Dienstes (danach
/// nimmt er alles an). `Minutes` lässt den Takt je Minute laufen.
type private Story() =
    member val Now = at 9 0 with get, set
    member val Devices : Recipient list = [ deviceOf lenaUserId (at 9 0) lenasPhone ] with get, set
    member val Open : EntryQuestion list = [] with get, set
    member val Reported : Set<Guid> = Set.empty with get, set
    member val Memory = DeliveryMemory () with get, set
    member val Answers : SendResult list = [] with get, set
    member val MarkFails = false with get, set
    member val Attempts = ResizeArray<string * string> ()
    /// Uhrzeit und Gerät je Versuch.
    member val Targets = ResizeArray<string * DeviceSubscription> ()
    member val LogLines = ResizeArray<string> ()
    member this.Ports : ReportPorts = {
        UtcNow = fun () -> this.Now
        LoadPending = fun () -> async {
            return
                { Recipients = this.Devices
                  OpenQuestions = this.Open; Reported = this.Reported; Names = names } }
        StillCurrent = fun _ -> async.Return true
        MarkNotified = fun _ ids -> async {
            if this.MarkFails then failwith "Datenbank gesperrt"
            this.Reported <- Set.union this.Reported (Set.ofList ids) }
        Send = fun message -> async {
            this.Attempts.Add (this.Now.ToString "HH:mm", message.Sentence)
            this.Targets.Add (this.Now.ToString "HH:mm", message.Subscription)
            match this.Answers with
            | next :: rest ->
                this.Answers <- rest
                return next
            | [] -> return Delivered }
        LoadPendingLoss = fun () -> async.Return None
        LossStillCurrent = fun _ _ -> failwith "kein Verlust"
        MarkLossNotified = fun _ _ -> failwith "kein Verlust"
        RemoveDevice = fun gone -> async { this.Devices <- this.Devices |> List.filter (fun device -> device.Subscription <> gone) }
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

        testCase "nimmt der Push-Dienst nichts an, versucht BB es nach 1, 5, 15 und je 60 Minuten mit der dann aktuellen Zahl" <| fun () ->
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

        testCase "nach einer Ablehnung mit 4xx ruht der Versand an dieses Gerät, bis BB sie vergisst oder ein neues Abo da ist" <| fun () ->
            let blocked () =
                let story = Story ()
                story.Answers <- [ Rejected 403 ]
                story.Until (at 12 0, [ toLenaAt (at 10 0) ])
                Expect.equal (story.Sent |> List.map fst) [ "10:05" ] "kein zweiter Versuch"
                Expect.equal (story.Memory.RefusedStatus phone.Endpoint) (Some 403) "für die Einstellungen"
                story
            let renewed = blocked ()
            renewed.Devices <- [ deviceOf lenaUserId (at 9 0) lenasPc ]
            renewed.Until (at 12 5)
            Expect.equal (renewed.Sent |> List.map fst) [ "10:05"; "12:01" ] "neues Abo"
            let forgotten = blocked ()
            forgotten.Memory.Forget phone.Endpoint
            forgotten.Until (at 12 5)
            Expect.equal (forgotten.Sent |> List.map fst) [ "10:05"; "12:01" ] "vergessen"

        testCase "zwei Geräte bekommen beide die Nachricht, je einmal" <| fun () ->
            let story = Story (Devices = [ deviceOf lenaUserId (at 9 0) lenasPhone; deviceOf lenaUserId (at 9 0) lenasPc ])
            story.Until (at 12 0, [ toLenaAt (at 10 0) ])
            Expect.equal (List.ofSeq story.Targets) [ "10:05", phone; "10:05", lenasPc.Device ] "beide im selben Takt"

        testCase "nimmt ein Gerät an und das andere nicht, gilt die Frage als gemeldet, in jeder Reihenfolge" <| fun () ->
            for answers in [ [ Delivered; NotAccepted 500 ]; [ NotAccepted 500; Delivered ] ] do
                let story = Story (Devices = [ deviceOf lenaUserId (at 9 0) lenasPhone; deviceOf lenaUserId (at 9 0) lenasPc ])
                let question = toLenaAt (at 10 0)
                story.Answers <- answers
                story.Until (at 13 0, [ question ])
                Expect.equal story.Targets.Count 2 $"{answers}: keine zweite Nachricht"
                Expect.equal story.Reported (set [ question.QuestionId ]) $"{answers}: gemeldet"

        testCase "jedes Gerät bekommt nur Fragen seit seinem Einschalten" <| fun () ->
            let story = Story (Devices = [ deviceOf lenaUserId (at 9 0) lenasPhone; deviceOf lenaUserId (at 10 1) lenasPc ])
            story.Until (at 12 0, [ toLenaAt (at 10 0); toLenaAt (at 10 2) ])
            Expect.equal story.Sent [ "10:07", "Roman hat dir 2 Fragen gestellt"; "10:07", "Roman hat dir eine Frage gestellt" ] "zwei Zahlen"

        testCase "die Pause eines Geräts hält das andere nicht auf und hebelt sein Bündeln nicht aus" <| fun () ->
            // Die Frage um 10:00 geht nur das abgelehnte Handy an; der PC ist erst ab 10:30 dabei.
            let story = Story (Devices = [ deviceOf lenaUserId (at 9 0) lenasPhone; deviceOf lenaUserId (at 10 30) lenasPc ])
            story.Answers <- [ Rejected 403 ]
            story.Until (at 12 0, [ toLenaAt (at 10 0); toLenaAt (at 11 0); toLenaAt (at 11 3) ])
            Expect.equal (List.ofSeq story.Targets) [ "10:05", phone; "11:08", lenasPc.Device ] "der PC 5 Minuten nach der letzten"

        testCase "ein verschwundenes Abo wird gelöscht, die Frage bleibt offen für das nächste Gerät" <| fun () ->
            let story = Story ()
            let question = toLenaAt (at 10 0)
            story.Answers <- [ Gone ]
            story.Until (at 11 0, [ question ])
            Expect.equal (story.Sent |> List.map fst, story.Devices) ([ "10:05" ], []) "ein Versuch, dann weg"
            Expect.isEmpty story.Reported "nicht gemeldet"

        testCase "lässt sich ein verschwundenes Abo nicht löschen, macht BB eine Pause wie nach einem Fehlschlag" <| fun () ->
            let story = Story ()
            story.Open <- [ toLenaAt (at 10 0) ]
            let ports = { story.Ports with Send = (fun m -> async { let! _ = story.Ports.Send m in return Gone }); RemoveDevice = fun _ -> failwith "Datenbank gesperrt" }
            for minute in 5 .. 11 do
                story.Now <- at 10 minute
                reportQuestionsWith (Some url) story.Memory ports |> run
            Expect.equal (story.Sent |> List.map fst) [ "10:05"; "10:06"; "10:11" ] "1 und 5 Minuten"
            Expect.allEqual story.LogLines "Abgelaufenes Abo nicht gelöscht: Exception" "nur der Typ im Log"

        testCase "ohne lesbare Schlüssel macht BB Pausen und nennt es im Log" <| fun () ->
            let story = Story ()
            story.Answers <- [ NoKeys; NoKeys ]
            story.Until (at 11 0, [ toLenaAt (at 10 0) ])
            Expect.equal (story.Sent |> List.map fst) [ "10:05"; "10:06"; "10:11" ] "1 und 5 Minuten"
            Expect.equal (List.ofSeq story.LogLines) (List.replicate 2 "Nachricht nicht gesendet: Schlüssel nicht lesbar") "Log"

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
            Expect.equal (story.Reported, story.Memory.UnsavedQuestions.Ids) (set [ question.QuestionId ], Set.empty) "nachgetragen"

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
            let romansDevice = deviceOf romanUserId (at 9 0) romansPhone
            let sent = ResizeArray<string * UserId> ()
            let ports =
                { story.Ports with
                    LoadPending = fun () -> async {
                        let! pending = story.Ports.LoadPending ()
                        // Die dritte Frage gibt es erst ab 10:20.
                        let asked = pending.OpenQuestions |> List.filter (fun q -> q.AskedAt <= story.Now)
                        return { pending with Recipients = romansDevice :: pending.Recipients; OpenQuestions = asked } }
                    Send = fun message -> async {
                        let toRoman = message.Subscription = romansDevice.Subscription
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
            Expect.equal (story.Memory.RefusedStatus romansDevice.Subscription.Endpoint) (Some 403) "Romans Ablehnung steht noch"

        // Der Stand gilt für alle Empfänger eines Takts, die Sendungen laufen nacheinander: bis zu zehn Sekunden je Hänger.
        testCase "wer während der Nachricht an einen anderen ausschaltet, bekommt keine mehr" <| fun () ->
            let story = Story ()
            let romansDevice = deviceOf romanUserId (at 9 0) romansPhone
            let mutable romanChanged = false
            let ports =
                { story.Ports with
                    LoadPending = fun () -> async {
                        let! pending = story.Ports.LoadPending ()
                        return { pending with Recipients = pending.Recipients @ [ romansDevice ] } }
                    StillCurrent = fun recipient -> async { return recipient.UserId <> romanUserId || not romanChanged }
                    Send = fun message -> async {
                        Expect.notEqual message.Subscription romansDevice.Subscription "nichts an das alte Abo"
                        romanChanged <- true
                        return Delivered } }
            let toRoman = askedBy lenaUserId romanUserId (at 10 0)
            story.Open <- [ toLenaAt (at 10 0); toRoman ]
            story.Now <- at 10 5
            reportQuestionsWith (Some url) story.Memory ports |> run
            Expect.isTrue romanChanged "Lena bekam ihre Nachricht"
            Expect.isFalse (story.Reported.Contains toRoman.QuestionId) "Romans Frage bleibt offen"

        testCase "ein Fehler der Datenbank steht mit seinem Code im Log, nie mit seinem Text" <| fun () ->
            Expect.equal (global.Persistence.errorName (Microsoft.Data.Sqlite.SqliteException ("geheim", 5))) "SqliteException, Code 5" "gesperrt"
            Expect.equal (global.Persistence.errorName (InvalidOperationException "geheim")) "InvalidOperationException" "sonst nur der Typ"

        testCase "ohne Adresse von BB liest und sendet der Takt nichts" <| fun () ->
            let story = Story ()
            story.Open <- [ toLenaAt (at 9 0) ]
            story.Now <- at 12 0
            let ports = { story.Ports with LoadPending = fun () -> failwith "liest nicht" }
            reportQuestionsWith None story.Memory ports |> run
            Expect.isEmpty story.Sent "nichts"

        testCase "das Log nennt Status oder Typ, nie Abo oder Satz" <| fun () ->
            let story = Story ()
            story.Answers <- [ NotAccepted 500; NoAnswer "HttpRequestException"; Rejected 403; Gone ]
            story.Until (at 11 0, [ toLenaAt (at 10 0) ])
            story.Memory.Forget phone.Endpoint
            story.Until (at 11 5)
            Expect.equal
                (List.ofSeq story.LogLines)
                [ "Push-Dienst hat eine Nachricht nicht angenommen: Status 500"
                  "Keine Antwort vom Push-Dienst: HttpRequestException"
                  "Push-Dienst hat eine Nachricht abgelehnt: Status 403"
                  "Ein Abo gibt es beim Push-Dienst nicht mehr, gelöscht" ]
                "vier Zeilen"

        testCase "ein gescheiterter Takt beendet den Dienst nicht" <| fun () ->
            let second = TaskCompletionSource ()
            let calls = ref 0
            let failing () = async {
                if Interlocked.Increment calls = 2 then second.TrySetResult () |> ignore
                failwith "Takt scheitert" }
            use worker = new NotificationWorker (failing, TimeSpan.FromMilliseconds 1.0)
            worker.StartAsync(CancellationToken.None).Wait ()
            Expect.isTrue (second.Task.Wait (TimeSpan.FromSeconds 10.0)) "der zweite Takt läuft"
            worker.StopAsync(CancellationToken.None).Wait ()

        testCase "das Beenden bricht einen hängenden Takt ab" <| fun () ->
            let reached, cancelled, never = TaskCompletionSource (), TaskCompletionSource (), TaskCompletionSource ()
            let hanging () = async {
                use! _ = Async.OnCancel (fun () -> cancelled.TrySetResult () |> ignore)
                reached.TrySetResult () |> ignore
                do! never.Task |> Async.AwaitTask }
            use worker = new NotificationWorker (hanging, TimeSpan.FromMilliseconds 1.0)
            worker.StartAsync(CancellationToken.None).Wait ()
            Expect.isTrue (reached.Task.Wait (TimeSpan.FromSeconds 10.0)) "der Takt läuft"
            Expect.isTrue (worker.StopAsync(CancellationToken.None).Wait (TimeSpan.FromSeconds 10.0)) "das Beenden kehrt zurück"
            Expect.isTrue (cancelled.Task.Wait (TimeSpan.FromSeconds 10.0)) "der Takt bekommt den Abbruch"
    ]

// ============================================
// Versand über eine Attrappe
// ============================================

/// Was beim Push-Dienst ankam.
type private Sent = { Method: HttpMethod; Address: string; Encoding: string list; Authorization: string; Urgency: string; Body: byte[] }

/// Antwortet mit `answer` und hält die Anfrage fest.
type private FakePushService(answer: CancellationToken -> Task<HttpResponseMessage>) =
    inherit HttpMessageHandler()
    member val Requests = ResizeArray<Sent> ()
    override this.SendAsync (request, stopping) =
        task {
            let! body = request.Content.ReadAsByteArrayAsync ()
            this.Requests.Add
                { Method = request.Method; Address = string request.RequestUri; Body = body
                  Encoding = List.ofSeq request.Content.Headers.ContentEncoding
                  Authorization = string request.Headers.Authorization
                  Urgency = request.Headers.GetValues "Urgency" |> String.concat "," }
            return! answer stopping
        }

let private answering (status: int) =
    new FakePushService (fun _ ->
        let answer = new HttpResponseMessage (enum<HttpStatusCode> status, Content = new StringContent (String.concat " " (secretsOf lenasPhone)))
        // Ein eigenes Warten des Pakets nach 429 ließe den Test hängen.
        if status = 429 then answer.Headers.Add ("Retry-After", "3600")
        Task.FromResult answer)

let private keys = newVapidKeys ()
let private notice = { Subscription = phone; Sentence = "Roman hat dir eine Frage gestellt"; Target = questionsTarget; Tag = questionsTag; Sender = url }

/// Die Felder des entschlüsselten Rumpfs.
let private fieldsOf (body: string) : (string * string) list =
    use parsed = JsonDocument.Parse body
    [ for field in parsed.RootElement.EnumerateObject () -> field.Name, field.Value.GetString () ] |> List.sort

/// Der Ausweis (JWT) aus `Authorization: vapid t=…, k=…`, geprüft gegen den Schlüssel `k`.
let private vapidOf (authorization: string) : JsonElement * string =
    Expect.stringStarts authorization "vapid " "VAPID nach RFC 8292"
    let parts = authorization.Substring(6).Split ',' |> Array.map (fun part -> let part = part.Trim () in part.Substring (0, 1), part.Substring 2) |> Map.ofArray
    let token = parts["t"].Split '.'
    let point = bytesOf parts["k"]
    use verifier = ECDsa.Create (ECParameters (Curve = ECCurve.NamedCurves.nistP256, Q = ECPoint (X = point[1..32], Y = point[33..64])))
    Expect.isTrue (verifier.VerifyData (Encoding.ASCII.GetBytes $"{token[0]}.{token[1]}", bytesOf token[2], HashAlgorithmName.SHA256)) "Unterschrift"
    (JsonDocument.Parse (ReadOnlyMemory (bytesOf token[1]))).RootElement, parts["k"]

[<Tests>]
let sendTests =
    testList "Nachrichten: Versand an den Push-Dienst" [
        testCase "die Anfrage ist mit aes128gcm verschlüsselt, weist BB aus und trägt nur Satz, Ziel und Kennung" <| fun () ->
            use service = answering 201
            use client = httpClientOn service
            Expect.equal (sendWith client keys notice |> run) Delivered "angenommen"
            let sent = Seq.exactlyOne service.Requests
            Expect.equal (sent.Method, sent.Address, sent.Encoding, sent.Urgency) (HttpMethod.Post, phone.Endpoint, [ "aes128gcm" ], "high") "Anfrage"
            Expect.equal
                (fieldsOf (lenasPhone.Decrypt sent.Body))
                [ "sentence", "Roman hat dir eine Frage gestellt"; "tag", "bb-fragen"; "target", "#/fragen" ]
                "drei Felder"
            Expect.isFalse ((Encoding.UTF8.GetString sent.Body).Contains "Frage") "nicht im Klartext"
            let claims, publicKey = vapidOf sent.Authorization
            Expect.equal publicKey keys.PublicKey "BBs öffentlicher Schlüssel"
            Expect.equal ((claims.GetProperty "aud").GetString (), (claims.GetProperty "sub").GetString ()) ("https://fcm.googleapis.com", url) "Empfänger und Absender"
            Expect.isFalse (sent.Authorization.Contains keys.PrivateKey) "ohne den privaten Schlüssel"

        testCase "das Ziel der Nachricht ist die Seite „Fragen an dich“" <| fun () ->
            Expect.equal (Types.Routing.parseUrl (questionsTarget.Substring(2).Split '/' |> List.ofArray)) Types.Page.Questions "Route"

        testCase "2xx ist angenommen, 404 und 410 weg, sonst 4xx außer 429 abgelehnt, alles andere nicht angenommen" <| fun () ->
            for status, expected in
                [ 200, Delivered; 201, Delivered; 204, Delivered; 302, NotAccepted 302; 400, Rejected 400; 403, Rejected 403; 404, Gone
                  410, Gone; 413, Rejected 413; 429, NotAccepted 429; 499, Rejected 499; 500, NotAccepted 500; 503, NotAccepted 503 ] do
                use client = httpClientOn (answering status)
                Expect.equal (sendWith client keys notice |> run) expected $"{status}"

        testCase "ohne Antwort nennt das Ergebnis nur den Typ der Ausnahme" <| fun () ->
            use broken = httpClientOn (new FakePushService (fun _ -> raise (HttpRequestException phone.Endpoint)))
            Expect.equal (sendWith broken keys notice |> run) (NoAnswer "HttpRequestException") "Netzfehler"
            use silent =
                httpClientOn (new FakePushService (fun stopping -> task {
                    do! Task.Delay (Timeout.Infinite, stopping)
                    return new HttpResponseMessage () }))
            silent.Timeout <- TimeSpan.FromMilliseconds 50.0
            match sendWith silent keys notice |> run with
            | NoAnswer _ -> ()
            | other -> failtest $"keine Antwort erwartet: {other}"
    ]

// ============================================
// Abos je Gerät
// ============================================

/// Der Gate-Lauf hat keinen `BUDGETBUDDY_ENCRYPTION_KEY`, ohne ihn erzeugt BB kein Schlüsselpaar.
let private withKey (_: string) = "gesetzt"
/// Legt das Schlüsselpaar an, danach lesen es alle Wege.
let private createKeys (connect: unit -> SqliteConnection) : VapidKeys = Expect.wantOk (loadKeysFrom withKey connect ignore |> run) "Schlüssel"

/// Eine eigene Datenbank mit Nutzern, leerem Kassenbuch und Nachrichten, noch ohne Schlüsselpaar.
let private bareDb () : SqliteConnection * (unit -> SqliteConnection) =
    let text = $"Data Source=notifications-{Guid.NewGuid():N};Mode=Memory;Cache=Shared"
    let anchor = new SqliteConnection (text)
    anchor.Open ()
    Server.UserStore.createSchemaOn anchor
    EventStore.createSchemaOn anchor
    Ledger.Persistence.initializeLedgerSchemaOn anchor
    createSchemaOn anchor
    anchor, (fun () -> new SqliteConnection (text))

let private ownDb () : SqliteConnection * (unit -> SqliteConnection) =
    let anchor, connect = bareDb ()
    createKeys connect |> ignore
    anchor, connect

/// Der Endpoint eines Nutzers auf `connect`; `send` ersetzt den Push-Dienst.
let private apiLogging log connect memory send publicUrl now (user: UserId option) : NotificationsApi =
    Server.Api.notificationsApiWith connect log memory send publicUrl (fun () -> now) (fun () -> async.Return user)
let private apiWith connect = apiLogging ignore connect

let private okOf (result: Result<'T, 'E>) : 'T = Expect.wantOk result "Ok erwartet"
let private neverSend (_: PushNotice) : Async<SendResult> = failwith "sendet nicht"
let private phoneEndpoint = Some phone.Endpoint

[<Tests>]
let settingsTests =
    testList "Nachrichten: Abos" [
        testCase "zuerst kennt der Server das Gerät nicht, einschalten speichert es, ausschalten löscht es" <| fun () ->
            let anchor, connect = ownDb ()
            use _ = anchor
            let api = apiWith connect (DeliveryMemory ()) neverSend (Some url) (at 9 0) (Some lenaUserId)
            let start = api.getNotificationSettings None |> run |> okOf
            Expect.isSome start.PublicKey "der öffentliche Schlüssel für den Browser"
            Expect.equal (start.Notices, start.Problem) (DeviceNotices.none, None) "am Anfang"
            Expect.equal (api.getNotificationSettings phoneEndpoint |> run) (Ok start) "unbekanntes Abo"
            Expect.equal (api.subscribeDevice lenasPhone.Device onlyQuestions |> run) (Ok { start with Notices = onlyQuestions }) "ein"
            Expect.equal (api.getNotificationSettings phoneEndpoint |> run) (Ok { start with Notices = onlyQuestions }) "gespeichert"
            Expect.isFalse (api.getNotificationSettings (Some lenasPc.Device.Endpoint) |> run |> okOf).Notices.Questions "nur dieses Gerät"
            Expect.equal (api.unsubscribeDevice phone.Endpoint |> run) (Ok start) "aus"
            Expect.isEmpty (loadPendingWith connect () |> run).Recipients "gelöscht"

        testCase "ein zweites Speichern desselben Abos ersetzt die Schlüssel und lässt den Zeitpunkt stehen" <| fun () ->
            let anchor, connect = ownDb ()
            use _ = anchor
            let subscribe now device = (apiWith connect (DeliveryMemory ()) neverSend (Some url) now (Some lenaUserId)).subscribeDevice device onlyQuestions |> run |> okOf |> ignore
            subscribe (at 9 0) lenasPhone.Device
            let renewed = Browser phone.Endpoint
            subscribe (at 11 0) renewed.Device
            Expect.equal (loadPendingWith connect () |> run).Recipients [ deviceOf lenaUserId (at 9 0) renewed ] "eine Zeile"

        testCase "wechselt das Gerät von Roman zu Lena, gehen nur noch Nachrichten an Lena dorthin, ältere Fragen nicht" <| fun () ->
            let anchor, connect = ownDb ()
            use _ = anchor
            let api now user = apiWith connect (DeliveryMemory ()) neverSend (Some url) now (Some user)
            (api (at 9 0) romanUserId).subscribeDevice lenasPhone.Device onlyQuestions |> run |> okOf |> ignore
            let before = (loadPendingWith connect () |> run).Recipients |> List.exactlyOne
            Expect.isTrue ((api (at 10 0) lenaUserId).subscribeDevice lenasPhone.Device onlyQuestions |> run |> okOf).Notices.Questions "Lena"
            let devices = (loadPendingWith connect () |> run).Recipients
            Expect.equal devices [ deviceOf lenaUserId (at 10 0) lenasPhone ] "gehört Lena, ab jetzt"
            Expect.isFalse ((api (at 10 0) romanUserId).getNotificationSettings phoneEndpoint |> run |> okOf).Notices.Questions "für Roman nicht mehr"
            Expect.isFalse (isCurrentWith connect before |> run) "ein schon gelesener Empfänger gilt nicht mehr"
            let story = Story (Devices = devices, Now = at 10 0)
            story.Until (at 12 0, [ toLenaAt (at 9 30); askedBy lenaUserId romanUserId (at 10 30); toLenaAt (at 11 0) ])
            Expect.equal story.Sent [ "11:05", "Roman hat dir eine Frage gestellt" ] "nur Lenas neue Frage"

        testCase "nach dem Ausschalten gilt der gelesene Empfänger nicht mehr" <| fun () ->
            let anchor, connect = ownDb ()
            use _ = anchor
            let api = apiWith connect (DeliveryMemory ()) neverSend (Some url) (at 9 0) (Some lenaUserId)
            api.subscribeDevice lenasPhone.Device onlyQuestions |> run |> okOf |> ignore
            let device = deviceOf lenaUserId (at 9 0) lenasPhone
            Expect.isTrue (isCurrentWith connect device |> run) "unverändert"
            api.unsubscribeDevice phone.Endpoint |> run |> okOf |> ignore
            Expect.isFalse (isCurrentWith connect device |> run) "ausgeschaltet"

        testCase "ein ungültiges Abo lehnt BB mit allen Gründen ab, ohne Adresse oder Schlüssel zu nennen" <| fun () ->
            let anchor, connect = ownDb ()
            use _ = anchor
            let api = apiWith connect (DeliveryMemory ()) neverSend (Some url) (at 9 0) (Some lenaUserId)
            let device = lenasPhone.Device
            let offCurve = base64Url (Array.append [| 4uy |] (Array.create 64 7uy))
            let https, host, keys = Server.Validation.EndpointNotHttpsText, Server.Validation.EndpointUnknownHostText, Server.Validation.SubscriptionKeysInvalidText
            for changed, expected in
                [ { device with Endpoint = "http://fcm.googleapis.com/fcm/send/x" }, https
                  { device with Endpoint = "kein-link" }, https
                  { device with Endpoint = null }, https
                  { device with Endpoint = "https://boese.example/fcm.googleapis.com" }, host
                  { device with Endpoint = "https://fcm.googleapis.com.boese.example/x" }, host
                  { device with Endpoint = "https://fcm.googleapis.com@boese.example/x" }, host
                  { device with Endpoint = "https://fcm.googleapis.com:8443/x" }, host
                  { device with Endpoint = "https://127.0.0.1/x" }, host
                  { device with P256dh = "kaputt!" }, keys
                  { device with P256dh = offCurve }, keys
                  { device with Auth = null }, keys
                  { device with Auth = "AAAA" }, keys
                  { Endpoint = "http://x"; P256dh = ""; Auth = "" }, https + " " + keys ] do
                Expect.equal (api.subscribeDevice changed onlyQuestions |> run) (Error expected) $"{changed.Endpoint}"
            Expect.isEmpty (loadPendingWith connect () |> run).Recipients "nichts gespeichert"
            for browser in [ lenasPhone; lenasPc ] do api.subscribeDevice browser.Device onlyQuestions |> run |> okOf |> ignore

        testCase "ohne bekannten Nutzer antwortet jeder Aufruf mit einem Fehler" <| fun () ->
            let anchor, connect = ownDb ()
            use _ = anchor
            let nobody = apiWith connect (DeliveryMemory ()) neverSend (Some url) (at 9 0) None
            Expect.equal (nobody.getNotificationSettings phoneEndpoint |> run) (Error Server.Api.noUserText) "lesen"
            Expect.equal (nobody.subscribeDevice lenasPhone.Device onlyQuestions |> run) (Error Server.Api.unknownUserText) "einschalten"
            Expect.equal (nobody.unsubscribeDevice phone.Endpoint |> run) (Error Server.Api.unknownUserText) "ausschalten"
            Expect.equal (nobody.sendTestMessage phone.Endpoint |> run) (Error (TestNotSent Server.Api.noUserText)) "Testnachricht"

        testCase "der private Schlüssel liegt verschlüsselt, bleibt derselbe und geht an keinen Client" <| fun () ->
            let anchor, connect = bareDb ()
            use _ = anchor
            let keys = createKeys connect
            Expect.equal (loadKeysWith connect ignore |> run) (Ok keys) "einmal erzeugt"
            use conn = connect ()
            let stored = conn.Query<string> "SELECT private_key FROM push_keys" |> Seq.exactlyOne
            Expect.isFalse (stored.Contains keys.PrivateKey) "nicht im Klartext"
            Expect.equal (Persistence.Encryption.decrypt stored) (Ok keys.PrivateKey) "entschlüsselbar"
            let api = apiWith connect (DeliveryMemory ()) (fun _ -> async.Return Delivered) (Some url) (at 9 0) (Some lenaUserId)
            let answers =
                [ api.getNotificationSettings None; api.subscribeDevice lenasPhone.Device onlyQuestions; api.getNotificationSettings phoneEndpoint ]
                |> List.map (run >> okOf)
            let tested = api.sendTestMessage phone.Endpoint |> run |> okOf
            for answer in tested :: answers do
                let text = JsonConvert.SerializeObject (answer, FableJsonConverter ())
                Expect.stringContains text keys.PublicKey "der öffentliche geht mit"
                for secret in keys.PrivateKey :: secretsOf lenasPhone do
                    Expect.isFalse (text.Contains secret) "kein privater Schlüssel, kein Abo"

        testCase "brauchen zwei Anfragen zugleich das erste Schlüsselpaar, bekommen beide dasselbe" <| fun () ->
            let file = IO.Path.Combine (IO.Path.GetTempPath (), $"bb-schluessel-{Guid.NewGuid():N}.db")
            let connect () = new SqliteConnection ($"Data Source={file};Pooling=False")
            try
                (use conn = connect () in conn.Open (); createSchemaOn conn)
                let loaded = [ for _ in 1 .. 8 -> loadKeysFrom withKey connect ignore ] |> Async.Parallel |> run |> Array.map okOf
                Expect.equal (loaded |> Array.distinct |> Array.length) 1 "ein Paar"
            finally
                IO.File.Delete file

        // Der Ersatz aus dem Rechnernamen gälte nach einem Deploy nicht mehr, alle Geräte verlören ihre Nachrichten.
        testCase "ohne BUDGETBUDDY_ENCRYPTION_KEY entsteht kein Schlüsselpaar, das Log nennt die Variable" <| fun () ->
            let anchor, connect = bareDb ()
            use _ = anchor
            let log = ResizeArray<string> ()
            Expect.equal (loadKeysFrom (fun _ -> null) connect log.Add |> run) (Error keysNotSavedText) "Satz"
            Expect.stringContains (Seq.exactlyOne log) "BUDGETBUDDY_ENCRYPTION_KEY fehlt" "Log"
            use conn = connect ()
            Expect.equal (conn.ExecuteScalar<int> "SELECT COUNT(*) FROM push_keys") 0 "nichts gespeichert"

        testCase "scheitert die Datenbank, sagt es jeder Aufruf, und eine Ablehnung bleibt gemerkt" <| fun () ->
            let anchor, connect = ownDb ()
            use _ = anchor
            let memory = DeliveryMemory ()
            let mutable onSend = ignore
            let send _ = async { onSend (); return Gone }
            let api = apiWith connect memory send (Some url) (at 9 0) (Some lenaUserId)
            let drop () = (use conn = connect () in conn.Execute "DROP TABLE push_subscriptions" |> ignore)
            api.subscribeDevice lenasPhone.Device onlyQuestions |> run |> okOf |> ignore
            memory.Refused (phone.Endpoint, 403)
            onSend <- drop
            Expect.equal (api.sendTestMessage phone.Endpoint |> run) (Error (TestNotSent settingsNotSavedText)) "Abo weg, Löschen scheitert"
            Expect.equal (api.sendTestMessage phone.Endpoint |> run) (Error (TestNotSent settingsUnreadableText)) "Testnachricht"
            Expect.equal (api.getNotificationSettings phoneEndpoint |> run) (Error settingsUnreadableText) "lesen"
            Expect.equal (api.subscribeDevice lenasPhone.Device onlyQuestions |> run) (Error settingsNotSavedText) "einschalten"
            Expect.equal (api.unsubscribeDevice phone.Endpoint |> run) (Error settingsNotSavedText) "ausschalten"
            Expect.equal (memory.RefusedStatus phone.Endpoint) (Some 403) "Ablehnung"

        testCase "lässt sich der private Schlüssel nicht entschlüsseln, entstehen keine neuen und das Log nennt es" <| fun () ->
            let anchor, connect = ownDb ()
            use _ = anchor
            let log = ResizeArray<string> ()
            let api = apiLogging log.Add connect (DeliveryMemory ()) neverSend (Some url) (at 9 0) (Some lenaUserId)
            let publicKey = (api.subscribeDevice lenasPhone.Device onlyQuestions |> run |> okOf).PublicKey
            use conn = connect ()
            // Ein Wert, der sich nicht entschlüsseln lässt, und einer, der Unsinn ergibt (falscher Schlüssel mit passender Auffüllung).
            for broken in [ "kaputt"; Persistence.Encryption.encrypt "Unsinn" |> okOf ] do
                conn.Execute ("UPDATE push_keys SET private_key = @broken", {| broken = broken |}) |> ignore
                log.Clear ()
                Expect.equal (api.getNotificationSettings phoneEndpoint |> run) (Error keysUnreadableText) "Einstellungen"
                Expect.equal (conn.Query<string> "SELECT public_key || private_key FROM push_keys" |> List.ofSeq) [ publicKey.Value + broken ] "unverändert"
                Expect.equal log.Count 1 "eine Zeile"
                Expect.stringContains log[0] "nicht entschlüsselbar" "Grund"
                Expect.isFalse (log[0].Contains broken) "ohne den Wert"

        testCase "ausschalten gilt für das Gerät, auch wenn das Abo noch einem anderen Nutzer gehört" <| fun () ->
            let anchor, connect = ownDb ()
            use _ = anchor
            let api user = apiWith connect (DeliveryMemory ()) neverSend (Some url) (at 9 0) (Some user)
            (api romanUserId).subscribeDevice lenasPhone.Device onlyQuestions |> run |> okOf |> ignore
            (api lenaUserId).unsubscribeDevice phone.Endpoint |> run |> okOf |> ignore
            Expect.isEmpty (loadPendingWith connect () |> run).Recipients "kein Empfänger"

        testCase "ohne Adresse von BB ist alles aus, auch ein gespeichertes Abo" <| fun () ->
            let anchor, connect = ownDb ()
            use _ = anchor
            (apiWith connect (DeliveryMemory ()) neverSend (Some url) (at 9 0) (Some lenaUserId)).subscribeDevice lenasPhone.Device onlyQuestions |> run |> ignore
            let api = apiWith connect (DeliveryMemory ()) neverSend None (at 9 0) (Some lenaUserId)
            Expect.equal (api.getNotificationSettings phoneEndpoint |> run) (Ok { PublicKey = None; Notices = DeviceNotices.none; BankLossOffered = false; Problem = None }) "Stand"
            Expect.equal (api.subscribeDevice lenasPhone.Device onlyQuestions |> run) (Error notConfiguredText) "einschalten"
            Expect.equal (api.unsubscribeDevice phone.Endpoint |> run) (Error notConfiguredText) "ausschalten"
            Expect.equal (api.sendTestMessage phone.Endpoint |> run) (Error (TestNotSent notConfiguredText)) "Testnachricht"

        testCase "die Testnachricht geht an dieses Gerät, hebt eine Ablehnung auf und nennt ihren Ausgang" <| fun () ->
            let anchor, connect = ownDb ()
            use _ = anchor
            let memory = DeliveryMemory ()
            let log = ResizeArray<string> ()
            let api send = apiLogging log.Add connect memory send (Some url) (at 9 0) (Some lenaUserId)
            let problem () = ((api neverSend).getNotificationSettings phoneEndpoint |> run |> okOf).Problem
            Expect.equal ((api neverSend).sendTestMessage phone.Endpoint |> run) (Error DeviceLost) "ohne Abo"
            for browser in [ lenasPhone; lenasPc ] do (api neverSend).subscribeDevice browser.Device onlyQuestions |> run |> okOf |> ignore
            let asRoman = apiWith connect memory neverSend (Some url) (at 9 0) (Some romanUserId)
            Expect.equal (asRoman.sendTestMessage phone.Endpoint |> run) (Error DeviceLost) "nicht an das Gerät eines anderen"
            memory.Refused (phone.Endpoint, 403)
            Expect.equal (problem ()) (Some (refusedText 403)) "steht in den Einstellungen"
            for answer, expected in
                [ Rejected 403, TestNotSent "Der Push-Dienst des Browsers hat die Testnachricht abgelehnt (Status 403)."
                  NotAccepted 500, TestNotSent "Der Push-Dienst des Browsers nimmt gerade nichts an (Status 500). Bitte später noch einmal."
                  NoKeys, TestNotSent keysUnreadableText
                  NoAnswer "TaskCanceledException", TestAnswerMissing ] do
                Expect.equal ((api (fun _ -> async.Return answer)).sendTestMessage phone.Endpoint |> run) (Error expected) $"{answer}"
            Expect.equal (List.ofSeq log) [ "Keine Antwort vom Push-Dienst auf die Testnachricht: TaskCanceledException" ] "Log ohne Abo"
            Expect.isSome (problem ()) "die Ablehnung bleibt stehen"
            let sent = ResizeArray<PushNotice> ()
            let answered = (api (fun m -> sent.Add m; async.Return Delivered)).sendTestMessage phone.Endpoint |> run |> okOf
            Expect.equal (List.ofSeq sent) [ { Subscription = phone; Sentence = testSentence; Target = questionsTarget; Tag = questionsTag; Sender = url } ] "eine Nachricht, nur an dieses Gerät"
            Expect.equal (answered.Notices.Questions, answered.Problem, problem ()) (true, None, None) "aufgehoben"

        testCase "kennt der Push-Dienst das Abo bei der Testnachricht nicht mehr, löscht BB es und das Gerät erfährt es" <| fun () ->
            let anchor, connect = ownDb ()
            use _ = anchor
            let api = apiWith connect (DeliveryMemory ()) (fun _ -> async.Return Gone) (Some url) (at 9 0) (Some lenaUserId)
            api.subscribeDevice lenasPhone.Device onlyQuestions |> run |> okOf |> ignore
            Expect.equal (api.sendTestMessage phone.Endpoint |> run) (Error DeviceLost) "verloren"
            Expect.isFalse (api.getNotificationSettings phoneEndpoint |> run |> okOf).Notices.Questions "gelöscht"

        testCase "erneutes Einschalten hebt eine Ablehnung auf" <| fun () ->
            let anchor, connect = ownDb ()
            use _ = anchor
            let memory = DeliveryMemory ()
            let api = apiWith connect memory neverSend (Some url) (at 9 0) (Some lenaUserId)
            api.subscribeDevice lenasPhone.Device onlyQuestions |> run |> ignore
            memory.Refused (phone.Endpoint, 403)
            Expect.isNone (api.subscribeDevice lenasPhone.Device onlyQuestions |> run |> okOf).Problem "neu eingeschaltet"
    ]

// ============================================
// Von der Buchung bis zum Rumpf, auf der geteilten DB
// ============================================

/// Ein Takt mit den echten Lese- und Schreibwegen der Datenbank, der Uhr `now` und `client` statt des Push-Dienstes.
let private tickOn (client: HttpClient) (memory: DeliveryMemory) (now: DateTime) : unit =
    let connect = global.Persistence.getConnection
    reportQuestionsWith (Some url) memory {
        UtcNow = fun () -> now
        LoadPending = loadPendingWith connect
        StillCurrent = isCurrentWith connect
        MarkNotified = markNotifiedWith connect
        LoadPendingLoss = fun () -> async.Return None
        LossStillCurrent = fun _ _ -> failwith "kein Verlust"
        MarkLossNotified = fun _ _ -> failwith "kein Verlust"
        RemoveDevice = removeDeviceWith connect
        Send = sendWith client keys
        Log = ignore }
    |> run

/// Ein eigener Nutzer mit einem Gerät, eingeschaltet seit `since`; danach ist er wieder weg.
let private withListener (since: DateTime) (body: User -> Browser -> unit) : unit =
    RemotingPipelineTests.withTestHost ignore
    let connect = global.Persistence.getConnection
    let user : User = { Id = UserId (Guid.NewGuid ()); Name = $"Test {Guid.NewGuid():N}".Substring (0, 20) }
    let browser = Browser $"https://fcm.googleapis.com/fcm/send/{Guid.NewGuid():N}"
    use conn = connect ()
    conn.Execute ("INSERT INTO users (user_id, name, position) VALUES (@id, @name, 99)", {| id = userIdText user.Id; name = user.Name |}) |> ignore
    try
        createKeys global.Persistence.getConnection |> ignore
        (apiWith connect (DeliveryMemory ()) neverSend (Some url) since (Some user.Id)).subscribeDevice browser.Device onlyQuestions |> run |> okOf |> ignore
        body user browser
    finally
        conn.Execute (
            "DELETE FROM push_subscriptions WHERE user_id = @id; DELETE FROM users WHERE user_id = @id",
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
            withListener (at 9 0) (fun user browser ->
                // Payee „Markt“, Memo „Einkauf“, 50 €, Kategorie `DecisionCommandTests.food`.
                let entry = DecisionCommandTests.cash ()
                let shown = Ledger.Persistence.loadEntry entry |> run |> Option.get
                let question = (ask (romanAt (at 10 0)) user entry).Question.Value
                use service = answering 201
                use client = httpClientOn service
                tickOn client (DeliveryMemory ()) (at 10 4)
                Expect.isEmpty service.Requests "noch nicht fällig"
                tickOn client (DeliveryMemory ()) (at 10 5)
                let body = browser.Decrypt (Seq.exactlyOne service.Requests).Body
                Expect.equal
                    (fieldsOf body)
                    [ "sentence", "Roman hat dir eine Frage gestellt"; "tag", "bb-fragen"; "target", "#/fragen" ]
                    "Satz, Ziel und Kennung"
                let (UserId userId), (EntryId entryId) = user.Id, entry
                for secret in
                    [ shown.Payee.Value; shown.Memo.Value; shown.Category.Value.CategoryName; string shown.Category.Value.CategoryId; "50"
                      user.Name; string entryId; string question.QuestionId; string userId ] do
                    Expect.isFalse (body.Contains secret) $"„{secret}“ steht nicht in der Nachricht"
                tickOn client (DeliveryMemory ()) (at 11 0)
                Expect.equal service.Requests.Count 1 "nach einem Neustart keine zweite")

        testCase "gelöschte Buchungen, Fragen von vorher und übernommene Lena-Flags melden sich nicht" <| fun () ->
            withListener (at 9 0) (fun user _ ->
                let deletedLater, before = DecisionCommandTests.cash (), DecisionCommandTests.cash ()
                ask (romanAt (at 10 0)) user deletedLater |> ignore
                Ledger.CommandHandlers.deleteEntry (romanAt (at 10 1)) deletedLater |> run |> okOf |> ignore
                ask (romanAt (at 8 0)) user before |> ignore
                use service = answering 201
                use client = httpClientOn service
                tickOn client (DeliveryMemory ()) (at 12 0)
                Expect.isEmpty service.Requests "keine Nachricht")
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
                use service = answering 201
                use client = httpClientOn service
                tickOn client (DeliveryMemory ()) (at 10 5)
                let known = Map.add user.Id user.Name knownUsers
                let resolved =
                    Ledger.CommandHandlers.resolveQuestion { At = at 10 6; User = user.Id } known entry question.QuestionId |> run |> okOf
                Ledger.CommandHandlers.undoQuestion { At = at 10 7; User = user.Id } known resolved.Undo.Value |> run |> okOf |> ignore
                tickOn client (DeliveryMemory ()) (at 12 0)
                Expect.equal service.Requests.Count 1 "eine Nachricht")

        // Bug ledger-w2gaw: der Abruf ersetzte die Gegenbuchung, und eine noch nicht gemeldete Frage daran entfiel.
        testCase "übernimmt ein Import die Frage der Gegenbuchung, kommt genau eine Nachricht, vorher oder nachher" <| fun () ->
            for reportedBefore in [ true; false ] do
                withListener (at 9 0) (fun user _ ->
                    let own, target = newLedgerAccountId (), newLedgerAccountId ()
                    let ownYnab, targetYnab = YnabAccountId (Guid.NewGuid ()), YnabAccountId (Guid.NewGuid ())
                    CounterpartTakeoverFixture.saveAccount own ownYnab "ING"
                    CounterpartTakeoverFixture.saveAccount target targetYnab "Comdirect"
                    let pair = CounterpartTakeoverFixture.seedPair own ownYnab "ING" target targetYnab "Comdirect" (at 0 0) -100m
                    ask (romanAt (at 10 0)) user pair.Counterpart |> ignore
                    use service = answering 201
                    use client = httpClientOn service
                    if reportedBefore then tickOn client (DeliveryMemory ()) (at 10 5)
                    Expect.equal service.Requests.Count (if reportedBefore then 1 else 0) "vor dem Abruf"
                    CounterpartTakeoverFixture.replaceByImport (at 10 6) pair |> ignore
                    tickOn client (DeliveryMemory ()) (at 12 0)
                    Expect.equal service.Requests.Count 1 $"eine Nachricht (vor dem Abruf gemeldet: {reportedBefore})")

        testCase "404 löscht das Abo in der Datenbank" <| fun () ->
            withListener (at 9 0) (fun user browser ->
                ask (romanAt (at 10 0)) user (DecisionCommandTests.cash ()) |> ignore
                use service = answering 404
                use client = httpClientOn service
                for minute in [ 5; 30 ] do tickOn client (DeliveryMemory ()) (at 10 minute)
                Expect.equal service.Requests.Count 1 "ein Versuch"
                let settings = (apiWith global.Persistence.getConnection (DeliveryMemory ()) neverSend (Some url) (at 11 0) (Some user.Id)).getNotificationSettings (Some browser.Device.Endpoint)
                Expect.isFalse (settings |> run |> okOf).Notices.Questions "die Karte erfährt es beim nächsten Lesen")

        // Über `Api.webApp`: Der Header wählt den Nutzer. „Testnachricht“ ruft dieser Fall nie auf, sie ginge mit gesetzter
        // Adresse an einen Push-Dienst.
        testCase "über den Server gehört ein Abo dem Nutzer aus dem Header" <| fun () ->
            let variable = Server.ServerConfig.publicUrlVariable
            let call client user endpoint (arguments: obj list) =
                let args = JsonConvert.SerializeObject (arguments, FableJsonConverter ())
                RemotingPipelineTests.sendAs user client (HttpMethod.Post, $"/api/NotificationsApi/{endpoint}", Some args) |> snd
            let settingsOf (answer: string) =
                JsonConvert.DeserializeObject<Result<NotificationSettings, string>> (answer, FableJsonConverter ())
            Environment.SetEnvironmentVariable (variable, url)
            try
                createKeys global.Persistence.getConnection |> ignore
                RemotingPipelineTests.withTestHost (fun client ->
                    let roman, lena = Some (userIdText romanUserId), Some (userIdText lenaUserId)
                    let read user = call client user "getNotificationSettings" [ phoneEndpoint ] |> settingsOf
                    Expect.isTrue (call client lena "subscribeDevice" [ lenasPhone.Device; onlyQuestions ] |> settingsOf |> okOf).Notices.Questions "Lena schaltet ein"
                    Expect.equal ((read lena |> okOf).Notices.Questions, (read roman |> okOf).Notices.Questions) (true, false) "nur für Lena"
                    for user in [ None; Some "kein-nutzer"; Some (string (Guid.NewGuid ())) ] do
                        Expect.equal (read user) (Error Server.Api.noUserText) $"{user}"
                    let privateKey = (loadKeysWith global.Persistence.getConnection ignore |> run |> okOf).PrivateKey
                    for endpoint in [ "SettingsApi/getSettings"; "UsersApi/getUsers" ] do
                        let answer = RemotingPipelineTests.sendAs lena client (HttpMethod.Post, $"/api/{endpoint}", Some "[]") |> snd
                        for secret in privateKey :: secretsOf lenasPhone do
                            Expect.isFalse (answer.Contains secret) $"{endpoint} nennt weder Schlüssel noch Abo")
            finally
                Environment.SetEnvironmentVariable (variable, null)
                use conn = global.Persistence.getConnection ()
                conn.Execute "DELETE FROM push_subscriptions; DELETE FROM push_keys" |> ignore
    ]
