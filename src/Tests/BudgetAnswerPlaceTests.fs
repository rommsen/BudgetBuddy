module Tests.BudgetAnswerPlaceTests

// budgeting-nv1td: wo eine Ablehnung oder ein unklarer Ausgang steht, wenn Roman die Budget-Seite, Targets prüfen oder
// nur die Kategorie gewechselt hat. Bug: Die Auswahl blieb beim Verlassen stehen, und die Meldung landete in einem
// Panel, das niemand sieht, oder ohne Namen im Panel der neuen Kategorie. Jeder Fall geht durch das echte `update`.

open System
open Expecto
open Shared.Domain
open Shared.Budgeting
open Types
open Components.Budget.Types
open Components.Budget.Targets
open Components.Budget.Moves

/// Der Satz im Meldungsplatz zu Essen.
let private named = Tests.MoveMoneyClientTests.namedText "Essen"

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

let private current = "2026-11-01"
let private food = Guid.Parse "00000000-0000-0000-0000-0000000f1701"
let private clothes = Guid.Parse "00000000-0000-0000-0000-0000000f1702"

let private target (goal: decimal) : Target =
    { Goal = eur goal; Rhythm = Months 1; Kind = Need; Date = None; NeedsWholeAmount = Some true; Day = Some 15; CreatedIn = None }

let private category (id: Guid) (name: string) : BudgetCategory =
    { Id = id; Name = name; Assigned = eur 100m; Activity = eur 0m; Available = eur 100m
      Underfunded = Some (eur 50m); Target = Some (target 100m); Pause = None; Deactivated = None }

let private monthOf (key: string) (categories: BudgetCategory list) : BudgetMonth =
    { Month = key
      ToBeBudgeted = eur 500m
      MonthOverspent = None; PreviousMonthOverspent = None; MonthOverspentParts = None; PreviousMonthOverspentParts = None; OpenExpectedIncome = None; CopiedAt = None
      Groups = [ { Name = "Alltag"; Categories = categories } ] }

let private month = monthOf current [ category food "Essen"; category clothes "Kleidung" ]

let private frame : BudgetFrame =
    { CurrentMonth = current; Months = [ "2026-10-01"; current ]; CategoryOrder = [ food; clothes ]; MonthStartHidden = [] }

/// Essen: Ausgaben 150 € je Monat gegen ein Target von 100 €, also mit Vorschlag.
let private checkData : TargetCheckData =
    { Month = current
      Today = "2026-11-06"
      Categories =
        [ { CategoryId = food
            Name = "Essen"
            GroupName = "Alltag"
            Target = Some (target 100m)
            Spending = [ for i in 0..11 -> { Month = DateTime(2025, 11, 1).AddMonths(i).ToString("yyyy-MM-01"); Activity = eur -150m } ]
            LastChange = None
            FirstBooking = None } ] }

let private step (msg: Msg) (model: Model) : Model * ExternalMsg =
    let model', _, external = Components.Budget.State.update msg model
    model', external

let private run (msgs: Msg list) (model: Model) : Model =
    msgs |> List.fold (fun current msg -> fst (step msg current)) model

let private entered : Model =
    { init () with Frame = Success frame; Month = Success month } |> run [ PageEntered ]
    |> fun m -> run [ Reloaded (m.MonthGeneration, Ok month) ] m

/// Die Meldung als Zeile im Panel oder als Meldung im Platz der App.
type private Place =
    | InPanel of SheetLineTone * string
    | InSlot of ToastType * string
    /// Im Meldungsplatz und dazu im offenen Sheet einer anderen Kategorie (budgeting-v7e3k).
    | InSlotAndSheet of ToastType * SheetLineTone * string
    | InRow of SheetLineTone * string
    | Silent

let private placeOf (model: Model, external: ExternalMsg) : Place =
    match external, model.SheetLine, model.TargetCheck.Note with
    | ShowToast (text, tone), None, None when model.OtherLine.IsSome ->
        let line = model.OtherLine.Value
        Expect.equal line.Text text "an beiden Plätzen derselbe Satz"
        Expect.isNone line.Undo "die Zeile zu einer anderen Kategorie trägt nie „Rückgängig“"
        InSlotAndSheet (tone, line.Tone, text)
    | NoOp, _, _ when model.OtherLine.IsSome -> failtest "eine Zeile zu einer anderen Kategorie ohne Meldung im Platz"
    | ShowToast (text, tone), None, None -> InSlot (tone, text)
    | NoOp, Some line, None -> InPanel (line.Tone, line.Text)
    | NoOp, None, Some note -> InRow (note.Tone, note.Text)
    | NoOp, None, None -> Silent
    | other -> failtest $"höchstens ein Platz, kam {other}"

