/// Nachrichten über Web-Push (ledger-fkbqw, ADR 0124), bei neuen Fragen an den Gefragten und beim Verlust der Bankverbindung an
/// Roman (banking-import-r9tfx): wann eine fällig ist, was sie sagt, der Versand an den Push-Dienst des Browsers, die Abos je
/// Gerät und was BB gemeldet hat. Der Takt steht in `Server.NotificationWorker`.
///
/// Wer Endpoint, `p256dh` und `auth` eines Abos kennt, könnte mit BBs privatem Schlüssel an das Gerät senden. Keines davon
/// steht in Log oder Fehlertext, der private Schlüssel liegt verschlüsselt in der Datenbank und geht nie an den Client.
module Server.Notifications

open System
open System.Collections.Concurrent
open System.Net.Http
open System.Security.Cryptography
open Microsoft.Data.Sqlite
open Dapper
open Lib.Net.Http.WebPush
open Lib.Net.Http.WebPush.Authentication
open Shared.Domain
open Shared.Api
open Ledger.Events
open Server.Users

// ============================================
// Wann eine Nachricht fällig ist und was sie sagt
// ============================================

/// So lange nach der letzten Frage wartet BB, damit mehrere Fragen in einer Nachricht kommen. Ebenso lange nach dem Verlust der
/// Bankverbindung: Wer gerade abruft, verbindet in dieser Zeit neu.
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

/// Was ein Tipp auf die Nachricht öffnet: „Fragen an dich“.
let questionsTarget = "#/fragen"

/// Nachrichten mit derselben Kennung ersetzen einander auf dem Gerät.
let questionsTag = "bb-fragen"

let bankLossSentence = "Bankverbindung verloren. Beim nächsten Abrufen ist eine TAN nötig."

/// Die Übersicht mit „Abrufen“.
let bankLossTarget = "#/"
let bankLossTag = "bb-bank"

/// Von 22 bis 8 Uhr in `zone` schickt BB keine Bankmeldung.
let private isNight (zone: TimeZoneInfo) (now: DateTime) : bool =
    let hour = (TimeZoneInfo.ConvertTimeFromUtc (now, zone)).Hour
    hour >= 22 || hour < 8

/// Ist die Nachricht zu diesem Verlust jetzt fällig?
let isLossDue (zone: TimeZoneInfo) (now: DateTime) (lostAt: DateTime) : bool =
    now >= lostAt + quietPeriod && not (isNight zone now)

// ============================================
// Abo eines Geräts und Schlüssel des Servers
// ============================================

/// Das Schlüsselpaar, mit dem sich BB beim Push-Dienst ausweist (VAPID). Der öffentliche Teil geht an den Browser.
[<StructuredFormatDisplay("(Schlüssel)")>]
type VapidKeys =
    { PublicKey: string
      PrivateKey: string }
    override _.ToString () = "(Schlüssel)"

/// Ein neues Schlüsselpaar auf P-256, wie Web-Push es verlangt: der öffentliche Punkt mit 65 Bytes, der private Wert mit 32.
let newVapidKeys () : VapidKeys =
    use pair = ECDsa.Create ECCurve.NamedCurves.nistP256
    let parameters = pair.ExportParameters true
    let text (bytes: byte[]) = Buffers.Text.Base64Url.EncodeToString (ReadOnlySpan bytes)
    { PublicKey = text (Array.concat [ [| 4uy |]; parameters.Q.X; parameters.Q.Y ]); PrivateKey = text parameters.D }

// ============================================
// Versand
// ============================================

type PushNotice = {
    Subscription: DeviceSubscription
    Sentence: string
    /// Die Seite, die ein Tipp öffnet.
    Target: string
    Tag: string
    /// Die Adresse von BB. Sie geht als Absender (VAPID `sub`) an den Push-Dienst.
    Sender: string
}

