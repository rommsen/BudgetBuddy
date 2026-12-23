module Tests.LedgerDepotViewTests

// Depot-Ansicht, Server (ledger-be7st, ADR 0117 Punkt 5 und 7): Einstand, Kauf-Kandidat und Lesesicht rein in
// `Ledger.Depot`, die Endpoints `getDepotAccountView` und `classifySecurity` über `Server.Api.ledgerApi` gegen die
// geteilte In-Memory-DB. Den Weg durch die Remoting-Pipeline prüft `RemotingPipelineTests`. Alle ISINs, Depotnummern,
// Stückzahlen und Beträge sind erfunden.

open System

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Depot

let private berlin = TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin"

// Erfundene ISINs mit gültiger Prüfziffer und dem Länderkürzel XX.
let private isinA = "XX0000000010"
let private isinB = "XX0000000028"

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

let private december = DateTime(2026, 12, 18, 17, 30, 0)

/// Eine Position mit Stück, Wert und Einstandskurs je Stück (Kurs je Stück aus dem Wert).
let private position (isin: string) (quantity: decimal) (value: decimal) (costPrice: decimal option) : HoldingPosition =
    { Isin = isin
      Wkn = Some "XX0001"
      Name = $"Papier {isin}"
      Quantity = quantity
      Price = Some (PricePerUnit (eur (value / quantity)))
      PriceTime = Some (HeldAt december)
      Value = Some (eur value)
      CostPrice = costPrice |> Option.map eur }

/// Eine Bewertung mit vollem Ausgleich an Stelle `pos`, am Tag `day`, mit Positionen (ISIN, Stück, Wert).
let private valuation (pos: int64) (day: DateTime) (positions: (string * decimal * decimal) list) : RecordedValuation =
    { Position = pos
      Removed = false
      Payload =
        { AccountId = newLedgerAccountId ()
          Date = day
          Amount = eur 1m
          Category = None
          MarketValue = eur (positions |> List.sumBy (fun (_, _, v) -> v))
          BalanceBefore = eur 0m
          Balancing = Full
          PricedAt = day.AddHours 17.0
          ObservedAt = day.AddHours 17.0
          StatementTime = None
          Positions =
            positions
            |> List.map (fun (isin, quantity, value) ->
                { Isin = isin; Name = isin; Quantity = quantity; Price = None; PriceTime = None; Value = eur value }) } }

// ============================================
// Rein: Einstand
// ============================================

[<Tests>]
let costTests =
    testList "Einstand einer Position (rein)" [
        test "Einstand ist Stück mal Einstandskurs, auf Cent" {
            Expect.equal (positionCost (position isinA 3m 300m (Some 33.335m))) (Some (eur 100.01m)) "3 × 33,335"
        }
        test "Bei Kurs in Prozent ist der Einstand Nennwert mal Einstandskurs durch 100" {
            let bond = { position isinA 5000m 4900m (Some 97.5m) with Price = Some (PriceInPercent 98m) }
            Expect.equal (positionCost bond) (Some (eur 4875m)) "5.000 × 97,5 / 100"
        }
        test "Ohne Einstandskurs gibt es keinen Einstand" {
            Expect.isNone (positionCost (position isinA 3m 300m None)) "kein Einstand"
        }
    ]

// ============================================
// Rein: Kauf-Kandidat
// ============================================

let private depotAccount = newLedgerAccountId ()
let private giro = newLedgerAccountId ()
let private extra = newLedgerAccountId ()
let private outside = newLedgerAccountId ()
let private budgetAccounts = Set.ofList [ depotAccount; giro; extra ]

/// Das Ereignis einer Barbuchung mit Betrag und Datum im Konto.
let private cashEntryAdded (account: LedgerAccountId) (amount: decimal) (date: DateTime) : LedgerEvent =
    { EntryId = newEntryId ()
      OccurredAt = DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc)
      Actor = romanInBb
      Body =
        CashExpenseAdded {
            AccountId = account; Date = date; Amount = eur amount; Payee = Some "Bank erfunden"; Memo = None
            Category = None; Cleared = Cleared; Approved = true; ImportId = None } }

/// Eine Barbuchung mit Betrag und Datum im Konto, als Buchung gefaltet.
let private entry (account: LedgerAccountId) (amount: decimal) (date: DateTime) : Entry =
    apply None (cashEntryAdded account amount date)

