module Tests.BuddyFaceTests

// design-system-de2yr: Buddys Gesicht zeigt den Budgetstatus des laufenden Monats. Die Regel (`Status.budgetStatus`), das
// Lesen auf jeder Seite (`BudgetFace`, `State.updateWith`) und wann das Gesicht wechselt (`BuddyFace`). Wechsel und Flug im
// Browser prüft `scripts/buddy-flug.test.mjs`.

open System
open Expecto
open Microsoft.FSharp.Reflection
open Shared.Domain
open Shared.Budgeting
open Types
open Client.DesignSystem
open Client.DesignSystem.BuddyFace
open Components.Budget.Status

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

let private categoryWith (available: decimal) (missing: decimal option) : BudgetCategory =
    { Id = Guid.NewGuid(); Name = "Essen"; Assigned = eur 0m; Activity = eur 0m; Available = eur available
      Underfunded = missing |> Option.map eur; Target = None; Pause = None; Deactivated = None }

let private monthOf (key: string) (toDistribute: decimal) (overspent: decimal option) (categories: BudgetCategory list) : BudgetMonth =
    { Month = key; ToBeBudgeted = eur toDistribute; Groups = [ { Name = "Alltag"; Categories = categories } ]; CopiedAt = None
      MonthOverspent = overspent |> Option.map eur; PreviousMonthOverspent = None
      MonthOverspentParts = None; PreviousMonthOverspentParts = None; OpenExpectedIncome = None }

let private november = "2026-11-01"
let private month = monthOf november

[<Tests>]
let statusTests =
    testList "Budgetstatus" [
        testCase "Grün: nichts überzogen und kein Target offen, auch mit Geld in Zu verteilen" <| fun () ->
            for toDistribute in [ 0m; 120m ] do
                Expect.equal (budgetStatus (month toDistribute (Some 0m) [ categoryWith 40m (Some 0m); categoryWith 0m None ])) StatusGreen $"{toDistribute}"

        testCase "Gelb: einem Target fehlt noch Geld, ein pausiertes zählt nicht" <| fun () ->
            let missing = categoryWith 40m (Some 0.01m)
            Expect.equal (budgetStatus (month 0m (Some 0m) [ missing ])) StatusYellow "ein Cent fehlt"
            Expect.equal (budgetStatus (month 0m (Some 0m) [ { missing with Pause = Some PausedInBb } ])) StatusGreen "pausiert"

        testCase "Rot: Zu verteilen ist im Minus, auch ohne Überziehung" <| fun () ->
            Expect.equal (budgetStatus (month -0.01m (Some 0m) [])) StatusRed "ein Cent im Minus"

        testCase "Eine Überziehung genau so hoch wie Zu verteilen ist gelb, ein Cent mehr ist rot" <| fun () ->
            Expect.equal (budgetStatus (month 120m (Some -120m) [ categoryWith -120m None ])) StatusYellow "genau gedeckt"
            Expect.equal (budgetStatus (month 120m (Some -120.01m) [ categoryWith -120.01m None ])) StatusRed "ein Cent zu wenig"

        testCase "Die Überziehung des Monats zählt auch ohne überzogene Kategorie in der Liste: Buchung ohne Kategorie, gelöschte Kategorie" <| fun () ->
            Expect.equal (budgetStatus (month 100m (Some -20m) [ categoryWith 40m None ])) StatusYellow "Geld reicht"
            Expect.equal (budgetStatus (month 10m (Some -20m) [ categoryWith 40m None ])) StatusRed "Geld reicht nicht"

        testCase "Ohne Überziehung aus BBs Kette zählt die Summe der negativen Verfügbar, Guthaben gleicht sie nicht aus" <| fun () ->
            let categories = [ categoryWith -60m None; categoryWith -60m None; categoryWith 500m None ]
            Expect.equal (budgetStatus (month 120m None categories)) StatusYellow "genau gedeckt"
            Expect.equal (budgetStatus (month 119.99m None categories)) StatusRed "ein Cent zu wenig"
            Expect.equal (budgetStatus (month 0m None [ categoryWith 500m None ])) StatusGreen "nichts überzogen"

        // budgeting-wht0m, ADR 0127 Punkt 6
        testCase "Decken die erwarteten Einnahmen Minus und Überziehung zusammen, ist er gelb statt rot, ein Cent zu wenig bleibt rot" <| fun () ->
            let expecting amount month = { month with OpenExpectedIncome = Some (eur amount) }
            Expect.equal (budgetStatus (month -182.9m (Some 0m) [] |> expecting 182.9m)) StatusYellow "nur das Minus, genau gedeckt"
            Expect.equal (budgetStatus (month -182.9m (Some 0m) [] |> expecting 182.89m)) StatusRed "ein Cent zu wenig"
            Expect.equal (budgetStatus (month -182.9m (Some -20m) [ categoryWith -20m None ] |> expecting 202.9m)) StatusYellow "mit Überziehung, genau gedeckt"
            Expect.equal (budgetStatus (month -182.9m (Some -20m) [ categoryWith -20m None ] |> expecting 202.89m)) StatusRed "mit Überziehung, ein Cent zu wenig"
            Expect.equal (budgetStatus (month 10m (Some -20m) [] |> expecting 10m)) StatusYellow "die Überziehung allein"
            Expect.equal (budgetStatus (month 0m (Some 0m) [ categoryWith 40m None ] |> expecting 560m)) StatusGreen "ohne Minus ändern sie nichts"
    ]

