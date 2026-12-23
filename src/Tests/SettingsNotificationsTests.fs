module Tests.SettingsNotificationsTests

// ledger-g47hp: die Karte „Nachrichten an <Name>“ in den Einstellungen. Schalten, neues Thema und Testnachricht laufen durch das
// echte `update` mit Ersatz-Ports, damit kein Fable.Remoting-Proxy angefasst wird. Zwischenablage und App im Browser prüft
// `scripts/nachrichten.test.mjs`.

open System
open Expecto
open Shared.Api
open Types
open Components.Settings.Notifications

module SettingsState = Components.Settings.State
module SettingsTypes = Components.Settings.Types

let private off = { Configured = true; Enabled = false; Topic = None; Problem = None }
let private on = { off with Enabled = true; Topic = Some "thema-erfunden" }
let private shown settings = { init with Settings = Success settings }

type private Calls() =
    member val Names = ResizeArray<string> ()
    member val CopyFails = false with get, set

let private never<'T> : Async<'T> = Async.FromContinuations (fun _ -> ())

let private portsWith (calls: Calls) : NotificationsPorts =
    { LoadSettings = fun () -> calls.Names.Add "lesen"; never
      SetEnabled = fun enabled -> calls.Names.Add $"schalten {enabled}"; never
      RenewTopic = fun () -> calls.Names.Add "neues Thema"; never
      SendTest = fun () -> calls.Names.Add "testen"; never
      CopyText = fun text -> calls.Names.Add $"kopieren {text}"; (if calls.CopyFails then async { failwith "gesperrt" } else async.Return ())
      OpenLink = fun link -> calls.Names.Add $"öffnen {link}" }

/// `update` und die Effekte seines Cmd. Die Aufrufe beim Server antworten nie, die Antworten schickt der Test.
let private step (calls: Calls) (model: Model) (msg: Msg) : Model =
    let next, cmd = updateWith (portsWith calls) msg model
    cmd |> List.iter (fun effect -> effect ignore)
    next

/// Die Nachricht, die der Aufruf zu `msg` zurückbringt. Er antwortet auf einem anderen Thread.
let private answerTo (ports: NotificationsPorts) (model: Model) (msg: Msg) : Msg =
    let arrived = Threading.Tasks.TaskCompletionSource<Msg> ()
    updateWith ports msg model |> snd |> List.iter (fun effect -> effect (arrived.TrySetResult >> ignore))
    Expect.isTrue (arrived.Task.Wait (TimeSpan.FromSeconds 10.0)) $"{msg}: Antwort"
    arrived.Task.Result
let private note place tone text = Some { Place = place; Tone = tone; Text = text }

