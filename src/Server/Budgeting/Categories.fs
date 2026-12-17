/// Kategorien verwalten (Context `budgeting`, budgeting-pscgb, ADR 0088 Punkt 1, ADR 0111 Punkt 7): Kategorie anlegen,
/// umbenennen und in eine andere Gruppe schieben, Gruppen anlegen und umbenennen. Geprüft wird gegen BBs
/// Kategorienliste (budgeting-w6s2a). Mit YNAB-Ziel (`ynabTarget`) geht der Auftrag zuerst nach YNAB, bei Erfolg schreibt
/// der Befehl in derselben Anfrage BBs Liste und `ledger_categories`; ein Fehler aus YNAB lässt alles unverändert. Ohne
/// YNAB-Ziel schreibt er nur in BB, eine neue Kategorie oder Gruppe bekommt eine Guid von BB. Kein eigenes Ereignis
/// (ADR 0083, ADR 0088). YNAB kommt als Port herein, damit Tests einen Fake einsetzen. Gelesen werden Seite und Picker
/// aus BBs Kategorienliste (budgeting-h5n8x).
module Server.Budgeting.Categories

open System
open Shared.Domain
open Shared.Budgeting
open Server.Validation
open Microsoft.Data.Sqlite

/// Die Schreibaufrufe nach YNAB, solange ein YNAB-Ziel aktiv ist. Jeder liefert die Id des Dings.
type CategoryPort = {
    CreateCategory: Guid -> string -> Async<YnabResult<Guid>>
    UpdateCategory: Guid -> Server.YnabClient.CategoryPatch -> Async<YnabResult<Guid>>
    CreateGroup: string -> Async<YnabResult<Guid>>
    UpdateGroup: Guid -> string -> Async<YnabResult<Guid>>
}

/// Das YNAB-Ziel der Kategorie-Befehle (ADR 0111 Punkt 7, budgeting-w6s2a): das Ziel aus `YnabTarget.readWith`
/// (ADR 0112 Punkt 1, ledger-p4n7c, mit dem Schalter „ohne YNAB“ seit ynab-sync-t62zr); mit Ziel der Port zu YNAB,
/// sonst `None` (nur BB).
let ynabTarget
    (target: Server.YnabTarget.YnabTarget option)
    (portFor: string -> YnabBudgetId -> CategoryPort)
    : CategoryPort option =
    target |> Option.map (fun target -> portFor target.Token target.Budget)

/// Die Gruppen der Seite Kategorien in BBs Reihenfolge, jede Gruppe und jede Kategorie mit BBs Zustand `Active`
/// (budgeting-nyx75). Nur hier entsteht aus einer Gruppe der Liste eine `ManagedCategoryGroup`: wer BBs Zustand vergisst,
/// bekommt einen Typfehler. Die Seite zeigt eine deaktivierte Gruppe als einen Eintrag, ihre Kategorien nicht einzeln.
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

let private categoryGuid (c: CategoryList.ListedCategory) : Guid =
    let (YnabCategoryId id) = c.Id
    id

let private allCategories (list: CategoryList.CategoryList) : CategoryList.ListedCategory list =
    (list.Groups |> List.collect (fun g -> g.Categories)) @ list.Ungrouped

/// Was die Prüfung der Schreibwege aus BBs Liste sieht (budgeting-w6s2a): änderbar und Ziel sind nur die Gruppen und
/// Kategorien der Seite (`CategoryList.categoryPageGroups` mit BBs Zustand), einen Namen sperrt jede nicht gelöschte
/// Zeile, auch eine in YNAB ausgeblendete und eine in BB deaktivierte (ADR 0111 Punkt 8).
let checkView (layout: CategoryLayout) (list: CategoryList.CategoryList) : CategoryCheckView =
    { Groups = arrangeGroups layout (CategoryList.categoryPageGroups list)
      TakenInGroup =
        list.Groups
        |> List.map (fun g ->
            g.Group.Id,
            g.Categories |> List.filter (fun c -> not c.DeletedInYnab) |> List.map (fun c -> categoryGuid c, c.Name))
        |> Map.ofList
      TakenGroups =
        list.Groups
        |> List.filter (fun g -> not g.Group.DeletedInYnab)
        |> List.map (fun g -> g.Group.Id, g.Group.Name) }

