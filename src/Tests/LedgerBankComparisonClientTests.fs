module LedgerBankComparisonClientTests

// Der Bankvergleich im Kassenbuch (ledger-j7ke3, ADR 0114 Punkt 5): welcher Zustand im Kopf steht, mit welchen Texten
// und Vorzeichen, welche Konten in der Seitenleiste „weicht ab“ tragen, und wie der Vergleich mit den Kontoständen lädt.
// Die View ruft nur diese reinen Funktionen auf (Test-Doktrin Punkt 1); das Gerenderte belegt der Layout-Sweep.

open System
open Expecto
open Shared.Domain
open Types
open Components.Ledger.Types
open Components.Ledger.State
open Components.Ledger.View
open Client.DesignSystem

let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }

let private giro = Guid.Parse "0195cc00-0000-7000-8000-00000000a001"
let private ing = Guid.Parse "0195cc00-0000-7000-8000-00000000a002"
let private bar = Guid.Parse "0195cc00-0000-7000-8000-00000000a003"

// Die Tests laufen mit TZ=Europe/Berlin (`src/Tests/Main.fs`); der Zeitpunkt kommt vom Server in UTC.
let private today = DateTime(2026, 12, 10, 9, 0, 0, DateTimeKind.Local)
let private observedToday = DateTime(2026, 12, 10, 21, 30, 0, DateTimeKind.Local).ToUniversalTime()

let private comparison (accountId: Guid) (bank: decimal) (confirmed: decimal) (pending: decimal) : BankComparisonView =
    { AccountId = accountId
      ConfirmedBalance = eur confirmed
      NotYetAtBank = eur pending
      BankBalance = eur bank
      BankBalanceObservedAt = observedToday
      Difference = eur (bank - confirmed) }

let private loaded = Success [ comparison giro 3237.67m 3225.27m -45m; comparison ing 1000m 1000m 0m ]

let private update msg model =
    let m, _, _ = Components.Ledger.State.update msg model
    m

let private freshModel () = fst (Components.Ledger.State.init ())

