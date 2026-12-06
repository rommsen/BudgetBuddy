/// "Targets anwenden" als reine Übergänge (budgeting-h2zfn).
module Components.Budget.Targets

open Shared.Domain
open Shared.Budgeting
open Types
open Components.Budget.Types
open Components.Budget.Month
open Client.DesignSystem

/// Dialog öffnen oder nach gescheiterter Vorschau "Wiederholen". Nur bei geladenem Monat und nur,
/// wenn der Dialog zu ist oder an der Vorschau scheiterte; `true` heißt: der Aufrufer muss die
/// Vorschau holen, mit der neuen `TargetsPreviewGeneration`.
let openTargets (model: Model) : Model * bool =
    match model.Month, model.Targets with
    | Success _, (TargetsClosed | PreviewFailed _)
        when shownMonthKind model |> Option.exists targetsAllowed && not (monthChanging model) ->
        { model with Targets = PreviewLoading; TargetsPreviewGeneration = model.TargetsPreviewGeneration + 1 }, true
    | _ -> model, false

/// Eine frisch gezeigte Vorschau: alle Zeilen gewählt, nichts pausiert, im Dialog läuft nichts.
let previewShownOf (preview: TargetPreview) : PreviewShown =
    { Shown = preview; Changed = false; Excluded = Set.empty; Paused = Set.empty; LastPause = None; PauseCall = PreviewPauseIdle }

/// Antwort der Vorschau einnehmen. Eine Antwort zu einem anderen Monat, zu einem inzwischen
/// geschlossenen Dialog oder zu einer früheren Öffnung wird verworfen (budgeting-gvajj).
let applyPreviewLoaded (month: string) (generation: int) (result: Result<TargetPreview, string>) (model: Model) : Model =
    if shownMonth model <> Some month || model.Targets <> PreviewLoading || generation <> model.TargetsPreviewGeneration then
        model
    else
        match result with
        | Ok preview -> { model with Targets = PreviewReady (previewShownOf preview) }
        | Error message -> { model with Targets = PreviewFailed message }

/// Die Zeilen, die der Dialog zeigt: alle des Servers ohne die im Dialog pausierten (budgeting-z3we7).
let visiblePreviewLines (shown: PreviewShown) : TargetLine list =
    shown.Shown.Lines |> List.filter (fun l -> not (shown.Paused.Contains l.CategoryId))

/// Die Vorschau mit der Auswahl: nur die gewählten, nicht pausierten Zeilen, Summe und Zu verteilen danach folgen ihnen
/// (budgeting-m3x7f, budgeting-z3we7). Das zeigt der Dialog, und das geht an den Server.
let selectedPreview (shown: PreviewShown) : TargetPreview =
    previewWithLines shown.Shown (visiblePreviewLines shown |> List.filter (fun l -> not (shown.Excluded.Contains l.CategoryId)))

/// Ist die Zeile gewählt?
let lineChosen (shown: PreviewShown) (categoryId: System.Guid) : bool =
    not (shown.Excluded.Contains categoryId)

/// Die Checkbox einer Zeile: ab- oder wieder anwählen. Nur, solange die Vorschau steht, nie die Zeile, deren Pause gerade
/// läuft (budgeting-z3we7). Ein Häkchen ist die nächste Aktion im Dialog: eine Fehlermeldung zu einer Pause endet.
let toggleTargetLine (categoryId: System.Guid) (model: Model) : Model =
    match model.Targets with
    | PreviewReady { PauseCall = PreviewPauseRunning (running, _) } when running = categoryId -> model
    | PreviewReady shown ->
        let excluded =
            if shown.Excluded.Contains categoryId then shown.Excluded.Remove categoryId else shown.Excluded.Add categoryId
        let call =
            match shown.PauseCall with
            | PreviewPauseFailed _ -> PreviewPauseIdle
            | call -> call
        { model with Targets = PreviewReady { shown with Excluded = excluded; PauseCall = call } }
    | _ -> model

/// Kann "Anwenden" senden? Nur mit mindestens einer gewählten Zeile.
let canApplyTargets (shown: PreviewShown) : bool =
    not (List.isEmpty (selectedPreview shown).Lines)

/// "Anwenden". Gibt die Vorschau zurück, die an den Server geht: nur die gewählten Zeilen, abgewählte werden nicht
/// geschrieben. Ohne gewählte Zeile gibt es nichts anzuwenden; ein zweiter Klick während des Laufs tut nichts. Ein
/// negatives Zu verteilen danach sperrt nichts.
let confirmTargets (model: Model) : Model * TargetPreview option =
    match model.Targets with
    | PreviewReady shown when canApplyTargets shown && not (pauseBusy model) ->
        { model with Targets = Applying shown }, Some (selectedPreview shown)
    | _ -> model, None

/// Antwort auf "Übernehmen". Hat sich YNABs Stand geändert, steht die neue Vorschau mit dem
/// Hinweis da (nichts wurde geschrieben). Die Abwahl bleibt für jede Kategorie, die in der neuen Vorschau noch steht:
/// ein zweites Anwenden schreibt keine Zeile, die Roman abgewählt hatte. Die zuletzt im Dialog pausierte Kategorie behält
/// ihr Häkchen von vorher und "Rückgängig" bleibt (budgeting-z3we7). Liefert die frische Vorschau eine pausierte
/// Kategorie wieder, ist sie nicht mehr verborgen, und ist es die zuletzt pausierte, fällt "Rückgängig" weg.
let applyApplied (result: Result<ApplyResult, string>) (model: Model) : Model =
    match model.Targets with
    | Applying shown ->
        let sent = selectedPreview shown
        match result with
        | Ok (Applied report) ->
            { model with Targets = ApplyDone { Sent = sent; Report = report; Retrying = false; RetryError = None } }
        | Ok (PreviewChanged fresh) ->
            let stillShown = fresh.Lines |> List.map (fun l -> l.CategoryId) |> Set.ofList
            let lastPause = shown.LastPause |> Option.filter (fun l -> not (stillShown.Contains l.CategoryId))
            let kept =
                match lastPause with
                | Some l -> stillShown.Add l.CategoryId
                | None -> stillShown
            { model with
                Targets =
                    PreviewReady
                        { Shown = fresh
                          Changed = true
                          Excluded = Set.intersect shown.Excluded kept
                          Paused = Set.difference shown.Paused stillShown
                          LastPause = lastPause
                          PauseCall = PreviewPauseIdle } }
        | Error message -> { model with Targets = ApplyFailed (sent, ApplyRefused message) }
    | _ -> model

