module Tests.OrderIdMatcherTests

open System
open Expecto
open Shared.Domain
open Server.OrderIdMatcher

// ============================================
// Test Helpers
// ============================================

let createBankTransaction payee memo =
    {
        Id = TransactionId (Guid.NewGuid().ToString())
        BookingDate = DateTime.Today
        Amount = { Amount = -50m; Currency = "EUR" }
        Payee = payee
        Memo = memo
        Reference = "REF"
        RawData = ""
    }

let createSyncTransaction payee memo status categoryId categoryName =
    {
        Transaction = createBankTransaction payee memo
        Status = status
        CategoryId = categoryId
        CategoryName = categoryName
        MatchedRuleId = None
        PayeeOverride = None
        ExternalLinks = []
        DuplicateStatus = NotDuplicate (emptyDetectionDetails "REF")
        Splits = None
        SuggestedByOrderId = None
        ReviewSteps = []
    }

/// Eine Buchung aus dem Kassenbuch als Kandidat (banking-import-rw1j5: der Order-ID-Vorschlag liest das Kassenbuch).
let createLedgerEntry memo payee categoryId categoryName date : Ledger.Persistence.DuplicateCandidate =
    {
        EntryId = Ledger.Events.newEntryId ()
        Date = date
        Amount = { Amount = -50m; Currency = "EUR" }
        Payee = payee
        Memo = memo
        CategoryId = categoryId
        CategoryName = categoryName
        ImportIds = []
        TransferAccountId = None
        TransferEntryId = None
        YnabTransactionId = None
    }

let testCategoryId = YnabCategoryId (Guid.Parse "11111111-1111-1111-1111-111111111111")
let testCategoryIdStr = "11111111-1111-1111-1111-111111111111"

// ============================================
// buildOrderIdMap Tests
// ============================================

[<Tests>]
let buildOrderIdMapTests =
    testList "OrderIdMatcher.buildOrderIdMap" [

        testCase "empty list returns empty map" <| fun () ->
            let result = buildOrderIdMap []
            Expect.isEmpty (Map.toList result) "Map should be empty for empty input"

        testCase "transaction without Order ID is ignored" <| fun () ->
            let tx = createLedgerEntry (Some "Regular purchase") (Some "Store") (Some testCategoryIdStr) (Some "Groceries") DateTime.Today
            let result = buildOrderIdMap [ tx ]
            Expect.isEmpty (Map.toList result) "Should ignore transactions without Amazon Order ID"

        testCase "transaction without category is ignored" <| fun () ->
            let tx = createLedgerEntry (Some "Amazon ABC-1234567-1234567") (Some "AMAZON") None None DateTime.Today
            let result = buildOrderIdMap [ tx ]
            Expect.isEmpty (Map.toList result) "Should ignore transactions without category"

        testCase "transaction with Order ID and category creates entry" <| fun () ->
            let tx = createLedgerEntry (Some "Amazon ABC-1234567-1234567") (Some "AMAZON") (Some testCategoryIdStr) (Some "Electronics") DateTime.Today
            let result = buildOrderIdMap [ tx ]
            Expect.equal (Map.count result) 1 "Should have one entry"
            let suggestion = Map.find "ABC-1234567-1234567" result
            Expect.equal suggestion.CategoryId testCategoryIdStr "Category ID should match"
            Expect.equal suggestion.CategoryName "Electronics" "Category name should match"
            Expect.equal suggestion.OrderId "ABC-1234567-1234567" "Order ID should match"

        testCase "Order ID in payee is also found" <| fun () ->
            let tx = createLedgerEntry None (Some "AMAZON ABC-1234567-1234567") (Some testCategoryIdStr) (Some "Electronics") DateTime.Today
            let result = buildOrderIdMap [ tx ]
            Expect.equal (Map.count result) 1 "Should find Order ID in payee"

        testCase "newest transaction wins when same Order ID" <| fun () ->
            let older = createLedgerEntry (Some "Amazon ABC-1234567-1234567") (Some "AMAZON") (Some testCategoryIdStr) (Some "Old Category") (DateTime.Today.AddDays(-5))
            let newer = createLedgerEntry (Some "Amazon ABC-1234567-1234567") (Some "AMAZON") (Some "22222222-2222-2222-2222-222222222222") (Some "New Category") DateTime.Today
            let result = buildOrderIdMap [ older; newer ]
            Expect.equal (Map.count result) 1 "Should have one entry for same Order ID"
            let suggestion = Map.find "ABC-1234567-1234567" result
            Expect.equal suggestion.CategoryName "New Category" "Newest transaction's category should win"

        testCase "different Order IDs create separate entries" <| fun () ->
            let tx1 = createLedgerEntry (Some "Amazon ABC-1234567-1234567") (Some "AMAZON") (Some testCategoryIdStr) (Some "Electronics") DateTime.Today
            let tx2 = createLedgerEntry (Some "Amazon DEF-7654321-7654321") (Some "AMAZON") (Some "22222222-2222-2222-2222-222222222222") (Some "Books") DateTime.Today
            let result = buildOrderIdMap [ tx1; tx2 ]
            Expect.equal (Map.count result) 2 "Should have two entries for different Order IDs"

        testCase "transaction with CategoryId but no CategoryName is ignored" <| fun () ->
            let tx = createLedgerEntry (Some "Amazon ABC-1234567-1234567") (Some "AMAZON") (Some testCategoryIdStr) None DateTime.Today
            let result = buildOrderIdMap [ tx ]
            Expect.isEmpty (Map.toList result) "Should ignore transaction with CategoryId but no CategoryName"

        testCase "transaction with CategoryName but no CategoryId is ignored" <| fun () ->
            let tx = createLedgerEntry (Some "Amazon ABC-1234567-1234567") (Some "AMAZON") None (Some "Electronics") DateTime.Today
            let result = buildOrderIdMap [ tx ]
            Expect.isEmpty (Map.toList result) "Should ignore transaction with CategoryName but no CategoryId"
    ]

