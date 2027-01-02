module Shared.Domain

open System

// ============================================
// Value Types
// ============================================

/// Represents a monetary amount with currency.
/// Purpose: Ensures currency is always associated with amounts to prevent conversion errors.
type Money = {
    /// The numeric amount (can be negative for expenses)
    Amount: decimal

    /// ISO 4217 currency code (e.g., "EUR", "USD")
    Currency: string
}

/// Kaufmännisch auf eine ganze Zahl, ein genauer Mittelwert weg von null (12,5 wird 13, -12,5 wird -13).
/// Von Hand über `Math.Floor`, damit .NET und Fable gleich rechnen: `Math.Round` auf decimal rundet im
/// Fable-Kompilat immer zur geraden Zahl, `MidpointRounding` wird dort verworfen (fable-library `Decimal.round`).
/// Auf Cent: `roundHalfUp (x * 100m) / 100m`.
let roundHalfUp (value: decimal) : decimal =
    let rounded = Math.Floor(abs value + 0.5m)
    if value < 0m then -rounded else rounded

/// Unique identifier for bank transactions from Comdirect.
/// Purpose: Prevents mixing transaction IDs with other ID types at compile time.
type TransactionId = TransactionId of string

/// Ein Nutzer von BudgetBuddy (ohne Anmeldung und Passwort). Name und Reihenfolge stehen in der Tabelle `users`
/// (`Server.UserStore`), in Ereignissen steht nur die Id.
type UserId = UserId of Guid

/// Ein Nutzer mit seinem heutigen Namen, in der Reihenfolge der Liste.
type User = { Id: UserId; Name: string }

// ============================================
// Import-Ids (BBs eigene Dublettenerkennung)
// ============================================

/// Präfix der BB-eigenen `import_id` (Comdirect-Import, Barbuchung; bis ynab-sync-h9s8f auch der Schlüssel gegen
/// Dubletten in YNAB). Erzeugt über `generateImportId`.
[<Literal>]
let ImportIdPrefix = "BB"

/// Erzeugt die Import-Id einer Buchung für BBs eigene Dublettenerkennung.
/// Format: "BB:{transactionId}" ohne Bindestriche. Die Grenze von 36 Zeichen stammt aus der YNAB-Zeit; diese
/// Funktion kürzt nicht.
let generateImportId (TransactionId txId) : string =
    let txIdNoDashes = txId.Replace("-", "")
    $"{ImportIdPrefix}:{txIdNoDashes}"

/// Unique identifier for categorization rules.
/// Purpose: Type-safe reference to rules in database and UI operations.
type RuleId = RuleId of Guid

/// Unique identifier for sync sessions.
/// Purpose: Tracks state across async TAN flow and multi-step sync process.
type SyncSessionId = SyncSessionId of Guid

/// YNAB account identifier.
/// Purpose: Identifies target account for transaction imports.
type YnabAccountId = YnabAccountId of Guid

/// YNAB category identifier.
/// Purpose: Maps transactions to budget categories during categorization.
type YnabCategoryId = YnabCategoryId of Guid

/// Die eigene Id eines Kontos im Kassenbuch (ADR 0016). Fremd-Ids wie die
/// `YnabAccountId` hängen als Verknüpfung daran, sind aber nicht die Id selbst. Steht in Shared, weil die
/// Split-Zeile (`SplitTarget.ToTransfer`) und die Sicht „Übertragsziele“ sie tragen (ADR 0118, ledger-pjqs6).
type LedgerAccountId = LedgerAccountId of Guid

// ============================================
// Bank Transaction (from Comdirect)
// ============================================

type BankTransaction = {
    Id: TransactionId
    BookingDate: DateTime
    Amount: Money
    Payee: string option
    Memo: string
    Reference: string  // Comdirect reference for dedup
    RawData: string    // Original JSON for debugging
}

// ============================================
// Transaction Status in Sync Flow
// ============================================

type TransactionStatus =
    | Pending           // Newly fetched, no categorization
    | AutoCategorized   // Rule applied automatically
    | NeedsAttention    // Special case (Amazon, PayPal)

type ExternalLink = {
    Label: string
    Url: string
}

/// The target of a single split line: a budget category, a transfer to another Kassenbuch
/// account (e.g. cash withdrawal at the till), or no target at all.
/// Purpose: the DU keeps the illegal "category AND transfer" state unrepresentable
/// (ADR 0006). "Neither" used to be unrepresentable too, but the mirror reads YNAB,
/// where an uncategorized split line is ordinary reality — so that case is now named
/// rather than forbidden. The transfer line stores the destination ACCOUNT; the
/// YNAB transfer payee_id is resolved only at push time (ADR 0006), never here.
type SplitTarget =
    /// Allocate this split line to a YNAB budget category.
    | ToCategory of categoryId: YnabCategoryId * categoryName: string
    /// Move this split line to another account (a transfer, no budget impact). Das Ziel ist das
    /// Kassenbuch-Konto (ADR 0118 Punkt 6, ledger-pjqs6), nicht mehr die YNAB-Konto-Id.
    | ToTransfer of accountId: LedgerAccountId * accountName: string
    /// No category and no transfer: an uncategorized split line, as YNAB allows it.
    /// Only the mirror produces this (BB's own split editor never does); it counts
    /// fully towards the split sum and is never dropped.
    | Uncategorized

/// Represents a single split within a transaction for multi-target allocation.
/// Purpose: Allows splitting a single bank transaction into multiple YNAB
/// categories and/or transfers (e.g. cashback: one category line + one transfer
/// line to the cash account).
type TransactionSplit = {
    /// The target of this split: a category or a transfer to another account.
    Target: SplitTarget
    /// The amount for this split (must sum to transaction total)
    Amount: Money
    /// Optional memo for this specific split
    Memo: string option
}

/// Why a proposed set of splits is structurally invalid.
/// Purpose: The shared smart-constructor `mkSplits` rejects invalid splits up front
/// so neither the client nor the server can build an illegal split (ADR 0006).
type SplitError =
    /// Fewer than the required two split lines were supplied.
    | TooFewLines of count: int
    /// The sign-correct sum of the split lines does not match the transaction total.
    | SumMismatch of expected: decimal * actual: decimal
    /// The split lines (or the total) mix more than one currency.
    | CurrencyMismatch

/// The amount still unallocated when `enteredLines` are subtracted from `total`.
/// A negative result means over-allocation (the entered lines exceed the total).
/// Used by the split editor in the client for the remaining amount.
let splitRemainder (total: Money) (enteredLines: TransactionSplit list) : decimal =
    total.Amount - (enteredLines |> List.sumBy (fun s -> s.Amount.Amount))

/// Smart-constructor for a set of splits. Enforces the structural invariants from
/// ADR 0006 so that an invalid split is unrepresentable at the boundary:
///   * at least two lines (a "split" of one line is not a split),
///   * one currency across the total and every line,
///   * the sign-correct sum of all lines (transfer lines included) equals the total exactly.
/// The "category and transfer at once" case is already unrepresentable in the
/// `SplitTarget` DU; an `Uncategorized` line counts towards the sum like any other.
/// Returns the validated splits unchanged on success.
let mkSplits (total: Money) (lines: TransactionSplit list) : Result<TransactionSplit list, SplitError> =
    if lines.Length < 2 then
        Error (TooFewLines lines.Length)
    elif lines |> List.exists (fun s -> s.Amount.Currency <> total.Currency) then
        Error CurrencyMismatch
    else
        let sum = lines |> List.sumBy (fun s -> s.Amount.Amount)
        if sum <> total.Amount then
            Error (SumMismatch (total.Amount, sum))
        else
            Ok lines

// ============================================
// Duplicate Detection (BudgetBuddy's pre-import analysis)
// ============================================

/// Indicates whether a transaction is a potential duplicate (BudgetBuddy's analysis BEFORE import)
type DuplicateStatus =
    | NotDuplicate
    | PossibleDuplicate
    | ConfirmedDuplicate

// ============================================
// Review Trail (categorization-gdrx8)
// ============================================
// Roman hat entschieden (2026-09-11), dass Regel-Vorschlag und Order-ID-Vorschlag beim
// Buchen als Ereignisfolge im Kassenbuch sichtbar werden ("Regel X: Lebensmittel", ADR 0021).
// Zwischen Abruf und Buchen (ADR 0093) hält die Review-Spur fest, wer wann welchen
// Kategorisierungs-Stand gesetzt hat; `recordComdirectPush` übersetzt sie in
// `EntryCategorizedByRule` / `EntryRecategorized`-Ereignisse mit diesen Zeitpunkten.

/// Wer einen Review-Schritt gesetzt hat: die Regel-Engine (mit Regel-Identität und
/// -Name, damit eine spätere Anzeige "Regel X: ..." nicht erst nachschlagen muss),
/// Roman selbst, oder der Order-ID-Abgleich (`OrderIdMatcher.applySuggestions`): eine Kategorie, die
/// beim Abruf aus der YNAB-Historie derselben Bestellung übernommen wurde, ohne dass
/// Roman oder eine Regel sie für DIESE Buchung getroffen hätte. Anzeigename
/// "Order-ID-Abgleich" (Entscheidung Roman, 2026-09-11).
type ReviewActor =
    | ByRule of ruleId: RuleId * ruleName: string
    | ByUser
    | ByOrderIdMatch of orderId: string

/// Ein einzelner Schritt in der Review-Spur einer SyncTransaction: ein vollständiger
/// Schnappschuss von Kategorie, Splits und PayeeOverride zum Zeitpunkt `At`, nicht nur
/// das geänderte Feld. So kann `ledger-qvt84` aus der Spur direkt eine Ereignisfolge
/// mit dem tatsächlichen historischen Zustand bauen.
type ReviewStep = {
    At: DateTime
    By: ReviewActor
    Category: YnabCategoryId option
    CategoryName: string option
    Splits: TransactionSplit list option
    PayeeOverride: string option
}

type SyncTransaction = {
    Transaction: BankTransaction
    Status: TransactionStatus
    CategoryId: YnabCategoryId option
    CategoryName: string option
    MatchedRuleId: RuleId option
    PayeeOverride: string option
    ExternalLinks: ExternalLink list
    /// BudgetBuddy's pre-import duplicate detection (analyzed BEFORE sending to YNAB)
    DuplicateStatus: DuplicateStatus
    /// Optional list of splits for multi-category transactions.
    /// None = single category transaction (uses CategoryId)
    /// Some [] = invalid state (splits must have at least 2 items)
    /// Some [split1; split2; ...] = split transaction (splits must sum to transaction amount)
    Splits: TransactionSplit list option
    /// If set, this transaction's category was suggested based on another transaction with the same Amazon Order ID
    SuggestedByOrderId: string option
    /// Die Review-Spur: älteste Entscheidung zuerst, damit die Reihenfolge direkt in
    /// Ereignis-Reihenfolge übersetzbar ist (categorization-gdrx8, ADR 0021).
    ReviewSteps: ReviewStep list
}

/// Hängt einen Review-Schritt an, der den aktuellen Kategorisierungs-Stand von `tx`
/// (CategoryId, CategoryName, Splits, PayeeOverride) mit Zeitpunkt und Herkunft
/// festhält. Eine Wiederholung mit unverändertem Kategorie-/Split-/PayeeOverride-Stand
/// erzeugt bewusst keinen neuen Eintrag (sonst würde jeder erneute Aufruf mit
/// identischem Ergebnis, z. B. ein wiederholtes `categorizeTransaction` auf denselben
/// Wert, die Spur unnötig aufblähen). `CategoryName` fließt nicht in den Vergleich ein:
/// sie ist ein Anzeige-Cache der Kategorie-Id, keine eigene Fachentscheidung.
let appendReviewStep (at: DateTime) (by: ReviewActor) (tx: SyncTransaction) : SyncTransaction =
    let candidate = {
        At = at
        By = by
        Category = tx.CategoryId
        CategoryName = tx.CategoryName
        Splits = tx.Splits
        PayeeOverride = tx.PayeeOverride
    }
    match List.tryLast tx.ReviewSteps with
    | Some last
        when last.Category = candidate.Category
          && last.Splits = candidate.Splits
          && last.PayeeOverride = candidate.PayeeOverride ->
        tx
    | _ ->
        { tx with ReviewSteps = tx.ReviewSteps @ [ candidate ] }

// ============================================
// Categorization Rules
// ============================================

type PatternType =
    | Regex
    | Contains
    | Exact

type TargetField =
    | Payee
    | Memo
    | Combined  // Searches both payee and memo

type Rule = {
    Id: RuleId
    Name: string
    Pattern: string
    PatternType: PatternType
    TargetField: TargetField
    CategoryId: YnabCategoryId
    CategoryName: string  // Cached for display
    PayeeOverride: string option
    /// Die Regel greift nur bei genau diesem Betrag, auf den Cent und ohne Vorzeichen (ADR 0128). Immer größer als 0;
    /// `None` heißt jeder Betrag.
    Amount: Money option
    Enabled: bool
    CreatedAt: DateTime
    UpdatedAt: DateTime
}

/// Mehrfacher Leerraum als ein Leerzeichen, am Rand keiner.
let compressWhitespace (text: string) : string =
    System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ").Trim()

/// Der Text eines Musters, wie er zählt: bei „Enthält“ und „Exakt“ mit einfachem Leerraum, ein Regex bleibt, wie es ist.
let rulePatternText (rule: Rule) : string =
    match rule.PatternType with
    | Regex -> rule.Pattern
    | Contains
    | Exact -> compressWhitespace rule.Pattern

/// Schlägt `winner` die Regel `loser` allein durch den Betrag (ADR 0128 Punkt 3)? Bei gleichem Muster (gleiche Art, gleiches
/// „Suchen in“, gleicher Text ohne Groß- und Kleinschreibung) gewinnt die Regel mit Betrag gegen die ohne. Engine und
/// Formular lesen beide diese Regel.
let ruleWinsByAmount (winner: Rule) (loser: Rule) : bool =
    winner.Amount.IsSome
    && loser.Amount.IsNone
    && winner.PatternType = loser.PatternType
    && winner.TargetField = loser.TargetField
    && (rulePatternText winner).ToLowerInvariant() = (rulePatternText loser).ToLowerInvariant()

/// Die Obergrenze für den Betrag einer Regel in Euro, wie bei den Beträgen im Budget.
let MaxRuleAmount = 1000000m

/// Was am Betrag einer Regel nicht gilt (größer als 0, höchstens `MaxRuleAmount`), oder `None`. Formular und Server lesen
/// beide diese Grenzen.
let ruleAmountProblem (amount: decimal) : string option =
    if amount <= 0m then Some "Der Betrag der Regel muss größer als 0 sein"
    elif amount > MaxRuleAmount then Some "Der Betrag der Regel geht höchstens bis 1.000.000,00 €"
    else None

/// Der Sortierschlüssel eines Namens auf Deutsch: ohne Groß- und Kleinschreibung, Umlaute und die häufigsten Akzente wie ihr
/// Grundbuchstabe, „ß“ wie „ss“. „Ärzte“ steht damit vor „Zoo“, unter .NET wie im Browser. Andere Zeichen („š“) stehen hinten.
let germanSortKey (text: string) : string =
    let fold (c: char) =
        match c with
        | 'ä' | 'à' | 'á' | 'â' -> "a"
        | 'ö' | 'ò' | 'ó' | 'ô' -> "o"
        | 'ü' | 'ù' | 'ú' | 'û' -> "u"
        | 'é' | 'è' | 'ê' | 'ë' -> "e"
        | 'ç' -> "c"
        | 'ß' -> "ss"
        | other -> string other
    text.ToLowerInvariant() |> Seq.map fold |> String.concat ""

/// Vorrang eines Paars von Regeln (ADR 0128): passen beide auf eine Buchung, gewinnt `Winner`. Je Paar gibt es höchstens
/// eine Richtung.
type RulePrecedence = {
    Winner: RuleId
    Loser: RuleId
}

