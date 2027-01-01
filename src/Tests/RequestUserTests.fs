module RequestUserTests

// Der Urheber einer Anfrage (infrastructure-hndrc, ADR 0121 Punkt 5): Der Header `X-BB-User` bestimmt den Nutzer jedes
// Schreibbefehls von Kassenbuch und Budget, ohne bekannten Nutzer entsteht nichts, Lesen geht ohne. Alles läuft über
// `Api.webApp`, so prüfen die Fälle auch den Anschluss des Headers in der Pipeline.

open System
open System.Net.Http
open System.Text.Json
open Expecto
open Dapper
open Newtonsoft.Json
open Fable.Remoting.Json
open Shared.Domain
open Shared.Budgeting
open Server.Users
open DecisionCommandTests

let private run work = Async.RunSynchronously work
let private lena = userIdText lenaUserId

/// Die Argumente eines Aufrufs als JSON-Liste, geschrieben wie vom Client.
let private bodyOf (args: obj list) : string = JsonConvert.SerializeObject (List.toArray args, FableJsonConverter ())

let private post (client: HttpClient) (user: string option) (endpoint: string) (args: obj list) : string =
    let status, answer =
        RemotingPipelineTests.sendAs user client (HttpMethod.Post, "/api/" + endpoint.Replace ('.', '/'), Some (bodyOf args))
    Expect.equal status 200 $"{endpoint}: Status, Antwort {answer}"
    answer

/// Die Texte einer `Error`-Antwort (ein Satz oder eine Liste von Sätzen), `None` bei `Ok`.
let private errorTexts (answer: string) : string list option =
    use parsed = JsonDocument.Parse answer
    match parsed.RootElement.TryGetProperty "Error" with
    | false, _ -> None
    | true, error when error.ValueKind = JsonValueKind.Array -> Some [ for item in error.EnumerateArray () -> item.GetString () ]
    | true, error -> Some [ error.GetString () ]

// ============================================
// Bausteine des Budgets
// ============================================

