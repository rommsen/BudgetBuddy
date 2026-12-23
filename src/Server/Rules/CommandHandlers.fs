/// Regeln anlegen, ändern und wiederherstellen (Context `categorization`). Der Name der Kategorie kommt aus BBs
/// Kategorienliste (budgeting-h5n8x, ADR 0111 Punkt 5), ohne YNAB; die Liste kommt als Port herein, damit Tests die
/// Fehlerfälle ohne Datenbank durchspielen. Uhr und Ids als Parameter.
module Server.Rules.CommandHandlers

open System
open Shared.Domain
open Server.RulesEngine
open Server.Validation

/// Der Satz für den Client, wenn die Datenbank eine Regel nicht speichern konnte.
let storageFailedText = "BB konnte die Regeln nicht speichern. Der Grund steht im Server-Log."

/// Eine Ausnahme der Datenbank: ganz, mit Stack, ins Server-Log, an den Client geht nur `storageFailedText`
/// (infrastructure-wk8wp).
let storageFailed (operation: string) (ex: exn) : RulesError =
    eprintfn "[Regeln] %s fehlgeschlagen: %O" operation ex
    RulesError.DatabaseError (operation, storageFailedText)

/// Eine Kategorie, die eine Regel tragen darf.
type RuleCategory = { Id: YnabCategoryId; Name: string }

/// Woher die Abläufe die Kategorien kennen: jede Kategorie, die eine Regel tragen darf. Der Fehler ist der Grund als
/// Satz für den Nutzer.
type CategorySource = {
    LoadCategories: unit -> Async<Result<RuleCategory list, string>>
}

/// Baut die Quelle aus BBs Kategorienliste (`load`, im Server `CategoryList.loadWith`). Gültig ist eine Kategorie, die
/// ein Picker anbieten könnte (`CategoryList.selectableCategories`: Art `Normal` oder `ReadyToAssign`, nicht in YNAB
/// gelöscht); in YNAB ausgeblendete und in BB deaktivierte bleiben gültig, damit sich eine bestehende Regel weiter
/// ändern lässt. Ist die Liste nicht lesbar, kommt ihr Satz als Grund.
let categoryListSource
    (load: unit -> Async<Result<Server.Budgeting.CategoryList.CategoryList, string>>)
    : CategorySource =
    { LoadCategories = fun () -> async {
        let! list = load ()
        return
            list
            |> Result.map (fun list ->
                Server.Budgeting.CategoryList.selectableCategories list |> List.map (fun (_, c) -> { Id = c.Id; Name = c.Name }))
      } }

/// Der Name einer Kategorie aus der Quelle. Es gibt keinen Platzhalter: scheitert das Nachschlagen
/// oder fehlt die Kategorie, ist das ein Fehler.
let lookupCategoryName (source: CategorySource) (YnabCategoryId id as categoryId) : Async<RulesResult<string>> =
    async {
        match! source.LoadCategories () with
        | Error reason -> return Error (RulesError.CategoryLookupFailed reason)
        | Ok categories ->
            match categories |> List.tryFind (fun candidate -> candidate.Id = categoryId) with
            | Some found -> return Ok found.Name
            | None -> return Error (RulesError.CategoryNotFound id)
    }

let private compileError (rule: Rule) (reason: string) =
    RulesError.InvalidPattern (rule.Pattern, reason)

/// Legt eine Regel an. Name und Muster werden vor dem Nachschlagen der Kategorie geprüft, die Priorität
/// vergibt der Server, die neue Regel steht am Ende (categorization-m47g8).
let createRule (source: CategorySource) (now: DateTime) (request: NewRule) : Async<RulesResult<Rule>> =
    async {
        match validateNewRule request with
        | Error errors -> return Error (RulesError.ValidationFailed errors)
        | Ok valid ->
            let draft = {
                Id = RuleId (Guid.NewGuid())
                Name = valid.Name
                Pattern = valid.Pattern
                PatternType = valid.PatternType
                TargetField = valid.TargetField
                CategoryId = valid.CategoryId
                CategoryName = ""
                PayeeOverride = valid.PayeeOverride
                Priority = 0
                Enabled = valid.Enabled
                CreatedAt = now
                UpdatedAt = now
            }

            match compileRule draft with
            | Error reason -> return Error (compileError draft reason)
            | Ok _ ->
                match! lookupCategoryName source valid.CategoryId with
                | Error error -> return Error error
                | Ok categoryName ->
                    try
                        let! priority = Persistence.Rules.nextPriority ()
                        let rule = { draft with CategoryName = categoryName; Priority = priority }
                        do! Persistence.Rules.insertRule rule
                        return Ok rule
                    with ex ->
                        return Error (storageFailed "create_rule" ex)
    }

