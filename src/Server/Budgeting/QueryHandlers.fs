/// Abfragen des Budgets (budgeting-g8s3w, ADR 0074). Sie lesen nur BBs Datenbank (budgeting-tehy1, ADR 0119); die
/// Befehle in `CommandHandlers` brauchen den Rahmen nicht und bleiben davon unberührt.
module Server.Budgeting.QueryHandlers

open System
open Shared.Domain
open Shared.Budgeting
open Server.Budgeting.Domain

/// Die Ursache eines Lesefehlers bleibt im Server-Log, der Client bekommt nur den Text der Meldung.
let private logReadFailure (what: string) (ex: exn) : unit =
    Budgeting.Persistence.logReadFailure what ex.Message

/// Der Tag der ersten Buchung im Kassenbuch für das Lesen eines Monats, einmal je Seitenaufruf für Ausgaben der
/// Periode und Aktivität. Ist das Kassenbuch nicht lesbar, steht der Grund im Server-Log und es kommt `Error`: beide
/// fallen dann zurück wie bei einem Lesefehler ihrer eigenen Abfrage.
let private firstEntryForPage (ledger: CommandHandlers.LedgerActivityPort) : Async<Result<DateTime option, unit>> =
    async {
        try
            let! first = ledger.LoadFirstEntryDate ()
            return Ok first
        with ex ->
            Budgeting.Persistence.logBestEffortFailure "Erste Buchung aus dem Kassenbuch lesen" ex.Message
            return Error ()
    }

/// Die Ausgaben der Periode für das Lesen eines Monats. Scheitert das Kassenbuch, steht der Grund im Server-Log
/// und es kommen keine Ausgaben (`Some Map.empty`): Targets mit Periodenmonaten sind dann "nicht gerechnet" und
/// tragen keinen Fehlbetrag, alle anderen rechnen weiter; das Lesen scheitert nicht (budgeting-hbhzf, Review).
let private periodActivityForPage
    (ledger: CommandHandlers.LedgerActivityPort)
    (first: Result<DateTime option, unit>)
    (targets: Map<Guid, Target>)
    (monthKey: string)
    : Async<Map<Guid, Map<string, Money>> option> =
    async {
        match first with
        | Error () -> return Some Map.empty
        | Ok first ->
            try
                let! activity = CommandHandlers.loadPeriodActivityAfter ledger first targets monthKey
                return Some activity
            with ex ->
                Budgeting.Persistence.logBestEffortFailure $"Ausgaben der Periode {monthKey} aus dem Kassenbuch lesen" ex.Message
                return Some Map.empty
    }

/// Das Zugewiesen der Periodenmonate für „Zurücklegen“ beim Lesen eines Monats (budgeting-m4r3z,
/// `CommandHandlers.loadPeriodAssigned`). Scheitert das Lesen, steht der Grund im
/// Server-Log und es kommt `Map.empty`: diese Targets sind dann "nicht gerechnet" (`PeriodAssignedMissingText`), alle
/// anderen rechnen weiter; das Lesen scheitert nicht. Wie `periodActivityForPage`.
let private periodAssignedForPage
    (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection)
    (targets: Map<Guid, Target>)
    (monthKey: string)
    : Async<Map<Guid, Map<string, Money>>> =
    async {
        match! CommandHandlers.loadPeriodAssigned connect targets monthKey with
        | Ok assigned -> return assigned
        | Error reason ->
            Budgeting.Persistence.logBestEffortFailure $"Zuweisungen der Periode {monthKey} lesen" reason
            return Map.empty
    }

/// Die in BB wirksam deaktivierten Kategorien für das Lesen eines Monats (budgeting-sn2sn): selbst deaktivierte und
/// die einer deaktivierten Gruppe nach der Zuordnung im Monat `raw` (`effectiveDeactivated`, budgeting-nyx75). Ist
/// BBs Zustand nicht lesbar, gilt keine als deaktiviert: die Liste zeigt dann eine zu viel, aber kein Geld wird
/// unsichtbar. Der Grund steht im Server-Log.
let private deactivatedForPage (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection) (raw: YnabMonth) : Async<Set<Guid>> =
    async {
        match! Budgeting.Persistence.loadCategoryLayoutWith connect with
        | Ok layout -> return effectiveDeactivated layout (monthPlacements raw)
        | Error _ -> return Set.empty
    }

