module Tests.BudgetAnchorTests

// budgeting-j5v7a, ADR 0107 Punkt 4 mit den Nachträgen: der Anker aus YNABs Vormonat (`BudgetAnchoredFromYnab`), der
// tägliche Anker-Lauf im Dienst „YNAB-Referenz“, die Bezugssummen und `balanceOfAnchor`. Alle Zahlen und Namen sind
// erfunden.
//
// Stellen, die den Live-Port anschließen (Test-Doktrin Punkt 3), und ihr Beleg:
// - `ReferenceWorker.referencePortWith` baut `Anchor` mit dem Befehl `CommandHandlers.anchorFromYnabWith`: die
//   Lauf-Tests bauen ihren Port damit auf einer eigenen Datenbank. Der Befehl liest den jüngsten Anker
//   (`loadLatestAnchorOfMonthWith`), hängt an (`appendAnchorWith`) und lädt die Bezugssummen
//   (`QueryHandlers.anchorTotalsWith` mit `loadMonthEventsUntilWith`), alles über die Live-Fassungen; nur YNAB und das
//   Kassenbuch sind Fakes. Ein leeres Anhängen macht „ohne Anker für den November …“ rot, ein leeres Lesen „derselbe
//   Stand …“, leere Summen „Bezugssummen …“.
// - `Api.liveReferencePort` ist unverändert (Wächter `findMissingApiWirings`), `Api.liveLedgerInputPort.FirstEntryDate`
//   prüft derselbe Wächter mit Gegenbeweis („Bezugssummen des Ankers ohne Beginn des Kassenbuchs“).
// - `Program.fs` registriert den Dienst wie bisher (Wächter `isReferenceWorkerWired`), der Anker-Lauf hängt an `runWith`.

open System
open Microsoft.Data.Sqlite
open Dapper
open Expecto
open Shared.Domain
open Shared.Budgeting
open Server.Budgeting.Domain
open Server.Budgeting.TakeoverWorker
open Server.Budgeting.ReferenceWorker

let private run x = Async.RunSynchronously x

let private berlin =
    match Server.ServerConfig.tryResolveBerlinZone () with
    | Ok zone -> zone
    | Error message -> failwith message

let private eur (milliunits: int64) : Money = { Amount = decimal milliunits / 1000m; Currency = "EUR" }

let private k = Guid.Parse "00000000-0000-0000-0000-0000000b0001"
let private k2 = Guid.Parse "00000000-0000-0000-0000-0000000b0002"
let private k3 = Guid.Parse "00000000-0000-0000-0000-0000000b0003"
let private inflowId = Guid.Parse "00000000-0000-0000-0000-0000000bf001"
let private uncategorizedId = Guid.Parse "00000000-0000-0000-0000-0000000bf002"

let private category (id: Guid) (name: string) (assigned: int64) (activity: int64) (available: int64) : YnabMonthCategory =
    { Id = id
      Name = name
      GroupName = "Alltag"
      GroupId = None
      Assigned = eur assigned
      Activity = eur activity
      Available = eur available
      Target = None
      Hidden = false
      Deleted = false
      Internal = false }

let private inflowCategory (activity: int64) : YnabMonthCategory =
    { category inflowId InflowCategoryName 0L activity 0L with Internal = true; GroupName = "Internal Master Category" }

let private uncategorizedCategory (activity: int64) (available: int64) : YnabMonthCategory =
    { category uncategorizedId UncategorizedCategoryName 0L activity available with
        Internal = true
        GroupName = "Internal Master Category" }

let private ynabMonth (month: string) (toBeBudgeted: int64) (categories: YnabMonthCategory list) : YnabMonth =
    { Month = month; ToBeBudgeted = eur toBeBudgeted; Categories = categories }

/// Laufender Monat Dezember 2031, Ankermonat A der November, im Normalfall L = Januar 2032.
let private december = DateTime(2031, 12, 10, 9, 0, 0, DateTimeKind.Utc)

