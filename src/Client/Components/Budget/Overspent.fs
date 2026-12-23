/// Die Überziehung im Kopf der Budget-Seite (budgeting-hv4t8, Skizze „Budget-Kopf: Überziehung erklären“): der Knopf neben
/// dem Block Zu verteilen, seine Erklärung (am PC ein Popover, am Handy ein Sheet) mit Ursachen und dem Knopf „<Betrag>
/// aus Zu verteilen decken“. Alles hier ist rein: Texte, Ursachen, der Auftrag zum Decken und der Stand des Laufs. Die
/// Budget-Seite macht aus `update` die Aufrufe. So läuft jede Reihenfolge von Nachrichten unter .NET durch.
module Components.Budget.Overspent

open System
open Shared.Domain
open Shared.Budgeting
open Client.DesignSystem

let private moneyText (m: Money) = Money.formatAmountText false true m.Amount m.Currency

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

/// Ein Betrag ohne Vorzeichen: „215,91 €“.
let private unsigned (m: Money) = moneyText { m with Amount = abs m.Amount }

/// Der Monat `offset` Monate nach "YYYY-MM-01".
let private shifted (offset: int) (month: string) : string option =
    monthNumberOf month |> Option.map (fun number -> monthOfNumber (number + offset))

/// „Dezembers“ in „Kategorien des Dezembers“. März bleibt „März“.
let private genitive (name: string) = if name.EndsWith "s" || name = "März" then name else name + "s"

/// Der letzte Tag des Monats, kurz „31.12.“ und lang „31. Dezember“.
let private lastDay (month: string) : (string * string) option =
    match month.Split '-', monthNameOf month with
    | [| yyyy; mm; _ |], Some name ->
        match Int32.TryParse yyyy, Int32.TryParse mm with
        | (true, year), (true, m) ->
            let day = DateTime.DaysInMonth(year, m)
            Some ($"{day}." + (string m).PadLeft(2, '0') + ".", $"{day}. {name}")
        | _ -> None
    | _ -> None

let private negative (value: Money option) : Money option = value |> Option.filter (fun m -> m.Amount < 0m)

// ============================================
// Knopf im Kopf
// ============================================

/// Der Knopf zur Überziehung (R1): erste Zeile `Lead`, Betrag ohne Vorzeichen in Rot, dann `Word`; zweite Zeile `Sub`.
type OverspentButton = { Lead: string; Amount: string; Word: string; Sub: string }

/// Die erste Zeile als ein Satz, für den Namen des Knopfs.
let buttonLine (button: OverspentButton) : string = $"{button.Lead}{button.Amount} {button.Word}"

/// Welche Überziehung der gezeigte Monat hat (F5): im laufenden Monat H die offene O(H) und der Abzug aus dem Vormonat,
/// in H+1 der Abzug aus H; sonst keine.
type OverspentCase =
    /// Laufender Monat: offene Überziehung, dazu vielleicht ein Abzug aus dem Vormonat (F1).
    | OpenInCurrent of open': Money * deducted: Money option
    /// Laufender Monat nur mit Abzug aus dem Vormonat („nach dem Ersten“).
    | DeductedInCurrent of deducted: Money
    /// Folgemonat H+1: darin der Abzug aus H, bis zum Monatsende in H deckbar.
    | DeductedInNext of deducted: Money

/// Der Fall des Monats `month` bei laufendem Monat `currentMonth`, `None` ohne Überziehung, in abgeschlossenen Monaten,
/// ab H+2 und ohne Werte vom Server.
let overspentCase (currentMonth: string) (month: BudgetMonth) : OverspentCase option =
    let opened = negative month.MonthOverspent
    let deducted = negative month.PreviousMonthOverspent
    if month.Month = currentMonth then
        match opened, deducted with
        | Some o, d -> Some (OpenInCurrent (o, d))
        | None, Some d -> Some (DeductedInCurrent d)
        | None, None -> None
    elif Some month.Month = shifted 1 currentMonth then
        deducted |> Option.map DeductedInNext
    else
        None

