module Tests.LedgerDepotHoldingsTests

// „Depotbestand beobachten“ (banking-import-rrvwj, ADR 0117 Punkt 4): die reinen Regeln in `Ledger.Depot` (Tag nach
// Europe/Berlin, Bankstand je Konto) und der Befehl `Ledger.CommandHandlers.recordDepotHoldings` gegen die geteilte
// In-Memory-DB. Alle ISINs, Depotnummern, Stückzahlen und Werte sind erfunden.

open System

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Depot

let private berlin = TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin"

// Erfundene ISINs mit gültiger Prüfziffer und dem Länderkürzel XX (wie in `fints-sidecar/contract/holdings-ok.json`).
let private isinA = "XX0000000010"
let private isinB = "XX0000000028"
let private isinC = "XX0000000036"

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

let private position (isin: string) (value: decimal option) : HoldingPosition =
    { Isin = isin
      Wkn = Some "TEST01"
      Name = $"Papier {isin}"
      Quantity = 2.5m
      Price = Some (PricePerUnit (eur 10m))
      PriceTime = Some (HeldAt (DateTime(2026, 12, 18, 17, 30, 0)))
      Value = value |> Option.map eur
      CostPrice = Some (eur 9.5m) }

let private utc (y: int) (m: int) (d: int) (h: int) (min: int) = DateTime(y, m, d, h, min, 0, DateTimeKind.Utc)

// ============================================
// Rein
// ============================================

[<Tests>]
let pureTests =
    let catchAll = newLedgerAccountId ()
    let budget = newLedgerAccountId ()
    let state =
        { Depot = { Id = DepotId (Guid.NewGuid()); Bank = IngBank; DepotNumber = "123456"; Name = "Depot erfunden"; CatchAllAccountId = catchAll }
          Assignments =
            [ { Isin = isinA; AccountId = budget; SecurityName = "A"; Status = Classified }
              { Isin = isinB; AccountId = catchAll; SecurityName = "B"; Status = Unclassified } ] }
    testList "Depotbestand (rein)" [
        test "Der Tag des Bestands ist der Berliner Kalendertag des Abrufs, auch kurz nach Mitternacht" {
            Expect.equal (depotDayOf berlin (utc 2026 12 18 22 50)) (DateOnly(2026, 12, 18)) "23:50 in Berlin"
            Expect.equal (depotDayOf berlin (utc 2026 12 18 23 10)) (DateOnly(2026, 12, 19)) "00:10 in Berlin"
            Expect.equal (depotDayOf berlin (utc 2026 7 1 22 30)) (DateOnly(2026, 7, 2)) "Sommerzeit: 00:30 in Berlin"
        }
        test "Ein Zeitpunkt der Bank gilt in Berliner Zeit, nur der Tag ab Mitternacht" {
            Expect.equal (holdingTimeToUtc berlin (HeldAt (DateTime(2026, 12, 18, 12, 0, 0)))) (utc 2026 12 18 11 0) "Winterzeit"
            Expect.equal (holdingTimeToUtc berlin (HeldOn (DateOnly(2026, 7, 1)))) (utc 2026 6 30 22 0) "Sommerzeit, nur der Tag"
        }
        // Bug aus dem Review zu banking-import-rrvwj: eine Ortszeit in der Lücke der Zeitumstellung warf eine
        // `ArgumentException`, der Tagesbestand ging verloren.
        test "Eine Ortszeit in der Lücke der Zeitumstellung im März gilt eine Stunde später" {
            Expect.equal (holdingTimeToUtc berlin (HeldAt (DateTime(2027, 3, 28, 2, 30, 0)))) (utc 2027 3 28 1 30) "02:30 gibt es nicht, 03:30 Sommerzeit"
            Expect.equal (holdingTimeToUtc berlin (HeldAt (DateTime(2027, 3, 28, 3, 0, 0)))) (utc 2027 3 28 1 0) "03:00 Sommerzeit bleibt"
        }
        test "Der Bankstand je Konto ist die Summe der Positionswerte seiner ISINs, eine unzugeordnete zählt zum Auffangkonto" {
            let balances = depotAccountBalances "EUR" state [ position isinA (Some 100m); position isinB (Some 30m); position isinC (Some 20.5m) ]
            Expect.equal balances [ { AccountId = catchAll; Balance = Some (eur 50.5m) }; { AccountId = budget; Balance = Some (eur 100m) } ] "je Konto"
        }
        test "Ein Konto des Depots ohne Position bekommt 0" {
            let balances = depotAccountBalances "EUR" state [ position isinB (Some 30m) ]
            Expect.equal balances [ { AccountId = catchAll; Balance = Some (eur 30m) }; { AccountId = budget; Balance = Some (eur 0m) } ] "Budget-Konto 0"
        }
        test "Trägt eine Position keinen Wert oder weicht die Währung ab, bekommt ihr Konto keinen Bankstand" {
            let usd = { position isinB (Some 1m) with Value = Some { Amount = 1m; Currency = "USD" } }
            let balances = depotAccountBalances "EUR" state [ position isinA None; position isinB (Some 30m); usd ]
            Expect.equal balances [ { AccountId = catchAll; Balance = None }; { AccountId = budget; Balance = None } ] "kein Bankstand"
        }
        test "Sind alle Positionen eines Kontos in Fremdwährung, ist sein Bankstand in dieser Währung" {
            let inUsd isin amount = { position isin (Some amount) with Value = Some { Amount = amount; Currency = "USD" } }
            let balances = depotAccountBalances "EUR" state [ position isinA (Some 100m); inUsd isinB 30m; inUsd isinC 12.5m ]
            Expect.equal balances
                [ { AccountId = catchAll; Balance = Some { Amount = 42.5m; Currency = "USD" } }; { AccountId = budget; Balance = Some (eur 100m) } ]
                "Auffangkonto in USD"
        }
    ]

