/// Der Inspektor: Panel und Sheet (budgeting-g8s3w).
module Components.Budget.InspectorView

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
open Components.Budget.MovesView
open Components.Budget.HistoryRowsView

let private detailFigure (testId: string) (label: string) (value: ReactElement) =
    Html.div [
        prop.custom ("data-testid", testId)
        prop.className "flex flex-col gap-1 min-w-0"
        prop.children [
            Html.span [ prop.className ListRoles.groupHeader; prop.text label ]
            value
        ]
    ]

/// Aktivität und Verfügbar. Zugewiesen ist das Feld darunter. Nach einem Bericht mit geschriebener Zeile leuchtet
/// „Verfügbar“ kurz (`Feedback.flash`, budgeting-gtrgk); der Schlüssel baut den Wert je Leuchten neu, so beginnt die
/// Animation auch beim zweiten Mal von vorn.
let private detailFigures (flash: AvailableFlash) (category: BudgetCategory) =
    Html.div [
        prop.className "grid grid-cols-2 gap-3"
        prop.children [
            detailFigure "detail-activity" "Aktivität" (detailAmount category.Activity)
            Html.div [
                prop.key $"available-{flash.Count}"
                prop.custom ("data-flash", flash.On)
                prop.className ("-mx-1 rounded-md px-1 " + (if flash.On then Feedback.flash else ""))
                prop.children [ detailFigure "detail-available" "Verfügbar" (availableAmount category.Available) ]
            ]
        ]
    ]

let private detailEntryLine (entry: CategoryMonthEntry) (dispatch: Msg -> unit) =
    let payee = entry.Payee |> Option.defaultValue "Ohne Empfänger"
    let date = entry.Date.ToString "dd.MM.yyyy"
    let label = $"{payee}, {moneyText entry.Amount}, {date}, im Kassenbuch öffnen"
    Button.listRow (string entry.EntryId) "detail-entry" label (fun () -> dispatch (OpenEntryInLedger entry.EntryId)) [
        Html.span [
            prop.className ListRoles.mobileLine1
            prop.children [
                Truncate.text ListRoles.primary payee
                // Eingang grün mit „+“ wie im Kassenbuch (ADR 0049 Nachtrag 2026-12-14, ledger-gssdy).
                Money.entryAmount entry.Amount.Amount entry.Amount.Currency
            ]
        ]
        Html.span [
            prop.className ListRoles.mobileLine2
            prop.children [
                Html.span [ prop.className ListRoles.date; prop.text date ]
                match entry.AccountName with
                | Some account ->
                    Html.span (Truncate.props ListRoles.secondary account @ [ prop.text $"· {account}" ])
                | None -> ()
                if entry.IsSplitShare then
                    Badge.neutral "Split"
            ]
        ]
    ]

let private detailTotal (category: BudgetCategory) (entries: CategoryMonthEntry list) =
    let total = entriesTotal category.Activity entries
    Html.div [
        prop.className "flex flex-col gap-2 px-4 py-3"
        prop.children [
            Html.div [
                prop.className ListRoles.mobileLine1
                prop.children [
                    Html.span [ prop.className ListRoles.groupHeader; prop.text "Summe" ]
                    Html.span [ prop.custom ("data-testid", "detail-total"); prop.children [ Money.listAmount total.Amount total.Currency ] ]
                ]
            ]
            match categoryDeviationHint category entries with
            | Some hint ->
                Html.p [
                    prop.custom ("data-testid", "detail-deviation")
                    prop.className ListRoles.secondary
                    prop.text hint
                ]
            | None -> ()
            // BBs Vortrag aus der Kette gegen YNABs (budgeting-q2h9k), gebaut wie der Hinweis darüber.
            match carryoverDeviationHint category with
            | Some hint ->
                Html.p [
                    prop.custom ("data-testid", "detail-carryover-deviation")
                    prop.className ListRoles.secondary
                    prop.text hint
                ]
            | None -> ()
        ]
    ]

