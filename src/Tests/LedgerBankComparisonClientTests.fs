module LedgerBankComparisonClientTests

// Der Bankvergleich im Kassenbuch (ledger-j7ke3, ADR 0114 Punkt 5): welcher Zustand im Kopf steht, mit welchen Texten
// und Vorzeichen, welche Konten in der Seitenleiste „weicht ab“ tragen, und wie der Vergleich mit den Kontoständen lädt.
// Die View ruft nur diese reinen Funktionen auf (Test-Doktrin Punkt 1); das Gerenderte belegt der Layout-Sweep.

open System
open Expecto
open Shared.Domain
open Types
open Components.Ledger.Types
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
                [ { Label = "Bank, heute 21:30"; Value = "3.237,67 €"; Muted = false }
                  { Label = "Bestätigt"; Value = "3.225,27 €"; Muted = false }
                  { Label = "Noch nicht bei der Bank"; Value = "-45,00 €"; Muted = true } ]
            Expect.equal
                (bankComparisonDisplay today loaded (Some (OneAccount giro)))
                (Some (BankDiffers ("Weicht um +12,40 € von der Bank ab", expected)))
                "weicht ab"
        }

        test "Eine negative Differenz trägt ein Minus" {
            let below = Success [ comparison giro 100m 112.4m 0m ]
            match bankComparisonDisplay today below (Some (OneAccount giro)) with
            | Some (BankDiffers (headline, _)) -> Expect.equal headline "Weicht um -12,40 € von der Bank ab" "Minus"
            | other -> failtest $"Abweichung erwartet, war {other}"
        }

        test "Eine Differenz unter einem halben Cent gilt als passend" {
            let tiny = Success [ { comparison giro 10m 10m 0m with Difference = eur 0.004m } ]
            match bankComparisonDisplay today tiny (Some (OneAccount giro)) with
            | Some (BankMatches _) -> ()
            | other -> failtest $"„Bank stimmt“ erwartet, war {other}"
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

        test "Seitenleiste: „weicht ab“ nur an Konten mit Differenz ungleich 0" {
            Expect.equal (deviatingAccountIds loaded) (Set.ofList [ giro ]) "nur das Girokonto"
            Expect.equal (deviatingAccountIds (Failure "x")) Set.empty "ohne Vergleich keins"
        }

        test "Der Formatierer nennt heute mit Uhrzeit" {
            Expect.equal (dayTimeText today observedToday) "heute 21:30" "heute"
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

let private rootModel (page: Page) : State.Model =
    let settingsModel, _ = Components.Settings.State.init ()
    let rulesModel, _ = Components.Rules.State.init ()
    { CurrentPage = page
      Feedback = None
      Pwa = Pwa.initialState
      Settings = settingsModel
      Fetch = Components.Fetch.Types.init
      Rules = rulesModel
      Ledger = freshModel ()
      Budget = Components.Budget.Types.init ()
      Overview = Components.Overview.Types.init
      SettingsReturn = Overview }

let private fetchedSession : SyncSession =
    { Id = SyncSessionId (Guid.Parse "00000000-0000-4000-8000-0000000000c1")
      StartedAt = DateTime(2026, 12, 10)
      CompletedAt = None
      Status = Completed
      Trigger = Manual
      Counts = emptyFetchCounts
      Banks = [ { Bank = ImportBank.Comdirect; Outcome = BankRan (emptyFetchCounts, None) } ] }

[<Tests>]
let stateTests =
    testList "Bankvergleich laden" [

        test "LoadBalances schickt das Laden des Vergleichs mit" {
            let _, cmd = updateWithCmd LoadBalances (freshModel ())
            Expect.contains (dispatched cmd) LoadBankComparison "der Vergleich lädt mit den Kontoständen"
        }

        test "LoadBankComparison lädt, seine Antwort gilt" {
            let started = update LoadBankComparison (freshModel ())
            Expect.equal started.BankComparison Loading "lädt"
            let answered = update (BankComparisonLoaded (started.BankComparisonGeneration, Ok [ comparison giro 1m 1m 0m ])) started
            Expect.equal answered.BankComparison (Success [ comparison giro 1m 1m 0m ]) "geladen"
        }

        test "Nachladen lässt einen geladenen Vergleich stehen, die neue Antwort ersetzt ihn" {
            let first = update LoadBankComparison (freshModel ())
            let shown = update (BankComparisonLoaded (first.BankComparisonGeneration, Ok [ comparison giro 1m 1m 0m ])) first
            let again = update LoadBankComparison shown
            Expect.equal again.BankComparison shown.BankComparison "kein Sprung beim Nachladen"
            let replaced = update (BankComparisonLoaded (again.BankComparisonGeneration, Ok [ comparison giro 2m 1m 0m ])) again
            Expect.equal replaced.BankComparison (Success [ comparison giro 2m 1m 0m ]) "neu"
        }

        test "Ein gescheiterter Aufruf macht die Anzeige still leer, die Kontostände bleiben" {
            let started = update LoadBalances (freshModel ()) |> update LoadBankComparison
            let withBalances = update (BalancesLoaded (started.BalancesGeneration, Ok [])) started
            let failed = update (BankComparisonLoaded (started.BankComparisonGeneration, Error "Http error (500)")) withBalances
            Expect.equal failed.Balances (Success []) "Kontostände unberührt"
            Expect.equal failed.BalancesRefreshError None "kein Hinweis"
            Expect.isNone (bankComparisonDisplay today failed.BankComparison (Some (OneAccount giro))) "keine Anzeige"
        }

        test "Eine Antwort auf einen älteren Start fällt weg" {
            let first = update LoadBankComparison (freshModel ())
            let second = update LoadBankComparison first
            let stale = update (BankComparisonLoaded (first.BankComparisonGeneration, Ok [ comparison giro 1m 1m 0m ])) second
            Expect.equal stale.BankComparison Loading "die alte Antwort gilt nicht"
        }

        // Verifier iteration 1: nach „Abrufen“ außerhalb des Kassenbuchs lud der Vergleich nicht neu, die Seitenleiste
        // zeigte ein veraltetes „weicht ab“.
        test "Ein beendeter Abruf außerhalb des Kassenbuchs lädt den Bankvergleich neu" {
            for page in [ Overview; Budget ] do
                let _, cmd = State.update (State.FetchMsg (Components.Fetch.Types.SyncStarted (Ok (Fetched fetchedSession)))) (rootModel page)
                Expect.contains (dispatched cmd) (State.LedgerMsg LoadBankComparison) $"{page}: Vergleich neu"
        }

        test "Ein beendeter Abruf im Kassenbuch lädt Kontostände und damit den Vergleich neu" {
            let _, cmd = State.update (State.FetchMsg (Components.Fetch.Types.SyncStarted (Ok (Fetched fetchedSession)))) (rootModel Ledger)
            Expect.contains (dispatched cmd) (State.LedgerMsg LoadBalances) "Kontostände neu"
        }
    ]