/// Die Texte des Knopfs (ersetzt die Zeilen `toBeBudgetedNotes`): Monatsnamen ohne Jahr, Beträge ohne Vorzeichen.
/// `None` ohne Überziehung oder ohne lesbaren Monat.
let overspentButton (currentMonth: string) (month: BudgetMonth) : OverspentButton option =
    let name offset = shifted offset currentMonth |> Option.bind monthNameOf
    match overspentCase currentMonth month with
    | Some (OpenInCurrent (o, None)) ->
        name 1
        |> Option.map (fun next ->
            { Lead = ""; Amount = unsigned o; Word = "überzogen"; Sub = $"geht am 1. {next} von Zu verteilen ab" })
    | Some (OpenInCurrent (o, Some d)) ->
        name -1
        |> Option.map (fun before ->
            { Lead = ""; Amount = unsigned o; Word = "überzogen"; Sub = $"dazu {unsigned d} aus {before} abgezogen" })
    | Some (DeductedInCurrent d) ->
        name -1
        |> Option.map (fun before ->
            { Lead = ""; Amount = unsigned d; Word = $"aus {before} abgezogen"; Sub = $"{before} überzogen geblieben" })
    | Some (DeductedInNext d) ->
        match name 0, lastDay currentMonth with
        | Some current, Some (short, _) ->
            Some { Lead = "darin "; Amount = unsigned d; Word = $"aus {current}"; Sub = $"bis {short} im {current} deckbar" }
        | _ -> None
    | None -> None

// ============================================
// Erklärung
// ============================================

/// Wohin ein Klick auf eine Ursache führt.
type CauseTarget =
    /// Ins Kassenbuch, „Alle im Budget“, mit Chip „Ohne Kategorie“ und dem Monat.
    | UncategorizedInLedger of month: string
    /// Die Kategorie mit Tab Geld im Modus Zuweisen wählen; liegt `month` nicht im gezeigten Monat, erst dorthin wechseln.
    | CategoryInMonth of categoryId: Guid * month: string
    /// Gelöscht: ohne Ziel (F2).
    | DeletedCategory

/// Eine Ursache: Name, zweite Zeile, Betrag (negativ) und Ziel.
type Cause = { Key: string; Name: string; Meta: string; Amount: Money; Target: CauseTarget }

/// Was unter den Ursachen eines Abschnitts steht: im laufenden Monat bei offener Überziehung „decken“ (F4, nur wenn
/// `coverPlan` es erlaubt), beim Abzug aus dem Vormonat „Zum <Vormonat> ›“.
type SectionAction =
    | CoverAction
    | GoToMonth of month: string * name: string

/// Ein Abschnitt der Erklärung: Titel, Satz, Ursachen und die Aktion darunter.
type Section = { Title: string; Text: string; Causes: Cause list; Action: SectionAction }

/// „1 Buchung“, „2 Buchungen“: in der Ursache „Ohne Kategorie“ und in der Zeile in „Braucht dich“.
let bookingsText (n: int) = if n = 1 then "1 Buchung" else $"{n} Buchungen"

let private categoriesOfMonth (month: BudgetMonth) : BudgetCategory list =
    month.Groups |> List.collect (fun g -> g.Categories)

