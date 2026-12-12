/// Die Kategorienliste in BB (Context `budgeting`, budgeting-c4t7k, ADR 0111 Punkt 1 bis 4): Gruppen und Kategorien als
/// eigener Zustand (ADR 0083, kein Ereignis). Die Ids sind YNABs Ids (ADR 0111 Punkt 2). Beim Start füllt `seedOn` die
/// Liste einmal aus dem, was BB schon hält. Jeder Spiegel-Lauf vergleicht zuerst YNABs Liste mit BBs Liste im Schatten
/// (Zeilen in `category_list_comparisons`, eine Log-Zeile) und zieht danach die Liste per Upsert nach; keine Zeile wird
/// gelöscht; was YNAB nach einem erfolgreichen Abruf nicht mehr liefert, gilt als in YNAB gelöscht (budgeting-h5n8x).
/// „Deaktiviert“ und BBs eigene Reihenfolge bleiben in `budget_category_layout` und `budget_category_group_layout`.
/// Leser sind seit budgeting-h5n8x die Kategorie-Picker (`selectableCategories`), die Seite Kategorien
/// (`categoryPageGroups`) und die Regeln; Bob folgt mit ledger-b3q6w. Die Datei steht vor `Ledger/CommandHandlers.fs`,
/// weil `liveMirrorFetchers` dort `prepareMirrorWith livePort` als Rückruf des Spiegel-Laufs anschließt; der
/// Spiegel-Lauf selbst kennt nur den Rückruf.
module Server.Budgeting.CategoryList

open System
open Microsoft.Data.Sqlite
open Dapper
open Shared.Domain
open Server.YnabClient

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

/// Eine Gruppe der Liste. `HiddenInYnab` und `DeletedInYnab` sind YNABs Merkmale, die der Spiegel nachzieht. Beim
/// Umschalten auf „ohne YNAB“ setzt BB `HiddenInYnab` überall auf falsch (`clearHiddenInYnabInTransaction`,
/// ynab-sync-f21nv); danach schreibt es niemand mehr, `DeletedInYnab` bleibt, wie es war. Die Id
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

/// Eine Gruppe mit ihren Kategorien in der Reihenfolge der Liste.
type CategoryListGroup = { Group: ListedGroup; Categories: ListedCategory list }

/// Die Lesesicht der Liste: Gruppen in ihrer Reihenfolge, je Gruppe die Kategorien, dazu Kategorien ohne bekannte
/// Gruppe.
type CategoryList = { Groups: CategoryListGroup list; Ungrouped: ListedCategory list }

/// Die Klassen des Schattenvergleichs (ADR 0111 Punkt 4).
type ComparisonClass =
    | MissingInBb
    | MissingInYnab
    | NameDiffers
    | GroupDiffers
    | HiddenDiffers
    | OrderDiffers

/// Worauf sich eine Zeile des Vergleichs bezieht: eine Kategorie, eine Gruppe (bei `OrderDiffers` die Folge ihrer
/// Kategorien) oder die Folge der Gruppen.
type ComparisonSubject =
    | CategorySubject of YnabCategoryId
    | GroupSubject of Guid
    | GroupSequence

/// Eine Zeile des Schattenvergleichs. Die Werte stehen nur bei Name, Gruppe und ausgeblendet.
type CategoryListComparison = {
    Subject: ComparisonSubject
    Class: ComparisonClass
    BbValue: string option
    YnabValue: string option
}

/// Eine Kategorie des jüngsten YNAB-Monats (`ynab_month_snapshot_categories`), Quelle der einmaligen Befüllung.
type SnapshotCategory = {
    Id: Guid
    Name: string
    GroupName: string
    GroupId: Guid option
    Hidden: bool
    Deleted: bool
    Internal: bool
}

/// Eine Kategorie aus `ledger_categories` (Id, Name, Gruppenname).
type LedgerCategory = { Id: Guid; Name: string; GroupName: string }

// ============================================
// Reine Funktionen
// ============================================

