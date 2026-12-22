module LedgerSplitReadTests

// Lesepfad der Split-Sperre (ledger-pafkp, ADR 0058 Punkt 6 und 7): `LedgerEntryView.SplitLockReason`
// trägt, warum Aufteilen, Ändern und Aufheben gesperrt sind (die offene Neuanlage in YNAB entfiel mit ledger-cmd1j,
// die Sperre für eine import_id aus YNAB mit ledger-p507t).
// Gruppen: die reine Regel (`splitNotChangeableReason`), die Sichten gegen In-Memory-SQLite
// (Gruppe `TestGroups.InMemoryDb`, Schema-Init je Testfall, ADR 0030). Der Tracking-Anteil im Lesepfad
// entfiel mit ledger-a7k4t (keine Tracking-Konten mehr, ADR 0107 Nachtrag Punkt 2).

open System

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Persistence
open Ledger.CommandHandlers

let private eur (amount: decimal) = { Amount = amount; Currency = "EUR" }

let private ledgerGuidPafkp = Guid.Parse "0195c0f0-0000-7000-8000-0000000000a1"
let private accountId = LedgerAccountId ledgerGuidPafkp
let private ynabAccountPafkp = YnabAccountId (Guid.Parse "0195c0f0-0000-7000-8000-0000000000b1")
let private cashAccountPafkp = Guid.Parse "0195c0f0-0000-7000-8000-0000000000b2"
let private at = DateTime(2026, 10, 25, 10, 0, 0, DateTimeKind.Utc)

let private catRef (id: Guid) (name: string) : CategoryRef =
    { CategoryId = YnabCategoryId id; CategoryName = name }

let private catA = catRef (Guid.Parse "0195c0f0-0000-7000-8000-00000000ca01") "Lebensmittel Pafkp"
let private catB = catRef (Guid.Parse "0195c0f0-0000-7000-8000-00000000ca02") "Drogerie Pafkp"

let private line (c: CategoryRef) (amount: decimal) : TransactionSplit =
    { Target = ToCategory (c.CategoryId, c.CategoryName); Amount = eur amount; Memo = None }

let private twoLines = [ line catA -5.00m; line catB -7.00m ]

let private eventOn (entryId: EntryId) (actor: Actor) (body: LedgerEventBody) : LedgerEvent =
    { EntryId = entryId; OccurredAt = at; Actor = actor; Body = body }

let private observedPayload (ynabTxId: string) (importId: string option) : EntryObservedInYnabPayload = {
    AccountId = accountId
    YnabTransactionId = ynabTxId
    ImportId = importId
    Date = DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc)
    Amount = eur -12.00m
    Payee = Some "Rewe Pafkp"
    Memo = None
    Category = None
    Splits = []
    Cleared = Cleared
    TransferAccountId = None
    TransferYnabTransactionId = None
    Approved = true
    FlagColor = None
    FlagName = None
}

let private freshYnabId () = $"ynab-pafkp-{Guid.NewGuid()}"
let private freshBbImportId () = "BB:" + Guid.NewGuid().ToString("N").Substring(0, 20)

let private seed (payload: EntryObservedInYnabPayload) : EntryId =
    let entryId = newEntryId ()
    appendAndApply [ eventOn entryId YnabMirror (EntryObservedInYnab payload) ] |> Async.RunSynchronously
    entryId

let private entryOf (entryId: EntryId) : Entry = loadEntry entryId |> Async.RunSynchronously |> Option.get

let private viewOf (entryId: EntryId) : LedgerEntryView =
    let (EntryId id) = entryId
    Ledger.QueryHandlers.getLedgerEntry id |> Async.RunSynchronously |> Option.get

let private lockOf (entryId: EntryId) : string option = (viewOf entryId).SplitLockReason

