module LedgerAmountTests

// Betrag ändern im Detail (ledger-m7mye, ADR 0092):
//
//  * Prüfung an der API-Grenze (`validateAmountChange`), alle Fehler gesammelt;
//  * Ereignisse: Codec, Namen, Schema-Version;
//  * Befehle gegen In-Memory-SQLite (Gruppe `TestGroups.InMemoryDb`, Schema-Init je Testfall); seit ledger-cmd1j
//    (ADR 0119) ohne Push und ohne Rückschreibung nach YNAB;
//  * Historie und Lesepfad (Sperrgrund);
//  * PUT an YNAB gegen einen Fake-`HttpMessageHandler` (Betrag als JSON-Zahl in Milliunits, `Server.YnabClient`).

open System
open System.Net
open System.Net.Http

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Persistence
open Ledger.CommandHandlers
open Ledger.QueryHandlers

module Ynab = Server.YnabClient

let private eur (amount: decimal) = { Amount = amount; Currency = "EUR" }
let private at = DateTime(2026, 11, 9, 10, 0, 0, DateTimeKind.Utc)
let private bookingDay = DateTime(2026, 11, 2, 0, 0, 0, DateTimeKind.Utc)
let private monthStart = DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc)

let private catRef (id: string) (name: string) : CategoryRef =
    { CategoryId = YnabCategoryId (Guid.Parse id); CategoryName = name }

let private catA = catRef "0195c000-0000-7000-8000-0000000a0a01" "Lebensmittel"
let private catB = catRef "0195c000-0000-7000-8000-0000000a0a02" "Drogerie"
let private cashAccount = YnabAccountId (Guid.Parse "0195c000-0000-7000-8000-0000000a0ad2")

let private line (c: CategoryRef) (amount: decimal) : TransactionSplit =
    { Target = ToCategory (c.CategoryId, c.CategoryName); Amount = eur amount; Memo = None }

let private transferLine (amount: decimal) : TransactionSplit =
    { Target = ToTransfer (cashAccount, "Bargeld"); Amount = eur amount; Memo = None }

let private eventOn (entryId: EntryId) (actor: Actor) (body: LedgerEventBody) : LedgerEvent =
    { EntryId = entryId; OccurredAt = at; Actor = actor; Body = body }

/// Ein frisches Kassenbuch-Konto, gespiegelt auf das YNAB-Konto `ynab`.
let private freshAccountOn (ynab: YnabAccountId) : LedgerAccountId =
    let id = LedgerAccountId (Guid.NewGuid())
    saveAccount {
        Id = id
        Name = "Girokonto m7mye"
        Kind = BankAccount
        BudgetAxis = InBudget
        Link = YnabMirrored ynab
        Closed = false
    }
    |> Async.RunSynchronously
    id

/// Ein frisches Kassenbuch-Konto, gespiegelt auf ein frisches YNAB-Konto.
let private freshAccount () : LedgerAccountId = freshAccountOn (YnabAccountId (Guid.NewGuid()))

let private observedPayload (account: LedgerAccountId) : EntryObservedInYnabPayload = {
    AccountId = account
    YnabTransactionId = $"ynab-m7mye-{Guid.NewGuid()}"
    ImportId = Some ("BB:" + Guid.NewGuid().ToString("N").Substring(0, 20))
    Date = bookingDay
    Amount = eur -12.00m
    Payee = Some "Rewe m7mye"
    Memo = None
    Category = Some catA
    Splits = []
    Cleared = Cleared
    TransferAccountId = None
    TransferYnabTransactionId = None
    Approved = true
    FlagColor = None
    FlagName = None
}

let private seedWith (payload: EntryObservedInYnabPayload) : EntryId * string =
    let entryId = newEntryId ()
    appendAndApply [ eventOn entryId YnabMirror (EntryObservedInYnab payload) ] |> Async.RunSynchronously
    entryId, payload.YnabTransactionId

/// Eine gewöhnliche, mit YNAB verknüpfte Buchung über −12,00 € auf Lebensmittel.
let private seedPlain (account: LedgerAccountId) = seedWith (observedPayload account)

let private seedSplit (account: LedgerAccountId) (splits: TransactionSplit list) =
    seedWith { observedPayload account with Category = None; Splits = splits }

/// Ein Comdirect-Import, nach dem Push mit YNAB verknüpft.
let private seedImported (account: LedgerAccountId) : EntryId * string * string * string =
    let entryId = newEntryId ()
    let importId = "BB:ref-m7mye-" + Guid.NewGuid().ToString("N").Substring(0, 8)
    let reference = "ref-m7mye-" + Guid.NewGuid().ToString("N").Substring(0, 8)
    let ynabId = $"ynab-m7mye-{Guid.NewGuid()}"
    appendAndApply [
        eventOn entryId ComdirectImport (
            EntryImportedFromComdirect {
                AccountId = account
                ImportId = importId
                ComdirectReference = reference
                Date = bookingDay
                Amount = eur -30.00m
                Payee = Some "Bäckerei m7mye"
                Memo = None
                Cleared = Cleared
                Approved = false
                FlagColor = None
                FlagName = None
            }
        )
        eventOn entryId ComdirectImport (EntryLinkedToYnab { YnabTransactionId = ynabId })
    ]
    |> Async.RunSynchronously
    entryId, ynabId, importId, reference

