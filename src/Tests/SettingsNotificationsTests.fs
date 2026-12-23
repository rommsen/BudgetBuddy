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
let private note place tone text = Some { Place = place; Tone = tone; Text = text; Todo = None }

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

        testCase "ein neues Thema meldet sich grün, daneben gelb, dass ntfy es noch nicht kennt" <| fun () ->
            let running = { shown on with Running = Some Renewing }
            let renewed = step (Calls ()) running (Answered (Renewing, Ok { on with Topic = Some "neues-thema" }))
            Expect.equal
                renewed.Note
                (Some { Place = AtTopic; Tone = Done; Text = "Neues Thema erzeugt"; Todo = Some "In ntfy neu abonnieren, sonst kommt nichts an." })
                "Rückmeldung"

        testCase "der Schalter ist ohne Einrichtung gesperrt und während neuem Thema und Test, beim eigenen Umschalten nicht" <| fun () ->
            let missing = { off with Configured = false }
            for running, configured, locked in
                [ None, true, false
                  Some (Switching true), true, false
                  Some Renewing, true, true
                  Some Testing, true, true
                  None, false, true
                  Some (Switching true), false, true ] do
                let settings = if configured then on else missing
                Expect.equal (switchLocked { shown settings with Running = running } settings) locked $"{running}, eingerichtet {configured}"

        // Bug (Review zu ledger-g47hp): „Der Stand ist neu gelesen“ stand schon da, während das Lesen noch lief.
        testCase "fehlt die Antwort, steht es gelb da; nach dem Schalten und dem Thema liest BB neu, nach der Testnachricht nicht" <| fun () ->
            for action, place, tone, text, rereadText, reads in
                [ Switching true, AtSwitch, Rereading, rereadingText, answerMissingText, [ "lesen" ]
                  Renewing, AtTopic, Rereading, rereadingText, answerMissingText, [ "lesen" ]
                  Testing, AtTest, Uncertain, testAnswerMissingText, testAnswerMissingText, [] ] do
                let calls = Calls ()
                let answered = step calls { shown on with Running = Some action } (Answered (action, Error AnswerMissing))
                Expect.equal (answered.Running, answered.Note) (None, note place tone text) $"{action}"
                Expect.equal (List.ofSeq calls.Names) reads $"{action}: Lesen"
                let reread = step calls answered (Loaded (answered.ReadVersion, Ok off))
                Expect.equal (reread.Settings, reread.Note) (Success off, note place Uncertain rereadText) $"{action}: gelesener Stand und Hinweis"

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

        // Bug (gefunden von der Aufzählung unten): eine Ablehnung verwarf auch das Neulesen, das nach einer verlorenen Antwort
        // noch lief. Der Schalter blieb auf dem alten Stand.
        testCase "eine Ablehnung verwirft das Neulesen nach einer verlorenen Antwort nicht" <| fun () ->
            let calls = Calls ()
            let lost = step calls (step calls (shown on) (SetEnabled false)) (Answered (Switching false, Error AnswerMissing))
            let refused = step calls (step calls lost SendTest) (Answered (Testing, Error (NotDone "Grund")))
            Expect.equal (step calls refused (Loaded (lost.ReadVersion, Ok off))).Settings (Success off) "der gelesene Stand"

        testCase "kopieren und abonnieren nehmen das gezeigte Thema, ohne Thema geschieht nichts" <| fun () ->
            let calls = Calls ()
            Expect.equal (answerTo (portsWith calls) (shown on) CopyTopic) (TopicCopied ("thema-erfunden", true)) "kopiert"
            step calls (shown on) OpenInNtfy |> ignore
            Expect.equal (List.ofSeq calls.Names) [ "kopieren thema-erfunden"; "öffnen " + subscribeLink "thema-erfunden" ] "Aufrufe"
            Expect.stringStarts (subscribeLink "thema-erfunden") "ntfy://" "öffnet die App, keine Seite im Netz"
            for msg in [ CopyTopic; OpenInNtfy ] do step calls (shown off) msg |> ignore
            Expect.equal calls.Names.Count 2 "ohne Thema nichts"

        // Bug (Review zu ledger-g47hp): die späte Antwort der Zwischenablage meldete „Kopiert“ neben dem neuen Thema, kopiert
        // war das alte.
        testCase "eine späte Antwort der Zwischenablage gilt nur für das gezeigte Thema" <| fun () ->
            let renewed = { on with Topic = Some "neues-thema" }
            let model = step (Calls ()) (shown on) RenewTopic |> fun running -> step (Calls ()) running (Answered (Renewing, Ok renewed))
            for succeeded in [ true; false ] do
                Expect.equal (step (Calls ()) model (TopicCopied ("thema-erfunden", succeeded))) model $"altes Thema, {succeeded}"
            Expect.isSome (step (Calls ()) model (TopicCopied ("neues-thema", true))).Note "gezeigtes Thema"

        testCase "liest die Karte ein Thema, das ein anderes Gerät ersetzt hat, steht nicht mehr „Kopiert“ daneben" <| fun () ->
            let reading = step (Calls ()) (shown on) Load
            let copied = step (Calls ()) reading (TopicCopied ("thema-erfunden", true))
            Expect.equal copied.Note (note AtCopy Done "Kopiert") "kopiert"
            for topic, expected in [ "thema-erfunden", copied.Note; "neues-thema", None ] do
                Expect.equal (step (Calls ()) copied (Loaded (reading.ReadVersion, Ok { on with Topic = Some topic }))).Note expected topic

        testCase "scheitert die Zwischenablage, steht der andere Weg da" <| fun () ->
            let calls = Calls (CopyFails = true)
            let failed = answerTo (portsWith calls) (shown on) CopyTopic
            Expect.equal failed (TopicCopied ("thema-erfunden", false)) "gescheitert"
            Expect.equal (step calls (shown on) failed).Note (note AtCopy Refused copyFailedText) "Hinweis"

        testCase "jede Aktion nimmt die letzte Rückmeldung weg, das Öffnen der Seite auch" <| fun () ->
            let noted = { shown on with Note = note AtCopy Done "Kopiert" }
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


