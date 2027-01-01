module Tests.TargetPauseTests

// budgeting-t6p8z, ADR 0073, ADR 0079: Target pausieren und Pause aufheben. Reine Regeln, die Abläufe
// gegen In-Memory-SQLite mit einem Fake für BBs Monat, die Grenze und die Historie.

open System
open System.Collections.Generic

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Shared.Domain
open Shared.Budgeting
open Server.Budgeting
open Server.Budgeting.CommandHandlers

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

let private target : Target = { Goal = eur 100m; Rhythm = Months 1; Kind = Need; Date = None; NeedsWholeAmount = None; Day = None; CreatedIn = None }

let private run x = Async.RunSynchronously x

// ============================================
// Reine Regeln
// ============================================

let private ynabCategory (id: Guid) (name: string) : YnabMonthCategory =
    { Id = id
      Name = name
      GroupName = "Alltag"
      GroupId = None
      Assigned = eur 0m
      Activity = eur 0m
      Available = eur 0m
      Target = Some target
      Hidden = false
      Deleted = false
      Internal = false }

let private pauseOf (month: BudgetMonth) (id: Guid) : PauseSource option =
    (month.Groups |> List.collect (fun g -> g.Categories) |> List.find (fun c -> c.Id = id)).Pause

let private budgetCategory (available: decimal) (under: decimal option) (pause: PauseSource option) : BudgetCategory =
    { Id = Guid.NewGuid()
      Name = "Ausflug"
      Assigned = eur 0m
      Activity = eur 0m
      Available = eur available
      Underfunded = under |> Option.map eur
      Target = Some target
      Pause = pause
      Deactivated = None }

let private pauseEvent (id: Guid) : HistoryPause =
    { UserName = None; EventId = id
      OccurredAt = DateTime(2026, 11, 4, 9, 0, 0, DateTimeKind.Utc)
      Month = "2026-11-01"
      CategoryId = Guid.NewGuid()
      CategoryName = "Ausflug" }

