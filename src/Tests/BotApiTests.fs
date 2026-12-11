module BotApiTests

// Routen der Bot-Schnittstelle (ledger-b0b7q, ADR 0066) über den Giraffe-Handler, gegen die
// In-Memory-Datenbank (ADR 0030), nie gegen die Produktionsdatenbank. YNAB, Uhr und
// Quick-Add-Konto sind injiziert. Beträge: Euro und YNAB-Milliunits werden benannt.

open System
open System.IO
open System.Text.Json
open System.Threading
open System.Threading.Tasks
open Microsoft.AspNetCore.Http

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Persistence
open Server.BotApi

let private token = "test-token-123"
let private accountId = LedgerAccountId (Guid.Parse "0195c000-0000-7000-8000-0000000000b0")
let private ynabAccountId = YnabAccountId (Guid.Parse "0195c000-0000-7000-8000-0000000000b1")

let private cat name group hidden : YnabCategory =
    { Id = YnabCategoryId (Guid.NewGuid()); Name = name; GroupName = group; Available = None; Hidden = hidden }

let private haushaltshilfe = cat "Haushaltshilfe" "Haushalt" false
let private waescheHaushalt = cat "Wäsche" "Haushalt" false
let private waescheKleidung = cat "Wäsche" "Kleidung" false
let private categories =
    [ haushaltshilfe
      waescheHaushalt
      waescheKleidung
      cat "Altlast" "Haushalt" true
      cat "Inflow: Ready to Assign" internalMasterGroupName false ]

let private guidOf (c: YnabCategory) = let (YnabCategoryId g) = c.Id in g

module CategoryList = Server.Budgeting.CategoryList

/// Eine Gruppe von BBs Kategorienliste mit ihren Kategorien in dieser Folge und mit der genannten Art (ledger-b3q6w).
let private listedGroup (groupId: Guid) (name: string) (members: (YnabCategory * CategoryList.CategoryKind) list) : CategoryList.CategoryListGroup =
    { Group = { Id = groupId; Name = name; Position = 0; HiddenInYnab = false; DeletedInYnab = false }
      Categories =
        members
        |> List.mapi (fun i (c, kind) ->
            { Id = c.Id; GroupId = Some groupId; Name = c.Name; Kind = kind; Position = i; HiddenInYnab = c.Hidden; DeletedInYnab = false }) }

let private kindOf (c: YnabCategory) =
    if c.Name = "Inflow: Ready to Assign" then CategoryList.ReadyToAssign else CategoryList.Normal

/// BBs Kategorienliste aus Kategorien, je Gruppenname eine Gruppe in der Folge des ersten Auftretens (ledger-b3q6w).
let private listOf (groupIdOf: string -> Guid) (cats: YnabCategory list) : CategoryList.CategoryList =
    { Groups =
        cats
        |> List.groupBy (fun c -> c.GroupName)
        |> List.map (fun (name, members) -> listedGroup (groupIdOf name) name (members |> List.map (fun c -> c, kindOf c)))
      Ungrouped = [] }

/// Gruppen-Ids zu den Gruppennamen der Liste (ledger-xeza9).
let private haushaltGroup = Guid.NewGuid()
let private otherGroups = Collections.Concurrent.ConcurrentDictionary<string, Guid>()
let private groupIdOf (name: string) = if name = "Haushalt" then haushaltGroup else otherGroups.GetOrAdd(name, fun _ -> Guid.NewGuid())
let private bbList : CategoryList.CategoryList = listOf groupIdOf categories

/// Die Tagesgrenze zählt alle Bob-Buchungen eines Berliner Kalendertags in der geteilten
/// In-Memory-Datenbank. Damit kein Test vom Kalendertag eines anderen abhängt, bekommt jede
/// Testumgebung einen eigenen Tag D aus diesem Zähler. Benutzt werden darf D-1 bis D+2,
/// deshalb liegen vier Tage zwischen zwei Umgebungen (infrastructure-hdf7j).
let mutable private lastTestDay = 0
let private testDayStride = 4
let private firstTestDay = DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc)

let private nextTestDay () =
    firstTestDay.AddDays(float (Interlocked.Increment(&lastTestDay) * testDayStride))