/// Eine in BB erfasste Barbuchung, nicht mit YNAB verknüpft.
let private seedUnlinked (account: LedgerAccountId) : EntryId =
    let entryId = newEntryId ()
    appendAndApply [
        eventOn entryId QuickAdd (
            CashExpenseAdded {
                AccountId = account
                Date = bookingDay
                Amount = eur -3.00m
                Payee = Some "Kiosk m7mye"
                Memo = None
                Category = None
                Cleared = Uncleared
                Approved = false
                ImportId = None
            }
        )
    ]
    |> Async.RunSynchronously
    entryId

let private entryOf (entryId: EntryId) : Entry = loadEntry entryId |> Async.RunSynchronously |> Option.get

let private eventTypesOf (entryId: EntryId) : string list =
    loadEventsForEntry entryId |> Async.RunSynchronously |> List.map (fun r -> r.EventType)

let private lastEvent (entryId: EntryId) : LedgerEvent =
    (loadEventsForEntry entryId |> Async.RunSynchronously |> List.last).Event

let private unwrap (r: Result<'a, string>) : 'a =
    match r with
    | Ok v -> v
    | Error e -> failtest $"Befehl sollte gelingen, war: {e}"

let private setAmount (entryId: EntryId) (amount: decimal) =
    setEntryAmount at entryId amount |> Async.RunSynchronously

// ============================================
// Überträge (ledger-t4rk8)
// ============================================

/// Ein ganzer Übertrag in BB: A (−12,00) auf dem einen Konto, B (+12,00) auf dem anderen,
/// wechselseitig verknüpft wie nach `linkTransferCounterpart`.
type private TransferPair = {
    A: EntryId
    AYnabId: string
    AAccount: LedgerAccountId
    AYnabAccount: YnabAccountId
    B: EntryId
    BYnabId: string
    BAccount: LedgerAccountId
    BYnabAccount: YnabAccountId
}

let private linkCounterparts (a: EntryId) (aYnabId: string) (b: EntryId) (bYnabId: string) =
    appendAndApply [
        eventOn a YnabMirror (EntryTransferCounterpartObservedInYnab { CounterpartEntryId = b; CounterpartYnabTransactionId = bYnabId })
        eventOn b YnabMirror (EntryTransferCounterpartObservedInYnab { CounterpartEntryId = a; CounterpartYnabTransactionId = aYnabId })
    ]
    |> Async.RunSynchronously

/// `counterpart` passt die Beobachtung von B an (abgeglichen usw.).
let private seedTransferPairWith (counterpart: EntryObservedInYnabPayload -> EntryObservedInYnabPayload) : TransferPair =
    let ynabA, ynabB = YnabAccountId (Guid.NewGuid()), YnabAccountId (Guid.NewGuid())
    let accountA, accountB = freshAccountOn ynabA, freshAccountOn ynabB
    let a, aYnabId =
        seedWith { observedPayload accountA with Category = None; Payee = Some "Transfer : Tagesgeld"; TransferAccountId = Some accountB }
    let b, bYnabId =
        seedWith (
            counterpart {
                observedPayload accountB with
                    Category = None
                    Amount = eur 12.00m
                    Payee = Some "Transfer : Girokonto"
                    TransferAccountId = Some accountA
                    ImportId = None
            }
        )
    linkCounterparts a aYnabId b bYnabId
    { A = a; AYnabId = aYnabId; AAccount = accountA; AYnabAccount = ynabA
      B = b; BYnabId = bYnabId; BAccount = accountB; BYnabAccount = ynabB }

let private seedTransferPair () = seedTransferPairWith id

/// Die Gegenbuchung C (+7,00) einer Übertrags-Zeile der aufgeteilten Buchung S, verknüpft wie
/// nach dem Spiegel (C.`TransferEntryId` = S, S kennt C in `SplitTransferCounterparts`).
let private seedSplitCounterpart () : EntryId * EntryId =
    let ynabS, ynabC = YnabAccountId (Guid.NewGuid()), YnabAccountId (Guid.NewGuid())
    let accountS, accountC = freshAccountOn ynabS, freshAccountOn ynabC
    let s, sYnabId =
        seedSplit accountS [ line catA -5.00m; { transferLine -7.00m with Target = ToTransfer (ynabC, "Bargeld") } ]
    let c, cYnabId =
        seedWith {
            observedPayload accountC with
                Category = None
                Amount = eur 7.00m
                Payee = Some "Transfer : Girokonto"
                TransferAccountId = Some accountS
                ImportId = None
                // Zu prüfen: C steht auch in der Warteschlange des Durchgehens (`getReviewQueue`).
                Approved = false
        }
    appendAndApply [
        eventOn c YnabMirror (EntryTransferCounterpartObservedInYnab { CounterpartEntryId = s; CounterpartYnabTransactionId = sYnabId })
        eventOn s YnabMirror (
            EntrySplitTransferCounterpartObservedInYnab {
                YnabSubtransactionId = $"sub-t4rk8-{Guid.NewGuid()}"
                CounterpartEntryId = c
                CounterpartYnabTransactionId = cYnabId
                SplitAmount = eur -7.00m
            }
        )
    ]
    |> Async.RunSynchronously
    s, c

let private balanceOf (account: LedgerAccountId) : Money =
    let (LedgerAccountId guid) = account
    getLedgerAccountBalances ()
    |> Async.RunSynchronously
    |> List.find (fun b -> b.AccountId = guid)
    |> fun b -> b.Balance

let private viewOf (entryId: EntryId) : LedgerEntryView =
    let (EntryId guid) = entryId
    getLedgerEntry guid |> Async.RunSynchronously |> Option.get

let private amountEventsOf (entryId: EntryId) : LedgerEvent list =
    loadEventsForEntry entryId
    |> Async.RunSynchronously
    |> List.map (fun r -> r.Event)
    |> List.filter (fun e -> match e.Body with EntryAmountChangedInBb _ -> true | _ -> false)

let private seedCategories () =
    upsertCategories [
        for c in [ catA; catB ] ->
            { Id = c.CategoryId; Name = c.CategoryName; GroupName = "Alltag"; Available = None; Hidden = false }
    ]
    |> Async.RunSynchronously

// ============================================
// Prüfung an der API-Grenze
// ============================================

let private request (amount: decimal option) (direction: string) : AmountChangeRequest =
    { Amount = amount; Direction = direction }

[<Tests>]
let validationTests =
    testList "Betrag: Prüfung an der API-Grenze (ledger-m7mye)" [

        testCase "Ausgabe wird negativ, Einnahme positiv" <| fun () ->
            Expect.equal (Server.Validation.validateAmountChange (request (Some 14.5m) AmountDirectionOutflow)) (Ok -14.5m) "Ausgabe"
            Expect.equal (Server.Validation.validateAmountChange (request (Some 14.5m) AmountDirectionInflow)) (Ok 14.5m) "Einnahme"

        testCase "leer, 0, negativ, drei Nachkommastellen und unbekannte Richtung werden abgelehnt" <| fun () ->
            let rejected (r: AmountChangeRequest) (expected: string) =
                match Server.Validation.validateAmountChange r with
                | Error errors -> Expect.contains errors expected $"{r}"
                | Ok v -> failtest $"{r} muss abgelehnt werden, war {v}"
            rejected (request None AmountDirectionOutflow) Server.Validation.AmountMissingText
            rejected (request (Some 0m) AmountDirectionOutflow) Server.Validation.AmountNotPositiveText
            rejected (request (Some -5m) AmountDirectionInflow) Server.Validation.AmountNotPositiveText
            rejected (request (Some 1.234m) AmountDirectionOutflow) Server.Validation.AmountTooManyDecimalsText
            rejected (request (Some 5m) "sideways") Server.Validation.AmountDirectionUnknownText
            rejected (request (Some 2_000_000m) AmountDirectionOutflow) Server.Validation.AmountTooLargeText

        testCase "alle Fehler gesammelt: drei Nachkommastellen und unbekannte Richtung zugleich" <| fun () ->
            match Server.Validation.validateAmountChange (request (Some 1.234m) "") with
            | Error errors ->
                Expect.equal
                    errors
                    [ Server.Validation.AmountTooManyDecimalsText; Server.Validation.AmountDirectionUnknownText ]
                    "beide Gründe"
            | Ok _ -> failtest "muss abgelehnt werden"

        testCase "leer und unbekannte Richtung zugleich: beide Gründe" <| fun () ->
            match Server.Validation.validateAmountChange (request None "x") with
            | Error errors ->
                Expect.equal
                    errors
                    [ Server.Validation.AmountMissingText; Server.Validation.AmountDirectionUnknownText ]
                    "beide Gründe"
            | Ok _ -> failtest "muss abgelehnt werden"
    ]

// ============================================
// Ereignisse
// ============================================

let private changedBody = EntryAmountChangedInBb { OldAmount = eur -12.00m; NewAmount = eur -14.50m }
let private failedBody = EntryAmountWriteBackFailed { Reason = "Verbindung weg"; BaselineAmount = eur -12.00m }

[<Tests>]
let eventTests =
    testList "Betrag: Ereignisse" [

        testCase "Rundreise des Codecs, Namen und Schema-Version 1 für alle drei Typen" <| fun () ->
            for body, name in
                [ changedBody, "EntryAmountChangedInBb"
                  failedBody, "EntryAmountWriteBackFailed"
                  EntryAmountWrittenBackToYnab, "EntryAmountWrittenBackToYnab" ] do
                Expect.equal (eventTypeName body) name "Typname"
                Expect.equal (schemaVersion body) 1 $"Version von {name}"
                Expect.equal (decodePayload noYnabAccountResolution name 1 (encodePayload body)) (Ok body) $"Rundreise {name}"

        testCase "apply: die Änderung setzt den Betrag, der Fehlschlag behält die erste Baseline" <| fun () ->
            let entryId = newEntryId ()
            let entry =
                [ eventOn entryId YnabMirror (EntryObservedInYnab (observedPayload (LedgerAccountId (Guid.NewGuid()))))
                  eventOn entryId UserInBb changedBody
                  eventOn entryId UserInBb failedBody
                  eventOn entryId UserInBb (EntryAmountWriteBackFailed { Reason = "zwei"; BaselineAmount = eur -14.50m }) ]
                |> replay
                |> Option.get
            Expect.equal entry.Amount (eur -14.50m) "neuer Betrag"
            Expect.equal entry.AmountWriteBackFailure (Some { Reason = "zwei"; BaselineAmount = eur -12.00m }) "erste Baseline"
    ]

// ============================================
// Befehle: gewöhnliche Buchung
// ============================================

[<Tests>]
let commandTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            body ())

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Betrag: Befehl setEntryAmount (ADR 0092)" [

        testCase "gewöhnliche Buchung: ein Ereignis mit Alt und Neu, AmountNotSent, kein Fehlschlag" <| fun () ->
            let account = freshAccount ()
            let entryId, _ = seedPlain account
            let outcome = setAmount entryId -14.50m |> unwrap

            Expect.equal outcome.AmountChange AmountChanged "geändert"
            Expect.equal outcome.AmountWriteBack AmountNotSent "nicht gesendet"
            Expect.equal outcome.CounterpartEntryId None "keine Gegenbuchung"
            Expect.equal outcome.PreviousAmount (eur -12.00m) "Vorzustand für Rückgängig"
            Expect.equal outcome.CurrentAmount (eur -14.50m) "neuer Betrag"
            Expect.equal (eventTypesOf entryId) [ "EntryObservedInYnab"; "EntryAmountChangedInBb" ] "ein Ereignis"
            match lastEvent entryId with
            | { Actor = UserInBb; Body = EntryAmountChangedInBb p } ->
                Expect.equal (p.OldAmount, p.NewAmount) (eur -12.00m, eur -14.50m) "Alt und Neu"
            | other -> failtest $"erwartet EntryAmountChangedInBb von UserInBb, war {other}"
            Expect.equal (entryOf entryId).Amount (eur -14.50m) "Zustand"
            Expect.isNone (entryOf entryId).AmountWriteBackFailure "kein Fehlschlag"

        // ledger-zfj78: die Historie trägt rechts den Betrag (§7.11), gelesen aus dem Ereignis-Log.
        testCase "die Historie trägt beim Anlegen den Betrag und bei der Änderung den neuen, sonst keinen" <| fun () ->
            let account = freshAccount ()
            let entryId, _ = seedPlain account
            setAmount entryId -14.50m |> unwrap |> ignore
            // Eine Ankunft aus der Zeit mit YNAB-Ziel (bis ledger-cmd1j) steht im Bestand und gibt keinen Betrag.
            appendAndApply [ eventOn entryId YnabMirror EntryAmountWrittenBackToYnab ] |> Async.RunSynchronously
            let (EntryId guid) = entryId
            let lines = getEntryHistory guid |> Async.RunSynchronously
            Expect.equal
                (lines |> List.map (fun l -> l.Amount))
                [ Some (eur -12.00m); Some (eur -14.50m); None ]
                "Angelegt mit Betrag, Änderung mit neuem Betrag, Ankunft ohne"

        testCase "Kontostand und Aktivität der Kategorie folgen dem neuen Betrag" <| fun () ->
            let account = freshAccount ()
            // Eine eigene Kategorie: die In-Memory-DB ist mit den anderen Tests geteilt.
            let category = { CategoryId = YnabCategoryId (Guid.NewGuid()); CategoryName = "Eigene m7mye" }
            let entryId, _ = seedWith { observedPayload account with Category = Some category }
            let (LedgerAccountId accountGuid) = account
            let balance () =
                getLedgerAccountBalances ()
                |> Async.RunSynchronously
                |> List.find (fun b -> b.AccountId = accountGuid)
                |> fun b -> b.Balance
            let activity () =
                getCategoryMonthlyActivity category.CategoryId [ monthStart ] |> Async.RunSynchronously
            Expect.equal (balance ()) (eur -12.00m) "Kontostand vorher"
            Expect.equal (activity ()) [ monthStart, eur -12.00m ] "Aktivität vorher"
            setAmount entryId -14.50m |> unwrap |> ignore
            Expect.equal (balance ()) (eur -14.50m) "Kontostand nachher"
            Expect.equal (activity ()) [ monthStart, eur -14.50m ] "Aktivität nachher"

        testCase "Comdirect-Import: gelingt, import_id und Bank-Referenz bleiben unverändert" <| fun () ->
            let account = freshAccount ()
            let entryId, _, importId, reference = seedImported account
            let linksBefore = linksForEntry entryId |> Async.RunSynchronously
            let outcome = setAmount entryId -31.20m |> unwrap
            Expect.equal (outcome.AmountChange, outcome.AmountWriteBack) (AmountChanged, AmountNotSent) "geändert, nicht gesendet"
            let links = linksForEntry entryId |> Async.RunSynchronously
            Expect.equal (Set.ofList links) (Set.ofList linksBefore) "Verknüpfungen unverändert"
            Expect.equal (currentImportId links) (Some importId) "import_id bleibt"
            Expect.isTrue (links |> List.exists (fun l -> l.System = ComdirectSystem && l.Value = reference)) "Bank-Referenz bleibt"

        testCase "unveränderter Betrag: kein Ereignis" <| fun () ->
            let account = freshAccount ()
            let entryId, _ = seedPlain account
            let outcome = setAmount entryId -12.00m |> unwrap
            Expect.equal (outcome.AmountChange, outcome.AmountWriteBack) (AmountUnchanged, AmountNotSent) "unverändert"
            Expect.equal (eventTypesOf entryId) [ "EntryObservedInYnab" ] "kein Ereignis"

        // ledger-p4n7c (ADR 0112 Punkt 3), ledger-w3r9d (Punkt 4): keine Buchung wartet auf YNAB, auch eine nicht
        // verknüpfte ist änderbar.
        testCase "eine nicht mit YNAB verknüpfte Buchung: nur EntryAmountChangedInBb, AmountNotSent, kein Fehlschlag" <| fun () ->
            let account = freshAccount ()
            let unlinked = seedUnlinked account
            let before = eventTypesOf unlinked
            let unlinkedOutcome = setAmount unlinked -4.00m |> unwrap
            Expect.equal unlinkedOutcome.AmountChange AmountChanged "geändert"
            Expect.equal unlinkedOutcome.AmountWriteBack AmountNotSent "nicht gesendet"
            Expect.equal (eventTypesOf unlinked) (before @ [ "EntryAmountChangedInBb" ]) "nur das Entscheidungs-Ereignis"
            Expect.equal (entryOf unlinked).Amount (eur -4.00m) "BB trägt den Betrag"
            Expect.isNone (entryOf unlinked).AmountWriteBackFailure "kein Fehlschlag"

        // ledger-t4rk8: die Sperrgründe nach dem Probelauf (ADR 0092, Nachtrag 2026-11-10). Ein ganzer Übertrag mit
        // Partner und ein Split mit Übertrags-Zeile sind änderbar; jede Ablehnungsregel hat eine Zeile.
        testCase "abgelehnt ohne Ereignis: je Sperrgrund eine Zeile, Übertrag mit Partner und Split mit Übertrags-Zeile frei" <| fun () ->
            let account = freshAccount ()
            let reconciled, _ = seedWith { observedPayload account with Cleared = Reconciled }
            let deleted, _ = seedPlain account
            appendAndApply [ eventOn deleted YnabMirror EntryDeletionObservedInYnab ] |> Async.RunSynchronously
            let transferWithoutPartner, _ =
                seedWith { observedPayload account with Category = None; TransferAccountId = Some (let (YnabAccountId g) = cashAccount in LedgerAccountId g) }
            let _, splitCounterpart = seedSplitCounterpart ()
            let partnerReconciled = (seedTransferPairWith (fun p -> { p with Cleared = Reconciled })).A
            let partnerDeleted =
                let pair = seedTransferPair ()
                appendAndApply [ eventOn pair.B YnabMirror EntryDeletionObservedInYnab ] |> Async.RunSynchronously
                pair.A
            for entryId, expected in
                [ reconciled, amountReconciledReason
                  deleted, (amountRemovedReason RemovedDeleted)
                  transferWithoutPartner, amountTransferUnlinkedReason
                  splitCounterpart, amountSplitCounterpartReason
                  partnerReconciled, amountReconciledReason
                  partnerDeleted, (amountRemovedReason RemovedDeleted) ] do
                let before = eventTypesOf entryId
                Expect.equal (setAmount entryId 20.00m) (Error expected) expected
                Expect.equal (eventTypesOf entryId) before $"{expected}: kein Ereignis"
                Expect.equal (viewOf entryId).AmountLockReason (Some expected) $"{expected}: der Lesepfad nennt den Grund"

            let pair = seedTransferPair ()
            let splitWithTransfer, _ = seedSplit account [ line catA -5.00m; transferLine -7.00m ]
            for entryId, name in [ pair.A, "Übertrag A"; pair.B, "Gegenbuchung B"; splitWithTransfer, "Split mit Übertrags-Zeile" ] do
                Expect.isNone (viewOf entryId).AmountLockReason $"{name}: kein Sperrgrund"

        testCase "eine aufgeteilte Buchung geht nicht über setEntryAmount" <| fun () ->
            let account = freshAccount ()
            let entryId, _ = seedSplit account [ line catA -5.00m; line catB -7.00m ]
            Expect.equal (setAmount entryId -20.00m) (Error amountSplitRouteReason) "abgelehnt"
            Expect.equal (eventTypesOf entryId) [ "EntryObservedInYnab" ] "kein Ereignis"

        testCase "unbekannte Buchung wird abgelehnt" <| fun () ->
            Expect.equal (setAmount (newEntryId ()) -1m) (Error "Buchung nicht gefunden") "unbekannt"

        testCase "der Lesepfad: eine gewöhnliche Buchung ist änderbar" <| fun () ->
            let account = freshAccount ()
            let entryId, _ = seedPlain account
            let (EntryId guid) = entryId
            let view = getLedgerEntry guid |> Async.RunSynchronously |> Option.get
            Expect.isNone view.AmountLockReason "kein Sperrgrund"
    ]

