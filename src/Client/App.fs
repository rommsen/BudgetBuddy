module App

open Elmish
open Elmish.React
open Elmish.HMR
open Fable.Core.JsInterop
open Browser

// Import Tailwind CSS
Fable.Core.JsInterop.importSideEffects "./styles.css"

// Mirror the visual viewport into CSS vars (--vvh/--vv-top) so bottom sheets
// can stay above the mobile on-screen keyboard.
Client.DesignSystem.Viewport.start ()

// PWA kommt in den Vordergrund (ADR 0014, Frische-Kriterium, ledger-h4p6c): eine
// Elmish-Subscription statt eines direkten `dispatch`-Aufrufs aus App.fs, damit der
// Auslöser durch denselben `update` läuft wie jede andere Nachricht. `visibilityState`
// kommt dynamisch (`document?visibilityState`), wie das Projekt es schon für
// `visualViewport` in `Viewport.fs` macht (kein typisiertes Binding dafür in
// Fable.Browser.Dom).
let private visibilitySubscription (_model: State.Model) : Elmish.Sub<State.Msg> =
    [
        [ "ledger-visibilitychange" ],
        fun dispatch ->
            let handler =
                fun (_: Browser.Types.Event) ->
                    let state: string = document?visibilityState
                    if state = "visible" then
                        dispatch (State.VisibilityChanged (System.DateTime.Now, Client.BerlinDate.today ()))
                        // Installierte PWA übernimmt einen neuen Deploy (ADR 0057).
                        dispatch (State.PwaForegrounded (int64 (Fable.Core.JS.Constructors.Date.now ())))
            document.addEventListener ("visibilitychange", handler)
            { new System.IDisposable with
                member _.Dispose() = document.removeEventListener ("visibilitychange", handler) }
    ]

// Der Service Worker wird einmal beim Start registriert (Pwa.register); `onNeedRefresh`
// meldet einen wartenden neuen Worker als Nachricht, die Entscheidung trifft `update`
// (ADR 0057). Im Dev-Server (PWA aus) tut `registerSW` nichts.
let private pwaSubscription (_model: State.Model) : Elmish.Sub<State.Msg> =
    [
        [ "pwa-register" ],
        fun dispatch ->
            Pwa.register (fun () -> dispatch State.PwaUpdateWaiting)
            { new System.IDisposable with
                member _.Dispose() = () }
    ]

// Ein Tipp auf eine Nachricht bei offener App (ledger-fkbqw): der Service Worker bittet um die Seite.
let private notificationSubscription (_model: State.Model) : Elmish.Sub<State.Msg> =
    [
        [ "notification-tapped" ],
        fun dispatch ->
            let stop = Pwa.onOpenPage (State.NotificationTapped >> dispatch)
            { new System.IDisposable with
                member _.Dispose() = stop () }
    ]

// Buddys Gesicht (design-system-de2yr): liest nach, wenn das Fenster ab 1024 px den Kopf zeigt und wenn bei offener App ein
// neuer Monat beginnt. Eine Minute reicht als Takt, der Vordergrund liest ohnehin.
let private budgetFaceSubscription (_model: State.Model) : Elmish.Sub<State.Msg> =
    [
        [ "budget-face" ],
        fun dispatch ->
            let refresh () = dispatch (State.BudgetFaceMsg (BudgetFace.Refresh (System.DateTime.Now, Client.BerlinDate.today ())))
            let stopWatching = Client.DesignSystem.Viewport.onInspectorPanelChange refresh
            let mutable month = Client.BerlinDate.monthKey (Client.BerlinDate.today ())
            let tick () =
                match BudgetFace.newMonth month (Client.BerlinDate.today ()) with
                | Some current ->
                    month <- current
                    refresh ()
                | None -> ()
            let timer = window.setInterval (tick, 60000)
            { new System.IDisposable with
                member _.Dispose() =
                    window.clearInterval timer
                    stopWatching () }
    ]

// Wechselt ein anderer Tab den Nutzer dieses Geräts, lädt dieser neu (infrastructure-hndrc).
DeviceUser.reloadOnChangeElsewhere ()

// Zugang des Remoting-Wächters, nur mit gesetztem Schalter (scripts/remoting-roundtrip.test.mjs, infrastructure-r3k7w).
RemotingProbe.install ()

// Start the Elmish application
Program.mkProgram State.init State.update View.view
|> Program.withSubscription (fun model -> visibilitySubscription model @ pwaSubscription model @ notificationSubscription model @ budgetFaceSubscription model)
|> Program.withReactSynchronous "root"
|> Program.run
