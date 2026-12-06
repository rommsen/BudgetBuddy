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

let private cid (n: int) = YnabCategoryId (id n)

let private entry (categoryId: Guid) (name: string) : YnabListedCategoryEntry =
    { Id = categoryId; Name = name; Hidden = false; Deleted = false; Internal = false }

let private group (groupId: Guid) (name: string) (categories: YnabListedCategoryEntry list) : YnabListedGroup =
    { Id = groupId; Name = name; Hidden = false; Deleted = false; Categories = categories }

let private listedGroup (groupId: Guid) (name: string) (position: int) : ListedGroup =
    { Id = groupId; Name = name; Position = position; HiddenInYnab = false; DeletedInYnab = false }

let private listed (categoryId: Guid) (groupId: Guid) (name: string) (position: int) : ListedCategory =
    { Id = YnabCategoryId categoryId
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
                [ cid 11, ReadyToAssign
                  cid 12, Uncategorized
                  cid 13, OtherInternal
                  cid 21, Normal
                  cid 22, Normal ]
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
                    { Subject = CategorySubject (YnabCategoryId a); Class = NameDiffers; BbValue = Some "Alt"; YnabValue = Some "Neu" }
                    { Subject = CategorySubject (YnabCategoryId c); Class = HiddenDiffers; BbValue = Some "nein"; YnabValue = Some "ja" }
                    { Subject = CategorySubject (YnabCategoryId e); Class = MissingInBb; BbValue = None; YnabValue = None }
                    { Subject = CategorySubject (YnabCategoryId d); Class = MissingInYnab; BbValue = None; YnabValue = None }
                    { Subject = CategorySubject (YnabCategoryId f); Class = GroupDiffers; BbValue = Some (string g1); YnabValue = Some (string g2) }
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

        testCase "eine nur auf einer Seite vorhandene Gruppe verschiebt die Reihenfolge der Gruppen nicht" <| fun () ->
            let bb = bbList [ listedGroup (id 1) "Beide" 0, []; listedGroup (id 2) "Nur BB" 1, [] ]
            let ynab = [ group (id 3) "Nur YNAB" []; group (id 1) "Beide" [] ]

            Expect.equal
                (Set.ofList (compareLists bb ynab))
                (Set.ofList [
                    { Subject = GroupSubject (id 3); Class = MissingInBb; BbValue = None; YnabValue = None }
                    { Subject = GroupSubject (id 2); Class = MissingInYnab; BbValue = None; YnabValue = None }
                ])
                "nur die fehlenden Gruppen, keine Zeile zur Reihenfolge"

        testCase "eine Kategorie ohne Gruppe in BB ergibt genau eine Zeile Gruppe weicht ab ohne Wert in BB" <| fun () ->
            let bb =
                { bbList [ listedGroup (id 1) "Erste" 0, [] ] with
                    Ungrouped = [ { listed (id 11) (id 1) "A" 0 with GroupId = None } ] }
            let ynab = [ group (id 1) "Erste" [ entry (id 11) "A" ] ]

            Expect.equal
                (compareLists bb ynab)
                [ { Subject = CategorySubject (cid 11); Class = GroupDiffers; BbValue = None; YnabValue = Some (string (id 1)) } ]
                "genau eine Zeile"

        testCase "die Log-Zeile nennt die Zahl je Klasse und sonst nichts" <| fun () ->
            let row subject cls = { Subject = subject; Class = cls; BbValue = Some "Name-erfunden"; YnabValue = None }
            let rows = [
                row (CategorySubject (cid 1)) MissingInBb
                row (CategorySubject (cid 2)) MissingInBb
                row (CategorySubject (cid 3)) NameDiffers
                row GroupSequence OrderDiffers
            ]

            Expect.equal
                (comparisonLogLine rows)
                "Kategorienliste im Schatten: fehlt in BB 2, fehlt in YNAB 0, Name 1, Gruppe 0, ausgeblendet 0, Reihenfolge 1"
                "Zahlen je Klasse, ohne Namen"

        testCase "die Log-Zeile ordnet jede Zahl ihrer Klasse zu" <| fun () ->
            let rows =
                [ MissingInBb, 1; MissingInYnab, 2; NameDiffers, 3; GroupDiffers, 4; HiddenDiffers, 5; OrderDiffers, 6 ]
                |> List.collect (fun (cls, n) ->
                    List.init n (fun i -> { Subject = CategorySubject (cid i); Class = cls; BbValue = None; YnabValue = None }))

            Expect.equal
                (comparisonLogLine rows)
                "Kategorienliste im Schatten: fehlt in BB 1, fehlt in YNAB 2, Name 3, Gruppe 4, ausgeblendet 5, Reihenfolge 6"
                "jede Klasse mit ihrer eigenen Zahl"
    ]

