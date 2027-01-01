/// Der Knopf zur Überziehung im Kopf der Budget-Seite und seine Erklärung (budgeting-hv4t8, Skizze „Budget-Kopf:
/// Überziehung erklären“, Form „neben dem Block“): am PC ein Popover unter dem Knopf, am Handy ein Sheet. Texte, Ursachen
/// und „decken“ kommen aus `Overspent`, die View ruft sie nur auf.
module Components.Budget.OverspentView

open Feliz
open Shared.Domain
open Shared.Budgeting
open Types
open Components.Budget.Overspent
open Components.Budget.Types
open Components.Budget.Month
open Components.Budget.MonthView
open Client.DesignSystem

/// Der Selektor des Knopfs: dorthin geht der Fokus, wenn Esc oder ✕ die Erklärung schließt.
[<Literal>]
let ButtonSelector = "[data-testid='budget-overspent']"

let private close (dispatch: Msg -> unit) () =
    dispatch CloseExplanation
    Explanation.returnFocus ButtonSelector

let private causeView (compact: bool) (dispatch: Msg -> unit) (cause: Cause) =
    let onClick =
        match cause.Target with
        | DeletedCategory -> None
        | target -> Some (fun () -> dispatch (CauseClicked target))
    Html.div [
        prop.key cause.Key
        prop.children [
            Explanation.cause compact $"explanation-cause-{cause.Key}" cause.Name cause.Meta (moneyText cause.Amount) onClick
        ]
    ]

/// Die Zeile über dem Knopf „decken“ nach einem Lauf (Muster „Nicht verschoben“, budgeting-kyxjj).
let private resultView (state: ExplanationState) (dispatch: Msg -> unit) =
    match result state with
    | Some (CoverDone (text, undo)) ->
        let act: Feedback.Act option =
            if undo then Some { Label = "Rückgängig"; OnClick = fun () -> dispatch (ExplanationMsg Components.Budget.Overspent.UndoCover) } else None
        Feedback.sheetLineWrapping { Tone = Feedback.Tone.Ok; Action = text; Detail = None; Act = act }
    | Some (CoverRefusedLine text) -> Feedback.sheetLineWrapping { Tone = Feedback.Tone.Error; Action = text; Detail = None; Act = None }
    | Some (CoverUnclear text) -> Feedback.sheetLineWrapping { Tone = Feedback.Tone.Warning; Action = text; Detail = None; Act = None }
    | None -> Html.none

/// Was unter den Ursachen eines Abschnitts steht: „decken“ (sobald `coverPlan` einen Plan liefert) samt Zeile darunter,
/// oder „Zum <Vormonat> ›“. Nach einem Lauf steht die Ergebniszeile über dem Knopf; ist danach nichts mehr zu decken,
/// bleibt sie allein. `ready`: „decken“ darf rechnen (`explanationCoverMonth`); sonst läuft ein Aufruf oder das Neulesen
/// danach, der Knopf zeigt dann, dass er arbeitet.
let private actionView (compact: bool) (month: BudgetMonth) (ready: bool) (state: ExplanationState) (action: SectionAction) (dispatch: Msg -> unit) =
    match action with
    | CoverAction ->
        Html.div [
            prop.className "flex flex-col gap-1.5"
            prop.children [
                // Auf dem Ergebnisplatz über dem Ergebnis, das mit „Rückgängig“ stehen bleibt: die gelbe Zeile eines
                // gesperrten Starts (`Moves.markStartBlocked`).
                if state.StartBlocked then
                    Feedback.sheetLineWrapping { Tone = Feedback.Tone.Warning; Action = Components.Budget.Moves.moveBlockedText; Detail = None; Act = None }
                resultView state dispatch
                match coverPlan month with
                | Some plan ->
                    Html.div [
                        prop.custom ("data-testid", "explanation-cover")
                        prop.children [
                            Button.viewBlock
                                { Button.defaultProps with
                                    Text = coverButtonText plan
                                    Variant = Button.Primary
                                    IsBusy = (state.Call <> CoverIdle || not ready)
                                    OnClick = fun () -> dispatch (ExplanationMsg Components.Budget.Overspent.Cover) }
                        ]
                    ]
                    let after = coverAfter month.OpenExpectedIncome plan
                    Explanation.afterNote
                        after.Text
                        after.Amount
                        (Components.Budget.Month.minusColor "" after.Verdict)
                        (Components.Budget.Month.isCovered after.Verdict)
                | None -> ()
            ]
        ]
    | GoToMonth (target, name) ->
        Html.div [
            prop.custom ("data-testid", "explanation-go-to-month")
            prop.children [
                Button.viewBlock
                    { Button.defaultProps with
                        Text = $"Zum {name} ›"
                        Variant = Button.Outline
                        // 40 px am PC samt Rand wie „decken“ (Skizze `height: 40px`); am Handy 48 px.
                        ClassName = Some "md:h-10 md:py-0"
                        OnClick = fun () -> dispatch (ExplanationGoToMonth target) }
            ]
        ]

