module Tests.RulesCategoriesReloadTests

// Regression budgeting-rfa0h (G3 aus dem Bestandsreview budgeting, 2026-12-17): Die Kategorien des Regel-Formulars
// luden einmal je App-Sitzung (`rulesCategoriesDue` nur bei `NotAsked` und `Failure`). Eine unter „Kategorien
// verwalten“ umbenannte oder neu angelegte Kategorie fehlte im Formular bis zum Neuladen der App, beim Betreten der
// Seite „Regeln“ wie bei „Regel anlegen“ an einer Buchung. Jetzt liest jedes Betreten und jedes „Regel anlegen“ neu,
// der alte Stand bleibt bis zur Antwort stehen, und nur die Antwort auf den zuletzt gestarteten Abruf zählt.

open System
open Expecto
open Types
open Shared.Domain
open State

let private category (n: int) (name: string) : YnabCategory =
    { Id = YnabCategoryId (Guid.Parse $"0195c200-0000-7000-8000-{n:D12}")
      Name = name
      GroupName = "Alltag"
      Available = None }

let private essen = category 1 "Essen"
let private lebensmittel = category 1 "Lebensmittel"
let private drogerie = category 2 "Drogerie"

let private settings : AppSettingsView =
    { Comdirect = None
      DefaultAccountId = None
      QuickAddAccountId = None
      Sync = { DaysToFetch = 30; AutoFetchEnabled = true; AutoFetchIntervalMinutes = 360 }
      Ing = None
      Consors = None }

/// Ein Root-Modell ohne `State.init()` (das liest die URL über `Browser.Dom.window`), Einstellungen gelesen, die
/// Kategorien der Regeln stehen schon da.
let private rootModel (page: Page) (categories: YnabCategory list) : State.Model =
    let settingsModel, _ = Components.Settings.State.init ()
    let rulesModel, _ = Components.Rules.State.init ()
    let ledgerModel, _ = Components.Ledger.State.init ()
    { CurrentPage = page
      Feedback = None
      Pwa = Pwa.initialState
      Settings = { settingsModel with Settings = Success settings }
      Fetch = Components.Fetch.Types.init
      Rules = { rulesModel with Categories = Success categories }
      Ledger = ledgerModel
      Budget = Components.Budget.State.init ()
      Overview = Components.Overview.Types.init
      Reports = Components.Reports.Types.initAt (DateTime(2026, 12, 1))
      Wealth = Components.Reports.WealthTypes.initAt (System.DateTime(2026, 12, 1))
      Trend = Components.Reports.TrendTypes.initAt (System.DateTime(2026, 12, 1))
      Factsheets = Components.Factsheets.Types.initAt (DateTime(2026, 12, 1))
      SettingsReturn = Page.Overview
      Linking = State.noLinking; BudgetFace = BudgetFace.init }

/// Ein Port, der der Reihe nach die übergebenen Listen liefert.
let private portsAnswering (answers: YnabCategory list list) : UpdatePorts =
    let queue = Collections.Concurrent.ConcurrentQueue(answers)
    { GetCategories =
        fun () ->
            async {
                match queue.TryDequeue() with
                | true, answer -> return Ok answer
                | _ -> return Error (YnabError.NetworkError "keine Antwort mehr")
            }
      LoadFactsheetOverview = (fun () -> async { return Error "nicht gefragt" })
      BudgetFace = RootModelFixture.noFacePorts }

