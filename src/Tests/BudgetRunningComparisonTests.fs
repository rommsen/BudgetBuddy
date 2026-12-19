module Tests.BudgetRunningComparisonTests

// budgeting-q2h9k, ADR 0107 Punkt 5 mit den Nachträgen: der laufende Vergleich beim Nachziehen und BBs Vortrag und Zu
// verteilen in YNABs Lesart auf der Budget-Seite. Alle Zahlen und Namen sind erfunden.
//
// Stellen, die den Live-Port anschließen (Test-Doktrin Punkt 3), und ihr Beleg:
// - `QueryHandlers.runningChainPortWith` baut die Quellen der Kette aus den Live-Fassungen (`loadLatestAnchorWith`,
//   `anchorTotalsWith` mit `loadMonthEventsUntilWith`, `bbMonthsWith` mit `loadMonthsEventsWith`,
//   `replaceBalanceComparisonsWith`): die Handler-Tests hier bauen ihren Port damit auf einer eigenen Datenbank, nur
//   YNAB und das Kassenbuch sind Fakes. Ein leeres `LoadAnchor` macht „ein Anker im Oktober …“ rot, leere Summen
//   „nachträglich kategorisiert …“, leere Eingaben „Zu verteilen in YNABs Lesart …“, ein leeres Speichern
//   „ein Anker im Oktober …“.
// - `Api.budgetMonthFor` und `Api.syncBudgetMonthFor` reichen die Kette an `QueryHandlers.budgetMonth` und
//   `QueryHandlers.syncMonth` weiter: belegt per Verhalten in „Lesen und Nachziehen über die API-Adapter …“ (Monat in
//   der Datenbank der Anwendung, Kette auf einer eigenen Datenbank).
// - `Api.liveRunningChainPort` und die Übergabe in `budgetApiWith` an `syncBudgetMonth`, dazu die gemessene Kette
//   `Api.timedBbChainSource` für `getBudgetMonth` (budgeting-j0n8b), prüft der Wächter `findMissingApiWirings` mit Gegenbeweis je Stelle (`StructureGuardTests.fs`). Ein
//   Verhaltenstest über `budgetApiWith` bräuchte einen Anker in der geteilten Datenbank; der wäre für alle Tests der
//   jüngste Anker.

open System
open Microsoft.Data.Sqlite
open Dapper
open Expecto
open Shared.Domain
open Shared.Budgeting
open Server.Budgeting
open Server.Budgeting.Domain

let private run x = Async.RunSynchronously x

let private eur (milliunits: int64) : Money = { Amount = decimal milliunits / 1000m; Currency = "EUR" }

let private k = Guid.Parse "00000000-0000-0000-0000-0000000c0001"
let private j = Guid.Parse "00000000-0000-0000-0000-0000000c0002"
let private inflowId = Guid.Parse "00000000-0000-0000-0000-0000000cf001"
let private uncategorizedId = Guid.Parse "00000000-0000-0000-0000-0000000cf002"

let private t0 = DateTime(2031, 11, 20, 9, 0, 0, DateTimeKind.Utc)

/// Ein eigenes Jahr je Test (ab 3900): `MonthGuard` gilt prozessweit je Monat.
let private yearCounter = ref 0

let private freshYear () : int = 3900 + Threading.Interlocked.Increment yearCounter

let private category (id: Guid) (assigned: int64) (activity: int64) (available: int64) : YnabMonthCategory =
    { Id = id
      Name = (if id = k then "Essen" else "Jahresbeitrag")
      GroupName = "Alltag"
      GroupId = None
      Assigned = eur assigned
      Activity = eur activity
      Available = eur available
      Target = None
      Hidden = false
      Deleted = false
      Internal = false }

let private internalCategories : YnabMonthCategory list =
    [ { category inflowId 0L 0L 0L with Name = InflowCategoryName; Internal = true; GroupName = "Internal Master Category" }
      { category uncategorizedId 0L 0L 0L with Name = UncategorizedCategoryName; Internal = true; GroupName = "Internal Master Category" } ]

/// YNABs Monat mit K (Zugewiesen, Aktivität, Verfügbar) und den beiden `internal`-Kategorien.
let private ynabMonth (month: string) (toBeBudgeted: int64) (assigned: int64) (activity: int64) (available: int64) : YnabMonth =
    { Month = month; ToBeBudgeted = eur toBeBudgeted; Categories = category k assigned activity available :: internalCategories }

/// Fake-YNAB: liefert die Monate aus `months`, jeder Aufruf steht in der Liste.
let private ynabOf (months: YnabMonth list) : CommandHandlers.YnabPort * ResizeArray<string> =
    let calls = ResizeArray<string>()
    let byMonth = months |> List.map (fun m -> m.Month, m) |> Map.ofList
    { FetchMonth =
        fun key ->
            async {
                lock calls (fun () -> calls.Add $"FetchMonth {key}")
                return
                    match byMonth |> Map.tryFind key with
                    | Some m -> Ok m
                    | None -> Error (YnabError.MonthNotOpen key)
            }
      SetAssigned = fun _ _ _ -> async { return Ok () }
      WriteGoal = fun _ _ -> async { return Ok () }
      FetchCategoryGoals = fun () -> async { return Ok [] } },
    calls

let private dayOf (key: string) : DateTime =
    DateTime.ParseExact(key, "yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture)

/// Ein Fake-Kassenbuch aus Buchungen (Kategorie oder ohne, Tag, Milliunits), wie in den Anker-Tests: Aktivität und
/// Unkategorisiertes vom ersten bis zum letzten angefragten Monat, keine Salden.
let private ledgerOf (entries: (Guid option * string * int64) list) : QueryHandlers.LedgerInputPort =
    let inRange (days: DateTime list) (day: DateTime) =
        match days with
        | [] -> false
        | _ -> day >= List.min days && day < (List.max days).AddMonths 1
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
      EntriesNotInYnab = fun () -> async { return [] }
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
      BalancesAtMonthEnds = fun _ -> async { return [] }
      FirstEntryDate =
        fun () -> async { return entries |> List.map (fun (_, day, _) -> dayOf day) |> function [] -> None | days -> Some (List.min days) } }

