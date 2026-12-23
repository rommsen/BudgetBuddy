/// Die Kategorienliste in BB (Context `budgeting`, budgeting-c4t7k, ADR 0111 Punkt 1 bis 4): Gruppen und Kategorien als
/// eigener Zustand (ADR 0083, kein Ereignis). Die Ids sind YNABs Ids (ADR 0111 Punkt 2). Geschrieben wird die Liste nur
/// noch von der Seite Kategorien (`upsertInTransaction`); Spiegel, Schattenvergleich und Befüllung beim Start sind mit
/// ADR 0119 entfallen (ledger-wy10y, budgeting-tehy1).
/// „Deaktiviert“ und BBs eigene Reihenfolge bleiben in `budget_category_layout` und `budget_category_group_layout`.
/// Leser sind seit budgeting-h5n8x die Kategorie-Picker (`selectableCategories`), die Seite Kategorien
/// (`categoryPageGroups`) und die Regeln; Bob folgt mit ledger-b3q6w.
module Server.Budgeting.CategoryList

open System
open Microsoft.Data.Sqlite
open Dapper
open Shared.Domain

module Core = global.Persistence

// ============================================
// Typen
// ============================================

/// Die Art einer Kategorie (ADR 0111 Punkt 3). `ReadyToAssign` und `Uncategorized` gibt es je genau einmal.
type CategoryKind =
    | Normal
    | ReadyToAssign
    | Uncategorized
    | OtherInternal

/// Eine Gruppe der Liste. `HiddenInYnab` und `DeletedInYnab` sind YNABs Merkmale aus der Zeit des Spiegels. Beim
/// Umschalten auf „ohne YNAB“ setzte BB `HiddenInYnab` überall auf falsch (ynab-sync-f21nv); seitdem schreibt es
/// niemand mehr und kein Leser filtert danach (budgeting-tehy1), `DeletedInYnab` bleibt, wie es war. Die Id
/// bleibt ein nacktes `Guid`: für YNABs Gruppen-Id gibt es keinen eigenen Typ (auch `CategorySave` und
/// `CategoryGroupSave` in `Shared.Budgeting` führen sie als `Guid`).
type ListedGroup = { Id: Guid; Name: string; Position: int; HiddenInYnab: bool; DeletedInYnab: bool }

/// Eine Kategorie der Liste. `GroupId` fehlt nur bei einer Kategorie, die beim Befüllen allein aus `ledger_categories`
/// kam und deren Gruppe BB nicht kennt.
type ListedCategory = {
    Id: YnabCategoryId
    GroupId: Guid option
    Name: string
    Kind: CategoryKind
    Position: int
    HiddenInYnab: bool
    DeletedInYnab: bool
}

/// Eine Kategorie der Seite Kategorien: Id und Name (`categoryPageGroups`).
type PageCategory = { Id: Guid; Name: string }

/// Eine Gruppe der Seite Kategorien: Id, Name und die sichtbaren Kategorien in der Folge der Liste, ohne BBs Zustand
/// (budgeting-nyx75). Erst `Categories.arrangeGroups` macht daraus mit BBs Zustand eine `ManagedCategoryGroup`.
type PageGroup = { Id: Guid; Name: string; Categories: PageCategory list }

/// Die Gruppe der Kreditkarten-Zahlungen, die die Seite Kategorien nicht zeigt (Name wie in YNAB).
[<Literal>]
let CreditCardPaymentsGroupName = "Credit Card Payments"

/// Eine Gruppe mit ihren Kategorien in der Reihenfolge der Liste.
type CategoryListGroup = { Group: ListedGroup; Categories: ListedCategory list }

/// Die Lesesicht der Liste: Gruppen in ihrer Reihenfolge, je Gruppe die Kategorien, dazu Kategorien ohne bekannte
/// Gruppe.
type CategoryList = { Groups: CategoryListGroup list; Ungrouped: ListedCategory list }

// ============================================
// Reine Funktionen
// ============================================

/// Die Kategorien, die eine Auswahl anbieten kann (budgeting-h5n8x, ADR 0111 Punkt 3 und 5): Art `Normal` und die eine
/// `ReadyToAssign`, ohne in YNAB gelöschte und ohne Kategorien einer in YNAB gelöschten Gruppe. In YNAB ausgeblendete
/// bleiben drin. Je Kategorie ihre Gruppe, in der Folge der Liste, Kategorien ohne Gruppe am Ende. BBs Deaktivieren
/// wirkt hier nicht: das entscheidet der Leser (Picker ja, Regeln nein).
let selectableCategories (list: CategoryList) : (ListedGroup option * ListedCategory) list =
    let offered (c: ListedCategory) =
        not c.DeletedInYnab
        && (match c.Kind with
            | Normal | ReadyToAssign -> true
            | Uncategorized | OtherInternal -> false)
    (list.Groups
     |> List.filter (fun g -> not g.Group.DeletedInYnab)
     |> List.collect (fun g -> g.Categories |> List.filter offered |> List.map (fun c -> Some g.Group, c)))
    @ (list.Ungrouped |> List.filter offered |> List.map (fun c -> None, c))

