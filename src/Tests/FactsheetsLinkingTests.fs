module Tests.FactsheetsLinkingTests

// factsheets-zpdet: Steckbriefe verzahnt mit Budget und Kassenbuch. Reine Funktionen für die Zeile im Kategorie-Detail
// und den kurzen Termin, die Sprünge im Root-`update` (wohin sie führen), der Stapel des Rückwegs als Aufzählung aller
// Reihenfolgen gegen einen nachgebauten Browser-Verlauf, das Wiederherstellen des Ausgangspunkts und die Zeile je Zustand
// des Lesemodells. Anbieter und Kategorien sind ausgedacht.

open System
open Expecto
open Shared.Domain
open Shared.Budgeting
open Shared.Factsheets
open Types
open Components.Factsheets.Types

let private today = DateTime(2026, 12, 15)

// ============================================
// Kurzer Termin
// ============================================

[<Tests>]
let shortDeadlineTests =
    testList "Steckbrief im Budget: kurzer Termin" [
        testCase "Kündigen bis im laufenden Jahr ohne Jahr, in 16 Tagen in Gelb" <| fun () ->
            Expect.equal
                (shortDeadline today (CancelBy (DateTime(2027, 3, 31), DateTime(2026, 12, 31))))
                (Some { Text = "kündigen bis 31.12."; Soon = true })
                "kurz"

        testCase "Gelb gilt genau bis 30 Tage, ab 31 Tagen nicht mehr; außerhalb des Jahres mit Jahr" <| fun () ->
            Expect.equal
                (shortDeadline today (CancelBy (DateTime(2027, 4, 14), DateTime(2027, 1, 14))))
                (Some { Text = "kündigen bis 14.01.2027"; Soon = true })
                "30 Tage"
            Expect.equal
                (shortDeadline today (CancelBy (DateTime(2027, 4, 15), DateTime(2027, 1, 15))))
                (Some { Text = "kündigen bis 15.01.2027"; Soon = false })
                "31 Tage"
            Expect.equal
                (shortDeadline today (CancelBy (DateTime(2026, 12, 15), DateTime(2026, 12, 15))))
                (Some { Text = "kündigen bis 15.12."; Soon = true })
                "heute"

        testCase "Jederzeit kündbar, endet, abgelaufen und ohne Termin" <| fun () ->
            Expect.equal (shortDeadline today (CancelAnytime (DateTime(2027, 1, 15)))) (Some { Text = "jederzeit kündbar"; Soon = false }) "jederzeit"
            Expect.equal (shortDeadline today (EndsOn (DateTime(2026, 12, 20)))) (Some { Text = "endet 20.12."; Soon = false }) "endet bald, nie gelb"
            Expect.equal (shortDeadline today (EndsOn (DateTime(2027, 1, 31)))) (Some { Text = "endet 31.01.2027"; Soon = false }) "endet nächstes Jahr"
            Expect.equal (shortDeadline today (ExpiredOn (DateTime(2026, 11, 30)))) (Some { Text = "abgelaufen"; Soon = false }) "abgelaufen"
            Expect.isNone (shortDeadline today NoDeadline) "ohne Termin kein Text"
    ]

// ============================================
// Zeile im Kategorie-Detail
// ============================================

let private household = Guid.Parse "00000000-0000-0000-0000-00000000f001"

let private sheetOn (categoryId: Guid) (kind: FactsheetKind) (state: FactsheetState) (provider: string option) : Factsheet =
    { Id = Guid.NewGuid(); CategoryId = categoryId; Kind = kind; State = state; Provider = provider
      CustomerNumber = None; RunsUntil = None; RenewsByMonths = None; NoticePeriod = None; PortalUrl = None
      CancellationUrl = None; DocumentsUrl = None; Note = None; PersonId = None; CreatedAt = today; ChangedAt = today }

let private viewWith (anchor: AnchorState) (deadline: Deadline) (f: Factsheet) : FactsheetView =
    { Factsheet = f; CategoryName = Some "Hausrat"; GroupName = Some "Versicherungen"; Anchor = anchor; Target = None
      PersonName = None; Deadline = deadline; FactsheetsOnCategory = 1 }

let private empty: FactsheetOverview = { Factsheets = []; CategoriesWithoutFactsheet = []; NoFactsheetNeeded = [] }

let private inbox (categoryId: Guid) : CategoryWithoutFactsheet =
    { CategoryId = categoryId; CategoryName = "Hausrat"; GroupName = "Versicherungen" }

