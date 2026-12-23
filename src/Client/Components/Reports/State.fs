/// Der Ablauf der Seite „Reports“ (budgeting-jjy6p). Der Zustand (Zeitraum, Kategorien, offene Gruppen) gilt, solange
/// die Seite offen ist; beim Betreten beginnt sie neu.
module Components.Reports.State

open Elmish
open Client
open Types
open Components.Reports.Types

/// Liest den Report für den Zeitraum des Modells, als Laden Nummer `load`. Der Aufruf liegt hinter einem Lambda, damit
/// `update` unter .NET läuft.
let private loadCmd (load: int) (query: Shared.Budgeting.IncomeExpenseQuery) : Cmd<Msg> =
    Cmd.OfAsync.either
        (fun q -> Retry.reading Api.budget.getIncomeExpenseReport q)
        query
        (fun result -> Loaded (load, result))
        (fun ex -> Loaded (load, Error (Retry.failureText ex)))

/// Startet ein neues Laden für den Zeitraum des Modells: die Nummer steigt, eine ältere Antwort gilt danach nicht mehr.
/// Offene Buchungen schließen, ihre Zeile und ihr Monat gehören zum alten Zeitraum.
let private reload (model: Model) : Model * Cmd<Msg> =
    let load = model.Load + 1
    { model with Load = load; Report = Loading; Drill = None },
    loadCmd load (queryOf model.CurrentMonth model.FirstBooking model.Period)

// ============================================
// Buchungen zu einem Betrag (budgeting-rp097)
// ============================================

/// Liest die Buchungen zu `request` als Laden Nummer `load`. Die Aufrufe liegen hinter Lambdas, damit `update` unter
/// .NET läuft; keiner fragt YNAB.
let private drillCmd (load: int) (subject: DrillSubject) (request: DrillRequest) : Cmd<Msg> =
    let answer result = DrillLoaded (load, result)
    match request with
    | MonthEntriesRequest query ->
        Cmd.OfAsync.either
            (fun q -> Retry.reading Api.ledger.getCategoryMonthEntries q)
            query
            (fun result -> answer (result |> Result.map (entriesOfMonth subject)))
            (fun ex -> answer (Error (Retry.failureText ex)))
    | UncategorizedRequest query ->
        Cmd.OfAsync.either
            (fun q -> Retry.reading Api.ledger.getLedgerEntriesPage q)
            query
            (fun page -> answer (Ok (entriesOfPage page)))
            (fun ex -> answer (Error (Retry.failureText ex)))

/// Zeigt `drill` und lädt seine Buchungen mit neuer Nummer; eine Antwort zu einer früheren Zelle gilt danach nicht.
/// Ohne bekannte Kategorie der Einnahmen steht die Meldung gleich da.
let private showDrill (drill: Drill) (model: Model) : Model * Cmd<Msg> =
    let load = model.DrillLoad + 1
    match drillRequest drill with
    | Ok request ->
        { model with Drill = Some { drill with Entries = Loading }; DrillLoad = load }, drillCmd load drill.Subject request
    | Error message -> { model with Drill = Some { drill with Entries = Failure message }; DrillLoad = load }, Cmd.none

