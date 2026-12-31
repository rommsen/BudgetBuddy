module Tests.SyncStartOrderTests

// design-system-k6kfw, Review-Fund: „Abrufen“ schickte `NavigateTo SyncFlow` und `StartSync` zugleich. Kam die
// Lesantwort der Sitzung vor der von `startSync` mit keiner oder einer abgeschlossenen Sitzung zurück, stand der
// Startknopf da, obwohl der Start lief; ein zweiter Tipp löste ein zweites `startSync` aus, womöglich eine zweite
// Push-TAN (ADR 0071). Und „Abrufen“ startete blind, auch wenn eine Sitzung auf die Bank wartete.
//
// Seit banking-import-d0fey (ADR 0093) ist „Abrufen“ ein Sheet (`Components.Fetch`). Die Aufzählung geht jede
// Reihenfolge von „Abrufen“, Schließen, Lesantworten, Antwort, Fehler und Verlust von `startSync`, „Ich habe
// bestätigt“, Antwort, Fehler und Verlust von `confirmTan`, „Abbrechen“ und dessen Antwort (gelungen oder
// gescheitert) durch das echte `update` (Doktrin Punkt 20, Vorbild `moveWays`). Lesantworten kommen in jeder
// Reihenfolge, auch die von vor dem Start nach dessen Antwort. Das Orakel führt einen eigenen Stand des Servers und der offenen Aufrufe, es glaubt nicht
// dem Modell.
//
// Review zu banking-import-gjm4f: dazu kommen der Takt des Nachlesens und „auf anderem Gerät abgebrochen“ (der Server
// verwirft eine laufende Sitzung, ohne dass dieses Sheet etwas tat). Folgt das Sheet so einer Sitzung bei
// geschlossenem Sheet, springt es für den Satz `sessionGoneMessage` nicht auf (Roman, 2026-12-03); das nächste Öffnen
// zeigt ihn ohne zu lesen, das übernächste liest.

open Expecto
open Shared.Domain
open Types
open Components.Fetch.Types
open Components.Fetch.State

let private session (status: SyncSessionStatus) : SyncSession =
    { Id = SyncSessionId (System.Guid.Parse "00000000-0000-4000-8000-00000000a5a1")
      StartedAt = System.DateTime(2026, 11, 11)
      CompletedAt = None
      Status = status
      Trigger = Manual
      Counts = emptyFetchCounts
      Banks = [] }

/// Die Sitzung, die `startSync` auf dem Server anlegt: sie wartet auf die TAN.
/// Jeder Start legt eine neue Sitzung an, `startedAs 0` ist die, die schon vor dem ersten Start wartet.
let private startedAs (n: int) : SyncSession =
    { session AwaitingTan with Id = SyncSessionId (System.Guid.Parse $"00000000-0000-4000-8000-00000000b00{n}") }

/// Dieselbe Sitzung nach Abruf und Buchen.
let private bookedAs (n: int) = { startedAs n with Status = Completed; Counts = { emptyFetchCounts with NewEntries = 2 } }

/// Dieselbe Sitzung, wenn Start oder TAN-Bestätigung mit Fehler enden.
let private failedAs (n: int) = { startedAs n with Status = Failed "Die Bank antwortet nicht." }

/// Der Server arbeitet an einer Sitzung: ein Start wäre eine zweite Challenge.
let private running (server: SyncSession option) : bool =
    match server with
    | Some { Status = (AwaitingBankAuth | AwaitingTan | FetchingTransactions) } -> true
    | _ -> false

/// Zähler der Ports. Die Asyncs enden nie: die Antworten schickt die Aufzählung selbst.
let mutable private reads = 0
let mutable private starts = 0
let mutable private confirms = 0
let mutable private cancels = 0

let private never<'T> : Async<'T> = Async.FromContinuations(fun _ -> ())

