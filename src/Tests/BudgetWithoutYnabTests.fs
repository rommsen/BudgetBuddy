module Tests.BudgetWithoutYnabTests

// budgeting-mz7gg, ADR 0107 Nachtrag Stufe 2: Budget-Seite und Übersicht lesen nach dem Ankermonat aus BBs Kette und
// Kategorienliste, bis einschließlich des Ankermonats aus dem gespeicherten YNAB-Stand, ohne jeden YNAB-Aufruf, und die
// Budget-Befehle schreiben nur in BB. Seit budgeting-tehy1 (ADR 0119) ist das der einzige Weg. Alle Zahlen und Namen
// sind erfunden.
//
// Die Handler-Tests laufen auf einer eigenen In-Memory-Datenbank (`BudgetEventsFixture.isolatedDb`) mit BBs
// Kategorienliste und Anker, Kassenbuch als Fake. Die Befehle planen auf `CommandHandlers.OnlyInBb`; geprüft wird, dass
// nichts YNAB-artiges in `events` dazukommt (Übernahme, Rückschreibung, Fehlschlag) und nichts offen ist. Muster wie
// ledger-p4n7c: je Befehl ein Handler-Test mit dem Ergebnis in BB.
//
// Stellen, die den Live-Anschluss prüfen (Test-Doktrin Punkt 3), je per Verhalten:
// - `Api.budgetMonthFor` (Monat aus BBs Kette) in `sharedTests`.
// - `Api.destinationWith` mit `Api.bbChainSourceWith` (Befehl gelingt, Monat aus der Kette mit dem laufenden Monat aus
//   `today`) in „Ohne YNAB-Ziel plant ein Befehl …“; `Api.destinationFor` über `Api.assignMoneyWith` mit Erfolg auf einem
//   YNAB-Stand der Datenbank der Anwendung in `sharedTests`. Die Kette der Anwendung (`destinationWith
//   liveRunningChainPort Persistence.getConnection`, `timedBbChainSource`) prüft der Strukturwächter in `StructureGuardTests`.
// - `QueryHandlers.bbTargetCheckPortWith` (Targets prüfen) in `sharedTests`.
// - `Api.budgetFrameFor` in `RemotingEndpointNegativeTests`. Die Ablehnung ohne Anker und ohne Stand über `Api.*With`
//   steht in `MoveMoneyTests`, `TargetsApplyTests`, `TargetPauseTests` und `RemotingPipelineTests`.
// - Der Regressionstest des Rückbaus (`regressionTests`, budgeting-tehy1) hält Seite, Befehle und Targets prüfen für
//   einen Monat vor dem Anker, den Ankermonat und einen Monat danach auf den Werten vor dem Rückbau fest, dazu die
//   Faltung eines alten Monats-Streams mit Übernahme, Beobachtung, Rückschreibungen und Zurückziehen und die Faltung
//   offener und fehlgeschlagener Rückschreibungen (nichts bleibt offen). Wie in der Produktion hat jeder Monat bis zum
//   Anker eine Übernahme.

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
    Server.UserStore.createSchemaOn conn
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
        testCase "Eine Kategorie, die nur in BBs Kategorienliste steht, erscheint mit ihrem Namen und ihrer Gruppe" <| fun () ->
            let y = freshYear ()
            let october, november = $"{y}-10-01", $"{y}-11-01"
            let conn, connect = bbDb (Some (anchorOf october 50000L [ food, 0L ]))
            use _ = conn
            let input, ledger = ledgerOf []
            let source = sourceOf connect input november
            let without = readWithout source ledger connect november
            let group = without.Groups |> List.find (fun g -> g.Categories |> List.exists (fun c -> c.Id = onlyInList))
            Expect.equal ((categoryIn without onlyInList).Name, group.Name) ("Nur in der Liste", "Fixkosten") "Name und Gruppe aus der Liste"
            Expect.isFalse (without.Groups |> List.exists (fun g -> g.Name = "Internal Master Category")) "interne Kategorien an der Art erkannt"

        // Kriterium 3 (budgeting-mz7gg): Monat und Rahmen nur aus BBs Datenbank.
        testCase "Monat und Rahmen kommen aus BBs Kette und Kategorienliste, ohne Stand und ohne Ereignis aus YNAB" <| fun () ->
            let y = freshYear ()
            let october, november = $"{y}-10-01", $"{y}-11-01"
            let conn, connect = bbDb (Some (anchorOf october 50000L [ food, 20000L ]))
            use _ = conn
            let input, ledger = ledgerOf [ Some food, $"{y}-11-03", -5000L ]
            let source = sourceOf connect input november
            let month = readWithout source ledger connect november
            Expect.equal (categoryIn month food).Available (eur 15000L) "Verfügbar 20 − 5 aus der Kette"
            Expect.equal month.ToBeBudgeted (eur 50000L) "Zu verteilen aus der Kette"
            Expect.isNone month.CopiedAt "kein YNAB-Stand"
            let framePort = BudgetEventsFixture.framePortOf []
            match QueryHandlers.frameWithoutYnab framePort (fun () -> CategoryList.loadWith connect) (DateOnly(y, 11, 20)) |> run with
            | Ok frame ->
                Expect.equal frame.Months [ november; $"{y}-12-01" ] "laufender und nächster Monat"
                Expect.equal frame.CategoryOrder [ inflowId; uncategorizedId; food; rent; onlyInList ] "Reihenfolge aus der Liste"
            | Error e -> failtest $"Rahmen erwartet: {ynabErrorText e}"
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
            match CommandHandlers.assignMoneyIn connect target (romanAt t0) january { CategoryId = food; Assigned = eur 30000L; CommandId = None } |> run with
            | Ok (Ok _) -> ()
            | other -> failtest $"Zuweisen erwartet: {other}"
            let after = readWithout source ledger connect january
            Expect.equal ((categoryIn after food).Assigned, (categoryIn after food).Available) (eur 30000L, eur 55000L) "Soll 30 zählt"
            Expect.equal after.ToBeBudgeted (eur 40000L) "Zu verteilen 70 − 30"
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
                match QueryHandlers.bbMonthWith source connect month |> run with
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
                match QueryHandlers.bbMonthWith source connect month |> run with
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
        testCase "Eine in YNAB ausgeblendete Kategorie im Minus steht seit budgeting-tehy1 in der Liste und in den Teilen der Überziehung" <| fun () ->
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
            match QueryHandlers.bbMonthWith source connect december |> run with
            | Ok (Some found) ->
                Expect.equal found.MonthOverspent -65000L "die früher ausgeblendete zählt in der Überziehung"
                Expect.equal
                    (found.MonthParts.Categories |> List.map (fun c -> c.Name, c.Amount, c.Place))
                    [ "Essen", eur -58000L, OverspentListed; "Alter Vertrag", eur -7000L, OverspentListed ]
                    "das Merkmal ausgeblendet zählt nicht mehr"
                Expect.equal (found.MonthParts.Uncategorized, found.MonthParts.UncategorizedCount) (eur 0L, 0) "nichts ohne Kategorie"
            | other -> failtest $"BBs Monat erwartet: {other}"
            let page = readWithout source ledger connect december
            Expect.isTrue (page.Groups |> List.exists (fun g -> g.Categories |> List.exists (fun c -> c.Id = hiddenId))) "steht in der Liste der Seite"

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
                    match CommandHandlers.assignMoneyIn connect target (romanAt t0) m { CategoryId = id; Assigned = eur amount; CommandId = None } |> run with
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
    match CommandHandlers.changeTargetIn connect (romanAt t0) month month { CategoryId = category; Shown = None; Wanted = Some wanted; CommandId = None } |> run with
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
        [ romanAt t0, Budgeting.Events.BudgetEvent.TargetSet { Rule = rule; EffectiveFrom = $"{dueYear}-01" } ]
    |> ignore