let private applyPayeeOverride (change: PayeeOverrideChange) (current: string option) : string option =
    match change with
    | PayeeOverrideChange.Keep -> current
    | PayeeOverrideChange.Set payee -> Some payee
    | PayeeOverrideChange.Remove -> None

/// Ändert eine Regel. Der Dialog schickt die Kategorie immer mit; die Liste wird nur gefragt, wenn
/// sie sich wirklich ändert, sonst ließe sich bei einer unlesbaren Liste nicht mal der Name ändern.
let changeRule (source: CategorySource) (now: DateTime) (request: RuleChange) : Async<RulesResult<Rule>> =
    async {
        match validateRuleChange request with
        | Error errors -> return Error (RulesError.ValidationFailed errors)
        | Ok valid ->
            match! Persistence.Rules.getRuleById valid.Id with
            | None ->
                let (RuleId id) = valid.Id
                return Error (RulesError.RuleNotFound id)
            | Some existing ->
                let changed = {
                    existing with
                        Name = valid.Name |> Option.defaultValue existing.Name
                        Pattern = valid.Pattern |> Option.defaultValue existing.Pattern
                        PatternType = valid.PatternType |> Option.defaultValue existing.PatternType
                        TargetField = valid.TargetField |> Option.defaultValue existing.TargetField
                        CategoryId = valid.CategoryId |> Option.defaultValue existing.CategoryId
                        PayeeOverride = applyPayeeOverride valid.PayeeOverride existing.PayeeOverride
                        Priority = valid.Priority |> Option.defaultValue existing.Priority
                        Enabled = valid.Enabled |> Option.defaultValue existing.Enabled
                        UpdatedAt = now
                }

                let patternChanged = valid.Pattern.IsSome || valid.PatternType.IsSome

                match (if patternChanged then compileRule changed |> Result.map ignore else Ok ()) with
                | Error reason -> return Error (compileError changed reason)
                | Ok () ->
                    let! categoryName =
                        if changed.CategoryId <> existing.CategoryId then
                            lookupCategoryName source changed.CategoryId
                        else
                            async { return Ok existing.CategoryName }

                    match categoryName with
                    | Error error -> return Error error
                    | Ok name ->
                        let rule = { changed with CategoryName = name }
                        try
                            do! Persistence.Rules.updateRule rule
                            return Ok rule
                        with ex ->
                            return Error (storageFailed "update_rule" ex)
    }

/// Legt eine gelöschte Regel an ihrer alten Stelle wieder an („Rückgängig“, categorization-n3sxw). Kategorie und
/// Name kommen aus der Regel, die Kategorienliste wird nicht gefragt. Einfügen und neue Reihenfolge laufen in einer Transaktion:
/// es gibt keinen Zwischenstand, in dem die Regel an falscher Stelle steht. Die Antwort ist die ganze Liste, gelesen
/// vor dem Commit: ein DatabaseError vom Server heißt damit immer, dass nichts gespeichert wurde.
let restoreRule (request: RuleRestore) : Async<RulesResult<Rule list>> =
    async {
        match validateRuleRestore request with
        | Error errors -> return Error (RulesError.ValidationFailed errors)
        | Ok valid ->
            match compileRule valid.Rule with
            | Error reason -> return Error (compileError valid.Rule reason)
            | Ok _ ->
                try
                    let! rules = Persistence.Rules.restoreRuleAt valid.Rule valid.Position
                    return Ok rules
                with ex ->
                    return Error (storageFailed "restore_rule" ex)
    }