/// Wie die Regel, die gerade gespeichert wird, gegen eine andere steht.
[<RequireQualifiedAccess>]
type PrecedenceOutcome =
    | Wins
    | Loses

/// Die Antwort auf „Welche Regel gewinnt?“ beim Speichern, aus Sicht der gespeicherten Regel. Eine neue Regel hat im
/// Client noch keine Id, deshalb steht hier nur die andere.
type PrecedenceAnswer = {
    Against: RuleId
    Outcome: PrecedenceOutcome
}

/// Eine neue Regel.
/// `Enabled`: der Schalter „Regel aktiv“ im Formular, beim Anlegen vorbelegt mit an (categorization-n3sxw).
/// `Precedence`: die Antworten auf einen gemeldeten Konflikt (`RulesError.PrecedenceUndecided`), sonst leer.
type NewRule = {
    Name: string
    Pattern: string
    PatternType: PatternType
    TargetField: TargetField
    CategoryId: YnabCategoryId
    PayeeOverride: string option
    Amount: Money option
    Enabled: bool
    Precedence: PrecedenceAnswer list
}

/// „Rückgängig“ nach dem Löschen einer Regel (categorization-n3sxw): die gelöschte Regel kommt mit allen Feldern
/// (auch Payee-Override, Betrag und aktiv/inaktiv) und derselben Id zurück, ihr Vorrang gilt damit wieder.
type RuleRestore = {
    Rule: Rule
}

/// Was eine Änderung mit dem PayeeOverride einer Regel macht. Ein eigener Typ, weil `None`
/// beim Umschalten von Enabled "nicht anfassen" heißt und im Dialog "entfernen".
[<RequireQualifiedAccess>]
type PayeeOverrideChange =
    | Keep
    | Set of string
    | Remove

/// Was eine Änderung mit dem Betrag einer Regel macht, ausdrücklich wie `PayeeOverrideChange`.
[<RequireQualifiedAccess>]
type RuleAmountChange =
    | Keep
    | Set of Money
    | Remove

/// Eine Änderung an einer Regel. `None` heißt je Feld: Wert behalten. `Precedence`: Antworten auf einen gemeldeten
/// Konflikt oder ein umgekehrter Vorrang, gespeichert zusammen mit der Regel.
type RuleChange = {
    Id: RuleId
    Name: string option
    Pattern: string option
    PatternType: PatternType option
    TargetField: TargetField option
    CategoryId: YnabCategoryId option
    PayeeOverride: PayeeOverrideChange
    Amount: RuleAmountChange
    Enabled: bool option
    Precedence: PrecedenceAnswer list
}

/// Ein offener Konflikt beim Speichern einer Regel (ADR 0128 Punkt 6): `Rule…` nennt die andere Regel mit ihrer Kategorie,
/// dazu die Buchungen im Kassenbuch, auf die beide passen.
type RuleCollision = {
    RuleId: RuleId
    RuleName: string
    CategoryId: YnabCategoryId
    CategoryName: string
    SharedEntries: int
    /// Payee und Datum der jüngsten gemeinsamen Buchung.
    LatestPayee: string option
    LatestDate: DateTime
}

/// Nimmt `setRulePrecedence` zurück: der Vorrang von `Winner` gegen `Losers` fällt weg, `Previous` (die Antwort von
/// `setRulePrecedence`) gilt wieder.
type PrecedenceUndo = {
    Winner: RuleId
    Losers: RuleId list
    Previous: RulePrecedence list
}

/// Eine Buchung ohne Kategorie, auf die Regeln mit verschiedenen Kategorien passen (ADR 0128 Punkt 8).
type EntryRuleConflict = {
    EntryId: Guid
    /// Alle passenden Regeln. Mit gespeichertem Vorrang steht der Gewinner vorn.
    Rules: ConflictingRule list
    /// Der Gewinner nach dem gespeicherten Vorrang. `None`: BB muss noch fragen.
    Winner: RuleId option
}

and ConflictingRule = {
    RuleId: RuleId
    RuleName: string
    CategoryId: YnabCategoryId
    CategoryName: string
}

/// Was eine Buchung den Regeln zeigt: Payee, Memo und Betrag mit Vorzeichen.
type RuleSubject = {
    Payee: string
    Memo: string
    Amount: Money
}

/// Greift dieses Muster, mit diesem Betrag als Bedingung, auf die Buchung? `RuleAmount = None` heißt jeder Betrag.
type RulePatternCheck = {
    Pattern: string
    PatternType: PatternType
    TargetField: TargetField
    RuleAmount: Money option
    Entry: RuleSubject
}

/// Das Urteil der Regeln, nachdem eine Buchung von Hand eine Kategorie bekam (ADR 0128).
[<RequireQualifiedAccess>]
type RuleVerdict =
    /// Die Regeln geben der Buchung schon diese Kategorie.
    | AlreadyFits
    /// Keine Regel gibt sie: BB bietet eine neue an.
    | OfferNewRule
    /// Genau eine Regel passt auf Muster und Kategorie, nur ihr Betrag weicht ab. `newAmount` ohne Vorzeichen.
    | AdjustAmount of ruleId: RuleId * ruleName: string * oldAmount: Money * newAmount: Money

/// Die heutige Kategorie einer Buchung, die eine Regel kategorisiert hat.
[<RequireQualifiedAccess>]
type RuleHitCategory =
    | Category of YnabCategoryId * name: string
    | Split
    | NoCategory

/// Eine Buchung, die eine Regel kategorisiert hat.
type RuleHit = {
    EntryId: Guid
    Date: DateTime
    Payee: string option
    Amount: Money
    /// Die heutige Kategorie, mit heutigem Namen.
    Category: RuleHitCategory
    /// Trägt die Buchung heute eine andere Kategorie, als die Regel ihr gab?
    Changed: bool
}

/// Die Treffer einer Regel aus den Ereignissen `EntryCategorizedByRule` (ADR 0128 Punkt 9), ohne gelöschte Buchungen.
type RuleHitSummary = {
    RuleId: RuleId
    Count: int
    /// Wie viele davon heute eine andere Kategorie tragen.
    ChangedCount: int
    /// Das jüngste Buchungsdatum.
    LastDate: DateTime
    /// Die letzten fünf nach Buchungsdatum, die jüngste zuerst.
    Latest: RuleHit list
    /// Von jeder Kategorie, die Treffer heute tragen, die letzten drei, die jüngste zuerst: „Letzte Buchungen“ einer
    /// Kategorie fände sonst nichts, wenn die letzten fünf alle geändert sind.
    LatestPerCategory: RuleHit list
}

/// Eine Regel ohne Treffer fehlt in `Rules`. `CountedSince`: Berliner Kalendertag des ältesten
/// `EntryCategorizedByRule`, `None` ohne ein einziges.
type RuleHits = {
    CountedSince: DateTime option
    Rules: RuleHitSummary list
}

// ============================================
// YNAB Types
// ============================================

type YnabAccount = {
    Id: YnabAccountId
    Name: string
    Balance: Money
    /// YNAB's `on_budget` flag: true for budget accounts (cash, checking),
    /// false for tracking/off-budget accounts (savings, assets). The Kassenbuch's transfer
    /// pickers read `getTransferTargets` since ledger-fb961, filtered on the server.
    OnBudget: bool
    /// YNAB's `closed` flag: a closed account is hidden from selection.
    Closed: bool
}

/// Ein Eintrag der Sicht „Übertragsziele“ (ledger-pjqs6, ADR 0118): ein offenes Kassenbuch-Konto im Budget, auf das
/// eine Split-Zeile übertragen kann. `AccountId` ist das Ziel der Split-Zeile. `YnabAccountId` dient nur dazu, das
/// Quick-Add-Konto aus den Einstellungen wiederzufinden (die Einstellung bleibt eine YNAB-Konto-Id, ADR 0119 Punkt 7);
/// `None` für ein Konto ohne YNAB-Verknüpfung.
type TransferTargetView = {
    AccountId: LedgerAccountId
    Name: string
    /// Der Stand aus dem Kassenbuch.
    Balance: Money
    YnabAccountId: YnabAccountId option
}

type YnabCategory = {
    Id: YnabCategoryId
    Name: string
    GroupName: string
    /// Verfügbar der Kategorie im laufenden Monat (Berliner Kalender), rechts im Kategorie-Picker: BBs Wert wie auf der
    /// Budget-Seite, aus dem gespeicherten Stand des Monats (budgeting-h5n8x). `None`, wenn es für den Monat keinen
    /// lesbaren Stand gibt. „Inflow: Ready to Assign“ trägt BBs Zu verteilen.
    Available: Money option
}

/// YNAB's internal category group; its categories' `balance` values are not normal
/// per-category Availables.
[<Literal>]
let internalMasterGroupName = "Internal Master Category"

/// The internal "Ready to Assign" inflow category. Its own `balance` from the
/// /categories endpoint is an internal accumulator (can read as a huge number),
/// NOT the real Ready-to-Assign — that is the month's `to_be_budgeted`.
[<Literal>]
let readyToAssignCategoryName = "Inflow: Ready to Assign"

/// Blendet die YNAB-Interna aus der Kategorieauswahl aus: eine Kategorie der Gruppe
/// "Internal Master Category" bleibt nur, wenn sie "Inflow: Ready to Assign" ist.
/// Erkennung über die Gruppe, nicht über den Namen allein. Reihenfolge unverändert.
let withoutInternalCategories (categories: YnabCategory list) : YnabCategory list =
    categories
    |> List.filter (fun c ->
        c.GroupName <> internalMasterGroupName || c.Name = readyToAssignCategoryName)

// ============================================
// Sync Session
// ============================================

type SyncSessionStatus =
    | AwaitingBankAuth      // Need to start Comdirect OAuth
    | AwaitingTan           // Waiting for user to confirm TAN
    | FetchingTransactions  // Abruf bei der Bank und Buchen ins Kassenbuch (bis banking-import-h71zn hieß das Buchen ImportingToYnab)
    | Completed             // Done
    | Failed of string      // Error occurred

/// Wer einen Abruf auslöste (ADR 0093 Punkt 10): Roman mit „Abrufen“ oder der Zeitplan
/// (banking-import-t4raw, ADR 0093 Punkt 9).
type SyncTrigger =
    | Manual
    | Scheduled

/// Die Zahlen eines Abrufs mit Buchen (ADR 0093 Punkt 10). `NewEntries` zählt jede neu ins
/// Kassenbuch gebuchte Buchung, auch die wartenden; `ByRule`, `ByOrderId` und
/// `WithoutCategory` teilen sie auf. `FutureDated` zählt die abgerufenen Umsätze mit
/// einem Buchungsdatum nach dem Berliner Tag: der Abruf bucht sie erst, wenn ihr Tag da ist. `VanishedKeys` zählt bei der ING die Schlüssel gebuchter Buchungen im Prüfbereich, die im
/// Abruf fehlen (ADR 0102 Punkt 4, banking-import-qyasr); bei Comdirect immer 0. Es steht nicht im Ergebnissatz. Das
/// ist der Bestand je Lauf, nicht die neu verschwundenen: ein Schlüssel zählt in jedem Lauf wieder, bis sein Tag den
/// Prüfbereich verlässt.
type FetchCounts = {
    NewEntries: int
    ByRule: int
    ByOrderId: int
    WithoutCategory: int
    SafeDuplicatesSkipped: int
    Held: int
    FutureDated: int
    VanishedKeys: int
}

let emptyFetchCounts : FetchCounts = {
    NewEntries = 0
    ByRule = 0
    ByOrderId = 0
    WithoutCategory = 0
    SafeDuplicatesSkipped = 0
    Held = 0
    FutureDated = 0
    VanishedKeys = 0
}

/// Die Summe zweier Zahlenblöcke, Feld für Feld.
let addFetchCounts (a: FetchCounts) (b: FetchCounts) : FetchCounts = {
    NewEntries = a.NewEntries + b.NewEntries
    ByRule = a.ByRule + b.ByRule
    ByOrderId = a.ByOrderId + b.ByOrderId
    WithoutCategory = a.WithoutCategory + b.WithoutCategory
    SafeDuplicatesSkipped = a.SafeDuplicatesSkipped + b.SafeDuplicatesSkipped
    Held = a.Held + b.Held
    FutureDated = a.FutureDated + b.FutureDated
    VanishedKeys = a.VanishedKeys + b.VanishedKeys
}

/// Eine Bank im Abruflauf (ADR 0103). Ein Lauf fragt erst die ING, dann Consors (nur den Depotbestand, ADR 0126), dann
/// Comdirect.
[<RequireQualifiedAccess>]
type ImportBank =
    | Comdirect
    | Ing
    | Consors

/// Name einer Bank in Meldungen und Log.
let importBankName (bank: ImportBank) : string =
    match bank with
    | ImportBank.Comdirect -> "Comdirect"
    | ImportBank.Ing -> "ING"
    | ImportBank.Consors -> "Consors"

/// Name einer Bank mitten im Satz, mit weiblichem Artikel davor („Die Consorsbank verlangt eine TAN.“).
let importBankInSentence (bank: ImportBank) : string =
    match bank with
    | ImportBank.Comdirect -> "Comdirect"
    | ImportBank.Ing -> "ING"
    | ImportBank.Consors -> "Consorsbank"

/// Warum ein Lauf eine Bank übersprungen hat.
type BankSkipReason =
    /// Keine Zugangsdaten (Comdirect auch: keine Konto-Id; ING auch: kein FinTS-Dienst, weder Importkonto noch Depot;
    /// Consors auch: kein FinTS-Dienst, kein Depot).
    | NotSetUp
    /// Nur Comdirect, nur der automatische Abruf: keine aktive Verbindung, also keine Challenge.
    | NotConnected
    /// Nur ING und Consors: eine Sperre nach Anmeldeablehnung verhindert den Aufruf. Die Meldung ist der feste Satz zur
    /// Sperre.
    | LoginBlocked of message: string
    /// Nur Consors: „TAN nötig“ (ADR 0126 Punkt 4). BB fragt die Bank nicht, bis Roman eine TAN eingibt. Auch das
    /// Ergebnis des Laufs, in dem die Bank die TAN verlangt hat.
    | TanNeeded

/// Der Satz zu „TAN nötig“.
let consorsTanNeededText = "Die Consorsbank verlangt eine TAN."

/// Was eine Bank in einem Lauf ergab. `BankRan`: die Bank wurde gefragt, mit den Zahlen des Gebuchten und einem
/// Problem als festem Satz, wenn etwas scheiterte (die Zahlen zählen dann nur, was trotzdem gebucht wurde).
type BankOutcome =
    | BankRan of counts: FetchCounts * problem: string option
    | BankSkipped of BankSkipReason

/// Eine Bank und ihr Ergebnis in einem Lauf.
type BankFetch = {
    Bank: ImportBank
    Outcome: BankOutcome
}

/// Die Summe über die gelaufenen Banken: `SyncSession.Counts` (ADR 0103 Punkt 2). Rein.
let totalCounts (banks: BankFetch list) : FetchCounts =
    banks
    |> List.fold
        (fun sum bank ->
            match bank.Outcome with
            | BankRan (counts, _) -> addFetchCounts sum counts
            | BankSkipped _ -> sum)
        emptyFetchCounts

/// Ein Abruflauf (ADR 0103): eine Sitzung über alle Banken. `Counts` ist die Summe über `Banks`.
type SyncSession = {
    Id: SyncSessionId
    StartedAt: DateTime
    CompletedAt: DateTime option
    Status: SyncSessionStatus
    Trigger: SyncTrigger
    Counts: FetchCounts
    /// Je Bank ihr Ergebnis, in der Reihenfolge des Laufs (ING, Consors, Comdirect). Wartet Comdirect auf die TAN,
    /// fehlt ihr Eintrag noch. Eine Sitzung von vor ADR 0103 liest sich als ein Comdirect-Eintrag, eine von vor
    /// banking-import-khyrs hat keinen Eintrag für Consors.
    Banks: BankFetch list
}

