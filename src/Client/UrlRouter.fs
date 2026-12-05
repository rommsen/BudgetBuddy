/// Meldet Änderungen der URL an Elmish (infrastructure-v8f6m).
///
/// Ersetzt `React.router` aus Feliz.Router 4.0.0. Das Paket ist gegen Feliz 2 gebaut; seine
/// React-Komponente ruft `React.useCallbackRef`, `React.createDisposable` und `React.fragment` auf, die es
/// in Feliz 3 nicht mehr gibt. Fable 5 übersetzt diese Aufrufe ohne Fehler und ohne Warnung zu
/// `throw 1`, die App blieb leer. Die reinen Funktionen des Pakets (`Router.navigate`,
/// `Router.currentUrl`, `Router.urlSegments`, `Route.*`) hängen nicht an Feliz und bleiben in Gebrauch.
///
/// Verhalten wie `React.router` im Hash-Modus: hört auf `popstate` und das Ereignis, das
/// `Router.navigate` auslöst, und meldet beim Einhängen einmal die aktuelle URL.
module UrlRouter

open Browser.Dom
open Feliz
open Feliz.Router

[<ReactComponent>]
let UrlRouter (onUrlChanged: string list -> unit, children: ReactElement) =
    let latest = React.useRef onUrlChanged
    latest.current <- onUrlChanged
    React.useEffect (
        (fun () ->
            let onChange (_: Browser.Types.Event) =
                latest.current (Router.urlSegments window.location.hash RouteMode.Hash)
            window.addEventListener ("popstate", onChange)
            window.addEventListener (Router.customNavigationEvent, onChange)
            // Beim Einhängen einmal melden, wie `React.router` es tat.
            let ev = document.createEvent "CustomEvent"
            ev.initEvent (Router.customNavigationEvent, true, true)
            window.dispatchEvent ev |> ignore
            FsReact.createDisposable (fun () ->
                window.removeEventListener ("popstate", onChange)
                window.removeEventListener (Router.customNavigationEvent, onChange))),
        [||]
    )
    children
