/// Regeln anlegen, ändern und wiederherstellen (Context `categorization`). Der Name der Kategorie kommt aus BBs
/// Kategorienliste (budgeting-h5n8x, ADR 0111 Punkt 5), ohne YNAB. Liste und Buchungen des Kassenbuchs kommen als Ports
/// herein, damit Tests die Fälle ohne fremde Zeilen durchspielen. Uhr als Parameter.
module Server.Rules.CommandHandlers

open System
open Shared.Domain
open Server.RulesEngine
open Server.Rules.QueryHandlers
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

/// Was Anlegen und Ändern lesen: die Kategorien und die gezählten Buchungen ohne Überträge, gegen die sie nach
/// Konflikten suchen (ADR 0128 Punkt 6, im Server `Ledger.Persistence.loadRuleCheckEntries`).
type RuleSources = {
    Categories: CategorySource
    LoadEntries: unit -> Async<Ledger.Domain.RuleCheckEntry list>
}

let private compileError (rule: Rule) (reason: string) =
    RulesError.InvalidPattern (rule.Pattern, reason)

/// Der Vorrang aus den Antworten zur Regel `ruleId`. Eine Antwort zu einer Regel, die es nicht (mehr) gibt, entfällt.
let private precedencesOf (ruleId: RuleId) (existing: Rule list) (answers: PrecedenceAnswer list) : RulePrecedence list =
    let others = existing |> List.map (fun rule -> rule.Id) |> List.filter ((<>) ruleId) |> Set.ofList
    answers
    |> List.filter (fun answer -> others.Contains answer.Against)
    |> List.map (fun answer ->
        match answer.Outcome with
        | PrecedenceOutcome.Wins -> { Winner = ruleId; Loser = answer.Against }
        | PrecedenceOutcome.Loses -> { Winner = answer.Against; Loser = ruleId })

/// Die Konflikte, die `rule` mit den gespeicherten Regeln noch offen lässt, nachdem die Antworten gelten (ADR 0128
/// Punkt 6). Gegen eine kaputte gespeicherte Regel gibt es keinen Konflikt, sie greift nirgends.
let private openCollisions
    (sources: RuleSources)
    (stored: RuleSet)
    (answered: RulePrecedence list)
    (rule: CompiledRule)
    : Async<RuleCollision list> =
    async {
        if not rule.Rule.Enabled then
            return []
        else
            let! entries = sources.LoadEntries ()
            let others = stored.Rules |> List.choose (compileRule >> Result.toOption)
            return
                undecidedCollisions
                    (precedenceSet (stored.Precedences @ answered))
                    others
                    (entries |> List.map probeOfCheckEntry)
                    rule
    }

/// Legt eine Regel an. Name, Muster und Betrag werden vor dem Nachschlagen der Kategorie geprüft. Passt eine andere
/// Regel mit anderer Kategorie auf dieselben Buchungen und fehlt die Antwort, wer gewinnt, wird nichts gespeichert
/// (`PrecedenceUndecided`, ADR 0128).
let createRule (sources: RuleSources) (now: DateTime) (request: NewRule) : Async<RulesResult<Rule>> =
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
                Amount = valid.Amount
                Enabled = valid.Enabled
                CreatedAt = now
                UpdatedAt = now
            }

            match compileRule draft with
            | Error reason -> return Error (compileError draft reason)
            | Ok compiled ->
                match! lookupCategoryName sources.Categories valid.CategoryId with
                | Error error -> return Error error
                | Ok categoryName ->
                    try
                        let! stored = loadRuleSet ()
                        let answered = precedencesOf draft.Id stored.Rules valid.Precedence
                        match! openCollisions sources stored answered compiled with
                        | [] ->
                            let rule = { draft with CategoryName = categoryName }
                            do! Persistence.Rules.insertRule rule answered
                            return Ok rule
                        | undecided -> return Error (RulesError.PrecedenceUndecided undecided)
                    with ex ->
                        return Error (storageFailed "create_rule" ex)
    }

let private applyPayeeOverride (change: PayeeOverrideChange) (current: string option) : string option =
    match change with
    | PayeeOverrideChange.Keep -> current
    | PayeeOverrideChange.Set payee -> Some payee
    | PayeeOverrideChange.Remove -> None

let private applyAmount (change: RuleAmountChange) (current: Money option) : Money option =
    match change with
    | RuleAmountChange.Keep -> current
    | RuleAmountChange.Set amount -> Some amount
    | RuleAmountChange.Remove -> None

