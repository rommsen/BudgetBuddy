// Ladezeit des Budgets je Schritt im Server-Log (budgeting-j0n8b). Messung für die Entscheidung, ob BB für das Budget
// ein Readmodel braucht: je Anfrage `getBudgetMonth`, `getTargetCheck` und `getBudgetFrame` genau eine Zeile mit der
// Gesamtzeit, der Zeit je Schritt der Kette ab dem Anker und einigen Anzahlen. Nie Beträge, Namen, Ids oder
// Fehlertexte.

module Server.Budgeting.ReadTiming

open System.Collections.Generic

/// Misst die Schritte genau einer Anfrage. `ticks` liefert einen monotonen Zählerstand (in der Produktion
/// `Stopwatch.GetTimestamp`), `ticksPerSecond` seine Auflösung (`Stopwatch.Frequency`). Keine Tageszeit, nur Dauer.
/// Innerhalb einer Anfrage laufen alle Schritte nacheinander (`let!`), deshalb genügt ein nicht threadsicherer Speicher
/// je Instanz. `ReadTimer.Off` misst nichts und speichert nichts, er darf von allen Aufrufern geteilt werden.
type ReadTimer private (ticks: unit -> int64, ticksPerSecond: int64, active: bool) =
    let times = Dictionary<string, int64>()
    let counts = Dictionary<string, int64>()

    static let off = ReadTimer((fun () -> 0L), 1L, false)

    let add (store: Dictionary<string, int64>) (key: string) (value: int64) =
        match store.TryGetValue key with
        | true, before -> store[key] <- before + value
        | _ -> store[key] <- value

    let millisOf (elapsedTicks: int64) = elapsedTicks * 1000L / ticksPerSecond

    new(ticks: unit -> int64, ticksPerSecond: int64) = ReadTimer(ticks, ticksPerSecond, true)

    /// Misst nichts, kostet nichts: für alle Aufrufer, die nicht messen.
    static member Off: ReadTimer = off

    /// Führt `work` aus und addiert die Dauer zum Schritt `step`; zwei Aufrufe desselben Schritts summieren sich. Wirft
    /// `work`, zählt die Dauer bis dahin, und die Ausnahme geht weiter.
    member _.Time (step: string) (work: unit -> Async<'T>) : Async<'T> =
        if not active then
            work ()
        else
            async {
                let start = ticks ()
                try
                    return! work ()
                finally
                    add times step (ticks () - start)
            }

    /// Addiert `n` zur Anzahl `name`.
    member _.Count (name: string) (n: int) : unit =
        if active then add counts name (int64 n)

    /// Der Zählerstand zu Beginn der Anfrage, für `MillisSince`.
    member _.Start() : int64 = if active then ticks () else 0L

    /// Ganze Millisekunden seit `start`.
    member _.MillisSince(start: int64) : int64 = if active then millisOf (ticks () - start) else 0L

    /// Die gesammelten Zeiten je Schritt in ganzen Millisekunden.
    member _.Millis: Map<string, int64> =
        times |> Seq.map (fun pair -> pair.Key, millisOf pair.Value) |> Map.ofSeq

    /// Die gesammelten Anzahlen.
    member _.Counts: Map<string, int64> =
        counts |> Seq.map (fun pair -> pair.Key, pair.Value) |> Map.ofSeq

/// Wie die Anfrage endete: `Ok`, `Error` oder Ausnahme. Kein Fehlertext, die Ursache steht in den bestehenden Zeilen
/// von `logBestEffortFailure` und `logReadFailure`.
type ReadOutcome =
    | ReadOk
    | ReadFailed
    | ReadThrew

/// Welche Zeile: mit den Schritten der Kette für den Monat (gültiger Monatsschlüssel oder `ungültig`) oder nur die
/// Gesamtzeit (Rahmen).
type ReadShape =
    | ChainRead of month: string
    | TotalOnly

/// Der Monat für die Zeile aus dem Ergebnis von `Validation.validateMonthKey`: der geprüfte Schlüssel, sonst
/// `ungültig`. Nie der rohe Text vom Client, er könnte Namen oder Beträge tragen.
let monthOfValidated (validated: Result<string, 'E>) : string =
    match validated with
    | Ok key -> key
    | Error _ -> "ungültig"

/// Die Schritte der Kette in der Reihenfolge der Zeile. Die oberste Ebene (`anker`, `summen`, `monate`) zählt für
/// `rest_ms`; `ereignisse_*` und `kb_*` liegen innerhalb von `summen` und `monate`.
let private chainSteps =
    [ "anker"; "summen"; "ereignisse_bis_anker"; "monate"; "ereignisse_monate"; "kb_kategorien"; "kb_erste_buchung"
      "kb_aktivitaet"; "kb_nicht_in_ynab"; "kb_unkategorisiert"; "kb_salden" ]

let private topLevelSteps = [ "anker"; "summen"; "monate" ]

let private chainCounts =
    [ "kette_monate"; "kategorien"; "ereignisse_bis_anker"; "ereignisse_monate"; "buchungen_nicht_in_ynab" ]

let private outcomeText (outcome: ReadOutcome) : string =
    match outcome with
    | ReadOk -> "ok"
    | ReadFailed -> "fehler"
    | ReadThrew -> "ausnahme"

/// Die Zeile einer Anfrage: Präfix `Budget-Ladezeit:`, dann Paare `schlüssel=wert` in fester Reihenfolge, Zeiten in
/// ganzen Millisekunden. Ein Schritt, der nicht lief, steht mit `0`, damit jede Zeile einer Anfrage dieselben Spalten
/// hat. `rest_ms` ist die Gesamtzeit ohne die oberste Ebene der Kette, nie negativ.
let lineOf
    (request: string)
    (shape: ReadShape)
    (ynab: bool)
    (outcome: ReadOutcome)
    (totalMs: int64)
    (millis: Map<string, int64>)
    (counts: Map<string, int64>)
    : string =
    let valueIn (store: Map<string, int64>) key = store |> Map.tryFind key |> Option.defaultValue 0L
    let head = [ "anfrage", request ]
    let common = [ "ynab", (if ynab then "ja" else "nein"); "ergebnis", outcomeText outcome; "gesamt_ms", string totalMs ]
    let pairs =
        match shape with
        | TotalOnly -> head @ common
        | ChainRead month ->
            let top = topLevelSteps |> List.sumBy (valueIn millis)
            head
            @ [ "monat", month ]
            @ common
            @ (chainSteps |> List.map (fun step -> $"{step}_ms", string (valueIn millis step)))
            @ [ "rest_ms", string (max 0L (totalMs - top)) ]
            @ (chainCounts |> List.map (fun name -> name, string (valueIn counts name)))
    "Budget-Ladezeit: " + (pairs |> List.map (fun (key, value) -> $"{key}={value}") |> String.concat " ")

/// Misst die ganze Anfrage `work` mit `timer` und schreibt danach genau eine Zeile über `write`: `ok` bei `Ok`,
/// `fehler` bei `Error`, `ausnahme`, wenn `work` wirft. Die Ausnahme geht weiter. `gesamt_ms` zählt nur `work`, also
/// ohne das, was der Aufrufer vorher tut (in `Api.budgetApiWith` das Lesen des YNAB-Ziels), und ohne die
/// Serialisierung der Antwort durch Fable.Remoting danach.
let timedRead
    (write: string -> unit)
    (timer: ReadTimer)
    (request: string)
    (shape: ReadShape)
    (ynab: bool)
    (work: unit -> Async<Result<'T, 'E>>)
    : Async<Result<'T, 'E>> =
    async {
        let start = timer.Start()
        let outcome = ref ReadThrew
        try
            let! result = work ()
            outcome.Value <- (match result with Ok _ -> ReadOk | Error _ -> ReadFailed)
            return result
        finally
            write (lineOf request shape ynab outcome.Value (timer.MillisSince start) timer.Millis timer.Counts)
    }