[<Tests>]
let inspectorRowTests =
    testList "Steckbrief im Budget: Zeile im Kategorie-Detail" [
        testCase "Ein laufender Steckbrief: Anbieter und kurzer Termin" <| fun () ->
            let f = sheetOn household Insurance Running (Some "Lindwurm Versicherung")
            let overview = { empty with Factsheets = [ viewWith Active (CancelBy (DateTime(2027, 3, 31), DateTime(2026, 12, 31))) f ] }
            Expect.equal
                (inspectorRowOf today overview household)
                (OneFactsheet (f.Id, "Lindwurm Versicherung", Some { Text = "kündigen bis 31.12."; Soon = true }))
                "einer"

        testCase "Ein freier Steckbrief ohne Anbieter heißt wie seine Kategorie, ohne Termin rechts nichts" <| fun () ->
            let f = sheetOn household Free Running None
            let overview = { empty with Factsheets = [ viewWith Active NoDeadline f ] }
            Expect.equal (inspectorRowOf today overview household) (OneFactsheet (f.Id, "Hausrat", None)) "frei"

        testCase "Ein gekündigter zählt als nicht beendet" <| fun () ->
            let f = sheetOn household Insurance Cancelled (Some "Lindwurm Versicherung")
            let overview = { empty with Factsheets = [ viewWith Active (EndsOn (DateTime(2027, 1, 31))) f ] }
            Expect.equal
                (inspectorRowOf today overview household)
                (OneFactsheet (f.Id, "Lindwurm Versicherung", Some { Text = "endet 31.01.2027"; Soon = false }))
                "gekündigt"

        testCase "Zwei laufende als „2 Steckbriefe: A, B“, ein beendeter daneben zählt nicht" <| fun () ->
            let a = sheetOn household OtherContract Running (Some "Wellenfunk Mobil")
            let b = sheetOn household OtherContract Running (Some "Funkfeld")
            let old = sheetOn household OtherContract Ended (Some "Altfunk")
            let overview = { empty with Factsheets = [ a; b; old ] |> List.map (viewWith Active NoDeadline) }
            Expect.equal (inspectorRowOf today overview household) (SeveralFactsheets "2 Steckbriefe: Wellenfunk Mobil, Funkfeld") "mehrere"

        testCase "Keiner: „+ Steckbrief anlegen“ für eine Kategorie im Eingangskorb" <| fun () ->
            let overview = { empty with CategoriesWithoutFactsheet = [ inbox household ] }
            Expect.equal (inspectorRowOf today overview household) CreateFactsheet "keiner"

        testCase "Nur beendete Steckbriefe zählen als keiner" <| fun () ->
            let old = sheetOn household Insurance Ended (Some "Altversicherung")
            let overview = { empty with Factsheets = [ viewWith Active NoDeadline old ] }
            Expect.equal (inspectorRowOf today overview household) CreateFactsheet "Anbieterwechsel"

        testCase "„Keiner nötig“ hat keine Zeile" <| fun () ->
            let overview = { empty with NoFactsheetNeeded = [ inbox household ] }
            Expect.equal (inspectorRowOf today overview household) NoRow "keiner nötig"

        testCase "Eine Kategorie, an die kein Steckbrief darf, hat keine Zeile" <| fun () ->
            // Intern, „Zuweisen“ oder in BB deaktiviert ohne Steckbrief: nicht im Eingangskorb.
            Expect.equal (inspectorRowOf today empty household) NoRow "nicht im Korb"
            let f = sheetOn household Insurance Running (Some "Lindwurm Versicherung")
            for anchor in [ DeletedInYnab; NotInCategoryList ] do
                let overview = { empty with Factsheets = [ viewWith anchor NoDeadline f ] }
                Expect.equal (inspectorRowOf today overview household) NoRow $"%A{anchor}"
            let onlyEnded = { empty with Factsheets = [ viewWith DeletedInYnab NoDeadline (sheetOn household Insurance Ended (Some "Alt")) ] }
            Expect.equal (inspectorRowOf today onlyEnded household) NoRow "gelöscht, nur beendete"

        testCase "Eine in BB deaktivierte Kategorie mit Steckbrief zeigt ihn weiter" <| fun () ->
            let f = sheetOn household Insurance Running (Some "Lindwurm Versicherung")
            let overview = { empty with Factsheets = [ viewWith DeactivatedInBb NoDeadline f ] }
            Expect.equal (inspectorRowOf today overview household) (OneFactsheet (f.Id, "Lindwurm Versicherung", None)) "deaktiviert"

        testCase "Je Zustand des Lesemodells: lädt hält den Platz, Fehler ohne Zeile, geladen die Zeile" <| fun () ->
            let overview = { empty with CategoriesWithoutFactsheet = [ inbox household ] }
            Expect.equal (inspectorRow NotAsked today household) RowLoading "noch nicht gefragt"
            Expect.equal (inspectorRow Loading today household) RowLoading "lädt"
            Expect.equal (inspectorRow (Failure "kaputt") today household) NoRow "Fehler"
            Expect.equal (inspectorRow (Success overview) today household) CreateFactsheet "geladen"
    ]

