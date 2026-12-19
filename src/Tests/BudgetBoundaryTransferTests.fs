module Tests.BudgetBoundaryTransferTests

// budgeting-wbvzn, ADR 0117 Punkt 8: ein Übertrag über die Budget-Grenze wirkt im Budget. Ins Konto außerhalb ist er
// eine Ausgabe in der Kategorie der Buchung (ohne Kategorie „ohne Kategorie“), von außerhalb eine Einnahme nach
// „Zu verteilen“, zwischen zwei Budget-Konten bleibt er neutral. Reine Fälle auf `Ledger.Domain`, dazu ein Beispiel gegen
// In-Memory-SQLite bis zu Zu verteilen und der Kontrollsumme. Das Jahr 2063 gehört nur diesen Tests. Alle Zahlen und Namen
// sind erfunden.

open System

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Persistence
open Server.Budgeting.Domain

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }
let private run (a: Async<'T>) = Async.RunSynchronously a
let private utc (y: int) (m: int) (d: int) = DateTime(y, m, d, 0, 0, 0, DateTimeKind.Utc)
let private month (y: int) (m: int) = DateTime(y, m, 1)

let private mirroredAccount (axis: BudgetAxis) : LedgerAccount * YnabAccountId =
    let ynabId = YnabAccountId (Guid.NewGuid())
    { Id = LedgerAccountId (Guid.NewGuid())
      Name = $"Konto wbvzn {Guid.NewGuid()}"
      Kind = BankAccount
      BudgetAxis = axis
      Link = YnabMirrored ynabId
      Closed = false },
    ynabId

let private observed (accountId: LedgerAccountId) (date: DateTime) (amount: decimal) : EntryObservedInYnabPayload =
    { AccountId = accountId
      YnabTransactionId = $"ynab-wbvzn-{Guid.NewGuid()}"
      ImportId = None
      Date = date
      Amount = eur amount
      Payee = Some "Empfänger Wbvzn"
      Memo = None
      Category = None
      Splits = []
      Cleared = Cleared
      TransferAccountId = None
      TransferYnabTransactionId = None
      Approved = true
      FlagColor = None
      FlagName = None }

let private observedEvent (payload: EntryObservedInYnabPayload) (id: EntryId) : LedgerEvent =
    { EntryId = id; OccurredAt = utc 2063 1 1; Actor = YnabMirror; Body = EntryObservedInYnab payload }

let private entryOf (payload: EntryObservedInYnabPayload) : Entry =
    match replay [ observedEvent payload (newEntryId ()) ] with
    | Some entry -> entry
    | None -> failtest "Buchung erwartet"

let private categoryRef (name: string) : CategoryRef = { CategoryId = YnabCategoryId (Guid.NewGuid()); CategoryName = name }

let private initialize () =
    Persistence.initializeDatabase ()
    Ledger.Persistence.initializeLedgerSchema ()

let private seed (payload: EntryObservedInYnabPayload) : EntryId =
    let id = newEntryId ()
    appendAndApply [ observedEvent payload id ] |> run
    id

let private balanceOf (account: LedgerAccount) : decimal =
    let (LedgerAccountId id) = account.Id
    Ledger.QueryHandlers.getLedgerAccountBalances ()
    |> run
    |> List.tryFind (fun b -> b.AccountId = id)
    |> Option.map (fun b -> b.Balance.Amount)
    |> Option.defaultValue 0m

let private milli (amount: decimal) : int64 = int64 (amount * 1000m)

// ============================================
// Reine Fälle
// ============================================

let private extra, _ = mirroredAccount InBudget
let private giro, _ = mirroredAccount InBudget
let private depot, depotYnab = mirroredAccount OutsideBudget
let private boundary = BudgetBoundary.ofAccounts [ extra; giro; depot ] Map.empty

/// Ein Übertrag vom Extra-Konto (im Budget) mit Betrag `amount` auf das Konto hinter `target`.
let private transferFromExtra (target: LedgerAccountId) (amount: decimal) (category: CategoryRef option) : Entry =
    entryOf { observed extra.Id (utc 2063 2 10) amount with TransferAccountId = Some target; Category = category }

[<Tests>]
let pureTests =
    testList "Budget-Grenze: Übertrag über die Grenze (rein)" [
        testCase "Ein Übertrag ins Konto außerhalb mit Kategorie ist eine Ausgabe in dieser Kategorie, nichts ohne Kategorie, kein Zufluss" <| fun () ->
            let purchase = categoryRef "Depot-Kauf Wbvzn"
            let entry = transferFromExtra depot.Id -200m (Some purchase)
            Expect.equal (boundaryCrossing boundary entry) LeavesBudget "verlässt das Budget"
            Expect.equal (Ledger.QueryHandlers.budgetCategoryEntries boundary [ entry ]) [ entry ] "zählt in den Kategorien"
            Expect.isNone (budgetUncategorizedShare boundary entry) "nichts ohne Kategorie"
            Expect.isNone (inflowFromOutsideShare boundary entry) "kein Zufluss"

        testCase "Ein Übertrag ins Konto außerhalb ohne Kategorie zählt mit seinem Betrag als ohne Kategorie" <| fun () ->
            let entry = transferFromExtra depot.Id -50m None
            Expect.equal (budgetUncategorizedShare boundary entry) (Some (eur -50m)) "ohne Kategorie"
            Expect.equal
                (Ledger.QueryHandlers.monthlyUncategorized boundary [ month 2063 2 ] [ entry ])
                [ month 2063 2, eur -50m ]
                "Summe des Monats"
            Expect.equal
                (Ledger.QueryHandlers.monthlyUncategorizedCount boundary [ month 2063 2 ] [ entry ])
                [ month 2063 2, 1 ]
                "eine Buchung ohne Kategorie, sie steht in der Überziehung"
            Expect.isNone (inflowFromOutsideShare boundary entry) "kein Zufluss"

        testCase "Ein Übertrag von außerhalb ins Budget ist ein Zufluss nach Zu verteilen und zählt in keiner Kategorie, auch mit Kategorie" <| fun () ->
            let other = categoryRef "Andere Wbvzn"
            let sale = transferFromExtra depot.Id 80m (Some other)
            Expect.equal (boundaryCrossing boundary sale) EntersBudget "kommt ins Budget"
            Expect.equal (inflowFromOutsideShare boundary sale) (Some (eur 80m)) "Zufluss nach Zu verteilen"
            Expect.isEmpty (Ledger.QueryHandlers.budgetCategoryEntries boundary [ sale ]) "in keiner Kategorie"
            Expect.isNone (budgetUncategorizedShare boundary sale) "nichts ohne Kategorie"
            Expect.equal
                (Ledger.QueryHandlers.monthlyInflowFromOutside boundary [ month 2063 1; month 2063 2 ] [ sale ])
                [ month 2063 1, eur 0m; month 2063 2, eur 80m ]
                "je Monat, ein Monat ohne mit 0"

        testCase "Ein Übertrag zwischen zwei Budget-Konten bleibt neutral" <| fun () ->
            for amount in [ -30m; 30m ] do
                let entry = transferFromExtra giro.Id amount None
                Expect.equal (boundaryCrossing boundary entry) WithinBudget $"{amount}: neutral"
                Expect.isNone (budgetUncategorizedShare boundary entry) $"{amount}: nichts ohne Kategorie"
                Expect.isNone (inflowFromOutsideShare boundary entry) $"{amount}: kein Zufluss"
                Expect.equal (Ledger.QueryHandlers.budgetCategoryEntries boundary [ entry ]) [ entry ] $"{amount}: bleibt in den Lesesichten"

        testCase "Die Gegenseite auf dem Konto außerhalb hat keinen Anteil im Budget" <| fun () ->
            let depotSide = entryOf { observed depot.Id (utc 2063 2 10) 50m with TransferAccountId = Some extra.Id }
            let valuation = entryOf (observed depot.Id (utc 2063 2 28) 12m)
            Expect.equal (boundaryCrossing boundary depotSide) WithinBudget "kreuzt aus Sicht des Budgets nichts"
            Expect.isNone (budgetUncategorizedShare boundary depotSide) "Gegenseite"
            Expect.isNone (budgetUncategorizedShare boundary valuation) "Buchung ohne Kategorie auf dem Konto außerhalb"
            Expect.isNone (inflowFromOutsideShare boundary depotSide) "kein Zufluss"

        testCase "Ein Konto außerhalb ohne YNAB-Konto wird über die aufgelöste Gegenbuchung erkannt" <| fun () ->
            let bbDepot = { depot with Id = LedgerAccountId (Guid.NewGuid()); Link = BbOwned }
            let partnerId = newEntryId ()
            let entry = { entryOf (observed extra.Id (utc 2063 2 10) -70m) with TransferEntryId = Some partnerId }
            let withPartner = BudgetBoundary.ofAccounts [ extra; bbDepot ] (Map.ofList [ partnerId, bbDepot.Id ])
            Expect.equal (boundaryCrossing withPartner entry) LeavesBudget "über die Gegenbuchung"
            Expect.equal (budgetUncategorizedShare withPartner entry) (Some (eur -70m)) "ohne Kategorie"
            Expect.equal (boundaryCrossing (BudgetBoundary.ofAccounts [ extra; bbDepot ] Map.empty) entry) WithinBudget "Gegenprobe: unbekannte Gegenbuchung bleibt neutral"

        testCase "Ohne Konto außerhalb bleibt jeder Übertrag neutral wie bisher" <| fun () ->
            let entry = transferFromExtra depot.Id -50m None
            Expect.equal (boundaryCrossing BudgetBoundary.empty entry) WithinBudget "neutral"
            Expect.isNone (budgetUncategorizedShare BudgetBoundary.empty entry) "nichts ohne Kategorie"

        testCase "Übertrags-Zeilen eines Splits bleiben neutral" <| fun () ->
            // Die Split-Regel greift vor dem Ziel: auch mit einem Ziel außerhalb an der Buchung bleibt sie neutral.
            let line = { Target = ToTransfer (depotYnab, "Depot"); Amount = eur -50m; Memo = None }
            let entry =
                { entryOf { observed extra.Id (utc 2063 2 10) -50m with Splits = [ line ] } with TransferAccountId = Some depot.Id }
            Expect.equal (boundaryCrossing boundary entry) WithinBudget "Split"
            Expect.isNone (budgetUncategorizedShare boundary entry) "keine unkategorisierte Zeile"
    ]

// ============================================
// Beispiel gegen das Kassenbuch: Aktivität, Zu verteilen, Kontrollsumme
// ============================================

[<Tests>]
let exampleTests =
    // Geteilt: die In-Memory-DB (`TestGroups.InMemoryDb`); Isolation über frische Konto-Ids und das Jahr 2063.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Budget-Grenze: Beispiel gegen das Kassenbuch (SQLite)" [
        testCase "Kauf, Verkauf und Übertrag im Budget ergeben Aktivität, Zu verteilen und eine Kontrollsumme ohne Lücke" <| fun () ->
            initialize ()
            let extra, _ = mirroredAccount InBudget
            let giro, _ = mirroredAccount InBudget
            let depot, _ = mirroredAccount OutsideBudget
            for a in [ extra; giro; depot ] do saveAccount a |> run
            let inflowId = Guid.NewGuid()
            let inflow = { CategoryId = YnabCategoryId inflowId; CategoryName = InflowCategoryName }
            let purchase = categoryRef "Depot-Kauf Wbvzn"
            let food = categoryRef "Essen Wbvzn"
            let day d = utc 2063 3 d
            let transfer (account: LedgerAccount) d amount target category =
                seed { observed account.Id (day d) amount with TransferAccountId = Some target; Category = category } |> ignore
            // Gehalt 1000 nach Zu verteilen, Essen -40.
            seed { observed extra.Id (day 1) 1000m with Category = Some inflow } |> ignore
            seed { observed extra.Id (day 2) -40m with Category = Some food } |> ignore
            // Kauf ins Depot mit Kategorie, beide Seiten.
            transfer extra 3 -200m depot.Id (Some purchase)
            transfer depot 3 200m extra.Id None
            // Kauf ins Depot ohne Kategorie.
            transfer extra 4 -50m depot.Id None
            transfer depot 4 50m extra.Id None
            // Verkauf aus dem Depot zurück.
            transfer extra 5 80m depot.Id None
            transfer depot 5 -80m extra.Id None
            // Übertrag zwischen zwei Budget-Konten.
            transfer extra 6 -30m giro.Id None
            transfer giro 6 30m extra.Id None
            // Kursgewinn auf dem Konto außerhalb, ohne Kategorie.
            seed (observed depot.Id (day 28) 15m) |> ignore

            let march = month 2063 3
            let activity =
                Ledger.QueryHandlers.getMonthlyActivityByCategory
                    [ inflowId; (let (YnabCategoryId id) = purchase.CategoryId in id); (let (YnabCategoryId id) = food.CategoryId in id) ]
                    [ march ]
                |> run
            let activityOf (c: CategoryRef) = let (YnabCategoryId id) = c.CategoryId in Map.tryFind id activity
            Expect.equal (activityOf inflow) (Some [ march, eur 1000m ]) "Inflow-Kategorie nur das Gehalt"
            Expect.equal (activityOf purchase) (Some [ march, eur -200m ]) "Kauf mit Kategorie ist eine Ausgabe"
            Expect.equal (activityOf food) (Some [ march, eur -40m ]) "Essen"
            Expect.equal (Ledger.QueryHandlers.getUncategorizedByMonth [ march ] |> run) [ march, eur -50m ] "Kauf ohne Kategorie, ohne den Kursgewinn außerhalb"
            Expect.equal (Ledger.QueryHandlers.getUncategorizedCountByMonth [ march ] |> run) [ march, 1 ] "eine Buchung ohne Kategorie"
            Expect.equal (Ledger.QueryHandlers.getInflowFromOutsideByMonth [ march ] |> run) [ march, eur 80m ] "Verkauf als Zufluss"

            // Über den Port der Produktion bis zu BBs Monat und Zu verteilen (ohne Zuweisung im Monat).
            let bbMonths =
                Server.Budgeting.QueryHandlers.bbMonthsWith
                    (fun _ -> async { return Ok Map.empty })
                    Server.Api.liveLedgerInputPort
                    [ "2063-03-01" ]
                    (inflowId :: ([ purchase; food ] |> List.map (fun c -> let (YnabCategoryId id) = c.CategoryId in id)))
                |> run
            let bb =
                match bbMonths with
                | Ok months -> months["2063-03-01"]
                | Error e -> failtest e
            Expect.equal bb.InflowFromOutside 80000L "Zufluss von außerhalb im Monat"
            let inputs = inputsOfBbMonthFor inflowId Set.empty bb
            Expect.equal inputs.Inflow (Ok 1080000L) "Gehalt und Verkauf nach Zu verteilen"
            let start : MonthBalance =
                { Month = "2063-02-01"
                  Carryover = Map.empty
                  Available = Map.empty
                  UncategorizedCarryover = 0L
                  UncategorizedAvailable = 0L
                  EndOfMonthToBeBudgeted = BudgetFigure.Computed 0L }
            let marchBalance = stepMonth start inputs
            Expect.equal marchBalance.EndOfMonthToBeBudgeted (BudgetFigure.Computed 1080000L) "Zu verteilen am Monatsende"
            Expect.equal marchBalance.UncategorizedAvailable -50000L "ohne Kategorie im Minus"
            // Die Budget-Konten: Extra 1000 - 40 - 200 - 50 + 80 - 30 = 760, Giro 30. Das Depot zählt nicht.
            let budgetBalances = milli (balanceOf extra + balanceOf giro)
            Expect.equal budgetBalances 790000L "Salden der Budget-Konten"
            Expect.equal (controlSumGap budgetBalances marchBalance) (BudgetFigure.Computed 0L) "keine Lücke"

        // Verifier-Fund in Iteration 2: die Zahlungsempfänger-Anteile (`getPayeeSharesByMonth`, Einnahmen im Report
        // „Einnahmen und Ausgaben“) filterten die Budget-Grenze nicht. Ein Verkauf von außerhalb mit „Inflow: Ready to
        // Assign“ zählte dort als Einnahme, in der Aktivität aber nicht.
        testCase "Ein Verkauf von außerhalb mit Inflow-Kategorie zählt nicht in den Zahlungsempfänger-Anteilen, die Anteile stimmen mit der Aktivität überein" <| fun () ->
            initialize ()
            let extra, _ = mirroredAccount InBudget
            let depot, _ = mirroredAccount OutsideBudget
            for a in [ extra; depot ] do saveAccount a |> run
            let inflowId = Guid.NewGuid()
            let inflow = { CategoryId = YnabCategoryId inflowId; CategoryName = InflowCategoryName }
            let purchaseId = Guid.NewGuid()
            let purchase = { CategoryId = YnabCategoryId purchaseId; CategoryName = "Depot-Kauf Wbvzn" }
            let day d = utc 2063 6 d
            seed { observed extra.Id (day 1) 1000m with Category = Some inflow; Payee = Some "Arbeitgeber Wbvzn" } |> ignore
            seed { observed extra.Id (day 5) 80m with TransferAccountId = Some depot.Id; Category = Some inflow; Payee = Some "Verkauf Wbvzn" } |> ignore
            seed { observed extra.Id (day 6) -200m with TransferAccountId = Some depot.Id; Category = Some purchase; Payee = Some "Kauf Wbvzn" } |> ignore
            // Eine kategorisierte Buchung auf dem Konto außerhalb zählt auch nicht.
            seed { observed depot.Id (day 7) 9m with Category = Some inflow; Payee = Some "Depot Wbvzn" } |> ignore

            let june = month 2063 6
            let income = Ledger.QueryHandlers.getPayeeSharesByMonth inflowId [ june ] |> run
            Expect.equal income [ Some "Arbeitgeber Wbvzn", june, eur 1000m ] "nur das Gehalt ist Einnahme"
            let spent = Ledger.QueryHandlers.getPayeeSharesByMonth purchaseId [ june ] |> run
            Expect.equal spent [ Some "Kauf Wbvzn", june, eur -200m ] "der Kauf ist Ausgabe in seiner Kategorie"
            let activity = Ledger.QueryHandlers.getMonthlyActivityByCategory [ inflowId; purchaseId ] [ june ] |> run
            let sumOf (shares: (string option * DateTime * Money) list) = shares |> List.sumBy (fun (_, _, m) -> m.Amount)
            Expect.equal (Map.tryFind inflowId activity) (Some [ june, eur (sumOf income) ]) "Anteile gleich Aktivität (Inflow)"
            Expect.equal (Map.tryFind purchaseId activity) (Some [ june, eur (sumOf spent) ]) "Anteile gleich Aktivität (Kauf)"
            // Review-Fund nach budgeting-wbvzn: auch der Verlauf einer Kategorie und das Kategorie-Detail lassen den
            // Verkauf von außerhalb mit Inflow-Kategorie weg.
            Expect.equal
                (Ledger.QueryHandlers.getCategoryMonthlyActivity inflow.CategoryId [ june ] |> run)
                [ june, eur 1000m ]
                "Verlauf der Kategorie nur mit dem Gehalt"
            Expect.equal
                (Ledger.QueryHandlers.getCategoryMonthEntries inflow.CategoryId june |> run |> List.map (fun e -> e.Payee, e.Amount))
                [ Some "Arbeitgeber Wbvzn", eur 1000m ]
                "Kategorie-Detail nur mit dem Gehalt"

        testCase "Die Gegenbuchung auf einem Konto außerhalb ohne YNAB-Konto wird aus dem Kassenbuch geladen" <| fun () ->
            initialize ()
            let extra, _ = mirroredAccount InBudget
            let bbDepot = { fst (mirroredAccount OutsideBudget) with Link = BbOwned }
            for a in [ extra; bbDepot ] do saveAccount a |> run
            let partnerId = seed (observed bbDepot.Id (utc 2063 4 2) 70m)
            let entry = { entryOf (observed extra.Id (utc 2063 4 2) -70m) with TransferEntryId = Some partnerId }

            let accounts = loadAccounts () |> run
            let loaded = Ledger.QueryHandlers.loadBudgetBoundary accounts [ entry ] |> run
            Expect.equal (boundaryCrossing loaded entry) LeavesBudget "verlässt das Budget"
    ]

