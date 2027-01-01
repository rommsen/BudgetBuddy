/// Der Dialog "Targets anwenden" (budgeting-h2zfn).
module Components.Budget.TargetsView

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
open Client.DesignSystem
open Client.DesignSystem.Tokens
open Components.Budget.MonthView
open Components.Budget.TargetsPause

/// Ein Betrag im Dialog ohne Währungszeichen, in Mono, wie die Skizze. `color` ist "" im Ton der Zeile.
let private amountWith (color: string) (testId: string option) (m: Money) =
    Html.span [
        match testId with
        | Some id -> prop.custom ("data-testid", id)
        | None -> ()
        prop.className [ "font-mono tabular-nums"; if color <> "" then color ]
        prop.text (Money.formatAmountText false false m.Amount m.Currency)
    ]

let private dialogAmount (testId: string option) (m: Money) = amountWith "" testId m

/// Der Satz unter "Zu verteilen danach", wenn erwartete Einnahmen das Minus decken. Gibt es welche, steht sein Platz immer:
/// beim An- und Abwählen sprängen die Knöpfe sonst.
let private expectedLine (covers: bool) (expected: Money) =
    Html.p [
        prop.custom ("data-testid", "targets-expected")
        prop.className [ $"{FontSizes.xs} {Colors.textSecondary}"; if not covers then "invisible" ]
        prop.text $"Erwartete Einnahmen von {moneyText expected} decken das Minus."
    ]

/// Eine Zeile der Vorschau (Skizze Zeile 186): Checkbox links vor dem Namen, der Betrag, den die Zeile zuweist, rechts,
/// ganz rechts das Pause-Symbol (Skizze budgeting-z3we7, Variante A). Die Checkbox ist die native der Skizze
/// (`Input.checkboxNative`) und steht mit dem Namen im `label`; Betrag und Symbol liegen außerhalb, sonst schaltete ein
/// Tipp auf das Symbol die Checkbox. Am Handy 48 px hoch, ab md 40 px wie die Skizze. Läuft ihre Pause, ist die Zeile
/// gedämpft (`opacity-60`, Roman 2026-12-02: die Texte halten so 4,5:1) und die Checkbox gesperrt; scheiterte sie,
/// steht der Grund darunter.
let private previewLine (model: Model) (shown: PreviewShown) (dispatch: Msg -> unit) (l: TargetLine) =
    let state = previewRowState model shown l.CategoryId
    let running = (state = RowRunning)
    let iconState = previewIconState model shown l.CategoryId
    let label =
        if running then previewPauseBusyLabel l.CategoryName else previewPauseLabel l.CategoryName shown.Shown.Month
    Html.div [
        prop.key (string l.CategoryId)
        prop.custom ("data-testid", "targets-line")
        // Der Fokus findet das Symbol der zurückgeholten Zeile darüber (`previewFocusSelector`).
        prop.custom ("data-category", string l.CategoryId)
        if running then prop.custom ("aria-busy", true)
        prop.className (
            "flex flex-col shrink-0 text-sm text-text-primary border-b border-border-default"
            + (if running then " opacity-60" else "")
        )
        prop.children [
            Html.div [
                prop.className "flex items-center gap-2 min-h-12 md:min-h-10"
                prop.children [
                    Html.label [
                        prop.className "flex flex-1 min-w-0 items-center gap-2.5 min-h-12 md:min-h-10 cursor-pointer"
                        prop.children [
                            Input.checkboxNativeWhen running (lineChosen shown l.CategoryId) (fun _ ->
                                dispatch (ToggleTargetLine l.CategoryId))
                            Truncate.text "flex-1" l.CategoryName
                        ]
                    ]
                    dialogAmount None l.Underfunded
                    // Das Symbol steht auf der Kante wie in der Skizze: seine Fläche ragt über den Innenabstand. Die Liste
                    // (`targets-lines` in `previewBody`) reicht um dasselbe Maß weiter (`-mr-3 pr-3 md:-mr-1.5 md:pr-1.5`);
                    // ändert sich das eine, muss das andere mit.
                    Html.span [
                        prop.className "flex shrink-0 -mr-3 md:-mr-1.5"
                        prop.children [
                            Button.rowIconAction
                                "targets-line-pause"
                                label
                                iconState
                                (Icons.pause Icons.Row Icons.Inherit)
                                (fun () -> dispatch (PausePreviewLine l.CategoryId))
                        ]
                    ]
                ]
            ]
            match state with
            | RowFailed text ->
                Html.div [ prop.className "pl-[30px] md:pl-7 pb-2"; prop.children [ Feedback.rowFailure text ] ]
            | RowLost text ->
                Html.div [ prop.className "pl-[30px] md:pl-7 pb-2"; prop.children [ Feedback.rowLost text ] ]
            | _ -> ()
        ]
    ]