/// Die Gruppen der Seite Kategorien aus der Liste (budgeting-h5n8x): ohne gelöschte Gruppen und Kategorien, ohne
/// Kategorien mit Art ungleich `Normal`, ohne YNABs interne Gruppe und ohne die Gruppe der Kreditkarten-Zahlungen. Das
/// Merkmal „ausgeblendet“ aus YNAB filtert nicht mehr (budgeting-tehy1). Folge der Liste; BBs Zustand trägt erst
/// `Categories.arrangeGroups` ein.
let categoryPageGroups (list: CategoryList) : PageGroup list =
    list.Groups
    |> List.filter (fun g ->
        not g.Group.DeletedInYnab
        && g.Group.Name <> internalMasterGroupName
        && g.Group.Name <> CreditCardPaymentsGroupName)
    |> List.map (fun g ->
        { Id = g.Group.Id
          Name = g.Group.Name
          Categories =
            g.Categories
            |> List.filter (fun c -> c.Kind = Normal && not c.DeletedInYnab)
            |> List.map (fun c ->
                let (YnabCategoryId id) = c.Id
                ({ Id = id; Name = c.Name } : PageCategory)) })

// ============================================
// Speicherformat
// ============================================

let private kindText =
    function
    | Normal -> "Normal"
    | ReadyToAssign -> "ReadyToAssign"
    | Uncategorized -> "Uncategorized"
    | OtherInternal -> "OtherInternal"

let private kindOfText =
    function
    | "Normal" -> Normal
    | "ReadyToAssign" -> ReadyToAssign
    | "Uncategorized" -> Uncategorized
    | "OtherInternal" -> OtherInternal
    | unknown -> failwith $"Unbekannte Art einer Kategorie: {unknown}"

// ============================================
// Persistenz
// ============================================

/// Legt die Liste (`budget_category_list_groups`, `budget_category_list_categories`) an. Zustand, kein Ereignis
/// (ADR 0083). Wiederholbar. Die Tabellen des früheren Schattenvergleichs (`category_list_comparisons`,
/// `category_list_comparison_runs`) legt BB nicht mehr an; wo sie stehen, bleiben sie (ADR 0119 Punkt 3).
let createSchemaOn (conn: SqliteConnection) : unit =
    conn.Execute(
        """CREATE TABLE IF NOT EXISTS budget_category_list_groups (
               group_id        TEXT    NOT NULL PRIMARY KEY,
               name            TEXT    NOT NULL,
               position        INTEGER NOT NULL,
               hidden_in_ynab  INTEGER NOT NULL,
               deleted_in_ynab INTEGER NOT NULL
           );
           CREATE TABLE IF NOT EXISTS budget_category_list_categories (
               category_id     TEXT    NOT NULL PRIMARY KEY,
               group_id        TEXT,
               name            TEXT    NOT NULL,
               kind            TEXT    NOT NULL,
               position        INTEGER NOT NULL,
               hidden_in_ynab  INTEGER NOT NULL,
               deleted_in_ynab INTEGER NOT NULL
           )"""
    )
    |> ignore

let private flagValue (value: bool) = if value then 1L else 0L

/// Schreibt Gruppen und Kategorien per Upsert in der Transaktion `tx` des Aufrufers: neue Ids kommen dazu, Name,
/// Gruppe, Art, Position und die Merkmale werden nachgezogen. Keine Zeile wird gelöscht. Die Schreibwege der Seite
/// Kategorien schreiben so Liste und `ledger_categories` in einer Transaktion (budgeting-w6s2a).
let upsertInTransaction (conn: SqliteConnection) (tx: SqliteTransaction) (groups: ListedGroup list, categories: ListedCategory list) : unit =
    for g in groups do
        conn.Execute(
            """INSERT INTO budget_category_list_groups (group_id, name, position, hidden_in_ynab, deleted_in_ynab)
               VALUES (@id, @name, @position, @hidden, @deleted)
               ON CONFLICT (group_id) DO UPDATE SET
                   name = excluded.name, position = excluded.position,
                   hidden_in_ynab = excluded.hidden_in_ynab, deleted_in_ynab = excluded.deleted_in_ynab""",
            {| id = string g.Id
               name = g.Name
               position = int64 g.Position
               hidden = flagValue g.HiddenInYnab
               deleted = flagValue g.DeletedInYnab |},
            tx
        )
        |> ignore
    for c in categories do
        conn.Execute(
            """INSERT INTO budget_category_list_categories
                   (category_id, group_id, name, kind, position, hidden_in_ynab, deleted_in_ynab)
               VALUES (@id, @groupId, @name, @kind, @position, @hidden, @deleted)
               ON CONFLICT (category_id) DO UPDATE SET
                   group_id = excluded.group_id, name = excluded.name, kind = excluded.kind,
                   position = excluded.position, hidden_in_ynab = excluded.hidden_in_ynab,
                   deleted_in_ynab = excluded.deleted_in_ynab""",
            {| id = (let (YnabCategoryId id) = c.Id in string id)
               groupId = c.GroupId |> Option.map string |> Option.toObj
               name = c.Name
               kind = kindText c.Kind
               position = int64 c.Position
               hidden = flagValue c.HiddenInYnab
               deleted = flagValue c.DeletedInYnab |},
            tx
        )
        |> ignore