/// Nur für `Cmd.ofMsg`/`Cmd.batch`/`Cmd.map` zulässig, kein `Cmd.OfAsync`.
let private dispatched (cmd: Elmish.Cmd<'msg>) : 'msg list =
    let collected = ResizeArray<'msg>()
    cmd |> List.iter (fun effect -> effect collected.Add)
    List.ofSeq collected

let private isLoadCategories msg = msg = RulesMsg Components.Rules.Types.LoadCategories

let private categoriesAnswer (cmd: Elmish.Cmd<Msg>) : Msg =
    cmd
    |> Tests.CmdTiming.firstMatching 3000 (fun msg ->
        match msg with
        | RulesMsg (Components.Rules.Types.CategoriesLoaded _) -> Some msg
        | _ -> None)

/// Führt `LoadCategories` aus und gibt das Modell während des Abrufs samt Antwort zurück.
let private startLoad ports model =
    let loading, cmd = State.updateWith ports (RulesMsg Components.Rules.Types.LoadCategories) model
    loading, categoriesAnswer cmd

let private names (model: State.Model) =
    match model.Rules.Categories with
    | Success categories -> categories |> List.map (fun c -> c.Name)
    | other -> failtest $"keine Kategorien: %A{other}"

let private entry : LedgerEntryView =
    { UserName = None; Id = Guid.Parse "0195f600-0000-7000-8000-000000000001"
      AccountId = Guid.Parse "0195e600-0000-7000-8000-000000000001"
      Date = DateTime(2026, 12, 1)
      Amount = { Amount = -10m; Currency = "EUR" }
      Payee = Some "Rewe"
      Memo = None
      CategoryName = Some "Essen"
      CategoryId = Some (Guid.Parse "0195c200-0000-7000-8000-000000000001")
      CategoryGroupName = Some "Alltag"
      Reconciled = false
      SplitCategoryGroupNames = Map.empty
      Splits = []
      Origin = MirroredFromYnab
      Removal = None
      NeedsReview = false
      Flag = NoFlag
      OpenQuestion = None
      IsTransfer = false
      TransferAccountId = None
      AmountLockReason = None
      SplitLockReason = None
      ExternalLinks = []
      PossibleDuplicate = None; CategoryFromOrderId = false; ReplacedCounterpartDate = None }

[<Tests>]
let rulesCategoriesReloadTests =
    testList "Regeln: Kategorien lesen bei jedem Betreten neu (budgeting-rfa0h)" [
        test "Nach einer Umbenennung bietet das Formular beim Betreten der Seite Regeln den neuen Namen an" {
            let ports = portsAnswering [ [ lebensmittel ] ]
            let start = rootModel Page.Ledger [ essen ]
            let entered, cmd = State.updateWith ports (UrlChanged [ "ledger"; "rules" ]) start
            Expect.exists (dispatched cmd) isLoadCategories "Betreten liest die Kategorien"
            let loading, answer = startLoad ports entered
            Expect.equal loading.Rules.Categories (Success [ essen ]) "der alte Stand bleibt bis zur Antwort, ohne Ladezustand"
            let after, _ = State.updateWith ports answer loading
            Expect.equal (names after) [ "Lebensmittel" ] "der neue Name"
        }

        test "Nach einer Umbenennung bietet das Formular bei „Regel anlegen“ an einer Buchung den neuen Namen an" {
            let ports = portsAnswering [ [ lebensmittel ] ]
            let start = rootModel Page.Ledger [ essen ]
            let ledger =
                { start.Ledger with
                    Entries = Success [ entry ]
                    DetailFor = Some entry
                    DetailForm = Components.Ledger.Types.DetailPanel }
            let model = { start with Ledger = ledger }
            let requested, cmd = State.updateWith ports (LedgerMsg (Components.Ledger.Types.RuleFromEntryRequested entry.Id)) model
            let messages = dispatched cmd
            Expect.exists messages isLoadCategories "„Regel anlegen“ liest die Kategorien"
            // Das Formular öffnet, wie es die Wurzel schickt, danach kommt das Lesen.
            let withForm =
                messages
                |> List.filter (isLoadCategories >> not)
                |> List.fold (fun m msg -> fst (State.updateWith ports msg m)) requested
            let draft = withForm.Rules.Panel
            Expect.isSome draft "Formular offen"
            let loading, answer = startLoad ports withForm
            Expect.equal loading.Rules.Categories (Success [ essen ]) "der alte Stand bleibt bis zur Antwort"
            let after, _ = State.updateWith ports answer loading
            Expect.equal (names after) [ "Lebensmittel" ] "der neue Name"
            Expect.equal after.Rules.Panel draft "der Entwurf bleibt unverändert"
        }

        test "Läuft schon ein Abruf, startet ein neuer, und nur die Antwort auf den zuletzt gestarteten zählt" {
            let ports = portsAnswering [ [ essen ]; [ lebensmittel; drogerie ] ]
            let start = rootModel LedgerRules [ essen ]
            let first, firstAnswer = startLoad ports start
            let second, secondAnswer = startLoad ports first
            let afterSecond, _ = State.updateWith ports secondAnswer second
            let afterFirst, _ = State.updateWith ports firstAnswer afterSecond
            Expect.equal (names afterFirst) [ "Lebensmittel"; "Drogerie" ] "die ältere Antwort ersetzt die neuere nicht"
        }

        test "Scheitert das Neu-Lesen, bleibt der alte Stand ohne Meldung stehen" {
            let ports = portsAnswering []
            let loading, answer = startLoad ports (rootModel LedgerRules [ essen ])
            let after, cmd = State.updateWith ports answer loading
            Expect.equal after.Rules.Categories (Success [ essen ]) "alter Stand"
            Expect.isEmpty (dispatched cmd) "keine Meldung"
            Expect.isNone after.Feedback "Meldungsplatz leer"
        }

        test "Ohne alten Stand steht ein Fehler des Lesens wie bisher als Fehler mit „Erneut versuchen“" {
            let ports = portsAnswering []
            let start = rootModel LedgerRules []
            let empty = { start with Rules = { start.Rules with Categories = NotAsked } }
            let loading, answer = startLoad ports empty
            Expect.equal loading.Rules.Categories Loading "lädt"
            let after, _ = State.updateWith ports answer loading
            Expect.isTrue (RemoteData.isFailure after.Rules.Categories) "Fehler"
        }

        test "Scheitern die Einstellungen, bleibt ein vorhandener Stand stehen, und die Einstellungen werden neu gelesen" {
            let start = rootModel LedgerRules [ essen ]
            let failed = { start with Settings = { start.Settings with Settings = Failure "x" } }
            let after, cmd = State.updateWith (portsAnswering []) (RulesMsg Components.Rules.Types.LoadCategories) failed
            Expect.equal after.Rules.Categories (Success [ essen ]) "alter Stand"
            Expect.contains (dispatched cmd) (SettingsMsg Components.Settings.Types.LoadSettings) "Settings neu"
        }

        // Review-Fund zu budgeting-rfa0h: Laden die Einstellungen noch oder sind sie gescheitert, während schon
        // Kategorien da sind, merkte sich `LoadCategories` nichts, und `SettingsLoaded` holte das Lesen nicht nach.
        test "Laden die Einstellungen noch, liest ihre Ankunft die vorhandenen Kategorien neu" {
            let start = rootModel LedgerRules [ essen ]
            let waiting = { start with Settings = { start.Settings with Settings = Loading } }
            let ports = portsAnswering [ [ lebensmittel ] ]
            let requested, cmd = State.updateWith ports (RulesMsg Components.Rules.Types.LoadCategories) waiting
            Expect.isEmpty (dispatched cmd) "ohne Einstellungen kein Abruf"
            let arrived, cmd =
                State.updateWith ports (SettingsMsg (Components.Settings.Types.SettingsLoaded (Ok settings))) requested
            Expect.exists (dispatched cmd) isLoadCategories "die Ankunft der Einstellungen liest die Kategorien"
            let loading, answer = startLoad ports arrived
            let after, _ = State.updateWith ports answer loading
            Expect.equal (names after) [ "Lebensmittel" ] "der neue Name"
        }

        test "Sind die Einstellungen gescheitert, liest ihr nächstes Laden die vorhandenen Kategorien neu" {
            let start = rootModel LedgerRules [ essen ]
            let failed = { start with Settings = { start.Settings with Settings = Failure "x" } }
            let ports = portsAnswering []
            let requested, _ = State.updateWith ports (RulesMsg Components.Rules.Types.LoadCategories) failed
            let _, cmd =
                State.updateWith ports (SettingsMsg (Components.Settings.Types.SettingsLoaded (Ok settings))) requested
            Expect.exists (dispatched cmd) isLoadCategories "die Ankunft der Einstellungen liest die Kategorien"
        }
    ]