/// Die Arten einer Folge von Kategorien (intern ja oder nein, Name), in derselben Folge. Eine nicht interne Kategorie
/// ist `Normal`, auch mit dem Namen einer internen. Eine zweite interne „Inflow: Ready to Assign“ oder „Uncategorized“
/// wird `OtherInternal`, damit es beide Arten je genau einmal gibt.
let assignKinds (categories: (bool * string) list) : CategoryKind list =
    categories
    |> List.mapFold
        (fun (seen: Set<CategoryKind>) (isInternal, name) ->
            let kind =
                if not isInternal then Normal
                elif name = readyToAssignCategoryName then ReadyToAssign
                elif name = Server.Budgeting.Domain.UncategorizedCategoryName then Uncategorized
                else OtherInternal
            match kind with
            | ReadyToAssign | Uncategorized when seen.Contains kind -> OtherInternal, seen
            | ReadyToAssign | Uncategorized -> kind, seen.Add kind
            | _ -> kind, seen)
        Set.empty
    |> fst

/// YNABs Liste als Zeilen der Liste: Position der Gruppe in YNABs Folge, Position der Kategorie in ihrer Gruppe, die
/// Art aus `internal` und Name.
let listOfYnab (groups: YnabListedGroup list) : ListedGroup list * ListedCategory list =
    let listedGroups =
        groups
        |> List.mapi (fun i g ->
            { Id = g.Id; Name = g.Name; Position = i; HiddenInYnab = g.Hidden; DeletedInYnab = g.Deleted })
    let placed =
        groups |> List.collect (fun g -> g.Categories |> List.mapi (fun i c -> g.Id, i, c))
    let kinds = placed |> List.map (fun (_, _, c) -> c.Internal, c.Name) |> assignKinds
    let categories =
        List.map2
            (fun (groupId, position, (c: YnabListedCategoryEntry)) kind ->
                { Id = YnabCategoryId c.Id
                  GroupId = Some groupId
                  Name = c.Name
                  Kind = kind
                  Position = position
                  HiddenInYnab = c.Hidden
                  DeletedInYnab = c.Deleted })
            placed
            kinds
    listedGroups, categories

/// Die einmalige Befüllung aus dem, was BB hält: die Kategorien des jüngsten YNAB-Monats (Name, Gruppe, Merkmale), die
/// Platzierung (Gruppe und Kategorie in YNABs Folge) und `ledger_categories` für Kategorien, die im Monat fehlen.
/// Gruppen stehen in der Folge der Platzierung, danach die übrigen in der Folge des Monats; eine Gruppe ohne Namen im
/// Monat fehlt. Kategorien ohne Platzierung stehen nach den platzierten ihrer Gruppe. Eine nur im Kassenbuch bekannte
/// Kategorie steht am Ende der Gruppe gleichen Namens, sonst ohne Gruppe. Die Merkmale einer Gruppe sind unbekannt
/// und gelten als `false`, bis der nächste Spiegel-Lauf sie nachzieht.
let seedList
    (snapshot: SnapshotCategory list)
    (placements: (Guid * Guid) list)
    (ledger: LedgerCategory list)
    : ListedGroup list * ListedCategory list =
    let placementGroupOf = placements |> List.map (fun (g, c) -> c, g) |> Map.ofList
    let groupOf (c: SnapshotCategory) = c.GroupId |> Option.orElse (Map.tryFind c.Id placementGroupOf)
    let groupNames =
        snapshot
        |> List.choose (fun c -> groupOf c |> Option.map (fun g -> g, c.GroupName))
        |> List.distinctBy fst
        |> Map.ofList
    let groupIds =
        (placements |> List.map fst) @ (snapshot |> List.choose groupOf)
        |> List.distinct
        |> List.filter groupNames.ContainsKey
    let groups =
        groupIds
        |> List.mapi (fun i id ->
            { Id = id; Name = groupNames[id]; Position = i; HiddenInYnab = false; DeletedInYnab = false })
    let placementRank = placements |> List.mapi (fun i (_, c) -> c, i) |> Map.ofList
    let snapshotIds = snapshot |> List.map (fun c -> c.Id) |> Set.ofList
    // Die Folge aller Kategorien: je Gruppe die platzierten in YNABs Folge, dann die übrigen in der Folge des Monats.
    let fromSnapshot =
        snapshot
        |> List.mapi (fun i c -> i, c)
        |> List.sortBy (fun (i, c) ->
            match Map.tryFind c.Id placementRank with
            | Some rank -> 0, rank
            | None -> 1, i)
        |> List.map (fun (_, c) -> groupOf c |> Option.filter groupNames.ContainsKey, c.Name, c.Internal, c.Id, c.Hidden, c.Deleted)
    let groupByName name = groups |> List.tryFind (fun g -> g.Name = name) |> Option.map (fun g -> g.Id)
    let fromLedger =
        ledger
        |> List.filter (fun c -> not (snapshotIds.Contains c.Id))
        |> List.map (fun c -> groupByName c.GroupName, c.Name, c.GroupName = internalMasterGroupName, c.Id, false, false)
    let all = fromSnapshot @ fromLedger
    let kinds = all |> List.map (fun (_, name, isInternal, _, _, _) -> isInternal, name) |> assignKinds
    let categories =
        List.map2 (fun (groupId, name, _, id, hidden, deleted) kind -> groupId, name, id, hidden, deleted, kind) all kinds
        |> List.groupBy (fun (groupId, _, _, _, _, _) -> groupId)
        |> List.collect (fun (_, inGroup) ->
            inGroup
            |> List.mapi (fun i (groupId, name, id, hidden, deleted, kind) ->
                { Id = YnabCategoryId id
                  GroupId = groupId
                  Name = name
                  Kind = kind
                  Position = i
                  HiddenInYnab = hidden
                  DeletedInYnab = deleted }))
    groups, categories

