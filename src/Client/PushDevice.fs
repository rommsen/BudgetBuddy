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

/// Das eingeschaltete Gerät, wie es sich der Browser merkt: mit welchem Abo und für welchen Nutzer.
type Remembered = { Endpoint: string; User: UserId }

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
    | Push (Granted, Some _), _ when server.Subscribed -> On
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
    { State = stateOf browser remembered server
      PublicKey = server.PublicKey
      Endpoint = (match browser with Push (_, Some device) -> Some device.Endpoint | _ -> None)
      Problem = server.Problem }

// ============================================
// Wege über Browser und Server
// ============================================

/// Der Browser als Funktionswerte. Keine wirft.
type BrowserPorts = {
    Read: unit -> Async<Browser>
    AskPermission: unit -> Async<Permission>
    /// Legt ein Abo für diesen öffentlichen Schlüssel an, ein altes bestellt es vorher ab. `None`: ging nicht.
    Subscribe: string -> Async<DeviceSubscription option>
    /// `false`: Das Abo besteht noch.
    Unsubscribe: unit -> Async<bool>
    Remembered: unit -> Remembered option
    Remember: Remembered option -> unit
}

/// Warum ein Aufruf nicht (sicher) gelang.
type Failure =
    | NotDone of reason: string
    | AnswerMissing
    /// Das Abo gibt es nicht mehr.
    | SubscriptionLost
    /// Am Gerät ausgeschaltet, aber der Server hat das Löschen nicht bestätigt.
    | OffWithoutServer

let permissionNeededText = "Ohne die Erlaubnis des Browsers kommen keine Nachrichten an. Bitte noch einmal einschalten."
let subscribeFailedText = "Der Browser konnte das Abo nicht anlegen. Bitte die Seite neu laden und noch einmal einschalten."
let unsubscribeFailedText = "Der Browser hat das Abo nicht gelöscht. Bitte noch einmal ausschalten."

/// Zieht nach, was `handOverOf` verlangt. Lehnt der Server ab, bleibt das Gemerkte und der nächste Start versucht es wieder.
let handOverWith (browser: BrowserPorts) (api: NotificationsApi) (user: UserId) : Async<unit> =
    let register (device: DeviceSubscription) =
        async {
            match! api.subscribeDevice device with
            | Ok _ -> browser.Remember (Some { Endpoint = device.Endpoint; User = user })
            | Error _ -> ()
        }
    async {
        match browser.Remembered () with
        | None -> ()
        | remembered ->
            let! current = browser.Read ()
            match handOverOf remembered user current with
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

/// Der Stand aus Browser und Server, nach dem Nachziehen. Wirft, wenn der Server nicht antwortet.
let loadWith (browser: BrowserPorts) (api: NotificationsApi) (user: UserId option) : Async<Result<Device, string>> =
    async {
        match user with
        | Some user -> do! handOverWith browser api user
        | None -> ()
        let! current = browser.Read ()
        let endpoint = match current with Push (_, Some device) -> Some device.Endpoint | _ -> None
        let! answer = api.getNotificationSettings endpoint
        return
            answer
            |> Result.map (fun server ->
                let device = deviceOf current (browser.Remembered ()).IsSome server
                // Nach einer verlorenen Antwort auf das Einschalten ist das Gerät an, ohne dass es sich das gemerkt hat.
                match device, user with
                | { State = On; Endpoint = Some endpoint }, Some user -> browser.Remember (Some { Endpoint = endpoint; User = user })
                | _ -> ()
                device)
    }

/// Schaltet dieses Gerät ein: Erlaubnis, neues Abo im Browser, dann der Server. Wirft, wenn der Server nicht antwortet.
let enableWith (browser: BrowserPorts) (api: NotificationsApi) (user: UserId option) (publicKey: string) : Async<Result<Device, Failure>> =
    async {
        match! browser.AskPermission () with
        | NotDecided -> return Error (NotDone permissionNeededText)
        | Denied ->
            let! device = loadWith browser api user
            return Result.mapError NotDone device
        | Granted ->
            match! browser.Subscribe publicKey with
            | None -> return Error (NotDone subscribeFailedText)
            | Some device ->
                match! api.subscribeDevice device with
                | Error reason ->
                    let! _ = browser.Unsubscribe ()
                    return Error (NotDone reason)
                | Ok server ->
                    user |> Option.iter (fun user -> browser.Remember (Some { Endpoint = device.Endpoint; User = user }))
                    return Ok (deviceOf (Push (Granted, Some device)) true server)
    }

/// Schaltet dieses Gerät aus, zuerst im Browser: Danach kommt hier nichts mehr an, auch wenn der Server nicht antwortet.
let disableWith (browser: BrowserPorts) (api: NotificationsApi) : Async<Result<Device, Failure>> =
    async {
        let! current = browser.Read ()
        let! gone = browser.Unsubscribe ()
        if not gone then
            return Error (NotDone unsubscribeFailedText)
        else
            browser.Remember None
            match current with
            | Push (permission, Some device) ->
                let! answer =
                    async {
                        try return! api.unsubscribeDevice device.Endpoint
                        with _ -> return Error ""
                    }
                return
                    answer
                    |> Result.map (deviceOf (Push (permission, None)) false)
                    |> Result.mapError (fun _ -> OffWithoutServer)
            | _ ->
                let! answer = api.getNotificationSettings None
                return answer |> Result.map (deviceOf current false) |> Result.mapError NotDone
    }

// ============================================
// Der Browser
// ============================================

/// Der Schlüssel im Gerätespeicher: Nutzer und Endpoint, getrennt durch ein Leerzeichen.
[<Literal>]
let private storageKey = "bb-push"

let encodeRemembered (remembered: Remembered) : string =
    let (UserId user) = remembered.User
    $"{user} {remembered.Endpoint}"

/// Das Gemerkte aus seinem Text, `None` ohne oder mit unlesbarem Wert.
let parseRemembered (stored: string option) : Remembered option =
    match stored |> Option.map (fun text -> text.Split ' ') with
    | Some [| user; endpoint |] when endpoint <> "" ->
        match Guid.TryParse user with
        | true, id -> Some { Endpoint = endpoint; User = UserId id }
        | false, _ -> None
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
                    let! old = currentSubscription worker
                    let! _ = unsubscribe old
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
