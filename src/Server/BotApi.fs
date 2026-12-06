/// Bot-Schnittstelle unter `/bot/` (ledger-b0b7q, ADR 0066): Vorschau, Commit und
/// Kategorieliste für Bob. Eigene Giraffe-Handler vor dem SPA-Fallback, getrennt von
/// Fable.Remoting. Die Umgebung (Token, Obergrenze, Uhr, YNAB, Quick-Add-Konto) kommt als
/// `BotDeps` von außen, damit die Routen ohne Netz und mit Test-Datenbank laufen.
module Server.BotApi

open System
open System.Collections.Concurrent
open System.Threading.Tasks
open Microsoft.AspNetCore.Http
open Giraffe
open Thoth.Json.Net
open Shared.Domain
open Server.Validation
open Ledger.Bot.Domain

/// Wie lange eine Vorschau gültig ist (ADR 0066, Punkt 3).
let previewTtl = TimeSpan.FromMinutes 15.0

/// Wie lange abgelaufene Vorschauen im Speicher bleiben, damit ein später Commit 410
/// statt 404 bekommt.
let private retainExpired = TimeSpan.FromHours 1.0

/// Das Konto, auf das Bob bucht: immer das Quick-Add-Konto (ADR 0004).
type BotTarget = {
    LedgerAccountId: Ledger.Events.LedgerAccountId
    YnabAccountId: YnabAccountId
    AccountName: string
}

/// Eine aufgelöste, noch nicht gebuchte Buchung. `AmountEur` ist positiv, die Richtung
/// steht in `Direction`.
type BotPreview = {
    Id: Guid
    CreatedAt: DateTime
    ExpiresAt: DateTime
    Target: BotTarget
    AmountEur: decimal
    Direction: BotDirection
    Payee: string
    Category: YnabCategory
    /// Die Gruppe der Kategorie, wie YNAB sie bei der Vorschau zuordnete (ledger-xeza9). Damit prüft der Commit
    /// ohne YNAB-Aufruf, ob Kategorie oder Gruppe inzwischen in BB deaktiviert ist. `None`, wenn YNAB keine Gruppe
    /// nannte; dann zählt nur der eigene Zustand der Kategorie.
    CategoryGroupId: Guid option
    Date: DateTime
    Memo: string option
}

/// Das Ergebnis eines Commits. `EntryId` ist die Kassenbuch-Buchung, auch wenn der Push
/// scheiterte (ledger-z71ka): Die Buchung steht dann ohne YNAB-Verknüpfung im Kassenbuch.
type BotCommitResult = {
    EntryId: Guid
    PushedToYnab: bool
    PushError: string option
}

/// `push_error` einer Buchung, die im Kassenbuch steht, aber weder verknüpft ist noch einen
/// Push-Fehlschlag trägt: der Push lief nicht zu Ende (ledger-z71ka, Review).
let unknownPushStateText = "Ob der Push zu YNAB gelang, ist unbekannt; der Spiegel gleicht ab"

/// Ausgang eines Commits: gebucht, wegen der Tagesgrenze oder wegen des Datumsfensters am
/// Berliner Tag des Commits abgelehnt (ADR 0068), wegen einer inzwischen in BB deaktivierten
/// Kategorie abgelehnt (ledger-xeza9), nicht begonnen, weil BBs Kategorie-Zustand unter der
/// Sperre nicht lesbar war (ledger-xeza9, Review), oder die Vorschau ist weg.
type BotCommitOutcome =
    | BotBooked of BotCommitResult
    | BotDailyLimitReached of message: string
    | BotDateNotAllowed of message: string
    | BotCategoryDeactivated of message: string
    | BotCategoryStateUnavailable
    | BotPreviewGone

/// Ein Versuch, der an BBs unter der Sperre unlesbarem Kategorie-Zustand scheiterte (ledger-xeza9, Review): er hat
/// nichts gebucht.
let private endedUnreadable (attempt: Task<BotCommitOutcome>) =
    attempt.IsCompletedSuccessfully
    && (match attempt.Result with
        | BotCategoryStateUnavailable -> true
        | _ -> false)

/// Ein Versuch, der nicht im Slot bleiben darf: mit einer Ausnahme beendet (ledger-z71ka) oder an BBs unlesbarem
/// Kategorie-Zustand gescheitert. Der nächste Aufruf ersetzt ihn mit derselben `EntryId`.
let private isReplaceable (attempt: Task<BotCommitOutcome>) =
    attempt.IsFaulted || attempt.IsCanceled || endedUnreadable attempt

/// Der Commit einer Vorschau: die beim ersten Aufruf festgelegte `EntryId` und der laufende
/// oder abgeschlossene Versuch.
type private BotCommitSlot = {
    EntryId: Ledger.Events.EntryId
    mutable Attempt: Task<BotCommitOutcome>
}

