module NetworkCallGuardTests

// Netz-Wächter (infrastructure-am805, Souls W1): ein Testfall, der Comdirect, den FinTS-Dienst
// der ING oder einen Push-Dienst (ledger-fkbqw) wirklich erreicht, muss hinter dem Schalter `RUN_INTEGRATION_TESTS` stehen. YNAB ist
// seit ynab-sync-h9s8f ausgebaut (ADR 0119): seine Hosts bleiben als Verbot, kein Quelltext unter
// `src/` darf sie nennen.
//
// Was als Netzaufruf zählt:
//   * ein HttpClient ohne eingespeisten Handler (`new HttpClient()`), ein echter
//     `HttpClientHandler`/`SocketsHttpHandler`, `Request.sendAsync` (FsHttp),
//   * ein Push-Client ohne eingespeisten `HttpClient` (`PushServiceClient()`, ledger-fkbqw). Die Hosts der Push-Dienste
//     zählen nicht: sie stehen in jedem Abo, auch in einem erfundenen,
//   * die echten Hosts von Comdirect, dem FinTS-Dienst und seinen zwei Banken als Text, dazu die Hosts von YNAB,
//   * ein Aufruf einer Client-Funktion, die selbst ins Netz geht. Diese Menge wird aus
//     den Quellen der Module aus `clientModules` abgeleitet: eine Funktion geht ins Netz, wenn ihr Rumpf eine der Markierungen oben
//     enthält oder eine solche Funktion aufruft (transitiv). Funktionen mit eingespeistem
//     `HttpClient` (z. B. `refreshTokens`) gehen damit nicht ins Netz.
//
// Geprüft wird je Testfall (`testCase` bis zum Ende seines eingerückten Blocks). Ein
// Testfall mit Netzaufruf ist in Ordnung, wenn er `RUN_INTEGRATION_TESTS` oder
// `shouldRunIntegrationTests` enthält. Ein Netzaufruf außerhalb eines Testfalls
// (Hilfsfunktion auf Modulebene) ist immer ein Verstoß.
//
// TAN-Wächter (banking-import-cx4b7): `RUN_INTEGRATION_TESTS` reicht für eine Push-TAN nicht.
// Ein Testfall, der eine Challenge startet oder bestätigt, muss zusätzlich hinter
// `COMDIRECT_PROBE` stehen. Drei falsche Validierungen sperren den Bankzugang, ein normaler
// Integrationslauf darf deshalb keine auslösen.
//
// Bekannte Grenze: ein Netzaufruf in einer Hilfsfunktion, die ihren Namen nicht aus den
// Client-Modulen hat und auf Modulebene ohne Markierung steht, sieht der Wächter nur über
// die Markierungen, nicht über den Aufrufgraphen der Testdateien.

open System
open System.IO
open System.Text.RegularExpressions
open Expecto

let private repoRoot =
    Directory.GetParent(Directory.GetParent(__SOURCE_DIRECTORY__).FullName).FullName

let private ownFileName = "NetworkCallGuardTests.fs"

/// Client-Module, deren Funktionen ins Netz gehen können.
let private clientModules =
    [ "ComdirectClient"; "BankConnection"; "ComdirectAuthSession"; "BankConnectionWorker"; "BankPort"; "BankImport"; "AutoFetchWorker"
      // banking-import-jjwms: der Client auf den FinTS-Dienst (ADR 0102 Punkt 7), Quelle unter `src/Server/Ing/`.
      "FintsSidecarClient"; "IngSettings"
      // banking-import-pf5n2: der ING-Abruf mit Buchen je Konto.
      "IngImport"
      // banking-import-khyrs: das Depot der Consorsbank über denselben Dienst (ADR 0126).
      "ConsorsDepot"
      // ledger-fkbqw: der Versand an die Push-Dienste (ADR 0124).
      "Notifications"; "NotificationWorker" ]