let private detailEntries (category: BudgetCategory) (selected: SelectedCategory) (dispatch: Msg -> unit) =
    match selected.Entries with
    | NotAsked
    | Loading -> Loading.txListSkeleton 3
    | Failure message ->
        Html.div [
            prop.className "px-4"
            prop.children [ ErrorDisplay.card message (Some (fun () -> dispatch LoadCategoryEntries)) ]
        ]
    | Success entries ->
        React.Fragment [
            if List.isEmpty entries then
                Card.noEntriesInMonth "detail-empty" Card.NoEntriesCentered
            else
                Html.div [ prop.children (entries |> List.map (fun e -> detailEntryLine e dispatch)) ]
            detailTotal category entries
        ]

/// Eine Zeile im Aufbau von Verfügbar: Name links, Betrag rechts.
let private buildupLine (testId: string) (label: string) (amount: ReactElement) (isTotal: bool) =
    let lineClass =
        if isTotal then $"{ListRoles.mobileLine1} border-t border-border-subtle pt-2 mt-1"
        else ListRoles.mobileLine1
    let labelClass = if isTotal then ListRoles.primary else ListRoles.secondary
    Html.div [
        prop.custom ("data-testid", testId)
        prop.className lineClass
        prop.children [
            Html.span [ prop.className labelClass; prop.text label ]
            amount
        ]
    ]

/// Aufbau von Verfügbar: Vortrag, Zugewiesen, Aktivität, Verfügbar. Rot nur ein Verfügbar im Minus.
let private availableBuildupView (category: BudgetCategory) =
    let buildup = availableBuildup category
    Html.div [
        prop.custom ("data-testid", "history-buildup")
        prop.className "flex flex-col gap-1"
        prop.children [
            Html.span [ prop.className ListRoles.groupHeader; prop.text "Aufbau von Verfügbar" ]
            buildupLine "history-carry-over" "Vortrag" (detailAmount buildup.CarryOver) false
            buildupLine "history-assigned" "Zugewiesen" (detailAmount buildup.Assigned) false
            buildupLine "history-activity" "Aktivität" (detailAmount buildup.Activity) false
            buildupLine "history-available" "Verfügbar" (availableAmount buildup.Available) true
        ]
    ]

/// Ein Eintrag nach §7.11 (`HistoryList`, budgeting-yarty): Zeit, Kürzel, Text, Betrag; der Stand mit dem Grund eines
/// Fehlschlags steht als Zusatz darunter. Eine Pause und eine Änderung nur in BB haben keinen Stand.
let private historyEntryView (entry: HistoryEntry) =
    HistoryList.rowWithNote
        (entryItem entry)
        [ match entryStatus entry with
          | Some status ->
              Html.span [ prop.className "shrink-0"; prop.children [ historyStatusView status ] ]
              historyFailureWrapped status
          | None -> () ]

/// Der Verlauf der Kategorie im Monat: Bewegungen, Pause-Ereignisse und Target-Änderungen, neueste
/// zuerst. Der Leertext steht nur bei leerer Liste.
let private historyMovements (history: CategoryHistory) =
    Html.div [
        prop.className "flex flex-col px-4"
        prop.children [
            Html.span [ prop.className ListRoles.groupHeader; prop.text "Verlauf" ]
            if List.isEmpty history.Entries then
                HistoryList.empty "Nichts festgehalten in diesem Monat"
            else
                HistoryList.listOf "history-list" (history.Entries |> List.map historyEntryView)
        ]
    ]

[<Literal>]
let private SpendingTitle = "Ausgaben der letzten 6 Monate"

/// Der Abschnitt der Ausgaben: Überschrift und darunter die Balken oder ihr Platzhalter.
let private spendingSection (bars: ReactElement) =
    Html.div [
        prop.custom ("data-testid", "history-spending")
        prop.className "flex flex-col gap-2 px-4"
        prop.children [
            Html.span [ prop.className ListRoles.groupHeader; prop.text SpendingTitle ]
            bars
        ]
    ]

/// Ausgaben der letzten 6 Monate aus dem Kassenbuch, ohne waagrechtes Scrollen.
let private spendingView (currentMonth: string) (history: CategoryHistory) =
    spendingSection (Stats.monthBars SpendingTitle (spendingBars currentMonth history.Spending |> List.map spendingMonthBar))

