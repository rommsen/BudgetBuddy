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
// Stellen, die den Live-Anschluss prüfen (Test-Doktrin Punkt 3): `Api.budgetMonthFor` (Monat aus BBs Kette, je ohne
// Token, ohne Budget und mit Token aus Leerzeichen) und `Api.syncBudgetMonthFor` per Verhalten ohne Ziel (Port-Fabrik
// wirft) in „Ohne YNAB-Ziel lesen Monat, Rahmen und Nachziehen …“, `Api.budgetTargetFor` über die Befehle, `Api.budgetFrameFor` in
// `RemotingEndpointNegativeTests` (Rahmen ohne Einrichtung), die Befehle über `Api.*With` in `MoveMoneyTests`,
// `TargetsApplyTests`, `TargetPauseTests` und `RemotingPipelineTests`.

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
      BalancesAtMonthEnds = fun _ -> async { return [] }
      FirstEntryDate = fun () -> async { return first () } },
    { LoadMonthlyActivity = activity; LoadFirstEntryDate = fun () -> async { return first () } }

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

        testCase "withYnabComparison trägt YNABs Zu verteilen und Vortrag ein, eine Kategorie ohne Stand bekommt None" <| fun () ->
            let category id : BudgetCategory =
                { Id = id; Name = "K"; Assigned = eur 0L; Activity = eur 0L; Available = eur 0L; Underfunded = None; Target = None
                  Pause = None; OpenWriteBack = None; TargetInYnab = None; Deactivated = None; ActivityInYnab = None; CarryoverInYnab = None }
            let month = { Month = "2031-11-01"; ToBeBudgeted = eur 1000L; Groups = [ { Name = "G"; Categories = [ category food; category rent ] } ]; CopiedAt = None; ToBeBudgetedInYnab = None }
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
                (Server.Api.syncBudgetMonthFor None None november noPort noPort (Some source) (DateOnly(y, 11, 20)) t0 |> run)
                (Ok MonthUnchanged)
                "Nachziehen ohne Ziel: unverändert"
            Expect.equal
                (Server.Api.syncBudgetMonthFor (Some " ") (Some "b") november noPort noPort (Some source) (DateOnly(y, 11, 20)) t0 |> run)
                (Ok MonthUnchanged)
                "ein Token nur aus Leerzeichen ist kein Ziel"
            // `Api.budgetMonthFor` liest Kategorienliste und Monats-Stream aus der Datenbank der Anwendung, die Kette aus der
            // eigenen Datenbank mit Anker. Gegenprobe: ohne den Zweig ohne Ziel käme der Satz zu Token oder Budget, bei
            // einem Token aus Leerzeichen würfe die Port-Fabrik.
            Budgeting.Persistence.initializeBudgetingSchema ()
            for token, budget in [ None, Some "b"; Some "t", None; Some " ", Some "b" ] do
                match Server.Api.budgetMonthFor token budget november noPort (Some source) (DateOnly(y, 11, 20)) t0 |> run with
                | Ok read ->
                    Expect.equal read.Month november $"{token} {budget}: Monat"
                    Expect.equal read.ToBeBudgeted (eur 50000L) $"{token} {budget}: Zu verteilen aus BBs Kette"
                    Expect.isNone read.ToBeBudgetedInYnab $"{token} {budget}: ohne Ziel kein Vergleich"
                | Error e -> failtest $"{token} {budget}: Monat erwartet, kam {e}"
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

        // Kriterium 9 (Lesart bleibt): Ein Minus ohne Kategorie und eine Überziehung im laufenden Monat senken Zu
        // verteilen sofort, über das Kettenende.
        testCase "Ein Minus ohne Kategorie und eine Überziehung im laufenden Monat senken Zu verteilen sofort" <| fun () ->
            let y = freshYear ()
            let october, november = $"{y}-10-01", $"{y}-11-01"
            let conn, connect = bbDb (Some (anchorOf october 100000L [ food, 10000L ]))
            use _ = conn
            let input, ledger = ledgerOf [ None, $"{y}-11-09", -5950L; Some food, $"{y}-11-10", -12000L ]
            let month = readWithout (sourceOf connect input november) ledger connect november
            // C(L) = 100 − 5,95 − 2 (Essen 10 − 12) = 92,05; min(C(Nov) = 100, 92,05).
            Expect.equal month.ToBeBudgeted (eur 92050L) "sofort gesenkt"
            Expect.equal (categoryIn month food).Available (eur -2000L) "Essen überzogen"

        // Kriterium 8: dieselben Zahlen wie die Seite. Die Übersicht, die Leiste Monatserster und Targets prüfen lesen im
        // Client über `getBudgetMonth`, die Kategorie-Picker über `pickerFiguresWith`.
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
            let checkPort : QueryHandlers.TargetCheckPort =
                { FetchMonth = QueryHandlers.bbMonthOrStandWith source connect
                  LoadTargets = fun raw -> Budgeting.Persistence.loadTargetRulesWith connect raw.Month
                  LoadMonthlyActivity = ledger.LoadMonthlyActivity
                  LoadFirstBookingDays = fun _ -> async { return Map.empty }
                  LoadLastTargetChanges = fun () -> async { return Ok Map.empty } }
            match QueryHandlers.targetCheck checkPort (DateOnly(y, 11, 20)) |> run with
            | Ok data ->
                Expect.equal
                    (data.Categories |> List.map (fun c -> c.Name, c.GroupName) |> Set.ofList)
                    (set [ "Essen", "Alltag"; "Miete", "Fixkosten"; "Nur in der Liste", "Fixkosten" ])
                    "Namen und Gruppen aus der Liste"
            | Error e -> failtest e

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

let private commandTests =
    testList "Befehle ohne YNAB-Ziel (Handler)" [
        testCase "Zuweisen schreibt nur in BB, nichts offen" <| fun () ->
            let conn, connect, source, ledger, target, november = commandSetup ()
            use _ = conn
            let report = CommandHandlers.assignMoneyIn connect target t0 november november { CategoryId = rent; Assigned = eur 40000L; CommandId = None } |> run |> reportOf
            allWritten report
            let month = readWithout source ledger connect november
            Expect.equal ((categoryIn month rent).Assigned, (categoryIn month rent).OpenWriteBack) (eur 40000L, None) "Soll in BB, nichts offen"
            Expect.equal month.ToBeBudgeted (eur 60000L) "Zu verteilen 100 − 40"
            expectNoYnabEvents conn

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

        testCase "Target ändern, Pause, Targets anwenden und Erneut senden laufen nur in BB, ohne Markierung „nicht in YNAB“" <| fun () ->
            let conn, connect, source, ledger, target, november = commandSetup ()
            use _ = conn
            let wanted = { NewGoal = eur 50000L; NewDate = None; NewRhythm = SetRhythm Monthly; NewDay = None }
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

[<Tests>]
let tests = testList "Budget ohne YNAB, Seite aus der Kette" [ domainTests; readTests; commandTests ]
