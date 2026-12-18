/// Die View des Target-Formulars (budgeting-r7k2m): Rhythmus, Betrag und Datum, Speichern, Entfernen und die
/// Rückfragen, am PC als `Modal`, im Sheet als `BottomSheet`. Sie nimmt nur Props mit Rückrufen und kennt das
/// Modell der Budget-Seite nicht. Nutzer sind der Tab Target (`TargetEditView`) und die Seite Targets prüfen
/// (ADR 0082 Punkt 11). Was erscheint und was gesperrt ist, sagt der Kern `TargetFormCore`.
module Components.Budget.TargetFormView

open Feliz
open Shared.Domain
open Shared.Budgeting
open Components.Budget.TargetFormCore
open Components.Budget.MonthView
open Client.DesignSystem
open Client.DesignSystem.Tokens

/// Was die View des Formulars braucht: gezeigtes Target, Formular, Sperrlage, Panel oder Sheet und die
/// Rückrufe für jede Bedienung.
type TargetFormProps = {
    /// Das gezeigte Target, `None` zum Anlegen (budgeting-xp46a).
    Shown: Target option
    Form: TargetForm
    Locks: TargetFormLocks
    /// Am PC im Panel: Rückfragen als `Modal`, das Datum in eigener Zeile. Sonst im Sheet.
    IsPanel: bool
    /// Status und Fehlbetrag unter den Feldern, `Html.none` ohne.
    Status: ReactElement
    /// Der Pause-Knopf vor "Target entfernen", `Html.none` ohne.
    Pause: ReactElement
    /// Die Zeile des Sheets über "Target speichern" (budgeting-kyxjj), `None` ohne. Sie geht einer Absage des Formulars
    /// vor (`formSaveLine`).
    SheetLine: ReactElement option
    /// Ein Satz unter Betrag und Datum über die volle Breite, etwa der Vorschlag auf der Seite Targets prüfen
    /// (budgeting-c4ve4).
    AmountNote: string option
    /// Der Betrag leuchtet kurz (`Feedback.flash`), etwa nachdem „Erneut senden“ am Target gelang (budgeting-sx9v5).
    /// `None` ohne Leuchten.
    AmountFlash: Components.Budget.Types.AvailableFlash option
    OnAmountChanged: string -> unit
    OnDateChanged: DateField.DateEntry -> unit
    OnRhythmChanged: TargetFrequency -> unit
    /// „Zurücklegen“ oder „Auffüllen bis“ gewählt (budgeting-m4r3z).
    OnSetAsideChanged: SetAsideChoice -> unit
    /// Wochentag gewählt, 0 Sonntag bis 6 Samstag (budgeting-eh8xe).
    OnWeekdayChanged: int -> unit
    /// Tipp auf das Feld Wochentag: die kurze Auswahl öffnen (budgeting-h2brj).
    OnOpenWeekdayChoice: unit -> unit
    /// Esc, „Zurück“ oder Schließen in der Auswahl: zu, ohne Wahl.
    OnCloseWeekdayChoice: unit -> unit
    OnSave: unit -> unit
    OnConfirmChange: unit -> unit
    OnCancelChange: unit -> unit
    OnAskRemove: unit -> unit
    OnConfirmRemove: unit -> unit
    OnCancelRemove: unit -> unit
}

let figure (testId: string) (label: string) (text: string) =
    Html.div [
        prop.custom ("data-testid", testId)
        prop.className "flex flex-col gap-1 min-w-0"
        prop.children [
            Html.span [ prop.className ListRoles.groupHeader; prop.text label ]
            Html.span [ prop.className ListRoles.primary; prop.text text ]
        ]
    ]

/// "Auffüllen bis" als Text, in beiden Ansichten gleich.
let refillFact (target: Target) =
    match refillText target with
    | Some text -> figure "target-refill" "Ansparen" text
    | None -> Html.none

/// Wohin der Fokus nach einer Rückfrage im Sheet geht (budgeting-g2ty9, F3): auf den Knopf, der sie
/// geöffnet hat. Er steht nach dem Schließen wieder an ihrer Stelle, nach dem Bestätigen dreht er.
let private removeButtonSelector = "[data-testid='target-remove'] button"
let private saveButtonSelector = "[data-testid='target-save'] button"