/// Die Zeilen des Upserts nach einem erfolgreichen Abruf (budgeting-h5n8x): YNABs Liste (`listOfYnab`) und dazu jede
/// Gruppe und Kategorie aus BBs Liste (`own`), die im Abruf fehlt und noch nicht als gelöscht markiert ist, mit dem
/// Merkmal „in YNAB gelöscht“; Name, Gruppe, Art und Position bleiben. Liefert YNAB eine Zeile wieder, gilt YNABs Wert.
/// `own` ist BBs Liste von vor dem Abruf (`prepareMirrorWith`): was erst während des Abrufs in die Liste kam, kann der
/// ältere Abruf nicht kennen und wird deshalb nicht markiert. Ein Abruf ohne eine einzige Gruppe markiert nichts,
/// ebenso ohne lesbare eigene Liste (`None`).
let rowsAfterFetch (own: CategoryList option) (ynab: YnabListedGroup list) : ListedGroup list * ListedCategory list =
    let groups, categories = listOfYnab ynab
    match own with
    | Some own when not ynab.IsEmpty ->
        let groupIds = groups |> List.map (fun g -> g.Id) |> Set.ofList
        let categoryIds = categories |> List.map (fun c -> c.Id) |> Set.ofList
        let missingGroups =
            own.Groups
            |> List.map (fun g -> g.Group)
            |> List.filter (fun g -> not g.DeletedInYnab && not (groupIds.Contains g.Id))
            |> List.map (fun g -> { g with DeletedInYnab = true })
        let missingCategories =
            (own.Groups |> List.collect (fun g -> g.Categories)) @ own.Ungrouped
            |> List.filter (fun c -> not c.DeletedInYnab && not (categoryIds.Contains c.Id))
            |> List.map (fun c -> { c with DeletedInYnab = true })
        groups @ missingGroups, categories @ missingCategories
    | _ -> groups, categories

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

/// Die Gruppen der Seite Kategorien aus der Liste (budgeting-h5n8x), mit denselben Filtern wie früher YNABs Antwort
/// auf `GET /categories`: ohne gelöschte und ausgeblendete Gruppen und Kategorien, ohne Kategorien mit
/// Art ungleich `Normal`, ohne YNABs interne Gruppe und ohne die Gruppe der Kreditkarten-Zahlungen. Folge der Liste;
/// BBs Zustand trägt erst `Categories.arrangeGroups` ein.
let categoryPageGroups (list: CategoryList) : YnabCategoryGroup list =
    list.Groups
    |> List.filter (fun g ->
        not (g.Group.DeletedInYnab || g.Group.HiddenInYnab)
        && g.Group.Name <> internalMasterGroupName
        && g.Group.Name <> CreditCardPaymentsGroupName)
    |> List.map (fun g ->
        { Id = g.Group.Id
          Name = g.Group.Name
          Categories =
            g.Categories
            |> List.filter (fun c -> c.Kind = Normal && not (c.DeletedInYnab || c.HiddenInYnab))
            |> List.map (fun c ->
                let (YnabCategoryId id) = c.Id
                ({ Id = id; Name = c.Name } : YnabListedCategory)) })

