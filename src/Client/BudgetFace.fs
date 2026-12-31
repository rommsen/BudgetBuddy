/// Buddys Gesicht zeigt den Budgetstatus (design-system-de2yr): liest den laufenden Monat auf jeder Seite, unabhängig von
/// Übersicht und Budget, und gibt das Gesicht zum Status weiter. Wann gelesen wird, sagt `State.budgetMayHaveChanged`.
module BudgetFace

open System
open Elmish
open Types
open Client.DesignSystem
open Components.Budget.Status

type Model =
    { /// Der zuletzt gelesene Status, `None` vor dem ersten. Nach einem Fehler bleibt der letzte stehen.
      Status: BudgetStatus option
      /// Der laufende Monat beim jüngsten Anlass ("YYYY-MM-01"), leer vor dem Start.
      Month: string
      /// Wann `Status` gelesen wurde. `None`, solange er fehlt oder als alt gilt.
      ReadAt: DateTime option
      /// Die Nummer des jüngsten Lesens; eine Antwort mit anderer Nummer ist überholt.
      Request: int
      /// Läuft das jüngste Lesen noch?
      Reading: bool }

let init : Model = { Status = None; Month = ""; ReadAt = None; Request = 0; Reading = false }

type Msg =
    /// Das Budget kann sich geändert haben, oder die App startet.
    | Needed of today: DateTime
    /// Die App kam in den Vordergrund, das Fenster zeigt jetzt den Kopf, oder ein neuer Monat hat begonnen: lesen, wenn der
    /// Stand alt ist.
    | Refresh of now: DateTime * today: DateTime
    /// Eine Seite hat diesen Monat gelesen. Widerspricht er dem Status oder fehlt der noch, und läuft kein Lesen, liest das
    /// Gesicht nach: so folgt es auch einer Änderung von einem anderen Gerät, und die Antwort einer Seite kann es nie auf einen
    /// älteren Stand setzen.
    | MonthSeen of Shared.Budgeting.BudgetMonth
    | MonthRead of request: int * now: DateTime * Result<Shared.Budgeting.BudgetMonth, string>

type Ports =
    { /// Zeigt das Fenster den Kopf (ab 1024 px)? Ohne Kopf liest BB nichts.
      HeadShown: unit -> bool
      LoadMonth: string -> Async<Result<Shared.Budgeting.BudgetMonth, string>>
      Show: BuddyFace.Face -> unit }

let faceOf (status: BudgetStatus) : BuddyFace.Face =
    match status with
    | StatusGreen -> BuddyFace.Green
    | StatusYellow -> BuddyFace.Yellow
    | StatusRed -> BuddyFace.Red

let private read (ports: Ports) (month: string) (model: Model) : Model * Cmd<Msg> =
    let request = model.Request + 1
    { model with
        Month = month
        Request = request
        Reading = true },
    Cmd.OfAsync.either
        ports.LoadMonth
        month
        (fun result -> MonthRead (request, DateTime.Now, result))
        (fun ex -> MonthRead (request, DateTime.Now, Error (Client.Retry.failureText ex)))

/// Gilt der Stand im Vordergrund als alt? Nach `dataFreshness`, nach einem Fehler und in einem neuen Monat. Vor dem Start
/// nicht, und nicht, solange derselbe Monat schon liest.
let private stale (now: DateTime) (month: string) (model: Model) : bool =
    model.Month <> ""
    && (model.Month <> month
        || (not model.Reading && model.ReadAt |> Option.forall (fun at -> now - at > dataFreshness)))

/// Der Monat von `today`, wenn er nicht mehr `known` ist. Für den Takt bei offener App.
let newMonth (known: string) (today: DateTime) : string option =
    let month = Client.BerlinDate.monthKey today
    if month = known then None else Some month

let update (ports: Ports) (msg: Msg) (model: Model) : Model * Cmd<Msg> =
    match msg with
    // Ohne Kopf gilt der Stand als alt, und ein laufendes Lesen ist überholt: wird das Fenster breiter, liest `Refresh`.
    | Needed today when not (ports.HeadShown ()) ->
        { model with
            Month = Client.BerlinDate.monthKey today
            ReadAt = None
            Request = model.Request + 1
            Reading = false },
        Cmd.none
    | Needed today -> read ports (Client.BerlinDate.monthKey today) model
    | Refresh (now, today) ->
        let month = Client.BerlinDate.monthKey today
        if stale now month model && ports.HeadShown () then read ports month model else model, Cmd.none
    | MonthSeen seen ->
        if not model.Reading && seen.Month = model.Month && model.Status <> Some (budgetStatus seen) && ports.HeadShown () then
            read ports model.Month model
        else
            model, Cmd.none
    | MonthRead (request, _, _) when request <> model.Request -> model, Cmd.none
    | MonthRead (_, now, Ok month) ->
        let status = budgetStatus month
        { model with Status = Some status; ReadAt = Some now; Reading = false }, [ fun _ -> ports.Show (faceOf status) ]
    // Ohne Meldung: das letzte Gesicht bleibt, der nächste Anlass liest wieder.
    | MonthRead (_, _, Error _) -> { model with ReadAt = None; Reading = false }, Cmd.none

/// Die Lambda greift erst beim Aufruf auf den Proxy zu, unter .NET wirft er.
let livePorts : Ports =
    { HeadShown = Viewport.isInspectorPanelViewport
      LoadMonth = fun month -> async { return! Client.Retry.reading Api.budget.getBudgetMonth month }
      Show = BuddyFlight.showFace }
