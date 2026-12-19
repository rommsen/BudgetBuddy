module Tests.BudgetWithoutYnabTests

// budgeting-mz7gg, ADR 0107 Nachtrag Stufe 2: Budget-Seite und Übersicht lesen nach dem Ankermonat aus BBs Kette und
// Kategorienliste, ohne YNAB-Ziel (ADR 0112) ohne jeden YNAB-Aufruf, und die Budget-Befehle schreiben ohne Ziel nur in
// BB. Alle Zahlen und Namen sind erfunden.
//
// Die Handler-Tests laufen auf einer eigenen In-Memory-Datenbank (`BudgetEventsFixture.isolatedDb`) mit BBs
// Kategorienliste und Anker, Kassenbuch als Fake. Ohne YNAB-Ziel bekommen die Befehle keinen YNAB-Port
// (`CommandHandlers.OnlyInBb`), ein YNAB-Aufruf ist auf diesem Weg nicht möglich; geprüft wird, dass nichts YNAB-artiges
// in `events` steht (Übernahme, Rückschreibung, Fehlschlag) und nichts offen ist. Muster wie ledger-p4n7c: je Befehl ein
// Handler-Test mit dem Ergebnis in BB.
//
// Stellen, die den Live-Anschluss prüfen (Test-Doktrin Punkt 3), je per Verhalten ohne Ziel (Port-Fabrik wirft):
// - `Api.syncBudgetMonthFor` in „Ohne YNAB-Ziel lesen Monat, Rahmen und Nachziehen …“ (unverändert).
// - `Api.budgetMonthFor` (Monat aus BBs Kette, je ohne Token, ohne Budget und mit Token aus Leerzeichen) in
//   `sharedTests`.
// - `Api.destinationWith` mit `Api.bbChainSourceWith` (Befehl gelingt, Monat aus der Kette mit dem laufenden Monat aus
//   `today`) in „Ohne YNAB-Ziel plant ein Befehl …“; `Api.destinationFor` und `Api.retryFailedTargetsWith` über
//   `Api.assignMoneyWith` mit Erfolg auf einem YNAB-Stand der Datenbank der Anwendung in `sharedTests`. Die Kette der
//   Anwendung (`destinationWith liveRunningChainPort Persistence.getConnection`, `bbChainSource`) prüft der
//   Strukturwächter in `StructureGuardTests`.
// - `QueryHandlers.bbTargetCheckPortWith` (Targets prüfen ohne Ziel) in `sharedTests`.
// - `Api.budgetFrameFor` in `RemotingEndpointNegativeTests` (Rahmen ohne Einrichtung). Die Ablehnung ohne Anker und
//   ohne Stand über `Api.*With` steht in `MoveMoneyTests`, `TargetsApplyTests`, `TargetPauseTests` und
//   `RemotingPipelineTests`.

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

let private food = Guid.Parse "00000000-0000-0000-0000-0000000d0001"
let private rent = Guid.Parse "00000000-0000-0000-0000-0000000d0002"
let private onlyInList = Guid.Parse "00000000-0000-0000-0000-0000000d0003"
let private inflowId = Guid.Parse "00000000-0000-0000-0000-0000000df001"
let private uncategorizedId = Guid.Parse "00000000-0000-0000-0000-0000000df002"
let private everyday = Guid.Parse "00000000-0000-0000-0000-0000000dd001"
let private fixedCosts = Guid.Parse "00000000-0000-0000-0000-0000000dd002"
let private internalGroup = Guid.Parse "00000000-0000-0000-0000-0000000dd003"

let private t0 = DateTime(2031, 11, 20, 9, 0, 0, DateTimeKind.Utc)

/// Ein eigenes Jahr je Test (ab 3700): `MonthGuard` gilt prozessweit je Monat.
let private yearCounter = ref 0

let private freshYear () : int = 3700 + Threading.Interlocked.Increment yearCounter

