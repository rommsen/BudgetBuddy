module Client.DesignSystem.BuddyFlight

// Buddys Flug (design-system-bf7ry, Styleguide §6): wann er startet. Den Flug selbst zeichnet `buddy/buddy-flug.mjs`,
// ein eigenes Modul samt Bildern, das erst beim Halten auf der Kachel oder vor dem Flug nach einem Deploy lädt. Bühne und
// Kachel stehen in `Navigation` (`buddyFlight`, Marke der Seitenleiste).

open Fable.Core
open Fable.Core.JsInterop
open Browser.Dom
open Browser.Types

/// `data-testid` der Bühne.
[<Literal>]
let stageTestId = "buddy-buehne"

/// `data-testid` der Kachel in der Seitenleiste, aus der Buddy startet.
[<Literal>]
let tileTestId = "buddy-kachel"

/// So lange ruht der Zeiger auf der Kachel, bis Buddy startet.
[<Literal>]
let holdMs = 1000

/// Pause vor dem Flug nach einem Deploy, damit die Seite erst steht.
[<Literal>]
let private settleMs = 800

/// Darf Buddy fliegen? Nur ab 1024 px (dort steht die Kachel), nie bei reduzierter Bewegung und nie zweimal zugleich.
let allowed (wide: bool) (reducedMotion: bool) (flying: bool) : bool = wide && not reducedMotion && not flying

/// Löst dieser Zeiger auf der Kachel das Halten aus? Nur die Maus, ein Finger tippt.
let holdStarts (pointerType: string) (allowed: bool) : bool = pointerType = "mouse" && allowed

/// Die Haltung `i` von 0 bis 24 des unruhigen Kopfs beim Halten: Maßstab und Drehung in Grad, wachsend.
let private tremblePose (i: int) =
    let k = (float i / 24.0) ** 2.0
    createObj [ "transform" ==> $"scale({1.0 + 0.2 * k}) rotate({(if i % 2 = 1 then 7.0 else -7.0) * k}deg)" ]

type private Drawer =
    abstract prepare: stage: HTMLElement -> JS.Promise<bool>
    abstract fly: stage: HTMLElement * tile: HTMLElement * route: string -> JS.Promise<bool>

let mutable private flying = false

/// `allowed` mit dem Fenster, wie es gerade ist.
let allowedNow () : bool =
    let reduced: obj = window?matchMedia "(prefers-reduced-motion: reduce)"
    allowed (Viewport.isInspectorPanelViewport ()) (unbox<bool> reduced?matches) flying

/// Lädt Zeichner und Bilder. `None`, wenn Buddy nicht fliegen kann (kein WebGL 2, Modul oder Bild nicht geladen).
let private prepare () : Async<(HTMLElement * Drawer) option> =
    async {
        try
            let! drawer = importDynamic<Drawer> "./buddy/buddy-flug.mjs" |> Async.AwaitPromise
            let stage = document.querySelector $"[data-testid=\"{stageTestId}\"]" :?> HTMLElement
            let! ready = drawer.prepare stage |> Async.AwaitPromise
            return if ready then Some (stage, drawer) else None
        with ex ->
            console.warn ("Buddy fliegt nicht:", ex)
            return None
    }

/// Fliegt die Route ab `tile`. `true` nach der Landung, `false`, wenn Buddy nicht geflogen ist oder der Flug scheiterte.
let private fly (stage: HTMLElement) (drawer: Drawer) (tile: HTMLElement) (route: string) : Async<bool> =
    async {
        if not (allowedNow ()) then
            return false
        else
            flying <- true
            try
                try
                    return! drawer.fly (stage, tile, route) |> Async.AwaitPromise
                with ex ->
                    console.warn ("Buddys Flug ist abgebrochen:", ex)
                    return false
            finally
                flying <- false
    }

/// Der Zeiger ruht auf der Kachel: Der Kopf wird unruhig, nach `holdMs` fliegt Buddy die „Runde“. Gibt den Abbruch zurück
/// (Zeiger weg oder Klick); nach dem Start bewirkt er nichts mehr. `None`, wenn hier nichts startet.
let hold (pointerType: string) (tile: HTMLElement) : (unit -> unit) option =
    if not (holdStarts pointerType (allowedNow ())) then
        None
    else
        let tremble: obj =
            tile?animate (Array.init 25 tremblePose, createObj [ "duration" ==> holdMs; "fill" ==> "forwards" ])
        let holding = ref true
        let stop () =
            holding.Value <- false
            tremble?cancel () |> ignore
        async {
            let! preparing = prepare () |> Async.StartChild
            do! Async.Sleep holdMs
            let! ready = preparing
            if holding.Value then
                stop ()
                match ready with
                | Some (stage, drawer) -> do! fly stage drawer tile "runde" |> Async.Ignore
                | None -> ()
        }
        |> Async.StartImmediate
        Some stop

/// Nach einem Deploy: Buddy fliegt einmal „Nah vorbei“. `true` nach der Landung.
let flyBy () : Async<bool> =
    async {
        if not (allowedNow ()) then
            return false
        else
            match! prepare () with
            | None -> return false
            | Some (stage, drawer) ->
                do! Async.Sleep settleMs
                match document.querySelector $"[data-testid=\"{tileTestId}\"]" |> Option.ofObj with
                | None -> return false
                | Some tile -> return! fly stage drawer (tile :?> HTMLElement) "nah"
    }
