module Tests.SettingsNotificationsTests

// ledger-fkbqw: die Karte „Nachrichten an <Name>“ in den Einstellungen. Schalten und Testnachricht laufen durch das echte
// `update` mit Ersatz-Ports, damit kein Fable.Remoting-Proxy angefasst wird. Wie aus Browser und Server der Stand wird, prüft
// `PushDeviceTests.fs`, den Weg im Browser `scripts/nachrichten.test.mjs`.

open System
open Expecto
open Shared.Api
open Types
open PushDevice
open Components.Settings.Notifications

module SettingsState = Components.Settings.State
module SettingsTypes = Components.Settings.Types

let private onlyQuestions : DeviceNotices = { Questions = true; BankLoss = false }
let private onlyBank : DeviceNotices = { Questions = false; BankLoss = true }
let private both : DeviceNotices = { Questions = true; BankLoss = true }
let private off = { State = Off; Notices = DeviceNotices.none; BankLossOffered = true; PublicKey = Some "schluessel-erfunden"; Endpoint = None; Problem = None }
let private on = { off with State = On; Notices = onlyQuestions; Endpoint = Some "endpoint-erfunden" }
let private shown device = { init with Device = Success device }

let private never<'T> : Async<'T> = Async.FromContinuations (fun _ -> ())

let private portsWith (calls: ResizeArray<string>) : NotificationsPorts =
    { LoadDevice = fun () -> calls.Add "lesen"; never
      Enable = fun publicKey notice -> calls.Add $"{notice} ein mit {publicKey}"; never
      Disable = fun shown notice -> calls.Add $"{notice} aus von {shown.Questions}, {shown.BankLoss}"; never
      SendTest = fun endpoint -> calls.Add $"testen {endpoint}"; never }

/// `update` und die Effekte seines Cmd. Die Aufrufe antworten nie, die Antworten schickt der Test.
let private step (calls: ResizeArray<string>) (model: Model) (msg: Msg) : Model =
    let next, cmd = updateWith (portsWith calls) msg model
    cmd |> List.iter (fun effect -> effect ignore)
    next
let private stepped model msg = step (ResizeArray ()) model msg

/// Die Nachricht, die der Aufruf zu `msg` zurückbringt. Er antwortet auf einem anderen Thread.
let private answerTo (ports: NotificationsPorts) (model: Model) (msg: Msg) : Msg =
    let arrived = Threading.Tasks.TaskCompletionSource<Msg> ()
    updateWith ports msg model |> snd |> List.iter (fun effect -> effect (arrived.TrySetResult >> ignore))
    Expect.isTrue (arrived.Task.Wait (TimeSpan.FromSeconds 10.0)) $"{msg}: Antwort"
    arrived.Task.Result
let private questionsSwitch = AtSwitch Notice.Questions
let private note place tone text = Some { Place = place; Tone = tone; Text = text }

