module Client.DesignSystem.BuddyFlight

// Buddys Flug (design-system-bf7ry, Styleguide §6): wann er startet. Den Flug selbst zeichnet `buddy/buddy-flug.mjs`,
// ein eigenes Modul samt Bildern, das erst beim Halten auf der Kachel oder vor dem Flug nach einem Deploy lädt. Bühne und
// Kachel stehen in `Navigation` (`buddyFlight`, Marke der Seitenleiste).
//
// Dazu Buddys Gesicht (design-system-de2yr): `showFace` bringt das zum Budgetstatus in die Kachel. Was dabei gilt,
// entscheidet `BuddyFace`, den Wechsel zeichnet `buddy/buddy-wechsel.mjs`, geladen vor dem ersten Wechsel.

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

/// Darf Buddy fliegen? Nur ab 1024 px (dort steht die Kachel), nie bei reduzierter Bewegung und nie während eines Flugs oder
/// Wechsels (`busy`).
let allowed (wide: bool) (reducedMotion: bool) (busy: bool) : bool = wide && not reducedMotion && not busy

/// Löst dieser Zeiger auf der Kachel das Halten aus? Nur die Maus, ein Finger tippt.
let holdStarts (pointerType: string) (allowed: bool) : bool = pointerType = "mouse" && allowed

/// Die Haltung `i` von 0 bis 24 des unruhigen Kopfs beim Halten: Maßstab und Drehung in Grad, wachsend.
let private tremblePose (i: int) =
    let k = (float i / 24.0) ** 2.0
    createObj [ "transform" ==> $"scale({1.0 + 0.2 * k}) rotate({(if i % 2 = 1 then 7.0 else -7.0) * k}deg)" ]

type private Drawer =
    abstract prepare: stage: HTMLElement -> JS.Promise<bool>
    abstract fly: stage: HTMLElement * tile: HTMLElement * route: string * face: obj -> JS.Promise<bool>

type private FaceTurner =
    abstract turn: stage: HTMLElement * tile: HTMLElement * from: string * into: string * paint: (unit -> unit) -> JS.Promise<unit>

/// Der Schlüssel des zuletzt gezeigten Gesichts im Gerätespeicher.
[<Literal>]
let private faceStorageKey = "bb-buddy-gesicht"

/// Sperrt der Browser den Speicher, zählt das wie der erste Besuch.
let private rememberedFace () : BuddyFace.Face option =
    try window.localStorage.getItem faceStorageKey |> Option.ofObj |> Option.bind BuddyFace.ofKey with _ -> None

let mutable private face : BuddyFace.State = BuddyFace.start (rememberedFace ())

/// Das Gesicht, mit dem die Kachel zuerst erscheint. Danach setzt `showFace` das Bild selbst.
let shownFace () : BuddyFace.Face = face.Shown

let private reducedMotion () : bool =
    let query: obj = window?matchMedia "(prefers-reduced-motion: reduce)"
    unbox<bool> query?matches

/// `allowed` mit dem Fenster, wie es gerade ist.
let allowedNow () : bool =
    allowed (Viewport.isInspectorPanelViewport ()) (reducedMotion ()) (face.Activity <> BuddyFace.Resting)

let private find (testId: string) : HTMLElement option =
    document.querySelector $"[data-testid=\"{testId}\"]" |> Option.ofObj |> Option.map (fun element -> element :?> HTMLElement)

let private isTurning () : bool = match face.Activity with BuddyFace.Turning _ -> true | _ -> false

/// Kann `flyBy` hier fliegen, sofort oder nach dem laufenden Wechsel des Gesichts?
let flyByPossible () : bool = allowedNow () || isTurning ()

/// Setzt das Bild der Kachel, falls es ein anderes ist.
let private paint (shown: BuddyFace.Face) =
    match find tileTestId |> Option.bind (fun tile -> tile.querySelector "img" |> Option.ofObj) with
    | None -> ()
    | Some image ->
        let small, large = BuddyFace.tileImages shown
        if image.getAttribute "src" <> small then
            image.setAttribute ("srcset", $"{small} 64w, {large} 128w")
            image.setAttribute ("src", small)

/// Bricht ein laufendes Halten ab.
let mutable private stopHolding : unit -> unit = ignore

let private animatedNow () : bool =
    Viewport.isInspectorPanelViewport () && not (reducedMotion ()) && (find tileTestId).IsSome