/// Antwort von `startSync`: der Server entscheidet über die TAN (ADR 0071 Punkt 6). Ohne
/// TAN läuft der Abruf samt Buchen im Aufruf, `Fetched` trägt die beendete Sitzung.
type SyncStart =
    | TanRequired of SyncSession
    | Fetched of SyncSession

// ============================================
// Settings/Configuration
// ============================================

type ComdirectSettings = {
    ClientId: string
    ClientSecret: string
    Username: string
    Password: string
    /// Darf im Speicher fehlen. Dann melden `startSync` und der Verbindungstest das konkret, an die
    /// Bank geht kein leerer Wert.
    AccountId: string option
}

type SyncSettings = {
    DaysToFetch: int  // How many days back to fetch
    /// Automatisch abrufen (ADR 0093 Punkt 9), Vorgabe an.
    AutoFetchEnabled: bool
    /// Abstand der automatischen Abrufe in Minuten, 60 bis 1440, Vorgabe 360.
    AutoFetchIntervalMinutes: int
}

/// Vorgaben des automatischen Abrufs, auch für gespeicherte Einstellungen ohne die Schlüssel.
let defaultAutoFetchEnabled = true
let defaultAutoFetchIntervalMinutes = 360

// ============================================
// Banken per FinTS: Sperre und Depots (ADR 0102, ADR 0117, ADR 0126)
// ============================================

/// Art einer Anmeldeablehnung (ADR 0102 Punkt 6, Nachtrag 2026-11-22; Consors ebenso, ADR 0126 Punkt 5).
type LoginRejectionKind =
    /// Code 9942: Passwort falsch. Nur „Zugangsdaten speichern“ hebt die Sperre auf.
    | WrongPassword
    /// Jede andere Ablehnung beim Dialogaufbau. Bei der ING meist der fällige Log-in nach 90 Tagen.
    | LoginRefused

/// Sperre einer Bank nach Anmeldeablehnung: solange sie steht, ruft BB die Bank nicht von selbst an. Lebt je Bank in den
/// Einstellungen und übersteht einen Neustart.
type BankLoginBlock = {
    Kind: LoginRejectionKind
    Codes: string list
    RejectedAt: DateTime
}

/// Der Satz zu einem abgelehnten Passwort (9942), für die ING und Consors derselbe.
let private wrongPasswordText (bank: ImportBank) : string =
    let name = importBankInSentence bank
    $"Die {name} hat das Passwort abgelehnt (Code 9942). Trag das Passwort fürs Online-Banking neu ein und speichere es. "
    + $"Bis dahin fragt BB die {name} nicht an, damit kein weiterer Fehlversuch den Zugang sperrt."

/// Anfang jeder Meldung der Validierung zur PIN („Das Passwort hat mindestens 5 Zeichen.“). Die Sätze sagen „Passwort“ wie
/// das Feld der Karte, das Meldungen mit diesem Anfang zeigt.
let fintsPinErrorPrefix = "Das Passwort "

/// Anfang einer Meldung der Validierung zu einem gewählten Depot: „Depot …1234: “ mit den letzten vier Ziffern der
/// Depotnummer. Die Karte der Bank stellt die Meldung ans Depot (Feld „Name im Kassenbuch“).
let depotErrorPrefix (key: string) : string = $"Depot …{key}: "

/// Ein Depot aus der Kontenliste einer Bank im Verbindungstest (banking-import-h6qw5, ADR 0117 Punkt 2). Ohne Depotnummer
/// und ohne IBAN (die IBAN enthält die Depotnummer): `Key` sind die letzten vier Ziffern der Depotnummer, Schlüssel zum
/// Speichern und Anzeige „…1234“. `Product` ist der Produktname aus der Kontenliste. `LedgerAccountName`: der Name des
/// Kontos im Kassenbuch, falls das Depot dort schon eingerichtet ist.
type DepotOffer = {
    Key: string
    Product: string
    LedgerAccountName: string option
}

/// Die Wahl eines Depots beim Speichern: Schlüssel (letzte vier Ziffern der Depotnummer) und der Name des neuen Kontos
/// im Kassenbuch. Den Namen braucht nur ein Depot, das noch kein Konto hat.
type DepotChoice = {
    ChoiceKey: string
    ChoiceName: string
}

/// Ein gewähltes Depot in der Sicht der Einstellungen, ohne Depotnummer: der Produktname aus der Kontenliste („Depot“,
/// wenn sie das Depot nicht mehr nennt), die letzten vier Ziffern und der Name des Kontos im Kassenbuch.
type ChosenDepot = {
    DepotLabel: string
    DepotKey: string
    DepotAccountName: string
}

// ============================================
// Consors-Depot per FinTS (ADR 0126, banking-import-khyrs)
// ============================================

/// `place` nennt, wo „Verbindung testen“ steht.
let private consorsRejectedText (place: string) (block: BankLoginBlock) : string =
    match block.Kind with
    | WrongPassword -> wrongPasswordText ImportBank.Consors
    | LoginRefused ->
        let codes = String.concat ", " block.Codes
        $"Die Consorsbank hat die Anmeldung abgelehnt (Code {codes}). Prüfe den Zugang im Online-Banking und tippe danach "
        + $"{place}auf „Verbindung testen“. Bis dahin ruft BB das Depot nicht ab."

/// Die Meldung zu einer Ablehnung oder Sperre bei Consors. Anders als bei der ING hebt „Abrufen“ keine Sperre auf.
let consorsLoginRejectedText (block: BankLoginBlock) : string = consorsRejectedText "in den Einstellungen " block

/// Dieselbe Meldung in der Karte Consors, dort steht der Knopf direkt darunter.
let consorsLoginRejectedInCardText (block: BankLoginBlock) : string = consorsRejectedText "" block

/// Meldungen der Validierung zur Kennung bei Consors. Die Karte stellt sie ans Feld „Kontonummer mit
/// Berechtigtennummer“.
let consorsUserIdMissingText = "Die Kontonummer mit Berechtigtennummer fehlt."
let consorsUserIdInvalidText = "Die Kontonummer mit Berechtigtennummer besteht nur aus Ziffern."

/// Die Meldung zu einer TAN, die keine sein kann. BB fragt die Bank damit nicht.
let consorsTanInvalidText = "Die TAN besteht aus 4 bis 9 Ziffern."

/// Eingabe der Zugangsdaten bei Consors: Kontonummer mit Berechtigtennummer und die PIN vom Online-Banking. Leere Felder
/// behalten den gespeicherten Wert.
type ConsorsCredentials = {
    UserId: string
    Pin: string
}

/// Client-Sicht auf die Consors-Einstellungen: Kennung und PIN existieren hier nicht, nur ob sie gesetzt sind. Sperre und
/// „TAN nötig“ stehen nur nach einem Schreibfehler zugleich, dann geht die Sperre vor. Das Ergebnis des letzten Laufs steht in `SyncSession.Banks`.
type ConsorsSettingsView = {
    HasUser: bool
    HasPin: bool
    /// Das gewählte Depot, für das BB beim Abrufen den Bestand holt.
    Depot: ChosenDepot option
    LoginBlock: BankLoginBlock option
    /// „TAN nötig“ (ADR 0126 Punkt 4). Bis zu einer angenommenen TAN fragt BB Consors nicht an.
    TanNeeded: bool
    /// Falsch, wenn der Server keinen FinTS-Dienst kennt (`FINTS_SIDECAR_URL` fehlt). Dann ist Consors abgeschaltet.
    SidecarConfigured: bool
}

/// Was beim Anmelden mit TAN aus dem Depotbestand wurde. Die TAN gilt für einen Aufruf: ist ein Depot gewählt, holt er
/// den Bestand, sonst die Kontenliste.
type ConsorsHoldings =
    /// Der Aufruf holte die Kontenliste, keinen Bestand.
    | HoldingsNotAsked
    | HoldingsRecorded
    /// Angemeldet, aber ohne Bestand im Kassenbuch. Ein fester Satz.
    | HoldingsFailed of problem: string

/// Antwort auf „Verbindung testen“ und „Mit TAN anmelden“. „TAN nötig“ ist eine Antwort der Bank, kein Fehler; die
/// Sperre und unklare Ausgänge kommen als `SettingsError`.
type ConsorsConnection =
    /// Angemeldet: die Depots zur Auswahl ohne Depotnummer (nach einer TAN mit gewähltem Depot aus der zuletzt
    /// gelieferten Kontenliste).
    | ConsorsConnected of offered: DepotOffer list * holdings: ConsorsHoldings
    /// „TAN nötig“. Stand der Zustand schon, ging kein Aufruf an die Bank.
    | ConsorsTanNeeded
    /// Die Bank hat die eingegebene TAN abgelehnt. „TAN nötig“ bleibt, BB wiederholt nichts.
    | ConsorsTanRejected

// ============================================
// ING per FinTS (ADR 0102, banking-import-jjwms)
// ============================================

/// Art eines ING-Kontos (banking-import-pf5n2). Sie bestimmt das Abruffenster: Girokonto höchstens 89 Tage,
/// Extra-Konto höchstens 365 (ADR 0102 Punkt 7). Festgelegt aus der Produktbezeichnung beim Speichern.
type IngAccountKind =
    | IngGiro
    | IngExtra

/// Die Art eines ING-Kontos aus seiner Produktbezeichnung (Live-Befund y7m4r: der Kontotyp in HIUPD ist leer, nur die
/// Bezeichnung unterscheidet). „Extra“ in der Bezeichnung heißt Extra-Konto, alles andere gilt als Girokonto: das
/// kürzere Fenster (89 Tage) ist der sichere Fall, mehr verlangt die ING bei einem Girokonto nicht. In Shared, weil die
/// Karte ING ein gespeichertes Konto sofort so zeigt wie der Server (banking-import-n4z2a).
let ingAccountKindOf (productName: string) : IngAccountKind =
    let name = productName |> Option.ofObj |> Option.defaultValue ""
    if name.Contains("extra", StringComparison.OrdinalIgnoreCase) then IngExtra else IngGiro

/// Meldung der Validierung, wenn die Benutzerkennung der ING fehlt. Die Karte ING stellt sie ans Feld Benutzername.
let ingUserIdMissingText = "Die Benutzerkennung fehlt."

/// Anfang einer Meldung der Validierung zu einem gewählten Importkonto: „Konto <Position>: “, die Position zählt ab 1 in
/// der Reihenfolge der Wahl. Die Karte ING stellt die Meldung ans Konto.
let ingAccountErrorPrefix (position: int) : string = $"Konto {position}: "

/// Ein Importkonto der ING: das ING-Konto (IBAN), seine Bezeichnung aus der Kontenliste der ING, seine Art, das
/// YNAB-Zielkonto und der Stichtag, ab dem BB Umsätze übernimmt. Höchstens zwei (Girokonto, Extra-Konto).
type IngImportAccount = {
    Iban: string
    Label: string
    Kind: IngAccountKind
    YnabAccountId: YnabAccountId
    StartDate: DateTime
}

/// Die Wahl eines Importkontos beim Speichern. Der Server prüft jedes Feld (`saveIngImportAccounts`), die
/// Bezeichnung nimmt er aus der zuletzt gelieferten Kontenliste.
type IngImportAccountChoice = {
    Iban: string
    /// Die YNAB-Konto-Id als Text, der Server prüft, ob sie eine Guid ist.
    YnabAccountId: string
    StartDate: DateTime option
}

/// Ein Konto aus der Kontenliste der ING (Verbindungstest). `StatementsAllowed`: die ING erlaubt für dieses
/// Konto den Umsatzabruf als CAMT (HKCAZ), nur solche Konten sind als Importkonto wählbar.
type IngBankAccount = {
    Iban: string
    ProductName: string
    StatementsAllowed: bool
}

/// Höchstens drei Depots der ING (banking-import-h6qw5), so viele hat die Kontenliste heute.
let ingMaxDepots = 3

/// Antwort des Verbindungstests ING: die Konten ohne die Depots und die Depots als Sicht ohne Nummer.
type IngConnectionTest = {
    BankAccounts: IngBankAccount list
    OfferedDepots: DepotOffer list
}

/// Eingabe von „Konten speichern“ der Karte ING: Importkonten und Depots in einem Aufruf.
type IngImportSelection = {
    ImportAccounts: IngImportAccountChoice list
    ImportDepots: DepotChoice list
}

/// Die Meldung zu einer Ablehnung oder Sperre der ING. Die eine Übersetzung, Server und Client nutzen sie.
let ingLoginRejectedText (block: BankLoginBlock) : string =
    match block.Kind with
    | WrongPassword -> wrongPasswordText ImportBank.Ing
    | LoginRefused ->
        let codes = String.concat ", " block.Codes
        $"Die ING hat die Anmeldung abgelehnt (Code {codes}). Meist fehlt ein Log-in in der ING-App oder im "
        + "Online-Banking in den letzten 90 Tagen. Melde dich dort einmal an und tippe danach auf „Verbindung testen“ oder "
        + "„Abrufen“. Bis dahin ruft BB die ING nicht automatisch ab."

/// Die ING-Einstellungen samt Zugangsdaten. Bleiben auf dem Server.
type IngSettings = {
    UserId: string option
    Pin: string option
    Accounts: IngImportAccount list
    LoginBlock: BankLoginBlock option
}

/// Eingabe der Karte ING. Leere Felder behalten den gespeicherten Wert.
type IngCredentials = {
    UserId: string
    Pin: string
}

/// Client-Sicht auf die ING-Einstellungen: Kennung und PIN existieren hier nicht, nur ob sie gesetzt sind.
type IngSettingsView = {
    HasUser: bool
    HasPin: bool
    Accounts: IngImportAccount list
    LoginBlock: BankLoginBlock option
    /// Falsch, wenn der Server keinen FinTS-Dienst kennt (`FINTS_SIDECAR_URL` fehlt). Dann ist die ING abgeschaltet.
    SidecarConfigured: bool
    /// Die gewählten Depots (banking-import-h6qw5), für die BB beim Abrufen den Bestand holen soll.
    Depots: ChosenDepot list
}

/// Einstellungen samt Secrets. Bleibt auf dem Server, an den Client geht `AppSettingsView`.
type AppSettings = {
    Comdirect: ComdirectSettings option
    /// Das Importkonto der Comdirect, gespeichert als YNAB-Konto-Id (ADR 0118 Punkt 3).
    DefaultAccountId: YnabAccountId option
    /// Das Konto für Neue Buchung und Bob, gespeichert als YNAB-Konto-Id (ADR 0118 Punkt 3).
    QuickAddAccountId: YnabAccountId option
    Sync: SyncSettings
    Ing: IngSettings
}

/// Client-Sicht auf `ComdirectSettings`: die Zugangsdaten existieren hier nicht, nur ob sie gesetzt sind.
type ComdirectSettingsView = {
    HasClientId: bool
    HasClientSecret: bool
    HasUsername: bool
    HasPassword: bool
    AccountId: string option
}

/// Antwort von `getSettings`. Dieser Typ hält Secrets schon laut Compiler vom Client fern.
type AppSettingsView = {
    Comdirect: ComdirectSettingsView option
    /// Das Importkonto der Comdirect, auch ohne jedes Secret (ynab-sync-km6rx).
    DefaultAccountId: YnabAccountId option
    /// Das Konto für Neue Buchung und Bob, auch ohne jedes Secret (ynab-sync-km6rx).
    QuickAddAccountId: YnabAccountId option
    Sync: SyncSettings
    /// `None` nur bei Clients und Fixtures von vor der ING; der Server liefert immer `Some`.
    Ing: IngSettingsView option
    /// `None` nur bei Fixtures von vor Consors; der Server liefert immer `Some` (banking-import-khyrs).
    Consors: ConsorsSettingsView option
}