let private ports : FetchPorts =
    { GetCurrentSession = fun () -> reads <- reads + 1; never
      StartSync = fun () -> starts <- starts + 1; never
      ConfirmTan = fun _ -> confirms <- confirms + 1; never
      CancelSync = fun _ -> cancels <- cancels + 1; never }

/// Der Satz zur verschwundenen Sitzung bei geschlossenem Sheet.
type private GoneSentence =
    | NoGone
    /// Er kam bei geschlossenem Sheet und wartet aufs nächste Öffnen.
    | GoneWaiting
    /// Das Öffnen hat ihn gezeigt; das nächste „Abrufen“ liest.
    | GoneShown
    | GoneDone

/// Stand der Aufzählung. Alles außer `Model` führt das Orakel selbst.
type private Walk = {
    Model: Model
    /// Der Stand auf dem Server.
    Server: SyncSession option
    /// Offene Lesevorgänge: Stand des Lesens und was der Server beim Lesen liefern kann.
    OpenReads: (int * SyncSession option list) list
    /// Ein `startSync` ist unterwegs.
    PendingStart: bool
    /// Ein `confirmTan` ist unterwegs.
    PendingConfirm: bool
    /// Ein `cancelSync` ist unterwegs. Der Server bricht sofort ab, die Antwort kommt danach, gelungen oder
    /// mit Fehler (verlorene Antwort). Eine Sitzung, die nach gescheitertem Abbruch weiter wartet, zählt die
    /// Aufzählung nicht auf: liest „Abrufen“ sie während des Abbruchs, steht die TAN einer abgebrochenen
    /// Sitzung da, und „Ich habe bestätigt“ scheitert am Server (Kann-Sammlung banking-import).
    PendingCancel: bool
    /// Die Sitzung wurde auf einem anderen Gerät abgebrochen.
    OtherCancelled: bool
    /// Der Satz zur verschwundenen Sitzung, wie ihn das Orakel sieht.
    Gone: GoneSentence
    Ticks: int
    Starts: int
    Opens: int
    Closes: int
    Confirms: int
    Cancels: int
    /// „Erneut abrufen“ im Fehlerzustand (banking-import-zm271).
    Retries: int
    Lost: int
}

let private fail (path: string list) (text: string) =
    failtest $"""{text}: {String.concat ", " (List.rev path)}"""

