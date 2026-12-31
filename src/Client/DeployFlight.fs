module DeployFlight

// Buddy fliegt beim ersten Laden nach einem Deploy einmal vorbei (design-system-bf7ry). Ein Deploy ist eine Version des
// Servers, die von der zuletzt gemerkten abweicht. Gemerkt wird sie je Browser in `localStorage`.
//  1. Reine Entscheidung (`decide`): ohne Browser testbar.
//  2. Lesen, Merken und Fliegen.

/// Was beim Start gelesen wurde.
type Check = {
    /// Version vom Server, `None` ohne Angabe (lokal) oder nach einem Fehler.
    ServerVersion: string option
    /// Zuletzt gemerkte Version, `None` beim ersten Besuch.
    Remembered: string option
    /// Wartet ein neuer Service Worker? Dann lädt die Seite gleich neu (ADR 0057).
    NewWorkerPending: bool
}

/// Nichts gelesen, etwa nach einem Fehler.
let unknown : Check = { ServerVersion = None; Remembered = None; NewWorkerPending = false }

type DeployAction =
    | Stay
    /// Erster Besuch: ohne Flug merken.
    | RememberNow of version: string
    /// Fliegen, nach der Landung merken.
    | FlyThenRemember of version: string

/// Fliegt Buddy? Nur bei einer neuen Version und nur, wenn kein Neuladen für einen neuen Service Worker ansteht: dann
/// bleibt die Version ungemerkt, und Buddy fliegt nach dem Neuladen.
let decide (check: Check) (pwa: Pwa.PwaState) : DeployAction =
    match check.ServerVersion, check.Remembered with
    | None, _ -> Stay
    | Some version, None -> RememberNow version
    | Some version, Some remembered when version = remembered -> Stay
    | Some _, Some _ when check.NewWorkerPending || pwa.UpdateWaiting || pwa.Reloading -> Stay
    | Some version, Some _ -> FlyThenRemember version

/// Der Schlüssel im Gerätespeicher.
[<Literal>]
let private storageKey = "bb-server-version"

/// Merkt die Version. Sperrt der Browser den Speicher, bleibt sie ungemerkt.
let remember (version: string) : unit =
    try Browser.Dom.window.localStorage.setItem (storageKey, version) with _ -> ()

/// Liest Version und gemerkte Version, bei einem Unterschied auch den Stand des Service Workers, wenn Buddy hier überhaupt
/// fliegen darf. Kann scheitern.
let read () : Async<Check> =
    async {
        let! serverVersion = Api.serverInfo.getServerVersion ()
        let remembered = Browser.Dom.window.localStorage.getItem storageKey |> Option.ofObj
        let! pending =
            if serverVersion.IsSome && remembered.IsSome && serverVersion <> remembered
               && Client.DesignSystem.BuddyFlight.flyByPossible () then
                Pwa.newWorkerPending ()
            else
                async { return false }
        return { ServerVersion = serverVersion; Remembered = remembered; NewWorkerPending = pending }
    }

/// `reading`, ein Fehler dabei zählt als `unknown`: kein Flug und keine Meldung.
let readOrUnknown (reading: unit -> Async<Check>) : Async<Check> =
    async {
        try return! reading ()
        with _ -> return unknown
    }

/// Fliegt „Nah vorbei“ und merkt die Version nach der Landung. Ohne Flug (kein Kopf zu sehen, reduzierte Bewegung, kein
/// WebGL 2) bleibt sie ungemerkt.
let flyThenRemember (version: string) : Async<unit> =
    async {
        let! landed = Client.DesignSystem.BuddyFlight.flyBy ()
        if landed then remember version
    }
