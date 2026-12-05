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

let createYnabTransaction id date amount payee memo importId =
    {
        Id = id
        Date = date
        Amount = { Amount = amount; Currency = "EUR" }
        Payee = payee
        Memo = memo
        ImportId = importId
        CategoryId = None
        CategoryName = None
        TransferAccountId = None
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
// Match By Reference Tests
// ============================================

[<Tests>]
let matchByReferenceTests =
    testList "Match By Reference" [
        test "matchesByReference returns true when references match" {
            let bankTx = createBankTransaction "REF123" (Some "Payee") "Memo" -50m DateTime.Today
            let ynabTx = createYnabTransaction "id1" DateTime.Today -50m (Some "Payee") (Some "Description, Ref: REF123") None

            let result = matchesByReference bankTx.Reference ynabTx
            Expect.isTrue result "Should match by reference"
        }

        test "matchesByReference returns false when references differ" {
            let bankTx = createBankTransaction "REF123" (Some "Payee") "Memo" -50m DateTime.Today
            let ynabTx = createYnabTransaction "id1" DateTime.Today -50m (Some "Payee") (Some "Description, Ref: REF456") None

            let result = matchesByReference bankTx.Reference ynabTx
            Expect.isFalse result "Should not match different references"
        }

        test "matchesByReference returns false when YNAB memo has no reference" {
            let bankTx = createBankTransaction "REF123" (Some "Payee") "Memo" -50m DateTime.Today
            let ynabTx = createYnabTransaction "id1" DateTime.Today -50m (Some "Payee") (Some "Description without reference") None

            let result = matchesByReference bankTx.Reference ynabTx
            Expect.isFalse result "Should not match without reference"
        }

        test "matchesByReference returns false when YNAB memo is None" {
            let bankTx = createBankTransaction "REF123" (Some "Payee") "Memo" -50m DateTime.Today
            let ynabTx = createYnabTransaction "id1" DateTime.Today -50m (Some "Payee") None None

            let result = matchesByReference bankTx.Reference ynabTx
            Expect.isFalse result "Should not match when memo is None"
        }
    ]

// ============================================
// Match By Import ID Tests
// ============================================

[<Tests>]
let matchByImportIdTests =
    testList "Match By Import ID" [
        test "matchesByImportId returns true when import IDs match" {
            let txId = TransactionId "TX123"
            let bankTx = createBankTransaction "ref" (Some "Payee") "Memo" -50m DateTime.Today
            let bankTx' = { bankTx with Id = txId }
            // Use Domain.generateImportId to ensure test uses same format as production code
            let importId = generateImportId txId
            let ynabTx = createYnabTransaction "id1" DateTime.Today -50m (Some "Payee") None (Some importId)

            let result = matchesByImportId generateImportId bankTx' ynabTx
            Expect.isTrue result "Should match by import ID"
        }

        test "matchesByImportId returns false when import ID format differs" {
            let bankTx = createBankTransaction "ref" (Some "Payee") "Memo" -50m DateTime.Today
            let ynabTx = createYnabTransaction "id1" DateTime.Today -50m (Some "Payee") None (Some "OTHER:TX123:12345")

            let result = matchesByImportId generateImportId bankTx ynabTx
            Expect.isFalse result "Should not match different format"
        }

        test "matchesByImportId returns false when import ID is None" {
            let bankTx = createBankTransaction "ref" (Some "Payee") "Memo" -50m DateTime.Today
            let ynabTx = createYnabTransaction "id1" DateTime.Today -50m (Some "Payee") None None

            let result = matchesByImportId generateImportId bankTx ynabTx
            Expect.isFalse result "Should not match when import ID is None"
        }

        test "matchesByImportId handles Comdirect IDs with slashes correctly" {
            // Regression test: Comdirect transaction IDs contain "/" which must be preserved
            // Bug: Previously the "/" part was stripped during duplicate detection,
            // causing all imports to fail matching and showing 0 imported
            let comdirectId = "3I2C21XS1ZXDAP9P/33825"
            let txId = TransactionId comdirectId
            let bankTx = createBankTransaction "ref" (Some "Payee") "Memo" -50m DateTime.Today
            let bankTx' = { bankTx with Id = txId }
            let importId = generateImportId txId  // "BB:3I2C21XS1ZXDAP9P/33825"
            let ynabTx = createYnabTransaction "id1" DateTime.Today -50m (Some "Payee") None (Some importId)

            let result = matchesByImportId generateImportId bankTx' ynabTx
            Expect.isTrue result "Should match Comdirect IDs with slashes"
        }

        test "matchesByImportId handles various Comdirect ID formats" {
            // Test multiple real-world Comdirect ID formats
            let testCases = [
                "CT5C21XS1QDXBSSR/1"      // Short number suffix
                "812C21XO44C45GZB/71930"  // Long number suffix
                "8I2C21XR2FFTBT7T/24249"  // Another format
            ]
            for comdirectId in testCases do
                let txId = TransactionId comdirectId
                let bankTx = createBankTransaction "ref" (Some "Payee") "Memo" -50m DateTime.Today
                let bankTx' = { bankTx with Id = txId }
                let importId = generateImportId txId
                let ynabTx = createYnabTransaction "id1" DateTime.Today -50m (Some "Payee") None (Some importId)

                let result = matchesByImportId generateImportId bankTx' ynabTx
                Expect.isTrue result (sprintf "Should match Comdirect ID: %s" comdirectId)
        }
    ]

// ============================================
// Match By Date/Amount/Payee Tests
// ============================================

[<Tests>]
let matchByDateAmountPayeeTests =
    testList "Match By Date/Amount/Payee" [
        test "matchesByDateAmountPayee returns true for exact match" {
            let today = DateTime.Today
            let bankTx = createBankTransaction "ref" (Some "AMAZON EU") "Memo" -50.00m today
            let ynabTx = createYnabTransaction "id1" today -50.00m (Some "AMAZON EU") None None

            let result = matchesByDateAmountPayee defaultConfig bankTx ynabTx
            Expect.isTrue result "Should match exactly"
        }

        test "matchesByDateAmountPayee returns true when payee contains other" {
            let today = DateTime.Today
            let bankTx = createBankTransaction "ref" (Some "AMAZON EU SARL") "Memo" -50.00m today
            let ynabTx = createYnabTransaction "id1" today -50.00m (Some "AMAZON EU") None None

            let result = matchesByDateAmountPayee defaultConfig bankTx ynabTx
            Expect.isTrue result "Should match when payee contains"
        }

        test "matchesByDateAmountPayee returns true for date within tolerance" {
            let today = DateTime.Today
            let yesterday = today.AddDays(-1.0)
            let bankTx = createBankTransaction "ref" (Some "PAYEE") "Memo" -50.00m today
            let ynabTx = createYnabTransaction "id1" yesterday -50.00m (Some "PAYEE") None None

            let result = matchesByDateAmountPayee defaultConfig bankTx ynabTx
            Expect.isTrue result "Should match within date tolerance"
        }

        test "matchesByDateAmountPayee returns false for date outside tolerance" {
            let today = DateTime.Today
            let threeDaysAgo = today.AddDays(-3.0)
            let bankTx = createBankTransaction "ref" (Some "PAYEE") "Memo" -50.00m today
            let ynabTx = createYnabTransaction "id1" threeDaysAgo -50.00m (Some "PAYEE") None None

            let result = matchesByDateAmountPayee defaultConfig bankTx ynabTx
            Expect.isFalse result "Should not match outside date tolerance"
        }

        test "matchesByDateAmountPayee returns false for different amounts" {
            let today = DateTime.Today
            let bankTx = createBankTransaction "ref" (Some "PAYEE") "Memo" -50.00m today
            let ynabTx = createYnabTransaction "id1" today -51.00m (Some "PAYEE") None None

            let result = matchesByDateAmountPayee defaultConfig bankTx ynabTx
            Expect.isFalse result "Should not match different amounts"
        }

        test "matchesByDateAmountPayee returns false for different payees" {
            let today = DateTime.Today
            let bankTx = createBankTransaction "ref" (Some "PAYEE A") "Memo" -50.00m today
            let ynabTx = createYnabTransaction "id1" today -50.00m (Some "PAYEE B") None None

            let result = matchesByDateAmountPayee defaultConfig bankTx ynabTx
            Expect.isFalse result "Should not match different payees"
        }

        test "matchesByDateAmountPayee is case insensitive" {
            let today = DateTime.Today
            let bankTx = createBankTransaction "ref" (Some "payee") "Memo" -50.00m today
            let ynabTx = createYnabTransaction "id1" today -50.00m (Some "PAYEE") None None

            let result = matchesByDateAmountPayee defaultConfig bankTx ynabTx
            Expect.isTrue result "Should match case-insensitively"
        }

        test "matchesByDateAmountPayee returns false when payee is missing" {
            let today = DateTime.Today
            let bankTx = createBankTransaction "ref" None "Memo" -50.00m today
            let ynabTx = createYnabTransaction "id1" today -50.00m (Some "PAYEE") None None

            let result = matchesByDateAmountPayee defaultConfig bankTx ynabTx
            Expect.isFalse result "Should not match when payee is missing"
        }
    ]

// ============================================
// Detect Duplicate Tests
// ============================================

[<Tests>]
let detectDuplicateTests =
    testList "Detect Duplicate" [
        test "detectDuplicate returns ConfirmedDuplicate for reference match" {
            let bankTx = createBankTransaction "REF123" (Some "Payee") "Memo" -50m DateTime.Today
            let ynabTransactions = [
                createYnabTransaction "id1" DateTime.Today -50m (Some "Payee") (Some "Desc, Ref: REF123") None
            ]

            let result = detectDuplicate defaultConfig comdirectReferenceOf generateImportId ynabTransactions bankTx
            match result with
            | ConfirmedDuplicate (ref, _) -> Expect.equal ref "REF123" "Should be confirmed duplicate"
            | _ -> failwith "Expected ConfirmedDuplicate"
        }

        test "detectDuplicate returns ConfirmedDuplicate for import ID match" {
            let txId = TransactionId "TX789"
            let bankTx = { createBankTransaction "REF456" (Some "Payee") "Memo" -50m DateTime.Today with Id = txId }
            // Use Domain.generateImportId to ensure test uses same format as production code
            let importId = generateImportId txId
            let ynabTransactions = [
                createYnabTransaction "id1" DateTime.Today -50m (Some "Payee") None (Some importId)
            ]

            let result = detectDuplicate defaultConfig comdirectReferenceOf generateImportId ynabTransactions bankTx
            match result with
            | ConfirmedDuplicate (_, _) -> ()
            | _ -> failwith "Expected ConfirmedDuplicate"
        }

        test "ein Treffer nur über Datum, Betrag und Payee ist ein unsicheres Duplikat mit dem Payee des Treffers" {
            let today = DateTime.Today
            let bankTx = createBankTransaction "NEW_REF" (Some "AMAZON EU") "Memo" -50m today
            let ynabTransactions = [
                createYnabTransaction "id1" today -50m (Some "AMAZON EU") (Some "No reference") None
            ]

            let result = detectDuplicate defaultConfig comdirectReferenceOf generateImportId ynabTransactions bankTx
            match result with
            | PossibleDuplicate details ->
                Expect.equal details.FuzzyMatchPayee (Some "AMAZON EU") "die Details nennen den Payee des Treffers"
            | _ -> failwith "Expected PossibleDuplicate"
        }

        test "detectDuplicate returns NotDuplicate when no match" {
            let today = DateTime.Today
            let tenDaysAgo = today.AddDays(-10.0)
            let bankTx = createBankTransaction "REF123" (Some "Unique Payee") "Memo" -123.45m today
            let ynabTransactions = [
                createYnabTransaction "id1" tenDaysAgo -50m (Some "Other Payee") None None
            ]

            let result = detectDuplicate defaultConfig comdirectReferenceOf generateImportId ynabTransactions bankTx
            match result with
            | NotDuplicate _ -> ()
            | _ -> failwith "Expected NotDuplicate"
        }

        test "detectDuplicate returns NotDuplicate for empty YNAB transactions" {
            let bankTx = createBankTransaction "REF123" (Some "Payee") "Memo" -50m DateTime.Today
            let result = detectDuplicate defaultConfig comdirectReferenceOf generateImportId [] bankTx
            match result with
            | NotDuplicate _ -> ()
            | _ -> failwith "Expected NotDuplicate"
        }
    ]

// ============================================
// Mark Duplicates Tests
// ============================================

[<Tests>]
let markDuplicatesTests =
    testList "Mark Duplicates" [
        test "markDuplicates marks all transactions correctly" {
            let today = DateTime.Today

            let bankTx1 = createBankTransaction "REF1" (Some "Payee1") "Memo1" -50m today
            let bankTx2 = createBankTransaction "REF2" (Some "Payee2") "Memo2" -100m today
            let bankTx3 = createBankTransaction "REF3" (Some "Payee3") "Memo3" -150m today

            let syncTransactions = [
                { Transaction = bankTx1
                  Status = Pending
                  CategoryId = None
                  CategoryName = None
                  MatchedRuleId = None
                  PayeeOverride = None
                  ExternalLinks = []
                  DuplicateStatus = NotDuplicate (emptyDetectionDetails "REF1")
                  Splits = None
                  SuggestedByOrderId = None
                  ReviewSteps = [] }
                { Transaction = bankTx2
                  Status = Pending
                  CategoryId = None
                  CategoryName = None
                  MatchedRuleId = None
                  PayeeOverride = None
                  ExternalLinks = []
                  DuplicateStatus = NotDuplicate (emptyDetectionDetails "REF2")
                  Splits = None
                  SuggestedByOrderId = None
                  ReviewSteps = [] }
                { Transaction = bankTx3
                  Status = Pending
                  CategoryId = None
                  CategoryName = None
                  MatchedRuleId = None
                  PayeeOverride = None
                  ExternalLinks = []
                  DuplicateStatus = NotDuplicate (emptyDetectionDetails "REF3")
                  Splits = None
                  SuggestedByOrderId = None
                  ReviewSteps = [] }
            ]

            let ynabTransactions = [
                createYnabTransaction "id1" today -50m (Some "Payee1") (Some "Desc, Ref: REF1") None  // matches bankTx1
            ]

            let result = markDuplicates comdirectReferenceOf generateImportId ynabTransactions syncTransactions

            // First transaction should be confirmed duplicate
            match result.[0].DuplicateStatus with
            | ConfirmedDuplicate (ref, _) -> Expect.equal ref "REF1" "First should be confirmed duplicate"
            | _ -> failwith "Expected ConfirmedDuplicate for first"

            // Second and third should be not duplicate
            match result.[1].DuplicateStatus with
            | NotDuplicate _ -> ()
            | _ -> failwith "Expected NotDuplicate for second"

            match result.[2].DuplicateStatus with
            | NotDuplicate _ -> ()
            | _ -> failwith "Expected NotDuplicate for third"
        }
    ]

// ============================================
// Additional Edge Case Tests
// ============================================

[<Tests>]
let additionalEdgeCaseTests =
    testList "Additional Edge Cases" [
        test "detectDuplicate prioritizes reference match over fuzzy match" {
            let today = DateTime.Today
            let bankTx = createBankTransaction "REF123" (Some "AMAZON EU") "Memo" -50m today

            // This YNAB transaction would match by both reference AND fuzzy (same date/amount/payee)
            let ynabTransactions = [
                createYnabTransaction "id1" today -50m (Some "AMAZON EU") (Some "Desc, Ref: REF123") None
            ]

            let result = detectDuplicate defaultConfig comdirectReferenceOf generateImportId ynabTransactions bankTx

            // Should be ConfirmedDuplicate (by reference), not PossibleDuplicate (by fuzzy)
            match result with
            | ConfirmedDuplicate _ -> ()
            | _ -> failwith "Expected ConfirmedDuplicate when reference matches"
        }
    ]

// ============================================
// Memo With Reference Tests (Regression tests for memo truncation bug)
// ============================================

/// YNABs Grenze für das Memo-Feld, bewusst als Literal: der Test soll rot werden, wenn die
/// Konstante im Produktionscode davon abweicht.
let private memoLimit = 300

/// Bis infrastructure-hdf7j stand hier eine Kopie der Produktionslogik, die Tests prüften also
/// die Kopie. Jetzt läuft jeder Fall gegen den echten Memo-Bau aus YnabClient.
let private buildMemoWithReference = Server.YnabClient.buildMemoWithReference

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
            // End-to-end test: verify that a transaction can be detected as duplicate
            // when the YNAB transaction has a memo built by buildMemoWithReference
            let reference = "UNIQUE_REF_123"
            let bankMemo = String.replicate 350 "m"  // Long memo that will be truncated
            let constructedMemo = buildMemoWithReference bankMemo reference

            let bankTx = createBankTransaction reference (Some "Payee") bankMemo -50m DateTime.Today
            let ynabTx = createYnabTransaction "ynab-1" DateTime.Today -50m (Some "Payee") (Some constructedMemo) None

            // The duplicate detection should find this as a confirmed duplicate
            let result = matchesByReference bankTx.Reference ynabTx
            Expect.isTrue result "Bank transaction should be detected as duplicate via reference"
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
// Übertrag in YNAB (banking-import-pknvp, ADR 0093 Nachtrag)
// ============================================

[<Tests>]
let transferMatchTests =
    // Erfundene Daten: ein Gegenkonto, ein Kontoinhaber, ein Tag.
    let otherAccount = YnabAccountId (Guid.Parse "11111111-2222-3333-4444-555555555555")
    let day = DateTime(2026, 10, 30)
    let bankTx amount date = createBankTransaction "REF-UEBERTRAG" (Some "Erika Musterfrau") "Umbuchung" amount date
    let transfer amount date =
        { createYnabTransaction "ynab-uebertrag" date amount (Some "Transfer : Tagesgeld") None None with
            TransferAccountId = Some otherAccount }
    testList "Übertrag in YNAB als unsicheres Duplikat" [
        // Bug banking-import-pknvp: YNAB hatte den Übertrag schon angelegt (Payee „Transfer : <Konto>“), die
        // Bankbuchung trug den Namen des Kontoinhabers. Die Payee-Bedingung schlug fehl, die Buchung ging nach
        // YNAB, und YNAB legte sie still mit dem Übertrag zusammen.
        test "ein Übertrag mit gleichem Betrag am Folgetag und anderem Payee ist ein unsicheres Duplikat" {
            match detectDuplicate defaultConfig comdirectReferenceOf generateImportId [ transfer 500m (day.AddDays 1.0) ] (bankTx 500m day) with
            | PossibleDuplicate details ->
                Expect.equal details.FuzzyMatchPayee (Some "Transfer : Tagesgeld") "die Details nennen den Übertrag"
            | other -> failtestf "erwartet PossibleDuplicate, war %A" other
        }

        test "ein Übertrag am Vortag ist ein unsicheres Duplikat" {
            match detectDuplicate defaultConfig comdirectReferenceOf generateImportId [ transfer 500m (day.AddDays -1.0) ] (bankTx 500m day) with
            | PossibleDuplicate _ -> ()
            | other -> failtestf "erwartet PossibleDuplicate, war %A" other
        }

        test "ein Übertrag zwei Tage später ist kein Treffer" {
            match detectDuplicate defaultConfig comdirectReferenceOf generateImportId [ transfer 500m (day.AddDays 2.0) ] (bankTx 500m day) with
            | NotDuplicate _ -> ()
            | other -> failtestf "erwartet NotDuplicate, war %A" other
        }

        test "ein Übertrag mit anderem Betrag ist kein Treffer" {
            match detectDuplicate defaultConfig comdirectReferenceOf generateImportId [ transfer 500.01m day ] (bankTx 500m day) with
            | NotDuplicate _ -> ()
            | other -> failtestf "erwartet NotDuplicate, war %A" other
        }

        // intakt: ohne transfer_account_id gilt die Payee-Bedingung weiter.
        test "eine Buchung ohne Übertrag mit anderem Payee bleibt kein Duplikat" {
            let plain = createYnabTransaction "ynab-normal" day 500m (Some "Transfer : Tagesgeld") None None
            match detectDuplicate defaultConfig comdirectReferenceOf generateImportId [ plain ] (bankTx 500m day) with
            | NotDuplicate _ -> ()
            | other -> failtestf "erwartet NotDuplicate, war %A" other
        }

        test "die Suche nach einem möglichen Treffer findet den Übertrag wie die Duplikaterkennung" {
            let found = possibleMatchOf [ transfer 500m day ] (bankTx 500m day)
            Expect.equal (found |> Option.map (fun t -> t.Id)) (Some "ynab-uebertrag") "derselbe Treffer"
        }
    ]

// ============================================
// Duplikatprüfung gegen das Kassenbuch (banking-import-sw1zc, ADR 0110)
// ============================================

/// Das Urteil als Wort, damit die erwarteten Urteile als Literale im Test stehen.
let private verdictOf (status: DuplicateStatus) =
    match status with
    | ConfirmedDuplicate _ -> "sicher"
    | PossibleDuplicate _ -> "unsicher"
    | NotDuplicate _ -> "kein"

/// Eine Buchung im Kassenbuch als Kandidat, erfundene Daten. Ohne Angabe kein Übertrag und mit YNAB verknüpft.
let private candidate (date: DateTime) (amount: decimal) (payee: string option) (memo: string option) (importIds: string list) : Ledger.Persistence.DuplicateCandidate =
    { EntryId = Ledger.Events.newEntryId ()
      Date = date
      Amount = { Amount = amount; Currency = "EUR" }
      Payee = payee
      Memo = memo
      ImportIds = importIds
      TransferAccountId = None
      TransferEntryId = None
      LinkedToYnab = true }

[<Tests>]
let ledgerDuplicateTests =
    // Dieselben Fälle wie oben gegen YNAB (`detectDuplicate`), die Urteile stehen als Literale da.
    let day = DateTime(2026, 11, 20)
    let bankTx = createBankTransaction "REF-KASSENBUCH-1" (Some "Bäckerei Beispiel") "Brötchen" -4.20m day
    let judge candidates = detectDuplicateInLedger defaultConfig comdirectReferenceOf generateImportId candidates bankTx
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

        test "ein Übertrag mit fremdem Payee, gleichem Betrag und Tag ist ein unsicheres Duplikat" {
            let transfer =
                { candidate (day.AddDays 1.0) -4.20m (Some "Transfer : Tagesgeld") None [] with
                    TransferAccountId = Some (YnabAccountId (Guid.Parse "11111111-2222-3333-4444-555555555555")) }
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
                    TransferAccountId = Some (YnabAccountId (Guid.Parse "11111111-2222-3333-4444-555555555555")) }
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
            let status, hit = detectDuplicateInLedger defaultConfig (fun _ -> None) (fun (TransactionId id) -> id) [ withRef ] ingTx
            Expect.equal (verdictOf status, hit) ("kein", None) "ING: kein Abgleich übers Memo"
        }
    ]
