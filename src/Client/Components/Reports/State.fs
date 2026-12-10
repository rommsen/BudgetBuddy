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
        (fun ex -> Loaded (load, Error ex.Message))

/// Startet ein neues Laden für den Zeitraum des Modells: die Nummer steigt, eine ältere Antwort gilt danach nicht mehr.
let private reload (model: Model) : Model * Cmd<Msg> =
    let load = model.Load + 1
    { model with Load = load; Report = Loading },
    loadCmd load (queryOf model.CurrentMonth model.FirstBooking model.Period)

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
    | Entered today -> reload { initAt today with Load = model.Load }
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
    | ToggleFold fold ->
        let toggled = if model.Toggled.Contains fold then model.Toggled.Remove fold else model.Toggled.Add fold
        { model with Toggled = toggled }, Cmd.none
    | ToggleCategory id ->
        let excluded = if model.Excluded.Contains id then model.Excluded.Remove id else model.Excluded.Add id
        { model with Excluded = excluded }, Cmd.none
    | ToggleCategoryGroup ids -> { model with Excluded = toggleGroup model.Excluded ids }, Cmd.none
    | SelectAllCategories -> { model with Excluded = Set.empty }, Cmd.none
    | SelectNoCategories ->
        let ids = model.Categories |> List.collect (snd >> List.map fst)
        { model with Excluded = Set.union model.Excluded (Set.ofList ids) }, Cmd.none
    | SearchCategories text -> { model with CategorySearch = text }, Cmd.none
