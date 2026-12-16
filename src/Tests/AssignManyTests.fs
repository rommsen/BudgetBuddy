module Tests.AssignManyTests

// budgeting-q8m4z, ADR 0104: Ausgleichen als ein Sammelbefehl `assignMany`. Reine Planung und die Abläufe gegen
// In-Memory-SQLite mit einem Fake-YNAB, der nie das Netz erreicht.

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
      Pause = None; OpenWriteBack = None; TargetInYnab = None; Deactivated = None; CarryoverInYnab = None; ActivityInYnab = None }

let private monthWith (cats: BudgetCategory list) : BudgetMonth =
    { Month = "2026-11-01"
      ToBeBudgeted = eur -50000L
      ToBeBudgetedInYnab = None; MonthOverspent = None; PreviousMonthOverspent = None; MonthOverspentParts = None; PreviousMonthOverspentParts = None; CopiedAt = None
      Groups = [ { Name = "Alltag"; Categories = cats } ] }

let private lineOf (id: Guid) (amount: int64) : AssignManyLine = { CategoryId = id; Amount = eur amount }

let private request direction (lines: AssignManyLine list) : AssignManyRequest =
    { Direction = direction; Lines = lines; CommandId = None }

let private planOk month req =
    match Domain.planAssignMany false month req with
    | Ok plan -> plan
    | Error e -> failtest $"Plan erwartet: {e}"

let private planErrorOf month req =
    match Domain.planAssignMany false month req with
    | Ok plan -> failtest $"Ablehnung erwartet: {plan}"
    | Error e -> e

