/// Der Monat der Budget-Seite: Laden, Blättern, Rahmen, Texte und die Zeilen der Liste.
module Components.Budget.Month

open Shared.Domain
open Shared.Budgeting
open Types
open Components.Budget.Types
open Client.DesignSystem

let categoriesOf (month: BudgetMonth) : BudgetCategory list =
    month.Groups |> List.collect (fun g -> g.Categories)

/// Eine neue Abfrage des Monats beginnt: ältere Antworten zählen ab jetzt nicht mehr.
let requestMonth (model: Model) : Model =
    { model with MonthGeneration = model.MonthGeneration + 1 }

/// Der gezeigte Monat: der gewählte, sonst der laufende aus dem Rahmen.
let shownMonth (model: Model) : string option =
    match model.ChosenMonth, model.Frame with
    | Some month, _ -> Some month
    | None, Success frame -> Some frame.CurrentMonth
    | None, _ -> None

/// Die Monatsart des gezeigten Monats; `None` ohne Rahmen.
let shownMonthKind (model: Model) : MonthKind option =
    match model.Frame, shownMonth model with
    | Success frame, Some month -> Some (monthKind frame.CurrentMonth month)
    | _ -> None

/// Läuft ein Monatswechsel? `Month` zeigt noch den alten Monat, `shownMonth` schon den neuen. Das
/// folgt aus beiden Feldern, ein eigener Merker könnte auseinanderlaufen.
let monthChanging (model: Model) : bool =
    match model.Month, shownMonth model with
    | Success month, Some shown -> month.Month <> shown
    | _ -> false

/// Läuft irgendein Pause-Aufruf, im Inspektor oder in der Vorschau Targets anwenden? Dann sendet ein zweiter Tipp nichts,
/// und "Anwenden" wartet (budgeting-z3we7). Steht hier, weil `Targets.fs` vor `Pause.fs` übersetzt wird.
let pauseBusy (model: Model) : bool =
    match model.PauseCall with
    | PauseRunning _ -> true
    | PauseIdle -> false

/// Der Monat ist bis zur Antwort einer neuen Abfrage veraltet (`MonthFreshness`).
let awaitFreshMonth (model: Model) : Model =
    requestMonth { model with Freshness = MonthStale }

/// Der alte Stand ist keine Rechengrundlage mehr. Bis zur Antwort steht `Loading`: Es gibt kein Feld
/// und keinen Knopf. Scheitert sie, steht die Fehlerkarte mit Wiederholen. Ein Monatswechsel sperrt
/// schon selbst, die alte Liste bleibt stehen.
let awaitMonth (model: Model) : Model =
    awaitFreshMonth (if monthChanging model then model else { model with Month = Loading })

/// Wie der Monat neu gelesen wird.
type MonthReread =
    /// Der geladene Monat bleibt stehen, die Antwort kommt über `Reloaded` (`applyReloaded`).
    | QuietReread
    /// Bis zur Antwort steht `Loading`, sie kommt über `Loaded`, ein Fehler zeigt die Fehlerkarte.
    | FullReread

/// Die Antwort einer Abfrage des Monats, gebunden an ihre Generation beim Start. `QuietReread`
/// antwortet über `Reloaded`, `FullReread` über `Loaded`; Erfolg und Scheitern gehen denselben Weg.
let rereadAnswer (reread: MonthReread) (model: Model) : Result<BudgetMonth, string> -> Msg =
    let generation = model.MonthGeneration
    match reread with
    | QuietReread -> fun result -> Reloaded (generation, result)
    | FullReread -> fun result -> Loaded (generation, result)

/// Den Monat neu lesen, ohne dass Liste und Inspektor verschwinden: Ein geladener Monat bleibt stehen
/// wie nach einer Verschiebung. War er nicht geladen oder läuft ein Wechsel, gilt `awaitMonth`.
let rereadMonth (model: Model) : Model * MonthReread =
    match model.Month with
    | Success _ when not (monthChanging model) -> awaitFreshMonth model, QuietReread
    | _ -> awaitMonth model, FullReread

/// Die Monatsart des Monats, den die Seite gerade darstellt. Während eines Wechsels ist das noch der
/// alte: Kopfknopf und Leiste Monatserster springen nicht vor der Antwort.
let displayedMonthKind (model: Model) : MonthKind option =
    match model.Frame, model.Month with
    | Success frame, Success month -> Some (monthKind frame.CurrentMonth month.Month)
    | _ -> None

/// Der Monat davor im Fenster. Per Vergleich: trägt auch für einen Monat außerhalb des Fensters.
let previousMonth (months: string list) (month: string) : string option =
    months |> List.filter (fun m -> compare m month < 0) |> List.tryLast

/// Der Monat danach im Fenster, per Vergleich wie `previousMonth`.
let nextMonth (months: string list) (month: string) : string option =
    months |> List.tryFind (fun m -> compare m month > 0)

/// Die Monatsgruppen in Romans Reihenfolge. Liste, Picker und Pfeile sehen dieselben `Groups`.
let private ordered (model: Model) (month: BudgetMonth) : BudgetMonth =
    match model.Frame with
    | Success frame -> { month with Groups = orderGroups frame.CategoryOrder month.Groups }
    | _ -> month