[<Tests>]
let tests =
    testList "Einstellungen: Karte Nachrichten" [
        testCase "beim Umschalten steht der Schalter sofort auf dem neuen Wert, das Thema kommt mit der Antwort" <| fun () ->
            let calls = Calls ()
            let running = step calls (shown off) (SetEnabled true)
            Expect.isTrue (switchOn running off) "schon an"
            let answered = step calls running (Answered (Switching true, Ok on))
            Expect.equal (answered.Settings, answered.Running, answered.Note) (Success on, None, note AtSwitch Done "Gespeichert") "gespeichert"
            Expect.equal (List.ofSeq calls.Names) [ "schalten True" ] "ein Aufruf"

        testCase "eine Ablehnung steht rot an der Aktion, der Schalter geht zurück" <| fun () ->
            for action, place in [ Switching true, AtSwitch; Renewing, AtTopic; Testing, AtTest ] do
                let answered = step (Calls ()) { shown off with Running = Some action } (Answered (action, Error (NotDone "Grund")))
                Expect.equal (answered.Settings, answered.Running, answered.Note) (Success off, None, note place Refused "Grund") $"{action}"
                Expect.isFalse (switchOn answered off) "wieder aus"

        testCase "fehlt die Antwort, steht es gelb da; nach dem Schalten und dem Thema liest BB neu, nach der Testnachricht nicht" <| fun () ->
            for action, place, text, reads in
                [ Switching true, AtSwitch, answerMissingText, [ "lesen" ]
                  Renewing, AtTopic, answerMissingText, [ "lesen" ]
                  Testing, AtTest, testAnswerMissingText, [] ] do
                let calls = Calls ()
                let answered = step calls { shown on with Running = Some action } (Answered (action, Error AnswerMissing))
                Expect.equal (answered.Running, answered.Note) (None, note place Uncertain text) $"{action}"
                Expect.equal (List.ofSeq calls.Names) reads $"{action}: Lesen"
                let reread = step calls answered (Loaded (answered.ReadVersion, Ok off))
                Expect.equal reread.Note answered.Note "der Hinweis bleibt nach dem Lesen stehen"

        testCase "ohne Antwort von ntfy ist der Ausgang der Testnachricht offen, eine Ablehnung nennt den Grund" <| fun () ->
            for answer, expected in [ TestAnswerMissing, AnswerMissing; TestNotSent "Grund", NotDone "Grund" ] do
                let ports = { portsWith (Calls ()) with SendTest = fun () -> async.Return (Error answer) }
                Expect.equal (answerTo ports (shown on) SendTest) (Answered (Testing, Error expected)) $"{answer}"

        testCase "solange ein Aufruf läuft, tut keine andere Aktion etwas" <| fun () ->
            for action in [ Switching false; Renewing; Testing ] do
                let calls = Calls ()
                let running = { shown on with Running = Some action }
                for msg in [ SetEnabled true; RenewTopic; SendTest; CopyTopic; OpenInNtfy; Load ] do
                    Expect.equal (step calls running msg) running $"{action}, {msg}"
                Expect.isEmpty calls.Names $"{action}: kein Aufruf"

        testCase "ein Lesen von vor dem Schreiben überschreibt den neuen Stand nicht" <| fun () ->
            let calls = Calls ()
            let reading = step calls (shown off) Load
            let written = step calls (step calls reading (SetEnabled true)) (Answered (Switching true, Ok on))
            Expect.equal (step calls written (Loaded (reading.ReadVersion, Ok off))).Settings (Success on) "die alte Antwort fällt weg"

        testCase "kopieren und abonnieren nehmen das gezeigte Thema, ohne Thema geschieht nichts" <| fun () ->
            let calls = Calls ()
            Expect.equal (answerTo (portsWith calls) (shown on) CopyTopic) (TopicCopied true) "kopiert"
            step calls (shown on) OpenInNtfy |> ignore
            Expect.equal (List.ofSeq calls.Names) [ "kopieren thema-erfunden"; "öffnen " + subscribeLink "thema-erfunden" ] "Aufrufe"
            Expect.stringStarts (subscribeLink "thema-erfunden") "ntfy://" "öffnet die App, keine Seite im Netz"
            for msg in [ CopyTopic; OpenInNtfy ] do step calls (shown off) msg |> ignore
            Expect.equal calls.Names.Count 2 "ohne Thema nichts"

        testCase "scheitert die Zwischenablage, steht der andere Weg da" <| fun () ->
            let calls = Calls (CopyFails = true)
            let failed = answerTo (portsWith calls) (shown on) CopyTopic
            Expect.equal failed (TopicCopied false) "gescheitert"
            Expect.equal (step calls (shown on) failed).Note (note AtTopic Refused copyFailedText) "Hinweis"

        testCase "jede Aktion nimmt die letzte Rückmeldung weg, das Öffnen der Seite auch" <| fun () ->
            let noted = { shown on with Note = note AtTopic Done "Kopiert" }
            for msg in [ SetEnabled false; RenewTopic; SendTest; CopyTopic; OpenInNtfy; Load ] do
                Expect.isNone (step (Calls ()) noted msg).Note $"{msg}"

        testCase "scheitert das Lesen, steht der Fehler statt eines veralteten Themas da" <| fun () ->
            let calls = Calls ()
            let reading = step calls (shown on) Load
            Expect.equal reading.Settings (Success on) "beim Neulesen bleibt der Stand stehen"
            Expect.equal (step calls reading (Loaded (reading.ReadVersion, Error "weg"))).Settings (Failure "weg") "Fehler"

        testCase "die Karte nennt den Nutzer dieses Geräts" <| fun () ->
            Expect.equal (title (Some { Id = Server.Users.lenaUserId; Name = "Lena" })) "Nachrichten an Lena" "Name"
            Expect.equal (title None) "Nachrichten an dich" "ohne geladene Liste"

        testCase "die Einstellungen lesen die Nachrichten beim Öffnen und reichen sie an die Karte weiter" <| fun () ->
            let messages = ResizeArray<State.Msg> ()
            State.pageLoadCmd Types.Page.Settings |> List.iter (fun effect -> effect messages.Add)
            Expect.contains messages (State.SettingsMsg (SettingsTypes.NotificationsMsg Load)) "beim Öffnen"
            let calls = Calls ()
            let settings, _ = SettingsState.init ()
            let loading, _, _ =
                SettingsState.updateWith { SettingsState.livePorts with Notifications = portsWith calls } (SettingsTypes.NotificationsMsg Load) settings
            Expect.equal (loading.Notifications.Settings, List.ofSeq calls.Names) (Loading, [ "lesen" ]) "über die Ports"
    ]
