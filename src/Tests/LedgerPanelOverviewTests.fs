module LedgerPanelOverviewTests

// Die Übersicht im Panel des Kassenbuchs ohne gewählte Buchung (ledger-rd7gb, Skizze „Kassenbuch am PC, nichts
// gewählt“): was sie zeigt (`panelOverview`), die Zeilen „Abruf“ aus den Abrufläufen (`lastSuccessfulFetches`,
// `fetchRows`), „Abgerufen …“ im Kopf am Handy, der Knopf zu den Gelöschten, die Klicks in „Braucht dich“ und wie
// Monatssummen und Abrufläufe laden. Die View ruft nur diese reinen Funktionen auf (Test-Doktrin Punkt 1); das
// Gerenderte belegt der Layout-Sweep (Zustände `kassenbuch` und `kassenbuch-detail`).

open System
open Expecto
open Shared.Domain
open Types
open Components.Ledger.Types
open Components.Ledger.State
open Components.Ledger.View
open Client.DesignSystem

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

let private giro = Guid.Parse "0195cc00-0000-7000-8000-00000000b001"
let private ing = Guid.Parse "0195cc00-0000-7000-8000-00000000b002"

let private accounts : LedgerAccountView list =
    [ { Id = giro; Name = "Girokonto"; Kind = LedgerBankAccount; OnBudget = true; YnabAccountId = None; Closed = false }
      { Id = ing; Name = "Tagesgeld"; Kind = LedgerBankAccount; OnBudget = true; YnabAccountId = None; Closed = false } ]

let private balances = Success [ { AccountId = giro; Balance = eur -12.5m }; { AccountId = ing; Balance = eur 1000m } ]

// Die Tests laufen mit TZ=Europe/Berlin (`src/Tests/Main.fs`).
let private today = DateTime(2026, 12, 14, 9, 0, 0, DateTimeKind.Local)
let private localAt (day: int) (hour: int) (minute: int) = DateTime(2026, 12, day, hour, minute, 0, DateTimeKind.Local).ToUniversalTime()

let private update msg model =
    let m, _, _ = Components.Ledger.State.update msg model
    m

let private updateWithCmd msg model =
    let m, cmd, _ = Components.Ledger.State.update msg model
    m, cmd