/// Wie "Zu verteilen danach" in der Vorschau steht (budgeting-kyxjj, Styleguide §2 „Rot heißt Minus“).
type AfterTone =
    /// Im Minus: rot, wie im Tab Geld.
    | AfterMinus
    /// Null oder im Plus: im Ton der Zeile.
    | AfterPlain

let toBeBudgetedAfterTone (amount: decimal) : AfterTone =
    if amount < 0m then AfterMinus else AfterPlain

/// Die Antwort auf "Übernehmen" fehlt (budgeting-kyxjj): ob etwas geschrieben wurde, ist unbekannt.
let applyLost (model: Model) : Model =
    match model.Targets with
    | Applying shown -> { model with Targets = ApplyFailed (selectedPreview shown, ApplyLost) }
    | _ -> model

/// Die gelbe Zeile, wenn die Antwort auf „Übernehmen“ fehlt. Ein fester deutscher Grund statt des Texts der Ausnahme
/// (Styleguide §8, Vorbild `ruleTestLostText`): der rohe Text ist englisch und machte die Zeile am Handy vier Zeilen hoch.
[<Literal>]
let ApplyLostText = "Ob etwas geschrieben wurde, ist unklar: keine Antwort vom Server. Beim Schließen wird der Monat neu gelesen."

/// Die Zeile über "Schließen" nach einem gescheiterten Übernehmen (budgeting-kyxjj, Styleguide §7.13): eine Ablehnung des
/// Servers rot mit Grund, er schreibt dann nichts (`applyTargetsWith` prüft vorher); eine fehlende Antwort gelb wie der
/// unklare Ausgang in "Minus ausgleichen".
let applyFailureLine (failure: ApplyFailure) : SheetLineTone * string =
    match failure with
    | ApplyRefused message -> LineError, $"Nicht angewendet: {message}"
    | ApplyLost -> LineWarning, ApplyLostText

/// "Fehlgeschlagene erneut senden". Gibt die Anwendung zurück, die der Server erneut senden
/// soll; ohne fehlgeschlagene Zeile oder während eines Laufs `None`.
let retryFailed (model: Model) : Model * string option =
    match model.Targets with
    | ApplyDone applied when not applied.Retrying && failedCount applied.Report > 0 ->
        { model with Targets = ApplyDone { applied with Retrying = true; RetryError = None } }, Some applied.Report.ApplicationId
    | _ -> model, None

let applyRetried (result: Result<ApplyReport, string>) (model: Model) : Model =
    match model.Targets with
    | ApplyDone applied when applied.Retrying ->
        match result with
        | Ok report -> { model with Targets = ApplyDone { applied with Report = report; Retrying = false; RetryError = None } }
        | Error message -> { model with Targets = ApplyDone { applied with Retrying = false; RetryError = Some message } }
    | _ -> model

/// Dialog schließen. Während Übernehmen oder erneutem Senden läuft, bleibt er offen. Nach
/// einer Anwendung (auch nach einem gescheiterten Aufruf) muss die Seite den Monat neu
/// lesen (`Some`), weil YNABs Stand sich geändert haben kann. Nach einem Bericht bleibt die Liste
/// stehen, mit den geschriebenen Zeilen eingetragen, und der Monat wird still gelesen. Ist der Ausgang
/// unklar (gescheiterter Lauf oder gescheitertes erneutes Senden), ist der alte Stand keine
/// Rechengrundlage: `awaitMonth`.
let closeTargets (model: Model) : Model * MonthReread option =
    match model.Targets with
    | Applying _ -> model, None
    | ApplyDone applied when applied.Retrying -> model, None
    | ApplyDone { Report = report; RetryError = None } ->
        let closed, reread = rereadMonth (withReport report { model with Targets = TargetsClosed })
        closed, Some reread
    | ApplyDone _
    | ApplyFailed _ -> awaitMonth { model with Targets = TargetsClosed }, Some FullReread
    | _ -> { model with Targets = TargetsClosed }, None

/// Wie sich Zu verteilen nach dem Lauf zur Vorschau verhält.
type ActualCheck =
    | SameAsPreview
    /// YNAB meldet einen anderen Betrag als die Vorschau.
    | DiffersFromPreview of actual: Shared.Domain.Money
    /// Das erneute Lesen nach dem Lauf scheiterte.
    | ActualUnknown

let actualCheck (preview: TargetPreview) (report: ApplyReport) : ActualCheck =
    match report.ActualToBeBudgeted with
    | None -> ActualUnknown
    | Some actual when actual = preview.ToBeBudgetedAfter -> SameAsPreview
    | Some actual -> DiffersFromPreview actual

/// Die Zeilen des Berichts. Geschriebene stehen nach den Problemfällen, damit Fehlgeschlagene oben sichtbar sind.
let reportLines (report: ApplyReport) : ApplyLineResult list =
    report.Lines |> List.sortBy (fun l -> match l.Outcome with Written -> 1 | _ -> 0)