/// Übernimmt den nächsten Zustand: das gezeigte Gesicht steht in der Kachel und im Gerätespeicher, ein neuer Wechsel
/// startet. Während eines Wechsels trägt die Kachel schon das neue Bild, dann bleibt sie, wie sie ist.
let rec private apply (next: BuddyFace.State) : unit =
    let changed = next.Activity <> face.Activity
    face <- next
    match next.Activity with
    | BuddyFace.Turning _ when not changed -> ()
    | activity ->
        if next.Known then
            paint next.Shown
            try window.localStorage.setItem (faceStorageKey, BuddyFace.key next.Shown) with _ -> ()
        match activity with
        | BuddyFace.Turning target -> turn next.Shown target |> Async.StartImmediate
        | _ -> ()

and private turn (from: BuddyFace.Face) (target: BuddyFace.Face) : Async<unit> =
    async {
        stopHolding ()
        try
            match find stageTestId, find tileTestId with
            | Some stage, Some tile ->
                let! turner = importDynamic<FaceTurner> "./buddy/buddy-wechsel.mjs" |> Async.AwaitPromise
                do!
                    turner.turn (stage, tile, BuddyFace.key from, BuddyFace.key target, fun () -> paint target)
                    |> Async.AwaitPromise
            | _ -> ()
        with ex ->
            console.warn ("Buddys Gesicht wechselt ohne Animation:", ex)
        apply (BuddyFace.ended (animatedNow ()) face)
    }

/// Ein Status ist gelesen: Buddy zeigt das Gesicht dazu, in der Kachel mit einem Wechsel, im Flug mit einem Blinzeln.
let showFace (wanted: BuddyFace.Face) : unit = apply (BuddyFace.want (animatedNow ()) wanted face)

/// Was der Zeichner im Flug über das Gesicht wissen muss (`fly` in `buddy-flug.mjs`).
let private faceInFlight () : obj =
    createObj [
        "shown" ==> fun () -> BuddyFace.key face.Shown
        "wanted" ==> fun () -> face.Wanted |> Option.defaultValue face.Shown |> BuddyFace.key
        "swap" ==> fun (name: string) -> BuddyFace.ofKey name |> Option.iter (fun next -> apply (BuddyFace.swappedInFlight next face))
    ]

/// Lädt Zeichner und Bilder. `None`, wenn Buddy nicht fliegen kann (kein WebGL 2, Modul oder Bild nicht geladen).
let private prepare () : Async<(HTMLElement * Drawer) option> =
    async {
        try
            let! drawer = importDynamic<Drawer> "./buddy/buddy-flug.mjs" |> Async.AwaitPromise
            match find stageTestId with
            | None -> return None
            | Some stage ->
                let! ready = drawer.prepare stage |> Async.AwaitPromise
                return if ready then Some (stage, drawer) else None
        with ex ->
            console.warn ("Buddy fliegt nicht:", ex)
            return None
    }

/// Fliegt die Route ab `tile`. `true` nach der Landung, `false`, wenn Buddy nicht geflogen ist oder der Flug scheiterte.
let private fly (stage: HTMLElement) (drawer: Drawer) (tile: HTMLElement) (route: string) : Async<bool> =
    async {
        match (if allowedNow () then BuddyFace.takeOff face else None) with
        | None -> return false
        | Some flying ->
            face <- flying
            try
                try
                    return! drawer.fly (stage, tile, route, faceInFlight ()) |> Async.AwaitPromise
                with ex ->
                    console.warn ("Buddys Flug ist abgebrochen:", ex)
                    return false
            finally
                apply (BuddyFace.ended (animatedNow ()) face)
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
        stopHolding <- stop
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

/// Nach einem Deploy: Buddy fliegt einmal „Nah vorbei“, nach einem laufenden Wechsel des Gesichts. `true` nach der Landung.
let flyBy () : Async<bool> =
    async {
        if not (flyByPossible ()) then
            return false
        else
            match! prepare () with
            | None -> return false
            | Some (stage, drawer) ->
                do! Async.Sleep settleMs
                // Beim Laden wechselt oft auch das Gesicht: der Flug wartet das ab, sonst fiele er bis zum nächsten Laden aus.
                while isTurning () do
                    do! Async.Sleep 100
                match find tileTestId with
                | None -> return false
                | Some tile -> return! fly stage drawer tile "nah"
    }
