module ImportPreparationTests

// Das Vorbereiten des Imports (banking-import-h71zn): `import_id`, Memo mit `, Ref:` und Kürzung, Payee und der Filter
// auf Umsätze in der Zukunft, je für das Comdirect- und das ING-Schema. Die Fälle stammen aus den früheren
// Tests des YNAB-Clients (`prepareTransactions`, `buildMemoWithReference`); die erwarteten Werte sind die, die der Abruf vor
// dem Umzug ins BB-Modul bekam. Reine Funktionen, keine Datenbank. Erfundene Umsätze.

open System
open Expecto
open Shared.Domain

/// Was ein vorbereiteter Umsatz für das Kassenbuch trägt: TransactionId, `import_id`, Payee und Memo.
type private Prepared = { Id: TransactionId; ImportId: string; Payee: string; Memo: string }

/// Das Vorbereiten, wie der Abruf es aufruft: die vorbereiteten Umsätze und die TransactionIds mit Datum nach `today`.
let private prepare
    (importIdOf: TransactionId -> string)
    (memoOf: BankTransaction -> string)
    (today: DateTime)
    (transactions: SyncTransaction list)
    : Prepared list * TransactionId list =
    let result = Server.ImportPreparation.prepareImport importIdOf memoOf today transactions
    result.ToBook |> List.map (fun p -> { Id = p.TransactionId; ImportId = p.ImportId; Payee = p.PayeeName; Memo = p.Memo }),
    result.FutureDatedTransactionIds

let private comdirect = Server.BankImport.comdirectScheme
let private ing = Server.Ing.IngImport.ingScheme

let private today = DateTime(2026, 9, 11)

let private makeTx (id: string) (status: TransactionStatus) (date: DateTime) : SyncTransaction = {
    Transaction = {
        Id = TransactionId id
        BookingDate = date
        Amount = { Amount = -10m; Currency = "EUR" }
        Payee = Some "Laden"
        Memo = "Test"
        Reference = id
        RawData = "{}"
    }
    Status = status
    CategoryId = Some (YnabCategoryId (Guid.Parse "c1b2a3d4-e5f6-7890-abcd-ef1234567890"))
    CategoryName = Some "Kategorie"
    MatchedRuleId = None
    PayeeOverride = None
    ExternalLinks = []
    DuplicateStatus = NotDuplicate (emptyDetectionDetails id)
    Splits = None
    SuggestedByOrderId = None
    ReviewSteps = []
}

let private single (prepared: Prepared list * TransactionId list) : Prepared =
    match prepared with
    | [ p ], [] -> p
    | other -> failtestf "genau ein vorbereiteter Umsatz erwartet, war %A" other