[<Tests>]
let displayTests =
    testList "Bankvergleich im Kopf" [

        test "Differenz 0: „Bank stimmt“ mit dem Zeitpunkt des Bankstands" {
            Expect.equal
                (bankComparisonDisplay today loaded (Some (OneAccount ing)))
                (Some (BankMatches "Bank stimmt · heute 21:30"))
                "passt"
        }

        test "Differenz ungleich 0: Abweichung mit Vorzeichen und die drei Zeilen in der Reihenfolge der Skizze" {
            let expected : Card.BankComparisonRow list =
                [ { Label = "Bank, heute 21:30"; Value = "3.237,67 €"; ValueColor = Tokens.Colors.textPrimary }
                  { Label = "Bestätigt"; Value = "3.225,27 €"; ValueColor = Tokens.Colors.textPrimary }
                  { Label = "Noch nicht bei der Bank"; Value = "-45,00 €"; ValueColor = Tokens.Colors.textSecondary } ]
            Expect.equal
                (bankComparisonDisplay today loaded (Some (OneAccount giro)))
                (Some (BankDiffers ("Weicht um +12,40 € von der Bank ab", expected)))
                "weicht ab"
        }

        // Entscheidung Roman (2026-12-10): „Bank, …“ und „Bestätigt“ sind Kontostände und folgen §2 wie Kopf und
        // Seitenleiste, „Noch nicht bei der Bank“ bleibt gedämpft, auch im Minus.
        test "Negative Stände von Bank und Bestätigt stehen rot, „Noch nicht bei der Bank“ bleibt gedämpft" {
            let negative = Success [ comparison giro -312.4m -292.4m -20m ]
            match bankComparisonDisplay today negative (Some (OneAccount giro)) with
            | Some (BankDiffers (_, rows)) ->
                Expect.equal
                    (rows |> List.map (fun r -> r.Label, r.Value, r.ValueColor))
                    [ "Bank, heute 21:30", "-312,40 €", Tokens.Colors.error
                      "Bestätigt", "-292,40 €", Tokens.Colors.error
                      "Noch nicht bei der Bank", "-20,00 €", Tokens.Colors.textSecondary ]
                    "Farben nach §2"
            | other -> failtest $"Abweichung erwartet, war {other}"
        }

        test "Eine negative Differenz trägt ein Minus" {
            let below = Success [ comparison giro 100m 112.4m 0m ]
            match bankComparisonDisplay today below (Some (OneAccount giro)) with
            | Some (BankDiffers (headline, _)) -> Expect.equal headline "Weicht um -12,40 € von der Bank ab" "Minus"
            | other -> failtest $"Abweichung erwartet, war {other}"
        }

        test "Eine Differenz unter einem halben Cent gilt als passend, ab einem halben Cent als Abweichung" {
            let withDifference (amount: decimal) = Success [ { comparison giro 10m 10m 0m with Difference = eur amount } ]
            match bankComparisonDisplay today (withDifference 0.004m) (Some (OneAccount giro)) with
            | Some (BankMatches _) -> ()
            | other -> failtest $"„Bank stimmt“ bei 0,004 € erwartet, war {other}"
            match bankComparisonDisplay today (withDifference 0.005m) (Some (OneAccount giro)) with
            | Some (BankDiffers (headline, _)) -> Expect.equal headline "Weicht um +0,01 € von der Bank ab" "kaufmännisch auf"
            | other -> failtest $"Abweichung bei 0,005 € erwartet, war {other}"
            Expect.equal (deviatingAccountIds Set.empty (withDifference 0.005m)) (Set.ofList [ giro ]) "auch in der Seitenleiste"
        }

        test "Der Zeitpunkt steht wie „Gespiegelt …“: gestern oder mit Datum" {
            let at (observed: DateTime) =
                Success [ { comparison giro 1m 1m 0m with BankBalanceObservedAt = observed.ToUniversalTime() } ]
            Expect.equal
                (bankComparisonDisplay today (at (DateTime(2026, 12, 9, 7, 5, 0, DateTimeKind.Local))) (Some (OneAccount giro)))
                (Some (BankMatches "Bank stimmt · gestern 07:05"))
                "gestern"
            Expect.equal
                (bankComparisonDisplay today (at (DateTime(2026, 12, 3, 18, 0, 0, DateTimeKind.Local))) (Some (OneAccount giro)))
                (Some (BankMatches "Bank stimmt · 03.12. 18:00"))
                "Datum"
        }

        test "„Alle Konten“, ein Konto ohne Bankstand und ein nicht geladener Vergleich zeigen nichts" {
            Expect.isNone (bankComparisonDisplay today loaded (Some AllAccounts)) "Alle Konten"
            Expect.isNone (bankComparisonDisplay today loaded (Some (OneAccount bar))) "ohne Bankstand"
            Expect.isNone (bankComparisonDisplay today loaded None) "kein Filter"
            Expect.isNone (bankComparisonDisplay today Loading (Some (OneAccount giro))) "lädt"
            Expect.isNone (bankComparisonDisplay today (Failure "Http error (500)") (Some (OneAccount giro))) "gescheitert"
        }
    ]

[<Tests>]
let sidebarTests =
    testList "Bankvergleich in der Seitenleiste" [

        test "„weicht ab“ nur an Konten mit Differenz ungleich 0" {
            Expect.equal (deviatingAccountIds Set.empty loaded) (Set.ofList [ giro ]) "nur das Girokonto"
            Expect.equal (deviatingAccountIds Set.empty (Failure "x")) Set.empty "ohne Vergleich keins"
        }

        test "Ein abweichendes Konto trägt „weicht ab“, ein passendes und „Alle im Budget“ keinen Hinweis" {
            let deviating = deviatingAccountIds Set.empty loaded
            Expect.equal (sidebarAccountHint deviating Map.empty (OneAccount giro)) (Some "weicht ab") "weicht ab"
            Expect.isNone (sidebarAccountHint deviating Map.empty (OneAccount ing)) "passt"
            Expect.isNone (sidebarAccountHint deviating Map.empty (OneAccount bar)) "ohne Bankstand"
            Expect.isNone (sidebarAccountHint deviating Map.empty AllAccounts) "Alle im Budget"
        }
    ]

