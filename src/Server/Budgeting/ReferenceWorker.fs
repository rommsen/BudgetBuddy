/// YNAB-Referenz im Hintergrund (Context `budgeting`, budgeting-r6c4t und budgeting-f9m2x, ADR 0107 Punkt 3): Der
/// Dienst liest `GET /months` für das Kettenende L, dann die 24 abgeschlossenen Monate, den laufenden und die Monate
/// danach bis L per `GET /months/{m}`, einen je 30 Sekunden, und am Ende den ersten erneut als Konsistenzprüfung. Er
/// nimmt keine Monatssperre, ruft nie `observeMonth` auf und schreibt weder in den YNAB-Stand (`ynab_month_snapshot*`)
/// noch in `events`, nur in die Referenz und den Vergleich (Zustand). Danach und bei jedem Start rechnet er den
/// Ein-Schritt-Rücktest und den Ketten-Rücktest ohne YNAB-Aufruf. Fehler gehen nur ins Log.
module Server.Budgeting.ReferenceWorker

open System
open System.Threading
open Microsoft.Data.Sqlite
open Microsoft.Extensions.Hosting
open Microsoft.FSharp.Reflection
open Shared.Domain
open Shared.Budgeting
open Server.Budgeting.Domain
open Server.Budgeting.TakeoverWorker

/// Was der Dienst braucht. `Settings` liefert Token und Standard-Budget (`None`, wenn eines fehlt), `FetchMonths` die
/// Monatsschlüssel aus YNAB (`GET /months`), `FetchMonth` einen Monat aus YNAB, `LoadReference` und `HoldReference`
/// die Referenz, `SaveComparisons month kind rows at` ersetzt die Vergleichszeilen eines Monats, `LoadBbMonths months
/// categoryIds` liefert BBs Eingaben für den Ketten-Rücktest.
type ReferencePort = {
    Settings: unit -> Async<YnabAccess option>
    FetchMonths: string -> YnabBudgetId -> Async<YnabResult<string list>>
    FetchMonth: string -> YnabBudgetId -> string -> Async<YnabResult<YnabMonth>>
    LoadReference: unit -> Async<Result<YnabReference option, string>>
    HoldReference: YnabReference -> Async<Result<unit, string>>
    SaveComparisons: string -> string -> BalanceComparison list -> DateTime -> Async<Result<unit, string>>
    LoadBbMonths: string list -> Guid list -> Async<Result<Map<string, BbMonth>, string>>
}

/// Referenz, Vergleich und Soll auf der Datenbank hinter `connect`, Settings, YNAB und Kassenbuch aus den Parametern.
let referencePortWith
    (connect: unit -> SqliteConnection)
    (settings: unit -> Async<YnabAccess option>)
    (fetchMonth: string -> YnabBudgetId -> string -> Async<YnabResult<YnabMonth>>)
    (fetchMonths: string -> YnabBudgetId -> Async<YnabResult<string list>>)
    (ledger: QueryHandlers.LedgerInputPort)
    : ReferencePort =
    { Settings = settings
      FetchMonths = fetchMonths
      FetchMonth = fetchMonth
      LoadReference = Budgeting.Persistence.loadYnabReferenceWith connect
      HoldReference = Budgeting.Persistence.holdYnabReferenceWith connect
      SaveComparisons = Budgeting.Persistence.replaceBalanceComparisonsWith connect
      LoadBbMonths = QueryHandlers.bbMonthsWith (Budgeting.Persistence.loadMonthsEventsWith connect) ledger }

/// Der Abstand zwischen zwei Monatsaufrufen.
let fetchSpacing = TimeSpan.FromSeconds 30.0

/// Der Abstand zwischen zwei Prüfungen, ob die Referenz noch gilt.
let checkInterval = TimeSpan.FromHours 6.0

/// Was ein Lauf ergab.
[<RequireQualifiedAccess>]
type ReferenceOutcome =
    /// Die gehaltene Referenz gilt noch, kein YNAB-Aufruf.
    | Fresh
    /// Die Referenz ist neu gelesen und festgehalten, mit der Zahl der Monate.
    | Refreshed of months: int
    /// YNAB kennt keinen der Monate (jeder Aufruf 404): nichts festgehalten, nichts verglichen.
    | NoMonths
    /// Der erneut gelesene erste Monat weicht ab: nichts festgehalten, nichts verglichen.
    | Inconsistent of month: string
    /// YNAB meldet 429, 401 oder einen anderen Fehler, oder Token und Budget fehlen (wie `TakeoverWorker`).
    | Ynab of TakeoverOutcome
    /// Referenz lokal nicht lesbar oder nicht festzuhalten, oder der Lauf warf.
    | LocalFailed of cause: string

