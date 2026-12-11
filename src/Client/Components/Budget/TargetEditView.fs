/// Der Tab Target: Formular im laufenden Monat, zum Ändern oder ohne Target zum Anlegen, sonst nur Text
/// (budgeting-k8wq3, budgeting-xp46a, ADR 0080). Was erscheint,
/// sagt `targetTabMode`, die View ruft es nur auf. Das Formular selbst zeichnet `TargetFormView`
/// (budgeting-r7k2m).
module Components.Budget.TargetEditView

open Feliz
open Shared.Domain
open Shared.Budgeting
open Components.Budget.Types
open Components.Budget.Month
open Components.Budget.TargetFormCore
open Components.Budget.TargetEdit
open Components.Budget.TargetFormView
open Client.DesignSystem
open Client.DesignSystem.Tokens

/// Der Satz, warum der Tab nur Text zeigt (`targetMonthHint`).
let private monthHint (hint: string option) =
    match hint with
    | Some text ->
        Html.p [
            prop.custom ("data-testid", "target-edit-month")
            prop.className ListRoles.muted
            prop.text text
        ]
    | None -> Html.none

/// Vergangener oder künftiger Monat: Target, Rhythmus und Datum nur als Text, kein Formular. Darunter der
/// Satz, warum (budgeting-r3wq8), nicht während eines Monatswechsels aus dem laufenden (budgeting-g2ty9, F5).
let readOnlyTarget (model: Model) (category: BudgetCategory) (target: Target) =
    React.Fragment [
        // Nach gelungenem „Erneut senden“ leuchtet der Wert kurz (budgeting-sx9v5).
        Html.div [
            prop.key $"target-goal-{model.TargetFlash.Count}"
            prop.custom ("data-flash", model.TargetFlash.On)
            prop.className ("-mx-1 rounded-md px-1 " + (if model.TargetFlash.On then Feedback.flash else ""))
            prop.children [ figure "target-goal" "Target" (targetText target) ]
        ]
        match target.Date with
        | Some date -> figure "target-date-text" (targetReadDateLabel target) (dateText date)
        | None -> ()
        refillFact target
        monthHint (targetMonthHint model category)
    ]

/// Ohne Target außerhalb des laufenden Monats: "Kein Target" und der Satz, warum hier nicht angelegt wird
/// (budgeting-g2ty9, X5).
let noTarget (model: Model) (category: BudgetCategory) =
    React.Fragment [
        Html.p [ prop.className ListRoles.muted; prop.text "Kein Target" ]
        monthHint (targetMonthHint model category)
    ]

/// Die Props des Formulars, angebunden an Modell und Nachrichten der Budget-Seite. Die Sperrlage kommt aus
/// `targetFormLocks`. `isPanel` sagt die Hülle, in der das Formular steht (Panel `true`, Sheet `false`), nicht der
/// Viewport: so stehen Fluss und fester Fuß immer in derselben Hülle (budgeting-m4r3z).
let formProps
    (model: Model)
    (category: BudgetCategory)
    (shown: Target option)
    (form: TargetForm)
    (isPanel: bool)
    (status: ReactElement)
    (pause: ReactElement)
    (dispatch: Msg -> unit)
    : TargetFormProps =
    { Shown = shown
      Form = form
      Locks = targetFormLocks model category.Id
      IsPanel = isPanel
      Status = status
      Pause = pause
      SheetLine = None
      AmountNote = None
      AmountFlash = Some model.TargetFlash
      OnAmountChanged = TargetAmountChanged >> dispatch
      OnDateChanged = TargetDateChanged >> dispatch
      OnRhythmChanged = TargetRhythmChanged >> dispatch
      OnSetAsideChanged = TargetSetAsideChanged >> dispatch
      OnWeekdayChanged = TargetWeekdayChanged >> dispatch
      OnOpenWeekdayChoice = fun () -> dispatch OpenTargetWeekdayChoice
      OnCloseWeekdayChoice = fun () -> dispatch CloseTargetWeekdayChoice
      OnSave = fun () -> dispatch SaveTarget
      OnConfirmChange = fun () -> dispatch ConfirmTargetChange
      OnCancelChange = fun () -> dispatch CancelTargetChange
      OnAskRemove = fun () -> dispatch AskRemoveTarget
      OnConfirmRemove = fun () -> dispatch ConfirmRemoveTarget
      OnCancelRemove = fun () -> dispatch CancelRemoveTarget }

/// Die Props mit der Zeile des Sheets: im Tab Target steht sie über "Target speichern" (budgeting-kyxjj,
/// `sheetLineAboveSave`).
let private propsWithLine
    (model: Model)
    (category: BudgetCategory)
    (shown: Target option)
    (form: TargetForm)
    (isPanel: bool)
    (status: ReactElement)
    (pause: ReactElement)
    (dispatch: Msg -> unit)
    : TargetFormProps =
    let props = formProps model category shown form isPanel status pause dispatch
    let line =
        if model.SheetLine.IsSome && sheetLineAboveSave model category then Some (Components.Budget.MovesView.sheetLineView model dispatch)
        else None
    { props with SheetLine = line }

/// Laufender Monat: das Formular (`TargetFormView.view`), im Panel (`isPanel`) oder im Sheet.
let editableTarget
    (model: Model)
    (category: BudgetCategory)
    (shown: Target option)
    (form: TargetForm)
    (isPanel: bool)
    (status: ReactElement)
    (pause: ReactElement)
    (dispatch: Msg -> unit)
    =
    TargetFormView.view (propsWithLine model category shown form isPanel status pause dispatch)

/// Das gezeigte Target und das Formular, wenn der Tab Target ein Formular trägt, sonst `None`.
let private shownForm (model: Model) (category: BudgetCategory) : (Target option * TargetForm) option =
    match targetTabMode model category with
    | TargetEditable (target, form) -> Some (Some target, form)
    | TargetCreatable form -> Some (None, form)
    | NoTargetShown
    | TargetReadOnly _ -> None

/// Die Auswahl des Wochentags, wenn sie am Handy offen steht (budgeting-h2brj): dann ersetzt sie den Inhalt des
/// Sheets (§7.15). `None` sonst.
let weekdayChoiceInSheet (model: Model) (category: BudgetCategory) (dispatch: Msg -> unit) : ReactElement option =
    if model.Tab <> TargetTab then None
    else
        shownForm model category
        |> Option.bind (fun (shown, form) ->
            TargetFormView.weekdayChoiceInSheet (formProps model category shown form false Html.none Html.none dispatch))

/// Der feste Fuß des Sheets im Tab Target (budgeting-m4r3z, Entscheidung Roman 2026-12-11): „Target speichern“
/// oder „Target anlegen“ samt Zeile darüber (`TargetFormView.sheetFooter`), damit der Knopf ohne Scrollen erreichbar
/// bleibt. Nur das Sheet ruft es auf. `None` in den anderen Tabs, ohne Formular und solange „Target entfernen?“ offen
/// steht.
let sheetFooter (model: Model) (category: BudgetCategory) (dispatch: Msg -> unit) : ReactElement list option =
    if model.Tab <> TargetTab then None
    else
        shownForm model category
        |> Option.bind (fun (shown, form) ->
            TargetFormView.sheetFooter (propsWithLine model category shown form false Html.none Html.none dispatch) None)
