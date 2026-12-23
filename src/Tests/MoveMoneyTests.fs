module Tests.MoveMoneyTests

// budgeting-afd8h, ADR 0069: "Verschieben" und "Zuweisen". Reine Planung und die Abläufe gegen In-Memory-SQLite
// mit einem Fake für BBs Monat (`OnlyInBb`).

open System
open System.Collections.Generic

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open FsCheck
open Shared.Domain
open Shared.Budgeting
open Server.Budgeting
open Server.Budgeting.CommandHandlers

let private eur (milliunits: int64) : Money =
    { Amount = decimal milliunits / 1000m; Currency = "EUR" }

let private budgetCategory name (assigned: int64) : BudgetCategory =
    { Id = Guid.NewGuid()
      Name = name
      Assigned = eur assigned
      Activity = eur 0L
      Available = eur assigned
      Underfunded = None
      Target = None
      Pause = None
      Deactivated = None }

let private monthWith (cats: BudgetCategory list) : BudgetMonth =
    { Month = "2026-11-01"
      ToBeBudgeted = eur 100000L
      MonthOverspent = None; PreviousMonthOverspent = None; MonthOverspentParts = None; PreviousMonthOverspentParts = None; CopiedAt = None
      Groups = [ { Name = "Alltag"; Categories = cats } ] }

let private request source target (amount: int64) : MoveRequest =
    { Source = source; Target = target; Amount = eur amount; CommandId = None }

let private planOk month req =
    match Domain.planMove month req with
    | Ok plan -> plan
    | Error e -> failtest $"Plan erwartet: {e}"

let private planErrorOf month req =
    match Domain.planMove month req with
    | Ok plan -> failtest $"Ablehnung erwartet: {plan}"
    | Error e -> e

let private planTests =
    let a = budgetCategory "Lebensmittel" 100000L
    let b = budgetCategory "Urlaub" 20000L
    let month = monthWith [ a; b ]
    testList "planMove" [
        test "Zwischen zwei Kategorien entstehen zwei Zeilen, Quelle zuerst, neu = alt ∓ Betrag" {
            let plan = planOk month (request (CategorySide a.Id) (CategorySide b.Id) 30000L)
            Expect.equal plan.Origin MoneyMoved "Herkunft"
            Expect.equal (plan.Lines |> List.map (fun l -> l.CategoryId, l.OldAssigned, l.NewAssigned))
                [ a.Id, eur 100000L, eur 70000L; b.Id, eur 20000L, eur 50000L ] "Beträge und Reihenfolge"
        }
        test "Das Raster läuft bei keinem Betrag über" {
            Expect.isTrue (isOnTenMilliunits { Amount = Decimal.MaxValue; Currency = "EUR" }) "ganze Zahl"
            Expect.isFalse (isOnTenMilliunits { Amount = 12.345m; Currency = "EUR" }) "12345 Milliunits"
            Expect.isTrue (isOnTenMilliunits { Amount = -12.35m; Currency = "EUR" }) "negativ auf dem Raster"
        }
        test "Aus Zu verteilen entsteht eine Zeile mit Herkunft Zuweisen" {
            let plan = planOk month (request ToBeBudgetedSide (CategorySide b.Id) 30000L)
            Expect.equal plan.Origin MoneyAssigned "Herkunft"
            Expect.equal (plan.Lines |> List.map (fun l -> l.CategoryId, l.NewAssigned)) [ b.Id, eur 50000L ] "Ziel steigt"
        }
        test "Zurück nach Zu verteilen senkt die Kategorie" {
            let plan = planOk month (request (CategorySide a.Id) ToBeBudgetedSide 30000L)
            Expect.equal plan.Origin MoneyAssigned "Herkunft"
            Expect.equal (plan.Lines |> List.map (fun l -> l.CategoryId, l.NewAssigned)) [ a.Id, eur 70000L ] "Quelle sinkt"
        }
        test "Ein negatives neues Zugewiesen ist gültig: die Kategorie lebt vom Vortrag" {
            let carried = { budgetCategory "Vortrag" 0L with Available = eur 100000L }
            let plan = planOk (monthWith [ carried; b ]) (request (CategorySide carried.Id) (CategorySide b.Id) 50000L)
            Expect.equal plan.Lines.Head.NewAssigned (eur -50000L) "negativ, kein Fehler"
        }
        test "Betrag 0 und negativer Betrag werden abgelehnt" {
            for amount in [ 0L; -10000L ] do
                let e = planErrorOf month (request (CategorySide a.Id) (CategorySide b.Id) amount)
                Expect.stringContains e "größer als 0" "Grund"
        }
        test "Ein Betrag neben dem Cent-Raster wird abgelehnt" {
            let e = planErrorOf month (request (CategorySide a.Id) (CategorySide b.Id) 12345L)
            Expect.stringContains e "Cent" "Grund"
        }
        test "Quelle gleich Ziel wird abgelehnt, auch zweimal Zu verteilen" {
            Expect.stringContains (planErrorOf month (request (CategorySide a.Id) (CategorySide a.Id) 10000L)) "verschieden" "Kategorie"
            Expect.stringContains (planErrorOf month (request ToBeBudgetedSide ToBeBudgetedSide 10000L)) "verschieden" "Zu verteilen"
        }
        // infrastructure-vp308: die Ablehnung nannte Guid und Monatsschlüssel ("Die Kategorie {id} fehlt im
        // Monat {month}"), obwohl ein Mensch sie liest.
        test "Eine im Monat fehlende Kategorie wird abgelehnt, auf jeder Seite, ohne Guid und Monatsschlüssel" {
            let missing = Guid.NewGuid()
            for side, req in [ "Quelle", request (CategorySide missing) (CategorySide b.Id) 10000L
                               "Ziel", request (CategorySide a.Id) (CategorySide missing) 10000L ] do
                let e = planErrorOf month req
                Expect.equal e Domain.CategoryNotVisibleText side
                Expect.isFalse (e.Contains (string missing)) $"{side}: keine Guid"
                Expect.isFalse (e.Contains month.Month) $"{side}: kein Monatsschlüssel"
        }
        // ynab-sync-hvgyk: Wortlaut ohne YNAB.
        test "Ein altes Zugewiesen neben dem Raster wird abgelehnt, der Grund nennt die Nachkommastellen" {
            let odd = budgetCategory "Krumm" 12345L
            match Domain.planMove (monthWith [ odd; b ]) (request (CategorySide odd.Id) (CategorySide b.Id) 10000L) with
            | Ok plan -> failtest $"Ablehnung erwartet: {plan}"
            | Error e ->
                Expect.equal e "Der Betrag für Krumm hat mehr als zwei Nachkommastellen, deshalb wird nichts verschoben." "Grund"
        }
        test "Alle Gründe werden zusammen gemeldet" {
            let e = planErrorOf month (request (CategorySide (Guid.NewGuid())) (CategorySide (Guid.NewGuid())) 0L)
            Expect.stringContains e "größer als 0" "Betrag"
            Expect.stringContains e Domain.CategoryNotVisibleText "Kategorie"
        }
    ]