/// Eine Testumgebung mit zählbarem Push und verstellbarer Uhr. Die Uhr startet um 10:00 UTC
/// am eigenen Tag D (in Berlin derselbe Kalendertag).
/// `ynabTarget = false` (ledger-c9j4q, ADR 0112 Punkt 7): die Einstellungen tragen weder Token noch Budget, mit
/// `blankYnabSettings` beide nur aus Leerzeichen. Push und Spiegel-Auslöser werfen dann, damit ein Aufruf ohne Ziel
/// den Commit sichtbar scheitern lässt; gezählt wird er trotzdem. `withoutYnab` (ynab-sync-t62zr) setzt zu Token und
/// Budget den Schalter „ohne YNAB“: dann gibt es ebenso kein Ziel, Push und Spiegel werfen.
type private Env(?pushResult: Async<YnabResult<string>>, ?target: Result<BotTarget, string>, ?token': string option, ?delayMs: int, ?rateLimit: int, ?addCashExpense, ?ynabTarget: bool, ?blankYnabSettings: bool, ?withoutYnab: bool) =
    let switchedOff = defaultArg withoutYnab false
    let hasYnabTarget = defaultArg ynabTarget true && not switchedOff
    let ynabSetting (key: string) : string option =
        match hasYnabTarget || switchedOff, defaultArg blankYnabSettings false, key with
        | _, _, Server.YnabTarget.WithoutYnabSettingKey when switchedOff -> Some "2027-01-20T08:00:00Z"
        | true, _, Server.YnabTarget.TokenSettingKey -> Some "ynab-token-kuenstlich"
        | true, _, Server.YnabTarget.BudgetSettingKey -> Some "budget-kuenstlich"
        | false, true, (Server.YnabTarget.TokenSettingKey | Server.YnabTarget.BudgetSettingKey) -> Some "   "
        | _ -> None
    let mutable mirrors = 0
    let day = nextTestDay ()
    let mutable now = day.AddHours 10.0
    let mutable pushes = 0
    let mutable categoryLoads = 0
    let mutable list : Result<CategoryList.CategoryList, string> = Ok bbList
    let mutable layout : Result<Shared.Budgeting.CategoryLayout, string> = Ok Shared.Budgeting.emptyCategoryLayout
    let mutable layoutLoads = 0
    /// Wie oft BBs Kategorienliste gelesen wurde (ledger-b3q6w).
    member _.CategoryLoads = categoryLoads
    /// BBs Kategorienliste, wie `LoadCategoryList` sie bei der nächsten Anfrage liest (ledger-b3q6w).
    member _.List with get () = list and set v = list <- v
    /// BBs Kategorie-Zustand, wie `LoadCategoryLayout` ihn bei der nächsten Anfrage liest (ledger-xeza9).
    member _.Layout with get () = layout and set v = layout <- v
    member _.LayoutLoads = layoutLoads
    member _.Now with get () = now and set v = now <- v
    /// Der eigene Tag D dieser Umgebung (UTC-Mitternacht).
    member _.Day = day
    /// Stellt die Uhr auf D plus `offsetDays`, zur angegebenen UTC-Uhrzeit.
    member _.SetUtc(offsetDays: int, hour: int, minute: int) =
        now <- day.AddDays(float offsetDays).AddHours(float hour).AddMinutes(float minute)
    /// D plus `offsetDays` als Buchungsdatum im Format der Bot-Schnittstelle.
    member _.DateText(offsetDays: int) = day.AddDays(float offsetDays).ToString("yyyy-MM-dd")
    member _.Pushes = pushes
    /// Wie oft der Spiegel-Auslöser lief (ledger-c9j4q).
    member _.Mirrors = mirrors
    member val Deps : BotDeps =
        { Token = fun () -> defaultArg token' (Some token)
          MaxAmountEur = fun () -> Server.ServerConfig.Default
          Now = fun () -> now
          BerlinZone = TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin"
          LoadCategoryList =
            fun () ->
                Interlocked.Increment(&categoryLoads) |> ignore
                async.Return list
          LoadCategoryLayout =
            fun () ->
                Interlocked.Increment(&layoutLoads) |> ignore
                async.Return layout
          ResolveTarget =
            fun () ->
                async.Return (
                    defaultArg target (Ok { LedgerAccountId = accountId; YnabAccountId = ynabAccountId; AccountName = "Bar" })
                )
          Setting = fun key -> async.Return (ynabSetting key)
          Push =
            fun _ _ ->
                async {
                    Interlocked.Increment(&pushes) |> ignore
                    if not hasYnabTarget then failwith "ohne YNAB-Ziel darf kein Push laufen"
                    match delayMs with
                    | Some ms -> do! Async.Sleep ms
                    | None -> ()
                    match pushResult with
                    | Some r -> return! r
                    | None -> return Ok $"ynab-{Guid.NewGuid()}"
                }
          AddCashExpense = defaultArg addCashExpense Ledger.CommandHandlers.addCashExpense
          TriggerMirror =
            fun () ->
                Interlocked.Increment(&mirrors) |> ignore
                if not hasYnabTarget then failwith "ohne YNAB-Ziel darf kein Spiegel laufen"
          Store = BotPreviewStore()
          Limiter = BotRateLimiter(defaultArg rateLimit 100000, rateLimitWindow) }

/// Ruft den Handler auf. Liefert Status und Rumpf, oder -1, wenn der Handler den Pfad nicht
/// beansprucht (None zurückgibt, damit `choose` den nächsten Handler probiert). Ruft er
/// dafür `next` auf, wäre die Anfrage im `choose` von Api.webApp erledigt (Fehler 2026-10-29).
let private call (deps: BotDeps) (meth: string) (path: string) (auth: string option) (body: string) : int * JsonElement option =
    let ctx = DefaultHttpContext()
    ctx.Request.Method <- meth
    ctx.Request.Path <- PathString path
    auth |> Option.iter (fun a -> ctx.Request.Headers["Authorization"] <- a)
    ctx.Request.Body <- new MemoryStream(Text.Encoding.UTF8.GetBytes body)
    let responseBody = new MemoryStream()
    ctx.Response.Body <- responseBody
    let next : Giraffe.Core.HttpFunc = fun c -> Task.FromResult(Some c)
    let result = (handler deps next ctx).GetAwaiter().GetResult()
    if result.IsNone then
        -1, None
    else
        responseBody.Position <- 0L
        let text = (new StreamReader(responseBody)).ReadToEnd()
        ctx.Response.StatusCode, (if text = "" then None else Some (JsonDocument.Parse(text).RootElement))

/// Wie `call`, liefert aber Status, Content-Type und den rohen Rumpf.
let private callRaw (deps: BotDeps) (meth: string) (path: string) (auth: string option) (body: string) : int * string * string =
    let ctx = DefaultHttpContext()
    ctx.Request.Method <- meth
    ctx.Request.Path <- PathString path
    auth |> Option.iter (fun a -> ctx.Request.Headers["Authorization"] <- a)
    ctx.Request.Body <- new MemoryStream(Text.Encoding.UTF8.GetBytes body)
    let responseBody = new MemoryStream()
    ctx.Response.Body <- responseBody
    let next : Giraffe.Core.HttpFunc = fun c -> Task.FromResult(Some c)
    (handler deps next ctx).GetAwaiter().GetResult() |> ignore
    responseBody.Position <- 0L
    ctx.Response.StatusCode, ctx.Response.ContentType, (new StreamReader(responseBody)).ReadToEnd()

/// Fängt, was der Server ins Fehler-Log schreibt, während `work` läuft.
let private serverLogOf (work: unit -> 'a) : 'a * string =
    let original = Console.Error
    use writer = new StringWriter()
    Console.SetError writer
    try
        let result = work ()
        result, writer.ToString()
    finally
        Console.SetError original

/// Wo der Buchungs-Port beim ersten Aufruf wirft (ledger-z71ka): vor dem Schreiben ins
/// Kassenbuch, oder nachdem Buchung und Push gelaufen sind.
type private FaultPoint =
    | BeforeWrite
    | AfterWrite

/// Buchungs-Port, der beim ersten Aufruf an `point` eine Ausnahme wirft und danach wie der
/// echte `addCashExpense` bucht. Steht für einen DB-Fehler mitten im Commit.
let private failingOnce (point: FaultPoint) =
    let calls = ref 0
    fun (actor: Actor) (now: DateTime) (entryId: EntryId) (push: (unit -> Async<YnabResult<string>>) option) (trigger: unit -> unit) (input: Ledger.CommandHandlers.CashExpenseInput) ->
        async {
            let first = Interlocked.Increment(&calls.contents) = 1
            match point with
            | BeforeWrite when first -> return failwith "Datenbank nicht erreichbar"
            | BeforeWrite -> return! Ledger.CommandHandlers.addCashExpense actor now entryId push trigger input
            | AfterWrite ->
                let! result = Ledger.CommandHandlers.addCashExpense actor now entryId push trigger input
                if first then failwith "Datenbank nach dem Schreiben nicht erreichbar"
                return result
        }

let private bearer = Some $"Bearer {token}"

let private uniquePayeeText () = $"Limit-{Guid.NewGuid()}"

/// Heute als Berliner Kalendertag der injizierten Uhr.
let private todayText (deps: BotDeps) =
    (Ledger.Bot.Domain.berlinDayOf deps.BerlinZone (deps.Now())).ToString("yyyy-MM-dd")

let private bodyOf (deps: BotDeps) (payee: string) (amount: string) (direction: string) =
    $"""{{"amount": {amount}, "direction": "{direction}", "payee": "{payee}", "category": "Haushaltshilfe", "date": "{todayText deps}", "memo": "Test"}}"""

let private preview (deps: BotDeps) (payee: string) (amount: string) (direction: string) : Guid =
    match call deps "POST" "/bot/transactions/preview" bearer (bodyOf deps payee amount direction) with
    | 200, Some json -> Guid.Parse(json.GetProperty("preview_id").GetString())
    | status, json -> failtest $"Vorschau sollte 200 liefern, war {status} {json}"

/// Vorschau mit frei gewähltem Buchungsdatum; liefert Status und Rumpf.
let private previewOn (deps: BotDeps) (date: string) (amount: string) (direction: string) =
    let body =
        $"""{{"amount": {amount}, "direction": "{direction}", "payee": "{uniquePayeeText ()}", "category": "Haushaltshilfe", "date": "{date}"}}"""
    call deps "POST" "/bot/transactions/preview" bearer body

/// Vorschau mit Payee und Buchungsdatum; liefert die `preview_id`.
let private previewFor (deps: BotDeps) (payee: string) (date: string) : Guid =
    let body =
        $"""{{"amount": 5, "direction": "outflow", "payee": "{payee}", "category": "Haushaltshilfe", "date": "{date}"}}"""
    match call deps "POST" "/bot/transactions/preview" bearer body with
    | 200, Some json -> Guid.Parse(json.GetProperty("preview_id").GetString())
    | status, json -> failtest $"Vorschau sollte 200 liefern, war {status} {json}"

/// 5 Minuten vor dem Ende des Berliner Tags D der Umgebung. Über `berlinDayBoundsUtc`, weil die
/// Testtage über Sommer- und Winterzeit verteilt sind.
let private beforeBerlinMidnight (env: Env) =
    let _, endUtc = Ledger.Bot.Domain.berlinDayBoundsUtc env.Deps.BerlinZone (env.Day.AddHours 10.0)
    endUtc.AddMinutes -5.0

/// 5 Minuten nach dem Ende des Berliner Tags D, in Berlin schon D+1.
let private afterBerlinMidnight (env: Env) =
    let _, endUtc = Ledger.Bot.Domain.berlinDayBoundsUtc env.Deps.BerlinZone (env.Day.AddHours 10.0)
    endUtc.AddMinutes 5.0

let private commit (deps: BotDeps) (id: Guid) = call deps "POST" $"/bot/transactions/{id}/commit" bearer ""

let private entriesFor (payee: string) : Ledger.Domain.Entry list =
    loadEntriesForAccount accountId
    |> Async.RunSynchronously
    |> List.filter (fun e -> e.Payee = Some payee)

let private uniquePayee () = $"Anastasia-{Guid.NewGuid()}"

let private str (json: JsonElement option) (name: string) = json.Value.GetProperty(name).GetString()

/// BBs Kategorie-Zustand mit den genannten deaktivierten Kategorien und Gruppen (ledger-xeza9).
let private layoutOff (categories: YnabCategory list) (groups: Guid list) : Shared.Budgeting.CategoryLayout =
    { Shared.Budgeting.emptyCategoryLayout with
        Deactivated = categories |> List.map guidOf |> Set.ofList
        DeactivatedGroups = Set.ofList groups }

/// Rumpf einer Vorschau über 5 Euro mit frei gewählter Kategorie.
let private withCategory (env: Env) (category: string) =
    $"""{{"amount": 5, "direction": "outflow", "payee": "{uniquePayeeText ()}", "category": "{category}", "date": "{env.DateText 0}"}}"""

[<Tests>]
let botApiTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            body ())

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    // Dazu: die Tagesgrenze zählt alle Bob-Buchungen eines Tages.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Bot-Schnittstelle (Routen)" [

        // ledger-b3q6w (ADR 0111 Punkt 6): Bob las seine Kategorien aus YNAB, ohne YNAB scheiterten Liste, Vorschau und
        // Commit. Jetzt liest er BBs Kategorienliste je Anfrage.
        // ledger-c9j4q (ADR 0112 Punkt 7): ohne YNAB-Ziel pushte der Commit trotzdem, scheiterte mit 401 und schrieb
        // `EntryPushToYnabFailed`; Bob las „YNAB-Token ungültig (HTTP 401)“. Jetzt bucht er nur ins Kassenbuch. Push und
        // Spiegel-Auslöser werfen in dieser Umgebung: ein Aufruf ergäbe 500 statt 200.
        testCase "ohne YNAB-Ziel liefern Liste und Vorschau BBs Kategorien, der Commit bucht ohne Push und meldet pushed_to_ynab false ohne push_error" <| fun () ->
            // ynab-sync-t62zr: mit Token, Budget und dem Schalter „ohne YNAB“ dasselbe.
            for label, newEnv in
                [ "ohne Token und Budget", (fun () -> Env(ynabTarget = false))
                  "Token und Budget nur Leerzeichen", (fun () -> Env(ynabTarget = false, blankYnabSettings = true))
                  "Token und Budget gesetzt, ohne YNAB", (fun () -> Env(withoutYnab = true)) ] do
                let env : Env = newEnv ()
                let status, json = call env.Deps "GET" "/bot/categories" bearer ""
                Expect.equal status 200 $"{label}: Liste"
                let names =
                    json.Value.GetProperty("categories").EnumerateArray()
                    |> Seq.map (fun i -> i.GetProperty("name").GetString(), i.GetProperty("group").GetString())
                    |> Seq.toList
                Expect.equal names [ "Haushaltshilfe", "Haushalt"; "Wäsche", "Haushalt"; "Wäsche", "Kleidung" ] $"{label}: Kategorien der Liste"
                let payee = uniquePayee ()
                let id = preview env.Deps payee "5" "outflow"
                let commitStatus, committed = commit env.Deps id
                Expect.equal commitStatus 200 $"{label}: gebucht"
                Expect.equal (str committed "status") "booked" $"{label}: Status"
                Expect.isFalse (committed.Value.GetProperty("pushed_to_ynab").GetBoolean()) $"{label}: nicht in YNAB"
                Expect.equal (committed.Value.GetProperty("push_error").ValueKind) JsonValueKind.Null $"{label}: kein push_error"
                let entry = entriesFor payee |> List.exactlyOne
                let (EntryId bookedId) = entry.Id
                Expect.equal (str committed "entry_id") (bookedId.ToString()) $"{label}: entry_id der Buchung"
                let recorded = loadEventsForEntry entry.Id |> Async.RunSynchronously
                Expect.equal (recorded |> List.map (fun r -> r.EventType, r.Event.Actor)) [ "CashExpenseAdded", Bob ] $"{label}: nur CashExpenseAdded mit Actor Bob"
                Expect.equal env.Pushes 0 $"{label}: kein Push"
                Expect.equal env.Mirrors 0 $"{label}: kein Spiegel"
                // Liste 1, Vorschau 1, Commit 2 (vor dem Start und unter der Sperre): je Anfrage gelesen, kein Cache.
                Expect.equal env.CategoryLoads 4 $"{label}: BBs Liste je Anfrage gelesen"
                // Derselbe Commit noch einmal: dieselbe Antwort, keine zweite Buchung.
                let againStatus, again = commit env.Deps id
                Expect.equal againStatus 200 $"{label}: Wiederholung 200"
                Expect.equal (again.Value.GetRawText()) (committed.Value.GetRawText()) $"{label}: dieselbe Antwort"
                Expect.equal (entriesFor payee).Length 1 $"{label}: keine zweite Buchung"
                Expect.equal env.Pushes 0 $"{label}: auch bei der Wiederholung kein Push"

        // ledger-c9j4q: Steht die Buchung ohne YNAB-Ziel schon im Kassenbuch (Ausnahme nach dem Schreiben), meldete die
        // Wiederholung `unknownPushStateText`, obwohl ohne Ziel nichts offen ist.
        testCase "ohne YNAB-Ziel und Ausnahme nach dem Buchen: der erneute Commit meldet dieselbe Buchung mit pushed_to_ynab false ohne push_error" <| fun () ->
            let env = Env(ynabTarget = false, addCashExpense = failingOnce AfterWrite)
            let payee = uniquePayee ()
            let id = preview env.Deps payee "8" "outflow"
            Expect.equal (fst (commit env.Deps id)) 500 "erster Aufruf scheitert nach dem Schreiben"
            let entry = entriesFor payee |> List.exactlyOne
            let status, json = commit env.Deps id
            Expect.equal status 200 "Wiederholung 200"
            let (EntryId bookedId) = entry.Id
            Expect.equal (str json "entry_id") (bookedId.ToString()) "dieselbe entry_id"
            Expect.isFalse (json.Value.GetProperty("pushed_to_ynab").GetBoolean()) "nicht in YNAB"
            Expect.equal (json.Value.GetProperty("push_error").ValueKind) JsonValueKind.Null "kein push_error, nicht der unbekannte Stand"
            Expect.equal (entriesFor payee).Length 1 "keine zweite Buchung"
            Expect.equal env.Pushes 0 "kein YNAB-Aufruf"
            Expect.equal env.Mirrors 0 "kein Spiegel"

        // ledger-c9j4q: eine ohne YNAB-Ziel gebuchte Buchung zählt in Tagessumme und Tageszahl wie jede andere (ADR 0068).
        testCase "ohne YNAB-Ziel gilt die Tagesgrenze: nach 500 Euro lehnen Vorschau und Commit mit 422 ab, ohne Buchung" <| fun () ->
            let env = Env(ynabTarget = false)
            let latePayee = uniquePayee ()
            let late = preview env.Deps latePayee "1" "outflow"
            Expect.equal (fst (commit env.Deps (preview env.Deps (uniquePayee ()) "500" "outflow"))) 200 "500 Euro ohne Ziel gebucht"
            let previewStatus, previewJson = previewOn env.Deps (env.DateText 0) "1" "outflow"
            Expect.equal previewStatus 422 "Vorschau über der Tagessumme"
            Expect.equal (str previewJson "error") "daily_limit_reached" "Code der Vorschau"
            let status, json = commit env.Deps late
            Expect.equal status 422 "Commit über der Tagessumme"
            Expect.equal (str json "error") "daily_limit_reached" "Code des Commits"
            Expect.isEmpty (entriesFor latePayee) "keine Buchung"
            Expect.equal env.Pushes 0 "kein Push"

        testCase "ohne YNAB-Ziel gilt die Tagesgrenze: nach 10 Commits lehnen die 11. Vorschau und der 11. Commit mit 422 ab" <| fun () ->
            let env = Env(ynabTarget = false)
            let pending = [ for _ in 1..11 -> preview env.Deps (uniquePayee ()) "1" "outflow" ]
            for id in pending |> List.take 10 do
                Expect.equal (fst (commit env.Deps id)) 200 "ohne Ziel gebucht"
            let status, json = commit env.Deps (List.last pending)
            Expect.equal status 422 "11. Commit abgelehnt"
            Expect.equal (str json "error") "daily_limit_reached" "Code"
            let previewStatus, previewJson = previewOn env.Deps (env.DateText 0) "1" "outflow"
            Expect.equal previewStatus 422 "11. Vorschau abgelehnt"
            Expect.equal (str previewJson "error") "daily_limit_reached" "Code der Vorschau"
            Expect.equal env.Pushes 0 "kein Push"

        // ledger-b3q6w: Ist BBs Kategorienliste nicht lesbar, sperren Liste, Vorschau und Commit wie beim Kategorie-Zustand
        // (503), statt wie früher bei YNAB 502 `ynab_unavailable` mit dem Grund im Rumpf.
        testCase "BBs Kategorienliste nicht lesbar: Liste, Vorschau und Commit antworten 503 ohne Text der Ausnahme, derselbe Commit bucht danach" <| fun () ->
            let env = Env()
            let payee = uniquePayee ()
            let id = preview env.Deps payee "5" "outflow"
            let secret = $"geheim-{Guid.NewGuid():N}"
            let throwing = Server.Budgeting.CategoryList.loadWith (fun () -> raise (InvalidOperationException secret))
            let expect503 label (status, json: JsonElement option) =
                Expect.equal status 503 $"{label}: gesperrt"
                Expect.equal (str json "error") "category_state_unavailable" $"{label}: Code"
                Expect.equal (str json "message") "BBs Kategorie-Zustand ist nicht lesbar, Bob kann gerade nicht buchen" $"{label}: Satz"
                Expect.isFalse (json.Value.GetRawText().Contains secret) $"{label}: kein Text der Ausnahme"
            for label, unreadable in [ "Lader wirft", throwing; "Lader meldet Fehler", async.Return (Error secret) ] do
                let deps = { env.Deps with LoadCategoryList = fun () -> unreadable }
                let before = deps.Store.Count
                let (), log =
                    serverLogOf (fun () ->
                        expect503 $"{label}, Liste" (call deps "GET" "/bot/categories" bearer "")
                        expect503 $"{label}, Vorschau" (call deps "POST" "/bot/transactions/preview" bearer (bodyOf deps (uniquePayee ()) "5" "outflow"))
                        expect503 $"{label}, Commit" (commit deps id))
                Expect.stringContains log "nicht lesbar" $"{label}: Grund im Log"
                Expect.equal deps.Store.Count before $"{label}: keine neue Vorschau"
                Expect.isFalse (deps.Store.HasCommitStarted id) $"{label}: kein Commit begonnen"
            Expect.isEmpty (entriesFor payee) "keine Buchung"
            Expect.equal env.Pushes 0 "kein Push"
            Expect.equal (fst (commit env.Deps id)) 200 "wieder lesbar: derselbe Commit bucht"
            Expect.equal (entriesFor payee |> List.length) 1 "eine Buchung"

        // ledger-b3q6w: Kurz nach der Einrichtung, vor dem ersten Spiegel-Lauf, ist BBs Liste leer.
        testCase "leere Kategorienliste: die Liste ist 200 und leer, die Vorschau 422 category_not_found" <| fun () ->
            let env = Env()
            env.List <- Ok ({ Groups = []; Ungrouped = [] } : CategoryList.CategoryList)
            let status, json = call env.Deps "GET" "/bot/categories" bearer ""
            Expect.equal status 200 "200"
            Expect.equal (json.Value.GetProperty("categories").GetArrayLength()) 0 "leer"
            let previewStatus, previewJson = call env.Deps "POST" "/bot/transactions/preview" bearer (withCategory env "Haushaltshilfe")
            Expect.equal previewStatus 422 "Vorschau"
            Expect.equal (str previewJson "error") "category_not_found" "Code"

        testCase "die 11. Anfrage innerhalb einer Minute bekommt 429 rate_limited mit Retry-After, danach geht es wieder" <| fun () ->
            let env = Env(rateLimit = 10)
            for i in 1..10 do
                Expect.equal (fst (call env.Deps "GET" "/bot/categories" bearer "")) 200 $"Anfrage {i}"
            let status, json = call env.Deps "GET" "/bot/categories" bearer ""
            Expect.equal status 429 "11. Anfrage"
            Expect.equal (str json "error") "rate_limited" "Code"
            let ctx = DefaultHttpContext()
            ctx.Request.Path <- PathString "/bot/categories"
            ctx.Response.Body <- new MemoryStream()
            let next : Giraffe.Core.HttpFunc = fun c -> Task.FromResult(Some c)
            (handler env.Deps next ctx).GetAwaiter().GetResult() |> ignore
            Expect.equal (int (string ctx.Response.Headers["Retry-After"])) 60 "Retry-After in Sekunden"
            env.Now <- env.Now.AddSeconds 61.0
            Expect.equal (fst (call env.Deps "GET" "/bot/categories" bearer "")) 200 "nach der Minute"

        testCase "Retry-After nennt die Sekunden bis zur nächsten freien Anfrage" <| fun () ->
            let limiter = BotRateLimiter(1, TimeSpan.FromMinutes 1.0)
            let t0 = DateTime(2026, 10, 28, 10, 0, 0, DateTimeKind.Utc)
            Expect.isNone (limiter.TryAcquire t0) "erste erlaubt"
            Expect.equal (limiter.TryAcquire(t0.AddSeconds 20.0)) (Some 40) "40 Sekunden"
            Expect.isNone (limiter.TryAcquire(t0.AddSeconds 60.0)) "nach 60 Sekunden frei"

        testCase "falsche Tokens zählen mit: nach 10 Fehlversuchen gibt es 429 auch mit richtigem Token" <| fun () ->
            let env = Env(rateLimit = 10)
            for _ in 1..10 do
                Expect.equal (fst (call env.Deps "GET" "/bot/categories" (Some "Bearer falsch") "")) 401 "Fehlversuch"
            Expect.equal (fst (call env.Deps "GET" "/bot/categories" bearer "")) 429 "gedrosselt trotz richtigem Token"

        testCase "parallele Anfragen überschreiten die Grenze nicht" <| fun () ->
            let limiter = BotRateLimiter(10, TimeSpan.FromMinutes 1.0)
            let t0 = DateTime(2026, 10, 28, 10, 0, 0, DateTimeKind.Utc)
            let allowed =
                [| for _ in 1..200 -> Task.Run(fun () -> (limiter.TryAcquire t0).IsNone) |]
                |> Array.map (fun t -> t.Result)
                |> Array.filter id
                |> Array.length
            Expect.equal allowed 10 "genau 10 durch"

        testCase "ohne Bearer-Token antworten alle /bot/-Routen mit 401" <| fun () ->
            let env = Env()
            for meth, path in [ "POST", "/bot/transactions/preview"; "POST", $"/bot/transactions/{Guid.NewGuid()}/commit"; "GET", "/bot/categories"; "GET", "/bot/irgendwas" ] do
                let status, json = call env.Deps meth path None ""
                Expect.equal status 401 $"{meth} {path} ohne Header"
                Expect.equal (str json "error") "unauthorized" "JSON-Fehler"
                Expect.equal (fst (call env.Deps meth path (Some "Bearer falsch") "")) 401 $"{meth} {path} falsches Token"
                Expect.equal (fst (call env.Deps meth path (Some token) "")) 401 "ohne Bearer-Präfix"

        // ledger-mj3a9 (ADR 0068, Nachtrag 2026-11-10): ein gesetzter, aber ungültiger
        // BOT_MAX_AMOUNT_EUR sperrt Bob, statt ihm die Vorgabe 500 Euro zu geben.
        testCase "gesperrter Deckel: Vorschau wird mit Grund abgelehnt, ohne YNAB-Aufruf und ohne gespeicherte Vorschau" <| fun () ->
            let env = Env()
            let deps = { env.Deps with MaxAmountEur = fun () -> Server.ServerConfig.Invalid "50,00" }
            let payee = uniquePayee ()
            let status, json = call deps "POST" "/bot/transactions/preview" bearer (bodyOf deps payee "5" "outflow")
            Expect.equal status 503 "gesperrt"
            Expect.equal (str json "error") "bot_blocked" "Code"
            Expect.equal (str json "message") "Bot gesperrt: BOT_MAX_AMOUNT_EUR ist ungültig" "Grund"
            Expect.isFalse (json.Value.GetRawText().Contains "50,00") "kein Rohwert in der Antwort"
            Expect.equal env.CategoryLoads 0 "keine Kategorien von YNAB geladen"
            Expect.equal deps.Store.Count 0 "keine Vorschau gespeichert"
            Expect.equal env.Pushes 0 "nichts an YNAB"
            Expect.isEmpty (entriesFor payee) "nichts im Kassenbuch"

        testCase "gesperrter Deckel: Commit einer offenen Vorschau wird mit Grund abgelehnt, ohne Push und ohne Ereignis" <| fun () ->
            let env = Env()
            let payee = uniquePayee ()
            let id = preview env.Deps payee "5" "outflow"
            let blocked = { env.Deps with MaxAmountEur = fun () -> Server.ServerConfig.Invalid "abc" }
            let status, json = commit blocked id
            Expect.equal status 503 "gesperrt"
            Expect.equal (str json "message") "Bot gesperrt: BOT_MAX_AMOUNT_EUR ist ungültig" "Grund"
            Expect.isFalse (json.Value.GetRawText().Contains "abc") "kein Rohwert in der Antwort"
            Expect.isFalse (blocked.Store.HasCommitStarted id) "kein Commit gestartet"
            Expect.equal env.Pushes 0 "nichts an YNAB"
            Expect.isEmpty (entriesFor payee) "kein Ereignis im Kassenbuch"

        testCase "gesperrter Deckel: ohne gültiges Token bleibt es bei 401, mit Token sperrt jede Route" <| fun () ->
            let env = Env()
            let blocked = { env.Deps with MaxAmountEur = fun () -> Server.ServerConfig.Invalid "0" }
            for meth, path in [ "POST", "/bot/transactions/preview"; "POST", $"/bot/transactions/{Guid.NewGuid()}/commit"; "GET", "/bot/categories" ] do
                Expect.equal (fst (call blocked meth path None "")) 401 $"{meth} {path} ohne Header"
                Expect.equal (fst (call blocked meth path (Some "Bearer falsch") "")) 401 $"{meth} {path} falsches Token"
                Expect.equal (fst (call blocked meth path bearer "")) 503 $"{meth} {path} mit Token gesperrt"
            Expect.equal env.CategoryLoads 0 "keine Kategorien von YNAB geladen"

        // infrastructure-vp308: `FixedTimeEquals` auf Bytes ungleicher Länge kehrt sofort zurück und verriet die
        // Länge über die Antwortzeit; jetzt werden beide Seiten vorher mit SHA-256 gehasht. Die Zeit misst
        // kein Test, hier stehen die Fälle, die abgelehnt bleiben müssen.
        testCase "falsche Tokens gleicher, kürzerer und längerer Länge werden abgelehnt, das richtige nicht" <| fun () ->
            let env = Env()
            for given in [ "test-token-124"; "test"; token + "4"; token.ToUpperInvariant() ] do
                Expect.equal (fst (call env.Deps "GET" "/bot/categories" (Some $"Bearer {given}") "")) 401 $"'{given}'"
            Expect.equal (fst (call env.Deps "GET" "/bot/categories" bearer "")) 200 "richtiges Token"

        testCase "ist kein Token konfiguriert, sind die Routen abgeschaltet (401), auch mit beliebigem Header" <| fun () ->
            let env = Env(token' = None)
            Expect.equal (fst (call env.Deps "GET" "/bot/categories" bearer "")) 401 "abgeschaltet"
            Expect.equal (fst (call env.Deps "GET" "/bot/categories" (Some "Bearer ") "")) 401 "leeres Token"

        testCase "unbekannte Pfade unter /bot/ antworten 404 als JSON, Pfade außerhalb gehen weiter" <| fun () ->
            let env = Env()
            let status, json = call env.Deps "GET" "/bot/gibt-es-nicht" bearer ""
            Expect.equal status 404 "404"
            Expect.equal (str json "error") "not_found" "JSON statt index.html"
            Expect.equal (fst (call env.Deps "GET" "/bot/transactions" bearer "")) 404 "keine Lese-Route für Buchungen"
            Expect.equal (fst (call env.Deps "GET" "/bot/balances" bearer "")) 404 "keine Lese-Route für Salden"
            Expect.equal (fst (call env.Deps "GET" "/bot/transactions/preview" bearer "")) 404 "falsche Methode"
            Expect.equal (fst (call env.Deps "GET" "/api/irgendwas" None "")) -1 "kein /bot/-Pfad: weitergereicht"
            Expect.equal (fst (call env.Deps "GET" "/botanik" None "")) -1 "/botanik ist kein /bot/-Pfad"

        testCase "im choose vor Fable.Remoting erreichen /api/-Anfragen den nächsten Handler" <| fun () ->
            // Verhindert die Wiederkehr des Ausfalls vom 2026-10-29: der Bot-Handler rief für
            // fremde Pfade `next ctx` auf. Im `choose` von Api.webApp beendete das die Anfrage,
            // jeder API-Aufruf bekam 200 mit leerem Rumpf, der Client scheiterte an JSON.parse.
            let env = Env()
            let app = Giraffe.Core.choose [ handler env.Deps; Giraffe.Core.setStatusCode 299 ]
            for meth, path in [ "GET", "/api/SettingsApi/getSettings"; "POST", "/api/LedgerApi/getLedgerAccounts"; "GET", "/botanik" ] do
                let ctx = DefaultHttpContext()
                ctx.Request.Method <- meth
                ctx.Request.Path <- PathString path
                let finish : Giraffe.Core.HttpFunc = fun c -> Task.FromResult(Some c)
                let result = (app finish ctx).GetAwaiter().GetResult()
                Expect.isSome result $"{meth} {path} beantwortet"
                Expect.equal ctx.Response.StatusCode 299 $"{meth} {path} landet beim Handler nach dem Bot-Handler"

        testCase "Bot-Pfade ohne Groß-/Kleinschreibung und mit kodiertem Schrägstrich landen im Handler (401 ohne Token)" <| fun () ->
            let env = Env()
            for path in [ "/bot"; "/BOT"; "/Bot/categories"; "/bot%2fcategories"; "/BOT%2Fcategories" ] do
                let status, json = call env.Deps "GET" path None ""
                Expect.equal status 401 $"{path} ohne Token"
                Expect.equal (str json "error") "unauthorized" $"{path} als JSON"

        testCase "Mit Token: andere Schreibweisen und kodierte Pfade antworten 404 JSON, nur /bot/categories liefert Kategorien" <| fun () ->
            let env = Env()
            for path in [ "/bot"; "/BOT"; "/Bot/categories"; "/bot%2fcategories"; "/BOT%2Fcategories" ] do
                let status, json = call env.Deps "GET" path bearer ""
                Expect.equal status 404 $"{path} mit Token"
                Expect.equal (str json "error") "not_found" $"{path} als JSON"
            Expect.equal (fst (call env.Deps "GET" "/bot/categories" bearer "")) 200 "kleingeschriebene Route bleibt"
            Expect.equal (fst (call env.Deps "GET" "/botanik" None "")) -1 "/botanik weiter"
            Expect.equal (fst (call env.Deps "GET" "/api/bot" None "")) -1 "/api/... weiter"

        testCase "GET /bot/categories liefert Name, Gruppe, Id ohne interne und versteckte Kategorien" <| fun () ->
            let env = Env()
            let status, json = call env.Deps "GET" "/bot/categories" bearer ""
            Expect.equal status 200 "200"
            let items = json.Value.GetProperty("categories").EnumerateArray() |> Seq.toList
            Expect.equal items.Length 3 "drei wählbare"
            Expect.isTrue (items |> List.exists (fun i -> i.GetProperty("name").GetString() = "Haushaltshilfe" && i.GetProperty("group").GetString() = "Haushalt" && i.GetProperty("id").GetString() <> "")) "Felder"

        testCase "Vorschau löst auf, schreibt weder ins Kassenbuch noch nach YNAB" <| fun () ->
            let env = Env()
            let payee = uniquePayee ()
            let status, json = call env.Deps "POST" "/bot/transactions/preview" bearer (bodyOf env.Deps payee "50" "outflow")
            Expect.equal status 200 "200"
            Expect.equal (str json "payee") payee "Payee"
            Expect.equal (str json "account") "Bar" "Konto"
            Expect.equal (json.Value.GetProperty("amount").GetDecimal()) 50m "50 Euro"
            Expect.equal (str json "direction") "outflow" "Richtung"
            Expect.equal (json.Value.GetProperty("category").GetProperty("name").GetString()) "Haushaltshilfe" "Kategorie"
            Expect.equal (json.Value.GetProperty("category").GetProperty("group").GetString()) "Haushalt" "Gruppe"
            Expect.equal (str json "date") (env.DateText 0) "Datum"
            Expect.equal (str json "memo") "Test" "Memo"
            Expect.equal (str json "expires_at") $"{env.DateText 0}T10:15:00Z" "15 Minuten"
            Expect.isEmpty (entriesFor payee) "nichts im Kassenbuch"
            Expect.equal env.Pushes 0 "nichts an YNAB"

        testCase "Betrag über der Obergrenze, 0 und negativ werden mit 422 abgelehnt, 500 Euro geht" <| fun () ->
            let env = Env()
            Expect.equal (fst (call env.Deps "POST" "/bot/transactions/preview" bearer (bodyOf env.Deps "x" "500.01" "outflow"))) 422 "500,01 Euro"
            Expect.equal (fst (call env.Deps "POST" "/bot/transactions/preview" bearer (bodyOf env.Deps "x" "0" "outflow"))) 422 "0 Euro"
            Expect.equal (fst (call env.Deps "POST" "/bot/transactions/preview" bearer (bodyOf env.Deps "x" "-20" "outflow"))) 422 "-20 Euro (-20000 Milliunits)"
            Expect.equal (fst (call env.Deps "POST" "/bot/transactions/preview" bearer (bodyOf env.Deps "x" "500" "outflow"))) 200 "500 Euro"

        // Sicherheitsgrenze (ADR 0068 Punkt 1): eine abgesenkte Obergrenze muss bis zur Vorschau
        // durchgreifen, nicht nur im Startlog stehen.
        testCase "abgesenkte Obergrenze 100 Euro: 100,01 Euro wird mit 422 abgelehnt, 100 Euro geht" <| fun () ->
            let env = Env()
            let deps = { env.Deps with MaxAmountEur = fun () -> Server.ServerConfig.Lowered 100m }
            Expect.equal (fst (call deps "POST" "/bot/transactions/preview" bearer (bodyOf deps "x" "100.01" "outflow"))) 422 "100,01 Euro"
            Expect.equal (fst (call deps "POST" "/bot/transactions/preview" bearer (bodyOf deps "x" "100" "outflow"))) 200 "100 Euro"

        testCase "ungültige Eingaben ergeben 400 mit Feldnamen" <| fun () ->
            let env = Env()
            let status, json = call env.Deps "POST" "/bot/transactions/preview" bearer """{"amount": 5, "direction": "quer", "payee": "x", "category": "c", "date": "kein-datum"}"""
            Expect.equal status 400 "400"
            let fields = json.Value.GetProperty("fields").EnumerateArray() |> Seq.map (fun f -> f.GetProperty("field").GetString()) |> Seq.sort |> Seq.toList
            Expect.equal fields [ "date"; "direction" ] "Feldnamen"
            Expect.equal (fst (call env.Deps "POST" "/bot/transactions/preview" bearer $"""{{"amount":5,"direction":"outflow","payee":"x","category":"c","date":"{env.DateText 0}","account":"Giro"}}""")) 400 "Konto-Feld abgelehnt"

        testCase "Kategorie: mehrere und keine Treffer ergeben 422 mit Kandidaten, interne Kategorie nicht wählbar" <| fun () ->
            let env = Env()
            let withCategory c = $"""{{"amount": 5, "direction": "outflow", "payee": "x", "category": "{c}", "date": "{env.DateText 0}"}}"""
            let status, json = call env.Deps "POST" "/bot/transactions/preview" bearer (withCategory "wäsche")
            Expect.equal status 422 "mehrdeutig"
            Expect.equal (str json "error") "category_ambiguous" "Code"
            Expect.equal (json.Value.GetProperty("candidates").GetArrayLength()) 2 "zwei Kandidaten"
            let status2, json2 = call env.Deps "POST" "/bot/transactions/preview" bearer (withCategory "Unbekannt")
            Expect.equal status2 422 "kein Treffer"
            Expect.equal (str json2 "error") "category_not_found" "Code"
            Expect.equal (fst (call env.Deps "POST" "/bot/transactions/preview" bearer (withCategory "Inflow: Ready to Assign"))) 422 "intern"
            Expect.equal (fst (call env.Deps "POST" "/bot/transactions/preview" bearer (withCategory "Altlast"))) 422 "versteckt"

        testCase "ohne eingerichtetes Quick-Add-Konto antwortet die Vorschau mit 422 und Grund" <| fun () ->
            let env = Env(target = Error "Kein Quick-Add-Konto eingerichtet")
            let status, json = call env.Deps "POST" "/bot/transactions/preview" bearer (bodyOf env.Deps "x" "5" "outflow")
            Expect.equal status 422 "422"
            Expect.equal (str json "message") "Kein Quick-Add-Konto eingerichtet" "Grund"

        testCase "Commit einer unbekannten Vorschau ergibt 404, einer abgelaufenen 410" <| fun () ->
            let env = Env()
            Expect.equal (fst (commit env.Deps (Guid.NewGuid()))) 404 "unbekannt"
            Expect.equal (fst (call env.Deps "POST" "/bot/transactions/keine-guid/commit" bearer "")) 404 "keine Guid"
            let payee = uniquePayee ()
            let id = preview env.Deps payee "5" "outflow"
            env.Now <- env.Now.AddMinutes 15.0
            Expect.equal (fst (commit env.Deps id)) 410 "genau 15 Minuten: abgelaufen"
            Expect.isEmpty (entriesFor payee) "nichts gebucht"
            Expect.equal env.Pushes 0 "nichts gepusht"

        testCase "Commit bucht die Vorschau mit Actor Bob, 50 Euro Ausgabe sind -50000 Milliunits" <| fun () ->
            let env = Env()
            let payee = uniquePayee ()
            let id = preview env.Deps payee "50" "outflow"
            let status, json = commit env.Deps id
            Expect.equal status 200 "200"
            Expect.equal (str json "status") "booked" "gebucht"
            Expect.isTrue (json.Value.GetProperty("pushed_to_ynab").GetBoolean()) "gepusht"
            let entry = entriesFor payee |> List.exactlyOne
            Expect.equal entry.Amount { Amount = -50m; Currency = "EUR" } "-50,00 EUR"
            Expect.equal (entry.Category |> Option.map (fun c -> c.CategoryName)) (Some "Haushaltshilfe") "Kategorie"
            Expect.equal entry.Memo (Some "Test") "Memo"
            Expect.isTrue entry.LinkedToYnab "verknüpft"
            let recorded = loadEventsForEntry entry.Id |> Async.RunSynchronously
            Expect.equal (recorded |> List.map (fun r -> r.EventType)) [ "CashExpenseAdded"; "EntryLinkedToYnab" ] "Ereignisse"
            Expect.equal (recorded |> List.map (fun r -> r.Event.Actor)) [ Bob; Bob ] "Herkunft Bob nach dem Laden aus der Datenbank"
            Expect.equal (Ledger.QueryHandlers.ReadModel.originOf recorded.Head.Event.Actor) AddedByBob "Herkunft sichtbar"
            Expect.equal env.Pushes 1 "ein Push"

        testCase "eine Einnahme (inflow) wird positiv gebucht: 25 Euro sind +25000 Milliunits" <| fun () ->
            let env = Env()
            let payee = uniquePayee ()
            commit env.Deps (preview env.Deps payee "25" "inflow") |> ignore
            Expect.equal (entriesFor payee |> List.exactlyOne).Amount { Amount = 25m; Currency = "EUR" } "+25,00 EUR"

        testCase "Commit ist idempotent: zweimal dieselbe preview_id bucht einmal und liefert dasselbe Ergebnis" <| fun () ->
            let env = Env()
            let payee = uniquePayee ()
            let id = preview env.Deps payee "12.34" "outflow"
            let _, first = commit env.Deps id
            let status, second = commit env.Deps id
            Expect.equal status 200 "zweiter Aufruf 200"
            Expect.equal (str second "entry_id") (str first "entry_id") "dieselbe Buchung"
            Expect.equal (entriesFor payee).Length 1 "genau eine Buchung"
            Expect.equal env.Pushes 1 "genau ein Push"
            // Auch nach Ablauf der Gültigkeit liefert ein Wiederholungsaufruf das erste Ergebnis.
            env.Now <- env.Now.AddHours 2.0
            let status3, third = commit env.Deps id
            Expect.equal status3 200 "nach Ablauf weiter 200"
            Expect.equal (str third "entry_id") (str first "entry_id") "dasselbe Ergebnis"

        testCase "zehn gleichzeitige Commits derselben Vorschau buchen nur einmal" <| fun () ->
            let env = Env(delayMs = 150)
            let payee = uniquePayee ()
            let id = preview env.Deps payee "7" "outflow"
            let results =
                [ for _ in 1..10 -> Task.Run(fun () -> commit env.Deps id) ]
                |> List.map (fun t -> t.GetAwaiter().GetResult())
            Expect.isTrue (results |> List.forall (fun (s, _) -> s = 200)) "alle 200"
            Expect.equal (results |> List.map (fun (_, j) -> str j "entry_id") |> List.distinct |> List.length) 1 "dieselbe entry_id"
            Expect.equal (entriesFor payee).Length 1 "genau eine Buchung"
            Expect.equal env.Pushes 1 "genau ein Push"

        testCase "Push-Fehlschlag: Buchung steht, EntryPushToYnabFailed mit Actor Bob, die Antwort meldet ihn mit der entry_id der Buchung" <| fun () ->
            let env = Env(pushResult = async.Return (Error (YnabError.NetworkError "Timeout")))
            let payee = uniquePayee ()
            let id = preview env.Deps payee "9" "outflow"
            let status, json = commit env.Deps id
            Expect.equal status 200 "Buchung steht"
            Expect.isFalse (json.Value.GetProperty("pushed_to_ynab").GetBoolean()) "nicht in YNAB"
            Expect.stringContains (str json "push_error") "Netzwerk" "Grund"
            let entry = entriesFor payee |> List.exactlyOne
            // ledger-z71ka: vorher kam `entry_id: null`, Bob hielt die Buchung für nicht gebucht
            // und legte eine neue Vorschau an (Doppelbuchung).
            let (EntryId bookedId) = entry.Id
            Expect.equal (str json "entry_id") (bookedId.ToString()) "entry_id der gespeicherten Buchung"
            Expect.isSome entry.PushToYnabFailure "Fehlschlag im Zustand"
            let recorded = loadEventsForEntry entry.Id |> Async.RunSynchronously
            Expect.equal (recorded |> List.map (fun r -> r.EventType)) [ "CashExpenseAdded"; "EntryPushToYnabFailed" ] "Ereignisse"
            Expect.equal (recorded |> List.map (fun r -> r.Event.Actor)) [ Bob; Bob ] "Actor Bob"
            let _, again = commit env.Deps id
            Expect.equal (str again "push_error") (str json "push_error") "Wiederholung liefert das erste Ergebnis"
            Expect.equal (str again "entry_id") (str json "entry_id") "Wiederholung nennt dieselbe entry_id"
            Expect.equal (entriesFor payee).Length 1 "keine zweite Buchung"
            Expect.equal env.Pushes 1 "kein zweiter Push"

        // ledger-ay81j: Bob-Buchungen gehen ohne import_id, ein 409 entsteht nicht mehr. Geht die Antwort verloren,
        // meldet der Commit `pushed_to_ynab: false` mit `push_error`, eine Wiederholung des Commits pusht nicht noch
        // einmal, und die Buchung zählt einmal zur Tagessumme. Dass der Spiegel sie danach verknüpft, prüft
        // LedgerCashBookingTests (verlorene Antwort).
        testCase "verlorene Antwort: push_error, eine Buchung, zählt einmal, kein zweiter Push" <| fun () ->
            let env = Env(pushResult = async.Return (Error (YnabError.NetworkError "Zeitüberschreitung")))
            let payee = uniquePayee ()
            let id = preview env.Deps payee "1" "outflow"
            let status, json = commit env.Deps id
            Expect.equal status 200 "Buchung steht"
            Expect.isFalse (json.Value.GetProperty("pushed_to_ynab").GetBoolean()) "nicht als angekommen gemeldet"
            Expect.stringContains (str json "push_error") "Netzwerk" "Grund"
            let _, again = commit env.Deps id
            Expect.equal (str again "entry_id") (str json "entry_id") "derselbe Commit, dieselbe Buchung"
            Expect.equal (entriesFor payee).Length 1 "keine zweite Buchung"
            Expect.equal env.Pushes 1 "kein zweiter Push"
            // Tagesnutzung: die Buchung zählt genau einmal, mit 1 Euro Summe.
            Expect.equal (fst (previewOn env.Deps (todayText env.Deps) "499" "outflow")) 200 "499 Euro passen noch"
            Expect.equal (fst (previewOn env.Deps (todayText env.Deps) "499.01" "outflow")) 422 "die Summe zählt den einen Euro"

        // infrastructure-vp308: bei 400 hängte `createTransactionWithFlag` YNABs Antwortrumpf an den Fehler,
        // Bob bekam ihn als `push_error`, das Kassenbuch als Grund von `EntryPushToYnabFailed`. Der Fake
        // läuft über die echte Abbildung `interpretCreateTransactionResponse`. Der Marker ist erfunden.
        testCase "GIVEN YNAB lehnt die Buchung mit 400 ab WHEN Bob committet THEN ist push_error ein fester Satz ohne Rumpf" <| fun () ->
            let rejected = async { return Server.YnabClient.interpretCreateTransactionResponse 400 "{\"error\":{\"detail\":\"marker-vp308\"}}" }
            let env = Env(pushResult = rejected)
            let payee = uniquePayee ()
            let id = preview env.Deps payee "9" "outflow"
            let status, json = commit env.Deps id
            Expect.equal status 200 "Buchung steht"
            Expect.isFalse (json.Value.GetProperty("pushed_to_ynab").GetBoolean()) "nicht in YNAB"
            Expect.equal (str json "push_error") "YNAB hat abgelehnt: Buchung ungültig (HTTP 400)" "fester Satz"
            let entry = entriesFor payee |> List.exactlyOne
            Expect.equal entry.PushToYnabFailure.Value.Reason "YNAB hat abgelehnt: Buchung ungültig (HTTP 400)" "Grund im Kassenbuch"

        // ---- Ausnahme in Vorschau und Kategorien (ledger-nt03p) ----
        // Bestandsreview ledger 2026-12-05, Gruppe G3: `previewHandler` und `categoriesHandler` fingen keine
        // Ausnahme. In der Produktion hängt `Program.fs` keine Fehlerseite ein, Bob bekam ein leeres 500 statt JSON
        // (ADR 0097: alle Bot-Antworten als JSON).

        testCase "Ausnahme in der Vorschau: 500 als JSON mit preview_failed, ohne Text der Ausnahme, nichts im Vorschau-Speicher" <| fun () ->
            let env = Env()
            let secret = $"geheim-{Guid.NewGuid():N}"
            let deps = { env.Deps with ResolveTarget = fun () -> async { return raise (InvalidOperationException secret) } }
            let (status, contentType, body), log =
                serverLogOf (fun () -> callRaw deps "POST" "/bot/transactions/preview" bearer (bodyOf deps (uniquePayee ()) "5" "outflow"))
            Expect.equal status 500 "Status"
            Expect.stringStarts contentType "application/json" "JSON"
            let json = JsonDocument.Parse(body).RootElement
            Expect.equal (json.GetProperty("error").GetString()) "preview_failed" "Code"
            Expect.equal
                (json.GetProperty("message").GetString())
                "Die Vorschau ist fehlgeschlagen, es wurde nichts gebucht. Eine neue Vorschau ist sicher."
                "Meldung"
            Expect.isFalse (body.Contains secret) "kein Text der Ausnahme im Rumpf"
            Expect.equal deps.Store.Count 0 "keine Vorschau gespeichert"
            Expect.stringContains log "[Bot] Vorschau fehlgeschlagen:" "Log-Zeile"
            Expect.stringContains log secret "die Ausnahme steht im Server-Log"

        testCase "Ausnahme beim Laden der Kategorien: 500 als JSON mit categories_failed, ohne Text der Ausnahme" <| fun () ->
            let env = Env()
            let secret = $"geheim-{Guid.NewGuid():N}"
            let deps = { env.Deps with LoadCategoryList = fun () -> async { return raise (InvalidOperationException secret) } }
            let (status, contentType, body), log = serverLogOf (fun () -> callRaw deps "GET" "/bot/categories" bearer "")
            Expect.equal status 500 "Status"
            Expect.stringStarts contentType "application/json" "JSON"
            let json = JsonDocument.Parse(body).RootElement
            Expect.equal (json.GetProperty("error").GetString()) "categories_failed" "Code"
            Expect.equal
                (json.GetProperty("message").GetString())
                "Die Kategorien ließen sich nicht laden. Ein erneuter Aufruf ist sicher."
                "Meldung"
            Expect.isFalse (body.Contains secret) "kein Text der Ausnahme im Rumpf"
            Expect.stringContains log "[Bot] Kategorien fehlgeschlagen:" "Log-Zeile"
            Expect.stringContains log secret "die Ausnahme steht im Server-Log"

        // ---- Wiederholung nach einer Ausnahme im Commit (ledger-z71ka) ----
        // Vorher blieb der fehlerhafte Commit gespeichert: jede Wiederholung derselben Vorschau
        // bekam 500 ohne Angabe, ob gebucht wurde, und Bob konnte über eine neue Vorschau
        // doppelt buchen.

        testCase "Ausnahme nach dem Buchen: der erneute Commit liefert 200 mit derselben Buchung und bucht nicht doppelt" <| fun () ->
            let env = Env(addCashExpense = failingOnce AfterWrite)
            let payee = uniquePayee ()
            let id = preview env.Deps payee "8" "outflow"
            let status, json = commit env.Deps id
            Expect.equal status 500 "erster Aufruf scheitert"
            Expect.equal (str json "error") "commit_failed" "Code"
            Expect.stringContains (str json "message") "erneuter Commit derselben preview_id ist sicher" "Hinweis auf Wiederholung"
            // Auch nach Ablauf der Vorschau gilt sie als begonnen und verfällt nicht mit 410.
            env.Now <- env.Now.AddHours 2.0
            let againStatus, again = commit env.Deps id
            Expect.equal againStatus 200 "Wiederholung 200"
            Expect.equal (str again "status") "booked" "gebucht"
            let entry = entriesFor payee |> List.exactlyOne
            let (EntryId bookedId) = entry.Id
            Expect.equal (str again "entry_id") (bookedId.ToString()) "entry_id der gespeicherten Buchung"
            Expect.isTrue (again.Value.GetProperty("pushed_to_ynab").GetBoolean()) "Verknüpfung aus dem Stream"
            Expect.equal (again.Value.GetProperty("push_error").ValueKind) JsonValueKind.Null "kein Push-Fehler"
            Expect.equal env.Pushes 1 "kein zweiter Push"

        testCase "Ausnahme nach dem Buchen mit gescheitertem Push: der erneute Commit meldet den Push-Fehler aus dem Stream" <| fun () ->
            let env =
                Env(pushResult = async.Return (Error (YnabError.NetworkError "Timeout")), addCashExpense = failingOnce AfterWrite)
            let payee = uniquePayee ()
            let id = preview env.Deps payee "6" "outflow"
            Expect.equal (fst (commit env.Deps id)) 500 "erster Aufruf scheitert"
            let status, json = commit env.Deps id
            Expect.equal status 200 "Wiederholung 200"
            let entry = entriesFor payee |> List.exactlyOne
            let (EntryId bookedId) = entry.Id
            Expect.equal (str json "entry_id") (bookedId.ToString()) "entry_id der gespeicherten Buchung"
            Expect.isFalse (json.Value.GetProperty("pushed_to_ynab").GetBoolean()) "nicht in YNAB"
            Expect.stringContains (str json "push_error") "Netzwerk" "Grund aus EntryPushToYnabFailed"
            Expect.equal env.Pushes 1 "kein zweiter Push"

        testCase "Ausnahme vor dem Buchen: der erneute Commit bucht genau einmal und liefert 200" <| fun () ->
            let env = Env(addCashExpense = failingOnce BeforeWrite)
            let payee = uniquePayee ()
            let id = preview env.Deps payee "4" "outflow"
            Expect.equal (fst (commit env.Deps id)) 500 "erster Aufruf scheitert"
            Expect.isEmpty (entriesFor payee) "noch nichts gebucht"
            let status, json = commit env.Deps id
            Expect.equal status 200 "Wiederholung 200"
            Expect.equal (str json "status") "booked" "gebucht"
            let entry = entriesFor payee |> List.exactlyOne
            let (EntryId bookedId) = entry.Id
            Expect.equal (str json "entry_id") (bookedId.ToString()) "entry_id der Buchung"
            Expect.equal (loadEventsForEntry entry.Id |> Async.RunSynchronously |> List.map (fun r -> r.Event.Actor)) [ Bob; Bob ] "Actor Bob"
            let _, third = commit env.Deps id
            Expect.equal (str third "entry_id") (str json "entry_id") "danach idempotent"
            Expect.equal (entriesFor payee).Length 1 "genau eine Buchung"
            Expect.equal env.Pushes 1 "ein Push"

        testCase "zehn gleichzeitige Wiederholungen nach einer Ausnahme buchen nur einmal" <| fun () ->
            let env = Env(delayMs = 150, addCashExpense = failingOnce BeforeWrite)
            let payee = uniquePayee ()
            let id = preview env.Deps payee "3" "outflow"
            Expect.equal (fst (commit env.Deps id)) 500 "erster Aufruf scheitert"
            let results =
                [ for _ in 1..10 -> Task.Run(fun () -> commit env.Deps id) ]
                |> List.map (fun t -> t.GetAwaiter().GetResult())
            Expect.isTrue (results |> List.forall (fun (s, _) -> s = 200)) "alle 200"
            Expect.equal (results |> List.map (fun (_, j) -> str j "entry_id") |> List.distinct |> List.length) 1 "dieselbe entry_id"
            Expect.equal (entriesFor payee).Length 1 "genau eine Buchung"
            Expect.equal env.Pushes 1 "genau ein Push"

        testCase "die erneute Buchung nach einer Ausnahme hält die Tagesgrenze ein: inzwischen erreicht ergibt 422 und bucht nicht" <| fun () ->
            let env = Env(addCashExpense = failingOnce BeforeWrite)
            let payee = uniquePayee ()
            let id = preview env.Deps payee "300" "outflow"
            Expect.equal (fst (commit env.Deps id)) 500 "erster Aufruf scheitert"
            Expect.equal (fst (commit env.Deps (preview env.Deps (uniquePayee ()) "300" "outflow"))) 200 "andere Vorschau bucht 300 Euro"
            let status, json = commit env.Deps id
            Expect.equal status 422 "300 plus 300 über 500"
            Expect.equal (str json "error") "daily_limit_reached" "Code"
            Expect.isEmpty (entriesFor payee) "nicht gebucht"
            Expect.equal env.Pushes 1 "nur der Push der anderen Vorschau"

        testCase "die erneute Buchung nach einer Ausnahme nach dem Schreiben meldet die Buchung, auch wenn die Tagesgrenze inzwischen erreicht ist" <| fun () ->
            // Die Buchung von A steht schon im Kassenbuch und zählt zur Tagessumme. Prüfte die
            // Wiederholung erst die Grenze und dann das Kassenbuch, bekäme Bob 422 für eine
            // Buchung, die steht (ledger-z71ka, Review).
            let env = Env(addCashExpense = failingOnce AfterWrite)
            let payee = uniquePayee ()
            let id = preview env.Deps payee "300" "outflow"
            Expect.equal (fst (commit env.Deps id)) 500 "erster Aufruf scheitert nach dem Schreiben"
            Expect.equal (fst (commit env.Deps (preview env.Deps (uniquePayee ()) "200" "outflow"))) 200 "B bucht 200 Euro, Tagessumme 500 Euro"
            let status, json = commit env.Deps id
            Expect.equal status 200 "Wiederholung 200, kein 422"
            Expect.equal (str json "status") "booked" "gebucht"
            let entry = entriesFor payee |> List.exactlyOne
            let (EntryId bookedId) = entry.Id
            Expect.equal (str json "entry_id") (bookedId.ToString()) "entry_id von A"
            Expect.equal env.Pushes 2 "je ein Push für A und B, kein zweiter für A"

        testCase "steht die Buchung ohne Verknüpfung und ohne Push-Fehlschlag da, meldet die Wiederholung den Push-Zustand als unbekannt" <| fun () ->
            // Wirft der Push selbst (oder das Schreiben der Verknüpfung nach einem gelungenen
            // Push), steht nur `CashExpenseAdded` im Stream. Vorher meldete die Wiederholung
            // `pushed_to_ynab: false` mit `push_error: null`, als wäre nichts schiefgegangen
            // (ledger-z71ka, Review).
            let env = Env(pushResult = async { return failwith "Verbindung abgebrochen" })
            let payee = uniquePayee ()
            let id = preview env.Deps payee "2" "outflow"
            Expect.equal (fst (commit env.Deps id)) 500 "erster Aufruf scheitert im Push"
            let entry = entriesFor payee |> List.exactlyOne
            Expect.equal
                (loadEventsForEntry entry.Id |> Async.RunSynchronously |> List.map (fun r -> r.EventType))
                [ "CashExpenseAdded" ]
                "weder Verknüpfung noch Push-Fehlschlag"
            let status, json = commit env.Deps id
            Expect.equal status 200 "Wiederholung 200"
            let (EntryId bookedId) = entry.Id
            Expect.equal (str json "entry_id") (bookedId.ToString()) "entry_id der Buchung"
            Expect.isFalse (json.Value.GetProperty("pushed_to_ynab").GetBoolean()) "nicht als gepusht gemeldet"
            Expect.equal (str json "push_error") unknownPushStateText "Push-Zustand unbekannt"
            Expect.equal env.Pushes 1 "kein zweiter Push"

        testCase "die echte Umgebung bucht über addCashExpense ins Kassenbuch" <| fun () ->
            // Belegt den Live-Port `AddCashExpense` in `liveDeps` (Test-Doktrin Punkt 3): ein
            // Stub dort schriebe keine Ereignisse.
            let live = liveDeps (TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin")
            let entryId = newEntryId ()
            // Eigener Tag, damit die Buchung keine Tagesgrenze eines anderen Tests berührt.
            let day = nextTestDay ()
            let input : Ledger.CommandHandlers.CashExpenseInput = {
                AccountId = accountId
                Date = day
                Amount = { Amount = -1m; Currency = "EUR" }
                Payee = Some (uniquePayee ())
                Memo = None
                Category = None
            }
            let result =
                live.AddCashExpense Bob (day.AddHours 10.0) entryId (Some (fun () -> async.Return (Ok $"ynab-{Guid.NewGuid()}"))) ignore input
                |> Async.RunSynchronously
            Expect.equal result (Ok entryId) "liefert die vorab festgelegte Id"
            Expect.equal
                (loadEventsForEntry entryId |> Async.RunSynchronously |> List.map (fun r -> r.EventType))
                [ "CashExpenseAdded"; "EntryLinkedToYnab" ]
                "unter der vorab festgelegten Id gebucht"

        testCase "die echte Umgebung liest BBs Kategorie-Zustand aus der Datenbank, deaktivierte Kategorie und Gruppe" <| fun () ->
            // Belegt den Live-Port `LoadCategoryLayout` in `liveDeps` (Test-Doktrin Punkt 3, ledger-xeza9): ein Stub
            // mit leerem Layout ließe Bob weiter auf deaktivierte Kategorien buchen.
            Budgeting.Persistence.initializeBudgetingSchema ()
            let categoryId, groupId = Guid.NewGuid(), Guid.NewGuid()
            do
                use conn = global.Persistence.getConnection ()
                Budgeting.Persistence.setCategoryActiveOn conn categoryId false (nextTestDay ())
                Budgeting.Persistence.setCategoryGroupActiveOn conn groupId false (nextTestDay ())
            let live = liveDeps (TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin")
            match live.LoadCategoryLayout () |> Async.RunSynchronously with
            | Ok layout ->
                Expect.isTrue (layout.Deactivated.Contains categoryId) "deaktivierte Kategorie"
                Expect.isTrue (layout.DeactivatedGroups.Contains groupId) "deaktivierte Gruppe"
            | Error reason -> failtest $"lesbar erwartet, war: {reason}"

        testCase "die echte Umgebung liest BBs Kategorienliste aus der Datenbank" <| fun () ->
            // Belegt den Live-Port `LoadCategoryList` in `liveDepsOn` (Test-Doktrin Punkt 3, ledger-b3q6w): ein Stub mit
            // leerer Liste oder der frühere YNAB-Abruf ohne Token ließe die Kategorie fehlen.
            Budgeting.Persistence.initializeBudgetingSchema ()
            let groupId = Guid.NewGuid()
            let fresh = cat $"Bob-Liste-{Guid.NewGuid():N}" "Bob-Gruppe" false
            do
                use conn = global.Persistence.getConnection ()
                CategoryList.createSchemaOn conn
                let group = listedGroup groupId "Bob-Gruppe" [ fresh, CategoryList.Normal ]
                CategoryList.upsertOn conn ([ group.Group ], group.Categories)
            let live = { liveDeps (TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin") with Token = fun () -> Some token }
            let status, json = call live "GET" "/bot/categories" bearer ""
            Expect.equal status 200 "Liste"
            let ids = json.Value.GetProperty("categories").EnumerateArray() |> Seq.map (fun i -> i.GetProperty("id").GetString()) |> Seq.toList
            Expect.contains ids (string (guidOf fresh)) "die Kategorie aus BBs Liste"

        // ---- Tagesgrenze und Datumsfenster (ledger-ssmp3, ADR 0068) ----
        // Jeder Test rechnet relativ zum eigenen Tag D seiner Umgebung (`Env`, `nextTestDay`),
        // kein Test nennt ein festes Datum.

        testCase "Tagesgrenze nach Summe: bei 450 Euro (450000 Milliunits) heute geht 50 Euro, 60 Euro ergibt 422" <| fun () ->
            let env = Env()
            commit env.Deps (preview env.Deps (uniquePayee ()) "450" "outflow") |> ignore
            let status, json = previewOn env.Deps (env.DateText 0) "60" "outflow"
            Expect.equal status 422 "über der Tagessumme"
            Expect.equal (str json "error") "daily_limit_reached" "Code"
            Expect.stringContains (str json "message") "450.00 EUR in 1 Buchungen" "nennt Summe und Anzahl des Tages"
            let status50, _ = previewOn env.Deps (env.DateText 0) "50" "outflow"
            Expect.equal status50 200 "50 Euro passen genau"

        testCase "Tagesgrenze nach Anzahl: nach 10 Commits heute lehnt die 11. Vorschau und der 11. Commit mit 422 ab" <| fun () ->
            let env = Env()
            let pending = [ for _ in 1..11 -> preview env.Deps (uniquePayee ()) "1" "outflow" ]
            for id in pending |> List.take 10 do
                Expect.equal (fst (commit env.Deps id)) 200 "gebucht"
            let status, json = commit env.Deps (List.last pending)
            Expect.equal status 422 "11. Commit abgelehnt"
            Expect.equal (str json "error") "daily_limit_reached" "Code"
            let previewStatus, previewJson = previewOn env.Deps (env.DateText 0) "1" "outflow"
            Expect.equal previewStatus 422 "11. Vorschau abgelehnt"
            Expect.equal (str previewJson "error") "daily_limit_reached" "Code der Vorschau"

        testCase "Einnahmen zählen mit ihrem Betrag ohne Vorzeichen zur Tagessumme" <| fun () ->
            let env = Env()
            commit env.Deps (preview env.Deps (uniquePayee ()) "300" "outflow") |> ignore
            commit env.Deps (preview env.Deps (uniquePayee ()) "150" "inflow") |> ignore
            Expect.equal (fst (previewOn env.Deps (env.DateText 0) "60" "inflow")) 422 "450 plus 60 über 500, auch als Einnahme"
            Expect.equal (fst (previewOn env.Deps (env.DateText 0) "50" "outflow")) 200 "450 plus 50 passt"

        testCase "gestern und andere Herkunft zählen nicht: Quick Add und Bob von gestern lassen 500 Euro heute zu" <| fun () ->
            let env = Env()
            env.SetUtc(-1, 10, 0)
            commit env.Deps (preview env.Deps (uniquePayee ()) "400" "outflow") |> ignore
            env.SetUtc(0, 10, 0)
            let quickAdd : LedgerEvent =
                { EntryId = EntryId (Guid.NewGuid())
                  OccurredAt = env.Now
                  Actor = QuickAdd
                  Body =
                    CashExpenseAdded
                        { AccountId = accountId
                          Date = env.Now
                          Amount = { Amount = -400m; Currency = "EUR" }
                          Payee = Some "Quick"
                          Memo = None
                          Category = None
                          Cleared = Uncleared
                          Approved = false
                          ImportId = None } }
            appendAndApply [ quickAdd ] |> Async.RunSynchronously
            Expect.equal (fst (previewOn env.Deps (env.DateText 0) "500" "outflow")) 200 "weder gestern noch Quick Add zählen"

        testCase "die Grenze kommt aus dem Kassenbuch: ein neuer BotPreviewStore (Neustart) setzt nichts zurück" <| fun () ->
            let before = Env()
            commit before.Deps (preview before.Deps (uniquePayee ()) "450" "outflow") |> ignore
            let after = Env()
            after.Now <- before.Now
            Expect.equal (fst (previewOn after.Deps (before.DateText 0) "60" "outflow")) 422 "Grenze gilt nach Neustart weiter"

        testCase "zwei offene Vorschauen über der Grenze: der erste Commit bucht, der zweite ergibt 422" <| fun () ->
            let env = Env()
            let first = preview env.Deps (uniquePayee ()) "300" "outflow"
            let second = preview env.Deps (uniquePayee ()) "300" "outflow"
            Expect.equal (fst (commit env.Deps first)) 200 "erster bucht"
            let status, json = commit env.Deps second
            Expect.equal status 422 "zweiter abgelehnt"
            Expect.equal (str json "error") "daily_limit_reached" "Code"
            Expect.equal env.Pushes 1 "nur ein Push"

        testCase "gleichzeitige Commits verschiedener Vorschauen buchen höchstens bis zur Grenze" <| fun () ->
            let env = Env(delayMs = 50)
            let ids = [ for _ in 1..6 -> preview env.Deps (uniquePayee ()) "150" "outflow" ]
            let results =
                ids
                |> List.map (fun id -> Task.Run(fun () -> commit env.Deps id))
                |> List.map (fun t -> t.GetAwaiter().GetResult())
            Expect.equal (results |> List.filter (fun (s, _) -> s = 200) |> List.length) 3 "genau drei mal 150 Euro passen"
            Expect.equal (results |> List.filter (fun (s, _) -> s = 422) |> List.length) 3 "der Rest wird abgelehnt"
            Expect.equal env.Pushes 3 "drei Pushes"

        testCase "Wiederholung an der Grenze: derselbe Commit zählt nicht doppelt und liefert das erste Ergebnis" <| fun () ->
            let env = Env()
            let id = preview env.Deps (uniquePayee ()) "500" "outflow"
            let _, first = commit env.Deps id
            let status, second = commit env.Deps id
            Expect.equal status 200 "Wiederholung 200 trotz erreichter Grenze"
            Expect.equal (str second "entry_id") (str first "entry_id") "dasselbe Ergebnis"
            Expect.equal env.Pushes 1 "ein Push"

        // Die Grenzfälle (heute, heute minus 31 Tage, morgen) stehen in BotDomainTests.fs
        // („Bot Datumsfenster“), die Sammlung mit anderen Feldfehlern in BotValidationTests.fs.
        testCase "Datumsfenster: heute minus 32 Tage ergibt 400 mit Feld date" <| fun () ->
            let env = Env()
            let status, json = previewOn env.Deps (env.DateText -32) "1" "outflow"
            Expect.equal status 400 "abgelehnt"
            Expect.equal (json.Value.GetProperty("fields").[0].GetProperty("field").GetString()) "date" "Feld date"

        // ---- Datumsfenster beim Commit (ledger-b7k2q) ----
        // Vorher prüfte nur die Vorschau das Fenster: eine Vorschau um 23:55 Berliner Zeit mit
        // Datum heute minus 31 Tage, committet um 00:05, buchte 32 Tage zurück (ADR 0068 Punkt 3).

        testCase "Commit nach Berliner Mitternacht: Datum D minus 31 Tage ergibt 422 date_not_allowed, ohne Push und ohne Buchung" <| fun () ->
            let env = Env()
            let payee = uniquePayee ()
            env.Now <- beforeBerlinMidnight env
            let id = previewFor env.Deps payee (env.DateText -31)
            env.Now <- afterBerlinMidnight env
            let status, json = commit env.Deps id
            Expect.equal status 422 "abgelehnt"
            Expect.equal (str json "error") "date_not_allowed" "Code"
            Expect.equal (str json "message") "Das Datum darf höchstens 31 Tage zurückliegen" "Satz der Domäne"
            Expect.equal env.Pushes 0 "kein Push"
            Expect.isEmpty (entriesFor payee) "keine Buchung"

        testCase "Commit nach Berliner Mitternacht: Datum D minus 30 Tage bucht mit einem Push" <| fun () ->
            let env = Env()
            let payee = uniquePayee ()
            env.Now <- beforeBerlinMidnight env
            let id = previewFor env.Deps payee (env.DateText -30)
            env.Now <- afterBerlinMidnight env
            let status, json = commit env.Deps id
            Expect.equal status 200 "gebucht"
            Expect.equal (str json "status") "booked" "Status"
            Expect.equal env.Pushes 1 "genau ein Push"
            Expect.equal (entriesFor payee).Length 1 "eine Buchung"

        testCase "Commit nach Berliner Mitternacht: eine vor Mitternacht schon gespeicherte Buchung bleibt 200, ohne zweiten Push" <| fun () ->
            let env = Env(addCashExpense = failingOnce AfterWrite)
            let payee = uniquePayee ()
            env.Now <- beforeBerlinMidnight env
            let id = previewFor env.Deps payee (env.DateText -31)
            Expect.equal (fst (commit env.Deps id)) 500 "erster Aufruf scheitert nach dem Schreiben"
            env.Now <- afterBerlinMidnight env
            let status, json = commit env.Deps id
            Expect.equal status 200 "gespeicherte Buchung gilt"
            let entry = entriesFor payee |> List.exactlyOne
            let (EntryId bookedId) = entry.Id
            Expect.equal (str json "entry_id") (bookedId.ToString()) "dieselbe entry_id"
            Expect.equal env.Pushes 1 "kein zweiter Push"

        testCase "Commit nach Berliner Mitternacht: ohne gespeicherte Buchung vor Mitternacht ergibt der erneute Commit 422" <| fun () ->
            let env = Env(addCashExpense = failingOnce BeforeWrite)
            let payee = uniquePayee ()
            env.Now <- beforeBerlinMidnight env
            let id = previewFor env.Deps payee (env.DateText -31)
            Expect.equal (fst (commit env.Deps id)) 500 "erster Aufruf scheitert vor dem Schreiben"
            env.Now <- afterBerlinMidnight env
            let status, json = commit env.Deps id
            Expect.equal status 422 "abgelehnt"
            Expect.equal (str json "error") "date_not_allowed" "Code"
            Expect.isEmpty (entriesFor payee) "keine Buchung"
            Expect.equal env.Pushes 0 "kein Push"

        // ---- In BB deaktivierte Kategorien (ledger-xeza9, ADR 0097 Nachtrag 2026-12-06) ----
        // Bug: Bob bekam in BB wirksam deaktivierte Kategorien (selbst oder über die Gruppe) in `GET /bot/categories`
        // angeboten, die Vorschau löste sie auf und der Commit buchte sie ins Kassenbuch und nach YNAB.

        testCase "GET /bot/categories lässt in BB deaktivierte Kategorien und die Kategorien deaktivierter Gruppen weg" <| fun () ->
            let env = Env()
            let names () =
                let status, json = call env.Deps "GET" "/bot/categories" bearer ""
                Expect.equal status 200 "200"
                json.Value.GetProperty("categories").EnumerateArray()
                |> Seq.map (fun i -> i.GetProperty("id").GetString())
                |> Seq.sort
                |> Seq.toList
            env.Layout <- Ok (layoutOff [ haushaltshilfe ] [])
            Expect.equal (names ()) (List.sort [ string (guidOf waescheHaushalt); string (guidOf waescheKleidung) ]) "ohne die deaktivierte Kategorie"
            env.Layout <- Ok (layoutOff [] [ haushaltGroup ])
            Expect.equal (names ()) [ string (guidOf waescheKleidung) ] "ohne die Kategorien der deaktivierten Gruppe"

        testCase "Vorschau mit einer in BB deaktivierten Kategorie per Name oder Id ergibt 422 category_not_found, ohne Vorschau" <| fun () ->
            let env = Env()
            env.Layout <- Ok (layoutOff [ haushaltshilfe ] [])
            for query in [ "Haushaltshilfe"; string (guidOf haushaltshilfe) ] do
                let status, json = call env.Deps "POST" "/bot/transactions/preview" bearer (withCategory env query)
                Expect.equal status 422 $"{query}: abgelehnt"
                Expect.equal (str json "error") "category_not_found" "wie unbekannt"
                Expect.equal (str json "message") $"Keine Kategorie passt zu '{query}'" "Satz wie unbekannt"
                Expect.equal (json.Value.GetProperty("candidates").GetArrayLength()) 0 "keine deaktivierte unter den Kandidaten"
            Expect.equal env.Deps.Store.Count 0 "keine Vorschau gespeichert"

        testCase "Vorschau mit der Kategorie einer in BB deaktivierten Gruppe ergibt 422 category_not_found, ohne Vorschau" <| fun () ->
            let env = Env()
            env.Layout <- Ok (layoutOff [] [ haushaltGroup ])
            let status, json = call env.Deps "POST" "/bot/transactions/preview" bearer (withCategory env "Haushaltshilfe")
            Expect.equal status 422 "abgelehnt"
            Expect.equal (str json "error") "category_not_found" "wie unbekannt"
            Expect.equal env.Deps.Store.Count 0 "keine Vorschau gespeichert"

        testCase "Commit nach dem Deaktivieren der Kategorie ergibt 422 category_deactivated, ohne Buchung und Push, auch beim zweiten Mal" <| fun () ->
            let env = Env()
            let payee = uniquePayee ()
            let id = preview env.Deps payee "5" "outflow"
            env.Layout <- Ok (layoutOff [ haushaltshilfe ] [])
            for attempt in [ "erster"; "zweiter" ] do
                let status, json = commit env.Deps id
                Expect.equal status 422 $"{attempt} Commit abgelehnt"
                Expect.equal (str json "error") "category_deactivated" "Code"
                Expect.equal
                    (str json "message")
                    "Die Kategorie 'Haushaltshilfe' ist in BB deaktiviert, bitte eine neue Vorschau anlegen"
                    "Satz"
            Expect.isEmpty (entriesFor payee) "keine Buchung"
            Expect.equal env.Pushes 0 "kein Push"

        testCase "Commit nach dem Deaktivieren der Gruppe ergibt 422 category_deactivated, ohne Buchung und Push" <| fun () ->
            let env = Env()
            let payee = uniquePayee ()
            let id = preview env.Deps payee "5" "outflow"
            env.Layout <- Ok (layoutOff [] [ haushaltGroup ])
            env.Now <- env.Now.AddMinutes 10.0
            let status, json = commit env.Deps id
            Expect.equal status 422 "abgelehnt"
            Expect.equal (str json "error") "category_deactivated" "Code"
            Expect.isEmpty (entriesFor payee) "keine Buchung"
            Expect.equal env.Pushes 0 "kein Push"

        // Review zu ledger-xeza9: Der Commit las BBs Kategorie-Zustand nur vor `CommitOnce` und damit vor dem Warten auf
        // `bookingGate`, unter dem auch der YNAB-Push eines anderen Commits läuft. Eine in der Wartezeit deaktivierte
        // Kategorie wurde gebucht. Der Fake liefert beim ersten Lesen des Commits (frühes Sperren) den aktiven, ab dem
        // zweiten (unter der Sperre) den deaktivierten Zustand.
        testCase "Kategorie zwischen Start des Commits und Buchen deaktiviert: 422 category_deactivated, ohne Buchung und Push" <| fun () ->
            let env = Env()
            let payee = uniquePayee ()
            let id = preview env.Deps payee "5" "outflow"
            let reads = ref 0
            let deps =
                { env.Deps with
                    LoadCategoryLayout =
                        fun () ->
                            async {
                                let read = Interlocked.Increment(&reads.contents)
                                return Ok (if read = 1 then Shared.Budgeting.emptyCategoryLayout else layoutOff [ haushaltshilfe ] [])
                            } }
            let status, json = commit deps id
            Expect.equal status 422 "abgelehnt"
            Expect.equal (str json "error") "category_deactivated" "Code"
            Expect.isEmpty (entriesFor payee) "keine Buchung"
            Expect.equal env.Pushes 0 "kein Push"

        // Review zu ledger-xeza9: Ist BBs Zustand unter der Sperre nicht lesbar, sperrt der Commit (503) und bucht nicht.
        // Der Versuch bleibt nicht im Slot: ein späterer Commit derselben Vorschau prüft neu.
        testCase "Kategorie-Zustand unter der Sperre nicht lesbar: 503 ohne Buchung, nach der Wiederherstellung bucht derselbe Commit" <| fun () ->
            let env = Env()
            let payee = uniquePayee ()
            let id = preview env.Deps payee "5" "outflow"
            let reads = ref 0
            let deps =
                { env.Deps with
                    LoadCategoryLayout =
                        fun () ->
                            async {
                                let read = Interlocked.Increment(&reads.contents)
                                return
                                    if read = 2 then Error "Deaktivieren und Reihenfolge der Kategorien nicht lesbar"
                                    else Ok Shared.Budgeting.emptyCategoryLayout
                            } }
            let status, json = commit deps id
            Expect.equal status 503 "gesperrt"
            Expect.equal (str json "error") "category_state_unavailable" "Code"
            Expect.equal (str json "message") "BBs Kategorie-Zustand ist nicht lesbar, Bob kann gerade nicht buchen" "Satz"
            Expect.isEmpty (entriesFor payee) "keine Buchung"
            Expect.equal env.Pushes 0 "kein Push"
            Expect.isFalse (env.Deps.Store.HasCommitStarted id) "gilt nicht als begonnen"
            let againStatus, again = commit deps id
            Expect.equal againStatus 200 "wieder lesbar: bucht"
            let entry = entriesFor payee |> List.exactlyOne
            let (EntryId bookedId) = entry.Id
            Expect.equal (str again "entry_id") (bookedId.ToString()) "entry_id der Buchung"
            Expect.equal env.Pushes 1 "ein Push"

        testCase "nach einer 503 unter der Sperre gilt für den Commit weiter die Ablaufzeit der Vorschau: 410" <| fun () ->
            let env = Env()
            let payee = uniquePayee ()
            let id = preview env.Deps payee "5" "outflow"
            let reads = ref 0
            let deps =
                { env.Deps with
                    LoadCategoryLayout =
                        fun () ->
                            async {
                                let read = Interlocked.Increment(&reads.contents)
                                return if read = 2 then Error "nicht lesbar" else Ok Shared.Budgeting.emptyCategoryLayout
                            } }
            Expect.equal (fst (commit deps id)) 503 "gesperrt"
            env.Now <- env.Now + previewTtl + TimeSpan.FromMinutes 1.0
            let status, json = commit deps id
            Expect.equal status 410 "abgelaufen"
            Expect.equal (str json "error") "preview_expired" "Code"
            Expect.isEmpty (entriesFor payee) "keine Buchung"
            Expect.equal env.Pushes 0 "kein Push"

        // ledger-b3q6w (ADR 0097 Nachtrag 2026-12-06 Punkt 4): Der Commit nahm die Gruppe aus dem Kategorien-Cache oder
        // der Vorschau. Wechselte die Kategorie danach in eine in BB deaktivierte Gruppe, buchte er bis zu fünf Minuten
        // lang. Vor der Änderung rot: 200 statt 422.
        testCase "Commit sofort nach dem Wechsel der Kategorie in eine deaktivierte Gruppe ergibt 422 category_deactivated" <| fun () ->
            let env = Env()
            let movedTo = Guid.NewGuid()
            let payee = uniquePayee ()
            let id = preview env.Deps payee "5" "outflow"
            let withoutIt =
                bbList.Groups
                |> List.map (fun g -> { g with CategoryList.Categories = g.Categories |> List.filter (fun c -> c.Id <> haushaltshilfe.Id) })
            let moved : CategoryList.CategoryList =
                { Groups = withoutIt @ [ listedGroup movedTo "Abgelegt" [ haushaltshilfe, CategoryList.Normal ] ]; Ungrouped = [] }
            env.List <- Ok moved
            env.Layout <- Ok (layoutOff [] [ movedTo ])
            let status, json = commit env.Deps id
            Expect.equal status 422 "abgelehnt"
            Expect.equal (str json "error") "category_deactivated" "Code"
            Expect.isEmpty (entriesFor payee) "keine Buchung"
            Expect.equal env.Pushes 0 "kein Push"

        // Review zu ledger-b3q6w: Der Commit liest BBs Kategorienliste zweimal, vor dem Start (frühes Sperren) und unter
        // `bookingGate`. Der Fake liefert beim ersten Lesen des Commits die Liste, beim zweiten (unter der Sperre) einen
        // Fehler, danach wieder die Liste. Hält die Sperre die frühe Liste fest oder bucht sie ohne Liste, kommt 200.
        testCase "Kategorienliste unter der Sperre nicht lesbar: 503 ohne Buchung, nach der Wiederherstellung bucht derselbe Commit" <| fun () ->
            let env = Env()
            let payee = uniquePayee ()
            let id = preview env.Deps payee "5" "outflow"
            let reads = ref 0
            let deps =
                { env.Deps with
                    LoadCategoryList =
                        fun () ->
                            async {
                                let read = Interlocked.Increment(&reads.contents)
                                return if read = 2 then Error "Kategorienliste nicht lesbar" else Ok bbList
                            } }
            let status, json = commit deps id
            Expect.equal status 503 "gesperrt"
            Expect.equal (str json "error") "category_state_unavailable" "Code"
            Expect.equal (str json "message") "BBs Kategorie-Zustand ist nicht lesbar, Bob kann gerade nicht buchen" "Satz"
            Expect.isEmpty (entriesFor payee) "keine Buchung"
            Expect.equal env.Pushes 0 "kein Push"
            Expect.isFalse (env.Deps.Store.HasCommitStarted id) "gilt nicht als begonnen"
            Expect.equal reads.Value 2 "vor dem Start und unter der Sperre gelesen"
            let againStatus, _ = commit deps id
            Expect.equal againStatus 200 "wieder lesbar: bucht"
            Expect.equal (entriesFor payee |> List.length) 1 "eine Buchung"
            Expect.equal env.Pushes 1 "ein Push"

        // Review zu ledger-b3q6w: Beim ersten Lesen des Commits steht die Kategorie in der aktiven Gruppe „Haushalt“, beim
        // zweiten (unter der Sperre) in der in BB deaktivierten Gruppe „Abgelegt“. Maßgeblich ist die Liste unter der Sperre.
        testCase "Kategorie zwischen Start des Commits und Buchen in eine deaktivierte Gruppe verschoben: 422 category_deactivated, ohne Buchung" <| fun () ->
            let env = Env()
            let movedTo = Guid.Parse "0195c000-0000-7000-8000-0000000000c1"
            let payee = uniquePayee ()
            let id = preview env.Deps payee "5" "outflow"
            let withoutIt =
                bbList.Groups
                |> List.map (fun g -> { g with CategoryList.Categories = g.Categories |> List.filter (fun c -> c.Id <> haushaltshilfe.Id) })
            let moved : CategoryList.CategoryList =
                { Groups = withoutIt @ [ listedGroup movedTo "Abgelegt" [ haushaltshilfe, CategoryList.Normal ] ]; Ungrouped = [] }
            env.Layout <- Ok (layoutOff [] [ movedTo ])
            let reads = ref 0
            let deps =
                { env.Deps with
                    LoadCategoryList =
                        fun () ->
                            async {
                                let read = Interlocked.Increment(&reads.contents)
                                return Ok (if read = 1 then bbList else moved)
                            } }
            let status, json = commit deps id
            Expect.equal status 422 "abgelehnt"
            Expect.equal (str json "error") "category_deactivated" "Code"
            Expect.isEmpty (entriesFor payee) "keine Buchung"
            Expect.equal env.Pushes 0 "kein Push"

        // Review zu ledger-b3q6w: Steht die Kategorie beim Commit nicht mehr in BBs Liste, hat sie keine Gruppe
        // (`botCategoryGroupIn` liefert `None`), und nur ihr eigener Zustand zählt. Ihre frühere, inzwischen
        // deaktivierte Gruppe sperrt sie nicht.
        testCase "Kategorie beim Commit nicht mehr in der Liste, ihre frühere Gruppe deaktiviert: der Commit bucht" <| fun () ->
            let env = Env()
            let payee = uniquePayee ()
            let id = preview env.Deps payee "5" "outflow"
            env.List <- Ok (listOf groupIdOf [ waescheHaushalt; waescheKleidung ])
            env.Layout <- Ok (layoutOff [] [ haushaltGroup ])
            let status, _ = commit env.Deps id
            Expect.equal status 200 "bucht"
            Expect.equal (entriesFor payee |> List.length) 1 "eine Buchung"
            Expect.equal env.Pushes 1 "ein Push"

        testCase "Kategorie beim Commit nicht mehr in der Liste und selbst deaktiviert: 422 category_deactivated, ohne Buchung" <| fun () ->
            let env = Env()
            let payee = uniquePayee ()
            let id = preview env.Deps payee "5" "outflow"
            env.List <- Ok (listOf groupIdOf [ waescheHaushalt; waescheKleidung ])
            env.Layout <- Ok (layoutOff [ haushaltshilfe ] [])
            let status, json = commit env.Deps id
            Expect.equal status 422 "abgelehnt"
            Expect.equal (str json "error") "category_deactivated" "Code"
            Expect.isEmpty (entriesFor payee) "keine Buchung"
            Expect.equal env.Pushes 0 "kein Push"

        // ledger-b3q6w: Wählbar für Bob aus BBs Liste ist, was er heute aus YNAB bekam: Art `Normal`, nicht ausgeblendet,
        // nicht gelöscht (auch nicht über die Gruppe), in BB nicht wirksam deaktiviert. „Inflow: Ready to Assign“ nicht,
        // anders als im Picker; die Kategorien von „Credit Card Payments“ ja.
        testCase "GET /bot/categories bietet aus BBs Liste nur die normale und die Kreditkarten-Kategorie, in der Folge der Liste" <| fun () ->
            let env = Env()
            let groupOf name = Guid.NewGuid(), name
            let (offGroup, _), (deletedGroup, _) = groupOf "Aus", groupOf "Gelöscht"
            let mainGroup, ccpGroup, internalGroup = Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()
            let normal = cat "Lebensmittel" "Alltag" false
            let bbOff = cat "Abgeschaltet" "Alltag" false
            let inOffGroup = cat "In abgeschalteter Gruppe" "Aus" false
            let hidden = cat "Ausgeblendet" "Alltag" true
            let deleted = cat "Gelöscht in YNAB" "Alltag" false
            let inDeletedGroup = cat "In gelöschter Gruppe" "Gelöscht" false
            let readyToAssign = cat "Inflow: Ready to Assign" internalMasterGroupName false
            let uncategorized = cat "Uncategorized" internalMasterGroupName false
            let card = cat "Visa" "Credit Card Payments" false
            // Art ungleich `Normal` in einer gewöhnlichen Gruppe: fängt nur der Filter auf `Normal` in `botCategoriesOf` ab,
            // nicht der Gruppenname in `selectableBotCategories` (Review zu ledger-b3q6w). `ReadyToAssign`, weil
            // `CategoryList.selectableCategories` die Arten `Uncategorized` und `OtherInternal` schon selbst weglässt.
            let otherKind = cat "Sonderart" "Alltag" false
            let entry (c: YnabCategory) groupId kind deletedInYnab position : CategoryList.ListedCategory =
                { Id = c.Id; GroupId = Some groupId; Name = c.Name; Kind = kind; Position = position; HiddenInYnab = c.Hidden; DeletedInYnab = deletedInYnab }
            let group id name deletedInYnab position (members: CategoryList.ListedCategory list) : CategoryList.CategoryListGroup =
                { Group = { Id = id; Name = name; Position = position; HiddenInYnab = false; DeletedInYnab = deletedInYnab }; Categories = members }
            env.List <-
                Ok
                    { CategoryList.CategoryList.Groups =
                        [ group internalGroup internalMasterGroupName false 0
                              [ entry readyToAssign internalGroup CategoryList.ReadyToAssign false 0
                                entry uncategorized internalGroup CategoryList.Uncategorized false 1 ]
                          group mainGroup "Alltag" false 1
                              [ entry bbOff mainGroup CategoryList.Normal false 0
                                entry normal mainGroup CategoryList.Normal false 1
                                entry hidden mainGroup CategoryList.Normal false 2
                                entry deleted mainGroup CategoryList.Normal true 3
                                entry otherKind mainGroup CategoryList.ReadyToAssign false 4 ]
                          group offGroup "Aus" false 2 [ entry inOffGroup offGroup CategoryList.Normal false 0 ]
                          group deletedGroup "Gelöscht" true 3 [ entry inDeletedGroup deletedGroup CategoryList.Normal false 0 ]
                          group ccpGroup "Credit Card Payments" false 4 [ entry card ccpGroup CategoryList.Normal false 0 ] ]
                      Ungrouped = [] }
            env.Layout <- Ok (layoutOff [ bbOff ] [ offGroup ])
            let status, json = call env.Deps "GET" "/bot/categories" bearer ""
            Expect.equal status 200 "200"
            let items =
                json.Value.GetProperty("categories").EnumerateArray()
                |> Seq.map (fun i -> i.GetProperty("id").GetString(), i.GetProperty("name").GetString(), i.GetProperty("group").GetString())
                |> Seq.toList
            Expect.equal
                items
                [ string (guidOf normal), "Lebensmittel", "Alltag"
                  string (guidOf card), "Visa", "Credit Card Payments" ]
                "genau die normale und die Kreditkarten-Kategorie"
            for other in [ bbOff; inOffGroup; hidden; deleted; inDeletedGroup; readyToAssign; uncategorized; otherKind ] do
                let previewStatus, previewJson = call env.Deps "POST" "/bot/transactions/preview" bearer (withCategory env (string (guidOf other)))
                Expect.equal previewStatus 422 $"{other.Name}: abgelehnt"
                Expect.equal (str previewJson "error") "category_not_found" $"{other.Name}: Code"

        testCase "eine vor dem Deaktivieren schon gespeicherte Buchung meldet der erneute Commit weiter mit 200, ohne zweiten Push" <| fun () ->
            let env = Env(addCashExpense = failingOnce AfterWrite)
            let payee = uniquePayee ()
            let id = preview env.Deps payee "5" "outflow"
            Expect.equal (fst (commit env.Deps id)) 500 "erster Aufruf scheitert nach dem Schreiben"
            env.Layout <- Ok (layoutOff [ haushaltshilfe ] [])
            Expect.equal (fst (commit env.Deps id)) 200 "gespeicherte Buchung gilt"
            Expect.equal (entriesFor payee |> List.length) 1 "eine Buchung"
            Expect.equal env.Pushes 1 "kein zweiter Push"

        testCase "BBs Kategorie-Zustand nicht lesbar: Vorschau, Commit und Kategorienliste antworten 503, ohne Vorschau, Buchung und Push" <| fun () ->
            let env = Env()
            let payee = uniquePayee ()
            let id = preview env.Deps payee "5" "outflow"
            env.Layout <- Error "Deaktivieren und Reihenfolge der Kategorien nicht lesbar"
            let expect503 label (status, json: JsonElement option) =
                Expect.equal status 503 $"{label}: gesperrt"
                Expect.equal (str json "error") "category_state_unavailable" $"{label}: Code"
                Expect.equal (str json "message") "BBs Kategorie-Zustand ist nicht lesbar, Bob kann gerade nicht buchen" $"{label}: Satz"
            let before = env.Deps.Store.Count
            expect503 "Vorschau" (call env.Deps "POST" "/bot/transactions/preview" bearer (bodyOf env.Deps (uniquePayee ()) "5" "outflow"))
            Expect.equal env.Deps.Store.Count before "keine neue Vorschau"
            expect503 "Commit" (commit env.Deps id)
            Expect.isFalse (env.Deps.Store.HasCommitStarted id) "kein Commit gestartet"
            expect503 "Liste" (call env.Deps "GET" "/bot/categories" bearer "")
            Expect.isEmpty (entriesFor payee) "keine Buchung"
            Expect.equal env.Pushes 0 "kein Push"
            // Wieder lesbar: derselbe Commit prüft neu und bucht (vom Worker entschieden, ledger-xeza9).
            env.Layout <- Ok Shared.Budgeting.emptyCategoryLayout
            Expect.equal (fst (commit env.Deps id)) 200 "wieder lesbar: bucht"
            Expect.equal (entriesFor payee |> List.length) 1 "eine Buchung"

        testCase "eine in BB deaktivierte Kategorie fehlt ab der nächsten Anfrage, Liste und Zustand werden je Anfrage gelesen" <| fun () ->
            let env = Env()
            Expect.equal (fst (call env.Deps "GET" "/bot/categories" bearer "")) 200 "erste Anfrage"
            env.Layout <- Ok (layoutOff [ haushaltshilfe ] [])
            env.Now <- env.Now.AddMinutes 1.0
            let _, json = call env.Deps "GET" "/bot/categories" bearer ""
            let ids = json.Value.GetProperty("categories").EnumerateArray() |> Seq.map (fun i -> i.GetProperty("id").GetString()) |> Seq.toList
            Expect.isFalse (ids |> List.contains (string (guidOf haushaltshilfe))) "fehlt sofort"
            Expect.equal (fst (call env.Deps "POST" "/bot/transactions/preview" bearer (withCategory env "Haushaltshilfe"))) 422 "Vorschau auch"
            Expect.equal env.CategoryLoads 3 "BBs Liste je Anfrage gelesen"
            Expect.equal env.LayoutLoads 3 "BBs Zustand je Anfrage gelesen"

        // ---- Rumpfgrenze der Vorschau (ledger-b7k2q) ----
        // Vorher las die Vorschau den Rumpf ohne eigene Obergrenze (Kestrel-Vorgabe rund 30 MB).

        testCase "Vorschau mit Rumpf über 8192 Bytes ergibt 400 mit Feld body, ohne YNAB-Aufruf und ohne Vorschau; 8192 Bytes gehen" <| fun () ->
            let env = Env()
            let body = bodyOf env.Deps (uniquePayee ()) "5" "outflow"
            let padded (size: int) = body + String(' ', size - Text.Encoding.UTF8.GetByteCount body)
            let status, json = call env.Deps "POST" "/bot/transactions/preview" bearer (padded 8193)
            Expect.equal status 400 "abgelehnt"
            Expect.equal (str json "error") "invalid_request" "Code"
            let fields =
                json.Value.GetProperty("fields").EnumerateArray()
                |> Seq.map (fun f -> f.GetProperty("field").GetString(), f.GetProperty("message").GetString())
                |> Seq.toList
            Expect.equal fields [ "body", "Der Rumpf darf höchstens 8192 Bytes haben" ] "nur Feld body"
            Expect.equal env.CategoryLoads 0 "kein YNAB-Aufruf"
            Expect.equal env.Deps.Store.Count 0 "keine Vorschau gespeichert"
            Expect.equal (fst (call env.Deps "POST" "/bot/transactions/preview" bearer (padded 8192))) 200 "genau 8192 Bytes gehen"

        // Fängt die Mutante, die Zeichen statt Bytes zählt (etwa `text.Length` nach dem Lesen als UTF-8): der Rumpf hat
        // 8000 Zeichen, aber durch 500 „ü“ im Memo 8500 Bytes. Ohne das Auffüllen ist derselbe Rumpf gültig (200), die
        // Ablehnung kommt also allein von der Rumpfgrenze.
        testCase "Vorschau mit Umlauten im Rumpf: unter 8192 Zeichen, aber über 8192 Bytes ergibt 400 mit Feld body" <| fun () ->
            let env = Env()
            let body = (bodyOf env.Deps (uniquePayee ()) "5" "outflow").Replace("\"memo\": \"Test\"", $"\"memo\": \"{String('ü', 500)}\"")
            Expect.stringContains body (String('ü', 500)) "Memo mit 500 Umlauten"
            let padded = body + String(' ', 8000 - body.Length)
            Expect.isLessThan padded.Length 8192 "unter 8192 Zeichen"
            Expect.isGreaterThan (Text.Encoding.UTF8.GetByteCount padded) 8192 "über 8192 Bytes"
            let status, json = call env.Deps "POST" "/bot/transactions/preview" bearer padded
            Expect.equal status 400 "abgelehnt"
            let fields =
                json.Value.GetProperty("fields").EnumerateArray()
                |> Seq.map (fun f -> f.GetProperty("field").GetString())
                |> Seq.toList
            Expect.equal fields [ "body" ] "nur Feld body"
            Expect.equal env.Deps.Store.Count 0 "keine Vorschau gespeichert"
            Expect.equal (fst (call env.Deps "POST" "/bot/transactions/preview" bearer body)) 200 "ohne Auffüllen gültig"

        testCase "Vorschau mit Rumpf über 8192 Bytes ohne Token ergibt 401" <| fun () ->
            let env = Env()
            let body = bodyOf env.Deps (uniquePayee ()) "5" "outflow"
            let oversized = body + String(' ', 8193 - Text.Encoding.UTF8.GetByteCount body)
            Expect.equal (fst (call env.Deps "POST" "/bot/transactions/preview" None oversized)) 401 "Anmeldung zuerst"

        testCase "Berliner Tag: kurz nach Mitternacht in Berlin gilt schon der neue Tag, obwohl UTC noch beim Vortag liegt" <| fun () ->
            let env = Env()
            // D 23:30 UTC ist in Berlin schon D+1 (00:30 im Winter, 01:30 im Sommer).
            env.SetUtc(0, 23, 30)
            Expect.equal (fst (previewOn env.Deps (env.DateText 1) "1" "outflow")) 200 "Berliner Tag ist erlaubt, kein Zukunftsdatum"
            Expect.equal (fst (previewOn env.Deps (env.DateText 2) "1" "outflow")) 400 "übermorgen Berlin bleibt Zukunft"
            // Die Zählung folgt dem Berliner Tag: 450 Euro um D 23:30 UTC zählen für D+1, nicht für D.
            commit env.Deps (preview env.Deps (uniquePayee ()) "450" "outflow") |> ignore
            env.SetUtc(1, 9, 0)
            Expect.equal (fst (previewOn env.Deps (env.DateText 1) "60" "outflow")) 422 "gleicher Berliner Tag"
            env.SetUtc(0, 21, 0)
            Expect.equal (fst (previewOn env.Deps (env.DateText 0) "500" "outflow")) 200 "D 21:00 UTC ist in Berlin noch D, ein anderer Tag"
    ]

/// Ein Vorschau-Datensatz für die Tests direkt am Speicher.
let private storePreview (now: DateTime) : BotPreview =
    { Id = Guid.NewGuid()
      CreatedAt = now
      ExpiresAt = now + previewTtl
      Target = { LedgerAccountId = accountId; YnabAccountId = ynabAccountId; AccountName = "Bar" }
      AmountEur = 1m
      Direction = Ledger.Bot.Domain.BotOutflow
      Payee = "Speicher"
      Category = haushaltshilfe
      Date = now.Date
      Memo = None }

[<Tests>]
let botPreviewStoreTests =
    testList "Bot-Schnittstelle (Vorschau-Speicher)" [

        testCase "nach dem Wegwerfen einer Vorschau startet ihr Commit keine neue Buchung und meldet sie als verschwunden" <| fun () ->
            // Doppelbuchungsfenster (ledger-z71ka, Review): `commitHandler` hatte die Vorschau
            // schon geholt, ein `Purge` dazwischen entfernte Vorschau und Commit-Slot, und
            // `CommitOnce` legte einen neuen Slot mit neuer `EntryId` an und buchte ein zweites Mal.
            let store = BotPreviewStore()
            let now = DateTime(2030, 6, 1, 10, 0, 0, DateTimeKind.Utc)
            let p = storePreview now
            store.Add p
            let calls = ref 0
            let work (EntryId id) =
                async {
                    Interlocked.Increment(&calls.contents) |> ignore
                    return BotBooked { EntryId = id; PushedToYnab = true; PushError = None }
                }
            match store.CommitOnce(p.Id, work).GetAwaiter().GetResult() with
            | BotBooked _ -> ()
            | other -> failtest $"erster Commit sollte buchen, war {other}"
            store.Purge(now.AddDays 1.0)
            let second = store.CommitOnce(p.Id, work).GetAwaiter().GetResult()
            Expect.equal calls.Value 1 "keine zweite Buchung gestartet"
            Expect.equal second BotPreviewGone "als verschwunden gemeldet"
    ]

// Die Gruppe einer Kategorie für den Commit aus BBs Kategorienliste (Review zu ledger-b3q6w), rein, ohne Datenbank.
[<Tests>]
let botCategoryGroupTests =
    let groupId = Guid.Parse "0195c000-0000-7000-8000-0000000000c2"
    let inGroup = cat "Gärtner" "Garten" false
    let ungrouped = cat "Ohne Gruppe" "" false
    let missing = cat "Nicht in der Liste" "Garten" false
    let list : CategoryList.CategoryList =
        { Groups = [ listedGroup groupId "Garten" [ inGroup, CategoryList.Normal ] ]
          Ungrouped =
            [ { Id = ungrouped.Id; GroupId = None; Name = ungrouped.Name; Kind = CategoryList.Normal; Position = 0; HiddenInYnab = false; DeletedInYnab = false } ] }
    testList "Bot-Schnittstelle (Gruppe aus BBs Kategorienliste)" [
        testCase "eine Kategorie in einer Gruppe der Liste hat diese Gruppe" <| fun () ->
            Expect.equal (botCategoryGroupIn list inGroup.Id) (Some (Guid.Parse "0195c000-0000-7000-8000-0000000000c2")) "Gruppe Garten"

        testCase "eine Kategorie nur unter den Kategorien ohne Gruppe hat keine Gruppe" <| fun () ->
            Expect.equal (botCategoryGroupIn list ungrouped.Id) None "keine Gruppe"

        testCase "eine Kategorie, die nicht in der Liste steht, hat keine Gruppe" <| fun () ->
            Expect.equal (botCategoryGroupIn list missing.Id) None "keine Gruppe"
    ]

// `pushed_to_ynab` und `push_error` je YNAB-Ziel und Push-Zustand (ledger-c9j4q, ADR 0112 Punkt 7), rein, ohne Datenbank.
// Ohne Ziel ist keine Buchung offen (ADR 0112 Punkt 4): Bob liest dort nie einen Fehler.
[<Tests>]
let botPushAnswerTests =
    let failed = Ledger.QueryHandlers.NotLinkedToYnab (PushFailed { Reason = "Netzwerkfehler: Timeout"; FailedAt = DateTime(2030, 1, 1, 9, 0, 0, DateTimeKind.Utc) })
    let unknown = Ledger.QueryHandlers.NotLinkedToYnab PushOutcomeUnknown
    let target : Server.YnabTarget.YnabTarget option = Some { Token = "ynab-token-kuenstlich"; Budget = YnabBudgetId "budget-kuenstlich" }
    let noTarget : Server.YnabTarget.YnabTarget option = None
    testList "Bot-Schnittstelle (Antwort zum Push)" [
        testCase "mit YNAB-Ziel: verknüpft ist gepusht ohne Fehler" <| fun () ->
            Expect.equal (botPushAnswerOf target Ledger.QueryHandlers.LinkedInYnab) (true, None) "verknüpft"

        testCase "mit YNAB-Ziel: ein offener Fehlschlag meldet seinen Grund" <| fun () ->
            Expect.equal (botPushAnswerOf target failed) (false, Some "Netzwerkfehler: Timeout") "Grund des Fehlschlags"

        testCase "mit YNAB-Ziel: ein unbekannter Ausgang meldet den unbekannten Stand" <| fun () ->
            Expect.equal (botPushAnswerOf target unknown) (false, Some unknownPushStateText) "unbekannter Stand"

        testCase "ohne YNAB-Ziel: verknüpft ist gepusht ohne Fehler" <| fun () ->
            Expect.equal (botPushAnswerOf noTarget Ledger.QueryHandlers.LinkedInYnab) (true, None) "verknüpft"

        testCase "ohne YNAB-Ziel: ein offener Fehlschlag meldet keinen Fehler" <| fun () ->
            Expect.equal (botPushAnswerOf noTarget failed) (false, None) "nichts offen"

        testCase "ohne YNAB-Ziel: ein unbekannter Ausgang meldet keinen Fehler" <| fun () ->
            Expect.equal (botPushAnswerOf noTarget unknown) (false, None) "nichts offen"

        testCase "frischer Commit mit YNAB-Ziel: gelungener Push ist gepusht, gescheiterter meldet den Satz zum Fehler" <| fun () ->
            Expect.equal (botFreshPushAnswerOf target (Ok "ynab-1")) (true, None) "gelungen"
            Expect.equal
                (botFreshPushAnswerOf target (Error (YnabError.NetworkError "Timeout") : YnabResult<string>))
                (false, Some (ynabErrorText (YnabError.NetworkError "Timeout")))
                "gescheitert"

        testCase "frischer Commit ohne YNAB-Ziel: gelungen ist nicht gepusht und ohne Fehler" <| fun () ->
            Expect.equal (botFreshPushAnswerOf noTarget (Ok "ynab-1")) (false, None) "nur Kassenbuch"

        // Review ledger-c9j4q: der Zweig ohne Ziel verwarf ein `Error` still. Heute liefert der Kern ohne Ziel immer `Ok`;
        // käme doch ein Fehler, sieht Bob seinen Satz.
        testCase "frischer Commit ohne YNAB-Ziel: ein Fehler des Kerns verschwindet nicht, Bob liest seinen Satz" <| fun () ->
            Expect.equal
                (botFreshPushAnswerOf noTarget (Error (YnabError.LocalWriteFailed "Kassenbuch nicht beschreibbar") : YnabResult<string>))
                (false, Some "Kassenbuch nicht beschreibbar")
                "Fehler gemeldet"
    ]