/// Die Monate des Normalfalls. November: K 100 zugewiesen, −40 ausgegeben, K2 ausgeblendet, K3 gelöscht, 200 Zufluss,
/// Unkategorisiertes −7. Dezember: K 50 zugewiesen, −20 ausgegeben. Januar (L) ohne Eingaben. C(November) = 100,
/// C(Dezember) = C(Januar) = 100 − 50 − 7 = 43.
let private standardMonth (month: string) : YnabMonth =
    let others =
        [ { category k2 "Urlaub" 0L 0L 30000L with Hidden = true }
          { category k3 "Alt" 0L 0L 5000L with Deleted = true } ]
    match month with
    | "2031-11-01" ->
        ynabMonth month 0L ([ category k "Essen" 100000L -40000L 60000L; inflowCategory 200000L; uncategorizedCategory -7000L -7000L ] @ others)
    | "2031-12-01" ->
        ynabMonth month 43000L ([ category k "Essen" 50000L -20000L 90000L; inflowCategory 0L; uncategorizedCategory 0L 0L ] @ others)
    | _ -> ynabMonth month 43000L ([ category k "Essen" 0L 0L 90000L; inflowCategory 0L; uncategorizedCategory 0L 0L ] @ others)

/// Simulierte Zeit ab `start` (UTC). `Delay` zählt hoch und beendet die Simulation, sobald `stop` zutrifft.
exception private SimulationOver

type private Sim(start: DateTime, stop: TimeSpan -> bool) =
    member val Elapsed = TimeSpan.Zero with get, set
    member val Delays = ResizeArray<TimeSpan>()
    member this.Clock () : DateTime = start + this.Elapsed
    member this.Delay (span: TimeSpan) : Async<unit> =
        async {
            this.Delays.Add span
            this.Elapsed <- this.Elapsed + span
            if stop this.Elapsed then raise SimulationOver
        }

/// Fake-YNAB: hält je Monatsaufruf die simulierte Zeit und den Monat fest, dazu die Aufrufe von `GET /months`.
type private FakeYnab(sim: Sim) =
    member val Calls = ResizeArray<TimeSpan * string>()
    member val MonthsCalledAt = ResizeArray<TimeSpan>()
    member val Answer : int -> string -> YnabResult<YnabMonth> = (fun _ month -> Ok (standardMonth month)) with get, set
    member val Known : unit -> YnabResult<string list> = (fun () -> Ok [ "2031-10-01"; "2031-11-01"; "2031-12-01"; "2032-01-01" ]) with get, set
    member this.FetchMonth (_: string) (_: YnabBudgetId) (month: string) : Async<YnabResult<YnabMonth>> =
        async {
            this.Calls.Add((sim.Elapsed, month))
            return this.Answer this.Calls.Count month
        }
    member this.FetchMonths (_: string) (_: YnabBudgetId) : Async<YnabResult<string list>> =
        async {
            this.MonthsCalledAt.Add sim.Elapsed
            return this.Known ()
        }

let private access () = async { return Ok { Token = "token"; Budget = YnabBudgetId "budget" } : Result<YnabAccess, Server.YnabTarget.NoTarget> }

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

let private emptyLedger = ledgerOf []

/// Eine eigene Datenbank mit dem Schema wie beim Start.
let private anchorDb () =
    let conn, connect = BudgetEventsFixture.isolatedDb ()
    Budgeting.Persistence.createYnabReferenceSchemaOn conn
    conn, connect

let private portOf connect (fake: FakeYnab) ledger : ReferencePort =
    referencePortWith connect access fake.FetchMonth fake.FetchMonths ledger

/// Ein Anker-Lauf zur simulierten Zeit, mit Log.
let private anchorRun (port: ReferencePort) (sim: Sim) : AnchorOutcome * string list =
    let logged = ResizeArray<string>()
    let outcome = anchorStep port.Anchor berlin sim.Clock sim.Delay logged.Add |> run
    outcome, List.ofSeq logged

let private never = fun (_: TimeSpan) -> false

let private count (conn: SqliteConnection) (sql: string) : int64 = conn.ExecuteScalar<int64> sql

let private anchorEvents = "SELECT COUNT(*) FROM events WHERE event_type = 'BudgetAnchoredFromYnab'"

let private latestAnchor (conn: SqliteConnection) : BudgetAnchor =
    match Budgeting.Persistence.queryLatestAnchorOn conn with
    | Ok (Some anchor) -> anchor
    | Ok None -> failtest "Anker erwartet"
    | Error message -> failtest message

/// Hält im Monats-Stream die Übernahme mit YNABs Zugewiesen fest, wie die Übernahme im Hintergrund.
let private takeOver (conn: SqliteConnection) (month: YnabMonth) : unit =
    match Budgeting.Events.monthIdOf month.Month with
    | Error message -> failtest message
    | Ok monthId ->
        let events = Server.Budgeting.Assignments.takeoverEvents monthId [] month |> List.map (fun e -> december, e)
        Budgeting.Persistence.appendOn conn (Budgeting.Events.MonthStream monthId) events |> ignore