// ============================================
// Error Types
// ============================================

/// Errors that can occur during settings operations.
/// Purpose: Provides granular error information for settings validation and persistence.
type SettingsError =
    | ComdirectCredentialsInvalid of field: string * reason: string
    /// Der Verbindungstest kam nicht durch: Bankfehler oder fehlende Konto-Id. Die Zugangsdaten sind
    /// damit nicht widerlegt.
    | ComdirectConnectionTestFailed of reason: string
    /// „Ich habe bestätigt“: die Comdirect hat die TAN abgelehnt, oder die Anfrage ist abgelaufen. Ein neuer
    /// Verbindungstest fordert eine neue TAN an (banking-import-fw53m).
    | ComdirectTanRejected
    | EncryptionFailed of message: string
    | DatabaseError of operation: string * message: string
    /// Für „Verbindung testen“ fehlt etwas Gespeichertes. `what` nennt es für die Seite, etwa „Comdirect-Zugangsdaten“.
    | NotConfigured of what: string
    /// Die ING hat die Anmeldung abgelehnt, oder eine frühere Ablehnung sperrt den Aufruf (ADR 0102 Punkt 6).
    /// Text über `ingLoginRejectedText`.
    | IngLoginRejected of BankLoginBlock
    /// Der Aufruf der ING kam nicht durch oder ist auf dem Server nicht eingerichtet. `reason` ist ein fester
    /// Satz ohne Rumpf des FinTS-Dienstes.
    | IngConnectionFailed of reason: string
    /// Eingaben der Karte ING abgelehnt, alle Gründe zusammen.
    | IngSettingsInvalid of errors: string list
    /// Consors hat die Anmeldung abgelehnt, oder eine frühere Ablehnung sperrt den Aufruf (ADR 0126 Punkt 5). Text über
    /// `consorsLoginRejectedText`. Eine abgelehnte TAN steht nie hier (`ConsorsTanRejected`).
    | ConsorsLoginRejected of BankLoginBlock
    /// Der Aufruf bei Consors kam nicht durch, blieb unklar oder ist auf dem Server nicht eingerichtet. Ein fester Satz.
    | ConsorsConnectionFailed of reason: string
    /// Zugangsdaten, TAN oder Depotwahl für Consors abgelehnt, alle Gründe zusammen.
    | ConsorsSettingsInvalid of errors: string list

/// Errors from YNAB API operations.
/// Purpose: Differentiates between network issues, auth failures, and data problems.
type YnabError =
    | Unauthorized of message: string
    | BudgetNotFound of budgetId: string
    | AccountNotFound of accountId: string
    | CategoryNotFound of categoryId: string
    | RateLimitExceeded of retryAfterSeconds: int
    | NetworkError of message: string
    | InvalidResponse of message: string
    /// 404 auf einen Monat: er liegt außerhalb des YNAB-Fensters (ADR 0074 Punkt 3). Beim PATCH ist
    /// der 404 mehrdeutig (Monat oder Kategorie), er zählt ebenso.
    | MonthNotOpen of month: string
    /// BBs eigene Daten (Pausen, Bewegungen) waren nicht lesbar (budgeting-c6vn4, P1). Kein YNAB-Fehler,
    /// er steht nur hier, weil die Monatswege `YnabError` tragen.
    | LocalReadFailed of message: string
    /// BB konnte eigene Daten nicht festhalten (budgeting-eh8xe): etwa die Target-Übernahme oder eine Target-Änderung.
    /// Kein YNAB-Fehler. Die Meldung ist schon ein Satz für den Nutzer, die Ursache steht im Server-Log.
    | LocalWriteFailed of message: string
    /// BB selbst lehnt ab, YNAB hat nicht widersprochen (budgeting-b5n8q): etwa ein Betrag außerhalb des
    /// 10-Milliunits-Rasters oder eine unbekannte Anwendung. Kein YNAB-Fehler, die Meldung ist schon
    /// konkret und geht unverändert an den Nutzer.
    | RefusedByBb of message: string
    /// 409 auf den Einzel-Post: auf dem Konto steht schon eine Buchung mit derselben `import_id`
    /// (ledger-p3vq8, Probelauf ADR 0058). Bei BBs fester `import_id` heißt das: die Buchung ist
    /// schon in YNAB, der Spiegel verknüpft sie.
    | ImportIdAlreadyInYnab
    /// 400 oder 404 auf den gesendeten POST einer Ersatzbuchung (ledger-f8bjm, ADR 0058 Probelauf 3): YNAB hat
    /// sie nicht angelegt, unter ihrer `import_id` steht dort nichts. Ein eigener Fall, damit kein gleichlautender
    /// Text aus einem anderen Pfad (Payees, PUT, DELETE) als Ablehnung zählt. `reason` ist ein fester Satz ohne
    /// Antwortrumpf.
    | ReplacementRejectedByYnab of reason: string

/// Der YNAB-Fehler als deutscher Satz. Die einzige Übersetzung, Server und Client nutzen sie. Der
/// Text landet auch im Ereignis-Log und in der Antwort an Bob (`push_error`), deshalb stehen keine
/// YNAB-Ids darin. Er ist nur zum Lesen da, kein Code wertet ihn aus.
let ynabErrorText (error: YnabError) : string =
    match error with
    | RateLimitExceeded seconds -> $"Rate-Limit (HTTP 429), erneut in {seconds} Sekunden"
    | Unauthorized _ -> "YNAB-Token ungültig (HTTP 401)"
    // Nur der Client baut diesen Fall, mit dem Grund aus `Retry.failureText`: das kann auch ein Fehler des Servers sein.
    | NetworkError message -> message
    | InvalidResponse message -> $"YNAB hat abgelehnt: {message}"
    | BudgetNotFound _ -> "Budget in YNAB nicht gefunden"
    | AccountNotFound _ -> "Konto in YNAB nicht gefunden"
    | CategoryNotFound _ -> "Kategorie in YNAB nicht gefunden"
    | MonthNotOpen _ -> "Monat nicht offen"
    | LocalReadFailed message -> $"BB-Daten nicht lesbar: {message}"
    | LocalWriteFailed message -> message
    | RefusedByBb message -> message
    | ImportIdAlreadyInYnab -> "Die Buchung steht schon in YNAB (gleiche import_id, HTTP 409)"
    | ReplacementRejectedByYnab reason -> $"YNAB hat abgelehnt: {reason}"

/// Errors during rules operations.
/// Purpose: Provides clear feedback for rule validation and compilation failures.
type RulesError =
    | RuleNotFound of ruleId: Guid
    | InvalidPattern of pattern: string * reason: string
    | CategoryNotFound of categoryId: Guid
    | CategoryLookupFailed of reason: string
    | ValidationFailed of errors: string list
    /// Andere Regeln mit anderer Kategorie passen auf dieselben Buchungen, und niemand hat entschieden, wer gewinnt
    /// (ADR 0128 Punkt 6). Gespeichert ist nichts; die Antwort kommt als `Precedence` mit dem nächsten Speichern.
    | PrecedenceUndecided of RuleCollision list
    | DatabaseError of operation: string * message: string

/// Errors during sync operations.
/// Purpose: Tracks failures across the multi-step sync process for debugging.
type SyncError =
    | SessionNotFound of sessionId: Guid
    | ComdirectAuthFailed of reason: string
    | TransactionFetchFailed of message: string
    /// Das Ziel des Buchens (Kassenbuch-Konto des Importkontos) ließ sich nicht auflösen.
    | ImportTargetUnavailable of message: string
    /// Das Schreiben ins Kassenbuch scheiterte für `failedCount` Buchungen; der Grund steht im Server-Log.
    | LedgerBookingFailed of failedCount: int * message: string
    | InvalidSessionState of expected: string * actual: string
    /// Eine Ausnahme beendete den Lauf (`start_sync`, `confirm_tan`); die Meldung nennt nur den Typ.
    | RunAborted of operation: string * message: string
    /// Ein Zustand im Speicher ließ sich nicht schreiben oder löschen (`disconnect_bank`, `cancel_sync`).
    | DatabaseError of operation: string * message: string

/// Errors from Comdirect API operations.
/// Purpose: Distinguishes auth failures from network issues for retry logic.
type ComdirectError =
    | AuthenticationFailed of message: string
    | TanChallengeExpired
    | TanRejected
    | SessionExpired
    | InvalidCredentials
    | NetworkError of httpStatus: int * message: string
    | InvalidResponse of message: string

/// Ergebnis eines Verbindungstests (ADR 0071 Punkt 2).
type ComdirectConnectionTest =
    /// Keine Verbindung: eine Push-TAN wartet auf Bestätigung.
    | TanChallengeStarted of challengeId: string
    /// Die Verbindung lebt, die erste Umsatzseite des konfigurierten Kontos war lesbar. Keine TAN nötig.
    | BankConnectionActive

/// Stand der Bankverbindung für die Anzeige. Enthält bewusst nur den Fall, nie Tokens.
type BankConnectionStatus =
    | BankDisconnected
    /// Eine Push-TAN wartet auf Bestätigung. Zählt nicht als verbunden.
    | BankChallengePending
    | BankConnected

// ============================================
// Result Type Aliases
// ============================================

type SettingsResult<'T> = Result<'T, SettingsError>
type YnabResult<'T> = Result<'T, YnabError>
type RulesResult<'T> = Result<'T, RulesError>
type SyncResult<'T> = Result<'T, SyncError>

/// Die eine Übersetzung von `RulesError` in eine Meldung für den Nutzer (Client und Server).
let rulesErrorToString (error: RulesError) : string =
    match error with
    | RulesError.RuleNotFound ruleId -> $"Regel nicht gefunden: {ruleId}"
    | RulesError.InvalidPattern (pattern, reason) -> $"Ungültiges Muster '{pattern}': {reason}"
    | RulesError.CategoryNotFound categoryId -> $"Kategorie nicht gefunden: {categoryId}"
    | RulesError.CategoryLookupFailed reason -> $"Kategorie konnte nicht nachgeschlagen werden: {reason}"
    | RulesError.ValidationFailed errors -> String.concat "; " errors
    | RulesError.PrecedenceUndecided collisions ->
        let describe (collision: RuleCollision) =
            let entries = if collision.SharedEntries = 1 then "1 Buchung" else $"{collision.SharedEntries} Buchungen"
            $"„{collision.RuleName}“ ({collision.CategoryName}) passt auch auf {entries}"
        let others = collisions |> List.map describe |> String.concat ", "
        $"Noch offen, welche Regel gewinnt: {others}."
    // `message` ist schon der ganze Satz: vom Server ein fester, vom Client der Grund eines Abbruchs (infrastructure-wk8wp).
    | RulesError.DatabaseError (_, message) -> message

// ============================================
// Manual Transaction Entry
// ============================================

/// A manually entered transaction (Neue Buchung, Bobs Barbuchung), pushed directly to
/// YNAB without a bank sync session.
type ManualTransactionRequest = {
    /// Positive amount as entered by the user; direction comes from IsOutflow
    Amount: decimal
    /// true = expense (negative amount in YNAB), false = income
    IsOutflow: bool
    PayeeName: string
    CategoryId: YnabCategoryId option
    Date: DateTime
    Memo: string option
}

type ComdirectResult<'T> = Result<'T, ComdirectError>

// ============================================
// Kassenbuch-Sichten (ledger-q5w9c)
// ============================================
// Die Lesemodelle der Kassenbuch-Seite. Bewusst eigene, flache Formen statt der
// Server-Typen aus `Ledger.Events` / `Ledger.Domain`: die Seite braucht Namen und
// Saetze, nicht Ereignis-Typen (ADR 0013). Der Zustand wird gelesen, nie neu
// gefaltet — Replay ist Gegenprobe, kein Lesepfad.

/// Die Herkunft einer Buchung oder einer Aenderung, in der Sprache des Kassenbuchs.
/// Spiegelt den `Actor` des Ereignis-Logs (ADR 0013), ohne dessen Nutzlast: die
/// Anzeige zeigt "Regel", nicht welche Regel.
type LedgerOrigin =
    /// Der Spiegel hat es in YNAB gesehen.
    | MirroredFromYnab
    /// Aus dem Comdirect-Import.
    | ImportedFromComdirect
    /// Aus dem ING-Import (FinTS, ADR 0102).
    | ImportedFromIng
    /// Eine Kategorisierungs-Regel hat entschieden.
    | DecidedByRule
    /// Ein Mensch hat in BB entschieden.
    | DecidedInBb
    /// Ueber Quick Add erfasst.
    | AddedViaQuickAdd
    /// Von Bob (Hermes-Agent) über die `/bot/`-Schnittstelle angelegt (ADR 0066).
    | AddedByBob
    /// Kategorie aus dem Order-ID-Abgleich beim Abruf übernommen (Vorschlag aus der
    /// YNAB-Historie derselben Amazon-Bestellung, weder Regel noch Roman für DIESE
    /// Buchung, Entscheidung Roman 2026-09-11).
    | MatchedByOrderId
    /// Bewertungsbuchung aus dem Depotbestand des Bankabrufs (ADR 0117 Punkt 5, ledger-nwd34).
    | ValuedFromDepot

/// Eine Entscheidung in BB in Historie und Herkunft: der Name des Nutzers (ledger-xh9mz), ohne bekannten Namen „BB“
/// (Antworten eines älteren Servers ohne `UserName`).
let decidedInBbLabel (userName: string option) : string = defaultArg userName "BB"

/// Wie eine Herkunft im Kassenbuch heisst. Wortlaut aus dem Ubiquitous Language
/// des Contexts; die Anzeige erfindet keine eigenen Worte. `userName` ist der Name des Nutzers, der entschieden hat
/// (`LedgerEntryView.UserName`), er zählt nur bei „in BB entschieden“ und bei Quick Add.
let originLabel (userName: string option) (origin: LedgerOrigin) : string =
    match origin with
    | MirroredFromYnab -> "YNAB-Spiegel"
    | ImportedFromComdirect -> "Comdirect-Import"
    | ImportedFromIng -> "ING-Import"
    | DecidedByRule -> "Regel"
    | DecidedInBb
    | AddedViaQuickAdd -> decidedInBbLabel userName
    | AddedByBob -> "Bob"
    | MatchedByOrderId -> "Order-ID-Abgleich"
    | ValuedFromDepot -> "Bewertung"

/// Die Art eines Kassenbuch-Kontos (ADR 0016) in der Form, die die Anzeige braucht.
/// v1 erzeugt nur `LedgerBankAccount`; die anderen Arten sind da, damit die
/// Konto-Auswahl sie nicht ausschliesst.
type LedgerAccountKindView =
    | LedgerBankAccount
    | LedgerCashAccount
    | LedgerSecuritiesAccount

/// Das Flag einer Buchung (ADR 0032): *Markiert* ist jedes gesetzte Flag, auch nur eine Farbe ohne Namen. Rückfragen sind
/// seit ledger-p2hd0 kein Flag mehr (`OpenQuestionView`).
type LedgerFlag =
    | NoFlag
    | Marked

/// Wie ein Flag im Kassenbuch heisst. `None` bei `NoFlag`: kein Flag zeigt kein
/// Kennzeichen, statt eines leeren.
let flagLabel (flag: LedgerFlag) : string option =
    match flag with
    | NoFlag -> None
    | Marked -> Some "Markiert"

/// Die offene Rückfrage einer Buchung, wie die Anzeige sie braucht (ledger-p2hd0). Die Namen sind die heutigen
/// (`users`), im Ereignis stehen nur die Ids.
type OpenQuestionView = {
    QuestionId: Guid
    AskedUserId: UserId
    AskedUserName: string
    AskedByUserId: UserId
    AskedByUserName: string
    /// Zeitpunkt der Frage in UTC.
    AskedAt: DateTime
}