/// Vorschau-Speicher im Arbeitsspeicher. Nach einem Neustart verfallen alle Vorschauen
/// (ADR 0066). Der Commit legt je Vorschau einmal die `EntryId` fest und läuft höchstens
/// einmal gleichzeitig: gleichzeitige Aufrufe teilen sich denselben Versuch. Ein Versuch,
/// der mit einer Ausnahme endete oder an BBs unlesbarem Kategorie-Zustand scheiterte
/// (`isReplaceable`), wird beim nächsten Aufruf durch einen neuen mit derselben `EntryId`
/// ersetzt (ledger-z71ka, ledger-xeza9), nie wiederverwendet.
type BotPreviewStore() =
    let previews = ConcurrentDictionary<Guid, BotPreview>()
    let commits = ConcurrentDictionary<Guid, BotCommitSlot>()
    let gate = obj ()

    member _.Add(preview: BotPreview) = previews[preview.Id] <- preview

    member _.TryGet(id: Guid) : BotPreview option =
        match previews.TryGetValue id with
        | true, p -> Some p
        | _ -> None

    /// Ob ein Commit begonnen hat; dann gilt die Ablaufzeit der Vorschau nicht mehr. Ein Versuch, der an BBs
    /// unlesbarem Kategorie-Zustand scheiterte, zählt nicht: er hat nichts gebucht, für ihn gilt weiter die
    /// Ablaufzeit (ledger-xeza9, ADR 0097 Nachtrag 2026-12-06).
    member _.HasCommitStarted(id: Guid) =
        match commits.TryGetValue id with
        | true, slot -> not (endedUnreadable slot.Attempt)
        | _ -> false

    /// Zahl der gespeicherten Vorschauen, nur für Tests. Zählt auch abgelaufene, bis `Purge`
    /// sie wegwirft, taugt also nicht für Grenzen.
    member _.Count = previews.Count

    /// Startet den Commit je Vorschau mit einer beim ersten Aufruf festgelegten `EntryId`.
    /// Läuft ein Versuch oder ist er abgeschlossen, bekommt jeder weitere Aufruf denselben
    /// Versuch und damit dasselbe Ergebnis. Endete er mit einer Ausnahme, startet der nächste
    /// Aufruf `work` erneut mit derselben `EntryId`; `work` sieht dann im Kassenbuch nach. Ebenso,
/// wenn er an BBs unlesbarem Kategorie-Zustand scheiterte.
    /// Ist die Vorschau inzwischen weggeworfen (`Purge` zwischen `TryGet` und diesem Aufruf),
    /// startet nichts: ein neuer Slot hätte eine neue `EntryId` und buchte ein zweites Mal
    /// (ledger-z71ka, Review). Das Ergebnis ist dann `BotPreviewGone`.
    member _.CommitOnce(id: Guid, work: Ledger.Events.EntryId -> Async<BotCommitOutcome>) : Task<BotCommitOutcome> =
        lock gate (fun () ->
            if not (previews.ContainsKey id) then
                Task.FromResult BotPreviewGone
            else
                match commits.TryGetValue id with
                | true, slot when isReplaceable slot.Attempt ->
                    slot.Attempt <- Async.StartAsTask(work slot.EntryId)
                    slot.Attempt
                | true, slot -> slot.Attempt
                | _ ->
                    let entryId = Ledger.Events.newEntryId ()
                    let slot = { EntryId = entryId; Attempt = Async.StartAsTask(work entryId) }
                    commits[id] <- slot
                    slot.Attempt)

    /// Wirft Vorschauen weg, die länger als `retainExpired` abgelaufen sind. Unter derselben
    /// Sperre wie `CommitOnce`, damit Vorschau und Commit-Slot nur zusammen verschwinden.
    member _.Purge(now: DateTime) =
        lock gate (fun () ->
            for KeyValue(id, p) in previews do
                if p.ExpiresAt + retainExpired < now then
                    previews.TryRemove id |> ignore
                    commits.TryRemove id |> ignore)

/// Hält Prüfung der Tagesgrenze und Buchung zusammen: ohne die Sperre könnten zwei
/// gleichzeitige Commits verschiedener Vorschauen beide unter der Grenze zählen und
/// zusammen darüber buchen. Prozessweit, weil das Kassenbuch es auch ist.
let private bookingGate = new Threading.SemaphoreSlim(1, 1)

/// Was Bob heute (Berliner Kalendertag von `now`) schon gebucht hat: Summe der Beträge ohne
/// Vorzeichen in Euro und Anzahl, aus den gespeicherten Ereignissen.
let private loadDailyUsage (berlinZone: TimeZoneInfo) (now: DateTime) : Async<decimal * int> =
    async {
        let fromUtc, toUtc = berlinDayBoundsUtc berlinZone now
        let! amounts = Ledger.Persistence.loadBobBookedAmountsBetween fromUtc toUtc
        return (amounts |> List.sumBy (fun m -> abs m.Amount)), amounts.Length
    }

/// Wie lange die YNAB-Kategorien für die Bot-Schnittstelle im Speicher bleiben (ADR 0068, Punkt 4).
let categoriesTtl = TimeSpan.FromMinutes 5.0

/// Anfragen je Zeitfenster auf `/bot/` (ADR 0068, Punkt 4).
let rateLimitPerWindow = 10

/// Länge des Drosselfensters.
let rateLimitWindow = TimeSpan.FromMinutes 1.0

