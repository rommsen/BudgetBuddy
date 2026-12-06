module CategoryLayoutTests

// Kategorie deaktivieren und eigene Reihenfolge (budgeting-sn2sn, ADR 0088 Punkte 2 und 3): die reinen Regeln
// (Deaktivieren erlaubt, Sichtbarkeit je Monat, Reihenfolge je Gruppe), BBs Zustand in `budget_category_layout`
// über die Handler mit In-Memory-SQLite, die Optionen der Kategorie-Picker und der Rahmen der Budget-Seite.
// Kein Netz: YNAB kommt als Fake.

open System
open Expecto
open Shared.Domain
open Shared.Budgeting
open Server.Budgeting
open Server.Budgeting.Categories

do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }
let private run (a: Async<'T>) = Async.RunSynchronously a

let private alltag = Guid.Parse "aaaaaaaa-0000-0000-0000-000000000001"
let private freizeit = Guid.Parse "aaaaaaaa-0000-0000-0000-000000000002"
let private lebensmittel = Guid.Parse "bbbbbbbb-0000-0000-0000-000000000001"
let private drogerie = Guid.Parse "bbbbbbbb-0000-0000-0000-000000000002"
let private apotheke = Guid.Parse "bbbbbbbb-0000-0000-0000-000000000003"
let private restaurant = Guid.Parse "bbbbbbbb-0000-0000-0000-000000000004"
let private hobby = Guid.Parse "bbbbbbbb-0000-0000-0000-000000000005"

let private november = "2026-11-01"
let private december = "2026-12-01"
let private now = DateTime(2026, 11, 8, 10, 0, 0, DateTimeKind.Utc)

// ============================================
// Rein: Deaktivieren erlaubt?
// ============================================

[<Tests>]
let deactivationCheckTests =
    testList "Kategorie deaktivieren: erlaubt nur ohne Geld (ADR 0088 Punkt 2)" [
        testCase "0 verfügbar und keine künftige Zuweisung: erlaubt" <| fun () ->
            Expect.equal (deactivationCheck "Restaurant" (eur 0m) []) (Ok ()) "erlaubt"
            Expect.equal (deactivationCheck "Restaurant" (eur 0m) [ december, eur 0m ]) (Ok ()) "0 im Dezember zählt nicht"

        testCase "verfügbares Geld: abgelehnt mit Betrag" <| fun () ->
            Expect.equal
                (deactivationCheck "Restaurant" (eur 24.5m) [])
                (Error "Restaurant hat noch 24,50 €. Erst verschieben, dann deaktivieren.")
                "Meldung wie im Prototyp"

        testCase "überzogen: abgelehnt mit Betrag" <| fun () ->
            Expect.equal
                (deactivationCheck "Restaurant" (eur -12m) [])
                (Error "Restaurant ist mit 12,00 € überzogen. Erst ausgleichen, dann deaktivieren.")
                "negativ"

        testCase "Zuweisung in einem künftigen Monat: abgelehnt mit Monat und Betrag" <| fun () ->
            Expect.equal
                (deactivationCheck "Restaurant" (eur 0m) [ december, eur 50m ])
                (Error "Restaurant hat im Dezember 2026 50,00 € zugewiesen. Erst zurücknehmen, dann deaktivieren.")
                "künftig"

        testCase "mehrere Gründe stehen alle in der Meldung" <| fun () ->
            match deactivationCheck "Restaurant" (eur 1m) [ "2027-01-01", eur 5m; december, eur 3m ] with
            | Error message ->
                Expect.stringContains message "1,00 €" "verfügbar"
                Expect.stringContains message "Dezember 2026 3,00 €" "Dezember"
                Expect.stringContains message "Januar 2027 5,00 €" "Januar"
                Expect.isLessThan (message.IndexOf "Dezember") (message.IndexOf "Januar") "nach Monat"
            | Ok () -> failtest "abgelehnt erwartet"
    ]

// ============================================
// Rein: Sichtbarkeit in der Budget-Liste
// ============================================

let private budgetCategory (id: Guid) (name: string) (activity: decimal) (available: decimal) : BudgetCategory =
    { Id = id; Name = name; Assigned = eur 0m; Activity = eur activity; Available = eur available
      Underfunded = None; Target = None; Pause = None; OpenWriteBack = None; TargetInYnab = None; Deactivated = None; CarryoverByBb = None; ActivityInYnab = None }

let private monthOf (groups: (string * BudgetCategory list) list) : BudgetMonth =
    { Month = november; ToBeBudgeted = eur 0m; ToBeBudgetedByBb = None; CopiedAt = None; Groups = groups |> List.map (fun (name, cs) -> { Name = name; Categories = cs }) }

let private shownIds (month: BudgetMonth) =
    month.Groups |> List.collect (fun g -> g.Categories |> List.map (fun c -> c.Id))

[<Tests>]
let visibilityTests =
    testList "Budget-Liste: deaktivierte Kategorien je Monat" [
        testCase "deaktiviert ohne Aktivität und ohne Verfügbares fehlt, die leere Gruppe auch" <| fun () ->
            let month =
                monthOf [ "Alltag", [ budgetCategory lebensmittel "Lebensmittel" -10m 5m ]
                          "Freizeit", [ budgetCategory restaurant "Restaurant" 0m 0m ] ]
            let shown = applyDeactivation (Set.ofList [ restaurant ]) month
            Expect.equal (shownIds shown) [ lebensmittel ] "nur Lebensmittel"
            Expect.equal (shown.Groups |> List.map (fun g -> g.Name)) [ "Alltag" ] "Freizeit ohne Kategorie fällt weg"

        testCase "deaktiviert mit Aktivität oder mit Verfügbarem erscheint, markiert als deaktiviert" <| fun () ->
            let month =
                monthOf [ "Freizeit", [ budgetCategory restaurant "Restaurant" -8m 0m; budgetCategory hobby "Hobby" 0m 3m ]
                          "Alltag", [ budgetCategory lebensmittel "Lebensmittel" 0m 0m ] ]
            let shown = applyDeactivation (Set.ofList [ restaurant; hobby ]) month
            let all = shown.Groups |> List.collect (fun g -> g.Categories)
            Expect.equal (all |> List.map (fun c -> c.Id)) [ restaurant; hobby; lebensmittel ] "alle drei"
            Expect.isTrue (all |> List.filter (fun c -> c.Id <> lebensmittel) |> List.forall isDeactivated) "markiert"
            Expect.isFalse (all |> List.find (fun c -> c.Id = lebensmittel) |> isDeactivated) "aktive ohne Marke"
            Expect.equal (all |> List.find (fun c -> c.Id = lebensmittel)).Deactivated None "aktiv bleibt None"
    ]

// ============================================
// Rein: Reihenfolge je Gruppe
// ============================================

[<Tests>]
let orderTests =
    testList "Reihenfolge je Gruppe (ADR 0088 Punkt 3)" [
        testCase "hoch oben und runter unten ohne Wirkung, sonst tauschen Nachbarn" <| fun () ->
            let order = [ lebensmittel; drogerie; apotheke ]
            Expect.equal (moveWithin StepUp lebensmittel order) order "oben hoch"
            Expect.equal (moveWithin StepDown apotheke order) order "unten runter"
            Expect.equal (moveWithin StepUp drogerie order) [ drogerie; lebensmittel; apotheke ] "hoch"
            Expect.equal (moveWithin StepDown drogerie order) [ lebensmittel; apotheke; drogerie ] "runter"
            Expect.equal (moveWithin StepDown restaurant order) order "unbekannt"

        testCase "neue Kategorien aus YNAB stehen am Ende ihrer Gruppe" <| fun () ->
            Expect.equal
                (orderWithin [ drogerie; lebensmittel ] [ lebensmittel; apotheke; drogerie ])
                [ drogerie; lebensmittel; apotheke ]
                "Apotheke ist neu"

        testCase "unbekannte Ids der gespeicherten Reihenfolge werden ignoriert" <| fun () ->
            Expect.equal
                (orderWithin [ restaurant; drogerie; Guid.NewGuid(); lebensmittel; drogerie ] [ lebensmittel; drogerie ])
                [ drogerie; lebensmittel ]
                "nur was in der Gruppe steht, ohne Dubletten"

        testCase "Gruppenwechsel: die Kategorie steht am Ende der neuen Gruppe und fehlt in der alten" <| fun () ->
            // Restaurant war in Alltag gemerkt, steht in YNAB jetzt in Freizeit.
            let layout =
                { emptyCategoryLayout with
                    Orders = Map.ofList [ alltag, [ restaurant; drogerie; lebensmittel ]; freizeit, [ hobby ] ] }
            let placements = [ alltag, lebensmittel; alltag, drogerie; freizeit, restaurant; freizeit, hobby ]
            Expect.equal (flatCategoryOrder layout placements) [ drogerie; lebensmittel; hobby; restaurant ] "flach"

        testCase "die Seite bekommt die Gruppen in BBs Reihenfolge mit Aktiv" <| fun () ->
            let layout =
                { Deactivated = Set.ofList [ drogerie ]
                  DeactivatedGroups = Set.empty
                  Orders = Map.ofList [ alltag, [ drogerie; lebensmittel ] ] }
            let groups : Server.YnabClient.YnabCategoryGroup list =
                [ { Id = alltag
                    Name = "Alltag"
                    Categories = [ { Id = lebensmittel; Name = "Lebensmittel" }; { Id = drogerie; Name = "Drogerie" } ] } ]
            Expect.equal
                (arrangeGroups layout groups)
                [ { Id = alltag
                    Name = "Alltag"
                    Active = true
                    Categories = [ { Id = drogerie; Name = "Drogerie"; Active = false }; { Id = lebensmittel; Name = "Lebensmittel"; Active = true } ] } ]
                "Drogerie oben und deaktiviert"
    ]

// ============================================
// Handler mit In-Memory-SQLite
// ============================================

let private ynabGroups : Server.YnabClient.YnabCategoryGroup list =
    [ { Id = alltag
        Name = "Alltag"
        Categories = [ { Id = lebensmittel; Name = "Lebensmittel" }; { Id = drogerie; Name = "Drogerie" }; { Id = apotheke; Name = "Apotheke" } ] }
      { Id = freizeit; Name = "Freizeit"; Categories = [ { Id = restaurant; Name = "Restaurant" } ] } ]

let private rawCategory (id: Guid) (name: string) (group: string) (assigned: decimal) (activity: decimal) (available: decimal) : YnabMonthCategory =
    let groupId = match group with "Alltag" -> Some alltag | "Freizeit" -> Some freizeit | _ -> None
    { Id = id; Name = name; GroupName = group; GroupId = groupId; Assigned = eur assigned; Activity = eur activity; Available = eur available
      Target = None; Hidden = false; Deleted = false; Internal = false }

let private rawMonth (month: string) (categories: YnabMonthCategory list) : YnabMonth =
    { Month = month; ToBeBudgeted = eur 0m; Categories = categories }

let private quietMonth (month: string) =
    rawMonth month
        [ rawCategory lebensmittel "Lebensmittel" "Alltag" 0m 0m 0m
          rawCategory drogerie "Drogerie" "Alltag" 0m 0m 0m
          rawCategory apotheke "Apotheke" "Alltag" 0m 0m 0m
          rawCategory restaurant "Restaurant" "Freizeit" 0m 0m 0m ]

/// Ein Port, der YNAB nur liest: Gruppen und Monate aus den Vorgaben, jedes Schreiben ist ein Fehler.
let private portWith (months: Map<string, YnabMonth>) : CategoryPort =
    { FetchGroups = fun () -> async { return Ok ynabGroups }
      CreateCategory = fun _ _ -> failwith "kein Schreiben nach YNAB"
      UpdateCategory = fun _ _ -> failwith "kein Schreiben nach YNAB"
      CreateGroup = fun _ -> failwith "kein Schreiben nach YNAB"
      UpdateGroup = fun _ _ -> failwith "kein Schreiben nach YNAB"
      RefreshMirror = fun () -> failwith "kein Spiegel"
      FetchMonth = fun month -> async { return months |> Map.tryFind month |> Option.map Ok |> Option.defaultValue (Error (BudgetNotFound month)) } }

let private quietPort = portWith (Map.ofList [ november, quietMonth november ])

/// Die Seite Kategorien liest BBs Kategorienliste (budgeting-h5n8x): die Gruppen aus `ynabGroups` stehen darin.
let private readGroups (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection) =
    CategoryLayoutFixture.fillList connect ynabGroups
    match groupsWith connect |> run with
    | Ok groups -> groups
    | Error e -> failtest $"Gruppen erwartet: {e}"

let private categoryIn (groups: ManagedCategoryGroup list) (id: Guid) =
    groups |> List.collect (fun g -> g.Categories) |> List.find (fun c -> c.Id = id)

let private idsOf (groups: ManagedCategoryGroup list) (groupId: Guid) =
    (groups |> List.find (fun g -> g.Id = groupId)).Categories |> List.map (fun c -> c.Id)

[<Tests>]
let handlerTests =
    testList "Deaktivieren und Reihenfolge: Handler mit In-Memory-SQLite" [
        testCase "Deaktivieren und Aktivieren überleben einen neuen Lese-Durchgang" <| fun () ->
            let anchor, connect = CategoryLayoutFixture.isolated ()
            use _ = anchor
            Expect.isTrue (categoryIn (readGroups connect) restaurant).Active "vorher aktiv"
            let deactivated = setCategoryActiveWith connect quietPort november now { CategoryId = restaurant; Active = false } |> run
            Expect.equal deactivated (Ok ()) "deaktiviert"
            Expect.isFalse (categoryIn (readGroups connect) restaurant).Active "neu gelesen deaktiviert"
            Expect.isTrue (categoryIn (readGroups connect) lebensmittel).Active "die anderen bleiben aktiv"
            let activated = setCategoryActiveWith connect quietPort november now { CategoryId = restaurant; Active = true } |> run
            Expect.equal activated (Ok ()) "aktiviert"
            Expect.isTrue (categoryIn (readGroups connect) restaurant).Active "neu gelesen wieder aktiv"

        testCase "Verfügbares im laufenden Monat: abgelehnt mit Betrag, nichts gespeichert" <| fun () ->
            let anchor, connect = CategoryLayoutFixture.isolated ()
            use _ = anchor
            let port =
                portWith (Map.ofList [ november, rawMonth november [ rawCategory restaurant "Restaurant" "Freizeit" 30m -5.5m 24.5m ] ])
            let result = setCategoryActiveWith connect port november now { CategoryId = restaurant; Active = false } |> run
            Expect.equal result (Error (RefusedByBb "Restaurant hat noch 24,50 €. Erst verschieben, dann deaktivieren.")) "abgelehnt"
            Expect.isTrue (categoryIn (readGroups connect) restaurant).Active "bleibt aktiv"

        testCase "Zuweisung in einem künftigen Monat (BBs Soll): abgelehnt mit Monat und Betrag" <| fun () ->
            let anchor, connect = CategoryLayoutFixture.isolated ()
            use _ = anchor
            // Der Dezember ist übernommen, darin hat Restaurant 50 € zugewiesen.
            let decemberRaw = rawMonth december [ rawCategory restaurant "Restaurant" "Freizeit" 50m 0m 50m ]
            let ynab : CommandHandlers.YnabPort =
                { FetchMonth = fun _ -> async { return Ok decemberRaw }
                  SetAssigned = fun _ _ _ -> failwith "kein Schreiben"
                  WriteGoal = (fun _ _ -> async { return Ok () })
                  FetchCategoryGoals = fun () -> async { return Ok [] } }
            match CommandHandlers.observeMonthWith connect ynab now december |> run with
            | Ok _ -> ()
            | Error e -> failtest $"Übernahme erwartet: {e}"
            let result = setCategoryActiveWith connect quietPort november now { CategoryId = restaurant; Active = false } |> run
            Expect.equal
                result
                (Error (RefusedByBb "Restaurant hat im Dezember 2026 50,00 € zugewiesen. Erst zurücknehmen, dann deaktivieren."))
                "abgelehnt"
            Expect.isTrue (categoryIn (readGroups connect) restaurant).Active "bleibt aktiv"

        testCase "mehrere künftige Monate: je Monat gefaltet, ein Monat ohne Zuweisung der Kategorie fehlt" <| fun () ->
            let anchor, connect = CategoryLayoutFixture.isolated ()
            use _ = anchor
            // Dezember: Restaurant 0, eine andere Kategorie 40. Januar: Restaurant 20. Alle Monate kommen aus einer
            // Abfrage; gemischt gefaltet stünde ein falscher Monat oder Betrag in der Meldung.
            let january = "2027-01-01"
            let raw =
                Map.ofList [
                    december, rawMonth december [ rawCategory restaurant "Restaurant" "Freizeit" 0m 0m 0m
                                                  rawCategory lebensmittel "Lebensmittel" "Alltag" 40m 0m 40m ]
                    january, rawMonth january [ rawCategory restaurant "Restaurant" "Freizeit" 20m 0m 20m ] ]
            let ynab : CommandHandlers.YnabPort =
                { FetchMonth = fun month -> async { return Ok raw[month] }
                  SetAssigned = fun _ _ _ -> failwith "kein Schreiben"
                  WriteGoal = (fun _ _ -> async { return Ok () })
                  FetchCategoryGoals = fun () -> async { return Ok [] } }
            for month in [ december; january ] do
                match CommandHandlers.observeMonthWith connect ynab now month |> run with
                | Ok _ -> ()
                | Error e -> failtest $"Übernahme {month} erwartet: {e}"
            let result = setCategoryActiveWith connect quietPort november now { CategoryId = restaurant; Active = false } |> run
            Expect.equal
                result
                (Error (RefusedByBb "Restaurant hat im Januar 2027 20,00 € zugewiesen. Erst zurücknehmen, dann deaktivieren."))
                "nur der Januar"
            let others = setCategoryActiveWith connect quietPort november now { CategoryId = lebensmittel; Active = false } |> run
            Expect.equal
                others
                (Error (RefusedByBb "Lebensmittel hat im Dezember 2026 40,00 € zugewiesen. Erst zurücknehmen, dann deaktivieren."))
                "die andere Kategorie nur im Dezember"

        testCase "YNAB nicht lesbar: kein Deaktivieren" <| fun () ->
            let anchor, connect = CategoryLayoutFixture.isolated ()
            use _ = anchor
            let result = setCategoryActiveWith connect (portWith Map.empty) november now { CategoryId = restaurant; Active = false } |> run
            Expect.equal result (Error (BudgetNotFound november)) "YNAB-Fehler"
            Expect.isTrue (categoryIn (readGroups connect) restaurant).Active "bleibt aktiv"

        testCase "die Reihenfolge überlebt einen neuen Lese-Durchgang, Deaktivieren bleibt dabei" <| fun () ->
            let anchor, connect = CategoryLayoutFixture.isolated ()
            use _ = anchor
            Expect.equal (idsOf (readGroups connect) alltag) [ lebensmittel; drogerie; apotheke ] "vorher YNAB"
            setCategoryActiveWith connect quietPort november now { CategoryId = drogerie; Active = false } |> run |> ignore
            let saved = setCategoryOrderWith connect now { GroupId = alltag; CategoryIds = [ apotheke; drogerie; lebensmittel ] } |> run
            Expect.equal saved (Ok ()) "gemerkt"
            let groups = readGroups connect
            Expect.equal (idsOf groups alltag) [ apotheke; drogerie; lebensmittel ] "neu gelesen in BBs Reihenfolge"
            Expect.isFalse (categoryIn groups drogerie).Active "Drogerie bleibt deaktiviert"
            // Eine zweite Reihenfolge ersetzt die erste.
            setCategoryOrderWith connect now { GroupId = alltag; CategoryIds = [ lebensmittel; apotheke ] } |> run |> ignore
            Expect.equal (idsOf (readGroups connect) alltag) [ lebensmittel; apotheke; drogerie ] "nicht genannt steht am Ende"

        testCase "eine ungültige Reihenfolge wird abgelehnt und nicht gespeichert" <| fun () ->
            let anchor, connect = CategoryLayoutFixture.isolated ()
            use _ = anchor
            let result = setCategoryOrderWith connect now { GroupId = alltag; CategoryIds = [ apotheke; apotheke ] } |> run
            Expect.isError result "doppelt"
            Expect.equal (idsOf (readGroups connect) alltag) [ lebensmittel; drogerie; apotheke ] "unverändert"

        testCase "die Budget-Seite lässt eine deaktivierte Kategorie ohne Geld weg und zeigt eine mit Aktivität markiert" <| fun () ->
            let anchor, connect = CategoryLayoutFixture.isolated ()
            use _ = anchor
            setCategoryActiveWith connect quietPort november now { CategoryId = restaurant; Active = false } |> run |> ignore
            setCategoryActiveWith connect quietPort november now { CategoryId = drogerie; Active = false } |> run |> ignore
            let raw =
                rawMonth november
                    [ rawCategory lebensmittel "Lebensmittel" "Alltag" 100m -20m 80m
                      rawCategory drogerie "Drogerie" "Alltag" 0m -4m -4m
                      rawCategory restaurant "Restaurant" "Freizeit" 0m 0m 0m ]
            let ynab : CommandHandlers.YnabPort =
                { FetchMonth = fun _ -> async { return Ok raw }
                  SetAssigned = fun _ _ _ -> failwith "kein Schreiben"
                  WriteGoal = (fun _ _ -> async { return Ok () })
                  FetchCategoryGoals = fun () -> async { return Ok [] } }
            let ledger : CommandHandlers.LedgerActivityPort =
                { LoadMonthlyActivity = fun _ _ -> async { return Map.empty }
                  LoadFirstEntryDate = fun () -> async { return None } }
            match QueryHandlers.budgetMonthWithLedger ledger connect ynab now (Server.Budgeting.Domain.monthKeyOf now) november |> run with
            | Ok month ->
                let all = month.Groups |> List.collect (fun g -> g.Categories)
                Expect.equal (all |> List.map (fun c -> c.Id)) [ lebensmittel; drogerie ] "Restaurant fehlt"
                Expect.isTrue (all |> List.find (fun c -> c.Id = drogerie) |> isDeactivated) "Drogerie markiert"
            | Error e -> failtest $"Monat erwartet: {e}"
    ]

[<Tests>]
let mirrorTests =
    // Geteilt: die In-Memory-DB. Der Kategorie-Spiegel schreibt `ledger_categories` über die gemeinsame Verbindung
    // (`Ledger.Persistence.upsertCategories`), BBs Zustand liegt deshalb dort mit. Die DB-Listen laufen nacheinander in
    // dieser Gruppe, parallel zum Rest (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Deaktivieren und Reihenfolge: Kategorie-Spiegel auf der gemeinsamen Datenbank" [
        testCase "der Kategorie-Spiegel überschreibt Deaktivieren und Reihenfolge nicht" <| fun () ->
            Ledger.Persistence.initializeLedgerSchema ()
            Budgeting.Persistence.initializeBudgetingSchema ()
            let connect = global.Persistence.getConnection
            let groupId = Guid.NewGuid()
            let first, second = Guid.NewGuid(), Guid.NewGuid()
            setCategoryOrderWith connect now { GroupId = groupId; CategoryIds = [ second; first ] } |> run |> ignore
            setCategoryActiveWith connect quietPort november now { CategoryId = first; Active = true } |> run |> ignore
            setCategoryActiveWith connect (portWith (Map.ofList [ november, rawMonth november [ rawCategory second "Zweite" "G" 0m 0m 0m ] ])) november now { CategoryId = second; Active = false }
            |> run
            |> ignore
            let mirrored : YnabCategory list =
                [ { Id = YnabCategoryId first; Name = "Erste neu"; GroupName = "G"; Available = None; Hidden = false }
                  { Id = YnabCategoryId second; Name = "Zweite neu"; GroupName = "G"; Available = None; Hidden = false } ]
            refreshMirrorWith (fun () -> async { return Ok { Categories = mirrored; Groups = [] } }) Ledger.Persistence.upsertCategories (fun () -> async.Return (fun _ -> async.Return ())) |> run
            match Budgeting.Persistence.loadCategoryLayoutWith connect |> run with
            | Ok layout ->
                Expect.equal (layout.Orders |> Map.tryFind groupId) (Some [ second; first ]) "Reihenfolge bleibt"
                Expect.isTrue (layout.Deactivated.Contains second) "deaktiviert bleibt"
                Expect.isFalse (layout.Deactivated.Contains first) "aktiv bleibt"
            | Error message -> failtest message
    ]

