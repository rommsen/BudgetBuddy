/// BB führt das Zugewiesen je (Monat, Kategorie) (ADR 0084, Nachtrag zur Verfeinerung von qm5x9 und dgrp7,
/// budgeting-dgrp7): die Faltung des Monats-Streams zu Soll und Weggeschoben (budgeting-pb4wf). Gespeicherte
/// Übernahmen, Beobachtungen und Rückschreibungen aus der Zeit mit YNAB faltet sie weiter (ADR 0119 Punkt 2), offen ist
/// danach nichts (budgeting-tehy1). Rein, ohne I/O; die Ereignisse kommen als Parameter.
module Server.Budgeting.Assignments

open System
open Shared.Domain
open Shared.Budgeting
open Server.Budgeting.Domain
open Budgeting.Events

/// Die Faltung eines Monats: je Kategorie Soll, bestätigter Stand, offene Rückschreibung und Weggeschoben. Ohne Übernahme im
/// Stream ist alles Historie und `Categories` leer.
type MonthFold = {
    Categories: Map<Guid, AssignmentState>
}

/// Der Stand einer Kategorie; ohne Eintrag Soll, bestätigter Stand und Weggeschoben 0 (`unassigned`).
let stateOf (fold: MonthFold) (categoryId: Guid) : AssignmentState =
    fold.Categories |> Map.tryFind categoryId |> Option.defaultValue unassigned

/// Die Zeilen eines Entscheidungsereignisses (Zuweisen, Verschieben je Seite, Anwenden je Zeile), leer für
/// jedes andere.
let decisionLines (event: BudgetEvent) : BudgetLine list =
    match event with
    | BudgetEvent.AssignmentChangedInBb p -> p.Lines
    | BudgetEvent.MoneyMoved p -> [ p.From; p.To ]
    | BudgetEvent.TargetsApplied p -> p.Lines
    | _ -> []

let private isTakeover (event: BudgetEvent) =
    match event with
    | BudgetEvent.BudgetTakenOverFromYnab _ -> true
    | _ -> false

let private update (categoryId: Guid) (change: AssignmentState -> AssignmentState) (categories: Map<Guid, AssignmentState>) =
    let state = categories |> Map.tryFind categoryId |> Option.defaultValue unassigned
    Map.add categoryId (change state) categories

/// Die Wirkung eines Ereignisses auf die Faltung (Tabelle im Task budgeting-dgrp7). `eventId` ist die
/// `event_id`; nur eine Entscheidung braucht sie, sie wird zur offenen Rückschreibung.
let private applyEvent (categories: Map<Guid, AssignmentState>) (eventId: Guid, event: BudgetEvent) =
    match event with
    | BudgetEvent.BudgetTakenOverFromYnab p ->
        p.Categories
        |> List.fold
            (fun acc c -> Map.add c.CategoryId { unassigned with Assigned = c.Assigned; Confirmed = c.Assigned } acc)
            categories
    | BudgetEvent.AssignmentChangedInBb _
    | BudgetEvent.MoneyMoved _
    | BudgetEvent.TargetsApplied _ ->
        let decided =
            decisionLines event
            |> List.fold
                (fun acc l -> acc |> update l.CategoryId (fun s -> { s with Assigned = l.Assigned; Open = Some eventId }))
                categories
        // Weggeschoben (budgeting-pb4wf): `MoneyMoved` ist immer eine Verschiebung zwischen zwei Kategorien
        // (`moveOriginOf`). Abgeben an Zu verteilen ist eine Zuweisung und zählt nicht.
        match event with
        | BudgetEvent.MoneyMoved m ->
            decided
            |> update m.From.CategoryId (fun s -> { s with MovedAway = s.MovedAway + m.Amount })
            |> update m.To.CategoryId (fun s -> { s with MovedAway = s.MovedAway - m.Amount })
        | _ -> decided
    | BudgetEvent.AssignmentWrittenBackToYnab r ->
        categories
        |> update r.CategoryId (fun s ->
            if s.Open = Some r.DecisionEventId then
                { s with Confirmed = s.Assigned; ConfirmedMovedAway = s.MovedAway; Open = None }
            else
                s)
    | BudgetEvent.AssignmentWriteBackWithdrawn r ->
        categories
        |> update r.CategoryId (fun s ->
            if s.Open = Some r.DecisionEventId then
                { s with Assigned = s.Confirmed; MovedAway = s.ConfirmedMovedAway; Open = None }
            else
                s)
    // YNAB gewinnt beim Soll. Weggeschoben fällt auf den bestätigten Wert: eine offene Verschiebung zählt nicht mehr,
    // eine geschriebene zählt weiter (budgeting-pb4wf).
    | BudgetEvent.AssignmentChangeObservedInYnab p ->
        categories
        |> update p.CategoryId (fun s ->
            { s with Assigned = p.Assigned; Confirmed = p.Assigned; Open = None; MovedAway = s.ConfirmedMovedAway })
    // Fehlgeschlagen und ersetzt ändern nichts: ein Fehlschlag lässt die Rückschreibung offen, das Ersetzen
    // schließt die Beobachtung im selben Append.
    | BudgetEvent.AssignmentWriteBackFailed _
    | BudgetEvent.AssignmentWriteBackSupersededInYnab _
    | BudgetEvent.TargetPaused _
    | BudgetEvent.TargetPauseLifted _
    | BudgetEvent.YnabGoalChangedFromBb _
    | BudgetEvent.YnabGoalStepWrittenToYnab _
    | BudgetEvent.YnabGoalStepWriteFailed _
    | BudgetEvent.YnabGoalStepSupersededInYnab _
    // Target-Ereignisse liegen im Target-Stream und ändern das Zugewiesen nicht (budgeting-eh8xe).
    | BudgetEvent.TargetTakenOverFromYnab _
    | BudgetEvent.TargetSet _
    | BudgetEvent.TargetRemoved _
    | BudgetEvent.TargetWrittenToYnab _
    | BudgetEvent.TargetWriteToYnabFailed _
    // Der Anker liegt im eigenen Stream und ändert das Soll nicht (budgeting-j5v7a).
    | BudgetEvent.BudgetAnchoredFromYnab _ -> categories

