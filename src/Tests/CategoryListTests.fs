module Tests.CategoryListTests

// Die Kategorienliste in BB (budgeting-c4t7k, ADR 0111): Art, Upsert-Zeilen, Schattenvergleich und Log-Zeile (rein),
// das Lesen aus YNABs Antwort, Anlage und einmalige Befüllung (eigene In-Memory-DB) und der Teil des Spiegel-Laufs
// (Fake-Port und Live-Port auf der geteilten In-Memory-DB). Alle Namen und Ids sind erfunden.

open System
open Expecto
open Dapper
open Microsoft.Data.Sqlite
open Shared.Domain
open Server.YnabClient
open Server.Budgeting.CategoryList
open Server.YnabObservations
open Ledger.CommandHandlers

let private id (n: int) = Guid.Parse(sprintf "0c47c000-0000-7000-8000-%012d" n)

let private entry (categoryId: Guid) (name: string) : YnabListedCategoryEntry =
    { Id = categoryId; Name = name; Hidden = false; Deleted = false; Internal = false }

let private group (groupId: Guid) (name: string) (categories: YnabListedCategoryEntry list) : YnabListedGroup =
    { Id = groupId; Name = name; Hidden = false; Deleted = false; Categories = categories }

let private listedGroup (groupId: Guid) (name: string) (position: int) : ListedGroup =
    { Id = groupId; Name = name; Position = position; HiddenInYnab = false; DeletedInYnab = false }

let private listed (categoryId: Guid) (groupId: Guid) (name: string) (position: int) : ListedCategory =
    { Id = categoryId
      GroupId = Some groupId
      Name = name
      Kind = Normal
      Position = position
      HiddenInYnab = false
      DeletedInYnab = false }

// ============================================
// Rein: Art und Zeilen aus YNABs Liste
// ============================================

[<Tests>]
let kindTests =
    testList "Kategorienliste: Art aus YNABs Liste" [
        testCase "die drei internen Kategorien tragen ReadyToAssign, Uncategorized und OtherInternal, alle anderen Normal" <| fun () ->
            let internalEntry categoryId name = { entry categoryId name with Internal = true }
            let ynab = [
                group (id 1) "Internal Master Category" [
                    internalEntry (id 11) "Inflow: Ready to Assign"
                    internalEntry (id 12) "Uncategorized"
                    internalEntry (id 13) "Deferred Income SubCategory"
                ]
                // Eine gewöhnliche Kategorie mit dem Namen einer internen bleibt Normal.
                group (id 2) "Alltag" [ entry (id 21) "Lebensmittel"; entry (id 22) "Uncategorized" ]
            ]

            let _, categories = listOfYnab ynab

            Expect.equal
                (categories |> List.map (fun c -> c.Id, c.Kind))
                [ id 11, ReadyToAssign
                  id 12, Uncategorized
                  id 13, OtherInternal
                  id 21, Normal
                  id 22, Normal ]
                "die Art je Kategorie"

        testCase "eine zweite interne Ready to Assign oder Uncategorized wird OtherInternal, beide Arten gibt es je genau einmal" <| fun () ->
            let kinds =
                assignKinds [
                    true, "Inflow: Ready to Assign"
                    true, "Uncategorized"
                    true, "Inflow: Ready to Assign"
                    true, "Uncategorized"
                ]

            Expect.equal kinds [ ReadyToAssign; Uncategorized; OtherInternal; OtherInternal ] "je genau einmal"

        testCase "Positionen folgen YNABs Folge, Gruppen über alle, Kategorien je Gruppe, mit Gruppe und Merkmalen" <| fun () ->
            let ynab = [
                { group (id 1) "Erste" [ entry (id 11) "A"; { entry (id 12) "B" with Hidden = true } ] with Hidden = true }
                group (id 2) "Zweite" [ { entry (id 21) "C" with Deleted = true } ]
            ]

            let groups, categories = listOfYnab ynab

            Expect.equal
                groups
                [ { listedGroup (id 1) "Erste" 0 with HiddenInYnab = true }; listedGroup (id 2) "Zweite" 1 ]
                "Gruppen"
            Expect.equal
                categories
                [ listed (id 11) (id 1) "A" 0
                  { listed (id 12) (id 1) "B" 1 with HiddenInYnab = true }
                  { listed (id 21) (id 2) "C" 0 with DeletedInYnab = true } ]
                "Kategorien"
    ]