/// Ein Konto in der Kontoauswahl. Kein Kontostand als Feld: der Stand ist die Summe
/// der Buchungen (ADR 0016/0017) und wird aus der geladenen Liste gerechnet.
type LedgerAccountView = {
    Id: Guid
    Name: string
    Kind: LedgerAccountKindView
    /// Die YNAB-Konto-Id, falls das Konto gespiegelt wird (`YnabMirrored`, ADR 0016).
    /// `None` bei BB-eigenen Konten.
    YnabAccountId: YnabAccountId option
    Closed: bool
    /// Die Budget-Achse (ADR 0117 Punkt 1): `true` im Budget, `false` außerhalb (etwa ein Depot als Vermögen).
    OnBudget: bool
}

/// Die Konten des Kassenbuchs samt der Vorauswahl der Seite.
type LedgerAccountsView = {
    Accounts: LedgerAccountView list
    /// Das Konto, das die Seite ohne Zutun zeigt: das gespiegelte YNAB-Standardkonto,
    /// sonst das erste. `None` nur, wenn es gar kein Konto gibt.
    DefaultAccountId: Guid option
}

/// Ein gescheiterter Push nach YNAB: lesbarer Grund und Zeitpunkt (UTC) des Ereignisses.
type LedgerPushFailure = {
    Reason: string
    FailedAt: DateTime
}

/// Warum eine Buchung als unsicheres Duplikat wartet (ADR 0093 Punkt 3): der Grund als Satz und
/// der Treffer in YNAB, wie er beim Abruf aussah. `MatchEntryId` ist die Buchung des Treffers im
/// Kassenbuch, falls BB sie kennt.
type PossibleDuplicateView = {
    Reason: string
    MatchDate: DateTime
    MatchAmount: Money
    MatchPayee: string option
    MatchCategoryName: string option
    MatchEntryId: Guid option
}

/// Der Satz, mit dem jeder schreibende Kassenbuch-Befehl eine wartende Buchung ablehnt
/// (ADR 0093 Punkt 6). Client und Server zeigen denselben Wortlaut.
let possibleDuplicateLockedText = "Die Buchung ist vielleicht doppelt. Erst entscheiden: Ist neu oder verwerfen."

/// Warum eine Buchung nicht mehr zählt, wie BB es nennt (ledger-k2p9w). Der Server übersetzt den Grund aus dem Zustand
/// (`Ledger.Domain.removalShown`): eine vom Spiegel gesehene Löschung heißt `RemovedDeleted`. Eine
/// Gegenbuchung, die BB mit weggenommen hat, heißt wie ihr Partner (gelöscht oder verworfen) oder `RemovedTransferCleared`.
type EntryRemovalView =
    /// In BB gelöscht, auch eine früher in YNAB gesehene Löschung.
    | RemovedDeleted
    /// Erfassung verworfen („Rückgängig“).
    | RemovedDiscarded
    /// Als doppelt verworfen (ADR 0093 Punkt 4).
    | RemovedAsDuplicate
    /// In YNAB mit einer anderen Buchung zusammengelegt.
    | RemovedMerged
    /// Gegenbuchung eines Übertrags, den Roman aufgehoben hat.
    | RemovedTransferCleared
    /// Gegenbuchung aus BB, an deren Stelle der Abruf den Import der Bank gesetzt hat (ledger-xbgv2).
    | RemovedReplacedByImport

/// Alle Gründe in der Reihenfolge des Typs. Der Toast der Sammelaktion nennt die Wörter in dieser Reihenfolge,
/// die Styleguide-Zeile zeigt die Marken so.
let allRemovalViews : EntryRemovalView list =
    [ RemovedDeleted; RemovedDiscarded; RemovedAsDuplicate; RemovedMerged; RemovedTransferCleared; RemovedReplacedByImport ]

/// Das Wort für den Grund, klein wie in der Marke: „gelöscht“, „verworfen“, „als doppelt verworfen“,
/// „zusammengelegt“, „Übertrag aufgehoben“, „durch Import ersetzt“. Die eine Stelle dieser Wörter
/// für Client und Server.
let removalWord (removal: EntryRemovalView) : string =
    match removal with
    | RemovedDeleted -> "gelöscht"
    | RemovedDiscarded -> "verworfen"
    | RemovedAsDuplicate -> "als doppelt verworfen"
    | RemovedMerged -> "zusammengelegt"
    | RemovedTransferCleared -> "Übertrag aufgehoben"
    | RemovedReplacedByImport -> "durch Import ersetzt"

/// Das Wort am Satzanfang: „Gelöscht“, „Verworfen“.
let removalWordAtStart (removal: EntryRemovalView) : string =
    let word = removalWord removal
    word.Substring(0, 1).ToUpperInvariant() + word.Substring 1

/// Der Satz, mit dem ein schreibender Kassenbuch-Befehl eine Buchung ablehnt, die nicht mehr zählt:
/// „Die Buchung ist gelöscht“, „Die Buchung ist mit einer anderen zusammengelegt“, „Der Übertrag ist aufgehoben“.
let removedRefusalText (removal: EntryRemovalView) : string =
    match removal with
    | RemovedMerged -> "Die Buchung ist mit einer anderen zusammengelegt"
    | RemovedTransferCleared -> "Der Übertrag ist aufgehoben"
    | other -> $"Die Buchung ist {removalWord other}"

/// Ein Sperrgrund „<Wort>, <was nicht geht>“, etwa „Verworfen, das Memo lässt sich nicht ändern“.
let removedLockReason (removal: EntryRemovalView) (whatIsLocked: string) : string =
    $"{removalWordAtStart removal}, {whatIsLocked}"

/// Eine Buchung, wie die Kassenbuch-Seite sie zeigt.
type LedgerEntryView = {
    Id: Guid
    AccountId: Guid
    Date: DateTime
    Amount: Money
    Payee: string option
    Memo: string option
    /// Der Kategorie-Name aus der letzten Beobachtung. `None`, wenn die Buchung
    /// keine Kategorie traegt (auch bei Splits).
    CategoryName: string option
    /// Die Id der Kategorie der Buchung (ledger-rfq5p), damit die Zeile nach genau dieser
    /// Kategorie filtern kann. `None`, wenn die Buchung keine Kategorie trägt (auch bei
    /// Splits). Reines Read-Model-Feld, kein Ereignis, kein Schema.
    CategoryId: Guid option
    /// Die Kategoriegruppe, im Lesepfad nachgeschlagen (ADR 0039, ledger-h6ptn): die
    /// Gruppe ist Stammdatum der Kategorie, nicht Zustand der Buchung, und steht
    /// deshalb NICHT im Ereignis-Log. `None`, wenn die Buchung keine Kategorie
    /// trägt, oder wenn die Kategorie noch nie gespiegelt wurde
    /// (`ledger_categories`, `ledger-p3wnq`). In beiden Fällen zeigt die Anzeige
    /// dann nur `CategoryName`, nie ein erfundenes Präfix.
    CategoryGroupName: string option
    /// Gruppenname je `ToCategory`-Split-Zeile dieser Buchung (ADR 0045): Schlüssel ist die
    /// Kategorie-Id der Zeile, Wert ihr Gruppenname. Eine Kategorie ohne bekannte oder
    /// mit leerer Gruppe hat keinen Eintrag. Übertrag- und offene Zeilen nie.
    SplitCategoryGroupNames: Map<Guid, string>
    Splits: TransactionSplit list
    /// Woher die Buchung stammt: der Actor ihres ersten Ereignisses.
    Origin: LedgerOrigin
    /// Der heutige Name des Nutzers, der die Buchung in BB erfasst hat (Quick Add: Roman). `None` bei jeder anderen
    /// Herkunft und für Antworten eines älteren Servers.
    UserName: string option
    /// Warum die Buchung nicht mehr zählt (ledger-k2p9w), schon vom Server benannt; `None`, solange sie zählt. Die
    /// Buchung bleibt sichtbar und trägt das Wort des Grunds als Marke; sie zählt nicht mehr zum Kontostand (ADR 0013).
    Removal: EntryRemovalView option
    /// Abgeglichen (`cleared = reconciled`, ledger-z6sya): das Detail bietet dann kein
    /// "Buchung löschen" an (ADR 0092 Punkt 1).
    Reconciled: bool
    /// Zu prüfen: `approved = false` oder `cleared = Uncleared` (ADR 0032). Der Chip
    /// "Zu prüfen (n)" und der Punkt am linken Zeilenrand hängen daran.
    NeedsReview: bool
    /// Das gedeutete Flag der Buchung (ADR 0032).
    Flag: LedgerFlag
    /// Die offene Rückfrage (ledger-p2hd0), höchstens eine. `None` ohne Frage und bei einer Buchung, die nicht zählt oder
    /// als unsicheres Duplikat wartet: dort bleibt die Frage gespeichert, die Anzeige blendet sie aus.
    OpenQuestion: OpenQuestionView option
    /// Die Buchung ist ein Übertrag (rohes `transfer_account_id` oder aufgelöste
    /// Gegenbuchung, ADR 0048). Ein Übertrag trägt ein Ziel und ist darum nicht
    /// "ohne Kategorie".
    IsTransfer: bool
    /// Das Kassenbuch-Konto, auf das der Übertrag geht (ledger-qvjvs, seit ledger-fb961 die Kassenbuch-Konto-Id,
    /// ADR 0118): das Detail zeigt "Übertrag → <Konto>" und der Picker hakt das Konto an. `None` ohne Übertrag
    /// und für Antworten eines älteren Servers, der das Feld nicht kennt.
    TransferAccountId: LedgerAccountId option
    /// Warum sich der Betrag nicht ändern lässt (ledger-m7mye, ADR 0092 Punkt 3 und 4): gelöscht,
    /// abgeglichen, Übertrag, Split mit Übertrags-Zeile. Der Lesepfad
    /// setzt ihn nach denselben Regeln wie der Befehl `setEntryAmount`. `None`: änderbar (auch für
    /// Antworten eines älteren Servers, der das Feld nicht kennt).
    AmountLockReason: string option
    /// Warum sich die Buchung nicht aufteilen und ihre Aufteilung sich nicht ändern oder aufheben lässt (ledger-pafkp,
    /// ledger-p507t): gelöscht, abgeglichen, Übertrag zwischen Budget-Konten. Der Lesepfad setzt ihn nach denselben
    /// Regeln wie der Befehl `setEntrySplits`. `None`: nichts gesperrt (auch für Antworten eines älteren Servers, der
    /// das Feld nicht kennt).
    SplitLockReason: string option
    /// Externe Links der Buchung (ledger-rjhwp): Amazon-Bestellung bzw. Bestellübersicht und
    /// PayPal-Aktivitäten, im Lesepfad aus Payee und aktuellem Memo erkannt (dieselbe Regel
    /// wie im Sync). Reines Read-Model-Feld, kein Ereignis, kein Schema. Nur das Buchungs-Detail
    /// zeigt sie.
    ExternalLinks: ExternalLink list
    /// Die Buchung wartet als unsicheres Duplikat („doppelt?“, ADR 0093 Punkt 3): Grund und Treffer
    /// in YNAB. `None`, wenn sie nicht wartet. Solange sie wartet, sperrt das Kassenbuch jeden
    /// schreibenden Befehl (ADR 0093 Punkt 6).
    PossibleDuplicate: PossibleDuplicateView option
    /// Die heutige Kategorie kam aus dem Order-ID-Abgleich (ledger-v6s7c): die jüngste
    /// Kategorisierung der Buchung ist `EntryRecategorized` mit Actor `OrderIdMatch`. Das
    /// Durchgehen zeigt dann „aus Bestellnummer“ unter der Kategorie. Reines Read-Model-Feld.
    CategoryFromOrderId: bool
    /// Der Abruf hat mit dieser Buchung die Gegenbuchung eines Übertrags ersetzt (ledger-xbgv2): der Tag der ersetzten
    /// Gegenbuchung, solange Rückgängig frei ist (seit dem Ersetzen nichts an der Buchung oder ihrer Partnerseite
    /// geändert). `None` sonst. Karte und Detail zeigen dann den Hinweis mit „Rückgängig“.
    ReplacedCounterpartDate: DateTime option
}

/// Die Reihenfolge der Warteschlange im Durchgehen (ledger-v6s7c): zuerst die wartenden Buchungen
/// (ADR 0093, sie halten YNAB auf), danach nach Buchungsdatum, neueste zuerst (Roman, 2026-11-20,
/// ledger-sbbh8: „Später“ merkt sich nichts, so stehen beim nächsten Öffnen nicht wieder dieselben
/// alten vorn), auch innerhalb der wartenden. Bei Gleichstand die kleinere EntryId (als Text
/// verglichen, damit Server und Client dieselbe Folge haben). Rein.
let reviewQueueOrder (entries: LedgerEntryView list) : LedgerEntryView list =
    entries
    |> List.sortBy (fun e -> (e.PossibleDuplicate.IsNone, -e.Date.Ticks, e.Id.ToString()))

// ============================================
// Prüfvermerk setzen (ADR 0050, ledger-r777c)
// ============================================

/// Das Ziel einer Geste auf dem Prüfvermerk: `Reviewed` setzt `approved = true`
/// (und `cleared` von offen auf bestätigt), `Unreviewed` das Gegenteil. `Reconciled`
/// bleibt in beiden Fällen unberührt (ADR 0050, Punkt 2).
type ReviewMarkTarget =
    | Reviewed
    | Unreviewed

/// Der Cleared-Status im Prüfvermerk. Eigene Fallnamen, damit sie in Server-Dateien,
/// die `Ledger.Events.ClearedState` öffnen, nicht mit dessen Fällen kollidieren.
type ReviewClearedState =
    | ReviewUncleared
    | ReviewCleared
    | ReviewReconciled

/// Der Prüfvermerk einer Buchung: `approved` und `cleared` (ADR 0032). Der Client
/// bekommt den Vorzustand in der Antwort und schickt ihn für "Rückgängig" zurück
/// (ADR 0050, Punkt 10).
type ReviewMarkState = {
    IsApproved: bool
    ClearedState: ReviewClearedState
}

/// Hat der Befehl den Prüfvermerk geändert? `ReviewMarkUnchanged`: Ziel gleich Ist,
/// weder Ereignis noch YNAB-Aufruf (ADR 0050, Punkt 4).
type ReviewMarkChange =
    | ReviewMarkChanged
    | ReviewMarkUnchanged

// ============================================
// Buchung im Kassenbuch erfassen (ledger-at63w)
// ============================================

/// Das Ziel einer erfassten Buchung: eine Kategorie oder ein anderes Budget-Konto (Übertrag, Kassenbuch-Konto-Id seit
/// ledger-fb961, ADR 0118).
type LedgerBookingTarget =
    | BookOnCategory of YnabCategoryId
    | BookAsTransfer of LedgerAccountId

/// Eine im Kassenbuch erfasste Buchung. `AccountId` ist das Kassenbuch-Konto, `Amount` ist
/// ohne Vorzeichen, die Richtung steht in `IsOutflow` (Ausgabe oder Einnahme).
type LedgerBookingRequest = {
    /// Die Id, unter der die Buchung entsteht (ledger-h5d5q). „Neue Buchung“ zieht sie beim Öffnen und behält sie bis zum
    /// Erfolg; steht sie schon im Kassenbuch, lehnt der Server ab. `None` (älterer Client): der Server vergibt eine neue.
    EntryId: Guid option
    AccountId: Guid
    Amount: decimal
    IsOutflow: bool
    PayeeName: string
    Target: LedgerBookingTarget option
    Date: DateTime
    Memo: string option
}

/// Ein zweites Absenden desselben Formulars (ledger-h5d5q): die Buchung steht schon da. Der Client zeigt den Satz ohne
/// „Nicht angelegt“ davor, das klänge, als fehle sie. Erst ein neu geöffnetes Formular trägt eine neue Id.
let bookingAlreadyRecordedTitle = "Diese Buchung steht schon im Kassenbuch"
let bookingAlreadyRecordedHint = "Für eine weitere das Formular schließen und neu öffnen."
let bookingAlreadyRecordedText = $"{bookingAlreadyRecordedTitle}. {bookingAlreadyRecordedHint}"

