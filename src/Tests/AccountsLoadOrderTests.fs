module AccountsLoadOrderTests

// Lade-Nummern für Konten, Stände und Lena-Farbe in Kassenbuch und Übersicht (ledger-dgf6p, Bestandsreview ledger
// 2026-12-05, Gruppe G1). Vorher trugen `AccountsLoaded` und `AccountsRefreshed` des Kassenbuchs, `AccountsLoaded`,
// `BalancesLoaded` und `LenaFlagLoaded` der Übersicht sowie `LenaFlagSettingsLoaded` des Kassenbuchs keine Nummer:
// eine späte Antwort eines älteren Ladens überschrieb frischere Konten oder Stände oder setzte die Konten auf Fehler.
// Dass die Cmds aus `update` mit den Nummern nach dem Start antworten, belegen Tests, die den Cmd ausführen (der Proxy
// wirft unter .NET im Typinitialisierer, ohne zu senden, die Antwort kommt mit Fehler). Die übrigen Tests nehmen die
// Antworten aus den reinen Start-Funktionen (`startAccountsLoad`, `startAccountsRefresh`, `startLenaFlagLoad`) oder aus
// den Nummern im Modell nach dem Start (`Overview.State.accountsAnswers`).

open System
open Expecto
open Shared.Domain
open Types
open Components.Ledger.Types

let private rootModel (page: Page) : State.Model =
    let settingsModel, _ = Components.Settings.State.init ()
    let rulesModel, _ = Components.Rules.State.init ()
    let ledgerModel, _ = Components.Ledger.State.init ()
    { CurrentPage = page
      Feedback = None
      Pwa = Pwa.initialState
      Settings = settingsModel
      Fetch = Components.Fetch.Types.init
      Rules = rulesModel
      Ledger = ledgerModel
      Budget = Components.Budget.Types.init ()
      Overview = Components.Overview.Types.init
      Reports = Components.Reports.Types.initAt (System.DateTime(2026, 12, 1))
      Wealth = Components.Reports.WealthTypes.initAt (System.DateTime(2026, 12, 1))
      Factsheets = Components.Factsheets.Types.initAt (System.DateTime(2026, 12, 1))
      SettingsReturn = Overview; Linking = State.noLinking }

let private freshLedger () = fst (Components.Ledger.State.init ())

let private update (msg: Msg) (model: Model) : Model * Elmish.Cmd<Msg> =
    let model', cmd, _ = Components.Ledger.State.update msg model
    model', cmd

let private accountGuid = Guid.Parse "0195e600-0000-7000-8000-0000000000a1"

/// Konten, an deren Namen man erkennt, aus welcher Antwort sie stammen.
let private accountsNamed (name: string) : LedgerAccountsView =
    { Accounts = [ { Id = accountGuid; Name = name; Kind = LedgerBankAccount; OnBudget = true; YnabAccountId = None; Closed = false } ]
      DefaultAccountId = None }

let private balancesOf (amount: decimal) : LedgerAccountBalanceView list =
    [ { AccountId = accountGuid; Balance = { Amount = amount; Currency = "EUR" } } ]

// ============================================
// Kassenbuch: Konten und Lena-Farbe
// ============================================

