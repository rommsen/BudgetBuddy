/// Die Nutzer von BudgetBuddy im Client (Context `infrastructure`, ADR 0121, infrastructure-hndrc): wer dieses Gerät ist
/// („Wer bist du?“ und die Auswahl in den Einstellungen), anlegen und umbenennen. Löschen gibt es nicht.
module Components.Settings.Users

open Elmish
open Shared.Domain
open Types

// ============================================
// Modell
// ============================================

/// Das Umbenennen in einer Zeile. Während des Speicherns nimmt das Feld keine Eingabe an.
type Rename = { UserId: UserId; Input: string; Errors: string list; Saving: bool }

/// Welches Schreiben ohne Antwort blieb. Nur dessen Sperre wird frei.
type WriteKind =
    | AddWrite
    | RenameWrite

type Model = {
    Users: RemoteData<User list>
    /// Zählt die Lesevorgänge. Eine Antwort mit älterer Nummer wird verworfen.
    ReadVersion: int
    /// Der auf diesem Gerät gemerkte Nutzer, wie ihn die Proxys als Header schicken.
    Device: UserId option
    /// Das Feld „Neuer Nutzer“.
    NewName: string
    /// Die Fehler des letzten Anlegens, am Feld.
    AddErrors: string list
    /// Der gesendete Name, solange das Anlegen läuft.
    Adding: string option
    Rename: Rename option
    /// Die Antwort auf ein Schreiben fehlt, der Hinweis steht bis zur nächsten Aktion.
    AnswerMissing: bool
    /// Das letzte Neulesen scheiterte, die gezeigte Liste kann veraltet sein. Steht bis zum nächsten gelungenen Lesen.
    RereadFailed: bool
    /// Der Browser hat die Wahl nicht gespeichert (gesperrter Gerätespeicher). Steht bis zur nächsten Aktion.
    DeviceNotRemembered: bool
}

type Msg =
    | Load
    /// Kassenbuch, Durchgehen und Übersicht brauchen die Nutzer für die Rückfragen: lesen, wenn die Liste fehlt.
    | EnsureLoaded
    /// Die Antwort auf das Lesen mit dieser Nummer (`ReadVersion`).
    | Loaded of version: int * Result<User list, string>
    /// Dieses Gerät ist ab jetzt dieser Nutzer: merken und neu laden.
    | ChooseDeviceUser of UserId
    /// Der Browser hat die Wahl nicht gespeichert, dieses Gerät hat weiter keinen (oder den alten) Nutzer.
    | DeviceNotRemembered
    | NewNameTyped of string
    | Add
    | Added of Result<UserId, string list>
    | StartRename of UserId
    | RenameInputTyped of string
    | SaveRename
    | CancelRename
    | Renamed of Result<unit, string list>
    /// Die Antwort auf dieses Schreiben ging verloren.
    | WriteAnswerLost of WriteKind

/// Was der Nutzer tut. Die Einstellungen nehmen dabei ihre eigene Rückmeldung weg (Regel R3).
let isUserAction (msg: Msg) : bool =
    match msg with
    | ChooseDeviceUser _
    | NewNameTyped _
    | Add
    | StartRename _
    | RenameInputTyped _
    | SaveRename
    | CancelRename -> true
    | Load
    | EnsureLoaded
    | Loaded _
    | DeviceNotRemembered
    | Added _
    | Renamed _
    | WriteAnswerLost _ -> false

let initFor (device: UserId option) : Model = {
    Users = NotAsked
    ReadVersion = 0
    Device = device
    NewName = ""
    AddErrors = []
    Adding = None
    Rename = None
    AnswerMissing = false
    RereadFailed = false
    DeviceNotRemembered = false
}

/// Der Nutzer dieses Geräts, sofern die Liste geladen ist und ihn kennt.
let deviceUser (model: Model) : User option =
    match model.Users with
    | Success users -> users |> List.tryFind (fun user -> Some user.Id = model.Device)
    | _ -> None