/// Die Zeile über den Knöpfen (Skizze budgeting-z3we7): „✓ <Name> für <Monat> pausiert“ mit „Rückgängig“, beim Aufheben
/// der Lauf oder der Fehler mit „Erneut“. Der Platz steht immer, damit die Knöpfe nicht springen.
let private pauseLineSlot (model: Model) (shown: PreviewShown) (dispatch: Msg -> unit) =
    let line = previewPauseLine model shown
    let message =
        line
        |> Option.map (fun l ->
            let act =
                match l.Act with
                | UndoAct -> Some { Feedback.Label = "Rückgängig"; Feedback.OnClick = fun () -> dispatch UndoPreviewPause }
                | RetryLiftAct -> Some { Feedback.Label = "Erneut"; Feedback.OnClick = fun () -> dispatch UndoPreviewPause }
                | NoAct -> None
            ({ Tone = l.Tone; Action = l.Action; Detail = l.Detail; Act = act } : Feedback.Message))
    Feedback.sheetLineSlot "targets-pause-line" (line |> Option.exists (fun l -> l.ActLocked)) message

/// "Summe" und "Zu verteilen danach" mit ihren Werten.
let private summaryRows (testId: string) (total: ReactElement) (after: ReactElement) (expected: ReactElement option) =
    Html.div [
        prop.custom ("data-testid", testId)
        prop.className "flex flex-col shrink-0"
        prop.children [
            Html.div [
                prop.className $"flex items-center justify-between gap-3 min-h-7 {FontSizes.compact} font-semibold text-text-primary"
                prop.children [ Html.span [ prop.text "Summe" ]; total ]
            ]
            Html.div [
                prop.className $"flex items-center justify-between gap-3 min-h-7 {FontSizes.compact} text-text-secondary"
                prop.children [ Html.span [ prop.text "Zu verteilen danach" ]; after ]
            ]
            yield! Option.toList expected
        ]
    ]

/// "Summe" und "Zu verteilen danach" unter den Zeilen (Skizze Zeile 188 und 189). Beide folgen der Auswahl.
let private summary (model: Model) (preview: TargetPreview) =
    let after = preview.ToBeBudgetedAfter
    let verdict = targetsVerdict model after
    summaryRows
        "targets-summary"
        (dialogAmount (Some "targets-total") preview.Total)
        (amountWith (minusColor "" verdict) (Some "targets-after") after)
        (openExpectedIncome model |> Option.map (expectedLine (isCovered verdict)))

/// Zwei gleich breite Knöpfe nebeneinander (Skizze Zeile 190), neutral nach ADR 0075.
let private buttonPair (left: ReactElement) (right: ReactElement) =
    Html.div [
        prop.className "grid grid-cols-2 gap-2 shrink-0"
        prop.children [ left; right ]
    ]

let private wideButton (text: string) (disabled: bool) (onClick: unit -> unit) =
    Button.view
        { Button.defaultProps with
            Text = text
            Variant = Button.Secondary
            IsDisabled = disabled
            OnClick = onClick
            ClassName = Some "w-full" }

