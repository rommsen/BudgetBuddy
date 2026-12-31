module Components.Fetch.State

open Elmish
open Components.Fetch.Types
open Types
open Shared.Domain
open Client

/// Der Abruf liegt nicht mehr auf dem Server (abgebrochen, etwa auf dem anderen Gerät).
let sessionGoneMessage = "Der Abruf ist nicht mehr offen. Bitte neu abrufen."

/// Die Meldung eines Fehlers im Sheet. Der Server liefert deutsche Sätze, hier kommt nichts davor.
let syncErrorText (error: SyncError) : string =
    match error with
    | SyncError.SessionNotFound _ -> sessionGoneMessage
    | SyncError.ComdirectAuthFailed reason -> reason
    | SyncError.TransactionFetchFailed message -> message
    | SyncError.ImportTargetUnavailable message -> message
    | SyncError.LedgerBookingFailed (_, message) -> message
    | SyncError.RunAborted (_, message) -> message
    | SyncError.InvalidSessionState _ -> "Der Abruf steht nicht mehr an dieser Stelle. Bitte neu abrufen."
    | SyncError.DatabaseError (_, message) -> message

/// Fehlertext, wenn nach verlorener Antwort kein Ergebnis auf dem Server liegt. Der Grund nennt, was ankam: keine
/// Verbindung, einen Fehler des Servers oder eine Antwort, die BB nicht lesen kann (`Retry.failureText`). Ein Punkt am
/// Ende des Grunds fällt weg, hier und in den drei Sätzen darunter.
let interruptedStartMessage (reason: string) : string =
    $"Der Abruf brach ab: {reason.TrimEnd '.'}. Bitte neu abrufen."

/// Fehlertext, wenn der Server bis zum Ablauf der Frist kein Ergebnis hat.
let interruptedStartTimeoutMessage (reason: string) : string =
    $"Der Abruf brach ab: {reason.TrimEnd '.'}. Der Server hat auch nach {interruptedStartLimitMinutes} Minuten kein Ergebnis. Bitte neu abrufen."

/// Fehlertext, wenn das Lesen der Sitzung vor dem Start scheitert: gestartet wurde noch nichts.
let sessionReadFailedMessage (reason: string) : string =
    $"Der Stand des Abrufs ließ sich nicht lesen: {reason.TrimEnd '.'}. Es wurde nichts abgerufen. Bitte neu abrufen."

/// Fehlertext, wenn das Nachlesen einer laufenden Sitzung (beim Öffnen gelesen) scheitert. Gestartet hat das Sheet nichts.
let runningSessionReadFailedMessage (reason: string) : string =
    $"Der Stand des laufenden Abrufs ließ sich nicht lesen: {reason.TrimEnd '.'}. Öffne „Abrufen“ gleich noch einmal."

/// Die Meldung nach einem Abruf, während das Sheet zu war. Ohne Problem: Aktion „Abgerufen“ (das ✓ setzt die Leiste),
/// darunter der Titel. Ohne neue Buchung, aber mit Umsätzen in der Zukunft, sagt „Nichts Neues“ allein zu wenig; der
/// ganze Satz des Ergebnisses ist für die zweite Zeile am Handy zu lang, deshalb die kurze Form. Hatte eine Bank ein
/// Problem, steht es kurz und rot oben („ING nicht abgerufen“, nie der lange Satz), darunter die Zahl, und „Ansehen“
/// öffnet das Sheet mit dem Ergebnis (Skizze `SheetProblem`).
let resultMessage (counts: FetchCounts) (banks: BankFetch list) : FetchResultMessage =
    let line =
        match counts.NewEntries, counts.FutureDated with
        | 0, 1 -> "Nichts Neues, 1 folgt später"
        | 0, n when n > 1 -> $"Nichts Neues, {n} folgen später"
        | _ -> countsTitle counts
    match bankProblemSummary banks with
    | None -> { Tone = FeedbackOk; Action = "Abgerufen"; Detail = line }
    | Some problem -> { Tone = FeedbackError; Action = problem; Detail = line }

