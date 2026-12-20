module LedgerWriteGuardProbe

// Gemeinsamer Test-Helfer für die Schreib-Sperre (ADR 0055 Punkt 6, ledger-kfd5m): "der Befehl wartet, solange ein
// anderer die Sperre hält". Jeder Kassenbuch-Befehl, der ein Ereignis schreibt (und mit YNAB-Ziel danach pusht), läuft
// unter `WriteGuard.exclusive`. Der Helfer hält die Sperre selbst fest, startet den Befehl, lässt den Test prüfen, dass
// noch kein Ereignis und kein Push da sind, und gibt die Sperre danach frei. Bis ledger-wy10y hielt er dafür einen
// gesperrten Spiegel-Lauf fest; den Lauf gibt es nicht mehr (ADR 0119), die Sperre bleibt.
//
// Die Sperre ist prozessweit, Expecto lässt Testlisten aber parallel laufen. Darum laufen alle Tests, die die Sperre
// festhalten, über `serialized` nacheinander, auch über Dateien hinweg.

open System
open System.Threading
open System.Threading.Tasks
open Expecto
open Ledger.CommandHandlers

let private serial = new SemaphoreSlim(1, 1)

/// Führt `body` aus, während kein anderer Test die Schreib-Sperre festhält.
let serialized (body: unit -> 'a) : 'a =
    serial.Wait()
    try
        body ()
    finally
        serial.Release() |> ignore

/// Wie lange der Befehl höchstens laufen darf, ohne die Sperre: ein Befehl gegen die
/// In-Memory-DB mit Push-Probe ist in dieser Zeit fertig. Wartet er auf die Sperre, ist er
/// es nicht.
let private commandHeadStartMs = 300

/// GIVEN die Schreib-Sperre ist gehalten, WHEN `command` startet, THEN ist `command` nach `commandHeadStartMs` nicht
/// fertig, und `whileHeld` (Ereignisse und Push-Aufrufe prüfen) läuft, solange die Sperre gehalten ist. Danach wird sie
/// freigegeben; der Helfer wartet auf den Befehl und liefert sein Ergebnis.
let commandWaitsForWriteGuard (whileHeld: unit -> unit) (command: Async<'a>) : 'a =
    serialized (fun () ->
        let held = TaskCompletionSource<unit>()
        let release = TaskCompletionSource<unit>()
        let holder =
            Async.StartAsTask(
                WriteGuard.exclusive (
                    async {
                        held.TrySetResult () |> ignore
                        do! Async.AwaitTask release.Task
                    }
                )
            )
        try
            Expect.isTrue (held.Task.Wait 5000) "die Sperre ist gehalten"
            let commandTask = Async.StartAsTask command
            Thread.Sleep commandHeadStartMs
            Expect.isFalse commandTask.IsCompleted "der Befehl wartet auf die Sperre"
            whileHeld ()
            release.TrySetResult () |> ignore
            Expect.isTrue (holder.Wait 5000) "Sperre freigegeben"
            Expect.isTrue (commandTask.Wait 5000) "Befehl beendet"
            commandTask.Result
        finally
            release.TrySetResult () |> ignore)