/// Die Aktivität des Monats für die Seite (ADR 0101 Punkt 2, `monthActivity`): aus dem Kassenbuch ab dessen erster
/// Buchung, davor aus dem Stand. Ist das Kassenbuch nicht lesbar, gilt die Aktivität des Stands und der Grund steht
/// im Server-Log; das Lesen scheitert nicht.
let private monthActivityForPage
    (ledger: CommandHandlers.LedgerActivityPort)
    (first: Result<DateTime option, unit>)
    (snapshot: YnabMonth)
    : Async<Map<Guid, Money>> =
    async {
        match first with
        | Error () -> return monthActivity None Map.empty snapshot
        | Ok first ->
            try
                if ledgerCoversMonth first snapshot.Month then
                    let day = DateTime.ParseExact(snapshot.Month, "yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture)
                    let! sums = ledger.LoadMonthlyActivity (snapshot.Categories |> List.map (fun c -> c.Id)) [ day ]
                    let ofMonth =
                        sums
                        |> Map.map (fun _ rows -> rows |> List.filter (fun (d, _) -> d = day) |> List.map snd)
                        |> Map.filter (fun _ rows -> not (List.isEmpty rows))
                        |> Map.map (fun _ rows -> rows |> List.reduce (fun a b -> { a with Amount = a.Amount + b.Amount }))
                    return monthActivity first ofMonth snapshot
                else
                    return monthActivity first Map.empty snapshot
            with ex ->
                Budgeting.Persistence.logBestEffortFailure $"Aktivität {snapshot.Month} aus dem Kassenbuch lesen" ex.Message
                return monthActivity None Map.empty snapshot
    }

/// Die Faltung des Monats aus BBs Ereignissen (`Assignments.foldMonth`, nichts offen). Ist der Stream nicht lesbar,
/// steht der Grund im Log und es kommt `None`: die Seite zeigt dann das Zugewiesen aus dem Monat `raw`.
let private foldForPage (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection) (monthKey: string) : Map<Guid, AssignmentState> option =
    let loaded =
        try
            use conn = connect ()
            Budgeting.Persistence.loadMonthEventsOn conn monthKey
        with ex ->
            Error ex.Message
    match loaded with
    | Ok events -> Some (Assignments.foldMonth events).Categories
    | Error reason ->
        Budgeting.Persistence.logBestEffortFailure $"Monats-Stream {monthKey} lesen" reason
        None

/// Die Quellen von BBs Kette ab dem Anker (budgeting-q2h9k, ADR 0107 Punkt 5), als Funktionswerte ohne Logik.
/// Angeschlossen in `runningChainPortTimedWith`, in der Produktion `Api.liveRunningChainPort` und je Anfrage gemessen
/// `Api.timedBbChainSource` (budgeting-j0n8b).
type RunningChainPort = {
    /// Der Anker, der gilt (`Persistence.loadLatestAnchorWith`).
    LoadAnchor: unit -> Async<Result<BudgetAnchor option, string>>
    /// Die heutigen Summen bis zum Ankermonat (`anchorTotalsWith`): Monat, Kategorien, Inflow-Kategorie, `internal`.
    LoadTotals: string -> Guid list -> Guid -> Set<Guid> -> Async<Result<AnchorTotals, string>>
    /// BBs Eingaben je Monat (`bbMonthsWith`): Monate, Kategorien.
    LoadBbMonths: string list -> Guid list -> Async<Result<Map<string, BbMonth>, string>>
    /// Die Zahl der Buchungen ohne Kategorie je Monat (`LedgerInputPort.UncategorizedCountByMonth`, budgeting-hv4t8).
    LoadUncategorizedCounts: string list -> Async<Result<Map<string, int>, string>>
}

/// Die Kette für das Lesen eines Monats: die Quellen und der laufende Monat ("YYYY-MM-01", Berliner
/// Kalendermonat), der das Kettenende BB mitbestimmt.
type RunningChainSource = {
    Port: RunningChainPort
    CurrentMonth: string
}

/// Rechnet BBs Kette ab dem jüngsten Anker bis zum Kettenende BB für den Monat `raw` (Gerüst des gezeigten
/// Monats aus BBs Kategorienliste, er liefert die `internal`-Kategorien). Startwert ist `balanceOfAnchor` mit den heutigen Summen, damit eine
/// nach dem Lesen des Ankers kategorisierte oder gebuchte Buchung sofort mitzählt. `Ok None` ohne Anker und für einen
/// Monat bis einschließlich des Ankermonats. Liest nur die Datenbank und schreibt nichts. Ein Fehler kommt als `Error`, eine Ausnahme mit Typ, Meldung und Stack: Sie
/// kommt aus der reinen Rechnung, und der Aufrufer schreibt den Text ins Server-Log.
let private loadRunningChain
    (source: RunningChainSource)
    (raw: YnabMonth)
    : Async<Result<RunningChain option, string>> =
    async {
        try
            match! source.Port.LoadAnchor () with
            | Error cause -> return Error cause
            | Ok None -> return Ok None
            // Bis einschließlich des Ankermonats rechnet BB nichts. Doppelt gesichert: auch `chainStepOf` liefert für
            // diese Monate keinen Wert.
            | Ok (Some anchor) when anchor.Month >= raw.Month -> return Ok None
            | Ok (Some anchor) ->
                let internalIds = raw.Categories |> List.filter (fun c -> c.Internal) |> List.map (fun c -> c.Id) |> Set.ofList
                // Dieselben Kategorien wie beim Festhalten der Bezugssummen des Ankers, sonst zählte eine Differenz, die
                // nur aus der Auswahl kommt.
                let anchored = anchor.Categories |> List.map (fun c -> c.Id)
                match! source.Port.LoadTotals anchor.Month anchored anchor.InflowCategoryId internalIds with
                | Error cause -> return Error cause
                | Ok totals ->
                    let months = runningChainMonths anchor.Month source.CurrentMonth raw.Month
                    let categoryIds =
                        anchor.InflowCategoryId :: anchored @ (raw.Categories |> List.map (fun c -> c.Id)) |> List.distinct
                    match! source.Port.LoadBbMonths months categoryIds with
                    | Error cause -> return Error cause
                    | Ok bbMonths ->
                        let inputs =
                            months
                            |> List.choose (fun m -> bbMonths |> Map.tryFind m)
                            |> List.map (inputsOfBbMonthFor anchor.InflowCategoryId internalIds)
                        let chain = runningChain source.CurrentMonth raw.Month (balanceOfAnchor anchor totals) inputs
                        return Ok (Some chain)
        with ex ->
            return Error (string ex)
    }

// ============================================
// BBs Monat aus Kette und Kategorienliste (budgeting-mz7gg, ADR 0107 Nachtrag Stufe 2)
// ============================================

/// Der Gruppenname einer Kategorie, deren Gruppe BBs Kategorienliste nicht kennt.
[<Literal>]
let private UngroupedName = "Ohne Gruppe"

/// Die Kategorien aus BBs Kategorienliste in der Form eines YNAB-Monats ohne Beträge (budgeting-mz7gg, ADR 0111 Punkt 3
/// und 5): Name, Gruppe mit Name und Id, gelöscht wie in der Liste, `internal` für jede Art außer `Normal`. Das Merkmal
/// „ausgeblendet“ aus YNAB zählt nicht mehr (budgeting-tehy1). Kategorien ohne bekannte Gruppe stehen unter „Ohne
/// Gruppe“. Rein.
let listedMonthCategories (list: CategoryList.CategoryList) : YnabMonthCategory list =
    let zero = euroOfMilliunits 0L
    let ofListed (groupName: string) (groupId: Guid option) (c: CategoryList.ListedCategory) : YnabMonthCategory =
        let (YnabCategoryId id) = c.Id
        { Id = id
          Name = c.Name
          GroupName = groupName
          GroupId = groupId
          Assigned = zero
          Activity = zero
          Available = zero
          Target = None
          Hidden = false
          Deleted = c.DeletedInYnab
          Internal = (c.Kind <> CategoryList.Normal) }
    (list.Groups |> List.collect (fun g -> g.Categories |> List.map (ofListed g.Group.Name (Some g.Group.Id))))
    @ (list.Ungrouped |> List.map (ofListed UngroupedName None))

/// Die Kategorien eines Monats nach dem Ankermonat: aus BBs Kategorienliste (`listedMonthCategories`). Eine leere
/// Liste ergibt keine Kategorien, eine nicht lesbare ist ein `Error`.
let private monthCategoriesWith
    (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection)
    : Async<Result<YnabMonthCategory list, string>> =
    async {
        let! loaded = CategoryList.loadWith connect
        return loaded |> Result.map listedMonthCategories
    }

/// BBs Monat nach dem Ankermonat aus der Kette (`bbMonthWith`): der Monat in der Form eines YNAB-Monats, dazu die
/// Überziehung des Monats O(M) und des Vormonats O(M−1) aus der Kette (budgeting-v7r2k, `overspentByBb`), je in
/// Milliunits, negativ oder 0, und ihre Teile (budgeting-hv4t8).
type BbChainMonth = {
    ChainMonth: YnabMonth
    MonthOverspent: int64
    PreviousMonthOverspent: int64
    /// Die Teile von `MonthOverspent` (budgeting-hv4t8, `overspentPartsByBb`).
    MonthParts: OverspentParts
    /// Die Teile von `PreviousMonthOverspent`.
    PreviousParts: OverspentParts
}

/// Trägt die Überziehungen aus BBs Kette und ihre Teile in den Monat der Seite ein (budgeting-v7r2k, budgeting-hv4t8),
/// für den Knopf zur Überziehung im Kopf. Rein.
let private withOverspent (found: BbChainMonth) (month: BudgetMonth) : BudgetMonth =
    { month with
        MonthOverspent = Some (euroOfMilliunits found.MonthOverspent)
        PreviousMonthOverspent = Some (euroOfMilliunits found.PreviousMonthOverspent)
        MonthOverspentParts = Some found.MonthParts
        PreviousMonthOverspentParts = Some found.PreviousParts }

/// BBs Kette ab dem Anker und BBs Kategorienliste für den Monat `monthKey` (budgeting-mz7gg): Kategorien aus
/// `monthCategoriesWith`, die Kette aus `loadRunningChain`. `Ok None` ohne Anker und für einen Monat bis einschließlich
/// des Ankermonats. Liest nur die Datenbank.
let private chainWith
    (source: RunningChainSource)
    (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection)
    (monthKey: string)
    : Async<Result<(RunningChain * YnabMonthCategory list) option, string>> =
    async {
        match! monthCategoriesWith connect with
        | Error cause -> return Error cause
        | Ok categories ->
            let skeleton = { Month = monthKey; ToBeBudgeted = euroOfMilliunits 0L; Categories = categories }
            match! loadRunningChain source skeleton with
            | Error cause -> return Error cause
            | Ok None -> return Ok None
            | Ok (Some chain) -> return Ok (Some (chain, categories))
    }

/// BBs Monat nach dem Ankermonat in der Form eines YNAB-Monats (budgeting-mz7gg, ADR 0107 Nachtrag Stufe 2), ohne
/// Überziehung und ihre Teile: für die Befehle, Targets prüfen und die Kategorie-Picker (`bbMonthOrStandWith`,
/// `pickerFiguresWith`). Zählt die Buchungen ohne Kategorie nicht, ein Fehler dort trifft diese Wege nicht (Review
/// budgeting-hv4t8). `Ok None` ohne Anker und bis einschließlich des Ankermonats.
let private bbPlanMonthWith
    (source: RunningChainSource)
    (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection)
    (monthKey: string)
    : Async<Result<YnabMonth option, string>> =
    async {
        match! chainWith source connect monthKey with
        | Error cause -> return Error cause
        | Ok None -> return Ok None
        | Ok (Some (chain, categories)) ->
            match monthOfChain chain monthKey categories with
            | Some month -> return Ok (Some month)
            | None -> return Error $"Zu verteilen {monthKey} in BBs Kette nicht gerechnet"
    }

/// BBs Monat für die Budget-Seite nach dem Ankermonat (budgeting-mz7gg, ADR 0107 Nachtrag Stufe 2): Kategorien aus
/// BBs Kategorienliste (`monthCategoriesWith`), Zugewiesen, Aktivität, Vortrag und Zu verteilen aus BBs Kette ab dem
/// Anker (`monthOfChain`), dazu die Überziehungen des Monats und des Vormonats (`overspentByBb`) und ihre Teile mit der
/// Zahl der Buchungen ohne Kategorie (`overspentPartsByBb`, budgeting-hv4t8). `Ok None` ohne Anker und für einen Monat
/// bis einschließlich des Ankermonats. Liest nur die Datenbank und schreibt nichts. Ein Fehler kommt als `Error` mit
/// dem Grund für das Server-Log.
let bbMonthWith
    (source: RunningChainSource)
    (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection)
    (monthKey: string)
    : Async<Result<BbChainMonth option, string>> =
    async {
        match! chainWith source connect monthKey with
        | Error cause -> return Error cause
        | Ok None -> return Ok None
        | Ok (Some (chain, categories)) ->
            // Die Zahl der Buchungen ohne Kategorie nur für Monate mit einem Minus ohne Kategorie (budgeting-hv4t8):
            // sonst kostet jedes Lesen eine Abfrage mehr.
            let! counts =
                match uncategorizedCountMonths chain monthKey with
                | [] -> async.Return (Ok Map.empty)
                | months -> source.Port.LoadUncategorizedCounts months
            match counts with
            | Error cause -> return Error cause
            | Ok counts ->
                match monthOfChain chain monthKey categories, overspentByBb chain monthKey, overspentPartsByBb chain monthKey categories counts with
                | Some month, Some (overspent, before), Some (Ok (parts, partsBefore)) ->
                    return
                        Ok (
                            Some
                                { ChainMonth = month
                                  MonthOverspent = overspent
                                  PreviousMonthOverspent = before
                                  MonthParts = parts
                                  PreviousParts = partsBefore }
                        )
                | None, _, _ -> return Error $"Zu verteilen {monthKey} in BBs Kette nicht gerechnet"
                | Some _, _, Some (Error cause) -> return Error cause
                | Some _, _, _ -> return Error $"Überziehung {monthKey} in BBs Kette nicht gerechnet"
    }

/// Die Meldung, wenn BBs Zahlen eines Monats nicht lesbar sind. Die Ursache steht im Server-Log.
[<Literal>]
let BbMonthUnreadableText = "BBs Zahlen für diesen Monat sind nicht lesbar."

/// Die Meldung für einen Monat, für den BB keine Zahlen hat: ohne Anker oder bis einschließlich des Ankermonats, und
/// ohne gespeicherten YNAB-Stand. Der Satz stimmt in allen drei Fällen (kein Anker, Monat vor dem Anker, Ankermonat).
[<Literal>]
let NoBbMonthText = "Für diesen Monat hat BB keine Zahlen: Es gibt keinen Anker vor ihm."

/// Der Monat, auf dem geplant und gelesen wird (budgeting-mz7gg): nach dem Ankermonat BBs Monat (`bbPlanMonthWith`),
/// sonst der gespeicherte YNAB-Stand. Ohne beides `NoBbMonthText`. Die Befehle (`CommandHandlers.OnlyInBb`) und
/// Targets prüfen nehmen ihn als Monat.
let bbMonthOrStandWith
    (source: RunningChainSource)
    (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection)
    (monthKey: string)
    : Async<YnabResult<YnabMonth>> =
    async {
        match! bbPlanMonthWith source connect monthKey with
        | Error cause ->
            Budgeting.Persistence.logBestEffortFailure $"BBs Monat {monthKey} lesen" cause
            return Error (YnabError.LocalReadFailed BbMonthUnreadableText)
        | Ok (Some month) -> return Ok month
        | Ok None ->
            match! Budgeting.Persistence.loadYnabMonthSnapshotWith connect monthKey with
            | Error message -> return Error (YnabError.LocalReadFailed message)
            | Ok (Some snapshot) -> return Ok snapshot.Raw
            | Ok None -> return Error (YnabError.RefusedByBb NoBbMonthText)
    }

/// Baut den Monat der Seite aus `raw` (ADR 0101 Punkt 4): Soll aus `assignments`, Aktivität aus dem Kassenbuch,
/// Verfügbar und Zu verteilen abgeleitet (`bbMonthOf`), dazu Pausen, Targets, Fehlbetrag und Deaktivieren. `raw` ist
/// bis einschließlich des Ankermonats der gespeicherte YNAB-Stand, danach BBs Monat aus der Kette (`bbMonthWith`).
/// `copiedAt` ist der Zeitpunkt des gespeicherten Stands, `None`, wenn keiner gilt. Liest nur die Datenbank.
let private pageMonthOf
    (ledger: CommandHandlers.LedgerActivityPort)
    (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection)
    (raw: YnabMonth)
    (copiedAt: DateTime option)
    (assignments: Map<Guid, AssignmentState> option)
    (targets: Map<Guid, Target>)
    : Async<YnabResult<BudgetMonth>> =
    async {
        let monthKey = raw.Month
        match! Budgeting.Persistence.loadPausedCategoriesWith connect monthKey with
        | Error message -> return Error (YnabError.LocalReadFailed message)
        | Ok paused ->
            let! first = firstEntryForPage ledger
            let! periodActivity = periodActivityForPage ledger first targets monthKey
            let! periodAssigned = periodAssignedForPage connect targets monthKey
            let! activity = monthActivityForPage ledger first raw
            let! deactivated = deactivatedForPage connect raw
            let month =
                bbMonthOf assignments activity raw
                |> toBudgetMonthWith assignments periodActivity periodAssigned targets paused
                |> applyDeactivation deactivated
            return Ok { month with CopiedAt = copiedAt }
    }

/// Liest einen Monat für die Budget-Seite (budgeting-mz7gg, ADR 0107 Nachtrag Stufe 2), nur aus BBs Datenbank. Nach dem
/// Ankermonat BBs Monat aus Kette und Kategorienliste (`bbMonthWith`), bis einschließlich des Ankermonats der
/// gespeicherte YNAB-Stand; ohne beides `NoBbMonthText`. Zugewiesen ist BBs Soll aus der Faltung (`foldForPage`), ein
/// Monat ohne Übernahme beginnt mit Soll 0, nichts ist offen. Die Aktivität kommt aus dem Kassenbuch (vor dessen
/// erster Buchung aus dem Stand). Der Fehlbetrag ist BBs (budgeting-hbhzf); ist das Kassenbuch nicht lesbar, kommt der
/// Monat ohne Fehlbetrag und der Grund steht im Log. In BB deaktivierte Kategorien fehlen, außer sie haben im Monat
/// Aktivität oder Verfügbares (`applyDeactivation`, budgeting-sn2sn). `source` sind die Quellen der Kette, `connect`
/// die Datenbank. Der Name stammt aus der Zeit mit YNAB-Ziel (budgeting-tehy1 benennt nicht um).
let budgetMonthWithoutYnab
    (source: RunningChainSource)
    (ledger: CommandHandlers.LedgerActivityPort)
    (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection)
    (monthKey: string)
    : Async<YnabResult<BudgetMonth>> =
    async {
        match! bbMonthWith source connect monthKey with
        | Error cause ->
            Budgeting.Persistence.logBestEffortFailure $"BBs Monat {monthKey} lesen" cause
            return Error (YnabError.LocalReadFailed BbMonthUnreadableText)
        | Ok found ->
            let! stand =
                async {
                    match found with
                    | Some _ -> return Ok None
                    | None -> return! Budgeting.Persistence.loadYnabMonthSnapshotWith connect monthKey
                }
            match stand with
            | Error message -> return Error (YnabError.LocalReadFailed message)
            | Ok stand ->
                match! Budgeting.Persistence.loadTargetRulesWith connect monthKey with
                | Error message -> return Error (YnabError.LocalReadFailed message)
                | Ok targets ->
                    let assignments = foldForPage connect monthKey
                    match found, stand with
                    | Some found, _ ->
                        let! page = pageMonthOf ledger connect found.ChainMonth None assignments targets
                        return page |> Result.map (withOverspent found)
                    | None, Some snapshot ->
                        return! pageMonthOf ledger connect snapshot.Raw (Some snapshot.FetchedAt) assignments targets
                    | None, None -> return Error (YnabError.RefusedByBb NoBbMonthText)
    }

/// Verfügbar je Kategorie und Zu verteilen eines Monats für die Kategorie-Picker (budgeting-h5n8x, ADR 0111 Punkt 5).
type PickerFigures = { Available: Map<Guid, Money>; ToBeBudgeted: Money }

/// Die Zahlen der Kategorie-Picker aus dem Lesepfad der Budget-Seite (budgeting-h5n8x): Verfügbar je Kategorie und
/// Zu verteilen wie `budgetMonthWithoutYnab`, abgeleitet mit BBs Faltung und der Aktivität
/// aus dem Kassenbuch (`bbMonthOf`). Nach dem Ankermonat aus BBs Monat (`bbPlanMonthWith`, budgeting-mz7gg), sonst aus dem
/// gespeicherten Stand des Monats. Jede Kategorie bekommt ihren Wert, auch eine ausgeblendete und eine in BB
/// deaktivierte. Ohne beides kommt `None`; der Picker schreibt nichts. Ist der
/// Stand nicht lesbar, ebenso `None`; das Server-Log nennt den Grund, bei einer Ausnahme nur ihren Typnamen. Ist BBs
/// Monat nicht lesbar, gilt der Stand, der Grund steht im Log.
let pickerFiguresWith
    (chain: RunningChainSource option)
    (ledger: CommandHandlers.LedgerActivityPort)
    (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection)
    (monthKey: string)
    : Async<PickerFigures option> =
    async {
        try
            let! fromChain =
                async {
                    match chain with
                    | None -> return None
                    | Some source ->
                        match! bbPlanMonthWith source connect monthKey with
                        | Ok found -> return found
                        | Error cause ->
                            Budgeting.Persistence.logBestEffortFailure $"BBs Monat {monthKey} für die Kategorie-Picker lesen" cause
                            return None
                }
            let raw =
                match fromChain with
                | Some month -> Ok (Some month)
                | None ->
                    use conn = connect ()
                    Budgeting.Persistence.loadYnabMonthSnapshotOn conn monthKey |> Result.map (Option.map (fun s -> s.Raw))
            match raw with
            | Error reason ->
                Budgeting.Persistence.logBestEffortFailure $"YNAB-Stand {monthKey} für die Kategorie-Picker lesen" reason
                return None
            | Ok None -> return None
            | Ok (Some raw) ->
                let! first = firstEntryForPage ledger
                let! activity = monthActivityForPage ledger first raw
                let month = bbMonthOf (foldForPage connect monthKey) activity raw
                return
                    Some
                        { Available = month.Categories |> List.map (fun c -> c.Id, c.Available) |> Map.ofList
                          ToBeBudgeted = month.ToBeBudgeted }
        with ex ->
            Budgeting.Persistence.logBestEffortFailure
                $"Verfügbar {monthKey} für die Kategorie-Picker lesen"
                (ex.GetType().Name)
            return None
    }

/// Wie viele Kategorien "Zuletzt verwendet" liest. Mehr als der Picker zeigt: X und in BB deaktivierte Kategorien
/// fallen dort noch heraus.
[<Literal>]
let RecentMoveLimit = 10

/// "Zuletzt verwendet" ohne Datenbank: `load` liest die Bewegungen und meldet einen Lesefehler als `Error`
/// mit Text.
let recentMoveCategoriesWith (load: int -> Async<Result<Guid list, string>>) : Async<Result<Guid list, string>> =
    load RecentMoveLimit

/// "Zuletzt verwendet" aus BBs Datenbank.
let recentMoveCategories () : Async<Result<Guid list, string>> =
    recentMoveCategoriesWith Budgeting.Persistence.loadRecentMoveCategories

/// Die Lese-Quellen des Rahmens (ADR 0101 Punkt 1 und 3): das gehaltene Monatsfenster, BBs Layout und das Ausblenden
/// der Leiste aus der Datenbank.
type BudgetFramePort = {
    /// Das gehaltene Monatsfenster (`ynab_month_window`, bis zum 14.12. aus YNAB gelesen, seitdem unverändert).
    LoadMonthWindow: unit -> Async<Result<YnabMonthWindow option, string>>
    /// BBs Deaktivieren und Reihenfolge (ADR 0088).
    LoadCategoryLayout: unit -> Async<Result<CategoryLayout, string>>
    /// Die Monate ab dem übergebenen laufenden, in denen die Leiste Monatserster ausgeblendet ist (budgeting-m3x7f).
    /// Liest nur die Datenbank.
    LoadMonthStartHidden: string -> Async<Result<string list, string>>
}

/// Der Rahmen aus Monaten und Platzierung: BBs Reihenfolge (ADR 0088 Punkt 3: eine neue Kategorie steht am Ende ihrer
/// Gruppe) und das Ausblenden der Leiste Monatserster. Ist BBs Layout nicht lesbar, gilt die Folge der Platzierung. Ist
/// das Ausblenden nicht lesbar, gilt die Leiste als nicht ausgeblendet. Beide Gründe stehen im Server-Log.
let private frameOf (port: BudgetFramePort) (today: DateOnly) (months: string list) (placements: (Guid * Guid) list) : Async<YnabResult<BudgetFrame>> =
    async {
        let! layout = port.LoadCategoryLayout ()
        let layout =
            match layout with
            | Ok layout -> layout
            | Error message ->
                Budgeting.Persistence.logBestEffortFailure "Rahmen: BBs Reihenfolge lesen" message
                emptyCategoryLayout
        let frame = toBudgetFrame today months (flatCategoryOrder layout placements)
        let! hidden = port.LoadMonthStartHidden frame.CurrentMonth
        let hiddenMonths =
            match hidden with
            | Ok months -> months
            | Error message ->
                Budgeting.Persistence.logBestEffortFailure "Leiste Monatserster: Ausblenden lesen" message
                []
        return Ok { frame with MonthStartHidden = hiddenMonths }
    }

/// Die offenen Monate (budgeting-mz7gg, budgeting-wjcqg): das gehaltene Fenster aus `loadWindow`, erweitert
/// um den laufenden und den nächsten Monat (`monthWindowWithoutYnab`). Ist kein Fenster gehalten oder es nicht lesbar
/// (Grund im Log), nur diese beiden. Eine Stelle für den Rahmen der Seite und die Befehle (`Api.destinationWith`).
let openMonthsWithoutYnab
    (loadWindow: unit -> Async<Result<YnabMonthWindow option, string>>)
    (today: DateOnly)
    : Async<string list> =
    async {
        let! held = loadWindow ()
        let heldMonths =
            match held with
            | Ok (Some window) -> window.Months
            | Ok None -> []
            | Error message ->
                Budgeting.Persistence.logBestEffortFailure "Ohne YNAB: Monatsfenster lesen" message
                []
        return monthWindowWithoutYnab heldMonths (currentMonthKey today)
    }

/// Der Rahmen (budgeting-mz7gg, ADR 0107 Nachtrag Stufe 2) aus BBs Datenbank. Die Monate kommen aus
/// `openMonthsWithoutYnab`. Die Platzierung kommt aus BBs Kategorienliste (`loadList`, Gruppen
/// und Kategorien in der Folge der Liste, ADR 0111 Punkt 5), dazu BBs Reihenfolge und das Ausblenden der Leiste
/// (`frameOf`). Ist die Liste nicht lesbar, ist das Ergebnis dieser Fehler.
let frameWithoutYnab
    (port: BudgetFramePort)
    (loadList: unit -> Async<Result<CategoryList.CategoryList, string>>)
    (today: DateOnly)
    : Async<YnabResult<BudgetFrame>> =
    async {
        let! months = openMonthsWithoutYnab port.LoadMonthWindow today
        match! loadList () with
        | Error message -> return Error (YnabError.LocalReadFailed message)
        | Ok list ->
            let placements =
                list.Groups
                |> List.collect (fun g -> g.Categories |> List.map (fun c -> let (YnabCategoryId id) = c.Id in g.Group.Id, id))
            return! frameOf port today months placements
    }

/// Die Meldung, wenn sich nicht lesen lässt, für welche Monate die Leiste Monatserster ausgeblendet ist.
[<Literal>]
let MonthStartHiddenUnreadableText = "Ausblenden der Leiste nicht lesbar"

/// Die ausgeblendeten Monate aus der Datenbank der Anwendung. Ein Lesefehler steht im Server-Log und kommt als `Error`
/// mit `MonthStartHiddenUnreadableText`.
let loadMonthStartHidden (fromMonth: string) : Async<Result<string list, string>> =
    async {
        try
            use conn = global.Persistence.getConnection ()
            return Ok (Budgeting.Persistence.loadMonthStartHiddenOn conn fromMonth)
        with ex ->
            logReadFailure "Ausblenden der Leiste Monatserster lesen" ex
            return Error MonthStartHiddenUnreadableText
    }

/// Die Lese-Quellen der Historie (budgeting-dyn8g): die Bewegungen aus `events` (Kontext `budgeting`) und die
/// Monatssummen aus dem Kassenbuch. Beide lesen nur die Datenbank, kein YNAB.
type HistoryPort = {
    LoadMovements: MovementFilter -> Async<Result<HistoryMovement list, string>>
    /// Kategorie und Monatserste (aufsteigend): die Netto-Aktivität der Monate mit Buchungen.
    LoadMonthlyActivity: Guid -> DateTime list -> Async<(DateTime * Money) list>
    /// Kategorie und Monat ("YYYY-MM-01"): die Pause-Ereignisse, neueste zuerst (budgeting-t6p8z).
    LoadPauseEvents: Guid -> string -> Async<Result<HistoryEntry list, string>>
    /// Kategorie und Monat: die Target-Änderungen, neueste zuerst (budgeting-k8wq3).
    LoadTargetChanges: Guid -> string -> Async<Result<HistoryTargetChange list, string>>
    /// Die Pause-Ereignisse aller Kategorien und Monate, neueste zuerst (allgemeine Historie, budgeting-r5h2n).
    LoadAllPauseEvents: unit -> Async<Result<HistoryEntry list, string>>
    /// Die Target-Änderungen aller Kategorien und Monate, neueste zuerst (allgemeine Historie, budgeting-r5h2n).
    LoadAllTargetChanges: unit -> Async<Result<HistoryTargetChange list, string>>
}

/// Liest über `load`; eine Ausnahme wird geloggt und zu `unreadable`. Ein `Error` der Quelle bleibt, wie er ist.
let private readSource (what: string) (unreadable: string) (load: unit -> Async<Result<'T, string>>) : Async<Result<'T, string>> =
    async {
        try
            return! load ()
        with ex ->
            logReadFailure what ex
            return Error unreadable
    }

/// Die Bewegungen zum Filter. Grundlage der Historie je Kategorie und der allgemeinen (budgeting-h7q4v).
let movements (port: HistoryPort) (filter: MovementFilter) : Async<Result<HistoryMovement list, string>> =
    async {
        try
            return! port.LoadMovements filter
        with ex ->
            logReadFailure "Budget-Bewegungen lesen" ex
            return Error "Budget-Bewegungen nicht lesbar"
    }

/// Die Meldung bei einem Lesefehler der Kassenbuch-Ausgaben (Tab Historie und Targets prüfen).
[<Literal>]
let SpendingUnreadableText = "Ausgaben aus dem Kassenbuch nicht lesbar"

/// Der Tab Historie für Kategorie und Monat (Monatserster): die Bewegungen, Pause-Ereignisse und
/// Target-Änderungen der
/// Kategorie im Monat, gemischt und neueste zuerst, und die Ausgaben der 6 Monate bis einschließlich
/// dieses Monats. Ein fehlendes Ergebnis heißt „geschrieben“ (`Domain.historyWithoutYnab`, budgeting-h4r7n).
let categoryHistory
    (port: HistoryPort)
    (categoryId: Guid)
    (firstDay: DateTime)
    : Async<Result<CategoryHistory, string>> =
    async {
        let monthKey = monthKeyOf firstDay
        let filter : MovementFilter =
            { CategoryId = Some categoryId; Month = Some monthKey; Origin = None }
        match! movements port filter with
        | Error message -> return Error message
        | Ok found ->
            let! pauses =
                readSource "Pause-Ereignisse lesen" Budgeting.Persistence.PauseEventsUnreadableText (fun () ->
                    port.LoadPauseEvents categoryId monthKey)
            let! changes =
                readSource "Target-Änderungen lesen" Budgeting.Persistence.TargetChangesUnreadableText (fun () ->
                    port.LoadTargetChanges categoryId monthKey)
            match pauses, changes with
            | Error message, _
            | _, Error message -> return Error message
            | Ok pauses, Ok changes ->
                let months = spendingMonths firstDay
                let! sums =
                    async {
                        try
                            let! sums = port.LoadMonthlyActivity categoryId months
                            return Ok sums
                        with ex ->
                            logReadFailure "Ausgaben aus dem Kassenbuch lesen" ex
                            return Error SpendingUnreadableText
                    }
                // Das Zusammenführen steht außerhalb des `try`: ein Fehler darin ist kein Lesefehler.
                match sums with
                | Error message -> return Error message
                | Ok sums ->
                    let entries = mergeHistory found pauses changes |> Domain.historyWithoutYnab
                    return Ok { Entries = entries; Spending = spendingOf months sums }
    }

/// Die allgemeine Historie (budgeting-h7q4v, budgeting-r5h2n): alle Bewegungen, Pause-Ereignisse und
/// Target-Änderungen aller Monate und Kategorien, gemischt mit `mergeHistory`, neueste zuerst. Ohne Grenze. Zu
/// Durchläufen fasst der Client die Bewegungen zusammen. Ein Lesefehler einer Quelle macht die Antwort zum `Error`
/// mit ihrem Text, die Ursache steht im Server-Log. Ein fehlendes Ergebnis wie bei `categoryHistory`.
let budgetHistory (port: HistoryPort) : Async<Result<HistoryEntry list, string>> =
    async {
        match! movements port { CategoryId = None; Month = None; Origin = None } with
        | Error message -> return Error message
        | Ok found ->
            let! pauses =
                readSource "Pause-Ereignisse lesen" Budgeting.Persistence.PauseEventsUnreadableText port.LoadAllPauseEvents
            let! changes =
                readSource "Target-Änderungen lesen" Budgeting.Persistence.TargetChangesUnreadableText port.LoadAllTargetChanges
            match pauses, changes with
            | Error message, _
            | _, Error message -> return Error message
            | Ok pauses, Ok changes -> return Ok (mergeHistory found pauses changes |> Domain.historyWithoutYnab)
    }

/// Die echten Lese-Quellen: Budget-Ereignisse (Bewegungen, Pausen, Target-Änderungen) und Kassenbuch (Lese-Naht
/// ledger an budgeting).
let liveHistoryPort : HistoryPort =
    { LoadMovements = Budgeting.Persistence.loadMovements
      LoadPauseEvents = Budgeting.Persistence.loadPauseEvents
      LoadTargetChanges = Budgeting.Persistence.loadTargetChanges
      LoadAllPauseEvents = Budgeting.Persistence.loadAllPauseEvents
      LoadAllTargetChanges = Budgeting.Persistence.loadAllTargetChanges
      LoadMonthlyActivity =
        fun categoryId months -> Ledger.QueryHandlers.getCategoryMonthlyActivity (YnabCategoryId categoryId) months }

// ============================================
// Targets prüfen (budgeting-p2zr6, ADR 0082)
// ============================================

/// Die Lese-Quellen von Targets prüfen: der laufende Monat aus BBs Datenbank, die Monatssummen aller sichtbaren
/// Kategorien aus dem Kassenbuch in einer Abfrage, ihre erste Buchung in einer weiteren und die letzte
/// Target-Änderung je Kategorie. Kein Schreiben.
type TargetCheckPort = {
    FetchMonth: string -> Async<YnabResult<YnabMonth>>
    /// BBs Targets im gelesenen Monat (budgeting-eh8xe).
    LoadTargets: YnabMonth -> Async<Result<Map<Guid, Target>, string>>
    /// Kategorien und Monatserste (aufsteigend): je Kategorie die Netto-Aktivität der Monate mit Buchungen.
    LoadMonthlyActivity: Guid list -> DateTime list -> Async<Map<Guid, (DateTime * Money) list>>
    /// Je Kategorie der Tag ihrer ersten Buchung im Kassenbuch überhaupt (budgeting-k7r2w), ohne Buchung fehlt sie.
    LoadFirstBookingDays: Guid list -> Async<Map<Guid, DateTime>>
    /// Je Kategorie die jüngste geschriebene Target-Änderung.
    LoadLastTargetChanges: unit -> Async<Result<Map<Guid, TargetChangeMark>, string>>
}

/// Die Rohdaten von Targets prüfen für den laufenden Monat (`today`, Berliner Kalendertag): die sichtbaren
/// Kategorien aus BBs Monat (dieselbe Filterung wie die Budget-Seite) mit BBs Targets, die 12 vollen Monate vor dem laufenden aus
/// einer Kassenbuch-Abfrage, die erste Buchung je Kategorie aus einer weiteren und die letzte Änderung je Kategorie. Jeder Lesefehler kommt als `Error` mit Text.
/// Die BB-Pausen liest es nicht: eine pausierte Kategorie wird geprüft wie jede andere (ADR 0082 Punkt 3).
let targetCheck (port: TargetCheckPort) (today: DateOnly) : Async<Result<TargetCheckData, string>> =
    async {
        let monthKey = currentMonthKey today
        match! port.FetchMonth monthKey with
        | Error e -> return Error (ynabErrorText e)
        | Ok raw ->
          match! port.LoadTargets raw with
          | Error message -> return Error message
          | Ok targets ->
            let month = toBudgetMonth targets Set.empty raw
            let categories =
                month.Groups |> List.collect (fun g -> g.Categories |> List.map (fun c -> g.Name, c))
            let months = targetCheckMonths (today.ToDateTime TimeOnly.MinValue)
            let ids = categories |> List.map (fun (_, c) -> c.Id)
            let! sums =
                async {
                    try
                        let! sums = port.LoadMonthlyActivity ids months
                        return Ok sums
                    with ex ->
                        logReadFailure "Ausgaben aus dem Kassenbuch lesen" ex
                        return Error SpendingUnreadableText
                }
            let! firstBookings =
                async {
                    try
                        let! days = port.LoadFirstBookingDays ids
                        return Ok days
                    with ex ->
                        logReadFailure "Erste Buchungen aus dem Kassenbuch lesen" ex
                        return Error SpendingUnreadableText
                }
            let! marks =
                async {
                    try
                        return! port.LoadLastTargetChanges ()
                    with ex ->
                        logReadFailure "Letzte Target-Änderungen lesen" ex
                        return Error Budgeting.Persistence.TargetChangesUnreadableText
                }
            match sums, firstBookings, marks with
            | Error message, _, _
            | _, Error message, _
            | _, _, Error message -> return Error message
            | Ok sums, Ok firstBookings, Ok marks ->
                let sources : TargetCheckSource list =
                    categories
                    |> List.map (fun (groupName, c) ->
                        { CategoryId = c.Id
                          Name = c.Name
                          GroupName = groupName
                          Target = c.Target
                          Spending = spendingOf months (sums |> Map.tryFind c.Id |> Option.defaultValue [])
                          LastChange = marks |> Map.tryFind c.Id
                          FirstBooking =
                            firstBookings
                            |> Map.tryFind c.Id
                            |> Option.map (fun day -> day.ToString("yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture)) })
                return
                    Ok
                        { Month = monthKey
                          Today = today.ToString("yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture)
                          Categories = sources }
    }

/// Die Lese-Quellen von Targets prüfen (budgeting-mz7gg): der Monat aus BBs Kette und Kategorienliste, bis
/// einschließlich des Ankermonats der gespeicherte Stand (`bbMonthOrStandWith` mit `source`), BBs Targets, das
/// Kassenbuch der Anwendung und die letzten Target-Änderungen. `connect` ist die Datenbank für Monat, Stand, Targets
/// und die letzten Target-Änderungen.
let bbTargetCheckPortWith (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection) (source: RunningChainSource) : TargetCheckPort =
    { FetchMonth = bbMonthOrStandWith source connect
      LoadTargets = fun raw -> Budgeting.Persistence.loadTargetRulesWith connect raw.Month
      LoadMonthlyActivity = Ledger.QueryHandlers.getMonthlyActivityByCategory
      LoadFirstBookingDays = Ledger.QueryHandlers.getFirstBookingDayByCategory
      LoadLastTargetChanges = fun () -> Budgeting.Persistence.loadLastTargetChangesWith connect }

/// `bbTargetCheckPortWith` auf der Datenbank der Anwendung.
let bbTargetCheckPort (source: RunningChainSource) : TargetCheckPort =
    bbTargetCheckPortWith global.Persistence.getConnection source

// ============================================
// BBs Eingaben für die Kette ab dem Anker (budgeting-f9m2x, ADR 0107 Punkt 3)
// ============================================

/// Die Lese-Quellen des Kassenbuchs für die Kette ab dem Anker, als Funktionswerte ohne Logik. Angeschlossen in
/// `Api.liveLedgerInputPort`.
type LedgerInputPort = {
    /// Die Kategorien, die das Kassenbuch kennt (`ledger_categories`).
    KnownCategories: unit -> Async<Guid list>
    /// Die Netto-Aktivität je Kategorie und Monat (`Ledger.QueryHandlers.getMonthlyActivityByCategory`).
    MonthlyActivity: Guid list -> DateTime list -> Async<Map<Guid, (DateTime * Money) list>>
    /// Das Unkategorisierte je Monat (`Ledger.QueryHandlers.getUncategorizedByMonth`).
    UncategorizedByMonth: DateTime list -> Async<(DateTime * Money) list>
    /// Die Zahl der Buchungen ohne Kategorie je Monat (`Ledger.QueryHandlers.getUncategorizedCountByMonth`,
    /// budgeting-hv4t8).
    UncategorizedCountByMonth: DateTime list -> Async<(DateTime * int) list>
    /// Die Überträge von außerhalb ins Budget je Monat (`Ledger.QueryHandlers.getInflowFromOutsideByMonth`,
    /// budgeting-wbvzn): Zufluss nach Zu verteilen.
    InflowFromOutsideByMonth: DateTime list -> Async<(DateTime * Money) list>
    /// Der Tag der ersten Buchung im Kassenbuch (`Ledger.Persistence.loadFirstEntryDate`), Beginn der Bezugssummen
    /// eines Ankers (budgeting-j5v7a).
    FirstEntryDate: unit -> Async<DateTime option>
}

/// `port` mit Messung (budgeting-j0n8b): jedes Feld läuft unter eigenem Schrittnamen durch `timer`. Ohne Logik, die
/// Werte gehen unverändert durch.
let timedLedgerInput (timer: ReadTiming.ReadTimer) (port: LedgerInputPort) : LedgerInputPort =
    { KnownCategories = fun () -> timer.Time "kb_kategorien" port.KnownCategories
      MonthlyActivity = fun ids days -> timer.Time "kb_aktivitaet" (fun () -> port.MonthlyActivity ids days)
      UncategorizedByMonth = fun days -> timer.Time "kb_unkategorisiert" (fun () -> port.UncategorizedByMonth days)
      UncategorizedCountByMonth = fun days -> timer.Time "kb_unkategorisiert_zahl" (fun () -> port.UncategorizedCountByMonth days)
      InflowFromOutsideByMonth = fun days -> timer.Time "kb_zufluss_von_außerhalb" (fun () -> port.InflowFromOutsideByMonth days)
      FirstEntryDate = fun () -> timer.Time "kb_erste_buchung" port.FirstEntryDate }

[<Literal>]
let BbInputsUnreadableText = "BBs Eingaben für die Kette ab dem Anker nicht lesbar"

/// BBs Eingaben je Monat für die Kette ab dem Anker (`BbMonth`): das Soll aus der Faltung jedes Monats-Streams (`None`
/// ohne Ereignis im Stream), die Aktivität je Kategorie, das Unkategorisierte und die Überträge von außerhalb.
/// Abgefragt werden die Kategorien aus `categoryIds`, aus dem Soll und die, die das Kassenbuch kennt. Jeder Fehler ist
/// ein `Error`, die Ursache steht im Server-Log.
let bbMonthsWith
    (loadMonthEvents: string list -> Async<Result<Map<string, (Guid * Budgeting.Events.BudgetEvent) list>, string>>)
    (ledger: LedgerInputPort)
    (months: string list)
    (categoryIds: Guid list)
    : Async<Result<Map<string, BbMonth>, string>> =
    async {
        match! loadMonthEvents months with
        | Error cause -> return Error cause
        | Ok events ->
            try
                let firstDayOf (key: string) = DateTime.ParseExact(key, "yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture)
                let firstDays = months |> List.map firstDayOf
                let assignments =
                    months
                    |> List.map (fun key ->
                        let stream = events |> Map.tryFind key |> Option.defaultValue []
                        // Ein Stream mit Entscheidungen ohne Übernahme (von BB allein geschrieben, budgeting-mz7gg)
                        // zählt mit seinem Soll; ein leerer Stream hat keins.
                        key, (if List.isEmpty stream then None else Some (Assignments.foldMonth stream).Categories))
                    |> Map.ofList
                let! known = ledger.KnownCategories ()
                let inSoll = assignments |> Map.toList |> List.collect (fun (_, fold) -> fold |> Option.map (Map.keys >> List.ofSeq) |> Option.defaultValue [])
                let ids = categoryIds @ known @ inSoll |> List.distinct
                let! activity = ledger.MonthlyActivity ids firstDays
                let! uncategorized = ledger.UncategorizedByMonth firstDays
                let! inflowFromOutside = ledger.InflowFromOutsideByMonth firstDays
                let byMonth (sums: (DateTime * Money) list) =
                    sums |> List.map (fun (day, money) -> monthKeyOf day, toMilliunits money) |> Map.ofList
                let perCategory (sums: Map<Guid, (DateTime * Money) list>) =
                    sums |> Map.map (fun _ monthly -> byMonth monthly)
                let activityByCategory = perCategory activity
                let uncategorizedByMonth = byMonth uncategorized
                let inflowFromOutsideByMonth = byMonth inflowFromOutside
                let inMonth (key: string) (sums: Map<Guid, Map<string, int64>>) =
                    sums |> Map.toList |> List.choose (fun (id, monthly) -> monthly |> Map.tryFind key |> Option.map (fun v -> id, v)) |> Map.ofList
                return
                    months
                    |> List.map (fun key ->
                        key,
                        { Month = key
                          Assignments = assignments[key]
                          Activity = inMonth key activityByCategory
                          Uncategorized = uncategorizedByMonth |> Map.tryFind key |> Option.defaultValue 0L
                          InflowFromOutside = inflowFromOutsideByMonth |> Map.tryFind key |> Option.defaultValue 0L })
                    |> Map.ofList
                    |> Ok
            with ex ->
                logReadFailure "BBs Eingaben für die Kette ab dem Anker lesen" ex
                return Error BbInputsUnreadableText
    }

// ============================================
// Summen bis zum Ankermonat (budgeting-j5v7a, ADR 0107 Punkt 4)
// ============================================

[<Literal>]
let AnchorTotalsUnreadableText = "Summen bis zum Ankermonat nicht lesbar"

/// Die Summen aus BBs Daten über alle Monate bis einschließlich `month` ("YYYY-MM-01") in der Form der Bezugssummen
/// eines Ankers (`AnchorTotals`): je Kategorie das Soll aus der Faltung jedes übernommenen Monats-Streams und die
/// Kassenbuch-Aktivität ab der ersten Buchung, die Zuflüsse als Aktivität der Kategorie `inflowId` samt den Überträgen
/// von außerhalb ins Budget (budgeting-wbvzn) und das
/// Unkategorisierte (Abfrage aus ledger-w3n8d). Abgefragt werden die Kategorien aus `categoryIds`, aus dem Soll und
/// die, die das Kassenbuch kennt; `internalIds` zählen nicht als Kategorie. Der Anker-Lauf hält damit die
/// Bezugssummen fest; dieselbe Funktion liefert später die heutigen Summen für `balanceOfAnchor`. Ein Fehler ist ein
/// `Error`, die Ursache steht im Server-Log.
let anchorTotalsWith
    (loadMonthEventsUntil: string -> Async<Result<Map<string, (Guid * Budgeting.Events.BudgetEvent) list>, string>>)
    (ledger: LedgerInputPort)
    (month: string)
    (categoryIds: Guid list)
    (inflowId: Guid)
    (internalIds: Set<Guid>)
    : Async<Result<AnchorTotals, string>> =
    async {
        match! loadMonthEventsUntil month with
        | Error cause -> return Error cause
        | Ok events ->
            try
                let counting id = id <> inflowId && not (internalIds.Contains id)
                let assigned =
                    events
                    |> Map.toList
                    |> List.filter (fun (key, stream) -> key <= month && Assignments.hasTakeover stream)
                    |> List.collect (fun (_, stream) -> (Assignments.foldMonth stream).Categories |> Map.toList)
                    |> List.filter (fun (id, _) -> counting id)
                    |> List.groupBy fst
                    |> List.map (fun (id, states) -> id, states |> List.sumBy (fun (_, s) -> s.Assigned))
                    |> Map.ofList
                let! known = ledger.KnownCategories ()
                let ids = categoryIds @ known @ (Map.keys assigned |> List.ofSeq) |> List.distinct |> List.filter counting
                let! first = ledger.FirstEntryDate ()
                let last = DateTime.ParseExact(month, "yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture)
                let months =
                    match first with
                    | Some day ->
                        let start = DateTime(day.Year, day.Month, 1)
                        List.unfold (fun (m: DateTime) -> if m > last then None else Some (m, m.AddMonths 1)) start
                    | None -> []
                let! activity = ledger.MonthlyActivity (inflowId :: ids) months
                let! uncategorized = ledger.UncategorizedByMonth months
                let! inflowFromOutside = ledger.InflowFromOutsideByMonth months
                let total (sums: (DateTime * Money) list) =
                    sums |> List.filter (fun (day, _) -> day <= last) |> List.sumBy (fun (_, money) -> toMilliunits money)
                return
                    Ok
                        { Activity =
                            activity
                            |> Map.filter (fun id _ -> counting id)
                            |> Map.map (fun _ sums -> total sums)
                          Assigned = assigned
                          Inflow =
                            (activity |> Map.tryFind inflowId |> Option.map total |> Option.defaultValue 0L)
                            + total inflowFromOutside
                          Uncategorized = total uncategorized }
            with ex ->
                logReadFailure "Summen bis zum Ankermonat lesen" ex
                return Error AnchorTotalsUnreadableText
    }

/// Die Quellen der Kette ab dem Anker (budgeting-q2h9k) auf der Datenbank hinter `connect` und dem Kassenbuch
/// `ledger`: der geltende Anker, die heutigen Summen (`anchorTotalsWith`), BBs Eingaben je Monat (`bbMonthsWith`) und
/// die Zahl der Buchungen ohne Kategorie. Jeder Schritt läuft durch `timer` (budgeting-j0n8b): Anker, Summen, Monate und die beiden
/// Ereignis-Loader mit Zeit, dazu die Zahl der Ereignisse, der Monate und der Kategorien der Kette. Mit
/// `ReadTimer.Off` misst nichts.
let runningChainPortTimedWith
    (timer: ReadTiming.ReadTimer)
    (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection)
    (ledger: LedgerInputPort)
    : RunningChainPort =
    let counted (step: string) (load: unit -> Async<Result<Map<string, (Guid * Budgeting.Events.BudgetEvent) list>, string>>) =
        async {
            let! loaded = timer.Time step load
            match loaded with
            | Ok events -> timer.Count step (events |> Map.toList |> List.sumBy (fun (_, stream) -> List.length stream))
            | Error _ -> ()
            return loaded
        }
    let eventsUntil month =
        counted "ereignisse_bis_anker" (fun () -> Budgeting.Persistence.loadMonthEventsUntilWith connect month)
    let eventsOfMonths months =
        counted "ereignisse_monate" (fun () -> Budgeting.Persistence.loadMonthsEventsWith connect months)
    { LoadAnchor = fun () -> timer.Time "anker" (Budgeting.Persistence.loadLatestAnchorWith connect)
      LoadTotals =
        fun month categoryIds inflowId internalIds ->
            timer.Time "summen" (fun () -> anchorTotalsWith eventsUntil ledger month categoryIds inflowId internalIds)
      LoadBbMonths =
        fun months categoryIds ->
            async {
                timer.Count "kette_monate" (List.length months)
                timer.Count "kategorien" (List.length categoryIds)
                return! timer.Time "monate" (fun () -> bbMonthsWith eventsOfMonths ledger months categoryIds)
            }
      LoadUncategorizedCounts =
        fun months ->
            async {
                try
                    let firstDays = months |> List.map (fun key -> DateTime.ParseExact(key, "yyyy-MM-dd", Globalization.CultureInfo.InvariantCulture))
                    let! counts = ledger.UncategorizedCountByMonth firstDays
                    return Ok (counts |> List.map (fun (day, count) -> monthKeyOf day, count) |> Map.ofList)
                with ex ->
                    return Error $"Buchungen ohne Kategorie zählen: {ex.Message}"
            } }

/// `runningChainPortTimedWith` ohne Messung.
let runningChainPortWith (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection) (ledger: LedgerInputPort) : RunningChainPort =
    runningChainPortTimedWith ReadTiming.ReadTimer.Off connect ledger

// ============================================
// Report „Einnahmen und Ausgaben“ (budgeting-t5ke3)
// ============================================

/// Die Lese-Quellen des Reports „Einnahmen und Ausgaben“, als Funktionswerte ohne Logik. Kein YNAB-Port: der Report
/// liest nur BBs Datenbank. Angeschlossen in `liveIncomeExpensePort`.
type IncomeExpensePort = {
    /// BBs Kategorienliste (ADR 0111): Gruppen in YNABs Folge, Kategorien mit Art.
    LoadCategoryList: unit -> Async<Result<CategoryList.CategoryList, string>>
    /// BBs Reihenfolge der Kategorien (ADR 0088 Punkt 3).
    LoadCategoryLayout: unit -> Async<Result<CategoryLayout, string>>
    /// Die Netto-Aktivität je Kategorie und Monat (`Ledger.QueryHandlers.getMonthlyActivityByCategory`).
    MonthlyActivity: Guid list -> DateTime list -> Async<Map<Guid, (DateTime * Money) list>>
    /// Die Anteile einer Kategorie je Payee und Monat (`Ledger.QueryHandlers.getPayeeSharesByMonth`).
    PayeeShares: Guid -> DateTime list -> Async<(string option * DateTime * Money) list>
    /// Das Unkategorisierte je Monat (`Ledger.QueryHandlers.getUncategorizedByMonth`).
    UncategorizedByMonth: DateTime list -> Async<(DateTime * Money) list>
    /// Der Tag der ersten Buchung im Kassenbuch (`Ledger.Persistence.loadFirstEntryDate`), Beginn von „Alles“. Gezählt
    /// wird jede nicht gelöschte Buchung, auch ein Übertrag, obwohl der Report Überträge sonst nicht zeigt.
    FirstEntryDate: unit -> Async<DateTime option>
}

[<Literal>]
let IncomeExpenseUnreadableText = "Einnahmen und Ausgaben aus dem Kassenbuch nicht lesbar"

[<Literal>]
let InflowCategoryMissingText = "Die Kategorie „Inflow: Ready to Assign“ fehlt in BBs Kategorienliste."

/// Der Name der Gruppe für Kategorien, deren Gruppe BBs Kategorienliste nicht kennt.
[<Literal>]
let WithoutGroupName = "Ohne Gruppe"

/// Die Gruppen des Reports aus BBs Kategorienliste: Gruppen in der Folge der Liste (YNABs Folge), auch ausgeblendete
/// und gelöschte, je Gruppe die Kategorien der Art `Normal` (auch ausgeblendete, gelöschte und in BB deaktivierte) in
/// BBs Reihenfolge wie auf der Budget-Seite (`flatCategoryOrder`). Kategorien ohne bekannte Gruppe stehen am Ende in
/// „Ohne Gruppe“. Ob eine Kategorie Aktivität hat, entscheidet erst der Report. Rein.
let reportGroupsOf (layout: CategoryLayout) (list: CategoryList.CategoryList) : (string * (Guid * string) list) list =
    let idOf (c: CategoryList.ListedCategory) =
        let (YnabCategoryId id) = c.Id
        id
    let normal (categories: CategoryList.ListedCategory list) =
        categories |> List.filter (fun c -> c.Kind = CategoryList.Normal)
    let placements =
        list.Groups |> List.collect (fun g -> normal g.Categories |> List.map (fun c -> g.Group.Id, idOf c))
    let ranks = flatCategoryOrder layout placements |> List.mapi (fun index id -> id, index) |> Map.ofList
    let grouped =
        list.Groups
        |> List.map (fun g ->
            g.Group.Name.Trim(),
            normal g.Categories
            |> List.sortBy (fun c -> ranks |> Map.tryFind (idOf c) |> Option.defaultValue Int32.MaxValue)
            |> List.map (fun c -> idOf c, c.Name.Trim()))
    let ungrouped = normal list.Ungrouped |> List.map (fun c -> idOf c, c.Name.Trim())
    grouped @ (if ungrouped.IsEmpty then [] else [ WithoutGroupName, ungrouped ])

/// Die Id von „Inflow: Ready to Assign“ in BBs Kategorienliste (Art `ReadyToAssign`: `internal` mit
/// `InflowCategoryName`).
let private inflowIdOf (list: CategoryList.CategoryList) : Guid option =
    (list.Groups |> List.collect (fun g -> g.Categories)) @ list.Ungrouped
    |> List.tryFind (fun c -> c.Kind = CategoryList.ReadyToAssign)
    |> Option.map (fun c ->
        let (YnabCategoryId id) = c.Id
        id)

/// Der Report „Einnahmen und Ausgaben“ (budgeting-t5ke3) für die Monate `first` bis `last` (Monatserste, geprüft an
/// der Grenze). `today` ist der Berliner Kalendertag, er bestimmt den laufenden Monat. Einnahmen sind die Anteile auf
/// „Inflow: Ready to Assign“ je Payee, Ausgaben die Aktivität je Kategorie wie auf der Budget-Seite und das
/// Unkategorisierte, alles aus dem Kassenbuch ohne Gelöschte, Überträge nach den Regeln der Budget-Grenze (ein Zugang
/// von außerhalb ist keine Einnahme, budgeting-wbvzn); gerechnet in `Domain.incomeExpenseReport`.
/// Liest nur BBs Datenbank, ruft YNAB nie. Ist BBs Reihenfolge nicht lesbar, gilt YNABs Folge; ist die erste Buchung
/// nicht lesbar, fehlt sie im Report (`FirstBookingMonth = None`), beides mit Grund im Server-Log. Fehlt die
/// Inflow-Kategorie oder ist die Liste oder das Kassenbuch nicht lesbar, ein `Error` (Ursache im Server-Log).
let incomeExpenseReportWith
    (port: IncomeExpensePort)
    (today: DateOnly)
    (first: DateTime)
    (last: DateTime)
    : Async<Result<IncomeExpenseReport, string>> =
    async {
        match! port.LoadCategoryList () with
        | Error message -> return Error message
        | Ok list ->
            match inflowIdOf list with
            | None -> return Error InflowCategoryMissingText
            | Some inflowId ->
                let! layout = port.LoadCategoryLayout ()
                let layout =
                    match layout with
                    | Ok layout -> layout
                    | Error message ->
                        Budgeting.Persistence.logBestEffortFailure "Report: BBs Reihenfolge lesen" message
                        emptyCategoryLayout
                let firstDays = reportMonthFirsts first last
                let months = firstDays |> List.map (reportMonth today)
                let groups = reportGroupsOf layout list
                try
                    let! activity = port.MonthlyActivity (groups |> List.collect (snd >> List.map fst)) firstDays
                    let! income = port.PayeeShares inflowId firstDays
                    let! uncategorized = port.UncategorizedByMonth firstDays
                    let! firstBooking =
                        async {
                            try
                                return! port.FirstEntryDate ()
                            with ex ->
                                Budgeting.Persistence.logBestEffortFailure "Report: erste Buchung lesen" ex.Message
                                return None
                        }
                    return
                        Ok (
                            incomeExpenseReport
                                { Months = months
                                  FirstBooking = firstBooking
                                  Income = income
                                  Groups = groups
                                  Activity = activity
                                  Uncategorized = uncategorized }
                        )
                with ex ->
                    logReadFailure "Einnahmen und Ausgaben lesen" ex
                    return Error IncomeExpenseUnreadableText
    }

/// Die echten Lese-Quellen des Reports: BBs Kategorienliste und Reihenfolge auf der Datenbank der Anwendung und das
/// Kassenbuch.
let liveIncomeExpensePort : IncomeExpensePort =
    { LoadCategoryList = fun () -> CategoryList.loadWith global.Persistence.getConnection
      LoadCategoryLayout = Budgeting.Persistence.loadCategoryLayout
      MonthlyActivity = Ledger.QueryHandlers.getMonthlyActivityByCategory
      PayeeShares = Ledger.QueryHandlers.getPayeeSharesByMonth
      UncategorizedByMonth = Ledger.QueryHandlers.getUncategorizedByMonth
      FirstEntryDate = Ledger.Persistence.loadFirstEntryDate }

// ============================================
// Report „Ausgabenentwicklung“ (budgeting-cjv3s)
// ============================================

/// Die Lese-Quellen des Reports „Ausgabenentwicklung“, als Funktionswerte ohne Logik. Angeschlossen in
/// `liveSpendingTrendPort`.
type SpendingTrendPort = {
    /// BBs Kategorienliste (ADR 0111). BBs Reihenfolge braucht der Report nicht, er sortiert nach Differenz.
    LoadCategoryList: unit -> Async<Result<CategoryList.CategoryList, string>>
    /// Die Anteile je Kategorie und Buchung vom ersten bis zum letzten Monat (`Ledger.QueryHandlers.getEntrySharesByCategory`).
    EntryShares: Guid list -> DateTime -> DateTime -> Async<Map<Guid, Ledger.Domain.CategoryEntryShare list>>
    /// Das Unkategorisierte je Monat (`Ledger.QueryHandlers.getUncategorizedByMonth`).
    UncategorizedByMonth: DateTime list -> Async<(DateTime * Money) list>
    /// Der Tag der ersten Buchung im Kassenbuch (`Ledger.Persistence.loadFirstEntryDate`).
    FirstEntryDate: unit -> Async<DateTime option>
}

[<Literal>]
let SpendingTrendUnreadableText = "Ausgabenentwicklung aus dem Kassenbuch nicht lesbar"

/// Der Report „Ausgabenentwicklung“ (budgeting-cjv3s) für die Monate `first` bis `last` (Monatserste, geprüft an der
/// Grenze) gegen dieselben Kalendermonate davor; gerechnet in `Domain.spendingTrendReport`. Jede Quelle wird einmal
/// gelesen, für beide Zeiträume zusammen. Ist eine nicht lesbar, auch die erste Buchung, ein `Error` (Ursache im
/// Server-Log): ohne sie sähe ein fehlender Vergleichszeitraum wie eine Zunahme aus.
let spendingTrendReportWith
    (port: SpendingTrendPort)
    (first: DateTime)
    (last: DateTime)
    : Async<Result<SpendingTrendReport, string>> =
    async {
        match! port.LoadCategoryList () with
        | Error message -> return Error message
        | Ok list ->
            let groups = reportGroupsOf emptyCategoryLayout list
            let firstBefore, lastBefore = comparisonPeriod first last
            try
                let! shares = port.EntryShares (groups |> List.collect (snd >> List.map fst)) firstBefore last
                let! uncategorized =
                    port.UncategorizedByMonth (reportMonthFirsts firstBefore lastBefore @ reportMonthFirsts first last)
                let! firstBooking = port.FirstEntryDate ()
                return
                    Ok (
                        spendingTrendReport
                            { First = first
                              Last = last
                              FirstBooking = firstBooking
                              Groups = groups
                              Shares = shares
                              Uncategorized = uncategorized }
                    )
            with ex ->
                logReadFailure "Ausgabenentwicklung lesen" ex
                return Error SpendingTrendUnreadableText
    }

/// Die echten Lese-Quellen des Reports: BBs Kategorienliste auf der Datenbank der Anwendung und das Kassenbuch.
let liveSpendingTrendPort : SpendingTrendPort =
    { LoadCategoryList = fun () -> CategoryList.loadWith global.Persistence.getConnection
      EntryShares = Ledger.QueryHandlers.getEntrySharesByCategory
      UncategorizedByMonth = Ledger.QueryHandlers.getUncategorizedByMonth
      FirstEntryDate = Ledger.Persistence.loadFirstEntryDate }
