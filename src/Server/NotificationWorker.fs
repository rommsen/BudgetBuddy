/// Der Takt der Nachrichten über Web-Push (ledger-fkbqw, ADR 0124): prüft je Minute, wem eine Nachricht zu neuen Fragen oder zum
/// Verlust der Bankverbindung zusteht, sendet und trägt danach ein, was gemeldet ist.
module Server.NotificationWorker

open System
open System.Threading
open Microsoft.Extensions.Hosting
open Shared.Domain
open Ledger.Events
open Server.Users
open Server.Notifications

/// Der Takt, in dem der Dienst prüft, ob eine Nachricht fällig ist.
let tickPeriod = TimeSpan.FromMinutes 1.0

type ReportPorts = {
    UtcNow: unit -> DateTime
    LoadPending: unit -> Async<Pending>
    /// Gilt der Empfänger noch? Gefragt direkt vor dem Senden: hängt der Push-Dienst beim ersten, ist der Stand beim nächsten alt.
    StillCurrent: Recipient -> Async<bool>
    MarkNotified: DateTime -> Guid list -> Async<unit>
    LoadPendingLoss: unit -> Async<PendingLoss option>
    /// Ist der Verlust noch offen, und meldet das Gerät ihn noch? Gefragt wie `StillCurrent`.
    LossStillCurrent: Server.BankConnectionLoss.OpenLoss -> Recipient -> Async<bool>
    MarkLossNotified: DateTime -> Guid -> Async<unit>
    /// Löscht ein Abo, das der Push-Dienst nicht mehr kennt.
    RemoveDevice: Shared.Api.DeviceSubscription -> Async<unit>
    Send: PushNotice -> Async<SendResult>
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
        let unsaved = memory.UnsavedQuestions.Ids
        if not unsaved.IsEmpty then
            try
                do! ports.MarkNotified (ports.UtcNow ()) (Set.toList unsaved)
                memory.UnsavedQuestions.Saved unsaved
            with ex ->
                ports.Log $"Gemeldete Fragen nicht eingetragen: {errorName ex}"
    }

/// Wie `saveSent` für gemeldete Verluste der Bankverbindung.
let private saveSentLosses (ports: ReportPorts) (memory: DeliveryMemory) : Async<unit> =
    async {
        try
            for loss in memory.UnsavedLosses.Ids do
                do! ports.MarkLossNotified (ports.UtcNow ()) loss
                memory.UnsavedLosses.Saved [ loss ]
        with ex ->
            ports.Log $"Gemeldeter Verlust der Bankverbindung nicht eingetragen: {errorName ex}"
    }

/// Schickt eine Nachricht an ein Gerät und merkt sich den Ausgang. Nach der Annahme läuft `delivered`.
let private notifyDevice (memory: DeliveryMemory) (ports: ReportPorts) (notice: PushNotice) (delivered: unit -> Async<unit>) : Async<unit> =
    async {
        let endpoint = notice.Subscription.Endpoint
        match! ports.Send notice with
        | Delivered ->
            memory.Forget endpoint
            do! delivered ()
        | Gone ->
            try
                do! ports.RemoveDevice notice.Subscription
                memory.Forget endpoint
                ports.Log "Ein Abo gibt es beim Push-Dienst nicht mehr, gelöscht"
            with ex ->
                memory.Failed (endpoint, ports.UtcNow ())
                ports.Log $"Abgelaufenes Abo nicht gelöscht: {errorName ex}"
        | Rejected status ->
            memory.Refused (endpoint, status)
            ports.Log $"Push-Dienst hat eine Nachricht abgelehnt: Status {status}"
        | NotAccepted status ->
            memory.Failed (endpoint, ports.UtcNow ())
            ports.Log $"Push-Dienst hat eine Nachricht nicht angenommen: Status {status}"
        | NoAnswer reason ->
            memory.Failed (endpoint, ports.UtcNow ())
            ports.Log $"Keine Antwort vom Push-Dienst: {reason}"
        | NoKeys ->
            memory.Failed (endpoint, ports.UtcNow ())
            ports.Log "Nachricht nicht gesendet: Schlüssel nicht lesbar"
    }

