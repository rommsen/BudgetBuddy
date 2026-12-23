module Tests.LedgerWealthTests

// Vermögen, Server (ledger-xk67j, ADR 0117): die reine Rechnung je Stichtag (`Ledger.Wealth`), die Prüfung des
// Zeitraums, die Zahl der Abfragen und der Endpoint `getWealth` über `Server.Api.ledgerApi` gegen die geteilte
// In-Memory-DB. Alle ISINs, Namen und Beträge sind erfunden.

open System

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Depot
open Ledger.Wealth

let private isinA = "XX0000000010"
let private isinB = "XX0000000028"

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }
let private day (y: int) (m: int) (d: int) = DateTime(y, m, d)
let private month (y: int) (m: int) = DateTime(y, m, 1)

let private account (name: string) (kind: AccountKind) (axis: BudgetAxis) : LedgerAccount =
    { Id = newLedgerAccountId (); Name = name; Kind = kind; BudgetAxis = axis; Link = BbOwned; Closed = false }

let private position (isin: string) (value: decimal) (priced: DateTime) : HoldingPosition =
    { Isin = isin
      Wkn = None
      Name = $"Papier {isin}"
      Quantity = 10m
      Price = Some (PricePerUnit (eur (value / 10m)))
      PriceTime = Some (HeldAt priced)
      Value = Some (eur value)
      CostPrice = None }

let private holdings (d: DateTime) (positions: HoldingPosition list) : HoldingsOfDay =
    { Day = DateOnly.FromDateTime d; StatementTime = None; Positions = positions }

/// Ein Depot mit Auffangkonto und den Zuordnungen (ISIN, Konto, Status).
let private depotOf (catchAll: LedgerAccount) (assignments: (string * LedgerAccount * SecurityStatus) list) (days: HoldingsOfDay list) : DepotHistory =
    { State =
        { Depot = { Id = DepotId (Guid.NewGuid()); Bank = IngBank; DepotNumber = "0000"; Name = "Depot erfunden"; CatchAllAccountId = catchAll.Id }
          Assignments =
            assignments |> List.map (fun (isin, a, status) -> { Isin = isin; AccountId = a.Id; SecurityName = isin; Status = status }) }
      Holdings = days }

let private bookedAs (isTransfer: bool) (rows: (LedgerAccountId * DateTime * Money) list) : DatedAmount list =
    rows |> List.map (fun (account, day, amount) -> { DatedAmount.AccountId = account; DatedAmount.Day = day; DatedAmount.Amount = amount; DatedAmount.IsTransfer = isTransfer })
let private plain = bookedAs false
let private transfers = bookedAs true

let private noDepots accounts bookings : WealthInput = { Accounts = accounts; Bookings = plain bookings; Depots = [] }

let private today = day 2026 12 22

let private rowOf (a: LedgerAccount) (point: WealthPoint) : WealthAccount option =
    let (LedgerAccountId id) = a.Id
    point.Accounts |> List.tryFind (fun r -> r.AccountId = id)

let private standOf (a: LedgerAccount) (point: WealthPoint) : WealthStand option = rowOf a point |> Option.map (fun r -> r.Stand)
let private booked (amount: decimal) = Some (StandOf (eur amount, None))
let private priced (amount: decimal) (at: DateTime) = Some (StandOf (eur amount, Some (DepotTimeAt at)))

