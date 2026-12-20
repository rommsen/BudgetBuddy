module Tests.TargetsApplyTests

// budgeting-h2zfn: "Targets anwenden". Reine Planung, der YNAB-Client für Zuweisungen (Pfad, Body,
// Fehlerzuordnung), Fehlertexte, die Abläufe Vorschau und Übernehmen gegen In-Memory-SQLite mit einem Fake für
// BBs Monat (`OnlyInBb`), die Grenze im Api und die Verdrahtung der BudgetApi.

open System
open System.Collections.Generic

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Shared.Domain
open Shared.Budgeting
open Server.Budgeting
open Server.Budgeting.CommandHandlers

let private eur (milliunits: int64) : Money =
    { Amount = decimal milliunits / 1000m; Currency = "EUR" }

let private category name (assigned: int64) (under: int64 option) (snoozed: bool) : BudgetCategory =
    { Id = Guid.NewGuid()
      Name = name
      Assigned = eur assigned
      Activity = eur 0L
      Available = eur assigned
      Underfunded = under |> Option.map eur
      Target = None
      Pause = (if snoozed then Some PausedInBb else None)
      Deactivated = None }

let private monthOf (tbb: int64) (cats: BudgetCategory list) : BudgetMonth =
    { Month = "2026-11-01"
      ToBeBudgeted = eur tbb
      MonthOverspent = None; PreviousMonthOverspent = None; MonthOverspentParts = None; PreviousMonthOverspentParts = None; CopiedAt = None
      Groups = [ { Name = "Alltag"; Categories = cats } ] }

let private planOk month =
    match Domain.planTargetApplication month with
    | Ok p -> p
    | Error e -> failtest $"Plan erwartet: {e}"

// ============================================
// Planung (rein)
// ============================================

let private planTests =
    testList "planTargetApplication (h2zfn)" [
        test "Fehlbetrag größer 0 wird aufgenommen, 0 und unbekannt nicht" {
            let a = category "Essen" 0L (Some 50000L) false
            let b = category "Miete" 100000L (Some 0L) false
            let c = category "Sparen" 0L None false
            let p = planOk (monthOf 900000L [ a; b; c ])
            Expect.equal (p.Lines |> List.map (fun l -> l.CategoryName)) [ "Essen" ] "nur Essen"
        }
        test "Neu ist altes Zugewiesen plus Fehlbetrag, auch bei Alt größer 0" {
            let a = category "Essen" 120000L (Some 30500L) false
            let l = (planOk (monthOf 0L [ a ])).Lines.Head
            Expect.equal l.OldAssigned (eur 120000L) "alt"
            Expect.equal l.Underfunded (eur 30500L) "Fehlbetrag"
            Expect.equal l.NewAssigned (eur 150500L) "neu = alt + Fehlbetrag"
        }
        test "Pausiertes Target wird übersprungen, aber ausgewiesen" {
            let a = category "Essen" 0L (Some 10000L) false
            let s = category "Ausflug" 0L (Some 25500L) true
            let p = planOk (monthOf 100000L [ a; s ])
            Expect.equal (p.Lines |> List.map (fun l -> l.CategoryName)) [ "Essen" ] "nicht in den Zeilen"
            Expect.equal (p.Skipped |> List.map (fun l -> l.CategoryName)) [ "Ausflug" ] "separat ausgewiesen"
            Expect.equal p.Total (eur 10000L) "pausierte zählen nicht in die Summe"
        }
        test "Summe und Zu verteilen danach stimmen" {
            let p = planOk (monthOf 100000L [ category "A" 0L (Some 30000L) false; category "B" 5000L (Some 20000L) false ])
            Expect.equal p.Total (eur 50000L) "Summe"
            Expect.equal p.ToBeBudgeted (eur 100000L) "davor"
            Expect.equal p.ToBeBudgetedAfter (eur 50000L) "danach = davor minus Summe"
        }
        test "Zu verteilen danach darf negativ sein" {
            let p = planOk (monthOf 10000L [ category "A" 0L (Some 30000L) false ])
            Expect.equal p.ToBeBudgetedAfter (eur -20000L) "negativ, kein Fehler"
        }
        test "Ein Betrag zwischen den 10 Milliunits wird abgelehnt" {
            let a = category "Essen k" 0L (Some 12345L) false
            match Domain.planTargetApplication (monthOf 0L [ a ]) with
            | Error msg -> Expect.stringContains msg "Essen k" "nennt die Kategorie"
            | Ok _ -> failtest "12345 Milliunits muss abgelehnt werden (YNAB rundet auf 12350)"
        }
        test "Ein Monat ohne Fehlbetrag liefert eine leere Vorschau" {
            let p = planOk (monthOf 5000L [ category "A" 0L (Some 0L) false ])
            Expect.isEmpty p.Lines "keine Zeilen"
            Expect.equal p.ToBeBudgetedAfter (eur 5000L) "unverändert"
        }
        // budgeting-m3x7f: das Feld Targets anwenden der Leiste und die Vorschau rechnen aus einer Quelle.
        test "Die Summe der Leiste ist die Summe der Vorschau, ein pausiertes Target zählt in keiner" {
            let month =
                monthOf 100000L [ category "A" 0L (Some 30000L) false; category "B" 5000L (Some 20000L) false; category "Pause" 0L (Some 70000L) true ]
            Expect.equal (targetApplicationTotal month) (planOk month).Total "gleiche Daten, gleiche Summe"
            Expect.equal (targetApplicationTotal month) (eur 50000L) "ohne das pausierte Target"
        }
        // budgeting-m3x7f: die Vorschau trägt nur die gewählten Zeilen.
        test "chosenLinesIfCurrent gilt für eine Auswahl der frischen Zeilen, nicht für eine fremde oder leere" {
            let a = category "A" 0L (Some 10000L) false
            let b = category "B" 0L (Some 20000L) false
            let fresh = planOk (monthOf 50000L [ a; b ])
            let onlyB = previewWithLines fresh (fresh.Lines |> List.filter (fun l -> l.CategoryId = b.Id))
            Expect.equal (Domain.chosenLinesIfCurrent onlyB fresh |> Option.map (List.map (fun l -> l.CategoryId))) (Some [ b.Id ]) "abgewählte Zeile zählt nicht, nur B wird geschrieben"
            let foreign = planOk (monthOf 50000L [ category "C" 0L (Some 10000L) false ])
            Expect.isNone (Domain.chosenLinesIfCurrent foreign fresh) "Zeile gibt es frisch nicht"
            Expect.isNone (Domain.chosenLinesIfCurrent (previewWithLines fresh []) fresh) "ohne gewählte Zeile"
        }
        test "chosenLinesIfCurrent vergleicht Zeilen und Zu verteilen" {
            let a = category "A" 0L (Some 10000L) false
            let p = planOk (monthOf 50000L [ a ])
            Expect.isSome (Domain.chosenLinesIfCurrent p p) "gleich"
            let moved = planOk (monthOf 50000L [ { a with Assigned = eur 2000L } ])
            Expect.isNone (Domain.chosenLinesIfCurrent p moved) "anderes Zugewiesen"
            let other = planOk (monthOf 49000L [ a ])
            Expect.isNone (Domain.chosenLinesIfCurrent p other) "anderes Zu verteilen"
        }
        // budgeting-kjsht
        test "Das Target der Kategorie steht in der Zeile der Vorschau" {
            let target : Target = { Goal = eur 1600000L; Rhythm = Months 1; Kind = Need; Date = None; NeedsWholeAmount = None; Day = None; CreatedIn = None }
            let p = planOk (monthOf 50000L [ { category "A" 0L (Some 10000L) false with Target = Some target } ])
            Expect.equal p.Lines.Head.Target (Some target) "Target übernommen"
        }
        test "Ein geändertes Target allein löst kein Stand hat sich geändert aus" {
            let a = category "A" 0L (Some 10000L) false
            let before = planOk (monthOf 50000L [ { a with Target = Some { Goal = eur 10000L; Rhythm = Months 1; Kind = Need; Date = None; NeedsWholeAmount = None; Day = None; CreatedIn = None } } ])
            let after = planOk (monthOf 50000L [ { a with Target = Some { Goal = eur 99000L; Rhythm = Weeks 1; Kind = Need; Date = None; NeedsWholeAmount = None; Day = None; CreatedIn = None } } ])
            Expect.notEqual before.Lines.Head.Target after.Lines.Head.Target "Target weicht ab"
            Expect.isSome (Domain.chosenLinesIfCurrent before after) "Vorschau gilt weiter"
        }
    ]