[<Tests>]
let ledgerAccountsTests =
    testList "Lade-Nummer der Konten im Kassenbuch" [

        // Regression ledger-dgf6p: ein spät scheiterndes `LoadAccounts` setzte `Accounts = Failure` über die
        // erfolgreiche Antwort des späteren `RefreshAccounts`.
        testCase "Ein spätes Scheitern des Seitenaufrufs ersetzt die Konten des späteren Neuladens nicht" <| fun () ->
            let loading, loadAnswer = Components.Ledger.State.startAccountsLoad (freshLedger ())
            let refreshing, refreshAnswer = Components.Ledger.State.startAccountsRefresh loading
            let refreshed, _ = update (refreshAnswer (Ok (accountsNamed "neu"))) refreshing
            let late, _ = update (loadAnswer (Error "Http error (0)")) refreshed
            Expect.equal late.Accounts (Success (accountsNamed "neu")) "die Konten des Neuladens bleiben"

        // Regression ledger-dgf6p: ein spätes `AccountsLoaded (Ok …)` rief `rebuildEntries` auf, obwohl
        // `RefreshAccounts` schon geantwortet hatte.
        testCase "Ein später Erfolg des Seitenaufrufs ersetzt die Konten nicht und baut die Liste nicht neu auf" <| fun () ->
            let loading, loadAnswer = Components.Ledger.State.startAccountsLoad (freshLedger ())
            let refreshing, refreshAnswer = Components.Ledger.State.startAccountsRefresh loading
            let refreshed, _ = update (refreshAnswer (Ok (accountsNamed "neu"))) refreshing
            let late, cmd = update (loadAnswer (Ok (accountsNamed "alt"))) refreshed
            Expect.equal late refreshed "nichts ändert sich"
            Expect.isEmpty cmd "kein Neuaufbau"

        testCase "Ein einzelnes Laden setzt die Konten, sein Scheitern ohne geladenen Stand zeigt den Fehler" <| fun () ->
            let loading, answer = Components.Ledger.State.startAccountsLoad (freshLedger ())
            Expect.equal loading.Accounts Loading "lädt"
            let loaded, _ = update (answer (Ok (accountsNamed "Giro"))) loading
            Expect.equal loaded.Accounts (Success (accountsNamed "Giro")) "geladen"
            let failed, _ = update (answer (Error "weg")) loading
            Expect.equal failed.Accounts (Failure "weg") "Fehler"

        testCase "Das Neuladen lässt geladene Konten bis zur Antwort stehen, sein Scheitern auch danach" <| fun () ->
            let shown = { freshLedger () with Accounts = Success (accountsNamed "alt") }
            let refreshing, answer = Components.Ledger.State.startAccountsRefresh shown
            Expect.equal refreshing.Accounts shown.Accounts "bleibt beim Start"
            let failed, _ = update (answer (Error "weg")) refreshing
            Expect.equal failed.Accounts shown.Accounts "bleibt nach dem Fehler"

        // Die Antwort kommt aus dem Cmd, den `update` baut (Review-Fund zu ledger-dgf6p): der Proxy wirft unter .NET im
        // Typinitialisierer, ohne zu senden, und der Cmd schickt die Antwort mit Fehler. Die Nummern im Modell stehen
        // nicht auf dem Startwert, damit eine Antwort mit der Nummer vor dem Start auffällt.
        testCase "LoadAccounts, RefreshAccounts und LoadLenaFlagSettings starten wie ihre reine Start-Funktion, die Antwort aus dem Cmd trägt deren Nummer" <| fun () ->
            let model =
                { freshLedger () with
                    Accounts = Success (accountsNamed "alt")
                    AccountsGeneration = 4
                    LenaFlagColor = Failure "x"
                    LenaFlagGeneration = 7 }
            let accountsAnswer msg =
                match msg with
                | AccountsLoaded (_, Error e)
                | AccountsRefreshed (_, Error e) -> Some (msg, e)
                | _ -> None
            for msg, (started: Model, answer) in
                [ LoadAccounts, Components.Ledger.State.startAccountsLoad model
                  RefreshAccounts, Components.Ledger.State.startAccountsRefresh model ] do
                let m, cmd = update msg model
                Expect.equal m started $"{msg}: Modell wie die Start-Funktion"
                let sent, error = Tests.CmdTiming.firstMatching 3000 accountsAnswer cmd
                Expect.equal sent (answer (Error error)) $"{msg}: die Antwort aus dem Cmd"
            let started, answer = Components.Ledger.State.startLenaFlagLoad model
            let m, cmd = update LoadLenaFlagSettings model
            Expect.equal m started "LoadLenaFlagSettings: Modell wie die Start-Funktion"
            let sent, error =
                cmd
                |> Tests.CmdTiming.firstMatching 3000 (fun msg ->
                    match msg with
                    | LenaFlagSettingsLoaded (_, Error e) -> Some (msg, e)
                    | _ -> None)
            Expect.equal sent (answer (Error error)) "LoadLenaFlagSettings: die Antwort aus dem Cmd"
    ]