/// Die Bestätigung für "Target entfernen": am PC `Modal.confirmDanger`, am Handy im Sheet
/// `BottomSheet.confirmDanger` mit denselben Texten.
let private removeConfirm (props: TargetFormProps) =
    let form = props.Form
    let isPanel = props.IsPanel
    let title = "Target entfernen?"
    let message = "Das Target wird entfernt. Der Fehlbetrag entfällt."
    if isPanel then
        Modal.confirmDanger
            form.ConfirmingRemove
            title
            message
            "Entfernen"
            props.OnConfirmRemove
            props.OnCancelRemove
    elif form.ConfirmingRemove then
        Html.div [
            prop.custom ("data-testid", "target-remove-confirm")
            prop.children [
                BottomSheet.confirmDanger
                    { Title = title
                      Message = message
                      ConfirmText = "Entfernen"
                      OnConfirm = props.OnConfirmRemove
                      OnCancel = props.OnCancelRemove
                      ReturnFocus = Some removeButtonSelector }
            ]
        ]
    else
        Html.none

/// Die Warnung vor einem Wechsel der Art mit Verlusten: am PC `Modal.confirm`, am Handy `BottomSheet.confirm`
/// im Sheet, mit denselben Texten (budgeting-xp46a).
let private changeConfirm (props: TargetFormProps) =
    let form = props.Form
    let isPanel = props.IsPanel
    match props.Shown with
    | None -> Html.none
    | Some target ->
        let title = targetChangeTitle target form
        let message = targetChangeWarningText target form
        if isPanel then
            Modal.confirm
                form.ConfirmingChange
                title
                message
                "Wechseln"
                props.OnConfirmChange
                props.OnCancelChange
        elif form.ConfirmingChange then
            Html.div [
                prop.custom ("data-testid", "target-change-confirm")
                prop.children [
                    BottomSheet.confirm
                        { Title = title
                          Message = message
                          ConfirmText = "Wechseln"
                          OnConfirm = props.OnConfirmChange
                          OnCancel = props.OnCancelChange
                          ReturnFocus = Some saveButtonSelector }
                ]
            ]
        else
            Html.none

/// Der Rhythmus als `Segmented`: Monat, Woche, Jahr (budgeting-xp46a). Hat das Target einen Rhythmus, den BB
/// nicht herstellen kann, ist kein Segment aktiv und der Rhythmus steht darüber als Text. Solange das
/// Speichern läuft, ist er gesperrt wie Betrag und Datum (budgeting-g2ty9, X3).
let private rhythmChoice (props: TargetFormProps) =
    let shown = props.Shown
    let active = targetRhythmValue shown props.Form
    let locked = formFieldsLocked props.Locks
    let segment (label: string) (frequency: TargetFrequency) : Segmented.Segment =
        { Segmented.segment label (active = Some frequency) (fun () -> props.OnRhythmChanged frequency) with
            Disabled = locked }
    Input.groupSimple "Rhythmus" (
        Html.div [
            prop.custom ("data-testid", "target-rhythm-choice")
            prop.className "flex flex-col gap-1"
            prop.children [
                match shown, active with
                | Some target, None ->
                    match target.Rhythm with
                    | NoRhythm -> ()
                    | rhythm -> figure "target-rhythm" "Bisher" (rhythmWordText rhythm)
                | _ -> ()
                Segmented.view
                    "target-rhythm-segment"
                    "Rhythmus des Targets"
                    [ segment "Monat" Monthly; segment "Woche" Weekly; segment "Jahr" Yearly ]
            ]
        ]
    )

/// Der Satz über dem Feld „Ansparen“, wenn das Target keine Wahl trägt (budgeting-m4r3z): der Server rechnet dann mit
/// dem Übertrag wie bei „Auffüllen bis“.
[<Literal>]
let SetAsideUnsetText = "nicht festgelegt, BB rechnet wie Auffüllen bis"