/// Ein Aufruf zu Essen von der Budget-Seite: seine Schritte, Ablehnung und Abbruch mit dem Satz, den die Zeile im
/// offenen Panel zeigt, und die Antwort bei Erfolg.
type private Call =
    { Name: string
      Start: Msg list
      Refused: Msg * string
      Lost: Msg * string
      Done: Msg
      /// Lässt sich die Kategorie wechseln, solange der Aufruf läuft? Eine Verschiebung hält den Inspektor fest.
      Switches: bool }

let private reportOf (lines: (Guid * string * decimal * decimal) list) : ApplyReport =
    { ApplicationId = "a"
      Month = current
      Lines =
        lines
        |> List.map (fun (id, name, before, after) ->
            { CategoryId = id; CategoryName = name; OldAssigned = eur before; NewAssigned = eur after })
      ActualToBeBudgeted = None }

let private calls : Call list =
    let transfer mode = [ SwitchMoneyMode mode; TransferAmountChanged "5"; PickCounterpart (CategorySide clothes); ConfirmTransfer ]
    let moved = MoveAnswered (Ok (reportOf [ food, "Essen", 100m, 95m; clothes, "Kleidung", 100m, 105m ]))
    let move name start refused =
        { Name = name
          Start = start
          Refused = (MoveAnswered (Error "nein"), refused)
          Lost = (MoveCallLost "weg", "Ob verschoben wurde, ist unklar: weg. Der Stand wird gleich neu gelesen.")
          Done = moved
          Switches = false }
    [ { Name = "Zuweisen"
        Start = [ AssignTextChanged "120"; AssignFieldLeft ]
        Refused = (AssignAnswered (Error "nein"), "Nicht zugewiesen: nein")
        Lost = (AssignCallLost "weg", "Ob zugewiesen wurde, ist unklar: weg. Der Stand wird gleich neu gelesen.")
        Done = AssignAnswered (Ok (reportOf [ food, "Essen", 100m, 120m ]))
        Switches = true }
      move "Fehlbetrag" [ CoverMissing ] "Nicht zugewiesen: nein"
      move "Holen" (transfer TakeMode) "Nicht verschoben: nein"
      move "Abgeben" (transfer GiveMode) "Nicht verschoben: nein"
      move "Rückgängig" (transfer GiveMode @ [ moved; UndoMove ]) "Nicht verschoben: nein"
      { Name = "Pause"
        Start = [ SetTargetPause PauseTarget ]
        Refused = (TargetPauseAnswered (food, current, Error "nein"), "Pause nicht gespeichert: nein")
        Lost = (TargetPauseCallLost (food, current, "weg"), "Ob die Pause gespeichert ist, ist unklar: weg. Der Stand wird gleich neu gelesen.")
        Done = TargetPauseAnswered (food, current, Ok (Some PausedInBb))
        Switches = true }
      { Name = "Target speichern"
        Start = [ SelectInspectorTab TargetTab; TargetAmountChanged "120"; SaveTarget ]
        Refused = (TargetChangeAnswered (food, current, Error "nein"), "Target nicht gespeichert: nein")
        Lost = (TargetChangeCallLost (food, current, "weg"), Components.Budget.TargetFormCore.targetCallLostText true "weg")
        Done = TargetChangeAnswered (food, current, Ok (TargetWritten (Some (target 120m))))
        Switches = true } ]

let private running (call: Call) : Model =
    let model = entered |> run (SelectCategory food :: call.Start)
    let busy =
        not (List.isEmpty model.AssignQueue)
        || model.TabSend.IsSome
        || model.PauseCall <> PauseIdle
        || model.TargetCall <> TargetIdle
    Expect.isTrue busy $"Vorbedingung: {call.Name} läuft"
    model

