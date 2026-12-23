/// Nachrichten über ntfy an den Gefragten (ledger-g47hp, ADR 0123): wann eine fällig ist, was sie sagt, der Versand, die
/// Einstellungen je Nutzer und was BB gemeldet hat. Der Takt steht in `Server.NtfyWorker`.
///
/// Wer das Thema kennt, liest mit. Es liegt verschlüsselt in der Datenbank und steht nie in Log oder Fehlertext; an den
/// Client geht es nur über `NotificationsApi`, an den Nutzer der Anfrage.
module Server.Notifications

open System
open System.Collections.Concurrent
open System.Net.Http
open System.Security.Cryptography
open System.Text
open Microsoft.Data.Sqlite
open Dapper
open Shared.Domain
open Shared.Api
open Ledger.Events
open Server.Users

// ============================================
// Wann eine Nachricht fällig ist und was sie sagt
// ============================================

/// So lange nach der letzten Frage wartet BB, damit mehrere Fragen in einer Nachricht kommen.
let quietPeriod = TimeSpan.FromMinutes 5.0

/// So lange wartet die älteste Frage höchstens, auch wenn immer neue dazukommen.
let longestWait = TimeSpan.FromMinutes 30.0

/// Die Fragen, die `user` noch gemeldet bekommt: an ihn, seit dem Einschalten gestellt und noch nicht gemeldet. `openQuestions`
/// sind die offenen Fragen an sichtbaren Buchungen.
let questionsToReport (enabledSince: DateTime) (reported: Set<Guid>) (user: UserId) (openQuestions: EntryQuestion list) : EntryQuestion list =
    openQuestions
    |> List.filter (fun q -> q.AskedUserId = user && q.AskedAt >= enabledSince && not (reported.Contains q.QuestionId))

/// Ist für diese Fragen jetzt eine Nachricht fällig?
let isDue (now: DateTime) (questions: EntryQuestion list) : bool =
    match questions |> List.map (fun q -> q.AskedAt) with
    | [] -> false
    | askedAt -> now >= List.max askedAt + quietPeriod || now >= List.min askedAt + longestWait

/// Der Satz der Nachricht: wer gefragt hat (in der Reihenfolge der Fragen) und wie viele Fragen es sind, sonst nichts.
let questionSentence (names: UserNames) (questions: EntryQuestion list) : string =
    let askers =
        questions
        |> List.sortBy (fun q -> q.AskedAt)
        |> List.map (fun q -> q.AskedByUserId)
        |> List.distinct
        |> List.map (nameOrUnknown names)
    let who =
        match List.rev askers with
        | last :: (_ :: _ as before) -> String.Join (", ", List.rev before) + " und " + last
        | _ -> String.Concat askers
    let verb = if askers.Length = 1 then "hat" else "haben"
    let what = if questions.Length = 1 then "eine Frage" else $"{questions.Length} Fragen"
    $"{who} {verb} dir {what} gestellt"

let testSentence = "Testnachricht von BudgetBuddy"

// ============================================
// Thema
// ============================================

/// Das Thema eines Nutzers bei ntfy. Ausgegeben (`string`, `%A`) steht nur „(Thema)“, damit es in kein Log gerät.
[<CustomEquality; NoComparison; StructuredFormatDisplay("(Thema)")>]
type Topic =
    | Topic of string
    override _.ToString () = "(Thema)"
    override this.Equals other =
        match this, other with
        | Topic mine, (:? Topic as theirs) -> (let (Topic text) = theirs in text = mine)
        | _ -> false
    override this.GetHashCode () = (let (Topic text) = this in text.GetHashCode ())

/// 57 Zeichen, die sich beim Abtippen nicht verwechseln lassen (ohne I, O, l, 0 und 1).
let private topicAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789"

/// Ein neues Thema: 22 Zeichen, also 128 Bit Zufall, ohne Namen und ohne Hinweis auf BB. Am Handy (412 px) passt es ganz
/// in seine Zeile.
let newTopic () : Topic = Topic (RandomNumberGenerator.GetString (topicAlphabet, 22))

// ============================================
// Versand
// ============================================

/// Die Wurzel von ntfy. Das Thema steht im Rumpf und damit in keiner Adresse.
let private ntfyUrl = Uri "https://ntfy.sh/"

