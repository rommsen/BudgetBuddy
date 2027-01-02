/// Deutsches Datumsfeld (design-system-m7z9q): ein Textfeld "TT.MM.JJJJ" in
/// `Input.Small`-Maßen mit Kalender-Knopf. Der Knopf öffnet ein verstecktes natives
/// `<input type="date">`; dessen Auswahl schreibt das Datum deutsch ins Textfeld. Das
/// Textfeld bleibt immer bedienbar, auch wo der native Kalender fehlt.
///
/// Die Datumsrechnung steht in reinen Funktionen ohne Kultur und ohne
/// `DateTime.Parse`, damit .NET (Tests) und Fable (Browser) gleich rechnen.
module Client.DesignSystem.DateField

open System
open Feliz
open Fable.Core.JsInterop
open Client.DesignSystem.Tokens

// ============================================
// Reine Funktionen
// ============================================

/// Ergebnis einer Eingabe im Feld
type DateEntry =
    | EmptyDate
    | ValidDate of DateTime
    | InvalidDate of string

/// Hinweis unter einem Feld mit ungültiger Eingabe
let invalidHint = "Datum als TT.MM.JJJJ"

let private isDigits (s: string) : bool =
    s.Length > 0 && s |> Seq.forall (fun c -> c >= '0' && c <= '9')

/// Baut ein Datum aus Tag, Monat und Jahr; `None` bei unmöglichen Kombinationen
/// (31.02., Monat 13, Jahr 0).
let private tryMakeDate (year: int) (month: int) (day: int) : DateTime option =
    if year < 1 || year > 9999 || month < 1 || month > 12 || day < 1 then None
    elif day > DateTime.DaysInMonth(year, month) then None
    else Some (DateTime(year, month, day))

/// "07.10.2026" und "7.10.2026" ergeben ein Datum. "2026-10-07", "07.10.26",
/// "31.02.2026" und "" ergeben `None`.
let parseGermanDate (text: string) : DateTime option =
    let parts = text.Trim().Split('.')
    match parts with
    | [| d; m; y |] when isDigits d && isDigits m && isDigits y && d.Length <= 2 && m.Length <= 2 && y.Length = 4 ->
        tryMakeDate (int y) (int m) (int d)
    | _ -> None

/// "07.10.2026"
let formatGermanDate (d: DateTime) : string =
    sprintf "%02d.%02d.%04d" d.Day d.Month d.Year

/// "07.10.", ohne Jahr
let formatDayMonth (d: DateTime) : string =
    sprintf "%02d.%02d." d.Day d.Month

/// "2026-10-07" ergibt ein Datum, alles andere `None`
let private parseIsoDate (text: string) : DateTime option =
    match text.Trim().Split('-') with
    | [| y; m; d |] when isDigits d && isDigits m && isDigits y && d.Length = 2 && m.Length = 2 && y.Length = 4 ->
        tryMakeDate (int y) (int m) (int d)
    | _ -> None

/// "2026-10-07" ergibt "07.10.2026"; ein ungültiger Wert bleibt unverändert
let isoToGerman (iso: string) : string =
    match parseIsoDate iso with
    | Some d -> formatGermanDate d
    | None -> iso

/// "07.10.2026" ergibt `Some "2026-10-07"`
let germanToIso (german: string) : string option =
    parseGermanDate german
    |> Option.map (fun d -> sprintf "%04d-%02d-%02d" d.Year d.Month d.Day)

/// Leer (auch nur Leerzeichen), gültig oder ungültig
let classifyDateText (text: string) : DateEntry =
    if String.IsNullOrWhiteSpace text then EmptyDate
    else
        match parseGermanDate text with
        | Some d -> ValidDate d
        | None -> InvalidDate text

/// ISO-Wert für das versteckte native Feld ("" ohne Datum)
let isoForValue (value: DateTime option) : string =
    value |> Option.bind (fun d -> germanToIso (formatGermanDate d)) |> Option.defaultValue ""

/// Der Text, den das Feld für einen Eingangswert zeigt
let textForValue (value: DateTime option) : string =
    value |> Option.map formatGermanDate |> Option.defaultValue ""