[<Tests>]
let keyDateTests =
    testList "Vermögen: Stichtage (rein)" [
        test "Vergangene Monate zählen bis zum letzten Tag, der laufende bis heute" {
            let yearly, dates = keyDates today (month 2026 2) (month 2026 12)
            Expect.isFalse yearly "je Monat"
            Expect.equal (List.head dates) { Day = day 2026 2 28; IsToday = false } "Monatsende"
            Expect.equal (List.last dates) { Day = today; IsToday = true } "heute"
            Expect.equal dates.Length 11 "ein Stichtag je Monat"
        }
        test "24 Monate stehen je Monat, 25 Monate je Jahresende mit heute" {
            let yearly, dates = keyDates today (month 2025 1) (month 2026 12)
            Expect.equal (yearly, dates.Length) (false, 24) "24 Monate"
            let yearly, dates = keyDates today (month 2024 12) (month 2026 12)
            Expect.isTrue yearly "25 Monate"
            Expect.equal (dates |> List.map (fun d -> d.Day, d.IsToday)) [ day 2024 12 31, false; day 2025 12 31, false; today, true ] "Jahresenden und heute"
        }
        test "Ein Zeitraum über 24 Monate, der nicht bis heute reicht, endet mit seinem letzten Jahresende" {
            let _, dates = keyDates today (month 2023 3) (month 2026 5)
            Expect.equal (dates |> List.map (fun d -> d.Day)) [ day 2023 12 31; day 2024 12 31; day 2025 12 31 ] "ohne heute"
        }
        test "Über 24 Monate steht der laufende Monat neben den Jahresenden, auch wenn er nicht Dezember ist" {
            let today = day 2026 5 15
            let yearly, dates = keyDates today (month 2024 1) (month 2026 5)
            Expect.isTrue yearly "29 Monate"
            Expect.equal (dates |> List.map (fun d -> d.Day, d.IsToday)) [ day 2024 12 31, false; day 2025 12 31, false; today, true ] "Jahresenden und heute"
        }
    ]

