module Tests.LedgerCategoriesAwaitSettingsTests

// Regression zum Befund vom 2026-10-24 (ledger-k9tq7): Am PC blieb der Kategorie-Picker
// im Kassenbuch leer, weil das Laden der Settings beim Seitenaufruf gescheitert war.
// `LedgerMsg LoadCategories` gab bei Settings ungleich `Success` still auf
// (`| _ -> model, Cmd.none`), und auch das Öffnen des Pickers
// (`EnsureCategoriesFresh`) holte nie etwas nach. Jetzt holt `LoadCategories` die
// Settings nach und merkt sich, dass die Kategorien auf sie warten.
//
// Der Abruf `getCategories` selbst läuft über den Fable.Remoting-Proxy und ist unter
// .NET nicht ausführbar. Geprüft wird deshalb, dass nach `SettingsLoaded (Ok …)` ein
// `LedgerMsg LoadCategories` abgeschickt wird, und dass dieser Zweig bei Settings
// `Success` zum Abruf führt, mit und ohne YNAB-Budget (Port `GetCategories`, ynab-sync-t62zr).

open Expecto
open Types
open Shared.Domain
open State

let private baseModel (page: Page) : State.Model =
    let settingsModel, _ = Components.Settings.State.init ()
    let rulesModel, _ = Components.Rules.State.init ()
    let ledgerModel, _ = Components.Ledger.State.init ()
    {
        CurrentPage = page
        Feedback = None
        Pwa = Pwa.initialState
        Settings = settingsModel
        Fetch = Components.Fetch.Types.init
        Rules = rulesModel
        Ledger = ledgerModel
        Budget = Components.Budget.State.init ()
        Overview = Components.Overview.Types.init
        Reports = Components.Reports.Types.initAt (System.DateTime(2026, 12, 1))
        Factsheets = Components.Factsheets.Types.initAt (System.DateTime(2026, 12, 1)); SettingsReturn = Types.Page.Overview; Linking = State.noLinking
    }

let private settingsWithBudget : AppSettingsView = {
    Comdirect = None
    Ynab =
        Some {
            HasToken = true
            DefaultBudgetId = Some (YnabBudgetId "fake-budget-id")
            DefaultAccountId = None
            QuickAddAccountId = None
        }
    Sync = { DaysToFetch = 30; AutoFetchEnabled = true; AutoFetchIntervalMinutes = 360 }
    Ing = None; WithoutYnabSince = None
}