let private noLedger : CommandHandlers.LedgerActivityPort =
    { LoadMonthlyActivity = fun _ _ -> async { return Map.empty }
      LoadFirstEntryDate = fun () -> async { return None } }

/// Ein Anker für `month` mit Stand am Monatsende `endOfMonth`, K mit Verfügbar `available`, dem Unkategorisierten und
/// den Bezugssummen `totals`.
let private anchorOf (month: string) (endOfMonth: int64) (available: int64) (uncategorized: int64) (totals: AnchorTotals) : BudgetAnchor =
    { Month = month
      ReadAt = t0
      InflowCategoryId = inflowId
      EndOfMonthToBeBudgeted = endOfMonth
      Derivation = { ChainEnd = nextMonthKey month; ChainEndToBeBudgeted = endOfMonth; Inflow = 0L; Assigned = 0L; Overspent = 0L }
      Categories = [ ({ Id = k; Name = "Essen"; Available = available } : AnchoredCategory) ]
      Uncategorized = uncategorized
      Totals = totals }

/// Eine eigene Datenbank mit Referenz- und Vergleichsschema, optional mit Anker.
let private chainDb (anchor: BudgetAnchor option) =
    let conn, connect = BudgetEventsFixture.isolatedDb ()
    Budgeting.Persistence.createYnabReferenceSchemaOn conn
    anchor |> Option.iter (Budgeting.Persistence.appendAnchorOn conn)
    conn, connect

let private sourceOf connect (ledger: QueryHandlers.LedgerInputPort) (currentMonth: string) : QueryHandlers.RunningChainSource =
    { Port = QueryHandlers.runningChainPortWith connect ledger; CurrentMonth = currentMonth }

let private frame () = BudgetEventsFixture.framePortOf [] []

let private sync (source: QueryHandlers.RunningChainSource option) connect port (at: DateTime) key =
    QueryHandlers.syncMonthWithChain source noLedger connect port (frame ()) at (Server.Budgeting.Domain.monthKeyOf at) key |> run

let private changed (result: YnabResult<BudgetMonthSync>) : BudgetMonth =
    match result with
    | Ok (MonthChanged month) -> month
    | other -> failtest $"geändert erwartet: {other}"

let private categoryIn (month: BudgetMonth) (id: Guid) : BudgetCategory =
    month.Groups |> List.collect (fun g -> g.Categories) |> List.find (fun c -> c.Id = id)

let private rowColumn (conn: SqliteConnection) (column: string) (month: string) (key: string) : string =
    let sql =
        match column with
        | "cause" -> "SELECT cause FROM budget_balance_comparisons WHERE kind = @kind AND month = @month AND key = @key"
        | "bb" -> "SELECT CAST(value_bb AS TEXT) FROM budget_balance_comparisons WHERE kind = @kind AND month = @month AND key = @key"
        | "ynab" -> "SELECT CAST(value_ynab AS TEXT) FROM budget_balance_comparisons WHERE kind = @kind AND month = @month AND key = @key"
        | _ -> "SELECT breakdown FROM budget_balance_comparisons WHERE kind = @kind AND month = @month AND key = @key"
    conn.QuerySingle<string>(sql, {| kind = RunningComparisonKind; month = month; key = key |})

let private runningRows (conn: SqliteConnection) : int64 =
    conn.ExecuteScalar<int64>("SELECT COUNT(*) FROM budget_balance_comparisons WHERE kind = @kind", {| kind = RunningComparisonKind |})

// ============================================
// Domain
// ============================================

/// Der Stand eines Ankermonats ohne Kategorien mit Stand am Monatsende `endOfMonth`.
let private startOf (month: string) (endOfMonth: int64) : MonthBalance =
    { Month = month
      Carryover = Map.empty
      Available = Map.empty
      UncategorizedCarryover = 0L
      UncategorizedAvailable = 0L
      EndOfMonthToBeBudgeted = BudgetFigure.Computed endOfMonth }

let private inputsOf (month: string) (categories: (Guid * int64 * int64) list) : MonthInputs =
    { Month = month
      Categories = categories |> List.map (fun (id, assigned, activity) -> { Id = id; Assigned = assigned; Activity = activity })
      Inflow = Ok 0L
      Uncategorized = 0L }

let private a = Guid.Parse "00000000-0000-0000-0000-0000000c0003"
let private b = Guid.Parse "00000000-0000-0000-0000-0000000c0004"
let private funded = Guid.Parse "00000000-0000-0000-0000-0000000c0005"

/// Der Dezember aus budgeting-v7r2k: zwei Kategorien um 58 € und 5 € überzogen, eine Buchung ohne Kategorie über
/// −152,91 €, keine Zuweisung. Mit C(November) = 78,70 € ist C(Dezember) = 78,70 € und C(Januar) = −137,21 €.
let private overspentDecember : MonthInputs =
    { inputsOf "2031-12-01" [ a, 0L, -58000L; b, 0L, -5000L ] with Uncategorized = -152910L }

