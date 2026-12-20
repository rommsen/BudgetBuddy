/// Die Abläufe von "Targets anwenden" (Context `budgeting`, budgeting-h2zfn, ADR 0065):
/// Vorschau und Übernehmen, dazu "Verschieben" (ADR 0069), "Zuweisen" (ADR 0078), Ausgleichen (ADR 0104), "Target
/// pausieren" (ADR 0079) und "Target ändern" (ADR 0080). Alle planen auf BBs Monat (`WriteDestination`) und schreiben
/// nur in BB (budgeting-tehy1, ADR 0119).
module Server.Budgeting.CommandHandlers

open System
open System.Collections.Concurrent
open System.Threading
open Microsoft.Data.Sqlite
open Shared.Domain
open Shared.Budgeting
open Server.Budgeting.Domain
open Budgeting.Events
open Budgeting.Persistence
open Server.Budgeting.Assignments
open Server.Budgeting.TargetRules

/// Woher ein Budget-Befehl seinen Monat liest (budgeting-mz7gg, budgeting-tehy1): BBs Monat als roher Monat, in der
/// Produktion `QueryHandlers.bbMonthOrStandWith` hinter `Api.destinationWith`. Der Befehl schreibt nur in BB.
type WriteDestination =
    | OnlyInBb of loadMonth: (string -> Async<YnabResult<YnabMonth>>)

/// Der Monat eines Budget-Befehls als roher Monat.
let private loadMonthOf (destination: WriteDestination) : string -> Async<YnabResult<YnabMonth>> =
    match destination with
    | OnlyInBb loadMonth -> loadMonth

/// Die Lese-Quellen der Ausgaben der Periode im Kassenbuch (budgeting-k5q2w). Beide lesen nur die Datenbank, kein
/// YNAB. Lesen eines Monats, Vorschau und Targets anwenden rechnen damit BBs Fehlbetrag (budgeting-hbhzf).
type LedgerActivityPort = {
    /// Kategorien und Monatserste: je Kategorie die Netto-Aktivität der Monate mit Buchungen, in einer Abfrage.
    LoadMonthlyActivity: Guid list -> DateTime list -> Async<Map<Guid, (DateTime * Money) list>>
    /// Der Kalendertag der ersten nicht gelöschten Buchung im Kassenbuch, ohne Buchung `None`.
    LoadFirstEntryDate: unit -> Async<DateTime option>
}

/// Das Kassenbuch der Anwendung als Quelle der Ausgaben der Periode.
let liveLedgerActivityPort: LedgerActivityPort =
    { LoadMonthlyActivity = Ledger.QueryHandlers.getMonthlyActivityByCategory
      LoadFirstEntryDate = Ledger.Persistence.loadFirstEntryDate }

