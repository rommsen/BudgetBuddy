module LedgerCashBookingTests

// Barbuchung für Bob (ledger-bk3q8): der Befehl (`cashBookingInput`, `addCashBookingWith`), die
// Lesefunktionen für Quick-Add-Konto und Kategorie und die Adapter mit Ports in `Server.Api`.
// Die Seite Quick Add samt `addQuickAdd` ist mit ledger-ea70s entfallen; der Actor `QuickAdd`
// bleibt für bestehende Ereignisse. Den Push einer Kassenbuch-Buchung nach YNAB gibt es seit
// ledger-cmd1j nicht mehr (ADR 0119).

open System

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Persistence
open Ledger.CommandHandlers
open Ledger.QueryHandlers

let private at = DateTime(2026, 11, 7, 9, 0, 0, DateTimeKind.Utc)
let private day = DateTime(2026, 11, 6, 0, 0, 0, DateTimeKind.Utc)

let private freshAccount () = LedgerAccountId (Guid.NewGuid())
let private freshCategory (name: string) : CategoryRef =
    { CategoryId = YnabCategoryId (Guid.NewGuid()); CategoryName = name }

let private initialize () =
    initializeLedgerSchema ()
    global.Persistence.initializeDatabase ()

let private eventsOf (entryId: EntryId) = loadEventsForEntry entryId |> Async.RunSynchronously

let private eventTypesOf (entryId: EntryId) = eventsOf entryId |> List.map (fun r -> r.EventType)

/// Legt ein mit YNAB verknüpftes Kassenbuch-Konto an (wie nach einem Spiegel-Lauf).
let private mirroredAccount () : LedgerAccount =
    let account = {
        Id = freshAccount ()
        Name = $"Bar-{Guid.NewGuid()}"
        Kind = CashAccount
        BudgetAxis = InBudget
        Link = YnabMirrored (YnabAccountId (Guid.NewGuid()))
        Closed = false
    }
    saveAccount account |> Async.RunSynchronously
    account

let private ynabIdOf (account: LedgerAccount) =
    match account.Link with
    | YnabMirrored id -> id
    | BbOwned -> failtest "Konto ohne YNAB-Verknüpfung"

let private settingsFrom (pairs: (string * string) list) : string -> Async<string option> =
    let map = Map.ofList pairs
    fun key -> async.Return (Map.tryFind key map)

// ============================================
// Barbuchung: Kassenbuch-Eingabe
// ============================================

let private booking (accountId: LedgerAccountId) : CashBooking = {
    AccountId = accountId
    Date = day
    Amount = 12.50m
    IsOutflow = true
    Payee = "  Kiosk  "
    Memo = Some "  Kaffee am Bahnhof "
    Category = None
}

[<Tests>]
let cashBookingInputTests =
    testList "Ledger Barbuchung (rein)" [
        testCase "eine Ausgabe steht negativ im Kassenbuch" <| fun () ->
            let input = cashBookingInput (booking (freshAccount ()))
            Expect.equal input.Amount { Amount = -12.50m; Currency = "EUR" } "negativ im Kassenbuch"

        testCase "eine Einnahme steht positiv im Kassenbuch" <| fun () ->
            let input = cashBookingInput { booking (freshAccount ()) with IsOutflow = false }
            Expect.equal input.Amount.Amount 12.50m "positiv im Kassenbuch"

        testCase "Payee und Memo werden getrimmt, leere Werte fallen weg" <| fun () ->
            let input = cashBookingInput (booking (freshAccount ()))
            Expect.equal input.Payee (Some "Kiosk") "Payee getrimmt"
            Expect.equal input.Memo (Some "Kaffee am Bahnhof") "Memo getrimmt"
            let input = cashBookingInput { booking (freshAccount ()) with Payee = "  "; Memo = Some " " }
            Expect.equal input.Payee None "leerer Payee"
            Expect.equal input.Memo None "leeres Memo fällt weg"

        testCase "die Kategorie steht mit Id und Namen im Kassenbuch" <| fun () ->
            let category = freshCategory "Kaffee"
            let input = cashBookingInput { booking (freshAccount ()) with Category = Some category }
            Expect.equal input.Category (Some category) "Id und Name im Kassenbuch"
            Expect.equal (cashBookingInput (booking (freshAccount ()))).Category None "ohne Kategorie"
    ]