/// Was ein Schreibweg lokal schreibt: Zeilen der Liste und Name samt Gruppenname für `ledger_categories`.
type ListWrite = {
    Groups: CategoryList.ListedGroup list
    Categories: CategoryList.ListedCategory list
    Ledger: YnabCategory list
}

/// Die nächste Position am Ende einer Gruppe (ADR 0111 Punkt 9): nach jeder Kategorie, die in der Liste in ihr steht.
let private endOfGroup (list: CategoryList.CategoryList) (groupId: Guid) : int =
    match allCategories list |> List.filter (fun c -> c.GroupId = Some groupId) with
    | [] -> 0
    | inGroup -> (inGroup |> List.map (fun c -> c.Position) |> List.max) + 1

let private groupName (list: CategoryList.CategoryList) (groupId: Guid option) : string =
    groupId
    |> Option.bind (fun id -> list.Groups |> List.tryFind (fun g -> g.Group.Id = id))
    |> Option.map (fun g -> g.Group.Name)
    |> Option.defaultValue ""

let private ledgerRow (list: CategoryList.CategoryList) (c: CategoryList.ListedCategory) : YnabCategory =
    { Id = c.Id; Name = c.Name; GroupName = groupName list c.GroupId; Available = None; Hidden = false }

/// Die lokalen Zeilen nach einer geprüften Kategorie (rein): eine neue Kategorie mit `id` am Ende ihrer Gruppe, Art
/// `Normal`, nicht ausgeblendet, nicht gelöscht; eine bearbeitete mit neuem Namen, eine verschobene am Ende der neuen
/// Gruppe. Dazu je die Zeile für `ledger_categories`.
let categoryListWrite (list: CategoryList.CategoryList) (write: CategoryWrite) (id: Guid) : ListWrite =
    let one (c: CategoryList.ListedCategory) = { Groups = []; Categories = [ c ]; Ledger = [ ledgerRow list c ] }
    match write with
    | CreateCategoryIn (groupId, name) ->
        one
            { Id = YnabCategoryId id
              GroupId = Some groupId
              Name = name
              Kind = CategoryList.Normal
              Position = endOfGroup list groupId
              HiddenInYnab = false
              DeletedInYnab = false }
    | PatchCategory (categoryId, name, newGroup) ->
        match allCategories list |> List.tryFind (fun c -> c.Id = YnabCategoryId categoryId) with
        | None -> { Groups = []; Categories = []; Ledger = [] }
        | Some current ->
            let moved =
                match newGroup with
                | Some groupId -> { current with GroupId = Some groupId; Position = endOfGroup list groupId }
                | None -> current
            one { moved with Name = defaultArg name current.Name }
    | CategoryUnchanged _ -> { Groups = []; Categories = []; Ledger = [] }

/// Die lokalen Zeilen nach einer geprüften Gruppe (rein): eine neue Gruppe mit `id` am Ende der Gruppen (ADR 0111
/// Punkt 9); eine umbenannte mit neuem Namen, dazu jede ihrer Kategorien der Liste mit dem neuen Gruppennamen für
/// `ledger_categories`.
let groupListWrite (list: CategoryList.CategoryList) (write: CategoryGroupWrite) (id: Guid) : ListWrite =
    match write with
    | CreateGroup name ->
        let position =
            match list.Groups with
            | [] -> 0
            | groups -> (groups |> List.map (fun g -> g.Group.Position) |> List.max) + 1
        { Groups = [ { Id = id; Name = name; Position = position; HiddenInYnab = false; DeletedInYnab = false } ]
          Categories = []
          Ledger = [] }
    | RenameGroup (groupId, name) ->
        match list.Groups |> List.tryFind (fun g -> g.Group.Id = groupId) with
        | None -> { Groups = []; Categories = []; Ledger = [] }
        | Some g ->
            { Groups = [ { g.Group with Name = name } ]
              Categories = []
              Ledger =
                g.Categories
                |> List.map (fun c -> { Id = c.Id; Name = c.Name; GroupName = name; Available = None; Hidden = false }) }
    | GroupUnchanged _ -> { Groups = []; Categories = []; Ledger = [] }

