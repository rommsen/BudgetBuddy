module LedgerBackgroundRefreshTests

// ledger-ct3cx: Nach einem Spiegel-Lauf (auch dem automatischen beim Öffnen oder Zurückholen der App),
// nach einem Abruf und nach „Rückgängig“ auf ein Verwerfen baute das Kassenbuch die Liste neu auf:
// Skeleton, Sprung nach oben, Auswahl und nachgeladene Seiten weg. Jetzt lädt die Liste im Hintergrund
// nach: derselbe Ausschnitt ab Zeile 0, die Antwort ersetzt die Zeilen, die Auswahl wird auf die noch
// vorhandenen Buchungen beschnitten. Alles über das echte `update`; die Abfragen selbst fasst kein Test
// an (der Remoting-Proxy wirft unter .NET), dafür die reinen Funktionen `pageRequest`, `refreshRequest`
// und `entriesRefreshAnswer`, die dieselben Zweige benutzen.

open System
open Expecto
open Shared.Domain
open Types
open Components.Ledger.Types

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

let private accountId = Guid.Parse "0195ac70-0000-7000-8000-000000000001"
let private otherAccountId = Guid.Parse "0195ac70-0000-7000-8000-000000000002"

let private accountsView : LedgerAccountsView = {
    Accounts =
        [ { Id = accountId; Name = "Giro"; Kind = LedgerBankAccount; OnBudget = true; YnabAccountId = None; Closed = false }
          { Id = otherAccountId; Name = "Tagesgeld"; Kind = LedgerBankAccount; OnBudget = true; YnabAccountId = None; Closed = false } ]
    DefaultAccountId = Some otherAccountId
}

/// Zeile n mit dem Betrag `amount`; ungerade n sind zu prüfen.
let private entryWith (n: int) (amount: decimal) : LedgerEntryView =
    { LedgerSelectionTests.entryOf n amount (n % 2 = 1) false with AccountId = accountId }

let private entry (n: int) : LedgerEntryView = entryWith n (-10m * decimal n)

let private idOf (n: int) = (entry n).Id

let private sumOf (rows: LedgerEntryView list) = rows |> List.sumBy (fun e -> e.Amount.Amount)

let private pageOf (rows: LedgerEntryView list) (total: int) (totalAmount: decimal) : LedgerEntryPage = {
    Entries = rows
    TotalCount = total
    TotalAmount = eur totalAmount
    DeletedCount = 0
    NeedsReviewCount = 7
    QuestionCounts = countsOf [ lenaUser.Id, 3 ]
    WithoutCategoryCount = 0
}

/// Ein Kassenbuch auf dem Giro mit `rows` geladen, Treffer `total`, `nextPage` Seiten geladen.
let private loadedModel (rows: LedgerEntryView list) (total: int) (nextPage: int) : Model =
    let model, _ = Components.Ledger.State.init ()
    { model with
        Accounts = Success accountsView
        SelectedFilter = Some (OneAccount accountId)
        Entries = Success rows
        NextPage = nextPage
        TotalCount = total
        TotalAmount = eur (sumOf rows)
        HasMoreEntries = List.length rows < total
        NeedsReviewCount = 1
        QuestionCounts = Map.empty }

let private update msg model = Components.Ledger.State.update msg model