// ============================================
// Root-`update`: Sprünge, Stapel, Wiederherstellen
// ============================================

let private overviewAnswer: FactsheetOverview = { empty with CategoriesWithoutFactsheet = [ inbox household ] }

let private ports: State.UpdatePorts =
    { GetCategories = fun () -> async { return Ok [] }
      LoadFactsheetOverview = fun () -> async { return Ok overviewAnswer } }

/// Ports der Seite Steckbriefe, die nichts aufrufen.
let private pagePorts: Components.Factsheets.State.FactsheetPorts =
    { LoadOverview = fun () -> async { return Ok overviewAnswer }
      LoadPersons = fun () -> async { return Ok [] }
      Save = fun _ -> async { return Ok (Guid.NewGuid()) }
      Delete = fun _ -> async { return Ok () }
      MarkNotNeeded = fun _ -> async { return Ok () }
      UnmarkNotNeeded = fun _ -> async { return Ok () } }

let private pageStep (msg: Msg) (model: Model) = Components.Factsheets.State.updateWith pagePorts msg model

let private update (msg: State.Msg) (model: State.Model) = State.updateWith ports msg model

/// Die Nachrichten eines Cmd. Ein Effekt, der unter .NET nicht läuft (Browser-Speicher, Verlauf), zählt nicht.
let private dispatched (cmd: Elmish.Cmd<State.Msg>) : State.Msg list =
    let collected = ResizeArray<State.Msg>()
    for effect in cmd do
        try
            effect collected.Add
        with _ -> ()
    List.ofSeq collected

let private food : BudgetCategory =
    { Id = household; Name = "Hausrat"; Assigned = { Amount = 0m; Currency = "EUR" }; Activity = { Amount = 0m; Currency = "EUR" }
      Available = { Amount = 10m; Currency = "EUR" }; Underfunded = None; Target = None; Pause = None; OpenWriteBack = None
      TargetInYnab = None; Deactivated = None; CarryoverInYnab = None; ActivityInYnab = None }

let private monthOf (key: string) : BudgetMonth =
    { Month = key; ToBeBudgeted = { Amount = 0m; Currency = "EUR" }; ToBeBudgetedInYnab = None; MonthOverspent = None
      PreviousMonthOverspent = None; MonthOverspentParts = None; PreviousMonthOverspentParts = None; CopiedAt = None
      Groups = [ { Name = "Versicherungen"; Categories = [ food ] } ] }

/// Das Budget im November mit offenem Kategorie-Detail im Tab Historie, der laufende Monat ist Dezember.
let private budgetOnCategory () : Components.Budget.Types.Model =
    { Components.Budget.Types.init () with
        Frame =
            Success { CurrentMonth = "2026-12-01"; Months = [ "2026-11-01"; "2026-12-01" ]; CategoryOrder = [ household ]; MonthStartHidden = [] }
        ChosenMonth = Some "2026-11-01"
        Month = Success (monthOf "2026-11-01")
        Selected = Some { CategoryId = household; Entries = NotAsked; History = NotAsked; ReturnPending = false }
        Tab = Components.Budget.Types.HistoryTab }

