/// Die Karte „Erwartete Einnahmen“ in den Einstellungen und das Formular „Jeden Monat erwarten“, in der Karte und an einer
/// Buchung im Kassenbuch (budgeting-sctz7, Skizze `design/skizzen/budgeting-wht0m/`). Logik und Texte der Regeln stehen in
/// `Components.Settings.ExpectedIncomes`.
module Components.Settings.ExpectedIncomesView

open Feliz
open Shared.Budgeting
open Types
open Client.DesignSystem
open Client.DesignSystem.Tokens
open Components.Settings.ExpectedIncomes

let introText =
    "Geld, das sicher jeden Monat kommt und das du schon verplanst, bevor es da ist. Deckt es ein Minus in „Zu verteilen“, ist Buddy gelb statt rot. BB legt dafür keine Buchung an."

let emptyText = "Noch nichts hinterlegt. Du kannst sie auch direkt an einer Buchung im Kassenbuch anlegen."
let noCandidatesText = "Keine weiteren Eingänge."
let formTitle = "Jeden Monat erwarten"

let payeeHintText =
    "An diesem Payee erkennt BB, dass das Geld da ist. Ein Gehalt, das erst für den nächsten Monat gedacht ist, gehört nicht hierher."

/// „bis zum 20.“, der Anfang der zweiten Zeile.
let latestDayText (day: int) : string = $"bis zum {day}."

/// Marke und Ton für den Stand im laufenden Monat.
let statusBadge (state: ExpectedIncomeState) : string * Badge.BadgeVariant =
    match state with
    | IncomeOpen -> "offen", Badge.Warning
    | IncomeArrived arrived -> $"am {arrived.Day.Day}. gekommen", Badge.Success
    | IncomeMissed -> "ausgeblieben", Badge.Error

let private amountText (amount: Shared.Domain.Money) = Money.formatAmountText false true amount.Amount amount.Currency

// ============================================
// Formular
// ============================================

/// Enter im Namen geht zum Betrag. Enter im Betrag speichert am PC; am Handy schließt „Fertig“ nur die Tastatur, der Tag
/// steht noch darunter.
let private fieldKeys (onEnter: unit -> unit) = Some (NameFields.onKeys onEnter None)

let private inputState (error: string option) =
    match error with
    | Some text -> Input.Error text
    | None -> Input.Normal

let private formView (form: Form) (dispatch: Msg -> unit) =
    let saving = isSaving form
    let fieldError field = errorAt (AtField field) form
    let describedBy fieldId (error: string option) = error |> Option.map (fun _ -> Input.fieldErrorId fieldId)
    let nameError, amountError, dayError = fieldError NameField, fieldError AmountField, fieldError DayField
    Html.div [
        prop.custom ("data-testid", "settings-expected-form")
        prop.className "space-y-4"
        prop.children [
            match form.Place with
            | InCard ->
                // Fokusziel nach Auswahl und Stift (`FocusForm`), ohne Klick-Rahmen.
                Html.h3 [
                    prop.id formTitleId
                    prop.tabIndex -1
                    prop.className $"{Presets.blockTitle} scroll-mt-20 [&:focus:not(:focus-visible)]:outline-none"
                    prop.text formTitle
                ]
            | AtEntry _ -> ()

            Input.groupForWithHelp nameFieldId "Name" "So heißt sie in der Liste." nameError (
                Input.text {
                    Input.textInputDefaults with
                        Id = Some nameFieldId
                        TestId = Some "settings-expected-name"
                        Value = form.Name
                        OnChange = NameTyped >> dispatch
                        ReadOnly = saving
                        State = inputState nameError
                        AriaInvalid = nameError.IsSome
                        DescribedBy = describedBy nameFieldId nameError
                        AutoFocus = Viewport.isFinePointer ()
                        EnterKeyHint = Some "next"
                        OnKeyDown = fieldKeys (fun () -> Viewport.focusField $"#{amountFieldId}")
                        ClassName = Some "w-full"
                })

            Html.div [
                prop.className "grid gap-4 grid-cols-2"
                prop.children [
                    Input.groupFor amountFieldId "Betrag" amountError (
                        Input.text {
                            Input.textInputDefaults with
                                Id = Some amountFieldId
                                TestId = Some "settings-expected-amount"
                                Value = form.AmountText
                                OnChange = AmountTyped >> dispatch
                                ReadOnly = saving
                                InputMode = Some "decimal"
                                AriaInvalid = amountError.IsSome
                                DescribedBy = describedBy amountFieldId amountError
                                EnterKeyHint = Some "done"
                                OnKeyDown = fieldKeys (fun () -> if Viewport.isFinePointer () then dispatch SaveRequested)
                                ClassName = Some (Input.amountFieldClass false amountError.IsSome)
                        })
                    Input.groupForProps dayFieldId {
                        Label = "Kommt bis zum"
                        Required = false
                        Error = dayError
                        HelpText = form.LastArrival |> Option.map (fun day -> $"Zuletzt am {day.Day}.")
                        Children =
                            Input.select {
                                Input.selectDefaults with
                                    Id = Some dayFieldId
                                    TestId = Some "settings-expected-day"
                                    Value = string form.LatestDay
                                    OnChange = fun value ->
                                        match System.Int32.TryParse value with
                                        | true, day -> dispatch (DayChosen day)
                                        | false, _ -> ()
                                    Options = [ for day in 1..31 -> { Value = string day; Label = $"{day}."; Disabled = false } ]
                                    Disabled = saving
                                    State = inputState dayError
                                    DescribedBy = describedBy dayFieldId dayError
                                    ClassName = Some "w-full"
                            }
                    }
                ]
            ]

            Input.staticField "settings-expected-payee" "Kommt von" form.Payee
            match fieldError PayeeField with
            | Some text -> ErrorDisplay.inline' text
            | None -> ()
            Html.p [ prop.className $"{FontSizes.xs} leading-normal {Colors.textSecondary}"; prop.text payeeHintText ]

            match errorAt AboveButtons form, form.Save with
            | Some text, _ -> ErrorDisplay.inline' text
            | None, SaveUnclear reason -> ErrorDisplay.inlineAttention (saveUnclearText reason)
            | None, _ -> ()
            Form.buttonPair
                { Label = "Abbrechen"; Locked = saving; OnClick = fun () -> dispatch FormClosed }
                "Speichern"
                saving
                false
                (fun () -> dispatch SaveRequested)
        ]
    ]

