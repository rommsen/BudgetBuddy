module ConsoleDeadlockTests

// Regressionstest für infrastructure-h4q8n: der Expecto-Lauf blieb ohne Ausgabe stehen (einmal 3 h 51 min).
//
// Ursache laut Stackdump (dotnet-stack, 2026-12-03): eine Verklemmung zweier Sperren.
// Expecto leitet Console.Out auf seinen ANSIOutputWriter um. Schreibt Code unter Test auf die Konsole
// (etwa `printfn` im YNAB-Client, bis ynab-sync-h9s8f), hält der Thread die Sperre von Console.Out und wartet auf
// Expectos Puffer-Sperre. Gleichzeitig hält Expectos Logger die Puffer-Sperre und schreibt den Puffer auf den
// Schreiber, den er beim Start als Console.Out vorgefunden hat. Ist das der Konsolen-Schreiber von .NET, sperrt
// `UnixConsoleStream.Write` dabei `lock (Console.Out)`, also genau die Sperre, die der erste Thread hält.
//
// `installConsoleWithoutLock` (Main.fs, vor dem Start von Expecto) gibt Expecto deshalb einen Schreiber über einen
// FileStream auf Deskriptor 1, der Console.Out nicht sperrt. Dieser Test prüft den Schreiber, den Expecto
// tatsächlich hält: er schreibt darauf, während ein anderer Thread die Sperre von Console.Out hält.
//
// Die Verklemmung braucht beides: Expecto hat Console.Out umgeleitet (`inited`), und sein Ziel-Schreiber sperrt
// Console.Out. Im Direktaufruf der Tests.dll (Gate) setzt `main` den Schalter `directRunSwitch`; dann
// verlangt der Test die Umleitung und die strenge Prüfung, sonst ist er rot (etwa wenn eine Expecto-Version den
// Zeitpunkt der Umleitung ändert und die Prüfung sonst still nichts mehr prüfen würde). Unter `dotnet test`
// (YoloDev-Adapter) läuft `main` nie, der Schalter fehlt. Der Adapter gibt Expecto dort eigenen Logger und Printer:
// Expecto leitet Console.Out nicht um, die Sperrkette entsteht nicht. Dann prüft der Test genau das (keine Umleitung).

open System
open System.IO
open System.Threading
open Expecto

/// Zustand von Expectos ANSIOutputWriter (intern in Expecto 10.2.1): ob er Console.Out umgeleitet hat (`inited`) und
/// mit welchem Schreiber er seinen Puffer auf die echte Konsole bringt (`origStdOut`). `None`: noch nicht angelegt,
/// dann ist auch nichts umgeleitet. Fehlt ein Typ oder Feld, haben sich Expectos Interna geändert: dann ist dieser
/// Test neu zu prüfen, statt still grün zu sein.
let private expectoWriter () : (bool * TextWriter) option =
    let flags = Reflection.BindingFlags.NonPublic ||| Reflection.BindingFlags.Public
    let writerModule = typeof<Expecto.Test>.Assembly.GetType "Expecto.Logging.ANSIOutputWriter"
    if isNull writerModule then failtest "Expecto.Logging.ANSIOutputWriter nicht gefunden (Expecto-Interna geändert)"
    let instanceProp = writerModule.GetProperty("instance", flags ||| Reflection.BindingFlags.Static)
    if isNull instanceProp then failtest "ANSIOutputWriter.instance nicht gefunden (Expecto-Interna geändert)"
    let cell = instanceProp.GetValue null
    let contents = cell.GetType().GetProperty("contents").GetValue cell
    if isNull contents then
        None
    else
        let writer = contents.GetType().GetProperty("Value").GetValue contents
        let field name =
            let f = writer.GetType().GetField(name, flags ||| Reflection.BindingFlags.Instance)
            if isNull f then failtest $"ANSIOutputWriter.T.{name} nicht gefunden (Expecto-Interna geändert)"
            f.GetValue writer
        Some(field "inited" :?> bool, field "origStdOut" :?> TextWriter)