/// Pfad der Quelle eines Client-Moduls unter `src/Server`.
let private clientModulePath (moduleName: string) =
    match moduleName with
    | "FintsSidecarClient" | "IngSettings" | "IngImport" -> Path.Combine("Ing", moduleName + ".fs")
    | "ConsorsDepot" -> Path.Combine("Consors", moduleName + ".fs")
    | other -> other + ".fs"

let private directMarker =
    Regex(
        @"Request\.sendAsync|new\s+(?:System\.Net\.Http\.)?HttpClient\s*\(\s*\)|new\s+(?:System\.Net\.Http\.)?(?:HttpClientHandler|SocketsHttpHandler)\s*\(|createHttpClient\s*\(|api\.youneedabudget\.com|api\.ynab\.com|api\.comdirect\.de|fints\.ing\.de|brokerage-hbci\.consorsbank\.de|budgetbuddy-fints|PushServiceClient\s*\(\s*(?:\)|\w+\s*=)"
    )

/// Markierungen für die Ableitung in den Client-Quellen: ohne die Hosts, denn dort steht
/// der Host als Konstante (`baseUrl`), die auch Funktionen mit eingespeistem Client lesen.
let private clientSendMarker =
    Regex(
        @"Request\.sendAsync|new\s+(?:System\.Net\.Http\.)?HttpClient\s*\(\s*\)|new\s+(?:System\.Net\.Http\.)?(?:HttpClientHandler|SocketsHttpHandler)\s*\(|createHttpClient\s*\(|PushServiceClient\s*\(\s*(?:\)|\w+\s*=)"
    )

let private topLevelLet = Regex(@"^let\s+((?:private\s+|internal\s+|inline\s+|rec\s+)*)([A-Za-z_][A-Za-z0-9_']*)")

let private isCommentLine (line: string) = line.TrimStart().StartsWith("//")

/// Netzfunktionen je Client-Modul, aus den Quelltexten abgeleitet. Eingabe: Modulname
/// und Quelltext. Ergebnis: Modulname -> öffentliche Netzfunktionen.
let deriveNetworkFunctions (sources: (string * string) list) : Map<string, Set<string>> =
    // (Modul, Name, öffentlich, Rumpf)
    let definitions =
        [ for moduleName, source in sources do
            let lines = source.Split('\n') |> Array.filter (isCommentLine >> not)
            let mutable current : (string * bool * Text.StringBuilder) option = None
            let defs = Collections.Generic.List<string * string * bool * string>()
            let flush () =
                current |> Option.iter (fun (n, pub, sb) -> defs.Add((moduleName, n, pub, sb.ToString())))
            for line in lines do
                let m = topLevelLet.Match line
                if m.Success then
                    flush ()
                    let isPublic = not (m.Groups[1].Value.Contains "private")
                    current <- Some (m.Groups[2].Value, isPublic, Text.StringBuilder(line).Append('\n'))
                elif line.Length > 0 && not (Char.IsWhiteSpace line[0]) then
                    flush ()
                    current <- None
                else
                    current |> Option.iter (fun (_, _, sb) -> sb.Append(line).Append('\n') |> ignore)
            flush ()
            yield! defs ]
    let mutable network =
        definitions |> List.filter (fun (_, _, _, body) -> clientSendMarker.IsMatch body) |> List.map (fun (_, n, _, _) -> n) |> Set.ofList
    let mutable changed = true
    while changed do
        let callsNetwork (name: string, body: string) =
            network |> Set.exists (fun n -> n <> name && Regex.IsMatch(body, $@"(?<![A-Za-z0-9_']){Regex.Escape n}(?![A-Za-z0-9_'])"))
        let added =
            definitions
            |> List.filter (fun (_, n, _, body) -> not (network.Contains n) && callsNetwork (n, body))
            |> List.map (fun (_, n, _, _) -> n)
        changed <- not added.IsEmpty
        network <- Set.union network (Set.ofList added)
    definitions
    |> List.filter (fun (_, n, pub, _) -> pub && network.Contains n)
    |> List.groupBy (fun (m, _, _, _) -> m)
    |> List.map (fun (m, defs) -> m, defs |> List.map (fun (_, n, _, _) -> n) |> Set.ofList)
    |> Map.ofList