/// Ein Abschnitt ohne Titel: Satz, Ursachen, Aktion. Den Titel setzt die Hülle (erster Abschnitt) oder `sectionTitle`.
let private sectionBody (compact: bool) (month: BudgetMonth) (ready: bool) (state: ExplanationState) (section: Section) (dispatch: Msg -> unit) =
    [ Explanation.sentence compact section.Text
      Html.div [ prop.children (section.Causes |> List.map (causeView compact dispatch)) ]
      actionView compact month ready state section.Action dispatch ]

let private sections (compact: bool) (month: BudgetMonth) (ready: bool) (state: ExplanationState) (all: Section list) (dispatch: Msg -> unit) =
    all
    |> List.mapi (fun index section ->
        [ if index > 0 then Explanation.sectionTitle section.Title
          yield! sectionBody compact month ready state section dispatch ])
    |> List.concat

/// Der Knopf zur Überziehung (R1) in einer Hülle mit `position:relative`, am Handy (`compact`) über die volle Breite.
/// `popover`: die Erklärung steht als Popover unter dem Knopf (ab 1024 px, wie das Panel); sonst steht sie als Sheet
/// (`explanationSheet`), je Breite genau eine Hülle (ADR 0043). Ohne Überziehung nichts.
let overspentHead (compact: bool) (popover: bool) (model: Model) (dispatch: Msg -> unit) =
    match model.Month, model.Frame with
    | Success month, Success frame ->
        match overspentButton frame.CurrentMonth month with
        | Some button ->
            let expanded = model.Explanation.IsSome
            let trigger =
                Button.overspentAction "budget-overspent" compact expanded button.Lead button.Amount button.Word button.Sub (fun () ->
                    dispatch ToggleExplanation)
            if compact || not popover then
                trigger
            else
                Html.div [
                    prop.className $"relative shrink-0 {monthChangeClass model}"
                    prop.children [
                        trigger
                        match model.Explanation, explanation frame.CurrentMonth month with
                        | Some state, (first :: _ as all) ->
                            // Ein Klick daneben schließt, der Fokus bleibt dort (Entscheidung Roman, wie `FilterPopover`).
                            Explanation.popover "budget-explanation" first.Title (close dispatch) (fun () -> dispatch CloseExplanation) [
                                Explanation.popoverHead first.Title (close dispatch)
                                yield! sections false month (explanationCoverMonth model).IsSome state all dispatch
                            ]
                        | _ -> ()
                    ]
                ]
        | None -> Html.none
    | _ -> Html.none

/// Unter 1024 px die Erklärung als Sheet, nur offen gerendert (ein zu Sheet trüge einen zweiten Titel auf der Seite).
let explanationSheet (model: Model) (dispatch: Msg -> unit) =
    match model.Explanation, model.Month, model.Frame with
    | Some state, Success month, Success frame ->
        match explanation frame.CurrentMonth month with
        | first :: _ as all ->
            BottomSheet.view
                { IsOpen = true; OnClose = close dispatch; Title = first.Title; Subtitle = None; Footer = None }
                [ // Esc schließt auch das Sheet, der Fokus geht zurück auf den Knopf (§7.8).
                  Explanation.escapeCloses (close dispatch)
                  Html.div [
                      prop.custom ("data-testid", "budget-explanation")
                      prop.className "flex flex-col gap-3 pb-2"
                      prop.children (sections true month (explanationCoverMonth model).IsSome state all dispatch)
                  ] ]
        | [] -> Html.none
    | _ -> Html.none