[<Tests>]
let importPreparationTests =
    testList "ImportPreparation (Vorbereiten des Imports)" [

        testCase "Comdirect: import_id ist BB: plus Reference ohne Bindestriche, Memo trägt die Reference" <| fun () ->
            let p = prepare comdirect.ImportIdOf comdirect.MemoOf today [ makeTx "ab-12-cd" AutoCategorized today ] |> single
            Expect.equal (p.Id, p.ImportId, p.Payee, p.Memo) (TransactionId "ab-12-cd", "BB:ab12cd", "Laden", "Test, Ref: ab-12-cd")
                "Zeichen für Zeichen wie vor dem Umzug"

        testCase "Comdirect: Leerraum im Memo wird zusammengezogen, die Reference bleibt am Ende" <| fun () ->
            let tx = makeTx "REF-7" AutoCategorized today
            let tx = { tx with Transaction = { tx.Transaction with Memo = "Kauf   im\n Laden" } }
            let p = prepare comdirect.ImportIdOf comdirect.MemoOf today [ tx ] |> single
            Expect.equal p.Memo "Kauf im Laden, Ref: REF-7" "zusammengezogen"

        testCase "Comdirect: ein langes Memo wird vorne gekürzt, die Reference bleibt ganz" <| fun () ->
            let tx = makeTx "REF123" AutoCategorized today
            let longMemo = String.replicate 40 "abcdefghij"
            let tx = { tx with Transaction = { tx.Transaction with Memo = longMemo } }
            let p = prepare comdirect.ImportIdOf comdirect.MemoOf today [ tx ] |> single
            let suffix = ", Ref: REF123"
            let kept = longMemo.Substring(longMemo.Length - (300 - suffix.Length - 3))
            Expect.equal p.Memo $"...{kept}{suffix}" "vorne gekürzt auf 300 Zeichen"
            Expect.equal p.Memo.Length 300 "genau die Grenze"

        testProperty "Comdirect: das Memo hält die 300 Zeichen ein und endet mit der Reference" <| fun (text: string) (repeat: int) ->
            let memo = if isNull text then text else String.replicate ((repeat &&& 0x7fffffff) % 50 + 1) text
            if not (String.IsNullOrEmpty memo) then
                let result = Server.ImportPreparation.buildMemoWithReference memo "REF123"
                result.Length <= 300 && result.EndsWith ", Ref: REF123"
            else
                true

        testCase "ING: import_id ist der Schlüssel, das Memo ohne Reference, auf 300 Zeichen gekürzt" <| fun () ->
            let tx = makeTx "ING:schluessel-1" AutoCategorized today
            let tx = { tx with Transaction = { tx.Transaction with Memo = String.replicate 31 "0123456789" } }
            let p = prepare ing.ImportIdOf ing.MemoOf today [ tx ] |> single
            Expect.equal p.ImportId "ING:schluessel-1" "der Schlüssel"
            Expect.equal p.Memo (Server.MemoFormatting.truncateMemo tx.Transaction.Memo) "gekürzt wie bisher"
            Expect.equal p.Memo.Length 300 "300 Zeichen"
            Expect.isFalse (p.Memo.Contains "Ref:") "keine Reference"

        testCase "import_id und Memo kommen aus dem Schema der Quelle" <| fun () ->
            let p =
                prepare (fun (TransactionId id) -> $"X:{id}") (fun bankTx -> $"M:{bankTx.Memo}") today
                    [ makeTx "tx-schema" AutoCategorized today ]
                |> single
            Expect.equal (p.ImportId, p.Memo) ("X:tx-schema", "M:Test") "beide Werte aus dem Schema"

        testCase "der Payee einer Regel ersetzt den Payee der Bank" <| fun () ->
            let tx = { makeTx "tx-payee" AutoCategorized today with PayeeOverride = Some "Bäckerei Muster" }
            let p = prepare comdirect.ImportIdOf comdirect.MemoOf today [ tx ] |> single
            Expect.equal p.Payee "Bäckerei Muster" "Payee der Regel"

        testCase "ohne Payee der Bank und ohne Regel heißt der Payee wie bisher Unknown" <| fun () ->
            let tx = makeTx "tx-nopayee" AutoCategorized today
            let tx = { tx with Transaction = { tx.Transaction with Payee = None } }
            let p = prepare comdirect.ImportIdOf comdirect.MemoOf today [ tx ] |> single
            Expect.equal p.Payee "Unknown" "fester Text"

        testCase "ein Umsatz nach dem Berliner Tag wird nicht vorbereitet und steht unter FutureDated" <| fun () ->
            let due = makeTx "tx-due" AutoCategorized today
            let future = makeTx "tx-future" AutoCategorized (today.AddDays 1.0)
            let prepared, futureDated = prepare comdirect.ImportIdOf comdirect.MemoOf today [ due; future ]
            Expect.equal (prepared |> List.map (fun p -> p.Id)) [ due.Transaction.Id ] "nur der fällige"
            Expect.equal futureDated [ future.Transaction.Id ] "der zukünftige zählt als FutureDated"

        testCase "die Uhrzeit des Umsatzes zählt nicht, nur sein Tag" <| fun () ->
            let lateToday = makeTx "tx-late" AutoCategorized (today.AddHours 23.0)
            let prepared, futureDated = prepare ing.ImportIdOf ing.MemoOf today [ lateToday ]
            Expect.equal (prepared |> List.map (fun p -> p.Id), futureDated) ([ lateToday.Transaction.Id ], []) "heute ist fällig"

        testCase "ein übersprungener Umsatz wird nie vorbereitet und zählt nicht als FutureDated" <| fun () ->
            let skipped = makeTx "tx-skip" Skipped (today.AddDays 2.0)
            let prepared, futureDated = prepare comdirect.ImportIdOf comdirect.MemoOf today [ skipped ]
            Expect.equal (prepared, futureDated) ([], []) "nichts"

        testCase "die Reihenfolge der Umsätze bleibt" <| fun () ->
            let txs = [ makeTx "c" AutoCategorized today; makeTx "a" AutoCategorized today; makeTx "b" AutoCategorized today ]
            let prepared, _ = prepare comdirect.ImportIdOf comdirect.MemoOf today txs
            Expect.equal (prepared |> List.map (fun p -> p.Id)) (txs |> List.map (fun t -> t.Transaction.Id)) "wie übergeben"
    ]