[<Tests>]
let calculationTests =
    testList "Vermögen: Stand je Konto und Summen (rein)" [
        test "Bank und Bar zählen ihre Buchungen bis zum Stichtag, eine Kreditkarte im Minus mindert die Summe" {
            let giro = account "Giro" BankAccount InBudget
            let cash = account "Bar" CashAccount InBudget
            let card = account "Karte" BankAccount InBudget
            let view =
                noDepots
                    [ giro; cash; card ]
                    [ giro.Id, day 2026 10 31, eur 100m
                      giro.Id, day 2026 11 1, eur 50m
                      cash.Id, day 2026 10 5, eur 20m
                      card.Id, day 2026 11 30, eur -400m
                      // Nach heute datiert: zählt heute noch nicht.
                      giro.Id, day 2026 12 23, eur 9999m ]
                |> wealthView today (month 2026 10) (month 2026 12)
            Expect.equal (view.Points |> List.map (fun p -> p.Month, p.IsToday)) [ "2026-10-01", false; "2026-11-01", false; "2026-12-01", true ] "Stichtage"
            Expect.equal (view.Points |> List.map (standOf giro)) [ booked 100m; booked 150m; booked 150m ] "Giro je Stichtag"
            Expect.equal (view.Points |> List.map (fun p -> p.Total.Amount)) [ 120m; -230m; -230m ] "Summe, im Minus"
            Expect.equal (view.Points |> List.map (fun p -> p.InBudget, p.Outside)) [ Some (eur 120m), None; Some (eur -230m), None; Some (eur -230m), None ] "ohne Konto außerhalb kein Betrag"
            Expect.equal view.FirstBookingMonth (Some "2026-10-01") "erste Buchung"
            Expect.isNone view.FirstHoldingsDay "kein Depot"
        }

        test "Ein Wertpapierkonto zählt den jüngsten Bestand bis zum Stichtag; fehlt ein Abruf im Monat, gilt der davor mit seinem Kurs" {
            let depot = account "Depot" SecuritiesAccount OutsideBudget
            let september, october, december = DateTime(2026, 9, 29, 17, 30, 0), DateTime(2026, 9, 30, 17, 30, 0), DateTime(2026, 12, 21, 17, 30, 0)
            let input =
                { Accounts = [ depot ]
                  // Die Bewertung ist eine Buchung: ab dem ersten Bestand zählt sie nicht zusätzlich.
                  Bookings = plain [ depot.Id, day 2026 9 30, eur 900m ]
                  Depots =
                    [ depotOf depot [ isinA, depot, Classified ]
                          [ holdings (day 2026 9 29) [ position isinA 1000m september ]
                            holdings (day 2026 9 30) [ position isinA 1010m october ]
                            holdings (day 2026 12 22) [ position isinA 1200m december ] ] ] }
            let view = wealthView today (month 2026 8) (month 2026 12) input
            Expect.equal
                (view.Points |> List.map (standOf depot))
                [ Some NoHoldingsYet; priced 1010m october; priced 1010m october; priced 1010m october; priced 1200m december ]
                "August ohne Bestand, Oktober und November mit dem Bestand vom September"
            Expect.equal (view.Points |> List.map (fun p -> p.Outside)) [ None; Some (eur 1010m); Some (eur 1010m); Some (eur 1010m); Some (eur 1200m) ] "außerhalb"
            Expect.equal view.FirstHoldingsDay (Some (day 2026 9 29)) "erster Tag mit Bestand"
        }

        test "Im Budget und außerhalb zählen getrennt nach der Budget-Achse, nicht nach der Art des Kontos" {
            let giro = account "Giro" BankAccount InBudget
            let etf = account "ETF" SecuritiesAccount InBudget
            let savings = account "Rücklage" BankAccount OutsideBudget
            let at = DateTime(2026, 12, 21, 17, 30, 0)
            let input =
                { Accounts = [ giro; etf; savings ]
                  Bookings = plain [ giro.Id, day 2026 12 1, eur 100m; savings.Id, day 2026 12 2, eur 30m ]
                  Depots = [ depotOf etf [ isinA, etf, Classified ] [ holdings (day 2026 12 21) [ position isinA 7m at ] ] ] }
            let point = wealthView today (month 2026 12) (month 2026 12) input |> fun v -> List.exactlyOne v.Points
            Expect.equal (point.InBudget, point.Outside) (Some (eur 107m), Some (eur 30m)) "Giro und ETF im Budget, Rücklage außerhalb"
            Expect.equal point.Total (eur 137m) "zusammen"
        }

        test "Der jüngste Kurs der Papiere gilt, ohne Kurszeit der Stichtag der Bank, ohne beides der Tag des Bestands" {
            let depot = account "Depot" SecuritiesAccount OutsideBudget
            let middle, youngest, oldest = DateTime(2026, 11, 27, 9, 0, 0), DateTime(2026, 11, 30, 17, 30, 0), DateTime(2026, 11, 20, 17, 30, 0)
            let standWith (statement: HoldingTime option) (positions: HoldingPosition list) =
                { Accounts = [ depot ]
                  Bookings = []
                  Depots =
                    [ depotOf depot [ isinA, depot, Classified ] [ { holdings (day 2026 11 30) positions with StatementTime = statement } ] ] }
                |> wealthView today (month 2026 11) (month 2026 11)
                |> fun v -> standOf depot (List.exactlyOne v.Points)
            let bankDay = Some (HeldOn (DateOnly(2026, 11, 28)))
            let unpriced = { position isinA 5m middle with PriceTime = None }
            Expect.equal (standWith bankDay [ position isinA 1m middle; position isinB 2m youngest; position "XX0000000036" 3m oldest ]) (priced 6m youngest) "der jüngste"
            Expect.equal (standWith bankDay [ unpriced ]) (Some (StandOf (eur 5m, Some (DepotTimeOn (day 2026 11 28))))) "Stichtag der Bank"
            Expect.equal (standWith None [ unpriced ]) (Some (StandOf (eur 5m, Some (DepotTimeOn (day 2026 11 30))))) "Tag des Bestands"
        }

        // Review zu ledger-xk67j: die Seite nannte als Depotbeginn einen Bestand, den die Stände überspringen.
        test "Der erste Tag mit Bestand ist der erste, der sich in Euro rechnen lässt" {
            let depot = account "Depot" SecuritiesAccount OutsideBudget
            let at = DateTime(2026, 10, 30, 17, 30, 0)
            let inDollar = { position isinA 300m at with Value = Some { Amount = 300m; Currency = "USD" } }
            let input =
                { Accounts = [ depot ]
                  Bookings = []
                  Depots =
                    [ depotOf depot [ isinA, depot, Classified ]
                          [ holdings (day 2026 9 30) [ inDollar ]
                            holdings (day 2026 10 30) [ position isinA 280m at ] ] ] }
            let view = wealthView today (month 2026 9) (month 2026 10) input
            Expect.equal (view.Points |> List.map (standOf depot)) [ Some NoHoldingsYet; priced 280m at ] "im September noch kein Stand"
            Expect.equal view.FirstHoldingsDay (Some (day 2026 10 30)) "derselbe Beginn"
        }

        test "Bei zwei Depots gilt der frühere erste Bestand, ein leerer Bestand davor zählt nicht" {
            let late = account "Depot spät" SecuritiesAccount OutsideBudget
            let early = account "Depot früh" SecuritiesAccount OutsideBudget
            let at = DateTime(2026, 11, 3, 17, 30, 0)
            let input =
                { Accounts = [ late; early ]
                  Bookings = []
                  Depots =
                    [ depotOf late [ isinA, late, Classified ] [ holdings (day 2026 11 3) [ position isinA 10m at ] ]
                      depotOf early [ isinB, early, Classified ]
                          [ holdings (day 2026 9 1) []
                            holdings (day 2026 10 5) [ position isinB 20m at ] ] ] }
            let view = wealthView today (month 2026 9) (month 2026 11) input
            Expect.equal view.FirstHoldingsDay (Some (day 2026 10 5)) "das frühere Depot, ab seinem ersten Papier"
        }

        test "Vor seinem ersten Bestand zählt ein Wertpapierkonto seine Buchungen, bei Summe 0 hat es noch keinen Bestand" {
            let giro = account "Giro" BankAccount InBudget
            let etf = account "ETF" SecuritiesAccount InBudget
            let depot = account "Depot" SecuritiesAccount OutsideBudget
            let at = DateTime(2026, 12, 21, 17, 30, 0)
            // Das Depot hat schon ab Oktober Bestände, der ETF kommt erst im Dezember dazu.
            let input =
                { Accounts = [ giro; etf; depot ]
                  Bookings = plain [ giro.Id, day 2026 10 1, eur 1000m; giro.Id, day 2026 11 10, eur -600m; etf.Id, day 2026 11 10, eur 600m ]
                  Depots =
                    [ depotOf depot [ isinA, depot, Classified; isinB, etf, Classified ]
                          [ holdings (day 2026 10 20) [ position isinA 50m at ]
                            holdings (day 2026 12 21) [ position isinA 60m at; position isinB 610m at ] ] ] }
            let view = wealthView today (month 2026 10) (month 2026 12) input
            Expect.equal (view.Points |> List.map (standOf etf)) [ Some NoHoldingsYet; booked 600m; priced 610m at ] "erst nichts, dann der Übertrag, dann der Bestand"
            Expect.equal (view.Points |> List.map (fun p -> p.Total.Amount)) [ 1050m; 1050m; 1070m ] "beim Kauf verschwindet kein Geld"
        }

        // Entscheidung Roman 2026-12-22: ohne die Überträge fehlten die 600 € Ende November in der Summe, dauerhaft.
        test "Ein Übertrag nach dem jüngsten Bestand zählt mit, bis der nächste Bestand ihn enthält" {
            let giro = account "Giro" BankAccount InBudget
            let etf = account "ETF" SecuritiesAccount InBudget
            let old, renewed = DateTime(2026, 11, 27, 17, 30, 0), DateTime(2026, 12, 2, 17, 30, 0)
            let input =
                { Accounts = [ giro; etf ]
                  Bookings =
                    plain [ giro.Id, day 2026 10 1, eur 5000m; giro.Id, day 2026 11 1, eur -5000m ]
                    @ transfers [ giro.Id, day 2026 11 29, eur -600m; etf.Id, day 2026 11 29, eur 600m ]
                  Depots =
                    [ depotOf etf [ isinA, etf, Classified ]
                          [ holdings (day 2026 11 27) [ position isinA 1000m old ]
                            holdings (day 2026 12 2) [ position isinA 1600m renewed ] ] ] }
            let view = wealthView today (month 2026 11) (month 2026 12) input
            Expect.equal (view.Points |> List.map (standOf giro)) [ booked -600m; booked -600m ] "Giro"
            Expect.equal (view.Points |> List.map (standOf etf)) [ priced 1600m old; priced 1600m renewed ] "im November mit dem Übertrag zum alten Kurs, im Dezember nur der Bestand"
            Expect.equal (view.Points |> List.map (fun p -> p.Total.Amount)) [ 1000m; 1000m ] "die Summe bleibt"
        }

        test "Nach dem Bestand zählt ein Verkauf als Übertrag hinaus, eine Bewertung, andere Buchungen und spätere Überträge nicht" {
            let depot = account "Depot" SecuritiesAccount OutsideBudget
            let at = DateTime(2026, 11, 27, 17, 30, 0)
            let standWith bookings =
                { Accounts = [ depot ]
                  Bookings = bookings
                  Depots = [ depotOf depot [ isinA, depot, Classified ] [ holdings (day 2026 11 27) [ position isinA 1000m at ] ] ] }
                |> wealthView today (month 2026 11) (month 2026 11)
                |> fun v -> standOf depot (List.exactlyOne v.Points)
            Expect.equal (standWith (transfers [ depot.Id, day 2026 11 28, eur -250m ])) (priced 750m at) "Verkauf"
            Expect.equal (standWith (transfers [ depot.Id, day 2026 11 30, eur 40m ])) (priced 1040m at) "am Stichtag selbst"
            Expect.equal (standWith (transfers [ depot.Id, day 2026 11 27, eur 600m ])) (priced 1000m at) "am Tag des Bestands steckt er schon darin"
            Expect.equal (standWith (transfers [ depot.Id, day 2026 12 1, eur 600m ])) (priced 1000m at) "nach dem Stichtag"
            Expect.equal (standWith (plain [ depot.Id, day 2026 11 29, eur 900m ])) (priced 1000m at) "Bewertung oder andere Buchung"
        }

        test "Ein Papier mit der Marke neu zählt im Auffangkonto mit, nach dem Verkauf aller Papiere ist der Stand 0" {
            let depot = account "Depot" SecuritiesAccount OutsideBudget
            let at = DateTime(2026, 11, 30, 17, 30, 0)
            let input =
                { Accounts = [ depot ]
                  Bookings = plain [ depot.Id, day 2026 11 30, eur 700m ]
                  Depots =
                    [ depotOf depot [ isinA, depot, Classified; isinB, depot, Unclassified ]
                          [ holdings (day 2026 11 30) [ position isinA 700m at; position isinB 80m at ]
                            holdings (day 2026 12 10) [] ] ] }
            let view = wealthView today (month 2026 11) (month 2026 12) input
            Expect.equal (view.Points |> List.map (standOf depot)) [ priced 780m at; Some (StandOf (eur 0m, Some (DepotTimeOn (day 2026 12 10)))) ] "mit dem neuen Papier, danach 0"
        }

        test "Ein Bestand mit einer Position ohne Wert zählt nicht, es gilt der davor" {
            let depot = account "Depot" SecuritiesAccount OutsideBudget
            let at = DateTime(2026, 11, 27, 17, 30, 0)
            let input =
                { Accounts = [ depot ]
                  Bookings = []
                  Depots =
                    [ depotOf depot [ isinA, depot, Classified ]
                          [ holdings (day 2026 11 27) [ position isinA 500m at ]
                            holdings (day 2026 11 30) [ { position isinA 0m at with Value = None } ] ] ] }
            let view = wealthView today (month 2026 11) (month 2026 11) input
            Expect.equal (view.Points |> List.map (standOf depot)) [ priced 500m at ] "der Bestand vom 27."
        }

        test "Ein Bestand mit einer Position in fremder Währung zählt nicht, es gilt der davor" {
            let depot = account "Depot" SecuritiesAccount OutsideBudget
            let at = DateTime(2026, 11, 27, 17, 30, 0)
            let inDollar = { position isinB 300m at with Value = Some { Amount = 300m; Currency = "USD" } }
            let input =
                { Accounts = [ depot ]
                  Bookings = []
                  Depots =
                    [ depotOf depot [ isinA, depot, Classified; isinB, depot, Classified ]
                          [ holdings (day 2026 11 27) [ position isinA 500m at ]
                            holdings (day 2026 11 30) [ position isinA 520m at; inDollar ] ] ] }
            let view = wealthView today (month 2026 11) (month 2026 11) input
            Expect.equal (view.Points |> List.map (standOf depot)) [ priced 500m at ] "der Bestand vom 27., Dollar zählen nie als Euro"
        }

        test "Ein Konto ohne Zeile zählt im Budget und steht ohne Namen da, solange sein Stand nicht 0 ist" {
            let giro = account "Giro" BankAccount InBudget
            let unknown = newLedgerAccountId ()
            let (LedgerAccountId unknownId) = unknown
            let view =
                noDepots [ giro ] [ giro.Id, day 2026 10 1, eur 10m; unknown, day 2026 10 2, eur 5m; unknown, day 2026 11 2, eur -5m ]
                |> wealthView today (month 2026 10) (month 2026 11)
            Expect.equal (view.Points |> List.map (fun p -> p.InBudget)) [ Some (eur 15m); Some (eur 10m) ] "im Budget"
            let rows = view.Points |> List.map (fun p -> p.Accounts |> List.filter (fun a -> a.AccountId = unknownId) |> List.map (fun a -> a.Name, a.OnBudget))
            Expect.equal rows [ [ None, true ]; [] ] "eigene Zeile, bei 0 keine"
            Expect.isTrue view.HasAccounts "es gibt Konten"
        }

        test "Ein geschlossenes Konto steht nur an Stichtagen mit Stand ungleich 0" {
            let closed = { account "Altes Konto" BankAccount InBudget with Closed = true }
            let opened = account "Leeres Konto" BankAccount InBudget
            let view =
                noDepots [ closed; opened ] [ closed.Id, day 2026 10 1, eur 30m; closed.Id, day 2026 11 15, eur -30m ]
                |> wealthView today (month 2026 9) (month 2026 11)
            Expect.equal (view.Points |> List.map (standOf closed)) [ None; booked 30m; None ] "nur im Oktober"
            Expect.equal (view.Points |> List.map (standOf opened)) [ booked 0m; booked 0m; booked 0m ] "ein offenes Konto steht auch mit 0"
        }

        test "Ohne Konto ist die Sicht leer" {
            let view = noDepots [] [] |> wealthView today (month 2026 11) (month 2026 12)
            Expect.isFalse view.HasAccounts "kein Konto"
        }
    ]