/// Gleitendes Fenster über alle Bot-Anfragen, im Speicher und thread-sicher. Abgewiesene
/// Anfragen zählen nicht mit, damit ein Aufrufer nach Ablauf des Fensters wieder durchkommt.
type BotRateLimiter(limit: int, window: TimeSpan) =
    let gate = obj ()
    let hits = Collections.Generic.Queue<DateTime>()

    /// `None`: die Anfrage ist erlaubt und gezählt. `Some seconds`: gedrosselt, `seconds` bis
    /// zur nächsten freien Anfrage (mindestens 1).
    member _.TryAcquire(now: DateTime) : int option =
        lock gate (fun () ->
            while hits.Count > 0 && hits.Peek() + window <= now do
                hits.Dequeue() |> ignore
            if hits.Count < limit then
                hits.Enqueue now
                None
            else
                let wait = hits.Peek() + window - now
                Some (max 1 (int (Math.Ceiling wait.TotalSeconds))))

/// Die Kategorien aus YNAB und ihre Zuordnung zu Gruppen (Gruppe, Kategorie), aus einem Aufruf (ledger-xeza9).
type BotCategories = YnabCategory list * (Guid * Guid) list

/// Kategorien-Cache der Bot-Schnittstelle: Kategorien und Zuordnung. Nur Erfolge werden gehalten; ein Fehler ohne
/// gültigen Cache geht an den Aufrufer. BBs Kategorie-Zustand gehört nicht hinein, er wird je Anfrage frisch
/// gelesen (`LoadCategoryLayout`).
type BotCategoryCache() =
    let gate = new Threading.SemaphoreSlim(1, 1)
    [<VolatileField>]
    let mutable cached : (DateTime * BotCategories) option = None

    member _.Get(now: DateTime, load: unit -> Async<Result<BotCategories, string>>) : Async<Result<BotCategories, string>> =
        async {
            do! gate.WaitAsync() |> Async.AwaitTask
            try
                match cached with
                | Some (at, categories) when at + categoriesTtl > now -> return Ok categories
                | _ ->
                    let! loaded = load ()
                    match loaded with
                    | Ok categories -> cached <- Some (now, categories)
                    | Error _ -> ()
                    return loaded
            finally
                gate.Release() |> ignore
        }

    /// Der gehaltene Stand, solange er gilt, ohne zu laden und ohne auf ein laufendes Laden zu warten. Für den
    /// Commit, der YNAB nicht aufruft (ledger-xeza9, Review).
    member _.TryGetValid(now: DateTime) : BotCategories option =
        match cached with
        | Some (at, categories) when at + categoriesTtl > now -> Some categories
        | _ -> None

/// Alles, was von außen kommt.
type BotDeps = {
    Token: unit -> string option
    /// Die Obergrenze je Buchung aus `BOT_MAX_AMOUNT_EUR` (`ServerConfig.resolveBotMaxAmountEur`).
    /// `Invalid` heißt: gesetzt, aber ungültig, Bob ist gesperrt (ADR 0068, Nachtrag 2026-11-10).
    MaxAmountEur: unit -> Server.ServerConfig.BotMaxAmount
    Now: unit -> DateTime
    /// Europe/Berlin, einmal beim Start aufgelöst: Kalendertag für Datumsfenster und Tagesgrenze.
    BerlinZone: TimeZoneInfo
    /// Kategorien und ihre Zuordnung zu Gruppen aus YNAB, über `BotCategoryCache` 5 Minuten gehalten.
    LoadCategories: unit -> Async<Result<BotCategories, string>>
    /// BBs Kategorie-Zustand (deaktivierte Kategorien und Gruppen, ADR 0088), je Anfrage frisch gelesen, nie gecacht
    /// (ledger-xeza9). Ein Fehler sperrt Vorschau, Commit und Kategorienliste (fail-closed, 503).
    LoadCategoryLayout: unit -> Async<Result<Shared.Budgeting.CategoryLayout, string>>
    ResolveTarget: unit -> Async<Result<BotTarget, string>>
    /// Der Push nach YNAB auf das Konto der Vorschau, mit dem Request, den die Barbuchung
    /// (`Ledger.CommandHandlers.addCashBookingWith`) aus denselben Werten wie die
    /// Kassenbuch-Eingabe baut (ledger-bk3q8), ohne `import_id` (ledger-ay81j, ADR 0066
    /// Nachtrag 2026-11-13).
    Push: YnabAccountId * ManualTransactionRequest -> Async<YnabResult<string>>
    /// Das Buchen ins Kassenbuch mit anschließendem Push. Live ist das
    /// `Ledger.CommandHandlers.addCashExpense`; Tests lösen hier Ausnahmen vor und nach dem
    /// Schreiben aus (ledger-z71ka).
    AddCashExpense: Ledger.CommandHandlers.AddCashExpense
    TriggerMirror: unit -> unit
    Store: BotPreviewStore
    Limiter: BotRateLimiter
    Categories: BotCategoryCache
}

/// Kategorien über den Cache; Vorschau und `GET /bot/categories` teilen ihn.
let private cachedCategories (deps: BotDeps) =
    deps.Categories.Get(deps.Now(), deps.LoadCategories)

/// Die Antwort, wenn BBs Kategorie-Zustand nicht lesbar ist (ledger-xeza9, ADR 0097 Nachtrag 2026-12-06): fail-closed,
/// wie `deactivatedForTargets` (ADR 0088 Nachtrag 2026-11-09), nicht wie `layoutBestEffort`.
let categoryStateUnavailableText = "BBs Kategorie-Zustand ist nicht lesbar, Bob kann gerade nicht buchen"

// ============================================
// Antworten
// ============================================

