/// Der Reduzierer der Budget-Seite. Die Übergänge sind reine Funktionen in `Month`, `Targets`, `Moves`
/// und `Inspector`; hier hängen die Seiteneffekte daran, und `update` ordnet jede Nachricht ein
/// (`routeOf`), bevor sie wirkt.
module Components.Budget.State

open Elmish
open Shared.Domain
open Shared.Budgeting
open Components.Budget.Types
open Components.Budget.Month
open Components.Budget.Targets
open Components.Budget.Moves
open Components.Budget.Inspector
open Components.Budget.Pause
open Components.Budget.TargetsPause
open Components.Budget.TargetEdit
open Components.Budget.History
open Components.Budget.TargetCheck
open Components.Budget.MonthStart
open Types
open Client

let init () : Model = Components.Budget.Types.init ()

// Die Aufrufe liegen hinter einem Lambda: `update` läuft so auch unter .NET, wo der Proxy beim ersten
// Zugriff wirft. Ausgeführt werden die Cmds dort nie.

/// Den Rahmen lesen. Vertrag: Wer ihn bei stehendem Monat (`Success`) anfragt, hat selbst ein Lesen des Monats
/// gestartet. Die Antwort auf den Rahmen liest dann nichts nach (`MonthKept` in `applyFrameLoaded`).
let private frameCmd () : Cmd<Msg> =
    Cmd.OfAsync.either
        (fun () -> Retry.reading Api.budget.getBudgetFrame ())
        ()
        FrameLoaded
        (fun ex -> FrameLoaded (Error (Retry.failureText ex)))

/// Das stille Nachlesen, wenn das Fenster gewachsen sein kann. Kein `Loading`, kein Toast.
let private frameRefreshCmd (due: bool) : Cmd<Msg> =
    if due then
        Cmd.OfAsync.either
            (fun () -> Retry.reading Api.budget.getBudgetFrame ())
            ()
            FrameRefreshed
            (fun ex -> FrameRefreshed (Error (Retry.failureText ex)))
    else
        Cmd.none

/// Anfrage und Antwort-Nachricht eines Lesens des Monats, wie `monthCmd` es absetzt: der gezeigte Monat und die
/// Nachricht mit der Generation beim Start (`rereadAnswer`). `None` ohne gezeigten Monat. Rein, damit ein Test unter
/// .NET sieht, was gefragt wird und wohin die Antwort geht.
let monthRequest (reread: MonthReread) (model: Model) : (string * (Result<BudgetMonth, string> -> Msg)) option =
    shownMonth model |> Option.map (fun month -> month, rereadAnswer reread model)

let private monthRequestCmd (month: string, answer: Result<BudgetMonth, string> -> Msg) : Cmd<Msg> =
    Cmd.OfAsync.either
        (fun key -> Retry.reading Api.budget.getBudgetMonth key)
        month
        answer
        (fun ex -> answer (Error (Retry.failureText ex)))

let private monthCmd (reread: MonthReread) (model: Model) : Cmd<Msg> =
    monthRequest reread model |> Option.map monthRequestCmd |> Option.defaultValue Cmd.none

/// Das Betreten von vorn für den Monat (budgeting-vksa6): das Modell danach und, wenn der geladene laufende Monat stehen
/// bleibt, die Anfrage seines stillen Nachlesens mit der neuen Generation. Bei `StartLoad` folgt der Monat dem Rahmen.
let enterMonthRequest (model: Model) : Model * (string * (Result<BudgetMonth, string> -> Msg)) option =
    match enterMonth model with
    | entered, KeepAndReread -> entered, monthRequest QuietReread entered
    | entered, StartLoad -> entered, None

let private loadCmd (model: Model) : Cmd<Msg> = monthCmd FullReread model

let private previewCmd (month: string) (generation: int) : Cmd<Msg> =
    Cmd.OfAsync.either
        (fun key -> Retry.reading Api.budget.previewTargets key)
        month
        (fun result -> PreviewLoaded (month, generation, result))
        (fun ex -> PreviewLoaded (month, generation, Error (Retry.failureText ex)))

// Budget-Entscheidungen tragen eine Befehls-Id je Absicht (ADR 0084 Punkt 8) und laufen über
// `Retry.command`: nach Status 0 höchstens ein zweiter Versuch mit derselben Id, den der Server als
// Wiederholung erkennt. Scheitert auch er, bleibt der Weg über die Fehlernachricht. Die `*CmdWith`
// bekommen den Remoting-Aufruf als Parameter, damit ein .NET-Test sie mit einem Fake ablaufen lassen
// kann; die Produktionsvariante reicht `Api.budget` in einem Lambda durch.
let applyCmdWith
    (call: string -> TargetPreview -> Async<Result<ApplyResult, string>>)
    (preview: TargetPreview)
    : Cmd<Msg> =
    Cmd.OfAsync.either
        (fun () -> Retry.command (fun id -> call preview.Month { preview with CommandId = Some id }))
        ()
        TargetsApplied
        (fun ex -> TargetsApplyLost (Retry.failureText ex))

let private applyCmd (preview: TargetPreview) : Cmd<Msg> =
    applyCmdWith (fun month preview -> Api.budget.applyTargets month preview) preview

// Wie `applyCmd` mit Befehls-Id; der Server rechnet relativ, erst die Id verhindert, dass ein zweiter
// Versuch doppelt verschiebt.
let moveCmdWith
    (call: string -> MoveRequest -> Async<Result<ApplyReport, string>>)
    (monthKey: string)
    (request: MoveRequest)
    : Cmd<Msg> =
    Cmd.OfAsync.either
        (fun () -> Retry.command (fun id -> call monthKey { request with CommandId = Some id }))
        ()
        MoveAnswered
        (fun ex -> MoveCallLost (Retry.failureText ex))

let private moveCmd (monthKey: string) (request: MoveRequest) : Cmd<Msg> =
    moveCmdWith (fun month request -> Api.budget.moveMoney month request) monthKey request

// „Rückgängig“ (budgeting-y1kkr, ADR 0099): ein normales Verschieben über `moveMoney`, Auftrag aus `undoRequest` mit der
// Befehls-Id dieser Absicht. Ein zweiter Versuch nach Status 0 trägt dieselbe Id, es geht nie zweimal zurück.
let undoCmdWith
    (call: string -> MoveRequest -> Async<Result<ApplyReport, string>>)
    (sent: SentMove)
    : Cmd<Msg> =
    Cmd.OfAsync.either
        (fun () ->
            Retry.command (fun id ->
                let month, request = undoRequest id sent
                call month request))
        ()
        MoveAnswered
        (fun ex -> MoveCallLost (Retry.failureText ex))

let private undoCmd (sent: SentMove) : Cmd<Msg> =
    undoCmdWith (fun month request -> Api.budget.moveMoney month request) sent

// Ausgleichen (budgeting-q8m4z, ADR 0104): ein Auftrag `assignMany` mit der Befehls-Id dieser Absicht, ein zweiter
// Versuch nach Status 0 trägt dieselbe Id. Jede Antwort trägt die Nummer ihres Aufrufs (`Balance.BalanceCall`).
let assignManyCmdWith
    (call: string -> AssignManyRequest -> Async<Result<ApplyReport, string>>)
    (callNo: int)
    (monthKey: string)
    (request: AssignManyRequest)
    : Cmd<Msg> =
    Cmd.OfAsync.either
        (fun () -> Retry.command (fun id -> call monthKey { request with CommandId = Some id }))
        ()
        (fun result -> BalanceMsg (Components.Budget.Balance.Answered (callNo, result)))
        (fun ex -> BalanceMsg (Components.Budget.Balance.CallLost (callNo, Retry.failureText ex)))

/// Das Rückgängig eines Laufs: derselbe Befehl in die Gegenrichtung, eigene Befehls-Id (`Balance.undoRequest`).
let balanceUndoCmdWith
    (call: string -> AssignManyRequest -> Async<Result<ApplyReport, string>>)
    (callNo: int)
    (run: Components.Budget.Balance.BalanceRun)
    : Cmd<Msg> =
    Cmd.OfAsync.either
        (fun () ->
            Retry.command (fun id ->
                let month, request = Components.Budget.Balance.undoRequest id run
                call month request))
        ()
        (fun result -> BalanceMsg (Components.Budget.Balance.UndoAnswered (callNo, result)))
        (fun ex -> BalanceMsg (Components.Budget.Balance.UndoLost (callNo, Retry.failureText ex)))

/// Die Aufrufe zu den Wirkungen des Sheets. `assignMany` kommt als Lambda, weil schon das Lesen von `Api.budget` den
/// Remoting-Proxy lädt, der unter .NET wirft: so läuft `update` in den Tests, nur der Aufruf nicht.
let balanceCmdsWith
    (assignMany: string -> AssignManyRequest -> Async<Result<ApplyReport, string>>)
    (effects: Components.Budget.Balance.BalanceEffect list)
    : Cmd<Msg> list =
    effects
    |> List.choose (fun effect ->
        match effect with
        | Components.Budget.Balance.SendRun (callNo, month, request) -> Some (assignManyCmdWith assignMany callNo month request)
        | Components.Budget.Balance.SendUndo (callNo, run) -> Some (balanceUndoCmdWith assignMany callNo run)
        | Components.Budget.Balance.MonthStale
        | Components.Budget.Balance.ReportAfterClose _ -> None)

// „decken“ in der Erklärung zur Überziehung (budgeting-hv4t8, ADR 0104): ein Auftrag `assignMany` aus Zu verteilen mit der
// Befehls-Id dieser Absicht, das Rückgängig in die Gegenrichtung mit eigener Id (`Overspent.undoRequest`).
let explanationCmdsWith
    (assignMany: string -> AssignManyRequest -> Async<Result<ApplyReport, string>>)
    (effects: Components.Budget.Overspent.Effect list)
    : Cmd<Msg> list =
    effects
    |> List.choose (fun effect ->
        match effect with
        | Components.Budget.Overspent.SendCover (callNo, month, request) ->
            Some (
                Cmd.OfAsync.either
                    (fun () -> Retry.command (fun id -> assignMany month { request with CommandId = Some id }))
                    ()
                    (fun result -> ExplanationMsg (Components.Budget.Overspent.CoverAnswered (callNo, result)))
                    (fun _ -> ExplanationMsg (Components.Budget.Overspent.CoverCallLost callNo))
            )
        | Components.Budget.Overspent.SendUndo (callNo, run) ->
            Some (
                Cmd.OfAsync.either
                    (fun () ->
                        Retry.command (fun id ->
                            let month, request = Components.Budget.Overspent.undoRequest id run
                            assignMany month request))
                    ()
                    (fun result -> ExplanationMsg (Components.Budget.Overspent.UndoAnswered (callNo, result)))
                    (fun _ -> ExplanationMsg (Components.Budget.Overspent.UndoLost callNo))
            )
        | Components.Budget.Overspent.Reread
        | Components.Budget.Overspent.LineAfterClose _ -> None)