type SendResult =
    /// Der Push-Dienst hat angenommen (2xx).
    | Delivered
    /// 404 oder 410: Das Abo gibt es nicht mehr.
    | Gone
    /// Abgelehnt mit einem anderen 4xx außer 429: ein neuer Versuch brächte dasselbe.
    | Rejected of status: int
    /// Nicht angenommen (429, 5xx, Umleitung): später noch einmal.
    | NotAccepted of status: int
    /// Keine Antwort, der Ausgang ist offen. `reason` ist der Typname der Ausnahme, nie ihr Text.
    | NoAnswer of reason: string
    /// Nicht gesendet: BBs Schlüssel lassen sich nicht lesen.
    | NoKeys

/// Was aus dem Status des Push-Dienstes wird.
let resultOfStatus (status: int) : SendResult =
    match status with
    | 404 | 410 -> Gone
    | 429 -> NotAccepted 429
    | status when status >= 200 && status < 300 -> Delivered
    | status when status >= 400 && status < 500 -> Rejected status
    | status -> NotAccepted status

/// Der Inhalt der Nachricht für den Service Worker (`push-sw.js`), auf dem Weg verschlüsselt.
let private contentOf (notice: PushNotice) : string =
    System.Text.Json.JsonSerializer.Serialize {| sentence = notice.Sentence; target = notice.Target; tag = notice.Tag |}

/// Schickt die Nachricht über `client` an den Push-Dienst des Geräts.
let sendWith (client: HttpClient) (keys: VapidKeys) (notice: PushNotice) : Async<SendResult> =
    async {
        try
            let subscription = PushSubscription (Endpoint = notice.Subscription.Endpoint)
            subscription.SetKey (PushEncryptionKeyName.P256DH, notice.Subscription.P256dh)
            subscription.SetKey (PushEncryptionKeyName.Auth, notice.Subscription.Auth)
            use vapid = new VapidAuthentication (keys.PublicKey, keys.PrivateKey, Subject = notice.Sender)
            // Ohne eigene Pause des Pakets nach 429: die Pausen kennt `DeliveryMemory`.
            let push = PushServiceClient (client, AutoRetryAfter = false)
            // Dringend, sonst hält Android die Nachricht im Ruhezustand zurück.
            let message = PushMessage (contentOf notice, Urgency = PushMessageUrgency.High)
            let! stopping = Async.CancellationToken
            do! push.RequestPushMessageDeliveryAsync (subscription, message, vapid, VapidAuthenticationScheme.Vapid, stopping) |> Async.AwaitTask
            return Delivered
        with ex ->
            match ex.GetBaseException () with
            | :? PushServiceClientException as answered -> return resultOfStatus (int answered.StatusCode)
            | other -> return NoAnswer (other.GetType().Name)
    }

/// Ein Client auf `handler` mit dem Zeitlimit des Versands.
let httpClientOn (handler: HttpMessageHandler) : HttpClient =
    let client = new HttpClient (handler)
    client.Timeout <- TimeSpan.FromSeconds 10.0
    client

/// Ohne Umleitungen: Abo und Ausweis gehen nur an den Push-Dienst, dessen Adresse BB geprüft hat.
let private liveHttp = lazy (httpClientOn (new SocketsHttpHandler (AllowAutoRedirect = false)))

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
    | RefusedByPushService of status: int

/// Gesendetes, dessen Eintrag in der Datenbank noch fehlt. Ohne das ginge bei gestörter Datenbank jede Minute dieselbe
/// Nachricht raus.
type Unsaved () =
    let ids = ConcurrentDictionary<Guid, unit> ()
    member _.Ids : Set<Guid> = ids.Keys |> Set.ofSeq
    member _.Sent (sent: Guid list) : unit = for id in sent do ids[id] <- ()
    member _.Saved (saved: Guid seq) : unit = for id in saved do ids.TryRemove id |> ignore

