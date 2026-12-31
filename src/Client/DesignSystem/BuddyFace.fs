module Client.DesignSystem.BuddyFace

// Buddys Gesicht (design-system-de2yr, Styleguide §6): welches zu sehen ist und wann es wechselt. Hier steht die reine
// Entscheidung, `BuddyFlight` führt sie aus.

type Face =
    | Green
    | Yellow
    | Red

/// Name in Dateien, Schichten und Gerätespeicher.
let key (face: Face) : string =
    match face with
    | Green -> "gruen"
    | Yellow -> "gelb"
    | Red -> "rot"

let all = [ Green; Yellow; Red ]

let ofKey (text: string) : Face option = all |> List.tryFind (fun face -> key face = text)

/// Die Bilder der Kachel mit 64 und 128 px (`npm run brand:icons`).
let tileImages (face: Face) : string * string =
    let name = match face with Green -> "" | other -> key other + "-"
    $"/brand/buddy-kopf-{name}64.png", $"/brand/buddy-kopf-{name}128.png"

/// Das Bild des freigestellten Kopfs in Leiste und Rail mit 128 px (design-system-jynde, `npm run brand:icons`).
let freeImage (face: Face) : string = $"/brand/buddy-kopf-frei-{key face}.webp"

/// Womit die Kachel gerade beschäftigt ist. Ein Wechsel und ein Flug schließen sich aus.
type Activity =
    | Resting
    | Turning of target: Face
    | Flying

type State =
    { /// Das Gesicht, das zu sehen ist.
      Shown: Face
      /// Hat dieses Gerät schon ein Gesicht gezeigt? Sonst steht das grüne nur als Platz, und das erste kommt ohne Wechsel.
      Known: bool
      /// Das Gesicht zum zuletzt gelesenen Status.
      Wanted: Face option
      Activity: Activity }

/// Der Anfang mit dem gemerkten Gesicht.
let start (remembered: Face option) : State =
    { Shown = remembered |> Option.defaultValue Green
      Known = remembered.IsSome
      Wanted = None
      Activity = Resting }

/// Bringt eine ruhende Kachel auf das gewünschte Gesicht: mit einem Wechsel, wenn das hier geht (`animated`), sonst sofort.
let private settle (animated: bool) (state: State) : State =
    match state.Wanted with
    | Some face when face <> state.Shown && state.Known && animated -> { state with Activity = Turning face }
    | Some face -> { state with Shown = face; Known = true }
    | None -> state

/// Ein Status ist gelesen. Während eines Wechsels oder Flugs merkt er sich nur.
let want (animated: bool) (face: Face) (state: State) : State =
    let wanted = { state with Wanted = Some face }
    if state.Activity = Resting then settle animated wanted else wanted

/// Der Wechsel oder Flug ist zu Ende. Hat sich der Status inzwischen geändert, folgt ein Wechsel zum letzten Stand.
let ended (animated: bool) (state: State) : State =
    let shown =
        match state.Activity with
        | Turning target -> { state with Shown = target }
        | _ -> state
    settle animated { shown with Activity = Resting }

/// Startet einen Flug, `None` während eines Wechsels oder Flugs.
let takeOff (state: State) : State option =
    if state.Activity = Resting then Some { state with Activity = Flying } else None

/// Buddy hat im Flug bei geschlossenen Augen auf das gewünschte Gesicht getauscht.
let swappedInFlight (state: State) : State = settle false state