// ============================================
// Rein: Schattenvergleich und Log-Zeile
// ============================================

let private bbList (groups: (ListedGroup * ListedCategory list) list) : CategoryList =
    { Groups = groups |> List.map (fun (g, cs) -> { Group = g; Categories = cs }); Ungrouped = [] }

[<Tests>]
let comparisonTests =
    testList "Kategorienliste: Schattenvergleich" [
        testCase "je Fall einer Kategorie genau eine Zeile mit der richtigen Klasse, für gleiche Einträge keine" <| fun () ->
            let g1, g2 = id 1, id 2
            let a, b, c, d, e, f, h, i = id 101, id 102, id 103, id 104, id 105, id 106, id 107, id 108
            let bb =
                bbList [
                    listedGroup g1 "Erste" 0,
                    [ listed a g1 "Alt" 0; listed b g1 "Gleich" 1; listed c g1 "Sichtbar" 2; listed d g1 "Nur BB" 3
                      listed f g1 "Wandert" 4 ]
                    listedGroup g2 "Zweite" 1, [ listed h g2 "H" 0; listed i g2 "I" 1 ]
                ]
            let ynab = [
                group g1 "Erste" [
                    entry a "Neu"; entry b "Gleich"; { entry c "Sichtbar" with Hidden = true }; entry e "Nur YNAB"
                ]
                group g2 "Zweite" [ entry i "I"; entry h "H"; entry f "Wandert" ]
            ]

            let rows = compareLists bb ynab

            Expect.equal
                (Set.ofList rows)
                (Set.ofList [
                    { Subject = CategorySubject a; Class = NameDiffers; BbValue = Some "Alt"; YnabValue = Some "Neu" }
                    { Subject = CategorySubject c; Class = HiddenDiffers; BbValue = Some "nein"; YnabValue = Some "ja" }
                    { Subject = CategorySubject e; Class = MissingInBb; BbValue = None; YnabValue = None }
                    { Subject = CategorySubject d; Class = MissingInYnab; BbValue = None; YnabValue = None }
                    { Subject = CategorySubject f; Class = GroupDiffers; BbValue = Some (string g1); YnabValue = Some (string g2) }
                    { Subject = GroupSubject g2; Class = OrderDiffers; BbValue = None; YnabValue = None }
                ])
                "eine Zeile je Fall"
            Expect.equal rows.Length 6 "keine doppelte Zeile"

        testCase "je Fall einer Gruppe genau eine Zeile mit der richtigen Klasse, für gleiche Gruppen keine" <| fun () ->
            let bb =
                bbList [
                    listedGroup (id 1) "Alt" 0, []
                    listedGroup (id 2) "Gleich" 1, []
                    listedGroup (id 3) "Sichtbar" 2, []
                    listedGroup (id 4) "Nur BB" 3, []
                ]
            let ynab = [
                group (id 2) "Gleich" []
                group (id 1) "Neu" []
                { group (id 3) "Sichtbar" [] with Hidden = true }
                group (id 5) "Nur YNAB" []
            ]

            Expect.equal
                (Set.ofList (compareLists bb ynab))
                (Set.ofList [
                    { Subject = GroupSubject (id 1); Class = NameDiffers; BbValue = Some "Alt"; YnabValue = Some "Neu" }
                    { Subject = GroupSubject (id 3); Class = HiddenDiffers; BbValue = Some "nein"; YnabValue = Some "ja" }
                    { Subject = GroupSubject (id 5); Class = MissingInBb; BbValue = None; YnabValue = None }
                    { Subject = GroupSubject (id 4); Class = MissingInYnab; BbValue = None; YnabValue = None }
                    { Subject = GroupSequence; Class = OrderDiffers; BbValue = None; YnabValue = None }
                ])
                "eine Zeile je Fall"

        testCase "eine aus YNAB übernommene Liste ergibt beim nächsten Vergleich mit derselben YNAB-Liste keine Zeile" <| fun () ->
            let ynab = [
                group (id 1) "Erste" [ entry (id 11) "A"; { entry (id 12) "B" with Hidden = true } ]
                group (id 2) "Zweite" [ entry (id 21) "C" ]
            ]
            let groups, categories = listOfYnab ynab
            let own =
                { Groups =
                    groups
                    |> List.map (fun g -> { Group = g; Categories = categories |> List.filter (fun c -> c.GroupId = Some g.Id) })
                  Ungrouped = [] }

            Expect.isEmpty (compareLists own ynab) "keine Abweichung"

        testCase "die Log-Zeile nennt die Zahl je Klasse und sonst nichts" <| fun () ->
            let row subject cls = { Subject = subject; Class = cls; BbValue = Some "Name-erfunden"; YnabValue = None }
            let rows = [
                row (CategorySubject (id 1)) MissingInBb
                row (CategorySubject (id 2)) MissingInBb
                row (CategorySubject (id 3)) NameDiffers
                row GroupSequence OrderDiffers
            ]

            Expect.equal
                (comparisonLogLine rows)
                "Kategorienliste im Schatten: fehlt in BB 2, fehlt in YNAB 0, Name 1, Gruppe 0, ausgeblendet 0, Reihenfolge 1"
                "Zahlen je Klasse, ohne Namen"
    ]