// ============================================
// Befehl gegen die In-Memory-DB
// ============================================

[<Tests>]
let commandTests =
    let testCase name body =
        testCase name (fun () ->
            Ledger.Persistence.initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            body ())

    let run (work: Async<'a>) = Async.RunSynchronously work
    let record = Ledger.CommandHandlers.recordDepotHoldings berlin
    let setUp () =
        let prefix = $"rrvwj-{Guid.NewGuid()}"
        match Ledger.CommandHandlers.setUpDepot { Bank = IngBank; DepotNumber = $"{Guid.NewGuid():N}"; Name = $"{prefix} Depot" } |> run with
        | Ok depot -> prefix, depot
        | Error errors -> failtest $"Depot nicht eingerichtet: {errors}"
    let observation (depot: Depot) (at: DateTime) (positions: HoldingPosition list) : DepotHoldingsObservation =
        { DepotId = depot.Id
          ObservedAt = at
          StatementTime = Some (HeldAt (DateTime(2026, 12, 18, 12, 0, 0)))
          Total = Some (eur 999m)
          Positions = positions }
    let bankBalanceOf account = Ledger.Persistence.loadBankBalances () |> run |> Map.tryFind account
    let budgetAccountFor (prefix: string) (depot: Depot) (isin: string) =
        record (observation depot (utc 2026 12 18 8 0) [ position isin None ]) |> run |> ignore
        match Ledger.CommandHandlers.classifySecurity { DepotId = depot.Id; Isin = isin; Choice = OpenBudgetAccount $"{prefix} Budget" } |> run with
        | Ok { OpenedAccount = Some account } -> account.Id
        | other -> failtest $"Budget-Konto nicht angelegt: {other}"

    // banking-import-rrvwj. Geteilt: die In-Memory-DB (Kassenbuch, Depots, Depotbestand, Bankstand); Depots je Fall frisch.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Depotbestand beobachten: Befehl" [
        testCase "Bestand gespeichert, unbekannte ISIN im Auffangkonto mit Marke „neu“, Bankstand je Konto mit dem Stichtag" <| fun () ->
            let prefix, depot = setUp ()
            let budget = budgetAccountFor prefix depot isinA
            let positions = [ position isinA (Some 100m); { position isinB (Some 40m) with Price = Some (PriceInPercent 99.5m); PriceTime = Some (HeldOn (DateOnly(2026, 12, 17))); Wkn = None; CostPrice = None } ]
            let observed = observation depot (utc 2026 12 18 16 0) positions
            match record observed |> run with
            | Ok recorded ->
                Expect.equal (recorded.NewSecurities |> List.map (fun a -> a.Isin, a.AccountId, a.Status)) [ isinB, depot.CatchAllAccountId, Unclassified ] "neu im Auffangkonto"
            | Error message -> failtest message
            let state = Expect.wantSome (Ledger.Persistence.loadDepotState depot.Id |> run) "Depot"
            Expect.contains state.Assignments { Isin = isinB; AccountId = depot.CatchAllAccountId; SecurityName = $"Papier {isinB}"; Status = Unclassified } "Zuordnung mit Marke „neu“"
            let stored = Ledger.Persistence.loadDepotSnapshots depot.Id |> run
            Expect.equal stored [ { Day = DateOnly(2026, 12, 18); Observation = observed } ] "Bestand wie übergeben"
            let stichtag = utc 2026 12 18 11 0
            Expect.equal (bankBalanceOf budget) (Some { Amount = eur 100m; ObservedAt = stichtag }) "Budget-Konto: Summe seiner Positionen"
            Expect.equal (bankBalanceOf depot.CatchAllAccountId) (Some { Amount = eur 40m; ObservedAt = stichtag }) "das neue Papier zählt zum Auffangkonto"
            Expect.isEmpty (Ledger.Persistence.loadEntriesForAccount depot.CatchAllAccountId |> run) "keine Buchung im Auffangkonto"
            Expect.isEmpty (Ledger.Persistence.loadEntriesForAccount budget |> run) "keine Buchung im Budget-Konto"

        testCase "Ein Konto des Depots ohne Position im Bestand bekommt Bankstand 0" <| fun () ->
            let prefix, depot = setUp ()
            let budget = budgetAccountFor prefix depot isinA
            record (observation depot (utc 2026 12 18 16 0) [ position isinB (Some 40m) ]) |> run |> ignore
            Expect.equal (bankBalanceOf budget |> Option.map (fun b -> b.Amount)) (Some (eur 0m)) "Budget-Konto 0"
            Expect.equal (bankBalanceOf depot.CatchAllAccountId |> Option.map (fun b -> b.Amount)) (Some (eur 40m)) "Auffangkonto"

        testCase "Ein zweiter Lauf am selben Tag ersetzt den Tagesbestand, ein Lauf am nächsten Tag legt einen zweiten an" <| fun () ->
            let _, depot = setUp ()
            record (observation depot (utc 2026 12 18 8 0) [ position isinA (Some 100m); position isinB (Some 40m) ]) |> run |> ignore
            let later = observation depot (utc 2026 12 18 16 0) [ position isinA (Some 110m) ]
            record later |> run |> ignore
            Expect.equal (Ledger.Persistence.loadDepotSnapshots depot.Id |> run) [ { Day = DateOnly(2026, 12, 18); Observation = later } ] "ersetzt, samt Positionen"
            let nextDay = { observation depot (utc 2026 12 19 8 0) [ position isinA (Some 120m) ] with StatementTime = None }
            record nextDay |> run |> ignore
            Expect.equal
                (Ledger.Persistence.loadDepotSnapshots depot.Id |> run)
                [ { Day = DateOnly(2026, 12, 18); Observation = later }; { Day = DateOnly(2026, 12, 19); Observation = nextDay } ]
                "zwei Tage für den Verlauf"
            Expect.equal (bankBalanceOf depot.CatchAllAccountId) (Some { Amount = eur 120m; ObservedAt = utc 2026 12 19 8 0 }) "ohne Stichtag der Abrufzeitpunkt"

        testCase "Die Tagesgrenze folgt Europe/Berlin: ein Abruf kurz nach Mitternacht gehört zum neuen Tag" <| fun () ->
            let _, depot = setUp ()
            let beforeMidnight = observation depot (utc 2026 12 18 22 50) [ position isinA (Some 1m) ]
            let afterMidnight = observation depot (utc 2026 12 18 23 10) [ position isinA (Some 2m) ]
            let laterThatDay = observation depot (utc 2026 12 19 10 0) [ position isinA (Some 3m) ]
            for o in [ beforeMidnight; afterMidnight; laterThatDay ] do
                record o |> run |> ignore
            Expect.equal
                (Ledger.Persistence.loadDepotSnapshots depot.Id |> run |> List.map (fun s -> s.Day, s.Observation.ObservedAt))
                [ DateOnly(2026, 12, 18), beforeMidnight.ObservedAt; DateOnly(2026, 12, 19), laterThatDay.ObservedAt ]
                "00:10 Berliner Zeit ist schon der 19., der spätere Lauf ersetzt ihn"

        testCase "Der Bankvergleich zeigt die Konten des Depots mit ihrem Bankstand" <| fun () ->
            let prefix, depot = setUp ()
            let budget = budgetAccountFor prefix depot isinA
            record (observation depot (utc 2026 12 18 16 0) [ position isinA (Some 100m); position isinB (Some 40m) ]) |> run |> ignore
            let comparison = Ledger.QueryHandlers.getBankComparison () |> run
            let row (LedgerAccountId id) = comparison |> List.tryFind (fun c -> c.AccountId = id) |> Option.map (fun c -> c.BankBalance, c.ConfirmedBalance)
            Expect.equal (row depot.CatchAllAccountId) (Some (eur 40m, eur 0m)) "Auffangkonto"
            Expect.equal (row budget) (Some (eur 100m, eur 0m)) "Budget-Konto"

        testCase "Ein unbekanntes Depot wird abgelehnt, nichts wird geschrieben" <| fun () ->
            let unknown = { Id = DepotId (Guid.NewGuid()); Bank = IngBank; DepotNumber = "0"; Name = "x"; CatchAllAccountId = newLedgerAccountId () }
            Expect.equal (record (observation unknown (utc 2026 12 18 16 0) [ position isinA (Some 1m) ]) |> run |> Result.map ignore) (Error depotUnknownText) "Meldung"
            Expect.isEmpty (Ledger.Persistence.loadDepotSnapshots unknown.Id |> run) "kein Bestand"
    ]
