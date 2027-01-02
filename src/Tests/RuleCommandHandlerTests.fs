module Tests.RuleCommandHandlerTests

// Regeln speichern und wiederherstellen (categorization-msep5, categorization-n3sxw): Befehle gegen
// In-Memory-SQLite mit gefälschter Kategorien-Quelle, die ihre Aufrufe zählt. Seit budgeting-h5n8x kommen die Namen
// aus BBs Kategorienliste, ohne YNAB.
// Die In-Memory-DB ist geteilt: jeder Test sieht nur seine eigenen Regeln (eindeutige Ids
// und Namen) und schreibt keine kaputte Zeile, die `getAllRules` anderer Tests stören würde.

open System

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Thoth.Json.Net
open Shared.Domain
open Server.RulesEngine
open Server.Rules.CommandHandlers
open Components.Rules.Types
open Components.Rules.State

let private now = DateTime(2026, 10, 30, 12, 0, 0, DateTimeKind.Utc)

let private run (work: Async<'T>) : 'T = Async.RunSynchronously work

/// Eine gefälschte Kategorien-Quelle mit fester Antwort; der Zähler belegt, ob sie gefragt wurde.
let private portAnswering (answer: Result<RuleCategory list, string>) =
    let calls = ref 0
    let categories = { LoadCategories = fun () -> async { calls.Value <- calls.Value + 1; return answer } }
    // Ohne Buchungen gibt es keinen Konflikt; die Konflikte prüft `conflictTests` mit eigenen Buchungen.
    { Categories = categories; LoadEntries = fun () -> async { return [] } }, calls

let private category (id: YnabCategoryId) (name: string) : RuleCategory = { Id = id; Name = name }

let private savedRule (name: string) (payeeOverride: string option) : Rule =
    { Id = RuleId (Guid.NewGuid())
      Name = name
      Pattern = "REWE"
      PatternType = Contains
      TargetField = Combined
      CategoryId = YnabCategoryId (Guid.NewGuid())
      CategoryName = "Lebensmittel"
      PayeeOverride = payeeOverride
      Amount = None
      Enabled = true
      CreatedAt = now
      UpdatedAt = now }

let private insert (rule: Rule) : Rule =
    Persistence.initializeDatabase ()
    Persistence.Rules.insertRule rule [] |> run
    rule

let private stored (rule: Rule) : Rule =
    Persistence.Rules.getRuleById rule.Id |> run |> Option.get

let private unchangedApart (id: RuleId) : RuleChange =
    { Id = id; Name = None; Pattern = None; PatternType = None; TargetField = None
      CategoryId = None; PayeeOverride = PayeeOverrideChange.Keep; Amount = RuleAmountChange.Keep; Enabled = None; Precedence = [] }

let private newRule (name: string) (categoryId: YnabCategoryId) : NewRule =
    { Name = name; Pattern = "REWE"; PatternType = Contains; TargetField = Combined
      CategoryId = categoryId; PayeeOverride = None; Amount = None; Enabled = true; Precedence = [] }

let private rulesNamed (prefix: string) : Rule list =
    Persistence.Rules.getAllRules () |> run |> List.filter (fun rule -> rule.Name.StartsWith prefix)

let private uniquePrefix () = $"Test {Guid.NewGuid()}"

let private neverCalledPort () = portAnswering (Error "Die Liste darf nicht gefragt werden")

[<Tests>]
let payeeOverrideTests =
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb <| testList "Regel ändern: PayeeOverride" [
        // categorization-n3sxw: das Feld Payee-Override fällt aus der Oberfläche. Wer einen trägt, behält ihn.
        testCase "eine Regel mit Payee-Override behält ihn, wenn sie im Panel geändert und gespeichert wird" <| fun () ->
            let rule = insert (savedRule (uniquePrefix ()) (Some "REWE Markt"))
            let draft = { RuleDraft.fromRule rule with Name = rule.Name + " neu"; Pattern = "rewe markt"; Enabled = false }
            let port, _ = neverCalledPort ()

            let result = changeRule port now (buildRuleChange rule draft rule.CategoryId rule.Amount []) |> run

            Expect.isOk result "gespeichert"
            Expect.equal (stored rule).PayeeOverride (Some "REWE Markt") "Override bleibt"
            Expect.equal (stored rule).Pattern "rewe markt" "Muster geändert"
            Expect.isFalse (stored rule).Enabled "ausgeschaltet"

        testCase "eine Änderung mit gesetztem Override ersetzt ihn, ein Entfernen löscht ihn" <| fun () ->
            let rule = insert (savedRule (uniquePrefix ()) (Some "alt"))
            let port, _ = neverCalledPort ()

            changeRule port now { unchangedApart rule.Id with PayeeOverride = PayeeOverrideChange.Set "neu" } |> run |> ignore
            Expect.equal (stored rule).PayeeOverride (Some "neu") "neuer Override"
            changeRule port now { unchangedApart rule.Id with PayeeOverride = PayeeOverrideChange.Remove } |> run |> ignore
            Expect.isNone (stored rule).PayeeOverride "entfernt"
    ]

[<Tests>]
let categoryChangeTests =
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb <| testList "Regel ändern: Kategorie" [
        // Bug: bei einem YNAB-Fehler stand die neue Kategorie-Id neben dem alten Namen.
        testCase "YNAB-Fehler beim Kategoriewechsel: Fehler, die Regel ist unverändert" <| fun () ->
            let rule = insert (savedRule (uniquePrefix ()) None)
            let before = stored rule
            let port, _ = portAnswering (Error "Netzwerkfehler: weg")
            let change =
                { unchangedApart rule.Id with CategoryId = Some (YnabCategoryId (Guid.NewGuid())) }

            let result = changeRule port now change |> run

            Expect.equal result (Error (RulesError.CategoryLookupFailed "Netzwerkfehler: weg")) "Grund genannt"
            Expect.equal (stored rule) before "unverändert"

        testCase "die neue Kategorie fehlt in YNAB: Fehler, die Regel ist unverändert" <| fun () ->
            let rule = insert (savedRule (uniquePrefix ()) None)
            let before = stored rule
            let port, _ = portAnswering (Ok [])
            let missing = Guid.NewGuid()
            let change = { unchangedApart rule.Id with CategoryId = Some (YnabCategoryId missing) }

            let result = changeRule port now change |> run

            Expect.equal result (Error (RulesError.CategoryNotFound missing)) "Kategorie genannt"
            Expect.equal (stored rule) before "unverändert"

        testCase "ein gelungener Kategoriewechsel speichert Id und neuen Namen" <| fun () ->
            let rule = insert (savedRule (uniquePrefix ()) None)
            let target = YnabCategoryId (Guid.NewGuid())
            let port, _ = portAnswering (Ok [ category target "Drogerie" ])

            changeRule port now { unchangedApart rule.Id with CategoryId = Some target } |> run |> ignore

            Expect.equal (stored rule).CategoryId target "neue Id"
            Expect.equal (stored rule).CategoryName "Drogerie" "neuer Name"

        // Der Dialog schickt die Kategorie immer mit, auch unverändert.
        testCase "YNAB nicht erreichbar, nur der Name ändert sich: gespeichert, YNAB nicht gefragt" <| fun () ->
            let rule = insert (savedRule (uniquePrefix ()) None)
            let renamed = rule.Name + " neu"
            let draft = { RuleDraft.fromRule rule with Name = renamed }
            let port, calls = neverCalledPort ()

            let result = changeRule port now (buildRuleChange rule draft rule.CategoryId rule.Amount []) |> run

            Expect.isOk result "gespeichert"
            Expect.equal (stored rule).Name renamed "neuer Name"
            Expect.equal (stored rule).CategoryName rule.CategoryName "Kategoriename bleibt"
            Expect.equal calls.Value 0 "YNAB nicht gefragt"

        testCase "ungültige Eingaben kommen als ValidationFailed" <| fun () ->
            let rule = insert (savedRule (uniquePrefix ()) None)
            let port, _ = neverCalledPort ()

            let result = changeRule port now { unchangedApart rule.Id with Name = Some "" } |> run

            Expect.equal result (Error (RulesError.ValidationFailed [ "Regelname ist erforderlich" ])) "kein InvalidPattern"
    ]

[<Tests>]
let createTests =
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb <| testList "Regel anlegen" [
        // Bug: alle drei Fälle speicherten den Platzhalter "Unknown".
        testCase "eine in YNAB unbekannte Kategorie: Fehler, keine Zeile" <| fun () ->
            Persistence.initializeDatabase ()
            let name = uniquePrefix ()
            let missing = Guid.NewGuid()
            let port, _ = portAnswering (Ok [])

            let result = createRule port now (newRule name (YnabCategoryId missing)) |> run

            Expect.equal result (Error (RulesError.CategoryNotFound missing)) "Kategorie genannt"
            Expect.isEmpty (rulesNamed name) "keine Zeile"

        testCase "YNAB-Fehler: Fehler mit Grund, keine Zeile" <| fun () ->
            Persistence.initializeDatabase ()
            let name = uniquePrefix ()
            let port, _ = portAnswering (Error "Rate-Limit")

            let result = createRule port now (newRule name (YnabCategoryId (Guid.NewGuid()))) |> run

            Expect.equal result (Error (RulesError.CategoryLookupFailed "Rate-Limit")) "Grund genannt"
            Expect.isEmpty (rulesNamed name) "keine Zeile"

        testCase "ist die Kategorienliste nicht lesbar, kommt ihr Satz als Grund, keine Zeile" <| fun () ->
            Persistence.initializeDatabase ()
            let name = uniquePrefix ()
            let source =
                { Categories = categoryListSource (fun () -> async { return Error Server.Budgeting.CategoryList.CategoryListUnreadableText })
                  LoadEntries = fun () -> async { return [] } }

            let result = createRule source now (newRule name (YnabCategoryId (Guid.NewGuid()))) |> run

            Expect.equal
                result
                (Error (RulesError.CategoryLookupFailed "Kategorienliste nicht lesbar."))
                "Grund genannt"
            Expect.isEmpty (rulesNamed name) "keine Zeile"

        testCase "eine neue Regel trägt den Namen der Kategorie und ihren Betrag" <| fun () ->
            Persistence.initializeDatabase ()
            let target = YnabCategoryId (Guid.NewGuid())
            let port, _ = portAnswering (Ok [ category target "Drogerie" ])
            let request = { newRule (uniquePrefix ()) target with Amount = Some { Amount = 8.99m; Currency = "EUR" } }

            let created =
                createRule port now request |> run
                |> Result.defaultWith (fun error -> failtest $"Anlegen scheiterte: {error}")

            Expect.equal (created.CategoryName, created.Amount) ("Drogerie", request.Amount) "Antwort"
            Expect.equal ((stored created).CategoryName, (stored created).Amount) ("Drogerie", request.Amount) "gespeichert"

        // categorization-n3sxw: der Schalter „Regel aktiv“ gibt es auch beim Anlegen.
        testCase "eine neu angelegte Regel mit ausgeschaltetem Schalter ist inaktiv" <| fun () ->
            Persistence.initializeDatabase ()
            let target = YnabCategoryId (Guid.NewGuid())
            let port, _ = portAnswering (Ok [ category target "Drogerie" ])

            let created =
                createRule port now { newRule (uniquePrefix ()) target with Enabled = false } |> run
                |> Result.defaultWith (fun error -> failtest $"Anlegen scheiterte: {error}")

            Expect.isFalse created.Enabled "Antwort"
            Expect.isFalse (stored created).Enabled "gespeichert"

        testCase "ein leerer Payee-Override wird abgelehnt" <| fun () ->
            let port, calls = neverCalledPort ()
            let request =
                { newRule (uniquePrefix ()) (YnabCategoryId (Guid.NewGuid())) with PayeeOverride = Some "  " }

            let result = createRule port now request |> run

            Expect.equal result (Error (RulesError.ValidationFailed [ "Payee-Override darf nicht leer sein" ])) "Fehler"
            Expect.equal calls.Value 0 "YNAB nicht gefragt"

        testCase "ein nicht übersetzbares Muster wird vor YNAB abgelehnt" <| fun () ->
            let port, calls = neverCalledPort ()
            let request =
                { newRule (uniquePrefix ()) (YnabCategoryId (Guid.NewGuid())) with
                    Pattern = "("
                    PatternType = Regex }

            match createRule port now request |> run with
            | Error (RulesError.InvalidPattern ("(", _)) -> ()
            | other -> failtest $"Erwartet InvalidPattern, war {other}"
            Expect.equal calls.Value 0 "YNAB nicht gefragt"
    ]

[<Tests>]
let restoreTests =
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb <| testList "Gelöschte Regel wiederherstellen" [
        // categorization-n3sxw, categorization-a008q: „Rückgängig“ bringt die Regel mit allen Feldern zurück, und der Vorrang
        // ihrer Paare gilt wieder.
        testCase "die gelöschte Regel kommt mit Betrag, Payee-Override und inaktiv zurück, ihr Vorrang gilt wieder" <| fun () ->
            Persistence.initializeDatabase ()
            let prefix = uniquePrefix ()
            let other = insert (savedRule $"{prefix} A" None)
            let deleted =
                insert { savedRule $"{prefix} B" (Some "Ein Payee") with
                           Enabled = false; PatternType = Exact; TargetField = Memo; Amount = Some { Amount = 8.99m; Currency = "EUR" } }
            let precedence = { Winner = deleted.Id; Loser = other.Id }
            let precedenceStands () = Persistence.Rules.getPrecedences () |> run |> List.contains precedence
            setPrecedence (deleted.Id, [ other.Id ]) |> run |> ignore
            let before = stored deleted
            Persistence.Rules.deleteRule deleted.Id |> run
            Expect.isFalse (precedenceStands ()) "ohne die Regel gilt der Vorrang nicht"

            let result = restoreRule { Rule = before } |> run

            match result with
            | Ok all -> Expect.equal (all |> List.filter (fun rule -> rule.Name.StartsWith prefix)) (rulesNamed prefix) "die Antwort nennt beide Regeln"
            | Error error -> failtest $"Wiederherstellen scheiterte: {error}"
            Expect.equal (stored deleted) before "alle Felder"
            Expect.isTrue (precedenceStands ()) "der Vorrang gilt wieder"

        testCase "eine ungültige Regel wird abgelehnt, keine Zeile" <| fun () ->
            let prefix = uniquePrefix ()
            let broken = { savedRule $"{prefix} kaputt" None with Pattern = "("; PatternType = Regex }

            match restoreRule { Rule = broken } |> run with
            | Error (RulesError.InvalidPattern ("(", _)) -> ()
            | other -> failtest $"Erwartet InvalidPattern, war {other}"
            Expect.isEmpty (rulesNamed prefix) "keine neue Zeile"

        testCase "eine Regel, die es noch gibt, wird nicht doppelt angelegt" <| fun () ->
            Persistence.initializeDatabase ()
            let prefix = uniquePrefix ()
            let rule = insert (savedRule prefix None)

            match restoreRule { Rule = rule } |> run with
            | Error (RulesError.DatabaseError ("restore_rule", _)) -> ()
            | other -> failtest $"Erwartet DatabaseError, war {other}"
            Expect.equal (rulesNamed prefix |> List.length) 1 "einmal"
    ]

/// Führt `work` aus, während die Datenbank jeden neuen Vorrang mit der Regel `rule` abbricht. Andere Regeln merken davon nichts.
let private whilePrecedenceBroken (RuleId rule) (secret: string) (work: unit -> 'a) : 'a =
    let execute (sql: string) = Dapper.SqlMapper.Execute(Persistence.getConnection (), sql) |> ignore
    execute
        $"CREATE TRIGGER precedence_broken BEFORE INSERT ON rule_precedence WHEN '{rule}' IN (NEW.winner_rule_id, NEW.loser_rule_id) BEGIN SELECT RAISE(ABORT, '{secret}'); END"
    try work () finally execute "DROP TRIGGER precedence_broken"

/// Eine gezählte Buchung für die Suche nach Konflikten.
let private checkEntry (day: int) (payee: string) : Ledger.Domain.RuleCheckEntry =
    { Day = DateTime(2026, 12, day); Payee = Some payee; Memo = None; Amount = { Amount = -10m; Currency = "EUR" } }

/// Ein eigener Händler je Fall, damit keine Regel eines anderen Tests auf seine Buchungen passt.
let private conflictSetup () =
    let shop = $"Laden {Guid.NewGuid():N}"
    let garden = YnabCategoryId (Guid.NewGuid())
    let sources, _ = portAnswering (Ok [ category garden "Garten" ])
    let existing = insert { savedRule (uniquePrefix ()) None with Pattern = shop }
    let request = { newRule (uniquePrefix ()) garden with Pattern = $"{shop} Nord" }
    existing, request, { sources with LoadEntries = fun () -> async { return [ checkEntry 3 $"{shop} Nord"; checkEntry 12 $"{shop} Nord 2"; checkEntry 20 shop ] } }

[<Tests>]
let conflictTests =
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb <| testList "Konflikt beim Speichern (ADR 0128)" [
        let collisionWith (existing: Rule) payee day : RuleCollision =
            { RuleId = existing.Id; RuleName = existing.Name; CategoryId = existing.CategoryId; CategoryName = existing.CategoryName
              SharedEntries = 2; LatestPayee = Some payee; LatestDate = DateTime(2026, 12, day) }
        let precedencesOf (rule: RuleId) =
            Persistence.Rules.getPrecedences () |> run |> List.filter (fun p -> p.Winner = rule || p.Loser = rule)

        testCase "ohne Antwort speichert Anlegen nichts und nennt die andere Regel mit der jüngsten gemeinsamen Buchung" <| fun () ->
            let existing, request, sources = conflictSetup ()

            let result = createRule sources now request |> run

            Expect.equal result (Error (RulesError.PrecedenceUndecided [ collisionWith existing $"{request.Pattern} 2" 12 ])) "Konflikt"
            Expect.isEmpty (rulesNamed request.Name) "keine Regel"

        testCase "mit Antwort stehen Regel und Vorrang da, in der beantworteten Richtung" <| fun () ->
            for outcome in [ PrecedenceOutcome.Wins; PrecedenceOutcome.Loses ] do
                let existing, request, sources = conflictSetup ()
                match createRule sources now { request with Precedence = [ { Against = existing.Id; Outcome = outcome } ] } |> run with
                | Error error -> failtest $"{error}"
                | Ok created ->
                    let expected =
                        if outcome = PrecedenceOutcome.Wins then { Winner = created.Id; Loser = existing.Id }
                        else { Winner = existing.Id; Loser = created.Id }
                    Expect.equal (precedencesOf created.Id) [ expected ] $"%A{outcome}"
                    Expect.equal (stored created).Id created.Id "Regel gespeichert"

        testCase "scheitert der Vorrang, steht auch die Regel nicht da" <| fun () ->
            let existing, request, sources = conflictSetup ()
            let result, _ =
                Tests.ServerLog.capture (fun () ->
                    whilePrecedenceBroken existing.Id "kaputt" (fun () ->
                        createRule sources now { request with Precedence = [ { Against = existing.Id; Outcome = PrecedenceOutcome.Wins } ] } |> run))
            Expect.equal result (Error (RulesError.DatabaseError ("create_rule", storageFailedText))) "Fehler"
            Expect.isEmpty (rulesNamed request.Name) "keine Regel"

        testCase "von zwei Konflikten bleibt der unbeantwortete offen, gespeichert wird erst mit beiden Antworten" <| fun () ->
            let existing, request, sources = conflictSetup ()
            let second = insert { savedRule (uniquePrefix ()) None with Pattern = request.Pattern }
            let wins (rule: Rule) = { Against = rule.Id; Outcome = PrecedenceOutcome.Wins }
            for label, answers, stillOpen in
                [ "ohne Antwort", [], [ existing.Id; second.Id ]
                  "nur die erste", [ wins existing ], [ second.Id ]
                  "nur die zweite", [ wins second ], [ existing.Id ] ] do
                match createRule sources now { request with Precedence = answers } |> run with
                | Error (RulesError.PrecedenceUndecided collisions) ->
                    Expect.equal (collisions |> List.map (fun c -> c.RuleId) |> Set.ofList) (Set.ofList stillOpen) label
                | other -> failtest $"{label}: Konflikt erwartet, war {other}"
            Expect.isEmpty (rulesNamed request.Name) "nichts gespeichert"
            Expect.isOk (createRule sources now { request with Precedence = [ wins existing; wins second ] } |> run) "beide beantwortet"

        testCase "eine Regel auf das Memo kollidiert über das Memo der Buchung" <| fun () ->
            let existing, request, sources = conflictSetup ()
            let reference = $"Beleg {Guid.NewGuid():N}"
            let withMemo = { checkEntry 9 existing.Pattern with Memo = Some reference }
            let onMemo = { request with Pattern = reference; TargetField = Memo }
            match createRule { sources with LoadEntries = fun () -> async { return [ withMemo ] } } now onMemo |> run with
            | Error (RulesError.PrecedenceUndecided [ collision ]) -> Expect.equal collision.RuleId existing.Id "gegen die Regel auf den Laden"
            | other -> failtest $"Konflikt erwartet, war {other}"

        testCase "eine inaktive neue Regel fragt nicht" <| fun () ->
            let _, request, sources = conflictSetup ()
            Expect.isOk (createRule sources now { request with Enabled = false } |> run) "inaktiv"

        testCase "Ändern fragt bei Muster, Art, Suchen in, Betrag, Kategorie und wieder aktiv, sonst nicht" <| fun () ->
            let existing, request, sources = conflictSetup ()
            // Eine Regel, die schon kollidiert (etwa durch eine spätere Buchung): gespeichert ohne Frage.
            let insertColliding (enabled: bool) =
                insert
                    { savedRule (uniquePrefix ()) None with
                        Pattern = request.Pattern; CategoryId = request.CategoryId; Enabled = enabled; TargetField = Payee }
            let isAsked (rule: Rule) change =
                match changeRule sources now (change (unchangedApart rule.Id)) |> run with
                | Error (RulesError.PrecedenceUndecided [ collision ]) when collision.RuleId = existing.Id -> true
                | Ok _ -> false
                | other -> failtest $"{other}"
            for label, change, asked in
                [ "Muster", (fun (c: RuleChange) -> { c with Pattern = Some (request.Pattern.ToUpperInvariant()) }), true
                  "Art", (fun c -> { c with PatternType = Some PatternType.Regex }), true
                  "Suchen in", (fun c -> { c with TargetField = Some Combined }), true
                  "Betrag", (fun c -> { c with Amount = RuleAmountChange.Set { Amount = 10m; Currency = "EUR" } }), true
                  "Name", (fun c -> { c with Name = Some (uniquePrefix ()) }), false
                  "Payee-Override", (fun c -> { c with PayeeOverride = PayeeOverrideChange.Set "Laden" }), false
                  "ausschalten", (fun c -> { c with Enabled = Some false }), false
                  "unverändert mitgeschickt", (fun c -> { c with Pattern = Some request.Pattern; Enabled = Some true }), false ] do
                let rule = insertColliding true |> stored
                Expect.equal (isAsked rule change) asked label
                if asked then Expect.equal (stored rule) rule $"{label}: nichts gespeichert"
                Persistence.Rules.deleteRule rule.Id |> run
            let off = insertColliding false
            Expect.isTrue (isAsked off (fun c -> { c with Enabled = Some true })) "wieder aktiv"
            Persistence.Rules.deleteRule off.Id |> run
            let sameCategory = insert { savedRule (uniquePrefix ()) None with Pattern = request.Pattern; CategoryId = existing.CategoryId }
            Expect.isTrue (isAsked sameCategory (fun c -> { c with CategoryId = Some request.CategoryId })) "Kategorie"

        testCase "eine Antwort beim Ändern dreht den gespeicherten Vorrang um, danach fragt BB nicht mehr" <| fun () ->
            let existing, request, sources = conflictSetup ()
            let rule = insert { savedRule (uniquePrefix ()) None with Pattern = request.Pattern; CategoryId = request.CategoryId }
            setPrecedence (existing.Id, [ rule.Id ]) |> run |> ignore
            let change = { unchangedApart rule.Id with Pattern = Some (request.Pattern.ToLowerInvariant()) }
            Expect.isOk (changeRule sources now change |> run) "der gespeicherte Vorrang reicht"

            let flipped = { unchangedApart rule.Id with Precedence = [ { Against = existing.Id; Outcome = PrecedenceOutcome.Wins } ] }
            Expect.isOk (changeRule sources now flipped |> run) "umgekehrt"
            Expect.equal (precedencesOf rule.Id) [ { Winner = rule.Id; Loser = existing.Id } ] "nur eine Richtung"

        testCase "der Betrag wird ausdrücklich behalten, gesetzt oder entfernt" <| fun () ->
            let _, _, sources = conflictSetup ()
            let rule = insert { savedRule (uniquePrefix ()) None with Pattern = $"{Guid.NewGuid():N}" }
            let amount value : Money = { Amount = value; Currency = "EUR" }
            for change, expected in
                [ RuleAmountChange.Set (amount 8.99m), Some (amount 8.99m)
                  RuleAmountChange.Keep, Some (amount 8.99m)
                  RuleAmountChange.Remove, None ] do
                changeRule sources now { unchangedApart rule.Id with Amount = change } |> run |> ignore
                Expect.equal (stored rule).Amount expected $"%A{change}"
    ]

[<Tests>]
let setPrecedenceTests =
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb <| testList "Vorrang setzen und zurücknehmen" [
        let three () =
            let rule () = (insert (savedRule (uniquePrefix ()) None)).Id
            rule (), rule (), rule ()
        let between (ids: RuleId list) =
            Persistence.Rules.getPrecedences () |> run
            |> List.filter (fun p -> List.contains p.Winner ids && List.contains p.Loser ids)
            |> Set.ofList

        testCase "Setzen dreht eine Gegenrichtung um, Zurücknehmen stellt den Stand davor wieder her" <| fun () ->
            let a, b, c = three ()
            Expect.equal (setPrecedence (b, [ a ]) |> run) (Ok []) "vorher galt nichts"
            let before = between [ a; b; c ]

            let previous = setPrecedence (a, [ b; c ]) |> run

            Expect.equal previous (Ok [ { Winner = b; Loser = a } ]) "was davor galt"
            Expect.equal (between [ a; b; c ]) (Set.ofList [ { Winner = a; Loser = b }; { Winner = a; Loser = c } ]) "nie beide Richtungen"
            Expect.equal (undoPrecedence { Winner = a; Losers = [ b; c ]; Previous = [ { Winner = b; Loser = a } ] } |> run) (Ok ()) "zurück"
            Expect.equal (between [ a; b; c ]) before "wie davor"

        testCase "gilt ein Teil schon, nennt die Antwort ihn, und Zurücknehmen lässt ihn stehen" <| fun () ->
            let a, b, c = three ()
            let older = { Winner = a; Loser = b }
            setPrecedence (a, [ b ]) |> run |> ignore

            Expect.equal (setPrecedence (a, [ b; c ]) |> run) (Ok [ older ]) "was davor galt"
            Expect.isOk (undoPrecedence { Winner = a; Losers = [ b; c ]; Previous = [ older ] } |> run) "zurück"
            Expect.equal (between [ a; b; c ]) (Set.ofList [ older ]) "die ältere Entscheidung bleibt"

        testCase "ein Vorrang gilt nur, solange es beide Regeln gibt" <| fun () ->
            for pick in [ fst; snd ] do
                let a, b, _ = three ()
                setPrecedence (a, [ b ]) |> run |> ignore
                Persistence.Rules.deleteRule (pick (a, b)) |> run
                Expect.isEmpty (between [ a; b ]) "eine fehlt"

        testCase "eine unbekannte Regel, eine leere Liste und ein Sieg gegen sich selbst werden abgelehnt" <| fun () ->
            let a, b, _ = three ()
            let missing = Guid.NewGuid()
            Expect.equal (setPrecedence (RuleId missing, [ a ]) |> run) (Error (RulesError.RuleNotFound missing)) "unbekannter Gewinner"
            Expect.equal (setPrecedence (a, [ b; RuleId missing ]) |> run) (Error (RulesError.RuleNotFound missing)) "unbekannt"
            Expect.equal
                (setPrecedence (a, []) |> run)
                (Error (RulesError.ValidationFailed [ "Es fehlt die Regel, gegen die der Vorrang gilt" ]))
                "leer"
            Expect.equal
                (setPrecedence (a, [ a ]) |> run)
                (Error (RulesError.ValidationFailed [ "Eine Regel kann nicht gegen sich selbst gewinnen" ]))
                "gegen sich selbst"
            Expect.isEmpty (between [ a; b ]) "nichts gespeichert"

        // infrastructure-wk8wp: der Text der SQLite-Ausnahme gehört ins Server-Log, nicht an den Client.
        for operation, call in
            [ "set_precedence", (fun (a, b) -> setPrecedence (a, [ b ]) |> run |> Result.map ignore)
              "undo_precedence", (fun (a, b) ->
                  undoPrecedence { Winner = a; Losers = [ b ]; Previous = [ { Winner = a; Loser = b } ] } |> run) ] do
            testCase $"{operation}: bricht das Schreiben ab, gilt der alte Vorrang weiter und der Client bekommt den festen Satz" <| fun () ->
                let a, b, _ = three ()
                Expect.equal (setPrecedence (b, [ a ]) |> run) (Ok []) "vorher galt nichts"

                let answer, log = Tests.ServerLog.capture (fun () -> whilePrecedenceBroken a "geheimer Text" (fun () -> call (a, b)))

                Expect.equal answer (Error (RulesError.DatabaseError (operation, storageFailedText))) "nur der feste Satz"
                Expect.stringContains log $"[Regeln] {operation} fehlgeschlagen" "Vorgang im Log"
                Expect.stringContains log "geheimer Text" "Text der Ausnahme im Log"
                Expect.equal (between [ a; b ]) (Set.ofList [ { Winner = b; Loser = a } ]) "der alte Vorrang steht noch"
    ]

[<Tests>]
let converterTests =
    let row (patternType: string) (targetField: string) : Persistence.Rules.RuleRow =
        { id = Guid.NewGuid().ToString()
          name = "Regel"
          pattern = "x"
          pattern_type = patternType
          target_field = targetField
          category_id = Guid.NewGuid().ToString()
          category_name = "Kategorie"
          payee_override = None
          amount_milliunits = None
          enabled = 1
          created_at = now.ToString "O"
          updated_at = now.ToString "O" }

    let failsNaming (value: string) (work: unit -> Rule) =
        let thrown = Expect.throwsC (work >> ignore) id
        Expect.stringContains thrown.Message value "Meldung nennt den Wert"

    testList "Regel aus der Datenbank lesen" [
        // Bug: unbekannte Werte wurden still zu Regex bzw. Combined, Buchungen falsch kategorisiert.
        testCase "ein unbekannter pattern_type lässt das Lesen scheitern" <| fun () ->
            failsNaming "Fuzzy" (fun () -> Persistence.Rules.rowToRule (row "Fuzzy" "Payee"))

        testCase "ein unbekanntes target_field lässt das Lesen scheitern" <| fun () ->
            failsNaming "Betrag" (fun () -> Persistence.Rules.rowToRule (row "Regex" "Betrag"))

        testCase "die bekannten Werte laufen durch" <| fun () ->
            for name, patternType in [ "Regex", Regex; "Contains", Contains; "Exact", Exact ] do
                Expect.equal (Persistence.Rules.rowToRule (row name "Payee")).PatternType patternType name
            for name, targetField in [ "Payee", Payee; "Memo", Memo; "Combined", Combined ] do
                Expect.equal (Persistence.Rules.rowToRule (row "Regex" name)).TargetField targetField name
    ]

[<Tests>]
let testRuleTests =
    testList "Regel testen" [
        // Bug: ein ungültiger Regex kam als "kein Treffer" zurück.
        testCase "ein ungültiger Regex ist InvalidPattern" <| fun () ->
            match Server.Api.rulesApi.testRule ("(", Regex, Payee, "(irgendwas") |> run with
            | Error (RulesError.InvalidPattern ("(", _)) -> ()
            | other -> failtest $"Erwartet InvalidPattern, war {other}"

        testCase "Treffer" <| fun () ->
            Expect.equal
                (Server.Api.rulesApi.testRule ("rewe", Contains, Payee, "REWE Markt") |> run)
                (Ok true)
                "trifft"

        testCase "kein Treffer" <| fun () ->
            Expect.equal
                (Server.Api.rulesApi.testRule ("edeka", Contains, Payee, "REWE Markt") |> run)
                (Ok false)
                "trifft nicht"

        // Bug (categorization-sr0zs): `testRule` las den Text roh und meldete für ein aus BB kopiertes Memo „passt nicht“.
        testCase "der Text wird bereinigt wie beim Abruf: ein Leerzeichen, ohne den Zusatz , Ref: …" <| fun () ->
            for text in [ "Beispiel   4711"; "Beispiel 4711, Ref: ERF-1/1" ] do
                Expect.equal (Server.Api.rulesApi.testRule ("Beispiel 4711", Exact, Memo, text) |> run) (Ok true) text
    ]

// categorization-enp54: das Urteil „Greift auf diese Buchung“ im Formular aus einer Buchung. Payee und Memo gehen
// getrennt hinein und werden wie beim Import gelesen; `testRule` setzt beide auf denselben Text und wäre hier falsch.
[<Tests>]
let testRuleOnEntryTests =
    let check (pattern, patternType, field) payee memo : RulePatternCheck =
        { Pattern = pattern; PatternType = patternType; TargetField = field; RuleAmount = None
          Entry = { Payee = payee; Memo = memo; Amount = { Amount = -12m; Currency = "EUR" } } }
    let onEntry rule = Server.Api.rulesApi.testRuleOnEntry (check rule "REWE Markt" "Kartenzahlung Wochenmarkt") |> run
    testList "Regel an einer Buchung testen" [
        testCase "ein Muster nur im Memo greift bei Payee nicht, bei Memo und bei Payee & Memo schon" <| fun () ->
            Expect.equal (onEntry ("wochenmarkt", Contains, Payee)) (Ok false) "Payee"
            Expect.equal (onEntry ("wochenmarkt", Contains, Memo)) (Ok true) "Memo"
            Expect.equal (onEntry ("wochenmarkt", Contains, Combined)) (Ok true) "Payee & Memo"

        testCase "Exakt über den ganzen Payee greift bei Payee, bei Payee & Memo nicht" <| fun () ->
            Expect.equal (onEntry ("rewe markt", Exact, Payee)) (Ok true) "Payee"
            Expect.equal (onEntry ("REWE Markt", Exact, Combined)) (Ok false) "Payee & Memo ist der längere Text"
            Expect.equal (onEntry ("REWE Markt Kartenzahlung Wochenmarkt", Exact, Combined)) (Ok true) "beide, ein Leerzeichen"

        testCase "ein ungültiger Regex ist InvalidPattern, kein greift nicht" <| fun () ->
            match onEntry ("(", Regex, Payee) with
            | Error (RulesError.InvalidPattern ("(", _)) -> ()
            | other -> failtest $"Erwartet InvalidPattern, war {other}"

        testCase "ein Memo null gilt als leer" <| fun () ->
            Expect.equal
                (Server.Api.rulesApi.testRuleOnEntry (check ("x", Contains, Memo) "REWE" null) |> run)
                (Ok false)
                "kein Absturz"

        // categorization-a008q (ADR 0128): der Betrag der Regel zählt mit, ohne Vorzeichen.
        testCase "mit Betrag greift das Muster nur bei genau diesem Betrag" <| fun () ->
            for amount, expected in [ 12m, true; 12.01m, false ] do
                let withAmount =
                    { check ("rewe", Contains, Payee) "REWE Markt" "" with RuleAmount = Some { Amount = amount; Currency = "EUR" } }
                Expect.equal (Server.Api.rulesApi.testRuleOnEntry withAmount |> run) (Ok expected) $"{amount}"

        // Keine eigene Textauswahl: das Urteil ist das von `classify` mit genau dieser einen Regel.
        testCase "das Urteil ist das der Engine beim Import" <| fun () ->
            let payee, memo = "REWE Markt", "Kartenzahlung Wochenmarkt"
            let probe : BankTransaction =
                { Id = TransactionId "probe"; BookingDate = DateTime(2026, 12, 1); Amount = { Amount = -12m; Currency = "EUR" }
                  Payee = Some payee; Memo = memo; Reference = "probe"; RawData = "" }
            for pattern in [ "rewe"; "markt"; "rewe markt"; "markt kartenzahlung"; "REWE Markt Kartenzahlung Wochenmarkt"; "^REWE"; "Wochenmarkt$" ] do
                for patternType in [ Contains; Exact; Regex ] do
                    for field in [ Payee; Memo; Combined ] do
                        let rule =
                            { Id = RuleId (Guid.NewGuid()); Name = "Probe"; Pattern = pattern; PatternType = patternType
                              TargetField = field; CategoryId = YnabCategoryId (Guid.NewGuid()); CategoryName = "K"
                              PayeeOverride = None; Amount = None; Enabled = true; CreatedAt = DateTime.UtcNow; UpdatedAt = DateTime.UtcNow }
                        let engine =
                            match compileRuleSet { Rules = [ rule ]; Precedences = [] } with
                            | Ok compiled -> classify compiled probe <> NoRuleMatches
                            | Error reasons -> failtest $"{reasons}"
                        Expect.equal
                            (Server.Api.rulesApi.testRuleOnEntry (check (pattern, patternType, field) payee memo) |> run)
                            (Ok engine)
                            $"{pattern} / %A{patternType} / %A{field}"
    ]

[<Tests>]
let ruleVerdictEndpointTests =
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb <| testList "Endpoint ruleVerdictFor" [
        // ledger-hg5m5, categorization-a008q: der Endpoint liest die gespeicherten Regeln samt Vorrang.
        testCase "das Urteil kommt aus den gespeicherten Regeln und ihrem Vorrang" <| fun () ->
            Persistence.initializeDatabase ()
            let marker = $"hg5m5-{Guid.NewGuid():N}"
            let first = insert { savedRule (uniquePrefix ()) None with Pattern = marker; TargetField = Payee }
            let second = insert { savedRule (uniquePrefix ()) None with Pattern = $"Kiosk {marker}"; TargetField = Payee }
            let verdict () =
                let entry : RuleSubject = { Payee = $"Kiosk {marker}"; Memo = ""; Amount = { Amount = -3m; Currency = "EUR" } }
                Server.Api.rulesApi.ruleVerdictFor (entry, first.CategoryId) |> run
            Expect.equal (verdict ()) RuleVerdict.OfferNewRule "Konflikt: keine Regel gibt die Kategorie"
            Server.Api.rulesApi.setRulePrecedence (first.Id, [ second.Id ]) |> run |> ignore
            Expect.equal (verdict ()) RuleVerdict.AlreadyFits "mit Vorrang"
    ]

[<Tests>]
let errorMessageTests =
    testList "Meldungen zu RulesError" [
        let id = Guid("11111111-2222-3333-4444-555555555555")
        for error, expected in
            [ RulesError.RuleNotFound id, $"Regel nicht gefunden: {id}"
              RulesError.InvalidPattern ("(", "Klammer fehlt"), "Ungültiges Muster '(': Klammer fehlt"
              RulesError.CategoryNotFound id, $"Kategorie nicht gefunden: {id}"
              RulesError.CategoryLookupFailed "Rate-Limit", "Kategorie konnte nicht nachgeschlagen werden: Rate-Limit"
              RulesError.ValidationFailed [ "a"; "b" ], "a; b"
              RulesError.PrecedenceUndecided
                  [ for name, count in [ "Markt", 1; "Kiosk", 4 ] do
                      { RuleId = RuleId id; RuleName = name; CategoryId = YnabCategoryId id; CategoryName = "Lebensmittel"
                        SharedEntries = count; LatestPayee = None; LatestDate = now } ],
              "Noch offen, welche Regel gewinnt: „Markt“ (Lebensmittel) passt auch auf 1 Buchung, „Kiosk“ (Lebensmittel) passt auch auf 4 Buchungen."
              RulesError.DatabaseError ("create_rule", "Die Datenbank ist voll."), "Die Datenbank ist voll." ] do
            testCase expected <| fun () -> Expect.equal (rulesErrorToString error) expected "Meldung"
    ]

/// Führt `work` aus, während die Datenbank jede Änderung `event` an Regeln mit diesem Namensanfang abbricht. Andere
/// Regeln und Tests merken davon nichts.
let private whileBroken (event: string) (row: string) (prefix: string) (secret: string) (work: unit -> 'a) : 'a =
    let execute (sql: string) = Dapper.SqlMapper.Execute(Persistence.getConnection (), sql) |> ignore
    execute $"CREATE TRIGGER rules_broken BEFORE {event} ON rules WHEN {row}.name LIKE '{prefix}%%' BEGIN SELECT RAISE(ABORT, '{secret}'); END"
    try work () finally execute "DROP TRIGGER rules_broken"

[<Tests>]
let databaseFailureTests =
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb <| testList "Scheitert die Datenbank, bekommt der Client nur einen festen Satz" [
        // infrastructure-wk8wp. Bug: Der Text der SQLite-Ausnahme ging an den Client, im Server-Log stand nichts.
        let secret = "geheimer Text der Datenbank"
        let api = Server.Api.rulesApi
        let answerOf (result: RulesResult<'T>) = result |> Result.map ignore
        for operation, event, row, call in
            [ "create_rule", "INSERT", "NEW", (fun (rule: Rule) ->
                  let source, _ = portAnswering (Ok [ category rule.CategoryId "Lebensmittel" ])
                  createRule source now (newRule rule.Name rule.CategoryId) |> run |> answerOf)
              "update_rule", "UPDATE", "OLD", (fun rule ->
                  let source, _ = neverCalledPort ()
                  changeRule source now { unchangedApart rule.Id with Enabled = Some false } |> run |> answerOf)
              "restore_rule", "INSERT", "NEW", (fun rule ->
                  restoreRule { Rule = { rule with Id = RuleId (Guid.NewGuid()) } } |> run |> answerOf)
              "delete_rule", "DELETE", "OLD", (fun rule -> api.deleteRule rule.Id |> run |> answerOf) ] do
            testCase $"{operation}: fester Satz an den Client, die Ausnahme mit Stack im Server-Log" <| fun () ->
                let prefix = uniquePrefix ()
                let rule = insert (savedRule prefix None)
                let before = rulesNamed prefix

                let answer, log = Tests.ServerLog.capture (fun () -> whileBroken event row prefix secret (fun () -> call rule))

                Expect.equal answer (Error (RulesError.DatabaseError (operation, "BB konnte die Regeln nicht speichern. Der Grund steht im Server-Log."))) "nur der feste Satz"
                Expect.stringContains log $"[Regeln] {operation} fehlgeschlagen" "Vorgang im Log"
                Expect.stringContains log secret "Text der Ausnahme im Log"
                Expect.stringContains log "ThrowExceptionForRC" "mit dem Stack bis zu SQLite"
                Expect.equal (rulesNamed prefix) before "die Regel steht unverändert da"
    ]

[<Tests>]
let categoryListTests =
    // Geteilt: die In-Memory-DB (Regeln, BBs Kategorienliste, BBs Zustand der Kategorien). Die DB-Listen laufen
    // nacheinander in dieser Gruppe, parallel zum Rest (`TestGroups.InMemoryDb`). Jeder Fall schreibt seine Zeilen der
    // Liste mit eigenen Ids direkt vor dem Aufruf: ein Spiegel-Lauf eines anderen Tests markiert fremde Zeilen als
    // in YNAB gelöscht.
    testSequencedGroup TestGroups.InMemoryDb <| testList "Regeln: Kategorie aus BBs Kategorienliste (budgeting-h5n8x)" [
        // Belegt zugleich den Anschluss in `Api.rulesApi` (`liveRuleSources` auf der Datenbank der Anwendung): ohne Token
        // in den Einstellungen und ohne YNAB.
        testCase "ohne Token gelingen Anlegen und Ändern mit einer Kategorie der Liste, auch ausgeblendet oder deaktiviert; fremde, gelöschte und Uncategorized werden abgelehnt" <| fun () ->
            Persistence.initializeDatabase ()
            Budgeting.Persistence.initializeBudgetingSchema ()
            // Anlegen und Ändern suchen im Kassenbuch nach gemeinsamen Buchungen (ADR 0128).
            Ledger.Persistence.initializeLedgerSchema ()
            Expect.isNone (Persistence.Settings.getSetting "ynab_token" |> run) "kein Token in der Test-Datenbank"
            let groupId = Guid.NewGuid()
            let normal, hidden, deactivated, deleted, uncategorized, changed =
                Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()
            let listed (position: int) (id: Guid) (name: string) : Server.Budgeting.CategoryList.ListedCategory =
                { Id = YnabCategoryId id
                  GroupId = Some groupId
                  Name = name
                  Kind = Server.Budgeting.CategoryList.Normal
                  Position = position
                  HiddenInYnab = false
                  DeletedInYnab = false }
            do
                use conn = Persistence.getConnection ()
                Server.Budgeting.CategoryList.upsertOn
                    conn
                    ([ { Id = groupId; Name = "Gruppe erfunden"; Position = 0; HiddenInYnab = false; DeletedInYnab = false } ],
                     [ listed 0 normal "Lebensmittel erfunden"
                       { listed 1 hidden "Ausgeblendet erfunden" with HiddenInYnab = true }
                       listed 2 deactivated "Deaktiviert erfunden"
                       { listed 3 deleted "Gelöscht erfunden" with DeletedInYnab = true }
                       { listed 4 uncategorized "Uncategorized" with Kind = Server.Budgeting.CategoryList.Uncategorized }
                       listed 5 changed "Drogerie erfunden" ])
                Budgeting.Persistence.setCategoryActiveOn conn deactivated false now
            let create (categoryId: Guid) =
                // Ein eigenes Muster: die Buchungen anderer Tests in der geteilten DB ergäben sonst Konflikte.
                Server.Api.rulesApi.createRule { newRule (uniquePrefix ()) (YnabCategoryId categoryId) with Pattern = $"{Guid.NewGuid():N}" } |> run

            for categoryId, name in [ normal, "Lebensmittel erfunden"; hidden, "Ausgeblendet erfunden"; deactivated, "Deaktiviert erfunden" ] do
                match create categoryId with
                | Ok rule -> Expect.equal rule.CategoryName name $"angelegt mit dem Namen aus der Liste: {name}"
                | Error error -> failtest $"{name}: {error}"
            for categoryId in [ Guid.NewGuid(); deleted; uncategorized ] do
                Expect.equal (create categoryId) (Error (RulesError.CategoryNotFound categoryId)) "abgelehnt wie heute"

            let rule = insert { savedRule (uniquePrefix ()) None with Pattern = $"{Guid.NewGuid():N}" }
            let changedRule =
                Server.Api.rulesApi.updateRule { unchangedApart rule.Id with CategoryId = Some (YnabCategoryId changed) } |> run
            Expect.equal (changedRule |> Result.map (fun r -> r.CategoryName)) (Ok "Drogerie erfunden") "geändert mit dem Namen aus der Liste"
            Expect.equal
                (Server.Api.rulesApi.updateRule { unchangedApart rule.Id with CategoryId = Some (YnabCategoryId deleted) } |> run)
                (Error (RulesError.CategoryNotFound deleted))
                "Ändern auf eine gelöschte abgelehnt"
    ]