/// Die Wartezeit nach einem Lauf: nach YNAB-Fehlern und fehlenden Settings wie `TakeoverWorker` (`nextDelay`), nach
/// einem lokalen Fehler oder einer abweichenden Konsistenzprüfung 15 Minuten, sonst bis zur nächsten Prüfung. Ohne
/// gelesenen Monat ebenfalls bis zur nächsten Prüfung: ein früherer Versuch kostete wieder 25 Aufrufe für dieselbe Antwort.
let delayAfter (outcome: ReferenceOutcome) : TimeSpan =
    match outcome with
    | ReferenceOutcome.Fresh
    | ReferenceOutcome.Refreshed _
    | ReferenceOutcome.NoMonths -> checkInterval
    | ReferenceOutcome.Ynab takeover -> nextDelay takeover
    | ReferenceOutcome.Inconsistent _
    | ReferenceOutcome.LocalFailed _ -> TimeSpan.FromMinutes 15.0

let private caseName (error: YnabError) : string =
    let case, _ = FSharpValue.GetUnionFields(error, typeof<YnabError>)
    case.Name

let private ynabOutcome (error: YnabError) : TakeoverOutcome =
    match error with
    | YnabError.RateLimitExceeded _ -> TakeoverOutcome.RateLimited
    | YnabError.Unauthorized _ -> TakeoverOutcome.Unauthorized
    | other -> TakeoverOutcome.Failed (TakeoverFailure.Ynab other)

/// Die Zeile im Server-Log nach einem Lauf, `None` ohne Zeile. Nie ein Token, nie ein Betrag.
let logLine (previous: ReferenceOutcome option) (current: ReferenceOutcome) : string option =
    let repeated = previous = Some current
    match current with
    | ReferenceOutcome.Fresh -> None
    | ReferenceOutcome.Refreshed months -> Some $"YNAB-Referenz: {months} Monate gelesen"
    | ReferenceOutcome.NoMonths -> Some "YNAB-Referenz: kein Monat gelesen, nichts festgehalten"
    | ReferenceOutcome.Inconsistent month ->
        Some $"YNAB-Referenz verworfen, kein Vergleich: Monat {month} hat sich während des Lesens geändert"
    | ReferenceOutcome.Ynab TakeoverOutcome.NotConfigured when repeated -> None
    | ReferenceOutcome.Ynab TakeoverOutcome.NotConfigured -> Some "YNAB-Referenz wartet: Token oder Budget fehlen in den Settings"
    | ReferenceOutcome.Ynab TakeoverOutcome.Unauthorized when repeated -> None
    | ReferenceOutcome.Ynab TakeoverOutcome.Unauthorized -> Some "YNAB-Referenz gescheitert: Unauthorized"
    | ReferenceOutcome.Ynab TakeoverOutcome.RateLimited -> Some "YNAB-Referenz: Rate-Grenze erreicht, nächster Versuch in 15 Minuten"
    | ReferenceOutcome.Ynab (TakeoverOutcome.Failed (TakeoverFailure.Ynab error)) -> Some $"YNAB-Referenz gescheitert: {caseName error}"
    | ReferenceOutcome.Ynab other -> Some $"YNAB-Referenz gescheitert: {other}"
    | ReferenceOutcome.LocalFailed cause -> Some $"YNAB-Referenz gescheitert: {cause}"

let private saveAll
    (port: ReferencePort)
    (clock: unit -> DateTime)
    (log: string -> unit)
    (label: string)
    (kind: string)
    (months: (string * BalanceComparison list) list)
    : Async<unit> =
    async {
        for month, rows in months do
            match! port.SaveComparisons month kind rows (clock ()) with
            | Ok () -> log (backtestLogLine label month rows)
            | Error cause -> log $"{label} {month} gescheitert: {cause}"
    }