/// Öffnet die Buchungen einer Zeile. Ohne Monat (Tipp auf die Zeile am Handy) der neueste volle Monat. Dieselbe Zelle
/// noch einmal lädt nicht neu, außer sie zeigt eine Meldung (dann kann die Kategorie der Einnahmen inzwischen da sein).
let private openDrill (subject: DrillSubject) (incomeCategory: System.Guid option) (month: MonthIndex option) (model: Model) =
    let report =
        match model.Report with
        | Success report -> Some report
        | _ -> None
    match report |> Option.bind (fun r -> month |> Option.orElse (startMonth r)) with
    | Some chosen ->
        match model.Drill with
        | Some open' when
            open'.Subject = subject && open'.Month = chosen && not (RemoteData.isFailure open'.Entries)
            ->
            model, Cmd.none
        | _ ->
            let shown, cmd =
                showDrill
                    { Subject = subject; IncomeCategory = incomeCategory; Month = chosen; Entries = Loading }
                    { model with Menu = None }
            // Ein Klick auf eine Zelle: das Panel macht die Karte schmaler, die Zelle rollt waagerecht ins Bild
            // (Review zu budgeting-rp097). Ein Tipp auf die Zeile (ohne Monat) öffnet das Sheet, da rollt nichts.
            let reveal =
                match month with
                | Some _ ->
                    Cmd.ofEffect (fun _ ->
                        Client.DesignSystem.Viewport.revealNearest (cellSelector (cellKey (rowKeyOf subject) chosen)))
                | None -> Cmd.none
            shown, Cmd.batch [ cmd; reveal ]
    | None -> model, Cmd.none

/// Ein neuer Zeitraum: übernehmen und laden; ein gleicher Zeitraum lädt nicht neu.
let private withPeriod (period: Period) (model: Model) : Model * Cmd<Msg> =
    let changed = { model with Period = period }
    if rangeOf model = rangeOf changed then changed, Cmd.none else reload changed

/// Die Antwort zum laufenden Laden. Sie bringt die erste Buchung mit; verschiebt die den Zeitraum (unter „Alles“, wenn
/// die erste Buchung vorher unbekannt oder anders war), lädt die Seite den neuen Zeitraum. Die Antwort darauf bringt
/// dieselbe erste Buchung, deshalb lädt sie nicht noch einmal (Review-Bug zu budgeting-jjy6p).
let private answered (report: Shared.Budgeting.IncomeExpenseReport) (model: Model) : Model * Cmd<Msg> =
    let updated =
        { model with
            Report = Success report
            FirstBooking = report.FirstBookingMonth |> Option.bind tryMonthIndex
            Categories = categoriesOf report }
    if rangeOf model = rangeOf updated then updated, Cmd.none else reload updated

let update (msg: Msg) (model: Model) : Model * Cmd<Msg> =
    match msg with
    | Entered today -> reload { initAt today with Load = model.Load; DrillLoad = model.DrillLoad }
    | Loaded (load, _) when load <> model.Load -> model, Cmd.none
    | Loaded (_, Ok report) -> answered report model
    | Loaded (_, Error message) -> { model with Report = Failure message }, Cmd.none
    | RetryLoad -> reload model
    | ShiftEarlier -> withPeriod (shiftPeriod -1 model.CurrentMonth model.FirstBooking model.Period) model
    | ShiftLater when canShiftLater model.CurrentMonth model.FirstBooking model.Period ->
        withPeriod (shiftPeriod 1 model.CurrentMonth model.FirstBooking model.Period) model
    | ShiftLater -> model, Cmd.none
    | ChoosePreset preset -> withPeriod (Preset preset) { model with Menu = None }
    | ChooseCustom ->
        let first, last = rangeOf model
        { model with Period = Custom (first, last) }, Cmd.none
    | ChooseFrom from -> withPeriod (withFrom model.CurrentMonth model.FirstBooking model.Period from) model
    | ChooseTo until -> withPeriod (withTo model.CurrentMonth model.FirstBooking model.Period until) model
    | OpenMenu menu -> { model with Menu = Some menu; CategorySearch = "" }, Cmd.none
    | CloseMenu -> { model with Menu = None }, Cmd.none
    | MenuDismissedByEscape ->
        match escapeFocusTarget "Escape" model.Menu with
        | Some testId ->
            { model with Menu = None },
            Cmd.ofEffect (fun _ -> Client.DesignSystem.Viewport.focusField $"[data-testid=\"{testId}\"]")
        | None -> model, Cmd.none
    | ToggleFold fold -> { model with Folds = toggleFold fold model.Folds }, Cmd.none
    | SetAllGroups opened -> { model with Folds = setAllGroups opened model.Folds }, Cmd.none
    | ToggleCategory id ->
        let excluded = if model.Excluded.Contains id then model.Excluded.Remove id else model.Excluded.Add id
        { model with Excluded = excluded }, Cmd.none
    | ToggleCategoryGroup ids -> { model with Excluded = toggleGroup model.Excluded ids }, Cmd.none
    | SelectAllCategories -> { model with Excluded = Set.empty }, Cmd.none
    | SelectNoCategories ->
        let ids = model.Categories |> List.collect (snd >> List.map fst)
        { model with Excluded = Set.union model.Excluded (Set.ofList ids) }, Cmd.none
    | SearchCategories text -> { model with CategorySearch = text }, Cmd.none
    | OpenDrill (subject, incomeCategory, month) -> openDrill subject incomeCategory month model
    | ChooseDrillMonth (month, incomeCategory) ->
        match model.Drill with
        | Some drill when drill.Month <> month ->
            showDrill { drill with Month = month; IncomeCategory = incomeCategory |> Option.orElse drill.IncomeCategory } model
        | _ -> model, Cmd.none
    | DrillLoaded (load, _) when load <> model.DrillLoad -> model, Cmd.none
    | DrillLoaded (_, result) ->
        let entries =
            match result with
            | Ok entries -> Success entries
            | Error message -> Failure message
        { model with Drill = model.Drill |> Option.map (fun d -> { d with Entries = entries }) }, Cmd.none
    | RetryDrill incomeCategory ->
        match model.Drill with
        | Some drill -> showDrill { drill with IncomeCategory = incomeCategory |> Option.orElse drill.IncomeCategory } model
        | None -> model, Cmd.none
    | CloseDrill -> { model with Drill = None; DrillLoad = model.DrillLoad + 1 }, Cmd.none
    | DrillDismissedByEscape ->
        match drillEscapeTarget model with
        | Some key ->
            { model with Drill = None; DrillLoad = model.DrillLoad + 1 },
            Cmd.ofEffect (fun _ -> Client.DesignSystem.Viewport.focusField (cellSelector key))
        | None -> model, Cmd.none
    // Fängt `Client.State` ab, bevor die Nachricht hier ankommt.
    | ShowDrillInLedger
    | OpenDrillEntry _ -> model, Cmd.none
