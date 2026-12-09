module LedgerBankComparisonTests

// Bankvergleich je Konto (ledger-bvw57, ADR 0114 Punkt 3).
//
//  * reine Domäne: `isConfirmedByBank` und `bankComparisons` je Fall (importiert ungeprüft, erfasst ungeprüft,
//    erfasst geprüft, gelöscht) und als Eigenschaft gegen `ledgerBalancesByAccount`;
//  * Abfrage gegen In-Memory-SQLite: `getBankComparison` liest Verknüpfungen, `cleared` und Bankstand, Konten ohne
//    Bankstand fehlen.
// Alle Beträge, Konten und Ids sind künstlich.

open System

do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Persistence

let private run (work: Async<'T>) = Async.RunSynchronously work
let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }
let private at = DateTime(2026, 12, 9, 8, 0, 0, DateTimeKind.Utc)
let private observedAt = DateTime(2026, 12, 9, 7, 30, 0, DateTimeKind.Utc)

let private input (account: LedgerAccountId) (amount: decimal) : BankComparisonInput =
    { AccountId = account; Amount = eur amount; DeletedInYnab = false; FromBankImport = false; Cleared = Uncleared }

let private bank (amount: decimal) : BankBalance = { Amount = eur amount; ObservedAt = observedAt }

/// Der Vergleich eines Kontos mit Bankstand 0 und genau dieser einen Buchung.
let private comparisonOfOne (entry: BankComparisonInput) : BankComparisonView =
    bankComparisons "EUR" [ entry.AccountId ] (Map.ofList [ entry.AccountId, bank 0m ]) [ entry ] |> List.exactlyOne