/// Schickt eine Nachricht durch das echte `update` und prüft jeden Aufruf.
let private apply (path: string list) (msg: Msg) (walk: Walk) : Walk =
    let readsBefore, startsBefore, confirmsBefore, cancelsBefore = reads, starts, confirms, cancels
    let model, _, _ = updateWith ports msg walk.Model
    let walk =
        if reads > readsBefore then
            let possible = [ walk.Server ]
            { walk with OpenReads = (model.SessionReadVersion, possible) :: walk.OpenReads }
        else walk
    let walk =
        if starts > startsBefore then
            if walk.PendingStart then fail path "zweites startSync, während das erste läuft"
            if walk.PendingConfirm then fail path "startSync, während confirmTan läuft"
            if running walk.Server then fail path "startSync bei laufender Sitzung"
            { walk with PendingStart = true; Starts = walk.Starts + 1; Server = Some (startedAs (walk.Starts + 1)) }
        else walk
    let walk =
        if confirms > confirmsBefore then
            if walk.PendingConfirm then fail path "zweites confirmTan, während das erste läuft"
            // Nach einem Abbruch auf dem anderen Gerät weiß das Sheet nichts davon: der Server lehnt dann ab.
            if walk.Server <> Some (startedAs walk.Starts) && not walk.OtherCancelled then
                fail path "confirmTan ohne wartende TAN auf dem Server"
            { walk with PendingConfirm = true }
        else walk
    let walk =
        if cancels > cancelsBefore then { walk with PendingCancel = true; Server = None }
        else walk
    // Was Roman tun oder lesen muss, steht nach einer Antwort im offenen Sheet, auch wenn er es geschlossen
    // hatte (Review-Fund zu banking-import-d0fey: die Push-TAN lief sonst unbemerkt ab).
    let isAnswer =
        match msg with
        | SessionReadAnswered _ | SyncStarted _ | TanConfirmed _ -> true
        | _ -> false
    let screen = sheetScreen model
    let surfaces = match screen with TanScreen | ErrorScreen _ -> true | _ -> false
    // Ausnahme (Roman, 2026-12-03, banking-import-gjm4f): verschwindet eine Sitzung, der das Sheet nur folgt (auf dem
    // anderen Gerät abgebrochen), springt ein geschlossenes Sheet nicht auf. Ein Lesen ist dann die einzige Antwort.
    let goneWhileClosed =
        walk.OtherCancelled
        && not walk.Model.IsOpen
        && (match msg with SessionReadAnswered _ -> true | _ -> false)
        && screen = ErrorScreen sessionGoneMessage
        && screen <> sheetScreen walk.Model
    let walk =
        if goneWhileClosed then
            if model.IsOpen then fail path "das Sheet springt für den Satz zur verschwundenen Sitzung auf"
            { walk with Gone = GoneWaiting }
        else
            if isAnswer && surfaces && screen <> sheetScreen walk.Model && not model.IsOpen then
                fail path "TAN oder Fehler bei geschlossenem Sheet"
            walk
    // Das Öffnen im wartenden Satz zeigt ihn und liest nicht; das nächste „Abrufen“ liest.
    let walk =
        match msg, walk.Gone with
        | Opened, GoneWaiting ->
            if reads > readsBefore then fail path "Abrufen liest, obwohl der Satz zur verschwundenen Sitzung wartet"
            if screen <> ErrorScreen sessionGoneMessage then fail path "Abrufen zeigt den wartenden Satz nicht"
            { walk with Gone = GoneShown }
        | Opened, GoneShown ->
            if reads = readsBefore then fail path "Abrufen nach dem gezeigten Satz liest nicht"
            { walk with Gone = GoneDone }
        | RetryRequested, GoneShown ->
            if reads = readsBefore then fail path "Erneut abrufen nach dem gezeigten Satz liest nicht"
            { walk with Gone = GoneDone }
        | _ -> walk
    { walk with Model = model }