let private yesNo (value: bool) = if value then "ja" else "nein"

/// Der Schattenvergleich (ADR 0111 Punkt 4): YNABs Liste gegen BBs Liste. Je Gruppe und Kategorie eine Zeile je
/// Abweichung (fehlt in BB, fehlt in YNAB, Name, Gruppe, ausgeblendet). „Fehlt in YNAB“ steht nur für Zeilen, die noch
/// nicht als in YNAB gelöscht markiert sind (budgeting-h5n8x): so meldet der Lauf eine fehlende Zeile einmal, bevor der
/// Upsert sie markiert (`rowsAfterFetch`). Die Reihenfolge vergleicht nur, was auf beiden
/// Seiten steht: eine Zeile für die Folge der Gruppen, je Gruppe eine Zeile für die Folge ihrer Kategorien, die auf
/// beiden Seiten in ihr stehen. Eine neue oder fehlende Kategorie verschiebt so keine Reihenfolge. Gleiche Einträge
/// ergeben keine Zeile.
let compareLists (bb: CategoryList) (ynab: YnabListedGroup list) : CategoryListComparison list =
    let row subject cls bbValue ynabValue = { Subject = subject; Class = cls; BbValue = bbValue; YnabValue = ynabValue }
    let bbGroups = bb.Groups |> List.map (fun g -> g.Group)
    let bbGroupById = bbGroups |> List.map (fun g -> g.Id, g) |> Map.ofList
    let ynabGroupById = ynab |> List.map (fun g -> g.Id, g) |> Map.ofList
    let bbCategories = (bb.Groups |> List.collect (fun g -> g.Categories)) @ bb.Ungrouped
    let bbCategoryById = bbCategories |> List.map (fun c -> c.Id, c) |> Map.ofList
    let ynabCategories = ynab |> List.collect (fun g -> g.Categories |> List.map (fun c -> g.Id, c))
    let ynabCategoryById = ynabCategories |> List.map (fun (g, c) -> YnabCategoryId c.Id, (g, c)) |> Map.ofList

    let groupRows =
        [ for g in ynab do
              match Map.tryFind g.Id bbGroupById with
              | None -> row (GroupSubject g.Id) MissingInBb None None
              | Some own ->
                  if own.Name <> g.Name then
                      row (GroupSubject g.Id) NameDiffers (Some own.Name) (Some g.Name)
                  if own.HiddenInYnab <> g.Hidden then
                      row (GroupSubject g.Id) HiddenDiffers (Some (yesNo own.HiddenInYnab)) (Some (yesNo g.Hidden))
          for own in bbGroups do
              if not own.DeletedInYnab && not (ynabGroupById.ContainsKey own.Id) then
                  row (GroupSubject own.Id) MissingInYnab None None ]

    let categoryRows =
        [ for (groupId, c) in ynabCategories do
              let categoryId = YnabCategoryId c.Id
              match Map.tryFind categoryId bbCategoryById with
              | None -> row (CategorySubject categoryId) MissingInBb None None
              | Some own ->
                  if own.Name <> c.Name then
                      row (CategorySubject categoryId) NameDiffers (Some own.Name) (Some c.Name)
                  if own.GroupId <> Some groupId then
                      row (CategorySubject categoryId) GroupDiffers (own.GroupId |> Option.map string) (Some (string groupId))
                  if own.HiddenInYnab <> c.Hidden then
                      row (CategorySubject categoryId) HiddenDiffers (Some (yesNo own.HiddenInYnab)) (Some (yesNo c.Hidden))
          for own in bbCategories do
              if not own.DeletedInYnab && not (ynabCategoryById.ContainsKey own.Id) then
                  row (CategorySubject own.Id) MissingInYnab None None ]

    let groupOrderRows =
        let bbOrder = bbGroups |> List.map (fun g -> g.Id) |> List.filter ynabGroupById.ContainsKey
        let ynabOrder = ynab |> List.map (fun g -> g.Id) |> List.filter bbGroupById.ContainsKey
        if bbOrder <> ynabOrder then [ row GroupSequence OrderDiffers None None ] else []

    let categoryOrderRows =
        [ for g in ynab do
              match bb.Groups |> List.tryFind (fun own -> own.Group.Id = g.Id) with
              | None -> ()
              | Some own ->
                  let inBoth (id: YnabCategoryId) =
                      (Map.tryFind id bbCategoryById |> Option.bind (fun c -> c.GroupId)) = Some g.Id
                      && (Map.tryFind id ynabCategoryById |> Option.map fst) = Some g.Id
                  let bbOrder = own.Categories |> List.map (fun c -> c.Id) |> List.filter inBoth
                  let ynabOrder = g.Categories |> List.map (fun c -> YnabCategoryId c.Id) |> List.filter inBoth
                  if bbOrder <> ynabOrder then
                      row (GroupSubject g.Id) OrderDiffers None None ]

    groupRows @ categoryRows @ groupOrderRows @ categoryOrderRows