/// Die Ursachen in dieser Folge: ohne Kategorie, Kategorien der Liste in Listenfolge, gelöschte. Im
/// gezeigten Monat (`own`) kommen die Kategorien der Liste aus `Groups` (nach einem Decken schon mit dem neuen Stand),
/// im Vormonat aus den Teilen, geordnet nach der Folge der Liste des gezeigten Monats.
let causes (month: BudgetMonth) (causeMonth: string) (own: bool) (parts: OverspentParts option) : Cause list =
    let parts = parts |> Option.defaultValue { Uncategorized = eur 0m; UncategorizedCount = 0; Categories = [] }
    let uncategorized =
        if parts.Uncategorized.Amount < 0m then
            [ { Key = "uncategorized"
                Name = "Ohne Kategorie"
                Meta = $"{bookingsText parts.UncategorizedCount} · im Kassenbuch Kategorie setzen"
                Amount = parts.Uncategorized
                Target = UncategorizedInLedger causeMonth } ]
        else
            []
    let listedCause (id: Guid) (name: string) (amount: Money) =
        { Key = string id; Name = name; Meta = "überzogen · Geld hineinlegen"; Amount = amount; Target = CategoryInMonth (id, causeMonth) }
    let listed =
        if own then
            categoriesOfMonth month
            |> List.filter (fun c -> c.Available.Amount < 0m)
            |> List.map (fun c -> listedCause c.Id c.Name c.Available)
        else
            let rank = categoriesOfMonth month |> List.mapi (fun index c -> c.Id, index) |> Map.ofList
            parts.Categories
            |> List.filter (fun c -> c.Place = OverspentListed)
            |> List.sortBy (fun c -> rank |> Map.tryFind c.Id |> Option.defaultValue Int32.MaxValue)
            |> List.map (fun c -> listedCause c.Id c.Name c.Amount)
    let outside place meta target =
        parts.Categories
        |> List.filter (fun c -> c.Place = place)
        |> List.map (fun c -> { Key = string c.Id; Name = c.Name; Meta = meta; Amount = c.Amount; Target = target })
    uncategorized
    @ listed
    @ outside OverspentDeleted "gelöscht" DeletedCategory

/// Die Abschnitte der Erklärung mit dem Wortlaut der Skizze. Im laufenden Monat mit beiden Fällen zwei Abschnitte, zuerst
/// die offene Überziehung, dann der Abzug aus dem Vormonat (F1). Der Satz zur offenen Überziehung nennt den erwarteten
/// Stand des Folgemonats: Zu verteilen heute plus die offene Überziehung (ohne Zuweisungen im Folgemonat). `[]` ohne
/// Überziehung.
let explanation (currentMonth: string) (month: BudgetMonth) : Section list =
    let name offset = shifted offset currentMonth |> Option.bind monthNameOf
    let deductedSection (d: Money) =
        match shifted -1 currentMonth, name -1, name 0 with
        | Some before, Some beforeName, Some current ->
            [ { Title = $"{unsigned d} aus {beforeName} abgezogen"
                Text =
                  $"Im {beforeName} überzogen geblieben und am 1. {current} abgezogen. Setzt du die Buchung dort in eine Kategorie mit Rest oder holst Geld aus einer anderen Kategorie, steigt Zu verteilen um diesen Betrag."
                Causes = causes month before false month.PreviousMonthOverspentParts
                Action = GoToMonth (before, beforeName) } ]
        | _ -> []
    match overspentCase currentMonth month with
    | Some (OpenInCurrent (o, d)) ->
        let opened =
            match name 0, name 1, lastDay currentMonth with
            | Some current, Some next, Some (_, long) ->
                let expected = eur (month.ToBeBudgeted.Amount + o.Amount)
                [ { Title = $"{unsigned o} überzogen im {current}"
                    Text =
                      $"Das fehlt in Kategorien des {genitive current}. Was bis {long} nicht gedeckt ist, geht am 1. {next} von Zu verteilen ab. Stand heute stehen im {next} dann {moneyText expected} zu verteilen."
                    Causes = causes month currentMonth true month.MonthOverspentParts
                    Action = CoverAction } ]
            | _ -> []
        opened @ (d |> Option.map deductedSection |> Option.defaultValue [])
    | Some (DeductedInCurrent d) -> deductedSection d
    | Some (DeductedInNext d) ->
        match name 0, lastDay currentMonth with
        | Some current, Some (_, long) ->
            [ { Title = $"Darin {unsigned d} aus {current}"
                Text =
                  $"Im {current} überzogen und hier schon abgezogen. Bis {long} deckst du es im {current}: Setzt du die Buchung in eine Kategorie mit Rest oder holst Geld aus einer anderen Kategorie, steigt dieser Betrag."
                Causes = causes month currentMonth false month.PreviousMonthOverspentParts
                Action = GoToMonth (currentMonth, current) } ]
        | _ -> []
    | None -> []

// ============================================
// Decken aus Zu verteilen (R3, F4)
// ============================================

/// Der Auftrag zum Decken: je überzogener Kategorie der Liste eine Zeile über ihren Fehlbetrag.
type CoverPlan = { Lines: AssignManyLine list; Total: Money; After: Money }

