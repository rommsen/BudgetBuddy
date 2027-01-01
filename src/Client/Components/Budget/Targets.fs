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

/// Wie viele Zeilen die Vorschau haben wird, aus dem geladenen Monat (dieselbe Auswahl wie der Server,
/// `targetApplicationLines`). So hoch ist der Platzhalter, solange sie lädt (budgeting-wnkgj).
let expectedPreviewLines (model: Model) : int =
    match model.Month with
    | Success month -> targetApplicationLines month |> fst |> List.length
    | _ -> 0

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
            | PreviewPauseFailed _
            | PreviewPauseLost _ -> PreviewPauseIdle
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

/// Antwort auf "Übernehmen". Hat sich BBs Monat geändert, steht die neue Vorschau mit dem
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
            { model with Targets = ApplyDone { Sent = sent; Report = report } }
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

/// Die offene Summe der erwarteten Einnahmen aus dem Monat der Seite (budgeting-wht0m).
let openExpectedIncome (model: Model) : Money option =
    match model.Month with
    | Success month -> month.OpenExpectedIncome
    | _ -> None

/// Das Urteil über "Zu verteilen danach" in der Vorschau und "Zu verteilen jetzt" nach dem Anwenden, je über den eigenen
/// Betrag und nicht über Zu verteilen des Monats (Styleguide §2 „Rot heißt Minus“).
let targetsVerdict (model: Model) (toBeBudgeted: Money) : MinusVerdict =
    minusVerdict (openExpectedIncome model) toBeBudgeted.Amount

/// Die Antwort auf "Übernehmen" fehlt (budgeting-kyxjj): ob etwas geschrieben wurde, ist unbekannt.
let applyLost (model: Model) : Model =
    match model.Targets with
    | Applying shown -> { model with Targets = ApplyFailed (selectedPreview shown, ApplyLost) }
    | _ -> model

/// Die gelbe Zeile, wenn die Antwort auf „Übernehmen“ fehlt, mit festem Grund (Vorbild `ruleTestLostText`).
[<Literal>]
let ApplyLostText = "Ob etwas geschrieben wurde, ist unklar: keine Antwort vom Server. Beim Schließen wird der Monat neu gelesen."

/// Die Zeile über "Schließen" nach einem gescheiterten Übernehmen (budgeting-kyxjj, Styleguide §7.13): eine Ablehnung des
/// Servers rot mit Grund, er schreibt dann nichts (`applyTargetsWith` prüft vorher); eine fehlende Antwort gelb wie der
/// unklare Ausgang in "Minus ausgleichen".
let applyFailureLine (failure: ApplyFailure) : SheetLineTone * string =
    match failure with
    | ApplyRefused message -> LineError, $"Nicht angewendet: {message}"
    | ApplyLost -> LineWarning, ApplyLostText

/// Dialog schließen. Während Übernehmen läuft, bleibt er offen. Nach einer Anwendung (auch nach einem gescheiterten
/// Aufruf) muss die Seite den Monat neu lesen (`Some`), weil sich BBs Stand geändert haben kann. Nach einem Bericht
/// bleibt die Liste stehen, mit den geschriebenen Zeilen eingetragen, und der Monat wird still gelesen. Ist der Ausgang
/// unklar (gescheiterter Lauf), ist der alte Stand keine Rechengrundlage: `awaitMonth`.
let closeTargets (model: Model) : Model * MonthReread option =
    match model.Targets with
    | Applying _ -> model, None
    | ApplyDone { Report = report } ->
        let closed, reread = rereadMonth (withReport report { model with Targets = TargetsClosed })
        closed, Some reread
    | ApplyFailed _ -> awaitMonth { model with Targets = TargetsClosed }, Some FullReread
    | _ -> { model with Targets = TargetsClosed }, None

/// Die Zeile über dem Bericht nach dem Anwenden. Jede Zeile des Berichts ist geschrieben.
let appliedCountText (report: ApplyReport) : string =
    match report.Lines.Length with
    | 1 -> "1 Target angewendet"
    | count -> $"{count} Targets angewendet"

/// Wie sich Zu verteilen nach dem Lauf zur Vorschau verhält.
type ActualCheck =
    | SameAsPreview
    /// Der Server meldet einen anderen Betrag als die Vorschau.
    | DiffersFromPreview of actual: Shared.Domain.Money
    /// Das erneute Lesen nach dem Lauf scheiterte.
    | ActualUnknown

let actualCheck (preview: TargetPreview) (report: ApplyReport) : ActualCheck =
    match report.ActualToBeBudgeted with
    | None -> ActualUnknown
    | Some actual when actual = preview.ToBeBudgetedAfter -> SameAsPreview
    | Some actual -> DiffersFromPreview actual
