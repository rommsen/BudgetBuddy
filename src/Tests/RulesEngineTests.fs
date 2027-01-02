module Tests.RulesEngineTests

open System
open Expecto
open Shared.Domain
open Server.RulesEngine

// ============================================
// Test Data Helpers
// ============================================

let createRule
    (id: Guid)
    (name: string)
    (pattern: string)
    (patternType: PatternType)
    (targetField: TargetField)
    (categoryId: Guid)
    (enabled: bool)
    : Rule =
    {
        Id = RuleId id
        Name = name
        Pattern = pattern
        PatternType = patternType
        TargetField = targetField
        CategoryId = YnabCategoryId categoryId
        CategoryName = "Test Category"
        PayeeOverride = None
        Amount = None
        Enabled = enabled
        CreatedAt = DateTime.UtcNow
        UpdatedAt = DateTime.UtcNow
    }

let createTransaction
    (id: string)
    (payee: string option)
    (memo: string)
    (amount: decimal)
    : BankTransaction =
    {
        Id = TransactionId id
        BookingDate = DateTime.UtcNow
        Amount = { Amount = amount; Currency = "EUR" }
        Payee = payee
        Memo = memo
        Reference = "REF123"
        RawData = "{}"
    }

let private rulesOnly (rules: Rule list) : RuleSet = { Rules = rules; Precedences = [] }

/// Die Entscheidung der Regeln über einen Umsatz, mit gespeichertem Vorrang.
let private decisionWith (precedences: RulePrecedence list) (rules: Rule list) (transaction: BankTransaction) : RuleDecision =
    match compileRuleSet { Rules = rules; Precedences = precedences } with
    | Ok compiled -> classify compiled transaction
    | Error errors -> failtest $"Regeln übersetzen: {errors}"

let private decision = decisionWith []

// ============================================
// Pattern Compilation Tests
// ============================================

[<Tests>]
let patternCompilationTests =
    testList "Pattern Compilation Tests" [
        testCase "Exact pattern compiles with anchors and escaping" <| fun () ->
            let rule = createRule (Guid.NewGuid()) "Exact Rule" "Test.Pattern" Exact Payee (Guid.NewGuid()) true
            let result = compileRule rule

            match result with
            | Ok compiled ->
                // Test that exact pattern matches only exact string
                Expect.isTrue (compiled.Regex.IsMatch("Test.Pattern")) "Should match exact string"
                Expect.isFalse (compiled.Regex.IsMatch("Test Pattern")) "Should not match different string"
                Expect.isFalse (compiled.Regex.IsMatch("Test.Pattern Extra")) "Should not match with extra text"
            | Error e ->
                failtest $"Should compile successfully: {e}"

        testCase "Contains pattern compiles with escaping" <| fun () ->
            let rule = createRule (Guid.NewGuid()) "Contains Rule" "REWE" Contains Memo (Guid.NewGuid()) true
            let result = compileRule rule

            match result with
            | Ok compiled ->
                Expect.isTrue (compiled.Regex.IsMatch("REWE Supermarkt")) "Should match when pattern is contained"
                Expect.isTrue (compiled.Regex.IsMatch("Shopping at REWE")) "Should match in middle"
                Expect.isFalse (compiled.Regex.IsMatch("EDEKA")) "Should not match different text"
            | Error e ->
                failtest $"Should compile successfully: {e}"

        testCase "Regex pattern compiles as-is" <| fun () ->
            let rule = createRule (Guid.NewGuid()) "Regex Rule" @"REWE\s+\d+" Regex Memo (Guid.NewGuid()) true
            let result = compileRule rule

            match result with
            | Ok compiled ->
                Expect.isTrue (compiled.Regex.IsMatch("REWE 123")) "Should match valid regex pattern"
                Expect.isTrue (compiled.Regex.IsMatch("REWE   456")) "Should match multiple spaces"
                Expect.isFalse (compiled.Regex.IsMatch("REWE")) "Should not match without digits"
            | Error e ->
                failtest $"Should compile successfully: {e}"

        testCase "Invalid regex pattern returns error" <| fun () ->
            let rule = createRule (Guid.NewGuid()) "Invalid Rule" @"[invalid(regex" Regex Memo (Guid.NewGuid()) true
            let result = compileRule rule

            match result with
            | Ok _ -> failtest "Should fail to compile invalid regex"
            | Error e ->
                Expect.stringContains e "lässt sich nicht übersetzen" "Error should mention compilation failure"

        testCase "Pattern matching is case-insensitive" <| fun () ->
            let rule = createRule (Guid.NewGuid()) "Case Rule" "amazon" Contains Memo (Guid.NewGuid()) true
            let result = compileRule rule

            match result with
            | Ok compiled ->
                Expect.isTrue (compiled.Regex.IsMatch("AMAZON")) "Should match uppercase"
                Expect.isTrue (compiled.Regex.IsMatch("Amazon")) "Should match mixed case"
                Expect.isTrue (compiled.Regex.IsMatch("amazon")) "Should match lowercase"
            | Error e ->
                failtest $"Should compile successfully: {e}"

        testCase "compileRules collects all errors" <| fun () ->
            let rules = [
                createRule (Guid.NewGuid()) "Valid" "REWE" Contains Memo (Guid.NewGuid()) true
                createRule (Guid.NewGuid()) "Invalid1" "[invalid" Regex Memo (Guid.NewGuid()) true
                createRule (Guid.NewGuid()) "Invalid2" "(unclosed" Regex Memo (Guid.NewGuid()) true
            ]

            let result = compileRules rules

            match result with
            | Ok _ -> failtest "Should fail when any rule fails to compile"
            | Error errors ->
                Expect.equal errors.Length 2 "Should have 2 errors"
                Expect.all errors (fun e -> e.Contains("lässt sich nicht übersetzen")) "All errors should be compilation errors"

        testCase "compileRules succeeds with all valid rules" <| fun () ->
            let rules = [
                createRule (Guid.NewGuid()) "Rule1" "REWE" Contains Memo (Guid.NewGuid()) true
                createRule (Guid.NewGuid()) "Rule2" "EDEKA" Contains Memo (Guid.NewGuid()) true
                createRule (Guid.NewGuid()) "Rule3" "Amazon" Exact Payee (Guid.NewGuid()) true
            ]

            let result = compileRules rules

            match result with
            | Ok compiled ->
                Expect.equal compiled.Length 3 "Should compile all rules"
            | Error e ->
                let errors = String.concat ", " e
                failtest $"Should compile all valid rules: {errors}"
    ]

