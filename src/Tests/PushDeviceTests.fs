module Tests.PushDeviceTests

// ledger-fkbqw: wie aus Browser und Server der Stand dieses Geräts wird (`src/Client/PushDevice.fs`), und die Wege Einschalten,
// Ausschalten und Nachziehen über einen Ersatz-Browser und einen Ersatz-Server. Das echte Web-Push im Browser hängt an
// einem Push-Dienst, den kein Test aufruft.

open System
open Expecto
open Shared.Domain
open Shared.Api
open PushDevice

let private run work = Async.RunSynchronously work
let private roman, lena = Server.Users.romanUserId, Server.Users.lenaUserId
let private device (endpoint: string) : DeviceSubscription = { Endpoint = endpoint; P256dh = "p"; Auth = "a" }
let private serverKey = "schluessel-erfunden"
let private onlyQuestions : DeviceNotices = { Questions = true; BankLoss = false }
let private onlyBank : DeviceNotices = { Questions = false; BankLoss = true }
let private both : DeviceNotices = { Questions = true; BankLoss = true }
let private answer (subscribed: bool) : NotificationSettings =
    { PublicKey = Some serverKey; Notices = (if subscribed then onlyQuestions else DeviceNotices.none); BankLossOffered = false; Problem = None }

/// Ein Browser und ein Server im Speicher. `Rows` sind die Abos beim Server mit ihrem Nutzer und ihren Nachrichten, `Header` der
/// Nutzer der Anfragen.
type private World() =
    member val Header = lena with get, set
    member val Permission = Granted with get, set
    /// Was der Nutzer auf die Frage des Browsers antwortet.
    member val Reply = Granted with get, set
    member val InBrowser : DeviceSubscription option = None with get, set
    member val Remembered : Remembered option = None with get, set
    member val Rows : Map<string, UserId * DeviceNotices> = Map.empty with get, set
    member val SubscribeFails = false with get, set
    member val UnsubscribeFails = false with get, set
    /// Die Antwort geht verloren, der Server hat es ausgeführt.
    member val AnswersLost = false with get, set
    member val Refuses = false with get, set
    /// Lehnt auch das Lesen ab.
    member val RefusesReading = false with get, set
    member val PublicKey = Some serverKey with get, set
    /// Was einmal geschieht, während die Antwort des Servers unterwegs ist.
    member val Meanwhile : unit -> unit = ignore with get, set
    member val Turns = Turns () with get
    member val Created = 0 with get, set
    member val Calls = ResizeArray<string> ()
    member this.Browser : BrowserPorts =
        { Read = fun () -> async.Return (Push (this.Permission, this.InBrowser))
          AskPermission = fun () -> async { this.Permission <- this.Reply; return this.Reply }
          Subscribe =
            fun key -> async {
                this.Calls.Add $"abonnieren mit {key}"
                if this.SubscribeFails then return None
                // Wie der Push-Manager: ein vorhandenes Abo kommt unverändert zurück.
                elif this.InBrowser.IsSome then return this.InBrowser
                else
                    this.Created <- this.Created + 1
                    this.InBrowser <- Some (device $"abo-{this.Created}")
                    return this.InBrowser }
          Unsubscribe =
            fun () -> async {
                if this.InBrowser.IsSome then this.Calls.Add "abbestellen"
                if this.UnsubscribeFails then return false
                else
                    this.InBrowser <- None
                    return true }
          Remembered = fun () -> this.Remembered
          Remember = fun remembered -> this.Remembered <- remembered
          Turns = this.Turns }
    member private this.Answer (endpoint: string option) =
        if this.AnswersLost then failwith "Antwort verloren"
        let notices =
            match endpoint |> Option.bind this.Rows.TryFind with
            | Some (user, notices) when user = this.Header -> notices
            | _ -> DeviceNotices.none
        let settings = { PublicKey = this.PublicKey; Notices = notices; BankLossOffered = (this.Header = roman); Problem = None }
        let meanwhile = this.Meanwhile
        this.Meanwhile <- ignore
        meanwhile ()
        Ok settings
    member this.Api : NotificationsApi =
        { getNotificationSettings = fun endpoint -> async { return if this.RefusesReading then Error "Grund" else this.Answer endpoint }
          subscribeDevice =
            fun device notices -> async {
                this.Calls.Add "Server: speichern"
                if this.Refuses then return Error "Grund"
                else
                    // Wie `Notifications.subscribeWith`: die Bankmeldung nur für Roman und nicht nach einem Wechsel.
                    let changedUser = this.Rows.TryFind device.Endpoint |> Option.exists (fun (user, _) -> user <> this.Header)
                    let kept = { notices with BankLoss = notices.BankLoss && this.Header = roman && not changedUser }
                    this.Rows <- if DeviceNotices.any kept then this.Rows.Add (device.Endpoint, (this.Header, kept)) else this.Rows.Remove device.Endpoint
                    return this.Answer (Some device.Endpoint) }
          unsubscribeDevice =
            fun endpoint -> async {
                this.Calls.Add "Server: löschen"
                if this.Refuses then return Error "Grund"
                else
                    this.Rows <- this.Rows.Remove endpoint
                    return this.Answer (Some endpoint) }
          sendTestMessage = fun _ -> failwith "sendet nicht" }
    member this.Load () = loadWith this.Browser this.Api (Some this.Header) |> run
    member this.State = (Expect.wantOk (this.Load ()) "Stand").State
    member this.EnableNotice notice = enableWith this.Browser this.Api (Some this.Header) serverKey notice |> run
    member this.Enable () = this.EnableNotice Notice.Questions
    member this.DisableNotice shown notice = disableWith this.Browser this.Api (Some this.Header) shown notice |> run
    member this.Disable () = this.DisableNotice onlyQuestions Notice.Questions

