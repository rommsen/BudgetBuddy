/// Der Ablauf des Reports „Ausgabenentwicklung“ (budgeting-s0shb). Der Zustand (Zeitraum, gewählte Kategorie, offene
/// Abschnitte) gilt, solange der Tab offen ist; beim Betreten beginnt er neu.
module Components.Reports.TrendState

open Elmish
open Client
open Types
open Components.Reports.Types
open Components.Reports.TrendTypes

/// Liest den Report für den Zeitraum des Modells, als Laden Nummer `load`. Der Aufruf liegt hinter einem Lambda, damit
/// `update` unter .NET läuft.
let private loadCmd (load: int) (query: Shared.Budgeting.SpendingTrendQuery) : Cmd<Msg> =
    Cmd.OfAsync.either
        (fun q -> Retry.reading Api.budget.getSpendingTrendReport q)
        query
        (fun result -> Loaded (load, result))
        (fun ex -> Loaded (load, Error (Retry.failureText ex)))

/// Startet ein neues Laden: die Nummer steigt, eine ältere Antwort gilt danach nicht mehr. Gewählte Kategorie und offene
/// Abschnitte gehören zum alten Zeitraum.
let private reload (model: Model) : Model * Cmd<Msg> =
    let load = model.Load + 1
    { model with Load = load; Report = Loading; Selected = None; Expanded = Set.empty }, loadCmd load (queryOf model)

/// Ein neuer Zeitraum: übernehmen und laden; ein gleicher Zeitraum lädt nicht neu.
let private withPeriod (period: Period) (model: Model) : Model * Cmd<Msg> =
    let changed = { model with Period = period }
    if rangeOf model = rangeOf changed then changed, Cmd.none else reload changed

let private focus (selector: string) : Cmd<Msg> =
    Cmd.ofEffect (fun _ -> Client.DesignSystem.Viewport.focusField selector)

/// Die Zeile, die nach „<n> weitere zeigen“ als erste neu dasteht.
let private firstHiddenRow (section: TrendSection) (model: Model) : string option =
    match model.Report with
    | Success report -> rowsOf section report |> List.tryItem CollapsedRows |> Option.map rowKey
    | _ -> None

let update (msg: Msg) (model: Model) : Model * Cmd<Msg> =
    match msg with
    | Entered today -> reload { initAt today with Load = model.Load }
    | Loaded (load, _) when load <> model.Load -> model, Cmd.none
    | Loaded (_, Ok report) ->
        // Die erste Buchung nennt nur eine Antwort, deren Vergleichszeitraum vor ihr beginnt. Sie bleibt danach bekannt.
        let firstBooking = report.LedgerStartsIn |> Option.bind tryMonthIndex |> Option.orElse model.FirstBooking
        { model with Report = Success report; FirstBooking = firstBooking }, Cmd.none
    | Loaded (_, Error message) -> { model with Report = Failure message }, Cmd.none
    | RetryLoad -> reload model
    | ShiftEarlier when canShiftEarlier model -> withPeriod (shifted -1 model) model
    | ShiftLater when canShiftLater model -> withPeriod (shifted 1 model) model
    | ShiftEarlier
    | ShiftLater -> model, Cmd.none
    | ChoosePreset preset -> withPeriod (Preset preset) { model with MenuOpen = false }
    | ChooseCustom -> { model with Period = Custom (rangeOf model) }, Cmd.none
    | ChooseFrom from -> withPeriod (withFromUpTo MaxTrendMonths (lastFullMonth model.CurrentMonth) (rangeOf model) from) model
    | ChooseTo until -> withPeriod (withToUpTo MaxTrendMonths (lastFullMonth model.CurrentMonth) (rangeOf model) until) model
    | OpenMenu -> { model with MenuOpen = true }, Cmd.none
    | CloseMenu -> { model with MenuOpen = false }, Cmd.none
    | SelectRow key -> { model with Selected = Some key; MenuOpen = false }, Cmd.none
    | CloseDetail -> { model with Selected = None }, (model.Selected |> Option.map (rowSelector >> focus) |> Option.defaultValue Cmd.none)
    | DismissedByEscape ->
        match escapeTarget model with
        | Some selector when model.MenuOpen -> { model with MenuOpen = false }, focus selector
        | Some selector -> { model with Selected = None }, focus selector
        | None -> model, Cmd.none
    | ShowAllRows section ->
        // Der Knopf verschwindet beim Druck. Die neue Zeile steht erst nach dem nächsten Bild da.
        let toFirstNewRow =
            match firstHiddenRow section model with
            | Some key -> Cmd.ofEffect (fun _ -> Client.DesignSystem.Viewport.focusFieldNextFrame (rowSelector key))
            | None -> Cmd.none
        { model with Expanded = model.Expanded.Add section }, toFirstNewRow
    // Fängt `Client.State` ab, bevor die Nachricht hier ankommt.
    | ShowInLedger _
    | OpenBooking _ -> model, Cmd.none