/// Der Nutzer dieses Geräts und alle anderen, für die Rückfragen (ledger-p2hd0).
let questionUsers (model: Model) : QuestionUsers =
    let others, load =
        match model.Users with
        | Success users -> users |> List.filter (fun user -> Some user.Id <> model.Device), UsersReady
        | Failure _ -> [], UsersFailed
        | NotAsked
        | Loading -> [], UsersPending
    { Me = model.Device; Others = others; Load = load }

/// Fragt BB „Wer bist du?“? Erst mit geladener Liste (die Frage zeigt die Namen), dann ohne gemerkten Nutzer und bei
/// einer Id, die BB nicht kennt. Lässt sich die Liste nicht laden, bleibt BB lesbar.
let usersToChoose (model: Model) : User list option =
    match model.Users with
    | Success (_ :: _ as users) when (deviceUser model).IsNone -> Some users
    | _ -> None

let deviceNotRememberedText = "Dieser Browser speichert hier nichts. BudgetBuddy kann sich nicht merken, wer du bist."
let rereadFailedText = "Die Liste ließ sich nicht neu lesen und kann veraltet sein. Bitte die Seite neu laden."
let answerAndRereadMissingText = "Keine Antwort vom Server, und die Liste ließ sich nicht neu lesen. Bitte die Seite neu laden und prüfen."

/// Der gelbe Hinweis der Karte: der Ausgang ist offen oder die Liste kann veraltet sein.
let hintText (model: Model) : string option =
    match model.AnswerMissing, model.RereadFailed with
    | true, true -> Some answerAndRereadMissingText
    | true, false -> Some Persons.answerMissingText
    | false, true -> Some rereadFailedText
    | false, false -> None

/// Der Platz des Hinweises in der Karte.
let hintSlotId = "settings-users-hint"

let renameLabel (name: string) : string = $"{name} umbenennen"

/// Die Id des Felds „Neuer Nutzer“.
let newUserFieldId = "settings-user-new"

let private idText (UserId id) = string id

/// Die Id als Wert der Auswahl und als `data-user` an der Zeile.
let userKey (user: User) : string = idText user.Id

// ============================================
// Update
// ============================================

/// Die Aufrufe als Funktionswerte (Doktrin Punkt 1): `Components.Settings.State.livePorts` schließt `livePorts` an.
type UsersPorts = {
    LoadUsers: unit -> Async<Result<User list, string>>
    AddUser: string -> Async<Result<UserId, string list>>
    RenameUser: UserId -> string -> Async<Result<unit, string list>>
    /// Merkt den Nutzer auf diesem Gerät und lädt die Seite neu.
    RememberDevice: UserId -> unit
    /// Setzt den Fokus nach dem Umbenennen auf den Stift der Zeile, wenn er verloren ist.
    FocusRename: UserId -> unit
}

let livePorts: UsersPorts = {
    LoadUsers = fun () -> Client.Retry.reading (fun () -> Api.users.getUsers ()) ()
    AddUser = fun name -> async { return! Api.users.addUser name }
    RenameUser = fun userId name -> async { return! Api.users.renameUser userId name }
    RememberDevice = DeviceUser.rememberAndReload
    FocusRename =
        fun userId -> Persons.focusWhenLost $"[data-user='{idText userId}'] [data-testid='settings-user-rename']" None
}

/// Neu lesen mit der nächsten Nummer. Ältere Antworten gelten danach nicht mehr.
let private reload (ports: UsersPorts) (model: Model) : Model * Cmd<Msg> =
    let version = model.ReadVersion + 1
    // Ein Port wird schon beim Bauen des Cmd aufgerufen, das Async startet erst mit dem Cmd (wie `PersonsPorts`).
    let pending = ports.LoadUsers ()
    { model with ReadVersion = version },
    Cmd.OfAsync.either (fun () -> pending) () (fun result -> Loaded (version, result)) (fun ex -> Loaded (version, Error (Client.Retry.failureText ex)))

let private writeCmd (pending: Async<'r>) (answered: 'r -> Msg) (kind: WriteKind) : Cmd<Msg> =
    Cmd.OfAsync.either (fun () -> pending) () answered (fun _ -> WriteAnswerLost kind)

let private focusCmd (ports: UsersPorts) (rename: Rename option) : Cmd<Msg> =
    match rename with
    | Some r -> Cmd.ofEffect (fun _ -> ports.FocusRename r.UserId)
    | None -> Cmd.none