let private planTests =
    let a = budgetCategory "Lebensmittel" 100000L
    let b = budgetCategory "Urlaub" 20000L
    let month = monthWith [ a; b ]
    testList "planAssignMany" [
        test "Nach Zu verteilen sinkt jede Kategorie um ihren Betrag, Reihenfolge des Auftrags" {
            let plan = planOk month (request ToToBeBudgeted [ lineOf b.Id 5000L; lineOf a.Id 30000L ])
            Expect.equal plan.Origin MoneyAssigned "Herkunft Zuweisen"
            Expect.equal
                (plan.Lines |> List.map (fun l -> l.CategoryId, l.OldAssigned, l.NewAssigned))
                [ b.Id, eur 20000L, eur 15000L; a.Id, eur 100000L, eur 70000L ]
                "neu = alt − Betrag"
        }
        test "Aus Zu verteilen steigt jede Kategorie um ihren Betrag" {
            let plan = planOk month (request FromToBeBudgeted [ lineOf a.Id 30000L ])
            Expect.equal (plan.Lines |> List.map (fun l -> l.NewAssigned)) [ eur 130000L ] "neu = alt + Betrag"
        }
        test "Mehr als das Zugewiesen ist erlaubt, ein Riegel gegen Verfügbar unter 0 fehlt bewusst" {
            let plan = planOk month (request ToToBeBudgeted [ lineOf b.Id 50000L ])
            Expect.equal (plan.Lines |> List.map (fun l -> l.NewAssigned)) [ eur -30000L ] "negativ, kein Fehler"
        }
        test "Eine leere Liste wird abgelehnt" {
            Expect.stringContains (planErrorOf month (request ToToBeBudgeted [])) "mindestens eine Kategorie" "Grund"
        }
        test "Eine doppelte Kategorie wird abgelehnt" {
            let e = planErrorOf month (request ToToBeBudgeted [ lineOf a.Id 1000L; lineOf a.Id 2000L ])
            Expect.stringContains e "mehrfach" "Grund"
        }
        test "Betrag 0 und negativer Betrag werden abgelehnt" {
            for amount in [ 0L; -10000L ] do
                Expect.stringContains (planErrorOf month (request ToToBeBudgeted [ lineOf a.Id amount ])) "größer als 0" $"{amount}"
        }
        test "Ein Betrag neben dem Cent-Raster wird abgelehnt" {
            Expect.stringContains (planErrorOf month (request ToToBeBudgeted [ lineOf a.Id 12345L ])) "Cent" "Grund"
        }
        test "Eine im Monat fehlende Kategorie lehnt den ganzen Lauf ab, ohne Guid" {
            let missing = Guid.NewGuid()
            let e = planErrorOf month (request ToToBeBudgeted [ lineOf a.Id 10000L; lineOf missing 10000L ])
            Expect.equal e Domain.CategoryNotVisibleText "Grund"
            Expect.isFalse (e.Contains (string missing)) "keine Guid"
        }
        test "Ein altes Zugewiesen neben dem Raster wird abgelehnt, YNAB würde runden" {
            let odd = budgetCategory "Krumm" 12345L
            Expect.stringContains (planErrorOf (monthWith [ odd ]) (request ToToBeBudgeted [ lineOf odd.Id 10000L ])) "10 Milliunits" "Grund"
        }
        // ynab-sync-hvgyk: Wortlaut ohne YNAB.
        test "Ohne YNAB-Ziel nennt der Grund nur die Nachkommastellen, die Prüfung bleibt" {
            let odd = budgetCategory "Krumm" 12345L
            match Domain.planAssignMany true (monthWith [ odd ]) (request ToToBeBudgeted [ lineOf odd.Id 10000L ]) with
            | Ok plan -> failtest $"Ablehnung erwartet: {plan}"
            | Error e -> Expect.equal e "Der Betrag für Krumm hat mehr als zwei Nachkommastellen, deshalb wird nichts geändert." "ohne YNAB"
        }
        test "Alle Gründe werden zusammen gemeldet, eine ungültige Zeile lehnt alles ab" {
            let e = planErrorOf month (request ToToBeBudgeted [ lineOf a.Id 10000L; lineOf a.Id 0L; lineOf (Guid.NewGuid()) 10000L ])
            Expect.stringContains e "mehrfach" "doppelt"
            Expect.stringContains e "größer als 0" "Betrag"
            Expect.stringContains e Domain.CategoryNotVisibleText "Kategorie"
        }
        // ADR 0104 Punkt 6: Rückgängig ist derselbe Befehl in Gegenrichtung.
        testProperty "Lauf und Gegenrichtung ergeben das alte Soll aller Zeilen" <| fun (cents: PositiveInt list) (olds: int list) ->
            let cents = cents |> List.truncate 6
            let categories =
                cents |> List.mapi (fun i _ -> budgetCategory $"K{i}" (int64 (List.tryItem i olds |> Option.defaultValue 0) * 10L))
            let lines = List.map2 (fun (c: BudgetCategory) (PositiveInt n) -> lineOf c.Id (int64 n * 10L)) categories cents
            not cents.IsEmpty ==> lazy (
                let month = monthWith categories
                let forth = planOk month (request ToToBeBudgeted lines)
                let after =
                    { month with
                        Groups =
                            [ { Name = "Alltag"
                                Categories =
                                  categories
                                  |> List.map (fun c ->
                                      let l = forth.Lines |> List.find (fun l -> l.CategoryId = c.Id)
                                      { c with Assigned = l.NewAssigned }) } ] }
                let back = planOk after (request FromToBeBudgeted lines)
                back.Lines |> List.map (fun l -> l.CategoryId, l.NewAssigned)
                    = (categories |> List.map (fun c -> c.Id, c.Assigned)))
    ]