[<Tests>]
let domainTests =
    let account = LedgerAccountId (Guid.NewGuid())
    testList "Bankvergleich: Domäne" [

        testCase "eine importierte, ungeprüfte Buchung zählt als bestätigt" <| fun () ->
            let c = comparisonOfOne { input account -50m with FromBankImport = true }
            Expect.equal (c.ConfirmedBalance, c.NotYetAtBank) (eur -50m, eur 0m) "Bankimport auch als Uncleared bestätigt"

        testCase "eine erfasste, ungeprüfte Buchung ist noch nicht bei der Bank" <| fun () ->
            let c = comparisonOfOne (input account -20m)
            Expect.equal (c.ConfirmedBalance, c.NotYetAtBank) (eur 0m, eur -20m) "ohne Import und ohne Cleared offen"

        testCase "eine erfasste, geprüfte Buchung zählt als bestätigt, Cleared wie Reconciled" <| fun () ->
            for cleared in [ Cleared; Reconciled ] do
                let c = comparisonOfOne { input account -5m with Cleared = cleared }
                Expect.equal (c.ConfirmedBalance, c.NotYetAtBank) (eur -5m, eur 0m) $"{cleared} bestätigt"

        testCase "eine gelöschte Buchung zählt nirgends" <| fun () ->
            for fromImport, cleared in [ true, Uncleared; false, Uncleared; false, Cleared ] do
                let c = comparisonOfOne { input account -7m with DeletedInYnab = true; FromBankImport = fromImport; Cleared = cleared }
                Expect.equal (c.ConfirmedBalance, c.NotYetAtBank) (eur 0m, eur 0m) $"gelöscht (Import {fromImport}, {cleared})"

        testCase "die Differenz ist Bankstand minus bestätigter Saldo, Konten ohne Bankstand fehlen" <| fun () ->
            let other = LedgerAccountId (Guid.NewGuid())
            let entries = [ { input account -50m with FromBankImport = true }; input account -20m; input other -9m ]
            let result = bankComparisons "EUR" [ other; account ] (Map.ofList [ account, bank -60m ]) entries
            let (LedgerAccountId raw) = account
            Expect.equal
                result
                [ { AccountId = raw
                    ConfirmedBalance = eur -50m
                    NotYetAtBank = eur -20m
                    BankBalance = eur -60m
                    BankBalanceObservedAt = observedAt
                    Difference = eur -10m } ]
                "nur das Konto mit Bankstand, Differenz -60 - (-50)"

        // Review ledger-bvw57: die Differenz übernahm still die Währung des Bankstands, auch bei Buchungen in einer anderen.
        testCase "weicht die Währung einer Buchung vom Bankstand ab, scheitert der Vergleich mit dem Konto" <| fun () ->
            let entries = [ { input account -5m with Amount = { Amount = -5m; Currency = "USD" } } ]
            let (LedgerAccountId raw) = account
            let ex =
                Expect.throwsC
                    (fun () -> bankComparisons "EUR" [ account ] (Map.ofList [ account, bank -5m ]) entries |> ignore)
                    id
            Expect.stringContains ex.Message (string raw) "die Meldung nennt das Konto"
            Expect.stringContains ex.Message "USD" "und die abweichende Währung"

        // Kriterium 1: bestätigt plus noch nicht bei der Bank ergibt den Kontostand aus `ledgerBalancesByAccount`
        // (die Rechnung hinter `getLedgerAccountBalances`), über beliebig gemischte Buchungen zweier Konten.
        testProperty "bestätigt plus noch nicht bei der Bank ergibt den Kontostand" <| fun (raw: (bool * int16 * bool * bool * byte) list) ->
            let accounts = [ LedgerAccountId (Guid.NewGuid()); LedgerAccountId (Guid.NewGuid()) ]
            let entries =
                raw
                |> List.map (fun (second, cents, deleted, fromImport, clearedCode) ->
                    { AccountId = (if second then accounts[1] else accounts[0])
                      Amount = eur (decimal cents / 100m)
                      DeletedInYnab = deleted
                      FromBankImport = fromImport
                      Cleared = (match clearedCode % 3uy with 0uy -> Uncleared | 1uy -> Cleared | _ -> Reconciled) })
            let balances =
                entries
                |> List.map (fun e ->
                    let (LedgerAccountId id) = e.AccountId
                    { AccountId = id; Amount = e.Amount; DeletedInYnab = e.DeletedInYnab } : LedgerBalanceInput)
                |> ledgerBalancesByAccount "EUR"
            let comparisons =
                bankComparisons "EUR" accounts (accounts |> List.map (fun a -> a, bank 0m) |> Map.ofList) entries
            Expect.equal comparisons.Length 2 "beide Konten haben einen Bankstand"
            for c in comparisons do
                let expected = balances |> Map.tryFind c.AccountId |> Option.defaultValue (eur 0m)
                Expect.equal (c.ConfirmedBalance.Amount + c.NotYetAtBank.Amount) expected.Amount "Summe ist der Kontostand"
    ]

// ============================================
// Abfrage gegen In-Memory-SQLite
// ============================================

let private ev (entryId: EntryId) (actor: Actor) (body: LedgerEventBody) : LedgerEvent =
    { EntryId = entryId; OccurredAt = at; Actor = actor; Body = body }

let private freshAccount (name: string) : LedgerAccountId =
    let id = LedgerAccountId (Guid.NewGuid())
    saveAccount { Id = id; Name = name; Kind = BankAccount; Link = BbOwned; Closed = false } |> run
    id

let private comdirectImport (account: LedgerAccountId) (amount: decimal) : LedgerEvent list =
    let entryId = newEntryId ()
    let reference = $"ref-{Guid.NewGuid():N}"
    [ ev entryId ComdirectImport (EntryImportedFromComdirect {
        AccountId = account; ImportId = $"BB:{reference}"; ComdirectReference = reference; Date = at.Date
        Amount = eur amount; Payee = Some "Markt"; Memo = None; Cleared = Uncleared; Approved = false
        FlagColor = None; FlagName = None }) ]

