module Tests.DuplicateDetectionTests

open System
open Expecto
open Shared.Domain
open Server.DuplicateDetection

// ============================================
// Test Helpers
// ============================================

/// Die Reference im Memo nach dem Comdirect-Schema, wie der Abruf sie übergibt.
let private comdirectReferenceOf = Server.BankImport.comdirectScheme.ReferenceOf

let createBankTransaction reference payee memo amount bookingDate =
    {
        Id = TransactionId (Guid.NewGuid().ToString())
        BookingDate = bookingDate
        Amount = { Amount = amount; Currency = "EUR" }
        Payee = payee
        Memo = memo
        Reference = reference
        RawData = ""
    }

// ============================================
// Reference Extraction Tests
// ============================================

[<Tests>]
let referenceExtractionTests =
    testList "Reference Extraction" [
        test "extractReference returns reference from standard format" {
            let memo = Some "Some payee, Some description, Ref: ABC123"
            let result = extractReference memo
            Expect.equal result (Some "ABC123") "Should extract reference"
        }

        test "extractReference handles reference with spaces" {
            let memo = Some "Some payee, Some description, Ref: ABC 123 XYZ"
            let result = extractReference memo
            Expect.equal result (Some "ABC 123 XYZ") "Should extract reference with spaces"
        }

        test "extractReference handles Ref with extra space" {
            let memo = Some "Some payee, Some description, Ref:    SPACES"
            let result = extractReference memo
            Expect.equal result (Some "SPACES") "Should trim extra spaces"
        }

        test "extractReference returns None for None memo" {
            let result = extractReference None
            Expect.equal result None "Should return None"
        }

        test "extractReference returns None for empty string" {
            let result = extractReference (Some "")
            Expect.equal result None "Should return None for empty string"
        }

        test "extractReference returns None for whitespace" {
            let result = extractReference (Some "   ")
            Expect.equal result None "Should return None for whitespace"
        }

        test "extractReference returns None for memo without Ref" {
            let result = extractReference (Some "Some payee, Some description without reference")
            Expect.equal result None "Should return None without Ref:"
        }
    ]

// ============================================
// Memo With Reference Tests (Regression tests for memo truncation bug)
// ============================================

/// Die Grenze für das Memo-Feld (aus der YNAB-Zeit, unverändert), bewusst als Literal: der Test soll rot werden, wenn die
/// Konstante im Produktionscode davon abweicht.
let private memoLimit = 300

/// Bis infrastructure-hdf7j stand hier eine Kopie der Produktionslogik, die Tests prüften also
/// die Kopie. Jetzt läuft jeder Fall gegen den echten Memo-Bau (seit banking-import-h71zn in ImportPreparation).
let private buildMemoWithReference = Server.ImportPreparation.buildMemoWithReference