/// Die möglichen nächsten Ereignisse. `None` ist ein Ereignis außerhalb des Sheets (anderes Gerät), ohne Nachricht.
let private events (walk: Walk) : (string * Msg option * (Walk -> Walk)) list =
    // Nach dem gezeigten Satz gibt es ein Schließen und ein „Abrufen“ mehr, damit das Lesen danach erreicht wird.
    let extra = if walk.Gone = GoneShown then 1 else 0
    [ if walk.Opens < 2 + extra then
          "Abrufen", Some Opened, (fun w -> { w with Opens = w.Opens + 1 })
      if walk.Model.IsOpen && walk.Closes < 1 + extra then
          "Schließen", Some Closed, (fun w -> { w with Closes = w.Closes + 1 })
      for version, possible in walk.OpenReads do
          let drop (w: Walk) = { w with OpenReads = w.OpenReads |> List.filter (fun (v, _) -> v <> version) }
          for answer in List.distinct (possible @ [ walk.Server ]) do
              $"Lesantwort {version}: %A{answer |> Option.map (fun s -> s.Status)}", Some (SessionReadAnswered (version, Ok answer)), drop
      if walk.PendingStart then
          "Startantwort TAN", Some (SyncStarted (Ok (TanRequired (startedAs walk.Starts)))), (fun w -> { w with PendingStart = false })
          "Startantwort Fehler", Some (SyncStarted (Error (SyncError.TransactionFetchFailed "Die Bank antwortet nicht."))), (fun w -> { w with PendingStart = false; Server = Some (failedAs walk.Starts) })
          if walk.Lost < 1 then
              "Start verloren", Some (SyncStartInterrupted "Http error (0)"), (fun w -> { w with PendingStart = false; Lost = w.Lost + 1 })
      if walk.PendingConfirm && walk.Server.IsNone then
          // Auf dem anderen Gerät abgebrochen: der Server kennt die Sitzung nicht mehr.
          "TAN-Antwort Sitzung weg", Some (TanConfirmed (Error (SyncError.SessionNotFound (System.Guid.Parse "00000000-0000-4000-8000-00000000b001")))), (fun w -> { w with PendingConfirm = false })
          if walk.Lost < 1 then
              "TAN verloren", Some (TanConfirmInterrupted "Http error (0)"), (fun w -> { w with PendingConfirm = false; Lost = w.Lost + 1 })
      elif walk.PendingConfirm then
          "TAN-Antwort", Some (TanConfirmed (Ok (bookedAs walk.Starts))), (fun w -> { w with PendingConfirm = false; Server = Some (bookedAs walk.Starts) })
          "TAN-Antwort Fehler", Some (TanConfirmed (Error (SyncError.ComdirectAuthFailed (Server.BankPort.comdirectErrorToString ComdirectError.TanChallengeExpired)))), (fun w -> { w with PendingConfirm = false; Server = Some (failedAs walk.Starts) })
          if walk.Lost < 1 then
              "TAN verloren", Some (TanConfirmInterrupted "Http error (0)"), (fun w -> { w with PendingConfirm = false; Server = Some (bookedAs walk.Starts); Lost = w.Lost + 1 })
      // Der Takt des Nachlesens: die Pause ist um.
      match walk.Model.Phase with
      | FetchRecovering recovery when recovery.ReadPlanned && walk.Ticks < 1 ->
          "Takt", Some (InterruptedStartReadDue recovery.ReadsLeft), (fun w -> { w with Ticks = w.Ticks + 1 })
      | _ -> ()
      // Ein anderes Gerät bricht die laufende Sitzung ab. Nicht während eines eigenen Starts oder Abbruchs: deren
      // Antworten zählt die Aufzählung über den Stand des Servers auf. Während `confirmTan` schon: der Server antwortet
      // dann mit `SessionNotFound` oder die Antwort geht verloren.
      if running walk.Server && not walk.OtherCancelled && not walk.PendingStart && not walk.PendingCancel then
          "auf anderem Gerät abgebrochen", None, (fun w -> { w with OtherCancelled = true; Server = None })
      if walk.Model.IsOpen && walk.Confirms < 1 && sheetScreen walk.Model = TanScreen then
          "Ich habe bestätigt", Some ConfirmTan, (fun w -> { w with Confirms = w.Confirms + 1 })
      if walk.Model.IsOpen && walk.Cancels < 1 && sheetScreen walk.Model = TanScreen && not walk.PendingConfirm then
          "Abbrechen", Some CancelSync, (fun w -> { w with Cancels = w.Cancels + 1 })
      // banking-import-zm271: „Erneut abrufen“ geht denselben Weg wie „Abrufen“ und hält dieselben Regeln.
      if walk.Model.IsOpen && walk.Retries < 1 && (match sheetScreen walk.Model with ErrorScreen _ -> true | _ -> false) then
          "Erneut abrufen", Some RetryRequested, (fun w -> { w with Retries = w.Retries + 1 })
      if walk.PendingCancel then
          "Abbruch-Antwort", Some (SyncCancelled (Ok ())), (fun w -> { w with PendingCancel = false })
          "Abbruch-Antwort Fehler", Some (SyncCancelled (Error (SyncError.DatabaseError ("cancel_sync", "weg")))), (fun w -> { w with PendingCancel = false }) ]

let private check (path: string list) (walk: Walk) =
    if walk.Model.IsOpen && (walk.PendingStart || walk.PendingConfirm) && sheetScreen walk.Model <> RunningScreen then
        fail path "das Sheet zeigt etwas anderes als „Rufe ab…“, während der Abruf läuft"

