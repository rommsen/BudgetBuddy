module Tests.LedgerBudgetAxisTests

// ledger-r1w23, ADR 0117 Punkt 1: die Budget-Achse am Konto (im Budget oder außerhalb). Migration der Spalte
// `on_budget`, Rundlauf über `ledger_accounts`, Kontostand und Bankvergleich unverändert, ein Konto außerhalb fehlt in
// der Aktivität je Kategorie, die Lesesichten tragen die Achse. Die Jahre 2062 und 2064 gehören nur diesen Tests (2061 gehört LedgerMonthFlowTests).
// Alle Zahlen und Namen sind erfunden.

open System

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Dapper
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Persistence

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }
let private run (a: Async<'T>) = Async.RunSynchronously a
let private utc (y: int) (m: int) (d: int) = DateTime(y, m, d, 0, 0, 0, DateTimeKind.Utc)

let private initialize () =
    Persistence.initializeDatabase ()
    Ledger.Persistence.initializeLedgerSchema ()

let private account (axis: BudgetAxis) : LedgerAccount =
    { Id = LedgerAccountId (Guid.NewGuid())
      Name = $"Konto r1w23 {Guid.NewGuid()}"
      Kind = SecuritiesAccount
      BudgetAxis = axis
      Link = BbOwned
      Closed = false }

let private observed (accountId: LedgerAccountId) (date: DateTime) (amount: decimal) (category: CategoryRef option)
    : EntryObservedInYnabPayload =
    { AccountId = accountId
      YnabTransactionId = $"ynab-r1w23-{Guid.NewGuid()}"
      ImportId = None
      Date = date
      Amount = eur amount
      Payee = Some "Empfänger R1w23"
      Memo = None
      Category = category
      Splits = []
      Cleared = Cleared
      TransferAccountId = None
      TransferYnabTransactionId = None
      Approved = true
      FlagColor = None
      FlagName = None }

let private seedObserved (payload: EntryObservedInYnabPayload) : EntryId =
    let id = newEntryId ()
    appendAndApply [ { EntryId = id; OccurredAt = utc 2062 1 1; Actor = YnabMirror; Body = EntryObservedInYnab payload } ]
    |> run
    id

let private balanceOf (accountId: LedgerAccountId) : Money option =
    let (LedgerAccountId id) = accountId
    Ledger.QueryHandlers.getLedgerAccountBalances ()
    |> run
    |> List.tryFind (fun b -> b.AccountId = id)
    |> Option.map (fun b -> b.Balance)

/// Drei Buchungen derselben neuen Kategorie ab `day`: -30 im Budget, -500 außerhalb, -4 auf einem Konto ohne Zeile in
/// `ledger_accounts`. Liefert Kategorie, das Konto im Budget und das Konto ohne Zeile.
let private seedThreeBookings (day: DateTime) : Guid * LedgerAccount * LedgerAccountId =
    let outside = account OutsideBudget
    let inside = account InBudget
    saveAccount outside |> run
    saveAccount inside |> run
    let categoryId = Guid.NewGuid()
    let category = Some { CategoryId = YnabCategoryId categoryId; CategoryName = "Kategorie R1w23" }
    let unknownAccount = LedgerAccountId (Guid.NewGuid())
    seedObserved (observed inside.Id day -30m category) |> ignore
    seedObserved (observed outside.Id (day.AddDays 1.0) -500m category) |> ignore
    seedObserved (observed unknownAccount (day.AddDays 2.0) -4m category) |> ignore
    categoryId, inside, unknownAccount

[<CLIMutable>]
type private OnBudgetRow = { name: string; on_budget: int64 }

[<Tests>]
let migrationTests =
    testList "Budget-Achse: Migration der Kontentabelle" [
        testCase "eine bestehende Kontentabelle bekommt on_budget, jedes bestehende Konto steht im Budget, zweimal angelegt ohne Fehler" <| fun () ->
            let anchor, _ = BudgetEventsFixture.isolatedDb ()
            use _anchor = anchor
            anchor.Execute(
                """CREATE TABLE ledger_accounts (id TEXT PRIMARY KEY, name TEXT NOT NULL, kind TEXT NOT NULL,
                       link_kind TEXT NOT NULL, ynab_account_id TEXT, closed INTEGER NOT NULL DEFAULT 0);
                   INSERT INTO ledger_accounts (id, name, kind, link_kind, ynab_account_id, closed)
                   VALUES ('konto-alt-1', 'Konto A erfunden', 'BankAccount', 'YnabMirrored', 'ynab-erfunden-1', 0),
                          ('konto-alt-2', 'Konto B erfunden', 'CashAccount', 'BbOwned', NULL, 1)""")
            |> ignore

            Ledger.Persistence.createLedgerSchemaOn anchor
            Ledger.Persistence.createLedgerSchemaOn anchor

            Expect.equal
                (anchor.Query<OnBudgetRow>("SELECT name, on_budget FROM ledger_accounts ORDER BY name") |> List.ofSeq)
                [ { name = "Konto A erfunden"; on_budget = 1L }; { name = "Konto B erfunden"; on_budget = 1L } ]
                "beide Konten im Budget"
    ]

[<Tests>]
let storedAxisTests =
    // Geteilt: die In-Memory-DB (`TestGroups.InMemoryDb`); Isolation über frische Konto-Ids und die Jahre 2062/2064.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Budget-Achse: Konto im Kassenbuch (SQLite)" [
        testCase "ein Konto außerhalb und eines im Budget kommen mit ihrer Achse zurück" <| fun () ->
            initialize ()
            let outside = account OutsideBudget
            let inside = account InBudget
            saveAccount outside |> run
            saveAccount inside |> run

            let loaded = loadAccounts () |> run
            let axisOf (a: LedgerAccount) = loaded |> List.tryFind (fun l -> l.Id = a.Id) |> Option.map (fun l -> l.BudgetAxis)
            Expect.equal (axisOf outside) (Some OutsideBudget) "außerhalb bleibt außerhalb"
            Expect.equal (axisOf inside) (Some InBudget) "im Budget bleibt im Budget"

        testCase "Kontostand und Bankvergleich eines Kontos außerhalb rechnen wie im Budget" <| fun () ->
            initialize ()
            let outside = account OutsideBudget
            let inside = account InBudget
            saveAccount outside |> run
            saveAccount inside |> run
            for a in [ outside; inside ] do
                seedObserved (observed a.Id (utc 2064 3 4) 120m None) |> ignore
                seedObserved (observed a.Id (utc 2064 3 9) -20.5m None) |> ignore
                saveBankBalance a.Id { Amount = eur 110m; ObservedAt = utc 2064 3 10 } |> run

            Expect.equal (balanceOf outside.Id) (Some (eur 99.5m)) "Stand außerhalb ist die Summe der Buchungen"
            Expect.equal (balanceOf inside.Id) (Some (eur 99.5m)) "Stand im Budget ist die Summe der Buchungen"

            let comparison = Ledger.QueryHandlers.getBankComparison () |> run
            let rowOf (a: LedgerAccount) =
                let (LedgerAccountId id) = a.Id
                comparison
                |> List.tryFind (fun c -> c.AccountId = id)
                |> Option.map (fun c -> c.ConfirmedBalance, c.BankBalance, c.Difference)
            Expect.equal (rowOf outside) (Some (eur 99.5m, eur 110m, eur 10.5m)) "Bankvergleich außerhalb"
            Expect.equal (rowOf outside) (rowOf inside) "gleich wie im Budget"

        testCase "eine Buchung auf einem Konto außerhalb fehlt in der Aktivität je Kategorie" <| fun () ->
            initialize ()
            let outside = account OutsideBudget
            let inside = account InBudget
            saveAccount outside |> run
            saveAccount inside |> run
            let categoryId = Guid.NewGuid()
            let category = Some { CategoryId = YnabCategoryId categoryId; CategoryName = "Kategorie R1w23" }
            seedObserved (observed inside.Id (utc 2064 5 6) -30m category) |> ignore
            seedObserved (observed outside.Id (utc 2064 5 7) -500m category) |> ignore
            // Ein Konto ohne Zeile in `ledger_accounts` zählt wie bisher mit.
            seedObserved (observed (LedgerAccountId (Guid.NewGuid())) (utc 2064 5 8) -4m category) |> ignore

            let activity =
                Ledger.QueryHandlers.getMonthlyActivityByCategory [ categoryId ] [ DateTime(2064, 5, 1) ] |> run
            Expect.equal
                (Map.tryFind categoryId activity)
                (Some [ DateTime(2064, 5, 1), eur -34m ])
                "nur die Buchungen im Budget"

        // Review-Fund zu ledger-r1w23: die Verlaufs-Aktivität einer Kategorie (Budgeting, `LoadMonthlyActivity`) und
        // das Kategorie-Detail zählten Buchungen auf einem Konto außerhalb des Budgets noch mit.
        testCase "eine Buchung auf einem Konto außerhalb fehlt in der Monats-Aktivität einer Kategorie" <| fun () ->
            initialize ()
            let categoryId, _, _ = seedThreeBookings (utc 2064 6 6)

            let activity =
                Ledger.QueryHandlers.getCategoryMonthlyActivity (YnabCategoryId categoryId) [ DateTime(2064, 6, 1) ]
                |> run
            Expect.equal activity [ DateTime(2064, 6, 1), eur -34m ] "nur die Buchungen im Budget"

        testCase "eine Buchung auf einem Konto außerhalb fehlt im Kategorie-Detail" <| fun () ->
            initialize ()
            let categoryId, inside, unknownAccount = seedThreeBookings (utc 2064 7 6)

            let rows =
                Ledger.QueryHandlers.getCategoryMonthEntries (YnabCategoryId categoryId) (DateTime(2064, 7, 1)) |> run
            let (LedgerAccountId insideId) = inside.Id
            let (LedgerAccountId unknownId) = unknownAccount
            Expect.equal
                (rows |> List.map (fun r -> r.AccountId, r.Amount) |> List.sortBy (fun (_, a) -> a.Amount))
                [ insideId, eur -30m; unknownId, eur -4m ]
                "nur die Buchungen im Budget, das Konto ohne Zeile bleibt drin"

        // ledger-k4v9p: Vermögen auf einem Konto außerhalb des Budgets zählt nicht im Saldo je Monatsende. Die Abfrage
        // hat seit budgeting-tehy1 keinen Aufrufer in der Produktion mehr (früher die Kontrollsumme des Ketten-Rücktests).
        testCase "ein Konto außerhalb fehlt im Saldo je Monatsende, im Budget und ohne Zeile zählen weiter" <| fun () ->
            initialize ()
            seedThreeBookings (utc 2062 3 6) |> ignore

            // Die Buchungen anderer Tests stecken in jedem Saldo; der Unterschied vom Februar zum März gehört nur
            // diesem Test.
            let result =
                Ledger.QueryHandlers.getAccountBalancesAtMonthEnds [ DateTime(2062, 2, 1); DateTime(2062, 3, 1) ] |> run
            let amounts = result |> List.map (fun (_, m) -> m.Amount)
            Expect.equal (amounts.[1] - amounts.[0]) -34m "-30 im Budget und -4 ohne Zeile, nicht die -500 außerhalb"
    ]