let private categoriesText (n: int) = if n = 1 then "1 Kategorie" else $"{n} Kategorien"

/// Steht „decken“ da, und mit welchen Zeilen? Nur wenn eine Kategorie der Liste überzogen ist und Zu verteilen die Summe
/// ganz deckt (F4, kein Teildecken). Ausgeblendete und gelöschte deckt er nicht (F2), sie stehen nicht in `Groups`. Ob der
/// Monat der laufende ist, prüft der Aufrufer (nur dort steht `CoverAction`).
let coverPlan (month: BudgetMonth) : CoverPlan option =
    let lines =
        categoriesOfMonth month
        |> List.filter (fun c -> c.Available.Amount < 0m)
        |> List.map (fun c -> { CategoryId = c.Id; Amount = { c.Available with Amount = -c.Available.Amount } })
    let total = lines |> List.sumBy (fun l -> l.Amount.Amount)
    if lines.IsEmpty || month.ToBeBudgeted.Amount < total then
        None
    else
        Some { Lines = lines; Total = eur total; After = eur (month.ToBeBudgeted.Amount - total) }

/// Der Text des Knopfs: „63,00 € aus Zu verteilen decken“.
let coverButtonText (plan: CoverPlan) : string = $"{moneyText plan.Total} aus Zu verteilen decken"

/// Die Zeile unter dem Knopf: „deckt 2 Kategorien, Zu verteilen danach 15,70 €“.
let coverAfterText (plan: CoverPlan) : string =
    $"deckt {categoriesText plan.Lines.Length}, Zu verteilen danach {moneyText plan.After}"

// ============================================
// Lauf und Rückgängig
// ============================================

/// Ein gesendetes Decken und was danach geschah.
type CoverRun = {
    Month: string
    Request: AssignManyRequest
    Report: ApplyReport
    /// Die Antwort auf das Rückgängig.
    Undo: ApplyReport option
}

/// Warum ein Aufruf keinen Bericht brachte: abgelehnt (nichts geschrieben) oder ohne Antwort (unklar).
type CoverFailure =
    | CoverRefused of reason: string
    | CoverLost

/// Der laufende Aufruf; eine Antwort gilt nur dem Aufruf mit ihrer Nummer.
type CoverCall =
    | CoverIdle
    | CoverSending of call: int * request: AssignManyRequest
    | CoverUndoing of call: int

/// Die offene Erklärung: der Monat, für den sie offen ist, und der Stand von „decken“.
type ExplanationState = {
    Month: string
    Call: CoverCall
    Run: CoverRun option
    Failure: CoverFailure option
    /// Ein Tipp auf „decken“ oder sein Rückgängig durfte nicht starten (`Moves.markStartBlocked`): die gelbe Zeile
    /// `Moves.moveBlockedText` steht auf dem Ergebnisplatz, bis zur nächsten Aktion in der Erklärung.
    StartBlocked: bool
}

let openExplanation (month: string) : ExplanationState =
    { Month = month; Call = CoverIdle; Run = None; Failure = None; StartBlocked = false }

let private allWritten (report: ApplyReport) =
    not report.Lines.IsEmpty && report.Lines |> List.forall (fun l -> l.Outcome = Written)

let private writtenSum (report: ApplyReport) : decimal =
    report.Lines
    |> List.filter (fun l -> l.Outcome = Written)
    |> List.sumBy (fun l -> abs (l.NewAssigned.Amount - l.OldAssigned.Amount))

let private writtenCount (report: ApplyReport) =
    report.Lines |> List.filter (fun l -> l.Outcome = Written) |> List.length

/// Rückgängig gibt es für den ganzen Lauf, nur wenn jede Zeile geschrieben ist, und nur einmal (ADR 0104 Punkt 6).
let undoOffered (run: CoverRun) : bool = run.Undo.IsNone && allWritten run.Report

/// Der Auftrag des Rückgängig: dieselben Zeilen nach Zu verteilen, an den Monat des Laufs, mit eigener Befehls-Id.
let undoRequest (commandId: Guid) (run: CoverRun) : string * AssignManyRequest =
    run.Month, { Direction = ToToBeBudgeted; Lines = run.Request.Lines; CommandId = Some commandId }