// ============================================
// Abfragen: Picker und Rahmen
// ============================================

/// BBs Kategorienliste für den Picker (budgeting-h5n8x): Alltag mit Lebensmittel, Drogerie, Apotheke, Freizeit mit
/// Restaurant und der in YNAB ausgeblendeten Hobby.
let private pickerList : CategoryList.CategoryList =
    let group (id: Guid) (name: string) (position: int) : CategoryList.ListedGroup =
        { Id = id; Name = name; Position = position; HiddenInYnab = false; DeletedInYnab = false }
    let category (groupId: Guid) (position: int) (id: Guid) (name: string) : CategoryList.ListedCategory =
        { Id = YnabCategoryId id
          GroupId = Some groupId
          Name = name
          Kind = CategoryList.Normal
          Position = position
          HiddenInYnab = false
          DeletedInYnab = false }
    { Groups =
        [ { Group = group alltag "Alltag" 0
            Categories =
              [ category alltag 0 lebensmittel "Lebensmittel"; category alltag 1 drogerie "Drogerie"; category alltag 2 apotheke "Apotheke" ] }
          { Group = group freizeit "Freizeit" 1
            Categories = [ category freizeit 0 restaurant "Restaurant"; { category freizeit 1 hobby "Hobby" with HiddenInYnab = true } ] } ]
      Ungrouped = [] }

