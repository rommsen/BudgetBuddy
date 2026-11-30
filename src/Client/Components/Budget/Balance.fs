/// Das Sheet „Minus ausgleichen“ (budgeting-q8m4z, ADR 0104): Geld aus mehreren Kategorien nach Zu verteilen
/// zurücknehmen, ein Auftrag `assignMany` für alle Zeilen, Rückgängig für den ganzen Lauf. Alles hier ist rein: `update`
/// liefert den neuen Stand und die Wirkungen (`BalanceEffect`), die Budget-Seite macht daraus Aufrufe. So läuft jede
/// Reihenfolge von Nachrichten unter .NET durch.
module Components.Budget.Balance

open System
open Shared.Domain
open Shared.Budgeting
open Client.DesignSystem

// ============================================
// Zeilen
// ============================================

/// Eine Kategorie im Sheet: Verfügbar über 0, nicht deaktiviert.
type BalanceRow = {
    CategoryId: Guid
    Name: string
    GroupName: string
    Available: Money
}

type BalanceGroup = { Name: string; Rows: BalanceRow list }

/// Was das Sheet zeigt: oben „Zuletzt verwendet“, darunter die Gruppen in YNABs Reihenfolge.
type BalanceRows = { Recent: BalanceRow list; Groups: BalanceGroup list }

/// Die Kategorien, aus denen sich Geld zurücknehmen lässt, in der Reihenfolge des Monats: jede, die der Picker der
/// Gegenseite anbietet, ohne deaktivierte, mit Verfügbar über 0.
let candidates (month: BudgetMonth) : BalanceRow list =
    month.Groups
    |> List.collect (fun g ->
        g.Categories
        |> List.filter (fun c -> not (isDeactivated c) && c.Available.Amount > 0m)
        |> List.map (fun c -> { CategoryId = c.Id; Name = c.Name; GroupName = g.Name; Available = c.Available }))

let private matchesRow (search: string) (row: BalanceRow) : bool =
    CategoryPicker.matchesText search row.Name || CategoryPicker.matchesText search row.GroupName

/// Die Zeilen des Sheets. „Zuletzt verwendet“ kommt aus derselben Quelle und Grenze wie der Picker
/// (`getRecentMoveCategories`, `CategoryPicker.maxRecent`), nur Kategorien der Liste, in den Gruppen dann nicht noch
/// einmal. Während einer Suche entfällt der Abschnitt, Treffer stehen in ihren Gruppen (`CategoryPicker.matchesText`).
/// Leere Gruppen fallen weg.
let balanceRows (all: BalanceRow list) (recent: Guid list) (search: string) : BalanceRows =
    let recentRows =
        if CategoryPicker.isSearching search then
            []
        else
            recent
            |> List.distinct
            |> List.choose (fun id -> all |> List.tryFind (fun r -> r.CategoryId = id))
            |> List.truncate CategoryPicker.maxRecent
    let recentIds = recentRows |> List.map (fun r -> r.CategoryId) |> Set.ofList
    let groups =
        all
        |> List.filter (fun r -> not (recentIds.Contains r.CategoryId) && matchesRow search r)
        |> List.groupBy (fun r -> r.GroupName)
        |> List.map (fun (name, rows) -> { Name = name; Rows = rows })
    { Recent = recentRows; Groups = groups }

/// Die Zeilen in der Reihenfolge des Sheets ohne Suche: erst „Zuletzt verwendet“, dann die Gruppen. So stehen die
/// Zeilen des Auftrags und der Sprung mit „Weiter“.
let rowOrder (all: BalanceRow list) (recent: Guid list) : BalanceRow list =
    let rows = balanceRows all recent ""
    rows.Recent @ (rows.Groups |> List.collect (fun g -> g.Rows))

// ============================================
// Felder
// ============================================

/// Was in einem Feld steht: nichts, ein Betrag ohne Vorzeichen oder etwas, das kein Betrag ist.
type FieldValue =
    | EmptyField
    | FieldAmount of decimal
    | InvalidField

/// Liest ein Feld. Gerechnet wird wie im Feld Zugewiesen (`AmountMath.evaluateAmount`); ein Ergebnis unter 0 ist
/// ungültig, das Feld trägt kein Vorzeichen.
let parseField (text: string) : FieldValue =
    if String.IsNullOrWhiteSpace text then
        EmptyField
    else
        match AmountMath.evaluateAmount 0m text with
        | Some value when value >= 0m -> FieldAmount value
        | _ -> InvalidField

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

