/// Das Sheet „Minus ausgleichen“ (budgeting-q8m4z, Skizze `docs/ux/budget/skizze-ausgleichen/`): am Handy ein Sheet, ab
/// 1024 px das Panel an der Stelle des Inspektors. Was es zeigt, rechnen die reinen Funktionen in `Balance`.
module Components.Budget.BalanceView

open Feliz
open Fable.Core.JsInterop
open Shared.Domain
open Shared.Budgeting
open Types
open Components.Budget.Balance
open Components.Budget.Types
open Client.DesignSystem
open Client.DesignSystem.Tokens

[<Literal>]
let private Title = "Minus ausgleichen"

[<Literal>]
let private Subtitle = "Geld aus Kategorien nach „Zu verteilen“ zurücknehmen"

let private fieldId (id: System.Guid) = $"balance-field-{id}"

/// „Weiter“ der Bildschirmtastatur (Enter): der Fokus springt ins nächste Betragsfeld, die Tastatur bleibt offen. Im
/// letzten Feld nimmt Enter nur den Fokus.
let private nextField (e: Browser.Types.KeyboardEvent) =
    if e.key = "Enter" then
        e.preventDefault ()
        let fields: obj array = Browser.Dom.document.querySelectorAll "[data-balance-field] input" |> unbox |> Array.ofSeq
        match fields |> Array.tryFindIndex (fun f -> obj.ReferenceEquals (f, e.currentTarget)) with
        | Some index when index + 1 < fields.Length -> fields[index + 1]?focus ()
        | _ -> e.currentTarget?blur ()

let private statusClass (tone: StatusTone) =
    match tone with
    | StatusOpen -> Colors.error
    | StatusCovered -> Colors.success
    | StatusNeutral -> Colors.textPrimary

/// Der Status oben: was offen ist, gedeckt oder danach zu verteilen bleibt.
let private statusBox (status: BalanceStatus) =
    Html.div [
        prop.custom ("data-testid", "balance-status")
        prop.className $"flex items-center justify-between gap-3 {Radius.md} border {Borders.subtle} {Backgrounds.void'} px-3.5 py-3"
        prop.children [
            Html.span [ prop.className $"{FontSizes.compact} {Colors.textSecondary}"; prop.text status.Label ]
            Html.span [
                prop.className $"{Fonts.mono} {FontSizes.emphasis} {FontWeights.semibold} tabular-nums whitespace-nowrap {statusClass status.Tone}"
                prop.text (moneyText status.Amount)
            ]
        ]
    ]

/// Die Schritt-Knöpfe am Handy unter der Zeile mit dem zuletzt fokussierten Feld (wie `assignSteps`). Sie nehmen dem Feld
/// den Fokus nicht.
let private steps (dispatch: Msg -> unit) =
    Html.div [
        prop.custom ("data-testid", "balance-steps")
        prop.className "grid grid-cols-6 gap-1 pb-2"
        prop.children [
            for label, delta in [ "-50", -50m; "-20", -20m; "-10", -10m; "+10", 10m; "+20", 20m; "+50", 50m ] do
                let spoken = if delta < 0m then $"{int -delta} weniger" else $"{int delta} mehr"
                Button.amountStep "balance-step" spoken label (fun () -> dispatch (BalanceMsg (Stepped delta)))
        ]
    ]

let private amountSpan (m: Money) =
    Html.span [ prop.className $"{Fonts.mono} tabular-nums"; prop.text (moneyText m) ]

