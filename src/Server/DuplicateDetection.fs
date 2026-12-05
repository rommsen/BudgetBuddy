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

/// Ob zwei Tage höchstens `DateToleranceDays` auseinander liegen.
let private withinDays (config: DuplicateMatchConfig) (bankDate: DateTime) (otherDate: DateTime) : bool =
    abs (bankDate.Date - otherDate.Date).Days <= config.DateToleranceDays

/// Ob der Payee der Bank und der Payee der anderen Buchung zusammenpassen: einer enthält den anderen, ohne
/// Groß- und Kleinschreibung. Fehlt einer, passen sie nicht.
let private payeesMatch (bankPayee: string option) (otherPayee: string option) : bool =
    match bankPayee, otherPayee with
    | Some bankPayee, Some otherPayee ->
        let bankNormalized = bankPayee.ToUpperInvariant().Trim()
        let otherNormalized = otherPayee.ToUpperInvariant().Trim()
        bankNormalized.Contains(otherNormalized) || otherNormalized.Contains(bankNormalized)
    | _, _ -> false

/// Checks if a bank transaction might match a YNAB transaction by date/amount/payee
/// This is a fuzzy match for cases where reference is not available
let matchesByDateAmountPayee (config: DuplicateMatchConfig) (bankTx: BankTransaction) (ynabTx: YnabTransaction) : bool =
    withinDays config bankTx.BookingDate ynabTx.Date
    && bankTx.Amount.Amount = ynabTx.Amount.Amount
    && payeesMatch bankTx.Payee ynabTx.Payee

/// Ein Übertrag in YNAB (`transfer_account_id` gesetzt) mit gleichem Betrag am Tag ±1 trifft, egal welcher
/// Payee: YNAB trägt „Transfer : <Konto>“ statt des Bank-Payees und legte die gesendete Buchung sonst still
/// mit dem Übertrag zusammen (ADR 0093 Nachtrag, banking-import-pknvp). Die YNAB-Liste stammt schon vom
/// Importkonto.
let matchesTransferByDateAmount (config: DuplicateMatchConfig) (bankTx: BankTransaction) (ynabTx: YnabTransaction) : bool =
    ynabTx.TransferAccountId.IsSome
    && withinDays config bankTx.BookingDate ynabTx.Date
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