/// Basis-Bewertung am 1. Dezember.
let private baseDec = Some (valuation 10L (DateTime(2026, 12, 1)) [ isinA, 10m, 1000m ])
let private afterBase = DateTime(2026, 12, 10)

/// Erwartet: 5 Stück mehr zu je 100, also ein Kauf über 500.
let private candidate (entries: Entry list) =
    purchaseCandidate depotAccount budgetAccounts baseDec 500m entries |> Option.map (fun e -> e.Id)

[<Tests>]
let candidateTests =
    testList "Kauf-Kandidat (rein)" [
        test "Genau eine passende Ausgabe auf einem Konto im Budget ist der Kandidat" {
            let purchase = entry giro -505m afterBase
            Expect.equal (candidate [ purchase; entry giro -50m afterBase ]) (Some purchase.Id) "der Kauf"
        }
        test "Zwei passende Buchungen ergeben keinen Kandidaten" {
            Expect.isNone (candidate [ entry giro -500m afterBase; entry extra -498m afterBase ]) "zwei Treffer"
        }
        test "Ohne passende Buchung gibt es keinen Kandidaten" {
            Expect.isNone (candidate [ entry giro -50m afterBase; entry giro 500m afterBase ]) "keiner, auch nicht in der falschen Richtung"
        }
        test "Zwei Prozent Abstand passen, knapp darüber nicht" {
            let edge = entry giro -510m afterBase
            Expect.equal (candidate [ edge ]) (Some edge.Id) "genau 2 %"
            Expect.isNone (candidate [ entry giro -510.01m afterBase ]) "knapp über 2 %"
            Expect.isNone (candidate [ entry giro -489.99m afterBase ]) "knapp unter 98 %"
        }
        test "Eine Buchung mit Übertrag zählt nicht" {
            let transfer = { entry giro -500m afterBase with TransferAccountId = Some depotAccount }
            Expect.isNone (candidate [ transfer ]) "Übertrag"
        }
        test "Eine Buchung vor der Basis-Bewertung zählt nicht, eine am Tag der Basis schon" {
            Expect.isNone (candidate [ entry giro -500m (DateTime(2026, 11, 30)) ]) "vor der Basis"
            let onBaseDay = entry giro -500m (DateTime(2026, 12, 1))
            Expect.equal (candidate [ onBaseDay ]) (Some onBaseDay.Id) "am Tag der Basis"
        }
        test "Ohne Basis zählt jede Buchung" {
            let early = entry giro -500m (DateTime(2020, 1, 1))
            Expect.equal (purchaseCandidate depotAccount budgetAccounts None 500m [ early ] |> Option.map (fun e -> e.Id)) (Some early.Id) "alle Buchungen"
        }
        test "Gelöscht, mit Split, im Depot-Konto selbst oder außerhalb des Budgets zählt nicht" {
            let split = { entry giro -500m afterBase with Splits = [ { Target = Uncategorized; Amount = eur -500m; Memo = None } ] }
            let removed = { entry giro -500m afterBase with Removal = Some DeletedInBb }
            Expect.isNone (candidate [ split; removed; entry depotAccount -500m afterBase; entry outside -500m afterBase ]) "kein Kandidat"
        }
        test "Zu einem Verkauf passt eine Einnahme" {
            let sale = entry giro 300m afterBase
            Expect.equal (purchaseCandidate depotAccount budgetAccounts baseDec -300m [ sale; entry giro -300m afterBase ] |> Option.map (fun e -> e.Id)) (Some sale.Id) "Einnahme"
        }
    ]

// ============================================
// Rein: Lesesicht
// ============================================

let private catchAll = newLedgerAccountId ()
let private budgetPaper = newLedgerAccountId ()

let private state (assignments: SecurityAssignment list) : DepotState =
    { Depot = { Id = DepotId (Guid.NewGuid()); Bank = IngBank; DepotNumber = "9876543210"; Name = "Depot erfunden"; CatchAllAccountId = catchAll }
      Assignments = assignments }

let private assigned (isin: string) (account: LedgerAccountId) (status: SecurityStatus) : SecurityAssignment =
    { Isin = isin; AccountId = account; SecurityName = $"Papier {isin}"; Status = status }

let private securities (id: LedgerAccountId) (axis: BudgetAxis) : LedgerAccount =
    { Id = id; Name = "Konto erfunden"; Kind = SecuritiesAccount; BudgetAxis = axis; Link = BbOwned; Closed = false }

