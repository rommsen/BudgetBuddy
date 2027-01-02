module RemotingProbe

// Zugang des Browser-Wächters `scripts/remoting-roundtrip.test.mjs` zu den echten Remoting-Proxys aus `Api`
// (infrastructure-r3k7w). Der Wächter prüft, dass jede Typform der Verträge in `src/Shared/Api.fs` im Fable-Kompilat
// richtig über die Leitung geht. Dafür muss er Aufrufe mit genau den Werten auslösen, die der Client baut: die
// F#-Werte (Listen, Optionen, Unions, decimal) entstehen hier im Kompilat, serialisiert werden sie vom Proxy wie bei
// jedem anderen Aufruf. Die Antwort geht als F#-Wert zurück an den Wächter.
//
// Eingeschaltet nur, wenn vor dem Start `window.__bbRemotingProbe === true` gesetzt ist (Playwright `addInitScript`).
// Im normalen Betrieb setzt niemand den Schalter, es entsteht kein globales Objekt. Der Zugang kann nichts, was
// `/api` nicht ohnehin jedem Aufrufer im Tailnet erlaubt (ADR 0010: `/api` ohne eigene Anmeldung).

open System
open Fable.Core
open Fable.Core.JsInterop
open Shared.Domain

/// Eine Regel, wie der Wächter sie als einfaches JS-Objekt übergibt. `payeeOverride` und `amount` (Text)
/// sind `null` für `None`, die Zeitpunkte sind Millisekunden seit 1970 (UTC).
type ProbeRule = {|
    id: string
    name: string
    pattern: string
    patternType: string
    targetField: string
    categoryId: string
    categoryName: string
    payeeOverride: string
    amount: string
    enabled: bool
    createdAtMs: float
    updatedAtMs: float
|}

/// Eine Split-Zeile als einfaches JS-Objekt. Der Betrag kommt als Text, damit er exakt als decimal entsteht.
type ProbeSplitLine = {|
    categoryId: string
    categoryName: string
    amount: string
    memo: string
|}

let private patternType (text: string) : PatternType =
    match text with
    | "Regex" -> Regex
    | "Contains" -> Contains
    | "Exact" -> Exact
    | other -> failwith $"Unbekannter PatternType: {other}"

let private targetField (text: string) : TargetField =
    match text with
    | "Payee" -> Payee
    | "Memo" -> Memo
    | "Combined" -> Combined
    | other -> failwith $"Unbekanntes TargetField: {other}"

let private utc (ms: float) : DateTime =
    DateTimeOffset.FromUnixTimeMilliseconds(int64 ms).UtcDateTime

/// Ein Betrag in Euro aus Text, damit er exakt als decimal entsteht.
let private euro (amount: string) : Money = { Amount = Decimal.Parse amount; Currency = "EUR" }

let private euroOrNone (amount: string) : Money option = Option.ofObj amount |> Option.map euro

let private ruleId (id: string) : RuleId = RuleId (Guid.Parse id)

let private toRule (rule: ProbeRule) : Rule = {
    Id = RuleId (Guid.Parse rule.id)
    Name = rule.name
    Pattern = rule.pattern
    PatternType = patternType rule.patternType
    TargetField = targetField rule.targetField
    CategoryId = YnabCategoryId (Guid.Parse rule.categoryId)
    CategoryName = rule.categoryName
    PayeeOverride = Option.ofObj rule.payeeOverride
    Amount = euroOrNone rule.amount
    Enabled = rule.enabled
    CreatedAt = utc rule.createdAtMs
    UpdatedAt = utc rule.updatedAtMs
}

/// Die Antworten zum Vorrang als Paare [andere Regel, „Wins“ oder „Loses“].
let private answers (pairs: string[][]) : PrecedenceAnswer list =
    pairs
    |> List.ofArray
    |> List.map (fun pair ->
        { Against = ruleId pair.[0]
          Outcome =
            match pair.[1] with
            | "Wins" -> PrecedenceOutcome.Wins
            | "Loses" -> PrecedenceOutcome.Loses
            | other -> failwith $"Unbekannte Antwort: {other}" })

let private amountChange (kind: string) (amount: string) : RuleAmountChange =
    match kind with
    | "Keep" -> RuleAmountChange.Keep
    | "Set" -> RuleAmountChange.Set (euro amount)
    | "Remove" -> RuleAmountChange.Remove
    | other -> failwith $"Unbekannte Änderung: {other}"