let private validationTests =
    let valid = request ToToBeBudgeted [ lineOf (Guid.NewGuid()) 10000L ]
    let errorsOf monthKey req =
        match Server.Validation.validateAssignManyRequest monthKey req with
        | Ok () -> []
        | Error errors -> errors
    testList "Ausgleichen: Grenze" [
        test "Ein gültiger Auftrag kommt durch" {
            Expect.equal (errorsOf "2026-11-01" valid) [] "keine Fehler"
        }
        test "Ungültiger Monat, leere Liste und leere Befehls-Id werden zusammen gemeldet" {
            let errors = errorsOf "2026-13-01" { valid with Lines = []; CommandId = Some Guid.Empty }
            Expect.equal errors.Length 3 $"drei Gründe: {errors}"
        }
        test "Jede Ablehnung an der Grenze nennt ihren Grund" {
            let id = Guid.NewGuid()
            let dollars = { lineOf id 1000L with Amount = { Amount = 1m; Currency = "USD" } }
            for name, lines, reason in
                [ "doppelte Kategorie", [ lineOf id 1000L; lineOf id 2000L ], "Eine Kategorie steht mehrfach im Auftrag."
                  "leere Kategorie", [ lineOf Guid.Empty 1000L ], "Die Kategorie fehlt."
                  "Betrag 0", [ lineOf id 0L ], "Der Betrag muss größer als 0 sein."
                  "negativer Betrag", [ lineOf id -1000L ], "Der Betrag muss größer als 0 sein."
                  "zu groß", [ lineOf id 1000000010L ], "höchstens 1.000.000,00 €"
                  "neben dem Cent", [ lineOf id 12345L ], "Der Betrag muss auf den Cent genau sein."
                  "andere Währung", [ dollars ], "nur in EUR, nicht in 'USD'" ] do
                Expect.stringContains (String.concat " " (errorsOf "2026-11-01" (request ToToBeBudgeted lines))) reason name
        }
        // Bug (Review budgeting-q8m4z): die Betragsprüfungen standen in einer elif-Kette, bei mehreren Zeilen kam
        // nur die erste Fehlerart zurück.
        test "Verschiedene Betragsfehler in mehreren Zeilen werden alle gemeldet" {
            let errors =
                errorsOf "2026-11-01" (request ToToBeBudgeted [ lineOf (Guid.NewGuid()) 0L; lineOf (Guid.NewGuid()) 1000000010L; lineOf (Guid.NewGuid()) 12345L ])
            let text = String.concat " " errors
            for reason in [ "größer als 0"; "höchstens"; "Cent" ] do
                Expect.stringContains text reason "gesammelt"
        }
        // Bug (Review budgeting-q8m4z): „Zurückgenommen wird nur in EUR“ und „deshalb wird nichts zurückgenommen“
        // passten nicht zum Rückgängig, das Geld aus Zu verteilen gibt.
        test "Die Gründe passen zu beiden Richtungen und sagen nichts von Zurücknehmen" {
            let odd = budgetCategory "Krumm" 12345L
            for direction in [ ToToBeBudgeted; FromToBeBudgeted ] do
                let dollars = request direction [ { lineOf (Guid.NewGuid()) 1000L with Amount = { Amount = 1m; Currency = "USD" } } ]
                let currency = String.concat " " (errorsOf "2026-11-01" dollars)
                let raster = planErrorOf (monthWith [ odd ]) (request direction [ lineOf odd.Id 10000L ])
                Expect.stringContains currency "Ausgleichen geht nur in EUR" $"{direction}: Währung"
                Expect.stringContains raster "deshalb wird nichts geändert" $"{direction}: Raster"
                for text in [ currency; raster ] do
                    Expect.isFalse (text.ToLowerInvariant().Contains "zurückgenommen") $"{direction}: {text}"
        }
        test "Ein negativer Betrag am Rand von decimal ist ein Fehler, keine Ausnahme" {
            let req = request ToToBeBudgeted [ { CategoryId = Guid.NewGuid(); Amount = { Amount = Decimal.MinValue; Currency = "EUR" } } ]
            Expect.isNonEmpty (errorsOf "2026-11-01" req) "abgelehnt"
        }
    ]