/// Eine Antwort von „decken“, deren Erklärung zu ist, als Meldung am nächsten Platz (am PC als Toast).
let explanationLine (result: Components.Budget.Overspent.CoverResult) : ExternalMsg =
    match result with
    | Components.Budget.Overspent.CoverDone (text, _) -> lineOf LineOk text
    | Components.Budget.Overspent.CoverRefusedLine text -> lineOf LineError text
    | Components.Budget.Overspent.CoverUnclear text -> lineOf LineWarning text

/// Die Antwort an ein geschlossenes Sheet „Minus ausgleichen“ als Meldung (budgeting-vk926): `routeSheetLine` setzt sie
/// in den offenen Inspektor, sonst in die Leiste, am PC als Toast. Die Leiste teilt den Text am ersten „: “
/// (`FeedbackSlot.splitText`): der Erfolg des Rückgängig beginnt mit „Zurückgeholt: “, oben steht dann „Zurückgeholt“,
/// darunter Summe und Zahl der Kategorien.
let balanceLine (result: Components.Budget.Balance.BalanceResult) : ExternalMsg =
    match result with
    | Components.Budget.Balance.ResultDone (text, _) -> lineOf LineOk text
    | Components.Budget.Balance.ResultRefused text -> lineOf LineError text
    | Components.Budget.Balance.ResultUnclear text -> lineOf LineWarning text

// ADR 0078: absolut. Jeder Eintrag der Schlange ist eine eigene Absicht mit eigener Befehls-Id, so setzt
// ein verspäteter zweiter Versuch keinen späteren Wert zurück. Der Ausgang geht an die Schlange.
let assignCmdWith
    (call: string -> AssignRequest -> Async<Result<ApplyReport, string>>)
    (write: AssignWrite)
    : Cmd<Msg> =
    Cmd.OfAsync.either
        (fun () ->
            Retry.command (fun id ->
                call write.Month { CategoryId = write.CategoryId; Assigned = write.Assigned; CommandId = Some id }))
        ()
        AssignAnswered
        (fun ex -> AssignCallLost (Retry.failureText ex))

let private assignCmd (write: AssignWrite) : Cmd<Msg> =
    assignCmdWith (fun month request -> Api.budget.assignMoney month request) write

// Schreibt in BB, mit Befehls-Id wie `applyCmd`. Die Antwort trägt Kategorie und Monat des Aufrufs. Ein
// Aufruf, der auch im zweiten Versuch abbricht, ist keine Ablehnung, er hat eine eigene Nachricht
// (budgeting-r3wq8).
let pauseCallCmdWith
    (call: string -> TargetPauseRequest -> Async<Result<PauseSource option, string>>)
    (onAnswer: Result<PauseSource option, string> -> Msg)
    (onLost: string -> Msg)
    (monthKey: string)
    (request: TargetPauseRequest)
    : Cmd<Msg> =
    Cmd.OfAsync.either
        (fun () -> Retry.command (fun id -> call monthKey { request with CommandId = Some id }))
        ()
        onAnswer
        (fun ex -> onLost (Retry.failureText ex))

/// Pausieren und Aufheben im Inspektor.
let pauseCmdWith
    (call: string -> TargetPauseRequest -> Async<Result<PauseSource option, string>>)
    (monthKey: string)
    (request: TargetPauseRequest)
    : Cmd<Msg> =
    pauseCallCmdWith
        call
        (fun result -> TargetPauseAnswered (request.CategoryId, monthKey, result))
        (fun message -> TargetPauseCallLost (request.CategoryId, monthKey, message))
        monthKey
        request

let private pauseCmd (monthKey: string) (request: TargetPauseRequest) : Cmd<Msg> =
    pauseCmdWith (fun month request -> Api.budget.setTargetPause month request) monthKey request

/// Pausieren und Rückgängig aus der Vorschau Targets anwenden (budgeting-z3we7): die Antwort trägt die Öffnung des
/// Dialogs (`generation`), Monat, Kategorie und Absicht. Jeder Aufruf hat seine eigene Befehls-Id.
let previewPauseCmdWith
    (call: string -> TargetPauseRequest -> Async<Result<PauseSource option, string>>)
    (order: PreviewPauseOrder)
    : Cmd<Msg> =
    let request = order.Request
    pauseCallCmdWith
        call
        (fun result -> PreviewPauseAnswered (order.Generation, order.Month, request.CategoryId, request.Intent, result))
        (fun message -> PreviewPauseCallLost (order.Generation, order.Month, request.CategoryId, request.Intent, message))
        order.Month
        request

let private previewPauseCmd (order: PreviewPauseOrder) : Cmd<Msg> =
    previewPauseCmdWith (fun month request -> Api.budget.setTargetPause month request) order

/// Setzt den Fokus nach einer Antwort im Dialog (`previewPauseFocus`), aber nur, wenn er verloren ist: sein Knopf
/// verschwand und er steht auf `body`. Hat Roman inzwischen etwas anderes fokussiert, bleibt es dort.
let private previewFocusCmd (focus: PreviewFocus option) : Cmd<Msg> =
    match focus with
    | None -> Cmd.none
    | Some focus ->
        // Nach dem nächsten Render: erst dann ist der alte Knopf weg und der neue da.
        Cmd.ofEffect (fun _ ->
            Browser.Dom.window.requestAnimationFrame (fun _ ->
                let active = Browser.Dom.document.activeElement
                if isNull active || obj.ReferenceEquals (active, Browser.Dom.document.body) then
                    match Browser.Dom.document.querySelector (previewFocusSelector focus) with
                    | null -> ()
                    | element -> (element :?> Browser.Types.HTMLElement).focus ())
            |> ignore)

/// Target ändern mit Befehls-Id (budgeting-eh8xe): eine Id je Absicht, nach Status 0 einmal wiederholt
/// (`Retry.command`). Die Antwort trägt Kategorie und Monat des Aufrufs. Ein Aufruf, der auch im zweiten
/// Versuch abbricht, ist keine Ablehnung, er hat eine eigene Nachricht (wie `pauseCmdWith`).
let targetChangeCmdWith
    (call: string -> TargetChangeRequest -> Async<Result<TargetChangeResult, string>>)
    (monthKey: string)
    (request: TargetChangeRequest)
    : Cmd<Msg> =
    Cmd.OfAsync.either
        (fun () -> Retry.command (fun id -> call monthKey { request with CommandId = Some id }))
        ()
        (fun result -> TargetChangeAnswered (request.CategoryId, monthKey, result))
        (fun ex -> TargetChangeCallLost (request.CategoryId, monthKey, Retry.failureText ex))

let private targetChangeCmd (monthKey: string) (request: TargetChangeRequest) : Cmd<Msg> =
    targetChangeCmdWith (fun month request -> Api.budget.changeCategoryTarget month request) monthKey request

/// „Zuletzt verwendet“ lesen. Die Antwort baut der Konstruktor aus `startRecentRead`, er trägt die Nummer der Abfrage:
/// eine ältere Antwort ersetzt keine neuere (budgeting-vk926).
let private recentCmd (answer: Result<System.Guid list, string> -> Msg) : Cmd<Msg> =
    Cmd.OfAsync.either
        (fun () -> Retry.reading Api.budget.getRecentMoveCategories ())
        ()
        answer
        (fun ex -> answer (Error (Retry.failureText ex)))

/// Die allgemeine Historie (budgeting-h7q4v): alle Bewegungen, lesend.
/// Die Antwort trägt die Generation beim Start: eine späte Antwort eines früheren Ladens ersetzt nichts.
let private generalHistoryCmd (generation: int) : Cmd<Msg> =
    Cmd.OfAsync.either
        (fun () -> Retry.reading Api.budget.getBudgetHistory ())
        ()
        (fun result -> GeneralHistoryLoaded (generation, result))
        (fun ex -> GeneralHistoryLoaded (generation, Error (Retry.failureText ex)))

/// Die Seite Targets prüfen (budgeting-q4v8n): die Rohdaten des laufenden Monats, lesend. Die Antwort trägt
/// die Generation beim Start, `answer` wählt zwischen Laden und stillem Neuladen.
let private targetCheckCmd (answer: int * Result<TargetCheckData, string> -> Msg) (generation: int) : Cmd<Msg> =
    Cmd.OfAsync.either
        (fun () -> Retry.reading Api.budget.getTargetCheck ())
        ()
        (fun result -> answer (generation, result))
        (fun ex -> answer (generation, Error (Retry.failureText ex)))

/// Das Feld Targets prüfen der Leiste (budgeting-m3x7f): dieselben Rohdaten im Hintergrund, mit der Generation beim Start.
let private monthStartCheckCmd (generation: int) : Cmd<Msg> =
    Cmd.OfAsync.either
        (fun () -> Retry.reading Api.budget.getTargetCheck ())
        ()
        (fun result -> MonthStartCheckLoaded (generation, result))
        (fun ex -> MonthStartCheckLoaded (generation, Error (Retry.failureText ex)))

/// Die Leiste beginnt eine neue Prüfung (Generation zählt hoch, der geladene Stand bleibt bis zur Antwort) und holt sie.
let private rereadMonthStartCheck (model: Model) : Model * Cmd<Msg> =
    let checking = beginMonthStartCheck model
    checking, monthStartCheckCmd checking.MonthStartCheckGeneration

/// "Ausblenden" an der Leiste auf dem Server festhalten.
let hideMonthStartCmdWith (call: string -> Async<Result<unit, string>>) (month: string) : Cmd<Msg> =
    Cmd.OfAsync.either
        call
        month
        MonthStartHideAnswered
        (fun ex -> MonthStartHideLost (Retry.failureText ex))

let private hideMonthStartCmd (month: string) : Cmd<Msg> =
    hideMonthStartCmdWith (fun key -> Api.budget.hideMonthStart key) month

/// Ein Übergang, der einen Target-Aufruf starten kann (Tab und Seite Targets prüfen): mit Auftrag geht er los.
let private sendTargetChange (model: Model, request: (string * TargetChangeRequest) option) : Model * Cmd<Msg> * ExternalMsg =
    match request with
    | Some (monthKey, request) -> model, targetChangeCmd monthKey request, NoOp
    | None -> model, Cmd.none, NoOp

/// Das Neulesen der Prüfung nach einer Target-Antwort oder einem Abbruch (`CheckRead`), mit ihrer Generation.
let private checkReadCmd (read: CheckRead option) (model: Model) : Cmd<Msg> =
    match read with
    | Some CheckLoad -> targetCheckCmd TargetCheckLoaded model.TargetCheck.Generation
    | Some CheckQuietReload -> targetCheckCmd TargetCheckReloaded model.TargetCheck.Generation
    | None -> Cmd.none