/// Essen nicht gezeigt: Meldung mit Namen im Platz. Eine Ablehnung oder ein Abbruch außerhalb eines Panels von
/// Essen darf nie in einem Panel stehen.
let private expectNamed (way: string) (call: Call) (model: Model) =
    // infrastructure-wk8wp: Bug, ein Abbruch stand rot wie eine Ablehnung, eine Ablehnung des Targets gelb.
    for kind, (msg, text), expected in [ "Ablehnung", call.Refused, ToastError; "Abbruch", call.Lost, ToastWarning ] do
        match placeOf (step msg model) with
        | InSlot (tone, shown) ->
            Expect.equal shown (named text) $"{call.Name}, {way}, {kind}"
            Expect.equal tone expected $"{call.Name}, {way}, {kind}: Ton"
        | other -> failtest $"{call.Name}, {way}, {kind}: Meldung im Platz erwartet, kam {other}"

/// Das Sheet einer anderen Kategorie ist offen: die Meldung mit Namen im Platz und als Zeile im Sheet, im selben Ton.
let private expectBoth (way: string) (call: Call) (model: Model) =
    for kind, (msg, text), expected in
        [ "Ablehnung", call.Refused, (ToastError, LineError); "Abbruch", call.Lost, (ToastWarning, LineWarning) ] do
        let answered = step msg model
        let tone, lineTone = expected
        Expect.equal (placeOf answered) (InSlotAndSheet (tone, lineTone, named text)) $"{call.Name}, {way}, {kind}"
        // Am PC verdeckt das Panel den Toast nicht, auch wenn das Fenster erst nach der Antwort breiter wird.
        Expect.isSome (otherLineShown false (fst answered)) $"{call.Name}, {way}, {kind}: am Handy im Sheet"
        Expect.isNone (otherLineShown true (fst answered)) $"{call.Name}, {way}, {kind}: am PC nicht im Panel"

let private expectLine (way: string) (call: Call) (model: Model) =
    for kind, (msg, text), expected in [ "Ablehnung", call.Refused, LineError; "Abbruch", call.Lost, LineWarning ] do
        match placeOf (step msg model) with
        | InPanel (tone, shown) -> Expect.equal (tone, shown) (expected, text) $"{call.Name}, {way}, {kind}"
        | other -> failtest $"{call.Name}, {way}, {kind}: Zeile im Panel erwartet, kam {other}"