let private ingImport (account: LedgerAccountId) (amount: decimal) : LedgerEvent list =
    let entryId = newEntryId ()
    [ ev entryId IngImport (EntryImportedFromIng {
        AccountId = account; ImportId = $"ING:{Guid.NewGuid():N}"; Date = at.Date; Amount = eur amount
        Payee = Some "Laden"; Memo = None; Cleared = Uncleared; Approved = false }) ]

/// Eine in BB erfasste Barbuchung. Sie trägt eine `importid`-Verknüpfung (`BB:`), die nicht als Bankimport zählt.
let private captured (account: LedgerAccountId) (amount: decimal) (cleared: ClearedState) : LedgerEvent list =
    let entryId = newEntryId ()
    let (EntryId g) = entryId
    [ ev entryId UserInBb (CashExpenseAdded {
        AccountId = account; Date = at.Date; Amount = eur amount; Payee = Some "Bäcker"; Memo = None
        Category = None; Cleared = cleared; Approved = false; ImportId = Some $"BB:{g:N}" }) ]

/// Eine aus YNAB gespiegelte, geprüfte Buchung, danach in YNAB gelöscht.
let private deletedObserved (account: LedgerAccountId) (amount: decimal) : LedgerEvent list =
    let entryId = newEntryId ()
    [ ev entryId YnabMirror (EntryObservedInYnab {
        AccountId = account; YnabTransactionId = $"ynab-{Guid.NewGuid():N}"; ImportId = None; Date = at.Date
        Amount = eur amount; Payee = Some "Weg"; Memo = None; Category = None; Splits = []; Cleared = Cleared
        TransferAccountId = None; TransferYnabTransactionId = None; Approved = true; FlagColor = None; FlagName = None })
      ev entryId YnabMirror EntryDeletionObservedInYnab ]

[<Tests>]
let queryTests =
    // Geteilt: die In-Memory-DB, nacheinander in `TestGroups.InMemoryDb`.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Bankvergleich: Abfrage" [

        testCase "der Bankvergleich liest Bankimporte, Prüfvermerk und Bankstand aus dem Kassenbuch, Konten ohne Bankstand fehlen" <| fun () ->
            initializeLedgerSchema ()
            let withBank = freshAccount "Girokonto Test"
            let withoutBank = freshAccount "Ohne Bankstand Test"
            appendAndApply (
                comdirectImport withBank -50m
                @ ingImport withBank -3m
                @ captured withBank -20m Uncleared
                @ captured withBank -5m Cleared
                @ deletedObserved withBank -100m
                @ captured withoutBank -9m Uncleared)
            |> run
            saveBankBalance withBank (bank -70m) |> run

            let comparison = Ledger.QueryHandlers.getBankComparison () |> run
            let (LedgerAccountId rawWith) = withBank
            let (LedgerAccountId rawWithout) = withoutBank
            Expect.isFalse (comparison |> List.exists (fun c -> c.AccountId = rawWithout)) "Konto ohne Bankstand fehlt"
            let c = comparison |> List.find (fun c -> c.AccountId = rawWith)
            Expect.equal c.ConfirmedBalance (eur -58m) "Comdirect, ING (beide ungeprüft) und die geprüfte Erfassung"
            Expect.equal c.NotYetAtBank (eur -20m) "die ungeprüfte Erfassung trotz BB:-importid"
            Expect.equal (c.BankBalance, c.BankBalanceObservedAt) (eur -70m, observedAt) "Bankstand mit Zeitpunkt"
            Expect.equal c.Difference (eur -12m) "Bankstand minus bestätigter Saldo"

            let balance =
                Ledger.QueryHandlers.getLedgerAccountBalances () |> run |> List.find (fun b -> b.AccountId = rawWith)
            Expect.equal (c.ConfirmedBalance.Amount + c.NotYetAtBank.Amount) balance.Balance.Amount "Summe ist der Kontostand"
    ]
