/// Baustein für Tests zu Deaktivieren und Reihenfolge der Kategorien (budgeting-sn2sn): eine eigene In-Memory-Datenbank
/// mit `events`, `budget_category_layout`, BBs Kategorienliste (budgeting-h5n8x) und den Kassenbuch-Tabellen samt
/// `ledger_categories` (Schreibwege der Seite Kategorien, budgeting-w6s2a), getrennt von der gemeinsamen
/// Testdatenbank. Die erste Verbindung hält sie am Leben, `connect` liefert je Aufruf eine neue.
module CategoryLayoutFixture

open Microsoft.Data.Sqlite
open Server.Budgeting.CategoryList

/// Eine Kategorie einer Gruppe in den Tests (bis ynab-sync-h9s8f ein Typ des YNAB-Clients).
type TestCategory = { Id: System.Guid; Name: string }

/// Eine Gruppe mit ihren Kategorien in den Tests (bis ynab-sync-h9s8f ein Typ des YNAB-Clients).
type TestCategoryGroup = { Id: System.Guid; Name: string; Categories: TestCategory list }

let isolated () : SqliteConnection * (unit -> SqliteConnection) =
    let connectionString = $"Data Source=category-layout-{System.Guid.NewGuid():N};Mode=Memory;Cache=Shared"
    let anchor = new SqliteConnection(connectionString)
    anchor.Open()
    EventStore.createSchemaOn anchor
    Server.UserStore.createSchemaOn anchor
    Budgeting.Persistence.createCategoryLayoutSchemaOn anchor
    // Der gespeicherte Stand eines Monats (Deaktivieren und Picker lesen Verfügbar daraus).
    Budgeting.Persistence.createYnabMonthSnapshotSchemaOn anchor
    Budgeting.Persistence.createYnabFrameSchemaOn anchor
    // Seite Kategorien und Picker lesen BBs Kategorienliste (budgeting-h5n8x).
    createSchemaOn anchor
    // Die Schreibwege der Seite Kategorien ziehen `ledger_categories` nach (budgeting-w6s2a).
    Ledger.Persistence.createLedgerSchemaOn anchor
    anchor, (fun () -> new SqliteConnection(connectionString))

/// Schreibt die Gruppen der Seite Kategorien als sichtbare Gruppen mit Kategorien der Art `Normal` in BBs
/// Kategorienliste, in ihrer Folge (wiederholbar per Upsert).
let fillList (connect: unit -> SqliteConnection) (groups: TestCategoryGroup list) : unit =
    use conn = connect ()
    upsertOn
        conn
        (groups |> List.mapi (fun i g -> { Id = g.Id; Name = g.Name; Position = i; HiddenInYnab = false; DeletedInYnab = false }),
         groups
         |> List.collect (fun g ->
             g.Categories
             |> List.mapi (fun i c ->
                 { Id = Shared.Domain.YnabCategoryId c.Id
                   GroupId = Some g.Id
                   Name = c.Name
                   Kind = Normal
                   Position = i
                   HiddenInYnab = false
                   DeletedInYnab = false })))