// ============================================
// Welches Gesicht zu sehen ist (BuddyFace)
// ============================================

type private Step =
    /// Ein Status ist gelesen.
    | Reads of Face
    /// Flug starten.
    | Starts
    /// Buddy tauscht im Flug, was der Status verlangt.
    | Swaps
    /// Der laufende Wechsel oder Flug endet.
    | Ends

let private isTurn (state: State) = match state.Activity with Turning _ -> true | _ -> false

/// Führt die Schritte aus und nennt je Schritt den Zustand danach. Ein Schritt, der gerade nicht vorkommen kann, fällt weg.
let private walk (animated: bool) (first: State) (steps: Step list) : (Step * State) list =
    (([], first), steps)
    ||> List.fold (fun (seen, state) step ->
        let next =
            match step with
            | Reads face -> Some (want animated face state)
            | Starts -> takeOff state
            | Swaps when state.Activity = Flying -> Some (swappedInFlight state)
            | Ends when state.Activity <> Resting -> Some (ended animated state)
            | Swaps
            | Ends -> None
        match next with
        | Some after -> (step, after) :: seen, after
        | None -> seen, state)
    |> fst
    |> List.rev

let rec private sequences (length: int) : Step list list =
    if length = 0 then [ [] ]
    else
        [ for rest in sequences (length - 1) do
              for step in [ Reads Green; Reads Yellow; Reads Red; Starts; Swaps; Ends ] -> step :: rest ]

let private lastRead (steps: Step list) = steps |> List.rev |> List.tryPick (function Reads face -> Some face | _ -> None)

/// Lässt alles auslaufen, was noch läuft.
let rec private settled (state: State) = if state.Activity = Resting then state else settled (ended true state)