// ============================================
// Alle Reihenfolgen
// ============================================

/// Was zum Server oder zur Zwischenablage unterwegs ist.
type private Pending =
    /// Ein Lesen mit seiner Nummer und dem Stand des Servers bei seinem Start.
    | Reading of version: int * atStart: NotificationSettings
    /// Ein Schreiben. `executed`: der Server hat es schon ausgeführt, die Antwort steht aus.
    | Writing of Action * executed: bool
    | Copying of topic: string

/// Der Server des Orakels, dazu was zuletzt kopiert wurde.
type private World = { Enabled: bool; Topic: int; Clipboard: string option; Pending: Pending list }

let private topicName (n: int) = $"thema-{n}"
/// Ausgeschaltet nennt der Server kein Thema.
let private serverStand (world: World) : NotificationSettings =
    { off with Enabled = world.Enabled; Topic = (if world.Enabled then Some (topicName world.Topic) else None) }

let private execute (action: Action) (world: World) : World =
    match action with
    | Switching enabled -> { world with Enabled = enabled }
    | Renewing -> { world with Topic = world.Topic + 1 }
    | Testing -> world

/// Schickt eine Nachricht durch das echte `update` und nimmt auf, was daraus unterwegs ist.
let private send (msg: Msg) (model: Model, world: World) : Model * World =
    let reads, writes = ref 0, ResizeArray<Pending> ()
    let ports : NotificationsPorts =
        { LoadSettings = fun () -> reads.Value <- reads.Value + 1; never
          SetEnabled = fun enabled -> writes.Add (Writing (Switching enabled, false)); never
          RenewTopic = fun () -> writes.Add (Writing (Renewing, false)); never
          SendTest = fun () -> writes.Add (Writing (Testing, false)); never
          CopyText = fun topic -> writes.Add (Copying topic); never
          OpenLink = ignore }
    let next, _ = updateWith ports msg model
    let reading = [ for _ in 1 .. reads.Value -> Reading (next.ReadVersion, serverStand world) ]
    let clipboard = writes |> Seq.tryPick (function Copying topic -> Some topic | _ -> None) |> Option.orElse world.Clipboard
    next, { world with Clipboard = clipboard; Pending = world.Pending @ reading @ List.ofSeq writes }