let moneyText (m: Money) = Money.formatAmountText false true m.Amount m.Currency

/// Der Fehler am Feld: keine gültige Rechnung oder mehr als Verfügbar („Höchstens <Verfügbar>“).
let fieldError (row: BalanceRow) (text: string) : string option =
    match parseField text with
    | InvalidField -> Some AmountMath.InvalidCalculationText
    | FieldAmount value when value > row.Available.Amount -> Some $"Höchstens {moneyText row.Available}"
    | _ -> None

/// Der gültige Betrag eines Felds, 0 bei leerem oder ungültigem.
let fieldAmount (text: string) : decimal =
    match parseField text with
    | FieldAmount value -> value
    | _ -> 0m

let private textOf (texts: Map<Guid, string>) (id: Guid) =
    texts |> Map.tryFind id |> Option.defaultValue ""

/// Die Summe der gültigen Beträge über alle Zeilen, auch die, die eine Suche gerade ausblendet.
let total (all: BalanceRow list) (texts: Map<Guid, string>) : decimal =
    all |> List.sumBy (fun r -> fieldAmount (textOf texts r.CategoryId))

/// Steht an irgendeinem Feld ein Fehler?
let anyFieldError (all: BalanceRow list) (texts: Map<Guid, string>) : bool =
    all |> List.exists (fun r -> (fieldError r (textOf texts r.CategoryId)).IsSome)

/// Verfügbar nach dem Zurücknehmen, nur bei einem gültigen Betrag über 0 ohne Fehler am Feld.
let availableAfter (row: BalanceRow) (text: string) : Money option =
    match parseField text, fieldError row text with
    | FieldAmount value, None when value > 0m -> Some { row.Available with Amount = row.Available.Amount - value }
    | _ -> None

/// Die zweite Zeile einer Zeile: mit gültigem Betrag über 0 „Verfügbar <vorher> · danach <vorher − Betrag>“.
let availableLine (row: BalanceRow) (text: string) : string =
    let before = $"Verfügbar {moneyText row.Available}"
    match availableAfter row text with
    | Some after -> $"{before} · danach {moneyText after}"
    | None -> before

// ============================================
// Lauf, Rückgängig und Erneut senden
// ============================================

/// Ein gesendeter Lauf und was danach geschah.
type BalanceRun = {
    Month: string
    /// Zu verteilen, als der Lauf gesendet wurde.
    ToBeBudgetedBefore: Money
    Request: AssignManyRequest
    Report: ApplyReport
    /// „Erneut senden“ lief: danach gibt es kein Rückgängig mehr.
    Retried: bool
    /// Die Antwort auf das Rückgängig.
    Undo: ApplyReport option
    /// Rückgängig oder Erneut senden scheiterte: der Grund.
    FollowUpError: string option
}

/// Der laufende Aufruf. Solange er läuft, ist der Knopf gesperrt (Doppeltipp).
type BalanceCall =
    | BalanceIdle
    | BalanceSending of before: Money * request: AssignManyRequest
    | BalanceRetrying of applicationId: string
    | BalanceUndoing

type BalanceSheet = {
    /// Der Monat des Sheets ("YYYY-MM-01"). Eine Antwort zu einem anderen Monat wird verworfen.
    Month: string
    Texts: Map<Guid, string>
    Search: string
    /// Die Zeile, deren Feld zuletzt den Fokus hatte: unter ihr stehen am Handy die Schritt-Knöpfe.
    ActiveRow: Guid option
    Call: BalanceCall
    Run: BalanceRun option
    /// Der Server lehnte den ganzen Lauf ab: „Nicht zurückgenommen: <Grund>“, die Felder bleiben.
    Refusal: string option
    /// Die Zeilen beim Senden. Bis zur nächsten Eingabe zeigt das Sheet sie, auch wenn der Monat neu gelesen ist.
    Frozen: BalanceRow list option
}

let openSheet (month: string) : BalanceSheet =
    { Month = month
      Texts = Map.empty
      Search = ""
      ActiveRow = None
      Call = BalanceIdle
      Run = None
      Refusal = None
      Frozen = None }

/// Die Zeilen, die das Sheet gerade zeigt: beim Senden und nach dem Lauf die festgehaltenen, sonst die des Monats.
let shownCandidates (month: BudgetMonth) (sheet: BalanceSheet) : BalanceRow list =
    sheet.Frozen |> Option.defaultWith (fun () -> candidates month)

