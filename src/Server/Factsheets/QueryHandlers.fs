/// Das Lesemodell der Steckbriefe (Context `factsheets`, ADR 0116, factsheets-bzan0): alle Steckbriefe mit Kategorie,
/// Target, Person, Terminregel und der Zahl der Steckbriefe je Kategorie, dazu der Eingangskorb „Kategorien ohne
/// Steckbrief“. Kategorie, Deaktivieren und Target liest der Kontext aus `budgeting` (BBs Kategorienliste, ADR 0111),
/// er schreibt dort nichts.
module Server.Factsheets.QueryHandlers

open System
open Microsoft.Data.Sqlite
open Shared.Budgeting
open Shared.Factsheets
open Server.Budgeting.CategoryList

/// Alle Kategorien der Liste in ihrer Folge: erst die der Gruppen, dann die ohne Gruppe.
let listedCategories (list: CategoryList) : ListedCategory list =
    (list.Groups |> List.collect (fun g -> g.Categories)) @ list.Ungrouped

let private idsOf (categories: ListedCategory list) : Set<Guid> =
    categories
    |> List.map (fun c ->
        let (Shared.Domain.YnabCategoryId id) = c.Id
        id)
    |> Set.ofList

/// Die Ids aller Kategorien der Liste, gleich welcher Art und ob gelöscht.
let listedCategoryIds (list: CategoryList) : Set<Guid> = idsOf (listedCategories list)

/// Die Kategorien, an die ein Steckbrief darf: Art `Normal`, nicht in YNAB gelöscht. Deaktivierte bleiben erlaubt,
/// damit ein Steckbrief an einer deaktivierten Kategorie bearbeitbar bleibt.
let anchorCategoryIds (list: CategoryList) : Set<Guid> =
    listedCategories list |> List.filter (fun c -> c.Kind = Normal && not c.DeletedInYnab) |> idsOf

/// Was das Lesemodell braucht, alles schon gelesen.
type OverviewSource = {
    List: CategoryList
    Layout: CategoryLayout
    /// BBs Targets im laufenden Monat je Kategorie.
    Targets: Map<Guid, Target>
    Factsheets: Factsheet list
    Persons: Person list
    /// Die als „Keiner nötig“ markierten Kategorien (factsheets-aa7y2).
    NoFactsheetNeeded: Set<Guid>
}

/// Das Lesemodell, rein, `today` ist der Kalendertag in Europe/Berlin. Steckbriefe in der Folge der Liste (Gruppe,
/// Kategorie), an derselben Kategorie nach Anbieter. Der Eingangskorb enthält die Kategorien der Seite Kategorien
/// (`categoryPageGroups`) ohne die in BB deaktivierten, ohne die mit Steckbrief und ohne die als „Keiner nötig“
/// markierten; die markierten stehen in `NoFactsheetNeeded` (factsheets-aa7y2).
let overviewOf (today: DateTime) (source: OverviewSource) : FactsheetOverview =
    let groupsById = source.List.Groups |> List.map (fun g -> g.Group.Id, g.Group) |> Map.ofList
    let ordered = listedCategories source.List
    let categories =
        ordered
        |> List.mapi (fun i c ->
            let (Shared.Domain.YnabCategoryId id) = c.Id
            id, (i, c))
        |> Map.ofList
    let placements = ordered |> List.choose (fun c -> c.GroupId |> Option.map (fun g -> g, (let (Shared.Domain.YnabCategoryId id) = c.Id in id)))
    let deactivated = effectiveDeactivated source.Layout placements
    let personNames = source.Persons |> List.map (fun p -> p.Id, p.Name) |> Map.ofList
    let perCategory = source.Factsheets |> List.countBy (fun f -> f.CategoryId) |> Map.ofList
    let targetOf (categoryId: Guid) =
        source.Targets
        |> Map.tryFind categoryId
        |> Option.map (fun t -> { Goal = t.Goal; Rhythm = t.Rhythm; MonthlyValue = monthlyValue t })
    let views =
        source.Factsheets
        |> List.map (fun f ->
            let listed = categories |> Map.tryFind f.CategoryId
            let group =
                listed |> Option.bind (fun (_, c) -> c.GroupId) |> Option.bind (fun g -> groupsById |> Map.tryFind g)
            let anchor =
                match listed with
                | None -> NotInCategoryList
                | Some (_, c) when c.DeletedInYnab || (group |> Option.exists (fun g -> g.DeletedInYnab)) -> DeletedInYnab
                | Some _ when deactivated.Contains f.CategoryId -> DeactivatedInBb
                | Some _ -> Active
            let order = listed |> Option.map fst |> Option.defaultValue Int32.MaxValue
            order,
            { Factsheet = f
              CategoryName = listed |> Option.map (fun (_, c) -> c.Name)
              GroupName = group |> Option.map (fun g -> g.Name)
              Anchor = anchor
              Target = targetOf f.CategoryId
              PersonName = f.PersonId |> Option.bind (fun p -> personNames |> Map.tryFind p)
              Deadline = deadlineOf today f
              FactsheetsOnCategory = perCategory |> Map.tryFind f.CategoryId |> Option.defaultValue 1 })
        |> List.sortBy (fun (order, v) -> order, v.Factsheet.Provider |> Option.defaultValue "", v.Factsheet.CreatedAt)
        |> List.map snd
    let withoutFactsheet =
        categoryPageGroups source.List
        |> List.collect (fun g ->
            g.Categories
            |> List.filter (fun c -> not (deactivated.Contains c.Id) && not (perCategory.ContainsKey c.Id))
            |> List.map (fun c -> { CategoryId = c.Id; CategoryName = c.Name; GroupName = g.Name; Target = targetOf c.Id }))
    let notNeeded, inbox =
        withoutFactsheet |> List.partition (fun c -> source.NoFactsheetNeeded.Contains c.CategoryId)
    { Factsheets = views; CategoriesWithoutFactsheet = inbox; NoFactsheetNeeded = notNeeded }

