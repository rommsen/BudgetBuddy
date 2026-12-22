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

let private noDepots accounts bookings : WealthInput = { Accounts = accounts; Bookings = bookings; Depots = [] }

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
                  Bookings = [ depot.Id, day 2026 9 30, eur 900m ]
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

        test "Vor seinem ersten Bestand zählt ein Wertpapierkonto seine Buchungen, bei Summe 0 hat es noch keinen Bestand" {
            let giro = account "Giro" BankAccount InBudget
            let etf = account "ETF" SecuritiesAccount InBudget
            let depot = account "Depot" SecuritiesAccount OutsideBudget
            let at = DateTime(2026, 12, 21, 17, 30, 0)
            // Das Depot hat schon ab Oktober Bestände, der ETF kommt erst im Dezember dazu.
            let input =
                { Accounts = [ giro; etf; depot ]
                  Bookings = [ giro.Id, day 2026 10 1, eur 1000m; giro.Id, day 2026 11 10, eur -600m; etf.Id, day 2026 11 10, eur 600m ]
                  Depots =
                    [ depotOf depot [ isinA, depot, Classified; isinB, etf, Classified ]
                          [ holdings (day 2026 10 20) [ position isinA 50m at ]
                            holdings (day 2026 12 21) [ position isinA 60m at; position isinB 610m at ] ] ] }
            let view = wealthView today (month 2026 10) (month 2026 12) input
            Expect.equal (view.Points |> List.map (standOf etf)) [ Some NoHoldingsYet; booked 600m; priced 610m at ] "erst nichts, dann der Übertrag, dann der Bestand"
            Expect.equal (view.Points |> List.map (fun p -> p.Total.Amount)) [ 1050m; 1050m; 1070m ] "beim Kauf verschwindet kein Geld"
        }

        test "Ein Papier mit der Marke neu zählt im Auffangkonto mit, nach dem Verkauf aller Papiere ist der Stand 0" {
            let depot = account "Depot" SecuritiesAccount OutsideBudget
            let at = DateTime(2026, 11, 30, 17, 30, 0)
            let input =
                { Accounts = [ depot ]
                  Bookings = [ depot.Id, day 2026 11 30, eur 700m ]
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
                Actor = UserInBb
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
            match Server.Api.ledgerApi.getWealth query |> run with
            | Error message -> failtest message
            | Ok view ->
                Expect.equal (view.Points |> List.map (fun p -> p.IsToday)) [ false; true ] "Monatsende und heute"
                Expect.equal (view.Points |> List.map (standOf giro)) [ booked 123.45m; booked 123.45m ] "Giro"
                let catchAll = { giro with Id = depot.CatchAllAccountId }
                Expect.equal (view.Points |> List.map (standOf catchAll)) [ priced 800m observedAt; priced 800m observedAt ] "Depot aus dem Bestand, mit dem Papier „neu“"
                Expect.equal (view.Points |> List.map (rowOf catchAll >> Option.map (fun r -> r.OnBudget))) [ Some false; Some false ] "außerhalb"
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
