module YnabIntegrationTests

open System
open System.IO
open Expecto
open Shared.Domain
open Server.YnabClient

// ============================================
// .env File Loader
// ============================================

let private loadEnv () =
    let projectRoot =
        let testDir = __SOURCE_DIRECTORY__
        Directory.GetParent(Directory.GetParent(testDir).FullName).FullName

    let envPath = Path.Combine(projectRoot, ".env")

    if not (File.Exists envPath) then
        Map.empty
    else
        File.ReadAllLines(envPath)
        |> Array.filter (fun line ->
            not (String.IsNullOrWhiteSpace(line)) &&
            not (line.TrimStart().StartsWith("#"))
        )
        |> Array.choose (fun line ->
            match line.Split('=', 2) with
            | [| key; value |] -> Some (key.Trim(), value.Trim())
            | _ -> None
        )
        |> Map.ofArray

let private getEnvVar key =
    let env = loadEnv()
    env.TryFind key

let private shouldRunIntegrationTests () =
    match getEnvVar "RUN_INTEGRATION_TESTS" with
    | Some value when value.ToLower() = "true" -> true
    | _ -> false

/// Eine Buchung, wie der Probelauf ledger-q5p0v sie aus YNABs Antwort liest (roh, alle Felder, die das Modell
/// der Gegenbuchung braucht).
type private ProbeTransaction = {
    Id: string
    Account: string
    Date: string
    Amount: int64
    Payee: string option
    Memo: string option
    Cleared: string
    Approved: bool
    Flag: string option
    ImportId: string option
    CategoryId: string option
    Transfer: string option
    Deleted: bool
}

// ============================================
// Integration Tests (require YNAB_TOKEN in .env)
// ============================================