/// Was der laufende Server über den Versand weiß, nur im Speicher: Pausen und Ablehnungen je Gerät (Endpoint), gleich für
/// welche Nachricht, dazu Gesendetes ohne Eintrag. Ein Neustart vergisst alles und versucht es neu.
type DeliveryMemory () =
    let troubles = ConcurrentDictionary<string, Trouble> ()

    let troubleOf (endpoint: string) =
        match troubles.TryGetValue endpoint with
        | true, trouble -> Some trouble
        | false, _ -> None

    member _.MayTry (endpoint: string, now: DateTime) : bool =
        match troubleOf endpoint with
        | None -> true
        | Some (RetryAfter (_, nextTry)) -> now >= nextTry
        | Some (RefusedByPushService _) -> false

    /// Der Status, mit dem der Push-Dienst die letzte Nachricht an dieses Gerät abgelehnt hat.
    member _.RefusedStatus (endpoint: string) : int option =
        match troubleOf endpoint with
        | Some (RefusedByPushService status) -> Some status
        | _ -> None

    member _.Failed (endpoint: string, now: DateTime) : unit =
        let failures =
            match troubleOf endpoint with
            | Some (RetryAfter (before, _)) -> before + 1
            | _ -> 1
        troubles[endpoint] <- RetryAfter (failures, now + retryPause failures)

    member _.Refused (endpoint: string, status: int) : unit = troubles[endpoint] <- RefusedByPushService status

    /// Nach einer gelungenen Nachricht oder wenn das Gerät ein- oder ausschaltet.
    member _.Forget (endpoint: string) : unit = troubles.TryRemove endpoint |> ignore

    member val UnsavedQuestions = Unsaved ()
    member val UnsavedLosses = Unsaved ()

/// Das Gedächtnis des laufenden Servers: der Takt schreibt es, die Einstellungen lesen die Ablehnung.
let liveMemory = DeliveryMemory ()

// ============================================
// Speicher
// ============================================