// ============================================
// Transaction Classification Tests
// ============================================

[<Tests>]
let classificationTests =
    testList "Regeln auf einen Umsatz anwenden" [
        testCase "eine Regel trifft je nach „Suchen in“ Payee, Memo oder beides" <| fun () ->
            let rule field = createRule (Guid.NewGuid()) "Regel" "Markt" Contains field (Guid.NewGuid()) true
            let inPayee = createTransaction "TX1" (Some "Markt Nord") "Einkauf" -50.0m
            let inMemo = createTransaction "TX2" (Some "Laden") "Markt am Samstag" -50.0m
            for field, transaction, hits in
                [ Payee, inPayee, true; Payee, inMemo, false
                  Memo, inPayee, false; Memo, inMemo, true
                  Combined, inPayee, true; Combined, inMemo, true ] do
                let rule = rule field
                Expect.equal (decision [ rule ] transaction) (if hits then DecidedBy rule else NoRuleMatches) $"%A{field}, {transaction.Memo}"

        testCase "ohne Regel, ohne Treffer oder mit ausgeschalteter Regel trifft keine" <| fun () ->
            let transaction = createTransaction "TX1" (Some "Laden") "Markt" -50.0m
            let other = createRule (Guid.NewGuid()) "Andere" "Kiosk" Contains Memo (Guid.NewGuid()) true
            let disabled = createRule (Guid.NewGuid()) "Aus" "Markt" Contains Memo (Guid.NewGuid()) false
            for rules in [ []; [ other ]; [ disabled ] ] do
                Expect.equal (decision rules transaction) NoRuleMatches $"%A{rules |> List.map (fun r -> r.Name)}"
    ]

// ============================================
// Vorrang und Betrag (categorization-a008q, ADR 0128)
// ============================================