let private respond (status: int) (json: JsonValue) : HttpHandler =
    fun _ ctx ->
        task {
            ctx.Response.StatusCode <- status
            ctx.Response.ContentType <- "application/json; charset=utf-8"
            do! ctx.Response.WriteAsync(Encode.toString 0 json)
            return Some ctx
        }

let private errorBody (code: string) (message: string) (extra: (string * JsonValue) list) : JsonValue =
    Encode.object ([ "error", Encode.string code; "message", Encode.string message ] @ extra)

let private categoryJson (c: YnabCategory) : JsonValue =
    let (YnabCategoryId id) = c.Id
    Encode.object [
        "id", Encode.string (id.ToString())
        "name", Encode.string c.Name
        "group", Encode.string c.GroupName
    ]

let private directionText (d: BotDirection) = match d with BotOutflow -> "outflow" | BotInflow -> "inflow"

let private isoDate (d: DateTime) = d.ToString("yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture)

let private isoInstant (d: DateTime) =
    d.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", Globalization.CultureInfo.InvariantCulture)

let private previewJson (p: BotPreview) : JsonValue =
    Encode.object [
        "preview_id", Encode.string (p.Id.ToString())
        "expires_at", Encode.string (isoInstant p.ExpiresAt)
        "account", Encode.string p.Target.AccountName
        "amount", Encode.float (float p.AmountEur)
        "currency", Encode.string "EUR"
        "direction", Encode.string (directionText p.Direction)
        "payee", Encode.string p.Payee
        "category", categoryJson p.Category
        "date", Encode.string (isoDate p.Date)
        "memo", (match p.Memo with Some m -> Encode.string m | None -> Encode.nil)
    ]

let private commitJson (previewId: Guid) (r: BotCommitResult) : JsonValue =
    Encode.object [
        "preview_id", Encode.string (previewId.ToString())
        "status", Encode.string "booked"
        "entry_id", Encode.string (r.EntryId.ToString())
        "pushed_to_ynab", Encode.bool r.PushedToYnab
        "push_error", (match r.PushError with Some e -> Encode.string e | None -> Encode.nil)
    ]

// ============================================
// Anmeldung
// ============================================

/// Vergleicht in konstanter Zeit, damit die Antwortzeit das Token nicht verrät. Beide Seiten werden vorher
/// mit SHA-256 gehasht (infrastructure-vp308): `FixedTimeEquals` kehrt bei ungleicher Länge sofort zurück
/// und verriet so die Länge des Tokens; Hashes sind immer 32 Bytes lang.
let private tokenMatches (expected: string) (header: string) : bool =
    let prefix = "Bearer "
    if isNull header || not (header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) then false
    else
        let given = header.Substring(prefix.Length).Trim()
        let hash (text: string) = System.Security.Cryptography.SHA256.HashData(Text.Encoding.UTF8.GetBytes text)
        System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
            ReadOnlySpan<byte>(hash expected),
            ReadOnlySpan<byte>(hash given)
        )

// ============================================
// Handler
// ============================================

/// Liest den Rumpf der Vorschau, höchstens `botMaxBodyBytes + 1` Bytes (ledger-b7k2q). `None`,
/// wenn er größer als `botMaxBodyBytes` ist. Gezählt werden die gelesenen Bytes, nicht
/// `Content-Length` (kann fehlen oder lügen); als UTF-8 gelesen wird erst nach der Prüfung.
/// Kestrels `MaxRequestBodySize` gälte für den ganzen Host samt `/api`, und
/// `IHttpMaxRequestBodySizeFeature` wirft außerhalb des JSON-Fehlerformats (ADR 0097).
let private readBody (ctx: HttpContext) : Task<string option> =
    task {
        let buffer = Array.zeroCreate<byte> (botMaxBodyBytes + 1)
        let mutable total = 0
        let mutable finished = false
        while not finished && total < buffer.Length do
            let! read = ctx.Request.Body.ReadAsync(buffer, total, buffer.Length - total)
            if read = 0 then finished <- true else total <- total + read
        if total > botMaxBodyBytes then
            return None
        else
            use reader = new IO.StreamReader(new IO.MemoryStream(buffer, 0, total), Text.Encoding.UTF8)
            let! text = reader.ReadToEndAsync()
            return Some text
    }

/// 503 `category_state_unavailable`: BBs Kategorie-Zustand ist nicht lesbar (ledger-xeza9).
let private categoryStateUnavailable : HttpHandler =
    respond 503 (errorBody "category_state_unavailable" categoryStateUnavailableText [])

/// BBs Kategorie-Zustand frisch gelesen (ledger-xeza9). `None` heißt gesperrt: der Grund steht nur im Log, nie in
/// der Antwort.
let private readCategoryLayout (deps: BotDeps) : Async<Shared.Budgeting.CategoryLayout option> =
    async {
        match! deps.LoadCategoryLayout() with
        | Ok layout -> return Some layout
        | Error reason ->
            eprintfn "[Bot] Kategorie-Zustand nicht lesbar: %s" reason
            return None
    }

let private fieldErrorsResponse (errors: BotFieldError list) : HttpHandler =
    let fields =
        errors
        |> List.map (fun e -> Encode.object [ "field", Encode.string e.BotField; "message", Encode.string e.BotProblem ])
    respond 400 (errorBody "invalid_request" "Die Anfrage ist ungültig" [ "fields", Encode.list fields ])