// ============================================
// Decoder: YNABs Antwort für den Spiegel-Lauf
// ============================================

let private categoriesBody = """
{ "data": { "category_groups": [
  { "id": "0c47c000-0000-7000-8000-000000000001", "name": "Internal Master Category", "hidden": false, "deleted": false,
    "categories": [
      { "id": "0c47c000-0000-7000-8000-000000000011", "name": "Inflow: Ready to Assign", "category_group_name": "Internal Master Category", "hidden": false, "deleted": false, "balance": 0 },
      { "id": "0c47c000-0000-7000-8000-000000000012", "name": "Uncategorized", "category_group_name": "Internal Master Category", "hidden": false, "deleted": false, "balance": 0 } ] },
  { "id": "0c47c000-0000-7000-8000-000000000002", "name": "Alltag", "hidden": true, "deleted": false,
    "categories": [
      { "id": "0c47c000-0000-7000-8000-000000000021", "name": "Lebensmittel", "category_group_name": "Alltag", "hidden": true, "deleted": false, "balance": 1000 },
      { "id": "0c47c000-0000-7000-8000-000000000022", "name": "Sonderfall", "category_group_name": "Alltag", "hidden": false, "deleted": true, "internal": true, "balance": 0 } ] }
] } }
"""

[<Tests>]
let decoderTests =
    testList "Kategorienliste: YNABs Antwort für den Spiegel-Lauf" [
        testCase "Gruppen und Kategorien in YNABs Folge mit Merkmalen, intern über das Merkmal oder YNABs interne Gruppe" <| fun () ->
            let result = getMirroredCategoriesWith (fun () -> async { return 200, categoriesBody }) "budget" |> Async.RunSynchronously

            match result with
            | Error e -> failtestf "sollte gelingen: %A" e
            | Ok mirrored ->
                Expect.equal
                    mirrored.Groups
                    [ group (id 1) "Internal Master Category" [
                          { entry (id 11) "Inflow: Ready to Assign" with Internal = true }
                          { entry (id 12) "Uncategorized" with Internal = true } ]
                      { group (id 2) "Alltag" [
                            { entry (id 21) "Lebensmittel" with Hidden = true }
                            { entry (id 22) "Sonderfall" with Deleted = true; Internal = true } ] with Hidden = true } ]
                    "Gruppen"
                Expect.equal
                    (Ok mirrored.Categories)
                    (interpretCategoriesResponse "budget" 200 categoriesBody)
                    "die flache Liste für ledger_categories wie bisher"

        testCase "ein Fehlerstatus von YNAB ergibt den Fehler wie beim bisherigen Abruf" <| fun () ->
            let result = getMirroredCategoriesWith (fun () -> async { return 429, "" }) "budget" |> Async.RunSynchronously

            Expect.equal result (Error (YnabError.RateLimitExceeded 60)) "Fehler wie getCategories"
    ]