/// Eine laufende Abfrage wird wieder ungefragt, Fertiges bleibt stehen.
let private unloaded (data: RemoteData<'T>) : RemoteData<'T> =
    match data with
    | Loading -> NotAsked
    | other -> other

/// Die Tab-Daten gelten nicht mehr (andere Kategorie, anderer Monat, Rückkehr aus dem Kassenbuch):
/// Antworten zu älteren Abfragen zählen nicht mehr, beide Tabs sind wieder fällig, sobald ihr Tab zu
/// sehen ist (`tabDataDue`).
let resetTabData (model: Model) : Model =
    { model with
        Selected = model.Selected |> Option.map (fun s -> { s with Entries = NotAsked; History = NotAsked })
        EntriesGeneration = model.EntriesGeneration + 1
        HistoryGeneration = model.HistoryGeneration + 1 }

/// Nur die Daten eines Tabs gelten nicht mehr: "Wiederholen" oder die Historie nach einer Bewegung.
/// Die Daten des anderen Tabs und seine laufende Abfrage bleiben. Tabs ohne nachgeladene Daten ändern
/// nichts.
let resetTab (tab: InspectorTab) (model: Model) : Model =
    let withSelected (reset: SelectedCategory -> SelectedCategory) (next: Model) =
        { next with Selected = next.Selected |> Option.map reset }
    match tab with
    | EntriesTab ->
        withSelected (fun s -> { s with Entries = NotAsked }) { model with EntriesGeneration = model.EntriesGeneration + 1 }
    | HistoryTab ->
        withSelected (fun s -> { s with History = NotAsked }) { model with HistoryGeneration = model.HistoryGeneration + 1 }
    | MoneyTab
    | TargetTab -> model

/// Der Monat wechselt. Eine laufende Abfrage wird wieder ungefragt, ihre Antwort zählt nicht mehr, und
/// sie kommt, sobald ihr Tab zu sehen ist (`tabDataDue`), sonst hinge sie in `Loading`. Fertige
/// Tab-Daten bleiben bis zur Antwort des Monats zu sehen, und mit ihnen ihre Generation: Das stille
/// Nachladen der Historie gilt dem Monat, der noch zu sehen ist, und zählt weiter. Bringt die Antwort
/// einen anderen Monat, setzt `applyLoaded` die Tab-Daten zurück; kommt derselbe wieder (A, B, A),
/// ersetzt die stille Antwort den alten Stand.
let private invalidateTabData (model: Model) : Model =
    let running (data: RemoteData<'T>) =
        match data with
        | Loading -> true
        | NotAsked
        | Success _
        | Failure _ -> false
    let next (isRunning: SelectedCategory -> bool) (generation: int) =
        if model.Selected |> Option.exists isRunning then generation + 1 else generation
    { model with
        Selected = model.Selected |> Option.map (fun s -> { s with Entries = unloaded s.Entries; History = unloaded s.History })
        EntriesGeneration = next (fun s -> running s.Entries) model.EntriesGeneration
        HistoryGeneration = next (fun s -> running s.History) model.HistoryGeneration }

/// Ist `month` ein anderer Monat als der bisher gezeigte? Dann gelten die Tab-Daten nicht mehr.
let private entriesOutdated (model: Model) (month: BudgetMonth) : bool =
    match model.Month with
    | Success previous -> previous.Month <> month.Month
    | _ -> true

/// Trägt ein neues Zugewiesen in den Monat ein und schreibt Verfügbar und Zu verteilen fort. Der Wert
/// ist absolut: Steht er schon da, ändert sich nichts.
let withAssigned (categoryId: System.Guid) (assigned: Money) (month: BudgetMonth) : BudgetMonth =
    match categoriesOf month |> List.tryFind (fun c -> c.Id = categoryId) with
    | Some found ->
        let delta = assigned.Amount - found.Assigned.Amount
        let written (c: BudgetCategory) =
            if c.Id = categoryId then
                { c with
                    Assigned = { c.Assigned with Amount = assigned.Amount }
                    Available = { c.Available with Amount = c.Available.Amount + delta } }
            else
                c
        { month with
            // `ToBeBudgeted` ist BBs Zu verteilen. Um delta mitschieben stimmt für einen vergangenen Monat im Plus nicht:
            // Dort deckelt BB den Übertrag (min(C(M), max(0, C(L))), `Server.Budgeting.Domain`), das Zuweisen ändert
            // BBs Wert nicht eins zu eins. Den richtigen Wert bringt die frische Antwort.
            ToBeBudgeted = { month.ToBeBudgeted with Amount = month.ToBeBudgeted.Amount - delta }
            // YNABs Zu verteilen gilt nur für den gelesenen Stand. Bis eine frische Antwort kommt, fehlt der Wert, sonst
            // stünde „YNAB: x“ mit einer Abweichung da, die nur aus dem Zuweisen kommt. Bei delta 0 bleibt er:
            // `withQueue` trägt auch schon bestätigte Zuweisungen über eine frische Antwort ein. `CarryoverInYnab`
            // bleibt, der Vortrag ändert sich beim Zuweisen nicht.
            ToBeBudgetedInYnab = if delta = 0m then month.ToBeBudgetedInYnab else None
            Groups = month.Groups |> List.map (fun g -> { g with Categories = g.Categories |> List.map written }) }
    | None -> month

/// Trägt die geschriebenen Zeilen eines Berichts ein (Verschiebung, Zuweisung, Targets-Lauf). Bis das
/// Neu-Lesen antwortet, rechnet das Feld sonst vom alten Stand und seine absolute Zuweisung nähme den
/// Bericht zurück (ADR 0078 Punkt 5).
let withReport (report: ApplyReport) (model: Model) : Model =
    match model.Month with
    | Success month when month.Month = report.Month ->
        let written =
            report.Lines
            |> List.filter (fun l -> l.Outcome = Written)
            |> List.fold (fun current l -> withAssigned l.CategoryId l.NewAssigned current) month
        { model with Month = Success written }
    | _ -> model

/// Die Antwort kann vor dem PATCH gelesen sein: Was in der Schlange steht, gilt, bis es bestätigt ist.
/// Sonst rechnete das Feld vom Stand davor und nähme die Zuweisung zurück.
let private withQueue (queue: AssignWrite list) (month: BudgetMonth) : BudgetMonth =
    queue
    |> List.filter (fun w -> w.Month = month.Month)
    |> List.fold (fun current w -> withAssigned w.CategoryId w.Assigned current) month

/// Antwort einnehmen. Eine Antwort einer älteren Abfrage wird verworfen, damit ein langsamer
/// Aufruf den gerade gezeigten Monat nicht überschreibt. Fehlt die gewählte Kategorie, endet die Auswahl.
/// Kommt ein anderer Monat, sind Buchungen und Historie wieder fällig.
let applyLoaded (generation: int) (result: Result<BudgetMonth, string>) (model: Model) : Model =
    if generation <> model.MonthGeneration then
        model
    else
        match result with
        | Ok month ->
            let month = ordered model month |> withQueue model.AssignQueue
            let selected =
                model.Selected
                |> Option.filter (fun s -> categoriesOf month |> List.exists (fun c -> c.Id = s.CategoryId))
            // Ein gelesener Monat beendet den Hinweis „Beträge nicht neu gelesen“ (budgeting-gtrgk).
            let settled = { model with Month = Success month; Selected = selected; Freshness = MonthRead; StaleAmounts = None }
            if entriesOutdated model month then resetTabData settled else settled
        // Die Fehlerkarte mit Wiederholen ersetzt die Liste, ein Hinweis darüber wäre doppelt.
        | Error message -> { model with Month = Failure message; StaleAmounts = None }

/// Das stille Neu-Lesen nach einer Verschiebung oder Zuweisung. Scheitert es, bleibt die Liste stehen und der
/// Hinweis „Beträge nicht neu gelesen“ unter „Zu verteilen“ nennt den Grund (`StaleAmounts`, budgeting-gtrgk): die
/// Seite verliert nicht ihren Stand, weil ein Nachladen ausfiel. Er bleibt, bis ein Lesen gelingt. Das gilt nicht
/// während eines Monatswechsels: dann fehlt der neue Monat, und die Fehlerkarte mit Wiederholen steht da.
let applyReloaded (generation: int) (result: Result<BudgetMonth, string>) (model: Model) : Model =
    match model.Month, result with
    | Success _, Error message when generation = model.MonthGeneration && not (monthChanging model) ->
        { model with StaleAmounts = Some (ReadFailed message) }
    | _ -> applyLoaded generation result model

/// Monat wählen. Derselbe Monat noch einmal ändert nichts (`false`); ein anderer lädt (`true` heißt:
/// der Aufrufer muss laden). Ein geladener Monat bleibt bis zur Antwort stehen, sonst steht `Loading`.
/// Id und Tab bleiben. Der laufende Monat wird zu `ChosenMonth = None`.
let select (month: string) (model: Model) : Model * bool =
    match model.Frame with
    | Success frame when shownMonth model <> Some month || model.Month = NotAsked ->
        let chosen = if month = frame.CurrentMonth then None else Some month
        let month' =
            match model.Month with
            | Success _ -> model.Month
            | _ -> Loading
        requestMonth (invalidateTabData { model with ChosenMonth = chosen; Month = month' }), true
    | _ -> model, false

/// Rahmen und Monat holen beginnt. Ein vorhandener Rahmen bleibt stehen, der Monat kommt nach der
/// Antwort auf den Rahmen. Eine noch laufende Monatsantwort zählt ab jetzt nicht mehr.
let beginLoad (model: Model) : Model =
    requestMonth
        { model with
            Month = Loading
            Frame =
                match model.Frame with
                | Success _ -> model.Frame
                | _ -> Loading }

/// Was das Betreten von vorn mit dem Monat tut (`enterMonth`).
type MonthEntry =
    /// Der geladene laufende Monat bleibt stehen und ist bis zur Antwort veraltet: der Aufrufer liest ihn still neu
    /// (Antwort über `Reloaded`).
    | KeepAndReread
    /// Bis zur Antwort steht `Loading`; der Monat wird nach der Antwort auf den Rahmen gelesen (`applyFrameLoaded`).
    | StartLoad

/// Die Seite wird von vorn betreten (`FreshEntry`, budgeting-vksa6). Liegt der zu zeigende Monat (der laufende) schon
/// geladen vor, bleibt er stehen (`KeepAndReread`): keine Ladeanzeige beim Seitenwechsel. Sonst beginnt das Laden mit
/// `Loading` wie bisher (`StartLoad`, `beginLoad`). Den Rahmen liest der Aufrufer in beiden Fällen. Vertrag: bei
/// `KeepAndReread` startet der Aufrufer das stille Nachlesen selbst, denn `applyFrameLoaded` liest bei stehendem Monat
/// nichts nach (`MonthKept`).
let enterMonth (model: Model) : Model * MonthEntry =
    match model.Month with
    | Success month when shownMonth model = Some month.Month -> awaitFreshMonth model, KeepAndReread
    | _ -> beginLoad model, StartLoad

/// Rückt dieser Rahmen den gezeigten Monat weiter?
let frameMovesMonth (result: Result<BudgetFrame, string>) (model: Model) : bool =
    match result with
    | Ok frame -> shownMonth { model with Frame = Success frame } <> shownMonth model
    | Error _ -> false

/// Was nach der Antwort auf den Rahmen mit dem Monat geschieht (`applyFrameLoaded`).
type FrameOutcome =
    /// Der Monat steht auf `Loading`, der Aufrufer liest ihn.
    | MonthFollows
    /// Ein geladener Monat bleibt stehen, es folgt kein Lesen: das Lesen läuft schon.
    | MonthKept
    /// Der erste Rahmen scheiterte, es gibt keinen Monat zu zeigen.
    | NoMonth

/// Antwort auf den Rahmen. Der Monat folgt (`MonthFollows`), außer der erste Rahmen scheiterte: dann gibt es keinen
/// Monat zu zeigen (`NoMonth`), die Seite zeigt den Fehler mit Wiederholen. Gibt es schon einen Rahmen, bleibt er stehen
/// und der Hinweis „Monate nicht neu gelesen“ nennt den Grund (`StaleMonths`).
/// Steht ein geladener Monat und rückt der Rahmen den gezeigten Monat nicht weiter, bleibt der Monat stehen und es
/// folgt kein Lesen (`MonthKept`), ein zweites hieße `Loading` (budgeting-vksa6). Das setzt voraus, dass das Lesen schon
/// läuft: wer den Rahmen bei stehendem Monat anfragt, hat selbst ein Lesen gestartet (das stille Nachlesen beim
/// Betreten nach `enterMonth`, oder ein Monatswechsel). `Freshness` bleibt dabei, wie sie ist: ein veralteter Monat
/// bleibt veraltet, bis die Antwort dieses Lesens kommt.
let applyFrameLoaded (result: Result<BudgetFrame, string>) (model: Model) : Model * FrameOutcome =
    match result, model.Frame, model.Month with
    | Ok frame, Success _, Success month when not (frameMovesMonth result model) ->
        let framed = { model with Frame = Success frame; StaleMonths = None }
        { framed with Month = Success (ordered framed month) }, MonthKept
    | Error message, Success _, Success _ -> { model with StaleMonths = Some (ReadFailed message) }, MonthKept
    | Ok frame, _, _ -> requestMonth { model with Frame = Success frame; Month = Loading; StaleMonths = None }, MonthFollows
    | Error message, Success _, _ -> requestMonth { model with Month = Loading; StaleMonths = Some (ReadFailed message) }, MonthFollows
    | Error message, _, _ -> { model with Frame = Failure message; Month = Failure message }, NoMonth

/// Das stille Nachlesen. Scheitert es, bleibt das alte Fenster ohne Meldung, der nächste
/// Seitenaufruf heilt es; nur wenn „Neu laden“ am Hinweis „Monate nicht neu gelesen“ es startete, steht dort der neue
/// Grund. Gelingt es, ist dieser Hinweis weg. Ändert es den gezeigten Monat (Monatswechsel während die Seite offen
/// ist), liest der Aufrufer ihn neu (`true`), wie nach `applyFrameLoaded` (`MonthFollows`). Die Liste bleibt bis dahin stehen.
let applyFrameRefreshed (result: Result<BudgetFrame, string>) (model: Model) : Model * bool =
    match result with
    | Ok frame ->
        let refreshed = { model with Frame = Success frame; StaleMonths = None }
        if shownMonth refreshed <> shownMonth model then
            requestMonth (invalidateTabData refreshed), true
        else
            refreshed, false
    | Error message ->
        match model.StaleMonths with
        | Some (Rereading _) -> { model with StaleMonths = Some (ReadFailed message) }, false
        | _ -> model, false

// ============================================
// Hinweis „nicht neu gelesen“ (budgeting-gtrgk)
// ============================================

/// Was der Hinweis zeigt: die Zeile, darunter kleiner die Gründe, und ob „Neu laden“ gerade läuft.
type StaleHint = { Text: string; Reasons: string list; Running: bool }

let private reasonOf (notice: ReadNotice) =
    match notice with
    | ReadFailed reason
    | Rereading reason -> reason

let private running (notice: ReadNotice option) =
    match notice with
    | Some (Rereading _) -> true
    | _ -> false

/// Der Hinweis unter „Zu verteilen“: einer, auch wenn Beträge und Monate zugleich ausstehen.
let staleHint (model: Model) : StaleHint option =
    let text =
        match model.StaleAmounts, model.StaleMonths with
        | Some _, Some _ -> Some "Beträge und Monate nicht neu gelesen, sie können veraltet sein."
        | Some _, None -> Some "Beträge nicht neu gelesen, sie können veraltet sein."
        | None, Some _ -> Some "Monate nicht neu gelesen, sie können veraltet sein."
        | None, None -> None
    text
    |> Option.map (fun text ->
        { Text = text
          Reasons = [ model.StaleAmounts; model.StaleMonths ] |> List.choose (Option.map reasonOf) |> List.distinct
          Running = running model.StaleAmounts || running model.StaleMonths })

/// Der Hinweis oben im Tab Historie.
let staleHistoryHint (model: Model) : StaleHint option =
    model.StaleHistory
    |> Option.map (fun notice ->
        { Text = "Historie nicht neu gelesen, sie kann veraltet sein."
          Reasons = [ reasonOf notice ]
          Running = running model.StaleHistory })

let private toRereading (notice: ReadNotice option) =
    notice |> Option.map (fun n -> Rereading (reasonOf n))

/// „Neu laden“ am Hinweis unter „Zu verteilen“: Beträge still neu lesen (`Some`), Monate über den Rahmen (`true`). Läuft
/// es schon, geschieht nichts: ein doppelter Tipp startet keinen zweiten Aufruf.
let startStaleReread (model: Model) : Model * MonthReread option * bool =
    match staleHint model with
    | Some hint when not hint.Running ->
        let marked = { model with StaleAmounts = toRereading model.StaleAmounts; StaleMonths = toRereading model.StaleMonths }
        let reread, how =
            if model.StaleAmounts.IsSome then
                let rereading, how = rereadMonth marked
                rereading, Some how
            else
                marked, None
        reread, how, model.StaleMonths.IsSome
    | _ -> model, None, false

// ============================================
// Nachziehen mit YNAB (budgeting-ffjk9, ADR 0101 Punkt 6)
// ============================================

/// Der Hinweis nach gescheitertem Nachziehen (F4): die Uhrzeit des YNAB-Stands, den die Seite zeigt, in Ortszeit
/// (im Browser die des Geräts, unter .NET `TZ=Europe/Berlin`). Ist der Stand nicht von heute (`today`, Ortstag), steht
/// der Tag davor: „gestern“ oder das Datum ohne Jahr (Roman, Review-Lauf 2026-11-21), sonst läse man „22:10“ als heute.
/// Das Format ist fest numerisch, deshalb reicht die invariante Kultur (wie `Ledger.View.formatDateTime`); das Datum
/// über `PadLeft`, weil Fable Formatangaben in interpolierten Strings nicht übersetzt.
let ynabCopyText (today: System.DateTime) (copiedAt: System.DateTime) : string =
    let local = copiedAt.ToLocalTime()
    let time = local.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture)
    match (local.Date - today.Date).Days with
    | 0 -> $"YNAB-Stand von {time}"
    | -1 -> $"YNAB-Stand von gestern {time}"
    | _ ->
        let day = (string local.Day).PadLeft(2, '0')
        let month = (string local.Month).PadLeft(2, '0')
        $"YNAB-Stand vom {day}.{month}. {time}"

/// Das Nachziehen beginnt für den gerade gelesenen Monat: ein alter Hinweis gilt nicht mehr. `Some` mit Generation
/// und Monat, wenn die Antwort `result` zur laufenden Abfrage (`generation`, gemessen vor dem Einnehmen) gehörte und
/// den Monat brachte; dann startet der Aufrufer `syncBudgetMonth`.
let startYnabSync (generation: int) (result: Result<BudgetMonth, string>) (before: Model) (after: Model) : Model * (int * string) option =
    match result with
    | Ok month when generation = before.MonthGeneration && generation = after.MonthGeneration ->
        { after with YnabSync = SyncQuiet; LocalSinceSync = NoLocalChange }, Some (after.MonthGeneration, month.Month)
    | _ -> after, None

/// Gilt eine Antwort des Nachziehens noch? Nur für die Abfrage, nach der es startete (keine neuere Abfrage, kein
/// Wechsel), und nur für den Monat, den die Seite zeigt.
let private syncCounts (generation: int) (monthKey: string) (model: Model) : bool =
    generation = model.MonthGeneration
    && not (monthChanging model)
    && (match model.Month with
        | Success shown -> shown.Month = monthKey
        | _ -> false)

/// Die Antwort des Nachziehens, still: „geändert“ tauscht den Monat wie eine Antwort der laufenden Abfrage (ohne
/// `Loading`, die Schlange gilt weiter, die Eingabe im Feld Zugewiesen bleibt), „unverändert“ ändert nichts, ein
/// Fehlschlag setzt den Hinweis „YNAB-Stand von <Uhrzeit>“. Eine verworfene Antwort ändert nichts. Hat die Seite seit dem
/// Start eine Pause oder ein Target gesetzt (`LocalSinceSync`), kann „geändert“ älter sein und nähme sie zurück: dann
/// liest die Seite still neu (`Some`), das Lesen kommt nach dem Speichern und bringt beides. Eine Antwort mit einem
/// anderen Monat im Inhalt tauscht nichts, beendet aber ein laufendes „Neu laden“.
let applyYnabSynced
    (generation: int)
    (monthKey: string)
    (result: Result<BudgetMonthSync, string>)
    (model: Model)
    : Model * MonthReread option =
    if not (syncCounts generation monthKey model) then
        model, None
    else
        let quiet = { model with YnabSync = SyncQuiet }
        match result with
        | Ok MonthUnchanged -> quiet, None
        | Ok (MonthChanged month) when month.Month = monthKey && model.LocalSinceSync = LocalChangeSinceSync ->
            let rereading, how = rereadMonth { quiet with LocalSinceSync = NoLocalChange }
            rereading, Some how
        | Ok (MonthChanged month) when month.Month = monthKey -> applyLoaded model.MonthGeneration (Ok month) quiet, None
        | Ok (MonthChanged _) -> quiet, None
        | Error reason -> { model with YnabSync = SyncFailed (monthKey, ReadFailed reason) }, None

/// Der Hinweis „YNAB-Stand von <Uhrzeit>“ unter „Zu verteilen“: nur nach gescheitertem Nachziehen des gezeigten
/// Monats und nur, wenn der Monat einen Zeitpunkt des Stands trägt (ohne ihn kam der Monat gerade direkt aus YNAB).
let private failedCopy (model: Model) : (ReadNotice * System.DateTime) option =
    match model.YnabSync, model.Month with
    | SyncFailed (monthKey, notice), Success month when month.Month = monthKey && not (monthChanging model) ->
        month.CopiedAt |> Option.map (fun at -> notice, at)
    | _ -> None

/// Der Hinweis selbst; `today` ist der Ortstag für „gestern“ und das Datum (`ynabCopyText`).
let ynabSyncHint (today: System.DateTime) (model: Model) : StaleHint option =
    failedCopy model
    |> Option.map (fun (notice, at) ->
        { Text = ynabCopyText today at
          Reasons = [ reasonOf notice ]
          Running = running (Some notice) })

/// „Neu laden“ am Hinweis: das Nachziehen noch einmal (`Some` mit Generation und Monat). Läuft es schon, geschieht
/// nichts.
let startYnabSyncRetry (model: Model) : Model * (int * string) option =
    match model.YnabSync, failedCopy model with
    | SyncFailed (monthKey, ReadFailed reason), Some _ ->
        { model with YnabSync = SyncFailed (monthKey, Rereading reason); LocalSinceSync = NoLocalChange }, Some (model.MonthGeneration, monthKey)
    | _ -> model, None

/// Kann der Bericht das Fenster geöffnet haben?
let frameDueAfterReport (report: ApplyReport) (model: Model) : bool =
    match model.Frame with
    | Success frame -> windowMayHaveGrown frame.Months report
    | _ -> false

/// Der Ausgang ist unbekannt (Aufruf abgebrochen): es reicht, dass der gezeigte Monat der letzte ist.
let frameDueAfterLostCall (model: Model) : bool =
    match model.Frame, shownMonth model with
    | Success frame, Some month -> isLastMonth frame.Months month
    | _ -> false

/// Nach "Erneut senden": mit Bericht wie nach `frameDueAfterReport`. Scheiterte der Aufruf, kann der
/// Lauf YNAB trotzdem erreicht haben, der Ausgang ist unbekannt.
let frameDueAfterRetry (result: Result<ApplyReport, string>) (model: Model) : bool =
    match result with
    | Ok report -> frameDueAfterReport report model
    | Error _ -> frameDueAfterLostCall model

/// Ein Betrag als Text: "1.600,00 €".
let moneyText (m: Money) = Money.formatAmountText false true m.Amount m.Currency

/// Ab dieser Abweichung zeigt die Seite „YNAB: x“: 10 Milliunits.
let private ynabHintThreshold = 0.01m

/// Der Hinweis „YNAB: x“ unter „Zu verteilen“ im Kopf (budgeting-mz7gg, ADR 0107 Nachtrag Stufe 2): Die Seite zeigt
/// BBs Zu verteilen, YNABs Wert aus dem YNAB-Stand (`ToBeBudgetedInYnab`) steht darunter nur, wenn er um 10 Milliunits
/// (einen Cent) oder mehr abweicht. Ohne YNAB-Ziel fehlt der Wert, also auch der Hinweis. Steht der Hinweis
/// „YNAB-Stand von …“ (gescheitertes Nachziehen), gibt es ihn nicht: Der Vergleich liefe gegen einen alten Stand, und
/// zwei Hinweise übereinander gibt es nicht.
let ynabToBeBudgetedHint (model: Model) : string option =
    match model.Month with
    | Success month when (failedCopy model).IsNone ->
        month.ToBeBudgetedInYnab
        |> Option.bind (fun inYnab ->
            if abs (inYnab.Amount - month.ToBeBudgeted.Amount) >= ynabHintThreshold then Some $"YNAB: {moneyText inYnab}" else None)
    | _ -> None

/// Der Monat `offset` Monate nach "YYYY-MM-01" (negativ: davor), `None` bei einem unlesbaren Wert.
let private shiftedMonth (offset: int) (month: string) : string option =
    monthNumberOf month |> Option.map (fun number -> monthOfNumber (number + offset))

/// Die Zeilen unter „Zu verteilen“ (budgeting-v7r2k, ADR 0107 Nachtrag 2026-12-15), höchstens zwei, in dieser Folge:
/// im laufenden Monat H die Überziehung des Vormonats („215,91 € Überziehung aus November abgezogen“) und die offene
/// Überziehung („215,91 € überzogen, geht im Januar ab“), im Folgemonat H+1 die Überziehung von H („… Überziehung aus
/// Dezember abgezogen“). Abgeschlossene Monate, Monate ab H+2 und ein Monat ohne Werte vom Server (`None`) haben keine.
/// Beträge ohne Vorzeichen, Monatsnamen ohne Jahr. Rein.
let toBeBudgetedNotes (currentMonth: string) (month: BudgetMonth) : string list =
    let negative (value: Money option) =
        value |> Option.filter (fun m -> m.Amount < 0m) |> Option.map (fun m -> moneyText { m with Amount = abs m.Amount })
    // Ohne lesbaren Monatsnamen fällt die Zeile weg, statt „geht im  ab“ zu zeigen.
    let name offset = shiftedMonth offset currentMonth |> Option.bind monthNameOf
    let line (amount: string option) (nameOffset: int) (text: string -> string -> string) =
        match amount, name nameOffset with
        | Some amount, Some monthName -> Some (text amount monthName)
        | _ -> None
    if month.Month = currentMonth then
        [ line (negative month.PreviousMonthOverspent) -1 (fun amount monthName -> $"{amount} Überziehung aus {monthName} abgezogen")
          line (negative month.MonthOverspent) 1 (fun amount monthName -> $"{amount} überzogen, geht im {monthName} ab") ]
        |> List.choose id
    elif Some month.Month = shiftedMonth 1 currentMonth then
        [ line (negative month.PreviousMonthOverspent) 0 (fun amount monthName -> $"{amount} Überziehung aus {monthName} abgezogen") ]
        |> List.choose id
    else
        []

/// Wie der Block Zu verteilen im Kopf steht (budgeting-xq9zb, Skizze „Auge führen“): über 0 grün („Geld da“), genau 0
/// grau ohne Knopf, unter 0 rot als ein Knopf „Ausgleichen ›“. Der Betrag ist der des geladenen Monats; während eines
/// Monatswechsels bleibt der alte, gedimmt.
type ToBeBudgetedBlock =
    | MoneyLeft of Money
    | NothingLeft of Money
    | MinusLeft of Money

/// Der Block aus dem geladenen Monat; ohne geladenen Monat keiner.
let toBeBudgetedBlock (model: Model) : ToBeBudgetedBlock option =
    match model.Month with
    | Success month ->
        let m = month.ToBeBudgeted
        if m.Amount > 0m then Some (MoneyLeft m)
        elif m.Amount < 0m then Some (MinusLeft m)
        else Some (NothingLeft m)
    | _ -> None

/// Steht der Knopf „Verteilen“ im grünen Block (budgeting-xq9zb, R1)? Nur bei Zu verteilen über 0, in einem Monat, der
/// Targets erlaubt (`targetsAllowed`), und wenn Targets anwenden etwas zuweisen würde (`targetApplicationTotal` über 0).
/// Er öffnet die Vorschau „Targets anwenden“ (`OpenTargets`); ohne Fehlbetrag hätte sie nichts zu zeigen. Liefert die
/// Nachricht des Knopfs, `None` heißt: kein Knopf.
let distributeAction (model: Model) : Msg option =
    match model.Month, displayedMonthKind model with
    | Success month, Some kind when
        month.ToBeBudgeted.Amount > 0m && targetsAllowed kind && (targetApplicationTotal month).Amount > 0m ->
        Some OpenTargets
    | _ -> None

/// Sind die Knöpfe im Block gesperrt („Verteilen“ im grünen, der ganze rote Block)? Während eines Monatswechsels steht
/// noch der Betrag des alten Monats; ein Klick darauf soll nichts für einen Monat öffnen, der gerade geht (wie der
/// frühere Kopf-Knopf, Review budgeting-baw01).
let toBeBudgetedBlockLocked (model: Model) : bool = monthChanging model

/// Der Rhythmus hinter dem Betrag: "/Monat", " alle 3 Monate", ohne Rhythmus nichts (budgeting-kjsht).
let rhythmText (rhythm: TargetRhythm) : string =
    match rhythm with
    | Weeks 1 -> "/Woche"
    | Months 1 -> "/Monat"
    | Years 1 -> "/Jahr"
    | Weeks n -> $" alle {n} Wochen"
    | Months n -> $" alle {n} Monate"
    | Years n -> $" alle {n} Jahre"
    | NoRhythm -> ""

/// Betrag und Rhythmus eines Targets: "1.600,00 €/Monat", "120,00 € alle 3 Monate".
let targetText (target: Target) : string =
    moneyText target.Goal + rhythmText target.Rhythm

/// Der Zusatz zum Target im Tab Target: pausiert oder erfüllt. Pausiert geht vor, weil der
/// Fehlbetrag dann nicht zählt. Ein offener Fehlbetrag erscheint als `missingText`. Rechnet BB keinen
/// Fehlbetrag, gibt es keinen Zusatz.
let targetStatusText (category: BudgetCategory) : string option =
    match category.Pause, category.Underfunded with
    | Some PausedInBb, _ -> Some "pausiert"
    | None, Some under when under.Amount = 0m -> Some "erfüllt"
    | None, _ -> None

/// Der Zusatz in der Liste: nur pausiert. "erfüllt" sagt dort nichts und steht im Tab Target.
let listStatusText (category: BudgetCategory) : string option =
    if isPaused category then Some "pausiert" else None

/// Was die Budget-Liste an einer Kategorie meldet (budgeting-c9z7h): überzogen (Verfügbar unter 0) in Rot oder ein
/// Fehlbetrag zum Target in Gelb, nie beides. Zeile, Filter und Zahlen der Chips lesen es gemeinsam.
type ListStatus =
    | Overdrawn
    | Missing of Money
    | NoStatus

/// Überzogen geht vor dem Fehlbetrag. Ohne Minus ist der Fehlbetrag der von `missingAmount`, also der Target-Fehlbetrag
/// ohne Pause. `missingAmount` selbst bleibt, wie es ist: es speist den Fehlbetrag-Knopf beim Zuweisen.
let listStatus (category: BudgetCategory) : ListStatus =
    if category.Available.Amount < 0m then
        Overdrawn
    else
        match missingAmount category with
        | Some amount -> Missing amount
        | None -> NoStatus

/// "fehlt 12,30 €", in Gelb (ADR 0075), zum Status aus `listStatus`. `None`, wenn nichts fehlt oder die Kategorie
/// überzogen ist (dort steht „überzogen“, budgeting-c9z7h).
let missingText (status: ListStatus) : string option =
    match status with
    | Missing amount -> Some $"fehlt {moneyText amount}"
    | Overdrawn
    | NoStatus -> None

/// Der Fehlbetrag im Tab Target. Bei einem pausierten Target zählt er nicht.
let targetUnderfunded (category: BudgetCategory) : Money option =
    if isPaused category then None else category.Underfunded

/// Die Zeile unter dem neuen Betrag in der Vorschau.
let previewDetailText (line: TargetLine) : string =
    let amounts = $"Zugewiesen {moneyText line.OldAssigned}, Fehlbetrag {moneyText line.Underfunded}"
    match line.Target with
    | Some target -> $"Target {targetText target}, {amounts}"
    | None -> amounts

/// Die Kategorien eines Monats als flache Zählung, für die Leer-Anzeige.
let categoryCount (month: BudgetMonth) : int =
    month.Groups |> List.sumBy (fun g -> g.Categories.Length)

/// Kategorie-Suche (budgeting-rxxb4). Ein Treffer im Gruppennamen zeigt die ganze Gruppe,
/// sonst bleiben die passenden Kategorien; Gruppen ohne Treffer fallen weg.
let filterGroups (search: string) (groups: BudgetGroup list) : BudgetGroup list =
    groups
    |> List.choose (fun group ->
        if CategoryPicker.matchesText search group.Name then
            Some group
        else
            match group.Categories |> List.filter (fun c -> CategoryPicker.matchesText search c.Name) with
            | [] -> None
            | hits -> Some { group with Categories = hits })

/// Fehlt und Überzogen sind getrennt (budgeting-c9z7h): Fehlt sind genau die Zeilen mit dem gelben „fehlt“, eine
/// überzogene Kategorie steht nur unter Überzogen.
let private matchesFilter (filter: CategoryFilter) (c: BudgetCategory) : bool =
    match filter with
    | AllCategories -> true
    | MissingOnly ->
        match listStatus c with
        | Missing _ -> true
        | Overdrawn
        | NoStatus -> false
    | OverdrawnOnly -> c.Available.Amount < 0m

/// Eine Gruppe mit den Zeilen, die Filter und Suche zusammen übrig lassen; `None` ohne Treffer.
let private shownGroup (filter: CategoryFilter) (search: string) (group: BudgetGroup) : BudgetGroup option =
    match group.Categories |> List.filter (matchesFilter filter) with
    | [] -> None
    | hits -> filterGroups search [ { group with Categories = hits } ] |> List.tryHead

/// Die Zeilen der Liste: Filter und Suche gelten zusammen, Gruppen ohne Treffer fallen weg.
/// Einmal je Render berechnen.
let shownGroups (filter: CategoryFilter) (search: string) (groups: BudgetGroup list) : BudgetGroup list =
    groups |> List.choose (shownGroup filter search)

/// Zahlen hinter den Filtern: immer der ganze Monat, unabhängig von der Suche (von Roman bestätigt,
/// nicht ändern). Fehlt und Überzogen zählen getrennt, eine Kategorie zählt höchstens in einem (budgeting-c9z7h).
let filterCount (filter: CategoryFilter) (groups: BudgetGroup list) : int =
    groups |> List.sumBy (fun g -> g.Categories |> List.filter (matchesFilter filter) |> List.length)

/// Die Summen eines Gruppenkopfs der Budget-Liste (budgeting-c9z7h).
type ListTotals =
    { Assigned: Money
      Activity: Money
      Available: Money }

/// Zugewiesen, Aktivität und Verfügbar über alle Kategorien der Gruppe im geladenen Monat, auch deaktiviert gezeigte,
/// unabhängig von Suche und Filter. Ungerundet summiert, gerundet wird nur in der Anzeige (`moneyText`). Eine leere
/// Gruppe summiert 0 in Euro.
let groupTotals (group: BudgetGroup) : ListTotals =
    let currency =
        group.Categories |> List.tryHead |> Option.map (fun c -> c.Available.Currency) |> Option.defaultValue "EUR"
    let sum (pick: BudgetCategory -> Money) : Money =
        { Amount = group.Categories |> List.sumBy (fun c -> (pick c).Amount); Currency = currency }
    { Assigned = sum (fun c -> c.Assigned)
      Activity = sum (fun c -> c.Activity)
      Available = sum (fun c -> c.Available) }

/// Die vier Summen des Monats im Panel ohne Auswahl (budgeting-me13q).
type MonthTotals =
    { Assigned: Money
      Activity: Money
      Available: Money
      /// Summe der Monatswerte (`monthlyValue`, ADR 0082) aller Targets, die weder pausiert noch deaktiviert sind.
      TargetsMonthly: Money }

/// Zugewiesen, Aktivität und Verfügbar über alle Kategorien des geladenen Monats, unabhängig von Suche, Filter und
/// Einklappen. Targets im Monat zählt nur Kategorien mit Target, die weder pausiert noch deaktiviert sind; eine Art ohne
/// Monatswert zählt nicht. Ungerundet summiert, gerundet wird nur in der Anzeige. Ohne Kategorie 0 in Euro.
let monthTotals (month: BudgetMonth) : MonthTotals =
    let categories = month.Groups |> List.collect (fun g -> g.Categories)
    let currency =
        categories |> List.tryHead |> Option.map (fun c -> c.Available.Currency) |> Option.defaultValue "EUR"
    let money (amount: decimal) : Money = { Amount = amount; Currency = currency }
    let sum (pick: BudgetCategory -> Money) : Money = money (categories |> List.sumBy (fun c -> (pick c).Amount))
    let monthly (c: BudgetCategory) : decimal =
        if isPaused c || isDeactivated c then 0m
        else
            c.Target
            |> Option.bind monthlyValue
            |> Option.map (fun m -> m.Amount)
            |> Option.defaultValue 0m
    { Assigned = sum (fun c -> c.Assigned)
      Activity = sum (fun c -> c.Activity)
      Available = sum (fun c -> c.Available)
      TargetsMonthly = money (categories |> List.sumBy monthly) }

/// Wie ein Gruppenkopf klappt: ohne Pfeil (Suche oder Filter steht), offen oder zu.
type GroupFold =
    | Unfoldable
    | FoldOpen
    | FoldClosed

/// Eine Gruppe, wie die Liste sie zeigt: die sichtbaren Zeilen (zu: keine), die Summen der ganzen Gruppe und der Pfeil.
type ListGroup =
    { Name: string
      Categories: BudgetCategory list
      Totals: ListTotals
      Fold: GroupFold }

/// Die Gruppen der Liste mit Kopf (budgeting-c9z7h). Steht eine Suche oder ein Filter außer Alle, sind alle gezeigten
/// Gruppen offen und ohne Pfeil; der gespeicherte Zustand `collapsed` gilt wieder, sobald beides leer ist. Die View ruft
/// das nur auf, einmal je Render.
let visibleGroups (collapsed: Set<string>) (filter: CategoryFilter) (search: string) (groups: BudgetGroup list) : ListGroup list =
    let foldable = filter = AllCategories && not (CategoryPicker.isSearching search)
    groups
    |> List.choose (fun group ->
        shownGroup filter search group
        |> Option.map (fun shown ->
            let fold =
                if not foldable then Unfoldable
                elif collapsed.Contains group.Name then FoldClosed
                else FoldOpen
            { Name = group.Name
              Categories = (if fold = FoldClosed then [] else shown.Categories)
              Totals = groupTotals group
              Fold = fold }))

/// Die sichtbaren Zeilen der Liste als Gruppen, für Pfeiltasten und die Schrittpfeile im Sheet: zugeklappte Gruppen
/// tragen keine Zeile.
let visibleRows (listGroups: ListGroup list) : BudgetGroup list =
    listGroups |> List.map (fun g -> { Name = g.Name; Categories = g.Categories })

/// Die sichtbaren Zeilen des geladenen Monats im Zustand der Seite.
let visibleRowsOf (model: Model) (month: BudgetMonth) : BudgetGroup list =
    visibleGroups model.CollapsedGroups model.Filter model.CategorySearch month.Groups |> visibleRows

/// `ToggleGroup`: klappt die Gruppe zu oder auf. Nur für die Sitzung, kein Server.
let toggleGroup (name: string) (model: Model) : Model =
    let collapsed =
        if model.CollapsedGroups.Contains name then model.CollapsedGroups.Remove name
        else model.CollapsedGroups.Add name
    { model with CollapsedGroups = collapsed }

/// Klappt die Gruppe einer Kategorie auf, die übrigen bleiben, wie sie sind. Eine Zeile von „Braucht dich“ ruft es
/// (budgeting-me13q). Eine unbekannte Kategorie ändert nichts.
let expandGroupOf (categoryId: System.Guid) (model: Model) : Model =
    match model.Month with
    | Success month ->
        match month.Groups |> List.tryFind (fun g -> g.Categories |> List.exists (fun c -> c.Id = categoryId)) with
        | Some group -> { model with CollapsedGroups = model.CollapsedGroups.Remove group.Name }
        | None -> model
    | _ -> model

/// Die Zeilen der Vorschau in Romans Reihenfolge, nur für die Anzeige. `TargetPreview.Lines` bleibt
/// unangetastet, an den Server geht die Vorschau in seiner Reihenfolge.
let orderedPreviewLines (order: System.Guid list) (lines: TargetLine list) : TargetLine list =
    let ranks = order |> List.mapi (fun index id -> id, index) |> Map.ofList
    lines
    |> List.sortBy (fun l ->
        match ranks |> Map.tryFind l.CategoryId with
        | Some rank -> 0, rank, ""
        | None -> 1, 0, l.CategoryName)

/// Die Reihenfolge des Rahmens, für die Vorschau; ohne Rahmen leer.
let categoryOrder (model: Model) : System.Guid list =
    match model.Frame with
    | Success frame -> frame.CategoryOrder
    | _ -> []

/// Der Hinweis, wenn Filter und Suche keine Zeile übrig lassen.
let emptyListHint (search: string) : string =
    match search.Trim() with
    | "" -> "Keine Kategorie in dieser Ansicht."
    | trimmed -> $"Keine Kategorie passt zu „{trimmed}“"

/// Die Beschriftung eines Filter-Chips. Die Zahl gilt für den ganzen Monat, unabhängig von der Suche.
let filterChipLabel (filter: CategoryFilter) (groups: BudgetGroup list) : string =
    match filter with
    | AllCategories -> "Alle"
    | MissingOnly -> $"Fehlt ({filterCount MissingOnly groups})"
    | OverdrawnOnly -> $"Überzogen ({filterCount OverdrawnOnly groups})"

/// Was `‹ Monat ›` zeigt: das Ziel jedes Pfeils (am Rand keins) und ob ein anderer als der laufende
/// Monat gezeigt wird (dann trägt der Name den Akzent und führt zurück).
type MonthStepper =
    { Previous: string option
      Next: string option
      Elsewhere: bool }

let monthStepperFor (frame: BudgetFrame) (month: string) : MonthStepper =
    { Previous = previousMonth frame.Months month
      Next = nextMonth frame.Months month
      Elsewhere = month <> frame.CurrentMonth }

/// Die Betragsspalten der PC-Tabelle hinter Kategorie und Target: Kopf und Wert je Kategorie.
/// `IsAvailable` markiert die Spalte mit der Farblogik für Verfügbar.
type AmountColumn =
    { Header: string
      Value: BudgetCategory -> Money
      IsAvailable: bool }

let amountColumns : AmountColumn list =
    [ { Header = "Zugewiesen"; Value = (fun c -> c.Assigned); IsAvailable = false }
      { Header = "Aktivität"; Value = (fun c -> c.Activity); IsAvailable = false }
      { Header = "Verfügbar"; Value = (fun c -> c.Available); IsAvailable = true } ]

/// Die Markierung einer offenen Rückschreibung (budgeting-dgrp7): Zugewiesen zeigt BBs Soll, YNAB hat es noch
/// nicht.
[<Literal>]
let NotInYnabText = "noch nicht in YNAB"

/// Der Grund unter der Markierung im Tab Geld.
[<Literal>]
let NotInYnabReason = "Zugewiesen zeigt BBs Wert, YNAB hat ihn noch nicht."

/// Die zweite Zeile am Handy: Zugewiesen und Aktivität. Die Markierung steht als eigenes Element dahinter
/// (`writeBackMark`): wird es eng, kürzen die Zahlen, nie der Status.
let mobileFiguresText (c: BudgetCategory) : string =
    $"Zugewiesen {moneyText c.Assigned} · Aktivität {moneyText c.Activity}"

/// Die Markierung der Zeile, nur bei offener Rückschreibung. PC und Handy zeigen sie gleich als neutrales
/// Badge: Gelb bleibt in der Zeile `fehlt` vorbehalten.
let writeBackMark (c: BudgetCategory) : string option =
    c.OpenWriteBack |> Option.map (fun _ -> NotInYnabText)