let private budgetPageTests =
    testList "Aufrufe der Budget-Seite" [
        test "Bleibt Roman auf der Kategorie, steht die Ablehnung wie bisher ohne Namen in der Zeile" {
            for call in calls do
                expectLine "geblieben" call (running call)
        }
        test "Hat er die Seite verlassen, kommt Ablehnung und Abbruch als Meldung mit Namen" {
            for call in calls do
                expectNamed "Seite verlassen" call (running call |> run [ PageLeft ])
                expectNamed "allgemeine Historie" call (running call |> run [ OpenGeneralHistory; PageLeft; GeneralHistoryEntered ])
                expectNamed "Targets prüfen" call (running call |> run [ OpenTargetCheck; PageLeft; TargetCheckEntered ])
                expectNamed "Sprung ins Kassenbuch" call (running call |> run [ OpenEntryInLedger (Guid.NewGuid ()); PageLeft ])
        }
        test "Das Feld Zugewiesen speichert beim Verlassen, die Ablehnung kommt als Meldung" {
            let left = entered |> run [ SelectCategory food; AssignTextChanged "120"; PageLeft ]
            Expect.isNonEmpty left.AssignQueue "Vorbedingung: unterwegs"
            expectNamed "Klick auf Kassenbuch" calls.Head left
        }
        // budgeting-v7e3k: das Sheet deckt die Leiste, er sah die Ablehnung erst nach dem Schließen.
        test "Hat er nur die Kategorie gewechselt, steht die Meldung mit dem Namen der alten auch im offenen Sheet, geschlossen nur im Platz" {
            for call in calls |> List.filter (fun c -> c.Switches) do
                expectBoth "andere Kategorie" call (running call |> run [ SelectCategory clothes ])
                expectNamed "geschlossen" call (running call |> run [ CloseInspector ])
        }
        test "Ist er vor der Antwort zurück, zählt, was gerade steht: Panel der Kategorie die Zeile, sonst die Meldung" {
            for call in calls do
                expectNamed "zurück, nichts gewählt" call (running call |> run [ PageLeft; PageEntered ])
                expectLine "zurück aus der Historie" call (running call |> run [ OpenGeneralHistory; PageLeft; GeneralHistoryEntered; PageEntered ])
            for call in calls |> List.filter (fun c -> c.Switches) do
                expectLine "zurück und wieder gewählt" call (running call |> run [ PageLeft; PageEntered; SelectCategory food ])
        }
        test "Lädt der Monat beim Wiederkommen neu, nennt die Meldung den Namen trotzdem" {
            for call in calls do
                let reloading = running call |> run [ PageLeft; Load ]
                Expect.equal reloading.Month Loading "Vorbedingung: kein Monat da"
                expectNamed "Monat lädt" call reloading
        }
        // Aufzählung der Reihenfolgen: Seite und gewählte Kategorie führt das Orakel selbst mit. Gegenprobe: `OnPage` in
        // `PageLeft` oder `enterPage` nicht gesetzt.
        test "In jeder Reihenfolge der Wege steht die Ablehnung im Panel der Kategorie, sonst mit Namen im Meldungsplatz und in einem offenen Sheet" {
            let mutable checks = 0
            for call in calls |> List.filter (fun c -> c.Switches) do
                // `budget`: die Seite steht. `returns`: die Auswahl kommt beim Betreten wieder.
                let rec go (left: int) (path: string list) (model: Model) (budget: bool) (chosen: Guid option) (returns: bool) =
                    let way = String.concat ", " (List.rev path)
                    if budget && chosen = Some food then expectLine way call model
                    elif budget && chosen.IsSome then expectBoth way call model
                    else expectNamed way call model
                    checks <- checks + 1
                    if left > 0 then
                        let next name msgs = go (left - 1) (name :: path) (run msgs model)
                        if budget then
                            next "Essen" [ SelectCategory food ] true (Some food) false
                            next "Kleidung" [ SelectCategory clothes ] true (Some clothes) false
                            next "schließen" [ CloseInspector ] true None false
                            next "verlassen" [ PageLeft ] false chosen false
                            next "Historie" [ OpenGeneralHistory; PageLeft; GeneralHistoryEntered ] false chosen true
                            next "Targets prüfen" [ OpenTargetCheck; PageLeft; TargetCheckEntered ] false chosen true
                        else
                            next "zurück" [ PageEntered ] true (if returns then chosen else None) false
                go 4 [] (running call) true (Some food) false
            Expect.isGreaterThan checks 500 "Vorbedingung: viele Reihenfolgen"
        }
        test "Meldet die Antwort Erfolg, nachdem er die Seite verlassen hat, kommt keine Meldung" {
            for call in calls do
                Expect.equal (placeOf (step call.Done (running call |> run [ PageLeft ]))) Silent call.Name
        }
        test "Eine Absage hält beim Wiederkommen nichts fest: die Seite beginnt von vorn" {
            for call in calls do
                let back = running call |> run [ PageLeft; fst call.Refused; PageEntered ]
                Expect.isNone back.Selected call.Name
                Expect.isNone back.SheetLine call.Name
        }
        test "Eine ungültige Eingabe fällt beim Verlassen und beim Kategoriewechsel mit einer Meldung samt Namen weg" {
            let typing = entered |> run [ SelectCategory food; AssignTextChanged "12+" ]
            let text = "Zugewiesen nicht gespeichert · Essen: keine gültige Rechnung"
            for msg in [ PageLeft; CloseInspector ] do
                Expect.equal (placeOf (step msg typing)) (InSlot (ToastWarning, text)) $"{msg}"
            Expect.equal (placeOf (step (SelectCategory clothes) typing)) (InSlotAndSheet (ToastWarning, LineWarning, text)) "andere Kategorie"
        }
    ]

// ============================================
// Die Zeile zu einer anderen Kategorie im offenen Sheet (budgeting-v7e3k)
// ============================================

let private assigning = calls.Head

/// Die Zuweisung zu Essen ist abgelehnt, das Sheet von Kleidung offen.
let private refusedElsewhere : Model = running assigning |> run [ SelectCategory clothes; fst assigning.Refused ]