/// Fake-YNAB. `Assigned` ist der Live-Stand, `Failures` lässt eine Kategorie beim PATCH scheitern.
type private FakeYnab(categories: (Guid * string * int64) list) =
    let assigned = Dictionary<Guid, int64>()
    do
        for id, _, value in categories do assigned[id] <- value
    member val Attempts = ResizeArray<Guid * int64>()
    member val Failures = Dictionary<Guid, YnabError>()
    member val Reads = 0 with get, set
    member val FailRead = false with get, set
    member _.Assigned = assigned
    member this.Port : YnabPort =
        { FetchMonth =
            fun monthKey ->
                async {
                    this.Reads <- this.Reads + 1
                    if this.FailRead then
                        return Error (YnabError.NetworkError "Lesen scheitert")
                    else
                        return
                            Ok
                                { Month = monthKey
                                  ToBeBudgeted = eur -50000L
                                  Categories =
                                    categories
                                    |> List.map (fun (id, name, _) ->
                                        { Id = id
                                          Name = name
                                          GroupName = "Alltag"
                                          GroupId = None
                                          Assigned = eur assigned[id]
                                          Activity = eur 0L
                                          Available = eur assigned[id]
                                          Target = None
                                          Hidden = false
                                          Deleted = false
                                          Internal = false }) }
                }
          SetAssigned =
            fun _ id milliunits ->
                async {
                    this.Attempts.Add((id, milliunits))
                    match this.Failures.TryGetValue id with
                    | true, error -> return Error error
                    | _ ->
                        assigned[id] <- milliunits
                        return Ok ()
                }
          WriteGoal = (fun _ _ -> async { return Ok () })
          FetchCategoryGoals = fun () -> async { return Ok [] } }

let private monthKey = "2026-11-01"
let private now = DateTime(2026, 10, 30, 9, 0, 0, DateTimeKind.Utc)
let private run x = Async.RunSynchronously x

let private fake () =
    let a, b, c = Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()
    FakeYnab([ a, "Lebensmittel", 100000L; b, "Urlaub", 40000L; c, "Kleidung", 30000L ]), a, b, c

let private assignManyOk (f: FakeYnab) req : ApplyReport =
    match run (assignMany f.Port now (Server.Budgeting.Domain.monthKeyOf now) monthKey req) with
    | Ok (Ok report) -> report
    | other -> failtest $"Bericht erwartet: {other}"

let private outcomes (report: ApplyReport) = report.Lines |> List.map (fun l -> l.Outcome)

let private decisionsOf (ids: Guid list) =
    BudgetEventsFixture.eventsMentioning ids |> List.filter (fun (t, _) -> t = "AssignmentChangedInBb")

let private threeLines a b c =
    request ToToBeBudgeted [ lineOf a 10000L; lineOf b 20000L; lineOf c 5000L ]

