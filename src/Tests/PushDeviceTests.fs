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
        let settings = { answer (endpoint |> Option.exists (fun e -> this.Rows.TryFind e = Some this.Header)) with PublicKey = this.PublicKey }
        let meanwhile = this.Meanwhile
        this.Meanwhile <- ignore
        meanwhile ()
        Ok settings
    member this.Api : NotificationsApi =
        { getNotificationSettings = fun endpoint -> async { return if this.RefusesReading then Error "Grund" else this.Answer endpoint }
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
