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

/// Alle Regeln mit dem gespeicherten Vorrang ihrer Paare (ADR 0128), so wie der Abruf sie anwendet.
type RuleSet = {
    Rules: Rule list
    Precedences: RulePrecedence list
}

/// Ein `RuleSet` mit übersetzten Mustern. Der Vorrang steht als Menge von (Gewinner, Verlierer).
type CompiledRuleSet = {
    Compiled: CompiledRule list
    Precedence: Set<RuleId * RuleId>
}

/// Was die Regeln zu einer Buchung sagen (ADR 0128 Punkt 1). Bei einem Konflikt rät BB nicht.
type RuleDecision =
    | NoRuleMatches
    | DecidedBy of Rule
    /// Alle passenden Regeln, keine schlägt jede andere mit anderer Kategorie.
    | Conflict of Rule list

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

/// Der Text eines Musters, wie er zählt: bei „Enthält“ und „Exakt“ mit einfachem Leerraum, ein Regex bleibt, wie es ist.
let private patternText (rule: Rule) : string =
    match rule.PatternType with
    | Regex -> rule.Pattern
    | Contains | Exact -> compressWhitespace rule.Pattern

/// Compiles a rule into a CompiledRule with a Regex pattern.
/// Purpose: Pre-compiles regex patterns for performance during classification.
/// Returns: Ok with CompiledRule or Error with failure reason.
/// Leerraum im Muster zählt bei „Enthält“ und „Exakt“ wie im Text der Buchung (`getMatchText`) als ein Leerzeichen, am Rand
/// fällt er weg. Ein Leerzeichen am Ende ist also keine Wortgrenze, dafür braucht es ein Regex-Muster.
let compileRule (rule: Rule) : Result<CompiledRule, string> =
    try
        let pattern =
            match rule.PatternType with
            | Exact -> "^" + Regex.Escape(patternText rule) + "$"
            | Contains -> Regex.Escape(patternText rule)
            | Regex -> patternText rule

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

/// Der Vorrang als Menge von (Gewinner, Verlierer).
let precedenceSet (precedences: RulePrecedence list) : Set<RuleId * RuleId> =
    precedences |> List.map (fun p -> p.Winner, p.Loser) |> Set.ofList

/// Übersetzt alle Regeln eines `RuleSet`; eine kaputte Regel macht das Ganze zum Fehler (`compileRules`).
let compileRuleSet (ruleSet: RuleSet) : Result<CompiledRuleSet, string list> =
    compileRules ruleSet.Rules
    |> Result.map (fun compiled -> { Compiled = compiled; Precedence = precedenceSet ruleSet.Precedences })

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

/// Eine Buchung, wie die Regeln sie lesen: der Text je „Suchen in“ (`getMatchText`) einmal gerechnet und nicht je Regel.
type RuleProbe = {
    Transaction: BankTransaction
    PayeeText: string
    MemoText: string
    CombinedText: string
}

let ruleProbeOf (transaction: BankTransaction) : RuleProbe =
    { Transaction = transaction
      PayeeText = getMatchText transaction Payee
      MemoText = getMatchText transaction Memo
      CombinedText = getMatchText transaction Combined }

/// Gilt der Betrag einer Regel für diesen Betrag? Auf den Cent, ohne Vorzeichen: eine Erstattung über denselben Betrag
/// zählt mit (ADR 0128 Punkt 4). Ohne Betrag gilt jeder.
let private amountMatches (ruleAmount: Money option) (booked: Money) : bool =
    match ruleAmount with
    | None -> true
    | Some amount -> abs booked.Amount = amount.Amount && booked.Currency = amount.Currency

/// Passt das Muster einer Regel, gleich bei welchem Betrag?
let private patternMatches (probe: RuleProbe) (compiled: CompiledRule) : bool =
    match compiled.Rule.TargetField with
    | Payee -> probe.PayeeText
    | Memo -> probe.MemoText
    | Combined -> probe.CombinedText
    |> compiled.Regex.IsMatch

/// Passt eine aktive Regel mit Muster und Betrag?
let private ruleMatches (probe: RuleProbe) (compiled: CompiledRule) : bool =
    compiled.Rule.Enabled
    && amountMatches compiled.Rule.Amount probe.Transaction.Amount
    && patternMatches probe compiled