/// Die Log-Zeile des Vergleichs: die Zahl je Klasse, ohne Namen, ohne Token, ohne Betrag.
let comparisonLogLine (rows: CategoryListComparison list) : string =
    let count cls = rows |> List.filter (fun r -> r.Class = cls) |> List.length
    $"Kategorienliste im Schatten: fehlt in BB {count MissingInBb}, fehlt in YNAB {count MissingInYnab}, "
    + $"Name {count NameDiffers}, Gruppe {count GroupDiffers}, ausgeblendet {count HiddenDiffers}, "
    + $"Reihenfolge {count OrderDiffers}"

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

/// Die Texte der Klassen sind das Speicherformat von `category_list_comparisons` und ändern sich nicht ohne Migration.
let comparisonClassText =
    function
    | MissingInBb -> "fehlt in BB"
    | MissingInYnab -> "fehlt in YNAB"
    | NameDiffers -> "Name weicht ab"
    | GroupDiffers -> "Gruppe weicht ab"
    | HiddenDiffers -> "ausgeblendet weicht ab"
    | OrderDiffers -> "Reihenfolge weicht ab"

let private subjectText =
    function
    | CategorySubject _ -> "Kategorie"
    | GroupSubject _ -> "Gruppe"
    | GroupSequence -> "Gruppen"

let private subjectId =
    function
    | CategorySubject (YnabCategoryId id)
    | GroupSubject id -> Some (string id)
    | GroupSequence -> None

/// Eine Zeile des Vergleichs im Speicherformat von `category_list_comparisons`: Gegenstand, Id, Klasse, Wert in BB,
/// Wert in YNAB.
type StoredComparison = {
    Subject: string
    ItemId: string option
    Class: string
    BbValue: string option
    YnabValue: string option
}

let storedComparison (r: CategoryListComparison) : StoredComparison =
    { Subject = subjectText r.Subject
      ItemId = subjectId r.Subject
      Class = comparisonClassText r.Class
      BbValue = r.BbValue
      YnabValue = r.YnabValue }

/// Ob die Zeilen eines Laufs festgehalten werden: ohne bisher festgehaltenen Lauf immer, sonst nur, wenn sich ihre
/// Menge von der des zuletzt festgehaltenen Laufs unterscheidet. Ein Lauf ohne Abweichung nach einem mit Abweichungen
/// zählt so als Änderung und wird als Lauf ohne Zeilen festgehalten.
let differsFromLastRecorded (lastRecorded: StoredComparison list option) (rows: CategoryListComparison list) : bool =
    match lastRecorded with
    | None -> true
    | Some last -> Set.ofList last <> Set.ofList (List.map storedComparison rows)

// ============================================
// Persistenz
// ============================================

