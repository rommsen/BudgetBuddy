/// Bausteine des Split-Editors im Kassenbuch-Detail (ledger-pafkp, ADR 0006, ADR 0049): die Summe
/// aus Gesamtbetrag und Rest, die Zeile mit Ziel, Betrag, "Rest" und Memo, "Zeile hinzufügen" und
/// die Fußleiste. Rein darstellend: Texte und Zustände liefert der Aufrufer, die Rechnung (Rest,
/// Speichern-Sperre) steht in `Components.Ledger.SplitEditor`. Das Ziel einer Zeile wählt der
/// gemeinsame `CategoryPicker` (Kategorie oder Konto, design-system-bym4m).
module Client.DesignSystem.SplitEditor

open Feliz
open Client.DesignSystem
open Client.DesignSystem.Tokens

// ============================================
// Reine Klassenfunktionen und Texte
// ============================================

/// Der Stand des Rests (ledger-ng110): noch offen, zu viel verteilt oder ausgeglichen.
type RestState =
    /// Rest über null: es fehlt noch etwas, kein Fehler.
    | RestOpen
    /// Rest unter null: die Zeilen sind größer als der Gesamtbetrag.
    | RestOver
    | RestBalanced

/// Betrag im Editor-Kopf (ADR 0049): neutral, Mono, 500.
let amountClass : string = "font-mono font-medium tabular-nums whitespace-nowrap text-text-primary"

/// Betrag in der Restzeile: offen gelb (`Colors.attention`, braucht dich, kein Fehler, mit dem Wort „Rest“
/// daneben), zu viel verteilt rot (Fehler), ausgeglichen neutral (Styleguide §2, ADR 0087 Punkt 3 und 4).
let restAmountClass (rest: RestState) : string =
    let color =
        match rest with
        | RestOpen -> Colors.attention
        | RestOver -> Colors.error
        | RestBalanced -> Colors.textPrimary
    $"font-mono font-medium tabular-nums whitespace-nowrap {color}"

let totalLabel = "Gesamt"
let restLabel = "Rest"
let balancedLabel = "Stimmt"
let addLineLabel = "Zeile hinzufügen"
let cashbackLabel = "Barabhebung"
let cashbackTitle = "Zeile für einen Übertrag aufs Bar-Konto"
let restButtonLabel = "Rest"
let removeLineLabel = "Zeile entfernen"
let memoPlaceholder = "Memo"
let amountPlaceholder = "0,00"
let saveLabel = "Speichern"
let cancelLabel = "Abbrechen"

/// Die Beschriftung der Restzeile: "Stimmt" bei null, sonst "Rest".
let restRowLabel (rest: RestState) : string =
    match rest with
    | RestBalanced -> balancedLabel
    | RestOpen | RestOver -> restLabel

// ============================================
// Summe
// ============================================

type SummaryProps = {
    TotalText: string
    RestText: string
    /// Offen, zu viel verteilt oder ausgeglichen: Farbe und Beschriftung der Restzeile
    Rest: RestState
}

/// Eine Zeile der Summe; `rest` färbt den Betrag nach dem Stand des Rests, ohne ist er neutral (Gesamt).
let private summaryRow (testId: string) (label: string) (value: string) (rest: RestState option) : ReactElement =
    Html.div [
        prop.className "flex items-center justify-between gap-3"
        prop.children [
            Html.span [ prop.className $"{FontSizes.sm} {Colors.textMuted}"; prop.text label ]
            Html.span [
                prop.custom ("data-testid", testId)
                match rest with
                | Some state -> prop.className $"{FontSizes.sm} {restAmountClass state}"
                | None -> prop.className $"{FontSizes.sm} {amountClass}"
                prop.text value
            ]
        ]
    ]

/// Gesamtbetrag und Rest über den Zeilen.
let summary (props: SummaryProps) : ReactElement =
    Html.div [
        prop.custom ("data-testid", "split-summary")
        prop.className $"flex flex-col gap-1 px-4 py-3 border-b {Borders.subtle}"
        prop.children [
            summaryRow "split-total" totalLabel props.TotalText None
            summaryRow "split-rest" (restRowLabel props.Rest) props.RestText (Some props.Rest)
        ]
    ]