// ============================================
// Barbuchung: der gemeinsame Befehl (Vorlage `addCashExpense`)
// ============================================

[<Tests>]
let addCashBookingTests =
    let testCase name body = testCase name (fun () -> initialize (); body ())

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Ledger Barbuchung (Befehl)" [
        // ledger-wy10y (ADR 0119 Punkt 5): Bob bucht nur ins Kassenbuch. Vorher ging die Barbuchung mit YNAB-Ziel als Push
        // hinaus und wurde mit `EntryLinkedToYnab` verknüpft.
        testCase "die Barbuchung steht unter der vorgegebenen Id, nur CashExpenseAdded mit Actor Bob, ohne Push" <| fun () ->
            let entryId = newEntryId ()
            let result = addCashBookingWith addCashExpense Bob at entryId (booking (freshAccount ())) |> Async.RunSynchronously
            Expect.equal result entryId "vorgegebene Id"
            Expect.equal (eventTypesOf entryId) [ "CashExpenseAdded" ] "nur die Buchung"
            Expect.equal (eventsOf entryId |> List.map (fun r -> r.Event.Actor)) [ Bob ] "Actor Bob"
            let stored = loadEntry entryId |> Async.RunSynchronously |> Option.get
            Expect.isFalse stored.LinkedToYnab "nicht verknüpft"
            Expect.isNone stored.PushToYnabFailure "kein Fehlschlag"
            Expect.equal stored.Amount.Amount -12.50m "Ausgabe negativ im Kassenbuch"
    ]

// ============================================
// Quick-Add-Konto und Kategorie (Lesefunktionen)
// ============================================

[<Tests>]
let quickAddAccountTests =
    let testCase name body = testCase name (fun () -> initialize (); body ())

    testList "Ledger Quick-Add-Konto auflösen" [
        testCase "ohne Einstellung: fester Satz" <| fun () ->
            let result = resolveQuickAddAccountWith (settingsFrom []) |> Async.RunSynchronously
            Expect.equal result (Error "Kein Quick-Add-Konto eingerichtet. Wähle es in den Einstellungen aus.") "nicht eingerichtet, ohne „unter YNAB“ (ynab-sync-hvgyk)"

        testCase "keine Guid: fester Satz" <| fun () ->
            let result =
                resolveQuickAddAccountWith (settingsFrom [ quickAddAccountSettingKey, "kein-konto" ]) |> Async.RunSynchronously
            Expect.equal result (Error "Das Quick-Add-Konto ist ungültig eingerichtet. Wähle es in den Einstellungen neu aus.") "ungültig, ohne „unter YNAB“ (ynab-sync-hvgyk)"

        testCase "ohne gespiegeltes Kassenbuch-Konto: fester Satz" <| fun () ->
            let setting = settingsFrom [ quickAddAccountSettingKey, Guid.NewGuid().ToString() ]
            Expect.equal (resolveQuickAddAccountWith setting |> Async.RunSynchronously) (Error quickAddAccountNotMirroredText) "nicht gespiegelt"

        testCase "mit gespiegeltem Konto: Kassenbuch-Konto, YNAB-Konto und Name" <| fun () ->
            let account = mirroredAccount ()
            let (YnabAccountId guid) = ynabIdOf account
            let result = resolveQuickAddAccountWith (settingsFrom [ quickAddAccountSettingKey, guid.ToString() ]) |> Async.RunSynchronously
            Expect.equal result (Ok { LedgerAccountId = account.Id; YnabAccountId = ynabIdOf account; AccountName = account.Name; BudgetAxis = Ledger.Domain.InBudget; Closed = false }) "aufgelöst"

        // ledger-hhgab: Bobs Buchung trägt immer eine Kategorie, ein Konto außerhalb des Budgets hat keine.
        testCase "ein Quick-Add-Konto außerhalb des Budgets löst auf, ist für Bob aber kein Ziel" <| fun () ->
            let ynabId = Guid.NewGuid()
            let outside : LedgerAccount =
                { Id = LedgerAccountId (Guid.NewGuid()); Name = "Bausparvertrag hhgab"; Kind = BankAccount
                  BudgetAxis = OutsideBudget; Link = YnabMirrored (YnabAccountId ynabId); Closed = false }
            Ledger.Persistence.saveMirroredAccount outside None None |> Async.RunSynchronously
            let resolve (id: Guid) =
                resolveQuickAddAccountWith (settingsFrom [ quickAddAccountSettingKey, id.ToString() ])
                |> Async.RunSynchronously
                |> Result.bind (Server.BotApi.botTargetOf None)
            Expect.equal (resolve ynabId) (Error Server.BotApi.botAccountOutsideBudgetText) "Bob lehnt ab"
            let inside = mirroredAccount ()
            let (YnabAccountId insideId) = ynabIdOf inside
            Expect.isOk (resolve insideId) "im Budget bleibt es Bobs Ziel"
    ]