// ============================================
// Anlage und einmalige Befüllung (eigene In-Memory-DB)
// ============================================

let private isolatedDb () =
    let anchor, connect = BudgetEventsFixture.isolatedDb ()
    Ledger.Persistence.createLedgerSchemaOn anchor
    anchor, connect

let private insertSnapshot
    (conn: SqliteConnection)
    (month: string)
    (categoryId: Guid)
    (name: string)
    (groupName: string)
    (groupId: Guid)
    (hidden: bool)
    (isInternal: bool)
    =
    conn.Execute(
        """INSERT INTO ynab_month_snapshot_categories
               (month, category_id, name, group_name, group_id, assigned, activity, available, goal, hidden, deleted, is_internal)
           VALUES (@month, @id, @name, @groupName, @groupId, 0, 0, 0, NULL, @hidden, 0, @isInternal)""",
        {| month = month; id = string categoryId; name = name; groupName = groupName; groupId = string groupId
           hidden = (if hidden then 1L else 0L); isInternal = (if isInternal then 1L else 0L) |}
    )
    |> ignore

let private insertLedgerCategory (conn: SqliteConnection) (categoryId: Guid) (name: string) (groupName: string) =
    conn.Execute(
        "INSERT INTO ledger_categories (ynab_category_id, name, group_name, updated_at) VALUES (@id, @name, @groupName, '2026-12-01')",
        {| id = string categoryId; name = name; groupName = groupName |}
    )
    |> ignore

let private countOf (conn: SqliteConnection) (table: string) =
    match table with
    | "groups" -> conn.ExecuteScalar<int64>("SELECT COUNT(*) FROM budget_category_list_groups")
    | _ -> conn.ExecuteScalar<int64>("SELECT COUNT(*) FROM budget_category_list_categories")