[<Tests>]
let queryTests =
    testList "Kategorie-Picker und Rahmen in BBs Reihenfolge ohne deaktivierte" [
        testCase "die Picker-Optionen enthalten keine deaktivierte Kategorie und folgen der BB-Reihenfolge" <| fun () ->
            let anchor, connect = CategoryLayoutFixture.isolated ()
            use _ = anchor
            setCategoryActiveWith connect quietPort november now { CategoryId = drogerie; Active = false } |> run |> ignore
            setCategoryOrderWith connect now { GroupId = alltag; CategoryIds = [ apotheke; drogerie; lebensmittel ] } |> run |> ignore
            setCategoryOrderWith connect now { GroupId = freizeit; CategoryIds = [ hobby; restaurant ] } |> run |> ignore
            let options =
                pickerOptionsWith
                    (fun () -> async { return Ok pickerList })
                    (fun () -> async { return None })
                    (fun () -> Budgeting.Persistence.loadCategoryLayoutWith connect)
                |> run
            match options with
            | Ok categories ->
                Expect.equal
                    (categories |> List.map (fun c -> c.Name))
                    [ "Apotheke"; "Lebensmittel"; "Hobby"; "Restaurant" ]
                    "ohne Drogerie, BBs Reihenfolge, die in YNAB versteckte bleibt für Versteckt"
            | Error e -> failtest $"Optionen erwartet: {e}"

        testCase "ist BBs Zustand nicht lesbar, kommen die Optionen in der Folge der Liste" <| fun () ->
            let options =
                pickerOptionsWith
                    (fun () -> async { return Ok pickerList })
                    (fun () -> async { return None })
                    (fun () -> async { return Error "kaputt" })
                |> run
            Expect.equal
                (options |> Result.map (List.map (fun c -> c.Name)))
                (Ok [ "Lebensmittel"; "Drogerie"; "Apotheke"; "Restaurant"; "Hobby" ])
                "Folge der Liste, nichts weg"

        testCase "der YNAB-Decoder liefert Gruppe und Kategorie in YNABs Folge, auch ausgeblendete" <| fun () ->
            let body =
                $"""{{"data":{{"category_groups":[{{"id":"{alltag}","name":"Alltag","categories":[{{"id":"{lebensmittel}"}},{{"id":"{drogerie}","hidden":true}}]}},{{"id":"{freizeit}","name":"Leer"}}]}}}}"""
            Expect.equal
                (Thoth.Json.Net.Decode.fromString Server.YnabClient.categoryPlacementsDecoder body)
                (Ok [ alltag, lebensmittel; alltag, drogerie ])
                "Paare"
    ]

