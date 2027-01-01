/// Der Tab Geld: Zuweisen, Holen und Abgeben, dazu die Offene Verschiebung (budgeting-c5w2n).
module Components.Budget.MovesView

open Feliz
open Fable.Core.JsInterop
open Shared.Domain
open Shared.Budgeting
open Types
open Components.Budget.Types
open Components.Budget.Month
open Components.Budget.Targets
open Components.Budget.Moves
open Components.Budget.Inspector
open Components.Budget.Pause
open Components.Budget.PauseView
open Client.DesignSystem
open Client.DesignSystem.Tokens
open Components.Budget.MonthView

/// Markiert den Inhalt beim Fokus: das nächste Zeichen ersetzt ihn.
let private selectAll (e: Browser.Types.FocusEvent) : unit =
    e.target?select ()

/// Führt die Tastenhandlung aus (`assignKeyAction`, `amountKeyAction`). Ein Enter oder Esc nimmt dem
/// Feld den Fokus, die Pfeiltasten gehen danach wieder (`pageListAction`).
let private fieldKeys (action: string -> FieldKeyAction) (dispatch: Msg -> unit) (e: Browser.Types.KeyboardEvent) : unit =
    let leaveField () = e.currentTarget?blur ()
    match action e.key with
    | KeepField -> ()
    | LeaveField msg ->
        msg |> Option.iter dispatch
        leaveField ()
    | CancelField msg ->
        // Auch für den Browser genommen: sonst schließt sein Watcher am Handy das Sheet mit (`CloseRequests`).
        e.preventDefault ()
        e.stopPropagation ()
        dispatch msg
        leaveField ()

/// Zählt nur, wenn der Fokus wirklich ging: beim Wechsel in ein anderes Programm bleibt das Feld das
/// aktive Element, ein Blick in einen Rechner speichert nicht.
let private focusLeft (e: Browser.Types.FocusEvent) : bool =
    not (obj.ReferenceEquals (Browser.Dom.document.activeElement, e.target))

let moneySwitch (tab: MoneyTabState) (dispatch: Msg -> unit) =
    let segment label mode =
        Segmented.segment label (tab.Mode = mode) (fun () -> dispatch (SwitchMoneyMode mode))
    Segmented.view "money-mode" "Modus" [ segment "Zuweisen" AssignMode; segment "Holen" TakeMode; segment "Abgeben" GiveMode ]

/// Ein Betragsfeld. `.input-field` setzt Farbe und Schrift ohne Layer, deshalb eigene Regeln (`styles.css`).
let private assignField (model: Model) (category: BudgetCategory) (tab: MoneyTabState) (dispatch: Msg -> unit) =
    Input.groupSimple "Zugewiesen" (
        Html.div [
            prop.custom ("data-testid", "assign-field")
            prop.children [
                Input.text
                    { Input.textInputDefaults with
                        Value = assignFieldText category tab
                        OnChange = AssignTextChanged >> dispatch
                        InputMode = Some "decimal"
                        ReadOnly = assignFieldReadOnly model
                        OnFocus = Some selectAll
                        OnBlur = Some (fun e -> if focusLeft e then dispatch AssignFieldLeft)
                        OnKeyDown = Some (fieldKeys assignKeyAction dispatch)
                        AriaLabel = Some "Zugewiesen"
                        DescribedBy = (if assignFieldInvalid tab then Some "assign-amount-hint" else None)
                        AriaInvalid = assignFieldInvalid tab
                        ClassName = Some (Input.amountFieldClass false (assignFieldInvalid tab)) }
            ]
        ]
    )