[<Tests>]
let tests =
    testList "Einstellungen: Karte Nachrichten" [
        testCase "beim Einschalten steht „an“ erst mit der Bestätigung des Servers da, bis dahin sagt es der Satz darunter" <| fun () ->
            let calls = ResizeArray ()
            let running = step calls (shown off) (SetEnabled (Notice.Questions, true))
            Expect.equal (running.Device, switchingText Notice.Questions running) (Success off, Some "Wird eingeschaltet …") "noch aus"
            let answered = step calls running (Answered (Switching (Notice.Questions, true), Ok on))
            Expect.equal (answered.Device, answered.Running, answered.Note) (Success on, None, note questionsSwitch Done "Gespeichert") "gespeichert"
            Expect.equal (List.ofSeq calls) [ "Questions ein mit schluessel-erfunden" ] "ein Aufruf, mit BBs Schlüssel"
            let leaving = step calls (shown on) (SetEnabled (Notice.Questions, false))
            Expect.equal (switchingText Notice.Questions leaving, switchingText Notice.Questions answered) (Some "Wird ausgeschaltet …", None) "beim Ausschalten"

        testCase "blockiert der Browser beim Einschalten, steht dieser Zustand da und kein „Gespeichert“" <| fun () ->
            let answered = stepped (stepped (shown off) (SetEnabled (Notice.Questions, true))) (Answered (Switching (Notice.Questions, true), Ok { off with State = Blocked }))
            Expect.equal (answered.Device, answered.Note) (Success { off with State = Blocked }, None) "blockiert"

        testCase "eine Ablehnung steht rot an der Aktion, der Stand bleibt" <| fun () ->
            for action, place in [ Switching (Notice.Questions, true), questionsSwitch; Testing, AtTest ] do
                let answered = stepped { shown off with Running = Some action } (Answered (action, Error (NotDone "Grund")))
                Expect.equal (answered.Device, answered.Running, answered.Note) (Success off, None, note place Refused "Grund") $"{action}"

        testCase "bestätigt der Server das Ausschalten nicht, ist das Gerät trotzdem aus, mit gelbem Satz, auch nach einem älteren Lesen" <| fun () ->
            let reading = stepped (shown on) Load
            let answered = stepped (stepped reading (SetEnabled (Notice.Questions, false))) (Answered (Switching (Notice.Questions, false), Error OffWithoutServer))
            for model in [ answered; stepped answered (Loaded (reading.ReadVersion, Ok on)) ] do
                Expect.equal (model.Device, model.Note) (Success { on with State = Off; Notices = DeviceNotices.none }, note questionsSwitch Uncertain offWithoutServerText) "aus"

        testCase "die weggeklickte Frage des Browsers steht gelb da, es ist nichts kaputt" <| fun () ->
            let answered = stepped (stepped (shown off) (SetEnabled (Notice.Questions, true))) (Answered (Switching (Notice.Questions, true), Error PermissionOpen))
            Expect.equal (answered.Device, answered.Note) (Success off, note questionsSwitch Uncertain permissionNeededText) "aus"

        testCase "kennt der Server oder der Push-Dienst das Gerät bei der Testnachricht nicht mehr, steht „Abo verloren“ da" <| fun () ->
            let ports = { portsWith (ResizeArray ()) with SendTest = fun _ -> async.Return (Error DeviceLost) }
            let answer = answerTo ports (shown on) SendTest
            Expect.equal answer (Answered (Testing, Error SubscriptionLost)) "Antwort"
            let answered = stepped (stepped (shown on) SendTest) answer
            Expect.equal (answered.Device, answered.Note) (Success { on with State = Lost; Notices = DeviceNotices.none }, None) "verloren"

        testCase "gesperrt ist der Schalter ohne Browser, Server oder Erlaubnis und während des Tests, beim eigenen Umschalten nicht" <| fun () ->
            for state, running, locked in
                [ Off, None, false; On, None, false; Lost, None, false; Off, Some (Switching (Notice.Questions, true)), false; On, Some Testing, true
                  Unsupported, None, true; NotConfigured, None, true; Blocked, None, true ] do
                let device = { off with State = state }
                Expect.equal (switchLocked Notice.Questions { shown device with Running = running } device) locked $"{state}, {running}"

        // banking-import-r9tfx
        testCase "jeder Schalter schaltet und meldet für sich, der andere ist so lange gesperrt" <| fun () ->
            for notice, other in [ Notice.Questions, Notice.BankLoss; Notice.BankLoss, Notice.Questions ] do
                let calls = ResizeArray ()
                let device = { on with Notices = switched other true DeviceNotices.none }
                let running = step calls (shown device) (SetEnabled (notice, true))
                Expect.equal (List.ofSeq calls) [ $"{notice} ein mit schluessel-erfunden" ] "ein Aufruf"
                Expect.equal (switchLocked notice running device, switchLocked other running device) (false, true) $"{notice}: gesperrt"
                Expect.equal (switchingText notice running, switchingText other running) (Some "Wird eingeschaltet …", None) $"{notice}: Fortschritt"
                let answered = step calls running (Answered (Switching (notice, true), Ok { device with Notices = both }))
                Expect.equal (noteAt (AtSwitch notice) answered, noteAt (AtSwitch other) answered) (note (AtSwitch notice) Done "Gespeichert", None) $"{notice}: am Ort"
                step calls answered (SetEnabled (notice, false)) |> ignore
                Expect.equal (Seq.last calls) $"{notice} aus von True, True" "mit dem gezeigten Stand"

        testCase "bestätigt der Server die Bankmeldung nicht, steht kein „Gespeichert“ da, auch wenn die Fragen an sind" <| fun () ->
            let answered = stepped (stepped (shown on) (SetEnabled (Notice.BankLoss, true))) (Answered (Switching (Notice.BankLoss, true), Ok on))
            Expect.equal (answered.Device, answered.Note) (Success on, None) "nichts behauptet"

        // Bug (Review zu banking-import-r9tfx): „Gespeichert“ verdeckte, dass auch die andere Nachricht nicht mehr kommt.
        testCase "ist das Abo beim Ausschalten schon verloren, steht das da und kein „Gespeichert“" <| fun () ->
            let lost = { off with State = Lost }
            let running = stepped (shown { on with Notices = both }) (SetEnabled (Notice.BankLoss, false))
            Expect.isFalse (showsLost running lost) "nicht während des Umschaltens"
            let answered = stepped running (Answered (Switching (Notice.BankLoss, false), Ok lost))
            Expect.equal (answered.Note, showsLost answered lost) (None, true) "der Satz zum Zustand"

        testCase "den Schalter der Bankmeldung gibt es nur, wenn der Server sie diesem Nutzer anbietet" <| fun () ->
            Expect.equal (offered on) [ Notice.Questions; Notice.BankLoss ] "Roman"
            Expect.equal (offered { on with BankLossOffered = false }) [ Notice.Questions ] "Lena"

        testCase "der Satz über den Tipp nennt, was dieses Gerät öffnet" <| fun () ->
            for notices, fragen, uebersicht in [ onlyQuestions, true, false; onlyBank, false, true; both, true, true ] do
                let text = tapText notices
                Expect.equal (text.Contains "deine Fragen", text.Contains "die Übersicht") (fragen, uebersicht) text

        testCase "fehlt die Antwort, steht es gelb da und nie „an“; nach dem Einschalten liest BB neu, nach der Testnachricht nicht" <| fun () ->
            let calls = ResizeArray ()
            let lost = step calls (step calls (shown off) (SetEnabled (Notice.Questions, true))) (Answered (Switching (Notice.Questions, true), Error AnswerMissing))
            Expect.equal (lost.Device, lost.Running, lost.Note) (Success off, None, note questionsSwitch Rereading rereadingText) "noch nicht an"
            Expect.equal (Seq.last calls) "lesen" "liest neu"
            for confirmed in [ on; off ] do
                let reread = step calls lost (Loaded (lost.ReadVersion, Ok confirmed))
                Expect.equal (reread.Device, reread.Note) (Success confirmed, note questionsSwitch Uncertain answerMissingText) $"{confirmed.State}"
            let tested = ResizeArray ()
            let answered = step tested (step tested (shown on) SendTest) (Answered (Testing, Error AnswerMissing))
            Expect.equal (answered.Device, answered.Note) (Success on, note AtTest Uncertain testAnswerMissingText) "Testnachricht"
            Expect.equal (List.ofSeq tested) [ "testen endpoint-erfunden" ] "kein Lesen"

        testCase "die Antwort auf die Testnachricht nennt Ausgang und offenes Problem" <| fun () ->
            for answer, expected in
                [ Error TestAnswerMissing, Error AnswerMissing
                  Error (TestNotSent "Grund"), Error (NotDone "Grund")
                  Ok { PublicKey = on.PublicKey; Notices = onlyQuestions; BankLossOffered = true; Problem = None }, Ok on ] do
                let ports = { portsWith (ResizeArray ()) with SendTest = fun _ -> async.Return answer }
                Expect.equal (answerTo ports (shown { on with Problem = Some "abgelehnt" }) SendTest) (Answered (Testing, expected)) $"{answer}"
            let sent = stepped (stepped (shown on) SendTest) (Answered (Testing, Ok on))
            Expect.equal sent.Note (note AtTest Done "Testnachricht gesendet") "grün"

        testCase "solange ein Aufruf läuft, tut keine andere Aktion etwas" <| fun () ->
            for action in [ Switching (Notice.Questions, false); Switching (Notice.Questions, true); Testing ] do
                let calls = ResizeArray ()
                let running = { shown on with Running = Some action }
                for msg in [ SetEnabled (Notice.Questions, true); SetEnabled (Notice.Questions, false); SendTest; Load ] do
                    Expect.equal (step calls running msg) running $"{action}, {msg}"
                Expect.isEmpty calls $"{action}: kein Aufruf"

        testCase "ein Lesen von vor dem Schreiben überschreibt den neuen Stand nicht" <| fun () ->
            let reading = stepped (shown off) Load
            let written = stepped (stepped reading (SetEnabled (Notice.Questions, true))) (Answered (Switching (Notice.Questions, true), Ok on))
            Expect.equal (stepped written (Loaded (reading.ReadVersion, Ok off))).Device (Success on) "die alte Antwort fällt weg"

        // Bug (gefunden von der Aufzählung unten): eine Ablehnung verwarf auch das Neulesen, das nach einer verlorenen Antwort
        // noch lief. Der Schalter blieb auf dem alten Stand.
        testCase "eine Ablehnung verwirft das Neulesen nach einer verlorenen Antwort nicht" <| fun () ->
            let lost = stepped (stepped (shown off) (SetEnabled (Notice.Questions, true))) (Answered (Switching (Notice.Questions, true), Error AnswerMissing))
            let refused = stepped (stepped lost (SetEnabled (Notice.Questions, true))) (Answered (Switching (Notice.Questions, true), Error (NotDone "Grund")))
            Expect.equal (stepped refused (Loaded (lost.ReadVersion, Ok on))).Device (Success on) "der gelesene Stand"

        testCase "jede Aktion nimmt die letzte Rückmeldung weg, das Öffnen der Seite auch" <| fun () ->
            let noted = { shown on with Note = note AtTest Done "Testnachricht gesendet" }
            for msg in [ SetEnabled (Notice.Questions, false); SendTest; Load ] do
                Expect.isNone (stepped noted msg).Note $"{msg}"

        testCase "scheitert das Lesen, steht der Fehler statt eines veralteten „an“ da" <| fun () ->
            let reading = stepped (shown on) Load
            Expect.equal reading.Device (Success on) "beim Neulesen bleibt der Stand stehen"
            Expect.equal (stepped reading (Loaded (reading.ReadVersion, Error "weg"))).Device (Failure "weg") "Fehler"

        testCase "die Karte nennt den Nutzer dieses Geräts" <| fun () ->
            Expect.equal (title (Some { Id = Server.Users.lenaUserId; Name = "Lena" })) "Nachrichten an Lena" "Name"
            Expect.equal (title None) "Nachrichten an dich" "ohne geladene Liste"

        testCase "die Einstellungen lesen die Nachrichten beim Öffnen und reichen sie an die Karte weiter" <| fun () ->
            let messages = ResizeArray<State.Msg> ()
            State.pageLoadCmd Types.Page.Settings |> List.iter (fun effect -> effect messages.Add)
            Expect.contains messages (State.SettingsMsg (SettingsTypes.NotificationsMsg Load)) "beim Öffnen"
            let calls = ResizeArray ()
            let settings, _ = SettingsState.init ()
            let loading, _ =
                SettingsState.updateWith { SettingsState.livePorts with Notifications = portsWith calls } (SettingsTypes.NotificationsMsg Load) settings
            Expect.equal (loading.Notifications.Device, List.ofSeq calls) (Loading, [ "lesen" ]) "über die Ports"
    ]