/// Der laufende Berliner Monat, in dem die Befehle über `webApp` schreiben.
let private month () =
    Server.Budgeting.Domain.currentMonthKey (Server.Budgeting.Domain.berlinToday (TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin") DateTime.UtcNow)

let private target : Target =
    { Goal = eur 50m; Rhythm = Months 1; Kind = Need; Date = None; NeedsWholeAmount = Some true; Day = None; CreatedIn = None }

/// Zwei neue Kategorien im laufenden Monat, die erste mit einem Target über 50 €, und 1000 € zu verteilen. Der Monat
/// kommt aus einem gespeicherten Stand; `withMonth` räumt ihn wieder weg.
let private budgetCategories () : Guid * Guid =
    let rent, food = Guid.NewGuid (), Guid.NewGuid ()
    let category id name : YnabMonthCategory =
        { Id = id; Name = name; GroupName = "Alltag"; GroupId = None; Assigned = eur 0m; Activity = eur 0m; Available = eur 0m
          Target = None; Hidden = false; Deleted = false; Internal = false }
    use conn = global.Persistence.getConnection ()
    if conn.State <> Data.ConnectionState.Open then conn.Open ()
    use tx = conn.BeginTransaction ()
    Budgeting.Persistence.writeYnabMonthSnapshotOn conn tx {
        Raw = { Month = month (); ToBeBudgeted = eur 1000m; Categories = [ category rent "Miete"; category food "Essen" ] }
        FetchedAt = DateTime.UtcNow
        Validity = Server.Budgeting.Domain.SnapshotValidity.Current }
    tx.Commit ()
    Budgeting.Persistence.appendOn
        conn
        (Budgeting.Events.TargetStream rent)
        [ romanAt DateTime.UtcNow, Budgeting.Events.BudgetEvent.TargetSet { Rule = target; EffectiveFrom = (month ()).Substring (0, 7) } ]
    |> ignore
    rent, food

let private categoryApi () = Server.Api.categoryApi asRoman (TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin")

let private okId (result: Result<Guid, string>) = okOrFail result

let private newGroup () : Guid =
    (categoryApi ()).saveCategoryGroup { GroupId = None; Name = $"G {Guid.NewGuid():N}" } |> run |> okId

let private newCategory (group: Guid) : Guid =
    (categoryApi ()).saveCategory { CategoryId = None; Name = $"K {Guid.NewGuid():N}"; GroupId = group } |> run |> okId

/// Ein Depot mit einem Papier, das noch niemand eingeordnet hat.
let private depotWithPaper () : Guid * string =
    let isin = "XX0000000010"
    let depot =
        match Ledger.CommandHandlers.setUpDepot { Bank = Ledger.Depot.IngBank; DepotNumber = $"{Guid.NewGuid():N}"; Name = $"hndrc-{Guid.NewGuid()}" } |> run with
        | Ok depot -> depot
        | Error errors -> failtest $"Depot nicht eingerichtet: {errors}"
    Ledger.CommandHandlers.recordDepotHoldings (TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin") {
        DepotId = depot.Id; ObservedAt = DateTime(2026, 12, 18, 17, 0, 0, DateTimeKind.Utc); StatementTime = None; Total = None
        Positions =
            [ { Isin = isin; Wkn = None; Name = "Papier erfunden"; Quantity = 3m; Price = None; PriceTime = None
                Value = Some (eur 30m); CostPrice = None } ] }
    |> run |> okOrFail |> ignore
    let (Ledger.Depot.DepotId id) = depot.Id
    id, isin

// ============================================
// Jeder schreibende Endpoint
// ============================================

/// Was ein Aufruf festhält.
type private Writes =
    /// Mindestens ein Ereignis, jedes mit der Id des Nutzers.
    | Decisions
    /// Nur Zustand, kein Ereignis.
    | OnlyState

/// Ein schreibender Endpoint mit gültigen Argumenten; `Prepare` legt an, was der Befehl braucht.
type private Write = { Endpoint: string; Writes: Writes; Prepare: unit -> obj list }

let private decides endpoint prepare = { Endpoint = endpoint; Writes = Decisions; Prepare = prepare }
let private stateOnly endpoint prepare = { Endpoint = endpoint; Writes = OnlyState; Prepare = prepare }

let private entryArgs (entry: unit -> Ledger.Events.EntryId) (rest: obj list) () : obj list = box (guidOf (entry ())) :: rest

let private reviewed : ReviewMarkState = { IsApproved = true; ClearedState = ReviewCleared }
/// Eine Buchung, zu der Roman Max gefragt hat (Lena nimmt zurück) bzw. Lena (sie erledigt), als Argumente mit der Frage.
let private questionArgs (asked: User) () : obj list =
    let entry, question = questioned asked
    [ box (guidOf entry); box question ]

let private writes : Write list = [
    // Kassenbuch
    decides "LedgerApi.setReviewMark" (entryArgs cash [ box Reviewed ])
    decides "LedgerApi.restoreReviewMark" (entryArgs cash [ box reviewed ])
    decides "LedgerApi.setReviewMarkBatch" (fun () -> [ box (BatchPicked [ guidOf (cash ()) ]) ])
    decides "LedgerApi.restoreReviewMarkBatch" (fun () -> [ box [ ({ EntryId = guidOf (cash ()); Previous = reviewed }: ReviewMarkBatchChange) ] ])
    decides "LedgerApi.setEntryCategory" (entryArgs cash [ box (None: YnabCategoryId option) ])
    decides "LedgerApi.setEntryCategoryBatch" (fun () -> [ box (BatchPicked [ guidOf (cash ()) ]); box (None: YnabCategoryId option) ])
    decides "LedgerApi.setEntryTransfer" (fun () -> [ box (guidOf (cash ())); box (account "Tagesgeld") ])
    decides "LedgerApi.setEntrySplits" (entryArgs cash [ box [ categoryLine -20m; categoryLine -30m ] ])
    decides "LedgerApi.setEntrySplitsWithAmount" (fun () ->
        let split, bar = splitGroup ()
        [ box (guidOf split)
          box ({ Amount = { Amount = Some 60m; Direction = AmountDirectionOutflow }; Lines = [ categoryLine -51m; transferLine bar -9m ] }: SplitsWithAmountRequest) ])
    decides "LedgerApi.setEntryMemo" (entryArgs cash [ box "Eis" ])
    decides "LedgerApi.setEntryPayee" (entryArgs cash [ box (Some "Eisdiele") ])
    decides "LedgerApi.setEntryAmount" (entryArgs cash [ box ({ Amount = Some 60m; Direction = AmountDirectionOutflow }: AmountChangeRequest) ])
    // Die Anfragen kommen von Lena: sie fragt Roman, erledigt ihre Frage und nimmt eine an Max zurück.
    decides "LedgerApi.askUser" (entryArgs cash [ box romanUserId ])
    decides "LedgerApi.resolveQuestion" (questionArgs lenaUser)
    decides "LedgerApi.withdrawQuestion" (questionArgs maxUser)
    decides "LedgerApi.undoQuestion" (fun () -> [ box (withdrawnQuestion ()) ])
    decides "LedgerApi.askUserBatch" (fun () -> [ box (BatchPicked [ guidOf (cash ()) ]); box romanUserId ])
    decides "LedgerApi.withdrawQuestionBatch" (fun () -> [ box (BatchPicked [ guidOf (fst (questioned maxUser)) ]) ])
    decides "LedgerApi.undoQuestionBatch" (fun () -> [ box [ withdrawnQuestion () ] ])
    decides "LedgerApi.addLedgerBooking" (fun () ->
        let (LedgerAccountId bar) = account "Bar"
        [ box ({ EntryId = None; AccountId = bar; Amount = 8.60m; IsOutflow = true; PayeeName = "Markt"; Target = None
                 Date = DateTime.Today.AddDays -1.0; Memo = None }: LedgerBookingRequest) ])
    decides "LedgerApi.discardCapturedBooking" (entryArgs cash [])
    decides "LedgerApi.deleteEntry" (entryArgs cash [])
    decides "LedgerApi.restoreDeletedEntry" (entryArgs (cash >> deleted) [])
    decides "LedgerApi.confirmEntryIsNew" (entryArgs held [])
    decides "LedgerApi.discardDuplicateEntry" (entryArgs held [])
    decides "LedgerApi.restoreDiscardedDuplicate" (entryArgs (fun () ->
        let id = held ()
        Ledger.CommandHandlers.discardDuplicateEntry (romanAt DateTime.UtcNow) id |> run |> okOrFail
        id) [])
    decides "LedgerApi.revokeCounterpartTakeover" (entryArgs takenOver [])
    stateOnly "LedgerApi.classifySecurity" (fun () ->
        let depotId, isin = depotWithPaper ()
        [ box ({ DepotId = depotId; Isin = isin; Choice = ClassifyAsWealth }: SecurityClassificationInput) ])

    // Budget
    decides "BudgetApi.applyTargets" (fun () ->
        budgetCategories () |> ignore
        let preview = (Server.Api.budgetApi asRoman (TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin")).previewTargets (month ()) |> run |> okOrFail
        [ box (month ()); box preview ])
    decides "BudgetApi.moveMoney" (fun () ->
        let _, food = budgetCategories ()
        [ box (month ()); box ({ Source = ToBeBudgetedSide; Target = CategorySide food; Amount = eur 5m; CommandId = None }: MoveRequest) ])
    decides "BudgetApi.assignMoney" (fun () ->
        let _, food = budgetCategories ()
        [ box (month ()); box ({ CategoryId = food; Assigned = eur 5m; CommandId = None }: AssignRequest) ])
    decides "BudgetApi.assignMany" (fun () ->
        let _, food = budgetCategories ()
        [ box (month ()); box ({ Direction = FromToBeBudgeted; Lines = [ { CategoryId = food; Amount = eur 5m } ]; CommandId = None }: AssignManyRequest) ])
    decides "BudgetApi.setTargetPause" (fun () ->
        let rent, _ = budgetCategories ()
        [ box (month ()); box ({ CategoryId = rent; Intent = PauseTarget; CommandId = None }: TargetPauseRequest) ])
    decides "BudgetApi.changeCategoryTarget" (fun () ->
        let rent, _ = budgetCategories ()
        [ box (month ()); box ({ CategoryId = rent; Shown = Some target; Wanted = None; CommandId = None }: TargetChangeRequest) ])
    stateOnly "BudgetApi.hideMonthStart" (fun () -> [ box (month ()) ])
    stateOnly "BudgetApi.setPinnedCategories" (fun () -> [ box ([]: Guid list) ])
    stateOnly "BudgetApi.saveExpectedIncome" (fun () ->
        [ box ({ Target = NewExpectedIncome (Guid.NewGuid (), $"Kindergeldstelle {Guid.NewGuid ():N}"); Name = "Kindergeld"; Amount = eur 500m; LatestDay = 20 }
               : ExpectedIncomeSave) ])
    stateOnly "BudgetApi.removeExpectedIncome" (fun () -> [ box (Guid.NewGuid ()) ])

    // Kategorien
    stateOnly "CategoryApi.saveCategoryGroup" (fun () -> [ box ({ GroupId = None; Name = $"G {Guid.NewGuid():N}" }: CategoryGroupSave) ])
    stateOnly "CategoryApi.saveCategory" (fun () -> [ box ({ CategoryId = None; Name = $"K {Guid.NewGuid():N}"; GroupId = newGroup () }: CategorySave) ])
    // Deaktivieren verlangt einen Stand des laufenden Monats.
    stateOnly "CategoryApi.setCategoryActive" (fun () ->
        budgetCategories () |> ignore
        [ box ({ CategoryId = newCategory (newGroup ()); Active = false }: CategoryActiveSave) ])
    stateOnly "CategoryApi.setCategoryOrder" (fun () ->
        let group = newGroup ()
        let first, second = newCategory group, newCategory group
        [ box ({ GroupId = group; CategoryIds = [ second; first ] }: CategoryOrderSave) ])
    stateOnly "CategoryApi.setCategoryGroupActive" (fun () ->
        budgetCategories () |> ignore
        [ box ({ GroupId = newGroup (); Active = false }: CategoryGroupActiveSave) ])
]

/// Die lesenden Endpoints derselben Verträge. Ein neuer Endpoint gehört in `writes` oder hierher, sonst ist der Abgleich
/// rot. `previewTargets` rechnet nur.
let private reads : (string * obj list) list = [
    "LedgerApi.getLedgerAccounts", []
    "LedgerApi.getLedgerEntriesPage",
    [ box
        ({ AccountId = None; Scope = EveryAccount; Page = 0; PageSize = 5; LocallyRemoved = 0; IncludeDeleted = false; OnlyNeedsReview = false
           QuestionFor = None; WithoutCategory = false; CategoryIds = []; DateFrom = None; DateTo = None; Search = None; AmountMin = None
           AmountMax = None; AmountDirection = AllDirections; Sort = LedgerSort.defaultSort }: LedgerEntryPageQuery) ]
    "LedgerApi.getLedgerPayeeSuggestions", 
    [ box
        ({ AccountId = None; Scope = EveryAccount; IncludeDeleted = false; OnlyNeedsReview = false; QuestionFor = None; WithoutCategory = false
           CategoryIds = []; DateFrom = None; DateTo = None; Search = None; AmountMin = None; AmountMax = None
           AmountDirection = AllDirections }: LedgerPayeeSuggestionQuery) ]
    "LedgerApi.getLedgerAccountBalances", []
    "LedgerApi.getBankComparison", []
    "LedgerApi.getDepotAccountView", [ box (Guid.NewGuid ()) ]
    "LedgerApi.getWealth", [ box ({ FirstMonth = "2026-01-01"; LastMonth = "2026-02-01" }: WealthQuery) ]
    "LedgerApi.getLedgerMonthFlow", [ box ({ AccountId = None; Scope = EveryAccount; Month = "2026-02-01" }: LedgerMonthFlowQuery) ]
    "LedgerApi.getEntryHistory", [ box (Guid.NewGuid ()) ]
    "LedgerApi.getBudgetAccounts", []
    "LedgerApi.getTransferTargets", []
    "LedgerApi.getLedgerEntry", [ box (Guid.NewGuid ()) ]
    "LedgerApi.getReviewQueue", []
    "LedgerApi.getOpenQuestionEntries", []
    "LedgerApi.getCategoryMonthEntries", [ box ({ CategoryId = Guid.NewGuid (); Month = "2026-02-01" }: CategoryMonthQuery) ]
    "LedgerApi.getLedgerBookingDefaults", []
    "LedgerApi.getBookingCategoryForPayee", [ box "Markt" ]
    "LedgerApi.getPayeeCategorySuggestions", [ box "Markt"; box (None: YnabCategoryId option) ]
    "BudgetApi.getBudgetFrame", []
    "BudgetApi.getBudgetMonth", [ box "2026-02-01" ]
    "BudgetApi.previewTargets", [ box "2026-02-01" ]
    "BudgetApi.getRecentMoveCategories", []
    "BudgetApi.getCategoryHistory", [ box ({ CategoryId = Guid.NewGuid (); Month = "2026-02-01" }: CategoryMonthQuery) ]
    "BudgetApi.getBudgetHistory", []
    "BudgetApi.getTargetCheck", []
    "BudgetApi.getIncomeExpenseReport", [ box ({ FirstMonth = "2026-01-01"; LastMonth = "2026-02-01" }: IncomeExpenseQuery) ]
    "BudgetApi.getSpendingTrendReport", [ box ({ FirstMonth = "2026-01-01"; LastMonth = "2026-02-01" }: SpendingTrendQuery) ]
    "BudgetApi.getPinnedCategories", []
    "BudgetApi.getExpectedIncomes", []
    "BudgetApi.getIncomeCandidates", []
    "CategoryApi.getCategoryGroups", []
]

/// Läuft auf dem Testhost, mit der Kategorie der Aufteilungen, ohne Pins und ohne ausgeblendeten Monat danach. Der Stand
/// des laufenden Monats geht am Ende wieder weg.
let private onHost (body: HttpClient -> unit) =
    RemotingPipelineTests.withTestHost (fun client ->
        Ledger.Persistence.upsertCategories [ { Id = food.CategoryId; Name = food.CategoryName; GroupName = "Alltag"; Available = None } ]
        |> run
        try
            body client
        finally
            use conn = global.Persistence.getConnection ()
            conn.Execute (
                "DELETE FROM ynab_month_snapshot WHERE month = @month; DELETE FROM ynab_month_snapshot_categories WHERE month = @month",
                {| month = month () |}
            )
            |> ignore
            conn.Execute "DELETE FROM budget_month_start_hidden" |> ignore
            conn.Execute "DELETE FROM budget_expected_incomes" |> ignore)

[<Tests>]
let requestUserTests =
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`); die Fälle zählen neue Zeilen über den ganzen Log.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Urheber der Anfrage über Api.webApp (infrastructure-hndrc)" [

        testCase "jeder Endpoint von Kassenbuch, Budget und Kategorien ist als lesend oder schreibend geführt" <| fun () ->
            let contracts = set [ "LedgerApi"; "BudgetApi"; "CategoryApi" ]
            let reflected =
                RemotingPipelineTests.remotingInterfaces ()
                |> List.filter (fun (name, _) -> contracts.Contains name)
                |> List.collect (fun (name, methods) -> methods |> List.map (fun m -> $"{name}.{m}"))
            let listed = (writes |> List.map (fun w -> w.Endpoint)) @ (reads |> List.map fst)
            Expect.equal (List.sort listed) (List.sort reflected) "je Endpoint eine Zeile"

        testList "Schreiben" [
            for write in writes do
                testCase $"{write.Endpoint} lehnt ohne bekannten Nutzer ab und schreibt mit Lenas Header als Lena" <| fun () ->
                    onHost (fun client ->
                        let args = write.Prepare ()
                        for label, header in [ "ohne Header", None; "unlesbar", Some "kein-nutzer"; "unbekannt", Some (string (Guid.NewGuid ())) ] do
                            let rows = newRowsOf (fun () ->
                                Expect.equal (post client header write.Endpoint args |> errorTexts) (Some [ Server.Api.unknownUserText ]) label)
                            Expect.isEmpty rows $"{label}: kein Ereignis"

                        let rows = newRowsOf (fun () ->
                            Expect.equal (post client (Some lena) write.Endpoint args |> errorTexts) None "als Lena")
                        match write.Writes with
                        | Decisions ->
                            Expect.isNonEmpty rows "hält etwas fest"
                            for row in rows do
                                Expect.equal (row.actor_kind, row.actor_ref) ("UserInBb", lena) row.event_type
                        | OnlyState -> Expect.isEmpty rows "nur Zustand")
        ]

        testCase "Lesen antwortet ohne Header wie mit" <| fun () ->
            onHost (fun client ->
                for endpoint, args in reads do
                    let without = post client None endpoint args
                    Expect.isFalse (without.Contains Server.Api.unknownUserText) $"{endpoint}: keine Ablehnung"
                    Expect.equal without (post client (Some lena) endpoint args) endpoint)

        testCase "gleichzeitige Anfragen mit verschiedenen Headern halten je ihren Nutzer fest" <| fun () ->
            onHost (fun client ->
                let entries = [ guidOf (cash ()), romanUserId; guidOf (cash ()), lenaUserId ]
                let memo (entry: Guid, user: UserId) =
                    post client (Some (userIdText user)) "LedgerApi.setEntryMemo" [ box entry; box "Eis" ] |> ignore
                // Beide Anfragen haben ihren Nutzer bestimmt und warten auf die Schreib-Sperre, bevor eine schreibt: Ein
                // prozessweit gemerkter Nutzer stünde danach an beiden.
                LedgerWriteGuardProbe.serialized (fun () ->
                    let held = Threading.Tasks.TaskCompletionSource<unit> ()
                    let release = Threading.Tasks.TaskCompletionSource<unit> ()
                    let holder =
                        Ledger.CommandHandlers.WriteGuard.exclusive (async {
                            held.TrySetResult () |> ignore
                            do! Async.AwaitTask release.Task })
                        |> Async.StartAsTask
                    try
                        Expect.isTrue (held.Task.Wait 5000) "die Sperre ist gehalten"
                        let waiting = Ledger.CommandHandlers.WriteGuard.waitingCount ()
                        let requests = entries |> List.map (fun e -> Threading.Tasks.Task.Run (fun () -> memo e))
                        Expect.isTrue
                            (Threading.SpinWait.SpinUntil ((fun () -> Ledger.CommandHandlers.WriteGuard.waitingCount () >= waiting + 2), 10000))
                            "beide warten"
                        release.TrySetResult () |> ignore
                        Expect.isTrue (Threading.Tasks.Task.WaitAll (List.toArray requests, 10000)) "beide fertig"
                        Expect.isTrue (holder.Wait 5000) "Sperre frei"
                    finally
                        release.TrySetResult () |> ignore)
                use conn = global.Persistence.getConnection ()
                for entry, user in entries do
                    Expect.equal
                        (conn.ExecuteScalar<string> (
                            "SELECT actor_ref FROM events WHERE stream_id = @stream AND event_type = 'EntryMemoChangedInBb'",
                            {| stream = $"ledger:entry:{entry}" |}))
                        (userIdText user)
                        "Urheber der Anfrage")
    ]
