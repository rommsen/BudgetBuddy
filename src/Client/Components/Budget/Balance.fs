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

/// Warum ein Aufruf keinen Bericht brachte: der Server lehnte ab (nichts geschrieben) oder der Aufruf brach ab (ob
/// geschrieben wurde, ist unklar, der Monat wird neu gelesen).
type CallFailure =
    | CallRefused of reason: string
    | CallBroken of message: string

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
    /// Rückgängig oder Erneut senden brachte keinen Bericht.
    FollowUp: CallFailure option
}

/// Der laufende Aufruf. Solange er läuft, ist der Knopf gesperrt (Doppeltipp). `call` ist die Nummer des Aufrufs auf
/// der Seite (`BalanceContext.NextCall`): eine Antwort gilt nur dem Aufruf mit ihrer Nummer, auch wenn das Sheet
/// inzwischen zu und im selben Monat wieder offen ist.
type BalanceCall =
    | BalanceIdle
    | BalanceSending of call: int * before: Money * request: AssignManyRequest
    | BalanceRetrying of call: int * applicationId: string
    | BalanceUndoing of call: int

type BalanceSheet = {
    /// Der Monat des Sheets ("YYYY-MM-01"), an ihn geht der Auftrag.
    Month: string
    Texts: Map<Guid, string>
    Search: string
    /// Die Zeile, deren Feld zuletzt den Fokus hatte: unter ihr stehen am Handy die Schritt-Knöpfe.
    ActiveRow: Guid option
    Call: BalanceCall
    Run: BalanceRun option
    /// Der Lauf brachte keinen Bericht: abgelehnt oder abgebrochen. Die Felder bleiben.
    Failure: CallFailure option
    /// Die Zeilen beim Senden. Bis zur nächsten Eingabe zeigt das Sheet sie, auch wenn der Monat neu gelesen ist.
    Frozen: BalanceRow list option
    /// Ein Tipp auf Zurücknehmen, „Erneut senden“ oder Rückgängig durfte nicht starten (`Moves.markStartBlocked`): die gelbe
    /// Zeile `Moves.moveBlockedText` steht auf dem Ergebnisplatz, bis zur nächsten Aktion im Sheet.
    StartBlocked: bool
}

let openSheet (month: string) : BalanceSheet =
    { Month = month
      Texts = Map.empty
      Search = ""
      ActiveRow = None
      Call = BalanceIdle
      Run = None
      Failure = None
      Frozen = None
      StartBlocked = false }

/// Die Zeilen, die das Sheet gerade zeigt: beim Senden und nach dem Lauf die festgehaltenen, sonst die des Monats.
let shownCandidates (month: BudgetMonth) (sheet: BalanceSheet) : BalanceRow list =
    sheet.Frozen |> Option.defaultWith (fun () -> candidates month)

/// Bietet der Lauf „Rückgängig“ an? Nur wenn jede Zeile des Berichts geschrieben ist, nicht nach „Erneut senden“ und
/// nur einmal.
let undoOffered (run: BalanceRun) : bool =
    not run.Retried
    && run.Undo.IsNone
    && run.FollowUp.IsNone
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

/// Felder, „Rest“ und Schritte sind gesperrt, solange ein Aufruf läuft: `update` verwirft dann jede Eingabe, die Felder
/// stehen schreibgeschützt (Fokus und Tastatur bleiben), statt Getipptes still zu verlieren.
let inputsLocked (sheet: BalanceSheet) : bool = sheet.Call <> BalanceIdle

