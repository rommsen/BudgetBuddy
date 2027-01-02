/// Das Vorbereiten abgerufener Umsätze für das Kassenbuch (banking-import-h71zn, ADR 0119): `import_id` und Memo nach
/// dem Schema der Quelle, der Payee mit Vorrang der Regel und der Filter auf Umsätze nach dem Berliner Tag. Bis
/// banking-import-h71zn lag das im YNAB-Client (`prepareTransactions`, `buildTransactionRequest`,
/// `buildMemoWithReference`); die Werte sind unverändert. Rein.
module Server.ImportPreparation

open System
open Shared.Domain
open Server.MemoFormatting

/// Was im gespeicherten Memo vor der Reference steht. `DuplicateDetection.withoutReference` trennt dort wieder ab.
let [<Literal>] ReferenceSeparator = ", Ref: "

/// Das Memo mit Reference: `<Memo>, Ref: <Reference>`, Leerraum im Memo zusammengezogen. Wird es länger als
/// `memoLimit`, kürzt es das Memo von vorne (`...` davor), die Reference bleibt ganz: über sie findet die
/// Duplikatprüfung eine Comdirect-Buchung im Kassenbuch wieder (`DuplicateDetection.extractReference`).
let buildMemoWithReference (memo: string) (reference: string) : string =
    let compressedMemo = compressWhitespace memo
    let suffix = ReferenceSeparator + reference
    let fullMemo = $"{compressedMemo}{suffix}"

    if fullMemo.Length <= memoLimit then
        fullMemo
    else
        let availableForMemo = memoLimit - suffix.Length - 3 // 3 für "..."
        if availableForMemo <= 0 then
            // Die Reference allein ist schon zu lang: das Ende des ganzen Texts.
            fullMemo.Substring(fullMemo.Length - memoLimit)
        else
            let truncatedMemo = compressedMemo.Substring(compressedMemo.Length - availableForMemo)
            $"...{truncatedMemo}{suffix}"

/// Ein Umsatz, vorbereitet für das Kassenbuch: seine TransactionId, die `import_id` nach dem Schema der Quelle, der
/// Payee (`PayeeFormatting.resolvePayeeName`: Regel vor Bank, sonst `Unknown`) und das Memo nach dem Schema der Quelle.
type PreparedImport = {
    TransactionId: TransactionId
    ImportId: string
    PayeeName: string
    Memo: string
}

/// Das Ergebnis des Vorbereitens: was gebucht wird, und welche Umsätze ein Datum nach dem Berliner Tag tragen (sie
/// folgen beim Abruf an ihrem Tag, `FetchCounts.FutureDated`).
type PrepareResult = {
    ToBook: PreparedImport list
    FutureDatedTransactionIds: TransactionId list
}

/// Bereitet die Umsätze vor: Umsätze mit einem Tag nach `today` stehen nur unter
/// `FutureDatedTransactionIds`, die übrigen bekommen `import_id` (`importIdOf`), Memo (`memoOf`) und Payee. Die
/// Reihenfolge bleibt. `today` ist der Berliner Kalendertag, die Uhrzeit eines Umsatzes zählt nicht.
let prepareImport
    (importIdOf: TransactionId -> string)
    (memoOf: BankTransaction -> string)
    (today: DateTime)
    (transactions: SyncTransaction list)
    : PrepareResult =
    let futureDated, due =
        transactions
        |> List.partition (fun tx -> tx.Transaction.BookingDate.Date > today.Date)
    {
        ToBook =
            due
            |> List.map (fun tx ->
                { TransactionId = tx.Transaction.Id
                  ImportId = importIdOf tx.Transaction.Id
                  PayeeName = Server.PayeeFormatting.resolvePayeeName tx.PayeeOverride tx.Transaction.Payee
                  Memo = memoOf tx.Transaction })
        FutureDatedTransactionIds = futureDated |> List.map (fun tx -> tx.Transaction.Id)
    }
