module Tests.TargetsPreviewPauseClientTests

// budgeting-z3we7: Pausieren in der Vorschau Targets anwenden. Der Ablauf durch das echte `update`, Sichtbarkeit und
// Sperren als reine Funktionen aus `Components.Budget.TargetsPause`. Die Cmds werden unter .NET nur gebaut, nie
// ausgeführt: der Proxy liegt hinter einem Lambda.

open System
open Expecto
open Shared.Domain
open Shared.Budgeting
open Types
open Components.Budget.Types
open Components.Budget.Month
open Components.Budget.Targets
open Components.Budget.Pause
open Components.Budget.TargetsPause
open Client.DesignSystem

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

let private current = "2026-11-01"

let private food = Guid.Parse "00000000-0000-0000-0000-0000000e3701"
let private clothes = Guid.Parse "00000000-0000-0000-0000-0000000e3702"
let private trip = Guid.Parse "00000000-0000-0000-0000-0000000e3703"

let private names = Map.ofList [ food, "Essen"; clothes, "Kleidung"; trip, "Urlaub" ]
let private amounts = Map.ofList [ food, 30m; clothes, 20m; trip, 10m ]

let private target : Target =
    { Goal = eur 50m; Rhythm = Months 1; Kind = Need; Date = None; NeedsWholeAmount = None; Day = None; CreatedIn = None }

let private categoryOf' (id: Guid) : BudgetCategory =
    { Id = id
      Name = names[id]
      Assigned = eur 0m
      Activity = eur 0m
      Available = eur 0m
      Underfunded = Some (eur amounts[id])
      Target = Some target
      Pause = None; Deactivated = None }