type NtfyMessage = {
    Topic: Topic
    Sentence: string
    /// Was ein Tipp auf die Nachricht öffnet: die Basis-Adresse von BB, also die Übersicht.
    Click: string
}

type SendResult =
    /// ntfy hat angenommen (2xx).
    | Delivered
    /// Abgelehnt mit 4xx außer 429: ein neuer Versuch brächte dasselbe.
    | Rejected of status: int
    /// Nicht angenommen (429, 5xx, Umleitung): später noch einmal.
    | NotAccepted of status: int
    /// Keine Antwort, der Ausgang ist offen. `reason` ist der Typname der Ausnahme, nie ihr Text.
    | NoAnswer of reason: string

let private bodyOf (message: NtfyMessage) : string =
    let (Topic topic) = message.Topic
    System.Text.Json.JsonSerializer.Serialize {| topic = topic; message = message.Sentence; click = message.Click |}

/// Schickt die Nachricht über `client`.
let sendWith (client: HttpClient) (message: NtfyMessage) : Async<SendResult> =
    async {
        try
            use request = new HttpRequestMessage (HttpMethod.Post, ntfyUrl)
            request.Content <- new StringContent (bodyOf message, Encoding.UTF8, "application/json")
            let! stopping = Async.CancellationToken
            use! response = client.SendAsync (request, HttpCompletionOption.ResponseHeadersRead, stopping) |> Async.AwaitTask
            return
                match int response.StatusCode with
                | status when status >= 200 && status < 300 -> Delivered
                | 429 -> NotAccepted 429
                | status when status >= 400 && status < 500 -> Rejected status
                | status -> NotAccepted status
        with ex ->
            return NoAnswer ((ex.GetBaseException ()).GetType().Name)
    }

/// Ein Client auf `handler` mit dem Zeitlimit des Versands.
let httpClientOn (handler: HttpMessageHandler) : HttpClient =
    let client = new HttpClient (handler)
    client.Timeout <- TimeSpan.FromSeconds 10.0
    client

/// Ohne Umleitungen: das Thema geht nur an ntfy.
let private liveHttp = lazy (httpClientOn (new SocketsHttpHandler (AllowAutoRedirect = false)))

/// `sendWith` an ntfy selbst.
let liveSend (message: NtfyMessage) : Async<SendResult> = sendWith liveHttp.Value message

/// Die Basis-Adresse von BB aus der Umgebung. Ohne sie sendet BB nichts.
let livePublicUrl () : string option =
    Server.ServerConfig.resolvePublicUrl (Environment.GetEnvironmentVariable Server.ServerConfig.publicUrlVariable)

// ============================================
// Gedächtnis des laufenden Servers
// ============================================

/// Die Pause nach dem n-ten Fehlschlag in Folge: 1, 5, 15 und danach je 60 Minuten.
let retryPause (failures: int) : TimeSpan =
    match failures with
    | n when n <= 1 -> TimeSpan.FromMinutes 1.0
    | 2 -> TimeSpan.FromMinutes 5.0
    | 3 -> TimeSpan.FromMinutes 15.0
    | _ -> TimeSpan.FromMinutes 60.0

type private Trouble =
    | RetryAfter of failures: int * nextTry: DateTime
    | RefusedByNtfy of status: int