// ============================================
// YNAB-Zuweisung: Pfad, Body, Fehlerzuordnung
// ============================================

let private ynabTests =
    let id1 = Guid.Parse "11111111-1111-1111-1111-111111111111"
    testList "YNAB-Zuweisung (h2zfn)" [
        test "Der PATCH-Body trägt budgeted als JSON-Zahl" {
            // Verhindert, dass der Betrag als String ("12350") gesendet wird: YNAB würde den
            // Body ablehnen oder die Zuweisung stillschweigend nicht setzen.
            let body = Server.YnabClient.buildAssignBody 12350L
            Expect.equal body """{"category":{"budgeted":12350}}""" "exakter Body"
            let parsed = Thoth.Json.Net.Decode.fromString (Thoth.Json.Net.Decode.at [ "category"; "budgeted" ] Thoth.Json.Net.Decode.int64) body
            Expect.equal parsed (Ok 12350L) "als Zahl lesbar"
        }
        test "Der Pfad nutzt den Ersten des Monats und die Kategorie-Id" {
            let url = Server.YnabClient.assignUrl "bud" "2026-11-01" id1
            Expect.stringEnds url "/budgets/bud/months/2026-11-01/categories/11111111-1111-1111-1111-111111111111" "Pfad"
        }
        test "Statuscodes werden zugeordnet" {
            let map status = Server.YnabClient.interpretAssignResponse "2026-11-01" status "x"
            Expect.equal (map 200) (Ok ()) "200"
            Expect.equal (map 429) (Error (YnabError.RateLimitExceeded 60)) "429"
            match map 401 with Error (YnabError.Unauthorized _) -> () | other -> failtest $"401: {other}"
            match map 404 with
            | Error ((YnabError.MonthNotOpen _) as e) -> Expect.equal (ynabErrorText e) "Monat nicht offen" "ADR 0074 Punkt 3"
            | other -> failtest $"404: {other}"
        }
        // infrastructure-vp308: 400 und ein unerwarteter Status hängten YNABs Antwortrumpf an den Grund,
        // der als `AssignmentWriteBackFailed` für immer in `events` stand. Der Marker ist erfunden.
        test "400 und ein unerwarteter Status tragen einen festen Satz ohne Antwortrumpf" {
            let reason status =
                match Server.YnabClient.interpretAssignResponse "2026-11-01" status "{\"error\":\"marker-vp308\"}" with
                | Error e -> ynabErrorText e
                | Ok () -> failtest $"{status}: Fehler erwartet"
            Expect.equal (reason 400) "YNAB hat abgelehnt: Zuweisung ungültig (HTTP 400)" "400"
            Expect.equal (reason 503) "Netzwerkfehler: YNAB antwortet mit HTTP 503" "503"
        }
        // infrastructure-vp308: die Meldung der Ausnahme ging als "Failed to assign category: …" in den Grund.
        test "setAssignedWith reicht Pfad und Body durch und macht aus einer Ausnahme YNAB nicht erreichbar" {
            let mutable seen = "", ""
            let send url body = async { seen <- url, body; return 200, "{}" }
            let r = Server.YnabClient.setAssignedWith send "bud" "2026-11-01" id1 5000L |> Async.RunSynchronously
            Expect.equal r (Ok ()) "ok"
            Expect.equal (snd seen) """{"category":{"budgeted":5000}}""" "Body"
            Expect.stringContains (fst seen) "/months/2026-11-01/categories/" "Pfad"
            let boom _ _ = async { return failwith "marker-vp308" }
            match Server.YnabClient.setAssignedWith boom "bud" "2026-11-01" id1 5000L |> Async.RunSynchronously with
            | Error ((YnabError.NetworkError _) as e) -> Expect.equal (ynabErrorText e) "Netzwerkfehler: YNAB nicht erreichbar" "fester Satz ohne Marker"
            | other -> failtest $"Netzfehler erwartet: {other}"
        }
    ]

