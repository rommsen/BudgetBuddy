module Tests.ServerLogTests

open System.Threading.Tasks
open Expecto

[<Tests>]
let tests =
    testList "Server-Log je Testfall" [
        // Bug: Die Umleitung galt prozessweit. Fremde Zeilen landeten im gefangenen Log, ein fremder Schreiber warf.
        test "Zwei Läufe zugleich fangen je nur ihre Zeilen, auch aus Async und Task" {
            let logOf (name: string) =
                Task.Run (fun () ->
                    Tests.ServerLog.capture (fun () ->
                        for i in 1..200 do
                            eprintfn "%s %d" name i
                        async { eprintfn "%s async" name } |> Async.RunSynchronously
                        (Task.Run (fun () -> eprintfn "%s task" name)).Wait ())
                    |> snd)
            let logs = Task.WhenAll([ for i in 1..4 -> logOf $"lauf{i}" ]).Result
            logs
            |> Array.iteri (fun i log ->
                let lines = log.Split('\n', System.StringSplitOptions.RemoveEmptyEntries)
                Expect.equal lines.Length 202 "alle eigenen Zeilen"
                Expect.all lines (fun l -> l.StartsWith $"lauf{i + 1} ") "keine fremde")
        }
    ]