/// Das Formular an einer Buchung im Kassenbuch, falls es dort offen ist. `inSheet`: am Handy im Sheet, sonst im Panel.
let entryForm (model: Model) (dispatch: Msg -> unit) (inSheet: bool) : EntryForm option =
    match model.Form with
    | Some ({ Place = AtEntry (_, subtitle) } as form) ->
        Some
            { Title = formTitle
              Head = LikeDetail subtitle
              OnBack = fun () -> dispatch FormClosed
              Body = [ Html.div [ prop.className (if inSheet then "pb-4" else "p-4"); prop.children [ formView form dispatch ] ] ]
              Footer = None }
    | _ -> None

// ============================================
// Liste
// ============================================

let private addButton (dispatch: Msg -> unit) =
    Html.div [
        prop.id addButtonSlotId
        prop.className "flex pt-1"
        prop.children [
            Button.view {
                Button.defaultProps with
                    Text = "Einnahme hinzufügen"
                    Variant = Button.Secondary
                    OnClick = fun () -> dispatch AddRequested
            }
        ]
    ]

let private incomeRow (model: Model) (view: ExpectedIncomeView) (dispatch: Msg -> unit) =
    let income = view.Income
    let id = string income.Id
    let removeState =
        if model.Removing = Some income.Id then Button.RowIconBusy
        elif model.Removing.IsSome then Button.RowIconLocked
        else Button.RowIconIdle
    let badgeText, badgeVariant = statusBadge view.State
    Html.li [
        prop.key id
        prop.custom ("data-testid", "settings-expected-row")
        prop.custom ("data-income", id)
        prop.className (
            $"flex items-center gap-2 py-2 min-h-14 border-b {Borders.subtle}"
            + (if model.Flash = Some income.Id then " " + Feedback.flash else "")
        )
        prop.children [
            Html.div [
                prop.className "flex-1 min-w-0"
                prop.children [
                    Html.div [
                        prop.className "flex items-baseline justify-between gap-3"
                        prop.children [
                            Truncate.text $"{FontSizes.body} {Colors.textPrimary}" income.Name
                            Html.span [
                                prop.className $"shrink-0 {Fonts.mono} tabular-nums {FontSizes.body} {Colors.textPrimary}"
                                prop.text (amountText income.Amount)
                            ]
                        ]
                    ]
                    Html.div [
                        // Unter 412 px rutscht die Marke in eine eigene Zeile, der Tag bleibt ganz.
                        prop.className "flex flex-wrap items-center justify-between gap-x-3 gap-y-1 pt-0.5"
                        prop.children [
                            Html.span [
                                yield! Truncate.props $"{FontSizes.xs} {Colors.textSecondary}" $"{latestDayText income.LatestDay} von {income.Payee}"
                                prop.children [
                                    Html.text (latestDayText income.LatestDay)
                                    Html.span [ prop.className "hidden md:inline"; prop.text $" von {income.Payee}" ]
                                ]
                            ]
                            Badge.viewWithTestId "settings-expected-status" { Badge.defaultProps with Text = badgeText; Variant = badgeVariant }
                        ]
                    ]
                ]
            ]
            // Am Handy 8 px zwischen den Flächen (§7.15): Entfernen wirkt sofort.
            Html.div [
                prop.className "flex shrink-0 gap-2 md:gap-0"
                prop.children [
                    Button.rowIconAction
                        "settings-expected-edit"
                        $"{income.Name} bearbeiten"
                        Button.RowIconIdle
                        (Icons.edit Icons.Row Icons.Inherit)
                        (fun () -> dispatch (EditRequested income.Id))
                    Button.rowIconAction
                        "settings-expected-remove"
                        $"{income.Name} entfernen"
                        removeState
                        (Icons.x Icons.Row Icons.Inherit)
                        (fun () -> dispatch (Remove income.Id))
                ]
            ]
        ]
    ]

