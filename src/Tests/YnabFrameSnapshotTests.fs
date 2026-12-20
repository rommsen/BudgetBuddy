/// Der Rahmen der Budget-Seite aus BB (budgeting-yx51n, ADR 0101 Punkt 3, budgeting-mz7gg): das gehaltene
/// Monatsfenster, erweitert um den laufenden und den nächsten Monat, und die Platzierung aus BBs Kategorienliste in BBs
/// Reihenfolge. Seit budgeting-tehy1 liest der Rahmen nichts mehr aus YNAB nach; das Fenster bleibt, wie es zuletzt
/// gehalten wurde.
module YnabFrameSnapshotTests

open System
open Expecto
open Shared.Domain
open Shared.Budgeting
open Server.Budgeting
open Server.Budgeting.Domain

let private run x = Async.RunSynchronously x

let private today = DateOnly(2026, 11, 20)

let private now = DateTime(2026, 11, 20, 9, 0, 0, DateTimeKind.Utc)

/// Ein Rahmen-Port auf der Datenbank `connect` (gehaltenes Fenster, BBs Layout), ohne ausgeblendete Leiste.
let private portOn (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection) : QueryHandlers.BudgetFramePort =
    { LoadMonthWindow = Budgeting.Persistence.loadMonthWindowWith connect
      LoadCategoryLayout = fun () -> Budgeting.Persistence.loadCategoryLayoutWith connect
      LoadMonthStartHidden = fun _ -> async { return Ok [] } }

/// Eine Kategorienliste aus Gruppen mit ihren Kategorien in dieser Folge.
let private listOf (groups: (Guid * Guid list) list) : CategoryList.CategoryList =
    { Groups =
        groups
        |> List.mapi (fun gi (groupId, categoryIds) ->
            let group : CategoryList.ListedGroup =
                { Id = groupId; Name = $"Gruppe {gi}"; Position = gi; HiddenInYnab = false; DeletedInYnab = false }
            let categoryOf ci id : CategoryList.ListedCategory =
                { Id = YnabCategoryId id
                  GroupId = Some groupId
                  Name = $"Kategorie {gi}.{ci}"
                  Kind = CategoryList.Normal
                  Position = ci
                  HiddenInYnab = false
                  DeletedInYnab = false }
            let entry : CategoryList.CategoryListGroup = { Group = group; Categories = List.mapi categoryOf categoryIds }
            entry)
      Ungrouped = [] }

let private frameOk (port: QueryHandlers.BudgetFramePort) (list: CategoryList.CategoryList) : BudgetFrame =
    match QueryHandlers.frameWithoutYnab port (fun () -> async { return Ok list }) today |> run with
    | Ok frame -> frame
    | Error e -> failtestf "Rahmen erwartet: %A" e

let private hold (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection) (months: string list) =
    use conn = connect ()
    Budgeting.Persistence.holdMonthWindowOn conn { Months = months; FetchedAt = now.AddHours -1.0 }

// ============================================
// Rahmen lesen (eigene Datenbank je Fall)
// ============================================

let private handlerTests =
    testList "Rahmen aus BBs Datenbank" [
        // Gegenprobe: in `openMonthsWithoutYnab` das gehaltene Fenster nicht gelesen, dann fehlen September und Oktober.
        testCase "Der Rahmen nimmt das gehaltene Fenster und ergänzt den laufenden und den nächsten Monat" <| fun () ->
            let anchor, connect = BudgetEventsFixture.isolatedDb ()
            use _ = anchor
            hold connect [ "2026-09-01"; "2026-10-01"; "2026-11-01" ]

            let frame = frameOk (portOn connect) (listOf [])

            Expect.equal frame.Months [ "2026-09-01"; "2026-10-01"; "2026-11-01"; "2026-12-01" ] "Fenster und Dezember"

        testCase "Ist das gehaltene Fenster nicht lesbar, zeigt der Rahmen den laufenden und den nächsten Monat" <| fun () ->
            let anchor, connect = BudgetEventsFixture.isolatedDb ()
            use _ = anchor
            let port = { portOn connect with LoadMonthWindow = fun () -> async { return Error Budgeting.Persistence.YnabFrameUnreadableText } }

            Expect.equal (frameOk port (listOf [])).Months [ "2026-11-01"; "2026-12-01" ] "nur die beiden"

        // Gegenprobe: in `frameOf` BBs Layout nicht angewendet, dann steht die Folge der Liste.
        testCase "Eine Kategorie ohne Rang steht am Ende ihrer Gruppe in BBs Reihenfolge" <| fun () ->
            let anchor, connect = BudgetEventsFixture.isolatedDb ()
            use _ = anchor
            let g, h = Guid.NewGuid(), Guid.NewGuid()
            let a, b, neu, x = Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()
            do
                use conn = connect ()
                Budgeting.Persistence.saveCategoryOrderOn conn g [ b; a ] now
            // In der Folge der Liste steht die Kategorie ohne Rang vorn in ihrer Gruppe.
            let list = listOf [ g, [ neu; a; b ]; h, [ x ] ]

            Expect.equal (frameOk (portOn connect) list).CategoryOrder [ b; a; neu; x ] "BBs Reihenfolge, die ohne Rang am Ende der Gruppe"
    ]

// ============================================
// Live-Port des Rahmens (Doktrin Punkt 3)
// ============================================

let private liveTests =
    // Geteilt: die Datenbank der Anwendung. Das Fenster ist dort einmal gehalten (Kopfzeile `id = 1`); nur dieser Fall
    // schreibt es, mit dem laufenden Monat der echten Uhr, den der Rahmen ohnehin zeigt.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Live-Port des Rahmens" [
        testCase "localFramePort liest Fenster und BBs Reihenfolge aus der Datenbank der Anwendung" <| fun () ->
            Budgeting.Persistence.initializeBudgetingSchema ()
            let port = Server.Api.localFramePort
            let g, a, b = Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()
            let current = DateTime.UtcNow
            let window : YnabMonthWindow =
                { Months = [ DateTime(current.Year, current.Month, 1).ToString("yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture) ]
                  FetchedAt = now }
            do
                use conn = global.Persistence.getConnection ()
                Budgeting.Persistence.holdMonthWindowOn conn window
                Budgeting.Persistence.saveCategoryOrderOn conn g [ b; a ] now
            Expect.equal (port.LoadMonthWindow () |> run) (Ok (Some window)) "der Port liest das Fenster"
            match port.LoadCategoryLayout () |> run with
            | Ok layout -> Expect.equal (layout.Orders |> Map.tryFind g) (Some [ b; a ]) "BBs Reihenfolge aus derselben Datenbank"
            | Error e -> failtest e
    ]

// budgeting-yx51n
[<Tests>]
let tests = testList "Rahmen der Budget-Seite aus BB" [ handlerTests; liveTests ]
