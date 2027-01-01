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
      PersonName = None; Deadline = deadline }

let private empty: FactsheetOverview = { Factsheets = []; CategoriesWithoutFactsheet = []; NoFactsheetNeeded = [] }

let private inbox (categoryId: Guid) : CategoryWithoutFactsheet =
    { CategoryId = categoryId; CategoryName = "Hausrat"; GroupName = "Versicherungen"; Target = None }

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
      LoadFactsheetOverview = (fun () -> async { return Ok overviewAnswer })
      BudgetFace = RootModelFixture.noFacePorts }

/// Ports der Seite Steckbriefe, die nichts aufrufen.
let private pagePorts: Components.Factsheets.State.FactsheetPorts =
    { LoadOverview = fun () -> async { return Ok overviewAnswer }
      LoadPersons = fun () -> async { return Ok [] }
      Save = fun _ -> async { return Ok (Guid.NewGuid()) }
      Delete = fun _ -> async { return Ok () }
      MarkNotNeeded = fun _ -> async { return Ok () }
      UnmarkNotNeeded = fun _ -> async { return Ok () }
      NewId = Guid.NewGuid
      RevealField = fun _ _ -> () }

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
      Available = { Amount = 10m; Currency = "EUR" }; Underfunded = None; Target = None; Pause = None
      Deactivated = None }

let private monthOf (key: string) : BudgetMonth =
    { Month = key; ToBeBudgeted = { Amount = 0m; Currency = "EUR" }; MonthOverspent = None
      PreviousMonthOverspent = None; MonthOverspentParts = None; PreviousMonthOverspentParts = None; OpenExpectedIncome = None; CopiedAt = None
      Groups = [ { Name = "Versicherungen"; Categories = [ food ] } ] }