// ============================================
// Zeile
// ============================================

type LineProps = {
    Index: int
    /// Beschriftung des Ziels (Kategorie, "→ Konto" oder die Aufforderung zu wählen)
    TargetLabel: string
    TargetChosen: bool
    AmountText: string
    /// Die Meldung, wenn der Betrag nicht leer und nicht lesbar ist: rote Ziffern, `aria-invalid` und der Satz
    /// unter der Zeile, auf den das Feld per `aria-describedby` verweist. `None`: der Betrag gilt.
    AmountError: string option
    Memo: string
    /// Gesperrt, solange gespeichert wird (design-system-bh4kx): Betrag und Memo sind `ReadOnly` (der Fokus bleibt,
    /// am Handy bleibt die Tastatur offen), das Ziel-Feld und „Rest“ per `aria-disabled`, ein Tipp tut nichts.
    Locked: bool
    CanRemove: bool
    OnPickTarget: unit -> unit
    OnAmount: string -> unit
    OnMemo: string -> unit
    OnRest: unit -> unit
    OnRemove: unit -> unit
}

/// Das Ziel-Feld. Gesperrt wie `Input.pickerFieldWith`: `aria-disabled`, gedämpft, ohne Hover und Zeiger, es nimmt dem
/// Betragsfeld den Fokus nicht, ein Tipp öffnet keinen Picker.
let private targetButton (props: LineProps) : ReactElement =
    let color = if props.TargetChosen then Colors.textPrimary else Colors.textMuted
    let lockClass = if props.Locked then "opacity-60 cursor-default" else "hover:border-accent"
    Html.button [
        prop.type'.button
        prop.custom ("data-testid", $"split-target-{props.Index}")
        if props.Locked then
            prop.ariaDisabled true
            prop.onMouseDown (fun e -> e.preventDefault ())
        prop.className (
            $"flex {TouchTargets.mobileMinHeight} md:min-h-11 w-full min-w-0 items-center rounded-lg border {Borders.default'} {Backgrounds.elevated} " +
            $"px-3 py-2 text-left {FontSizes.sm} {color} truncate transition-colors touch-manipulation {lockClass}"
        )
        prop.onClick (fun _ -> if not props.Locked then props.OnPickTarget ())
        // Der Knopf kürzt das Ziel (`truncate`), der title trägt es ganz.
        prop.title props.TargetLabel
        prop.text props.TargetLabel
    ]

/// Der zugängliche Name von „Rest“ nennt die Zeile, sonst hieße der Knopf in jeder Zeile gleich (wie „Rest für …“ im
/// Sheet „Minus ausgleichen“): „Rest für {Ziel}“, ohne gewähltes Ziel „Rest für Zeile {n}“. Sichtbar bleibt „Rest“.
let restButtonAriaLabel (props: LineProps) : string =
    if props.TargetChosen then $"Rest für {props.TargetLabel}" else $"Rest für Zeile {props.Index + 1}"