[<Tests>]
let faceTests =
    testList "Buddys Gesicht" [
        testCase "Der erste Status kommt ohne Wechsel, bis dahin steht das grüne Gesicht" <| fun () ->
            let first = start None
            Expect.equal first.Shown Green "vor dem ersten Status"
            let known = want true Red first
            Expect.equal (known.Shown, known.Activity, known.Known) (Red, Resting, true) "sofort rot"

        testCase "BB startet mit dem gemerkten Gesicht und wechselt nur, wenn der gelesene Status abweicht" <| fun () ->
            let first = start (Some Yellow)
            Expect.equal first.Shown Yellow "gemerkt"
            Expect.equal (want true Yellow first).Activity Resting "gleicher Status"
            Expect.equal (want true Red first).Activity (Turning Red) "anderer Status"

        testCase "Neue Zahlen mit gleichem Status lösen keinen Wechsel aus" <| fun () ->
            let turned = start (Some Green) |> want true Yellow |> ended true
            Expect.equal (turned.Shown, turned.Activity) (Yellow, Resting) "ein Wechsel"
            Expect.equal (want true Yellow turned) turned "der zweite gelbe Status ändert nichts"

        testCase "Ändert sich der Status während des Wechsels, folgt genau ein Wechsel zum letzten Stand" <| fun () ->
            let turning = start (Some Green) |> want true Yellow
            let first = turning |> want true Green |> want true Red |> ended true
            Expect.equal (first.Shown, first.Activity) (Yellow, Turning Red) "der nächste Wechsel führt zu Rot"
            let last = ended true first
            Expect.equal (last.Shown, last.Activity) (Red, Resting) "danach ist Ruhe"
            let same = turning |> want true Red |> want true Yellow |> ended true
            Expect.equal (same.Shown, same.Activity) (Yellow, Resting) "zurück auf Gelb: kein zweiter Wechsel"

        testCase "Nach einem Tausch im Flug steht das Gesicht in der Kachel, ohne zweiten Wechsel" <| fun () ->
            let flying = start (Some Green) |> takeOff |> Option.get |> want true Red
            Expect.equal (flying.Shown, flying.Activity) (Green, Flying) "bis zum Blinzeln das alte"
            let landed = flying |> swappedInFlight |> ended true
            Expect.equal (landed.Shown, landed.Activity) (Red, Resting) "gelandet"
            Expect.equal (ended true flying).Activity (Turning Red) "kam der Status zu spät für das Blinzeln, folgt der Wechsel"

        testCase "Ohne Animation steht das neue Gesicht sofort da" <| fun () ->
            let still = start (Some Green) |> want false Red
            Expect.equal (still.Shown, still.Activity) (Red, Resting) "weniger Bewegung oder kein Kopf"

        // Doktrin Punkt 20: alle Reihenfolgen, das Orakel kennt nur die Schritte.
        testCase "In jeder Reihenfolge von Status, Flug und Ende schließen sich Flug und Wechsel aus, und am Ende steht der letzte Status" <| fun () ->
            for remembered in [ None; Some Green; Some Red ] do
                for steps in sequences 5 do
                    let first = start remembered
                    // Der Text nur im Fehlerfall: je Reihenfolge gebaut, kostete er Sekunden.
                    let holds (ok: bool) (what: string) = if not ok then failtest $"{remembered} {steps}: {what}"
                    let states = walk true first steps
                    for (_, before), (step, after) in List.pairwise ((Ends, first) :: states) do
                        // Ein neuer Wechsel beginnt nie mitten in einem Wechsel oder Flug und nie zum gezeigten Gesicht.
                        if isTurn after && after.Activity <> before.Activity then
                            holds (before.Activity = Resting || step = Ends) "Wechsel in Ruhe"
                            holds (after.Activity <> Turning after.Shown) "Wechsel ändert etwas"
                        if after.Activity = Flying && before.Activity <> Flying then
                            holds (before.Activity = Resting) "Flug aus der Ruhe"
                        if step <> Swaps && before.Known && isTurn before && step <> Ends then
                            holds (after.Shown = before.Shown) "im Wechsel bleibt der Stand bis zum Ende"
                    let last = states |> List.tryLast |> Option.map snd |> Option.defaultValue first |> settled
                    let expected = lastRead steps |> Option.orElse remembered |> Option.defaultValue Green
                    holds (last.Shown = expected) $"letzter Status {expected}, gezeigt {last.Shown}"

        testCase "Das gemerkte Gesicht liest sich zurück, Unbekanntes zählt wie der erste Besuch" <| fun () ->
            for face in [ Green; Yellow; Red ] do
                Expect.equal (ofKey (key face)) (Some face) $"{face}"
            Expect.isNone (ofKey "blau") "unbekannt"
    ]

// ============================================
// Wann der Status gelesen wird (BudgetFace)
// ============================================

type private Probe =
    { Asked: ResizeArray<string>
      Shown: ResizeArray<Face>
      mutable Answer: Result<BudgetMonth, string> }

let private probe () = { Asked = ResizeArray(); Shown = ResizeArray(); Answer = Error "Netz" }

let private portsOf (probe: Probe) : BudgetFace.Ports =
    { LoadMonth = fun month -> async { probe.Asked.Add month; return probe.Answer }
      Show = probe.Shown.Add }

let private rootPorts (probe: Probe) : State.UpdatePorts =
    { GetCategories = (fun () -> async { return Ok [] })
      LoadFactsheetOverview = (fun () -> async { return Error "nicht gefragt" })
      BudgetFace = portsOf probe }

let private noon (day: DateTime) = day.AddHours 12.0
let private dec31 = DateTime(2026, 12, 31)
let private jan1 = DateTime(2027, 1, 1)
let private december = "2026-12-01"
let private january = "2027-01-01"
let private green key = monthOf key 0m (Some 0m) []
let private yellow key = monthOf key 50m (Some -20m) []
let private red key = monthOf key 10m (Some -20m) []

/// Die Antwort auf das jüngste Lesen, samt Effekt.
let private answer (probe: Probe) (now: DateTime) (result: Result<BudgetMonth, string>) (model: BudgetFace.Model) =
    let next, cmd = BudgetFace.update (portsOf probe) (BudgetFace.MonthRead (model.Request, now, result)) model
    cmd |> List.iter (fun effect -> effect ignore)
    next

type private ReadStep =
    /// BB ändert das Budget, der Status auf dem Server ist danach ein anderer.
    | Changes
    /// Das älteste laufende Lesen antwortet mit dem Stand von seinem Start.
    | Answers
    /// Das älteste laufende Lesen scheitert.
    | Fails
    /// Eine Seite zeigt den Stand des Servers.
    | Sees
    /// BB kommt in den Vordergrund.
    | Returns