/// Ein Takt. Erst senden, nach der Annahme genau die gezählten Fragen eintragen: Ein Absturz dazwischen gibt höchstens eine
/// doppelte Nachricht, andersherum ginge eine verloren. Ohne `publicUrl` tut er nichts.
///
/// Fällig ist eine Nachricht je Nutzer, damit alle seine Geräte sie im selben Takt bekommen. Es zählen nur Geräte, die
/// gerade dürfen: Die alten Fragen eines Geräts in der Pause hebelten sonst das Bündeln für die anderen aus.
let reportQuestionsWith (publicUrl: string option) (memory: DeliveryMemory) (ports: ReportPorts) : Async<unit> =
    async {
        match publicUrl with
        | None -> ()
        | Some url ->
            do! saveSent ports memory
            let! pending = ports.LoadPending ()
            for user, devices in pending.Recipients |> List.groupBy (fun device -> device.UserId) do
                let now = ports.UtcNow ()
                // Einmal je Nutzer: Nimmt das erste Gerät an, bekommt das zweite dieselben Fragen noch.
                let reported = Set.union pending.Reported memory.UnsavedQuestions.Ids
                let ready =
                    devices
                    |> List.filter (fun device -> memory.MayTry (device.Subscription.Endpoint, now))
                    |> List.map (fun device -> device, questionsToReport device.EnabledSince reported user pending.OpenQuestions)
                    |> List.filter (fun (_, questions) -> not questions.IsEmpty)
                if isDue now (ready |> List.collect snd) then
                    for device, questions in ready do
                        let! current = ports.StillCurrent device
                        if current then
                            let notice =
                                { Subscription = device.Subscription; Sentence = questionSentence pending.Names questions
                                  Target = questionsTarget; Tag = questionsTag; Sender = url }
                            do! notifyDevice memory ports notice (fun () ->
                                memory.UnsavedQuestions.Sent (questions |> List.map (fun q -> q.QuestionId))
                                saveSent ports memory)
    }

/// Ein Takt für den Verlust der Bankverbindung (banking-import-r9tfx), an Romans Geräte mit diesem Schalter. Wie bei Fragen:
/// erst senden, dann eintragen; gemeldet ist er, sobald ein Gerät angenommen hat. `zone` ist Europe/Berlin.
let reportLossWith (publicUrl: string option) (zone: TimeZoneInfo) (memory: DeliveryMemory) (ports: ReportPorts) : Async<unit> =
    async {
        match publicUrl with
        | None -> ()
        | Some url ->
            do! saveSentLosses ports memory
            match! ports.LoadPendingLoss () with
            | Some pending when not (memory.UnsavedLosses.Ids.Contains pending.Loss.Id) && isLossDue zone (ports.UtcNow ()) pending.Loss.LostAt ->
                for device in pending.Recipients do
                    if memory.MayTry (device.Subscription.Endpoint, ports.UtcNow ()) then
                        let! current = ports.LossStillCurrent pending.Loss device
                        if current then
                            let notice =
                                { Subscription = device.Subscription; Sentence = bankLossSentence
                                  Target = bankLossTarget; Tag = bankLossTag; Sender = url }
                            do! notifyDevice memory ports notice (fun () ->
                                memory.UnsavedLosses.Sent [ pending.Loss.Id ]
                                saveSentLosses ports memory)
            | _ -> ()
    }

/// Beide Arten nacheinander. Scheitert die eine, läuft die andere trotzdem.
let reportAllWith (publicUrl: string option) (zone: TimeZoneInfo) (memory: DeliveryMemory) (ports: ReportPorts) : Async<unit> =
    async {
        for report in [ reportQuestionsWith publicUrl memory ports; reportLossWith publicUrl zone memory ports ] do
            try
                do! report
            with ex ->
                ports.Log $"Takt der Nachrichten gescheitert: {errorName ex}"
    }

let private livePorts : ReportPorts = {
    UtcNow = fun () -> DateTime.UtcNow
    LoadPending = Notifications.loadPendingWith Persistence.getConnection
    StillCurrent = Notifications.isCurrentWith Persistence.getConnection
    MarkNotified = Notifications.markNotifiedWith Persistence.getConnection
    LoadPendingLoss = Notifications.loadPendingLossWith Persistence.getConnection
    LossStillCurrent = Notifications.isLossCurrentWith Persistence.getConnection
    MarkLossNotified = Notifications.markLossNotifiedWith Persistence.getConnection
    RemoveDevice = Notifications.removeDeviceWith Persistence.getConnection
    Send = Notifications.liveSend
    Log = eprintfn "%s"
}

/// Der Takt des laufenden Servers. `zone` ist Europe/Berlin.
let runTick (zone: TimeZoneInfo) () : Async<unit> =
    reportAllWith (Notifications.livePublicUrl ()) zone Notifications.liveMemory livePorts

/// Treibt die Nachrichten im festen Takt, gebaut wie `AutoFetchWorker`: registriert nur in `Program.fs` (ADR 0071 Punkt 8),
/// ein Fehler beendet ihn nicht, gemeldet wird nur `errorName`, das Beenden bricht einen laufenden Takt ab.
type NotificationWorker(tick: unit -> Async<unit>, period: TimeSpan) =
    inherit BackgroundService()

    let guarded =
        async {
            try
                do! tick ()
            with ex ->
                eprintfn "Takt der Nachrichten gescheitert: %s" (errorName ex)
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