// ============================================
// Reine Regeln: Anker bauen und nachführen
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
        testCase "die fünf Werte der Rückrechnung ergeben C(A): YNAB meldet für A 0, B weist 200 zu, B+1 140, L = B+2 meldet −40, C(A) = 300" <| fun () ->
            let months =
                [ ynabMonth "2031-11-01" 0L [ category k "Essen" 0L 0L 0L; inflowCategory 0L ]
                  ynabMonth "2031-12-01" 0L [ category k "Essen" 200000L 0L 200000L; inflowCategory 0L ]
                  ynabMonth "2032-01-01" 0L [ category k "Essen" 140000L 0L 340000L; inflowCategory 0L ]
                  ynabMonth "2032-02-01" -40000L [ category k "Essen" 0L 0L 340000L; inflowCategory 0L ] ]
            match anchorOf december months with
            | Error reason -> failtest reason
            | Ok anchor ->
                let d = anchor.Derivation
                Expect.equal anchor.EndOfMonthToBeBudgeted 300000L "C(A)"
                Expect.equal (d.ChainEndToBeBudgeted - d.Inflow + d.Assigned - d.Overspent) anchor.EndOfMonthToBeBudgeted "gemeldet(L) − Zuflüsse + Zugewiesen − Überziehungen"
                Expect.equal (d.ChainEnd, d.ChainEndToBeBudgeted, d.Assigned) ("2032-02-01", -40000L, 340000L) "L, gemeldet(L), Zugewiesen"

        testCase "die fünf Werte ergeben C(A) auch mit Zufluss und Überziehungen im Ankermonat und danach" <| fun () ->
            let months = [ "2031-11-01"; "2031-12-01"; "2032-01-01" ] |> List.map standardMonth
            let withInflow =
                months
                |> List.map (fun m ->
                    if m.Month = "2031-12-01" then
                        { m with Categories = m.Categories |> List.map (fun c -> if c.Id = inflowId then inflowCategory 25000L else c) }
                    else m)
            match anchorOf december months, anchorOf december withInflow with
            | Ok plain, Ok inflow ->
                for anchor in [ plain; inflow ] do
                    let d = anchor.Derivation
                    Expect.equal (d.ChainEndToBeBudgeted - d.Inflow + d.Assigned - d.Overspent) anchor.EndOfMonthToBeBudgeted "Rückrechnung"
                Expect.equal plain.EndOfMonthToBeBudgeted 100000L "C(November)"
                Expect.equal plain.Derivation.Overspent -7000L "Unkategorisiertes −7 im November"
                Expect.equal inflow.Derivation.Inflow 25000L "Zufluss im Dezember"
                Expect.equal inflow.EndOfMonthToBeBudgeted 75000L "derselbe Stand von L, ein Zufluss danach senkt C(A)"
            | Error reason, _
            | _, Error reason -> failtest reason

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
// Der Anker-Lauf
// ============================================