/// Der Text, mit dem das Feld beginnt: der getippte Text des Aufrufers (`DateFieldProps.Text`), sonst der Text des
/// Werts. Hält der Aufrufer eine ungültige Eingabe, steht sie nach dem neuen Zeichnen wieder im Feld.
let initialText (value: DateTime option) (text: string option) : string =
    text |> Option.defaultValue (textForValue value)

/// Soll der Text dem Eingangswert nachziehen? Eigene Tippschritte bleiben stehen:
/// solange die Eingabe als ungültig gemeldet ist (`invalid`), ändert der Eingangswert
/// den Text nicht. Sonst zieht der Text nach, wenn er nicht zum Wert passt (Schnellwahl,
/// Zurücksetzen, Öffnen des Popovers).
let syncedText (value: DateTime option) (invalid: bool) (current: string) : string =
    if invalid then current
    else
        match value, classifyDateText current with
        | Some d, ValidDate cur when cur = d -> current
        | Some d, _ -> formatGermanDate d
        | None, EmptyDate -> current
        | None, _ -> ""

/// Die Id des Hinweises „Datum als TT.MM.JJJJ“ unter dem Textfeld mit der Id `fieldId`.
let hintId (fieldId: string) : string = $"{fieldId}-hint"

/// Wie das Textfeld seinen Fehler zeigt (factsheets-n5b2z): `Error` ist der rote Rand samt `aria-invalid`, `ShowsHint` der
/// eigene Hinweis darunter, `DescribedBy` die Ids für `aria-describedby` (der eigene Hinweis, dann die Meldung des
/// Aufrufers).
type FieldMarks = { Error: bool; ShowsHint: bool; DescribedBy: string option }

/// Die Fehlerzeichen aus `Invalid` (ungültige Eingabe, mit eigenem Hinweis), `Flagged` (Meldung beim Aufrufer, ohne
/// eigenen Hinweis) und `DescribedBy` des Aufrufers. Der eigene Hinweis trägt nur mit einer Id des Felds eine Id.
let fieldMarks (fieldId: string option) (invalid: bool) (flagged: bool) (describedBy: string option) : FieldMarks =
    let ownHint = if invalid then fieldId |> Option.map hintId else None
    { Error = invalid || flagged
      ShowsHint = invalid
      DescribedBy =
        match List.choose id [ ownHint; describedBy ] with
        | [] -> None
        | ids -> Some (String.Join(" ", ids)) }

// ============================================
// Baustein
// ============================================

type DateFieldProps = {
    /// Der Wert von außen (zum Beispiel der Entwurf des Zeitraum-Filters)
    Value: DateTime option
    /// Meldet jede Änderung des Textes als Eintrag
    OnChange: DateEntry -> unit
    /// Meldet der Aufrufer die Eingabe als ungültig? Steuert den Fehlerzustand.
    Invalid: bool
    /// Gesperrt: Textfeld und Kalender-Knopf nehmen keine Eingabe an (`disabled`, gedämpft).
    Disabled: bool
    /// Nur lesend, wie `Input.ReadOnly` (budgeting-g2ty9, F4): das Textfeld ist `readOnly`, der Kalender-Knopf
    /// `aria-disabled` und öffnet nichts. Beide behalten den Fokus, etwa während ein Speichern läuft.
    ReadOnly: bool
    /// Beschriftung für Screenreader und Kalender-Knopf
    Label: string
    /// Die Id des Textfelds, damit ein Label per `for` darauf zeigt (`Input.groupFor`, Styleguide §5). `None`: ohne Id.
    Id: string option
    /// Der getippte Text, den der Aufrufer für eine ungültige Eingabe hält: Damit beginnt das Feld, wenn es neu entsteht
    /// (`initialText`, factsheets-n5b2z). `None`: das Feld beginnt mit dem Text des Werts.
    Text: string option
    /// Fehlerzustand ohne eigenen Hinweis (factsheets-n5b2z): roter Rand und `aria-invalid`, die Meldung steht beim
    /// Aufrufer (etwa an der Feldgruppe, ein Jahr außerhalb 1900 bis 2999) und hängt über `DescribedBy` am Feld.
    Flagged: bool
    /// Die Id einer Meldung des Aufrufers für `aria-describedby`, wie `Input.TextInputProps.DescribedBy`. `None`: keine.
    DescribedBy: string option
}