/// Die Meldung, wenn YNAB das Schreiben angenommen hat, BB seine Liste aber nicht schreiben konnte (budgeting-w6s2a).
[<Literal>]
let SavedOnlyInYnabText = "In YNAB gespeichert, in BB noch nicht sichtbar. Der nächste Spiegel-Lauf zieht es nach."

/// Die Meldung, wenn BB ohne YNAB-Ziel seine Liste nicht schreiben konnte. Ohne Vorsatz: „Nicht gespeichert: “ setzt
/// der Client selbst davor.
[<Literal>]
let CategoryListNotSavedText = "BB konnte die Kategorienliste nicht schreiben. Noch einmal speichern."

/// Schreibt Liste und `ledger_categories` nacheinander in einer Transaktion, gestempelt mit `now` (UTC). Ein Wurf kommt
/// als Satz ohne Text der Ausnahme (mit YNAB-Ziel `SavedOnlyInYnabText`), das Server-Log nennt nur ihren Typnamen.
let private writeLocally
    (connect: unit -> SqliteConnection)
    (now: DateTime)
    (target: CategoryPort option)
    (rows: ListWrite)
    : Result<unit, YnabError> =
    try
        use conn = connect ()
        if conn.State <> Data.ConnectionState.Open then
            conn.Open()
        use tx = conn.BeginTransaction()
        CategoryList.upsertInTransaction conn tx (rows.Groups, rows.Categories)
        Ledger.Persistence.upsertCategoriesOn conn tx now rows.Ledger
        tx.Commit()
        Ok ()
    with ex ->
        eprintfn "Kategorienliste nach Kategorien verwalten schreiben gescheitert (%s)" (ex.GetType().Name)
        Error (LocalWriteFailed (if target.IsSome then SavedOnlyInYnabText else CategoryListNotSavedText))

/// Der Schritt nach dem Prüfen: schreiben (mit YNAB-Ziel `send`, sonst die Id `ownId`) oder, wenn nichts geändert ist,
/// die Id ohne Aufruf.
type private Step =
    | Write of send: (CategoryPort -> Async<YnabResult<Guid>>) * ownId: (unit -> Guid)
    | Keep of Guid

let private runStep
    (connect: unit -> SqliteConnection)
    (now: DateTime)
    (target: CategoryPort option)
    (step: Step)
    (rowsFor: Guid -> ListWrite)
    : Async<Result<Guid, YnabError>> =
    async {
        match step with
        | Keep id -> return Ok id
        | Write (send, ownId) ->
            let! written =
                match target with
                | Some port -> send port
                | None -> async.Return (Ok (ownId ()))
            match written with
            | Error e -> return Error e
            | Ok id -> return writeLocally connect now target (rowsFor id) |> Result.map (fun () -> id)
    }

let private refused (errors: string list) : Result<'a, YnabError> = Error (RefusedByBb (String.concat " " errors))