let private flowTests =
    let testCase name body =
        testCase name (fun () ->
            Budgeting.Persistence.initializeBudgetingSchema ()
            body ())

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Ausgleichen: Abläufe" [
        testCase "Ein Lauf mit drei Zeilen liest einmal, hält ein Ereignis mit drei Zeilen fest und sendet drei PATCHes" <| fun () ->
            let f, a, b, c = fake ()
            let report = assignManyOk f (threeLines a b c)
            Expect.equal f.Reads 1 "ein FetchMonth"
            Expect.equal (decisionsOf [ a; b; c ] |> List.length) 1 "ein Ereignis"
            Expect.equal (List.ofSeq f.Attempts) [ a, 90000L; b, 20000L; c, 25000L ] "drei SetAssigned, neu = alt − Betrag"
            Expect.equal (outcomes report) [ Written; Written; Written ] "geschrieben"
            match Budgeting.Persistence.loadApplication (Guid.Parse report.ApplicationId) |> run with
            | Ok states ->
                Expect.equal (states |> List.map (fun s -> s.Movement.CategoryId)) [ a; b; c ] "drei Zeilen in einer Anwendung"
                Expect.equal (states |> List.map (fun s -> s.Movement.Origin) |> List.distinct) [ MoneyAssigned ] "Herkunft Zuweisen"
            | Error e -> failtest e

        testCase "Scheitert Zeile 2, sind Zeile 1 und 3 geschrieben und Zeile 2 fehlgeschlagen mit Grund" <| fun () ->
            let f, a, b, c = fake ()
            f.Failures[b] <- YnabError.NetworkError "Netz weg"
            let report = assignManyOk f (threeLines a b c)
            match outcomes report with
            | [ Written; Failed reason; Written ] -> Expect.isNotEmpty reason "Grund"
            | other -> failtest $"Teilfehler erwartet: {other}"

        testCase "Bei 429 an Zeile 2 steht Zeile 3 als Rate-Limit da und wird nicht gesendet" <| fun () ->
            let f, a, b, c = fake ()
            f.Failures[b] <- YnabError.RateLimitExceeded 60
            let report = assignManyOk f (threeLines a b c)
            Expect.equal (f.Attempts |> Seq.map fst |> List.ofSeq) [ a; b ] "Zeile 3 nicht gesendet"
            match outcomes report with
            | [ Written; Failed _; Failed "Rate-Limit" ] -> ()
            | other -> failtest $"Rate-Limit erwartet: {other}"

        testCase "Erneut senden mit der ApplicationId sendet nur die gescheiterte Zeile" <| fun () ->
            let f, a, b, c = fake ()
            f.Failures[b] <- YnabError.NetworkError "Netz weg"
            let report = assignManyOk f (threeLines a b c)
            f.Failures.Clear()
            f.Attempts.Clear()
            match run (retryFailed f.Port now (Guid.Parse report.ApplicationId)) with
            | Ok retried ->
                Expect.equal (List.ofSeq f.Attempts) [ b, 20000L ] "nur Zeile 2"
                Expect.equal (outcomes retried) [ Written; Written; Written ] "alle geschrieben"
            | Error e -> failtest $"Bericht erwartet: {e}"

        testCase "Eine abgelehnte Zeile lehnt den ganzen Lauf ab: kein Ereignis, kein PATCH" <| fun () ->
            let f, a, b, _ = fake ()
            match run (assignMany f.Port now (Server.Budgeting.Domain.monthKeyOf now) monthKey (request ToToBeBudgeted [ lineOf a 10000L; lineOf b 12345L ])) with
            | Ok (Error message) -> Expect.stringContains message "Cent" "Grund"
            | other -> failtest $"Ablehnung erwartet: {other}"
            Expect.isEmpty (decisionsOf [ a; b ]) "kein Ereignis"
            Expect.isEmpty f.Attempts "kein SetAssigned"

        testCase "Monat nicht lesbar: außen Error, kein Ereignis, kein PATCH" <| fun () ->
            let f, a, b, c = fake ()
            f.FailRead <- true
            match run (assignMany f.Port now (Server.Budgeting.Domain.monthKeyOf now) monthKey (threeLines a b c)) with
            | Error (YnabError.NetworkError _) -> ()
            | other -> failtest $"Lesefehler erwartet: {other}"
            Expect.isEmpty (decisionsOf [ a; b; c ]) "kein Ereignis"
            Expect.isEmpty f.Attempts "kein SetAssigned"

        testCase "Eine offene Rückschreibung derselben Kategorie wird beim Ausgleichen in BB zurückgezogen" <| fun () ->
            let f, a, b, c = fake ()
            f.Failures[b] <- YnabError.NetworkError "Netz weg"
            let first = assignManyOk f (threeLines a b c)
            f.Failures.Clear()
            let second = assignManyOk f (request ToToBeBudgeted [ lineOf b 5000L ])
            Expect.equal (outcomes second) [ Written ] "der neue Lauf schreibt"
            match Budgeting.Persistence.loadApplication (Guid.Parse first.ApplicationId) |> run with
            | Ok states ->
                Expect.equal
                    (states |> List.map (fun s -> s.Movement.CategoryId, s.Latest))
                    [ a, Some Written; b, Some WithdrawnInBb; c, Some Written ]
                    "nur die offene Zeile von b zurückgezogen"
            | Error e -> failtest e

        testCase "Die Sperre je Monat hält ein zweites Ausgleichen und ein Verschieben an" <| fun () ->
            let f, a, b, c = fake ()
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
            let balancing = assignMany f.Port now (Server.Budgeting.Domain.monthKeyOf now) key (request ToToBeBudgeted [ lineOf a 10000L; lineOf b 5000L ]) |> Async.StartAsTask
            let move : MoveRequest = { Source = CategorySide c; Target = CategorySide a; Amount = eur 3000L; CommandId = None }
            let moving = moveMoney f.Port now (Server.Budgeting.Domain.monthKeyOf now) key move |> Async.StartAsTask
            Threading.Thread.Sleep 50
            Expect.equal f.Reads 0 "gelesen wird erst unter der Sperre"
            Expect.isEmpty f.Attempts "beide warten"
            release.Release() |> ignore
            held.Wait()
            balancing.Wait()
            moving.Wait()
            Expect.equal f.Reads 2 "danach liest jeder einmal"
            Expect.equal f.Attempts.Count 4 "zwei Zeilen Ausgleichen, zwei Zeilen Verschiebung"

        testCase "Rückgängig in Gegenrichtung stellt das alte Zugewiesen aller Zeilen wieder her" <| fun () ->
            let f, a, b, c = fake ()
            let lines = (threeLines a b c).Lines
            assignManyOk f (request ToToBeBudgeted lines) |> ignore
            let back = assignManyOk f { request FromToBeBudgeted lines with CommandId = Some (Guid.NewGuid()) }
            Expect.equal (outcomes back) [ Written; Written; Written ] "geschrieben"
            Expect.equal [ f.Assigned[a]; f.Assigned[b]; f.Assigned[c] ] [ 100000L; 40000L; 30000L ] "alter Stand"
    ]

