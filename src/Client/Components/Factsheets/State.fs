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
    /// Die Id eines neuen Steckbriefs, vergeben beim Öffnen des Formulars (factsheets-grmc9, Doktrin Punkt 17).
    NewId: unit -> Guid
    /// Nach einer Ablehnung: Fokus in das Feld (Selektor) und dessen Meldung (Id) ins Bild (factsheets-n5b2z).
    RevealField: string -> string -> unit
}

let livePorts: FactsheetPorts = {
    LoadOverview = fun () -> Client.Retry.reading (fun () -> Api.factsheets.getFactsheetOverview ()) ()
    LoadPersons = fun () -> Client.Retry.reading (fun () -> Api.factsheets.getPersons ()) ()
    Save = fun save -> async { return! Api.factsheets.saveFactsheet save }
    Delete = fun id -> async { return! Api.factsheets.deleteFactsheet id }
    MarkNotNeeded = fun id -> async { return! Api.factsheets.markNoFactsheetNeeded id }
    UnmarkNotNeeded = fun id -> async { return! Api.factsheets.unmarkNoFactsheetNeeded id }
    NewId = Guid.NewGuid
    RevealField = Client.DesignSystem.Viewport.focusAndReveal
}

/// Die Sätze, wenn eine Antwort des Servers fehlt: je Aufruf ein eigener, weil der Ausgang offen ist. Nach Löschen,
/// „Keiner nötig“ und „Zurückholen“ liest die Seite danach neu und zeigt so, was angekommen ist.
let saveNoAnswerText = "Keine Antwort vom Server. Die Eingaben sind noch da. Noch einmal speichern."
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
        OverviewLoaded (version, Error (Client.Retry.failureText ex)))

/// Liest das Lesemodell mit einer neuen Nummer; jede ältere Antwort ist damit überholt.
let private reread (ports: FactsheetPorts) (model: Model) : Model * Cmd<Msg> =
    let version = model.OverviewReadVersion + 1
    { model with OverviewReadVersion = version }, loadOverviewCmd ports version

let private loadPersonsCmd (ports: FactsheetPorts) : Cmd<Msg> =
    let pending = ports.LoadPersons ()
    Cmd.OfAsync.either (fun () -> pending) () PersonsLoaded (fun ex -> PersonsLoaded (Error (Client.Retry.failureText ex)))

let private withForm (model: Model) (f: FactsheetForm -> FactsheetForm) : Model =
    match model.Panel with
    | Form form -> { model with Panel = Form (f form) }
    | _ -> model

/// Ändert ein Feld nur, solange weder Speichern noch Löschen läuft (factsheets-grmc9).
let private withEditableForm (model: Model) (f: FactsheetForm -> FactsheetForm) : Model =
    match model.Panel with
    | Form form when not (formBusy form) -> { model with Panel = Form (f form) }
    | _ -> model

/// Das Panel nach dem Schließen des Formulars: der bearbeitete Steckbrief gewählt, sonst nichts.
let private closedPanel (form: FactsheetForm) : Panel =
    match existingId form with
    | Some id -> Reading id
    | None -> Idle

/// Öffnet das Ziel eines Sprungs aus dem Budget (factsheets-zpdet): einen Steckbrief, „Neuer Steckbrief“ mit
/// vorbelegter Kategorie, oder die Übersicht mit hervorgehobenem Sammeltopf.
let private openEntry (ports: FactsheetPorts) (target: EntryTarget) (model: Model) : Model =
    match target with
    | OpenFactsheet id -> { model with Panel = Reading id; HighlightPot = None }
    | NewFactsheetFor categoryId -> { model with Panel = Form (newForm (ports.NewId ()) (Some categoryId)); HighlightPot = None }
    | ShowPot categoryId -> { model with Panel = Idle; HighlightPot = Some categoryId }
    | BackToPage -> model

/// Eine offene Rückfrage zum Löschen weicht der Rückfrage „Eingaben verwerfen?“.
let private withoutDeleteQuestion (form: FactsheetForm) : FactsheetForm =
    if form.Status = ConfirmingDelete then { form with Status = Editing } else form

/// Führt einen Weg aus dem Formular aus (nach „Verwerfen“ oder ohne Änderung direkt).
let private leave (ports: FactsheetPorts) (way: FormLeave) (model: Model) : Model =
    let model = { model with Leaving = None; CategoryPickerOpen = false }
    match way with
    | ToCard id -> { model with Panel = Reading id; ActionError = None }
    | ToNewForm categoryId ->
        { model with Panel = Form (newForm (ports.NewId ()) categoryId); InboxSheetOpen = false; ActionError = None }
    | ToEntry target -> openEntry ports target model
    | ToClosed ->
        match model.Panel with
        | Form form -> { model with Panel = closedPanel form }
        | _ -> { model with Panel = Idle }

