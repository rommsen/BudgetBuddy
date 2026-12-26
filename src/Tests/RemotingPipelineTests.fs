module RemotingPipelineTests

// Pipeline-Test über die echte Giraffe-Pipeline (infrastructure-am805, Souls E7).
//
// Der /api-Ausfall vom 2026-10-29 (Fix 2a5c229) rutschte durch, weil kein Test
// `Api.webApp()` als Ganzes fuhr: der Bot-Handler stand im `choose` vor Fable.Remoting
// und rief für fremde Pfade `next ctx` auf. Damit war jede /api-Anfrage mit 200 und
// leerem Rumpf erledigt. Dieser Test startet `Api.webApp()` in einem In-Process-Testhost
// (Microsoft.AspNetCore.TestHost, kein offener Port, kein Netz) und verlangt je
// Remoting-Interface einen Aufruf, der einen JSON-Rumpf liefert.
//
// Die Interfaces kommen per Reflection aus `Shared.Api` (`remotingInterfaces`). Ein neues
// Interface ohne Zeile in `pipelineCalls` macht den Abgleich rot.
//
// Datenbank: In-Memory (USE_MEMORY_DB, siehe Main.fs und test.runsettings). Die Aufrufe
// sind so gewählt, dass sie ohne Token und ohne Zugangsdaten antworten, also nie YNAB
// oder Comdirect erreichen.

open System
open System.Net.Http
open System.Text
open System.Text.Json
open Microsoft.AspNetCore.Builder
open Microsoft.AspNetCore.Hosting
open Microsoft.AspNetCore.TestHost
open Microsoft.Extensions.DependencyInjection
open Microsoft.FSharp.Reflection
open Expecto
open Giraffe

do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

/// Alle Fable.Remoting-Interfaces aus `Shared.Api`: Record-Typen, deren Felder sämtlich
/// Funktionen sind. Liefert Interface-Name und die Namen seiner Endpoints.
let remotingInterfaces () : (string * string list) list =
    let apiModule = typeof<Shared.Api.SettingsApi>.DeclaringType
    apiModule.GetNestedTypes()
    |> Array.filter (fun t ->
        FSharpType.IsRecord(t, true)
        && FSharpType.GetRecordFields(t, true) |> Array.forall (fun f -> FSharpType.IsFunction f.PropertyType))
    |> Array.map (fun t -> t.Name, FSharpType.GetRecordFields(t, true) |> Array.map (fun f -> f.Name) |> List.ofArray)
    |> Array.sortBy fst
    |> List.ofArray

/// Je Interface ein Aufruf: Methode, Pfad, Rumpf. Alle antworten ohne Token und ohne
/// Zugangsdaten aus der Datenbank.
/// POST mit JSON-Argumentliste wie der Fable-Client; ein GET auf eine unit-Methode endete
/// im Testhost beim ersten Aufruf mit einer NullReferenceException in Fable.Remoting.
let private pipelineCalls : Map<string, HttpMethod * string * string option> =
    Map.ofList [
        "SettingsApi", (HttpMethod.Post, "/api/SettingsApi/getSettings", Some "[]")
        // ynab-sync-km6rx: Kategorien der Picker und Konto-Einstellungen, ohne Einrichtung lesbar.
        "BookingSettingsApi", (HttpMethod.Post, "/api/BookingSettingsApi/getCategories", Some "[]")
        "RulesApi", (HttpMethod.Post, "/api/RulesApi/getAllRules", Some "[]")
        "SyncApi", (HttpMethod.Post, "/api/SyncApi/getSyncHistory", Some "[3]")
        "LedgerApi", (HttpMethod.Post, "/api/LedgerApi/getLedgerAccounts", Some "[]")
        "BudgetApi", (HttpMethod.Post, "/api/BudgetApi/getBudgetMonth", Some "[\"kein-monat\"]")
        // budgeting-pscgb: ein leerer Name wird an der Grenze abgelehnt, ohne Settings und YNAB.
        "CategoryApi", (HttpMethod.Post, "/api/CategoryApi/saveCategoryGroup", Some "[{\"GroupId\":null,\"Name\":\"\"}]")
        // factsheets-bzan0: die Personenliste der Steckbriefe, ohne Einrichtung lesbar.
        "FactsheetApi", (HttpMethod.Post, "/api/FactsheetApi/getPersons", Some "[]")
        // design-system-bf7ry: ohne BB_VERSION `null`.
        "ServerInfoApi", (HttpMethod.Post, "/api/ServerInfoApi/getServerVersion", Some "[]")
        // infrastructure-hndrc: die Nutzer, ohne Header lesbar.
        "UsersApi", (HttpMethod.Post, "/api/UsersApi/getUsers", Some "[]")
        // ledger-g47hp: die eigenen Nachrichten, ohne `BB_PUBLIC_URL` nicht eingerichtet.
        "NotificationsApi", (HttpMethod.Post, "/api/NotificationsApi/getNotificationSettings", Some "[null]")
    ]