/// Was der laufende Server über den Versand weiß, nur im Speicher: Pausen und Ablehnungen je Nutzer, dazu Fragen, die
/// gesendet, aber noch nicht eingetragen sind. Ein Neustart vergisst alles und versucht es neu. Eine Störung gilt nur für
/// das Thema, mit dem sie auftrat.
type DeliveryMemory () =
    let troubles = ConcurrentDictionary<UserId, Topic * Trouble> ()
    let unsaved = ConcurrentDictionary<Guid, unit> ()

    let troubleOf (user: UserId) (topic: Topic) =
        match troubles.TryGetValue user with
        | true, (failed, trouble) when failed = topic -> Some trouble
        | _ -> None

    member _.MayTry (user: UserId, topic: Topic, now: DateTime) : bool =
        match troubleOf user topic with
        | None -> true
        | Some (RetryAfter (_, nextTry)) -> now >= nextTry
        | Some (RefusedByNtfy _) -> false

    /// Der Status, mit dem ntfy die letzte Nachricht abgelehnt hat.
    member _.RefusedStatus (user: UserId, topic: Topic) : int option =
        match troubleOf user topic with
        | Some (RefusedByNtfy status) -> Some status
        | _ -> None

    member _.Failed (user: UserId, topic: Topic, now: DateTime) : unit =
        let failures =
            match troubleOf user topic with
            | Some (RetryAfter (before, _)) -> before + 1
            | _ -> 1
        troubles[user] <- (topic, RetryAfter (failures, now + retryPause failures))

    member _.Refused (user: UserId, topic: Topic, status: int) : unit = troubles[user] <- (topic, RefusedByNtfy status)

    /// Nach einer gelungenen Nachricht oder einer Änderung in den Einstellungen.
    member _.Forget (user: UserId) : unit = troubles.TryRemove user |> ignore

    /// Gesendete Fragen, deren Eintrag in der Datenbank noch fehlt. Ohne sie ginge bei gestörter Datenbank jede Minute
    /// dieselbe Nachricht raus.
    member _.Unsaved : Set<Guid> = unsaved.Keys |> Set.ofSeq
    member _.Sent (questions: Guid list) : unit = for id in questions do unsaved[id] <- ()
    member _.Saved (questions: Guid seq) : unit = for id in questions do unsaved.TryRemove id |> ignore

/// Das Gedächtnis des laufenden Servers: der Takt schreibt es, die Einstellungen lesen die Ablehnung.
let liveMemory = DeliveryMemory ()

// ============================================
// Speicher
// ============================================

/// Legt die Tabellen an: die Einstellungen je Nutzer (`enabled_since` leer heißt aus) und die gemeldeten Fragen.
let createSchemaOn (conn: SqliteConnection) : unit =
    conn.Execute(
        """CREATE TABLE IF NOT EXISTS user_notifications (
               user_id       TEXT NOT NULL PRIMARY KEY,
               topic         TEXT NOT NULL,
               enabled_since TEXT
           )"""
    )
    |> ignore
    conn.Execute(
        """CREATE TABLE IF NOT EXISTS question_notifications (
               question_id TEXT NOT NULL PRIMARY KEY,
               notified_at TEXT NOT NULL
           )"""
    )
    |> ignore

/// `createSchemaOn` auf der Datenbank der Anwendung, beim Start (`Program.fs`).
let initializeNotificationsSchema () =
    use conn = Persistence.getConnection ()
    createSchemaOn conn

let private timeText (time: DateTime) = time.ToString ("o", Globalization.CultureInfo.InvariantCulture)
let private timeOf (text: string) =
    DateTime.Parse (text, Globalization.CultureInfo.InvariantCulture, Globalization.DateTimeStyles.RoundtripKind)

[<CLIMutable>]
type private UserNotificationRow = { user_id: string; topic: string; enabled_since: string option }

type private Stored = {
    User: UserId
    /// `None`, wenn sich das gespeicherte Thema nicht entschlüsseln lässt.
    StoredTopic: Topic option
    EnabledSince: DateTime option
}

let private storedOf (row: UserNotificationRow) : Stored =
    { User = UserId (Guid.Parse row.user_id)
      StoredTopic =
        match Persistence.Encryption.decrypt row.topic with
        | Ok text when text <> "" -> Some (Topic text)
        | _ -> None
      EnabledSince = row.enabled_since |> Option.map timeOf }

let private loadAllOn (conn: SqliteConnection) : Stored list =
    conn.Query<UserNotificationRow> "SELECT user_id, topic, enabled_since FROM user_notifications"
    |> Seq.map storedOf
    |> List.ofSeq

let private loadOn (conn: SqliteConnection) (tx: SqliteTransaction) (user: UserId) : Stored option =
    conn.Query<UserNotificationRow>(
        "SELECT user_id, topic, enabled_since FROM user_notifications WHERE user_id = @id",
        {| id = userIdText user |},
        tx
    )
    |> Seq.tryHead
    |> Option.map storedOf

