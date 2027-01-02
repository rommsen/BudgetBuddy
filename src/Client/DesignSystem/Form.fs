module Client.DesignSystem.Form

open Feliz
open Client.DesignSystem.Button
open Client.DesignSystem.Icons
open Client.DesignSystem.Tokens

/// Checks if a required field is filled
let isRequiredValid (value: string) =
    not (System.String.IsNullOrWhiteSpace value)

/// Returns list of missing required field labels
let getMissingFields (fields: (string * string) list) =
    fields
    |> List.filter (fun (_, value) -> not (isRequiredValid value))
    |> List.map fst

/// Hinweistext unter dem Absenden-Knopf, wenn Pflichtfelder fehlen
let missingFieldsText (missingFields: string list) : string =
    let fields = String.concat ", " missingFields
    $"Bitte ausfüllen: {fields}"

/// Wie ein Absenden-Knopf seinen Aufruf zeigt. Den früheren Ladezustand mit `disabled` gibt es nicht mehr
/// (design-system-bh4kx): jeder Absenden-Knopf zeigt den eigenen Aufruf über `IsBusy`.
type SubmitCall =
    /// `IsBusy` (§5): der eigene Aufruf läuft, Spinner mit `aria-busy` und `aria-disabled`, kein `disabled`, der Fokus
    /// bleibt. `locked`: eine fremde Sperre, setzt `disabled`.
    | BusyCall of isBusy: bool * locked: bool

/// Was ein Absenden-Knopf trägt: die Props für `Button` und ob der gelbe Hinweis auf fehlende Pflichtfelder steht.
type SubmitState = { IsBusy: bool; IsDisabled: bool; ShowsMissing: bool }

/// Der Zustand aus Aufruf und fehlenden Pflichtfeldern. Beschäftigt bleibt der Knopf fokussierbar, auch wenn
/// währenddessen ein Pflichtfeld geleert wird. Rein, die View ruft es nur auf.
let submitState (call: SubmitCall) (missingFields: string list) : SubmitState =
    let missing = not (List.isEmpty missingFields)
    match call with
    | BusyCall (busy, locked) ->
        { IsBusy = busy; IsDisabled = not busy && (locked || missing); ShowsMissing = not busy && missing }

/// Der gelbe Hinweis unter einem Absenden-Knopf, welche Pflichtfelder fehlen. Auch unter einem Knopfpaar
/// „Abbrechen“ und Speichern (Karte Comdirect, banking-import-kqj13), dort mit `submitState` für den Knopf.
let missingFieldsHint (missingFields: string list) =
    Html.div [
        prop.className "flex items-center gap-2 text-sm text-attention"
        prop.children [
            Icons.warning SM Warning
            Html.span [ prop.text (missingFieldsText missingFields) ]
        ]
    ]

/// Der gemeinsame Kern der Absenden-Knöpfe: gesperrt, solange Pflichtfelder fehlen oder der Aufruf läuft, darunter
/// der gelbe Hinweis, was fehlt. `block`: der Knopf über die volle Breite, auch ab `md` (Raster statt Stapel).
let private submitWith
    (testId: string option)
    (block: bool)
    (variant: ButtonVariant)
    (icon: ReactElement option)
    (text: string)
    (onClick: unit -> unit)
    (call: SubmitCall)
    (requiredFields: (string * string) list)
    =
    let missingFields = getMissingFields requiredFields
    let state = submitState call missingFields

    Html.div [
        prop.className (if block then "grid gap-2" else "space-y-2")
        prop.children [
            Button.view {
                Button.defaultProps with
                    Text = text
                    OnClick = onClick
                    Variant = variant
                    IsBusy = state.IsBusy
                    IsDisabled = state.IsDisabled
                    Icon = icon
                    FullWidth = block
                    TestId = testId
            }
            if state.ShowsMissing then missingFieldsHint missingFields
        ]
    ]

/// Submit button with validation message below
/// Shows yellow warning when required fields are missing. Läuft der eigene Aufruf (`isBusy`), dreht der Spinner nach
/// §5 `IsBusy`, der Fokus bleibt.
let submitButton (text: string) (onClick: unit -> unit) (isBusy: bool) (requiredFields: (string * string) list) =
    submitWith None false Button.Primary (Some (Icons.check SM Icons.Primary)) text onClick (BusyCall (isBusy, false)) requiredFields