[<Tests>]
let seedTests =
    testList "Kategorienliste: Anlage und einmalige Befüllung" [
        testCase "zweimal angelegt und befüllt gibt keinen Fehler und keinen doppelten Eintrag" <| fun () ->
            let anchor, _ = isolatedDb ()
            use _anchor = anchor
            insertSnapshot anchor "2026-12-01" (id 11) "A" "Erste" (id 1) false false

            createSchemaOn anchor
            seedOn anchor
            createSchemaOn anchor
            seedOn anchor

            Expect.equal (countOf anchor "groups") 1L "eine Gruppe"
            Expect.equal (countOf anchor "categories") 1L "eine Kategorie"

        testCase "die Befüllung übernimmt den jüngsten Monat in YNABs Folge, die nur im Kassenbuch bekannten ans Ende ihrer Gruppe oder ohne Gruppe" <| fun () ->
            let anchor, _ = isolatedDb ()
            use _anchor = anchor
            let internalGroup, alltag, freizeit = id 1, id 2, id 3
            // Ein älterer Monat mit anderem Namen zählt nicht.
            insertSnapshot anchor "2026-11-01" (id 21) "Alter Name" "Alltag" alltag false false
            // Der jüngste Monat in anderer Folge als die Platzierung.
            insertSnapshot anchor "2026-12-01" (id 31) "Kino" "Freizeit" freizeit true false
            insertSnapshot anchor "2026-12-01" (id 22) "Drogerie" "Alltag" alltag false false
            insertSnapshot anchor "2026-12-01" (id 21) "Lebensmittel" "Alltag" alltag false false
            insertSnapshot anchor "2026-12-01" (id 11) "Inflow: Ready to Assign" "Internal Master Category" internalGroup false true
            insertSnapshot anchor "2026-12-01" (id 12) "Uncategorized" "Internal Master Category" internalGroup false true
            insertSnapshot anchor "2026-12-01" (id 13) "Deferred Income SubCategory" "Internal Master Category" internalGroup false true
            Budgeting.Persistence.holdCategoryCatalogOn
                anchor
                { Placements =
                    [ internalGroup, id 11; internalGroup, id 12; internalGroup, id 13
                      alltag, id 21; alltag, id 22; freizeit, id 31 ]
                  FetchedAt = DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc) }
            insertLedgerCategory anchor (id 21) "Lebensmittel" "Alltag"
            insertLedgerCategory anchor (id 23) "Nur im Kassenbuch" "Alltag"
            insertLedgerCategory anchor (id 41) "Ohne Gruppe" "Unbekannte Gruppe"

            createSchemaOn anchor
            seedOn anchor
            let first = loadOn anchor

            let shape (list: CategoryList) =
                list.Groups |> List.map (fun g -> g.Group.Name, g.Categories |> List.map (fun c -> c.Name, c.Position, c.Kind, c.HiddenInYnab)),
                list.Ungrouped |> List.map (fun c -> c.Name, c.GroupId)
            Expect.equal
                (shape first)
                ([ "Internal Master Category",
                   [ "Inflow: Ready to Assign", 0, ReadyToAssign, false
                     "Uncategorized", 1, Uncategorized, false
                     "Deferred Income SubCategory", 2, OtherInternal, false ]
                   "Alltag", [ "Lebensmittel", 0, Normal, false; "Drogerie", 1, Normal, false; "Nur im Kassenbuch", 2, Normal, false ]
                   "Freizeit", [ "Kino", 0, Normal, true ] ],
                 [ "Ohne Gruppe", None ])
                "alle Kategorien mit Gruppe und Position"
            Expect.equal
                (first.Groups |> List.map (fun g -> g.Group.Id, g.Group.Position))
                [ internalGroup, 0; alltag, 1; freizeit, 2 ]
                "Gruppen-Ids und Positionen"

            insertSnapshot anchor "2026-12-01" (id 32) "Später" "Freizeit" freizeit false false
            seedOn anchor
            Expect.equal (loadOn anchor) first "ein zweiter Lauf ändert nichts"
    ]

// ============================================
// Spiegel-Lauf
// ============================================

/// Ein Port, der jeden Aufruf mitschreibt. `failLoad` lässt das Laden der Liste werfen.
type private PortProbe(failLoad: bool) =
    let calls = Collections.Generic.List<string>()
    let logs = Collections.Generic.List<string>()
    let upserts = Collections.Generic.List<ListedGroup list * ListedCategory list>()
    member _.Calls = List.ofSeq calls
    member _.Logs = List.ofSeq logs
    member _.Upserts = List.ofSeq upserts
    member _.Port: MirrorPort = {
        Load =
            fun () ->
                async {
                    calls.Add "Load"
                    if failLoad then
                        raise (InvalidOperationException "Liste nicht lesbar (simuliert)")
                    return { Groups = []; Ungrouped = [] }
                }
        Upsert =
            fun rows ->
                async {
                    calls.Add "Upsert"
                    upserts.Add rows
                }
        Record = fun _ _ -> async { calls.Add "Record" }
        Log = fun line -> logs.Add line
    }

