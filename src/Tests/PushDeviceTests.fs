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
let private answer (subscribed: bool) : NotificationSettings = { PublicKey = Some serverKey; Subscribed = subscribed; Problem = None }

/// Ein Browser und ein Server im Speicher. `Rows` sind die Abos beim Server mit ihrem Nutzer, `Header` der Nutzer der Anfragen.
type private World() =
    member val Header = lena with get, set
    member val Permission = Granted with get, set
    /// Was der Nutzer auf die Frage des Browsers antwortet.
    member val Reply = Granted with get, set
    member val InBrowser : DeviceSubscription option = None with get, set
    member val Remembered : Remembered option = None with get, set
    member val Rows : Map<string, UserId> = Map.empty with get, set
    member val SubscribeFails = false with get, set
    member val UnsubscribeFails = false with get, set
    /// Die Antwort geht verloren, der Server hat es ausgeführt.
    member val AnswersLost = false with get, set
    member val Refuses = false with get, set
    member val Calls = ResizeArray<string> ()
    member this.Browser : BrowserPorts =
        { Read = fun () -> async.Return (Push (this.Permission, this.InBrowser))
          AskPermission = fun () -> async { this.Permission <- this.Reply; return this.Reply }
          Subscribe =
            fun key -> async {
                this.Calls.Add $"abonnieren mit {key}"
                if this.SubscribeFails then return None
                else
                    this.InBrowser <- Some (device $"abo-{this.Calls.Count}")
                    return this.InBrowser }
          Unsubscribe =
            fun () -> async {
                this.Calls.Add "abbestellen"
                if this.UnsubscribeFails then return false
                else
                    this.InBrowser <- None
                    return true }
          Remembered = fun () -> this.Remembered
          Remember = fun remembered -> this.Remembered <- remembered }
    member private this.Answer (endpoint: string option) =
        if this.AnswersLost then failwith "Antwort verloren"
        Ok (answer (endpoint |> Option.exists (fun e -> this.Rows.TryFind e = Some this.Header)))
    member this.Api : NotificationsApi =
        { getNotificationSettings = fun endpoint -> async { return this.Answer endpoint }
          subscribeDevice =
            fun device -> async {
                this.Calls.Add "Server: speichern"
                if this.Refuses then return Error "Grund"
                else
                    this.Rows <- this.Rows.Add (device.Endpoint, this.Header)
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
    member this.Enable () = enableWith this.Browser this.Api (Some this.Header) serverKey |> run
    member this.Disable () = disableWith this.Browser this.Api |> run

/// Ein eingeschaltetes Gerät von Lena.
let private switchedOn () =
    let world = World ()
    world.Enable () |> ignore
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
            Expect.equal world.Remembered (Some { Endpoint = "abo-1"; User = lena }) "gemerkt"
            Expect.equal world.State On "auch beim nächsten Lesen"

        testCase "ohne Erlaubnis entsteht kein Abo: weggeklickt mit einem Satz, abgelehnt als blockiert" <| fun () ->
            let dismissed = World (Permission = NotDecided, Reply = NotDecided)
            Expect.equal (dismissed.Enable ()) (Error (NotDone permissionNeededText)) "weggeklickt"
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
            Expect.equal world.Remembered (Some { Endpoint = "abo-1"; User = lena }) "gemerkt"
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
            Expect.equal (Expect.wantOk (world.Enable ()) "wieder an").State On "neu eingeschaltet"

        testCase "hat der Browser das Abo ersetzt oder verworfen, zieht das nächste Lesen es nach" <| fun () ->
            let replaced = switchedOn ()
            replaced.InBrowser <- Some (device "gedreht")
            Expect.equal (replaced.State, replaced.Rows.TryFind "gedreht") (On, Some lena) "ersetzt"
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
            Expect.equal (world.Rows.TryFind "abo-1", world.Remembered) (Some roman, Some { Endpoint = "abo-1"; User = roman }) "Roman"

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
            let known = { Endpoint = "https://fcm.googleapis.com/fcm/send/x:y"; User = lena }
            Expect.equal (parseRemembered (Some (encodeRemembered known))) (Some known) "hin und zurück"
            for text in [ None; Some ""; Some "kaputt"; Some "kein-nutzer https://x"; Some $"{Guid.NewGuid ()} " ] do
                Expect.isNone (parseRemembered text) $"{text}"
    ]
