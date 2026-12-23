/// Pausieren in der Vorschau "Targets anwenden" (budgeting-z3we7, ADR 0073, ADR 0079): jede Zeile kann das Target ihrer
/// Kategorie für den Monat der Vorschau pausieren, die Zeile verschwindet danach, "Rückgängig" holt die zuletzt pausierte
/// zurück. Alles rein, die View ruft es nur auf. Der Aufruf ist derselbe Endpoint wie im Inspektor (`setTargetPause`),
/// und er hält dasselbe globale `PauseCall`: es läuft höchstens eine Pause zugleich, im Dialog oder im Inspektor.
module Components.Budget.TargetsPause

open Shared.Budgeting
open Types
open Components.Budget.Types
open Components.Budget.Month
open Components.Budget.Targets
open Components.Budget.Moves
open Components.Budget.Pause
open Client.DesignSystem

let private dialogRunning (shown: PreviewShown) : bool =
    match shown.PauseCall with
    | PreviewPauseRunning _ -> true
    | PreviewPauseIdle
    | PreviewPauseFailed _
    | PreviewPauseLost _ -> false

/// Darf der Dialog jetzt einen Aufruf starten? Nur für den gezeigten Monat, nicht während eines Monatswechsels und nicht,
/// solange im Dialog schon einer läuft.
let private dialogCanCall (model: Model) (shown: PreviewShown) : bool =
    shownMonth model = Some shown.Shown.Month && not (monthChanging model) && not (dialogRunning shown)

/// Ist das Pause-Symbol der Zeile gesperrt? Solange im Dialog etwas läuft, eine Pause im Inspektor läuft
/// (`pauseLocked`) oder der Monat wechselt.
let previewPauseLocked (model: Model) (shown: PreviewShown) (categoryId: System.Guid) : bool =
    not (dialogCanCall model shown) || pauseLocked model categoryId

/// Ein Aufruf aus dem Dialog: die Öffnung (`TargetsPreviewGeneration`) beim Start, Monat und Auftrag. Die Antwort trägt
/// die Öffnung zurück, so ändert eine Antwort einer früheren Öffnung den Dialog nicht.
type PreviewPauseOrder = {
    Generation: int
    Month: string
    Request: TargetPauseRequest
}

/// Startet den Aufruf: der Dialog und das globale `PauseCall` laufen, so wartet der Pause-Knopf im Inspektor.
let private startCall (categoryId: System.Guid) (intent: PauseIntent) (shown: PreviewShown) (model: Model) =
    let month = shown.Shown.Month
    { model with
        Targets = PreviewReady { shown with PauseCall = PreviewPauseRunning (categoryId, intent) }
        PauseCall = PauseRunning (categoryId, month, model.MonthGeneration) },
    Some
        { Generation = model.TargetsPreviewGeneration
          Month = month
          Request = { CategoryId = categoryId; Intent = intent; CommandId = None } }

/// Das Pause-Symbol der Zeile. Gesendet wird nur bei stehender Vorschau, für eine Zeile, die sie zeigt, und nie,
/// solange etwas sperrt (`previewPauseLocked`).
let startPreviewPause (categoryId: System.Guid) (model: Model) : Model * PreviewPauseOrder option =
    match model.Targets with
    | PreviewReady shown when
        shown.Shown.Lines |> List.exists (fun l -> l.CategoryId = categoryId)
        && not (shown.Paused.Contains categoryId)
        && not (previewPauseLocked model shown categoryId)
        ->
        startCall categoryId PauseTarget shown model
    | _ -> model, None

/// "Rückgängig" (und "Erneut" nach einem gescheiterten Aufheben): hebt die Pause der zuletzt pausierten Kategorie auf.
let startPreviewLift (model: Model) : Model * PreviewPauseOrder option =
    match model.Targets with
    | PreviewReady ({ LastPause = Some last } as shown) when not (previewPauseLocked model shown last.CategoryId) ->
        startCall last.CategoryId LiftPause shown model
    | _ -> model, None

/// Gilt die Antwort dem Dialog? Nur derselben Öffnung (`TargetsPreviewGeneration`) bei stehender Vorschau, deren
/// laufender Aufruf genau dieser ist. Sonst ändert sie nur den Monat, eine Ablehnung meldet sich wie im Inspektor.
let previewAnswerInDialog (generation: int) (categoryId: System.Guid) (intent: PauseIntent) (model: Model) : bool =
    generation = model.TargetsPreviewGeneration
    && (match model.Targets with
        | PreviewReady shown -> shown.PauseCall = PreviewPauseRunning (categoryId, intent)
        | _ -> false)