let private guidOf (YnabCategoryId id) = id

let private resolveFrom (mirrored: Map<Guid, string>) (categoryId: YnabCategoryId) =
    resolveCategoryRefWith (fun () -> async.Return mirrored) categoryId |> Async.RunSynchronously

[<Tests>]
let categoryResolutionTests =
    // ledger-t8k2h (ADR 0112 Punkt 4): es gilt nur BBs Kategorienliste, seit ledger-cmd1j ohne Rückfall auf YNAB.
    testList "Ledger Kategorie einer Barbuchung auflösen" [
        testCase "der Name kommt aus BBs Kategorienliste" <| fun () ->
            let category = freshCategory "Kaffee"
            Expect.equal (resolveFrom (Map.ofList [ guidOf category.CategoryId, "Kaffee" ]) category.CategoryId) (Ok category) "aus der Liste"

        testCase "eine Kategorie, die BBs Liste nicht kennt, ist abgelehnt" <| fun () ->
            Expect.equal
                (resolveFrom Map.empty (freshCategory "Neu").CategoryId)
                (Error categoryUnknownText)
                "der Satz ohne YNAB-Bezug"
            Expect.equal categoryUnknownText "Die Kategorie gibt es nicht mehr." "Satz"
    ]

// ============================================
// Adapter mit Ports (`Server.Api`)
// ============================================

/// Das Import-Konto wie im Abruf: über `liveImportTargetWith`, den Produktionsweg (ledger-t7ghn).
let private resolveImportTarget (setting: string -> Async<string option>) (key: string) : Result<LedgerAccountId, string> =
    (Server.Api.liveImportTargetWith setting key).Resolve ()
    |> Async.RunSynchronously
    |> Result.map (fun target -> target.LedgerAccountId)

