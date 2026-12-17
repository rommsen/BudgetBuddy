module LeaveYnabTests

// Umschalten auf „ohne YNAB“ (ynab-sync-f21nv, Etappe 4 Punkt 7, Teil 2): der Befehl `leaveYnab` über
// `LeaveYnab.leaveYnabWith` mit eigener In-Memory-Datenbank je Fall (`CategoryLayoutFixture.isolated` samt Tabelle
// `settings`), der letzte Spiegel-Lauf als zählender Port, Verfügbar des laufenden Monats als Fake des gespeicherten
// Stands. Geprüft werden „ohne YNAB“ in `settings`, BBs Zustand der Kategorien, YNABs Merkmal „ausgeblendet“ in der
// Liste, die Lesewege danach (Seite Kategorien, Picker, Bobs Liste) und die beiden Sperren.

open System
open System.Threading
open System.Threading.Tasks
open Expecto
open Dapper
open Microsoft.Data.Sqlite
open Shared.Domain
open Shared.Budgeting
open Server.Budgeting

do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

let private run (a: Async<'T>) = Async.RunSynchronously a
let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

let private wohnen = Guid.Parse "eeeeeeee-0000-0000-0000-000000000001"
let private alt = Guid.Parse "eeeeeeee-0000-0000-0000-000000000002"
let private miete = Guid.Parse "ffffffff-0000-0000-0000-000000000001"
let private strom = Guid.Parse "ffffffff-0000-0000-0000-000000000002"
let private internet = Guid.Parse "ffffffff-0000-0000-0000-000000000003"
let private geruempel = Guid.Parse "ffffffff-0000-0000-0000-000000000004"
let private weg = Guid.Parse "ffffffff-0000-0000-0000-000000000005"

let private month = "2027-01-01"
let private now = DateTime(2027, 1, 10, 8, 30, 0, DateTimeKind.Utc)

let private listed (groupId: Guid) (position: int) (id: Guid) (name: string) (hidden: bool) (deleted: bool) : CategoryList.ListedCategory =
    { Id = YnabCategoryId id
      GroupId = Some groupId
      Name = name
      Kind = CategoryList.Normal
      Position = position
      HiddenInYnab = hidden
      DeletedInYnab = deleted }

/// Eine eigene Datenbank: Gruppe Wohnen (sichtbar) mit Miete (ausgeblendet, leer), Strom (ausgeblendet, mit Geld im
/// Stand), Internet (sichtbar) und Weg (in YNAB gelöscht und ausgeblendet); Gruppe Alt (ausgeblendet, leer) mit
/// Gerümpel. Dazu die Tabelle `settings`.
let private filledDb () =
    let anchor, connect = CategoryLayoutFixture.isolated ()
    anchor.Execute(
        """CREATE TABLE IF NOT EXISTS settings (
               key TEXT PRIMARY KEY, value TEXT NOT NULL, encrypted INTEGER NOT NULL DEFAULT 0, updated_at TEXT NOT NULL)"""
    )
    |> ignore
    use conn = connect ()
    CategoryList.upsertOn
        conn
        ([ { Id = wohnen; Name = "Wohnen"; Position = 0; HiddenInYnab = false; DeletedInYnab = false }
           { Id = alt; Name = "Alt"; Position = 1; HiddenInYnab = true; DeletedInYnab = false } ],
         [ listed wohnen 0 miete "Miete" true false
           listed wohnen 1 strom "Strom" true false
           listed wohnen 2 internet "Internet" false false
           listed wohnen 3 weg "Weg" true true
           listed alt 0 geruempel "Gerümpel" false false ])
    anchor, connect

/// Verfügbar im Stand des laufenden Monats: Strom hat 25 €, alle anderen fehlen (0).
let private withMoney () : Async<QueryHandlers.PickerFigures option> =
    async { return Some { Available = Map.ofList [ strom, eur 25m ]; ToBeBudgeted = eur 0m } }

let private noState () : Async<QueryHandlers.PickerFigures option> = async { return None }

/// Der letzte Spiegel-Lauf als Port, der zählt.
type private Mirror(answer: unit -> Async<Result<unit, string>>) =
    let mutable runs = 0
    member _.Runs = runs
    member _.Run () : Async<Result<unit, string>> =
        async {
            Interlocked.Increment(&runs) |> ignore
            return! answer ()
        }

let private okMirror () = Mirror(fun () -> async { return Ok () })

let private leave connect (mirror: Mirror) figures (withLastMirror: bool) =
    Server.LeaveYnab.leaveYnabWith connect mirror.Run figures month now withLastMirror |> run

let private since (connect: unit -> SqliteConnection) : string option =
    use conn = connect ()
    Persistence.Settings.getPlainOn conn Server.YnabTarget.WithoutYnabSettingKey

let private layout connect : CategoryLayout =
    match Budgeting.Persistence.loadCategoryLayoutWith connect |> run with
    | Ok layout -> layout
    | Error e -> failtest e

let private hiddenCount (connect: unit -> SqliteConnection) : int64 =
    use conn = connect ()
    conn.ExecuteScalar<int64>(
        """SELECT (SELECT COUNT(*) FROM budget_category_list_groups WHERE hidden_in_ynab <> 0)
                + (SELECT COUNT(*) FROM budget_category_list_categories WHERE hidden_in_ynab <> 0)"""
    )

let private storedList (connect: unit -> SqliteConnection) : CategoryList.CategoryList =
    use conn = connect ()
    CategoryList.loadOn conn

let private nowText = now.ToString("o", Globalization.CultureInfo.InvariantCulture)

/// Zeitpunkt und aktiv gebliebene eines gelungenen Umschaltens; jedes andere Ergebnis lässt den Test scheitern.
let private switched (result: Result<LeaveYnabResult, LeaveYnabError>) : DateTime * StayedActive list =
    match result with
    | Ok (SwitchedToWithoutYnab (at, stayed)) -> at, stayed
    | other -> failtestf "umgeschaltet erwartet: %A" other

/// Übernimmt den Monat `monthKey` aus einem YNAB-Monat mit den genannten Kategorien (Zugewiesen, Verfügbar) in die
/// Datenbank hinter `connect`: danach gibt es dort einen gespeicherten Stand und BBs Soll für diesen Monat.
let private takeOver (connect: unit -> SqliteConnection) (monthKey: string) (categories: (Guid * string * decimal * decimal) list) =
    let raw : YnabMonth =
        { Month = monthKey
          ToBeBudgeted = eur 0m
          Categories =
            categories
            |> List.map (fun (id, name, assigned, available) ->
                { Id = id
                  Name = name
                  GroupName = "Wohnen"
                  GroupId = Some wohnen
                  Assigned = eur assigned
                  Activity = eur 0m
                  Available = eur available
                  Target = None
                  Hidden = false
                  Deleted = false
                  Internal = false }) }
    let ynab : CommandHandlers.YnabPort =
        { FetchMonth = fun _ -> async { return Ok raw }
          SetAssigned = fun _ _ _ -> failwith "kein Schreiben"
          WriteGoal = fun _ _ -> async { return Ok () }
          FetchCategoryGoals = fun () -> async { return Ok [] } }
    match CommandHandlers.observeMonthWith connect ynab now monthKey |> run with
    | Ok _ -> ()
    | Error e -> failtest $"Übernahme erwartet: {e}"

[<Tests>]
let leaveYnabTests =
    testList "Umschalten auf „ohne YNAB“: Befehl mit In-Memory-SQLite" [
        testCase "mit letztem Abgleich: Spiegel einmal, leere Kategorie und leere Gruppe deaktiviert, die mit Geld bleibt mit Grund, Merkmal überall 0, Zeitpunkt der Uhr" <| fun () ->
            let anchor, connect = filledDb ()
            use _ = anchor
            let mirror = okMirror ()
            let result = leave connect mirror withMoney true
            Expect.equal mirror.Runs 1 "der Spiegel lief genau einmal"
            let at, stayed = switched result
            Expect.equal (stayed |> List.map (fun s -> s.Name)) [ "Strom" ] "nur Strom blieb aktiv"
            Expect.stringContains stayed.Head.Reason "Strom hat noch 25,00 €" "mit Grund"
            Expect.equal at now "Zeitpunkt der Uhr"
            let layout = layout connect
            Expect.isTrue (layout.Deactivated.Contains miete) "Miete deaktiviert"
            Expect.isFalse (layout.Deactivated.Contains strom) "Strom nicht"
            Expect.isTrue (layout.DeactivatedGroups.Contains alt) "Gruppe Alt deaktiviert"
            Expect.equal (hiddenCount connect) 0L "ausgeblendet überall 0"
            Expect.equal (since connect) (Some nowText) "„ohne YNAB“ gesetzt"

        testCase "danach steht die leere Kategorie deaktiviert auf der Seite, die mit Geld aktiv in Seite, Picker und Bobs Liste, keine trägt mehr „ausgeblendet“" <| fun () ->
            let anchor, connect = filledDb ()
            use _ = anchor
            leave connect (okMirror ()) withMoney true |> ignore
            let page = Expect.wantOk (Categories.groupsWith connect |> run) "Seite Kategorien"
            let wohnenOnPage = page |> List.find (fun g -> g.Id = wohnen)
            Expect.equal
                (wohnenOnPage.Categories |> List.map (fun c -> c.Name, c.Active))
                [ "Miete", false; "Strom", true; "Internet", true ]
                "Seite: Miete deaktiviert, Strom aktiv"
            Expect.equal (page |> List.tryFind (fun g -> g.Id = alt) |> Option.map (fun g -> g.Active)) (Some false) "Gruppe Alt deaktiviert"
            let picker =
                Expect.wantOk
                    (Categories.pickerOptionsWith (fun () -> CategoryList.loadWith connect) withMoney (fun () -> Budgeting.Persistence.loadCategoryLayoutWith connect)
                     |> run)
                    "Picker"
            let pickerNames = picker |> List.map (fun c -> c.Name)
            Expect.contains pickerNames "Strom" "Strom im Picker"
            Expect.isFalse (List.contains "Miete" pickerNames) "Miete nicht im Picker (deaktiviert)"
            Expect.isTrue (picker |> List.forall (fun c -> not c.Hidden)) "keine ausgeblendet im Picker"
            let entries, placements = Categories.pickerEntries None (storedList connect)
            Expect.isTrue (entries |> List.forall (fun c -> not c.Hidden)) "keine Kategorie trägt Hidden"
            let bob = Ledger.Bot.Domain.selectableBotCategories (effectiveDeactivated (layout connect) placements) entries
            Expect.contains (bob |> List.map (fun c -> c.Name)) "Strom" "Strom in Bobs Liste"
            Expect.isFalse (bob |> List.exists (fun c -> c.Name = "Miete")) "Miete nicht in Bobs Liste"

        testCase "eine in YNAB gelöschte Kategorie bleibt, wie sie war, und steht nicht auf der Seite Kategorien" <| fun () ->
            let anchor, connect = filledDb ()
            use _ = anchor
            leave connect (okMirror ()) withMoney true |> ignore
            let stored = (storedList connect).Groups |> List.collect (fun g -> g.Categories) |> List.find (fun c -> c.Id = YnabCategoryId weg)
            Expect.isTrue stored.DeletedInYnab "weiter gelöscht"
            Expect.isFalse ((layout connect).Deactivated.Contains weg) "nicht in BB deaktiviert"
            let page = Expect.wantOk (Categories.groupsWith connect |> run) "Seite Kategorien"
            Expect.isFalse (page |> List.exists (fun g -> g.Categories |> List.exists (fun c -> c.Id = weg))) "nicht auf der Seite"

        testCase "scheitert der letzte Spiegel-Lauf, ist nichts gesetzt, nichts deaktiviert, das Merkmal unverändert, und der Fehler nennt den Grund" <| fun () ->
            let anchor, connect = filledDb ()
            use _ = anchor
            let mirror = Mirror(fun () -> async { return Error "YNAB antwortet nicht" })
            let result = leave connect mirror withMoney true
            Expect.equal result (Error (LastMirrorFailed (Server.LeaveYnab.lastMirrorFailedText "YNAB antwortet nicht"))) "Grund im Ergebnis"
            Expect.isNone (since connect) "nichts gesetzt"
            let layout = layout connect
            Expect.isEmpty layout.Deactivated "nichts deaktiviert"
            Expect.isEmpty layout.DeactivatedGroups "keine Gruppe deaktiviert"
            Expect.equal (hiddenCount connect) 4L "Merkmal unverändert (Alt, Miete, Strom, Weg)"

        testCase "wirft der letzte Spiegel-Lauf, ist nichts gesetzt und der Fehler nennt den festen Grund" <| fun () ->
            let anchor, connect = filledDb ()
            use _ = anchor
            let mirror = Mirror(fun () -> async { return failwith "Netz weg" })
            let result = leave connect mirror withMoney true
            Expect.equal result (Error (LastMirrorFailed (Server.LeaveYnab.lastMirrorFailedText Server.LeaveYnab.MirrorThrewText))) "fester Grund"
            Expect.isNone (since connect) "nichts gesetzt"
            Expect.equal (hiddenCount connect) 4L "Merkmal unverändert"

        testCase "ohne letzten Abgleich: kein Spiegel, „ohne YNAB“ gesetzt, die ausgeblendete leere Kategorie deaktiviert, Merkmal überall 0" <| fun () ->
            let anchor, connect = filledDb ()
            use _ = anchor
            let mirror = Mirror(fun () -> async { return failwith "kein Spiegel ohne letzten Abgleich" })
            let result = leave connect mirror withMoney false
            Expect.isOk result "umgeschaltet"
            Expect.equal mirror.Runs 0 "kein Spiegel-Lauf"
            Expect.equal (since connect) (Some nowText) "gesetzt"
            Expect.isTrue ((layout connect).Deactivated.Contains miete) "Miete deaktiviert"
            Expect.equal (hiddenCount connect) 0L "Merkmal überall 0"

        testCase "ohne Stand des laufenden Monats wird trotzdem umgeschaltet, jede ausgeblendete Kategorie und Gruppe bleibt mit dem Satz zum Stand aktiv" <| fun () ->
            let anchor, connect = filledDb ()
            use _ = anchor
            let _, stayed = switched (leave connect (okMirror ()) noState true)
            Expect.equal
                (stayed |> List.map (fun s -> s.Name, s.Reason))
                [ "Miete", Categories.NoCurrentMonthStateText
                  "Strom", Categories.NoCurrentMonthStateText
                  "Alt", Categories.NoCurrentMonthStateText ]
                "alle aktiv geblieben"
            Expect.equal (since connect) (Some nowText) "gesetzt"
            Expect.isEmpty (layout connect).Deactivated "nichts deaktiviert"
            Expect.equal (hiddenCount connect) 0L "Merkmal überall 0"

        // Review zu ynab-sync-f21nv: das Deaktivieren schrieb vor der Transaktion des Umschaltens. Scheiterte danach ein
        // Schreibschritt, blieben die Kategorien deaktiviert, obwohl nicht umgeschaltet war.
        testCase "scheitert ein Schreibschritt beim Umschalten, ist nichts deaktiviert, das Merkmal unverändert und „ohne YNAB“ nicht gesetzt" <| fun () ->
            let anchor, connect = filledDb ()
            use _ = anchor
            let failingSwitch (_: SqliteConnection) (_: SqliteTransaction) : unit = failwith "Platte voll"
            let result = Categories.leaveYnabInListWith connect withMoney month now failingSwitch |> run
            Expect.equal result (Error Categories.LeaveYnabNotSavedText) "nicht festgehalten"
            let layout = layout connect
            Expect.isEmpty layout.Deactivated "keine Kategorie deaktiviert"
            Expect.isEmpty layout.DeactivatedGroups "keine Gruppe deaktiviert"
            Expect.equal (hiddenCount connect) 4L "Merkmal unverändert"
            Expect.isNone (since connect) "nichts gesetzt"

        // Review zu ynab-sync-f21nv: ein Spiegel-Lauf im Hintergrund, der sein Ziel und BBs Liste vor dem Umschalten
        // gelesen hatte, schrieb YNABs Merkmal „ausgeblendet“ danach wieder; die Kategorien mit Geld verschwanden aus Seite
        // und Picker, ohne Rückweg.
        testCase "ein Spiegel-Lauf, der vor dem Umschalten begann, schreibt danach kein „ausgeblendet“ in die Kategorienliste" <| fun () ->
            let anchor, connect = filledDb ()
            use _ = anchor
            let port = { CategoryList.portWith connect with Log = ignore }
            let afterFetch = CategoryList.prepareMirrorWith port now |> run
            Expect.isOk (leave connect (okMirror ()) withMoney false) "umgeschaltet"
            let entry id name : Server.YnabClient.YnabListedCategoryEntry =
                { Id = id; Name = name; Hidden = true; Deleted = false; Internal = false }
            let ynab : Server.YnabClient.YnabListedGroup list =
                [ { Id = wohnen; Name = "Wohnen"; Hidden = false; Deleted = false
                    Categories = [ entry miete "Miete"; entry strom "Strom"; { entry internet "Internet" with Hidden = false } ] }
                  { Id = alt; Name = "Alt"; Hidden = true; Deleted = false; Categories = [ { entry geruempel "Gerümpel" with Hidden = false } ] } ]
            afterFetch ynab |> run
            Expect.equal (hiddenCount connect) 0L "kein „ausgeblendet“ nach dem Umschalten"

        // Review zu ynab-sync-f21nv: die Transaktion des Umschaltens läuft unter der Schreib-Sperre des Spiegels, damit
        // ein Spiegel-Lauf nicht zwischen seiner Prüfung auf „ohne YNAB“ und seinem Schreiben umgeschaltet wird.
        testCase "hält ein Spiegel-Lauf die Schreib-Sperre, schreibt das Umschalten erst danach" <| fun () ->
            let anchor, connect = filledDb ()
            use _ = anchor
            let held = TaskCompletionSource<unit>(TaskCreationOptions.RunContinuationsAsynchronously)
            let release = TaskCompletionSource<unit>(TaskCreationOptions.RunContinuationsAsynchronously)
            let mirror =
                Ledger.CommandHandlers.WriteGuard.exclusive (async {
                    held.SetResult()
                    do! release.Task |> Async.AwaitTask
                })
                |> Async.StartAsTask
            try
                Expect.isTrue (held.Task.Wait(TimeSpan.FromSeconds 10.)) "der Spiegel hält die Sperre"
                let switching = Server.LeaveYnab.leaveYnabWith connect (okMirror ()).Run withMoney month now false |> Async.StartAsTask
                Expect.isTrue
                    (SpinWait.SpinUntil((fun () -> switching.IsCompleted || Ledger.CommandHandlers.WriteGuard.waitingCount () > 0), TimeSpan.FromSeconds 10.))
                    "das Umschalten wartet oder ist fertig"
                Expect.isFalse switching.IsCompleted "das Umschalten wartet auf die Sperre"
                Expect.isNone (since connect) "noch nichts gesetzt"
                Expect.isEmpty (layout connect).Deactivated "noch nichts deaktiviert"
                release.SetResult()
                Expect.isTrue (switching.Wait(TimeSpan.FromSeconds 10.)) "das Umschalten endet"
                Expect.isOk switching.Result "umgeschaltet"
                Expect.equal (since connect) (Some nowText) "danach gesetzt"
            finally
                release.TrySetResult() |> ignore
                mirror.Wait(TimeSpan.FromSeconds 10.) |> ignore

        // Review zu ynab-sync-f21nv (review-tests 1): Verfügbar 0 reicht nicht, BBs Soll künftiger Monate zählt wie auf
        // der Seite Kategorien. Gegenprobe: in `leaveYnabInListWith` `futureOf id` durch `[]` ersetzen.
        testCase "eine ausgeblendete Kategorie mit Verfügbar 0, aber BBs Soll in einem künftigen Monat bleibt mit Monat und Betrag aktiv" <| fun () ->
            let anchor, connect = filledDb ()
            use _ = anchor
            takeOver connect "2027-02-01" [ miete, "Miete", 30m, 30m ]
            let _, stayed = switched (leave connect (okMirror ()) withMoney false)
            Expect.equal
                (stayed |> List.map (fun s -> s.Name, s.Reason))
                [ "Miete", "Miete hat im Februar 2027 30,00 € zugewiesen. Erst zurücknehmen, dann deaktivieren."
                  "Strom", "Strom hat noch 25,00 €. Erst verschieben, dann deaktivieren." ]
                "Miete bleibt mit dem künftigen Monat"
            Expect.isFalse ((layout connect).Deactivated.Contains miete) "Miete nicht deaktiviert"

        // Bug budgeting-wjcqg: Beim Umschalten zählten nur künftige Monate mit Übernahme aus YNAB.
        testCase "eine ausgeblendete Kategorie mit BBs Soll in einem künftigen Monat ohne Übernahme bleibt aktiv" <| fun () ->
            let anchor, connect = filledDb ()
            use _ = anchor
            let line : Budgeting.Persistence.PlannedLine = { CategoryId = miete; CategoryName = "Miete"; OldAssigned = 0L; NewAssigned = 30000L }
            Budgeting.Persistence.recordDecisionWith connect None now "2027-02-01" MoneyAssigned [ line ] [] []
            |> run
            |> BudgetEventsFixture.recordedOrFail
            |> ignore
            let _, stayed = switched (leave connect (okMirror ()) withMoney false)
            Expect.equal
                (stayed |> List.tryFind (fun s -> s.Name = "Miete") |> Option.map (fun s -> s.Reason))
                (Some "Miete hat im Februar 2027 30,00 € zugewiesen. Erst zurücknehmen, dann deaktivieren.")
                "Miete bleibt mit dem künftigen Monat"
            Expect.isFalse ((layout connect).Deactivated.Contains miete) "Miete nicht deaktiviert"

        // Review zu ynab-sync-f21nv (review-tests 2): eine ausgeblendete Gruppe prüft ihre Kategorien wie die Seite.
        // Gegenprobe: in `leaveYnabInListWith` die `checks` der Gruppe durch `[]` ersetzen.
        testCase "eine ausgeblendete Gruppe, in der eine Kategorie Geld hat, bleibt mit Grund aktiv" <| fun () ->
            let anchor, connect = filledDb ()
            use _ = anchor
            let geruempelHasMoney () : Async<QueryHandlers.PickerFigures option> =
                async { return Some { Available = Map.ofList [ geruempel, eur 10m ]; ToBeBudgeted = eur 0m } }
            let _, stayed = switched (leave connect (okMirror ()) geruempelHasMoney false)
            let alt' = stayed |> List.tryFind (fun s -> s.Name = "Alt")
            Expect.isSome alt' "Gruppe Alt bleibt aktiv"
            Expect.stringContains alt'.Value.Reason "Gerümpel hat noch 10,00 €" "mit dem Grund ihrer Kategorie"
            Expect.isFalse ((layout connect).DeactivatedGroups.Contains alt) "Alt nicht deaktiviert"

        testCase "ist „ohne YNAB“ schon gesetzt, bleibt in beiden Varianten der erste Zeitpunkt, kein Spiegel, nichts deaktiviert" <| fun () ->
            let anchor, connect = filledDb ()
            use _ = anchor
            let first = "2027-01-02T07:00:00.0000000Z"
            anchor.Execute(
                "INSERT INTO settings (key, value, encrypted, updated_at) VALUES (@key, @value, 0, @value)",
                {| key = Server.YnabTarget.WithoutYnabSettingKey; value = first |}
            )
            |> ignore
            for withLastMirror in [ true; false ] do
                let mirror = Mirror(fun () -> async { return failwith "kein Spiegel" })
                Expect.equal
                    (leave connect mirror withMoney withLastMirror)
                    (Ok (AlreadyWithoutYnab (DateTime(2027, 1, 2, 7, 0, 0, DateTimeKind.Utc))))
                    $"erster Zeitpunkt (letzter Abgleich {withLastMirror})"
                Expect.equal mirror.Runs 0 "kein Spiegel"
            Expect.equal (since connect) (Some first) "Zeitpunkt unverändert"
            Expect.isEmpty (layout connect).Deactivated "nichts deaktiviert"
            Expect.equal (hiddenCount connect) 4L "Merkmal unverändert"

        testCase "zwei gleichzeitige Aufrufe: der Spiegel läuft einmal, der Zeitpunkt wird einmal gesetzt, der zweite sieht „schon ohne YNAB“" <| fun () ->
            let anchor, connect = filledDb ()
            use _ = anchor
            let entered = TaskCompletionSource<unit>(TaskCreationOptions.RunContinuationsAsynchronously)
            let release = TaskCompletionSource<unit>(TaskCreationOptions.RunContinuationsAsynchronously)
            let mirror =
                Mirror(fun () ->
                    async {
                        entered.TrySetResult() |> ignore
                        do! release.Task |> Async.AwaitTask
                        return Ok ()
                    })
            let later = now.AddMinutes 5.
            let start at =
                Server.LeaveYnab.leaveYnabWith connect mirror.Run withMoney month at true |> Async.StartAsTask
            let one = start now
            Expect.isTrue (entered.Task.Wait(TimeSpan.FromSeconds 10.)) "der erste Aufruf ist beim Spiegel"
            let two = start later
            Expect.isTrue
                (SpinWait.SpinUntil((fun () -> two.IsCompleted || Server.LeaveYnab.LeaveYnabGuard.waitingCount () > 0), TimeSpan.FromSeconds 10.))
                "der zweite Aufruf wartet oder ist fertig"
            release.SetResult()
            Expect.equal mirror.Runs 1 "ein Spiegel-Lauf"
            Expect.equal (fst (switched one.Result)) now "der erste schaltet um"
            Expect.equal two.Result (Ok (AlreadyWithoutYnab now)) "der zweite sieht „schon gesetzt“ mit dem ersten Zeitpunkt"
            Expect.equal (since connect) (Some nowText) "einmal gesetzt"

        testCase "läuft ein Befehl der Seite Kategorien gleichzeitig, endet das Umschalten ohne Hänger und beide Ergebnisse sind gespeichert" <| fun () ->
            let anchor, connect = filledDb ()
            use _ = anchor
            let entered = TaskCompletionSource<unit>(TaskCreationOptions.RunContinuationsAsynchronously)
            let release = TaskCompletionSource<unit>(TaskCreationOptions.RunContinuationsAsynchronously)
            let blockingFigures () =
                async {
                    entered.TrySetResult() |> ignore
                    do! release.Task |> Async.AwaitTask
                    return! withMoney ()
                }
            let command =
                Categories.setCategoryActiveWith connect blockingFigures month now { CategoryId = internet; Active = false }
                |> Async.StartAsTask
            Expect.isTrue (entered.Task.Wait(TimeSpan.FromSeconds 10.)) "der Befehl der Seite hält die Sperre"
            let switching = Server.LeaveYnab.leaveYnabWith connect (okMirror ()).Run withMoney month now false |> Async.StartAsTask
            Expect.isTrue
                (SpinWait.SpinUntil((fun () -> switching.IsCompleted || Categories.CategoryCommandGuard.waitingCount () > 0), TimeSpan.FromSeconds 10.))
                "das Umschalten wartet oder ist fertig"
            // Solange der Befehl die Sperre hält, ist das Umschalten nicht fertig und hat nichts geschrieben. `waitingCount`
            // ist prozessweit: steht gerade ein Befehl eines anderen Tests an der Sperre, endet das Warten oben früher.
            // Die Prüfungen hier werden dadurch nie falsch rot (ohne Freigabe kommt das Umschalten nicht an der Sperre
            // vorbei), höchstens trifft der Fall seltener den wartenden Zustand. Eine gemeinsame Gruppe mit allen Nutzern
            // der Sperre (Kategorie-Befehle in acht Testdateien) stünde dafür nicht im Verhältnis.
            Expect.isFalse switching.IsCompleted "das Umschalten wartet auf den Befehl"
            Expect.isNone (since connect) "noch nichts gesetzt"
            Expect.isFalse ((layout connect).Deactivated.Contains miete) "noch nichts deaktiviert"
            release.SetResult()
            Expect.isTrue (command.Wait(TimeSpan.FromSeconds 10.)) "der Befehl endet"
            Expect.isTrue (switching.Wait(TimeSpan.FromSeconds 10.)) "das Umschalten endet"
            Expect.equal command.Result (Ok ()) "Internet deaktiviert"
            Expect.isOk switching.Result "umgeschaltet"
            let layout = layout connect
            Expect.isTrue (layout.Deactivated.Contains internet && layout.Deactivated.Contains miete) "beide gespeichert"
            Expect.equal (since connect) (Some nowText) "gesetzt"
    ]

/// Eine Kategorie der Liste für die Tabelle unten: Art, ausgeblendet und gelöscht wählbar.
let private entryOf (groupId: Guid option) (name: string) (kind: CategoryList.CategoryKind) (hidden: bool) (deleted: bool) : CategoryList.ListedCategory =
    { Id = YnabCategoryId (Guid.NewGuid())
      GroupId = groupId
      Name = name
      Kind = kind
      Position = 0
      HiddenInYnab = hidden
      DeletedInYnab = deleted }

let private groupOf (name: string) (hidden: bool) (deleted: bool) (categories: CategoryList.ListedCategory list) : CategoryList.CategoryListGroup =
    { Group = { Id = Guid.NewGuid(); Name = name; Position = 0; HiddenInYnab = hidden; DeletedInYnab = deleted }
      Categories = categories }

[<Tests>]
let hiddenInYnabToDeactivateTests =
    // Review zu ynab-sync-f21nv (review-tests 3): was beim Umschalten deaktiviert wird, rein auf der Liste.
    testList "Umschalten auf „ohne YNAB“: was deaktiviert wird" [
        testCase "nur ausgeblendete, nicht gelöschte, normale und noch aktive; nie die interne Gruppe und „Credit Card Payments“, Kategorien ohne Gruppe am Ende" <| fun () ->
            let kept = entryOf None "Ausgeblendet" CategoryList.Normal true false
            let visible = entryOf None "Sichtbar" CategoryList.Normal false false
            let deleted = entryOf None "Gelöscht" CategoryList.Normal true true
            let readyToAssign = entryOf None "Inflow: Ready to Assign" CategoryList.ReadyToAssign true false
            let otherInternal = entryOf None "Intern" CategoryList.OtherInternal true false
            let already = entryOf None "Schon deaktiviert" CategoryList.Normal true false
            let inCard = entryOf None "Karte" CategoryList.Normal true false
            let inInternal = entryOf None "In intern" CategoryList.Normal true false
            let loose = entryOf None "Ohne Gruppe" CategoryList.Normal true false
            let normal = groupOf "Wohnen" false false [ kept; visible; deleted; readyToAssign; otherInternal; already ]
            let hiddenGroup = groupOf "Alt" true false []
            let deletedGroup = groupOf "Weg" true true []
            let doneGroup = groupOf "Schon aus" true false []
            let cards = groupOf Server.YnabClient.CreditCardPaymentsGroupName true false [ inCard ]
            let internalGroup = groupOf internalMasterGroupName true false [ inInternal ]
            let list : CategoryList.CategoryList =
                { Groups = [ normal; hiddenGroup; deletedGroup; doneGroup; cards; internalGroup ]; Ungrouped = [ loose ] }
            let layout =
                { emptyCategoryLayout with
                    Deactivated = Set.ofList [ (let (YnabCategoryId id) = already.Id in id) ]
                    DeactivatedGroups = Set.ofList [ doneGroup.Group.Id ] }
            let groups, categories = Categories.hiddenInYnabToDeactivate layout list
            Expect.equal (groups |> List.map (fun g -> g.Group.Name)) [ "Alt" ] "nur die ausgeblendete, aktive Gruppe"
            Expect.equal (categories |> List.map (fun c -> c.Name)) [ "Ausgeblendet"; "Ohne Gruppe" ] "nur normale, ausgeblendete, aktive, ohne Gruppe am Ende"
    ]

[<Tests>]
let leaveYnabApiTests =
    // Review zu ynab-sync-f21nv (review-tests 5): der API-Adapter bestimmt den laufenden Monat nach Berliner Kalender.
    // Am 31.01. um 23:30 UTC ist in Berlin schon Februar. Gegenprobe: `TimeZoneInfo.Utc` statt Berlin, dann zählt der
    // Januar, in dem Miete leer ist, und Miete wird deaktiviert. Eigenes Jahr 3998, damit `MonthGuard` keinen Monat mit
    // anderen Tests teilt.
    testList "Umschalten auf „ohne YNAB“: API-Adapter" [
        testCase "kurz vor Mitternacht UTC am Monatsende prüft das Umschalten das Verfügbar des Berliner Folgemonats" <| fun () ->
            let anchor, connect = filledDb ()
            use _ = anchor
            takeOver connect "3998-01-01" [ miete, "Miete", 0m, 0m; strom, "Strom", 0m, 0m ]
            takeOver connect "3998-02-01" [ miete, "Miete", 0m, 20m; strom, "Strom", 0m, 0m ]
            let ledger : CommandHandlers.LedgerActivityPort =
                { LoadMonthlyActivity = fun _ _ -> async { return Map.empty }
                  LoadFirstEntryDate = fun () -> async { return None } }
            let berlin = TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin"
            let at = DateTime(3998, 1, 31, 23, 30, 0, DateTimeKind.Utc)
            let result =
                Server.Api.leaveYnabApiWith connect (fun () -> async { return Ok () }) ledger (fun () -> at) berlin false |> run
            let _, stayed = switched result
            Expect.equal
                (stayed |> List.map (fun s -> s.Name, s.Reason))
                [ "Miete", "Miete hat noch 20,00 €. Erst verschieben, dann deaktivieren." ]
                "Miete bleibt mit dem Verfügbar des Februars"
            Expect.isTrue ((layout connect).Deactivated.Contains strom) "Strom ist im Februar leer und deaktiviert"
    ]