// ============================================
// Weg im Api
// ============================================

let private apiTests =
    testList "Fehlertexte (h2zfn)" [
        test "Gründe fehlgeschlagener Zeilen sind lesbar, 429 heißt Rate-Limit" {
            Expect.equal (ynabErrorText (YnabError.RateLimitExceeded 60)) "Rate-Limit (HTTP 429), erneut in 60 Sekunden" "429"
            Expect.stringContains (ynabErrorText (YnabError.Unauthorized "x")) "Token" "401"
            Expect.stringContains (ynabErrorText (YnabError.NetworkError "weg")) "weg" "Netz"
            Expect.stringContains (ynabErrorText (YnabError.InvalidResponse "404")) "404" "404"
        }
    ]

// ============================================
// Abläufe gegen einen Fake für BBs Monat und In-Memory-SQLite
// ============================================

let private monthKey = "2026-11-01"

/// Ein monatliches Target über `target` Milliunits.
let private goalOf (target: int64) : Target =
    { Goal = eur target; Rhythm = Months 1; Kind = Need; Date = None; NeedsWholeAmount = None; Day = None; CreatedIn = None }

/// BBs Monat als Fake (`OnlyInBb`). Kategorien als (Id, Name, Zugewiesen, Ziel, pausiert) in Milliunits. Beim Anlegen
/// bekommt jede Kategorie BBs Regel (ein monatliches Target über das Ziel, gültig seit 2020) und ihr Zugewiesen als
/// gespeicherte Beobachtung im Monats-Stream; pausiert heißt in BB pausiert (`fake`). Zugewiesen im gelieferten Monat
/// ist BBs Faltung, Zu verteilen sinkt mit jeder Zuweisung in BB.
type private FakeMonth(initial: (Guid * string * int64 * int64 * bool) list, tbb0: int64) as this =
    let initialSum = initial |> List.sumBy (fun (_, _, a, _, _) -> a)
    do
        let conn = global.Persistence.getConnection ()
        try
            let monthId =
                match Budgeting.Events.monthIdOf monthKey with
                | Ok id -> id
                | Error message -> failwith message
            let at = DateTime(2026, 10, 1, 8, 0, 0, DateTimeKind.Utc)
            for id, name, assigned, target, _ in initial do
                Budgeting.Persistence.appendOn
                    conn
                    (Budgeting.Events.TargetStream id)
                    [ at, Budgeting.Events.BudgetEvent.TargetSet { Rule = goalOf target; EffectiveFrom = "2020-01" } ]
                |> ignore
                if assigned <> 0L then
                    Budgeting.Persistence.appendOn
                        conn
                        (Budgeting.Events.MonthStream monthId)
                        [ at,
                          Budgeting.Events.BudgetEvent.AssignmentChangeObservedInYnab
                              { Month = monthId; CategoryId = id; CategoryName = name; PreviousAssigned = 0L; Assigned = assigned } ]
                    |> ignore
        finally
            conn.Dispose()
    member val ReadsFailAfterWrite = false with get, set
    /// Zu verteilen weicht nach jeder Zuweisung in BB um diesen Betrag ab (Milliunits).
    member val Drift = 0L with get, set
    member val Reads = 0 with get, set
    /// Die gelesenen Monate in der Reihenfolge des Lesens.
    member val ReadMonths = ResizeArray<string>()
    /// Läuft bei jedem Lesen des Monats, vor der Antwort.
    member val OnRead : unit -> unit = ignore with get, set
    /// BBs Soll je Kategorie aus der Faltung des Monats-Streams.
    member _.AssignedIn (key: string) : Guid -> int64 =
        let fold =
            use conn = global.Persistence.getConnection ()
            match Budgeting.Persistence.loadMonthEventsOn conn key with
            | Ok events -> Assignments.foldMonth events
            | Error message -> failwith message
        Assignments.stateOf fold >> _.Assigned
    member _.Load (key: string) : Async<YnabResult<YnabMonth>> =
        async {
            this.Reads <- this.Reads + 1
            this.ReadMonths.Add key
            this.OnRead ()
            let assigned = this.AssignedIn key
            let sum = initial |> List.sumBy (fun (id, _, _, _, _) -> assigned id)
            let decided = sum <> initialSum
            if this.ReadsFailAfterWrite && decided then
                return Error (YnabError.LocalReadFailed "Lesen scheitert")
            else
                return
                    Ok
                        { Month = key
                          ToBeBudgeted = eur (tbb0 - (sum - initialSum) + (if decided then this.Drift else 0L))
                          Categories =
                            initial
                            |> List.map (fun (id, name, _, target, _) ->
                                { Id = id
                                  Name = name
                                  GroupName = "Alltag"
                                  GroupId = None
                                  Assigned = eur (assigned id)
                                  Activity = eur 0L
                                  Available = eur (assigned id)
                                  Target = Some (goalOf target)
                                  Hidden = false
                                  Deleted = false
                                  Internal = false }) }
        }
    member _.Destination : WriteDestination = OnlyInBb this.Load