let private domainTests =
    testList "Pause: reine Regeln" [
        test "toBudgetMonth zeigt die BB-Pause einer Kategorie mit Target" {
            let paused, none = Guid.NewGuid(), Guid.NewGuid()
            let raw : YnabMonth =
                { Month = "2026-11-01"
                  ToBeBudgeted = eur 0m
                  Categories = [ ynabCategory paused "pausiert"; ynabCategory none "keine" ] }
            let month = BudgetEventsFixture.toBudgetMonthOfYnab (Set.ofList [ paused ]) raw
            Expect.equal (pauseOf month paused) (Some PausedInBb) "in BB"
            Expect.equal (pauseOf month none) None "keine"
        }
        test "Eine BB-Pause für eine Kategorie, die im Monat fehlt, ändert nichts" {
            let raw : YnabMonth =
                { Month = "2026-11-01"; ToBeBudgeted = eur 0m; Categories = [ ynabCategory (Guid.NewGuid()) "da" ] }
            Expect.equal (BudgetEventsFixture.toBudgetMonthOfYnab (Set.ofList [ Guid.NewGuid() ]) raw) (BudgetEventsFixture.toBudgetMonthOfYnab Set.empty raw) "gleich"
        }
        test "Bei einer Pause zählt der Fehlbetrag in Fehlt und Frei nicht" {
            let c = budgetCategory 10m (Some 50m) (Some PausedInBb)
            Expect.equal (missingAmount c) None "Fehlt"
            Expect.equal (freeAmount c) (eur 10m) "Frei"
            let open' = budgetCategory 10m (Some 50m) None
            Expect.equal (missingAmount open') (Some (eur 50m)) "ohne Pause zählt er"
            Expect.equal (freeAmount open') (eur -40m) "ohne Pause sperrt er"
        }
        test "Bei einer Pause bleibt negatives Verfügbar in Fehlt" {
            Expect.equal (missingAmount (budgetCategory -5m (Some 50m) (Some PausedInBb))) (Some (eur 5m)) "pausiert"
        }
        test "Targets anwenden überspringt eine in BB pausierte Kategorie mit Fehlbetrag" {
            let paused = budgetCategory 0m (Some 50m) (Some PausedInBb)
            let open' = { budgetCategory 0m (Some 20m) None with Id = Guid.NewGuid(); Name = "Essen" }
            let month = { Month = "2026-11-01"; ToBeBudgeted = eur 500m; MonthOverspent = None; PreviousMonthOverspent = None; MonthOverspentParts = None; PreviousMonthOverspentParts = None; OpenExpectedIncome = None; CopiedAt = None; Groups = [ { Name = "Alltag"; Categories = [ paused; open' ] } ] }
            match Domain.planTargetApplication month with
            | Ok preview ->
                Expect.equal (preview.Lines |> List.map (fun l -> l.CategoryId)) [ open'.Id ] "nicht in den Zeilen"
                Expect.equal (preview.Skipped |> List.map (fun l -> l.CategoryId)) [ paused.Id ] "übersprungen"
            | Error e -> failtest e
        }
        // budgeting-h7q4v (H1): die Pause trug den Stand "geschrieben", obwohl sie nie nach YNAB geht.
        test "Eine Pause steht in der Historie mit Text, ohne Betrag und ohne Stand" {
            let id = Guid.NewGuid()
            let paused = historyEntryLine (TargetPaused (pauseEvent id))
            Expect.equal (paused.EntryId, paused.Text, paused.Change, paused.Status) (id, "Target pausiert", None, None) "pausiert"
            let lifted = historyEntryLine (PauseLifted (pauseEvent id))
            Expect.equal (lifted.Text, lifted.Change, lifted.Status) ("Pause aufgehoben", None, None) "aufgehoben"
        }
        test "Ein unbekannter Text der Art wird gemeldet" {
            Expect.isError (Budgeting.EventMigration.pauseKindOfText "Irgendwas") "kein Standard"
            for kind in [ Domain.PauseKind.Paused; Domain.PauseKind.PauseLifted ] do
                Expect.equal (Budgeting.EventMigration.pauseKindOfText (Budgeting.EventMigration.pauseKindText kind)) (Ok kind) $"{kind}"
        }
        // budgeting-r3wq8: ein Name je Ereignis. Geschrieben wird "Aufgehoben", der Altwert "Fortgesetzt" aus
        // lokalen Dev-Datenbanken wird weiter als Aufheben gelesen.
        test "Der Altwert Fortgesetzt wird weiter als Aufheben gelesen" {
            Expect.equal (Budgeting.EventMigration.pauseKindOfText "Fortgesetzt") (Ok Domain.PauseKind.PauseLifted) "Altwert"
        }
        // budgeting-r3wq8: eine BB-Pause ohne Target wirkt nicht und wird nicht gemeldet.
        test "toBudgetMonth meldet eine BB-Pause ohne Target nicht" {
            let k = Guid.NewGuid()
            let raw : YnabMonth =
                { Month = "2026-11-01"
                  ToBeBudgeted = eur 0m
                  Categories = [ { ynabCategory k "ohne Target" with Target = None } ] }
            Expect.equal (pauseOf (BudgetEventsFixture.toBudgetMonthOfYnab (Set.ofList [ k ]) raw) k) None "keine Pause"
        }
    ]

// ============================================
// Abläufe gegen einen Fake für BBs Monat und In-Memory-SQLite
// ============================================

/// BBs Monat als Fake (`OnlyInBb`): liefert den Monat aus der Liste und zählt jedes Lesen. Kategorien als (Id, Name,
/// Fehlbetrag in Euro, mit Target, ausgeblendet). Eine Kategorie mit Target bekommt BBs Regel im Target-Stream, gültig
/// seit 2020 (BB liest Targets nur aus seinem Stream).
type private FakeMonth(categories: (Guid * string * decimal * bool * bool) list) =
    do
        let conn = global.Persistence.getConnection ()
        try
            for id, _, _, hasTarget, _ in categories do
                if hasTarget then
                    Budgeting.Persistence.appendOn
                        conn
                        (Budgeting.Events.TargetStream id)
                        [ romanAt (DateTime(2026, 10, 1, 8, 0, 0, DateTimeKind.Utc)), Budgeting.Events.BudgetEvent.TargetSet { Rule = target; EffectiveFrom = "2020-01" } ]
                    |> ignore
        finally
            conn.Dispose()
    member val Reads = 0 with get, set
    /// Läuft bei jedem Lesen des Monats, vor der Antwort.
    member val OnRead : unit -> unit = ignore with get, set
    member _.Raw (monthKey: string) : YnabMonth =
        { Month = monthKey
          ToBeBudgeted = eur 1000m
          Categories =
            categories
            |> List.map (fun (id, name, _, hasTarget, hidden) ->
                { ynabCategory id name with
                    Target = (if hasTarget then Some target else None)
                    Hidden = hidden }) }
    member this.Load (monthKey: string) : Async<YnabResult<YnabMonth>> =
        async {
            this.Reads <- this.Reads + 1
            this.OnRead ()
            return Ok (this.Raw monthKey)
        }
    member this.Destination : WriteDestination = OnlyInBb this.Load

let private current = "2026-11-01"
let private now = DateTime(2026, 11, 4, 9, 0, 0, DateTimeKind.Utc)

/// Eine Kategorie mit Target und Fehlbetrag 50 €, frische Id je Test.
let private fakeWith () =
    let k = Guid.NewGuid()
    FakeMonth([ k, "Ausflug", 50m, true, false ]), k

let private pause (f: FakeMonth) (month: string) (id: Guid) (intent: PauseIntent) =
    setTargetPauseIn global.Persistence.getConnection Budgeting.Persistence.loadPausedCategories f.Destination (romanAt now) current month { CategoryId = id; Intent = intent; CommandId = None } |> run

let private pauseOk f month id intent : PauseSource option =
    match pause f month id intent with
    | Ok (Ok result) -> result
    | other -> failtest $"Ok erwartet: {other}"

/// Die Pause-Ereignisse der Kategorie aus `events` (budgeting-hyn77): Monat "YYYY-MM-01" und die Art als
/// deutscher Text, in der Reihenfolge des Festhaltens.
let private eventRows (id: Guid) : (string * string) list =
    use conn = global.Persistence.getConnection ()
    match Budgeting.Persistence.loadBudgetEventsOn conn Budgeting.Persistence.WholeContext with
    | Error message -> failtest message
    | Ok events ->
        events
        |> List.sortBy (fun e -> e.OccurredAt, e.StreamVersion)
        |> List.choose (fun e ->
            match e.Event with
            | Budgeting.Events.BudgetEvent.TargetPaused p when p.CategoryId = id ->
                Some (Budgeting.Events.monthKeyOfId p.Month, Budgeting.EventMigration.pauseKindText Domain.PauseKind.Paused)
            | Budgeting.Events.BudgetEvent.TargetPauseLifted p when p.CategoryId = id ->
                Some (Budgeting.Events.monthKeyOfId p.Month, Budgeting.EventMigration.pauseKindText Domain.PauseKind.PauseLifted)
            | _ -> None)

/// Ohne Anker liest die Seite einen Monat aus dem gespeicherten Stand (`QueryHandlers.budgetMonthWithoutYnab`).
let private noChain : QueryHandlers.RunningChainSource =
    { Port =
        { LoadAnchor = fun () -> async { return Ok None }
          LoadTotals = fun _ _ _ _ -> async { return failwith "ohne Anker keine Summen" }
          LoadBbMonths = fun _ _ -> async { return failwith "ohne Anker keine Kette" }
          LoadUncategorizedCounts = fun _ -> async { return failwith "ohne Anker keine Kette" } }
      CurrentMonth = current }

/// Ein leeres Kassenbuch: keine Ausgaben, keine erste Buchung.
let private noLedger : LedgerActivityPort =
    { LoadMonthlyActivity = fun _ _ -> async { return Map.empty }
      LoadFirstEntryDate = fun () -> async { return None } }

/// Hält den Monat des Fakes als gespeicherten Stand auf der Datenbank hinter `connect` fest.
let private holdStand (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection) (raw: YnabMonth) : unit =
    use conn = connect ()
    if conn.State <> Data.ConnectionState.Open then conn.Open()
    use tx = conn.BeginTransaction()
    Budgeting.Persistence.writeYnabMonthSnapshotOn conn tx { Raw = raw; FetchedAt = now; Validity = Domain.SnapshotValidity.Current }
    tx.Commit()

/// Lesen wie die Seite: die Monate sind fest und mit anderen Tests geteilt, deshalb hält jeder Aufruf erst den Monat
/// des Fakes als Stand fest und liest dann.
let private monthOk (f: FakeMonth) (month: string) : BudgetMonth =
    holdStand global.Persistence.getConnection (f.Raw month)
    match QueryHandlers.budgetMonthWithoutYnab noChain noLedger global.Persistence.getConnection month |> run with
    | Ok m -> m
    | Error e -> failtest $"Monat erwartet: {e}"

let private categoryIn (month: BudgetMonth) (id: Guid) : BudgetCategory =
    month.Groups |> List.collect (fun g -> g.Categories) |> List.find (fun c -> c.Id = id)

let private flowTests =
    let testCase name body =
        testCase name (fun () ->
            Budgeting.Persistence.initializeBudgetingSchema ()
            body ())

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Pause: Abläufe" [
        testCase "GIVEN Target im laufenden Monat WHEN pausieren THEN ein Ereignis, der Monat zeigt die BB-Pause" <| fun () ->
            let f, k = fakeWith ()
            Expect.equal (pauseOk f current k PauseTarget) (Some PausedInBb) "Ergebnis"
            Expect.equal (eventRows k) [ current, "Pausiert" ] "ein Ereignis"
            let shown = categoryIn (monthOk f current) k
            Expect.equal shown.Pause (Some PausedInBb) "getBudgetMonth"
            Expect.equal (missingAmount shown) None "Fehlt ohne Fehlbetrag"

        testCase "GIVEN BB-Pause im Monat M WHEN der Folgemonat gelesen wird THEN gilt sie dort nicht" <| fun () ->
            let f, k = fakeWith ()
            pauseOk f current k PauseTarget |> ignore
            Expect.equal (categoryIn (monthOk f "2026-12-01") k).Pause None "endet mit dem Monat"

        testCase "Doppeltes Pausieren und Aufheben ohne BB-Pause schreiben keine Zeile" <| fun () ->
            let f, k = fakeWith ()
            Expect.equal (pauseOk f current k LiftPause) None "Aufheben ohne Pause"
            Expect.isEmpty (eventRows k) "keine Zeile beim Aufheben"
            pauseOk f current k PauseTarget |> ignore
            Expect.equal (pauseOk f current k PauseTarget) (Some PausedInBb) "noch einmal pausiert"
            Expect.equal (eventRows k |> List.length) 1 "keine zweite Zeile"

        testCase "Im vergangenen Monat abgelehnt, ohne den Monat zu lesen" <| fun () ->
            let f, k = fakeWith ()
            match pause f "2026-10-01" k PauseTarget with
            | Ok (Error message) -> Expect.equal message PausePastMonthText "Grund"
            | other -> failtest $"Ablehnung erwartet: {other}"
            Expect.isEmpty (eventRows k) "keine Zeile"
            Expect.equal f.Reads 0 "nicht gelesen"

        testCase "Ein künftiger Monat im Fenster wird wie der laufende pausiert" <| fun () ->
            let f, k = fakeWith ()
            Expect.equal (pauseOk f "2027-01-01" k PauseTarget) (Some PausedInBb) "Ergebnis"
            Expect.equal (eventRows k) [ "2027-01-01", "Pausiert" ] "Ereignis im künftigen Monat"

        testCase "Ohne Target, ausgeblendet oder unbekannt: Fehler mit Grund, keine Zeile" <| fun () ->
            let noTarget, hidden, unknown = Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()
            let f = FakeMonth([ noTarget, "Ohne Ziel", 0m, false, false; hidden, "Versteckt", 50m, true, true ])
            let reason id =
                match pause f current id PauseTarget with
                | Ok (Error message) -> message
                | other -> failtest $"Ablehnung erwartet: {other}"
            Expect.equal (reason noTarget) "Ohne Ziel hat kein Target. Pausieren geht nur mit Target." "ohne Target"
            Expect.equal (reason hidden) Domain.CategoryNotVisibleText "ausgeblendet"
            Expect.equal (reason unknown) Domain.CategoryNotVisibleText "unbekannt"
            for id in [ noTarget; hidden; unknown ] do
                Expect.isEmpty (eventRows id) "keine Zeile"

        testCase "Eine Pause zwischen Vorschau und Übernehmen ergibt PreviewChanged, die neue Vorschau überspringt K" <| fun () ->
            let f, k = fakeWith ()
            let shown =
                match previewIn liveLedgerActivityPort global.Persistence.getConnection f.Destination current |> run with
                | Ok p -> p
                | Error e -> failtest $"{e}"
            Expect.equal (shown.Lines |> List.map (fun l -> l.CategoryId)) [ k ] "K in den Zeilen"
            pauseOk f current k PauseTarget |> ignore
            match applyIn liveLedgerActivityPort global.Persistence.getConnection f.Destination (romanAt now) current shown |> run with
            | Ok (PreviewChanged fresh) ->
                Expect.isEmpty fresh.Lines "nichts anzuwenden"
                Expect.equal (fresh.Skipped |> List.map (fun l -> l.CategoryId)) [ k ] "K übersprungen"
            | other -> failtest $"PreviewChanged erwartet: {other}"

        // budgeting-z3we7: intakte Gegenseite zum Fall oben. Pausieren aus der Vorschau nimmt die Zeile heraus, bevor
        // Übernehmen sendet: dann ist der Stand nicht geändert.
        testCase "GIVEN eine Vorschau mit A und B WHEN B pausiert wird und Übernehmen nur A sendet THEN Applied, nur A ist geschrieben, B steht in skippedPaused" <| fun () ->
            let a, b = Guid.NewGuid(), Guid.NewGuid()
            let f = FakeMonth([ a, "Essen", 50m, true, false; b, "Kleidung", 50m, true, false ])
            let shown =
                match previewIn liveLedgerActivityPort global.Persistence.getConnection f.Destination current |> run with
                | Ok p -> p
                | Error e -> failtest $"{e}"
            Expect.equal (shown.Lines |> List.map (fun l -> l.CategoryId) |> Set.ofList) (Set.ofList [ a; b ]) "A und B in den Zeilen"
            pauseOk f current b PauseTarget |> ignore
            let onlyA = previewWithLines shown (shown.Lines |> List.filter (fun l -> l.CategoryId = a))
            match applyIn liveLedgerActivityPort global.Persistence.getConnection f.Destination (romanAt now) current onlyA |> run with
            | Ok (Applied report) ->
                Expect.equal (report.Lines |> List.map (fun l -> l.CategoryId)) [ a ] "nur A geschrieben"
            | other -> failtest $"Applied erwartet: {other}"
            use conn = global.Persistence.getConnection ()
            let skipped =
                match Budgeting.Persistence.loadBudgetEventsOn conn Budgeting.Persistence.WholeContext with
                | Error message -> failtest message
                | Ok events ->
                    events
                    |> List.choose (fun e ->
                        match e.Event with
                        | Budgeting.Events.BudgetEvent.TargetsApplied applied when applied.Lines |> List.exists (fun l -> l.CategoryId = a) ->
                            Some (applied.SkippedPaused |> List.map (fun l -> l.CategoryId))
                        | _ -> None)
            Expect.equal skipped [ [ b ] ] "B steht in skippedPaused"

        testCase "Pausieren wartet auf die Sperre je Monat, wie Targets anwenden" <| fun () ->
            let f, k = fakeWith ()
            // Ein eigener Monat: kein anderer Test hält oder liest ihn.
            let month = "2094-05-01"
            let holder = new System.Threading.SemaphoreSlim(0, 1)
            let release = new System.Threading.SemaphoreSlim(0, 1)
            // Die Sperre halten wie eine laufende Anwendung.
            let held =
                MonthGuard.exclusive month (async {
                    holder.Release() |> ignore
                    do! release.WaitAsync() |> Async.AwaitTask
                })
                |> Async.StartAsTask
            holder.Wait()
            let pausing = setTargetPauseIn global.Persistence.getConnection Budgeting.Persistence.loadPausedCategories f.Destination (romanAt now) current month { CategoryId = k; Intent = PauseTarget; CommandId = None } |> Async.StartAsTask
            Threading.Thread.Sleep 50
            Expect.equal f.Reads 0 "gelesen wird erst unter der Sperre"
            Expect.isEmpty (eventRows k) "noch kein Ereignis"
            release.Release() |> ignore
            held.Wait()
            pausing.Wait()
            Expect.equal f.Reads 1 "danach liest es einmal"
            Expect.equal (eventRows k) [ month, "Pausiert" ] "danach festgehalten"

        testCase "Die Historie mischt Bewegungen und Pause-Ereignisse der Kategorie im Monat, neueste zuerst" <| fun () ->
            let k = Guid.NewGuid()
            let at hour = DateTime(2026, 11, 4, hour, 0, 0, DateTimeKind.Utc)
            let movement hour : Budgeting.Persistence.Movement =
                { Id = Guid.NewGuid()
                  ApplicationId = Guid.NewGuid()
                  OccurredAt = at hour
                  Origin = MoneyAssigned
                  Month = current
                  CategoryId = k
                  CategoryName = "Ausflug"
                  OldAssigned = 0L
                  NewAssigned = 10000L }
            let event hour kind (month: string) : Guid =
                Budgeting.Persistence.recordPause None (romanAt (at hour)) month k "Ausflug" kind |> run |> BudgetEventsFixture.recordedOrFail
            let m1, m3 =
                match BudgetEventsFixture.recordGroups [ movement 1; movement 3 ] with
                | [ a; b ] -> a, b
                | other -> failtest $"zwei Zeilen erwartet, kamen {List.length other}"
            let p2 = event 2 Domain.PauseKind.Paused current
            let p4 = event 4 Domain.PauseKind.PauseLifted current
            event 5 Domain.PauseKind.Paused "2026-12-01" |> ignore
            let port = { QueryHandlers.liveHistoryPort with LoadMonthlyActivity = fun _ _ -> async { return [] } }
            match QueryHandlers.categoryHistory port k (DateTime(2026, 11, 1)) |> run with
            | Ok history ->
                let ids =
                    history.Entries
                    |> List.map (function
                        | Movement m -> "Bewegung", m.MovementId
                        | TargetPaused p -> "pausiert", p.EventId
                        | PauseLifted p -> "aufgehoben", p.EventId
                        | TargetChanged c -> "Target", c.ChangeId)
                Expect.equal ids [ "aufgehoben", p4; "Bewegung", m3.Id; "pausiert", p2; "Bewegung", m1.Id ] "gemischt, neueste zuerst"
            | Error e -> failtest e

        // budgeting-r3wq8, Bug: Aufheben verlangte ein Target. Wurde das Target nach dem Pausieren entfernt,
        // ließ sich die gespeicherte BB-Pause nicht mehr aufheben und kam mit einem neuen Target zurück.
        // GIVEN pausiert, dann Target weg WHEN aufheben THEN ein Ereignis "Aufgehoben"; ein neues Target zeigt
        // keine Pause.
        testCase "GIVEN BB-Pause, Target danach entfernt WHEN aufheben THEN aufgehoben, ein neues Target ist nicht pausiert" <| fun () ->
            let f, k = fakeWith ()
            let setTarget (event: Budgeting.Events.BudgetEvent) =
                use conn = global.Persistence.getConnection ()
                Budgeting.Persistence.appendOn conn (Budgeting.Events.TargetStream k) [ romanAt now, event ] |> ignore
            Expect.equal (pauseOk f current k PauseTarget) (Some PausedInBb) "pausiert"
            setTarget (Budgeting.Events.BudgetEvent.TargetRemoved { EffectiveFrom = "2026-11" })
            Expect.equal (pauseOk f current k LiftPause) None "aufgehoben ohne Target"
            Expect.equal (eventRows k |> List.map snd) [ "Pausiert"; "Aufgehoben" ] "festgehalten"
            setTarget (Budgeting.Events.BudgetEvent.TargetSet { Rule = target; EffectiveFrom = "2026-11" })
            Expect.equal (categoryIn (monthOk f current) k).Pause None "neues Target ohne Pause"

        // Intakt: Pausieren verlangt weiter ein Target.
        testCase "GIVEN kein Target WHEN pausieren THEN abgelehnt, keine Zeile" <| fun () ->
            let k = Guid.NewGuid()
            let f = FakeMonth([ k, "Ohne Ziel", 0m, false, false ])
            match pause f current k PauseTarget with
            | Ok (Error message) -> Expect.equal message "Ohne Ziel hat kein Target. Pausieren geht nur mit Target." "Grund"
            | other -> failtest $"Ablehnung erwartet: {other}"
            Expect.isEmpty (eventRows k) "keine Zeile"

        testCase "Monat nicht lesbar: außen Error, keine Zeile" <| fun () ->
            let f, k = fakeWith ()
            let unreadable = OnlyInBb (fun _ -> async { return Error (YnabError.LocalReadFailed "weg") })
            match setTargetPauseIn global.Persistence.getConnection Budgeting.Persistence.loadPausedCategories unreadable (romanAt now) current current { CategoryId = k; Intent = PauseTarget; CommandId = None } |> run with
            | Error (YnabError.LocalReadFailed "weg") -> ()
            | other -> failtest $"Lesefehler erwartet: {other}"
            Expect.isEmpty (eventRows k) "keine Zeile"

        // budgeting-r3wq8: ein nicht lesbares Pause-Ereignis ist ein Lesefehler mit Text, in der Historie ein
        // Fehler. Eine eigene Datenbank, damit das kaputte Ereignis keinen anderen Test trifft (budgeting-hyn77).
        // budgeting-c6vn4 (P1): verhindert, dass ein BB-eigener Lesefehler als "YNAB hat abgelehnt: ..." beim
        // Nutzer ankommt. Beim Monat und beim Pausieren ist er ein `LocalReadFailed`.
        testCase "Pausen nicht lesbar: Monat, Pausieren und Historie melden den Fehler als BB-Lesefehler" <| fun () ->
            let month = "2093-07-01"
            let f, k = fakeWith ()
            let anchor, connect = BudgetEventsFixture.isolatedDb ()
            use _ = anchor
            // Was die Seite außer den Pausen liest: BBs Kategorienliste und der gespeicherte Stand des Monats.
            CategoryList.createSchemaOn anchor
            holdStand connect (f.Raw month)
            BudgetEventsFixture.appendUnknown anchor (Budgeting.Events.MonthStream "2093-07")
            let loadPaused = Budgeting.Persistence.loadPausedCategoriesWith connect
            let unreadable = YnabError.LocalReadFailed "Pausen nicht lesbar"
            Expect.equal (QueryHandlers.budgetMonthWithoutYnab noChain noLedger connect month |> run) (Error unreadable) "Monat"
            Expect.equal (ynabErrorText unreadable) "BB-Daten nicht lesbar: Pausen nicht lesbar" "Text für den Nutzer"
            Expect.equal
                (setTargetPauseIn global.Persistence.getConnection loadPaused f.Destination (romanAt now) current month { CategoryId = k; Intent = PauseTarget; CommandId = None } |> run)
                (Error unreadable)
                "Pausieren"
            let port =
                { QueryHandlers.liveHistoryPort with
                    LoadMonthlyActivity = fun _ _ -> async { return [] }
                    LoadPauseEvents = Budgeting.Persistence.loadPauseEventsWith connect }
            Expect.equal (QueryHandlers.categoryHistory port k (DateTime(2093, 7, 1)) |> run) (Error "Pause-Ereignisse nicht lesbar") "Historie"
    ]

let private persistenceTests =
    let testCase name body =
        testCase name (fun () ->
            Budgeting.Persistence.initializeBudgetingSchema ()
            body ())
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Pause: Persistenz" [
        testCase "Das Schema läuft zweimal, eine festgehaltene Pause bleibt" <| fun () ->
            Budgeting.Persistence.initializeBudgetingSchema ()
            let k = Guid.NewGuid()
            Budgeting.Persistence.recordPause None (romanAt now) current k "A" Domain.PauseKind.Paused |> run |> ignore
            Budgeting.Persistence.initializeBudgetingSchema ()
            Expect.equal (Budgeting.Persistence.loadPausedCategories current |> run |> Result.map (Set.contains k)) (Ok true) "pausiert"

        // budgeting-hyn77: ein unbekannter Ereignistyp im Monats-Stream wird gemeldet, nicht übersprungen.
        testCase "Ein unbekannter Ereignistyp beim Lesen wird gemeldet, nicht übersprungen" <| fun () ->
            let anchor, connect = BudgetEventsFixture.isolatedDb ()
            use _ = anchor
            Budgeting.Persistence.recordPauseOn anchor None (romanAt now) current (Guid.NewGuid()) "A" Domain.PauseKind.Paused |> ignore
            BudgetEventsFixture.appendUnknown anchor (Budgeting.Events.MonthStream "2026-11")
            Expect.equal (Budgeting.Persistence.loadPausedCategoriesWith connect current |> run) (Error "Pausen nicht lesbar") "unbekannter Typ"

        // budgeting-r3wq8: Stand und Historie ordnen das jüngste Ereignis gleich, nach der Reihenfolge des
        // Festhaltens (`stream_version`). Ein späteres Ereignis mit früherer Uhrzeit (Uhr verstellt) ist
        // trotzdem das jüngste.
        testCase "Stand und Historie nehmen dasselbe jüngste Ereignis, auch bei verstellter Uhr" <| fun () ->
            let month = "2092-03-01"
            let k = Guid.NewGuid()
            let event hour kind =
                Budgeting.Persistence.recordPause None (romanAt (DateTime(2026, 11, 4, hour, 0, 0, DateTimeKind.Utc))) month k "A" kind |> run |> ignore
            event 10 Domain.PauseKind.Paused
            event 9 Domain.PauseKind.PauseLifted
            Expect.equal (Budgeting.Persistence.loadPausedCategories month |> run |> Result.map (Set.contains k)) (Ok false) "Stand: aufgehoben"
            match Budgeting.Persistence.loadPauseEvents k month |> run with
            | Ok (PauseLifted _ :: _) -> ()
            | other -> failtest $"Aufheben zuerst erwartet: {other}"
    ]

// ============================================
// Grenze
// ============================================

let private boundaryTests =
    let request id = { CategoryId = id; Intent = PauseTarget; CommandId = None }
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Pause: Grenze" [
        test "Ungültiger Monat und leere Kategorie werden zusammen gemeldet" {
            match Server.Validation.validateTargetPauseRequest current "kein-monat" (request Guid.Empty) with
            | Error errors -> Expect.equal errors.Length 2 $"beide: {errors}"
            | Ok () -> failtest "Fehler erwartet"
        }
        test "Ein vergangener Monat wird an der Grenze abgelehnt" {
            Expect.equal
                (Server.Validation.validateTargetPauseRequest current "2026-10-01" (request (Guid.NewGuid())))
                (Error [ PausePastMonthText ])
                "vergangen"
            Expect.isOk (Server.Validation.validateTargetPauseRequest current "2026-11-01" (request (Guid.NewGuid()))) "laufend"
        }
        test "Der Live-Anschluss lehnt Pausieren außerhalb von BBs Fenster ab" {
            // Der Weg endet vor jedem Schreiben, weil 2099 außerhalb des Fensters liegt (budgeting-wjcqg).
            let api = Server.Api.budgetApi asRoman (TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin")
            let result = api.setTargetPause "2099-01-01" (request (Guid.NewGuid())) |> run
            Expect.equal result (Error "Monat nicht offen") "BBs Fenster"
        }
        test "Über die BudgetApi: pausieren mit Uhr und Monatsart aus Berlin" {
            Budgeting.Persistence.initializeBudgetingSchema ()
            let f, k = fakeWith ()
            // In Berlin schon der 1. Dezember: der November ist vergangen.
            let lateUtc = DateTime(2026, 11, 30, 23, 30, 0, DateTimeKind.Utc)
            let api = Server.Api.budgetApiWith asRoman (fun _ -> f.Destination) (fun () -> lateUtc) (TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin")
            Expect.equal (api.setTargetPause "2026-11-01" (request k) |> run) (Error PausePastMonthText) "November vergangen"
            Expect.equal (api.setTargetPause "2026-12-01" (request k) |> run) (Ok (Some PausedInBb)) "Dezember pausiert"
            use conn = global.Persistence.getConnection ()
            let stamped =
                Dapper.SqlMapper.ExecuteScalar<string>(
                    conn,
                    "SELECT occurred_at FROM events WHERE context = 'budgeting' AND event_type = 'TargetPaused' AND payload LIKE @id",
                    {| id = $"%%{k}%%" |})
            Expect.stringStarts stamped "2026-11-30T23:30" "mit der Uhr gestempelt"
        }
    ]


// budgeting-qm5x9, ADR 0084 Punkt 8: Pausieren mit Befehls-Id. Eine verspätete Wiederholung hebt kein späteres
// Aufheben auf.
let private commandTests =
    let testCase name body =
        testCase name (fun () ->
            Budgeting.Persistence.initializeBudgetingSchema ()
            body ())
    let pauseWithId (f: FakeMonth) (id: Guid) (k: Guid) (intent: PauseIntent) =
        setTargetPauseIn global.Persistence.getConnection Budgeting.Persistence.loadPausedCategories f.Destination (romanAt now) current current { CategoryId = k; Intent = intent; CommandId = Some id } |> run

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Pause: Befehls-Id" [
        testCase "GIVEN Pausieren mit X und danach Aufheben mit Y WHEN X verspätet wiederkommt THEN hängt nichts an, der Monat wird nicht gelesen und die Pause bleibt aufgehoben" <| fun () ->
            let f, k = fakeWith ()
            let x = Guid.NewGuid()
            Expect.equal (pauseWithId f x k PauseTarget) (Ok (Ok (Some PausedInBb))) "pausiert"
            Expect.equal (pauseWithId f (Guid.NewGuid()) k LiftPause) (Ok (Ok None)) "aufgehoben"
            f.Reads <- 0
            Expect.equal (pauseWithId f x k PauseTarget) (Ok (Ok (Some PausedInBb))) "Antwort aus dem Ereignis"
            Expect.equal f.Reads 0 "Monat nicht gelesen"
            Expect.equal (eventRows k) [ current, "Pausiert"; current, "Aufgehoben" ] "nichts angehängt"
            Expect.equal (categoryIn (monthOk f current) k).Pause None "die Pause bleibt aufgehoben"

        testCase "Die Id eines Pausierens beim Aufheben wird abgelehnt, ohne Ereignis" <| fun () ->
            let f, k = fakeWith ()
            let x = Guid.NewGuid()
            pauseWithId f x k PauseTarget |> ignore
            f.Reads <- 0
            Expect.equal (pauseWithId f x k LiftPause) (Ok (Error ForeignCommandText)) "innen abgelehnt"
            Expect.equal f.Reads 0 "Monat nicht gelesen"
            Expect.equal (eventRows k) [ current, "Pausiert" ] "nichts angehängt"

        // Bug: die Prüfung verglich nur Kontext, Monat und Typ. Dieselbe Id als Pausieren einer anderen Kategorie
        // meldete `Some PausedInBb` für eine nie pausierte Kategorie.
        testCase "Die Id eines Pausierens als Pausieren einer anderen Kategorie gesendet wird abgelehnt, ohne Ereignis" <| fun () ->
            let k, other = Guid.NewGuid(), Guid.NewGuid()
            let f = FakeMonth([ k, "Ausflug", 50m, true, false; other, "Reisen", 50m, true, false ])
            let x = Guid.NewGuid()
            pauseWithId f x k PauseTarget |> ignore
            f.Reads <- 0
            Expect.equal (pauseWithId f x other PauseTarget) (Ok (Error ForeignCommandText)) "innen abgelehnt"
            Expect.equal f.Reads 0 "Monat nicht gelesen"
            Expect.isEmpty (eventRows other) "nichts angehängt"

        testCase "GIVEN Pausieren und Aufheben mit Y WHEN Y wiederkommt THEN antwortet der Server ohne Pause, ohne Lesen und ohne neues Ereignis" <| fun () ->
            let f, k = fakeWith ()
            let y = Guid.NewGuid()
            pauseWithId f (Guid.NewGuid()) k PauseTarget |> ignore
            Expect.equal (pauseWithId f y k LiftPause) (Ok (Ok None)) "aufgehoben"
            f.Reads <- 0
            Expect.equal (pauseWithId f y k LiftPause) (Ok (Ok None)) "Antwort aus dem Ereignis"
            Expect.equal f.Reads 0 "Monat nicht gelesen"
            Expect.equal (eventRows k) [ current, "Pausiert"; current, "Aufgehoben" ] "nichts angehängt"

        testCase "Rennt die Id an der Vorabprüfung vorbei, antwortet Pausieren aus dem Stream und hängt nichts an" <| fun () ->
            let f, k = fakeWith ()
            let x = Guid.NewGuid()
            // Während des Lesens hält ein zweiter Weg dieselbe Id fest, wie es das Netz der Transaktion abfängt.
            // Die Pausen kommen aus dem Stand vor diesem Festhalten, sonst sähe die Planung nichts mehr zu tun.
            f.OnRead <- fun () ->
                f.OnRead <- ignore
                Budgeting.Persistence.recordPause (Some x) (romanAt now) current k "Ausflug" Domain.PauseKind.Paused |> run |> ignore
            let before = fun (_: string) -> async { return Ok Set.empty }
            let result =
                setTargetPauseIn global.Persistence.getConnection before f.Destination (romanAt now) current current { CategoryId = k; Intent = PauseTarget; CommandId = Some x } |> run
            Expect.equal result (Ok (Ok (Some PausedInBb))) "Antwort aus dem Ereignis"
            Expect.equal (eventRows k) [ current, "Pausiert" ] "nur das festgehaltene Ereignis"
    ]

[<Tests>]
let tests =
    testList "Target pausieren (budgeting-t6p8z)" [ domainTests; flowTests; persistenceTests; boundaryTests; commandTests ]