/// Antwort auf eine erfasste Buchung: sie steht im Kassenbuch.
type LedgerBookingCreated = {
    EntryId: Guid
    AccountName: string
}

/// Eine Kombination aus den letzten Buchungen eines Kontos für die Zuletzt-Chips: ein Tipp füllt alles,
/// auch das Memo (ledger-sre0f).
type LedgerBookingTemplate = {
    AccountId: Guid
    Payee: string
    Target: LedgerBookingTarget option
    Amount: decimal
    IsOutflow: bool
    /// Das Memo der neuesten Buchung dieser Kombination; leer oder nur Leerzeichen ist `None`.
    Memo: string option
}

/// Die Vorbelegung des Formulars "Neue Buchung".
type LedgerBookingDefaults = {
    /// Heute im Berliner Kalender (Mitternacht, ohne Uhrzeit).
    Today: DateTime
    /// Das Kassenbuch-Konto des Comdirect-Imports; im Formular nicht wählbar.
    ImportAccountId: Guid option
    /// Das Konto der zuletzt erfassten Buchung.
    LastUsedAccountId: Guid option
    /// Das Kassenbuch-Konto zum Quick-Add-Konto aus den Settings (ledger-ea70s); `None` ohne Einstellung oder
    /// ohne gespiegeltes Konto. Ohne Kontofilter belegt "Neue Buchung" es vor.
    QuickAddAccountId: Guid option
    /// Je offenem Kassenbuch-Konto ohne Import-Konto die letzten fünf Kombinationen aus seinen Buchungen im
    /// Kassenbuch, gleich wer sie angelegt hat (ledger-sre0f). Flach, jede Vorlage trägt ihr Konto; je Konto
    /// neueste zuerst, ohne Doppelte.
    Recent: LedgerBookingTemplate list
}

/// Wie viele Zuletzt-Chips das Formular je Konto zeigt.
[<Literal>]
let LedgerBookingRecentCount = 5

/// Die Zuletzt-Chips aus den Kombinationen, je Konto neueste zuerst: Doppelte fallen weg (Konto, Payee
/// ohne Rand und ohne Groß-/Kleinschreibung, Ziel, Betrag, Richtung; das Memo zählt nicht, es bleibt das
/// der neuesten), höchstens fünf je Konto bleiben. Die Konten behalten ihre Reihenfolge. Rein.
let recentBookingTemplates (newestFirst: LedgerBookingTemplate list) : LedgerBookingTemplate list =
    newestFirst
    |> List.filter (fun t -> not (String.IsNullOrWhiteSpace t.Payee) && t.Amount > 0m)
    |> List.distinctBy (fun t -> t.AccountId, t.Payee.Trim().ToLowerInvariant(), t.Target, t.Amount, t.IsOutflow)
    |> List.groupBy (fun t -> t.AccountId)
    |> List.collect (fun (_, templates) -> List.truncate LedgerBookingRecentCount templates)

/// Ist das Konto BB-eigen? Ein BB-eigenes Konto hat keine YNAB-Konto-Id; ein gespiegeltes (`YnabMirrored`, ADR 0016)
/// trägt eine. Rein.
let isBbOwnedView (account: LedgerAccountView) : bool = account.YnabAccountId.IsNone

/// Die Konten, auf denen das Formular erfasst, ohne geschlossene und ohne das Import-Konto: erst die gespiegelten aus
/// der Sicht „Übertragsziele“ (`targets`, offene Konten im Budget, ledger-fb961) in der Folge von `accounts`, dahinter
/// alle BB-eigenen nach Name, im und außerhalb des Budgets (ledger-zhcmq). Ein gespiegeltes Konto außerhalb des Budgets
/// fehlt. Rein.
let bookingAccounts
    (accounts: LedgerAccountView list)
    (targets: TransferTargetView list)
    (importAccountId: Guid option)
    : LedgerAccountView list =
    let offered = targets |> List.map (fun t -> let (LedgerAccountId id) = t.AccountId in id) |> Set.ofList
    let open' = accounts |> List.filter (fun a -> not a.Closed && Some a.Id <> importAccountId)
    let mirrored = open' |> List.filter (fun a -> not (isBbOwnedView a) && offered.Contains a.Id)
    let owned = open' |> List.filter isBbOwnedView |> List.sortBy (fun a -> a.Name)
    mirrored @ owned

/// Das vorbelegte Konto: das Konto des Kassenbuch-Filters, sonst das Quick-Add-Konto (ledger-ea70s), sonst das
/// zuletzt beim Erfassen genutzte, sonst keines. Nur ein wählbares Konto zählt, das Import-Konto also nie. Rein.
let defaultBookingAccount
    (filterAccount: Guid option)
    (quickAddAccount: Guid option)
    (lastUsed: Guid option)
    (selectable: Guid list)
    : Guid option =
    let usable id = id |> Option.filter (fun i -> List.contains i selectable)
    usable filterAccount
    |> Option.orElse (usable quickAddAccount)
    |> Option.orElse (usable lastUsed)

/// Antwort von `setReviewMark` und `restoreReviewMark` (ADR 0050, Punkt 10).
type ReviewMarkOutcome = {
    /// Der Prüfvermerk vor der Geste, Grundlage für "Rückgängig".
    Previous: ReviewMarkState
    Change: ReviewMarkChange
}

// ============================================
// Rückfrage an einen Nutzer (ledger-p2hd0)
// ============================================

/// „Rückgängig“ nach Fragen, „Erledigt“ und „Zurücknehmen“: welche Frage gerade offen sein muss (`None`: keine) und
/// welche danach wieder gilt (`None`: keine). Er nennt nur Ids, Fragenden, Gefragten und Zeitpunkt liest der Server aus
/// dem Log.
type QuestionUndo = {
    EntryId: Guid
    ExpectedQuestionId: Guid option
    PreviousQuestionId: Guid option
}

/// Der Stand einer Buchung nach einem Befehl zur Rückfrage.
type QuestionOutcome = {
    /// Die jetzt offene Frage.
    Question: OpenQuestionView option
    /// Der Weg zurück. `None`: der Befehl hat nichts geändert, es gibt kein Ereignis.
    Undo: QuestionUndo option
}

/// Eine Buchung, deren Rückfrage der Stapel geändert hat. `Undo` ist die Eingabe des gemeinsamen „Rückgängig“.
type QuestionBatchChange = {
    Question: OpenQuestionView option
    Undo: QuestionUndo
}

/// Antwort der Stapel-Befehle zur Rückfrage. `Changed`: je geänderter Buchung ein Eintrag.
type QuestionBatchOutcome = {
    Changed: QuestionBatchChange list
    /// Ohne Ereignis: schon im Zielstand, beim Zurücknehmen auch eine Frage an den Nutzer selbst („Erledigt“ schließt sie).
    UnchangedCount: int
    /// Gelöscht, unbekannt oder beim „Rückgängig“ inzwischen von jemandem umgefragt (kein Ereignis).
    FailedCount: int
    /// Übersprungen, weil die Buchung als unsicheres Duplikat wartet (ADR 0093 Punkt 6).
    HeldCount: int
}

// ============================================
// Memo bearbeiten und zurückschreiben (ledger-fa1fp, ADR 0062)
// ============================================

/// Die längste Memo-Länge, die BB nach YNAB schickt. YNABs OpenAPI-Schema führt für `memo`
/// 500 Zeichen als Obergrenze (nicht online geprüft, Annahme aus der Spezifikation). Ein
/// längerer Text wird abgelehnt, nie stillschweigend gekürzt.
let ynabMemoMaxLength = 500

/// Der Grund, wenn ein Memo über die Grenze von YNAB hinausgeht.
let memoTooLongReason = $"Das Memo ist zu lang (höchstens {ynabMemoMaxLength} Zeichen)"

/// Bringt die Eingabe in die Form, die BB speichert und YNAB bekommt: getrimmt, leer heißt
/// "kein Memo" (`None`). Zu lange Eingaben lehnt sie ab. Rein; Client (Speichern sperren,
/// Zähler) und Server (Befehl) nutzen dieselbe Regel.
let normalizeMemo (text: string) : Result<string option, string> =
    let trimmed = if isNull text then "" else text.Trim()
    if trimmed = "" then Ok None
    elif trimmed.Length > ynabMemoMaxLength then Error memoTooLongReason
    else Ok (Some trimmed)

/// Das Memo einer Buchung als Vergleichswert: leer und Leerraum zählen als "kein Memo".
let memoKey (memo: string option) : string option =
    memo |> Option.map (fun m -> m.Trim()) |> Option.filter (fun m -> m <> "")

/// Hat der Befehl das Memo geändert? `MemoUnchanged`: Ziel gleich Ist, weder Ereignis noch
/// YNAB-Aufruf.
type MemoChange =
    | MemoChanged
    | MemoUnchanged

/// Antwort von `setEntryMemo`.
type MemoOutcome = {
    /// Das Memo vor dem Befehl, Grundlage für "Rückgängig".
    PreviousMemo: string option
    /// Das gespeicherte Memo nach dem Befehl (getrimmt, `None` für "kein Memo").
    CurrentMemo: string option
    MemoChange: MemoChange
}

// ============================================
// Payee ändern und zurückschreiben (ledger-fxt09, Muster ADR 0062)
// ============================================

/// Die längste Payee-Länge, die BB nach YNAB schickt: `payee_name` hat in YNABs OpenAPI-Schema
/// `maxLength: 200` (SaveTransaction, geprüft 2026-11-11). Ein längerer Text wird abgelehnt, nie
/// gekürzt.
let ynabPayeeMaxLength = 200

/// Der Grund, wenn der Payee leer ist.
let payeeEmptyReason = "Der Payee darf nicht leer sein"

/// Der Grund, wenn ein Payee über die Grenze von YNAB hinausgeht.
let payeeTooLongReason = $"Der Payee ist zu lang (höchstens {ynabPayeeMaxLength} Zeichen)"

/// Bringt die Eingabe in die Form, die BB speichert und YNAB bekommt: getrimmt. Leer und zu lang
/// lehnt sie ab. Rein; Client (Feldfehler) und Server (Befehl, API-Grenze) nutzen dieselbe Regel.
let normalizePayee (text: string) : Result<string, string> =
    let trimmed = if isNull text then "" else text.Trim()
    if trimmed = "" then Error payeeEmptyReason
    elif trimmed.Length > ynabPayeeMaxLength then Error payeeTooLongReason
    else Ok trimmed

/// Das Ziel von `setEntryPayee` (ledger-pkrwd): `None` heißt "Payee entfernen" und ist immer
/// gültig, ein Text läuft durch `normalizePayee` (ein leerer Text bleibt ein Fehler, Leeren geht
/// nur über `None`).
let normalizePayeeTarget (target: string option) : Result<string option, string> =
    match target with
    | None -> Ok None
    | Some text -> normalizePayee text |> Result.map Some

/// Der Payee als Vergleichswert: getrimmt, ohne Groß- und Kleinschreibung, leer zählt als kein
/// Payee. "Ziel gleich Ist" beim Ändern (`PayeeUnchanged`) und "ist schon ein Vorschlag" in der
/// Auswahl lesen diese Regel.
let payeeKey (payee: string option) : string option =
    payee
    |> Option.map (fun p -> p.Trim().ToLowerInvariant())
    |> Option.filter (fun p -> p <> "")

/// Sperrgrund für den Payee einer Buchung, die nicht mehr zählt, etwa „Gelöscht, der Payee lässt sich nicht ändern“.
let payeeRemovedReason (removal: EntryRemovalView) : string =
    removedLockReason removal "der Payee lässt sich nicht ändern"
let payeeTransferReason = "Ein Übertrag, der Payee ist dort das Zielkonto"

/// Warum sich der Payee einer Buchung nicht ändern lässt, oder `None`. Die eine Quelle der Regel:
/// der Befehl `setEntryPayee` (mit dem Zustand der Buchung) und das Detail im Client (mit
/// `LedgerEntryView`) lesen beide diese Funktion. Gesperrt sind Buchungen, die nicht mehr zählen (mit dem Wort ihres
/// Grunds), und Überträge (ADR 0089). Abgeglichene bleiben änderbar: der Payee ändert keinen Saldo (Roman, 2026-11-11).
/// „Wartet auf YNAB“ sperrt seit ledger-cmd1j nicht mehr (ADR 0119).
let payeeLockReason (removal: EntryRemovalView option) (isTransfer: bool) : string option =
    match removal with
    | Some r -> Some (payeeRemovedReason r)
    | None when isTransfer -> Some payeeTransferReason
    | None -> None

/// Hat der Befehl den Payee geändert? `PayeeUnchanged`: Ziel gleich Ist, weder Ereignis noch
/// YNAB-Aufruf.
type PayeeChange =
    | PayeeChanged
    | PayeeUnchanged

/// Antwort von `setEntryPayee`.
type PayeeOutcome = {
    /// Der Payee vor dem Befehl, Grundlage für "Rückgängig".
    PreviousPayee: string option
    /// Der Payee nach dem Befehl (getrimmt), `None` nach "Payee entfernen".
    CurrentPayee: string option
    PayeeChange: PayeeChange
}

// ============================================
// Betrag ändern im Detail (ledger-m7mye, ADR 0092)
// ============================================

/// Die Richtung "Ausgabe" in `AmountChangeRequest.Direction`.
[<Literal>]
let AmountDirectionOutflow = "outflow"

/// Die Richtung "Einnahme" in `AmountChangeRequest.Direction`.
[<Literal>]
let AmountDirectionInflow = "inflow"

/// Der neue Betrag einer Buchung, wie das Sheet "Betrag" ihn schickt: ohne Vorzeichen, die
/// Richtung getrennt (die Zifferntastatur hat je nach App kein Minus). Die API-Grenze prüft
/// beides (`Server.Validation.validateAmountChange`): `None` heißt leer.
type AmountChangeRequest = {
    Amount: decimal option
    /// `AmountDirectionOutflow` oder `AmountDirectionInflow`.
    Direction: string
}

/// Der neue Betrag einer aufgeteilten Buchung samt der neuen Aufteilung (ADR 0092 Punkt 3): beides
/// geht zusammen als ein Ersatz nach YNAB (ADR 0058 Punkt 2).
type SplitsWithAmountRequest = {
    Amount: AmountChangeRequest
    Lines: TransactionSplit list
}

/// Hat der Befehl den Betrag geändert? `AmountUnchanged`: Ziel gleich Ist, weder Ereignis noch
/// YNAB-Aufruf.
type AmountChange =
    | AmountChanged
    | AmountUnchanged

/// Antwort von `setEntryAmount`.
type AmountOutcome = {
    /// Der Betrag vor dem Befehl (mit Vorzeichen), Grundlage für "Rückgängig".
    PreviousAmount: Money
    /// Der Betrag nach dem Befehl (mit Vorzeichen).
    CurrentAmount: Money
    AmountChange: AmountChange
    /// Die Gegenbuchung eines ganzen Übertrags, deren Betrag BB nach dem erfolgreichen Update
    /// mitgezogen hat (ledger-t4rk8): sie trägt jetzt `CurrentAmount` mit umgekehrtem Vorzeichen.
    /// `None` ohne Übertrag oder wenn nichts mitgezogen wurde (Fehlschlag, unverändert).
    CounterpartEntryId: Guid option
}

// ============================================
// Kategorie ändern und zurückschreiben (ADR 0055, ledger-k2rbn)
// ============================================

/// Id und Name einer Kategorie in der Antwort des Befehls. Der Client braucht die Id für
/// "Rückgängig" (er ruft `setEntryCategory` mit der alten Kategorie auf) und für die
/// Budget-Karte am Picker.
type CategoryChoice = {
    CategoryId: YnabCategoryId
    CategoryName: string
}

