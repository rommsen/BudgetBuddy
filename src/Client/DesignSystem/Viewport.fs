module Client.DesignSystem.Viewport

// Keyboard-aware viewport handling for mobile browsers.
//
// iOS Safari only shrinks the *visual* viewport when the on-screen keyboard
// opens — the layout viewport, dvh units and position:fixed elements are
// unaffected, so a bottom sheet anchored with `bottom: 0` ends up hidden
// behind the keyboard. The only reliable signal is the visualViewport API.
//
// This module mirrors visualViewport.height/offsetTop into the CSS custom
// properties `--vvh` / `--vv-top` so that fixed elements can anchor to the
// *visible* bottom edge via `top: calc(var(--vv-top) + var(--vvh))` +
// `translateY(-100%)`.

open Fable.Core
open Fable.Core.JsInterop
open Browser
open Browser.Types

/// Minimal binding for the visualViewport API (not part of Fable.Browser.Dom).
type private VisualViewport =
    abstract height: float
    abstract offsetTop: float
    abstract addEventListener: string * (Event -> unit) -> unit

let private tryVisualViewport () : VisualViewport option =
    let vv: VisualViewport = window?visualViewport
    if isNull (box vv) then None else Some vv

let private setViewportVars (height: float) (offsetTop: float) =
    let style: obj = document.documentElement?style
    style?setProperty ("--vvh", sprintf "%.2fpx" height)
    style?setProperty ("--vv-top", sprintf "%.2fpx" offsetTop)

let private sync () =
    match tryVisualViewport () with
    | Some vv -> setViewportVars vv.height vv.offsetTop
    | None -> ()

// Minimale ResizeObserver-Bindung (nicht Teil von Fable.Browser.Dom, analog zu
// `observeIntersection` im Kassenbuch und der visualViewport-Bindung oben): meldet die
// aktuelle Rand-zu-Rand-Höhe des beobachteten Elements bei jeder Größenänderung.
// Bewusst `getBoundingClientRect().height` statt `entries[0].contentRect.height`:
// Letztere ist die Content-Box ohne Padding, hier `py-1` (8px) auf `ChipBar.bar`,
// und genau diese Differenz reichte aus, um den Tabellenkopf wieder in die
// Leiste hineinragen zu lassen (per Browsertest gefunden). `getBoundingClientRect()`
// liefert dieselbe Rand-zu-Rand-Höhe, die auch der Tabellenkopf-Test unten misst.
[<Emit(
    "(function(el, cb) { var o = new ResizeObserver(function() { cb(el.getBoundingClientRect().height); }); o.observe(el); return function() { o.disconnect(); }; })($0, $1)"
)>]
let observeHeight (element: Element) (onResize: float -> unit) : (unit -> unit) =
    jsNative

/// Schreibt die Rand-zu-Rand-Höhe des ersten Kinds von `element` als CSS-Variable auf das Dokument und hält
/// sie per ResizeObserver aktuell, für eine `fixed` Leiste, deren Hülle selbst keine Höhe hat. Die zurückgegebene
/// Funktion trennt den Observer und entfernt die Variable.
[<Emit(
    "(function(v, el) { var child = el.firstElementChild; if (!child) return function() {}; var root = document.documentElement; var o = new ResizeObserver(function() { root.style.setProperty(v, child.getBoundingClientRect().height + 'px'); }); o.observe(child); return function() { o.disconnect(); root.style.removeProperty(v); }; })($0, $1)"
)>]
let mirrorChildHeight (variable: string) (element: Element) : (unit -> unit) =
    jsNative

/// Schreibt die Breite des Panels neben einer Liste (`Tokens.PanelWidths.panelWidthFor`) als `--panel-w` auf das
/// Dokument (design-system-gcpws). Die Klassen in `Tokens.PanelWidths` lesen die Variable.
let private syncPanelWidth () =
    let style: obj = document.documentElement?style
    let width = Client.DesignSystem.Tokens.PanelWidths.panelWidthFor window.innerWidth
    style?setProperty (Client.DesignSystem.Tokens.PanelWidths.cssVariable, sprintf "%.2fpx" width)

let mutable private started = false

/// Starts mirroring the visual viewport into CSS vars. Idempotent; call once at startup.
let start () =
    if not started then
        started <- true
        sync ()
        syncPanelWidth ()
        window.addEventListener ("resize", fun _ -> syncPanelWidth ())

        match tryVisualViewport () with
        | Some vv ->
            vv.addEventListener ("resize", fun _ -> sync ())
            vv.addEventListener ("scroll", fun _ -> sync ())
        | None -> ()

        // iOS sometimes reports stale visualViewport values right after the
        // keyboard hides — re-sync shortly after any focus leaves an input.
        document.addEventListener ("focusout", fun _ -> window.setTimeout ((fun () -> sync ()), 150) |> ignore)

