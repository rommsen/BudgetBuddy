module Client.DesignSystem.BuddyFlight

// Buddys Flug (design-system-bf7ry, Styleguide §6): wann er startet. Den Flug selbst zeichnet `buddy/buddy-flug.mjs`,
// ein eigenes Modul samt Bildern, das erst beim Halten auf dem Kopf oder vor dem Flug nach einem Deploy lädt. Bühne und
// Köpfe stehen in `Navigation`: `buddyFlight`, die Kachel der Seitenleiste und der freigestellte Kopf in Leiste und Rail
// (design-system-jynde). Alle drei sind zugleich im Dokument, höchstens einer ist zu sehen. Flug und Wechsel starten von
// diesem, das Bild tauschen alle.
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

/// `data-testid` eines Kopfs in der Navigation, aus dem Buddy startet: Kachel der Seitenleiste, Kopf in Leiste und Rail.
[<Literal>]
let tileTestId = "buddy-kachel"

/// Attribut am Kopf ohne Grund (Leiste und Rail).
[<Literal>]
let freeHeadAttribute = "data-frei"

/// So lange ruht die Maus auf dem Kopf oder hält der Finger, bis Buddy startet.
[<Literal>]
let holdMs = 1000

/// Erst nach dieser Zeit unter dem Finger lädt der Zeichner. Ein kurzer Tipp auf „Übersicht“ lädt nichts.
[<Literal>]
let private pressLoadsAfterMs = 200

/// So weit (px) darf der Finger beim Halten wandern.
[<Literal>]
let private pullLimit = 10.0

/// Pause vor dem Flug nach einem Deploy, damit die Seite erst steht.
[<Literal>]
let private settleMs = 800

/// Darf Buddy fliegen? Nur, wenn ein Kopf zu sehen ist, nie bei reduzierter Bewegung und nie während eines Flugs oder Wechsels
/// (`busy`).
let allowed (headShown: bool) (reducedMotion: bool) (busy: bool) : bool = headShown && not reducedMotion && not busy

/// Womit das Halten beginnt.
type Trigger =
    /// Der Zeiger ruht auf dem Kopf.
    | Rests
    /// Der Zeiger setzt auf dem Ort „Übersicht“ auf.
    | Presses

/// Beginnt hier das Halten? Die Maus ruht, Finger und Stift setzen auf.
let holdStarts (pointerType: string) (trigger: Trigger) (allowed: bool) : bool =
    allowed && (pointerType = "mouse") = (trigger = Rests)

/// Hat sich der Finger beim Halten zu weit von `start` entfernt?
let pulledAway (startX: float, startY: float) (x: float, y: float) : bool =
    (x - startX) ** 2.0 + (y - startY) ** 2.0 > pullLimit ** 2.0

/// Führt der Klick zum Ziel? Nicht, wenn er das Loslassen nach dem Start eines Flugs ist. `detail` ist 0 bei einer Taste, die
/// nie gehalten hat.
let clickNavigates (startedFlight: bool) (detail: float) : bool = not startedFlight || detail = 0.0

/// Die Haltung `i` von 0 bis 24 des unruhigen Kopfs beim Halten: Maßstab und Drehung in Grad, wachsend. Unter dem Finger weicht
/// er dabei aus, sonst verdeckt ihn der Daumen: in der Leiste unten nach oben, in der Rail (`atTop`) nach rechts, dort ist
/// über ihm kein Platz.
let private tremblePose (trigger: Trigger) (atTop: bool) (i: int) =
    let u = float i / 24.0
    let k = u ** 2.0
    let turn = (if i % 2 = 1 then 7.0 else -7.0) * k
    match trigger with
    | Rests -> createObj [ "transform" ==> $"scale({1.0 + 0.2 * k}) rotate({turn}deg)" ]
    | Presses ->
        let up = System.Math.Sin (System.Math.PI * min 1.0 (u * 1.02))
        let x, y = if atTop then 48.0 * up, 0.0 else 0.0, -34.0 * up
        createObj [ "transform" ==> $"translate({x}px,{y}px) scale({1.0 + 0.5 * up}) rotate({turn}deg)" ]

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

/// Das Gesicht, mit dem ein Kopf zuerst erscheint, auch die Leiste am Handy, wenn sie zurückkommt. Danach setzt `showFace` das Bild selbst.
let shownFace () : BuddyFace.Face = face.Shown

let private reducedMotion () : bool =
    let query: obj = window?matchMedia "(prefers-reduced-motion: reduce)"
    unbox<bool> query?matches

let private find (testId: string) : HTMLElement option =
    document.querySelector $"[data-testid=\"{testId}\"]" |> Option.ofObj |> Option.map (fun element -> element :?> HTMLElement)