let private renameSaving (model: Model) = model.Rename |> Option.exists (fun r -> r.Saving)

let rec updateWith (ports: UsersPorts) (msg: Msg) (model: Model) : Model * Cmd<Msg> =
    let model = if isUserAction msg then { model with AnswerMissing = false; DeviceNotRemembered = false } else model
    match msg with
    // Der Start der App und das Öffnen der Einstellungen fragen beide: ein laufendes Lesen reicht.
    | Load when model.Users = Loading -> model, Cmd.none
    | Load ->
        let users =
            match model.Users with
            | Success _ -> model.Users
            | _ -> Loading
        reload ports { model with Users = users }

    | EnsureLoaded ->
        match model.Users with
        | Success _ -> model, Cmd.none
        | _ -> updateWith ports Load model

    | Loaded (version, _) when version <> model.ReadVersion -> model, Cmd.none
    | Loaded (_, Ok users) -> { model with Users = Success users; RereadFailed = false }, Cmd.none
    | Loaded (_, Error reason) ->
        match model.Users with
        | Success _ -> { model with RereadFailed = true }, Cmd.none
        | _ -> { model with Users = Failure reason }, Cmd.none

    | ChooseDeviceUser userId when model.Device = Some userId -> model, Cmd.none
    | ChooseDeviceUser userId -> model, Cmd.OfFunc.attempt ports.RememberDevice userId (fun _ -> DeviceNotRemembered)

    | DeviceNotRemembered -> { model with DeviceNotRemembered = true }, Cmd.none

    | NewNameTyped name -> { model with NewName = name; AddErrors = [] }, Cmd.none

    | Add when model.Adding.IsSome -> model, Cmd.none
    | Add ->
        { model with Adding = Some model.NewName; AddErrors = [] },
        writeCmd (ports.AddUser model.NewName) Added AddWrite

    // Wurde während des Anlegens weiter getippt, gilt die Antwort dem gesendeten Namen: das Feld bleibt, wie es ist.
    | Added result ->
        let unchanged = model.Adding = Some model.NewName
        match result with
        | Ok _ -> reload ports { model with Adding = None; NewName = (if unchanged then "" else model.NewName) }
        | Error errors -> { model with Adding = None; AddErrors = (if unchanged then errors else []) }, Cmd.none

    | StartRename _ when renameSaving model -> model, Cmd.none
    | StartRename userId ->
        match model.Users with
        | Success users ->
            match users |> List.tryFind (fun user -> user.Id = userId) with
            | Some user ->
                { model with Rename = Some { UserId = userId; Input = user.Name; Errors = []; Saving = false } }, Cmd.none
            | None -> model, Cmd.none
        | _ -> model, Cmd.none

    | RenameInputTyped _ when renameSaving model -> model, Cmd.none
    | RenameInputTyped input ->
        { model with Rename = model.Rename |> Option.map (fun r -> { r with Input = input; Errors = [] }) }, Cmd.none

    | SaveRename ->
        match model.Rename with
        | Some r when not r.Saving ->
            { model with Rename = Some { r with Saving = true; Errors = [] } },
            writeCmd (ports.RenameUser r.UserId r.Input) Renamed RenameWrite
        | _ -> model, Cmd.none

    | CancelRename when renameSaving model -> model, Cmd.none
    | CancelRename -> { model with Rename = None }, focusCmd ports model.Rename

    | Renamed (Ok ()) ->
        let closed, reloadCmd = reload ports { model with Rename = None }
        closed, Cmd.batch [ reloadCmd; focusCmd ports model.Rename ]
    | Renamed (Error errors) ->
        { model with Rename = model.Rename |> Option.map (fun r -> { r with Saving = false; Errors = errors }) }, Cmd.none

    // Es kann gespeichert sein, deshalb neu lesen; nur die Sperre dieses Schreibens wird frei.
    | WriteAnswerLost kind ->
        let released =
            match kind with
            | AddWrite -> { model with Adding = None }
            | RenameWrite -> { model with Rename = model.Rename |> Option.map (fun r -> { r with Saving = false }) }
        reload ports { released with AnswerMissing = true }