/// Zeilen ohne Kommentare: `//`-Zeilen und `(* ... *)`-Blöcke werden zu Leerzeilen bzw.
/// Leerstellen, die Zeilennummern bleiben erhalten.
let private withoutComments (source: string) : string[] =
    let mutable inBlock = false
    source.Split('\n')
    |> Array.map (fun raw ->
        let line = raw.TrimEnd('\r')
        let sb = Text.StringBuilder()
        let mutable k = 0
        while k < line.Length do
            if inBlock then
                if k + 1 < line.Length && line[k] = '*' && line[k + 1] = ')' then
                    inBlock <- false
                    k <- k + 2
                else
                    k <- k + 1
            elif k + 2 < line.Length && line[k] = '(' && line[k + 1] = '*' && line[k + 2] <> ')' then
                inBlock <- true
                k <- k + 2
            elif k + 2 = line.Length && line[k] = '(' && line[k + 1] = '*' then
                inBlock <- true
                k <- k + 2
            else
                sb.Append(line[k]) |> ignore
                k <- k + 1
        let kept = sb.ToString()
        if isCommentLine kept then "" else kept)

/// String-Literale leeren: ein Funktionsname in einem Testnamen ist kein Aufruf.
let private stringLiteral = Regex("\"(?:[^\"\\\\]|\\\\.)*\"")

let private testCaseStart = Regex(@"^(\s*)(?:testCase|testCaseAsync|testTask|testProperty|ftestCase|ptestCase)\b")

let private hasSwitch (text: string) =
    text.Contains "RUN_INTEGRATION_TESTS" || text.Contains "shouldRunIntegrationTests"

/// Verstöße einer Testdatei: Zeilennummer und Zeile jedes Netzaufrufs, der in keinem
/// Testfall mit Schalter steht.
let private callPatternsIn (lines: string[]) (functions: Map<string, Set<string>>) : Regex list =
    let opened =
        clientModules
        |> List.filter (fun m -> lines |> Array.exists (fun l -> Regex.IsMatch(l, $@"^\s*open\s+(?:Server\.)?(?:Ing\.)?{m}\s*$")))
    let alternation (names: Set<string>) = names |> Seq.map Regex.Escape |> String.concat "|"
    let callPatterns =
        [ for KeyValue (m, names) in functions do
            if not names.IsEmpty then
                yield Regex($@"\b{m}\.(?:{alternation names})(?![A-Za-z0-9_'])")
                if List.contains m opened then
                    yield Regex($@"(?<![A-Za-z0-9_'.])(?:{alternation names})(?![A-Za-z0-9_'])(?!\s*=[^=>])") ]
    callPatterns

let private isCallLine (patterns: Regex list) (line: string) =
    let code = stringLiteral.Replace(line, "\"\"")
    patterns |> List.exists (fun r -> r.IsMatch code)

/// Zeilen mit `isFinding`, die in keinem Testfall stehen, dessen Text `hasGuard` erfüllt.
let private findUnguarded (hasGuard: string -> bool) (isFinding: string -> bool) (lines: string[]) : (int * string) list =
    // Segment je Testfall: von der Startzeile bis zur nächsten nicht leeren Zeile mit
    // gleicher oder geringerer Einrückung.
    let segmentOf = Array.create lines.Length -1
    let mutable i = 0
    let mutable segment = 0
    while i < lines.Length do
        let m = testCaseStart.Match lines[i]
        if m.Success then
            let indent = m.Groups[1].Value.Length
            segmentOf[i] <- segment
            let mutable j = i + 1
            let indentOf (l: string) = l.Length - l.TrimStart().Length
            while j < lines.Length && (String.IsNullOrWhiteSpace lines[j] || indentOf lines[j] > indent) do
                segmentOf[j] <- segment
                j <- j + 1
            segment <- segment + 1
            i <- j
        else
            i <- i + 1
    let switched =
        [ for s in 0 .. segment - 1 ->
            s, (lines |> Array.indexed |> Array.filter (fun (k, _) -> segmentOf[k] = s) |> Array.map snd |> String.concat "\n" |> hasGuard) ]
        |> Map.ofList
    [ for k in 0 .. lines.Length - 1 do
        if isFinding lines[k] then
            let ok = segmentOf[k] >= 0 && switched[segmentOf[k]]
            if not ok then yield k + 1, lines[k].Trim() ]