[<Tests>]
let writeGuardTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            body ())

    // Geteilt: die In-Memory-DB (`TestGroups.InMemoryDb`), dazu die prozessweite Schreib-Sperre: jeder Fall hält
    // die Sperre fest.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Betrag: Schreib-Sperre" [

        testCase "Betrag ändern während die Schreib-Sperre gehalten ist schreibt erst nach der Freigabe" <| fun () ->
            let entryId, _ = seedPlain (freshAccount ())
            let before = eventTypesOf entryId
            LedgerWriteGuardProbe.commandWaitsForWriteGuard
                (fun () -> Expect.equal (eventTypesOf entryId) before "noch kein Ereignis während der Sperre")
                (setEntryAmount at entryId -14.50m)
            |> unwrap
            |> ignore
            Expect.equal (eventTypesOf entryId) (before @ [ "EntryAmountChangedInBb" ]) "das Ereignis nach der Freigabe"
    ]

// ============================================
// Befehle: aufgeteilte Buchung
// ============================================

[<Tests>]
let splitCommandTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            seedCategories ()
            body ())

    let setWithAmount (entryId: EntryId) (lines: TransactionSplit list) (amount: decimal) =
        setEntrySplitsWithAmount at entryId lines amount |> Async.RunSynchronously

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Betrag: aufgeteilte Buchung mit neuem Betrag (ADR 0092 Punkt 3)" [

        testCase "neuer Betrag mit gültiger Aufteilung: Betrag und Zeilen in BB, CategoryNotSent" <| fun () ->
            let account = freshAccount ()
            let entryId, _ = seedSplit account [ line catA -5.00m; line catB -7.00m ]
            let newLines = [ line catA -5.00m; line catB -9.50m ]
            let outcome = setWithAmount entryId newLines -14.50m |> unwrap
            Expect.equal outcome.Change CategoryChanged "geändert"
            Expect.equal outcome.WriteBack CategoryNotSent "nicht gesendet"
            Expect.equal
                (eventTypesOf entryId)
                [ "EntryObservedInYnab"; "EntryAmountChangedInBb"; "EntryRecategorized" ]
                "Betrag, dann Aufteilung"
            let entry = entryOf entryId
            Expect.equal entry.Amount (eur -14.50m) "Betrag in BB"
            Expect.equal entry.Splits newLines "Zeilen in BB"

        testCase "eine Aufteilung, deren Summe nicht zum neuen Betrag passt, wird abgelehnt" <| fun () ->
            let account = freshAccount ()
            let entryId, _ = seedSplit account [ line catA -5.00m; line catB -7.00m ]
            match setWithAmount entryId [ line catA -5.00m; line catB -7.00m ] -14.50m with
            | Error message -> Expect.stringContains message "weicht" "Summe weicht ab"
            | Ok _ -> failtest "muss abgelehnt werden"
            Expect.equal (eventTypesOf entryId) [ "EntryObservedInYnab" ] "kein Ereignis"

        testCase "eine unaufgeteilte Buchung geht nicht über setEntrySplitsWithAmount" <| fun () ->
            let account = freshAccount ()
            let entryId, _ = seedPlain account
            match setWithAmount entryId [ line catA -5.00m; line catB -9.50m ] -14.50m with
            | Error reason -> Expect.equal reason amountNotSplitReason "abgelehnt"
            | Ok _ -> failtest "muss abgelehnt werden"
            Expect.equal (eventTypesOf entryId) [ "EntryObservedInYnab" ] "kein Ereignis"
    ]