// ============================================
// Rein: ob ein Vergleich festgehalten wird
// ============================================

[<Tests>]
let recordDecisionTests =
    testList "Kategorienliste: ob ein Vergleich festgehalten wird" [
        testCase "ohne festgehaltenen Lauf, bei anderer Menge und bei einem Lauf ohne Abweichung nach Abweichungen ja, bei gleicher Menge nein" <| fun () ->
            let missing = { Subject = CategorySubject (cid 1); Class = MissingInYnab; BbValue = None; YnabValue = None }
            let renamed = { Subject = CategorySubject (cid 2); Class = NameDiffers; BbValue = Some "Alt"; YnabValue = Some "Neu" }
            let stored rows = Some (List.map storedComparison rows)

            Expect.isTrue (differsFromLastRecorded None []) "noch kein Lauf festgehalten"
            Expect.isFalse (differsFromLastRecorded (stored [ missing; renamed ]) [ renamed; missing ]) "gleiche Menge, andere Folge"
            Expect.isTrue (differsFromLastRecorded (stored [ missing ]) [ missing; renamed ]) "eine Zeile mehr"
            Expect.isTrue
                (differsFromLastRecorded (stored [ renamed ]) [ { renamed with YnabValue = Some "Neuer" } ])
                "anderer Wert in YNAB"
            Expect.isTrue (differsFromLastRecorded (stored [ missing ]) []) "keine Abweichung mehr"
            Expect.isFalse (differsFromLastRecorded (stored []) []) "wieder keine Abweichung"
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

[<CLIMutable>]
type private RunRow = { recorded_at: string; deviations: int64 }

[<CLIMutable>]
type private RecordedRow = { recorded_at: string; ``class``: string }

[<Tests>]
let storageTests =
    testList "Kategorienliste: Upsert, Befüllung beim Start und Festhalten des Vergleichs" [
        testCase "der Upsert zieht bei Gruppen Name, Position und Merkmale nach, bei Kategorien Gruppe, Name, Art, Position und Merkmale" <| fun () ->
            let anchor, _ = isolatedDb ()
            use _anchor = anchor
            createSchemaOn anchor
            upsertOn
                anchor
                ([ listedGroup (id 1) "Alt" 0; listedGroup (id 2) "Zweite" 1 ],
                 [ listed (id 11) (id 1) "A" 0; listed (id 12) (id 1) "B" 1 ])

            let groups = [
                { listedGroup (id 1) "Neu" 1 with HiddenInYnab = true }
                { listedGroup (id 2) "Zweite" 0 with DeletedInYnab = true }
            ]
            let moved = { listed (id 11) (id 2) "A neu" 3 with Kind = OtherInternal; DeletedInYnab = true }
            let hidden = { listed (id 12) (id 1) "B" 1 with HiddenInYnab = true }
            upsertOn anchor (groups, [ moved; hidden ])

            let list = loadOn anchor
            Expect.equal (list.Groups |> List.map (fun g -> g.Group)) [ groups[1]; groups[0] ] "Gruppen nachgezogen, nach Position"
            Expect.equal
                (list.Groups |> List.map (fun g -> g.Group.Id, g.Categories))
                [ id 2, [ moved ]; id 1, [ hidden ] ]
                "Kategorien nachgezogen"

        testCase "die Anlage des Budget-Schemas beim Start füllt die Liste" <| fun () ->
            let anchor, _ = isolatedDb ()
            use _anchor = anchor
            insertLedgerCategory anchor (id 41) "Nur im Kassenbuch" "Gruppe erfunden"

            Budgeting.Persistence.initializeBudgetingSchemaOn anchor

            Expect.equal
                ((loadOn anchor).Ungrouped |> List.map (fun c -> c.Id, c.Name))
                [ cid 41, "Nur im Kassenbuch" ]
                "die Kategorie aus ledger_categories steht in der Liste"

        testCase "gleiche Läufe hält der Vergleich einmal fest, eine geänderte Menge und ein Lauf ohne Abweichung danach wieder" <| fun () ->
            let anchor, _ = isolatedDb ()
            use _anchor = anchor
            createSchemaOn anchor
            let missing = { Subject = CategorySubject (cid 1); Class = MissingInYnab; BbValue = None; YnabValue = None }
            let renamed = { Subject = CategorySubject (cid 2); Class = NameDiffers; BbValue = Some "Alt"; YnabValue = Some "Neu" }
            let hour n = DateTime(2026, 12, 6, n, 0, 0, DateTimeKind.Utc)
            let text n = (hour n).ToString("o", Globalization.CultureInfo.InvariantCulture)

            recordComparisonsOn anchor (hour 1) [ missing ]
            recordComparisonsOn anchor (hour 2) [ missing ]
            recordComparisonsOn anchor (hour 3) [ renamed; missing ]
            recordComparisonsOn anchor (hour 4) [ missing; renamed ]
            recordComparisonsOn anchor (hour 5) []
            recordComparisonsOn anchor (hour 6) []

            Expect.equal
                (anchor.Query<RunRow>("SELECT recorded_at, deviations FROM category_list_comparison_runs ORDER BY rowid")
                 |> Seq.map (fun r -> r.recorded_at, r.deviations)
                 |> List.ofSeq)
                [ text 1, 1L; text 3, 2L; text 5, 0L ]
                "ein Lauf je Änderung, auch der ohne Abweichung"
            Expect.equal
                (anchor.Query<RecordedRow>("SELECT recorded_at, class FROM category_list_comparisons ORDER BY rowid")
                 |> Seq.map (fun r -> r.recorded_at, r.``class``)
                 |> List.ofSeq)
                [ text 1, "fehlt in YNAB"; text 3, "Name weicht ab"; text 3, "fehlt in YNAB" ]
                "die Zeilen nur der festgehaltenen Läufe"
    ]

// ============================================
// Spiegel-Lauf
// ============================================

/// Ein Port, der jeden Aufruf mitschreibt. `failLoad` lässt das Laden der Liste werfen, `failUpsert` den Upsert.
type private PortProbe(failLoad: bool, ?failUpsert: bool) =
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
                    if defaultArg failUpsert false then
                        raise (InvalidOperationException "Liste nicht schreibbar (simuliert)")
                }
        Record = fun _ _ -> async { calls.Add "Record" }
        Log = fun line -> logs.Add line
    }