let private at = DateTime(2026, 12, 6, 9, 0, 0, DateTimeKind.Utc)

let private observation (ynabTxId: string) : YnabObservation = {
    YnabTransactionId = ynabTxId
    AccountId = YnabAccountId (Guid.NewGuid())
    ImportId = None
    Date = DateTime(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc)
    Amount = { Amount = -12.50m; Currency = "EUR" }
    Payee = Some "Laden erfunden"
    Memo = None
    Category = None
    Splits = []
    Cleared = Ledger.Events.Uncleared
    TransferAccountId = None
    TransferYnabTransactionId = None
    MatchedYnabTransactionId = None
    SplitTransfers = []
    Deleted = false
    Approved = true
    FlagColor = None
    FlagName = None
}

let private fetchersWith (obs: YnabObservation) (categories: unit -> Async<YnabResult<MirroredCategories>>) (port: MirrorPort) =
    { emptyMirrorFetchers with
        FetchAccounts =
            fun _ ->
                async.Return (Ok { Accounts = [ { AccountId = obs.AccountId; Name = "Konto erfunden"; Closed = false; Deleted = false } ]; ServerKnowledge = 3L })
        FetchTransactions = fun _ -> async.Return (Ok { Observations = [ obs ]; ServerKnowledge = 3L })
        FetchCategories = categories
        CategoryList = port }

let private runOk (budget: string) (fetchers: MirrorFetchers) =
    match runMirror at fetchers (YnabBudgetId budget) |> Async.RunSynchronously with
    | Ok summary -> summary
    | Error err -> failtestf "Lauf sollte gelingen, war: %s" err

[<CLIMutable>]
type private ComparisonRow = { subject: string; item_id: string; ``class``: string; bb_value: string; ynab_value: string }