/// Tab Historie: Aufbau von Verfügbar sofort aus dem Monat, Bewegungen und Ausgaben aus der Abfrage.
/// Beim Laden hält ein Platzhalter die Höhe der Balken.
let private historyTab (model: Model) (category: BudgetCategory) (selected: SelectedCategory) (dispatch: Msg -> unit) =
    Html.div [
        prop.custom ("data-testid", "inspector-history")
        prop.className "flex flex-col gap-4 py-4"
        prop.children [
            // Die Historie kam nach einer Bewegung nicht neu (budgeting-gtrgk): ein Zustand des Tabs, kein Toast.
            match staleHistoryHint model with
            | Some hint ->
                Html.div [
                    prop.className "px-4"
                    prop.children [
                        Feedback.stateHint
                            "history-stale"
                            hint.Text
                            hint.Reasons
                            (Some { Label = "Neu laden"; OnClick = fun () -> dispatch RereadStaleHistory })
                            hint.Running
                    ]
                ]
            | None -> ()
            Html.div [ prop.className "px-4"; prop.children [ availableBuildupView category ] ]
            match selected.History with
            | NotAsked
            | Loading ->
                Loading.txListSkeleton 3
                spendingSection (Stats.monthBarsPlaceholder SpendingMonthCount)
            | Failure message ->
                Html.div [
                    prop.className "px-4"
                    prop.children [ ErrorDisplay.card message (Some (fun () -> dispatch LoadCategoryHistory)) ]
                ]
            | Success history ->
                historyMovements history
                match model.Frame with
                | Success frame -> spendingView frame.CurrentMonth history
                | _ -> ()
        ]
    ]

/// Tab Geld: Umschalter oben, darunter die Kennzahlen, dann der Modus.
let private moneyTab (model: Model) (month: BudgetMonth) (category: BudgetCategory) (dispatch: Msg -> unit) =
    Html.div [
        prop.custom ("data-testid", "inspector-money")
        prop.className "flex flex-col gap-2 p-4"
        prop.children [
            match model.TabMoney with
            | Some tab ->
                moneySwitch tab dispatch
                detailFigures model.AvailableFlash category
                moneyMode model month category tab dispatch
            | None -> detailFigures model.AvailableFlash category
        ]
    ]

/// Status mit Quelle der Pause und Fehlbetrag unter dem Target.
let private targetStatus (category: BudgetCategory) =
    React.Fragment [
        match targetStatusText category with
        | Some status -> detailFigure "target-status" "Status" (Html.span [ prop.className ListRoles.secondary; prop.text status ])
        | None -> ()
        match targetUnderfunded category with
        | Some under -> detailFigure "target-underfunded" "Fehlbetrag" (detailAmount under)
        | None -> ()
    ]