let private month : BudgetMonth =
    { Month = current
      ToBeBudgeted = eur 100m
      MonthOverspent = None; PreviousMonthOverspent = None; MonthOverspentParts = None; PreviousMonthOverspentParts = None; OpenExpectedIncome = None; CopiedAt = None
      Groups = [ { Name = "Alltag"; Categories = [ categoryOf' food; categoryOf' clothes; categoryOf' trip ] } ] }

let private frame : BudgetFrame =
    { CurrentMonth = current; Months = [ "2026-10-01"; current; "2026-12-01" ]; CategoryOrder = [ food; clothes; trip ]; MonthStartHidden = [] }

let private lineOf (id: Guid) : TargetLine =
    { CategoryId = id
      CategoryName = names[id]
      GroupName = "Alltag"
      OldAssigned = eur 0m
      Underfunded = eur amounts[id]
      NewAssigned = eur amounts[id]
      Target = None }

let private previewOf (ids: Guid list) : TargetPreview =
    previewWithLines
        { Month = current; Lines = []; Skipped = []; Total = eur 0m; ToBeBudgeted = eur 100m; ToBeBudgetedAfter = eur 100m; CommandId = None }
        (ids |> List.map lineOf)

let private page : Model = { init () with OnPage = BudgetPageShown; Frame = Success frame; Month = Success month }

let private openedWith (ids: Guid list) : Model =
    { page with Targets = PreviewReady (previewShownOf (previewOf ids)); TargetsPreviewGeneration = 1 }

let private opened = openedWith [ food; clothes; trip ]

let private update (msg: Msg) (model: Model) = Components.Budget.State.update msg model

let private step (msg: Msg) (model: Model) : Model =
    let m, _, _ = update msg model
    m

let private run (msgs: Msg list) (model: Model) : Model = msgs |> List.fold (fun m msg -> step msg m) model

let private shownOf (model: Model) : PreviewShown =
    match model.Targets with
    | PreviewReady shown -> shown
    | other -> failtest $"Vorschau erwartet: {other}"

let private pauseOf (model: Model) (id: Guid) : PauseSource option =
    match model.Month with
    | Success m -> (categoriesOf m |> List.find (fun c -> c.Id = id)).Pause
    | _ -> failtest "Monat erwartet"

let private visibleIds (model: Model) = visiblePreviewLines (shownOf model) |> List.map (fun l -> l.CategoryId)

let private pausedOk (id: Guid) = PreviewPauseAnswered (1, current, id, PauseTarget, Ok (Some PausedInBb))
let private liftedOk (id: Guid) = PreviewPauseAnswered (1, current, id, LiftPause, Ok None)

/// Kleidung im Dialog pausiert, die Antwort ist da.
let private clothesPaused = opened |> run [ PausePreviewLine clothes; pausedOk clothes ]

// ============================================
// Abläufe
// ============================================

let private flowTests =
    testList "Pausieren in der Vorschau: Abläufe" [
        test "Ein Tipp auf das Pause-Symbol schickt setTargetPause mit dem Monat der Vorschau und PauseTarget" {
            let _, order = startPreviewPause clothes opened
            Expect.equal order (Some { Generation = 1; Month = current; Request = { CategoryId = clothes; Intent = PauseTarget; CommandId = None } }) "Auftrag"
            let m, cmd, _ = update (PausePreviewLine clothes) opened
            Expect.isNonEmpty cmd "gesendet"
            Expect.equal m.PauseCall (PauseRunning (clothes, current, m.MonthGeneration)) "die Pause läuft auch für den Inspektor"
        }

        test "Rückgängig schickt LiftPause für die zuletzt pausierte Kategorie" {
            let _, order = startPreviewLift clothesPaused
            Expect.equal order (Some { Generation = 1; Month = current; Request = { CategoryId = clothes; Intent = LiftPause; CommandId = None } }) "Auftrag"
            let _, cmd, _ = update UndoPreviewPause clothesPaused
            Expect.isNonEmpty cmd "gesendet"
        }

        test "Nach der Antwort ist die Zeile verborgen, Summe und Zu verteilen danach ohne sie, die Abwahl bleibt, der Monat ist pausiert" {
            let m = opened |> run [ ToggleTargetLine food; PausePreviewLine clothes; pausedOk clothes ]
            Expect.equal (visibleIds m) [ food; trip ] "Kleidung verborgen"
            let selected = selectedPreview (shownOf m)
            Expect.equal (selected.Lines |> List.map (fun l -> l.CategoryId)) [ trip ] "nur Urlaub gewählt"
            Expect.equal selected.Total (eur 10m) "Summe"
            Expect.equal selected.ToBeBudgetedAfter (eur 90m) "Zu verteilen danach"
            Expect.isTrue ((shownOf m).Excluded.Contains food) "Essen bleibt abgewählt"
            Expect.equal (pauseOf m clothes) (Some PausedInBb) "im geladenen Monat pausiert"
            Expect.equal (missingAmount (categoriesOf (match m.Month with Success x -> x | _ -> failtest "Monat") |> List.find (fun c -> c.Id = clothes))) None "Fehlt folgt"
            Expect.equal m.PauseCall PauseIdle "nichts läuft"
            match previewPauseLine m (shownOf m) with
            | Some line ->
                Expect.equal (line.Tone, line.Action, line.Act, line.ActLocked) (Feedback.Tone.Ok, "Kleidung für November pausiert", UndoAct, false) "Zeile über den Knöpfen"
            | None -> failtest "Zeile über den Knöpfen erwartet"
        }

        test "Rückgängig bringt eine abgewählte Zeile an ihren Platz und ohne Häkchen zurück, danach steht keine Zeile über den Knöpfen" {
            let m = opened |> run [ ToggleTargetLine clothes; PausePreviewLine clothes; pausedOk clothes; UndoPreviewPause; liftedOk clothes ]
            Expect.equal (visibleIds m) [ food; clothes; trip ] "Kleidung zurück"
            Expect.isFalse (lineChosen (shownOf m) clothes) "ohne Häkchen wie vorher"
            Expect.isNone (previewPauseLine m (shownOf m)) "keine Zeile über den Knöpfen"
            Expect.equal (pauseOf m clothes) None "im Monat aufgehoben"
        }

        test "Nach zwei Pausen nennt die Zeile die zweite, Rückgängig hebt nur sie auf" {
            let twice = clothesPaused |> run [ PausePreviewLine trip; pausedOk trip ]
            Expect.equal ((previewPauseLine twice (shownOf twice)) |> Option.map (fun l -> l.Action)) (Some "Urlaub für November pausiert") "nennt Urlaub"
            let _, order = startPreviewLift twice
            Expect.equal (order |> Option.map (fun o -> o.Request.CategoryId)) (Some trip) "hebt Urlaub auf"
            let lifted = twice |> run [ UndoPreviewPause; liftedOk trip ]
            Expect.equal (visibleIds lifted) [ food; trip ] "Kleidung bleibt verborgen"
            Expect.equal (pauseOf lifted clothes) (Some PausedInBb) "Kleidung bleibt pausiert"
            Expect.isNone (previewPauseLine lifted (shownOf lifted)) "keine Zeile über den Knöpfen"
        }

        test "Anwenden nach einem Pausieren sendet nur gewählte, nicht pausierte Zeilen" {
            let m = clothesPaused |> step (ToggleTargetLine trip)
            let _, sent = confirmTargets m
            Expect.equal (sent |> Option.map (fun p -> p.Lines |> List.map (fun l -> l.CategoryId), p.Total)) (Some ([ food ], eur 30m)) "nur Essen"
        }

        test "Lehnt der Server ab, bleibt die Zeile stehen, darunter steht der Grund, weder Toast noch Leiste" {
            let running = opened |> step (PausePreviewLine clothes)
            let m, _, external = update (PreviewPauseAnswered (1, current, clothes, PauseTarget, Error "Kleidung hat kein Target.")) running
            Expect.equal (visibleIds m) [ food; clothes; trip ] "Zeile bleibt"
            Expect.equal (previewRowState m (shownOf m) clothes) (RowFailed "Nicht pausiert: Kleidung hat kein Target.") "Grund an der Zeile"
            Expect.equal external NoOp "kein Toast, keine Leiste"
            Expect.equal (pauseOf m clothes) None "nicht pausiert"
            Expect.equal m.PauseCall PauseIdle "kein PauseRejected, nichts läuft"
            Expect.equal (previewRowState (step (ToggleTargetLine food) m) (shownOf (step (ToggleTargetLine food) m)) clothes) RowIdle "das nächste Häkchen nimmt den Text weg"
            let again, _, _ = update (PausePreviewLine clothes) m
            Expect.equal (previewRowState again (shownOf again) clothes) RowRunning "erneutes Pausieren nimmt den Text weg"
        }

        test "Antwortet Pausieren ohne Pause, steht „Nicht pausiert.“ an der Zeile" {
            let m = opened |> run [ PausePreviewLine clothes; PreviewPauseAnswered (1, current, clothes, PauseTarget, Ok None) ]
            Expect.equal (previewRowState m (shownOf m) clothes) (RowFailed "Nicht pausiert.") "ohne Grund"
            Expect.equal (visibleIds m) [ food; clothes; trip ] "Zeile bleibt"
        }

        test "Bricht Pausieren ab, steht der Text aus pauseCallLostText an der Zeile und der Monat wird still neu gelesen" {
            let running = opened |> step (PausePreviewLine clothes)
            let m, cmd, external = update (PreviewPauseCallLost (1, current, clothes, PauseTarget, "Verbindung verloren.")) running
            Expect.equal (previewRowState m (shownOf m) clothes) (RowLost (pauseCallLostText true "Verbindung verloren.")) "gelber Text an der Zeile"
            Expect.isNonEmpty cmd "liest neu"
            Expect.equal m.Freshness MonthStale "still, die Liste bleibt"
            Expect.equal external NoOp "kein Toast"
        }

        test "Scheitert Rückgängig, bleibt die Zeile verborgen, die Zeile über den Knöpfen wird rot mit Grund und „Erneut“" {
            let lifting = clothesPaused |> step UndoPreviewPause
            match previewPauseLine lifting (shownOf lifting) with
            | Some line -> Expect.equal (line.Tone, line.Action, line.Act) (Feedback.Tone.Running, "Pause bei Kleidung wird aufgehoben …", NoAct) "läuft, ohne Knopf"
            | None -> failtest "Zeile erwartet"
            let failed = lifting |> step (PreviewPauseAnswered (1, current, clothes, LiftPause, Error "Server nicht erreichbar"))
            Expect.equal (visibleIds failed) [ food; trip ] "Kleidung bleibt verborgen"
            match previewPauseLine failed (shownOf failed) with
            | Some line ->
                Expect.equal (line.Tone, line.Action, line.Detail, line.Act) (Feedback.Tone.Error, "Pause bei Kleidung nicht aufgehoben:", Some "Server nicht erreichbar", RetryLiftAct) "rot mit Erneut"
            | None -> failtest "Zeile erwartet"
            let _, retry = startPreviewLift failed
            Expect.equal (retry |> Option.map (fun o -> o.Request.CategoryId, o.Request.Intent)) (Some (clothes, LiftPause)) "Erneut hebt noch einmal auf"
            let stillPaused = lifting |> step (PreviewPauseAnswered (1, current, clothes, LiftPause, Ok (Some PausedInBb)))
            Expect.equal ((previewPauseLine stillPaused (shownOf stillPaused)) |> Option.bind (fun l -> l.Detail)) (Some PauseStillStandsText) "Pause steht noch"
        }

        test "Bricht Rückgängig ab, bleibt die Zeile verborgen und der Grund sagt, dass es unklar ist" {
            let lost = clothesPaused |> run [ UndoPreviewPause; PreviewPauseCallLost (1, current, clothes, LiftPause, "weg") ]
            Expect.equal (visibleIds lost) [ food; trip ] "verborgen"
            match previewPauseLine lost (shownOf lost) with
            | Some line ->
                Expect.equal
                    (line.Tone, line.Action, line.Detail, line.Act)
                    (Feedback.Tone.Warning, "Unklar, ob die Pause bei Kleidung aufgehoben ist:", Some "weg. Der Stand wird gleich neu gelesen.", RetryLiftAct)
                    "gelb mit Erneut"
            | None -> failtest "Zeile erwartet"
            let checkedAgain = lost |> step (ToggleTargetLine food)
            Expect.equal (shownOf checkedAgain).PauseCall PreviewPauseIdle "die nächste Aktion beendet sie"
        }

        test "Wird der Dialog während einer Pause geschlossen, setzt die Antwort die Pause im Monat, eine Ablehnung geht in die Leiste" {
            let closed = opened |> run [ PausePreviewLine clothes; CloseTargets ]
            let ok = closed |> step (pausedOk clothes)
            Expect.equal (pauseOf ok clothes) (Some PausedInBb) "Pause im Monat"
            Expect.equal ok.Targets TargetsClosed "Dialog bleibt zu"
            let _, _, rejected = update (PreviewPauseAnswered (1, current, clothes, PauseTarget, Error "nein")) closed
            Expect.equal rejected (ShowToast (Tests.MoveMoneyClientTests.namedText "Kleidung" (pauseRejectedText "nein"), ToastError)) "Ablehnung in der Leiste"
            let _, _, lost = update (PreviewPauseCallLost (1, current, clothes, PauseTarget, "weg")) closed
            Expect.equal lost (ShowToast (Tests.MoveMoneyClientTests.namedText "Kleidung" (pauseCallLostText true "weg"), ToastWarning)) "Abbruch in der Leiste"
        }

        test "Eine Antwort einer früheren Öffnung ändert den Dialog nicht, bis dahin bleiben Pausieren und Anwenden gesperrt" {
            let reopened =
                opened
                |> run [ PausePreviewLine clothes; CloseTargets; OpenTargets ]
                |> fun m -> m |> step (PreviewLoaded (current, m.TargetsPreviewGeneration, Ok (previewOf [ food; clothes; trip ])))
            Expect.isFalse (canApplyPreview reopened (shownOf reopened)) "Anwenden gesperrt"
            Expect.isNone (snd (startPreviewPause food reopened)) "Pausieren gesperrt"
            Expect.equal (previewRowState reopened (shownOf reopened) food) RowLocked "Symbol gesperrt"
            let answered = reopened |> step (pausedOk clothes)
            Expect.equal (visibleIds answered) [ food; clothes; trip ] "der Dialog bleibt"
            Expect.isNone (previewPauseLine answered (shownOf answered)) "keine Zeile über den Knöpfen"
            Expect.equal (pauseOf answered clothes) (Some PausedInBb) "Pause im Monat"
            Expect.isTrue (canApplyPreview answered (shownOf answered)) "danach frei"
        }

        test "Eine Pause aus dem Dialog sperrt den Pause-Knopf im Inspektor, eine aus dem Inspektor die Symbole im Dialog" {
            let running = opened |> step (PausePreviewLine clothes)
            Expect.isTrue (pauseLocked running trip) "Inspektor gesperrt"
            let inspector = { opened with PauseCall = PauseRunning (trip, current, opened.MonthGeneration) }
            Expect.isNone (snd (startPreviewPause clothes inspector)) "Dialog sendet nicht"
            Expect.equal (previewRowState inspector (shownOf inspector) clothes) RowLocked "Symbol gesperrt"
        }

        test "Nach „Stand hat sich geändert“ bleiben Rückgängig und das frühere Häkchen der zuletzt pausierten Kategorie" {
            let applying = opened |> run [ ToggleTargetLine clothes; PausePreviewLine clothes; pausedOk clothes; ConfirmTargets ]
            let changed = applying |> step (TargetsApplied (Ok (PreviewChanged (previewOf [ food; trip ]))))
            let shown = shownOf changed
            Expect.equal (shown.LastPause |> Option.map (fun l -> l.CategoryId)) (Some clothes) "Rückgängig bleibt"
            let back = changed |> run [ UndoPreviewPause; liftedOk clothes ]
            Expect.equal (visibleIds back) [ food; trip; clothes ] "Kleidung zurück in der Vorschau"
            Expect.isFalse (lineChosen (shownOf back) clothes) "mit dem Häkchen von vorher"
            let delivered = applying |> step (TargetsApplied (Ok (PreviewChanged (previewOf [ food; clothes; trip ]))))
            Expect.equal (visibleIds delivered) [ food; clothes; trip ] "wieder geliefert, nicht mehr verborgen"
            Expect.isNone (shownOf delivered).LastPause "Rückgängig fällt weg"
        }

        test "Sind alle Zeilen pausiert, steht der Satz, Anwenden ist gesperrt und Rückgängig bleibt" {
            let all = openedWith [ clothes ] |> run [ PausePreviewLine clothes; pausedOk clothes ]
            let shown = shownOf all
            Expect.equal (previewEmptyText shown) (Some "Alle Kategorien mit Fehlbetrag sind pausiert. Es gibt nichts anzuwenden.") "Satz"
            Expect.equal (selectedPreview shown).Total (eur 0m) "Summe 0,00"
            Expect.isFalse (canApplyPreview all shown) "Anwenden gesperrt"
            Expect.equal ((previewPauseLine all shown) |> Option.map (fun l -> l.Act)) (Some UndoAct) "Rückgängig bleibt"
            Expect.equal (previewEmptyText (shownOf (openedWith []))) (Some "Keine Kategorie hat einen Fehlbetrag. Es gibt nichts anzuwenden.") "ohne jede Zeile der heutige Satz"
            Expect.isNone (previewEmptyText (shownOf opened)) "mit Zeilen kein Satz"
        }

        test "Das Pause-Symbol heißt nach Kategorie und Monat ohne Jahr, während des Laufs „<Name> wird pausiert“" {
            Expect.equal (previewPauseLabel "Kleidung" "2026-12-01") "Kleidung für Dezember pausieren" "Label"
            Expect.equal (previewPauseBusyLabel "Kleidung") "Kleidung wird pausiert" "Busy-Label"
        }
    ]

// ============================================
// Review-Funde (budgeting-z3we7)
// ============================================

let private reviewTests =
    testList "Pausieren in der Vorschau: Review-Funde" [
        test "Pausieren und Rückgängig tragen die Öffnung des Dialogs, die Antwort auf diesen Auftrag verbirgt und holt die Zeile" {
            let fourth = { opened with TargetsPreviewGeneration = 4 }
            let answerOf (o: PreviewPauseOrder) result =
                PreviewPauseAnswered (o.Generation, o.Month, o.Request.CategoryId, o.Request.Intent, result)
            match startPreviewPause clothes fourth with
            | running, Some order ->
                Expect.equal order.Generation 4 "die Öffnung beim Start"
                let paused = running |> step (answerOf order (Ok (Some PausedInBb)))
                Expect.equal (visibleIds paused) [ food; trip ] "die Antwort verbirgt die Zeile"
                match startPreviewLift paused with
                | lifting, Some lift ->
                    Expect.equal lift.Generation 4 "Rückgängig trägt dieselbe Öffnung"
                    let back = lifting |> step (answerOf lift (Ok None))
                    Expect.equal (visibleIds back) [ food; clothes; trip ] "die Antwort holt die Zeile zurück"
                | _ -> failtest "Rückgängig erwartet"
            | _ -> failtest "Auftrag erwartet"
        }

        test "Wird der Dialog geschlossen, während Rückgängig läuft, meldet sich Ablehnung oder Abbruch als Aufheben" {
            let closed = clothesPaused |> run [ UndoPreviewPause; CloseTargets ]
            let _, _, rejected = update (PreviewPauseAnswered (1, current, clothes, LiftPause, Error "nein")) closed
            Expect.equal rejected (ShowToast ("Pause nicht aufgehoben · Kleidung: nein", ToastError)) "Ablehnung nennt das Aufheben"
            let _, _, lost = update (PreviewPauseCallLost (1, current, clothes, LiftPause, "weg")) closed
            Expect.equal lost (ShowToast (Tests.MoveMoneyClientTests.namedText "Kleidung" (previewLiftLostText true "weg"), ToastWarning)) "Abbruch nennt das Aufheben"
        }

        test "„Rückgängig“ ist gesperrt, solange eine andere Pause läuft, aus dem Dialog oder aus dem Inspektor" {
            let second = clothesPaused |> step (PausePreviewLine trip)
            Expect.equal ((previewPauseLine second (shownOf second)) |> Option.map (fun l -> l.ActLocked)) (Some true) "zweite Zeile läuft"
            let inspector = { clothesPaused with PauseCall = PauseRunning (trip, current, clothesPaused.MonthGeneration) }
            Expect.equal ((previewPauseLine inspector (shownOf inspector)) |> Option.map (fun l -> l.ActLocked)) (Some true) "Pause im Inspektor läuft"
        }

        test "Bricht Pausieren ab, während ein anderer Monat gezeigt wird, liest nichts neu und der Text verspricht es nicht" {
            let running = opened |> step (PausePreviewLine clothes)
            let elsewhere = { running with ChosenMonth = Some "2026-12-01" }
            let m, cmd, _ = update (PreviewPauseCallLost (1, current, clothes, PauseTarget, "weg")) elsewhere
            Expect.equal (previewRowState m (shownOf m) clothes) (RowLost (pauseCallLostText false "weg")) "Text ohne Neu-Lesen"
            Expect.isEmpty cmd "kein Neu-Lesen"
            Expect.equal m.Freshness elsewhere.Freshness "Frische unverändert"
        }

        test "Rückgängig nimmt den Fehlertext an einer anderen Zeile weg" {
            let failed = clothesPaused |> run [ PausePreviewLine trip; PreviewPauseAnswered (1, current, trip, PauseTarget, Error "nein") ]
            Expect.equal (previewRowState failed (shownOf failed) trip) (RowFailed "Nicht pausiert: nein.") "Fehler an Urlaub"
            let lifting = failed |> step UndoPreviewPause
            Expect.equal (previewRowState lifting (shownOf lifting) trip) RowLocked "kein Text, während Rückgängig läuft"
            let lifted = lifting |> step (liftedOk clothes)
            Expect.equal (previewRowState lifted (shownOf lifted) trip) RowIdle "kein Text danach"
        }

        test "Verschwindet der Knopf, geht der Fokus nach dem Pausieren auf „Rückgängig“, nach dem Aufheben auf das Symbol der Zeile" {
            Expect.equal (previewPauseFocus true clothes PauseTarget (Some (Ok (Some PausedInBb)))) (Some FocusLineAct) "nach dem Pausieren"
            Expect.equal (previewPauseFocus true clothes LiftPause (Some (Ok None))) (Some (FocusPauseIcon clothes)) "nach dem Aufheben"
            Expect.equal (previewPauseFocus true clothes LiftPause (Some (Error "nein"))) (Some FocusLineAct) "Aufheben scheitert: „Erneut“"
            Expect.equal (previewPauseFocus true clothes LiftPause None) (Some FocusLineAct) "Aufheben bricht ab: „Erneut“"
            Expect.equal (previewPauseFocus true clothes PauseTarget (Some (Error "nein"))) None "Zeile bleibt, das Symbol behält den Fokus"
            Expect.equal (previewPauseFocus true clothes PauseTarget None) None "Abbruch: die Zeile bleibt"
            Expect.equal (previewPauseFocus false clothes PauseTarget (Some (Ok (Some PausedInBb)))) None "Dialog steht nicht mehr"
        }

        test "Das Pause-Symbol dreht bei eigener Pause, ist sonst bei laufender Pause gesperrt, auch unter einer Fehlermeldung" {
            let running = opened |> step (PausePreviewLine clothes)
            Expect.equal (previewIconState running (shownOf running) clothes) Button.RowIconBusy "eigene Pause"
            Expect.equal (previewIconState running (shownOf running) food) Button.RowIconLocked "andere Pause"
            Expect.equal (previewIconState opened (shownOf opened) food) Button.RowIconIdle "nichts läuft"
            for answer, text in
                [ PreviewPauseAnswered (1, current, clothes, PauseTarget, Error "nein"), RowFailed "Nicht pausiert: nein."
                  PreviewPauseCallLost (1, current, clothes, PauseTarget, "weg"), RowLost (pauseCallLostText true "weg") ] do
                let failed = running |> step answer
                Expect.equal (previewIconState failed (shownOf failed) clothes) Button.RowIconIdle $"{text}: danach frei"
                let inspector = { failed with PauseCall = PauseRunning (trip, current, failed.MonthGeneration) }
                Expect.equal (previewRowState inspector (shownOf inspector) clothes) text $"{text}: bleibt"
                Expect.equal (previewIconState inspector (shownOf inspector) clothes) Button.RowIconLocked $"{text}: darunter gesperrt"
        }
    ]

// ============================================
// Reihenfolgen (Doktrin Punkt 20)
// ============================================

/// Was die Aufzählung über den Zustand weiß, unabhängig vom getesteten Code. `Lines` kommt zum Orakel der Task dazu: nach
/// „Stand hat sich geändert“ liefert der Server nur die Kategorien, die er nicht pausiert hat.
type private Walk = {
    /// Steht die Vorschau (offen und nicht beim Anwenden)?
    Open: bool
    /// Die Öffnung des Dialogs.
    Gen: int
    PausedOnServer: Set<Guid>
    /// Im Dialog verborgen.
    Hidden: Set<Guid>
    Excluded: Set<Guid>
    /// Der laufende Aufruf: Kategorie, Absicht, Öffnung beim Start.
    Pending: (Guid * PauseIntent * int) option
    Last: Guid option
    Applying: bool
    Lines: Guid list
}

let private all = [ food; clothes; trip ]

let private events (walk: Walk) : (string * Msg * Walk) list =
    let ready = walk.Open && not walk.Applying
    [ for id, name in [ food, "A"; clothes, "B" ] do
          $"Pause {name}", PausePreviewLine id, walk
      match walk.Pending with
      | Some (id, PauseTarget, g) ->
          let name = if id = food then "A" else "B"
          let inDialog = ready && g = walk.Gen
          let answered = { walk with Pending = None }
          $"Antwort {name} ok", PreviewPauseAnswered (g, current, id, PauseTarget, Ok (Some PausedInBb)),
          { answered with
              PausedOnServer = walk.PausedOnServer.Add id
              Hidden = (if inDialog then walk.Hidden.Add id else walk.Hidden)
              Last = (if inDialog then Some id else walk.Last) }
          if id = food then
              $"Antwort {name} Fehler", PreviewPauseAnswered (g, current, id, PauseTarget, Error "nein"), answered
              // Der Abbruch: nicht gespeichert.
              $"Abbruch {name}", PreviewPauseCallLost (g, current, id, PauseTarget, "weg"), answered
      | Some (id, LiftPause, g) ->
          let inDialog = ready && g = walk.Gen
          let answered = { walk with Pending = None }
          "Antwort Aufheben ok", PreviewPauseAnswered (g, current, id, LiftPause, Ok None),
          { answered with
              PausedOnServer = walk.PausedOnServer.Remove id
              Hidden = (if inDialog then walk.Hidden.Remove id else walk.Hidden)
              Last = (if inDialog then None else walk.Last)
              Lines = (if inDialog && not (List.contains id walk.Lines) then walk.Lines @ [ id ] else walk.Lines) }
          "Antwort Aufheben Fehler", PreviewPauseAnswered (g, current, id, LiftPause, Error "nein"), answered
      | None -> ()
      "Anwenden", ConfirmTargets, walk
      "Häkchen A", ToggleTargetLine food,
      (let blocked =
          match walk.Pending with
          | Some (id, _, g) -> id = food && g = walk.Gen
          | None -> false
       if ready && not blocked then
           { walk with Excluded = (if walk.Excluded.Contains food then walk.Excluded.Remove food else walk.Excluded.Add food) }
       else walk)
      if ready then "Schließen", CloseTargets, { walk with Open = false }
      if not walk.Open then "Öffnen", OpenTargets, walk
      "Rückgängig", UndoPreviewPause, walk
      if walk.Applying then
          let fresh = all |> List.filter (fun id -> not (walk.PausedOnServer.Contains id))
          let freshSet = Set.ofList fresh
          let last = walk.Last |> Option.filter (fun id -> not (freshSet.Contains id))
          let kept = match last with Some id -> freshSet.Add id | None -> freshSet
          "Stand geändert", TargetsApplied (Ok (PreviewChanged (previewOf fresh))),
          { walk with
              Applying = false
              Lines = fresh
              Hidden = Set.difference walk.Hidden freshSet
              Last = last
              Excluded = Set.intersect walk.Excluded kept } ]

let private walkTests =
    let start =
        { Open = true; Gen = 1; PausedOnServer = Set.empty; Hidden = Set.empty; Excluded = Set.empty; Pending = None
          Last = None; Applying = false; Lines = all }
    let rec walkFrom (depth: int) (path: string list) (walk: Walk) (model: Model) : unit =
        if depth > 0 then
            for name, msg, after in events walk do
                let route = List.rev (name :: path) |> String.concat ", "
                let ready = walk.Open && not walk.Applying
                let model', cmd, _ = update msg model
                let sent = not (List.isEmpty cmd)
                let after, model' =
                    match name with
                    | "Pause A" | "Pause B" ->
                        let id = if name = "Pause A" then food else clothes
                        let expected = ready && walk.Pending.IsNone && List.contains id walk.Lines && not (walk.Hidden.Contains id)
                        Expect.equal sent expected $"{route}: Pausieren gesendet"
                        (if sent then { after with Pending = Some (id, PauseTarget, walk.Gen) } else after), model'
                    | "Rückgängig" ->
                        let expected = ready && walk.Pending.IsNone && walk.Last.IsSome
                        Expect.equal sent expected $"{route}: Rückgängig gesendet"
                        (match walk.Last with
                         | Some id when sent -> { after with Pending = Some (id, LiftPause, walk.Gen) }
                         | _ -> after),
                        model'
                    | "Anwenden" ->
                        let chosen = walk.Lines |> List.filter (fun id -> not (walk.Excluded.Contains id || walk.Hidden.Contains id))
                        let expected = ready && walk.Pending.IsNone && not (List.isEmpty chosen)
                        Expect.equal sent expected $"{route}: Anwenden gesendet"
                        if sent then
                            let _, preview = confirmTargets model
                            let total = chosen |> List.sumBy (fun id -> amounts[id])
                            Expect.equal
                                (preview |> Option.map (fun p -> p.Lines |> List.map (fun l -> l.CategoryId) |> Set.ofList, p.Total))
                                (Some (Set.ofList chosen, eur total))
                                $"{route}: Anwenden schickt Lines minus Excluded minus Hidden"
                            { after with Applying = true }, model'
                        else after, model'
                    | "Öffnen" ->
                        // Die neue Vorschau kommt sofort: der Server liefert nur, was er nicht pausiert hat.
                        let fresh = all |> List.filter (fun id -> not (walk.PausedOnServer.Contains id))
                        let loaded = model' |> step (PreviewLoaded (current, model'.TargetsPreviewGeneration, Ok (previewOf fresh)))
                        { after with Open = true; Gen = walk.Gen + 1; Hidden = Set.empty; Excluded = Set.empty; Last = None; Applying = false; Lines = fresh },
                        loaded
                    | _ -> after, model'
                // Orakel je Schritt.
                if after.Open && not after.Applying then
                    let shown = shownOf model'
                    Expect.equal
                        (visiblePreviewLines shown |> List.map (fun l -> l.CategoryId) |> Set.ofList)
                        (Set.difference (Set.ofList after.Lines) after.Hidden)
                        $"{route}: sichtbare Zeilen"
                    Expect.equal (shown.LastPause |> Option.map (fun l -> l.CategoryId)) after.Last $"{route}: Rückgängig gilt Last"
                    match after.Last, previewPauseLine model' shown with
                    | Some id, Some line -> Expect.stringContains line.Action names[id] $"{route}: Zeile nennt Last"
                    | None, None -> ()
                    | last, line -> failtest $"{route}: Zeile über den Knöpfen {line} zu Last {last}"
                    Expect.equal
                        (Set.intersect shown.Excluded (Set.ofList after.Lines))
                        (Set.intersect after.Excluded (Set.ofList after.Lines))
                        $"{route}: Abwahl"
                for id in all do
                    let expected = if after.PausedOnServer.Contains id then Some PausedInBb else None
                    Expect.equal (pauseOf model' id) expected $"{route}: Pause im Monat {names[id]}"
                Expect.equal (model'.PauseCall = PauseIdle) after.Pending.IsNone $"{route}: PauseCall"
                walkFrom (depth - 1) (name :: path) after model'
    testList "Pausieren in der Vorschau: Reihenfolgen" [
        test "In jeder Reihenfolge senden Pausieren, Rückgängig und Anwenden nur ohne laufende Pause, die Zeilen folgen dem Orakel und der Monat dem Server" {
            walkFrom 6 [] start opened
        }
    ]

[<Tests>]
let tests =
    testList "Pausieren in Targets anwenden im Client (budgeting-z3we7)" [ flowTests; reviewTests; walkTests ]