/// Hat der Befehl die Kategorie geändert? `CategoryUnchanged`: Ziel gleich Ist, weder
/// Ereignis noch YNAB-Aufruf (ADR 0055, Punkt 1).
type CategoryChange =
    | CategoryChanged
    | CategoryUnchanged

/// Antwort von `setEntryCategory` (ADR 0055).
type CategoryChangeOutcome = {
    /// Die Kategorie vor dem Befehl (`None`: ohne Kategorie), Grundlage für "Rückgängig".
    Previous: CategoryChoice option
    Change: CategoryChange
    /// War die Buchung vor dem Befehl ein Übertrag, das Zielkonto von damals (ledger-qvjvs).
    /// "Rückgängig" macht sie dann wieder zum Übertrag auf dieses Konto (`setEntryTransfer`). Die Kassenbuch-Konto-Id
    /// seit ledger-fb961 (ADR 0118). `None` sonst, auch für Antworten eines älteren Servers.
    PreviousTransferAccountId: LedgerAccountId option
    /// Hat `setEntryTransfer` ohne YNAB-Ziel eine vorhandene Buchung im Zielkonto als andere Seite verbunden, statt eine
    /// Gegenbuchung anzulegen (ledger-g4d0b): ihr Datum, für „Mit Buchung vom <dd.MM.> verbunden“. `None` sonst.
    LinkedCounterpartDate: DateTime option
    /// Nach einem Übertrag oder einer Aufteilung (Setzen, Wechseln, Lösen, Aufteilen, Aufheben): die Buchung und jede andere
    /// Seite, die davor oder danach zu ihr gehört, mit ihrem Stand nach dem Befehl (ledger-etfe2). Der Client trägt ihn
    /// ein, bevor die Liste nachlädt, damit eine Zeile, die aus dem Filter fällt oder umsortiert würde, stehen bleibt (ADR
    /// 0055 Punkt 9). Eine weggenommene Gegenbuchung trägt `Removal`. `None` ohne Änderung, wenn weder davor noch danach
    /// eine andere Seite dazugehört (Kategorie einer einfachen Buchung, Aufteilung ohne Übertragszeile) und wenn das Lesen
    /// nach dem Schreiben scheitert. Trägt ein Übertrag eine Kategorie (die andere Seite liegt außerhalb des Budgets),
    /// kommt das Feld auch nach einer reinen Kategorieänderung.
    ChangedEntries: LedgerEntryView list option
}

/// Warum `setEntryCategoryBatch` eine Buchung übersprungen hat (kein Ereignis, nicht im
/// PATCH). Die Gründe entsprechen den Ablehnungen von `setEntryCategory` (ADR 0055,
/// Punkt 7) plus dem Fall, dass die Buchung nicht mehr existiert.
type CategorySkipReason =
    /// Die Buchung zählt nicht mehr, mit dem Grund, wie BB ihn nennt (ledger-k2p9w).
    | SkipRemoved of EntryRemovalView
    | SkipSplit
    | SkipTransfer
    /// Das Konto der Buchung steht außerhalb des Budgets, dort gibt es keine Kategorien (ledger-hhgab, ADR 0117).
    | SkipOutsideBudget
    | SkipNotFound
    /// Die Buchung wartet als unsicheres Duplikat (ADR 0093 Punkt 6).
    | SkipPossibleDuplicate

/// Eine Buchung, deren Kategorie der Stapel geändert hat: ihre vorherige Kategorie (für
/// die gemeinsame Rücknahme).
type CategoryBatchChange = {
    EntryId: Guid
    Previous: CategoryChoice option
}

/// Antwort von `setEntryCategoryBatch` (ledger-w29y6). `Changed`: je geänderter Buchung ein
/// Eintrag. `UnchangedCount`: Ziel gleich Ist. `Skipped`: je übersprungener Buchung der
/// Grund. Beides ohne Ereignis und ohne PATCH.
type CategoryBatchOutcome = {
    Changed: CategoryBatchChange list
    UnchangedCount: int
    Skipped: CategorySkipReason list
}

/// Eine Zeile der Historie einer Buchung: wann, von wem, und was passiert ist —
/// in der Sprache des Kassenbuchs, nicht als Ereignis-Typname (ADR 0013).
type LedgerHistoryLine = {
    /// Die laufende Nummer des Ereignisses je Buchung (ab 1).
    Sequence: int
    OccurredAt: DateTime
    Origin: LedgerOrigin
    /// Der heutige Name des Nutzers, der in BB entschieden hat (Quick Add: Roman), sonst `None`.
    UserName: string option
    /// Der sprechende Satz, z. B. "Kategorie in YNAB geändert: Lebensmittel → Restaurant". Eine Bewertung trägt mehrere
    /// Zeilen, getrennt durch `\n` (ledger-nhaa2).
    Description: string
    /// Der Betrag der Buchung, den der Eintrag setzt (ledger-zfj78, Styleguide §7.11): beim Anlegen (Spiegel,
    /// Comdirect-Import, Quick Add, Bob) der Betrag, bei einer Betragsänderung der neue. Sonst `None`.
    Amount: Money option
    /// Der Eintrag hat die Buchung weggenommen (ledger-k2p9w): vorher zählte sie, danach nicht mehr (gelöscht,
    /// verworfen, zusammengelegt). Die Hinweisleiste im Detail nimmt den Zeitpunkt aus dem letzten solchen Eintrag.
    Removes: bool
}

// ============================================
// Seitenweise Liste und Kontostaende (ledger-b1xwe)
// ============================================
// Fundament der zweiten Scheibe: eine seitenweise Sicht ueber ein Konto oder alle
// Konten, plus die Kontostaende aller Konten in einem Aufruf. Beide Summen werden in
// F# ueber `decimal` gebildet, nie per SQL-`SUM` oder `CAST(amount AS REAL)`: die
// Betraege liegen als exakter Dezimal-Text im Log und im Zustand (ADR 0017).

/// Summe einer Liste von Betraegen, exakt in `decimal` gebildet. Die Waehrung ist die des
/// ersten Betrags, ohne Betraege `fallbackCurrency`. Welche Betraege zaehlen,
/// entscheidet der Aufrufer vorher (z. B. "alle Treffer einer Seiten-Abfrage" oder
/// "die Kontostaende aller Konten" fuer die Summe "Alle Konten").
let sumMoney (fallbackCurrency: string) (amounts: Money list) : Money =
    let currency =
        amounts |> List.tryHead |> Option.map (fun m -> m.Currency) |> Option.defaultValue fallbackCurrency
    { Amount = amounts |> List.sumBy (fun m -> m.Amount); Currency = currency }

/// Das Feld, nach dem eine Seite des Kassenbuchs sortiert wird (ADR 0051). Geschlossene
/// Union: Fable.Remoting lehnt einen unbekannten Fall beim Deserialisieren ab.
type LedgerSortField =
    | SortByDate
    | SortByAmount
    | SortByPayee
    | SortByCategory
    | SortByAccount

/// Die Richtung der Sortierung. Die Namen sind mit Absicht von `Table.SortDirection`
/// (Design-System) verschieden, damit ein `open` beider Module nichts verdeckt.
type LedgerSortDirection =
    | SortAsc
    | SortDesc

/// Sortierfeld und Richtung einer Seitenanfrage (ADR 0051). Kein Teil des Filters:
/// sie wirkt nur auf die Reihenfolge der Seite, nie auf Trefferzahl, Summe oder Zähler.
type LedgerSort = {
    Field: LedgerSortField
    Direction: LedgerSortDirection
}

module LedgerSort =
    /// Datum, absteigend: die bisherige feste Reihenfolge des Kassenbuchs.
    let defaultSort : LedgerSort = { Field = SortByDate; Direction = SortDesc }

    /// Ein Client, der älter als ADR 0051 ist (etwa aus dem PWA-Cache), schickt kein `Sort`;
    /// Fable.Remoting setzt das fehlende Record-Feld dann auf null. Das gilt als Standard.
    let orDefault (sort: LedgerSort) : LedgerSort =
        if isNull (box sort) then defaultSort else sort

/// Die Richtung im Betragsfilter (ledger-d9z3n, ADR 0095): `AmountMin`/`AmountMax` grenzen die Höhe
/// ohne Vorzeichen ein, die Richtung trennt Ausgaben (Betrag unter 0) und Einnahmen (über 0). Sie wirkt
/// auch ohne Betrag. Ein Betrag von 0 ist weder Ausgabe noch Einnahme.
type AmountDirection =
    | AllDirections
    | OnlyOutflows
    | OnlyInflows

module AmountDirection =
    /// Ein alter Client (aus dem PWA-Cache) schickt die Abfrage noch ohne `AmountDirection`.
    /// Fable.Remoting setzt das fehlende Feld dann auf null. Das gilt als beide Richtungen,
    /// wie `LedgerSort.orDefault` für die Sortierung.
    let orDefault (direction: AmountDirection) : AmountDirection =
        if isNull (box direction) then AllDirections else direction

/// Der Umfang einer Abfrage über das Kassenbuch (ledger-k4d2r, ADR 0117): alle Konten oder nur die im Budget. Ein
/// fehlendes Konto allein heißt alle Konten; „Alle im Budget“ schickt `OnlyBudgetAccounts` ausdrücklich mit. Ein Konto
/// ohne Zeile in `ledger_accounts` zählt wie eines im Budget.
type LedgerAccountScope =
    | EveryAccount
    | OnlyBudgetAccounts

module LedgerAccountScope =
    /// Ein alter Client (aus dem PWA-Cache) schickt die Abfrage noch ohne `Scope`, Fable.Remoting setzt das Feld dann
    /// auf null. Das gilt als alle Konten, wie `AmountDirection.orDefault` für die Richtung.
    let orDefault (scope: LedgerAccountScope) : LedgerAccountScope =
        if isNull (box scope) then EveryAccount else scope

/// Parameter einer Seiten-Abfrage der Buchungsliste: ein Konto (optional, `None`
/// heißt kein einzelnes Konto, `Scope` sagt dann, welche), ein 0-basierter Seitenzeiger und die
/// Seitengröße. `IncludeDeleted` (ledger-p3n8k): in YNAB gelöschte Buchungen
/// gehören standardmäßig NICHT in den Treffer (`false`), damit die sichtbare
/// Liste sich zum angezeigten Kontostand summiert; der Schalter der Seite setzt
/// `true`, um sie gedämpft wieder einzublenden.
/// `OnlyNeedsReview` (ADR 0032): Standard `false`, der Chip "Zu prüfen (n)" setzt
/// `true` und lässt nur ungeprüfte Buchungen (`approved = false` oder
/// `cleared = Uncleared`) im Treffer.
///
/// Die Such-Filter (ledger-vgfw3, ADR 0036): `CategoryIds`, `DateFrom`/`DateTo`,
/// `Search`. Leer/`None` heisst "kein Filter" — ein Aufruf ohne gesetzte
/// Filter liefert dasselbe Ergebnis wie vor dieser Erweiterung. Alle gesetzten Filter
/// wirken als Und-Verknüpfung; `CategoryIds` selbst ist eine Mehrfachauswahl
/// (Oder-Verknüpfung innerhalb der Liste) — der Punkt, an dem BB mehr kann als
/// YNAB-Web (nur eine Kategorie je Filter). `Search` ist die freie Suche (ledger-d9z3n): ein
/// Teiltext in Payee, Memo oder Kategoriename, ohne Berücksichtigung der Groß-/Kleinschreibung.
/// Sie ersetzt die früheren Filter Payee und Memo. `DateFrom`/`DateTo` schließen die Randtage ein. `AmountMin`/`AmountMax` grenzen
/// die Höhe des Betrags ohne Vorzeichen ein (ADR 0095; beide Enden unabhängig voneinander, offen wenn
/// `None`), `AmountDirection` trennt Ausgaben und Einnahmen; weil der
/// Betrag als Text liegt (ADR 0017), wertet `Ledger.Persistence` sie in F# aus, nie
/// per SQL-Vergleich (ADR 0036).
type LedgerEntryPageQuery = {
    AccountId: Guid option
    /// Alle Konten oder nur die im Budget. Null von einem alten Client gilt als alle (`LedgerAccountScope.orDefault`).
    Scope: LedgerAccountScope
    Page: int
    PageSize: int
    /// Zahl der Zeilen, die der Client aus den schon geladenen Seiten lokal entfernt hat
    /// (z. B. geprüft bei aktivem Chip "Zu prüfen"). Der Server zählt den Versatz auf der
    /// gefilterten Menge neu, deshalb beginnt die Seite bei `Page * PageSize - LocallyRemoved`
    /// (nie unter 0). 0 heißt: Versatz wie bisher `Page * PageSize` (ledger-be1yh).
    LocallyRemoved: int
    IncludeDeleted: bool
    OnlyNeedsReview: bool
    /// Chips „An dich“ und „An <Name>“ (ledger-p2hd0): nur Buchungen mit einer offenen Frage an diesen Nutzer, ohne
    /// gelöschte und zurückgehaltene. Und-Verknüpfung mit den übrigen Filtern.
    QuestionFor: Guid option
    /// Chip "Ohne Kategorie" (ADR 0048): nur Buchungen ohne Ziel (weder Kategorie noch
    /// Übertrag), nie eine auf einem Konto außerhalb des Budgets (ledger-k4d2r). Mit nicht leeren `CategoryIds` gilt
    /// die Vereinigung beider Mengen.
    WithoutCategory: bool
    CategoryIds: Guid list
    DateFrom: DateTime option
    DateTo: DateTime option
    /// Die freie Suche (ledger-d9z3n): Teiltext in Payee, Memo oder Kategoriename.
    Search: string option
    /// Untergrenze der Höhe ohne Vorzeichen (ADR 0095).
    AmountMin: decimal option
    /// Obergrenze der Höhe ohne Vorzeichen (ADR 0095).
    AmountMax: decimal option
    /// Ausgaben, Einnahmen oder beide (ADR 0095), auch ohne Betrag.
    AmountDirection: AmountDirection
    /// Reihenfolge der Seite (ADR 0051). Wirkt nur auf `loadEntriesPage`, nicht auf Zählwege.
    Sort: LedgerSort
}

/// Welche Kategorie in welchem Monat: die Anfrage des Kategorie-Details (budgeting-m1bce).
type CategoryMonthQuery = {
    CategoryId: Guid
    /// Erster des Monats als "YYYY-MM-01".
    Month: string
}

/// Eine Zeile im Kategorie-Detail: eine Buchung aus dem Kassenbuch, mit dem Betrag, der auf diese
/// Kategorie fällt. Bei einem Split ist das nur ihr Anteil (budgeting-m1bce).
type CategoryMonthEntry = {
    EntryId: Guid
    AccountId: Guid
    /// `None`: das Konto ist im Kassenbuch nicht bekannt.
    AccountName: string option
    Date: DateTime
    Payee: string option
    Amount: Money
    /// Aus einer aufgeteilten Buchung: `Amount` ist nur der Anteil dieser Kategorie.
    IsSplitShare: bool
}