/// Am Ende: ist jede Lesantwort da und lag keine laufende Sitzung vor, hat der Auftrag gestartet.
let private checkEnd (initial: SyncSession option) (path: string list) (walk: Walk) =
    if walk.Opens > 0 && walk.OpenReads.IsEmpty && not (running initial) && walk.Starts = 0 then
        fail path "Auftrag ohne Start"
    // Früher „Lesen von vor dem Start überschreibt die wartende Sitzung“ (SyncFlow): kam die Lesantwort von
    // vor dem Start nach der Startantwort, stand „Rufe ab…“ statt der TAN da, bis die Push-TAN ablief.
    let waiting = match walk.Server with Some { Status = AwaitingTan } -> true | _ -> false
    if waiting && sheetScreen walk.Model <> TanScreen then
        fail path "die wartende TAN ist verdeckt"
    // banking-import-nqgt0: nach einem Fehler liest das Sheet die Sitzung, danach steht der Fehler da.
    match walk.Model.Phase with
    | FetchReadingFailure _ -> fail path "das Sheet bleibt nach einem Fehler beim Lesen stehen"
    | _ -> ()

/// Geht alle Reihenfolgen durch. Liefert die Zahl der Enden und ob der Satz zur verschwundenen Sitzung einmal
/// gezeigt und danach neu gelesen wurde.
let private explore (initial: SyncSession option) : int * bool =
    let seen = System.Collections.Generic.HashSet<Walk>(HashIdentity.Structural)
    let mutable ends = 0
    let mutable goneDone = false
    let rec visit (path: string list) (walk: Walk) =
        if seen.Add walk then
            check path walk
            if walk.Gone = GoneDone then goneDone <- true
            match events walk with
            | [] ->
                checkEnd initial path walk
                ends <- ends + 1
            | steps ->
                for name, msg, mark in steps do
                    let next =
                        match msg with
                        | Some msg -> apply (name :: path) msg (mark walk)
                        | None -> mark walk
                    visit (name :: path) next
    let start =
        { Model = { init with Session = Success initial }
          Server = initial
          OpenReads = []
          PendingStart = false
          PendingConfirm = false
          PendingCancel = false
          OtherCancelled = false
          Gone = NoGone
          Ticks = 0
          Starts = 0
          Opens = 0
          Closes = 0
          Confirms = 0
          Cancels = 0
          Retries = 0
          Lost = 0 }
    visit [] start
    ends, goneDone

[<Tests>]
let startOrderTests =
    // Geteilt: die Zähler `reads`, `starts`, `confirms` und `cancels` dieses Moduls, jeder Fall zählt an ihnen.
    // Billig (fünf Fälle unter 0,1 s), darum ohne eigene Gruppe.
    testSequenced <| testList "Abrufen startet erst nach dem Lesen der Sitzung" [
        // Der letzte Wert: folgt das Sheet hier einer laufenden Sitzung, die auf dem anderen Gerät abgebrochen wird, muss
        // die Aufzählung den wartenden Satz zeigen und danach neu lesen (sonst prüft das Orakel dazu nichts).
        for name, initial, followsRunning in
            [ "ohne Sitzung", None, false
              "mit beendeter Sitzung", Some (session Completed), false
              "während die Bank verbindet", Some (session AwaitingBankAuth), true
              "während Umsätze abgerufen werden", Some (session FetchingTransactions), true
              "während auf die TAN gewartet wird", Some (startedAs 0), false ] do
            test $"In jeder Reihenfolge höchstens ein Start und eine TAN-Bestätigung, nie bei laufender Sitzung ({name})" {
                let ends, goneDone = explore initial
                Expect.isGreaterThan ends 0 "die Aufzählung erreicht Enden"
                if followsRunning then
                    Expect.isTrue goneDone "der Satz zur verschwundenen Sitzung wird gezeigt und danach neu gelesen"
            }
    ]