/// Dasselbe Muster: gleiche Art, gleiches „Suchen in“, gleicher Text ohne Groß- und Kleinschreibung.
let private samePattern (a: Rule) (b: Rule) : bool =
    a.PatternType = b.PatternType
    && a.TargetField = b.TargetField
    && String.Equals(patternText a, patternText b, StringComparison.OrdinalIgnoreCase)

/// Bei gleichem Muster schlägt die Regel mit Betrag die ohne, ohne dass jemand gefragt wird.
let private winsByAmount (winner: Rule) (loser: Rule) : bool =
    winner.Amount.IsSome && loser.Amount.IsNone && samePattern winner loser

/// Wer schlägt wen (ADR 0128 Punkt 3): erst der Betrag bei gleichem Muster, sonst der gespeicherte Vorrang.
let private beats (precedence: Set<RuleId * RuleId>) (winner: Rule) (loser: Rule) : bool =
    winsByAmount winner loser
    || (not (winsByAmount loser winner) && precedence.Contains((winner.Id, loser.Id)))

/// Zuerst die mit Betrag, dann die ältere. So wählt BB unter Regeln mit derselben Kategorie.
let private preferenceOf (rule: Rule) = rule.Amount.IsNone, rule.CreatedAt

/// Der Gewinner unter den passenden Regeln: die, die jede andere mit anderer Kategorie schlägt (ADR 0128 Punkt 2).
let private decide (precedence: Set<RuleId * RuleId>) (matching: Rule list) : RuleDecision =
    let beatsAllRivals (rule: Rule) =
        matching |> List.forall (fun other -> other.CategoryId = rule.CategoryId || beats precedence rule other)
    match matching, matching |> List.filter beatsAllRivals |> List.sortBy preferenceOf with
    | [], _ -> NoRuleMatches
    | _, winner :: _ -> DecidedBy winner
    | _, [] -> Conflict matching

let private matchingRules (rules: CompiledRuleSet) (transaction: BankTransaction) : Rule list =
    rules.Compiled |> List.filter (ruleMatches (ruleProbeOf transaction)) |> List.map (fun compiled -> compiled.Rule)

/// Was die Regeln zu einem Umsatz sagen: keine, eine oder ein Konflikt (ADR 0128).
let classify (rules: CompiledRuleSet) (transaction: BankTransaction) : RuleDecision =
    matchingRules rules transaction |> decide rules.Precedence

/// Der Betrag einer Prüfung ohne Betrag. Der Betrag einer Regel ist immer größer als 0, es passen also nur Regeln ohne.
let noAmount : Money = { Amount = 0m; Currency = "EUR" }

/// Eine Buchung nur aus Payee, Memo und Betrag, für die Prüfungen außerhalb des Abrufs. Payee `null` ist kein Payee, Memo
/// `null` (über Remoting möglich) gilt als leer, sonst würfe `Regex.IsMatch` bei einer Regel auf das Memo. Der Zusatz
/// `, Ref: …` im gespeicherten Memo fällt weg, beim Abruf gibt es ihn noch nicht (categorization-sr0zs). Rein.
let entryProbe (payee: string) (memo: string) (amount: Money) : BankTransaction = {
    Id = TransactionId ""
    BookingDate = DateTime.MinValue
    Amount = amount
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
    Amount = None
    Enabled = true
    CreatedAt = DateTime.MinValue
    UpdatedAt = DateTime.MinValue
}

/// Greift ein Muster, mit dem Betrag der Regel als Bedingung, auf diese Buchung? Das Urteil „Greift auf diese Buchung“
/// im Formular aus einer Buchung (categorization-enp54): eine Regel aus genau diesem Muster, geprüft wie beim Abruf,
/// Payee und Memo getrennt. Ein ungültiges Muster ist `Error` mit Grund. Rein.
let patternMatchesEntry (check: RulePatternCheck) : Result<bool, string> =
    let entry = entryProbe check.Entry.Payee check.Entry.Memo check.Entry.Amount
    compileRule { ruleOfPattern check.Pattern check.PatternType check.TargetField with Amount = check.RuleAmount }
    |> Result.map (ruleMatches (ruleProbeOf entry))