// ============================================
// Befehle: Betrag eines Übertrags (ledger-t4rk8, ADR 0092 Nachtrag 2026-11-10)
// ============================================

[<Tests>]
let transferCommandTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            seedCategories ()
            body ())

    let lastAmountEvent (entryId: EntryId) =
        match amountEventsOf entryId |> List.tryLast with
        | Some { Actor = actor; Body = EntryAmountChangedInBb p } -> actor, p.OldAmount, p.NewAmount
        | other -> failtest $"erwartet EntryAmountChangedInBb, war {other}"

    // Geteilt: die In-Memory-DB (`TestGroups.InMemoryDb`), Kontostände zählen über alle Buchungen eines Kontos.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Betrag: Übertrag (ledger-t4rk8)" [

        testCase "Seite A ändern: BB zieht die Gegenbuchung B im selben Schritt mit, Kontostände folgen" <| fun () ->
            let pair = seedTransferPair ()
            let outcome = setAmount pair.A -20.00m |> unwrap
            Expect.equal (outcome.CurrentAmount, outcome.AmountWriteBack) (eur -20.00m, AmountNotSent) "geändert, nicht gesendet"
            let (EntryId bGuid) = pair.B
            Expect.equal outcome.CounterpartEntryId (Some bGuid) "die Antwort nennt die mitgezogene Gegenbuchung"
            Expect.equal (lastAmountEvent pair.A) (UserInBb, eur -12.00m, eur -20.00m) "A: Alt und Neu"
            Expect.equal (lastAmountEvent pair.B) (UserInBb, eur 12.00m, eur 20.00m) "B: Alt und Neu, Actor UserInBb"
            Expect.equal ((entryOf pair.A).Amount, (entryOf pair.B).Amount) (eur -20.00m, eur 20.00m) "Zustand beider Seiten"
            Expect.equal (balanceOf pair.AAccount, balanceOf pair.BAccount) (eur -20.00m, eur 20.00m) "Kontostände beider Konten"
            for entryId in [ pair.A; pair.B ] do
                Expect.isNone (entryOf entryId).AmountWriteBackFailure "kein Fehlschlag"

        testCase "Seite B ändern: A zieht mit" <| fun () ->
            let pair = seedTransferPair ()
            let outcome = setAmount pair.B 7.50m |> unwrap
            let (EntryId aGuid) = pair.A
            Expect.equal outcome.CounterpartEntryId (Some aGuid) "A mitgezogen"
            Expect.equal ((entryOf pair.A).Amount, (entryOf pair.B).Amount) (eur -7.50m, eur 7.50m) "beide Seiten"

        testCase "Rückgängig ist derselbe Befehl: beide Seiten wieder auf −12,00 und +12,00, je ein weiteres Ereignis" <| fun () ->
            let pair = seedTransferPair ()
            setAmount pair.A -20.00m |> unwrap |> ignore
            let outcome = setAmount pair.A -12.00m |> unwrap
            Expect.equal outcome.AmountChange AmountChanged "geändert"
            Expect.equal ((entryOf pair.A).Amount, (entryOf pair.B).Amount) (eur -12.00m, eur 12.00m) "beide zurück"
            Expect.equal ((amountEventsOf pair.A).Length, (amountEventsOf pair.B).Length) (2, 2) "je zwei Änderungen"
            Expect.equal (lastAmountEvent pair.B) (UserInBb, eur 20.00m, eur 12.00m) "B zurück"

        testCase "Gegenbuchung schon auf dem Ziel: kein Ereignis an B" <| fun () ->
            let pair = seedTransferPair ()
            appendAndApply [
                eventOn pair.B UserInBb (EntryAmountChangedInBb { OldAmount = eur 12.00m; NewAmount = eur 20.00m })
            ]
            |> Async.RunSynchronously
            let before = eventTypesOf pair.B
            setAmount pair.A -20.00m |> unwrap |> ignore
            Expect.equal (eventTypesOf pair.B) before "B ohne neues Ereignis"
            Expect.equal (entryOf pair.A).Amount (eur -20.00m) "A geändert"

        testCase "Lesepfad: die Seiten von A, B und C (Partner S aufgeteilt): A und B frei, C gesperrt; die Partner der Seite" <| fun () ->
            let pair = seedTransferPair ()
            let s, c = seedSplitCounterpart ()
            let pageWith (account: LedgerAccountId) =
                let (LedgerAccountId id) = account
                getLedgerEntriesPage {
                    AccountId = Some id; Page = 0; PageSize = 100; LocallyRemoved = 0; IncludeDeleted = false
                    OnlyNeedsReview = false; OnlyAskLena = false; WithoutCategory = false; CategoryIds = []
                    DateFrom = None; DateTo = None; Search = None; AmountMin = None; AmountMax = None
                    AmountDirection = AllDirections; Sort = LedgerSort.defaultSort }
                |> Async.RunSynchronously
            let pageA, pageB, pageC = pageWith pair.AAccount, pageWith pair.BAccount, pageWith (entryOf c).AccountId
            let lockOf (page: LedgerEntryPage) (entryId: EntryId) =
                let (EntryId g) = entryId
                (page.Entries |> List.find (fun e -> e.Id = g)).AmountLockReason
            Expect.isNone (lockOf pageA pair.A) "A frei"
            Expect.isNone (lockOf pageB pair.B) "B frei"
            Expect.equal (lockOf pageC c) (Some amountSplitCounterpartReason) "C gesperrt"
            // Dieselbe Regel in den übrigen Listen des Lesepfads.
            let (EntryId cGuid), (EntryId aGuid) = c, pair.A
            let (LedgerAccountId cAccount), (LedgerAccountId aAccount) = (entryOf c).AccountId, pair.AAccount
            let lockIn (views: LedgerEntryView list) (id: Guid) = (views |> List.find (fun v -> v.Id = id)).AmountLockReason
            Expect.equal (lockIn (getLedgerEntriesForAccount cAccount |> Async.RunSynchronously) cGuid) (Some amountSplitCounterpartReason) "Kontoliste: C"
            Expect.isNone (lockIn (getLedgerEntriesForAccount aAccount |> Async.RunSynchronously) aGuid) "Kontoliste: A"
            Expect.equal (lockIn (getReviewQueue () |> Async.RunSynchronously) cGuid) (Some amountSplitCounterpartReason) "Durchgehen: C"
            let partners = loadTransferPartners [ entryOf pair.A; entryOf pair.B; entryOf c ] |> Async.RunSynchronously
            Expect.equal (partners |> Map.keys |> Set.ofSeq) (Set.ofList [ pair.A; pair.B; s ]) "alle Partner der Seite"
    ]