/// Das Feld „Ansparen“ als zweites `Segmented` unter dem Rhythmus (budgeting-m4r3z): „Zurücklegen“ oder „Auffüllen
/// bis“, derselbe Baustein wie der Rhythmus. Nur bei NEED mit Rhythmus (`targetSetAsideField`); ohne Wahl der Regel ist
/// kein Segment aktiv und darüber steht wie beim Rhythmus „Bisher“ (`SetAsideUnsetText`). Gesperrt wie der Rhythmus.
let private setAsideChoice (props: TargetFormProps) (field: SetAsideField) =
    let segment (label: string) (setAside: SetAsideChoice) : Segmented.Segment =
        { Segmented.segment label (field.Value = Some setAside) (fun () -> props.OnSetAsideChanged setAside) with
            Disabled = field.Locked }
    Input.groupSimple "Ansparen" (
        Html.div [
            prop.custom ("data-testid", "target-set-aside-choice")
            prop.className "flex flex-col gap-1"
            prop.children [
                if field.Value.IsNone then figure "target-set-aside" "Bisher" SetAsideUnsetText
                Segmented.view
                    "target-set-aside-segment"
                    "Ansparen des Targets"
                    [ segment "Zurücklegen" SetAside; segment "Auffüllen bis" RefillUpTo ]
            ]
        ]
    )

/// Das Feld Wochentag, als Selektor für die Rückkehr des Fokus aus der Auswahl (§7.8 Punkt 6).
let private weekdayFieldSelector = "[data-testid='target-weekday-field']"

/// Der Wochentag eines wöchentlichen Targets als Auswahlfeld (budgeting-h2brj, §7.5: sieben feste Optionen sind
/// ein Auswahlfeld). Was es zeigt, sagt `targetWeekdayField`: den Tag ausgeschrieben, ohne Tag „Wochentag wählen“
/// in Gelb, gesperrt wie der Rhythmus. Ohne Tag ist Speichern gesperrt (`targetFormState`), vorbelegt wird nichts.
let private weekdayField (props: TargetFormProps) (field: WeekdayField) =
    Html.div [
        prop.custom ("data-testid", "target-weekday-choice")
        prop.children [
            Input.requiredSelectField
                field.Locked
                "target-weekday-field"
                "Wochentag"
                field.Day
                WeekdayPlaceholderText
                field.Open
                props.OnOpenWeekdayChoice
        ]
    ]

/// Die kurze Auswahl des Wochentags (budgeting-h2brj, wie die Gruppe in „Kategorie bearbeiten“, G13): sieben Zeilen,
/// Montag zuerst, die gewählte mit Haken. Am PC steht der Fokus beim Öffnen auf ihr, ↑↓ und Enter (§7.9); Esc schließt
/// nur die Auswahl und verbraucht die Taste (§7.8 Punkt 4), der Fokus geht zurück aufs Feld. Am Handy steht sie im
/// Sheet anstelle des Formulars (§7.15), oben „Zurück“; die Hülle dafür baut `weekdayChoiceInSheet`.
let weekdayChoice (props: TargetFormProps) (inSheet: bool) =
    let chosen = targetWeekdayValue props.Shown props.Form
    Html.div [
        prop.custom ("data-testid", "target-weekday-choice-list")
        prop.className "flex flex-col gap-2"
        prop.onKeyDown (fun e ->
            if e.key = "Escape" then
                e.preventDefault ()
                e.stopPropagation ()
                props.OnCloseWeekdayChoice ())
        prop.children [
            if inSheet then
                Html.div [
                    prop.className "flex"
                    prop.children [ PageHeader.backButtonFor (Some "Zurück zum Target") props.OnCloseWeekdayChoice ]
                ]
            Html.div [
                // Die Karte wie die Auswahl der Gruppe (`CategoriesView`, Prototyp `cegroup`).
                prop.className "rounded-2xl border border-border-subtle bg-surface-card overflow-clip"
                prop.children [
                    PickerParts.ShortChoiceFor "target-weekday-options" (Some weekdayFieldSelector) [
                        for _, day in weekdays ->
                            React.KeyedFragment (
                                day,
                                [ PickerParts.shortChoiceRow
                                      (weekdayText day)
                                      None
                                      (chosen = Some day)
                                      (fun () ->
                                          // Im Sheet steht danach das Formular an derselben Stelle: ein später
                                          // synthetischer Klick soll dort nichts treffen (ADR 0005).
                                          if inSheet then Viewport.swallowNextClick 350
                                          props.OnWeekdayChanged day) ]
                            )
                    ]
                ]
            ]
        ]
    ]