[<Tests>]
let memoWithReferenceTests =
    testList "Memo With Reference (Regression Tests)" [
        test "short memo with reference stays intact" {
            // This test ensures that short memos don't get unnecessarily truncated
            let memo = "Short memo"
            let reference = "REF123456"
            let result = buildMemoWithReference memo reference

            Expect.equal result "Short memo, Ref: REF123456" "Short memo should stay intact with reference appended"
            Expect.isLessThanOrEqual result.Length memoLimit "Result should fit within YNAB limit"

            // Most importantly: extractReference must work!
            let extracted = extractReference (Some result)
            Expect.equal extracted (Some reference) "Reference must be extractable"
        }

        test "long memo is truncated from beginning, reference preserved" {
            // This test prevents regression of the bug where memos were truncated from the end,
            // cutting off the reference and breaking duplicate detection.
            let longMemo = String.replicate 350 "x"  // Way longer than limit
            let reference = "COMDIRECT123456789"
            let result = buildMemoWithReference longMemo reference

            Expect.equal result.Length memoLimit $"Result must be exactly {memoLimit} characters"
            Expect.stringStarts result "..." "Truncated memo should start with ..."
            Expect.stringEnds result $", Ref: {reference}" "Reference must be at the end"

            // Most importantly: extractReference must work!
            let extracted = extractReference (Some result)
            Expect.equal extracted (Some reference) "Reference must be extractable from truncated memo"
        }

        test "memo exactly at limit stays intact" {
            // Edge case: memo + reference equals exactly limit chars
            let reference = "REF12345"  // 8 chars
            let suffix = $", Ref: {reference}"  // ", Ref: REF12345" = 15 chars
            let memoLength = memoLimit - suffix.Length
            let memo = String.replicate memoLength "y"

            let result = buildMemoWithReference memo reference

            Expect.equal result.Length memoLimit $"Result should be exactly {memoLimit} characters"
            Expect.isFalse (result.StartsWith("...")) "Should not be truncated"

            let extracted = extractReference (Some result)
            Expect.equal extracted (Some reference) "Reference must be extractable"
        }

        test "reference with special characters is preserved" {
            // Comdirect references can contain various characters
            let memo = "Test transaction"
            let reference = "2025-12-07-ABC/123.456"
            let result = buildMemoWithReference memo reference

            let extracted = extractReference (Some result)
            Expect.equal extracted (Some reference) "Reference with special chars must be extractable"
        }

        test "very long reference still works" {
            // Edge case: reference is unusually long (but still fits)
            let memo = "Short"
            let reference = String.replicate 50 "R"  // 50 char reference
            let result = buildMemoWithReference memo reference

            Expect.isLessThanOrEqual result.Length memoLimit "Result should fit within limit"

            let extracted = extractReference (Some result)
            Expect.equal extracted (Some reference) "Long reference must be extractable"
        }

        test "duplicate detection works with constructed memo" {
            // Ende zu Ende: eine Kassenbuch-Buchung, deren Memo buildMemoWithReference gebaut hat (gekürzt), ist für
            // denselben Umsatz ein sicheres Duplikat über die Reference.
            let reference = "UNIQUE_REF_123"
            let bankMemo = String.replicate 350 "m"  // Long memo that will be truncated
            let constructedMemo = buildMemoWithReference bankMemo reference

            let bankTx = createBankTransaction reference (Some "Payee") bankMemo -50m DateTime.Today
            let inLedger : Ledger.Persistence.DuplicateCandidate =
                { EntryId = Ledger.Events.newEntryId (); Date = DateTime.Today.AddDays 9.0; Amount = { Amount = -1m; Currency = "EUR" }
                  Payee = None; Memo = Some constructedMemo; CategoryId = None; CategoryName = None; ImportIds = []
                  TransferAccountId = None; TransferEntryId = None; YnabTransactionId = None }

            match detectDuplicateInLedger comdirectReferenceOf generateImportId [ inLedger ] bankTx with
            | ConfirmedDuplicate, Some hit -> Expect.equal hit.EntryId inLedger.EntryId "über die Reference im Memo"
            | other -> failtestf "sicheres Duplikat erwartet, war %A" other
        }

        test "multiple whitespaces are compressed to single space" {
            // Comdirect memos often have multiple spaces
            let memo = "Payment   from    John   Doe"
            let reference = "REF123"
            let result = buildMemoWithReference memo reference

            Expect.equal result "Payment from John Doe, Ref: REF123" "Multiple spaces should be compressed"

            let extracted = extractReference (Some result)
            Expect.equal extracted (Some reference) "Reference must be extractable"
        }

        test "tabs and newlines are compressed to single space" {
            // Various whitespace characters should be normalized
            let memo = "Line1\t\tTabbed\nNewline"
            let reference = "REF456"
            let result = buildMemoWithReference memo reference

            Expect.equal result "Line1 Tabbed Newline, Ref: REF456" "All whitespace should be compressed"
        }

        test "leading and trailing whitespace is trimmed" {
            let memo = "   Trimmed memo   "
            let reference = "REF789"
            let result = buildMemoWithReference memo reference

            Expect.equal result "Trimmed memo, Ref: REF789" "Whitespace should be trimmed"
        }
    ]

// ============================================
// Duplikatprüfung gegen das Kassenbuch (banking-import-sw1zc, ADR 0110)
// ============================================

/// Das Urteil als Wort, damit die erwarteten Urteile als Literale im Test stehen.
let private verdictOf (status: DuplicateStatus) =
    match status with
    | ConfirmedDuplicate -> "sicher"
    | PossibleDuplicate -> "unsicher"
    | NotDuplicate -> "kein"