let private updateWithCmd msg model =
    let m, cmd, _ = Components.Ledger.State.update msg model
    m, cmd

/// Sammelt die Nachrichten eines Cmd ein (nur `Cmd.ofMsg`/`Cmd.batch`; die Proxy-Aufrufe liegen hinter Lambdas).
let private dispatched (cmd: Elmish.Cmd<'msg>) : 'msg list =
    let collected = ResizeArray<'msg>()
    cmd |> List.iter (fun effect -> try effect collected.Add with _ -> ())
    List.ofSeq collected

let private fetchedSession : SyncSession =
    { Id = SyncSessionId (Guid.Parse "00000000-0000-4000-8000-0000000000c1")
      StartedAt = DateTime(2026, 12, 10)
      CompletedAt = None
      Status = Completed
      Trigger = Manual
      Counts = emptyFetchCounts
      Banks = [ { Bank = ImportBank.Comdirect; Outcome = BankRan (emptyFetchCounts, None) } ] }

// ============================================
// Reihenfolgen von Starts und Antworten (Doktrin Punkt 20, Vorbild `orderTests` in LedgerPageTests.fs, ledger-pfhdq)
// ============================================

let rec private orderings (xs: 'a list) : 'a list list =
    match xs with
    | [] -> [ [] ]
    | _ ->
        xs
        |> List.indexed
        |> List.collect (fun (i, x) ->
            let rest = xs |> List.indexed |> List.filter (fun (j, _) -> j <> i) |> List.map snd
            orderings rest |> List.map (fun p -> x :: p))

/// Ein Schritt der Aufzählung: Start Nummer `n` (1 oder 2) oder die Antwort auf Start `n`.
type private LoadStep =
    | Start of int
    | Answer of int

/// Alle zulässigen Reihenfolgen zweier Starts und ihrer Antworten: Start 1 vor Start 2, jede Antwort nach ihrem Start.
/// Darunter „alte Antwort nach der neuen“ und „neue Antwort vor der alten“.
let private loadOrders =
    orderings [ Start 1; Start 2; Answer 1; Answer 2 ]
    |> List.filter (fun order ->
        let at step = List.findIndex ((=) step) order
        at (Start 1) < at (Start 2) && at (Start 1) < at (Answer 1) && at (Start 2) < at (Answer 2))
    |> List.distinct

/// Der Vergleich einer Antwort: ein Konto, dessen Bankstand den Wert der Antwort trägt.
let private comparisonsOf (bank: decimal) = [ comparison giro bank 1m 0m ]

/// Was nach der Folge im Modell steht, unabhängig vom getesteten Code: es zählt nur die Antwort auf den zuletzt
/// gestarteten Aufruf. Ein Erfolg setzt den Vergleich, ein Fehler macht ihn still leer (Kriterium „Scheitert der
/// Aufruf, fehlt die Anzeige still“), auch nach einem geladenen Stand. Bis dahin bleibt ein geladener Stand stehen,
/// sonst lädt es.
let private expectedComparison
    (order: LoadStep list)
    (results: Map<int, Result<decimal, string>>)
    (initial: decimal option)
    : RemoteData<BankComparisonView list> =
    let start =
        match initial with
        | Some bank -> Success (comparisonsOf bank)
        | None -> NotAsked
    let _, shown =
        order
        |> List.fold
            (fun (latest, shown) step ->
                match step with
                | Start n ->
                    let shown =
                        match shown with
                        | Success _ -> shown
                        | _ -> Loading
                    n, shown
                | Answer n when n = latest ->
                    match results[n] with
                    | Ok bank -> latest, Success (comparisonsOf bank)
                    | Error message -> latest, Failure message
                | Answer _ -> latest, shown)
            (0, start)
    shown

[<Tests>]
let stateTests =
    testList "Bankvergleich laden" [

        test "Mit den Kontoständen lädt auch der Bankvergleich" {
            let _, cmd = updateWithCmd LoadBalances (freshModel ())
            Expect.contains (dispatched cmd) LoadBankComparison "der Vergleich lädt mit den Kontoständen"
        }

        test "Es gilt die Antwort auf den zuletzt gestarteten Aufruf, in jeder Reihenfolge, mit Erfolg und Fehler" {
            Expect.hasLength loadOrders 3 "drei zulässige Reihenfolgen"
            let resultsCases : (Result<decimal, string> * Result<decimal, string>) list =
                [ Ok 10m, Ok 20m; Ok 10m, Error "Http error (500)"; Error "Http error (500)", Ok 20m
                  Error "Http error (500)", Error "Http error (502)" ]
            for initial in [ None; Some 5m ] do
                for order in loadOrders do
                    for first, second in resultsCases do
                        let results = Map [ 1, first; 2, second ]
                        let start =
                            match initial with
                            | Some bank -> { freshModel () with BankComparison = Success (comparisonsOf bank) }
                            | None -> freshModel ()
                        let final, _ =
                            order
                            |> List.fold
                                (fun (m: Model, generations: Map<int, int>) step ->
                                    match step with
                                    | Start n ->
                                        let m' = update LoadBankComparison m
                                        m', generations |> Map.add n m'.BankComparisonGeneration
                                    | Answer n ->
                                        let answer = results[n] |> Result.map comparisonsOf
                                        update (BankComparisonLoaded (generations[n], answer)) m, generations)
                                (start, Map.empty)
                        let label = $"vorher {initial}, {order}, {first} {second}"
                        let expected = expectedComparison order results initial
                        Expect.equal final.BankComparison expected label
                        Expect.equal
                            (bankComparisonDisplay today final.BankComparison (Some (OneAccount giro))).IsSome
                            (match expected with Success _ -> true | _ -> false)
                            $"{label}: Anzeige"
        }

        test "Scheitert der Aufruf nach einem geladenen Vergleich, fehlt die Anzeige still, die Kontostände bleiben" {
            let started = update LoadBalances (freshModel ()) |> update LoadBankComparison
            let withBalances = update (BalancesLoaded (started.BalancesGeneration, Ok [])) started
            let shown = update (BankComparisonLoaded (started.BankComparisonGeneration, Ok [ comparison giro 1m 1m 0m ])) withBalances
            Expect.isSome (bankComparisonDisplay today shown.BankComparison (Some (OneAccount giro))) "vorher sichtbar"
            let again = update LoadBankComparison shown
            let failed = update (BankComparisonLoaded (again.BankComparisonGeneration, Error "Http error (500)")) again
            Expect.equal failed.BankComparison (Failure "Http error (500)") "gescheitert"
            Expect.isNone (bankComparisonDisplay today failed.BankComparison (Some (OneAccount giro))) "keine Anzeige"
            Expect.equal failed.Balances (Success []) "Kontostände unberührt"
            Expect.equal failed.BalancesRefreshError None "kein Hinweis"
        }

        // Verifier iteration 1: nach „Abrufen“ außerhalb des Kassenbuchs lud der Vergleich nicht neu, die Seitenleiste
        // zeigte ein veraltetes „weicht ab“. Im Kassenbuch lädt er über `LoadBalances` (OverviewTests, „Nach einem
        // Abruf laden …“).
        test "Ein beendeter Abruf außerhalb des Kassenbuchs lädt den Bankvergleich neu" {
            for page in [ Overview; Budget ] do
                let _, cmd =
                    State.update
                        (State.FetchMsg (Components.Fetch.Types.SyncStarted (Ok (Fetched fetchedSession))))
                        (RootModelFixture.rootModel page)
                Expect.contains (dispatched cmd) (State.LedgerMsg LoadBankComparison) $"{page}: Vergleich neu"
        }
    ]