let private toSplit (line: ProbeSplitLine) : TransactionSplit = {
    Target = ToCategory (YnabCategoryId (Guid.Parse line.categoryId), line.categoryName)
    Amount = euro line.amount
    Memo = Option.ofObj line.memo
}

let private categoryIdOrNone (id: string) : YnabCategoryId option =
    Option.ofObj id |> Option.map (Guid.Parse >> YnabCategoryId)

/// Die Seite des Kassenbuchs mit genau einer Kategorie im Filter: eine gefüllte Liste als Feld eines Anfrage-Records.
let private categoryPageQuery (categoryId: string) : LedgerEntryPageQuery = {
    AccountId = None
    Scope = EveryAccount
    Page = 0
    PageSize = 50
    LocallyRemoved = 0
    IncludeDeleted = false
    OnlyNeedsReview = false
    QuestionFor = None
    WithoutCategory = false
    CategoryIds = [ Guid.Parse categoryId ]
    DateFrom = None
    DateTo = None
    Search = None
    AmountMin = None
    AmountMax = None
    AmountDirection = AllDirections
    Sort = LedgerSort.defaultSort
}

/// Ein Steckbrief an `categoryId` mit „läuft bis“ aus dem Text, wie das Datumsfeld der Seite ihn liest
/// (`DateField.parseGermanDate`, factsheets-rxszj): der Rundlauf des Datums bis in die Spalte `runs_until`.
let private factsheetWithRunsUntil (categoryId: string) (runsUntil: string) : Shared.Factsheets.FactsheetSave =
    { Shared.Factsheets.newFactsheetSave (Shared.Factsheets.NewFactsheet (Guid.NewGuid())) (Guid.Parse categoryId) Shared.Factsheets.Insurance with
        Provider = Some "Probe Versicherung"
        RunsUntil = Client.DesignSystem.DateField.parseGermanDate runsUntil }

