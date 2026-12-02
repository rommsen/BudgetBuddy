module Server.DuplicateDetection

open System
open System.Text.RegularExpressions
open Shared.Domain

// ============================================
// Reference Extraction (from YNAB memo)
// ============================================

/// Regex to extract reference from YNAB memo format: "..., Ref: <reference>"
let private referenceRegex = new Regex(@"Ref:\s*(.+)$", RegexOptions.Compiled)

/// Extracts the reference ID from a YNAB transaction memo
/// The legacy code stores references as "..., Ref: <reference>" in the memo field
let extractReference (memo: string option) : string option =
    match memo with
    | None -> None
    | Some m when String.IsNullOrWhiteSpace m -> None
    | Some m ->
        let result = referenceRegex.Match(m)
        if result.Success then
            let refValue = result.Groups[1].Value.Trim()
            if String.IsNullOrWhiteSpace refValue then None
            else Some refValue
        else
            None

// ============================================
// Duplicate Detection Logic
// ============================================

/// Configuration for fuzzy duplicate matching
type DuplicateMatchConfig = {
    /// Maximum number of days difference for date matching
    DateToleranceDays: int
    /// Maximum amount difference (absolute) for fuzzy matching
    AmountTolerancePercent: decimal
}

let defaultConfig = {
    DateToleranceDays = 1
    AmountTolerancePercent = 0.01m  // 1% tolerance
}

/// Ob das Memo einer YNAB-Buchung (`, Ref: <reference>`) diese Reference trägt. Welche Reference eine
/// Bank-Buchung hat, sagt das Schema der Quelle (`referenceOf`, Comdirect: `Some tx.Reference`).
let matchesByReference (reference: string) (ynabTx: YnabTransaction) : bool =
    match extractReference ynabTx.Memo with
    | Some ynabRef -> ynabRef = reference
    | None -> false

/// Checks if a bank transaction might match a YNAB transaction by date/amount/payee
/// This is a fuzzy match for cases where reference is not available
let matchesByDateAmountPayee (config: DuplicateMatchConfig) (bankTx: BankTransaction) (ynabTx: YnabTransaction) : bool =
    // Check date (within tolerance)
    let dateDiff = abs (bankTx.BookingDate.Date - ynabTx.Date.Date).Days
    let dateMatches = dateDiff <= config.DateToleranceDays

    // Check amount (exact match - amounts should be identical)
    let amountMatches = bankTx.Amount.Amount = ynabTx.Amount.Amount

    // Check payee (fuzzy - one contains the other or they're similar)
    let payeeMatches =
        match bankTx.Payee, ynabTx.Payee with
        | Some bankPayee, Some ynabPayee ->
            let bankNormalized = bankPayee.ToUpperInvariant().Trim()
            let ynabNormalized = ynabPayee.ToUpperInvariant().Trim()
            bankNormalized.Contains(ynabNormalized) ||
            ynabNormalized.Contains(bankNormalized) ||
            bankNormalized = ynabNormalized
        | _, _ -> false  // Can't match if payee is missing

    dateMatches && amountMatches && payeeMatches

/// Ein Übertrag in YNAB (`transfer_account_id` gesetzt) mit gleichem Betrag am Tag ±1 trifft, egal welcher
/// Payee: YNAB trägt „Transfer : <Konto>“ statt des Bank-Payees und legte die gesendete Buchung sonst still
/// mit dem Übertrag zusammen (ADR 0093 Nachtrag, banking-import-pknvp). Die YNAB-Liste stammt schon vom
/// Importkonto.
let matchesTransferByDateAmount (config: DuplicateMatchConfig) (bankTx: BankTransaction) (ynabTx: YnabTransaction) : bool =
    ynabTx.TransferAccountId.IsSome
    && abs (bankTx.BookingDate.Date - ynabTx.Date.Date).Days <= config.DateToleranceDays
    && bankTx.Amount.Amount = ynabTx.Amount.Amount

/// Das gemeinsame Prädikat für ein unsicheres Duplikat, von `detectDuplicate` und `possibleMatchOf` genutzt.
let matchesPossibly (config: DuplicateMatchConfig) (bankTx: BankTransaction) (ynabTx: YnabTransaction) : bool =
    matchesByDateAmountPayee config bankTx ynabTx || matchesTransferByDateAmount config bankTx ynabTx

/// Ob eine YNAB-Buchung über ihre import_id zu dieser Bank-Buchung gehört. Die import_id bildet das
/// Schema der Quelle (`importIdOf`, Comdirect: `generateImportId`, `BB:` plus Reference). Geprüft wird
/// per Präfix, damit auch eine Ersatz-import_id (`:r<n>`, ADR 0058) als importiert gilt.
let matchesByImportId (importIdOf: TransactionId -> string) (bankTx: BankTransaction) (ynabTx: YnabTransaction) : bool =
    match ynabTx.ImportId with
    | None -> false
    | Some importId -> importId.StartsWith(importIdOf bankTx.Id, StringComparison.Ordinal)