/// Antwort auf eine Ausnahme in der Vorschau. Die Vorschau wird erst nach allen Prüfungen gespeichert, eine Ausnahme
/// davor lässt nichts liegen, und gebucht wird erst beim Commit (ledger-nt03p).
let previewFailedText = "Die Vorschau ist fehlgeschlagen, es wurde nichts gebucht. Eine neue Vorschau ist sicher."

/// Antwort auf eine Ausnahme beim Laden der Kategorien (ledger-nt03p).
let categoriesFailedText = "Die Kategorien ließen sich nicht laden. Ein erneuter Aufruf ist sicher."

let private previewHandler (deps: BotDeps) (maxAmountEur: decimal) : HttpHandler =
    fun _ ctx ->
        task {
            // Ohne diesen Fang kam in der Produktion ein leeres 500 statt JSON (ADR 0097).
            try
                let now = deps.Now()
                let! body = readBody ctx
                match body |> Option.map (parseBotPreviewRequest (checkBotBookingDate (berlinDayOf deps.BerlinZone now))) with
                | None -> return! fieldErrorsResponse [ botBodyTooLarge ] earlyReturn ctx
                | Some (Error errors) -> return! fieldErrorsResponse errors earlyReturn ctx
                | Some (Ok input) ->
                    match checkBotAmount maxAmountEur input.AmountEur with
                    | Error reason ->
                        return! respond 422 (errorBody "amount_not_allowed" reason []) earlyReturn ctx
                    | Ok () ->
                        let! usedSum, usedCount = loadDailyUsage deps.BerlinZone now |> Async.StartAsTask
                        match checkBotDailyLimit usedSum usedCount input.AmountEur with
                        | Error reason -> return! respond 422 (errorBody "daily_limit_reached" reason []) earlyReturn ctx
                        | Ok () ->
                            let! target = deps.ResolveTarget() |> Async.StartAsTask
                            match target with
                            | Error reason ->
                                return! respond 422 (errorBody "no_quick_add_account" reason []) earlyReturn ctx
                            | Ok target ->
                                let! categories = cachedCategories deps |> Async.StartAsTask
                                match categories with
                                | Error reason ->
                                    return! respond 502 (errorBody "ynab_unavailable" reason []) earlyReturn ctx
                                | Ok (categories, placements) ->
                                    // BBs Zustand frisch, nicht aus dem Cache: eine eben deaktivierte Kategorie fehlt ab der
                                    // nächsten Anfrage (ledger-xeza9).
                                    match! readCategoryLayout deps |> Async.StartAsTask with
                                    | None -> return! categoryStateUnavailable earlyReturn ctx
                                    | Some layout ->
                                        let deactivated = Shared.Budgeting.effectiveDeactivated layout placements
                                        let unresolved code message (candidates: YnabCategory list) =
                                            respond
                                                422
                                                (errorBody code message [ "candidates", Encode.list (candidates |> List.map categoryJson) ])
                                        match resolveBotCategory deactivated categories input.Category with
                                        | BotCategoryUnknown candidates ->
                                            return!
                                                unresolved "category_not_found" $"Keine Kategorie passt zu '{input.Category}'" candidates earlyReturn ctx
                                        | BotCategoryAmbiguous candidates ->
                                            return!
                                                unresolved "category_ambiguous" $"Mehrere Kategorien passen zu '{input.Category}'" candidates earlyReturn ctx
                                        | BotCategoryResolved category ->
                                            deps.Store.Purge now
                                            let preview = {
                                                Id = Guid.NewGuid()
                                                CreatedAt = now
                                                ExpiresAt = now + previewTtl
                                                Target = target
                                                AmountEur = input.AmountEur
                                                Direction = input.Direction
                                                Payee = input.Payee
                                                Category = category
                                                CategoryGroupId =
                                                    let (YnabCategoryId categoryId) = category.Id
                                                    placements |> List.tryFind (fun (_, c) -> c = categoryId) |> Option.map fst
                                                Date = input.Date
                                                Memo = input.Memo
                                            }
                                            // Erst den Rumpf bauen, dann speichern: scheitert der Rumpf, antwortet der
                                            // Catch mit `preview_failed`, und es liegt keine Vorschau im Speicher.
                                            let body = previewJson preview
                                            deps.Store.Add preview
                                            return! respond 200 body earlyReturn ctx
            with ex ->
                eprintfn "[Bot] Vorschau fehlgeschlagen: %O" ex
                return! respond 500 (errorBody "preview_failed" previewFailedText []) earlyReturn ctx
        }

/// Was das Kassenbuch zu einer schon geschriebenen Buchung sagt (ledger-z71ka): verknüpft,
/// mit dem Grund des offenen Push-Fehlschlags, oder mit `unknownPushStateText`, wenn der Push
/// nicht zu Ende lief. `None`, wenn unter der Id nichts steht.
let private bookedFromLedger (entryId: Ledger.Events.EntryId) : Async<BotCommitResult option> =
    async {
        let! state = Ledger.QueryHandlers.getYnabPushState entryId
        let (Ledger.Events.EntryId id) = entryId
        return
            state
            |> Option.map (fun state ->
                match state with
                | Ledger.QueryHandlers.LinkedInYnab -> { EntryId = id; PushedToYnab = true; PushError = None }
                | Ledger.QueryHandlers.NotLinkedToYnab (PushFailed failure) ->
                    { EntryId = id; PushedToYnab = false; PushError = Some failure.Reason }
                | Ledger.QueryHandlers.NotLinkedToYnab PushOutcomeUnknown ->
                    { EntryId = id; PushedToYnab = false; PushError = Some unknownPushStateText })
    }

