/// Die Zurücktaste am Handy schließt die oberste offene Ebene (design-system-b4k7r, Styleguide §7.1): eine gemeinsame
/// Liste der offenen Sheets, Dialoge und Rückfragen, dazu unter 1024 px genau ein `CloseWatcher` des Browsers. Er
/// meldet Androids Zurücktaste und Zurück-Geste (und Esc, das niemand per `preventDefault` genommen hat), ohne den
/// Verlauf anzufassen.
module Client.DesignSystem.CloseRequests

open Feliz
open Fable.Core
open Fable.Core.JsInterop

type LayerKind =
    | Sheet
    | Dialog
    /// Liegt über jedem Sheet (`Modal` mit `AboveSheet`).
    | DialogAboveSheet
    /// Eine Rückfrage im Fluss eines offenen Sheets (`BottomSheet.confirmDanger`, `BottomSheet.confirm`).
    | Question

type Layer = {
    /// Steigt mit jedem Öffnen.
    Id: int
    Kind: LayerKind
    Close: unit -> unit
}

/// Die oberste Ebene: ein Dialog über dem Sheet vor allem anderen, sonst die zuletzt geöffnete.
let topmost (layers: Layer list) : Layer option =
    match layers |> List.sortByDescending (fun l -> l.Kind = DialogAboveSheet, l.Id) with
    | top :: _ -> Some top
    | [] -> None

/// Ist `id` der zuletzt geöffnete offene Dialog? Ihm gehört Esc (§7.8 Punkt 6).
let isTopmostDialog (id: int) (layers: Layer list) : bool =
    let isDialog (l: Layer) = l.Kind = Dialog || l.Kind = DialogAboveSheet
    layers |> List.exists (fun l -> l.Id = id && isDialog l)
    && not (layers |> List.exists (fun l -> l.Id > id && isDialog l))

/// Die Liste der offenen Ebenen mit höchstens einem Watcher. `watch` legt einen an und liefert, wie man ihn entfernt,
/// oder `None`, wenn der Browser keinen kennt.
///
/// Der Watcher gehört keiner einzelnen Ebene: wer oben liegt, entscheidet sich erst beim Druck. Mehrere Watcher ohne
/// Nutzeraktion dazwischen fasst der Browser zusammen, ein Druck schlösse dann mehrere Ebenen.
type Registry(belowLg: unit -> bool, watch: (unit -> unit) -> (unit -> unit) option) =
    let mutable layers: Layer list = []
    let mutable stopWatching: (unit -> unit) option = None

    member _.Layers = layers

    /// Zieht den Watcher nach: da, solange unter 1024 px eine Ebene offen ist.
    member this.Sync() =
        match stopWatching with
        | None when not layers.IsEmpty && belowLg () -> stopWatching <- watch this.Requested
        | Some stop when layers.IsEmpty || not (belowLg ()) ->
            stopWatching <- None
            stop ()
        | _ -> ()

    /// Der Browser meldet eine Schließen-Anforderung und hat den Watcher damit verbraucht. Bleibt eine Ebene offen,
    /// auch dieselbe, braucht der nächste Druck einen neuen.
    member this.Requested() =
        stopWatching <- None
        topmost layers |> Option.iter (fun layer -> layer.Close())
        this.Sync()

    member this.Open(layer: Layer) =
        layers <- layer :: layers
        this.Sync()

    member this.Remove(id: int) =
        layers <- layers |> List.filter (fun l -> l.Id <> id)
        this.Sync()

[<Emit("typeof CloseWatcher === 'function'")>]
let private hasCloseWatcher () : bool = jsNative

[<Emit("new CloseWatcher()")>]
let private newCloseWatcher () : obj = jsNative

let private registry =
    Registry(
        (fun () -> not (Viewport.isInspectorPanelViewport ())),
        fun onRequest ->
            if hasCloseWatcher () then
                let watcher = newCloseWatcher ()
                watcher?onclose <- fun (_: obj) -> onRequest ()
                Some(fun () -> watcher?destroy () |> ignore)
            else
                None
    )

let mutable private nextId = 0
let mutable private followsViewport = false

/// `isTopmostDialog` für die offenen Ebenen der App.
let ownsEscape (id: int) : bool = isTopmostDialog id registry.Layers

/// Meldet eine Ebene an, solange `isOpen` gilt, und liefert ihre Id. Die Id entsteht beim ersten Rendern als offen,
/// nicht im Effekt: React führt Effekte vom Kind zum Elternteil aus, gehen zwei verschachtelte Ebenen im selben Rendern
/// auf, bekäme sonst die innere die kleinere. Gerufen wird immer das neueste `onClose`.
let useLayer (kind: LayerKind) (isOpen: bool) (onClose: unit -> unit) : IRefValue<int> =
    let latest = React.useRef onClose
    latest.current <- onClose
    let wasOpen = React.useRef false
    let id = React.useRef 0
    if isOpen && not wasOpen.current then
        nextId <- nextId + 1
        id.current <- nextId
    wasOpen.current <- isOpen
    React.useEffect (
        (fun () ->
            if not isOpen then
                FsReact.createDisposable ignore
            else
                if not followsViewport then
                    followsViewport <- true
                    Viewport.onInspectorPanelChange registry.Sync |> ignore
                let opened = id.current
                registry.Open { Id = opened; Kind = kind; Close = fun () -> latest.current () }
                FsReact.createDisposable (fun () -> registry.Remove opened)),
        [| box isOpen |]
    )
    id

/// Steht eine Rückfrage in einem offenen Sheet oder Dialog? Ohne eine Hülle darüber (Karte in den Einstellungen) ist sie
/// keine Ebene, und in einem Sheet, das gerade ausfährt und seinen Inhalt noch hält, auch nicht mehr.
/// `lazy`, weil `createContext` unter .NET beim Laden des Moduls wirft (`DesignSystemStartupTests`).
let private insideOpenLayer: Lazy<ReactContext<bool>> = lazy (React.createContext false)

/// Der Inhalt eines Sheets oder Dialogs, `isOpen` sagt, ob es offen ist.
let content (isOpen: bool) (children: ReactElement list) : ReactElement =
    insideOpenLayer.Value.Provider (isOpen, React.Fragment children)

/// `useLayer` für eine Rückfrage im Inhalt (`content`): eine eigene Ebene, solange ihre Hülle offen ist.
let useQuestionLayer (onCancel: unit -> unit) : unit =
    useLayer Question (React.useContext insideOpenLayer.Value) onCancel |> ignore