let private incomeList (model: Model) (views: ExpectedIncomeView list) (dispatch: Msg -> unit) =
    React.Fragment [
        if views.IsEmpty then
            Html.div [
                prop.custom ("data-testid", "settings-expected-empty")
                prop.className "space-y-3"
                prop.children [
                    Html.p [ prop.className $"{FontSizes.compact} {Colors.textMuted}"; prop.text emptyText ]
                    addButton dispatch
                ]
            ]
        else
            Html.ul [
                prop.ariaLabel "Erwartete Einnahmen"
                prop.children [ for view in views do incomeRow model view dispatch ]
            ]
        match model.StaleRead with
        | Some reason -> ErrorDisplay.inlineAttention (staleReadText reason)
        | None -> ()
        match model.RemoveFailure with
        | Some (Client.CallRefused reason) -> ErrorDisplay.inline' reason
        | Some (Client.CallBroken reason) -> ErrorDisplay.inlineAttention (removeUnclearText reason)
        | None -> ()
        if not views.IsEmpty then addButton dispatch
    ]

// ============================================
// Auswahl der Eingänge
// ============================================

let private candidateRow (candidate: IncomeCandidate) (dispatch: Msg -> unit) =
    Html.li [
        prop.key candidate.Payee
        prop.children [
            Html.button [
                prop.type'.button
                prop.custom ("data-testid", "settings-expected-pick")
                prop.className (
                    $"w-full flex items-center gap-2.5 px-1 py-2.5 min-h-14 text-left border-b {Borders.subtle} "
                    + "hover:bg-surface-hover active:bg-surface-hover"
                )
                prop.onClick (fun _ -> dispatch (CandidateChosen candidate))
                prop.children [
                    Html.span [
                        prop.className "flex-1 min-w-0"
                        prop.children [
                            Truncate.text $"block {ListRoles.primary}" candidate.Payee
                            Html.span [
                                prop.className $"block {ListRoles.secondary}"
                                prop.text $"{dayMonthLabel candidate.Date} · {candidate.AccountName}"
                            ]
                        ]
                    ]
                    Html.span [
                        prop.className $"shrink-0 {Fonts.mono} tabular-nums {ListRoles.primarySize} font-medium {Colors.successSoft}"
                        prop.text (Money.entryAmountText candidate.Amount.Amount candidate.Amount.Currency)
                    ]
                    Icons.chevronRight Icons.XS Icons.Muted
                ]
            ]
        ]
    ]

let private candidateChoice (candidates: RemoteData<IncomeCandidate list>) (dispatch: Msg -> unit) =
    Html.div [
        prop.custom ("data-testid", "settings-expected-choose")
        prop.ariaBusy (match candidates with NotAsked | Loading -> true | Success _ | Failure _ -> false)
        prop.className "space-y-3"
        prop.children [
            Html.div [
                Html.h3 [ prop.className Presets.blockTitle; prop.text "Welche Einnahme kommt jeden Monat?" ]
                Html.p [
                    prop.className $"{FontSizes.xs} {Colors.textSecondary}"
                    prop.text "Eingänge der letzten zwei Monate, jeder Payee einmal."
                ]
            ]
            match candidates with
            | NotAsked
            | Loading -> Loading.cardSkeleton ()
            | Failure reason ->
                ErrorDisplay.cardCompact $"Eingänge konnten nicht geladen werden: {reason}" (Some (fun () -> dispatch AddRequested))
            | Success [] -> Html.p [ prop.className $"{FontSizes.compact} {Colors.textMuted}"; prop.text noCandidatesText ]
            | Success candidates ->
                Html.ul [ prop.ariaLabel "Eingänge"; prop.children [ for candidate in candidates do candidateRow candidate dispatch ] ]
            Html.div [
                prop.className "flex"
                prop.children [
                    Button.view {
                        Button.defaultProps with
                            Text = "Abbrechen"
                            Variant = Button.Outline
                            OnClick = fun () -> dispatch ChoiceCancelled
                    }
                ]
            ]
        ]
    ]

/// Der Inhalt der Karte unter ihrem Kopf.
let body (model: Model) (dispatch: Msg -> unit) =
    Html.div [
        prop.className "p-4 space-y-3"
        prop.children [
            Html.p [ prop.className $"{FontSizes.xs} leading-normal {Colors.textSecondary}"; prop.text introText ]
            match cardContent model with
            | IncomeForm form -> formView form dispatch
            | CandidateChoice candidates -> candidateChoice candidates dispatch
            | IncomeList ->
                match model.Incomes with
                | NotAsked
                | Loading -> Loading.cardSkeleton ()
                | Failure reason ->
                    ErrorDisplay.cardCompact $"Erwartete Einnahmen konnten nicht geladen werden: {reason}" (Some (fun () -> dispatch Load))
                | Success views -> incomeList model views dispatch
        ]
    ]