/// Der Name des Knopfs Zu verteilen im Minus im Kopf der Budget-Seite: mit dem Betrag, den der Knopf zeigt.
let toBeBudgetedButtonLabel (toBeBudgeted: Money) : string = $"Zu verteilen {moneyText toBeBudgeted}, ausgleichen"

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
    /// Grüne Kopfzeile, darunter je gescheiterte Zeile „<Kategorie>: <Grund>“ und einmal „Erneut senden“. Brachte
    /// „Erneut senden“ keinen Bericht, steht das als eigene Zeile darunter (`ResultRefused` oder `ResultUnclear`).
    | ResultPartial of head: string * failures: (string * string) list * retry: string option * followUp: BalanceResult option
    /// Rot, ohne Aktion: abgelehnt, nichts geschrieben.
    | ResultRefused of text: string
    /// Gelb, ohne Aktion: der Aufruf brach ab, ob geschrieben wurde, ist unklar. Der Monat wird neu gelesen.
    | ResultUnclear of text: string

let private categoriesText (n: int) = if n = 1 then "1 Kategorie" else $"{n} Kategorien"

let private failureReason (outcome: LineOutcome) : string option =
    match outcome with
    | Written -> None
    | Failed reason -> Some reason
    | ChangedInYnab -> Some "in YNAB geändert"
    | WithdrawnInBb -> Some "in BB zurückgezogen"

/// Ein Aufruf ohne Bericht als Zeile: `refused` ist der Anfang bei einer Ablehnung, `unclear` das Verb im Satz
/// „Unklar, ob <unclear> wurde“ bei einem Abbruch.
let private failureLine (refused: string) (unclear: string) (failure: CallFailure) : BalanceResult =
    match failure with
    | CallRefused reason -> ResultRefused $"{refused}: {reason}"
    | CallBroken message -> ResultUnclear $"Unklar, ob {unclear} wurde: {message}. Der Stand wird neu gelesen."

let private partial (head: string) (report: ApplyReport) (followUp: CallFailure option) : BalanceResult =
    let failures =
        report.Lines |> List.choose (fun l -> failureReason l.Outcome |> Option.map (fun r -> l.CategoryName, r))
    let retry =
        if report.Lines |> List.exists (fun l -> match l.Outcome with Failed _ -> true | _ -> false) then
            Some report.ApplicationId
        else
            None
    ResultPartial (head, failures, retry, followUp |> Option.map (failureLine "Nicht gesendet" "erneut gesendet"))

let private allWritten (report: ApplyReport) =
    not report.Lines.IsEmpty && report.Lines |> List.forall (fun l -> l.Outcome = Written)

let private writtenCount (report: ApplyReport) =
    report.Lines |> List.filter (fun l -> l.Outcome = Written) |> List.length

/// Das Ergebnis eines Laufs nach Zu verteilen, allein aus seinem Bericht.
let private runResult (report: ApplyReport) (undo: bool) (followUp: CallFailure option) : BalanceResult =
    let n = report.Lines.Length
    if allWritten report then
        ResultDone ($"{moneyText (eur (writtenSum report))} aus {categoriesText n} zurückgenommen", undo)
    else
        partial $"{writtenCount report} von {n} zurückgenommen, {moneyText (eur (writtenSum report))}" report followUp

/// Das Ergebnis eines Rückgängig, allein aus seinem Bericht.
let private undoResult (undo: ApplyReport) (followUp: CallFailure option) : BalanceResult =
    if allWritten undo then
        ResultDone ($"Rückgängig: {moneyText (eur -(writtenSum undo))} zurück in {categoriesText undo.Lines.Length}", false)
    else
        partial $"Rückgängig: {writtenCount undo} von {undo.Lines.Length} zurück, {moneyText (eur -(writtenSum undo))}" undo followUp

/// Das Ergebnis eines Rückgängig als Meldung ohne Sheet. Leiste und Toast teilen den Text am ersten „: “ (`FeedbackSlot`):
/// oben stünde sonst nur „Rückgängig“, das liest sich wie der Knopf der Leiste (Styleguide §7.13).
let private closedUndoResult (undo: ApplyReport) : BalanceResult =
    if allWritten undo then
        ResultDone ($"Zurückgeholt: {moneyText (eur -(writtenSum undo))} in {categoriesText undo.Lines.Length}", false)
    else
        partial $"{writtenCount undo} von {undo.Lines.Length} zurückgeholt, {moneyText (eur -(writtenSum undo))}" undo None

