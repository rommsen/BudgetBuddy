module Server.RulesEngine

open System
open System.Text.RegularExpressions
open Shared.Domain
open Server.MemoFormatting

// ============================================
// Types
// ============================================

/// A rule with its compiled regular expression for performance.
/// Purpose: Avoids recompiling regex patterns on every transaction.
type CompiledRule = {
    Rule: Rule
    Regex: Regex
}

// ============================================
// Pattern Detection
// ============================================

/// Amazon transaction patterns to detect.
/// Purpose: Identifies Amazon purchases that need manual order matching.
let private amazonPatterns = [
    @"AMAZON\s*(PAYMENTS|EU|DE)?"
    @"AMZN\s*MKTP"
    @"Amazon\.de"
    @"AMAZON\s*\.DE"
]

/// PayPal transaction patterns to detect.
/// Purpose: Identifies PayPal transactions that need activity lookup.
let private paypalPatterns = [
    @"PAYPAL\s*\*"
    @"PP\.\d+"
    @"PAYPAL"
    @"LU96ZZZ0000000000000000058"  // PayPal Luxembourg Gläubiger-ID
]

/// Regex pattern for Amazon order IDs (e.g., ABC-1234567-1234567)
/// Handles optional 2-digit Comdirect line number prefix (e.g., 01305-...)
let amazonOrderIdPattern = @"(?:(?:^|\s)\d{2})?([A-Z0-9]{3}-\d{7}-\d{7})"

/// Der Suchtext einer Buchung: Payee und Memo, durch ein Leerzeichen getrennt.
/// Sync (`BankTransaction`) und Kassenbuch (Payee und Memo der Buchung) nutzen denselben Text.
let private searchText (payee: string option) (memo: string) : string =
    match payee with
    | Some payee -> payee + " " + memo
    | None -> memo

/// Extracts Amazon order ID from transaction text (payee + memo)
let extractAmazonOrderIdFromPayeeAndMemo (payee: string option) (memo: string) : string option =
    let regex = new Regex(amazonOrderIdPattern, RegexOptions.None)
    let matchResult = regex.Match(searchText payee memo)
    if matchResult.Success then Some matchResult.Groups.[1].Value
    else None

/// Extracts Amazon order ID from transaction text (payee + memo)
let extractAmazonOrderId (transaction: BankTransaction) : string option =
    extractAmazonOrderIdFromPayeeAndMemo transaction.Payee transaction.Memo

/// Extracts Amazon order ID from arbitrary text (memo, payee, etc.)
let extractAmazonOrderIdFromText (text: string) : string option =
    let regex = new Regex(amazonOrderIdPattern, RegexOptions.None)
    let m = regex.Match(text)
    if m.Success then Some m.Groups.[1].Value else None

/// Generates Amazon link - deep link to specific order if ID found, else order history
let private generateAmazonLink (payee: string option) (memo: string) : ExternalLink =
    match extractAmazonOrderIdFromPayeeAndMemo payee memo with
    | Some orderId ->
        {
            Label = $"Bestellung {orderId}"
            Url = $"https://www.amazon.de/gp/your-account/order-details?ie=UTF8&orderID={orderId}"
        }
    | None ->
        {
            Label = "Amazon Orders"
            Url = "https://www.amazon.de/gp/your-account/order-history"
        }

/// Generates a PayPal activity link for transactions.
/// Purpose: Provides quick access to PayPal activity for transaction lookup.
let private generatePayPalLink () : ExternalLink =
    {
        Label = "PayPal Activity"
        Url = "https://www.paypal.com/activities"
    }

let private matchesAny (patterns: string list) (text: string) : bool =
    patterns
    |> List.exists (fun pattern ->
        let regex = new Regex(pattern, RegexOptions.IgnoreCase)
        regex.IsMatch(text))

/// Detects if a transaction matches Amazon patterns and generates external link.
/// Returns: Some link if Amazon transaction detected, None otherwise.
let private detectAmazon (payee: string option) (memo: string) : ExternalLink option =
    if matchesAny amazonPatterns (searchText payee memo) then Some (generateAmazonLink payee memo)
    else None

/// Detects if a transaction matches PayPal patterns and generates external link.
/// Returns: Some link if PayPal transaction detected, None otherwise.
let private detectPayPal (payee: string option) (memo: string) : ExternalLink option =
    if matchesAny paypalPatterns (searchText payee memo) then Some (generatePayPalLink ())
    else None

/// Textbasierte Erkennung (Amazon, PayPal) aus Payee und Memo (ledger-rjhwp). Eine Regel für
/// Sync und Kassenbuch: `detectSpecialTransaction` delegiert hierher.
let detectSpecialLinksFromText (payee: string option) (memo: string) : ExternalLink list =
    [
        detectAmazon payee memo
        detectPayPal payee memo
    ]
    |> List.choose id