/// Ein eingeschaltetes Gerät von Lena.
let private switchedOn () =
    let world = World ()
    world.Enable () |> ignore
    world.Calls.Clear ()
    world

/// Ein Gerät von Roman mit diesen Nachrichten.
let private romansWith (notices: DeviceNotices) =
    let world = World (Header = roman)
    if notices.Questions then world.EnableNotice Notice.Questions |> ignore
    if notices.BankLoss then world.EnableNotice Notice.BankLoss |> ignore
    world.Calls.Clear ()
    world

[<Tests>]
let tests =
    testList "Nachrichten auf diesem Gerät" [
        testCase "„an“ steht nur mit Erlaubnis, Abo im Browser und Bestätigung des Servers da" <| fun () ->
            let subscriptions = [ None; Some (device "abo") ]
            for permission in [ NotDecided; Granted; Denied ] do
                for subscription in subscriptions do
                    for subscribed in [ false; true ] do
                        for remembered in [ false; true ] do
                            let state = stateOf (Push (permission, subscription)) remembered (answer subscribed)
                            Expect.equal (state = On) (permission = Granted && subscription.IsSome && subscribed) $"{permission}, {subscription}, {subscribed}, {remembered}"

        testCase "die übrigen Zustände: ohne Web-Push, ohne Einrichtung, blockiert, verloren, aus" <| fun () ->
            let granted = Push (Granted, Some (device "abo"))
            for browser, remembered, server, expected in
                [ NoPush, true, answer true, Unsupported
                  granted, true, { answer true with PublicKey = None }, NotConfigured
                  Push (Denied, None), true, answer false, Blocked
                  granted, true, answer false, Lost
                  Push (NotDecided, None), true, answer false, Lost
                  granted, false, answer false, Off
                  Push (NotDecided, None), false, answer false, Off ] do
                Expect.equal (stateOf browser remembered server) expected $"{browser}, gemerkt {remembered}"

        testCase "einschalten fragt die Erlaubnis, legt das Abo mit BBs Schlüssel an, speichert es und merkt es sich" <| fun () ->
            let world = World (Permission = NotDecided)
            Expect.equal world.State Off "zuerst aus"
            let on = Expect.wantOk (world.Enable ()) "an"
            Expect.equal (on.State, on.Endpoint) (On, Some "abo-1") "Stand"
            Expect.equal (List.ofSeq world.Calls) [ $"abonnieren mit {serverKey}"; "Server: speichern" ] "Reihenfolge"
            Expect.equal world.Remembered (Some { Endpoint = "abo-1"; User = lena; Notices = onlyQuestions }) "gemerkt"
            Expect.equal world.State On "auch beim nächsten Lesen"

        testCase "ohne Erlaubnis entsteht kein Abo: weggeklickt mit einem Satz, abgelehnt als blockiert" <| fun () ->
            let dismissed = World (Permission = NotDecided, Reply = NotDecided)
            Expect.equal (dismissed.Enable ()) (Error PermissionOpen) "weggeklickt"
            let denied = World (Permission = NotDecided, Reply = Denied)
            Expect.equal (Expect.wantOk (denied.Enable ()) "Stand").State Blocked "abgelehnt"
            Expect.isEmpty (Seq.append dismissed.Calls denied.Calls) "kein Abo"

        testCase "scheitert der Browser oder lehnt der Server ab, bleibt das Gerät aus" <| fun () ->
            let noSubscription = World (SubscribeFails = true)
            Expect.equal (noSubscription.Enable ()) (Error (NotDone subscribeFailedText)) "Browser"
            let refused = World (Refuses = true)
            Expect.equal (refused.Enable ()) (Error (NotDone "Grund")) "Server"
            Expect.equal (refused.InBrowser, refused.Remembered, refused.State) (None, None, Off) "das neue Abo ist wieder weg"

        testCase "geht die Antwort beim Einschalten verloren, entscheidet das nächste Lesen, und „an“ merkt sich das Gerät" <| fun () ->
            let world = World (AnswersLost = true)
            Expect.throws (fun () -> world.Enable () |> ignore) "keine Antwort"
            Expect.throws (fun () -> world.Load () |> ignore) "auch beim Lesen kein Stand"
            world.AnswersLost <- false
            Expect.equal world.State On "der Server hatte es gespeichert"
            Expect.equal world.Remembered (Some { Endpoint = "abo-1"; User = lena; Notices = onlyQuestions }) "gemerkt"
            world.Rows <- Map.empty
            Expect.equal world.State Lost "und später verloren"

        testCase "ausschalten löscht das Abo auf beiden Seiten" <| fun () ->
            let world = switchedOn ()
            Expect.equal (Expect.wantOk (world.Disable ()) "aus").State Off "Stand"
            Expect.equal (world.InBrowser, world.Rows, world.Remembered) (None, Map.empty, None) "beide Seiten"
            Expect.equal (List.ofSeq world.Calls) [ "abbestellen"; "Server: löschen" ] "zuerst der Browser"
            Expect.equal world.State Off "bleibt aus, der Start schaltet nicht wieder ein"

        testCase "bestätigt der Server das Ausschalten nicht, ist das Gerät trotzdem aus" <| fun () ->
            for prepare in [ (fun (world: World) -> world.Refuses <- true); (fun world -> world.AnswersLost <- true) ] do
                let world = switchedOn ()
                prepare world
                Expect.equal (world.Disable ()) (Error OffWithoutServer) "Ausgang"
                Expect.equal (world.InBrowser, world.Remembered) (None, None) "im Browser weg"

        // Bug (Review zu ledger-fkbqw): hatte der Browser das Abo schon verworfen und der Server lehnte ab, blieb „an“ stehen.
        testCase "ausschalten geht auch, wenn der Browser das Abo schon verworfen hat" <| fun () ->
            for refuses, expected in [ false, Ok Off; true, Error OffWithoutServer ] do
                let world = switchedOn ()
                world.InBrowser <- None
                world.RefusesReading <- refuses
                Expect.equal (world.Disable () |> Result.map (fun d -> d.State)) expected $"Server lehnt ab: {refuses}"
                Expect.isNone world.Remembered "nicht mehr gemerkt"

        testCase "scheitert das Neuanlegen eines verworfenen Abos, bleibt das Gerät gemerkt und der nächste Start versucht es wieder" <| fun () ->
            for name, prepare, repair, expected in
                [ "Browser", (fun (w: World) -> w.SubscribeFails <- true), (fun (w: World) -> w.SubscribeFails <- false), Lost
                  "Server lehnt ab", (fun w -> w.Refuses <- true), (fun w -> w.Refuses <- false), Lost
                  "Server ohne Adresse", (fun w -> w.PublicKey <- None), (fun w -> w.PublicKey <- Some serverKey), NotConfigured ] do
                let world = switchedOn ()
                world.InBrowser <- None
                prepare world
                Expect.equal world.State expected name
                Expect.isSome world.Remembered $"{name}: gemerkt"
                repair world
                Expect.equal world.State On $"{name}: nachgezogen"

        testCase "behält der Browser das Abo, bleibt das Gerät an und der Server unberührt" <| fun () ->
            let world = switchedOn ()
            world.UnsubscribeFails <- true
            Expect.equal (world.Disable ()) (Error (NotDone unsubscribeFailedText)) "Satz"
            Expect.equal (List.ofSeq world.Calls, world.State) ([ "abbestellen" ], On) "noch an"

        testCase "hat BB das Abo gelöscht (404 oder 410), steht „Abo verloren“ da, bis der Nutzer neu einschaltet" <| fun () ->
            let world = switchedOn ()
            world.Rows <- Map.empty
            Expect.equal (world.State, world.State) (Lost, Lost) "der Start meldet das tote Abo nicht neu an"
            Expect.isEmpty world.Calls "nichts nachgezogen"
            let on = Expect.wantOk (world.Enable ()) "wieder an"
            Expect.equal (on.State, on.Endpoint = Some "abo-1") (On, false) "mit einem neuen Abo, das alte ist beim Push-Dienst tot"
            Expect.equal (List.ofSeq world.Calls) [ "abbestellen"; $"abonnieren mit {serverKey}"; "Server: speichern" ] "zuerst das alte weg"

        // Bug (Review zu ledger-fkbqw): die Antwort auf ein älteres Lesen oder Nachziehen merkte sich das Gerät wieder, und der
        // nächste Start schaltete es gegen den Willen des Nutzers ein.
        testCase "wer ausschaltet, während eine Antwort unterwegs ist, bleibt ausgeschaltet" <| fun () ->
            let turned (world: World) = world.InBrowser <- Some (device "gedreht")
            for name, prepare in [ "Lesen", ignore; "Nachziehen", turned ] do
                let world = switchedOn ()
                prepare world
                world.Meanwhile <- fun () -> world.Disable () |> ignore
                handOverWith world.Browser world.Api lena |> run
                world.Load () |> ignore
                Expect.equal (world.InBrowser, world.Remembered) (None, None) $"{name}: nichts gemerkt"
                Expect.equal world.State Off $"{name}: bleibt aus"

        // Bug (Review zu ledger-fkbqw): Start und Einstellungen legten nebeneinander je ein Abo an, das zweite machte das erste
        // ungültig.
        testCase "ziehen Start und Einstellungen zugleich nach, entsteht ein Abo, und die Karte zeigt „an“" <| fun () ->
            let world = switchedOn ()
            world.InBrowser <- None
            let card = Threading.Tasks.TaskCompletionSource<Result<Device, string>> ()
            world.Meanwhile <- fun () ->
                Async.StartImmediate (async {
                    let! loaded = loadWith world.Browser world.Api (Some lena)
                    card.SetResult loaded })
            handOverWith world.Browser world.Api lena |> run
            Expect.isTrue (card.Task.Wait (TimeSpan.FromSeconds 10.0)) "die Karte kommt dran"
            Expect.equal (card.Task.Result |> Result.map (fun d -> d.State)) (Ok On) "Karte"
            Expect.equal (List.ofSeq world.Calls) [ $"abonnieren mit {serverKey}"; "Server: speichern" ] "ein Abo"

        testCase "scheitert ein Weg mit einer Ausnahme, kommt der nächste trotzdem dran" <| fun () ->
            let turns = Turns ()
            Expect.throws (fun () -> turns.Next (async { return failwith "kaputt" }) |> run) "erster"
            Expect.equal (turns.Next (async.Return 1) |> run) 1 "zweiter"

        testCase "hat der Browser das Abo ersetzt oder verworfen, zieht das nächste Lesen es nach" <| fun () ->
            let replaced = switchedOn ()
            replaced.InBrowser <- Some (device "gedreht")
            Expect.equal (replaced.State, replaced.Rows.TryFind "gedreht") (On, Some (lena, onlyQuestions)) "ersetzt"
            Expect.equal (List.ofSeq replaced.Calls) [ "Server: speichern" ] "einmal"
            Expect.equal replaced.State On "danach gemerkt"
            Expect.equal replaced.Calls.Count 1 "kein zweites Mal"
            let dropped = switchedOn ()
            dropped.InBrowser <- None
            Expect.equal dropped.State On "verworfen, die Erlaubnis steht noch"
            Expect.equal (List.ofSeq dropped.Calls) [ $"abonnieren mit {serverKey}"; "Server: speichern" ] "neu angelegt"

        testCase "gehört das Gerät jetzt einem anderen Nutzer, geht das Abo beim Start an ihn" <| fun () ->
            let world = switchedOn ()
            world.Header <- roman
            handOverWith world.Browser world.Api roman |> run
            Expect.equal (world.Rows.TryFind "abo-1", world.Remembered) (Some (roman, onlyQuestions), Some { Endpoint = "abo-1"; User = roman; Notices = onlyQuestions }) "Roman"

        testCase "lehnt der Server das Nachziehen ab, versucht es der nächste Start wieder" <| fun () ->
            let world = switchedOn ()
            world.InBrowser <- Some (device "gedreht")
            world.Refuses <- true
            Expect.equal world.State Lost "noch nicht an"
            world.Refuses <- false
            Expect.equal world.State On "nachgezogen"

        testCase "ein Gerät, das nie eingeschaltet war, fragt und meldet beim Start nichts" <| fun () ->
            let world = World (InBrowser = Some (device "fremd"))
            handOverWith world.Browser world.Api lena |> run
            Expect.isEmpty world.Calls "nichts"

        testCase "das Gemerkte übersteht den Gerätespeicher, Unlesbares gilt als nicht gemerkt" <| fun () ->
            let known = { Endpoint = "https://fcm.googleapis.com/fcm/send/x:y"; User = lena; Notices = onlyQuestions }
            for notices in [ onlyQuestions; onlyBank; both ] do
                let known = { known with Notices = notices }
                Expect.equal (parseRemembered (Some (encodeRemembered known))) (Some known) $"hin und zurück: {notices}"
            let id = match lena with UserId id -> id
            Expect.equal (parseRemembered (Some $"{id} {known.Endpoint}")) (Some known) "von vor der Bankmeldung: nur Fragen"
            for text in [ None; Some ""; Some "kaputt"; Some "kein-nutzer https://x"; Some $"{id} "; Some $"{id}  fragen"; Some $"{id} https://x anderes" ] do
                Expect.isNone (parseRemembered text) $"{text}"

        // banking-import-r9tfx: die Bankmeldung ist ein zweiter Schalter am selben Abo.
        testCase "der zweite Schalter ändert nur seine Nachricht und lässt das Abo im Browser stehen" <| fun () ->
            for first, second in [ Notice.Questions, Notice.BankLoss; Notice.BankLoss, Notice.Questions ] do
                let world = World (Header = roman)
                let alone = Expect.wantOk (world.EnableNotice first) "erster"
                Expect.equal alone.Notices (switched first true DeviceNotices.none) $"{first}: nur er"
                world.Calls.Clear ()
                let on = Expect.wantOk (world.EnableNotice second) "zweiter"
                Expect.equal (on.State, on.Notices, on.Endpoint) (On, both, Some "abo-1") $"{second}: beide"
                Expect.equal (List.ofSeq world.Calls) [ "Server: speichern" ] "dasselbe Abo"
                Expect.equal (world.Remembered |> Option.map (fun known -> known.Notices)) (Some both) "gemerkt"
                let off = Expect.wantOk (world.DisableNotice both first) "erster aus"
                Expect.equal (off.State, off.Notices) (On, switched first false both) $"{first} aus, {second} bleibt"
                Expect.isSome world.InBrowser "das Abo bleibt"
                Expect.equal (Expect.wantOk (world.DisableNotice off.Notices second) "zweiter aus").State Off "nichts mehr an"
                Expect.equal (world.InBrowser, world.Rows, world.Remembered) (None, Map.empty, None) "das Abo ist weg"

        testCase "der Server lehnt den zweiten Schalter ab oder antwortet nicht: der erste bleibt, wie er war" <| fun () ->
            for name, prepare in [ "abgelehnt", (fun (world: World) -> world.Refuses <- true); "Lesen abgelehnt", (fun world -> world.RefusesReading <- true) ] do
                let world = romansWith both
                prepare world
                Expect.equal (world.DisableNotice both Notice.BankLoss) (Error (NotDone "Grund")) name
                Expect.equal (world.EnableNotice Notice.BankLoss) (Error (NotDone "Grund")) name
                Expect.equal (world.Rows.TryFind "abo-1", world.InBrowser.IsSome) (Some (roman, both), true) $"{name}: unverändert"
            let lost = romansWith both
            lost.AnswersLost <- true
            Expect.throws (fun () -> lost.DisableNotice both Notice.BankLoss |> ignore) "keine Antwort, die Karte liest neu"

        // Bug (Review zu banking-import-r9tfx, zwei Tabs): War beim Server nur noch die ausgeschaltete Nachricht an, blieben Abo und
        // Gemerktes stehen. Die Karte meldete ein verlorenes Abo, und der nächste Start konnte das Gerät wieder einschalten.
        testCase "zeigt die Karte einen alten Stand und schaltet der Nutzer die letzte Nachricht aus, ist das Gerät ganz aus" <| fun () ->
            for notice in [ Notice.Questions; Notice.BankLoss ] do
                let world = romansWith both
                world.Rows <- world.Rows.Add ("abo-1", (roman, switched notice true DeviceNotices.none))
                let off = Expect.wantOk (world.DisableNotice both notice) "aus"
                Expect.equal (off.State, off.Notices) (Off, DeviceNotices.none) $"{notice}: aus, nicht verloren"
                Expect.equal (world.InBrowser, world.Rows, world.Remembered) (None, Map.empty, None) $"{notice}: auf beiden Seiten weg"

        testCase "kennt der Server das Abo nicht mehr, meldet der zweite Schalter das tote nicht wieder an" <| fun () ->
            let world = romansWith onlyQuestions
            world.Rows <- Map.empty
            let on = Expect.wantOk (world.EnableNotice Notice.BankLoss) "ein"
            Expect.equal (on.Notices, on.Endpoint) (onlyBank, Some "abo-2") "mit einem neuen Abo"
            let off = romansWith both
            off.Rows <- Map.empty
            Expect.equal (Expect.wantOk (off.DisableNotice both Notice.BankLoss) "aus").State Lost "verloren"
            Expect.isEmpty off.Calls "nichts gemeldet"

        testCase "ein ersetztes oder verworfenes Abo behält seine Nachrichten" <| fun () ->
            for notices in [ onlyQuestions; onlyBank; both ] do
                for inBrowser in [ Some (device "gedreht"); None ] do
                    let world = romansWith notices
                    world.InBrowser <- inBrowser
                    Expect.equal (Expect.wantOk (world.Load ()) "Stand").Notices notices $"{notices}, {inBrowser}"

        testCase "geht das Gerät an Lena und zurück an Roman, ist die Bankmeldung aus" <| fun () ->
            for replaced in [ false; true ] do
                let world = romansWith both
                for user, abo in [ lena, "gedreht"; roman, "noch-einmal" ] do
                    if replaced then world.InBrowser <- Some (device abo)
                    world.Header <- user
                    let shown = Expect.wantOk (world.Load ()) "Stand"
                    Expect.equal (shown.Notices, shown.BankLossOffered) (onlyQuestions, (user = roman)) $"{user}, Abo ersetzt: {replaced}"

        testCase "war nur die Bankmeldung an, ist das Gerät bei Lena aus und nicht „verloren“" <| fun () ->
            let world = romansWith onlyBank
            world.Header <- lena
            Expect.equal world.State Off "aus"
            Expect.equal (world.InBrowser, world.Rows, world.Remembered) (None, Map.empty, None) "das Abo ist weg"
    ]
