module Tests.RuleQueryHandlerTests

// Treffer der Regeln aus den Ereignissen und Konflikte in der Schlange zum Durchgehen (categorization-a008q, ADR 0128),
// über `Api.rulesApi` gegen In-Memory-SQLite. Die DB ist geteilt: eigene Regeln, Konten und Händler je Fall.

open System

do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Shared.Domain
open Ledger.Events

let private run (work: Async<'T>) : 'T = Async.RunSynchronously work
let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }
let private food : CategoryRef = { CategoryId = YnabCategoryId (Guid.NewGuid()); CategoryName = "Lebensmittel" }
let private toys : CategoryRef = { CategoryId = YnabCategoryId (Guid.NewGuid()); CategoryName = "Spielzeug" }

let private seedAt (at: DateTime) (events: (EntryId * Actor * LedgerEventBody) list) =
    events
    |> List.map (fun (entryId, actor, body) -> { EntryId = entryId; OccurredAt = at; Actor = actor; Body = body })
    |> Ledger.Persistence.appendAndApply
    |> run

let private seed = seedAt (DateTime(2026, 12, 20, 9, 0, 0, DateTimeKind.Utc))

let private importedWith (memo: string option) (reviewed: bool) (date: DateTime) (payee: string) (amount: decimal) : LedgerEventBody =
    let importId = $"BB:{Guid.NewGuid():N}"
    EntryImportedFromComdirect {
        AccountId = LedgerAccountId (Guid.NewGuid()); ImportId = importId; ComdirectReference = importId
        Date = date; Amount = eur amount; Payee = Some payee; Memo = memo
        Cleared = (if reviewed then Cleared else Uncleared); Approved = reviewed; FlagColor = None; FlagName = None }

let private imported = importedWith None false

let private byRule (category: CategoryRef) : LedgerEventBody =
    EntryCategorizedByRule { RuleName = "Regel"; Category = Some category; Splits = []; PayeeOverride = None }

let private recategorized (newCategory: CategoryRef option) (newSplits: TransactionSplit list) : LedgerEventBody =
    EntryRecategorized {
        OldCategory = Some food; NewCategory = newCategory; OldSplits = []; NewSplits = newSplits
        OldPayee = Some "Markt"; NewPayee = Some "Markt"; SplitTransferCounterparts = None }

let private ruleOn (pattern: string) (category: CategoryRef) (amount: Money option) : Rule =
    { Id = RuleId (Guid.NewGuid()); Name = pattern; Pattern = pattern; PatternType = Contains; TargetField = Payee
      CategoryId = category.CategoryId; CategoryName = category.CategoryName; PayeeOverride = None; Amount = amount
      Enabled = true; CreatedAt = DateTime(2026, 1, 1); UpdatedAt = DateTime(2026, 1, 1) }

let private insertRule (rule: Rule) : Rule =
    Persistence.Rules.insertRule rule [] |> run
    rule

let private savedRule (pattern: string) (category: CategoryRef) (amount: Money option) : Rule =
    insertRule (ruleOn pattern category amount)

let private setup () =
    Persistence.initializeDatabase ()
    Ledger.Persistence.initializeLedgerSchema ()