/// Prüft die Kategorie gegen BBs unter der Sperre gelesenen Zustand (ledger-xeza9), dann Datumsfenster und Tagesgrenze
/// am Zeitpunkt des Commits und bucht. Das Fenster wird neu geprüft, weil der Commit nach Berliner Mitternacht an einem
/// anderen Tag liegen kann als die Vorschau (ledger-b7k2q, ADR 0068 Punkt 3). Ein `now` für Prüfung, Zählung und
/// Buchung.
let private bookWithinBotLimits
    (deps: BotDeps)
    (layout: Shared.Budgeting.CategoryLayout)
    (p: BotPreview)
    (entryId: Ledger.Events.EntryId)
    : Async<BotCommitOutcome> =
    async {
        let now = deps.Now()
        // Kategorie oder Gruppe nach der Vorschau in BB deaktiviert (ledger-xeza9): gegen BBs frisch gelesenen Zustand
        // und YNABs Gruppe aus dem noch gültigen Kategorien-Cache, sonst die der Vorschau, ohne YNAB-Aufruf.
        let (YnabCategoryId categoryId) = p.Category.Id
        let groupId = botCommitGroupOf (deps.Categories.TryGetValid now |> Option.map snd) p.CategoryGroupId categoryId
        let rejection =
            checkBotCategoryActive layout groupId p.Category
            |> Result.mapError BotCategoryDeactivated
            |> Result.bind (fun () -> checkBotBookingDate (berlinDayOf deps.BerlinZone now) p.Date |> Result.mapError BotDateNotAllowed)
        match rejection with
        | Error outcome -> return outcome
        | Ok () ->
            let! usedSum, usedCount = loadDailyUsage deps.BerlinZone now
            match checkBotDailyLimit usedSum usedCount p.AmountEur with
            | Error reason -> return BotDailyLimitReached reason
            | Ok () ->
                let (Ledger.Events.EntryId id) = entryId
                // Die gemeinsame Barbuchung (ledger-bk3q8): Vorzeichen, Request und
                // Kassenbuch-Eingabe entstehen an einer Stelle.
                let booking : Ledger.CommandHandlers.CashBooking = {
                    AccountId = p.Target.LedgerAccountId
                    Date = p.Date
                    Amount = p.AmountEur
                    IsOutflow = (p.Direction = BotOutflow)
                    Payee = p.Payee
                    Memo = p.Memo
                    Category = Some ({ CategoryId = p.Category.Id; CategoryName = p.Category.Name } : Ledger.Events.CategoryRef)
                }
                match!
                    Ledger.CommandHandlers.addCashBookingWith
                        deps.AddCashExpense
                        Ledger.Events.Bob
                        now
                        entryId
                        (fun request -> deps.Push (p.Target.YnabAccountId, request))
                        deps.TriggerMirror
                        booking
                with
                | Ok _ -> return BotBooked { EntryId = id; PushedToYnab = true; PushError = None }
                | Error err ->
                    return
                        BotBooked
                            { EntryId = id
                              PushedToYnab = false
                              PushError = Some (ynabErrorText err) }
    }

/// Prüfung von Kategorie, Datumsfenster und Tagesgrenze und Buchung unter einer Sperre (siehe
/// `bookingGate`). Steht unter `entryId` schon eine Buchung (ein früherer Versuch warf danach),
/// gilt sie als das Ergebnis, ohne neue Buchung und ohne neuen Push (ADR 0021: Erneut senden und
/// Spiegel sind dafür zuständig), auch wenn der Commit inzwischen am nächsten Berliner Tag liegt.
/// Sonst liest der Versuch BBs Kategorie-Zustand unter der Sperre: Unter `bookingGate` läuft auch der
/// YNAB-Push eines anderen Commits, ein vor dem Warten gelesener Zustand kann so alt sein wie dieser
/// Aufruf (ledger-xeza9, Review). Ist er nicht lesbar, endet der Versuch mit
/// `BotCategoryStateUnavailable`, ohne Buchung; `CommitOnce` ersetzt ihn beim nächsten Aufruf. Sonst
/// bucht er mit derselben `entryId`, wieder unter Prüfung von Datumsfenster und Tagesgrenze am
/// Zeitpunkt des Commits (ADR 0068).
let private bookPreview (deps: BotDeps) (p: BotPreview) (entryId: Ledger.Events.EntryId) : Async<BotCommitOutcome> =
    async {
        do! bookingGate.WaitAsync() |> Async.AwaitTask
        try
            match! bookedFromLedger entryId with
            | Some booked -> return BotBooked booked
            | None ->
                match! readCategoryLayout deps with
                | None -> return BotCategoryStateUnavailable
                | Some layout -> return! bookWithinBotLimits deps layout p entryId
        finally
            bookingGate.Release() |> ignore
    }