[<Tests>]
let jumpTargetTests =
    testList "Steckbrief im Budget: jeder Sprung landet am Ziel" [
        testCase "Ein Tipp auf die Zeile: einer zum Steckbrief, mehrere zum Sammeltopf, keiner zu „Neuer Steckbrief“, sonst nirgendwohin" <| fun () ->
            let id = Guid.NewGuid()
            Expect.equal (inspectorRowTarget household (OneFactsheet (id, "Lindwurm", None))) (Some (OpenFactsheet id)) "einer"
            Expect.equal (inspectorRowTarget household (SeveralFactsheets "2 Steckbriefe: A, B")) (Some (ShowPot household)) "mehrere"
            Expect.equal (inspectorRowTarget household CreateFactsheet) (Some (NewFactsheetFor household)) "keiner"
            Expect.isNone (inspectorRowTarget household RowLoading) "Platzhalter"
            Expect.isNone (inspectorRowTarget household NoRow) "keine Zeile"

        testCase "Im Detail des Steckbriefs: zur Kategorie im Budget nur mit Namen, zu den Buchungen immer" <| fun () ->
            let f = sheetOn household Insurance Running (Some "Lindwurm Versicherung")
            let named = viewWith Active NoDeadline f
            Expect.equal
                (jumpRowsOf { named with CategoryName = Some "Hausrat" } |> List.map (fun r -> r.Label, r.Msg))
                [ "Kategorie „Hausrat“ im Budget", ShowCategoryInBudget household
                  "Buchungen der Kategorie", ShowCategoryEntries household ]
                "mit Namen"
            Expect.equal
                (jumpRowsOf { named with CategoryName = None } |> List.map (fun r -> r.Label, r.Msg))
                [ "Buchungen der Kategorie", ShowCategoryEntries household ]
                "ohne Namen nicht in BBs Liste"

        testCase "Die Zeile mit einem Steckbrief wählt ihn auf der Seite Steckbriefe" <| fun () ->
            let id = Guid.NewGuid()
            let model, cmd = update (State.JumpFromInspector (OpenFactsheet id)) (RootModelFixture.rootModel Budget)
            Expect.contains (dispatched cmd) (State.NavigateTo Factsheets) "zur Seite Steckbriefe"
            let entered, _ = pageStep (Entered today) model.Factsheets
            Expect.equal entered.Panel (Reading id) "gewählt"
            Expect.isNone entered.EntryTarget "verbraucht"

        testCase "Mehrere: die Übersicht nach Kategorie ohne Filter mit Ziel Sammeltopf" <| fun () ->
            let start = RootModelFixture.rootModel Budget
            let filtered = { start with Factsheets = { start.Factsheets with Sort = ByDeadline; Filter = OnlyKind Insurance } }
            let model, _ = update (State.JumpFromInspector (ShowPot household)) filtered
            let entered, _ = pageStep (Entered today) model.Factsheets
            Expect.equal entered.HighlightPot (Some household) "Ziel Sammeltopf"
            Expect.equal entered.Sort ByCategory "nach Kategorie, nur dort gibt es den Sammeltopf"
            Expect.equal entered.Filter AllKinds "ohne Filter"
            Expect.equal entered.Panel Idle "nichts gewählt"
            let revealed, revealCmd = pageStep PotRevealed entered
            Expect.equal revealed.HighlightPot (Some household) "leuchtet noch"
            CmdTiming.expectAfter Components.Factsheets.State.potHighlightMs (PotHighlightEnded household) revealCmd
            let ended, _ = pageStep (PotHighlightEnded household) revealed
            Expect.isNone ended.HighlightPot "vorbei"

        // Review-Fund factsheets-zpdet: `PotHighlightEnded` trug keine Kennung, der Zeitgeber eines früheren Sprungs
        // räumte die Hervorhebung eines neuen Sprungs zu früh ab.
        testCase "Ein alter Zeitgeber räumt die Hervorhebung eines anderen Sammeltopfs nicht ab" <| fun () ->
            let other = Guid.NewGuid()
            let start = RootModelFixture.rootModel Budget
            let model, _ = update (State.JumpFromInspector (ShowPot other)) start
            let entered, _ = pageStep (Entered today) model.Factsheets
            let stale, _ = pageStep (PotHighlightEnded household) entered
            Expect.equal stale.HighlightPot (Some other) "der neue Topf leuchtet weiter"

        testCase "Keiner: „Neuer Steckbrief“ mit vorbelegter Kategorie" <| fun () ->
            let model, _ = update (State.JumpFromInspector (NewFactsheetFor household)) (RootModelFixture.rootModel Budget)
            let entered, _ = pageStep (Entered today) model.Factsheets
            match entered.Panel with
            | Form form ->
                Expect.equal form.CategoryId (Some household) "vorbelegt"
                Expect.isNone form.Id "neu"
            | other -> failtestf "Formular erwartet, bekam %A" other

        testCase "Zur Kategorie im Budget: laufender Monat, Detail offen auf der Kategorie im Tab Geld" <| fun () ->
            let start = RootModelFixture.rootModel Factsheets
            let onNovember = { start with Budget = { budgetOnCategory () with Selected = None } }
            let model, cmd = update (State.FactsheetsMsg (ShowCategoryInBudget household)) onNovember
            Expect.contains (dispatched cmd) (State.NavigateTo Budget) "zum Budget"
            let budget = { model.Budget with Month = Loading; MonthGeneration = 3 }
            let opened, _, _ = Components.Budget.State.update (Components.Budget.Types.Loaded (3, Ok (monthOf "2026-12-01"))) budget
            Expect.isNone opened.ChosenMonth "laufender Monat"
            Expect.equal (opened.Selected |> Option.map (fun s -> s.CategoryId)) (Some household) "die Kategorie"
            Expect.equal opened.Tab Components.Budget.Types.MoneyTab "Tab Geld"

        testCase "Zu den Buchungen: Kassenbuch über alle Konten, nur diese Kategorie, ohne Zeitraum" <| fun () ->
            let start = RootModelFixture.rootModel Factsheets
            let model, cmd = update (State.FactsheetsMsg (ShowCategoryEntries household)) start
            Expect.contains (dispatched cmd) (State.NavigateTo Ledger) "zum Kassenbuch"
            Expect.equal model.Ledger.Filters.CategoryIds (Set.singleton household) "genau die Kategorie"
            Expect.isNone model.Ledger.Filters.DateRange "ohne Zeitraum"
            Expect.equal model.Ledger.Filters { Components.Ledger.Types.noFilters with CategoryIds = Set.singleton household } "sonst leer"
            Expect.equal model.Ledger.SelectedFilter (Some Components.Ledger.Types.AllAccounts) "alle Konten"
    ]

