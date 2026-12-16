/// Update der Seite Steckbriefe (factsheets-rxszj). Die Aufrufe gehen über Ports (Doktrin Punkt 1), angeschlossen
/// genau an einer Stelle: `update` = `updateWith livePorts`, aufgerufen aus dem Root-`update`.
module Components.Factsheets.State

open System
open Elmish
open Shared.Factsheets
open Types
open Components.Factsheets.Types

/// Die Aufrufe als Funktionswerte. Ein Port wird beim Bauen des Cmd aufgerufen, das Async startet erst mit dem Cmd.
type FactsheetPorts = {
    LoadOverview: unit -> Async<Result<FactsheetOverview, string>>
    LoadPersons: unit -> Async<Result<Person list, string>>
    Save: FactsheetSave -> Async<Result<Guid, string list>>
    Delete: Guid -> Async<Result<unit, string>>
    MarkNotNeeded: Guid -> Async<Result<unit, string list>>
    UnmarkNotNeeded: Guid -> Async<Result<unit, string>>
}

let livePorts: FactsheetPorts = {
    LoadOverview = fun () -> Client.Retry.reading (fun () -> Api.factsheets.getFactsheetOverview ()) ()
    LoadPersons = fun () -> Client.Retry.reading (fun () -> Api.factsheets.getPersons ()) ()
    Save = fun save -> async { return! Api.factsheets.saveFactsheet save }
    Delete = fun id -> async { return! Api.factsheets.deleteFactsheet id }
    MarkNotNeeded = fun id -> async { return! Api.factsheets.markNoFactsheetNeeded id }
    UnmarkNotNeeded = fun id -> async { return! Api.factsheets.unmarkNoFactsheetNeeded id }
}

/// Der Satz, wenn eine Antwort des Servers fehlt. Die Eingaben bleiben stehen.
let noAnswerText = "Keine Antwort vom Server. Die Eingaben sind noch da, bitte noch einmal speichern."

let private loadOverviewCmd (ports: FactsheetPorts) : Cmd<Msg> =
    let pending = ports.LoadOverview ()
    Cmd.OfAsync.either (fun () -> pending) () OverviewLoaded (fun ex -> OverviewLoaded (Error ex.Message))

let private loadPersonsCmd (ports: FactsheetPorts) : Cmd<Msg> =
    let pending = ports.LoadPersons ()
    Cmd.OfAsync.either (fun () -> pending) () PersonsLoaded (fun ex -> PersonsLoaded (Error ex.Message))

let private withForm (model: Model) (f: FactsheetForm -> FactsheetForm) : Model =
    match model.Panel with
    | Form form -> { model with Panel = Form (f form) }
    | _ -> model