/// Kann die Änderung neue Konflikte bringen? Muster, Art, „Suchen in“, Betrag, Kategorie oder wieder aktiv (ADR 0128).
/// Ein neuer Name allein nicht.
let private changesReach (before: Rule) (after: Rule) : bool =
    let reach (rule: Rule) = rule.Pattern, rule.PatternType, rule.TargetField, rule.Amount, rule.CategoryId
    reach before <> reach after || (after.Enabled && not before.Enabled)

/// Ändert eine Regel und fragt wie das Anlegen nach dem Vorrang (`changesReach`). Der Dialog schickt die Kategorie immer
/// mit; die Liste wird nur gefragt, wenn sie sich wirklich ändert, sonst ließe sich bei einer unlesbaren Liste nicht mal
/// der Name ändern.
let changeRule (sources: RuleSources) (now: DateTime) (request: RuleChange) : Async<RulesResult<Rule>> =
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
                        Amount = applyAmount valid.Amount existing.Amount
                        Enabled = valid.Enabled |> Option.defaultValue existing.Enabled
                        UpdatedAt = now
                }

                let compiled =
                    if changesReach existing changed then compileRule changed |> Result.map Some else Ok None

                match compiled with
                | Error reason -> return Error (compileError changed reason)
                | Ok toCheck ->
                    let! categoryName =
                        if changed.CategoryId <> existing.CategoryId then
                            lookupCategoryName sources.Categories changed.CategoryId
                        else
                            async { return Ok existing.CategoryName }

                    match categoryName with
                    | Error error -> return Error error
                    | Ok name ->
                        try
                            let! stored = loadRuleSet ()
                            let answered = precedencesOf changed.Id stored.Rules valid.Precedence
                            let! undecided =
                                match toCheck with
                                | Some rule -> openCollisions sources stored answered rule
                                | None -> async { return [] }
                            if undecided.IsEmpty then
                                let rule = { changed with CategoryName = name }
                                do! Persistence.Rules.updateRule rule answered
                                return Ok rule
                            else
                                return Error (RulesError.PrecedenceUndecided undecided)
                        with ex ->
                            return Error (storageFailed "update_rule" ex)
    }

/// Legt eine gelöschte Regel wieder an („Rückgängig“, categorization-n3sxw). Kategorie und Name kommen aus der Regel,
/// die Kategorienliste wird nicht gefragt, ein Konflikt auch nicht: mit derselben Id gilt ihr Vorrang wieder. Die Antwort
/// ist die ganze Liste.
let restoreRule (request: RuleRestore) : Async<RulesResult<Rule list>> =
    async {
        match validateRuleRestore request with
        | Error errors -> return Error (RulesError.ValidationFailed errors)
        | Ok valid ->
            match compileRule valid.Rule with
            | Error reason -> return Error (compileError valid.Rule reason)
            | Ok _ ->
                try
                    let! rules = Persistence.Rules.getAllRules ()
                    do! Persistence.Rules.insertRule valid.Rule []
                    return Ok (rules @ [ valid.Rule ])
                with ex ->
                    return Error (storageFailed "restore_rule" ex)
    }

/// Setzt den Vorrang von `winner` gegen `losers` und dreht eine Gegenrichtung um. Die Antwort ist, was vorher zwischen
/// diesen Paaren galt.
let setPrecedence (winner: RuleId, losers: RuleId list) : Async<RulesResult<RulePrecedence list>> =
    async {
        match validateRulePrecedence winner losers with
        | Error errors -> return Error (RulesError.ValidationFailed errors)
        | Ok () ->
            try
                let! rules = Persistence.Rules.getAllRules ()
                let known = rules |> List.map (fun rule -> rule.Id) |> Set.ofList
                match winner :: losers |> List.tryFind (known.Contains >> not) with
                | Some (RuleId missing) -> return Error (RulesError.RuleNotFound missing)
                | None ->
                    let next = losers |> List.map (fun loser -> { Winner = winner; Loser = loser })
                    let! previous = Persistence.Rules.replacePrecedences winner losers next
                    return Ok previous
            with ex ->
                return Error (storageFailed "set_precedence" ex)
    }

/// Nimmt `setPrecedence` zurück: zwischen diesen Paaren gilt wieder, was davor galt.
let undoPrecedence (undo: PrecedenceUndo) : Async<RulesResult<unit>> =
    async {
        match validatePrecedenceUndo undo with
        | Error errors -> return Error (RulesError.ValidationFailed errors)
        | Ok () ->
            try
                let! _ = Persistence.Rules.replacePrecedences undo.Winner undo.Losers undo.Previous
                return Ok ()
            with ex ->
                return Error (storageFailed "undo_precedence" ex)
    }