/// Fester Platz: das Sheet springt nicht, wenn die Vorschau erscheint.
let private previewSlot (month: BudgetMonth) (category: BudgetCategory) (tab: MoneyTabState) =
    Html.div [
        prop.custom ("data-testid", "assign-preview")
        prop.className "flex flex-col gap-0.5 min-h-10"
        prop.children [
            match assignPreview month category tab with
            | NoPreview -> ()
            | InvalidCalculation -> invalidHint "assign-amount-hint" AmountMath.InvalidCalculationText
            | AssignAfter (available, assigned, toBeBudgeted, verdict) ->
                Html.div [
                    prop.className ListRoles.mobileLine1
                    prop.children [
                        Html.span [ prop.className ListRoles.secondary; prop.text "Verfügbar danach" ]
                        Html.span [
                            prop.custom ("data-testid", "assign-available-after")
                            prop.children [ Money.afterAmount available.Amount available.Currency ]
                        ]
                    ]
                ]
                Html.div [
                    prop.className "flex flex-wrap items-baseline gap-x-1"
                    prop.children [
                        Html.span [
                            prop.className ListRoles.muted
                            prop.text $"Ergebnis {moneyText assigned} · Zu verteilen danach"
                        ]
                        toBeBudgetedAmount verdict toBeBudgeted
                    ]
                ]
        ]
    ]

let private assignSteps (dispatch: Msg -> unit) =
    Html.div [
        prop.custom ("data-testid", "assign-steps")
        prop.className "grid grid-cols-6 gap-1"
        prop.children [
            for label, delta in [ "-50", -50m; "-20", -20m; "-10", -10m; "+10", 10m; "+20", 20m; "+50", 50m ] do
                let spoken = if delta < 0m then $"{int -delta} abziehen" else $"{int delta} dazu"
                Button.amountStep "assign-step" spoken label (fun () -> dispatch (AssignStepped delta))
        ]
    ]

/// Der nächste Vorfahr, der in sich scrollt (Inhalt des Sheets, Inhalt des Panels); `null` ohne.
let private scrollParent (element: obj) : obj =
    let rec up (current: obj) =
        if isNull current then null
        else
            let overflow: string = Browser.Dom.window?getComputedStyle(current)?overflowY
            if overflow = "auto" || overflow = "scroll" then current else up current?parentElement
    up element?parentElement

/// Kommt eine neue Zeile, rücken sie und der Hauptknopf darunter ins Bild: steht im festen Bereich des Sheets der Hinweis
/// einer offenen Verschiebung, lägen beide sonst unter dem Rand (budgeting-gtrgk). Gescrollt wird nur der Inhalt von
/// Sheet oder Panel, nie die Seite, und nur beim Erscheinen, nicht bei jedem Render: wer im Sheet scrollt, springt
/// nicht zurück. Folgt eine zweite Zeile (`sheetLinesView`), zählt der Knopf unter ihr.
[<ReactComponent>]
let private RevealedLine (line: SheetLine, content: ReactElement) =
    let lineRef = React.useElementRef ()
    React.useEffect (
        (fun () ->
            match lineRef.current with
            | Some element ->
                let container = scrollParent element
                let rec below (current: obj) : obj =
                    let next: obj = current?nextElementSibling
                    if isNull next then current
                    elif next?hasAttribute "data-revealed-line" then below next
                    else next
                let last = below element
                if not (isNull container) then
                    let bottom: float = last?getBoundingClientRect()?bottom
                    let edge: float = container?getBoundingClientRect()?bottom
                    if bottom > edge then container?scrollTop <- (container?scrollTop: float) + bottom - edge
            | None -> ()),
        [| box line |]
    )
    Html.div [ prop.ref lineRef; prop.custom ("data-revealed-line", ""); prop.children [ content ] ]

let private messageOf (line: SheetLine) (act: Feedback.Act option) : Feedback.Message =
    { Tone = feedbackToneOf line.Tone; Action = line.Text; Detail = None; Act = act }

/// Die Zeile der gezeigten Kategorie über dem Hauptknopf (Regel R3, ADR 0098, budgeting-gtrgk): Ergebnis, Warnung oder
/// Fehler der letzten Aktion, rot bei einer Absage, grün mit "Rückgängig" nach einer Verschiebung (budgeting-y1kkr). Am PC
/// im Panel genauso.
let ownLineView (model: Model) (dispatch: Msg -> unit) =
    match model.SheetLine with
    | Some line ->
        let act : Feedback.Act option =
            sheetLineAction line |> Option.map (fun (label, msg) -> { Label = label; OnClick = fun () -> dispatch msg })
        RevealedLine (line, Feedback.sheetLine (messageOf line act))
    | None -> Html.none

