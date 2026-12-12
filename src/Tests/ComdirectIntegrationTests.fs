module ComdirectIntegrationTests

open System
open System.IO
open Expecto
open Shared.Domain
open Server.ComdirectClient

// ============================================
// .env File Loader
// ============================================

let private loadEnv () =
    let projectRoot =
        let testDir = __SOURCE_DIRECTORY__
        Directory.GetParent(Directory.GetParent(testDir).FullName).FullName

    let envPath = Path.Combine(projectRoot, ".env")

    if not (File.Exists envPath) then
        Map.empty
    else
        File.ReadAllLines(envPath)
        |> Array.filter (fun line ->
            not (String.IsNullOrWhiteSpace(line)) &&
            not (line.TrimStart().StartsWith("#"))
        )
        |> Array.choose (fun line ->
            match line.Split('=', 2) with
            | [| key; value |] -> Some (key.Trim(), value.Trim())
            | _ -> None
        )
        |> Map.ofArray

let private getEnvVar key =
    let env = loadEnv()
    env.TryFind key

let private getApiKeys () =
    match getEnvVar "COMDIRECT_CLIENT_ID", getEnvVar "COMDIRECT_CLIENT_SECRET" with
    | Some clientId, Some clientSecret ->
        Some { ClientId = clientId; ClientSecret = clientSecret }
    | _ -> None

let private getCredentials () =
    match getEnvVar "COMDIRECT_USERNAME", getEnvVar "COMDIRECT_PASSWORD" with
    | Some username, Some password -> Some (username, password)
    | _ -> None

let private shouldRunIntegrationTests () =
    match getEnvVar "RUN_INTEGRATION_TESTS" with
    | Some value when value.ToLower() = "true" -> true
    | _ -> false

/// `COMDIRECT_PROBE` zählt nur aus der Prozess-Umgebung, nie aus `.env` (siehe ComdirectProbe.fs).
let private selectedProbePhase () =
    ComdirectProbe.selectPhase
        (shouldRunIntegrationTests ())
        (Environment.GetEnvironmentVariable "COMDIRECT_PROBE" |> Option.ofObj)

/// Dasselbe Datenverzeichnis wie `Persistence`, darunter ein eigener Ordner.
let private probeDirectory () =
    let dataDir =
        match Environment.GetEnvironmentVariable "DATA_DIR" with
        | null | "" ->
            Path.Combine(Environment.GetFolderPath Environment.SpecialFolder.UserProfile, "my_apps", "budgetbuddy-dev")
        | path -> path
    Path.Combine(dataDir, "comdirect-probe")

// ============================================
// Integration Tests (require Comdirect credentials in .env)
// ============================================

[<Tests>]
let integrationTests =
    testList "Comdirect Integration Tests (requires .env)" [
        // Die einzige Stelle, die in einem Testlauf eine Push-TAN auslösen kann. Der frühere
        // Testfall "can initiate OAuth flow" löste schon mit RUN_INTEGRATION_TESTS allein eine aus
        // und ist deshalb entfallen (banking-import-cx4b7). Ablauf und Start: ComdirectProbe.fs.
        testCase "Comdirect-Sonde: Session trägt nur per Refresh" <| fun () ->
            if not (shouldRunIntegrationTests()) then
                Tests.skiptest "RUN_INTEGRATION_TESTS not set to 'true' - skipping integration test (set RUN_INTEGRATION_TESTS=true in .env to enable)"

            match selectedProbePhase(), getApiKeys(), getCredentials() with
            | None, _, _ ->
                Tests.skiptest "COMDIRECT_PROBE nicht gesetzt: keine Sonde, keine TAN"
            | _, None, _ | _, _, None ->
                Tests.skiptest "COMDIRECT credentials not set in .env - skipping integration test"
            | Some phase, Some apiKeys, Some (username, password) ->
                let credentials: ComdirectSettings = {
                    ClientId = apiKeys.ClientId
                    ClientSecret = apiKeys.ClientSecret
                    Username = username
                    Password = password
                    AccountId = None
                }
                let directory = probeDirectory ()
                Directory.CreateDirectory directory |> ignore
                let statePath = Path.Combine(directory, "session.enc")
                let signalPath = Path.Combine(directory, "tan-bestaetigt")
                let logPath = Path.Combine(directory, "probe.log")
                use client = new System.Net.Http.HttpClient()
                let ports: ComdirectProbe.ProbePorts = {
                    Now = fun () -> DateTimeOffset.UtcNow
                    Sleep = fun span -> Async.Sleep span
                    Login = fun () -> startAuthFlow credentials apiKeys
                    ConfirmTan = fun session -> completeAuthFlow session apiKeys
                    Refresh = fun tokens -> refreshTokens client apiKeys DateTimeOffset.UtcNow tokens
                    FetchTransactions = fun state accountId -> getTransactions state.RequestInfo state.Tokens accountId 7 DateTime.Today
                    ConfiguredAccountId = getEnvVar "COMDIRECT_ACCOUNT_ID" |> Option.filter (String.IsNullOrWhiteSpace >> not)
                    SignalPresent = fun () -> File.Exists signalPath
                    ClearSignal = fun () -> File.Delete signalPath
                    EncryptionAvailable =
                        not (String.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable "BUDGETBUDDY_ENCRYPTION_KEY"))
                    LoadState = fun () -> ComdirectProbe.loadEncryptedState statePath
                    SaveState = ComdirectProbe.saveEncryptedState statePath
                    ClearState = fun () -> File.Delete statePath
                    Log = fun entry -> File.AppendAllLines(logPath, [ ComdirectProbe.formatLogEntry entry ])
                }
                match ComdirectProbe.run phase ports |> Async.RunSynchronously with
                | ComdirectProbe.Finished -> ()
                | ComdirectProbe.SessionLost reason when phase = ComdirectProbe.RunToRejection ->
                    printfn "Refresh abgelehnt, wie von Phase 3 erwartet: %s" reason
                | outcome -> failtestf "Sonde beendet: %A" outcome

        // Note: Interactive tests with Console.ReadLine() don't work in dotnet test.
        // Use scripts/test-comdirect.fsx for manual end-to-end testing with TAN confirmation.
    ]