let private at = DateTime(2026, 12, 6, 9, 0, 0, DateTimeKind.Utc)

/// Das Server-Log (stderr) während `work`.
let private serverLogOf (work: unit -> unit) : string =
    let original = Console.Error
    use writer = new IO.StringWriter()
    Console.SetError writer
    try
        work ()
        writer.ToString()
    finally
        Console.SetError original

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

let private fetchersWith
    (obs: YnabObservation)
    (categories: unit -> Async<YnabResult<MirroredCategories>>)
    (prepareList: DateTime -> Async<YnabListedGroup list -> Async<unit>>)
    =
    { emptyMirrorFetchers with
        FetchAccounts =
            fun _ ->
                async.Return (Ok { Accounts = [ { AccountId = obs.AccountId; Name = "Konto erfunden"; Closed = false; Deleted = false; TransferPayeeId = None } ]; ServerKnowledge = 3L })
        FetchTransactions = fun _ -> async.Return (Ok { Observations = [ obs ]; ServerKnowledge = 3L })
        FetchCategories = categories
        PrepareCategoryMirror = prepareList }

let private runOk (budget: string) (fetchers: MirrorFetchers) =
    match runMirror at fetchers (YnabBudgetId budget) |> Async.RunSynchronously with
    | Ok summary -> summary
    | Error err -> failtestf "Lauf sollte gelingen, war: %s" err

/// Die Merkmale „in YNAB gelöscht“ je Gruppe und Kategorie der Liste.
let private deletedFlags (list: CategoryList) =
    (list.Groups |> List.map (fun g -> g.Group.Id, g.Group.DeletedInYnab)),
    ((list.Groups |> List.collect (fun g -> g.Categories)) @ list.Ungrouped |> List.map (fun c -> c.Id, c.DeletedInYnab))