let private monthKey = "2026-11-01"
let private now = DateTime(2026, 10, 30, 9, 0, 0, DateTimeKind.Utc)
let private run x = Async.RunSynchronously x

/// BBs Monat als Fake (`OnlyInBb`). Kategorien als (Id, Name, Zugewiesen) in Milliunits. Beim ersten Lesen eines
/// Monats bekommt jede Kategorie ihr Zugewiesen als gespeicherte Beobachtung im Monats-Stream: so beginnt BBs Faltung
/// auf diesen Werten. Zugewiesen im gelieferten Monat ist BBs Faltung.
type private FakeMonth(categories: (Guid * string * int64) list) as this =
    let seeded = HashSet<string>()
    member val Reads = 0 with get, set
    /// Die gelesenen Monate in der Reihenfolge des Lesens.
    member val ReadMonths = ResizeArray<string>()
    member val FailRead = false with get, set
    /// Läuft bei jedem Lesen des Monats, vor der Antwort.
    member val OnRead : unit -> unit = ignore with get, set
    /// Hält den Startstand des Monats einmal fest.
    member _.Seed (key: string) : unit =
        if seeded.Add key then
            let monthId =
                match Budgeting.Events.monthIdOf key with
                | Ok id -> id
                | Error message -> failwith message
            use conn = global.Persistence.getConnection ()
            for id, name, assigned in categories do
                Budgeting.Persistence.appendOn
                    conn
                    (Budgeting.Events.MonthStream monthId)
                    [ romanAt (DateTime(2026, 10, 1, 8, 0, 0, DateTimeKind.Utc)),
                      Budgeting.Events.BudgetEvent.AssignmentChangeObservedInYnab
                          { Month = monthId; CategoryId = id; CategoryName = name; PreviousAssigned = 0L; Assigned = assigned } ]
                |> ignore
    /// BBs Soll einer Kategorie aus der Faltung des Monats-Streams.
    member _.AssignedIn (key: string) (categoryId: Guid) : int64 =
        this.Seed key
        use conn = global.Persistence.getConnection ()
        match Budgeting.Persistence.loadMonthEventsOn conn key with
        | Ok events -> (Assignments.stateOf (Assignments.foldMonth events) categoryId).Assigned
        | Error message -> failwith message
    /// Eine Zuweisung in BB auf einem anderen Weg (etwa einem anderen Gerät), nach dem Anzeigen.
    member _.AssignInBb (key: string) (categoryId: Guid) (assigned: int64) : unit =
        let old = this.AssignedIn key categoryId
        let line : Budgeting.Persistence.PlannedLine = { CategoryId = categoryId; CategoryName = "K"; OldAssigned = old; NewAssigned = assigned }
        Budgeting.Persistence.recordDecision None (romanAt now) key MoneyAssigned [ line ] [] |> Async.RunSynchronously |> ignore
    member _.Load (key: string) : Async<YnabResult<YnabMonth>> =
        async {
            this.Reads <- this.Reads + 1
            this.ReadMonths.Add key
            this.OnRead ()
            if this.FailRead then
                return Error (YnabError.LocalReadFailed "Lesen scheitert")
            else
                return
                    Ok
                        { Month = key
                          ToBeBudgeted = eur 100000L
                          Categories =
                            categories
                            |> List.map (fun (id, name, _) ->
                                let assigned = this.AssignedIn key id
                                { Id = id
                                  Name = name
                                  GroupName = "Alltag"
                                  GroupId = None
                                  Assigned = eur assigned
                                  Activity = eur 0L
                                  Available = eur assigned
                                  Target = None
                                  Hidden = false
                                  Deleted = false
                                  Internal = false }) }
        }
    member _.Destination : WriteDestination = OnlyInBb this.Load

let private fake () =
    let a, b = Guid.NewGuid(), Guid.NewGuid()
    FakeMonth([ a, "Lebensmittel", 100000L; b, "Urlaub", 20000L ]), a, b

let private moveIn (f: FakeMonth) (key: string) (req: MoveRequest) =
    moveMoneyIn global.Persistence.getConnection f.Destination (romanAt now) key req

let private assignIn (f: FakeMonth) (key: string) (req: AssignRequest) =
    assignMoneyIn global.Persistence.getConnection f.Destination (romanAt now) key req

let private moveOk (f: FakeMonth) req : ApplyReport =
    match run (moveIn f monthKey req) with
    | Ok (Ok report) -> report
    | other -> failtest $"Bericht erwartet: {other}"

let private outcomes (report: ApplyReport) = report.Lines |> List.map (fun l -> l.Outcome)

let private lines (report: ApplyReport) =
    report.Lines |> List.map (fun l -> l.CategoryId, l.OldAssigned, l.NewAssigned)

let private movementsOf (report: ApplyReport) =
    match Budgeting.Persistence.loadApplication (Guid.Parse report.ApplicationId) |> run with
    | Ok states -> states
    | Error e -> failtest $"Zeilen erwartet: {e}"

/// Die festgehaltenen Zeilen der Entscheidungen in BB über alle Monate, gelesen wie die Historie. Gespeicherte
/// Beobachtungen (der Startstand des Fakes) zählen nicht.
let private movementRows (ids: Guid list) : int =
    ids
    |> List.sumBy (fun id ->
        match Budgeting.Persistence.loadMovements { CategoryId = Some id; Month = None; Origin = None } |> Async.RunSynchronously with
        | Ok found -> found |> List.filter (fun m -> not (isFromYnab m.Origin)) |> List.length
        | Error message -> failtest message)

/// Ein Monat, der außerhalb von BBs Fenster liegt.
let private notOpen = OnlyInBb (fun key -> async { return Error (YnabError.MonthNotOpen key) })