/// Sammelt die Nachrichten eines Cmd ein (nur `Cmd.ofMsg`/`Cmd.batch`; die Proxy-Aufrufe liegen hinter Lambdas).
let private dispatched (cmd: Elmish.Cmd<'msg>) : 'msg list =
    let collected = ResizeArray<'msg>()
    cmd |> List.iter (fun effect -> try effect collected.Add with _ -> ())
    List.ofSeq collected

let private page (needsReview: int) (withoutCategory: int) : LedgerEntryPage =
    { Entries = []
      TotalCount = 0
      TotalAmount = eur 0m
      DeletedCount = 0
      NeedsReviewCount = needsReview
      QuestionCounts = Map.empty
      WithoutCategoryCount = withoutCategory }

/// Ein Kassenbuch mit geladener Liste im gewählten Filter.
let private loadedModel (filter: AccountFilter) (needsReview: int) (withoutCategory: int) : Model =
    { fst (init ()) with
        SelectedFilter = Some filter
        Entries = Success []
        NeedsReviewCount = needsReview
        WithoutCategoryCount = withoutCategory }

let private comparison (accountId: Guid) (difference: decimal) : BankComparisonView =
    { AccountId = accountId
      ConfirmedBalance = eur 100m
      NotYetAtBank = eur 0m
      BankBalance = eur (100m + difference)
      BankBalanceObservedAt = localAt 14 8 0
      Difference = eur difference }

let private session (started: DateTime) (completed: DateTime option) (banks: (ImportBank * BankOutcome) list) : SyncSession =
    { Id = SyncSessionId (Guid.NewGuid())
      StartedAt = started
      CompletedAt = completed
      Status = Completed
      Trigger = Manual
      Counts = emptyFetchCounts
      Banks = banks |> List.map (fun (bank, outcome) -> { Bank = bank; Outcome = outcome }) }

let private ran = BankRan (emptyFetchCounts, None)
let private ranWithProblem = BankRan (emptyFetchCounts, Some "Anmeldung abgelehnt")

[<Tests>]
let overviewTests =
    testList "Übersicht im Panel: was sie zeigt" [

        test "Ein gewähltes Konto zeigt seinen Namen, seinen Stand und den laufenden Monat" {
            let overview = panelOverview today accounts balances (loadedModel (OneAccount giro) 0 0)
            Expect.equal overview.Account "Girokonto" "Name"
            Expect.equal overview.Balance (BalanceShown (eur -12.5m)) "Stand"
            Expect.equal overview.MonthName "Dezember" "Monat ohne Jahr"
        }

        test "„Alle im Budget“ zeigt die Summe der Konten im Budget, ohne die Konten außerhalb" {
            let depot = Guid.Parse "0195cc00-0000-7000-8000-00000000b003"
            let withDepot =
                accounts @ [ { Id = depot; Name = "Direkt-Depot"; Kind = LedgerSecuritiesAccount; OnBudget = false; YnabAccountId = None; Closed = false } ]
            let withDepotBalances =
                Success [ { AccountId = giro; Balance = eur -12.5m }; { AccountId = ing; Balance = eur 1000m }; { AccountId = depot; Balance = eur 18150.4m } ]
            let overview = panelOverview today withDepot withDepotBalances (loadedModel AllAccounts 0 0)
            Expect.equal overview.Account "Alle im Budget" "Name (ledger-qj7tk)"
            Expect.equal overview.Balance (BalanceShown (eur 987.5m)) "Summe ohne das Direkt-Depot"
        }

        test "Solange die Stände laden, steht ein Platzhalter; nach einem Fehler fehlt der Stand" {
            Expect.equal (panelOverview today accounts Loading (loadedModel (OneAccount giro) 0 0)).Balance BalancePending "lädt"
            Expect.equal (panelOverview today accounts (Failure "x") (loadedModel (OneAccount giro) 0 0)).Balance BalanceUnavailable "Fehler"
        }

        test "Die Kacheln folgen dem Zustand der Monatssummen" {
            let flow = { Inflow = eur 835.9m; Outflow = eur -6862.99m }
            let at state = (panelOverview today accounts balances { loadedModel (OneAccount giro) 0 0 with MonthFlow = state }).Flow
            Expect.equal (at NotAsked) FlowPending "noch nicht gefragt"
            Expect.equal (at Loading) FlowPending "lädt"
            Expect.equal (at (Success flow)) (FlowShown flow) "geladen"
            Expect.equal (at (Failure "Http error (500)")) FlowFailed "Fehler"
        }

        test "Nichts offen: „✓ alles geprüft“ und „✓ keine“" {
            let overview = panelOverview today accounts balances (loadedModel (OneAccount giro) 0 0)
            Expect.equal overview.NeedsReview (Detail.CheckDone "✓ alles geprüft") "Zu prüfen"
            Expect.equal overview.WithoutCategory (Some (Detail.CheckDone "✓ keine")) "Ohne Kategorie"
        }

        // ledger-nhaa2: am Depot stand „Ohne Kategorie ✓ keine“, obwohl eine Buchung dort nie eine Kategorie hat. Es zählt die
        // Budget-Achse des Kontos, nicht seine Art und nicht, ob die Depot-Ansicht geladen ist.
        test "„Ohne Kategorie“ fehlt auf einem Konto außerhalb des Budgets, auch beim Laden, sonst steht die Zeile da" {
            let account name kind onBudget : LedgerAccountView =
                { Id = Guid.NewGuid (); Name = name; Kind = kind; OnBudget = onBudget; YnabAccountId = None; Closed = false }
            let depot = account "Direkt-Depot" LedgerSecuritiesAccount false
            let fund = account "Geldmarkt-ETF" LedgerSecuritiesAccount true
            let loan = account "Kredit" LedgerBankAccount false
            let shown filter entries =
                (panelOverview today (accounts @ [ depot; fund; loan ]) balances { loadedModel filter 2 0 with Entries = entries }).WithoutCategory.IsSome
            for entries in [ Success []; Loading ] do
                Expect.isFalse (shown (OneAccount depot.Id) entries) $"{entries}: Depot"
                Expect.isFalse (shown (OneAccount loan.Id) entries) $"{entries}: Bankkonto außerhalb"
                Expect.isTrue (shown (OneAccount fund.Id) entries) $"{entries}: Wertpapierkonto im Budget"
                Expect.isTrue (shown (OneAccount giro) entries) $"{entries}: Girokonto"
                Expect.isTrue (shown AllAccounts entries) $"{entries}: Alle im Budget"
        }

        test "Offene Fälle stehen mit ihrer Zahl" {
            let overview = panelOverview today accounts balances (loadedModel (OneAccount giro) 3 1)
            Expect.equal overview.NeedsReview (Detail.CheckOpen 3) "Zu prüfen"
            Expect.equal overview.WithoutCategory (Some (Detail.CheckOpen 1)) "Ohne Kategorie"
            Expect.equal (Detail.overviewOpenText 1234) "1.234 offen" "Text des offenen Falls, „›“ steht ohne Namen daneben"
        }

        test "Solange die Liste nicht geladen ist, stehen Platzhalter statt der Zahlen" {
            for entries in [ NotAsked; Loading; Failure "x" ] do
                let overview = panelOverview today accounts balances { loadedModel (OneAccount giro) 3 0 with Entries = entries }
                Expect.equal overview.NeedsReview Detail.CheckPending $"{entries}: Zu prüfen"
                Expect.equal overview.WithoutCategory (Some Detail.CheckPending) $"{entries}: Ohne Kategorie"
        }

        test "Abweichende Konten stehen nur in „Alle Konten“" {
            let deviating = Success [ comparison giro 0m; comparison ing 12.4m ]
            let all = panelOverview today accounts balances { loadedModel AllAccounts 0 0 with BankComparison = deviating }
            Expect.equal all.Deviating [ ing, "Tagesgeld" ] "nur das abweichende Konto"
            let one = panelOverview today accounts balances { loadedModel (OneAccount ing) 0 0 with BankComparison = deviating }
            Expect.isEmpty one.Deviating "bei gewähltem Konto keine Zeile"
        }

        test "Der Knopf zu den Gelöschten fehlt ohne gelöschte Buchung und nennt sonst ihre Zahl" {
            Expect.equal (deletedToggleText 0 false) None "fehlt"
            Expect.equal (deletedToggleText 1 false) (Some "1 gelöschte Buchung zeigen") "zeigen, eine"
            Expect.equal (deletedToggleText 31 false) (Some "31 gelöschte Buchungen zeigen") "zeigen, viele"
            Expect.equal (deletedToggleText 1 true) (Some "1 gelöschte Buchung ausblenden") "ausblenden, eine"
            Expect.equal (deletedToggleText 2 true) (Some "2 gelöschte Buchungen ausblenden") "ausblenden, zwei"
            Expect.equal (deletedToggleText 0 true) (Some "Gelöschte ausblenden") "ausblenden ohne Zahl"
            let overview =
                panelOverview today accounts balances { loadedModel (OneAccount giro) 0 0 with DeletedCount = 4 }
            Expect.equal overview.DeletedToggle (Some "4 gelöschte Buchungen zeigen") "aus dem Modell"
            let shown =
                panelOverview today accounts balances { loadedModel (OneAccount giro) 0 0 with DeletedCount = 4; IncludeDeleted = true }
            Expect.equal shown.DeletedToggle (Some "4 gelöschte Buchungen ausblenden") "aus dem Modell, Gelöschte sichtbar"
        }
    ]

[<Tests>]
let fetchTests =
    testList "Übersicht im Panel: letzter Abruf je Bank" [

        test "Comdirect steht vor ING, mit Name und Zeit" {
            let sessions = [ session (localAt 14 21 28) (Some (localAt 14 21 30)) [ ImportBank.Ing, ran; ImportBank.Comdirect, ran ] ]
            Expect.equal (fetchRows today (Success sessions)) [ "Comdirect", "heute 21:30"; "ING", "heute 21:30" ] "Reihenfolge"
        }

        test "Der jüngste Erfolg gewinnt, unabhängig von der Reihenfolge der Läufe" {
            let older = session (localAt 12 8 0) (Some (localAt 12 8 1)) [ ImportBank.Comdirect, ran ]
            let newer = session (localAt 13 9 0) (Some (localAt 13 9 5)) [ ImportBank.Comdirect, ran ]
            for sessions in [ [ older; newer ]; [ newer; older ] ] do
                Expect.equal (lastSuccessfulFetches sessions) [ ImportBank.Comdirect, localAt 13 9 5 ] "jüngster"
        }

        // banking-import-nqgt0: Consors bucht nichts, „Abruf“ nennt es nicht.
        test "Ein Lauf von Consors steht nicht unter Abruf" {
            let sessions = [ session (localAt 14 21 28) (Some (localAt 14 21 30)) [ ImportBank.Ing, ran; ImportBank.Consors, ran ] ]
            Expect.equal (lastSuccessfulFetches sessions) [ ImportBank.Ing, localAt 14 21 30 ] "nur die ING"
        }

        test "Ein späterer Fehlschlag ändert die Zeit nicht, ein übersprungener Lauf auch nicht" {
            let success = session (localAt 13 9 0) (Some (localAt 13 9 5)) [ ImportBank.Ing, ran ]
            let failed = session (localAt 14 10 0) (Some (localAt 14 10 1)) [ ImportBank.Ing, ranWithProblem ]
            let skipped = session (localAt 14 11 0) (Some (localAt 14 11 1)) [ ImportBank.Ing, BankSkipped NotSetUp ]
            Expect.equal (lastSuccessfulFetches [ failed; skipped; success ]) [ ImportBank.Ing, localAt 13 9 5 ] "letzter Erfolg"
        }

        test "Ohne Ende des Laufs gilt sein Start" {
            let running = session (localAt 14 16 42) None [ ImportBank.Ing, ran ]
            Expect.equal (fetchRows today (Success [ running ])) [ "ING", "heute 16:42" ] "Start"
        }

        test "Eine Bank ohne Erfolg steht nicht da; ohne Läufe oder ohne Antwort gibt es keine Zeile" {
            let onlyFailed = session (localAt 14 10 0) (Some (localAt 14 10 1)) [ ImportBank.Comdirect, ranWithProblem; ImportBank.Ing, ran ]
            Expect.equal (fetchRows today (Success [ onlyFailed ]) |> List.map fst) [ "ING" ] "nur ING"
            for history in [ Success []; NotAsked; Loading; Failure "Http error (500)" ] do
                Expect.isEmpty (fetchRows today history) $"{history}: keine Zeile"
        }

        test "Am Handy steht der jüngste Erfolg über alle Banken, ohne Abruf nichts" {
            let comdirect = session (localAt 13 9 0) (Some (localAt 13 9 5)) [ ImportBank.Comdirect, ran ]
            let ingRun = session (localAt 14 16 40) (Some (localAt 14 16 42)) [ ImportBank.Ing, ran ]
            Expect.equal (handyFetchText today (Success [ comdirect; ingRun ])) (Some "Abgerufen heute 16:42") "jüngster"
            Expect.equal (handyFetchText today (Success [ comdirect ])) (Some "Abgerufen gestern 09:05") "gestern"
            Expect.isNone (handyFetchText today (Success [])) "ohne Abruf"
            Expect.isNone (handyFetchText today (Failure "x")) "ohne Antwort"
        }
    ]

[<Tests>]
let clickTests =
    testList "Übersicht im Panel: Klicks in „Braucht dich“" [

        test "„Zu prüfen“ setzt den Chip, auch wenn er schon an ist" {
            let off = loadedModel (OneAccount giro) 3 0
            let fromOff, offCmd = updateWithCmd ShowOnlyNeedsReview off
            Expect.isTrue fromOff.OnlyNeedsReview "von aus"
            Expect.equal fromOff.Entries Loading "von aus: die Liste baut neu auf"
            Expect.contains (dispatched offCmd) (RunLoadEntriesPage 0) "von aus: Seite 0 lädt"
            let on = { off with OnlyNeedsReview = true }
            let after, cmd = updateWithCmd ShowOnlyNeedsReview on
            Expect.isTrue after.OnlyNeedsReview "bleibt an"
            Expect.equal after on "ohne Neuaufbau"
            Expect.isEmpty (dispatched cmd) "kein Neuladen"
        }

        test "„Ohne Kategorie“ setzt den Chip, auch wenn er schon an ist" {
            let off = loadedModel (OneAccount giro) 0 2
            let fromOff, offCmd = updateWithCmd ShowWithoutCategory off
            Expect.isTrue fromOff.Filters.WithoutCategory "von aus"
            Expect.equal fromOff.Entries Loading "von aus: die Liste baut neu auf"
            Expect.contains (dispatched offCmd) (RunLoadEntriesPage 0) "von aus: Seite 0 lädt"
            let on = { off with Filters = { off.Filters with WithoutCategory = true } }
            let after, cmd = updateWithCmd ShowWithoutCategory on
            Expect.isTrue after.Filters.WithoutCategory "bleibt an"
            Expect.equal after on "ohne Neuaufbau"
            Expect.isEmpty (dispatched cmd) "kein Neuladen"
        }

        test "Die Kontozeile wählt das Konto und lädt seine Monatssummen" {
            let all = loadedModel AllAccounts 0 0
            let after, cmd = updateWithCmd (SelectFilter (OneAccount ing)) all
            Expect.equal after.SelectedFilter (Some (OneAccount ing)) "Konto gewählt"
            Expect.contains (dispatched cmd) (LoadMonthFlow (Client.BerlinDate.today ())) "Monatssummen laden"
        }
    ]

[<Tests>]
let loadTests =
    testList "Übersicht im Panel: Monatssummen und Abrufläufe laden" [

        test "Mit den Kontoständen laden Monatssummen und Abrufläufe" {
            let _, cmd = updateWithCmd LoadBalances (fst (init ()))
            let sent = dispatched cmd
            Expect.contains sent (LoadMonthFlow (Client.BerlinDate.today ())) "Monatssummen"
            Expect.contains sent LoadSyncHistory "Abrufläufe"
        }

        test "Die Anfrage nennt das gewählte Konto und den Monatsersten des Berliner Tags" {
            Expect.equal (monthFlowQuery (OneAccount giro) (DateTime(2026, 1, 31))) { AccountId = Some giro; Scope = EveryAccount; Month = "2026-01-01" } "Konto"
            Expect.equal (monthFlowQuery AllAccounts (DateTime(2026, 12, 1))) { AccountId = None; Scope = OnlyBudgetAccounts; Month = "2026-12-01" } "alle im Budget"
        }

        test "Ohne gewähltes Konto fragt das Kassenbuch keine Monatssummen" {
            let model = fst (init ())
            let after, cmd = updateWithCmd (LoadMonthFlow today) model
            Expect.equal after model "unverändert"
            Expect.isEmpty cmd "kein Aufruf"
        }

        test "Sind die Konten da, laden die Monatssummen für das vorgewählte Konto" {
            let view = { Accounts = accounts; DefaultAccountId = Some giro }
            let started = update LoadAccounts (fst (init ()))
            let _, cmd = updateWithCmd (AccountsLoaded (started.AccountsGeneration, Ok view)) started
            Expect.contains (dispatched cmd) (LoadMonthFlow (Client.BerlinDate.today ())) "Monatssummen"
        }

        test "Geladene Summen bleiben bis zur Antwort stehen, eine Antwort auf einen älteren Start fällt weg" {
            let flowA = { Inflow = eur 1m; Outflow = eur -1m }
            let flowB = { Inflow = eur 2m; Outflow = eur -2m }
            let first = update (LoadMonthFlow today) (loadedModel (OneAccount giro) 0 0)
            Expect.equal first.MonthFlow Loading "erster Start"
            let shown = update (MonthFlowLoaded (first.MonthFlowGeneration, Ok flowA)) first
            let again = update (LoadMonthFlow today) shown
            Expect.equal again.MonthFlow (Success flowA) "bleibt stehen"
            let late = update (MonthFlowLoaded (first.MonthFlowGeneration, Ok flowB)) again
            Expect.equal late.MonthFlow (Success flowA) "alte Antwort fällt weg"
            let failed = update (MonthFlowLoaded (again.MonthFlowGeneration, Error "Http error (500)")) late
            Expect.equal failed.MonthFlow (Failure "Http error (500)") "Fehler der jüngsten Antwort"
        }

        test "Beim Kontowechsel zeigen die Kacheln bis zur Antwort nicht die Summen des alten Kontos" {
            // Review ledger-rd7gb: `SelectFilter` ließ `MonthFlow = Success` des alten Kontos stehen, bis die Antwort
            // kam, während der Kopf schon das neue Konto zeigte (Eingänge des Girokontos unter „Tagesgeld“).
            // GIVEN die Summen des Girokontos stehen; WHEN Roman auf Tagesgeld wechselt; THEN Platzhalter bis zur Antwort.
            let flowGiro = { Inflow = eur 1m; Outflow = eur -1m }
            let shown = { loadedModel (OneAccount giro) 0 0 with MonthFlow = Success flowGiro }
            let switched = update (SelectFilter (OneAccount ing)) shown
            Expect.equal switched.MonthFlow Loading "Tagesgeld lädt, die Summen des Girokontos sind weg"
            let toAll = update (SelectFilter AllAccounts) shown
            Expect.equal toAll.MonthFlow Loading "auch beim Wechsel auf „Alle Konten“"
            // intakt: dasselbe Konto noch einmal gewählt lädt nach und behält den Stand bis zur Antwort.
            let same = update (SelectFilter (OneAccount giro)) shown
            Expect.equal same.MonthFlow (Success flowGiro) "dasselbe Konto behält den Stand"
        }

        test "Scheitern die Abrufläufe, fehlt nur „Abruf“, eine ältere Antwort fällt weg" {
            let sessions = [ session (localAt 14 16 40) (Some (localAt 14 16 42)) [ ImportBank.Ing, ran ] ]
            let first = update LoadSyncHistory (fst (init ()))
            let second = update LoadSyncHistory first
            let stale = update (SyncHistoryLoaded (first.SyncHistoryGeneration, Ok sessions)) second
            Expect.equal stale.SyncHistory Loading "ältere Antwort fällt weg"
            let failed = update (SyncHistoryLoaded (second.SyncHistoryGeneration, Error "Http error (500)")) stale
            Expect.isEmpty (fetchRows today failed.SyncHistory) "kein Abschnitt"
            Expect.isNone (handyFetchText today failed.SyncHistory) "kein „Abgerufen“"
        }

        test "Geladene Abrufläufe bleiben beim Nachladen bis zur Antwort stehen" {
            let older = [ session (localAt 13 9 0) (Some (localAt 13 9 5)) [ ImportBank.Ing, ran ] ]
            let newer = [ session (localAt 14 16 40) (Some (localAt 14 16 42)) [ ImportBank.Ing, ran ] ]
            let first = update LoadSyncHistory (fst (init ()))
            Expect.equal first.SyncHistory Loading "erster Start"
            let shown = update (SyncHistoryLoaded (first.SyncHistoryGeneration, Ok older)) first
            let again = update LoadSyncHistory shown
            Expect.equal again.SyncHistory (Success older) "bleibt stehen"
            let answered = update (SyncHistoryLoaded (again.SyncHistoryGeneration, Ok newer)) again
            Expect.equal answered.SyncHistory (Success newer) "die neue Antwort ersetzt den Stand"
        }
    ]