// ----- Stapel des Rückwegs -----

type private Step =
    | JumpToFactsheets
    | JumpToBudget
    | JumpToLedger
    | BackButton
    | Menu of Page
    /// Ein Konto in der Seitenleiste.
    | Account
    | BrowserBack

/// Ein Eintrag im nachgebauten Browser-Verlauf: die Seite und, wenn ein Sprung sie geöffnet hat, sein Ausgangspunkt.
/// `Alive` endet mit einem Tipp in der Navigation.
type private Entry = { Page: Page; JumpedFrom: Page option; Alive: bool }

type private Sim = { Model: State.Model; History: Entry list; Index: int }

let private currentEntry (sim: Sim) = sim.History.[sim.Index]

/// Das Orakel: der Knopf zeigt den Namen der Seite davor im Verlauf, wenn ein noch gültiger Sprung die aktuelle Seite
/// geöffnet hat. Es kennt nur den Verlauf, nicht den Stapel des echten Codes.
let private expectedButton (sim: Sim) : string option =
    let entry = currentEntry sim
    match entry.JumpedFrom with
    | Some origin when entry.Alive && sim.Index > 0 && sim.History.[sim.Index - 1].Page = origin ->
        Some (match origin with Budget -> "Budget" | Factsheets -> "Steckbriefe" | _ -> "?")
    | _ -> None

let private shownButton (sim: Sim) : string option =
    State.jumpBackOn sim.Model.CurrentPage sim.Model.Linking.Jumps |> Option.map (fun j -> State.jumpOriginName j.Origin)

/// Der Browser: `NavigateTo` legt einen Eintrag an (ohne `replace`), danach meldet der Router die URL.
let rec private follow (jumpedFrom: Page option) (msgs: State.Msg list) (sim: Sim) : Sim =
    match msgs with
    | [] -> sim
    | State.NavigateTo page :: rest ->
        let model, _ = update (State.NavigateTo page) sim.Model
        let changed = page <> model.CurrentPage
        let model, _ = update (State.UrlChanged (Routing.toUrlSegments page)) model
        if changed then
            let history = (sim.History |> List.truncate (sim.Index + 1)) @ [ { Page = page; JumpedFrom = jumpedFrom; Alive = true } ]
            follow jumpedFrom rest { Model = model; History = history; Index = List.length history - 1 }
        else
            follow jumpedFrom rest { sim with Model = model }
    | (State.OpenLedgerAccount _ as msg) :: rest ->
        let model, cmd = update msg sim.Model
        follow jumpedFrom (dispatched cmd @ rest) { sim with Model = model }
    | (State.BudgetMsg _ as msg) :: rest ->
        let model, _ = update msg sim.Model
        follow jumpedFrom rest { sim with Model = model }
    | _ :: rest -> follow jumpedFrom rest sim

let private goBack (sim: Sim) : Sim =
    let index = sim.Index - 1
    let model, _ = update (State.UrlChanged (Routing.toUrlSegments sim.History.[index].Page)) sim.Model
    { sim with Model = model; Index = index }