/// Der Ketten-Rücktest aus der Referenz mit BBs Soll und Kassenbuch, ohne YNAB-Aufruf: je Monat die Zeilen der Art
/// `Rücktest-Kette` ersetzen, eine Log-Zeile mit Anzahlen und jeder Hinweis, warum die Kette später beginnt.
let private chainBacktestRun (port: ReferencePort) (clock: unit -> DateTime) (log: string -> unit) (reference: YnabReference) : Async<unit> =
    async {
        try
            let months = reference.Months |> List.map (fun m -> m.Month)
            let categoryIds = reference.Months |> List.collect (fun m -> m.Categories |> List.map (fun c -> c.Id)) |> List.distinct
            match! port.LoadBbMonths months categoryIds with
            | Error cause -> log $"Ketten-Rücktest gescheitert: {cause}"
            | Ok bbMonths ->
                let result = chainBacktest reference bbMonths
                result.Notes |> List.iter log
                do! saveAll port clock log "Ketten-Rücktest" ChainBacktestKind result.Months
        with ex ->
            log $"Ketten-Rücktest gescheitert: {ex.GetType().Name}"
    }

/// Die Rücktests aus der gehaltenen Referenz, ohne YNAB-Aufruf: zuerst der Ein-Schritt-Rücktest, dann der
/// Ketten-Rücktest. Je Monat die Vergleichszeilen ersetzen und eine Log-Zeile mit Anzahlen. Ein Fehler beim Rechnen
/// oder Speichern steht im Log und endet hier; ein Fehler im Ein-Schritt-Rücktest hält den Ketten-Rücktest nicht auf.
let backtest (port: ReferencePort) (clock: unit -> DateTime) (log: string -> unit) : Async<unit> =
    async {
        let! held =
            async {
                try
                    match! port.LoadReference () with
                    | Error cause ->
                        log $"Ein-Schritt-Rücktest gescheitert: {cause}"
                        return None
                    | Ok held -> return held
                with ex ->
                    log $"Ein-Schritt-Rücktest gescheitert: {ex.GetType().Name}"
                    return None
            }
        match held with
        | None -> ()
        | Some reference ->
            try
                do! saveAll port clock log "Ein-Schritt-Rücktest" OneStepBacktestKind (oneStepBacktest reference)
            with ex ->
                log $"Ein-Schritt-Rücktest gescheitert: {ex.GetType().Name}"
            do! chainBacktestRun port clock log reference
    }

/// Liest die Monate der Referenz nacheinander, nach jedem Aufruf `delay fetchSpacing`. Ein Monat, den YNAB nicht
/// kennt (404), fehlt in der Referenz. Jeder andere Fehler bricht den Lauf ab. Ein 429 oder ein anderer Fehler mitten
/// im Lauf verwirft die bis dahin gelesenen Monate, der nächste Lauf beginnt wieder von vorn (im Normalfall 28 Aufrufe). Das ist so
/// gewollt: bei 30 Sekunden Abstand bleibt der Dienst auch mit Wiederholungen unter 200 Aufrufen je Stunde.
let private fetchAll
    (port: ReferencePort)
    (access: YnabAccess)
    (delay: TimeSpan -> Async<unit>)
    (months: string list)
    : Async<Result<YnabMonth list, YnabError>> =
    let rec go (remaining: string list) (fetched: YnabMonth list) =
        async {
            match remaining with
            | [] -> return Ok (List.rev fetched)
            | month :: rest ->
                let! result = port.FetchMonth access.Token access.Budget month
                do! delay fetchSpacing
                match result with
                | Ok found -> return! go rest (found :: fetched)
                | Error (YnabError.MonthNotOpen _) -> return! go rest fetched
                | Error e -> return Error e
        }
    go months []

/// Die Monate, die ein Lauf liest: die Referenzmonate zum laufenden und die Monate danach bis zum Kettenende L.
/// Liegt L zu weit hinten, nur die Referenzmonate und eine Log-Zeile mit Grund.
let private monthsToFetch (current: string) (chainEnd: string option) (log: string -> unit) : string list =
    match chainEnd with
    | None -> referenceMonths current
    | Some last ->
        match monthsUntilChainEnd current last with
        | Ok following -> referenceMonths current @ following
        | Error reason ->
            log $"YNAB-Referenz liest keinen Folgemonat: {reason}. Die Rückrechnung von Zu verteilen rechnet nicht"
            referenceMonths current