/// Detects special transaction patterns (Amazon, PayPal) and returns external links.
/// Purpose: Provides users with quick access to detailed transaction information.
let detectSpecialTransaction (transaction: BankTransaction) : ExternalLink list =
    detectSpecialLinksFromText transaction.Payee transaction.Memo

// ============================================
// Rule Compilation
// ============================================

/// Compiles a rule into a CompiledRule with a Regex pattern.
/// Purpose: Pre-compiles regex patterns for performance during classification.
/// Returns: Ok with CompiledRule or Error with failure reason.
/// Leerraum im Muster zählt bei „Enthält“ und „Exakt“ wie im Text der Buchung (`getMatchText`) als ein Leerzeichen, am Rand
/// fällt er weg. Ein Leerzeichen am Ende ist also keine Wortgrenze, dafür braucht es ein Regex-Muster.
let compileRule (rule: Rule) : Result<CompiledRule, string> =
    try
        let pattern =
            match rule.PatternType with
            | Exact ->
                // Escape special regex characters and wrap with anchors
                "^" + Regex.Escape(compressWhitespace rule.Pattern) + "$"
            | Contains ->
                // Escape special regex characters
                Regex.Escape(compressWhitespace rule.Pattern)
            | Regex ->
                // Use pattern as-is (user-provided regex)
                rule.Pattern

        let regex = new Regex(pattern, RegexOptions.IgnoreCase)

        Ok { Rule = rule; Regex = regex }
    with
    | ex -> Error $"Muster '{rule.Pattern}' lässt sich nicht übersetzen: {ex.Message}"

/// Compiles multiple rules and collects all errors.
/// Purpose: Validates all rules upfront before use in classification.
/// Returns: Ok with list of compiled rules, or Error with all compilation errors.
let compileRules (rules: Rule list) : Result<CompiledRule list, string list> =
    let results = rules |> List.map compileRule

    let errors =
        results
        |> List.choose (fun r ->
            match r with
            | Error e -> Some e
            | Ok _ -> None
        )

    if not (List.isEmpty errors) then
        Error errors
    else
        let compiled =
            results
            |> List.choose (fun r ->
                match r with
                | Ok c -> Some c
                | Error _ -> None
            )
        Ok compiled

// ============================================
// Transaction Classification
// ============================================

/// Extracts the text to match against based on the target field.
/// Purpose: Determines which transaction field(s) to use for pattern matching.
/// Mehrfacher Leerraum zählt als ein Leerzeichen, wie im gespeicherten Memo. Sonst griffe ein daraus kopiertes Muster beim
/// Abruf nicht (categorization-sr0zs).
let getMatchText (transaction: BankTransaction) (targetField: TargetField) : string =
    let payee = transaction.Payee |> Option.defaultValue ""
    match targetField with
    | Payee -> payee
    | Memo -> transaction.Memo
    | Combined -> payee + " " + transaction.Memo
    |> compressWhitespace

/// Classifies a single transaction using compiled rules.
/// Purpose: Finds the first matching rule by priority order.
/// Returns: Some (rule, categoryId) if a match is found, None otherwise.
let classify
    (compiledRules: CompiledRule list)
    (transaction: BankTransaction)
    : (Rule * YnabCategoryId) option =

    // Rules are already sorted by priority in the list
    compiledRules
    |> List.tryFind (fun compiled ->
        if not compiled.Rule.Enabled then
            false
        else
            let matchText = getMatchText transaction compiled.Rule.TargetField
            compiled.Regex.IsMatch(matchText)
    )
    |> Option.map (fun compiled -> (compiled.Rule, compiled.Rule.CategoryId))

/// Eine Buchung nur aus Payee und Memo, für die Prüfungen ohne echte Buchung (`ruleCategoryFor`, `patternMatchesEntry`,
/// `testRule`). Payee `null` ist kein Payee, Memo `null` (über Remoting möglich) gilt als leer, sonst würfe
/// `Regex.IsMatch` bei einer Regel auf das Memo. Der Zusatz `, Ref: …` im gespeicherten Memo fällt weg, beim Abruf gibt es ihn
/// noch nicht (categorization-sr0zs). Rein.
let entryProbe (payee: string) (memo: string) : BankTransaction = {
    Id = TransactionId ""
    BookingDate = DateTime.MinValue
    Amount = { Amount = 0m; Currency = "EUR" }
    Payee = Option.ofObj payee
    Memo = Option.ofObj memo |> Option.defaultValue "" |> ImportPreparation.withoutReference
    Reference = ""
    RawData = ""
}