/// Die Auswahl am PC: ein Dialog in der Mitte (§7.6, eine Auswahl ist ein Dialog), wie die Gruppe.
let private weekdayChoiceDialog (props: TargetFormProps) =
    match targetWeekdayField props.Shown props.Locks props.Form with
    | Some field when field.Open && props.IsPanel ->
        Modal.view
            { Modal.defaultProps with
                IsOpen = true
                OnClose = props.OnCloseWeekdayChoice
                Size = Modal.Small
                Title = Some "Wochentag" }
            [ Modal.body [ weekdayChoice props false ] ]
    | _ -> Html.none

/// Die Auswahl des Wochentags samt Hülle, wenn sie am Handy offen steht: dann zeigt das Sheet sie anstelle des
/// Formulars (§7.15). Beide Sheets (Inspector, Targets prüfen) setzen sie so ein. `None` sonst.
let weekdayChoiceInSheet (props: TargetFormProps) : ReactElement option =
    if not props.IsPanel && targetWeekdayField props.Shown props.Locks props.Form |> Option.exists (fun f -> f.Open) then
        Some (Html.div [ prop.className "py-2"; prop.children [ weekdayChoice props true ] ])
    else
        None

let private amountField (props: TargetFormProps) =
    let target = props.Shown
    let form = props.Form
    let hint = targetAmountHint target form
    let lit = props.AmountFlash |> Option.exists (fun f -> f.On)
    Input.groupSimple "Target" (
        Html.div [
            prop.custom ("data-testid", "target-amount")
            prop.className "flex flex-col gap-1"
            prop.children [
                // Die Hülle trägt das Leuchten; sitzt `feedback-flash` direkt über `.input-field`, leuchtet das Feld
                // selbst (budgeting-sx9v5). Kein Schlüssel je Leuchten: er baute das Feld neu und nähme ihm den Fokus.
                // Das Leuchten endet nach `availableFlashMs`, das nächste setzt die Klasse neu.
                Html.div [
                    prop.custom ("data-testid", "target-amount-value")
                    prop.custom ("data-flash", lit)
                    prop.className (if lit then Feedback.flash else "")
                    prop.children [
                        Input.text
                            { Input.textInputDefaults with
                                Value = targetAmountText target form
                                OnChange = props.OnAmountChanged
                                InputMode = Some "decimal"
                                AriaLabel = Some "Target"
                                ReadOnly = formFieldsLocked props.Locks
                                DescribedBy = (if hint.IsSome then Some "target-amount-hint-text" else None)
                                AriaInvalid = hint.IsSome
                                ClassName = Some (Input.amountFieldClass false hint.IsSome) }
                    ]
                ]
                match hint with
                | Some text ->
                    Html.div [
                        prop.custom ("data-testid", "target-amount-hint")
                        prop.children [ invalidHint "target-amount-hint-text" text ]
                    ]
                | None -> ()
            ]
        ]
    )

/// Der Satz unter einem Knopf, den eine Pause derselben Kategorie sperrt (budgeting-f8w2n).
let private waitHint (testId: string) (text: string option) : ReactElement =
    match text with
    | Some text ->
        Html.p [
            prop.custom ("data-testid", testId)
            prop.className ListRoles.secondary
            prop.text text
        ]
    | None -> Html.none

/// „Target speichern“ oder „Target anlegen“. Gesperrt nach `formSaveButton`, also auch, solange die Rückfrage zum
/// Wechsel der Art offen steht (`formCanSave`).
let private saveButton (props: TargetFormProps) =
    let save = formSaveButton props.Shown props.Locks props.Form
    Button.view
        { Button.defaultProps with
            Text = (if props.Shown.IsSome then "Target speichern" else "Target anlegen")
            Variant = Button.Primary
            IsBusy = save.Busy
            IsDisabled = save.Disabled
            ClassName = Some $"w-full {TouchTargets.sheetMinHeight}"
            OnClick = props.OnSave }