/// Die Rangfolge der Stufen, gemeinsam für YNAB und Kassenbuch: Reference vor `import_id` vor unscharf. Liefert das
/// Urteil und den Treffer der entscheidenden Stufe. `fuzzyOf` liest Tag, Betrag und Payee eines unscharfen Treffers
/// für die Details. Die Details heißen `…FoundInYnab`, gelten beim Kassenbuch für dessen Treffer.
let private judge
    (bankTx: BankTransaction)
    (referenceHit: 'c option)
    (importIdHit: 'c option)
    (fuzzyHit: 'c option)
    (fuzzyOf: 'c -> DateTime * decimal * string option)
    : DuplicateStatus * 'c option =
    let fuzzy = fuzzyHit |> Option.map fuzzyOf
    let details: DuplicateDetectionDetails = {
        TransactionReference = bankTx.Reference
        ReferenceFoundInYnab = referenceHit.IsSome
        ImportIdFoundInYnab = importIdHit.IsSome
        FuzzyMatchDate = fuzzy |> Option.map (fun (date, _, _) -> date)
        FuzzyMatchAmount = fuzzy |> Option.map (fun (_, amount, _) -> amount)
        FuzzyMatchPayee = fuzzy |> Option.bind (fun (_, _, payee) -> payee)
    }
    match referenceHit, importIdHit, fuzzyHit with
    | Some hit, _, _ -> ConfirmedDuplicate (bankTx.Reference, details), Some hit
    | None, Some hit, _ -> ConfirmedDuplicate (bankTx.Reference, details), Some hit
    | None, None, Some hit -> PossibleDuplicate details, Some hit
    | None, None, None -> NotDuplicate details, None

/// Wie `detectDuplicate`, dazu die YNAB-Buchung, die das Urteil trägt (Schattenprüfung, ADR 0110).
let detectDuplicateWithMatch
    (config: DuplicateMatchConfig)
    (referenceOf: BankTransaction -> string option)
    (importIdOf: TransactionId -> string)
    (ynabTransactions: YnabTransaction list)
    (bankTx: BankTransaction)
    : DuplicateStatus * YnabTransaction option =
    let referenceMatch =
        match referenceOf bankTx with
        | Some reference -> ynabTransactions |> List.tryFind (matchesByReference reference)
        | None -> None
    let importIdMatch = ynabTransactions |> List.tryFind (matchesByImportId importIdOf bankTx)
    // Unsicheres Duplikat: Betrag, Tag ±1 und Payee, oder ein Übertrag mit Betrag und Tag ±1
    let fuzzyMatch = ynabTransactions |> List.tryFind (matchesPossibly config bankTx)
    judge bankTx referenceMatch importIdMatch fuzzyMatch (fun tx -> tx.Date, tx.Amount.Amount, tx.Payee)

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
    detectDuplicateWithMatch config referenceOf importIdOf ynabTransactions bankTx |> fst

// ============================================
// Duplikatprüfung gegen das Kassenbuch (ADR 0110, banking-import-sw1zc)
// ============================================

/// Ob das Memo einer Kassenbuch-Buchung (`, Ref: <reference>`) diese Reference trägt.
let private candidateMatchesByReference (reference: string) (candidate: Ledger.Persistence.DuplicateCandidate) : bool =
    extractReference candidate.Memo = Some reference

/// Ob eine `import_id`-Verknüpfung der Buchung mit der `import_id` dieses Umsatzes beginnt, auch eine Ersatz-import_id
/// (`:r<n>`, ADR 0058).
let private candidateMatchesByImportId
    (importIdOf: TransactionId -> string)
    (bankTx: BankTransaction)
    (candidate: Ledger.Persistence.DuplicateCandidate)
    : bool =
    let importId = importIdOf bankTx.Id
    candidate.ImportIds |> List.exists (fun id -> id.StartsWith(importId, StringComparison.Ordinal))

/// Unsicheres Duplikat im Kassenbuch: Betrag, Tag ±1 und Payee, oder ein Übertrag (Gegenkonto oder Gegenbuchung
/// gesetzt) mit Betrag und Tag ±1, egal welcher Payee. Dieselbe Regel wie `matchesPossibly`.
let private candidateMatchesPossibly
    (config: DuplicateMatchConfig)
    (bankTx: BankTransaction)
    (candidate: Ledger.Persistence.DuplicateCandidate)
    : bool =
    let dateAndAmount =
        withinDays config bankTx.BookingDate candidate.Date && bankTx.Amount.Amount = candidate.Amount.Amount
    let isTransfer = candidate.TransferAccountId.IsSome || candidate.TransferEntryId.IsSome
    dateAndAmount && (payeesMatch bankTx.Payee candidate.Payee || isTransfer)

/// Das Urteil über einen Umsatz gegen die Buchungen des Kassenbuch-Kontos (ADR 0110 Punkt 1): dieselben Stufen und
/// dieselbe Rangfolge wie `detectDuplicate`, dazu die Buchung, die das Urteil trägt. Rein.
let detectDuplicateInLedger
    (config: DuplicateMatchConfig)
    (referenceOf: BankTransaction -> string option)
    (importIdOf: TransactionId -> string)
    (candidates: Ledger.Persistence.DuplicateCandidate list)
    (bankTx: BankTransaction)
    : DuplicateStatus * Ledger.Events.EntryId option =
    let referenceMatch =
        match referenceOf bankTx with
        | Some reference -> candidates |> List.tryFind (candidateMatchesByReference reference)
        | None -> None
    let importIdMatch = candidates |> List.tryFind (candidateMatchesByImportId importIdOf bankTx)
    let fuzzyMatch = candidates |> List.tryFind (candidateMatchesPossibly config bankTx)
    let status, hit =
        judge bankTx referenceMatch importIdMatch fuzzyMatch (fun c -> c.Date, c.Amount.Amount, c.Payee)
    status, hit |> Option.map (fun c -> c.EntryId)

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