/// Die Zeile über dem Knopf.
let result (sheet: BalanceSheet) : BalanceResult option =
    match sheet.Run with
    | None -> sheet.Failure |> Option.map (failureLine "Nicht zurückgenommen" "zurückgenommen")
    | Some run ->
        match run.Undo with
        | Some undo -> Some (undoResult undo run.FollowUp)
        // Alles geschrieben und danach ein Aufruf ohne Bericht: das kann nur das Rückgängig sein.
        | None when allWritten run.Report && run.FollowUp.IsSome ->
            run.FollowUp |> Option.map (failureLine "Nicht zurückgeholt" "zurückgeholt")
        | None -> Some (runResult run.Report (undoOffered run) run.FollowUp)

// ============================================
// Nachrichten
// ============================================

/// Die Antworten tragen die Nummer ihres Aufrufs (`BalanceCall`).
type Msg =
    | TextChanged of categoryId: Guid * text: string
    | FieldFocused of categoryId: Guid
    /// Ein Schritt am Handy für die Zeile mit dem zuletzt fokussierten Feld.
    | Stepped of delta: decimal
    | FillRest of categoryId: Guid
    | SearchChanged of string
    /// Der Knopf unten: senden oder, nach dem Lauf, „Fertig“.
    | Submit
    | Answered of call: int * Result<ApplyReport, string>
    /// Der Aufruf brach ab: ob zurückgenommen wurde, ist unbekannt.
    | CallLost of call: int * message: string
    | RetryFailedLines
    | Retried of call: int * Result<ApplyReport, string>
    /// „Erneut senden“ brach ab: ob erneut gesendet wurde, ist unbekannt.
    | RetryLost of call: int * message: string
    | UndoRun
    | UndoAnswered of call: int * Result<ApplyReport, string>
    | UndoLost of call: int * message: string
    | Close

/// Startet die Nachricht einen Aufruf? „Fertig“ ist derselbe Knopf wie Zurücknehmen und startet keinen. Die Budget-Seite
/// lässt nur diese Nachrichten auf ruhendes Zuweisen warten (`Moves.moveGate`). Ohne Sammelzweig: Eine neue Nachricht
/// ordnet der Compiler hier ein.
let startsCall (sheet: BalanceSheet option) (msg: Msg) : bool =
    match msg with
    | Submit -> sheet |> Option.exists (fun s -> s.Run.IsNone)
    | RetryFailedLines
    | UndoRun -> true
    | TextChanged _
    | FieldFocused _
    | Stepped _
    | FillRest _
    | SearchChanged _
    | Answered _
    | CallLost _
    | Retried _
    | RetryLost _
    | UndoAnswered _
    | UndoLost _
    | Close -> false

/// Welchen Aufruf die Nachricht beendet und womit; ohne Ergebnis brach er ab. Ohne Sammelzweig wie `startsCall`.
let answeredCall (msg: Msg) : (int * Result<ApplyReport, string> option) option =
    match msg with
    | Answered (call, result)
    | Retried (call, result)
    | UndoAnswered (call, result) -> Some (call, Some result)
    | CallLost (call, _)
    | RetryLost (call, _)
    | UndoLost (call, _) -> Some (call, None)
    | TextChanged _
    | FieldFocused _
    | Stepped _
    | FillRest _
    | SearchChanged _
    | Submit
    | RetryFailedLines
    | UndoRun
    | Close -> None