let updateWith (ports: FactsheetPorts) (msg: Msg) (model: Model) : Model * Cmd<Msg> =
    match msg with
    | Entered today ->
        { initAt today with Overview = Loading; Persons = Loading },
        Cmd.batch [ loadOverviewCmd ports; loadPersonsCmd ports ]
    | Reload -> { model with Overview = Loading }, loadOverviewCmd ports
    | OverviewLoaded (Ok overview) ->
        // Ein gewählter Steckbrief, den es nicht mehr gibt (gelöscht), wählt ab.
        let panel =
            match model.Panel with
            | Reading id when not (overview.Factsheets |> List.exists (fun v -> v.Factsheet.Id = id)) -> Idle
            | other -> other
        // Beim ersten Lesen nach dem Betreten steht die erste Gruppe des Korbs offen (Skizze: `open: 'Versicherungen'`).
        let openGroups =
            match model.Overview, overview.CategoriesWithoutFactsheet with
            | Loading, first :: _ when model.OpenInboxGroups.IsEmpty -> Set.singleton first.GroupName
            | _ -> model.OpenInboxGroups
        { model with Overview = Success overview; Panel = panel; OpenInboxGroups = openGroups }, Cmd.none
    | OverviewLoaded (Error message) ->
        // Steht schon ein Stand da (stilles Nachlesen nach einem Schreiben), bleibt er; der Fehler steht als Satz.
        match model.Overview with
        | Success _ -> { model with ActionError = Some message }, Cmd.none
        | _ -> { model with Overview = Failure message }, Cmd.none
    | PersonsLoaded (Ok persons) -> { model with Persons = Success persons }, Cmd.none
    | PersonsLoaded (Error message) -> { model with Persons = Failure message }, Cmd.none
    | SortChanged sort -> { model with Sort = sort }, Cmd.none
    | FilterChanged filter -> { model with Filter = filter }, Cmd.none
    | CardClicked id ->
        match model.Panel with
        | Reading current when current = id -> { model with Panel = Idle }, Cmd.none
        | _ -> { model with Panel = Reading id; ActionError = None }, Cmd.none
    | CloseDetail ->
        match model.Panel with
        // Esc während der Rückfrage zum Löschen bricht nur die Rückfrage ab.
        | Form form when form.Status = ConfirmingDelete -> withForm model (fun f -> { f with Status = Editing }), Cmd.none
        | Form { Status = (Saving | Deleting) } -> model, Cmd.none
        | Form { Id = Some id } -> { model with Panel = Reading id }, Cmd.none
        | _ -> { model with Panel = Idle }, Cmd.none
    | StartNew categoryId ->
        { model with Panel = Form (newForm categoryId); InboxSheetOpen = false; ActionError = None }, Cmd.none
    | StartEdit ->
        match selectedView model with
        | Some view -> { model with Panel = Form (formOf view.Factsheet) }, Cmd.none
        | None -> model, Cmd.none
    | CancelForm ->
        match model.Panel with
        | Form { Status = (Saving | Deleting) } -> model, Cmd.none
        | Form { Id = Some id } -> { model with Panel = Reading id }, Cmd.none
        | _ -> { model with Panel = Idle }, Cmd.none
    | FormChanged change -> withForm model (applyChange change), Cmd.none
    | Save ->
        match model.Panel with
        | Form ({ Status = Editing } as form) ->
            match formToSave form with
            | Ok save ->
                let pending = ports.Save save
                { model with Panel = Form { form with Status = Saving; Errors = Map.empty; GeneralErrors = [] } },
                Cmd.OfAsync.either (fun () -> pending) () Saved (fun _ -> Saved (Error [ noAnswerText ]))
            | Error messages -> { model with Panel = Form (withErrors messages form) }, Cmd.none
        | _ -> model, Cmd.none
    | Saved (Ok id) ->
        match model.Panel with
        | Form { Status = Saving } -> { model with Panel = Reading id }, loadOverviewCmd ports
        | _ -> model, Cmd.none
    | Saved (Error messages) ->
        withForm model (fun form -> withErrors messages { form with Status = Editing }), Cmd.none
    | AskDelete -> withForm model (fun f -> if f.Status = Editing && f.Id.IsSome then { f with Status = ConfirmingDelete } else f), Cmd.none
    | CancelDelete -> withForm model (fun f -> if f.Status = ConfirmingDelete then { f with Status = Editing } else f), Cmd.none
    | ConfirmDelete ->
        match model.Panel with
        | Form ({ Status = ConfirmingDelete; Id = Some id } as form) ->
            let pending = ports.Delete id
            { model with Panel = Form { form with Status = Deleting } },
            Cmd.OfAsync.either (fun () -> pending) () Deleted (fun _ -> Deleted (Error noAnswerText))
        | _ -> model, Cmd.none
    | Deleted (Ok ()) ->
        match model.Panel with
        | Form { Status = Deleting } -> { model with Panel = Idle; ActionError = None }, loadOverviewCmd ports
        | _ -> model, Cmd.none
    | Deleted (Error message) ->
        withForm model (fun form -> { form with Status = Editing; GeneralErrors = [ message ] }), Cmd.none
    | MarkNotNeeded categoryId when not (model.Pending.Contains categoryId) ->
        let pending = ports.MarkNotNeeded categoryId
        { model with Pending = model.Pending.Add categoryId; ActionError = None },
        Cmd.OfAsync.either (fun () -> pending) () (fun r -> Marked (categoryId, r)) (fun _ ->
            Marked (categoryId, Error [ noAnswerText ]))
    | Unmark categoryId when not (model.Pending.Contains categoryId) ->
        let pending = ports.UnmarkNotNeeded categoryId
        { model with Pending = model.Pending.Add categoryId; ActionError = None },
        Cmd.OfAsync.either (fun () -> pending) () (fun r -> Unmarked (categoryId, r)) (fun _ ->
            Unmarked (categoryId, Error noAnswerText))
    | MarkNotNeeded _
    | Unmark _ -> model, Cmd.none
    | Marked (categoryId, result) ->
        let model = { model with Pending = model.Pending.Remove categoryId }
        match result with
        | Ok () -> model, loadOverviewCmd ports
        | Error messages -> { model with ActionError = Some (String.Join(" ", messages)) }, loadOverviewCmd ports
    | Unmarked (categoryId, result) ->
        let model = { model with Pending = model.Pending.Remove categoryId }
        match result with
        | Ok () -> model, loadOverviewCmd ports
        | Error message -> { model with ActionError = Some message }, loadOverviewCmd ports
    | ToggleEnded -> { model with EndedOpen = not model.EndedOpen }, Cmd.none
    | ToggleInboxGroup group ->
        let groups =
            if model.OpenInboxGroups.Contains group then model.OpenInboxGroups.Remove group
            else model.OpenInboxGroups.Add group
        { model with OpenInboxGroups = groups }, Cmd.none
    | ToggleNotNeeded -> { model with NotNeededOpen = not model.NotNeededOpen }, Cmd.none
    | OpenInboxSheet -> { model with InboxSheetOpen = true }, Cmd.none
    | CloseInboxSheet -> { model with InboxSheetOpen = false }, Cmd.none

let update (msg: Msg) (model: Model) : Model * Cmd<Msg> = updateWith livePorts msg model