/// Wie `submitButton` für den eigenen Aufruf nach §5 `IsBusy`: läuft er (`isBusy`), dreht der Spinner mit `aria-busy`
/// und `aria-disabled`, ohne `disabled`, der Fokus bleibt, ein Tipp tut nichts. `isLocked` ist eine fremde Sperre und
/// setzt `disabled` wie ein fehlendes Pflichtfeld („Zugangsdaten speichern“ der Karte Comdirect, banking-import-bf3v9).
let submitButtonBusy
    (text: string)
    (onClick: unit -> unit)
    (isBusy: bool)
    (isLocked: bool)
    (requiredFields: (string * string) list)
    =
    submitWith None false Button.Primary (Some (Icons.check SM Icons.Primary)) text onClick (BusyCall (isBusy, isLocked)) requiredFields

/// Wie `submitButton`, aber über die volle Breite und ohne Symbol: die rechte Hälfte eines Paars „Abbrechen“ und
/// Speichern im Fuß von Panel und Sheet (Prototyp Version 17 `.btnrow`, Regel-Formular, categorization-n3sxw). Das
/// Raster streckt den Knopf auch ab `md`, wo `FullWidth` zu `w-auto` wird. `isLocked` ist eine fremde Sperre: das Formular
/// stellt noch eine Frage, die zuerst eine Antwort braucht (`conflictQuestion`, categorization-k57rh).
let submitButtonBlock
    (testId: string)
    (text: string)
    (onClick: unit -> unit)
    (isBusy: bool)
    (isLocked: bool)
    (requiredFields: (string * string) list)
    =
    submitWith (Some testId) true Button.Primary None text onClick (BusyCall (isBusy, isLocked)) requiredFields

/// Submit button with custom icon
let submitButtonWithIcon (text: string) (icon: ReactElement) (onClick: unit -> unit) (isBusy: bool) (requiredFields: (string * string) list) =
    submitWith None false Button.Primary (Some icon) text onClick (BusyCall (isBusy, false)) requiredFields

/// Secondary submit button with validation message
let submitButtonSecondary (text: string) (onClick: unit -> unit) (isBusy: bool) (requiredFields: (string * string) list) =
    submitWith None false Button.Secondary None text onClick (BusyCall (isBusy, false)) requiredFields

// ============================================
// Zwei Knöpfe am Ende eines Formulars
// ============================================

/// Der linke Knopf in `buttonPair`.
type PairSecondary = { Label: string; Locked: bool; OnClick: unit -> unit }

/// Zwei Knöpfe nebeneinander am Ende eines Formulars in einer Karte oder einem Panel: links der zweite Knopf ohne Füllung
/// (`Outline`, §5), rechts die Hauptaktion. Am PC gleich breit wie in der Skizze ING; am Handy wächst jeder von seinem Text
/// aus (`flex-auto`), damit „Zugangsdaten speichern“ bei 412 px auf einer Zeile steht (in der halben Breite passt es nicht).
let buttonPair (secondary: PairSecondary) (primaryText: string) (busy: bool) (disabled: bool) (onPrimary: unit -> unit) =
    Html.div [
        prop.className "flex gap-3"
        prop.custom ("data-form-pair", "true")
        prop.children [
            Button.view {
                Button.defaultProps with
                    Text = secondary.Label
                    Variant = Button.Outline
                    Size = Button.Pair
                    ClassName = Some "flex-auto md:flex-1"
                    IsDisabled = secondary.Locked
                    OnClick = secondary.OnClick
            }
            Button.view {
                Button.defaultProps with
                    Text = primaryText
                    Variant = Button.Primary
                    Size = Button.Pair
                    ClassName = Some "flex-auto md:flex-1"
                    IsBusy = busy
                    IsDisabled = disabled
                    OnClick = onPrimary
            }
        ]
    ]

// ============================================
// Eine Frage im Formular, die zuerst eine Antwort braucht (categorization-k57rh)
// ============================================

/// Eine der beiden Antworten in `conflictQuestion`.
type ConflictOption = {
    Title: string
    Detail: string
    IsChosen: bool
    OnChoose: unit -> unit
}

type ConflictQuestionProps = {
    /// Eindeutig im Formular: React-Key und Teil der Ids, über die Karte und Auswahl nach `Title` heißen.
    Key: string
    Title: string
    Text: string
    Options: ConflictOption list
    /// Was die Antwort bewirkt, ein Satz unter den Antworten.
    Note: string
    /// Das Formular speichert gerade: die Antworten sind gesperrt.
    Locked: bool
}