/// Schreibt auf `target`, während ein anderer Thread die Sperre von Console.Out hält; true, wenn das Schreiben
/// innerhalb von 3 Sekunden fertig ist.
let private writesWhileConsoleLocked (target: TextWriter) : bool =
    let held = new ManualResetEventSlim(false)
    let release = new ManualResetEventSlim(false)
    // Spielt den Testfall nach, der gerade in Console.Out schreibt und dabei dessen Sperre hält.
    let holder =
        Thread(fun () ->
            lock Console.Out (fun () ->
                held.Set()
                release.Wait(TimeSpan.FromSeconds 10.) |> ignore))
    holder.IsBackground <- true
    holder.Start()
    try
        Expect.isTrue (held.Wait(TimeSpan.FromSeconds 5.)) "Sperre von Console.Out nicht erhalten"
        // Was Expectos Logger unter seiner Puffer-Sperre tut: Text auf den gemerkten Schreiber, dann Flush.
        // "\u001b[0m" setzt nur die Farbe zurück, das hängt Expecto an jede Zeile ohnehin an.
        // Eigener Thread statt Task.Run: unter Last ist der Thread-Pool von Expecto belegt, eine Aufgabe dort
        // startete womöglich erst nach Ablauf der Frist, und der Test würde falsch rot.
        let writer = Thread(fun () -> target.Write "\u001b[0m"; target.Flush())
        writer.IsBackground <- true
        writer.Start()
        writer.Join(TimeSpan.FromSeconds 3.)
    finally
        release.Set()
        holder.Join(TimeSpan.FromSeconds 10.) |> ignore

/// AppContext-Schalter, den `main` (Main.fs) vor dem Start von Expecto setzt: markiert den Direktaufruf der Tests.dll.
/// Unter `dotnet test` fehlt er, weil `main` dort nie läuft.
let directRunSwitch = "BudgetBuddy.Tests.DirectRun"

/// true, wenn `main` gelaufen ist (Direktaufruf der Tests.dll, also das Gate), false unter `dotnet test`.
let private isDirectRun () =
    match AppContext.TryGetSwitch directRunSwitch with
    | true, on -> on
    | _ -> false

/// Der Schreiber, an den Console.Out weiterreicht: Console.Out ist ein `SyncTextWriter` um den eigentlichen Schreiber.
let private innerConsoleWriter () : TextWriter =
    let out = Console.Out
    match out.GetType().GetField("_out", Reflection.BindingFlags.NonPublic ||| Reflection.BindingFlags.Instance) with
    | null -> failtest $"{out.GetType().FullName}._out nicht gefunden (.NET-Interna geändert): Test neu prüfen"
    | f -> f.GetValue out :?> TextWriter

[<Tests>]
let tests =
    testList "Konsole im Testlauf" [
        testCase "Expecto schreibt auf die Konsole, ohne auf die Sperre von Console.Out zu warten" <| fun () ->
            match isDirectRun (), expectoWriter () with
            | _, Some(true, target) ->
                Expect.isTrue (writesWhileConsoleLocked target)
                    $"Expectos Konsolen-Schreiber ({target.GetType().FullName}) wartet auf die Sperre von Console.Out: \
                      so verklemmt sich der Lauf, sobald Code unter Test auf die Konsole schreibt"
            | true, state ->
                // Im Direktaufruf leitet Expecto 10.2.1 Console.Out vor dem ersten Testfall um. Tut es das nicht mehr,
                // prüft der Test die Verklemmung nicht: laut rot statt still grün.
                let reason = if state.IsNone then "ANSIOutputWriter nicht angelegt" else "inited = false"
                failtest $"Direktaufruf, aber Expecto hat Console.Out nicht umgeleitet ({reason}): \
                           Zeitpunkt der Umleitung in Expecto geändert, Test und installConsoleWithoutLock neu prüfen"
            | false, _ ->
                // Keine Umleitung (dotnet test): Code unter Test schreibt direkt auf die Konsole, ohne Expectos
                // Puffer-Sperre; die Sperrkette entsteht nicht.
                let inner = innerConsoleWriter ()
                Expect.isFalse (inner.GetType().FullName.Contains "ANSIOutputWriter")
                    $"Expecto meldet keine Umleitung, Console.Out ist aber sein Schreiber ({inner.GetType().FullName})"
    ]