/// `upsertInTransaction` in einer eigenen Transaktion.
let upsertOn (conn: SqliteConnection) (rows: ListedGroup list * ListedCategory list) : unit =
    if conn.State <> Data.ConnectionState.Open then
        conn.Open()
    use tx = conn.BeginTransaction()
    upsertInTransaction conn tx rows
    tx.Commit()

[<CLIMutable>]
type private ListGroupRow = {
    group_id: string
    name: string
    position: int64
    hidden_in_ynab: int64
    deleted_in_ynab: int64
}

[<CLIMutable>]
type private ListCategoryRow = {
    category_id: string
    group_id: string option
    name: string
    kind: string
    position: int64
    hidden_in_ynab: int64
    deleted_in_ynab: int64
}

/// Der Lesezugriff (ADR 0111 Punkt 5): Gruppen mit ihren Kategorien in der Reihenfolge der Liste, dazu die Art.
/// Kategorien ohne Gruppe in der Liste stehen in `Ungrouped`. Aufrufer ist `loadWith`.
let loadOn (conn: SqliteConnection) : CategoryList =
    let groups =
        conn.Query<ListGroupRow>(
            "SELECT group_id, name, position, hidden_in_ynab, deleted_in_ynab FROM budget_category_list_groups ORDER BY position, name"
        )
        |> Seq.map (fun r ->
            { Id = Guid.Parse r.group_id
              Name = r.name
              Position = int r.position
              HiddenInYnab = r.hidden_in_ynab <> 0L
              DeletedInYnab = r.deleted_in_ynab <> 0L })
        |> List.ofSeq
    let categories =
        conn.Query<ListCategoryRow>(
            """SELECT category_id, group_id, name, kind, position, hidden_in_ynab, deleted_in_ynab
               FROM budget_category_list_categories ORDER BY position, name"""
        )
        |> Seq.map (fun r ->
            { Id = YnabCategoryId (Guid.Parse r.category_id)
              GroupId = r.group_id |> Option.map Guid.Parse
              Name = r.name
              Kind = kindOfText r.kind
              Position = int r.position
              HiddenInYnab = r.hidden_in_ynab <> 0L
              DeletedInYnab = r.deleted_in_ynab <> 0L })
        |> List.ofSeq
    let groupIds = groups |> List.map (fun g -> g.Id) |> Set.ofList
    { Groups =
        groups
        |> List.map (fun g -> { Group = g; Categories = categories |> List.filter (fun c -> c.GroupId = Some g.Id) })
      Ungrouped =
        categories
        |> List.filter (fun c -> c.GroupId |> Option.forall (fun id -> not (groupIds.Contains id))) }

/// Die heutigen Namen aller Kategorien der Liste, auch deaktivierter, interner und in YNAB gelöschter.
let loadCategoryNamesOn (conn: SqliteConnection) : Map<Guid, string> =
    let list = loadOn conn
    (list.Groups |> List.collect (fun g -> g.Categories)) @ list.Ungrouped
    |> List.map (fun c -> (let (YnabCategoryId id) = c.Id in id), c.Name)
    |> Map.ofList

/// Die Meldung, wenn BBs Kategorienliste nicht lesbar ist. Die Ursache bleibt im Server-Log.
[<Literal>]
let CategoryListUnreadableText = "Kategorienliste nicht lesbar."

/// `loadOn` über `connect` für die Leser (budgeting-h5n8x): eine Ausnahme kommt als `CategoryListUnreadableText`, das
/// Server-Log nennt nur ihren Typnamen.
let loadWith (connect: unit -> SqliteConnection) : Async<Result<CategoryList, string>> =
    async {
        try
            use conn = connect ()
            return Ok (loadOn conn)
        with ex ->
            eprintfn "Kategorienliste lesen gescheitert (%s)" (ex.GetType().Name)
            return Error CategoryListUnreadableText
    }