/// Eine Zeile: das Ziel-Feld (Kategorie oder Konto), Betrag mit "Rest" und Entfernen,
/// darunter das Memo. Betrag und Memo sind `Input.text` (Small: 16 px am Handy, 14 px ab md), der
/// Betrag als Betragsfeld mit Fehlerzustand (`Input.amountFieldClass`) und der Meldung darunter
/// (`ErrorDisplay.inline'`, wie das Betragsfeld in „Neue Buchung“). „Rest“ ist eine Pille (`Button.pillWhen`) wie im
/// Sheet „Minus ausgleichen“ und hält den Fokus im Betragsfeld.
let line (props: LineProps) : ReactElement =
    let amountInvalid = props.AmountError.IsSome
    let amountErrorId = $"split-amount-error-{props.Index}"
    Html.div [
        prop.key (string props.Index)
        prop.custom ("data-testid", $"split-line-{props.Index}")
        prop.className $"flex flex-col gap-2 px-4 py-3 border-b {Borders.subtle}"
        prop.children [
            targetButton props
            Html.div [
                prop.className "flex items-center gap-2"
                prop.children [
                    Html.div [
                        prop.custom ("data-testid", $"split-amount-{props.Index}")
                        prop.className "min-w-0 flex-1"
                        prop.children [
                            Input.text
                                { Input.textInputDefaults with
                                    Value = props.AmountText
                                    OnChange = props.OnAmount
                                    Placeholder = amountPlaceholder
                                    Size = Input.Small
                                    ReadOnly = props.Locked
                                    InputMode = Some "decimal"
                                    AriaLabel = Some "Betrag"
                                    AriaInvalid = amountInvalid
                                    DescribedBy = (if amountInvalid then Some amountErrorId else None)
                                    ClassName = Some (Input.amountFieldClass false amountInvalid) }
                        ]
                    ]
                    Html.span [ prop.className $"{FontSizes.sm} {Colors.textMuted}"; prop.text "€" ]
                    Button.pillWhen props.Locked $"split-rest-button-{props.Index}" (restButtonAriaLabel props) restButtonLabel props.OnRest
                    Button.removeIconWhen
                        (props.Locked || not props.CanRemove)
                        $"split-remove-{props.Index}"
                        removeLineLabel
                        props.OnRemove
                ]
            ]
            match props.AmountError with
            | Some message ->
                Html.div [
                    prop.id amountErrorId
                    prop.custom ("data-testid", amountErrorId)
                    prop.children [ ErrorDisplay.inline' message ]
                ]
            | None -> ()
            Html.div [
                prop.custom ("data-testid", $"split-memo-{props.Index}")
                prop.children [
                    Input.text
                        { Input.textInputDefaults with
                            Value = props.Memo
                            OnChange = props.OnMemo
                            Placeholder = memoPlaceholder
                            Size = Input.Small
                            ReadOnly = props.Locked
                            AriaLabel = Some "Memo"
                            ClassName = Some "w-full" }
                ]
            ]
        ]
    ]

// ============================================
// Zeile hinzufügen und Fußleiste
// ============================================

/// Die Zeile unter den Editor-Zeilen im Kassenbuch: "Zeile hinzufügen" und "Barabhebung" (ledger-s8t3s),
/// beide sekundär. "Barabhebung" belegt die erste Zeile ohne Ziel mit einem Übertrag aufs Bar-Konto
/// oder hängt eine an; sie bleibt aktiv, solange nicht gespeichert wird.
let lineActions (addEnabled: bool) (onAdd: unit -> unit) (cashbackEnabled: bool) (onCashback: unit -> unit) : ReactElement =
    Html.div [
        prop.className "px-4 py-3 flex flex-wrap items-center gap-2"
        prop.children [
            Button.view
                { Button.defaultProps with
                    Text = addLineLabel
                    Variant = Button.Secondary
                    Size = Button.Small
                    IsDisabled = not addEnabled
                    Icon = Some (Icons.plus Icons.SM Icons.Default)
                    OnClick = onAdd }
            Button.view
                { Button.defaultProps with
                    Text = cashbackLabel
                    Variant = Button.Secondary
                    Size = Button.Small
                    IsDisabled = not cashbackEnabled
                    Title = Some cashbackTitle
                    OnClick = onCashback }
        ]
    ]

/// "Speichern": die einzige primäre Aktion des Editors. `saving` zeigt den Spinner, solange der Aufruf läuft
/// (`IsBusy`, ledger-gy77x, geht vor der Sperre); ohne speicherbaren Entwurf ist der Knopf gesperrt. `KeepsFocus`
/// (design-system-bh4kx): der Tipp nimmt dem Feld den Fokus nicht, am Handy bleibt die Tastatur bis zur Antwort offen,
/// nach einer Ablehnung tippt man gleich weiter. `fullWidth` für das Handy.
let private saveButtonWith (props: Button.ButtonProps) (canSave: bool) (saving: bool) (onSave: unit -> unit) : ReactElement =
    Button.view
        { props with
            Text = saveLabel
            Variant = Button.Primary
            IsBusy = saving
            IsDisabled = not canSave
            KeepsFocus = true
            OnClick = onSave }

let saveButton (fullWidth: bool) (canSave: bool) (saving: bool) (onSave: unit -> unit) : ReactElement =
    saveButtonWith { Button.defaultProps with FullWidth = fullWidth } canSave saving onSave

/// "Abbrechen" im Fuß neben "Speichern": ohne Füllung (`Outline`, Styleguide §2), über die volle Breite seiner Spalte.
let cancelButton (saving: bool) (onCancel: unit -> unit) : ReactElement =
    Button.view
        { Button.defaultProps with
            Text = cancelLabel
            Variant = Button.Outline
            IsDisabled = saving
            ClassName = Some "w-full"
            OnClick = onCancel }

/// Die Meldung eines abgelehnten Speicherns als Zeile über "Speichern" (§7.13 Platz 2), aufgebaut wie „Nicht
/// geändert“ im Sheet „Betrag“: vorne, was nicht geschah („Aufteilung nicht gespeichert“), dahinter der Grund. Der
/// Text kommt als „Was: Grund“ aus dem Kassenbuch; ohne Doppelpunkt steht er ganz vorne.
let saveErrorMessage (text: string) : Feedback.Message =
    match text.IndexOf(": ", System.StringComparison.Ordinal) with
    | i when i > 0 ->
        { Tone = Feedback.Tone.Error; Action = text.Substring(0, i); Detail = Some (text.Substring(i + 2)); Act = None }
    | _ -> { Tone = Feedback.Tone.Error; Action = text; Detail = None; Act = None }

/// Ein abgelehntes Speichern bei offenem Editor (ledger-ng110, design-system-bh4kx): `Feedback.sheetLine` mit Ton
/// Fehler direkt über "Speichern", im Fuß des Panels wie im Fuß des Sheets, damit es ohne Scrollen im Bild steht.
/// Ohne Fehler nichts.
let saveError (message: string option) : ReactElement =
    match message with
    | Some text ->
        Html.div [
            prop.custom ("data-testid", "split-save-error")
            prop.children [ Feedback.sheetLine (saveErrorMessage text) ]
        ]
    | None -> Html.none

/// Die Fußleiste im Seitenpanel (PC): "Abbrechen" und "Speichern", haftend am unteren Rand des
/// scrollenden Bereichs (der Aufrufer stellt sie als letztes Kind hinein), darüber ein Speicherfehler.
/// Am Handy steht nur `saveButton` im Footer des Sheets, der Rückweg läuft über das Sheet.
let footer (error: string option) (canSave: bool) (saving: bool) (onCancel: unit -> unit) (onSave: unit -> unit) : ReactElement =
    Html.div [
        prop.custom ("data-testid", "split-footer")
        prop.className $"sticky bottom-0 flex flex-col gap-2 border-t {Borders.default'} {Backgrounds.dark} px-4 py-3"
        prop.children [
            saveError error
            Html.div [
                // Das Knopfpaar über die volle Breite wie im Fuß von "Betrag" (ledger-gy77x).
                prop.className "grid grid-cols-2 gap-3"
                prop.children [
                    cancelButton saving onCancel
                    saveButtonWith { Button.defaultProps with ClassName = Some "w-full" } canSave saving onSave
                ]
            ]
        ]
    ]

/// Der Fuß des Sheets am Handy: "Speichern" über die volle Breite, darüber ein Speicherfehler.
let sheetFooter (error: string option) (canSave: bool) (saving: bool) (onSave: unit -> unit) : ReactElement =
    Html.div [
        prop.className "flex w-full flex-col gap-2"
        prop.children [ saveError error; saveButton true canSave saving onSave ]
    ]