/// Ein Weg aus dem Formular: läuft Speichern oder Löschen, tut er nichts; ist das Formular geändert, steht erst die
/// Rückfrage „Eingaben verwerfen?“ (eine offene Rückfrage zum Löschen weicht ihr); sonst geht er sofort.
let private tryLeave (ports: FactsheetPorts) (way: FormLeave) (model: Model) : Model =
    match model.Panel with
    | Form form when formBusy form -> model
    | Form form when formChanged form ->
        { model with
            Leaving = Some way
            Panel = Form (withoutDeleteQuestion form)
            CategoryPickerOpen = false
            InboxSheetOpen = false }
    | _ -> leave ports way model

/// Nach einem gelungenen Speichern oder Löschen: zeigt `panel`, öffnet ein wartendes Sprungziel (`AfterWrite`) und
/// liest neu.
let private afterWrite (ports: FactsheetPorts) (panel: Panel) (model: Model) : Model * Cmd<Msg> =
    let written = { model with Panel = panel; CategoryPickerOpen = false; AfterWrite = None }
    let opened =
        match model.AfterWrite with
        | Some target -> openEntry ports target written
        | None -> written
    reread ports opened

/// Ist das Formular dieses Panels das mit der Id `formId` und wartet es auf die Antwort `status`?
let private isWaiting (status: FormStatus) (formId: Guid) (model: Model) : FactsheetForm option =
    match model.Panel with
    | Form form when form.Status = status && saveTargetId form.Target = formId -> Some form
    | _ -> None