/// Die Vorschau, solange sie lädt: so viele Zeilen, wie sie haben wird (`expectedPreviewLines`), Summen und der Platz der
/// Zeile über den Knöpfen wie in `previewBody`, damit Zeilen und Knöpfe stehen bleiben (budgeting-wnkgj).
let private previewPlaceholder (model: Model) : ReactElement list =
    [ Html.div [
          prop.custom ("data-testid", "targets-placeholder")
          prop.role "status"
          prop.ariaLabel "Vorschau wird geladen"
          prop.className "flex flex-col min-h-0 overflow-y-auto -mr-3 pr-3 md:-mr-1.5 md:pr-1.5"
          prop.children [
              match expectedPreviewLines model with
              | 0 -> Html.div [ prop.className "flex items-center h-5"; prop.children [ Loading.barOnElevated "h-3.5 w-56" ] ]
              | count ->
                  for line in 1..count do
                      Html.div [
                          prop.key line
                          prop.className "flex items-center gap-2.5 shrink-0 min-h-[49px] md:min-h-[41px] border-b border-border-default"
                          prop.children [
                              Loading.barOnElevated "size-4 shrink-0"
                              Html.div [ prop.className "flex-1"; prop.children [ Loading.barOnElevated "h-4 w-36" ] ]
                              Loading.barOnElevated "h-4 w-16"
                              Loading.barOnElevated "size-5 shrink-0"
                          ]
                      ]
          ]
      ]
      summaryRows "targets-summary-placeholder" (Loading.barOnElevated "h-3.5 w-20") (Loading.barOnElevated "h-3.5 w-20") (openExpectedIncome model |> Option.map (expectedLine false))
      Feedback.sheetLineSlot "targets-pause-line" false None ]

let private previewBody (order: System.Guid list) (model: Model) (shown: PreviewShown) (dispatch: Msg -> unit) =
    let selected = selectedPreview shown
    [ if shown.Changed then
          Html.div [
              prop.custom ("data-testid", "targets-changed")
              prop.className "shrink-0"
              prop.children [
                  ErrorDisplay.notice "Stand hat sich geändert. Die Vorschau ist neu geladen, es wurde nichts geschrieben."
              ]
          ]
      match previewEmptyText shown with
      | Some text ->
          Html.p [
              prop.custom ("data-testid", "targets-empty")
              prop.className "text-sm text-text-secondary"
              prop.text text
          ]
      | None ->
          // Lange Listen scrollen hier; Summe und Knöpfe bleiben ohne Scrollen erreichbar. Die Liste reicht so weit nach
          // rechts, wie das Pause-Symbol über die Zeile ragt (`-mr-3 md:-mr-1.5` in `previewLine`; ändert sich das eine,
          // muss das andere mit): sonst scrollte sie seitlich, sobald das Symbol den Fokus hat.
          Html.div [
              prop.custom ("data-testid", "targets-lines")
              prop.className "flex flex-col min-h-0 overflow-y-auto -mr-3 pr-3 md:-mr-1.5 md:pr-1.5"
              prop.children (orderedPreviewLines order (visiblePreviewLines shown) |> List.map (previewLine model shown dispatch))
          ]
      summary model selected
      pauseLineSlot model shown dispatch
      buttonPair
          (wideButton "Abbrechen" false (fun () -> dispatch CloseTargets))
          (wideButton "Anwenden" (not (canApplyPreview model shown)) (fun () -> dispatch ConfirmTargets)) ]

/// Eine Zeile im Bericht nach dem Anwenden: Kategorie, darunter der alte und neue Betrag.
let private reportLine (l: ApplyLineResult) =
    Html.div [
        prop.key (string l.CategoryId)
        prop.custom ("data-testid", "targets-result-line")
        prop.className $"{ListRoles.mobileRowPadding} border-b border-border-subtle"
        prop.children [
            Html.div [
                prop.className ListRoles.mobileLine1
                prop.children [ Truncate.text ListRoles.primary l.CategoryName ]
            ]
            Html.div [
                prop.className ListRoles.mobileLine2
                prop.children [ Truncate.text ListRoles.muted $"{moneyText l.OldAssigned} auf {moneyText l.NewAssigned}" ]
            ]
        ]
    ]