/// Das Urteil, nachdem eine Buchung von Hand `categoryId` bekam: geben die Regeln sie schon, weicht nur der Betrag genau
/// einer Regel ab, oder bietet BB eine neue an? Ist eine Regel kaputt, gibt es kein „passt schon“. Rein.
let verdictFor (ruleSet: RuleSet) (entry: RuleSubject) (categoryId: YnabCategoryId) : RuleVerdict =
    match compileRuleSet ruleSet with
    | Error _ -> RuleVerdict.OfferNewRule
    | Ok rules ->
        let transaction = entryProbe entry.Payee entry.Memo entry.Amount
        let newAmount = { entry.Amount with Amount = abs entry.Amount.Amount }
        match classify rules transaction with
        | DecidedBy rule when rule.CategoryId = categoryId -> RuleVerdict.AlreadyFits
        | _ ->
            let probe = ruleProbeOf transaction
            let sameCategory =
                rules.Compiled
                |> List.filter (fun c -> c.Rule.Enabled && c.Rule.CategoryId = categoryId && patternMatches probe c)
                |> List.map (fun c -> c.Rule)
            match sameCategory with
            | [ { Amount = Some oldAmount } as rule ] when not (amountMatches rule.Amount transaction.Amount) && newAmount.Amount > 0m ->
                RuleVerdict.AdjustAmount (rule.Id, rule.Name, oldAmount, newAmount)
            | _ -> RuleVerdict.OfferNewRule

/// Die Regeln, die sich um eine Buchung ohne Kategorie streiten, und der Gewinner nach dem gespeicherten Vorrang, der
/// dann vorn steht. `None`, wenn höchstens eine Kategorie in Frage kommt oder allein der Betrag entscheidet (ADR 0128
/// Punkt 8). Rein.
let conflictFor (rules: CompiledRuleSet) (entry: BankTransaction) : (Rule list * RuleId option) option =
    let matching = matchingRules rules entry |> List.sortBy preferenceOf
    match decide Set.empty matching with
    | NoRuleMatches
    | DecidedBy _ -> None
    | Conflict _ ->
        match decide rules.Precedence matching with
        | DecidedBy winner -> Some (winner :: (matching |> List.filter (fun rule -> rule.Id <> winner.Id)), Some winner.Id)
        | NoRuleMatches
        | Conflict _ -> Some (matching, None)

/// Die offenen Konflikte einer Regel (ADR 0128 Punkt 6): aktive andere Regeln mit anderer Kategorie, die mit ihr auf
/// mindestens eine der `entries` passen, ohne dass Betrag oder Vorrang das Paar entscheidet. Rein.
let undecidedCollisions
    (precedence: Set<RuleId * RuleId>)
    (others: CompiledRule list)
    (entries: RuleProbe list)
    (rule: CompiledRule)
    : RuleCollision list =
    let isOpen (other: CompiledRule) =
        other.Rule.Id <> rule.Rule.Id
        && other.Rule.CategoryId <> rule.Rule.CategoryId
        && not (beats precedence rule.Rule other.Rule)
        && not (beats precedence other.Rule rule.Rule)
    match others |> List.filter isOpen with
    | [] -> []
    | rivals ->
        let matched = entries |> List.filter (fun entry -> ruleMatches entry rule)
        rivals
        |> List.choose (fun rival ->
            match matched |> List.filter (fun entry -> ruleMatches entry rival) with
            | [] -> None
            | shared ->
                let latest = shared |> List.maxBy (fun entry -> entry.Transaction.BookingDate)
                Some
                    { RuleCollision.RuleId = rival.Rule.Id
                      RuleName = rival.Rule.Name
                      CategoryId = rival.Rule.CategoryId
                      CategoryName = rival.Rule.CategoryName
                      SharedEntries = shared.Length
                      LatestPayee = latest.Transaction.Payee
                      LatestDate = latest.Transaction.BookingDate })

/// Classifies a list of transactions using the provided rules.
/// Purpose: Applies rules engine to all transactions and detects special patterns.
/// `now` is the review-step timestamp for any rule that matches (threaded through
/// rather than read via `DateTime.UtcNow` here, so classification stays pure and
/// testable; categorization-gdrx8 / ADR 0021).
/// Returns: List of SyncTransaction with categorization results.
let classifyTransactions
    (now: DateTime)
    (ruleSet: RuleSet)
    (transactions: BankTransaction list)
    : Result<SyncTransaction list, string list> =

    // Compile all rules first
    match compileRuleSet ruleSet with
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
                | DecidedBy matchedRule ->
                    {
                        Transaction = transaction
                        Status = if hasSpecialPattern then NeedsAttention else AutoCategorized
                        CategoryId = Some matchedRule.CategoryId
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
                // Ein Konflikt bleibt ohne Kategorie und ohne Spur, wie ohne Treffer. Das Durchgehen zeigt ihn.
                | NoRuleMatches
                | Conflict _ ->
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
