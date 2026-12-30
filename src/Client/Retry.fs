namespace Client

open Elmish
open Fable.Remoting.Client
#if FABLE_COMPILER
open Fable.Core
open Fable.Core.JsInterop
#endif

/// Warum ein schreibender Aufruf nicht gelang (Kassenbuch und Budget, ledger-y73w7): abgelehnt (der Server hat geantwortet,
/// nichts ist geschrieben, rot) oder abgebrochen (jede Ausnahme, auch ein Serverfehler mit Kennung: ob geschrieben wurde,
/// ist unklar, gelb, danach wird neu gelesen).
type CallFailure =
    | CallRefused of reason: string
    | CallBroken of message: string

/// Wiederholt lesende Abfragen und Befehle mit Befehls-Id, wenn der Browser die Verbindung abbricht.
/// Befund 2026-10-24 (Firefox, nach einem Deploy): "Http error (0)", obwohl der Server
/// die Anfrage mit 200 beantwortet hat. `reading` nur für lesende Aufrufe: ein abgebrochener
/// Schreibaufruf kann beim Server angekommen sein. Schreibende Aufrufe laufen nur über `command`,
/// dessen zweiter Versuch dieselbe Befehls-Id trägt (ADR 0084 Punkt 8). Ein Schreibaufruf ohne Id
/// wird nicht wiederholt.
[<RequireQualifiedAccess>]
module Retry =
    /// Pausen vor dem zweiten und dritten Versuch (zusammen 1,6 Sekunden).
    let defaultDelaysMs : int list = [ 400; 1200 ]

    /// Netzwerkfehler im Browser: Fable.Remoting meldet Status 0, wenn keine
    /// Antwort vom Server vorliegt. Andere Ausnahmen und andere Status gelten nicht.
    let isNetworkError (ex: exn) : bool =
        match ex with
        | :? ProxyRequestException as pre -> pre.StatusCode = 0
        | _ -> false

    let private readError (body: string) : string option =
#if FABLE_COMPILER
        try
            let error: obj = (JS.JSON.parse body)?error
            if jsTypeof error = "string" then Some (unbox<string> error) else None
        with _ ->
            None
#else
        try
            use json = System.Text.Json.JsonDocument.Parse body
            match json.RootElement.TryGetProperty "error" with
            | true, error when error.ValueKind = System.Text.Json.JsonValueKind.String -> Some (error.GetString ())
            | _ -> None
        with _ ->
            None
#endif

    let private logRaw (ex: exn) : unit =
#if FABLE_COMPILER
        Browser.Dom.console.warn ("Aufruf des Servers gescheitert:", ex.Message, ex)
#else
        ignore ex
#endif

    /// Der Grund für Roman zu einem gescheiterten Aufruf (infrastructure-wk8wp). Der rohe Text der Ausnahme ist englisch
    /// („Http error (0) from server occured …“) und geht nur in die Browser-Konsole. Ein Rumpf mit `error` ist der Satz
    /// aus `Api.remotingErrorResult` samt Kennung. Hängt der Aufrufer selbst einen Punkt an, nimmt er den des Grunds
    /// weg (`TrimEnd '.'`). Allein stehend beginnt der Grund groß (`ErrorDisplay.sentenceStart`).
    let failureText (ex: exn) : string =
        logRaw ex
        match ex with
        | :? ProxyRequestException as lost when lost.StatusCode = 0 -> "keine Verbindung zum Server"
        | :? ProxyRequestException as answered ->
            readError answered.ResponseText
            |> Option.filter (fun sentence -> sentence.Trim() <> "")
            |> Option.defaultValue $"Der Server antwortet mit Fehler {answered.StatusCode}"
        | _ -> "Die Antwort des Servers ließ sich nicht lesen. BB neu laden."

    /// Ein schreibender Aufruf ohne Wiederholung: Ablehnung und Abbruch kommen getrennt an (`CallFailure`). Der Weg der
    /// Befehle des Kassenbuchs (Wächter in `StructureGuardTests`).
    let sending (call: 'arg -> Async<Result<'a, string>>) (arg: 'arg) (answer: Result<'a, CallFailure> -> 'msg) : Cmd<'msg> =
        Cmd.OfAsync.either
            call
            arg
            (Result.mapError CallRefused >> answer)
            (fun ex -> answer (Error (CallBroken (failureText ex))))

    /// Wie `sending` für mehrere Aufrufe nacheinander, mit einer Antwort für alle: Eine Ablehnung hält die übrigen nicht auf,
    /// nach einem Abbruch geht keiner mehr hinaus. Die Ergebnisse davor bleiben erhalten, der abgebrochene steht am Ende.
    let sendingEach
        (call: 'arg -> Async<Result<'a, string>>)
        (args: 'arg list)
        (answer: ('arg * Result<'a, CallFailure>) list -> 'msg)
        : Cmd<'msg> =
        let rec sendFrom (sent: ('arg * Result<'a, CallFailure>) list) (left: 'arg list) =
            async {
                match left with
                | [] -> return List.rev sent
                | arg :: rest ->
                    match! call arg |> Async.Catch with
                    | Choice1Of2 result -> return! sendFrom ((arg, Result.mapError CallRefused result) :: sent) rest
                    | Choice2Of2 ex -> return List.rev ((arg, Error (CallBroken (failureText ex))) :: sent)
            }
        // `sendFrom` fängt jede Ausnahme selbst.
        Cmd.OfAsync.perform (sendFrom []) args answer

    /// Führt `run` aus und wiederholt es nach jeder Pause aus `delaysMs`, solange der
    /// Fehler als Netzwerkfehler gilt. Ergebnisse (auch fachliche Error-Werte) kommen
    /// unverändert zurück. Scheitert der letzte Versuch, wird dessen Ausnahme weitergereicht.
    let withRetry
        (isRetryable: exn -> bool)
        (delaysMs: int list)
        (sleep: int -> Async<unit>)
        (run: unit -> Async<'a>)
        : Async<'a> =
        let rec attempt (remaining: int list) : Async<'a> =
            async {
                let! outcome = run () |> Async.Catch
                match outcome with
                | Choice1Of2 value -> return value
                | Choice2Of2 ex ->
                    match remaining with
                    | delay :: rest when isRetryable ex ->
                        do! sleep delay
                        return! attempt rest
                    | _ -> return raise ex
            }
        attempt delaysMs

    /// Umhüllt eine lesende Remoting-Abfrage mit den Standardwerten (Browser).
    let reading (call: 'arg -> Async<'a>) : 'arg -> Async<'a> =
        fun arg -> withRetry isNetworkError defaultDelaysMs Async.Sleep (fun () -> call arg)

    /// Pause vor dem einen zweiten Versuch eines Befehls.
    let writingDelaysMs : int list = [ 400 ]

    /// Eine schreibende Absicht mit Befehls-Id: Die Id kommt einmal aus `newId`, beide Versuche bekommen
    /// dieselbe. Höchstens eine Wiederholung, nur nach Status 0. So erkennt der Server die Wiederholung
    /// (ADR 0084 Punkt 8).
    let commandWith (sleep: int -> Async<unit>) (newId: unit -> System.Guid) (call: System.Guid -> Async<'a>) : Async<'a> =
        async {
            let commandId = newId ()
            return! withRetry isNetworkError writingDelaysMs sleep (fun () -> call commandId)
        }

    /// `commandWith` mit der echten Pause und einer frischen Guid je Absicht (Browser).
    let command (call: System.Guid -> Async<'a>) : Async<'a> = commandWith Async.Sleep System.Guid.NewGuid call