/// Nach einer Ablehnung: das erste Feld mit Meldung in der Folge des Formulars bekommt den Fokus, seine Meldung kommt
/// ins Bild (Styleguide §5, `Viewport.focusAndReveal`). Nur Meldungen ohne Feld steuern nichts an, sie stehen beim
/// Speichern-Knopf (factsheets-n5b2z).
let private revealFirstError (ports: FactsheetPorts) (form: FactsheetForm) : Cmd<Msg> =
    match firstErrorField form with
    | Some field ->
        let selector, revealId = errorTarget form field
        Cmd.ofEffect (fun _ -> ports.RevealField selector revealId)
    | None -> Cmd.none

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
        // Ein Sprung trifft ein geändertes Formular: erst die Rückfrage, „Verwerfen“ öffnet das Ziel. Läuft Speichern
        // oder Löschen, wartet das Ziel auf die Antwort (factsheets-grmc9).
        let fresh =
            { initAt today with
                Overview = Loading
                Persons = Loading
                OverviewReadVersion = model.OverviewReadVersion }
        let fresh =
            match model.EntryTarget, model.Panel with
            | target, Form form when formBusy form ->
                { fresh with Panel = Form form; AfterWrite = Option.orElse model.AfterWrite target }
            | Some target, Form form when formChanged form ->
                { fresh with
                    Panel = Form (withoutDeleteQuestion form)
                    Leaving = Some (ToEntry target) }
            | Some target, _ -> openEntry ports target fresh
            // Ohne Sprung bleibt das Formular mit seinen Eingaben stehen. Eine offene Rückfrage „Eingaben verwerfen?“ geht
            // dabei zu (`fresh` hat kein `Leaving`): ihr Weg galt der Seite vor dem Verlassen.
            | None, (Form _ as form) -> { fresh with Panel = form }
            | None, _ -> fresh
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
        | Success _ -> { model with RereadError = Some $"Der neue Stand ließ sich nicht laden. {Client.DesignSystem.ErrorDisplay.sentenceStart message}" }, Cmd.none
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
        | _ -> tryLeave ports (ToCard id) model, Cmd.none
    | CloseDetail ->
        match model.Panel with
        // Esc bei offener Kategorie-Auswahl schließt nur die Auswahl.
        | Form _ when model.CategoryPickerOpen -> { model with CategoryPickerOpen = false }, Cmd.none
        // Esc in der Rückfrage „Eingaben verwerfen?“ lässt das Formular stehen.
        | Form _ when model.Leaving.IsSome -> { model with Leaving = None }, Cmd.none
        // Esc während der Rückfrage zum Löschen bricht nur die Rückfrage ab.
        | Form form when form.Status = ConfirmingDelete -> withForm model (fun f -> { f with Status = Editing }), Cmd.none
        | Form _ -> tryLeave ports ToClosed model, Cmd.none
        | _ -> { model with Panel = Idle }, Cmd.none
    | StartNew categoryId -> tryLeave ports (ToNewForm categoryId) model, Cmd.none
    | StartEdit ->
        match selectedView model with
        | Some view -> { model with Panel = Form (formOf view.Factsheet); CategoryPickerOpen = false }, Cmd.none
        | None -> model, Cmd.none
    | CancelForm -> tryLeave ports ToClosed model, Cmd.none
    | DiscardChanges ->
        match model.Leaving with
        | Some way -> leave ports way model, Cmd.none
        | None -> model, Cmd.none
    | KeepChanges -> { model with Leaving = None }, Cmd.none
    | FormChanged change -> withEditableForm model (applyChange change), Cmd.none
    | OpenCategoryPicker ->
        match model.Panel with
        | Form { Status = Editing } -> { model with CategoryPickerOpen = true }, Cmd.none
        | _ -> model, Cmd.none
    | CloseCategoryPicker -> { model with CategoryPickerOpen = false }, Cmd.none
    | CategoryPicked categoryId ->
        { withEditableForm model (applyChange (SetCategory (Some categoryId))) with CategoryPickerOpen = false }, Cmd.none
    | Save ->
        match model.Panel with
        | Form ({ Status = Editing } as form) ->
            match formToSave form with
            | Ok save ->
                let formId = saveTargetId form.Target
                let pending = ports.Save save
                // Speichern beantwortet auch eine offene Rückfrage „Eingaben verwerfen?“: die Eingaben gehen hinaus.
                { model with Panel = Form { form with Status = Saving; Errors = Map.empty; GeneralErrors = [] }; Leaving = None },
                Cmd.OfAsync.either (fun () -> pending) () (fun r -> Saved (formId, Result.mapError Rejected r)) (fun _ ->
                    Saved (formId, Error NoAnswer))
            | Error messages ->
                let checkedForm = withErrors messages form
                { model with Panel = Form checkedForm; Leaving = None }, revealFirstError ports checkedForm
        | _ -> model, Cmd.none
    // Jede Antwort gehört zu ihrem Formular (factsheets-grmc9). Neu gelesen wird, wenn etwas geschrieben ist oder der
    // Ausgang offen ist, auch wenn das Panel inzwischen etwas anderes zeigt.
    | Saved (formId, Ok id) ->
        match isWaiting Saving formId model with
        | Some _ -> afterWrite ports (Reading id) model
        | None -> reread ports model
    | Saved (formId, Error failure) ->
        let messages =
            match failure with
            | Rejected messages -> messages
            | NoAnswer -> [ saveNoAnswerText ]
        let model, reveal =
            match isWaiting Saving formId model with
            | Some form ->
                let checkedForm = withErrors messages { form with Status = Editing }
                { model with Panel = Form checkedForm; AfterWrite = None }, revealFirstError ports checkedForm
            | None -> model, Cmd.none
        // Ohne Antwort ist offen, ob gespeichert ist: neu lesen. Eine Ablehnung hat nichts geschrieben.
        match failure with
        | NoAnswer ->
            let model, readCmd = reread ports model
            model, Cmd.batch [ reveal; readCmd ]
        | Rejected _ -> model, reveal
    | AskDelete ->
        match model.Panel with
        // Höchstens eine Rückfrage zugleich: „Löschen“ ersetzt eine offene „Eingaben verwerfen?“.
        | Form ({ Status = Editing; Target = ExistingFactsheet _ } as form) ->
            { model with Panel = Form { form with Status = ConfirmingDelete }; Leaving = None }, Cmd.none
        | _ -> model, Cmd.none
    | CancelDelete -> withForm model (fun f -> if f.Status = ConfirmingDelete then { f with Status = Editing } else f), Cmd.none
    | ConfirmDelete ->
        match model.Panel with
        | Form ({ Status = ConfirmingDelete; Target = ExistingFactsheet id } as form) ->
            let pending = ports.Delete id
            { model with Panel = Form { form with Status = Deleting } },
            Cmd.OfAsync.either (fun () -> pending) () (fun r -> Deleted (id, r)) (fun _ ->
                Deleted (id, Error deleteNoAnswerText))
        | _ -> model, Cmd.none
    | Deleted (formId, Ok ()) ->
        match isWaiting Deleting formId model with
        | Some _ -> afterWrite ports Idle model
        | None -> reread ports model
    | Deleted (formId, Error message) ->
        // Auch nach einer Ablehnung neu lesen: ohne Antwort ist offen, ob der Steckbrief noch da ist.
        let model =
            match isWaiting Deleting formId model with
            | Some form -> { model with Panel = Form { form with Status = Editing; GeneralErrors = [ message ] }; AfterWrite = None }
            | None -> model
        reread ports model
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
