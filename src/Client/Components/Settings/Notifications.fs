/// Die Karte „Nachrichten an <Name>“ in den Einstellungen (ledger-g47hp, ADR 0123): ein- und ausschalten, das eigene Thema
/// bei ntfy kopieren, abonnieren oder ersetzen, Testnachricht. Sie gilt dem Nutzer dieses Geräts.
module Components.Settings.Notifications

open Elmish
open Fable.Core
open Fable.Core.JsInterop
open Shared.Api
open Types

// ============================================
// Modell
// ============================================

/// Was gerade beim Server läuft, immer höchstens eines.
type Action =
    | Switching of enabled: bool
    | Renewing
    | Testing

/// Wo die Rückmeldung steht (Regel R3: am Ort).
type NotePlace =
    | AtSwitch
    | AtTopic
    | AtTest

type NoteTone =
    | Done
    | Refused
    /// Die Antwort fehlt, der Ausgang ist offen.
    | Uncertain

/// Die Rückmeldung der letzten Aktion, bis zur nächsten.
type Note = { Place: NotePlace; Tone: NoteTone; Text: string }

type Model = {
    Settings: RemoteData<NotificationSettings>
    /// Zählt Lesen und Schreiben. Eine Antwort auf ein Lesen mit älterer Nummer wird verworfen.
    ReadVersion: int
    Running: Action option
    Note: Note option
}

/// Warum ein Aufruf nicht (sicher) gelang.
type Failure =
    | NotDone of reason: string
    | AnswerMissing

type Msg =
    | Load
    /// Die Antwort auf das Lesen mit dieser Nummer (`ReadVersion`).
    | Loaded of version: int * Result<NotificationSettings, string>
    | SetEnabled of bool
    | RenewTopic
    | SendTest
    | Answered of Action * Result<NotificationSettings, Failure>
    | CopyTopic
    | TopicCopied of succeeded: bool
    /// „In ntfy abonnieren“: öffnet die App auf diesem Gerät.
    | OpenInNtfy

let init : Model = { Settings = NotAsked; ReadVersion = 0; Running = None; Note = None }

/// Was der Nutzer tut. Die Einstellungen nehmen dabei ihre eigene Rückmeldung weg (Regel R3).
let isUserAction (msg: Msg) : bool =
    match msg with
    | SetEnabled _
    | RenewTopic
    | SendTest
    | CopyTopic
    | OpenInNtfy -> true
    | Load
    | Loaded _
    | Answered _
    | TopicCopied _ -> false

let answerMissingText = "Keine Antwort vom Server. Der Stand ist neu gelesen, bitte prüfen."
let testAnswerMissingText = "Keine Antwort. Ob die Testnachricht ankommt, ist offen."
let copyFailedText = "Kopieren ging nicht. Bitte das Thema markieren und von Hand kopieren."

/// Der Titel der Karte: der Name des Nutzers dieses Geräts, ohne geladene Liste „dich“.
let title (user: Shared.Domain.User option) : string =
    match user with
    | Some user -> $"Nachrichten an {user.Name}"
    | None -> "Nachrichten an dich"

/// Die Adresse, mit der die App ntfy das Thema abonniert. Der Browser schickt sie an keinen Server.
let subscribeLink (topic: string) : string = $"ntfy://ntfy.sh/{topic}"

/// Wie der Schalter steht: während des Umschaltens schon auf dem neuen Wert.
let switchOn (model: Model) (settings: NotificationSettings) : bool =
    match model.Running with
    | Some (Switching enabled) -> enabled
    | _ -> settings.Enabled

let noteAt (place: NotePlace) (model: Model) : Note option = model.Note |> Option.filter (fun note -> note.Place = place)

let private placeOf (action: Action) : NotePlace =
    match action with
    | Switching _ -> AtSwitch
    | Renewing -> AtTopic
    | Testing -> AtTest

let private doneText (action: Action) : string =
    match action with
    | Switching _ -> "Gespeichert"
    | Renewing -> "Neues Thema, bitte in ntfy neu abonnieren"
    | Testing -> "Testnachricht gesendet"

// ============================================
// Update
// ============================================

/// Die Aufrufe als Funktionswerte (Doktrin Punkt 1): `Components.Settings.State.livePorts` schließt `livePorts` an.
type NotificationsPorts = {
    LoadSettings: unit -> Async<Result<NotificationSettings, string>>
    SetEnabled: bool -> Async<Result<NotificationSettings, string>>
    RenewTopic: unit -> Async<Result<NotificationSettings, string>>
    SendTest: unit -> Async<Result<NotificationSettings, TestMessageFailure>>
    /// Legt den Text in die Zwischenablage. Wirft, wenn der Browser es nicht erlaubt.
    CopyText: string -> Async<unit>
    OpenLink: string -> unit
}

