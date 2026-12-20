module Tests.CategoryListTests

// Die Kategorienliste in BB (budgeting-c4t7k, ADR 0111): Anlage und Upsert (eigene In-Memory-DB) und was Auswahl und
// Seite Kategorien aus der Liste anbieten (rein). Spiegel, Schattenvergleich und Befüllung beim Start sind mit
// budgeting-tehy1 entfallen. Alle Namen und Ids sind erfunden.

open System
open Expecto
open Dapper
open Microsoft.Data.Sqlite
open Shared.Domain
open Server.Budgeting.CategoryList

let private id (n: int) = Guid.Parse(sprintf "0c47c000-0000-7000-8000-%012d" n)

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

let private bbList (groups: (ListedGroup * ListedCategory list) list) : CategoryList =
    { Groups = groups |> List.map (fun (g, cs) -> { Group = g; Categories = cs }); Ungrouped = [] }

// ============================================
// Anlage und Upsert (eigene In-Memory-DB)
// ============================================

let private isolatedDb () =
    let anchor, connect = BudgetEventsFixture.isolatedDb ()
    Ledger.Persistence.createLedgerSchemaOn anchor
    anchor, connect

let private countOf (conn: SqliteConnection) (table: string) =
    match table with
    | "groups" -> conn.ExecuteScalar<int64>("SELECT COUNT(*) FROM budget_category_list_groups")
    | _ -> conn.ExecuteScalar<int64>("SELECT COUNT(*) FROM budget_category_list_categories")

[<Tests>]
let storageTests =
    testList "Kategorienliste: Anlage und Upsert" [
        testCase "zweimal angelegt und gleich geschrieben gibt keinen Fehler und keinen doppelten Eintrag" <| fun () ->
            let anchor, _ = isolatedDb ()
            use _anchor = anchor
            let rows = [ listedGroup (id 1) "Erste" 0 ], [ listed (id 11) (id 1) "A" 0 ]

            createSchemaOn anchor
            upsertOn anchor rows
            createSchemaOn anchor
            upsertOn anchor rows

            Expect.equal (countOf anchor "groups") 1L "eine Gruppe"
            Expect.equal (countOf anchor "categories") 1L "eine Kategorie"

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
    ]

// ============================================
// Was Auswahl und Seite Kategorien aus der Liste anbieten (budgeting-h5n8x)
// ============================================

/// Eine Liste mit jedem Fall: interne Kategorien, in YNAB ausgeblendet, gelöscht, gelöschte und ausgeblendete Gruppe,
/// die Gruppe der Kreditkarten und eine Kategorie ohne Gruppe.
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

        // budgeting-tehy1: das Merkmal „ausgeblendet“ aus YNAB filtert die Seite nicht mehr.
        testCase "die Seite Kategorien zeigt nicht gelöschte Gruppen und Kategorien der Art Normal, auch in YNAB ausgeblendete" <| fun () ->
            Expect.equal
                (categoryPageGroups everyCase)
                [ { Id = id 2
                    Name = "Alltag"
                    Categories = [ { Id = id 21; Name = "Lebensmittel" }; { Id = id 22; Name = "Ausgeblendet" } ] }
                  { Id = id 5; Name = "Ausgeblendete Gruppe"; Categories = [ { Id = id 51; Name = "In ausgeblendeter Gruppe" } ] } ]
                "Alltag mit Lebensmittel und Ausgeblendet, die ausgeblendete Gruppe"
    ]