let private apply (step: Step) (sim: Sim) : Sim option =
    let page = sim.Model.CurrentPage
    let jump msg =
        let model, cmd = update msg sim.Model
        Some (follow (Some page) (dispatched cmd) { sim with Model = model })
    match step with
    | JumpToFactsheets when page = Budget -> jump (State.JumpFromInspector (OpenFactsheet household))
    | JumpToBudget when page = Factsheets -> jump (State.FactsheetsMsg (ShowCategoryInBudget household))
    | JumpToLedger when page = Factsheets -> jump (State.FactsheetsMsg (ShowCategoryEntries household))
    | BackButton when (shownButton sim).IsSome ->
        let model, cmd = update State.JumpBack sim.Model
        // Der Knopf geht nur über den Verlauf zurück (`Cmd.navigateBack`, unter .NET ohne Nachricht). Ein `NavigateTo`
        // legte einen neuen Eintrag an, Knopf und Geste liefen auseinander.
        Expect.isEmpty (dispatched cmd) "Zurück schickt keine Nachricht, nur einen Schritt im Verlauf"
        Some (goBack { sim with Model = model })
    | Menu target ->
        let model, cmd = update (State.NavigateFromMenu target) sim.Model
        let dead = { sim with Model = model; History = sim.History |> List.map (fun e -> { e with Alive = false }) }
        Some (follow None (dispatched cmd) dead)
    | Account ->
        let model, cmd = update (State.OpenLedgerAccountFromMenu Components.Ledger.Types.AllAccounts) sim.Model
        let dead = { sim with Model = model; History = sim.History |> List.map (fun e -> { e with Alive = false }) }
        Some (follow None (dispatched cmd) dead)
    | BrowserBack when sim.Index > 0 -> Some (goBack sim)
    | _ -> None

let private steps =
    [ JumpToFactsheets; JumpToBudget; JumpToLedger; BackButton; Menu Budget; Menu Factsheets; Menu Ledger; Account; BrowserBack ]

[<Tests>]
let jumpStackTests =
    testList "Steckbrief im Budget: Stapel des Rückwegs" [
        testCase "Jede Reihenfolge aus Sprung, Zurück, Navigation (Orte und Konten der Seitenleiste) und Browser-Zurück: Knopf und Ziel wie der Verlauf" <| fun () ->
            let start =
                { Model = RootModelFixture.rootModel Budget
                  History = [ { Page = Budget; JumpedFrom = None; Alive = false } ]
                  Index = 0 }
            let mutable paths = 0
            let rec walk (depth: int) (path: Step list) (sim: Sim) =
                Expect.equal (shownButton sim) (expectedButton sim) $"Knopf nach %A{List.rev path}"
                Expect.equal sim.Model.CurrentPage (currentEntry sim).Page $"Seite nach %A{List.rev path}"
                if depth > 0 then
                    for step in steps do
                        match apply step sim with
                        | Some next ->
                            paths <- paths + 1
                            if step = BackButton then
                                // Zurück führt an die Seite davor im Verlauf, das ist der Ausgangspunkt des Sprungs.
                                Expect.equal next.Model.CurrentPage sim.History.[sim.Index - 1].Page $"Ziel von Zurück nach %A{List.rev path}"
                            match step with
                            | Menu _
                            | Account -> Expect.isEmpty next.Model.Linking.Jumps $"Stapel leer nach Navigation, %A{List.rev path}"
                            | _ -> ()
                            walk (depth - 1) (step :: path) next
                        | None -> ()
            walk 5 [] start
            Expect.isGreaterThan paths 1000 "die Aufzählung läuft durch viele Wege"
    ]

// ----- Wiederherstellen -----

let private factsheetsOverview (f: Factsheet) : FactsheetOverview =
    { empty with Factsheets = [ viewWith Active NoDeadline f ] }

