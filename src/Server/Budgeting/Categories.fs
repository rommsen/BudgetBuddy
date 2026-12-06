/// Kategorien verwalten (Context `budgeting`, budgeting-pscgb, ADR 0088 Punkt 1): Kategorie anlegen,
/// umbenennen und in eine andere Gruppe schieben, Gruppen anlegen und umbenennen. Alles geht nach YNAB, danach
/// ziehen der Kategorie-Spiegel (`ledger_categories`) und BBs Kategorienliste nach. Kein eigenes Ereignis (ADR 0083,
/// ADR 0088). Ein Fehler aus YNAB lässt alles unverändert, der Spiegel läuft dann nicht. YNAB kommt als Port herein,
/// damit Tests einen Fake einsetzen. Gelesen werden Seite und Picker aus BBs Kategorienliste (budgeting-h5n8x).
module Server.Budgeting.Categories

open System
open Shared.Domain
open Shared.Budgeting
open Server.Validation
open Microsoft.Data.Sqlite

/// Was die Seite Kategorien von YNAB braucht. Schreibwege liefern die Id des Dings. `RefreshMirror` zieht den
/// Kategorie-Spiegel und BBs Kategorienliste nach, bestes Bemühen: er scheitert nie. `FetchGroups` lesen nur noch die
/// Schreibwege und das Deaktivieren einer Gruppe; die Seite liest BBs Liste (`groupsWith`).
type CategoryPort = {
    FetchGroups: unit -> Async<YnabResult<Server.YnabClient.YnabCategoryGroup list>>
    CreateCategory: Guid -> string -> Async<YnabResult<Guid>>
    UpdateCategory: Guid -> Server.YnabClient.CategoryPatch -> Async<YnabResult<Guid>>
    CreateGroup: string -> Async<YnabResult<Guid>>
    UpdateGroup: Guid -> string -> Async<YnabResult<Guid>>
    RefreshMirror: unit -> Async<unit>
    /// Ein Monat roh aus YNAB, für das Verfügbare beim Deaktivieren (budgeting-sn2sn).
    FetchMonth: string -> Async<YnabResult<YnabMonth>>
}

/// Der Kategorie-Spiegel nach einem Schreiben, bestes Bemühen wie im Spiegel-Lauf (ADR 0039 Punkt 4): das
/// Schreiben in YNAB ist schon gelungen, ein Fehler hier lässt `ledger_categories` und BBs Kategorienliste beim letzten
/// Stand. Derselbe Abruf und derselbe Weg wie im Spiegel-Lauf (budgeting-h5n8x): vor dem Abruf hält `prepareList` (im
/// Server `CategoryList.prepareMirrorWith`) BBs Liste fest, damit nur als in YNAB gelöscht gilt, was schon vor dem
/// Abruf in der Liste stand; danach erst `ledger_categories` (`upsert`), dann die Liste, damit die Seite den neuen
/// Stand sofort zeigt.
let refreshMirrorWith
    (fetchCategories: unit -> Async<YnabResult<Server.YnabClient.MirroredCategories>>)
    (upsert: YnabCategory list -> Async<unit>)
    (prepareList: unit -> Async<Server.YnabClient.YnabListedGroup list -> Async<unit>>)
    : Async<unit> =
    async {
        try
            let! mirrorList = prepareList ()
            match! fetchCategories () with
            | Ok fetched ->
                do! upsert fetched.Categories
                do! mirrorList fetched.Groups
            | Error e -> printfn "Kategorie-Spiegel nach Kategorien verwalten übersprungen: %s" (ynabErrorText e)
        with ex ->
            printfn "Kategorie-Spiegel nach Kategorien verwalten übersprungen (%s)" (ex.GetType().Name)
    }