/// Die Lesesicht wie `QueryHandlers.getDepotAccountView`: der Befund aus `unassignedTradeGap`, ohne Kauf-Kandidat.
let private viewWith (transfers: AccountTransfer list) (account: LedgerAccount) (assignments: SecurityAssignment list) (positions: HoldingPosition list) (valuations: RecordedValuation list) (balance: decimal) =
    let depotState = state assignments
    let counted = countedPositions depotState account.Id positions
    depotAccountView berlin {
        State = depotState
        Account = account
        Latest = Some { DepotId = DepotId (Guid.NewGuid()); ObservedAt = DateTime(2026, 12, 18, 17, 0, 0, DateTimeKind.Utc); StatementTime = None; Total = None; Positions = positions }
        Valuations = valuations
        Transfers = transfers
        Balance = eur balance
        Gap = unassignedTradeGap account valuations transfers counted |> Option.map (fun gap -> gap, None) }

let private viewOf = viewWith []

[<Tests>]
let viewTests =
    testList "Lesesicht der Depot-Ansicht (rein)" [
        test "Positionen nach Zuordnung, Gewinn je Position, Summen ohne Positionen ohne Einstand" {
            let view =
                viewOf
                    (securities catchAll OutsideBudget)
                    [ assigned isinA catchAll Classified; assigned isinB catchAll Unclassified ]
                    [ position isinA 10m 1200m (Some 100m); position isinB 4m 400m None; position "XX0000000036" 1m 50m (Some 40m) ]
                    []
                    0m
            Expect.equal (view.Positions |> List.map (fun p -> p.Isin, p.IsNew)) [ isinA, false; isinB, true; "XX0000000036", false ] "ohne Zuordnung im Auffangkonto"
            let a = view.Positions |> List.head
            Expect.equal (a.Cost, a.Gain, a.GainPercent) (Some (eur 1000m), Some (eur 200m), Some 20m) "Einstand und Gewinn"
            let b = view.Positions |> List.item 1
            Expect.equal (b.Cost, b.Gain, b.GainPercent) (None, None, None) "ohne Einstandskurs"
            Expect.equal view.TotalValue (Some (eur 1650m)) "Summe Wert"
            Expect.equal view.TotalCost (Some (eur 1040m)) "Summe Einstand ohne die Position ohne Einstandskurs"
            Expect.equal (view.TotalGain, view.TotalGainPercent) (Some (eur 210m), Some (210m / 1040m * 100m)) "Gewinn gesamt"
            // Kurswert wie die Bewertung: ohne Marke „neu“, im Auffangkonto mit der nicht zugeordneten ISIN nicht.
            Expect.equal (view.MarketValue, view.MarketValueOverBalance) (Some (eur 1200m), Some (eur 1200m)) "Kurswert gegenüber Stand"
            Expect.equal view.Fetch { Bank = "ING"; DepotNumberEnd = "3210"; FetchedAt = Some (DateTime(2026, 12, 18, 17, 0, 0, DateTimeKind.Utc)) } "Abruf"
            Expect.isNone view.UnassignedTrade "außerhalb des Budgets nie"
        }
        test "Ein frisch eingeordnetes Budget-Papier ohne Bewertung ist nicht zugeordnet, ohne Basis" {
            let view =
                viewOf (securities budgetPaper InBudget) [ assigned isinA budgetPaper Classified ] [ position isinA 10m 1000m (Some 95m) ] [] 0m
            Expect.equal (view.Positions |> List.map (fun p -> p.Isin)) [ isinA ] "die Position im neuen Konto"
            Expect.equal
                (view.UnassignedTrade |> Option.map (fun u -> u.Isin, u.SecurityName, u.QuantityDifference, u.BaseValuationDate))
                (Some (isinA, $"Papier {isinA}", 10m, None))
                "Befund ohne Basis"
            Expect.isNone view.ValuedOn "noch nicht bewertet"
        }
        test "Mit Basis: Stückdifferenz, Tag der Basis, letzte Bewertung und Kursänderung auf die Stückzahl der Basis" {
            let baseline = valuation 10L (DateTime(2026, 12, 1)) [ isinA, 10m, 1000m ]
            let view =
                viewOf (securities budgetPaper InBudget) [ assigned isinA budgetPaper Classified ] [ position isinA 15m 1575m None ] [ baseline ] 1000m
            Expect.equal
                (view.UnassignedTrade |> Option.map (fun u -> u.QuantityDifference, u.BaseValuationDate))
                (Some (5m, Some (DateTime(2026, 12, 1))))
                "5 Stück mehr als bei der Bewertung am 01.12."
            Expect.equal view.ValuedOn (Some (DateTime(2026, 12, 1))) "Bewertet am"
            Expect.equal view.PriceChangeSinceValuation (Some (eur 50m)) "10 × (105 − 100)"
            Expect.equal view.MarketValueOverBalance (Some (eur 575m)) "Kurswert 1.575 gegenüber Stand 1.000"
        }
        test "Gleiche Stückzahl wie die Basis ist kein Befund" {
            let baseline = valuation 10L (DateTime(2026, 12, 1)) [ isinA, 10m, 1000m ]
            let view =
                viewOf (securities budgetPaper InBudget) [ assigned isinA budgetPaper Classified ] [ position isinA 10m 1050m None ] [ baseline ] 1000m
            Expect.isNone view.UnassignedTrade "zugeordnet"
        }
        test "Bewertet am nennt die jüngste nicht gelöschte Bewertung, auch wenn sie nur den Kurseffekt bucht" {
            // Die jüngere volle Bewertung ist gelöscht; nach der Basis kam eine mit `PriceEffectOnly`. Weder die
            // letzte Bewertung überhaupt noch die Basis ist gemeint.
            let baseline = valuation 10L (DateTime(2026, 12, 1)) [ isinA, 10m, 1000m ]
            let priceOnly =
                let v = valuation 20L (DateTime(2026, 12, 5)) [ isinA, 10m, 1020m ]
                { v with Payload = { v.Payload with Balancing = PriceEffectOnly } }
            let removed = { valuation 30L (DateTime(2026, 12, 10)) [ isinA, 10m, 1040m ] with Removed = true }
            let view =
                viewOf (securities budgetPaper InBudget) [ assigned isinA budgetPaper Classified ] [ position isinA 10m 1050m None ] [ baseline; priceOnly; removed ] 1020m
            Expect.equal view.ValuedOn (Some (DateTime(2026, 12, 5))) "die Bewertung vom 05.12."
        }
        // ledger-eaab1: die Bewertung bucht hier nur den Kurseffekt, einen Hinweis am Konto gibt es nicht.
        test "Ein Übertrag ohne Stücke im Bestand ist kein Befund, eine Stückdifferenz ohne Übertrag bleibt einer" {
            let baseline = valuation 10L (DateTime(2026, 12, 1)) [ isinA, 10m, 1000m ]
            let gap amount quantity =
                unassignedTradeGap (securities budgetPaper InBudget) [ baseline ] [ { Position = 11L; Amount = eur amount } ] [ position isinA quantity 1000m None ]
                |> Option.map (fun g -> g.QuantityDifference)
            Expect.isNone (gap 500m 10m) "Kauf ohne Stücke"
            Expect.isNone (gap -500m 10m) "Verkauf, Stücke noch im Bestand"
            Expect.equal (gap 500m 5m) (Some -5m) "weniger Stück, nur ein Übertrag hinein"
        }
        test "Ein Papier, das heute im Bestand fehlt, ist ein Verkauf ohne Wert je Stück mit dem Namen aus der Basis" {
            let baseline =
                let v = valuation 10L (DateTime(2026, 12, 1)) [ isinA, 10m, 1000m ]
                { v with Payload = { v.Payload with Positions = v.Payload.Positions |> List.map (fun p -> { p with Name = "Fonds erfunden" }) } }
            let gap = unassignedTradeGap (securities budgetPaper InBudget) [ baseline ] [] []
            Expect.equal
                (gap |> Option.map (fun g -> g.Isin, g.SecurityName, g.QuantityDifference, g.UnitValue))
                (Some (isinA, "Fonds erfunden", -10m, None))
                "10 Stück weniger, ohne Position kein Wert je Stück"
        }
        // Regression (ledger-qg85z): die Sicht kündigte bei einem Übertrag ohne Stücke im Bestand Kurswert minus Stand an,
        // die Bewertung bucht nur den Kurseffekt. Je Fall steht der erwartete Betrag da, und `valueAccount` bucht ihn mit
        // denselben Daten im Folgemonat der Basis.
        test "Der angekündigte Betrag der nächsten Bewertung ist der, den die Bewertung bucht" {
            let november = valuation 10L (DateTime(2026, 11, 27)) [ isinA, 10m, 1000m ]
            let into, out = { Position = 11L; Amount = eur 500m }, { Position = 11L; Amount = eur -500m }
            let cases =
                [ "voller Ausgleich ohne Übertrag", InBudget, [ november ], [], 10m, 1010m, 1000m, 10m
                  "Übertrag hinein mit Stücken", InBudget, [ november ], [ into ], 15m, 1515m, 1500m, 15m
                  "Übertrag hinein ohne Stücke, Kurs gleich", InBudget, [ november ], [ into ], 10m, 1000m, 1500m, 0m
                  "Übertrag hinein ohne Stücke, Kurs 101", InBudget, [ november ], [ into ], 10m, 1010m, 1500m, 10m
                  "Übertrag hinaus, Stücke noch da", InBudget, [ november ], [ out ], 10m, 1010m, 500m, 10m
                  "Stücke ohne Übertrag", InBudget, [ november ], [], 15m, 1515m, 1000m, 10m
                  "Stücke ohne Übertrag, ohne Basis", InBudget, [], [], 10m, 1010m, 0m, 0m
                  "außerhalb des Budgets", OutsideBudget, [ november ], [ into ], 10m, 1010m, 1500m, -490m ]
            for name, axis, valuations, transfers, quantity, value, balance, expected in cases do
                let account = securities budgetPaper axis
                let positions = [ position isinA quantity value None ]
                let view = viewWith transfers account [ assigned isinA budgetPaper Classified ] positions valuations balance
                Expect.equal view.NextValuation (Some (eur expected)) $"{name}: angekündigt"
                let observation =
                    { DepotId = DepotId (Guid.NewGuid()); ObservedAt = DateTime(2026, 12, 18, 17, 0, 0, DateTimeKind.Utc)
                      StatementTime = None; Total = None; Positions = positions }
                let readyToAssign : CategoryRef = { CategoryId = YnabCategoryId (Guid.NewGuid()); CategoryName = "Inflow: Ready to Assign" }
                let booked =
                    match
                        valueAccount berlin observation (Some readyToAssign)
                            { Account = account; Counted = positions; Valuations = valuations; Transfers = transfers; Balance = eur balance }
                    with
                    | ValuationDue payload -> payload.Amount
                    | ZeroAmount -> eur 0m
                    | other -> failtest $"{name}: keine Bewertung, {other}"
                Expect.equal booked (eur expected) $"{name}: gebucht"
        }
        test "Ohne Basis, mit Übertrag hinein und ohne Stücke kündigt die Sicht 0 an" {
            let view = viewWith [ { Position = 11L; Amount = eur 500m } ] (securities budgetPaper InBudget) [] [] [] 500m
            Expect.equal (view.MarketValueOverBalance, view.NextValuation) (Some (eur -500m), Some (eur 0m)) "nur der Kurseffekt"
        }
        // Regression (Review ledger-qg85z): ohne gezähltes Papier und ohne Bewertung bucht `valueAccount` nichts
        // (`NothingToValue`), die Sicht kündigte Kurswert minus Stand an.
        test "Gibt es nichts zu bewerten, kündigt die Sicht 0 an" {
            let bothWays = [ { Position = 11L; Amount = eur 1000m }; { Position = 12L; Amount = eur -1050m } ]
            for name, transfers, balance in [ "gekauft und wieder verkauft", bothWays, -50m; "gewöhnliche Buchung", [], 20m ] do
                let view = viewWith transfers (securities budgetPaper InBudget) [] [] [] balance
                Expect.equal view.NextValuation (Some (eur 0m)) name
        }
        test "Der Takt zählt für den angekündigten Betrag nicht, ohne Kurswert gibt es keinen" {
            let account, assignments = securities budgetPaper InBudget, [ assigned isinA budgetPaper Classified ]
            let paper = position isinA 10m 1010m None
            let sameMonth = [ valuation 10L (DateTime(2026, 12, 18)) [ isinA, 10m, 1000m ] ]
            Expect.equal (viewOf account assignments [ paper ] sameMonth 1000m).NextValuation (Some (eur 10m)) "Dezember schon bewertet"
            Expect.isNone (viewOf account assignments [ { paper with Value = None } ] sameMonth 1000m).NextValuation "Position ohne Wert"
        }
        test "Die Depotnummer erscheint nie ganz" {
            Expect.equal (depotNumberEnd "1234") "" "vier Zeichen"
            Expect.equal (depotNumberEnd "12345") "2345" "die letzten vier"
        }
    ]