// ---------------------------------------------------------------------------
// Feldfehler ins Bild
// ---------------------------------------------------------------------------

/// Rollt `reveal` noch einmal, sobald eine Transition an einem Vorfahren des Elements `revealId` endet,
/// etwa die Höhe eines Sheets, das mit der Tastatur kleiner wird. Vorher gibt es dort nichts zu rollen.
/// Ohne passende Transition räumt sich der Listener nach einer Sekunde selbst ab.
let private revealAfterTransition (revealId: string) (reveal: unit -> unit) =
    let handler: (Event -> unit) ref = ref ignore
    let remove () = document.removeEventListener ("transitionend", handler.Value)

    handler.Value <-
        fun (e: Event) ->
            let element = document.getElementById revealId
            let target = e.target :?> Node
            if not (isNull element) && not (isNull target) && target.contains element then
                remove ()
                reveal ()

    document.addEventListener ("transitionend", handler.Value)
    window.setTimeout (remove, 1000) |> ignore

/// Gibt dem Feld `fieldSelector` den Fokus und rollt den Hinweis mit der Id `revealId` ins Bild
/// (`block: "nearest"`), etwa den Feldfehler unter dem Betragsfeld (ledger-q42pg). Der Fokus kommt sofort,
/// noch im Tipp, damit das Handy die Tastatur öffnet oder offen lässt. Gerollt wird im nächsten Frame (der
/// Hinweis steht erst nach dem Render) und noch einmal beim nächsten `resize` des visualViewport: geht die
/// Tastatur erst jetzt auf, rollt das Handy nur das Feld ins Bild, der Hinweis darunter bliebe verdeckt.
/// Schrumpft die Ebene dabei mit einer Transition, rollt er nach deren Ende ein drittes Mal.
let focusAndReveal (fieldSelector: string) (revealId: string) =
    let reveal () =
        let element = document.getElementById revealId
        if not (isNull element) then element?scrollIntoView (createObj [ "block" ==> "nearest" ]) |> ignore

    let field = document.querySelector fieldSelector
    if not (isNull field) then (field :?> HTMLElement).focus ()
    window.requestAnimationFrame (fun _ -> reveal ()) |> ignore

    let onResize (_: Event) =
        reveal ()
        revealAfterTransition revealId reveal

    match tryVisualViewport () with
    | Some vv -> vv?addEventListener ("resize", onResize, createObj [ "once" ==> true ]) |> ignore
    | None -> ()

// ---------------------------------------------------------------------------
// Body scroll lock (counted, so nested sheets don't fight over the styles)
// ---------------------------------------------------------------------------

/// Rollt das Element `selector` im nächsten Frame (nach dem Render) in das Bild seines Scrollbereichs, nur so weit wie
/// nötig (`inline` und `block` „nearest“): ein ganz sichtbares Element bleibt stehen. Die gewählte Zelle eines Reports,
/// wenn das Panel daneben die Karte schmaler macht (budgeting-rp097).
let revealNearest (selector: string) =
    window.requestAnimationFrame (fun _ ->
        let element = document.querySelector selector
        if not (isNull element) then
            element?scrollIntoView (createObj [ "block" ==> "nearest"; "inline" ==> "nearest" ]) |> ignore)
    |> ignore

/// Gibt dem Feld `fieldSelector` den Fokus, ohne zu rollen (Taste „/“ im Kassenbuch, ledger-cnaz3).
let focusField (fieldSelector: string) =
    let field = document.querySelector fieldSelector
    if not (isNull field) then (field :?> HTMLElement)?focus (createObj [ "preventScroll" ==> true ]) |> ignore

/// `focusField` nach dem nächsten Bild: für ein Feld, das erst der Zustandswechsel derselben Nachricht zeigt (Report
/// „Ausgabenentwicklung“, „<n> weitere zeigen“).
let focusFieldNextFrame (fieldSelector: string) =
    window.requestAnimationFrame (fun _ -> focusField fieldSelector) |> ignore

/// Steht der Fokus der Tastatur in `block`, geht er nach dem nächsten Bild an `fieldSelector`: für einen Block, den React gerade
/// entfernt. Sonst landet er auf der Seite, und ein zweites Enter (im Durchgehen „Passt, weiter“) trifft sie. Nach einem Klick oder
/// Tipp (`:focus-visible` gilt dann nicht) bleibt alles wie an jedem anderen Knopf, sonst trüge das Feld einen Fokusrand.
let handOverFocus (block: HTMLElement) (fieldSelector: string) =
    let active = document.activeElement
    if block.contains (active :?> Node) && (active?matches ":focus-visible": bool) then focusFieldNextFrame fieldSelector

let mutable private lockCount = 0
let mutable private savedScrollY = 0.0
let mutable private whenUnlocked : (unit -> unit) list = []