/// Die Meldung zu einer anderen Kategorie im Sheet (`otherLineShown`, budgeting-v7e3k), stumm für den Screenreader: die
/// Leiste sagt sie an.
let otherLineView (model: Model) =
    match otherLineShown (Viewport.isInspectorPanelViewport ()) model with
    | Some line ->
        let content =
            Html.div [
                prop.custom ("data-testid", "sheet-other-line")
                prop.children [ Feedback.sheetLineSilent (messageOf line None) ]
            ]
        RevealedLine (line, content)
    | None -> Html.none

/// Die Zeilen im Sheet über dem Hauptknopf: erst die zu einer anderen Kategorie, dann die eigene.
let sheetLinesView (model: Model) (dispatch: Msg -> unit) =
    React.Fragment [ otherLineView model; ownLineView model dispatch ]

let private missingButton (model: Model) (month: BudgetMonth) (category: BudgetCategory) (tab: MoneyTabState) (dispatch: Msg -> unit) =
    let action = missingAction month category
    let button variant enabled =
        let state = moveButtonState CoverButton enabled model
        Html.div [
            prop.custom ("data-testid", "assign-missing")
            prop.children [
                Button.view
                    { Button.defaultProps with
                        Text = missingActionText action
                        Variant = variant
                        IsDisabled = state.Disabled
                        IsBusy = state.Busy
                        ClassName = Some $"w-full {TouchTargets.sheetMinHeight}"
                        KeepsFocus = true
                        OnClick = fun () -> dispatch CoverMissing }
            ]
        ]
    match action with
    | NothingMissing -> Html.none
    | AssignMissing _ -> button Button.Primary (canCover model)
    | OnlyLeft _ -> button Button.Secondary false

let private assignMode (model: Model) (month: BudgetMonth) (category: BudgetCategory) (tab: MoneyTabState) (dispatch: Msg -> unit) =
    React.Fragment [
        assignField model category tab dispatch
        previewSlot month category tab
        // Am PC tippt man die Rechnung, die Schritte ersetzen die fehlenden Tasten am Handy.
        if not (Viewport.isInspectorPanelViewport ()) then
            assignSteps dispatch
        sheetLinesView model dispatch
        missingButton model month category tab dispatch
    ]

let private sideContent (label: string) (side: TransferEnd option) (placeholder: string) =
    [ Html.span [
          prop.className "flex flex-col min-w-0"
          prop.children [
              Html.span [ prop.className ListRoles.muted; prop.text label ]
              Html.span [
                  prop.className $"{ListRoles.primary} break-words min-w-0"
                  prop.text (side |> Option.map (fun s -> s.Label) |> Option.defaultValue placeholder)
              ]
          ]
      ]
      match side with
      | Some { After = after; Verdict = Some verdict } -> toBeBudgetedAmount verdict after
      | Some { After = after; Verdict = None } -> availableAmount after
      | None -> () ]

let private fixedSide (testId: string) (label: string) (side: TransferEnd option) =
    Button.sideRowFixed testId (sideContent label side "")

let private choosePrompt = "Kategorie wählen"

/// Der Picker der Gegenseite, im Panel als Popover, am Handy als Inhalt des Inspektor-Sheets (`InspectorView`).
let counterpartPickerProps (model: Model) (month: BudgetMonth) (tab: MoneyTabState) (dispatch: Msg -> unit) : CategoryPicker.CategoryPickerProps =
    { Categories = pickerCategories month tab.CategoryId
      Current = None
      Suggested = []
      Recent = recentCounterparts model
      Accounts = []
      CurrentAccount = None
      AccountsLoad = CategoryPicker.PickerReady
      OfferWithout = false
      ToBeBudgeted =
        Some
            { Amount = month.ToBeBudgeted
              Covered = isCovered (minusVerdict month.OpenExpectedIncome month.ToBeBudgeted.Amount) }
      StandLabel = None
      LoadState = CategoryPicker.PickerReady
      OnRetry = ignore
      OnSelect = fun choice -> counterpartOf choice |> Option.iter (PickCounterpart >> dispatch)
      OnClose = fun () -> dispatch ClosePicker }

