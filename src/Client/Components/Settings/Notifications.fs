/// Die Karte „Nachrichten an <Name>“ in den Einstellungen (ledger-fkbqw, ADR 0124): je Nachricht dieses Gerät ein- und
/// ausschalten und eine Testnachricht senden. Den Stand aus Browser und Server bildet `PushDevice`.
module Components.Settings.Notifications

open Elmish
open Shared.Api
open Types
open PushDevice

// ============================================
// Modell
// ============================================

/// Was gerade läuft, immer höchstens eines.
type Action =
    | Switching of Notice * enabled: bool
    | Testing

/// Wo die Rückmeldung steht (Regel R3: am Ort).
type NotePlace =
    | AtSwitch of Notice
    | AtTest

type NoteTone =
    | Done
    | Refused
    /// Die Antwort fehlt, der Ausgang ist offen, oder der Nutzer muss noch etwas tun (gelb).
    | Uncertain
    /// Wie `Uncertain`, das Neulesen läuft noch.
    | Rereading

/// Die Rückmeldung der letzten Aktion, bis zur nächsten.
type Note = { Place: NotePlace; Tone: NoteTone; Text: string }

type Model = {
    Device: RemoteData<Device>
    /// Zählt Lesen und Schreiben. Eine Antwort auf ein Lesen mit älterer Nummer wird verworfen.
    ReadVersion: int
    Running: Action option
    Note: Note option
}

type Msg =
    | Load
    /// Die Antwort auf das Lesen mit dieser Nummer (`ReadVersion`).
    | Loaded of version: int * Result<Device, string>
    | SetEnabled of Notice * bool
    | SendTest
    | Answered of Action * Result<Device, Failure>

let init : Model = { Device = NotAsked; ReadVersion = 0; Running = None; Note = None }

/// Was der Nutzer tut. Die Einstellungen nehmen dabei ihre eigene Rückmeldung weg (Regel R3).
let isUserAction (msg: Msg) : bool =
    match msg with
    | SetEnabled _
    | SendTest -> true
    | Load
    | Loaded _
    | Answered _ -> false

let rereadingText = "Keine Antwort vom Server. Der Stand wird neu gelesen."
let answerMissingText = "Keine Antwort vom Server. Der Stand ist neu gelesen, bitte prüfen."
let testAnswerMissingText = "Keine Antwort. Ob die Testnachricht ankommt, ist offen."
let offWithoutServerText = "Auf diesem Gerät ausgeschaltet, hier kommt nichts mehr an. Die Bestätigung des Servers fehlt."
let blockedText = "Dieses Gerät blockiert Nachrichten von BudgetBuddy. Erlaube sie in den Einstellungen des Browsers und öffne diese Seite neu."
let lostText = "Auf diesem Gerät kommen keine Nachrichten mehr an. Schalte die gewünschten Nachrichten wieder ein."
let unsupportedText = "Dieser Browser kann keine Nachrichten empfangen."
let notConfiguredText = "Auf diesem Server nicht eingerichtet."

/// Der Titel der Karte: der Name des Nutzers dieses Geräts, ohne geladene Liste „dich“.
let title (user: Shared.Domain.User option) : string =
    match user with
    | Some user -> $"Nachrichten an {user.Name}"
    | None -> "Nachrichten an dich"

/// Was ein Tipp auf eine Nachricht dieses Geräts öffnet.
let tapText (notices: DeviceNotices) : string =
    match notices with
    | { Questions = true; BankLoss = true } -> "Ein Tipp auf die Nachricht öffnet deine Fragen oder, bei der Bankverbindung, die Übersicht."
    | { BankLoss = true } -> "Ein Tipp auf die Nachricht öffnet die Übersicht zum Abrufen."
    | _ -> "Ein Tipp auf die Nachricht öffnet deine Fragen."