/// Bietet der Lauf „Rückgängig“ an? Nur wenn jede Zeile des Berichts geschrieben ist, nicht nach „Erneut senden“ und
/// nur einmal.
let undoOffered (run: BalanceRun) : bool =
    not run.Retried
    && run.Undo.IsNone
    && run.FollowUpError.IsNone
    && not run.Report.Lines.IsEmpty
    && run.Report.Lines |> List.forall (fun l -> l.Outcome = Written)

/// Der Auftrag des Rückgängig: dieselben Zeilen und Beträge in die Gegenrichtung, an den Monat des Laufs, mit der
/// Befehls-Id dieser Absicht.
let undoRequest (commandId: Guid) (run: BalanceRun) : string * AssignManyRequest =
    let flipped =
        match run.Request.Direction with
        | ToToBeBudgeted -> FromToBeBudgeted
        | FromToBeBudgeted -> ToToBeBudgeted
    run.Month, { Direction = flipped; Lines = run.Request.Lines; CommandId = Some commandId }

/// Was eine geschriebene Zeile nach Zu verteilen brachte (beim Rückgängig negativ).
let private writtenSum (report: ApplyReport) : decimal =
    report.Lines
    |> List.filter (fun l -> l.Outcome = Written)
    |> List.sumBy (fun l -> l.OldAssigned.Amount - l.NewAssigned.Amount)

let private hasWritten (report: ApplyReport) =
    report.Lines |> List.exists (fun l -> l.Outcome = Written)

// ============================================
// Status oben
// ============================================

type StatusTone =
    | StatusOpen
    | StatusCovered
    | StatusNeutral

type BalanceStatus = { Label: string; Amount: Money; Tone: StatusTone }

/// Der Status oben während der Eingabe: „Noch offen“ rot, solange die Summe unter dem Minus liegt, „Gedeckt, danach zu
/// verteilen“ grün bei genau gedeckt, „Danach zu verteilen“ neutral, wenn die Summe das Minus übersteigt.
let editingStatus (toBeBudgeted: Money) (sum: decimal) : BalanceStatus =
    let after = toBeBudgeted.Amount + sum
    if after < 0m then { Label = "Noch offen"; Amount = eur after; Tone = StatusOpen }
    elif after = 0m then { Label = "Gedeckt, danach zu verteilen"; Amount = eur 0m; Tone = StatusCovered }
    else { Label = "Danach zu verteilen"; Amount = eur after; Tone = StatusNeutral }

/// Der Status nach dem Lauf: Zu verteilen vorher plus die geschriebenen Zeilen (und ein geschriebenes Rückgängig).
/// Bleibt es unter 0 (Teilfehler), steht wieder „Noch offen“, sonst „Zu verteilen jetzt“.
let runStatus (run: BalanceRun) : BalanceStatus =
    let undone = run.Undo |> Option.map writtenSum |> Option.defaultValue 0m
    let now = run.ToBeBudgetedBefore.Amount + writtenSum run.Report + undone
    if now < 0m then { Label = "Noch offen"; Amount = eur now; Tone = StatusOpen }
    else { Label = "Zu verteilen jetzt"; Amount = eur now; Tone = StatusNeutral }

let status (month: BudgetMonth) (sheet: BalanceSheet) : BalanceStatus =
    match sheet.Run with
    | Some run -> runStatus run
    | None -> editingStatus month.ToBeBudgeted (total (shownCandidates month sheet) sheet.Texts)

// ============================================
// Knopf unten
// ============================================

type SubmitButton = { Label: string; Enabled: bool; Finish: bool }

/// Der Knopf unten: „<Summe> zurücknehmen“, „Zurücknehmen“ bei Summe 0. Gesperrt bei Summe 0, bei einem Fehler am
/// Feld und während eines Aufrufs. Nach dem Lauf heißt er „Fertig“ und schließt.
let submitButton (month: BudgetMonth) (sheet: BalanceSheet) : SubmitButton =
    match sheet.Run with
    | Some _ -> { Label = "Fertig"; Enabled = sheet.Call = BalanceIdle; Finish = true }
    | None ->
        let all = shownCandidates month sheet
        let sum = total all sheet.Texts
        { Label = (if sum > 0m then $"{moneyText (eur sum)} zurücknehmen" else "Zurücknehmen")
          Enabled = sum > 0m && not (anyFieldError all sheet.Texts) && sheet.Call = BalanceIdle
          Finish = false }