let rec private readSequences (length: int) : ReadStep list list =
    if length = 0 then [ [] ]
    else
        [ for rest in readSequences (length - 1) do
              for step in [ Changes; Answers; Fails; Sees; Returns ] -> step :: rest ]

let private send (probe: Probe) (msg: BudgetFace.Msg) (model: BudgetFace.Model) = BudgetFace.update (portsOf probe) msg model |> fst

[<Tests>]
let readTests =
    testList "Buddys Gesicht liest den laufenden Monat" [
        testCase "Der gelesene Monat gibt das Gesicht vor, gefragt wird nach dem laufenden Monat" <| fun () ->
            for read, face in [ green december, Green; yellow december, Yellow; red december, Red ] do
                let probe = probe ()
                probe.Answer <- Ok read
                let _, cmd = BudgetFace.update (portsOf probe) (BudgetFace.Needed dec31) BudgetFace.init
                let read = Tests.CmdTiming.firstDispatchedAfter 3000 cmd |> fst
                Expect.sequenceEqual probe.Asked [ december ] "Monat"
                let _, shown = BudgetFace.update (portsOf probe) read { BudgetFace.init with Request = 1 }
                shown |> List.iter (fun effect -> effect ignore)
                Expect.sequenceEqual probe.Shown [ face ] "Gesicht"

        testCase "Eine überholte Antwort ändert nichts" <| fun () ->
            let probe = probe ()
            let first = send probe (BudgetFace.Needed dec31) BudgetFace.init
            let second = send probe (BudgetFace.Needed dec31) first
            let done' = answer probe (noon dec31) (Ok (red december)) second
            let late, cmd = BudgetFace.update (portsOf probe) (BudgetFace.MonthRead (first.Request, noon dec31, Ok (green december))) done'
            cmd |> List.iter (fun effect -> effect ignore)
            Expect.equal late done' "Stand"
            Expect.sequenceEqual probe.Shown [ Red ] "nur die jüngste"

        testCase "Ist der Monat nicht lesbar, bleibt das letzte Gesicht, und der nächste Vordergrund liest wieder" <| fun () ->
            let probe = probe ()
            let read = send probe (BudgetFace.Needed dec31) BudgetFace.init |> answer probe (noon dec31) (Ok (yellow december))
            let failed = send probe (BudgetFace.Needed dec31) read |> answer probe (noon dec31) (Error "Netz")
            Expect.sequenceEqual probe.Shown [ Yellow ] "kein anderes Gesicht"
            Expect.equal failed.Status (Some StatusYellow) "letzter Stand"
            Expect.isTrue (send probe (BudgetFace.Refresh (noon dec31, dec31)) failed).Reading "liest wieder"
            let never = send probe (BudgetFace.Needed dec31) BudgetFace.init |> answer probe (noon dec31) (Error "Netz")
            Expect.sequenceEqual probe.Shown [ Yellow ] "auch ohne Stand kein Gesicht"
            Expect.isTrue (send probe (BudgetFace.Refresh (noon dec31, dec31)) never).Reading "auch dann liest er wieder"

        testCase "Im Vordergrund liest er erst nach mehr als zwei Minuten nach" <| fun () ->
            let probe = probe ()
            let read = send probe (BudgetFace.Needed dec31) BudgetFace.init |> answer probe (noon dec31) (Ok (green december))
            let back (seconds: float) = (send probe (BudgetFace.Refresh ((noon dec31).AddSeconds seconds, dec31)) read).Reading
            Expect.isFalse (back 120.0) "zwei Minuten"
            Expect.isTrue (back 121.0) "mehr als zwei Minuten"

        testCase "Beginnt ein neuer Monat, liest er ihn auch mit frischem Stand" <| fun () ->
            let probe = probe ()
            let read = send probe (BudgetFace.Needed dec31) BudgetFace.init |> answer probe (dec31.AddHours 23.99) (Ok (red december))
            let _, cmd = BudgetFace.update (portsOf probe) (BudgetFace.Refresh (jan1.AddSeconds 20.0, jan1)) read
            Tests.CmdTiming.firstDispatchedAfter 3000 cmd |> ignore
            Expect.sequenceEqual probe.Asked [ january ] "der neue Monat"

        testCase "Zeigt eine Seite den laufenden Monat mit anderem Status, liest er nach; ein anderer Monat oder derselbe Status nicht" <| fun () ->
            let probe = probe ()
            let read = send probe (BudgetFace.Needed dec31) BudgetFace.init |> answer probe (noon dec31) (Ok (green december))
            let reads seen model = (send probe (BudgetFace.MonthSeen seen) model).Request <> model.Request
            Expect.isTrue (reads (red december) read) "anderer Status, etwa nach einer Änderung am Handy"
            Expect.isFalse (reads { green december with ToBeBudgeted = eur 99m } read) "andere Zahlen, gleicher Status"
            Expect.isFalse (reads (red november) read) "Roman blättert im November"
            let reading = send probe (BudgetFace.Needed dec31) read
            Expect.isFalse (reads (red december) reading) "es liest schon"
            Expect.isFalse (reads (red december) BudgetFace.init) "vor dem ersten Lesen"
            let failed = send probe (BudgetFace.Needed dec31) BudgetFace.init |> answer probe (noon dec31) (Error "Netz")
            Expect.isTrue (reads (green december) failed) "das eigene Lesen scheiterte bisher, die Seite kommt durch"

        testCase "Bei offener App beginnt ein neuer Monat genau einmal" <| fun () ->
            Expect.isNone (BudgetFace.newMonth december dec31) "am letzten Tag noch nicht"
            Expect.equal (BudgetFace.newMonth december jan1) (Some january) "am ersten Tag"
            Expect.isNone (BudgetFace.newMonth january jan1) "danach nicht wieder"

        // Doktrin Punkt 20. Das Orakel ist der Status auf dem Server.
        testCase "In jeder Reihenfolge von Änderung, Antwort und Vordergrund zeigt das Gesicht am Ende den Stand des Servers" <| fun () ->
            for steps in readSequences 5 do
                let probe = probe ()
                let mutable model = BudgetFace.init
                let mutable server = [ green december; yellow december; red december ]
                let mutable underway : (int * BudgetMonth) list = []
                let send msg =
                    let next, cmd = BudgetFace.update (portsOf probe) msg model
                    model <- next
                    if not (List.isEmpty cmd) then underway <- underway @ [ next.Request, List.head server ]
                let answer (failed: bool) =
                    match underway with
                    | [] -> ()
                    | (request, read) :: rest ->
                        underway <- rest
                        let result = if failed then Error "Netz" else Ok read
                        let next, cmd = BudgetFace.update (portsOf probe) (BudgetFace.MonthRead (request, noon dec31, result)) model
                        model <- next
                        cmd |> List.iter (fun effect -> effect ignore)
                let refresh () = send (BudgetFace.Refresh (noon dec31, dec31))
                send (BudgetFace.Needed dec31)
                for step in steps do
                    match step with
                    | Changes ->
                        server <- List.tail server @ [ List.head server ]
                        send (BudgetFace.Needed dec31)
                    | Answers -> answer false
                    | Fails -> answer true
                    | Sees -> send (BudgetFace.MonthSeen (List.head server))
                    | Returns -> refresh ()
                refresh ()
                while not (List.isEmpty underway) do answer false
                let expected = BudgetFace.faceOf (budgetStatus (List.head server))
                // Der Text nur im Fehlerfall: je Reihenfolge gebaut, kostete er Sekunden.
                if Seq.tryLast probe.Shown <> Some expected then failtest $"{steps}: {Seq.tryLast probe.Shown} statt {expected}"
    ]