/// Der Satz unter der Zeile, wenn der Server das Pausieren ablehnte. Ohne Grund ("Nicht pausiert."), wenn er antwortete,
/// die Kategorie sei nicht pausiert. Ein Punkt am Ende des Grunds fällt weg, sonst stünden zwei.
let previewPauseFailureText (reason: string option) : string =
    match reason with
    | Some message when message.Trim() <> "" -> $"Nicht pausiert: {message.Trim().TrimEnd('.')}."
    | _ -> "Nicht pausiert."

/// Der Grund in der Zeile über den Knöpfen, wenn der Server nach dem Aufheben meldet, die Pause stehe noch.
[<Literal>]
let PauseStillStandsText = "Die Pause besteht weiter."

/// Der Grund, wenn das Aufheben abbrach. Nur mit Neu-Lesen verspricht der Text es (wie `pauseCallLostText`).
let previewLiftLostReason (rereads: bool) (message: string) : string =
    let reason = message.TrimEnd('.')
    if rereads then $"{reason}. Der Stand wird gleich neu gelesen." else $"{reason}."

/// Der ganze Satz dazu, außerhalb des Dialogs.
let previewLiftLostText (rereads: bool) (message: string) : string =
    $"Ob die Pause aufgehoben ist, ist unklar: {previewLiftLostReason rereads message}"

/// Die Meldung in der Zeile im Sheet oder in der Leiste, wenn der Aufruf nicht wirkte und den Dialog niemand sieht
/// (geschlossen, neu geöffnet oder Seite verlassen): abgelehnt, oder die Pause steht danach nicht wie gewollt. Den Namen
/// der Kategorie setzt `routeSheetLine` ein, wenn sie nicht gezeigt wird. `None`: es hat geklappt.
let previewPauseAwayText (intent: PauseIntent) (result: Result<PauseSource option, string>) : string option =
    match intent, result with
    | PauseTarget, Error message -> Some (pauseRejectedText message)
    | LiftPause, Error message -> Some $"Pause nicht aufgehoben: {message}"
    | PauseTarget, Ok None -> Some (previewPauseFailureText None)
    | LiftPause, Ok (Some _) -> Some "Pause nicht aufgehoben: Sie besteht weiter."
    | PauseTarget, Ok (Some _)
    | LiftPause, Ok None -> None

/// Die Meldung, wenn der Aufruf abbrach und der Dialog nicht mehr steht. `rereads` wie bei `pauseCallLostText`.
let previewPauseLostAwayText (intent: PauseIntent) (rereads: bool) (message: string) : string =
    match intent with
    | PauseTarget -> pauseCallLostText rereads message
    | LiftPause -> previewLiftLostText rereads message

/// Gibt das globale `PauseCall` frei, wenn es dieser Aufruf ist. Die Meldung steht im Dialog oder geht als Zeile hinaus.
let private release (categoryId: System.Guid) (month: string) (model: Model) : Model =
    match model.PauseCall with
    | PauseRunning (c, m, _) when c = categoryId && m = month -> { model with PauseCall = PauseIdle }
    | _ -> model