/// Der Hinweis über dem gesperrten Knopf, solange ein Feld einen Fehler hat (Skizze `Pc.dc.html`).
let submitHint (month: BudgetMonth) (sheet: BalanceSheet) : string option =
    if sheet.Run.IsNone && anyFieldError (shownCandidates month sheet) sheet.Texts then
        Some "Fehler am Feld sperrt den Knopf, bis der Betrag passt."
    else
        None

/// „Rest“: der kleinere Wert aus dem offenen Minus ohne diese Zeile und dem Verfügbar der Zeile. Ist nichts offen,
/// leert es das Feld.
let restText (toBeBudgeted: Money) (all: BalanceRow list) (texts: Map<Guid, string>) (row: BalanceRow) : string =
    let others = total all (texts |> Map.remove row.CategoryId)
    let openAmount = -(toBeBudgeted.Amount + others)
    if openAmount <= 0m then "" else AmountMath.formatSignedAmount (min openAmount row.Available.Amount)

/// Ein Schritt der Reihe −50 bis +50: ändert nur dieses Feld und geht nicht unter 0. Ein ungültiges Feld gilt als 0.
let steppedText (text: string) (delta: decimal) : string =
    let next = max 0m (fieldAmount text + delta)
    if next = 0m then "" else AmountMath.formatSignedAmount next

// ============================================
// Ergebnis über dem Knopf (R3)
// ============================================

type BalanceResult =
    /// Grün mit ✓, rechts „Rückgängig“, wenn angeboten.
    | ResultDone of text: string * undo: bool
    /// Grüne Kopfzeile, darunter je gescheiterte Zeile „<Kategorie>: <Grund>“ und einmal „Erneut senden“.
    | ResultPartial of head: string * failures: (string * string) list * retry: string option
    /// Rot, ohne Aktion.
    | ResultRefused of text: string

let private categoriesText (n: int) = if n = 1 then "1 Kategorie" else $"{n} Kategorien"

let private failureReason (outcome: LineOutcome) : string option =
    match outcome with
    | Written -> None
    | Failed reason -> Some reason
    | ChangedInYnab -> Some "in YNAB geändert"
    | WithdrawnInBb -> Some "in BB zurückgezogen"

let private partial (head: string) (report: ApplyReport) (note: string option) : BalanceResult =
    let failures =
        (report.Lines |> List.choose (fun l -> failureReason l.Outcome |> Option.map (fun r -> l.CategoryName, r)))
        @ (note |> Option.map (fun n -> "Erneut senden", n) |> Option.toList)
    let retry =
        if report.Lines |> List.exists (fun l -> match l.Outcome with Failed _ -> true | _ -> false) then
            Some report.ApplicationId
        else
            None
    ResultPartial (head, failures, retry)

let private allWritten (report: ApplyReport) =
    not report.Lines.IsEmpty && report.Lines |> List.forall (fun l -> l.Outcome = Written)

/// Die Zeile über dem Knopf.
let result (sheet: BalanceSheet) : BalanceResult option =
    match sheet.Run with
    | None -> sheet.Refusal |> Option.map (fun reason -> ResultRefused $"Nicht zurückgenommen: {reason}")
    | Some run ->
        let n = run.Report.Lines.Length
        match run.Undo with
        | Some undo when allWritten undo ->
            Some (ResultDone ($"Rückgängig: {moneyText (eur -(writtenSum undo))} zurück in {categoriesText undo.Lines.Length}", false))
        | Some undo ->
            let k = undo.Lines |> List.filter (fun l -> l.Outcome = Written) |> List.length
            Some (partial $"Rückgängig: {k} von {undo.Lines.Length} zurück, {moneyText (eur -(writtenSum undo))}" undo run.FollowUpError)
        | None when run.FollowUpError.IsSome && allWritten run.Report ->
            Some (ResultRefused $"Nicht zurückgeholt: {run.FollowUpError.Value}")
        | None when allWritten run.Report ->
            Some (ResultDone ($"{moneyText (eur (writtenSum run.Report))} aus {categoriesText n} zurückgenommen", undoOffered run))
        | None ->
            let k = run.Report.Lines |> List.filter (fun l -> l.Outcome = Written) |> List.length
            Some (partial $"{k} von {n} zurückgenommen, {moneyText (eur (writtenSum run.Report))}" run.Report run.FollowUpError)

// ============================================
// Nachrichten
// ============================================