/// Frische Ids je Test, damit gemeinsame Tabellen sich nicht in die Quere kommen.
/// Reihenfolge der Zeilen: A (0 auf 50), B (20 auf 70), E (0 auf 10); C ist pausiert, D erfüllt.
let private fake (tbb0: int64) =
    let a, b, c, d, e = Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()
    let f =
        FakeMonth(
            [ a, "Essen", 0L, 50000L, false
              b, "Kleidung", 20000L, 70000L, false
              c, "Ausflug", 0L, 30000L, true
              d, "Miete", 5000L, 5000L, false
              e, "Geschenke", 0L, 10000L, false ],
            tbb0
        )
    // C ist in BB pausiert.
    Budgeting.Persistence.recordPause None (DateTime(2026, 10, 20, 9, 0, 0, DateTimeKind.Utc)) "2026-11-01" c "Ausflug" Domain.PauseKind.Paused
    |> Async.RunSynchronously
    |> ignore
    f, (a, b, c, d, e)

let private now = DateTime(2026, 10, 26, 9, 0, 0, DateTimeKind.Utc)

let private run x = Async.RunSynchronously x

let private previewIn' (f: FakeMonth) =
    previewIn liveLedgerActivityPort global.Persistence.getConnection f.Destination now (Server.Budgeting.Domain.monthKeyOf now) monthKey

let private applyIn' (f: FakeMonth) (shown: TargetPreview) =
    applyIn liveLedgerActivityPort global.Persistence.getConnection f.Destination now (Server.Budgeting.Domain.monthKeyOf now) monthKey shown