// ============================================
// Alle Reihenfolgen
// ============================================

/// Was unterwegs ist.
type private Pending =
    /// Ein Lesen mit seiner Nummer und dem Stand bei seinem Start.
    | Reading of version: int * atStart: Device
    /// Ein Schreiben. `executed`: der Server hat es schon ausgeführt, die Antwort steht aus.
    | Writing of Action * executed: bool

/// Browser und Server des Orakels.
type private World = { Notices: DeviceNotices; Pending: Pending list }

/// Das ganze Abo ist aus, sobald keine Nachricht mehr an ist.
let private standOf (world: World) : Device = if DeviceNotices.any world.Notices then { on with Notices = world.Notices } else off

let private execute (action: Action) (world: World) : World =
    match action with
    | Switching (notice, enabled) -> { world with Notices = switched notice enabled world.Notices }
    | Testing -> world

/// Schickt eine Nachricht durch das echte `update` und nimmt auf, was daraus unterwegs ist.
let private send (msg: Msg) (model: Model, world: World) : Model * World =
    let reads, writes = ref 0, ResizeArray<Pending> ()
    let ports : NotificationsPorts =
        { LoadDevice = fun () -> reads.Value <- reads.Value + 1; never
          Enable = fun _ notice -> writes.Add (Writing (Switching (notice, true), false)); never
          Disable = fun _ notice -> writes.Add (Writing (Switching (notice, false), false)); never
          SendTest = fun _ -> writes.Add (Writing (Testing, false)); never }
    let next, _ = updateWith ports msg model
    let reading = [ for _ in 1 .. reads.Value -> Reading (next.ReadVersion, standOf world) ]
    next, { world with Pending = world.Pending @ reading @ List.ofSeq writes }

