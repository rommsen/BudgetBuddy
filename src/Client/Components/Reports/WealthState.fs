/// Der Ablauf des Reports „Vermögen“ (ledger-xk67j). Der Zustand (Zeitraum, gewählter Stichtag) gilt, solange der Tab offen
/// ist; beim Betreten beginnt er neu.
module Components.Reports.WealthState

open Elmish
open Client
open Types
open Components.Reports.Types
open Components.Reports.WealthTypes

/// Liest die Lesesicht für den Zeitraum des Modells, als Laden Nummer `load`. Der Aufruf liegt hinter einem Lambda, damit
/// `update` unter .NET läuft.
let private loadCmd (load: int) (query: Shared.Domain.WealthQuery) : Cmd<Msg> =
    Cmd.OfAsync.either
        (fun q -> Retry.reading Api.ledger.getWealth q)
        query
        (fun result -> Loaded (load, result))
        (fun ex -> Loaded (load, Error (Retry.failureText ex)))

/// Startet ein neues Laden: die Nummer steigt, eine ältere Antwort gilt danach nicht mehr. Der gewählte Stichtag gehört
/// zum alten Zeitraum, danach gilt wieder der letzte.
let private reload (model: Model) : Model * Cmd<Msg> =
    let load = model.Load + 1
    { model with Load = load; Wealth = Loading; Selected = None }, loadCmd load (queryOf model)

/// Ein neuer Zeitraum: übernehmen und laden; ein gleicher Zeitraum lädt nicht neu.
let private withPeriod (period: Period) (model: Model) : Model * Cmd<Msg> =
    let changed = { model with Period = period }
    if rangeOf model = rangeOf changed then changed, Cmd.none else reload changed

/// Die Antwort bringt die erste Buchung mit; verschiebt die den Zeitraum (unter „Alles“), lädt die Seite den neuen
/// Zeitraum. Die Antwort darauf bringt dieselbe erste Buchung, deshalb lädt sie nicht noch einmal.
let private answered (wealth: Shared.Domain.WealthView) (model: Model) : Model * Cmd<Msg> =
    let updated =
        { model with
            Wealth = Success wealth
            FirstBooking = wealth.FirstBookingMonth |> Option.bind tryMonthIndex }
    if rangeOf model = rangeOf updated then updated, Cmd.none else reload updated

let update (msg: Msg) (model: Model) : Model * Cmd<Msg> =
    match msg with
    | Entered today -> reload { initAt today with Load = model.Load }
    | Loaded (load, _) when load <> model.Load -> model, Cmd.none
    | Loaded (_, Ok wealth) -> answered wealth model
    | Loaded (_, Error message) -> { model with Wealth = Failure message }, Cmd.none
    | RetryLoad -> reload model
    | ShiftEarlier when canShiftEarlier model ->
        withPeriod (shiftPeriod -1 model.CurrentMonth model.FirstBooking model.Period) model
    | ShiftLater when canShiftLater model.CurrentMonth model.FirstBooking model.Period ->
        withPeriod (shiftPeriod 1 model.CurrentMonth model.FirstBooking model.Period) model
    | ShiftEarlier
    | ShiftLater -> model, Cmd.none
    | ChoosePreset preset -> withPeriod (Preset preset) { model with MenuOpen = false }
    | ChooseCustom -> { model with Period = Custom (rangeOf model) }, Cmd.none
    | ChooseFrom from -> withPeriod (withFrom model.CurrentMonth model.FirstBooking model.Period from) model
    | ChooseTo until -> withPeriod (withTo model.CurrentMonth model.FirstBooking model.Period until) model
    | OpenMenu -> { model with MenuOpen = true }, Cmd.none
    | CloseMenu -> { model with MenuOpen = false }, Cmd.none
    | MenuDismissedByEscape when model.MenuOpen ->
        { model with MenuOpen = false },
        Cmd.ofEffect (fun _ -> Client.DesignSystem.Viewport.focusField $"[data-testid=\"{menuTrigger PeriodMenu}\"]")
    | MenuDismissedByEscape -> model, Cmd.none
    | SelectPoint index -> { model with Selected = Some index }, Cmd.none
    // „Heute zeigen“ verschwindet beim Druck, sein Fokus geht auf den letzten Balken.
    | ShowToday ->
        { model with Selected = None },
        Cmd.ofEffect (fun _ -> Client.DesignSystem.Viewport.focusField "[data-testid=\"wealth-month\"]:last-of-type")
    // Fängt `Client.State` ab, bevor die Nachricht hier ankommt.
    | OpenAccount _ -> model, Cmd.none