/// Das Target gegenüber YNAB (budgeting-e2z7v): gelb "Nicht in YNAB" mit Grund und "Erneut senden" (ADR 0087
/// Nachtrag), darunter gedämpft, was YNAB nicht zeigt, und an einem pausierten Target "In YNAB nicht gesnoozt"
/// (nicht, wenn BB ohne YNAB läuft).
/// Was erscheint, sagt `targetYnabHints`.
let private targetYnabView (model: Model) (category: BudgetCategory) (dispatch: Msg -> unit) =
    let hints = Components.Budget.TargetEdit.targetYnabHints model.WithoutYnab category
    Html.div [
        prop.custom ("data-testid", "target-ynab")
        prop.className "flex flex-col gap-1"
        prop.children [
            match hints.NotInYnab with
            | Some reason ->
                Html.div [
                    prop.role "status"
                    prop.className "flex items-center gap-2 min-w-0"
                    prop.children [
                        Html.span [
                            prop.className $"{Tokens.FontSizes.xs} {Tokens.Colors.attention} font-medium shrink-0"
                            prop.text TargetNotInYnabText
                        ]
                        Truncate.text ListRoles.muted reason
                        Button.view
                            { Button.defaultProps with
                                Text = "Erneut senden"
                                Variant = Button.Ghost
                                Size = Button.Small
                                // Beschäftigt statt gesperrt, damit der Fokus am Knopf bleibt (Styleguide §5);
                                // gesperrt nur, solange eine andere Kategorie sendet.
                                IsBusy = Components.Budget.TargetEdit.targetRetryRunning category.Id model
                                IsDisabled =
                                    model.TargetYnabRetry.IsSome
                                    && not (Components.Budget.TargetEdit.targetRetryRunning category.Id model)
                                ClassName = Some "shrink-0"
                                OnClick = fun () -> dispatch (RetryTargetToYnab category.Id) }
                    ]
                ]
                // Scheiterte „Erneut senden“, steht der Grund rot unter der Markierung (Regel R3, budgeting-sx9v5).
                match Components.Budget.TargetEdit.targetRetryFailure category.Id model with
                | Some failure ->
                    Html.div [
                        prop.custom ("data-testid", "target-ynab-retry-error")
                        prop.children [ ErrorDisplay.inline' $"Target weiter nicht in YNAB: {failure}" ]
                    ]
                | None -> ()
            | None -> ()
            for gap in hints.Gaps do
                Html.p [ prop.key gap; prop.className ListRoles.muted; prop.text gap ]
            if hints.NotSnoozed then
                Html.p [ prop.className ListRoles.muted; prop.text TargetNotSnoozedText ]
        ]
    ]

/// Tab Target: im laufenden Monat das Formular (budgeting-k8wq3), sonst das Target als Text, dazu Status mit
/// Quelle der Pause, Fehlbetrag und derselbe Pause-Knopf wie im Tab Geld.
let private targetTab (model: Model) (category: BudgetCategory) (isPanel: bool) (dispatch: Msg -> unit) =
    let pause = Components.Budget.PauseView.pauseControlView Components.Budget.PauseView.PauseInTargetTab model category dispatch
    Html.div [
        prop.custom ("data-testid", "inspector-target")
        prop.className "flex flex-col gap-4 p-4"
        prop.children [
            match Components.Budget.TargetEdit.targetTabMode model category with
            | Components.Budget.TargetEdit.NoTargetShown -> Components.Budget.TargetEditView.noTarget model category
            | Components.Budget.TargetEdit.TargetEditable (target, form) ->
                Components.Budget.TargetEditView.editableTarget model category (Some target) form isPanel (targetStatus category) pause dispatch
            | Components.Budget.TargetEdit.TargetCreatable form ->
                Components.Budget.TargetEditView.editableTarget model category None form isPanel Html.none Html.none dispatch
            | Components.Budget.TargetEdit.TargetReadOnly target ->
                Components.Budget.TargetEditView.readOnlyTarget model category target
                targetStatus category
                pause
            targetYnabView model category dispatch
        ]
    ]

/// Der Inhalt des gewählten Tabs, in Panel (`isPanel`) und Sheet derselbe; nur das Formular im Tab Target ordnet
/// Speichern nach der Hülle (budgeting-m4r3z).
let private inspectorContent
    (model: Model)
    (month: BudgetMonth)
    (selected: SelectedCategory)
    (category: BudgetCategory)
    (isPanel: bool)
    (dispatch: Msg -> unit)
    =
    let activeIndex = inspectorTabs |> List.findIndex (fun (_, tab) -> tab = model.Tab)
    // Im Tab Geld steht die Zeile über dem Hauptknopf (`MovesView`), im Tab Target mit Formular über "Target speichern"
    // (`sheetLineAboveSave`, budgeting-kyxjj); in den anderen Tabs steht sie oben.
    let lineOnTop =
        if model.Tab <> MoneyTab && model.SheetLine.IsSome
           && not (Components.Budget.TargetEdit.sheetLineAboveSave model category) then
            Html.div [ prop.className "px-4 pt-3"; prop.children [ sheetLineView model dispatch ] ]
        else
            Html.none
    Tabs.panel "inspector-tabs" activeIndex [
        lineOnTop
        match model.Tab with
        | MoneyTab -> moneyTab model month category dispatch
        | EntriesTab ->
            Html.div [
                prop.custom ("data-testid", "category-detail")
                prop.children [ detailEntries category selected dispatch ]
            ]
        | HistoryTab -> historyTab model category selected dispatch
        | TargetTab -> targetTab model category isPanel dispatch
    ]

let private inspectorTabBar (model: Model) (dispatch: Msg -> unit) =
    Tabs.bar
        "inspector-tabs"
        "Bereiche der Kategorie"
        (inspectorTabs
         |> List.map (fun (label, value) ->
             { Label = label
               IsActive = (model.Tab = value)
               OnClick = fun () -> dispatch (SelectInspectorTab value) }))

/// `˄ ˅` im Kopf des Sheets, neben Schließen: wechselt die Kategorie ohne Schließen. Am Rand fehlt
/// der Pfeil, sein Platz bleibt frei.
let private sheetStepper (model: Model) (shown: BudgetGroup list) (dispatch: Msg -> unit) =
    let arrow testId label icon direction =
        match neighbourCategory direction shown model with
        | Some _ -> Button.sheetArrow testId label icon (fun () -> dispatch (StepCategory direction))
        | None -> Button.sheetArrowGap ()
    [ arrow "inspector-previous" "Vorherige Kategorie" (Icons.chevronUp Icons.SM Icons.Default) Previous
      arrow "inspector-next" "Nächste Kategorie" (Icons.chevronDown Icons.SM Icons.Default) Next ]

/// Der Pin-Knopf (budgeting-w9yt4) zwischen den Schrittpfeilen und Schließen, im Panel rechts im Kopf. Ohne geladene
/// Pins fehlt er: ein Umschalten ohne Stand überschriebe die gespeicherte Liste.
let private pinButton (pin: InspectorPin option) (category: BudgetCategory) =
    match pin with
    | Some pin ->
        Button.pinToggle "inspector-pin" (pin.IsPinned category.Id) (fun () -> pin.Toggle category.Id)
    | None -> Html.none

/// Offene Verschiebungen im festen Bereich des Sheets. Es deckt die Seite ab, der Hinweis dort wäre
/// nach Ablauf des Toasts nicht mehr bedienbar.
let private sheetRetries (model: Model) (dispatch: Msg -> unit) =
    if List.isEmpty model.OpenRetries then
        Html.none
    else
        Html.div [
            prop.className "flex flex-col gap-2 pb-2"
            prop.children [ moveRetries model model.OpenRetries dispatch ]
        ]

/// Die gewählte Kategorie im geladenen Monat, für Sheet und Panel.
let sheetCategory (model: Model) =
    match model.Selected, model.Month with
    | Some selected, Success month ->
        selectedCategory month selected |> Option.map (fun found -> selected, month, found)
    | _ -> None

/// Offene Verschiebungen auf der Seite. Steht das Sheet offen, trägt es den Hinweis: genau eine Stelle.
let pageRetries (isPanel: bool) (model: Model) : OpenMoveRetry list =
    if isPanel || (sheetCategory model).IsNone then model.OpenRetries else []

/// Was das Panel ohne gezeigte Kategorie trägt.
type EmptyPanel =
    | PanelLoading
    /// Kein Monat geladen oder das Laden ist gescheitert: es kommt kein Inhalt nach.
    | PanelBlank
    /// Ohne Auswahl mit geladenem Monat: Monat, vier Summen und „Braucht dich“ (budgeting-me13q).
    | PanelOverview of BudgetMonth

let emptyPanel (model: Model) : EmptyPanel =
    match model.Selected, model.Month with
    | Some _, Loading -> PanelLoading
    | None, Success month -> PanelOverview month
    | _ -> PanelBlank

/// Eine Zeile von „Braucht dich“; was ein Klick schickt, sagt `PanelOverview.needsYouRowMsg`. Der Schlüssel ist die
/// Kategorie, „Alle …“ und „Targets prüfen“ haben feste Schlüssel.
let private needsYouRowView (dispatch: Msg -> unit) (row: Components.Budget.PanelOverview.NeedsYouRow) =
    let onClick () = dispatch (Components.Budget.PanelOverview.needsYouRowMsg row)
    let key, element =
        match row with
        | Components.Budget.PanelOverview.NeedsOverdrawn c ->
            string c.Id, Detail.needsYouCategoryRow c.Name "überzogen" Detail.NeedsError Detail.NeedsError (moneyText c.Available) onClick
        | Components.Budget.PanelOverview.NeedsUncategorized (count, amount, _) ->
            // „ohne Kategorie“ in Gelb, der Betrag in Rot: zwei Zustände in einer Zeile (§2, Entscheidung Roman).
            let bookings = Components.Budget.Overspent.bookingsText count
            "uncategorized", Detail.needsYouCategoryRow bookings "ohne Kategorie" Detail.NeedsAttention Detail.NeedsError (moneyText amount) onClick
        | Components.Budget.PanelOverview.NeedsMissing (c, missing) ->
            string c.Id, Detail.needsYouCategoryRow c.Name "fehlt" Detail.NeedsAttention Detail.NeedsAttention (moneyText missing) onClick
        | Components.Budget.PanelOverview.NeedsAllMissing n ->
            "all-missing", Detail.needsYouAllRow $"Alle {n} mit Fehlbetrag" onClick
        | Components.Budget.PanelOverview.NeedsTargetCheck n ->
            "target-check", Detail.needsYouCheckRow "Targets prüfen" n onClick
    Html.div [ prop.key key; prop.children [ element ] ]

/// Das Panel ohne Auswahl ab 1024 px (budgeting-me13q): Monat, vier Summen, „Braucht dich“ und der Hinweis unten.
let private overviewView (model: Model) (month: BudgetMonth) (dispatch: Msg -> unit) =
    let totals = monthTotals month
    let figure label (m: Money) = Stats.panelFigure label (Money.panelFigureValue m.Amount m.Currency)
    let rows = Components.Budget.PanelOverview.needsYouOf model
    Detail.budgetOverview [
        Detail.budgetOverviewHead (monthLabel month.Month) "Keine Kategorie gewählt"
        Detail.overviewTiles [
            figure "Zugewiesen" totals.Assigned
            figure "Aktivität" totals.Activity
            Stats.panelFigure "Verfügbar" (Money.availableFigure totals.Available.Amount totals.Available.Currency)
            figure "Targets im Monat" totals.TargetsMonthly
        ]
        Detail.needsYouSection [
            match rows with
            | [] -> Detail.needsYouNothing "✓ Nichts offen"
            | rows -> yield! rows |> List.map (needsYouRowView dispatch)
        ]
        Detail.budgetOverviewHint ()
    ]

/// Das Sheet unter 1024 px. Immer gerendert, damit es ein- und ausfährt. Beim Ausfahren hält
/// `BottomSheet.inspector` den letzten Inhalt.
/// `factsheetRow`: die Zeile zum Steckbrief zwischen Kopf und Tabs (factsheets-zpdet), `None` ohne Zeile. Die Wurzel baut
/// sie aus dem Lesemodell der Steckbriefe, das Budget kennt die Steckbriefe nicht.
let inspectorSheet
    (pin: InspectorPin option)
    (factsheetRow: System.Guid -> ReactElement option)
    (model: Model)
    (shown: BudgetGroup list)
    (dispatch: Msg -> unit)
    =
    let props title subtitle isOpen : BottomSheet.BottomSheetProps =
        { IsOpen = isOpen
          OnClose = fun () -> dispatch CloseInspector
          Title = title
          Subtitle = subtitle
          Footer = None }
    let weekdayChoice =
        sheetCategory model
        |> Option.bind (fun (_, _, (category, _)) -> Components.Budget.TargetEditView.weekdayChoiceInSheet model category dispatch)
    match sheetCategory model, model.TabMoney, weekdayChoice with
    // Die Gegenseite beim Verschieben: die Auswahl ersetzt den Inhalt des Sheets (§7.15, ledger-ea70s), Wahl oder
    // Schließen führen zurück. Betrag und Modus stehen im Modell und bleiben.
    | Some (_, month, (category, _)), Some tab, _ when model.Tab = MoneyTab && tab.Transfer.PickerOpen ->
        let picker = counterpartPickerProps model month tab dispatch
        BottomSheet.inspector
            { IsOpen = true
              OnClose = picker.OnClose
              Title = CategoryPicker.sheetTitle []
              // Wie an den anderen Stellen nennt die Unterzeile, wofür gewählt wird: die Kategorie im Monat.
              Subtitle = Some $"{category.Name} · {monthLabel month.Month}"
              Footer = None }
            []
            []
            [ CategoryPicker.sheetContent picker ]
    | Some (_, month, (category, _)), _, Some choice ->
        // Die Auswahl des Wochentags ersetzt den Inhalt des Sheets wie die Gegenseite (§7.15, budgeting-h2brj); Wahl,
        // „Zurück“ oder Schließen führen zum Tab Target zurück, die Eingaben stehen im Modell und bleiben.
        BottomSheet.inspector
            { IsOpen = true
              OnClose = fun () -> dispatch CloseTargetWeekdayChoice
              Title = "Wochentag"
              Subtitle = Some $"{category.Name} · {monthLabel month.Month}"
              Footer = None }
            []
            []
            [ choice ]
    | Some (selected, month, (category, groupName)), _, _ ->
        // Im Tab Target steht „Target speichern“ im festen Fuß (budgeting-m4r3z), die anderen Tabs haben keinen.
        BottomSheet.inspector
            { props category.Name (Some $"{groupName} · {monthLabel month.Month}") true with
                Footer = Components.Budget.TargetEditView.sheetFooter model category dispatch }
            (sheetStepper model shown dispatch @ [ pinButton pin category ])
            [ factsheetRow category.Id |> Option.defaultValue Html.none
              sheetRetries model dispatch
              inspectorTabBar model dispatch ]
            // `-mx-5` hebt den Rand von `.sheet-body` auf, die Zeilen tragen ihn selbst.
            [ Html.div [
                  prop.custom ("data-testid", "budget-inspector")
                  prop.className "-mx-5"
                  prop.children [ inspectorContent model month selected category false dispatch ]
              ] ]
    | None, _, _ -> BottomSheet.inspector (props "" None false) [] [] []

/// Das Panel ab 1024 px. Ohne Auswahl steht die Übersicht des Monats da (budgeting-me13q), mit Auswahl oben der
/// Rückweg „‹ <Monat>“; die Höhe bleibt gleich. Beim Blättern bleibt der Inhalt stehen, gedimmt. Lädt der Monat bei
/// bestehender Auswahl, steht ein Skeleton da. Ohne Monat oder nach einem Ladefehler bleibt das Panel leer.
let inspectorPanel (pin: InspectorPin option) (factsheetRow: System.Guid -> ReactElement option) (model: Model) (dispatch: Msg -> unit) =
    // Die Hülle ist dieselbe wie im Kassenbuch (design-system-gcpws, §7.6): unter dem Seitenkopf, ohne Karte, 30 % breit.
    Detail.panelWith "budget-inspector" "Kategorie" [
      Html.div [
        prop.className $"flex min-h-0 flex-1 flex-col {monthChangeClass model}"
        prop.children [
            match sheetCategory model with
            | Some (selected, month, (category, groupName)) ->
                let row = factsheetRow category.Id
                // Rückweg zur Übersicht (budgeting-me13q): „‹ <Monat>“ und ✕ gehen beide den Weg von `CloseInspector`.
                Html.div [
                    prop.className "shrink-0"
                    prop.children [
                        Detail.backRow (monthLabel month.Month) "Detail schließen" (fun () -> dispatch CloseInspector)
                    ]
                ]
                // Mit der Zeile zum Steckbrief rückt sie 4 px näher an den Kopf (Skizze: unten 8 statt 12 px Innenabstand).
                Html.div [
                    prop.className (if row.IsSome then "flex items-start gap-2 px-4 pt-4 pb-3 shrink-0" else "flex items-start gap-2 p-4 shrink-0")
                    prop.children [
                        Html.div [
                            prop.className "flex flex-col gap-1 flex-1 min-w-0"
                            prop.children [
                                Html.h2 (Truncate.textProps ListRoles.primary category.Name)
                                Truncate.text ListRoles.secondary $"{groupName} · {monthLabel month.Month}"
                            ]
                        ]
                        pinButton pin category
                    ]
                ]
                match row with
                | Some element -> Html.div [ prop.className "shrink-0"; prop.children [ element ] ]
                | None -> Html.none
                Html.div [ prop.className "shrink-0"; prop.children [ inspectorTabBar model dispatch ] ]
                Html.div [
                    prop.className "flex-1 min-h-0 overflow-y-auto"
                    prop.children [ inspectorContent model month selected category true dispatch ]
                ]
            | None ->
                match emptyPanel model with
                | PanelLoading -> Loading.txListSkeleton 3
                | PanelOverview month -> overviewView model month dispatch
                | PanelBlank -> ()
        ]
      ]
    ]