/// Locks page scrolling while an overlay/sheet is open. position:fixed on body
/// is the only technique that holds on iOS; the scroll offset is saved and
/// restored on unlock so the page doesn't jump.
let lockBodyScroll () =
    if lockCount = 0 then
        savedScrollY <- window.scrollY
        let style: obj = document.body?style
        style?position <- "fixed"
        style?top <- sprintf "-%.0fpx" savedScrollY
        style?left <- "0"
        style?right <- "0"
        style?width <- "100%"
        style?overflow <- "hidden"

    lockCount <- lockCount + 1

let unlockBodyScroll () =
    lockCount <- max 0 (lockCount - 1)

    if lockCount = 0 then
        let style: obj = document.body?style
        style?position <- ""
        style?top <- ""
        style?left <- ""
        style?right <- ""
        style?width <- ""
        style?overflow <- ""
        // Sofort, nicht weich wie `html` (`scroll-behavior: smooth`): sonst führe die Seite nach jedem Sheet von oben herunter.
        window?scrollTo (createObj [ "top" ==> savedScrollY; "left" ==> 0; "behavior" ==> "instant" ])
        let waiting = whenUnlocked
        whenUnlocked <- []
        for scroll in waiting do scroll ()

/// Rollt die Seite jetzt oder, solange ein Sheet sie festhält, gleich nach dessen Ende: unter `position: fixed` ginge das
/// Rollen ins Leere, und danach stünde wieder der alte Stand da.
let whenBodyScrolls (scroll: unit -> unit) =
    if lockCount = 0 then scroll () else whenUnlocked <- whenUnlocked @ [ scroll ]

// ---------------------------------------------------------------------------
// Ghost-click guard
// ---------------------------------------------------------------------------

/// Swallows the next click arriving within `ms` milliseconds. After a touch
/// sequence, browsers dispatch a synthetic click by hit-testing the *current*
/// coordinates — if an overlay just closed, that click lands on whatever is
/// behind it. Install this guard when closing an overlay from a touch handler.
let swallowNextClick (ms: int) =
    // ref cell: F# closures cannot capture mutable locals
    let handler: (Event -> unit) ref = ref ignore

    let remove () =
        document.removeEventListener ("click", handler.Value, true)

    handler.Value <-
        fun (e: Event) ->
            e.stopPropagation ()
            e.preventDefault ()
            remove ()

    document.addEventListener ("click", handler.Value, true)
    window.setTimeout (remove, ms) |> ignore

// ---------------------------------------------------------------------------
// Small device helpers
// ---------------------------------------------------------------------------

/// True when the primary input is a precise pointer (mouse/trackpad).
/// Used to decide whether autofocusing a search field is helpful (desktop)
/// or harmful (mobile, where it immediately summons the keyboard).
let isFinePointer () =
    let mq: obj = window?matchMedia ("(pointer: fine)")
    unbox<bool> (mq?matches)

/// True at "md" and above (768px), matching the breakpoint `Primitives.Responsive`
/// uses for its `mobileOnly`/`desktopOnly` CSS pairs. Read once at render time,
/// like `isFinePointer` above, not a live-updating hook: for call sites that need
/// a single yes/no to pick between two entirely different components (e.g. a
/// BottomSheet vs. a Popover chrome around the same filter body, ledger-j8xq4):
/// a CSS-hidden dual render doesn't work there because a `BottomSheet` portals to
/// `document.body` regardless of any hidden wrapper around the call site, so
/// rendering both variants would mount two overlays for the same state.
let isDesktopViewport () =
    let mq: obj = window?matchMedia ("(min-width: 768px)")
    unbox<bool> (mq?matches)

/// Reicht die Breite für Liste und Inspektor-Panel nebeneinander (ab 1024 px)? Die 768 px von
/// `isDesktopViewport` reichen nicht für fünf Spalten plus Panel. Einmal je Render gelesen, wie
/// ADR 0043: es wird genau eine Hülle gerendert.
let isInspectorPanelViewport () =
    let mq: obj = window?matchMedia ("(min-width: 1024px)")
    unbox<bool> (mq?matches)

/// Ruft `onChange`, sobald das Fenster die Schwelle von `isInspectorPanelViewport` über- oder unterschreitet.
let onInspectorPanelChange (onChange: unit -> unit) : unit =
    let mq: obj = window?matchMedia ("(min-width: 1024px)")
    mq?addEventListener ("change", fun (_: obj) -> onChange ())

/// Die Breite des Fensters in CSS-Pixeln, wie sie die Media-Queries (`min-width`) messen. Einmal je Render gelesen wie
/// `isInspectorPanelViewport`, für eine Seite mit eigener Schwelle (Reports ab 1280 px, budgeting-rp097).
let viewportWidth () : float = window.innerWidth

/// Light haptic feedback where supported (Android Chrome). Silently ignored
/// elsewhere — iOS Safari does not implement navigator.vibrate.
let vibrate (ms: int) =
    try
        window?navigator?vibrate (ms) |> ignore
    with _ ->
        ()