let findViolations (networkFunctions: Map<string, Set<string>>) (source: string) : (int * string) list =
    let lines = withoutComments source
    let patterns = callPatternsIn lines networkFunctions
    findUnguarded hasSwitch (fun line -> directMarker.IsMatch line || isCallLine patterns line) lines

/// Funktionen, die eine Challenge starten oder bestätigen.
let private tanFunctions =
    Map.ofList [
        "ComdirectClient", Set.ofList [ "requestTanChallenge"; "activateSession"; "startAuthFlow"; "completeAuthFlow" ]
        "ComdirectAuthSession", Set.ofList [ "confirmTan" ] ]

let private hasProbeSwitch (text: string) =
    text.Contains "COMDIRECT_PROBE" || text.Contains "selectedProbePhase"

/// Verstöße einer Testdatei: Aufrufe, die eine TAN auslösen, ohne `COMDIRECT_PROBE`.
let findTanViolations (source: string) : (int * string) list =
    let lines = withoutComments source
    findUnguarded hasProbeSwitch (isCallLine (callPatternsIn lines tanFunctions)) lines

/// Die Hosts von YNAB (ADR 0119): seit ynab-sync-h9s8f nennt kein Quelltext unter `src/` sie, auch nicht im Kommentar.
let private ynabHost = Regex(@"api\.youneedabudget\.com|api\.ynab\.com")

/// Zeilen eines Quelltexts mit einem Host von YNAB, je Treffer Zeilennummer und Zeile.
let findYnabHostMentions (source: string) : (int * string) list =
    source.Split('\n')
    |> Array.indexed
    |> Array.filter (fun (_, line) -> ynabHost.IsMatch line)
    |> Array.map (fun (k, line) -> k + 1, line.Trim())
    |> List.ofArray

let private liveNetworkFunctions () =
    clientModules
    |> List.map (fun m -> m, File.ReadAllText(Path.Combine(repoRoot, "src", "Server", clientModulePath m)))
    |> deriveNetworkFunctions