// ============================================
// Root: jede Änderung am Budget, auf jeder Seite
// ============================================

/// Die Nachrichten eines Schritts am Root-`update`. Effekte mit Gerätespeicher oder Proxy laufen unter .NET nicht.
let private dispatched (cmd: Elmish.Cmd<'msg>) : 'msg list =
    let sent = ResizeArray<'msg>()
    for effect in cmd do
        try effect sent.Add with _ -> ()
    List.ofSeq sent

let private asksForFace (msg: State.Msg) = match msg with State.BudgetFaceMsg (BudgetFace.Needed _) -> true | _ -> false

let private timesAsked (msg: State.Msg) (model: State.Model) : int =
    State.updateWith (rootPorts (probe ())) msg model |> snd |> dispatched |> List.filter asksForFace |> List.length

let private report : ApplyReport = { ApplicationId = "a"; Month = november; Lines = []; ActualToBeBudgeted = None }
let private id = Guid.NewGuid()

/// Jede Antwort der Budget-Seite auf einen schreibenden Befehl: Name, gelungen, abgelehnt (`None`, wo ein Abbruch eine eigene
/// Nachricht ist), abgebrochen.
let private budgetAnswers : (string * Components.Budget.Types.Msg list * Components.Budget.Types.Msg list) list =
    let ok = Ok report
    let no = Error "abgelehnt"
    let target = TargetWritten None
    [ "Zuweisen", [ Components.Budget.Types.AssignAnswered ok; Components.Budget.Types.AssignCallLost "Netz" ], [ Components.Budget.Types.AssignAnswered no ]
      "Verschieben", [ Components.Budget.Types.MoveAnswered ok; Components.Budget.Types.MoveCallLost "Netz" ], [ Components.Budget.Types.MoveAnswered no ]
      "Targets anwenden", [ Components.Budget.Types.TargetsApplied (Ok (Applied report)); Components.Budget.Types.TargetsApplyLost "Netz" ], [ Components.Budget.Types.TargetsApplied no ]
      "Target", [ Components.Budget.Types.TargetChangeAnswered (id, november, Ok target); Components.Budget.Types.TargetChangeCallLost (id, november, "Netz") ], [ Components.Budget.Types.TargetChangeAnswered (id, november, no) ]
      "Pause", [ Components.Budget.Types.TargetPauseAnswered (id, november, Ok None); Components.Budget.Types.TargetPauseCallLost (id, november, "Netz") ], [ Components.Budget.Types.TargetPauseAnswered (id, november, no) ]
      "Pause aus der Vorschau", [ Components.Budget.Types.PreviewPauseAnswered (1, november, id, PauseTarget, Ok None); Components.Budget.Types.PreviewPauseCallLost (1, november, id, PauseTarget, "Netz") ], [ Components.Budget.Types.PreviewPauseAnswered (1, november, id, PauseTarget, no) ]
      "Minus ausgleichen", [ Components.Budget.Types.BalanceMsg (Components.Budget.Balance.Answered (1, ok)); Components.Budget.Types.BalanceMsg (Components.Budget.Balance.CallLost (1, "Netz"))
                             Components.Budget.Types.BalanceMsg (Components.Budget.Balance.UndoAnswered (1, ok)); Components.Budget.Types.BalanceMsg (Components.Budget.Balance.UndoLost (1, "Netz")) ],
                           [ Components.Budget.Types.BalanceMsg (Components.Budget.Balance.Answered (1, no)); Components.Budget.Types.BalanceMsg (Components.Budget.Balance.UndoAnswered (1, no)) ]
      "Überzogenes decken", [ Components.Budget.Types.ExplanationMsg (Components.Budget.Overspent.CoverAnswered (1, ok)); Components.Budget.Types.ExplanationMsg (Components.Budget.Overspent.CoverCallLost 1)
                              Components.Budget.Types.ExplanationMsg (Components.Budget.Overspent.UndoAnswered (1, ok)); Components.Budget.Types.ExplanationMsg (Components.Budget.Overspent.UndoLost 1) ],
                            [ Components.Budget.Types.ExplanationMsg (Components.Budget.Overspent.CoverAnswered (1, no)); Components.Budget.Types.ExplanationMsg (Components.Budget.Overspent.UndoAnswered (1, no)) ]
      "Kategorie verwalten",
      [ for result in [ Ok (); Error (Components.Budget.Categories.SaveLost "Netz") ] do
            Components.Budget.Types.CategoryAdminMsg (Components.Budget.Categories.ActiveSaved result)
            Components.Budget.Types.CategoryAdminMsg (Components.Budget.Categories.Reactivated (id, result))
            Components.Budget.Types.CategoryAdminMsg (Components.Budget.Categories.GroupActiveSaved result)
            Components.Budget.Types.CategoryAdminMsg (Components.Budget.Categories.GroupReactivated (id, result))
        Components.Budget.Types.CategoryAdminMsg (Components.Budget.Categories.CategorySaved (Ok id)) ],
      [ Components.Budget.Types.CategoryAdminMsg (Components.Budget.Categories.ActiveSaved (Error (Components.Budget.Categories.SaveRefused "nein"))) ] ]

/// Antworten, die den Status nicht ändern: Abfragen, Name und Reihenfolge, Ausblenden der Leiste.
let private withoutEffect : Set<string> =
    set [ "FrameLoaded"; "FrameRefreshed"; "Loaded"; "Reloaded"; "MonthStartHideAnswered"; "MonthStartHideLost"; "MonthStartCheckLoaded"
          "PreviewLoaded"; "RecentCounterpartsLoaded"; "GeneralHistoryLoaded"; "CategoryEntriesLoaded"; "CategoryHistoryLoaded"
          "CategoryHistoryReloaded"; "TargetCheckLoaded"; "TargetCheckReloaded"
          "Categories.Loaded"; "Categories.Reloaded"; "Categories.GroupSaved"; "Categories.OrderSaved" ]

/// Die Fälle einer Nachricht, die eine Antwort tragen: mit `Result` oder dem Namen nach ein Abbruch.
let private answerCases (msgType: Type) : Set<string> =
    FSharpType.GetUnionCases msgType
    |> Array.filter (fun case ->
        case.Name.EndsWith "Lost" || case.GetFields () |> Array.exists (fun f -> f.PropertyType.ToString().Contains "FSharpResult"))
    |> Array.map (fun case -> case.Name)
    |> Set.ofArray

let private caseOf (msg: 'msg) = (FSharpValue.GetUnionFields (msg, typeof<'msg>) |> fst).Name