/// Lässt sich hier überhaupt schalten? Sonst ist der Schalter gesperrt, auch während der andere umschaltet. Beim eigenen
/// Umschalten bleibt er frei, sonst verlöre er den Fokus; ein zweiter Tipp tut dann nichts (`updateWith`).
let switchLocked (notice: Notice) (model: Model) (device: Device) : bool =
    match device.State with
    | Unsupported
    | NotConfigured
    | Blocked -> true
    | On
    | Lost
    | Off ->
        match model.Running with
        | Some (Switching (running, _)) -> running <> notice
        | Some Testing -> true
        | None -> false

/// Was unter dem Schalter steht, solange er umschaltet. „An“ zeigt er erst mit der Bestätigung des Servers.
let switchingText (notice: Notice) (model: Model) : string option =
    match model.Running with
    | Some (Switching (running, enabled)) when running = notice -> Some (if enabled then "Wird eingeschaltet …" else "Wird ausgeschaltet …")
    | _ -> None

/// Die Schalter dieses Geräts. Die Bankmeldung gibt es nur, wenn der Server sie anbietet.
let offered (device: Device) : Notice list =
    [ Notice.Questions
      if device.BankLossOffered then Notice.BankLoss ]

/// Steht unter den Schaltern, dass das Abo verloren ist? Während des Umschaltens und neben seiner Rückmeldung wäre „wieder
/// einschalten“ ein zweiter Auftrag.
let showsLost (model: Model) (device: Device) : bool = device.State = Lost && model.Running.IsNone && model.Note.IsNone

let noteAt (place: NotePlace) (model: Model) : Note option = model.Note |> Option.filter (fun note -> note.Place = place)

let private placeOf (action: Action) : NotePlace =
    match action with
    | Switching (notice, _) -> AtSwitch notice
    | Testing -> AtTest

/// Die grüne Rückmeldung. Nach einem abgelehnten Einschalten oder bei verlorenem Abo steht stattdessen der Satz zum Zustand da.
let private doneNote (action: Action) (device: Device) : Note option =
    let text =
        match action with
        | Switching (notice, true) when not (isOn notice device.Notices) -> None
        | Switching _ when device.State = Lost -> None
        | Switching _ -> Some "Gespeichert"
        | Testing -> Some "Testnachricht gesendet"
    text |> Option.map (fun text -> { Place = placeOf action; Tone = Done; Text = text })

// ============================================
// Update
// ============================================

/// Die Aufrufe als Funktionswerte (Doktrin Punkt 1): `Components.Settings.State.livePorts` schließt `livePorts` an.
type NotificationsPorts = {
    LoadDevice: unit -> Async<Result<Device, string>>
    /// Schaltet mit BBs öffentlichem Schlüssel ein.
    Enable: string -> Notice -> Async<Result<Device, Failure>>
    /// Schaltet aus; `DeviceNotices` ist, was die Karte dabei zeigt.
    Disable: DeviceNotices -> Notice -> Async<Result<Device, Failure>>
    /// Die Testnachricht an das Gerät mit diesem Endpoint.
    SendTest: string -> Async<Result<NotificationSettings, TestMessageFailure>>
}

let livePorts : NotificationsPorts = {
    // Wiederholbar trotz des Nachziehens darin: dasselbe Abo noch einmal zu speichern ändert nichts.
    LoadDevice = fun () -> Client.Retry.reading (fun () -> loadWith liveBrowser Api.notifications (DeviceUser.read ())) ()
    Enable = fun publicKey notice -> async { return! enableWith liveBrowser Api.notifications (DeviceUser.read ()) publicKey notice }
    Disable = fun shown notice -> async { return! disableWith liveBrowser Api.notifications (DeviceUser.read ()) shown notice }
    SendTest = fun endpoint -> async { return! Api.notifications.sendTestMessage endpoint }
}

/// Neu lesen mit der nächsten Nummer. Ältere Antworten gelten danach nicht mehr.
let private reload (ports: NotificationsPorts) (model: Model) : Model * Cmd<Msg> =
    let version = model.ReadVersion + 1
    // Ein Port wird schon beim Bauen des Cmd aufgerufen, das Async startet erst mit dem Cmd (wie `UsersPorts`).
    let pending = ports.LoadDevice ()
    { model with ReadVersion = version },
    Cmd.OfAsync.either (fun () -> pending) () (fun result -> Loaded (version, result)) (fun ex -> Loaded (version, Error (Client.Retry.failureText ex)))

