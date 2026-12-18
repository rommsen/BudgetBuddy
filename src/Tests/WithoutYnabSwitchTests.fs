module WithoutYnabSwitchTests

// Schalter „ohne YNAB“ (ynab-sync-t62zr, Etappe 4 Punkt 7, ADR 0112 Nachtrag): je Stelle, die YNAB ruft oder das
// YNAB-Ziel liest, ein Test mit Token und Budget UND dem Schalter. Jeder YNAB-Port wirft; jede Stelle verhält sich wie
// ohne YNAB-Ziel oder antwortet mit „BB läuft ohne YNAB.“. Ohne den Schalter bleibt jede Stelle, wie sie war: das
// belegen die bestehenden Tests mit Token und Budget.
//
// Stellen, die den Live-Port anschließen (Test-Doktrin Punkt 3), und ihr Beleg:
// - `Ledger.CommandHandlers.mirrorYnabBudget` (`mirrorYnabBudgetWith Core.Settings.getSetting` mit den echten Abrufen):
//   Strukturwächter `isMirrorOnLiveSettings` mit Gegenbeweis in StructureGuardTests.
// - `Api.ledgerApi.retryPushToYnab` (`retryPushToYnabWith` mit `YnabTarget.resolveWith Persistence.Settings.getSetting`),
//   `Api.settingsApi.testYnabConnection` (`testYnabConnectionWith`), `Api.settingsApi.saveYnabToken` (`saveYnabTokenWith`
//   mit `YnabTarget.withoutYnabWith Persistence.Settings.getSetting`), `Api.ynabApi.getBudgets` und `getBudgetDetails`
//   (`withYnabToken`): Wächter `findMissingApiWirings` mit Gegenbeweis in StructureGuardTests.
// - `Api.budgetApiWith` liest das Ziel je Anfrage über `YnabTarget.readWith setting`: Verhalten hier über
//   `budgetApiWith`; `budgetApi` schließt `Persistence.Settings.getSetting` an (`liveBudgetApi`, unverändert).
// - `Api.categoryApiWith`: `Categories.ynabTarget` bekommt das Ziel aus `YnabTarget.readWith`, Verhalten in
//   CategoryAdminTests („ohne YNAB“ im Fall „ohne YNAB-Ziel bekommen Kategorie und Gruppe eine Guid von BB …“).
// - `Api.ynabAccessWith` (Übernahme, Referenz, Anker): BudgetTakeoverTests „Settings“; die Ports des Servers hält
//   `findMissingApiWirings` fest (unverändert).
// - Import-Ziel (`importTargetOfAccountWith`), Bob (`BotApi`, `YnabTarget.readWith deps.Setting`) und die Schreibwege des
//   Kassenbuchs (`ynabPushWith`, `ynabTargetActive`) lesen `YnabTarget.readWith` und folgen ohne eigene Änderung; Import
//   und Quick-Add-Konto hier, Bob in BotApiTests („Token und Budget gesetzt, ohne YNAB“).

open System

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Shared.Domain
open Shared.Budgeting
open Server

let private configured = [ YnabTarget.TokenSettingKey, "token-kuenstlich"; YnabTarget.BudgetSettingKey, "budget-kuenstlich" ]
let private switched = configured @ [ YnabTarget.WithoutYnabSettingKey, "2027-01-20T08:00:00Z" ]

let private settingsFrom (pairs: (string * string) list) : string -> Async<string option> =
    let map = Map.ofList pairs
    fun key -> async.Return (Map.tryFind key map)