/// Was der Nutzer beim gezeigten Stand tun kann.
let private offered (reading: bool) (model: Model) : (string * Msg) list =
    match model.Settings with
    | Success settings ->
        [ if not reading then yield "Seite öffnen", Load
          yield "Schalten", SetEnabled (not (switchOn model settings))
          if settings.Enabled then
              yield "neues Thema", RenewTopic
              yield "Test", SendTest
              yield "Kopieren", CopyTopic ]
    | _ -> [ "Seite öffnen", Load ]

// Bugs aus dem Review zu ledger-g47hp: „Kopiert“ neben einem anderen Thema und „neu gelesen“ vor dem Lesen.
[<Tests>]
let enumerationTests =
    testCase "Karte Nachrichten: in jeder Reihenfolge zeigt sie am Ende den Stand des Servers, und „Kopiert“ und „neu gelesen“ stimmen" <| fun () ->
        let mutable visited, copied, reread = 0, 0, 0
        let rec walk (depth: int) (path: string list) (model: Model, world: World) =
            visited <- visited + 1
            let where = String.concat " → " (List.rev path)
            let writing = world.Pending |> List.exists (function Writing _ -> true | _ -> false)
            let reading = world.Pending |> List.exists (function Reading (version, _) -> version = model.ReadVersion | _ -> false)
            Expect.equal model.Running.IsSome writing $"gesperrt genau während eines Schreibens: {where}"
            Expect.isLessThanOrEqual (world.Pending |> List.filter (function Writing _ -> true | _ -> false) |> List.length) 1 $"nie zwei Schreiben: {where}"
            match model.Settings with
            | Success settings when not writing && not reading -> Expect.equal settings (serverStand world) $"Stand des Servers: {where}"
            | Loading -> Expect.isTrue reading $"lädt nicht ohne Lesen: {where}"
            | _ -> ()
            let topic = match model.Settings with Success settings -> settings.Topic | _ -> None
            match model.Note with
            | Some { Text = "Kopiert" } ->
                copied <- copied + 1
                Expect.equal world.Clipboard topic $"kopiert ist das gezeigte Thema: {where}"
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
                        if serverStand world <> atStart then go "gelesen beim Antworten" (Loaded (version, Ok (serverStand world))) rest
                        go "Lesen scheitert" (Loaded (version, Error "weg")) rest
                    | Writing (action, false) ->
                        let executed = execute action world
                        walk (depth - 1) ("ausgeführt" :: path) (model, { executed with Pending = List.updateAt i (Writing (action, true)) world.Pending })
                        go "abgelehnt" (Answered (action, Error (NotDone "Grund"))) rest
                        go "verloren" (Answered (action, Error AnswerMissing)) rest
                    | Writing (action, true) ->
                        go "Antwort" (Answered (action, Ok (serverStand world))) rest
                        go "ausgeführt, verloren" (Answered (action, Error AnswerMissing)) rest
                    | Copying topic ->
                        go "kopiert" (TopicCopied (topic, true)) rest
                        go "Kopieren scheitert" (TopicCopied (topic, false)) rest)
        walk 8 [] ({ init with Settings = Success { on with Topic = Some (topicName 1) } }, { Enabled = true; Topic = 1; Clipboard = None; Pending = [] })
        Expect.isGreaterThan visited 50000 "die Aufzählung läuft wirklich"
        Expect.isGreaterThan copied 0 "Kopiert kommt vor"
        Expect.isGreaterThan reread 0 "das Neulesen nach verlorener Antwort kommt vor"