/// Die Aufrufe des Sheets als Funktionswerte (Doktrin Punkt 1): unter .NET wirft der Remoting-Proxy im
/// Typinitialisierer. `update` schließt `livePorts` an, Tests zählen die Aufrufe. Ein Port wird schon
/// beim Bauen des Cmd aufgerufen; das Async startet erst mit dem Cmd.
type FetchPorts = {
    GetCurrentSession: unit -> Async<SyncSession option>
    StartSync: unit -> Async<Result<SyncStart, SyncError>>
    ConfirmTan: SyncSessionId -> Async<Result<SyncSession, SyncError>>
    CancelSync: SyncSessionId -> Async<Result<unit, SyncError>>
}

let livePorts : FetchPorts = {
    GetCurrentSession = fun () -> Retry.reading Api.sync.getCurrentSession ()
    StartSync = fun () -> Api.sync.startSync ()
    ConfirmTan = fun sessionId -> Api.sync.confirmTan sessionId
    CancelSync = fun sessionId -> Api.sync.cancelSync sessionId
}

let private currentSessionId (model: Model) : SyncSessionId option =
    match model.Session with
    | Success (Some session) -> Some session.Id
    | _ -> None

/// Ein Lesen der Sitzung. Ältere laufende Lesevorgänge verfallen.
let private readSession (ports: FetchPorts) (model: Model) : Model * Cmd<Msg> =
    let version = model.SessionReadVersion + 1
    let call = ports.GetCurrentSession ()
    { model with SessionReadVersion = version },
    Cmd.OfAsync.either
        (fun () -> call)
        ()
        (fun session -> SessionReadAnswered (version, Ok session))
        (fun ex -> SessionReadAnswered (version, Error (Retry.failureText ex)))

/// Der eine Weg zu `startSync`: Lesevorgänge von davor verfallen, ein zweiter Start wartet auf die Antwort.
let private startWith (ports: FetchPorts) (model: Model) : Model * Cmd<Msg> =
    let call = ports.StartSync ()
    { model with
        Phase = FetchStarting (currentSessionId model)
        SessionReadVersion = model.SessionReadVersion + 1 },
    Cmd.OfAsync.either (fun () -> call) () SyncStarted (fun ex -> SyncStartInterrupted (Retry.failureText ex))

/// Was Roman jetzt tun oder lesen muss (Push-TAN, Fehler), holt das Sheet nach vorn, auch wenn er es
/// während des Abrufs geschlossen hat: die Push-TAN läuft sonst unbemerkt ab.
let private surfaced (model: Model) : Model = { model with IsOpen = true }

/// Ein Fehler beendet den Abruf: das Sheet zeigt ihn, offen oder wieder geöffnet.
let private failed (message: string) (model: Model) : Model =
    surfaced { model with Session = Failure message; Phase = FetchIdle }

/// Die Sitzung steht still: das Sheet zeigt TAN oder Ergebnis, der Root lädt nach einem Ende nach. War das
/// Sheet zu, öffnet es für TAN und Fehler wieder, ein Ergebnis geht an den Meldungsplatz der Seite. Eine offene TAN
/// meldet der Root an die Karte Comdirect, auf jedem Weg hierher (Start, Lesen, Nachlesen nach verlorener Antwort).
let private settled (session: SyncSession) (model: Model) : Model * ExternalMsg =
    let model = { model with Session = Success (Some session); Phase = FetchIdle }
    match session.Status with
    | Completed when model.IsOpen -> model, FetchFinished None
    | Completed -> model, FetchFinished (Some (resultMessage session.Counts session.Banks))
    | Failed _ -> surfaced model, FetchFinished None
    | AwaitingTan -> surfaced model, BankStatusMayHaveChanged
    | AwaitingBankAuth
    | FetchingTransactions -> model, NoOp

