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

/// Die Sätze, wenn eine Antwort des Servers fehlt: je Aufruf ein eigener, weil der Ausgang offen ist. Nach Löschen,
/// „Keiner nötig“ und „Zurückholen“ liest die Seite danach neu und zeigt so, was angekommen ist.
let saveNoAnswerText = "Keine Antwort vom Server. Die Eingaben sind noch da, bitte noch einmal speichern."
let deleteNoAnswerText = "Keine Antwort vom Server. Ob der Steckbrief gelöscht ist, zeigt der neu geladene Stand."
let markNoAnswerText = "Keine Antwort vom Server. Ob „Keiner nötig“ angekommen ist, zeigt der neu geladene Stand."
let unmarkNoAnswerText = "Keine Antwort vom Server. Ob „Zurückholen“ angekommen ist, zeigt der neu geladene Stand."

/// Ist der Satz einer, bei dem der Ausgang offen ist (Gelb statt Rot, `ErrorDisplay.inlineAttention`)?
let isNoAnswer (message: string) : bool =
    message = saveNoAnswerText || message = deleteNoAnswerText || message = markNoAnswerText || message = unmarkNoAnswerText

/// Wie lange der Sammeltopf nach dem Sprung hervorgehoben bleibt, in ms: etwas länger als `Feedback.flash` (0,7 s).
[<Literal>]
let potHighlightMs = 1200

let private loadOverviewCmd (ports: FactsheetPorts) (version: int) : Cmd<Msg> =
    let pending = ports.LoadOverview ()
    Cmd.OfAsync.either (fun () -> pending) () (fun r -> OverviewLoaded (version, r)) (fun ex ->
        OverviewLoaded (version, Error ex.Message))

/// Liest das Lesemodell mit einer neuen Nummer; jede ältere Antwort ist damit überholt.
let private reread (ports: FactsheetPorts) (model: Model) : Model * Cmd<Msg> =
    let version = model.OverviewReadVersion + 1
    { model with OverviewReadVersion = version }, loadOverviewCmd ports version

let private loadPersonsCmd (ports: FactsheetPorts) : Cmd<Msg> =
    let pending = ports.LoadPersons ()
    Cmd.OfAsync.either (fun () -> pending) () PersonsLoaded (fun ex -> PersonsLoaded (Error ex.Message))

let private withForm (model: Model) (f: FactsheetForm -> FactsheetForm) : Model =
    match model.Panel with
    | Form form -> { model with Panel = Form (f form) }
    | _ -> model