let private runTests =
    testList "Anker-Lauf" [
        testCase "ohne Anker für den November hängt der Lauf genau einen Anker mit allen Werten an" <| fun () ->
            let conn, connect = anchorDb ()
            use _ = conn
            let sim = Sim(december, never)
            let fake = FakeYnab(sim)
            let ledger = ledgerOf [ Some k, "2031-11-05", -40000L; Some inflowId, "2031-11-01", 200000L; None, "2031-11-20", -7000L ]
            takeOver conn (standardMonth "2031-11-01")
            let outcome, _ = anchorRun (portOf connect fake ledger) sim
            Expect.equal outcome (AnchorOutcome.Anchored "2031-11-01") "angehängt"
            Expect.equal (count conn anchorEvents) 1L "genau ein Ereignis"
            Expect.equal
                (conn.QuerySingle<string>("SELECT stream_id FROM events WHERE event_type = 'BudgetAnchoredFromYnab'"))
                "budgeting:anchor:2031-11"
                "eigener Stream"
            let anchor = latestAnchor conn
            Expect.equal anchor.Month "2031-11-01" "Monat A"
            Expect.equal anchor.ReadAt (december + TimeSpan.FromSeconds 180.0) "Zeitpunkt des Lesens"
            Expect.equal anchor.InflowCategoryId inflowId "Inflow-Id"
            Expect.equal anchor.EndOfMonthToBeBudgeted 100000L "C(A)"
            Expect.equal
                anchor.Derivation
                { ChainEnd = "2032-01-01"; ChainEndToBeBudgeted = 43000L; Inflow = 0L; Assigned = 50000L; Overspent = -7000L }
                "die fünf Werte der Rückrechnung"
            Expect.equal
                (anchor.Categories |> List.map (fun c -> c.Id, c.Name, c.Available) |> List.sort)
                ([ k, "Essen", 60000L; k2, "Urlaub", 30000L; k3, "Alt", 5000L ] |> List.sort)
                "alle nicht-internen Kategorien, auch ausgeblendet und gelöscht"
            Expect.equal anchor.Uncategorized -7000L "YNABs Wert für Unkategorisiertes"
            Expect.equal
                anchor.Totals
                { Activity = Map.ofList [ k, -40000L ]; Assigned = Map.ofList [ k, 100000L; k2, 0L; k3, 0L ]; Inflow = 200000L; Uncategorized = -7000L }
                "Bezugssummen aus Kassenbuch und Soll"

        testCase "bei L = laufender + 2 liest der Lauf L, den November bis Januar und L erneut, und die Rückrechnung im Anker endet bei L" <| fun () ->
            let conn, connect = anchorDb ()
            use _ = conn
            let sim = Sim(december, never)
            let fake = FakeYnab(sim)
            fake.Known <- fun () -> Ok [ "2031-11-01"; "2031-12-01"; "2032-01-01"; "2032-02-01" ]
            fake.Answer <-
                fun _ month ->
                    match month with
                    | "2031-11-01" -> Ok (ynabMonth month 0L [ category k "Essen" 0L 0L 0L; inflowCategory 0L ])
                    | "2031-12-01" -> Ok (ynabMonth month 0L [ category k "Essen" 200000L 0L 200000L; inflowCategory 0L ])
                    | "2032-01-01" -> Ok (ynabMonth month 0L [ category k "Essen" 140000L 0L 340000L; inflowCategory 0L ])
                    | _ -> Ok (ynabMonth month -40000L [ category k "Essen" 0L 0L 340000L; inflowCategory 0L ])
            let outcome, _ = anchorRun (portOf connect fake emptyLedger) sim
            Expect.equal outcome (AnchorOutcome.Anchored "2031-11-01") "angehängt"
            Expect.equal
                (fake.Calls |> Seq.map snd |> List.ofSeq)
                [ "2032-02-01"; "2031-11-01"; "2031-12-01"; "2032-01-01"; "2032-02-01" ]
                "L, A bis L−1, L erneut"
            let anchor = latestAnchor conn
            Expect.equal
                anchor.Derivation
                { ChainEnd = "2032-02-01"; ChainEndToBeBudgeted = -40000L; Inflow = 0L; Assigned = 340000L; Overspent = 0L }
                "die Rückrechnung ab L = Februar"
            Expect.equal anchor.EndOfMonthToBeBudgeted 300000L "C(A)"

        testCase "Lesart von L: mit einer Überziehung von −50 im laufenden Monat trägt der Anker mit L = laufender + 1 und + 2 dasselbe C(A) der Kette" <| fun () ->
            // C(November) = 300, Dezember weist 200 zu und gibt 250 aus: C(Dezember) = 100, C(Januar) = 100 − 50 = 50.
            let answer (_: int) (month: string) =
                match month with
                | "2031-11-01" -> Ok (ynabMonth month 0L [ category k "Essen" 0L 0L 0L; inflowCategory 0L ])
                | "2031-12-01" -> Ok (ynabMonth month -50000L [ category k "Essen" 200000L -250000L -50000L; inflowCategory 0L ])
                | _ -> Ok (ynabMonth month 50000L [ category k "Essen" 0L 0L 0L; inflowCategory 0L ])
            let endOfMonthWith (known: string list) =
                let conn, connect = anchorDb ()
                use _ = conn
                let sim = Sim(december, never)
                let fake = FakeYnab(sim)
                fake.Known <- fun () -> Ok known
                fake.Answer <- answer
                anchorRun (portOf connect fake emptyLedger) sim |> ignore
                (latestAnchor conn).EndOfMonthToBeBudgeted
            let one = endOfMonthWith [ "2031-11-01"; "2031-12-01"; "2032-01-01" ]
            let two = endOfMonthWith [ "2031-11-01"; "2031-12-01"; "2032-01-01"; "2032-02-01" ]
            Expect.equal one 300000L "L = laufender + 1"
            Expect.equal two 300000L "L = laufender + 2 mit leerem Zwischenmonat"

        testCase "gemischter Stand: weicht die zweite Lesung von L ab, entsteht kein Anker, das Log nennt den Grund und die nächste Prüfung am selben Tag läuft erneut" <| fun () ->
            let conn, connect = anchorDb ()
            use _ = conn
            Budgeting.Persistence.holdYnabReferenceOn conn { Months = [ standardMonth "2031-12-01" ]; FetchedAt = december.AddDays -1.0; ChainEnd = Some "2032-01-01" }
            let sim = Sim(december, fun elapsed -> elapsed >= TimeSpan.FromHours 7.0)
            let fake = FakeYnab(sim)
            // Der vierte Monatsaufruf ist die zweite Lesung von L im ersten Lauf.
            fake.Answer <- fun call month -> if call = 4 then Ok { standardMonth month with ToBeBudgeted = eur 1000L } else Ok (standardMonth month)
            let logged = ResizeArray<string>()
            try
                runWith (portOf connect fake emptyLedger) berlin sim.Clock sim.Delay logged.Add |> run
            with SimulationOver -> ()
            Expect.equal fake.MonthsCalledAt.Count 2 "zwei Läufe am selben Tag"
            Expect.isGreaterThanOrEqual fake.MonthsCalledAt[1] (TimeSpan.FromHours 6.0) "der zweite bei der nächsten Prüfung"
            Expect.exists logged (fun l -> l.Contains "kein Anker entstanden" && l.Contains "2032-01-01" && l.Contains "während des Lesens geändert") "Grund im Log"
            Expect.equal (count conn anchorEvents) 1L "nur der zweite Lauf hängt an"

        testCase "derselbe Stand erzeugt keinen zweiten Anker, ein geändertes Verfügbar oder C(A) einen neuen, eine Zuweisung nur in L keinen" <| fun () ->
            let conn, connect = anchorDb ()
            use _ = conn
            let sim = Sim(december, never)
            let fake = FakeYnab(sim)
            let port = portOf connect fake emptyLedger
            Expect.equal (fst (anchorRun port sim)) (AnchorOutcome.Anchored "2031-11-01") "erster Anker"
            Expect.equal (fst (anchorRun port sim)) (AnchorOutcome.Unchanged "2031-11-01") "derselbe Stand"
            Expect.equal (count conn anchorEvents) 1L "kein zweites Ereignis"
            // Im Januar (L) 10 zugewiesen: YNAB meldet für L 10 weniger, C(A) bleibt.
            fake.Answer <-
                fun _ month ->
                    if month = "2032-01-01" then
                        Ok (ynabMonth month 33000L [ category k "Essen" 10000L 0L 100000L; inflowCategory 0L; uncategorizedCategory 0L 0L; { category k2 "Urlaub" 0L 0L 30000L with Hidden = true }; { category k3 "Alt" 0L 0L 5000L with Deleted = true } ])
                    else Ok (standardMonth month)
            Expect.equal (fst (anchorRun port sim)) (AnchorOutcome.Unchanged "2031-11-01") "nur L geändert"
            Expect.equal (count conn anchorEvents) 1L "kein neues Ereignis"
            Expect.equal (latestAnchor conn).Derivation.ChainEndToBeBudgeted 43000L "die Rückrechnung beschreibt den Lesezeitpunkt des Ankers"
            // Eine späte Buchung im November: Verfügbar(K) 55 statt 60, C(A) unverändert.
            fake.Answer <-
                fun _ month ->
                    let m = standardMonth month
                    Ok { m with Categories = m.Categories |> List.map (fun c -> if c.Id = k then { c with Available = eur (toMilliunits c.Available - 5000L) } else c) }
            Expect.equal (fst (anchorRun port sim)) (AnchorOutcome.Anchored "2031-11-01") "Verfügbar geändert"
            Expect.equal (count conn anchorEvents) 2L "neues Ereignis"
            Expect.equal ((latestAnchor conn).Categories |> List.find (fun c -> c.Id = k)).Available 55000L "das Lesen liefert den neuen"
            // Ein Zufluss im Dezember: C(Januar) gleich gemeldet, C(A) 25 niedriger.
            fake.Answer <-
                fun _ month ->
                    let m = standardMonth month
                    let m = { m with Categories = m.Categories |> List.map (fun c -> if c.Id = k then { c with Available = eur (toMilliunits c.Available - 5000L) } else c) }
                    if month = "2031-12-01" then
                        Ok { m with Categories = m.Categories |> List.map (fun c -> if c.Id = inflowId then inflowCategory 25000L else c) }
                    else Ok m
            Expect.equal (fst (anchorRun port sim)) (AnchorOutcome.Anchored "2031-11-01") "C(A) geändert"
            Expect.equal (latestAnchor conn).EndOfMonthToBeBudgeted 75000L "der jüngste gilt"
            Expect.equal (count conn anchorEvents) 3L "drittes Ereignis"

        testCase "trägt L ein Zugewiesen, nennt eine Log-Zeile ohne Betrag den Fall und der Anker ist geschrieben" <| fun () ->
            let conn, connect = anchorDb ()
            use _ = conn
            let sim = Sim(december, never)
            let fake = FakeYnab(sim)
            fake.Answer <-
                fun _ month ->
                    if month = "2032-01-01" then Ok (ynabMonth month 33000L [ category k "Essen" 10000L 0L 100000L; inflowCategory 0L ])
                    else Ok (standardMonth month)
            let outcome, logged = anchorRun (portOf connect fake emptyLedger) sim
            let line = logged |> List.find (fun l -> l.Contains "letzter YNAB-Monat trägt")
            Expect.stringContains line "Zugewiesen, Lesart ungeprüft" "der Fall"
            Expect.isFalse (line.Contains "10000" || line.Contains "33000" || line.Contains "100000") "ohne Betrag"
            Expect.equal outcome (AnchorOutcome.Anchored "2031-11-01") "geschrieben"
            Expect.equal (count conn anchorEvents) 1L "ein Ereignis"

        testCase "liegt L mehr als zwölf Monate hinter dem laufenden, entsteht kein Anker und kein Monat wird gelesen" <| fun () ->
            let conn, connect = anchorDb ()
            use _ = conn
            let sim = Sim(december, never)
            let fake = FakeYnab(sim)
            fake.Known <- fun () -> Ok [ "2031-11-01"; "2031-12-01"; "2033-01-01" ]
            let outcome, _ = anchorRun (portOf connect fake emptyLedger) sim
            let line = anchorLogLine None outcome
            Expect.isEmpty fake.Calls "kein GET /months/{m}"
            Expect.equal (count conn anchorEvents) 0L "kein Ereignis"
            Expect.isTrue (line |> Option.exists (fun l -> l.Contains "kein Anker entstanden" && l.Contains "13 Monate")) "Grund im Log"

        testCase "fehlt die Inflow-Kategorie in einem Monat zwischen A+1 und L, entsteht kein Anker und das Log nennt den Grund" <| fun () ->
            let conn, connect = anchorDb ()
            use _ = conn
            let sim = Sim(december, never)
            let fake = FakeYnab(sim)
            fake.Answer <-
                fun _ month ->
                    let m = standardMonth month
                    if month = "2031-12-01" then Ok { m with Categories = m.Categories |> List.filter (fun c -> c.Id <> inflowId) } else Ok m
            let outcome, _ = anchorRun (portOf connect fake emptyLedger) sim
            Expect.equal (count conn anchorEvents) 0L "kein Ereignis"
            let line = anchorLogLine None outcome |> Option.defaultValue ""
            Expect.stringContains line "kein Anker entstanden" "Satz"
            Expect.stringContains line "Inflow-Kategorie" "Grund"
            Expect.isTrue (anchorRunComplete outcome) "der Lauf gilt als vollständig"

        testCase "die Bezugssummen zählen Buchungen und Soll bis zum Monatsende des Ankermonats, nicht danach" <| fun () ->
            let conn, connect = anchorDb ()
            use _ = conn
            let sim = Sim(december, never)
            let fake = FakeYnab(sim)
            let ledger =
                ledgerOf
                    [ Some k, "2031-10-03", -12000L
                      Some k, "2031-11-30", -8000L
                      Some k, "2031-12-01", -99000L
                      Some inflowId, "2031-10-01", 300000L
                      Some inflowId, "2031-12-02", 77000L
                      None, "2031-10-15", -3000L
                      None, "2031-12-15", -4000L ]
            takeOver conn (ynabMonth "2031-10-01" 0L [ category k "Essen" 30000L 0L 30000L; category k2 "Urlaub" 15000L 0L 15000L ])
            takeOver conn (standardMonth "2031-11-01")
            takeOver conn (ynabMonth "2031-12-01" 0L [ category k "Essen" 999000L 0L 0L ])
            match Budgeting.Persistence.recordDecisionOn conn None december "2031-11-01" MoneyAssigned [ { Budgeting.Persistence.PlannedLine.CategoryId = k2; CategoryName = "Urlaub"; OldAssigned = 0L; NewAssigned = 6000L } ] [] [] with
            | Budgeting.Persistence.Recorded _ -> ()
            | other -> failtest $"{other}"
            anchorRun (portOf connect fake ledger) sim |> ignore
            let totals = (latestAnchor conn).Totals
            Expect.equal totals.Activity[k] -20000L "Oktober und November, nicht Dezember"
            Expect.equal totals.Assigned[k] 130000L "Soll Oktober 30 plus November 100"
            Expect.equal totals.Assigned[k2] 21000L "Soll Oktober 15 plus Entscheidung im November 6"
            Expect.equal totals.Inflow 300000L "Zufluss nur bis November"
            Expect.equal totals.Uncategorized -3000L "Unkategorisiertes nur bis November"
            Expect.isFalse (totals.Activity.ContainsKey inflowId) "die Inflow-Kategorie zählt als Zufluss, nicht als Kategorie"

        // Eine Monatssperre kann der Lauf nicht nehmen: `AnchorPort` und `CommandHandlers.anchorFromYnabWith` bekommen
        // keinen Sperr-Port und rufen weder `MonthGuard` noch `observeMonth`; das sichern die Typen, nicht dieser Test.
        testCase "ein Anker ändert weder das Soll noch offene Rückschreibungen noch die Allgemeine Historie und schreibt keinen YNAB-Stand" <| fun () ->
            let conn, connect = anchorDb ()
            use _ = conn
            takeOver conn (standardMonth "2031-11-01")
            match Budgeting.Persistence.recordDecisionOn conn None december "2031-11-01" MoneyAssigned [ { Budgeting.Persistence.PlannedLine.CategoryId = k; CategoryName = "Essen"; OldAssigned = 100000L; NewAssigned = 120000L } ] [] [] with
            | Budgeting.Persistence.Recorded _ -> ()
            | other -> failtest $"{other}"
            let historyPort : Server.Budgeting.QueryHandlers.HistoryPort =
                { LoadMovements = Budgeting.Persistence.loadMovementsWith connect
                  LoadMonthlyActivity = fun _ _ -> async { return [] }
                  LoadPauseEvents = Budgeting.Persistence.loadPauseEventsWith connect
                  LoadTargetChanges = Budgeting.Persistence.loadTargetChangesWith connect
                  LoadAllPauseEvents = fun () -> Budgeting.Persistence.loadAllPauseEventsWith connect
                  LoadAllTargetChanges = fun () -> Budgeting.Persistence.loadAllTargetChangesWith connect }
            let fold () =
                match Budgeting.Persistence.loadMonthEventsOn conn "2031-11-01" with
                | Ok events -> Server.Budgeting.Assignments.foldMonth events
                | Error message -> failtest message
            let foldBefore = fold ()
            let historyBefore = Server.Budgeting.QueryHandlers.budgetHistory historyPort true |> run
            Expect.isSome (Server.Budgeting.Assignments.stateOf foldBefore k).Open "die Rückschreibung ist offen"
            let sim = Sim(december, never)
            let outcome, _ = anchorRun (portOf connect (FakeYnab(sim)) emptyLedger) sim
            Expect.equal outcome (AnchorOutcome.Anchored "2031-11-01") "angehängt"
            Expect.equal (fold ()) foldBefore "Soll und offene Rückschreibung unverändert"
            Expect.equal (Server.Budgeting.QueryHandlers.budgetHistory historyPort true |> run) historyBefore "Allgemeine Historie unverändert"
            Expect.equal (count conn "SELECT COUNT(*) FROM ynab_month_snapshot") 0L "kein YNAB-Stand"
            Expect.equal (count conn "SELECT COUNT(*) FROM ynab_month_snapshot_categories") 0L "kein YNAB-Stand je Kategorie"

        testCase "ein vollständiger Lauf ruft fünf Mal, eine zweite Prüfung am selben Berliner Tag nicht, am nächsten Tag wieder" <| fun () ->
            let conn, connect = anchorDb ()
            use _ = conn
            Budgeting.Persistence.holdYnabReferenceOn conn { Months = [ standardMonth "2031-12-01" ]; FetchedAt = december.AddDays -1.0; ChainEnd = Some "2032-01-01" }
            let sim = Sim(december, fun elapsed -> elapsed >= TimeSpan.FromHours 20.0)
            let fake = FakeYnab(sim)
            try
                runWith (portOf connect fake emptyLedger) berlin sim.Clock sim.Delay ignore |> run
            with SimulationOver -> ()
            let firstRun = fake.Calls |> Seq.filter (fun (at, _) -> at < TimeSpan.FromHours 1.0) |> Seq.map snd |> List.ofSeq
            Expect.equal firstRun [ "2032-01-01"; "2031-11-01"; "2031-12-01"; "2032-01-01" ] "L, A bis L−1, L erneut"
            Expect.isGreaterThan fake.MonthsCalledAt[0] TimeSpan.Zero "Abstand vor GET /months"
            fake.Calls |> Seq.pairwise |> Seq.iter (fun ((a, _), (b, _)) -> Expect.isGreaterThanOrEqual b (a + fetchSpacing) "Abstand")
            // Prüfungen alle 6 Stunden ab 10 Uhr Berlin: 16 und 22 Uhr am selben Tag ohne Aufruf, 4 Uhr am Folgetag mit.
            Expect.equal fake.MonthsCalledAt.Count 2 "GET /months einmal je Tag"
            Expect.equal fake.Calls.Count 8 "je Tag vier Monatsaufrufe"
            Expect.isGreaterThan fake.MonthsCalledAt[1] (TimeSpan.FromHours 18.0) "erst am nächsten Berliner Tag"
            Expect.equal (count conn anchorEvents) 1L "derselbe Stand am nächsten Tag: kein zweiter Anker"

        testCase "nach 429 läuft der Anker am selben Tag erneut, frühestens nach der Wartezeit aus nextDelay" <| fun () ->
            let conn, connect = anchorDb ()
            use _ = conn
            Budgeting.Persistence.holdYnabReferenceOn conn { Months = [ standardMonth "2031-12-01" ]; FetchedAt = december.AddDays -1.0; ChainEnd = Some "2032-01-01" }
            let sim = Sim(december, fun elapsed -> elapsed >= TimeSpan.FromHours 1.0)
            let fake = FakeYnab(sim)
            fake.Answer <- fun call month -> if call = 2 then Error (YnabError.RateLimitExceeded 60) else Ok (standardMonth month)
            let logged = ResizeArray<string>()
            try
                runWith (portOf connect fake emptyLedger) berlin sim.Clock sim.Delay logged.Add |> run
            with SimulationOver -> ()
            Expect.equal fake.MonthsCalledAt.Count 2 "zwei Läufe"
            Expect.isGreaterThanOrEqual (fake.MonthsCalledAt[1] - fake.MonthsCalledAt[0]) (nextDelay TakeoverOutcome.RateLimited) "frühestens nach nextDelay"
            Expect.contains sim.Delays (nextDelay TakeoverOutcome.RateLimited) "die Schleife wartet nextDelay"
            Expect.contains logged "YNAB-Anker: Rate-Grenze erreicht, nächster Versuch in 15 Minuten" "Log"
            Expect.equal (count conn anchorEvents) 1L "der zweite Lauf hängt an"

        testCase "scheitert die fällige Referenz an YNAB mit 429, läuft in dieser Prüfung kein Anker, bei der nächsten Prüfung laufen Referenz und Anker und der Anker hängt an" <| fun () ->
            // Ohne gehaltene Referenz ist sie fällig. Der erste Monatsaufruf ist der erste Monat der Referenz.
            let conn, connect = anchorDb ()
            use _ = conn
            let sim = Sim(december, fun elapsed -> elapsed >= TimeSpan.FromHours 2.0)
            let fake = FakeYnab(sim)
            fake.Answer <- fun call month -> if call = 1 then Error (YnabError.RateLimitExceeded 60) else Ok (standardMonth month)
            try
                runWith (portOf connect fake emptyLedger) berlin sim.Clock sim.Delay ignore |> run
            with SimulationOver -> ()
            let wait = nextDelay TakeoverOutcome.RateLimited
            Expect.equal
                (fake.MonthsCalledAt |> Seq.filter (fun at -> at < wait) |> Seq.length)
                1
                "in der ersten Prüfung nur GET /months der Referenz, kein Anker-Lauf"
            Expect.equal fake.MonthsCalledAt.Count 3 "nächste Prüfung: GET /months der Referenz und des Ankers"
            Expect.equal (count conn anchorEvents) 1L "der Anker der nächsten Prüfung hängt an"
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
    // Die Lauf-Tests und die Tests zum Festhalten und Lesen arbeiten je auf einer eigenen Datenbank
    // (`BudgetEventsFixture.isolatedDb`), die reinen Tests ohne.
    testList "Budget: Anker aus YNABs Vormonat" [ domainTests; runTests; persistenceTests ]