/// Detects the duplicate status of a bank transaction against existing YNAB transactions
/// Returns both the status and detailed diagnostic information about all checks performed.
/// `referenceOf` und `importIdOf` kommen aus dem Schema der Quelle (`ImportScheme`): eine Quelle ohne
/// Reference im YNAB-Memo (`referenceOf` liefert `None`) wird nie über ein `Ref:` im Memo erkannt.
let detectDuplicate
    (config: DuplicateMatchConfig)
    (referenceOf: BankTransaction -> string option)
    (importIdOf: TransactionId -> string)
    (ynabTransactions: YnabTransaction list)
    (bankTx: BankTransaction)
    : DuplicateStatus =

    // Check for exact reference match (confirmed duplicate)
    let referenceMatch =
        match referenceOf bankTx with
        | Some reference -> ynabTransactions |> List.tryFind (matchesByReference reference)
        | None -> None

    // Check for import_id match (confirmed duplicate)
    let importIdMatch =
        ynabTransactions
        |> List.tryFind (matchesByImportId importIdOf bankTx)

    // Unsicheres Duplikat: Betrag, Tag ±1 und Payee, oder ein Übertrag mit Betrag und Tag ±1
    let fuzzyMatch =
        ynabTransactions
        |> List.tryFind (matchesPossibly config bankTx)

    // Build diagnostic details about all checks
    let details: DuplicateDetectionDetails = {
        TransactionReference = bankTx.Reference
        ReferenceFoundInYnab = referenceMatch.IsSome
        ImportIdFoundInYnab = importIdMatch.IsSome
        FuzzyMatchDate = fuzzyMatch |> Option.map (fun tx -> tx.Date)
        FuzzyMatchAmount = fuzzyMatch |> Option.map (fun tx -> tx.Amount.Amount)
        FuzzyMatchPayee = fuzzyMatch |> Option.bind (fun tx -> tx.Payee)
    }

    // Determine status with priority: Reference > ImportId > Fuzzy > None
    match referenceMatch with
    | Some _ ->
        ConfirmedDuplicate (bankTx.Reference, details)
    | None ->
        match importIdMatch with
        | Some _ ->
            ConfirmedDuplicate (bankTx.Reference, details)
        | None ->
            match fuzzyMatch with
            | Some ynabTx ->
                let reason =
                    sprintf "Similar transaction found: %s on %s for %.2f"
                        (ynabTx.Payee |> Option.defaultValue "Unknown")
                        (ynabTx.Date.ToString("yyyy-MM-dd"))
                        ynabTx.Amount.Amount
                PossibleDuplicate (reason, details)
            | None ->
                NotDuplicate details

/// Die YNAB-Buchung, die eine Bankbuchung zum unsicheren Duplikat macht (`matchesPossibly`):
/// dieselbe Regel und dieselbe erste Fundstelle wie `detectDuplicate`. Der Abruf hält damit den
/// Treffer im Ereignis fest (ADR 0093 Punkt 3).
let possibleMatchOf (ynabTransactions: YnabTransaction list) (bankTx: BankTransaction) : YnabTransaction option =
    ynabTransactions |> List.tryFind (matchesPossibly defaultConfig bankTx)

/// Marks all sync transactions with their duplicate status. `referenceOf` und `importIdOf` sind die
/// Reference im Memo und die import_id-Bildung der Quelle (`ImportScheme.ReferenceOf`, `ImportScheme.ImportIdOf`).
let markDuplicates
    (referenceOf: BankTransaction -> string option)
    (importIdOf: TransactionId -> string)
    (ynabTransactions: YnabTransaction list)
    (syncTransactions: SyncTransaction list)
    : SyncTransaction list =

    syncTransactions
    |> List.map (fun syncTx ->
        let status = detectDuplicate defaultConfig referenceOf importIdOf ynabTransactions syncTx.Transaction
        { syncTx with DuplicateStatus = status }
    )

/// Counts duplicates in a list of sync transactions
let countDuplicates (transactions: SyncTransaction list) : {| Confirmed: int; Possible: int; None: int |} =
    let confirmed =
        transactions
        |> List.filter (fun tx ->
            match tx.DuplicateStatus with
            | ConfirmedDuplicate (_, _) -> true
            | _ -> false)
        |> List.length

    let possible =
        transactions
        |> List.filter (fun tx ->
            match tx.DuplicateStatus with
            | PossibleDuplicate (_, _) -> true
            | _ -> false)
        |> List.length

    {| Confirmed = confirmed; Possible = possible; None = transactions.Length - confirmed - possible |}