/// Eine Antwort in `conflictQuestion`: Kreis links, zwei Zeilen Text, mindestens 52 px. Gewählt mit Rand und Fläche im Akzent,
/// gesperrt gedämpft und ohne Hover. `isTabStop`: eine Auswahl ist ein Halt für die Tab-Taste, darin wählen die Pfeile.
let conflictOption (locked: bool) (isTabStop: bool) (option: ConflictOption) : ReactElement =
    Html.button [
        prop.type' "button"
        prop.role "radio"
        prop.ariaChecked option.IsChosen
        prop.key option.Title
        prop.tabIndex (if isTabStop then 0 else -1)
        prop.custom ("data-testid", "rule-conflict-option")
        if locked then prop.ariaDisabled true
        prop.className (
            "flex w-full items-center gap-3 min-h-[52px] px-3 rounded-lg border text-left touch-manipulation "
            + (if option.IsChosen then "border-accent bg-accent/10" else "border-border-strong")
            + (if locked then " opacity-50 cursor-not-allowed"
               elif option.IsChosen then " cursor-pointer"
               else " cursor-pointer hover:bg-surface-hover")
        )
        prop.onClick (fun _ -> if not locked then option.OnChoose ())
        prop.children [
            Html.span [
                prop.ariaHidden true
                prop.className (
                    "inline-flex size-4 shrink-0 items-center justify-center rounded-full border-2 "
                    + (if option.IsChosen then "border-accent" else "border-border-strong")
                )
                prop.children [ if option.IsChosen then Html.span [ prop.className "block size-2 rounded-full bg-accent" ] ]
            ]
            Html.span [
                prop.className "flex min-w-0 flex-1 flex-col py-1.5"
                prop.children [
                    Html.span [ prop.className $"truncate {FontSizes.sm} font-medium {Colors.textPrimary}"; prop.title option.Title; prop.text option.Title ]
                    Html.span [ prop.className $"truncate {FontSizes.xs} {Colors.textSecondary}"; prop.title option.Detail; prop.text option.Detail ]
                ]
            ]
        ]
    ]

/// Eine Pfeiltaste in der Auswahl wählt die nächste Antwort wie bei Radio-Knöpfen üblich. Sonst ginge die Taste an die
/// Liste der Seite und öffnete eine andere Zeile, samt Verlust des Entwurfs.
let private moveChoice (e: Browser.Types.KeyboardEvent) =
    let step =
        match e.key with
        | "ArrowDown" | "ArrowRight" -> 1
        | "ArrowUp" | "ArrowLeft" -> -1
        | _ -> 0
    if step <> 0 then
        e.preventDefault ()
        let options = (e.currentTarget :?> Browser.Types.HTMLElement).querySelectorAll "[role='radio']"
        let focused = [ 0 .. options.length - 1 ] |> List.tryFind (fun i -> obj.ReferenceEquals (options.[i], Browser.Dom.document.activeElement))
        match focused with
        | Some i ->
            let next = options.[(i + step + options.length) % options.length] :?> Browser.Types.HTMLElement
            next.focus ()
            next.click ()
        | None -> ()

/// Eine gelbe Karte am Ende eines Formulars mit einer Frage, die das Speichern aufhält: Titel, Sachverhalt, zwei Antworten
/// als Radio-Gruppe, keine vorgewählt. Der Absenden-Knopf bleibt gesperrt, bis sie beantwortet ist
/// (`submitButtonBlock`).
let conflictQuestion (props: ConflictQuestionProps) : ReactElement =
    let titleId, textId = $"conflict-{props.Key}-title", $"conflict-{props.Key}-text"
    let isAnswered = props.Options |> List.exists (fun option -> option.IsChosen)
    Html.section [
        prop.key props.Key
        prop.custom ("data-testid", "rule-conflict")
        prop.custom ("data-open", not isAnswered)
        prop.ariaLabelledBy titleId
        prop.className "flex flex-col gap-2.5 rounded-xl border border-attention/40 bg-attention/10 p-3"
        prop.children [
            Html.div [
                // `alert`: die Frage erscheint erst nach dem Speichern, sonst hörte sie am Handy niemand.
                Html.p [ prop.id titleId; prop.role "alert"; prop.className $"{FontSizes.sm} font-semibold {Colors.attention}"; prop.text props.Title ]
                Html.p [ prop.id textId; prop.className $"mt-0.5 {FontSizes.xs} {Colors.textSecondary}"; prop.text props.Text ]
            ]
            Html.div [
                prop.role "radiogroup"
                prop.ariaLabelledBy titleId
                prop.ariaDescribedBy textId
                prop.className "flex flex-col gap-2"
                prop.onKeyDown moveChoice
                prop.children [
                    for index, option in List.indexed props.Options ->
                        conflictOption props.Locked (if isAnswered then option.IsChosen else index = 0) option
                ]
            ]
            Html.p [ prop.className $"{FontSizes.xs} {Colors.textSecondary}"; prop.text props.Note ]
        ]
    ]
