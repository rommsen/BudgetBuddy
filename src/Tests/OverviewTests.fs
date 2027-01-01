module OverviewTests

// design-system-k6kfw: die schlichte Übersicht. Die Werte des Monatsblocks rechnet `monthSummary` rein aus dem
// Budgetmonat und dem heutigen Tag; die Übergänge aus Übersicht und Seitenleiste laufen durch das echte Root-`update`.

open System
open Expecto
open Shared.Domain
open Shared.Budgeting
open Shared.Api
open Types
open Components.Overview.Types

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

let private category (assigned: decimal) (activity: decimal) (available: decimal) : BudgetCategory =
    { Id = Guid.NewGuid(); Name = "K"; Assigned = eur assigned; Activity = eur activity; Available = eur available
      Underfunded = None; Target = None; Pause = None; Deactivated = None }

let private monthOf (key: string) (categories: BudgetCategory list) : BudgetMonth =
    { Month = key; ToBeBudgeted = eur 120m; MonthOverspent = None; PreviousMonthOverspent = None; MonthOverspentParts = None; PreviousMonthOverspentParts = None; OpenExpectedIncome = None; CopiedAt = None; Groups = [ { Name = "Alltag"; Categories = categories } ] }

let private november = monthOf "2026-11-01" [ category 1400m -747.90m 652.10m; category 80m -80.10m -0.10m; category 60m 12m 72m ]

[<Tests>]
let monthSummaryTests =
    testList "Block Monat der Übersicht" [
        testCase "Ausgegeben zählt die Abflüsse je Kategorie, Zugewiesen die Summe aller Kategorien" <| fun () ->
            let summary = monthSummary november (DateTime(2026, 11, 7))
            Expect.equal summary.Spent 828.00m "eine Erstattung (+12) senkt Ausgegeben nicht"
            Expect.equal summary.Assigned 1540m "Zugewiesen"
            Expect.floatClose Accuracy.high summary.SpentShare (828.0 / 1540.0) "Füllung"
            Expect.equal summary.Name "November" "Monatsname"

        testCase "Am 7. November bleiben 23 Tage, die Marke steht bei 7 von 30" <| fun () ->
            let summary = monthSummary november (DateTime(2026, 11, 7))
            Expect.equal summary.DaysLeft 23 "Tage übrig"
            Expect.floatClose Accuracy.high summary.TodayShare (7.0 / 30.0) "Marke"

        testCase "Am Monatsersten steht die Marke am Anfang des Balkens" <| fun () ->
            let summary = monthSummary november (DateTime(2026, 11, 1))
            Expect.equal summary.DaysLeft 29 "Tage übrig"
            Expect.floatClose Accuracy.high summary.TodayShare (1.0 / 30.0) "Marke"

        testCase "Am Monatsletzten bleibt kein Tag und die Marke steht am Ende" <| fun () ->
            let summary = monthSummary november (DateTime(2026, 11, 30))
            Expect.equal summary.DaysLeft 0 "Tage übrig"
            Expect.floatClose Accuracy.high summary.TodayShare 1.0 "Marke"
            Expect.equal (daysLeftText summary.DaysLeft) "letzter Tag" "Text"

        testCase "Im Februar zählt der Monat 28 Tage, im Schaltjahr 29" <| fun () ->
            let february = monthSummary (monthOf "2027-02-01" []) (DateTime(2027, 2, 14))
            Expect.equal february.DaysLeft 14 "2027"
            Expect.floatClose Accuracy.high february.TodayShare 0.5 "Mitte"
            let leap = monthSummary (monthOf "2028-02-01" []) (DateTime(2028, 2, 28))
            Expect.equal leap.DaysLeft 1 "2028"
            Expect.equal (daysLeftText leap.DaysLeft) "noch 1 Tag" "Einzahl"

        testCase "Überzogen zählt die Kategorien mit Verfügbar unter null" <| fun () ->
            let summary = monthSummary november (DateTime(2026, 11, 7))
            Expect.equal summary.OverdrawnCount 1 "die Kategorie mit -0,10"
            Expect.equal (monthSummary (monthOf "2026-11-01" [ category 10m 0m 10m ]) (DateTime(2026, 11, 7))).OverdrawnCount 0 "keine"

        testCase "Mehr ausgegeben als zugewiesen füllt den Balken ganz, nicht darüber" <| fun () ->
            let over = monthSummary (monthOf "2026-11-01" [ category 100m -150m -50m ]) (DateTime(2026, 11, 7))
            Expect.equal over.SpentShare 1.0 "gekappt"

        testCase "Vor dem Monat steht die Marke am Anfang, danach am Ende" <| fun () ->
            let before = monthSummary november (DateTime(2026, 10, 31))
            Expect.equal before.TodayShare 0.0 "Vormonat"
            Expect.equal before.DaysLeft 30 "der ganze Monat bleibt"
            let after = monthSummary november (DateTime(2026, 12, 1))
            Expect.equal after.TodayShare 1.0 "Folgemonat"
            Expect.equal after.DaysLeft 0 "nichts bleibt"

        testCase "Ohne Zugewiesen ist der Balken leer, mit Ausgaben voll" <| fun () ->
            Expect.equal (monthSummary (monthOf "2026-11-01" [ category 0m 0m 0m ]) (DateTime(2026, 11, 7))).SpentShare 0.0 "leer"
            Expect.equal (monthSummary (monthOf "2026-11-01" [ category 0m -5m -5m ]) (DateTime(2026, 11, 7))).SpentShare 1.0 "voll"

        testCase "Der Monat zu heute ist der Erste des Kalendermonats" <| fun () ->
            Expect.equal (monthKey (DateTime(2026, 1, 31))) "2026-01-01" "Januar"
    ]