let private otherLineTests =
    testList "Zeile zu einer anderen Kategorie im offenen Sheet" [
        test "Sie endet mit der nächsten Aktion, anderer Kategorie, anderem Monat, Schließen und Verlassen, in jeder Folge davor" {
            // Was eine Zeile im Sheet nicht beendet (README „Zeile im Sheet“): Tab, Modus, Feld verlassen ohne Eingabe.
            let keeps = [ SelectInspectorTab TargetTab; SelectInspectorTab HistoryTab; SelectInspectorTab EntriesTab; SwitchMoneyMode GiveMode; AssignFieldLeft
                          PageKeyPressed (StepTab Next); Reloaded (refusedElsewhere.MonthGeneration, Ok month) ]
            let ends =
                [ SelectCategory food; StepCategory Previous; CategoryRowClicked clothes; CloseInspector; PageLeft
                  SelectMonth "2026-10-01"; AssignTextChanged "7"; AssignStepped 10m; SetTargetPause PauseTarget
                  TargetAmountChanged "9"; SaveTarget; TransferAmountChanged "1"; OpenPicker ]
            Expect.isSome refusedElsewhere.OtherLine "Vorbedingung: die Zeile steht"
            for first in keeps do
                for second in keeps do
                    let kept = refusedElsewhere |> run [ first; second ]
                    Expect.equal kept.OtherLine refusedElsewhere.OtherLine $"{first}, {second}: bleibt"
                    for ending in ends do
                        let model, external = step ending kept
                        Expect.isNone model.OtherLine $"{first}, {second}, {ending}"
                        // Die Leiste gehört der App: nichts, was das Budget schickt, ersetzt dort die Meldung.
                        Expect.equal external NoOp $"{first}, {second}, {ending}: die Leiste bleibt unberührt"
        }
        // Der Monat rückt ohne Tipp weiter: das beendet keine Nachricht aus `endsSheetLine`, nur der Wechsel des Monats.
        test "Rückt der Monat über den Monatsersten weiter, endet sie, das Sheet bleibt offen" {
            let december = "2026-12-01"
            let rolled = refusedElsewhere |> run [ FrameRefreshed (Ok { frame with CurrentMonth = december; Months = frame.Months @ [ december ] }) ]
            Expect.isTrue (Components.Budget.State.sheetOpen rolled) "das Sheet bleibt offen"
            Expect.isNone rolled.OtherLine "die Zeile ist weg"
        }
        // Ohne Namen läse sie sich im Sheet als Meldung zur gezeigten Kategorie.
        test "Kennt BB den Namen der anderen Kategorie nicht, steht die Meldung nur im Platz" {
            let waiting = running assigning |> run [ SelectCategory clothes ]
            let nameless = { waiting with Month = Success (monthOf current [ category clothes "Kleidung" ]); LeftNames = Map.empty }
            let model, external = step (fst assigning.Refused) nameless
            Expect.equal (model.SheetLine, model.OtherLine) (None, None) "nichts im Sheet"
            Expect.equal external (ShowToast ("Nicht zugewiesen: nein", ToastError)) "im Platz"
        }
        // Eine laufende Verschiebung hält den Inspektor fest. Von der Übersicht oder einem Steckbrief aus öffnet der Eintrag
        // (`takeEntryAction`) trotzdem eine andere Kategorie.
        test "Eine Verschiebung hält die Kategorie fest; öffnet ein Eintrag von außen eine andere, gilt dieselbe Regel" {
            for call in calls |> List.filter (fun c -> not c.Switches) do
                let model = running call
                for msgs in [ [ SelectCategory clothes ]; [ StepCategory Next ]; [ PageLeft; PageEntered; SelectCategory clothes ] ] do
                    let shown = (run msgs model).Selected |> Option.map (fun s -> s.CategoryId)
                    Expect.notEqual shown (Some clothes) $"{call.Name}, {msgs}"
                for action in [ CoverFromOverview clothes; OpenPinnedFromOverview clothes; OpenFromFactsheet clothes ] do
                    let framed = model |> run [ PageLeft; EnterWithAction action; PageEntered; FrameLoaded (Ok frame) ]
                    let entered = framed |> run [ Reloaded (framed.MonthGeneration, Ok month) ]
                    Expect.equal (entered.Selected |> Option.map (fun s -> s.CategoryId)) (Some clothes) $"{call.Name}, {action}: Kleidung gezeigt"
                    Expect.isSome entered.TabSend $"{call.Name}, {action}: die Verschiebung läuft noch"
                    expectBoth $"{action}" call entered
        }
        test "Zurück auf der ursprünglichen Kategorie und beim Wiederöffnen steht keine alte Zeile" {
            for msgs in [ [ SelectCategory food ]; [ SelectCategory food; SelectCategory clothes ]; [ CloseInspector; SelectCategory clothes ]
                          [ PageLeft; PageEntered; SelectCategory clothes ] ] do
                let model = refusedElsewhere |> run msgs
                Expect.equal (model.SheetLine, model.OtherLine) (None, None) $"{msgs}"
        }
        test "Die Ablehnung einer dritten Kategorie ersetzt sie" {
            let third = Guid.Parse "00000000-0000-0000-0000-0000000f1703"
            let months = monthOf current [ category food "Essen"; category clothes "Kleidung"; category third "Reise" ]
            let model =
                { entered with Month = Success months }
                |> run [ SelectCategory food; AssignTextChanged "120"; SelectCategory third; AssignTextChanged "130"; SelectCategory clothes ]
                |> run [ AssignAnswered (Error "nein") ]
            Expect.equal (model.OtherLine |> Option.map (fun l -> l.Text)) (Some "Nicht zugewiesen · Essen: nein") "erst Essen"
            let after = step (AssignAnswered (Error "auch nein")) model
            Expect.equal (placeOf after) (InSlotAndSheet (ToastError, LineError, "Nicht zugewiesen · Reise: auch nein")) "dann Reise"
        }
        // Die eigene Zeile der gezeigten Kategorie steht schon da oder kommt danach: beide bleiben.
        test "Steht dort „Rückgängig“ der gezeigten Kategorie, bleibt das Angebot und nimmt die eigene Verschiebung zurück" {
            let moved = MoveAnswered (Ok (reportOf [ clothes, "Kleidung", 100m, 95m; food, "Essen", 100m, 105m ]))
            let give = [ SwitchMoneyMode GiveMode; TransferAmountChanged "5"; PickCounterpart (CategorySide food); ConfirmTransfer; moved ]
            let withUndo = calls |> List.find (fun c -> c.Name = "Pause") |> running |> run (SelectCategory clothes :: give)
            Expect.isSome (withUndo.SheetLine |> Option.bind (fun l -> l.Undo)) "Vorbedingung: Angebot steht"
            let both, external = step (TargetPauseAnswered (food, current, Error "nein")) withUndo
            Expect.equal both.SheetLine withUndo.SheetLine "die eigene Zeile bleibt"
            Expect.equal (both.OtherLine |> Option.map (fun l -> l.Tone, l.Text, l.Undo)) (Some (LineError, "Pause nicht gespeichert · Essen: nein", None)) "die andere dazu"
            Expect.equal external (ShowToast ("Pause nicht gespeichert · Essen: nein", ToastError)) "und in der Leiste"
            let undoing = both |> run [ UndoMove ]
            match undoing.TabSend with
            | Some (UndoingMove sent) -> Expect.equal sent.CategoryId clothes "die Verschiebung von Kleidung"
            | other -> failtest $"Rückgängig erwartet, kam {other}"
            Expect.equal (undoing.SheetLine, undoing.OtherLine) (None, None) "der Tipp beendet beide Zeilen"
        }
        test "Eine Ablehnung zur gezeigten Kategorie danach steht daneben, ohne Namen" {
            let model =
                running assigning
                |> run [ SelectCategory clothes; SetTargetPause PauseTarget; fst assigning.Refused; TargetPauseAnswered (clothes, current, Error "gesperrt") ]
            Expect.equal (model.SheetLine |> Option.map (fun l -> l.Text)) (Some "Pause nicht gespeichert: gesperrt") "eigene"
            Expect.equal (model.OtherLine |> Option.map (fun l -> l.Text)) (Some "Nicht zugewiesen · Essen: nein") "andere"
        }
    ]