// ============================================
// Targets anwenden ohne deaktivierte Kategorien (budgeting-t7dka)
// ============================================

[<Tests>]
let pureTargetsTests =
    testList "Targets anwenden lässt in BB deaktivierte Kategorien weg (rein)" [
        testCase "eine deaktivierte Kategorie mit Fehlbetrag fehlt in Zeilen und übersprungen, die aktive bleibt" <| fun () ->
            // Regressionstest budgeting-t7dka: vorher bekam die deaktivierte Kategorie eine Zeile.
            let withUnder (c: BudgetCategory) (under: decimal) = { c with Underfunded = Some (eur under) }
            let month =
                monthOf
                    [ "Alltag", [ withUnder (budgetCategory lebensmittel "Lebensmittel" 0m 0m) 40m ]
                      "Freizeit",
                      [ { withUnder (budgetCategory restaurant "Restaurant" 0m 10m) 30m with Deactivated = Some true }
                        { withUnder (budgetCategory hobby "Hobby" 0m 5m) 20m with Deactivated = Some true; Pause = Some PausedInBb } ] ]
            let lines, skipped = targetApplicationLines month
            Expect.equal (lines |> List.map (fun l -> l.CategoryId)) [ lebensmittel ] "nur Lebensmittel"
            Expect.isEmpty skipped "deaktiviert und pausiert steht nicht unter übersprungen"
            Expect.equal (targetApplicationTotal month) (eur 40m) "die Summe der Leiste ohne Restaurant"
    ]