// ============================================
// Historie
// ============================================

[<Tests>]
let historyTests =
    testList "Betrag: Historie" [

        testCase "Betrag geändert, mit neuem und altem Betrag" <| fun () ->
            Expect.equal (ReadModel.describe changedBody) "Betrag geändert auf -14,50 EUR, vorher -12,00 EUR" "Satz"

        // ledger-zfj78: welche Ereignisse einen Betrag in die Historie geben.
        testCase "Betrag je Ereignis: Anlegen und Betragsänderung, sonst keiner" <| fun () ->
            let account = LedgerAccountId (Guid.NewGuid())
            let observed = observedPayload account
            let details =
                { OldDate = bookingDay; NewDate = bookingDay; OldAmount = eur -12.00m; NewAmount = eur -13.00m
                  OldPayee = None; NewPayee = None; OldMemo = None; NewMemo = None
                  OldAccountId = account; NewAccountId = account }
            Expect.equal (ReadModel.historyAmountOf (EntryObservedInYnab observed)) (Some (eur -12.00m)) "Spiegel angelegt"
            Expect.equal (ReadModel.historyAmountOf changedBody) (Some (eur -14.50m)) "in BB geändert: der neue"
            Expect.equal (ReadModel.historyAmountOf (EntryDetailsChangeObservedInYnab details)) (Some (eur -13.00m)) "in YNAB geändert: der neue"
            Expect.equal
                (ReadModel.historyAmountOf (EntryDetailsChangeObservedInYnab { details with NewAmount = eur -12.00m; NewPayee = Some "X" }))
                None
                "Kopfdaten ohne Betragsänderung"
            Expect.equal (ReadModel.historyAmountOf failedBody) None "Fehlschlag"
            Expect.equal (ReadModel.historyAmountOf EntryAmountWrittenBackToYnab) None "Ankunft"

        // ledger-zfj78: die beiden anderen Wege, auf denen eine Buchung entsteht, geben ihren Betrag;
        // eine aufgenommene andere Buchung und eine Split-Zeile tragen einen Betrag im Payload, der
        // aber nicht der Betrag dieser Buchung ist, und geben deshalb keinen.
        testCase "Betrag je Ereignis: Comdirect-Import und Barausgabe mit Betrag, Zusammenlegung und Split-Gegenbuchung ohne" <| fun () ->
            let account = LedgerAccountId (Guid.NewGuid())
            let imported : EntryImportedFromComdirectPayload =
                { AccountId = account; ImportId = "import-1"; ComdirectReference = "ref-1"; Date = bookingDay
                  Amount = eur -21.30m; Payee = Some "Händler"; Memo = None; Cleared = Uncleared; Approved = false
                  FlagColor = None; FlagName = None }
            let cash : CashExpenseAddedPayload =
                { AccountId = account; Date = bookingDay; Amount = eur -4.20m; Payee = Some "Bäcker"; Memo = None
                  Category = None; Cleared = Uncleared; Approved = false; ImportId = None }
            let merged : EntryMergedFromOtherObservedInYnabPayload =
                { AbsorbedEntryId = EntryId (Guid.NewGuid()); AbsorbedYnabTransactionId = "absorbed-1"
                  AbsorbedComdirectReference = None; AbsorbedPayee = Some "Händler"; AbsorbedDate = bookingDay
                  AbsorbedAmount = eur -21.30m }
            let splitCounterpart : EntrySplitTransferCounterpartObservedInYnabPayload =
                { YnabSubtransactionId = "sub-1"; CounterpartEntryId = EntryId (Guid.NewGuid())
                  CounterpartYnabTransactionId = "counterpart-1"; SplitAmount = eur -5.00m }
            Expect.equal (ReadModel.historyAmountOf (EntryImportedFromComdirect imported)) (Some (eur -21.30m)) "Comdirect-Import"
            Expect.equal (ReadModel.historyAmountOf (CashExpenseAdded cash)) (Some (eur -4.20m)) "Barausgabe"
            Expect.equal (ReadModel.historyAmountOf (EntryMergedFromOtherObservedInYnab merged)) None "aufgenommene andere Buchung"
            Expect.equal
                (ReadModel.historyAmountOf (EntrySplitTransferCounterpartObservedInYnab splitCounterpart))
                None
                "Gegenbuchung einer Split-Zeile"

        testCase "Fehlschlag und Ankunft" <| fun () ->
            Expect.equal (ReadModel.describe failedBody) "Betrag nicht in YNAB: Verbindung weg" "Fehlschlag"
            Expect.equal (ReadModel.describe EntryAmountWrittenBackToYnab) "Betrag in YNAB angekommen" "angekommen"
    ]