/// Eine Regel aus genau diesem Muster, ohne Kategorie und ohne Uhr (feste Zeitstempel), aktiv. Für die Prüfungen eines
/// Musters ohne gespeicherte Regel (`patternMatchesEntry`, `testRule`). Rein.
let ruleOfPattern (pattern: string) (patternType: PatternType) (targetField: TargetField) : Rule = {
    Id = RuleId Guid.Empty
    Name = pattern
    Pattern = pattern
    PatternType = patternType
    TargetField = targetField
    CategoryId = YnabCategoryId Guid.Empty
    CategoryName = ""
    PayeeOverride = None
    Priority = 0
    Enabled = true
    CreatedAt = DateTime.MinValue
    UpdatedAt = DateTime.MinValue
}

/// Die Kategorie, die die Regeln einer Buchung mit diesem Payee und Memo geben würden: wie beim Import die erste
/// passende aktive Regel (`classify`). Ohne Payee, ohne Treffer oder bei einer ungültigen Regel keine. Das Urteil
/// „passt schon“ für das Regel-Angebot nach einer Kategorie-Änderung (ledger-hg5m5). Memo `null` (über Remoting
/// möglich) gilt als leer, sonst würfe `Regex.IsMatch` bei einer Regel auf das Memo. Rein.
let ruleCategoryFor (rules: Rule list) (payee: string) (memo: string) : YnabCategoryId option =
    if String.IsNullOrWhiteSpace payee then
        None
    else
        match compileRules rules with
        | Error _ -> None
        | Ok compiled -> classify compiled (entryProbe payee memo) |> Option.map snd

/// Greift ein Muster auf eine Buchung mit diesem Payee und Memo? Das Urteil „Greift auf diese Buchung“ im Formular aus
/// einer Buchung (categorization-enp54): eine Regel aus genau diesem Muster, geprüft mit `classify` wie beim Import, Payee
/// und Memo getrennt. Ein ungültiges Muster ist `Error` mit Grund. Memo `null` (über Remoting möglich) gilt als leer. Rein.
let patternMatchesEntry
    (pattern: string)
    (patternType: PatternType)
    (targetField: TargetField)
    (payee: string)
    (memo: string)
    : Result<bool, string> =
    compileRule (ruleOfPattern pattern patternType targetField)
    |> Result.map (fun compiled -> (classify [ compiled ] (entryProbe payee memo)).IsSome)

/// Classifies a list of transactions using the provided rules.
/// Purpose: Applies rules engine to all transactions and detects special patterns.
/// `now` is the review-step timestamp for any rule that matches (threaded through
/// rather than read via `DateTime.UtcNow` here, so classification stays pure and
/// testable; categorization-gdrx8 / ADR 0021).
/// Returns: List of SyncTransaction with categorization results.
let classifyTransactions
    (now: DateTime)
    (rules: Rule list)
    (transactions: BankTransaction list)
    : Result<SyncTransaction list, string list> =

    // Compile all rules first
    match compileRules rules with
    | Error errors -> Error errors
    | Ok compiledRules ->
        let syncTransactions =
            transactions
            |> List.map (fun transaction ->
                // Detect special patterns first
                let externalLinks = detectSpecialTransaction transaction
                let hasSpecialPattern = not (List.isEmpty externalLinks)

                // Try to classify with rules
                match classify compiledRules transaction with
                | Some (matchedRule, categoryId) ->
                    {
                        Transaction = transaction
                        Status = if hasSpecialPattern then NeedsAttention else AutoCategorized
                        CategoryId = Some categoryId
                        CategoryName = Some matchedRule.CategoryName
                        MatchedRuleId = Some matchedRule.Id
                        PayeeOverride = matchedRule.PayeeOverride
                        ExternalLinks = externalLinks
                        DuplicateStatus = NotDuplicate  // Will be updated by DuplicateDetection
                        Splits = None
                        SuggestedByOrderId = None
                        ReviewSteps = []
                    }
                    |> appendReviewStep now (ByRule (matchedRule.Id, matchedRule.Name))
                | None ->
                    {
                        Transaction = transaction
                        Status = if hasSpecialPattern then NeedsAttention else Pending
                        CategoryId = None
                        CategoryName = None
                        MatchedRuleId = None
                        PayeeOverride = None
                        ExternalLinks = externalLinks
                        DuplicateStatus = NotDuplicate  // Will be updated by DuplicateDetection
                        Splits = None
                        SuggestedByOrderId = None
                        ReviewSteps = []  // No rule matched: nothing to record yet
                    }
            )

        Ok syncTransactions