[<Tests>]
let restoreTests =
    testList "Steckbrief im Budget: Zurück stellt den Ausgangspunkt wieder her" [
        testCase "Im Budget derselbe Monat, dieselbe Kategorie und derselbe Tab" <| fun () ->
            let start = { RootModelFixture.rootModel Budget with Budget = budgetOnCategory () }
            let jumped, _ = update (State.JumpFromInspector (OpenFactsheet (Guid.NewGuid()))) start
            let left, _ = update (State.UrlChanged [ "steckbriefe" ]) jumped
            let leftBudget, _, _ = Components.Budget.State.update Components.Budget.Types.PageLeft left.Budget
            let back, cmd = update (State.UrlChanged [ "budget" ]) { left with Budget = leftBudget }
            Expect.contains (dispatched cmd) (State.BudgetMsg Components.Budget.Types.PageEntered) "das Budget wird betreten"
            let entered, _, _ = Components.Budget.State.update Components.Budget.Types.PageEntered back.Budget
            Expect.equal entered.ChosenMonth (Some "2026-11-01") "derselbe Monat"
            Expect.equal (entered.Selected |> Option.map (fun s -> s.CategoryId)) (Some household) "dieselbe Kategorie"
            Expect.equal entered.Tab Components.Budget.Types.HistoryTab "derselbe Tab"

        // Review-Fund factsheets-zpdet: Budget (November, Kategorie, Tab Historie), Zeile, Steckbrief, „Kategorie „X“ im
        // Budget ›“, zweimal zurück stand das Budget im laufenden Monat im Tab Geld. Der zweite Sprung ins Budget setzte
        // `ReturnPending` und `ChosenMonth` zurück, das Budget wusste beim Rückweg nicht mehr, wo es stand.
        testCase "Über Budget, Steckbrief, Budget und zweimal zurück steht das Budget im selben Monat, Kategorie und Tab" <| fun () ->
            let budgetStep (msg: Components.Budget.Types.Msg) (model: State.Model) =
                let budget, _, _ = Components.Budget.State.update msg model.Budget
                { model with Budget = budget }
            let navigate (segments: string list) (model: State.Model) = fst (update (State.UrlChanged segments) model)
            let start = { RootModelFixture.rootModel Budget with Budget = budgetOnCategory () }
            let onFactsheets =
                fst (update (State.JumpFromInspector (OpenFactsheet (Guid.NewGuid()))) start)
                |> navigate [ "steckbriefe" ]
                |> budgetStep Components.Budget.Types.PageLeft
            let onBudget =
                fst (update (State.FactsheetsMsg (ShowCategoryInBudget household)) onFactsheets)
                |> navigate [ "budget" ]
                |> budgetStep Components.Budget.Types.PageEntered
            let current = onBudget |> budgetStep (Components.Budget.Types.Loaded (onBudget.Budget.MonthGeneration, Ok (monthOf "2026-12-01")))
            Expect.isNone current.Budget.ChosenMonth "der Sprung zeigt den laufenden Monat"
            Expect.equal current.Budget.Tab Components.Budget.Types.MoneyTab "der Sprung zeigt den Tab Geld"
            let back =
                current
                |> navigate [ "steckbriefe" ]
                |> budgetStep Components.Budget.Types.PageLeft
                |> navigate [ "budget" ]
                |> budgetStep Components.Budget.Types.PageEntered
            Expect.isEmpty back.Linking.Jumps "beide Sprünge sind zurückgegangen"
            Expect.equal back.Budget.ChosenMonth (Some "2026-11-01") "derselbe Monat"
            Expect.equal (back.Budget.Selected |> Option.map (fun s -> s.CategoryId)) (Some household) "dieselbe Kategorie"
            Expect.equal back.Budget.Tab Components.Budget.Types.HistoryTab "derselbe Tab"

        testCase "Nach einem Tipp in der Navigation (Ort oder Konto der Seitenleiste) beginnt das Budget von vorn" <| fun () ->
            let start = { RootModelFixture.rootModel Budget with Budget = budgetOnCategory () }
            let jumped, _ = update (State.JumpFromInspector (OpenFactsheet (Guid.NewGuid()))) start
            let onFactsheets, _ = update (State.UrlChanged [ "steckbriefe" ]) jumped
            for menuMsg in [ State.NavigateFromMenu Budget; State.OpenLedgerAccountFromMenu Components.Ledger.Types.AllAccounts ] do
                let menu, cmd = update menuMsg onFactsheets
                Expect.contains (dispatched cmd) (State.BudgetMsg Components.Budget.Types.ReturnAbandoned) $"%A{menuMsg}: das Budget wartet nicht mehr"
                let budget =
                    dispatched cmd
                    |> List.fold
                        (fun (b: Components.Budget.Types.Model) msg ->
                            match msg with
                            | State.BudgetMsg m -> let b', _, _ = Components.Budget.State.update m b in b'
                            | _ -> b)
                        menu.Budget
                let entered, _, _ = Components.Budget.State.update Components.Budget.Types.PageEntered budget
                Expect.isNone entered.Selected $"%A{menuMsg}: kein Detail offen"
                Expect.isNone entered.ChosenMonth $"%A{menuMsg}: laufender Monat"

        testCase "Auf der Seite Steckbriefe derselbe Steckbrief, dieselbe Sortierung, derselbe Filter nach Art" <| fun () ->
            let f = sheetOn household Insurance Running (Some "Lindwurm Versicherung")
            let start = RootModelFixture.rootModel Factsheets
            let page =
                { start.Factsheets with
                    Overview = Success (factsheetsOverview f)
                    Persons = Success []
                    Sort = ByDeadline
                    Filter = OnlyKind Insurance
                    Panel = Reading f.Id }
            let jumped, _ = update (State.FactsheetsMsg (ShowCategoryEntries household)) { start with Factsheets = page }
            let onLedger, _ = update (State.UrlChanged [ "ledger" ]) jumped
            let back, cmd = update (State.UrlChanged [ "steckbriefe" ]) onLedger
            Expect.isTrue
                (dispatched cmd |> List.exists (function State.FactsheetsMsg (Entered _) -> true | _ -> false))
                "die Seite wird betreten"
            let entered, _ = pageStep (Entered today) back.Factsheets
            Expect.equal entered.Panel (Reading f.Id) "derselbe Steckbrief"
            Expect.equal entered.Sort ByDeadline "dieselbe Sortierung"
            Expect.equal entered.Filter (OnlyKind Insurance) "derselbe Filter"
            Expect.equal entered.Overview (Success (factsheetsOverview f)) "der Stand bleibt stehen, kein Skeleton"
            // Gegenprobe: über die Navigation beginnt die Seite von vorn.
            let fresh, _ = pageStep (Entered today) page
            Expect.equal fresh.Panel Idle "von vorn"
            Expect.equal fresh.Sort ByCategory "Sortierung von vorn"
    ]

