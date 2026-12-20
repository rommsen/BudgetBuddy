/// Die Targets in BB (ADR 0084 Punkte 5 bis 7, budgeting-eh8xe): die Faltung des Streams
/// `budgeting:target:<categoryId>` je Monat, die gespeicherte Übernahme aus YNAB (`TargetTakenOverFromYnab`) als
/// Startstand, und Target ändern gegen BBs Stand. Rein, ohne I/O.
module Server.Budgeting.TargetRules

open System
open Shared.Budgeting
open Budgeting.Events

// ============================================
// Faltung
// ============================================

/// BBs Regel eines Targets im Monat `monthId` ("YYYY-MM"), aus den Ereignissen seines Streams in Stream-Reihenfolge.
/// Die Übernahme gilt für alle Monate und ist der Startstand; ein gesetztes oder entferntes Target gilt ab seinem
/// `EffectiveFrom`. So zeigt ein vergangener Monat die damals gültige Regel (ADR 0084 Punkt 7). Andere Ereignisse,
/// auch der Altbestand `YnabGoalChangedFromBb`, ändern nichts (ADR 0084 Punkt 4: der Zustand beginnt bei der
/// Übernahme).
let ruleAt (monthId: string) (events: BudgetEvent list) : Target option =
    let applies (effectiveFrom: string) = String.CompareOrdinal(effectiveFrom, monthId) <= 0
    events
    |> List.fold
        (fun state event ->
            match event with
            | BudgetEvent.TargetTakenOverFromYnab p -> Some p.Rule
            | BudgetEvent.TargetSet p when applies p.EffectiveFrom -> Some p.Rule
            | BudgetEvent.TargetRemoved p when applies p.EffectiveFrom -> None
            | _ -> state)
        None

/// Der Stand nach einem Ereignis, ohne Blick auf den Monat: Grundlage der Historie ("vorher" und "nachher").
let private step (state: Target option) (event: BudgetEvent) : Target option =
    match event with
    | BudgetEvent.TargetTakenOverFromYnab p -> Some p.Rule
    | BudgetEvent.TargetSet p -> Some p.Rule
    | BudgetEvent.TargetRemoved _ -> None
    | _ -> state

/// Je Ereignis des Streams der Stand davor und danach, in Stream-Reihenfolge.
let withStates (events: BudgetEvent list) : (BudgetEvent * Target option * Target option) list =
    events
    |> List.mapFold (fun state event -> let after = step state event in (event, state, after), after) None
    |> fst

/// Was eine Änderung in BB tat, aus dem Stand davor und danach (ADR 0084 Punkt 2: "Angelegt" und "50 → 60" aus
/// der vorigen Faltung, ohne eigene Typen). Ohne vorigen Stand angelegt, mit anderer Art oder anderem Rhythmus
/// gewechselt, sonst geändert. Ein Rhythmus, den BB nicht anlegt, gilt als geändert.
let changeKindBetween (before: Target option) (after: Target option) : TargetChangeKind =
    match before, after with
    | _, None -> TargetChangeKind.TargetRemoved
    | None, Some a ->
        match frequencyOfRhythm a.Rhythm with
        | Some f -> TargetCreated f
        | None -> TargetEdited
    | Some b, Some a when b.Kind <> a.Kind || b.Rhythm <> a.Rhythm ->
        match frequencyOfRhythm a.Rhythm with
        | Some f -> TargetKindChanged f
        | None -> TargetEdited
    | Some _, Some _ -> TargetEdited

// ============================================
// Target ändern (ADR 0080, Nachtrag ADR 0084)
// ============================================

/// Was aus einem Auftrag Target ändern wird.
type TargetChangePlan =
    /// BB steht schon auf dem Wunsch: nichts festzuhalten. Trägt den Stand.
    | TargetUnchanged of Target option
    /// Das gezeigte Target ist nicht BBs Stand: nichts festzuhalten. Trägt BBs Stand.
    | ShownOutdated of Target option
    /// Ein `TargetSet` mit der vollständigen Regel.
    | SetRule of Target
    /// Ein `TargetRemoved`.
    | RemoveRule

/// Plant Target anlegen, ändern, die Art wechseln oder entfernen gegen BBs Stand `current` (die Faltung im
/// laufenden Monat). Weicht das gezeigte Target davon ab, ist nichts festzuhalten (`ShownOutdated` mit BBs
/// Stand). Die Regel nach dem Wunsch baut `targetAfter`, ihr Fehler ist eine Ablehnung. Eine neue Regel
/// (Anlegen, Wechsel der Art) hat ihren Anlegemonat im Monat `month` ("YYYY-MM-01"), ab dem sie gilt; eine
/// geänderte behält den bisherigen (budgeting-pf8n7). Liegt er nach der vorigen Fälligkeit, beginnt die Periode
/// des Fehlbetrags dort (budgeting-ejezq). Rein.
let planTargetChange (month: string) (current: Target option) (request: TargetChangeRequest) : Result<TargetChangePlan, string> =
    if current <> request.Shown then
        Ok (ShownOutdated current)
    else
        match request.Wanted, current with
        | None, None -> Ok (TargetUnchanged None)
        | None, Some _ -> Ok RemoveRule
        | Some draft, _ ->
            let isNew = (newRuleFrequency current draft).IsSome
            targetAfter current draft
            |> Result.map (fun after -> if isNew then { after with CreatedIn = Some month } else after)
            |> Result.map (fun after -> if Some after = current then TargetUnchanged current else SetRule after)