let private flowTests =
    let testCase name body =
        testCase name (fun () ->
            Budgeting.Persistence.initializeBudgetingSchema ()
            body ())

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Verschieben: Abläufe" [
        testCase "Der Server rechnet relativ zum frischen Stand, nicht zum angezeigten" <| fun () ->
            let f, a, b = fake ()
            f.AssignInBb monthKey a 80000L // nach dem Anzeigen in BB geändert
            let report = moveOk f (request (CategorySide a) (CategorySide b) 30000L)
            Expect.equal (lines report) [ a, eur 80000L, eur 50000L; b, eur 20000L, eur 50000L ] "erst Quelle, dann Ziel, relativ zu 80 €"

        testCase "Eine Verschiebung hält zwei Bewegungen mit gemeinsamer Gruppen-Id fest" <| fun () ->
            let f, a, b = fake ()
            let report = moveOk f (request (CategorySide a) (CategorySide b) 30000L)
            let states = movementsOf report
            Expect.equal (states |> List.map (fun s -> s.Movement.Origin)) [ MoneyMoved; MoneyMoved ] "Herkunft"
            Expect.equal (states |> List.map (fun s -> s.Movement.CategoryId)) [ a; b ] "Quelle vor Ziel"
            Expect.equal (states |> List.map (fun s -> string s.Movement.ApplicationId) |> List.distinct) [ report.ApplicationId ] "eine Gruppe"
            Expect.equal (outcomes report) [ Written; Written ] "geschrieben"
            Expect.equal (f.AssignedIn monthKey a, f.AssignedIn monthKey b) (70000L, 50000L) "BBs Soll"

        testCase "Zuweisen hält eine Bewegung mit Herkunft Zuweisen fest" <| fun () ->
            let f, a, b = fake ()
            let report = moveOk f (request ToBeBudgetedSide (CategorySide b) 30000L)
            Expect.equal (movementsOf report |> List.map (fun s -> s.Movement.Origin)) [ MoneyAssigned ] "Herkunft"
            Expect.equal (lines report) [ b, eur 20000L, eur 50000L ] "eine Zeile"
            Expect.equal (f.AssignedIn monthKey a) 100000L "die andere Kategorie bleibt"

        testCase "Scheitert das Lesen, ist nichts festgehalten" <| fun () ->
            let f, a, b = fake ()
            f.FailRead <- true
            match run (moveIn f monthKey (request (CategorySide a) (CategorySide b) 30000L)) with
            | Error (YnabError.LocalReadFailed _) -> ()
            | other -> failtest $"Lesefehler erwartet: {other}"
            Expect.equal (movementRows [ a; b ]) 0 "keine Bewegung"

        testCase "Ein abgelehnter Auftrag hält nichts fest" <| fun () ->
            let f, a, b = fake ()
            match run (moveIn f monthKey (request (CategorySide a) (CategorySide (Guid.NewGuid())) 30000L)) with
            | Ok (Error message) -> Expect.equal message Domain.CategoryNotVisibleText "Grund"
            | other -> failtest $"Ablehnung erwartet: {other}"
            Expect.equal (movementRows [ a; b ]) 0 "keine Bewegung"

        testCase "Verschieben und Targets anwenden für denselben Monat laufen nicht ineinander" <| fun () ->
            let f, a, b = fake ()
            // Ein eigener, gültiger Monat für die Sperre: der Monats-Stream braucht "YYYY-MM-01" (budgeting-hyn77).
            let key = $"{2100 + Random.Shared.Next 7000}-{1 + Random.Shared.Next 12:D2}-01"
            let holder = new System.Threading.SemaphoreSlim(0, 1)
            let release = new System.Threading.SemaphoreSlim(0, 1)
            // Die Sperre halten wie ein laufendes "Targets anwenden".
            let held =
                MonthGuard.exclusive key (async {
                    holder.Release() |> ignore
                    do! release.WaitAsync() |> Async.AwaitTask
                })
                |> Async.StartAsTask
            holder.Wait()
            let moving = moveIn f key (request (CategorySide a) (CategorySide b) 30000L) |> Async.StartAsTask
            Threading.Thread.Sleep 50
            Expect.equal f.Reads 0 "gelesen wird erst unter der Sperre, sonst wäre der Stand veraltet"
            Expect.equal (movementRows [ a; b ]) 0 "Verschieben wartet auf die Sperre"
            release.Release() |> ignore
            held.Wait()
            moving.Wait()
            Expect.equal f.Reads 1 "danach liest es einmal"
            Expect.equal (movementRows [ a; b ]) 2 "danach läuft es"
    ]

// budgeting-y1kkr, ADR 0099: „Rückgängig“ ist dieselbe Verschiebung mit vertauschter Quelle und vertauschtem Ziel.
// Relativ gerechnet ergibt der Rückweg mit demselben Betrag das alte Soll beider Seiten, für jeden Weg des Tabs.
let private roundTripTests =
    let applyPlan (month: BudgetMonth) (plan: Domain.MovePlan) : BudgetMonth =
        let newOf (c: BudgetCategory) =
            plan.Lines |> List.tryFind (fun l -> l.CategoryId = c.Id) |> Option.map (fun l -> l.NewAssigned)
        { month with
            Groups =
                month.Groups
                |> List.map (fun g ->
                    { g with Categories = g.Categories |> List.map (fun c -> match newOf c with Some n -> { c with Assigned = n } | None -> c) }) }
    let assignedOf (month: BudgetMonth) =
        month.Groups |> List.collect (fun g -> g.Categories) |> List.map (fun c -> c.Id, c.Assigned)
    let cases =
        gen {
            let! amountCents = Gen.choose (1, 5_000_000)
            let! aCents = Gen.choose (-5_000_000, 5_000_000)
            let! bCents = Gen.choose (-5_000_000, 5_000_000)
            let! way = Gen.elements [ "Kategorie zu Kategorie"; "Kategorie nach Zu verteilen"; "Zu verteilen an Kategorie" ]
            return amountCents, aCents, bCents, way
        }
    testList "Rückgängig: Rundlauf" [
        testPropertyWithConfig { FsCheckConfig.defaultConfig with maxTest = 500 }
            "Verschieben und die Gegenrichtung mit demselben Betrag ergeben das alte Soll beider Seiten" <|
            Prop.forAll (Arb.fromGen cases) (fun (amountCents, aCents, bCents, way) ->
                let a = budgetCategory "Lebensmittel" (int64 aCents * 10L)
                let b = budgetCategory "Urlaub" (int64 bCents * 10L)
                let month = monthWith [ a; b ]
                let source, target =
                    match way with
                    | "Kategorie zu Kategorie" -> CategorySide a.Id, CategorySide b.Id
                    | "Kategorie nach Zu verteilen" -> CategorySide a.Id, ToBeBudgetedSide
                    | _ -> ToBeBudgetedSide, CategorySide a.Id
                let amount = int64 amountCents * 10L
                let moved = applyPlan month (planOk month (request source target amount))
                let back = applyPlan moved (planOk moved (request target source amount))
                assignedOf back = assignedOf month && assignedOf moved <> assignedOf month)
        test "Tabelle: 50,00 € von Lebensmittel nach Urlaub und zurück" {
            let a = budgetCategory "Lebensmittel" 100000L
            let b = budgetCategory "Urlaub" 20000L
            let month = monthWith [ a; b ]
            let moved = applyPlan month (planOk month (request (CategorySide a.Id) (CategorySide b.Id) 50000L))
            Expect.equal (assignedOf moved) [ a.Id, eur 50000L; b.Id, eur 70000L ] "hin"
            let back = applyPlan moved (planOk moved (request (CategorySide b.Id) (CategorySide a.Id) 50000L))
            Expect.equal (assignedOf back) [ a.Id, eur 100000L; b.Id, eur 20000L ] "zurück auf das alte Soll"
        }
    ]