/// Beide Schritte des Spiegel-Laufs für die Liste ohne Abruf dazwischen: Liste laden, dann mit `ynab` nachziehen.
let private mirrorOnce (port: MirrorPort) (ynab: YnabListedGroup list) =
    async {
        let! afterFetch = prepareMirrorWith port at
        do! afterFetch ynab
    }
    |> Async.RunSynchronously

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

    // Geteilt: die In-Memory-DB (Kassenbuch, Spiegel-Gedächtnis, Kategorienliste) und das Server-Log (`Console.SetError`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Kategorienliste im Spiegel-Lauf" [
        testCase "ist die Liste nicht lesbar, läuft der Upsert mit YNABs Liste ohne Markierung, der Lauf endet wie ohne Fehler und das Log nennt den Typnamen" <| fun () ->
            let ynab = [ group (Guid.NewGuid()) "Gruppe erfunden" [ entry (Guid.NewGuid()) "Kategorie erfunden" ] ]
            let categories () = async.Return (Ok { Categories = []; Groups = ynab })
            let failing = PortProbe(true)
            let quiet = PortProbe(false)

            let withFailure = runOk "liste-vergleich-wirft" (fetchersWith (observation "liste-wirft-1") categories (prepareMirrorWith failing.Port))
            let withoutFailure = runOk "liste-vergleich-ruhig" (fetchersWith (observation "liste-ruhig-1") categories (prepareMirrorWith quiet.Port))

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

            runOk "liste-ynab-fehler" (fetchersWith (observation "liste-fehler-1") (fun () -> async.Return (Error (YnabError.RateLimitExceeded 30))) (prepareMirrorWith rejected.Port))
            |> ignore
            runOk "liste-ynab-ausnahme" (fetchersWith (observation "liste-ausnahme-1") (fun () -> async { return failwith "YNAB nicht erreichbar (simuliert)" }) (prepareMirrorWith thrown.Port))
            |> ignore

            // Die Liste wird vor dem Abruf gelesen (Review zu budgeting-h5n8x), geschrieben wird nach einem Fehler nichts.
            Expect.equal rejected.Calls [ "Load" ] "bei einem Fehler von YNAB nur gelesen, kein Vergleich, kein Upsert"
            Expect.equal thrown.Calls [ "Load" ] "bei einer Ausnahme nur gelesen, kein Vergleich, kein Upsert"

        testCase "wirft der Upsert der Liste, steht ledger_categories trotzdem und das Log nennt nur den Typnamen" <| fun () ->
            // Regressionstest (Review zu budgeting-c4t7k): ein Wurf im Upsert der Liste lief bis in den äußeren `with` von
            // `refreshCategories` und kam mit `ex.Message` ins Log. Rot auch, wenn `refreshCategories` die Liste vor
            // `upsertCategories` aufruft und der Wurf durchschlägt: dann fehlt die Zeile in `ledger_categories`.
            let categoryId = Guid.NewGuid()
            let flat: YnabCategory list = [
                { Id = YnabCategoryId categoryId; Name = "Kategorie erfunden"; GroupName = "Gruppe erfunden"; Available = None; Hidden = false }
            ]
            let ynab = [ group (Guid.NewGuid()) "Gruppe erfunden" [ entry categoryId "Kategorie erfunden" ] ]
            let probe = PortProbe(false, true)

            runOk "liste-upsert-wirft" (fetchersWith (observation "liste-upsert-1") (fun () -> async.Return (Ok { Categories = flat; Groups = ynab })) (prepareMirrorWith probe.Port))
            |> ignore

            let ledgerGroups = Ledger.Persistence.loadCategoryGroups () |> Async.RunSynchronously
            Expect.equal (Map.tryFind categoryId ledgerGroups) (Some "Gruppe erfunden") "ledger_categories ist geschrieben"
            Expect.equal probe.Calls [ "Load"; "Record"; "Upsert" ] "der Upsert wurde versucht"
            Expect.equal
                probe.Logs
                [ "Kategorienliste im Schatten: fehlt in BB 2, fehlt in YNAB 0, Name 0, Gruppe 0, ausgeblendet 0, Reihenfolge 0"
                  "Kategorienliste: Upsert übersprungen (InvalidOperationException)" ]
                "nur der Typname, nicht die Meldung"

        testCase "wirft die Befüllung beim Start, legt BB das Schema trotzdem an und das Log nennt nur den Typnamen" <| fun () ->
            // Regressionstest (Review zu budgeting-c4t7k): ein Wurf in `seedOn` hielt den Start von BB an, obwohl der
            // erste Spiegel-Lauf die Liste ohnehin füllt. Eigene DB; die Gruppe teilt nur das Server-Log.
            let anchor, _ = isolatedDb ()
            use _anchor = anchor
            anchor.Execute(
                "INSERT INTO ledger_categories (ynab_category_id, name, group_name, updated_at) VALUES ('keine-guid', 'Kaputt', 'Gruppe erfunden', '2026-12-01')"
            )
            |> ignore

            let log = serverLogOf (fun () -> Budgeting.Persistence.initializeBudgetingSchemaOn anchor)

            Expect.stringContains log "Kategorienliste: Befüllung beim Start übersprungen (FormatException)" "nur der Typname"
            Expect.equal (loadOn anchor) { Groups = []; Ungrouped = [] } "die Liste bleibt leer, der Spiegel füllt sie"

        // Regressionstest (Review zu budgeting-h5n8x): der Spiegel-Lauf lud BBs Liste erst nach seinem Abruf. Kam eine
        // Kategorie dazwischen in die Liste (`RefreshMirror` nach dem Anlegen auf der Seite Kategorien), fehlte sie im
        // älteren Abruf und wurde als in YNAB gelöscht markiert; Picker und Seite zeigten sie bis zum nächsten Lauf nicht.
        testCase "kommt eine Kategorie während des Abrufs in die Liste, markiert der Spiegel-Lauf sie nicht als in YNAB gelöscht" <| fun () ->
            let anchor, connect = isolatedDb ()
            use _anchor = anchor
            createSchemaOn anchor
            let kept, a, added = id 41, id 411, id 412
            upsertOn anchor ([ listedGroup kept "Bleibt" 0 ], [ listed a kept "A" 0 ])
            let ynab = [ group kept "Bleibt" [ entry a "A" ] ]
            let fetchAndAdd () =
                async {
                    upsertOn anchor ([ listedGroup kept "Bleibt" 0 ], [ listed a kept "A" 0; listed added kept "Neu" 1 ])
                    return Ok { Categories = []; Groups = ynab }
                }
            let port = { portWith connect with Log = ignore }

            runOk "liste-wettlauf" (fetchersWith (observation "liste-wettlauf-1") fetchAndAdd (prepareMirrorWith port)) |> ignore

            Expect.equal
                (deletedFlags (loadOn anchor))
                ([ kept, false ], [ cid 411, false; cid 412, false ])
                "die während des Abrufs angelegte Kategorie bleibt sichtbar"

        // Derselbe Wettlauf auf dem zweiten Weg: `RefreshMirror` der Seite Kategorien (`refreshMirrorWith`).
        testCase "kommt eine Kategorie während des Abrufs nach dem Schreiben in die Liste, markiert RefreshMirror sie nicht als in YNAB gelöscht" <| fun () ->
            let anchor, connect = isolatedDb ()
            use _anchor = anchor
            createSchemaOn anchor
            let kept, a, added = id 42, id 421, id 422
            upsertOn anchor ([ listedGroup kept "Bleibt" 0 ], [ listed a kept "A" 0 ])
            let ynab = [ group kept "Bleibt" [ entry a "A" ] ]
            let fetchAndAdd () =
                async {
                    upsertOn anchor ([ listedGroup kept "Bleibt" 0 ], [ listed a kept "A" 0; listed added kept "Neu" 1 ])
                    return Ok { Categories = []; Groups = ynab }
                }
            let port = { portWith connect with Log = ignore }

            Server.Budgeting.Categories.refreshMirrorWith fetchAndAdd (fun _ -> async.Return ()) (fun () -> prepareMirrorWith port at)
            |> Async.RunSynchronously

            Expect.equal
                (deletedFlags (loadOn anchor))
                ([ kept, false ], [ cid 421, false; cid 422, false ])
                "die während des Abrufs angelegte Kategorie bleibt sichtbar"

        // Belegt zugleich den Anschluss in `liveMirrorFetchers` (Rückruf `prepareMirrorWith livePort`): mit einem No-op dort
        // bleibt die Liste leer und die Tabelle ohne Zeilen.
        testCase "eine in YNAB umbenannte, verschobene und ausgeblendete Kategorie trägt danach Name, Gruppe und Merkmal, eine nicht mehr gelieferte bleibt als gelöscht" <| fun () ->
            let first, second = Guid.NewGuid(), Guid.NewGuid()
            let moved, dropped = Guid.NewGuid(), Guid.NewGuid()
            let before = [ group first "Gruppe eins" [ entry moved "Vorher"; entry dropped "Verschwindet" ]; group second "Gruppe zwei" [] ]
            let after = [ group first "Gruppe eins" []; group second "Gruppe zwei" [ { entry moved "Nachher" with Hidden = true } ] ]
            let fetchers budget (ynab: YnabListedGroup list) =
                fetchersWith (observation (budget + "-1")) (fun () -> async.Return (Ok { Categories = []; Groups = ynab })) (liveMirrorFetchers "token-erfunden" (YnabBudgetId budget)).PrepareCategoryMirror

            runOk "liste-live-vorher" (fetchers "liste-live-vorher" before) |> ignore
            runOk "liste-live-nachher" (fetchers "liste-live-nachher" after) |> ignore

            use conn = global.Persistence.getConnection ()
            let list = loadOn conn
            let all = (list.Groups |> List.collect (fun g -> g.Categories)) @ list.Ungrouped
            let find categoryId = all |> List.find (fun c -> c.Id = YnabCategoryId categoryId)
            Expect.equal ((find moved).Name, (find moved).GroupId, (find moved).HiddenInYnab) ("Nachher", Some second, true) "neuer Name, neue Gruppe, ausgeblendet"
            Expect.equal (find dropped).Name "Verschwindet" "die nicht mehr gelieferte Zeile bleibt"
            // budgeting-h5n8x: was YNAB nicht mehr liefert, gilt als in YNAB gelöscht.
            Expect.isTrue (find dropped).DeletedInYnab "die nicht mehr gelieferte Zeile gilt als in YNAB gelöscht"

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
    ]