let private previewOf (f: FakeMonth) =
    match run (previewIn' f) with
    | Ok p -> p
    | Error e -> failtest $"Vorschau erwartet: {e}"

let private applyOk (f: FakeMonth) (shown: TargetPreview) : ApplyReport =
    match run (applyIn' f shown) with
    | Ok (Applied r) -> r
    | other -> failtest $"Applied erwartet: {other}"

/// Die festgehaltenen Zeilen der Entscheidungen in BB über alle Monate, gelesen wie die Historie. Gespeicherte
/// Beobachtungen (der Startstand des Fakes) zählen nicht.
let private movementRows (ids: Guid list) : int =
    ids
    |> List.sumBy (fun id ->
        match Budgeting.Persistence.loadMovements { CategoryId = Some id; Month = None; Origin = None } |> Async.RunSynchronously with
        | Ok found -> found |> List.filter (fun m -> not (isFromYnab m.Origin)) |> List.length
        | Error message -> failtest message)

let private outcomeOf (report: ApplyReport) (id: Guid) =
    (report.Lines |> List.find (fun l -> l.CategoryId = id)).Outcome

let private flowTests =
    let testCase name body =
        testCase name (fun () ->
            Budgeting.Persistence.initializeBudgetingSchema ()
            body ())

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Targets anwenden: Abläufe (h2zfn)" [

        testCase "Die Vorschau schreibt nichts in die Datenbank" <| fun () ->
            let f, (a, b, c, d, e) = fake 200000L
            let p = previewOf f
            Expect.equal (p.Lines |> List.map (fun l -> l.CategoryId)) [ a; b; e ] "A, B, E; D erfüllt, C pausiert"
            Expect.equal (p.Skipped |> List.map (fun l -> l.CategoryId)) [ c ] "C übersprungen"
            Expect.equal (movementRows [ a; b; c; d; e ]) 0 "keine Bewegung in der Datenbank"

        // Regressionstest budgeting-hbhzf: vorher wies Targets anwenden YNABs `goal_under_funded` zu, gerechnet auf
        // dem eingefrorenen Goal (hier 50 statt BBs 80). Der gelesene Monat trägt weiter das Goal 50.
        testCase "Targets anwenden weist BBs Fehlbetrag zu, auch wenn der gelesene Monat noch das alte Goal zeigt" <| fun () ->
            let a = Guid.NewGuid()
            let f = FakeMonth([ a, "Essen h", 0L, 50000L, false ], 200000L)
            // BBs Regel ist 50, Roman ändert sie in BB auf 80.
            let wanted = { NewGoal = eur 80000L; NewDate = None; NewRhythm = KeepRhythm; NewDay = None; NewNeedsWholeAmount = None }
            match changeTargetIn global.Persistence.getConnection now monthKey monthKey { CategoryId = a; Shown = Some (goalOf 50000L); Wanted = Some wanted; CommandId = None } |> run with
            | Ok (Ok (TargetWritten _)) -> ()
            | other -> failtest $"Target geändert erwartet: {other}"
            let shown = previewOf f
            Expect.equal (shown.Lines |> List.map (fun l -> l.CategoryId, l.Underfunded)) [ a, eur 80000L ] "BBs Fehlbetrag, das Goal im Monat sagt 50"
            let report = applyOk f shown
            Expect.equal (report.Lines |> List.map (fun l -> l.CategoryId, l.NewAssigned)) [ a, eur 80000L ] "zugewiesen wird BBs Fehlbetrag"

        // budgeting-b5n8q: BB lehnt die Planung selbst ab, die Meldung schob die Ablehnung YNAB zu.
        testCase "Lehnt BB die Planung ab, meldet die Vorschau eine Ablehnung durch BB ohne YNAB im Text" <| fun () ->
            let f = FakeMonth([ Guid.NewGuid(), "Essen k", 0L, 12345L, false ], 100000L)
            match run (previewIn' f) with
            | Error ((YnabError.RefusedByBb message) as e) ->
                Expect.stringContains message "Essen k" "nennt die Kategorie"
                Expect.isFalse ((ynabErrorText e).Contains "YNAB") $"Nutzertext ohne YNAB: {ynabErrorText e}"
            | other -> failtest $"RefusedByBb erwartet: {other}"

        testCase "Übernehmen nach einer Zuweisung seit der Vorschau schreibt nichts und liefert die neue Vorschau" <| fun () ->
            let f, (a, b, c, d, e) = fake 200000L
            let shown = previewOf f
            // Roman hat A inzwischen auf einem anderen Gerät selbst zugewiesen.
            let line : Budgeting.Persistence.PlannedLine = { CategoryId = a; CategoryName = "Essen"; OldAssigned = 0L; NewAssigned = 10000L }
            Budgeting.Persistence.recordDecision None now monthKey MoneyAssigned [ line ] [] [] |> run |> ignore
            match run (applyIn' f shown) with
            | Ok (PreviewChanged fresh) ->
                Expect.equal (fresh.Lines.Head.OldAssigned) (eur 10000L) "die frische Vorschau kennt den neuen Stand"
            | other -> failtest $"PreviewChanged erwartet: {other}"
            Expect.equal (movementRows [ a; b; c; d; e ]) 1 "nur die Zuweisung dazwischen"

        // budgeting-m3x7f: abgewählte Zeilen der Vorschau werden nicht geschrieben.
        testCase "Übernehmen mit abgewählter Zeile schreibt und hält nur die gewählten fest" <| fun () ->
            let f, (a, b, c, d, e) = fake 200000L
            let full = previewOf f
            let chosen = previewWithLines full (full.Lines |> List.filter (fun l -> l.CategoryId <> b))
            let report = applyOk f chosen
            Expect.equal
                (report.Lines |> List.map (fun l -> l.CategoryId, l.NewAssigned, l.Outcome))
                [ a, eur 50000L, Written; e, eur 10000L, Written ]
                "Bericht nur für A und E, absolute Zielwerte, geschrieben"
            Expect.equal (movementRows [ b ]) 0 "für B keine Bewegung"
            Expect.equal (movementRows [ a; b; c; d; e ]) 2 "Bewegungen nur für A und E"

        testCase "Zu verteilen danach: stimmt mit der Vorschau überein, sonst ist der Unterschied sichtbar" <| fun () ->
            let f, _ = fake 200000L
            let shown = previewOf f
            let report = applyOk f shown
            Expect.equal report.ActualToBeBudgeted (Some shown.ToBeBudgetedAfter) "gleich"
            let g, _ = fake 200000L
            g.Drift <- 5000L
            let shownG = previewOf g
            let reportG = applyOk g shownG
            Expect.notEqual reportG.ActualToBeBudgeted (Some shownG.ToBeBudgetedAfter) "weicht ab"
            let h, _ = fake 200000L
            h.ReadsFailAfterWrite <- true
            Expect.isNone (applyOk h (previewOf h)).ActualToBeBudgeted "erneutes Lesen scheitert: unbekannt"

        testCase "Ein negatives Zu verteilen danach sperrt Übernehmen nicht" <| fun () ->
            let f, _ = fake 10000L
            let shown = previewOf f
            Expect.isTrue (shown.ToBeBudgetedAfter.Amount < 0m) "Vorschau ist negativ"
            let report = applyOk f shown
            Expect.equal (writtenCount report) 3 "trotzdem angewendet"
            Expect.isTrue ((Option.get report.ActualToBeBudgeted).Amount < 0m) "BB liest negativ"

        testCase "Zwei gleichzeitige Anwendungen für denselben Monat laufen nicht ineinander" <| fun () ->
            let f, (a, b, c, d, e) = fake 200000L
            let shown = previewOf f
            let results =
                [ applyIn' f shown; applyIn' f shown ]
                |> Async.Parallel
                |> run
            let applied = results |> Array.filter (function Ok (Applied _) -> true | _ -> false)
            let changed = results |> Array.filter (function Ok (PreviewChanged _) -> true | _ -> false)
            Expect.equal applied.Length 1 "eine Anwendung läuft"
            Expect.equal changed.Length 1 "die andere sieht ihre Vorschau als überholt"
            Expect.equal (movementRows [ a; b; c; d; e ]) 3 "jede Kategorie genau einmal"
    ]

let private loadedOk (applicationId: Guid) =
    match Budgeting.Persistence.loadApplication applicationId |> run with
    | Ok states -> states
    | Error e -> failtest $"Zeilen erwartet: {e}"

let private persistenceTests =
    let testCase name body =
        testCase name (fun () ->
            Budgeting.Persistence.initializeBudgetingSchema ()
            body ())

    let movement () : Budgeting.Persistence.Movement =
        { Id = Guid.NewGuid()
          ApplicationId = Guid.NewGuid()
          OccurredAt = now
          Origin = TargetsApplied
          Month = monthKey
          CategoryId = Guid.NewGuid()
          CategoryName = "Essen"
          OldAssigned = 0L
          NewAssigned = 50000L }

    let record (m: Budgeting.Persistence.Movement) =
        match BudgetEventsFixture.recordGroups [ m ] with
        | [ stored ] -> stored
        | other -> failtest $"eine Zeile erwartet, kamen {List.length other}"

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Budget-Bewegungen: Persistenz (h2zfn)" [
        testCase "Eine Bewegung trägt Zeitpunkt, Herkunft, Monat, Kategorie, altes und neues Zugewiesen" <| fun () ->
            let m = movement ()
            let stored = record m
            let loaded = loadedOk stored.ApplicationId
            Expect.equal
                (loaded |> List.map (fun s -> s.Movement))
                [ { m with Id = stored.Id; ApplicationId = stored.ApplicationId } ]
                "unverändert gelesen, Ids vom Schreiben"
            Expect.equal loaded.Head.Latest None "noch kein Ergebnis"

        // budgeting-hyn77: jedes gespeicherte Ergebnis ist ein eigenes Ereignis im Monats-Stream.
        testCase "Ergebnisse werden nur angehängt, das jüngste ist der Stand" <| fun () ->
            let m = record (movement ())
            BudgetEventsFixture.recordResult m now (Failed "boom")
            BudgetEventsFixture.recordResult m now Written
            let state = loadedOk m.ApplicationId |> List.head
            Expect.equal state.Latest (Some Written) "jüngstes Ergebnis"
            use conn = global.Persistence.getConnection ()
            let rows =
                Dapper.SqlMapper.ExecuteScalar<int>(
                    conn,
                    "SELECT COUNT(*) FROM events WHERE context = 'budgeting' AND stream_id = 'budgeting:month:2026-11' \
                     AND event_type IN ('AssignmentWriteBackFailed', 'AssignmentWrittenBackToYnab') AND payload LIKE @id",
                    {| id = $"%%{m.ApplicationId}%%" |})
            Expect.equal rows 2 "beide Ergebnisse bleiben stehen"

        // budgeting-my8p8: zurückgezogen las sich als "in YNAB geändert", obwohl YNAB die Zeile nie berührt hatte.
        testCase "Der Grund eines Fehlschlags bleibt erhalten, ersetzt liest sich als in YNAB geändert, zurückgezogen als in BB zurückgezogen" <| fun () ->
            // Gespeicherte Ergebnisse aus der Zeit mit YNAB.
            let m1, m2, m3 = record (movement ()), record (movement ()), record (movement ())
            BudgetEventsFixture.recordResult m1 now (Failed "Rate-Limit")
            BudgetEventsFixture.recordResult m2 now ChangedInYnab
            BudgetEventsFixture.recordResult m3 now WithdrawnInBb
            Expect.equal (loadedOk m1.ApplicationId |> List.head).Latest (Some (Failed "Rate-Limit")) "Grund"
            Expect.equal (loadedOk m2.ApplicationId |> List.head).Latest (Some ChangedInYnab) "in YNAB geändert"
            Expect.equal (loadedOk m3.ApplicationId |> List.head).Latest (Some WithdrawnInBb) "zurückgezogen"
    ]

// budgeting-et7z8: im letzten Monat kein Targets anwenden. Der Fake zählt jedes Lesen des Monats, die Ablehnung
// muss also davor fallen.
let private lastMonthTests =
    let testCase name body =
        testCase name (fun () ->
            Budgeting.Persistence.initializeBudgetingSchema ()
            body ())
    let today = DateOnly(2026, 11, 1)
    let previewVia (f: FakeMonth) key =
        Server.Api.previewTargetsWith f.Destination today now key |> run
    let applyVia (f: FakeMonth) key shown =
        Server.Api.applyTargetsWith f.Destination today now key shown |> run
    testList "Targets anwenden in vergangenen Monaten (ADR 0074)" [
        testCase "Die Vorschau lehnt einen vergangenen Monat ab, ohne den Monat zu lesen" <| fun () ->
            let f, _ = fake 500000L
            match previewVia f "2026-10-01" with
            | Error msg -> Expect.stringContains msg "vergangenen Monaten" "Grund"
            | Ok _ -> failtest "Fehler erwartet"
            Expect.isEmpty f.ReadMonths "kein Lesen"

        testCase "Übernehmen lehnt einen vergangenen Monat ab, liest und schreibt nichts" <| fun () ->
            let f, (a, b, c, d, e) = fake 500000L
            let shown = previewOf f
            f.ReadMonths.Clear()
            match applyVia f "2026-10-01" shown with
            | Error msg -> Expect.stringContains msg "vergangenen Monaten" "Grund"
            | Ok _ -> failtest "Fehler erwartet"
            Expect.isEmpty f.ReadMonths "kein Lesen"
            Expect.equal (movementRows [ a; b; c; d; e ]) 0 "kein Schreiben"

        testCase "Die Vorschau für einen künftigen Monat liest genau diesen Monat" <| fun () ->
            let f, _ = fake 500000L
            Expect.isOk (previewVia f "2026-12-01") "Vorschau"
            Expect.equal (List.ofSeq f.ReadMonths) [ "2026-12-01" ] "Monat"

        testCase "Übernehmen für diesen Monat schreibt in den laufenden Monat" <| fun () ->
            let f, _ = fake 500000L
            let shown =
                match previewVia f "2026-11-01" with
                | Ok p -> p
                | Error e -> failtest e
            match applyVia f "2026-11-01" shown with
            | Ok (Applied report) ->
                Expect.equal report.Month "2026-11-01" "Monat"
                let states = loadedOk (Guid.Parse report.ApplicationId)
                Expect.isNonEmpty states "Bewegungen festgehalten"
                for state in states do
                    Expect.equal state.Movement.OccurredAt now "Zeitstempel ist die Uhr, nicht der Kalendertag"
            | other -> failtest $"Applied erwartet: {other}"
    ]

// Die Verdrahtung der BudgetApi: der Monat der Befehle (`destinationOf`) und die Uhr sind die einzigen Stellen, an
// denen `budgetApi` etwas anderes tut als `budgetApiWith`.
let private wiringTests =
    let testCase name body =
        testCase name (fun () ->
            Budgeting.Persistence.initializeBudgetingSchema ()
            body ())
    let berlin = TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin"
    // In Berlin schon der 1. Dezember, in UTC noch der 30. November.
    let lateUtc = DateTime(2026, 11, 30, 23, 30, 0, DateTimeKind.Utc)
    let apiFor (f: FakeMonth) =
        let days = ResizeArray<DateOnly>()
        let destinationOf day =
            days.Add day
            f.Destination
        Server.Api.budgetApiWith destinationOf (fun () -> lateUtc) berlin, days
    // Geteilt: die In-Memory-DB und das Server-Log (`budgetApiWith` schreibt je Lesen eine Zeile `Budget-Ladezeit:`,
    // die `BudgetReadTimingTests` über `Console.SetError` zählt, budgeting-j0n8b). Nacheinander in dieser Gruppe,
    // parallel zum Rest (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Verdrahtung der BudgetApi" [
        // Bug B1 am Endpunkt: siehe "Kurz nach Mitternacht" in BudgetingTests.
        testCase "Der Rahmen nennt den Berliner Monat, auch wenn UTC noch im alten liegt" <| fun () ->
            let f, _ = fake 500000L
            let api, _ = apiFor f
            match api.getBudgetFrame () |> run with
            | Ok frame ->
                Expect.equal frame.CurrentMonth "2026-12-01" "Dezember"
                Expect.contains frame.Months "2026-12-01" "der laufende Monat ist offen"
            | Error e -> failtest e

        testCase "Der November ist in Berlin schon vergangen, Targets anwenden lehnt ihn ab" <| fun () ->
            let f, _ = fake 500000L
            let api, _ = apiFor f
            match api.previewTargets "2026-11-01" |> run with
            | Error msg -> Expect.stringContains msg "vergangenen Monaten" "Grund"
            | Ok _ -> failtest "Fehler erwartet"
            Expect.isEmpty f.ReadMonths "kein Lesen"

        testCase "Übernehmen schreibt in den übergebenen Monat und stempelt mit der Uhr" <| fun () ->
            let f, _ = fake 500000L
            let api, _ = apiFor f
            let shown =
                match api.previewTargets "2026-12-01" |> run with
                | Ok p -> p
                | Error e -> failtest e
            match api.applyTargets "2026-12-01" shown |> run with
            | Ok (Applied report) ->
                Expect.equal report.Month "2026-12-01" "Monat"
                for state in loadedOk (Guid.Parse report.ApplicationId) do
                    Expect.equal state.Movement.OccurredAt lateUtc "Uhr"
            | other -> failtest $"Applied erwartet: {other}"

        testCase "Jeder Befehl baut den Monat der Befehle für den Berliner Tag" <| fun () ->
            let f, _ = fake 500000L
            let shown = previewOf f
            let move : MoveRequest = { Source = ToBeBudgetedSide; Target = CategorySide (Guid.NewGuid()); Amount = eur 1000L; CommandId = None }
            let calls : (string * (Shared.Api.BudgetApi -> unit)) list =
                [ "previewTargets", fun api -> api.previewTargets "2026-12-01" |> run |> ignore
                  "applyTargets", fun api -> api.applyTargets "2026-12-01" shown |> run |> ignore
                  "moveMoney", fun api -> api.moveMoney "2026-12-01" move |> run |> ignore
                  "assignMoney", fun api ->
                    api.assignMoney "2026-12-01" { CategoryId = Guid.NewGuid(); Assigned = eur 1000L; CommandId = None } |> run |> ignore
                  "assignMany", fun api ->
                    api.assignMany "2026-12-01" { Direction = FromToBeBudgeted; Lines = [ { CategoryId = Guid.NewGuid(); Amount = eur 1000L } ]; CommandId = None } |> run |> ignore
                  "setTargetPause", fun api ->
                    api.setTargetPause "2026-12-01" { CategoryId = Guid.NewGuid(); Intent = Shared.Budgeting.PauseTarget; CommandId = None } |> run |> ignore ]
            for name, call in calls do
                let api, days = apiFor f
                call api
                Expect.equal (List.ofSeq days) [ DateOnly(2026, 12, 1) ] name

        // Der Live-Anschluss von `assignMoney`: der Weg endet vor jedem Schreiben, weil 2098 außerhalb von BBs Fenster
        // liegt (budgeting-wjcqg).
        testCase "Der Live-Anschluss lehnt Zuweisen außerhalb von BBs Fenster ab" <| fun () ->
            let api = Server.Api.budgetApi berlin
            let result = api.assignMoney "2098-03-01" { CategoryId = Guid.NewGuid(); Assigned = eur 1000L; CommandId = None } |> run
            Expect.equal result (Error "Monat nicht offen") "BBs Fenster"
    ]


// budgeting-qm5x9, ADR 0084 Punkt 8: Übernehmen mit Befehls-Id in der gezeigten Vorschau.
let private commandTests =
    let testCase name body =
        testCase name (fun () ->
            Budgeting.Persistence.initializeBudgetingSchema ()
            body ())

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Targets anwenden: Befehls-Id" [
        testCase "GIVEN ein Übernehmen mit Id ist festgehalten WHEN es mit derselben Id wiederkommt THEN liest der Server den Monat nicht, schreibt nichts und antwortet mit denselben Zeilen ohne Zu verteilen" <| fun () ->
            let f, (a, b, c, d, e) = fake 200000L
            let shown = { previewOf f with CommandId = Some (Guid.NewGuid()) }
            let first = applyOk f shown
            let ids = [ a; b; c; d; e ]
            let events = BudgetEventsFixture.eventsMentioning ids
            f.Reads <- 0
            let again = applyOk f shown
            Expect.equal (BudgetEventsFixture.eventsMentioning ids) events "kein Ereignis"
            Expect.equal f.Reads 0 "kein Lesen"
            Expect.equal again.ApplicationId first.ApplicationId "dieselbe Anwendung"
            Expect.equal again.Lines first.Lines "dieselben Zeilen"
            Expect.isNone again.ActualToBeBudgeted "Zu verteilen nicht neu gelesen"

        testCase "Die Id eines Zuweisens als Übernehmen gesendet wird abgelehnt, ohne Lesen und ohne Ereignis" <| fun () ->
            let f, (a, b, c, d, e) = fake 200000L
            let x = Guid.NewGuid()
            let line : Budgeting.Persistence.PlannedLine =
                { CategoryId = a; CategoryName = "Essen"; OldAssigned = 0L; NewAssigned = 10000L }
            // Die Vorschau vor dem Zuweisen, sie zeigt den Stand davor.
            let shown = { previewOf f with CommandId = Some x }
            Budgeting.Persistence.recordDecision (Some x) now monthKey MoneyAssigned [ line ] [] [] |> run |> ignore
            let ids = [ a; b; c; d; e ]
            let events = BudgetEventsFixture.eventsMentioning ids
            f.Reads <- 0
            Expect.equal (run (applyIn' f shown)) (Error (YnabError.RefusedByBb ForeignCommandText)) "außen abgelehnt"
            Expect.equal f.Reads 0 "kein Lesen"
            Expect.equal (BudgetEventsFixture.eventsMentioning ids) events "kein Ereignis"

        testCase "Rennt die Id an der Vorabprüfung vorbei, antwortet Übernehmen aus dem Stream und hält nichts fest" <| fun () ->
            let f, (a, _, _, _, _) = fake 200000L
            let x = Guid.NewGuid()
            let shown = { previewOf f with CommandId = Some x }
            // Eine Kategorie außerhalb der Vorschau: die Planung bleibt dieselbe.
            let elsewhere = Guid.NewGuid()
            let line : Budgeting.Persistence.PlannedLine =
                { CategoryId = elsewhere; CategoryName = "Anderswo"; OldAssigned = 0L; NewAssigned = 50000L }
            // Während des Lesens hält ein zweiter Weg dieselbe Id fest, wie es das Netz der Transaktion abfängt.
            f.OnRead <- fun () ->
                f.OnRead <- ignore
                Budgeting.Persistence.recordDecision (Some x) now monthKey TargetsApplied [ line ] [] [] |> run |> ignore
            let report = applyOk f shown
            Expect.equal (report.Lines |> List.map (fun l -> l.CategoryId, l.NewAssigned)) [ elsewhere, eur 50000L ] "die festgehaltene Entscheidung"
            Expect.isNone report.ActualToBeBudgeted "Zu verteilen nicht neu gelesen"

        // Die Anschlussstelle: `Api.applyTargetsWith` prüft die Befehls-Id über `validateTargetsApply`.
        testCase "Übernehmen über die API mit leerer Befehls-Id wird abgelehnt, ohne den Monat zu lesen" <| fun () ->
            let f, _ = fake 200000L
            let shown = { previewOf f with CommandId = Some Guid.Empty }
            f.Reads <- 0
            let result =
                Server.Api.applyTargetsWith f.Destination (DateOnly(2026, 11, 1)) now monthKey shown
                |> run
            Expect.equal result (Error Server.Validation.EmptyCommandIdText) "Grund"
            Expect.equal f.Reads 0 "kein Lesen"
    ]

[<Tests>]
let tests =
    testList "Targets anwenden (budgeting-h2zfn)" [ planTests; ynabTests; apiTests; flowTests; persistenceTests; lastMonthTests; wiringTests; commandTests ]