// ----- Lesemodell für die Zeile -----

[<Tests>]
let inspectorReadTests =
    testList "Steckbrief im Budget: Lesemodell für die Zeile" [
        testCase "Das Betreten des Budgets liest das Lesemodell, die Zeile lädt, dann steht sie da" <| fun () ->
            let _, cmd = update (State.UrlChanged [ "budget" ]) (RootModelFixture.rootModel Overview)
            Expect.isTrue
                (dispatched cmd |> List.exists (function State.LoadInspectorFactsheets _ -> true | _ -> false))
                "beim Betreten gelesen"
            let loading, _ = update (State.LoadInspectorFactsheets today) (RootModelFixture.rootModel Budget)
            Expect.equal loading.Linking.Factsheets Loading "lädt"
            Expect.equal (inspectorRow loading.Linking.Factsheets today household) RowLoading "Platzhalter"
            let loaded, _ = update (State.InspectorFactsheetsLoaded (loading.Linking.FactsheetsVersion, Ok overviewAnswer)) loading
            Expect.equal (inspectorRow loaded.Linking.Factsheets today household) CreateFactsheet "geladen"

        testCase "Scheitert das Lesen, fehlt die Zeile; eine überholte Antwort zählt nicht" <| fun () ->
            let loading, _ = update (State.LoadInspectorFactsheets today) (RootModelFixture.rootModel Budget)
            let failed, cmd = update (State.InspectorFactsheetsLoaded (loading.Linking.FactsheetsVersion, Error "kaputt")) loading
            Expect.equal (inspectorRow failed.Linking.Factsheets today household) NoRow "keine Zeile"
            Expect.isEmpty (dispatched cmd) "keine Meldung"
            let stale, _ = update (State.InspectorFactsheetsLoaded (loading.Linking.FactsheetsVersion - 1, Ok overviewAnswer)) failed
            Expect.equal stale.Linking.Factsheets failed.Linking.Factsheets "überholt"

        testCase "Beim Nachlesen bleibt ein geladener Stand stehen, die Zeile springt nicht" <| fun () ->
            let loading, _ = update (State.LoadInspectorFactsheets today) (RootModelFixture.rootModel Budget)
            let loaded, _ = update (State.InspectorFactsheetsLoaded (loading.Linking.FactsheetsVersion, Ok overviewAnswer)) loading
            let again, _ = update (State.LoadInspectorFactsheets today) loaded
            Expect.equal again.Linking.Factsheets (Success overviewAnswer) "kein Platzhalter"

        // Review-Fund factsheets-zpdet: ein gescheitertes Nachlesen setzte `Failure` über einen geladenen Stand, die
        // sichtbare Zeile verschwand und die Tabs sprangen.
        testCase "Scheitert das Nachlesen, bleibt der geladene Stand mit seiner Zeile stehen" <| fun () ->
            let loading, _ = update (State.LoadInspectorFactsheets today) (RootModelFixture.rootModel Budget)
            let loaded, _ = update (State.InspectorFactsheetsLoaded (loading.Linking.FactsheetsVersion, Ok overviewAnswer)) loading
            let again, _ = update (State.LoadInspectorFactsheets today) loaded
            let failed, _ = update (State.InspectorFactsheetsLoaded (again.Linking.FactsheetsVersion, Error "kaputt")) again
            Expect.equal failed.Linking.Factsheets (Success overviewAnswer) "der Stand bleibt"
            Expect.equal (inspectorRow failed.Linking.Factsheets today household) CreateFactsheet "die Zeile bleibt"
    ]