let private originTests =
    testList "Herkunft" [
        test "Jede Herkunft übersteht den Weg über die Datenbank" {
            for origin in [ TargetsApplied; MoneyMoved; MoneyAssigned ] do
                Expect.equal (Domain.originOfText (Domain.originText origin)) (Ok origin) "Rundlauf"
        }
        test "Die Wörter in der Datenbank bleiben, wie sie sind" {
            Expect.equal
                ([ TargetsApplied; MoneyMoved; MoneyAssigned ] |> List.map Domain.originText)
                [ "Targets anwenden"; "Verschieben"; "Zuweisen" ] "bestehende Zeilen bleiben lesbar"
        }
        test "Eine unbekannte Herkunft wird gemeldet, ohne Ausnahme und ohne Standardwert" {
            match Domain.originOfText "Erfunden" with
            | Error message -> Expect.stringContains message "Erfunden" "nennt den Wert"
            | Ok origin -> failtest $"Ablehnung erwartet: {origin}"
        }
    ]

// budgeting-nfrds: die API-Grenze von "Verschieben", ohne Netz.
let private boundaryTests =
    let moveWith (f: FakeMonth) (monthKeyText: string) req =
        Server.Api.moveMoneyWith f.Destination (DateOnly.FromDateTime now) (romanAt now) monthKeyText req |> run

    let rejected (f: FakeMonth) (ids: Guid list) monthKeyText req : string =
        match moveWith f monthKeyText req with
        | Ok report -> failtest $"Ablehnung erwartet: {report}"
        | Error message ->
            Expect.equal f.Reads 0 "der Monat wird nicht gelesen"
            Expect.equal (movementRows ids) 0 "keine Bewegung festgehalten"
            message

    let testCase name body =
        testCase name (fun () ->
            Budgeting.Persistence.initializeBudgetingSchema ()
            body ())

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Verschieben: API-Grenze" [
        // budgeting-nfrds: der Server löste den Monat über `DateTime.Today` auf.
        testCase "Der Server schreibt in den vom Client geschickten Monat, unabhängig von heute" <| fun () ->
            let f, a, b = fake ()
            match moveWith f "2031-02-01" (request (CategorySide a) (CategorySide b) 30000L) with
            | Ok report ->
                Expect.equal report.Month "2031-02-01" "Bericht"
                Expect.equal (List.ofSeq f.ReadMonths) [ "2031-02-01" ] "gelesen"
                Expect.equal ((movementsOf report).Head.Movement.Month) "2031-02-01" "Bewegung"
            | Error e -> failtest $"Bericht erwartet: {e}"

        testCase "Ist der Monat nicht offen, kommt der Fehler zurück und nichts wird festgehalten" <| fun () ->
            let _, a, b = fake ()
            match Server.Api.moveMoneyWith notOpen (DateOnly.FromDateTime now) (romanAt now) "2031-02-01" (request (CategorySide a) (CategorySide b) 30000L) |> run with
            | Error message -> Expect.equal message "Monat nicht offen" "Grund"
            | Ok _ -> failtest "Fehler erwartet"
            Expect.equal (movementRows [ a; b ]) 0 "keine Bewegung"

        testCase "Ungültige Monate werden an der Grenze abgelehnt" <| fun () ->
            for key in [ "current"; "2026-11-02"; "2026-13-01"; "" ] do
                let f, a, b = fake ()
                let message = rejected f [ a; b ] key (request (CategorySide a) (CategorySide b) 30000L)
                Expect.stringContains message "Ungültiger Monat" key

        // budgeting-nfrds: `isOnTenMilliunits` lief über, die Ausnahme erschien im Sheet als Netzwerkfehler.
        testCase "Ein Betrag am Rand von decimal liefert einen deutschen Fehler statt einer Ausnahme" <| fun () ->
            let f, a, b = fake ()
            let huge = { request (CategorySide a) (CategorySide b) 0L with Amount = { Amount = Decimal.MaxValue; Currency = "EUR" } }
            Expect.stringContains (rejected f [ a; b ] monthKey huge) "zu groß" "Grund"

        // budgeting-nfrds: die Grenze war einseitig, `-Decimal.MaxValue` warf in `planMove` eine
        // OverflowException, und YNAB wurde vorher schon gelesen.
        testCase "Null und negative Beträge werden abgelehnt, bevor der Monat gelesen wird, auch am Rand von decimal" <| fun () ->
            for amount in [ 0m; -0.01m; -20m; -Decimal.MaxValue ] do
                let f, a, b = fake ()
                let bad = { request (CategorySide a) (CategorySide b) 0L with Amount = { Amount = amount; Currency = "EUR" } }
                Expect.equal (rejected f [ a; b ] monthKey bad) "Der Betrag muss größer als 0 sein." $"{amount}"

        testCase "Über der Obergrenze ist Schluss, genau auf ihr nicht" <| fun () ->
            let f, a, b = fake ()
            let over = { request (CategorySide a) (CategorySide b) 0L with Amount = { Amount = 1000000.01m; Currency = "EUR" } }
            Expect.stringContains (rejected f [ a; b ] monthKey over) "höchstens" "Grund"
            let atLimit = { over with Amount = { Amount = 1000000m; Currency = "EUR" } }
            Expect.isOk (moveWith f monthKey atLimit) "die Grenze selbst geht"

        testCase "Eine falsche Währung wird abgelehnt und benannt" <| fun () ->
            let f, a, b = fake ()
            let usd = { request (CategorySide a) (CategorySide b) 0L with Amount = { Amount = 20m; Currency = "USD" } }
            Expect.stringContains (rejected f [ a; b ] monthKey usd) "USD" "Grund"

        testCase "Alle Fehler kommen zusammen" <| fun () ->
            let f, a, b = fake ()
            let bad = { request (CategorySide a) (CategorySide b) 0L with Amount = { Amount = 2000000m; Currency = "USD" } }
            let message = rejected f [ a; b ] "kein-monat" bad
            for part in [ "Ungültiger Monat"; "USD"; "höchstens" ] do
                Expect.stringContains message part "gesammelt"

        // budgeting-nfrds: im Sheet standen englische Sätze aus `ynabErrorToString`.
        testCase "Fehlertexte aus moveMoney sind deutsch" <| fun () ->
            let f, a, b = fake ()
            f.FailRead <- true
            match moveWith f monthKey (request (CategorySide a) (CategorySide b) 30000L) with
            | Error message -> Expect.equal message "BB-Daten nicht lesbar: Lesen scheitert" "deutscher Satz"
            | Ok report -> failtest $"Fehler erwartet: {report}"

        // budgeting-mz7gg: der Live-Monat der Befehle liest BBs eigenen Monat. Ein Monat ohne Anker und ohne YNAB-Stand
        // (2098, laufend laut Uhr) endet mit dem Satz dazu, nichts ist geschrieben.
        testCase "Verschieben über den Live-Monat liest BBs Monat, ohne Anker und Stand kommt der Satz dazu" <| fun () ->
            let _, a, b = fake ()
            let req = request (CategorySide a) (CategorySide b) 30000L
            let today = DateOnly(2098, 2, 10)
            let result = Server.Api.moveMoneyWith (Server.Api.destinationFor today) today (romanAt now) "2098-02-01" req |> run
            Expect.equal result (Error Server.Budgeting.QueryHandlers.NoBbMonthText) "ohne Anker und Stand"

        testCase "Jeder YNAB-Fehler hat einen deutschen Satz" <| fun () ->
            Expect.equal (ynabErrorText (YnabError.RateLimitExceeded 60)) "Rate-Limit (HTTP 429), erneut in 60 Sekunden" "Limit"
            Expect.equal (ynabErrorText (YnabError.Unauthorized "x")) "YNAB-Token ungültig (HTTP 401)" "401"
            Expect.equal (ynabErrorText (YnabError.BudgetNotFound "b1")) "Budget in YNAB nicht gefunden" "Budget ohne Id"
            Expect.equal (ynabErrorText (YnabError.AccountNotFound "k1")) "Konto in YNAB nicht gefunden" "Konto ohne Id"
            Expect.equal (ynabErrorText (YnabError.CategoryNotFound "c1")) "Kategorie in YNAB nicht gefunden" "Kategorie ohne Id"
            Expect.equal (ynabErrorText (YnabError.NetworkError "weg")) "Netzwerkfehler: weg" "Netz"
            Expect.equal (ynabErrorText (YnabError.InvalidResponse "404")) "YNAB hat abgelehnt: 404" "Antwort"
    ]