let private pages = [ Overview; Ledger; Budget; Settings; Reports; Factsheets; LedgerRules; Review ]

[<Tests>]
let rootTests =
    testList "Buddys Gesicht folgt jeder Änderung am Budget" [
        for name, writes, refusals in budgetAnswers do
            testCase $"Nach „{name}“ liest das Gesicht auf jeder Seite einmal neu, nach einer Ablehnung nicht" <| fun () ->
                for page in pages do
                    for msg in writes do
                        Expect.equal (timesAsked (State.BudgetMsg msg) (RootModelFixture.rootModel page)) 1 $"{page}: {msg}"
                    for msg in refusals do
                        Expect.equal (timesAsked (State.BudgetMsg msg) (RootModelFixture.rootModel page)) 0 $"{page}: {msg}"

        testCase "Name, Reihenfolge, Ausblenden der Leiste und das Zeigen des Abrufs lesen nicht neu" <| fun () ->
            for page in pages do
                for msg in
                    [ State.BudgetMsg (Components.Budget.Types.CategoryAdminMsg (Components.Budget.Categories.GroupSaved ("Alltag", Ok id)))
                      State.BudgetMsg (Components.Budget.Types.CategoryAdminMsg (Components.Budget.Categories.OrderSaved (id, Ok ())))
                      State.BudgetMsg (Components.Budget.Types.MonthStartHideAnswered (Ok ()))
                      State.FetchMsg Components.Fetch.Types.ResultShown ] do
                    Expect.equal (timesAsked msg (RootModelFixture.rootModel page)) 0 $"{page}: {msg}"

        // budgeting-wht0m: die offene Summe steckt im Budgetstatus.
        testCase "Nach dem Speichern und Entfernen einer erwarteten Einnahme liest das Gesicht auf jeder Seite neu, nach einer Ablehnung nicht" <| fun () ->
            let save : ExpectedIncomeSave = { Target = StoredExpectedIncome id; Name = "Kindergeld"; Amount = eur 500m; LatestDay = 20 }
            let asked msg page = timesAsked (State.SettingsMsg (Components.Settings.Types.ExpectedIncomesMsg msg)) (RootModelFixture.rootModel page)
            for page in pages do
                for msg in
                    [ Components.Settings.ExpectedIncomes.Saved (save, Ok (Ok []))
                      Components.Settings.ExpectedIncomes.Saved (save, Ok (Error "nicht neu gelesen"))
                      Components.Settings.ExpectedIncomes.SaveAnswerLost (save, "Netz")
                      Components.Settings.ExpectedIncomes.Removed (id, Ok ())
                      Components.Settings.ExpectedIncomes.Removed (id, Error (Client.CallBroken "Netz")) ] do
                    Expect.equal (asked msg page) 1 $"{page}: {msg}"
                for msg in
                    [ Components.Settings.ExpectedIncomes.Saved (save, Error [ "nein" ])
                      Components.Settings.ExpectedIncomes.Removed (id, Error (Client.CallRefused "nein"))
                      Components.Settings.ExpectedIncomes.Loaded (0, Ok []) ] do
                    Expect.equal (asked msg page) 0 $"{page}: {msg}"

        testCase "Jede Antwort der Budget-Seite ist eingeordnet" <| fun () ->
            let sent = budgetAnswers |> List.collect (fun (_, writes, _) -> writes)
            let named =
                sent
                |> List.map (function
                    | Components.Budget.Types.BalanceMsg msg -> "Balance." + caseOf msg
                    | Components.Budget.Types.ExplanationMsg msg -> "Overspent." + caseOf msg
                    | Components.Budget.Types.CategoryAdminMsg msg -> "Categories." + caseOf msg
                    | msg -> caseOf msg)
                |> Set.ofList
            let inner (prefix: string) (msgType: Type) = answerCases msgType |> Set.map (fun name -> prefix + name)
            let all =
                Set.unionMany
                    [ answerCases typeof<Components.Budget.Types.Msg>
                      inner "Balance." typeof<Components.Budget.Balance.Msg>
                      inner "Overspent." typeof<Components.Budget.Overspent.Msg>
                      inner "Categories." typeof<Components.Budget.Categories.Msg> ]
            Expect.equal (Set.union named withoutEffect) all "neue Antwort: in `budgetAnswers` oder `withoutEffect` eintragen"

        // Welche Antwort des Kassenbuchs das Budget ändert, prüft die Tabelle in LedgerChangeFollowUpsTests.
        testCase "Nach dem Anlegen, Ändern, Löschen und Kategorisieren einer Buchung liest das Gesicht auf jeder Seite neu" <| fun () ->
            let outcome : CategoryChangeOutcome =
                { Previous = None; Change = CategoryChanged; PreviousTransferAccountId = None; LinkedCounterpartDate = None; ChangedEntries = None }
            let amount : AmountOutcome = { PreviousAmount = eur -1m; CurrentAmount = eur -2m; AmountChange = AmountChanged; CounterpartEntryId = None }
            for page in pages do
                for msg in
                    [ Components.Ledger.Types.CaptureSubmitted (Ok { EntryId = id; AccountName = "Giro" })
                      Components.Ledger.Types.AmountSet (id, Ok amount)
                      Components.Ledger.Types.EntryDeleteFinished (id, Ok ())
                      Components.Ledger.Types.EntryCategorySet (id, None, Ok outcome)
                      Components.Ledger.Types.EntryCategorySet (id, None, Error (Client.CallBroken "Netz")) ] do
                    Expect.equal (timesAsked (State.LedgerMsg msg) (RootModelFixture.rootModel page)) 1 $"{page}: {msg}"
                let refused = Components.Ledger.Types.EntryDeleteFinished (id, Error (Client.CallRefused "weg"))
                Expect.equal (timesAsked (State.LedgerMsg refused) (RootModelFixture.rootModel page)) 0 $"{page}: abgelehnt"

        // Vor der TAN der Comdirect ist die ING schon importiert.
        testCase "Nach einem Abruf der Bank und vor der TAN liest das Gesicht auf jeder Seite neu" <| fun () ->
            let session (status: SyncSessionStatus) : SyncSession =
                { Id = SyncSessionId (Guid.NewGuid()); StartedAt = noon dec31; CompletedAt = None; Status = status; Trigger = Manual
                  Counts = emptyFetchCounts; Banks = [] }
            for page in pages do
                for label, msg in
                    [ "Ergebnis", Components.Fetch.Types.SyncStarted (Ok (Fetched (session Completed)))
                      "vor der TAN", Components.Fetch.Types.SyncStarted (Ok (TanRequired (session AwaitingTan)))
                      "nach der TAN", Components.Fetch.Types.TanConfirmed (Ok (session Completed))
                      "Fehler nach der ING", Components.Fetch.Types.TanConfirmed (Error (SyncError.SessionNotFound (Guid.NewGuid()))) ] do
                    Expect.equal (timesAsked (State.FetchMsg msg) (RootModelFixture.rootModel page)) 1 $"{page}: {label}"

        testCase "Der Vordergrund mit altem Stand und ein widersprechender Monat einer Seite lassen das Gesicht nachlesen" <| fun () ->
            let read : BudgetFace.Model =
                { Status = Some StatusGreen; Month = december; ReadAt = Some (noon dec31); Request = 7; Reading = false }
            let readsOn page msg =
                let model = { RootModelFixture.rootModel page with BudgetFace = read }
                (State.updateWith (rootPorts (probe ())) msg model |> fst).BudgetFace.Request = 8
            for page in pages do
                Expect.isTrue (readsOn page (State.VisibilityChanged ((noon dec31).AddMinutes 3.0, dec31))) $"{page}: Stand drei Minuten alt"
                Expect.isFalse (readsOn page (State.VisibilityChanged ((noon dec31).AddMinutes 1.0, dec31))) $"{page}: Stand frisch"
            for msg in
                [ State.OverviewMsg (Components.Overview.Types.MonthLoaded (0, Ok (red december)))
                  State.BudgetMsg (Components.Budget.Types.Loaded (0, Ok (red december)))
                  State.BudgetMsg (Components.Budget.Types.Reloaded (0, Ok (red december))) ] do
                Expect.isTrue (readsOn Overview msg) $"{msg}"

        testCase "Der gelesene Status zeigt sein Gesicht über das Root-Update" <| fun () ->
            let probe = probe ()
            probe.Answer <- Ok (red december)
            let asked, cmd = State.updateWith (rootPorts probe) (State.BudgetFaceMsg (BudgetFace.Needed dec31)) (RootModelFixture.rootModel Reports)
            let read = Tests.CmdTiming.firstDispatchedAfter 3000 cmd |> fst
            State.updateWith (rootPorts probe) read asked |> snd |> dispatched |> ignore
            Expect.sequenceEqual probe.Shown [ Red ] "rot"
    ]