/// Eine Buchung im Kassenbuch als Kandidat, erfundene Daten. Ohne Angabe kein Übertrag, ohne Kategorie, mit YNAB verknüpft.
let private candidate (date: DateTime) (amount: decimal) (payee: string option) (memo: string option) (importIds: string list) : Ledger.Persistence.DuplicateCandidate =
    { EntryId = Ledger.Events.newEntryId ()
      Date = date
      Amount = { Amount = amount; Currency = "EUR" }
      Payee = payee
      Memo = memo
      CategoryId = None
      CategoryName = None
      ImportIds = importIds
      TransferAccountId = None
      TransferEntryId = None
      YnabTransactionId = Some "ynab-erfunden" }

[<Tests>]
let ledgerDuplicateTests =
    // Die Fälle der früheren Prüfung gegen YNAB (`detectDuplicate`, bis banking-import-h71zn), die Urteile stehen als
    // Literale da.
    let day = DateTime(2026, 11, 20)
    let bankTx = createBankTransaction "REF-KASSENBUCH-1" (Some "Bäckerei Beispiel") "Brötchen" -4.20m day
    let judge candidates =
        detectDuplicateInLedger comdirectReferenceOf generateImportId candidates bankTx
        |> fun (status, hit) -> status, hit |> Option.map (fun (c: Ledger.Persistence.DuplicateCandidate) -> c.EntryId)
    let verdict candidates = judge candidates |> fst |> verdictOf
    let unrelated = candidate day -99m (Some "Anderer Laden") None []
    testList "Duplikatprüfung gegen das Kassenbuch" [
        test "die Reference im Memo ist ein sicheres Duplikat" {
            Expect.equal (verdict [ candidate (day.AddDays 9.0) -1m None (Some "Brötchen, Ref: REF-KASSENBUCH-1") [] ]) "sicher" "Reference"
        }

        test "die import_id als Verknüpfung ist ein sicheres Duplikat" {
            Expect.equal (verdict [ candidate (day.AddDays 9.0) -1m None None [ generateImportId bankTx.Id ] ]) "sicher" "import_id"
        }

        test "eine Ersatz-import_id mit :r1 ist ein sicheres Duplikat" {
            Expect.equal (verdict [ candidate (day.AddDays 9.0) -1m None None [ generateImportId bankTx.Id + ":r1" ] ]) "sicher" ":r1"
        }

        // Regressionstest (aus den früheren `matchesByImportId`-Tests): Comdirect-TransactionIds enthalten „/“. Früher
        // fiel der Teil ab dem „/“ in der Duplikatprüfung weg, kein Umsatz fand seine import_id.
        test "eine Comdirect-TransactionId mit Schrägstrich findet ihre import_id im Kassenbuch" {
            for comdirectId in [ "ERF0000000000001/12345"; "ERF0000000000002/1"; "ERF0000000000003/54321" ] do
                let tx = { bankTx with Id = TransactionId comdirectId; Reference = "andere" }
                let hit = candidate (day.AddDays 9.0) -1m None None [ generateImportId (TransactionId comdirectId) ]
                let status, _ = detectDuplicateInLedger comdirectReferenceOf generateImportId [ hit ] tx
                Expect.equal (verdictOf status) "sicher" comdirectId
        }

        // categorization-sr0zs: das Memo derselben Buchung lautet nach dem Fix anders. Sie darf kein zweites Mal
        // gebucht werden, weder über die Reference im alten Memo noch über die import_id.
        test "eine vor der Bereinigung der Zeilennummern gebuchte Buchung wird beim nächsten Abruf wiedererkannt" {
            let remittance = "01" + "Beitrag".PadRight 34 + "Z" + "02ahlung Mai"
            let json =
                $"""{{"values":[{{"bookingDate":"2026-11-20","amount":{{"value":"-4.20","unit":"EUR"}},"reference":"ERF-4/1","remittanceInfo":"{remittance}"}}]}}"""
            match Thoth.Json.Net.Decode.fromString (Server.ComdirectClient.transactionsDecoderWith ignore) json with
            | Ok [ transaction ] ->
                let plan candidates =
                    match Server.RulesEngine.classifyTransactions day { Rules = []; Precedences = [] } [ transaction ] with
                    | Ok classified -> Server.BankImport.planImport Server.BankImport.comdirectScheme day Map.empty candidates classified
                    | Error errors -> failtest $"ohne Regeln kein Fehler: {errors}"
                let booked memo importIds = candidate (day.AddDays 9.0) -1m None memo importIds
                for name, hit in
                    [ "Reference", booked (Some "Beitrag Z02ahlung Mai, Ref: ERF-4/1") []
                      "import_id", booked (Some "Beitrag Z02ahlung Mai") [ "BB:ERF4/1" ] ] do
                    let result = plan [ hit ]
                    Expect.isEmpty result.ToBook $"{name}: keine zweite Buchung"
                    Expect.equal result.SafeDuplicatesSkipped 1 $"{name}: sicheres Duplikat"
            | other -> failtest $"ein Umsatz erwartet: {other}"
        }

        test "eine fremde import_id ist kein Duplikat" {
            Expect.equal (verdict [ candidate (day.AddDays 9.0) -1m None None [ "BB:ANDERE" ]; unrelated ]) "kein" "fremd"
        }

        test "Betrag und Payee gleich am Vortag, am selben Tag und am Folgetag sind unsichere Duplikate, zwei Tage später nicht" {
            let at offset = verdict [ candidate (day.AddDays offset) -4.20m (Some "Bäckerei Beispiel") None [] ]
            Expect.equal [ at -1.0; at 0.0; at 1.0; at 2.0 ] [ "unsicher"; "unsicher"; "unsicher"; "kein" ] "Tag -1, 0, +1, +2"
        }

        test "ein um 0,01 verschiedener Betrag ist kein Duplikat" {
            Expect.equal (verdict [ candidate day -4.21m (Some "Bäckerei Beispiel") None [] ]) "kein" "Betrag"
        }

        test "der Payee passt in beide Richtungen, wenn einer den anderen enthält" {
            Expect.equal (verdict [ candidate day -4.20m (Some "BÄCKEREI") None [] ]) "unsicher" "Kassenbuch im Bank-Payee"
            Expect.equal (verdict [ candidate day -4.20m (Some "Bäckerei Beispiel GmbH Filiale 3") None [] ]) "unsicher" "Bank-Payee im Kassenbuch"
        }

        test "ohne Payee im Kassenbuch ist es kein Duplikat" {
            Expect.equal (verdict [ candidate day -4.20m None None [] ]) "kein" "Payee fehlt"
        }

        // Intakt-Fall zu banking-import-pknvp, bis banking-import-h71zn in der YNAB-Prüfung: nur ein Übertrag darf einen
        // fremden Payee tragen. Eine Buchung ohne Übertrag mit anderem Payee bei gleichem Betrag und Tag ist ein eigener
        // Umsatz; als Treffer hielte sie ihn als „doppelt?“ fest.
        test "eine Buchung ohne Übertrag mit anderem Payee, gleichem Betrag und Tag ist kein Duplikat" {
            Expect.equal (verdict [ candidate day -4.20m (Some "Tankstelle Nord") None [] ]) "kein" "anderer Payee"
        }

        test "ein Übertrag mit fremdem Payee, gleichem Betrag und Tag ist ein unsicheres Duplikat" {
            let transfer =
                { candidate (day.AddDays 1.0) -4.20m (Some "Transfer : Tagesgeld") None [] with
                    TransferAccountId = Some (Shared.Domain.LedgerAccountId (Guid.Parse "11111111-2222-3333-4444-555555555555")) }
            Expect.equal (verdict [ transfer ]) "unsicher" "Übertrag"
        }

        test "ein Übertrag, bei dem nur die Gegenbuchung gesetzt ist, ist am Vortag ein unsicheres Duplikat, egal welcher Payee" {
            let transfer =
                { candidate (day.AddDays -1.0) -4.20m (Some "Ganz anders") None [] with
                    TransferEntryId = Some (Ledger.Events.newEntryId ()) }
            let status, hit = judge [ transfer ]
            Expect.equal (verdictOf status) "unsicher" "nur TransferEntryId"
            Expect.equal hit (Some transfer.EntryId) "der Übertrag ist der Treffer"
        }

        test "ein Übertrag zwei Tage später ist kein Treffer" {
            let transfer =
                { candidate (day.AddDays 2.0) -4.20m (Some "Transfer : Tagesgeld") None [] with
                    TransferAccountId = Some (Shared.Domain.LedgerAccountId (Guid.Parse "11111111-2222-3333-4444-555555555555")) }
            Expect.equal (judge [ transfer ] |> fun (status, hit) -> verdictOf status, hit) ("kein", None) "zwei Tage später"
        }

        test "ein Übertrag mit anderem Betrag ist kein Treffer" {
            let transfer =
                { candidate day -4.21m (Some "Transfer : Tagesgeld") None [] with
                    TransferEntryId = Some (Ledger.Events.newEntryId ()) }
            Expect.equal (judge [ transfer ] |> fun (status, hit) -> verdictOf status, hit) ("kein", None) "anderer Betrag"
        }

        test "ein Ref im Memo für eine andere Reference ist kein sicheres Duplikat" {
            let otherRef = candidate (day.AddDays 9.0) -1m None (Some "Brötchen, Ref: REF-KASSENBUCH-2") []
            Expect.equal (judge [ otherRef ] |> fun (status, hit) -> verdictOf status, hit) ("kein", None) "fremde Reference"
        }

        test "die Reference geht der import_id vor und die import_id dem unscharfen Treffer" {
            let fuzzy = candidate day -4.20m (Some "Bäckerei Beispiel") None []
            let byImportId = candidate (day.AddDays 9.0) -1m None None [ generateImportId bankTx.Id ]
            let byReference = candidate (day.AddDays 9.0) -2m None (Some "x, Ref: REF-KASSENBUCH-1") []
            let status, hit = judge [ fuzzy; byImportId; byReference ]
            Expect.equal (verdictOf status, hit) ("sicher", Some byReference.EntryId) "Reference zuerst"
            let status, hit = judge [ fuzzy; byImportId ]
            Expect.equal (verdictOf status, hit) ("sicher", Some byImportId.EntryId) "dann import_id"
            let status, hit = judge [ unrelated; fuzzy ]
            Expect.equal (verdictOf status, hit) ("unsicher", Some fuzzy.EntryId) "dann unscharf"
        }

        test "eine Quelle ohne Reference im Memo erkennt kein sicheres Duplikat über ein Ref im Memo" {
            let withRef = candidate (day.AddDays 9.0) -1m None (Some "Text, Ref: ING:0123456789abcdef0123456789ab") []
            let ingTx = createBankTransaction "ING:0123456789abcdef0123456789ab" (Some "Kiosk") "Text" -1m day
            let status, hit = detectDuplicateInLedger (fun _ -> None) (fun (TransactionId id) -> id) [ withRef ] ingTx
            Expect.equal (verdictOf status, hit) ("kein", None) "ING: kein Abgleich übers Memo"
        }

        // banking-import-rw1j5: `markDuplicates` urteilt über jeden Umsatz gegen die Kandidaten und gibt den Treffer mit.
        test "markDuplicates setzt je Umsatz das Urteil gegen das Kassenbuch und nennt den Treffer" {
            let sync (tx: BankTransaction) =
                { Transaction = tx; Status = Pending; CategoryId = None; CategoryName = None; MatchedRuleId = None
                  PayeeOverride = None; ExternalLinks = []; DuplicateStatus = NotDuplicate
                  Splits = None; SuggestedByOrderId = None; ReviewSteps = [] }
            let byReference = candidate (day.AddDays 9.0) -1m None (Some "Brötchen, Ref: REF-KASSENBUCH-1") []
            let fuzzy = candidate day -7m (Some "Kiosk") None []
            let other = createBankTransaction "REF-KASSENBUCH-3" (Some "Kiosk") "Zeitung" -7m day
            let third = createBankTransaction "REF-KASSENBUCH-4" (Some "Tankstelle") "Benzin" -60m day
            let result = markDuplicates comdirectReferenceOf generateImportId [ byReference; fuzzy ] [ sync bankTx; sync other; sync third ]
            Expect.equal
                (result |> List.map (fun (tx, hit) -> verdictOf tx.DuplicateStatus, hit |> Option.map (fun (c: Ledger.Persistence.DuplicateCandidate) -> c.EntryId)))
                [ "sicher", Some byReference.EntryId; "unsicher", Some fuzzy.EntryId; "kein", None ]
                "je Umsatz Urteil und Treffer"
        }
    ]
