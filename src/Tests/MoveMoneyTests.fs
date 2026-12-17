module Tests.MoveMoneyTests

// budgeting-afd8h, ADR 0069: "Verschieben". Reine Planung und die Abläufe gegen In-Memory-SQLite
// mit einem Fake-YNAB, der nie das Netz erreicht.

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
      ToBeBudgeted = eur 100000L
      ToBeBudgetedInYnab = None; MonthOverspent = None; PreviousMonthOverspent = None; MonthOverspentParts = None; PreviousMonthOverspentParts = None; CopiedAt = None
      Groups = [ { Name = "Alltag"; Categories = cats } ] }

let private request source target (amount: int64) : MoveRequest =
    { Source = source; Target = target; Amount = eur amount; CommandId = None }

let private planOk month req =
    match Domain.planMove false month req with
    | Ok plan -> plan
    | Error e -> failtest $"Plan erwartet: {e}"

let private planErrorOf month req =
    match Domain.planMove false month req with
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
        test "Ein altes Zugewiesen neben dem Raster wird abgelehnt, YNAB würde runden" {
            let odd = budgetCategory "Krumm" 12345L
            let e = planErrorOf (monthWith [ odd; b ]) (request (CategorySide odd.Id) (CategorySide b.Id) 10000L)
            Expect.stringContains e "10 Milliunits" "Grund"
        }
        // ynab-sync-hvgyk: Wortlaut ohne YNAB.
        test "Ohne YNAB-Ziel nennt der Grund nur die Nachkommastellen, die Prüfung bleibt" {
            let odd = budgetCategory "Krumm" 12345L
            match Domain.planMove true (monthWith [ odd; b ]) (request (CategorySide odd.Id) (CategorySide b.Id) 10000L) with
            | Ok plan -> failtest $"Ablehnung erwartet: {plan}"
            | Error e ->
                Expect.equal e "Der Betrag für Krumm hat mehr als zwei Nachkommastellen, deshalb wird nichts verschoben." "ohne YNAB"
        }
        test "Alle Gründe werden zusammen gemeldet" {
            let e = planErrorOf month (request (CategorySide (Guid.NewGuid())) (CategorySide (Guid.NewGuid())) 0L)
            Expect.stringContains e "größer als 0" "Betrag"
            Expect.stringContains e Domain.CategoryNotVisibleText "Kategorie"
        }
    ]

