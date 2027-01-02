/// Lesende Abläufe der Regeln (Context `categorization`, ADR 0128): Treffer aus den Ereignissen des Kassenbuchs, offene
/// Konflikte in der Schlange zum Durchgehen und das Urteil über eine Buchung. Regeln rechnet `RulesEngine`.
module Server.Rules.QueryHandlers

open System
open Shared.Domain
open Server.RulesEngine
open Ledger.Events
open Ledger.Domain

/// Alle Regeln mit dem gespeicherten Vorrang, wie Abruf und Prüfungen sie anwenden.
let loadRuleSet () : Async<RuleSet> =
    async {
        let! rules = Persistence.Rules.getAllRules ()
        let! precedences = Persistence.Rules.getPrecedences ()
        return { Rules = rules; Precedences = precedences }
    }

/// Eine gezählte Buchung, wie die Regeln sie lesen, mit ihrem Tag (`entryProbe`).
let probeOfCheckEntry (entry: RuleCheckEntry) : RuleProbe =
    ruleProbeOf { entryProbe (Option.toObj entry.Payee) (Option.toObj entry.Memo) entry.Amount with BookingDate = entry.Day }

// ============================================
// Treffer
// ============================================

/// Wie viele letzte Treffer je Regel mitkommen.
[<Literal>]
let latestHitCount = 5

/// Wie viele letzte Treffer je Regel und heutiger Kategorie mitkommen („Letzte Buchungen“ einer Kategorie).
[<Literal>]
let latestPerCategoryCount = 3

/// Von jeder Kategorie, die Treffer heute tragen, die letzten. `sorted`: die jüngste zuerst. Rein.
let private latestPerCategory (sorted: RuleHit list) : RuleHit list =
    sorted
    |> List.choose (fun hit ->
        match hit.Category with
        | RuleHitCategory.Category (categoryId, _) -> Some (categoryId, hit)
        | RuleHitCategory.Split
        | RuleHitCategory.NoCategory -> None)
    |> List.groupBy fst
    |> List.collect (snd >> List.map snd >> List.truncate latestPerCategoryCount)

/// Die Treffer je Regel aus den Kategorisierungen im Log und den Buchungen, wie sie heute sind. Eine gelöschte oder
/// unbekannte Buchung zählt nicht. `sinceDay` übersetzt den Zeitpunkt des ältesten
/// Ereignisses in einen Kalendertag. Rein.
let ruleHitsOf
    (sinceDay: DateTime -> DateTime)
    (categoryNames: Map<Guid, string>)
    (entries: Map<EntryId, Entry>)
    (categorizations: RuleCategorization list)
    : RuleHits =
    let hitOf (categorization: RuleCategorization) : RuleHit option =
        entries
        |> Map.tryFind categorization.EntryId
        |> Option.filter (fun entry -> entry.Removal.IsNone)
        |> Option.map (fun entry ->
            let (EntryId entryId) = entry.Id
            let idOf (category: CategoryRef option) = category |> Option.map (fun c -> c.CategoryId)
            { EntryId = entryId
              Date = entry.Date.Date
              Payee = entry.Payee
              Amount = entry.Amount
              Category =
                match entry.Category with
                | Some category ->
                    RuleHitCategory.Category (
                        category.CategoryId,
                        Ledger.Persistence.liveCategoryName categoryNames category.CategoryId category.CategoryName)
                | None when not entry.Splits.IsEmpty -> RuleHitCategory.Split
                | None -> RuleHitCategory.NoCategory
              Changed = idOf entry.Category <> idOf categorization.Category })
    { CountedSince =
        match categorizations with
        | [] -> None
        | _ -> categorizations |> List.map (fun c -> c.OccurredAt) |> List.min |> sinceDay |> Some
      Rules =
        categorizations
        |> List.groupBy (fun c -> c.RuleId)
        |> List.choose (fun (ruleId, ofRule) ->
            // Umgedreht, damit bei gleichem Datum die jüngere Kategorisierung vorn steht.
            let hits = ofRule |> List.rev |> List.choose hitOf
            match hits |> List.sortByDescending (fun hit -> hit.Date) with
            | [] -> None
            | latest :: _ as sorted ->
                Some
                    { RuleId = ruleId
                      Count = sorted.Length
                      ChangedCount = sorted |> List.filter (fun hit -> hit.Changed) |> List.length
                      LastDate = latest.Date
                      Latest = sorted |> List.truncate latestHitCount
                      LatestPerCategory = latestPerCategory sorted }) }

/// Die Treffer aller Regeln aus dem Kassenbuch (ADR 0128 Punkt 9).
let getRuleHits (berlinZone: TimeZoneInfo) : Async<RuleHits> =
    async {
        let! categorizations = Ledger.Persistence.loadRuleCategorizations ()
        let! entries = categorizations |> List.map (fun c -> c.EntryId) |> Ledger.Persistence.loadEntries
        let! categoryNames = Ledger.Persistence.loadCategoryNames ()
        return ruleHitsOf (Ledger.Bot.Domain.berlinDayOf berlinZone) categoryNames entries categorizations
    }

// ============================================
// Konflikte und Urteil
// ============================================

/// Die Konflikte in der Schlange zum Durchgehen, nachgerechnet und nirgends gespeichert (ADR 0128 Punkt 8).
let getRuleConflicts () : Async<EntryRuleConflict list> =
    async {
        let! ruleSet = loadRuleSet ()
        // Ist eine Regel kaputt, scheitert auch der Abruf und nennt sie. Hier gibt es dann keine Wahl.
        match compileRuleSet ruleSet with
        | Error _ -> return []
        | Ok rules ->
            let! entries = Ledger.Persistence.loadNeedsReviewWithoutCategory ()
            return
                entries
                |> List.choose (fun entry ->
                    entryProbe (Option.toObj entry.Payee) (Option.toObj entry.Memo) entry.Amount
                    |> conflictFor rules
                    |> Option.map (fun (matching, winner) ->
                        let (EntryId entryId) = entry.Id
                        { EntryRuleConflict.EntryId = entryId
                          Rules =
                            matching
                            |> List.map (fun rule ->
                                { ConflictingRule.RuleId = rule.Id
                                  RuleName = rule.Name
                                  CategoryId = rule.CategoryId
                                  CategoryName = rule.CategoryName })
                          Winner = winner }))
    }

/// Das Urteil der gespeicherten Regeln, nachdem eine Buchung von Hand `categoryId` bekam.
let ruleVerdictFor (entry: RuleSubject, categoryId: YnabCategoryId) : Async<RuleVerdict> =
    async {
        let! ruleSet = loadRuleSet ()
        return verdictFor ruleSet entry categoryId
    }