// ADR 0084 Punkt 8, ADR 0104 Punkt 7: eine Wiederholung liest YNAB nicht und antwortet aus dem Stream.
let private commandTests =
    let testCase name body =
        testCase name (fun () ->
            Budgeting.Persistence.initializeBudgetingSchema ()
            body ())
    let withId (id: Guid) (req: AssignManyRequest) = { req with CommandId = Some id }
    let forget (f: FakeYnab) =
        f.Reads <- 0
        f.Attempts.Clear()

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Ausgleichen: Befehls-Id" [
        testCase "GIVEN ein Ausgleichen mit Id ist festgehalten WHEN es mit derselben Id wiederkommt THEN kein Ereignis, kein Lesen, kein PATCH, gleicher Bericht" <| fun () ->
            let f, a, b, c = fake ()
            let req = withId (Guid.NewGuid()) (threeLines a b c)
            let first = assignManyOk f req
            let events = BudgetEventsFixture.eventsMentioning [ a; b; c ]
            forget f
            let again = assignManyOk f req
            Expect.equal (BudgetEventsFixture.eventsMentioning [ a; b; c ]) events "kein Ereignis"
            Expect.equal f.Reads 0 "kein FetchMonth"
            Expect.isEmpty f.Attempts "kein SetAssigned"
            Expect.equal again.ApplicationId first.ApplicationId "dieselbe Anwendung"
            Expect.equal again.Lines first.Lines "dieselben Zeilen"

        testCase "Dieselbe Id mit gedrehter Richtung oder anderen Kategorien wird abgelehnt, nichts geschrieben" <| fun () ->
            let f, a, b, c = fake ()
            let x = Guid.NewGuid()
            let req = withId x (threeLines a b c)
            assignManyOk f req |> ignore
            let events = BudgetEventsFixture.eventsMentioning [ a; b; c ]
            for name, other in
                [ "gedrehte Richtung", { req with Direction = FromToBeBudgeted }
                  "andere Reihenfolge", { req with Lines = List.rev req.Lines }
                  "weniger Kategorien", { req with Lines = List.truncate 2 req.Lines } ] do
                forget f
                match run (assignMany f.Port now (Server.Budgeting.Domain.monthKeyOf now) monthKey other) with
                | Ok (Error message) -> Expect.equal message ForeignCommandText name
                | result -> failtest $"{name}: Ablehnung erwartet: {result}"
                Expect.equal (BudgetEventsFixture.eventsMentioning [ a; b; c ]) events $"{name}: kein Ereignis"
                Expect.equal f.Reads 0 $"{name}: kein FetchMonth"
                Expect.isEmpty f.Attempts $"{name}: kein SetAssigned"

        testCase "Die Id eines Zuweisens mit einer Zeile als Ausgleichen derselben Kategorie in Gegenrichtung ist fremd" <| fun () ->
            let f, a, _, _ = fake ()
            let x = Guid.NewGuid()
            match run (assignMoney f.Port now (Server.Budgeting.Domain.monthKeyOf now) monthKey { CategoryId = a; Assigned = eur 120000L; CommandId = Some x }) with
            | Ok (Ok _) -> ()
            | other -> failtest $"Bericht erwartet: {other}"
            forget f
            match run (assignMany f.Port now (Server.Budgeting.Domain.monthKeyOf now) monthKey (withId x (request ToToBeBudgeted [ lineOf a 10000L ]))) with
            | Ok (Error message) -> Expect.equal message ForeignCommandText "fremd"
            | other -> failtest $"Ablehnung erwartet: {other}"
            Expect.isEmpty f.Attempts "kein SetAssigned"

        testCase "Die Id eines Verschiebens zwischen denselben Kategorien als Ausgleichen gesendet ist fremd, ohne Ereignis und ohne YNAB" <| fun () ->
            let f, a, b, _ = fake ()
            let x = Guid.NewGuid()
            let move : MoveRequest = { Source = CategorySide a; Target = CategorySide b; Amount = eur 30000L; CommandId = Some x }
            match run (moveMoney f.Port now (Server.Budgeting.Domain.monthKeyOf now) monthKey move) with
            | Ok (Ok _) -> ()
            | other -> failtest $"Bericht erwartet: {other}"
            let events = BudgetEventsFixture.eventsMentioning [ a; b ]
            forget f
            match run (assignMany f.Port now (Server.Budgeting.Domain.monthKeyOf now) monthKey (withId x (request ToToBeBudgeted [ lineOf a 30000L; lineOf b 30000L ]))) with
            | Ok (Error message) -> Expect.equal message ForeignCommandText "fremd"
            | other -> failtest $"Ablehnung erwartet: {other}"
            Expect.equal (BudgetEventsFixture.eventsMentioning [ a; b ]) events "kein Ereignis"
            Expect.equal f.Reads 0 "kein FetchMonth"
            Expect.isEmpty f.Attempts "kein SetAssigned"

        testCase "Die Id eines Ausgleichens in einem Monat als Ausgleichen in einem anderen Monat gesendet ist fremd, ohne Ereignis und ohne YNAB" <| fun () ->
            let f, a, b, c = fake ()
            let req = withId (Guid.NewGuid()) (threeLines a b c)
            assignManyOk f req |> ignore
            let events = BudgetEventsFixture.eventsMentioning [ a; b; c ]
            forget f
            match run (assignMany f.Port now (Server.Budgeting.Domain.monthKeyOf now) "2026-12-01" req) with
            | Ok (Error message) -> Expect.equal message ForeignCommandText "fremd"
            | other -> failtest $"Ablehnung erwartet: {other}"
            Expect.equal (BudgetEventsFixture.eventsMentioning [ a; b; c ]) events "kein Ereignis"
            Expect.equal f.Reads 0 "kein FetchMonth"
            Expect.isEmpty f.Attempts "kein SetAssigned"
    ]