[<Tests>]
let mirrorTests =
    let testCase name body =
        testCase name (fun () ->
            Ledger.Persistence.initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            Budgeting.Persistence.initializeBudgetingSchema ()
            body ())

    // Geteilt: die In-Memory-DB (Kassenbuch, Spiegel-Gedächtnis, Kategorienliste) und das Server-Log.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Kategorienliste im Spiegel-Lauf" [
        testCase "wirft der Schattenvergleich, läuft der Upsert trotzdem, der Lauf endet wie ohne Vergleich und das Log nennt den Typnamen" <| fun () ->
            let ynab = [ group (Guid.NewGuid()) "Gruppe erfunden" [ entry (Guid.NewGuid()) "Kategorie erfunden" ] ]
            let categories () = async.Return (Ok { Categories = []; Groups = ynab })
            let failing = PortProbe(true)
            let quiet = PortProbe(false)

            let withFailure = runOk "liste-vergleich-wirft" (fetchersWith (observation "liste-wirft-1") categories failing.Port)
            let withoutFailure = runOk "liste-vergleich-ruhig" (fetchersWith (observation "liste-ruhig-1") categories quiet.Port)

            Expect.equal withFailure withoutFailure "dasselbe Ergebnis des Laufs"
            Expect.equal withFailure.NewEntries 1 "die Buchung ist geschrieben"
            Expect.equal failing.Calls [ "Load"; "Upsert" ] "nach dem Fehler kein Record, aber der Upsert"
            Expect.equal failing.Upserts [ listOfYnab ynab ] "der Upsert bekommt YNABs Liste"
            Expect.equal
                failing.Logs
                [ "Kategorienliste: Schattenvergleich übersprungen (InvalidOperationException)" ]
                "nur der Typname, nicht die Meldung"
            Expect.equal quiet.Calls [ "Load"; "Record"; "Upsert" ] "ohne Fehler: vergleichen, festhalten, dann Upsert"
            // Die leere Liste der Probe gegen eine Gruppe mit einer Kategorie: beide fehlen in BB.
            Expect.equal
                quiet.Logs
                [ "Kategorienliste im Schatten: fehlt in BB 2, fehlt in YNAB 0, Name 0, Gruppe 0, ausgeblendet 0, Reihenfolge 0" ]
                "ohne Fehler genau die Log-Zeile mit der Zahl je Klasse"

        testCase "ist YNAB nicht erreichbar, bleibt die Liste unverändert und es entsteht keine Vergleichszeile" <| fun () ->
            let rejected = PortProbe(false)
            let thrown = PortProbe(false)

            runOk "liste-ynab-fehler" (fetchersWith (observation "liste-fehler-1") (fun () -> async.Return (Error (YnabError.RateLimitExceeded 30))) rejected.Port)
            |> ignore
            runOk "liste-ynab-ausnahme" (fetchersWith (observation "liste-ausnahme-1") (fun () -> async { return failwith "YNAB nicht erreichbar (simuliert)" }) thrown.Port)
            |> ignore

            Expect.isEmpty rejected.Calls "bei einem Fehler von YNAB kein Zugriff auf die Liste"
            Expect.isEmpty thrown.Calls "bei einer Ausnahme kein Zugriff auf die Liste"

        testCase "eine in YNAB umbenannte, verschobene und ausgeblendete Kategorie trägt danach Name, Gruppe und Merkmal, eine nicht mehr gelieferte bleibt" <| fun () ->
            let first, second = Guid.NewGuid(), Guid.NewGuid()
            let moved, dropped = Guid.NewGuid(), Guid.NewGuid()
            let before = [ group first "Gruppe eins" [ entry moved "Vorher"; entry dropped "Verschwindet" ]; group second "Gruppe zwei" [] ]
            let after = [ group first "Gruppe eins" []; group second "Gruppe zwei" [ { entry moved "Nachher" with Hidden = true } ] ]
            let fetchers budget (ynab: YnabListedGroup list) =
                fetchersWith (observation (budget + "-1")) (fun () -> async.Return (Ok { Categories = []; Groups = ynab })) (liveMirrorFetchers "token-erfunden" (YnabBudgetId budget)).CategoryList

            runOk "liste-live-vorher" (fetchers "liste-live-vorher" before) |> ignore
            runOk "liste-live-nachher" (fetchers "liste-live-nachher" after) |> ignore

            use conn = global.Persistence.getConnection ()
            let list = loadOn conn
            let all = (list.Groups |> List.collect (fun g -> g.Categories)) @ list.Ungrouped
            let find categoryId = all |> List.find (fun c -> c.Id = categoryId)
            Expect.equal ((find moved).Name, (find moved).GroupId, (find moved).HiddenInYnab) ("Nachher", Some second, true) "neuer Name, neue Gruppe, ausgeblendet"
            Expect.equal (find dropped).Name "Verschwindet" "die nicht mehr gelieferte Zeile bleibt"

            let rows =
                conn.Query<ComparisonRow>(
                    "SELECT subject, item_id, class, bb_value, ynab_value FROM category_list_comparisons WHERE item_id = @id",
                    {| id = string moved |})
                |> Seq.map (fun r -> r.``class``, r.bb_value, r.ynab_value)
                |> Set.ofSeq
            Expect.equal
                rows
                (Set.ofList [
                    "fehlt in BB", null, null
                    "Name weicht ab", "Vorher", "Nachher"
                    "Gruppe weicht ab", string first, string second
                    "ausgeblendet weicht ab", "nein", "ja" ])
                "der Vergleich vor jedem Upsert steht in der Tabelle"

        testCase "die Live-Abrufe des Spiegels schließen den Live-Port der Kategorienliste an" <| fun () ->
            let fetchers = liveMirrorFetchers "token-erfunden" (YnabBudgetId "budget-erfunden")

            Expect.isTrue (obj.ReferenceEquals(fetchers.CategoryList, livePort)) "der Live-Port"
    ]