/// Die Zeile über dem Knopf: grün mit ✓ (rechts „Rückgängig“, wenn angeboten), rot bei Ablehnung, gelb ohne Antwort.
type CoverResult =
    | CoverDone of text: string * undo: bool
    | CoverRefusedLine of text: string
    | CoverUnclear of text: string

/// Die Texte, wenn die Antwort fehlt: beim Decken und bei seinem Rückgängig.
[<Literal>]
let CoverLostText = "Ob gedeckt wurde, ist unklar: keine Antwort vom Server. Der Monat wird neu gelesen."

[<Literal>]
let UndoLostText = "Ob zurückgenommen wurde, ist unklar: keine Antwort vom Server. Der Monat wird neu gelesen."

let private runResult (report: ApplyReport) (undo: bool) : CoverResult =
    let n = report.Lines.Length
    if allWritten report then
        CoverDone ($"{moneyText (eur (writtenSum report))} in {categoriesText n}", undo)
    else
        CoverUnclear $"{writtenCount report} von {n} gedeckt, {moneyText (eur (writtenSum report))}"

let private undoResult (undo: ApplyReport) : CoverResult =
    if allWritten undo then
        CoverDone ($"Zurückgenommen: {moneyText (eur (writtenSum undo))} aus {categoriesText undo.Lines.Length}", false)
    else
        CoverUnclear $"Rückgängig: {writtenCount undo} von {undo.Lines.Length} zurück, {moneyText (eur (writtenSum undo))}"

let private failureResult (refused: string) (lost: string) (failure: CoverFailure) : CoverResult =
    match failure with
    | CoverRefused reason -> CoverRefusedLine $"{refused}: {reason}"
    | CoverLost -> CoverUnclear lost

/// Die Zeile in der Erklärung, `None` vor dem ersten Lauf.
let result (state: ExplanationState) : CoverResult option =
    match state.Run with
    | None -> state.Failure |> Option.map (failureResult "Nicht gedeckt" CoverLostText)
    | Some run ->
        match run.Undo, state.Failure with
        | Some undo, _ -> Some (undoResult undo)
        | None, Some failure -> Some (failureResult "Nicht zurückgenommen" UndoLostText failure)
        | None, None -> Some (runResult run.Report (undoOffered run))

/// Die Nachrichten der Erklärung. Antworten tragen die Nummer ihres Aufrufs.
type Msg =
    | Cover
    | CoverAnswered of call: int * Result<ApplyReport, string>
    | CoverCallLost of call: int
    | UndoCover
    | UndoAnswered of call: int * Result<ApplyReport, string>
    | UndoLost of call: int

/// Startet die Nachricht einen Aufruf? Dann wartet sie auf ruhendes Zuweisen (`Moves.moveGate`).
let startsCall (msg: Msg) : bool =
    match msg with
    | Cover
    | UndoCover -> true
    | CoverAnswered _
    | CoverCallLost _
    | UndoAnswered _
    | UndoLost _ -> false

/// Welchen Aufruf die Nachricht beendet und womit; ohne Ergebnis brach er ab.
let answeredCall (msg: Msg) : (int * Result<ApplyReport, string> option) option =
    match msg with
    | CoverAnswered (call, result)
    | UndoAnswered (call, result) -> Some (call, Some result)
    | CoverCallLost call
    | UndoLost call -> Some (call, None)
    | Cover
    | UndoCover -> None

/// Was die Seite nach `update` tun soll.
type Effect =
    | SendCover of call: int * month: string * AssignManyRequest
    | SendUndo of call: int * CoverRun
    /// Etwas ist geschrieben oder kann es sein: der Monat wird still neu gelesen.
    | Reread
    /// Die Antwort kam, als die Erklärung zu war: sie steht als Meldung am nächsten Platz, ohne Rückgängig.
    | LineAfterClose of CoverResult

let private written (result: Result<ApplyReport, string>) =
    match result with
    | Ok report when report.Lines |> List.exists (fun l -> l.Outcome = Written) -> [ Reread ]
    | _ -> []