/// Die wählbare Seite. Im Panel geht der Picker als Popover auf, am Handy ersetzt er den Inhalt des Sheets
/// (§7.15, ledger-ea70s): `InspectorView.inspectorSheet`.
let private counterpartSide
    (model: Model)
    (month: BudgetMonth)
    (tab: MoneyTabState)
    (testId: string)
    (label: string)
    (side: TransferEnd option)
    (dispatch: Msg -> unit)
    =
    let sideName = side |> Option.map (fun s -> s.Label) |> Option.defaultValue choosePrompt
    Html.div [
        prop.className "relative"
        prop.children [
            Html.div [
                // Das Popover schließt beim Mausdruck außerhalb, der Klick öffnete es sonst
                // gleich wieder. So bleibt der Auslöser ein Umschalter.
                prop.onMouseDown (fun e -> e.stopPropagation ())
                prop.children [
                    Button.sideRow testId $"{label}: {sideName}" tab.Transfer.PickerOpen
                        (fun () -> dispatch (if tab.Transfer.PickerOpen then ClosePicker else OpenPicker))
                        (sideContent label side choosePrompt)
                ]
            ]
            // ADR 0043: zur Renderzeit genau eine Hülle.
            if Viewport.isInspectorPanelViewport () then
                CategoryPicker.popoverInPanelRevealed tab.Transfer.PickerOpen (counterpartPickerProps model month tab dispatch)
        ]
    ]

let private transferMode (model: Model) (month: BudgetMonth) (tab: MoneyTabState) (dispatch: Msg -> unit) =
    let source, target = transferEnds month tab
    React.Fragment [
        Input.groupSimple "Betrag" (
            Html.div [
                prop.custom ("data-testid", "transfer-amount")
                prop.children [
                    Input.text
                        { Input.textInputDefaults with
                            Value = transferAmountText month tab
                            OnChange = TransferAmountChanged >> dispatch
                            Placeholder = "0,00"
                            InputMode = Some "decimal"
                            Size = Input.Large
                            OnFocus = Some selectAll
                            OnKeyDown = Some (fieldKeys amountKeyAction dispatch)
                            ReadOnly = assignFieldReadOnly model
                            AriaLabel = Some "Betrag"
                            DescribedBy = (if transferAmountInvalid month tab then Some "transfer-amount-hint" else None)
                            AriaInvalid = transferAmountInvalid month tab
                            ClassName = Some (Input.amountFieldClass false (transferAmountInvalid month tab)) }
                ]
            ]
        )
        if transferAmountInvalid month tab then invalidHint "transfer-amount-hint" AmountMath.InvalidCalculationText
        if tab.Mode = GiveMode then
            fixedSide "transfer-from" "von" source
            counterpartSide model month tab "transfer-to" "nach" target dispatch
        else
            counterpartSide model month tab "transfer-from" "von" source dispatch
            fixedSide "transfer-to" "nach" target
        match transferWarning month tab with
        | Some warning ->
            Html.div [
                prop.custom ("data-testid", "transfer-warning")
                prop.children [ ErrorDisplay.notice warning ]
            ]
        | None -> ()
        sheetLinesView model dispatch
        let state = moveButtonState TransferButton (canTransfer model month tab) model
        Html.div [
            prop.custom ("data-testid", "transfer-submit")
            prop.children [
                Button.view
                    { Button.defaultProps with
                        Text = transferButtonText month tab
                        IsBusy = state.Busy
                        IsDisabled = state.Disabled
                        ClassName = Some $"w-full whitespace-normal break-words {TouchTargets.sheetMinHeight}"
                        // Der Tipp nimmt dem Betragsfeld den Fokus nicht, die Tastatur bleibt offen (ADR 0005 Punkt 2).
                        KeepsFocus = true
                        OnClick = fun () -> dispatch ConfirmTransfer }
            ]
        ]
    ]

/// Der Modus unter dem Umschalter. Im Modus Zuweisen steht unten der Pause-Knopf. Eine Absage steht in der Zeile über
/// dem Hauptknopf (`sheetLinesView`, budgeting-kyxjj).
let moneyMode (model: Model) (month: BudgetMonth) (category: BudgetCategory) (tab: MoneyTabState) (dispatch: Msg -> unit) =
    React.Fragment [
        match tab.Mode with
        | AssignMode ->
            assignMode model month category tab dispatch
            PauseView.pauseControlView PauseInMoneyTab model category dispatch
        | TakeMode
        | GiveMode -> transferMode model month tab dispatch
    ]