/// Nur für `Cmd.ofMsg`/`Cmd.batch`/`Cmd.map` zulässig, kein `Cmd.OfAsync`.
let private dispatched (cmd: Elmish.Cmd<'msg>) : 'msg list =
    let collected = ResizeArray<'msg>()
    cmd |> List.iter (fun effect -> effect collected.Add)
    List.ofSeq collected

let private settingsWithoutYnab : AppSettingsView = { settingsWithBudget with Ynab = None }

let private settingsWithoutBudget : AppSettingsView =
    { settingsWithBudget with Ynab = settingsWithBudget.Ynab |> Option.map (fun y -> { y with DefaultBudgetId = None }) }

let private withSettings (settings: RemoteData<AppSettingsView>) (model: State.Model) =
    { model with Settings = { model.Settings with Settings = settings } }

let private loadSettingsMsg = SettingsMsg Components.Settings.Types.LoadSettings
let private loadCategoriesMsg = LedgerMsg Components.Ledger.Types.LoadCategories

let private requestCategories settings =
    baseModel Ledger
    |> withSettings settings
    |> State.update loadCategoriesMsg

[<Tests>]
let ledgerCategoriesAwaitSettingsTests =
    testList "State: Kategorien laden holt fehlende Settings nach (ledger-k9tq7)" [

        test "Settings Failure: LoadCategories setzt Loading, merkt das Warten und löst LoadSettings aus" {
            let m, cmd = requestCategories (Failure "Http error (0)")
            Expect.equal m.Ledger.Categories Loading "Kategorien laden"
            Expect.isTrue m.Ledger.CategoriesAwaitSettings "wartet auf Settings"
            Expect.contains (dispatched cmd) loadSettingsMsg "LoadSettings wird ausgelöst"
        }

        test "Settings NotAsked verhält sich wie Failure" {
            let m, cmd = requestCategories NotAsked
            Expect.equal m.Ledger.Categories Loading "Kategorien laden"
            Expect.isTrue m.Ledger.CategoriesAwaitSettings "wartet auf Settings"
            Expect.contains (dispatched cmd) loadSettingsMsg "LoadSettings wird ausgelöst"
        }

        test "Settings Loading: Kategorien Loading und wartend, aber kein zweites LoadSettings" {
            let m, cmd = requestCategories Loading
            Expect.equal m.Ledger.Categories Loading "Kategorien laden"
            Expect.isTrue m.Ledger.CategoriesAwaitSettings "wartet auf Settings"
            Expect.isEmpty (dispatched cmd) "Die laufende Abfrage wird nicht verdoppelt"
        }

        test "Nach dem Warten löst SettingsLoaded (Ok) mit Budget ein LoadCategories aus, auch wenn Categories Loading ist" {
            let waiting, _ = requestCategories (Failure "x")
            let _, cmd = State.update (SettingsMsg (Components.Settings.Types.SettingsLoaded (Ok settingsWithBudget))) waiting
            Expect.contains (dispatched cmd) loadCategoriesMsg "LoadCategories startet"
        }

        test "Mit Settings Success führt LoadCategories zum Abruf getCategories und beendet das Warten, mit und ohne YNAB-Budget" {
            // ledger-r8h19: vorher am Quelltext von State.fs geprüft. Jetzt über den Port
            // `GetCategories` (Cmd über Lambda, Doktrin Punkt 1).
            // ynab-sync-t62zr: die Kategorien kommen aus BBs Kategorienliste; ohne YNAB oder ohne Standard-Budget
            // endete das Laden vorher mit „YNAB ist in den Settings nicht eingerichtet“ statt mit den Kategorien.
            let category : YnabCategory =
                { Id = YnabCategoryId (System.Guid.Parse "0195e900-0000-7000-8000-0000000a8190")
                  Name = "Lebensmittel r8h19"
                  GroupName = "Alltag"
                  Available = None
                  Hidden = false }
            for label, settings in [ "mit Budget", settingsWithBudget; "ohne Budget", settingsWithoutBudget; "ohne YNAB", settingsWithoutYnab ] do
                let calls = ref 0
                let ports : UpdatePorts =
                    { GetCategories = (fun () -> async { System.Threading.Interlocked.Increment calls |> ignore; return Ok [ category ] })
                      LoadFactsheetOverview = fun () -> async { return Error "nicht gefragt" } }
                let b = baseModel Ledger
                let waiting = { b with Ledger = { b.Ledger with Categories = Loading; CategoriesAwaitSettings = true } }
                let m, cmd = waiting |> withSettings (Success settings) |> State.updateWith ports loadCategoriesMsg
                Expect.isFalse m.Ledger.CategoriesAwaitSettings $"{label}: Warten endet mit dem Abruf"
                Expect.equal m.Ledger.Categories Loading $"{label}: Kategorien laden"
                let msg, _ = Tests.CmdTiming.firstDispatchedAfter 3000 cmd
                Expect.equal msg (LedgerMsg (Components.Ledger.Types.CategoriesLoaded (1, Ok [ category ]))) $"{label}: die Antwort des Abrufs kommt an"
                Expect.equal calls.Value 1 $"{label}: getCategories genau einmal"
        }

        test "Nach dem Warten setzt SettingsLoaded (Error) die Kategorien auf Failure" {
            let waiting, _ = requestCategories NotAsked
            let m, _ = State.update (SettingsMsg (Components.Settings.Types.SettingsLoaded (Error "Http error (0)"))) waiting
            match m.Ledger.Categories with
            | Failure text -> Expect.stringContains text "Einstellungen konnten nicht geladen werden" "Fehlertext"
            | other -> failtestf "Failure erwartet, war %A" other
            Expect.isFalse m.Ledger.CategoriesAwaitSettings "Warten beendet"
        }

        // ynab-sync-t62zr: kamen die Settings ohne YNAB oder ohne Standard-Budget an, während die Kategorien warteten,
        // endete das Warten in einem Fehler (ledger-vq2g8). Die Kategorien brauchen beides nicht mehr: jetzt startet
        // `LoadCategories` wie mit Budget.
        test "Nach dem Warten lösen Settings ohne YNAB oder ohne Budget ein LoadCategories aus, ohne Fehler" {
            for label, settings in [ "ohne YNAB", settingsWithoutYnab; "ohne Budget", settingsWithoutBudget ] do
                let waiting, _ = requestCategories NotAsked
                let m, cmd = State.update (SettingsMsg (Components.Settings.Types.SettingsLoaded (Ok settings))) waiting
                Expect.contains (dispatched cmd) loadCategoriesMsg $"{label}: LoadCategories startet"
                Expect.equal m.Ledger.Categories Loading $"{label}: kein Fehler"
        }

        test "Der Tab Regeln lädt seine Kategorien mit Settings ohne YNAB über getCategories" {
            let calls = ref 0
            let ports : UpdatePorts =
                { GetCategories = (fun () -> async { System.Threading.Interlocked.Increment calls |> ignore; return Ok [] })
                  LoadFactsheetOverview = fun () -> async { return Error "nicht gefragt" } }
            let m, cmd =
                baseModel LedgerRules
                |> withSettings (Success settingsWithoutYnab)
                |> State.updateWith ports (RulesMsg Components.Rules.Types.LoadCategories)
            Expect.equal m.Rules.Categories Loading "Kategorien laden"
            let msg, _ = Tests.CmdTiming.firstDispatchedAfter 3000 cmd
            Expect.equal msg (RulesMsg (Components.Rules.Types.CategoriesLoaded (1, Ok []))) "die Antwort kommt an"
            Expect.equal calls.Value 1 "getCategories genau einmal"
        }

        test "Ein SettingsLoaded (Ok), während die Kategorien Success sind und nicht warten, löst kein LoadCategories aus" {
            let b = baseModel Ledger
            let loaded = { b with Ledger = { b.Ledger with Categories = Success [] } }
            let _, cmd = State.update (SettingsMsg (Components.Settings.Types.SettingsLoaded (Ok settingsWithBudget))) loaded
            Expect.isEmpty (dispatched cmd) "kein erneuter Abruf"
        }

        test "SettingsLoaded (Error) ohne wartende Kategorien lässt sie unverändert" {
            let m, _ = State.update (SettingsMsg (Components.Settings.Types.SettingsLoaded (Error "x"))) (baseModel Ledger)
            Expect.equal m.Ledger.Categories NotAsked "unverändert"
        }
    ]