// Die API-Grenze: geprüft wird vor allem anderen, ohne YNAB zu lesen (Vorbild „Zuweisen: API-Grenze“).
let private boundaryTests =
    let testCase name body =
        testCase name (fun () ->
            Budgeting.Persistence.initializeBudgetingSchema ()
            body ())

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Ausgleichen: API-Grenze" [
        testCase "Eine andere Währung als EUR wird abgelehnt, ohne YNAB und ohne Ereignis" <| fun () ->
            let f, a, b, _ = fake ()
            let dollars = { lineOf b 1000L with Amount = { Amount = 1m; Currency = "USD" } }
            let req = request ToToBeBudgeted [ lineOf a 1000L; dollars ]
            match Server.Api.assignManyWith (Server.YnabTarget.explain (Some "t") (Some "b") None |> Result.toOption) (fun _ _ -> f.Port) (DateOnly.FromDateTime now) now monthKey req |> run with
            | Error message -> Expect.stringContains message "nur in EUR, nicht in 'USD'" "Grund"
            | Ok report -> failtest $"Ablehnung erwartet: {report}"
            Expect.equal f.Reads 0 "YNAB wird nicht gelesen"
            Expect.isEmpty f.Attempts "kein PATCH"
            Expect.isEmpty (decisionsOf [ a; b ]) "kein Ereignis"
    ]