let private rootModel = RootModelFixture.rootModel

let private dispatched (cmd: Elmish.Cmd<State.Msg>) : State.Msg list =
    let collected = ResizeArray<State.Msg>()
    cmd |> List.iter (fun effect -> effect collected.Add)
    List.ofSeq collected

let private accountId = Guid.Parse "00000000-0000-0000-0000-00000000a001"

[<Tests>]
let transitionTests =
    testList "Übergänge aus Übersicht und Seitenleiste" [
        testCase "Ein Konto aus der Übersicht setzt und merkt den Filter des Kassenbuchs vor dem Betreten" <| fun () ->
            let model, _ = State.update (State.OpenLedgerAccount (Components.Ledger.Types.OneAccount accountId)) (rootModel Overview)
            Expect.equal model.Ledger.SelectedFilter (Some (Components.Ledger.Types.OneAccount accountId)) "Filter"
            Expect.equal model.Ledger.RememberedFilter (Some (Components.Ledger.Types.OneAccount accountId)) "gemerkt"
            // Das Betreten lädt die Konten; deren Antwort behält die Wahl (resolveInitialFilter).
            let accounts : LedgerAccountsView =
                { Accounts = [ { Id = accountId; Name = "Giro"; Kind = LedgerBankAccount; OnBudget = true; YnabAccountId = None; Closed = false } ]
                  DefaultAccountId = Some (Guid.NewGuid()) }
            let entered, _ = State.update (State.LedgerMsg (Components.Ledger.Types.AccountsLoaded (0, Ok accounts))) { model with CurrentPage = Ledger }
            Expect.equal entered.Ledger.SelectedFilter (Some (Components.Ledger.Types.OneAccount accountId)) "nicht das Standardkonto"

        testCase "Im Kassenbuch wechselt ein Konto aus der Seitenleiste den Filter wie die Kontenliste und lädt neu" <| fun () ->
            let model, cmd = State.update (State.OpenLedgerAccount Components.Ledger.Types.AllAccounts) (rootModel Ledger)
            Expect.equal model.Ledger.SelectedFilter (Some Components.Ledger.Types.AllAccounts) "Filter"
            // Das Kassenbuch steht schon offen, kein Betreten lädt nach: ohne `LoadEntries` blieb die alte Liste stehen.
            Expect.contains (dispatched cmd) (State.LedgerMsg (Components.Ledger.Types.RunLoadEntriesPage 0)) "lädt die Buchungen"

        // Review-Fund (design-system-k6kfw): „Abrufen“ startete den Sync zugleich mit dem Seitenwechsel. Seit
        // banking-import-d0fey öffnet „Abrufen“ das Sheet über der aktuellen Seite; das Sheet liest zuerst die
        // Sitzung und startet erst dann (Reihenfolgen in SyncStartOrderTests).
        testCase "Abrufen öffnet das Sheet über der aktuellen Seite, statt zu navigieren oder selbst zu starten" <| fun () ->
            let _, cmd = State.update State.FetchFromBank (rootModel Overview)
            let messages = dispatched cmd
            Expect.equal messages [ State.FetchMsg Components.Fetch.Types.Opened ] "nur das Sheet"

        testCase "Überzogen öffnet das Budget mit dem Filter Überzogen" <| fun () ->
            let model, _ = State.update State.OpenBudgetOverdrawn (rootModel Overview)
            let entered, _ = Components.Budget.Inspector.enterPage model.Budget
            Expect.equal entered.Filter Components.Budget.Types.OverdrawnOnly "Filter beim Betreten"
            Expect.equal entered.EntryFilter None "verbraucht"
            let again, _ = Components.Budget.Inspector.enterPage { entered with Filter = Components.Budget.Types.AllCategories }
            Expect.equal again.Filter Components.Budget.Types.AllCategories "das nächste Betreten beginnt von vorn"

        testCase "Lädt das Kassenbuch Konten und Stände, zieht die Seitenleiste mit" <| fun () ->
            let accounts : LedgerAccountsView = { Accounts = []; DefaultAccountId = None }
            let balances : LedgerAccountBalanceView list = [ { AccountId = accountId; Balance = eur 5m } ]
            let model, _ = State.update (State.LedgerMsg (Components.Ledger.Types.AccountsLoaded (0, Ok accounts))) (rootModel Ledger)
            let model, _ = State.update (State.LedgerMsg (Components.Ledger.Types.BalancesLoaded (0, Ok balances))) model
            Expect.equal model.Overview.Accounts (Success accounts) "Konten"
            Expect.equal model.Overview.Balances (Success balances) "Stände"

        // Review-Fund: `syncNavAccounts` spiegelte nur `Ok`. Scheiterte das Kassenbuch beim Laden, blieb die
        // Seitenleiste beim Platzhalter stehen; ein geladener Stand bleibt aber stehen (`lateFailure`).
        testCase "Scheitert das Kassenbuch beim Laden, zeigt die Seitenleiste den Fehler statt ewig zu laden" <| fun () ->
            let loading = { rootModel Ledger with Overview = Components.Overview.State.beginEnter (DateTime(2026, 11, 7)) Components.Overview.Types.init }
            let model, _ = State.update (State.LedgerMsg (Components.Ledger.Types.AccountsLoaded (0, Error "weg"))) loading
            let model, _ = State.update (State.LedgerMsg (Components.Ledger.Types.BalancesLoaded (0, Error "weg"))) model
            Expect.equal model.Overview.Accounts (Failure "weg") "Konten"
            Expect.equal model.Overview.Balances (Failure "weg") "Stände"
            let accounts : LedgerAccountsView = { Accounts = []; DefaultAccountId = None }
            let loaded = { loading with Overview = { loading.Overview with Accounts = Success accounts } }
            let late, _ = State.update (State.LedgerMsg (Components.Ledger.Types.AccountsLoaded (0, Error "weg"))) loaded
            Expect.equal late.Overview.Accounts (Success accounts) "ein geladener Stand bleibt"

        // Review-Fund: nach dem Import standen in der Seitenleiste die Salden von vorher. Seit banking-import-d0fey
        // lädt nach jedem Abruf die Übersicht neu (Zu tun, Zähler, Importzeile, Konten), auf dem Kassenbuch
        // zusätzlich die Liste und die Stände. Die Liste lädt im Hintergrund nach und behält Auswahl, Seiten und
        // Scrollstand (ledger-ct3cx, vorher `LoadEntries` mit Neuaufbau).
        testCase "Nach einem Abruf laden Übersicht, Zähler, Importzeile und eine offene Kassenbuch-Liste neu" <| fun () ->
            let after page = dispatched (State.fetchExternalCmd (rootModel page) (Components.Fetch.Types.FetchFinished None))
            // ledger-j7ke3: außerhalb des Kassenbuchs lädt der Bankvergleich neu, im Kassenbuch über `LoadBalances`.
            Expect.equal
                (after Overview)
                [ State.OverviewMsg ReloadRequested; State.LedgerMsg Components.Ledger.Types.LoadBankComparison ]
                "auf der Übersicht"
            Expect.equal
                (after Ledger)
                [ State.OverviewMsg ReloadRequested
                  State.LedgerMsg Components.Ledger.Types.RefreshEntries
                  State.LedgerMsg Components.Ledger.Types.LoadBalances ]
                "im Kassenbuch auch Liste und Stände"
            Expect.isEmpty (dispatched (State.fetchExternalCmd (rootModel Overview) Components.Fetch.Types.NoOp)) "sonst nichts"

        // Review-Fund zu banking-import-d0fey: war das Sheet zu, ging das Ergebnis unbemerkt vorbei.
        // banking-import-ns4re (R3): die Wurzel ruft keinen Toast mehr direkt, das Ergebnis geht an den Meldungsplatz.
        testCase "Nach einem Abruf bei geschlossenem Sheet kommt das Ergebnis als Meldung, dazu laden die Daten neu" <| fun () ->
            let result : Components.Fetch.Types.FetchResultMessage =
                { Tone = FeedbackOk; Action = "Abgerufen"; Detail = "6 neue Buchungen" }
            let messages = dispatched (State.fetchExternalCmd (rootModel Overview) (Components.Fetch.Types.FetchFinished (Some result)))
            match messages with
            | [ State.ShowFeedback message; State.OverviewMsg ReloadRequested; State.LedgerMsg Components.Ledger.Types.LoadBankComparison ] ->
                Expect.equal (message.Tone, message.Action, message.Detail, message.Act) (FeedbackOk, "Abgerufen", Some "6 neue Buchungen", None) "Meldung"
                Expect.equal (FeedbackSlot.toastText message) "Abgerufen · 6 neue Buchungen" "PC-Toast"
            | other -> failtest $"%A{other}"

        // banking-import-kxjj1, Skizze `SheetProblem`: bei einem Problem einer Bank trägt die Meldung „Ansehen“, das das
        // Sheet mit dem Ergebnis öffnet, ohne neuen Abruf.
        testCase "Nach einem Abruf mit Problem einer Bank trägt die Meldung Ansehen, das das Sheet öffnet" <| fun () ->
            let result : Components.Fetch.Types.FetchResultMessage =
                { Tone = FeedbackError; Action = "ING nicht abgerufen"; Detail = "2 neue Buchungen" }
            let messages = dispatched (State.fetchExternalCmd (rootModel Overview) (Components.Fetch.Types.FetchFinished (Some result)))
            match messages with
            | [ State.ShowFeedback message; State.OverviewMsg ReloadRequested; State.LedgerMsg Components.Ledger.Types.LoadBankComparison ] ->
                Expect.equal (message.Tone, message.Action, message.Detail) (FeedbackError, "ING nicht abgerufen", Some "2 neue Buchungen") "Meldung"
                Expect.equal (message.Act |> Option.map (fun a -> a.Label, a.Kind)) (Some ("Ansehen", ShowFetchResult)) "Ansehen"
                // Review-Fund: das Detail ist die Zahl des Abrufs, kein Grund. Am PC „ · “ wie ohne Problem, nicht „: “.
                Expect.equal (FeedbackSlot.toastText message) "ING nicht abgerufen · 2 neue Buchungen" "PC-Toast"
                let shown, _ = State.update (State.ShowFeedback message) (rootModel Overview)
                let clicked, cmd = State.update (State.FeedbackActClicked message.Id) shown
                Expect.isNone clicked.Feedback "der Platz leert sich"
                Expect.equal (dispatched cmd) [ State.FetchMsg Components.Fetch.Types.ResultShown ] "das Sheet mit dem Ergebnis"
            | other -> failtest $"%A{other}"

        testCase "Ein gescheitertes Abbrechen geht rot an den Meldungsplatz" <| fun () ->
            let messages =
                dispatched (State.fetchExternalCmd (rootModel Overview) (Components.Fetch.Types.ShowFeedback (FeedbackError, "Nicht abgebrochen", Some "Datenbank gesperrt")))
            match messages with
            | [ State.ShowFeedback message ] ->
                Expect.equal (message.Tone, message.Action, message.Detail) (FeedbackError, "Nicht abgebrochen", Some "Datenbank gesperrt") "Meldung"
                Expect.equal (FeedbackSlot.toastText message) "Nicht abgebrochen: Datenbank gesperrt" "PC-Toast"
            | other -> failtest $"%A{other}"

        // banking-import-fw53m: nach einem Abruf aus dem Sheet fehlte auf der Seite Einstellungen eine gestartete oder
        // bestätigte TAN, die Karte Comdirect zeigte den alten Bankstatus.
        testCase "Auf den Einstellungen liest die Karte Comdirect nach einem Abruf, bei offener TAN und nach einem Abbruch den Bankstatus, sonst nicht" <| fun () ->
            let loadBankStatus = State.SettingsMsg Components.Settings.Types.LoadBankStatus
            let result : Components.Fetch.Types.FetchResultMessage = { Tone = FeedbackOk; Action = "Abgerufen"; Detail = "6 neue Buchungen" }
            for label, external in
                [ "Ergebnis bei offenem Sheet", Components.Fetch.Types.FetchFinished None
                  "Ergebnis bei geschlossenem Sheet", Components.Fetch.Types.FetchFinished (Some result)
                  "offene TAN oder Abbruch", Components.Fetch.Types.BankStatusMayHaveChanged ] do
                let onSettings = dispatched (State.fetchExternalCmd (rootModel Settings) external)
                Expect.equal (onSettings |> List.filter ((=) loadBankStatus)) [ loadBankStatus ] $"{label}: auf den Einstellungen genau einmal"
                for page in [ Overview; Ledger ] do
                    let elsewhere = dispatched (State.fetchExternalCmd (rootModel page) external)
                    Expect.isFalse (List.contains loadBankStatus elsewhere) $"{label}: auf %A{page} nicht"
            Expect.isEmpty (dispatched (State.fetchExternalCmd (rootModel Overview) Components.Fetch.Types.BankStatusMayHaveChanged)) "offene TAN oder Abbruch anderswo: nichts"

        // banking-import-nqgt0: ein Abruf kann „TAN nötig“ oder eine Sperre setzen. Die Karten ING und Consors zeigten auf den
        // offenen Einstellungen den Stand von davor, „TAN eingeben“ führte zu einer Karte ohne TAN-Feld. Ebenso nach der
        // Rückkehr in die App.
        testCase "Auf den Einstellungen liest die Seite nach einem Abruf, bei offener TAN und bei der Rückkehr die Sicht von ING und Consors still nach" <| fun () ->
            let reread = State.SettingsMsg Components.Settings.Types.RereadBankViews
            let ways : (string * (Page -> State.Msg list)) list =
                [ "Ergebnis", fun page -> dispatched (State.fetchExternalCmd (rootModel page) (Components.Fetch.Types.FetchFinished None))
                  "offene TAN der Comdirect", fun page -> dispatched (State.fetchExternalCmd (rootModel page) Components.Fetch.Types.BankStatusMayHaveChanged)
                  "Rückkehr in die App", fun page -> dispatched (State.update (State.VisibilityChanged (DateTime.Now, DateTime.Today)) (rootModel page) |> snd) ]
            for label, sent in ways do
                Expect.equal (sent Settings |> List.filter ((=) reread)) [ reread ] $"{label}: genau einmal"
                for page in [ Overview; Ledger; Budget ] do
                    Expect.isFalse (List.contains reread (sent page)) $"{label}: auf %A{page} nicht"

        // Bug aus dem Review zu banking-import-nqgt0: wer während „Mit TAN anmelden“ auf die Übersicht wechselte, sah dort weiter
        // „Consors braucht eine TAN“, und neben den Einstellungen fehlte das neue Konto in der Seitenleiste.
        testCase "Eine Antwort der Karten ING und Consors lädt eine offene Übersicht neu, sonst nur bei geänderten Konten die Seitenleiste" <| fun () ->
            let connected holdings = Components.Settings.Types.ConsorsConnectionAnswered (Ok (ConsorsConnected ([], holdings)))
            let selection : IngImportSelection = { ImportAccounts = []; ImportDepots = [] }
            let reload = State.OverviewMsg ReloadRequested
            let accounts = State.OverviewMsg SidebarNeedsAccounts
            for label, msg, ends, changesAccounts in
                [ "Bestand geholt", connected HoldingsRecorded, true, true
                  "verbunden", connected HoldingsNotAsked, true, false
                  "TAN nötig", Components.Settings.Types.ConsorsConnectionAnswered (Ok ConsorsTanNeeded), true, false
                  "Depot gespeichert", Components.Settings.Types.ConsorsDepotSaved ([], None, Ok ()), true, true
                  "Konten der ING gespeichert", Components.Settings.Types.IngAccountsSaved ([], [], selection, Ok ()), true, true
                  "getippt", Components.Settings.Types.UpdateConsorsUserIdInput "1", false, false ] do
                let sent page =
                    dispatched (State.update (State.SettingsMsg msg) (rootModel page) |> snd) |> List.filter (fun m -> m = reload || m = accounts)
                Expect.equal (sent Overview) (if ends then [ reload ] else []) $"{label}: auf der Übersicht"
                Expect.equal (sent Settings) (if changesAccounts then [ accounts ] else []) $"{label}: auf den Einstellungen"

        // Review zu banking-import-nqgt0: die alte TAN stand beim nächsten Besuch noch im Feld, und BB lud nach einem Deploy auf
        // keiner Seite mehr von selbst neu.
        testCase "Beim Verlassen der Einstellungen verschwindet eine getippte TAN, der Wechsel in eine andere App lässt sie stehen" <| fun () ->
            let typed =
                let model = rootModel Settings
                { model with Settings = { model.Settings with ConsorsTanInput = "739164" } }
            let left, _ = State.update (State.UrlChanged [ "budget" ]) typed
            Expect.equal left.Settings.ConsorsTanInput "" "Seite gewechselt"
            let back, _ = State.update (State.VisibilityChanged (DateTime.Now, DateTime.Today)) typed
            Expect.equal back.Settings.ConsorsTanInput "739164" "aus der Consorsbank-App zurück"

        // Bis ledger-v6s7c führt „Jetzt durchgehen“ dorthin, wo heute Zu-tun-Eintrag 1 hinführt.
        testCase "Jetzt durchgehen öffnet das Kassenbuch über alle Konten mit genau dem Filter Zu prüfen" <| fun () ->
            let model, cmd = State.update (State.FetchMsg Components.Fetch.Types.ReviewRequested) { rootModel Overview with Fetch = { Components.Fetch.Types.init with IsOpen = true } }
            Expect.isFalse model.Fetch.IsOpen "das Sheet schließt"
            let messages = dispatched cmd
            // Wohin Eintrag 1 führt (alle Konten, genau „Zu prüfen“), prüft `todoTargetTests` in OverviewTodoTests.
            Expect.equal messages [ State.OpenOverviewTodo TodoReview ] "wie Zu-tun-Eintrag 1"

        testCase "Der Start lädt die Zahl an der Übersicht auf jeder anderen Seite, die Übersicht lädt sie selbst" <| fun () ->
            for page, loads in
                [ Overview, false; Ledger, true; LedgerEntry accountId, true
                  Budget, true; Settings, true; LedgerRules, true ] do
                Expect.equal (State.initialLoadsOverviewCount page) loads (string page)

        // Review-Fund: beim Start auf einer Kassenbuch-Seite luden Übersicht und Kassenbuch die Konten doppelt.
        testCase "Der Start lädt die Konten der Seitenleiste nur, wo die Seite sie nicht selbst lädt" <| fun () ->
            for page, loads in
                [ Overview, false; Ledger, false; LedgerEntry accountId, false
                  Budget, true; Settings, true; LedgerRules, true ] do
                Expect.equal (State.initialLoadsSidebarAccounts page) loads (string page)

        testCase "Die Seiten-Navigation merkt die Seite vor den Einstellungen" <| fun () ->
            let model, _ = State.update (State.UrlChanged [ "settings" ]) (rootModel Budget)
            Expect.equal model.SettingsReturn Budget "Budget"
            let model, _ = State.update (State.UrlChanged [ "styleguide" ]) model
            let model, _ = State.update (State.UrlChanged [ "settings" ]) model
            Expect.equal model.SettingsReturn Budget "über den Styleguide hinweg"

        testCase "Die Übersicht ist nicht bereit, solange einer ihrer Stränge lädt" <| fun () ->
            let settled : Components.Overview.Types.Model =
                { Components.Overview.Types.init with
                    Month = Success november
                    Recent = Success []
                    Accounts = Failure "x"
                    Balances = Success [] }
            Expect.isTrue (State.isPageReady { rootModel Overview with Overview = settled }) "alles da"
            for name, loading in
                [ "Monat", { settled with Month = Loading }
                  "Konten", { settled with Accounts = Loading }
                  "Stände", { settled with Balances = Loading }
                  "Neueste", { settled with Recent = Loading }
                  "Fragen", { settled with Questions = Loading } ] do
                Expect.isFalse (State.isPageReady { rootModel Overview with Overview = loading }) name

        testCase "Die Übersicht ist bereit, wenn Monat, Konten, Buchungen, Fragen und Pins nicht mehr laden" <| fun () ->
            let loading = { rootModel Overview with Overview = Components.Overview.State.beginEnter (DateTime(2026, 11, 7)) Components.Overview.Types.init }
            Expect.isFalse (State.isPageReady loading) "lädt"
            let answered =
                [ MonthLoaded (loading.Overview.MonthRequest, Ok november); RecentLoaded (loading.Overview.RecentRequest, Ok { Entries = []; TotalCount = 0; TotalAmount = eur 0m; DeletedCount = 0; NeedsReviewCount = 0; QuestionCounts = Map.empty; WithoutCategoryCount = 0 }); AccountsLoaded (loading.Overview.AccountsRequest, Error "x"); BalancesLoaded (loading.Overview.BalancesRequest, Ok [])
                  QuestionsLoaded (loading.Overview.QuestionsRequest, Ok []); PinsLoaded (loading.Overview.PinsRead, Ok []) ]
                |> List.fold (fun m msg -> Components.Overview.State.applyAnswer msg m) loading.Overview
            Expect.isTrue (State.isPageReady { loading with Overview = answered }) "fertig, auch mit Fehler"

        // Review-Fund: bei einem Ladefehler stand unter „Konten“ nichts, ohne Konto ebenso.
        testCase "Die Konten zeigen Laden, Fehler, einen leeren Zustand oder die Liste" <| fun () ->
            let giro : LedgerAccountView = { Id = accountId; Name = "Giro"; Kind = LedgerBankAccount; OnBudget = true; YnabAccountId = None; Closed = false }
            Expect.equal (accountsListState NotAsked) AccountsListLoading "noch nicht angefragt"
            Expect.equal (accountsListState Loading) AccountsListLoading "lädt"
            Expect.equal (accountsListState (Failure "weg")) (AccountsListFailed "weg") "Fehler"
            Expect.equal (accountsListState (Success { Accounts = []; DefaultAccountId = None })) AccountsListEmpty "leer"
            Expect.equal (accountsListState (Success { Accounts = [ giro ]; DefaultAccountId = None })) (AccountsListShown [ giro ]) "Liste"

        testCase "Beim erneuten Betreten bleiben geladene Werte stehen, der Rest lädt" <| fun () ->
            let accounts : LedgerAccountsView = { Accounts = []; DefaultAccountId = None }
            let shown =
                { Components.Overview.Types.init with
                    Month = Success november
                    Accounts = Success accounts
                    Recent = Failure "weg" }
            let again = Components.Overview.State.beginEnter (DateTime(2026, 11, 8)) shown
            Expect.equal again.Month (Success november) "Monat bleibt"
            Expect.equal again.Accounts (Success accounts) "Konten bleiben"
            Expect.equal again.Recent Loading "ein Fehler lädt neu"
            Expect.equal again.Balances Loading "noch nicht geladen"

        testCase "Ein spätes Scheitern ersetzt einen geladenen Monat nicht" <| fun () ->
            let loaded = Components.Overview.State.applyAnswer (MonthLoaded (0, Ok november)) Components.Overview.Types.init
            let late = Components.Overview.State.applyAnswer (MonthLoaded (0, Error "weg")) loaded
            Expect.equal late.Month (Success november) "bleibt"

        testCase "Ein überholtes Lesen des Monats bleibt ohne Wirkung" <| fun () ->
            let entered = Components.Overview.State.beginEnter (DateTime(2026, 11, 7)) Components.Overview.Types.init
            let loaded, _ = Components.Overview.State.update (MonthLoaded (entered.MonthRequest, Ok november)) entered
            let changed = { november with ToBeBudgeted = eur 80m }
            let again = Components.Overview.State.beginReload loaded
            let fresh, _ = Components.Overview.State.update (MonthLoaded (again.MonthRequest, Ok changed)) again
            Expect.equal fresh.Month (Success changed) "aktuelle Antwort übernommen"
            let late, none = Components.Overview.State.update (MonthLoaded (entered.MonthRequest, Ok november)) fresh
            Expect.equal late.Month (Success changed) "überholtes Lesen ohne Wirkung"
            Expect.isEmpty none "kein Aufruf"
    ]
