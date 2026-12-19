module Server.DuplicateDetection

open System
open System.Text.RegularExpressions
open Shared.Domain

// ============================================
// Reference im Memo
// ============================================

/// Die Reference im Memo der Form "..., Ref: <reference>" (`ImportPreparation.buildMemoWithReference`).
let private referenceRegex = new Regex(@"Ref:\s*(.+)$", RegexOptions.Compiled)

/// Die Reference aus einem Memo der Form "..., Ref: <reference>", wie der Comdirect-Import sie ins Memo der
/// Kassenbuch-Buchung schreibt.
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

/// Die Rangfolge der Stufen: Reference vor `import_id` vor unscharf. Liefert das
/// Urteil und den Treffer der entscheidenden Stufe. `fuzzyOf` liest Tag, Betrag und Payee eines unscharfen Treffers
/// für die Details. Die Details heißen `…FoundInYnab` (Name aus der Zeit vor ADR 0110), gelten für den Treffer im Kassenbuch.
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

// ============================================
// Duplikatprüfung gegen das Kassenbuch (ADR 0110, banking-import-sw1zc, banking-import-rw1j5)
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
/// gesetzt) mit Betrag und Tag ±1, egal welcher Payee (ADR 0093 Nachtrag, banking-import-pknvp).
let private candidateMatchesPossibly
    (config: DuplicateMatchConfig)
    (bankTx: BankTransaction)
    (candidate: Ledger.Persistence.DuplicateCandidate)
    : bool =
    let dateAndAmount =
        withinDays config bankTx.BookingDate candidate.Date && bankTx.Amount.Amount = candidate.Amount.Amount
    let isTransfer = candidate.TransferAccountId.IsSome || candidate.TransferEntryId.IsSome
    dateAndAmount && (payeesMatch bankTx.Payee candidate.Payee || isTransfer)

/// Das Urteil über einen Umsatz gegen die Buchungen des Kassenbuch-Kontos (ADR 0110 Punkt 1): die Stufen in der
/// Rangfolge von `judge`, dazu die Buchung, die das Urteil trägt. Passen mehrere Buchungen, trägt
/// die erste der Liste das Urteil; `loadDuplicateCandidates` liefert sie nach Datum und Id sortiert. Rein.
let detectDuplicateInLedger
    (config: DuplicateMatchConfig)
    (referenceOf: BankTransaction -> string option)
    (importIdOf: TransactionId -> string)
    (candidates: Ledger.Persistence.DuplicateCandidate list)
    (bankTx: BankTransaction)
    : DuplicateStatus * Ledger.Persistence.DuplicateCandidate option =
    let referenceMatch =
        match referenceOf bankTx with
        | Some reference -> candidates |> List.tryFind (candidateMatchesByReference reference)
        | None -> None
    let importIdMatch = candidates |> List.tryFind (candidateMatchesByImportId importIdOf bankTx)
    let fuzzyMatch = candidates |> List.tryFind (candidateMatchesPossibly config bankTx)
    judge bankTx referenceMatch importIdMatch fuzzyMatch (fun c -> c.Date, c.Amount.Amount, c.Payee)

/// Urteilt über jeden Umsatz gegen die Kandidaten aus dem Kassenbuch (banking-import-rw1j5, ADR 0110 Punkt 3) und
/// setzt `DuplicateStatus`. Dazu die Buchung, die das Urteil trägt: bei einem unsicheren Duplikat der Treffer für die
/// Wartemarke. `referenceOf` und `importIdOf` sind die Reference im Memo und die import_id-Bildung der Quelle
/// (`ImportScheme.ReferenceOf`, `ImportScheme.ImportIdOf`). Rein.
let markDuplicates
    (referenceOf: BankTransaction -> string option)
    (importIdOf: TransactionId -> string)
    (candidates: Ledger.Persistence.DuplicateCandidate list)
    (syncTransactions: SyncTransaction list)
    : (SyncTransaction * Ledger.Persistence.DuplicateCandidate option) list =
    syncTransactions
    |> List.map (fun syncTx ->
        let status, hit = detectDuplicateInLedger defaultConfig referenceOf importIdOf candidates syncTx.Transaction
        { syncTx with DuplicateStatus = status }, hit)