// ADR 0104 Punkt 2: in der Datenbank stehen Zuweisungen in Schema-Version 1 mit genau einer Zeile. Sie werden
// weiter gelesen: Historie, Kategorien der Befehls-Id (`categoriesOf`) und Faltung.
let private versionOneTests =
    let testCase name body =
        testCase name (fun () ->
            Budgeting.Persistence.initializeBudgetingSchema ()
            body ())

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Zuweisen in Schema-Version 1" [
        testCase "Ein Zuweisen aus Version 1 erscheint in der Historie, als Anwendung und beantwortet seine Befehls-Id" <| fun () ->
            let f, a, _, _ = fake ()
            let month = "2034-02-01"
            let x = Guid.NewGuid()
            let payload =
                $"""{{"month":"2034-02","line":{{"lineId":"{Guid.NewGuid()}","categoryId":"{a}","categoryName":"Lebensmittel","previousAssigned":100000,"assigned":120000}}}}"""
            do
                use conn = global.Persistence.getConnection ()
                if conn.State <> Data.ConnectionState.Open then conn.Open()
                let tx = conn.BeginTransaction()
                let aggregate, id = Budgeting.Events.streamParts (Budgeting.Events.MonthStream "2034-02")
                EventStore.appendOn
                    conn
                    tx
                    { Context = Budgeting.Events.Context
                      CommandId = Some x
                      Streams =
                        [ { Aggregate = aggregate
                            Id = id
                            Events =
                              [ { EventType = "AssignmentChangedInBb"
                                  SchemaVersion = 1
                                  Payload = payload
                                  OccurredAt = now
                                  ActorKind = "UserInBb"
                                  ActorRef = None } ] } ] }
                    EventStore.noReadModels
                |> ignore
                tx.Commit()
            match Budgeting.Persistence.loadMovements { CategoryId = Some a; Month = None; Origin = None } |> run with
            | Ok found ->
                Expect.equal (found |> List.filter (fun m -> m.Origin = Decision MoneyAssigned) |> List.length) 1 "Historie"
            | Error message -> failtest message
            match run (assignMoney f.Port now (Server.Budgeting.Domain.monthKeyOf now) month { CategoryId = a; Assigned = eur 120000L; CommandId = Some x }) with
            | Ok (Ok report) ->
                Expect.equal (report.Lines |> List.map (fun l -> l.CategoryId, l.NewAssigned)) [ a, eur 120000L ] "aus dem Stream"
                Expect.equal f.Reads 0 "kein FetchMonth"
            | other -> failtest $"Bericht erwartet: {other}"
    ]

[<Tests>]
let tests =
    testList "Ausgleichen" [ planTests; validationTests; flowTests; commandTests; boundaryTests; versionOneTests ]