// ============================================
// applySuggestions Tests
// ============================================

[<Tests>]
let applySuggestionsTests =
    testList "OrderIdMatcher.applySuggestions" [

        testCase "empty map returns transactions unchanged" <| fun () ->
            let tx = createSyncTransaction (Some "AMAZON") "ABC-1234567-1234567" Pending None None
            let result = applySuggestions DateTime.UtcNow Map.empty [ tx ]
            Expect.equal result.Length 1 "Should have one transaction"
            Expect.isNone result.[0].CategoryId "Category should remain None"
            Expect.isNone result.[0].SuggestedByOrderId "SuggestedByOrderId should remain None"

        testCase "uncategorized Amazon transaction gets suggestion" <| fun () ->
            let orderIdMap = Map.ofList [
                "ABC-1234567-1234567", { OrderId = "ABC-1234567-1234567"; CategoryId = testCategoryIdStr; CategoryName = "Electronics"; SourceDate = DateTime.Today }
            ]
            let tx = createSyncTransaction (Some "AMAZON") "ABC-1234567-1234567" Pending None None
            let result = applySuggestions DateTime.UtcNow orderIdMap [ tx ]
            Expect.equal result.[0].CategoryId (Some testCategoryId) "Should have suggested category"
            Expect.equal result.[0].CategoryName (Some "Electronics") "Should have suggested category name"
            Expect.equal result.[0].SuggestedByOrderId (Some "ABC-1234567-1234567") "Should have SuggestedByOrderId"

        testCase "already categorized transaction is not changed" <| fun () ->
            let orderIdMap = Map.ofList [
                "ABC-1234567-1234567", { OrderId = "ABC-1234567-1234567"; CategoryId = testCategoryIdStr; CategoryName = "Electronics"; SourceDate = DateTime.Today }
            ]
            let existingCatId = YnabCategoryId (Guid.Parse "33333333-3333-3333-3333-333333333333")
            let tx = createSyncTransaction (Some "AMAZON") "ABC-1234567-1234567" AutoCategorized (Some existingCatId) (Some "Existing")
            let result = applySuggestions DateTime.UtcNow orderIdMap [ tx ]
            Expect.equal result.[0].CategoryId (Some existingCatId) "Should keep existing category"
            Expect.isNone result.[0].SuggestedByOrderId "SuggestedByOrderId should remain None"

        testCase "non-Amazon transaction is not changed" <| fun () ->
            let orderIdMap = Map.ofList [
                "ABC-1234567-1234567", { OrderId = "ABC-1234567-1234567"; CategoryId = testCategoryIdStr; CategoryName = "Electronics"; SourceDate = DateTime.Today }
            ]
            let tx = createSyncTransaction (Some "Regular Store") "Regular purchase" Pending None None
            let result = applySuggestions DateTime.UtcNow orderIdMap [ tx ]
            Expect.isNone result.[0].CategoryId "Non-Amazon transaction should not get suggestion"

        testCase "NeedsAttention transaction gets suggestion but keeps status" <| fun () ->
            let orderIdMap = Map.ofList [
                "ABC-1234567-1234567", { OrderId = "ABC-1234567-1234567"; CategoryId = testCategoryIdStr; CategoryName = "Electronics"; SourceDate = DateTime.Today }
            ]
            let tx = createSyncTransaction (Some "AMAZON") "ABC-1234567-1234567" NeedsAttention None None
            let result = applySuggestions DateTime.UtcNow orderIdMap [ tx ]
            Expect.equal result.[0].CategoryId (Some testCategoryId) "Should have suggested category"
            Expect.equal result.[0].Status NeedsAttention "Status should remain NeedsAttention"

        testCase "no matching Order ID leaves transaction unchanged" <| fun () ->
            let orderIdMap = Map.ofList [
                "XYZ-9999999-9999999", { OrderId = "XYZ-9999999-9999999"; CategoryId = testCategoryIdStr; CategoryName = "Electronics"; SourceDate = DateTime.Today }
            ]
            let tx = createSyncTransaction (Some "AMAZON") "ABC-1234567-1234567" Pending None None
            let result = applySuggestions DateTime.UtcNow orderIdMap [ tx ]
            Expect.isNone result.[0].CategoryId "Non-matching Order ID should not get suggestion"

        testCase "Imported status transaction is not given a suggestion" <| fun () ->
            let orderIdMap = Map.ofList [
                "ABC-1234567-1234567", { OrderId = "ABC-1234567-1234567"; CategoryId = testCategoryIdStr; CategoryName = "Electronics"; SourceDate = DateTime.Today }
            ]
            let tx = createSyncTransaction (Some "AMAZON") "ABC-1234567-1234567" Imported None None
            let result = applySuggestions DateTime.UtcNow orderIdMap [ tx ]
            Expect.isNone result.[0].CategoryId "Imported transaction should not get suggestion"
            Expect.isNone result.[0].SuggestedByOrderId "SuggestedByOrderId should remain None"

        testCase "Skipped status transaction is not given a suggestion" <| fun () ->
            let orderIdMap = Map.ofList [
                "ABC-1234567-1234567", { OrderId = "ABC-1234567-1234567"; CategoryId = testCategoryIdStr; CategoryName = "Electronics"; SourceDate = DateTime.Today }
            ]
            let tx = createSyncTransaction (Some "AMAZON") "ABC-1234567-1234567" Skipped None None
            let result = applySuggestions DateTime.UtcNow orderIdMap [ tx ]
            Expect.isNone result.[0].CategoryId "Skipped transaction should not get suggestion"
            Expect.isNone result.[0].SuggestedByOrderId "SuggestedByOrderId should remain None"

        testCase "ManualCategorized status transaction is not given a suggestion" <| fun () ->
            let orderIdMap = Map.ofList [
                "ABC-1234567-1234567", { OrderId = "ABC-1234567-1234567"; CategoryId = testCategoryIdStr; CategoryName = "Electronics"; SourceDate = DateTime.Today }
            ]
            let tx = createSyncTransaction (Some "AMAZON") "ABC-1234567-1234567" ManualCategorized None None
            let result = applySuggestions DateTime.UtcNow orderIdMap [ tx ]
            Expect.isNone result.[0].CategoryId "ManualCategorized transaction should not get suggestion"
            Expect.isNone result.[0].SuggestedByOrderId "SuggestedByOrderId should remain None"

        testCase "mixed list: only eligible transactions get suggestions" <| fun () ->
            let orderIdMap = Map.ofList [
                "ABC-1234567-1234567", { OrderId = "ABC-1234567-1234567"; CategoryId = testCategoryIdStr; CategoryName = "Electronics"; SourceDate = DateTime.Today }
            ]
            // 1. Pending Amazon with matching Order ID -> should get suggestion
            let tx1 = createSyncTransaction (Some "AMAZON") "ABC-1234567-1234567" Pending None None
            // 2. AutoCategorized Amazon with matching Order ID but existing category -> should NOT change
            let existingCatId = YnabCategoryId (Guid.Parse "33333333-3333-3333-3333-333333333333")
            let tx2 = createSyncTransaction (Some "AMAZON") "ABC-1234567-1234567" AutoCategorized (Some existingCatId) (Some "Existing")
            // 3. Pending non-Amazon -> should NOT get suggestion
            let tx3 = createSyncTransaction (Some "Regular Store") "Regular purchase" Pending None None
            // 4. Pending Amazon with different Order ID -> should NOT get suggestion
            let tx4 = createSyncTransaction (Some "AMAZON") "DEF-7654321-7654321" Pending None None
            let result = applySuggestions DateTime.UtcNow orderIdMap [ tx1; tx2; tx3; tx4 ]
            Expect.equal result.Length 4 "Should have all four transactions"
            // tx1: should get suggestion
            Expect.equal result.[0].CategoryId (Some testCategoryId) "First transaction should get suggested category"
            Expect.equal result.[0].SuggestedByOrderId (Some "ABC-1234567-1234567") "First transaction should have SuggestedByOrderId"
            // tx2: should keep existing category
            Expect.equal result.[1].CategoryId (Some existingCatId) "Second transaction should keep existing category"
            Expect.isNone result.[1].SuggestedByOrderId "Second transaction should not have SuggestedByOrderId"
            // tx3: should remain unchanged
            Expect.isNone result.[2].CategoryId "Third transaction should remain uncategorized"
            Expect.isNone result.[2].SuggestedByOrderId "Third transaction should not have SuggestedByOrderId"
            // tx4: should remain unchanged (different Order ID)
            Expect.isNone result.[3].CategoryId "Fourth transaction should remain uncategorized"
            Expect.isNone result.[3].SuggestedByOrderId "Fourth transaction should not have SuggestedByOrderId"

        // categorization-gdrx8 (Entscheidung Roman, 2026-09-11): eine Kategorie aus
        // der YNAB-Historie derselben Bestellung ist weder Regel noch Romans
        // Entscheidung auf DIESER Buchung, deshalb ein eigener ReviewActor.
        testCase "applied suggestion records a ByOrderIdMatch review step" <| fun () ->
            let orderIdMap = Map.ofList [
                "ABC-1234567-1234567", { OrderId = "ABC-1234567-1234567"; CategoryId = testCategoryIdStr; CategoryName = "Electronics"; SourceDate = DateTime.Today }
            ]
            let tx = createSyncTransaction (Some "AMAZON") "ABC-1234567-1234567" Pending None None
            let now = DateTime(2026, 9, 11, 9, 0, 0, DateTimeKind.Utc)
            let result = applySuggestions now orderIdMap [ tx ]
            Expect.equal result.[0].ReviewSteps.Length 1 "Should record exactly one review step"
            let step = result.[0].ReviewSteps.[0]
            Expect.equal step.At now "Step timestamp should be the passed-in `now`"
            Expect.equal step.By (ByOrderIdMatch "ABC-1234567-1234567") "Step actor should name the order-id match"
            Expect.equal step.Category (Some testCategoryId) "Step should carry the suggested category"

        testCase "no suggestion applied records no review step" <| fun () ->
            let tx = createSyncTransaction (Some "Regular Store") "Regular purchase" Pending None None
            let result = applySuggestions DateTime.UtcNow Map.empty [ tx ]
            Expect.isEmpty result.[0].ReviewSteps "Nothing was suggested: nothing to record"

        // Regressionstest (categorization-hz6vj, aufgenommen in banking-import-d0fey): eine nicht
        // lesbare Kategorie-Id aus der YNAB-Historie ließ `Guid.Parse` in `applySuggestions` werfen.
        // Das brach den Order-ID-Abgleich und damit den ganzen Abruf ab. Jetzt überspringt der
        // Abgleich diesen Eintrag.
        testCase "kaputt: eine Kategorie-Id ohne Guid in der Historie bricht den Abgleich nicht ab, die Buchung bekommt keinen Vorschlag" <| fun () ->
            let history = [
                createLedgerEntry (Some "ABC-1234567-1234567") (Some "AMAZON") (Some "keine-guid") (Some "Elektronik") DateTime.Today
            ]
            let tx = createSyncTransaction (Some "AMAZON") "ABC-1234567-1234567" Pending None None
            let result = applySuggestions DateTime.UtcNow (buildOrderIdMap history) [ tx ]
            Expect.isNone result.[0].CategoryId "ohne lesbare Kategorie kein Vorschlag"
            Expect.isNone result.[0].SuggestedByOrderId "ohne lesbare Kategorie kein Vorschlag"
            Expect.isEmpty result.[0].ReviewSteps "kein Vorschlag, kein Schritt"

        testCase "intakt: eine gültige Kategorie-Id in der Historie setzt den Vorschlag wie bisher" <| fun () ->
            let history = [
                createLedgerEntry (Some "ABC-1234567-1234567") (Some "AMAZON") (Some testCategoryIdStr) (Some "Elektronik") DateTime.Today
            ]
            let tx = createSyncTransaction (Some "AMAZON") "ABC-1234567-1234567" Pending None None
            let result = applySuggestions DateTime.UtcNow (buildOrderIdMap history) [ tx ]
            Expect.equal result.[0].CategoryId (Some testCategoryId) "der Vorschlag kommt aus der Historie"
            Expect.equal result.[0].SuggestedByOrderId (Some "ABC-1234567-1234567") "mit Bestellnummer"
    ]