/// Eine Antwort beim Nachlesen nach verlorener Antwort oder einer laufenden Sitzung.
let private recover (recovery: StartRecovery) (session: SyncSession option) (model: Model) : Model * Cmd<Msg> * ExternalMsg =
    let isOurs (s: SyncSession) = Some s.Id <> recovery.Before
    match session with
    | Some s when isOurs s && (match s.Status with Completed | Failed _ | AwaitingTan -> true | AwaitingBankAuth | FetchingTransactions -> false) ->
        let model', external = settled s model
        model', Cmd.none, external
    | Some s when isOurs s ->
        // Der Server arbeitet noch. Nur lesen, nie neu starten (ADR 0071: keine Challenge ohne Roman).
        if recovery.ReadPlanned then
            model, Cmd.none, NoOp
        elif recovery.ReadsLeft <= 0 then
            match recovery.Cause with
            | LostAnswer reason -> failed (interruptedStartTimeoutMessage reason) model, Cmd.none, NoOp
            // Die Sitzung läuft nur länger: kein Fehler, ein neues „Abrufen“ liest wieder.
            | RunningSession -> { model with Session = Success (Some s); Phase = FetchStillRunning }, Cmd.none, NoOp
        else
            let readsLeft = recovery.ReadsLeft - 1
            { model with Phase = FetchRecovering { recovery with ReadsLeft = readsLeft; ReadPlanned = true } },
            Debounce.delayed interruptedStartPollMs (InterruptedStartReadDue readsLeft),
            NoOp
    | _ ->
        match recovery.Cause with
        // Der Start kam nie an, oder die Sitzung stammt aus einem früheren Abruf.
        | LostAnswer reason -> failed (interruptedStartMessage reason) model, Cmd.none, NoOp
        // Die laufende Sitzung ist weg, etwa auf dem anderen Gerät abgebrochen. Roman hat hier nichts gestartet: ist das
        // Sheet zu, springt es nicht auf, der Satz steht beim nächsten „Abrufen“ (banking-import-gjm4f).
        | RunningSession when model.IsOpen ->
            failed sessionGoneMessage model, Cmd.none, NoOp
        | RunningSession ->
            { model with Session = Failure sessionGoneMessage; Phase = FetchGoneUnseen }, Cmd.none, NoOp

/// Das Lesen beim Nachlesen scheitert.
let private recoveryReadFailed (recovery: StartRecovery) (reason: string) (model: Model) : Model * Cmd<Msg> * ExternalMsg =
    match recovery.Cause with
    | LostAnswer lost -> failed (interruptedStartMessage lost) model, Cmd.none, NoOp
    | RunningSession -> failed (runningSessionReadFailedMessage reason) model, Cmd.none, NoOp

/// Nachlesen nach verlorener Antwort: das erste Lesen geht sofort los.
let private recoverFrom (ports: FetchPorts) (reason: string) (before: SyncSessionId option) (model: Model) : Model * Cmd<Msg> * ExternalMsg =
    let recovery = { Cause = LostAnswer reason; ReadsLeft = interruptedStartReadLimit; ReadPlanned = false; Before = before }
    let reading, cmd = readSession ports { model with Phase = FetchRecovering recovery }
    reading, cmd, NoOp

/// Ein Lauf endet mit einem Fehler. Kann er aus einem Lauf stammen, der alle Banken gefragt hat (`finishRun` auf dem Server),
/// liest das Sheet die Sitzung, bevor es etwas zeigt: ob Consors eine TAN braucht, steht nur an ihren Banken. Ein interner
/// Fehler oder eine verschwundene Sitzung steht sofort da. Der Lauf ist in beiden Fällen zu Ende, der Root lädt nach.
let private runFailed (ports: FetchPorts) (error: SyncError) (before: SyncSessionId option) (model: Model) : Model * Cmd<Msg> * ExternalMsg =
    let message = syncErrorText error
    match error with
    | SyncError.ComdirectAuthFailed _
    | SyncError.TransactionFetchFailed _
    | SyncError.ImportTargetUnavailable _
    | SyncError.LedgerBookingFailed _ ->
        let reading, cmd = readSession ports { model with Phase = FetchReadingFailure (message, before) }
        reading, cmd, FetchFinished None
    | SyncError.SessionNotFound _
    | SyncError.RunAborted _
    | SyncError.InvalidSessionState _
    | SyncError.DatabaseError _ -> failed message model, Cmd.none, FetchFinished None