[<Tests>]
let networkGuardTests =
    testList "Netz-Wächter: Netzaufrufe in Tests nur hinter RUN_INTEGRATION_TESTS (infrastructure-am805)" [

        testCase "die abgeleiteten Netzfunktionen enthalten die echten Aufrufe, nicht die mit eingespeistem Client" <| fun () ->
            let net = liveNetworkFunctions ()
            let comdirect = net |> Map.tryFind "ComdirectClient" |> Option.defaultValue Set.empty
            let session = net |> Map.tryFind "ComdirectAuthSession" |> Option.defaultValue Set.empty
            Expect.contains comdirect "startAuthFlow" "ComdirectClient.startAuthFlow geht ins Netz"
            Expect.contains comdirect "getFirstTransactionsPage" "ComdirectClient.getFirstTransactionsPage geht ins Netz"
            for name in [ "refreshTokens"; "initOAuthWith"; "getFirstTransactionsPageWith" ] do
                Expect.isFalse (comdirect.Contains name) $"ComdirectClient.{name} nutzt den eingespeisten Client"
            Expect.contains session "confirmTan" "ComdirectAuthSession.confirmTan geht ins Netz (über livePorts)"
            for name in [ "tick"; "startChallengeWith"; "fetchTransactionsWith" ] do
                Expect.isFalse (session.Contains name) $"ComdirectAuthSession.{name} nutzt eingespeiste Ports"
            let fints = net |> Map.tryFind "FintsSidecarClient" |> Option.defaultValue Set.empty
            Expect.contains fints "liveEndpoint" "FintsSidecarClient.liveEndpoint baut den echten Client"
            for name in [ "fetchAccountsWith"; "fetchStatementsWith"; "endpointFrom"; "judgeAccounts" ] do
                Expect.isFalse (fints.Contains name) $"FintsSidecarClient.{name} nutzt den eingespeisten Client"
            let ingSettings = net |> Map.tryFind "IngSettings" |> Option.defaultValue Set.empty
            Expect.contains ingSettings "livePorts" "IngSettings.livePorts schließt den echten Dienst an"
            for name in [ "testIngConnectionWith"; "saveIngCredentialsWith" ] do
                Expect.isFalse (ingSettings.Contains name) $"IngSettings.{name} nutzt eingespeiste Ports"
            let ingImport = net |> Map.tryFind "IngImport" |> Option.defaultValue Set.empty
            for name in [ "runIngFetchWith"; "fetchIngWith" ] do
                Expect.isFalse (ingImport.Contains name) $"IngImport.{name} nutzt eingespeiste Ports"
            let consors = net |> Map.tryFind "ConsorsDepot" |> Option.defaultValue Set.empty
            Expect.contains consors "livePorts" "ConsorsDepot.livePorts schließt den echten Dienst an"
            for name in [ "testConsorsConnectionWith"; "connectConsorsWithTanWith"; "runConsorsFetchWith" ] do
                Expect.isFalse (consors.Contains name) $"ConsorsDepot.{name} nutzt eingespeiste Ports"
            let notifications = net |> Map.tryFind "Notifications" |> Option.defaultValue Set.empty
            Expect.contains notifications "liveSend" "Notifications.liveSend schickt an den Push-Dienst"
            for name in [ "sendWith"; "httpClientOn"; "sendTestMessageWith" ] do
                Expect.isFalse (notifications.Contains name) $"Notifications.{name} nutzt den eingespeisten Client"
            let notificationWorker = net |> Map.tryFind "NotificationWorker" |> Option.defaultValue Set.empty
            Expect.contains notificationWorker "runTick" "NotificationWorker.runTick schließt den echten Versand an"
            Expect.isFalse (notificationWorker.Contains "reportQuestionsWith") "NotificationWorker.reportQuestionsWith nutzt eingespeiste Ports"
            Expect.isFalse (notificationWorker.Contains "reportLossWith") "NotificationWorker.reportLossWith nutzt eingespeiste Ports"

        testCase "Gegenbeweis: ein Testfall mit Netzaufruf ohne Schalter wird gemeldet" <| fun () ->
            let net = Map.ofList [ "ComdirectClient", Set.ofList [ "getFirstTransactionsPage" ] ]
            let source =
                String.concat "\n" [
                    "module Beispiel"
                    "open Server.ComdirectClient"
                    "let tests ="
                    "    testList \"x\" ["
                    "        testCase \"ohne Schalter\" <| fun () ->"
                    "            getFirstTransactionsPage info tokens \"konto\" |> Async.RunSynchronously |> ignore"
                    "    ]" ]
            let violations = findViolations net source
            Expect.equal (violations |> List.map fst) [ 6 ] "der Aufruf ohne Schalter ist ein Verstoß"

        testCase "ein Testfall mit Schalter ist erlaubt" <| fun () ->
            let net = Map.ofList [ "ComdirectClient", Set.ofList [ "getFirstTransactionsPage" ] ]
            let source =
                String.concat "\n" [
                    "module Beispiel"
                    "open Server.ComdirectClient"
                    "let private shouldRunIntegrationTests () = Environment.GetEnvironmentVariable \"RUN_INTEGRATION_TESTS\" = \"true\""
                    "let tests ="
                    "    testList \"x\" ["
                    "        testCase \"mit Schalter\" <| fun () ->"
                    "            if not (shouldRunIntegrationTests()) then Tests.skiptest \"aus\""
                    "            getFirstTransactionsPage info tokens \"konto\" |> Async.RunSynchronously |> ignore"
                    "        testCase \"qualifiziert ohne Schalter\" <| fun () ->"
                    "            Server.ComdirectClient.getFirstTransactionsPage info tokens \"konto\" |> ignore"
                    "    ]" ]
            let violations = findViolations net source
            Expect.equal (violations |> List.map fst) [ 10 ] "nur der zweite Testfall ohne Schalter ist ein Verstoß"

        testCase "HttpClient mit eingespeistem Handler ist kein Netzaufruf, ohne Handler schon" <| fun () ->
            let source =
                String.concat "\n" [
                    "let tests ="
                    "    testList \"x\" ["
                    "        testCase \"Fake\" <| fun () ->"
                    "            use client = new HttpClient(handler)"
                    "            ()"
                    "        testCase \"echt\" <| fun () ->"
                    "            use client = new System.Net.Http.HttpClient()"
                    "            client.GetStringAsync(\"https://api.comdirect.de/\") |> ignore"
                    "    ]" ]
            let violations = findViolations Map.empty source
            Expect.equal (violations |> List.map fst) [ 7; 8 ] "nur der Testfall ohne Handler"

        testCase "Gegenbeweis: der Host einer FinTS-Bank wird ohne Schalter gemeldet" <| fun () ->
            for host in [ "fints.ing.de"; "brokerage-hbci.consorsbank.de" ] do
                let source =
                    String.concat "\n" [
                        "let tests ="
                        "    testList \"x\" ["
                        "        testCase \"ohne Schalter\" <| fun () ->"
                        "            use client = new HttpClient(handler)"
                        $"            client.GetStringAsync(\"https://{host}/\") |> ignore"
                        "    ]" ]
                Expect.equal (findViolations Map.empty source |> List.map fst) [ 5 ] host

        testCase "Gegenbeweis: ein Push-Client ohne Attrappe und der echte Versand werden ohne Schalter gemeldet" <| fun () ->
            let net = Map.ofList [ "Notifications", Set.ofList [ "liveSend" ] ]
            let source =
                String.concat "\n" [
                    "let tests ="
                    "    testList \"x\" ["
                    "        testCase \"Versand\" <| fun () ->"
                    "            Server.Notifications.liveSend notice |> Async.RunSynchronously |> ignore"
                    "        testCase \"Eigener Client\" <| fun () ->"
                    "            let push = PushServiceClient (AutoRetryAfter = false)"
                    "        testCase \"Attrappe\" <| fun () ->"
                    "            Server.Notifications.sendWith client keys notice |> ignore"
                    "    ]" ]
            Expect.equal (findViolations net source |> List.map fst) [ 4; 6 ] "Versand und eigener Client, nicht die Attrappe"

        testCase "Funktionsnamen in Testnamen und in Blockkommentaren sind keine Aufrufe" <| fun () ->
            let net = Map.ofList [ "ComdirectClient", Set.ofList [ "getFirstTransactionsPage" ] ]
            let source =
                String.concat "\n" [
                    "open Server.ComdirectClient"
                    "let tests ="
                    "    testList \"x\" ["
                    "        testCase \"nach gescheitertem getFirstTransactionsPage-Aufruf\" <| fun () ->"
                    "            (*"
                    "            ComdirectClient.getFirstTransactionsPage info tokens konto"
                    "            *)"
                    "            ()"
                    "    ]" ]
            Expect.isEmpty (findViolations net source) "kein Verstoß"

        testCase "kein Test unter src/Tests erreicht Comdirect, ING, Consors oder einen Push-Dienst ohne Schalter" <| fun () ->
            let net = liveNetworkFunctions ()
            let violations =
                Directory.GetFiles(Path.Combine(repoRoot, "src", "Tests"), "*.fs")
                |> Array.filter (fun f -> Path.GetFileName f <> ownFileName)
                |> Array.sort
                |> Array.collect (fun f ->
                    findViolations net (File.ReadAllText f)
                    |> List.map (fun (line, text) -> $"{Path.GetFileName f}:{line}: {text}")
                    |> Array.ofList)
            Expect.isEmpty violations (String.concat "\n  " ("Netzaufrufe ohne RUN_INTEGRATION_TESTS-Schalter:" :: List.ofArray violations))

        testCase "kein Quelltext unter src/ nennt einen Host von YNAB (ADR 0119)" <| fun () ->
            let mentions =
                [ "Server"; "Shared"; "Client"; "Tests" ]
                |> List.collect (fun dir ->
                    Directory.GetFiles(Path.Combine(repoRoot, "src", dir), "*.fs", SearchOption.AllDirectories)
                    |> Array.filter (fun f -> Path.GetFileName f <> ownFileName)
                    |> Array.filter (fun f -> not (f.Contains $"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
                    |> Array.sort
                    |> Array.collect (fun f ->
                        findYnabHostMentions (File.ReadAllText f)
                        |> List.map (fun (line, text) -> $"{Path.GetRelativePath(repoRoot, f)}:{line}: {text}")
                        |> Array.ofList)
                    |> List.ofArray)
            Expect.isEmpty mentions (String.concat "\n  " ("Hosts von YNAB im Quelltext:" :: mentions))

        testCase "Gegenbeweis: ein Host von YNAB wird gemeldet, im Code, im Kommentar und im Testfall ohne Schalter" <| fun () ->
            let host = "api." + "ynab.com"
            let oldHost = "api." + "youneedabudget.com"
            let source =
                String.concat "\n" [
                    "module Beispiel"
                    $"let baseUrl = \"https://{host}/v1\""
                    $"// früher {oldHost}"
                    "let tests ="
                    "    testList \"x\" ["
                    "        testCase \"ohne Schalter\" <| fun () ->"
                    "            use client = new HttpClient(handler)"
                    $"            client.GetStringAsync(\"https://{host}/v1/budgets\") |> ignore"
                    "    ]" ]
            Expect.equal (findYnabHostMentions source |> List.map fst) [ 2; 3; 8 ] "jede Zeile mit Host"
            Expect.equal (findViolations Map.empty source |> List.map fst) [ 2; 8 ] "Host im Code und im Testfall ohne Schalter"
            Expect.isEmpty (findYnabHostMentions "let baseUrl = \"https://api.comdirect.de\"") "Comdirect ist kein YNAB-Host"

        testCase "Gegenbeweis: eine TAN-Anfrage nur hinter RUN_INTEGRATION_TESTS wird gemeldet" <| fun () ->
            let source =
                String.concat "\n" [
                    "open Server.ComdirectClient"
                    "let tests ="
                    "    testList \"x\" ["
                    "        testCase \"nur Integrationsschalter\" <| fun () ->"
                    "            if not (shouldRunIntegrationTests()) then Tests.skiptest \"aus\""
                    "            startAuthFlow credentials keys |> Async.RunSynchronously |> ignore"
                    "        testCase \"mit Sonden-Schalter\" <| fun () ->"
                    "            if selectedProbePhase().IsNone then Tests.skiptest \"aus\""
                    "            startAuthFlow credentials keys |> Async.RunSynchronously |> ignore"
                    "    ]" ]
            Expect.equal (findTanViolations source |> List.map fst) [ 6 ] "nur der Testfall ohne Sonden-Schalter"

        // Gegenprobe zur Sonde: ein Lauf mit RUN_INTEGRATION_TESTS=true ohne COMDIRECT_PROBE
        // erreicht keine TAN-Anfrage. Der zweite Teil dieser Aussage steht in ComdirectProbeTests.
        testCase "kein Test unter src/Tests löst ohne COMDIRECT_PROBE eine TAN aus" <| fun () ->
            let violations =
                Directory.GetFiles(Path.Combine(repoRoot, "src", "Tests"), "*.fs")
                |> Array.filter (fun f -> Path.GetFileName f <> ownFileName)
                |> Array.sort
                |> Array.collect (fun f ->
                    findTanViolations (File.ReadAllText f)
                    |> List.map (fun (line, text) -> $"{Path.GetFileName f}:{line}: {text}")
                    |> Array.ofList)
            Expect.isEmpty violations (String.concat "\n  " ("TAN-Aufrufe ohne COMDIRECT_PROBE:" :: List.ofArray violations))
    ]