/// Legt die Tabellen an: die Abos je Gerät, BBs Schlüsselpaar (eine Zeile), die gemeldeten Fragen und die Verluste der
/// Bankverbindung.
let createSchemaOn (conn: SqliteConnection) : unit =
    conn.Execute(
        """CREATE TABLE IF NOT EXISTS push_subscriptions (
               endpoint      TEXT NOT NULL PRIMARY KEY,
               user_id       TEXT NOT NULL,
               p256dh        TEXT NOT NULL,
               auth          TEXT NOT NULL,
               enabled_since TEXT NOT NULL,
               questions     INTEGER NOT NULL DEFAULT 1,
               bank_loss     INTEGER NOT NULL DEFAULT 0
           )"""
    )
    |> ignore
    // Tabellen von vor banking-import-r9tfx: Ihre Abos melden weiter Fragen, die Bankmeldung ist aus.
    let columns = conn.Query<string> "SELECT name FROM pragma_table_info('push_subscriptions')" |> Set.ofSeq
    for name, initial in [ "questions", 1; "bank_loss", 0 ] do
        if not (columns.Contains name) then
            conn.Execute $"ALTER TABLE push_subscriptions ADD COLUMN {name} INTEGER NOT NULL DEFAULT {initial}" |> ignore
    conn.Execute(
        """CREATE TABLE IF NOT EXISTS push_keys (
               id          INTEGER NOT NULL PRIMARY KEY CHECK (id = 1),
               public_key  TEXT NOT NULL,
               private_key TEXT NOT NULL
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
    BankConnectionLoss.createSchemaOn conn

/// `createSchemaOn` auf der Datenbank der Anwendung, beim Start (`Program.fs`).
let initializeNotificationsSchema () =
    use conn = Persistence.getConnection ()
    createSchemaOn conn

let private timeText (time: DateTime) = time.ToString ("o", Globalization.CultureInfo.InvariantCulture)
let private timeOf (text: string) =
    DateTime.Parse (text, Globalization.CultureInfo.InvariantCulture, Globalization.DateTimeStyles.RoundtripKind)

[<CLIMutable>]
type private KeysRow = { public_key: string; private_key: string }

let settingsUnreadableText = "Der Stand der Nachrichten lässt sich nicht lesen. Der Grund steht im Server-Log."
let keysUnreadableText = "Der Schlüssel für die Nachrichten lässt sich nicht lesen. Der Grund steht im Server-Log."
let keysNotSavedText = "Der Schlüssel für die Nachrichten lässt sich nicht speichern. Der Grund steht im Server-Log."

/// BBs Schlüsselpaar, beim ersten Bedarf erzeugt. Lässt sich das gespeicherte nicht entschlüsseln, entsteht kein neues: Das
/// entwertete jedes Abo. Ohne eigenen Verschlüsselungsschlüssel entsteht auch keines, der Ersatz aus dem Rechnernamen
/// gälte nach einem Deploy nicht mehr (ADR 0071 Punkt 4). `log` bekommt dann eine Zeile ohne Schlüssel.
let loadKeysFrom (readEnvironment: string -> string) (connect: unit -> SqliteConnection) (log: string -> unit) : Async<Result<VapidKeys, string>> =
    let stored (conn: SqliteConnection) (tx: SqliteTransaction) : Result<VapidKeys, string> option =
        conn.Query<KeysRow> ("SELECT public_key, private_key FROM push_keys", null, tx)
        |> Seq.tryHead
        |> Option.map (fun row ->
            match Persistence.Encryption.decrypt row.private_key with
            // Mit falschem Schlüssel entsteht gelegentlich lesbarer Unsinn statt eines Fehlers, deshalb die Länge.
            | Ok text when Server.Validation.base64UrlLength text = Some 32 -> Ok { PublicKey = row.public_key; PrivateKey = text }
            | _ ->
                log "Schlüssel der Nachrichten nicht entschlüsselbar (BUDGETBUDDY_ENCRYPTION_KEY geändert?). BB erzeugt keine neuen und sendet nichts."
                Error keysUnreadableText)
    let create (conn: SqliteConnection) (tx: SqliteTransaction) : Result<VapidKeys, string> =
        let keys = newVapidKeys ()
        let encrypted =
            if Persistence.Encryption.hasConfiguredKey readEnvironment then Persistence.Encryption.encrypt keys.PrivateKey
            else Error "BUDGETBUDDY_ENCRYPTION_KEY fehlt"
        match encrypted with
        | Error _ ->
            log "Schlüssel der Nachrichten nicht gespeichert: BUDGETBUDDY_ENCRYPTION_KEY fehlt oder die Verschlüsselung ist gescheitert."
            Error keysNotSavedText
        | Ok cipher ->
            conn.Execute (
                "INSERT INTO push_keys (id, public_key, private_key) VALUES (1, @publicKey, @privateKey)",
                {| publicKey = keys.PublicKey; privateKey = cipher |},
                tx
            )
            |> ignore
            Ok keys
    Server.UserStore.onDatabase connect "Schlüssel der Nachrichten lesen" settingsUnreadableText (fun conn ->
        match stored conn null with
        | Some keys -> keys
        // Die Schreibsperre nur beim ersten Mal. Darin noch einmal lesen: zwei Anfragen zugleich bekommen dasselbe Paar.
        | None -> Server.UserStore.inTransaction conn (fun tx -> stored conn tx |> Option.defaultWith (fun () -> create conn tx)))

/// `loadKeysFrom` mit der Umgebung des Servers.
let loadKeysWith (connect: unit -> SqliteConnection) (log: string -> unit) : Async<Result<VapidKeys, string>> =
    loadKeysFrom Environment.GetEnvironmentVariable connect log

/// `sendWith` mit BBs gespeicherten Schlüsseln an den echten Push-Dienst.
let liveSend (notice: PushNotice) : Async<SendResult> =
    async {
        match! loadKeysWith Persistence.getConnection (eprintfn "%s") with
        | Ok keys -> return! sendWith liveHttp.Value keys notice
        | Error _ -> return NoKeys
    }

[<CLIMutable>]
type private SubscriptionRow =
    { endpoint: string; user_id: string; p256dh: string; auth: string; enabled_since: string; questions: int64; bank_loss: int64 }

/// Ein Gerät mit eingeschalteten Nachrichten. `EnabledSince` gilt nur für Fragen.
type Recipient = { UserId: UserId; Subscription: DeviceSubscription; EnabledSince: DateTime; Notices: DeviceNotices }

/// Die Bankverbindung gehört Roman, nur seine Geräte bekommen eine Bankmeldung.
let private offersBankLoss (user: UserId) : bool = user = romanUserId

/// Was in der Datenbank eingeschaltet ist, gilt für die Bankmeldung nur bei Roman.
let private recipientOf (row: SubscriptionRow) : Recipient =
    let user = UserId (Guid.Parse row.user_id)
    { UserId = user
      Subscription = { Endpoint = row.endpoint; P256dh = row.p256dh; Auth = row.auth }
      EnabledSince = timeOf row.enabled_since
      Notices = { Questions = row.questions <> 0L; BankLoss = row.bank_loss <> 0L && offersBankLoss user } }

let private loadDevicesOn (conn: SqliteConnection) : Recipient list =
    conn.Query<SubscriptionRow>
        "SELECT endpoint, user_id, p256dh, auth, enabled_since, questions, bank_loss FROM push_subscriptions ORDER BY enabled_since, endpoint"
    |> Seq.map recipientOf
    |> List.ofSeq

let private loadDeviceOn (conn: SqliteConnection) (tx: SqliteTransaction) (endpoint: string) : Recipient option =
    conn.Query<SubscriptionRow> (
        "SELECT endpoint, user_id, p256dh, auth, enabled_since, questions, bank_loss FROM push_subscriptions WHERE endpoint = @endpoint",
        {| endpoint = endpoint |},
        tx
    )
    |> Seq.tryHead
    |> Option.map recipientOf

/// Der Stand der Fragen für einen Takt.
type Pending = {
    /// Die Geräte, die Fragen melden.
    Recipients: Recipient list
    /// Alle offenen Fragen an sichtbaren Buchungen.
    OpenQuestions: EntryQuestion list
    Reported: Set<Guid>
    Names: UserNames
}

/// Liest den Stand. Ohne ein Gerät, das Fragen meldet, liest er keine Fragen.
let loadPendingWith (connect: unit -> SqliteConnection) () : Async<Pending> =
    async {
        use conn = connect ()
        let recipients = loadDevicesOn conn |> List.filter (fun device -> device.Notices.Questions)
        if recipients.IsEmpty then
            return { Recipients = []; OpenQuestions = []; Reported = Set.empty; Names = Map.empty }
        else
            return
                { Recipients = recipients
                  OpenQuestions = Ledger.Persistence.loadOpenQuestionEntriesOn conn |> List.choose (fun entry -> entry.OpenQuestion)
                  Reported = conn.Query<string> "SELECT question_id FROM question_notifications" |> Seq.map Guid.Parse |> Set.ofSeq
                  Names = Server.UserStore.loadUserNamesOn conn }
    }

/// Gilt dieser Empfänger für Fragen noch? `false`, wenn das Gerät sie inzwischen nicht mehr meldet oder einem anderen Nutzer
/// gehört. Der Schalter der Bankmeldung zählt dabei nicht.
let isCurrentWith (connect: unit -> SqliteConnection) (recipient: Recipient) : Async<bool> =
    async {
        use conn = connect ()
        return
            match loadDeviceOn conn null recipient.Subscription.Endpoint with
            | Some device -> device.Notices.Questions && { device with Notices = recipient.Notices } = recipient
            | None -> false
    }

/// Der noch nicht gemeldete Verlust der Bankverbindung und Romans Geräte, die ihn melden.
type PendingLoss = { Loss: BankConnectionLoss.OpenLoss; Recipients: Recipient list }

let loadPendingLossWith (connect: unit -> SqliteConnection) () : Async<PendingLoss option> =
    async {
        use conn = connect ()
        return
            BankConnectionLoss.loadUnreportedOn conn
            |> Option.map (fun loss -> { Loss = loss; Recipients = loadDevicesOn conn |> List.filter (fun device -> device.Notices.BankLoss) })
    }

/// Ist der Verlust noch offen, und meldet dieses Gerät ihn noch?
let isLossCurrentWith (connect: unit -> SqliteConnection) (loss: BankConnectionLoss.OpenLoss) (recipient: Recipient) : Async<bool> =
    async {
        use conn = connect ()
        let reports = loadDeviceOn conn null recipient.Subscription.Endpoint |> Option.exists (fun device -> device.Notices.BankLoss)
        return reports && BankConnectionLoss.isOpenOn conn loss
    }

let markLossNotifiedWith (connect: unit -> SqliteConnection) (now: DateTime) (loss: Guid) : Async<unit> =
    async {
        use conn = connect ()
        BankConnectionLoss.markNotifiedOn conn now loss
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

let private deleteDeviceOn (conn: SqliteConnection) (endpoint: string) : unit =
    conn.Execute ("DELETE FROM push_subscriptions WHERE endpoint = @endpoint", {| endpoint = endpoint |}) |> ignore

/// Löscht ein Abo, das der Push-Dienst nicht mehr kennt.
let removeDeviceWith (connect: unit -> SqliteConnection) (subscription: DeviceSubscription) : Async<unit> =
    async {
        use conn = connect ()
        deleteDeviceOn conn subscription.Endpoint
    }

// ============================================
// Einstellungen eines Geräts
// ============================================

let notConfiguredText = "Nachrichten sind auf diesem Server nicht eingerichtet."
let settingsNotSavedText = "Nicht gespeichert. Der Grund steht im Server-Log."
let refusedText (status: int) =
    $"Der Push-Dienst des Browsers hat die letzte Nachricht abgelehnt (Status {status}). BudgetBuddy sendet wieder nach einer Testnachricht oder wenn du aus- und wieder einschaltest."

let private notConfigured (user: UserId) : NotificationSettings =
    { PublicKey = None; Notices = DeviceNotices.none; BankLossOffered = offersBankLoss user; Problem = None }

/// Was die Einstellungen eines Geräts zeigen. `endpoint` ist das Abo im Browser, ohne Abo `None`.
let getSettingsWith
    (connect: unit -> SqliteConnection)
    (log: string -> unit)
    (memory: DeliveryMemory)
    (publicUrl: string option)
    (user: UserId)
    (endpoint: string option)
    : Async<Result<NotificationSettings, string>> =
    async {
        match publicUrl with
        | None -> return Ok (notConfigured user)
        | Some _ ->
            match! loadKeysWith connect log with
            | Error reason -> return Error reason
            | Ok keys ->
                return!
                    Server.UserStore.onDatabase connect "Nachrichten lesen" settingsUnreadableText (fun conn ->
                        let device =
                            endpoint
                            |> Option.bind (loadDeviceOn conn null)
                            |> Option.filter (fun device -> device.UserId = user)
                        Ok
                            { PublicKey = Some keys.PublicKey
                              Notices = device |> Option.map (fun device -> device.Notices) |> Option.defaultValue DeviceNotices.none
                              BankLossOffered = offersBankLoss user
                              Problem =
                                device
                                |> Option.bind (fun device -> memory.RefusedStatus device.Subscription.Endpoint)
                                |> Option.map refusedText })
    }

/// Speichert das Abo eines Geräts mit seinen Nachrichten für `user`. Fragen meldet BB ab `now`, wenn es neu ist, einem anderen
/// Nutzer gehörte oder sie bisher nicht meldete; sonst bleibt der Zeitpunkt. Nach einem Wechsel des Nutzers ist die
/// Bankmeldung aus. Bleibt nichts eingeschaltet, ist das Abo gelöscht.
let subscribeWith
    connect
    log
    (memory: DeliveryMemory)
    (publicUrl: string option)
    (now: DateTime)
    (user: UserId)
    (device: DeviceSubscription)
    (notices: DeviceNotices)
    : Async<Result<NotificationSettings, string>> =
    async {
        match publicUrl, Server.Validation.validateDeviceSubscription device with
        | None, _ -> return Error notConfiguredText
        | _, Error reasons -> return Error (String.Join (" ", reasons))
        | Some _, Ok device ->
            let! saved =
                Server.UserStore.onDatabase connect "Nachrichten einschalten" settingsNotSavedText (fun conn ->
                    Server.UserStore.inTransaction conn (fun tx ->
                        conn.Execute (
                            """INSERT INTO push_subscriptions (endpoint, user_id, p256dh, auth, enabled_since, questions, bank_loss)
                               VALUES (@endpoint, @user, @p256dh, @auth, @now, @questions, @bankLoss)
                               ON CONFLICT(endpoint) DO UPDATE SET
                                   p256dh = @p256dh,
                                   auth = @auth,
                                   enabled_since = CASE WHEN user_id = @user AND questions = 1 THEN enabled_since ELSE @now END,
                                   questions = @questions,
                                   bank_loss = CASE WHEN user_id = @user THEN @bankLoss ELSE 0 END,
                                   user_id = @user;
                               DELETE FROM push_subscriptions WHERE endpoint = @endpoint AND questions = 0 AND bank_loss = 0""",
                            {| endpoint = device.Endpoint; user = userIdText user; p256dh = device.P256dh; auth = device.Auth; now = timeText now
                               questions = notices.Questions; bankLoss = notices.BankLoss && offersBankLoss user |},
                            tx
                        )
                        |> ignore
                        Ok ()))
            match saved with
            | Error reason -> return Error reason
            | Ok () ->
                memory.Forget device.Endpoint
                return! getSettingsWith connect log memory publicUrl user (Some device.Endpoint)
    }

/// Löscht das Abo eines Geräts, gleich wem es gehört: Der Endpoint ist nur diesem Gerät bekannt.
let unsubscribeWith connect log (memory: DeliveryMemory) (publicUrl: string option) (user: UserId) (endpoint: string) : Async<Result<NotificationSettings, string>> =
    async {
        match publicUrl with
        | None -> return Error notConfiguredText
        | Some _ ->
            match! Server.UserStore.onDatabase connect "Nachrichten ausschalten" settingsNotSavedText (fun conn -> Ok (deleteDeviceOn conn endpoint)) with
            | Error reason -> return Error reason
            | Ok () ->
                memory.Forget endpoint
                return! getSettingsWith connect log memory publicUrl user (Some endpoint)
    }

/// Schickt eine Testnachricht an dieses Gerät. Nimmt der Push-Dienst sie an, versucht der Takt es nach einer Ablehnung
/// wieder.
let sendTestMessageWith
    connect
    log
    (memory: DeliveryMemory)
    (send: PushNotice -> Async<SendResult>)
    (publicUrl: string option)
    (user: UserId)
    (endpoint: string)
    : Async<Result<NotificationSettings, TestMessageFailure>> =
    async {
        match publicUrl with
        | None -> return Error (TestNotSent notConfiguredText)
        | Some url ->
            match! Server.UserStore.onDatabase connect "Abo lesen" settingsUnreadableText (fun conn -> Ok (loadDeviceOn conn null endpoint |> Option.filter (fun device -> device.UserId = user))) with
            | Error reason -> return Error (TestNotSent reason)
            | Ok None -> return Error DeviceLost
            | Ok (Some device) ->
                // Sie öffnet, was auch die Nachrichten dieses Geräts öffnen, und ersetzt eine ungelesene derselben Art.
                let target, tag = if device.Notices.Questions then questionsTarget, questionsTag else bankLossTarget, bankLossTag
                match! send { Subscription = device.Subscription; Sentence = testSentence; Target = target; Tag = tag; Sender = url } with
                | Delivered ->
                    memory.Forget endpoint
                    let! settings = getSettingsWith connect log memory publicUrl user (Some endpoint)
                    return settings |> Result.mapError TestNotSent
                | Gone ->
                    let! removed = Server.UserStore.onDatabase connect "Abo löschen" settingsNotSavedText (fun conn -> Ok (deleteDeviceOn conn endpoint))
                    return Error (match removed with Ok () -> DeviceLost | Error reason -> TestNotSent reason)
                | Rejected status -> return Error (TestNotSent $"Der Push-Dienst des Browsers hat die Testnachricht abgelehnt (Status {status}).")
                | NotAccepted status -> return Error (TestNotSent $"Der Push-Dienst des Browsers nimmt gerade nichts an (Status {status}). Bitte später noch einmal.")
                | NoKeys -> return Error (TestNotSent keysUnreadableText)
                | NoAnswer reason ->
                    log $"Keine Antwort vom Push-Dienst auf die Testnachricht: {reason}"
                    return Error TestAnswerMissing
    }