/// Beendet die Nachricht die gelbe Zeile eines gesperrten Starts (`BalanceSheet.StartBlocked`)? Jede Aktion im Sheet,
/// nicht der Fokus auf ein Feld und keine Antwort (Styleguide §7.13).
let private endsStartBlocked (msg: Msg) : bool =
    match msg with
    | TextChanged _
    | Stepped _
    | FillRest _
    | SearchChanged _
    | Submit
    | RetryFailedLines
    | UndoRun
    | Close -> true
    | FieldFocused _
    | Answered _
    | CallLost _
    | Retried _
    | RetryLost _
    | UndoAnswered _
    | UndoLost _ -> false

/// Was die Budget-Seite nach `update` tun soll. Jeder Aufruf trägt seine Nummer, die Antwort bringt sie zurück.
type BalanceEffect =
    /// `assignMany` an den Monat; die Befehls-Id setzt der Aufruf (`Retry.command`).
    | SendRun of call: int * month: string * AssignManyRequest
    /// Das Rückgängig dieses Laufs; den Auftrag baut der Aufruf mit seiner Befehls-Id (`undoRequest`).
    | SendUndo of call: int * BalanceRun
    | SendRetry of call: int * applicationId: string
    /// Eine Zeile ist geschrieben oder kann es sein: der Monat ist veraltet und wird still neu gelesen.
    | MonthStale
    /// Die Antwort kam, nachdem ihr Sheet zu war (budgeting-vk926): sie steht als Meldung am nächsten Platz (Styleguide
    /// §7.13), ohne „Rückgängig“ und ohne „Erneut senden“.
    | ReportAfterClose of BalanceResult

/// Was `update` braucht: den geladenen Monat (ohne ihn wirken nur Antworten und Schließen), „Zuletzt verwendet“ und
/// die Nummer für den nächsten Aufruf.
type BalanceContext = { Month: BudgetMonth option; Recent: Guid list; NextCall: int }

let private written (result: Result<ApplyReport, string>) =
    match result with
    | Ok report when hasWritten report -> [ MonthStale ]
    | _ -> []

/// Ein Bericht in die Gegenrichtung (aus Zu verteilen, also ein Rückgängig): seine Zeilen heben Zugewiesen. So erkennt
/// eine Antwort auf „Erneut senden“ ohne Sheet, wem sie galt. Das gilt auch, wenn keine Zeile geschrieben ist: der Server
/// trägt in `NewAssigned` je Zeile den Zielwert, nicht den erreichten.
let private undoneBy (report: ApplyReport) : bool =
    report.Lines |> List.exists (fun l -> l.NewAssigned.Amount > l.OldAssigned.Amount)

let private withoutRetry (result: BalanceResult) : BalanceResult =
    match result with
    | ResultPartial (head, failures, _, followUp) -> ResultPartial (head, failures, None, followUp)
    | other -> other

/// Was eine Antwort meldet, deren Sheet zu ist: dieselben Texte wie im Sheet, allein aus Bericht oder Fehler, nur das
/// Rückgängig mit eigenem Kopf („Zurückgeholt: …“, `closedUndoResult`). Ohne Sheet
/// gibt es kein „Rückgängig“ (das Angebot endet mit Schließen) und kein „Erneut senden“ (das läuft über die Markierung
/// „noch nicht in YNAB“ an der Kategorie).
let closedResult (msg: Msg) : BalanceResult option =
    let shown =
        match msg with
        | Answered (_, Ok report) -> Some (runResult report false None)
        | Answered (_, Error reason) -> Some (failureLine "Nicht zurückgenommen" "zurückgenommen" (CallRefused reason))
        | CallLost (_, message) -> Some (failureLine "Nicht zurückgenommen" "zurückgenommen" (CallBroken message))
        | UndoAnswered (_, Ok report) -> Some (closedUndoResult report)
        | UndoAnswered (_, Error reason) -> Some (failureLine "Nicht zurückgeholt" "zurückgeholt" (CallRefused reason))
        | UndoLost (_, message) -> Some (failureLine "Nicht zurückgeholt" "zurückgeholt" (CallBroken message))
        | Retried (_, Ok report) when undoneBy report -> Some (closedUndoResult report)
        | Retried (_, Ok report) -> Some (runResult report false None)
        | Retried (_, Error reason) -> Some (failureLine "Nicht gesendet" "erneut gesendet" (CallRefused reason))
        | RetryLost (_, message) -> Some (failureLine "Nicht gesendet" "erneut gesendet" (CallBroken message))
        | _ -> None
    shown |> Option.map withoutRetry