[<Tests>]
let hitTests =
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb <| testList "Treffer der Regeln" [
        let day n = DateTime(2026, 12, n)
        /// Eine Buchung, die `rule` als Lebensmittel kategorisiert hat, danach `later`.
        let hit (rule: RuleId) (date: DateTime) (later: (Actor * LedgerEventBody) list) : Guid =
            let entryId = newEntryId ()
            seed
                [ yield entryId, ComdirectImport, imported date "Markt" -10m
                  yield entryId, Rule rule, byRule food
                  for actor, body in later do
                      yield entryId, actor, body ]
            let (EntryId id) = entryId
            id
        let summaryOf (rule: RuleId) =
            (Server.Api.rulesApi.getRuleHits () |> run).Rules |> List.tryFind (fun summary -> summary.RuleId = rule)

        testCase "Zahl, jüngstes Buchungsdatum, geänderte und die letzten fünf nach Buchungsdatum" <| fun () ->
            setup ()
            let rule = RuleId (Guid.NewGuid())
            let third = hit rule (day 3) []
            let changed = hit rule (day 9) [ romanInBb, recategorized (Some toys) [] ]
            let others = [ for n in [ 5; 1; 12; 7 ] -> hit rule (day n) [] ]
            match summaryOf rule with
            | None -> failtest "keine Treffer"
            | Some summary ->
                Expect.equal (summary.Count, summary.ChangedCount, summary.LastDate) (6, 1, day 12) "Zahlen"
                Expect.equal (summary.Latest |> List.map (fun h -> h.EntryId)) [ others[2]; changed; others[3]; others[0]; third ] "fünf, jüngste zuerst"
                Expect.equal
                    summary.Latest[1]
                    { EntryId = changed; Date = day 9; Payee = Some "Markt"; Amount = eur -10m; Changed = true
                      Category = RuleHitCategory.Category (toys.CategoryId, "Spielzeug") }
                    "die geänderte mit der heutigen Kategorie"
                Expect.equal
                    (summary.Latest[0].Category, summary.Latest[0].Changed)
                    (RuleHitCategory.Category (food.CategoryId, "Lebensmittel"), false)
                    "unverändert"

        // categorization-k57rh: „Letzte Buchungen“ zeigt die letzten drei, die noch diese Kategorie tragen. Unter den letzten
        // fünf einer Regel können lauter geänderte stehen, dann fehlten sie.
        testCase "je heutiger Kategorie kommen die letzten drei mit, auch wenn die letzten fünf alle geändert sind" <| fun () ->
            setup ()
            let rule = RuleId (Guid.NewGuid())
            let kept = [ for n in 1 .. 4 -> hit rule (day n) [] ]
            let changed = [ for n in 10 .. 15 -> hit rule (day n) [ romanInBb, recategorized (Some toys) [] ] ]
            hit rule (day 20) [ romanInBb, recategorized None [] ] |> ignore
            match summaryOf rule with
            | None -> failtest "keine Treffer"
            | Some summary ->
                let latestIn (category: CategoryRef) =
                    summary.LatestPerCategory
                    |> List.filter (fun h -> match h.Category with RuleHitCategory.Category (id, _) -> id = category.CategoryId | _ -> false)
                    |> List.map (fun h -> h.EntryId)
                Expect.equal (latestIn food) [ kept[3]; kept[2]; kept[1] ] "Lebensmittel, jüngste zuerst"
                Expect.equal (latestIn toys) [ changed[5]; changed[4]; changed[3] ] "Spielzeug"
                Expect.hasLength summary.LatestPerCategory 6 "ohne Kategorie zählt hier nicht"

        testCase "eine aufgeteilte oder geleerte Buchung zählt als geändert, eine gelöschte gar nicht" <| fun () ->
            setup ()
            let rule = RuleId (Guid.NewGuid())
            let line : TransactionSplit = { Target = ToCategory (toys.CategoryId, "Spielzeug"); Amount = eur -5m; Memo = None }
            hit rule (day 3) [ romanInBb, recategorized None [ line; line ] ] |> ignore
            hit rule (day 2) [ romanInBb, recategorized None [] ] |> ignore
            hit rule (day 8) [ YnabMirror, EntryDeletionObservedInYnab ] |> ignore
            match summaryOf rule with
            | None -> failtest "keine Treffer"
            | Some summary ->
                Expect.equal (summary.Count, summary.ChangedCount, summary.LastDate) (2, 2, day 3) "Zahlen"
                Expect.equal (summary.Latest |> List.map (fun h -> h.Category)) [ RuleHitCategory.Split; RuleHitCategory.NoCategory ] "heute"

        testCase "eine Regel, deren Buchungen alle gelöscht sind, fehlt" <| fun () ->
            setup ()
            let rule = RuleId (Guid.NewGuid())
            hit rule (day 8) [ YnabMirror, EntryDeletionObservedInYnab ] |> ignore
            Expect.isNone (summaryOf rule) "keine Zeile"
    ]

