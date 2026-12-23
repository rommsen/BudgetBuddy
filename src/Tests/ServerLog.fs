/// Fängt, was der Server ins Fehler-Log schreibt (`eprintfn`), je Testfall getrennt.
///
/// Vorher leiteten zehn Kopien `Console.SetError` prozessweit um. Expecto läuft parallel: Fremde Zeilen landeten im
/// gefangenen Log, und ein Test, der gerade ins umgeleitete Log schrieb, warf „Cannot write to a closed TextWriter“
/// (Gate rot, 2026-12-23). Jetzt steht einmal ein Schreiber davor, der nur mitschreibt, was `work` selbst auslöst: das Ziel
/// hängt am Ausführungskontext (`AsyncLocal`) und geht in Async und Task mit.
module Tests.ServerLog

open System
open System.IO
open System.Text
open System.Threading

let private target = AsyncLocal<StringBuilder>()

type private RoutingWriter(original: TextWriter) =
    inherit TextWriter()
    override _.Encoding = original.Encoding
    override _.Write(value: char) =
        match target.Value with
        | null -> original.Write value
        | log -> lock log (fun () -> log.Append value |> ignore)
    override _.Write(value: string) =
        match target.Value with
        | null -> original.Write value
        | log -> lock log (fun () -> log.Append value |> ignore)
    override _.Write(buffer: char[], index: int, count: int) =
        match target.Value with
        | null -> original.Write(buffer, index, count)
        | log -> lock log (fun () -> log.Append(buffer, index, count) |> ignore)
    override _.Flush() = original.Flush()

let private installed = lazy (Console.SetError(new RoutingWriter(Console.Error)))

/// Das Ergebnis von `work` und alles, was es dabei ins Server-Log schrieb.
let capture (work: unit -> 'a) : 'a * string =
    installed.Force()
    let outer = target.Value
    let log = StringBuilder()
    target.Value <- log
    try
        let result = work ()
        result, lock log (fun () -> log.ToString())
    finally
        target.Value <- outer