let private dayOf (key: string) : DateTime =
    DateTime.ParseExact(key, "yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture)

// ============================================
// Fixtures
// ============================================

/// BBs Kategorienliste: Alltag (Essen), Fixkosten (Miete, „Nur in der Liste“) und die beiden internen Kategorien.
let private listRows : CategoryList.ListedGroup list * CategoryList.ListedCategory list =
    let group id name position : CategoryList.ListedGroup =
        { Id = id; Name = name; Position = position; HiddenInYnab = false; DeletedInYnab = false }
    let category id groupId name kind position : CategoryList.ListedCategory =
        { Id = YnabCategoryId id; GroupId = Some groupId; Name = name; Kind = kind; Position = position; HiddenInYnab = false; DeletedInYnab = false }
    [ group everyday "Alltag" 1; group fixedCosts "Fixkosten" 2; group internalGroup "Internal Master Category" 0 ],
    [ category food everyday "Essen" CategoryList.Normal 1
      category rent fixedCosts "Miete" CategoryList.Normal 1
      category onlyInList fixedCosts "Nur in der Liste" CategoryList.Normal 2
      category inflowId internalGroup InflowCategoryName CategoryList.ReadyToAssign 1
      category uncategorizedId internalGroup UncategorizedCategoryName CategoryList.Uncategorized 2 ]

/// Ein Anker für `month` mit Stand am Monatsende `endOfMonth` und Verfügbar je Kategorie aus `available`.
let private anchorOf (month: string) (endOfMonth: int64) (available: (Guid * int64) list) : BudgetAnchor =
    { Month = month
      ReadAt = t0
      InflowCategoryId = inflowId
      EndOfMonthToBeBudgeted = endOfMonth
      Derivation = { ChainEnd = nextMonthKey month; ChainEndToBeBudgeted = endOfMonth; Inflow = 0L; Assigned = 0L; Overspent = 0L }
      Categories = available |> List.map (fun (id, value) -> ({ Id = id; Name = "erfunden"; Available = value } : AnchoredCategory))
      Uncategorized = 0L
      Totals = noAnchorTotals }

/// Eine eigene Datenbank mit Referenzschema, BBs Kategorienliste und dem Anker.
let private bbDb (anchor: BudgetAnchor option) =
    let conn, connect = BudgetEventsFixture.isolatedDb ()
    Budgeting.Persistence.createYnabReferenceSchemaOn conn
    CategoryList.createSchemaOn conn
    CategoryList.upsertOn conn listRows
    anchor |> Option.iter (Budgeting.Persistence.appendAnchorOn conn)
    conn, connect

/// Das Kassenbuch als Fake aus Buchungen (Kategorie oder ohne, Tag, Milliunits): beide Ports, die die Kette und die
/// Seite lesen, aus denselben Buchungen.
let private ledgerOf (entries: (Guid option * string * int64) list) : QueryHandlers.LedgerInputPort * CommandHandlers.LedgerActivityPort =
    let monthOf (day: DateTime) = DateTime(day.Year, day.Month, 1)
    let first () = entries |> List.map (fun (_, day, _) -> dayOf day) |> function [] -> None | days -> Some (List.min days)
    let activity (ids: Guid list) (days: DateTime list) =
        async {
            return
                entries
                |> List.choose (fun (c, day, amount) ->
                    match c with
                    | Some id when List.contains id ids && List.contains (monthOf (dayOf day)) days -> Some (id, monthOf (dayOf day), amount)
                    | _ -> None)
                |> List.groupBy (fun (id, _, _) -> id)
                |> List.map (fun (id, rows) ->
                    id,
                    rows
                    |> List.groupBy (fun (_, month, _) -> month)
                    |> List.map (fun (month, values) -> month, eur (values |> List.sumBy (fun (_, _, v) -> v))))
                |> Map.ofList
        }
    { KnownCategories = fun () -> async { return entries |> List.choose (fun (c, _, _) -> c) |> List.distinct }
      MonthlyActivity = activity
      EntriesNotInYnab = fun () -> async { return [] }
      UncategorizedByMonth =
        fun days ->
            async {
                return
                    days
                    |> List.map (fun month ->
                        month, entries |> List.filter (fun (c, day, _) -> c.IsNone && monthOf (dayOf day) = month) |> List.sumBy (fun (_, _, v) -> v) |> eur)
            }
      UncategorizedCountByMonth =
        fun days ->
            async {
                return
                    days
                    |> List.map (fun month ->
                        month, entries |> List.filter (fun (c, day, _) -> c.IsNone && monthOf (dayOf day) = month) |> List.length)
            }
      InflowFromOutsideByMonth = fun _ -> async { return [] }
      BalancesAtMonthEnds = fun _ -> async { return [] }
      FirstEntryDate = fun () -> async { return first () } },
    { LoadMonthlyActivity = activity; LoadFirstEntryDate = fun () -> async { return first () } }

/// Die Buchungen des Dezembers aus budgeting-v7r2k im Jahr der Buchungen: Essen −58 €, Miete −5 €, ohne Kategorie
/// −152,91 €.
let private overspentDecemberIn (y: int) : (Guid option * string * int64) list =
    [ Some food, $"{y}-12-03", -58000L; Some rent, $"{y}-12-04", -5000L; None, $"{y}-12-05", -152910L ]

let private sourceOf connect (ledger: QueryHandlers.LedgerInputPort) (currentMonth: string) : QueryHandlers.RunningChainSource =
    { Port = QueryHandlers.runningChainPortWith connect ledger; CurrentMonth = currentMonth }

let private categoryIn (month: BudgetMonth) (id: Guid) : BudgetCategory =
    month.Groups |> List.collect (fun g -> g.Categories) |> List.find (fun c -> c.Id = id)

let private readWithout source ledger connect month =
    match QueryHandlers.budgetMonthWithoutYnab source ledger connect month |> run with
    | Ok m -> m
    | Error e -> failtest $"Monat erwartet: {ynabErrorText e}"

/// Die Typen aller Ereignisse des Kontexts `budgeting` in der Datenbank.
let private eventTypes (conn: SqliteConnection) : string list =
    conn.Query<string>("SELECT event_type FROM events WHERE context = 'budgeting' ORDER BY position") |> List.ofSeq

/// Was ohne YNAB-Ziel nie entstehen darf: Übernahme, Echo, Rückschreibung und Fehlschläge nach YNAB.
let private ynabEventTypes =
    set [ "BudgetTakenOverFromYnab"; "AssignmentChangeObservedInYnab"; "AssignmentWrittenBackToYnab"; "AssignmentWriteBackFailed"
          "AssignmentWriteBackSupersededInYnab"; "AssignmentWriteBackWithdrawn"; "TargetWrittenToYnab"; "TargetWriteToYnabFailed"
          "TargetTakenOverFromYnab" ]

let private expectNoYnabEvents (conn: SqliteConnection) =
    let found = eventTypes conn |> List.filter ynabEventTypes.Contains
    Expect.isEmpty found "keine Übernahme, kein Echo, keine Rückschreibung, kein Fehlschlag"

/// Ein YNAB-Monat mit Essen (Zugewiesen und Aktivität 0, Verfügbar `available`) und den beiden internen Kategorien.
let private standOf (month: string) (toBeBudgeted: int64) (available: int64) : YnabMonth =
    { Month = month
      ToBeBudgeted = eur toBeBudgeted
      Categories =
        [ { Id = food; Name = "Essen"; GroupName = "Alltag"; GroupId = Some everyday; Assigned = eur 0L; Activity = eur 0L
            Available = eur available; Target = None; Hidden = false; Deleted = false; Internal = false }
          { Id = inflowId; Name = InflowCategoryName; GroupName = "Internal Master Category"; GroupId = Some internalGroup
            Assigned = eur 0L; Activity = eur 0L; Available = eur 0L; Target = None; Hidden = false; Deleted = false; Internal = true }
          { Id = uncategorizedId; Name = UncategorizedCategoryName; GroupName = "Internal Master Category"; GroupId = Some internalGroup
            Assigned = eur 0L; Activity = eur 0L; Available = eur 0L; Target = None; Hidden = false; Deleted = false; Internal = true } ] }

/// Hält `raw` als gespeicherten YNAB-Stand auf der Datenbank hinter `connect` fest, ohne Übernahme und ohne Ereignis.
let private holdStand (connect: unit -> SqliteConnection) (raw: YnabMonth) : unit =
    use conn = connect ()
    if conn.State <> Data.ConnectionState.Open then conn.Open()
    use tx = conn.BeginTransaction()
    Budgeting.Persistence.writeYnabMonthSnapshotOn conn tx { Raw = raw; FetchedAt = t0; Validity = SnapshotValidity.Current }
    tx.Commit()

// ============================================
// Domain
// ============================================

let private listed (id: Guid) (name: string) (isInternal: bool) : YnabMonthCategory =
    { Id = id; Name = name; GroupName = "G"; GroupId = None; Assigned = eur 0L; Activity = eur 0L; Available = eur 0L
      Target = None; Hidden = false; Deleted = false; Internal = isInternal }

let private domainTests =
    testList "BBs Monat aus der Kette (Domain)" [
        testCase "monthOfChain: Verfügbar = Vortrag aus der Kette + Soll + Aktivität, Uncategorized mit Vortrag, Zu verteilen in YNABs Lesart" <| fun () ->
            let start =
                { Month = "2031-10-01"; Carryover = Map.empty; Available = Map.ofList [ food, 30000L ]
                  UncategorizedCarryover = 0L; UncategorizedAvailable = 2000L; EndOfMonthToBeBudgeted = BudgetFigure.Computed 100000L }
            let november : MonthInputs =
                { Month = "2031-11-01"; Categories = [ { Id = food; Assigned = 10000L; Activity = -5000L } ]; Inflow = Ok 7000L; Uncategorized = -1000L }
            let chain = runningChain "2031-11-01" "2031-11-01" start [ november ]
            let categories = [ listed food "Essen" false; listed uncategorizedId UncategorizedCategoryName true; listed inflowId InflowCategoryName true ]
            match monthOfChain chain "2031-11-01" categories with
            | Some month ->
                let c id = month.Categories |> List.find (fun c -> c.Id = id)
                Expect.equal ((c food).Assigned, (c food).Activity, (c food).Available) (eur 10000L, eur -5000L, eur 35000L) "Essen: 30 + 10 − 5"
                Expect.equal (c uncategorizedId).Available (eur 1000L) "Uncategorized: Vortrag 2 − 1"
                Expect.equal (c inflowId).Activity (eur 7000L) "Zuflüsse"
                // C(Nov) = 100 + 7 − 10 = 97, Kettenende Dezember ebenso 97.
                Expect.equal month.ToBeBudgeted (eur 97000L) "Zu verteilen"
                Expect.equal (month.Categories |> List.map (fun c -> c.Name)) [ "Essen"; UncategorizedCategoryName; InflowCategoryName ] "Namen aus der Liste"
            | None -> failtest "Monat erwartet"
            Expect.isNone (monthOfChain chain "2031-10-01" categories) "Ankermonat"

        // Review budgeting-hv4t8: fehlt für einen Monat mit Minus ohne Kategorie die Zahl der Buchungen, stand dort still 0.
        testCase "Fehlt die Zahl der Buchungen ohne Kategorie für einen Monat mit Minus ohne Kategorie, sind die Teile der Überziehung ein Fehler" <| fun () ->
            let start =
                { Month = "2031-10-01"; Carryover = Map.empty; Available = Map.empty
                  UncategorizedCarryover = 0L; UncategorizedAvailable = 0L; EndOfMonthToBeBudgeted = BudgetFigure.Computed 100000L }
            let november : MonthInputs =
                { Month = "2031-11-01"; Categories = []; Inflow = Ok 0L; Uncategorized = -4000L }
            let chain = runningChain "2031-11-01" "2031-11-01" start [ november ]
            let categories = [ listed uncategorizedId UncategorizedCategoryName true ]
            Expect.equal (uncategorizedCountMonths chain "2031-11-01") [ "2031-11-01" ] "nur der November braucht die Zahl"
            match overspentPartsByBb chain "2031-11-01" categories Map.empty with
            | Some (Error cause) -> Expect.stringContains cause "2031-11-01" "der Monat steht im Grund"
            | other -> failtest $"Fehler erwartet: {other}"
            match overspentPartsByBb chain "2031-11-01" categories (Map.ofList [ "2031-11-01", 2 ]) with
            | Some (Ok (parts, _)) -> Expect.equal (parts.Uncategorized, parts.UncategorizedCount) (eur -4000L, 2) "mit Eintrag die Zahl"
            | other -> failtest $"Teile erwartet: {other}"

        testCase "Überzogene Kategorien stehen in Listenfolge, gelöschte und unbekannte am Ende, ohne Minus ohne Kategorie keine Zahl" <| fun () ->
            let deletedId = Guid.Parse "00000000-0000-0000-0000-0000000d0007"
            let unknownId = Guid.Parse "00000000-0000-0000-0000-0000000d0008"
            let balance =
                { Month = "2031-11-01"; Carryover = Map.empty
                  Available = Map.ofList [ unknownId, -1000L; deletedId, -2000L; rent, -3000L; food, 5000L ]
                  UncategorizedCarryover = 0L; UncategorizedAvailable = 4000L; EndOfMonthToBeBudgeted = BudgetFigure.Computed 0L }
            let categories =
                [ listed food "Essen" false; listed rent "Miete" false
                  { listed deletedId "Weg" false with Deleted = true }; listed uncategorizedId UncategorizedCategoryName true ]
            let parts = overspentPartsOf categories 3 balance
            Expect.equal
                (parts.Categories |> List.map (fun c -> c.Name, c.Place))
                [ "Miete", OverspentListed; "Weg", OverspentDeleted; UnknownOverspentCategoryName, OverspentDeleted ]
                "Folge der Liste, die unbekannte am Ende"
            Expect.equal (parts.Uncategorized, parts.UncategorizedCount) (eur 0L, 0) "Verfügbar ohne Kategorie über 0: kein Teil"

        testCase "withYnabComparison trägt YNABs Zu verteilen und Vortrag ein, eine Kategorie ohne Stand bekommt None" <| fun () ->
            let category id : BudgetCategory =
                { Id = id; Name = "K"; Assigned = eur 0L; Activity = eur 0L; Available = eur 0L; Underfunded = None; Target = None
                  Pause = None; OpenWriteBack = None; TargetInYnab = None; Deactivated = None; ActivityInYnab = None; CarryoverInYnab = None }
            let month = { Month = "2031-11-01"; ToBeBudgeted = eur 1000L; Groups = [ { Name = "G"; Categories = [ category food; category rent ] } ]; CopiedAt = None; ToBeBudgetedInYnab = None; MonthOverspent = None; PreviousMonthOverspent = None; MonthOverspentParts = None; PreviousMonthOverspentParts = None }
            let ynab = { Month = "2031-11-01"; ToBeBudgeted = eur 5000L; Categories = [ { listed food "Essen" false with Assigned = eur 2000L; Activity = eur -1000L; Available = eur 4000L } ] }
            let compared = withYnabComparison ynab month
            Expect.equal compared.ToBeBudgetedInYnab (Some (eur 5000L)) "Zu verteilen"
            Expect.equal (categoryIn compared food).CarryoverInYnab (Some (eur 3000L)) "Vortrag 4 − 2 + 1"
            Expect.isNone (categoryIn compared rent).CarryoverInYnab "ohne Stand"

        testCase "Das Fenster ohne YNAB reicht lückenlos vom frühesten gehaltenen Monat bis zum Monat nach dem laufenden" <| fun () ->
            Expect.equal (monthWindowWithoutYnab [] "2027-01-01") [ "2027-01-01"; "2027-02-01" ] "ohne gehaltenes Fenster"
            Expect.equal
                (monthWindowWithoutYnab [ "2026-11-01"; "2026-12-01" ] "2027-02-01")
                [ "2026-11-01"; "2026-12-01"; "2027-01-01"; "2027-02-01"; "2027-03-01" ]
                "das gehaltene Fenster wächst mit dem Kalender"
            Expect.equal
                (monthWindowWithoutYnab [ "2026-12-01"; "2027-06-01" ] "2027-01-01")
                [ "2026-12-01"; "2027-01-01"; "2027-02-01"; "2027-03-01"; "2027-04-01"; "2027-05-01"; "2027-06-01" ]
                "ein späterer gehaltener Monat bleibt"
    ]

// ============================================
// Lesen
// ============================================

let private readTests =
    testList "Lesen ohne YNAB und nach dem Anker (Handler)" [
        // Kriterium 2. Gegenprobe: Kategorien aus dem YNAB-Stand statt aus der Liste, dann fehlt „Nur in der Liste“.
        testCase "Eine Kategorie, die nur in BBs Kategorienliste steht, erscheint mit ihrem Namen und ihrer Gruppe, mit und ohne YNAB-Ziel" <| fun () ->
            let y = freshYear ()
            let october, november = $"{y}-10-01", $"{y}-11-01"
            let conn, connect = bbDb (Some (anchorOf october 50000L [ food, 0L ]))
            use _ = conn
            let input, ledger = ledgerOf []
            let source = sourceOf connect input november
            let without = readWithout source ledger connect november
            let group = without.Groups |> List.find (fun g -> g.Categories |> List.exists (fun c -> c.Id = onlyInList))
            Expect.equal ((categoryIn without onlyInList).Name, group.Name) ("Nur in der Liste", "Fixkosten") "ohne Ziel"
            Expect.isFalse (without.Groups |> List.exists (fun g -> g.Name = "Internal Master Category")) "interne Kategorien an der Art erkannt"
            // Mit Ziel: YNABs Stand kennt die Kategorie nicht.
            let ynabNovember =
                { Month = november; ToBeBudgeted = eur 50000L
                  Categories = [ { listed food "Essen in YNAB" false with GroupName = "Alltag" }; listed inflowId InflowCategoryName true ] }
            let port : CommandHandlers.YnabPort =
                { FetchMonth = fun _ -> async { return Ok ynabNovember }
                  SetAssigned = fun _ _ _ -> async { return Ok () }
                  WriteGoal = fun _ _ -> async { return Ok () }
                  FetchCategoryGoals = fun () -> async { return Ok [] } }
            match QueryHandlers.budgetMonthWithChain (Some source) ledger connect port t0 november november |> run with
            | Ok withTarget ->
                Expect.equal (categoryIn withTarget onlyInList).Name "Nur in der Liste" "mit Ziel"
                Expect.equal (categoryIn withTarget food).Name "Essen" "der Name aus der Liste, nicht aus YNAB"
            | Error e -> failtest $"Monat erwartet: {ynabErrorText e}"

        // Kriterium 3: Monat, Rahmen und Nachziehen ohne YNAB-Ziel. Die Port-Fabriken werfen, ein YNAB-Aufruf wäre eine
        // Ausnahme; die Port-Probe des Rahmens zählt.
        testCase "Ohne YNAB-Ziel lesen Monat, Rahmen und Nachziehen ohne YNAB-Aufruf und ohne Satz zu Token oder Budget, das Nachziehen meldet unverändert" <| fun () ->
            let y = freshYear ()
            let october, november = $"{y}-10-01", $"{y}-11-01"
            let conn, connect = bbDb (Some (anchorOf october 50000L [ food, 20000L ]))
            use _ = conn
            let input, ledger = ledgerOf [ Some food, $"{y}-11-03", -5000L ]
            let source = sourceOf connect input november
            let month = readWithout source ledger connect november
            Expect.equal (categoryIn month food).Available (eur 15000L) "Verfügbar 20 − 5 aus der Kette"
            Expect.equal month.ToBeBudgeted (eur 50000L) "Zu verteilen aus der Kette"
            Expect.equal (month.ToBeBudgetedInYnab, (categoryIn month food).CarryoverInYnab) (None, None) "ohne Ziel nie ein Vergleich"
            Expect.equal ((categoryIn month food).ActivityInYnab, (categoryIn month food).TargetInYnab) (None, None) "nichts aus YNAB"
            Expect.isNone month.CopiedAt "kein YNAB-Stand"
            let calls = ref 0
            let probe () = async { calls.Value <- calls.Value + 1; return Error (YnabError.NetworkError "Probe") }
            let framePort = { BudgetEventsFixture.framePortOf [] [] with FetchMonths = probe; FetchCategoryPlacements = (fun () -> async { let! _ = probe () in return Ok [] }) }
            match QueryHandlers.frameWithoutYnab framePort (fun () -> CategoryList.loadWith connect) (DateOnly(y, 11, 20)) |> run with
            | Ok frame ->
                Expect.equal frame.Months [ november; $"{y}-12-01" ] "laufender und nächster Monat"
                Expect.equal frame.CategoryOrder [ inflowId; uncategorizedId; food; rent; onlyInList ] "Reihenfolge aus der Liste"
            | Error e -> failtest $"Rahmen erwartet: {ynabErrorText e}"
            Expect.equal calls.Value 0 "Port-Probe: kein YNAB-Aufruf"
            let noPort = fun (_: string) (_: YnabBudgetId) -> failwith "ohne YNAB-Ziel kein Port"
            Expect.equal
                (Server.Api.syncBudgetMonthFor (Server.YnabTarget.explain None None None |> Result.toOption) november noPort noPort source (DateOnly(y, 11, 20)) t0 |> run)
                (Ok MonthUnchanged)
                "Nachziehen ohne Ziel: unverändert"
            Expect.equal
                (Server.Api.syncBudgetMonthFor (Server.YnabTarget.explain (Some " ") (Some "b") None |> Result.toOption) november noPort noPort source (DateOnly(y, 11, 20)) t0 |> run)
                (Ok MonthUnchanged)
                "ein Token nur aus Leerzeichen ist kein Ziel"
            expectNoYnabEvents conn

        // Kriterium 4. Gegenprobe: mit der alten Faltung („ohne Übernahme ist alles Historie“) bliebe das Soll nach dem
        // Zuweisen 0.
        testCase "Ein Monat ohne Übernahme entsteht ohne BudgetTakenOverFromYnab: Zugewiesen 0, Vortrag aus der Kette, ein Zuweisen zählt" <| fun () ->
            let y = freshYear ()
            let december, january = $"{y}-12-01", $"{y + 1}-01-01"
            let conn, connect = bbDb (Some (anchorOf december 80000L [ food, 25000L; rent, -10000L ]))
            use _ = conn
            let input, ledger = ledgerOf []
            let source = sourceOf connect input january
            let first = readWithout source ledger connect january
            Expect.equal ((categoryIn first food).Assigned, (categoryIn first food).Available) (eur 0L, eur 25000L) "Essen: Soll 0, Vortrag 25"
            Expect.equal (categoryIn first rent).Available (eur 0L) "Miete: Minus nicht vorgetragen"
            // C(Januar) = 80 − 10 (Überziehung Dezember).
            Expect.equal first.ToBeBudgeted (eur 70000L) "Zu verteilen"
            let target = CommandHandlers.OnlyInBb (QueryHandlers.bbMonthOrStandWith source connect)
            match CommandHandlers.assignMoneyIn connect target t0 january january { CategoryId = food; Assigned = eur 30000L; CommandId = None } |> run with
            | Ok (Ok _) -> ()
            | other -> failtest $"Zuweisen erwartet: {other}"
            let after = readWithout source ledger connect january
            Expect.equal ((categoryIn after food).Assigned, (categoryIn after food).Available) (eur 30000L, eur 55000L) "Soll 30 zählt"
            Expect.equal after.ToBeBudgeted (eur 40000L) "Zu verteilen 70 − 30"
            Expect.isNone (categoryIn after food).OpenWriteBack "nichts offen"
            Expect.equal (eventTypes conn |> List.filter (fun t -> t <> "BudgetAnchoredFromYnab")) [ "AssignmentChangedInBb" ] "nur die Entscheidung"

        // budgeting-v7r2k (löst Kriterium 9 „Lesart bleibt“ ab): Ein Minus ohne Kategorie und eine Überziehung im
        // laufenden Monat senken Zu verteilen erst im Folgemonat, der den Abzug sofort zeigt.
        testCase "Ein Minus ohne Kategorie und eine Überziehung im laufenden Monat senken Zu verteilen erst im Folgemonat" <| fun () ->
            let y = freshYear ()
            let october, november, december = $"{y}-10-01", $"{y}-11-01", $"{y}-12-01"
            let conn, connect = bbDb (Some (anchorOf october 100000L [ food, 10000L ]))
            use _ = conn
            let input, ledger = ledgerOf [ None, $"{y}-11-09", -5950L; Some food, $"{y}-11-10", -12000L ]
            let month = readWithout (sourceOf connect input november) ledger connect november
            // C(Nov) = 100, O(Nov) = −5,95 − 2 (Essen 10 − 12); Deckel C(Dez) − O(Nov) = 92,05 + 7,95 = 100.
            Expect.equal month.ToBeBudgeted (eur 100000L) "laufender Monat ungesenkt"
            Expect.equal (categoryIn month food).Available (eur -2000L) "Essen überzogen"
            let next = readWithout (sourceOf connect input november) ledger connect december
            Expect.equal next.ToBeBudgeted (eur 92050L) "der Folgemonat zeigt den Abzug"

        // budgeting-v7r2k, Fall vom 15.12. mit erfundenen Namen: C(Dezember) = 78,70 €, Überziehungen −215,91 € (Essen
        // −58 €, Miete −5 €, ohne Kategorie −152,91 €), Januar ohne Eingaben. Vor dem Fix zeigte der Dezember 0.
        testCase "BBs Monat aus der Kette liefert im laufenden Monat das freie Geld und die Überziehung, im Folgemonat den Abzug und die Überziehung des Vormonats" <| fun () ->
            let y = freshYear ()
            let november, december, january = $"{y}-11-01", $"{y}-12-01", $"{y + 1}-01-01"
            let conn, connect = bbDb (Some (anchorOf november 78700L [ food, 0L; rent, 0L ]))
            use _ = conn
            let input, ledger = ledgerOf (overspentDecemberIn y)
            let source = sourceOf connect input december
            let chainMonth month =
                match QueryHandlers.bbMonthWith source connect None month |> run with
                | Ok (Some found) -> found
                | other -> failtest $"BBs Monat erwartet: {other}"
            let inDecember = chainMonth december
            Expect.equal inDecember.ChainMonth.ToBeBudgeted (eur 78700L) "laufender Monat 78,70 €"
            Expect.equal inDecember.MonthOverspent -215910L "Überziehung −215,91 €"
            let inJanuary = chainMonth january
            Expect.equal inJanuary.ChainMonth.ToBeBudgeted (eur -137210L) "Folgemonat −137,21 €"
            Expect.equal inJanuary.PreviousMonthOverspent -215910L "Überziehung des Vormonats −215,91 €"
            // Die Seite trägt beide Werte (`withOverspent`).
            let page = readWithout source ledger connect january
            Expect.equal (page.MonthOverspent, page.PreviousMonthOverspent) (Some (eur 0L), Some (eur -215910L)) "Seite Januar"
            let decemberPage = readWithout source ledger connect december
            Expect.equal decemberPage.MonthOverspent (Some (eur -215910L)) "Seite Dezember"

        // budgeting-hv4t8, derselbe Fall: die Teile der Überziehung für den Knopf im Kopf. Eine Buchung ohne Kategorie
        // −152,91 €, Essen −58 €, Miete −5 €; zusammen −215,91 € wie `MonthOverspent`.
        testCase "Die Teile der Überziehung: ohne Kategorie mit Zahl der Buchungen, die Kategorien der Liste, Summe gleich der Überziehung" <| fun () ->
            let y = freshYear ()
            let november, december, january = $"{y}-11-01", $"{y}-12-01", $"{y + 1}-01-01"
            let conn, connect = bbDb (Some (anchorOf november 78700L [ food, 0L; rent, 0L ]))
            use _ = conn
            let input, ledger = ledgerOf (overspentDecemberIn y)
            let source = sourceOf connect input december
            let chainMonth month =
                match QueryHandlers.bbMonthWith source connect None month |> run with
                | Ok (Some found) -> found
                | other -> failtest $"BBs Monat erwartet: {other}"
            let inDecember = chainMonth december
            let parts = inDecember.MonthParts
            Expect.equal (parts.Uncategorized, parts.UncategorizedCount) (eur -152910L, 1) "ohne Kategorie: eine Buchung"
            Expect.equal
                (parts.Categories |> List.map (fun c -> c.Id, c.Name, c.Amount, c.Place))
                [ food, "Essen", eur -58000L, OverspentListed; rent, "Miete", eur -5000L, OverspentListed ]
                "die Kategorien der Liste in Listenfolge"
            let sum = parts.Uncategorized.Amount + (parts.Categories |> List.sumBy (fun c -> c.Amount.Amount))
            Expect.equal (eur (int64 (sum * 1000m))) (eur inDecember.MonthOverspent) "Summe = Überziehung"
            Expect.equal sum -215.91m "−215,91 €"
            Expect.equal (chainMonth january).PreviousParts parts "im Januar die Teile des Vormonats"
            Expect.equal (readWithout source ledger connect december).MonthOverspentParts (Some parts) "Seite Dezember"

        // budgeting-hv4t8, F2: eine ausgeblendete Kategorie im Minus fehlt in der Liste der Seite, steht aber in den Teilen
        // und zählt in der Überziehung.
        testCase "Eine ausgeblendete Kategorie im Minus steht in den Teilen der Überziehung und zählt mit" <| fun () ->
            let y = freshYear ()
            let november, december = $"{y}-11-01", $"{y}-12-01"
            let conn, connect = bbDb (Some (anchorOf november 78700L [ food, 0L ]))
            use _ = conn
            let hiddenId = Guid.Parse "00000000-0000-0000-0000-0000000d0009"
            CategoryList.upsertOn
                conn
                ([ { Id = fixedCosts; Name = "Fixkosten"; Position = 2; HiddenInYnab = false; DeletedInYnab = false } ],
                 [ { Id = YnabCategoryId hiddenId; GroupId = Some fixedCosts; Name = "Alter Vertrag"; Kind = CategoryList.Normal
                     Position = 3; HiddenInYnab = true; DeletedInYnab = false } ])
            let input, ledger = ledgerOf [ Some food, $"{y}-12-03", -58000L; Some hiddenId, $"{y}-12-04", -7000L ]
            let source = sourceOf connect input december
            match QueryHandlers.bbMonthWith source connect None december |> run with
            | Ok (Some found) ->
                Expect.equal found.MonthOverspent -65000L "die ausgeblendete zählt in der Überziehung"
                Expect.equal
                    (found.MonthParts.Categories |> List.map (fun c -> c.Name, c.Amount, c.Place))
                    [ "Essen", eur -58000L, OverspentListed; "Alter Vertrag", eur -7000L, OverspentHidden ]
                    "ausgeblendet in den Teilen"
                Expect.equal (found.MonthParts.Uncategorized, found.MonthParts.UncategorizedCount) (eur 0L, 0) "nichts ohne Kategorie"
            | other -> failtest $"BBs Monat erwartet: {other}"
            let page = readWithout source ledger connect december
            Expect.isFalse (page.Groups |> List.exists (fun g -> g.Categories |> List.exists (fun c -> c.Id = hiddenId))) "fehlt in der Liste der Seite"

        // Review budgeting-mz7gg: bis einschließlich des Ankermonats liest der Weg ohne Ziel den gespeicherten YNAB-Stand.
        // Gegenprobe: in `budgetMonthWithoutYnab` der Zweig `None, Some snapshot` gibt `NoBbMonthText` zurück, dann ist
        // dieser Fall rot. Beide Stände tragen andere Zahlen als der Anker, so zeigt der Fall, woher sie kommen.
        testCase "Ohne YNAB-Ziel kommen Ankermonat und Vormonat aus dem gespeicherten YNAB-Stand" <| fun () ->
            let y = freshYear ()
            let september, october = $"{y}-09-01", $"{y}-10-01"
            let conn, connect = bbDb (Some (anchorOf october 50000L [ food, 20000L ]))
            use _ = conn
            holdStand connect (standOf september 44000L 7000L)
            holdStand connect (standOf october 33000L 12000L)
            let input, ledger = ledgerOf []
            let source = sourceOf connect input $"{y}-11-01"
            for month, toBeBudgeted, available in [ september, 44000L, 7000L; october, 33000L, 12000L ] do
                let read = readWithout source ledger connect month
                Expect.equal read.ToBeBudgeted (eur toBeBudgeted) $"{month}: Zu verteilen aus dem Stand"
                Expect.equal (categoryIn read food).Available (eur available) $"{month}: Verfügbar aus dem Stand"
                Expect.equal read.CopiedAt (Some t0) $"{month}: Zeitpunkt des Stands"
            expectNoYnabEvents conn

        testCase "Ohne YNAB-Ziel, ohne Anker und ohne YNAB-Stand meldet das Lesen, dass BB keine Zahlen hat" <| fun () ->
            let y = freshYear ()
            let conn, connect = bbDb None
            use _ = conn
            let input, ledger = ledgerOf []
            let november = $"{y}-11-01"
            match QueryHandlers.budgetMonthWithoutYnab (sourceOf connect input november) ledger connect november |> run with
            | Error e -> Expect.equal e (YnabError.RefusedByBb QueryHandlers.NoBbMonthText) "der Satz dazu"
            | Ok month -> failtest $"Ablehnung erwartet: {month.Month}"

        // Kriterium 10: 24 Monate Kette seit dem Anker, je Monat Soll und Buchungen. Die Grenze fängt nur ein Wachstum
        // über alle Maßen ab; die gemessene Zeit steht im Outcome der Task.
        testCase "Mit 24 Monaten Kette seit dem Anker stimmt Zu verteilen und das Lesen bleibt unter 2 s" <| fun () ->
            let y = freshYear ()
            let anchorMonth = $"{y}-01-01"
            let conn, connect = bbDb (Some (anchorOf anchorMonth 1000000L [ food, 0L; rent, 0L ]))
            use _ = conn
            let months = List.init 24 (fun i -> monthKeyOf ((dayOf anchorMonth).AddMonths(i + 1)))
            let entries =
                months
                |> List.collect (fun m -> [ Some food, $"{m.Substring(0, 8)}05", -10000L; Some rent, $"{m.Substring(0, 8)}06", -20000L ])
            let input, ledger = ledgerOf entries
            let current = List.last months
            let source = sourceOf connect input current
            let target = CommandHandlers.OnlyInBb (QueryHandlers.bbMonthOrStandWith source connect)
            for m in months do
                for id, amount in [ food, 10000L; rent, 20000L ] do
                    match CommandHandlers.assignMoneyIn connect target t0 current m { CategoryId = id; Assigned = eur amount; CommandId = None } |> run with
                    | Ok (Ok _) -> ()
                    | other -> failtest $"Zuweisen {m} erwartet: {other}"
            let watch = Diagnostics.Stopwatch.StartNew()
            let month = readWithout source ledger connect current
            watch.Stop()
            // 1000 − 24 × 30 = 280.
            Expect.equal month.ToBeBudgeted (eur 280000L) "Zu verteilen nach 24 Monaten"
            Expect.isLessThan watch.ElapsedMilliseconds 2000L $"Lesen in {watch.ElapsedMilliseconds} ms"
    ]

// ============================================
// Befehle ohne YNAB-Ziel (Kriterium 5)
// ============================================

/// Eine Datenbank mit Anker im Oktober (Essen 20, Miete 0, C 100) und der laufende November; das Ziel ohne YNAB.
let private commandSetup () =
    let y = freshYear ()
    let october, november = $"{y}-10-01", $"{y}-11-01"
    let conn, connect = bbDb (Some (anchorOf october 100000L [ food, 20000L; rent, 0L ]))
    let input, ledger = ledgerOf []
    let source = sourceOf connect input november
    let target = CommandHandlers.OnlyInBb (QueryHandlers.bbMonthOrStandWith source connect)
    conn, connect, source, ledger, target, november

let private reportOf (result: Result<Result<ApplyReport, string>, YnabError>) : ApplyReport =
    match result with
    | Ok (Ok report) -> report
    | other -> failtest $"Bericht erwartet: {other}"

let private allWritten (report: ApplyReport) =
    Expect.isNonEmpty report.Lines "Zeilen"
    Expect.isTrue (report.Lines |> List.forall (fun l -> l.Outcome = Written)) $"jede Zeile in BB geschrieben, keine „nicht gesendet“: {report.Lines}"

/// Ein Target in BB anlegen, ohne Ereignis im Monats-Stream.
let private writeTarget connect (category: Guid) (month: string) (wanted: TargetDraft) =
    match CommandHandlers.changeTargetIn connect None t0 month month { CategoryId = category; Shown = None; Wanted = Some wanted; CommandId = None } |> run with
    | Ok (Ok (TargetWritten (Some _))) -> ()
    | other -> failtest $"Target erwartet: {other}"

let private monthlyTarget connect category month =
    writeTarget connect category month { NewGoal = eur 50000L; NewDate = None; NewRhythm = SetRhythm Monthly; NewDay = None; NewNeedsWholeAmount = None }

/// „Zurücklegen“ 365 € alle 3 Monate, fällig am 1. März des Jahres `dueYear`, gültig ab Januar. Als Ereignis, weil das
/// Formular „alle 3 Monate“ nicht anlegt.
let private setAsideTarget (conn: SqliteConnection) (category: Guid) (dueYear: int) =
    let rule : Target =
        { Goal = eur 365000L; Rhythm = Months 3; Kind = Need; Date = Some $"{dueYear}-03-01"; NeedsWholeAmount = Some true; Day = None; CreatedIn = None }
    Budgeting.Persistence.appendOn
        conn
        (Budgeting.Events.TargetStream category)
        [ t0, Budgeting.Events.BudgetEvent.TargetSet { Rule = rule; EffectiveFrom = $"{dueYear}-01" } ]
    |> ignore

/// Das Ziel ohne YNAB, wie der Server es baut, für den Berliner Tag `today`.
let private destinationOn connect input (today: DateOnly) : CommandHandlers.WriteDestination =
    Server.Api.destinationWith
        (QueryHandlers.runningChainPortWith connect input)
        connect
        None
        (fun (_: string) (_: YnabBudgetId) -> failwith "ohne YNAB-Ziel kein Port")
        today

/// Anker im Monat `anchorMonth y`, Miete mit „Zurücklegen“ fällig im März, der Januar ohne Ereignis, laufend ist der
/// Februar. Die erste Verbindung bleibt offen, sie hält die Datenbank.
let private emptyJanuary (anchorMonth: int -> string) =
    let y = freshYear ()
    let february = $"{y + 1}-02-01"
    let conn, connect = bbDb (Some (anchorOf (anchorMonth y) 900000L [ food, 0L; rent, 0L ]))
    setAsideTarget conn rent (y + 1)
    let input, ledger = ledgerOf []
    conn, connect, february, sourceOf connect input february, ledger, destinationOn connect input (DateOnly(y + 1, 2, 10))

let private previewOf ledger connect destination (month: string) : TargetPreview =
    match CommandHandlers.previewIn ledger connect destination t0 month month |> run with
    | Ok preview -> preview
    | Error e -> failtest $"Vorschau erwartet: {ynabErrorText e}"

let private emptyPreview (month: string) : TargetPreview =
    { Month = month; Lines = []; Skipped = []; Total = eur 0L; ToBeBudgeted = eur 0L; ToBeBudgetedAfter = eur 0L; CommandId = Some (Guid.NewGuid()) }

/// Die sechs Befehle, die auf einem Monat planen, nacheinander in `month`: je Name `Ok` oder der Satz der Ablehnung.
let private commandsIn ledger connect destination (currentMonth: string) (month: string) : (string * Result<unit, string>) list =
    let flat (result: Result<Result<'a, string>, YnabError>) =
        match result with
        | Ok inner -> inner |> Result.map ignore
        | Error e -> Error (ynabErrorText e)
    let assign = CommandHandlers.assignMoneyIn connect destination t0 currentMonth month { CategoryId = rent; Assigned = eur 20000L; CommandId = None } |> run |> flat
    let move =
        CommandHandlers.moveMoneyIn connect destination t0 currentMonth month { Source = CategorySide rent; Target = CategorySide food; Amount = eur 5000L; CommandId = None }
        |> run
        |> flat
    let balance =
        CommandHandlers.assignManyIn connect destination t0 currentMonth month { Direction = ToToBeBudgeted; Lines = [ { CategoryId = rent; Amount = eur 5000L } ]; CommandId = None }
        |> run
        |> flat
    let preview = CommandHandlers.previewIn ledger connect destination t0 currentMonth month |> run
    let shown = preview |> Result.defaultValue (emptyPreview month)
    let apply = CommandHandlers.applyIn ledger connect destination t0 currentMonth month shown |> run |> Result.map Ok |> flat
    let pause =
        CommandHandlers.setTargetPauseIn
            connect
            (Budgeting.Persistence.loadPausedCategoriesWith connect)
            destination
            t0
            currentMonth
            month
            { CategoryId = rent; Intent = PauseTarget; CommandId = None }
        |> run
        |> flat
    [ "Zuweisen", assign
      "Verschieben", move
      "Ausgleichen", balance
      "Vorschau", preview |> Result.map Ok |> flat
      "Targets anwenden", apply
      "Pausieren", pause ]

/// Führt `command` zweimal aus: beide Berichte gleich und jede Zeile `Written`, genau ein Ereignis `eventType`, nichts
/// nach YNAB.
let private twiceOnce (conn: SqliteConnection) (eventType: string) (command: unit -> ApplyReport) =
    let first, second = command (), command ()
    allWritten first
    allWritten second
    Expect.equal (second.ApplicationId, second.Lines) (first.ApplicationId, first.Lines) "dieselbe Entscheidung"
    let decisions = eventTypes conn |> List.filter (set [ "AssignmentChangedInBb"; "MoneyMoved"; "TargetsApplied" ]).Contains
    Expect.equal decisions [ eventType ] "genau ein Entscheidungsereignis"
    expectNoYnabEvents conn

let private commandTests =
    testList "Befehle ohne YNAB-Ziel (Handler)" [
        // Review budgeting-mz7gg: `Api.destinationWith` ohne Ziel plant auf BBs Monat aus der Kette mit dem laufenden
        // Monat aus `today` (`Api.bbChainSourceWith`). Anker Oktober (C 100), heute Dezember, Zuweisen 10 im November und
        // 30 im Dezember des Folgejahrs: C(Nov) = 90, am Kettenende 60, Zu verteilen November = min(90, 60) = 60.
        // Gegenproben: `destinationWith` gibt ohne Ziel `Error (RefusedByBb NoBbMonthText)` zurück (das Zuweisen
        // scheitert); der laufende Monat in `bbChainSourceWith` einen Monat zu früh (die Kette lädt dann nur bis November
        // des Folgejahrs, Zu verteilen November wäre 90).
        testCase "Ohne YNAB-Ziel plant ein Befehl auf BBs Monat aus der Kette bis zum Kettenende des laufenden Monats" <| fun () ->
            let y = freshYear ()
            let october, november, december = $"{y}-10-01", $"{y}-11-01", $"{y}-12-01"
            let nextDecember = $"{y + 1}-12-01"
            let conn, connect = bbDb (Some (anchorOf october 100000L [ food, 20000L; rent, 0L ]))
            use _ = conn
            // Der Dezember des Folgejahrs liegt im gehaltenen Fenster, sonst wäre er nicht offen (budgeting-wjcqg).
            Budgeting.Persistence.holdMonthWindowOn conn { Months = [ october; nextDecember ]; FetchedAt = t0 }
            let input, _ = ledgerOf []
            let noPort = fun (_: string) (_: YnabBudgetId) -> failwith "ohne YNAB-Ziel kein Port"
            let destination =
                Server.Api.destinationWith (QueryHandlers.runningChainPortWith connect input) connect None noPort (DateOnly(y, 12, 20))
            for month, id, amount in [ november, food, 10000L; nextDecember, rent, 30000L ] do
                CommandHandlers.assignMoneyIn connect destination t0 december month { CategoryId = id; Assigned = eur amount; CommandId = None }
                |> run
                |> reportOf
                |> allWritten
            match destination with
            | CommandHandlers.OnlyInBb loadMonth ->
                match loadMonth november |> run with
                | Ok raw -> Expect.equal raw.ToBeBudgeted (eur 60000L) "Zu verteilen November bis zum Kettenende"
                | Error e -> failtest $"Monat erwartet: {ynabErrorText e}"
            | CommandHandlers.WithYnab _ -> failtest "ohne YNAB-Ziel kein YNAB-Port"
            Expect.equal (eventTypes conn |> List.filter (fun t -> t <> "BudgetAnchoredFromYnab")) [ "AssignmentChangedInBb"; "AssignmentChangedInBb" ] "nur die Entscheidungen"

        // Review budgeting-mz7gg: ein Befehl im Ankermonat plant auf dem YNAB-Stand. Gegenprobe: in `bbMonthOrStandWith`
        // der Zweig `Ok (Some snapshot)` gibt `NoBbMonthText` zurück, dann scheitert das Zuweisen.
        testCase "Zuweisen im Ankermonat plant auf dem YNAB-Stand und schreibt nur in BB" <| fun () ->
            let y = freshYear ()
            let october = $"{y}-10-01"
            let conn, connect = bbDb (Some (anchorOf october 50000L [ food, 20000L ]))
            use _ = conn
            holdStand connect (standOf october 33000L 12000L)
            let input, ledger = ledgerOf []
            let source = sourceOf connect input $"{y}-11-01"
            let destination = CommandHandlers.OnlyInBb (QueryHandlers.bbMonthOrStandWith source connect)
            CommandHandlers.assignMoneyIn connect destination t0 $"{y}-11-01" october { CategoryId = food; Assigned = eur 5000L; CommandId = None }
            |> run
            |> reportOf
            |> allWritten
            let read = readWithout source ledger connect october
            Expect.equal ((categoryIn read food).Assigned, (categoryIn read food).OpenWriteBack) (eur 5000L, None) "Soll in BB, nichts offen"
            expectNoYnabEvents conn

        testCase "Zuweisen schreibt nur in BB, nichts offen" <| fun () ->
            let conn, connect, source, ledger, target, november = commandSetup ()
            use _ = conn
            let report = CommandHandlers.assignMoneyIn connect target t0 november november { CategoryId = rent; Assigned = eur 40000L; CommandId = None } |> run |> reportOf
            allWritten report
            let month = readWithout source ledger connect november
            Expect.equal ((categoryIn month rent).Assigned, (categoryIn month rent).OpenWriteBack) (eur 40000L, None) "Soll in BB, nichts offen"
            Expect.equal month.ToBeBudgeted (eur 60000L) "Zu verteilen 100 − 40"
            expectNoYnabEvents conn

        // budgeting-v7r2k: Im Fall vom 15.12. (C 78,70 €, Überziehungen −215,91 €) sieht ein Befehl ohne YNAB-Ziel die
        // 78,70 € und sperrt auch darüber nicht.
        testCase "Bei offener Überziehung gehen 70 € und 80 € auf eine nicht überzogene Kategorie durch, danach 8,70 € und −1,30 €" <| fun () ->
            let y = freshYear ()
            let november, december = $"{y}-11-01", $"{y}-12-01"
            let conn, connect = bbDb (Some (anchorOf november 78700L [ food, 0L; rent, 0L ]))
            use _ = conn
            let input, ledger = ledgerOf (overspentDecemberIn y)
            let source = sourceOf connect input december
            let target = CommandHandlers.OnlyInBb (QueryHandlers.bbMonthOrStandWith source connect)
            let assign amount =
                CommandHandlers.assignMoneyIn connect target t0 december december { CategoryId = onlyInList; Assigned = eur amount; CommandId = None }
                |> run |> reportOf |> allWritten
            Expect.equal (readWithout source ledger connect december).ToBeBudgeted (eur 78700L) "vorher 78,70 €"
            assign 70000L
            Expect.equal (readWithout source ledger connect december).ToBeBudgeted (eur 8700L) "nach 70 €"
            assign 80000L
            Expect.equal (readWithout source ledger connect december).ToBeBudgeted (eur -1300L) "nach 80 €: −1,30 €"

        // Review budgeting-hv4t8: Die Zahl der Buchungen ohne Kategorie braucht nur der Knopf zur Überziehung auf der
        // Seite. Ist sie nicht lesbar, plant ein Befehl ohne YNAB-Ziel trotzdem auf BBs Monat, und die Kategorie-Picker
        // zeigen BBs Zahlen. Vor dem Fix scheiterte das Zuweisen mit `LocalReadFailed`, der Picker kam ohne Zahlen.
        testCase "Ist die Zahl der Buchungen ohne Kategorie nicht lesbar, gelingen Zuweisen und Kategorie-Picker trotzdem" <| fun () ->
            let y = freshYear ()
            let november, december = $"{y}-11-01", $"{y}-12-01"
            let conn, connect = bbDb (Some (anchorOf november 78700L [ food, 0L; rent, 0L ]))
            use _ = conn
            let input, ledger = ledgerOf (overspentDecemberIn y)
            let healthy = sourceOf connect input december
            let source =
                { healthy with
                    Port = { healthy.Port with LoadUncategorizedCounts = fun _ -> async { return Error "Zählen gescheitert" } } }
            let target = CommandHandlers.OnlyInBb (QueryHandlers.bbMonthOrStandWith source connect)
            CommandHandlers.assignMoneyIn connect target t0 december december { CategoryId = onlyInList; Assigned = eur 70000L; CommandId = None }
            |> run
            |> reportOf
            |> allWritten
            match QueryHandlers.pickerFiguresWith (Some source) ledger connect december |> run with
            | Some figures -> Expect.equal figures.ToBeBudgeted (eur 8700L) "Zu verteilen nach 70 € aus BBs Kette"
            | None -> failtest "Zahlen der Picker erwartet"

        testCase "Mehrfach-Zuweisen schreibt nur in BB, nichts offen" <| fun () ->
            let conn, connect, source, ledger, target, november = commandSetup ()
            use _ = conn
            let request = { Direction = FromToBeBudgeted; Lines = [ { CategoryId = food; Amount = eur 5000L }; { CategoryId = rent; Amount = eur 7000L } ]; CommandId = None }
            let report = CommandHandlers.assignManyIn connect target t0 november november request |> run |> reportOf
            allWritten report
            let month = readWithout source ledger connect november
            Expect.equal ((categoryIn month food).Assigned, (categoryIn month rent).Assigned) (eur 5000L, eur 7000L) "Soll in BB"
            Expect.isTrue (month.Groups |> List.forall (fun g -> g.Categories |> List.forall (fun c -> c.OpenWriteBack.IsNone))) "nichts offen"
            expectNoYnabEvents conn

        testCase "Verschieben schreibt nur in BB, nichts offen, eine zweite Entscheidung zieht nichts zurück" <| fun () ->
            let conn, connect, source, ledger, target, november = commandSetup ()
            use _ = conn
            let move amount = { Source = CategorySide food; Target = CategorySide rent; Amount = eur amount; CommandId = None }
            CommandHandlers.moveMoneyIn connect target t0 november november (move 8000L) |> run |> reportOf |> allWritten
            CommandHandlers.moveMoneyIn connect target t0 november november (move 2000L) |> run |> reportOf |> allWritten
            let month = readWithout source ledger connect november
            Expect.equal ((categoryIn month food).Available, (categoryIn month rent).Available) (eur 10000L, eur 10000L) "Essen 20 − 10, Miete 0 + 10"
            Expect.equal ((categoryIn month food).OpenWriteBack, (categoryIn month rent).OpenWriteBack) (None, None) "nichts offen"
            expectNoYnabEvents conn

        // budgeting-m4r3z: „Zurücklegen“ mit Fälligkeit ohne YNAB-Ziel. Target 365 € jährlich, fällig 1.1. des Folgejahrs,
        // angelegt im November: Periode ab November. Im November 200 zugewiesen, Vortrag aus dem Anker 100. Im Dezember
        // zählen nur die 200: ceil((365 − 200) / 2) = 82,50. Mit dem Übertrag (300) wären es 32,50.
        testCase "Ohne YNAB-Ziel weist Targets anwenden bei Zurücklegen den Fehlbetrag aus den Zuweisungen der Periode zu" <| fun () ->
            let y = freshYear ()
            let october, november, december = $"{y}-10-01", $"{y}-11-01", $"{y}-12-01"
            let conn, connect = bbDb (Some (anchorOf october 100000L [ food, 0L; rent, 100000L ]))
            use _ = conn
            let input, ledger = ledgerOf []
            let inNovember = CommandHandlers.OnlyInBb (QueryHandlers.bbMonthOrStandWith (sourceOf connect input november) connect)
            let wanted =
                { NewGoal = eur 365000L; NewDate = Some $"{y + 1}-01-01"; NewRhythm = SetRhythm Yearly; NewDay = None; NewNeedsWholeAmount = Some true }
            match CommandHandlers.changeTargetIn connect None t0 november november { CategoryId = rent; Shown = None; Wanted = Some wanted; CommandId = None } |> run with
            | Ok (Ok (TargetWritten _)) -> ()
            | other -> failtest $"Target erwartet: {other}"
            CommandHandlers.assignMoneyIn connect inNovember t0 november november { CategoryId = rent; Assigned = eur 200000L; CommandId = None }
            |> run
            |> reportOf
            |> allWritten
            let inDecember = CommandHandlers.OnlyInBb (QueryHandlers.bbMonthOrStandWith (sourceOf connect input december) connect)
            let preview =
                match CommandHandlers.previewIn ledger connect inDecember t0 december december |> run with
                | Ok p -> p
                | Error e -> failtest $"Vorschau erwartet: {ynabErrorText e}"
            match CommandHandlers.applyIn ledger connect inDecember t0 december december preview |> run with
            | Ok (Applied report) ->
                allWritten report
                Expect.equal (report.Lines |> List.map (fun l -> l.CategoryId, l.NewAssigned)) [ rent, eur 82500L ] "geschrieben: 82,50"
            | other -> failtest $"Angewendet erwartet: {other}"
            Expect.equal (categoryIn (readWithout (sourceOf connect input december) ledger connect december) rent).Assigned (eur 82500L) "Soll in BB"

        // Bug budgeting-wjcqg (Entscheidung Roman 2026-12-17, ADR 0084 Nachtrag 2026-12-17): Blieb ein Monat der Periode leer,
        // zeigte „Zurücklegen“ bis zum Ende der Periode keinen Fehlbetrag. Target 365 € alle 3 Monate, fällig 1.3.: Periode ab
        // Januar, der Januar ohne Ereignis zählt 0, im Februar fehlen 365 / 2 = 182,50 €.
        testCase "Bei Zurücklegen zählt ein leerer Periodenmonat nach dem Anker 0, auf der Seite, in der Vorschau und bei Targets anwenden" <| fun () ->
            let conn, connect, february, source, ledger, destination = emptyJanuary (fun y -> $"{y}-12-01")
            use _ = conn
            let row = categoryIn (readWithout source ledger connect february) rent
            Expect.equal row.Underfunded (Some (eur 182500L)) "Seite"
            let preview = previewOf ledger connect destination february
            Expect.equal (preview.Lines |> List.map (fun l -> l.CategoryId, l.Underfunded)) [ rent, eur 182500L ] "Vorschau"
            match CommandHandlers.applyIn ledger connect destination t0 february february preview |> run with
            | Ok (Applied report) ->
                allWritten report
                Expect.equal (report.Lines |> List.map (fun l -> l.CategoryId, l.NewAssigned)) [ rent, eur 182500L ] "Bericht"
            | other -> failtest $"Angewendet erwartet: {other}"

        testCase "Ist der leere Periodenmonat der Ankermonat, bleibt der Fehlbetrag nicht gerechnet" <| fun () ->
            let conn, connect, february, source, ledger, destination = emptyJanuary (fun y -> $"{y + 1}-01-01")
            use _ = conn
            let row = categoryIn (readWithout source ledger connect february) rent
            Expect.isSome row.Target "das Target steht"
            Expect.isNone row.Underfunded "nicht gerechnet"
            Expect.isEmpty (previewOf ledger connect destination february).Lines "Vorschau ohne Zeile"

        // budgeting-wjcqg: Ob ein leerer Monat 0 zählt, hängt am Anker. Ist er nicht lesbar, darf BB nicht raten. Der Monat
        // kommt hier aus dem YNAB-Stand, weil die Kette denselben Anker braucht.
        testCase "Ist der Anker nicht lesbar, lehnen Vorschau und Targets anwenden ab, die Seite lädt ohne Fehlbetrag" <| fun () ->
            let y = freshYear ()
            let february = $"{y + 1}-02-01"
            let conn, connect = bbDb None
            use _ = conn
            setAsideTarget conn food (y + 1)
            BudgetEventsFixture.appendUnreadable conn (Budgeting.Events.AnchorStream $"{y}-12") "BudgetAnchoredFromYnab"
            let stand = standOf february 500000L 0L
            holdStand connect stand
            let _, ledger = ledgerOf []
            let destination = CommandHandlers.OnlyInBb (fun _ -> async { return Ok stand })
            let unreadable = Error (YnabError.LocalReadFailed CommandHandlers.PeriodAssignedUnreadableText)
            Expect.equal (CommandHandlers.previewIn ledger connect destination t0 february february |> run) unreadable "Vorschau"
            Expect.equal (CommandHandlers.applyIn ledger connect destination t0 february february (emptyPreview february) |> run |> Result.map ignore) unreadable "Targets anwenden"
            let noFetch : CommandHandlers.YnabPort =
                { FetchMonth = fun _ -> failwith "kein YNAB"
                  SetAssigned = fun _ _ _ -> failwith "kein YNAB"
                  WriteGoal = fun _ _ -> failwith "kein YNAB"
                  FetchCategoryGoals = fun () -> failwith "kein YNAB" }
            match QueryHandlers.budgetMonthWithLedger ledger connect noFetch t0 february february |> run with
            | Ok month ->
                Expect.isSome (categoryIn month food).Target "das Target steht"
                Expect.isNone (categoryIn month food).Underfunded "nicht gerechnet"
            | Error e -> failtest $"Monat erwartet: {ynabErrorText e}"

        // Review budgeting-wjcqg: Die Regel „leerer Monat nach dem Anker zählt 0“ gilt nur ohne YNAB-Ziel. Mit Ziel schreibt
        // das Lesen aus YNAB laufend einen Anker, ein Periodenmonat ohne Übernahme kann in YNAB Geld tragen. Vor dem Fix
        // zählte der leere Januar auch mit YNAB-Ziel 0, Seite und Vorschau zeigten 182,50 €, Targets anwenden wies zu viel zu.
        testCase "Mit YNAB-Ziel bleibt bei Zurücklegen ein leerer Periodenmonat nach dem Anker nicht gerechnet" <| fun () ->
            let y = freshYear ()
            let february = $"{y + 1}-02-01"
            let conn, connect = bbDb (Some (anchorOf $"{y}-12-01" 900000L [ food, 0L; rent, 0L ]))
            use _ = conn
            setAsideTarget conn food (y + 1)
            let stand = standOf february 500000L 0L
            holdStand connect stand
            let _, ledger = ledgerOf []
            let port : CommandHandlers.YnabPort =
                { FetchMonth = fun _ -> async { return Ok stand }
                  SetAssigned = fun _ _ _ -> failwith "nichts zuzuweisen"
                  WriteGoal = fun _ _ -> failwith "kein Goal"
                  FetchCategoryGoals = fun () -> failwith "keine Target-Übernahme" }
            match QueryHandlers.budgetMonthWithLedger ledger connect port t0 february february |> run with
            | Ok month ->
                Expect.isSome (categoryIn month food).Target "das Target steht"
                Expect.isNone (categoryIn month food).Underfunded "Seite: nicht gerechnet"
            | Error e -> failtest $"Monat erwartet: {ynabErrorText e}"
            let destination = CommandHandlers.WithYnab port
            let preview = previewOf ledger connect destination february
            Expect.isEmpty preview.Lines "Vorschau ohne Zeile"
            // Ohne Zeile meldet Targets anwenden die frische Vorschau; eine Zeile für Essen hieße zu viel zugewiesen.
            match CommandHandlers.applyIn ledger connect destination t0 february february preview |> run with
            | Ok (Applied report) -> Expect.isEmpty report.Lines "Targets anwenden weist nichts zu"
            | Ok (PreviewChanged fresh) -> Expect.isEmpty fresh.Lines "Targets anwenden plant nichts"
            | Error e -> failtest $"Targets anwenden ohne Zeile erwartet: {ynabErrorText e}"

        // budgeting-wjcqg: Ohne YNAB zog niemand mehr die Grenze des Monatsfensters (früher YNABs 404), ein direkter Aufruf
        // schrieb in jeden Monat.
        testCase "Ohne YNAB-Ziel lehnt jeder Befehl einen Monat außerhalb des Fensters mit „Monat nicht offen“ ab und hält nichts fest" <| fun () ->
            let y = freshYear ()
            let september, october, november = $"{y}-09-01", $"{y}-10-01", $"{y}-11-01"
            let december, january, february = $"{y}-12-01", $"{y + 1}-01-01", $"{y + 1}-02-01"
            let conn, connect = bbDb (Some (anchorOf $"{y}-08-01" 900000L [ food, 0L; rent, 0L ]))
            use _ = conn
            Budgeting.Persistence.holdMonthWindowOn conn { Months = [ october; november ]; FetchedAt = t0 }
            let input, ledger = ledgerOf []
            let destination = destinationOn connect input (DateOnly(y, 12, 20))
            monthlyTarget connect rent october
            let before = eventTypes conn
            for month in [ september; february ] do
                for name, result in commandsIn ledger connect destination december month do
                    // Pausieren lehnt vergangene Monate schon vor dem Lesen ab.
                    if not (month = september && name = "Pausieren") then
                        Expect.equal result (Error "Monat nicht offen") $"{name} in {month}"
            Expect.equal (eventTypes conn) before "nichts festgehalten"
            for month in [ december; january ] do
                for name, result in commandsIn ledger connect destination december month do
                    Expect.equal result (Ok ()) $"{name} in {month}"
            CommandHandlers.assignMoneyIn connect destination t0 december october { CategoryId = rent; Assigned = eur 1000L; CommandId = None }
            |> run
            |> reportOf
            |> allWritten

        // Review budgeting-wjcqg: Das Fenster prüft BB nur ohne YNAB-Ziel. Mit Ziel zieht YNAB die Grenze (404), BB fragt
        // YNAB und lehnt nicht selbst ab.
        testCase "Mit YNAB-Ziel lehnt BB einen Monat außerhalb des Fensters nicht selbst ab, der Befehl fragt YNAB" <| fun () ->
            let y = freshYear ()
            let december, february = $"{y}-12-01", $"{y + 1}-02-01"
            let conn, connect = bbDb (Some (anchorOf $"{y}-08-01" 900000L [ food, 0L; rent, 0L ]))
            use _ = conn
            Budgeting.Persistence.holdMonthWindowOn conn { Months = [ $"{y}-10-01"; $"{y}-11-01" ]; FetchedAt = t0 }
            let input, ledger = ledgerOf []
            let fetched = Collections.Concurrent.ConcurrentBag<string>()
            let port : CommandHandlers.YnabPort =
                { FetchMonth = fun month -> async { fetched.Add month; return Error (YnabError.NetworkError "kein Netz im Test") }
                  SetAssigned = fun _ _ _ -> failwith "nichts zuzuweisen"
                  WriteGoal = fun _ _ -> failwith "kein Goal"
                  FetchCategoryGoals = fun () -> failwith "keine Target-Übernahme" }
            let destination =
                Server.Api.destinationWith
                    (QueryHandlers.runningChainPortWith connect input)
                    connect
                    (Some { Token = "erfunden"; Budget = YnabBudgetId "budget" })
                    (fun _ _ -> port)
                    (DateOnly(y, 12, 20))
            for name, result in commandsIn ledger connect destination december february do
                Expect.notEqual result (Error "Monat nicht offen") $"{name}: keine Ablehnung durch BB"
            Expect.contains fetched february "YNAB gefragt"

        testCase "Ohne gehaltenes oder mit unlesbarem Fenster sind ohne YNAB-Ziel nur der laufende und der nächste Monat offen" <| fun () ->
            for unreadable in [ false; true ] do
                let y = freshYear ()
                let conn, connect = bbDb (Some (anchorOf $"{y}-10-01" 100000L [ food, 0L; rent, 0L ]))
                use _ = conn
                if unreadable then conn.Execute "DROP TABLE ynab_month_window" |> ignore
                let input, _ = ledgerOf []
                let destination = destinationOn connect input (DateOnly(y, 12, 20))
                let assign month =
                    CommandHandlers.assignMoneyIn connect destination t0 $"{y}-12-01" month { CategoryId = rent; Assigned = eur 1000L; CommandId = None } |> run
                Expect.equal (assign $"{y}-11-01") (Error (YnabError.MonthNotOpen $"{y}-11-01")) $"November, unlesbar: {unreadable}"
                for month in [ $"{y}-12-01"; $"{y + 1}-01-01" ] do
                    assign month |> reportOf |> allWritten

        // budgeting-wjcqg, Test-Doktrin Punkt 4: Wiederholt der Client einen Befehl mit derselben Id, antwortet BB aus dem
        // Ereignis: eine Entscheidung, jede Zeile beide Male `Written`.
        testCase "Zuweisen mit derselben Befehls-Id entscheidet ohne YNAB-Ziel einmal und meldet beide Male geschrieben" <| fun () ->
            let conn, connect, _, _, target, november = commandSetup ()
            use _ = conn
            let request = { CategoryId = rent; Assigned = eur 40000L; CommandId = Some (Guid.NewGuid()) }
            twiceOnce conn "AssignmentChangedInBb" (fun () -> CommandHandlers.assignMoneyIn connect target t0 november november request |> run |> reportOf)

        testCase "Verschieben mit derselben Befehls-Id entscheidet ohne YNAB-Ziel einmal und meldet beide Male geschrieben" <| fun () ->
            let conn, connect, _, _, target, november = commandSetup ()
            use _ = conn
            let request = { Source = CategorySide food; Target = CategorySide rent; Amount = eur 8000L; CommandId = Some (Guid.NewGuid()) }
            twiceOnce conn "MoneyMoved" (fun () -> CommandHandlers.moveMoneyIn connect target t0 november november request |> run |> reportOf)

        testCase "Ausgleichen nach Zu verteilen mit derselben Befehls-Id entscheidet ohne YNAB-Ziel einmal und meldet beide Male geschrieben" <| fun () ->
            let conn, connect, source, ledger, target, november = commandSetup ()
            use _ = conn
            let request = { Direction = ToToBeBudgeted; Lines = [ { CategoryId = food; Amount = eur 5000L } ]; CommandId = Some (Guid.NewGuid()) }
            twiceOnce conn "AssignmentChangedInBb" (fun () -> CommandHandlers.assignManyIn connect target t0 november november request |> run |> reportOf)
            let month = readWithout source ledger connect november
            Expect.equal ((categoryIn month food).Available, month.ToBeBudgeted) (eur 15000L, eur 105000L) "Essen 20 − 5, Zu verteilen 100 + 5"

        testCase "Targets anwenden mit derselben Befehls-Id entscheidet ohne YNAB-Ziel einmal und meldet beide Male geschrieben" <| fun () ->
            let conn, connect, _, ledger, target, november = commandSetup ()
            use _ = conn
            monthlyTarget connect rent november
            let preview = { previewOf ledger connect target november with CommandId = Some (Guid.NewGuid()) }
            twiceOnce conn "TargetsApplied" (fun () ->
                match CommandHandlers.applyIn ledger connect target t0 november november preview |> run with
                | Ok (Applied report) -> report
                | other -> failtest $"Angewendet erwartet: {other}")

        testCase "Target ändern, Pause, Targets anwenden und Erneut senden laufen nur in BB, ohne Markierung „nicht in YNAB“" <| fun () ->
            let conn, connect, source, ledger, target, november = commandSetup ()
            use _ = conn
            let wanted = { NewGoal = eur 50000L; NewDate = None; NewRhythm = SetRhythm Monthly; NewDay = None; NewNeedsWholeAmount = None }
            match CommandHandlers.changeTargetIn connect None t0 november november { CategoryId = rent; Shown = None; Wanted = Some wanted; CommandId = None } |> run with
            | Ok (Ok (TargetWritten (Some _))) -> ()
            | other -> failtest $"Target erwartet: {other}"
            let withTarget = readWithout source ledger connect november
            Expect.isSome (categoryIn withTarget rent).Target "Target in BB"
            Expect.isNone (categoryIn withTarget rent).TargetInYnab "keine Markierung „nicht in YNAB“"

            let pause intent = { CategoryId = rent; Intent = intent; CommandId = None }
            let loadPaused = Budgeting.Persistence.loadPausedCategoriesWith connect
            Expect.equal (CommandHandlers.setTargetPauseIn connect loadPaused target t0 november november (pause PauseTarget) |> run) (Ok (Ok (Some PausedInBb))) "pausiert"
            Expect.equal (CommandHandlers.setTargetPauseIn connect loadPaused target t0 november november (pause LiftPause) |> run) (Ok (Ok None)) "Pause aufgehoben"

            let preview =
                match CommandHandlers.previewIn ledger connect target t0 november november |> run with
                | Ok p -> p
                | Error e -> failtest $"Vorschau erwartet: {ynabErrorText e}"
            Expect.equal (preview.Lines |> List.map (fun l -> l.CategoryId, l.NewAssigned)) [ rent, eur 50000L ] "Miete bekommt 50"
            let applicationId =
                match CommandHandlers.applyIn ledger connect target t0 november november preview |> run with
                | Ok (Applied report) ->
                    allWritten report
                    Expect.equal report.ActualToBeBudgeted (Some (eur 50000L)) "Zu verteilen aus BBs Monat"
                    Guid.Parse report.ApplicationId
                | other -> failtest $"Angewendet erwartet: {other}"
            match CommandHandlers.retryFailedIn connect target t0 applicationId |> run with
            | Ok report -> allWritten report
            | Error e -> failtest $"Bericht erwartet: {ynabErrorText e}"
            let month = readWithout source ledger connect november
            Expect.equal ((categoryIn month rent).Assigned, (categoryIn month rent).OpenWriteBack, (categoryIn month rent).TargetInYnab) (eur 50000L, None, None) "Soll, nichts offen, keine Markierung"
            expectNoYnabEvents conn
    ]


// ============================================
// Historie ohne YNAB-Ziel (budgeting-h4r7n)
// ============================================

// Bug budgeting-h4r7n: Ohne YNAB-Ziel schreiben die Budget-Befehle nur ihre Entscheidung, ohne Ergebnis-Ereignis. Der
// Bericht nach dem Befehl zählte die Zeile als geschrieben, der Tab Historie und die Allgemeine Historie zeigten sie
// dauerhaft als „noch offen“ (`HistoryOpen`, `RunOpen`). Ohne Ziel heißt ein fehlendes Ergebnis jetzt auch dort
// „geschrieben“ (`Domain.historyWithoutYnab`), mit Ziel bleibt es „noch offen“.

let private historyMovement origin (latest: LineOutcome option) (replacedBy: Guid option) : HistoryMovement =
    { MovementId = Guid.NewGuid()
      ApplicationId = Guid.NewGuid()
      OccurredAt = t0
      Origin = origin
      Month = "2031-11-01"
      CategoryId = food
      CategoryName = "Essen"
      OldAssigned = eur 0L
      NewAssigned = eur 10000L
      Counterpart = None
      Latest = latest
      ReplacedBy = replacedBy }

/// Eine Target-Änderung des Altbestands: angelegt mit Datum, also in zwei Schritten.
let private legacyChange (latest: LineOutcome option) (dateStep: LineOutcome option) (sent: bool) : HistoryTargetChange =
    { ChangeId = Guid.NewGuid()
      OccurredAt = t0
      Month = "2031-11-01"
      CategoryId = rent
      CategoryName = "Miete"
      ChangeKind = TargetCreated Monthly
      GoalBefore = None
      GoalAfter = Some (eur 50000L)
      DateBefore = None
      DateAfter = Some "2032-06-01"
      DayBefore = None
      DayAfter = None
      Latest = latest
      DateStep = dateStep
      SentToYnab = sent }

let private statusesOf (entries: HistoryEntry list) : HistoryStatus option list =
    entries |> List.map (fun e -> (historyEntryLine e).Status)

let private historyPureTests =
    testList "Historie ohne YNAB-Ziel (rein)" [
        testCase "Eine Entscheidung in BB ohne Ergebnis steht als geschrieben, Zuweisen, Verschieben und Targets anwenden" <| fun () ->
            let entries = [ MoneyAssigned; MoneyMoved; TargetsApplied ] |> List.map (fun d -> Movement (historyMovement (Decision d) None None))
            Expect.equal (statusesOf (historyWithoutYnab entries)) [ Some HistoryWritten; Some HistoryWritten; Some HistoryWritten ] "geschrieben"
            Expect.equal (statusesOf entries) [ Some HistoryOpen; Some HistoryOpen; Some HistoryOpen ] "ohne die Funktion noch offen"

        testCase "Vorhandene Ergebnisse, ersetzte Bewegungen und Bewegungen aus YNAB bleiben unverändert" <| fun () ->
            let entries =
                [ historyMovement (Decision MoneyAssigned) (Some (Failed "Rate-Limit")) None
                  historyMovement (Decision MoneyMoved) (Some ChangedInYnab) None
                  historyMovement (Decision MoneyMoved) (Some WithdrawnInBb) None
                  historyMovement (Decision TargetsApplied) None (Some (Guid.NewGuid()))
                  historyMovement (Decision MoneyAssigned) (Some WithdrawnInBb) (Some (Guid.NewGuid()))
                  historyMovement ObservedInYnab None None
                  historyMovement TakenOverFromYnab None None ]
                |> List.map Movement
            Expect.equal (historyWithoutYnab entries) entries "unverändert"

        testCase "Eine Target-Änderung des Altbestands ohne Ergebnis oder ohne Schritt 2 steht nicht als noch offen" <| fun () ->
            let changes =
                [ legacyChange None None true
                  legacyChange (Some Written) None true
                  { legacyChange None None true with ChangeKind = TargetEdited; DateAfter = None } ]
                |> List.map TargetChanged
            Expect.equal (statusesOf changes) [ Some HistoryOpen; Some HistoryOpen; Some HistoryOpen ] "ohne die Funktion noch offen"
            Expect.equal (statusesOf (historyWithoutYnab changes)) [ Some HistoryWritten; Some HistoryWritten; Some HistoryWritten ] "geschrieben"

        testCase "Target-Änderungen mit Ergebnis, nur in BB, und Pausen bleiben unverändert" <| fun () ->
            let pause : HistoryPause = { EventId = Guid.NewGuid(); OccurredAt = t0; Month = "2031-11-01"; CategoryId = rent; CategoryName = "Miete" }
            let entries =
                [ TargetChanged (legacyChange (Some (Failed "Rate-Limit")) None true)
                  TargetChanged (legacyChange (Some Written) (Some (Failed "Datum")) true)
                  TargetChanged (legacyChange (Some ChangedInYnab) None true)
                  TargetChanged (legacyChange None None false)
                  TargetPaused pause
                  PauseLifted pause ]
            Expect.equal (historyWithoutYnab entries) entries "unverändert"
            Expect.equal
                (statusesOf (historyWithoutYnab entries))
                [ Some (HistoryFailed "Rate-Limit"); Some (HistoryPartlyWritten "Datum"); Some HistoryChangedInYnab; None; None; None ]
                "Stände"
    ]

/// Die Lese-Quellen der Historie auf der eigenen Datenbank, Kassenbuch leer.
let private historyPortOn (connect: unit -> SqliteConnection) : QueryHandlers.HistoryPort =
    { LoadMovements = Budgeting.Persistence.loadMovementsWith connect
      LoadPauseEvents = Budgeting.Persistence.loadPauseEventsWith connect
      LoadTargetChanges = Budgeting.Persistence.loadTargetChangesWith connect
      LoadAllPauseEvents = fun () -> Budgeting.Persistence.loadAllPauseEventsWith connect
      LoadAllTargetChanges = fun () -> Budgeting.Persistence.loadAllTargetChangesWith connect
      LoadMonthlyActivity = fun _ _ -> async { return [] } }

let private movementsOf (entries: HistoryEntry list) : HistoryMovement list =
    entries |> List.choose (function Movement m -> Some m | _ -> None)

let private historyHandlerTests =
    testList "Historie ohne YNAB-Ziel (Handler)" [
        // Kaputt-Szenario vor dem Fix: jede Bewegung `Latest = None`, Stand `HistoryOpen`, Durchläufe `RunOpen`.
        // Intakt-Szenario: dieselben Bewegungen mit YNAB-Ziel bleiben „noch offen“.
        testCase "Zuweisen, Verschieben und Targets anwenden ohne Ziel stehen in beiden Historien als geschrieben, mit Ziel noch offen" <| fun () ->
            let conn, connect, _, ledger, target, november = commandSetup ()
            use _ = conn
            CommandHandlers.assignMoneyIn connect target t0 november november { CategoryId = rent; Assigned = eur 40000L; CommandId = None } |> run |> reportOf |> allWritten
            let move = { Source = CategorySide food; Target = CategorySide rent; Amount = eur 8000L; CommandId = None }
            CommandHandlers.moveMoneyIn connect target t0 november november move |> run |> reportOf |> allWritten
            let wanted = { NewGoal = eur 60000L; NewDate = None; NewRhythm = SetRhythm Monthly; NewDay = None; NewNeedsWholeAmount = None }
            match CommandHandlers.changeTargetIn connect None t0 november november { CategoryId = rent; Shown = None; Wanted = Some wanted; CommandId = None } |> run with
            | Ok (Ok (TargetWritten (Some _))) -> ()
            | other -> failtest $"Target erwartet: {other}"
            let preview =
                match CommandHandlers.previewIn ledger connect target t0 november november |> run with
                | Ok p -> p
                | Error e -> failtest $"Vorschau erwartet: {ynabErrorText e}"
            match CommandHandlers.applyIn ledger connect target t0 november november preview |> run with
            | Ok (Applied report) -> allWritten report
            | other -> failtest $"Angewendet erwartet: {other}"
            let port = historyPortOn connect
            let firstDay = dayOf november
            let category active =
                match QueryHandlers.categoryHistory port active rent firstDay |> run with
                | Ok history -> history.Entries
                | Error message -> failtest message
            let general active =
                match QueryHandlers.budgetHistory port active |> run with
                | Ok entries -> entries
                | Error message -> failtest message
            let without = movementsOf (category false)
            Expect.equal (without |> List.map (fun m -> m.Origin) |> List.sort) (List.sort [ Decision MoneyAssigned; Decision MoneyMoved; Decision TargetsApplied ]) "drei Bewegungen der Miete"
            Expect.isTrue (without |> List.forall (fun m -> m.Latest = Some Written)) $"ohne Ziel geschrieben: {without}"
            Expect.isTrue (category false |> List.forall (fun e -> (historyEntryLine e).Status <> Some HistoryOpen)) "keine Zeile noch offen"
            Expect.isTrue (movementsOf (category false) |> List.forall (fun m -> (historyLine m).Status = Some HistoryWritten)) "Stand geschrieben"
            let runs = historyRuns (movementsOf (general false))
            Expect.equal (List.length runs) 3 "drei Durchläufe"
            Expect.isTrue (runs |> List.forall (fun r -> r.Status = RunWritten)) $"kein Durchlauf noch offen: {runs |> List.map (fun r -> r.Status)}"
            // Mit YNAB-Ziel bleibt alles wie heute.
            Expect.isTrue (movementsOf (category true) |> List.forall (fun m -> m.Latest = None && (historyLine m).Status = Some HistoryOpen)) "mit Ziel noch offen"
            Expect.isTrue (historyRuns (movementsOf (general true)) |> List.forall (fun r -> r.Status = RunOpen)) "mit Ziel Durchläufe noch offen"
    ]

// ============================================
// Über die Datenbank der Anwendung (API-Adapter)
// ============================================

/// Ein eigener Monat je Fall auf der geteilten Datenbank, weit vor jedem Anker und jedem anderen Test (ab 1988).
let private sharedMonthCounter = ref 0

let private freshSharedDay () : DateOnly =
    let i = Threading.Interlocked.Increment sharedMonthCounter
    DateOnly(1988 + i / 12, i % 12 + 1, 15)

let private sharedTests =
    // Geteilt: die In-Memory-DB der Anwendung. `Api.budgetMonthFor` liest Kategorienliste und Monats-Stream dort,
    // `Api.assignMoneyWith` und `Api.retryFailedTargetsWith` lesen YNAB-Stand und Anker dort und schreiben ihr
    // Ereignis dorthin, Targets prüfen liest dort das Kassenbuch. Isolation über eigene Monate (ab 1988) und neue
    // Kategorie-Ids.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Budget ohne YNAB über die Datenbank der Anwendung" [
        // Gegenprobe: ohne den Zweig ohne Ziel käme der Satz zu Token oder Budget, bei einem Token aus Leerzeichen würfe
        // die Port-Fabrik.
        testCase "Die Budget-Seite liest ohne YNAB-Ziel über den API-Weg BBs Monat aus der Kette, ohne Satz zu Token oder Budget" <| fun () ->
            let y = freshYear ()
            let october, november = $"{y}-10-01", $"{y}-11-01"
            let conn, connect = bbDb (Some (anchorOf october 50000L [ food, 20000L ]))
            use _ = conn
            let input, _ = ledgerOf [ Some food, $"{y}-11-03", -5000L ]
            let source = sourceOf connect input november
            let noPort = fun (_: string) (_: YnabBudgetId) -> failwith "ohne YNAB-Ziel kein Port"
            Budgeting.Persistence.initializeBudgetingSchema ()
            for token, budget in [ None, Some "b"; Some "t", None; Some " ", Some "b" ] do
                match Server.Api.budgetMonthFor (Server.YnabTarget.explain token budget None |> Result.toOption) november noPort source (DateOnly(y, 11, 20)) t0 |> run with
                | Ok read ->
                    Expect.equal read.Month november $"{token} {budget}: Monat"
                    Expect.equal read.ToBeBudgeted (eur 50000L) $"{token} {budget}: Zu verteilen aus BBs Kette"
                    Expect.isNone read.ToBeBudgetedInYnab $"{token} {budget}: ohne Ziel kein Vergleich"
                | Error e -> failtest $"{token} {budget}: Monat erwartet, kam {e}"

        // Review budgeting-mz7gg: bisher erwartete jeder Test ohne Ziel auf API-Ebene nur die Ablehnung. Gegenprobe:
        // `destinationWith` gibt ohne Ziel `Error (RefusedByBb NoBbMonthText)` zurück, dann scheitert das Zuweisen.
        testCase "Zuweisen ohne YNAB-Ziel gelingt über den API-Weg auf einem YNAB-Stand und schreibt nur in BB" <| fun () ->
            Budgeting.Persistence.initializeBudgetingSchema ()
            let day = freshSharedDay ()
            let month = Server.Budgeting.Domain.currentMonthKey day
            let category = Guid.NewGuid()
            let stand = standOf month 70000L 9000L
            holdStand global.Persistence.getConnection
                { stand with Categories = stand.Categories |> List.map (fun c -> if c.Id = food then { c with Id = category } else c) }
            let noPort = fun (_: string) (_: YnabBudgetId) -> failwith "ohne YNAB-Ziel kein Port"
            let now = DateTime(day.Year, day.Month, day.Day, 9, 0, 0, DateTimeKind.Utc)
            let report =
                match Server.Api.assignMoneyWith (Server.YnabTarget.explain None (Some "b") None |> Result.toOption) noPort day now month { CategoryId = category; Assigned = eur 25000L; CommandId = None } |> run with
                | Ok report -> report
                | Error e -> failtest $"Bericht erwartet: {e}"
            allWritten report
            use conn = global.Persistence.getConnection ()
            let types =
                conn.Query<string>(
                    "SELECT event_type FROM events WHERE stream_id = @stream ORDER BY position",
                    {| stream = Budgeting.Events.streamIdOf (Budgeting.Events.MonthStream (month.Substring(0, 7))) |})
                |> List.ofSeq
            Expect.equal types [ "AssignmentChangedInBb" ] "nur die Entscheidung, nichts YNAB-artiges"
            // Erneut senden ohne Ziel liefert nur den Bericht, Zu verteilen aus dem Stand.
            match Server.Api.retryFailedTargetsWith (Server.YnabTarget.explain None (Some "b") None |> Result.toOption) noPort day now report.ApplicationId |> run with
            | Ok again ->
                allWritten again
                Expect.equal again.ActualToBeBudgeted (Some (eur 70000L)) "Zu verteilen aus dem YNAB-Stand"
            | Error e -> failtest $"Bericht erwartet: {e}"

        // budgeting-h4r7n, Test-Doktrin Punkt 3: die Record-Felder `getCategoryHistory` und `getBudgetHistory` in
        // `budgetApiWith` fragen das YNAB-Ziel aus `setting` (`Api.categoryHistoryWith`, `Api.budgetHistoryWith`). Ohne
        // Ziel (hier ohne Token; welche Settings „ohne Ziel“ heißen, prüft `YnabTargetTests`) `Written`, mit Ziel `None`.
        // Gegenprobe: in einem der beiden `*With` das gelesene Ziel durch `true` ersetzt, dann bleibt ohne Ziel `None`.
        testCase "Beide Historie-Endpoints fragen das YNAB-Ziel: ohne Ziel geschrieben, mit Ziel noch ohne Ergebnis" <| fun () ->
            Budgeting.Persistence.initializeBudgetingSchema ()
            Ledger.Persistence.initializeLedgerSchema ()
            let day = freshSharedDay ()
            let month = Server.Budgeting.Domain.currentMonthKey day
            let category = Guid.NewGuid()
            let stored : Budgeting.Persistence.Movement =
                { Id = Guid.NewGuid(); ApplicationId = Guid.NewGuid(); OccurredAt = DateTime(day.Year, day.Month, day.Day, 9, 0, 0, DateTimeKind.Utc)
                  Origin = MoneyAssigned; Month = month; CategoryId = category; CategoryName = "H4 Miete"; OldAssigned = 0L; NewAssigned = 25000L }
            let stored = BudgetEventsFixture.recordGroups [ stored ] |> List.head
            let noPort = fun (_: string) (_: YnabBudgetId) -> failwith "die Historie fragt YNAB nicht"
            let apiWith (token: string option) (budget: string option) =
                let setting key = async { return (if key = Server.YnabTarget.TokenSettingKey then token elif key = Server.YnabTarget.BudgetSettingKey then budget else None) }
                Server.Api.budgetApiWith setting noPort noPort (fun () -> t0) (TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin")
            let latestIn (api: Shared.Api.BudgetApi) =
                let fromCategory =
                    match api.getCategoryHistory { CategoryId = category; Month = month } |> run with
                    | Ok history -> history.Entries |> movementsOf |> List.map (fun m -> m.MovementId, m.Latest)
                    | Error message -> failtest message
                let fromGeneral =
                    match api.getBudgetHistory () |> run with
                    | Ok entries -> entries |> movementsOf |> List.filter (fun m -> m.CategoryId = category) |> List.map (fun m -> m.MovementId, m.Latest)
                    | Error message -> failtest message
                fromCategory, fromGeneral
            Expect.equal (latestIn (apiWith None (Some "b"))) ([ stored.Id, Some Written ], [ stored.Id, Some Written ]) "ohne Ziel geschrieben"
            Expect.equal (latestIn (apiWith (Some "t") (Some "b"))) ([ stored.Id, None ], [ stored.Id, None ]) "mit Ziel ohne Ergebnis"

        // Kriterium 8: dieselben Zahlen wie die Seite. Die Übersicht und die Leiste Monatserster lesen im Client über
        // `getBudgetMonth`, die Kategorie-Picker über `pickerFiguresWith`, Targets prüfen über `bbTargetCheckPortWith`.
        // Gegenprobe: `FetchMonth` in `bbTargetCheckPortWith` liest den YNAB-Stand statt BBs Monat, dann fehlt „Nur in der
        // Liste“.
        testCase "Kategorie-Picker und Targets prüfen zeigen dieselben Zahlen und Namen wie die Seite" <| fun () ->
            let y = freshYear ()
            let october, november = $"{y}-10-01", $"{y}-11-01"
            let conn, connect = bbDb (Some (anchorOf october 60000L [ food, 20000L; rent, 5000L ]))
            use _ = conn
            let input, ledger = ledgerOf [ Some food, $"{y}-11-03", -7000L ]
            let source = sourceOf connect input november
            let page = readWithout source ledger connect november
            match QueryHandlers.pickerFiguresWith (Some source) ledger connect november |> run with
            | Some figures ->
                Expect.equal figures.ToBeBudgeted page.ToBeBudgeted "Zu verteilen"
                for id in [ food; rent; onlyInList ] do
                    Expect.equal (figures.Available |> Map.tryFind id) (Some (categoryIn page id).Available) $"Verfügbar {id}"
            | None -> failtest "Zahlen erwartet"
            // Der echte Port von Targets prüfen ohne Ziel; das Kassenbuch ist das der Anwendung (für die frischen Ids leer).
            Ledger.Persistence.initializeLedgerSchema ()
            match QueryHandlers.targetCheck (QueryHandlers.bbTargetCheckPortWith connect source) (DateOnly(y, 11, 20)) |> run with
            | Ok data ->
                Expect.equal
                    (data.Categories |> List.map (fun c -> c.Name, c.GroupName) |> Set.ofList)
                    (set [ "Essen", "Alltag"; "Miete", "Fixkosten"; "Nur in der Liste", "Fixkosten" ])
                    "Namen und Gruppen aus der Liste"
            | Error e -> failtest e

        // budgeting-j0n8b: die Ladezeit-Zeile von `Api.budgetMonthFor` ohne Ziel mit der gemessenen Kette (eigene
        // Datenbank für Anker und Monats-Streams, Kassenbuch als Fake, Fake-Uhr). Die Kategorienliste des Monats liest
        // `budgetMonthFor` aus der Datenbank der Anwendung; `kategorien` rechnet der Test deshalb aus der Liste, die dort
        // gerade steht. Die Fake-Uhr steht still; jede Abfrage des Fake-Kassenbuchs stellt sie um eine eigene Zehnerpotenz
        // vor (ab 100 ms), jedes Öffnen der Datenbank um 1 ms. So trägt jede Dauer in der Zeile, welche Abfragen in ihr
        // liefen: die Ziffer an der Stelle einer Einheit ist die Zahl ihrer Aufrufe (weniger als zehn je Schritt).
        // Gegenproben: `timedLedgerInput` zählt die Buchungen nicht, `runningChainPortTimedWith` zählt die Ereignisse
        // eines Monats nicht, in `timedLedgerInput` `kb_salden` und `kb_aktivitaet` vertauscht, in
        // `runningChainPortTimedWith` `anker` und `summen` oder `ereignisse_bis_anker` und `ereignisse_monate` vertauscht,
        // `LoadAnchor` ohne `timer.Time`: jeweils rot.
        testCase "Die Ladezeit-Zeile misst jeden Schritt unter seinem Namen, zählt Monate, Kategorien, Ereignisse und Buchungen und nennt keinen Betrag, Namen oder Id" <| fun () ->
            Budgeting.Persistence.initializeBudgetingSchema ()
            let y = freshYear ()
            let october, november, december = $"{y}-10-01", $"{y}-11-01", $"{y}-12-01"
            let conn, connect = bbDb (Some (anchorOf october 50000L [ food, 20000L ]))
            use _ = conn
            let strangeName = "Zauberwald-Kasse"
            let striking = 4711230L
            let input, ledger = ledgerOf [ Some food, $"{y}-11-03", -striking ]
            let notInYnab : Ledger.Domain.Entry =
                { Id = Ledger.Events.newEntryId ()
                  AccountId = Ledger.Events.newLedgerAccountId ()
                  Date = dayOf $"{y}-11-04"
                  Amount = eur -striking
                  Payee = Some strangeName
                  Memo = Some strangeName
                  Category = Some { CategoryId = YnabCategoryId food; CategoryName = strangeName }
                  Splits = []
                  Cleared = Ledger.Events.Uncleared
                  TransferEntryId = None
                  TransferAccountId = None
                  SplitTransferCounterparts = Map.empty
                  Removal = None
                  Approved = false
                  FlagColor = None
                  FlagName = None
                  ReviewMarkWriteBackFailure = None
                  CategorizationWriteBackFailure = None
                  FlagWriteBackFailure = None
                  MemoWriteBackFailure = None
                  AmountWriteBackFailure = None
                  PayeeWriteBackFailure = None
                  LinkedToYnab = false
                  PushToYnabFailure = None
                  PayeeBeforeTransfer = None
                  PossibleDuplicate = None; PendingReplacement = None; MergedIntoEntryId = None; AwaitsCounterpartLink = false }
            let input = { input with EntriesNotInYnab = fun () -> async { return [ notInYnab; { notInYnab with Id = Ledger.Events.newEntryId () } ] } }
            // Eine Übernahme im Ankermonat: das eine Ereignis bis zum Anker.
            let octoberId = match Budgeting.Events.monthIdOf october with Ok id -> id | Error e -> failtest e
            Budgeting.Persistence.appendOn
                conn
                (Budgeting.Events.MonthStream octoberId)
                [ t0, Budgeting.Events.BudgetEvent.BudgetTakenOverFromYnab
                          { Month = octoberId; Categories = [ { CategoryId = food; CategoryName = "Essen"; Assigned = 20000L } ] } ]
            |> ignore
            // Drei Entscheidungen in zwei Monaten der Kette (November, Dezember), eine mit dem auffälligen Betrag.
            let target = CommandHandlers.OnlyInBb (QueryHandlers.bbMonthOrStandWith (sourceOf connect input december) connect)
            for month, id, amount in [ november, food, striking; december, food, 10000L; december, rent, 20000L ] do
                match CommandHandlers.assignMoneyIn connect target t0 december month { CategoryId = id; Assigned = eur amount; CommandId = None } |> run with
                | Ok (Ok _) -> ()
                | other -> failtest $"Zuweisen {month} erwartet: {other}"
            let now = ref 0L
            let units =
                Map.ofList
                    [ "kb_kategorien", 100L; "kb_aktivitaet", 1_000L; "kb_unkategorisiert", 10_000L
                      "kb_erste_buchung", 100_000L; "kb_nicht_in_ynab", 1_000_000L; "kb_salden", 10_000_000L ]
            let calls = Collections.Generic.Dictionary<string, int64>()
            let clocked (step: string) (work: unit -> Async<'T>) : Async<'T> =
                async {
                    calls[step] <- (match calls.TryGetValue step with | true, n -> n + 1L | _ -> 1L)
                    now.Value <- now.Value + units[step]
                    return! work ()
                }
            let clockedInput : QueryHandlers.LedgerInputPort =
                { KnownCategories = fun () -> clocked "kb_kategorien" input.KnownCategories
                  MonthlyActivity = fun ids days -> clocked "kb_aktivitaet" (fun () -> input.MonthlyActivity ids days)
                  EntriesNotInYnab = fun () -> clocked "kb_nicht_in_ynab" input.EntriesNotInYnab
                  UncategorizedByMonth = fun days -> clocked "kb_unkategorisiert" (fun () -> input.UncategorizedByMonth days)
                  UncategorizedCountByMonth = fun days -> clocked "kb_unkategorisiert_zahl" (fun () -> input.UncategorizedCountByMonth days)
                  InflowFromOutsideByMonth = input.InflowFromOutsideByMonth
                  BalancesAtMonthEnds = fun days -> clocked "kb_salden" (fun () -> input.BalancesAtMonthEnds days)
                  FirstEntryDate = fun () -> clocked "kb_erste_buchung" input.FirstEntryDate }
            let clockedConnect () =
                now.Value <- now.Value + 1L
                connect ()
            let timer = ReadTiming.ReadTimer((fun () -> now.Value), 1000L)
            let source : QueryHandlers.RunningChainSource =
                { Port = QueryHandlers.runningChainPortTimedWith timer clockedConnect (QueryHandlers.timedLedgerInput timer clockedInput); CurrentMonth = december }
            let noPort = fun (_: string) (_: YnabBudgetId) -> failwith "ohne YNAB-Ziel kein Port"
            let lines = Collections.Generic.List<string>()
            let read =
                ReadTiming.timedRead lines.Add timer "getBudgetMonth" (ReadTiming.ChainRead december) false (fun () ->
                    Server.Api.budgetMonthFor None december noPort source (DateOnly(y, 12, 20)) t0)
                |> run
            Expect.isOk read "Monat gelesen"
            let line = Expect.wantSome (List.ofSeq lines |> List.tryExactlyOne) "genau eine Zeile"
            let pairs = ReadTimingFixture.pairsOf line
            let valueOf key = pairs |> List.pick (fun pair -> match pair.Split('=') with [| k; v |] when k = key -> Some v | _ -> None)
            let listed =
                match CategoryList.loadWith global.Persistence.getConnection |> run with
                | Ok list -> QueryHandlers.listedMonthCategories list |> List.map (fun c -> c.Id)
                | Error e -> failtest e
            // Die Kette lädt vom Monat nach dem Anker bis zwölf Monate nach dem laufenden: November bis Dezember im Folgejahr.
            Expect.equal (valueOf "kette_monate") "14" "November bis Dezember im Folgejahr"
            Expect.equal (valueOf "kategorien") (string (inflowId :: food :: listed |> List.distinct |> List.length)) "Inflow, Anker und Liste"
            Expect.equal (valueOf "ereignisse_monate") "3" "drei Entscheidungen"
            Expect.equal (valueOf "ereignisse_bis_anker") "1" "die Übernahme im Ankermonat"
            Expect.equal (valueOf "buchungen_nicht_in_ynab") "2" "zwei Buchungen nicht in YNAB"
            Expect.equal (valueOf "ergebnis") "ok" "ergebnis"
            for forbidden in [ "4711"; "4711,23"; "4711.23"; string striking; strangeName ] do
                Expect.isFalse (line.Contains forbidden) $"kein {forbidden} in der Zeile"
            Expect.isFalse (Text.RegularExpressions.Regex.IsMatch(line, "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-")) "keine Guid"
            for pair in pairs do
                Expect.isTrue (ReadTimingFixture.pairShape.IsMatch pair) $"Form von {pair}"
            // Jede Abfrage des Kassenbuchs lief und steht unter ihrem Namen mit genau ihrer Dauer.
            let millisOf step = int64 (valueOf $"{step}_ms")
            for KeyValue (step, unit) in units do
                let called = match calls.TryGetValue step with | true, n -> n | _ -> 0L
                Expect.isGreaterThan called 0L $"{step} lief"
                Expect.equal (millisOf step) (called * unit) $"{step}_ms"
            // Die Aufrufe einer Abfrage innerhalb einer Dauer: die Ziffer an der Stelle ihrer Einheit.
            let callsWithin (ms: int64) step = ms / units[step] % 10L
            let dbOnly step =
                let ms = millisOf step
                Expect.isTrue (ms > 0L && ms < 100L) $"{step}_ms nur Datenbank: {ms}"
                ms
            dbOnly "anker" |> ignore
            let untilAnchorMs, monthsEventsMs = dbOnly "ereignisse_bis_anker", dbOnly "ereignisse_monate"
            let totals, months = millisOf "summen", millisOf "monate"
            Expect.equal (totals % 100L) untilAnchorMs "summen: Datenbank nur über ereignisse_bis_anker"
            Expect.equal (months % 100L) monthsEventsMs "monate: Datenbank nur über ereignisse_monate"
            Expect.equal
                ([ "kb_erste_buchung"; "kb_nicht_in_ynab"; "kb_salden" ] |> List.map (callsWithin totals))
                [ 1L; 0L; 0L ]
                "summen: erste Buchung, keine Buchungen außerhalb YNAB, keine Salden"
            Expect.equal
                ([ "kb_erste_buchung"; "kb_nicht_in_ynab"; "kb_salden" ] |> List.map (callsWithin months))
                [ 0L; 1L; 1L ]
                "monate: Buchungen außerhalb YNAB und Salden, keine erste Buchung"

    ]

[<Tests>]
let tests = testList "Budget ohne YNAB, Seite aus der Kette" [ domainTests; readTests; commandTests; historyPureTests; historyHandlerTests; sharedTests ]