/// Die Meldung, wenn sich die Steckbriefe nicht lesen lassen. Die Ursache steht im Server-Log.
[<Literal>]
let FactsheetsUnreadableText = "Steckbriefe nicht lesbar."

/// Steckbriefe, Personen und die Markierungen „Keiner nötig“ aus den eigenen Tabellen.
let private loadOwnWith (connect: unit -> SqliteConnection) : Async<Result<Factsheet list * Person list * Set<Guid>, string>> =
    async {
        try
            use conn = connect ()
            return
                Ok (Persistence.loadFactsheetsOn conn, Persistence.loadPersonsOn conn, Persistence.loadNoFactsheetNeededOn conn)
        with ex ->
            eprintfn "Steckbriefe lesen gescheitert (%s)" (ex.GetType().Name)
            return Error FactsheetsUnreadableText
    }

/// Das Lesemodell über `connect`: BBs Kategorienliste, Deaktivieren, die Targets im Monat von `today` und die eigenen
/// Tabellen. Ein Lesefehler kommt als Satz.
let loadOverviewWith (connect: unit -> SqliteConnection) (today: DateTime) : Async<Result<FactsheetOverview, string>> =
    async {
        let monthKey = Server.Budgeting.Domain.currentMonthKey (DateOnly.FromDateTime today)
        let! list = loadWith connect
        let! layout = Budgeting.Persistence.loadCategoryLayoutWith connect
        let! targets = Budgeting.Persistence.loadTargetRulesWith connect monthKey
        let! own = loadOwnWith connect
        match list, layout, targets, own with
        | Ok list, Ok layout, Ok targets, Ok (factsheets, persons, notNeeded) ->
            return
                Ok (
                    overviewOf
                        today
                        { List = list
                          Layout = layout
                          Targets = targets
                          Factsheets = factsheets
                          Persons = persons
                          NoFactsheetNeeded = notNeeded }
                )
        | Error e, _, _, _
        | _, Error e, _, _
        | _, _, Error e, _
        | _, _, _, Error e -> return Error e
    }

/// Die Personen in ihrer Reihenfolge.
let loadPersonsWith (connect: unit -> SqliteConnection) : Async<Result<Person list, string>> =
    async {
        try
            use conn = connect ()
            return Ok (Persistence.loadPersonsOn conn)
        with ex ->
            eprintfn "Personen lesen gescheitert (%s)" (ex.GetType().Name)
            return Error FactsheetsUnreadableText
    }
