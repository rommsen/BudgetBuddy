/// Der Takt der Nachrichten über ntfy (ledger-g47hp, ADR 0123): prüft je Minute, wem eine Nachricht zusteht, sendet und trägt
/// danach die gemeldeten Fragen ein.
module Server.NtfyWorker

open System
open System.Threading
open Microsoft.Extensions.Hosting
open Server.Notifications

/// Der Takt, in dem der Dienst prüft, ob eine Nachricht fällig ist.
let tickPeriod = TimeSpan.FromMinutes 1.0

type ReportPorts = {
    UtcNow: unit -> DateTime
    LoadPending: unit -> Async<Pending>
    /// Gilt der Empfänger noch? Gefragt direkt vor dem Senden: hängt ntfy beim ersten, ist der Stand beim nächsten alt.
    StillCurrent: Recipient -> Async<bool>
    MarkNotified: DateTime -> Guid list -> Async<unit>
    Send: NtfyMessage -> Async<SendResult>
    Log: string -> unit
}

/// Der Fehler fürs Log ohne seinen Text: der Typname, bei der Datenbank dazu ihr Code (gesperrt, Platte voll, Tabelle fehlt).
let errorName (ex: exn) : string =
    match ex with
    | :? Microsoft.Data.Sqlite.SqliteException as failure -> $"SqliteException, Code {failure.SqliteErrorCode}"
    | _ -> ex.GetType().Name

/// Trägt gesendete Fragen ein. Scheitert es, bleiben sie im Gedächtnis und der nächste Takt holt es nach.
let private saveSent (ports: ReportPorts) (memory: DeliveryMemory) : Async<unit> =
    async {
        let unsaved = memory.Unsaved
        if not unsaved.IsEmpty then
            try
                do! ports.MarkNotified (ports.UtcNow ()) (Set.toList unsaved)
                memory.Saved unsaved
            with ex ->
                ports.Log $"Gemeldete Fragen nicht eingetragen: {errorName ex}"
    }

/// Ein Takt. Erst senden, nach der Annahme genau die gezählten Fragen eintragen: Ein Absturz dazwischen gibt höchstens eine
/// doppelte Nachricht, andersherum ginge eine verloren. Ohne `publicUrl` tut er nichts.
let reportQuestionsWith (publicUrl: string option) (memory: DeliveryMemory) (ports: ReportPorts) : Async<unit> =
    async {
        match publicUrl with
        | None -> ()
        | Some url ->
            do! saveSent ports memory
            let! pending = ports.LoadPending ()
            for recipient in pending.Recipients do
                let user, topic = recipient.UserId, recipient.Topic
                let now = ports.UtcNow ()
                let questions =
                    questionsToReport recipient.EnabledSince (Set.union pending.Reported memory.Unsaved) user pending.OpenQuestions
                let mayTry = isDue now questions && memory.MayTry (user, topic, now)
                let! current = if mayTry then ports.StillCurrent recipient else async.Return false
                if current then
                    match! ports.Send { Topic = topic; Sentence = questionSentence pending.Names questions; Click = url } with
                    | Delivered ->
                        memory.Forget user
                        memory.Sent (questions |> List.map (fun q -> q.QuestionId))
                        do! saveSent ports memory
                    | Rejected status ->
                        memory.Refused (user, topic, status)
                        ports.Log $"ntfy hat eine Nachricht abgelehnt: Status {status}"
                    | NotAccepted status ->
                        memory.Failed (user, topic, now)
                        ports.Log $"ntfy hat eine Nachricht nicht angenommen: Status {status}"
                    | NoAnswer reason ->
                        memory.Failed (user, topic, now)
                        ports.Log $"Keine Antwort von ntfy: {reason}"
    }

let private livePorts : ReportPorts = {
    UtcNow = fun () -> DateTime.UtcNow
    LoadPending = Notifications.loadPendingWith Persistence.getConnection
    StillCurrent = Notifications.isCurrentWith Persistence.getConnection
    MarkNotified = Notifications.markNotifiedWith Persistence.getConnection
    Send = Notifications.liveSend
    Log = eprintfn "%s"
}

/// Der Takt des laufenden Servers.
let runTick () : Async<unit> =
    reportQuestionsWith (Notifications.livePublicUrl ()) Notifications.liveMemory livePorts

/// Treibt die Nachrichten im festen Takt, gebaut wie `AutoFetchWorker`: registriert nur in `Program.fs` (ADR 0071 Punkt 8),
/// ein Fehler beendet ihn nicht, gemeldet wird nur `errorName`, das Beenden bricht einen laufenden Takt ab.
type NtfyWorker(tick: unit -> Async<unit>, period: TimeSpan) =
    inherit BackgroundService()

    let guarded =
        async {
            try
                do! tick ()
            with ex ->
                eprintfn "Nachrichten über ntfy gescheitert: %s" (errorName ex)
        }

    override _.ExecuteAsync(stopping: CancellationToken) =
        task {
            use timer = new PeriodicTimer(period)
            try
                while not stopping.IsCancellationRequested do
                    let! _ = timer.WaitForNextTickAsync(stopping)
                    do! Async.StartAsTask(guarded, cancellationToken = stopping).WaitAsync(stopping)
            with :? OperationCanceledException -> ()
        }
