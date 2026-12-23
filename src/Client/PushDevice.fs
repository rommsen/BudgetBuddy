/// Die Nachrichten auf diesem Gerät (ledger-fkbqw, ADR 0124): was Browser und Server zusammen ergeben, ein- und ausschalten,
/// und das Nachziehen, wenn der Browser das Abo ersetzt hat oder das Gerät einem anderen Nutzer gehört. Der Browser steckt
/// in `BrowserPorts`, der Server in `NotificationsApi`, die Wege sind damit unter .NET prüfbar.
module PushDevice

open System
open Fable.Core
open Fable.Core.JsInterop
open Shared.Domain
open Shared.Api

// ============================================
// Zustand
// ============================================

/// Was der Nutzer dem Browser für BB erlaubt hat.
type Permission =
    | NotDecided
    | Granted
    | Denied

type Browser =
    /// Dieser Browser kennt kein Web-Push (oder BB läuft ohne https).
    | NoPush
    | Push of Permission * DeviceSubscription option

/// Das eingeschaltete Gerät, wie es sich der Browser merkt: mit welchem Abo, für welchen Nutzer und mit welchen Nachrichten.
type Remembered = { Endpoint: string; User: UserId; Notices: DeviceNotices }

/// Einer der zwei Schalter der Karte.
[<RequireQualifiedAccess>]
type Notice =
    | Questions
    | BankLoss

let isOn (notice: Notice) (notices: DeviceNotices) : bool =
    match notice with
    | Notice.Questions -> notices.Questions
    | Notice.BankLoss -> notices.BankLoss

/// Schaltet nur diese Nachricht, die andere bleibt.
let switched (notice: Notice) (enabled: bool) (notices: DeviceNotices) : DeviceNotices =
    match notice with
    | Notice.Questions -> { notices with Questions = enabled }
    | Notice.BankLoss -> { notices with BankLoss = enabled }

type DeviceState =
    | Unsupported
    /// Der Server sendet nichts (keine Adresse).
    | NotConfigured
    | Blocked
    | On
    /// Eingeschaltet, aber Browser oder Server kennen das Abo nicht mehr.
    | Lost
    | Off

/// Der Stand dieses Geräts.
type Device = {
    State: DeviceState
    /// Was hier ankommt. Alles aus, solange der Zustand nicht `On` ist.
    Notices: DeviceNotices
    BankLossOffered: bool
    /// Mit diesem Schlüssel legt der Browser das Abo an.
    PublicKey: string option
    /// Das Abo im Browser.
    Endpoint: string option
    Problem: string option
}

/// „An“ nur mit Erlaubnis, einem Abo im Browser und der Bestätigung des Servers für genau dieses Abo. `remembered`: das Gerät
/// war eingeschaltet.
let stateOf (browser: Browser) (remembered: bool) (server: NotificationSettings) : DeviceState =
    match browser, server.PublicKey with
    | NoPush, _ -> Unsupported
    | Push _, None -> NotConfigured
    | Push (Denied, _), _ -> Blocked
    | Push (Granted, Some _), _ when DeviceNotices.any server.Notices -> On
    | Push _, _ -> if remembered then Lost else Off

/// Was beim Start der App nachzuziehen ist.
type HandOver =
    | Nothing
    /// Der Browser hat das Abo ersetzt, oder das Gerät gehört jetzt einem anderen Nutzer.
    | Register of DeviceSubscription
    /// Der Browser hat das Abo verworfen, die Erlaubnis steht noch.
    | SubscribeAgain

/// Nur für ein eingeschaltetes Gerät. Steht das gemerkte Abo noch da und gehört es demselben Nutzer, gibt es nichts zu tun: Kennt
/// der Server es nicht mehr, ist es verloren.
let handOverOf (remembered: Remembered option) (user: UserId) (browser: Browser) : HandOver =
    match remembered, browser with
    | Some known, Push (Granted, Some device) when known.Endpoint <> device.Endpoint || known.User <> user -> Register device
    | Some _, Push (Granted, None) -> SubscribeAgain
    | _ -> Nothing