/// Eine Zeile: Name, Verfügbar (mit Betrag auch danach), Fehler am Feld, „Rest“ und das Betragsfeld.
let private rowView (sheet: BalanceSheet) (withSteps: bool) (dispatch: Msg -> unit) (row: BalanceRow) =
    let text = sheet.Texts |> Map.tryFind row.CategoryId |> Option.defaultValue ""
    let error = fieldError row text
    let errorId = $"balance-error-{row.CategoryId}"
    React.keyedFragment (
        row.CategoryId,
        [ Html.div [
              prop.custom ("data-testid", "balance-row")
              prop.className $"flex items-center gap-2.5 py-2 border-b {Borders.subtle}"
              prop.children [
                  Html.div [
                      prop.className "flex flex-1 min-w-0 flex-col"
                      prop.children [
                          Html.label [
                              prop.htmlFor (fieldId row.CategoryId)
                              prop.title row.Name
                              prop.className $"block truncate {ListRoles.primary}"
                              prop.text row.Name
                          ]
                          Html.span [
                              prop.custom ("data-testid", "balance-available")
                              prop.className $"{FontSizes.xs} {Colors.textSecondary}"
                              prop.children [
                                  Html.span [ prop.text "Verfügbar " ]
                                  amountSpan row.Available
                                  match availableAfter row text with
                                  | Some after ->
                                      Html.span [ prop.text " · danach " ]
                                      amountSpan after
                                  | None -> ()
                              ]
                          ]
                          match error with
                          | Some message ->
                              Html.span [
                                  prop.id errorId
                                  prop.custom ("data-testid", "balance-field-error")
                                  prop.className $"{FontSizes.xs} {Colors.error}"
                                  prop.text message
                              ]
                          | None -> ()
                      ]
                  ]
                  Html.div [
                      prop.className "shrink-0"
                      prop.children [ Button.pill "balance-rest" $"Rest für {row.Name}" "Rest" (fun () -> dispatch (BalanceMsg (FillRest row.CategoryId))) ]
                  ]
                  Html.div [
                      prop.custom ("data-balance-field", "")
                      prop.className "shrink-0 w-[104px]"
                      prop.children [
                          Input.text
                              { Input.textInputDefaults with
                                  Id = Some (fieldId row.CategoryId)
                                  Value = text
                                  Placeholder = "0,00"
                                  OnChange = fun value -> dispatch (BalanceMsg (TextChanged (row.CategoryId, value)))
                                  InputMode = Some "decimal"
                                  EnterKeyHint = Some "next"
                                  OnFocus = Some (fun _ -> dispatch (BalanceMsg (FieldFocused row.CategoryId)))
                                  OnKeyDown = Some nextField
                                  DescribedBy = error |> Option.map (fun _ -> errorId)
                                  AriaInvalid = error.IsSome
                                  ClassName = Some (Input.amountFieldEndClass error.IsSome) }
                      ]
                  ]
              ]
          ]
          if withSteps && sheet.ActiveRow = Some row.CategoryId then steps dispatch ]
    )

/// Suche, „Zuletzt verwendet“, die Gruppen und der Satz darunter.
let private rowsView (month: BudgetMonth) (recent: System.Guid list) (sheet: BalanceSheet) (withSteps: bool) (dispatch: Msg -> unit) =
    let rows = balanceRows (shownCandidates month sheet) recent sheet.Search
    Html.div [
        prop.custom ("data-testid", "balance-rows")
        prop.className "flex flex-col"
        prop.children [
            Html.div [
                prop.className "pb-2"
                prop.children [
                    Input.searchField "balance-search" "Suchen" "Suchen" sheet.Search (fun value -> dispatch (BalanceMsg (SearchChanged value)))
                ]
            ]
            if not rows.Recent.IsEmpty then
                BottomSheet.sectionTitle "Zuletzt verwendet"
                for row in rows.Recent do rowView sheet withSteps dispatch row
            for group in rows.Groups do
                React.keyedFragment (
                    "group-" + group.Name,
                    [ BottomSheet.sectionTitle group.Name
                      for row in group.Rows do rowView sheet withSteps dispatch row ]
                )
            Html.p [
                prop.className $"{FontSizes.xs} {Colors.textMuted} pt-3 pb-4"
                prop.text "Kategorien mit 0,00 € oder Minus stehen nicht in der Liste."
            ]
        ]
    ]

/// Das Ergebnis über dem Knopf (R3, kein Toast). Ein unklarer Ausgang steht gelb (Styleguide §7.13: Warnungen gelb am
/// selben Platz).
let rec private resultLine (result: BalanceResult) (dispatch: Msg -> unit) =
    let line tone text act =
        Feedback.sheetLineWrapping ({ Tone = tone; Action = text; Detail = None; Act = act } : Feedback.Message)
    match result with
    | ResultDone (text, undo) ->
        let act : Feedback.Act option =
            if undo then Some { Label = "Rückgängig"; OnClick = fun () -> dispatch (BalanceMsg UndoRun) } else None
        line Feedback.Tone.Ok text act
    | ResultRefused text -> line Feedback.Tone.Error text None
    | ResultUnclear text -> line Feedback.Tone.Warning text None
    | ResultPartial (head, failures, retry, followUp) ->
        Html.div [
            prop.custom ("data-testid", "balance-partial")
            prop.className "flex flex-col gap-0.5"
            prop.children [
                line Feedback.Tone.Ok head None
                Html.div [
                    prop.className "flex items-center justify-between gap-2"
                    prop.children [
                        Html.div [
                            prop.className "flex min-w-0 flex-col"
                            prop.children [
                                for name, reason in failures do
                                    Html.span [ prop.className $"{FontSizes.compact} {Colors.error}"; prop.text $"{name}: {reason}" ]
                            ]
                        ]
                        match retry with
                        | Some _ -> Button.quietAccentText "balance-retry" "Erneut senden" (fun () -> dispatch (BalanceMsg RetryFailedLines))
                        | None -> ()
                    ]
                ]
                match followUp with
                | Some note -> resultLine note dispatch
                | None -> ()
            ]
        ]

let private resultView (sheet: BalanceSheet) (dispatch: Msg -> unit) =
    match result sheet with
    | None -> Html.none
    | Some shown -> resultLine shown dispatch

