module RemotingEndpointNegativeTests

// Negativfall je Remoting-Endpoint (infrastructure-am805, Audit D: 13 von 75 Endpoints
// ohne Test).
//
// Die Tabelle `rows` enthält je Endpoint aus `Shared.Api` eine Zeile mit einem kleinen
// Negativfall: ungültige Eingabe, unbekannte Id oder fehlende Einrichtung (kein Token,
// keine Zugangsdaten). Erwartet wird eine Fehlerantwort oder ein leeres Ergebnis, kein
// Absturz. Der Abgleich gegen die Reflection (`RemotingPipelineTests.remotingInterfaces`)
// macht den Test rot, sobald ein Endpoint ohne Zeile dazukommt oder eine Zeile auf einen
// entfernten Endpoint zeigt.
//
// Die Fälle rufen die Server-Werte aus `Server.Api` direkt auf (der .NET-Proxy von
// Fable.Remoting ist hier nicht nutzbar); die Pipeline selbst prüft
// `RemotingPipelineTests`. Datenbank: In-Memory. Kein Fall darf YNAB oder Comdirect
// erreichen: jeder Lauf prüft vorab, dass weder YNAB-Token noch Comdirect-Zugangsdaten
// in der Datenbank stehen, und alle Fälle enden vor einem Netzaufruf.
//
// Schwache Zeilen: Endpoints ohne Argument (reine Lesesichten) haben keinen echten
// Negativfall. Ihre Zeile prüft den Leerzustand ohne Einrichtung. `setDefaultBudget`,
// `setDefaultAccount` und `setQuickAddAccount` prüfen ihre Eingabe nicht; die Zeilen
// halten das heutige Verhalten fest (wird angenommen, kein Absturz) und stellen den
// vorherigen Wert wieder her.

open System
open Expecto
open Shared.Domain
open Shared.Budgeting
open Shared.Api
open Server.Api

do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

type private Row = { Endpoint: string; Case: string; Run: unit -> unit }