let private deviceOf (browser: Browser) (remembered: bool) (server: NotificationSettings) : Device =
    let state = stateOf browser remembered server
    { State = state
      Notices = if state = On then server.Notices else DeviceNotices.none
      BankLossOffered = server.BankLossOffered
      PublicKey = server.PublicKey
      Endpoint = (match browser with Push (_, Some device) -> Some device.Endpoint | _ -> None)
      Problem = server.Problem }

// ============================================
// Wege über Browser und Server
// ============================================

/// Lässt Wege nacheinander laufen. Das Nachziehen beim Start und die Karte in den Einstellungen legten sonst beide ein Abo an,
/// und das zweite machte das erste ungültig.
type Turns () =
    let waiting = System.Collections.Generic.Queue<unit -> unit> ()
    let mutable busy = false
    member _.Next (work: Async<'T>) : Async<'T> =
        async {
            if busy then
                do! Async.FromContinuations (fun (go, _, _) -> waiting.Enqueue go)
            else
                busy <- true
            try
                return! work
            finally
                if waiting.Count > 0 then waiting.Dequeue () () else busy <- false
        }

/// Der Browser als Funktionswerte. Keine wirft.
type BrowserPorts = {
    Read: unit -> Async<Browser>
    AskPermission: unit -> Async<Permission>
    /// Legt ein Abo für diesen öffentlichen Schlüssel an; ein vorhandenes kommt unverändert zurück. `None`: ging nicht.
    Subscribe: string -> Async<DeviceSubscription option>
    /// `false`: Das Abo besteht noch. Ohne Abo `true`.
    Unsubscribe: unit -> Async<bool>
    Remembered: unit -> Remembered option
    Remember: Remembered option -> unit
    /// Reihenfolge der Wege, die ein Abo anlegen oder melden. Das Ausschalten wartet nicht darauf.
    Turns: Turns
}

/// Warum ein Aufruf nicht (sicher) gelang.
type Failure =
    | NotDone of reason: string
    /// Die Frage des Browsers ist unbeantwortet geschlossen.
    | PermissionOpen
    | AnswerMissing
    /// Das Abo gibt es nicht mehr.
    | SubscriptionLost
    /// Am Gerät ausgeschaltet, aber der Server hat das Löschen nicht bestätigt.
    | OffWithoutServer

let permissionNeededText = "Ohne die Erlaubnis des Browsers kommen keine Nachrichten an. Bitte noch einmal einschalten."
let subscribeFailedText = "Der Browser konnte das Abo nicht anlegen. Bitte die Seite neu laden und noch einmal einschalten."
let unsubscribeFailedText = "Der Browser hat das Abo nicht gelöscht. Bitte noch einmal ausschalten."

/// Merkt sich das Gerät, wenn das Abo noch im Browser steht. Hat der Nutzer ausgeschaltet, während die Antwort des Servers
/// unterwegs war, schaltete der nächste Start es sonst wieder ein.
let private rememberCurrent (browser: BrowserPorts) (endpoint: string) (user: UserId) (notices: DeviceNotices) : Async<unit> =
    async {
        match! browser.Read () with
        | Push (Granted, Some device) when device.Endpoint = endpoint -> browser.Remember (Some { Endpoint = endpoint; User = user; Notices = notices })
        | _ -> ()
    }

let private handOver (browser: BrowserPorts) (api: NotificationsApi) (user: UserId) : Async<unit> =
    async {
        match browser.Remembered () with
        | None -> ()
        | Some known ->
            let register (device: DeviceSubscription) =
                async {
                    match! api.subscribeDevice device known.Notices with
                    | Ok server when DeviceNotices.any server.Notices -> do! rememberCurrent browser device.Endpoint user server.Notices
                    // Für ihn bleibt nichts eingeschaltet, der Server hat das Abo gelöscht.
                    | Ok _ ->
                        let! _ = browser.Unsubscribe ()
                        browser.Remember None
                    | Error _ -> ()
                }
            let! current = browser.Read ()
            match handOverOf (Some known) user current with
            | Nothing -> ()
            | Register device -> do! register device
            | SubscribeAgain ->
                match! api.getNotificationSettings None with
                | Ok { PublicKey = Some key } ->
                    let! device = browser.Subscribe key
                    match device with
                    | Some device -> do! register device
                    | None -> ()
                | _ -> ()
    }

/// Zieht nach, was `handOverOf` verlangt. Lehnt der Server ab, bleibt das Gemerkte und der nächste Start versucht es wieder.
let handOverWith (browser: BrowserPorts) (api: NotificationsApi) (user: UserId) : Async<unit> =
    browser.Turns.Next (handOver browser api user)

let private load (browser: BrowserPorts) (api: NotificationsApi) (user: UserId option) : Async<Result<Device, string>> =
    async {
        match user with
        | Some user -> do! handOver browser api user
        | None -> ()
        let! current = browser.Read ()
        let endpoint = match current with Push (_, Some device) -> Some device.Endpoint | _ -> None
        match! api.getNotificationSettings endpoint with
        | Error reason -> return Error reason
        | Ok server ->
            let device = deviceOf current (browser.Remembered ()).IsSome server
            // Nach einer verlorenen Antwort auf das Einschalten ist das Gerät an, ohne dass es sich das gemerkt hat.
            match device, user with
            | { State = On; Endpoint = Some endpoint }, Some user -> do! rememberCurrent browser endpoint user device.Notices
            | _ -> ()
            return Ok device
    }

/// Der Stand aus Browser und Server, nach dem Nachziehen. Wirft, wenn der Server nicht antwortet.
let loadWith (browser: BrowserPorts) (api: NotificationsApi) (user: UserId option) : Async<Result<Device, string>> =
    browser.Turns.Next (load browser api user)

/// Ein neues Abo im Browser, dann der Server. Ein altes bestellt es zuerst ab: Es kann beim Push-Dienst schon tot sein, und der
/// Browser gäbe es sonst wieder heraus.
let private subscribeAnew
    (browser: BrowserPorts)
    (api: NotificationsApi)
    (user: UserId option)
    (publicKey: string)
    (notices: DeviceNotices)
    : Async<Result<Device, Failure>> =
    async {
        let! gone = browser.Unsubscribe ()
        let! subscribed = if gone then browser.Subscribe publicKey else async.Return None
        match subscribed with
        | None -> return Error (NotDone subscribeFailedText)
        | Some device ->
            match! api.subscribeDevice device notices with
            | Error reason ->
                let! _ = browser.Unsubscribe ()
                return Error (NotDone reason)
            | Ok server ->
                user |> Option.iter (fun user -> browser.Remember (Some { Endpoint = device.Endpoint; User = user; Notices = server.Notices }))
                return Ok (deviceOf (Push (Granted, Some device)) true server)
    }

/// Schaltet dieses Gerät ganz aus, zuerst im Browser: Danach kommt hier nichts mehr an, auch wenn der Server nicht antwortet.
let private disableDevice (browser: BrowserPorts) (api: NotificationsApi) : Async<Result<Device, Failure>> =
    async {
        let! current = browser.Read ()
        let! gone = browser.Unsubscribe ()
        if not gone then
            return Error (NotDone unsubscribeFailedText)
        else
            browser.Remember None
            let without, request =
                match current with
                | Push (permission, Some device) -> Push (permission, None), api.unsubscribeDevice device.Endpoint
                | _ -> current, api.getNotificationSettings None
            let! answer =
                async {
                    try return! request
                    with _ -> return Error ""
                }
            return answer |> Result.map (deviceOf without false) |> Result.mapError (fun _ -> OffWithoutServer)
    }

/// Schaltet an einem Abo, das der Server kennt, nur `notice` um. Gelesen wird vorher neu: Die andere Nachricht bleibt, wie sie
/// beim Server steht, und ein dort gelöschtes Abo meldet sich nicht wieder an. `otherwise` läuft, wenn es keines gibt.
let private changeKnown
    (browser: BrowserPorts)
    (api: NotificationsApi)
    (user: UserId option)
    (notice: Notice)
    (enabled: bool)
    (otherwise: unit -> Async<Result<Device, Failure>>)
    : Async<Result<Device, Failure>> =
    async {
        match! browser.Read () with
        | Push (_, Some device) as current ->
            match! api.getNotificationSettings (Some device.Endpoint) with
            | Error reason -> return Error (NotDone reason)
            | Ok known when DeviceNotices.any known.Notices ->
                let next = switched notice enabled known.Notices
                if not (DeviceNotices.any next) then
                    // Die Karte zeigte einen alten Stand, beim Server war nur noch diese Nachricht an.
                    return! disableDevice browser api
                else
                    match! api.subscribeDevice device next with
                    | Error reason -> return Error (NotDone reason)
                    | Ok server ->
                        match user with
                        | Some user when DeviceNotices.any server.Notices -> do! rememberCurrent browser device.Endpoint user server.Notices
                        | _ -> ()
                        return Ok (deviceOf current true server)
            | Ok _ -> return! otherwise ()
        | _ -> return! otherwise ()
    }

/// Schaltet eine Nachricht auf diesem Gerät ein, ohne Abo mit einem neuen. Die Erlaubnis fragt es sofort, der Browser verlangt
/// dafür den Tipp des Nutzers. Wirft, wenn der Server nicht antwortet.
let enableWith
    (browser: BrowserPorts)
    (api: NotificationsApi)
    (user: UserId option)
    (publicKey: string)
    (notice: Notice)
    : Async<Result<Device, Failure>> =
    async {
        match! browser.AskPermission () with
        | NotDecided -> return Error PermissionOpen
        | Denied ->
            let! device = loadWith browser api user
            return Result.mapError NotDone device
        | Granted ->
            let anew () = subscribeAnew browser api user publicKey (switched notice true DeviceNotices.none)
            return! browser.Turns.Next (changeKnown browser api user notice true anew)
    }

/// Schaltet eine Nachricht aus. `shown` ist, was die Karte gerade zeigt: Bleibt danach nichts an, geht das ganze Abo. Sonst
/// ändert nur der Server etwas; antwortet er nicht, wirft es.
let disableWith
    (browser: BrowserPorts)
    (api: NotificationsApi)
    (user: UserId option)
    (shown: DeviceNotices)
    (notice: Notice)
    : Async<Result<Device, Failure>> =
    if DeviceNotices.any (switched notice false shown) then
        let reread () =
            async {
                let! device = load browser api user
                return Result.mapError NotDone device
            }
        browser.Turns.Next (changeKnown browser api user notice false reread)
    else
        disableDevice browser api

// ============================================
// Der Browser
// ============================================

/// Der Schlüssel im Gerätespeicher: Nutzer, Endpoint und Nachrichten, getrennt durch Leerzeichen.
[<Literal>]
let private storageKey = "bb-push"

let encodeRemembered (remembered: Remembered) : string =
    let (UserId user) = remembered.User
    let notices =
        match remembered.Notices with
        | { Questions = true; BankLoss = true } -> "fragen+bank"
        | { BankLoss = true } -> "bank"
        | _ -> "fragen"
    $"{user} {remembered.Endpoint} {notices}"

/// Das Gemerkte aus seinem Text, `None` ohne oder mit unlesbarem Wert. Ohne Nachrichten stammt es von vor
/// banking-import-r9tfx, damals gab es nur Fragen.
let parseRemembered (stored: string option) : Remembered option =
    let known (user: string) (endpoint: string) (notices: DeviceNotices) =
        match Guid.TryParse user with
        | true, id when endpoint <> "" -> Some { Endpoint = endpoint; User = UserId id; Notices = notices }
        | _ -> None
    match stored |> Option.map (fun text -> text.Split ' ') with
    | Some [| user; endpoint |]
    | Some [| user; endpoint; "fragen" |] -> known user endpoint { Questions = true; BankLoss = false }
    | Some [| user; endpoint; "bank" |] -> known user endpoint { Questions = false; BankLoss = true }
    | Some [| user; endpoint; "fragen+bank" |] -> known user endpoint { Questions = true; BankLoss = true }
    | _ -> None

/// So lange wartet das Einschalten auf den Service Worker. Mit dem Dev-Server gibt es keinen.
[<Literal>]
let private workerWaitMs = 10000

[<Emit("('serviceWorker' in navigator) && ('PushManager' in window) && ('Notification' in window)")>]
let private hasPush () : bool = jsNative

[<Emit("navigator.serviceWorker.getRegistration()")>]
let private registration () : JS.Promise<obj> = jsNative

[<Emit("Promise.race([navigator.serviceWorker.ready, new Promise((r) => setTimeout(() => r(null), $0))])")>]
let private readyRegistration (waitMs: int) : JS.Promise<obj> = jsNative

[<Emit("Notification.permission")>]
let private permissionText () : string = jsNative

[<Emit("Notification.requestPermission()")>]
let private requestPermission () : JS.Promise<string> = jsNative

let private permissionOf (text: string) : Permission =
    match text with
    | "granted" -> Granted
    | "denied" -> Denied
    | _ -> NotDecided

let private subscriptionOf (subscription: obj) : DeviceSubscription =
    let json: obj = subscription?toJSON ()
    { Endpoint = json?endpoint; P256dh = json?keys?p256dh; Auth = json?keys?auth }

/// Das Abo im Browser, `null` ohne.
let private currentSubscription (worker: obj) : Async<obj> =
    async {
        if isNull worker then return null
        else
            let current: JS.Promise<obj> = worker?pushManager?getSubscription ()
            return! Async.AwaitPromise current
    }

let private unsubscribe (subscription: obj) : Async<bool> =
    async {
        if isNull subscription then return true
        else
            let gone: JS.Promise<bool> = subscription?unsubscribe ()
            return! Async.AwaitPromise gone
    }

let liveBrowser : BrowserPorts = {
    Read =
        fun () -> async {
            if not (hasPush ()) then return NoPush
            else
                let permission = permissionOf (permissionText ())
                try
                    let! worker = registration () |> Async.AwaitPromise
                    let! current = currentSubscription worker
                    return Push (permission, (if isNull current then None else Some (subscriptionOf current)))
                with _ -> return Push (permission, None)
        }
    AskPermission =
        fun () -> async {
            try
                let! answer = requestPermission () |> Async.AwaitPromise
                return permissionOf answer
            with _ -> return NotDecided
        }
    Subscribe =
        fun publicKey -> async {
            try
                let! worker = readyRegistration workerWaitMs |> Async.AwaitPromise
                if isNull worker then return None
                else
                    let options = createObj [ "userVisibleOnly" ==> true; "applicationServerKey" ==> publicKey ]
                    let pending: JS.Promise<obj> = worker?pushManager?subscribe (options)
                    let! subscribed = Async.AwaitPromise pending
                    return Some (subscriptionOf subscribed)
            with _ -> return None
        }
    Unsubscribe =
        fun () -> async {
            try
                let! worker = registration () |> Async.AwaitPromise
                let! current = currentSubscription worker
                return! unsubscribe current
            with _ -> return false
        }
    Remembered =
        fun () ->
            try Browser.Dom.window.localStorage.getItem storageKey |> Option.ofObj |> parseRemembered
            with _ -> None
    // Ein gesperrter Speicher kostet nur das Nachziehen beim Start.
    Remember =
        fun remembered ->
            try
                match remembered with
                | Some known -> Browser.Dom.window.localStorage.setItem (storageKey, encodeRemembered known)
                | None -> Browser.Dom.window.localStorage.removeItem storageKey
            with _ -> ()
    Turns = Turns ()
}

/// Das Nachziehen beim Start der App. Scheitert es, bleibt alles wie es ist.
let handOverAtStart () : Async<unit> =
    async {
        match DeviceUser.read () with
        | None -> ()
        | Some user ->
            try do! handOverWith liveBrowser Api.notifications user
            with _ -> ()
    }