let private domainTests =
    testList "Kette ab dem Anker (Domain)" [
        testCase "Das Kettenende BB liegt einen Monat nach dem laufenden Monat, nach Eingaben später einen nach dem letzten Monat mit Eingaben" <| fun () ->
            Expect.equal (bbChainEnd "2031-12-01" []) "2032-01-01" "ohne Eingaben: Monat nach dem laufenden"
            Expect.equal (bbChainEnd "2031-12-01" [ inputsOf "2031-11-01" [ k, 10000L, 0L ] ]) "2032-01-01" "Eingaben davor zählen nicht"
            Expect.equal (bbChainEnd "2031-12-01" [ inputsOf "2032-02-01" [ k, 10000L, 0L ] ]) "2032-03-01" "Soll im Februar"
            Expect.equal (bbChainEnd "2031-12-01" [ inputsOf "2032-02-01" [ k, 0L, -5000L ] ]) "2032-03-01" "Aktivität im Februar"
            Expect.equal (bbChainEnd "2031-12-01" [ { inputsOf "2032-02-01" [] with Inflow = Ok 5000L } ]) "2032-03-01" "Zufluss im Februar"
            Expect.equal (bbChainEnd "2031-12-01" [ { inputsOf "2032-02-01" [] with Uncategorized = -5000L } ]) "2032-03-01" "Unkategorisiertes im Februar"
            Expect.equal (bbChainEnd "2031-12-01" [ inputsOf "2032-02-01" [ k, 0L, 0L ] ]) "2032-01-01" "eine Kategorie ohne Beträge ist keine Eingabe"

        // Bis budgeting-v7r2k zeigte der November hier 0: Die Überziehung des laufenden Dezembers zählte über das
        // Kettenende schon im Deckel. Jetzt fällt die offene Überziehung aus dem Deckel, Überziehungen späterer Monate nicht.
        testCase "Überzieht K im laufenden Dezember um 150, ist der Deckel C(L) ohne die offene Überziehung, auch mit Soll im Januar" <| fun () ->
            let start = startOf "2031-10-01" 100000L
            let december = inputsOf "2031-12-01" [ k, 0L, -150000L ]
            let chain = runningChain "2031-12-01" "2031-11-01" start [ inputsOf "2031-11-01" []; december ]
            Expect.equal chain.ChainEnd "2032-01-01" "Kettenende Januar"
            Expect.equal chain.ChainEndToBeBudgeted (BudgetFigure.Computed -50000L) "Kettenende −50"
            Expect.equal (toBeBudgetedByBb chain "2031-11-01") (Some 100000L) "November: Deckel −50 + 150"
            Expect.equal (toBeBudgetedByBb chain "2031-12-01") (Some 100000L) "der laufende Dezember zeigt sein freies Geld"
            Expect.equal (toBeBudgetedByBb chain "2032-01-01") (Some -50000L) "das Kettenende zeigt sein Minus"

            let withJanuary = runningChain "2031-12-01" "2031-11-01" start [ inputsOf "2031-11-01" []; december; inputsOf "2032-01-01" [ j, 30000L, 0L ] ]
            Expect.equal withJanuary.ChainEnd "2032-02-01" "Kettenende Februar"
            Expect.equal withJanuary.ChainEndToBeBudgeted (BudgetFigure.Computed -80000L) "Kettenende −80"
            Expect.equal (toBeBudgetedByBb withJanuary "2031-11-01") (Some 70000L) "November: Deckel −80 + 150"

        // Regression (Review budgeting-v7r2k): Der Deckel ohne O(H) galt für jeden Monat. Ab H+1 steckt O(H) aber schon in
        // C (der Folgemonat zieht die Überziehungen des Vormonats ab), so gab H+1 bis zu |O(H)| frei, das verplant ist.
        // C(H) = 500 €, O(H) = −100 € (K überzogen), C(H+1) = 400 €, 300 € in H+2 zugewiesen, C(L) = 100 €.
        // Vor dem Fix zeigte H+1 200 € statt 100 €.
        testCase "Der Deckel ohne die offene Überziehung gilt nur bis zum laufenden Monat, der Folgemonat ist durch das Kettenende gedeckelt" <| fun () ->
            let chain =
                runningChain "2031-12-01" "2031-12-01" (startOf "2031-11-01" 500000L)
                    [ inputsOf "2031-12-01" [ k, 0L, -100000L ]; inputsOf "2032-02-01" [ j, 300000L, 0L ] ]
            Expect.equal chain.ChainEndToBeBudgeted (BudgetFigure.Computed 100000L) "Kettenende 100 €"
            Expect.equal (toBeBudgetedByBb chain "2031-12-01") (Some 200000L) "laufender Monat: Deckel 100 + 100"
            Expect.equal (toBeBudgetedByBb chain "2032-01-01") (Some 100000L) "Folgemonat: Deckel C(L) = 100 €"
            Expect.equal (toBeBudgetedByBb chain "2032-02-01") (Some 100000L) "Monat mit der Zuweisung"

        // Regression budgeting-v7r2k: Die Überziehung des laufenden Monats (−215,91 €, davon −152,91 € ohne Kategorie)
        // steckte über das Kettenende Januar schon in der Deckelung und drückte Zu verteilen des laufenden Dezembers auf
        // 0, obwohl 78,70 € frei waren. Vor dem Fix: Dezember 0.
        testCase "Überziehung im laufenden Monat: Zu verteilen zeigt das freie Geld, der Folgemonat den Abzug" <| fun () ->
            let chain = runningChain "2031-12-01" "2031-12-01" (startOf "2031-11-01" 78700L) [ overspentDecember ]
            Expect.equal (toBeBudgetedByBb chain "2031-12-01") (Some 78700L) "laufender Monat 78,70 €"
            Expect.equal (toBeBudgetedByBb chain "2032-01-01") (Some -137210L) "Folgemonat −137,21 €"
            Expect.equal (overspentByBb chain "2031-12-01") (Some (-215910L, 0L)) "Überziehung des Dezembers"
            Expect.equal (overspentByBb chain "2032-01-01") (Some (0L, -215910L)) "Überziehung des Vormonats im Januar"
            Expect.isNone (overspentByBb chain "2031-11-01") "Ankermonat ohne Werte"

        testCase "Überziehung im laufenden Monat und 50 € im Folgemonat zugewiesen: laufend 28,70 €, Folgemonat −187,21 €" <| fun () ->
            let chain =
                runningChain "2031-12-01" "2031-12-01" (startOf "2031-11-01" 78700L) [ overspentDecember; inputsOf "2032-01-01" [ funded, 50000L, 0L ] ]
            Expect.equal (toBeBudgetedByBb chain "2031-12-01") (Some 28700L) "laufender Monat"
            Expect.equal (toBeBudgetedByBb chain "2032-01-01") (Some -187210L) "Folgemonat"

        testCase "Ohne Überziehung zeigen laufender und leerer Folgemonat 100 €, mit 60 € im Folgemonat beide 40 €" <| fun () ->
            let empty = runningChain "2031-12-01" "2031-12-01" (startOf "2031-11-01" 100000L) []
            Expect.equal (toBeBudgetedByBb empty "2031-12-01", toBeBudgetedByBb empty "2032-01-01") (Some 100000L, Some 100000L) "beide 100 €"
            let assigned = runningChain "2031-12-01" "2031-12-01" (startOf "2031-11-01" 100000L) [ inputsOf "2032-01-01" [ funded, 60000L, 0L ] ]
            Expect.equal (toBeBudgetedByBb assigned "2031-12-01", toBeBudgetedByBb assigned "2032-01-01") (Some 40000L, Some 40000L) "beide 40 €"

        testCase "Am Ersten des Folgemonats zählt die Überziehung des Vormonats voll: Vormonat 0, laufender Monat −137,21 €" <| fun () ->
            let chain = runningChain "2032-01-01" "2032-01-01" (startOf "2031-11-01" 78700L) [ overspentDecember ]
            Expect.equal (toBeBudgetedByBb chain "2031-12-01") (Some 0L) "Vormonat"
            Expect.equal (toBeBudgetedByBb chain "2032-01-01") (Some -137210L) "laufender Monat"

        testCase "Decken im Vormonat nach dem Ersten folgt der Kette" <| fun () ->
            let start = startOf "2031-11-01" 78700L
            // Im Dezember zusätzlich S mit 200 € Verfügbar, gedeckt durch einen Zufluss von 200 €: C(Dezember) bleibt 78,70 €.
            let december (categories: (Guid * int64 * int64) list) (uncategorized: int64) =
                { inputsOf "2031-12-01" categories with Inflow = Ok 200000L; Uncategorized = uncategorized }
            let chainOf decemberInputs = runningChain "2032-01-01" "2032-01-01" start [ decemberInputs ]
            let before = chainOf (december [ funded, 200000L, 0L; a, 0L, -58000L; b, 0L, -5000L ] -152910L)
            Expect.equal (toBeBudgetedByBb before "2032-01-01") (Some -137210L) "vor dem Decken"
            let moved = chainOf (december [ funded, 137000L, 0L; a, 58000L, -58000L; b, 5000L, -5000L ] -152910L)
            Expect.equal (toBeBudgetedByBb moved "2032-01-01") (Some -74210L) "(1) 63 € verschoben: +63"
            Expect.equal (carryoverByBb moved "2032-01-01" |> Option.bind (Map.tryFind funded)) (Some 137000L) "(1) Vortrag 137 €"
            let categorized = chainOf (december [ funded, 200000L, -152910L; a, 0L, -58000L; b, 0L, -5000L ] 0L)
            Expect.equal (toBeBudgetedByBb categorized "2032-01-01") (Some 15700L) "(2) kategorisiert: 15,70 €"
            Expect.equal (carryoverByBb categorized "2032-01-01" |> Option.bind (Map.tryFind funded)) (Some 47090L) "(2) Vortrag 47,09 €"
            let assigned = chainOf (december [ funded, 200000L, 0L; a, 58000L, -58000L; b, 5000L, -5000L ] -152910L)
            Expect.equal (toBeBudgetedByBb assigned "2032-01-01") (Some -137210L) "(3) aus Zu verteilen zugewiesen: gleich"

        testCase "Probe-Stand 8: Minus im laufenden Monat durch Zuweisung, Plus im Folgemonat" <| fun () ->
            let chain =
                runningChain "2031-12-01" "2031-12-01" (startOf "2031-10-01" 300000L)
                    [ inputsOf "2031-11-01" []
                      inputsOf "2031-12-01" [ k, 531500L, 0L ]
                      { inputsOf "2032-01-01" [] with Inflow = Ok 450000L } ]
            Expect.equal (toBeBudgetedByBb chain "2031-11-01") (Some 218500L) "Vormonat"
            Expect.equal (toBeBudgetedByBb chain "2031-12-01") (Some -231500L) "laufend"
            Expect.equal (toBeBudgetedByBb chain "2032-01-01") (Some 218500L) "Folgemonat"

        testCase "Ein Minus im Folgemonat aus einer Zuweisung unter den Vortrag erhöht den Deckel nicht" <| fun () ->
            let start = { startOf "2031-11-01" 0L with Available = Map.ofList [ k, 20000L ] }
            let chain = runningChain "2031-12-01" "2032-01-01" start [ inputsOf "2032-01-01" [ k, -100000L, 0L ] ]
            Expect.equal (toBeBudgetedByBb chain "2032-01-01") (Some 20000L) "Folgemonat 20 €"

        testCase "Ohne Überziehung ist Zu verteilen des Novembers durch das Kettenende gedeckelt" <| fun () ->
            let start = startOf "2031-10-01" 300000L
            let chain = runningChain "2031-12-01" "2031-11-01" start [ inputsOf "2031-11-01" [ k, 200000L, 0L ]; inputsOf "2031-12-01" [ k, 50000L, 0L ] ]
            Expect.equal (toBeBudgetedByBb chain "2031-11-01") (Some 50000L) "min(100, 50)"
            Expect.equal (toBeBudgetedByBb chain "2031-12-01") (Some 50000L) "der laufende Monat"

        testCase "Für den Ankermonat und davor gibt es keine Werte BBs" <| fun () ->
            let chain = runningChain "2031-11-01" "2031-11-01" (startOf "2031-10-01" 1000L) []
            Expect.isNone (toBeBudgetedByBb chain "2031-10-01") "Ankermonat"
            Expect.isNone (carryoverByBb chain "2031-09-01") "davor"
            Expect.isSome (toBeBudgetedByBb chain "2031-11-01") "der Monat danach"

        testCase "Ein gezeigter Monat nach dem Kettenende rechnet mit, ohne Eingaben" <| fun () ->
            let chain = runningChain "2031-11-01" "2032-03-01" (startOf "2031-10-01" 1000L) []
            Expect.equal chain.ChainEnd "2031-12-01" "Kettenende"
            Expect.equal (toBeBudgetedByBb chain "2032-03-01") (Some 1000L) "März"

        // Der Monat liegt zwei Monate nach dem Anker, der November hat einen eigenen Stand (K Verfügbar 10). So prüft der
        // Fall auch, dass der Vergleich den Stand des Vormonats aus der Kette nimmt und nicht den Anker.
        testCase "Weichen Soll und YNABs Zugewiesen bei offener Rückschreibung um 5 ab, trägt die Zeile 5 bei Zugewiesen und die Ursache offene Rückschreibung" <| fun () ->
            let start = { startOf "2031-10-01" 100000L with Available = Map.ofList [ k, 0L ] }
            let bbDecember : BbMonth =
                { Month = "2031-12-01"
                  Assignments = Some (Map.ofList [ k, { unassigned with Assigned = 35000L; Confirmed = 30000L; Open = Some (Guid.NewGuid()) } ])
                  Activity = Map.empty
                  NotInYnab = Map.empty
                  Uncategorized = 0L
                  InflowFromOutside = 0L
                  AccountBalances = Error "keine Salden" }
            let inputs = inputsOfBbMonthFor inflowId Set.empty bbDecember
            let chain = runningChain "2031-12-01" "2031-12-01" start [ inputsOf "2031-11-01" [ k, 10000L, 0L ]; inputs ]
            // YNAB: Vortrag 10, Zugewiesen 30, Verfügbar 40.
            let rows = runningComparison chain bbDecember (ynabMonth "2031-12-01" 60000L 30000L 0L 40000L)
            let row = rows |> List.find (fun r -> r.Key = ComparisonKey.Category k)
            Expect.equal row.Cause ComparisonCause.OpenWriteBack "offene Rückschreibung"
            Expect.contains row.Breakdown ("Abweichung Zugewiesen", 5000L) "Abweichung bei Zugewiesen"
            Expect.equal (row.Bb, row.Ynab) (Some 45000L, Some 40000L) "Verfügbar BB (Vortrag 10 aus dem November) und YNAB"

        testCase "Der Vergleich für den Ankermonat ist leer" <| fun () ->
            let chain = runningChain "2031-11-01" "2031-11-01" (startOf "2031-10-01" 1000L) []
            let bb : BbMonth =
                { Month = "2031-10-01"; Assignments = None; Activity = Map.empty; NotInYnab = Map.empty; Uncategorized = 0L; InflowFromOutside = 0L; AccountBalances = Error "x" }
            Expect.isEmpty (runningComparison chain bb (ynabMonth "2031-10-01" 0L 0L 0L 0L)) "keine Zeile"
    ]