/// Alle Köpfe im Dokument.
let private tiles () : HTMLElement list =
    let found = document.querySelectorAll $"[data-testid=\"{tileTestId}\"]"
    [ for i in 0 .. found.length - 1 -> found.[i] :?> HTMLElement ]

let private isShown (tile: HTMLElement) : bool = unbox<int> (tile?getClientRects ())?length > 0

/// Der Kopf, der gerade zu sehen ist. `None`, wenn die Leiste am Handy ausgeblendet ist oder die Seite keine Navigation hat.
let private shownTile () : HTMLElement option =
    tiles () |> List.tryFind isShown

/// Darf der Kopf den Wechsel zeigen? Wie beim Flug, nur ohne die Sperre.
let private animatedNow () : bool = allowed (shownTile ()).IsSome (reducedMotion ()) false

/// `allowed` mit dem Fenster, wie es gerade ist.
let allowedNow () : bool = allowed (shownTile ()).IsSome (reducedMotion ()) (face.Activity <> BuddyFace.Resting)

let private isTurning () : bool = match face.Activity with BuddyFace.Turning _ -> true | _ -> false

/// Kann `flyBy` hier fliegen, sofort oder nach dem laufenden Wechsel des Gesichts?
let flyByPossible () : bool = allowedNow () || isTurning ()

/// Setzt das Bild aller Köpfe, wo es ein anderes ist.
let private paint (shown: BuddyFace.Face) =
    for tile in tiles () do
        match tile.querySelector "img" |> Option.ofObj with
        | None -> ()
        | Some image when tile.hasAttribute freeHeadAttribute ->
            if image.getAttribute "src" <> BuddyFace.freeImage shown then image.setAttribute ("src", BuddyFace.freeImage shown)
        | Some image ->
            let small, large = BuddyFace.tileImages shown
            if image.getAttribute "src" <> small then
                image.setAttribute ("srcset", $"{small} 64w, {large} 128w")
                image.setAttribute ("src", small)

/// Bricht ein laufendes Halten ab.
let mutable private stopHolding : unit -> unit = ignore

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
            match find stageTestId, shownTile () with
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
        "swap" ==> fun () -> apply (BuddyFace.swappedInFlight face)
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

/// Fliegt die Route ab dem sichtbaren Kopf. `true` nach der Landung, `false`, wenn Buddy nicht geflogen ist, der Flug
/// scheiterte oder der Kopf unterwegs verschwand.
let private fly (stage: HTMLElement) (drawer: Drawer) (route: string) : Async<bool> =
    async {
        match shownTile (), (if allowedNow () then BuddyFace.takeOff face else None) with
        | Some tile, Some flying ->
            face <- flying
            try
                try
                    return! drawer.fly (stage, tile, route, faceInFlight ()) |> Async.AwaitPromise
                with ex ->
                    console.warn ("Buddys Flug ist abgebrochen:", ex)
                    return false
            finally
                apply (BuddyFace.ended (animatedNow ()) face)
        | _ -> return false
    }

/// Der Zeiger ruht auf dem Kopf `tile` oder der Finger hält den Ort: Der Kopf wird unruhig, nach `holdMs` fliegt Buddy die
/// „Runde“, `onStart` läuft direkt davor. Gibt den Abbruch zurück (Zeiger weg oder Klick); nach dem Start bewirkt er nichts
/// mehr. `None`, wenn hier nichts startet.
let hold (pointerType: string) (trigger: Trigger) (tile: HTMLElement) (onStart: unit -> unit) : (unit -> unit) option =
    if not (holdStarts pointerType trigger (allowedNow ())) then
        None
    else
        let atTop = tile.getBoundingClientRect().top < window.innerHeight / 2.0
        let tremble: obj =
            tile?animate (Array.init 25 (tremblePose trigger atTop), createObj [ "duration" ==> holdMs; "fill" ==> "forwards" ])
        let holding = ref true
        let stop () =
            holding.Value <- false
            tremble?cancel () |> ignore
        stopHolding <- stop
        async {
            let! preparing =
                async {
                    if trigger = Presses then do! Async.Sleep pressLoadsAfterMs
                    if holding.Value then return! prepare () else return None
                }
                |> Async.StartChild
            do! Async.Sleep holdMs
            let! ready = preparing
            if holding.Value then
                stop ()
                match ready with
                // Nach einem Wechsel der Breite ist ein anderer Kopf zu sehen als der gehaltene.
                | Some (stage, drawer) when allowedNow () && isShown tile ->
                    onStart ()
                    do! fly stage drawer "runde" |> Async.Ignore
                | _ -> ()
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
                return! fly stage drawer "nah"
    }
