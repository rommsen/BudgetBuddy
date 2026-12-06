module AccountsLoadOrderTests

// Lade-Nummern für Konten, Stände und Lena-Farbe in Kassenbuch und Übersicht (ledger-dgf6p, Bestandsreview ledger
// 2026-12-05, Gruppe G1). Vorher trugen `AccountsLoaded` und `AccountsRefreshed` des Kassenbuchs, `AccountsLoaded`,
// `BalancesLoaded` und `LenaFlagLoaded` der Übersicht sowie `LenaFlagSettingsLoaded` des Kassenbuchs keine Nummer:
// eine späte Antwort eines älteren Ladens überschrieb frischere Konten oder Stände oder setzte die Konten auf Fehler.
// Die Antworten kommen aus den reinen Start-Funktionen (`startAccountsLoad`, `startAccountsRefresh`,
// `startLenaFlagLoad`, `Overview.State.startAccounts`), wie der echte Aufruf sie bindet.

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
      SettingsReturn = Overview }

let private freshLedger () = fst (Components.Ledger.State.init ())

let private update (msg: Msg) (model: Model) : Model * Elmish.Cmd<Msg> =
    let model', cmd, _ = Components.Ledger.State.update msg model
    model', cmd

let private accountGuid = Guid.Parse "0195e600-0000-7000-8000-0000000000a1"

/// Konten, an deren Namen man erkennt, aus welcher Antwort sie stammen.
let private accountsNamed (name: string) : LedgerAccountsView =
    { Accounts = [ { Id = accountGuid; Name = name; Kind = LedgerBankAccount; YnabAccountId = None; Closed = false } ]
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

        testCase "LoadAccounts, RefreshAccounts und LoadLenaFlagSettings starten wie ihre reine Start-Funktion" <| fun () ->
            let model = { freshLedger () with Accounts = Success (accountsNamed "alt"); LenaFlagColor = Failure "x" }
            Expect.equal (fst (update LoadAccounts model)) (fst (Components.Ledger.State.startAccountsLoad model)) "LoadAccounts"
            Expect.equal (fst (update RefreshAccounts model)) (fst (Components.Ledger.State.startAccountsRefresh model)) "RefreshAccounts"
            Expect.equal
                (fst (update LoadLenaFlagSettings model))
                (fst (Components.Ledger.State.startLenaFlagLoad model))
                "LoadLenaFlagSettings"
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
        // überschrieb die Farbe des jüngeren.
        testCase "Die Lena-Farbe der Übersicht kommt aus dem zuletzt gestarteten Betreten" <| fun () ->
            let today = DateTime(2026, 12, 5)
            let first = Components.Overview.State.beginEnter today Components.Overview.Types.init
            let second = Components.Overview.State.beginEnter today first
            let color (request: int) (name: string) =
                Components.Overview.Types.LenaFlagLoaded (request, Ok { SavedColor = Some name; SuggestedColor = None })
            let after =
                second
                |> Components.Overview.State.applyAnswer (color second.NotInYnabRequest "blue")
                |> Components.Overview.State.applyAnswer (color first.NotInYnabRequest "red")
            Expect.equal after.LenaFlagColor (Some "blue") "die jüngere Antwort bleibt"
    ]

// ============================================
// Aufzählung aller Reihenfolgen (Doktrin Punkt 20)
// ============================================

/// Wer lädt: zwei Starts im Kassenbuch (ein gemeinsamer Strang) und einer der Übersicht.
type private Source =
    | LedgerFirst
    | LedgerSecond
    | OverviewLoad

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

let private sources = [ LedgerFirst; LedgerSecond; OverviewLoad ]

/// Alle Reihenfolgen der drei Starts und ihrer Antworten, jede Antwort nach ihrem Start. Die Starts im Kassenbuch
/// sind unterscheidbar (Seitenaufruf, Neuladen), deshalb zählt auch ihre Folge.
let private stepOrders : Step list list =
    orderings [ for s in sources do yield Start s; yield Answer s ]
    |> List.filter (fun order ->
        sources |> List.forall (fun s -> List.findIndex ((=) (Start s)) order < List.findIndex ((=) (Answer s)) order))