let private run (work: Async<'a>) : 'a = Async.RunSynchronously work

/// Ein YNAB-Port, der den Test scheitern lässt.
let private noYnab _ = failwith "ohne YNAB kein YNAB-Aufruf"

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

[<Tests>]
let pureTests =
    testList "Ohne YNAB: Stellen ohne Datenbank" [
        testCase "der Spiegel ruft ohne YNAB keinen Lauf und meldet „BB läuft ohne YNAB.“, ohne den Schalter läuft er" <| fun () ->
            let runs = ref 0
            let runMirror (_: YnabTarget.YnabTarget) =
                async {
                    Threading.Interlocked.Increment runs |> ignore
                    return Ok { NewEntries = 0; ChangedEntries = 0; DeletedEntries = 0; ServerKnowledge = 0L }
                }
            Expect.equal
                (Ledger.CommandHandlers.mirrorYnabBudgetWith (settingsFrom switched) runMirror |> run)
                (Error "BB läuft ohne YNAB.")
                "ohne YNAB"
            Expect.equal runs.Value 0 "kein Lauf, also kein YNAB-Aufruf und kein Lauf-Status"
            Expect.isOk (Ledger.CommandHandlers.mirrorYnabBudgetWith (settingsFrom configured) runMirror |> run) "mit Ziel"
            Expect.equal runs.Value 1 "mit Ziel genau ein Lauf"

        // Die Fälle ohne Ziel wie bisher, jetzt über dieselbe Entscheidung: ohne Token, ohne Budget und mit einem Token
        // nur aus Leerzeichen startet kein Lauf.
        testCase "der Spiegel ruft ohne Token, ohne Budget oder mit Token aus Leerzeichen keinen Lauf und nennt den Grund" <| fun () ->
            let budget = [ YnabTarget.BudgetSettingKey, "budget-kuenstlich" ]
            for label, pairs, expected in
                [ "ohne Token", budget, "Kein YNAB-Token hinterlegt"
                  "ohne Budget", [ YnabTarget.TokenSettingKey, "token-kuenstlich" ], "Kein Standard-Budget gewählt"
                  "Token aus Leerzeichen", (YnabTarget.TokenSettingKey, "  ") :: budget, "Kein YNAB-Token hinterlegt" ] do
                Expect.equal
                    (Ledger.CommandHandlers.mirrorYnabBudgetWith (settingsFrom pairs) noYnab |> run)
                    (Error expected)
                    label

        testCase "Erneut senden antwortet ohne YNAB mit dem Satz, ohne Push und ohne Spiegel" <| fun () ->
            let result =
                Api.retryPushToYnabWith
                    (fun () -> YnabTarget.resolveWith (settingsFrom switched))
                    (fun _ -> failwith "ohne YNAB kein Push")
                    (fun () -> failwith "ohne YNAB kein Spiegel")
                    (Guid.NewGuid())
                |> run
            Expect.equal result (Error "BB läuft ohne YNAB.") "Satz"

        testCase "der Einzel-Push von Erneut senden ruft ohne YNAB keinen POST" <| fun () ->
            let create _ _ _ _ _ _ _ = failwith "ohne YNAB kein POST"
            let push = Api.entryPushFor create (YnabTarget.resolveWith (settingsFrom switched) |> run)
            Expect.equal (push Unchecked.defaultof<_> |> run) (Error (YnabError.RefusedByBb "BB läuft ohne YNAB.")) "Ablehnung"

        testCase "der Einzel-Push von Erneut senden ruft mit einem Token aus Leerzeichen keinen POST und meldet Unauthorized" <| fun () ->
            let create _ _ _ _ _ _ _ = failwith "ohne Token kein POST"
            let pairs = [ YnabTarget.TokenSettingKey, " \t"; YnabTarget.BudgetSettingKey, "budget-kuenstlich" ]
            let push = Api.entryPushFor create (YnabTarget.resolveWith (settingsFrom pairs) |> run)
            Expect.equal
                (push Unchecked.defaultof<_> |> run)
                (Error (YnabError.Unauthorized "No YNAB token configured"))
                "wie ohne Token"

        testCase "Budget-Liste und Budget-Details der Einstellungen antworten ohne YNAB mit dem Satz" <| fun () ->
            let result : YnabResult<YnabBudget list> = Api.withYnabToken (settingsFrom switched) noYnab |> run
            Expect.equal result (Error (YnabError.RefusedByBb "BB läuft ohne YNAB.")) "Budget-Liste"
            // Ohne Token wie bisher.
            Expect.equal
                (Api.withYnabToken (settingsFrom []) noYnab |> run : YnabResult<YnabBudget list>)
                (Error (YnabError.Unauthorized "No YNAB token configured"))
                "ohne Token unverändert"

        // Bug (Review zu ynab-sync-t62zr): „Token speichern“ fragte mit gesetztem Schalter noch YNAB (`getBudgets`) und
        // speicherte einen Token, den keine Stelle mehr liest.
        testCase "Token speichern antwortet ohne YNAB mit dem Satz, ohne YNAB-Aufruf und ohne zu speichern" <| fun () ->
            let result =
                Api.saveYnabTokenWith
                    (fun () -> YnabTarget.withoutYnabWith (settingsFrom switched))
                    noYnab
                    (fun _ _ _ -> failwith "ohne YNAB wird kein Token gespeichert")
                    "ynab-token-kuenstlich"
                |> run
            Expect.equal result (Error (SettingsError.DatabaseError ("validation", "BB läuft ohne YNAB."))) "Satz"

        testCase "Verbindung testen antwortet ohne YNAB mit dem Satz, ohne YNAB-Aufruf" <| fun () ->
            let result = Api.testYnabConnectionWith (settingsFrom switched) noYnab (fun _ _ -> failwith "kein YNAB") |> run
            Expect.equal result (Error (SettingsError.DatabaseError ("validation", "BB läuft ohne YNAB."))) "Satz"
            Expect.equal (Api.storedYnabToken (settingsFrom [ YnabTarget.TokenSettingKey, "t" ]) |> run) (Ok "t") "mit Token wie bisher"
    ]

/// Legt ein mit YNAB verknüpftes Kassenbuch-Konto an (wie nach einem Spiegel-Lauf).
let private mirroredAccount () : Ledger.Domain.LedgerAccount * Guid =
    let ynabId = Guid.NewGuid()
    let account : Ledger.Domain.LedgerAccount =
        { Id = Ledger.Events.LedgerAccountId (Guid.NewGuid())
          Name = $"Konto-{Guid.NewGuid()}"
          Kind = Ledger.Domain.CashAccount
          BudgetAxis = Ledger.Domain.InBudget
          Link = Ledger.Domain.YnabMirrored (YnabAccountId ynabId)
          Closed = false }
    Ledger.Persistence.saveAccount account |> run
    account, ynabId

/// Ein Monat, für den keine Kette und kein YNAB-Stand besteht: jeder Befehl endet vor jedem Schreiben.
let private farMonth = "2098-02-01"

[<Tests>]
let databaseTests =
    // Geteilt: die In-Memory-DB (Lauf-Status des Spiegels in den Einstellungen, Konten, Budget-Seite liest Kategorienliste,
    // Fenster und Kette der Anwendung). Die
    // DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Ohne YNAB: Stellen mit Datenbank" [
        // Der Lauf im Hintergrund (nach einem Push, über Bob) schluckt jede Ausnahme und speichert dann den Lauf-Status
        // „fehlgeschlagen“. Ohne YNAB darf er weder laufen noch einen Status speichern: der gespeicherte Status bleibt
        // gleich. Ignoriert der Spiegel den Schalter, wirft `noYnab`, und der neue Status „fehlgeschlagen“ macht den
        // Test rot.
        testCase "der Spiegel im Hintergrund läuft ohne YNAB nicht und speichert keinen Lauf-Status" <| fun () ->
            Persistence.initializeDatabase ()
            let before = Ledger.CommandHandlers.loadLastMirrorRun () |> run
            Ledger.CommandHandlers.runMirrorInBackground (fun () ->
                Ledger.CommandHandlers.mirrorYnabBudgetWith (settingsFrom switched) noYnab)
            |> run
            Expect.equal (Ledger.CommandHandlers.loadLastMirrorRun () |> run) before "Lauf-Status unverändert"

        testCase "das Import-Ziel löst ohne YNAB das Kassenbuch-Konto über ledger_accounts auf, ohne YNAB-Ziel" <| fun () ->
            // Die Schemata, die der Fall liest (Kassenbuch, Budget, Einstellungen).
            Ledger.Persistence.initializeLedgerSchema ()
            Budgeting.Persistence.initializeBudgetingSchema ()
            Persistence.initializeDatabase ()
            let account, ynabId = mirroredAccount ()
            match Api.importTargetOfAccountWith (settingsFrom switched) (Some (ynabId.ToString())) |> run with
            | Ok (target, ynabAccount, ledgerAccount) ->
                Expect.isNone target "kein YNAB-Ziel, der Abruf pusht nicht"
                Expect.equal (ynabAccount, ledgerAccount.Id) (YnabAccountId ynabId, account.Id) "Konto aus ledger_accounts"
            | Error reason -> failtest $"Ziel erwartet, war: {reason}"

        testCase "das Quick-Add-Konto von Bob löst sich ohne YNAB über ledger_accounts auf" <| fun () ->
            // Die Schemata, die der Fall liest (Kassenbuch, Budget, Einstellungen).
            Ledger.Persistence.initializeLedgerSchema ()
            Budgeting.Persistence.initializeBudgetingSchema ()
            Persistence.initializeDatabase ()
            let account, ynabId = mirroredAccount ()
            let setting = settingsFrom (switched @ [ Ledger.QueryHandlers.quickAddAccountSettingKey, ynabId.ToString() ])
            Expect.equal
                (Ledger.QueryHandlers.resolveQuickAddAccountWith setting |> run)
                (Ok { LedgerAccountId = account.Id; YnabAccountId = YnabAccountId ynabId; AccountName = account.Name })
                "aufgelöst"

        // Die Budget-Seite mit Token, Budget und Schalter gegen dieselbe Seite ganz ohne Einstellungen: jeder Endpoint
        // antwortet gleich, kein Port entsteht. Die YNAB-Befehle melden den Satz.
        testCase "die Budget-Seite liest und schreibt ohne YNAB wie ohne YNAB-Ziel, die YNAB-Befehle melden den Satz" <| fun () ->
            // Die Schemata, die der Fall liest (Kassenbuch, Budget, Einstellungen).
            Ledger.Persistence.initializeLedgerSchema ()
            Budgeting.Persistence.initializeBudgetingSchema ()
            Persistence.initializeDatabase ()
            let berlin = TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin"
            // `farMonth` ist der laufende Monat, sonst läge er außerhalb des Fensters (budgeting-wjcqg).
            let clock () = DateTime(2098, 2, 11, 9, 0, 0, DateTimeKind.Utc)
            let apiOn (pairs: (string * string) list) =
                Api.budgetApiWith (settingsFrom pairs) noYnab noYnab clock berlin
            let off, none = apiOn switched, apiOn []
            let category = Guid.NewGuid()
            let same (label: string) (call: Shared.Api.BudgetApi -> Async<'a>) =
                Expect.equal (call off |> run) (call none |> run) label
            same "Rahmen" (fun api -> api.getBudgetFrame ())
            same "Monat" (fun api -> api.getBudgetMonth farMonth)
            same "Nachziehen" (fun api -> api.syncBudgetMonth farMonth)
            same "Vorschau Targets" (fun api -> api.previewTargets farMonth)
            same "Erneut senden Targets" (fun api -> api.retryFailedTargets (Guid.NewGuid().ToString()))
            // Targets anwenden mit Befehls-Id im laufenden Monat: die Validierung lässt es durch, das Schreibziel
            // entsteht (`destinationFor`); mit Ziel würde `portFor` werfen.
            let shown : TargetPreview =
                { Month = farMonth
                  Lines = []
                  Skipped = []
                  Total = eur 0m
                  ToBeBudgeted = eur 0m
                  ToBeBudgetedAfter = eur 0m
                  CommandId = Some (Guid.NewGuid()) }
            same "Targets anwenden" (fun api -> api.applyTargets farMonth shown)
            Expect.equal
                (off.applyTargets farMonth shown |> run)
                (Error Budgeting.QueryHandlers.NoBbMonthText)
                "Targets anwenden plant auf BBs Monat, nicht an der Validierung abgelehnt"
            same "Verschieben" (fun api ->
                api.moveMoney farMonth { Source = ToBeBudgetedSide; Target = CategorySide category; Amount = eur 5m; CommandId = None })
            same "Zuweisen" (fun api -> api.assignMoney farMonth { CategoryId = category; Assigned = eur 5m; CommandId = None })
            same "Mehrfach-Zuweisen" (fun api ->
                api.assignMany farMonth { Direction = FromToBeBudgeted; Lines = [ { CategoryId = category; Amount = eur 5m } ]; CommandId = None })
            same "Pause" (fun api -> api.setTargetPause farMonth { CategoryId = category; Intent = PauseTarget; CommandId = None })
            same "Target ändern" (fun api ->
                api.changeCategoryTarget farMonth { CategoryId = category; Shown = None; Wanted = None; CommandId = None })
            same "Targets prüfen" (fun api -> api.getTargetCheck ())
            Expect.equal (off.syncBudgetMonth "2026-12-01" |> run) (Ok MonthUnchanged) "Nachziehen ohne YNAB unverändert"
            Expect.equal (off.retryTargetToYnab category |> run) (Error "BB läuft ohne YNAB.") "Target erneut senden"
            Expect.equal (off.writeAllTargetsToYnab () |> run) (Error "BB läuft ohne YNAB.") "alle Targets nach YNAB"

        testCase "Übernahme, Referenz und Anker rufen ohne YNAB nicht YNAB und schreiben keine Log-Zeile" <| fun () ->
            let access () = Api.ynabAccessWith (settingsFrom switched)
            let berlin = TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin"
            let clock () = DateTime(2026, 12, 11, 9, 0, 0, DateTimeKind.Utc)
            let stop = exn "ein Takt"
            let oneTick (start: (string -> unit) -> (TimeSpan -> Async<unit>) -> Async<unit>) : string list * TimeSpan list =
                let logged, waited = ResizeArray<string>(), ResizeArray<TimeSpan>()
                let delay (span: TimeSpan) = async { waited.Add span; return raise stop }
                try start logged.Add delay |> run with ex when obj.ReferenceEquals(ex, stop) -> ()
                List.ofSeq logged, List.ofSeq waited
            let takeover : Budgeting.TakeoverWorker.TakeoverPort =
                { Settings = access
                  FetchMonths = fun _ _ -> failwith "ohne YNAB kein Monatsfenster"
                  FetchMonth = fun _ _ _ -> failwith "ohne YNAB kein Monat"
                  LoadTakenOver = fun () -> failwith "ohne YNAB nichts zu übernehmen"
                  EnsureTakenOver = fun _ _ _ -> failwith "ohne YNAB keine Übernahme" }
            let logged, waited = oneTick (fun log delay -> Budgeting.TakeoverWorker.runWith takeover berlin clock delay log)
            Expect.isEmpty logged "Übernahme: keine Log-Zeile"
            Expect.equal waited [ TimeSpan.FromHours 6.0 ] "Übernahme: ein Takt, dann warten"
            let conn, connect = BudgetEventsFixture.isolatedDb ()
            use _ = conn
            Budgeting.Persistence.createYnabReferenceSchemaOn conn
            let reference =
                Budgeting.ReferenceWorker.referencePortWith
                    connect
                    access
                    (fun _ _ _ -> failwith "ohne YNAB kein Monat")
                    (fun _ _ -> failwith "ohne YNAB kein Monatsfenster")
                    Api.liveLedgerInputPort
            let logged, waited = oneTick (fun log delay -> Budgeting.ReferenceWorker.runWith reference berlin clock delay log)
            Expect.isEmpty logged "Referenz und Anker: keine Log-Zeile"
            Expect.equal (List.length waited) 1 "Referenz: ein Takt, dann warten"
            Expect.equal
                (Budgeting.ReferenceWorker.anchorStep reference.Anchor berlin clock noYnab ignore |> run)
                (Budgeting.ReferenceWorker.AnchorOutcome.Ynab Budgeting.Domain.TakeoverOutcome.WithoutYnab)
                "Anker steht still"
    ]