/// Setzt die Rückmeldung einer Target-Antwort an ihren Ort (Regel R3, budgeting-sx9v5): in die Zeile auf Targets prüfen
/// oder in die Zeile im Sheet bzw. die Leiste. Ist die Seite Targets prüfen verlassen oder die Zeile dort nicht zu sehen
/// (Prüfung lädt, Gruppe zu), steht eine Ablehnung oder ein unklarer Ausgang auch von dort an diesem zweiten Ort
/// (budgeting-nv1td). `before`: das Modell vor der Antwort.
let private placeTargetFeedback (categoryId: System.Guid) (before: Model) (model: Model) (feedback: TargetFeedback) : Model * ExternalMsg =
    match feedback with
    | NoFeedback -> model, NoOp
    | InCheckRow (tone, text) when tone = LineOk || (model.OnPage = TargetCheckShown && checkRowShown categoryId before) ->
        noteInCheckRow categoryId (tone, text) before model, NoOp
    | InCheckRow (tone, text)
    | FeedbackLine (tone, text) -> model, lineOf tone text |> aboutCategory (Some categoryId)

/// Startet den Kopf der Schlange, wenn keiner läuft.
let private flushAssign (model: Model) : Model * Cmd<Msg> =
    match startNextAssign model with
    | model', Some write -> model', assignCmd write
    | model', None -> model', Cmd.none

/// Die Meldung, wenn „Übernehmen“ scheitert, während die Budget-Seite verlassen ist (budgeting-nv1td): den Dialog sieht
/// dann niemand. Beim Wiederkommen steht er noch da. Ein Erfolg meldet nichts.
let private applyAwayLine (result: Result<ApplyResult, ApplyFailure>) (model: Model) : ExternalMsg =
    match result with
    | _ when model.OnPage = BudgetPageShown -> NoOp
    | Ok (Applied _) -> NoOp
    | Ok (PreviewChanged _) -> lineOf LineWarning "Targets nicht angewendet: Der Stand hat sich geändert. Im Budget prüfen."
    | Error (ApplyRefused message) -> lineOf LineError $"Targets nicht angewendet: {message}"
    | Error ApplyLost ->
        lineOf LineWarning "Ob Targets angewendet wurden, ist unklar: keine Antwort vom Server. Im Budget prüfen."

/// Nach einer Bewegung oder Zuweisung: Monat neu lesen, ohne `Loading`. Die Liste bleibt stehen, die
/// Zeilen springen nicht nach oben, und die neuen Beträge erscheinen, sobald sie da sind. Scheitert es,
/// bleibt die Liste auch stehen (`applyReloaded`).
let private reloadCmd (model: Model) : Cmd<Msg> = monthCmd QuietReread model

/// Liest den Monat so, wie `rereadMonth` es verlangt (`rereadAnswer`).
let private rereadCmd (reread: MonthReread) (model: Model) : Cmd<Msg> = monthCmd reread model

/// Die Antwort auf eine Schreibung: der Monat, wenn sie die letzte war, und der Rahmen, wenn das
/// Fenster gewachsen sein kann.
let private afterAnswer (reload: bool) (frameDue: bool) (model: Model) : Cmd<Msg> =
    Cmd.batch [ (if reload then reloadCmd model else Cmd.none); frameRefreshCmd frameDue ]

let private frameDueAfterAnswer (result: Result<ApplyReport, string>) (model: Model) : bool =
    match result with
    | Ok report -> frameDueAfterReport report model
    | Error _ -> false

/// Die Abfrage der Tab-Daten. Die Antwort trägt die Generation der Anfrage (`entriesRequestAnswer`,
/// `historyRequestAnswer`).
let private tabDataCmd (request: TabRequest) : Cmd<Msg> =
    let query : CategoryMonthQuery = { CategoryId = request.CategoryId; Month = request.Month }
    match request.Tab with
    | HistoryTab ->
        let answer = historyRequestAnswer request
        Cmd.OfAsync.either
            (fun q -> Retry.reading Api.budget.getCategoryHistory q)
            query
            answer
            (fun ex -> answer (Error (Retry.failureText ex)))
    | EntriesTab
    | MoneyTab
    | TargetTab ->
        let answer = entriesRequestAnswer request
        Cmd.OfAsync.either
            (fun q -> Retry.reading Api.ledger.getCategoryMonthEntries q)
            query
            answer
            (fun ex -> answer (Error (Retry.failureText ex)))

/// Holt die Daten des sichtbaren Tabs, wenn der Übergang sie fällig gemacht hat (`tabDataDue`).
let private withTabData (model: Model) : Model * Cmd<Msg> =
    match requestTabData model with
    | model', Some request -> model', tabDataCmd request
    | model', None -> model', Cmd.none

/// Nach einer Bewegung (Zuweisen, Holen, Abgeben, Targets anwenden): Die Historie ist
/// wieder fällig (`historyAfterMovement`). Steht sie im sichtbaren Tab, kommt sie still neu, sonst,
/// sobald ihr Tab zu sehen ist. Laufende Buchungen bleiben.
let private afterMovement (model: Model, cmd: Cmd<Msg>, external: ExternalMsg) : Model * Cmd<Msg> * ExternalMsg =
    let reread, quiet = historyAfterMovement model
    let fetched, fetch = withTabData reread
    fetched, Cmd.batch [ cmd; (quiet |> Option.map tabDataCmd |> Option.defaultValue Cmd.none); fetch ], external

/// Nach einer Antwort auf Pausieren oder Aufheben (auch einem Abbruch): den Monat neu lesen, wenn
/// `reread` es verlangt, und die Historie ist wieder fällig, wenn die Antwort der gezeigten Kategorie gilt.
let private afterPauseAnswered
    (categoryId: System.Guid)
    (month: string)
    (reread: bool)
    (model: Model, external: ExternalMsg)
    : Model * Cmd<Msg> * ExternalMsg =
    let rereading, cmd =
        if reread then
            let rereading, how = rereadMonth model
            rereading, rereadCmd how rereading
        else
            model, Cmd.none
    if pauseAnswerShown categoryId month rereading then afterMovement (rereading, cmd, external)
    else rereading, cmd, external

/// Nach einer Antwort auf Target ändern (auch einem Abbruch): bei `reread` still neu lesen, bis dahin ist der
/// Fehlbetrag-Knopf gesperrt; gilt die Antwort der gezeigten Kategorie (`shown`), ist die Historie wieder fällig.
let private afterTargetAnswer (shown: bool) (reread: bool) (model: Model, external: ExternalMsg) : Model * Cmd<Msg> * ExternalMsg =
    if reread then
        let rereading, how = rereadMonth model
        let cmd = rereadCmd how rereading
        if shown then afterMovement (rereading, cmd, external) else rereading, cmd, external
    else
        model, Cmd.none, external

/// `afterMovement` nur, wenn die Antwort den Monat neu liest: In der Zuweisungs-Schlange ist das die
/// letzte Antwort, eine abgelehnte Verschiebung ändert nichts.
let private afterMovementWhen (reload: bool) (model: Model, cmd: Cmd<Msg>, external: ExternalMsg) : Model * Cmd<Msg> * ExternalMsg =
    if reload then afterMovement (model, cmd, external) else model, cmd, external

/// Was das Sheet „Minus ausgleichen“ braucht: der Monat nur, wenn er geladen ist (ohne ihn wirken nur Antworten), und
/// die Nummer für den nächsten Aufruf.
let private balanceContext (model: Model) : Components.Budget.Balance.BalanceContext =
    { Month = (match model.Month with Success month -> Some month | _ -> None)
      Fresh = monthIsFresh model
      Recent = (match model.RecentCounterparts with Success ids -> ids | _ -> [])
      NextCall = model.BalanceCalls + 1 }

/// Öffnet das Sheet „Minus ausgleichen“ (budgeting-q8m4z): nur bei Zu verteilen unter 0 im gezeigten Monat und nicht
/// während eines Monatswechsels. Der Inspektor schließt, „Zuletzt verwendet“ wird neu gelesen.
/// Öffnet es, kommt der Antwort-Konstruktor der neuen Abfrage „Zuletzt verwendet“ mit (`startRecentRead`).
let openBalance (model: Model) : Model * (Result<System.Guid list, string> -> Msg) option =
    match model.Month with
    | Success month when month.ToBeBudgeted.Amount < 0m && not (monthChanging model) ->
        let requested, answer = startRecentRead model
        { requested with
            Balance = Some (Components.Budget.Balance.openSheet month.Month)
            Selected = None },
        Some answer
    | _ -> model, None

/// Schließt die Nachricht das Sheet „Minus ausgleichen“? Monatswechsel, Verlassen der Seite und jeder Weg, der den
/// Inspektor oder eine andere Ansicht öffnet.
let closesBalance (msg: Msg) : bool =
    match msg with
    | SelectMonth _
    | SelectCategory _
    | CategoryRowClicked _
    | NeedsYouCategoryClicked _
    | StepCategory _
    | PageLeft
    | CoverOverdrawn _
    | OpenGeneralHistory
    | OpenTargetCheck
    | OpenTargets
    | EnterWithAction _ -> true
    | _ -> false

/// Schließt die Nachricht die Erklärung zur Überziehung? Wie „Minus ausgleichen“ und dazu jeder Weg aus der Erklärung
/// heraus (Ursache, „Zum <Vormonat> ›“) und das Öffnen von „Minus ausgleichen“.
let closesExplanation (msg: Msg) : bool =
    closesBalance msg
    || (match msg with
        | CloseExplanation
        | CauseClicked _
        | ExplanationGoToMonth _
        | OpenBalance
        | OpenCategoryAdmin -> true
        | _ -> false)

/// Startet die Nachricht einen Aufruf von `assignMany`?
let private startsAssignMany (msg: Msg) (model: Model) : bool =
    match msg with
    | BalanceMsg inner -> Components.Budget.Balance.startsCall model.Balance inner
    | ExplanationMsg inner -> Components.Budget.Overspent.startsCall inner
    | _ -> false

/// Der laufende Aufruf nach einer Antwort: frei gibt ihn nur die Antwort mit seiner Nummer, auch wenn das Sheet
/// inzwischen zu ist.
let private pendingAfter (answer: (int * Result<ApplyReport, string> option) option) (pending: AssignManyCall option) : AssignManyCall option =
    match answer with
    | Some (call, _) when pending |> Option.exists (fun p -> p.Number = call) -> None
    | _ -> pending

/// Der neue laufende Aufruf: an den Monat des Sheets oder der Erklärung, ohne sie an den gezeigten.
let private sentCall (number: int) (sheetMonth: string option) (model: Model) : AssignManyCall =
    { Number = number; ForMonth = sheetMonth |> Option.orElse (shownMonth model) |> Option.defaultValue "" }

/// Was die Antwort eines `assignMany` sofort am Monat ändert (budgeting-tzvbs): ein Bericht steht mit seinen geschriebenen
/// Zeilen da, bevor das Neu-Lesen startet, auch bei geschlossenem Sheet. Sonst nähme die nächste absolute Zuweisung ihn
/// zurück (ADR 0078 Punkt 5). Nach einem Abbruch ist der Monat des Aufrufs unklar, ein anderer gezeigter Monat nicht
/// (Review-Fund budgeting-tzvbs). `pending`: der laufende Aufruf vor der Antwort. Gehört die Antwort zu keinem
/// laufenden Aufruf, gilt der gezeigte Monat als unklar.
let private settleAssignMany
    (answer: (int * Result<ApplyReport, string> option) option)
    (pending: AssignManyCall option)
    (model: Model)
    : Model =
    match answer with
    | Some (_, Some (Ok report)) -> withReport report model
    | Some (call, None) ->
        match pending with
        | Some p when p.Number = call && shownMonth model <> Some p.ForMonth -> model
        | _ -> { model with Freshness = MonthUnclear }
    | Some (_, Some (Error _))
    | None -> model