/// Die Gruppen der Seite Kategorien in BBs Reihenfolge, jede Gruppe und jede Kategorie mit BBs Zustand `Active`
/// (budgeting-nyx75). Nur hier entsteht aus YNABs Gruppe eine `ManagedCategoryGroup`: wer BBs Zustand vergisst, bekommt
/// einen Typfehler. Die Seite zeigt eine deaktivierte Gruppe als einen Eintrag, ihre Kategorien nicht einzeln.
let arrangeGroups (layout: CategoryLayout) (groups: Server.YnabClient.YnabCategoryGroup list) : ManagedCategoryGroup list =
    groups
    |> List.map (fun group ->
        let byId = group.Categories |> List.map (fun c -> c.Id, c) |> Map.ofList
        let stored = layout.Orders |> Map.tryFind group.Id |> Option.defaultValue []
        let ordered = orderWithin stored (group.Categories |> List.map (fun c -> c.Id))
        ({ Id = group.Id
           Name = group.Name
           Active = not (layout.DeactivatedGroups.Contains group.Id)
           Categories =
             ordered
             |> List.map (fun id ->
                 ({ Id = id; Name = byId.[id].Name; Active = not (layout.Deactivated.Contains id) } : ManagedCategory)) }
        : ManagedCategoryGroup))

/// Die Gruppen der Seite aus BBs Kategorienliste (budgeting-h5n8x, `CategoryList.categoryPageGroups`), ohne YNAB, in
/// BBs Reihenfolge und mit BBs Zustand `Active` (budgeting-sn2sn). Ist die Liste nicht lesbar, kommt
/// `CategoryList.CategoryListUnreadableText`. Ist BBs Zustand nicht lesbar, kommt ein Fehler: die Seite zeigte sonst
/// deaktivierte Kategorien als aktiv.
let groupsWith (connect: unit -> SqliteConnection) : Async<Result<ManagedCategoryGroup list, YnabError>> =
    async {
        match! CategoryList.loadWith connect with
        | Error message -> return Error (YnabError.LocalReadFailed message)
        | Ok list ->
            match! Budgeting.Persistence.loadCategoryLayoutWith connect with
            | Error message -> return Error (YnabError.LocalReadFailed message)
            | Ok layout -> return Ok (arrangeGroups layout (CategoryList.categoryPageGroups list))
    }

/// Der Schritt nach dem Prüfen: senden oder, wenn nichts geändert ist, die Id ohne Aufruf.
type private Step =
    | Send of Async<YnabResult<Guid>>
    | Keep of Guid