/// Ergebnis, Hinweis und Knopf unten, fest über dem Rand.
let private footer (month: BudgetMonth) (sheet: BalanceSheet) (dispatch: Msg -> unit) =
    let button = submitButton month sheet
    Html.div [
        prop.custom ("data-testid", "balance-footer")
        prop.className "flex min-w-0 flex-1 flex-col gap-2.5"
        prop.children [
            resultView sheet dispatch
            match submitHint month sheet with
            | Some hint -> Html.p [ prop.className $"{FontSizes.xs} {Colors.textMuted}"; prop.text hint ]
            | None -> ()
            Html.div [
                prop.custom ("data-testid", "balance-submit")
                prop.children [
                    Button.view
                        { Button.defaultProps with
                            Text = button.Label
                            Variant = (if button.Finish then Button.Secondary else Button.Primary)
                            FullWidth = true
                            IsDisabled = not button.Enabled
                            IsBusy = sheet.Call <> BalanceIdle
                            KeepsFocus = true
                            // Auch im Panel über die volle Breite wie die Skizze (`FullWidth` gilt sonst nur am Handy).
                            ClassName = Some "md:w-full!"
                            OnClick = fun () -> dispatch (BalanceMsg Submit) }
                ]
            ]
        ]
    ]

let private recentOf (model: Model) = match model.RecentCounterparts with Success ids -> ids | _ -> []

/// Das Sheet am Handy, nur offen gerendert (wie das Menü der Seite): zu stünde sonst neben dem Inspektor ein zweites
/// festes Sheet mit eigenem Kopf und „Schließen“ auf der Seite.
let balanceSheet (model: Model) (dispatch: Msg -> unit) =
    let props isOpen : BottomSheet.BottomSheetProps =
        { IsOpen = isOpen
          OnClose = fun () -> dispatch (BalanceMsg Close)
          Title = Title
          Subtitle = Some Subtitle
          Footer = None }
    match model.Balance, model.Month with
    | Some sheet, Success month ->
        BottomSheet.tallInspector
            { props true with Footer = Some [ footer month sheet dispatch ] }
            []
            [ statusBox (status month sheet) ]
            [ Html.div [
                  prop.custom ("data-testid", "budget-balance")
                  prop.children [ rowsView month (recentOf model) sheet true dispatch ]
              ] ]
    | _ -> Html.none

/// Beim Öffnen rückt die Seite so weit, dass das haftende Panel an seiner Stelle unter dem Kopf steht: steht darüber
/// noch die Leiste Monatserster, läge der Knopf unten sonst unter dem Rand des Fensters.
[<ReactComponent>]
let private PinnedPanel (children: ReactElement list) =
    let body = React.useElementRef ()
    React.useEffect (
        (fun () ->
            match body.current with
            | Some element ->
                let aside: obj = element?closest ("aside")
                if not (isNull aside) then
                    let top: float = aside?getBoundingClientRect()?top
                    let stickyTop: float = Browser.Dom.window?parseFloat (Browser.Dom.window?getComputedStyle(aside)?top)
                    if top > stickyTop + 1.0 then Browser.Dom.window?scrollBy (0, top - stickyTop) |> ignore
            | None -> ()),
        [||]
    )
    Html.div [ prop.ref body; prop.className "flex min-h-0 flex-1 flex-col"; prop.children children ]

/// Das Panel ab 1024 px an der Stelle des Inspektors.
let balancePanel (model: Model) (dispatch: Msg -> unit) =
    Detail.panelWith "budget-balance" Title [
        match model.Balance, model.Month with
        | Some sheet, Success month ->
          PinnedPanel [
            Html.div [
                prop.className "flex items-start gap-2 p-4 pb-2 shrink-0"
                prop.children [
                    Html.div [
                        prop.className "flex flex-col gap-1 flex-1 min-w-0"
                        prop.children [
                            Html.h2 [ prop.className $"{FontSizes.emphasis} {FontWeights.semibold} {Colors.textPrimary}"; prop.text Title ]
                            Html.p [ prop.className $"{FontSizes.compact} {Colors.textSecondary}"; prop.text Subtitle ]
                        ]
                    ]
                    Button.view
                        { Button.defaultProps with
                            Variant = Button.Ghost
                            Size = Button.Small
                            Icon = Some (Icons.x Icons.SM Icons.Default)
                            AriaLabel = Some "Schließen"
                            Title = Some "Schließen"
                            OnClick = fun () -> dispatch (BalanceMsg Close) }
                ]
            ]
            Html.div [ prop.className "px-4 pb-2 shrink-0"; prop.children [ statusBox (status month sheet) ] ]
            Html.div [
                prop.className "flex-1 min-h-0 overflow-y-auto px-4"
                prop.children [ rowsView month (recentOf model) sheet false dispatch ]
            ]
            Html.div [
                prop.className $"flex shrink-0 border-t {Borders.subtle} p-4"
                prop.children [ footer month sheet dispatch ]
            ]
          ]
        | _ -> Html.none
    ]