// budgeting-c5w2n, ADR 0078: das Feld Zugewiesen setzt den fertigen Wert absolut.
let private assign (id: Guid) (assigned: int64) : AssignRequest =
    { CategoryId = id; Assigned = eur assigned; CommandId = None }

let private assignPlanTests =
    let a = budgetCategory "Lebensmittel" 100000L
    let month = monthWith [ a ]
    testList "planAssign" [
        test "Gleicher Wert ergibt keine Zeile" {
            Expect.equal (Domain.planAssign month (assign a.Id 100000L)) (Ok None) "nichts zu tun"
        }
        test "Sonst eine Zeile mit gelesenem Alt-Wert und Herkunft Zuweisen" {
            match Domain.planAssign month (assign a.Id 120000L) with
            | Ok (Some plan) ->
                Expect.equal plan.Origin MoneyAssigned "Herkunft"
                Expect.equal (plan.Lines |> List.map (fun l -> l.CategoryId, l.OldAssigned, l.NewAssigned))
                    [ a.Id, eur 100000L, eur 120000L ] "eine Zeile"
            | other -> failtest $"Plan erwartet: {other}"
        }
        test "Ein negatives neues Zugewiesen ist gültig" {
            match Domain.planAssign month (assign a.Id -20000L) with
            | Ok (Some plan) -> Expect.equal plan.Lines.Head.NewAssigned (eur -20000L) "negativ"
            | other -> failtest $"Plan erwartet: {other}"
        }
        // infrastructure-vp308: die Ablehnung nannte Guid und Monatsschlüssel.
        test "Fehlt die Kategorie im Monat und liegt der Betrag neben dem Raster, stehen beide Gründe da, ohne Guid" {
            let missing = Guid.NewGuid()
            match Domain.planAssign month (assign missing 12345L) with
            | Error e ->
                Expect.stringContains e Domain.CategoryNotVisibleText "Kategorie"
                Expect.isFalse (e.Contains (string missing)) "keine Guid"
                Expect.isFalse (e.Contains month.Month) "kein Monatsschlüssel"
                Expect.stringContains e "Cent" "Raster"
            | Ok plan -> failtest $"Ablehnung erwartet: {plan}"
        }
        test "Ein Betrag neben dem Raster wird abgelehnt, YNAB würde runden" {
            match Domain.planAssign month (assign a.Id 12345L) with
            | Error e -> Expect.stringContains e "Cent" "Grund"
            | Ok plan -> failtest $"Ablehnung erwartet: {plan}"
        }
    ]

let private assignOk (f: FakeMonth) req : ApplyReport =
    match run (assignIn f monthKey req) with
    | Ok (Ok report) -> report
    | other -> failtest $"Bericht erwartet: {other}"

let private assignFlowTests =
    let testCase name body =
        testCase name (fun () ->
            Budgeting.Persistence.initializeBudgetingSchema ()
            body ())

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Zuweisen: Abläufe" [
        testCase "Monat frisch lesen und eine Bewegung mit dem absoluten Wert festhalten" <| fun () ->
            let f, a, _ = fake ()
            let report = assignOk f (assign a 120000L)
            Expect.equal f.Reads 1 "einmal gelesen"
            Expect.equal (lines report) [ a, eur 100000L, eur 120000L ] "absolut"
            Expect.equal (outcomes report) [ Written ] "geschrieben"
            Expect.equal (movementsOf report).Head.Movement.Origin MoneyAssigned "Herkunft"
            Expect.isNone report.ActualToBeBudgeted "liest Zu verteilen nicht neu"
            Expect.equal (f.AssignedIn monthKey a) 120000L "BBs Soll"

        testCase "Steht BB anders als der Client sah, gilt der Wert und die Bewegung nennt BBs Stand als alt" <| fun () ->
            let f, a, _ = fake ()
            f.AssignInBb monthKey a 80000L
            let report = assignOk f (assign a 120000L)
            Expect.equal (lines report) [ a, eur 80000L, eur 120000L ] "der Wert gilt, alt ist BBs Stand"

        testCase "Steht BB schon auf dem Wert, entsteht nichts: keine Bewegung, Bericht ohne Zeilen" <| fun () ->
            let f, a, b = fake ()
            let report = assignOk f (assign a 100000L)
            Expect.isEmpty report.Lines "keine Zeile"
            Expect.equal report.ApplicationId (string Guid.Empty) "keine Anwendung, also keine Id"
            Expect.equal report.Month monthKey "Monat im Bericht"
            Expect.equal (movementRows [ a; b ]) 0 "keine Bewegung"

        testCase "Monat nicht lesbar: außen Error, nichts festgehalten" <| fun () ->
            let f, a, b = fake ()
            f.FailRead <- true
            match run (assignIn f monthKey (assign a 120000L)) with
            | Error (YnabError.LocalReadFailed _) -> ()
            | other -> failtest $"Lesefehler erwartet: {other}"
            Expect.equal (movementRows [ a; b ]) 0 "keine Bewegung"

        testCase "Monat nicht offen: der Fehler kommt zurück, nichts festgehalten" <| fun () ->
            let _, a, b = fake ()
            match run (assignMoneyIn global.Persistence.getConnection notOpen (romanAt now) monthKey (assign a 120000L)) with
            | Error (YnabError.MonthNotOpen _) -> ()
            | other -> failtest $"Monat nicht offen erwartet: {other}"
            Expect.equal (movementRows [ a; b ]) 0 "keine Bewegung"

        testCase "Abgelehnt: innen Error, nichts festgehalten" <| fun () ->
            let f, a, b = fake ()
            match run (assignIn f monthKey (assign (Guid.NewGuid()) 120000L)) with
            | Ok (Error message) -> Expect.equal message Domain.CategoryNotVisibleText "Grund"
            | other -> failtest $"Ablehnung erwartet: {other}"
            Expect.equal (movementRows [ a; b ]) 0 "keine Bewegung"

        testCase "Die Sperre je Monat hält eine zweite Zuweisung und eine Verschiebung an" <| fun () ->
            let f, a, b = fake ()
            // Ein eigener, gültiger Monat für die Sperre: der Monats-Stream braucht "YYYY-MM-01" (budgeting-hyn77).
            let key = $"{2100 + Random.Shared.Next 7000}-{1 + Random.Shared.Next 12:D2}-01"
            let holder = new System.Threading.SemaphoreSlim(0, 1)
            let release = new System.Threading.SemaphoreSlim(0, 1)
            let held =
                MonthGuard.exclusive key (async {
                    holder.Release() |> ignore
                    do! release.WaitAsync() |> Async.AwaitTask
                })
                |> Async.StartAsTask
            holder.Wait()
            let assigning = assignIn f key (assign a 120000L) |> Async.StartAsTask
            let moving = moveIn f key (request (CategorySide a) (CategorySide b) 30000L) |> Async.StartAsTask
            Threading.Thread.Sleep 50
            Expect.equal f.Reads 0 "gelesen wird erst unter der Sperre"
            Expect.equal (movementRows [ a; b ]) 0 "beide warten"
            release.Release() |> ignore
            held.Wait()
            assigning.Wait()
            moving.Wait()
            Expect.equal f.Reads 2 "danach liest jeder einmal"
            Expect.equal (movementRows [ a; b ]) 3 "eine Zuweisung, zwei Zeilen Verschiebung"
    ]