/// Ohne YNAB ist keine Rückschreibung offen (budgeting-mz7gg, ADR 0112 Punkt 4 für das Budget): Jede Kategorie gilt als
/// bestätigt auf ihrem Soll und ihrem Weggeschoben, `Open` ist leer. Das Soll ändert sich dabei nicht. Rein.
let private withoutOpenWriteBacks (categories: Map<Guid, AssignmentState>) : Map<Guid, AssignmentState> =
    categories |> Map.map (fun _ s -> { s with Confirmed = s.Assigned; ConfirmedMovedAway = s.MovedAway; Open = None })

/// Faltet die Ereignisse eines Monats-Streams in Stream-Reihenfolge ab dem jüngsten Übernahme-Ereignis.
/// Alles davor ist Historie und wirkt nicht (ADR 0084 Punkt 4). Ein Stream ohne Übernahme faltet von Anfang an, jede
/// Kategorie beginnt bei Soll 0 (budgeting-mz7gg, ADR 0107 Nachtrag Stufe 2): So beginnt ein Monat, den BB zum ersten
/// Mal schreibt. Gespeicherte Beobachtungen, Rückschreibungen und Zurückziehen aus der Zeit mit YNAB wirken wie damals;
/// danach ist nichts offen (`withoutOpenWriteBacks`, budgeting-tehy1), das Soll ist dasselbe wie vor dem Rückbau.
let foldMonth (events: (Guid * BudgetEvent) list) : MonthFold =
    let from =
        match events |> List.tryFindIndexBack (snd >> isTakeover) with
        | None -> events
        | Some index -> events |> List.skip index
    { Categories = from |> List.fold applyEvent Map.empty |> withoutOpenWriteBacks }

/// Das Zugewiesen je Kategorie und früherem Periodenmonat für „Zurücklegen“ mit Fälligkeit (budgeting-m4r3z): je
/// Monat ("YYYY-MM-01") mit mindestens einem Ereignis im Monats-Stream die Faltung (`foldMonth`, Verschiebungen sind
/// eingerechnet), je Kategorie aus `categoryIds` ihr Soll in Euro, ohne Eintrag 0. Ein Monat ohne Ereignis zählt 0, wenn
/// er nach dem Monat des geltenden Ankers liegt (`anchorMonth`, budgeting-wjcqg, ADR 0084 Nachtrag 2026-12-17): dort hat
/// niemand etwas zugewiesen, wie in der Kette ab dem Anker. Bis einschließlich des Ankermonats und ohne Anker fehlt er,
/// BB hat ihn dann vielleicht nie gelesen; `underfunded` rechnet nicht. Rein.
let periodAssignedOf
    (anchorMonth: string option)
    (categoryIds: Guid list)
    (eventsByMonth: Map<string, (Guid * BudgetEvent) list>)
    : Map<Guid, Map<string, Shared.Domain.Money>> =
    let folds =
        eventsByMonth
        |> Map.toList
        |> List.filter (fun (month, events) ->
            not (List.isEmpty events) || (anchorMonth |> Option.exists (fun anchor -> month > anchor)))
        |> List.map (fun (month, events) -> month, foldMonth events)
    categoryIds
    |> List.distinct
    |> List.map (fun id -> id, folds |> List.map (fun (month, fold) -> month, euroOfMilliunits (stateOf fold id).Assigned) |> Map.ofList)
    |> Map.ofList

/// Im Stream liegt ein `BudgetTakenOverFromYnab` (ADR 0084 Punkt 5: Version 1 ist kein Merkmal).
let hasTakeover (events: (Guid * BudgetEvent) list) : bool =
    events |> List.exists (snd >> isTakeover)