[<Tests>]
let adapterTests =
    let testCase name body = testCase name (fun () -> initialize (); body ())

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Ledger Barbuchung (Adapter mit Ports)" [
        testCase "Import-Push und erzwungener Import ohne gespiegeltes Kassenbuch-Konto: Fehler vor jedem Schreiben" <| fun () ->
            let setting = settingsFrom [ "ynab_default_account_id", Guid.NewGuid().ToString() ]
            match resolveImportTarget setting "ynab_default_account_id" with
            | Error message ->
                Expect.stringContains message "in den Einstellungen neu aus" "sagt, was zu tun ist"
            | other -> failtest $"Fehler erwartet, war: {other}"

        testCase "Import-Push mit ungültiger Import-Konto-Id: fester Satz statt Absturz" <| fun () ->
            // Verhindert den Bug, dass `Guid.Parse` bei kaputtem `ynab_default_account_id` warf und
            // Roman nur "Interner Fehler im Server" sah (Review rv/backend).
            let setting = settingsFrom [ "ynab_default_account_id", "keine-guid" ]
            match resolveImportTarget setting "ynab_default_account_id" with
            | Error message ->
                Expect.equal message Server.Api.importAccountInvalidText "fester Satz"
            | other -> failtest $"Fehler erwartet, war: {other}"

        // Review-Fund zu banking-import-qtta4: das Ziel eines Abrufs liest das YNAB-Konto unter dem Schlüssel seiner
        // Quelle (die ING bekommt eigene Zielkonten). Ein fester Comdirect-Schlüssel buchte jede Quelle ins Comdirect-Konto.
        testCase "das Import-Ziel liest das YNAB-Konto unter dem Schlüssel, den die Quelle nennt" <| fun () ->
            let account = mirroredAccount ()
            let (YnabAccountId guid) = ynabIdOf account
            let setting = settingsFrom [ "ynab_ing_account_id", guid.ToString() ]
            Expect.equal (resolveImportTarget setting "ynab_ing_account_id") (Ok account.Id) "Konto unter dem genannten Schlüssel"

        testCase "ist nur das Comdirect-Import-Konto gesetzt, fehlt das Ziel unter einem anderen Schlüssel" <| fun () ->
            let account = mirroredAccount ()
            let (YnabAccountId guid) = ynabIdOf account
            let setting = settingsFrom [ importAccountSettingKey, guid.ToString() ]
            Expect.equal (resolveImportTarget setting "ynab_ing_account_id") (Error Server.Api.importAccountMissingText) "nicht eingerichtet"

        // Review-Fund zu banking-import-t7adz: das Ziel eines ING-Importkontos ist sein eigenes YNAB-Konto. Ein Ziel über einen
        // Settings-Schlüssel buchte die ING ins Import-Konto von Comdirect.
        testCase "das Ziel eines ING-Importkontos ist sein YNAB-Konto, nicht das Import-Konto von Comdirect" <| fun () ->
            let ingAccount = mirroredAccount ()
            let comdirectAccount = mirroredAccount ()
            let (YnabAccountId comdirectGuid) = ynabIdOf comdirectAccount
            let setting =
                settingsFrom (
                    [ importAccountSettingKey, comdirectGuid.ToString()
                      "ynab_default_account_id", comdirectGuid.ToString() ])
            let importAccount : IngImportAccount =
                { Iban = "DE02120300000000202051"; Label = "Girokonto"; Kind = IngGiro
                  YnabAccountId = ynabIdOf ingAccount; StartDate = DateTime(2026, 12, 1) }
            match (Server.Api.liveIngImportTargetWith setting importAccount).Resolve () |> Async.RunSynchronously with
            | Ok resolved ->
                Expect.equal resolved.LedgerAccountId ingAccount.Id "das Konto des Importkontos"
            | Error reason -> failtest $"Ziel erwartet, war: {reason}"

        // banking-import-m7b3z (ADR 0112 Punkt 8): das Ziel des Abrufs löst ohne YNAB-Einstellungen ins Kassenbuch-Konto
        // auf (seit ynab-sync-h9s8f liest es keine YNAB-Einstellung mehr).
        testCase "Comdirect und ING lösen ins Kassenbuch-Konto auf" <| fun () ->
            let comdirectAccount = mirroredAccount ()
            let ingAccount = mirroredAccount ()
            let (YnabAccountId comdirectGuid) = ynabIdOf comdirectAccount
            let setting = settingsFrom [ importAccountSettingKey, comdirectGuid.ToString() ]
            Expect.equal (resolveImportTarget setting importAccountSettingKey) (Ok comdirectAccount.Id) "Comdirect"
            let importAccount : IngImportAccount =
                { Iban = "DE02120300000000202051"; Label = "Girokonto"; Kind = IngGiro
                  YnabAccountId = ynabIdOf ingAccount; StartDate = DateTime(2026, 12, 1) }
            match (Server.Api.liveIngImportTargetWith setting importAccount).Resolve () |> Async.RunSynchronously with
            | Ok resolved ->
                Expect.equal resolved.LedgerAccountId ingAccount.Id "ING"
            | Error reason -> failtest $"Ziel erwartet, war: {reason}"

        testCase "ohne Import-Konto: der Satz nennt nur das Konto, nicht Token und Budget" <| fun () ->
            let setting = settingsFrom []
            Expect.equal
                (resolveImportTarget setting importAccountSettingKey)
                (Error "Kein Import-Konto eingerichtet. Wähle es in den Einstellungen aus.")
                "eigener Satz ohne Token und Budget"

        testCase "ungültige Konto-Id und fehlendes gespiegeltes Konto scheitern mit eigenem Satz" <| fun () ->
            match resolveImportTarget (settingsFrom [ importAccountSettingKey, "keine-guid" ]) importAccountSettingKey with
            | Error message ->
                Expect.equal message "Das Import-Konto ist ungültig eingerichtet. Wähle es in den Einstellungen neu aus." "ungültig, ohne „unter YNAB“ (ynab-sync-hvgyk)"
            | other -> failtest $"Fehler erwartet, war: {other}"
            match resolveImportTarget (settingsFrom [ importAccountSettingKey, Guid.NewGuid().ToString() ]) importAccountSettingKey with
            | Error message ->
                Expect.stringContains message "kein Kassenbuch-Konto" "kein Kassenbuch-Konto zum Import-Konto"
            | other -> failtest $"Fehler erwartet, war: {other}"
    ]