let livePorts : NotificationsPorts = {
    LoadSettings = fun () -> Client.Retry.reading (fun () -> Api.notifications.getNotificationSettings ()) ()
    SetEnabled = fun enabled -> async { return! Api.notifications.setNotificationsEnabled enabled }
    RenewTopic = fun () -> async { return! Api.notifications.renewNotificationTopic () }
    SendTest = fun () -> async { return! Api.notifications.sendTestMessage () }
    CopyText =
        fun text -> async {
            let copied: JS.Promise<unit> = Browser.Dom.window?navigator?clipboard?writeText (text)
            do! copied |> Async.AwaitPromise
        }
    OpenLink = fun link -> Browser.Dom.window.location.href <- link
}

/// Neu lesen mit der nächsten Nummer. Ältere Antworten gelten danach nicht mehr.
let private reload (ports: NotificationsPorts) (model: Model) : Model * Cmd<Msg> =
    let version = model.ReadVersion + 1
    // Ein Port wird schon beim Bauen des Cmd aufgerufen, das Async startet erst mit dem Cmd (wie `UsersPorts`).
    let pending = ports.LoadSettings ()
    { model with ReadVersion = version },
    Cmd.OfAsync.either (fun () -> pending) () (fun result -> Loaded (version, result)) (fun ex -> Loaded (version, Error ex.Message))

/// Startet ein Schreiben. Es wird nie wiederholt; ohne Antwort ist der Ausgang offen.
let private start (action: Action) (pending: Async<Result<NotificationSettings, 'E>>) (failureOf: 'E -> Failure) (model: Model) : Model * Cmd<Msg> =
    { model with Running = Some action; Note = None },
    Cmd.OfAsync.either
        (fun () -> pending)
        ()
        (fun result -> Answered (action, Result.mapError failureOf result))
        (fun _ -> Answered (action, Error AnswerMissing))

let private testFailure (failure: TestMessageFailure) : Failure =
    match failure with
    | TestNotSent reason -> NotDone reason
    | TestAnswerMissing -> AnswerMissing

let updateWith (ports: NotificationsPorts) (msg: Msg) (model: Model) : Model * Cmd<Msg> =
    let topic =
        match model.Settings with
        | Success settings -> settings.Topic
        | _ -> None
    match msg with
    | Load when model.Settings = Loading || model.Running.IsSome -> model, Cmd.none
    | Load ->
        let settings =
            match model.Settings with
            | Success _ -> model.Settings
            | _ -> Loading
        reload ports { model with Settings = settings; Note = None }

    | Loaded (version, _) when version <> model.ReadVersion -> model, Cmd.none
    | Loaded (_, Ok settings) -> { model with Settings = Success settings }, Cmd.none
    // Auch über einen gezeigten Stand: ein veraltetes Thema sähe sonst gültig aus.
    | Loaded (_, Error reason) -> { model with Settings = Failure reason; Note = None }, Cmd.none

    | SetEnabled _
    | RenewTopic
    | SendTest
    | CopyTopic
    | OpenInNtfy when model.Running.IsSome -> model, Cmd.none

    | SetEnabled enabled -> start (Switching enabled) (ports.SetEnabled enabled) NotDone model
    | RenewTopic -> start Renewing (ports.RenewTopic ()) NotDone model
    | SendTest -> start Testing (ports.SendTest ()) testFailure model

    | Answered (action, result) ->
        let note tone text = Some { Place = placeOf action; Tone = tone; Text = text }
        // Ein Lesen, das während des Schreibens lief, kennt den neuen Stand nicht: seine Antwort gilt nicht mehr.
        let answered = { model with Running = None; ReadVersion = model.ReadVersion + 1 }
        match result, action with
        | Ok settings, _ -> { answered with Settings = Success settings; Note = note Done (doneText action) }, Cmd.none
        | Error (NotDone reason), _ -> { answered with Note = note Refused reason }, Cmd.none
        | Error AnswerMissing, Testing -> { answered with Note = note Uncertain testAnswerMissingText }, Cmd.none
        | Error AnswerMissing, _ -> reload ports { answered with Note = note Uncertain answerMissingText }

    | CopyTopic ->
        match topic with
        | Some text ->
            let pending = ports.CopyText text
            { model with Note = None },
            Cmd.OfAsync.either (fun () -> pending) () (fun () -> TopicCopied true) (fun _ -> TopicCopied false)
        | None -> model, Cmd.none
    | TopicCopied succeeded ->
        let tone, text = if succeeded then Done, "Kopiert" else Refused, copyFailedText
        { model with Note = Some { Place = AtTopic; Tone = tone; Text = text } }, Cmd.none

    | OpenInNtfy ->
        match topic with
        | Some text -> { model with Note = None }, Cmd.ofEffect (fun _ -> ports.OpenLink (subscribeLink text))
        | None -> model, Cmd.none