/// Die Kategorie-Befehle laufen nacheinander (Review budgeting-w6s2a): Anlegen, Bearbeiten, Gruppe anlegen oder
/// umbenennen, Aktivieren und Deaktivieren lesen BBs Liste, prüfen dagegen, rufen mit YNAB-Ziel YNAB und schreiben
/// dann. Ohne Sperre bestanden zwei gleichzeitige Anlagen desselben Namens beide die Prüfung (Doppelklick auf
/// „Speichern“), und eine Gruppe ließ sich zwischen Prüfen und Schreiben einer neuen Kategorie deaktivieren. Ein Schlüssel
/// für alle, weil jeder Befehl die ganze Liste liest. Kein Befehl unter der Sperre nimmt sie ein zweites Mal
/// (`SemaphoreSlim` ist nicht wiedereintrittsfähig). `internal`, damit ein Test das Warten belegen kann.
module internal CategoryCommandGuard =
    let private gate = new Threading.SemaphoreSlim(1, 1)
    let private waiting = ref 0

    /// Wie viele Befehle gerade an der Sperre stehen. Damit belegt ein Test, dass ein Befehl wartet, ohne eine feste
    /// Zeit abzuwarten.
    let waitingCount () : int = Threading.Volatile.Read(&waiting.contents)

    let exclusive (work: Async<'a>) : Async<'a> =
        async {
            Threading.Interlocked.Increment(&waiting.contents) |> ignore
            do! gate.WaitAsync() |> Async.AwaitTask
            Threading.Interlocked.Decrement(&waiting.contents) |> ignore
            try
                return! work
            finally
                gate.Release() |> ignore
        }

/// Kategorie anlegen oder bearbeiten (budgeting-w6s2a). Prüft Namen und Ziel in einem Schritt gegen BBs Kategorienliste
/// mit BBs Zustand der Gruppen (`checkView`, `validateCategorySave`, alle Gründe zusammen); eine Ablehnung ruft YNAB
/// nicht und schreibt nichts. Ist Liste oder Zustand nicht lesbar, wird nichts geschrieben. Mit YNAB-Ziel `POST` oder `PATCH` nach YNAB, ohne nur BB
/// mit `newId`. `now` stempelt `ledger_categories` (UTC).
let saveCategory
    (connect: unit -> SqliteConnection)
    (target: CategoryPort option)
    (newId: unit -> Guid)
    (now: DateTime)
    (save: CategorySave)
    : Async<Result<Guid, YnabError>> =
    CategoryCommandGuard.exclusive <| async {
        match! CategoryList.loadWith connect with
        | Error message -> return Error (YnabError.LocalReadFailed message)
        | Ok list ->
            match! Budgeting.Persistence.loadCategoryLayoutWith connect with
            | Error message -> return Error (YnabError.LocalReadFailed message)
            | Ok layout ->
                match validateCategorySave (checkView layout list) save with
                | Error errors -> return refused errors
                | Ok write ->
                    let step =
                        match write with
                        | CreateCategoryIn (groupId, name) -> Write ((fun port -> port.CreateCategory groupId name), newId)
                        | PatchCategory (categoryId, name, groupId) ->
                            Write ((fun port -> port.UpdateCategory categoryId { Name = name; GroupId = groupId }), (fun () -> categoryId))
                        | CategoryUnchanged id -> Keep id
                    return! runStep connect now target step (categoryListWrite list write)
    }

/// Gruppe anlegen oder umbenennen (budgeting-w6s2a), geprüft gegen BBs Kategorienliste (`validateCategoryGroupSave`);
/// eine Ablehnung ruft YNAB nicht und schreibt nichts. Umbenennen zieht den Gruppennamen jeder ihrer Kategorien in
/// `ledger_categories` nach.
let saveCategoryGroup
    (connect: unit -> SqliteConnection)
    (target: CategoryPort option)
    (newId: unit -> Guid)
    (now: DateTime)
    (save: CategoryGroupSave)
    : Async<Result<Guid, YnabError>> =
    CategoryCommandGuard.exclusive <| async {
        match! CategoryList.loadWith connect with
        | Error message -> return Error (YnabError.LocalReadFailed message)
        | Ok list ->
            // BBs Zustand der Gruppen zählt hier nicht: auch eine deaktivierte Gruppe lässt sich umbenennen.
            match validateCategoryGroupSave (checkView emptyCategoryLayout list) save with
            | Error errors -> return refused errors
            | Ok write ->
                let step =
                    match write with
                    | CreateGroup name -> Write ((fun port -> port.CreateGroup name), newId)
                    | RenameGroup (groupId, name) -> Write ((fun port -> port.UpdateGroup groupId name), (fun () -> groupId))
                    | GroupUnchanged id -> Keep id
                return! runStep connect now target step (groupListWrite list write)
    }

// ============================================
// Deaktivieren und eigene Reihenfolge (budgeting-sn2sn, ADR 0088 Punkte 2 und 3)
// ============================================

/// Was BB in künftigen Monaten zugewiesen hat, für mehrere Kategorien zugleich (budgeting-nyx75: eine Gruppe ohne
/// N+1): je Kategorie und Monat nach `currentMonth` mit mindestens einem Ereignis das Soll aus BBs Faltung (ADR 0084),
/// nur Beträge ungleich 0. Ein Monat ohne Übernahme aus YNAB zählt genauso (budgeting-wjcqg): ohne YNAB entsteht jeder
/// neue Monat so. Liest nur die Datenbank, alle Monate in einer Abfrage, kein YNAB. Jede genannte Kategorie steht im
/// Ergebnis, ohne Zuweisung mit leerer Liste.
let futureAssignedForOn
    (conn: SqliteConnection)
    (currentMonth: string)
    (categoryIds: Guid list)
    : Result<Map<Guid, (string * Money) list>, string> =
    match Budgeting.Persistence.queryMonthsWithEventsAfter conn currentMonth with
    | Error message -> Error message
    | Ok future ->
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

/// Die Meldung, wenn die Kategorie beim Deaktivieren nicht änderbar in BBs Kategorienliste steht (budgeting-wyhhr,
/// budgeting-w6s2a).
[<Literal>]
let CategoryNotFoundText = "Kategorie nicht gefunden."

/// Die Meldung, wenn der laufende Monat beim Deaktivieren keinen gespeicherten Stand hat oder er nicht lesbar ist
/// (budgeting-w6s2a). Kommt als Ablehnung (`RefusedByBb`), ohne Vorsatz „BB-Daten nicht lesbar“: meist fehlt nur der Stand.
[<Literal>]
let NoCurrentMonthStateText = "Der laufende Monat hat in BB noch keinen Stand, nicht deaktiviert. Die Budget-Seite einmal öffnen."

/// Aktiviert oder deaktiviert eine Kategorie in BB (ADR 0088 Punkt 2). Aktivieren prüft nichts. Deaktivieren sucht die
/// Kategorie unter den änderbaren der Liste (die der Seite, `CategoryList.categoryPageGroups`), sonst lehnt BB mit
/// `CategoryNotFoundText` ab. Verfügbar kommt aus dem gespeicherten Stand des laufenden Monats als BBs Zahl wie auf der
/// Budget-Seite (`figures`, im Server `QueryHandlers.pickerFiguresWith`, budgeting-w6s2a); ohne Stand lehnt BB mit
/// `NoCurrentMonthStateText` ab, eine Kategorie, die im Stand fehlt, hat Verfügbar 0. Dazu BBs Soll der künftigen Monate;
/// hat sie Geld, lehnt BB mit Betrag ab (`deactivationCheck`). Eine Ablehnung schreibt nichts. Kein YNAB-Aufruf; die
/// API kann nicht ausblenden. Die leere Id lehnt schon die Grenze ab (`Validation.validateCategoryActiveSave`).
/// `currentMonth` ist der laufende Monat nach Berliner Kalender, `now` der Zeitpunkt (UTC).
let setCategoryActiveWith
    (connect: unit -> SqliteConnection)
    (figures: unit -> Async<QueryHandlers.PickerFigures option>)
    (currentMonth: string)
    (now: DateTime)
    (save: CategoryActiveSave)
    : Async<Result<unit, YnabError>> =
    let write () =
        writeLayout connect "Kategorie aktiv oder deaktiviert festhalten" (fun conn ->
            Budgeting.Persistence.setCategoryActiveOn conn save.CategoryId save.Active now)
    CategoryCommandGuard.exclusive <| async {
        if save.Active then
            return write ()
        else
            match! CategoryList.loadWith connect with
            | Error message -> return Error (YnabError.LocalReadFailed message)
            | Ok list ->
                let found =
                    CategoryList.categoryPageGroups list
                    |> List.collect (fun g -> g.Categories)
                    |> List.tryFind (fun c -> c.Id = save.CategoryId)
                match found with
                | None -> return Error (RefusedByBb CategoryNotFoundText)
                | Some found ->
                    match! figures () with
                    | None -> return Error (RefusedByBb NoCurrentMonthStateText)
                    | Some figures ->
                        let available =
                            figures.Available |> Map.tryFind found.Id |> Option.defaultValue { Amount = 0m; Currency = "EUR" }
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
                            match deactivationCheck found.Name available future with
                            | Error reason -> return Error (RefusedByBb reason)
                            | Ok () -> return write ()
    }

/// Die Meldung, wenn BB das Zugewiesen künftiger Monate für eine Gruppe nicht lesen kann.
[<Literal>]
let GroupFutureAssignedUnreadableText = "Künftige Monate nicht lesbar, Gruppe nicht deaktiviert."

/// Die Meldung, wenn die Gruppe nicht änderbar in BBs Kategorienliste steht (auch die interne und „Credit Card
/// Payments“).
[<Literal>]
let GroupNotFoundText = "Gruppe nicht gefunden."

/// Die Kategorien der Gruppe für die Prüfung beim Deaktivieren in BBs Reihenfolge (budgeting-w6s2a): jede nicht
/// gelöschte Kategorie, die in BBs Liste in der Gruppe steht, auch einzeln deaktivierte und in YNAB ausgeblendete, in der
/// Folge der Liste; darauf wirkt BBs gemerkte Reihenfolge (`orderWithin`).
let private groupMembers (layout: CategoryLayout) (group: CategoryList.CategoryListGroup) : CategoryList.ListedCategory list =
    let members = group.Categories |> List.filter (fun c -> not c.DeletedInYnab)
    let byId = members |> List.map (fun c -> categoryGuid c, c) |> Map.ofList
    let stored = layout.Orders |> Map.tryFind group.Group.Id |> Option.defaultValue []
    orderWithin stored (members |> List.map categoryGuid) |> List.map (fun id -> byId.[id])

/// Aktiviert oder deaktiviert eine Kategoriegruppe in BB (budgeting-nyx75, Nachtrag ADR 0088 vom 2026-11-20).
/// Aktivieren prüft nichts; der eigene Zustand der Kategorien und BBs Reihenfolge bleiben, so kommt der Stand davor
/// zurück. Deaktivieren sucht die Gruppe unter den Gruppen der Seite in BBs Liste (sonst `GroupNotFoundText`), liest
/// dann den gespeicherten Stand des laufenden Monats (`figures`, ohne Stand `NoCurrentMonthStateText`) und BBs Soll der
/// künftigen Monate für alle Kategorien der Gruppe in einer Abfrage (budgeting-w6s2a). Hält eine davon Geld, lehnt BB
/// mit allen Gründen ab (`groupDeactivationCheck`) und schreibt nichts. Kein YNAB-Aufruf. `now` stempelt den Zustand
/// (UTC).
let setCategoryGroupActiveWith
    (connect: unit -> SqliteConnection)
    (figures: unit -> Async<QueryHandlers.PickerFigures option>)
    (currentMonth: string)
    (now: DateTime)
    (save: CategoryGroupActiveSave)
    : Async<Result<unit, YnabError>> =
    let write () =
        writeLayout connect "Gruppe aktiv oder deaktiviert festhalten" (fun conn ->
            Budgeting.Persistence.setCategoryGroupActiveOn conn save.GroupId save.Active now)
    CategoryCommandGuard.exclusive <| async {
        if save.Active then
            return write ()
        else
            match! CategoryList.loadWith connect with
            | Error message -> return Error (YnabError.LocalReadFailed message)
            | Ok list ->
                let changeable = CategoryList.categoryPageGroups list |> List.map (fun g -> g.Id) |> Set.ofList
                match list.Groups |> List.tryFind (fun g -> g.Group.Id = save.GroupId && changeable.Contains g.Group.Id) with
                | None -> return Error (RefusedByBb GroupNotFoundText)
                | Some group ->
                    match! figures () with
                    | None -> return Error (RefusedByBb NoCurrentMonthStateText)
                    | Some figures ->
                        match! Budgeting.Persistence.loadCategoryLayoutWith connect with
                        | Error message -> return Error (YnabError.LocalReadFailed message)
                        | Ok layout ->
                            let members = groupMembers layout group
                            let future =
                                try
                                    use conn = connect ()
                                    futureAssignedForOn conn currentMonth (members |> List.map categoryGuid)
                                with ex ->
                                    Error ex.Message
                            match future with
                            | Error message ->
                                Budgeting.Persistence.logReadFailure "Künftige Monate für Gruppe deaktivieren lesen" message
                                return Error (YnabError.LocalReadFailed GroupFutureAssignedUnreadableText)
                            | Ok future ->
                                let checks =
                                    members
                                    |> List.map (fun c ->
                                        let id = categoryGuid c
                                        c.Name,
                                        figures.Available |> Map.tryFind id |> Option.defaultValue { Amount = 0m; Currency = "EUR" },
                                        future |> Map.tryFind id |> Option.defaultValue [])
                                match groupDeactivationCheck checks with
                                | Error reason -> return Error (RefusedByBb reason)
                                | Ok () -> return write ()
    }

// ============================================
// Umschalten auf „ohne YNAB“ (ynab-sync-f21nv, ADR 0088 Nachtrag 2026-12-06, ADR 0111 Punkt 8)
// ============================================

/// Was beim Umschalten auf „ohne YNAB“ zu deaktivieren ist (rein): jede in YNAB ausgeblendete Gruppe und Kategorie der
/// Liste, die in BB noch aktiv ist. Nicht dabei: in YNAB gelöschte, die interne Gruppe und „Credit Card Payments“ samt
/// ihren Kategorien, Kategorien mit Art ungleich `Normal`. Gruppen und Kategorien in der Folge der Liste, Kategorien
/// ohne Gruppe am Ende.
let hiddenInYnabToDeactivate
    (layout: CategoryLayout)
    (list: CategoryList.CategoryList)
    : CategoryList.CategoryListGroup list * CategoryList.ListedCategory list =
    let eligible =
        list.Groups
        |> List.filter (fun g ->
            not g.Group.DeletedInYnab
            && g.Group.Name <> internalMasterGroupName
            && g.Group.Name <> Server.YnabClient.CreditCardPaymentsGroupName)
    let groups =
        eligible |> List.filter (fun g -> g.Group.HiddenInYnab && not (layout.DeactivatedGroups.Contains g.Group.Id))
    let categories =
        (eligible |> List.collect (fun g -> g.Categories)) @ list.Ungrouped
        |> List.filter (fun c ->
            c.HiddenInYnab
            && not c.DeletedInYnab
            && c.Kind = CategoryList.Normal
            && not (layout.Deactivated.Contains (categoryGuid c)))
    groups, categories

/// Die Meldung, wenn BB beim Umschalten auf „ohne YNAB“ seinen Stand nicht schreiben konnte. Nichts ist umgeschaltet.
[<Literal>]
let LeaveYnabNotSavedText = "BB konnte das Umschalten nicht festhalten. Noch einmal versuchen."

/// Der Teil des Umschaltens auf „ohne YNAB“, der BBs Kategorienliste betrifft (ynab-sync-f21nv), unter der Sperre der
/// Kategorie-Befehle (`CategoryCommandGuard`), damit kein Befehl der Seite Kategorien dazwischen schreibt. Prüft jede
/// Kategorie und Gruppe aus `hiddenInYnabToDeactivate` wie die Seite Kategorien (`deactivationCheck`,
/// `groupDeactivationCheck`: Verfügbar aus dem gespeicherten Stand des laufenden Monats über `figures`, BBs Soll der
/// künftigen Monate). Lehnt die Prüfung ab (Geld, kein Stand des laufenden Monats, künftige Monate nicht lesbar), bleibt
/// sie aktiv und steht mit Name und Grund im Ergebnis. Erst nach allen Prüfungen schreibt BB in einer Transaktion unter
/// der Schreib-Sperre des Spiegels (`WriteGuard`): die erlaubten Kategorien und Gruppen deaktivieren, YNABs Merkmal
/// „ausgeblendet“ überall auf 0 (`CategoryList.clearHiddenInYnabInTransaction`) und `switchOver` (setzt „ohne YNAB“).
/// Ist Liste oder Zustand nicht lesbar oder scheitert ein Schreiben, kommt ein Fehler, und nichts ist geschrieben.
/// Reihenfolge der Sperren: `LeaveYnabGuard`, dann diese, dann `WriteGuard`; kein Weg unter `WriteGuard` nimmt diese.
/// `now` stempelt den Zustand (UTC), `currentMonth` ist der laufende Monat nach Berliner Kalender.
let leaveYnabInListWith
    (connect: unit -> SqliteConnection)
    (figures: unit -> Async<QueryHandlers.PickerFigures option>)
    (currentMonth: string)
    (now: DateTime)
    (switchOver: SqliteConnection -> SqliteTransaction -> unit)
    : Async<Result<StayedActive list, string>> =
    CategoryCommandGuard.exclusive <| async {
        match! CategoryList.loadWith connect with
        | Error message -> return Error message
        | Ok list ->
            match! Budgeting.Persistence.loadCategoryLayoutWith connect with
            | Error message -> return Error message
            | Ok layout ->
                let groups, categories = hiddenInYnabToDeactivate layout list
                let stayedAll (categoryReason: string) (groupReason: string) =
                    (categories |> List.map (fun c -> { Name = c.Name; Reason = categoryReason }))
                    @ (groups |> List.map (fun g -> { Name = g.Group.Name; Reason = groupReason }))
                let! figuresRead =
                    if groups.IsEmpty && categories.IsEmpty then async.Return None
                    else async { let! read = figures () in return Some read }
                try
                    use conn = connect ()
                    if conn.State <> Data.ConnectionState.Open then
                        conn.Open()
                    // Die Prüfungen ohne Schreiben: was deaktiviert wird, was mit welchem Grund aktiv bleibt.
                    let deactivateCategories, deactivateGroups, stayed =
                        match figuresRead with
                        | None -> [], [], []
                        | Some None -> [], [], stayedAll NoCurrentMonthStateText NoCurrentMonthStateText
                        | Some (Some figures) ->
                            let membersOf = groups |> List.map (fun g -> g, groupMembers layout g)
                            let ids =
                                (categories |> List.map categoryGuid)
                                @ (membersOf |> List.collect (fun (_, members) -> members |> List.map categoryGuid))
                                |> List.distinct
                            let availableOf id =
                                figures.Available |> Map.tryFind id |> Option.defaultValue { Amount = 0m; Currency = "EUR" }
                            match futureAssignedForOn conn currentMonth ids with
                            | Error message ->
                                Budgeting.Persistence.logReadFailure "Künftige Monate für das Umschalten auf „ohne YNAB“ lesen" message
                                [], [], stayedAll FutureAssignedUnreadableText GroupFutureAssignedUnreadableText
                            | Ok future ->
                                let futureOf id = future |> Map.tryFind id |> Option.defaultValue []
                                let checkedCategories =
                                    categories
                                    |> List.map (fun c ->
                                        let id = categoryGuid c
                                        id, deactivationCheck c.Name (availableOf id) (futureOf id) |> Result.mapError (fun reason -> { Name = c.Name; Reason = reason }))
                                let checkedGroups =
                                    membersOf
                                    |> List.map (fun (g, members) ->
                                        let checks = members |> List.map (fun c -> let id = categoryGuid c in c.Name, availableOf id, futureOf id)
                                        g.Group.Id, groupDeactivationCheck checks |> Result.mapError (fun reason -> { Name = g.Group.Name; Reason = reason }))
                                let allowed checkedItems = checkedItems |> List.choose (fun (id, check) -> match check with Ok () -> Some id | Error _ -> None)
                                let refused checkedItems = checkedItems |> List.choose (fun (_, check) -> match check with Error stayed -> Some stayed | Ok () -> None)
                                allowed checkedCategories, allowed checkedGroups, refused checkedCategories @ refused checkedGroups
                    let! written =
                        Ledger.CommandHandlers.WriteGuard.exclusive (async {
                            use tx = conn.BeginTransaction()
                            for id in deactivateCategories do
                                Budgeting.Persistence.setCategoryActiveInTransaction conn tx id false now
                            for id in deactivateGroups do
                                Budgeting.Persistence.setCategoryGroupActiveInTransaction conn tx id false now
                            CategoryList.clearHiddenInYnabInTransaction conn tx
                            switchOver conn tx
                            tx.Commit()
                            return Ok stayed
                        })
                    return written
                with ex ->
                    eprintfn "Umschalten auf „ohne YNAB“ festhalten gescheitert (%s)" (ex.GetType().Name)
                    return Error LeaveYnabNotSavedText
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