// ============================================
// Bobs echte Umgebung: Quick-Add-Konto über die gemeinsame Lesefunktion
// ============================================

[<Tests>]
let botLiveTargetTests =
    // Geteilt: die In-Memory-DB (`TestGroups.InMemoryDb`), hier die Einstellung des Quick-Add-Kontos.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Bot echte Umgebung (Quick-Add-Konto)" [
        // Belegt, dass der Live-Port die Budget-Achse prüft (ledger-hhgab): `botTargetOf` allein ist oben geprüft, ohne
        // den Anschluss buchte Bob eine Kategorie auf ein Konto außerhalb des Budgets.
        testCase "die echte Umgebung lehnt ein Quick-Add-Konto außerhalb des Budgets ab, im Budget ist es das Ziel" <| fun () ->
            initialize ()
            let live = Server.BotApi.liveDeps (TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin")
            let resolveWith (account: LedgerAccount) =
                let (YnabAccountId id) = ynabIdOf account
                global.Persistence.Settings.setSetting quickAddAccountSettingKey (id.ToString()) false |> Async.RunSynchronously
                live.ResolveTarget () |> Async.RunSynchronously
            let inside = mirroredAccount ()
            let outside = { mirroredAccount () with BudgetAxis = OutsideBudget }
            saveAccount outside |> Async.RunSynchronously
            let previous = global.Persistence.Settings.getSetting quickAddAccountSettingKey |> Async.RunSynchronously
            try
                Expect.equal (resolveWith outside) (Error Server.BotApi.botAccountOutsideBudgetText) "außerhalb"
                Expect.equal
                    (resolveWith inside |> Result.map (fun target -> target.LedgerAccountId, target.AccountName))
                    (Ok (inside.Id, inside.Name))
                    "im Budget"
            finally
                match previous with
                | Some value -> global.Persistence.Settings.setSetting quickAddAccountSettingKey value false |> Async.RunSynchronously
                | None -> global.Persistence.Settings.deleteSetting quickAddAccountSettingKey |> Async.RunSynchronously

        // Bug ledger-h5d5q: Bob buchte auf ein geschlossenes Konto und auf das Import-Konto, „Neue Buchung“ lehnt beide ab.
        testCase "die echte Umgebung lehnt ein geschlossenes Quick-Add-Konto und das Import-Konto ab" <| fun () ->
            initialize ()
            let live = Server.BotApi.liveDeps (TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin")
            let keys = [ quickAddAccountSettingKey; importAccountSettingKey ]
            let read key = global.Persistence.Settings.getSetting key |> Async.RunSynchronously
            let write key value = global.Persistence.Settings.setSetting key value false |> Async.RunSynchronously
            let previous = keys |> List.map (fun key -> key, read key)
            let resolveWith (quickAdd: LedgerAccount) (import: LedgerAccount) =
                let text account = let (YnabAccountId id) = ynabIdOf account in id.ToString()
                write quickAddAccountSettingKey (text quickAdd)
                write importAccountSettingKey (text import)
                live.ResolveTarget () |> Async.RunSynchronously |> Result.map (fun target -> target.LedgerAccountId)
            let bar, giro = mirroredAccount (), mirroredAccount ()
            let closed = { mirroredAccount () with Closed = true }
            saveAccount closed |> Async.RunSynchronously
            try
                Expect.equal (resolveWith closed giro) (Error Server.Validation.bookingAccountClosedText) "geschlossen"
                Expect.equal (resolveWith giro giro) (Error Server.Validation.bookingImportAccountText) "Import-Konto"
                Expect.equal (resolveWith bar giro) (Ok bar.Id) "ein offenes Konto ohne Import bleibt das Ziel"
            finally
                for key, value in previous do
                    match value with
                    | Some text -> write key text
                    | None -> global.Persistence.Settings.deleteSetting key |> Async.RunSynchronously

        testCase "die echte Umgebung löst das Quick-Add-Konto über die gemeinsame Lesefunktion auf" <| fun () ->
            // Belegt den Live-Port `ResolveTarget` (Test-Doktrin Punkt 3). Die Test-Datenbank
            // hat kein gespiegeltes Quick-Add-Konto; die Negativtabelle setzt die Einstellung
            // kurz auf eine fremde Id, deshalb gilt einer der beiden festen Sätze.
            initialize ()
            let live = Server.BotApi.liveDeps (TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin")
            match live.ResolveTarget () |> Async.RunSynchronously with
            | Error reason ->
                Expect.contains [ quickAddAccountMissingText; quickAddAccountNotMirroredText ] reason "Satz der Lesefunktion"
            | Ok target -> failtest $"kein Konto erwartet, war: {target}"
    ]

// ============================================
// Bob: Commit über die gemeinsame Barbuchung
// ============================================

[<Tests>]
let botCashBookingTests =
    // Geteilt: die In-Memory-DB (`TestGroups.InMemoryDb`), der Commit schreibt die Barbuchung in die gemeinsame DB.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Bot Barbuchung (Commit)" [
        testCase "Bobs Commit bucht die Barbuchung ins Kassenbuch, ohne Push, mit pushed_to_ynab false" <| fun () ->
            initialize ()
            let ledgerAccount = freshAccount ()
            let category : YnabCategory =
                { Id = YnabCategoryId (Guid.NewGuid()); Name = "Haushaltshilfe"; GroupName = "Haushalt"; Available = None; Hidden = false }
            // Ein eigener, ferner Tag, damit keine Tagesgrenze eines anderen Tests zählt. Die Jahre 2070 bis 2078
            // gehören nur diesem Test: der frühere Bereich 2040 bis 2048 traf Jahre, die andere Listen für sich
            // beanspruchen (etwa 2043 und 2044 in `LedgerMonthSumsTests`, deren Saldo über alle Konten zählt), und
            // machte sie zufällig rot. Bobs Grenze „höchstens 31 Tage zurück“ misst gegen `Now` (derselbe Tag), nicht
            // gegen die echte Uhr.
            let today = DateTime(2070, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddDays(float (Random.Shared.Next(0, 3000)))
            let deps : Server.BotApi.BotDeps = {
                Token = fun () -> Some "bk3q8-token"
                MaxAmountEur = fun () -> Server.ServerConfig.Default
                Now = fun () -> today.AddHours 10.0
                BerlinZone = TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin"
                LoadCategoryList =
                    fun () ->
                        let groupId = Guid.NewGuid()
                        async.Return (
                            Ok
                                ({ Groups =
                                    [ { Group = { Id = groupId; Name = "Haushalt"; Position = 0; HiddenInYnab = false; DeletedInYnab = false }
                                        Categories =
                                          [ { Id = category.Id; GroupId = Some groupId; Name = category.Name; Kind = Server.Budgeting.CategoryList.Normal
                                              Position = 0; HiddenInYnab = false; DeletedInYnab = false } ] } ]
                                   Ungrouped = [] } : Server.Budgeting.CategoryList.CategoryList)
                        )
                LoadCategoryLayout = fun () -> async.Return (Ok Shared.Budgeting.emptyCategoryLayout)
                ResolveTarget =
                    fun () ->
                        async.Return (Ok { LedgerAccountId = ledgerAccount; AccountName = "Bar" } : Result<Server.BotApi.BotTarget, string>)
                AddCashExpense = addCashExpense
                Store = Server.BotApi.BotPreviewStore()
                Limiter = Server.BotApi.BotRateLimiter(1000, Server.BotApi.rateLimitWindow)
            }
            let call (path: string) (body: string) =
                let ctx = Microsoft.AspNetCore.Http.DefaultHttpContext()
                ctx.Request.Method <- "POST"
                ctx.Request.Path <- Microsoft.AspNetCore.Http.PathString path
                ctx.Request.Headers["Authorization"] <- "Bearer bk3q8-token"
                ctx.Request.Body <- new IO.MemoryStream(Text.Encoding.UTF8.GetBytes body)
                let responseBody = new IO.MemoryStream()
                ctx.Response.Body <- responseBody
                let next : Giraffe.Core.HttpFunc = fun c -> Threading.Tasks.Task.FromResult(Some c)
                (Server.BotApi.handler deps next ctx).GetAwaiter().GetResult() |> ignore
                responseBody.Position <- 0L
                ctx.Response.StatusCode, Text.Json.JsonDocument.Parse((new IO.StreamReader(responseBody)).ReadToEnd()).RootElement
            let payee = $"bk3q8-{Guid.NewGuid()}"
            let date = today.ToString("yyyy-MM-dd")
            let status, json =
                call "/bot/transactions/preview" $"""{{"amount": 5.25, "direction": "outflow", "payee": "{payee}", "category": "Haushaltshilfe", "date": "{date}"}}"""
            Expect.equal status 200 "Vorschau"
            let previewId = json.GetProperty("preview_id").GetString()
            let status, json = call $"/bot/transactions/{previewId}/commit" ""
            Expect.equal status 200 "Commit"
            let entryId = EntryId (Guid.Parse(json.GetProperty("entry_id").GetString()))
            let stored = loadEntry entryId |> Async.RunSynchronously |> Option.get
            Expect.equal stored.Amount.Amount -5.25m "Ausgabe negativ im Kassenbuch"
            Expect.equal stored.AccountId ledgerAccount "Kassenbuch-Konto der Vorschau"
            Expect.equal (eventsOf entryId |> List.map (fun r -> r.EventType, r.Event.Actor)) [ "CashExpenseAdded", Bob ] "nur die Buchung, Actor Bob"
            Expect.isFalse (json.GetProperty("pushed_to_ynab").GetBoolean()) "pushed_to_ynab"
            Expect.equal (json.GetProperty("push_error").ValueKind) Text.Json.JsonValueKind.Null "push_error"
            Expect.isFalse stored.LinkedToYnab "nicht verknüpft"
    ]

/// Eine in BB erfasste Barbuchung auf `account`, danach die Ereignisse aus `after`.
let private seedCashEntry (account: LedgerAccount) (after: LedgerEventBody list) : Guid =
    let entryId = newEntryId ()
    let event body = { EntryId = entryId; OccurredAt = at; Actor = QuickAdd; Body = body }
    let added =
        CashExpenseAdded {
            AccountId = account.Id
            Date = day
            Amount = { Amount = -1m; Currency = "EUR" }
            Payee = Some "Kiosk s1weh"
            Memo = None
            Category = None
            Cleared = Uncleared
            Approved = false
            ImportId = None
        }
    appendAndApply (event added :: List.map event after) |> Async.RunSynchronously
    let (EntryId id) = entryId
    id

// ============================================
// Betrag einer nicht verknüpften Buchung in den Lesern des Kassenbuchs (ledger-w3r9d, ADR 0112 Punkt 4)
// ============================================

/// Eine Seite nur dieses Kontos.
let private pageQueryOn (account: LedgerAccountId) : LedgerEntryPageQuery =
    let (LedgerAccountId id) = account
    {
        AccountId = Some id
        Scope = EveryAccount
        Page = 0
        PageSize = 100
        LocallyRemoved = 0
        IncludeDeleted = false
        OnlyNeedsReview = false
        OnlyAskLena = false
        WithoutCategory = false
        CategoryIds = []
        DateFrom = None
        DateTo = None
        Search = None
        AmountMin = None
        AmountMax = None
        AmountDirection = AllDirections
        Sort = LedgerSort.defaultSort
    }

[<Tests>]
let unlinkedReaderTests =
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Nicht verknüpfte Buchung: die Leser des Kassenbuchs" [
        // Je Leser dieselbe nicht verknüpfte, zu prüfende Barbuchung. „Wartet auf YNAB“ gibt es seit ledger-cmd1j nicht mehr.
        let readers : (string * (LedgerAccount -> Guid -> LedgerEntryView option)) list =
            [ "getLedgerEntriesPage",
              fun account id ->
                  (getLedgerEntriesPage (pageQueryOn account.Id) |> Async.RunSynchronously).Entries
                  |> List.tryFind (fun e -> e.Id = id)
              "getLedgerEntry", fun _ id -> getLedgerEntry id |> Async.RunSynchronously
              "getReviewQueue",
              fun _ id -> getReviewQueue () |> Async.RunSynchronously |> List.tryFind (fun e -> e.Id = id) ]
        for name, read in readers ->
            testCase $"{name}: der Betrag einer nicht verknüpften Buchung ist frei" <| fun () ->
                initialize ()
                let account = mirroredAccount ()
                let unlinked = seedCashEntry account []
                Expect.isNone (read account unlinked |> Option.get).AmountLockReason "Betrag frei"
    ]