/// Ein Klick auf eine Ursache (budgeting-hv4t8): ohne Kategorie ins Kassenbuch, eine Kategorie der Liste wählen mit Tab
/// Geld im Modus Zuweisen wie „Braucht dich“ (liegt sie im Vormonat, erst die Auswahl, dann der Monatswechsel; die Auswahl
/// bleibt beim Wechsel stehen), eine gelöschte tut nichts.
let private causeClicked (target: Components.Budget.Overspent.CauseTarget) (model: Model) : Model * Cmd<Msg> * ExternalMsg =
    match target with
    | Components.Budget.Overspent.UncategorizedInLedger month -> model, Cmd.none, ShowUncategorizedInLedger month
    | Components.Budget.Overspent.DeletedCategory -> model, Cmd.none, NoOp
    | Components.Budget.Overspent.CategoryInMonth (categoryId, month) ->
        let selected = Components.Budget.PanelOverview.selectNeedsYouCategory categoryId model
        if shownMonth model = Some month then
            let model', cmd = withTabData selected
            model', cmd, NoOp
        else
            match select month selected with
            | model', true -> { model' with StaleAmounts = None }, loadCmd model', NoOp
            | model', false -> model', Cmd.none, NoOp

/// Ein Eintrag aus „Zu tun“ (ledger-s1weh) betritt die Seite von vorn, beim laufenden Monat: Eine anstehende Rückkehr
/// (Kassenbuch, allgemeine Historie, Targets prüfen) gilt nicht mehr, so nimmt `enterPage` den Weg `FreshEntry`. Antworten
/// auf Abfragen von vor dem Tipp zählen ab jetzt nicht mehr und verbrauchen den Eintrag nicht.
let enterWithAction (action: EntryAction) (model: Model) : Model =
    requestMonth
        { model with
            EntryAction = Some action
            ChosenMonth = None
            Selected = model.Selected |> Option.map (fun s -> { s with ReturnPending = false })
            GeneralHistory = { model.GeneralHistory with ReturnPending = false }
            TargetCheck = { model.TargetCheck with ReturnPending = false } }

/// Der Eintrag aus „Zu tun“ (ledger-s1weh), sobald der Monat frisch gelesen ist: die Kategorie im Tab Geld mit
/// Holen (die Vorbelegung ist das Minus), der Dialog Targets anwenden oder die Erklärung zur Überziehung. Er wird einmal
/// verbraucht und wirkt nur im laufenden Monat; zeigt die Seite einen anderen, verfällt er ohne Wirkung.
let takeEntryAction (model: Model) : Model * Cmd<Msg> =
    match model.EntryAction, model.Month with
    | Some action, Success _ when model.Freshness = MonthRead && not (monthChanging model) ->
        let cleared = { model with EntryAction = None }
        if shownMonthKind cleared <> Some CurrentMonth then
            cleared, Cmd.none
        else
            match action with
            | CoverFromOverview categoryId ->
                selectCategory categoryId { cleared with Tab = MoneyTab } |> syncMoneyTab |> switchMode TakeMode |> withTabData
            | OpenPinnedFromOverview categoryId
            | OpenFromFactsheet categoryId ->
                selectCategory categoryId { cleared with Tab = MoneyTab } |> syncMoneyTab |> withTabData
            | BalanceFromOverview ->
                match openBalance cleared with
                | opened, Some answer -> opened, recentCmd answer
                | opened, None -> opened, Cmd.none
            | CoverAllFromOverview ->
                let case =
                    RemoteData.toOption cleared.Month
                    |> Option.bind (fun month -> Components.Budget.Overspent.overspentCase month.Month month)
                match case, shownMonth cleared with
                // Der Inspektor schließt wie bei „Minus ausgleichen“, am Handy lägen sonst zwei Sheets übereinander.
                | Some (Components.Budget.Overspent.OpenInCurrent _), Some month ->
                    { cleared with
                        Explanation = Some (Components.Budget.Overspent.openExplanation month)
                        Selected = None },
                    Cmd.none
                | _ -> cleared, Cmd.none
            | ApplyTargetsFromOverview ->
                match openTargets cleared, shownMonth cleared with
                | (opened, true), Some month -> opened, previewCmd month opened.TargetsPreviewGeneration
                | (opened, _), _ -> opened, Cmd.none
    | _ -> model, Cmd.none

/// Nach einer Antwort auf eine Abfrage des Monats. Die Antwort auf die laufende Abfrage (`counts`) verbraucht den
/// Eintrag, auch wenn sie scheitert: sonst spränge er beim nächsten Laden ungefragt auf. Eine verworfene Antwort älterer
/// Generation lässt ihn liegen.
let private answerEntryAction (counts: bool) (model: Model) : Model * Cmd<Msg> =
    let acted, cmd = takeEntryAction model
    (if counts then { acted with EntryAction = None } else acted), cmd

/// Merkt sich, wann der gezeigte Monat gelesen wurde (`MonthLoadedAt`), nach der Uhr, also nicht rein. Eine überholte oder gescheiterte Antwort zählt nicht.
let private stampMonth (generation: int) (result: Result<BudgetMonth, string>) (model: Model) : Model =
    if generation = model.MonthGeneration && Result.isOk result then { model with MonthLoadedAt = Some System.DateTime.Now }
    else model