[<Tests>]
let splitLockRuleTests =
    // Reine Regel, ohne Datenbank: der Entry kommt aus `apply` eines Beobachtungs-Ereignisses.
    let entryFrom (payload: EntryObservedInYnabPayload) : Entry =
        let entryId = newEntryId ()
        let event = eventOn entryId YnabMirror (EntryObservedInYnab payload)
        Ledger.Domain.apply None event

    testList "Ledger Split-Sperren (Regel)" [

        testCase "eine gewöhnliche und eine aufgeteilte Buchung sind nicht gesperrt" <| fun () ->
            let plain = observedPayload (freshYnabId ()) None
            Expect.isNone (splitNotChangeableReason (entryFrom plain)) "gewöhnlich"
            Expect.isNone (splitNotChangeableReason (entryFrom { plain with Splits = twoLines })) "aufgeteilt"

        testCase "abgeglichen sperrt, unaufgeteilt wie aufgeteilt" <| fun () ->
            let reconciled = { observedPayload (freshYnabId ()) None with Cleared = Reconciled }
            for payload, name in [ reconciled, "unaufgeteilt"; { reconciled with Splits = twoLines }, "aufgeteilt" ] do
                Expect.equal
                    (splitNotChangeableReason (entryFrom payload))
                    (Some "Abgeglichene Buchungen lassen sich nicht aufteilen")
                    name

        testCase "Übertrag zwischen Budget-Konten sperrt" <| fun () ->
            let entry =
                entryFrom { observedPayload (freshYnabId ()) None with TransferAccountId = Some (Shared.Domain.LedgerAccountId cashAccountPafkp) }
            Expect.equal
                (splitNotChangeableReason entry)
                (Some "Ein Übertrag zwischen Budget-Konten lässt sich nicht aufteilen")
                "gesperrt"

        testCase "vom Spiegel gesehen gelöscht sperrt" <| fun () ->
            let entry = entryFrom (observedPayload (freshYnabId ()) None)
            let deleted = { entry with Removal = Some DeletionObservedInYnab }
            Expect.equal (splitNotChangeableReason deleted) (Some "Die Buchung ist gelöscht") "gesperrt"
    ]

[<Tests>]
let splitLockViewTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            saveAccount {
                Id = accountId
                Name = "Girokonto Pafkp"
                Kind = BankAccount
                BudgetAxis = InBudget
                Link = YnabMirrored ynabAccountPafkp
                Closed = false
            }
            |> Async.RunSynchronously
            body ())

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Ledger Split-Sperren (Lesepfad)" [

        testCase "gewöhnliche Buchung: SplitLockReason ist None" <| fun () ->
            let entryId = seed (observedPayload (freshYnabId ()) (Some (freshBbImportId ())))
            Expect.isNone (lockOf entryId) "nichts gesperrt"

        testCase "abgeglichen" <| fun () ->
            let entryId = seed { observedPayload (freshYnabId ()) None with Cleared = Reconciled }
            Expect.isSome (lockOf entryId) "gesperrt"

        testCase "Übertrag zwischen Budget-Konten" <| fun () ->
            let entryId =
                seed { observedPayload (freshYnabId ()) None with TransferAccountId = Some (Shared.Domain.LedgerAccountId cashAccountPafkp) }
            Expect.isSome (lockOf entryId) "gesperrt"

        testCase "vom Spiegel gesehen gelöscht" <| fun () ->
            let entryId = seed (observedPayload (freshYnabId ()) None)
            appendAndApply [ eventOn entryId YnabMirror EntryDeletionObservedInYnab ] |> Async.RunSynchronously
            Expect.isSome (lockOf entryId) "gesperrt"

        // Bug ledger-p507t: mit einer import_id aus YNAB waren Ändern und Aufheben gesperrt.
        testCase "Split-Buchung mit import_id aus YNAB: nicht gesperrt" <| fun () ->
            let entryId = seed { observedPayload (freshYnabId ()) (Some "YNAB:-12000:2026-10-01:7") with Splits = twoLines }
            Expect.isNone (lockOf entryId) "nichts gesperrt"

        testCase "getLedgerEntry liefert die einzelne Buchung mit ihrer Sperre, eine unbekannte Id None" <| fun () ->
            let entryId = seed { observedPayload (freshYnabId ()) None with Cleared = Reconciled }
            let (EntryId id) = entryId
            let single = Ledger.QueryHandlers.getLedgerEntry id |> Async.RunSynchronously
            Expect.equal (single |> Option.map (fun v -> v.Id)) (Some id) "die Buchung"
            Expect.isSome (single |> Option.bind (fun v -> v.SplitLockReason)) "gesperrt"
            Expect.isNone (Ledger.QueryHandlers.getLedgerEntry (Guid.NewGuid()) |> Async.RunSynchronously) "unbekannt"

        testCase "Seitenabfrage trägt dieselbe Sperre" <| fun () ->
            let entryId = seed { observedPayload (freshYnabId ()) None with Cleared = Reconciled }
            let (EntryId id) = entryId
            let query : LedgerEntryPageQuery =
                { AccountId = Some ledgerGuidPafkp
                  Scope = EveryAccount
                  Page = 0
                  PageSize = 50
                  LocallyRemoved = 0
                  IncludeDeleted = false
                  OnlyNeedsReview = false
                  OnlyAskLena = false
                  WithoutCategory = false
                  CategoryIds = []
                  DateFrom = None
                  DateTo = None
                  Search = None
                  AmountMin = None
                  AmountMax = None
                  AmountDirection = AllDirections
                  Sort = LedgerSort.defaultSort }
            let page = Ledger.QueryHandlers.getLedgerEntriesPage query |> Async.RunSynchronously
            let view = page.Entries |> List.find (fun v -> v.Id = id)
            Expect.isSome view.SplitLockReason "gesperrt"
    ]