/// Startet ein Schreiben. Es wird nie wiederholt; ohne Antwort ist der Ausgang offen.
let private start (action: Action) (pending: Async<Result<Device, Failure>>) (model: Model) : Model * Cmd<Msg> =
    { model with Running = Some action; Note = None },
    Cmd.OfAsync.either
        (fun () -> pending)
        ()
        (fun result -> Answered (action, result))
        (fun _ -> Answered (action, Error AnswerMissing))

let private testFailure (failure: TestMessageFailure) : Failure =
    match failure with
    | TestNotSent reason -> NotDone reason
    | TestAnswerMissing -> AnswerMissing
    | DeviceLost -> SubscriptionLost

let updateWith (ports: NotificationsPorts) (msg: Msg) (model: Model) : Model * Cmd<Msg> =
    match msg with
    | Load when model.Device = Loading || model.Running.IsSome -> model, Cmd.none
    | Load ->
        let device =
            match model.Device with
            | Success _ -> model.Device
            | _ -> Loading
        reload ports { model with Device = device; Note = None }

    | Loaded (version, _) when version <> model.ReadVersion -> model, Cmd.none
    | Loaded (_, Ok device) ->
        let note =
            match model.Note with
            | Some ({ Tone = Rereading } as note) -> Some { note with Tone = Uncertain; Text = answerMissingText }
            | note -> note
        { model with Device = Success device; Note = note }, Cmd.none
    // Auch über einen gezeigten Stand: „an“ ohne Bestätigung des Servers wäre falsch.
    | Loaded (_, Error reason) -> { model with Device = Failure reason; Note = None }, Cmd.none

    | SetEnabled _
    | SendTest when model.Running.IsSome -> model, Cmd.none

    | SetEnabled (notice, enabled) ->
        match model.Device with
        | Success { PublicKey = Some publicKey } when enabled -> start (Switching (notice, true)) (ports.Enable publicKey notice) model
        | Success device when not enabled -> start (Switching (notice, false)) (ports.Disable device.Notices notice) model
        | _ -> model, Cmd.none
    | SendTest ->
        match model.Device with
        | Success ({ Endpoint = Some endpoint } as device) ->
            let pending = ports.SendTest endpoint
            let answered =
                async {
                    let! result = pending
                    return
                        result
                        |> Result.map (fun settings -> { device with Problem = settings.Problem })
                        |> Result.mapError testFailure
                }
            start Testing answered model
        | _ -> model, Cmd.none

    | Answered (action, result) ->
        let note tone text = Some { Place = placeOf action; Tone = tone; Text = text }
        let answered = { model with Running = None }
        // Ein Lesen, das während des Schreibens lief, kennt den neuen Stand nicht: seine Antwort gilt nicht mehr. Nach einer
        // Ablehnung gilt sie, sonst bliebe ein Stand von vor einer verlorenen Antwort stehen.
        let changed (state: DeviceState) =
            let device = model.Device |> RemoteData.map (fun device -> { device with State = state; Notices = DeviceNotices.none; Problem = None })
            { answered with ReadVersion = model.ReadVersion + 1; Device = device }
        match result, action with
        | Ok device, _ -> { answered with ReadVersion = model.ReadVersion + 1; Device = Success device; Note = doneNote action device }, Cmd.none
        | Error (NotDone reason), _ -> { answered with Note = note Refused reason }, Cmd.none
        | Error PermissionOpen, _ -> { answered with Note = note Uncertain permissionNeededText }, Cmd.none
        | Error SubscriptionLost, _ -> { changed Lost with Note = None }, Cmd.none
        | Error OffWithoutServer, _ -> { changed Off with Note = note Uncertain offWithoutServerText }, Cmd.none
        | Error AnswerMissing, Testing -> { answered with Note = note Uncertain testAnswerMissingText }, Cmd.none
        | Error AnswerMissing, Switching _ -> reload ports { answered with Note = note Rereading rereadingText }