let private commitHandler (deps: BotDeps) (idText: string) : HttpHandler =
    fun _ ctx ->
        task {
            match Guid.TryParse idText with
            | false, _ ->
                return! respond 404 (errorBody "preview_not_found" "Unbekannte Vorschau" []) earlyReturn ctx
            | true, id ->
                match deps.Store.TryGet id with
                | None ->
                    return! respond 404 (errorBody "preview_not_found" "Unbekannte Vorschau" []) earlyReturn ctx
                | Some preview when not (deps.Store.HasCommitStarted id) && preview.ExpiresAt <= deps.Now() ->
                    return!
                        respond 410 (errorBody "preview_expired" "Die Vorschau ist abgelaufen, bitte neu anlegen" []) earlyReturn ctx
                | Some preview ->
                    try
                        // BBs Kategorie-Zustand vor dem Start des Commits lesen (ledger-xeza9), als frühes Sperren. Ist er
                        // nicht lesbar, startet kein Commit: Ein späterer Aufruf derselben Vorschau prüft neu, nach Ablauf
                        // der 15 Minuten gilt 410. Geprüft wird die Kategorie mit dem Zustand, den `bookPreview` unter der
                        // Sperre liest.
                        match! readCategoryLayout deps |> Async.StartAsTask with
                        | None -> return! categoryStateUnavailable earlyReturn ctx
                        | Some _ ->
                            let! outcome = deps.Store.CommitOnce(id, bookPreview deps preview)
                            match outcome with
                            | BotBooked result -> return! respond 200 (commitJson id result) earlyReturn ctx
                            | BotDailyLimitReached message ->
                                return! respond 422 (errorBody "daily_limit_reached" message []) earlyReturn ctx
                            | BotDateNotAllowed message ->
                                return! respond 422 (errorBody "date_not_allowed" message []) earlyReturn ctx
                            | BotCategoryDeactivated message ->
                                return! respond 422 (errorBody "category_deactivated" message []) earlyReturn ctx
                            | BotCategoryStateUnavailable -> return! categoryStateUnavailable earlyReturn ctx
                            | BotPreviewGone ->
                                return! respond 404 (errorBody "preview_not_found" "Unbekannte Vorschau" []) earlyReturn ctx
                    with ex ->
                        printfn "[Bot] Commit %O fehlgeschlagen: %s" id ex.Message
                        let message =
                            "Die Buchung ist fehlgeschlagen. Ein erneuter Commit derselben preview_id ist sicher: "
                            + "er bucht höchstens einmal und meldet eine schon gespeicherte Buchung"
                        return! respond 500 (errorBody "commit_failed" message []) earlyReturn ctx
        }

let private categoriesHandler (deps: BotDeps) : HttpHandler =
    fun _ ctx ->
        task {
            try
                let! categories = cachedCategories deps |> Async.StartAsTask
                match categories with
                | Error reason -> return! respond 502 (errorBody "ynab_unavailable" reason []) earlyReturn ctx
                | Ok (categories, placements) ->
                    match! readCategoryLayout deps |> Async.StartAsTask with
                    | None -> return! categoryStateUnavailable earlyReturn ctx
                    | Some layout ->
                        let deactivated = Shared.Budgeting.effectiveDeactivated layout placements
                        let items = selectableBotCategories deactivated categories |> List.map categoryJson
                        return! respond 200 (Encode.object [ "categories", Encode.list items ]) earlyReturn ctx
            with ex ->
                eprintfn "[Bot] Kategorien fehlgeschlagen: %O" ex
                return! respond 500 (errorBody "categories_failed" categoriesFailedText []) earlyReturn ctx
        }

/// Wie der Proxy (Caddy `^/bot(/|$)`, ohne Groß-/Kleinschreibung): `/bot`, `/bot/…` und
/// `/bot%2f…`. Kestrel lässt `%2F` in `Request.Path` unausgepackt, der Handler sieht es so.
let private isBotPath (path: string) =
    path.Equals("/bot", StringComparison.OrdinalIgnoreCase)
    || path.StartsWith("/bot/", StringComparison.OrdinalIgnoreCase)
    || path.StartsWith("/bot%2f", StringComparison.OrdinalIgnoreCase)

/// Der Einstieg: alles unter `/bot/` wird hier beantwortet, alles andere geht weiter an
/// die nächsten Handler. Ohne gültiges Bearer-Token (oder ohne gesetztes Token) 401.
/// Ist `BOT_MAX_AMOUNT_EUR` gesetzt, aber ungültig, ist Bob gesperrt: jede angemeldete
/// Anfrage bekommt 503 `bot_blocked`, vor jeder anderen Prüfung, ohne YNAB-Aufruf und ohne
/// Rohwert in der Antwort (ADR 0068, Nachtrag 2026-11-10). Danach Routen, unbekannte Pfade
/// 404 als JSON.
/// Fremde Pfade: `skipPipeline`, nicht `next ctx`. Im `choose` von Api.webApp hieße
/// `next ctx` "erledigt", die Remoting-Handler dahinter kämen nie dran.
let handler (deps: BotDeps) : HttpHandler =
    fun _next ctx ->
        let path = if ctx.Request.Path.HasValue then ctx.Request.Path.Value else ""
        if not (isBotPath path) then
            skipPipeline
        else
          match deps.Limiter.TryAcquire(deps.Now()) with
          | Some retryAfter ->
            ctx.Response.Headers["Retry-After"] <- string retryAfter
            respond 429 (errorBody "rate_limited" "Zu viele Anfragen, bitte später erneut versuchen" [ "retry_after_seconds", Encode.int retryAfter ]) earlyReturn ctx
          | None ->
            let authorized =
                match deps.Token() with
                | None -> false
                | Some token -> tokenMatches token (string ctx.Request.Headers.Authorization)
            if not authorized then
                respond 401 (errorBody "unauthorized" "Kein gültiges Bearer-Token" []) earlyReturn ctx
            else
              match Server.ServerConfig.effectiveBotMaxAmountEur (deps.MaxAmountEur()) with
              | None ->
                respond 503 (errorBody "bot_blocked" Server.ServerConfig.botBlockedReason []) earlyReturn ctx
              | Some maxAmountEur ->
                let segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries) |> List.ofArray
                let routed =
                    match ctx.Request.Method, segments with
                    | "POST", [ "bot"; "transactions"; "preview" ] -> previewHandler deps maxAmountEur
                    | "POST", [ "bot"; "transactions"; id; "commit" ] -> commitHandler deps id
                    | "GET", [ "bot"; "categories" ] -> categoriesHandler deps
                    | _ -> respond 404 (errorBody "not_found" "Unbekannter Pfad" [])
                routed earlyReturn ctx