let private run (a: Async<'T>) = Async.RunSynchronously a

let private expectError (label: string) (result: Result<'T, 'E>) =
    match result with
    | Error _ -> ()
    | Ok value -> failtestf "%s: Fehler erwartet, bekam Ok %A" label value

/// Sammelbefehle überspringen unbekannte Buchungen: Ergebnis ohne geänderte Buchung.
let private expectNothingChanged (result: Result<'C list, string>) =
    match result with
    | Ok changed -> Expect.isEmpty changed "keine Buchung geändert"
    | Error _ -> ()

let private setup () =
    Persistence.initializeDatabase ()
    EventStore.initializeSchema ()
    Ledger.Persistence.initializeLedgerSchema ()
    Budgeting.Persistence.initializeBudgetingSchema ()
    // Schutz gegen Netzaufrufe: mit Token oder Zugangsdaten würden einige Fälle YNAB
    // oder Comdirect erreichen.
    for key in [ "ynab_token"; "comdirect_client_id"; "comdirect_password" ] do
        let value = Persistence.Settings.getSetting key |> run
        if value.IsSome then
            failtestf "In der Test-Datenbank steht '%s'; die Negativfälle laufen nur ohne Zugangsdaten" key

/// Eine gewöhnliche, nicht wartende Buchung im Kassenbuch (ledger-r7h2w). Liefert ihre Id.
let private plainLedgerEntry () : Guid =
    let entryId = Ledger.Events.newEntryId ()
    let (Ledger.Events.EntryId id) = entryId
    Ledger.Persistence.appendAndApply [
        { EntryId = entryId
          OccurredAt = DateTime(2026, 11, 12, 9, 0, 0, DateTimeKind.Utc)
          Actor = Ledger.Events.QuickAdd
          Body =
            Ledger.Events.CashExpenseAdded {
                AccountId = Shared.Domain.LedgerAccountId (Guid.NewGuid())
                Date = DateTime(2026, 11, 12)
                Amount = { Amount = -1m; Currency = "EUR" }
                Payee = Some "am805-r7h2w"
                Memo = None
                Category = None
                Cleared = Ledger.Events.Uncleared
                Approved = false
                ImportId = None } }
    ]
    |> run
    id

/// Eine Buchung über 1 € auf einem eigenen Konto außerhalb des Budgets (ledger-hhgab): Konto-Id und Buchungs-Id.
let private entryOutsideBudget () : Guid * Guid =
    let accountId = Guid.NewGuid()
    Ledger.Persistence.saveMirroredAccount
        { Id = LedgerAccountId accountId; Name = $"Vermögen {accountId}"; Kind = Ledger.Domain.BankAccount
          BudgetAxis = Ledger.Domain.OutsideBudget; Link = Ledger.Domain.BbOwned; Closed = false } None None
    |> run
    let entryId = Ledger.Events.newEntryId ()
    let (Ledger.Events.EntryId id) = entryId
    Ledger.Persistence.appendAndApply [
        { EntryId = entryId
          OccurredAt = DateTime(2026, 12, 21, 9, 0, 0, DateTimeKind.Utc)
          Actor = romanInBb
          Body =
            Ledger.Events.CashExpenseAdded {
                AccountId = LedgerAccountId accountId; Date = DateTime(2026, 12, 21); Amount = { Amount = -1m; Currency = "EUR" }
                Payee = Some "hhgab"; Memo = None; Category = None; Cleared = Ledger.Events.Uncleared; Approved = false
                ImportId = None } }
    ]
    |> run
    accountId, id

let private outsideBudgetSentence = "Ein Konto außerhalb des Budgets hat keine Kategorien."

let private categoryLine (amount: decimal) : TransactionSplit =
    { Target = ToCategory (YnabCategoryId (Guid.NewGuid()), "erfunden"); Amount = { Amount = amount; Currency = "EUR" }; Memo = None }

/// Setzt eine Einstellung nach dem Fall auf den vorherigen Wert zurück.
let private restoringSetting (key: string) (body: unit -> unit) =
    let previous = Persistence.Settings.getSetting key |> run
    try
        body ()
    finally
        match previous with
        | Some value -> Persistence.Settings.setSetting key value false |> run
        | None -> Persistence.Settings.deleteSetting key |> run

let private unknownSession () = SyncSessionId (Guid.NewGuid())

let private emptyPageQuery (accountId: Guid) : LedgerEntryPageQuery =
    { AccountId = Some accountId
      Scope = EveryAccount
      Page = 0
      PageSize = 50
      LocallyRemoved = 0
      IncludeDeleted = false
      OnlyNeedsReview = false
      QuestionFor = None
      WithoutCategory = false
      CategoryIds = []
      DateFrom = None
      DateTo = None
      Search = None
      AmountMin = None
      AmountMax = None
      AmountDirection = AllDirections
      Sort = LedgerSort.defaultSort }

let private emptyMove : Shared.Budgeting.MoveRequest =
    { Source = Shared.Budgeting.ToBeBudgetedSide
      Target = Shared.Budgeting.ToBeBudgetedSide
      Amount = { Amount = 0m; Currency = "EUR" }
      CommandId = None }

let private emptyPreview : Shared.Budgeting.TargetPreview =
    { Month = "kein-monat"
      Lines = []
      Skipped = []
      Total = { Amount = 0m; Currency = "EUR" }
      ToBeBudgeted = { Amount = 0m; Currency = "EUR" }
      ToBeBudgetedAfter = { Amount = 0m; Currency = "EUR" }
      CommandId = None }

let private reviewState = { IsApproved = true; ClearedState = ReviewCleared }

let private ledgerApi = ledgerApi asRoman

let private budget = budgetApi asRoman (TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin")

/// Die Budget-Seite mit fester Uhr und dem Monat der Befehle aus `loadMonth` statt aus der geteilten Datenbank.
let private budgetWith (loadMonth: string -> Async<YnabResult<Shared.Budgeting.YnabMonth>>) (now: DateTime) =
    budgetApiWith
        asRoman
        (fun _ -> Server.Budgeting.CommandHandlers.OnlyInBb loadMonth)
        (fun () -> now)
        (TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin")

/// Ein leerer Monat ohne Kategorien als Monat der Befehle.
let private emptyMonth (month: string) : Async<YnabResult<Shared.Budgeting.YnabMonth>> =
    async { return Ok ({ Month = month; ToBeBudgeted = { Amount = 0m; Currency = "EUR" }; Categories = [] } : Shared.Budgeting.YnabMonth) }

/// Die Budget-Seite mit fester Uhr (5.11.2026) und leerem Monat der Befehle.
let private budgetFixed = budgetWith emptyMonth (DateTime(2026, 11, 5, 9, 0, 0, DateTimeKind.Utc))

/// Die Seite Kategorien der laufenden App (budgeting-sn2sn: mit Berliner Monat).
let private liveCategoryApi = categoryApi asRoman (TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin")
let private settings = settingsApi

/// Das Kassenbuch der Seite Kategorien ohne Aktivität (Verfügbar beim Deaktivieren, budgeting-w6s2a).
let private emptyLedgerActivity : Server.Budgeting.CommandHandlers.LedgerActivityPort =
    { LoadMonthlyActivity = (fun _ _ -> async { return Map.empty }); LoadFirstEntryDate = (fun () -> async { return None }) }

/// Die Seite Kategorien auf `connect`. Sie schreibt nur in BB (budgeting-w6s2a, budgeting-tehy1).
let private unconfiguredCategoryApiOn (connect: unit -> Microsoft.Data.Sqlite.SqliteConnection) =
    categoryApiWith
        asRoman
        connect
        emptyLedgerActivity
        Guid.NewGuid
        (fun () -> DateTime.UtcNow)
        (TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin")

let private rows : Row list = [
    // ---------------- SettingsApi ----------------
    { Endpoint = "SettingsApi.getSettings"; Case = "ohne Einrichtung kein Comdirect"
      Run = fun () ->
        let s = settings.getSettings () |> run
        Expect.isNone s.Comdirect "kein Comdirect" }
    { Endpoint = "SettingsApi.saveComdirectCredentials"; Case = "leere Zugangsdaten werden abgelehnt"
      Run = fun () ->
        settings.saveComdirectCredentials { ClientId = ""; ClientSecret = ""; Username = ""; Password = ""; AccountId = None }
        |> run |> expectError "Zugangsdaten" }
    // banking-import-t4raw: dazu das Intervall des automatischen Abrufs, beide Fehler gesammelt und konkret.
    { Endpoint = "SettingsApi.saveSyncSettings"; Case = "negative Tageszahl und ungültiges Intervall werden mit konkreter Meldung abgelehnt"
      Run = fun () ->
        match settings.saveSyncSettings { DaysToFetch = -1; AutoFetchEnabled = true; AutoFetchIntervalMinutes = 59 } |> run with
        | Error (SettingsError.DatabaseError (_, message)) ->
            Expect.stringContains message "Abzurufende Tage müssen zwischen 1 und 90 liegen" "die Tage"
            Expect.stringContains message "Intervall muss zwischen 60 und 1440 Minuten liegen" "das Intervall"
        | other -> failtestf "Ablehnung erwartet: %A" other }
    { Endpoint = "SettingsApi.testComdirectConnection"; Case = "ohne Zugangsdaten Fehler"
      Run = fun () -> settings.testComdirectConnection () |> run |> expectError "Comdirect" }
    { Endpoint = "SettingsApi.confirmComdirectTan"; Case = "ohne laufende Anmeldung Fehler"
      Run = fun () -> settings.confirmComdirectTan () |> run |> expectError "TAN" }
    // banking-import-jjwms: ING. Ohne FINTS_SIDECAR_URL im Testlauf erreicht kein Fall den FinTS-Dienst.
    { Endpoint = "SettingsApi.saveIngCredentials"; Case = "leere Kennung und zu kurze PIN werden zusammen abgelehnt"
      Run = fun () ->
        match settings.saveIngCredentials { UserId = ""; Pin = "1234" } |> run with
        | Error (SettingsError.IngSettingsInvalid errors) ->
            Expect.contains errors "Das Passwort hat mindestens 5 Zeichen." "PIN"
        | other -> failtestf "Ablehnung erwartet: %A" other }
    { Endpoint = "SettingsApi.testIngConnection"; Case = "ohne FinTS-Dienst Fehler ohne Netzaufruf"
      Run = fun () ->
        Expect.equal
            (settings.testIngConnection () |> run)
            (Error (SettingsError.IngConnectionFailed "ING-Abruf auf diesem Server nicht eingerichtet."))
            "nicht eingerichtet" }
    // banking-import-h6qw5: Depots in derselben Eingabe. Ohne Verbindungstest kennt der Server kein Depot; die Ablehnungen
    // von Konten und Depots kommen gesammelt.
    { Endpoint = "SettingsApi.saveIngImportAccounts"; Case = "Konten und Depots ohne Verbindungstest werden zusammen abgelehnt (unbekannter Schlüssel, Höchstzahl)"
      Run = fun () ->
        let depots = [ for key in [ "0001"; "0002"; "0003"; "0004" ] -> { ChoiceKey = key; ChoiceName = "" } ]
        let accounts = [ { Iban = "DE02120300000000202051"; YnabAccountId = "kein-konto"; StartDate = None } ]
        match settings.saveIngImportAccounts { ImportAccounts = accounts; ImportDepots = depots } |> run with
        | Error (SettingsError.IngSettingsInvalid errors) ->
            Expect.contains errors "Konto 1: der Stichtag fehlt." "Stichtag"
            Expect.contains errors "Höchstens 3 Depots, gewählt sind 4." "Höchstzahl"
            Expect.contains errors "Depot …0001: das Depot steht nicht in der Kontenliste der ING. Erst „Verbindung testen“, dann wählen." "unbekannt"
        | other -> failtestf "Ablehnung erwartet: %A" other }
    // banking-import-khyrs: Consors. Ohne FINTS_SIDECAR_URL im Testlauf erreicht kein Fall den FinTS-Dienst.
    { Endpoint = "SettingsApi.saveConsorsCredentials"; Case = "eine Kennung mit Buchstaben und eine zu kurze PIN werden zusammen abgelehnt"
      Run = fun () ->
        Expect.equal
            (settings.saveConsorsCredentials { UserId = "12345abc"; Pin = "1234" } |> run)
            (Error (SettingsError.ConsorsSettingsInvalid [ consorsUserIdInvalidText; "Das Passwort hat mindestens 5 Zeichen." ]))
            "beide Gründe, ohne die Eingabe" }
    { Endpoint = "SettingsApi.testConsorsConnection"; Case = "ohne FinTS-Dienst Fehler ohne Netzaufruf"
      Run = fun () ->
        Expect.equal
            (settings.testConsorsConnection () |> run)
            (Error (SettingsError.ConsorsConnectionFailed "Consors-Abruf auf diesem Server nicht eingerichtet."))
            "nicht eingerichtet" }
    { Endpoint = "SettingsApi.connectConsorsWithTan"; Case = "eine Eingabe, die keine TAN sein kann, wird mit eigenem Satz abgelehnt"
      Run = fun () ->
        Expect.equal
            (settings.connectConsorsWithTan "12a" |> run)
            (Error (SettingsError.ConsorsSettingsInvalid [ "Die TAN besteht aus 4 bis 9 Ziffern." ]))
            "keine TAN" }
    { Endpoint = "SettingsApi.saveConsorsDepot"; Case = "ein Depot, das die Bank nicht genannt hat, wird abgelehnt"
      Run = fun () ->
        Expect.equal
            (settings.saveConsorsDepot (Some { ChoiceKey = "0001"; ChoiceName = "Depot" }) |> run)
            (Error (SettingsError.ConsorsSettingsInvalid [ "Depot …0001: das Depot steht nicht in der Kontenliste der Consorsbank. Erst „Verbindung testen“, dann wählen." ]))
            "unbekannt" }

    // ---------------- BookingSettingsApi (ynab-sync-km6rx) ----------------
    // budgeting-h5n8x: der Picker liest BBs Kategorienliste ohne Token. Ohne Einrichtung kommt kein Fehler, eine nicht
    // lesbare Liste kommt als deutscher Satz ohne Text der Ausnahme.
    { Endpoint = "BookingSettingsApi.getCategories"; Case = "ohne Einrichtung kein Absturz, nicht lesbare Liste als deutscher Satz"
      Run = fun () ->
          match bookingSettingsApi.getCategories () |> run with
          | Ok _ -> ()
          | Error e -> failtestf "ohne Einrichtung Optionen aus der Liste erwartet: %A" e
          let broken () : Microsoft.Data.Sqlite.SqliteConnection = failwith "Text der Ausnahme"
          Expect.equal
              (categoryPickerWith broken Server.Api.liveLedgerInputPort Server.Budgeting.CommandHandlers.liveLedgerActivityPort DateTime.UtcNow (TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin") |> run)
              (Error (YnabError.LocalReadFailed "Kategorienliste nicht lesbar."))
              "deutscher Satz" }
    { Endpoint = "BookingSettingsApi.setDefaultAccount"; Case = "schwach: unbekannte Konto-Id wird ohne Prüfung gespeichert"
      Run = fun () ->
        restoringSetting "ynab_default_account_id" (fun () ->
            let result = bookingSettingsApi.setDefaultAccount (YnabAccountId (Guid.NewGuid())) |> run
            Expect.isOk result "angenommen") }
    { Endpoint = "BookingSettingsApi.setQuickAddAccount"; Case = "schwach: unbekannte Konto-Id wird ohne Prüfung gespeichert"
      Run = fun () ->
        restoringSetting "ynab_quickadd_account_id" (fun () ->
            let result = bookingSettingsApi.setQuickAddAccount (YnabAccountId (Guid.NewGuid())) |> run
            Expect.isOk result "angenommen") }

    // ---------------- RulesApi ----------------
    { Endpoint = "RulesApi.getAllRules"; Case = "Leerzustand ohne Absturz"
      Run = fun () -> rulesApi.getAllRules () |> run |> ignore }
    { Endpoint = "RulesApi.createRule"; Case = "leerer Name und leeres Muster werden abgelehnt"
      Run = fun () ->
        rulesApi.createRule
            { Name = ""; Pattern = ""; PatternType = Contains; TargetField = Payee
              CategoryId = YnabCategoryId (Guid.NewGuid()); PayeeOverride = None; Amount = None; Enabled = true; Precedence = [] }
        |> run |> expectError "Regel anlegen" }
    { Endpoint = "RulesApi.updateRule"; Case = "unbekannte Id wird abgelehnt"
      Run = fun () ->
        rulesApi.updateRule
            { Id = RuleId (Guid.NewGuid()); Name = Some "x"; Pattern = None; PatternType = None; TargetField = None
              CategoryId = None; PayeeOverride = PayeeOverrideChange.Keep; Amount = RuleAmountChange.Keep; Enabled = None; Precedence = [] }
        |> run |> expectError "Regel ändern" }
    { Endpoint = "RulesApi.deleteRule"; Case = "unbekannte Id ohne Absturz"
      Run = fun () -> rulesApi.deleteRule (RuleId (Guid.NewGuid())) |> run |> ignore }
    { Endpoint = "RulesApi.restoreRule"; Case = "leerer Name, leeres Muster und Betrag 0 werden abgelehnt"
      Run = fun () ->
        rulesApi.restoreRule
            { Rule =
                { Id = RuleId (Guid.NewGuid()); Name = ""; Pattern = ""; PatternType = Contains; TargetField = Payee
                  CategoryId = YnabCategoryId (Guid.NewGuid()); CategoryName = "Kategorie"; PayeeOverride = None
                  Amount = Some { Amount = 0m; Currency = "EUR" }; Enabled = true; CreatedAt = DateTime.UtcNow
                  UpdatedAt = DateTime.UtcNow } }
        |> run |> expectError "Regel wiederherstellen" }
    { Endpoint = "RulesApi.testRule"; Case = "ungültiger Regex wird abgelehnt"
      Run = fun () -> rulesApi.testRule ("(", Regex, Payee, "(irgendwas") |> run |> expectError "Muster" }
    { Endpoint = "RulesApi.testRuleOnEntry"; Case = "ungültiger Regex und ein Betrag 0 der Regel werden abgelehnt, auch ohne Payee und Memo"
      Run = fun () ->
        let check : RulePatternCheck =
            { Pattern = "("; PatternType = Regex; TargetField = Combined; RuleAmount = None
              Entry = { Payee = null; Memo = null; Amount = { Amount = -1m; Currency = "EUR" } } }
        rulesApi.testRuleOnEntry check |> run |> expectError "Muster"
        rulesApi.testRuleOnEntry { check with Pattern = "x"; RuleAmount = Some { Amount = 0m; Currency = "EUR" } }
        |> run |> expectError "Betrag" }
    { Endpoint = "RulesApi.ruleVerdictFor"; Case = "ohne Payee und Memo, unbekannte Kategorie: neue Regel, ohne Absturz"
      Run = fun () ->
        let entry : RuleSubject = { Payee = null; Memo = null; Amount = { Amount = -1m; Currency = "EUR" } }
        Expect.equal (rulesApi.ruleVerdictFor (entry, YnabCategoryId (Guid.NewGuid())) |> run) RuleVerdict.OfferNewRule "Urteil" }
    { Endpoint = "RulesApi.getRuleHits"; Case = "Leerzustand ohne Absturz"
      Run = fun () -> rulesApi.getRuleHits () |> run |> ignore }
    { Endpoint = "RulesApi.getRulePrecedences"; Case = "Leerzustand ohne Absturz"
      Run = fun () -> rulesApi.getRulePrecedences () |> run |> ignore }
    { Endpoint = "RulesApi.setRulePrecedence"; Case = "unbekannte Regeln und eine leere Liste werden abgelehnt"
      Run = fun () ->
        rulesApi.setRulePrecedence (RuleId (Guid.NewGuid()), [ RuleId (Guid.NewGuid()) ]) |> run |> expectError "unbekannt"
        rulesApi.setRulePrecedence (RuleId (Guid.NewGuid()), []) |> run |> expectError "leer" }
    { Endpoint = "RulesApi.undoRulePrecedence"; Case = "ein früherer Vorrang fremder Regeln wird abgelehnt"
      Run = fun () ->
        rulesApi.undoRulePrecedence
            { Winner = RuleId (Guid.NewGuid()); Losers = [ RuleId (Guid.NewGuid()) ]
              Previous = [ { Winner = RuleId (Guid.NewGuid()); Loser = RuleId (Guid.NewGuid()) } ] }
        |> run |> expectError "fremd" }
    { Endpoint = "RulesApi.getRuleConflicts"; Case = "Leerzustand ohne Absturz"
      Run = fun () -> rulesApi.getRuleConflicts () |> run |> ignore }

    // ---------------- SyncApi ----------------
    { Endpoint = "SyncApi.startSync"; Case = "ohne Comdirect-Zugangsdaten Fehler"
      // Eigene leere Sitzung: Expecto läuft parallel, und eine Sitzung aus einer anderen Liste darf das
      // Ergebnis nicht stellen. Ohne Zugangsdaten bucht der Abruf nichts (banking-import-d0fey).
      Run = fun () ->
          let noSession = { liveImportPorts.Sessions with Current = fun () -> None }
          Server.BankImport.startSyncWith { liveImportPorts with Sessions = noSession } |> run |> expectError "Start" }
    { Endpoint = "SyncApi.getCurrentSession"; Case = "schwach: Abfrage ohne Absturz"
      Run = fun () -> syncApi.getCurrentSession () |> run |> ignore }
    { Endpoint = "SyncApi.cancelSync"; Case = "unbekannte Sitzung: Fehler"
      Run = fun () -> syncApi.cancelSync (unknownSession ()) |> run |> expectError "Abbruch" }
    { Endpoint = "SyncApi.getBankConnectionStatus"; Case = "ohne Verbindung getrennt"
      Run = fun () -> Expect.equal (syncApi.getBankConnectionStatus () |> run) BankDisconnected "kein Bankzugriff, kein Fehler" }
    // Über den Ablauf statt das Feld: das Feld beendet die laufende Sitzung des Prozesses, und die
    // gehört parallel laufenden Tests. Sein Anschluss steht im Strukturwächter.
    { Endpoint = "SyncApi.disconnectBank"; Case = "Löschen scheitert: Fehler"
      Run = fun () ->
        let ports =
            { liveImportPorts with
                Gate = new System.Threading.SemaphoreSlim(1, 1)
                Sessions = { liveImportPorts.Sessions with Current = fun () -> None } }
        Server.BankImport.disconnectBankWith ports (fun () -> async { failwith "Speicher nicht erreichbar" })
        |> run |> expectError "Trennen" }
    { Endpoint = "SyncApi.confirmTan"; Case = "unbekannte Sitzung: Fehler"
      Run = fun () -> syncApi.confirmTan (unknownSession ()) |> run |> expectError "TAN" }
    // banking-import-w70sb: `count` ging ungeprüft an `LIMIT`, -1 las die ganze Historie. Zwei Sitzungen vorab, sonst
    // bliebe der Fall mit dem alten `LIMIT -1` grün, solange die geteilte DB höchstens eine Sitzung hält. Ihr Beginn
    // liegt im Jahr 2000, damit sie für keinen Beginn des jüngsten Abrufs zählen.
    { Endpoint = "SyncApi.getSyncHistory"; Case = "negative Anzahl liest höchstens einen Eintrag"
      Run = fun () ->
        for day in [ 1; 2 ] do
            Persistence.SyncSessions.createSession
                { Id = SyncSessionId (Guid.NewGuid())
                  StartedAt = DateTime(2000, 1, day, 8, 0, 0, DateTimeKind.Utc)
                  CompletedAt = Some (DateTime(2000, 1, day, 8, 1, 0, DateTimeKind.Utc))
                  Status = Completed
                  Trigger = Manual
                  Counts = emptyFetchCounts
                  Banks = [] }
            |> run
        Expect.isLessThanOrEqual (syncApi.getSyncHistory -1 |> run |> List.length) 1 "höchstens einer" }

    // ---------------- LedgerApi ----------------
    { Endpoint = "LedgerApi.getLedgerAccounts"; Case = "schwach: Abfrage ohne Absturz"
      Run = fun () -> ledgerApi.getLedgerAccounts () |> run |> ignore }
    { Endpoint = "LedgerApi.getLedgerEntriesPage"; Case = "unbekanntes Konto: leere Seite"
      Run = fun () ->
        let page = ledgerApi.getLedgerEntriesPage (emptyPageQuery (Guid.NewGuid())) |> run
        Expect.isEmpty page.Entries "keine Buchungen" }
    { Endpoint = "LedgerApi.getLedgerPayeeSuggestions"; Case = "unbekanntes Konto: keine Vorschläge"
      Run = fun () ->
        let q = emptyPageQuery (Guid.NewGuid())
        let suggestions =
            ledgerApi.getLedgerPayeeSuggestions
                { AccountId = q.AccountId; Scope = EveryAccount; IncludeDeleted = false; OnlyNeedsReview = false; QuestionFor = None
                  WithoutCategory = false; CategoryIds = []; DateFrom = None; DateTo = None; Search = None
                  AmountMin = None; AmountMax = None; AmountDirection = AllDirections }
            |> run
        Expect.isEmpty suggestions "keine Vorschläge" }
    { Endpoint = "LedgerApi.getLedgerAccountBalances"; Case = "schwach: Abfrage ohne Absturz"
      Run = fun () -> ledgerApi.getLedgerAccountBalances () |> run |> ignore }
    { Endpoint = "LedgerApi.getBankComparison"; Case = "schwach: Abfrage ohne Absturz"
      Run = fun () -> ledgerApi.getBankComparison () |> run |> ignore }
    // ledger-be7st: Depot-Ansicht und „Papier einordnen“.
    { Endpoint = "LedgerApi.getWealth"; Case = "ungültiger Zeitraum und Zukunft: Fehler mit Grund; gültiger: keine Ausnahme"
      Run = fun () ->
        ledgerApi.getWealth { FirstMonth = "2026-03-01"; LastMonth = "2026-02-01" } |> run |> expectError "von nach bis"
        ledgerApi.getWealth { FirstMonth = "2026-01-01"; LastMonth = "2999-01-01" } |> run |> expectError "Zukunft"
        ledgerApi.getWealth { FirstMonth = "2026-01-01"; LastMonth = "2026-02-01" } |> run |> ignore }
    { Endpoint = "LedgerApi.getDepotAccountView"; Case = "unbekanntes Konto: Fehler"
      Run = fun () -> ledgerApi.getDepotAccountView (Guid.NewGuid()) |> run |> expectError "Konto" }
    { Endpoint = "LedgerApi.classifySecurity"; Case = "ungültige ISIN, unbekanntes Depot: Fehler"
      Run = fun () ->
        ledgerApi.classifySecurity { DepotId = Guid.NewGuid(); Isin = "keine"; Choice = ClassifyAsWealth } |> run |> expectError "ISIN"
        ledgerApi.classifySecurity { DepotId = Guid.NewGuid(); Isin = "XX0000000010"; Choice = ClassifyAsWealth } |> run |> expectError "Depot" }
    { Endpoint = "LedgerApi.getLedgerMonthFlow"; Case = "ungültiger Monat und unbekanntes Konto: Fehler"
      Run = fun () ->
        ledgerApi.getLedgerMonthFlow { AccountId = None; Scope = EveryAccount; Month = "2061-07-15" } |> run |> expectError "Monat"
        ledgerApi.getLedgerMonthFlow { AccountId = Some (Guid.NewGuid()); Scope = EveryAccount; Month = "2061-07-01" } |> run |> expectError "Konto" }
    { Endpoint = "LedgerApi.getEntryHistory"; Case = "unbekannte Buchung: leere Historie"
      Run = fun () -> Expect.isEmpty (ledgerApi.getEntryHistory (Guid.NewGuid()) |> run) "keine Historie" }
    { Endpoint = "LedgerApi.setReviewMark"; Case = "unbekannte Buchung: Fehler"
      Run = fun () -> ledgerApi.setReviewMark (Guid.NewGuid()) Reviewed |> run |> expectError "Prüfvermerk" }
    { Endpoint = "LedgerApi.restoreReviewMark"; Case = "unbekannte Buchung: Fehler"
      Run = fun () -> ledgerApi.restoreReviewMark (Guid.NewGuid()) reviewState |> run |> expectError "Prüfvermerk zurück" }
    // ledger-hhgab: auf einem Konto außerhalb des Budgets gibt es keine Kategorie, auf keinem Weg.
    { Endpoint = "LedgerApi.setEntryCategory"; Case = "unbekannte Buchung und Kategorie auf einem Konto außerhalb des Budgets: Fehler"
      Run = fun () ->
        ledgerApi.setEntryCategory (Guid.NewGuid()) None |> run |> expectError "Kategorie"
        let _, id = entryOutsideBudget ()
        let result = ledgerApi.setEntryCategory id (Some (YnabCategoryId (Guid.NewGuid()))) |> run
        Expect.equal (Result.map ignore result) (Error outsideBudgetSentence) "außerhalb des Budgets" }
    { Endpoint = "LedgerApi.setEntryTransfer"; Case = "leeres Zielkonto: Fehler"
      Run = fun () -> ledgerApi.setEntryTransfer (Guid.NewGuid()) (LedgerAccountId Guid.Empty) |> run |> expectError "Zielkonto" }
    { Endpoint = "LedgerApi.setEntrySplits"; Case = "unbekannte Buchung und Kategorie-Zeilen auf einem Konto außerhalb des Budgets: Fehler"
      Run = fun () ->
        ledgerApi.setEntrySplits (Guid.NewGuid()) [] |> run |> expectError "Aufteilung"
        let _, id = entryOutsideBudget ()
        let result = ledgerApi.setEntrySplits id [ categoryLine -0.4m; categoryLine -0.6m ] |> run
        Expect.equal (Result.map ignore result) (Error outsideBudgetSentence) "außerhalb des Budgets" }
    // ledger-a7k4t: die Kontenwahl liest `ledger_accounts`, ohne YNAB; ohne Token gibt es keinen Fehler mehr.
    { Endpoint = "LedgerApi.getBudgetAccounts"; Case = "ohne Einrichtung: die offenen Konten aus dem Kassenbuch, kein Fehler"
      Run = fun () -> Expect.isOk (ledgerApi.getBudgetAccounts () |> run) "Konten aus dem Kassenbuch" }
    // ledger-pjqs6: die Sicht „Übertragsziele“ liest `ledger_accounts`, ohne YNAB; ohne Einrichtung kein Fehler. Der
    // Vertrag liefert die Liste ohne `Result`, deshalb gilt hier die Antwort ohne Ausnahme als `Ok`.
    { Endpoint = "LedgerApi.getTransferTargets"; Case = "ohne Einrichtung: eine Liste aus dem Kassenbuch, keine Ausnahme"
      Run = fun () ->
        let answer =
            match ledgerApi.getTransferTargets () |> Async.Catch |> run with
            | Choice1Of2 targets -> Ok targets
            | Choice2Of2 ex -> Error ex.Message
        Expect.isOk answer "Ziele aus dem Kassenbuch" }
    { Endpoint = "LedgerApi.getLedgerEntry"; Case = "unbekannte Buchung: None"
      Run = fun () -> Expect.isNone (ledgerApi.getLedgerEntry (Guid.NewGuid()) |> run) "keine Buchung" }
    { Endpoint = "LedgerApi.getReviewQueue"; Case = "ohne Einrichtung: liefert eine Liste ohne Fehler"
      Run = fun () -> ledgerApi.getReviewQueue () |> run |> ignore }
    { Endpoint = "LedgerApi.getOpenQuestionEntries"; Case = "ohne Einrichtung: liefert eine Liste ohne Fehler"
      Run = fun () -> ledgerApi.getOpenQuestionEntries () |> run |> ignore }
    { Endpoint = "LedgerApi.getCategoryMonthEntries"; Case = "ungültiger Monat: Fehler"
      Run = fun () ->
        ledgerApi.getCategoryMonthEntries { CategoryId = Guid.NewGuid(); Month = "kein-monat" }
        |> run
        |> expectError "Monat" }
    { Endpoint = "LedgerApi.addLedgerBooking"; Case = "Betrag 0 ohne Konto und Kategorie auf einem Konto außerhalb des Budgets: Fehler"
      Run = fun () ->
        ledgerApi.addLedgerBooking
            { EntryId = None; AccountId = Guid.Empty; Amount = 0m; IsOutflow = true; PayeeName = ""; Target = None
              Date = DateTime(2026, 1, 1); Memo = None }
        |> run |> expectError "Buchung erfassen"
        let accountId, _ = entryOutsideBudget ()
        let result =
            ledgerApi.addLedgerBooking
                { EntryId = None; AccountId = accountId; Amount = 1m; IsOutflow = true; PayeeName = "hhgab"
                  Target = Some (BookOnCategory (YnabCategoryId (Guid.NewGuid()))); Date = DateTime.Today; Memo = None }
            |> run
        Expect.equal (Result.map ignore result) (Error outsideBudgetSentence) "außerhalb des Budgets" }
    { Endpoint = "LedgerApi.discardCapturedBooking"; Case = "leere Buchungs-Id: Fehler"
      Run = fun () -> ledgerApi.discardCapturedBooking Guid.Empty |> run |> expectError "Rückgängig" }
    { Endpoint = "LedgerApi.deleteEntry"; Case = "leere Buchungs-Id: Fehler"
      Run = fun () -> ledgerApi.deleteEntry Guid.Empty |> run |> expectError "Buchung löschen" }
    { Endpoint = "LedgerApi.restoreDeletedEntry"; Case = "leere Buchungs-Id: Fehler"
      Run = fun () -> ledgerApi.restoreDeletedEntry Guid.Empty |> run |> expectError "Wiederherstellen" }
    // ledger-r7h2w: je Endpunkt eine unbekannte und eine nicht wartende (bzw. nicht verworfene) Buchung.
    { Endpoint = "LedgerApi.confirmEntryIsNew"; Case = "unbekannte und nicht wartende Buchung: Fehler ohne YNAB"
      Run = fun () ->
        ledgerApi.confirmEntryIsNew (Guid.NewGuid()) |> run |> expectError "Ist neu unbekannt"
        ledgerApi.confirmEntryIsNew (plainLedgerEntry ()) |> run |> expectError "Ist neu nicht wartend" }
    { Endpoint = "LedgerApi.discardDuplicateEntry"; Case = "unbekannte und nicht wartende Buchung: Fehler"
      Run = fun () ->
        ledgerApi.discardDuplicateEntry (Guid.NewGuid()) |> run |> expectError "Verwerfen unbekannt"
        ledgerApi.discardDuplicateEntry (plainLedgerEntry ()) |> run |> expectError "Verwerfen nicht wartend" }
    { Endpoint = "LedgerApi.restoreDiscardedDuplicate"; Case = "unbekannte und nicht verworfene Buchung: Fehler"
      Run = fun () ->
        ledgerApi.restoreDiscardedDuplicate (Guid.NewGuid()) |> run |> expectError "Rückgängig unbekannt"
        ledgerApi.restoreDiscardedDuplicate (plainLedgerEntry ()) |> run |> expectError "Rückgängig nicht verworfen" }
    // ledger-xbgv2: Rückgängig des Ersetzens an einer unbekannten und an einer Buchung, die nichts ersetzt hat.
    { Endpoint = "LedgerApi.revokeCounterpartTakeover"; Case = "unbekannte Buchung und Buchung ohne Ersetzen: Fehler"
      Run = fun () ->
        ledgerApi.revokeCounterpartTakeover (Guid.NewGuid()) |> run |> expectError "Rückgängig des Ersetzens unbekannt"
        ledgerApi.revokeCounterpartTakeover (plainLedgerEntry ()) |> run |> expectError "Rückgängig ohne Ersetzen" }
    // Die Grenze je Konto prüfen die reinen Tests und die Abfrage-Tests in LedgerBookingCaptureTests.fs;
    // hier hinge sie davon ab, was gerade in der geteilten Datenbank liegt.
    { Endpoint = "LedgerApi.getLedgerBookingDefaults"; Case = "ohne Einrichtung: heute ohne Uhrzeit"
      Run = fun () ->
        let defaults = ledgerApi.getLedgerBookingDefaults () |> run
        Expect.equal defaults.Today defaults.Today.Date "nur das Datum" }
    { Endpoint = "LedgerApi.getBookingCategoryForPayee"; Case = "leerer Payee: keine Kategorie"
      Run = fun () -> Expect.isNone (ledgerApi.getBookingCategoryForPayee "  " |> run) "keine Kategorie" }
    { Endpoint = "LedgerApi.getPayeeCategorySuggestions"; Case = "unbekannter Empfänger: keine Vorschläge"
      Run = fun () ->
        Expect.isEmpty (ledgerApi.getPayeeCategorySuggestions "unbekannter empfänger am805" None |> run) "keine Vorschläge" }
    { Endpoint = "LedgerApi.setReviewMarkBatch"; Case = "Auswahl nur aus unbekannten Buchungen ändert nichts"
      Run = fun () -> expectNothingChanged (ledgerApi.setReviewMarkBatch (BatchPicked [ Guid.NewGuid() ]) |> run |> Result.map (fun o -> o.Changed)) }
    { Endpoint = "LedgerApi.restoreReviewMarkBatch"; Case = "unbekannte Buchung ändert nichts"
      Run = fun () ->
        ledgerApi.restoreReviewMarkBatch [ { EntryId = Guid.NewGuid(); Previous = reviewState } ]
        |> run |> Result.map (fun o -> o.Changed) |> expectNothingChanged }
    { Endpoint = "LedgerApi.setEntryCategoryBatch"; Case = "Auswahl nur aus unbekannten Buchungen ändert nichts"
      Run = fun () -> expectNothingChanged (ledgerApi.setEntryCategoryBatch (BatchPicked [ Guid.NewGuid() ]) None |> run |> Result.map (fun o -> o.Changed)) }
    // ledger-p2hd0: sich selbst, ein unbekannter Nutzer und eine unbekannte Buchung.
    { Endpoint = "LedgerApi.askUser"; Case = "sich selbst, unbekannter Nutzer und unbekannte Buchung: Fehler"
      Run = fun () ->
        ledgerApi.askUser (Guid.NewGuid()) Server.Users.romanUserId |> run |> expectError "sich selbst"
        ledgerApi.askUser (Guid.NewGuid()) (UserId (Guid.NewGuid())) |> run |> expectError "unbekannter Nutzer"
        ledgerApi.askUser (Guid.NewGuid()) Server.Users.lenaUserId |> run |> expectError "unbekannte Buchung" }
    { Endpoint = "LedgerApi.resolveQuestion"; Case = "unbekannte Buchung: Fehler"
      Run = fun () -> ledgerApi.resolveQuestion (Guid.NewGuid()) (Guid.NewGuid()) |> run |> expectError "Erledigt" }
    { Endpoint = "LedgerApi.withdrawQuestion"; Case = "unbekannte Buchung: Fehler"
      Run = fun () -> ledgerApi.withdrawQuestion (Guid.NewGuid()) (Guid.NewGuid()) |> run |> expectError "Zurücknehmen" }
    { Endpoint = "LedgerApi.undoQuestion"; Case = "unbekannte Buchung: Fehler"
      Run = fun () ->
        ledgerApi.undoQuestion { EntryId = Guid.NewGuid(); ExpectedQuestionId = None; PreviousQuestionId = Some (Guid.NewGuid()) }
        |> run |> expectError "Rückgängig" }
    { Endpoint = "LedgerApi.setEntryMemo"; Case = "unbekannte Buchung: Fehler"
      Run = fun () -> ledgerApi.setEntryMemo (Guid.NewGuid()) "Notiz" |> run |> expectError "Memo" }
    // ledger-fxt09: Payee ändern. Leer scheitert an der API-Grenze, eine unbekannte Buchung im Befehl,
    // auch beim Entfernen (ledger-pkrwd, `None`).
    { Endpoint = "LedgerApi.setEntryPayee"; Case = "ungültige Eingabe (leer) und unbekannte Buchung: Fehler"
      Run = fun () ->
        ledgerApi.setEntryPayee (Guid.NewGuid()) (Some "   ") |> run |> expectError "Payee leer"
        ledgerApi.setEntryPayee (Guid.NewGuid()) (Some "Rewe") |> run |> expectError "Payee unbekannt"
        ledgerApi.setEntryPayee (Guid.NewGuid()) None |> run |> expectError "Payee entfernen unbekannt" }
    { Endpoint = "LedgerApi.setEntryAmount"; Case = "ungültige Eingabe (leer, unbekannte Richtung): Fehler"
      Run = fun () ->
        ledgerApi.setEntryAmount (Guid.NewGuid()) { Amount = None; Direction = "x" } |> run |> expectError "Betrag ungültig" }
    { Endpoint = "LedgerApi.setEntrySplitsWithAmount"; Case = "unbekannte Buchung und aufgeteilte auf einem Konto außerhalb des Budgets: Fehler"
      Run = fun () ->
        ledgerApi.setEntrySplitsWithAmount
            (Guid.NewGuid())
            { Amount = { Amount = Some 5m; Direction = AmountDirectionOutflow }; Lines = [] }
        |> run
        |> expectError "Betrag und Aufteilung"
        // Eine Aufteilung aus der Zeit vor der Regel, direkt als Ereignis.
        let _, id = entryOutsideBudget ()
        Ledger.Persistence.appendAndApply [
            { EntryId = Ledger.Events.EntryId id; OccurredAt = DateTime(2026, 12, 21, 10, 0, 0, DateTimeKind.Utc)
              Actor = romanInBb
              Body =
                Ledger.Events.EntryRecategorized {
                    OldCategory = None; NewCategory = None; OldSplits = []; NewSplits = [ categoryLine -0.4m; categoryLine -0.6m ]
                    OldPayee = None; NewPayee = None; SplitTransferCounterparts = None } } ]
        |> run
        let result =
            ledgerApi.setEntrySplitsWithAmount
                id
                { Amount = { Amount = Some 2m; Direction = AmountDirectionOutflow }; Lines = [ categoryLine -1m; categoryLine -1m ] }
            |> run
        Expect.equal (Result.map ignore result) (Error outsideBudgetSentence) "außerhalb des Budgets" }
    { Endpoint = "LedgerApi.askUserBatch"; Case = "sich selbst: Fehler; unbekannte Buchung ändert nichts"
      Run = fun () ->
        ledgerApi.askUserBatch (BatchPicked [ Guid.NewGuid() ]) Server.Users.romanUserId |> run |> expectError "sich selbst"
        ledgerApi.askUserBatch (BatchPicked [ Guid.NewGuid() ]) Server.Users.lenaUserId
        |> run |> Result.map (fun o -> o.Changed) |> expectNothingChanged }
    { Endpoint = "LedgerApi.withdrawQuestionBatch"; Case = "unbekannte Buchung ändert nichts"
      Run = fun () ->
        ledgerApi.withdrawQuestionBatch (BatchPicked [ Guid.NewGuid() ])
        |> run |> Result.map (fun o -> o.Changed) |> expectNothingChanged }
    { Endpoint = "LedgerApi.undoQuestionBatch"; Case = "unbekannte Buchung ändert nichts"
      Run = fun () ->
        ledgerApi.undoQuestionBatch [ { EntryId = Guid.NewGuid(); ExpectedQuestionId = None; PreviousQuestionId = Some (Guid.NewGuid()) } ]
        |> run |> Result.map (fun o -> o.Changed) |> expectNothingChanged }

    // ---------------- BudgetApi ----------------
    { Endpoint = "BudgetApi.getBudgetMonth"; Case = "ungültiger Monat: Fehler"
      Run = fun () -> budget.getBudgetMonth "kein-monat" |> run |> expectError "Monat" }
    { Endpoint = "BudgetApi.getBudgetFrame"; Case = "kein Fehler: Rahmen aus BBs Kategorienliste"
      Run = fun () ->
        // budgeting-mz7gg: Der Rahmen kommt aus BBs Datenbank.
        match budgetFixed.getBudgetFrame () |> run with
        | Ok frame -> Expect.contains frame.Months frame.CurrentMonth "laufender Monat im Fenster"
        | Error message -> failtest $"Rahmen erwartet: {message}" }
    { Endpoint = "BudgetApi.previewTargets"; Case = "vergangener Monat: abgelehnt mit Grund, auch ohne Einrichtung"
      Run = fun () ->
        match budget.previewTargets "2020-01-01" |> run with
        | Error message -> Expect.stringContains message "vergangenen Monaten" "Grund"
        | Ok _ -> failtest "Vorschau hätte abgelehnt werden müssen" }
    { Endpoint = "BudgetApi.applyTargets"; Case = "vergangener Monat: abgelehnt mit Grund, auch ohne Einrichtung"
      Run = fun () ->
        match budget.applyTargets "2020-01-01" emptyPreview |> run with
        | Error message -> Expect.stringContains message "vergangenen Monaten" "Grund"
        | Ok _ -> failtest "Anwenden hätte abgelehnt werden müssen" }
    { Endpoint = "BudgetApi.moveMoney"; Case = "negativer Betrag am Rand von decimal: Fehler statt Ausnahme"
      Run = fun () ->
          let negative = { emptyMove with Amount = { emptyMove.Amount with Amount = -Decimal.MaxValue } }
          budget.moveMoney "2026-11-01" negative |> run |> expectError "Verschieben" }
    { Endpoint = "BudgetApi.assignMoney"; Case = "leere Kategorie und Betrag am Rand von decimal: Fehler statt Ausnahme"
      Run = fun () ->
          let request : Shared.Budgeting.AssignRequest =
              { CategoryId = Guid.Empty; Assigned = { Amount = Decimal.MinValue; Currency = "EUR" }; CommandId = None }
          budget.assignMoney "2026-11-01" request |> run |> expectError "Zuweisen" }
    { Endpoint = "BudgetApi.assignMany"; Case = "ungültiger Monat, leere Liste, negativer Betrag am Rand von decimal und leere Befehls-Id: Fehler statt Ausnahme"
      Run = fun () ->
          let line : Shared.Budgeting.AssignManyLine = { CategoryId = Guid.NewGuid(); Amount = { Amount = 10m; Currency = "EUR" } }
          let request : Shared.Budgeting.AssignManyRequest =
              { Direction = Shared.Budgeting.ToToBeBudgeted; Lines = [ line ]; CommandId = None }
          budget.assignMany "kein-monat" request |> run |> expectError "ungültiger Monat"
          budget.assignMany "2026-11-01" { request with Lines = [] } |> run |> expectError "leere Liste"
          budget.assignMany "2026-11-01" { request with Lines = [ { line with Amount = { line.Amount with Amount = -Decimal.MaxValue } } ] }
          |> run
          |> expectError "negativer Betrag"
          budget.assignMany "2026-11-01" { request with CommandId = Some Guid.Empty } |> run |> expectError "leere Befehls-Id" }
    { Endpoint = "BudgetApi.setTargetPause"; Case = "ungültiger und vergangener Monat ohne Einrichtung, unbekannte Kategorie: Fehler statt Ausnahme"
      Run = fun () ->
          let request : Shared.Budgeting.TargetPauseRequest = { CategoryId = Guid.NewGuid(); Intent = Shared.Budgeting.PauseTarget; CommandId = None }
          budget.setTargetPause "kein-monat" request |> run |> expectError "ungültiger Monat"
          match budget.setTargetPause "2020-01-01" request |> run with
          | Error message -> Expect.stringContains message "vergangenen Monaten" "Grund"
          | Ok _ -> failtest "Pausieren hätte abgelehnt werden müssen"
          // Ein Monat ohne Kategorien: die Kategorie ist unbekannt.
          let configured = budgetWith emptyMonth (DateTime(2026, 11, 4, 9, 0, 0, DateTimeKind.Utc))
          configured.setTargetPause "2026-11-01" request |> run |> expectError "unbekannte Kategorie" }
    { Endpoint = "BudgetApi.changeCategoryTarget"; Case = "leere Kategorie, Betrag am Rand von decimal, vergangener und künftiger Monat, Anlegen im Vormonat, Anlegen ohne Rhythmus, leere Befehls-Id, Auffüllen bis bei TB, unbekannte Kategorie ohne Einrichtung: Fehler statt Ausnahme"
      Run = fun () ->
          let shown : Shared.Budgeting.Target =
              { Goal = { Amount = 50m; Currency = "EUR" }; Rhythm = Shared.Budgeting.Months 1; Kind = Shared.Budgeting.Need
                Date = None; NeedsWholeAmount = None; Day = None; CreatedIn = None }
          let request (goal: decimal) : Shared.Budgeting.TargetChangeRequest =
              { CategoryId = Guid.Empty
                Shown = Some shown
                Wanted = Some { NewGoal = { Amount = goal; Currency = "EUR" }; NewDate = None; NewRhythm = Shared.Budgeting.KeepRhythm; NewDay = None; NewNeedsWholeAmount = None }
                CommandId = None }
          // Der laufende Monat kommt aus einer festen Uhr, nicht aus DateTime.UtcNow (budgeting-r3wq8).
          let configured = budgetWith emptyMonth (DateTime(2026, 11, 4, 9, 0, 0, DateTimeKind.Utc))
          configured.changeCategoryTarget "2026-11-01" (request Decimal.MaxValue) |> run |> expectError "leere Kategorie, Rand von decimal"
          for month in [ "2026-10-01"; "2026-12-01" ] do
              match configured.changeCategoryTarget month { request 60m with CategoryId = Guid.NewGuid() } |> run with
              | Error message -> Expect.stringContains message Shared.Budgeting.TargetEditMonthText month
              | Ok _ -> failtest $"{month} hätte abgelehnt werden müssen"
          // budgeting-c2t9w: Anlegen im Vormonat nennt das Anlegen, nicht das Ändern.
          let createInPast =
              { request 60m with
                  CategoryId = Guid.NewGuid()
                  Shown = None
                  Wanted = Some { NewGoal = { Amount = 60m; Currency = "EUR" }; NewDate = None; NewRhythm = Shared.Budgeting.SetRhythm Shared.Budgeting.Monthly; NewDay = None; NewNeedsWholeAmount = None } }
          match configured.changeCategoryTarget "2026-10-01" createInPast |> run with
          | Error message -> Expect.stringContains message Shared.Budgeting.TargetCreateMonthText "Anlegen im Vormonat"
          | Ok _ -> failtest "Anlegen im Vormonat hätte abgelehnt werden müssen"
          // budgeting-g2ty9 (X8): Anlegen ohne Rhythmus lehnt schon die Grenze ab.
          let createWithout = { request 50m with CategoryId = Guid.NewGuid(); Shown = None }
          match configured.changeCategoryTarget "2026-11-01" createWithout |> run with
          | Error message -> Expect.stringContains message Shared.Budgeting.TargetRhythmMissingText "Anlegen ohne Rhythmus"
          | Ok _ -> failtest "Anlegen ohne Rhythmus hätte abgelehnt werden müssen"
          // budgeting-m4r3z: „Auffüllen bis“ an einem TB-Target lehnt schon die Grenze ab.
          let tb = { shown with Kind = Shared.Budgeting.TargetBalance }
          let setAsideAtTb =
              { request 60m with
                  CategoryId = Guid.NewGuid()
                  Shown = Some tb
                  Wanted = Some { NewGoal = { Amount = 60m; Currency = "EUR" }; NewDate = None; NewRhythm = Shared.Budgeting.KeepRhythm; NewDay = None; NewNeedsWholeAmount = Some false } }
          match configured.changeCategoryTarget "2026-11-01" setAsideAtTb |> run with
          | Error message -> Expect.stringContains message Shared.Budgeting.TargetSetAsideKindText "Auffüllen bis bei TB"
          | Ok _ -> failtest "Auffüllen bis bei TB hätte abgelehnt werden müssen"
          let valid = { request 60m with CategoryId = Guid.NewGuid() }
          { valid with CommandId = Some Guid.Empty } |> configured.changeCategoryTarget "2026-11-01" |> run |> expectError "leere Befehls-Id"
          // budgeting-eh8xe: Eine unbekannte Kategorie hat in BB kein Target, das gezeigte ist veraltet: die Antwort trägt
          // BBs Stand, kein Target.
          Expect.equal
              (configured.changeCategoryTarget "2026-11-01" valid |> run)
              (Ok (Shared.Budgeting.TargetChangedMeanwhile None))
              "unbekannte Kategorie" }
    { Endpoint = "BudgetApi.getRecentMoveCategories"; Case = "ohne Einrichtung eine Liste, keine Ausnahme"
      Run = fun () -> Expect.isOk (budget.getRecentMoveCategories () |> run) "liest nur die Datenbank" }
    { Endpoint = "BudgetApi.getCategoryHistory"; Case = "ungültiger Monat: Fehler, unbekannte Kategorie: leere Historie"
      Run = fun () ->
        budget.getCategoryHistory { CategoryId = Guid.NewGuid(); Month = "kein-monat" } |> run |> expectError "Historie"
        match budget.getCategoryHistory { CategoryId = Guid.NewGuid(); Month = "2026-10-01" } |> run with
        | Ok history ->
            Expect.isEmpty history.Entries "keine Bewegungen"
            Expect.isTrue (history.Spending |> List.forall (fun s -> s.Activity.Amount = 0m)) "keine Ausgaben"
        | Error message -> failtestf "leere Historie erwartet: %s" message }
    { Endpoint = "BudgetApi.getBudgetHistory"; Case = "ohne Einrichtung eine Liste, keine Ausnahme, kein YNAB"
      Run = fun () -> Expect.isOk (budget.getBudgetHistory () |> run) "liest nur die Datenbank" }
    { Endpoint = "BudgetApi.getTargetCheck"; Case = "ohne Anker und ohne Stand: Fehler statt Ausnahme"
      Run = fun () ->
          // budgeting-mz7gg: aus BBs Monat. Für November 1986 gibt es auf der geteilten Datenbank weder Anker noch
          // YNAB-Stand (kein Test schreibt dorthin), also nur den Satz dazu.
          let api = budgetWith emptyMonth (DateTime(1986, 11, 5, 9, 0, 0, DateTimeKind.Utc))
          Expect.equal (api.getTargetCheck () |> run) (Error Server.Budgeting.QueryHandlers.NoBbMonthText) "Satz zu fehlenden Zahlen" }
    // budgeting-t5ke3: der Zeitraum wird an der Grenze abgelehnt; ein gültiger endet ohne Ausnahme.
    { Endpoint = "BudgetApi.getIncomeExpenseReport"; Case = "ungültiger Zeitraum: Fehler mit Grund; gültiger: keine Ausnahme"
      Run = fun () ->
        let api = budgetFixed
        match api.getIncomeExpenseReport { FirstMonth = "2026-03-01"; LastMonth = "2026-02-01" } |> run with
        | Error message -> Expect.stringContains message "liegt nach dem letzten" "Grund"
        | Ok _ -> failtest "erster Monat nach dem letzten muss abgelehnt werden"
        api.getIncomeExpenseReport { FirstMonth = "2016-01-01"; LastMonth = "2026-11-01" } |> run |> expectError "mehr als 120 Monate"
        api.getIncomeExpenseReport { FirstMonth = "2026-01-15"; LastMonth = "2026-02-01" } |> run |> expectError "kein Monatserster"
        api.getIncomeExpenseReport { FirstMonth = "2026-01-01"; LastMonth = "2026-11-01" } |> run |> ignore }
    // budgeting-cjv3s: der Zeitraum wird an der Grenze abgelehnt; ein gültiger endet ohne Ausnahme.
    { Endpoint = "BudgetApi.getSpendingTrendReport"; Case = "ungültiger Zeitraum: Fehler mit Grund; gültiger: keine Ausnahme"
      Run = fun () ->
        let api = budgetFixed
        api.getSpendingTrendReport { FirstMonth = "2026-01-15"; LastMonth = "2026-02-01" } |> run |> expectError "kein Monatserster"
        api.getSpendingTrendReport { FirstMonth = "0001-01-01"; LastMonth = "0001-01-01" } |> run |> expectError "kein Vergleichszeitraum im Kalender"
        api.getSpendingTrendReport { FirstMonth = "2025-01-01"; LastMonth = "2025-12-01" } |> run |> ignore }
    { Endpoint = "BudgetApi.hideMonthStart"; Case = "ungültiger oder vergangener Monat: Fehler statt Ausnahme, nichts gespeichert"
      Run = fun () ->
        budget.hideMonthStart "kein-monat" |> run |> expectError "Ausblenden"
        match budget.hideMonthStart "2020-01-01" |> run with
        | Error message -> Expect.stringContains message "vergangenen Monaten" "Grund"
        | Ok () -> failtest "Ausblenden hätte abgelehnt werden müssen" }
    // budgeting-w9yt4: angepinnte Kategorien, nur BBs Datenbank. Ablehnungen schreiben nichts.
    { Endpoint = "BudgetApi.setPinnedCategories"; Case = "doppelte und unbekannte Id: Fehler mit beiden Gründen, nichts gespeichert"
      Run = fun () ->
          let unknown = Guid.NewGuid()
          match budget.setPinnedCategories [ unknown; unknown ] |> run with
          | Error message ->
              Expect.stringContains message Server.Validation.PinnedCategoryDuplicateText "doppelt"
              Expect.stringContains message (string unknown) "unbekannt"
          | Ok () -> failtest "Pins hätten abgelehnt werden müssen" }
    // Die nicht lesbare Tabelle prüft der Handler (`PinnedCategoriesTests`, „Lese- und Schreibfehler kommen als kurze
    // Meldung“); hier geht der Aufruf durch den Endpoint.
    { Endpoint = "BudgetApi.getPinnedCategories"; Case = "nur BBs Datenbank: eine Liste, keine Ausnahme, kein YNAB"
      Run = fun () -> Expect.isOk (budget.getPinnedCategories () |> run) "liest nur die Datenbank" }
    // budgeting-sctz7: erwartete Einnahmen, nur BBs Datenbank. Lesefehler der Tabelle prüft der Handler (`ExpectedIncomeTests`).
    { Endpoint = "BudgetApi.getExpectedIncomes"; Case = "nur BBs Datenbank: eine Liste, keine Ausnahme"
      Run = fun () -> Expect.isOk (budget.getExpectedIncomes () |> run) "liest nur die Datenbank" }
    { Endpoint = "BudgetApi.getIncomeCandidates"; Case = "nur BBs Datenbank: eine Liste, keine Ausnahme"
      Run = fun () -> Expect.isOk (budget.getIncomeCandidates () |> run) "liest nur die Datenbank" }
    { Endpoint = "BudgetApi.saveExpectedIncome"; Case = "unbekannte Einnahme, leerer Name, Betrag am Rand von decimal und Tag 0: alle Gründe, nichts gespeichert"
      Run = fun () ->
          let save =
              { Target = StoredExpectedIncome (Guid.NewGuid()); Name = ""; LatestDay = 0
                Amount = { Amount = Decimal.MaxValue; Currency = "EUR" } }
          Expect.equal
              (budget.saveExpectedIncome save |> run)
              (Error
                  [ ExpectedIncomeNameMissingText
                    ExpectedIncomeAmountTooLargeText
                    ExpectedIncomeDayText
                    Server.Validation.ExpectedIncomeUnknownText ])
              "alle Gründe" }
    { Endpoint = "BudgetApi.removeExpectedIncome"; Case = "unbekannte Id: Ok, sie ist schon weg"
      Run = fun () -> Expect.equal (budget.removeExpectedIncome (Guid.NewGuid()) |> run) (Ok ()) "nichts zu tun" }
    // ---------------- CategoryApi (budgeting-pscgb) ----------------
    // budgeting-h5n8x: die Seite liest BBs Kategorienliste ohne Einrichtung; eine nicht lesbare Liste ist ein Satz.
    { Endpoint = "CategoryApi.getCategoryGroups"; Case = "ohne Einrichtung kein Absturz, nicht lesbare Liste: Fehler statt Ausnahme"
      Run = fun () ->
          let anchor, connect = CategoryLayoutFixture.isolated ()
          use _ = anchor
          match (unconfiguredCategoryApiOn connect).getCategoryGroups () |> run with
          | Ok _ -> ()
          | Error e -> failtestf "ohne Einrichtung Gruppen aus der Liste erwartet: %s" e
          let unreadable = unconfiguredCategoryApiOn (fun () -> failwith "Text der Ausnahme")
          Expect.equal (unreadable.getCategoryGroups () |> run) (Error "BB-Daten nicht lesbar: Kategorienliste nicht lesbar.") "deutscher Satz" }
    // budgeting-w6s2a: ohne Token ist kein Fehler mehr, BB schreibt allein; abgelehnt werden ungültige Eingabe und unbekannte Id.
    { Endpoint = "CategoryApi.saveCategory"; Case = "leerer Name, unbekannte Kategorie und unbekannte Gruppe: alle Gründe, nichts geschrieben; ohne Token angelegt"
      Run = fun () ->
          let anchor, connect = CategoryLayoutFixture.isolated ()
          use _ = anchor
          let api = unconfiguredCategoryApiOn connect
          match api.saveCategory { CategoryId = Some (Guid.NewGuid()); Name = " "; GroupId = Guid.NewGuid() } |> run with
          | Error message ->
              // Review budgeting-w6s2a: fehlen Kategorie und Gruppe, steht „Seite neu laden.“ nur einmal da.
              Expect.equal
                  message
                  "Bitte einen Namen eingeben. Die Kategorie und die Gruppe gibt es nicht mehr. Seite neu laden."
                  "alle Gründe in einem Satz"
          | Ok id -> failtestf "Ablehnung erwartet, bekam %A" id
          Expect.equal (Dapper.SqlMapper.ExecuteScalar<int64>(anchor, "SELECT COUNT(*) FROM budget_category_list_categories")) 0L "nichts geschrieben"
          let group = Guid.NewGuid()
          CategoryLayoutFixture.fillList connect [ { Id = group; Name = "Alltag"; Categories = [] } ]
          match api.saveCategory { CategoryId = None; Name = "Haustier"; GroupId = group } |> run with
          | Ok _ -> ()
          | Error e -> failtestf "ohne Token angelegt erwartet: %s" e }
    { Endpoint = "CategoryApi.saveCategoryGroup"; Case = "Name über 50 Zeichen und unbekannte Gruppe: beide Gründe; ohne Token angelegt"
      Run = fun () ->
          let anchor, connect = CategoryLayoutFixture.isolated ()
          use _ = anchor
          let api = unconfiguredCategoryApiOn connect
          match api.saveCategoryGroup { GroupId = Some (Guid.NewGuid()); Name = String('x', 51) } |> run with
          | Error message ->
              Expect.stringContains message Server.Validation.GroupNameTooLongText "zu lang"
              Expect.stringContains message Server.Validation.UnknownGroupText "unbekannt"
          | Ok id -> failtestf "Ablehnung erwartet, bekam %A" id
          match api.saveCategoryGroup { GroupId = None; Name = "Freizeit" } |> run with
          | Ok _ -> ()
          | Error e -> failtestf "ohne Token angelegt erwartet: %s" e }
    // ---------------- CategoryApi (budgeting-sn2sn) ----------------
    // budgeting-wyhhr: mit Einrichtung entstand für die leere Id beim Aktivieren eine Zeile in BBs Zustand.
    { Endpoint = "CategoryApi.setCategoryActive"; Case = "leere Id an der Grenze und unbekannte Id: Fehler statt Ausnahme, nichts gespeichert"
      Run = fun () ->
          let anchor, connect = CategoryLayoutFixture.isolated ()
          use _ = anchor
          let configured =
              categoryApiWith
                  asRoman
                  connect
                  emptyLedgerActivity
                  Guid.NewGuid
                  (fun () -> DateTime.UtcNow)
                  (TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin")
          for active in [ true; false ] do
              Expect.equal
                  (configured.setCategoryActive { CategoryId = Guid.Empty; Active = active } |> run)
                  (Error Server.Validation.CategoryMissingText)
                  $"leere Id, aktiv {active}"
          Expect.equal
              ((unconfiguredCategoryApiOn connect).setCategoryActive { CategoryId = Guid.NewGuid(); Active = false } |> run)
              (Error Server.Budgeting.Categories.CategoryNotFoundText)
              "unbekannte Id"
          Expect.equal
              (Dapper.SqlMapper.ExecuteScalar<int64>(anchor, "SELECT COUNT(*) FROM budget_category_layout"))
              0L
              "keine Zeile gespeichert" }
    { Endpoint = "CategoryApi.setCategoryOrder"; Case = "Reihenfolge ohne Gruppe und mit doppelter Kategorie: Fehler mit beiden Gründen"
      Run = fun () ->
          let twice = Guid.NewGuid()
          match liveCategoryApi.setCategoryOrder { GroupId = Guid.Empty; CategoryIds = [ twice; twice ] } |> run with
          | Error message ->
              Expect.stringContains message Server.Validation.OrderGroupMissingText "Gruppe"
              Expect.stringContains message Server.Validation.OrderCategoryInvalidText "doppelt"
          | Ok () -> failtest "Reihenfolge hätte abgelehnt werden müssen" }
    // ---------------- CategoryApi (budgeting-nyx75) ----------------
    { Endpoint = "CategoryApi.setCategoryGroupActive"; Case = "leere Gruppe an der Grenze und unbekannte Gruppe: Fehler statt Ausnahme, nichts gespeichert"
      Run = fun () ->
          match liveCategoryApi.setCategoryGroupActive { GroupId = Guid.Empty; Active = false } |> run with
          | Error message -> Expect.stringContains message Server.Validation.GroupActiveGroupMissingText "leere Gruppe"
          | Ok () -> failtest "leere Gruppe hätte abgelehnt werden müssen"
          let anchor, connect = CategoryLayoutFixture.isolated ()
          use _ = anchor
          Expect.equal
              ((unconfiguredCategoryApiOn connect).setCategoryGroupActive { GroupId = Guid.NewGuid(); Active = false } |> run)
              (Error Server.Budgeting.Categories.GroupNotFoundText)
              "unbekannte Gruppe"
          Expect.equal
              (Dapper.SqlMapper.ExecuteScalar<int64>(anchor, "SELECT COUNT(*) FROM budget_category_group_layout"))
              0L
              "keine Zeile gespeichert" }
    // ---------------- FactsheetApi (factsheets-bzan0) ----------------
    { Endpoint = "FactsheetApi.getFactsheetOverview"; Case = "ohne Einrichtung leer, nicht lesbare Datenbank: Fehler statt Ausnahme"
      Run = fun () ->
          let anchor, connect = FactsheetFixture.isolated ()
          use _ = anchor
          match (FactsheetFixture.api connect).getFactsheetOverview () |> run with
          | Ok overview -> Expect.isEmpty overview.Factsheets "keine Steckbriefe"
          | Error e -> failtestf "leeres Lesemodell erwartet: %s" e
          expectError "nicht lesbar" ((FactsheetFixture.api (fun () -> failwith "kaputt")).getFactsheetOverview () |> run) }
    { Endpoint = "FactsheetApi.saveFactsheet"; Case = "unbekannte Kategorie, ungültiger Link, leere Id: alle Gründe, nichts gespeichert"
      Run = fun () ->
          let anchor, connect = FactsheetFixture.isolated ()
          use _ = anchor
          let save = { Shared.Factsheets.newFactsheetSave (Shared.Factsheets.NewFactsheet (Guid.NewGuid())) (Guid.NewGuid()) Shared.Factsheets.Free with PortalUrl = Some "data:text/html,x" }
          Expect.equal
              ((FactsheetFixture.api connect).saveFactsheet save |> run)
              (Error [ Shared.Factsheets.FactsheetCategoryUnknownText; Shared.Factsheets.FactsheetPortalUrlInvalidText ])
              "beide Gründe"
          // factsheets-grmc9: Die Id eines neuen Steckbriefs kommt aus dem Client; eine leere lehnt die Grenze ab.
          Expect.equal
              ((FactsheetFixture.api connect).saveFactsheet { save with Target = Shared.Factsheets.ExistingFactsheet Guid.Empty } |> run)
              (Error [ Shared.Factsheets.FactsheetIdEmptyText; Shared.Factsheets.FactsheetCategoryUnknownText; Shared.Factsheets.FactsheetPortalUrlInvalidText ])
              "leere Id"
          Expect.equal (Dapper.SqlMapper.ExecuteScalar<int64>(anchor, "SELECT COUNT(*) FROM factsheets")) 0L "nichts gespeichert" }
    { Endpoint = "FactsheetApi.deleteFactsheet"; Case = "unbekannte Id: Fehler statt Ausnahme"
      Run = fun () ->
          let anchor, connect = FactsheetFixture.isolated ()
          use _ = anchor
          Expect.equal
              ((FactsheetFixture.api connect).deleteFactsheet (Guid.NewGuid()) |> run)
              (Error Server.Factsheets.CommandHandlers.FactsheetUnknownText)
              "unbekannt" }
    { Endpoint = "FactsheetApi.getPersons"; Case = "ohne Einrichtung leer, nicht lesbare Datenbank: Fehler statt Ausnahme"
      Run = fun () ->
          let anchor, connect = FactsheetFixture.isolated ()
          use _ = anchor
          Expect.equal ((FactsheetFixture.api connect).getPersons () |> run) (Ok []) "leer"
          expectError "nicht lesbar" ((FactsheetFixture.api (fun () -> failwith "kaputt")).getPersons () |> run) }
    { Endpoint = "FactsheetApi.addPerson"; Case = "leerer Name: Ablehnung, nichts gespeichert"
      Run = fun () ->
          let anchor, connect = FactsheetFixture.isolated ()
          use _ = anchor
          Expect.equal ((FactsheetFixture.api connect).addPerson " " |> run) (Error [ Server.Validation.PersonNameLengthText ]) "leer"
          Expect.equal (Dapper.SqlMapper.ExecuteScalar<int64>(anchor, "SELECT COUNT(*) FROM factsheet_persons")) 0L "nichts gespeichert" }
    { Endpoint = "FactsheetApi.renamePerson"; Case = "unbekannte Person: Fehler statt Ausnahme"
      Run = fun () ->
          let anchor, connect = FactsheetFixture.isolated ()
          use _ = anchor
          Expect.equal
              ((FactsheetFixture.api connect).renamePerson { Id = Guid.NewGuid(); Name = "Kim" } |> run)
              (Error [ Shared.Factsheets.FactsheetPersonUnknownText ])
              "unbekannt" }
    { Endpoint = "FactsheetApi.removePerson"; Case = "unbekannte Person: Fehler statt Ausnahme"
      Run = fun () ->
          let anchor, connect = FactsheetFixture.isolated ()
          use _ = anchor
          Expect.equal
              ((FactsheetFixture.api connect).removePerson (Guid.NewGuid()) |> run)
              (Error Shared.Factsheets.FactsheetPersonUnknownText)
              "unbekannt" }
    // ---------------- FactsheetApi (factsheets-aa7y2) ----------------
    { Endpoint = "FactsheetApi.markNoFactsheetNeeded"; Case = "unbekannte Kategorie: Ablehnung, nichts gespeichert"
      Run = fun () ->
          let anchor, connect = FactsheetFixture.isolated ()
          use _ = anchor
          Expect.equal
              ((FactsheetFixture.api connect).markNoFactsheetNeeded (Guid.NewGuid()) |> run)
              (Error [ Shared.Factsheets.FactsheetCategoryUnknownText ])
              "unbekannt"
          Expect.equal (Dapper.SqlMapper.ExecuteScalar<int64>(anchor, "SELECT COUNT(*) FROM factsheet_not_needed")) 0L "nichts gespeichert" }
    { Endpoint = "FactsheetApi.unmarkNoFactsheetNeeded"; Case = "nie markiert: Ok, nicht lesbare Datenbank: Fehler statt Ausnahme"
      Run = fun () ->
          let anchor, connect = FactsheetFixture.isolated ()
          use _ = anchor
          Expect.equal ((FactsheetFixture.api connect).unmarkNoFactsheetNeeded (Guid.NewGuid()) |> run) (Ok ()) "idempotent"
          expectError "nicht lesbar" ((FactsheetFixture.api (fun () -> failwith "kaputt")).unmarkNoFactsheetNeeded (Guid.NewGuid()) |> run) }

    // ---------------- ServerInfoApi (design-system-bf7ry) ----------------
    { Endpoint = "ServerInfoApi.getServerVersion"; Case = "ohne BB_VERSION keine Version, mit BB_VERSION genau dieser Wert"
      Run = fun () ->
          let name = "BB_VERSION"
          let before = Environment.GetEnvironmentVariable name
          try
              Environment.SetEnvironmentVariable (name, null)
              Expect.isNone (Server.Api.serverInfoApi.getServerVersion () |> run) "lokal"
              Environment.SetEnvironmentVariable (name, "2026-12-22T12:00:00Z")
              Expect.equal (Server.Api.serverInfoApi.getServerVersion () |> run) (Some "2026-12-22T12:00:00Z") "nach einem Deploy"
          finally
              Environment.SetEnvironmentVariable (name, before) }

    // ---------------- UsersApi (infrastructure-hndrc) ----------------
    { Endpoint = "UsersApi.getUsers"; Case = "nicht lesbare Datenbank: Fehler statt Ausnahme, ohne deren Text"
      Run = fun () ->
          let broken = usersApiWith (fun () -> failwith "kaputt") Guid.NewGuid
          Expect.equal (broken.getUsers () |> run) (Error Server.UserStore.usersUnreadableText) "Satz" }
    { Endpoint = "UsersApi.addUser"; Case = "leerer und vergebener Name werden abgelehnt"
      Run = fun () ->
          Expect.equal (usersApi.addUser " " |> run) (Error [ Server.Validation.UserNameMissingText ]) "leer"
          Expect.equal (usersApi.addUser "roman" |> run) (Error [ Server.Validation.UserNameTakenText ]) "vergeben" }
    { Endpoint = "UsersApi.renameUser"; Case = "unbekannter Nutzer und leerer Name kommen zusammen"
      Run = fun () ->
          Expect.equal
              (usersApi.renameUser (UserId (Guid.NewGuid ())) "" |> run)
              (Error [ Server.UserStore.userUnknownText; Server.Validation.UserNameMissingText ])
              "beide Gründe" }

    // ---------------- NotificationsApi (ledger-fkbqw) ----------------
    // Ohne `BB_PUBLIC_URL` (im Testlauf immer, `Main.fs`) sendet BB nichts. Ohne Nutzer: `NotificationTests`.
    { Endpoint = "NotificationsApi.getNotificationSettings"; Case = "nicht lesbare Datenbank: Fehler statt Ausnahme, ohne deren Text"
      Run = fun () ->
          let broken =
              notificationsApiWith
                  (fun () -> failwith "kaputt") ignore (Server.Notifications.DeliveryMemory ()) (fun _ -> failwith "sendet nicht")
                  (Some "https://bb.example") (fun () -> DateTime.UtcNow) asRoman
          Expect.equal (broken.getNotificationSettings None |> run) (Error Server.Notifications.settingsUnreadableText) "Satz" }
    { Endpoint = "NotificationsApi.subscribeDevice"; Case = "ein Abo bei einem fremden Host: abgelehnt, bevor BB die Datenbank öffnet"
      Run = fun () ->
          let untouched =
              notificationsApiWith
                  (fun () -> failwith "öffnet nicht") ignore (Server.Notifications.DeliveryMemory ()) (fun _ -> failwith "sendet nicht")
                  (Some "https://bb.example") (fun () -> DateTime.UtcNow) asRoman
          Expect.equal
              (untouched.subscribeDevice { Endpoint = "https://boese.example/x"; P256dh = ""; Auth = "" } { Questions = true; BankLoss = false } |> run)
              (Error (Server.Validation.EndpointUnknownHostText + " " + Server.Validation.SubscriptionKeysInvalidText))
              "beide Gründe" }
    { Endpoint = "NotificationsApi.unsubscribeDevice"; Case = "ohne Adresse von BB nicht eingerichtet"
      Run = fun () ->
          Expect.equal ((notificationsApi asRoman).unsubscribeDevice "https://x" |> run) (Error Server.Notifications.notConfiguredText) "Satz" }
    { Endpoint = "NotificationsApi.sendTestMessage"; Case = "ohne Adresse von BB geht keine Testnachricht raus"
      Run = fun () ->
          Expect.equal
              ((notificationsApi asRoman).sendTestMessage "https://x" |> run)
              (Error (Shared.Api.TestNotSent Server.Notifications.notConfiguredText))
              "Satz" }
]

/// Endpoints aus der Reflection, als "Interface.methode".
let private reflectedEndpoints () =
    RemotingPipelineTests.remotingInterfaces ()
    |> List.collect (fun (iface, methods) -> methods |> List.map (fun m -> $"{iface}.{m}"))
    |> Set.ofList

[<Tests>]
let negativeTests =
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Remoting-Endpoints: Negativfall je Endpoint (infrastructure-am805)" [

        testCase "die Tabelle deckt jeden Remoting-Endpoint aus Shared.Api genau einmal ab" <| fun () ->
            let reflected = reflectedEndpoints ()
            let tableKeys = rows |> List.map (fun r -> r.Endpoint)
            Expect.isGreaterThan reflected.Count 0 "Reflection findet Endpoints"
            let duplicates = tableKeys |> List.countBy id |> List.filter (fun (_, n) -> n > 1) |> List.map fst
            Expect.isEmpty duplicates "doppelte Zeilen"
            let table = Set.ofList tableKeys
            Expect.isEmpty (Set.difference reflected table) "Endpoints ohne Negativfall"
            Expect.isEmpty (Set.difference table reflected) "Zeilen für nicht mehr vorhandene Endpoints"

        testCase "Gegenbeweis: fehlt eine Zeile, meldet der Abgleich genau diesen Endpoint" <| fun () ->
            let reflected = reflectedEndpoints ()
            let withoutOne = rows |> List.tail |> List.map (fun r -> r.Endpoint) |> Set.ofList
            Expect.equal (Set.difference reflected withoutOne) (Set.singleton (List.head rows).Endpoint) "fehlende Zeile"

        // Die echten Settings-Schlüssel: hier in der sequenziellen Liste, weil `setup` sie zwischen den
        // Fällen frei verlangt. Ohne Benutzername und Passwort erreicht damit nichts die Bank.
        testCase "der laufende Server liest die Schlüssel für den Refresh aus den Einstellungen" <| fun () ->
            setup ()
            restoringSetting "comdirect_client_id" (fun () ->
                restoringSetting "comdirect_client_secret" (fun () ->
                    Persistence.Settings.setSetting "comdirect_client_id" "id-kuenstlich" false |> run
                    Persistence.Settings.setSetting "comdirect_client_secret" "secret-kuenstlich" true |> run
                    let found = Server.BankConnectionStore.loadLiveApiKeys () |> run
                    Expect.equal found (Some { ClientId = "id-kuenstlich"; ClientSecret = "secret-kuenstlich" }) "beide gelesen"))

        // Prüft das Speichern nur in der Richtung der aktuellen Prozessumgebung, im Gate also nur "ohne
        // Schlüssel". Der Anschluss an die echte Umgebung liegt im Strukturwächter (StructureGuardTests.fs).
        testCase "der laufende Server liest und löscht unter dem festen Schlüssel und speichert passend zur aktuellen Prozessumgebung" <| fun () ->
            setup ()
            let store = Server.BankConnectionStore.liveConnectionStore
            let settingKey = Server.BankConnectionStore.connectionSettingKey
            let value : Server.BankConnectionStore.StoredConnection =
                { RequestInfo = { RequestId = "123456789"; SessionId = "sitzung-kuenstlich" }
                  SessionId = "sitzung-kuenstlich"
                  SessionIdentifier = "kennung-kuenstlich"
                  Tokens = { Access = "zugriff-kuenstlich"; Refresh = "erneuerung-kuenstlich"; ExpiresAt = None } }
            try
                Persistence.Settings.setSetting settingKey "{}" true |> run
                Expect.equal (store.Load () |> run) Server.BankConnectionStore.StoredUnreadable "liest diesen Schlüssel"
                store.Clear () |> run
                Expect.equal (store.Load () |> run) Server.BankConnectionStore.NothingStored "löscht diesen Schlüssel"
                store.Save value |> run
                let expected =
                    if Persistence.Encryption.hasConfiguredKey System.Environment.GetEnvironmentVariable
                    then Server.BankConnectionStore.StoredReadable value
                    else Server.BankConnectionStore.NothingStored
                Expect.equal (store.Load () |> run) expected "Speichern passt zur aktuellen Prozessumgebung"
            finally
                store.Clear () |> run

        testCase "getSyncHistory begrenzt die Anzahl vor dem Lesen auf 1 bis 50" <| fun () ->
            let asked = ResizeArray<int>()
            let read count = async { asked.Add count; return [] }
            for count in [ -1; 0; 1; 10; 50; 1000 ] do
                getSyncHistoryWith read count |> run |> ignore
            Expect.equal (List.ofSeq asked) [ 1; 1; 1; 10; 50; 50 ] "gelesen wird mit der begrenzten Anzahl"

        testList "Negativfälle" [
            for row in rows ->
                testCase $"{row.Endpoint}: {row.Case}" <| fun () ->
                    setup ()
                    row.Run ()
        ]
    ]