// ============================================
// Was in YNAB fehlt, gilt als gelöscht (budgeting-h5n8x)
// ============================================

[<Tests>]
let missingInYnabTests =
    testList "Kategorienliste: was YNAB nicht mehr liefert, gilt als in YNAB gelöscht" [
        testCase "nach einem Abruf trägt jede fehlende Gruppe und Kategorie das Merkmal, YNABs Zeilen behalten YNABs Wert" <| fun () ->
            let own =
                bbList [
                    listedGroup (id 1) "Bleibt" 0, [ listed (id 11) (id 1) "Geliefert" 0; listed (id 12) (id 1) "Fehlt" 1 ]
                    listedGroup (id 2) "Fehlt ganz" 1, [ listed (id 21) (id 2) "Darin" 0 ]
                ]
            let own = { own with Ungrouped = [ { listed (id 31) (id 9) "Ohne Gruppe" 0 with GroupId = None } ] }
            let ynab = [ group (id 1) "Bleibt" [ entry (id 11) "Geliefert" ] ]

            let groups, categories = rowsAfterFetch (Some own) ynab

            Expect.equal
                groups
                [ listedGroup (id 1) "Bleibt" 0; { listedGroup (id 2) "Fehlt ganz" 1 with DeletedInYnab = true } ]
                "Gruppen"
            Expect.equal
                categories
                [ listed (id 11) (id 1) "Geliefert" 0
                  { listed (id 12) (id 1) "Fehlt" 1 with DeletedInYnab = true }
                  { listed (id 21) (id 2) "Darin" 0 with DeletedInYnab = true }
                  { listed (id 31) (id 9) "Ohne Gruppe" 0 with GroupId = None; DeletedInYnab = true } ]
                "Kategorien"

        testCase "ein Abruf ohne eine einzige Gruppe markiert nichts, ohne lesbare Liste kommt nur YNABs Liste" <| fun () ->
            let own = bbList [ listedGroup (id 1) "Bleibt" 0, [ listed (id 11) (id 1) "Bleibt" 0 ] ]
            let ynab = [ group (id 1) "Bleibt" [] ]
            Expect.equal (rowsAfterFetch (Some own) []) ([], []) "leerer Abruf"
            Expect.equal (rowsAfterFetch None ynab) (listOfYnab ynab) "ohne eigene Liste nichts markiert"

        testCase "der Vergleich meldet fehlt in YNAB nur für noch nicht als gelöscht markierte Zeilen" <| fun () ->
            let own =
                bbList [
                    listedGroup (id 1) "Da" 0,
                    [ listed (id 11) (id 1) "Da" 0
                      listed (id 12) (id 1) "Neu weg" 1
                      { listed (id 13) (id 1) "Längst weg" 2 with DeletedInYnab = true } ]
                    { listedGroup (id 2) "Gruppe längst weg" 1 with DeletedInYnab = true }, []
                    listedGroup (id 3) "Gruppe neu weg" 2, []
                ]
            let rows = compareLists own [ group (id 1) "Da" [ entry (id 11) "Da" ] ]
            Expect.equal
                (rows |> List.filter (fun r -> r.Class = MissingInYnab) |> List.map (fun r -> r.Subject) |> Set.ofList)
                (Set.ofList [ GroupSubject (id 3); CategorySubject (cid 12) ])
                "nur die neu fehlenden"

        testCase "im Spiegel-Lauf wird die fehlende Zeile markiert, der Vergleich meldet sie einmal, YNABs Rückkehr hebt das Merkmal auf" <| fun () ->
            let anchor, connect = isolatedDb ()
            use _anchor = anchor
            createSchemaOn anchor
            let kept, gone = id 1, id 2
            let a, b = id 11, id 12
            upsertOn anchor ([ listedGroup kept "Bleibt" 0; listedGroup gone "Fehlt" 1 ], [ listed a kept "A" 0; listed b kept "B" 1 ])
            let logs = Collections.Generic.List<string>()
            let port = { portWith connect with Log = logs.Add }
            let mirror ynab = mirrorOnce port ynab

            mirror [ group kept "Bleibt" [ entry a "A" ] ]
            Expect.equal
                (deletedFlags (loadOn anchor))
                ([ kept, false; gone, true ], [ YnabCategoryId a, false; YnabCategoryId b, true ])
                "Gruppe und Kategorie sind als gelöscht markiert"
            mirror [ group kept "Bleibt" [ entry a "A" ] ]
            mirror [ group kept "Bleibt" [ entry a "A"; entry b "B" ] ]

            Expect.equal
                (List.ofSeq logs)
                [ "Kategorienliste im Schatten: fehlt in BB 0, fehlt in YNAB 2, Name 0, Gruppe 0, ausgeblendet 0, Reihenfolge 0"
                  "Kategorienliste im Schatten: fehlt in BB 0, fehlt in YNAB 0, Name 0, Gruppe 0, ausgeblendet 0, Reihenfolge 0"
                  "Kategorienliste im Schatten: fehlt in BB 0, fehlt in YNAB 0, Name 0, Gruppe 0, ausgeblendet 0, Reihenfolge 0" ]
                "fehlt in YNAB nur im ersten Lauf"
            Expect.equal
                (deletedFlags (loadOn anchor))
                ([ kept, false; gone, true ], [ YnabCategoryId a, false; YnabCategoryId b, false ])
                "liefert YNAB die Kategorie wieder, gilt YNABs Wert"

        testCase "wirft im Spiegel-Lauf der Vergleich, markiert der Upsert die im Abruf fehlende Kategorie trotzdem" <| fun () ->
            let kept, a, gone = id 51, id 511, id 512
            let own = bbList [ listedGroup kept "Bleibt" 0, [ listed a kept "A" 0; listed gone kept "Fehlt" 1 ] ]
            let upserts = Collections.Generic.List<ListedGroup list * ListedCategory list>()
            let logs = Collections.Generic.List<string>()
            let port: MirrorPort =
                { Load = fun () -> async.Return own
                  Upsert = fun rows -> async { upserts.Add rows }
                  Record = fun _ _ -> async { return raise (InvalidOperationException "Vergleich nicht schreibbar (simuliert)") }
                  Log = logs.Add }

            mirrorOnce port [ group kept "Bleibt" [ entry a "A" ] ]

            Expect.equal
                (List.ofSeq upserts)
                [ [ listedGroup kept "Bleibt" 0 ], [ listed a kept "A" 0; { listed gone kept "Fehlt" 1 with DeletedInYnab = true } ] ]
                "der Upsert markiert die fehlende Kategorie"
            Expect.equal
                (List.ofSeq logs)
                [ "Kategorienliste: Schattenvergleich übersprungen (InvalidOperationException)" ]
                "nur der Typname"

        testCase "im Spiegel-Lauf markiert ein Abruf ohne Gruppen nichts" <| fun () ->
            let anchor, connect = isolatedDb ()
            use _anchor = anchor
            createSchemaOn anchor
            upsertOn anchor ([ listedGroup (id 1) "Bleibt" 0 ], [ listed (id 11) (id 1) "A" 0 ])
            let port = { portWith connect with Log = ignore }

            mirrorOnce port []

            Expect.equal (deletedFlags (loadOn anchor)) ([ id 1, false ], [ cid 11, false ]) "nichts markiert"
    ]

