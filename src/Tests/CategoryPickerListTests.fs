module CategoryPickerListTests

// Die Kategorie-Picker lesen BBs Kategorienliste (budgeting-h5n8x, ADR 0111 Punkt 5): `Api.categoryPickerWith` auf einer
// eigenen In-Memory-Datenbank je Fall. Die Funktion hat weder Settings noch einen YNAB-Port: sie kann YNAB nicht
// erreichen, gleich ob ein Token eingerichtet ist. Verfügbar und Zu verteilen kommen aus dem Lesepfad der Budget-Seite.
// Alle Namen und Ids sind erfunden.

open System
open Expecto
open Shared.Domain
open Shared.Budgeting
open Server.Budgeting
open Server.Budgeting.CategoryList

do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }
let private run (a: Async<'T>) = Async.RunSynchronously a
let private berlin = TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin"

let private monthCounter = ref 0

/// Ein eigener laufender Monat je Fall, weit in der Zukunft: `MonthGuard` gilt prozessweit je Monat. Liefert den
/// Zeitpunkt mitten im Monat (UTC) und den Monat.
let private freshNow () : DateTime * string =
    let i = Threading.Interlocked.Increment monthCounter
    let year, month = 4000 + i / 12, i % 12 + 1
    DateTime(year, month, 15, 12, 0, 0, DateTimeKind.Utc), $"{year}-{(string month).PadLeft(2, '0')}-01"

let private group (id: Guid) (name: string) (position: int) : ListedGroup =
    { Id = id; Name = name; Position = position; HiddenInYnab = false; DeletedInYnab = false }

let private category (groupId: Guid) (position: int) (id: Guid) (name: string) : ListedCategory =
    { Id = YnabCategoryId id
      GroupId = Some groupId
      Name = name
      Kind = Normal
      Position = position
      HiddenInYnab = false
      DeletedInYnab = false }

let private fill (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection) (rows: ListedGroup list * ListedCategory list) =
    use conn = connect ()
    upsertOn conn rows

/// Ein Kassenbuch ohne Buchung; der Zähler belegt, ob es gelesen wurde.
let private emptyLedger () : CommandHandlers.LedgerActivityPort * int ref =
    let calls = ref 0
    { LoadMonthlyActivity = fun _ _ -> async { calls.Value <- calls.Value + 1; return Map.empty }
      LoadFirstEntryDate = fun () -> async { calls.Value <- calls.Value + 1; return None } },
    calls

/// Hält `raw` als gespeicherten Stand auf der Datenbank hinter `connect` fest, ohne Ereignis.
let private holdStand (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection) (fetchedAt: DateTime) (raw: YnabMonth) =
    use conn = connect ()
    if conn.State <> Data.ConnectionState.Open then conn.Open()
    use tx = conn.BeginTransaction()
    Budgeting.Persistence.writeYnabMonthSnapshotOn conn tx { Raw = raw; FetchedAt = fetchedAt; Validity = Domain.SnapshotValidity.Current }
    tx.Commit()

let private entries (result: YnabResult<YnabCategory list>) =
    match result with
    | Ok categories -> categories
    | Error e -> failtest $"Optionen erwartet: {e}"

let private internalGroup = Guid.Parse "5e1ec700-0000-7000-8000-000000000001"
let private alltag = Guid.Parse "5e1ec700-0000-7000-8000-000000000002"
let private freizeit = Guid.Parse "5e1ec700-0000-7000-8000-000000000003"
let private rta = Guid.Parse "5e1ec700-0000-7000-8000-000000000011"
let private lebensmittel = Guid.Parse "5e1ec700-0000-7000-8000-000000000021"
let private drogerie = Guid.Parse "5e1ec700-0000-7000-8000-000000000022"
let private apotheke = Guid.Parse "5e1ec700-0000-7000-8000-000000000023"
let private kino = Guid.Parse "5e1ec700-0000-7000-8000-000000000031"
let private sport = Guid.Parse "5e1ec700-0000-7000-8000-000000000032"

[<Tests>]
let pickerTests =
    testList "Kategorie-Picker aus BBs Kategorienliste" [
        testCase "ohne Stand und ohne YNAB kommen die Kategorien der Liste mit Gruppennamen in ihrer Folge, ohne Verfügbar" <| fun () ->
            let anchor, connect = CategoryLayoutFixture.isolated ()
            use _ = anchor
            let now, monthKey = freshNow ()
            fill
                connect
                ([ group internalGroup "Internal Master Category" 0; group alltag "Alltag" 1; group freizeit "Freizeit" 2 ],
                 [ { category internalGroup 0 rta "Inflow: Ready to Assign" with Kind = ReadyToAssign }
                   category alltag 0 lebensmittel "Lebensmittel"
                   category alltag 1 drogerie "Drogerie"
                   category freizeit 0 kino "Kino" ])
            let ledger, ledgerCalls = emptyLedger ()

            let options = Server.Api.categoryPickerWith connect Server.Api.liveLedgerInputPort ledger now berlin |> run |> entries

            Expect.equal
                options
                [ { Id = YnabCategoryId rta; Name = "Inflow: Ready to Assign"; GroupName = "Internal Master Category"; Available = None; Hidden = false }
                  { Id = YnabCategoryId lebensmittel; Name = "Lebensmittel"; GroupName = "Alltag"; Available = None; Hidden = false }
                  { Id = YnabCategoryId drogerie; Name = "Drogerie"; GroupName = "Alltag"; Available = None; Hidden = false }
                  { Id = YnabCategoryId kino; Name = "Kino"; GroupName = "Freizeit"; Available = None; Hidden = false } ]
                "die Liste in ihrer Folge"
            Expect.equal ledgerCalls.Value 0 "ohne Stand wird nichts gelesen"
            match Budgeting.Persistence.loadYnabMonthSnapshotOn anchor monthKey with
            | Ok found -> Expect.isNone found "kein Stand geschrieben"
            | Error e -> failtest e
            Expect.equal (Budgeting.Persistence.loadMonthEventsOn anchor monthKey) (Ok []) "keine Beobachtung, keine Übernahme"

        testCase "mit Stand, Soll und Buchung tragen die Kategorien dasselbe Verfügbar wie die Budget-Seite, Ready to Assign dasselbe Zu verteilen" <| fun () ->
            let anchor, connect = CategoryLayoutFixture.isolated ()
            use _ = anchor
            let now, monthKey = freshNow ()
            let hidden = Guid.NewGuid()
            let monthCategory id name assigned activity available isHidden : YnabMonthCategory =
                { Id = id
                  Name = name
                  GroupName = "Alltag"
                  GroupId = Some alltag
                  Assigned = eur assigned
                  Activity = eur activity
                  Available = eur available
                  Target = None
                  Hidden = isHidden
                  Deleted = false
                  Internal = false }
            let raw : YnabMonth =
                { Month = monthKey
                  ToBeBudgeted = eur 100m
                  Categories = [ monthCategory lebensmittel "Lebensmittel" 30m -10m 45m false; monthCategory hidden "Ausgeblendet" 0m 0m 7m true ] }
            // Der gespeicherte Stand des Monats, dann BBs Soll 40 statt der 30 im Stand.
            holdStand connect now raw
            let destination = CommandHandlers.OnlyInBb (fun _ -> async { return Ok raw })
            match CommandHandlers.assignMoneyIn connect destination (romanAt now) monthKey { CategoryId = lebensmittel; Assigned = eur 40m; CommandId = None } |> run with
            | Ok (Ok _) -> ()
            | other -> failtest $"Zuweisen erwartet: {other}"
            // Eine Buchung im Kassenbuch: −25 € auf Lebensmittel im Monat.
            let day = DateTime.ParseExact(monthKey, "yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture)
            let ledger : CommandHandlers.LedgerActivityPort =
                { LoadMonthlyActivity = fun _ _ -> async { return Map.ofList [ lebensmittel, [ day, eur -25m ] ] }
                  LoadFirstEntryDate = fun () -> async { return Some day } }
            fill
                connect
                ([ group internalGroup "Internal Master Category" 0; group alltag "Alltag" 1 ],
                 [ { category internalGroup 0 rta "Inflow: Ready to Assign" with Kind = ReadyToAssign }
                   category alltag 0 lebensmittel "Lebensmittel"
                   { category alltag 1 hidden "Ausgeblendet" with HiddenInYnab = true } ])

            let options = Server.Api.categoryPickerWith connect Server.Api.liveLedgerInputPort ledger now berlin |> run |> entries
            // Ohne Anker liest die Seite den gespeicherten Stand.
            let source : QueryHandlers.RunningChainSource =
                { Port =
                    { LoadAnchor = fun () -> async { return Ok None }
                      LoadTotals = fun _ _ _ _ -> failwith "ohne Anker keine Summen"
                      LoadBbMonths = fun _ _ -> failwith "ohne Anker keine Monate"
                      LoadUncategorizedCounts = fun _ -> async { return Ok Map.empty } }
                  CurrentMonth = monthKey }
            let page =
                match QueryHandlers.budgetMonthWithoutYnab source ledger connect monthKey |> run with
                | Ok month -> month
                | Error e -> failtest $"Monat erwartet: {e}"
            let onPage id = page.Groups |> List.collect (fun g -> g.Categories) |> List.find (fun c -> c.Id = id)

            Expect.equal
                (options |> List.map (fun c -> c.Name, c.Available, c.Hidden))
                [ "Inflow: Ready to Assign", Some (eur 90m), false
                  "Lebensmittel", Some (eur 40m), false
                  "Ausgeblendet", Some (eur 7m), false ]
                "Vortrag 25 + Soll 40 − 25; Zu verteilen 100 − (40 − 30); die in YNAB ausgeblendete mit ihrem Wert, nicht ausgeblendet"
            Expect.equal (Some (onPage lebensmittel).Available) (options |> List.find (fun c -> c.Name = "Lebensmittel")).Available "wie die Budget-Seite"
            Expect.equal (Some page.ToBeBudgeted) (options |> List.find (fun c -> c.Name = "Inflow: Ready to Assign")).Available "Zu verteilen wie die Budget-Seite"

        // budgeting-tehy1: das Merkmal „ausgeblendet“ aus YNAB zählt nicht mehr, die Option ist nie ausgeblendet.
        testCase "im Picker stehen von allen Fällen genau die in YNAB ausgeblendete und Inflow: Ready to Assign" <| fun () ->
            let anchor, connect = CategoryLayoutFixture.isolated ()
            use _ = anchor
            let now, _ = freshNow ()
            let deactivatedGroup, deletedGroup = Guid.NewGuid(), Guid.NewGuid()
            let deactivated, inDeactivatedGroup, hidden, deleted, inDeletedGroup, uncategorized, other =
                Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()
            fill
                connect
                ([ group internalGroup "Internal Master Category" 0
                   group alltag "Alltag" 1
                   group deactivatedGroup "Deaktivierte Gruppe" 2
                   { group deletedGroup "Gelöschte Gruppe" 3 with DeletedInYnab = true } ],
                 [ { category internalGroup 0 rta "Inflow: Ready to Assign" with Kind = ReadyToAssign }
                   { category internalGroup 1 uncategorized "Uncategorized" with Kind = Uncategorized }
                   { category internalGroup 2 other "Deferred Income SubCategory" with Kind = OtherInternal }
                   category alltag 0 deactivated "Deaktiviert"
                   { category alltag 1 hidden "Ausgeblendet" with HiddenInYnab = true }
                   { category alltag 2 deleted "Gelöscht" with DeletedInYnab = true }
                   category deactivatedGroup 0 inDeactivatedGroup "In deaktivierter Gruppe"
                   category deletedGroup 0 inDeletedGroup "In gelöschter Gruppe" ])
            do
                use conn = connect ()
                Budgeting.Persistence.setCategoryActiveOn conn deactivated false now
                Budgeting.Persistence.setCategoryGroupActiveOn conn deactivatedGroup false now
            let ledger, _ = emptyLedger ()

            let options = Server.Api.categoryPickerWith connect Server.Api.liveLedgerInputPort ledger now berlin |> run |> entries

            Expect.equal
                options
                [ { Id = YnabCategoryId rta; Name = "Inflow: Ready to Assign"; GroupName = "Internal Master Category"; Available = None; Hidden = false }
                  { Id = YnabCategoryId hidden; Name = "Ausgeblendet"; GroupName = "Alltag"; Available = None; Hidden = false } ]
                "genau diese zwei"

        testCase "eine Gruppe mit gemerkter Reihenfolge folgt BB, eine ohne der Liste, die Gruppen stehen in der Folge der Liste" <| fun () ->
            let anchor, connect = CategoryLayoutFixture.isolated ()
            use _ = anchor
            let now, _ = freshNow ()
            let loose = Guid.NewGuid()
            fill
                connect
                ([ group freizeit "Freizeit" 0; group alltag "Alltag" 1 ],
                 [ category freizeit 0 kino "Kino"
                   category freizeit 1 sport "Sport"
                   category alltag 0 lebensmittel "Lebensmittel"
                   category alltag 1 drogerie "Drogerie"
                   category alltag 2 apotheke "Apotheke"
                   { category alltag 0 loose "Ohne Gruppe" with GroupId = None } ])
            do
                use conn = connect ()
                Budgeting.Persistence.saveCategoryOrderOn conn alltag [ apotheke; lebensmittel ] now
            let ledger, _ = emptyLedger ()

            let options = Server.Api.categoryPickerWith connect Server.Api.liveLedgerInputPort ledger now berlin |> run |> entries

            Expect.equal
                (options |> List.map (fun c -> c.Name))
                [ "Kino"; "Sport"; "Apotheke"; "Lebensmittel"; "Drogerie"; "Ohne Gruppe" ]
                "Freizeit wie die Liste, Alltag nach BB, ohne Gruppe am Ende"

        // Der laufende Monat ist der Berliner Kalendermonat: am letzten Tag eines Monats um 23:30 UTC ist in Berlin schon
        // der Folgemonat. Eigenes Jahr 3999, damit kein Monat mit `freshNow` geteilt wird.
        testCase "kurz vor Mitternacht UTC am Monatsende zeigt der Picker das Verfügbar des Berliner Folgemonats" <| fun () ->
            let anchor, connect = CategoryLayoutFixture.isolated ()
            use _ = anchor
            let now = DateTime(3999, 1, 31, 23, 30, 0, DateTimeKind.Utc)
            let raw : YnabMonth =
                { Month = "3999-02-01"
                  ToBeBudgeted = eur 100m
                  Categories =
                    [ { Id = lebensmittel
                        Name = "Lebensmittel"
                        GroupName = "Alltag"
                        GroupId = Some alltag
                        Assigned = eur 0m
                        Activity = eur 0m
                        Available = eur 45m
                        Target = None
                        Hidden = false
                        Deleted = false
                        Internal = false } ] }
            holdStand connect now raw
            fill
                connect
                ([ group internalGroup "Internal Master Category" 0; group alltag "Alltag" 1 ],
                 [ { category internalGroup 0 rta "Inflow: Ready to Assign" with Kind = ReadyToAssign }
                   category alltag 0 lebensmittel "Lebensmittel" ])
            let ledger, _ = emptyLedger ()

            let options = Server.Api.categoryPickerWith connect Server.Api.liveLedgerInputPort ledger now berlin |> run |> entries

            Expect.equal
                (options |> List.map (fun c -> c.Name, c.Available))
                [ "Inflow: Ready to Assign", Some (eur 100m); "Lebensmittel", Some (eur 45m) ]
                "der Stand des Februars, nicht der fehlende des Januars"

        testCase "eine leere Liste ergibt keine Optionen" <| fun () ->
            let anchor, connect = CategoryLayoutFixture.isolated ()
            use _ = anchor
            let now, _ = freshNow ()
            let ledger, _ = emptyLedger ()
            Expect.equal (Server.Api.categoryPickerWith connect Server.Api.liveLedgerInputPort ledger now berlin |> run) (Ok []) "leer"
    ]

/// Ein Kassenbuch für BBs Kette ohne Buchung.
let private emptyLedgerInput : QueryHandlers.LedgerInputPort =
    { KnownCategories = fun () -> async { return [] }
      MonthlyActivity = fun _ _ -> async { return Map.empty }
      UncategorizedByMonth = fun months -> async { return months |> List.map (fun m -> m, eur 0m) }
      UncategorizedCountByMonth = fun days -> async { return days |> List.map (fun d -> d, 0) }
      InflowFromOutsideByMonth = fun _ -> async { return [] }
      FirstEntryDate = fun () -> async { return None } }

[<Tests>]
let chainTests =
    testList "Kategorie-Picker nach dem Ankermonat" [
        // budgeting-mz7gg, Review: nach dem Ankermonat zeigen die Picker BBs Zahlen aus der Kette wie die Budget-Seite.
        // Der YNAB-Stand des laufenden Monats trägt absichtlich andere Zahlen (Verfügbar 45, Zu verteilen 999).
        // Gegenprobe: in `Api.pickerFiguresOn` (Picker und Deaktivieren auf der Seite Kategorien) `None` statt der Kette,
        // dann kommen die Zahlen aus dem Stand.
        testCase "nach dem Ankermonat kommen Verfügbar und Zu verteilen aus BBs Kette, nicht aus dem YNAB-Stand" <| fun () ->
            let anchor, connect = CategoryLayoutFixture.isolated ()
            use _ = anchor
            let now, monthKey = freshNow ()
            let previous = Domain.monthKeyOf (DateTime.ParseExact(monthKey, "yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture).AddMonths -1)
            fill
                connect
                ([ group internalGroup "Internal Master Category" 0; group alltag "Alltag" 1 ],
                 [ { category internalGroup 0 rta "Inflow: Ready to Assign" with Kind = ReadyToAssign }
                   category alltag 0 lebensmittel "Lebensmittel" ])
            Budgeting.Persistence.appendAnchorOn
                anchor
                { Month = previous
                  ReadAt = now
                  InflowCategoryId = rta
                  EndOfMonthToBeBudgeted = 100000L
                  Derivation = { ChainEnd = monthKey; ChainEndToBeBudgeted = 100000L; Inflow = 0L; Assigned = 0L; Overspent = 0L }
                  Categories = [ { Id = lebensmittel; Name = "Lebensmittel"; Available = 20000L } ]
                  Uncategorized = 0L
                  Totals = Domain.noAnchorTotals }
            do
                use conn = connect ()
                Dapper.SqlMapper.Execute(
                    conn,
                    """INSERT INTO ynab_month_snapshot (month, to_be_budgeted, fetched_at, stale) VALUES (@month, 999000, '2026-12-01', 0);
                       INSERT INTO ynab_month_snapshot_categories
                           (month, category_id, name, group_name, group_id, assigned, activity, available, goal, hidden, deleted, is_internal)
                       VALUES (@month, @id, 'Lebensmittel', 'Alltag', @groupId, 0, 0, 45000, NULL, 0, 0, 0)""",
                    {| month = monthKey; id = string lebensmittel; groupId = string alltag |}
                )
                |> ignore
            let ledger, _ = emptyLedger ()

            let options = Server.Api.categoryPickerWith connect emptyLedgerInput ledger now berlin |> run |> entries

            Expect.equal
                (options |> List.map (fun c -> c.Name, c.Available))
                [ "Inflow: Ready to Assign", Some (eur 100m); "Lebensmittel", Some (eur 20m) ]
                "Zu verteilen 100 und Verfügbar 20 aus der Kette"
    ]

/// Fängt, was der Server ins Fehler-Log schreibt, während `work` läuft.
let private serverLogOf (work: unit -> 'a) : 'a * string =
    let original = Console.Error
    use writer = new IO.StringWriter()
    Console.SetError writer
    try
        let result = work ()
        result, writer.ToString()
    finally
        Console.SetError original

/// Eine Liste mit Ready to Assign und einer Kategorie und ein Stand des Monats mit einer Kategorie, deren Goal `goal`
/// trägt (`null` für keins).
let private listWithSnapshot (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection) (monthKey: string) (goal: string) =
    fill
        connect
        ([ group internalGroup "Internal Master Category" 0; group alltag "Alltag" 1 ],
         [ { category internalGroup 0 rta "Inflow: Ready to Assign" with Kind = ReadyToAssign }
           category alltag 0 lebensmittel "Lebensmittel" ])
    use conn = connect ()
    Dapper.SqlMapper.Execute(
        conn,
        """INSERT INTO ynab_month_snapshot (month, to_be_budgeted, fetched_at, stale) VALUES (@month, 100000, '2026-12-01', 0);
           INSERT INTO ynab_month_snapshot_categories
               (month, category_id, name, group_name, group_id, assigned, activity, available, goal, hidden, deleted, is_internal)
           VALUES (@month, @id, 'Lebensmittel', 'Alltag', @groupId, 0, 0, 45000, @goal, 0, 0, 0)""",
        {| month = monthKey; id = string lebensmittel; groupId = string alltag; goal = goal |}
    )
    |> ignore

/// Ohne Zahlen: jede Option der Liste mit `Available = None`.
let private withoutFigures =
    [ "Inflow: Ready to Assign", None; "Lebensmittel", None ]

[<Tests>]
let unreadableFiguresTests =
    // Geteilt: das Server-Log (`Console.SetError`); die Datenbank ist je Fall eigen.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Kategorie-Picker: Stand des Monats nicht lesbar" [
        testCase "wirft das Lesen des Stands, kommen alle Optionen ohne Verfügbar und das Log nennt nur den Typnamen" <| fun () ->
            let anchor, connect = CategoryLayoutFixture.isolated ()
            use _ = anchor
            let now, monthKey = freshNow ()
            listWithSnapshot connect monthKey null
            do
                use conn = connect ()
                Dapper.SqlMapper.Execute(conn, "DROP TABLE ynab_month_snapshot_categories") |> ignore
            let ledger, _ = emptyLedger ()

            let result, log = serverLogOf (fun () -> Server.Api.categoryPickerWith connect Server.Api.liveLedgerInputPort ledger now berlin |> run)

            Expect.equal (entries result |> List.map (fun c -> c.Name, c.Available)) withoutFigures "Optionen ohne Zahlen"
            Expect.stringContains
                log
                $"Verfügbar {monthKey} für die Kategorie-Picker lesen gescheitert, es geht ohne weiter: SqliteException"
                "Log-Zeile mit dem Typnamen"
            Expect.isFalse (log.Contains "no such table") "kein Text der Ausnahme im Log"

        testCase "liefert das Lesen des Stands einen Fehler, kommen alle Optionen ohne Verfügbar und das Log nennt den Grund" <| fun () ->
            let anchor, connect = CategoryLayoutFixture.isolated ()
            use _ = anchor
            let now, monthKey = freshNow ()
            listWithSnapshot connect monthKey "kein Goal"
            let ledger, _ = emptyLedger ()

            let result, log = serverLogOf (fun () -> Server.Api.categoryPickerWith connect Server.Api.liveLedgerInputPort ledger now berlin |> run)

            Expect.equal (entries result |> List.map (fun c -> c.Name, c.Available)) withoutFigures "Optionen ohne Zahlen"
            Expect.stringContains
                log
                $"YNAB-Stand {monthKey} für die Kategorie-Picker lesen gescheitert, es geht ohne weiter: Goal von {lebensmittel} im YNAB-Stand {monthKey} nicht lesbar"
                "Log-Zeile mit dem Grund"
    ]