/// Fake-YNAB. `Assigned` ist der Live-Stand, `Failures` lässt eine Kategorie beim PATCH scheitern.
type private FakeYnab(categories: (Guid * string * int64) list) =
    let assigned = Dictionary<Guid, int64>()
    do
        for id, _, value in categories do assigned[id] <- value
    member val Attempts = ResizeArray<Guid * int64>()
    member val Failures = Dictionary<Guid, YnabError>()
    /// Der PATCH landet in YNAB, aber die Antwort geht verloren: BB sieht einen Fehler.
    member val LostAnswers = Dictionary<Guid, YnabError>()
    member val Reads = 0 with get, set
    member val FailRead = false with get, set
    member val OnWrite : Guid -> unit = ignore with get, set
    /// Läuft bei jedem Lesen des Monats, vor der Antwort.
    member val OnRead : unit -> unit = ignore with get, set
    member val WriteDelayMs = 0 with get, set
    /// Kategorien, die der Monat nicht mehr liefert (in YNAB gelöscht).
    member val Gone = HashSet<Guid>()
    member _.Assigned = assigned
    member this.Port : YnabPort =
        { FetchMonth =
            fun monthKey ->
                async {
                    this.Reads <- this.Reads + 1
                    this.OnRead ()
                    if this.FailRead then
                        return Error (YnabError.NetworkError "Lesen scheitert")
                    else
                        return
                            Ok
                                { Month = monthKey
                                  ToBeBudgeted = eur 100000L
                                  Categories =
                                    categories
                                    |> List.filter (fun (id, _, _) -> not (this.Gone.Contains id))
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
                    this.OnWrite id
                    if this.WriteDelayMs > 0 then do! Async.Sleep this.WriteDelayMs
                    match this.Failures.TryGetValue id, this.LostAnswers.TryGetValue id with
                    | (true, error), _ -> return Error error
                    | _, (true, error) ->
                        assigned[id] <- milliunits
                        return Error error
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
    let a, b = Guid.NewGuid(), Guid.NewGuid()
    FakeYnab([ a, "Lebensmittel", 100000L; b, "Urlaub", 20000L ]), a, b

let private moveOk (f: FakeYnab) req : ApplyReport =
    match run (moveMoney f.Port now (Server.Budgeting.Domain.monthKeyOf now) monthKey req) with
    | Ok (Ok report) -> report
    | other -> failtest $"Bericht erwartet: {other}"

let private retryOk (f: FakeYnab) (report: ApplyReport) : ApplyReport =
    match run (retryFailed f.Port now (Guid.Parse report.ApplicationId)) with
    | Ok r -> r
    | Error e -> failtest $"Bericht erwartet: {e}"

let private outcomes (report: ApplyReport) = report.Lines |> List.map (fun l -> l.Outcome)

let private isFailed outcome =
    match outcome with
    | Failed _ -> true
    | _ -> false

let private movementsOf (report: ApplyReport) =
    match Budgeting.Persistence.loadApplication (Guid.Parse report.ApplicationId) |> run with
    | Ok states -> states
    | Error e -> failtest $"Zeilen erwartet: {e}"

/// Die festgehaltenen Zeilen der Entscheidungen in BB über alle Monate, gelesen wie die Historie. Übernahme und
/// Beobachtung zählen nicht: sie hält das Beobachten vor jedem Befehl fest (budgeting-dgrp7).
let private movementRows (ids: Guid list) : int =
    ids
    |> List.sumBy (fun id ->
        match Budgeting.Persistence.loadMovements { CategoryId = Some id; Month = None; Origin = None } |> Async.RunSynchronously with
        | Ok found -> found |> List.filter (fun m -> not (isFromYnab m.Origin)) |> List.length
        | Error message -> failtest message)

let private networkDown = YnabError.NetworkError "Netz weg"

/// Eine festgehaltene Verschiebung von `a` (100 auf 70) nach `b` (20 auf 50) mit den angehängten
/// Ständen. `None` heißt: es wurde nie ein Ergebnis angehängt, der Lauf brach vorher ab. Vorher beobachtet BB
/// den Monat mit YNAB auf den alten Werten (budgeting-dgrp7): so sind sie Soll und bestätigter Stand, wie vor
/// jeder echten Entscheidung. Was der Test danach in `f` eingestellt hat, gilt wieder.
let private recordedMove (f: FakeYnab) (a: Guid) (b: Guid) (source: LineOutcome option) (target: LineOutcome option) : Guid =
    let shown = f.Assigned[a], f.Assigned[b], List.ofSeq f.Gone
    f.Assigned[a] <- 100000L
    f.Assigned[b] <- 20000L
    f.Gone.Clear()
    match run (observeMonth f.Port now monthKey) with
    | Ok _ -> ()
    | Error e -> failtest $"Beobachten erwartet: {e}"
    let shownA, shownB, gone = shown
    f.Assigned[a] <- shownA
    f.Assigned[b] <- shownB
    for id in gone do f.Gone.Add id |> ignore
    f.Reads <- 0
    let applicationId = Guid.NewGuid()
    let movement category name (oldAssigned: int64) (newAssigned: int64) : Budgeting.Persistence.Movement =
        { Id = Guid.NewGuid()
          ApplicationId = applicationId
          OccurredAt = now
          Origin = MoneyMoved
          Month = monthKey
          CategoryId = category
          CategoryName = name
          OldAssigned = oldAssigned
          NewAssigned = newAssigned }
    let sourceMovement = movement a "Lebensmittel" 100000L 70000L
    let targetMovement = movement b "Urlaub" 20000L 50000L
    match BudgetEventsFixture.recordGroups [ sourceMovement; targetMovement ] with
    | [ sourceMovement; targetMovement ] ->
        source |> Option.iter (BudgetEventsFixture.recordResult sourceMovement now)
        target |> Option.iter (BudgetEventsFixture.recordResult targetMovement now)
        sourceMovement.ApplicationId
    | other -> failtest $"zwei Zeilen erwartet, kamen {List.length other}"

let private retryApplication (f: FakeYnab) (applicationId: Guid) : ApplyReport =
    match run (retryFailed f.Port now applicationId) with
    | Ok report -> report
    | Error e -> failtest $"Bericht erwartet: {e}"

/// Der Typ des jüngsten Rückschreib-Ereignisses einer Zeile im Monats-Stream (budgeting-hyn77). Seit
/// budgeting-my8p8 lesen sich `AssignmentWriteBackWithdrawn` als `WithdrawnInBb` und
/// `AssignmentWriteBackSupersededInYnab` als `ChangedInYnab`; das Ereignis prüft zusätzlich den Schreibweg.
let private lastWriteBackType (applicationId: Guid) (categoryId: Guid) : string option =
    use conn = global.Persistence.getConnection ()
    let stream =
        match Budgeting.Events.monthIdOf monthKey with
        | Ok monthId -> Budgeting.Events.streamIdOf (Budgeting.Events.MonthStream monthId)
        | Error message -> failtest message
    match Budgeting.Persistence.loadBudgetEventsOn conn (Budgeting.Persistence.InStream stream) with
    | Error message -> failtest message
    | Ok events ->
        events
        |> List.filter (fun e ->
            match e.Event with
            | Budgeting.Events.BudgetEvent.AssignmentWrittenBackToYnab r
            | Budgeting.Events.BudgetEvent.AssignmentWriteBackFailed (r, _)
            | Budgeting.Events.BudgetEvent.AssignmentWriteBackSupersededInYnab r
            | Budgeting.Events.BudgetEvent.AssignmentWriteBackWithdrawn r ->
                r.DecisionEventId = applicationId && r.CategoryId = categoryId
            | _ -> false)
        |> List.tryLast
        |> Option.map (fun e -> Budgeting.Events.eventTypeName e.Event)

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
            f.Assigned[a] <- 80000L // nach dem Anzeigen in YNAB geändert
            let _ = moveOk f (request (CategorySide a) (CategorySide b) 30000L)
            Expect.equal (List.ofSeq f.Attempts) [ a, 50000L; b, 50000L ] "erst Quelle, dann Ziel, relativ zu 80 €"

        testCase "Bewegungen sind vor dem ersten PATCH festgehalten, mit gemeinsamer Gruppen-Id" <| fun () ->
            let f, a, b = fake ()
            let seen = ResizeArray<int>()
            f.OnWrite <- fun _ -> seen.Add(movementRows [ a; b ])
            let report = moveOk f (request (CategorySide a) (CategorySide b) 30000L)
            Expect.equal (List.ofSeq seen) [ 2; 2 ] "vor jedem PATCH sind beide Bewegungen da"
            let states = movementsOf report
            Expect.equal (states |> List.map (fun s -> s.Movement.Origin)) [ MoneyMoved; MoneyMoved ] "Herkunft"
            Expect.equal (states |> List.map (fun s -> s.Movement.CategoryId)) [ a; b ] "Quelle vor Ziel"
            Expect.equal (states |> List.map (fun s -> string s.Movement.ApplicationId) |> List.distinct) [ report.ApplicationId ] "eine Gruppe"
            Expect.equal (outcomes report) [ Written; Written ] "geschrieben"

        testCase "Zuweisen hält eine Bewegung mit Herkunft Zuweisen fest" <| fun () ->
            let f, a, b = fake ()
            let report = moveOk f (request ToBeBudgetedSide (CategorySide b) 30000L)
            Expect.equal (movementsOf report |> List.map (fun s -> s.Movement.Origin)) [ MoneyAssigned ] "Herkunft"
            Expect.equal (List.ofSeq f.Attempts) [ b, 50000L ] "ein PATCH"
            Expect.equal f.Assigned[a] 100000L "die andere Kategorie bleibt"

        testCase "Scheitert das Lesen, ist nichts geschrieben und nichts festgehalten" <| fun () ->
            let f, a, b = fake ()
            f.FailRead <- true
            match run (moveMoney f.Port now (Server.Budgeting.Domain.monthKeyOf now) monthKey (request (CategorySide a) (CategorySide b) 30000L)) with
            | Error (YnabError.NetworkError _) -> ()
            | other -> failtest $"Lesefehler erwartet: {other}"
            Expect.isEmpty f.Attempts "kein PATCH"
            Expect.equal (movementRows [ a; b ]) 0 "keine Bewegung"

        testCase "Ein abgelehnter Auftrag schreibt nichts und hält nichts fest" <| fun () ->
            let f, a, b = fake ()
            match run (moveMoney f.Port now (Server.Budgeting.Domain.monthKeyOf now) monthKey (request (CategorySide a) (CategorySide (Guid.NewGuid())) 30000L)) with
            | Ok (Error message) -> Expect.equal message Domain.CategoryNotVisibleText "Grund"
            | other -> failtest $"Ablehnung erwartet: {other}"
            Expect.isEmpty f.Attempts "kein PATCH"
            Expect.equal (movementRows [ a; b ]) 0 "keine Bewegung"

        testCase "Fehlgeschlagener Ziel-PATCH: Quelle bleibt geschrieben, Ziel ist mit Grund erneut sendbar" <| fun () ->
            let f, a, b = fake ()
            f.Failures[b] <- networkDown
            let report = moveOk f (request (CategorySide a) (CategorySide b) 30000L)
            Expect.equal report.Lines.Head.Outcome Written "Quelle geschrieben"
            Expect.equal report.Lines[1].Outcome (Failed "Netzwerkfehler: Netz weg") "Ziel mit Grund"
            Expect.equal f.Assigned[a] 70000L "kein Rollback"
            f.Failures.Clear()
            let again = retryOk f report
            Expect.equal (outcomes again) [ Written; Written ] "erneut gesendet"
            Expect.equal f.Assigned[b] 50000L "Ziel steht"
            Expect.equal (f.Attempts |> Seq.filter (fun (i, _) -> i = a) |> Seq.length) 1 "Quelle nur einmal"

        testCase "GIVEN Quelle-PATCH scheitert WHEN verschoben wird THEN ist das Ziel nicht gesendet, beide fehlgeschlagen" <| fun () ->
            let f, a, b = fake ()
            f.Failures[a] <- networkDown
            let report = moveOk f (request (CategorySide a) (CategorySide b) 30000L)
            Expect.equal (List.ofSeq f.Attempts) [ a, 70000L ] "nur die Quelle wurde versucht"
            Expect.isTrue (outcomes report |> List.forall isFailed) "beide fehlgeschlagen"
            Expect.equal f.Assigned[b] 20000L "das Ziel blieb"

        testCase "GIVEN Quelle scheiterte WHEN erneut gesendet THEN geht erst die Quelle, dann das Ziel" <| fun () ->
            let f, a, b = fake ()
            f.Failures[a] <- networkDown
            let report = moveOk f (request (CategorySide a) (CategorySide b) 30000L)
            f.Failures.Clear()
            f.Attempts.Clear()
            let again = retryOk f report
            Expect.equal (List.ofSeq f.Attempts) [ a, 70000L; b, 50000L ] "Reihenfolge"
            Expect.equal (outcomes again) [ Written; Written ] "beide geschrieben"

        testCase "GIVEN Quelle scheitert wieder WHEN erneut gesendet THEN bleibt das Ziel ungesendet" <| fun () ->
            let f, a, b = fake ()
            f.Failures[a] <- networkDown
            let report = moveOk f (request (CategorySide a) (CategorySide b) 30000L)
            f.Attempts.Clear()
            let again = retryOk f report
            Expect.equal (List.ofSeq f.Attempts) [ a, 70000L ] "nur die Quelle"
            Expect.isTrue (outcomes again |> List.forall isFailed) "beide bleiben fehlgeschlagen"

        testCase "Die Quelle stand schon auf dem Ziel: nichts senden, das Ziel geht hinaus" <| fun () ->
            let f, a, b = fake ()
            f.Failures[a] <- networkDown
            let report = moveOk f (request (CategorySide a) (CategorySide b) 30000L)
            f.Failures.Clear()
            f.Attempts.Clear()
            f.Assigned[a] <- 70000L // der PATCH kam an, nur die Antwort ging verloren
            let again = retryOk f report
            Expect.equal (List.ofSeq f.Attempts) [ b, 50000L ] "nur das Ziel"
            Expect.equal (outcomes again) [ Written; Written ] "beide geschrieben"

        // budgeting-my8p8: das ungesendete Ziel hieß "in YNAB geändert", obwohl YNAB es nie berührt hatte. Roman
        // suchte in YNAB eine Änderung am Ziel, die es nicht gab.
        testCase "Hat YNAB bei der Quelle gewonnen, bleibt das Ziel ungesendet, heißt in BB zurückgezogen und die Verschiebung ist erledigt" <| fun () ->
            let f, a, b = fake ()
            f.Failures[a] <- networkDown
            let report = moveOk f (request (CategorySide a) (CategorySide b) 30000L)
            f.Failures.Clear()
            f.Attempts.Clear()
            f.Assigned[a] <- 90000L
            let again = retryOk f report
            Expect.isEmpty f.Attempts "kein PATCH: das Geld käme sonst aus Zu verteilen"
            Expect.equal (outcomes again) [ ChangedInYnab; WithdrawnInBb ] "Quelle in YNAB geändert, Ziel in BB zurückgezogen"
            let applicationId = Guid.Parse report.ApplicationId
            Expect.equal (lastWriteBackType applicationId a) (Some "AssignmentWriteBackSupersededInYnab") "YNAB gewinnt bei der Quelle"
            Expect.equal (lastWriteBackType applicationId b) (Some "AssignmentWriteBackWithdrawn") "das Ziel ungesendet zurückgezogen"

        testCase "GIVEN die Quelle landete, die Antwort ging verloren und sie änderte sich danach WHEN erneut gesendet THEN bleibt das Ziel ungesendet und das Geld in Zu verteilen" <| fun () ->
            let f, a, b = fake ()
            f.LostAnswers[a] <- networkDown
            let report = moveOk f (request (CategorySide a) (CategorySide b) 30000L)
            Expect.equal f.Assigned[a] 70000L "der PATCH kam an"
            Expect.isTrue (outcomes report |> List.forall isFailed) "BB meldet beide als fehlgeschlagen"
            f.LostAnswers.Clear()
            f.Attempts.Clear()
            f.Assigned[a] <- 65000L
            let again = retryOk f report
            Expect.isEmpty f.Attempts "kein PATCH: die Quelle gehört YNAB, das Ziel bleibt liegen"
            Expect.equal (f.Assigned[a], f.Assigned[b]) (65000L, 20000L) "die 30 € sind weder am Ziel noch zurück an der Quelle"
            Expect.equal (outcomes again) [ ChangedInYnab; WithdrawnInBb ] "beide geschlossen, das nie gesendete Ziel in BB zurückgezogen"
            let second = retryOk f report
            Expect.isEmpty f.Attempts "ein weiteres Senden holt das Ziel nicht nach"
            Expect.equal (outcomes second) [ ChangedInYnab; WithdrawnInBb ] "der Stand bleibt"

        // budgeting-nfrds: `held` stammte nur aus Zeilen desselben Laufs. Die Quelle stand schon auf
        // "in YNAB geändert", das Ziel ohne Stand blieb ewig "nicht gesendet".
        testCase "GIVEN Quelle in YNAB geändert, Ziel ohne Stand WHEN erneut gesendet THEN geht das Ziel nicht hinaus und die Verschiebung schließt" <| fun () ->
            let f, a, b = fake ()
            f.Assigned[a] <- 90000L
            let applicationId = recordedMove f a b (Some ChangedInYnab) None
            let again = retryApplication f applicationId
            Expect.isEmpty f.Attempts "kein PATCH: das Geld käme aus Zu verteilen"
            Expect.equal (outcomes again) [ ChangedInYnab; WithdrawnInBb ] "beide geschlossen (ADR 0070), das Ziel in BB zurückgezogen"
            Expect.equal (lastWriteBackType applicationId b) (Some "AssignmentWriteBackWithdrawn") "das Ziel ungesendet zurückgezogen"

        // budgeting-my8p8: eine in BB zurückgezogene Zeile ist geschlossen wie eine in YNAB geänderte.
        testCase "GIVEN Quelle in YNAB geändert, Ziel in BB zurückgezogen WHEN erneut gesendet THEN geht kein PATCH für das Ziel hinaus" <| fun () ->
            let f, a, b = fake ()
            f.Assigned[a] <- 90000L
            let applicationId = recordedMove f a b (Some ChangedInYnab) (Some WithdrawnInBb)
            let again = retryApplication f applicationId
            Expect.isEmpty (f.Attempts |> Seq.filter (fun (i, _) -> i = b)) "kein PATCH für das Ziel"
            Expect.isEmpty f.Attempts "auch keiner für die Quelle"
            Expect.equal (outcomes again) [ ChangedInYnab; WithdrawnInBb ] "der Stand bleibt"

        // budgeting-nfrds: ein Abbruch nach der Quelle ließ das Ziel als "nicht gesendet" ewig offen.
        testCase "GIVEN Quelle geschrieben, Ziel ohne Stand WHEN erneut gesendet THEN greift das Ziel auf und der Bericht zeigt nichts Offenes" <| fun () ->
            let f, a, b = fake ()
            f.Assigned[a] <- 70000L
            let applicationId = recordedMove f a b (Some Written) None
            let again = retryApplication f applicationId
            Expect.equal (List.ofSeq f.Attempts) [ b, 50000L ] "nur das Ziel"
            Expect.equal (outcomes again) [ Written; Written ] "nichts mehr offen"

        testCase "GIVEN der Lauf brach vor der Quelle ab WHEN erneut gesendet THEN geht erst die Quelle, dann das Ziel" <| fun () ->
            let f, a, b = fake ()
            let again = retryApplication f (recordedMove f a b None None)
            Expect.equal (List.ofSeq f.Attempts) [ a, 70000L; b, 50000L ] "Reihenfolge"
            Expect.equal (outcomes again) [ Written; Written ] "beide geschrieben"

        testCase "GIVEN Quelle ohne Stand scheitert WHEN erneut gesendet THEN bleibt das Ziel ungesendet und erneut sendbar" <| fun () ->
            let f, a, b = fake ()
            f.Failures[a] <- networkDown
            let again = retryApplication f (recordedMove f a b None None)
            Expect.equal (List.ofSeq f.Attempts) [ a, 70000L ] "nur die Quelle"
            Expect.isTrue (outcomes again |> List.forall isFailed) "beide fehlgeschlagen"

        // budgeting-nfrds, Nachtrag zu ADR 0070: die Quelle ging hinaus, obwohl das Ziel schon
        // verloren war. Das Geld lag dann in Zu verteilen. budgeting-my8p8: die ungesendete Quelle hieß
        // "in YNAB geändert", obwohl YNAB sie nie berührt hatte.
        testCase "GIVEN beide Zeilen fehlgeschlagen, Ziel in YNAB geändert WHEN erneut gesendet THEN geht die Quelle nicht hinaus" <| fun () ->
            let f, a, b = fake ()
            f.Assigned[b] <- 25000L
            let failed = Some (Failed "Netzwerkfehler: Netz weg")
            let applicationId = recordedMove f a b failed failed
            let again = retryApplication f applicationId
            Expect.isEmpty f.Attempts "kein PATCH"
            Expect.equal (f.Assigned[a], f.Assigned[b]) (100000L, 25000L) "YNAB bleibt, wie es ist"
            Expect.equal (outcomes again) [ WithdrawnInBb; ChangedInYnab ] "Quelle in BB zurückgezogen, Ziel in YNAB geändert"
            Expect.equal (lastWriteBackType applicationId a) (Some "AssignmentWriteBackWithdrawn") "die Quelle ungesendet zurückgezogen"
            let second = retryApplication f applicationId
            Expect.isEmpty f.Attempts "ein weiteres Senden holt die Quelle nicht nach"
            Expect.equal (outcomes second) [ WithdrawnInBb; ChangedInYnab ] "der Stand bleibt"

        testCase "GIVEN die Quelle landete, nur die Antwort ging verloren, das Ziel änderte sich WHEN erneut gesendet THEN gilt die Quelle als geschrieben" <| fun () ->
            let f, a, b = fake ()
            f.Assigned[a] <- 70000L
            f.Assigned[b] <- 25000L
            let failed = Some (Failed "Netzwerkfehler: Netz weg")
            let again = retryApplication f (recordedMove f a b failed failed)
            Expect.isEmpty f.Attempts "kein PATCH"
            Expect.equal (outcomes again) [ Written; ChangedInYnab ] "die Quelle steht wirklich auf dem Ziel"

        testCase "GIVEN das Ziel fehlt im Monat WHEN erneut gesendet THEN geht die Quelle nicht hinaus und bleibt fehlgeschlagen" <| fun () ->
            let f, a, b = fake ()
            f.Gone.Add b |> ignore
            let failed = Some (Failed "Netzwerkfehler: Netz weg")
            let again = retryApplication f (recordedMove f a b failed failed)
            Expect.isEmpty f.Attempts "kein PATCH"
            Expect.isTrue (outcomes again |> List.forall isFailed) "bleibt erneut sendbar"

        testCase "GIVEN Ziel fehlgeschlagen, Quelle geschrieben, Ziel steht unverändert WHEN erneut gesendet THEN geht das Ziel hinaus" <| fun () ->
            let f, a, b = fake ()
            f.Assigned[a] <- 70000L
            let again = retryApplication f (recordedMove f a b (Some Written) (Some (Failed "Rate-Limit")))
            Expect.equal (List.ofSeq f.Attempts) [ b, 50000L ] "das Ziel"
            Expect.equal (outcomes again) [ Written; Written ] "geschrieben"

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
            let moving = moveMoney f.Port now (Server.Budgeting.Domain.monthKeyOf now) key (request (CategorySide a) (CategorySide b) 30000L) |> Async.StartAsTask
            Threading.Thread.Sleep 50
            Expect.equal f.Reads 0 "gelesen wird erst unter der Sperre, sonst wäre der Stand veraltet"
            Expect.isEmpty f.Attempts "Verschieben wartet auf die Sperre"
            release.Release() |> ignore
            held.Wait()
            moving.Wait()
            Expect.equal f.Reads 1 "danach liest es einmal"
            Expect.equal f.Attempts.Count 2 "danach läuft es"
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
        test "Nur die Verschiebung hängt ihre Zeilen aneinander" {
            Expect.equal
                ([ TargetsApplied; MoneyMoved; MoneyAssigned ] |> List.map Domain.sendsInOrder)
                [ false; true; false ] "Reihenfolge"
        }
    ]

// budgeting-nfrds: die API-Grenze von "Verschieben", ohne Settings und Netz.
let private boundaryTests =
    let moveWith (f: FakeYnab) (monthKeyText: string) req =
        Server.Api.moveMoneyWith (Server.YnabTarget.explain (Some "t") (Some "b") None |> Result.toOption) (fun _ _ -> f.Port) (DateOnly.FromDateTime now) now monthKeyText req |> run

    let rejected (f: FakeYnab) (ids: Guid list) monthKeyText req : string =
        match moveWith f monthKeyText req with
        | Ok report -> failtest $"Ablehnung erwartet: {report}"
        | Error message ->
            Expect.isEmpty f.Attempts "kein PATCH"
            Expect.equal f.Reads 0 "YNAB wird nicht gelesen"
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
            let months = ResizeArray<string>()
            let port : YnabPort =
                { f.Port with
                    SetAssigned =
                        fun month id value ->
                            months.Add month
                            f.Port.SetAssigned month id value }
            match
                Server.Api.moveMoneyWith (Server.YnabTarget.explain (Some "t") (Some "b") None |> Result.toOption) (fun _ _ -> port) (DateOnly.FromDateTime now) now "2031-02-01" (request (CategorySide a) (CategorySide b) 30000L)
                |> run
            with
            | Ok report ->
                Expect.equal report.Month "2031-02-01" "Bericht"
                Expect.equal (List.ofSeq months) [ "2031-02-01"; "2031-02-01" ] "beide PATCHes"
                Expect.equal ((movementsOf report).Head.Movement.Month) "2031-02-01" "Bewegung"
            | Error e -> failtest $"Bericht erwartet: {e}"

        testCase "Antwortet der Monat 404, kommt der Fehler zurück und nichts wird festgehalten" <| fun () ->
            let f, a, b = fake ()
            let port : YnabPort =
                { f.Port with FetchMonth = fun key -> async { return Error (YnabError.MonthNotOpen key) } }
            match
                Server.Api.moveMoneyWith (Server.YnabTarget.explain (Some "t") (Some "b") None |> Result.toOption) (fun _ _ -> port) (DateOnly.FromDateTime now) now "2031-02-01" (request (CategorySide a) (CategorySide b) 30000L)
                |> run
            with
            | Error message -> Expect.equal message "Monat nicht offen" "Grund"
            | Ok _ -> failtest "Fehler erwartet"
            Expect.isEmpty f.Attempts "nichts gesendet"
            Expect.equal (movementRows [ a; b ]) 0 "keine Bewegung"

        testCase "Antwortet der PATCH der Quelle 404, hält die Folgezeile an und nichts geht ans Ziel" <| fun () ->
            let f, a, b = fake ()
            f.Failures[a] <- YnabError.MonthNotOpen monthKey
            match moveWith f monthKey (request (CategorySide a) (CategorySide b) 30000L) with
            | Ok report ->
                let outcomeOf id = report.Lines |> List.find (fun l -> l.CategoryId = id) |> fun l -> l.Outcome
                Expect.equal (outcomeOf a) (Failed "Monat nicht offen") "Quelle"
                Expect.equal (outcomeOf b) (Failed TargetHeldBack) "Ziel"
                Expect.equal (f.Attempts |> Seq.map fst |> List.ofSeq) [ a ] "nur die Quelle gesendet"
            | Error e -> failtest $"Bericht erwartet: {e}"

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
        testCase "Null und negative Beträge werden abgelehnt, bevor YNAB gelesen wird, auch am Rand von decimal" <| fun () ->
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
            | Error message -> Expect.equal message "Netzwerkfehler: Lesen scheitert" "dieselbe Übersetzung wie die Zeilen"
            | Ok report -> failtest $"Fehler erwartet: {report}"

        // budgeting-mz7gg: Ohne Token oder Budget gibt es kein YNAB-Ziel, BB baut keinen Port und liest seinen eigenen
        // Monat. Ein Monat ohne Anker und ohne YNAB-Stand (2098, laufend laut Uhr) endet mit dem Satz dazu, nichts ist geschrieben.
        testCase "Ohne Token oder ohne Budget fragt Verschieben YNAB nicht und liest BBs Monat" <| fun () ->
            let _, a, b = fake ()
            let req = request (CategorySide a) (CategorySide b) 30000L
            let noPort = fun (_: string) (_: YnabBudgetId) -> failwith "ohne YNAB-Ziel kein Port"
            for token, budget in [ None, Some "b"; Some "t", None; Some " ", Some "b" ] do
                let result = Server.Api.moveMoneyWith (Server.YnabTarget.explain token budget None |> Result.toOption) noPort (DateOnly(2098, 2, 10)) now "2098-02-01" req |> run
                Expect.equal result (Error Server.Budgeting.QueryHandlers.NoBbMonthText) $"{token} {budget}"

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

let private assignOk (f: FakeYnab) req : ApplyReport =
    match run (assignMoney f.Port now (Server.Budgeting.Domain.monthKeyOf now) monthKey req) with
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
        testCase "Monat frisch lesen, Bewegung vor dem PATCH festhalten, genau ein PATCH mit dem absoluten Wert" <| fun () ->
            let f, a, b = fake ()
            let seen = ResizeArray<int>()
            f.OnWrite <- fun _ -> seen.Add(movementRows [ a; b ])
            let report = assignOk f (assign a 120000L)
            Expect.equal f.Reads 1 "einmal gelesen"
            Expect.equal (List.ofSeq seen) [ 1 ] "vor dem PATCH festgehalten"
            Expect.equal (List.ofSeq f.Attempts) [ a, 120000L ] "absolut"
            Expect.equal (outcomes report) [ Written ] "Ergebnis angehängt"
            Expect.equal (movementsOf report).Head.Movement.Origin MoneyAssigned "Herkunft"
            Expect.isNone report.ActualToBeBudgeted "liest Zu verteilen nicht neu"

        testCase "Steht YNAB anders als der Client sah, gilt der Wert und die Bewegung nennt YNABs Stand als alt" <| fun () ->
            let f, a, _ = fake ()
            f.Assigned[a] <- 80000L
            let report = assignOk f (assign a 120000L)
            Expect.equal (List.ofSeq f.Attempts) [ a, 120000L ] "der Wert gilt"
            Expect.equal report.Lines.Head.OldAssigned (eur 80000L) "YNABs Stand"

        testCase "Steht YNAB schon auf dem Wert, entsteht nichts: keine Bewegung, kein PATCH, Bericht ohne Zeilen" <| fun () ->
            let f, a, b = fake ()
            let report = assignOk f (assign a 100000L)
            Expect.isEmpty report.Lines "keine Zeile"
            Expect.equal report.ApplicationId (string Guid.Empty) "keine Anwendung, also keine Id"
            Expect.equal report.Month monthKey "Monat im Bericht"
            Expect.isEmpty f.Attempts "kein PATCH"
            Expect.equal (movementRows [ a; b ]) 0 "keine Bewegung"

        testCase "Monat nicht lesbar: außen Error, nichts festgehalten" <| fun () ->
            let f, a, b = fake ()
            f.FailRead <- true
            match run (assignMoney f.Port now (Server.Budgeting.Domain.monthKeyOf now) monthKey (assign a 120000L)) with
            | Error (YnabError.NetworkError _) -> ()
            | other -> failtest $"Lesefehler erwartet: {other}"
            Expect.equal (movementRows [ a; b ]) 0 "keine Bewegung"

        testCase "Monat nicht offen (404): der Fehler kommt zurück, nichts gesendet" <| fun () ->
            let f, a, b = fake ()
            let port : YnabPort =
                { f.Port with FetchMonth = fun key -> async { return Error (YnabError.MonthNotOpen key) } }
            match run (assignMoney port now (Server.Budgeting.Domain.monthKeyOf now) monthKey (assign a 120000L)) with
            | Error (YnabError.MonthNotOpen _) -> ()
            | other -> failtest $"404 erwartet: {other}"
            Expect.isEmpty f.Attempts "nichts gesendet"
            Expect.equal (movementRows [ a; b ]) 0 "keine Bewegung"

        testCase "Abgelehnt: innen Error, nichts festgehalten, nichts gesendet" <| fun () ->
            let f, a, b = fake ()
            match run (assignMoney f.Port now (Server.Budgeting.Domain.monthKeyOf now) monthKey (assign (Guid.NewGuid()) 120000L)) with
            | Ok (Error message) -> Expect.equal message Domain.CategoryNotVisibleText "Grund"
            | other -> failtest $"Ablehnung erwartet: {other}"
            Expect.isEmpty f.Attempts "kein PATCH"
            Expect.equal (movementRows [ a; b ]) 0 "keine Bewegung"

        testCase "Scheitert der PATCH, steht die Zeile fehlgeschlagen im Bericht, mit Grund" <| fun () ->
            let f, a, _ = fake ()
            f.Failures[a] <- networkDown
            let report = assignOk f (assign a 120000L)
            Expect.equal (outcomes report) [ Failed "Netzwerkfehler: Netz weg" ] "Grund"

        // infrastructure-vp308: bei 400 hängte `interpretAssignResponse` YNABs Antwortrumpf an. Der Grund stand
        // so für immer in `AssignmentWriteBackFailed` und im Bericht. Der Marker ist erfunden.
        testCase "GIVEN YNAB lehnt den PATCH mit 400 ab WHEN Zuweisen THEN nennen Ereignis und Bericht einen festen Satz ohne Rumpf" <| fun () ->
            let f, a, _ = fake ()
            match Server.YnabClient.interpretAssignResponse monthKey 400 "{\"error\":{\"detail\":\"marker-vp308\"}}" with
            | Error e -> f.Failures[a] <- e
            | Ok () -> failtest "400 ist ein Fehler"
            let report = assignOk f (assign a 120000L)
            let expected = Failed "YNAB hat abgelehnt: Zuweisung ungültig (HTTP 400)"
            Expect.equal (outcomes report) [ expected ] "Bericht"
            Expect.equal ((movementsOf report) |> List.map (fun s -> s.Latest)) [ Some expected ] "AssignmentWriteBackFailed in events"

        testCase "429 beim PATCH: fehlgeschlagen mit Wartezeit, erneut sendbar" <| fun () ->
            let f, a, _ = fake ()
            f.Failures[a] <- YnabError.RateLimitExceeded 60
            let report = assignOk f (assign a 120000L)
            Expect.equal (outcomes report) [ Failed "Rate-Limit (HTTP 429), erneut in 60 Sekunden" ] "Grund"
            f.Failures.Remove a |> ignore
            Expect.equal (outcomes (retryOk f report)) [ Written ] "danach geht es"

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
            let assigning = assignMoney f.Port now (Server.Budgeting.Domain.monthKeyOf now) key (assign a 120000L) |> Async.StartAsTask
            let moving = moveMoney f.Port now (Server.Budgeting.Domain.monthKeyOf now) key (request (CategorySide a) (CategorySide b) 30000L) |> Async.StartAsTask
            Threading.Thread.Sleep 50
            Expect.equal f.Reads 0 "gelesen wird erst unter der Sperre"
            Expect.isEmpty f.Attempts "beide warten"
            release.Release() |> ignore
            held.Wait()
            assigning.Wait()
            moving.Wait()
            Expect.equal f.Reads 2 "danach liest jeder einmal"
            Expect.equal f.Attempts.Count 3 "eine Zuweisung, zwei Zeilen Verschiebung"

        testCase "Erneutes Senden einer fehlgeschlagenen Zuweisung: gesendet" <| fun () ->
            let f, a, _ = fake ()
            f.Failures[a] <- networkDown
            let report = assignOk f (assign a 120000L)
            f.Failures.Remove a |> ignore
            Expect.equal (outcomes (retryOk f report)) [ Written ] "geschrieben"
            Expect.equal f.Assigned[a] 120000L "Stand"

        testCase "Erneutes Senden: YNAB steht schon am Ziel, die Zeile gilt als geschrieben" <| fun () ->
            let f, a, _ = fake ()
            f.LostAnswers[a] <- networkDown
            let report = assignOk f (assign a 120000L)
            f.LostAnswers.Remove a |> ignore
            let attempts = f.Attempts.Count
            Expect.equal (outcomes (retryOk f report)) [ Written ] "geschrieben"
            Expect.equal f.Attempts.Count attempts "kein zweiter PATCH"

        testCase "Erneutes Senden: steht YNAB anders, gewinnt YNAB" <| fun () ->
            let f, a, _ = fake ()
            f.Failures[a] <- networkDown
            let report = assignOk f (assign a 120000L)
            f.Failures.Remove a |> ignore
            f.Assigned[a] <- 77000L
            Expect.equal (outcomes (retryOk f report)) [ ChangedInYnab ] "in YNAB geändert"
            Expect.equal f.Assigned[a] 77000L "nichts überschrieben"
    ]

let private assignBoundaryTests =
    let assignWith (f: FakeYnab) (monthKeyText: string) req =
        Server.Api.assignMoneyWith (Server.YnabTarget.explain (Some "t") (Some "b") None |> Result.toOption) (fun _ _ -> f.Port) (DateOnly.FromDateTime now) now monthKeyText req |> run
    let rejected (f: FakeYnab) (ids: Guid list) monthKeyText req : string =
        match assignWith f monthKeyText req with
        | Ok report -> failtest $"Ablehnung erwartet: {report}"
        | Error message ->
            Expect.isEmpty f.Attempts "kein PATCH"
            Expect.equal f.Reads 0 "YNAB wird nicht gelesen"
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
        testCase "Der Monat des Auftrags gilt, ein Lese- und ein Schreibaufruf" <| fun () ->
            let f, a, _ = fake ()
            match assignWith f "2031-02-01" (assign a 120000L) with
            | Ok report -> Expect.equal report.Month "2031-02-01" "Bericht"
            | Error e -> failtest e
            Expect.equal (List.ofSeq f.Attempts) [ a, 120000L ] "PATCH"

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
            Expect.equal (assignWith f monthKey (assign a 120000L)) (Error "Netzwerkfehler: Lesen scheitert") "Text"

        // budgeting-mz7gg: wie bei Verschieben.
        testCase "Ohne Token oder ohne Budget fragt Zuweisen YNAB nicht und liest BBs Monat" <| fun () ->
            let _, a, _ = fake ()
            let req = assign a 120000L
            let noPort = fun (_: string) (_: YnabBudgetId) -> failwith "ohne YNAB-Ziel kein Port"
            for token, budget in [ None, Some "b"; Some "t", None; Some " ", Some "b" ] do
                let result = Server.Api.assignMoneyWith (Server.YnabTarget.explain token budget None |> Result.toOption) noPort (DateOnly(2098, 2, 10)) now "2098-02-01" req |> run
                Expect.equal result (Error Server.Budgeting.QueryHandlers.NoBbMonthText) $"{token} {budget}"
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
        Budgeting.Persistence.recordDecisionOn conn None (DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc).AddHours(float hour.Value)) monthKey origin lines [] []
        |> ignore
    let query conn =
        match Budgeting.Persistence.queryRecentCategories conn MoneyMoved 10 with
        | Ok ids -> ids
        | Error message -> failtest message
    testList "Zuletzt verwendet" [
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
        testCase "Der Weg über die Abfrage liest die Bewegungen aus jedem Monat und kein YNAB" <| fun () ->
            Budgeting.Persistence.initializeBudgetingSchema ()
            let f, a, b = fake ()
            let other = run (moveMoney f.Port now (Server.Budgeting.Domain.monthKeyOf now) "2031-05-01" (request (CategorySide a) (CategorySide b) 30000L))
            Expect.isOk other "verschoben"
            let reads = f.Reads
            let recent = run (QueryHandlers.recentMoveCategories ()) |> Result.defaultValue []
            Expect.equal (recent |> List.truncate 2) [ b; a ] "neueste zuerst, auch aus einem anderen Monat"
            Expect.equal f.Reads reads "keine YNAB-Anfrage"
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


// budgeting-qm5x9, ADR 0084 Punkt 8: Verschieben und Zuweisen mit Befehls-Id. Eine Wiederholung liest YNAB
// nicht, hängt nichts an und antwortet aus dem Stream.
let private commandTests =
    let testCase name body =
        testCase name (fun () ->
            Budgeting.Persistence.initializeBudgetingSchema ()
            body ())
    let withId (id: Guid) (req: AssignRequest) = { req with CommandId = Some id }
    let assignWithId (f: FakeYnab) (id: Guid) (req: AssignRequest) = run (assignMoney f.Port now (Server.Budgeting.Domain.monthKeyOf now) monthKey (withId id req))
    let assignIdOk f id req =
        match assignWithId f id req with
        | Ok (Ok report) -> report
        | other -> failtest $"Bericht erwartet: {other}"
    let forget (f: FakeYnab) =
        f.Reads <- 0
        f.Attempts.Clear()

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Befehls-Id: Verschieben und Zuweisen" [
        testCase "GIVEN ein Zuweisen mit Id ist festgehalten WHEN es mit derselben Id wiederkommt THEN liest der Server YNAB nicht, schreibt nichts und antwortet wie beim ersten Mal" <| fun () ->
            let f, a, b = fake ()
            let x = Guid.NewGuid()
            let first = assignIdOk f x (assign a 120000L)
            let events = BudgetEventsFixture.eventsMentioning [ a; b ]
            forget f
            let again = assignIdOk f x (assign a 120000L)
            Expect.equal (BudgetEventsFixture.eventsMentioning [ a; b ]) events "kein Ereignis"
            Expect.equal f.Reads 0 "kein FetchMonth"
            Expect.isEmpty f.Attempts "kein SetAssigned"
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
            Expect.equal f.Reads 0 "kein FetchMonth"
            Expect.isEmpty f.Attempts "kein SetAssigned"
            Expect.equal (f.Assigned[a], f.Assigned[b]) (70000L, 50000L) "einmal verschoben"
            Expect.equal again.ApplicationId first.ApplicationId "dieselbe Anwendung"
            Expect.equal again.Lines first.Lines "dieselben Zeilen"
            Expect.isNone again.ActualToBeBudgeted "kein Zu verteilen"

        testCase "Ein Verschieben aus Zu verteilen mit Id wird als Zuweisen erkannt und nicht wiederholt" <| fun () ->
            let f, _, b = fake ()
            let req = { request ToBeBudgetedSide (CategorySide b) 30000L with CommandId = Some (Guid.NewGuid()) }
            let first = moveOk f req
            forget f
            let again = moveOk f req
            Expect.isEmpty f.Attempts "kein SetAssigned"
            Expect.equal again.ApplicationId first.ApplicationId "dieselbe Anwendung"

        testCase "GIVEN Zuweisen X auf 50 € und danach Y auf 60 € WHEN X verspätet wiederkommt THEN geht kein PATCH hinaus und YNAB bleibt auf 60 €" <| fun () ->
            let f, a, _ = fake ()
            let x = Guid.NewGuid()
            assignIdOk f x (assign a 50000L) |> ignore
            assignIdOk f (Guid.NewGuid()) (assign a 60000L) |> ignore
            forget f
            assignIdOk f x (assign a 50000L) |> ignore
            Expect.isEmpty f.Attempts "kein PATCH"
            Expect.equal f.Assigned[a] 60000L "der spätere Wert bleibt"

        testCase "Ein Zuweisen ohne Ereignis hält seine Id nicht fest, die Wiederholung wird neu ausgewertet und schreibt" <| fun () ->
            let f, a, _ = fake ()
            let x = Guid.NewGuid()
            let unchanged = assignIdOk f x (assign a 100000L)
            Expect.isEmpty unchanged.Lines "YNAB stand schon auf dem Wert"
            Expect.equal (BudgetEventsFixture.processedCommandRows x) 0L "keine Befehlszeile"
            f.Assigned[a] <- 80000L
            let again = assignIdOk f x (assign a 100000L)
            Expect.equal (List.ofSeq f.Attempts) [ a, 100000L ] "neu ausgewertet und geschrieben"
            Expect.equal (outcomes again) [ Written ] "geschrieben"

        testCase "Die Id eines Verschiebens als Zuweisen gesendet wird abgelehnt, ohne Ereignis und ohne YNAB" <| fun () ->
            let f, a, b = fake ()
            let x = Guid.NewGuid()
            moveOk f { request (CategorySide a) (CategorySide b) 30000L with CommandId = Some x } |> ignore
            let events = BudgetEventsFixture.eventsMentioning [ a; b ]
            forget f
            match assignWithId f x (assign a 10000L) with
            | Ok (Error message) -> Expect.equal message ForeignCommandText "innen abgelehnt"
            | other -> failtest $"Ablehnung erwartet: {other}"
            Expect.equal (BudgetEventsFixture.eventsMentioning [ a; b ]) events "kein Ereignis"
            Expect.equal f.Reads 0 "kein FetchMonth"
            Expect.isEmpty f.Attempts "kein SetAssigned"

        // Bug: die Prüfung verglich nur Kontext, Monat und Typ. Dieselbe Id als Zuweisen auf eine andere Kategorie
        // lieferte still den Bericht der ersten Kategorie, die zweite blieb unverändert.
        testCase "Die Id eines Zuweisens auf eine Kategorie als Zuweisen auf eine andere gesendet wird abgelehnt, ohne Ereignis und ohne YNAB" <| fun () ->
            let f, a, b = fake ()
            let x = Guid.NewGuid()
            assignIdOk f x (assign a 120000L) |> ignore
            let events = BudgetEventsFixture.eventsMentioning [ a; b ]
            forget f
            match assignWithId f x (assign b 30000L) with
            | Ok (Error message) -> Expect.equal message ForeignCommandText "innen abgelehnt"
            | other -> failtest $"Ablehnung erwartet: {other}"
            Expect.equal (BudgetEventsFixture.eventsMentioning [ a; b ]) events "kein Ereignis"
            Expect.equal f.Reads 0 "kein FetchMonth"
            Expect.isEmpty f.Attempts "kein SetAssigned"

        // Bug wie oben: dieselbe Id als Verschieben in die Gegenrichtung lieferte still den Bericht der ersten Richtung.
        testCase "Die Id eines Verschiebens als Verschieben zwischen anderen Kategorie-Seiten gesendet wird abgelehnt, ohne Ereignis und ohne YNAB" <| fun () ->
            let f, a, b = fake ()
            let x = Guid.NewGuid()
            moveOk f { request (CategorySide a) (CategorySide b) 30000L with CommandId = Some x } |> ignore
            let events = BudgetEventsFixture.eventsMentioning [ a; b ]
            forget f
            match run (moveMoney f.Port now (Server.Budgeting.Domain.monthKeyOf now) monthKey { request (CategorySide b) (CategorySide a) 10000L with CommandId = Some x }) with
            | Ok (Error message) -> Expect.equal message ForeignCommandText "innen abgelehnt"
            | other -> failtest $"Ablehnung erwartet: {other}"
            Expect.equal (BudgetEventsFixture.eventsMentioning [ a; b ]) events "kein Ereignis"
            Expect.equal f.Reads 0 "kein FetchMonth"
            Expect.isEmpty f.Attempts "kein SetAssigned"

        testCase "Die Id eines Zuweisens in einem Monat als Zuweisen in einem anderen Monat gesendet wird abgelehnt, ohne Ereignis und ohne YNAB" <| fun () ->
            let f, a, b = fake ()
            let x = Guid.NewGuid()
            assignIdOk f x (assign a 120000L) |> ignore
            let events = BudgetEventsFixture.eventsMentioning [ a; b ]
            forget f
            match run (assignMoney f.Port now (Server.Budgeting.Domain.monthKeyOf now) "2026-12-01" (withId x (assign a 120000L))) with
            | Ok (Error message) -> Expect.equal message ForeignCommandText "innen abgelehnt"
            | other -> failtest $"Ablehnung erwartet: {other}"
            Expect.equal (BudgetEventsFixture.eventsMentioning [ a; b ]) events "kein Ereignis"
            Expect.equal f.Reads 0 "kein FetchMonth"
            Expect.isEmpty f.Attempts "kein SetAssigned"

        testCase "Die Entscheidung trägt die Befehls-Id, ihre Ergebnis-Ereignisse tragen keine" <| fun () ->
            let f, a, b = fake ()
            let x = Guid.NewGuid()
            f.Failures[b] <- networkDown
            // Ein eigener Monat: die Übernahme vor dem Befehl (budgeting-dgrp7) nennt dann genau a und b, und es gibt
            // keine Beobachtung neuer Kategorien in einem schon übernommenen Monat.
            match run (moveMoney f.Port now (Server.Budgeting.Domain.monthKeyOf now) "2033-05-01" { request (CategorySide a) (CategorySide b) 30000L with CommandId = Some x }) with
            | Ok (Ok _) -> ()
            | other -> failtest $"Bericht erwartet: {other}"
            Expect.equal
                (BudgetEventsFixture.eventsMentioning [ a; b ])
                [ "BudgetTakenOverFromYnab", None
                  "MoneyMoved", Some (x.ToString "D")
                  "AssignmentWrittenBackToYnab", None
                  "AssignmentWriteBackFailed", None ]
                "Übernahme und Ergebnisse ohne Id, die Entscheidung mit"

        testCase "Rennt die Id an der Vorabprüfung vorbei, antwortet der Server aus dem Stream und sendet nichts" <| fun () ->
            let f, a, _ = fake ()
            let x = Guid.NewGuid()
            let line : Budgeting.Persistence.PlannedLine =
                { CategoryId = a; CategoryName = "Lebensmittel"; OldAssigned = 100000L; NewAssigned = 90000L }
            // Während des Lesens hält ein zweiter Weg dieselbe Id fest, wie es das Netz der Transaktion abfängt.
            f.OnRead <- fun () ->
                f.OnRead <- ignore
                Budgeting.Persistence.recordDecision (Some x) now monthKey MoneyAssigned [ line ] [] [] |> run |> ignore
            let report = assignIdOk f x (assign a 120000L)
            Expect.isEmpty f.Attempts "kein PATCH"
            Expect.equal (report.Lines |> List.map (fun l -> l.CategoryId, l.NewAssigned)) [ a, eur 90000L ] "die festgehaltene Entscheidung"
    ]

[<Tests>]
let tests =
    testList "Verschieben" [ planTests; roundTripTests; flowTests; originTests; boundaryTests ]

[<Tests>]
let assignTests =
    testList "Zuweisen" [ assignPlanTests; assignFlowTests; assignBoundaryTests; recentTests; commandTests ]