/// Schreibt Thema und Zeitpunkt des Einschaltens. Scheitert die Verschlüsselung, wird nichts geschrieben.
let private saveOn (conn: SqliteConnection) (tx: SqliteTransaction) (user: UserId) (Topic topic) (enabledSince: DateTime option) : unit =
    match Persistence.Encryption.encrypt topic with
    | Error reason -> failwith reason
    | Ok cipher ->
        conn.Execute(
            """INSERT INTO user_notifications (user_id, topic, enabled_since)
               VALUES (@id, @topic, @enabledSince)
               ON CONFLICT(user_id) DO UPDATE SET topic = @topic, enabled_since = @enabledSince""",
            {| id = userIdText user; topic = cipher; enabledSince = enabledSince |> Option.map timeText |},
            tx
        )
        |> ignore

/// Wer Nachrichten eingeschaltet hat.
type Recipient = { UserId: UserId; Topic: Topic; EnabledSince: DateTime }

/// Der Stand für einen Takt.
type Pending = {
    Recipients: Recipient list
    /// Alle offenen Fragen an sichtbaren Buchungen.
    OpenQuestions: EntryQuestion list
    Reported: Set<Guid>
    Names: UserNames
}

/// Liest den Stand. Ohne eingeschalteten Nutzer liest er keine Fragen.
let loadPendingWith (connect: unit -> SqliteConnection) () : Async<Pending> =
    async {
        use conn = connect ()
        let recipients =
            loadAllOn conn
            |> List.choose (fun stored ->
                match stored.StoredTopic, stored.EnabledSince with
                | Some topic, Some since -> Some { UserId = stored.User; Topic = topic; EnabledSince = since }
                | _ -> None)
        if recipients.IsEmpty then
            return { Recipients = []; OpenQuestions = []; Reported = Set.empty; Names = Map.empty }
        else
            return
                { Recipients = recipients
                  OpenQuestions = Ledger.Persistence.loadOpenQuestionEntriesOn conn |> List.choose (fun entry -> entry.OpenQuestion)
                  Reported = conn.Query<string> "SELECT question_id FROM question_notifications" |> Seq.map Guid.Parse |> Set.ofSeq
                  Names = Server.UserStore.loadUserNamesOn conn }
    }

/// Gilt dieser Empfänger noch? `false`, wenn er inzwischen ausgeschaltet oder ein neues Thema erzeugt hat.
let isCurrentWith (connect: unit -> SqliteConnection) (recipient: Recipient) : Async<bool> =
    async {
        use conn = connect ()
        return
            loadOn conn null recipient.UserId
            |> Option.exists (fun stored ->
                stored.StoredTopic = Some recipient.Topic && stored.EnabledSince = Some recipient.EnabledSince)
    }

/// Trägt gemeldete Fragen ein. Eine schon eingetragene bleibt, wie sie ist.
let markNotifiedWith (connect: unit -> SqliteConnection) (now: DateTime) (questions: Guid list) : Async<unit> =
    async {
        use conn = connect ()
        conn.Execute(
            "INSERT INTO question_notifications (question_id, notified_at) VALUES (@id, @at) ON CONFLICT(question_id) DO NOTHING",
            questions |> List.map (fun id -> {| id = string id; at = timeText now |})
        )
        |> ignore
    }

// ============================================
// Einstellungen eines Nutzers
// ============================================

let notConfiguredText = "Nachrichten sind auf diesem Server nicht eingerichtet."
let settingsUnreadableText = "Der Stand der Nachrichten lässt sich nicht lesen. Der Grund steht im Server-Log."
let settingsNotSavedText = "Nicht gespeichert. Der Grund steht im Server-Log."
let topicUnreadableText = "Dein Thema lässt sich nicht mehr lesen. Bitte ein neues erzeugen."
let notEnabledText = "Nachrichten sind ausgeschaltet. Bitte erst einschalten."
let refusedText (status: int) =
    $"ntfy hat die letzte Nachricht abgelehnt (Status {status}). BB sendet wieder nach einer Testnachricht oder mit einem neuen Thema."

/// Was die Einstellungen zeigen. Das Thema geht nur mit, solange die Nachrichten eingeschaltet sind.
let private viewOf (memory: DeliveryMemory) (user: UserId) (stored: Stored option) : NotificationSettings =
    match stored with
    | Some { EnabledSince = Some _; StoredTopic = Some topic } ->
        let (Topic text) = topic
        { Configured = true; Enabled = true; Topic = Some text; Problem = memory.RefusedStatus (user, topic) |> Option.map refusedText }
    | Some { EnabledSince = Some _; StoredTopic = None } ->
        { Configured = true; Enabled = true; Topic = None; Problem = Some topicUnreadableText }
    | _ -> { Configured = true; Enabled = false; Topic = None; Problem = None }

