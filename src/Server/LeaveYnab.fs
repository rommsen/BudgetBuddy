/// Umschalten auf „ohne YNAB“ (Context `ynab-sync`, ynab-sync-f21nv, Etappe 4 Punkt 7, ADR 0112 Nachtrag ynab-sync-t62zr):
/// der Befehl `leaveYnab` hinter dem Knopf „Ohne YNAB weiter“ der Einstellungen. Er setzt die Einstellung
/// `YnabTarget.WithoutYnabSettingKey` einmal und nie zurück; „ohne YNAB“ ist Zustand, kein Ereignis (ADR 0083).
module Server.LeaveYnab

open System
open Shared.Domain
open Microsoft.Data.Sqlite

/// Das Umschalten läuft höchstens einmal zugleich: zwei gleichzeitige Aufrufe ergeben einen Lauf, der zweite sieht
/// danach „schon ohne YNAB“. Gebaut wie `Categories.CategoryCommandGuard`, aber eine eigene Sperre: das Deaktivieren
/// nimmt darunter die Sperre der Kategorie-Befehle, die nicht wiedereintrittsfähig ist. `internal`, damit ein Test das
/// Warten belegen kann.
module internal LeaveYnabGuard =
    let private gate = new Threading.SemaphoreSlim(1, 1)
    let private waiting = ref 0

    /// Wie viele Aufrufe gerade an der Sperre stehen.
    let waitingCount () : int = Threading.Volatile.Read(&waiting.contents)

    let exclusive (work: Async<'a>) : Async<'a> =
        async {
            Threading.Interlocked.Increment(&waiting.contents) |> ignore
            do! gate.WaitAsync() |> Async.AwaitTask
            Threading.Interlocked.Decrement(&waiting.contents) |> ignore
            try
                return! work
            finally
                gate.Release() |> ignore
        }

/// Der Satz, wenn der letzte Spiegel-Lauf vor dem Umschalten scheitert. Nichts ist umgeschaltet.
let lastMirrorFailedText (reason: string) : string =
    $"Letzter Abgleich mit YNAB gescheitert, nicht umgeschaltet: {reason}"

/// Der Grund, wenn der letzte Spiegel-Lauf mit einer Ausnahme endet. Ihr Text bleibt im Server-Log.
[<Literal>]
let MirrorThrewText = "Der Grund steht im Server-Log."

let private readSince (connect: unit -> SqliteConnection) : string option =
    use conn = connect ()
    Persistence.Settings.getPlainOn conn YnabTarget.WithoutYnabSettingKey
    |> Option.filter (fun value -> YnabTarget.isWithoutYnab (Some value))

/// Der gespeicherte Zeitpunkt „ohne YNAB seit“ als UTC, `None`, wenn er nicht lesbar ist.
let parseSince (raw: string) : DateTime option =
    match DateTime.TryParse(raw, Globalization.CultureInfo.InvariantCulture, Globalization.DateTimeStyles.RoundtripKind) with
    | true, value -> Some (value.ToUniversalTime())
    | false, _ -> None

/// Der Befehl ohne Settings und Netz. Unter der eigenen Sperre:
/// 1. Läuft BB schon ohne YNAB, ändert sich nichts: das Ergebnis ist `AlreadyWithoutYnab` mit dem ersten Zeitpunkt.
///    Ist der gespeicherte Zeitpunkt nicht lesbar, `NotSwitched` mit „BB läuft ohne YNAB.“.
/// 2. Nur mit `withLastMirror`: der letzte Spiegel-Lauf über `lastMirror` (live der Weg von „Jetzt spiegeln“ samt
///    Einzel-Flug-Schutz). Scheitert er, wird nichts gesetzt und nichts deaktiviert, der Fehler `LastMirrorFailed`
///    nennt den Grund.
/// 3. und 4. `Categories.leaveYnabInListWith`: prüfen, welche der in YNAB ausgeblendeten Kategorien und Gruppen sich
///    deaktivieren lassen, dann in einer Transaktion diese deaktivieren, das Merkmal „ausgeblendet“ überall auf 0 und
///    „ohne YNAB“ mit `now` (UTC) setzen. Scheitert ein Schreiben, ist nichts davon geschrieben.
///    Scheitert das, ist der Fehler `NotSwitched`.
/// Ohne letzten Abgleich deaktiviert BB nach den Merkmalen aus dem letzten gelungenen Spiegel-Lauf.
let leaveYnabWith
    (connect: unit -> SqliteConnection)
    (lastMirror: unit -> Async<Result<'summary, string>>)
    (figures: unit -> Async<Server.Budgeting.QueryHandlers.PickerFigures option>)
    (currentMonth: string)
    (now: DateTime)
    (withLastMirror: bool)
    : Async<Result<LeaveYnabResult, LeaveYnabError>> =
    LeaveYnabGuard.exclusive <| async {
        match readSince connect with
        | Some raw ->
            match parseSince raw with
            | Some since -> return Ok (AlreadyWithoutYnab since)
            | None -> return Error (NotSwitched YnabTarget.WithoutYnabText)
        | None ->
            let! mirrored =
                if not withLastMirror then
                    async.Return (Ok ())
                else
                    async {
                        try
                            let! result = lastMirror ()
                            return result |> Result.map ignore
                        with ex ->
                            eprintfn "Letzter Spiegel-Lauf vor „ohne YNAB“ gescheitert: %O" ex
                            return Error MirrorThrewText
                    }
            match mirrored with
            | Error reason -> return Error (LastMirrorFailed (lastMirrorFailedText reason))
            | Ok () ->
                let switchOver (conn: SqliteConnection) (tx: SqliteTransaction) =
                    Persistence.Settings.setPlainInTransaction
                        conn
                        tx
                        YnabTarget.WithoutYnabSettingKey
                        (now.ToString("o", Globalization.CultureInfo.InvariantCulture))
                        now
                match! Server.Budgeting.Categories.leaveYnabInListWith connect figures currentMonth now switchOver with
                | Error message -> return Error (NotSwitched message)
                | Ok stayed -> return Ok (SwitchedToWithoutYnab (now, stayed))
    }