/// Der Monat der Befehle, wie der Server ihn baut, für den Berliner Tag `today`.
let private destinationOn connect input (today: DateOnly) : CommandHandlers.WriteDestination =
    Server.Api.destinationWith (QueryHandlers.runningChainPortWith connect input) connect today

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
    match CommandHandlers.previewIn ledger connect destination month |> run with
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
    let assign = CommandHandlers.assignMoneyIn connect destination (romanAt t0) month { CategoryId = rent; Assigned = eur 20000L; CommandId = None } |> run |> flat
    let move =
        CommandHandlers.moveMoneyIn connect destination (romanAt t0) month { Source = CategorySide rent; Target = CategorySide food; Amount = eur 5000L; CommandId = None }
        |> run
        |> flat
    let balance =
        CommandHandlers.assignManyIn connect destination (romanAt t0) month { Direction = ToToBeBudgeted; Lines = [ { CategoryId = rent; Amount = eur 5000L } ]; CommandId = None }
        |> run
        |> flat
    let preview = CommandHandlers.previewIn ledger connect destination month |> run
    let shown = preview |> Result.defaultValue (emptyPreview month)
    let apply = CommandHandlers.applyIn ledger connect destination (romanAt t0) month shown |> run |> Result.map Ok |> flat
    let pause =
        CommandHandlers.setTargetPauseIn
            connect
            (Budgeting.Persistence.loadPausedCategoriesWith connect)
            destination
            (romanAt t0)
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
        // Review budgeting-mz7gg: `Api.destinationWith` plant auf BBs Monat aus der Kette mit dem laufenden
        // Monat aus `today` (`Api.bbChainSourceWith`). Anker Oktober (C 100), heute Dezember, Zuweisen 10 im November und
        // 30 im Dezember des Folgejahrs: C(Nov) = 90, am Kettenende 60, Zu verteilen November = min(90, 60) = 60.
        // Gegenproben: `destinationWith` gibt `Error (RefusedByBb NoBbMonthText)` zurück (das Zuweisen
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
            let destination = Server.Api.destinationWith (QueryHandlers.runningChainPortWith connect input) connect (DateOnly(y, 12, 20))
            for month, id, amount in [ november, food, 10000L; nextDecember, rent, 30000L ] do
                CommandHandlers.assignMoneyIn connect destination (romanAt t0) month { CategoryId = id; Assigned = eur amount; CommandId = None }
                |> run
                |> reportOf
                |> allWritten
            match destination with
            | CommandHandlers.OnlyInBb loadMonth ->
                match loadMonth november |> run with
                | Ok raw -> Expect.equal raw.ToBeBudgeted (eur 60000L) "Zu verteilen November bis zum Kettenende"
                | Error e -> failtest $"Monat erwartet: {ynabErrorText e}"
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
            CommandHandlers.assignMoneyIn connect destination (romanAt t0) october { CategoryId = food; Assigned = eur 5000L; CommandId = None }
            |> run
            |> reportOf
            |> allWritten
            let read = readWithout source ledger connect october
            Expect.equal (categoryIn read food).Assigned (eur 5000L) "Soll in BB"
            expectNoYnabEvents conn

        testCase "Zuweisen schreibt nur in BB, nichts offen" <| fun () ->
            let conn, connect, source, ledger, target, november = commandSetup ()
            use _ = conn
            let report = CommandHandlers.assignMoneyIn connect target (romanAt t0) november { CategoryId = rent; Assigned = eur 40000L; CommandId = None } |> run |> reportOf
            allWritten report
            let month = readWithout source ledger connect november
            Expect.equal (categoryIn month rent).Assigned (eur 40000L) "Soll in BB"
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
                CommandHandlers.assignMoneyIn connect target (romanAt t0) december { CategoryId = onlyInList; Assigned = eur amount; CommandId = None }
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
            CommandHandlers.assignMoneyIn connect target (romanAt t0) december { CategoryId = onlyInList; Assigned = eur 70000L; CommandId = None }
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
            let report = CommandHandlers.assignManyIn connect target (romanAt t0) november request |> run |> reportOf
            allWritten report
            let month = readWithout source ledger connect november
            Expect.equal ((categoryIn month food).Assigned, (categoryIn month rent).Assigned) (eur 5000L, eur 7000L) "Soll in BB"
            expectNoYnabEvents conn

        testCase "Verschieben schreibt nur in BB, nichts offen, eine zweite Entscheidung zieht nichts zurück" <| fun () ->
            let conn, connect, source, ledger, target, november = commandSetup ()
            use _ = conn
            let move amount = { Source = CategorySide food; Target = CategorySide rent; Amount = eur amount; CommandId = None }
            CommandHandlers.moveMoneyIn connect target (romanAt t0) november (move 8000L) |> run |> reportOf |> allWritten
            CommandHandlers.moveMoneyIn connect target (romanAt t0) november (move 2000L) |> run |> reportOf |> allWritten
            let month = readWithout source ledger connect november
            Expect.equal ((categoryIn month food).Available, (categoryIn month rent).Available) (eur 10000L, eur 10000L) "Essen 20 − 10, Miete 0 + 10"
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
            match CommandHandlers.changeTargetIn connect (romanAt t0) november november { CategoryId = rent; Shown = None; Wanted = Some wanted; CommandId = None } |> run with
            | Ok (Ok (TargetWritten _)) -> ()
            | other -> failtest $"Target erwartet: {other}"
            CommandHandlers.assignMoneyIn connect inNovember (romanAt t0) november { CategoryId = rent; Assigned = eur 200000L; CommandId = None }
            |> run
            |> reportOf
            |> allWritten
            let inDecember = CommandHandlers.OnlyInBb (QueryHandlers.bbMonthOrStandWith (sourceOf connect input december) connect)
            let preview =
                match CommandHandlers.previewIn ledger connect inDecember december |> run with
                | Ok p -> p
                | Error e -> failtest $"Vorschau erwartet: {ynabErrorText e}"
            match CommandHandlers.applyIn ledger connect inDecember (romanAt t0) december preview |> run with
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
            match CommandHandlers.applyIn ledger connect destination (romanAt t0) february preview |> run with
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
        testCase "Ist der Anker nicht lesbar, lehnen Vorschau und Targets anwenden ab" <| fun () ->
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
            Expect.equal (CommandHandlers.previewIn ledger connect destination february |> run) unreadable "Vorschau"
            Expect.equal (CommandHandlers.applyIn ledger connect destination (romanAt t0) february (emptyPreview february) |> run |> Result.map ignore) unreadable "Targets anwenden"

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
            CommandHandlers.assignMoneyIn connect destination (romanAt t0) october { CategoryId = rent; Assigned = eur 1000L; CommandId = None }
            |> run
            |> reportOf
            |> allWritten

        testCase "Ohne gehaltenes oder mit unlesbarem Fenster sind ohne YNAB-Ziel nur der laufende und der nächste Monat offen" <| fun () ->
            for unreadable in [ false; true ] do
                let y = freshYear ()
                let conn, connect = bbDb (Some (anchorOf $"{y}-10-01" 100000L [ food, 0L; rent, 0L ]))
                use _ = conn
                if unreadable then conn.Execute "DROP TABLE ynab_month_window" |> ignore
                let input, _ = ledgerOf []
                let destination = destinationOn connect input (DateOnly(y, 12, 20))
                let assign month =
                    CommandHandlers.assignMoneyIn connect destination (romanAt t0) month { CategoryId = rent; Assigned = eur 1000L; CommandId = None } |> run
                Expect.equal (assign $"{y}-11-01") (Error (YnabError.MonthNotOpen $"{y}-11-01")) $"November, unlesbar: {unreadable}"
                for month in [ $"{y}-12-01"; $"{y + 1}-01-01" ] do
                    assign month |> reportOf |> allWritten

        // budgeting-wjcqg, Test-Doktrin Punkt 4: Wiederholt der Client einen Befehl mit derselben Id, antwortet BB aus dem
        // Ereignis: eine Entscheidung, jede Zeile beide Male `Written`.
        testCase "Zuweisen mit derselben Befehls-Id entscheidet ohne YNAB-Ziel einmal und meldet beide Male geschrieben" <| fun () ->
            let conn, connect, _, _, target, november = commandSetup ()
            use _ = conn
            let request = { CategoryId = rent; Assigned = eur 40000L; CommandId = Some (Guid.NewGuid()) }
            twiceOnce conn "AssignmentChangedInBb" (fun () -> CommandHandlers.assignMoneyIn connect target (romanAt t0) november request |> run |> reportOf)

        testCase "Verschieben mit derselben Befehls-Id entscheidet ohne YNAB-Ziel einmal und meldet beide Male geschrieben" <| fun () ->
            let conn, connect, _, _, target, november = commandSetup ()
            use _ = conn
            let request = { Source = CategorySide food; Target = CategorySide rent; Amount = eur 8000L; CommandId = Some (Guid.NewGuid()) }
            twiceOnce conn "MoneyMoved" (fun () -> CommandHandlers.moveMoneyIn connect target (romanAt t0) november request |> run |> reportOf)

        testCase "Ausgleichen nach Zu verteilen mit derselben Befehls-Id entscheidet ohne YNAB-Ziel einmal und meldet beide Male geschrieben" <| fun () ->
            let conn, connect, source, ledger, target, november = commandSetup ()
            use _ = conn
            let request = { Direction = ToToBeBudgeted; Lines = [ { CategoryId = food; Amount = eur 5000L } ]; CommandId = Some (Guid.NewGuid()) }
            twiceOnce conn "AssignmentChangedInBb" (fun () -> CommandHandlers.assignManyIn connect target (romanAt t0) november request |> run |> reportOf)
            let month = readWithout source ledger connect november
            Expect.equal ((categoryIn month food).Available, month.ToBeBudgeted) (eur 15000L, eur 105000L) "Essen 20 − 5, Zu verteilen 100 + 5"

        testCase "Targets anwenden mit derselben Befehls-Id entscheidet ohne YNAB-Ziel einmal und meldet beide Male geschrieben" <| fun () ->
            let conn, connect, _, ledger, target, november = commandSetup ()
            use _ = conn
            monthlyTarget connect rent november
            let preview = { previewOf ledger connect target november with CommandId = Some (Guid.NewGuid()) }
            twiceOnce conn "TargetsApplied" (fun () ->
                match CommandHandlers.applyIn ledger connect target (romanAt t0) november preview |> run with
                | Ok (Applied report) -> report
                | other -> failtest $"Angewendet erwartet: {other}")

        testCase "Target ändern, Pause und Targets anwenden laufen nur in BB" <| fun () ->
            let conn, connect, source, ledger, target, november = commandSetup ()
            use _ = conn
            let wanted = { NewGoal = eur 50000L; NewDate = None; NewRhythm = SetRhythm Monthly; NewDay = None; NewNeedsWholeAmount = None }
            match CommandHandlers.changeTargetIn connect (romanAt t0) november november { CategoryId = rent; Shown = None; Wanted = Some wanted; CommandId = None } |> run with
            | Ok (Ok (TargetWritten (Some _))) -> ()
            | other -> failtest $"Target erwartet: {other}"
            let withTarget = readWithout source ledger connect november
            Expect.isSome (categoryIn withTarget rent).Target "Target in BB"

            let pause intent = { CategoryId = rent; Intent = intent; CommandId = None }
            let loadPaused = Budgeting.Persistence.loadPausedCategoriesWith connect
            Expect.equal (CommandHandlers.setTargetPauseIn connect loadPaused target (romanAt t0) november november (pause PauseTarget) |> run) (Ok (Ok (Some PausedInBb))) "pausiert"
            Expect.equal (CommandHandlers.setTargetPauseIn connect loadPaused target (romanAt t0) november november (pause LiftPause) |> run) (Ok (Ok None)) "Pause aufgehoben"

            let preview =
                match CommandHandlers.previewIn ledger connect target november |> run with
                | Ok p -> p
                | Error e -> failtest $"Vorschau erwartet: {ynabErrorText e}"
            Expect.equal (preview.Lines |> List.map (fun l -> l.CategoryId, l.NewAssigned)) [ rent, eur 50000L ] "Miete bekommt 50"
            match CommandHandlers.applyIn ledger connect target (romanAt t0) november preview |> run with
            | Ok (Applied report) ->
                allWritten report
                Expect.equal report.ActualToBeBudgeted (Some (eur 50000L)) "Zu verteilen aus BBs Monat"
            | other -> failtest $"Angewendet erwartet: {other}"
            let month = readWithout source ledger connect november
            Expect.equal (categoryIn month rent).Assigned (eur 50000L) "Soll in BB"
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
    { UserName = None; MovementId = Guid.NewGuid()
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
    { UserName = None; ChangeId = Guid.NewGuid()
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
            let pause : HistoryPause = { UserName = None; EventId = Guid.NewGuid(); OccurredAt = t0; Month = "2031-11-01"; CategoryId = rent; CategoryName = "Miete" }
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
        // Kaputt-Szenario vor dem Fix (budgeting-h4r7n): jede Bewegung `Latest = None`, Stand `HistoryOpen`, Durchläufe
        // `RunOpen`.
        testCase "Zuweisen, Verschieben und Targets anwenden stehen in beiden Historien als geschrieben" <| fun () ->
            let conn, connect, _, ledger, target, november = commandSetup ()
            use _ = conn
            CommandHandlers.assignMoneyIn connect target (romanAt t0) november { CategoryId = rent; Assigned = eur 40000L; CommandId = None } |> run |> reportOf |> allWritten
            let move = { Source = CategorySide food; Target = CategorySide rent; Amount = eur 8000L; CommandId = None }
            CommandHandlers.moveMoneyIn connect target (romanAt t0) november move |> run |> reportOf |> allWritten
            let wanted = { NewGoal = eur 60000L; NewDate = None; NewRhythm = SetRhythm Monthly; NewDay = None; NewNeedsWholeAmount = None }
            match CommandHandlers.changeTargetIn connect (romanAt t0) november november { CategoryId = rent; Shown = None; Wanted = Some wanted; CommandId = None } |> run with
            | Ok (Ok (TargetWritten (Some _))) -> ()
            | other -> failtest $"Target erwartet: {other}"
            let preview =
                match CommandHandlers.previewIn ledger connect target november |> run with
                | Ok p -> p
                | Error e -> failtest $"Vorschau erwartet: {ynabErrorText e}"
            match CommandHandlers.applyIn ledger connect target (romanAt t0) november preview |> run with
            | Ok (Applied report) -> allWritten report
            | other -> failtest $"Angewendet erwartet: {other}"
            let port = historyPortOn connect
            let firstDay = dayOf november
            let category () =
                match QueryHandlers.categoryHistory port rent firstDay |> run with
                | Ok history -> history.Entries
                | Error message -> failtest message
            let general () =
                match QueryHandlers.budgetHistory port |> run with
                | Ok entries -> entries
                | Error message -> failtest message
            let without = movementsOf (category ())
            Expect.equal (without |> List.map (fun m -> m.Origin) |> List.sort) (List.sort [ Decision MoneyAssigned; Decision MoneyMoved; Decision TargetsApplied ]) "drei Bewegungen der Miete"
            Expect.isTrue (without |> List.forall (fun m -> m.Latest = Some Written)) $"ohne Ziel geschrieben: {without}"
            Expect.isTrue (category () |> List.forall (fun e -> (historyEntryLine e).Status <> Some HistoryOpen)) "keine Zeile noch offen"
            Expect.isTrue (movementsOf (category ()) |> List.forall (fun m -> (historyLine m).Status = Some HistoryWritten)) "Stand geschrieben"
            let runs = historyRuns (movementsOf (general ()))
            Expect.equal (List.length runs) 3 "drei Durchläufe"
            Expect.isTrue (runs |> List.forall (fun r -> r.Status = RunWritten)) $"kein Durchlauf noch offen: {runs |> List.map (fun r -> r.Status)}"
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
    // `Api.assignMoneyWith` liest YNAB-Stand und Anker dort und schreibt sein Ereignis dorthin, Targets prüfen liest dort das Kassenbuch. Isolation über eigene Monate (ab 1988) und neue
    // Kategorie-Ids.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Budget ohne YNAB über die Datenbank der Anwendung" [
        testCase "Die Budget-Seite liest über den API-Weg BBs Monat aus der Kette" <| fun () ->
            let y = freshYear ()
            let october, november = $"{y}-10-01", $"{y}-11-01"
            let conn, connect = bbDb (Some (anchorOf october 50000L [ food, 20000L ]))
            use _ = conn
            let input, _ = ledgerOf [ Some food, $"{y}-11-03", -5000L ]
            let source = sourceOf connect input november
            Budgeting.Persistence.initializeBudgetingSchema ()
            match Server.Api.budgetMonthFor november source |> run with
            | Ok read ->
                Expect.equal read.Month november "Monat"
                Expect.equal read.ToBeBudgeted (eur 50000L) "Zu verteilen aus BBs Kette"
            | Error e -> failtest $"Monat erwartet, kam {e}"

        // Review budgeting-mz7gg: bisher erwartete jeder Test auf API-Ebene nur die Ablehnung. Gegenprobe:
        // `destinationWith` gibt `Error (RefusedByBb NoBbMonthText)` zurück, dann scheitert das Zuweisen.
        testCase "Zuweisen gelingt über den API-Weg auf einem YNAB-Stand und schreibt nur in BB" <| fun () ->
            Budgeting.Persistence.initializeBudgetingSchema ()
            let day = freshSharedDay ()
            let month = Server.Budgeting.Domain.currentMonthKey day
            let category = Guid.NewGuid()
            let stand = standOf month 70000L 9000L
            holdStand global.Persistence.getConnection
                { stand with Categories = stand.Categories |> List.map (fun c -> if c.Id = food then { c with Id = category } else c) }
            let now = DateTime(day.Year, day.Month, day.Day, 9, 0, 0, DateTimeKind.Utc)
            let report =
                match Server.Api.assignMoneyWith (Server.Api.destinationFor day) day (romanAt now) month { CategoryId = category; Assigned = eur 25000L; CommandId = None } |> run with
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

        // budgeting-h4r7n, Test-Doktrin Punkt 3: die Record-Felder `getCategoryHistory` und `getBudgetHistory` in
        // `budgetApiWith` zeigen eine Bewegung ohne Ergebnis als `Written`. Gegenprobe: in `QueryHandlers.categoryHistory`
        // oder `budgetHistory` `Domain.historyWithoutYnab` weggelassen, dann bleibt `None`.
        testCase "Beide Historie-Endpoints zeigen eine Bewegung ohne Ergebnis als geschrieben" <| fun () ->
            Budgeting.Persistence.initializeBudgetingSchema ()
            Ledger.Persistence.initializeLedgerSchema ()
            let day = freshSharedDay ()
            let month = Server.Budgeting.Domain.currentMonthKey day
            let category = Guid.NewGuid()
            let stored : Budgeting.Persistence.Movement =
                { Id = Guid.NewGuid(); ApplicationId = Guid.NewGuid(); OccurredAt = DateTime(day.Year, day.Month, day.Day, 9, 0, 0, DateTimeKind.Utc)
                  Origin = MoneyAssigned; Month = month; CategoryId = category; CategoryName = "H4 Miete"; OldAssigned = 0L; NewAssigned = 25000L }
            let stored = BudgetEventsFixture.recordGroups [ stored ] |> List.head
            let api =
                Server.Api.budgetApiWith asRoman (fun _ -> failwith "die Historie plant keinen Befehl") (fun () -> t0) (TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin")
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
            Expect.equal (latestIn api) ([ stored.Id, Some Written ], [ stored.Id, Some Written ]) "geschrieben"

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
        // Gegenproben: `runningChainPortTimedWith` zählt die Ereignisse eines Monats nicht, in `timedLedgerInput`
        // `kb_unkategorisiert` und `kb_aktivitaet` vertauscht, in
        // `runningChainPortTimedWith` `anker` und `summen` oder `ereignisse_bis_anker` und `ereignisse_monate` vertauscht,
        // `LoadAnchor` ohne `timer.Time`: jeweils rot.
        testCase "Die Ladezeit-Zeile misst jeden Schritt unter seinem Namen, zählt Monate, Kategorien und Ereignisse und nennt keinen Betrag, Namen oder Id" <| fun () ->
            Budgeting.Persistence.initializeBudgetingSchema ()
            let y = freshYear ()
            let october, november, december = $"{y}-10-01", $"{y}-11-01", $"{y}-12-01"
            let conn, connect = bbDb (Some (anchorOf october 50000L [ food, 20000L ]))
            use _ = conn
            let strangeName = "Zauberwald-Kasse"
            let striking = 4711230L
            let input, ledger = ledgerOf [ Some food, $"{y}-11-03", -striking ]
            // Eine Übernahme im Ankermonat: das eine Ereignis bis zum Anker.
            let octoberId = match Budgeting.Events.monthIdOf october with Ok id -> id | Error e -> failtest e
            Budgeting.Persistence.appendOn
                conn
                (Budgeting.Events.MonthStream octoberId)
                [ romanAt t0, Budgeting.Events.BudgetEvent.BudgetTakenOverFromYnab
                          { Month = octoberId; Categories = [ { CategoryId = food; CategoryName = "Essen"; Assigned = 20000L } ] } ]
            |> ignore
            // Drei Entscheidungen in zwei Monaten der Kette (November, Dezember), eine mit dem auffälligen Betrag.
            let target = CommandHandlers.OnlyInBb (QueryHandlers.bbMonthOrStandWith (sourceOf connect input december) connect)
            for month, id, amount in [ november, food, striking; december, food, 10000L; december, rent, 20000L ] do
                match CommandHandlers.assignMoneyIn connect target (romanAt t0) month { CategoryId = id; Assigned = eur amount; CommandId = None } |> run with
                | Ok (Ok _) -> ()
                | other -> failtest $"Zuweisen {month} erwartet: {other}"
            let now = ref 0L
            let units =
                Map.ofList
                    [ "kb_kategorien", 100L; "kb_aktivitaet", 1_000L; "kb_unkategorisiert", 10_000L; "kb_erste_buchung", 100_000L ]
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
                  UncategorizedByMonth = fun days -> clocked "kb_unkategorisiert" (fun () -> input.UncategorizedByMonth days)
                  UncategorizedCountByMonth = fun days -> clocked "kb_unkategorisiert_zahl" (fun () -> input.UncategorizedCountByMonth days)
                  InflowFromOutsideByMonth = input.InflowFromOutsideByMonth
                  FirstEntryDate = fun () -> clocked "kb_erste_buchung" input.FirstEntryDate }
            let clockedConnect () =
                now.Value <- now.Value + 1L
                connect ()
            let timer = ReadTiming.ReadTimer((fun () -> now.Value), 1000L)
            let source : QueryHandlers.RunningChainSource =
                { Port = QueryHandlers.runningChainPortTimedWith timer clockedConnect (QueryHandlers.timedLedgerInput timer clockedInput); CurrentMonth = december }
            let lines = Collections.Generic.List<string>()
            let read =
                ReadTiming.timedRead lines.Add timer "getBudgetMonth" (ReadTiming.ChainRead december) (fun () ->
                    Server.Api.budgetMonthFor december source)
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
            Expect.equal (callsWithin totals "kb_erste_buchung") 1L "summen: erste Buchung"
            Expect.equal (callsWithin months "kb_erste_buchung") 0L "monate: keine erste Buchung"

    ]

// ============================================
// Rückbau YNAB (budgeting-tehy1): dieselben Werte wie vorher
// ============================================

/// Ein Monat der Seite als Zeilen: Zu verteilen, Stand, Überziehung und je Kategorie Soll, Aktivität, Verfügbar und
/// Fehlbetrag. So vergleicht der Regressionstest den ganzen Monat auf einmal.
let private pageLines (month: BudgetMonth) : string list =
    let money (m: Money) = m.Amount.ToString("0.00", Globalization.CultureInfo.InvariantCulture)
    let optional (m: Money option) = m |> Option.map money |> Option.defaultValue "-"
    [ yield $"{month.Month} zv={money month.ToBeBudgeted} stand={month.CopiedAt.IsSome} minus={optional month.MonthOverspent} vormonat={optional month.PreviousMonthOverspent}"
      for g in month.Groups do
          for c in g.Categories do
              yield $"  {g.Name}/{c.Name} soll={money c.Assigned} akt={money c.Activity} verf={money c.Available} fehlt={optional c.Underfunded}" ]

/// Ein alter Monats-Stream im November mit allem, was vor dem Rückbau entstand (budgeting-tehy1): Übernahme, eine
/// fehlgeschlagene und eine geschriebene Rückschreibung, eine Beobachtung und eine zurückgezogene Verschiebung. Essen
/// endet auf 150 (die Verschiebung ist zurückgezogen, die geschriebene Zuweisung gilt), Miete auf 60 (YNABs Beobachtung
/// gewinnt über die offene Zuweisung 80).
let private oldNovemberStream (conn: SqliteConnection) (november: string) =
    let monthId = november.Substring(0, 7)
    let append event =
        match Budgeting.Persistence.appendOn conn (Budgeting.Events.MonthStream monthId) [ romanAt t0, event ] with
        | [ recorded ] -> recorded.EventId
        | other -> failtest $"ein Ereignis erwartet: {other.Length}"
    let line id name previous assigned : Budgeting.Events.BudgetLine =
        { LineId = Guid.NewGuid(); CategoryId = id; CategoryName = name; PreviousAssigned = previous; Assigned = assigned }
    append (
        Budgeting.Events.BudgetEvent.BudgetTakenOverFromYnab
            { Month = monthId
              Categories = [ { CategoryId = food; CategoryName = "Essen"; Assigned = 100000L }; { CategoryId = rent; CategoryName = "Miete"; Assigned = 30000L } ] })
    |> ignore
    let d1 = append (Budgeting.Events.BudgetEvent.AssignmentChangedInBb { Month = monthId; Lines = [ line rent "Miete" 30000L 80000L ] })
    append (Budgeting.Events.BudgetEvent.AssignmentWriteBackFailed ({ DecisionEventId = d1; CategoryId = rent }, "erfunden")) |> ignore
    let d2 = append (Budgeting.Events.BudgetEvent.AssignmentChangedInBb { Month = monthId; Lines = [ line food "Essen" 100000L 150000L ] })
    append (Budgeting.Events.BudgetEvent.AssignmentWrittenBackToYnab { DecisionEventId = d2; CategoryId = food }) |> ignore
    append (
        Budgeting.Events.BudgetEvent.AssignmentChangeObservedInYnab
            { Month = monthId; CategoryId = rent; CategoryName = "Miete"; PreviousAssigned = 80000L; Assigned = 60000L })
    |> ignore
    let d3 =
        append (
            Budgeting.Events.BudgetEvent.MoneyMoved
                { Month = monthId; From = line food "Essen" 150000L 130000L; To = line rent "Miete" 60000L 80000L; Amount = 20000L })
    append (Budgeting.Events.BudgetEvent.AssignmentWriteBackWithdrawn { DecisionEventId = d3; CategoryId = food }) |> ignore
    append (Budgeting.Events.BudgetEvent.AssignmentWriteBackWithdrawn { DecisionEventId = d3; CategoryId = rent }) |> ignore

/// Eine Übernahme im Monat `month` wie in der Produktion bis zum Ankermonat: YNABs Zugewiesen des gespeicherten Stands,
/// Essen 0 und Miete 3 €.
let private takeOverStand (conn: SqliteConnection) (month: string) =
    let monthId = month.Substring(0, 7)
    Budgeting.Persistence.appendOn
        conn
        (Budgeting.Events.MonthStream monthId)
        [ romanAt t0,
          Budgeting.Events.BudgetEvent.BudgetTakenOverFromYnab
              { Month = monthId
                Categories = [ { CategoryId = food; CategoryName = "Essen"; Assigned = 0L }; { CategoryId = rent; CategoryName = "Miete"; Assigned = 3000L } ] } ]
    |> ignore

/// Die Seite um den Anker: September vor dem Anker und Oktober (Anker) aus dem gespeicherten Stand, November danach aus
/// der Kette mit dem alten Monats-Stream, Miete mit monatlichem Target 50 €, Essen mit einer Buchung −7 €. Wie in der
/// Produktion hat jeder Monat bis zum Anker eine Übernahme (`takeOverStand`). Die Bezugssummen des Ankers enthalten
/// deren Soll (Miete 2 × 3 €), wie sie der Anker-Lauf damals festhielt; so verschiebt die Übernahme den November nicht.
let private aroundAnchor () =
    let y = freshYear ()
    let september, october, november = $"{y}-09-01", $"{y}-10-01", $"{y}-11-01"
    let anchor =
        { anchorOf october 100000L [ food, 20000L; rent, 0L ] with
            Totals = { noAnchorTotals with Assigned = Map [ food, 0L; rent, 6000L ] } }
    let conn, connect = bbDb (Some anchor)
    // Der Stand trägt neben Essen auch Miete, damit die Befehle vor dem Anker und im Ankermonat planen.
    let withRent (raw: YnabMonth) (available: int64) =
        { raw with
            Categories =
                raw.Categories
                @ [ { Id = rent; Name = "Miete"; GroupName = "Fixkosten"; GroupId = Some fixedCosts; Assigned = eur 3000L; Activity = eur 0L
                      Available = eur available; Target = None; Hidden = false; Deleted = false; Internal = false } ] }
    holdStand connect (withRent (standOf september 44000L 7000L) 3000L)
    holdStand connect (withRent (standOf october 33000L 12000L) 9000L)
    takeOverStand conn september
    takeOverStand conn october
    oldNovemberStream conn november
    let input, ledger = ledgerOf [ Some food, $"{y}-11-03", -7000L ]
    let source = sourceOf connect input november
    monthlyTarget connect rent november
    conn, connect, source, ledger, (september, october, november), y

/// Die Seite um den Anker (`Y` steht für das Jahr des Tests). Von Hand: Vor dem Anker und im Ankermonat gilt der Stand
/// mit dem Soll aus der Übernahme (Essen 0, Miete 3 wie YNABs Zugewiesen), also Zu verteilen wie im Stand (44 und 33,
/// Soll minus Zugewiesen ist 0) und Verfügbar = Vortrag (Essen 7 und 12, Miete 0 und 6) + Soll + Aktivität 0. Der
/// November ist der Wert vor dem Rückbau: Die Bezugssummen des Ankers enthalten das Soll der beiden Übernahmen.
let private expectedPage : string list =
    [ "Y-09-01 zv=44.00 stand=True minus=- vormonat=-"
      "  Alltag/Essen soll=0.00 akt=0.00 verf=7.00 fehlt=-"
      "  Fixkosten/Miete soll=3.00 akt=0.00 verf=3.00 fehlt=-"
      "Y-10-01 zv=33.00 stand=True minus=- vormonat=-"
      "  Alltag/Essen soll=0.00 akt=0.00 verf=12.00 fehlt=-"
      "  Fixkosten/Miete soll=3.00 akt=0.00 verf=9.00 fehlt=-"
      "Y-11-01 zv=-110.00 stand=False minus=0.00 vormonat=0.00"
      "  Alltag/Essen soll=150.00 akt=-7.00 verf=163.00 fehlt=-"
      "  Fixkosten/Miete soll=60.00 akt=0.00 verf=60.00 fehlt=0.00"
      "  Fixkosten/Nur in der Liste soll=0.00 akt=0.00 verf=0.00 fehlt=-" ]
/// Die Befehle und die Seite danach. Zuweisen setzt Miete auf 20, Verschieben gibt 5 an Essen, Ausgleichen 5 an Zu
/// verteilen: Soll Essen 5, Miete 10, unabhängig vom Soll der Übernahme. Von Hand vor dem Anker und im Ankermonat:
/// Zu verteilen = Stand minus (5 − 0) minus (10 − 3), also 44 − 12 = 32 und 33 − 12 = 21; Verfügbar = Vortrag + Soll.
let private expectedCommands : string list =
    [ "Y-09-01 Zuweisen: ok"
      "Y-09-01 Verschieben: ok"
      "Y-09-01 Ausgleichen: ok"
      "Y-09-01 Vorschau: ok"
      "Y-09-01 Targets anwenden: ok"
      "Y-09-01 Pausieren: Target pausieren geht in vergangenen Monaten nicht."
      "Y-10-01 Zuweisen: ok"
      "Y-10-01 Verschieben: ok"
      "Y-10-01 Ausgleichen: ok"
      "Y-10-01 Vorschau: ok"
      "Y-10-01 Targets anwenden: ok"
      "Y-10-01 Pausieren: Target pausieren geht in vergangenen Monaten nicht."
      "Y-11-01 Zuweisen: ok"
      "Y-11-01 Verschieben: ok"
      "Y-11-01 Ausgleichen: ok"
      "Y-11-01 Vorschau: ok"
      "Y-11-01 Targets anwenden: ok"
      "Y-11-01 Pausieren: ok"
      "Y-09-01 zv=32.00 stand=True minus=- vormonat=-"
      "  Alltag/Essen soll=5.00 akt=0.00 verf=12.00 fehlt=-"
      "  Fixkosten/Miete soll=10.00 akt=0.00 verf=10.00 fehlt=-"
      "Y-10-01 zv=21.00 stand=True minus=- vormonat=-"
      "  Alltag/Essen soll=5.00 akt=0.00 verf=17.00 fehlt=-"
      "  Fixkosten/Miete soll=10.00 akt=0.00 verf=16.00 fehlt=-"
      // Nach dem Anker verschiebt `balanceOfAnchor` den November um das, was die Befehle bis zum Anker zusätzlich
      // zuwiesen (heutige Summen der Monate mit Übernahme minus Bezugssummen): Essen 2 × 5 = 10, Miete 2 × (10 − 3) = 14,
      // also Zu verteilen −24, Essen +10, Miete +14 gegenüber dem Stand ohne die Befehle davor. In der Produktion hat
      // jeder Monat bis zum Anker eine Übernahme, so wie hier seit dem Review-Lauf budgeting-tehy1.
      "Y-11-01 zv=-124.00 stand=False minus=0.00 vormonat=0.00"
      "  Alltag/Essen soll=155.00 akt=-7.00 verf=178.00 fehlt=-"
      "  Fixkosten/Miete soll=45.00 akt=0.00 verf=59.00 fehlt=0.00"
      "  Fixkosten/Nur in der Liste soll=0.00 akt=0.00 verf=0.00 fehlt=-" ]
/// Die Buchungen für die Ausgaben von Targets prüfen: Essen −12 € im August, Miete −30 € im September und −40 € im
/// Oktober, Essen −7 € im November (die Buchung der Seite).
let private checkBookingsIn (y: int) : (Guid option * string * int64) list =
    [ Some food, $"{y}-08-10", -12000L; Some rent, $"{y}-09-05", -30000L; Some rent, $"{y}-10-05", -40000L; Some food, $"{y}-11-03", -7000L ]

/// Targets prüfen an einem Tag im September, im Oktober und im November. Von Hand: Die Kategorien kommen vor dem Anker
/// und im Ankermonat aus dem Stand (Essen, Miete), danach aus BBs Liste (dazu „Nur in der Liste“). Das Target der Miete
/// gilt ab November. Die Ausgaben sind die zwölf vollen Monate vor dem laufenden, ohne ihn: im September nur August
/// (Essen −12), im Oktober dazu September (Miete −30), im November dazu Oktober (Miete −40); die −7 € des Novembers
/// liegen im laufenden Monat und zählen nie. Die erste Buchung je Kategorie ist die erste überhaupt.
let private expectedCheck : string list =
    [ "Y-09-01"
      "Alltag/Essen target= monate=12 ausgaben=Y-08-01:-12.00 erste=Y-08-10"
      "Fixkosten/Miete target= monate=12 ausgaben= erste=Y-09-05"
      "Y-10-01"
      "Alltag/Essen target= monate=12 ausgaben=Y-08-01:-12.00 erste=Y-08-10"
      "Fixkosten/Miete target= monate=12 ausgaben=Y-09-01:-30.00 erste=Y-09-05"
      "Y-11-01"
      "Alltag/Essen target= monate=12 ausgaben=Y-08-01:-12.00 erste=Y-08-10"
      "Fixkosten/Miete target=Some(50) monate=12 ausgaben=Y-09-01:-30.00,Y-10-01:-40.00 erste=Y-09-05"
      "Fixkosten/Nur in der Liste target= monate=12 ausgaben= erste=" ]

let private regressionTests =
    testList "Rückbau YNAB: dieselben Werte wie vorher (budgeting-tehy1)" [
        // Kriterium 3: die Faltung alter Streams. Die Werte sind die von `foldMonth >> withoutOpenWriteBacks` vor dem
        // Rückbau (gegen den Stand vor budgeting-tehy1 ermittelt).
        testCase "Ein alter Monats-Stream mit Übernahme, Beobachtung, Rückschreibungen und Zurückziehen ergibt dasselbe Soll" <| fun () ->
            let conn, connect, _, _, (_, _, november), _ = aroundAnchor ()
            use _ = conn
            let events =
                match Budgeting.Persistence.loadMonthsEventsWith connect [ november ] |> run with
                | Ok byMonth -> byMonth |> Map.find november
                | Error e -> failtest e
            let fold = Assignments.foldMonth events
            let soll id = (Assignments.stateOf fold id).Assigned
            Expect.equal (soll food, soll rent) (150000L, 60000L) "Soll wie vorher"

        // Review budgeting-tehy1: Rückschreibungen, die beim Rückbau noch offen waren, eine Entscheidung ohne Ergebnis
        // und eine mit einem Fehlschlag als letztem Ergebnis. Beide gelten mit dem entschiedenen Wert als bestätigt
        // (`withoutOpenWriteBacks`), nichts bleibt offen. Von Hand: Übernahme Essen 100, Miete 30; Verschiebung 10 von
        // Essen nach Miete ohne Ergebnis, also Essen 90 und Weggeschoben 10, Miete 40 und Weggeschoben −10; danach Miete
        // auf 80 mit zwei Fehlschlägen, also Miete 80.
        testCase "Eine Entscheidung ohne Ergebnis oder mit Fehlschlag als letztem Ergebnis gilt mit dem entschiedenen Soll, nichts ist offen" <| fun () ->
            let line id name previous assigned : Budgeting.Events.BudgetLine =
                { LineId = Guid.NewGuid(); CategoryId = id; CategoryName = name; PreviousAssigned = previous; Assigned = assigned }
            let moved, changed = Guid.NewGuid(), Guid.NewGuid()
            let events : (Guid * Budgeting.Events.BudgetEvent) list =
                [ Guid.NewGuid(),
                  Budgeting.Events.BudgetEvent.BudgetTakenOverFromYnab
                      { Month = "3999-11"
                        Categories = [ { CategoryId = food; CategoryName = "Essen"; Assigned = 100000L }; { CategoryId = rent; CategoryName = "Miete"; Assigned = 30000L } ] }
                  moved,
                  Budgeting.Events.BudgetEvent.MoneyMoved
                      { Month = "3999-11"; From = line food "Essen" 100000L 90000L; To = line rent "Miete" 30000L 40000L; Amount = 10000L }
                  changed, Budgeting.Events.BudgetEvent.AssignmentChangedInBb { Month = "3999-11"; Lines = [ line rent "Miete" 40000L 80000L ] }
                  Guid.NewGuid(), Budgeting.Events.BudgetEvent.AssignmentWriteBackFailed ({ DecisionEventId = changed; CategoryId = rent }, "erfunden")
                  Guid.NewGuid(), Budgeting.Events.BudgetEvent.AssignmentWriteBackFailed ({ DecisionEventId = changed; CategoryId = rent }, "erfunden") ]
            let fold = Assignments.foldMonth events
            let settled assigned movedAway : AssignmentState =
                { Assigned = assigned; Confirmed = assigned; Open = None; MovedAway = movedAway; ConfirmedMovedAway = movedAway }
            Expect.equal
                (Assignments.stateOf fold food, Assignments.stateOf fold rent)
                (settled 90000L 10000L, settled 80000L -10000L)
                "entschiedenes Soll, bestätigt, nichts offen"

        // Kriterium 2: Seite für einen Monat vor dem Anker, den Ankermonat und einen Monat danach.
        testCase "Die Seite zeigt vor dem Anker, im Ankermonat und danach dieselben Werte wie vorher" <| fun () ->
            let conn, connect, source, ledger, (september, october, november), y = aroundAnchor ()
            use _ = conn
            let lines =
                [ september; october; november ]
                |> List.collect (fun m -> readWithout source ledger connect m |> pageLines)
                |> List.map (fun l -> l.Replace(string y, "Y"))
            Expect.equal lines expectedPage "Seite"

        // Kriterium 2: Befehle in denselben drei Monaten.
        testCase "Die Befehle planen vor dem Anker, im Ankermonat und danach auf denselben Werten wie vorher" <| fun () ->
            let conn, connect, source, ledger, (september, october, november), y = aroundAnchor ()
            use _ = conn
            Budgeting.Persistence.holdMonthWindowOn conn { Months = [ september; october; november; $"{y}-12-01" ]; FetchedAt = t0 }
            let input, _ = ledgerOf [ Some food, $"{y}-11-03", -7000L ]
            let destination = destinationOn connect input (DateOnly(y, 11, 20))
            let results =
                [ september; october; november ]
                |> List.collect (fun m ->
                    commandsIn ledger connect destination november m
                    |> List.map (fun (name, r) -> $"{m} {name}: " + (match r with Ok () -> "ok" | Error message -> message)))
            let pages = [ september; october; november ] |> List.collect (fun m -> readWithout source ledger connect m |> pageLines)
            let all = results @ pages |> List.map (fun l -> l.Replace(string y, "Y"))
            Expect.equal all expectedCommands "Befehle und Seite danach"
            Expect.equal (eventTypes conn |> List.filter ynabEventTypes.Contains |> List.length) 8 "nur die Übernahmen bis zum Anker und die YNAB-Ereignisse des alten Streams"

        // Kriterium 2: Targets prüfen vor dem Anker, im Ankermonat und danach. Das Kassenbuch ist ein Fake
        // (`checkBookingsIn`), damit die Ausgaben je Monat feste Werte haben.
        testCase "Targets prüfen zeigt vor dem Anker, im Ankermonat und danach Targets und Ausgaben je Monat" <| fun () ->
            let conn, connect, source, _, _, y = aroundAnchor ()
            use _ = conn
            let bookings = checkBookingsIn y
            let input, _ = ledgerOf bookings
            let firstDays (ids: Guid list) =
                async {
                    return
                        bookings
                        |> List.choose (fun (c, day, _) -> c |> Option.filter (fun id -> List.contains id ids) |> Option.map (fun id -> id, dayOf day))
                        |> List.groupBy fst
                        |> List.map (fun (id, days) -> id, days |> List.map snd |> List.min)
                        |> Map.ofList
                }
            let port =
                { QueryHandlers.bbTargetCheckPortWith connect source with
                    LoadMonthlyActivity = input.MonthlyActivity
                    LoadFirstBookingDays = firstDays }
            let money (m: Money) = m.Amount.ToString("0.00", Globalization.CultureInfo.InvariantCulture)
            let lines =
                [ 9; 10; 11 ]
                |> List.collect (fun month ->
                    match QueryHandlers.targetCheck port (DateOnly(y, month, 20)) |> run with
                    | Ok data ->
                        let rows =
                            data.Categories
                            |> List.map (fun c ->
                                let spent =
                                    c.Spending
                                    |> List.filter (fun s -> s.Activity.Amount <> 0m)
                                    |> List.map (fun s -> $"{s.Month}:{money s.Activity}")
                                    |> String.concat ","
                                $"{c.GroupName}/{c.Name} target={c.Target |> Option.map (fun t -> t.Goal.Amount)} monate={c.Spending.Length} ausgaben={spent} erste={c.FirstBooking |> Option.defaultValue String.Empty}")
                            |> List.sort
                        data.Month :: rows
                    | Error e -> failtest e)
                |> List.map (fun l -> l.Replace(string y, "Y"))
            Expect.equal lines expectedCheck "Targets prüfen"
    ]

[<Tests>]
let tests = testList "Budget ohne YNAB, Seite aus der Kette" [ regressionTests; domainTests; readTests; commandTests; historyPureTests; historyHandlerTests; sharedTests ]
