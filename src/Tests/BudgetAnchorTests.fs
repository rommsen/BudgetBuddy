module Tests.BudgetAnchorTests

// budgeting-j5v7a, ADR 0107 Punkt 4 mit den Nachträgen: der Anker aus YNABs Vormonat (`BudgetAnchoredFromYnab`), die
// Bezugssummen und `balanceOfAnchor`. Seit budgeting-tehy1 entsteht kein neuer Anker mehr; der zuletzt festgehaltene
// bleibt der Startwert von BBs Kette. Alle Zahlen und Namen sind erfunden.
//
// Stellen, die den Live-Port anschließen (Test-Doktrin Punkt 3), und ihr Beleg:
// - `QueryHandlers.anchorTotalsWith` mit `loadMonthEventsUntilWith` läuft in „die Bezugssummen …“ auf einer eigenen
//   Datenbank über die Live-Fassung, nur das Kassenbuch ist ein Fake. Dieselbe Funktion liefert in
//   `runningChainPortTimedWith` die heutigen Summen der Kette (BudgetBalanceChainTests).
// - `Api.liveLedgerInputPort.FirstEntryDate` prüft der Wächter `findMissingApiWirings` mit Gegenbeweis.

open System
open Microsoft.Data.Sqlite
open Dapper
open Expecto
open Shared.Domain
open Shared.Budgeting
open Server.Budgeting.Domain

let private run x = Async.RunSynchronously x

let private eur (milliunits: int64) : Money = { Amount = decimal milliunits / 1000m; Currency = "EUR" }

let private k = Guid.Parse "00000000-0000-0000-0000-0000000b0001"
let private k2 = Guid.Parse "00000000-0000-0000-0000-0000000b0002"
let private k3 = Guid.Parse "00000000-0000-0000-0000-0000000b0003"
let private inflowId = Guid.Parse "00000000-0000-0000-0000-0000000bf001"

let private december = DateTime(2031, 12, 10, 9, 0, 0, DateTimeKind.Utc)