let updateWith (ports: FactsheetPorts) (msg: Msg) (model: Model) : Model * Cmd<Msg> =
    match msg with
    | Entered today when model.EntryTarget = Some BackToPage ->
        // Zurück an den Ausgangspunkt (factsheets-zpdet): gewählter Steckbrief, Sortierung, Filter und Klappen bleiben,
        // ein geladener Stand bleibt stehen und wird still neu gelesen.
        let back =
            { model with
                Today = today
                EntryTarget = None
                HighlightPot = None
                RereadError = None
                Overview =
                    match model.Overview with
                    | Success _ as loaded -> loaded
                    | _ -> Loading }
        reread ports back
    | Entered today ->
        // Ein offenes Formular bleibt beim Wiederbetreten mit seinen Eingaben stehen; alles andere beginnt von vorn. Ein
        // Sprung aus dem Budget (factsheets-zpdet) wählt einen Steckbrief, öffnet „Neuer Steckbrief“ oder zielt auf einen
        // Sammeltopf.
        let panel =
            match model.EntryTarget, model.Panel with
            | Some (OpenFactsheet id), _ -> Reading id
            | Some (NewFactsheetFor categoryId), _ -> Form (newForm (Some categoryId))
            | Some (ShowPot _), _ -> Idle
            | _, (Form _ as form) -> form
            | _ -> Idle
        let fresh =
            { initAt today with
                Overview = Loading
                Persons = Loading
                Panel = panel
                OverviewReadVersion = model.OverviewReadVersion
                HighlightPot =
                    match model.EntryTarget with
                    | Some (ShowPot categoryId) -> Some categoryId
                    | _ -> None }
        let model, readCmd = reread ports fresh
        { model with FirstReadVersion = Some model.OverviewReadVersion }, Cmd.batch [ readCmd; loadPersonsCmd ports ]
    | EnterWith target -> { model with EntryTarget = Some target }, Cmd.none
    | PotRevealed ->
        // Die Hervorhebung (`Feedback.flash`, rund 0,7 s) darf auslaufen, dann nimmt die Seite die Klasse ab.
        match model.HighlightPot with
        | Some categoryId ->
            model, Cmd.OfAsync.perform (fun () -> Async.Sleep potHighlightMs) () (fun () -> PotHighlightEnded categoryId)
        | None -> model, Cmd.none
    | PotHighlightEnded categoryId when model.HighlightPot = Some categoryId -> { model with HighlightPot = None }, Cmd.none
    | PotHighlightEnded _ -> model, Cmd.none
    // Die Sprünge ins Budget und ins Kassenbuch führt die Wurzel aus (`State.fs`), die Seite bleibt, wie sie ist.
    | ShowCategoryInBudget _
    | ShowCategoryEntries _ -> model, Cmd.none
    | Reload ->
        // Nach einem Ladefehler von vorn mit Skelett; nach einem gescheiterten Nachlesen bleibt der Stand stehen.
        let model =
            match model.Overview with
            | Success _ -> { model with RereadError = None }
            | _ -> { model with Overview = Loading }
        reread ports model
    | OverviewLoaded (version, _) when version <> model.OverviewReadVersion -> model, Cmd.none
    | OverviewLoaded (version, Ok overview) ->
        // Ein gewählter Steckbrief, den es nicht mehr gibt (gelöscht), wählt ab.
        let panel =
            match model.Panel with
            | Reading id when not (overview.Factsheets |> List.exists (fun v -> v.Factsheet.Id = id)) -> Idle
            | other -> other
        // Nur die Antwort auf das Lesen beim Betreten klappt die erste Gruppe des Korbs auf (Skizze:
        // `open: 'Versicherungen'`); Wiederholen und stilles Nachlesen ändern das Klappen nicht.
        let openGroups =
            match overview.CategoriesWithoutFactsheet with
            | first :: _ when model.FirstReadVersion = Some version -> Set.singleton first.GroupName
            | _ -> model.OpenInboxGroups
        { model with
            Overview = Success overview
            Panel = panel
            OpenInboxGroups = openGroups
            FirstReadVersion = None
            RereadError = None },
        Cmd.none
    | OverviewLoaded (_, Error message) ->
        // Steht schon ein Stand da (stilles Nachlesen nach einem Schreiben), bleibt er; der Fehler steht unter dem Kopf.
        let model = { model with FirstReadVersion = None }
        match model.Overview with
        | Success _ -> { model with RereadError = Some $"Der neue Stand ließ sich nicht laden. {message}" }, Cmd.none
        | _ -> { model with Overview = Failure message }, Cmd.none
    | PersonsLoaded (Ok persons) -> { model with Persons = Success persons }, Cmd.none
    | PersonsLoaded (Error message) -> { model with Persons = Failure message }, Cmd.none
    | ReloadPersons ->
        match model.Persons with
        | Loading -> model, Cmd.none
        | _ -> { model with Persons = Loading }, loadPersonsCmd ports
    | SortChanged sort -> { model with Sort = sort }, Cmd.none
    | FilterChanged filter -> { model with Filter = filter }, Cmd.none
    | CardClicked id ->
        match model.Panel with
        | Reading current when current = id -> { model with Panel = Idle }, Cmd.none
        | _ -> { model with Panel = Reading id; ActionError = None }, Cmd.none
    | CloseDetail ->
        match model.Panel with
        // Esc bei offener Kategorie-Auswahl schließt nur die Auswahl.
        | Form _ when model.CategoryPickerOpen -> { model with CategoryPickerOpen = false }, Cmd.none
        // Esc während der Rückfrage zum Löschen bricht nur die Rückfrage ab.
        | Form form when form.Status = ConfirmingDelete -> withForm model (fun f -> { f with Status = Editing }), Cmd.none
        | Form { Status = (Saving | Deleting) } -> model, Cmd.none
        | Form { Id = Some id } -> { model with Panel = Reading id }, Cmd.none
        | _ -> { model with Panel = Idle }, Cmd.none
    | StartNew categoryId ->
        { model with
            Panel = Form (newForm categoryId)
            InboxSheetOpen = false
            ActionError = None
            CategoryPickerOpen = false },
        Cmd.none
    | StartEdit ->
        match selectedView model with
        | Some view -> { model with Panel = Form (formOf view.Factsheet); CategoryPickerOpen = false }, Cmd.none
        | None -> model, Cmd.none
    | CancelForm ->
        match model.Panel with
        | Form { Status = (Saving | Deleting) } -> model, Cmd.none
        | Form { Id = Some id } -> { model with Panel = Reading id; CategoryPickerOpen = false }, Cmd.none
        | _ -> { model with Panel = Idle; CategoryPickerOpen = false }, Cmd.none
    | FormChanged change -> withForm model (applyChange change), Cmd.none
    | OpenCategoryPicker ->
        match model.Panel with
        | Form { Status = Editing } -> { model with CategoryPickerOpen = true }, Cmd.none
        | _ -> model, Cmd.none
    | CloseCategoryPicker -> { model with CategoryPickerOpen = false }, Cmd.none
    | CategoryPicked categoryId ->
        { withForm model (applyChange (SetCategory (Some categoryId))) with CategoryPickerOpen = false }, Cmd.none
    | Save ->
        match model.Panel with
        | Form ({ Status = Editing } as form) ->
            match formToSave form with
            | Ok save ->
                let pending = ports.Save save
                { model with Panel = Form { form with Status = Saving; Errors = Map.empty; GeneralErrors = [] } },
                Cmd.OfAsync.either (fun () -> pending) () Saved (fun _ -> Saved (Error [ saveNoAnswerText ]))
            | Error messages -> { model with Panel = Form (withErrors messages form) }, Cmd.none
        | _ -> model, Cmd.none
    | Saved (Ok id) ->
        match model.Panel with
        | Form { Status = Saving } -> reread ports { model with Panel = Reading id; CategoryPickerOpen = false }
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
            Cmd.OfAsync.either (fun () -> pending) () Deleted (fun _ -> Deleted (Error deleteNoAnswerText))
        | _ -> model, Cmd.none
    | Deleted (Ok ()) ->
        match model.Panel with
        | Form { Status = Deleting } -> reread ports { model with Panel = Idle; CategoryPickerOpen = false }
        | _ -> model, Cmd.none
    | Deleted (Error message) ->
        // Auch nach einer Ablehnung neu lesen: ohne Antwort ist offen, ob der Steckbrief noch da ist.
        reread ports (withForm model (fun form -> { form with Status = Editing; GeneralErrors = [ message ] }))
    | MarkNotNeeded categoryId when not (model.Pending.Contains categoryId) ->
        let pending = ports.MarkNotNeeded categoryId
        { model with Pending = model.Pending.Add categoryId; ActionError = None },
        Cmd.OfAsync.either (fun () -> pending) () (fun r -> Marked (categoryId, r)) (fun _ ->
            Marked (categoryId, Error [ markNoAnswerText ]))
    | Unmark categoryId when not (model.Pending.Contains categoryId) ->
        let pending = ports.UnmarkNotNeeded categoryId
        { model with Pending = model.Pending.Add categoryId; ActionError = None },
        Cmd.OfAsync.either (fun () -> pending) () (fun r -> Unmarked (categoryId, r)) (fun _ ->
            Unmarked (categoryId, Error unmarkNoAnswerText))
    | MarkNotNeeded _
    | Unmark _ -> model, Cmd.none
    | Marked (categoryId, result) ->
        let model = { model with Pending = model.Pending.Remove categoryId }
        match result with
        | Ok () -> reread ports model
        | Error messages -> reread ports { model with ActionError = Some (String.Join(" ", messages)) }
    | Unmarked (categoryId, result) ->
        let model = { model with Pending = model.Pending.Remove categoryId }
        match result with
        | Ok () -> reread ports model
        | Error message -> reread ports { model with ActionError = Some message }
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