[<Tests>]
let ledgerLenaFlagTests =
    testList "Lade-Nummer der Lena-Farbe im Kassenbuch" [

        // Regression ledger-dgf6p: `LenaFlagSettingsLoaded` trug keine Nummer, die Antwort eines älteren Ladens
        // überschrieb die Farbe des jüngeren.
        testCase "Eine späte Antwort eines älteren Ladens ersetzt die Farbe des jüngeren nicht" <| fun () ->
            for late in [ Ok { SavedColor = Some "red"; SuggestedColor = None }; Error "Http error (0)" ] do
                let first, firstAnswer = Components.Ledger.State.startLenaFlagLoad (freshLedger ())
                let second, secondAnswer = Components.Ledger.State.startLenaFlagLoad first
                let answered, _ = update (secondAnswer (Ok { SavedColor = Some "blue"; SuggestedColor = None })) second
                let after, _ = update (firstAnswer late) answered
                Expect.equal after.LenaFlagColor (Success (Some "blue")) $"{late}"

        testCase "Ein einzelnes Laden setzt die Farbe, sein Scheitern ohne Farbe merkt den Fehler" <| fun () ->
            let loading, answer = Components.Ledger.State.startLenaFlagLoad (freshLedger ())
            Expect.equal loading.LenaFlagColor Loading "lädt"
            let loaded, _ = update (answer (Ok { SavedColor = Some "blue"; SuggestedColor = None })) loading
            Expect.equal loaded.LenaFlagColor (Success (Some "blue")) "geladen"
            let failed, _ = update (answer (Error "weg")) loading
            Expect.equal failed.LenaFlagColor (Failure "weg") "Fehler"
    ]

// ============================================
// Übersicht: Konten, Stände, Lena-Farbe
// ============================================

/// Die Nummer einer Antwort aus einem Cmd der Übersicht.
let private accountsRequest (msg: Components.Overview.Types.Msg) =
    match msg with
    | Components.Overview.Types.AccountsLoaded (request, _) -> Some request
    | _ -> None

let private balancesRequest (msg: Components.Overview.Types.Msg) =
    match msg with
    | Components.Overview.Types.BalancesLoaded (request, _) -> Some request
    | _ -> None

let private lenaRequest (msg: Components.Overview.Types.Msg) =
    match msg with
    | Components.Overview.Types.LenaFlagLoaded (request, _) -> Some request
    | _ -> None