[<Tests>]
let columnTests =
    testList "Budget-Achse: Spalte on_budget" [
        testCase "1 ist im Budget, 0 außerhalb, ein anderer Wert scheitert laut statt still im Budget" <| fun () ->
            Expect.equal (budgetAxisFromInt 1L) InBudget "1"
            Expect.equal (budgetAxisFromInt 0L) OutsideBudget "0"
            Expect.throws (fun () -> budgetAxisFromInt 2L |> ignore) "2 wird nicht geraten"
    ]

[<Tests>]
let viewTests =
    testList "Budget-Achse: Lesesichten" [
        testCase "die Kontosicht trägt die Achse" <| fun () ->
            Expect.isFalse (Ledger.QueryHandlers.ReadModel.toAccountView (account OutsideBudget)).OnBudget "außerhalb"
            Expect.isTrue (Ledger.QueryHandlers.ReadModel.toAccountView (account InBudget)).OnBudget "im Budget"

        testCase "die Kontenwahl übernimmt die Achse statt fest „im Budget“" <| fun () ->
            let mirrored axis =
                { account axis with Link = YnabMirrored (YnabAccountId (Guid.NewGuid())); Kind = BankAccount }
            let outside = mirrored OutsideBudget
            let inside = mirrored InBudget
            let result = Ledger.QueryHandlers.ReadModel.budgetAccountsOf [ outside; inside ] Map.empty Map.empty
            let onBudgetOf (a: LedgerAccount) =
                match a.Link with
                | YnabMirrored ynabId -> result |> List.tryFind (fun r -> r.Id = ynabId) |> Option.map (fun r -> r.OnBudget)
                | BbOwned -> None
            Expect.equal (onBudgetOf outside) (Some false) "außerhalb"
            Expect.equal (onBudgetOf inside) (Some true) "im Budget"
    ]