/// Die Hinweise unter dem Knopf: warum er wartet, und „Inzwischen geändert“.
let private saveHints (props: TargetFormProps) : ReactElement list =
    [ waitHint "target-save-wait" (formSaveWaitHint props.Shown props.Locks props.Form)
      match props.Form.Notice with
      // Inzwischen geändert ist kein Fehler: der Tab zeigt BBs Stand, gelb wie andere offene Hinweise der
      // Budget-Seite (ADR 0075).
      | Some TargetChangedMeanwhileNotice ->
          Html.div [
              prop.custom ("data-testid", "target-changed-meanwhile")
              prop.children [ ErrorDisplay.notice (targetNoticeText TargetChangedMeanwhileNotice) ]
          ]
      | Some (TargetRejectedNotice _)
      | None -> () ]

/// Platz 2 aus §7.13: die eine Zeile über dem Hauptknopf, rot eine Absage (budgeting-kyxjj).
let private saveLine (props: TargetFormProps) : ReactElement =
    match formSaveLine props.SheetLine.IsSome props.Form.Notice with
    | SheetLineAbove -> props.SheetLine |> Option.defaultValue Html.none
    | RejectionAbove text ->
        Html.div [
            prop.custom ("data-testid", "target-error")
            prop.children [ Feedback.sheetLine { Tone = Feedback.Tone.Error; Action = text; Detail = None; Act = None } ]
        ]
    | NothingAbove -> Html.none

/// Die Zeile über dem Hauptknopf, dann „Target speichern“ oder „Target anlegen“ mit seinen Hinweisen. Am PC im Fluss
/// des Formulars, am Handy im festen Fuß des Sheets (`sheetFooter`, Entscheidung Roman 2026-12-11, budgeting-m4r3z).
let private saveSection (props: TargetFormProps) : ReactElement list =
    [ saveLine props
      Html.div [
          prop.custom ("data-testid", "target-save")
          prop.className "flex flex-col gap-2"
          prop.children (saveButton props :: saveHints props)
      ] ]

/// Der feste Fuß des Sheets am Handy (budgeting-m4r3z): die Zeile über dem Hauptknopf und „Target speichern“, damit
/// der Knopf ohne Scrollen erreichbar bleibt, auch mit dem Feld „Ansparen“ und bei offener Tastatur. Der Inhalt
/// darüber scrollt, die Rückfragen stehen dort im Fluss (Styleguide `BottomSheet.confirm`). Mit `onCancel` steht links
/// „Abbrechen“ (`Button.Outline`) neben dem Hauptknopf, als Paar wie im Fuß des Regel-Formulars (§5,
/// `Form.submitButtonBlock`). `None`, solange „Target entfernen?“ offen steht (`formFooterShown`): dann ist der Fuß leer.
let sheetFooter (props: TargetFormProps) (onCancel: (unit -> unit) option) : ReactElement list option =
    if not (formFooterShown props.Form) then None
    else
        let body =
            match onCancel with
            | None -> saveSection props
            | Some cancel ->
                [ saveLine props
                  Html.div [
                      prop.className "grid w-full grid-cols-2 items-start gap-3"
                      prop.children [
                          Html.div [
                              prop.custom ("data-testid", "target-check-cancel")
                              prop.children [
                                  Button.view
                                      { Button.defaultProps with
                                          Text = "Abbrechen"
                                          Variant = Button.Outline
                                          ClassName = Some $"w-full {TouchTargets.sheetMinHeight}"
                                          OnClick = cancel }
                              ]
                          ]
                          Html.div [ prop.custom ("data-testid", "target-save"); prop.children [ saveButton props ] ]
                      ]
                  ]
                  yield! saveHints props ]
        Some [ Html.div [
                   prop.custom ("data-testid", "target-sheet-footer")
                   prop.className "flex flex-col gap-2 w-full"
                   prop.children body
               ] ]