/// Öffnet den nativen Kalender; ohne `showPicker()` (ältere Browser) greift das Feld
/// per `focus()` und `click()`.
let private openNativePicker (el: Browser.Types.HTMLInputElement) : unit =
    try
        el?showPicker ()
    with _ ->
        el.focus ()
        el.click ()

/// Die Klassen des Kalender-Knopfs. Gesperrt und nur lesend sieht er gedämpft aus wie das Textfeld daneben
/// (`Input`: `opacity-50 cursor-not-allowed` gesperrt, `opacity-60 cursor-default` nur lesend), Hover gibt es
/// nur, wenn er etwas tut (budgeting-g2ty9, F4).
let calendarButtonClass (disabled: bool) (readOnly: bool) : string =
    let baseClasses =
        $"shrink-0 inline-flex items-center justify-center rounded-lg {TouchTargets.minSize} md:min-w-[36px] md:min-h-[36px] {Backgrounds.dark} {Borders.default'} border transition-colors"
    if disabled then $"{baseClasses} opacity-50 cursor-not-allowed"
    elif readOnly then $"{baseClasses} opacity-60 cursor-default"
    else $"{baseClasses} hover:border-accent"

[<ReactComponent>]
let view (props: DateFieldProps) =
    let text, setText = React.useState (initialText props.Value props.Text)
    let nativeRef = React.useRef<Browser.Types.HTMLInputElement option> None
    let valueKey = textForValue props.Value

    // Der Eingangswert zieht den Text nach (Schnellwahl, Zurücksetzen, Öffnen).
    React.useEffect (
        (fun () ->
            let next = syncedText props.Value props.Invalid text
            if next <> text then setText next),
        [| box valueKey; box props.Invalid |]
    )

    let handleText (newText: string) =
        setText newText
        props.OnChange (classifyDateText newText)

    let handleNative (iso: string) =
        if not (String.IsNullOrEmpty iso) then
            let german = isoToGerman iso
            setText german
            props.OnChange (classifyDateText german)

    let marks = fieldMarks props.Id props.Invalid props.Flagged props.DescribedBy
    let state = if marks.Error then Input.Error invalidHint else Input.Normal

    Html.div [
        prop.className "relative space-y-1"
        prop.children [
            Html.div [
                prop.className "flex items-center gap-1.5"
                prop.children [
                    Html.div [
                        prop.className "min-w-0 flex-1"
                        prop.children [
                            Input.text { Input.textInputDefaults with
                                            Id = props.Id
                                            Value = text
                                            OnChange = handleText
                                            Placeholder = "TT.MM.JJJJ"
                                            Size = Input.Small
                                            State = state
                                            AriaInvalid = marks.Error
                                            DescribedBy = marks.DescribedBy
                                            Disabled = props.Disabled
                                            ReadOnly = props.ReadOnly
                                            ClassName = Some "w-full" }
                        ]
                    ]
                    Html.button [
                        prop.type' "button"
                        prop.disabled props.Disabled
                        if props.ReadOnly then prop.ariaDisabled true
                        prop.ariaLabel $"{props.Label}: Kalender öffnen"
                        prop.className (calendarButtonClass props.Disabled props.ReadOnly)
                        prop.onClick (fun _ ->
                            match nativeRef.current with
                            | Some el when not props.ReadOnly -> openNativePicker el
                            | _ -> ())
                        prop.children [ Icons.calendar Icons.SM Icons.Default ]
                    ]
                ]
            ]
            // Verstecktes natives Feld: nur Träger des Kalenders, kein Fokusziel.
            Html.input [
                prop.type' "date"
                prop.ref nativeRef
                prop.tabIndex -1
                prop.custom ("aria-hidden", "true")
                prop.className "absolute right-0 top-0 h-9 w-9 opacity-0 pointer-events-none"
                prop.value (isoForValue props.Value)
                prop.onChange (fun (iso: string) -> if not props.ReadOnly then handleNative iso)
            ]
            if marks.ShowsHint then
                Html.div [
                    match props.Id with
                    | Some fieldId -> prop.id (hintId fieldId)
                    | None -> ()
                    prop.className $"{FontSizes.xs} {Colors.error}"
                    prop.text invalidHint
                ]
        ]
    ]
