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
    let before = periodRange model.CurrentMonth model.FirstBooking model.Period
    let after = periodRange model.CurrentMonth model.FirstBooking period
    if before = after then { model with Period = period }, Cmd.none
    else reload { model with Period = period }

let update (msg: Msg) (model: Model) : Model * Cmd<Msg> =
    match msg with
    | Entered today -> reload { initAt today with Load = model.Load }
    | Loaded (load, _) when load <> model.Load -> model, Cmd.none
    | Loaded (_, Ok report) ->
        { model with
            Report = Success report
            FirstBooking = report.FirstBookingMonth |> Option.bind tryMonthIndex },
        Cmd.none
    | Loaded (_, Error message) -> { model with Report = Failure message }, Cmd.none
    | RetryLoad -> reload model
    | ShiftEarlier -> withPeriod (shiftPeriod -1 model.CurrentMonth model.FirstBooking model.Period) model
    | ShiftLater when canShiftLater model.CurrentMonth model.FirstBooking model.Period ->
        withPeriod (shiftPeriod 1 model.CurrentMonth model.FirstBooking model.Period) model
    | ShiftLater -> model, Cmd.none
    | ChoosePreset preset -> withPeriod (Preset preset) { model with Menu = None }
    | ChooseCustom ->
        let first, last = periodRange model.CurrentMonth model.FirstBooking model.Period
        { model with Period = Custom (first, last) }, Cmd.none
    | ChooseFrom from -> withPeriod (withFrom model.CurrentMonth model.FirstBooking model.Period from) model
    | ChooseTo until -> withPeriod (withTo model.CurrentMonth model.FirstBooking model.Period until) model
    | OpenMenu menu -> { model with Menu = Some menu; CategorySearch = "" }, Cmd.none
    | CloseMenu -> { model with Menu = None }, Cmd.none
    | ToggleFold fold ->
        let toggled = if model.Toggled.Contains fold then model.Toggled.Remove fold else model.Toggled.Add fold
        { model with Toggled = toggled }, Cmd.none
    | ToggleCategory id ->
        let excluded = if model.Excluded.Contains id then model.Excluded.Remove id else model.Excluded.Add id
        { model with Excluded = excluded }, Cmd.none
    | ToggleCategoryGroup ids -> { model with Excluded = toggleGroup model.Excluded ids }, Cmd.none
    | SelectAllCategories -> { model with Excluded = Set.empty }, Cmd.none
    | SelectNoCategories ->
        match model.Report with
        | Success report ->
            let ids = categoriesOf report |> List.collect (snd >> List.map fst)
            { model with Excluded = Set.union model.Excluded (Set.ofList ids) }, Cmd.none
        | _ -> model, Cmd.none
    | SearchCategories text -> { model with CategorySearch = text }, Cmd.none