[<Tests>]
let overviewTests =
    testList "Anfrage-Nummern der Übersicht für Konten, Stände und Lena-Farbe" [

        // Regression ledger-dgf6p: die Antwort eines Übersichts-Ladens, das vor dem Neuladen im Kassenbuch begann,
        // überschrieb die frischeren Konten und Stände, die `syncNavAccounts` gesetzt hatte.
        testCase "Eine späte Antwort der Übersicht überschreibt die frischeren Konten und Stände aus dem Kassenbuch nicht" <| fun () ->
            let root = rootModel Ledger
            let overviewStarted, answers = Components.Overview.State.startAccounts root.Overview
            let m, _ = State.update (State.OverviewMsg Components.Overview.Types.SidebarNeedsAccounts) root
            Expect.equal m.Overview overviewStarted "die Übersicht startet wie `startAccounts`"
            let _, accountsAnswer = Components.Ledger.State.startAccountsRefresh m.Ledger
            let m, _ = State.update (State.LedgerMsg RefreshAccounts) m
            let m, _ = State.update (State.LedgerMsg (accountsAnswer (Ok (accountsNamed "neu")))) m
            let m, _ = State.update (State.LedgerMsg LoadBalances) m
            let m, _ = State.update (State.LedgerMsg (BalancesLoaded (m.Ledger.BalancesGeneration, Ok (balancesOf 20m)))) m
            let m, _ = State.update (State.OverviewMsg (answers.Accounts (Ok (accountsNamed "alt")))) m
            let m, _ = State.update (State.OverviewMsg (answers.Balances (Ok (balancesOf 10m)))) m
            Expect.equal m.Overview.Accounts (Success (accountsNamed "neu")) "Konten"
            Expect.equal m.Overview.Balances (Success (balancesOf 20m)) "Stände"

        testCase "Ein einzelnes Laden der Übersicht setzt Konten und Stände, ohne Stand gilt der Fehler" <| fun () ->
            let started, answers = Components.Overview.State.startAccounts Components.Overview.Types.init
            let loaded =
                started
                |> Components.Overview.State.applyAnswer (answers.Accounts (Ok (accountsNamed "Giro")))
                |> Components.Overview.State.applyAnswer (answers.Balances (Ok (balancesOf 5m)))
            Expect.equal loaded.Accounts (Success (accountsNamed "Giro")) "Konten"
            Expect.equal loaded.Balances (Success (balancesOf 5m)) "Stände"
            let failed =
                started
                |> Components.Overview.State.applyAnswer (answers.Accounts (Error "weg"))
                |> Components.Overview.State.applyAnswer (answers.Balances (Error "weg"))
            Expect.equal failed.Accounts (Failure "weg") "Konten"
            Expect.equal failed.Balances (Failure "weg") "Stände"

        testCase "Von zwei Ladevorgängen der Übersicht zählt nur der zweite" <| fun () ->
            let first, firstAnswers = Components.Overview.State.startAccounts Components.Overview.Types.init
            let second, secondAnswers = Components.Overview.State.startAccounts first
            let after =
                second
                |> Components.Overview.State.applyAnswer (secondAnswers.Accounts (Ok (accountsNamed "neu")))
                |> Components.Overview.State.applyAnswer (firstAnswers.Accounts (Ok (accountsNamed "alt")))
                |> Components.Overview.State.applyAnswer (secondAnswers.Balances (Ok (balancesOf 20m)))
                |> Components.Overview.State.applyAnswer (firstAnswers.Balances (Error "weg"))
            Expect.equal after.Accounts (Success (accountsNamed "neu")) "Konten"
            Expect.equal after.Balances (Success (balancesOf 20m)) "Stände"

        // Regression ledger-dgf6p: `LenaFlagLoaded` trug keine Nummer, eine späte Antwort eines früheren Betretens
        // überschrieb die Farbe des jüngeren. Die Nummer kommt aus dem Cmd des echten `Entered`, die Farbe setzt der Test.
        testCase "Die Lena-Farbe der Übersicht kommt aus dem zuletzt gestarteten Betreten" <| fun () ->
            let today = DateTime(2026, 12, 5)
            let enter (model: Components.Overview.Types.Model) =
                let entered, cmd = Components.Overview.State.update (Components.Overview.Types.Entered today) model
                let request = Tests.CmdTiming.firstMatching 3000 lenaRequest cmd
                entered, fun (name: string) -> Components.Overview.Types.LenaFlagLoaded (request, Ok { SavedColor = Some name; SuggestedColor = None })
            let first, firstColor = enter Components.Overview.Types.init
            let second, secondColor = enter first
            let after, _ = Components.Overview.State.update (secondColor "blue") second
            let after, _ = Components.Overview.State.update (firstColor "red") after
            Expect.equal after.LenaFlagColor (Some "blue") "die jüngere Antwort bleibt"

        // Die Antworten kommen aus dem Cmd, den `update` baut (Review-Fund zu ledger-dgf6p): der Proxy wirft unter .NET im
        // Typinitialisierer, ohne zu senden, und der Cmd schickt die Antwort mit Fehler. Jede Nummer im Modell hat einen
        // eigenen Wert, damit eine Antwort mit der Nummer vor dem Start oder eines anderen Strangs auffällt.
        testCase "Konten, Stände und Lena-Farbe antworten aus dem Cmd mit den Nummern nach dem Start" <| fun () ->
            let model =
                { Components.Overview.Types.init with
                    MonthRequest = 11
                    RecentRequest = 12
                    TodoSourcesRequest = 13
                    AccountsRequest = 14
                    BalancesRequest = 15
                    PinsRead = 16 }
            let today = DateTime(2026, 12, 5)
            let sidebar, sidebarCmd = Components.Overview.State.update Components.Overview.Types.SidebarNeedsAccounts model
            let entered, enterCmd = Components.Overview.State.update (Components.Overview.Types.Entered today) model
            let reloaded, reloadCmd = Components.Overview.State.update Components.Overview.Types.ReloadRequested model
            Expect.equal sidebar (fst (Components.Overview.State.startAccounts model)) "SidebarNeedsAccounts wie `startAccounts`"
            for name, (started: Components.Overview.Types.Model), cmd, withLena in
                [ "SidebarNeedsAccounts", sidebar, sidebarCmd, false
                  "Entered", entered, enterCmd, true
                  "ReloadRequested", reloaded, reloadCmd, true ] do
                Expect.equal started.AccountsRequest 15 $"{name}: neue Konten-Nummer"
                Expect.equal started.BalancesRequest 16 $"{name}: neue Stände-Nummer"
                Expect.equal (Tests.CmdTiming.firstMatching 3000 accountsRequest cmd) 15 $"{name}: Konten antworten mit der neuen Nummer"
                Expect.equal (Tests.CmdTiming.firstMatching 3000 balancesRequest cmd) 16 $"{name}: Stände antworten mit der neuen Nummer"
                if withLena then
                    Expect.equal started.TodoSourcesRequest 14 $"{name}: neue Nummer der Zu-tun-Quellen"
                    Expect.equal (Tests.CmdTiming.firstMatching 3000 lenaRequest cmd) 14 $"{name}: Lena-Farbe mit der Nummer der Zu-tun-Quellen"
    ]