/// Das Budget im November mit offenem Kategorie-Detail im Tab Historie, der laufende Monat ist Dezember.
let private budgetOnCategory () : Components.Budget.Types.Model =
    { Components.Budget.Types.init () with
        OnPage = Components.Budget.Types.BudgetPageShown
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

        // factsheets-rrdhb: Die Zeile hing nur am Namen und stand auch an einer deaktivierten oder gelöschten Kategorie, die
        // das Budget gar nicht zeigt.
        testCase "Im Detail des Steckbriefs: zur Kategorie im Budget nur bei aktiver Kategorie, zu den Buchungen immer" <| fun () ->
            let f = sheetOn household Insurance Running (Some "Lindwurm Versicherung")
            let rowsAt (anchor: AnchorState) (name: string option) =
                jumpRowsOf { viewWith anchor NoDeadline f with CategoryName = name } |> List.map (fun r -> r.Label, r.Msg)
            let entries = "Buchungen der Kategorie", ShowCategoryEntries household
            Expect.equal
                (rowsAt Active (Some "Hausrat"))
                [ "Kategorie „Hausrat“ im Budget", ShowCategoryInBudget household; entries ]
                "aktiv"
            Expect.equal (rowsAt DeactivatedInBb (Some "Hausrat")) [ entries ] "in BB deaktiviert"
            Expect.equal (rowsAt DeletedInYnab (Some "Hausrat")) [ entries ] "in YNAB gelöscht"
            Expect.equal (rowsAt NotInCategoryList None) [ entries ] "nicht in BBs Liste"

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
                Expect.isNone (existingId form) "neu"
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
    /// „Regeln“ im Kopf des Kassenbuchs und von dort „Zurück“.
    | OpenRules
    | LeaveRules
    /// „Kategorien verwalten“ im Budget und von dort zurück zum Budget.
    | CategoryAdmin
    | LeaveCategoryAdmin
    | BackButton
    | Menu of Page
    /// Ein Konto in der Seitenleiste.
    | Account
    | BrowserBack
    | BrowserForward

/// Ein Sprung im Orakel, an seiner Nummer zu erkennen.
type private SimJump = { Number: int; From: Page; To: Page }

/// Ein Eintrag im nachgebauten Browser-Verlauf: die Seite und die Sprünge, über die man dorthin kam (der letzte vorn).
type private Entry = { Page: Page; Via: SimJump list }

/// `Done`: Sprünge, die zurückgegangen sind oder die ein Tipp in der Navigation beendet hat.
/// `Unclear`: Der Browser ging von einem Eintrag, vor und hinter dem dieselbe Seite steht; die App erfährt nur die Seite,
/// nicht die Richtung. Das gilt bis zum nächsten neuen Eintrag.
type private Sim =
    { Model: State.Model; History: Entry list; Index: int; Done: Set<int>; NextNumber: int; Unclear: bool }

let private simAt (model: State.Model) : Sim =
    { Model = model; History = [ { Page = model.CurrentPage; Via = [] } ]; Index = 0; Done = Set.empty; NextNumber = 0; Unclear = false }

let private currentEntry (sim: Sim) = sim.History.[sim.Index]

/// Der jüngste noch offene Sprung aus `via`, wenn er auf die aktuelle Seite führte.
let private openJump (via: SimJump list) (sim: Sim) : SimJump option =
    via
    |> List.tryFind (fun jump -> not (sim.Done.Contains jump.Number))
    |> Option.filter (fun jump -> jump.To = (currentEntry sim).Page)

/// Das Orakel: der Sprung, dessen Zurück-Knopf auf dem aktuellen Eintrag steht. Es kennt nur den Verlauf, nicht den Stapel
/// des echten Codes.
let private expectedJump (sim: Sim) : SimJump option = openJump (currentEntry sim).Via sim

let private expectedButton (sim: Sim) : string option =
    expectedJump sim |> Option.map (fun jump -> match jump.From with Budget -> "Budget" | Factsheets -> "Steckbriefe" | _ -> "?")

/// Steht der Ausgangspunkt des Sprungs im Verlauf direkt davor?
let private originDirectlyBefore (sim: Sim) (jump: SimJump) : bool =
    sim.Index > 0 && sim.History.[sim.Index - 1].Page = jump.From

let private shownButton (sim: Sim) : string option =
    State.jumpBackOn sim.Model.CurrentPage sim.Model.Linking.Jumps |> Option.map (fun j -> State.jumpOriginName j.Origin)

/// Ein Seitenwechsel auf `page`: führt er vom Ziel eines Sprungs an dessen Ausgangspunkt, ist der Sprung zurückgegangen. Ein
/// neuer Sprung steht in `via` schon vorn und beendet den darunter nicht.
let private arrive (via: SimJump list) (page: Page) (sim: Sim) : Sim =
    let finished =
        match openJump via sim with
        | Some jump when jump.From = page -> sim.Done.Add jump.Number
        | _ -> sim.Done
    let model, _ = update (State.UrlChanged (Routing.toUrlSegments page)) sim.Model
    { sim with Model = model; Done = finished }

/// Der Browser: jedes `NavigateTo` legt einen Eintrag an (die Schritte hier ersetzen keinen), danach meldet der Router die
/// URL. `via` sind die Sprünge, über die man zum neuen Eintrag kommt.
let rec private follow (via: SimJump list) (msgs: State.Msg list) (sim: Sim) : Sim =
    match msgs with
    | [] -> sim
    | State.NavigateTo page :: rest ->
        let model, _ = update (State.NavigateTo page) sim.Model
        let arrived = arrive via page { sim with Model = model }
        let history = (sim.History |> List.truncate (sim.Index + 1)) @ [ { Page = page; Via = via } ]
        follow via rest { arrived with History = history; Index = List.length history - 1; Unclear = false }
    | (State.OpenLedgerAccount _ as msg) :: rest ->
        let model, cmd = update msg sim.Model
        follow via (dispatched cmd @ rest) { sim with Model = model }
    | (State.BudgetMsg _ as msg) :: rest ->
        let model, _ = update msg sim.Model
        follow via rest { sim with Model = model }
    | _ :: rest -> follow via rest sim

let private goInHistory (offset: int) (sim: Sim) : Sim =
    let index = sim.Index + offset
    let sameAround =
        sim.Index > 0
        && sim.Index < sim.History.Length - 1
        && sim.History.[sim.Index - 1].Page = sim.History.[sim.Index + 1].Page
    { arrive (currentEntry sim).Via sim.History.[index].Page sim with Index = index; Unclear = sim.Unclear || sameAround }

let private apply (step: Step) (sim: Sim) : Sim option =
    let page = sim.Model.CurrentPage
    let via = (currentEntry sim).Via
    let jump target msg =
        let model, cmd = update msg sim.Model
        let number = sim.NextNumber
        Some (follow ({ Number = number; From = page; To = target } :: via) (dispatched cmd) { sim with Model = model; NextNumber = number + 1 })
    let menu msg =
        let model, cmd = update msg sim.Model
        Some (follow [] (dispatched cmd) { sim with Model = model; Done = Set.ofList [ 0 .. sim.NextNumber - 1 ] })
    match step with
    | JumpToFactsheets when page = Budget -> jump Factsheets (State.JumpFromInspector (OpenFactsheet household))
    | JumpToBudget when page = Factsheets -> jump Budget (State.FactsheetsMsg (ShowCategoryInBudget household))
    | JumpToLedger when page = Factsheets -> jump Ledger (State.FactsheetsMsg (ShowCategoryEntries household))
    | OpenRules when page = Ledger -> Some (follow via [ State.NavigateTo LedgerRules ] sim)
    | LeaveRules when page = LedgerRules -> backTarget page Overview |> Option.map (fun back -> follow via [ State.NavigateTo back.Target ] sim)
    | CategoryAdmin when page = Budget -> Some (follow via [ State.NavigateTo BudgetCategories ] sim)
    | LeaveCategoryAdmin when page = BudgetCategories -> Some (follow via [ State.NavigateTo Budget ] sim)
    | BackButton when (shownButton sim).IsSome ->
        let model, cmd = update State.JumpBack sim.Model
        let pressed = { sim with Model = model }
        // Ohne Nachricht geht der Knopf einen Schritt im Verlauf zurück (`Cmd.navigateBack`, unter .NET ohne Nachricht).
        match dispatched cmd with
        | [] -> Some (goInHistory -1 pressed)
        | msgs -> Some (follow via msgs pressed)
    | Menu target -> menu (State.NavigateFromMenu target)
    | Account -> menu (State.OpenLedgerAccountFromMenu Components.Ledger.Types.AllAccounts)
    | BrowserBack when sim.Index > 0 -> Some (goInHistory -1 sim)
    | BrowserForward when sim.Index < sim.History.Length - 1 -> Some (goInHistory 1 sim)
    | _ -> None

/// Alle Schritte nacheinander; jeder muss an seiner Stelle möglich sein.
let private walkAlong (steps: Step list) (sim: Sim) : Sim =
    steps
    |> List.fold
        (fun sim step ->
            match apply step sim with
            | Some next -> next
            | None -> failtestf "%A ist auf %A nicht möglich" step sim.Model.CurrentPage)
        sim

let private jumpSteps =
    [ JumpToFactsheets; JumpToBudget; JumpToLedger; OpenRules; LeaveRules; CategoryAdmin; LeaveCategoryAdmin; BackButton; BrowserBack
      BrowserForward ]

let private menuSteps = [ Menu Budget; Menu Factsheets; Menu Ledger; Account ]

/// Die Seite Steckbriefe mit gewähltem Steckbrief, sortiert nach Kündigung und gefiltert auf Versicherungen.
let private readingFactsheet (f: Factsheet) : State.Model =
    let start = RootModelFixture.rootModel Factsheets
    { start with
        Factsheets =
            { start.Factsheets with
                Overview = Success { empty with Factsheets = [ viewWith Active NoDeadline f ] }
                Persons = Success []
                Sort = ByDeadline
                Filter = OnlyKind Insurance
                Panel = Reading f.Id } }

[<Tests>]
let jumpStackTests =
    testList "Steckbrief im Budget: Stapel des Rückwegs" [
        testCase "Jede Reihenfolge aus Sprung, Umweg (Regeln, Kategorien verwalten), Zurück, Navigation, Browser-Zurück und Vorwärts: Knopf und Ziel wie der Verlauf" <| fun () ->
            let mutable paths = 0
            let mutable detours = 0
            let rec walk (steps: Step list) (depth: int) (path: Step list) (sim: Sim) =
                // Die Meldung entsteht nur im Fehlerfall: die Aufzählung prüft sehr viele Wege.
                let check (ok: bool) (what: string) = if not ok then failtestf "%s nach %A" what (List.rev path)
                check (shownButton sim = expectedButton sim) $"Knopf %A{shownButton sim} statt %A{expectedButton sim}"
                check (sim.Model.CurrentPage = (currentEntry sim).Page) "Seite"
                if depth > 0 then
                    for step in steps do
                        match apply step sim with
                        | Some next ->
                            paths <- paths + 1
                            match step, expectedJump sim with
                            | BackButton, Some jump ->
                                check (next.Model.CurrentPage = jump.From) $"Zurück führt auf %A{next.Model.CurrentPage} statt %A{jump.From}"
                                let direct = originDirectlyBefore sim jump
                                if not direct then detours <- detours + 1
                                // Direkt davor: ein Schritt im Verlauf, kein neuer Eintrag. Sonst ein neuer Eintrag, auch wenn
                                // die Stelle im Verlauf nicht eindeutig ist: nie ein Schritt auf eine andere Seite.
                                let stepped = next.Index = sim.Index - 1
                                check (if sim.Unclear then not stepped || direct else stepped = direct) $"Schritt im Verlauf: {stepped}, direkt davor: {direct}"
                            | (Menu _ | Account), _ -> check next.Model.Linking.Jumps.IsEmpty $"Stapel nicht leer mit %A{step}"
                            | _ -> ()
                            walk steps (depth - 1) (step :: path) next
                        | None -> ()
            let start = simAt (RootModelFixture.rootModel Budget)
            walk (jumpSteps @ menuSteps) 5 [] start
            // Ein Umweg samt beiden Rückwegen braucht sechs Schritte. Die Navigation leert den Stapel und bleibt hier außen vor.
            walk jumpSteps 7 [] start
            Expect.isGreaterThan paths 1000 "die Aufzählung läuft durch viele Wege"
            Expect.isGreaterThan detours 10 "darunter Rückwege nach einem Umweg"

        // factsheets-rrdhb: „‹ Steckbriefe“ ging immer einen Schritt im Verlauf zurück und führte nach dem Umweg auf „Regeln“
        // oder „Kategorien verwalten“.
        testCase "Nach einem Umweg über „Regeln“ oder „Kategorien verwalten“ führt „‹ Steckbriefe“ zum gewählten Steckbrief" <| fun () ->
            let f = sheetOn household Insurance Running (Some "Lindwurm Versicherung")
            for detour in [ [ JumpToLedger; OpenRules; LeaveRules ]; [ JumpToBudget; CategoryAdmin; LeaveCategoryAdmin ] ] do
                let there = simAt (readingFactsheet f) |> walkAlong detour
                Expect.equal (shownButton there) (Some "Steckbriefe") $"%A{detour}: der Knopf nennt die Steckbriefe"
                let back = there |> walkAlong [ BackButton ]
                Expect.equal back.Model.CurrentPage Factsheets $"%A{detour}: auf der Seite Steckbriefe"
                Expect.isEmpty back.Model.Linking.Jumps $"%A{detour}: der Sprung ist vom Stapel"
                let entered, _ = pageStep (Entered today) back.Model.Factsheets
                Expect.equal entered.Panel (Reading f.Id) $"%A{detour}: derselbe Steckbrief"
                Expect.equal entered.Sort ByDeadline $"%A{detour}: dieselbe Sortierung"
                Expect.equal entered.Filter (OnlyKind Insurance) $"%A{detour}: derselbe Filter"

        testCase "Budget, Steckbrief, Buchungen, „Regeln“, „Zurück“, „‹ Steckbriefe“, „‹ Budget“ endet im Budget mit Monat, Kategorie und Tab" <| fun () ->
            let start = { RootModelFixture.rootModel Budget with Budget = budgetOnCategory () }
            let back =
                simAt start
                |> walkAlong [ JumpToFactsheets; JumpToLedger; OpenRules; LeaveRules; BackButton; BackButton ]
            Expect.equal back.Model.CurrentPage Budget "im Budget"
            Expect.isEmpty back.Model.Linking.Jumps "beide Sprünge sind vom Stapel"
            let entered, _, _ = Components.Budget.State.update Components.Budget.Types.PageEntered back.Model.Budget
            Expect.equal entered.ChosenMonth (Some "2026-11-01") "derselbe Monat"
            Expect.equal (entered.Selected |> Option.map (fun s -> s.CategoryId)) (Some household) "dieselbe Kategorie"
            Expect.equal entered.Tab Components.Budget.Types.HistoryTab "derselbe Tab"

        // Im Verlauf steht die Seite Budget vor und hinter „Kategorien verwalten“. Wechselt der Browser von dort aufs
        // Budget, ist nicht zu erkennen, ob zurück oder vorwärts. Der Knopf darf dann nicht blind zurückgehen.
        testCase "Ist die Stelle im Verlauf nicht eindeutig, führt der Knopf trotzdem auf die genannte Seite" <| fun () ->
            let there =
                simAt (RootModelFixture.rootModel Factsheets)
                |> walkAlong [ JumpToBudget; CategoryAdmin; LeaveCategoryAdmin; BrowserBack; BrowserForward ]
            let back = there |> walkAlong [ BackButton ]
            Expect.equal back.Model.CurrentPage Factsheets "Steckbriefe"

        // Review zu factsheets-rrdhb: Der alte Pfad von Quick Add ersetzt die URL durch „/“, ohne es anzukündigen. Der
        // Router meldet die ersetzte URL noch einmal, `trailAfter` las sie als Schritt im Verlauf.
        testCase "Der alte Pfad von Quick Add kündigt das Ersetzen der URL an: der Verlauf bleibt danach bekannt" <| fun () ->
            let start = RootModelFixture.rootModel Budget
            let start =
                { start with
                    Linking = { start.Linking with Trail = { State.unknownTrail with Before = [ Overview ] } } }
            let opened, _ = update (State.UrlChanged [ "quickadd" ]) start
            // Der Router meldet die von `Cmd.navigate ("/", ReplaceState)` ersetzte URL.
            let replaced, _ = update (State.UrlChanged []) opened
            Expect.equal replaced.CurrentPage Overview "auf der Übersicht"
            Expect.equal
                replaced.Linking.Trail
                { State.unknownTrail with After = [ Budget ] }
                "das Ersetzen ändert den Verlauf nicht, die Ankündigung ist verbraucht"

        // Review zu factsheets-rrdhb: Eine Ankündigung, deren Seite nicht kam, blieb stehen und machte einen späteren
        // Browser-Schritt auf dieselbe Seite zu einem neuen Eintrag.
        testCase "Eine Ankündigung gilt nur für den nächsten Seitenwechsel" <| fun () ->
            let announced =
                { State.unknownTrail with Announced = Some { Page = Budget; Replaces = false } }
            let elsewhere = State.trailAfter Factsheets Ledger announced
            Expect.isNone elsewhere.Announced "die Ankündigung ist verbraucht"
            let browserStep = State.trailAfter Ledger Budget elsewhere
            Expect.equal browserStep State.unknownTrail "der Browser-Schritt aufs Budget ist kein neuer Eintrag"
    ]

// ----- Wiederherstellen -----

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
            let start = readingFactsheet f
            let page = start.Factsheets
            let jumped, _ = update (State.FactsheetsMsg (ShowCategoryEntries household)) start
            let onLedger, _ = update (State.UrlChanged [ "ledger" ]) jumped
            let back, cmd = update (State.UrlChanged [ "steckbriefe" ]) onLedger
            Expect.isTrue
                (dispatched cmd |> List.exists (function State.FactsheetsMsg (Entered _) -> true | _ -> false))
                "die Seite wird betreten"
            let entered, _ = pageStep (Entered today) back.Factsheets
            Expect.equal entered.Panel (Reading f.Id) "derselbe Steckbrief"
            Expect.equal entered.Sort ByDeadline "dieselbe Sortierung"
            Expect.equal entered.Filter (OnlyKind Insurance) "derselbe Filter"
            Expect.equal entered.Overview page.Overview "der Stand bleibt stehen, kein Skeleton"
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