[<Tests>]
let anchorTotalsTests =
    testList "Budget-Grenze: Bezugssummen eines Ankers" [
        testCase "Die Zuflüsse bis zum Ankermonat enthalten die Überträge von außerhalb ins Budget" <| fun () ->
            let inflowId = Guid.NewGuid()
            let march = month 2063 3
            let port : Server.Budgeting.QueryHandlers.LedgerInputPort =
                { KnownCategories = fun () -> async { return [] }
                  MonthlyActivity = fun _ _ -> async { return Map.ofList [ inflowId, [ march, eur 1000m ] ] }
                  EntriesNotInYnab = fun () -> async { return [] }
                  UncategorizedByMonth = fun days -> async { return days |> List.map (fun d -> d, eur 0m) }
                  UncategorizedCountByMonth = fun days -> async { return days |> List.map (fun d -> d, 0) }
                  InflowFromOutsideByMonth = fun days -> async { return days |> List.map (fun d -> d, eur (if d = march then 80m else 0m)) }
                  BalancesAtMonthEnds = fun _ -> async { return [] }
                  FirstEntryDate = fun () -> async { return Some (utc 2063 3 1) } }
            let totals =
                Server.Budgeting.QueryHandlers.anchorTotalsWith
                    (fun _ -> async { return Ok Map.empty })
                    port
                    "2063-03-01"
                    []
                    inflowId
                    Set.empty
                |> run
            match totals with
            | Ok t -> Expect.equal t.Inflow 1080000L "Gehalt und Verkauf"
            | Error e -> failtest e
    ]