/// Prüft gegen die Liste aus YNAB und schreibt. Ein abgelehnter Name fragt YNAB gar nicht, eine Ablehnung
/// gegen die Liste schreibt nichts. Nach einem gelungenen Schreiben läuft der Spiegel, sonst nicht.
let private checkedWrite
    (port: CategoryPort)
    (shape: Result<string, string list>)
    (check: Server.YnabClient.YnabCategoryGroup list -> Result<'write, string list>)
    (step: 'write -> Step)
    : Async<Result<Guid, YnabError>> =
    async {
        match shape with
        | Error errors -> return Error (RefusedByBb (String.concat " " errors))
        | Ok _ ->
            match! port.FetchGroups () with
            | Error e -> return Error e
            | Ok current ->
                match check current with
                | Error errors -> return Error (RefusedByBb (String.concat " " errors))
                | Ok plan ->
                    match step plan with
                    | Keep id -> return Ok id
                    | Send call ->
                        match! call with
                        | Error e -> return Error e
                        | Ok id ->
                            do! port.RefreshMirror ()
                            return Ok id
    }

/// Kategorie anlegen (`POST`) oder bearbeiten (`PATCH` nur mit den geänderten Feldern). Die Liste aus YNAB trägt
/// BBs Zustand der Gruppen (`arrangeGroups`), damit `validateCategorySave` Anlegen in und Verschieben in eine in BB
/// deaktivierte Gruppe ablehnt (budgeting-nyx75). Ist BBs Zustand nicht lesbar, wird nichts geschrieben: sonst ginge
/// eine Kategorie in eine deaktivierte Gruppe.
let saveCategory
    (loadLayout: unit -> Async<Result<CategoryLayout, string>>)
    (port: CategoryPort)
    (save: CategorySave)
    : Async<Result<Guid, YnabError>> =
    async {
        match! loadLayout () with
        | Error message -> return Error (YnabError.LocalReadFailed message)
        | Ok layout ->
            return!
                checkedWrite
                    port
                    (validateCategoryName save.Name)
                    (fun current -> validateCategorySave (arrangeGroups layout current) save)
                    (function
                     | CreateCategoryIn (groupId, name) -> Send (port.CreateCategory groupId name)
                     | PatchCategory (categoryId, name, groupId) -> Send (port.UpdateCategory categoryId { Name = name; GroupId = groupId })
                     | CategoryUnchanged id -> Keep id)
    }

/// Gruppe anlegen (`POST`) oder umbenennen (`PATCH`).
let saveCategoryGroup (port: CategoryPort) (save: CategoryGroupSave) : Async<Result<Guid, YnabError>> =
    checkedWrite
        port
        (validateCategoryGroupName save.Name)
        (fun current -> validateCategoryGroupSave current save)
        (function
         | CreateGroup name -> Send (port.CreateGroup name)
         | RenameGroup (groupId, name) -> Send (port.UpdateGroup groupId name)
         | GroupUnchanged id -> Keep id)

// ============================================
// Deaktivieren und eigene Reihenfolge (budgeting-sn2sn, ADR 0088 Punkte 2 und 3)
// ============================================

/// Was BB in künftigen Monaten zugewiesen hat, für mehrere Kategorien zugleich (budgeting-nyx75: eine Gruppe ohne
/// N+1): je Kategorie und übernommenem Monat nach `currentMonth` das Soll aus BBs Faltung (ADR 0084), nur Beträge
/// ungleich 0. Liest nur die Datenbank, alle Monate in einer Abfrage, kein YNAB. Jede genannte Kategorie steht im
/// Ergebnis, ohne Zuweisung mit leerer Liste.
let futureAssignedForOn
    (conn: SqliteConnection)
    (currentMonth: string)
    (categoryIds: Guid list)
    : Result<Map<Guid, (string * Money) list>, string> =
    match Budgeting.Persistence.queryTakenOverMonths conn with
    | Error message -> Error message
    | Ok months ->
        let future = months |> Seq.filter (fun m -> m > currentMonth) |> Seq.sort |> Seq.toList
        Budgeting.Persistence.loadMonthsEventsOn conn future
        |> Result.map (fun eventsByMonth ->
            let folds =
                future
                |> List.map (fun month ->
                    month, Assignments.foldMonth (eventsByMonth |> Map.tryFind month |> Option.defaultValue []))
            categoryIds
            |> List.map (fun categoryId ->
                categoryId,
                folds
                |> List.choose (fun (month, fold) ->
                    let assigned = (Assignments.stateOf fold categoryId).Assigned
                    if assigned = 0L then None else Some (month, euroOfMilliunits assigned)))
            |> Map.ofList)

/// `futureAssignedForOn` für eine Kategorie.
let futureAssignedOn (conn: SqliteConnection) (currentMonth: string) (categoryId: Guid) : Result<(string * Money) list, string> =
    futureAssignedForOn conn currentMonth [ categoryId ]
    |> Result.map (fun byCategory -> byCategory |> Map.tryFind categoryId |> Option.defaultValue [])

/// Die Meldung, wenn BB das Zugewiesen künftiger Monate nicht lesen kann.
[<Literal>]
let FutureAssignedUnreadableText = "Künftige Monate nicht lesbar, Kategorie nicht deaktiviert."

/// Die Meldung, wenn BBs Zustand der Kategorien nicht geschrieben werden konnte.
[<Literal>]
let CategoryLayoutNotSavedText = "Nicht gespeichert: BB konnte den Zustand der Kategorie nicht festhalten."

let private writeLayout (connect: unit -> SqliteConnection) (what: string) (write: SqliteConnection -> unit) : Result<unit, YnabError> =
    try
        use conn = connect ()
        write conn
        Ok ()
    with ex ->
        eprintfn "%s gescheitert: %s" what ex.Message
        Error (YnabError.LocalReadFailed CategoryLayoutNotSavedText)

/// Die Meldung, wenn die Kategorie beim Deaktivieren nicht im laufenden Monat in YNAB steht (budgeting-wyhhr).
[<Literal>]
let CategoryNotFoundText = "Kategorie nicht gefunden."

/// Aktiviert oder deaktiviert eine Kategorie in BB (ADR 0088 Punkt 2). Aktivieren prüft nichts und ruft YNAB nicht
/// auf. Deaktivieren liest den laufenden Monat aus YNAB (Verfügbar) und BBs Soll der künftigen Monate; steht die
/// Kategorie nicht im Monat, lehnt BB mit `CategoryNotFoundText` ab, hat sie dort Geld, mit Betrag
/// (`deactivationCheck`), und schreibt nichts. Nach YNAB geht nichts, die API kann nicht ausblenden. Die leere Id
/// lehnt schon die Grenze ab (`Validation.validateCategoryActiveSave`). `currentMonth` ist der laufende Monat nach
/// Berliner Kalender, `now` der Zeitpunkt (UTC).
let setCategoryActiveWith
    (connect: unit -> SqliteConnection)
    (port: CategoryPort)
    (currentMonth: string)
    (now: DateTime)
    (save: CategoryActiveSave)
    : Async<Result<unit, YnabError>> =
    let write () =
        writeLayout connect "Kategorie aktiv oder deaktiviert festhalten" (fun conn ->
            Budgeting.Persistence.setCategoryActiveOn conn save.CategoryId save.Active now)
    async {
        if save.Active then
            return write ()
        else
            match! port.FetchMonth currentMonth with
            | Error e -> return Error e
            | Ok month ->
                match month.Categories |> List.tryFind (fun c -> c.Id = save.CategoryId) with
                | None -> return Error (RefusedByBb CategoryNotFoundText)
                | Some found ->
                    let future =
                        try
                            use conn = connect ()
                            futureAssignedOn conn currentMonth save.CategoryId
                        with ex ->
                            Error ex.Message
                    match future with
                    | Error message ->
                        eprintfn "Künftige Monate für Deaktivieren lesen gescheitert: %s" message
                        return Error (YnabError.LocalReadFailed FutureAssignedUnreadableText)
                    | Ok future ->
                        match deactivationCheck found.Name found.Available future with
                        | Error reason -> return Error (RefusedByBb reason)
                        | Ok () -> return write ()
    }

/// Die Meldung, wenn BB das Zugewiesen künftiger Monate für eine Gruppe nicht lesen kann.
[<Literal>]
let GroupFutureAssignedUnreadableText = "Künftige Monate nicht lesbar, Gruppe nicht deaktiviert."

/// Die Meldung, wenn die Gruppe nicht in YNABs Liste steht (auch die interne und „Credit Card Payments“).
[<Literal>]
let GroupNotFoundText = "Gruppe nicht gefunden."

/// Die Kategorien der Gruppe für die Prüfung beim Deaktivieren in BBs Reihenfolge: jede nicht gelöschte Kategorie, die
/// YNAB im Monat der Gruppe zuordnet, auch einzeln deaktivierte und in YNAB ausgeblendete. Die sichtbaren stehen in
/// YNABs Folge der Liste, ausgeblendete dahinter; darauf wirkt BBs gemerkte Reihenfolge (`orderWithin`).
let private groupMembers (layout: CategoryLayout) (group: Server.YnabClient.YnabCategoryGroup) (month: YnabMonth) : YnabMonthCategory list =
    let members = month.Categories |> List.filter (fun c -> c.GroupId = Some group.Id && not c.Deleted)
    let byId = members |> List.map (fun c -> c.Id, c) |> Map.ofList
    let listed = group.Categories |> List.map (fun c -> c.Id) |> List.filter byId.ContainsKey
    let known = Set.ofList listed
    let current = listed @ (members |> List.map (fun c -> c.Id) |> List.filter (known.Contains >> not))
    let stored = layout.Orders |> Map.tryFind group.Id |> Option.defaultValue []
    orderWithin stored current |> List.map (fun id -> byId.[id])

/// Aktiviert oder deaktiviert eine Kategoriegruppe in BB (budgeting-nyx75, Nachtrag ADR 0088 vom 2026-11-20).
/// Aktivieren prüft nichts und ruft YNAB nicht auf; der eigene Zustand der Kategorien und BBs Reihenfolge bleiben, so
/// kommt der Stand davor zurück. Deaktivieren liest zuerst YNABs Gruppen (unbekannte Gruppe: `GroupNotFoundText`,
/// ohne Monat), dann genau einen Monat (`currentMonth`, Berliner Kalender) und BBs Soll der künftigen Monate für alle
/// Kategorien der Gruppe in einer Abfrage. Hält eine davon Geld, lehnt BB mit allen Gründen ab
/// (`groupDeactivationCheck`) und schreibt nichts. Nach YNAB geht nichts. `now` stempelt den Zustand (UTC).
let setCategoryGroupActiveWith
    (connect: unit -> SqliteConnection)
    (port: CategoryPort)
    (currentMonth: string)
    (now: DateTime)
    (save: CategoryGroupActiveSave)
    : Async<Result<unit, YnabError>> =
    let write () =
        writeLayout connect "Gruppe aktiv oder deaktiviert festhalten" (fun conn ->
            Budgeting.Persistence.setCategoryGroupActiveOn conn save.GroupId save.Active now)
    async {
        if save.Active then
            return write ()
        else
            match! port.FetchGroups () with
            | Error e -> return Error e
            | Ok groups ->
                match groups |> List.tryFind (fun g -> g.Id = save.GroupId) with
                | None -> return Error (RefusedByBb GroupNotFoundText)
                | Some group ->
                    match! port.FetchMonth currentMonth with
                    | Error e -> return Error e
                    | Ok month ->
                        match! Budgeting.Persistence.loadCategoryLayoutWith connect with
                        | Error message -> return Error (YnabError.LocalReadFailed message)
                        | Ok layout ->
                            let members = groupMembers layout group month
                            let future =
                                try
                                    use conn = connect ()
                                    futureAssignedForOn conn currentMonth (members |> List.map (fun c -> c.Id))
                                with ex ->
                                    Error ex.Message
                            match future with
                            | Error message ->
                                Budgeting.Persistence.logReadFailure "Künftige Monate für Gruppe deaktivieren lesen" message
                                return Error (YnabError.LocalReadFailed GroupFutureAssignedUnreadableText)
                            | Ok future ->
                                let checks =
                                    members
                                    |> List.map (fun c -> c.Name, c.Available, future |> Map.tryFind c.Id |> Option.defaultValue [])
                                match groupDeactivationCheck checks with
                                | Error reason -> return Error (RefusedByBb reason)
                                | Ok () -> return write ()
    }

/// Merkt BBs Reihenfolge einer Gruppe (ADR 0088 Punkt 3). Kein YNAB: die API kann nicht sortieren. Eine Id, die
/// heute nicht in der Gruppe steht, schadet nicht, beim Lesen fällt sie weg (`orderWithin`).
let setCategoryOrderWith
    (connect: unit -> SqliteConnection)
    (now: DateTime)
    (save: CategoryOrderSave)
    : Async<Result<unit, YnabError>> =
    async {
        match validateCategoryOrderSave save with
        | Error errors -> return Error (RefusedByBb (String.concat " " errors))
        | Ok () ->
            return
                writeLayout connect "Reihenfolge der Kategorien festhalten" (fun conn ->
                    Budgeting.Persistence.saveCategoryOrderOn conn save.GroupId save.CategoryIds now)
    }

/// BBs Zustand für die Lesewege, bestes Bemühen: ist er nicht lesbar, gilt alles wie in YNAB (nichts deaktiviert,
/// YNABs Folge). So bleibt kein Geld unsichtbar, und Picker und Budget bleiben bedienbar.
let private layoutBestEffort (loadLayout: unit -> Async<Result<CategoryLayout, string>>) : Async<CategoryLayout> =
    async {
        match! loadLayout () with
        | Ok layout -> return layout
        | Error _ -> return emptyCategoryLayout
    }

/// Die Einträge der Picker aus BBs Kategorienliste (budgeting-h5n8x), vor BBs Deaktivieren und Reihenfolge: die
/// Kategorien aus `CategoryList.selectableCategories` mit Gruppenname (ohne Gruppe leer) und YNABs Merkmal
/// „ausgeblendet“, Verfügbar aus `figures`, an „Inflow: Ready to Assign“ Zu verteilen. Ohne Zahlen oder für eine
/// Kategorie ohne Wert `None`. Dazu Gruppe und Kategorie in der Folge der Liste für `effectiveDeactivated` und
/// `flatCategoryOrder`. Rein.
let pickerEntries
    (figures: QueryHandlers.PickerFigures option)
    (list: CategoryList.CategoryList)
    : YnabCategory list * (Guid * Guid) list =
    let selectable = CategoryList.selectableCategories list
    let entries =
        selectable
        |> List.map (fun (group, c) ->
            let (YnabCategoryId id) = c.Id
            let available =
                figures
                |> Option.bind (fun f ->
                    match c.Kind with
                    | CategoryList.ReadyToAssign -> Some f.ToBeBudgeted
                    | _ -> f.Available |> Map.tryFind id)
            { Id = c.Id
              Name = c.Name
              GroupName = group |> Option.map (fun g -> g.Name) |> Option.defaultValue ""
              Available = available
              Hidden = c.HiddenInYnab })
    let placements =
        selectable
        |> List.choose (fun (group, c) ->
            let (YnabCategoryId id) = c.Id
            group |> Option.map (fun g -> g.Id, id))
    entries, placements

/// Die Optionen der Kategorie-Picker (Endpunkt `getCategories`) aus BBs Kategorienliste, ohne YNAB (budgeting-h5n8x,
/// ADR 0111 Punkt 5): `pickerEntries`, ohne in BB wirksam deaktivierte Kategorien (auch die Kategorien einer
/// deaktivierten Gruppe, `effectiveDeactivated`, budgeting-nyx75), Gruppen in der Folge der Liste, in der Gruppe BBs
/// Reihenfolge (`flatCategoryOrder`), Kategorien ohne Gruppe am Ende. `figures` liefert Verfügbar und Zu verteilen
/// (`QueryHandlers.pickerFiguresWith`). Ist BBs Zustand nicht lesbar, gilt nichts als deaktiviert
/// (`layoutBestEffort`). Ist die Liste nicht lesbar, kommt `LocalReadFailed` mit ihrem Satz.
let pickerOptionsWith
    (loadList: unit -> Async<Result<CategoryList.CategoryList, string>>)
    (figures: unit -> Async<QueryHandlers.PickerFigures option>)
    (loadLayout: unit -> Async<Result<CategoryLayout, string>>)
    : Async<YnabResult<YnabCategory list>> =
    async {
        match! loadList () with
        | Error message -> return Error (YnabError.LocalReadFailed message)
        | Ok list ->
            let! figures = figures ()
            let! layout = layoutBestEffort loadLayout
            let categories, placements = pickerEntries figures list
            return
                Ok (
                    categories
                    |> pickerCategories (effectiveDeactivated layout placements) (flatCategoryOrder layout placements)
                )
    }

// ============================================
// Angepinnte Kategorien (budgeting-w9yt4, ADR 0087 Punkt 14)
// ============================================

/// Die Meldung, wenn die angepinnten Kategorien nicht lesbar sind.
[<Literal>]
let PinnedCategoriesUnreadableText = "Angepinnte Kategorien nicht lesbar"

/// Die Meldung, wenn die angepinnten Kategorien nicht gespeichert werden konnten.
[<Literal>]
let PinnedCategoriesNotSavedText = "Angepinnte Kategorien nicht gespeichert"

/// Die angepinnten Kategorien in ihrer Folge, auch deaktivierte und gelöschte (ausgeblendet wird beim Anzeigen).
/// Ein Lesefehler wird geloggt und zu `PinnedCategoriesUnreadableText`. Kein YNAB.
let pinnedCategoriesWith (connect: unit -> SqliteConnection) : Async<Result<Guid list, string>> =
    async {
        try
            use conn = connect ()
            return Ok (Budgeting.Persistence.loadPinnedCategoriesOn conn)
        with ex ->
            eprintfn "Angepinnte Kategorien lesen gescheitert: %s" ex.Message
            return Error PinnedCategoriesUnreadableText
    }

/// Setzt die angepinnten Kategorien als ganze Liste (Zustand, kein Ereignis, ADR 0083). Bekannt ist, was der
/// Kategorie-Spiegel kennt (`knownCategories`) oder schon angepinnt ist. Doppelte und unbekannte Ids lehnt BB mit
/// allen Gründen ab und schreibt nichts (`validatePinnedCategories`). Kein YNAB.
let setPinnedCategoriesWith
    (connect: unit -> SqliteConnection)
    (knownCategories: unit -> Async<Set<Guid>>)
    (now: DateTime)
    (categoryIds: Guid list)
    : Async<Result<unit, string>> =
    async {
        match! pinnedCategoriesWith connect with
        | Error message -> return Error message
        | Ok stored ->
            let! mirrored = knownCategories ()
            match validatePinnedCategories (Set.union mirrored (Set.ofList stored)) categoryIds with
            | Error errors -> return Error (String.concat " " errors)
            | Ok () ->
                try
                    use conn = connect ()
                    Budgeting.Persistence.savePinnedCategoriesOn conn categoryIds now
                    return Ok ()
                with ex ->
                    eprintfn "Angepinnte Kategorien speichern gescheitert: %s" ex.Message
                    return Error PinnedCategoriesNotSavedText
    }