/// Ein Monatsziel von 50 € (Bedarf), damit BB einen Fehlbetrag rechnet.
let private monthlyNeed : Target =
    { Goal = eur 50m; Rhythm = Months 1; Kind = Need; Date = None; NeedsWholeAmount = None; Day = None; CreatedIn = None }

/// Lebensmittel aktiv, Restaurant mit 10 € Verfügbarem; beide mit Monatsziel und Fehlbetrag.
let private targetMonth : YnabMonth =
    { rawMonth november
        [ { rawCategory lebensmittel "Lebensmittel" "Alltag" 0m 0m 0m with Target = Some monthlyNeed }
          { rawCategory restaurant "Restaurant" "Freizeit" 0m 0m 10m with Target = Some monthlyNeed } ] with
        ToBeBudgeted = eur 500m }

/// YNAB als Fake mit dem Monat `targetMonth`: jedes Zuweisen wird als (Kategorie, Milliunits) mitgeschrieben.
let private targetPort () : CommandHandlers.YnabPort * ResizeArray<Guid * int64> =
    let writes = ResizeArray<Guid * int64>()
    { FetchMonth = fun _ -> async { return Ok targetMonth }
      SetAssigned = fun _ id milliunits -> async { lock writes (fun () -> writes.Add((id, milliunits))); return Ok () }
      WriteGoal = (fun _ _ -> async { return Ok () })
      FetchCategoryGoals = fun () -> async { return Ok (BudgetEventsFixture.goalsOf targetMonth) } },
    writes