// ============================================
// PUT an YNAB (Fake-Handler, kein echter Aufruf)
// ============================================

type private FakeHandler(status: HttpStatusCode) =
    inherit HttpMessageHandler()
    member val Method : HttpMethod = null with get, set
    member val Url : string = "" with get, set
    member val Body : string = "" with get, set
    override this.SendAsync(request: HttpRequestMessage, _ct: Threading.CancellationToken) =
        task {
            this.Method <- request.Method
            this.Url <- request.RequestUri.ToString()
            let! body = request.Content.ReadAsStringAsync()
            this.Body <- body
            return new HttpResponseMessage(status, Content = new StringContent("{}"))
        }

[<Tests>]
let ynabClientTests =
    testList "YnabClient Betrag (Fake-Handler)" [

        testCase "Body trägt nur amount, in Milliunits als JSON-Zahl mit Vorzeichen" <| fun () ->
            let body = Ynab.buildAmountBody (eur -14.50m)
            let keys =
                Thoth.Json.Net.Decode.fromString
                    (Thoth.Json.Net.Decode.field "transaction" (Thoth.Json.Net.Decode.keyValuePairs Thoth.Json.Net.Decode.value))
                    body
                |> Result.map (List.map fst)
            Expect.equal keys (Ok [ "amount" ]) "nur amount"
            let amount =
                Thoth.Json.Net.Decode.fromString (Thoth.Json.Net.Decode.at [ "transaction"; "amount" ] Thoth.Json.Net.Decode.int) body
            Expect.equal amount (Ok -14500) "Milliunits als Zahl"
            Expect.isFalse (body.Contains "\"-14500\"") "nie als Text"

        testCase "Methode, Pfad und Fehlerzuordnung" <| fun () ->
            let send status =
                let handler = new FakeHandler(status)
                use client = new HttpClient(handler)
                handler, Ynab.sendAmount client (YnabBudgetId "budget-1") "tx-1" (eur 3.00m) |> Async.RunSynchronously
            let handler, result = send HttpStatusCode.OK
            Expect.equal result (Ok ()) "200 ist Erfolg"
            Expect.equal handler.Method HttpMethod.Put "PUT"
            Expect.stringEnds handler.Url "/budgets/budget-1/transactions/tx-1" "Pfad"
            match send HttpStatusCode.BadRequest |> snd with
            | Error (YnabError.InvalidResponse _) -> ()
            | other -> failtest $"400: {other}"
            match send HttpStatusCode.TooManyRequests |> snd with
            | Error (YnabError.RateLimitExceeded _) -> ()
            | other -> failtest $"429: {other}"
    ]
