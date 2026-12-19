module Program

open Microsoft.AspNetCore.Builder
open Microsoft.Extensions.Hosting
open Microsoft.Extensions.DependencyInjection
open Microsoft.Extensions.FileProviders
open Microsoft.AspNetCore.StaticFiles
open Giraffe
open System.IO

/// Content-type provider that knows the PWA-specific extensions the .NET default
/// map omits. Without this, .webmanifest is served as application/octet-stream and
/// browsers reject the manifest (infra-002): SW + manifest must be served at the
/// root with correct MIME. sw.js is plain .js (already mapped) — listed here only
/// for clarity of intent.
let pwaContentTypeProvider () =
    let provider = FileExtensionContentTypeProvider()
    provider.Mappings[".webmanifest"] <- "application/manifest+json"
    provider

[<EntryPoint>]
let main args =
    // ASPNETCORE_URLS legt fest, worauf Kestrel bindet (app.Run() unten wird
    // ohne Argument aufgerufen und respektiert die Variable von selbst). Muss
    // VOR WebApplication.CreateBuilder gesetzt werden, weil die Konfiguration
    // Umgebungsvariablen dort einliest; ein späteres Setzen käme zu spät.
    // Server.ServerConfig.resolveUrls (rein, siehe dort) hält den bisherigen
    // Standardport 5081, wenn nichts gesetzt ist (infra-jh7g9: der Fehler war,
    // dass ein explizites URL-Argument an app.Run ASPNETCORE_URLS bisher
    // überschrieb, compose.yamls Zeile also wirkungslos war).
    let urls = Server.ServerConfig.resolveUrls (System.Environment.GetEnvironmentVariable("ASPNETCORE_URLS"))
    System.Environment.SetEnvironmentVariable("ASPNETCORE_URLS", urls)

    // Ohne Europe/Berlin (Image ohne tzdata) gäbe es keine verlässliche Bob-Tagesgrenze:
    // lieber beim Start abbrechen als später falsch rechnen.
    // Die aufgelöste Zone geht als Abhängigkeit an die Bot-Schnittstelle (ledger-ct981).
    let berlinZone =
        match Server.ServerConfig.tryResolveBerlinZone () with
        | Error msg ->
            eprintfn "❌ %s" msg
            exit 1
        | Ok zone -> zone

    let builder = WebApplication.CreateBuilder(args)

    // Add Giraffe
    builder.Services.AddGiraffe() |> ignore

    // Nimmt die Bankverbindung nach dem Start wieder auf und erneuert sie. Nur hier registriert, im TestServer (`Api.webApp`) läuft der
    // Dienst nie (ADR 0071 Punkt 8, Wächter in StructureGuardTests.fs).
    builder.Services.AddHostedService(fun (_: System.IServiceProvider) ->
        new Server.BankConnectionWorker.BankConnectionWorker(
            Server.ComdirectAuthSession.resumeConnection,
            Server.ComdirectAuthSession.runTick,
            Server.BankConnection.tickPeriod))
    |> ignore

    // Ruft neue Umsätze im Intervall ab und bucht sie (banking-import-t4raw, ADR 0093 Punkt 9). Nur hier registriert, im
    // TestServer läuft der Dienst nie (ADR 0071 Punkt 8, Wächter in StructureGuardTests.fs).
    builder.Services.AddHostedService(fun (_: System.IServiceProvider) ->
        new Server.AutoFetchWorker.AutoFetchWorker(Server.Api.runAutoFetch, Server.AutoFetchWorker.tickPeriod))
    |> ignore

    // Übernimmt die Monate aus YNAB nach und nach (budgeting-dkjc5, ADR 0084 Punkt 5). Nur hier registriert, im
    // TestServer läuft der Dienst nie (ADR 0071 Punkt 8, Wächter in StructureGuardTests.fs).
    builder.Services.AddHostedService(fun (_: System.IServiceProvider) ->
        new Server.Budgeting.TakeoverWorker.TakeoverWorker(
            Server.Api.liveTakeoverPort,
            berlinZone,
            (fun () -> System.DateTime.UtcNow),
            Server.Budgeting.TakeoverWorker.sleep))
    |> ignore

    // Liest die YNAB-Referenz und rechnet den Ein-Schritt-Rücktest (budgeting-r6c4t, ADR 0107 Punkt 3). Nur hier
    // registriert, im TestServer läuft der Dienst nie (ADR 0071 Punkt 8, Wächter in StructureGuardTests.fs).
    builder.Services.AddHostedService(fun (_: System.IServiceProvider) ->
        new Server.Budgeting.ReferenceWorker.ReferenceWorker(
            Server.Api.liveReferencePort,
            berlinZone,
            (fun () -> System.DateTime.UtcNow),
            Server.Budgeting.TakeoverWorker.sleep))
    |> ignore

    let app = builder.Build()

    // Initialize database (creates tables if they don't exist)
    Persistence.initializeDatabase()
    // Client-ID und Benutzername der Comdirect lagen bis banking-import-t76d4 im Klartext: einmal verschlüsseln.
    Persistence.Settings.encryptStoredComdirectIdentity ()
    // YNAB-Token und Standard-Budget einmal löschen, hinter einer Marke (ynab-sync-km6rx, ADR 0119 Punkt 4).
    Persistence.Settings.removeStoredYnabSecrets ()
    EventStore.initializeSchema()
    Ledger.Persistence.initializeLedgerSchema()
    Budgeting.Persistence.initializeBudgetingSchema()
    Server.Factsheets.Persistence.initializeFactsheetsSchema()
    printfn "✅ Database initialized"

    if app.Environment.IsDevelopment() then
        app.UseDeveloperExceptionPage() |> ignore

    app.UseRouting() |> ignore

    // Serve static files from dist/public
    let publicPath = Path.Combine(Directory.GetCurrentDirectory(), "dist", "public")
    if Directory.Exists(publicPath) then
        let fileProvider = new PhysicalFileProvider(publicPath)

        // Serve index.html for root path
        app.UseDefaultFiles(DefaultFilesOptions(
            FileProvider = fileProvider
        )) |> ignore

        // Serve static files (with PWA-aware MIME map so .webmanifest is valid)
        app.UseStaticFiles(StaticFileOptions(
            FileProvider = fileProvider,
            ContentTypeProvider = pwaContentTypeProvider ()
        )) |> ignore

        printfn $"📁 Serving static files from: {publicPath}"
    else
        printfn $"⚠️ Static files directory not found: {publicPath}"

    // API routes
    app.UseGiraffe(Server.Api.webApp berlinZone)

    // SPA fallback: serve index.html for non-API routes
    if Directory.Exists(publicPath) then
        let indexPath = Path.Combine(publicPath, "index.html")
        if File.Exists(indexPath) then
            app.MapFallbackToFile("index.html", StaticFileOptions(
                FileProvider = new PhysicalFileProvider(publicPath)
            )) |> ignore

    // Nennt den tatsächlich gebundenen Wert (urls, oben aus ASPNETCORE_URLS
    // aufgelöst), nicht einen festen Port: app.Run() unten bindet auf genau
    // diesen Wert, weil er ohne Argument aufgerufen wird.
    printfn $"🚀 BudgetBuddy server starting on {urls}"

    app.Run()
    0