let private quietLedger : CommandHandlers.LedgerActivityPort =
    { LoadMonthlyActivity = fun _ _ -> async { return Map.empty }
      LoadFirstEntryDate = fun () -> async { return None } }

let private decisionsFor (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection) (id: Guid) =
    match Budgeting.Persistence.loadMovementsWith connect { CategoryId = Some id; Month = None; Origin = None } |> run with
    | Ok found -> found |> List.filter (fun m -> not (isFromYnab m.Origin))
    | Error message -> failtest message

let private emptyShown : TargetPreview =
    { Month = november; Lines = []; Skipped = []; Total = eur 0m; ToBeBudgeted = eur 0m; ToBeBudgetedAfter = eur 0m
      CommandId = Some (Guid.NewGuid()) }

[<Tests>]
let targetsHandlerTests =
    testList "Targets anwenden lässt in BB deaktivierte Kategorien weg (Handler)" [
        testCase "Vorschau und Anwenden übergehen eine deaktivierte Kategorie mit Verfügbarem und Fehlbetrag" <| fun () ->
            // Regressionstest budgeting-t7dka: vorher wies Targets anwenden der deaktivierten Kategorie Geld zu.
            let anchor, connect = CategoryLayoutFixture.isolated ()
            use _ = anchor
            use conn = connect ()
            Budgeting.Persistence.setCategoryActiveOn conn restaurant false now
            let port, writes = targetPort ()
            let shown =
                match CommandHandlers.previewWithLedger quietLedger connect port now (Server.Budgeting.Domain.monthKeyOf now) november |> run with
                | Ok p -> p
                | Error e -> failtest $"Vorschau erwartet: {e}"
            Expect.equal (shown.Lines |> List.map (fun l -> l.CategoryId)) [ lebensmittel ] "nur Lebensmittel"
            Expect.isEmpty shown.Skipped "Restaurant steht nicht unter übersprungen"
            // Fester Wert statt Summe der Zeilen: `Total` ist selbst die Summe der Zeilen und bliebe sonst immer grün.
            Expect.equal shown.Total (eur 50m) "Summe ohne Restaurant: nur der Fehlbetrag von Lebensmittel"
            match CommandHandlers.applyWithLedger quietLedger connect port now (Server.Budgeting.Domain.monthKeyOf now) november { shown with CommandId = Some (Guid.NewGuid()) } |> run with
            | Ok (Applied _) -> ()
            | other -> failtest $"Applied erwartet: {other}"
            Expect.equal (writes |> Seq.map fst |> List.ofSeq) [ lebensmittel ] "nur Lebensmittel geht nach YNAB"
            Expect.isEmpty (decisionsFor connect restaurant) "für Restaurant kein Ereignis"
            Expect.equal (decisionsFor connect lebensmittel |> List.length) 1 "für Lebensmittel die Entscheidung"

        testCase "ist der Deaktivieren-Zustand nicht lesbar, lehnen Vorschau und Anwenden ab und senden nichts" <| fun () ->
            // Regressionstest budgeting-t7dka: ein leeres Set beim Lesefehler wiese deaktivierten Kategorien Geld zu.
            let anchor, connect = CategoryLayoutFixture.isolated ()
            use _ = anchor
            use conn = connect ()
            Dapper.SqlMapper.Execute(conn, "DROP TABLE budget_category_layout") |> ignore
            let port, writes = targetPort ()
            let unreadable = Error (YnabError.LocalReadFailed Budgeting.Persistence.CategoryLayoutUnreadableText)
            Expect.equal (CommandHandlers.previewWithLedger quietLedger connect port now (Server.Budgeting.Domain.monthKeyOf now) november |> run) unreadable "Vorschau abgelehnt"
            let applied = CommandHandlers.applyWithLedger quietLedger connect port now (Server.Budgeting.Domain.monthKeyOf now) november emptyShown |> run
            Expect.equal (applied |> Result.map ignore) unreadable "Anwenden abgelehnt"
            Expect.isEmpty writes "nichts nach YNAB"
            Expect.isEmpty (decisionsFor connect lebensmittel) "keine Entscheidung festgehalten"

        testCase "aus einer deaktivierten Kategorie mit Verfügbarem lässt sich weiter verschieben" <| fun () ->
            let anchor, connect = CategoryLayoutFixture.isolated ()
            use _ = anchor
            use conn = connect ()
            Budgeting.Persistence.setCategoryActiveOn conn restaurant false now
            let port, writes = targetPort ()
            let request : MoveRequest =
                { Source = CategorySide restaurant; Target = CategorySide lebensmittel; Amount = eur 10m; CommandId = Some (Guid.NewGuid()) }
            match CommandHandlers.moveMoneyWith connect port now (Server.Budgeting.Domain.monthKeyOf now) november request |> run with
            | Ok (Ok _) -> ()
            | other -> failtest $"Verschieben erwartet: {other}"
            Expect.equal (writes |> Seq.map fst |> Set.ofSeq) (Set.ofList [ restaurant; lebensmittel ]) "beide Seiten nach YNAB"
    ]