// ============================================
// Was Auswahl und Seite Kategorien aus der Liste anbieten (budgeting-h5n8x)
// ============================================

/// Eine Liste mit jedem Fall: interne Kategorien, ausgeblendet, gelöscht, gelöschte und ausgeblendete Gruppe, die
/// Gruppe der Kreditkarten und eine Kategorie ohne Gruppe.
let private everyCase : CategoryList =
    let inGroup groupId n name = listed (id n) groupId name 0
    let list =
        bbList [
            listedGroup (id 1) "Internal Master Category" 0,
            [ { inGroup (id 1) 11 "Inflow: Ready to Assign" with Kind = ReadyToAssign }
              { inGroup (id 1) 12 "Uncategorized" with Kind = Uncategorized }
              { inGroup (id 1) 13 "Deferred Income SubCategory" with Kind = OtherInternal } ]
            listedGroup (id 2) "Alltag" 1,
            [ inGroup (id 2) 21 "Lebensmittel"
              { inGroup (id 2) 22 "Ausgeblendet" with HiddenInYnab = true }
              { inGroup (id 2) 23 "Gelöscht" with DeletedInYnab = true } ]
            { listedGroup (id 3) "Gelöschte Gruppe" 2 with DeletedInYnab = true }, [ inGroup (id 3) 31 "In gelöschter Gruppe" ]
            listedGroup (id 4) "Credit Card Payments" 3, [ inGroup (id 4) 41 "Visa" ]
            { listedGroup (id 5) "Ausgeblendete Gruppe" 4 with HiddenInYnab = true }, [ inGroup (id 5) 51 "In ausgeblendeter Gruppe" ]
        ]
    { list with Ungrouped = [ { listed (id 61) (id 9) "Ohne Gruppe" 0 with GroupId = None } ] }

