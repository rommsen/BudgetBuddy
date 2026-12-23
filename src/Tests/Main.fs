module Program

open System
open System.IO
open System.Text
open Expecto
open Microsoft.Win32.SafeHandles

/// Ersetzt Console.Out und Console.Error durch Schreiber über FileStreams auf die Deskriptoren 1 und 2
/// (infrastructure-h4q8n). Expecto merkt sich beim ersten Ausgeben den dann gültigen Console.Out als Ziel seines
/// Puffers. Der Konsolen-Schreiber von .NET sperrt unter macOS und Linux bei jedem Schreiben `lock (Console.Out)`;
/// Console.Out ist zu dem Zeitpunkt Expectos eigener Umleitungs-Schreiber. Schreibt ein Testfall (oder Servercode
/// unter Test) auf die Konsole, hält er diese Sperre und wartet auf Expectos Puffer-Sperre, während Expectos Logger
/// die Puffer-Sperre hält und auf `lock (Console.Out)` wartet: der Lauf stand ohne Ausgabe still, einmal 3 h 51 min.
/// Ein FileStream sperrt Console.Out nicht. Regressionstest: `ConsoleDeadlockTests`.
/// Unter `dotnet test` läuft `main` nicht; dort leitet Expecto Console.Out aber auch nicht um (der YoloDev-Adapter
/// bringt eigenen Logger und Printer mit), die Sperrkette entsteht dort nicht.
let private installConsoleWithoutLock () =
    let writerOn (fd: int) =
        let stream = new FileStream(new SafeFileHandle(nativeint fd, false), FileAccess.Write, 1)
        new StreamWriter(stream, UTF8Encoding(false), AutoFlush = true)
    Console.Out.Flush()
    Console.Error.Flush()
    Console.SetOut(writerOn 1)
    Console.SetError(writerOn 2)

[<EntryPoint>]
let main args =
    // CRITICAL: Set test mode BEFORE any persistence module is loaded
    // This ensures tests use in-memory SQLite instead of production database
    //
    // Deckt nur den Direktaufruf `dotnet exec Tests.dll` ab: `dotnet test`
    // (VSTest/YoloDev.Expecto.TestSdk) ruft `main` NIE auf, der Adapter laedt die
    // Assembly als Bibliothek. Die zweite, fuer `dotnet test` wirksame Absicherung
    // steht in `test.runsettings` (RunConfiguration/EnvironmentVariables), das
    // `Tests.fsproj` automatisch einbindet (Fund ledger-b1xwe, 2026-09-12: `dotnet
    // test` ohne diese Absicherung schrieb Testdaten in die echte Datei-Datenbank
    // unter `DATA_DIR`/`~/my_apps/budgetbuddy-dev/budgetbuddy.db`, siehe ADR 0030).
    Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

    // Ohne Adresse sendet BB keine Nachrichten (ledger-fkbqw): ein Wert aus der Umgebung des Rechners gilt im Testlauf nicht.
    Environment.SetEnvironmentVariable(Server.ServerConfig.publicUrlVariable, null)

    installConsoleWithoutLock ()
    // Die Sichten von Kassenbuch und Budget lesen die Namen der Nutzer; in der Produktion legt `Program.fs` die Tabelle an.
    Server.UserStore.initializeUsersSchema ()
    // Markiert den Direktaufruf: `ConsoleDeadlockTests` verlangt dann die strenge Prüfung.
    AppContext.SetSwitch(ConsoleDeadlockTests.directRunSwitch, true)

    runTestsInAssemblyWithCLIArgs [] args