/// Ein Lauf: gilt die Referenz noch, nichts. Sonst `GET /months` für das Kettenende L, alle Monate bis L lesen, den
/// ersten erneut lesen und nur bei gleichem Ergebnis die Referenz festhalten und die Rücktests rechnen. Im Normalfall
/// (L = laufender Monat + 1) 28 Aufrufe, höchstens 39.
let referenceStep
    (port: ReferencePort)
    (berlinZone: TimeZoneInfo)
    (clock: unit -> DateTime)
    (delay: TimeSpan -> Async<unit>)
    (log: string -> unit)
    : Async<ReferenceOutcome> =
    async {
        match! port.Settings () with
        | None -> return ReferenceOutcome.Ynab TakeoverOutcome.NotConfigured
        | Some access ->
            let now = clock ()
            let current = currentMonthKey (berlinToday berlinZone now)
            match! port.LoadReference () with
            | Error cause -> return ReferenceOutcome.LocalFailed cause
            | Ok held when referenceIsFresh now current held -> return ReferenceOutcome.Fresh
            | Ok _ ->
                let! known = port.FetchMonths access.Token access.Budget
                do! delay fetchSpacing
                match known with
                | Error e -> return ReferenceOutcome.Ynab (ynabOutcome e)
                | Ok keys ->
                    let chainEnd = if List.isEmpty keys then None else Some (List.max keys)
                    match! fetchAll port access delay (monthsToFetch current chainEnd log) with
                    | Error e -> return ReferenceOutcome.Ynab (ynabOutcome e)
                    | Ok [] -> return ReferenceOutcome.NoMonths
                    | Ok (first :: _ as months) ->
                        let! again = port.FetchMonth access.Token access.Budget first.Month
                        match again with
                        | Error e -> return ReferenceOutcome.Ynab (ynabOutcome e)
                        | Ok again when not (sameYnabMonth first again) -> return ReferenceOutcome.Inconsistent first.Month
                        | Ok _ ->
                            match! port.HoldReference { Months = months; FetchedAt = clock (); ChainEnd = chainEnd } with
                            | Error cause -> return ReferenceOutcome.LocalFailed cause
                            | Ok () ->
                                logLine None (ReferenceOutcome.Refreshed (List.length months)) |> Option.iter log
                                match chainEnd |> Option.bind (fun last -> months |> List.tryFind (fun m -> m.Month = last)) with
                                | Some last ->
                                    match chainEndInputs last with
                                    | [] -> ()
                                    | cases ->
                                        let named = String.concat ", " cases
                                        log $"YNAB-Referenz: Kettenende {last.Month} trägt {named}, YNABs Fenster reicht weiter als erwartet. BB rechnet mit YNABs Zu verteilen dieses Monats"
                                | None -> ()
                                do! backtest port clock log
                                return ReferenceOutcome.Refreshed (List.length months)
    }

/// Die Schleife des Dienstes: zuerst der Rücktest aus der gehaltenen Referenz, dann Lauf, Log, warten nach
/// `delayAfter`, ohne Ende. Eine Ausnahme im Lauf wird zu `LocalFailed` mit dem Typnamen.
let runWith
    (port: ReferencePort)
    (berlinZone: TimeZoneInfo)
    (clock: unit -> DateTime)
    (delay: TimeSpan -> Async<unit>)
    (log: string -> unit)
    : Async<unit> =
    let rec loop (previous: ReferenceOutcome option) =
        async {
            let! outcome =
                async {
                    try
                        return! referenceStep port berlinZone clock delay log
                    with ex ->
                        return ReferenceOutcome.LocalFailed (ex.GetType().Name)
                }
            match outcome with
            | ReferenceOutcome.Refreshed _ -> ()
            | _ -> logLine previous outcome |> Option.iter log
            do! delay (delayAfter outcome)
            return! loop (Some outcome)
        }
    async {
        do! backtest port clock log
        return! loop None
    }

/// Der Hintergrunddienst (Vorbild `TakeoverWorker`). Registriert nur in `Program.fs`, im TestServer läuft er nie.
/// Der erste Lauf läuft auf dem Thread-Pool, der Serverstart wartet nicht auf YNAB.
type ReferenceWorker(port: ReferencePort, berlinZone: TimeZoneInfo, clock: unit -> DateTime, delay: TimeSpan -> Async<unit>) =
    inherit BackgroundService()

    override _.ExecuteAsync(stopping: CancellationToken) =
        task {
            try
                do!
                    Async
                        .StartAsTask(runWith port berlinZone clock delay (eprintfn "%s"), cancellationToken = stopping)
                        .WaitAsync(stopping)
            with :? OperationCanceledException -> ()
        }