/// Nimmt die Antwort ein. Bei `Ok` folgt die Pause im geladenen Monat (`withPause`), Fehlt und Frei folgen. Den Dialog
/// ändert sie nur, wenn sie ihm gilt (`previewAnswerInDialog`): Pausieren verbirgt die Zeile und merkt sie für
/// "Rückgängig", Aufheben holt sie an ihren Platz zurück, mit dem Häkchen von vorher.
let applyPreviewPauseAnswered
    (generation: int)
    (month: string)
    (categoryId: System.Guid)
    (intent: PauseIntent)
    (result: Result<PauseSource option, string>)
    (model: Model)
    : Model =
    let inDialog = previewAnswerInDialog generation categoryId intent model
    let released = release categoryId month model
    let withMonth =
        match result with
        | Ok pause -> withPause categoryId month pause released
        | Error _ -> released
    match withMonth.Targets with
    | PreviewReady shown when inDialog ->
        let failed message = { shown with PauseCall = PreviewPauseFailed (categoryId, intent, message) }
        let shown' =
            match intent, result with
            | PauseTarget, Ok (Some _) ->
                let line = shown.Shown.Lines |> List.tryFind (fun l -> l.CategoryId = categoryId)
                { shown with
                    Paused = shown.Paused.Add categoryId
                    LastPause = (match line with Some l -> Some l | None -> shown.LastPause)
                    PauseCall = PreviewPauseIdle }
            | PauseTarget, Ok None -> failed (previewPauseFailureText None)
            | PauseTarget, Error message -> failed (previewPauseFailureText (Some message))
            | LiftPause, Ok None ->
                let present = shown.Shown.Lines |> List.exists (fun l -> l.CategoryId = categoryId)
                let lines =
                    match shown.LastPause with
                    | Some l when not present && l.CategoryId = categoryId -> shown.Shown.Lines @ [ l ]
                    | _ -> shown.Shown.Lines
                { shown with
                    Shown = { shown.Shown with Lines = lines }
                    Paused = shown.Paused.Remove categoryId
                    LastPause = None
                    PauseCall = PreviewPauseIdle }
            | LiftPause, Ok (Some _) -> failed PauseStillStandsText
            | LiftPause, Error message -> failed message
        { withMonth with Targets = PreviewReady shown' }
    | _ -> withMonth

/// Der Aufruf brach ab: ob er gespeichert ist, ist unbekannt. Im Dialog steht beim Pausieren der Text aus
/// `pauseCallLostText` unter der Zeile, beim Aufheben der Grund in der Zeile über den Knöpfen; die Zeile bleibt, wie sie
/// war. `rereads`: der Aufrufer liest den Monat still neu (`pauseCallLostRereads`).
let applyPreviewPauseCallLost
    (generation: int)
    (month: string)
    (categoryId: System.Guid)
    (intent: PauseIntent)
    (rereads: bool)
    (message: string)
    (model: Model)
    : Model =
    let inDialog = previewAnswerInDialog generation categoryId intent model
    let released = release categoryId month model
    match released.Targets with
    | PreviewReady shown when inDialog ->
        let text =
            match intent with
            | PauseTarget -> pauseCallLostText rereads message
            | LiftPause -> previewLiftLostReason rereads message
        { released with Targets = PreviewReady { shown with PauseCall = PreviewPauseLost (categoryId, intent, text) } }
    | _ -> released

/// Wohin der Fokus nach einer Antwort im Dialog geht, wenn sein Knopf verschwand (§7.8 Punkt 6): nach dem Pausieren auf
/// den Knopf der Zeile über den Knöpfen („Rückgängig“), nach dem Aufheben auf das Pause-Symbol der zurückgeholten Zeile,
/// nach einem gescheiterten oder abgebrochenen Aufheben auf „Erneut“. Scheitert Pausieren, bleibt die Zeile und ihr
/// Symbol behält den Fokus.
type PreviewFocus =
    | FocusLineAct
    | FocusPauseIcon of categoryId: System.Guid

/// Der Fokus nach einer Antwort (`Ok` und `Error`) oder einem Abbruch (`None`), nur wenn sie dem Dialog gilt.
let previewPauseFocus
    (inDialog: bool)
    (categoryId: System.Guid)
    (intent: PauseIntent)
    (result: Result<PauseSource option, string> option)
    : PreviewFocus option =
    if not inDialog then None
    else
        match intent, result with
        | PauseTarget, Some (Ok (Some _)) -> Some FocusLineAct
        | PauseTarget, _ -> None
        | LiftPause, Some (Ok None) -> Some (FocusPauseIcon categoryId)
        | LiftPause, _ -> Some FocusLineAct

/// Das Element zum Fokus, als Selektor auf die Kennungen in `TargetsView`.
let previewFocusSelector (focus: PreviewFocus) : string =
    match focus with
    | FocusLineAct -> "[data-testid='targets-pause-line'] [data-feedback-action]"
    | FocusPauseIcon categoryId ->
        $"[data-testid='targets-line'][data-category='{categoryId}'] [data-testid='targets-line-pause']"

/// Wie eine Zeile der Vorschau steht.
type PreviewRowState =
    | RowIdle
    /// Ihre Pause läuft: gedämpft, das Symbol dreht, die Checkbox ist gesperrt.
    | RowRunning
    /// Ein anderer Aufruf läuft: das Symbol ist gesperrt.
    | RowLocked
    /// Pausieren scheiterte: der Satz steht unter der Zeile.
    | RowFailed of text: string
    /// Der Aufruf brach ab: gelb unter der Zeile, ob die Pause steht, ist offen.
    | RowLost of text: string

let previewRowState (model: Model) (shown: PreviewShown) (categoryId: System.Guid) : PreviewRowState =
    match shown.PauseCall with
    | PreviewPauseRunning (c, PauseTarget) when c = categoryId -> RowRunning
    | PreviewPauseFailed (c, PauseTarget, text) when c = categoryId -> RowFailed text
    | PreviewPauseLost (c, PauseTarget, text) when c = categoryId -> RowLost text
    | _ when previewPauseLocked model shown categoryId -> RowLocked
    | _ -> RowIdle

/// Der Zustand des Pause-Symbols der Zeile: dreht, solange ihre Pause läuft, gesperrt, solange etwas anderes läuft oder
/// sperrt (auch unter einer Fehlermeldung), sonst frei.
let previewIconState (model: Model) (shown: PreviewShown) (categoryId: System.Guid) : Button.RowIconState =
    match previewRowState model shown categoryId with
    | RowRunning -> Button.RowIconBusy
    | RowLocked -> Button.RowIconLocked
    | RowFailed _
    | RowLost _ when previewPauseLocked model shown categoryId -> Button.RowIconLocked
    | RowFailed _
    | RowLost _
    | RowIdle -> Button.RowIconIdle

/// Name des Pause-Symbols: „<Name> für <Monat> pausieren“, der Monat ohne Jahr.
let previewPauseLabel (categoryName: string) (month: string) : string =
    $"{categoryName} für {monthNameLabel month} pausieren"

/// Name des Pause-Symbols, solange seine Pause läuft.
let previewPauseBusyLabel (categoryName: string) : string = $"{categoryName} wird pausiert"

/// Der Knopf in der Zeile über den Knöpfen.
type PreviewLineAct =
    | UndoAct
    | RetryLiftAct
    | NoAct

/// Die Zeile über den Knöpfen: Ton, Text, Grund, Knopf, und ob der Knopf gesperrt ist.
type PreviewPauseLine = {
    Tone: Feedback.Tone
    Action: string
    Detail: string option
    Act: PreviewLineAct
    ActLocked: bool
}

/// Was über den Knöpfen steht. Läuft das Aufheben: „Pause bei <Name> wird aufgehoben …“ ohne Knopf. Scheiterte es: rot
/// „Pause bei <Name> nicht aufgehoben:“ mit Grund und „Erneut“, brach es ab, gelb „Unklar, ob die Pause bei <Name>
/// aufgehoben ist:“. Sonst nach einer Pause „<Name> für <Monat> pausiert“ mit
/// „Rückgängig“; der Knopf ist gesperrt, solange etwas anderes läuft.
let previewPauseLine (model: Model) (shown: PreviewShown) : PreviewPauseLine option =
    match shown.LastPause with
    | None -> None
    | Some last ->
        let locked = previewPauseLocked model shown last.CategoryId
        match shown.PauseCall with
        | PreviewPauseRunning (c, LiftPause) when c = last.CategoryId ->
            Some
                { Tone = Feedback.Tone.Running
                  Action = $"Pause bei {last.CategoryName} wird aufgehoben …"
                  Detail = None
                  Act = NoAct
                  ActLocked = true }
        | PreviewPauseFailed (c, LiftPause, message) when c = last.CategoryId ->
            Some
                { Tone = Feedback.Tone.Error
                  Action = $"Pause bei {last.CategoryName} nicht aufgehoben:"
                  Detail = Some message
                  Act = RetryLiftAct
                  ActLocked = locked }
        | PreviewPauseLost (c, LiftPause, message) when c = last.CategoryId ->
            Some
                { Tone = Feedback.Tone.Warning
                  Action = $"Unklar, ob die Pause bei {last.CategoryName} aufgehoben ist:"
                  Detail = Some message
                  Act = RetryLiftAct
                  ActLocked = locked }
        | _ ->
            Some
                { Tone = Feedback.Tone.Ok
                  Action = $"{last.CategoryName} für {monthNameLabel shown.Shown.Month} pausiert"
                  Detail = None
                  Act = UndoAct
                  ActLocked = locked }

/// Der Satz statt der Zeilen: ohne jede Zeile der heutige, sind alle gezeigten im Dialog pausiert der neue. Sonst keiner.
let previewEmptyText (shown: PreviewShown) : string option =
    if not (List.isEmpty (visiblePreviewLines shown)) then None
    elif Set.isEmpty shown.Paused then Some "Keine Kategorie hat einen Fehlbetrag. Es gibt nichts anzuwenden."
    else Some "Alle Kategorien mit Fehlbetrag sind pausiert. Es gibt nichts anzuwenden."

/// Kann "Anwenden" senden? Mit gewählter Zeile, ohne laufende Pause (im Dialog oder im Inspektor) und wenn Zuweisen ruht.
let canApplyPreview (model: Model) (shown: PreviewShown) : bool =
    canApplyTargets shown && not (pauseBusy model) && canStartMove model