/// Eine Seite der Buchungsliste: die Buchungen dieser Seite, die Gesamtzahl der
/// Treffer und die Summe ueber den **gesamten** Treffer — nicht ueber die Seite
/// (Akzeptanzkriterium ledger-b1xwe). So kann die Seite waehrend des Nachladens immer
/// dieselbe, richtige Summe zeigen, auch bevor alle Seiten geladen sind.
/// `DeletedCount` (ledger-p3n8k): die Zahl der in YNAB gelöschten Buchungen im
/// Filter (Konto oder alle), unabhängig von `IncludeDeleted` (so kann die Seite
/// "3 gelöschte Buchungen ausgeblendet" auch zeigen, während sie ausgeblendet sind).
/// `NeedsReviewCount` (ADR 0032): die Zahl der zu prüfenden Buchungen im Filter
/// (Konto oder alle), unabhängig von `OnlyNeedsReview`: dasselbe Muster wie
/// `DeletedCount`/`IncludeDeleted`.
type LedgerEntryPage = {
    Entries: LedgerEntryView list
    TotalCount: int
    TotalAmount: Money
    DeletedCount: int
    NeedsReviewCount: int
    /// Die Zahl der offenen Fragen je gefragtem Nutzer (`UserId` als Guid) im Konto oder in den Konten aus `Scope`,
    /// unabhängig von `QuestionFor` und den Such-Filtern. Ein Nutzer ohne offene Frage fehlt. Folgt `Scope`, anders als
    /// `NeedsReviewCount` (ledger-k4d2r).
    QuestionCounts: Map<Guid, int>
    /// Die Zahl der Buchungen ohne Kategorie im Konto (oder allen im Budget, ledger-k4d2r), unabhängig von den Filtern
    /// (ledger-d9z3n): die Anzahl hinter dem Schalter „Ohne Kategorie“ im Filter-Sheet.
    WithoutCategoryCount: int
}

/// Ein Payee-Vorschlag mit seiner Anzahl **innerhalb des übergebenen Filters**
/// (ledger-vgfw3, ADR 0036) — nicht über alle Buchungen und nicht über die geladene
/// Seite, sondern über den gesamten Treffer der anderen aktiven Filter. Grundlage
/// der Payee-Auswahl (Handoff Ablauf 2, Screens 2.7/2.13: "Vorschläge aus den 148
/// Treffern").
type LedgerPayeeSuggestion = {
    Payee: string
    Count: int
}

/// Die Filter für die Payee-Vorschlagsabfrage: dieselben Such-Filter wie
/// `LedgerEntryPageQuery`, ohne Seiten-Parameter (eine Vorschlagsliste hat keine
/// Seite). Heute fragt nur die Payee-Auswahl im Detail, ohne Filter.
type LedgerPayeeSuggestionQuery = {
    AccountId: Guid option
    /// Wie in `LedgerEntryPageQuery`.
    Scope: LedgerAccountScope
    IncludeDeleted: bool
    OnlyNeedsReview: bool
    /// Chips „An dich“ und „An <Name>“, wie in `LedgerEntryPageQuery`.
    QuestionFor: Guid option
    /// Chip "Ohne Kategorie" (ADR 0048): nur Buchungen ohne Ziel (weder Kategorie noch
    /// Übertrag), nie eine auf einem Konto außerhalb des Budgets (ledger-k4d2r). Mit nicht leeren `CategoryIds` gilt
    /// die Vereinigung beider Mengen.
    WithoutCategory: bool
    CategoryIds: Guid list
    DateFrom: DateTime option
    DateTo: DateTime option
    Search: string option
    /// Untergrenze der Höhe ohne Vorzeichen (ADR 0095).
    AmountMin: decimal option
    /// Obergrenze der Höhe ohne Vorzeichen (ADR 0095).
    AmountMax: decimal option
    /// Ausgaben, Einnahmen oder beide (ADR 0095), auch ohne Betrag.
    AmountDirection: AmountDirection
}

// ============================================
// Prüfvermerk für eine ganze Auswahl (ledger-nhwrt)
// ============================================

/// Die Auswahl, auf die der Stapel-Befehl wirkt. `BatchPicked`: die Ids der gewählten
/// Zeilen. `BatchAllExcept`: der ganze Treffer einer Seitenanfrage (dieselbe Filter-
/// Beschreibung wie `getLedgerEntriesPage`, Seite und Versatz zählen nicht) ohne die
/// abgewählten Ids. Der Server löst die Menge selbst auf, weil der Client die Ids nicht
/// geladener Buchungen nicht kennt.
type ReviewMarkBatchSelection =
    | BatchPicked of Guid list
    | BatchAllExcept of query: LedgerEntryPageQuery * excluded: Guid list

/// Eine Buchung, deren Prüfvermerk der Stapel geändert hat: ihr Vorzustand, zugleich
/// die Eingabe des gemeinsamen "Rückgängig" (`restoreReviewMarkBatch`).
type ReviewMarkBatchChange = {
    EntryId: Guid
    Previous: ReviewMarkState
}

/// Antwort der Stapel-Befehle. `Changed`: je geänderter Buchung ein Eintrag.
/// `UnchangedCount`: Ziel gleich Ist (`NoChange`, kein Ereignis).
/// `FailedCount`: gelöscht oder unbekannt (kein Ereignis).
type ReviewMarkBatchOutcome = {
    Changed: ReviewMarkBatchChange list
    UnchangedCount: int
    FailedCount: int
    /// Übersprungen, weil die Buchung als unsicheres Duplikat wartet (ADR 0093 Punkt 6).
    HeldCount: int
}

/// Der Rohwert einer Buchung, wie ihn die Kontostaende-Abfrage braucht: Konto, Betrag
/// und ob sie nicht mehr zählt (gelöscht, verworfen, zusammengelegt). Bewusst kein `LedgerEntryView`: die
/// Kontostaende-Leiste laedt nicht die volle Buchungsliste, sie braucht nur so viel,
/// wie der Kontostand verlangt (ADR 0016: Summe der nicht geloeschten Buchungen).
type LedgerBalanceInput = {
    AccountId: Guid
    Amount: Money
    /// Die Buchung zählt nicht mehr (`ledger_entries.removed`, ledger-k2p9w).
    Removed: bool
}

/// Ein Konto mit seinem Kontostand, wie die Kontostaende-Leiste ihn braucht.
type LedgerAccountBalanceView = {
    AccountId: Guid
    Balance: Money
}

/// Ein Konto im **Bankvergleich** (ledger-bvw57, ADR 0114 Punkt 3): der von der Bank bestätigte Saldo, der Rest
/// „noch nicht bei der Bank“, der zuletzt beobachtete **Bankstand** mit dem Zeitpunkt des Abrufs und die Differenz
/// (Bankstand minus bestätigter Saldo). Bestätigt plus noch nicht bei der Bank ergibt den Kontostand. Eigener Typ und
/// eigener Endpoint statt eines Felds in `LedgerAccountBalanceView`: ein neues Pflichtfeld dort bräche die Fixtures.
type BankComparisonView = {
    AccountId: Guid
    ConfirmedBalance: Money
    NotYetAtBank: Money
    BankBalance: Money
    BankBalanceObservedAt: DateTime
    Difference: Money
}

/// Kurs einer Position in der Depot-Ansicht: je Stück als Betrag oder in Prozent vom Nennwert.
type DepotPriceView =
    | DepotPricePerUnit of Money
    | DepotPriceInPercent of decimal

/// Ein Zeitpunkt der Bank in der Depot-Ansicht, Ortszeit der Bank (Europe/Berlin): Tag mit Uhrzeit oder nur der Tag
/// (dann 00:00).
type DepotTimeView =
    | DepotTimeAt of DateTime
    | DepotTimeOn of DateTime

/// Eine Position der **Depot-Ansicht** (ledger-be7st, ADR 0117 Punkt 7) aus dem jüngsten Depotbestand. `CostPrice` ist
/// der Einstandskurs der Bank, `Cost` der **Einstand** (Stück × Einstandskurs, bei Kurs in Prozent Nennwert ×
/// Einstandskurs / 100). `Gain` ist Wert minus Einstand, `GainPercent` in Prozent vom Einstand; ohne Einstandskurs
/// `None`. `IsNew` ist die Marke „neu“ (noch nicht eingeordnet).
type DepotPositionView = {
    Isin: string
    Wkn: string option
    Name: string
    Quantity: decimal
    Price: DepotPriceView option
    PriceTime: DepotTimeView option
    Value: Money option
    CostPrice: Money option
    Cost: Money option
    Gain: Money option
    GainPercent: decimal option
    IsNew: bool
}

/// Der **Kauf-Kandidat** zu „Kauf oder Verkauf nicht zugeordnet“ (ledger-be7st): die eine Buchung auf einem Konto im
/// Budget, deren Betrag zum Kauf oder Verkauf passt, und ihr Konto.
type DepotPurchaseCandidateView = {
    EntryId: Guid
    AccountId: Guid
}

/// Der Befund **Kauf oder Verkauf nicht zugeordnet** eines Kontos im Budget (ADR 0117 Punkt 5): das Papier, die
/// Stückdifferenz (über 0 mehr, unter 0 weniger Stück als bei der Basis), der Tag der Basis-Bewertung (`None`: noch
/// nicht bewertet) und der Kauf-Kandidat, falls es genau einen gibt.
type DepotUnassignedTradeView = {
    Isin: string
    SecurityName: string
    QuantityDifference: decimal
    BaseValuationDate: DateTime option
    Candidate: DepotPurchaseCandidateView option
}

/// Der Abruf des Depots: Bank, die letzten vier Ziffern der Depotnummer (nie die ganze Nummer) und der Abrufzeitpunkt
/// des jüngsten Depotbestands in UTC (`None` ohne Bestand).
type DepotFetchView = {
    Bank: string
    DepotNumberEnd: string
    FetchedAt: DateTime option
}

/// Die Lesesicht der **Depot-Ansicht** eines Wertpapierkontos (ledger-be7st): Positionen aus dem jüngsten Depotbestand
/// nach der heutigen Zuordnung, Summen (Wert über die Positionen mit Wert, Einstand und Gewinn/Verlust über die mit
/// Einstand, jede `None`, wenn ein Betrag nicht in der Währung des Kontostands steht), der Kontostand, der Tag der
/// letzten nicht gelöschten Bewertung, der **Kurswert** der Papiere ohne Marke „neu“ mit Kurszeitpunkt (UTC) und
/// gegenüber dem Stand, der Betrag, den die Bewertung mit dem jüngsten Bestand buchen würde (`NextValuation`, ohne
/// Rücksicht auf den Takt, 0, wenn es nichts zu bewerten gibt, `None` ohne Kurswert), die Kursänderung seit
/// der letzten Bewertung auf die Stückzahl der Basis, der Abruf und bei einem Konto im Budget der Befund „Kauf oder
/// Verkauf nicht zugeordnet“.
type DepotAccountView = {
    AccountId: Guid
    DepotId: Guid
    OnBudget: bool
    Positions: DepotPositionView list
    TotalValue: Money option
    TotalCost: Money option
    TotalGain: Money option
    TotalGainPercent: decimal option
    Balance: Money
    ValuedOn: DateTime option
    MarketValue: Money option
    MarketValueOverBalance: Money option
    NextValuation: Money option
    PricedAt: DateTime option
    PriceChangeSinceValuation: Money option
    Fetch: DepotFetchView
    UnassignedTrade: DepotUnassignedTradeView option
}

// ============================================
// Vermögen (ledger-xk67j, ADR 0117)
// ============================================

/// Der Zeitraum der Lesesicht **Vermögen**: erster und letzter Monat als Monatserste "YYYY-MM-01", aufsteigend, der
/// letzte höchstens der laufende, höchstens 120 Monate.
type WealthQuery = { FirstMonth: string; LastMonth: string }

/// Bis zu so vielen Monaten steht im Verlauf ein Stichtag je Monatsende, darüber einer je Jahresende (Roman, 2026-12-22).
[<Literal>]
let WealthMaxMonthlyPoints = 24

/// Der Stand eines Kontos an einem Stichtag. `NoHoldingsYet` („noch kein Bestand“): ein Wertpapierkonto vor seinem
/// ersten Depotbestand ohne Geld aus Buchungen. `PricedAt` ist der Kurszeitpunkt (Ortszeit der Bank), wenn der Stand aus
/// einem Depotbestand kommt; bei einem Stand aus Buchungen `None`.
type WealthStand =
    | NoHoldingsYet
    | StandOf of amount: Money * pricedAt: DepotTimeView option

/// Ein Konto an einem Stichtag. Ein Konto ohne Zeile in `ledger_accounts` hat keinen Namen und zählt im Budget.
type WealthAccount = {
    AccountId: Guid
    Name: string option
    OnBudget: bool
    Stand: WealthStand
}

/// Ein **Stichtag** des Verlaufs: das Ende eines Monats oder Jahres, im laufenden Zeitraum heute (`IsToday`). `Month`
/// ist der Monat des Stichtags ("YYYY-MM-01"). `InBudget` und `Outside` sind die Summen beider Seiten, `None` ohne ein
/// Konto mit Stand. Geschlossene Konten fehlen, wenn ihr Stand 0 ist.
type WealthPoint = {
    Month: string
    IsToday: bool
    Total: Money
    InBudget: Money option
    Outside: Money option
    Accounts: WealthAccount list
}

/// Die Lesesicht **Vermögen** (ledger-xk67j): die Stichtage, ältester zuerst, je Monatsende oder über 24 Monate je
/// Jahresende (`Yearly`). `FirstHoldingsDay` ist der erste Tag mit Depotbestand, `FirstBookingMonth` der Monat der ersten
/// Buchung (Beginn von „Alles“), beide unabhängig vom Zeitraum. `HasAccounts`: gibt es überhaupt ein Konto?
type WealthView = {
    Yearly: bool
    Points: WealthPoint list
    FirstHoldingsDay: DateTime option
    FirstBookingMonth: string option
    HasAccounts: bool
}

/// Die Wahl bei „Papier einordnen“: „Vermögen“ (bleibt im Auffangkonto, die Marke „neu“ fällt weg) oder „Neues Konto“
/// (ein Wertpapierkonto im Budget mit diesem Namen).
type SecurityClassificationChoice =
    | ClassifyAsWealth
    | ClassifyIntoNewAccount of accountName: string

/// Die Eingabe für „Papier einordnen“ (ledger-be7st): Depot, ISIN und Wahl.
type SecurityClassificationInput = {
    DepotId: Guid
    Isin: string
    Choice: SecurityClassificationChoice
}

/// Das Ergebnis von „Papier einordnen“: bei „Neues Konto“ die Id des angelegten Kontos.
type SecurityClassifiedView = {
    OpenedAccountId: Guid option
}

/// Anfrage der **Monatssummen** (ledger-rd7gb): das Konto oder, mit `None`, die Konten aus `Scope`, und der Monat als
/// Monatserster „YYYY-MM-01“.
type LedgerMonthFlowQuery = {
    AccountId: Guid option
    /// Alle Konten oder nur die im Budget. Null von einem alten Client gilt als alle (`LedgerAccountScope.orDefault`).
    Scope: LedgerAccountScope
    Month: string
}

/// Die **Monatssummen** eines Kontos (ledger-rd7gb): Eingänge und Ausgaben eines Kalendermonats nach Buchungsdatum,
/// brutto je Buchung oder Split-Zeile, ohne Überträge zwischen eigenen Konten und ohne gelöschte Buchungen.
/// `Outflow` ist negativ oder 0.
type LedgerMonthFlow = {
    Inflow: Money
    Outflow: Money
}

/// Die Kontostaende aller Konten in einem Durchlauf: je Konto die Summe seiner nicht
/// geloeschten Betraege, in F# gebildet (ADR 0017). Ein Konto ohne (zaehlende)
/// Buchungen fehlt in der Rueckgabe-Map; der Aufrufer ergaenzt es mit einem
/// Null-Stand — diese Funktion kennt die Konten-Liste selbst nicht.
///
/// Der Stand ist unabhaengig davon, wie viele Seiten der Buchungsliste geladen sind:
/// er wird immer aus **allen** gespeicherten Buchungen gebildet, nie aus dem gerade
/// sichtbaren Ausschnitt (Akzeptanzkriterium ledger-b1xwe).
let ledgerBalancesByAccount (fallbackCurrency: string) (inputs: LedgerBalanceInput list) : Map<Guid, Money> =
    inputs
    |> List.filter (fun i -> not i.Removed)
    |> List.groupBy (fun i -> i.AccountId)
    |> List.map (fun (accountId, group) -> accountId, sumMoney fallbackCurrency (group |> List.map (fun i -> i.Amount)))
    |> Map.ofList