type Msg =
    | TextChanged of categoryId: Guid * text: string
    | FieldFocused of categoryId: Guid
    /// Ein Schritt am Handy für die Zeile mit dem zuletzt fokussierten Feld.
    | Stepped of delta: decimal
    | FillRest of categoryId: Guid
    | SearchChanged of string
    /// Der Knopf unten: senden oder, nach dem Lauf, „Fertig“.
    | Submit
    | Answered of month: string * Result<ApplyReport, string>
    /// Der Aufruf brach ab: ob zurückgenommen wurde, ist unbekannt.
    | CallLost of month: string * message: string
    | RetryFailedLines
    | Retried of month: string * Result<ApplyReport, string>
    | UndoRun
    | UndoAnswered of month: string * Result<ApplyReport, string>
    | UndoLost of month: string * message: string
    | Close

/// Was die Budget-Seite nach `update` tun soll.
type BalanceEffect =
    /// `assignMany` an den Monat; die Befehls-Id setzt der Aufruf (`Retry.command`).
    | SendRun of month: string * AssignManyRequest
    /// Das Rückgängig dieses Laufs; den Auftrag baut der Aufruf mit seiner Befehls-Id (`undoRequest`).
    | SendUndo of BalanceRun
    | SendRetry of applicationId: string
    /// Eine Zeile ist geschrieben: der Monat ist veraltet und wird still neu gelesen.
    | MonthStale

/// Was `update` braucht: den geladenen Monat und „Zuletzt verwendet“.
type BalanceContext = { Month: BudgetMonth; Recent: Guid list }

let private written (result: Result<ApplyReport, string>) =
    match result with
    | Ok report when hasWritten report -> [ MonthStale ]
    | _ -> []