/// Ein einziges `match` ohne Sammelzweig: eine neue Nachricht ohne Zweig meldet der Compiler.
let rec private transition (msg: Msg) (model: Model) : Model * Cmd<Msg> * ExternalMsg =
    let quiet (model': Model, cmd: Cmd<Msg>) = model', cmd, NoOp
    match msg with
    | PageEntered ->
        // Das Feld Targets prüfen der Leiste liest bei jedem Betreten neu: nach einem Schreiben auf der Seite Targets
        // prüfen stimmt die Zahl so bei der Rückkehr.
        let checking, checkCmd = rereadMonthStartCheck model
        match enterPage checking with
        | model', FreshEntry ->
            // Ein geladener laufender Monat bleibt stehen und wird still neu gelesen (budgeting-vksa6), sonst `Loading`.
            match enterMonthRequest model' with
            | entered, Some request -> entered, Cmd.batch [ monthRequestCmd request; frameCmd (); checkCmd ], NoOp
            | entered, None -> entered, Cmd.batch [ frameCmd (); checkCmd ], NoOp
        | model', KeptPage ->
            let rereading, reread = rereadMonth model'
            let withRequest, tabDataCmd = withTabData rereading
            withRequest, Cmd.batch [ rereadCmd reread withRequest; tabDataCmd; checkCmd ], NoOp
    | QuietReloadRequested ->
        match model.Month with
        // Lädt der Monat gerade, ist seine Antwort frisch.
        | NotAsked
        | Loading -> model, Cmd.none, NoOp
        | Success _
        | Failure _ ->
            // Der Rahmen bringt nach dem Monatsersten den neuen Monat.
            let rereading, how = rereadMonth model
            rereading, Cmd.batch [ rereadCmd how rereading; frameRefreshCmd true ], NoOp
    | Load -> beginLoad model, frameCmd (), NoOp
    | FrameLoaded result ->
        match applyFrameLoaded result model with
        | model', MonthFollows -> model', loadCmd model', NoOp
        // Ein geladener Monat bleibt stehen, sein Lesen läuft schon (budgeting-vksa6): der Eintrag aus „Zu tun“ wartet
        // auf dessen Antwort.
        | model', MonthKept -> model', Cmd.none, NoOp
        // Ohne Rahmen kommt kein Monat: der Eintrag aus „Zu tun“ verfällt, statt nach „Wiederholen“ aufzuspringen.
        | model', NoMonth -> { model' with EntryAction = None }, Cmd.none, NoOp
    | FrameRefreshed result ->
        // Der Monat rückt weiter: Die Eingabe gilt dem alten und wird wie beim Verlassen gesichert.
        let left, outcome = if frameMovesMonth result model then leaveInspector model else model, NothingOpen
        match applyFrameRefreshed result left with
        | model', true -> model', loadCmd model', leaveLine outcome |> aboutCategory (entryCategory model)
        | model', false -> model', Cmd.none, NoOp
    | SelectMonth month ->
        match select month model with
        // Der Monatswechsel liest den Monat ohnehin neu: der Hinweis „Beträge nicht neu gelesen“ gilt dem alten.
        | model', true -> { model' with StaleAmounts = None }, loadCmd model', NoOp
        | model', false -> model', Cmd.none, NoOp
    // `CategoryRowClicked` kommt hier nicht an: `update` übersetzt ihn vorher (`rowClickMsg`).
    | SelectCategory categoryId
    | CategoryRowClicked categoryId -> quiet (withTabData (selectCategory categoryId model))
    | NeedsYouCategoryClicked categoryId ->
        quiet (withTabData (Components.Budget.PanelOverview.selectNeedsYouCategory categoryId model))
    | StepCategory direction -> quiet (withTabData (stepSelection direction model))
    | PageKeyPressed action -> quiet (withTabData (applyPageKey action model))
    | SelectInspectorTab tab -> quiet (withTabData { model with Tab = tab })
    | CloseInspector
    | ReturnAbandoned -> { model with Selected = None }, Cmd.none, NoOp
    | PageLeft ->
        leaveMonthStart { model with OnPage = OtherPageShown; EntryAction = None }, Cmd.none, NoOp
    | OpenGeneralHistory -> openGeneralHistory model, Cmd.none, ShowGeneralHistory
    | OpenCategoryAdmin -> model, Cmd.none, ShowCategoryAdmin
    | RereadStale ->
        match startStaleReread model with
        | model', reread, frame ->
            let monthRead = reread |> Option.map (fun how -> rereadCmd how model') |> Option.defaultValue Cmd.none
            model', Cmd.batch [ monthRead; frameRefreshCmd frame ], NoOp
    | RereadStaleHistory ->
        match startStaleHistoryReread model with
        | model', Some request -> model', tabDataCmd request, NoOp
        | model', None -> model', Cmd.none, NoOp
    | AvailableFlashEnded count ->
        if model.AvailableFlash.Count = count then { model with AvailableFlash = { model.AvailableFlash with On = false } }, Cmd.none, NoOp
        else model, Cmd.none, NoOp
    | CategoryAdminMsg inner ->
        let admin, cmd, external = Components.Budget.Categories.update inner model.CategoryAdmin
        let outward =
            match external with
            | Components.Budget.Categories.NoOp -> NoOp
            | Components.Budget.Categories.ShowToast (message, toastType) -> ShowToast (message, toastType)
            | Components.Budget.Categories.BackToBudget -> ShowBudgetPage
        { model with CategoryAdmin = admin }, Cmd.map CategoryAdminMsg cmd, outward
    | GeneralHistoryEntered ->
        let entered = enterGeneralHistory model
        entered, generalHistoryCmd entered.GeneralHistory.Generation, NoOp
    | RetryGeneralHistory ->
        let retried = retryGeneralHistory model
        retried, generalHistoryCmd retried.GeneralHistory.Generation, NoOp
    | GeneralHistoryLoaded (generation, result) -> applyGeneralHistoryLoaded generation result model, Cmd.none, NoOp
    | OpenRunFilterChoice -> openRunFilterChoice model, Cmd.none, NoOp
    | CloseRunFilterChoice -> closeRunFilterChoice model, Cmd.none, NoOp
    | SelectRunFilter filter -> selectRunFilter filter model, Cmd.none, NoOp
    | ToggleRun runId -> toggleRun runId model, Cmd.none, NoOp
    | LeaveGeneralHistory -> model, Cmd.none, leaveGeneralHistory model
    | GeneralHistoryAbandoned -> abandonGeneralHistory model, Cmd.none, NoOp
    | SwitchMoneyMode mode -> switchMode mode model, Cmd.none, NoOp
    | AssignTextChanged text -> typeAssign text model, Cmd.none, NoOp
    | AssignStepped delta -> stepAssign delta model, Cmd.none, NoOp
    | AssignFieldLeft -> saveEntry model, Cmd.none, NoOp
    | AssignDiscarded -> discardEntry model, Cmd.none, NoOp
    | CoverMissing ->
        match (if canCover model then confirmMissing model else model, None) with
        | model', Some (monthKey, request) ->
            let external =
                if coverDropsEntry model then lineOf LineWarning coverDroppedEntryText else NoOp
            model', moveCmd monthKey request, external
        | model', None -> model', Cmd.none, NoOp
    | AssignAnswered result ->
        let model', external, reload = applyAssignAnswered result model
        let external = aboutCategory (runningAssignCategory model) external
        afterMovementWhen reload (model', afterAnswer reload (frameDueAfterAnswer result model) model', external)
    | AssignCallLost message ->
        let model', external, reload = applyAssignCallLost message model
        let external = aboutCategory (runningAssignCategory model) external
        afterMovementWhen reload (model', afterAnswer reload (frameDueAfterLostCall model) model', external)
    | TransferAmountChanged text -> updateTransfer (fun f -> { f with AmountInput = Some text }) model, Cmd.none, NoOp
    | TransferAmountReset -> updateTransfer (fun f -> { f with AmountInput = None }) model, Cmd.none, NoOp
    | OpenPicker ->
        if inspectorBusy model then
            model, Cmd.none, NoOp
        else
            let requested, answer = startRecentRead model
            updateTransfer (fun f -> { f with PickerOpen = true }) requested, recentCmd answer, NoOp
    | ClosePicker -> updateTransfer (fun f -> { f with PickerOpen = false }) model, Cmd.none, NoOp
    | PickCounterpart side ->
        updateTransfer (fun f -> { f with Counterpart = Some side; PickerOpen = false }) model, Cmd.none, NoOp
    | RecentCounterpartsLoaded (generation, result) -> applyRecentCounterparts generation result model, Cmd.none, NoOp
    | ConfirmTransfer ->
        match (if canSend model then confirmTransfer model else model, None) with
        | model', Some (monthKey, request) -> model', moveCmd monthKey request, NoOp
        | model', None -> model', Cmd.none, NoOp
    | UndoMove ->
        match (if canSend model then confirmUndo model else model, None) with
        | model', Some sent -> model', undoCmd sent, NoOp
        | model', None -> model', Cmd.none, NoOp
    | LoadCategoryEntries -> quiet (withTabData (resetTab EntriesTab model))
    | CategoryEntriesLoaded (generation, result) -> applyCategoryEntries generation result model, Cmd.none, NoOp
    | LoadCategoryHistory -> quiet (withTabData (resetTab HistoryTab model))
    | CategoryHistoryLoaded (generation, result) -> applyCategoryHistory generation result model, Cmd.none, NoOp
    | CategoryHistoryReloaded (generation, result) -> applyCategoryHistoryReloaded generation result model, Cmd.none, NoOp
    | CategorySearchChanged search -> { model with CategorySearch = search }, Cmd.none, NoOp
    | ClearCategorySearch -> { model with CategorySearch = "" }, Cmd.none, NoOp
    | SelectFilter filter -> { model with Filter = filter }, Cmd.none, NoOp
    | ToggleGroup name -> toggleGroup name model, Cmd.none, NoOp
    | EnterWithFilter filter -> { model with EntryFilter = Some filter }, Cmd.none, NoOp
    | EnterWithAction action -> enterWithAction action model, Cmd.none, NoOp
    | Loaded (generation, result) ->
        let loaded, tabCmd = withTabData (applyLoaded generation result (stampMonth generation result model))
        let acted, actionCmd = answerEntryAction (generation = model.MonthGeneration) loaded
        acted, Cmd.batch [ tabCmd; actionCmd ], NoOp
    | OpenTargets ->
        match openTargets model, shownMonth model with
        | (model', true), Some month -> model', previewCmd month model'.TargetsPreviewGeneration, NoOp
        | (model', _), _ -> model', Cmd.none, NoOp
    | PreviewLoaded (month, generation, result) -> applyPreviewLoaded month generation result model, Cmd.none, NoOp
    | ToggleTargetLine categoryId -> toggleTargetLine categoryId model, Cmd.none, NoOp
    | ToggleMonthStart -> toggleMonthStart model, Cmd.none, NoOp
    | HideMonthStart ->
        match hideMonthStart model with
        | model', Some month -> model', hideMonthStartCmd month, NoOp
        | model', None -> model', Cmd.none, NoOp
    | MonthStartHideAnswered (Ok ()) -> model, Cmd.none, NoOp
    // Auf dieser Seite bleibt die Leiste ausgeblendet; auf einem anderen Gerät stünde sie wieder. Der Server meldet den
    // ganzen Satz („Ausblenden nicht gespeichert.“).
    | MonthStartHideAnswered (Error message) -> model, Cmd.none, ShowToast (message, ToastError)
    | MonthStartHideLost message ->
        model, Cmd.none, ShowToast ($"Ob das Ausblenden gespeichert ist, ist unklar: {message.TrimEnd '.'}.", ToastWarning)
    | CoverOverdrawn panel -> quiet (withTabData (coverOverdrawn panel model))
    | MonthStartCheckLoaded (generation, result) -> applyMonthStartCheck generation result model, Cmd.none, NoOp
    | ConfirmTargets ->
        match confirmTargets model with
        | model', Some preview -> model', applyCmd preview, NoOp
        | model', None -> model', Cmd.none, NoOp
    | TargetsApplied result ->
        let applied = applyApplied result model
        let external = applyAwayLine (result |> Result.mapError ApplyRefused) model
        // Nur ein angewendeter Lauf bewegt Geld. Ein Probelauf ändert nichts, und eine Ablehnung schrieb nichts: der
        // Dialog zeigt sie rot über „Schließen“ (`applyFailureLine`), die Historie bleibt, wie sie ist.
        match result with
        | Ok (Applied report) -> afterMovement (applied, frameRefreshCmd (frameDueAfterReport report model), external)
        | Ok (PreviewChanged _) -> applied, Cmd.none, external
        | Error _ -> applied, frameRefreshCmd (frameDueAfterLostCall model), external
    | TargetsApplyLost _ ->
        applyLost model, frameRefreshCmd (frameDueAfterLostCall model), applyAwayLine (Error ApplyLost) model
    | CloseTargets ->
        match closeTargets model with
        | model', Some reread -> model', rereadCmd reread model', NoOp
        | model', None -> model', Cmd.none, NoOp
    | OpenEntryInLedger entryId -> leaveForEntry model, Cmd.none, JumpToEntry entryId
    | SetTargetPause intent ->
        match startPause intent model with
        | model', Some (monthKey, request) -> model', pauseCmd monthKey request, NoOp
        | model', None -> model', Cmd.none, NoOp
    | TargetPauseAnswered (categoryId, month, result) ->
        let started = pauseStartGeneration categoryId month model
        let answered = applyPauseAnswered categoryId month result model
        match result with
        | Error message ->
            // Rot in der Zeile über dem Hauptknopf des Tabs, bei geschlossenem Sheet in der Leiste (budgeting-gtrgk,
            // budgeting-kyxjj: eine Meldung je Sheet, auch wenn der Pause-Knopf im offenen Tab steht).
            answered, Cmd.none, lineOf LineError (pauseRejectedText message) |> aboutCategory (Some categoryId)
        | Ok _ ->
            // Ein Lesen, das die Pause verpasst haben kann, nähme sie zurück: dann noch einmal lesen.
            afterPauseAnswered categoryId month (pauseNeedsReread month started answered) (answered, NoOp)
    | TargetPauseCallLost (categoryId, month, message) ->
        let reread = pauseCallLostRereads month model
        let lost = applyPauseCallLost categoryId month model
        // Die Meldung steht in der Zeile im Sheet oder in der Leiste. Der Monat wird still neu gelesen, wenn er gewählt
        // ist (`pauseCallLostRereads`).
        let external = lineOf LineWarning (pauseCallLostText reread message) |> aboutCategory (Some categoryId)
        afterPauseAnswered categoryId month reread (lost, external)
    | PausePreviewLine categoryId ->
        match startPreviewPause categoryId model with
        | model', Some order -> model', previewPauseCmd order, NoOp
        | model', None -> model', Cmd.none, NoOp
    | UndoPreviewPause ->
        match startPreviewLift model with
        | model', Some order -> model', previewPauseCmd order, NoOp
        | model', None -> model', Cmd.none, NoOp
    | PreviewPauseAnswered (generation, month, categoryId, intent, result) ->
        let started = pauseStartGeneration categoryId month model
        let inDialog = previewAnswerInDialog generation categoryId intent model
        let answered = applyPreviewPauseAnswered generation month categoryId intent result model
        let focus = previewFocusCmd (previewPauseFocus inDialog categoryId intent (Some result))
        // Im Dialog steht ein Fehlschlag an der Zeile. Sieht ihn dort niemand (Dialog geschlossen oder neu geöffnet, Seite
        // verlassen), meldet er sich wie im Inspektor in der Zeile im Sheet oder in der Leiste.
        let external =
            match previewPauseAwayText intent result with
            | Some text when not (inDialog && model.OnPage = BudgetPageShown) ->
                lineOf LineError text |> aboutCategory (Some categoryId)
            | _ -> NoOp
        match result with
        | Error _ -> answered, focus, external
        | Ok _ ->
            let model', cmd, external =
                afterPauseAnswered categoryId month (pauseNeedsReread month started answered) (answered, external)
            model', Cmd.batch [ cmd; focus ], external
    | PreviewPauseCallLost (generation, month, categoryId, intent, message) ->
        let inDialog = previewAnswerInDialog generation categoryId intent model
        let reread = pauseCallLostRereads month model
        let lost = applyPreviewPauseCallLost generation month categoryId intent reread message model
        let external =
            if inDialog && model.OnPage = BudgetPageShown then NoOp
            else lineOf LineWarning (previewPauseLostAwayText intent reread message) |> aboutCategory (Some categoryId)
        let model', cmd, external = afterPauseAnswered categoryId month reread (lost, external)
        model', Cmd.batch [ cmd; previewFocusCmd (previewPauseFocus inDialog categoryId intent None) ], external
    | TargetAmountChanged text -> typeTargetAmount text model, Cmd.none, NoOp
    | TargetDateChanged entry -> typeTargetDate entry model, Cmd.none, NoOp
    | TargetRhythmChanged frequency -> chooseTargetRhythm frequency model, Cmd.none, NoOp
    | TargetSetAsideChanged setAside -> chooseTargetSetAside setAside model, Cmd.none, NoOp
    | TargetWeekdayChanged day -> chooseTargetWeekday day model, Cmd.none, NoOp
    | OpenTargetWeekdayChoice -> openTargetWeekdayChoice model, Cmd.none, NoOp
    | CloseTargetWeekdayChoice -> closeTargetWeekdayChoice model, Cmd.none, NoOp
    | SaveTarget -> sendTargetChange (startTargetSave model)
    | ConfirmTargetChange -> sendTargetChange (confirmTargetChange model)
    | CancelTargetChange -> cancelTargetChange model, Cmd.none, NoOp
    | AskRemoveTarget -> askRemoveTarget model, Cmd.none, NoOp
    | CancelRemoveTarget -> cancelRemoveTarget model, Cmd.none, NoOp
    | ConfirmRemoveTarget -> sendTargetChange (startTargetRemove model)
    | TargetChangeAnswered (categoryId, month, result) ->
        // Die Herkunft entscheidet, welches Formular die Antwort einnimmt und wo eine Meldung steht
        // (budgeting-q4v8n). Das Target setzt jede Antwort, im geladenen Monat und auf der Seite Targets prüfen.
        let origin = targetCallOrigin categoryId month model
        let formOpen = answerFormOpen origin categoryId month model
        let shown = targetAnswerShown categoryId month model
        let answered, reread = applyTargetAnswered categoryId month result model
        // Lief noch ein Laden der Prüfung, liest sie neu: seine Antwort kann älter sein als diese.
        let checked, checkRead = applyCheckAnswered origin categoryId month result answered
        let placed =
            targetAnswerFeedback origin (formSeen origin formOpen model) result
            |> placeTargetFeedback categoryId model checked
        let model', cmd, external = afterTargetAnswer shown reread placed
        // Ein angenommenes Target ändert die Hinweise: das Feld Targets prüfen der Leiste liest neu (budgeting-gvajj).
        // Eine Ablehnung schrieb nichts.
        let model', barCmd =
            match result with
            | Ok _ -> rereadMonthStartCheck model'
            | Error _ -> model', Cmd.none
        model', Cmd.batch [ cmd; checkReadCmd checkRead model'; barCmd ], external
    | TargetChangeCallLost (categoryId, month, message) ->
        let origin = targetCallOrigin categoryId month model
        let formOpen = answerFormOpen origin categoryId month model
        let shown = targetAnswerShown categoryId month model
        let lost, reread = applyTargetCallLost categoryId month message model
        // Der Ausgang ist offen: die Prüfung liest neu, wenn sie zum Monat des Aufrufs steht oder noch lädt.
        let checked, checkRead = applyCheckCallLost origin categoryId month message lost
        // Steht das Panel auf Targets prüfen offen, steht der Satz dort, von der Seite in der Zeile, sonst in der Zeile im
        // Sheet bzw. der Leiste.
        let placed =
            targetCallLostFeedback origin (formSeen origin formOpen model) checkRead.IsSome reread message
            |> placeTargetFeedback categoryId model checked
        let model', cmd, external' = afterTargetAnswer shown reread placed
        // Vielleicht geschrieben: auch die Leiste liest neu (budgeting-gvajj).
        let model', barCmd = rereadMonthStartCheck model'
        model', Cmd.batch [ cmd; checkReadCmd checkRead model'; barCmd ], external'
    | OpenTargetCheck -> openTargetCheck model, Cmd.none, ShowTargetCheck
    | TargetCheckEntered ->
        let entered = enterTargetCheck model
        entered, targetCheckCmd TargetCheckLoaded entered.TargetCheck.Generation, NoOp
    | RetryTargetCheck ->
        let retried = retryTargetCheck model
        retried, targetCheckCmd TargetCheckLoaded retried.TargetCheck.Generation, NoOp
    | TargetCheckLoaded (generation, result) -> applyTargetCheckLoaded generation result model, Cmd.none, NoOp
    | TargetCheckReloaded (generation, result) -> applyTargetCheckReloaded generation result model, Cmd.none, NoOp
    | RereadTargetCheck ->
        match startCheckReread model with
        | model', true -> model', targetCheckCmd TargetCheckReloaded model'.TargetCheck.Generation, NoOp
        | model', false -> model', Cmd.none, NoOp
    | CheckFlashEnded count ->
        let flash = model.TargetCheck.Flash
        if flash.Count = count then
            { model with TargetCheck = { model.TargetCheck with Flash = { flash with On = false } } }, Cmd.none, NoOp
        else
            model, Cmd.none, NoOp
    | ToggleCheckGroup group -> toggleCheckGroup group model, Cmd.none, NoOp
    | LeaveTargetCheck -> model, Cmd.none, leaveTargetCheck model
    | TargetCheckAbandoned -> abandonTargetCheck model, Cmd.none, NoOp
    | TakeSuggestion categoryId -> sendTargetChange (startTake categoryId model)
    | AdjustTarget categoryId -> openPanel categoryId model, Cmd.none, NoOp
    | CloseCheckPanel -> closePanel model, Cmd.none, NoOp
    | CheckAmountChanged text -> typeCheckAmount text model, Cmd.none, NoOp
    | CheckDateChanged entry -> typeCheckDate entry model, Cmd.none, NoOp
    | CheckRhythmChanged frequency -> chooseCheckRhythm frequency model, Cmd.none, NoOp
    | CheckSetAsideChanged setAside -> chooseCheckSetAside setAside model, Cmd.none, NoOp
    | CheckWeekdayChanged day -> chooseCheckWeekday day model, Cmd.none, NoOp
    | OpenCheckWeekdayChoice -> openCheckWeekdayChoice model, Cmd.none, NoOp
    | CloseCheckWeekdayChoice -> closeCheckWeekdayChoice model, Cmd.none, NoOp
    | SaveCheckTarget -> sendTargetChange (startCheckSave model)
    | ConfirmCheckTargetChange -> sendTargetChange (confirmCheckChange model)
    | CancelCheckTargetChange -> cancelCheckChange model, Cmd.none, NoOp
    | AskRemoveCheckTarget -> askRemoveCheck model, Cmd.none, NoOp
    | CancelRemoveCheckTarget -> cancelRemoveCheck model, Cmd.none, NoOp
    | ConfirmRemoveCheckTarget -> sendTargetChange (startCheckRemove model)
    | OpenBalance ->
        match openBalance model with
        | opened, Some answer -> opened, recentCmd answer, NoOp
        | opened, None -> opened, Cmd.none, NoOp
    | OpenExpectedIncomes add -> model, Cmd.none, ShowExpectedIncomes add
    | BalanceMsg balanceMsg ->
        let ctx = balanceContext model
        let sheet, effects = Components.Budget.Balance.update ctx balanceMsg model.Balance
        let sends =
            balanceCmdsWith (fun month request -> Api.budget.assignMany month request) effects
        let answer = Components.Budget.Balance.answeredCall balanceMsg
        let answered =
            { model with
                Balance = sheet
                BalanceCalls = (if sends.IsEmpty then model.BalanceCalls else ctx.NextCall)
                BalancePending =
                    (if sends.IsEmpty then pendingAfter answer model.BalancePending
                     else Some (sentCall ctx.NextCall (sheet |> Option.map (fun s -> s.Month)) model)) }
            |> settleAssignMany answer model.BalancePending
        // Eine Antwort, deren Sheet zu ist, steht als Meldung am nächsten Platz (budgeting-vk926).
        let external =
            effects
            |> List.tryPick (function Components.Budget.Balance.ReportAfterClose result -> Some (balanceLine result) | _ -> None)
            |> Option.defaultValue NoOp
        // Ein Bericht mit geschriebener Zeile im letzten Monat kann das Fenster geöffnet haben (ADR 0074).
        let frameDue =
            match answer with
            | Some (_, Some result) -> frameDueAfterAnswer result model
            | _ -> false
        if effects |> List.contains Components.Budget.Balance.MonthStale then
            let rereading, how = rereadMonth answered
            afterMovement (rereading, Cmd.batch (rereadCmd how rereading :: frameRefreshCmd frameDue :: sends), external)
        else
            answered, Cmd.batch sends, external
    | ToggleExplanation ->
        match model.Explanation, model.Month with
        | Some _, _ -> { model with Explanation = None }, Cmd.none, NoOp
        | None, Success month when not (monthChanging model) ->
            { model with Explanation = Some (Components.Budget.Overspent.openExplanation month.Month) }, Cmd.none, NoOp
        | None, _ -> model, Cmd.none, NoOp
    // Geschlossen hat schon `update` (`closesExplanation`).
    | CloseExplanation -> model, Cmd.none, NoOp
    | ExplanationMsg explanationMsg ->
        let next = model.CoverCalls + 1
        let state, effects =
            Components.Budget.Overspent.update (explanationCoverMonth model) next explanationMsg model.Explanation
        let sends = explanationCmdsWith (fun month request -> Api.budget.assignMany month request) effects
        let answer = Components.Budget.Overspent.answeredCall explanationMsg
        let answered =
            { model with
                Explanation = state
                CoverCalls = (if sends.IsEmpty then model.CoverCalls else next)
                CoverPending =
                    (if sends.IsEmpty then pendingAfter answer model.CoverPending
                     else Some (sentCall next (state |> Option.map (fun s -> s.Month)) model)) }
            |> settleAssignMany answer model.CoverPending
        let external =
            effects
            |> List.tryPick (function Components.Budget.Overspent.LineAfterClose result -> Some (explanationLine result) | _ -> None)
            |> Option.defaultValue NoOp
        let frameDue =
            match answer with
            | Some (_, Some result) -> frameDueAfterAnswer result model
            | _ -> false
        if effects |> List.contains Components.Budget.Overspent.Reread then
            let rereading, how = rereadMonth answered
            afterMovement (rereading, Cmd.batch (rereadCmd how rereading :: frameRefreshCmd frameDue :: sends), external)
        else
            answered, Cmd.batch sends, external
    | CauseClicked target -> causeClicked target model
    | ExplanationGoToMonth month -> transition (SelectMonth month) model
    | MoveAnswered result ->
        let model', external, reload = applyMoveAnswered result model
        let external = aboutCategory (sentMoveCategory model) external
        afterMovementWhen reload (model', afterAnswer reload (frameDueAfterAnswer result model) model', external)
    | MoveCallLost message ->
        let model', external = applyMoveCallLost message model
        let external = aboutCategory (sentMoveCategory model) external
        afterMovement (model', afterAnswer true (frameDueAfterLostCall model) model', external)
    // Gewinnt `Reloaded` den Lauf gegen `Loaded`, ist nur hier die Stelle, die Tab-Daten zu holen.
    | Reloaded (generation, result) ->
        let withRequest, cmd = withTabData (applyReloaded generation result (stampMonth generation result model))
        let acted, actionCmd = answerEntryAction (generation = model.MonthGeneration) withRequest
        acted, Cmd.batch [ cmd; actionCmd ], NoOp

/// Wie `update` eine Nachricht behandelt.
[<RequireQualifiedAccess>]
type MsgRoute =
    /// Startet eine Bewegung, wenn Zuweisen ruht (`startMove`). Der Fehlbetrag-Knopf gehört nicht dazu:
    /// Er verwirft die offene Eingabe, statt sie zu speichern.
    | StartsMove
    /// Verlässt den Inspektor: speichert vorher, wartet aber auf einen laufenden Aufruf.
    | Leaves
    /// Der Inspektor ist schon verlassen: speichert vorher, lässt sich aber nicht aufhalten.
    | Left
    /// Ändert das Feld Zugewiesen: wartet auf jede laufende Bewegung, auch auf „Minus ausgleichen“ und „decken“.
    | TouchesField
    | Free

/// Ohne Sammelzweig: Eine neue Nachricht ordnet der Compiler hier ein.
let private routeOf (msg: Msg) (model: Model) : MsgRoute =
    match msg with
    | ConfirmTargets
    | UndoMove
    | ConfirmTransfer -> MsgRoute.StartsMove
    // Nur die startenden Nachrichten: Felder, Suche, „Rest“, „Fertig“, Schließen und Antworten hängen nicht daran.
    | BalanceMsg _
    | ExplanationMsg _ -> if startsAssignMany msg model then MsgRoute.StartsMove else MsgRoute.Free
    // Am PC wählt das Feld die erste überzogene Zeile, das verlässt den Inspektor.
    | CoverOverdrawn true
    | NeedsYouCategoryClicked _
    | CauseClicked _
    | ExplanationGoToMonth _
    | SelectMonth _
    | SelectCategory _
    | CategoryRowClicked _
    | StepCategory _
    | SelectInspectorTab _
    | CloseInspector -> MsgRoute.Leaves
    | ReturnAbandoned
    | PageLeft -> MsgRoute.Left
    | PageKeyPressed LeaveKey -> MsgRoute.Free
    | PageKeyPressed _ -> MsgRoute.Leaves
    | SwitchMoneyMode mode ->
        if model.TabMoney |> Option.exists (fun tab -> tab.Mode <> mode) then MsgRoute.Leaves else MsgRoute.Free
    | AssignTextChanged _
    | AssignStepped _
    | AssignFieldLeft
    | AssignDiscarded -> MsgRoute.TouchesField
    | PageEntered
    | QuietReloadRequested
    | OpenGeneralHistory
    | OpenCategoryAdmin
    | CategoryAdminMsg _
    | RereadStale
    | RereadStaleHistory
    | AvailableFlashEnded _
    | CheckFlashEnded _
    | RereadTargetCheck
    | GeneralHistoryEntered
    | RetryGeneralHistory
    | GeneralHistoryLoaded _
    | OpenRunFilterChoice
    | CloseRunFilterChoice
    | SelectRunFilter _
    | ToggleRun _
    | LeaveGeneralHistory
    | GeneralHistoryAbandoned
    | Load
    | FrameLoaded _
    | FrameRefreshed _
    | Loaded _
    | Reloaded _
    | OpenTargets
    | ToggleTargetLine _
    | ToggleMonthStart
    | HideMonthStart
    | MonthStartHideAnswered _
    | MonthStartHideLost _
    | CoverOverdrawn false
    | MonthStartCheckLoaded _
    | PreviewLoaded _
    | TargetsApplied _
    | TargetsApplyLost _
    | CloseTargets
    | CategorySearchChanged _
    | ClearCategorySearch
    | SelectFilter _
    | ToggleGroup _
    | EnterWithFilter _
    | EnterWithAction _
    | CoverMissing
    | AssignAnswered _
    | AssignCallLost _
    | TransferAmountChanged _
    | TransferAmountReset
    | OpenPicker
    | ClosePicker
    | PickCounterpart _
    | RecentCounterpartsLoaded _
    | MoveAnswered _
    | MoveCallLost _
    | LoadCategoryEntries
    | CategoryEntriesLoaded _
    | LoadCategoryHistory
    | CategoryHistoryLoaded _
    | CategoryHistoryReloaded _
    | SetTargetPause _
    | TargetPauseAnswered _
    | TargetPauseCallLost _
    | PausePreviewLine _
    | UndoPreviewPause
    | PreviewPauseAnswered _
    | PreviewPauseCallLost _
    | TargetAmountChanged _
    | TargetDateChanged _
    | TargetRhythmChanged _
    | TargetSetAsideChanged _
    | TargetWeekdayChanged _
    | OpenTargetWeekdayChoice
    | CloseTargetWeekdayChoice
    | ConfirmTargetChange
    | CancelTargetChange
    | SaveTarget
    | AskRemoveTarget
    | ConfirmRemoveTarget
    | CancelRemoveTarget
    | TargetChangeAnswered _
    | TargetChangeCallLost _
    | OpenTargetCheck
    | TargetCheckEntered
    | RetryTargetCheck
    | TargetCheckLoaded _
    | TargetCheckReloaded _
    | ToggleCheckGroup _
    | LeaveTargetCheck
    | TargetCheckAbandoned
    | TakeSuggestion _
    | AdjustTarget _
    | CloseCheckPanel
    | CheckAmountChanged _
    | CheckDateChanged _
    | CheckRhythmChanged _
    | CheckSetAsideChanged _
    | CheckWeekdayChanged _
    | OpenCheckWeekdayChoice
    | CloseCheckWeekdayChoice
    | SaveCheckTarget
    | ConfirmCheckTargetChange
    | CancelCheckTargetChange
    | AskRemoveCheckTarget
    | ConfirmRemoveCheckTarget
    | CancelRemoveCheckTarget
    | OpenEntryInLedger _
    | ToggleExplanation
    | CloseExplanation
    | OpenExpectedIncomes _ -> MsgRoute.Free
    // Wie ein Kategoriewechsel: die offene Eingabe im Inspektor wird gespeichert, dann schließt er.
    | OpenBalance -> MsgRoute.Leaves

/// Speichert die offene Eingabe, dann wirkt die Nachricht. Die Meldung zur Eingabe geht vor.
let private leaveThen (msg: Msg) (model: Model) : Model * Cmd<Msg> * ExternalMsg =
    let left, outcome = leaveInspector model
    let moved, cmd, external = transition msg left
    moved, cmd, (match leaveLine outcome with NoOp -> external | line -> aboutCategory (entryCategory model) line)

/// Eine Bewegung startet nur, wenn Zuweisen ruht. Sonst ist der Tipp ein Verlassen: Die Eingabe geht in
/// die Schlange und die Bewegung startet nicht, auch nicht von selbst danach. Wer sie will, sieht die
/// neue Lage und tippt noch einmal. Fiel die Eingabe ohne Änderung weg und ruht Zuweisen, startet sie.
/// Bleibt der Tipp ohne sichtbare Wirkung, nennt die gelbe Zeile die Sperre.
/// „Minus ausgleichen“ und „decken“ melden jeden gesperrten Tipp in ihrem Sheet bzw. ihrer Erklärung
/// (`markStartBlocked`), auch einen unter offenem Bericht von Targets anwenden oder während des Monatswechsels und einen,
/// der nur die offene Eingabe speicherte: Ihr Knopf zeigt keine dieser Sperren.
let private startMove (msg: Msg) (model: Model) : Model * Cmd<Msg> * ExternalMsg =
    let blocked (current: Model) =
        match markStartBlocked msg current with
        | Some marked -> marked, Cmd.none, NoOp
        | None -> current, Cmd.none, lineOf LineWarning moveBlockedText
    // Wie Holen und Abgeben: kein Auftrag, solange der Bericht von Targets anwenden offen ist (`canSend`).
    let start (current: Model) =
        if startsAssignMany msg current && not (canSend current) then blocked current else transition msg current
    match moveGate model with
    | Blocked CallRunning -> blocked model
    | Blocked AssignQueued
    | SaveFirst ->
        match leaveInspector model with
        | left, Queued when startsAssignMany msg left -> blocked left
        | left, Queued -> left, Cmd.none, NoOp
        | left, DroppedInvalid -> left, Cmd.none, leaveLine DroppedInvalid |> aboutCategory (entryCategory model)
        | left, (NothingOpen | Unchanged) ->
            if List.isEmpty left.AssignQueue then start left else blocked left
    | Blocked ReportOpen
    | Blocked MonthChanging
    | Free -> start model

/// Die gelbe Zeile, wenn die gewählte Kategorie beim Neu-Lesen wegfiel.
let private droppedEntryLine =
    lineOf LineWarning "Zugewiesen nicht gespeichert: die Kategorie gibt es nicht mehr"

// ============================================
// Zeile im Sheet (Regel R3, ADR 0098, budgeting-gtrgk)
// ============================================

/// Beendet die Nachricht die Zeilen im Sheet, die eigene und die zu einer anderen Kategorie? Die nächste Aktion im Sheet
/// (ein Tipp auf einen Knopf, eine neue Eingabe), das Schließen und das Verlassen der Seite. Der Wechsel zwischen Zuweisen, Holen und Abgeben nicht, ebenso wenig der
/// Wechsel des Tabs: er zeigt nur, die Zeile steht dann oben im Tab. Kategorie- und Monatswechsel fängt zusätzlich
/// `sheetKey` ab, gleich auf welchem Weg.
let endsSheetLine (msg: Msg) : bool =
    match msg with
    | PageKeyPressed (StepTab _) -> false
    | AssignTextChanged _
    | AssignStepped _
    | CoverMissing
    | TransferAmountChanged _
    | TransferAmountReset
    | OpenPicker
    | PickCounterpart _
    | ConfirmTransfer
    | SetTargetPause _
    | SelectCategory _
    | CategoryRowClicked _
    | NeedsYouCategoryClicked _
    | StepCategory _
    | PageKeyPressed _
    | SelectMonth _
    | CloseInspector
    | ReturnAbandoned
    | PageLeft
    | OpenEntryInLedger _
    | LoadCategoryEntries
    | LoadCategoryHistory
    | RereadStaleHistory
    | TargetAmountChanged _
    | TargetDateChanged _
    | TargetRhythmChanged _
    | TargetSetAsideChanged _
    | TargetWeekdayChanged _
    | SaveTarget
    | AskRemoveTarget
    | ConfirmRemoveTarget -> true
    // „decken“ steht am PC neben dem offenen Inspektor: eine gelbe Zeile aus einem gesperrten Tipp endet mit dem nächsten.
    | ExplanationMsg inner -> Components.Budget.Overspent.startsCall inner
    | _ -> false

/// Eine gewählte Kategorie, die nicht auf eine Rückkehr von einer anderen Seite wartet.
let private categoryChosen (model: Model) : bool =
    model.Selected |> Option.exists (fun s -> not s.ReturnPending)

/// Steht das Sheet (am PC das Panel) offen? Nur auf der Budget-Seite: beim Verlassen bleibt die Auswahl stehen, das Panel
/// sieht niemand (budgeting-nv1td).
let sheetOpen (model: Model) : bool =
    model.OnPage = BudgetPageShown && categoryChosen model

/// Kategorie und Monat des Sheets: ändert sich einer, gilt die Zeile nicht mehr.
let private sheetKey (model: Model) =
    model.Selected |> Option.map (fun s -> s.CategoryId), shownMonth model

/// Die Zeile ohne offenes Sheet: in der Leiste, am PC als Toast (Platz 3).
let lineToast (line: SheetLine) : ExternalMsg =
    match line.Tone with
    | LineError -> ShowToast (line.Text, ToastError)
    | LineWarning -> ShowToast (line.Text, ToastWarning)
    | LineOk -> ShowToast (line.Text, ToastSuccess)

/// Die Kategorien mit Namen im geladenen Monat und in der geladenen Prüfung.
let private loadedNames (model: Model) : (System.Guid * string) list =
    [ match model.Month with
      | Success month -> yield! categoriesOf month |> List.map (fun c -> c.Id, c.Name)
      | _ -> ()
      match model.TargetCheck.Data with
      | Success data -> yield! data.Categories |> List.map (fun c -> c.CategoryId, c.Name)
      | _ -> () ]

/// Merkt sich die Namen eines Monats oder einer Prüfung, wenn etwas anderes an ihre Stelle tritt (`LeftNames`).
let private rememberNames (before: Model) (after: Model) : Model =
    if obj.ReferenceEquals (before.Month, after.Month) && obj.ReferenceEquals (before.TargetCheck.Data, after.TargetCheck.Data) then
        after
    else
        { after with LeftNames = loadedNames before |> List.fold (fun names (id, name) -> Map.add id name names) after.LeftNames }

/// Die Meldung zu einer Kategorie, die gerade nicht gezeigt wird: erst die Aktion, dann ihr Name und der Grund, „Nicht
/// zugewiesen · Essen: <Grund>“. Am „ · “ teilt die Leiste ihre zwei Zeilen (Styleguide §7.13 Platz 3). `None` ohne
/// bekannten Namen.
let private namedLine (categoryId: System.Guid) (model: Model) (line: SheetLine) : SheetLine option =
    targetCategoryName model categoryId
    |> Option.orElse (model.LeftNames |> Map.tryFind categoryId)
    |> Option.map (fun name ->
        match FeedbackSlot.splitText line.Text with
        | action, Some reason -> { line with Text = $"{action} · {name}: {reason}" }
        | action, None -> { line with Text = $"{action.TrimEnd '.'} · {name}" })

/// Setzt die Meldung mit Ort an ihren Platz: bei offenem Sheet die Zeile, sonst die Leiste. Gilt sie einer Kategorie
/// (`ShowCategoryLine`), steht sie in deren Sheet, sonst mit ihrem Namen in der Leiste und, weil ein offenes Sheet die
/// Leiste deckt, zusätzlich im Sheet der gezeigten Kategorie (`OtherLine`, budgeting-v7e3k). Ohne bekannten Namen steht
/// sie nur in der Leiste: im Sheet läse sie sich als Meldung zur gezeigten Kategorie. Ein Erfolg bei verlassener
/// Seite, der in der Zeile gestanden hätte, meldet nichts. Eine Zeile, deren Kategorie oder Monat nicht mehr gezeigt
/// wird, endet.
let routeSheetLine (before: Model) (after: Model, external: ExternalMsg) : Model * ExternalMsg =
    let kept =
        if sheetKey before <> sheetKey after || not (sheetOpen after) then endSheetLines after else after
    match external with
    | ShowLine line when sheetOpen kept -> { kept with SheetLine = Some line }, NoOp
    | ShowLine { Tone = LineOk } when categoryChosen kept -> kept, NoOp
    | ShowLine line -> kept, lineToast line
    | ShowCategoryLine (categoryId, line) when sheetOpen kept && kept.Selected |> Option.exists (fun s -> s.CategoryId = categoryId) ->
        { kept with SheetLine = Some line }, NoOp
    | ShowCategoryLine (categoryId, line) ->
        match namedLine categoryId kept line with
        | Some named -> (if sheetOpen kept then { kept with OtherLine = Some named } else kept), lineToast named
        | None -> kept, lineToast line
    | other -> kept, other

/// Das Sheet „Minus ausgleichen“ gilt nur dem gezeigten Monat (ADR 0104, budgeting-vk926). Rückt der gezeigte Monat
/// weiter, gleich auf welchem Weg (Rahmen über den Monatsersten, Rahmen nach „Wiederholen“), schließt es. Eine laufende
/// Antwort kommt dann als Meldung an (`Balance.ReportAfterClose`).
let closeBalanceOfOtherMonth (model: Model) : Model =
    match model.Balance with
    | Some sheet when shownMonth model <> Some sheet.Month -> { model with Balance = None }
    | _ -> model

/// Wie lange "Verfügbar" leuchtet: 0,7 s Animation (`.feedback-flash`), danach nimmt die App die Klasse ab. Mit
/// `prefers-reduced-motion` steht der Ring so lange ohne Bewegung.
let availableFlashMs = 900

/// Der Zeitgeber, der das Leuchten beendet.
let availableFlashCmd (count: int) : Cmd<Msg> =
    Client.Debounce.delayed availableFlashMs (AvailableFlashEnded count)

/// Der Zeitgeber, der das Leuchten der Zeile auf Targets prüfen beendet (budgeting-sx9v5).
let checkFlashCmd (count: int) : Cmd<Msg> =
    Client.Debounce.delayed checkFlashMs (CheckFlashEnded count)

/// Kann die Nachricht den Budgetstatus geändert haben (design-system-de2yr)? Jede Antwort auf einen Befehl, der Zuweisungen,
/// Targets, Pausen oder Kategorien schreibt, gleich für welchen Monat: der Vortrag reicht bis in den laufenden. Nicht nach
/// einer Ablehnung, ein Abbruch zählt wie ein Erfolg. Eine neue Antwort ordnet die Tabelle in `BuddyFaceTests` ein. Rein.
let changesBudget (msg: Msg) : bool =
    let written (answer: (int * Result<ApplyReport, string> option) option) =
        match answer with
        | Some (_, Some (Error _))
        | None -> false
        | Some _ -> true
    let saved (result: Result<'ok, Components.Budget.Categories.SaveFailure>) =
        match result with
        | Error (Components.Budget.Categories.SaveRefused _) -> false
        | Ok _
        | Error (Components.Budget.Categories.SaveLost _) -> true
    match msg with
    | TargetsApplied result -> Result.isOk result
    | AssignAnswered result
    | MoveAnswered result -> Result.isOk result
    | PreviewPauseAnswered (_, _, _, _, result)
    | TargetPauseAnswered (_, _, result) -> Result.isOk result
    | TargetChangeAnswered (_, _, result) -> Result.isOk result
    | TargetsApplyLost _
    | PreviewPauseCallLost _
    | AssignCallLost _
    | MoveCallLost _
    | TargetPauseCallLost _
    | TargetChangeCallLost _ -> true
    | BalanceMsg balanceMsg -> written (Components.Budget.Balance.answeredCall balanceMsg)
    | ExplanationMsg explanationMsg -> written (Components.Budget.Overspent.answeredCall explanationMsg)
    | CategoryAdminMsg (Components.Budget.Categories.CategorySaved result) -> saved result
    | CategoryAdminMsg (Components.Budget.Categories.ActiveSaved result)
    | CategoryAdminMsg (Components.Budget.Categories.Reactivated (_, result))
    | CategoryAdminMsg (Components.Budget.Categories.GroupActiveSaved result)
    | CategoryAdminMsg (Components.Budget.Categories.GroupReactivated (_, result)) -> saved result
    | _ -> false

/// Der Einstieg. Jede Nachricht geht ihren Weg (`routeOf`), danach folgt der Tab dem Schlüssel und die
/// Schlange läuft weiter. Eine Meldung mit Ort geht an ihren Platz (`routeSheetLine`).
let update (msg: Msg) (model: Model) : Model * Cmd<Msg> * ExternalMsg =
    // Ein zweiter Klick auf die gewählte Zeile wählt ab und geht genau den Weg von `CloseInspector` (budgeting-me13q).
    let msg =
        match msg with
        | CategoryRowClicked categoryId -> rowClickMsg categoryId model
        | other -> other
    let model = if endsSheetLine msg then endSheetLines model else model
    let model = if closesBalance msg then { model with Balance = None } else model
    let model = if closesExplanation msg then { model with Explanation = None } else model
    let model = if endsCheckNote msg then { model with TargetCheck = { model.TargetCheck with Note = None } } else model
    let busy = inspectorBusy model
    let model', cmd, external =
        match routeOf msg model with
        | MsgRoute.StartsMove -> startMove msg model
        | MsgRoute.Left when busy -> transition msg model
        | MsgRoute.Leaves when busy -> model, Cmd.none, NoOp
        | MsgRoute.TouchesField when assignFieldWaits model -> model, Cmd.none, NoOp
        | MsgRoute.Leaves
        | MsgRoute.Left -> leaveThen msg model
        | MsgRoute.TouchesField
        | MsgRoute.Free -> transition msg model
    let synced = syncTargetForm (syncMoneyTab model')
    let external' =
        if entryDropped model' synced && external = NoOp then aboutCategory (entryCategory model') droppedEntryLine
        else external
    let flushed, sendCmd = flushAssign (rememberNames model synced)
    let routed, external'' = routeSheetLine model (flushed, external')
    let routed = closeBalanceOfOtherMonth routed
    // Die Erklärung gilt nur dem gezeigten Monat, wie „Minus ausgleichen“.
    let routed =
        match routed.Explanation with
        | Some state when shownMonth routed <> Some state.Month -> { routed with Explanation = None }
        | _ -> routed
    let flashCmd =
        if routed.AvailableFlash.On && routed.AvailableFlash.Count <> model.AvailableFlash.Count then
            availableFlashCmd routed.AvailableFlash.Count
        else
            Cmd.none
    let checkFlashTimer =
        let flash = routed.TargetCheck.Flash
        if flash.On && flash.Count <> model.TargetCheck.Flash.Count then
            checkFlashCmd flash.Count
        else
            Cmd.none
    routed, Cmd.batch [ cmd; sendCmd; flashCmd; checkFlashTimer ], external''