let private assignBoundaryTests =
    let assignWith (f: FakeMonth) (monthKeyText: string) req =
        Server.Api.assignMoneyWith f.Destination (DateOnly.FromDateTime now) (romanAt now) monthKeyText req |> run
    let rejected (f: FakeMonth) (ids: Guid list) monthKeyText req : string =
        match assignWith f monthKeyText req with
        | Ok report -> failtest $"Ablehnung erwartet: {report}"
        | Error message ->
            Expect.equal f.Reads 0 "der Monat wird nicht gelesen"
            Expect.equal (movementRows ids) 0 "keine Bewegung festgehalten"
            message
    let testCase name body =
        testCase name (fun () ->
            Budgeting.Persistence.initializeBudgetingSchema ()
            body ())

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Zuweisen: API-Grenze" [
        testCase "Der Monat des Auftrags gilt, ein Lesen und eine Bewegung in diesem Monat" <| fun () ->
            let f, a, _ = fake ()
            match assignWith f "2031-02-01" (assign a 120000L) with
            | Ok report ->
                Expect.equal report.Month "2031-02-01" "Bericht"
                Expect.equal ((movementsOf report).Head.Movement.Month) "2031-02-01" "Bewegung"
            | Error e -> failtest e
            Expect.equal (List.ofSeq f.ReadMonths) [ "2031-02-01" ] "gelesen"

        testCase "Ungültige Monate werden abgelehnt" <| fun () ->
            for key in [ "current"; "2026-11-02"; "" ] do
                let f, a, b = fake ()
                Expect.stringContains (rejected f [ a; b ] key (assign a 120000L)) "Ungültiger Monat" key

        testCase "Eine leere Kategorie wird abgelehnt" <| fun () ->
            let f, a, b = fake ()
            Expect.stringContains (rejected f [ a; b ] monthKey (assign Guid.Empty 120000L)) "Kategorie" "Grund"

        testCase "Über 1.000.000,00 im Betrag ist Schluss, auf beiden Seiten und am Rand von decimal" <| fun () ->
            for amount in [ 1000000.01m; -1000000.01m; Decimal.MaxValue; Decimal.MinValue ] do
                let f, a, b = fake ()
                let req = { assign a 0L with Assigned = { Amount = amount; Currency = "EUR" } }
                Expect.stringContains (rejected f [ a; b ] monthKey req) "höchstens" $"{amount}"

        testCase "Genau auf der Grenze geht es" <| fun () ->
            for amount in [ 1000000m; -1000000m ] do
                let f, a, _ = fake ()
                Expect.isOk (assignWith f monthKey { assign a 0L with Assigned = { Amount = amount; Currency = "EUR" } }) $"{amount}"

        testCase "Alle Fehler kommen zusammen" <| fun () ->
            let f, a, b = fake ()
            let bad = { CategoryId = Guid.Empty; Assigned = { Amount = 2000000m; Currency = "USD" }; CommandId = None }
            let message = rejected f [ a; b ] "kein-monat" bad
            for part in [ "Ungültiger Monat"; "USD"; "Kategorie"; "höchstens" ] do
                Expect.stringContains message part "gesammelt"

        testCase "Ein Lesefehler kommt deutsch zurück" <| fun () ->
            let f, a, _ = fake ()
            f.FailRead <- true
            Expect.equal (assignWith f monthKey (assign a 120000L)) (Error "BB-Daten nicht lesbar: Lesen scheitert") "Text"

        // budgeting-mz7gg: wie bei Verschieben.
        testCase "Zuweisen über den Live-Monat liest BBs Monat, ohne Anker und Stand kommt der Satz dazu" <| fun () ->
            let _, a, _ = fake ()
            let today = DateOnly(2098, 2, 10)
            let result = Server.Api.assignMoneyWith (Server.Api.destinationFor today) today (romanAt now) "2098-02-01" (assign a 120000L) |> run
            Expect.equal result (Error Server.Budgeting.QueryHandlers.NoBbMonthText) "ohne Anker und Stand"
    ]