let private run (call: Async<'T>) : JS.Promise<obj> =
    call |> Async.StartAsPromise |> unbox

type private P = JS.Promise<obj>

/// Die Aufrufe, die der Wächter braucht. Jeder baut seine F#-Werte und ruft den Proxy aus `Api`. Die Delegaten
/// werden im Kompilat zu gewöhnlichen JS-Funktionen mit mehreren Argumenten.
let private probe () : obj =
    createObj [
        "getAllRules" ==> Func<P>(fun () -> run (Api.rules.getAllRules ()))
        "restoreRule" ==> Func<ProbeRule, P>(fun rule -> run (Api.rules.restoreRule { Rule = toRule rule }))
        // categorization-k57rh: Record mit einer Liste von Records samt Union, Änderung mit Options-Feldern und einer Union mit
        // Betrag, Antwort mit einer Liste im Fehlerfall und Listen von Records mit Option und Datum.
        "createRule" ==> Func<string, string, string, string, string[][], P>(fun name pattern categoryId amount precedence ->
            run (Api.rules.createRule {
                Name = name
                Pattern = pattern
                PatternType = Contains
                TargetField = Combined
                CategoryId = YnabCategoryId (Guid.Parse categoryId)
                PayeeOverride = None
                Amount = euroOrNone amount
                Enabled = true
                Precedence = answers precedence }))
        "changeRuleAmount" ==> Func<string, string, string, string[][], P>(fun id kind amount precedence ->
            run (Api.rules.updateRule {
                Id = ruleId id
                Name = None
                Pattern = None
                PatternType = None
                TargetField = None
                CategoryId = None
                PayeeOverride = PayeeOverrideChange.Keep
                Amount = amountChange kind amount
                Enabled = None
                Precedence = answers precedence }))
        "getRuleHits" ==> Func<P>(fun () -> run (Api.rules.getRuleHits ()))
        // categorization-a008q: Tupel mit einer Liste von Einzelfall-Unions, Record mit zwei Listen, eine davon aus Records.
        "getRulePrecedences" ==> Func<P>(fun () -> run (Api.rules.getRulePrecedences ()))
        "getRuleConflicts" ==> Func<P>(fun () -> run (Api.rules.getRuleConflicts ()))
        "setRulePrecedence" ==> Func<string, string[], P>(fun winner losers ->
            run (Api.rules.setRulePrecedence (ruleId winner, losers |> List.ofArray |> List.map ruleId)))
        "undoRulePrecedence" ==> Func<string, string, string, string, P>(fun winner loser previousWinner previousLoser ->
            run (Api.rules.undoRulePrecedence {
                Winner = ruleId winner
                Losers = [ ruleId loser ]
                Previous = [ { Winner = ruleId previousWinner; Loser = ruleId previousLoser } ] }))
        "testRule" ==> Func<string, string, string, string, P>(fun pattern kind field input ->
            run (Api.rules.testRule (pattern, patternType kind, targetField field, input)))
        "testRuleOnEntry" ==> Func<string, string, string, string, string, string, string, P>(fun pattern kind field ruleAmount payee memo amount ->
            run (Api.rules.testRuleOnEntry {
                Pattern = pattern
                PatternType = patternType kind
                TargetField = targetField field
                RuleAmount = euroOrNone ruleAmount
                Entry = { Payee = payee; Memo = memo; Amount = euro amount } }))
        "ruleVerdictFor" ==> Func<string, string, string, string, P>(fun payee memo amount categoryId ->
            run (Api.rules.ruleVerdictFor ({ Payee = payee; Memo = memo; Amount = euro amount }, YnabCategoryId (Guid.Parse categoryId))))
        "setEntryCategory" ==> Func<string, string, P>(fun entryId categoryId ->
            run (Api.ledger.setEntryCategory (Guid.Parse entryId) (categoryIdOrNone categoryId)))
        "setEntrySplits" ==> Func<string, ProbeSplitLine[], P>(fun entryId lines ->
            run (Api.ledger.setEntrySplits (Guid.Parse entryId) (lines |> List.ofArray |> List.map toSplit)))
        // ledger-p2hd0: Nutzer-Id als Union, Record mit zwei `Guid option`, Antwort mit Option eines Records und Zeitpunkt.
        "askUser" ==> Func<string, string, P>(fun entryId asked ->
            run (Api.ledger.askUser (Guid.Parse entryId) (UserId (Guid.Parse asked))))
        "undoQuestion" ==> Func<string, string, string, P>(fun entryId expected previous ->
            let idOrNone (id: string) = Option.ofObj id |> Option.map Guid.Parse
            run (Api.ledger.undoQuestion {
                EntryId = Guid.Parse entryId; ExpectedQuestionId = idOrNone expected; PreviousQuestionId = idOrNone previous }))
        "saveSyncDays" ==> Func<int, P>(fun days ->
            run (Api.settings.saveSyncSettings { DaysToFetch = days; AutoFetchEnabled = false; AutoFetchIntervalMinutes = 60 }))
        // infrastructure-hndrc: je ein Schreibbefehl der beiden anderen Proxys mit dem Nutzer im Header.
        "setPinnedCategories" ==> Func<string[], P>(fun ids ->
            run (Api.budget.setPinnedCategories (ids |> List.ofArray |> List.map Guid.Parse)))
        "addCategoryGroup" ==> Func<string, P>(fun name ->
            run (Api.categories.saveCategoryGroup { GroupId = None; Name = name }))
        "getLedgerEntriesPageByCategory" ==> Func<string, P>(fun categoryId ->
            run (Api.ledger.getLedgerEntriesPage (categoryPageQuery categoryId)))
        "getLedgerEntriesPageWithQuestionFor" ==> Func<string, P>(fun asked ->
            run (Api.ledger.getLedgerEntriesPage { categoryPageQuery asked with CategoryIds = []; QuestionFor = Some (Guid.Parse asked) }))
        "getLedgerEntry" ==> Func<string, P>(fun entryId -> run (Api.ledger.getLedgerEntry (Guid.Parse entryId)))
        // ynab-sync-km6rx: `BookingSettingsApi` schickt die Konto-Id als Union, `getSettings` liefert sie als Option
        // eines Unions zurück. Die Antwort geht als Text (oder null) an den Wächter.
        "setQuickAddAccount" ==> Func<string, P>(fun accountId ->
            run (Api.bookingSettings.setQuickAddAccount (YnabAccountId (Guid.Parse accountId))))
        "getSettingsQuickAddAccount" ==> Func<P>(fun () ->
            run (async {
                let! settings = Api.settings.getSettings ()
                return settings.QuickAddAccountId |> Option.map (fun (YnabAccountId id) -> string id) |> Option.toObj
            }))
        "saveFactsheetRunsUntil" ==> Func<string, string, P>(fun categoryId runsUntil ->
            run (Api.factsheets.saveFactsheet (factsheetWithRunsUntil categoryId runsUntil)))
    ]

/// Hängt den Zugang an `window.__bbRemoting`, wenn der Schalter gesetzt ist. Sonst passiert nichts.
let install () : unit =
    if Browser.Dom.window?__bbRemotingProbe = true then
        Browser.Dom.window?__bbRemoting <- probe ()