/// Eine neue Eingabe nach dem Lauf beginnt von vorn: das Angebot endet, geschriebene Zeilen sind leer, die Zeilen
/// kommen wieder aus dem Monat.
let private editing (sheet: BalanceSheet) : BalanceSheet =
    match sheet.Run with
    | Some run ->
        let done' =
            [ yield! run.Report.Lines |> List.filter (fun l -> l.Outcome = Written) |> List.map (fun l -> l.CategoryId)
              match run.Undo with
              | Some _ -> yield! run.Request.Lines |> List.map (fun l -> l.CategoryId)
              | None -> () ]
        { sheet with
            Run = None
            Frozen = None
            Texts = done' |> List.fold (fun texts id -> Map.remove id texts) sheet.Texts }
    | None -> { sheet with Refusal = None }

let private setText (id: Guid) (text: string) (sheet: BalanceSheet) =
    { sheet with Texts = (if text = "" then Map.remove id sheet.Texts else Map.add id text sheet.Texts) }

/// Der Auftrag aus den Feldern, Zeilen in der Reihenfolge des Sheets.
let runRequest (ctx: BalanceContext) (sheet: BalanceSheet) : AssignManyRequest =
    { Direction = ToToBeBudgeted
      Lines =
        rowOrder (candidates ctx.Month) ctx.Recent
        |> List.choose (fun r ->
            match parseField (textOf sheet.Texts r.CategoryId) with
            | FieldAmount value when value > 0m -> Some { CategoryId = r.CategoryId; Amount = eur value }
            | _ -> None)
      CommandId = None }

/// Ein Schritt im Sheet. `None`: das Sheet ist zu. Antworten auf einen Aufruf gelten nur dem Monat und dem Aufruf, zu
/// dem sie gehören; eine Antwort an ein geschlossenes oder anderes Sheet wird verworfen, liest aber den Monat neu,
/// wenn sie etwas geschrieben hat.
let update (ctx: BalanceContext) (msg: Msg) (sheet: BalanceSheet option) : BalanceSheet option * BalanceEffect list =
    match sheet with
    | None ->
        match msg with
        | Answered (_, result)
        | Retried (_, result)
        | UndoAnswered (_, result) -> None, written result
        | CallLost _
        | UndoLost _ -> None, [ MonthStale ]
        | _ -> None, []
    | Some sheet ->
        let idle = sheet.Call = BalanceIdle
        let mine month = month = sheet.Month
        match msg with
        | Close -> None, []
        | TextChanged (id, text) when idle -> Some (setText id text (editing sheet)), []
        | FieldFocused id -> Some { sheet with ActiveRow = Some id }, []
        | Stepped delta when idle ->
            match sheet.ActiveRow with
            | Some id ->
                let next = editing sheet
                Some (setText id (steppedText (textOf next.Texts id) delta) next), []
            | None -> Some sheet, []
        | FillRest id when idle ->
            let next = editing sheet
            match candidates ctx.Month |> List.tryFind (fun r -> r.CategoryId = id) with
            | Some row -> Some (setText id (restText ctx.Month.ToBeBudgeted (candidates ctx.Month) next.Texts row) next), []
            | None -> Some next, []
        | SearchChanged search -> Some { sheet with Search = search }, []
        | Submit when idle ->
            match sheet.Run with
            | Some _ -> None, []
            | None ->
                if (submitButton ctx.Month sheet).Enabled then
                    let request = runRequest ctx sheet
                    Some
                        { sheet with
                            Call = BalanceSending (ctx.Month.ToBeBudgeted, request)
                            Refusal = None
                            Frozen = Some (candidates ctx.Month) },
                    [ SendRun (sheet.Month, request) ]
                else
                    Some sheet, []
        | Answered (month, result) when mine month ->
            match sheet.Call, result with
            | BalanceSending (before, request), Ok report ->
                let run =
                    { Month = sheet.Month
                      ToBeBudgetedBefore = before
                      Request = request
                      Report = report
                      Retried = false
                      Undo = None
                      FollowUpError = None }
                Some { sheet with Call = BalanceIdle; Run = Some run }, written result
            | BalanceSending _, Error reason ->
                Some { sheet with Call = BalanceIdle; Refusal = Some reason; Frozen = None }, []
            | _ -> Some sheet, written result
        | CallLost (month, message) when mine month && (match sheet.Call with BalanceSending _ -> true | _ -> false) ->
            Some
                { sheet with
                    Call = BalanceIdle
                    Refusal = Some $"Ob zurückgenommen wurde, ist unklar: {message}. Der Stand wird gleich neu gelesen."
                    Frozen = None },
            [ MonthStale ]
        | RetryFailedLines when idle ->
            match sheet.Run, (result sheet) with
            | Some run, Some (ResultPartial (_, _, Some applicationId)) ->
                Some { sheet with Call = BalanceRetrying applicationId; Run = Some { run with FollowUpError = None } },
                [ SendRetry applicationId ]
            | _ -> Some sheet, []
        | Retried (month, answer) when mine month ->
            match sheet.Call, sheet.Run, answer with
            | BalanceRetrying applicationId, Some run, Ok report ->
                let run' =
                    if run.Undo |> Option.exists (fun u -> u.ApplicationId = applicationId) then
                        { run with Undo = Some report; Retried = true }
                    else
                        { run with Report = report; Retried = true }
                Some { sheet with Call = BalanceIdle; Run = Some run' }, written answer
            | BalanceRetrying _, Some run, Error reason ->
                Some { sheet with Call = BalanceIdle; Run = Some { run with FollowUpError = Some reason } }, []
            | _ -> Some sheet, written answer
        | UndoRun when idle ->
            match sheet.Run with
            | Some run when undoOffered run -> Some { sheet with Call = BalanceUndoing }, [ SendUndo run ]
            | _ -> Some sheet, []
        | UndoAnswered (month, answer) when mine month ->
            match sheet.Call, sheet.Run, answer with
            | BalanceUndoing, Some run, Ok report -> Some { sheet with Call = BalanceIdle; Run = Some { run with Undo = Some report } }, written answer
            | BalanceUndoing, Some run, Error reason ->
                Some { sheet with Call = BalanceIdle; Run = Some { run with FollowUpError = Some reason } }, []
            | _ -> Some sheet, written answer
        | UndoLost (month, message) when mine month && sheet.Call = BalanceUndoing ->
            let run = sheet.Run |> Option.map (fun r -> { r with FollowUpError = Some $"Ob zurückgeholt wurde, ist unklar: {message}" })
            Some { sheet with Call = BalanceIdle; Run = run }, [ MonthStale ]
        // Antworten zu einem anderen Monat oder Aufruf: verworfen, ein geschriebener Bericht liest den Monat trotzdem neu.
        | Answered (_, answer)
        | Retried (_, answer)
        | UndoAnswered (_, answer) -> Some sheet, written answer
        | CallLost _
        | UndoLost _ -> Some sheet, [ MonthStale ]
        // Während eines Aufrufs ändert eine Eingabe nichts.
        | TextChanged _
        | Stepped _
        | FillRest _
        | Submit
        | RetryFailedLines
        | UndoRun -> Some sheet, []