// ============================================
// Handler
// ============================================

let private handlerTests =
    testList "Laufender Vergleich (Handler)" [
        testCase "Ein Anker im Oktober mit Verfügbar(K) −20: ist YNABs Vortrag im November 0, ist die Zeile gleich, ist er 5, weicht sie um 5 ab" <| fun () ->
            for ynabCarryover, expectedCause in [ 0L, "gleich"; 5000L, "abweichend" ] do
                let y = freshYear ()
                let october, november = $"{y}-10-01", $"{y}-11-01"
                let conn, connect = chainDb (Some (anchorOf october 100000L -20000L 0L noAnchorTotals))
                use _ = conn
                // C(November) = 100 − 20 (Überziehung Oktober) = 80, Kettenende Dezember ebenso 80.
                let port, _ = ynabOf [ ynabMonth november 80000L 0L 0L ynabCarryover ]
                let month = sync (Some (sourceOf connect (ledgerOf []) november)) connect port t0 november |> changed
                Expect.equal (rowColumn conn "cause" november (string k)) expectedCause $"Vortrag YNAB {ynabCarryover}"
                Expect.equal (rowColumn conn "bb" november (string k), rowColumn conn "ynab" november (string k)) ("0", string ynabCarryover) "Verfügbar BB 0"
                Expect.stringContains (rowColumn conn "breakdown" november (string k)) $"Abweichung Vortrag={-ynabCarryover}" "Zerlegung"
                Expect.equal (rowColumn conn "cause" november "to-be-budgeted") "gleich" "Zu verteilen gleich"
                // budgeting-mz7gg: Die Seite zeigt BBs Vortrag 0 (Verfügbar), YNABs Vortrag steht als Vergleich daneben.
                Expect.equal (categoryIn month k).Available (eur 0L) "BBs Verfügbar im Monat der Seite"
                Expect.equal (categoryIn month k).CarryoverInYnab (Some (eur ynabCarryover)) "YNABs Vortrag als Vergleich"
                Expect.equal month.ToBeBudgeted (eur 80000L) "BBs Zu verteilen im Monat der Seite"
                Expect.equal month.ToBeBudgetedInYnab (Some (eur 80000L)) "YNABs Zu verteilen als Vergleich"

        testCase "Nachträglich kategorisiert über den Monatswechsel: Zeile von K und Zu verteilen gleich, ohne neuen Anker" <| fun () ->
            let y = freshYear ()
            let october, november = $"{y}-10-01", $"{y}-11-01"
            // Beim Lesen des Ankers stand die Buchung von −10 unkategorisiert im Oktober.
            let atAnchor = { noAnchorTotals with Uncategorized = -10000L }
            let conn, connect = chainDb (Some (anchorOf october 100000L 50000L -10000L atAnchor))
            use _ = conn
            // Danach bekommt sie im Kassenbuch die Kategorie K. YNAB zeigt den Vortrag von K schon um 10 niedriger,
            // Uncategorized ohne Vortrag und Zu verteilen ohne die Überziehung.
            let ledger = ledgerOf [ Some k, $"{y}-10-15", -10000L ]
            let port, _ = ynabOf [ ynabMonth november 100000L 0L 0L 40000L ]
            let month = sync (Some (sourceOf connect ledger november)) connect port t0 november |> changed
            Expect.equal (rowColumn conn "cause" november (string k)) "gleich" "Zeile von K"
            Expect.equal (rowColumn conn "cause" november (string uncategorizedId)) "gleich" "Uncategorized"
            Expect.equal (rowColumn conn "cause" november "to-be-budgeted") "gleich" "Zu verteilen"
            Expect.equal month.ToBeBudgeted (eur 100000L) "ohne die Überziehung von −10"
            Expect.equal (conn.ExecuteScalar<int64> "SELECT COUNT(*) FROM events WHERE event_type = 'BudgetAnchoredFromYnab'") 1L "kein neuer Anker"

        testCase "Zu verteilen in YNABs Lesart: Anker C 300, November Soll 200, Dezember Soll 140, YNAB meldet den November mit 0" <| fun () ->
            let y = freshYear ()
            let october, november, december = $"{y}-10-01", $"{y}-11-01", $"{y}-12-01"
            let conn, connect = chainDb (Some (anchorOf october 300000L 0L 0L noAnchorTotals))
            use _ = conn
            let port, _ = ynabOf [ ynabMonth november 0L 200000L 0L 200000L; ynabMonth december -40000L 140000L 0L 340000L ]
            let source = Some (sourceOf connect (ledgerOf []) december)
            sync source connect port t0 december |> changed |> ignore
            let month = sync source connect port t0 november |> changed
            Expect.equal month.ToBeBudgeted (eur 0L) "November 0"
            Expect.equal (rowColumn conn "cause" november "to-be-budgeted") "gleich" "Zeile für Zu verteilen"

            // Ohne die Zuweisung im Dezember (der Dezember ist nicht übernommen): 100.
            let y2 = freshYear ()
            let conn2, connect2 = chainDb (Some (anchorOf $"{y2}-10-01" 300000L 0L 0L noAnchorTotals))
            use _ = conn2
            let port2, _ = ynabOf [ ynabMonth $"{y2}-11-01" 100000L 200000L 0L 200000L ]
            let alone = sync (Some (sourceOf connect2 (ledgerOf []) $"{y2}-12-01")) connect2 port2 t0 $"{y2}-11-01" |> changed
            Expect.equal alone.ToBeBudgeted (eur 100000L) "November 100"

        testCase "Eine Buchung im Monat nach dem laufenden zählt als Eingabe ihres Monats, die Kette rechnet einen Monat dahinter" <| fun () ->
            let y = freshYear ()
            let october, november = $"{y}-10-01", $"{y}-11-01"
            let conn, connect = chainDb (Some (anchorOf october 100000L 0L 0L noAnchorTotals))
            use _ = conn
            // Laufend ist der November, die Buchung von −50 steht im Dezember: Kettenende Januar mit C = 100 − 50.
            let ledger = ledgerOf [ Some k, $"{y}-12-03", -50000L ]
            let port, _ = ynabOf [ ynabMonth november 100000L 0L 0L 0L ]
            let month = sync (Some (sourceOf connect ledger november)) connect port t0 november |> changed
            Expect.equal month.ToBeBudgeted (eur 50000L) "min(100, 50); mit Kettenende Dezember wären es 100"
            Expect.equal (rowColumn conn "cause" november (string k)) "gleich" "kein Fehler, die Zeile von K steht"

        testCase "Ohne Anker und im Ankermonat tragen die Vergleichsfelder None ohne Zeile, nach dem Anker trägt die Seite die Überziehungen" <| fun () ->
            let y = freshYear ()
            let november = $"{y}-11-01"
            let conn, connect = chainDb None
            use _ = conn
            let port, _ = ynabOf [ ynabMonth november 0L 0L 0L 0L ]
            let month = sync (Some (sourceOf connect (ledgerOf []) november)) connect port t0 november |> changed
            Expect.equal (month.ToBeBudgetedInYnab, (categoryIn month k).CarryoverInYnab) (None, None) "ohne Anker"
            Expect.equal (runningRows conn) 0L "keine Zeile"

            let conn2, connect2 = chainDb (Some (anchorOf november 0L 0L 0L noAnchorTotals))
            use _ = conn2
            let inAnchorMonth = sync (Some (sourceOf connect2 (ledgerOf []) november)) connect2 port t0 november |> changed
            Expect.equal (inAnchorMonth.ToBeBudgetedInYnab, (categoryIn inAnchorMonth k).CarryoverInYnab) (None, None) "im Ankermonat"
            Expect.equal (runningRows conn2) 0L "keine Zeile im Ankermonat"
            Expect.equal (inAnchorMonth.MonthOverspent, inAnchorMonth.PreviousMonthOverspent) (None, None) "Überziehungen im Ankermonat"

            // Nach dem Anker trägt die Seite mit YNAB-Ziel die Überziehungen aus BBs Kette (budgeting-v7r2k): K im
            // Oktober (Anker) −20 €, im November −30 € Aktivität ohne Vortrag. Gegenprobe: in `pageWithYnab` das
            // Eintragen (`withOverspent`) gestrichen, beide Felder bleiben `None`.
            let october = $"{y}-10-01"
            let conn3, connect3 = chainDb (Some (anchorOf october 100000L -20000L 0L noAnchorTotals))
            use _ = conn3
            let ledger = ledgerOf [ Some k, $"{y}-11-10", -30000L ]
            let afterAnchor = sync (Some (sourceOf connect3 ledger november)) connect3 port t0 november |> changed
            Expect.equal (afterAnchor.MonthOverspent, afterAnchor.PreviousMonthOverspent) (Some (eur -30000L), Some (eur -20000L)) "nach dem Anker"

        testCase "Ein Fehler im Vergleich ändert die Antwort des Nachziehens nicht" <| fun () ->
            let y = freshYear ()
            let october, november = $"{y}-10-01", $"{y}-11-01"
            let port, _ = ynabOf [ ynabMonth november 80000L 0L 0L 0L ]
            let answer (change: QueryHandlers.RunningChainPort -> QueryHandlers.RunningChainPort) =
                let conn, connect = chainDb (Some (anchorOf october 100000L -20000L 0L noAnchorTotals))
                use _ = conn
                let source = sourceOf connect (ledgerOf []) november
                sync (Some { source with Port = change source.Port }) connect port t0 november, runningRows conn
            let intact, intactRows = answer id
            let throwing, throwingRows = answer (fun p -> { p with SaveComparisons = fun _ _ _ _ -> failwith "Platte voll" })
            Expect.equal throwing intact "werfende Speicherfunktion: dieselbe Antwort"
            Expect.isGreaterThan intactRows 0L "intakt: Zeilen"
            Expect.equal throwingRows 0L "werfend: keine Zeile"
            let failing, _ = answer (fun p -> { p with SaveComparisons = fun _ _ _ _ -> async { return Error "nicht festgehalten" } })
            Expect.equal failing intact "Speichern mit Fehler: dieselbe Antwort"
            // Eine werfende Kette: der Monat aus dem YNAB-Stand ohne Vergleichswerte. Hier tragen Stand und Kette dieselben
            // Zahlen, so bleibt nur der Unterschied bei den Vergleichsfeldern.
            let noChain, _ = answer (fun p -> { p with LoadAnchor = fun () -> failwith "Anker weg" })
            let withoutBb (month: BudgetMonth) =
                { month with
                    ToBeBudgetedInYnab = None
                    MonthOverspent = None
                    PreviousMonthOverspent = None
                    MonthOverspentParts = None
                    PreviousMonthOverspentParts = None
                    Groups = month.Groups |> List.map (fun g -> { g with Categories = g.Categories |> List.map (fun c -> { c with CarryoverInYnab = None }) }) }
            Expect.equal (changed noChain) (withoutBb (changed intact)) "werfender Anker: derselbe Monat ohne BBs Werte"

        // budgeting-mz7gg: Der YNAB-Stand trägt absichtlich andere Zahlen (Zu verteilen 90, Verfügbar 5), die Seite zeigt
        // BBs (80 und 0) und YNABs als Vergleich. Gegenprobe: die Seite aus dem Stand zeigte 90 und 5.
        testCase "Nach dem Ankermonat zeigt die Seite BBs Zahlen aus der Kette, YNABs als Vergleich, ohne YNAB-Aufruf und ohne Vergleichszeile" <| fun () ->
            let y = freshYear ()
            let october, november = $"{y}-10-01", $"{y}-11-01"
            let conn, connect = chainDb (Some (anchorOf october 100000L -20000L 0L noAnchorTotals))
            use _ = conn
            let port, calls = ynabOf [ ynabMonth november 90000L 0L 0L 5000L ]
            let source = Some (sourceOf connect (ledgerOf []) november)
            // Der Stand ohne Kette, damit keine Zeile entsteht.
            sync None connect port t0 november |> changed |> ignore
            calls.Clear()
            match QueryHandlers.budgetMonthWithChain source noLedger connect port (t0.AddSeconds 5.) (Server.Budgeting.Domain.monthKeyOf ((t0.AddSeconds 5.))) november |> run with
            | Ok month ->
                Expect.equal (categoryIn month k).Available (eur 0L) "BBs Verfügbar: Vortrag 0 aus der Kette"
                Expect.equal month.ToBeBudgeted (eur 80000L) "BBs Zu verteilen aus der Kette"
                Expect.equal (categoryIn month k).CarryoverInYnab (Some (eur 5000L)) "YNABs Vortrag als Vergleich"
                Expect.equal month.ToBeBudgetedInYnab (Some (eur 90000L)) "YNABs Zu verteilen als Vergleich"
            | Error e -> failtest $"Monat erwartet: {e}"
            Expect.isEmpty (List.ofSeq calls) "kein YNAB-Aufruf"
            Expect.equal (runningRows conn) 0L "keine Vergleichszeile"

        // Gegenprobe: im Zweig ohne Stand in `budgetMonthWithChain` die Kette verworfen (`None` statt `chain`). Der
        // YNAB-Stand trägt absichtlich ein anderes Zu verteilen (90) als BBs Kette (80), so zeigt der Fall, woher es kommt.
        testCase "Das Lesen eines Monats ohne Stand beobachtet ihn und zeigt BBs Werte" <| fun () ->
            let y = freshYear ()
            let october, november = $"{y}-10-01", $"{y}-11-01"
            let conn, connect = chainDb (Some (anchorOf october 100000L -20000L 0L noAnchorTotals))
            use _ = conn
            let port, calls = ynabOf [ ynabMonth november 90000L 0L 0L 5000L ]
            let source = Some (sourceOf connect (ledgerOf []) november)
            match QueryHandlers.budgetMonthWithChain source noLedger connect port t0 (Server.Budgeting.Domain.monthKeyOf t0) november |> run with
            | Ok month ->
                Expect.equal (categoryIn month k).Available (eur 0L) "BBs Verfügbar"
                Expect.equal month.ToBeBudgeted (eur 80000L) "BBs Zu verteilen aus der Kette, nicht YNABs 90"
                Expect.equal (categoryIn month k).CarryoverInYnab (Some (eur 5000L)) "YNABs Vortrag als Vergleich"
                Expect.equal month.ToBeBudgetedInYnab (Some (eur 90000L)) "YNABs Zu verteilen als Vergleich"
            | Error e -> failtest $"Monat erwartet: {e}"
            Expect.equal (List.ofSeq calls) [ $"FetchMonth {november}" ] "einmal beobachtet"
            Expect.equal (runningRows conn) 0L "keine Vergleichszeile"

        // Gegenprobe: in `budgetMonthWithChain` den Fehler der Kette als `Error (YnabError.LocalReadFailed …)` durchreichen.
        testCase "Scheitert die Kette beim Lesen, kommt der Monat aus dem YNAB-Stand ohne Vergleichswerte" <| fun () ->
            let y = freshYear ()
            let october, november = $"{y}-10-01", $"{y}-11-01"
            let port, _ = ynabOf [ ynabMonth november 80000L 0L 0L 5000L ]
            let read (change: (QueryHandlers.RunningChainPort -> QueryHandlers.RunningChainPort) option) =
                let conn, connect = chainDb (Some (anchorOf october 100000L -20000L 0L noAnchorTotals))
                use _ = conn
                sync None connect port t0 november |> changed |> ignore
                let source =
                    change |> Option.map (fun c -> let s = sourceOf connect (ledgerOf []) november in { s with Port = c s.Port })
                QueryHandlers.budgetMonthWithChain source noLedger connect port (t0.AddSeconds 5.) (Server.Budgeting.Domain.monthKeyOf ((t0.AddSeconds 5.))) november |> run
            let withoutChain = read None
            Expect.isOk withoutChain "ohne Kette gelesen"
            for name, change in
                [ "werfender Anker", (fun (p: QueryHandlers.RunningChainPort) -> { p with LoadAnchor = fun () -> failwith "Anker weg" })
                  "scheiternder Anker", (fun p -> { p with LoadAnchor = fun () -> async { return Error "Anker nicht lesbar" } }) ] do
                let failed = read (Some change)
                match failed with
                | Ok month -> Expect.equal (month.ToBeBudgetedInYnab, (categoryIn month k).CarryoverInYnab) (None, None) $"{name}: beide Felder None"
                | Error e -> failtest $"{name}: Monat erwartet: {e}"
                Expect.equal failed withoutChain $"{name}: Verfügbar und Zu verteilen wie ohne Kette"

        // Gegenprobe: `AND kind = @kind` in `replaceBalanceComparisonsOn` gestrichen.
        testCase "Ein zweites Nachziehen desselben Monats ersetzt die Zeilen laufend und lässt Zeilen anderer Art stehen" <| fun () ->
            let y = freshYear ()
            let october, november = $"{y}-10-01", $"{y}-11-01"
            let conn, connect = chainDb (Some (anchorOf october 100000L -20000L 0L noAnchorTotals))
            use _ = conn
            let backtest : BalanceComparison =
                { Month = november; Key = ComparisonKey.ToBeBudgeted; Bb = Some 1000L; Ynab = Some 1000L; Breakdown = []; Cause = ComparisonCause.Equal }
            Budgeting.Persistence.replaceBalanceComparisonsOn conn november ChainBacktestKind [ backtest ] t0
            let backtestRows () =
                conn.ExecuteScalar<int64>(
                    "SELECT COUNT(*) FROM budget_balance_comparisons WHERE kind = @kind AND month = @month",
                    {| kind = ChainBacktestKind; month = november |})
            let source = Some (sourceOf connect (ledgerOf []) november)
            let first, _ = ynabOf [ ynabMonth november 80000L 0L 0L 0L ]
            sync source connect first t0 november |> changed |> ignore
            let rowsAfterFirst = runningRows conn
            Expect.equal (rowColumn conn "cause" november (string k)) "gleich" "erstes Nachziehen: gleich"
            let second, _ = ynabOf [ ynabMonth november 80000L 0L 0L 5000L ]
            sync source connect second (t0.AddSeconds 61.) november |> changed |> ignore
            Expect.isGreaterThan rowsAfterFirst 0L "Zeilen laufend nach dem ersten Nachziehen"
            Expect.equal (runningRows conn) rowsAfterFirst "gleiche Zahl an Zeilen laufend"
            Expect.equal (rowColumn conn "cause" november (string k)) "abweichend" "neue Abweichung"
            Expect.equal (backtestRows ()) 1L "die Zeile des Ketten-Rücktests steht noch"
    ]