/// Wie `loadPeriodActivity`, aber mit dem schon gelesenen Tag der ersten Buchung `first` (`LoadFirstEntryDate`):
/// eine Abfrage für alle Kategorien, ohne Periodenmonat keine. Ein Lesefehler kommt als Ausnahme.
let loadPeriodActivityAfter
    (ledger: LedgerActivityPort)
    (first: DateTime option)
    (targets: Map<Guid, Target>)
    (monthKey: string)
    : Async<Map<Guid, Map<string, Money>>> =
    async {
        match periodMonthsNeeded targets monthKey with
        | [] -> return Map.empty
        | months ->
            let ids = periodCategoriesNeeded targets monthKey
            let! sums =
                ledger.LoadMonthlyActivity
                    ids
                    (months |> List.map (fun m -> DateTime.ParseExact(m, "yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture)))
            return periodActivityFromLedger ids months first sums
    }

/// Die Aktivität der Periodenmonate (`periodMonthsNeeded`) aller Kategorien, die sie brauchen, aus dem
/// Kassenbuch: eine Abfrage für die erste Buchung, eine für alle Kategorien. Ohne Periodenmonat kein Lesen.
/// Ein Lesefehler kommt als Ausnahme, der Aufrufer entscheidet, was er bedeutet.
let loadPeriodActivity
    (ledger: LedgerActivityPort)
    (targets: Map<Guid, Target>)
    (monthKey: string)
    : Async<Map<Guid, Map<string, Money>>> =
    async {
        match periodMonthsNeeded targets monthKey with
        | [] -> return Map.empty
        | _ ->
            let! first = ledger.LoadFirstEntryDate ()
            return! loadPeriodActivityAfter ledger first targets monthKey
    }

/// Das Zugewiesen der früheren Periodenmonate aller Targets mit „Zurücklegen“ und Fälligkeit (budgeting-m4r3z,
/// `setAsideMonthsNeeded`): eine Abfrage über alle Monats-Streams dieser Monate (`loadMonthsEventsWith`), gefaltet je
/// Monat (`periodAssignedOf`), dazu der Monat des geltenden Ankers (`loadLatestAnchorWith`): ein Periodenmonat ohne
/// Ereignis zählt nach ihm 0 (budgeting-wjcqg). Ohne Periodenmonat kein Lesen. Sind Ereignisse oder Anker nicht
/// lesbar, kommt ein `Error`, der Grund steht im Log.
let loadPeriodAssigned
    (connect: unit -> SqliteConnection)
    (targets: Map<Guid, Target>)
    (monthKey: string)
    : Async<Result<Map<Guid, Map<string, Money>>, string>> =
    async {
        match setAsideMonthsNeeded targets monthKey with
        | [] -> return Ok Map.empty
        | months ->
            let! anchor = loadLatestAnchorWith connect ()
            match anchor with
            | Error message -> return Error message
            | Ok anchor ->
                let! events = loadMonthsEventsWith connect months
                let anchorMonth = anchor |> Option.map (fun a -> a.Month)
                return events |> Result.map (periodAssignedOf anchorMonth (setAsideCategoriesNeeded targets monthKey))
    }

/// Die Meldung, wenn vor der Vorschau oder Targets anwenden die Zuweisungen der Periode nicht lesbar sind
/// (budgeting-m4r3z).
[<Literal>]
let PeriodAssignedUnreadableText =
    "Die Zuweisungen der Periode sind nicht lesbar. BB rechnet den Fehlbetrag deshalb nicht und weist nichts zu."

/// Das Zugewiesen der Periodenmonate vor einer Planung mit Fehlbetrag (`loadPeriodAssigned`). Scheitert das Lesen,
/// kommt ein `Error` mit `PeriodAssignedUnreadableText`.
let private periodAssignedForCommand
    (connect: unit -> SqliteConnection)
    (targets: Map<Guid, Target>)
    (monthKey: string)
    : Async<Result<Map<Guid, Map<string, Money>>, YnabError>> =
    async {
        match! loadPeriodAssigned connect targets monthKey with
        | Ok assigned -> return Ok assigned
        | Error _ -> return Error (YnabError.LocalReadFailed PeriodAssignedUnreadableText)
    }

/// Die Meldung, wenn vor der Vorschau oder Targets anwenden das Kassenbuch nicht lesbar ist (budgeting-hbhzf).
[<Literal>]
let PeriodActivityUnreadableText =
    "Die Ausgaben der Periode aus dem Kassenbuch sind nicht lesbar. BB rechnet den Fehlbetrag deshalb nicht und weist nichts zu."

/// Die Ausgaben der Periode vor einer Planung mit Fehlbetrag (Vorschau, Targets anwenden). Scheitert das Lesen,
/// steht der Grund im Log und es kommt ein `Error` mit `PeriodActivityUnreadableText`: ohne die Ausgaben würde
/// BB zu viel zuweisen.
let private periodActivityForCommand
    (ledger: LedgerActivityPort)
    (targets: Map<Guid, Target>)
    (monthKey: string)
    : Async<Result<Map<Guid, Map<string, Money>>, YnabError>> =
    async {
        try
            let! activity = loadPeriodActivity ledger targets monthKey
            return Ok activity
        with ex ->
            logReadFailure $"Ausgaben der Periode {monthKey} aus dem Kassenbuch lesen" ex.Message
            return Error (YnabError.LocalReadFailed PeriodActivityUnreadableText)
    }

// ============================================
// Schreib-Sperre je Monat
// ============================================

/// Zwei Anwendungen für denselben Monat laufen nicht ineinander (Wächter wie `MirrorGuard`,
/// ADR 0055): die zweite wartet, liest dann den neuen Stand und sieht ihre Vorschau als
/// überholt. `internal`, damit ein Test die Sperre halten kann.
module internal MonthGuard =
    let private gates = ConcurrentDictionary<string, SemaphoreSlim>()
    let private waiting = ConcurrentDictionary<string, int>()

    /// Wie viele Abläufe gerade an der Sperre des Monats stehen. Damit belegt ein Test, dass ein Ablauf wartet,
    /// ohne eine feste Zeit abzuwarten.
    let waitingFor (month: string) : int =
        match waiting.TryGetValue month with
        | true, count -> count
        | _ -> 0

    let exclusive (month: string) (work: Async<'a>) : Async<'a> =
        async {
            let gate = gates.GetOrAdd(month, fun _ -> new SemaphoreSlim(1, 1))
            waiting.AddOrUpdate(month, 1, fun _ count -> count + 1) |> ignore
            do! gate.WaitAsync() |> Async.AwaitTask
            waiting.AddOrUpdate(month, 0, fun _ count -> count - 1) |> ignore
            try
                return! work
            finally
                gate.Release() |> ignore
        }

/// Zwei Target-Änderungen derselben Kategorie laufen nicht ineinander (ADR 0080 Punkt 5): die zweite
/// wartet und sieht danach den Stand der ersten. Das Target gilt für alle Monate, deshalb ist der
/// Schlüssel die Kategorie, nicht der Monat. `internal`, damit ein Test die Sperre halten kann.
module internal TargetGuard =
    let private gates = ConcurrentDictionary<Guid, SemaphoreSlim>()

    let exclusive (categoryId: Guid) (work: Async<'a>) : Async<'a> =
        async {
            let gate = gates.GetOrAdd(categoryId, fun _ -> new SemaphoreSlim(1, 1))
            do! gate.WaitAsync() |> Async.AwaitTask
            try
                return! work
            finally
                gate.Release() |> ignore
        }

/// Die Meldung an den Aufrufer der Vorschau, wenn der Monats-Stream nicht lesbar ist. Die Ursache bleibt im
/// Server-Log.
[<Literal>]
let MonthStreamUnreadableText = "Monats-Stream nicht lesbar"

/// Liest den Monats-Stream über eine Verbindung aus `connect` und lässt `work` auf derselben Verbindung mit der
/// Monats-Id und den Ereignissen arbeiten. Jeder Fehler (Monat ungültig, Verbindung, Lesen, `work`) kommt als
/// `Error` mit der Ursache.
let private onMonthStream
    (connect: unit -> SqliteConnection)
    (monthKey: string)
    (work: SqliteConnection -> string -> (Guid * BudgetEvent) list -> 'a)
    : Result<'a, string> =
    try
        match monthIdOf monthKey with
        | Error message -> Error message
        | Ok monthId ->
            use conn = connect ()
            loadMonthEventsOn conn monthKey |> Result.map (work conn monthId)
    with ex ->
        Error ex.Message

/// Die Ausgaben der Periode für einen Befehl mit Fehlbetrag (`ledger` gegeben), sonst `None` ohne Lesen.
let private periodActivityIfNeeded
    (ledger: LedgerActivityPort option)
    (targets: Map<Guid, Target>)
    (monthKey: string)
    : Async<Result<Map<Guid, Map<string, Money>> option, YnabError>> =
    async {
        match ledger with
        | None -> return Ok None
        | Some port ->
            let! loaded = periodActivityForCommand port targets monthKey
            return loaded |> Result.map Some
    }

/// Das Zugewiesen der Periodenmonate für einen Befehl mit Fehlbetrag (`ledger` gegeben, budgeting-m4r3z), sonst leer
/// ohne Lesen: ohne Fehlbetrag braucht der Befehl es nicht. `ledger` dient als Schalter, weil ohne Kassenbuch auch die
/// Ausgaben der Periode fehlen (`periodActivityIfNeeded` gibt `None`) und `toBudgetCategory` dann keinen Fehlbetrag rechnet.
let private periodAssignedIfNeeded
    (ledger: LedgerActivityPort option)
    (connect: unit -> SqliteConnection)
    (targets: Map<Guid, Target>)
    (monthKey: string)
    : Async<Result<Map<Guid, Map<string, Money>>, YnabError>> =
    async {
        match ledger with
        | None -> return Ok Map.empty
        | Some _ -> return! periodAssignedForCommand connect targets monthKey
    }

/// Die Faltung eines Monats (budgeting-mz7gg): von der jüngsten Übernahme an oder, ohne Übernahme, von Anfang an
/// (`foldMonth`), nichts ist offen. Ein nicht lesbarer Stream kommt als `LocalReadFailed` mit
/// `MonthStreamUnreadableText`, die Ursache steht im Server-Log.
let private foldOf (connect: unit -> SqliteConnection) (monthKey: string) : Result<MonthFold, YnabError> =
    match onMonthStream connect monthKey (fun _ _ events -> foldMonth events) with
    | Ok fold -> Ok fold
    | Error reason ->
        logReadFailure $"Monats-Stream {monthKey} lesen" reason
        Error (YnabError.LocalReadFailed MonthStreamUnreadableText)

/// Der Monat, auf dem ein Befehl plant (budgeting-mz7gg): BBs Monat aus `loadMonth`, die Faltung (`foldOf`), BB-Pausen
/// und BBs Targets; nichts wird angehängt. Neben dem Monat kommen die gespeicherten BB-Pausen (auch ohne Target,
/// `planPause`). `ledger` ist die Quelle der Ausgaben der Periode für BBs Fehlbetrag (Targets anwenden). `None` plant
/// ohne Fehlbetrag: Verschieben, Zuweisen und Pausieren lesen ihn nicht, ein Lesefehler im Kassenbuch hält sie nicht
/// auf. Ein Fehler beim Lesen kommt außen als `Error`, der Befehl entscheidet nichts.
let private preparedMonthIn
    (ledger: LedgerActivityPort option)
    (connect: unit -> SqliteConnection)
    (loadPaused: string -> Async<Result<Set<Guid>, string>>)
    (destination: WriteDestination)
    (monthKey: string)
    : Async<Result<BudgetMonth * Set<Guid> * YnabMonth, YnabError>> =
    async {
        match! loadMonthOf destination monthKey with
        | Error e -> return Error e
        | Ok raw ->
            match foldOf connect monthKey with
            | Error e -> return Error e
            | Ok fold ->
                match! loadPaused monthKey with
                | Error message -> return Error (YnabError.LocalReadFailed message)
                | Ok paused ->
                    match! loadTargetRulesWith connect monthKey with
                    | Error message -> return Error (YnabError.LocalReadFailed message)
                    | Ok targets ->
                        match! periodActivityIfNeeded ledger targets monthKey with
                        | Error e -> return Error e
                        | Ok activity ->
                            match! periodAssignedIfNeeded ledger connect targets monthKey with
                            | Error e -> return Error e
                            | Ok assigned ->
                                let month = toBudgetMonthWith (Some fold.Categories) activity assigned targets paused raw
                                return Ok (month, paused, raw)
    }

// ============================================
// Vorschau
// ============================================

/// Die in BB wirksam deaktivierten Kategorien für Targets anwenden (budgeting-t7dka, ADR 0088 Punkt 2): selbst
/// deaktivierte und die einer deaktivierten Gruppe nach der Zuordnung im gelesenen Monat `raw` (`effectiveDeactivated`,
/// budgeting-nyx75). Anders als die Budget-Seite (`deactivatedForPage`) ohne bestes Bemühen: ein leeres Set wiese
/// deaktivierten Kategorien Geld zu, deshalb hält ein Lesefehler Vorschau und Anwenden auf.
let private deactivatedForTargets (connect: unit -> SqliteConnection) (raw: YnabMonth) : Async<Result<Set<Guid>, YnabError>> =
    async {
        match! Budgeting.Persistence.loadCategoryLayoutWith connect with
        | Ok layout -> return Ok (effectiveDeactivated layout (monthPlacements raw))
        | Error message -> return Error (YnabError.LocalReadFailed message)
    }

let private planOf (month: BudgetMonth) : Result<TargetPreview, YnabError> =
    match planTargetApplication month with
    | Ok preview -> Ok preview
    // BB lehnt ab, nicht YNAB (budgeting-b5n8q).
    | Error message -> Error (YnabError.RefusedByBb message)

/// Plant Targets anwenden auf `month` ohne die in BB deaktivierten Kategorien (budgeting-t7dka): der gemeinsame
/// Schritt von Vorschau und Anwenden, damit beide dieselben Zeilen ergeben (`chosenLinesIfCurrent`). Bleibt eine
/// deaktivierte Kategorie wegen Aktivität oder Verfügbarem stehen, ist sie markiert und `targetApplicationLines`
/// lässt sie weg. Ein Lesefehler des Zustands hält an (`deactivatedForTargets`).
let private planWithoutDeactivated
    (connect: unit -> SqliteConnection)
    (raw: YnabMonth)
    (month: BudgetMonth)
    : Async<Result<TargetPreview, YnabError>> =
    async {
        match! deactivatedForTargets connect raw with
        | Error e -> return Error e
        | Ok deactivated -> return month |> applyDeactivation deactivated |> planOf
    }

/// Die Vorschau: liest BBs Monat unter der Sperre (`preparedMonthIn`) und plant auf BBs Soll, schreibt nichts. Liest
/// über `connect`. Der Fehlbetrag ist BBs, die Ausgaben der Periode kommen aus `ledger` (budgeting-hbhzf); ist es nicht
/// lesbar, kommt `PeriodActivityUnreadableText` und keine Vorschau. In BB deaktivierte Kategorien fehlen
/// (`deactivatedForTargets`, budgeting-t7dka); ist ihr Zustand nicht lesbar, kommt keine Vorschau. `now` und
/// `currentMonth` braucht die Vorschau nicht mehr, seit die Target-Übernahme entfallen ist (budgeting-tehy1).
let previewIn
    (ledger: LedgerActivityPort)
    (connect: unit -> SqliteConnection)
    (destination: WriteDestination)
    (_now: DateTime)
    (_currentMonth: string)
    (monthKey: string)
    : Async<Result<TargetPreview, YnabError>> =
    MonthGuard.exclusive monthKey (async {
        match! preparedMonthIn (Some ledger) connect (loadPausedCategoriesWith connect) destination monthKey with
        | Error e -> return Error e
        | Ok (month, _, raw) -> return! planWithoutDeactivated connect raw month
    })

// ============================================
// Berichte
// ============================================

/// Die Zeilen einer Anwendung, mit `YnabError` wie die übrigen Fehler dieser Abläufe.
let private loadStates (connect: unit -> SqliteConnection) (applicationId: Guid) : Async<Result<MovementState list, YnabError>> =
    async {
        let! states = loadApplicationWith connect applicationId
        return states |> Result.mapError YnabError.LocalReadFailed
    }

/// Das Ergebnis einer Zeile ohne Ergebnis-Ereignis im Bericht (budgeting-mz7gg): `Written`, denn die Zeile ist mit der
/// Entscheidung in BB geschrieben und nichts bleibt offen.
let private unsent : LineOutcome = Written

let private reportWith
    (connect: unit -> SqliteConnection)
    (applicationId: Guid)
    (monthKey: string)
    (actual: Money option)
    : Async<Result<ApplyReport, YnabError>> =
    async {
        let! states = loadStates connect applicationId
        return
            states
            |> Result.map (fun states ->
                { ApplicationId = string applicationId
                  Month = monthKey
                  Lines =
                    states
                    |> List.map (fun s ->
                        { CategoryId = s.Movement.CategoryId
                          CategoryName = s.Movement.CategoryName
                          OldAssigned = euroOfMilliunits s.Movement.OldAssigned
                          NewAssigned = euroOfMilliunits s.Movement.NewAssigned
                          Outcome = s.Latest |> Option.defaultValue unsent })
                  ActualToBeBudgeted = actual })
    }

/// Der Bericht mit frisch gelesenem Zu verteilen aus BBs Monat (budgeting-mz7gg).
let private reportOf
    (connect: unit -> SqliteConnection)
    (destination: WriteDestination)
    (applicationId: Guid)
    (monthKey: string)
    : Async<Result<ApplyReport, YnabError>> =
    async {
        let! actual =
            async {
                match! loadMonthOf destination monthKey with
                | Ok raw -> return Some raw.ToBeBudgeted
                | Error err ->
                    // Der Bericht kommt trotzdem, nur ohne Zu verteilen; der Grund steht im Log (infrastructure-vp308).
                    logReadFailure "Zu verteilen für den Bericht lesen" (ynabErrorText err)
                    return None
            }
        return! reportWith connect applicationId monthKey actual
    }

// ============================================
// Befehls-Id (ADR 0084 Punkt 8, budgeting-qm5x9)
// ============================================

/// Die Ablehnung, wenn eine Befehls-Id schon zu einem anderen Auftrag festgehalten ist. Der Satz geht an den
/// Nutzer, der technische Grund steht nur im Server-Log (`foreignCommand`).
[<Literal>]
let ForeignCommandText = "Der Auftrag wurde schon anders verarbeitet. Seite neu laden und erneut speichern."

/// Meldet eine fremde Befehls-Id im Server-Log und liefert den Satz für den Nutzer (`ForeignCommandText`).
let private foreignCommand (recorded: EventStore.RecordedEvent) : string =
    eprintfn "Befehls-Id gehört zu einem anderen Auftrag: festgehalten mit Ereignis %O (%s)" recorded.EventId recorded.EventType
    ForeignCommandText

/// Das Ereignis, mit dem die Befehls-Id festgehalten ist, oder `None`. Liest über `connect`.
let private findCommand (connect: unit -> SqliteConnection) (commandId: Guid) : Async<EventStore.RecordedEvent option> =
    async {
        use conn = connect ()
        return EventStore.tryProcessedCommandOn conn commandId
    }

/// Die Kategorien eines Entscheidungs- oder Pause-Ereignisses, bei einer Verschiebung erst die Quelle, dann das Ziel.
let private categoriesOf (event: BudgetEvent) : Guid list =
    match event with
    | BudgetEvent.AssignmentChangedInBb change -> change.Lines |> List.map (fun l -> l.CategoryId)
    | BudgetEvent.MoneyMoved move -> [ move.From.CategoryId; move.To.CategoryId ]
    | BudgetEvent.TargetsApplied application -> application.Lines |> List.map (fun l -> l.CategoryId)
    | BudgetEvent.TargetPaused pause
    | BudgetEvent.TargetPauseLifted pause -> [ pause.CategoryId ]
    | _ -> []

/// Gehört das festgehaltene Ereignis zum Auftrag: Kontext `budgeting`, Monats-Stream des Auftrags, einer der
/// erwarteten Typen und, wenn `expectedCategories` sie nennt, dieselben Kategorien in derselben Reihenfolge?
/// Targets anwenden nennt keine, sein Auftrag ist der ganze Monat.
let private belongsTo
    (monthKey: string)
    (expectedTypes: string list)
    (expectedCategories: Guid list option)
    (recorded: EventStore.RecordedEvent)
    : bool =
    let monthStream = monthIdOf monthKey |> Result.toOption |> Option.map (MonthStream >> streamIdOf)
    let sameCategories () =
        match expectedCategories with
        | None -> true
        | Some expected ->
            match decodePayload recorded.EventType recorded.SchemaVersion recorded.Payload with
            | Ok event -> categoriesOf event = expected
            | Error message -> failwith $"Ereignis {recorded.EventId} der Befehls-Id nicht lesbar: {message}"
    recorded.Context = Context
    && Some recorded.StreamId = monthStream
    && List.contains recorded.EventType expectedTypes
    && sameCategories ()

/// Unter der Sperre vor allem anderen: Ist die Befehls-Id festgehalten, kommt die Antwort aus `answer`, ohne
/// den Monat zu lesen und ohne etwas anzuhängen. Sonst läuft `fresh`.
let private onceFor
    (connect: unit -> SqliteConnection)
    (commandId: Guid option)
    (answer: EventStore.RecordedEvent -> Async<'r>)
    (fresh: Async<'r>)
    : Async<'r> =
    async {
        match commandId with
        | None -> return! fresh
        | Some id ->
            match! findCommand connect id with
            | Some recorded -> return! answer recorded
            | None -> return! fresh
    }

/// Das Anhängen meldete die Befehls-Id trotz Vorabprüfung als festgehalten (Netz der Transaktion, etwa
/// dieselbe Id in zwei Monaten): die Antwort auf demselben Weg aus dem Stream. Fehlt ihr Ereignis, sind
/// `processed_commands` und `events` uneins.
let private answerAgain
    (connect: unit -> SqliteConnection)
    (commandId: Guid)
    (answer: EventStore.RecordedEvent -> Async<'r>)
    : Async<'r> =
    async {
        match! findCommand connect commandId with
        | Some recorded -> return! answer recorded
        | None -> return failwith $"Befehls-Id {commandId} als festgehalten gemeldet, ihr Ereignis fehlt"
    }

/// Die Typen des Entscheidungsereignisses, das ein Verschieben festhält, nach seiner Herkunft (`moveOriginOf`).
let private moveEventTypes (request: MoveRequest) : string list =
    [ EventTypes.decisionOf (moveOriginOf request) ]

/// Die Kategorie-Seiten eines Verschiebens, erst die Quelle, dann das Ziel.
let private moveCategories (request: MoveRequest) : Guid list =
    [ request.Source; request.Target ]
    |> List.choose (fun side ->
        match side with
        | CategorySide id -> Some id
        | ToBeBudgetedSide -> None)

/// Der Bericht der festgehaltenen Entscheidung, oder `None`, wenn sie nicht zum Auftrag gehört (`belongsTo`).
/// Eine Wiederholung trägt Zu verteilen nicht: die erste Antwort las es neu.
let private storedReport
    (connect: unit -> SqliteConnection)
    (monthKey: string)
    (expectedTypes: string list)
    (expectedCategories: Guid list option)
    (recorded: EventStore.RecordedEvent)
    : Async<Result<ApplyReport, YnabError> option> =
    async {
        if belongsTo monthKey expectedTypes expectedCategories recorded then
            let! report = reportWith connect recorded.EventId monthKey None
            return Some report
        else
            return None
    }

/// Die Antwort auf eine Wiederholung von Verschieben und Zuweisen: der Bericht der festgehaltenen
/// Entscheidung, eine fremde Id als innerer `Error`.
let private decisionAnswer
    (connect: unit -> SqliteConnection)
    (monthKey: string)
    (expectedTypes: string list)
    (expectedCategories: Guid list)
    (recorded: EventStore.RecordedEvent)
    : Async<Result<Result<ApplyReport, string>, YnabError>> =
    async {
        match! storedReport connect monthKey expectedTypes (Some expectedCategories) recorded with
        | Some report -> return report |> Result.map Ok
        | None -> return Ok (Error (foreignCommand recorded))
    }

// ============================================
// Übernehmen
// ============================================

/// Übernehmen. Unter der Monats-Sperre: BBs Monat neu lesen und mit der gezeigten Vorschau vergleichen. Weicht etwas
/// ab, wird nichts geschrieben und die frische Vorschau zurückgegeben. Sonst hält es die Entscheidung in BB fest, und
/// der Bericht liest Zu verteilen aus BBs Monat. Geplant wird mit BBs Fehlbetrag, die Ausgaben der Periode kommen aus
/// `ledger` (budgeting-hbhzf); ist es nicht lesbar, wird mit `PeriodActivityUnreadableText` abgelehnt: keine
/// Entscheidung festgehalten. In BB deaktivierte Kategorien bekommen nichts (budgeting-t7dka); ist ihr Zustand nicht
/// lesbar, wird abgelehnt wie bei einem unlesbaren Kassenbuch.
let applyIn
    (ledger: LedgerActivityPort)
    (connect: unit -> SqliteConnection)
    (destination: WriteDestination)
    (now: DateTime)
    (_currentMonth: string)
    (monthKey: string)
    (shown: TargetPreview)
    : Async<Result<ApplyResult, YnabError>> =
    // Eine fremde Id kommt hier außen als `RefusedByBb`: `ApplyResult` hat keinen Fall für eine Ablehnung, BB
    // lehnt in diesem Ablauf wie bei `plan` über den äußeren Fehler ab.
    let answer (recorded: EventStore.RecordedEvent) =
        async {
            match! storedReport connect monthKey [ EventTypes.decisionOf TargetsApplied ] None recorded with
            | Some report -> return report |> Result.map Applied
            | None -> return Error (YnabError.RefusedByBb (foreignCommand recorded))
        }
    MonthGuard.exclusive monthKey (onceFor connect shown.CommandId answer (async {
        match! preparedMonthIn (Some ledger) connect (loadPausedCategoriesWith connect) destination monthKey with
        | Error e -> return Error e
        | Ok (month, _, raw) ->
            // In BB deaktivierte Kategorien bekommen kein Geld über Targets (budgeting-t7dka), auch nicht die einer
            // deaktivierten Gruppe (budgeting-nyx75).
            match! planWithoutDeactivated connect raw month with
            | Error e -> return Error e
            | Ok fresh ->
                match chosenLinesIfCurrent shown fresh with
                | None -> return Ok (PreviewChanged fresh)
                | Some chosen ->
                    // Nur die gewählten Zeilen (budgeting-m3x7f); abgewählte werden nicht geschrieben.
                    let lines =
                        chosen
                        |> List.map (fun l ->
                            { CategoryId = l.CategoryId
                              CategoryName = l.CategoryName
                              OldAssigned = toMilliunits l.OldAssigned
                              NewAssigned = toMilliunits l.NewAssigned })
                    let skipped : SkippedPausedLine list =
                        fresh.Skipped
                        |> List.map (fun s ->
                            { CategoryId = s.CategoryId
                              CategoryName = s.CategoryName
                              Underfunded = toMilliunits s.Underfunded })
                    match! recordDecisionWith connect shown.CommandId now fresh.Month TargetsApplied lines skipped [] with
                    | CommandAlreadyProcessed (id, _) -> return! answerAgain connect id answer
                    | Recorded decision ->
                        let! report = reportOf connect destination decision.ApplicationId fresh.Month
                        return report |> Result.map Applied
    }))

// ============================================
// Verschieben (budgeting-afd8h, ADR 0069)
// ============================================

/// Hält den Plan als eine Entscheidung in BB fest (eine Transaktion, gemeinsame `ApplicationId`). Der Bericht liest
/// Zu verteilen nicht neu, die Seite lädt den Monat ohnehin.
let private recordPlan
    (connect: unit -> SqliteConnection)
    (now: DateTime)
    (monthKey: string)
    (commandId: Guid option)
    (answer: EventStore.RecordedEvent -> Async<Result<Result<ApplyReport, string>, YnabError>>)
    (plan: MovePlan)
    : Async<Result<Result<ApplyReport, string>, YnabError>> =
    async {
        let lines =
            plan.Lines
            |> List.map (fun l ->
                { CategoryId = l.CategoryId
                  CategoryName = l.CategoryName
                  OldAssigned = toMilliunits l.OldAssigned
                  NewAssigned = toMilliunits l.NewAssigned })
        match! recordDecisionWith connect commandId now monthKey plan.Origin lines [] [] with
        | CommandAlreadyProcessed (id, _) -> return! answerAgain connect id answer
        | Recorded decision ->
            let! report = reportWith connect decision.ApplicationId monthKey None
            return report |> Result.map Ok
    }

/// Verschieben oder Zuweisen von Zu verteilen. Unter der Monats-Sperre: BBs Monat frisch lesen, relativ dazu planen und
/// die Bewegungen in BB festhalten (eine Transaktion, gemeinsame `ApplicationId`). Außen `Error`: der Monat war nicht
/// lesbar. Innen `Error`: der Auftrag ist abgelehnt. In beiden Fällen ist nichts geschrieben. Der Bericht liest Zu
/// verteilen nicht neu, weil die Seite den Monat ohnehin neu lädt.
let moveMoneyIn
    (connect: unit -> SqliteConnection)
    (destination: WriteDestination)
    (now: DateTime)
    (_currentMonth: string)
    (monthKey: string)
    (request: MoveRequest)
    : Async<Result<Result<ApplyReport, string>, YnabError>> =
    let answer = decisionAnswer connect monthKey (moveEventTypes request) (moveCategories request)
    MonthGuard.exclusive monthKey (onceFor connect request.CommandId answer (async {
        match! preparedMonthIn None connect (loadPausedCategoriesWith connect) destination monthKey with
        | Error e -> return Error e
        | Ok (month, _, _) ->
            match planMove month request with
            | Error message -> return Ok (Error message)
            | Ok plan -> return! recordPlan connect now monthKey request.CommandId answer plan
    }))

/// Zuweisen (ADR 0078): setzt das Zugewiesen absolut. Wie `moveMoneyIn` unter der Monats-Sperre und mit denselben
/// Fehlerwegen. Der gelesene Wert ist der alte, ein Vergleich mit dem gezeigten Stand findet nicht statt. Steht BB schon
/// auf dem Wert, entsteht nichts: Der Bericht hat keine Zeilen, und `Guid.Empty` sagt, dass es keine Anwendung gibt.
let assignMoneyIn
    (connect: unit -> SqliteConnection)
    (destination: WriteDestination)
    (now: DateTime)
    (_currentMonth: string)
    (monthKey: string)
    (request: AssignRequest)
    : Async<Result<Result<ApplyReport, string>, YnabError>> =
    let answer = decisionAnswer connect monthKey [ EventTypes.decisionOf MoneyAssigned ] [ request.CategoryId ]
    MonthGuard.exclusive monthKey (onceFor connect request.CommandId answer (async {
        match! preparedMonthIn None connect (loadPausedCategoriesWith connect) destination monthKey with
        | Error e -> return Error e
        | Ok (month, _, _) ->
            match planAssign month request with
            | Error message -> return Ok (Error message)
            | Ok None ->
                let unchanged =
                    { ApplicationId = string Guid.Empty
                      Month = monthKey
                      Lines = []
                      ActualToBeBudgeted = None }
                return Ok (Ok unchanged)
            | Ok (Some plan) -> return! recordPlan connect now monthKey request.CommandId answer plan
    }))

// ============================================
// Ausgleichen (budgeting-q8m4z, ADR 0104)
// ============================================

/// Ist das festgehaltene Ereignis derselbe Lauf (ADR 0104 Punkt 7): dieselben Kategorien in derselben
/// Reihenfolge und dieselbe Richtung? Nach Zu verteilen sinkt jede Kategorie, aus Zu verteilen steigt jede.
let private sameRun (direction: AssignDirection) (categories: Guid list) (event: BudgetEvent) : bool =
    match event with
    | BudgetEvent.AssignmentChangedInBb change ->
        categoriesOf event = categories
        && change.Lines
           |> List.forall (fun l ->
               match direction with
               | ToToBeBudgeted -> l.Assigned < l.PreviousAssigned
               | FromToBeBudgeted -> l.Assigned > l.PreviousAssigned)
    | _ -> false

/// Ausgleichen und sein Rückgängig: mehrere Zuweisungen mit Gegenseite Zu verteilen in einem Befehl. Unter der
/// Monats-Sperre ein frisches Lesen, relativ dazu planen (`planAssignMany`), eine Entscheidung
/// `AssignmentChangedInBb` mit allen Zeilen (`recordPlan`). Außen `Error`: der Monat war nicht lesbar. Innen `Error`:
/// der Auftrag ist abgelehnt. In beiden Fällen ist nichts geschrieben. Eine Wiederholung mit derselben Id antwortet aus
/// dem Stream; gehört die Id zu anderen Kategorien oder der anderen Richtung, ist sie fremd. Der Bericht liest Zu
/// verteilen nicht neu, die Seite lädt den Monat ohnehin.
let assignManyIn
    (connect: unit -> SqliteConnection)
    (destination: WriteDestination)
    (now: DateTime)
    (_currentMonth: string)
    (monthKey: string)
    (request: AssignManyRequest)
    : Async<Result<Result<ApplyReport, string>, YnabError>> =
    let categories = request.Lines |> List.map (fun l -> l.CategoryId)
    // Kontext, Monat und Typ wie bei Zuweisen, dann ein Dekodieren für Kategorien und Richtung. Ein
    // unlesbares Ereignis wirft wie in `belongsTo`.
    let answer (recorded: EventStore.RecordedEvent) =
        async {
            let ours =
                belongsTo monthKey [ EventTypes.decisionOf MoneyAssigned ] None recorded
                && (match decodePayload recorded.EventType recorded.SchemaVersion recorded.Payload with
                    | Ok event -> sameRun request.Direction categories event
                    | Error message -> failwith $"Ereignis {recorded.EventId} der Befehls-Id nicht lesbar: {message}")
            if ours then
                let! report = reportWith connect recorded.EventId monthKey None
                return report |> Result.map Ok
            else
                return Ok (Error (foreignCommand recorded))
        }
    MonthGuard.exclusive monthKey (onceFor connect request.CommandId answer (async {
        match! preparedMonthIn None connect (loadPausedCategoriesWith connect) destination monthKey with
        | Error e -> return Error e
        | Ok (month, _, _) ->
            match planAssignMany month request with
            | Error message -> return Ok (Error message)
            | Ok plan -> return! recordPlan connect now monthKey request.CommandId answer plan
    }))

// ============================================
// Target pausieren (budgeting-t6p8z, ADR 0073, ADR 0079)
// ============================================

/// Target pausieren oder die Pause aufheben. Ein vergangener Monat wird vor allem anderen abgelehnt. Sonst unter der
/// Sperre je Monat wie Targets anwenden: BBs Monat frisch lesen, planen (`planPause`) und höchstens ein Ereignis
/// anhängen. Außen `Error`: der Monat war nicht lesbar. Innen `Error`: abgelehnt. In beiden Fällen ist nichts
/// geschrieben. `currentMonth` ist der laufende Monat ("YYYY-MM-01").
let setTargetPauseIn
    (connect: unit -> SqliteConnection)
    (loadPaused: string -> Async<Result<Set<Guid>, string>>)
    (destination: WriteDestination)
    (now: DateTime)
    (currentMonth: string)
    (monthKey: string)
    (request: TargetPauseRequest)
    : Async<Result<Result<PauseSource option, string>, YnabError>> =
    if not (targetsAllowed (monthKind currentMonth monthKey)) then
        async { return Ok (Error PausePastMonthText) }
    else
        // Eine Wiederholung antwortet aus dem Ereignis.
        let expected, answered =
            match request.Intent with
            | PauseTarget -> EventTypes.paused, Some PausedInBb
            | LiftPause -> EventTypes.pauseLifted, None
        let answer (recorded: EventStore.RecordedEvent) =
            async {
                if belongsTo monthKey [ expected ] (Some [ request.CategoryId ]) recorded then return Ok (Ok answered)
                else return Ok (Error (foreignCommand recorded))
            }
        MonthGuard.exclusive monthKey (onceFor connect request.CommandId answer (async {
            match! preparedMonthIn None connect loadPaused destination monthKey with
            | Error e -> return Error e
            | Ok (month, pausedInBbRaw, _) ->
                match planPause month pausedInBbRaw request with
                | Error message -> return Ok (Error message)
                | Ok plan ->
                    match plan.Event with
                    | Some event ->
                        match! recordPauseWith connect request.CommandId now monthKey plan.Category.Id plan.Category.Name event with
                        | CommandAlreadyProcessed (id, _) -> return! answerAgain connect id answer
                        | Recorded _ -> return Ok (Ok plan.After)
                    | None -> return Ok (Ok plan.After)
        }))

// ============================================
// Target ändern und entfernen (budgeting-k8wq3, ADR 0080, budgeting-eh8xe)
// ============================================

/// Die Antwort aus einem festgehaltenen `TargetSet` oder `TargetRemoved`: die Regel danach, `None` nach dem
/// Entfernen. Ein anderes Ereignis oder ein anderer Stream gehört nicht zum Auftrag (`ForeignCommandText`).
let private storedTargetAnswer
    (categoryId: Guid)
    (recorded: EventStore.RecordedEvent)
    : Result<TargetChangeResult, string> =
    if recorded.Context <> Context || recorded.StreamId <> streamIdOf (TargetStream categoryId) then
        Error (foreignCommand recorded)
    else
        match decodePayload recorded.EventType recorded.SchemaVersion recorded.Payload with
        | Ok (BudgetEvent.TargetSet p) -> Ok (TargetWritten (Some p.Rule))
        | Ok (BudgetEvent.TargetRemoved _) -> Ok (TargetWritten None)
        | Ok _ -> Error (foreignCommand recorded)
        | Error message -> failwith $"Ereignis {recorded.EventId} der Befehls-Id nicht lesbar: {message}"

/// Die Meldung, wenn sich eine Target-Änderung nicht festhalten ließ. Die Ursache bleibt im Server-Log.
[<Literal>]
let TargetChangeNotRecordedText = "Target nicht gespeichert: BB konnte die Änderung nicht festhalten."

/// Target anlegen, ändern, die Art wechseln oder entfernen (ADR 0080 mit Nachtrag ADR 0084, budgeting-eh8xe), nur in
/// BB. Außerhalb des laufenden Monats wird vor allem anderen abgelehnt. Sonst unter `TargetGuard`: zuerst die
/// Befehls-Id (eine Wiederholung antwortet aus dem festgehaltenen Ereignis und hängt nichts an), dann BBs Stand aus dem
/// Target-Stream falten und gegen das gezeigte Target planen (`planTargetChange`). Weicht es ab, hängt nichts an und
/// die Antwort trägt BBs Stand (`TargetChangedMeanwhile`). Sonst höchstens ein Ereignis: `TargetSet` mit der
/// vollständigen Regel, gültig ab dem laufenden Monat, oder `TargetRemoved`. Außen `Error`: BBs Stand war nicht lesbar
/// (`LocalReadFailed`) oder das Ereignis ließ sich nicht festhalten (`LocalWriteFailed`). Innen `Error`: abgelehnt.
/// `currentMonth` ist der laufende Monat ("YYYY-MM-01"), `now` stempelt die Ereignisse.
let changeTargetIn
    (connect: unit -> SqliteConnection)
    (now: DateTime)
    (currentMonth: string)
    (monthKey: string)
    (request: TargetChangeRequest)
    : Async<Result<Result<TargetChangeResult, string>, YnabError>> =
    match monthIdOf monthKey with
    | Ok monthId when targetEditAllowed (monthKind currentMonth monthKey) ->
        let answer (recorded: EventStore.RecordedEvent) = async { return Ok (storedTargetAnswer request.CategoryId recorded) }
        TargetGuard.exclusive request.CategoryId (
            onceFor connect request.CommandId answer (async {
                let stream =
                    try
                        use conn = connect ()
                        loadTargetStreamOn conn request.CategoryId
                    with ex ->
                        Error ex.Message
                match stream with
                | Error reason ->
                    logReadFailure "Target-Stream lesen" reason
                    return Error (YnabError.LocalReadFailed TargetRulesUnreadableText)
                | Ok events ->
                    // Hält das Ereignis fest; scheitert das Anhängen, kommt ein sauberer Fehler, nichts ist angehängt.
                    let record (event: BudgetEvent) (after: Target option) =
                        async {
                            let recorded =
                                try
                                    use conn = connect ()
                                    Ok (recordTargetChangeOn conn request.CommandId now request.CategoryId event)
                                with ex ->
                                    Error ex.Message
                            match recorded with
                            | Error reason ->
                                logReadFailure "Target-Änderung festhalten" reason
                                return Error (YnabError.LocalWriteFailed TargetChangeNotRecordedText)
                            | Ok (CommandAlreadyProcessed (id, _)) -> return! answerAgain connect id answer
                            | Ok (Recorded _) -> return Ok (Ok (TargetWritten after))
                        }
                    match planTargetChange (monthKeyOfId monthId) (ruleAt monthId events) request with
                    | Error message -> return Ok (Error message)
                    | Ok (TargetUnchanged current) -> return Ok (Ok (TargetWritten current))
                    | Ok (ShownOutdated current) -> return Ok (Ok (TargetChangedMeanwhile current))
                    | Ok (SetRule rule) -> return! record (BudgetEvent.TargetSet { Rule = rule; EffectiveFrom = monthId }) (Some rule)
                    | Ok RemoveRule -> return! record (BudgetEvent.TargetRemoved { EffectiveFrom = monthId }) None
            })
        )
    | _ -> async { return Ok (Error (targetMonthRefusalText request)) }

// ============================================
// Leiste Monatserster ausblenden (budgeting-m3x7f)
// ============================================

/// Die Meldung, wenn sich das Ausblenden nicht speichern ließ. Die Ursache steht im Server-Log.
[<Literal>]
let MonthStartNotHiddenText = "Ausblenden nicht gespeichert."

/// Blendet die Leiste Monatserster für den Monat ("YYYY-MM-01", schon geprüft) aus. Zustand, kein Ereignis (ADR 0083).
/// Schreibt über `connect`, `now` stempelt den Zeitpunkt (UTC). Ein zweites Ausblenden ändert nichts. Scheitert das
/// Schreiben, steht die Ursache im Server-Log und der Aufrufer bekommt `MonthStartNotHiddenText`.
let hideMonthStartWith (connect: unit -> SqliteConnection) (now: DateTime) (month: string) : Async<Result<unit, string>> =
    async {
        try
            use conn = connect ()
            hideMonthStartOn conn month now
            return Ok ()
        with ex ->
            eprintfn "Leiste Monatserster: Ausblenden für %s nicht gespeichert (%s)" month ex.Message
            return Error MonthStartNotHiddenText
    }