/// Sammelt die Nachrichten eines Cmd ein (nur `Cmd.ofMsg`/`Cmd.batch`, kein Proxy).
let private dispatched (cmd: Elmish.Cmd<'msg>) : 'msg list =
    let collected = ResizeArray<'msg>()
    cmd |> List.iter (fun effect -> effect collected.Add)
    List.ofSeq collected


/// Startet das Nachladen und gibt das Modell samt der Antwort-Funktion der Abfrage zurück, so wie
/// `RunRefreshEntries` sie bindet.
let private startRefresh (model: Model) : Model * (Result<LedgerEntryPage, string> -> Msg) =
    let started, cmd, _ = update RefreshEntries model
    Expect.equal (dispatched cmd) [ RunRefreshEntries ] "das Nachladen setzt seine Abfrage ab"
    match Components.Ledger.State.refreshRequest started with
    | Some (_, answer) -> started, answer
    | None -> failtest "keine Abfrage zum Nachladen"

let private idsOf (model: Model) =
    model.Entries |> RemoteData.withDefault [] |> List.map (fun e -> e.Id)

[<Tests>]
let refreshTests =
    testList "Kassenbuch: Nachladen im Hintergrund" [

        // Regression ledger-ct3cx: vor dem Fix schickte der Spiegel-Lauf `LoadAccounts`, dessen Antwort
        // `resetEntries` und `LoadEntries` setzte. Liste auf Skeleton, Auswahl und Seite 2 weg. Seit ynab-sync-km6rx
        // startet der Client keinen Spiegel-Lauf mehr; geprüft bleibt das Nachladen der Konten im Hintergrund.
        test "Konten im Hintergrund nachladen behält Liste, Auswahl, Auswahl-Modus und nachgeladene Seiten" {
            let rows = [ for n in 1..150 -> entry n ]
            let model =
                { loadedModel rows 150 2 with
                    SelectionMode = true
                    Selection = Picked (Set.ofList [ idOf 3; idOf 120 ]) }
            let afterMirror, _, _ = update RefreshAccounts model
            let after, cmd, _ = update (AccountsRefreshed (afterMirror.AccountsGeneration, Ok accountsView)) afterMirror
            Expect.equal after.Entries model.Entries "dieselben Zeilen, kein Skeleton"
            Expect.equal after.Selection model.Selection "die Auswahl bleibt"
            Expect.isTrue after.SelectionMode "der Auswahl-Modus bleibt"
            Expect.equal after.NextPage 2 "die nachgeladene Seite bleibt"
            let msgs = dispatched cmd
            Expect.contains msgs RefreshEntries "im Hintergrund nachladen"
            Expect.isFalse (List.contains LoadEntries msgs) "kein Neuaufbau"
            Expect.isFalse (List.contains (RunLoadEntriesPage 0) msgs) "keine Abfrage der Seite 0"
        }

        test "Das Nachladen fragt dieselbe Filterung und Sortierung ab Zeile 0 ab, so viele Zeilen wie geladen sind" {
            let model =
                { loadedModel [ for n in 1..199 -> entry n ] 300 2 with
                    LocallyRemoved = 1
                    OnlyNeedsReview = true
                    Sort = { Field = SortByAmount; Direction = SortAsc } }
            let started, _ = startRefresh model
            match Components.Ledger.State.refreshRequest started with
            | Some (query, _) ->
                let page = Components.Ledger.State.buildPageQuery model (Components.Ledger.Types.OneAccount accountId) 0
                Expect.equal query { page with PageSize = 2 * pageSize; LocallyRemoved = 0 } "Seite 0, zwei Seiten groß, ohne Abzug"
            | None -> failtest "keine Abfrage"
        }

        test "Die Antwort ersetzt die Zeilen in der Reihenfolge des Servers und beschneidet die Auswahl" {
            // A, B, C, D geladen, gewählt B und C, Fokus auf D. Antwort: E (neu), A (Betrag geändert), C.
            let a, b, c, d, e = entry 1, entry 2, entry 3, entry 4, entry 5
            let changedA = { a with Amount = eur -99m }
            let model =
                { loadedModel [ a; b; c; d ] 4 1 with
                    SelectionMode = true
                    Selection = Picked (Set.ofList [ b.Id; c.Id ])
                    SelectionAnchor = Some b.Id
                    FocusedRow = Some d.Id }
            let started, answer = startRefresh model
            let rows = [ e; changedA; c ]
            let after, _, _ = update (answer (Ok (pageOf rows 3 -200m))) started
            match after.Entries with
            | Success loaded ->
                Expect.equal (loaded |> List.map (fun r -> r.Id)) [ e.Id; a.Id; c.Id ] "E, A, C"
                Expect.equal (loaded |> List.find (fun r -> r.Id = a.Id)).Amount (eur -99m) "A mit neuem Betrag"
            | other -> failtestf "Erwartet Success, war %A" other
            Expect.equal after.Selection (Picked (Set.singleton c.Id)) "gewählt ist nur noch C"
            Expect.isTrue after.SelectionMode "der Auswahl-Modus bleibt"
            Expect.equal after.SelectionAnchor None "der Anker gehörte zu B, das fehlt"
            Expect.equal after.FocusedRow (reconcileFocus rows (Some d.Id)) "der Fokus folgt reconcileFocus"
            Expect.equal after.TotalCount 3 "Trefferzahl aus der Antwort"
            Expect.equal after.TotalAmount (eur -200m) "Summe aus der Antwort"
            Expect.equal after.NeedsReviewCount 7 "„Zu prüfen (n)“ aus der Antwort"
            Expect.equal after.QuestionCounts (countsOf [ lenaUser.Id, 3 ]) "„An Lena (n)“ aus der Antwort"
            Expect.isFalse (refreshRunning after) "das Nachladen ist fertig"
        }

        test "Ist „alle“ gewählt, fällt eine verschwundene Ausnahme weg und neue Buchungen gehören zur Auswahl" {
            let a, b, c, d, e = entry 1, entry 2, entry 3, entry 4, entry 5
            let model =
                { loadedModel [ a; b; c; d ] 4 1 with
                    SelectionMode = true
                    Selection = AllExcept (Set.singleton b.Id) }
            let started, answer = startRefresh model
            let after, _, _ = update (answer (Ok (pageOf [ e; a; c ] 3 -90m))) started
            Expect.equal after.Selection (AllExcept Set.empty) "die Ausnahme B fällt weg, die Auswahl bleibt „alle“"
            let totals = selectionTotals after
            Expect.equal totals.Count 3 "Zahl aus der neuen Trefferzahl, E gehört dazu"
            Expect.equal totals.Amount (eur -90m) "Summe aus der neuen Summe"
            Expect.isTrue (isSelected after.Selection e.Id) "E ist gewählt"
        }

        // Regression Verifier-FAIL ledger-ct3cx Iteration 1: die Antwort umfasst nur das Fenster der
        // geladenen Seiten. Schob eine neue Buchung oben die letzte Zeile hinaus, fiel deren Ausnahme
        // weg, und „Geprüft für die Auswahl“ traf die abgewählte Buchung.
        test "Unter „alle“ bleibt eine Ausnahme, die das Nachladen aus dem Fenster schiebt" {
            let rows = [ for n in 1..100 -> entry n ]
            let model =
                { loadedModel rows 150 1 with
                    SelectionMode = true
                    Selection = AllExcept (Set.singleton (idOf 100)) }
            let started, answer = startRefresh model
            let pushed = entry 1000 :: [ for n in 1..99 -> entry n ]
            let after, _, _ = update (answer (Ok (pageOf pushed 151 -1m))) started
            Expect.equal after.Selection (AllExcept (Set.singleton (idOf 100))) "die Ausnahme 100 bleibt"
            match Components.Ledger.State.reviewMarkBatchSelection after with
            | Some (BatchAllExcept (_, excluded)) -> Expect.equal excluded [ idOf 100 ] "der Stapel-Auftrag nimmt 100 aus"
            | other -> failtestf "Erwartet BatchAllExcept, war %A" other
        }

        test "Eine gewählte Zeile, die das Nachladen aus dem Fenster schiebt, bleibt gewählt" {
            let rows = [ for n in 1..100 -> entry n ]
            let model =
                { loadedModel rows 150 1 with
                    SelectionMode = true
                    Selection = Picked (Set.ofList [ idOf 3; idOf 100 ]) }
            let started, answer = startRefresh model
            let pushed = entry 1000 :: [ for n in 1..99 -> entry n ]
            let after, _, _ = update (answer (Ok (pageOf pushed 151 -1m))) started
            Expect.equal after.Selection (Picked (Set.ofList [ idOf 3; idOf 100 ])) "3 und 100 bleiben gewählt"
        }

        test "Ein offenes Detail bekommt den neuen Stand seiner Buchung, bleibt offen und lädt seine Historie neu" {
            let a, b = entry 1, entry 2
            let changedA = { a with Memo = Some "neu" }
            let model = { loadedModel [ a; b ] 2 1 with DetailFor = Some a; FocusedRow = Some a.Id }
            let started, answer = startRefresh model
            let after, cmd, _ = update (answer (Ok (pageOf [ changedA; b ] 2 -30m))) started
            Expect.equal after.DetailFor (Some changedA) "der neue Stand im Detail"
            Expect.contains (dispatched cmd) (LoadHistory a.Id) "die Historie lädt neu"
        }

        test "Fehlt die Buchung des offenen Details in der Antwort, bleibt es mit dem bisherigen Stand offen" {
            let a, b = entry 1, entry 2
            let model = { loadedModel [ a; b ] 2 1 with DetailFor = Some a }
            let started, answer = startRefresh model
            let after, _, _ = update (answer (Ok (pageOf [ b ] 1 -20m))) started
            Expect.equal after.DetailFor (Some a) "das Detail bleibt offen, alter Stand"
        }

        test "Das Nachladen beendet ausgegraute Zeilen, veraltete Reihenfolge und lokal entfernte Zeilen" {
            let a, b, c = entry 1, entry 2, entry 3
            let model =
                { loadedModel [ a; b; c ] 250 1 with
                    FilteredOut = Set.singleton b.Id
                    OrderStale = true
                    LocallyRemoved = 1 }
            let started, answer = startRefresh model
            let after, _, _ = update (answer (Ok (pageOf [ for n in 1..100 -> entry n ] 250 -1m))) started
            Expect.isEmpty after.FilteredOut "keine ausgegrauten Zeilen"
            Expect.isFalse after.OrderStale "die Reihenfolge ist die des Servers"
            Expect.equal after.LocallyRemoved 0 "nichts mehr lokal entfernt"
            let more, cmd, _ = update LoadMoreEntries after
            Expect.equal (dispatched cmd) [ RunLoadEntriesPage 1 ] "„Weitere laden“ fragt die nächste Seite"
            match Components.Ledger.State.pageRequest more 1 with
            | Some (query, _) ->
                Expect.equal (query.Page, query.PageSize, query.LocallyRemoved) (1, pageSize, 0) "Versatz NextPage * pageSize ohne Abzug"
            | None -> failtest "keine Abfrage"
        }

        test "Scheitert das Nachladen, bleibt die Liste mit Auswahl stehen und eine Warnung nennt den Grund" {
            let a, b = entry 1, entry 2
            let model = { loadedModel [ a; b ] 2 1 with SelectionMode = true; Selection = Picked (Set.singleton a.Id) }
            let started, answer = startRefresh model
            let after, _, external = update (answer (Error "keine Verbindung")) started
            Expect.equal after.Entries model.Entries "die Liste bleibt"
            Expect.equal after.Selection model.Selection "die Auswahl bleibt"
            Expect.isFalse (refreshRunning after) "das Nachladen ist zu Ende"
            Expect.equal
                external
                (PostFeedback
                    { Tone = FeedbackWarning
                      Action = "Liste nicht aktualisiert"
                      Detail = Some "keine Verbindung"
                      Act = Some { Label = "Erneut"; Kind = RetryRefreshEntries } })
                "gelb mit Erneut (ledger-gwr9j)"
            match State.toastActionMsg RetryRefreshEntries with
            | State.LedgerMsg RefreshEntries -> ()
            | other -> failtestf "„Erneut“ lädt die Liste nach, war %A" other
        }

        test "Eine Antwort nach einem Filterwechsel oder einem späteren Nachladen wird verworfen" {
            let a, b = entry 1, entry 2
            let model = loadedModel [ a; b ] 2 1
            let started, answer = startRefresh model
            let filtered, _, _ = update ToggleOnlyNeedsReview started
            let afterFilter, _, _ = update (answer (Ok (pageOf [ b ] 1 -20m))) filtered
            Expect.equal afterFilter.Entries Loading "die Antwort gehört zum alten Filter"
            let again, _ = startRefresh started
            let afterSecond, _, _ = update (answer (Ok (pageOf [ b ] 1 -20m))) again
            Expect.equal afterSecond.Entries model.Entries "die Antwort des ersten Nachladens zählt nicht mehr"
        }

        // Regression Review a3f7eb1d..982bdf79 (ledger-ct3cx): ein Einzelbefehl zwischen Start und Antwort zählte
        // keine Generation hoch. Die spätere Antwort mit dem Stand vor dem Befehl setzte die Zeile wieder auf
        // „zu prüfen“ und „Zu prüfen (n)“ auf den alten Zähler.
        test "Ändert ein Einzelbefehl eine Zeile, während das Nachladen läuft, verwirft die Liste die ältere Antwort und fragt neu" {
            let a, b = entry 1, entry 2
            let model = loadedModel [ a; b ] 2 1
            let started, answer = startRefresh model
            let marking, markCmd, _ = update (StartSetReviewMark (a.Id, Reviewed)) started
            Expect.equal (dispatched markCmd) [ RunSetReviewMark (a.Id, Reviewed) ] "der Prüfvermerk geht los"
            let outcome : ReviewMarkOutcome = {
                Previous = { IsApproved = false; ClearedState = ReviewUncleared }
                Change = ReviewMarkChanged
            }
            let marked, _, _ = update (ReviewMarkSet (a.Id, Reviewed, Ok outcome)) marking
            Expect.equal marked.NeedsReviewCount 0 "der Zähler folgt dem Prüfvermerk"
            // Die Antwort wurde vor dem Prüfvermerk gelesen: A ist dort noch zu prüfen.
            let after, cmd, _ = update (answer (Ok (pageOf [ a; b ] 2 -30m))) marked
            Expect.equal after.Entries marked.Entries "die Zeilen bleiben beim neueren Stand"
            Expect.equal after.NeedsReviewCount 0 "der Zähler bleibt beim neueren Stand"
            Expect.equal (dispatched cmd) [ RefreshEntries ] "das Nachladen fragt neu"
            let again, againCmd, _ = update RefreshEntries after
            Expect.equal (dispatched againCmd) [ RunRefreshEntries ] "eine neue Abfrage geht los"
            Expect.isTrue (refreshRunning again) "das neue Nachladen läuft"
        }

        test "Ohne Einzelbefehl trägt die Antwort ihren Stand ein, auch wenn ein Befehl noch sendet" {
            // Intakt-Fall: ein laufender Befehl ändert die Zeilen noch nicht, die Antwort zählt; seine
            // spätere Antwort setzt die Zeile relativ zum dann geladenen Stand.
            let a, b = entry 1, entry 2
            let changedB = { b with Memo = Some "neu" }
            let model = loadedModel [ a; b ] 2 1
            let started, answer = startRefresh model
            let marking, _, _ = update (StartSetReviewMark (a.Id, Reviewed)) started
            let after, cmd, _ = update (answer (Ok (pageOf [ a; changedB ] 2 -30m))) marking
            Expect.equal after.Entries (Success [ a; changedB ]) "der neue Stand steht in der Liste"
            Expect.isEmpty (dispatched cmd) "kein zweites Nachladen"
            let outcome : ReviewMarkOutcome = {
                Previous = { IsApproved = false; ClearedState = ReviewUncleared }
                Change = ReviewMarkChanged
            }
            let marked, _, _ = update (ReviewMarkSet (a.Id, Reviewed, Ok outcome)) after
            Expect.equal marked.NeedsReviewCount 6 "der Zähler aus der Antwort, um A vermindert"
            Expect.isFalse (marked.Entries |> RemoteData.withDefault [] |> List.find (fun e -> e.Id = a.Id)).NeedsReview "A geprüft"
        }

        test "Ohne geladene Liste baut das Nachladen neu auf" {
            let model = { loadedModel [] 0 0 with Entries = NotAsked }
            let after, cmd, _ = update RefreshEntries model
            Expect.equal after.Entries Loading "Neuaufbau"
            Expect.equal (dispatched cmd) [ RunLoadEntriesPage 0 ] "genau eine Abfrage der Seite 0"
        }

        test "Läuft „Weitere laden“, wartet das Nachladen auf dessen Antwort" {
            let rows = [ for n in 1..100 -> entry n ]
            let model = { loadedModel rows 250 1 with ListActivity = LoadingMorePage }
            let waiting, cmd, _ = update RefreshEntries model
            Expect.isEmpty (dispatched cmd) "noch keine Abfrage"
            let page = pageOf [ for n in 101..200 -> entry n ] 250 -1m
            let answered, cmd, _ = update ((Components.Ledger.State.entriesPageAnswer waiting 1) (Ok page)) waiting
            Expect.equal answered.NextPage 2 "die Seite hängt an"
            Expect.equal (dispatched cmd) [ RefreshEntries ] "danach lädt der ganze Ausschnitt nach"
        }

        test "Während des Nachladens ruht „Weitere laden“" {
            let model = loadedModel [ for n in 1..100 -> entry n ] 250 1
            let started, _ = startRefresh model
            let after, cmd, _ = update LoadMoreEntries started
            Expect.isEmpty (dispatched cmd) "keine weitere Seite aus dem alten Ausschnitt"
            Expect.isFalse (nextPageLoading after) "nichts läuft"
        }

        // Regression ledger-k4n2s Punkt 63: „Rückgängig“ auf ein Verwerfen außerhalb des Durchgehens lud
        // die Liste nicht nach, die Buchung blieb unsichtbar.
        test "Rückgängig auf ein Verwerfen außerhalb des Durchgehens lädt die Liste im Hintergrund nach" {
            let a = entry 1
            let model = { loadedModel [ a ] 1 1 with RestoringDuplicates = Set.singleton (idOf 9) }
            let after, cmd, _ = update (DiscardedDuplicateRestored (idOf 9, Ok ())) model
            Expect.contains (dispatched cmd) RefreshEntries "die Liste lädt im Hintergrund nach"
            Expect.isFalse (after.RestoringDuplicates.Contains (idOf 9)) "die Sperre endet"
        }
    ]

// ============================================
// Gewählte Buchungen außerhalb des geladenen Fensters (ledger-fp4wn)
// ============================================

/// 100 Zeilen geladen (Treffer 150), 3 und 100 per Klick aufs Kästchen gewählt, dann schiebt das Nachladen
/// eine neue Buchung oben hinein und 100 aus dem Fenster. Die Auswahl entsteht über das echte `update`.
let private pickedThenPushedOut (row100: LedgerEntryView) : Model =
    let rows = [ for n in 1..99 -> entry n ] @ [ row100 ]
    let model = loadedModel rows 150 1
    let picked, _, _ = update (ClickRowCheckbox (idOf 3, false)) model
    let picked, _, _ = update (ClickRowCheckbox (idOf 100, false)) picked
    let started, answer = startRefresh picked
    let pushed = entry 1000 :: [ for n in 1..99 -> entry n ]
    let after, _, _ = update (answer (Ok (pageOf pushed 151 -1m))) started
    after

/// Die Antwort eines weiteren Nachladens mit `rows` im Fenster.
let private refreshWith (rows: LedgerEntryView list) (model: Model) : Model =
    let started, answer = startRefresh model
    let after, _, _ = update (answer (Ok (pageOf rows 151 -1m))) started
    after

[<Tests>]
let outsideWindowTests =
    testList "Kassenbuch: Auswahl außerhalb des geladenen Fensters" [

        // Regression ledger-fp4wn: unter `Picked` zählte `selectionTotals` nur geladene Zeilen. Rutschte eine
        // gewählte Buchung beim Nachladen aus dem Fenster, zeigte die Leiste „1 ausgewählt“, „Geprüft“ traf
        // aber beide.
        test "Zwei gewählt, eine rutscht aus dem Fenster: die Leiste zeigt 2 ausgewählt und die Summe beider" {
            let after = pickedThenPushedOut (entry 100)
            let totals = selectionTotals after
            Expect.equal (selectionBarCountText totals.Count) "2 ausgewählt" "beide gezählt"
            Expect.equal totals.Amount (eur -1030m) "-30 und -1000"
        }

        test "Der Betrag einer nicht geladenen gewählten Buchung kommt aus ihrem letzten geladenen Stand" {
            let out = pickedThenPushedOut (entry 100)
            // 100 kommt mit neuem Betrag zurück ins Fenster (Treffer aus dem Spiegel-Lauf) …
            let back = refreshWith ([ for n in 1..99 -> entry n ] @ [ entryWith 100 -555m ]) out
            Expect.equal (selectionTotals back).Amount (eur -585m) "geladen: der neue Betrag"
            // … und rutscht wieder hinaus: die Summe behält den neuen Stand.
            let outAgain = refreshWith (entry 1000 :: [ for n in 1..99 -> entry n ]) back
            let totals = selectionTotals outAgain
            Expect.equal totals.Count 2 "beide gezählt"
            Expect.equal totals.Amount (eur -585m) "-30 und der zuletzt geladene Betrag -555"
        }

        test "Eine gelöschte gewählte Buchung außerhalb des Fensters zählt mit, aber nicht in die Summe" {
            let after = pickedThenPushedOut { entry 100 with Removal = Some RemovedDeleted }
            let totals = selectionTotals after
            Expect.equal totals.Count 2 "beide gezählt"
            Expect.equal totals.Amount (eur -30m) "nur 3"
        }

        test "Die Zusammenfassung nennt die nicht geladenen als Zeile unter den geladenen" {
            let after = pickedThenPushedOut (entry 100)
            let loaded = selectedEntries after
            Expect.equal (loaded |> List.map (fun e -> e.Id)) [ idOf 3 ] "gelistet ist die geladene"
            Expect.equal
                (Components.Ledger.View.selectionSummaryNote after.Selection (selectionTotals after).Count (List.length loaded))
                (Some "und 1 weitere, gerade nicht in der Liste")
                "der Rest als Zeile"
            let allLoaded = refreshWith ([ for n in 1..100 -> entry n ]) after
            Expect.isNone
                (Components.Ledger.View.selectionSummaryNote
                    allLoaded.Selection
                    (selectionTotals allLoaded).Count
                    (List.length (selectedEntries allLoaded)))
                "alle geladen: keine Zeile"
        }

        // ledger-fp4wn, Entscheidung Roman: unter `Picked` rechnet die Karte die nicht geladenen mit, damit Ausgaben,
        // Einnahmen und Kategorien zur Summe passen.
        test "Ausgaben und Einnahmen der Zusammenfassung ergeben die Summe, auch mit einer gewählten Buchung außerhalb des Fensters" {
            let after = pickedThenPushedOut (entryWith 100 250m)
            let summary = Components.Ledger.View.selectionSummaryFor after
            Expect.equal summary.Outflows -30m "Ausgaben: 3"
            Expect.equal summary.Inflows 250m "Einnahmen: 100 aus dem gemerkten Stand"
            Expect.equal (eur (summary.Outflows + summary.Inflows)) (selectionTotals after).Amount "passt zur Summe 220"
            Expect.equal summary.Count 2 "beide in der Karte"
        }

        test "Die Kategorie einer nicht geladenen gewählten Buchung steht mit ihrem Betrag unter Nach Kategorie" {
            let after =
                pickedThenPushedOut
                    { entry 100 with
                        CategoryName = Some "Lebensmittel"
                        CategoryId = Some (Guid.Parse "0195ac70-0000-7000-8000-0000000000c1")
                        CategoryGroupName = Some "Alltag" }
            let lines =
                (Components.Ledger.View.selectionSummaryFor after).ByCategory
                |> List.map (fun line -> line.Label, line.Amount, line.Tone = Client.DesignSystem.MultiSelect.SummaryNeedsYou)
            Expect.equal lines [ "Alltag: Lebensmittel", -1000m, false; "ohne Kategorie", -30m, true ] "beide Kategorien"
        }

        test "Davon zu prüfen zählt eine nicht geladene gewählte Buchung mit" {
            // 3 ist zu prüfen (ungerade), 100 bekommt den Vermerk ausdrücklich.
            let after = pickedThenPushedOut { entry 100 with NeedsReview = true }
            Expect.equal (Components.Ledger.View.selectionSummaryFor after).ToReview 2 "3 und 100"
        }

        // ledger-fp4wn, Fund des Verifiers: `selectionOffersWithdraw` sah unter `Picked` nur geladene Zeilen.
        test "Ist nur eine nicht geladene gewählte Buchung gefragt, bietet die Zusammenfassung Frage zurücknehmen an" {
            let asked = pickedThenPushedOut { entry 100 with OpenQuestion = Some (toLena (idOf 100)) }
            Expect.isTrue (Components.Ledger.View.selectionOffersWithdraw asked) "100 ist gefragt"
            let notAsked = pickedThenPushedOut (entry 100)
            Expect.isFalse (Components.Ledger.View.selectionOffersWithdraw notAsked) "keine gefragt"
        }

        test "Bleibt nur eine nicht geladene gewählt, gibt es kein Detail und die Leiste zeigt 1 ausgewählt" {
            let after = pickedThenPushedOut (entry 100)
            let one, _, _ = update (ClickRowCheckbox (idOf 3, false)) after
            Expect.equal one.Selection (Picked (Set.singleton (idOf 100))) "nur 100 gewählt"
            Expect.isNone (singleSelectedEntry one) "kein Detail"
            Expect.isNone one.DetailFor "kein offenes Detail"
            Expect.equal (Components.Ledger.View.desktopBarFor one) Components.Ledger.View.SingleSelectionBar "Leiste einer Buchung"
            Expect.equal (Components.Ledger.View.panelContentFor one) Components.Ledger.View.PanelEmpty "Panel ohne Detail"
            Expect.equal (selectionBarCountText (selectionTotals one).Count) "1 ausgewählt" "1 ausgewählt"
            Expect.equal (selectionTotals one).Amount (eur -1000m) "Betrag von 100"
        }

        test "Geprüft, Kategorie setzen, Lena fragen und Frage zurücknehmen schicken genau die gezählten Ids" {
            let after = pickedThenPushedOut (entry 100)
            let count = (selectionTotals after).Count
            let _, reviewCmd, _ = update StartReviewMarkBatch after
            match dispatched reviewCmd with
            | [ RunReviewMarkBatch (BatchPicked ids) ] ->
                Expect.equal (Set.ofList ids) (Set.ofList [ idOf 3; idOf 100 ]) "Geprüft: 3 und 100"
                Expect.equal (List.length ids) count "so viele, wie die Leiste zählt"
            | other -> failtestf "Erwartet RunReviewMarkBatch mit BatchPicked, war %A" other
            let _, categoryCmd, _ = update (StartCategoryBatch None) after
            match dispatched categoryCmd |> List.choose (function RunCategoryBatch (s, _) -> Some s | _ -> None) with
            | [ BatchPicked ids ] ->
                Expect.equal (Set.ofList ids) (Set.ofList [ idOf 3; idOf 100 ]) "Kategorie: 3 und 100"
                Expect.equal (List.length ids) count "so viele, wie die Leiste zählt"
            | other -> failtestf "Erwartet RunCategoryBatch mit BatchPicked, war %A" other
            for target in [ BatchAsk lenaUser; BatchWithdraw ] do
                let _, lenaCmd, _ = update (StartQuestionBatch target) { after with Users = withLena }
                match dispatched lenaCmd with
                | [ RunQuestionBatch (BatchPicked ids, sent) ] ->
                    Expect.equal sent target "dasselbe Ziel"
                    Expect.equal (Set.ofList ids) (Set.ofList [ idOf 3; idOf 100 ]) (sprintf "%A: 3 und 100" target)
                    Expect.equal (List.length ids) count "so viele, wie die Leiste zählt"
                | other -> failtestf "Erwartet RunQuestionBatch mit BatchPicked, war %A" other
        }

        test "Auswahl aufheben und Filterwechsel leeren die Auswahl samt den gemerkten Beträgen" {
            let after = pickedThenPushedOut (entry 100)
            let cleared, _, _ = update ClearSelection after
            Expect.isTrue (Map.isEmpty cleared.PickedRows) "aufgehoben: nichts gemerkt"
            Expect.equal (selectionTotals cleared).Count 0 "aufgehoben: keine Auswahl"
            let again, _, _ = update (ClickRowCheckbox (idOf 3, false)) cleared
            Expect.equal (selectionTotals again).Count 1 "Neuwahl zählt nur die neue"
            let switched, _, _ = update (SelectFilter (OneAccount otherAccountId)) after
            Expect.equal switched.Selection NoSelection "Filterwechsel: keine Auswahl"
            Expect.isTrue (Map.isEmpty switched.PickedRows) "Filterwechsel: nichts gemerkt"
        }
    ]

// ============================================
// Konten-Antwort nach dem Spiegel-Lauf: wann sie doch neu aufbaut
// ============================================

[<Tests>]
let accountsTests =
    testList "Kassenbuch: Konten nach dem Spiegel-Lauf" [

        test "Ohne geladene Liste baut die Konten-Antwort die Liste neu auf" {
            // Erster Spiegel-Lauf auf leerem Kassenbuch (ledger-kt0wq): die Konten entstehen erst im Lauf.
            let model, _ = Components.Ledger.State.init ()
            let after, cmd, _ = update (AccountsRefreshed (0, Ok accountsView)) model
            Expect.equal after.SelectedFilter (Some (OneAccount otherAccountId)) "die Vorauswahl gilt"
            Expect.equal after.Entries Loading "Neuaufbau"
            Expect.equal (dispatched cmd) [ RunLoadEntriesPage 0; LoadMonthFlow (Client.BerlinDate.today ()); LoadDepotViews ] "Seite 0, dazu die Monatssummen des Kontos (ledger-rd7gb) und die Depot-Ansichten (ledger-qj7tk)"
        }

        test "Nach PresetFilter steht die Liste auf Loading, die Konten-Antwort baut neu auf" {
            let model = loadedModel [ entry 1 ] 1 1
            let preset, _, _ = update (PresetFilter AllAccounts) model
            let after, cmd, _ = update (AccountsRefreshed (0, Ok accountsView)) preset
            Expect.equal after.SelectedFilter (Some AllAccounts) "der Filter bleibt"
            Expect.equal (dispatched cmd) [ RunLoadEntriesPage 0; LoadMonthFlow (Client.BerlinDate.today ()); LoadDepotViews ] "Seite 0, dazu die Monatssummen des Kontos (ledger-rd7gb) und die Depot-Ansichten (ledger-qj7tk)"
        }

        test "Nach PresetQuickFilter baut die Konten-Antwort neu auf" {
            let preset = Components.Ledger.State.presetQuickFilter PresetNeedsReview (loadedModel [ entry 1 ] 1 1)
            let _, cmd, _ = update (AccountsRefreshed (0, Ok accountsView)) preset
            Expect.equal (dispatched cmd) [ RunLoadEntriesPage 0; LoadMonthFlow (Client.BerlinDate.today ()); LoadDepotViews ] "Seite 0, dazu die Monatssummen des Kontos (ledger-rd7gb) und die Depot-Ansichten (ledger-qj7tk)"
        }

        test "Verschwindet das gewählte Konto, gilt die Vorauswahl und die Liste baut neu auf" {
            let model = { loadedModel [ entry 1 ] 1 1 with Selection = Picked (Set.singleton (idOf 1)) }
            let gone = { accountsView with Accounts = accountsView.Accounts |> List.filter (fun a -> a.Id <> accountId) }
            let after, cmd, _ = update (AccountsRefreshed (0, Ok gone)) model
            Expect.equal after.SelectedFilter (Some (OneAccount otherAccountId)) "die Vorauswahl"
            Expect.equal after.Entries Loading "Neuaufbau"
            Expect.equal after.Selection NoSelection "die Auswahl endet mit der Liste"
            Expect.equal (dispatched cmd) [ RunLoadEntriesPage 0; LoadMonthFlow (Client.BerlinDate.today ()); LoadDepotViews ] "Seite 0, dazu die Monatssummen des Kontos (ledger-rd7gb) und die Depot-Ansichten (ledger-qj7tk)"
        }

        test "Ohne Konto bleibt die Liste leer" {
            let model, _ = Components.Ledger.State.init ()
            let after, cmd, _ = update (AccountsRefreshed (0, Ok { Accounts = []; DefaultAccountId = None })) model
            Expect.equal after.Entries NotAsked "nichts zu laden"
            Expect.isEmpty (dispatched cmd) "keine Abfrage"
        }

        test "Der Seitenaufruf baut wie bisher neu auf" {
            // `pageLoadCmd Ledger` schickt `LoadAccounts`; dessen Antwort beginnt oben ohne Auswahl.
            let model = { loadedModel [ entry 1 ] 1 1 with Selection = Picked (Set.singleton (idOf 1)) }
            let after, cmd, _ = update (AccountsLoaded (0, Ok accountsView)) model
            Expect.equal after.Entries Loading "Neuaufbau"
            Expect.equal after.Selection NoSelection "ohne Auswahl"
            Expect.equal (dispatched cmd) [ RunLoadEntriesPage 0; LoadMonthFlow (Client.BerlinDate.today ()); LoadDepotViews ] "Seite 0, dazu die Monatssummen des Kontos (ledger-rd7gb) und die Depot-Ansichten (ledger-qj7tk)"
        }

        test "Die Seitenleiste zieht nachgeladene Konten mit" {
            let overview = State.syncNavAccounts (loadedModel [ entry 1 ] 1 1) (AccountsRefreshed (0, Ok accountsView)) Components.Overview.Types.init
            Expect.equal overview.Accounts (Success accountsView) "Konten"
        }
    ]

// ============================================
// Nachladen nach eigenen Aktionen (ledger-y8xrr)
// ============================================

/// Die neue Buchung aus „Buchung anlegen“.
let private createdEntry : LedgerEntryView = entryWith 2000 -7m

let private createdBooking : LedgerBookingCreated =
    { EntryId = createdEntry.Id; AccountName = "Giro" }

/// Die Antworten auf Romans eigene Aktionen, die die Liste nachladen. `Ok` je Aktion; die gelöschte bzw.
/// wiederhergestellte Buchung ist Buchung 120 auf der zweiten Seite.
let private ownActions : (string * Msg) list = [
    "Buchung anlegen", CaptureSubmitted (Ok createdBooking)
    "Rückgängig nach dem Anlegen", CapturedDiscarded (createdEntry.Id, Ok ())
    "Buchung löschen", EntryDeleteFinished (idOf 120, Ok ())
    "Rückgängig nach dem Löschen", EntryRestoreFinished (idOf 120, Ok ())
]

/// Ohne „Buchung anlegen“: dort lädt BB seit ledger-h5d5q auch nach einem Fehler nach, weil die Buchung nach verlorener
/// Antwort stehen kann (`LedgerCaptureClientTests`).
let private ownActionErrors : (string * Msg) list = [
    "Rückgängig nach dem Anlegen", CapturedDiscarded (createdEntry.Id, Error (Client.CallRefused "Netz weg"))
    "Buchung löschen", EntryDeleteFinished (idOf 120, Error (Client.CallRefused "Netz weg"))
    "Rückgängig nach dem Löschen", EntryRestoreFinished (idOf 120, Error (Client.CallRefused "Netz weg"))
    "Geprüft für die Auswahl", ReviewMarkBatchDone (Error (Client.CallRefused "Netz weg"))
]

/// Zwei Seiten geladen, Fokus auf Buchung 120 (zweite Seite).
let private twoPages () : Model =
    { loadedModel [ for n in 1..150 -> entry n ] 300 2 with FocusedRow = Some (idOf 120) }

/// „Geprüft“ für die Auswahl bei aktivem Chip unter „alle“: geändert sind die geladene Buchung 1 und
/// nie geladene Buchungen, also lädt die Liste nach (`applyReviewMarkBatch` meldet `reload`).
let private batchModel () : Model =
    { twoPages () with
        OnlyNeedsReview = true
        SelectionMode = true
        Selection = AllExcept (Set.singleton (idOf 3))
        BatchRunning = Some ReviewMarkBatchRun }

let private batchChange (id: Guid) : ReviewMarkBatchChange =
    { EntryId = id; Previous = { IsApproved = false; ClearedState = ReviewUncleared } }

let private batchOutcome (unloaded: bool) : ReviewMarkBatchOutcome =
    let ids = idOf 1 :: (if unloaded then [ for n in 500..510 -> (entry n).Id ] else [])
    { Changed = ids |> List.map batchChange; UnchangedCount = 0; FailedCount = 0; HeldCount = 0 }

let private expectRefreshed (label: string) (before: Model) (after: Model) (cmd: Elmish.Cmd<Msg>) =
    Expect.equal after.Entries before.Entries $"{label}: dieselben Zeilen, kein Skeleton"
    Expect.equal after.NextPage 2 $"{label}: die nachgeladene Seite bleibt"
    let msgs = dispatched cmd
    Expect.contains msgs RefreshEntries $"{label}: im Hintergrund nachladen"
    Expect.contains msgs LoadBalances $"{label}: Kontostände neu"
    Expect.isFalse (List.contains LoadEntries msgs) $"{label}: kein Neuaufbau"
    Expect.isFalse (List.contains (RunLoadEntriesPage 0) msgs) $"{label}: keine Abfrage der Seite 0"

[<Tests>]
let ownActionTests =
    testList "Kassenbuch: Nachladen nach eigenen Aktionen" [

        // Regression ledger-y8xrr: vor dem Fix schickten die fünf Antworten `LoadEntries`, das über
        // `rebuildEntries` Liste, Seiten und Auswahl verwarf. Wer auf Seite 2 löschte, landete oben.
        test "Anlegen, Rückgängig nach dem Anlegen, Löschen und Wiederherstellen behalten Liste, Seiten und Auswahl und laden im Hintergrund nach" {
            for label, msg in ownActions do
                let model =
                    { twoPages () with
                        SelectionMode = true
                        Selection = Picked (Set.ofList [ idOf 3; idOf 120 ]) }
                let after, cmd, _ = update msg model
                expectRefreshed label model after cmd
                Expect.equal after.Selection model.Selection $"{label}: die Auswahl bleibt"
                Expect.isTrue after.SelectionMode $"{label}: der Auswahl-Modus bleibt"
        }

        test "„Geprüft“ für die Auswahl bei aktivem Chip unter „alle“ behält Seiten und lädt im Hintergrund nach, die Auswahl endet" {
            let model = batchModel ()
            let after, cmd, _ = update (ReviewMarkBatchDone (Ok (batchOutcome true))) model
            Expect.equal after.NextPage 2 "die nachgeladene Seite bleibt"
            match after.Entries with
            | Success rows ->
                // Buchung 1 verlässt die Liste unter dem Chip, die übrigen Zeilen bleiben stehen.
                let expected = model.Entries |> RemoteData.withDefault [] |> List.filter (fun e -> e.Id <> idOf 1)
                Expect.equal rows expected "dieselben Zeilen ohne die geprüfte, kein Skeleton"
            | other -> failtestf "Erwartet Success, war %A" other
            Expect.equal after.Selection NoSelection "die Auswahl endet"
            Expect.isFalse after.SelectionMode "der Auswahl-Modus endet"
            let msgs = dispatched cmd
            Expect.contains msgs RefreshEntries "im Hintergrund nachladen"
            Expect.isFalse (List.contains LoadEntries msgs) "kein Neuaufbau"
            Expect.isFalse (List.contains (RunLoadEntriesPage 0) msgs) "keine Abfrage der Seite 0"
        }

        test "„Geprüft“ für die Auswahl ohne nie geladene Buchungen lädt nicht nach" {
            let after, cmd, _ = update (ReviewMarkBatchDone (Ok (batchOutcome false))) (batchModel ())
            Expect.equal after.Selection NoSelection "die Auswahl endet"
            Expect.isFalse after.SelectionMode "der Auswahl-Modus endet"
            let msgs = dispatched cmd
            Expect.isFalse (List.contains RefreshEntries msgs) "kein Nachladen"
            Expect.isFalse (List.contains LoadEntries msgs) "kein Neuaufbau"
        }

        test "Die Antworten mit Fehler laden die Liste weder nach noch neu" {
            for label, msg in ownActionErrors do
                let model = { batchModel () with Capture = None }
                let _, cmd, _ = update msg model
                let msgs = dispatched cmd
                Expect.isFalse (List.contains RefreshEntries msgs) $"{label}: kein Nachladen"
                Expect.isFalse (List.contains LoadEntries msgs) $"{label}: kein Neuaufbau"
        }

        test "Nach dem Nachladen fehlt die gelöschte Buchung, die angelegte steht an ihrem Platz" {
            let model = twoPages ()
            let rows = model.Entries |> RemoteData.withDefault []
            // Löschen: die Antwort kennt Buchung 120 nicht mehr.
            let deleted, deleteCmd, _ = update (EntryDeleteFinished (idOf 120, Ok ())) model
            Expect.contains (dispatched deleteCmd) RefreshEntries "Löschen lädt nach"
            Expect.contains (idsOf deleted) (idOf 120) "bis zur Antwort steht die Buchung noch da"
            let started, answer = startRefresh deleted
            let withoutDeleted = rows |> List.filter (fun e -> e.Id <> idOf 120)
            let afterDelete, _, _ = update (answer (Ok (pageOf withoutDeleted 299 (sumOf withoutDeleted)))) started
            Expect.isFalse (List.contains (idOf 120) (idsOf afterDelete)) "die gelöschte Buchung ist weg"
            Expect.equal afterDelete.TotalCount 299 "Trefferzahl aus der Antwort"
            // Anlegen: die neue Buchung steht in der Antwort an zweiter Stelle.
            let created, createCmd, _ = update (CaptureSubmitted (Ok createdBooking)) afterDelete
            Expect.contains (dispatched createCmd) RefreshEntries "Anlegen lädt nach"
            let startedCreate, answerCreate = startRefresh created
            let withCreated = List.head withoutDeleted :: createdEntry :: List.tail withoutDeleted
            let afterCreate, _, _ = update (answerCreate (Ok (pageOf withCreated 300 (sumOf withCreated)))) startedCreate
            Expect.equal (idsOf afterCreate) (withCreated |> List.map (fun e -> e.Id)) "die neue Buchung steht an ihrem Platz"
        }

        test "Unter „Gelöschte zeigen“ steht die gelöschte Buchung nach dem Nachladen als gelöschte Zeile" {
            let model = { twoPages () with IncludeDeleted = true }
            let deleted, _, _ = update (EntryDeleteFinished (idOf 120, Ok ())) model
            let started, answer = startRefresh deleted
            match Components.Ledger.State.refreshRequest started with
            | Some (query, _) -> Expect.isTrue query.IncludeDeleted "das Nachladen fragt mit den Gelöschten"
            | None -> failtest "keine Abfrage"
            let rows =
                model.Entries |> RemoteData.withDefault []
                |> List.map (fun e -> if e.Id = idOf 120 then { e with Removal = Some RemovedDeleted } else e)
            let after, _, _ = update (answer (Ok { pageOf rows 300 (sumOf rows) with DeletedCount = 1 })) started
            match after.Entries with
            | Success list ->
                let row = list |> List.find (fun e -> e.Id = idOf 120)
                Expect.isTrue row.Removal.IsSome "als gelöschte Zeile"
            | other -> failtestf "Erwartet Success, war %A" other
            Expect.equal after.DeletedCount 1 "Zahl der Gelöschten aus der Antwort"
        }

    ]

// ============================================
// Reihenfolgen (Doktrin Punkt 20, Vorbild `moveWays` in MoveMoneyClientTests.fs)
// ============================================

/// Die Schritte, deren Reihenfolge variiert.
type private Step =
    | StartRefresh
    | ChangeFilter
    | LoadMore
    | AnswerLoadMore
    | AnswerRefresh
    | AccountsRefresh
    /// Ein Einzelbefehl samt Antwort: „Geprüft“ für Buchung 1.
    | MarkRow
    /// Die Antwort auf „Buchung löschen“ für Buchung 5, die der Server nicht mehr kennt: ein weiterer
    /// Nachladen-Start (ledger-y8xrr).
    | DeleteRow

/// Eine laufende Abfrage: die Anfrage, ihre Antwort-Funktion, wie der `Run*`-Zweig sie bindet, und der
/// Stand des Servers beim Start (die Antwort kennt keinen späteren Befehl).
type private Pending =
    | PagePending of LedgerEntryPageQuery * (Result<LedgerEntryPage, string> -> Msg) * LedgerEntryView list
    | RefreshPending of LedgerEntryPageQuery * (Result<LedgerEntryPage, string> -> Msg) * LedgerEntryView list
    | TotalsPending of LedgerEntryPageQuery * (Result<LedgerEntryPage, string> -> Msg) * LedgerEntryView list

/// Der Server nach dem Spiegel-Lauf: eine neue Buchung oben, Buchung 5 gelöscht, alle Beträge geändert.
let private serverRows : LedgerEntryView list =
    entryWith 1000 -1m :: [ for n in 1..250 do if n <> 5 then yield entryWith n -2m ]

/// Wie `serverRows`, aber mit drei neuen Buchungen oben: das Fenster des Nachladens (zwei Seiten) endet
/// vor Buchung 199, der letzten geladenen Zeile (Regression Verifier-FAIL ledger-ct3cx Iteration 1).
let private grownServerRows : LedgerEntryView list =
    [ for n in 1000..1002 -> entryWith n -1m ] @ [ for n in 1..250 do if n <> 5 then yield entryWith n -2m ]

let private serve (server: LedgerEntryView list) (query: LedgerEntryPageQuery) : LedgerEntryPage =
    let fits (e: LedgerEntryView) =
        (not query.OnlyNeedsReview || e.NeedsReview) && (not query.WithoutCategory || (e.CategoryId.IsNone && not e.IsTransfer))
    let sorted = if query.Sort.Field = SortByAmount then server |> List.sortByDescending (fun e -> e.Amount.Amount) else server
    let matching = sorted |> List.filter fits
    let offset = max 0 (query.Page * query.PageSize - query.LocallyRemoved)
    let rows = matching |> List.skip (min offset (List.length matching)) |> List.truncate query.PageSize
    { pageOf rows (List.length matching) (sumOf matching) with NeedsReviewCount = 0; QuestionCounts = Map.empty }

type private World = { Model: Model; Pending: Pending list; Server: LedgerEntryView list }

/// Schickt eine Nachricht durch das echte `update` und folgt den reinen Folgenachrichten. Die
/// Abfragen (`Run*`) laufen nicht: sie werden über die reinen Funktionen ihres Zweigs als laufend
/// vermerkt. Die Konten nach dem Lauf antworten sofort mit denselben Konten.
let rec private send (msg: Msg) (world: World) : World =
    match msg with
    | RunLoadEntriesPage page ->
        match Components.Ledger.State.pageRequest world.Model page with
        | Some (query, answer) -> { world with Pending = world.Pending @ [ PagePending (query, answer, world.Server) ] }
        | None -> world
    | RunRefreshEntries ->
        match Components.Ledger.State.refreshRequest world.Model with
        | Some (query, answer) -> { world with Pending = world.Pending @ [ RefreshPending (query, answer, world.Server) ] }
        | None -> world
    | RunRefreshTotals ->
        match Components.Ledger.State.totalsRequest world.Model with
        | Some (started, query, answer) ->
            { world with Model = started; Pending = world.Pending @ [ TotalsPending (query, answer, world.Server) ] }
        | None -> world
    | RunRefreshEntry id ->
        let stored = world.Server |> List.tryFind (fun e -> e.Id = id)
        send (Components.Ledger.State.entryRefreshAnswer world.Model id (Ok stored)) world
    | RunSetReviewMark _ -> world
    | RefreshAccounts ->
        let started, reply = Components.Ledger.State.startAccountsRefresh world.Model
        send (reply (Ok accountsView)) { world with Model = started }
    | LoadBalances -> world
    | _ ->
        let model', cmd, _ = update msg world.Model
        dispatched cmd |> List.fold (fun w m -> send m w) { world with Model = model' }

let private answer (pending: Pending) (world: World) : World =
    let world' = { world with Pending = world.Pending |> List.filter (fun p -> not (obj.ReferenceEquals (p, pending))) }
    match pending with
    | PagePending (query, reply, server)
    | TotalsPending (query, reply, server)
    | RefreshPending (query, reply, server) -> send (reply (Ok (serve server query))) world'

let private applyStep (world: World) (step: Step) : World =
    match step with
    | StartRefresh -> send RefreshEntries world
    | ChangeFilter -> send ToggleOnlyNeedsReview world
    | LoadMore -> send LoadMoreEntries world
    | AccountsRefresh -> send RefreshAccounts world
    | DeleteRow -> send (EntryDeleteFinished (idOf 5, Ok ())) world
    | AnswerLoadMore ->
        match world.Pending |> List.tryFind (function PagePending (q, _, _) -> q.Page > 0 | _ -> false) with
        | Some p -> answer p world
        | None -> world
    | AnswerRefresh ->
        match world.Pending |> List.tryFind (function RefreshPending _ -> true | _ -> false) with
        | Some p -> answer p world
        | None -> world
    | MarkRow ->
        let marking = send (StartSetReviewMark (idOf 1, Reviewed)) world
        let outcome : ReviewMarkOutcome = {
            Previous = { IsApproved = false; ClearedState = ReviewUncleared }
            Change = ReviewMarkChanged
        }
        let server = marking.Server |> List.map (fun e -> if e.Id = idOf 1 then { e with NeedsReview = false } else e)
        send (ReviewMarkSet (idOf 1, Reviewed, Ok outcome)) { marking with Server = server }

/// Beantwortet alle noch laufenden Abfragen in der Reihenfolge ihres Starts.
let rec private settle (rounds: int) (world: World) : World =
    match world.Pending with
    | [] -> world
    | _ when rounds = 0 -> failtest "die Abfragen kommen nicht zur Ruhe"
    | first :: _ -> settle (rounds - 1) (answer first world)

let rec private permutations (xs: 'a list) : 'a list list =
    match xs with
    | [] -> [ [] ]
    | _ ->
        xs
        |> List.mapi (fun i x ->
            let rest = xs |> List.indexed |> List.filter (fun (j, _) -> j <> i) |> List.map snd
            permutations rest |> List.map (fun p -> x :: p))
        |> List.concat

let private before (a: 'step) (b: 'step) (order: 'step list) =
    List.findIndex ((=) a) order < List.findIndex ((=) b) order

[<Tests>]
let orderTests =
    testList "Kassenbuch: Reihenfolgen beim Nachladen im Hintergrund" [
        test "Über alle Reihenfolgen zeigt die Liste die zuletzt gestartete Abfrage für den aktuellen Filter" {
            // Vor dem Lauf: zwei Seiten mit altem Betrag geladen, eine Zeile davon lokal entfernt (die
            // Abfrage der nächsten Seite rückt deshalb um eine Zeile vor), 3 und 5 gewählt.
            let initial =
                { loadedModel [ for n in 1..199 -> entryWith n -1m ] 250 2 with
                    LocallyRemoved = 1
                    SelectionMode = true
                    Selection = Picked (Set.ofList [ idOf 3; idOf 5 ]) }
            // Mit und ohne Filterwechsel: nur ohne ihn sieht das Orakel, ob Auswahl und Auswahl-Modus halten.
            let steps = [ StartRefresh; LoadMore; AnswerLoadMore; AnswerRefresh; AccountsRefresh; DeleteRow ]
            let orders =
                (permutations (ChangeFilter :: steps) @ permutations steps)
                |> List.filter (fun o -> before LoadMore AnswerLoadMore o && before StartRefresh AnswerRefresh o)
            Expect.isGreaterThan (List.length orders) 100 "die Aufzählung deckt die Reihenfolgen ab"
            for order in orders do
                // Orakel aus der Nachrichtenfolge: nur der Filter zählt, und ob er gewechselt hat.
                let filterChanged = List.contains ChangeFilter order
                let expectedRows = serverRows |> List.filter (fun e -> not filterChanged || e.NeedsReview)
                let label = sprintf "%A" order
                let checkRows (world: World) =
                    match world.Model.Entries with
                    | Success rows ->
                        let ids = rows |> List.map (fun e -> e.Id)
                        Expect.equal (List.distinct ids) ids $"keine doppelte Zeile: {label}"
                    | _ -> ()
                let final =
                    order
                    |> List.fold (fun w step -> let w' = applyStep w step in checkRows w'; w') { Model = initial; Pending = []; Server = serverRows }
                    |> settle 20
                match final.Model.Entries with
                | Success rows ->
                    // Ein Präfix der aktuellen Server-Antwort für den aktuellen Filter: keine Zeile eines
                    // abgelösten Filters, keine angehängte Seite aus dem Ausschnitt vor dem Nachladen.
                    Expect.isNonEmpty rows $"Liste geladen: {label}"
                    Expect.equal rows (List.truncate (List.length rows) expectedRows) $"Präfix der aktuellen Antwort: {label}"
                    Expect.equal final.Model.TotalCount (List.length expectedRows) $"Trefferzahl: {label}"
                    // Der Seitenzeiger passt zur Liste: sonst überspränge oder wiederholte „Weitere laden“ Zeilen.
                    let window = final.Model.NextPage * pageSize - final.Model.LocallyRemoved
                    Expect.equal (List.length rows) (min window (List.length expectedRows)) $"Seitenzeiger passt zur Liste: {label}"
                | other -> failtestf "Erwartet Success, war %A: %s" other label
                if filterChanged then
                    Expect.equal final.Model.Selection NoSelection $"nach einem Filterwechsel ist die Auswahl leer: {label}"
                else
                    // Die gelöschte 5 fällt nur heraus, wenn eine Antwort den ganzen Treffer umfasst hat (ledger-ct3cx);
                    // ob das so war, hängt am Fenster beim Start, nicht an der Nachrichtenfolge. Sicher ist: 3 bleibt
                    // gewählt, nichts kommt dazu, der Auswahl-Modus bleibt.
                    match final.Model.Selection with
                    | Picked ids ->
                        Expect.isTrue (ids.Contains (idOf 3)) $"3 bleibt gewählt: {label}"
                        Expect.isTrue (Set.isSubset ids (Set.ofList [ idOf 3; idOf 5 ])) $"nichts kommt dazu: {label}"
                    | other -> failtestf "Erwartet die Auswahl mit 3, war %A: %s" other label
                    Expect.isTrue final.Model.SelectionMode $"Auswahl-Modus bleibt: {label}"
        }

        // Regression Verifier-FAIL ledger-ct3cx Iteration 1. Ohne „Weitere laden“ deckt keine Antwort den
        // ganzen Treffer ab: eine fehlende Id kann gelöscht oder hinter das Fenster gerückt sein, also
        // bleibt sie in der Auswahl. Unter „alle“ trifft eine Sammelaktion so nie die abgewählte 199.
        test "Rückt die letzte geladene Zeile hinter das Fenster, behält sie über alle Reihenfolgen Wahl und Ausnahme" {
            let loaded =
                { loadedModel [ for n in 1..199 -> entryWith n -1m ] 250 2 with
                    LocallyRemoved = 1
                    SelectionMode = true }
            let picked = Picked (Set.ofList [ idOf 3; idOf 5; idOf 199 ])
            let allButLast = AllExcept (Set.singleton (idOf 199))
            let orders =
                permutations [ StartRefresh; ChangeFilter; AnswerRefresh; AccountsRefresh ]
                |> List.filter (before StartRefresh AnswerRefresh)
            Expect.isGreaterThan (List.length orders) 10 "die Aufzählung deckt die Reihenfolgen ab"
            for start, order in List.allPairs [ picked; allButLast ] orders do
                let label = sprintf "%A %A" start order
                let check (world: World) =
                    match world.Model.Selection with
                    | Picked ids -> Expect.isTrue (ids.Contains (idOf 199)) $"199 bleibt gewählt: {label}"
                    | AllExcept excluded -> Expect.isTrue (excluded.Contains (idOf 199)) $"199 bleibt abgewählt: {label}"
                    | NoSelection -> ()
                let final =
                    order
                    |> List.fold (fun w step -> let w' = applyStep w step in check w'; w')
                        { Model = { loaded with Selection = start }; Pending = []; Server = grownServerRows }
                    |> settle 20
                if List.contains ChangeFilter order then
                    Expect.equal final.Model.Selection NoSelection $"nach einem Filterwechsel ist die Auswahl leer: {label}"
                else
                    match final.Model.Entries with
                    | Success rows ->
                        Expect.isFalse (rows |> List.exists (fun e -> e.Id = idOf 199)) $"199 steht hinter dem Fenster: {label}"
                    | other -> failtestf "Erwartet Success, war %A: %s" other label
                    Expect.equal final.Model.Selection start $"die Auswahl bleibt: {label}"
                    match Components.Ledger.State.reviewMarkBatchSelection final.Model, start with
                    | Some (BatchAllExcept (_, excluded)), AllExcept _ ->
                        Expect.equal excluded [ idOf 199 ] $"der Stapel-Auftrag nimmt 199 aus: {label}"
                    | Some (BatchPicked ids), Picked _ ->
                        Expect.contains ids (idOf 199) $"der Stapel-Auftrag enthält 199: {label}"
                    | other, _ -> failtestf "Unerwarteter Stapel-Auftrag %A: %s" other label
        }
        // Regression Review a3f7eb1d..982bdf79 (ledger-ct3cx): ein Einzelbefehl zwischen Start und Antwort des
        // Nachladens. Die Antwort mit dem Stand vor dem Befehl setzte die Zeile auf den alten Stand zurück.
        test "Über alle Reihenfolgen zeigt die Liste nach einem Einzelbefehl nie wieder den Stand davor" {
            let initial = loadedModel [ for n in 1..100 -> entryWith n -1m ] 250 1
            let orders =
                permutations [ StartRefresh; MarkRow; AnswerRefresh; AccountsRefresh ]
                |> List.filter (before StartRefresh AnswerRefresh)
            Expect.isGreaterThan (List.length orders) 10 "die Aufzählung deckt die Reihenfolgen ab"
            for order in orders do
                let label = sprintf "%A" order
                // Orakel aus der Nachrichtenfolge: nach „Geprüft“ ist Buchung 1 nicht mehr zu prüfen.
                let check (marked: bool) (world: World) =
                    match world.Model.Entries with
                    | Success rows when marked ->
                        match rows |> List.tryFind (fun e -> e.Id = idOf 1) with
                        | Some row -> Expect.isFalse row.NeedsReview $"Buchung 1 bleibt geprüft: {label}"
                        | None -> ()
                    | _ -> ()
                let final, _ =
                    order
                    |> List.fold (fun (w, marked) step ->
                        let w' = applyStep w step
                        let marked' = marked || step = MarkRow
                        check marked' w'
                        w', marked') ({ Model = initial; Pending = []; Server = serverRows }, false)
                let settled = settle 20 final
                check true settled
                match settled.Model.Entries with
                | Success rows ->
                    // Am Ende der Stand des Servers nach dem Befehl.
                    Expect.equal rows (List.truncate (List.length rows) settled.Server) $"Präfix des Servers nach dem Befehl: {label}"
                    Expect.isFalse (refreshRunning settled.Model) $"das Nachladen ist zu Ende: {label}"
                | other -> failtestf "Erwartet Success, war %A: %s" other label
        }
    ]

// ============================================
// Reihenfolgen mit ausgegrauter Zeile und Leiste „Neu laden“ (ledger-etfe2, ADR 0055 Punkt 9 samt Nachtrag)
// ============================================

[<RequireQualifiedAccess>]
type private ListStep =
    /// Buchung 2 fällt aus „Ohne Kategorie“, samt Antwort.
    | Grey
    /// „Rückgängig“ dazu.
    | Undo
    /// Buchung 5 bekommt einen Betrag, der sie bei Sortierung nach Betrag ans Ende schiebt.
    | Shift
    | StartRefresh
    | AnswerRefresh
    | LoadMore
    | AnswerLoadMore

let private changeOutcome (from: LedgerAccountId option) : CategoryChangeOutcome =
    { Previous = None; Change = CategoryChanged; PreviousTransferAccountId = from; LinkedCounterpartDate = None; ChangedEntries = None }

/// `asTransfer`: Buchung 2 wird ein Übertrag (die Liste lädt nach), sonst bekommt sie eine Kategorie (nur sie liest neu).
let private applyListStep (asTransfer: bool) (world: World) (step: ListStep) : World =
    let target = LedgerAccountId otherAccountId
    let categoryId = Guid.Parse "0195ac70-0000-7000-8000-0000000000c1"
    let onServer (n: int) (change: LedgerEntryView -> LedgerEntryView) =
        { world with Server = world.Server |> List.map (fun e -> if e.Id = idOf n then change e else e) }
    match step with
    | ListStep.StartRefresh -> applyStep world StartRefresh
    | ListStep.AnswerRefresh -> applyStep world AnswerRefresh
    | ListStep.LoadMore -> applyStep world LoadMore
    | ListStep.AnswerLoadMore -> applyStep world AnswerLoadMore
    | ListStep.Grey when asTransfer ->
        onServer 2 (fun e -> { e with IsTransfer = true; TransferAccountId = Some target })
        |> send (EntryTransferSet (idOf 2, target, false, Ok (changeOutcome None)))
    | ListStep.Grey ->
        onServer 2 (fun e -> { e with CategoryId = Some categoryId })
        |> send (EntryCategorySet (idOf 2, Some (YnabCategoryId categoryId), Ok (changeOutcome None)))
    | ListStep.Undo ->
        onServer 2 (fun e -> { e with IsTransfer = false; TransferAccountId = None; CategoryId = None })
        |> send (EntryCategoryRestored (idOf 2, None, Ok (changeOutcome (if asTransfer then Some target else None))))
    | ListStep.Shift ->
        let outcome : AmountOutcome =
            { PreviousAmount = eur -5m; CurrentAmount = eur -999m; AmountChange = AmountChanged; CounterpartEntryId = None }
        onServer 5 (fun e -> { e with Amount = eur -999m }) |> send (AmountSet (idOf 5, Ok outcome))

[<Tests>]
let greyedOrderTests =
    testList "Kassenbuch: Reihenfolgen mit ausgegrauter Zeile und Leiste „Neu laden“" [
        test "Über alle Reihenfolgen steht keine Zeile doppelt, keine fehlt, die ausgegraute steht an ihrem Platz und nichts springt ohne Leiste" {
            // Buchung n mit dem Betrag -n, nach Betrag sortiert: die Liste des Servers ist 1, 2, 3 und so fort.
            let stored =
                [ for n in 1..205 -> { entryWith n (-1m * decimal n) with CategoryId = None; CategoryName = None; CategoryGroupName = None } ]
            let initial =
                { loadedModel (List.truncate pageSize stored) 205 1 with
                    TotalAmount = eur (sumOf stored)
                    Filters = { noFilters with WithoutCategory = true }
                    Sort = { Field = SortByAmount; Direction = SortDesc } }
            // „Rückgängig“ und jede Antwort erst nach ihrem Start.
            let first = Map.ofList [ ListStep.Undo, ListStep.Grey; ListStep.AnswerRefresh, ListStep.StartRefresh; ListStep.AnswerLoadMore, ListStep.LoadMore ]
            // Orakel: die Reihenfolge des Servers samt Buchung 2, auch wenn sie gerade kein Treffer ist.
            let orderBefore = [ for n in 1..205 -> idOf n ]
            let orderAfterShift = [ for n in 1..205 do if n <> 5 then idOf n ] @ [ idOf 5 ]
            // `path`: die Schritte bisher, der letzte zuerst.
            let check (asTransfer: bool) (path: ListStep list) (previous: World) (world: World) =
                let fail (reason: string) = failtest (sprintf "%s: Übertrag %b, %A" reason asTransfer (List.rev path))
                let shown = idsOf world.Model
                let shifted = List.contains ListStep.Shift path
                let expected = if shifted then orderAfterShift else orderBefore
                if List.length (List.distinct shown) <> List.length shown then fail "Zeile doppelt"
                if not world.Model.OrderStale && shown <> List.truncate (List.length shown) expected then
                    fail "ohne Leiste fehlt eine Zeile oder steht am falschen Platz"
                let old = idsOf previous.Model
                if world.Model.OrderStale && List.truncate (List.length old) shown <> old then fail "eine Zeile springt unter der Leiste"
                // Hat Buchung 5 den Platz gewechselt, bleibt die Leiste, bis ein danach gestartetes Nachladen (App im
                // Vordergrund, „Abrufen“) die Liste neu ordnet.
                let refreshedSince = path |> List.takeWhile ((<>) ListStep.Shift) |> List.contains ListStep.StartRefresh
                if shifted && not refreshedSince && not world.Model.OrderStale then fail "die Leiste verschwindet von selbst"
                let greyed = List.contains ListStep.Grey path && not (List.contains ListStep.Undo path)
                if world.Model.FilteredOut <> (if greyed then Set.singleton (idOf 2) else Set.empty) then fail "ausgegraut ist nur Buchung 2"
                world
            // Beantwortet, was noch läuft, und lädt ohne Leiste bis zum Ende weiter.
            let rec finish (rounds: int) (asTransfer: bool) (path: ListStep list) (world: World) =
                let next change = change world |> check asTransfer path world |> finish (rounds - 1) asTransfer path
                match world.Pending with
                | _ when rounds = 0 -> failtest $"die Abfragen kommen nicht zur Ruhe: {List.rev path}"
                | pending :: _ -> next (answer pending)
                | [] when world.Model.HasMoreEntries && not world.Model.OrderStale -> next (send LoadMoreEntries)
                | [] ->
                    Expect.equal world.Model.TotalCount 205 "Trefferzahl"
                    if not world.Model.OrderStale then Expect.hasLength (idsOf world.Model) 205 $"alle Buchungen geladen: {List.rev path}"
            // Gemeinsame Anfänge laufen einmal. Zahl der zu Ende geführten Reihenfolgen, mit und ohne `Shift`.
            let rec walk (asTransfer: bool) (path: ListStep list) (remaining: ListStep list) (world: World) : int =
                let ends = remaining = [] || remaining = [ ListStep.Shift ]
                if ends then finish 20 asTransfer path world
                let further =
                    remaining
                    |> List.filter (fun step -> first |> Map.tryFind step |> Option.forall (fun s -> List.contains s path))
                    |> List.sumBy (fun step ->
                        let path' = step :: path
                        applyListStep asTransfer world step |> check asTransfer path' world |> walk asTransfer path' (List.except [ step ] remaining))
                further + (if ends then 1 else 0)
            let steps =
                [ ListStep.Grey; ListStep.Undo; ListStep.StartRefresh; ListStep.AnswerRefresh; ListStep.LoadMore; ListStep.AnswerLoadMore; ListStep.Shift ]
            for asTransfer in [ true; false ] do
                let count = walk asTransfer [] steps { Model = initial; Pending = []; Server = stored }
                Expect.equal count (90 + 630) "alle zulässigen Reihenfolgen"
        }
    ]