// ============================================
// Targets anwenden und Pause in der Vorschau
// ============================================

let private preview : TargetPreview =
    previewWithLines
        { Month = current; Lines = []; Skipped = []; Total = eur 0m; ToBeBudgeted = eur 500m; ToBeBudgetedAfter = eur 500m; CommandId = None }
        [ { CategoryId = food; CategoryName = "Essen"; GroupName = "Alltag"; OldAssigned = eur 100m; Underfunded = eur 50m; NewAssigned = eur 150m; Target = None } ]

let private dialog : Model =
    { entered with Targets = PreviewReady (previewShownOf preview); TargetsPreviewGeneration = 1 } |> run [ SelectCategory food ]
    |> fun m -> { m with Targets = PreviewReady (previewShownOf preview) }

let private dialogTests =
    testList "Dialog Targets anwenden" [
        test "Scheitert Anwenden bei verlassener Seite, kommt eine Meldung; bei offener steht es nur im Dialog" {
            let applying = dialog |> run [ ConfirmTargets ]
            let cases =
                [ TargetsApplied (Error "nein"), InSlot (ToastError, "Targets nicht angewendet: nein")
                  TargetsApplied (Ok (PreviewChanged preview)), InSlot (ToastWarning, "Targets nicht angewendet: Der Stand hat sich geändert. Im Budget prüfen.")
                  TargetsApplyLost "weg", InSlot (ToastWarning, "Ob Targets angewendet wurden, ist unklar: keine Antwort vom Server. Im Budget prüfen.") ]
            for msg, expected in cases do
                Expect.equal (placeOf (step msg applying)) Silent $"{msg}: im Dialog"
                Expect.equal (placeOf (step msg (run [ PageLeft ] applying))) expected $"{msg}: verlassen"
                Expect.equal (placeOf (step msg (run [ PageLeft; PageEntered ] applying))) Silent $"{msg}: zurück, der Dialog steht wieder"
            let applied = TargetsApplied (Ok (Applied (reportOf [ food, "Essen", 100m, 150m ])))
            Expect.equal (placeOf (step applied (run [ PageLeft ] applying))) Silent "Erfolg ohne Meldung"
        }
        test "Scheitert eine Pause aus der Vorschau bei verlassener Seite, kommt eine Meldung mit Namen" {
            let pausing = dialog |> run [ PausePreviewLine food ]
            let refused = PreviewPauseAnswered (1, current, food, PauseTarget, Error "nein")
            let lost = PreviewPauseCallLost (1, current, food, PauseTarget, "weg")
            Expect.equal (placeOf (step refused pausing)) Silent "steht an der Zeile im Dialog"
            let left = run [ PageLeft ] pausing
            Expect.equal (placeOf (step refused left)) (InSlot (ToastError, "Pause nicht gespeichert · Essen: nein")) "Ablehnung"
            Expect.equal
                (placeOf (step lost left))
                (InSlot (ToastWarning, "Ob die Pause gespeichert ist, ist unklar · Essen: weg. Der Stand wird gleich neu gelesen."))
                "Abbruch"
            let ineffective = PreviewPauseAnswered (1, current, food, PauseTarget, Ok None)
            Expect.equal (placeOf (step ineffective pausing)) Silent "ohne Wirkung: im Dialog"
            Expect.equal (placeOf (step ineffective left)) (InSlot (ToastError, "Nicht pausiert · Essen")) "ohne Wirkung"
            let paused = PreviewPauseAnswered (1, current, food, PauseTarget, Ok (Some PausedInBb))
            Expect.equal (placeOf (step paused left)) Silent "Erfolg"
            let lifting = run [ paused; UndoPreviewPause ] pausing
            let stillPaused = PreviewPauseAnswered (1, current, food, LiftPause, Ok (Some PausedInBb))
            Expect.equal (placeOf (step stillPaused lifting)) Silent "Aufheben ohne Wirkung: im Dialog"
            Expect.equal
                (placeOf (step stillPaused (run [ PageLeft ] lifting)))
                (InSlot (ToastError, "Pause nicht aufgehoben · Essen: Sie besteht weiter."))
                "Aufheben ohne Wirkung"
        }
        test "Die Antwort an „Minus ausgleichen“ oder „decken“ kommt nach dem Verlassen als Meldung, auch bei gewählter Kategorie" {
            let left = entered |> run [ SelectCategory food; PageLeft ]
            let cases =
                [ BalanceMsg (Components.Budget.Balance.Answered (1, Error "nein")), InSlot (ToastError, "Nicht zurückgenommen: nein")
                  BalanceMsg (Components.Budget.Balance.Answered (1, Ok (reportOf [ food, "Essen", 100m, 90m ]))), Silent
                  ExplanationMsg (Components.Budget.Overspent.CoverAnswered (1, Ok (reportOf [ food, "Essen", 100m, 120m ]))), Silent
                  ExplanationMsg (Components.Budget.Overspent.CoverAnswered (1, Error "nein")), InSlot (ToastError, "Nicht gedeckt: nein")
                  ExplanationMsg (Components.Budget.Overspent.CoverCallLost 1), InSlot (ToastWarning, Components.Budget.Overspent.CoverLostText) ]
            for msg, expected in cases do
                Expect.equal (placeOf (step msg left)) expected $"{msg}"
        }
    ]