/// Legt die Liste (`budget_category_list_groups`, `budget_category_list_categories`), die Vergleichstabelle
/// (`category_list_comparisons`) und die festgehaltenen Läufe des Vergleichs (`category_list_comparison_runs`, eine
/// Zeile je festgehaltenem Lauf mit der Zahl seiner Abweichungen) an. Zustand, kein Ereignis (ADR 0083). Wiederholbar.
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
           );
           CREATE TABLE IF NOT EXISTS category_list_comparisons (
               recorded_at TEXT NOT NULL,
               subject     TEXT NOT NULL,
               item_id     TEXT,
               class       TEXT NOT NULL,
               bb_value    TEXT,
               ynab_value  TEXT
           );
           CREATE INDEX IF NOT EXISTS idx_category_list_comparisons_recorded_at
               ON category_list_comparisons (recorded_at);
           CREATE TABLE IF NOT EXISTS category_list_comparison_runs (
               recorded_at TEXT    NOT NULL,
               deviations  INTEGER NOT NULL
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

/// Setzt YNABs Merkmal „ausgeblendet“ für alle Gruppen und Kategorien der Liste auf 0, in der Transaktion `tx` des
/// Aufrufers (Umschalten auf „ohne YNAB“, ynab-sync-f21nv). Danach filtert keine Stelle mehr nach dem Merkmal.
let clearHiddenInYnabInTransaction (conn: SqliteConnection) (tx: SqliteTransaction) : unit =
    conn.Execute("UPDATE budget_category_list_groups SET hidden_in_ynab = 0 WHERE hidden_in_ynab <> 0", null, tx) |> ignore
    conn.Execute("UPDATE budget_category_list_categories SET hidden_in_ynab = 0 WHERE hidden_in_ynab <> 0", null, tx) |> ignore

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
/// Kategorien ohne Gruppe in der Liste stehen in `Ungrouped`. Aufrufer sind der Schattenvergleich und `loadWith`.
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

[<CLIMutable>]
type private StoredComparisonRow = {
    subject: string
    item_id: string option
    ``class``: string
    bb_value: string option
    ynab_value: string option
}

/// Hält einen Vergleich in einer Transaktion fest, Zeitpunkt in UTC, aber nur, wenn seine Zeilen sich von denen des
/// zuletzt festgehaltenen Laufs unterscheiden (`differsFromLastRecorded`). Dann kommt eine Zeile in
/// `category_list_comparison_runs` (auch ohne Abweichung) und je Abweichung eine Zeile in `category_list_comparisons`.
let recordComparisonsOn (conn: SqliteConnection) (recordedAt: DateTime) (rows: CategoryListComparison list) : unit =
    if conn.State <> Data.ConnectionState.Open then
        conn.Open()
    use tx = conn.BeginTransaction()
    let lastRecorded =
        conn.ExecuteScalar<string>(
            "SELECT recorded_at FROM category_list_comparison_runs ORDER BY rowid DESC LIMIT 1",
            null,
            tx
        )
        |> Option.ofObj
        |> Option.map (fun lastAt ->
            conn.Query<StoredComparisonRow>(
                """SELECT subject, item_id, class, bb_value, ynab_value
                   FROM category_list_comparisons WHERE recorded_at = @lastAt""",
                {| lastAt = lastAt |},
                tx
            )
            |> Seq.map (fun r ->
                { Subject = r.subject
                  ItemId = r.item_id
                  Class = r.``class``
                  BbValue = r.bb_value
                  YnabValue = r.ynab_value })
            |> List.ofSeq)
    if differsFromLastRecorded lastRecorded rows then
        let at = recordedAt.ToString("o", Globalization.CultureInfo.InvariantCulture)
        conn.Execute(
            "INSERT INTO category_list_comparison_runs (recorded_at, deviations) VALUES (@recordedAt, @deviations)",
            {| recordedAt = at; deviations = int64 rows.Length |},
            tx
        )
        |> ignore
        for r in rows do
            let stored = storedComparison r
            conn.Execute(
                """INSERT INTO category_list_comparisons (recorded_at, subject, item_id, class, bb_value, ynab_value)
                   VALUES (@recordedAt, @subject, @itemId, @comparisonClass, @bbValue, @ynabValue)""",
                {| recordedAt = at
                   subject = stored.Subject
                   itemId = Option.toObj stored.ItemId
                   comparisonClass = stored.Class
                   bbValue = Option.toObj stored.BbValue
                   ynabValue = Option.toObj stored.YnabValue |},
                tx
            )
            |> ignore
    tx.Commit()

let private tableExists (conn: SqliteConnection) (name: string) : bool =
    conn.ExecuteScalar<int64>("SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = @name", {| name = name |}) > 0L

[<CLIMutable>]
type private SnapshotCategoryRow = {
    category_id: string
    name: string
    group_name: string
    group_id: string option
    hidden: int64
    deleted: int64
    is_internal: int64
}

[<CLIMutable>]
type private PlacementRow = { group_id: string; category_id: string }

[<CLIMutable>]
type private LedgerCategoryRow = { ynab_category_id: string; name: string; group_name: string }

/// Die einmalige Befüllung beim Start (`seedList`), nur solange die Liste leer ist. Fehlt eine Quelltabelle, gilt sie
/// als leer. Wiederholbar: ein zweiter Lauf ändert nichts.
let seedOn (conn: SqliteConnection) : unit =
    let filled =
        conn.ExecuteScalar<int64>(
            "SELECT (SELECT COUNT(*) FROM budget_category_list_groups) + (SELECT COUNT(*) FROM budget_category_list_categories)"
        )
    if filled = 0L then
        let snapshot =
            if tableExists conn "ynab_month_snapshot_categories" then
                conn.Query<SnapshotCategoryRow>(
                    """SELECT category_id, name, group_name, group_id, hidden, deleted, is_internal
                       FROM ynab_month_snapshot_categories
                       WHERE month = (SELECT MAX(month) FROM ynab_month_snapshot_categories)
                       ORDER BY rowid"""
                )
                |> Seq.map (fun r ->
                    { Id = Guid.Parse r.category_id
                      Name = r.name
                      GroupName = r.group_name
                      GroupId = r.group_id |> Option.map Guid.Parse
                      Hidden = r.hidden <> 0L
                      Deleted = r.deleted <> 0L
                      Internal = r.is_internal <> 0L })
                |> List.ofSeq
            else
                []
        let placements =
            if tableExists conn "ynab_category_catalog_placements" then
                conn.Query<PlacementRow>("SELECT group_id, category_id FROM ynab_category_catalog_placements ORDER BY position")
                |> Seq.map (fun r -> Guid.Parse r.group_id, Guid.Parse r.category_id)
                |> List.ofSeq
            else
                []
        let ledger =
            if tableExists conn "ledger_categories" then
                conn.Query<LedgerCategoryRow>("SELECT ynab_category_id, name, group_name FROM ledger_categories ORDER BY name, ynab_category_id")
                |> Seq.map (fun r -> { Id = Guid.Parse r.ynab_category_id; Name = r.name; GroupName = r.group_name })
                |> List.ofSeq
            else
                []
        let groups, categories = seedList snapshot placements ledger
        if not (groups.IsEmpty && categories.IsEmpty) then
            upsertOn conn (groups, categories)

// ============================================
// Spiegel-Lauf
// ============================================

/// Der Upsert des Spiegel-Laufs (ynab-sync-f21nv, Review): prüft in derselben Transaktion, ob BB ohne YNAB läuft, und
/// schreibt dann nichts. Ein Lauf, der sein Ziel vor dem Umschalten aufgelöst hat, schreibt YNABs Merkmal
/// „ausgeblendet“ so nicht wieder. Der Spiegel schreibt unter `WriteGuard`, das Umschalten seine Transaktion ebenso
/// (`Categories.leaveYnabInListWith`), beide Prüfungen sehen also einen festen Stand. Ohne Tabelle `settings` gilt
/// „mit YNAB“. `false`, wenn nichts geschrieben wurde.
let upsertUnlessWithoutYnabOn (conn: SqliteConnection) (rows: ListedGroup list * ListedCategory list) : bool =
    if conn.State <> Data.ConnectionState.Open then
        conn.Open()
    let hasSettings = tableExists conn "settings"
    use tx = conn.BeginTransaction()
    let withoutYnab =
        hasSettings
        && Server.YnabTarget.isWithoutYnab (Core.Settings.getPlainInTransaction conn tx Server.YnabTarget.WithoutYnabSettingKey)
    if withoutYnab then
        false
    else
        upsertInTransaction conn tx rows
        tx.Commit()
        true

/// Was der Spiegel-Lauf für die Liste braucht, als Port, damit Tests einen Fake einsetzen.
type MirrorPort = {
    Load: unit -> Async<CategoryList>
    Upsert: ListedGroup list * ListedCategory list -> Async<unit>
    Record: DateTime -> CategoryListComparison list -> Async<unit>
    Log: string -> unit
}

/// Der Port auf der Datenbank hinter `connect`: Liste und Vergleich, Log ins Server-Log (stderr, wie der Vergleich der
/// Dubletten nach ADR 0110).
let portWith (connect: unit -> SqliteConnection) : MirrorPort = {
    Load =
        fun () ->
            async {
                use conn = connect ()
                return loadOn conn
            }
    Upsert =
        fun rows ->
            async {
                use conn = connect ()
                if not (upsertUnlessWithoutYnabOn conn rows) then
                    eprintfn "Kategorienliste: Upsert übersprungen, BB läuft ohne YNAB"
            }
    Record =
        fun recordedAt rows ->
            async {
                use conn = connect ()
                recordComparisonsOn conn recordedAt rows
            }
    Log = fun line -> eprintfn "%s" line
}

/// Der Live-Port: `portWith` auf der Standard-Verbindung.
let livePort: MirrorPort = portWith Core.getConnection

let private skippedComparison (port: MirrorPort) (ex: exn) =
    port.Log $"Kategorienliste: Schattenvergleich übersprungen ({ex.GetType().Name})"

/// Der Schritt nach einem erfolgreichen Abruf (`prepareMirrorWith`), mit der vor dem Abruf geladenen Liste `own`.
let private mirrorAfterFetch (port: MirrorPort) (now: DateTime) (own: CategoryList option) (ynab: YnabListedGroup list) : Async<unit> =
    async {
        match own with
        | None -> ()
        | Some own ->
            try
                let rows = compareLists own ynab
                do! port.Record now rows
                port.Log (comparisonLogLine rows)
            with ex ->
                skippedComparison port ex
        try
            do! port.Upsert (rowsAfterFetch own ynab)
        with ex ->
            port.Log $"Kategorienliste: Upsert übersprungen ({ex.GetType().Name})"
    }

/// Der Teil des Spiegel-Laufs für die Liste, zweistufig (der Rückruf `PrepareCategoryMirror` des Spiegels). Vor dem Abruf von YNAB lädt er BBs Liste und gibt den
/// Schritt nach einem erfolgreichen Abruf zurück. Der vergleicht im Schatten (Zeilen und Log-Zeile) und zieht die
/// Liste per Upsert nach, mit YNABs Liste und den als gelöscht markierten Zeilen, die im Abruf fehlen
/// (`rowsAfterFetch`). Vergleich und Markierung sehen nur die Liste von vor dem Abruf: was erst während des Abrufs
/// dazukam (etwa per Anlegen auf der Seite Kategorien), bleibt unmarkiert (Review zu budgeting-h5n8x). Wirft das Laden
/// oder der Vergleich, nennt das Log nur den Typnamen, und der Upsert läuft trotzdem: ohne lesbare Liste ohne
/// Markierung, nach einem Wurf im Vergleich mit Markierung. Wirft der Upsert, nennt das Log ebenso nur den Typnamen;
/// der Wurf erreicht den Aufrufer nicht. Scheitert der Abruf, ruft der Aufrufer den zweiten Schritt nicht.
let prepareMirrorWith (port: MirrorPort) (now: DateTime) : Async<YnabListedGroup list -> Async<unit>> =
    async {
        let! own =
            async {
                try
                    let! own = port.Load ()
                    return Some own
                with ex ->
                    skippedComparison port ex
                    return None
            }
        return fun ynab -> mirrorAfterFetch port now own ynab
    }