let private euro (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

/// Eine aktive „Enthält“-Regel auf den Payee. `age` in Tagen: die größere Zahl ist die ältere Regel.
let private payeeRule (name: string) (pattern: string) (category: Guid) (age: int) : Rule =
    { createRule (Guid.NewGuid()) name pattern Contains Payee category true with CreatedAt = DateTime(2026, 6, 1).AddDays(-float age) }

let private wins (winner: Rule) (loser: Rule) : RulePrecedence = { Winner = winner.Id; Loser = loser.Id }

let private conflictIds (decision: RuleDecision) : Set<RuleId> =
    match decision with
    | Conflict rules -> rules |> List.map (fun rule -> rule.Id) |> Set.ofList
    | other -> failtest $"Konflikt erwartet: %A{other}"

[<Tests>]
let precedenceTests =
    let garden, food, drugs = Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()
    let baumarkt = payeeRule "Baumarkt" "baumarkt" garden 1
    let markt = payeeRule "Markt" "markt" food 2
    let nord = payeeRule "Nord" "nord" drugs 3
    let booking = createTransaction "TX" (Some "Baumarkt Nord") "Einkauf" -37.90m
    let idsOf (rules: Rule list) = rules |> List.map (fun rule -> rule.Id) |> Set.ofList

    testList "Vorrang und Betrag" [
        testCase "zwei Regeln mit verschiedenen Kategorien ohne Vorrang sind ein Konflikt, in jeder Reihenfolge" <| fun () ->
            for rules in [ [ baumarkt; markt ]; [ markt; baumarkt ] ] do
                Expect.equal (decision rules booking |> conflictIds) (idsOf rules) "beide"

        testCase "der gespeicherte Vorrang entscheidet, umgekehrt umgekehrt" <| fun () ->
            Expect.equal (decisionWith [ wins baumarkt markt ] [ markt; baumarkt ] booking) (DecidedBy baumarkt) "Baumarkt"
            Expect.equal (decisionWith [ wins markt baumarkt ] [ markt; baumarkt ] booking) (DecidedBy markt) "Markt"

        testCase "von drei passenden Regeln gewinnt die, die beide anderen schlägt" <| fun () ->
            let rules = [ baumarkt; markt; nord ]
            let twoWins = [ wins baumarkt markt; wins baumarkt nord ]
            Expect.equal (decisionWith twoWins rules booking) (DecidedBy baumarkt) "schlägt beide"
            Expect.equal (decisionWith [ wins baumarkt markt ] rules booking |> conflictIds) (idsOf rules) "nur eine geschlagen"

        testCase "schlagen sich drei Regeln im Kreis, ist es ein Konflikt mit allen dreien" <| fun () ->
            let rules = [ baumarkt; markt; nord ]
            let circle = [ wins baumarkt markt; wins markt nord; wins nord baumarkt ]
            Expect.equal (decisionWith circle rules booking |> conflictIds) (idsOf rules) "alle drei"

        testCase "gleiche Kategorie ist kein Konflikt, es gewinnt die mit Betrag, dann die ältere" <| fun () ->
            let older, younger = payeeRule "Alt" "markt" food 9, payeeRule "Neu" "nord" food 1
            Expect.equal (decision [ younger; older ] booking) (DecidedBy older) "die ältere"
            let withAmount = { younger with Amount = Some (euro 37.90m) }
            Expect.equal (decision [ older; withAmount ] booking) (DecidedBy withAmount) "die mit Betrag"

        testCase "eine inaktive Regel nimmt nicht teil, auch nicht mit Vorrang" <| fun () ->
            let off = { baumarkt with Enabled = false }
            Expect.equal (decisionWith [ wins off markt ] [ off; markt ] booking) (DecidedBy markt) "nur Markt"

        testCase "bei gleichem Muster schlägt die Regel mit Betrag die ohne, auch gegen einen gespeicherten Vorrang" <| fun () ->
            let spiele = payeeRule "Appshop" "appshop  zahlung" garden 5
            let video = { payeeRule "Videoabo" "Appshop Zahlung" food 1 with Amount = Some (euro 8.99m) }
            let paid amount = createTransaction "TX" (Some "APPSHOP ZAHLUNG") "" amount
            for precedences in [ []; [ wins spiele video ] ] do
                Expect.equal (decisionWith precedences [ spiele; video ] (paid -8.99m)) (DecidedBy video) "8,99 €"
                Expect.equal (decisionWith precedences [ spiele; video ] (paid -9.99m)) (DecidedBy spiele) "9,99 €"

        testCase "eine vom Betrag geschlagene Regel gewinnt auch nicht über den Vorrang gegen eine dritte" <| fun () ->
            let withAmount = { payeeRule "Mit Betrag" "markt" drugs 1 with Amount = Some (euro 37.90m) }
            let rules = [ markt; withAmount; baumarkt ]
            let precedences = [ wins markt withAmount; wins markt baumarkt ]
            Expect.equal (decisionWith precedences rules booking |> conflictIds) (idsOf rules) "keine schlägt jede andere"

        testCase "ein anderes Muster, eine andere Art oder ein anderes „Suchen in“ entscheidet der Betrag nicht" <| fun () ->
            let withAmount = { payeeRule "Mit Betrag" "markt" food 1 with Amount = Some (euro 37.90m) }
            for other in
                [ payeeRule "Anderer Text" "baumarkt" garden 2
                  { payeeRule "Andere Art" "markt" garden 2 with PatternType = PatternType.Regex }
                  { payeeRule "Anderes Feld" "markt" garden 2 with TargetField = Combined } ] do
                Expect.equal (decision [ withAmount; other ] booking |> conflictIds) (idsOf [ withAmount; other ]) other.Name

        testCase "der Betrag gilt auf den Cent und ohne Vorzeichen" <| fun () ->
            let video = { payeeRule "Videoabo" "appshop" food 1 with Amount = Some (euro 8.99m) }
            for amount, hits in [ -8.99m, true; 8.99m, true; -8.990m, true; -8.98m, false; -9.00m, false ] do
                let expected = if hits then DecidedBy video else NoRuleMatches
                Expect.equal (decision [ video ] (createTransaction "TX" (Some "Appshop") "" amount)) expected $"{amount}"

        testCase "beim Abruf bleibt ein Konflikt ohne Kategorie, ohne Regel und ohne Spur" <| fun () ->
            match classifyTransactions DateTime.UtcNow (rulesOnly [ baumarkt; markt ]) [ booking ] with
            | Ok [ result ] ->
                Expect.equal (result.Status, result.CategoryId, result.MatchedRuleId, result.PayeeOverride) (Pending, None, None, None) "ohne Kategorie"
                Expect.isEmpty result.ReviewSteps "keine Spur"
            | other -> failtest $"ein Umsatz erwartet: %A{other}"
    ]

[<Tests>]
let undecidedCollisionTests =
    let garden, food = Guid.NewGuid(), Guid.NewGuid()
    let baumarkt = payeeRule "Baumarkt" "baumarkt" garden 1
    let markt = payeeRule "Markt" "markt" food 2
    let on (day: int) (payee: string) = { createTransaction "TX" (Some payee) "" -10m with BookingDate = DateTime(2026, 12, day) }
    let bookings = [ on 3 "Baumarkt Süd"; on 12 "Baumarkt Nord"; on 20 "Wochenmarkt"; on 7 "Baumarkt West" ]
    let collisions precedences others (rule: Rule) =
        match compileRule rule, compileRules others with
        | Ok rule, Ok others -> undecidedCollisions (precedenceSet precedences) others (bookings |> List.map ruleProbeOf) rule
        | _ -> failtest "Regeln übersetzen"

    testList "Offene Konflikte beim Speichern" [
        testCase "je Paar Name, Kategorie, Zahl der gemeinsamen Buchungen, Payee und Tag der jüngsten" <| fun () ->
            Expect.equal
                (collisions [] [ markt ] baumarkt)
                [ { RuleId = markt.Id; RuleName = "Markt"; CategoryId = markt.CategoryId; CategoryName = markt.CategoryName
                    SharedEntries = 3; LatestPayee = Some "Baumarkt Nord"; LatestDate = DateTime(2026, 12, 12) } ]
                "Markt"

        testCase "kein Konflikt bei gleicher Kategorie, inaktiver Regel, gespeichertem Vorrang, gleichem Muster mit Betrag oder ohne gemeinsame Buchung" <| fun () ->
            let withAmount = { payeeRule "Mit Betrag" "BAUMARKT" food 1 with Amount = Some (euro 10m) }
            for label, precedences, other in
                [ "gleiche Kategorie", [], { markt with CategoryId = baumarkt.CategoryId }
                  "inaktiv", [], { markt with Enabled = false }
                  "Vorrang", [ wins baumarkt markt ], markt
                  "Vorrang umgekehrt", [ wins markt baumarkt ], markt
                  "Betrag bei gleichem Muster", [], withAmount
                  "keine gemeinsame Buchung", [], payeeRule "Kino" "kino" food 1
                  "dieselbe Regel", [], { baumarkt with CategoryId = markt.CategoryId } ] do
                Expect.isEmpty (collisions precedences [ other ] baumarkt) label

        testCase "ein Betrag, den keine gemeinsame Buchung hat, ergibt keinen Konflikt" <| fun () ->
            Expect.isEmpty (collisions [] [ { markt with Amount = Some (euro 11m) } ] baumarkt) "11 €"
            Expect.isNonEmpty (collisions [] [ { markt with Amount = Some (euro 10m) } ] baumarkt) "10 €, anderes Muster"
    ]

[<Tests>]
let conflictOfEntryTests =
    let garden, food = Guid.NewGuid(), Guid.NewGuid()
    let baumarkt = payeeRule "Baumarkt" "baumarkt" garden 1
    let markt = payeeRule "Markt" "markt" food 2
    let booking = createTransaction "TX" (Some "Baumarkt Nord") "" -10m
    let conflict precedences rules =
        match compileRuleSet { Rules = rules; Precedences = precedences } with
        | Ok compiled -> conflictFor compiled booking |> Option.map (fun (rules, winner) -> rules |> List.map (fun r -> r.Name), winner)
        | Error errors -> failtest $"Regeln übersetzen: {errors}"

    testList "Konflikt an einer Buchung ohne Kategorie" [
        testCase "ohne Vorrang stehen alle passenden Regeln da, ohne Gewinner" <| fun () ->
            Expect.equal (conflict [] [ baumarkt; markt ]) (Some ([ "Markt"; "Baumarkt" ], None)) "die ältere zuerst"

        testCase "ein inzwischen gespeicherter Vorrang nimmt die Buchung nicht heraus, der Gewinner steht vorn" <| fun () ->
            Expect.equal (conflict [ wins baumarkt markt ] [ baumarkt; markt ]) (Some ([ "Baumarkt"; "Markt" ], Some baumarkt.Id)) "Baumarkt vorn"

        testCase "kein Konflikt, wenn der Betrag entscheidet, nur eine Kategorie in Frage kommt oder nur eine Regel passt" <| fun () ->
            let exact = { payeeRule "Mit Betrag" "markt" garden 1 with Amount = Some (euro 10m) }
            for label, rules in
                [ "Betrag", [ exact; markt ]
                  "eine Kategorie", [ markt; { baumarkt with CategoryId = markt.CategoryId } ]
                  "eine Regel", [ markt ]
                  "keine", [] ] do
                Expect.isNone (conflict [] rules) label
    ]

[<Tests>]
let verdictTests =
    let streaming, games = Guid.NewGuid(), Guid.NewGuid()
    let appshop = payeeRule "Appshop" "appshop" games 5
    let video = { payeeRule "Videoabo" "appshop" streaming 1 with Amount = Some (euro 8.99m) }
    let verdictOn rules amount category =
        verdictFor (rulesOnly rules) { Payee = "Appshop Zahlung"; Memo = ""; Amount = euro amount } (YnabCategoryId category)

    testList "Urteil nach einer Kategorie-Änderung" [
        testCase "gibt die Regel die Kategorie schon, passt es" <| fun () ->
            Expect.equal (verdictOn [ appshop; video ] -8.99m streaming) RuleVerdict.AlreadyFits "Videoabo"
            Expect.equal (verdictOn [ appshop; video ] -9.99m games) RuleVerdict.AlreadyFits "Appshop"

        testCase "weicht nur der Betrag genau einer Regel ab, nennt das Urteil Regel, alten und neuen Betrag ohne Vorzeichen" <| fun () ->
            for amount in [ -9.99m; 9.99m ] do
                Expect.equal
                    (verdictOn [ appshop; video ] amount streaming)
                    (RuleVerdict.AdjustAmount (video.Id, "Videoabo", euro 8.99m, euro 9.99m))
                    $"{amount}"

        testCase "sonst bietet BB eine neue Regel an" <| fun () ->
            let second = { payeeRule "Zweites Abo" "zahlung" streaming 2 with Amount = Some (euro 4.99m) }
            for label, rules, amount, category in
                [ "keine Regel", [], -9.99m, streaming
                  "andere Kategorie", [ appshop ], -9.99m, streaming
                  "zwei Regeln mit anderem Betrag", [ video; second ], -9.99m, streaming
                  "der Betrag passt schon, offen ist nur der Konflikt", [ video; payeeRule "Zahlung" "zahlung" games 2 ], -8.99m, streaming
                  "die Regel ist aus", [ { video with Enabled = false } ], -9.99m, streaming
                  "anderes Muster", [ { video with Pattern = "kino" } ], -9.99m, streaming
                  "Betrag 0 ergibt keine gültige Regel", [ video ], 0m, streaming
                  "eine kaputte Regel", [ video; { video with Pattern = "("; PatternType = PatternType.Regex } ], -9.99m, streaming ] do
                Expect.equal (verdictOn rules amount category) RuleVerdict.OfferNewRule label

        testCase "eine Regel auf das Memo sieht das Memo der Buchung, Memo null zählt wie leer" <| fun () ->
            let miete = createRule (Guid.NewGuid()) "Miete" "miete" Contains Memo streaming true
            let verdict memo = verdictFor (rulesOnly [ miete ]) { Payee = "Vermieter"; Memo = memo; Amount = euro -500m } (YnabCategoryId streaming)
            Expect.equal (verdict "Miete Mai") RuleVerdict.AlreadyFits "Memo"
            // Bug: Memo `null` (Remoting-Aufruf ohne Memo) ließ eine Memo-Regel mit `ArgumentNullException` werfen.
            Expect.equal (verdict null) RuleVerdict.OfferNewRule "Memo null"
    ]

// ============================================
// Special Pattern Detection Tests
// ============================================

[<Tests>]
let specialPatternTests =
    testList "Special Pattern Detection Tests" [
        testCase "Detects Amazon in payee" <| fun () ->
            let transaction = createTransaction "TX1" (Some "AMAZON PAYMENTS EU") "Order" -29.99m
            let links = detectSpecialTransaction transaction

            Expect.isNonEmpty links "Should detect Amazon transaction"
            Expect.exists links (fun l -> l.Url.Contains("amazon.de")) "Should link to Amazon"

        testCase "Detects Amazon in memo" <| fun () ->
            let transaction = createTransaction "TX1" (Some "Credit Card") "AMAZON.DE Order 123" -29.99m
            let links = detectSpecialTransaction transaction

            Expect.isNonEmpty links "Should detect Amazon transaction"
            Expect.exists links (fun l -> l.Url.Contains("amazon.de")) "Should link to Amazon"

        testCase "Amazon order ID in memo generates deep link" <| fun () ->
            // Order ID format: ABC-1234567-1234567
            let transaction = createTransaction "TX1" (Some "AMAZON EU") "Order ABC-1234567-7654321" -29.99m
            let links = detectSpecialTransaction transaction

            Expect.isNonEmpty links "Should detect Amazon transaction"
            let amazonLink = links |> List.find (fun l -> l.Url.Contains("amazon.de"))
            Expect.stringContains amazonLink.Url "order-details" "Should link to order details"
            Expect.stringContains amazonLink.Url "orderID=ABC-1234567-7654321" "Should contain order ID in URL"
            Expect.stringContains amazonLink.Label "ABC-1234567-7654321" "Label should contain order ID"

        testCase "Amazon order ID in payee generates deep link" <| fun () ->
            let transaction = createTransaction "TX1" (Some "AMAZON 123-4567890-1234567") "Some memo" -29.99m
            let links = detectSpecialTransaction transaction

            Expect.isNonEmpty links "Should detect Amazon transaction"
            let amazonLink = links |> List.find (fun l -> l.Url.Contains("amazon.de"))
            Expect.stringContains amazonLink.Url "orderID=123-4567890-1234567" "Should contain order ID in URL"

        testCase "Amazon order ID with Comdirect line prefix generates deep link" <| fun () ->
            // Comdirect adds 2-digit line prefixes like 01, 02, etc.
            // This test verifies we extract order ID correctly from "01305-1234567-7654321"
            let transaction = createTransaction "TX1" (Some "Amazon.de") "01305-1234567-7654321 AMZN Mktp DE" -29.99m
            let links = detectSpecialTransaction transaction

            Expect.isNonEmpty links "Should detect Amazon transaction"
            let amazonLink = links |> List.find (fun l -> l.Url.Contains("amazon.de"))
            Expect.stringContains amazonLink.Url "order-details" "Should link to order details"
            Expect.stringContains amazonLink.Url "orderID=305-1234567-7654321" "Should extract order ID without prefix"
            Expect.stringContains amazonLink.Label "305-1234567-7654321" "Label should contain order ID without prefix"

        testCase "Amazon without order ID generates history link" <| fun () ->
            let transaction = createTransaction "TX1" (Some "AMAZON PAYMENTS") "Generic purchase" -29.99m
            let links = detectSpecialTransaction transaction

            Expect.isNonEmpty links "Should detect Amazon transaction"
            let amazonLink = links |> List.find (fun l -> l.Url.Contains("amazon.de"))
            Expect.stringContains amazonLink.Url "order-history" "Should link to order history"
            Expect.equal amazonLink.Label "Amazon Orders" "Label should be generic"

        testCase "Detects PayPal in payee" <| fun () ->
            let transaction = createTransaction "TX1" (Some "PAYPAL *EBAY") "Payment" -15.50m
            let links = detectSpecialTransaction transaction

            Expect.isNonEmpty links "Should detect PayPal transaction"
            Expect.exists links (fun l -> l.Label = "PayPal Activity") "Should have PayPal link"
            Expect.exists links (fun l -> l.Url.Contains("paypal.com")) "Should link to PayPal"

        testCase "Detects PayPal in memo" <| fun () ->
            let transaction = createTransaction "TX1" (Some "Credit Card") "PP.123456.789" -25.00m
            let links = detectSpecialTransaction transaction

            Expect.isNonEmpty links "Should detect PayPal transaction"
            Expect.exists links (fun l -> l.Label = "PayPal Activity") "Should have PayPal link"

        testCase "Returns empty list for regular transactions" <| fun () ->
            let transaction = createTransaction "TX1" (Some "REWE Supermarkt") "Groceries" -50.0m
            let links = detectSpecialTransaction transaction

            Expect.isEmpty links "Should not detect special patterns in regular transaction"

        testCase "Case-insensitive pattern detection" <| fun () ->
            let transaction1 = createTransaction "TX1" (Some "amazon payments") "Order" -29.99m
            let transaction2 = createTransaction "TX2" (Some "paypal *store") "Payment" -15.50m

            let links1 = detectSpecialTransaction transaction1
            let links2 = detectSpecialTransaction transaction2

            Expect.isNonEmpty links1 "Should detect lowercase Amazon"
            Expect.isNonEmpty links2 "Should detect lowercase PayPal"
    ]

// ============================================
// classifyTransactions Integration Tests
// ============================================

[<Tests>]
let classifyTransactionsTests =
    testList "classifyTransactions Integration Tests" [
        testCase "Auto-categorizes matching transactions" <| fun () ->
            let categoryId = Guid.NewGuid()
            let rule = createRule (Guid.NewGuid()) "Groceries" "REWE" Contains Payee categoryId true
            let transactions = [
                createTransaction "TX1" (Some "REWE Supermarkt") "Shopping" -50.0m
                createTransaction "TX2" (Some "EDEKA") "Shopping" -30.0m
            ]

            let result = classifyTransactions DateTime.UtcNow (rulesOnly [rule]) transactions

            match result with
            | Ok syncTransactions ->
                Expect.equal syncTransactions.Length 2 "Should process all transactions"

                let tx1 = syncTransactions |> List.find (fun t -> let (TransactionId id) = t.Transaction.Id in id = "TX1")
                let tx2 = syncTransactions |> List.find (fun t -> let (TransactionId id) = t.Transaction.Id in id = "TX2")

                Expect.equal tx1.Status AutoCategorized "TX1 should be auto-categorized"
                Expect.equal tx1.CategoryId (Some (YnabCategoryId categoryId)) "TX1 should have category"

                Expect.equal tx2.Status Pending "TX2 should be pending (no match)"
                Expect.isNone tx2.CategoryId "TX2 should have no category"
            | Error e ->
                let errors = String.concat ", " e
                failtest $"Should classify transactions: {errors}"

        testCase "NeedsAttention for Amazon transactions even if categorized" <| fun () ->
            let categoryId = Guid.NewGuid()
            let rule = createRule (Guid.NewGuid()) "Amazon" "AMAZON" Contains Payee categoryId true
            let transactions = [
                createTransaction "TX1" (Some "AMAZON PAYMENTS EU") "Order" -29.99m
            ]

            let result = classifyTransactions DateTime.UtcNow (rulesOnly [rule]) transactions

            match result with
            | Ok syncTransactions ->
                Expect.equal syncTransactions.Length 1 "Should process transaction"

                let tx1 = syncTransactions.[0]
                Expect.equal tx1.Status NeedsAttention "Amazon transaction should need attention"
                Expect.isSome tx1.CategoryId "Should still have category from rule"
                Expect.isNonEmpty tx1.ExternalLinks "Should have external link"
            | Error e ->
                let errors = String.concat ", " e
                failtest $"Should classify transactions: {errors}"

        testCase "NeedsAttention for PayPal transactions without category" <| fun () ->
            let transactions = [
                createTransaction "TX1" (Some "PAYPAL *STORE") "Payment" -15.50m
            ]

            let result = classifyTransactions DateTime.UtcNow (rulesOnly []) transactions

            match result with
            | Ok syncTransactions ->
                Expect.equal syncTransactions.Length 1 "Should process transaction"

                let tx1 = syncTransactions.[0]
                Expect.equal tx1.Status NeedsAttention "PayPal transaction should need attention"
                Expect.isNone tx1.CategoryId "Should have no category (no rules)"
                Expect.isNonEmpty tx1.ExternalLinks "Should have external link"
            | Error e ->
                let errors = String.concat ", " e
                failtest $"Should classify transactions: {errors}"

        testCase "Propagates rule compilation errors" <| fun () ->
            let rule = createRule (Guid.NewGuid()) "Invalid" "[invalid" Regex Memo (Guid.NewGuid()) true
            let transactions = [
                createTransaction "TX1" (Some "Store") "Shopping" -50.0m
            ]

            let result = classifyTransactions DateTime.UtcNow (rulesOnly [rule]) transactions

            match result with
            | Ok _ ->
                failtest "Should propagate compilation errors"
            | Error errors ->
                Expect.isNonEmpty errors "Should have compilation errors"

        testCase "Uses PayeeOverride from matched rule" <| fun () ->
            let categoryId = Guid.NewGuid()
            let rule = {
                createRule (Guid.NewGuid()) "REWE" "REWE" Contains Payee categoryId true
                with PayeeOverride = Some "REWE Grocery Store"
            }
            let transactions = [
                createTransaction "TX1" (Some "REWE Filiale 123") "Shopping" -50.0m
            ]

            let result = classifyTransactions DateTime.UtcNow (rulesOnly [rule]) transactions

            match result with
            | Ok syncTransactions ->
                let tx1 = syncTransactions.[0]
                Expect.equal tx1.PayeeOverride (Some "REWE Grocery Store") "Should use PayeeOverride from rule"
            | Error e ->
                let errors = String.concat ", " e
                failtest $"Should classify transactions: {errors}"
    ]

// ============================================
// Review Trail Tests (categorization-gdrx8, ADR 0021)
// ============================================

/// A minimal SyncTransaction for `appendReviewStep` tests: no category/splits/
/// PayeeOverride set yet, no ReviewSteps recorded.
let createSyncTransaction () : SyncTransaction =
    {
        Transaction = createTransaction "TX1" (Some "Test Payee") "Test Memo" -10.0m
        Status = Pending
        CategoryId = None
        CategoryName = None
        MatchedRuleId = None
        PayeeOverride = None
        ExternalLinks = []
        DuplicateStatus = NotDuplicate
        Splits = None
        SuggestedByOrderId = None
        ReviewSteps = []
    }

[<Tests>]
let classifyTransactionsReviewStepsTests =
    testList "classifyTransactions records ReviewSteps" [
        testCase "a matched rule records one ByRule step at the given timestamp" <| fun () ->
            let ruleId = Guid.NewGuid()
            let categoryId = Guid.NewGuid()
            let rule = createRule ruleId "Groceries" "REWE" Contains Payee categoryId true
            let transactions = [ createTransaction "TX1" (Some "REWE Supermarkt") "Shopping" -50.0m ]
            let now = DateTime(2026, 9, 11, 8, 0, 0, DateTimeKind.Utc)

            match classifyTransactions now (rulesOnly [rule]) transactions with
            | Error e ->
                let errors = String.concat ", " e
                failtest $"Should classify: {errors}"
            | Ok syncTransactions ->
                let tx1 = syncTransactions.[0]
                Expect.equal tx1.ReviewSteps.Length 1 "Should record exactly one review step"
                let step = tx1.ReviewSteps.[0]
                Expect.equal step.At now "Step timestamp should be the passed-in `now`"
                Expect.equal step.By (ByRule (RuleId ruleId, "Groceries")) "Step actor should name the matched rule"
                Expect.equal step.Category (Some (YnabCategoryId categoryId)) "Step should carry the matched category"

        testCase "no matching rule records no review step" <| fun () ->
            let transactions = [ createTransaction "TX1" (Some "Unbekannt") "Shopping" -50.0m ]

            match classifyTransactions DateTime.UtcNow (rulesOnly []) transactions with
            | Error e ->
                let errors = String.concat ", " e
                failtest $"Should classify: {errors}"
            | Ok syncTransactions ->
                Expect.isEmpty syncTransactions.[0].ReviewSteps "No rule matched: nothing to record yet"
    ]

[<Tests>]
let appendReviewStepTests =
    testList "appendReviewStep" [
        testCase "rule application followed by manual correction yields two entries with different At and By" <| fun () ->
            let ruleId = RuleId (Guid.NewGuid())
            let categoryA = YnabCategoryId (Guid.NewGuid())
            let categoryB = YnabCategoryId (Guid.NewGuid())
            let ruleAt = DateTime(2026, 9, 11, 8, 0, 0, DateTimeKind.Utc)
            let userAt = DateTime(2026, 9, 11, 8, 5, 0, DateTimeKind.Utc)

            let afterRule =
                { createSyncTransaction () with CategoryId = Some categoryA; CategoryName = Some "Lebensmittel" }
                |> appendReviewStep ruleAt (ByRule (ruleId, "Regel X"))

            let afterCorrection =
                { afterRule with CategoryId = Some categoryB; CategoryName = Some "Drogerie" }
                |> appendReviewStep userAt ByUser

            Expect.equal afterCorrection.ReviewSteps.Length 2 "Rule step + user correction should be two entries"
            let ruleStep = afterCorrection.ReviewSteps.[0]
            let userStep = afterCorrection.ReviewSteps.[1]
            Expect.equal ruleStep.At ruleAt "First step keeps the rule's timestamp"
            Expect.equal ruleStep.By (ByRule (ruleId, "Regel X")) "First step is attributed to the rule"
            Expect.equal userStep.At userAt "Second step carries the correction's timestamp"
            Expect.equal userStep.By ByUser "Second step is attributed to Roman"
            Expect.notEqual ruleStep.At userStep.At "The two steps must have different timestamps"

        testCase "re-applying the same category does not add a new entry" <| fun () ->
            let category = YnabCategoryId (Guid.NewGuid())
            let at1 = DateTime(2026, 9, 11, 8, 0, 0, DateTimeKind.Utc)
            let at2 = DateTime(2026, 9, 11, 8, 1, 0, DateTimeKind.Utc)

            let first =
                { createSyncTransaction () with CategoryId = Some category; CategoryName = Some "Lebensmittel" }
                |> appendReviewStep at1 ByUser

            let repeated =
                { first with CategoryId = Some category; CategoryName = Some "Lebensmittel" }
                |> appendReviewStep at2 ByUser

            Expect.equal repeated.ReviewSteps.Length 1 "A repeat with the same category must not add a step"
            Expect.equal repeated.ReviewSteps.[0].At at1 "The single step keeps the original timestamp"

        testCase "a changed PayeeOverride alone still records a new step" <| fun () ->
            let at1 = DateTime(2026, 9, 11, 8, 0, 0, DateTimeKind.Utc)
            let at2 = DateTime(2026, 9, 11, 8, 1, 0, DateTimeKind.Utc)

            let first = createSyncTransaction () |> appendReviewStep at1 ByUser
            let withOverride =
                { first with PayeeOverride = Some "REWE" }
                |> appendReviewStep at2 ByUser

            Expect.equal withOverride.ReviewSteps.Length 2 "A PayeeOverride-only change is still a new step"
    ]

// ledger-rjhwp: textbasierte Erkennung (Payee und Memo), geteilt von Sync und Kassenbuch.
[<Tests>]
let textBasedSpecialLinkTests =
    let labels links = links |> List.map (fun (l: ExternalLink) -> l.Label)

    testList "detectSpecialLinksFromText (ledger-rjhwp)" [
        testCase "Amazon mit Bestellnummer ergibt genau einen Deep-Link, auch mit Comdirect-Zeilenpräfix" <| fun () ->
            let links = detectSpecialLinksFromText (Some "AMAZON PAYMENTS EUROPE") "01305-304-1234567-7654321 Kopfhörer"
            Expect.equal (labels links) [ "Bestellung 304-1234567-7654321" ] "ein Link, Label wie im Sync"
            Expect.equal
                links.Head.Url
                "https://www.amazon.de/gp/your-account/order-details?ie=UTF8&orderID=304-1234567-7654321"
                "Deep-Link mit der Id ohne Präfix"

        testCase "Amazon ohne Bestellnummer ergibt den Link zur Bestellübersicht" <| fun () ->
            let links = detectSpecialLinksFromText (Some "AMZN Mktp DE") "Kauf"
            Expect.equal (labels links) [ "Amazon Orders" ] "Bestellübersicht"
            Expect.equal links.Head.Url "https://www.amazon.de/gp/your-account/order-history" "Adresse"

        testCase "PayPal ergibt den Aktivitäten-Link" <| fun () ->
            let links = detectSpecialLinksFromText (Some "PayPal (Europe) S.a.r.l.") "PP.1234.PP Händler"
            Expect.equal (labels links) [ "PayPal Activity" ] "PayPal"
            Expect.equal links.Head.Url "https://www.paypal.com/activities" "Adresse"

        testCase "Text ohne Amazon- oder PayPal-Muster ergibt eine leere Liste" <| fun () ->
            Expect.isEmpty (detectSpecialLinksFromText (Some "REWE Markt") "Wocheneinkauf") "kein Treffer"
            Expect.isEmpty (detectSpecialLinksFromText None "") "leer"

        testCase "Payee = None mit Treffer im Memo wird erkannt" <| fun () ->
            let links = detectSpecialLinksFromText None "AMAZON.DE 028-1111111-2222222"
            Expect.equal (labels links) [ "Bestellung 028-1111111-2222222" ] "Memo allein reicht"

        testCase "detectSpecialTransaction (BankTransaction) und die Textvariante liefern dasselbe" <| fun () ->
            for payee, memo in
                [ Some "AMAZON PAYMENTS", "304-1234567-7654321"
                  None, "PAYPAL *SHOP"
                  Some "AMAZON EU", "PAYPAL Sammelzahlung"
                  Some "REWE", "Einkauf"
                  None, "" ] do
                let transaction = createTransaction "TX" payee memo -10.0m
                Expect.equal
                    (detectSpecialTransaction transaction)
                    (detectSpecialLinksFromText payee memo)
                    $"gleiches Ergebnis für {payee} / {memo}"
    ]

// ============================================
// Abruf und Formular prüfen denselben Text (categorization-sr0zs)
// ============================================

/// Die Kategorie, die der Abruf dem Umsatz aus den Regeln gibt.
let private matchedOnFetch (rules: Rule list) (transaction: BankTransaction) : YnabCategoryId option =
    match classifyTransactions (DateTime(2026, 12, 30)) (rulesOnly rules) [ transaction ] with
    | Ok [ result ] -> result.CategoryId
    | other -> failtest $"ein Umsatz erwartet: {other}"

[<Tests>]
let sameTextTests =
    let category = Guid.NewGuid()
    let ruleOn field patternType pattern = createRule (Guid.NewGuid()) "Regel" pattern patternType field category true
    let fetchMatches field patternType pattern transaction =
        matchedOnFetch [ ruleOn field patternType pattern ] transaction = Some (YnabCategoryId category)
    let checkOf field patternType pattern payee memo : RulePatternCheck =
        { Pattern = pattern; PatternType = patternType; TargetField = field; RuleAmount = None
          Entry = { Payee = payee; Memo = memo; Amount = euro -10m } }
    /// Das Urteil im Formular über die gebuchte Buchung, mit dem Memo, das die Quelle ins Kassenbuch schreibt.
    let formMatches (scheme: Server.BankImport.ImportScheme) field patternType pattern (transaction: BankTransaction) =
        let payee = transaction.Payee |> Option.defaultValue ""
        let memo = scheme.MemoOf transaction
        match patternMatchesEntry (checkOf field patternType pattern payee memo) with
        | Error reason -> failtest reason
        | Ok verdict ->
            let byRules =
                verdictFor
                    (rulesOnly [ ruleOn field patternType pattern ])
                    { Payee = payee; Memo = memo; Amount = transaction.Amount }
                    (YnabCategoryId category) = RuleVerdict.AlreadyFits
            Expect.equal byRules verdict $"Regel-Angebot und Formular urteilen gleich: {pattern}"
            verdict

    testList "Abruf und Formular prüfen denselben Text" [
        // Bug: der Abruf prüfte das Memo der Bank mit mehrfachem Leerraum, ein aus BB kopiertes Muster griff nie.
        testCase "ein Muster mit einem Leerzeichen greift beim Abruf auf ein Memo mit mehrfachem Leerraum" <| fun () ->
            let transaction = createTransaction "TX-1" (Some "Laden") "Beispiel   4711" -10m
            Expect.isTrue (fetchMatches Memo Contains "Beispiel 4711" transaction) "Enthält"

        testCase "mehrfacher Leerraum im Payee und im Muster zählt wie ein Leerzeichen, bei Enthält und Exakt" <| fun () ->
            let transaction = createTransaction "TX-2" (Some "Beispiel   Laden ") "Karte" -10m
            for patternType in [ Contains; Exact ] do
                Expect.isTrue (fetchMatches Payee patternType "Beispiel Laden" transaction) $"Payee, %A{patternType}"
                Expect.isTrue (fetchMatches Payee patternType " Beispiel  Laden" transaction) $"Muster mit Leerraum, %A{patternType}"
                Expect.isTrue (fetchMatches Payee patternType "Beispiel Laden " transaction) $"Leerzeichen am Ende, %A{patternType}"
            let longer = createTransaction "TX-2" (Some "Beispielladen") "Karte" -10m
            Expect.isTrue (fetchMatches Payee Contains "Beispiel " longer) "das Leerzeichen am Ende ist keine Wortgrenze"

        testCase "ein Regex-Muster bleibt, wie es ist" <| fun () ->
            let transaction = createTransaction "TX-3" (Some "Laden") "Beispiel   4711" -10m
            Expect.isTrue (fetchMatches Memo PatternType.Regex "^Beispiel 4711$" transaction) "ein Leerzeichen"
            Expect.isFalse (fetchMatches Memo PatternType.Regex "Beispiel  4711" transaction) "zwei Leerzeichen im Muster bleiben zwei"

        // Bug: „Z02ahlung“ im Memo, die Regel auf „Zahlung“ griff nicht.
        testCase "eine Regel greift auf ein Wort, das im Banktext über die Zeilengrenze geht" <| fun () ->
            let remittance = "01" + "Beitrag".PadRight 34 + "Z" + "02ahlung Mai"
            let json =
                $"""{{"values":[{{"bookingDate":"2026-12-30","amount":{{"value":"-10.00","unit":"EUR"}},"reference":"ERF-1/1","remitter":{{"holderName":"Verein"}},"remittanceInfo":"{remittance}"}}]}}"""
            match Thoth.Json.Net.Decode.fromString (Server.ComdirectClient.transactionsDecoderWith ignore) json with
            | Ok [ transaction ] ->
                Expect.isTrue (fetchMatches Memo Contains "Beitrag Zahlung Mai" transaction) "Abruf"
                Expect.isTrue (formMatches Server.BankImport.comdirectScheme Memo Contains "Beitrag Zahlung Mai" transaction) "Formular"
            | other -> failtest $"ein Umsatz erwartet: {other}"

        // Bug: das Formular sah das gespeicherte Memo samt „, Ref: …“, „Exakt“ und ein Regex mit $ urteilten dort anders.
        testCase "Abruf und Formular geben dasselbe Urteil über denselben Umsatz der Comdirect" <| fun () ->
            let transaction =
                { createTransaction "ERF-2/1" (Some "Laden") "Beispiel   4711" -10m with Reference = "ERF-2/1" }
            let cases =
                [ Memo, Contains, "beispiel 4711", true
                  Memo, Exact, "Beispiel 4711", true
                  Memo, PatternType.Regex, "^Beispiel 4711$", true
                  Combined, Contains, "Laden Beispiel", true
                  Combined, Exact, "Laden Beispiel 4711", true
                  Combined, PatternType.Regex, "4711$", true
                  Payee, Exact, "Laden", true
                  Memo, Contains, "Ref: ERF", false
                  Memo, Exact, "Beispiel 4711, Ref: ERF-2/1", false
                  Memo, PatternType.Regex, "Ref:", false
                  Payee, Contains, "4711", false ]
            for field, patternType, pattern, expected in cases do
                Expect.equal (fetchMatches field patternType pattern transaction) expected $"Abruf: {pattern}"
                Expect.equal (formMatches Server.BankImport.comdirectScheme field patternType pattern transaction) expected $"Formular: {pattern}"

        // Bug: bei „Payee & Memo“ blieb das Leerzeichen zwischen beiden stehen, „Exakt“ griff ohne Memo oder ohne Payee nie.
        testCase "ohne Memo oder ohne Payee bleibt kein Leerzeichen am Rand" <| fun () ->
            let withoutMemo = { createTransaction "ERF-6/1" (Some "Laden") "" -10m with Reference = "ERF-6/1" }
            for field, patternType, pattern, transaction, expected in
                [ Combined, Exact, "Laden", withoutMemo, true
                  Memo, PatternType.Regex, "^$", withoutMemo, true
                  Memo, Contains, "Ref", withoutMemo, false ] do
                Expect.equal (fetchMatches field patternType pattern transaction) expected $"Abruf: {pattern}"
                Expect.equal (formMatches Server.BankImport.comdirectScheme field patternType pattern transaction) expected $"Formular: {pattern}"
            // Ohne Payee gibt es kein Regel-Angebot (ledger-hg5m5), deshalb ohne `formMatches`.
            let withoutPayee = createTransaction "ERF-7/1" None "Beispiel 4711" -10m
            Expect.isTrue (fetchMatches Combined Exact "Beispiel 4711" withoutPayee) "Abruf ohne Payee"
            Expect.equal (patternMatchesEntry (checkOf Combined Exact "Beispiel 4711" "" "Beispiel 4711")) (Ok true) "Formular ohne Payee"

        testCase "ein Ref: weiter vorn im Text der Bank bleibt, auch ein Zusatz ohne Reference" <| fun () ->
            for text in [ "Kunde Ref: 77 Miete"; "Miete, Ref: 77 Mai"; "Ref: 77" ] do
                let transaction = { createTransaction "ERF-3/1" (Some "Laden") text -10m with Reference = "ERF-3/1" }
                Expect.isTrue (fetchMatches Memo Exact text transaction) $"Abruf: {text}"
                Expect.isTrue (formMatches Server.BankImport.comdirectScheme Memo Exact text transaction) $"Formular: {text}"
            for text in [ "Kunde Ref: 77 Miete"; "Ref: 77"; "Miete (Ref: 77)"; "Miete, Ref:"; "Miete, Ref: " ] do
                Expect.equal (patternMatchesEntry (checkOf Memo Exact text "Laden" text)) (Ok true) $"ohne Zusatz unverändert: {text}"

        testCase "ein ING-Umsatz mit mehrfachem Leerraum im Memo wird beim Abruf und im Formular gleich getroffen" <| fun () ->
            let transaction = { createTransaction "ING:erfunden" (Some "Laden") "Beispiel   4711" -10m with Reference = "" }
            for patternType, pattern in [ Contains, "Beispiel 4711"; Exact, "Beispiel 4711"; PatternType.Regex, "^Beispiel 4711$" ] do
                Expect.isTrue (fetchMatches Memo patternType pattern transaction) $"Abruf: {pattern}"
                Expect.isTrue (formMatches Server.Ing.IngImport.ingScheme Memo patternType pattern transaction) $"Formular: {pattern}"
    ]
