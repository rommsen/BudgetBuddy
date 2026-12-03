module Client.DesignSystem.Form

open Feliz
open Client.DesignSystem.Button
open Client.DesignSystem.Icons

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

/// Wie ein Absenden-Knopf seinen Aufruf zeigt.
type SubmitCall =
    /// `IsLoading`: der Aufruf läuft, der Knopf ist `disabled` (verliert den Fokus).
    | LoadingCall of isLoading: bool
    /// `IsBusy` (§5): der eigene Aufruf läuft, Spinner mit `aria-busy` und `aria-disabled`, kein `disabled`, der Fokus
    /// bleibt. `locked`: eine fremde Sperre, setzt `disabled`.
    | BusyCall of isBusy: bool * locked: bool

/// Was ein Absenden-Knopf trägt: die Props für `Button` und ob der gelbe Hinweis auf fehlende Pflichtfelder steht.
type SubmitState = { IsLoading: bool; IsBusy: bool; IsDisabled: bool; ShowsMissing: bool }

/// Der Zustand aus Aufruf und fehlenden Pflichtfeldern. Beschäftigt bleibt der Knopf fokussierbar, auch wenn
/// währenddessen ein Pflichtfeld geleert wird. Rein, die View ruft es nur auf.
let submitState (call: SubmitCall) (missingFields: string list) : SubmitState =
    let missing = not (List.isEmpty missingFields)
    match call with
    | LoadingCall loading ->
        { IsLoading = loading; IsBusy = false; IsDisabled = loading || missing; ShowsMissing = not loading && missing }
    | BusyCall (busy, locked) ->
        { IsLoading = false; IsBusy = busy; IsDisabled = not busy && (locked || missing); ShowsMissing = not busy && missing }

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
                    IsLoading = state.IsLoading
                    IsBusy = state.IsBusy
                    IsDisabled = state.IsDisabled
                    Icon = icon
                    FullWidth = block
            }
            if state.ShowsMissing then missingFieldsHint missingFields
        ]
    ]

/// Submit button with validation message below
/// Shows yellow warning when required fields are missing
let submitButton (text: string) (onClick: unit -> unit) (isLoading: bool) (requiredFields: (string * string) list) =
    submitWith false Button.Primary (Some (Icons.check SM Icons.Primary)) text onClick (LoadingCall isLoading) requiredFields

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
    submitWith false Button.Primary (Some (Icons.check SM Icons.Primary)) text onClick (BusyCall (isBusy, isLocked)) requiredFields

/// Wie `submitButton`, aber über die volle Breite und ohne Symbol: die rechte Hälfte eines Paars „Abbrechen“ und
/// Speichern im Fuß von Panel und Sheet (Prototyp Version 17 `.btnrow`, Regel-Formular, categorization-n3sxw). Das
/// Raster streckt den Knopf auch ab `md`, wo `FullWidth` zu `w-auto` wird.
let submitButtonBlock (text: string) (onClick: unit -> unit) (isLoading: bool) (requiredFields: (string * string) list) =
    submitWith true Button.Primary None text onClick (LoadingCall isLoading) requiredFields

/// Submit button with custom icon
let submitButtonWithIcon (text: string) (icon: ReactElement) (onClick: unit -> unit) (isLoading: bool) (requiredFields: (string * string) list) =
    submitWith false Button.Primary (Some icon) text onClick (LoadingCall isLoading) requiredFields

/// Secondary submit button with validation message
let submitButtonSecondary (text: string) (onClick: unit -> unit) (isLoading: bool) (requiredFields: (string * string) list) =
    submitWith false Button.Secondary None text onClick (LoadingCall isLoading) requiredFields