let withTestHost (body: HttpClient -> unit) =
    Persistence.initializeDatabase ()
    EventStore.initializeSchema ()
    Ledger.Persistence.initializeLedgerSchema ()
    Budgeting.Persistence.initializeBudgetingSchema ()
    Server.Factsheets.Persistence.initializeFactsheetsSchema ()
    Server.UserStore.initializeUsersSchema ()
    Server.Notifications.initializeNotificationsSchema ()
    let builder = WebApplication.CreateBuilder()
    builder.WebHost.UseTestServer() |> ignore
    builder.Services.AddGiraffe() |> ignore
    use app = builder.Build()
    app.UseGiraffe(Server.Api.webApp (System.TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin"))
    app.StartAsync().GetAwaiter().GetResult()
    try
        use client = app.GetTestClient()
        body client
    finally
        app.StopAsync().GetAwaiter().GetResult()

/// Wie `send`, mit dem Header `X-BB-User` der Anfrage (infrastructure-hndrc), `None` ohne.
let sendAs (user: string option) (client: HttpClient) (meth: HttpMethod, path: string, body: string option) : int * string =
    use request = new HttpRequestMessage(meth, path)
    user |> Option.iter (fun id -> request.Headers.Add(Shared.Api.UserHeader, id))
    body |> Option.iter (fun b -> request.Content <- new StringContent(b, Encoding.UTF8, "application/json"))
    use response = client.SendAsync(request).GetAwaiter().GetResult()
    int response.StatusCode, response.Content.ReadAsStringAsync().GetAwaiter().GetResult()

/// Schreibbefehle laufen mit Romans Id, wie sie der Client mitschickt.
let private send (client: HttpClient) call = sendAs (Some (Server.Users.userIdText Server.Users.romanUserId)) client call

[<Tests>]
let pipelineTests =
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Remoting-Pipeline über Api.webApp (infrastructure-am805)" [

        testCase "jedes Remoting-Interface aus Shared.Api hat einen Pipeline-Aufruf" <| fun () ->
            let reflected = remotingInterfaces () |> List.map fst |> Set.ofList
            let covered = pipelineCalls |> Map.keys |> Set.ofSeq
            Expect.isNonEmpty reflected "Reflection findet die Remoting-Interfaces"
            Expect.isEmpty (Set.difference reflected covered) "Interfaces ohne Pipeline-Aufruf"
            Expect.isEmpty (Set.difference covered reflected) "Pipeline-Aufrufe für nicht mehr vorhandene Interfaces"

        testCase "jedes Remoting-Interface antwortet über Api.webApp mit JSON-Rumpf" <| fun () ->
            // Verhindert die Wiederkehr des Ausfalls vom 2026-10-29: mit `next ctx` statt
            // `skipPipeline` im Bot-Handler kam jede dieser Anfragen mit 200 und leerem Rumpf
            // zurück.
            withTestHost (fun client ->
                for KeyValue (name, call) in pipelineCalls do
                    let status, body = send client call
                    Expect.equal status 200 $"{name}: Status"
                    Expect.isFalse (String.IsNullOrWhiteSpace body) $"{name}: Rumpf ist leer"
                    let parsed =
                        try
                            use _ = JsonDocument.Parse body
                            true
                        with _ -> false
                    Expect.isTrue parsed $"{name}: Rumpf ist kein JSON: {body}")

        // budgeting-ffjk9, budgeting-tehy1: das Lesen eines Monats der Budget-Seite läuft durch denselben Host (das
        // Nachziehen gibt es seit budgeting-tehy1 nicht mehr). Ein ungültiger Monat endet an der Grenze als JSON mit
        // fachlicher Meldung.
        testCase "getBudgetMonth antwortet über Api.webApp mit fachlicher Meldung" <| fun () ->
            withTestHost (fun client ->
                let status, answer = send client (HttpMethod.Post, "/api/BudgetApi/getBudgetMonth", Some "[\"kein-monat\"]")
                Expect.equal status 200 $"Status, Antwort {answer}"
                Expect.stringContains answer "Error" "fachlicher Fehler im Rumpf")

        // budgeting-t5ke3: der Report „Einnahmen und Ausgaben“ läuft durch denselben Host. Ein Zeitraum mit erstem Monat
        // nach dem letzten endet an der Grenze, ohne Settings und YNAB, als JSON mit fachlicher Meldung.
        testCase "getIncomeExpenseReport antwortet über Api.webApp mit fachlicher Meldung" <| fun () ->
            withTestHost (fun client ->
                let body = "[{\"FirstMonth\":\"2026-03-01\",\"LastMonth\":\"2026-02-01\"}]"
                let status, answer = send client (HttpMethod.Post, "/api/BudgetApi/getIncomeExpenseReport", Some body)
                Expect.equal status 200 $"Status, Antwort {answer}"
                Expect.stringContains answer "Error" "fachlicher Fehler im Rumpf"
                Expect.stringContains answer "liegt nach dem letzten" "Grund der Grenze")

        // budgeting-cjv3s: der Report „Ausgabenentwicklung“ läuft durch denselben Host.
        testCase "getSpendingTrendReport antwortet über Api.webApp mit fachlicher Meldung" <| fun () ->
            withTestHost (fun client ->
                let body = "[{\"FirstMonth\":\"2026-03-01\",\"LastMonth\":\"2026-02-01\"}]"
                let status, answer = send client (HttpMethod.Post, "/api/BudgetApi/getSpendingTrendReport", Some body)
                Expect.equal status 200 $"Status, Antwort {answer}"
                Expect.stringContains answer "Error" "fachlicher Fehler im Rumpf"
                Expect.stringContains answer "liegt nach dem letzten" "Grund der Grenze")

        // budgeting-q8m4z, ADR 0104: Ausgleichen läuft durch denselben Host. Ein ungültiger Monat und eine leere Liste
        // enden an der Grenze, ohne Settings und YNAB, als JSON mit fachlicher Meldung.
        testCase "assignMany antwortet über Api.webApp mit Rumpf" <| fun () ->
            withTestHost (fun client ->
                let body = "[\"kein-monat\",{\"Direction\":\"ToToBeBudgeted\",\"Lines\":[]}]"
                let status, answer = send client (HttpMethod.Post, "/api/BudgetApi/assignMany", Some body)
                Expect.equal status 200 $"Status, Antwort {answer}"
                Expect.stringContains answer "Error" "fachlicher Fehler im Rumpf"
                Expect.stringContains answer "mindestens eine Kategorie" "Grund der Grenze")

        // ledger-be7st: Depot-Ansicht und „Papier einordnen“ laufen durch denselben Host. „Neues Konto“ legt das Konto an,
        // die Lesesicht des neuen Kontos trägt danach seine Position und nur die letzten vier Ziffern der Depotnummer;
        // eine Ablehnung kommt als Liste der Meldungen.
        testCase "Papier einordnen und die Depot-Ansicht antworten über Api.webApp" <| fun () ->
            withTestHost (fun client ->
                let run work = Async.RunSynchronously work
                let isin = "XX0000000010"
                let depot =
                    match Ledger.CommandHandlers.setUpDepot { Bank = Ledger.Depot.IngBank; DepotNumber = $"{Guid.NewGuid():N}"; Name = $"be7st-{Guid.NewGuid()}" } |> run with
                    | Ok depot -> depot
                    | Error errors -> failtest $"Depot nicht eingerichtet: {errors}"
                let (Ledger.Depot.DepotId depotId) = depot.Id
                let observation : Ledger.Depot.DepotHoldingsObservation =
                    { DepotId = depot.Id; ObservedAt = DateTime(2026, 12, 18, 17, 0, 0, DateTimeKind.Utc); StatementTime = None; Total = None
                      Positions =
                        [ { Isin = isin; Wkn = Some "XX0001"; Name = "Papier erfunden"; Quantity = 3m
                            Price = Some (Ledger.Depot.PricePerUnit { Amount = 10m; Currency = "EUR" }); PriceTime = None
                            Value = Some { Amount = 30m; Currency = "EUR" }; CostPrice = Some { Amount = 9m; Currency = "EUR" } } ] }
                match Ledger.CommandHandlers.recordDepotHoldings (TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin") observation |> run with
                | Ok _ -> ()
                | Error message -> failtest message
                let name = $"be7st-{Guid.NewGuid()} ETF"
                let classify = $"[{{\"DepotId\":\"{depotId}\",\"Isin\":\"{isin}\",\"Choice\":{{\"ClassifyIntoNewAccount\":\"{name}\"}}}}]"
                let status, answer = send client (HttpMethod.Post, "/api/LedgerApi/classifySecurity", Some classify)
                Expect.equal status 200 $"Status, Antwort {answer}"
                use parsed = JsonDocument.Parse answer
                let opened = parsed.RootElement.GetProperty("Ok").GetProperty("OpenedAccountId").GetString()
                let status, view = send client (HttpMethod.Post, "/api/LedgerApi/getDepotAccountView", Some $"[\"{opened}\"]")
                Expect.equal status 200 $"Status, Antwort {view}"
                Expect.stringContains view $"\"Isin\":\"{isin}\"" "Position im neuen Konto"
                Expect.stringContains view $"\"DepotNumberEnd\":\"{depot.DepotNumber.Substring(depot.DepotNumber.Length - 4)}\"" "letzte vier Ziffern"
                Expect.isFalse (view.Contains depot.DepotNumber) "nie die ganze Depotnummer"
                let rejected = $"[{{\"DepotId\":\"{depotId}\",\"Isin\":\"XX0000000011\",\"Choice\":{{\"ClassifyIntoNewAccount\":\" \"}}}}]"
                let status, answer = send client (HttpMethod.Post, "/api/LedgerApi/classifySecurity", Some rejected)
                Expect.equal status 200 $"Status, Antwort {answer}"
                Expect.stringContains answer Server.Validation.isinInvalidText "ISIN"
                Expect.stringContains answer Server.Validation.securityAccountNameMissingText "Name")

        // ledger-h5d5q: „Neue Buchung“ eines alten Clients kommt ohne `EntryId` und bucht wie vorher, ein Aufruf mit Id
        // läuft durch den echten Host nur einmal.
        testCase "Neue Buchung ohne Id im JSON bucht, dieselbe Id zweimal bucht einmal" <| fun () ->
            withTestHost (fun client ->
                let accountId = Guid.NewGuid()
                let account : Ledger.Domain.LedgerAccount =
                    { Id = Shared.Domain.LedgerAccountId accountId; Name = "Bar h5d5q"; Kind = Ledger.Domain.BankAccount
                      BudgetAxis = Ledger.Domain.InBudget; Link = Ledger.Domain.BbOwned; Closed = false }
                Ledger.Persistence.saveAccount account |> Async.RunSynchronously
                let booking idField =
                    let day = DateTime.Today.AddDays(-1.0).ToString "yyyy-MM-dd"
                    let body =
                        $"[{{{idField}\"AccountId\":\"{accountId}\",\"Amount\":\"5\",\"IsOutflow\":true,\"PayeeName\":\"Kiosk\",\"Target\":null,\"Date\":\"{day}T00:00:00\",\"Memo\":null}}]"
                    send client (HttpMethod.Post, "/api/LedgerApi/addLedgerBooking", Some body)
                let status, answer = booking ""
                Expect.equal status 200 $"Status, Antwort {answer}"
                Expect.stringContains answer "\"Ok\"" "ohne Id gebucht"
                let withId = $"\"EntryId\":\"{Guid.NewGuid()}\","
                Expect.stringContains (booking withId |> snd) "\"Ok\"" "mit Id gebucht"
                Expect.stringContains (booking withId |> snd) Ledger.CommandHandlers.bookingAlreadyRecordedText "zweites Mal abgelehnt")

        // budgeting-qm5x9, ADR 0084 Punkt 8: Ein alter Client schickt die Aufträge ohne `CommandId`. Fable.Remoting
        // liest das fehlende Optionsfeld als `None`, der Auftrag erreicht den Handler und endet an der
        // fehlenden Einrichtung, nicht beim Deserialisieren.
        testCase "Zuweisen und Übernehmen ohne Befehls-Id im JSON erreichen den Handler" <| fun () ->
            withTestHost (fun client ->
                // Mit Token erreichten die Aufrufe YNAB; der Fall läuft nur ohne. Ohne YNAB-Ziel liegt 2099
                // außerhalb des Fensters, der Handler lehnt ab (budgeting-wjcqg).
                Expect.isNone (Persistence.Settings.getSetting "ynab_token" |> Async.RunSynchronously) "kein Token in der Test-Datenbank"
                let money = "{\"Amount\":\"10\",\"Currency\":\"EUR\"}"
                let assign =
                    $"[\"2099-01-01\",{{\"CategoryId\":\"{Guid.NewGuid()}\",\"Assigned\":{money}}}]"
                let preview =
                    $"[\"2099-01-01\",{{\"Month\":\"2099-01-01\",\"Lines\":[],\"Skipped\":[],\"Total\":{money},\"ToBeBudgeted\":{money},\"ToBeBudgetedAfter\":{money}}}]"
                for name, body in [ "assignMoney", assign; "applyTargets", preview ] do
                    let status, answer = send client (HttpMethod.Post, $"/api/BudgetApi/{name}", Some body)
                    Expect.equal status 200 $"{name}: Status, Antwort {answer}"
                    Expect.stringContains answer "Monat nicht offen" $"{name}: fachliche Meldung")

        // infrastructure-vp308: der Fehlerhandler gab jede Ausnahme mit `Propagate ex` weiter, der Rumpf trug
        // Typ, Meldung und Stacktrace mit Dateipfaden des Servers. Ein Argument, das sich nicht in den
        // erwarteten Typ lesen lässt, löst ohne Produktionsschalter eine Ausnahme mit dem Marker aus.
        testCase "eine Ausnahme in einem Remoting-Aufruf kommt ohne Meldung und Stacktrace im Rumpf an" <| fun () ->
            withTestHost (fun client ->
                for KeyValue (name, (meth, path, _)) in pipelineCalls do
                    let status, body = send client (meth, path, Some "[\"marker-vp308\", {\"x\": marker-vp308")
                    Expect.equal status 500 $"{name}: Status, Antwort {body}"
                    Expect.isFalse (body.Contains "marker-vp308") $"{name}: kein Marker im Rumpf: {body}"
                    Expect.isFalse (body.Contains "Exception") $"{name}: kein Typname im Rumpf: {body}"
                    Expect.stringContains body "Interner Fehler im Server" $"{name}: fester Satz")

        testCase "der Bot-Handler in Api.webApp beantwortet /bot ohne Token mit 401" <| fun () ->
            // Gegenprobe: der Bot-Handler sitzt wirklich in derselben Pipeline.
            withTestHost (fun client ->
                let status, _ = send client (HttpMethod.Get, "/bot/categories", None)
                Expect.equal status 401 "Bot-Pfad ohne Token")
    ]

// infrastructure-vp308: der Fehlerhandler gab jede Ausnahme mit `Propagate ex` an den Client weiter, mit Typ,
// Meldung und Stacktrace. Der Marker ist erfunden.
[<Tests>]
let errorHandlerTests =
    testList "Fehlerhandler von Fable.Remoting (infrastructure-vp308)" [
        testCase "der Fehlerhandler gibt nur einen festen Satz mit Kennung weiter, Meldung und Kennung stehen im Log" <| fun () ->
            let ex =
                try
                    failwith "marker-vp308"
                with e -> e
            Expect.isNotNull ex.StackTrace "die Ausnahme hat einen Stacktrace"
            let lines = ResizeArray<string>()
            let result = Server.Api.remotingErrorResult (fun () -> "k7x2") lines.Add "getBudgetMonth" ex
            let propagated =
                match result with
                | Fable.Remoting.Server.Propagate value ->
                    Newtonsoft.Json.JsonConvert.SerializeObject(value, Fable.Remoting.Json.FableJsonConverter())
                | Fable.Remoting.Server.Ignore -> failtest "Propagate erwartet"
            Expect.isFalse (propagated.Contains "marker-vp308") $"kein Marker: {propagated}"
            Expect.isFalse (propagated.Contains "RemotingPipelineTests") $"kein Stacktrace: {propagated}"
            Expect.isFalse (propagated.Contains "Exception") $"kein Typname: {propagated}"
            Expect.stringContains propagated "k7x2" "Kennung"
            let log = String.concat "\n" lines
            Expect.stringContains log "marker-vp308" "Meldung im Log"
            Expect.stringContains log "k7x2" "Kennung im Log"
            Expect.stringContains log "getBudgetMonth" "Methode im Log"
    ]