[<Tests>]
let queryTests =
    let validate first last = Server.Validation.validateWealthQuery (DateOnly(2026, 12, 22)) { FirstMonth = first; LastMonth = last }
    testList "Vermögen: Zeitraum an der Grenze" [
        test "Der laufende Monat und 120 Monate gehen, von nach bis, Zukunft und unlesbare Monate nicht" {
            Expect.equal (validate "2026-12-01" "2026-12-01") (Ok (month 2026 12, month 2026 12)) "ein Monat"
            Expect.isOk (validate "2017-01-01" "2026-12-01") "120 Monate"
            Expect.isError (validate "2016-12-01" "2026-12-01") "121 Monate"
            Expect.equal (validate "2026-03-01" "2026-02-01") (Error [ "Der erste Monat 2026-03-01 liegt nach dem letzten 2026-02-01." ]) "von nach bis"
            Expect.equal (validate "2026-12-01" "2027-01-01") (Error [ "Der letzte Monat 2027-01-01 liegt in der Zukunft." ]) "Zukunft"
            match validate "kein-monat" "2027-01-01" with
            | Error errors -> Expect.equal errors.Length 2 "beide Fehler zugleich"
            | Ok _ -> failtest "ungültig"
        }
    ]

let private run (work: Async<'a>) = Async.RunSynchronously work

[<Tests>]
let endpointTests =
    // Als Closure geschrieben: der Wächter infra-sdad8 erkennt eine DB-Initialisierung nur in `fun () ->`.
    let initialize = fun () ->
        Ledger.Persistence.initializeLedgerSchema ()
        global.Persistence.initializeDatabase ()
    let berlin = TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin"

    let bankAccount () =
        let a = { account $"xk67j-{Guid.NewGuid()} Giro" BankAccount InBudget with Closed = false }
        Ledger.Persistence.saveAccount a |> run
        a
    let book (a: LedgerAccount) (amount: decimal) (date: DateTime) =
        Ledger.Persistence.appendAndApply
            [ { EntryId = newEntryId ()
                OccurredAt = DateTime.SpecifyKind(date, DateTimeKind.Utc)
                Actor = romanInBb
                Body =
                  CashExpenseAdded
                      { AccountId = a.Id; Date = date; Amount = eur amount; Payee = Some "Erfunden"; Memo = None
                        Category = None; Cleared = Cleared; Approved = true; ImportId = None } } ]
        |> run
    let setUpDepot () =
        match Ledger.CommandHandlers.setUpDepot { Bank = IngBank; DepotNumber = $"{Guid.NewGuid():N}"; Name = $"xk67j-{Guid.NewGuid()} Depot" } |> run with
        | Ok depot -> depot
        | Error errors -> failtest $"Depot nicht eingerichtet: {errors}"
    let observe (depot: Depot) (at: DateTime) (value: decimal) =
        let observation =
            { DepotId = depot.Id; ObservedAt = DateTime.SpecifyKind(at, DateTimeKind.Utc); StatementTime = None; Total = None; Positions = [ position isinA value at ] }
        match Ledger.CommandHandlers.recordDepotHoldings berlin observation |> run with
        | Ok _ -> ()
        | Error message -> failtest message

    // Geteilt: die In-Memory-DB (Kassenbuch, Depots, Depotbestand); Konten und Depots je Fall frisch.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Vermögen: Endpoint und Abfragen" [
        test "Geladen werden die Buchungen bis heute, und der Stichtag der Bank kommt am Stand an" {
            let giro = account "Giro" BankAccount InBudget
            let depotAccount = account "Depot" SecuritiesAccount OutsideBudget
            let history = depotOf depotAccount [ isinA, depotAccount, Classified ] []
            let bookings = plain [ giro.Id, day 2026 12 1, eur 100m; giro.Id, day 2026 12 22, eur 20m; giro.Id, day 2026 12 23, eur 3m ]
            let asked = ref []
            let port : Ledger.QueryHandlers.WealthPort =
                { LoadAccounts = fun () -> async.Return [ giro; depotAccount ]
                  LoadBookingsUntil =
                    fun until ->
                        asked.Value <- until :: asked.Value
                        async.Return (bookings |> List.filter (fun b -> b.Day <= until))
                  LoadDepots = fun () -> async.Return [ history.State.Depot ]
                  LoadDepotState = fun _ -> async.Return (Some history.State)
                  LoadDepotSnapshots =
                    fun id ->
                        async.Return
                            [ { Day = DateOnly(2026, 12, 21)
                                Observation =
                                  { DepotId = id
                                    ObservedAt = DateTime(2026, 12, 21, 18, 0, 0, DateTimeKind.Utc)
                                    StatementTime = Some (HeldAt (DateTime(2026, 12, 18, 20, 0, 0)))
                                    Total = None
                                    Positions = [ { position isinA 50m today with PriceTime = None } ] } } ] }
            let view = Ledger.QueryHandlers.getWealthWith port (DateOnly.FromDateTime today) (month 2026 12) (month 2026 12) |> run
            let point = List.exactlyOne view.Points
            Expect.equal asked.Value [ today ] "eine Abfrage bis heute"
            Expect.equal (standOf giro point) (booked 120m) "mit der Buchung von heute"
            Expect.equal (standOf depotAccount point) (priced 50m (DateTime(2026, 12, 18, 20, 0, 0))) "Stichtag der Bank"
        }

        test "Der Endpoint liefert Konten aus Buchungen und ein Depot aus seinem Bestand" {
            initialize ()
            let giro = bankAccount ()
            let depot = setUpDepot ()
            let today = Ledger.Bot.Domain.berlinDayOf berlin DateTime.UtcNow
            let lastMonth = month today.Year today.Month |> fun m -> m.AddMonths -1
            book giro 123.45m (lastMonth.AddDays 3.0)
            let observedAt = lastMonth.AddDays(5.0).AddHours 12.0
            observe depot observedAt 800m
            let query = { FirstMonth = lastMonth.ToString "yyyy-MM-dd"; LastMonth = (lastMonth.AddMonths 1).ToString "yyyy-MM-dd" }
            match (Server.Api.ledgerApi asRoman).getWealth query |> run with
            | Error message -> failtest message
            | Ok view ->
                Expect.equal (view.Points |> List.map (fun p -> p.IsToday)) [ false; true ] "Monatsende und heute"
                Expect.equal (view.Points |> List.map (standOf giro)) [ booked 123.45m; booked 123.45m ] "Giro"
                let catchAll = { giro with Id = depot.CatchAllAccountId }
                Expect.equal (view.Points |> List.map (standOf catchAll)) [ priced 800m observedAt; priced 800m observedAt ] "Depot aus dem Bestand, mit dem Papier „neu“"
                Expect.equal (view.Points |> List.map (rowOf catchAll >> Option.map (fun r -> r.OnBudget))) [ Some false; Some false ] "außerhalb"
        }

        // Der Ladeweg zu den Überträgen nach dem Bestand: welche Buchung ein Übertrag ist, liest die eine Abfrage mit.
        test "Der Endpoint zählt einen Übertrag nach dem Bestand, einen gelöschten Übertrag und eine Bewertung nicht" {
            initialize ()
            let depot = setUpDepot ()
            let today = Ledger.Bot.Domain.berlinDayOf berlin DateTime.UtcNow
            let lastMonth = month today.Year today.Month |> fun m -> m.AddMonths -1
            let append entryId body =
                Ledger.Persistence.appendAndApply [ { EntryId = entryId; OccurredAt = DateTime.UtcNow; Actor = romanInBb; Body = body } ] |> run
            let transferInto (amount: decimal) =
                let id = newEntryId ()
                append id (TransferCounterpartAddedInBb
                    { AccountId = depot.CatchAllAccountId; PartnerEntryId = newEntryId (); PartnerAccountId = Some (newLedgerAccountId ())
                      PartnerAccountName = "Giro erfunden"; Date = lastMonth.AddDays 10.0; Amount = eur amount; Payee = None; Memo = None
                      Cleared = Cleared; Approved = true })
                id
            let observedAt = lastMonth.AddDays(5.0).AddHours 12.0
            observe depot observedAt 800m
            transferInto 600m |> ignore
            let deleted = transferInto 70m
            append deleted (TransferCounterpartRemovedInBb
                { PartnerEntryId = newEntryId (); Reason = PartnerDeleted; Amount = eur 70m; Date = lastMonth.AddDays 10.0 })
            append (newEntryId ()) (ValuationRecorded
                { AccountId = depot.CatchAllAccountId; Date = lastMonth.AddDays 11.0; Amount = eur 9m; Category = None; MarketValue = eur 809m
                  BalanceBefore = eur 800m; Balancing = Full; PricedAt = lastMonth.AddDays 11.0; ObservedAt = lastMonth.AddDays 11.0
                  StatementTime = None; Positions = [] })
            let query = { FirstMonth = lastMonth.ToString "yyyy-MM-dd"; LastMonth = lastMonth.ToString "yyyy-MM-dd" }
            match (Server.Api.ledgerApi asRoman).getWealth query |> run with
            | Error message -> failtest message
            | Ok view ->
                let catchAll = { account "Depot" SecuritiesAccount OutsideBudget with Id = depot.CatchAllAccountId }
                Expect.equal (standOf catchAll (List.exactlyOne view.Points)) (priced 1400m observedAt) "800 aus dem Bestand und 600 aus dem Übertrag"
        }

        // Kein N+1: jede Quelle ist eine feste Zahl von Abfragen (`Persistence`), gezählt werden ihre Aufrufe.
        test "Die Zahl der Abfragen hängt nicht an Monaten oder Konten, nur an den Depots" {
            initialize ()
            let depot = setUpDepot ()
            let calls = ref 0
            let counted (load: 'a -> Async<'b>) (arg: 'a) =
                calls.Value <- calls.Value + 1
                load arg
            let live = Ledger.QueryHandlers.liveWealthPort
            // Nur die Depots dieses Falls: andere Tests legen eigene an.
            let port (depots: Depot list) : Ledger.QueryHandlers.WealthPort =
                { LoadAccounts = counted live.LoadAccounts
                  LoadBookingsUntil = counted live.LoadBookingsUntil
                  LoadDepots = counted (fun () -> async.Return depots)
                  LoadDepotState = counted live.LoadDepotState
                  LoadDepotSnapshots = counted live.LoadDepotSnapshots }
            let callsFor depots first =
                calls.Value <- 0
                Ledger.QueryHandlers.getWealthWith (port depots) (DateOnly.FromDateTime today) first (month 2026 12) |> run |> ignore
                calls.Value
            let oneMonth = callsFor [ depot ] (month 2026 12)
            for n in 1 .. 5 do
                book (bankAccount ()) (decimal n) (day 2026 3 n)
            observe depot (DateTime(2026, 11, 3, 12, 0, 0)) 10m
            observe depot (DateTime(2026, 12, 3, 12, 0, 0)) 11m
            Expect.equal (callsFor [ depot ] (month 2025 1)) oneMonth "24 Monate, fünf Konten und zwei Bestände mehr"
            Expect.equal (callsFor [ depot ] (month 2017 1)) oneMonth "120 Monate"
            Expect.equal (callsFor [ depot; setUpDepot () ] (month 2026 12)) (oneMonth + 2) "je Depot Zuordnung und Bestände"
        }
    ]