// Der Monat der Seite steht in der Datenbank der Anwendung, nur die Kette liest eine eigene Datenbank mit Anker. So
// ist der Anker für keinen anderen Test der jüngste. Monate im Jahr 3960 gehören nur diesen Tests.
let private sharedMonth = "3960-11-01"

let private initializeShared () =
    global.Persistence.initializeDatabase ()
    Ledger.Persistence.initializeLedgerSchema ()
    Budgeting.Persistence.initializeBudgetingSchema ()

/// Schreibt das Server-Log von `work` in einen Text, wie in `UnderfundedTests`.
let private stderrOf (work: unit -> 'a) : 'a * string =
    let original = Console.Error
    use writer = new IO.StringWriter()
    Console.SetError writer
    try
        let result = work ()
        result, writer.ToString()
    finally
        Console.SetError original

let private sharedTests =
    // Geteilt: die In-Memory-DB (die API-Adapter lesen den Monat aus der Datenbank der Anwendung) und das Server-Log
    // über `Console.SetError` (siehe `TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Laufender Vergleich (API-Adapter und Server-Log)" [
        // Gegenprobe: `QueryHandlers.budgetMonth chain` bzw. `QueryHandlers.syncMonth chain` in `Api.fs` durch `None`
        // ersetzt. Ersetzt die beiden Strukturwächter dazu (budgeting-q2h9k, Review).
        testCase "Lesen und Nachziehen über die API-Adapter tragen BBs Zu verteilen aus der übergebenen Kette" <| fun () ->
            initializeShared ()
            let conn, connect = chainDb (Some (anchorOf "3960-10-01" 100000L -20000L 0L noAnchorTotals))
            use _ = conn
            let port, _ = ynabOf [ ynabMonth sharedMonth 80000L 0L 0L 0L ]
            let source = sourceOf connect (ledgerOf []) sharedMonth
            match Server.Api.syncBudgetMonthFor (Server.YnabTarget.explain (Some "t") (Some "b") None |> Result.toOption) sharedMonth (fun _ _ -> port) (fun _ _ -> frame ()) source (DateOnly.FromDateTime t0) t0 |> run with
            | Ok (MonthChanged month) -> Expect.equal month.ToBeBudgetedInYnab (Some (eur 80000L)) "Nachziehen: YNABs Wert als Vergleich"
            | other -> failtest $"geändert erwartet: {other}"
            Expect.isGreaterThan (runningRows conn) 0L "Nachziehen hält den Vergleich fest"
            match Server.Api.budgetMonthFor (Server.YnabTarget.explain (Some "t") (Some "b") None |> Result.toOption) sharedMonth (fun _ _ -> port) source (DateOnly.FromDateTime (t0.AddSeconds 5.)) (t0.AddSeconds 5.) |> run with
            | Ok month -> Expect.equal month.ToBeBudgetedInYnab (Some (eur 80000L)) "Lesen: YNABs Wert als Vergleich"
            | Error e -> failtest e

        testCase "Eine Ausnahme in Kette oder Vergleich steht mit Meldung und Stack im Server-Log" <| fun () ->
            let y = freshYear ()
            let october, november = $"{y}-10-01", $"{y}-11-01"
            let port, _ = ynabOf [ ynabMonth november 80000L 0L 0L 0L ]
            let logOf (change: QueryHandlers.RunningChainPort -> QueryHandlers.RunningChainPort) =
                let conn, connect = chainDb (Some (anchorOf october 100000L -20000L 0L noAnchorTotals))
                use _ = conn
                let source = sourceOf connect (ledgerOf []) november
                stderrOf (fun () -> sync (Some { source with Port = change source.Port }) connect port t0 november) |> snd
            let chainLog = logOf (fun p -> { p with LoadAnchor = fun () -> failwith "Anker erfunden weg" })
            Expect.stringContains chainLog "Anker erfunden weg" "Meldung der Kette"
            Expect.stringContains chainLog "BudgetRunningComparisonTests" "Stack der Kette"
            let saveLog = logOf (fun p -> { p with SaveComparisons = fun _ _ _ _ -> failwith "Platte erfunden voll" })
            Expect.stringContains saveLog "Platte erfunden voll" "Meldung beim Festhalten"
            Expect.stringContains saveLog "BudgetRunningComparisonTests" "Stack beim Festhalten"
    ]

// budgeting-q2h9k
[<Tests>]
let tests = testList "Laufender Vergleich ab dem Anker (ADR 0107 Punkt 5)" [ domainTests; handlerTests; sharedTests ]