// ============================================
// Endpoints gegen die In-Memory-DB
// ============================================

[<Tests>]
let endpointTests =
    // Als Closure geschrieben: der Wächter infra-sdad8 erkennt eine DB-Initialisierung nur in `fun () ->`.
    let initialize = fun () ->
        Ledger.Persistence.initializeLedgerSchema ()
        global.Persistence.initializeDatabase ()

    let run (work: Async<'a>) = Async.RunSynchronously work
    let api = Server.Api.ledgerApi asRoman
    let setUp () =
        let number = $"{Guid.NewGuid():N}"
        match Ledger.CommandHandlers.setUpDepot { Bank = IngBank; DepotNumber = number; Name = $"be7st-{Guid.NewGuid()} Depot" } |> run with
        | Ok depot -> depot
        | Error errors -> failtest $"Depot nicht eingerichtet: {errors}"
    let observe (depot: Depot) (positions: HoldingPosition list) =
        let observation =
            { DepotId = depot.Id; ObservedAt = DateTime(2026, 12, 18, 17, 0, 0, DateTimeKind.Utc); StatementTime = None; Total = None; Positions = positions }
        match Ledger.CommandHandlers.recordDepotHoldings berlin observation |> run with
        | Ok _ -> ()
        | Error message -> failtest message
    /// Legt eine Barbuchung im Kassenbuch an.
    let book (account: LedgerAccountId) (amount: decimal) (date: DateTime) : Entry =
        let added = cashEntryAdded account amount date
        Ledger.Persistence.appendAndApply [ added ] |> run
        apply None added
    let bankAccount (axis: BudgetAxis) =
        let account = { securities (newLedgerAccountId ()) axis with Name = $"be7st-{Guid.NewGuid()} Giro"; Kind = BankAccount }
        Ledger.Persistence.saveAccount account |> run
        account
    let openAccountFor (depotId: Guid) (isin: string) =
        match api.classifySecurity { DepotId = depotId; Isin = isin; Choice = ClassifyIntoNewAccount $"be7st-{Guid.NewGuid()} ETF" } |> run with
        | Ok { OpenedAccountId = Some id } -> id
        | other -> failtest $"kein Konto angelegt: {other}"
    let viewOf (account: LedgerAccountId) =
        let (LedgerAccountId id) = account
        match api.getDepotAccountView id |> run with
        | Ok view -> view
        | Error message -> failtest message

    // Geteilt: die In-Memory-DB (Kassenbuch, Depots, Depotbestand); Depots, Konten und Namen je Fall frisch, Beträge so
    // gewählt, dass keine Buchung eines anderen Falls als Kauf-Kandidat passt.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Depot-Ansicht: Endpoints" [
        test "Vermögen nimmt die Marke neu weg, Neues Konto legt ein Budget-Konto an, das mit seiner Position in Kontenliste und Lesesicht steht" {
            initialize ()
            let depot = setUp ()
            let (DepotId depotId) = depot.Id
            observe depot [ position isinA 10m 7654321.09m (Some 700000m); position isinB 4m 400m None ]
            let before = viewOf depot.CatchAllAccountId
            Expect.equal (before.Positions |> List.map (fun p -> p.Isin, p.IsNew)) [ isinA, true; isinB, true ] "beide neu im Auffangkonto"

            let wealth = api.classifySecurity { DepotId = depotId; Isin = isinB; Choice = ClassifyAsWealth } |> run
            Expect.equal wealth (Ok { OpenedAccountId = None }) "Vermögen"
            let name = $"be7st-{Guid.NewGuid()} ETF"
            let opened =
                match api.classifySecurity { DepotId = depotId; Isin = isinA.ToLowerInvariant(); Choice = ClassifyIntoNewAccount name } |> run with
                | Ok { OpenedAccountId = Some id } -> id
                | other -> failtest $"kein Konto angelegt: {other}"

            let accounts = api.getLedgerAccounts () |> run
            let listed = Expect.wantSome (accounts.Accounts |> List.tryFind (fun a -> a.Id = opened)) "in der Kontenliste"
            Expect.equal (listed.Name, listed.Kind, listed.OnBudget) (name, LedgerSecuritiesAccount, true) "Wertpapierkonto im Budget"

            let after = viewOf depot.CatchAllAccountId
            Expect.equal (after.Positions |> List.map (fun p -> p.Isin, p.IsNew)) [ isinB, false ] "im Auffangkonto bleibt das Vermögen ohne Marke"
            let budgetView = viewOf (LedgerAccountId opened)
            Expect.equal (budgetView.AccountId, budgetView.DepotId, budgetView.OnBudget) (opened, depotId, true) "Konto des Depots im Budget"
            Expect.equal (budgetView.Positions |> List.map (fun p -> p.Isin, p.IsNew, p.Cost)) [ isinA, false, Some (eur 7000000m) ] "ohne neuen Abruf im neuen Konto"
            Expect.equal
                (budgetView.UnassignedTrade |> Option.map (fun u -> u.QuantityDifference, u.BaseValuationDate, u.Candidate))
                (Some (10m, None, None))
                "nicht zugeordnet, noch nicht bewertet, ohne passende Buchung kein Kandidat"
        }

        test "Die Lesesicht nennt die eine passende Ausgabe auf einem Konto im Budget als Kauf-Kandidaten, nicht die gleiche außerhalb" {
            initialize ()
            let depot = setUp ()
            let (DepotId depotId) = depot.Id
            observe depot [ position isinA 10m 6543210.98m None ]
            let opened = openAccountFor depotId isinA
            let giro = bankAccount InBudget
            let purchase = book giro.Id -6543000m (DateTime(2026, 12, 15))
            // Gleich hohe Ausgabe auf einem Konto außerhalb des Budgets: zählt nicht, sonst gäbe es zwei Treffer.
            book (bankAccount OutsideBudget).Id -6543000m (DateTime(2026, 12, 15)) |> ignore
            let (EntryId entryId) = purchase.Id
            let (LedgerAccountId giroId) = giro.Id
            let view = viewOf (LedgerAccountId opened)
            Expect.equal
                (view.UnassignedTrade |> Option.bind (fun u -> u.Candidate))
                (Some { EntryId = entryId; AccountId = giroId })
                "Buchung und Konto des Kaufs"
        }

        test "Stand und Kurswert gegenüber dem Stand zählen eine gelöschte Buchung des Depot-Kontos nicht" {
            initialize ()
            let depot = setUp ()
            let (DepotId depotId) = depot.Id
            observe depot [ position isinA 10m 5432109.87m None ]
            let opened = openAccountFor depotId isinA
            let deleted = book (LedgerAccountId opened) -1234.56m (DateTime(2026, 12, 15))
            match Ledger.CommandHandlers.deleteEntry (romanAt (DateTime(2026, 12, 20, 11, 0, 0, DateTimeKind.Utc))) deleted.Id |> run with
            | Ok () -> ()
            | Error message -> failtest message
            let view = viewOf (LedgerAccountId opened)
            Expect.equal (view.Balance, view.MarketValueOverBalance) (eur 0m, Some (eur 5432109.87m)) "ohne die gelöschte Buchung"
        }

        test "Eine Ablehnung von Papier einordnen kommt als Liste aller Meldungen zurück" {
            initialize ()
            let depot = setUp ()
            let (DepotId depotId) = depot.Id
            let rejected = api.classifySecurity { DepotId = depotId; Isin = "XX0000000011"; Choice = ClassifyIntoNewAccount "  " } |> run
            Expect.equal
                rejected
                (Error [ Server.Validation.isinInvalidText; Server.Validation.securityAccountNameMissingText ])
                "ungültige ISIN und fehlender Name, gesammelt"
            let unknown = api.classifySecurity { DepotId = depotId; Isin = isinA; Choice = ClassifyAsWealth } |> run
            Expect.equal unknown (Error [ securityUnknownText ]) "Papier unbekannt"
        }

        test "Die Lesesicht lehnt ein unbekanntes Konto und ein Konto ohne Depot ab" {
            initialize ()
            Expect.equal (api.getDepotAccountView (Guid.NewGuid()) |> run) (Error Ledger.QueryHandlers.depotAccountUnknownText) "unbekannt"
            let (LedgerAccountId giroId) = (bankAccount InBudget).Id
            Expect.equal (api.getDepotAccountView giroId |> run) (Error Ledger.QueryHandlers.accountWithoutDepotText) "ohne Depot"
        }
    ]