let private dayOf (key: string) : DateTime =
    DateTime.ParseExact(key, "yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture)

/// Ein Fake-Kassenbuch aus Buchungen (Kategorie oder ohne, Tag, Milliunits). `MonthlyActivity` und
/// `UncategorizedByMonth` lesen wie die echten Abfragen vom ersten bis zum letzten angefragten Monat.
let private ledgerOf (entries: (Guid option * string * int64) list) : Server.Budgeting.QueryHandlers.LedgerInputPort =
    let inRange (days: DateTime list) (day: DateTime) =
        match days with
        | [] -> false
        | _ ->
            let last = List.max days
            day >= List.min days && day < last.AddMonths 1
    let monthOf (day: DateTime) = DateTime(day.Year, day.Month, 1)
    { KnownCategories = fun () -> async { return entries |> List.choose (fun (c, _, _) -> c) |> List.distinct }
      MonthlyActivity =
        fun ids days ->
            async {
                return
                    entries
                    |> List.choose (fun (c, day, amount) ->
                        match c with
                        | Some id when List.contains id ids && inRange days (dayOf day) -> Some (id, monthOf (dayOf day), amount)
                        | _ -> None)
                    |> List.groupBy (fun (id, _, _) -> id)
                    |> List.map (fun (id, rows) ->
                        id,
                        rows
                        |> List.groupBy (fun (_, month, _) -> month)
                        |> List.map (fun (month, values) -> month, eur (values |> List.sumBy (fun (_, _, v) -> v))))
                    |> Map.ofList
            }
      UncategorizedByMonth =
        fun days ->
            async {
                return
                    days
                    |> List.map (fun month ->
                        month,
                        entries
                        |> List.filter (fun (c, day, _) -> c.IsNone && monthOf (dayOf day) = month)
                        |> List.sumBy (fun (_, _, v) -> v)
                        |> eur)
            }
      UncategorizedCountByMonth = fun days -> async { return days |> List.map (fun d -> d, 0) }
      InflowFromOutsideByMonth = fun _ -> async { return [] }
      FirstEntryDate =
        fun () -> async { return entries |> List.map (fun (_, day, _) -> dayOf day) |> function [] -> None | days -> Some (List.min days) } }


let private count (conn: SqliteConnection) (sql: string) : int64 = conn.ExecuteScalar<int64> sql

let private anchorEvents = "SELECT COUNT(*) FROM events WHERE event_type = 'BudgetAnchoredFromYnab'"

let private latestAnchor (conn: SqliteConnection) : BudgetAnchor =
    match Budgeting.Persistence.queryLatestAnchorOn conn with
    | Ok (Some anchor) -> anchor
    | Ok None -> failtest "Anker erwartet"
    | Error message -> failtest message

/// Hält im Monats-Stream eine Übernahme mit dem Zugewiesen je Kategorie fest, wie sie bis budgeting-tehy1 entstand.
let private takeOver (conn: SqliteConnection) (month: string) (assigned: (Guid * string * int64) list) : unit =
    match Budgeting.Events.monthIdOf month with
    | Error message -> failtest message
    | Ok monthId ->
        let event =
            Budgeting.Events.BudgetEvent.BudgetTakenOverFromYnab
                { Month = monthId
                  Categories = assigned |> List.map (fun (id, name, value) -> ({ CategoryId = id; CategoryName = name; Assigned = value } : Budgeting.Events.TakenOverCategory)) }
        Budgeting.Persistence.appendOn conn (Budgeting.Events.MonthStream monthId) [ romanAt december, event ] |> ignore

// ============================================
// Reine Regeln: Anker nachführen
// ============================================

/// Ein Anker für den Oktober 2031 mit Verfügbar(K) = 50 und Unkategorisiertem −10. Bezugssummen: K mit Aktivität −30
/// und Soll 80, Zuflüsse 400, Unkategorisiertes −10.
let private octoberAnchor : BudgetAnchor =
    { Month = "2031-10-01"
      ReadAt = DateTime(2031, 11, 2, 6, 0, 0, DateTimeKind.Utc)
      InflowCategoryId = inflowId
      EndOfMonthToBeBudgeted = 120000L
      Derivation = { ChainEnd = "2031-12-01"; ChainEndToBeBudgeted = 120000L; Inflow = 0L; Assigned = 0L; Overspent = 0L }
      Categories = [ { Id = k; Name = "Essen"; Available = 50000L }; { Id = k2; Name = "Urlaub"; Available = 20000L } ]
      Uncategorized = -10000L
      Totals =
        { Activity = Map.ofList [ k, -30000L ]
          Assigned = Map.ofList [ k, 80000L; k2, 20000L ]
          Inflow = 400000L
          Uncategorized = -10000L } }

let private tbb (b: MonthBalance) : int64 =
    match b.EndOfMonthToBeBudgeted with
    | BudgetFigure.Computed v -> v
    | BudgetFigure.NotComputed reason -> failtest $"Zu verteilen gerechnet erwartet: {reason}"

let private novemberWithoutInputs : MonthInputs = { Month = "2031-11-01"; Categories = []; Inflow = Ok 0L; Uncategorized = 0L }

let private domainTests =
    testList "Anker bauen und nachführen" [
        testCase "ohne Änderung seit dem Lesen liefert balanceOfAnchor genau die Werte aus dem Anker" <| fun () ->
            let start = balanceOfAnchor octoberAnchor octoberAnchor.Totals
            Expect.equal start.Available (Map.ofList [ k, 50000L; k2, 20000L ]) "Verfügbar je Kategorie"
            Expect.equal start.UncategorizedAvailable -10000L "Unkategorisiertes"
            Expect.equal (tbb start) 120000L "C(A) als Zu verteilen"
            Expect.equal start.Month "2031-10-01" "Ankermonat"

        testCase "nachträgliches Kategorisieren: die Buchung von −10 bekommt K, Verfügbar(K) 40, Unkategorisiertes 0, November mit Vortrag 40 und 10 mehr Zu verteilen" <| fun () ->
            let today = { octoberAnchor.Totals with Activity = Map.ofList [ k, -40000L ]; Uncategorized = 0L }
            let start = balanceOfAnchor octoberAnchor today
            Expect.equal start.Available[k] 40000L "Verfügbar(K)"
            Expect.equal start.UncategorizedAvailable 0L "Unkategorisiertes"
            let november = chainMonths start [ novemberWithoutInputs ] |> List.exactlyOne
            let unchanged = chainMonths (balanceOfAnchor octoberAnchor octoberAnchor.Totals) [ novemberWithoutInputs ] |> List.exactlyOne
            Expect.equal november.Carryover[k] 40000L "Vortrag(K) im November"
            Expect.equal (tbb november - tbb unchanged) 10000L "Zu verteilen 10 höher, das Minus ohne Kategorie fällt weg"

        testCase "späte Buchung: −15 in K mit Datum im Oktober senkt Verfügbar(K) im Startwert um 15" <| fun () ->
            let today = { octoberAnchor.Totals with Activity = Map.ofList [ k, -45000L ] }
            let start = balanceOfAnchor octoberAnchor today
            Expect.equal start.Available[k] 35000L "50 − 15"
            Expect.equal (tbb start) 120000L "Zu verteilen unverändert"

        testCase "späte Zuweisung: steigt das Soll von K im Oktober um 20, ist Verfügbar(K) 20 höher und Zu verteilen 20 niedriger" <| fun () ->
            let today = { octoberAnchor.Totals with Assigned = Map.ofList [ k, 100000L; k2, 20000L ] }
            let start = balanceOfAnchor octoberAnchor today
            Expect.equal start.Available[k] 70000L "50 + 20"
            Expect.equal start.Available[k2] 20000L "K2 unverändert"
            Expect.equal (tbb start) 100000L "120 − 20"

        testCase "eine späte Buchung in einer Kategorie ohne Wert im Anker steht mit ihrer Differenz im Startwert" <| fun () ->
            let today = { octoberAnchor.Totals with Activity = Map.ofList [ k, -30000L; k3, -5000L ] }
            Expect.equal (balanceOfAnchor octoberAnchor today).Available[k3] -5000L "nur die Differenz"

        testCase "ein späterer Zufluss im Ankermonat erhöht Zu verteilen im Startwert" <| fun () ->
            let today = { octoberAnchor.Totals with Inflow = 450000L }
            Expect.equal (tbb (balanceOfAnchor octoberAnchor today)) 170000L "120 + 50"

        testCase "Codec-Rundlauf des Ankers: Encode, Decode, gleich" <| fun () ->
            let event = Budgeting.Events.BudgetEvent.BudgetAnchoredFromYnab octoberAnchor
            let payload = Budgeting.Events.encodePayload event
            Expect.equal (Budgeting.Events.decodePayload "BudgetAnchoredFromYnab" 1 payload) (Ok event) "gleich"
            Expect.stringContains payload "\"month\":\"2031-10\"" "Monat als YYYY-MM"
            Expect.stringContains payload "\"endOfMonthToBeBudgeted\":120000" "Milliunits als Zahl"
            Expect.equal (Budgeting.Events.actorKindOf event) "YnabMirror" "gelesen aus YNAB"
    ]

// ============================================
// Bezugssummen (Handler)
// ============================================

let private totalsTests =
    testList "Bezugssummen" [
        // Vorher über den Anker-Lauf mit Fake-YNAB; seit budgeting-tehy1 direkt über `anchorTotalsWith`, das auch die
        // heutigen Summen der Kette liefert.
        testCase "die Bezugssummen zählen Buchungen und Soll bis zum Monatsende des Ankermonats, nicht danach" <| fun () ->
            let conn, connect = BudgetEventsFixture.isolatedDb ()
            use _ = conn
            let ledger =
                ledgerOf
                    [ Some k, "2031-10-03", -12000L
                      Some k, "2031-11-30", -8000L
                      Some k, "2031-12-01", -99000L
                      Some inflowId, "2031-10-01", 300000L
                      Some inflowId, "2031-12-02", 77000L
                      None, "2031-10-15", -3000L
                      None, "2031-12-15", -4000L ]
            takeOver conn "2031-10-01" [ k, "Essen", 30000L; k2, "Urlaub", 15000L ]
            takeOver conn "2031-11-01" [ k, "Essen", 100000L; k2, "Urlaub", 0L; k3, "Alt", 0L ]
            takeOver conn "2031-12-01" [ k, "Essen", 999000L ]
            match Budgeting.Persistence.recordDecisionOn conn None (romanAt december) "2031-11-01" MoneyAssigned [ { Budgeting.Persistence.PlannedLine.CategoryId = k2; CategoryName = "Urlaub"; OldAssigned = 0L; NewAssigned = 6000L } ] [] with
            | Budgeting.Persistence.Recorded _ -> ()
            | other -> failtest $"{other}"
            let totals =
                match
                    Server.Budgeting.QueryHandlers.anchorTotalsWith
                        (Budgeting.Persistence.loadMonthEventsUntilWith connect)
                        ledger
                        "2031-11-01"
                        [ k; k2; k3 ]
                        inflowId
                        Set.empty
                    |> run
                with
                | Ok totals -> totals
                | Error message -> failtest message
            Expect.equal totals.Activity[k] -20000L "Oktober und November, nicht Dezember"
            Expect.equal totals.Assigned[k] 130000L "Soll Oktober 30 plus November 100"
            Expect.equal totals.Assigned[k2] 21000L "Soll Oktober 15 plus Entscheidung im November 6"
            Expect.equal totals.Inflow 300000L "Zufluss nur bis November"
            Expect.equal totals.Uncategorized -3000L "Unkategorisiertes nur bis November"
            Expect.isFalse (totals.Activity.ContainsKey inflowId) "die Inflow-Kategorie zählt als Zufluss, nicht als Kategorie"
    ]

// ============================================
// Anker festhalten und lesen
// ============================================

let private persistenceTests =
    testList "Anker festhalten und lesen" [
        testCase "der geltende Anker ist der jüngste des jüngsten Monats: zwei Oktober-Anker und ein November-Anker ergeben den November" <| fun () ->
            let conn, _ = BudgetEventsFixture.isolatedDb ()
            use _ = conn
            let november = { octoberAnchor with Month = "2031-11-01"; EndOfMonthToBeBudgeted = 90000L }
            Budgeting.Persistence.appendAnchorOn conn octoberAnchor
            Budgeting.Persistence.appendAnchorOn conn november
            Budgeting.Persistence.appendAnchorOn conn { octoberAnchor with EndOfMonthToBeBudgeted = 130000L }
            let latest = latestAnchor conn
            Expect.equal (latest.Month, latest.EndOfMonthToBeBudgeted) ("2031-11-01", 90000L) "November, nicht der zweite Oktober-Anker"

        testCase "im jüngsten Monat gilt der zuletzt festgehaltene Anker, auch wenn danach ein älterer Monat einen bekommt" <| fun () ->
            let conn, _ = BudgetEventsFixture.isolatedDb ()
            use _ = conn
            let november = { octoberAnchor with Month = "2031-11-01"; EndOfMonthToBeBudgeted = 90000L }
            Budgeting.Persistence.appendAnchorOn conn november
            Budgeting.Persistence.appendAnchorOn conn { november with EndOfMonthToBeBudgeted = 95000L }
            Budgeting.Persistence.appendAnchorOn conn octoberAnchor
            let latest = latestAnchor conn
            Expect.equal (latest.Month, latest.EndOfMonthToBeBudgeted) ("2031-11-01", 95000L) "der zweite November-Anker"

        testCase "ein ungültiges Kettenende in der Rückrechnung wird wie ein ungültiger Monat abgelehnt, bevor etwas geschrieben ist" <| fun () ->
            let conn, _ = BudgetEventsFixture.isolatedDb ()
            use _ = conn
            let badMonth = { octoberAnchor with Month = "2031-10" }
            let badChainEnd = { octoberAnchor with Derivation = { octoberAnchor.Derivation with ChainEnd = "2031-12" } }
            Expect.throwsT<ArgumentException> (fun () -> Budgeting.Persistence.appendAnchorOn conn badMonth) "ungültiger Monat"
            Expect.throwsT<ArgumentException> (fun () -> Budgeting.Persistence.appendAnchorOn conn badChainEnd) "ungültiges Kettenende"
            Expect.equal (count conn anchorEvents) 0L "nichts geschrieben"
    ]

[<Tests>]
let tests =
    // Die Tests der Bezugssummen und zum Festhalten und Lesen arbeiten je auf einer eigenen Datenbank
    // (`BudgetEventsFixture.isolatedDb`), die reinen Tests ohne.
    testList "Budget: Anker aus YNABs Vormonat" [ domainTests; totalsTests; persistenceTests ]