// ============================================
// Echte Umgebung
// ============================================

let private ynabContext () : Async<Result<string * YnabBudgetId, string>> =
    async {
        let! tokenOpt = Persistence.Settings.getSetting "ynab_token"
        let! budgetOpt = Persistence.Settings.getSetting "ynab_default_budget_id"
        match tokenOpt, budgetOpt with
        | None, _ -> return Error "Kein YNAB-Token eingerichtet"
        | _, None -> return Error "Kein Standard-Budget eingerichtet"
        | Some token, Some budgetId -> return Ok (token, YnabBudgetId budgetId)
    }

/// Bobs Push mit dem `HttpClient` des Einzel-Posts (ledger-ay81j): Token und Budget aus
/// `context`, die Barbuchung ohne `import_id`, ohne Flag und ohne Übertrag auf das Konto der
/// Vorschau.
let botPushOn
    (http: System.Net.Http.HttpClient)
    (context: unit -> Async<Result<string * YnabBudgetId, string>>)
    : YnabAccountId * ManualTransactionRequest -> Async<YnabResult<string>> =
    fun (ynabAccountId, request) ->
        async {
            match! context () with
            | Error reason -> return Error (YnabError.Unauthorized reason)
            | Ok (token, budgetId) ->
                return! Server.YnabClient.createTransactionOn http None None None token budgetId ynabAccountId request
        }

/// Bobs Kategorien mit ihrer Zuordnung zu Gruppen (ledger-xeza9, Review): Token und Budget aus `context`, der Abruf
/// über `fetch`. Die Zuordnung geht unverändert weiter; ohne sie schaltete „Gruppe deaktiviert“ für Bob ganz ab (Liste,
/// Vorschau, Commit).
let botCategoriesVia
    (fetch: string -> YnabBudgetId -> Async<YnabResult<BotCategories>>)
    (context: unit -> Async<Result<string * YnabBudgetId, string>>)
    : unit -> Async<Result<BotCategories, string>> =
    fun () ->
        async {
            match! context () with
            | Error reason -> return Error reason
            | Ok (token, budgetId) ->
                match! fetch token budgetId with
                | Ok placed -> return Ok placed
                | Error err -> return Error (ynabErrorText err)
        }

/// Die Umgebung der laufenden App mit dem `HttpClient` des Einzel-Posts. Eine Instanz teilt sich
/// einen Vorschau-Speicher.
let liveDepsOn (berlinZone: TimeZoneInfo) (http: System.Net.Http.HttpClient) : BotDeps =
    {
        Token = fun () -> Server.ServerConfig.resolveBotToken (Environment.GetEnvironmentVariable Server.ServerConfig.botApiTokenVariable)
        MaxAmountEur =
            fun () -> Server.ServerConfig.resolveBotMaxAmountEur (Environment.GetEnvironmentVariable Server.ServerConfig.botMaxAmountVariable)
        Now = fun () -> DateTime.UtcNow
        BerlinZone = berlinZone
        LoadCategories = botCategoriesVia Server.YnabClient.getCategoriesPlaced ynabContext
        LoadCategoryLayout = Budgeting.Persistence.loadCategoryLayout
        ResolveTarget =
            fun () ->
                async {
                    match! Ledger.QueryHandlers.resolveQuickAddAccount () with
                    | Error reason -> return Error reason
                    | Ok account ->
                        return
                            Ok { LedgerAccountId = account.LedgerAccountId; YnabAccountId = account.YnabAccountId; AccountName = account.AccountName }
                }
        Push = botPushOn http ynabContext
        AddCashExpense = Ledger.CommandHandlers.addCashExpense
        TriggerMirror = Ledger.CommandHandlers.triggerMirrorInBackground
        Store = BotPreviewStore()
        Limiter = BotRateLimiter(rateLimitPerWindow, rateLimitWindow)
        Categories = BotCategoryCache()
    }

/// Die Umgebung der laufenden App mit dem gemeinsamen Client des Servers.
let liveDeps (berlinZone: TimeZoneInfo) : BotDeps = liveDepsOn berlinZone Server.YnabClient.sharedHttpClient