/// Was der Nutzer beim gezeigten Stand tun kann.
let private offered (reading: bool) (model: Model) : (string * Msg) list =
    match model.Device with
    | Success device ->
        [ if not reading then yield "Seite öffnen", Load
          for notice in [ Notice.Questions; Notice.BankLoss ] do
              yield $"Schalten {notice}", SetEnabled (notice, not (isOn notice device.Notices))
          if device.State = On then yield "Test", SendTest ]
    | _ -> [ "Seite öffnen", Load ]

// Bug aus dem Review zu ledger-g47hp: „neu gelesen“ stand schon vor dem Lesen da.
[<Tests>]
let enumerationTests =
    testCase "Karte Nachrichten: in jeder Reihenfolge zeigt sie am Ende den Stand des Servers, und „neu gelesen“ stimmt" <| fun () ->
        let mutable visited, reread = 0, 0
        let rec walk (depth: int) (path: string list) (model: Model, world: World) =
            visited <- visited + 1
            let where = String.concat " → " (List.rev path)
            let writing = world.Pending |> List.exists (function Writing _ -> true | _ -> false)
            let reading = world.Pending |> List.exists (function Reading (version, _) -> version = model.ReadVersion | _ -> false)
            Expect.equal model.Running.IsSome writing $"gesperrt genau während eines Schreibens: {where}"
            Expect.isLessThanOrEqual (world.Pending |> List.filter (function Writing _ -> true | _ -> false) |> List.length) 1 $"nie zwei Schreiben: {where}"
            match model.Device with
            | Success device when not writing && not reading -> Expect.equal device (standOf world) $"Stand des Servers: {where}"
            | Loading -> Expect.isTrue reading $"lädt nicht ohne Lesen: {where}"
            | _ -> ()
            match model.Note with
            | Some { Text = text } when text.Contains "ist neu gelesen" ->
                reread <- reread + 1
                Expect.isFalse reading $"behauptet das Neulesen erst danach: {where}"
            | _ -> ()
            if depth > 0 then
                for name, msg in offered reading model do
                    let next = send msg (model, world)
                    if next <> (model, world) then walk (depth - 1) (name :: path) next
                world.Pending
                |> List.iteri (fun i pending ->
                    let rest = { world with Pending = List.removeAt i world.Pending }
                    let go name msg world = walk (depth - 1) (name :: path) (send msg (model, world))
                    match pending with
                    | Reading (version, atStart) ->
                        go "gelesen beim Start" (Loaded (version, Ok atStart)) rest
                        if standOf world <> atStart then go "gelesen beim Antworten" (Loaded (version, Ok (standOf world))) rest
                        go "Lesen scheitert" (Loaded (version, Error "weg")) rest
                    | Writing (action, false) ->
                        let executed = execute action world
                        walk (depth - 1) ("ausgeführt" :: path) (model, { executed with Pending = List.updateAt i (Writing (action, true)) world.Pending })
                        go "abgelehnt" (Answered (action, Error (NotDone "Grund"))) rest
                        go "verloren" (Answered (action, Error AnswerMissing)) rest
                    | Writing (action, true) ->
                        go "Antwort" (Answered (action, Ok (standOf world))) rest
                        go "ausgeführt, verloren" (Answered (action, Error AnswerMissing)) rest)
        walk 9 [] (shown on, { Notices = onlyQuestions; Pending = [] })
        Expect.isGreaterThan visited 50000 "die Aufzählung läuft wirklich"
        Expect.isGreaterThan reread 0 "das Neulesen nach verlorener Antwort kommt vor"