// ============================================
// Targets prüfen
// ============================================

let private checkPage : Model =
    let opened = { entered with Selected = None } |> run [ PageLeft; TargetCheckEntered ]
    opened |> run [ TargetCheckLoaded (opened.TargetCheck.Generation, Ok checkData) ]

let private changed (result: Result<TargetChangeResult, string>) = TargetChangeAnswered (food, current, result)

let private checkTests =
    testList "Aufrufe von Targets prüfen" [
        test "„übernehmen“ und „Anpassen“: verlassen kommt die Meldung mit Namen, sonst steht sie in Zeile oder Panel" {
            let starts =
                [ "übernehmen", [ TakeSuggestion food ], false
                  "Anpassen", [ AdjustTarget food; CheckAmountChanged "130"; SaveCheckTarget ], true ]
            for name, msgs, panel in starts do
                let sent = checkPage |> run msgs
                Expect.notEqual sent.TargetCall TargetIdle $"Vorbedingung: {name} läuft"
                let cases =
                    [ changed (Error "nein"), (ToastError, LineError), "Target nicht gespeichert: nein"
                      changed (Ok (TargetChangedMeanwhile None)), (ToastWarning, LineWarning), "Target nicht gespeichert: " + TargetChangedMeanwhileText
                      TargetChangeCallLost (food, current, "weg"), (ToastWarning, LineWarning), Components.Budget.TargetFormCore.targetCallLostText true "weg" ]
                for msg, (tone, line), text in cases do
                    match placeOf (step msg sent) with
                    | InRow (shownTone, shown) when not panel -> Expect.equal (shownTone, shown) (line, text) $"{name}: in der Zeile"
                    | Silent when panel -> ()
                    | other -> failtest $"{name}, {msg}: auf der Seite, kam {other}"
                    let named = InSlot (tone, named text)
                    Expect.equal (placeOf (step msg (run [ TargetCheckAbandoned ] sent))) named $"{name}, {msg}: verlassen"
                    Expect.equal (placeOf (step msg (run [ PageEntered ] sent))) named $"{name}, {msg}: auf der Budget-Seite"
                    let loading = run [ TargetCheckAbandoned; TargetCheckEntered ] sent
                    Expect.equal (placeOf (step msg loading)) named $"{name}, {msg}: wieder da, die Prüfung lädt noch"
                    let loaded = loading |> run [ TargetCheckLoaded (loading.TargetCheck.Generation, Ok checkData) ]
                    match placeOf (step msg loaded) with
                    | InRow (shownTone, shown) -> Expect.equal (shownTone, shown) (line, text) $"{name}: wieder da"
                    | other -> failtest $"{name}, {msg}: wieder auf Targets prüfen, kam {other}"
                    let folded = loaded |> run [ ToggleCheckGroup SpendsMore ]
                    Expect.equal (placeOf (step msg folded)) named $"{name}, {msg}: Gruppe zu, die Zeile sieht niemand"
                match step (changed (Ok (TargetWritten (Some (target 130m))))) (run [ TargetCheckAbandoned ] sent) with
                | _, NoOp -> ()
                | _, other -> failtest $"{name}: Erfolg ohne Meldung, kam {other}"
        }
        test "Targets prüfen per Link geöffnet, kein Monat geladen: die Meldung nennt den Namen aus der Prüfung" {
            let sent = { checkPage with Month = NotAsked } |> run [ TakeSuggestion food; TargetCheckAbandoned ]
            Expect.equal (placeOf (step (changed (Error "nein")) sent)) (InSlot (ToastError, "Target nicht gespeichert · Essen: nein")) "Name"
            // Die Prüfung lädt beim Wiederkommen neu: der Name kommt aus `LeftNames`.
            let reloading = sent |> run [ TargetCheckEntered ]
            Expect.equal (placeOf (step (changed (Error "nein")) reloading)) (InSlot (ToastError, "Target nicht gespeichert · Essen: nein")) "Prüfung lädt"
        }
        test "Steht auf der Budget-Seite das Panel der Kategorie, steht die Ablehnung von „übernehmen“ dort in der Zeile" {
            let onPanel = checkPage |> run [ TakeSuggestion food; PageEntered; SelectCategory food ]
            Expect.equal (placeOf (step (changed (Error "nein")) onPanel)) (InPanel (LineError, "Target nicht gespeichert: nein")) "Zeile"
        }
    ]

[<Tests>]
let tests = testList "Budget: Platz einer Antwort nach dem Wechsel" [ budgetPageTests; otherLineTests; dialogTests; checkTests ]