/// Eine Antwort, die zu keinem laufenden Aufruf gehört (Sheet zu, anderer Aufruf): sie ändert kein Sheet, steht als
/// Meldung am nächsten Platz (`ReportAfterClose`) und liest den Monat neu, wenn sie etwas geschrieben hat oder haben kann.
let private discarded (msg: Msg) : BalanceEffect list =
    let stale =
        match msg with
        | Answered (_, answer)
        | Retried (_, answer)
        | UndoAnswered (_, answer) -> written answer
        | CallLost _
        | RetryLost _
        | UndoLost _ -> [ MonthStale ]
        | _ -> []
    stale @ (closedResult msg |> Option.map ReportAfterClose |> Option.toList)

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
    | None -> { sheet with Failure = None }

let private setText (id: Guid) (text: string) (sheet: BalanceSheet) =
    { sheet with Texts = (if text = "" then Map.remove id sheet.Texts else Map.add id text sheet.Texts) }

/// Der Auftrag aus den Feldern, Zeilen in der Reihenfolge des Sheets.
let runRequest (month: BudgetMonth) (recent: Guid list) (sheet: BalanceSheet) : AssignManyRequest =
    { Direction = ToToBeBudgeted
      Lines =
        rowOrder (candidates month) recent
        |> List.choose (fun r ->
            match parseField (textOf sheet.Texts r.CategoryId) with
            | FieldAmount value when value > 0m -> Some { CategoryId = r.CategoryId; Amount = eur value }
            | _ -> None)
      CommandId = None }