/// Was eine Antwort ohne offene Erklärung meldet.
let private closedLine (msg: Msg) : Effect list =
    let line =
        match msg with
        | CoverAnswered (_, Ok report) -> Some (runResult report false)
        | CoverAnswered (_, Error reason) -> Some (CoverRefusedLine $"Nicht gedeckt: {reason}")
        | CoverCallLost _ -> Some (CoverUnclear CoverLostText)
        | UndoAnswered (_, Ok report) -> Some (undoResult report)
        | UndoAnswered (_, Error reason) -> Some (CoverRefusedLine $"Nicht zurückgenommen: {reason}")
        | UndoLost _ -> Some (CoverUnclear UndoLostText)
        | Cover
        | UndoCover -> None
    let stale =
        match msg with
        | CoverAnswered (_, answer)
        | UndoAnswered (_, answer) -> written answer
        | CoverCallLost _
        | UndoLost _ -> [ Reread ]
        | Cover
        | UndoCover -> []
    stale @ (line |> Option.map LineAfterClose |> Option.toList)

/// Ein Schritt. `month` ist der Monat, aus dem „decken“ rechnen darf (`Month.explanationCoverMonth`: neu gelesen, kein
/// Aufruf läuft); ohne ihn oder in einem anderen Monat wirken nur Antworten und Rückgängig. `nextCall` ist die Nummer
/// für den nächsten Aufruf. `None` heißt: die Erklärung ist zu.
let update
    (month: BudgetMonth option)
    (nextCall: int)
    (msg: Msg)
    (state: ExplanationState option)
    : ExplanationState option * Effect list =
    match state with
    | None -> None, closedLine msg
    | Some state ->
        // Die gelbe Zeile eines gesperrten Starts endet mit der nächsten Aktion, nicht mit einer Antwort (§7.13).
        let state = if startsCall msg then { state with StartBlocked = false } else state
        let idle next = Some { next with Call = CoverIdle }
        match msg, state.Call, state.Run with
        | Cover, CoverIdle, _ ->
            match month |> Option.filter (fun m -> m.Month = state.Month) |> Option.bind coverPlan with
            | Some plan ->
                let request = { Direction = FromToBeBudgeted; Lines = plan.Lines; CommandId = None }
                Some { state with Call = CoverSending (nextCall, request); Failure = None; Run = None },
                [ SendCover (nextCall, state.Month, request) ]
            | None -> Some state, []
        | CoverAnswered (call, Ok report), CoverSending (c, request), _ when c = call ->
            idle { state with Run = Some { Month = state.Month; Request = request; Report = report; Undo = None } }, written (Ok report)
        | CoverAnswered (call, Error reason), CoverSending (c, _), _ when c = call ->
            idle { state with Failure = Some (CoverRefused reason) }, []
        | CoverCallLost call, CoverSending (c, _), _ when c = call -> idle { state with Failure = Some CoverLost }, [ Reread ]
        // Rückgängig nur, solange die Zeile es anbietet (`result`): nach einer Ablehnung oder einem Abbruch des
        // Rückgängig steht es nicht mehr da, ein zweites könnte doppelt zurücknehmen (Review-Fund budgeting-hv4t8).
        | UndoCover, CoverIdle, Some run when undoOffered run && state.Failure.IsNone ->
            Some { state with Call = CoverUndoing nextCall; Failure = None }, [ SendUndo (nextCall, run) ]
        | UndoAnswered (call, Ok report), CoverUndoing c, Some run when c = call ->
            idle { state with Run = Some { run with Undo = Some report } }, written (Ok report)
        | UndoAnswered (call, Error reason), CoverUndoing c, Some _ when c = call ->
            idle { state with Failure = Some (CoverRefused reason) }, []
        | UndoLost call, CoverUndoing c, Some _ when c = call -> idle { state with Failure = Some CoverLost }, [ Reread ]
        | (CoverAnswered _ | CoverCallLost _ | UndoAnswered _ | UndoLost _), _, _ -> Some state, closedLine msg
        | _ -> Some state, []