[<Tests>]
let selectionTests =
    testList "Kategorienliste: was Auswahl und Seite Kategorien anbieten" [
        testCase "eine Auswahl bietet Normal und Ready to Assign an, nichts in YNAB Gelöschtes, ohne Gruppe am Ende" <| fun () ->
            Expect.equal
                (selectableCategories everyCase |> List.map (fun (g, c) -> g |> Option.map (fun g -> g.Name), c.Name, c.HiddenInYnab))
                [ Some "Internal Master Category", "Inflow: Ready to Assign", false
                  Some "Alltag", "Lebensmittel", false
                  Some "Alltag", "Ausgeblendet", true
                  Some "Credit Card Payments", "Visa", false
                  Some "Ausgeblendete Gruppe", "In ausgeblendeter Gruppe", false
                  None, "Ohne Gruppe", false ]
                "die Einträge in der Folge der Liste"

        testCase "die Seite Kategorien zeigt nur sichtbare, nicht gelöschte Gruppen und Kategorien der Art Normal" <| fun () ->
            Expect.equal
                (categoryPageGroups everyCase)
                [ { Id = id 2; Name = "Alltag"; Categories = [ { Id = id 21; Name = "Lebensmittel" } ] } ]
                "nur Alltag mit Lebensmittel"
    ]