// Eigene Verbindung: die gemeinsame Testdatenbank ist nie leer (Doktrin Punkt 15). Die Entscheidungen
// gehen über den echten Schreibweg nach `events` (budgeting-hyn77), je eine Stunde später als die vorige.
let private recentTests =
    let withDb (body: Microsoft.Data.Sqlite.SqliteConnection -> unit) =
        use conn = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:")
        conn.Open()
        EventStore.createSchemaOn conn
        body conn
    let hour = ref 0
    let record (conn: Microsoft.Data.Sqlite.SqliteConnection) (origin: MovementOrigin) (ids: Guid list) =
        hour.Value <- hour.Value + 1
        let lines : Budgeting.Persistence.PlannedLine list =
            ids
            |> List.mapi (fun i id ->
                { CategoryId = id
                  CategoryName = "K"
                  OldAssigned = 10000L
                  NewAssigned = (if i = 0 && origin = MoneyMoved then 0L else 20000L) })
        Budgeting.Persistence.recordDecisionOn conn None (romanAt (DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc).AddHours(float hour.Value))) monthKey origin lines []
        |> ignore
    let query conn =
        match Budgeting.Persistence.queryRecentCategories conn MoneyMoved 10 with
        | Ok ids -> ids
        | Error message -> failtest message
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Zuletzt verwendet" [
        test "Ohne Ereignisse: leere Liste" {
            withDb (fun conn -> Expect.isEmpty (query conn) "leer")
        }
        test "Neueste zuerst, das Ziel vor der Quelle, ohne Dubletten" {
            withDb (fun conn ->
                let a, b, c = Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()
                record conn MoneyMoved [ a; b ]
                record conn MoneyMoved [ c; a ]
                Expect.equal (query conn) [ a; c; b ] "a ist die jüngste")
        }
        test "Herkunft Targets anwenden und Zuweisen zählen nicht" {
            withDb (fun conn ->
                let a, b, c, d = Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()
                record conn MoneyMoved [ a; d ]
                record conn TargetsApplied [ b ]
                record conn MoneyAssigned [ c ]
                Expect.equal (query conn) [ d; a ] "nur Verschieben")
        }
        test "Höchstens zehn" {
            withDb (fun conn ->
                let ids = List.init 12 (fun _ -> Guid.NewGuid())
                for pair in ids |> List.chunkBySize 2 do record conn MoneyMoved pair
                Expect.equal (query conn) (ids |> List.rev |> List.truncate 10) "die zehn jüngsten")
        }
        testCase "Der Weg über die Abfrage liest die Bewegungen aus jedem Monat und keinen Monat" <| fun () ->
            Budgeting.Persistence.initializeBudgetingSchema ()
            let f, a, b = fake ()
            // Weit nach jeder anderen Verschiebung im geteilten Log, auch denen mit der Uhr des Rechners
            // (`RequestUserTests`): so sind diese beiden die jüngsten, gleich in welcher Folge die Listen laufen.
            let latest = DateTime(2090, 1, 1, 9, 0, 0, DateTimeKind.Utc)
            let other =
                run (moveMoneyIn global.Persistence.getConnection f.Destination (romanAt latest) "2031-05-01" (request (CategorySide a) (CategorySide b) 30000L))
            Expect.isOk other "verschoben"
            let reads = f.Reads
            let recent = run (QueryHandlers.recentMoveCategories ()) |> Result.defaultValue []
            Expect.equal (recent |> List.truncate 2) [ b; a ] "neueste zuerst, auch aus einem anderen Monat"
            Expect.equal f.Reads reads "kein Lesen eines Monats"
        // Der rohe Ausnahmetext ging an den Client, er kann Pfade und SQL enthalten.
        testCase "Scheitert das Lesen, kommt ein deutscher Grund ohne Ausnahmetext" <| fun () ->
            let connect () : Microsoft.Data.Sqlite.SqliteConnection = failwith "SQLite Error 1: geheim"
            let result = run (QueryHandlers.recentMoveCategoriesWith (Budgeting.Persistence.loadRecentMoveCategoriesWith connect))
            Expect.equal result (Error "Zuletzt verwendete Kategorien nicht lesbar") "Grund"
        // budgeting-hyn77: ein nicht lesbares Ereignis kommt als Error mit Text, nicht als Ausnahme. Eigene
        // Datenbank, damit das kaputte Ereignis keinen anderen Test trifft.
        testCase "Ein nicht lesbares Verschieben-Ereignis kommt als deutscher Grund ohne Ursache" <| fun () ->
            let anchor, connect = BudgetEventsFixture.isolatedDb ()
            use _ = anchor
            BudgetEventsFixture.appendUnreadable anchor (Budgeting.Events.MonthStream "2093-05") "MoneyMoved"
            let result = run (QueryHandlers.recentMoveCategoriesWith (Budgeting.Persistence.loadRecentMoveCategoriesWith connect))
            Expect.equal result (Error "Zuletzt verwendete Kategorien nicht lesbar") "Grund"
    ]