[<Tests>]
let hitSummaryTests =
    testList "Treffer der Regeln, gerechnet ohne Datenbank" [
        let berlin = Ledger.Bot.Domain.berlinDayOf (TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin")
        let categorizedAt (occurredAt: DateTime) (entryId: EntryId) : Ledger.Domain.RuleCategorization =
            { EntryId = entryId; RuleId = RuleId (Guid.NewGuid()); Category = Some food; OccurredAt = occurredAt }

        testCase "gezählt wird ab dem Berliner Tag des ältesten Ereignisses, ohne eines fehlt das Datum" <| fun () ->
            let since categorizations =
                (Server.Rules.QueryHandlers.ruleHitsOf berlin Map.empty Map.empty categorizations).CountedSince
            Expect.isNone (since []) "ohne Ereignis"
            // 22:30 UTC ist in Berlin schon der nächste Tag.
            let late = DateTime(2026, 10, 19, 22, 30, 0, DateTimeKind.Utc)
            Expect.equal
                (since [ categorizedAt (late.AddDays 3.0) (newEntryId ()); categorizedAt late (newEntryId ()) ])
                (Some (DateTime(2026, 10, 20)))
                "ältestes"

        testCase "die Kategorie eines Treffers trägt ihren heutigen Namen" <| fun () ->
            let entryId = newEntryId ()
            let at = DateTime(2026, 12, 20, 9, 0, 0, DateTimeKind.Utc)
            let entry =
                [ ComdirectImport, imported (DateTime(2026, 12, 3)) "Markt" -10m; Rule (RuleId (Guid.NewGuid())), byRule food ]
                |> List.fold
                    (fun entry (actor, body) ->
                        Some (Ledger.Domain.apply entry { EntryId = entryId; OccurredAt = at; Actor = actor; Body = body }))
                    None
                |> Option.get
            let (YnabCategoryId foodId) = food.CategoryId
            let hits =
                Server.Rules.QueryHandlers.ruleHitsOf
                    berlin (Map.ofList [ foodId, "Supermarkt" ]) (Map.ofList [ entryId, entry ]) [ categorizedAt at entryId ]
            Expect.equal
                (hits.Rules |> List.collect (fun rule -> rule.Latest) |> List.map (fun hit -> hit.Category))
                [ RuleHitCategory.Category (food.CategoryId, "Supermarkt") ]
                "umbenannt"
    ]

[<Tests>]
let conflictTests =
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb <| testList "Konflikte in der Schlange zum Durchgehen" [
        let conflictOf (EntryId entryId) =
            Server.Api.rulesApi.getRuleConflicts () |> run |> List.tryFind (fun conflict -> conflict.EntryId = entryId)
        let bookedAt (shop: string) (amount: decimal) (later: (Actor * LedgerEventBody) list) : EntryId =
            let entryId = newEntryId ()
            seed
                [ yield entryId, ComdirectImport, imported (DateTime(2026, 12, 12)) shop amount
                  for actor, body in later do
                      yield entryId, actor, body ]
            entryId
        let idsOf (conflict: EntryRuleConflict option) = conflict |> Option.map (fun c -> c.Rules |> List.map (fun r -> r.RuleId), c.Winner)

        testCase "eine Buchung ohne Kategorie nennt beide Regeln, mit Vorrang steht der Gewinner vorn, mit Kategorie fehlt sie" <| fun () ->
            setup ()
            let shop = $"Laden {Guid.NewGuid():N}"
            let first, second = savedRule shop food None, savedRule $"{shop} Nord" toys None
            let open' = bookedAt $"{shop} Nord" -10m []
            let categorized = bookedAt $"{shop} Nord" -10m [ romanInBb, recategorized (Some food) [] ]

            match conflictOf open' with
            | Some { Winner = None; Rules = rules } ->
                Expect.equal (Set.ofList rules)
                    (Set.ofList
                        [ for rule in [ first; second ] ->
                            { RuleId = rule.Id; RuleName = rule.Name; CategoryId = rule.CategoryId; CategoryName = rule.CategoryName } ])
                    "Name und Kategorie je Regel"
            | other -> failtest $"offener Konflikt erwartet: %A{other}"
            Expect.isNone (conflictOf categorized) "mit Kategorie"

            for winner, loser in [ second, first; first, second ] do
                Server.Api.rulesApi.setRulePrecedence (winner.Id, [ loser.Id ]) |> run |> ignore
                Expect.equal (idsOf (conflictOf open')) (Some ([ winner.Id; loser.Id ], Some winner.Id)) "Gewinner vorn"

        testCase "Betrag und Memo der Buchung zählen mit" <| fun () ->
            setup ()
            let shop, reference = $"Appshop {Guid.NewGuid():N}", $"Beleg {Guid.NewGuid():N}"
            let onShop = savedRule shop food None
            let onReference = insertRule { ruleOn reference toys (Some (eur 8.99m)) with TargetField = Memo }
            let booked amount =
                let entryId = newEntryId ()
                seed [ entryId, ComdirectImport, importedWith (Some reference) false (DateTime(2026, 12, 12)) shop amount ]
                conflictOf entryId |> Option.map (fun conflict -> conflict.Rules |> List.map (fun rule -> rule.RuleId) |> Set.ofList)
            Expect.equal (booked -8.99m) (Some (Set.ofList [ onShop.Id; onReference.Id ])) "8,99 €: beide passen"
            Expect.isNone (booked -9.99m) "9,99 €: nur die Regel ohne Betrag"

        testCase "eine geprüfte Buchung ohne Kategorie steht nicht in der Liste" <| fun () ->
            setup ()
            let shop = $"Laden {Guid.NewGuid():N}"
            savedRule shop food None |> ignore
            savedRule $"{shop} Nord" toys None |> ignore
            let booked reviewed =
                let entryId = newEntryId ()
                seed [ entryId, ComdirectImport, importedWith None reviewed (DateTime(2026, 12, 12)) $"{shop} Nord" -10m ]
                conflictOf entryId
            Expect.isSome (booked false) "zu prüfen"
            Expect.isNone (booked true) "geprüft"

        // Test-Doktrin Punkt 3: der Abruf und das Speichern lesen Regeln, Vorrang und Buchungen auf der Datenbank des Servers.
        testCase "Speichern fragt nach Buchungen aus dem Kassenbuch des Servers, der Abruf lädt Regeln mit Vorrang" <| fun () ->
            setup ()
            let shop = $"Laden {Guid.NewGuid():N}"
            let other, rule = savedRule shop food None, savedRule $"{shop} Nord" toys None
            bookedAt $"{shop} Süd" -10m [] |> ignore
            let change : RuleChange =
                { Id = rule.Id; Name = None; Pattern = Some $"{shop} Süd"; PatternType = None; TargetField = None; CategoryId = None
                  PayeeOverride = PayeeOverrideChange.Keep; Amount = RuleAmountChange.Keep; Enabled = None; Precedence = [] }
            match Server.Api.rulesApi.updateRule change |> run with
            | Error (RulesError.PrecedenceUndecided [ collision ]) -> Expect.equal (collision.RuleId, collision.SharedEntries) (other.Id, 1) "Konflikt"
            | result -> failtest $"Konflikt erwartet: %A{result}"

            let answered = { change with Precedence = [ { Against = other.Id; Outcome = PrecedenceOutcome.Wins } ] }
            Expect.isOk (Server.Api.rulesApi.updateRule answered |> run) "mit Antwort"
            for loadRules in [ Server.Api.liveImportPorts.Sources.LoadRules; (Server.Api.liveIngImportPorts ()).Import.Sources.LoadRules ] do
                let rules = loadRules () |> run
                Expect.contains rules.Precedences { Winner = rule.Id; Loser = other.Id } "der Abruf kennt den Vorrang"
                Expect.contains (rules.Rules |> List.map (fun r -> r.Id)) rule.Id "und die Regel"

        testCase "gegen Konflikte beim Speichern zählen Buchungen mit Payee, Memo, Betrag und Tag, keine gelöschten" <| fun () ->
            setup ()
            let shop = $"Laden {Guid.NewGuid():N}"
            seed [ newEntryId (), ComdirectImport, importedWith (Some "Beleg 7") false (DateTime(2026, 12, 12)) shop -10m ]
            bookedAt shop -20m [ YnabMirror, EntryDeletionObservedInYnab ] |> ignore
            let entries = Ledger.Persistence.loadRuleCheckEntries () |> run |> List.filter (fun entry -> entry.Payee = Some shop)
            Expect.equal entries [ { Day = DateTime(2026, 12, 12); Payee = Some shop; Memo = Some "Beleg 7"; Amount = eur -10m } ] "nur die gezählte"
    ]