/// Eine Antwort an das offene Sheet. Sie wirkt nur, wenn ihr Aufruf läuft (gleiche Art, gleiche Nummer), sonst wird
/// sie verworfen (`discarded`).
let private answer (sheet: BalanceSheet) (msg: Msg) : BalanceSheet option * BalanceEffect list =
    let idle next = Some { next with Call = BalanceIdle }
    let followUp (run: BalanceRun) failure = idle { sheet with Run = Some { run with FollowUp = Some failure } }
    match msg, sheet.Call, sheet.Run with
    | Answered (call, Ok report), BalanceSending (c, before, request), _ when c = call ->
        let run =
            { Month = sheet.Month
              ToBeBudgetedBefore = before
              Request = request
              Report = report
              Retried = false
              Undo = None
              FollowUp = None }
        idle { sheet with Run = Some run }, written (Ok report)
    | Answered (call, Error reason), BalanceSending (c, _, _), _ when c = call ->
        idle { sheet with Failure = Some (CallRefused reason); Frozen = None }, []
    | CallLost (call, message), BalanceSending (c, _, _), _ when c = call ->
        idle { sheet with Failure = Some (CallBroken message); Frozen = None }, [ MonthStale ]
    | Retried (call, Ok report), BalanceRetrying (c, applicationId), Some run when c = call ->
        let run' =
            if run.Undo |> Option.exists (fun u -> u.ApplicationId = applicationId) then
                { run with Undo = Some report; Retried = true }
            else
                { run with Report = report; Retried = true }
        idle { sheet with Run = Some run' }, written (Ok report)
    | Retried (call, Error reason), BalanceRetrying (c, _), Some run when c = call -> followUp run (CallRefused reason), []
    | RetryLost (call, message), BalanceRetrying (c, _), Some run when c = call -> followUp run (CallBroken message), [ MonthStale ]
    | UndoAnswered (call, Ok report), BalanceUndoing c, Some run when c = call ->
        idle { sheet with Run = Some { run with Undo = Some report } }, written (Ok report)
    | UndoAnswered (call, Error reason), BalanceUndoing c, Some run when c = call -> followUp run (CallRefused reason), []
    | UndoLost (call, message), BalanceUndoing c, Some run when c = call -> followUp run (CallBroken message), [ MonthStale ]
    | _ -> Some sheet, discarded msg

/// Eine Eingabe an das offene Sheet mit geladenem Monat, kein Aufruf läuft.
let private input (ctx: BalanceContext) (month: BudgetMonth) (sheet: BalanceSheet) (msg: Msg) : BalanceSheet option * BalanceEffect list =
    match msg with
    | TextChanged (id, text) -> Some (setText id text (editing sheet)), []
    | Stepped delta ->
        match sheet.ActiveRow with
        | Some id ->
            let next = editing sheet
            Some (setText id (steppedText (textOf next.Texts id) delta) next), []
        | None -> Some sheet, []
    | FillRest id ->
        let next = editing sheet
        match candidates month |> List.tryFind (fun r -> r.CategoryId = id) with
        | Some row -> Some (setText id (restText month.ToBeBudgeted (candidates month) next.Texts row) next), []
        | None -> Some next, []
    | Submit ->
        match sheet.Run with
        | Some _ -> None, []
        | None when (submitButton month sheet).Enabled ->
            let request = runRequest month ctx.Recent sheet
            Some
                { sheet with
                    Call = BalanceSending (ctx.NextCall, month.ToBeBudgeted, request)
                    Failure = None
                    Frozen = Some (candidates month) },
            [ SendRun (ctx.NextCall, sheet.Month, request) ]
        | None -> Some sheet, []
    | RetryFailedLines ->
        match sheet.Run, result sheet with
        | Some run, Some (ResultPartial (_, _, Some applicationId, _)) ->
            Some { sheet with Call = BalanceRetrying (ctx.NextCall, applicationId); Run = Some { run with FollowUp = None } },
            [ SendRetry (ctx.NextCall, applicationId) ]
        | _ -> Some sheet, []
    | UndoRun ->
        match sheet.Run with
        | Some run when undoOffered run -> Some { sheet with Call = BalanceUndoing ctx.NextCall }, [ SendUndo (ctx.NextCall, run) ]
        | _ -> Some sheet, []
    | _ -> Some sheet, []

/// Ein Schritt im Sheet. `None`: das Sheet ist zu. Die Sperrregel steht an einer Stelle: Antworten gelten nur ihrem
/// Aufruf (`answer`), Fokus und Suche gehen immer, jede andere Eingabe nur ohne laufenden Aufruf und mit geladenem
/// Monat, der der Monat des Sheets ist (`input`).
let update (ctx: BalanceContext) (msg: Msg) (sheet: BalanceSheet option) : BalanceSheet option * BalanceEffect list =
    let sheet = if endsStartBlocked msg then sheet |> Option.map (fun s -> { s with StartBlocked = false }) else sheet
    match sheet, msg with
    | None, _ -> None, discarded msg
    | Some _, Close -> None, []
    | Some sheet, (Answered _ | CallLost _ | Retried _ | RetryLost _ | UndoAnswered _ | UndoLost _) -> answer sheet msg
    | Some sheet, FieldFocused id -> Some { sheet with ActiveRow = Some id }, []
    | Some sheet, SearchChanged search -> Some { sheet with Search = search }, []
    | Some sheet, _ ->
        match sheet.Call, ctx.Month with
        | BalanceIdle, Some month when month.Month = sheet.Month -> input ctx month sheet msg
        // Während eines Aufrufs, ohne Monat oder mit einem anderen Monat als dem des Sheets (budgeting-vk926: der gezeigte
        // Monat rückte weiter) ändert eine Eingabe nichts.
        | _ -> Some sheet, []