let private notConfigured : NotificationSettings = { Configured = false; Enabled = false; Topic = None; Problem = None }

let getSettingsWith (connect: unit -> SqliteConnection) (memory: DeliveryMemory) (publicUrl: string option) (user: UserId) : Async<Result<NotificationSettings, string>> =
    match publicUrl with
    | None -> async.Return (Ok notConfigured)
    | Some _ ->
        Server.UserStore.onDatabase connect "Nachrichten lesen" settingsUnreadableText (fun conn ->
            Ok (loadOn conn null user |> viewOf memory user))

/// Liest, ändert und schreibt die Einstellungen eines Nutzers in einer Transaktion. `change` liefert Thema und Zeitpunkt
/// oder `None`, wenn es nichts zu schreiben gibt.
let private changeWith connect (memory: DeliveryMemory) (publicUrl: string option) (user: UserId) (change: Stored option -> (Topic * DateTime option) option) =
    match publicUrl with
    | None -> async.Return (Error notConfiguredText)
    | Some _ ->
        Server.UserStore.onDatabase connect "Nachrichten einstellen" settingsNotSavedText (fun conn ->
            let saved =
                Server.UserStore.inTransaction conn (fun tx ->
                    change (loadOn conn tx user)
                    |> Option.iter (fun (topic, since) -> saveOn conn tx user topic since)
                    Ok (loadOn conn tx user))
            memory.Forget user
            saved |> Result.map (viewOf memory user))

/// Schaltet die Nachrichten ein oder aus. Einschalten merkt sich `now`: ältere Fragen meldet BB nicht. Sind sie schon an,
/// bleibt der Zeitpunkt. Das Thema übersteht das Ausschalten.
let setEnabledWith connect memory (createTopic: unit -> Topic) publicUrl (now: DateTime) (user: UserId) (enabled: bool) : Async<Result<NotificationSettings, string>> =
    changeWith connect memory publicUrl user (fun stored ->
        let topic = stored |> Option.bind (fun s -> s.StoredTopic) |> Option.defaultWith createTopic
        match stored |> Option.bind (fun s -> s.EnabledSince), enabled with
        | Some since, true -> Some (topic, Some since)
        | None, true -> Some (topic, Some now)
        | _, false -> stored |> Option.map (fun _ -> topic, None))

/// Ersetzt das Thema. Nur eine Nachricht, die gerade schon unterwegs ist, geht noch an das alte.
let renewTopicWith connect memory (createTopic: unit -> Topic) publicUrl (user: UserId) : Async<Result<NotificationSettings, string>> =
    changeWith connect memory publicUrl user (fun stored ->
        Some (createTopic (), stored |> Option.bind (fun s -> s.EnabledSince)))

/// Schickt eine Testnachricht an das eigene Thema. Nimmt ntfy sie an, versucht der Takt es nach einer Ablehnung wieder.
let sendTestMessageWith
    connect
    (memory: DeliveryMemory)
    (send: NtfyMessage -> Async<SendResult>)
    (publicUrl: string option)
    (user: UserId)
    : Async<Result<NotificationSettings, TestMessageFailure>> =
    async {
        match publicUrl with
        | None -> return Error (TestNotSent notConfiguredText)
        | Some url ->
            match! getSettingsWith connect memory publicUrl user with
            | Error reason -> return Error (TestNotSent reason)
            | Ok { Enabled = false } -> return Error (TestNotSent notEnabledText)
            | Ok { Topic = None } -> return Error (TestNotSent topicUnreadableText)
            | Ok ({ Topic = Some topic } as settings) ->
                match! send { Topic = Topic topic; Sentence = testSentence; Click = url } with
                | Delivered ->
                    memory.Forget user
                    return Ok { settings with Problem = None }
                | Rejected status -> return Error (TestNotSent $"ntfy hat die Testnachricht abgelehnt (Status {status}).")
                | NotAccepted status -> return Error (TestNotSent $"ntfy nimmt gerade nichts an (Status {status}). Bitte später noch einmal.")
                | NoAnswer reason ->
                    eprintfn "Keine Antwort von ntfy auf die Testnachricht: %s" reason
                    return Error TestAnswerMissing
    }