// budgeting-qm5x9, ADR 0084 Punkt 8: Verschieben und Zuweisen mit Befehls-Id. Eine Wiederholung liest den Monat
// nicht, hängt nichts an und antwortet aus dem Stream.
let private commandTests =
    let testCase name body =
        testCase name (fun () ->
            Budgeting.Persistence.initializeBudgetingSchema ()
            body ())
    let withId (id: Guid) (req: AssignRequest) = { req with CommandId = Some id }
    let assignWithId (f: FakeMonth) (id: Guid) (req: AssignRequest) = run (assignIn f monthKey (withId id req))
    let assignIdOk f id req =
        match assignWithId f id req with
        | Ok (Ok report) -> report
        | other -> failtest $"Bericht erwartet: {other}"
    let forget (f: FakeMonth) =
        f.Reads <- 0

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Befehls-Id: Verschieben und Zuweisen" [
        testCase "GIVEN ein Zuweisen mit Id ist festgehalten WHEN es mit derselben Id wiederkommt THEN liest der Server den Monat nicht, schreibt nichts und antwortet wie beim ersten Mal" <| fun () ->
            let f, a, b = fake ()
            let x = Guid.NewGuid()
            let first = assignIdOk f x (assign a 120000L)
            let events = BudgetEventsFixture.eventsMentioning [ a; b ]
            forget f
            let again = assignIdOk f x (assign a 120000L)
            Expect.equal (BudgetEventsFixture.eventsMentioning [ a; b ]) events "kein Ereignis"
            Expect.equal f.Reads 0 "kein Lesen"
            Expect.equal again.ApplicationId first.ApplicationId "dieselbe Anwendung"
            Expect.equal again.Lines first.Lines "dieselben Zeilen"

        testCase "GIVEN ein Verschieben mit Id ist festgehalten WHEN es mit derselben Id wiederkommt THEN verschiebt der Server nicht noch einmal" <| fun () ->
            let f, a, b = fake ()
            let req = { request (CategorySide a) (CategorySide b) 30000L with CommandId = Some (Guid.NewGuid()) }
            let first = moveOk f req
            let events = BudgetEventsFixture.eventsMentioning [ a; b ]
            forget f
            let again = moveOk f req
            Expect.equal (BudgetEventsFixture.eventsMentioning [ a; b ]) events "kein Ereignis"
            Expect.equal f.Reads 0 "kein Lesen"
            Expect.equal (f.AssignedIn monthKey a, f.AssignedIn monthKey b) (70000L, 50000L) "einmal verschoben"
            Expect.equal again.ApplicationId first.ApplicationId "dieselbe Anwendung"
            Expect.equal again.Lines first.Lines "dieselben Zeilen"
            Expect.isNone again.ActualToBeBudgeted "kein Zu verteilen"

        testCase "Ein Verschieben aus Zu verteilen mit Id wird als Zuweisen erkannt und nicht wiederholt" <| fun () ->
            let f, _, b = fake ()
            let req = { request ToBeBudgetedSide (CategorySide b) 30000L with CommandId = Some (Guid.NewGuid()) }
            let first = moveOk f req
            forget f
            let again = moveOk f req
            Expect.equal f.Reads 0 "kein Lesen"
            Expect.equal again.ApplicationId first.ApplicationId "dieselbe Anwendung"

        testCase "GIVEN Zuweisen X auf 50 € und danach Y auf 60 € WHEN X verspätet wiederkommt THEN hängt nichts an und BB bleibt auf 60 €" <| fun () ->
            let f, a, b = fake ()
            let x = Guid.NewGuid()
            assignIdOk f x (assign a 50000L) |> ignore
            assignIdOk f (Guid.NewGuid()) (assign a 60000L) |> ignore
            let events = BudgetEventsFixture.eventsMentioning [ a; b ]
            forget f
            assignIdOk f x (assign a 50000L) |> ignore
            Expect.equal (BudgetEventsFixture.eventsMentioning [ a; b ]) events "kein Ereignis"
            Expect.equal (f.AssignedIn monthKey a) 60000L "der spätere Wert bleibt"

        testCase "Ein Zuweisen ohne Ereignis hält seine Id nicht fest, die Wiederholung wird neu ausgewertet und schreibt" <| fun () ->
            let f, a, _ = fake ()
            let x = Guid.NewGuid()
            let unchanged = assignIdOk f x (assign a 100000L)
            Expect.isEmpty unchanged.Lines "BB stand schon auf dem Wert"
            Expect.equal (BudgetEventsFixture.processedCommandRows x) 0L "keine Befehlszeile"
            f.AssignInBb monthKey a 80000L
            let again = assignIdOk f x (assign a 100000L)
            Expect.equal (lines again) [ a, eur 80000L, eur 100000L ] "neu ausgewertet"
            Expect.equal (outcomes again) [ Written ] "geschrieben"

        testCase "Die Id eines Verschiebens als Zuweisen gesendet wird abgelehnt, ohne Ereignis und ohne Lesen" <| fun () ->
            let f, a, b = fake ()
            let x = Guid.NewGuid()
            moveOk f { request (CategorySide a) (CategorySide b) 30000L with CommandId = Some x } |> ignore
            let events = BudgetEventsFixture.eventsMentioning [ a; b ]
            forget f
            match assignWithId f x (assign a 10000L) with
            | Ok (Error message) -> Expect.equal message ForeignCommandText "innen abgelehnt"
            | other -> failtest $"Ablehnung erwartet: {other}"
            Expect.equal (BudgetEventsFixture.eventsMentioning [ a; b ]) events "kein Ereignis"
            Expect.equal f.Reads 0 "kein Lesen"

        // Bug: die Prüfung verglich nur Kontext, Monat und Typ. Dieselbe Id als Zuweisen auf eine andere Kategorie
        // lieferte still den Bericht der ersten Kategorie, die zweite blieb unverändert.
        testCase "Die Id eines Zuweisens auf eine Kategorie als Zuweisen auf eine andere gesendet wird abgelehnt, ohne Ereignis und ohne Lesen" <| fun () ->
            let f, a, b = fake ()
            let x = Guid.NewGuid()
            assignIdOk f x (assign a 120000L) |> ignore
            let events = BudgetEventsFixture.eventsMentioning [ a; b ]
            forget f
            match assignWithId f x (assign b 30000L) with
            | Ok (Error message) -> Expect.equal message ForeignCommandText "innen abgelehnt"
            | other -> failtest $"Ablehnung erwartet: {other}"
            Expect.equal (BudgetEventsFixture.eventsMentioning [ a; b ]) events "kein Ereignis"
            Expect.equal f.Reads 0 "kein Lesen"

        // Bug wie oben: dieselbe Id als Verschieben in die Gegenrichtung lieferte still den Bericht der ersten Richtung.
        testCase "Die Id eines Verschiebens als Verschieben zwischen anderen Kategorie-Seiten gesendet wird abgelehnt, ohne Ereignis und ohne Lesen" <| fun () ->
            let f, a, b = fake ()
            let x = Guid.NewGuid()
            moveOk f { request (CategorySide a) (CategorySide b) 30000L with CommandId = Some x } |> ignore
            let events = BudgetEventsFixture.eventsMentioning [ a; b ]
            forget f
            match run (moveIn f monthKey { request (CategorySide b) (CategorySide a) 10000L with CommandId = Some x }) with
            | Ok (Error message) -> Expect.equal message ForeignCommandText "innen abgelehnt"
            | other -> failtest $"Ablehnung erwartet: {other}"
            Expect.equal (BudgetEventsFixture.eventsMentioning [ a; b ]) events "kein Ereignis"
            Expect.equal f.Reads 0 "kein Lesen"

        testCase "Die Id eines Zuweisens in einem Monat als Zuweisen in einem anderen Monat gesendet wird abgelehnt, ohne Ereignis und ohne Lesen" <| fun () ->
            let f, a, b = fake ()
            let x = Guid.NewGuid()
            assignIdOk f x (assign a 120000L) |> ignore
            let events = BudgetEventsFixture.eventsMentioning [ a; b ]
            forget f
            match run (assignIn f "2026-12-01" (withId x (assign a 120000L))) with
            | Ok (Error message) -> Expect.equal message ForeignCommandText "innen abgelehnt"
            | other -> failtest $"Ablehnung erwartet: {other}"
            Expect.equal (BudgetEventsFixture.eventsMentioning [ a; b ]) events "kein Ereignis"
            Expect.equal f.Reads 0 "kein Lesen"

        testCase "Die Entscheidung trägt die Befehls-Id, Ergebnis-Ereignisse entstehen keine" <| fun () ->
            let f, a, b = fake ()
            let x = Guid.NewGuid()
            match run (moveIn f "2033-05-01" { request (CategorySide a) (CategorySide b) 30000L with CommandId = Some x }) with
            | Ok (Ok _) -> ()
            | other -> failtest $"Bericht erwartet: {other}"
            // Ohne den Startstand des Fakes (gespeicherte Beobachtungen ohne Id).
            Expect.equal
                (BudgetEventsFixture.eventsMentioning [ a; b ] |> List.filter (fun (t, _) -> t <> "AssignmentChangeObservedInYnab"))
                [ "MoneyMoved", Some (x.ToString "D") ]
                "nur die Entscheidung, mit Id"

        testCase "Rennt die Id an der Vorabprüfung vorbei, antwortet der Server aus dem Stream und hält nichts fest" <| fun () ->
            let f, a, _ = fake ()
            let x = Guid.NewGuid()
            let line : Budgeting.Persistence.PlannedLine =
                { CategoryId = a; CategoryName = "Lebensmittel"; OldAssigned = 100000L; NewAssigned = 90000L }
            // Während des Lesens hält ein zweiter Weg dieselbe Id fest, wie es das Netz der Transaktion abfängt.
            f.OnRead <- fun () ->
                f.OnRead <- ignore
                Budgeting.Persistence.recordDecision (Some x) (romanAt now) monthKey MoneyAssigned [ line ] [] |> run |> ignore
            let report = assignIdOk f x (assign a 120000L)
            Expect.equal (report.Lines |> List.map (fun l -> l.CategoryId, l.NewAssigned)) [ a, eur 90000L ] "die festgehaltene Entscheidung"
    ]

[<Tests>]
let tests =
    testList "Verschieben" [ planTests; roundTripTests; flowTests; originTests; boundaryTests ]

[<Tests>]
let assignTests =
    testList "Zuweisen" [ assignPlanTests; assignFlowTests; assignBoundaryTests; recentTests; commandTests ]