// ============================================
// Aufzählung aller Reihenfolgen (Doktrin Punkt 20)
// ============================================

/// Wer lädt: zwei Starts im Kassenbuch (ein gemeinsamer Strang) und zwei der Übersicht (ein gemeinsamer Strang), über
/// die Seitenleiste und über das Betreten.
type private Source =
    | LedgerFirst
    | LedgerSecond
    | OverviewSidebar
    | OverviewEnter

type private Step =
    | Start of Source
    | Answer of Source

let rec private orderings (xs: 'a list) : 'a list list =
    match xs with
    | [] -> [ [] ]
    | _ ->
        xs
        |> List.indexed
        |> List.collect (fun (i, x) ->
            let rest = xs |> List.indexed |> List.filter (fun (j, _) -> j <> i) |> List.map snd
            orderings rest |> List.map (fun p -> x :: p))

let private sources = [ LedgerFirst; LedgerSecond; OverviewSidebar; OverviewEnter ]

let private isOverview (source: Source) = source = OverviewSidebar || source = OverviewEnter

/// Alle Reihenfolgen der vier Starts und ihrer Antworten, jede Antwort nach ihrem Start. Die Starts sind unterscheidbar
/// (Seitenaufruf, Neuladen, Seitenleiste, Betreten), deshalb zählt auch ihre Folge.
let private stepOrders : Step list list =
    orderings [ for s in sources do yield Start s; yield Answer s ]
    |> List.filter (fun order ->
        sources |> List.forall (fun s -> List.findIndex ((=) (Start s)) order < List.findIndex ((=) (Answer s)) order))

let private resultCases : Map<Source, bool> list =
    [ for a in [ true; false ] do
        for b in [ true; false ] do
            for c in [ true; false ] do
                for d in [ true; false ] do
                    yield Map [ LedgerFirst, a; LedgerSecond, b; OverviewSidebar, c; OverviewEnter, d ] ]

let private lateFailure (message: string) (shown: RemoteData<'a>) =
    match shown with
    | Success _ -> shown
    | _ -> Failure message

/// Das Orakel, hergeleitet aus der Regel, nicht aus dem Code: Im Kassenbuch zählt nur die Antwort auf den zuletzt
/// gestarteten Start, ein Erfolg setzt den Wert, ein Fehler gilt nur ohne geladenen Wert. Die Übersicht übernimmt
/// jede zählende Antwort des Kassenbuchs ebenso; ein Erfolg daraus macht ihr eigenes, vorher gestartetes Laden
/// überholt. Von ihrem eigenen Laden zählt nur das zuletzt gestartete, sonst wie eine Antwort des Kassenbuchs.
/// `ledgerStart` sagt, was ein Start im Kassenbuch mit dem gezeigten Wert macht.
type private Oracle<'v> =
    { LedgerLatest: Source option
      Ledger: RemoteData<'v>
      OverviewLatest: Source option
      Overview: RemoteData<'v> }

let private oracle
    (ledgerStart: Source -> RemoteData<'v> -> RemoteData<'v>)
    (value: Source -> 'v)
    (succeeds: Map<Source, bool>)
    (initial: RemoteData<'v>)
    (order: Step list)
    : Oracle<'v> =
    let apply (shown: RemoteData<'v>) (source: Source) =
        if succeeds[source] then Success (value source) else lateFailure $"{source}" shown
    order
    |> List.fold
        (fun state step ->
            match step with
            | Start source when isOverview source ->
                { state with
                    OverviewLatest = Some source
                    Overview = match state.Overview with Success _ -> state.Overview | _ -> Loading }
            | Start source -> { state with LedgerLatest = Some source; Ledger = ledgerStart source state.Ledger }
            | Answer source when isOverview source && state.OverviewLatest = Some source ->
                { state with Overview = apply state.Overview source }
            | Answer source when isOverview source -> state
            | Answer source when state.LedgerLatest = Some source ->
                { state with
                    Ledger = apply state.Ledger source
                    Overview = apply state.Overview source
                    OverviewLatest = if succeeds[source] then None else state.OverviewLatest }
            | Answer _ -> state)
        { LedgerLatest = None; Ledger = initial; OverviewLatest = None; Overview = initial }

let private nameOf (source: Source) =
    match source with
    | LedgerFirst -> "Seitenaufruf"
    | LedgerSecond -> "Neuladen"
    | OverviewSidebar -> "Seitenleiste"
    | OverviewEnter -> "Betreten"

let private resultOf (succeeds: Map<Source, bool>) (source: Source) (value: 'v) : Result<'v, string> =
    if succeeds[source] then Ok value else Error $"{source}"

let private enterToday = DateTime(2026, 12, 5)

/// Startet das Laden der Übersicht über das echte `update` der Wurzel und gibt die Antworten zurück, gebunden an die
/// Nummern im Modell nach dem Start. Dass der Cmd mit genau diesen Nummern antwortet, belegt der Test „Konten, Stände
/// und Lena-Farbe antworten aus dem Cmd mit den Nummern nach dem Start“.
let private startOverview (source: Source) (m: State.Model) : State.Model * Components.Overview.State.AccountsAnswers =
    let msg =
        match source with
        | OverviewSidebar -> Components.Overview.Types.SidebarNeedsAccounts
        | _ -> Components.Overview.Types.Entered enterToday
    let m', _ = State.update (State.OverviewMsg msg) m
    m', Components.Overview.State.accountsAnswers m'.Overview

/// Prüft ohne teure Beschriftung je Fall; die Beschriftung entsteht erst bei einer Abweichung.
let private expectSame (actual: 'v) (expected: 'v) (label: unit -> string) =
    if actual <> expected then failtest $"{label ()}: erwartet {expected}, war {actual}"

[<Tests>]
let orderTests =
    testList "Reihenfolgen von Konten und Ständen in Kassenbuch und Übersicht (ledger-dgf6p)" [

        testCase "Konten: Kassenbuch und Übersicht zeigen die Antwort der zuletzt gestarteten gültigen Abfrage" <| fun () ->
            Expect.hasLength stepOrders 2520 "2520 zulässige Reihenfolgen"
            for initial in [ NotAsked; Success (accountsNamed "vorher") ] do
                for order in stepOrders do
                    for succeeds in resultCases do
                        let start = rootModel Ledger
                        let start = { start with Ledger = { start.Ledger with Accounts = initial }; Overview = { start.Overview with Accounts = initial } }
                        let final, _ =
                            order
                            |> List.fold
                                (fun (m: State.Model, answers: Map<Source, Result<LedgerAccountsView, string> -> State.Msg>) step ->
                                    match step with
                                    | Start LedgerFirst ->
                                        let started, answer = Components.Ledger.State.startAccountsLoad m.Ledger
                                        let m', _ = State.update (State.LedgerMsg LoadAccounts) m
                                        expectSame m'.Ledger.AccountsGeneration started.AccountsGeneration (fun () -> "Nummer wie `startAccountsLoad`")
                                        m', answers |> Map.add LedgerFirst (answer >> State.LedgerMsg)
                                    | Start LedgerSecond ->
                                        let started, answer = Components.Ledger.State.startAccountsRefresh m.Ledger
                                        let m', _ = State.update (State.LedgerMsg RefreshAccounts) m
                                        expectSame m'.Ledger.AccountsGeneration started.AccountsGeneration (fun () -> "Nummer wie `startAccountsRefresh`")
                                        m', answers |> Map.add LedgerSecond (answer >> State.LedgerMsg)
                                    | Start source ->
                                        let m', started = startOverview source m
                                        m', answers |> Map.add source (started.Accounts >> State.OverviewMsg)
                                    | Answer source ->
                                        let r = resultOf succeeds source (accountsNamed (nameOf source))
                                        fst (State.update (answers[source] r) m), answers)
                                (start, Map.empty)
                        let expected =
                            oracle
                                (fun source shown -> if source = LedgerFirst then Loading else shown)
                                (nameOf >> accountsNamed)
                                succeeds
                                initial
                                order
                        let label () = $"{initial} {order} {succeeds |> Map.toList}"
                        expectSame final.Ledger.Accounts expected.Ledger (fun () -> $"{label ()}: Kassenbuch")
                        expectSame final.Overview.Accounts expected.Overview (fun () -> $"{label ()}: Übersicht")

        testCase "Stände: die Übersicht zeigt die Antwort der zuletzt gestarteten gültigen Abfrage" <| fun () ->
            let amountOf source =
                match source with
                | LedgerFirst -> 10m
                | LedgerSecond -> 20m
                | OverviewSidebar -> 30m
                | OverviewEnter -> 40m
            for initial in [ NotAsked; Success (balancesOf 5m) ] do
                for order in stepOrders do
                    for succeeds in resultCases do
                        let start = rootModel Ledger
                        let start = { start with Ledger = { start.Ledger with Balances = initial }; Overview = { start.Overview with Balances = initial } }
                        let final, _ =
                            order
                            |> List.fold
                                (fun (m: State.Model, answers: Map<Source, Result<LedgerAccountBalanceView list, string> -> State.Msg>) step ->
                                    match step with
                                    | Start source when isOverview source ->
                                        let m', started = startOverview source m
                                        m', answers |> Map.add source (started.Balances >> State.OverviewMsg)
                                    | Start source ->
                                        let m', _ = State.update (State.LedgerMsg LoadBalances) m
                                        let generation = m'.Ledger.BalancesGeneration
                                        m', answers |> Map.add source (fun r -> State.LedgerMsg (BalancesLoaded (generation, r)))
                                    | Answer source ->
                                        let r = resultOf succeeds source (balancesOf (amountOf source))
                                        fst (State.update (answers[source] r) m), answers)
                                (start, Map.empty)
                        let expected =
                            oracle
                                (fun _ shown -> match shown with Success _ -> shown | _ -> Loading)
                                (amountOf >> balancesOf)
                                succeeds
                                initial
                                order
                        let label () = $"{initial} {order} {succeeds |> Map.toList}"
                        expectSame final.Ledger.Balances expected.Ledger (fun () -> $"{label ()}: Leiste")
                        expectSame final.Overview.Balances expected.Overview (fun () -> $"{label ()}: Übersicht")
    ]