let private doneBody (model: Model) (preview: TargetPreview) (report: ApplyReport) =
    [ Html.div [
          prop.className "flex flex-col gap-2 shrink-0"
          prop.children [
              Html.p [
                  prop.custom ("data-testid", "targets-count")
                  prop.className "text-sm text-text-primary"
                  prop.text (appliedCountText report)
              ]
              match report.ActualToBeBudgeted with
              | Some actual ->
                  Html.div [
                      prop.custom ("data-testid", "targets-actual")
                      prop.className "flex items-center gap-2 text-sm text-text-secondary"
                      prop.children [
                          Html.span [ prop.text "Zu verteilen jetzt" ]
                          Money.view
                              { Money.defaultProps with
                                  Amount = actual.Amount
                                  Currency = actual.Currency
                                  Covered = isCovered (targetsVerdict model actual)
                                  Size = Money.Medium
                                  ShowSign = false }
                      ]
                  ]
              | None ->
                  Html.p [
                      prop.custom ("data-testid", "targets-actual")
                      prop.className "text-sm text-text-secondary"
                      prop.text "Zu verteilen konnte nach dem Lauf nicht gelesen werden."
                  ]
              match actualCheck preview report with
              | DiffersFromPreview _ ->
                  Html.div [
                      prop.custom ("data-testid", "targets-differs")
                      prop.children [
                          ErrorDisplay.notice $"Zu verteilen weicht von der Vorschau ab (Vorschau: {moneyText preview.ToBeBudgetedAfter})."
                      ]
                  ]
              | _ -> ()
          ]
      ]
      Html.div [
          prop.className "flex flex-col min-h-0 overflow-y-auto"
          prop.children (report.Lines |> List.map reportLine)
      ] ]

/// Die Karte des Dialogs wie die Skizze (Zeile 184): Titel "Targets anwenden", darunter der Inhalt, Fläche
/// `bg-elevated`, Innenabstand 18 px, Abstand 10 px. Der Rahmen ist `Modal`, am Handy unten wie heute.
let private dialogCard (close: unit -> unit) (children: ReactElement list) =
    Modal.view
        { Modal.defaultProps with
            IsOpen = true
            Size = Modal.Medium
            ShowCloseButton = false
            OnClose = close }
        [ Html.div [
              prop.custom ("data-testid", "targets-dialog")
              prop.className "flex flex-col gap-2.5 p-[18px] min-h-0 flex-1 bg-surface-elevated rounded-xl"
              prop.children [
                  Html.div [
                      prop.role "heading"
                      prop.ariaLevel 2
                      prop.className "text-base font-semibold text-text-primary shrink-0"
                      prop.text "Targets anwenden"
                  ]
                  yield! children
              ]
          ] ]

let targetsDialog (model: Model) (dispatch: Msg -> unit) =
    let close = fun () -> dispatch CloseTargets
    let card = dialogCard close
    let footer (children: ReactElement list) =
        Html.div [ prop.className "flex flex-wrap justify-end gap-2 shrink-0"; prop.children children ]
    match model.Targets with
    | TargetsClosed -> Html.none
    | PreviewLoading ->
        card [
            yield! previewPlaceholder model
            // Derselbe Ausweg wie in der stehenden Vorschau; Anwenden wartet auf sie, die Knöpfe springen dann nicht.
            buttonPair (wideButton "Abbrechen" false close) (wideButton "Anwenden" true ignore)
        ]
    | PreviewFailed message ->
        card [
            ErrorDisplay.card message (Some (fun () -> dispatch OpenTargets))
            footer [ Button.ghost "Schließen" close ]
        ]
    | PreviewReady shown -> card (previewBody (categoryOrder model) model shown dispatch)
    | Applying shown ->
        card [ summary model (selectedPreview shown); Loading.centered ApplyingText ]
    | ApplyFailed (preview, failure) ->
        // Platz 2 aus §7.13: die Zeile über "Schließen", rot die Ablehnung, gelb der unklare Ausgang (budgeting-kyxjj).
        let tone, text = applyFailureLine failure
        card [
            summary model preview
            Html.div [
                prop.custom ("data-testid", "targets-apply-failed")
                prop.children [ Feedback.sheetLineWrapping { Tone = feedbackToneOf tone; Action = text; Detail = None; Act = None } ]
            ]
            footer [ Button.secondary "Schließen" close ]
        ]
    | ApplyDone applied ->
        card [
            yield! doneBody model applied.Sent applied.Report
            footer [ Button.ghost "Schließen" close ]
        ]