let private resultCases : Map<Source, bool> list =
    [ for a in [ true; false ] do
        for b in [ true; false ] do
            for c in [ true; false ] do
                yield Map [ LedgerFirst, a; LedgerSecond, b; OverviewLoad, c ] ]

let private lateFailure (message: string) (shown: RemoteData<'a>) =
    match shown with
    | Success _ -> shown
    | _ -> Failure message

/// Das Orakel, hergeleitet aus der Regel, nicht aus dem Code: Im Kassenbuch zählt nur die Antwort auf den zuletzt
/// gestarteten Start, ein Erfolg setzt den Wert, ein Fehler gilt nur ohne geladenen Wert. Die Übersicht übernimmt
/// jede zählende Antwort des Kassenbuchs ebenso; ein Erfolg daraus macht ihr eigenes, vorher gestartetes Laden
/// überholt. Ihr eigenes Laden zählt sonst wie eine Antwort des Kassenbuchs. `ledgerStart` sagt, was ein Start im
/// Kassenbuch mit dem gezeigten Wert macht.
type private Oracle<'v> =
    { LedgerLatest: Source option
      Ledger: RemoteData<'v>
      OverviewValid: bool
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
            | Start OverviewLoad ->
                { state with
                    OverviewValid = true
                    Overview = match state.Overview with Success _ -> state.Overview | _ -> Loading }
            | Start source -> { state with LedgerLatest = Some source; Ledger = ledgerStart source state.Ledger }
            | Answer OverviewLoad when state.OverviewValid -> { state with Overview = apply state.Overview OverviewLoad }
            | Answer OverviewLoad -> state
            | Answer source when state.LedgerLatest = Some source ->
                { state with
                    Ledger = apply state.Ledger source
                    Overview = apply state.Overview source
                    OverviewValid = state.OverviewValid && not succeeds[source] }
            | Answer _ -> state)
        { LedgerLatest = None; Ledger = initial; OverviewValid = false; Overview = initial }

let private nameOf (source: Source) =
    match source with
    | LedgerFirst -> "Seitenaufruf"
    | LedgerSecond -> "Neuladen"
    | OverviewLoad -> "Übersicht"

let private resultOf (succeeds: Map<Source, bool>) (source: Source) (value: 'v) : Result<'v, string> =
    if succeeds[source] then Ok value else Error $"{source}"

[<Tests>]
let orderTests =
    testList "Reihenfolgen von Konten und Ständen in Kassenbuch und Übersicht (ledger-dgf6p)" [

        testCase "Konten: Kassenbuch und Übersicht zeigen die Antwort der zuletzt gestarteten gültigen Abfrage" <| fun () ->
            Expect.hasLength stepOrders 90 "90 zulässige Reihenfolgen"
            for initial in [ NotAsked; Success (accountsNamed "vorher") ] do
                for order in stepOrders do
                    for succeeds in resultCases do
                        let start = rootModel Ledger
                        let start = { start with Ledger = { start.Ledger with Accounts = initial }; Overview = { start.Overview with Accounts = initial } }
                        let final, _, _ =
                            order
                            |> List.fold
                                (fun (m: State.Model, ledgerAnswers: Map<Source, Result<LedgerAccountsView, string> -> Msg>, overviewAnswer) step ->
                                    match step with
                                    | Start LedgerFirst ->
                                        let started, answer = Components.Ledger.State.startAccountsLoad m.Ledger
                                        let m', _ = State.update (State.LedgerMsg LoadAccounts) m
                                        Expect.equal m'.Ledger.AccountsGeneration started.AccountsGeneration "Nummer wie `startAccountsLoad`"
                                        m', ledgerAnswers |> Map.add LedgerFirst answer, overviewAnswer
                                    | Start LedgerSecond ->
                                        let started, answer = Components.Ledger.State.startAccountsRefresh m.Ledger
                                        let m', _ = State.update (State.LedgerMsg RefreshAccounts) m
                                        Expect.equal m'.Ledger.AccountsGeneration started.AccountsGeneration "Nummer wie `startAccountsRefresh`"
                                        m', ledgerAnswers |> Map.add LedgerSecond answer, overviewAnswer
                                    | Start OverviewLoad ->
                                        let started, answers = Components.Overview.State.startAccounts m.Overview
                                        let m', _ = State.update (State.OverviewMsg Components.Overview.Types.SidebarNeedsAccounts) m
                                        Expect.equal m'.Overview.AccountsRequest started.AccountsRequest "Nummer wie `startAccounts`"
                                        m', ledgerAnswers, Some answers.Accounts
                                    | Answer OverviewLoad ->
                                        let answer = overviewAnswer |> Option.get
                                        let r = resultOf succeeds OverviewLoad (accountsNamed (nameOf OverviewLoad))
                                        fst (State.update (State.OverviewMsg (answer r)) m), ledgerAnswers, overviewAnswer
                                    | Answer source ->
                                        let r = resultOf succeeds source (accountsNamed (nameOf source))
                                        fst (State.update (State.LedgerMsg (ledgerAnswers[source] r)) m), ledgerAnswers, overviewAnswer)
                                (start, Map.empty, None)
                        let expected =
                            oracle
                                (fun source shown -> if source = LedgerFirst then Loading else shown)
                                (nameOf >> accountsNamed)
                                succeeds
                                initial
                                order
                        let label = $"{initial} {order} {succeeds |> Map.toList}"
                        Expect.equal final.Ledger.Accounts expected.Ledger $"{label}: Kassenbuch"
                        Expect.equal final.Overview.Accounts expected.Overview $"{label}: Übersicht"

        testCase "Stände: die Übersicht zeigt die Antwort der zuletzt gestarteten gültigen Abfrage" <| fun () ->
            let amountOf source =
                match source with
                | LedgerFirst -> 10m
                | LedgerSecond -> 20m
                | OverviewLoad -> 30m
            for initial in [ NotAsked; Success (balancesOf 5m) ] do
                for order in stepOrders do
                    for succeeds in resultCases do
                        let start = rootModel Ledger
                        let start = { start with Ledger = { start.Ledger with Balances = initial }; Overview = { start.Overview with Balances = initial } }
                        let final, _, _ =
                            order
                            |> List.fold
                                (fun (m: State.Model, generations: Map<Source, int>, overviewAnswer) step ->
                                    match step with
                                    | Start OverviewLoad ->
                                        let started, answers = Components.Overview.State.startAccounts m.Overview
                                        let m', _ = State.update (State.OverviewMsg Components.Overview.Types.SidebarNeedsAccounts) m
                                        Expect.equal m'.Overview.BalancesRequest started.BalancesRequest "Nummer wie `startAccounts`"
                                        m', generations, Some answers.Balances
                                    | Start source ->
                                        let m', _ = State.update (State.LedgerMsg LoadBalances) m
                                        m', generations |> Map.add source m'.Ledger.BalancesGeneration, overviewAnswer
                                    | Answer OverviewLoad ->
                                        let answer = overviewAnswer |> Option.get
                                        let r = resultOf succeeds OverviewLoad (balancesOf (amountOf OverviewLoad))
                                        fst (State.update (State.OverviewMsg (answer r)) m), generations, overviewAnswer
                                    | Answer source ->
                                        let r = resultOf succeeds source (balancesOf (amountOf source))
                                        fst (State.update (State.LedgerMsg (BalancesLoaded (generations[source], r))) m), generations, overviewAnswer)
                                (start, Map.empty, None)
                        let expected =
                            oracle
                                (fun _ shown -> match shown with Success _ -> shown | _ -> Loading)
                                (amountOf >> balancesOf)
                                succeeds
                                initial
                                order
                        let label = $"{initial} {order} {succeeds |> Map.toList}"
                        Expect.equal final.Ledger.Balances expected.Ledger $"{label}: Leiste"
                        Expect.equal final.Overview.Balances expected.Overview $"{label}: Übersicht"
    ]