[<Tests>]
let integrationTests =
    testList "YNAB Integration Tests (requires .env)" [
        // budgeting-g8s3w, Doktrin Punkt 3: Beleg für `liveFramePort`. Rein lesend.
        testCase "Der echte Rahmen liefert das Fenster aufsteigend und die Reihenfolge" <| fun () ->
            if not (shouldRunIntegrationTests()) then
                Tests.skiptest "RUN_INTEGRATION_TESTS not set to 'true' - skipping integration test (set RUN_INTEGRATION_TESTS=true in .env to enable)"

            match getEnvVar "YNAB_TOKEN" with
            | None -> Tests.skiptest "YNAB_TOKEN not set in .env - skipping integration test"
            | Some token ->
                let (YnabBudgetId budgetId) =
                    match getBudgets token |> Async.RunSynchronously with
                    | Ok budgets ->
                        match budgets |> List.tryFind (fun b -> b.Name = "Test") with
                        | Some b -> b.Id
                        | None -> Tests.skiptest "Budget 'Test' nicht vorhanden - skipping integration test"
                    | Error e -> failtest $"Budgets nicht lesbar: {e}"
                let setting key =
                    async {
                        return
                            match key with
                            | "ynab_token" -> Some token
                            | "ynab_default_budget_id" -> Some budgetId
                            | _ -> None
                    }
                let berlin = TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin"
                match (Server.Api.liveBudgetApi setting berlin).getBudgetFrame () |> Async.RunSynchronously with
                | Ok frame ->
                    Expect.equal frame.Months (List.sort frame.Months) "aufsteigend"
                    Expect.isNonEmpty frame.Months "Fenster"
                    Expect.isNonEmpty frame.CategoryOrder "Reihenfolge"
                | Error message -> failtest message

        // budgeting-afd8h, ADR 0069: nimmt YNAB ein negatives Zugewiesen an? Ohne das liefe eine
        // Kategorie, die vom Vortrag lebt, beim Verschieben auf einen Fehler. Schreibt nur in das
        // Budget "Test" und stellt den alten Wert wieder her.
        testCase "YNAB nimmt ein negatives Zugewiesen an (Budget Test)" <| fun () ->
            if not (shouldRunIntegrationTests()) then
                Tests.skiptest "RUN_INTEGRATION_TESTS not set to 'true' - skipping integration test (set RUN_INTEGRATION_TESTS=true in .env to enable)"

            match getEnvVar "YNAB_TOKEN" with
            | None -> Tests.skiptest "YNAB_TOKEN not set in .env - skipping integration test"
            | Some token ->
                let budget =
                    match getBudgets token |> Async.RunSynchronously with
                    | Ok budgets ->
                        match budgets |> List.tryFind (fun b -> b.Name = "Test") with
                        | Some b -> b.Id
                        | None -> Tests.skiptest "Budget 'Test' nicht vorhanden - skipping integration test"
                    | Error e -> failtest $"Budgets nicht lesbar: {e}"

                let month = DateTime.Today.ToString("yyyy-MM-01", Globalization.CultureInfo.InvariantCulture)
                let read () =
                    match getMonth token budget month |> Async.RunSynchronously with
                    | Ok m -> m
                    | Error e -> failtest $"Monat nicht lesbar: {e}"

                let category =
                    read().Categories
                    |> List.tryFind (fun c -> not c.Hidden && not c.Deleted && not c.Internal)
                    |> Option.defaultWith (fun () -> failtest "Keine Kategorie im Budget Test")
                let original = Shared.Budgeting.toMilliunits category.Assigned

                try
                    let result = setAssigned token budget month category.Id -50000L |> Async.RunSynchronously
                    Expect.isOk result "YNAB muss ein negatives Zugewiesen annehmen"
                    let after = read().Categories |> List.find (fun c -> c.Id = category.Id)
                    Expect.equal (Shared.Budgeting.toMilliunits after.Assigned) -50000L "YNAB führt den negativen Wert"
                finally
                    setAssigned token budget month category.Id original
                    |> Async.RunSynchronously
                    |> ignore

        // budgeting-eh8xe, ADR 0084 Punkt 5: die Quelle der Target-Übernahme. Die Goals aus /categories gleichen den
        // goal_*-Feldern des laufenden Monats (Art, Betrag, Rhythmus, Datum, Tag). Liest nur das Budget "Test".
        testCase "Die Goals aus /categories gleichen den Targets des laufenden Monats (Budget Test)" <| fun () ->
            if not (shouldRunIntegrationTests()) then
                Tests.skiptest "RUN_INTEGRATION_TESTS not set to 'true' - skipping integration test (set RUN_INTEGRATION_TESTS=true in .env to enable)"

            match getEnvVar "YNAB_TOKEN" with
            | None -> Tests.skiptest "YNAB_TOKEN not set in .env - skipping integration test"
            | Some token ->
                let budget =
                    match getBudgets token |> Async.RunSynchronously with
                    | Ok budgets ->
                        match budgets |> List.tryFind (fun b -> b.Name = "Test") with
                        | Some b -> b.Id
                        | None -> Tests.skiptest "Budget 'Test' nicht vorhanden - skipping integration test"
                    | Error e -> failtest $"Budgets nicht lesbar: {e}"
                let berlin = TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin"
                let month = Server.Budgeting.Domain.currentMonthKey (Server.Budgeting.Domain.berlinToday berlin DateTime.UtcNow)
                let monthTargets =
                    match getMonth token budget month |> Async.RunSynchronously with
                    | Ok m -> m.Categories |> List.map (fun c -> c.Id, c.Target) |> Map.ofList
                    | Error e -> failtest $"Monat nicht lesbar: {ynabErrorText e}"
                match getCategoryGoals token budget |> Async.RunSynchronously with
                | Error e -> failtest $"Goals nicht lesbar: {ynabErrorText e}"
                | Ok goals ->
                    let mutable compared = 0
                    for goal in goals |> List.filter (fun g -> g.Target.IsSome) do
                        match monthTargets |> Map.tryFind goal.Id with
                        | Some target ->
                            compared <- compared + 1
                            Expect.equal goal.Target target $"Goal von {goal.Name}"
                        | None -> ()
                    // Review-Fund eh8xe (QA D11): ohne einen Vergleich bewiese der Test nichts.
                    Expect.isGreaterThan compared 0 "mindestens ein Goal verglichen"

        testCase "can fetch budgets with real token" <| fun () ->
            if not (shouldRunIntegrationTests()) then
                Tests.skiptest "RUN_INTEGRATION_TESTS not set to 'true' - skipping integration test (set RUN_INTEGRATION_TESTS=true in .env to enable)"

            match getEnvVar "YNAB_TOKEN" with
            | None ->
                Tests.skiptest "YNAB_TOKEN not set in .env - skipping integration test"
            | Some token ->
                async {
                    let! result = getBudgets token

                    match result with
                    | Ok budgets ->
                        Expect.isGreaterThan budgets.Length 0 "Should have at least one budget"

                        // Verify budget structure
                        let firstBudget = budgets.[0]
                        let (YnabBudgetId id) = firstBudget.Id
                        Expect.isNotNull id "Budget ID should not be null"
                        Expect.isNotEmpty firstBudget.Name "Budget name should not be empty"

                    | Error err ->
                        failtestf "Failed to fetch budgets: %A" err
                } |> Async.RunSynchronously

        testCase "can fetch budget details with real token" <| fun () ->
            if not (shouldRunIntegrationTests()) then
                Tests.skiptest "RUN_INTEGRATION_TESTS not set to 'true' - skipping integration test (set RUN_INTEGRATION_TESTS=true in .env to enable)"

            match getEnvVar "YNAB_TOKEN" with
            | None ->
                Tests.skiptest "YNAB_TOKEN not set in .env - skipping integration test"
            | Some token ->
                async {
                    // First get budgets to find a valid budget ID
                    let! budgetsResult = getBudgets token

                    match budgetsResult with
                    | Error err ->
                        failtestf "Failed to fetch budgets: %A" err
                    | Ok budgets when budgets.IsEmpty ->
                        Tests.skiptest "No budgets available for testing"
                    | Ok budgets ->
                        let firstBudget = budgets.[0]

                        // Now fetch budget details
                        let! detailsResult = getBudgetWithAccounts token firstBudget.Id

                        match detailsResult with
                        | Ok details ->
                            Expect.equal details.Budget.Id firstBudget.Id "Budget IDs should match"
                            Expect.isGreaterThanOrEqual details.Accounts.Length 0 "Should have 0 or more accounts"
                            Expect.isGreaterThanOrEqual details.Categories.Length 0 "Should have 0 or more categories"

                            // Verify account structure if any accounts exist
                            if not details.Accounts.IsEmpty then
                                let firstAccount = details.Accounts.[0]
                                let (YnabAccountId accountId) = firstAccount.Id
                                Expect.isNotEmpty (accountId.ToString()) "Account ID should not be empty"
                                Expect.isNotEmpty firstAccount.Name "Account name should not be empty"

                            // Verify category structure if any categories exist
                            if not details.Categories.IsEmpty then
                                let firstCategory = details.Categories.[0]
                                let (YnabCategoryId categoryId) = firstCategory.Id
                                Expect.isNotEmpty (categoryId.ToString()) "Category ID should not be empty"
                                Expect.isNotEmpty firstCategory.Name "Category name should not be empty"
                                Expect.isNotEmpty firstCategory.GroupName "Category group name should not be empty"

                        | Error err ->
                            failtestf "Failed to fetch budget details: %A" err
                } |> Async.RunSynchronously

        testCase "can fetch categories with real token" <| fun () ->
            if not (shouldRunIntegrationTests()) then
                Tests.skiptest "RUN_INTEGRATION_TESTS not set to 'true' - skipping integration test (set RUN_INTEGRATION_TESTS=true in .env to enable)"

            match getEnvVar "YNAB_TOKEN" with
            | None ->
                Tests.skiptest "YNAB_TOKEN not set in .env - skipping integration test"
            | Some token ->
                async {
                    // First get budgets
                    let! budgetsResult = getBudgets token

                    match budgetsResult with
                    | Error err ->
                        failtestf "Failed to fetch budgets: %A" err
                    | Ok budgets when budgets.IsEmpty ->
                        Tests.skiptest "No budgets available for testing"
                    | Ok budgets ->
                        let firstBudget = budgets.[0]

                        // Now fetch categories
                        let! categoriesResult = getCategories token firstBudget.Id

                        match categoriesResult with
                        | Ok categories ->
                            Expect.isGreaterThanOrEqual categories.Length 0 "Should have 0 or more categories"

                            // Verify all categories have group names (from flattening)
                            for category in categories do
                                Expect.isNotEmpty category.GroupName "All categories should have group names after flattening"

                        | Error err ->
                            failtestf "Failed to fetch categories: %A" err
                } |> Async.RunSynchronously

        testCase "validates token correctly" <| fun () ->
            if not (shouldRunIntegrationTests()) then
                Tests.skiptest "RUN_INTEGRATION_TESTS not set to 'true' - skipping integration test (set RUN_INTEGRATION_TESTS=true in .env to enable)"

            match getEnvVar "YNAB_TOKEN" with
            | None ->
                Tests.skiptest "YNAB_TOKEN not set in .env - skipping integration test"
            | Some token ->
                async {
                    let! result = validateToken token

                    match result with
                    | Ok () ->
                        () // Success
                    | Error err ->
                        failtestf "Token validation failed: %A" err
                } |> Async.RunSynchronously

        testCase "handles invalid token gracefully" <| fun () ->
            // Ruft die echte YNAB-API auf, lief bis infrastructure-am805 ohne Schalter bei
            // jedem Testlauf (Fund des Netz-Wächters, NetworkCallGuardTests.fs).
            if not (shouldRunIntegrationTests()) then
                Tests.skiptest "RUN_INTEGRATION_TESTS not set to 'true' - skipping integration test (set RUN_INTEGRATION_TESTS=true in .env to enable)"

            let invalidToken = "invalid-token-12345"

            async {
                let! result = getBudgets invalidToken

                match result with
                | Ok _ ->
                    failtest "Should have failed with invalid token"
                | Error (YnabError.Unauthorized _) ->
                    () // Expected error
                | Error err ->
                    failtestf "Unexpected error type: %A" err
            } |> Async.RunSynchronously

        testCase "handles non-existent budget gracefully" <| fun () ->
            if not (shouldRunIntegrationTests()) then
                Tests.skiptest "RUN_INTEGRATION_TESTS not set to 'true' - skipping integration test (set RUN_INTEGRATION_TESTS=true in .env to enable)"

            match getEnvVar "YNAB_TOKEN" with
            | None ->
                Tests.skiptest "YNAB_TOKEN not set in .env - skipping integration test"
            | Some token ->
                async {
                    let fakeBudgetId = YnabBudgetId "non-existent-budget-id"
                    let! result = getBudgetWithAccounts token fakeBudgetId

                    match result with
                    | Ok _ ->
                        failtest "Should have failed with non-existent budget"
                    | Error (YnabError.BudgetNotFound _) ->
                        () // Expected error
                    | Error (YnabError.InvalidResponse _) ->
                        () // Also acceptable (depending on YNAB API response)
                    | Error err ->
                        failtestf "Unexpected error type: %A" err
                } |> Async.RunSynchronously

        // ledger-m7a9q, ADR 0092 Punkt 4: zieht YNAB die Gegenbuchung mit, wenn BB den Betrag eines
        // Übertrags ändert? Teil 1: PUT `amount` (der Schreibweg `updateAmount`) auf einen Übertrag
        // zwischen zwei Budget-Konten, von beiden Seiten. Teil 2: der Ersatz (DELETE und POST,
        // ADR 0058) einer Split-Buchung mit Übertrags-Zeile und neuem Betrag, dazu ein PUT `amount`
        // auf die Gegenbuchung einer Übertrags-Zeile. Schreibt nur in das Budget "Test" und löscht
        // alles, was es anlegt.
        testCase "Probelauf: YNAB zieht die Gegenbuchung beim Betrag eines Übertrags mit (Budget Test)" <| fun () ->
            if not (shouldRunIntegrationTests()) then
                Tests.skiptest "RUN_INTEGRATION_TESTS not set to 'true' - skipping integration test (set RUN_INTEGRATION_TESTS=true in .env to enable)"

            match getEnvVar "YNAB_TOKEN" with
            | None -> Tests.skiptest "YNAB_TOKEN not set in .env - skipping integration test"
            | Some token ->
                let budget =
                    match getBudgets token |> Async.RunSynchronously with
                    | Ok budgets ->
                        match budgets |> List.tryFind (fun b -> b.Name = "Test") with
                        | Some b -> b.Id
                        | None -> Tests.skiptest "Budget 'Test' nicht vorhanden - skipping integration test"
                    | Error e -> failtest $"Budgets nicht lesbar: {e}"
                let (YnabBudgetId budgetIdText) = budget

                let accounts =
                    match fetchBudgetAccounts token budget |> Async.RunSynchronously with
                    | Ok accounts -> accounts |> List.filter (fun a -> a.OnBudget && not a.Closed)
                    | Error e -> failtest $"Konten nicht lesbar: {e}"
                let accountA, accountB =
                    match accounts with
                    | a :: b :: _ -> a, b
                    | _ -> failtest "Das Budget Test braucht zwei offene Budget-Konten"
                let category =
                    match getCategories token budget |> Async.RunSynchronously with
                    | Ok categories ->
                        categories
                        |> List.tryFind (fun c -> not c.Hidden && not (c.Name.StartsWith "Inflow") && c.GroupName <> "Credit Card Payments" && c.GroupName <> "Internal Master Category")
                        |> Option.defaultWith (fun () -> failtest "Keine Kategorie im Budget Test")
                    | Error e -> failtest $"Kategorien nicht lesbar: {e}"

                let eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

                // Liest eine Buchung roh (GET .../transactions/{id}): Betrag, Gegenbuchung, gelöscht,
                // Split-Zeilen (Betrag, Gegenbuchung).
                let readTransaction (id: string) =
                    use client = new System.Net.Http.HttpClient()
                    client.DefaultRequestHeaders.Add("Authorization", $"Bearer {token}")
                    let response =
                        client.GetAsync($"https://api.youneedabudget.com/v1/budgets/{budgetIdText}/transactions/{id}")
                        |> Async.AwaitTask |> Async.RunSynchronously
                    let body = response.Content.ReadAsStringAsync() |> Async.AwaitTask |> Async.RunSynchronously
                    if int response.StatusCode = 404 then None
                    else
                        if int response.StatusCode <> 200 then failtest $"GET {id}: HTTP {int response.StatusCode}"
                        use doc = System.Text.Json.JsonDocument.Parse body
                        let tx = doc.RootElement.GetProperty("data").GetProperty("transaction")
                        let text (e: System.Text.Json.JsonElement) (name: string) =
                            match e.TryGetProperty name with
                            | true, v when v.ValueKind = System.Text.Json.JsonValueKind.String -> Some (v.GetString())
                            | _ -> None
                        let subs =
                            [ for s in tx.GetProperty("subtransactions").EnumerateArray() do
                                if not (s.GetProperty("deleted").GetBoolean()) then
                                    yield s.GetProperty("amount").GetInt64(), text s "transfer_transaction_id" ]
                        Some {| Amount = tx.GetProperty("amount").GetInt64()
                                Transfer = text tx "transfer_transaction_id"
                                Deleted = tx.GetProperty("deleted").GetBoolean()
                                Subs = subs |}
                let readLive id =
                    readTransaction id |> Option.filter (fun t -> not t.Deleted)

                let replacement amount transferTo splits : SplitReplacement =
                    { AccountId = accountA.Id
                      Date = DateTime.Today
                      Amount = eur amount
                      Payee = (if Option.isNone transferTo then Some "Probelauf ledger-m7a9q" else None)
                      Memo = Some "Probelauf ledger-m7a9q, wird gelöscht"
                      FlagColor = None
                      Cleared = "uncleared"
                      Approved = true
                      ImportId = None
                      CategoryId = None
                      Splits = splits
                      TransferAccountId = transferTo }

                let created = Collections.Generic.List<string>()
                try
                    // Teil 1: ein Übertrag A -> B über -12,34 €.
                    let transferId =
                        match createReplacement Map.empty token budget (replacement -12.34m (Some accountB.Id) []) |> Async.RunSynchronously with
                        | Ok id -> id
                        | Error e -> failtest $"Übertrag nicht angelegt: {e}"
                    created.Add transferId
                    let before = readLive transferId |> Option.get
                    let counterpartId = before.Transfer |> Option.defaultWith (fun () -> failtest "Übertrag ohne Gegenbuchung")
                    printfn "[Probelauf] Übertrag %s: %d, Gegenbuchung %s: %d" transferId before.Amount counterpartId (readLive counterpartId |> Option.get).Amount

                    let putA = updateAmount token budget transferId (eur -20m) |> Async.RunSynchronously
                    printfn "[Probelauf] PUT amount -20000 auf %s: %A" transferId putA
                    Expect.isOk putA "YNAB nimmt den Betrag eines Übertrags an"
                    let afterA = readLive transferId |> Option.get
                    let counterpartAfterA = readLive counterpartId
                    printfn "[Probelauf] danach Übertrag %d, Gegenbuchung %A" afterA.Amount counterpartAfterA
                    Expect.equal afterA.Amount -20000L "der Übertrag trägt den neuen Betrag"
                    Expect.equal afterA.Transfer (Some counterpartId) "die Gegenbuchung behält ihre Id"
                    Expect.equal (counterpartAfterA |> Option.map (fun c -> c.Amount)) (Some 20000L) "YNAB zieht die Gegenbuchung mit"

                    let putB = updateAmount token budget counterpartId (eur 7.5m) |> Async.RunSynchronously
                    printfn "[Probelauf] PUT amount 7500 auf die Gegenbuchung %s: %A" counterpartId putB
                    Expect.isOk putB "YNAB nimmt den Betrag der Gegenbuchung an"
                    let afterB = readLive transferId
                    printfn "[Probelauf] danach Übertrag %A, Gegenbuchung %A" afterB (readLive counterpartId)
                    Expect.equal (afterB |> Option.map (fun t -> t.Amount)) (Some -7500L) "YNAB zieht auch von der Gegenseite mit"

                    // Teil 2: Split auf A über -15 €: -10 € Kategorie, -5 € Übertrag nach B.
                    let splitLines (categoryPart: decimal) (transferPart: decimal) : TransactionSplit list =
                        [ { Target = ToCategory (category.Id, category.Name); Amount = eur categoryPart; Memo = None }
                          { Target = ToTransfer (accountB.Id, accountB.Name); Amount = eur transferPart; Memo = None } ]
                    let splitId =
                        match createReplacement Map.empty token budget (replacement -15m None (splitLines -10m -5m)) |> Async.RunSynchronously with
                        | Ok id -> id
                        | Error e -> failtest $"Split nicht angelegt: {e}"
                    created.Add splitId
                    let split = readLive splitId |> Option.get
                    let oldLineCounterpart =
                        split.Subs |> List.choose snd |> List.tryHead
                        |> Option.defaultWith (fun () -> failtest "Übertrags-Zeile ohne Gegenbuchung")
                    printfn "[Probelauf] Split %s: %A, Gegenbuchung der Zeile %A" splitId split (readLive oldLineCounterpart)

                    let newSplitId =
                        match replaceSplitTransaction Map.empty token budget splitId (replacement -25m None (splitLines -10m -15m)) |> Async.RunSynchronously with
                        | Ok id -> id
                        | Error e -> failtest $"Ersatz gescheitert: {e}"
                    created.Remove splitId |> ignore
                    created.Add newSplitId
                    let newSplit = readLive newSplitId |> Option.get
                    let newLineCounterpart =
                        newSplit.Subs |> List.choose snd |> List.tryHead
                        |> Option.defaultWith (fun () -> failtest "Ersatz: Übertrags-Zeile ohne Gegenbuchung")
                    let newCounterpart = readLive newLineCounterpart
                    printfn "[Probelauf] Ersatz %s: %A, alte Gegenbuchung %A, neue Gegenbuchung %s: %A"
                        newSplitId newSplit (readTransaction oldLineCounterpart) newLineCounterpart newCounterpart
                    Expect.isNone (readLive oldLineCounterpart) "die alte Gegenbuchung ist gelöscht"
                    Expect.equal (newCounterpart |> Option.map (fun c -> c.Amount)) (Some 15000L) "die neue Gegenbuchung trägt den neuen Zeilenbetrag"

                    // Die Gegenbuchung einer Übertrags-Zeile selbst per PUT ändern: was macht YNAB mit der Zeile?
                    let putLine = updateAmount token budget newLineCounterpart (eur 3m) |> Async.RunSynchronously
                    printfn "[Probelauf] PUT amount 3000 auf die Gegenbuchung %s der Zeile: %A, danach Split %A, Gegenbuchung %A"
                        newLineCounterpart putLine (readTransaction newSplitId) (readTransaction newLineCounterpart)
                    Expect.isError putLine "YNAB lehnt den Betrag der Gegenbuchung einer Übertrags-Zeile ab (400)"
                    Expect.equal (readLive newSplitId |> Option.map (fun t -> t.Subs)) (Some newSplit.Subs) "die Split-Zeilen bleiben"
                    Expect.equal (readLive newLineCounterpart |> Option.map (fun c -> c.Amount)) (Some 15000L) "die Gegenbuchung bleibt"
                finally
                    for id in created do
                        let result = deleteTransaction token budget id |> Async.RunSynchronously
                        printfn "[Probelauf] Aufräumen DELETE %s: %A" id result
        // ledger-fxt09: der PUT des Payees (`updatePayee`, `payee_id` null und `payee_name`) ändert den
        // Payee und lässt Kategorie, Betrag, `import_id` und Prüfvermerk stehen. Dazu: gleicht YNAB
        // Schreibweise oder Leerzeichen an einen vorhandenen Payee an? Schreibt nur in das Budget
        // "Test" und löscht, was es anlegt.
        testCase "Probelauf: der PUT des Payees ändert nur den Payee (Budget Test)" <| fun () ->
            if not (shouldRunIntegrationTests()) then
                Tests.skiptest "RUN_INTEGRATION_TESTS not set to 'true' - skipping integration test (set RUN_INTEGRATION_TESTS=true in .env to enable)"

            match getEnvVar "YNAB_TOKEN" with
            | None -> Tests.skiptest "YNAB_TOKEN not set in .env - skipping integration test"
            | Some token ->
                let budget =
                    match getBudgets token |> Async.RunSynchronously with
                    | Ok budgets ->
                        match budgets |> List.tryFind (fun b -> b.Name = "Test") with
                        | Some b -> b.Id
                        | None -> Tests.skiptest "Budget 'Test' nicht vorhanden - skipping integration test"
                    | Error e -> failtest $"Budgets nicht lesbar: {e}"
                let (YnabBudgetId budgetIdText) = budget
                let account =
                    match fetchBudgetAccounts token budget |> Async.RunSynchronously with
                    | Ok accounts ->
                        accounts
                        |> List.tryFind (fun a -> a.OnBudget && not a.Closed)
                        |> Option.defaultWith (fun () -> failtest "Das Budget Test braucht ein offenes Budget-Konto")
                    | Error e -> failtest $"Konten nicht lesbar: {e}"
                let category =
                    match getCategories token budget |> Async.RunSynchronously with
                    | Ok categories ->
                        categories
                        |> List.tryFind (fun c -> not c.Hidden && not (c.Name.StartsWith "Inflow") && c.GroupName <> "Credit Card Payments" && c.GroupName <> "Internal Master Category")
                        |> Option.defaultWith (fun () -> failtest "Keine Kategorie im Budget Test")
                    | Error e -> failtest $"Kategorien nicht lesbar: {e}"

                // Liest die Felder, die der PUT nicht ändern darf, und den Payee.
                let read (id: string) =
                    use client = new System.Net.Http.HttpClient()
                    client.DefaultRequestHeaders.Add("Authorization", $"Bearer {token}")
                    let response =
                        client.GetAsync($"https://api.youneedabudget.com/v1/budgets/{budgetIdText}/transactions/{id}")
                        |> Async.AwaitTask |> Async.RunSynchronously
                    let body = response.Content.ReadAsStringAsync() |> Async.AwaitTask |> Async.RunSynchronously
                    if int response.StatusCode <> 200 then failtest $"GET {id}: HTTP {int response.StatusCode}"
                    use doc = System.Text.Json.JsonDocument.Parse body
                    let tx = doc.RootElement.GetProperty("data").GetProperty("transaction")
                    let text (name: string) =
                        match tx.TryGetProperty name with
                        | true, v when v.ValueKind = System.Text.Json.JsonValueKind.String -> Some (v.GetString())
                        | _ -> None
                    {| PayeeName = text "payee_name"
                       PayeeId = text "payee_id"
                       CategoryId = text "category_id"
                       Amount = tx.GetProperty("amount").GetInt64()
                       ImportId = text "import_id"
                       Cleared = text "cleared"
                       Approved = tx.GetProperty("approved").GetBoolean() |}

                let suffix = Guid.NewGuid().ToString("N").Substring(0, 8)
                let original = $"Probelauf fxt09 {suffix} Bank"
                let replacement : SplitReplacement =
                    { AccountId = account.Id
                      Date = DateTime.Today
                      Amount = { Amount = -4.56m; Currency = "EUR" }
                      Payee = Some original
                      Memo = Some "Probelauf ledger-fxt09, wird gelöscht"
                      FlagColor = None
                      Cleared = "cleared"
                      Approved = true
                      ImportId = Some $"BB:fxt09-{suffix}"
                      CategoryId = Some category.Id
                      Splits = []
                      TransferAccountId = None }
                let id =
                    match createReplacement Map.empty token budget replacement |> Async.RunSynchronously with
                    | Ok id -> id
                    | Error e -> failtest $"Buchung nicht angelegt: {e}"
                try
                    let before = read id
                    printfn "[Probelauf fxt09] vorher %A" before
                    let renamed = $"Probelauf fxt09 {suffix} Neu"
                    let put = updatePayee token budget id (Some renamed) |> Async.RunSynchronously
                    Expect.isOk put "YNAB nimmt den Payee an"
                    let after = read id
                    printfn "[Probelauf fxt09] nach PUT '%s': %A" renamed after
                    Expect.equal after.PayeeName (Some renamed) "der neue Payee"
                    Expect.notEqual after.PayeeId before.PayeeId "eine andere payee_id"
                    Expect.equal
                        (after.CategoryId, after.Amount, after.ImportId, after.Cleared, after.Approved)
                        (before.CategoryId, before.Amount, before.ImportId, before.Cleared, before.Approved)
                        "Kategorie, Betrag, import_id und Prüfvermerk bleiben"

                    // Schreibweise: ein Name, der sich vom eben angelegten nur in Groß- und Kleinschreibung
                    // unterscheidet.
                    let otherCase = renamed.ToUpperInvariant()
                    updatePayee token budget id (Some otherCase) |> Async.RunSynchronously |> fun r -> Expect.isOk r "PUT Schreibweise"
                    let afterCase = read id
                    printfn "[Probelauf fxt09] nach PUT '%s': %A" otherCase afterCase
                    // YNAB gleicht die Schreibweise nicht an: ein eigener Payee mit eigener payee_id.
                    Expect.equal afterCase.PayeeName (Some otherCase) "YNAB übernimmt die Schreibweise wörtlich"
                    Expect.notEqual afterCase.PayeeId after.PayeeId "andere Schreibweise, andere payee_id"

                    // Leerzeichen: derselbe Name mit Leerzeichen am Rand (BB trimmt vorher, hier roh).
                    let padded = $"  {renamed}  "
                    updatePayee token budget id (Some padded) |> Async.RunSynchronously |> fun r -> Expect.isOk r "PUT Leerzeichen"
                    let afterPadded = read id
                    printfn "[Probelauf fxt09] nach PUT '%s': %A" padded afterPadded
                    // YNAB trimmt nicht: die Leerzeichen bleiben, deshalb trimmt BB vor dem Senden.
                    Expect.equal afterPadded.PayeeName (Some padded) "die Leerzeichen bleiben erhalten"
                    Expect.notEqual afterPadded.PayeeId after.PayeeId "mit Leerzeichen eine andere payee_id"
                finally
                    let result = deleteTransaction token budget id |> Async.RunSynchronously
                    printfn "[Probelauf fxt09] Aufräumen DELETE %s: %A" id result
        // ledger-pkrwd: der PUT mit `payee_id` null und `payee_name` null (`updatePayee` mit `None`)
        // entfernt den Payee und lässt Kategorie, Betrag, `import_id` und Prüfvermerk stehen. Lehnt
        // YNAB das ab oder behält es den Payee, wird der Test rot. Schreibt nur in das Budget "Test"
        // und löscht, was es anlegt.
        testCase "Probelauf: der PUT ohne Payee entfernt den Payee (Budget Test)" <| fun () ->
            if not (shouldRunIntegrationTests()) then
                Tests.skiptest "RUN_INTEGRATION_TESTS not set to 'true' - skipping integration test (set RUN_INTEGRATION_TESTS=true in .env to enable)"

            match getEnvVar "YNAB_TOKEN" with
            | None -> Tests.skiptest "YNAB_TOKEN not set in .env - skipping integration test"
            | Some token ->
                let budget =
                    match getBudgets token |> Async.RunSynchronously with
                    | Ok budgets ->
                        match budgets |> List.tryFind (fun b -> b.Name = "Test") with
                        | Some b -> b.Id
                        | None -> Tests.skiptest "Budget 'Test' nicht vorhanden - skipping integration test"
                    | Error e -> failtest $"Budgets nicht lesbar: {e}"
                let (YnabBudgetId budgetIdText) = budget
                let account =
                    match fetchBudgetAccounts token budget |> Async.RunSynchronously with
                    | Ok accounts ->
                        accounts
                        |> List.tryFind (fun a -> a.OnBudget && not a.Closed)
                        |> Option.defaultWith (fun () -> failtest "Das Budget Test braucht ein offenes Budget-Konto")
                    | Error e -> failtest $"Konten nicht lesbar: {e}"
                let category =
                    match getCategories token budget |> Async.RunSynchronously with
                    | Ok categories ->
                        categories
                        |> List.tryFind (fun c -> not c.Hidden && not (c.Name.StartsWith "Inflow") && c.GroupName <> "Credit Card Payments" && c.GroupName <> "Internal Master Category")
                        |> Option.defaultWith (fun () -> failtest "Keine Kategorie im Budget Test")
                    | Error e -> failtest $"Kategorien nicht lesbar: {e}"

                let read (id: string) =
                    use client = new System.Net.Http.HttpClient()
                    client.DefaultRequestHeaders.Add("Authorization", $"Bearer {token}")
                    let response =
                        client.GetAsync($"https://api.youneedabudget.com/v1/budgets/{budgetIdText}/transactions/{id}")
                        |> Async.AwaitTask |> Async.RunSynchronously
                    let body = response.Content.ReadAsStringAsync() |> Async.AwaitTask |> Async.RunSynchronously
                    if int response.StatusCode <> 200 then failtest $"GET {id}: HTTP {int response.StatusCode}"
                    use doc = System.Text.Json.JsonDocument.Parse body
                    let tx = doc.RootElement.GetProperty("data").GetProperty("transaction")
                    let text (name: string) =
                        match tx.TryGetProperty name with
                        | true, v when v.ValueKind = System.Text.Json.JsonValueKind.String -> Some (v.GetString())
                        | _ -> None
                    {| PayeeName = text "payee_name"
                       PayeeId = text "payee_id"
                       CategoryId = text "category_id"
                       Amount = tx.GetProperty("amount").GetInt64()
                       ImportId = text "import_id"
                       Cleared = text "cleared"
                       Approved = tx.GetProperty("approved").GetBoolean() |}

                let suffix = Guid.NewGuid().ToString("N").Substring(0, 8)
                let replacement : SplitReplacement =
                    { AccountId = account.Id
                      Date = DateTime.Today
                      Amount = { Amount = -4.56m; Currency = "EUR" }
                      Payee = Some $"Probelauf pkrwd {suffix} Bank"
                      Memo = Some "Probelauf ledger-pkrwd, wird gelöscht"
                      FlagColor = None
                      Cleared = "cleared"
                      Approved = true
                      ImportId = Some $"BB:pkrwd-{suffix}"
                      CategoryId = Some category.Id
                      Splits = []
                      TransferAccountId = None }
                let id =
                    match createReplacement Map.empty token budget replacement |> Async.RunSynchronously with
                    | Ok id -> id
                    | Error e -> failtest $"Buchung nicht angelegt: {e}"
                try
                    let before = read id
                    printfn "[Probelauf pkrwd] vorher %A" before
                    Expect.isSome before.PayeeId "vorher hat die Buchung einen Payee"
                    let put = updatePayee token budget id None |> Async.RunSynchronously
                    printfn "[Probelauf pkrwd] PUT ohne Payee: %A" put
                    Expect.isOk put "YNAB nimmt den PUT ohne Payee an"
                    let after = read id
                    printfn "[Probelauf pkrwd] nach PUT ohne Payee: %A" after
                    Expect.isNone after.PayeeName "kein payee_name mehr"
                    Expect.isNone after.PayeeId "keine payee_id mehr"
                    Expect.equal
                        (after.CategoryId, after.Amount, after.ImportId, after.Cleared, after.Approved)
                        (before.CategoryId, before.Amount, before.ImportId, before.Cleared, before.Approved)
                        "Kategorie, Betrag, import_id und Prüfvermerk bleiben"
                finally
                    let result = deleteTransaction token budget id |> Async.RunSynchronously
                    printfn "[Probelauf pkrwd] Aufräumen DELETE %s: %A" id result
        // ledger-q5p0v (Teil 0 von ledger-g6x1m): was YNAB bei Übertrag setzen (PUT und POST), Ziel wechseln,
        // Aufheben und Löschen an beiden Seiten eines Übertrags liefert, auch mit einer Quelle mit `import_id`,
        // und was der Delta-Abruf (`last_knowledge_of_server`) nach jeder Handlung zeigt. Schreibt nur in das
        // Budget "Test" (Name vor dem ersten Schreiben geprüft) und löscht jede Buchung, die es anlegt oder die
        // YNAB dazu anlegt, auch bei Fehlschlag. Die Ausgabe nennt Rollen statt Ids und Konten A, B, C statt
        // Kontonamen. Die Erwartungen geben wieder, was der Lauf am 2026-12-07 beobachtet hat.
        testCase "Probelauf: was YNAB an beiden Seiten eines Übertrags anlegt, verschiebt und löscht (Budget Test)" <| fun () ->
            if not (shouldRunIntegrationTests()) then
                Tests.skiptest "RUN_INTEGRATION_TESTS not set to 'true' - skipping integration test (set RUN_INTEGRATION_TESTS=true in .env to enable)"

            match getEnvVar "YNAB_TOKEN" with
            | None -> Tests.skiptest "YNAB_TOKEN not set in .env - skipping integration test"
            | Some token ->
                let log (text: string) = printfn "[Probelauf q5p0v] %s" text
                // Jede Anfrage an YNAB zählt (Rate-Limit 200 je Stunde).
                let requests = ref 0
                let write (what: string) (call: Async<YnabResult<'T>>) : 'T =
                    requests.Value <- requests.Value + 1
                    match call |> Async.RunSynchronously with
                    | Ok value -> value
                    | Error (YnabError.RateLimitExceeded _) -> failtest $"{what}: YNAB meldet 429, Abbruch"
                    | Error e -> failtest $"{what} gescheitert: {e}"

                let budget =
                    write "Budgets lesen" (getBudgets token)
                    |> List.tryFind (fun b -> b.Name = "Test")
                    |> Option.map (fun b -> b.Id)
                    |> Option.defaultWith (fun () -> failtest "Budget 'Test' nicht vorhanden, nichts angelegt")
                let (YnabBudgetId budgetIdText) = budget
                let allAccounts = write "Konten lesen" (fetchBudgetAccounts token budget) |> List.filter (fun a -> not a.Closed)
                let accounts = allAccounts |> List.filter (fun a -> a.OnBudget)
                // Das Budget Test hat (Stand 2026-12-07) nur zwei offene Budget-Konten; das dritte Konto für
                // "Ziel wechseln" ist dann ein offenes Tracking-Konto.
                let accountA, accountB, accountC =
                    match accounts, allAccounts |> List.filter (fun a -> not a.OnBudget) with
                    | a :: b :: c :: _, _ -> a, b, c
                    | [ a; b ], c :: _ -> a, b, c
                    | _ -> failtest "Das Budget Test braucht zwei offene Budget-Konten und ein drittes offenes Konto, nichts angelegt"
                let category =
                    write "Kategorien lesen" (getCategories token budget)
                    |> List.tryFind (fun c -> not c.Hidden && not (c.Name.StartsWith "Inflow") && c.GroupName <> "Credit Card Payments" && c.GroupName <> "Internal Master Category")
                    |> Option.defaultWith (fun () -> failtest "Keine Kategorie im Budget Test, nichts angelegt")
                let transferPayees = write "Payees lesen" (getPayees token budget) |> transferPayeeByAccount
                let transferPayeeOf (account: YnabAccount) =
                    match Map.tryFind account.Id transferPayees with
                    | Some (YnabPayeeId id) -> string id
                    | None -> failtest "Konto ohne Übertrags-Payee, nichts angelegt"
                let letterOf =
                    [ accountA, "A"; accountB, "B"; accountC, "C" ]
                    |> List.map (fun (a, letter) -> (let (YnabAccountId id) = a.Id in string id), letter)
                    |> Map.ofList
                let mask (text: string) =
                    [ accountA, "A"; accountB, "B"; accountC, "C" ]
                    |> List.fold (fun (t: string) (a, letter) -> t.Replace(a.Name, letter)) text

                // Roher Abruf mit Zähler; 429 bricht ab.
                use http = new System.Net.Http.HttpClient()
                http.DefaultRequestHeaders.Add("Authorization", $"Bearer {token}")
                let get (path: string) =
                    requests.Value <- requests.Value + 1
                    let response =
                        http.GetAsync($"https://api.youneedabudget.com/v1/budgets/{budgetIdText}{path}")
                        |> Async.AwaitTask |> Async.RunSynchronously
                    let body = response.Content.ReadAsStringAsync() |> Async.AwaitTask |> Async.RunSynchronously
                    if int response.StatusCode = 429 then failtest "GET: YNAB meldet 429, Abbruch"
                    if int response.StatusCode <> 200 then failtest $"GET: HTTP {int response.StatusCode}"
                    body

                let parse (body: string) =
                    use doc = System.Text.Json.JsonDocument.Parse body
                    let data = doc.RootElement.GetProperty "data"
                    let text (e: System.Text.Json.JsonElement) (name: string) =
                        match e.TryGetProperty name with
                        | true, v when v.ValueKind = System.Text.Json.JsonValueKind.String -> Some (v.GetString())
                        | _ -> None
                    let knowledge = data.GetProperty("server_knowledge").GetInt64()
                    let transactions =
                        [ for tx in data.GetProperty("transactions").EnumerateArray() ->
                            ({ Id = (text tx "id").Value
                               Account = text tx "account_id" |> Option.defaultValue ""
                               Date = text tx "date" |> Option.defaultValue ""
                               Amount = tx.GetProperty("amount").GetInt64()
                               Payee = text tx "payee_name"
                               Memo = text tx "memo"
                               Cleared = text tx "cleared" |> Option.defaultValue ""
                               Approved = tx.GetProperty("approved").GetBoolean()
                               Flag = text tx "flag_color"
                               ImportId = text tx "import_id"
                               CategoryId = text tx "category_id"
                               Transfer = text tx "transfer_transaction_id"
                               Deleted = tx.GetProperty("deleted").GetBoolean() } : ProbeTransaction) ]
                    knowledge, transactions

                let suffix = Guid.NewGuid().ToString("N").Substring(0, 8)
                let marker = "Probelauf ledger-q5p0v"
                let roles = Collections.Generic.Dictionary<string, string>()
                let latest = Collections.Generic.Dictionary<string, ProbeTransaction>()
                let idOf (role: string) =
                    roles |> Seq.tryFind (fun kv -> kv.Value = role) |> Option.map (fun kv -> kv.Key)
                    |> Option.defaultWith (fun () -> failtest $"Rolle {role} unbekannt")
                let roleOf (id: string) =
                    match roles.TryGetValue id with
                    | true, role -> role
                    | _ -> "fremd"
                let ofRole (role: string) = latest.[idOf role]
                let render (o: ProbeTransaction) =
                    let opt = Option.defaultValue "-"
                    let account = Map.tryFind o.Account letterOf |> Option.defaultValue "anderes Konto"
                    let importId =
                        match o.ImportId with
                        | Some i when i.Contains "q5p0v" -> i.Replace(suffix, "<lauf>")
                        | Some _ -> "andere"
                        | None -> "-"
                    let categoryText =
                        match o.CategoryId with
                        | Some c when c = string (let (YnabCategoryId g) = category.Id in g) -> "K"
                        | Some _ -> "andere"
                        | None -> "-"
                    let memo = o.Memo |> Option.map (fun m -> m.Replace(suffix, "<lauf>"))
                    $"{roleOf o.Id}: Konto {account}, Datum {o.Date}, Betrag {o.Amount}, Payee {o.Payee |> Option.map mask |> opt}, Memo {opt memo}, cleared {o.Cleared}, approved {o.Approved}, Flag {opt o.Flag}, import_id {importId}, Kategorie {categoryText}, Gegenbuchung {o.Transfer |> Option.map roleOf |> opt}, gelöscht {o.Deleted}"

                let created (role: string) (id: string) = roles.[id] <- role
                // Neue Ids im Delta bekommen eine Rolle, wenn sie auf eine bekannte zeigen, eine bekannte auf sie
                // zeigt oder das Memo die Marke trägt; alles andere bleibt "fremd" und wird nie gelöscht.
                let assignRoles (transactions: list<_>) =
                    let mutable changed = true
                    while changed do
                        changed <- false
                        for (o: ProbeTransaction) in transactions do
                            if not (roles.ContainsKey o.Id) then
                                let viaOwn = o.Transfer |> Option.filter roles.ContainsKey
                                let viaOther = transactions |> List.tryFind (fun t -> roles.ContainsKey t.Id && t.Transfer = Some o.Id)
                                let partnerRole =
                                    match viaOwn, viaOther with
                                    | Some p, _ -> Some roles.[p]
                                    | None, Some t -> Some roles.[t.Id]
                                    | None, None -> None
                                match partnerRole, o.Memo with
                                | Some p, _ ->
                                    let baseName = $"Gegen({p})"
                                    let mutable name = baseName
                                    while roles.ContainsValue name do name <- name + "'"
                                    roles.[o.Id] <- name
                                    changed <- true
                                | None, Some m when m.Contains suffix ->
                                    roles.[o.Id] <- $"Marke#{roles.Count}"
                                    changed <- true
                                | _ -> ()

                let knowledge =
                    let today = DateTime.Today.ToString("yyyy-MM-dd")
                    get $"/transactions?since_date={today}" |> parse |> fst
                let start = knowledge
                let knowledgeNow = ref knowledge
                let delta (after: string) =
                    let k, transactions = get $"/transactions?last_knowledge_of_server={knowledgeNow.Value}" |> parse
                    knowledgeNow.Value <- k
                    assignRoles transactions
                    let own, foreign = transactions |> List.partition (fun t -> roles.ContainsKey t.Id)
                    log $"Delta nach {after}: {List.length own} eigene, {List.length foreign} fremde Einträge"
                    for o in own do
                        latest.[o.Id] <- o
                        log $"  {render o}"

                let source (account: YnabAccount) (amount: decimal) (memo: string) (transferTo: YnabAccount option) (importId: string option) : SplitReplacement =
                    { AccountId = account.Id
                      Date = DateTime.Today
                      Amount = { Amount = amount; Currency = "EUR" }
                      Payee = (if Option.isNone transferTo then Some $"{marker} Payee" else None)
                      Memo = Some $"{marker} {suffix} {memo}"
                      FlagColor = Some "purple"
                      Cleared = "cleared"
                      Approved = true
                      ImportId = importId
                      CategoryId = (if Option.isNone transferTo then Some category.Id else None)
                      Splits = []
                      TransferAccountId = transferTo |> Option.map (fun a -> a.Id) }
                let post (role: string) (replacement: SplitReplacement) =
                    let id = write $"POST {role}" (createReplacement transferPayees token budget replacement)
                    created role id
                let putTransfer (role: string) (target: YnabAccount) =
                    write $"PUT Übertrag {role}" (updateTransfer token budget (idOf role) (MakeTransfer (transferPayeeOf target)))
                let clear (role: string) =
                    write $"PUT Aufheben {role}" (updateTransfer token budget (idOf role) (BackToCategory (Some category.Id, None)))
                let delete (role: string) =
                    write $"DELETE {role}" (deleteTransaction token budget (idOf role))
                let partnerOf (role: string) = (ofRole role).Transfer |> Option.map roleOf
                let alive (role: string) = not (ofRole role).Deleted
                let accountIdText (account: YnabAccount) = let (YnabAccountId id) = account.Id in string id
                let categoryIdText = let (YnabCategoryId id) = category.Id in string id
                // Wie YNAB die Gegenbuchung `counterpart` einer Quelle `origin` in `account` anlegt (Lauf 2026-12-07).
                let expectCounterpart (origin: string) (counterpart: string) (originAccount: YnabAccount) (account: YnabAccount) =
                    let o, c = ofRole origin, ofRole counterpart
                    Expect.equal o.Transfer (Some c.Id) $"{origin} zeigt auf {counterpart}"
                    Expect.equal c.Transfer (Some o.Id) $"{counterpart} zeigt auf {origin}"
                    Expect.equal c.Account (accountIdText account) $"{counterpart} liegt im Zielkonto"
                    Expect.equal (c.Date, c.Amount, c.Memo) (o.Date, -o.Amount, o.Memo) $"{counterpart}: Datum und Memo der Quelle, Gegenbetrag"
                    Expect.equal c.Payee (Some $"Transfer : {originAccount.Name}") $"{counterpart}: Payee Transfer : Konto der Quelle"
                    Expect.equal (c.Cleared, c.Approved, c.Flag, c.ImportId, c.CategoryId) ("uncleared", true, None, None, None)
                        $"{counterpart}: uncleared, approved, ohne Flag, ohne import_id, ohne Kategorie"
                    Expect.equal (o.Cleared, o.Approved, o.Flag, o.CategoryId) ("cleared", true, Some "purple", None)
                        $"{origin} behält cleared, approved und Flag und verliert die Kategorie"

                let cKind = if accountC.OnBudget then "Budget-Konto" else "Tracking-Konto"
                log $"Konten: A und B offene Budget-Konten, C offenes {cKind}; Kategorie K"
                try
                    // P1, PUT-Weg: normale Buchung in A mit Kategorie, Flag, cleared, dann Übertrags-Payee nach B.
                    post "Q1" (source accountA -11.11m "Q1" None None)
                    delta "POST Q1 (normale Buchung)"
                    putTransfer "Q1" accountB
                    delta "PUT Übertrags-Payee B auf Q1"
                    let g1 = partnerOf "Q1" |> Option.defaultWith (fun () -> failtest "PUT: Q1 ohne Gegenbuchung")
                    expectCounterpart "Q1" g1 accountA accountB

                    // P2 bis P5 per POST-Weg, P6 und P7 mit import_id per PUT-Weg, ein gemeinsamer Delta-Abruf.
                    post "Q2" (source accountA -22.22m "Q2" (Some accountB) None)
                    post "Q3" (source accountA -33.33m "Q3" (Some accountB) None)
                    post "Q4" (source accountA -44.44m "Q4" (Some accountB) None)
                    post "Q5" (source accountA -55.55m "Q5" (Some accountB) None)
                    post "I6" (source accountA -66.66m "I6" None (Some $"BB:q5p0v-{suffix}-6"))
                    post "I7" (source accountA -77.77m "I7" None (Some $"BB:q5p0v-{suffix}-7"))
                    putTransfer "I6" accountB
                    putTransfer "I7" accountB
                    delta "POST Q2 bis Q5 als Übertrag nach B, POST I6 und I7 mit import_id, PUT Übertrags-Payee B auf I6 und I7"
                    let g2 = partnerOf "Q2" |> Option.defaultWith (fun () -> failtest "POST: Q2 ohne Gegenbuchung")
                    let g3 = partnerOf "Q3" |> Option.get
                    let g5 = partnerOf "Q5" |> Option.get
                    let g6 = partnerOf "I6" |> Option.defaultWith (fun () -> failtest "PUT: I6 ohne Gegenbuchung")
                    let g7 = partnerOf "I7" |> Option.get
                    for origin, counterpart in [ "Q2", g2; "Q3", g3; "Q5", g5; "I6", g6; "I7", g7 ] do
                        expectCounterpart origin counterpart accountA accountB
                    Expect.equal (ofRole "I6").ImportId (Some $"BB:q5p0v-{suffix}-6") "die Quelle behält ihre import_id"

                    // Memo an einer Seite.
                    write "Memo Q1" (updateMemo token budget (idOf "Q1") (Some $"{marker} {suffix} Q1 Memo neu an der Quelle"))
                    delta "Memo an Q1 geändert"
                    Expect.equal (ofRole g1).Memo (ofRole "Q1").Memo "YNAB zieht das Memo der Quelle an der Gegenbuchung nach"
                    write "Memo Gegenbuchung Q2" (updateMemo token budget (idOf g2) (Some $"{marker} {suffix} Memo neu an der Gegenbuchung"))
                    delta $"Memo an {g2} geändert"
                    Expect.equal (ofRole "Q2").Memo (ofRole g2).Memo "YNAB zieht das Memo der Gegenbuchung an der Quelle nach"

                    // Ziel wechseln: von der Ursprungsseite (Q1, B -> C) und von der Gegenseite (Gegenbuchung von Q2, A -> C).
                    putTransfer "Q1" accountC
                    delta "PUT Übertrags-Payee C auf Q1 (Ziel wechseln an der Ursprungsseite)"
                    Expect.equal ((ofRole g1).Account, alive g1, partnerOf "Q1") (accountIdText accountC, true, Some g1)
                        "die Gegenbuchung behält ihre Id und zieht ins neue Zielkonto"
                    putTransfer g2 accountC
                    delta $"PUT Übertrags-Payee C auf {g2} (Ziel wechseln an der Gegenseite)"
                    Expect.equal ((ofRole "Q2").Account, alive "Q2", partnerOf g2) (accountIdText accountC, true, Some "Q2")
                        "die Quelle behält ihre Id und zieht aus A ins neue Zielkonto"

                    // Aufheben mit Kategorie und ohne Payee: Ursprungsseite Q1, Gegenseite Gegenbuchung von Q3.
                    clear "Q1"
                    delta "PUT Kategorie K ohne Payee auf Q1 (Aufheben an der Ursprungsseite)"
                    Expect.isFalse (alive g1) "Aufheben löscht die Gegenbuchung"
                    Expect.equal ((ofRole "Q1").CategoryId, (ofRole "Q1").Payee, (ofRole "Q1").Transfer) (Some categoryIdText, None, None)
                        "Q1 hat Kategorie K, keinen Payee, keine Gegenbuchung"
                    clear g3
                    delta $"PUT Kategorie K ohne Payee auf {g3} (Aufheben an der Gegenseite)"
                    Expect.isFalse (alive "Q3") "Aufheben an der Gegenbuchung löscht die Quelle"
                    Expect.equal ((ofRole g3).CategoryId, (ofRole g3).Payee, (ofRole g3).Transfer, alive g3) (Some categoryIdText, None, None, true)
                        "die Gegenbuchung lebt mit Kategorie K, ohne Payee und ohne Gegenbuchung"

                    // Löschen: Ursprungsseite Q4, Gegenseite Gegenbuchung von Q5.
                    delete "Q4"
                    delta "DELETE Q4 (Ursprungsseite)"
                    Expect.isFalse (alive (partnerOf "Q4" |> Option.defaultValue "Gegen(Q4)")) "DELETE der Quelle löscht die Gegenbuchung"
                    delete g5
                    delta $"DELETE {g5} (Gegenseite)"
                    Expect.isFalse (alive "Q5") "DELETE der Gegenbuchung löscht die Quelle"

                    // Quelle mit import_id: Ziel wechseln an der Gegenseite (I6), Löschen an der Gegenseite (I7).
                    putTransfer g6 accountC
                    delta $"PUT Übertrags-Payee C auf {g6} (Ziel wechseln an der Gegenseite einer Quelle mit import_id)"
                    Expect.equal ((ofRole "I6").Account, alive "I6", (ofRole "I6").ImportId) (accountIdText accountC, true, Some $"BB:q5p0v-{suffix}-6")
                        "die Quelle mit import_id zieht samt import_id aus A ins neue Zielkonto"
                    delete g7
                    delta $"DELETE {g7} (Gegenseite einer Quelle mit import_id)"
                    Expect.isFalse (alive "I7") "DELETE der Gegenbuchung löscht auch eine Quelle mit import_id"

                    // Ziel wechseln in ein Budget-Konto (oben war C das neue Ziel): Übertrag A -> C, dann Ziel B,
                    // einmal an der Quelle (Q8), einmal an der Gegenbuchung in C (Q9).
                    post "Q8" (source accountA -88.88m "Q8" (Some accountC) None)
                    post "Q9" (source accountA -99.99m "Q9" (Some accountC) None)
                    delta "POST Q8 und Q9 als Übertrag nach C"
                    let g8 = partnerOf "Q8" |> Option.get
                    let g9 = partnerOf "Q9" |> Option.get
                    putTransfer "Q8" accountB
                    putTransfer g9 accountB
                    delta $"PUT Übertrags-Payee B auf Q8 (Ursprungsseite) und auf {g9} (Gegenseite)"
                    Expect.equal ((ofRole g8).Account, alive g8, partnerOf "Q8") (accountIdText accountB, true, Some g8)
                        "die Gegenbuchung zieht mit ihrer Id ins Budget-Konto B"
                    Expect.equal ((ofRole "Q9").Account, alive "Q9", partnerOf g9) (accountIdText accountB, true, Some "Q9")
                        "die Quelle zieht mit ihrer Id aus A ins Budget-Konto B"

                    let summary (role: string) =
                        let partner = partnerOf role |> Option.defaultValue "keine"
                        $"{role} lebt {alive role}, Gegenbuchung {partner}"
                    for role in [ "Q1"; g1; "Q2"; g2; "Q3"; g3; "Q4"; "Q5"; g5; "I6"; g6; "I7"; g7; "Q8"; g8; "Q9"; g9 ] do
                        log $"Zusammenfassung: {summary role}"
                finally
                    // Aufräumen: jede eigene Buchung, die laut letztem Delta lebt, löschen (die andere Seite geht
                    // dabei meist mit, ein zweites DELETE darauf darf scheitern). Dann prüfen, dass nichts übrig ist.
                    try
                        delta "Lauf (vor dem Aufräumen)"
                        for id in List.ofSeq roles.Keys do
                            let knownDeleted = match latest.TryGetValue id with | true, o -> o.Deleted | _ -> false
                            if not knownDeleted then
                                requests.Value <- requests.Value + 1
                                let result = deleteTransaction token budget id |> Async.RunSynchronously
                                let resultText = match result with Ok () -> "ok" | Error e -> string e
                                log $"Aufräumen DELETE {roleOf id}: {resultText}"
                                match result with
                                | Ok () -> if latest.ContainsKey id then latest.[id] <- { latest.[id] with Deleted = true }
                                | Error (YnabError.RateLimitExceeded _) -> failtest "Aufräumen: 429"
                                | Error _ -> ()
                    with ex ->
                        log $"Aufräumen abgebrochen: {ex.Message}"
                    let _, sinceStart = get $"/transactions?last_knowledge_of_server={start}" |> parse
                    assignRoles sinceStart
                    let left = sinceStart |> List.filter (fun t -> roles.ContainsKey t.Id && not t.Deleted)
                    let today = DateTime.Today.AddDays(-1.0).ToString("yyyy-MM-dd")
                    let _, recent = get $"/transactions?since_date={today}" |> parse
                    let leftRecent =
                        recent |> List.filter (fun t -> not t.Deleted && (roles.ContainsKey t.Id || (t.Memo |> Option.exists (fun m -> m.Contains marker))))
                    log $"Nach dem Aufräumen: {List.length left} eigene lebende Buchungen im Delta seit Start, {List.length leftRecent} im Abruf seit gestern; {roles.Count} Rollen; {requests.Value} Anfragen an YNAB"
                    for o in left @ leftRecent do log $"  übrig: {render o}"
                    Expect.isEmpty (left @ leftRecent) "keine Buchung des Probelaufs bleibt im Budget Test"
    ]