/// Die Sitzung nach einem Lauf ohne Erfolg: ist sie seine und braucht Consors eine TAN, zeigt das Sheet ihre Zeilen je Bank,
/// sonst den Satz aus der Antwort.
let private failureRead (message: string) (before: SyncSessionId option) (answer: Result<SyncSession option, string>) (model: Model) : Model =
    match answer with
    | Ok (Some ({ Status = Failed _ } as session)) when Some session.Id <> before && showsBanksAfterFailure session ->
        surfaced { model with Session = Success (Some session); Phase = FetchIdle }
    | _ -> failed message model

/// Jedes Öffnen (`Opened`, `ResultShown`): wartet der Satz zur verschwundenen Sitzung, ist er jetzt gezeigt und das
/// nächste „Abrufen“ liest wieder. Sonst blieb `FetchGoneUnseen` nach „Ansehen“ stehen, und „Abrufen“ zeigte den Satz
/// ein zweites Mal, ohne zu lesen (Review zu banking-import-gjm4f).
let private opened (model: Model) : Model =
    match model.Phase with
    | FetchGoneUnseen -> { model with IsOpen = true; Phase = FetchIdle }
    | _ -> { model with IsOpen = true }

let rec updateWith (ports: FetchPorts) (msg: Msg) (model: Model) : Model * Cmd<Msg> * ExternalMsg =
    match msg with
    // Der Satz zur verschwundenen Sitzung wartet: das Sheet zeigt ihn, gelesen wird erst beim nächsten „Abrufen“.
    | Opened when model.Phase = FetchGoneUnseen -> opened model, Cmd.none, NoOp

    | Opened ->
        let model = opened model
        // Ein Auftrag, ein Start, eine TAN-Bestätigung oder ein Nachlesen läuft schon: das Sheet zeigt ihn. Lief eine
        // Sitzung nach der Frist noch, liest „Abrufen“ neu.
        if model.Phase <> FetchIdle && model.Phase <> FetchStillRunning then
            model, Cmd.none, NoOp
        else
            let reading, cmd = readSession ports { model with Phase = FetchOrdered; Session = Loading }
            reading, cmd, NoOp

    | Closed -> { model with IsOpen = false }, Cmd.none, NoOp

    | SessionReadAnswered (version, _) when version <> model.SessionReadVersion -> model, Cmd.none, NoOp

    | SessionReadAnswered (_, answer) ->
        match model.Phase, answer with
        | FetchRecovering recovery, Ok session -> recover recovery session model
        | FetchRecovering recovery, Error reason -> recoveryReadFailed recovery reason model
        | FetchReadingFailure (message, before), answer -> failureRead message before answer model, Cmd.none, NoOp
        // Das Lesen vor dem Start scheitert: es ging kein Start verloren.
        | _, Error reason -> failed (sessionReadFailedMessage reason) model, Cmd.none, NoOp
        | phase, Ok session ->
            match phase, session with
            // Der Auftrag „Abrufen“ startet erst jetzt, und nur ohne laufende Sitzung (ADR 0071).
            | FetchOrdered, (None | Some { Status = (Completed | Failed _) }) ->
                let started, cmd = startWith ports { model with Session = Success session }
                started, cmd, NoOp
            // Eine Sitzung wartet auf die TAN: das Sheet zeigt sie, auch wenn es inzwischen zu ist.
            | _, Some ({ Status = AwaitingTan } as waiting) ->
                let model', external = settled waiting model
                model', Cmd.none, external
            // Eine Sitzung läuft (zweites Gerät, Neuladen): das Sheet folgt ihr im Takt des Nachlesens bis zum Ende und
            // startet nie selbst (ADR 0071). Früher stand hier `FetchIdle`, und „Rufe ab…“ blieb für immer stehen.
            | FetchOrdered, Some running ->
                let recovery = { Cause = RunningSession; ReadsLeft = interruptedStartReadLimit; ReadPlanned = false; Before = None }
                recover recovery (Some running) { model with Session = Success session; Phase = FetchRecovering recovery }
            | _ -> { model with Phase = FetchIdle; Session = Success session }, Cmd.none, NoOp

    | SyncStarted answer ->
        let before = match model.Phase with FetchStarting before -> before | _ -> None
        let model = { model with Phase = FetchIdle; SessionReadVersion = model.SessionReadVersion + 1 }
        match answer with
        | Ok (TanRequired session) ->
            let model', external = settled session model
            model', Cmd.none, external
        | Ok (Fetched session) ->
            let model', external = settled session model
            model', Cmd.none, external
        | Error err -> runFailed ports err before model

    | SyncStartInterrupted reason ->
        let before = match model.Phase with FetchStarting before -> before | _ -> None
        recoverFrom ports reason before model

    | InterruptedStartReadDue readsLeft ->
        match model.Phase with
        | FetchRecovering recovery when recovery.ReadPlanned && recovery.ReadsLeft = readsLeft ->
            let reading, cmd = readSession ports { model with Phase = FetchRecovering { recovery with ReadPlanned = false } }
            reading, cmd, NoOp
        // Das Nachlesen endete inzwischen, oder der Takt gehört zu einem früheren Abbruch.
        | _ -> model, Cmd.none, NoOp

    | ConfirmTan ->
        match model.Phase, model.Session with
        | FetchIdle, Success (Some session) when session.Status = AwaitingTan ->
            let call = ports.ConfirmTan session.Id
            { model with
                Phase = FetchConfirmingTan
                SessionReadVersion = model.SessionReadVersion + 1
                Session = Success (Some { session with Status = FetchingTransactions }) },
            Cmd.OfAsync.either (fun () -> call) () TanConfirmed (fun ex -> TanConfirmInterrupted (Retry.failureText ex)),
            NoOp
        | _ -> model, Cmd.none, NoOp

    | TanConfirmed (Ok session) ->
        let model', external = settled session model
        model', Cmd.none, external

    // Die Bestätigung beendet dieselbe Sitzung: die gelesene ist das Ergebnis.
    | TanConfirmed (Error err) -> runFailed ports err None model

    | TanConfirmInterrupted reason ->
        // Die Bestätigung beendet dieselbe Sitzung: jede gelesene Sitzung ist das Ergebnis. Wartet sie
        // noch auf die TAN, kam die Bestätigung nicht an, und das Sheet zeigt die TAN wieder.
        recoverFrom ports reason None model

    | CancelSync ->
        match model.Session with
        | Success (Some session) ->
            let call = ports.CancelSync session.Id
            { model with IsOpen = false; Session = Success None; SessionReadVersion = model.SessionReadVersion + 1 },
            Cmd.OfAsync.either (fun () -> call) () SyncCancelled (fun ex -> SyncCancelled (Error (SyncError.DatabaseError ("cancel_sync", Retry.failureText ex)))),
            NoOp
        | _ -> { model with IsOpen = false }, Cmd.none, NoOp

    // Der Server hat die offene TAN verworfen: die Karte Comdirect zeigt sonst weiter „TAN offen“.
    | SyncCancelled (Ok ()) -> model, Cmd.none, BankStatusMayHaveChanged
    // Das Sheet ist schon zu, die Sitzung im Modell verworfen: kein „Erneut“, ein neuer Abruf liest sie wieder (ADR 0071).
    | SyncCancelled (Error err) -> model, Cmd.none, ShowFeedback (FeedbackError, "Nicht abgebrochen", Some (syncErrorText err))

    | ReviewRequested -> { model with IsOpen = false }, Cmd.none, OpenReview

    | TanEntryRequested -> { model with IsOpen = false }, Cmd.none, OpenConsorsCard

    // Das Ergebnis steht noch im Modell: das Sheet zeigt es, ohne zu lesen oder zu starten.
    | ResultShown -> opened model, Cmd.none, NoOp

    // „Erneut abrufen“ im Fehlerzustand: derselbe Weg wie „Abrufen“ (lesen, starten nur ohne laufende Sitzung, ADR
    // 0071). Ein noch nicht gezeigter Satz zur verschwundenen Sitzung steht schon da, gelesen wird trotzdem.
    | RetryRequested ->
        let model = if model.Phase = FetchGoneUnseen then { model with Phase = FetchIdle } else model
        updateWith ports Opened model

let update (msg: Msg) (model: Model) : Model * Cmd<Msg> * ExternalMsg =
    updateWith livePorts msg model