/// Laufender Monat (budgeting-k8wq3, Reihenfolge budgeting-r3wq8): der gelbe Hinweis zu YNAB oben, dann
/// der Rhythmus als `Segmented` (budgeting-xp46a), bei NEED mit Rhythmus darunter „Ansparen“ (budgeting-m4r3z), Betrag
/// und Datum, Status und Fehlbetrag (`status`), am PC die Zeile mit einer Absage, "Target speichern" mit dem Hinweis
/// "Inzwischen geändert" darunter (am Handy steht das im festen Fuß des Sheets, `sheetFooter`), der Pause-Knopf
/// (`pause`), "Target entfernen" und am Ende die Rückfragen. Ohne Target (`shown = None`, budgeting-xp46a) dieselben Felder mit "Target anlegen",
/// ohne Entfernen. Status und Pause gibt der Nutzer als fertige Elemente hinein, `Html.none` ohne.
let view (props: TargetFormProps) =
    let shown = props.Shown
    let form = props.Form
    let isPanel = props.IsPanel
    React.Fragment [
        rhythmChoice props
        match targetSetAsideField shown props.Locks form with
        | Some field -> setAsideChoice props field
        | None -> ()
        match targetWeekdayField shown props.Locks form with
        | Some field -> weekdayField props field
        | None -> ()
        Html.div [
            // Im 340-px-Panel am PC steht das Datum in eigener Zeile, sonst schnitte das Feld den Platzhalter ab
            // (budgeting-g2ty9, X6). Am Handy bekommt das Datum mit dem 48-px-Kalenderknopf den größeren Teil
            // (infrastructure-nx14s), Target speichern bleibt so im 500-px-Sheet ohne Scrollen (budgeting-k8wq3).
            prop.className (if isPanel then "grid grid-cols-1 gap-3" else "grid grid-cols-[1fr_2fr] gap-3")
            prop.children [
                amountField props
                // Bei wöchentlich kein Datum, bei monatlich und jährlich "Fällig am" (budgeting-d7r4k).
                if targetDateShown shown form then
                    let label = targetDateLabel (targetRhythmValue shown form)
                    Input.groupSimple label (
                        Html.div [
                            prop.custom ("data-testid", "target-date")
                            prop.className "flex flex-col gap-1"
                            prop.children [
                                DateField.view
                                    { Value = targetDateValue shown form
                                      OnChange = props.OnDateChanged
                                      Invalid = targetDateInvalid form
                                      Disabled = false
                                      ReadOnly = formFieldsLocked props.Locks
                                      Label = targetDateAriaLabel (targetRhythmValue shown form)
                                      Id = None
                                      Text = None
                                      Flagged = false
                                      DescribedBy = None }
                                match targetDateHint shown form with
                                | Some text ->
                                    Html.p [
                                        prop.custom ("data-testid", "target-date-hint")
                                        prop.className ListRoles.secondary
                                        prop.text text
                                    ]
                                | None -> ()
                            ]
                        ]
                    )
                // Der Vorschlag der Seite Targets prüfen unter Betrag und Datum über die volle Breite, wie in der
                // Skizze in einer Zeile.
                match props.AmountNote with
                | Some text ->
                    Html.p [ prop.custom ("data-testid", "target-amount-note"); prop.className $"col-span-full {ListRoles.secondary}"; prop.text text ]
                | None -> ()
            ]
        ]
        props.Status
        // Am PC steht Speichern im Fluss, am Handy im festen Fuß des Sheets (`sheetFooter`, budgeting-m4r3z).
        if isPanel then yield! saveSection props
        props.Pause
        if shown.IsSome && (not form.ConfirmingRemove || isPanel) then
            let remove = formRemoveButton props.Locks form
            Html.div [
                prop.custom ("data-testid", "target-remove")
                prop.className "flex flex-col gap-2"
                prop.children [
                    Button.view
                        { Button.defaultProps with
                            Text = "Target entfernen"
                            Variant = Button.Danger
                            IsBusy = remove.Busy
                            IsDisabled = remove.Disabled
                            ClassName = Some $"w-full {TouchTargets.sheetMinHeight}"
                            OnClick = props.OnAskRemove }
                    waitHint "target-remove-wait" (formRemoveWaitHint props.Locks)
                ]
            ]
        removeConfirm props
        // Am PC ein `Modal`, am Handy am Ende des scrollenden Inhalts (Styleguide `BottomSheet.confirm`): „Abbrechen“
        // bekommt beim Öffnen den Fokus und scrollt so ins Bild, der Knopf im Fuß ist solange gesperrt.
        changeConfirm props
        weekdayChoiceDialog props
    ]
