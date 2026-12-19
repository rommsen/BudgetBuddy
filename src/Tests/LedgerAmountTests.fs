module LedgerAmountTests

// Betrag ändern im Detail (ledger-m7mye, ADR 0092):
//
//  * Prüfung an der API-Grenze (`validateAmountChange`), alle Fehler gesammelt;
//  * Ereignisse: Codec, Namen, Schema-Version;
//  * Befehle gegen In-Memory-SQLite (Gruppe `TestGroups.InMemoryDb`, Schema-Init je Testfall) mit einem
//    injizierten Push und Split-Werkzeugen, die nie YNAB erreichen und ihre Aufrufe zählen;
//  * `observe` mit Baseline (der Spiegel dreht die BB-Entscheidung nicht zurück);
//  * Historie und Lesepfad (Sperrgrund);
//  * PUT an YNAB gegen einen Fake-`HttpMessageHandler` (Betrag als JSON-Zahl in Milliunits).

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
open Server.YnabObservations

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

/// Eine in BB erfasste Barbuchung, deren Push noch aussteht (Noch nicht in YNAB).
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

/// Ein Push, der jeden Aufruf aufzeichnet und ein festes Ergebnis liefert.
type private AmountProbe(result: YnabResult<unit>) =
    member val Calls : (string * Money) list = [] with get, set
    member this.Push : AmountPush =
        fun ynabId amount ->
            async {
                this.Calls <- this.Calls @ [ ynabId, amount ]
                return result
            }

/// Die Split-Werkzeuge, aufzeichnend und mit festen Ergebnissen.
type private SplitProbe() =
    member val Deletes : string list = [] with get, set
    member val Creates : Ynab.SplitReplacement list = [] with get, set
    member val Puts = 0 with get, set
    member val CreateResult : YnabResult<string> option = None with get, set
    member this.WriteCalls = this.Deletes.Length + this.Creates.Length + this.Puts
    member this.Tools : SplitWriteTools = {
        IsTrackingAccount = fun _ -> async { return Ok false }
        PutCategory =
            fun _ _ ->
                async {
                    this.Puts <- this.Puts + 1
                    return Ok ()
                }
        PutSplits =
            fun _ _ ->
                async {
                    this.Puts <- this.Puts + 1
                    return Ok ()
                }
        Delete =
            fun id ->
                async {
                    this.Deletes <- this.Deletes @ [ id ]
                    return Ok ()
                }
        Create =
            fun request ->
                async {
                    this.Creates <- this.Creates @ [ request ]
                    return this.CreateResult |> Option.defaultWith (fun () -> Ok $"ynab-m7mye-{Guid.NewGuid()}")
                }
        TriggerMirror = ignore
    }

let private okProbe () = AmountProbe(Ok ())

let private unwrap (r: Result<'a, string>) : 'a =
    match r with
    | Ok v -> v
    | Error e -> failtest $"Befehl sollte gelingen, war: {e}"

/// Der Port für Tracking-Konten (ledger-t4rk8): kein Konto ist eines.
let private noTracking : YnabAccountId -> Async<YnabResult<bool>> = fun _ -> async { return Ok false }

let private setAmount (push: AmountPush) (entryId: EntryId) (amount: decimal) =
    setEntryAmount at (Some push) (Some noTracking) entryId amount |> Async.RunSynchronously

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

/// Der Port für Tracking-Konten mit fester Menge; zählt die Aufrufe.
type private TrackingProbe(tracking: Set<YnabAccountId>) =
    member val Calls = 0 with get, set
    member this.Check : YnabAccountId -> Async<YnabResult<bool>> =
        fun account ->
            async {
                this.Calls <- this.Calls + 1
                return Ok (tracking.Contains account)
            }

let private balanceOf (account: LedgerAccountId) : Money =
    let (LedgerAccountId guid) = account
    getLedgerAccountBalances ()
    |> Async.RunSynchronously
    |> List.find (fun b -> b.AccountId = guid)
    |> fun b -> b.Balance

let private viewOf (entryId: EntryId) : LedgerEntryView =
    let (EntryId guid) = entryId
    getLedgerEntry true false guid |> Async.RunSynchronously |> Option.get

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

        testCase "gewöhnliche Buchung: ein Ereignis mit Alt und Neu, ein Push mit dem neuen Betrag" <| fun () ->
            let account = freshAccount ()
            let entryId, ynabId = seedPlain account
            let probe = okProbe ()
            let outcome = setAmount probe.Push entryId -14.50m |> unwrap

            Expect.equal outcome.AmountChange AmountChanged "geändert"
            Expect.equal outcome.AmountWriteBack AmountSent "gesendet"
            Expect.equal outcome.PreviousAmount (eur -12.00m) "Vorzustand für Rückgängig"
            Expect.equal outcome.CurrentAmount (eur -14.50m) "neuer Betrag"
            Expect.equal (eventTypesOf entryId) [ "EntryObservedInYnab"; "EntryAmountChangedInBb" ] "ein Ereignis"
            match lastEvent entryId with
            | { Actor = UserInBb; Body = EntryAmountChangedInBb p } ->
                Expect.equal (p.OldAmount, p.NewAmount) (eur -12.00m, eur -14.50m) "Alt und Neu"
            | other -> failtest $"erwartet EntryAmountChangedInBb von UserInBb, war {other}"
            Expect.equal (entryOf entryId).Amount (eur -14.50m) "Zustand"
            Expect.equal probe.Calls [ ynabId, eur -14.50m ] "genau ein Push"

        // ledger-zfj78: die Historie trägt rechts den Betrag (§7.11), gelesen aus dem Ereignis-Log.
        testCase "die Historie trägt beim Anlegen den Betrag und bei der Änderung den neuen, sonst keinen" <| fun () ->
            let account = freshAccount ()
            let entryId, _ = seedPlain account
            setAmount (okProbe ()).Push entryId -14.50m |> unwrap |> ignore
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
            setAmount (okProbe ()).Push entryId -14.50m |> unwrap |> ignore
            Expect.equal (balance ()) (eur -14.50m) "Kontostand nachher"
            Expect.equal (activity ()) [ monthStart, eur -14.50m ] "Aktivität nachher"

        testCase "Comdirect-Import: gelingt, import_id und Bank-Referenz bleiben unverändert" <| fun () ->
            let account = freshAccount ()
            let entryId, ynabId, importId, reference = seedImported account
            let linksBefore = linksForEntry entryId |> Async.RunSynchronously
            let probe = okProbe ()
            let outcome = setAmount probe.Push entryId -31.20m |> unwrap
            Expect.equal outcome.AmountWriteBack AmountSent "gesendet"
            Expect.equal probe.Calls [ ynabId, eur -31.20m ] "Update an die verknüpfte YNAB-Buchung"
            let links = linksForEntry entryId |> Async.RunSynchronously
            Expect.equal (Set.ofList links) (Set.ofList linksBefore) "Verknüpfungen unverändert"
            Expect.equal (currentImportId links) (Some importId) "import_id bleibt"
            Expect.isTrue (links |> List.exists (fun l -> l.System = ComdirectSystem && l.Value = reference)) "Bank-Referenz bleibt"

        testCase "unveränderter Betrag: kein Ereignis, kein Push" <| fun () ->
            let account = freshAccount ()
            let entryId, _ = seedPlain account
            let probe = okProbe ()
            let outcome = setAmount probe.Push entryId -12.00m |> unwrap
            Expect.equal (outcome.AmountChange, outcome.AmountWriteBack) (AmountUnchanged, AmountNotSent) "unverändert"
            Expect.equal (eventTypesOf entryId) [ "EntryObservedInYnab" ] "kein Ereignis"
            Expect.isEmpty probe.Calls "kein Push"

        testCase "Push scheitert: der Betrag bleibt in BB, der Fehlschlag mit Grund und Baseline ist offen" <| fun () ->
            let account = freshAccount ()
            let entryId, _ = seedPlain account
            let probe = AmountProbe(Error (YnabError.NetworkError "Verbindung weg"))
            let outcome = setAmount probe.Push entryId -14.50m |> unwrap
            let reason =
                match outcome.AmountWriteBack with
                | AmountSendFailed reason -> reason
                | other -> failtest $"erwartet AmountSendFailed, war {other}"
            Expect.equal
                (eventTypesOf entryId)
                [ "EntryObservedInYnab"; "EntryAmountChangedInBb"; "EntryAmountWriteBackFailed" ]
                "Änderung zuerst, dann der Fehlschlag"
            let entry = entryOf entryId
            Expect.equal entry.Amount (eur -14.50m) "BB behält den Betrag"
            Expect.equal entry.AmountWriteBackFailure (Some { Reason = reason; BaselineAmount = eur -12.00m }) "Fehlschlag"
            let view = getLedgerEntry true false (let (EntryId g) = entryId in g) |> Async.RunSynchronously |> Option.get
            Expect.equal view.AmountWriteBackFailure (Some reason) "der Lesepfad zeigt den Grund"

        testCase "eine weitere Änderung bei offenem Fehlschlag behält die erste Baseline" <| fun () ->
            let account = freshAccount ()
            let entryId, _ = seedPlain account
            setAmount (AmountProbe(Error (YnabError.NetworkError "eins"))).Push entryId -14.50m |> unwrap |> ignore
            setAmount (AmountProbe(Error (YnabError.NetworkError "zwei"))).Push entryId -20.00m |> unwrap |> ignore
            let failure = (entryOf entryId).AmountWriteBackFailure |> Option.get
            Expect.equal failure.BaselineAmount (eur -12.00m) "erste Baseline bleibt"

        testCase "eine neue Änderung mit Erfolg beendet den offenen Fehlschlag" <| fun () ->
            let account = freshAccount ()
            let entryId, _ = seedPlain account
            setAmount (AmountProbe(Error (YnabError.NetworkError "weg"))).Push entryId -14.50m |> unwrap |> ignore
            setAmount (okProbe ()).Push entryId -15.00m |> unwrap |> ignore
            Expect.isNone (entryOf entryId).AmountWriteBackFailure "beendet"
            Expect.contains (eventTypesOf entryId) "EntryAmountWrittenBackToYnab" "Erfolg nach Fehlschlag festgehalten"

        testCase "Erneut senden schickt den aktuellen Betrag nach und beendet den Fehlschlag" <| fun () ->
            let account = freshAccount ()
            let entryId, ynabId = seedPlain account
            setAmount (AmountProbe(Error (YnabError.NetworkError "weg"))).Push entryId -14.50m |> unwrap |> ignore
            let probe = okProbe ()
            let result = retryAmountWriteBack at (Some probe.Push) (Some (SplitProbe()).Tools) entryId |> Async.RunSynchronously |> unwrap
            Expect.equal result AmountSent "gesendet"
            Expect.equal probe.Calls [ ynabId, eur -14.50m ] "der aktuelle Betrag"
            match lastEvent entryId with
            | { Actor = UserInBb; Body = EntryAmountWrittenBackToYnab } -> ()
            | other -> failtest $"erwartet EntryAmountWrittenBackToYnab, war {other}"
            Expect.isNone (entryOf entryId).AmountWriteBackFailure "beendet"

        testCase "Erneut senden ohne offenen Fehlschlag tut nichts" <| fun () ->
            let account = freshAccount ()
            let entryId, _ = seedPlain account
            let probe = okProbe ()
            let result = retryAmountWriteBack at (Some probe.Push) (Some (SplitProbe()).Tools) entryId |> Async.RunSynchronously |> unwrap
            Expect.equal result AmountNotSent "nichts zu senden"
            Expect.isEmpty probe.Calls "kein Push"

        // ledger-p4n7c (ADR 0112 Punkt 3): ohne YNAB-Ziel schreibt nur BB. Seit ledger-w3r9d (Punkt 4) wartet ohne Ziel
        // keine Buchung auf YNAB: auch eine nicht verknüpfte ist änderbar.
        testCase "ohne YNAB-Ziel: verknüpft und nicht verknüpft nur EntryAmountChangedInBb, AmountNotSent, kein Fehlschlag" <| fun () ->
            let account = freshAccount ()
            let linked, _ = seedPlain account
            let outcome = setEntryAmount at None None linked -14.50m |> Async.RunSynchronously |> unwrap
            Expect.equal outcome.AmountWriteBack AmountNotSent "nicht gesendet"
            Expect.equal outcome.AmountChange AmountChanged "geändert"
            Expect.equal outcome.CounterpartEntryId None "keine Gegenbuchung"
            Expect.equal (eventTypesOf linked) [ "EntryObservedInYnab"; "EntryAmountChangedInBb" ] "nur das Entscheidungs-Ereignis"
            Expect.equal (entryOf linked).Amount (eur -14.50m) "BB trägt den Betrag"
            Expect.isNone (entryOf linked).AmountWriteBackFailure "kein Fehlschlag"
            let unlinked = seedUnlinked account
            let before = eventTypesOf unlinked
            let unlinkedOutcome = setEntryAmount at None None unlinked -4.00m |> Async.RunSynchronously |> unwrap
            Expect.equal unlinkedOutcome.AmountChange AmountChanged "nicht verknüpft: geändert"
            Expect.equal unlinkedOutcome.AmountWriteBack AmountNotSent "nicht verknüpft: nicht gesendet"
            Expect.equal (eventTypesOf unlinked) (before @ [ "EntryAmountChangedInBb" ]) "nicht verknüpft: nur das Entscheidungs-Ereignis"
            Expect.equal (entryOf unlinked).Amount (eur -4.00m) "nicht verknüpft: BB trägt den Betrag"
            Expect.isNone (entryOf unlinked).AmountWriteBackFailure "nicht verknüpft: kein Fehlschlag"

        // Review ledger-p4n7c: ohne YNAB-Ziel schrieb der Betrag eines ganzen Übertrags sein Ereignis nur auf einer
        // Seite (das Nachziehen der Gegenbuchung läuft nur nach `AmountSent`), sobald der Tracking-Port `Ok false`
        // liefert. Das Paar wäre in BB unausgeglichen. Seit ledger-n2c7d schreibt der Befehl ohne Ziel beide Seiten in
        // einem Schritt, hier an einem Paar aus YNAB, an jeder Seite.
        testCase "ohne YNAB-Ziel: Betrag eines ganzen Übertrags an einem aus YNAB gespiegelten Paar an jeder Seite, die andere folgt im selben Schritt" <| fun () ->
            let pair = seedTransferPair ()
            let outcome = setEntryAmount at None None pair.A -20.00m |> Async.RunSynchronously |> unwrap
            Expect.equal outcome.AmountWriteBack AmountNotSent "an A: nicht gesendet"
            Expect.equal outcome.CounterpartEntryId (Some (let (EntryId g) = pair.B in g)) "an A: B nachgezogen"
            Expect.equal (entryOf pair.B).Amount (eur 20.00m) "B folgt"
            setEntryAmount at None None pair.B 15.00m |> Async.RunSynchronously |> unwrap |> ignore
            Expect.equal (entryOf pair.A).Amount (eur -15.00m) "an B: A folgt"
            for entryId in [ pair.A; pair.B ] do
                Expect.isNone (entryOf entryId).AmountWriteBackFailure "kein Fehlschlag"

        testCase "ohne YNAB-Ziel: Erneut senden tut nichts, ruft keine Split-Werkzeuge und keinen Spiegel, der Fehlschlag bleibt" <| fun () ->
            let account = freshAccount ()
            let entryId, _ = seedPlain account
            setAmount (AmountProbe(Error (YnabError.NetworkError "weg"))).Push entryId -14.50m |> unwrap |> ignore
            let before = eventTypesOf entryId
            let failure = (entryOf entryId).AmountWriteBackFailure
            Expect.isSome failure "offener Fehlschlag aus der Zeit mit Ziel"
            let mirrors = ref 0
            let throwing : SplitWriteTools = {
                IsTrackingAccount = fun _ -> failwith "IsTrackingAccount ohne YNAB-Ziel gerufen"
                PutCategory = fun _ _ -> failwith "PutCategory ohne YNAB-Ziel gerufen"
                PutSplits = fun _ _ -> failwith "PutSplits ohne YNAB-Ziel gerufen"
                Delete = fun _ -> failwith "Delete ohne YNAB-Ziel gerufen"
                Create = fun _ -> failwith "Create ohne YNAB-Ziel gerufen"
                TriggerMirror = fun () -> mirrors.Value <- mirrors.Value + 1
            }
            let result = retryAmountWriteBack at None (Some throwing) entryId |> Async.RunSynchronously |> unwrap
            Expect.equal result AmountNotSent "nicht gesendet"
            Expect.equal (eventTypesOf entryId) before "kein Ereignis"
            Expect.equal mirrors.Value 0 "kein Spiegel"
            Expect.equal (entryOf entryId).AmountWriteBackFailure failure "Fehlschlag bleibt"

        // Review ledger-h5d2n: gemischte Lage, der Push ist da, die Split-Werkzeuge nicht (der Endpoint liest sie
        // getrennt). Der Wächter `push.IsNone || tools.IsNone` gibt `AmountNotSent` ohne Aufruf zurück; ohne den
        // zweiten Teil ginge das Update einer unaufgeteilten Buchung hinaus.
        testCase "mit Push, aber ohne Split-Werkzeuge: Erneut senden bei offenem Betrags-Fehlschlag tut nichts" <| fun () ->
            let entryId, _ = seedPlain (freshAccount ())
            setAmount (AmountProbe(Error (YnabError.NetworkError "weg"))).Push entryId -14.50m |> unwrap |> ignore
            let before = eventTypesOf entryId
            let failure = (entryOf entryId).AmountWriteBackFailure
            Expect.isSome failure "offener Fehlschlag"
            let probe = okProbe ()
            let result = retryAmountWriteBack at (Some probe.Push) None entryId |> Async.RunSynchronously
            Expect.equal result (Ok AmountNotSent) "nicht gesendet"
            Expect.isEmpty probe.Calls "kein Push"
            Expect.equal (eventTypesOf entryId) before "kein Ereignis"
            Expect.equal (entryOf entryId).AmountWriteBackFailure failure "Fehlschlag bleibt"

        // Review ledger-p4n7c: der Fall oben endet auch ohne den Wächter „ohne Ziel“ in `pushAmount None`. Eine
        // aufgeteilte Buchung ginge ohne ihn in den Split-Ersatz, ein ganzer Übertrag in die Tracking-Prüfung.
        for name, seed in
            [ "einer aufgeteilten Buchung", (fun () -> fst (seedSplit (freshAccount ()) [ line catA -5.00m; line catB -7.00m ]))
              "eines ganzen Übertrags", (fun () -> (seedTransferPair ()).A) ] do
            testCase $"ohne YNAB-Ziel: Erneut senden {name} ruft keine Werkzeuge und keinen Spiegel" <| fun () ->
                let entryId = seed ()
                appendAndApply [ eventOn entryId UserInBb failedBody ] |> Async.RunSynchronously
                let before = eventTypesOf entryId
                let failure = (entryOf entryId).AmountWriteBackFailure
                Expect.isSome failure "offener Fehlschlag"
                let mirrors = ref 0
                let throwing : SplitWriteTools = {
                    IsTrackingAccount = fun _ -> failwith "IsTrackingAccount ohne YNAB-Ziel gerufen"
                    PutCategory = fun _ _ -> failwith "PutCategory ohne YNAB-Ziel gerufen"
                    PutSplits = fun _ _ -> failwith "PutSplits ohne YNAB-Ziel gerufen"
                    Delete = fun _ -> failwith "Delete ohne YNAB-Ziel gerufen"
                    Create = fun _ -> failwith "Create ohne YNAB-Ziel gerufen"
                    TriggerMirror = fun () -> mirrors.Value <- mirrors.Value + 1
                }
                Expect.equal (retryAmountWriteBack at None (Some throwing) entryId |> Async.RunSynchronously) (Ok AmountNotSent) "nicht gesendet"
                Expect.equal (eventTypesOf entryId) before "kein Ereignis"
                Expect.equal (entryOf entryId).AmountWriteBackFailure failure "Fehlschlag bleibt"
                Expect.equal mirrors.Value 0 "kein Spiegel"

        // ledger-t4rk8: die Sperrgründe nach dem Probelauf (ADR 0092, Nachtrag 2026-11-10). Ein ganzer Übertrag mit
        // Partner und ein Split mit Übertrags-Zeile sind änderbar; jede Ablehnungsregel hat eine Zeile.
        testCase "abgelehnt ohne Ereignis und ohne Aufruf: je Sperrgrund eine Zeile, Übertrag mit Partner und Split mit Übertrags-Zeile frei" <| fun () ->
            let account = freshAccount ()
            let reconciled, _ = seedWith { observedPayload account with Cleared = Reconciled }
            let deleted, _ = seedPlain account
            appendAndApply [ eventOn deleted YnabMirror EntryDeletionObservedInYnab ] |> Async.RunSynchronously
            let unlinked = seedUnlinked account
            let transferWithoutPartner, _ =
                seedWith { observedPayload account with Category = None; TransferAccountId = Some (let (YnabAccountId g) = cashAccount in LedgerAccountId g) }
            let _, splitCounterpart = seedSplitCounterpart ()
            let partnerReconciled = (seedTransferPairWith (fun p -> { p with Cleared = Reconciled })).A
            let partnerDeleted =
                let pair = seedTransferPair ()
                appendAndApply [ eventOn pair.B YnabMirror EntryDeletionObservedInYnab ] |> Async.RunSynchronously
                pair.A
            let splitPending, _ = seedSplit account [ line catA -5.00m; line catB -7.00m ]
            appendAndApply [
                eventOn splitPending UserInBb (
                    EntryCategorizationWriteBackFailed {
                        Reason = "weg"; BaselineCategory = Some catA; BaselineSplits = []
                        YnabDeletedTransactionId = None; BaselineTransferAccountId = None }
                )
            ]
            |> Async.RunSynchronously
            for entryId, expected in
                [ reconciled, amountReconciledReason
                  deleted, (amountRemovedReason RemovedInYnab)
                  unlinked, amountNotInYnabReason
                  transferWithoutPartner, amountTransferUnlinkedReason
                  splitCounterpart, amountSplitCounterpartReason
                  partnerReconciled, amountReconciledReason
                  partnerDeleted, (amountRemovedReason RemovedInYnab)
                  splitPending, amountSplitPendingReason ] do
                let before = eventTypesOf entryId
                let probe = okProbe ()
                Expect.equal (setAmount probe.Push entryId 20.00m) (Error expected) expected
                Expect.equal (eventTypesOf entryId) before $"{expected}: kein Ereignis"
                Expect.isEmpty probe.Calls $"{expected}: kein Push"
                Expect.equal (viewOf entryId).AmountLockReason (Some expected) $"{expected}: der Lesepfad nennt den Grund"

            let pair = seedTransferPair ()
            let splitWithTransfer, _ = seedSplit account [ line catA -5.00m; transferLine -7.00m ]
            for entryId, name in [ pair.A, "Übertrag A"; pair.B, "Gegenbuchung B"; splitWithTransfer, "Split mit Übertrags-Zeile" ] do
                Expect.isNone (viewOf entryId).AmountLockReason $"{name}: kein Sperrgrund"

        testCase "eine aufgeteilte Buchung geht nicht über setEntryAmount" <| fun () ->
            let account = freshAccount ()
            let entryId, _ = seedSplit account [ line catA -5.00m; line catB -7.00m ]
            let probe = okProbe ()
            Expect.equal (setAmount probe.Push entryId -20.00m) (Error amountSplitRouteReason) "abgelehnt"
            Expect.equal (eventTypesOf entryId) [ "EntryObservedInYnab" ] "kein Ereignis"
            Expect.isEmpty probe.Calls "kein Push"

        testCase "unbekannte Buchung wird abgelehnt" <| fun () ->
            Expect.equal (setAmount (okProbe ()).Push (newEntryId ()) -1m) (Error "Buchung nicht gefunden") "unbekannt"

        testCase "der Lesepfad: eine gewöhnliche Buchung ist änderbar" <| fun () ->
            let account = freshAccount ()
            let entryId, _ = seedPlain account
            let (EntryId guid) = entryId
            let view = getLedgerEntry true false guid |> Async.RunSynchronously |> Option.get
            Expect.isNone view.AmountLockReason "kein Sperrgrund"
            Expect.isNone view.AmountWriteBackFailure "nichts offen"
    ]

[<Tests>]
let writeGuardTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            body ())

    // Geteilt: die In-Memory-DB (`TestGroups.InMemoryDb`), dazu die prozessweite Schreib-Sperre: jeder Fall hält
    // einen Spiegel-Lauf fest, und Listen, die über alle Buchungen zählen, sähen seine Buchungen.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Betrag: Schreib-Sperre" [

        testCase "Betrag ändern während eines Spiegel-Laufs schreibt und pusht erst nach dem Lauf" <| fun () ->
            let entryId, _ = seedPlain (freshAccount ())
            let probe = okProbe ()
            let before = eventTypesOf entryId
            LedgerWriteGuardProbe.commandWaitsForMirror
                (fun () ->
                    Expect.equal (eventTypesOf entryId) before "noch kein Ereignis während des Laufs"
                    Expect.isEmpty probe.Calls "noch kein Push")
                (setEntryAmount at (Some probe.Push) (Some noTracking) entryId -14.50m)
            |> unwrap
            |> ignore
            Expect.equal probe.Calls.Length 1 "ein Push nach dem Lauf"

        testCase "Erneut senden während eines Spiegel-Laufs pusht und beendet den Fehlschlag erst nach dem Lauf" <| fun () ->
            let entryId, _ = seedPlain (freshAccount ())
            setAmount (AmountProbe(Error (YnabError.NetworkError "weg"))).Push entryId -14.50m |> unwrap |> ignore
            let probe = okProbe ()
            let before = eventTypesOf entryId
            LedgerWriteGuardProbe.commandWaitsForMirror
                (fun () ->
                    Expect.equal (eventTypesOf entryId) before "noch kein EntryAmountWrittenBackToYnab während des Laufs"
                    Expect.isEmpty probe.Calls "noch kein Push")
                (retryAmountWriteBack at (Some probe.Push) (Some (SplitProbe()).Tools) entryId)
            |> unwrap
            |> ignore
            Expect.equal probe.Calls.Length 1 "ein Push nach dem Lauf"
            Expect.equal (List.last (eventTypesOf entryId)) "EntryAmountWrittenBackToYnab" "Fehlschlag nach dem Lauf beendet"
    ]

// ============================================
// Befehle: aufgeteilte Buchung (Ersatz)
// ============================================

[<Tests>]
let splitCommandTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            seedCategories ()
            body ())

    let setWithAmount (probe: SplitProbe) (entryId: EntryId) (lines: TransactionSplit list) (amount: decimal) =
        setEntrySplitsWithAmount at (Some probe.Tools) entryId lines amount |> Async.RunSynchronously

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Betrag: aufgeteilte Buchung als ein Ersatz (ADR 0092 Punkt 3)" [

        testCase "neuer Betrag mit gültiger Aufteilung: DELETE, POST mit neuem Betrag und neuen Zeilen, Ersatz-import_id" <| fun () ->
            let account = freshAccount ()
            let entryId, ynabId = seedSplit account [ line catA -5.00m; line catB -7.00m ]
            let oldImportId = currentImportId (linksForEntry entryId |> Async.RunSynchronously)
            let probe = SplitProbe()
            let newLines = [ line catA -5.00m; line catB -9.50m ]
            let outcome = setWithAmount probe entryId newLines -14.50m |> unwrap
            Expect.equal outcome.Change CategoryChanged "geändert"
            Expect.equal outcome.WriteBack CategorySent "gesendet"
            Expect.equal probe.Deletes [ ynabId ] "ein DELETE der alten Buchung"
            let created = Expect.wantSome (List.tryExactlyOne probe.Creates) "ein POST"
            Expect.equal created.Amount (eur -14.50m) "POST mit neuem Betrag"
            Expect.equal created.Splits newLines "POST mit neuen Zeilen"
            Expect.equal created.ImportId (replacementImportId oldImportId) "Ersatz-import_id"
            Expect.equal
                (eventTypesOf entryId)
                [ "EntryObservedInYnab"; "EntryAmountChangedInBb"; "EntryRecategorized"; "EntryReplacementSentToYnab"; "EntryReplacedInYnab" ]
                "Betrag, Aufteilung, Ersatz"
            let entry = entryOf entryId
            Expect.equal entry.Amount (eur -14.50m) "Betrag in BB"
            Expect.equal entry.Splits newLines "Zeilen in BB"

        testCase "eine Aufteilung, deren Summe nicht zum neuen Betrag passt, wird abgelehnt" <| fun () ->
            let account = freshAccount ()
            let entryId, _ = seedSplit account [ line catA -5.00m; line catB -7.00m ]
            let probe = SplitProbe()
            match setWithAmount probe entryId [ line catA -5.00m; line catB -7.00m ] -14.50m with
            | Error message -> Expect.stringContains message "weicht" "Summe weicht ab"
            | Ok _ -> failtest "muss abgelehnt werden"
            Expect.equal (eventTypesOf entryId) [ "EntryObservedInYnab" ] "kein Ereignis"
            Expect.equal probe.WriteCalls 0 "kein Aufruf"

        // ledger-t4rk8 (ADR 0092, Nachtrag 2026-11-10): die Sperre fällt, der Betrag geht wie jeder Split als Ersatz.
        testCase "Split mit Übertrags-Zeile: Ersatz mit neuem Betrag, die Verknüpfung der Gegenbuchung ist danach leer" <| fun () ->
            let s, _ = seedSplitCounterpart ()
            Expect.isNonEmpty (entryOf s).SplitTransferCounterparts "vorher verknüpft"
            let ynabId = (linksForEntry s |> Async.RunSynchronously) |> currentYnabTransactionId |> Option.get
            let oldImportId = currentImportId (linksForEntry s |> Async.RunSynchronously)
            let target = match (entryOf s).Splits.[1].Target with ToTransfer (acc, name) -> ToTransfer (acc, name) | t -> t
            let newLines = [ line catA -5.00m; { Target = target; Amount = eur -9.50m; Memo = None } ]
            let probe = SplitProbe()
            let outcome = setWithAmount probe s newLines -14.50m |> unwrap
            Expect.equal outcome.WriteBack CategorySent "gesendet"
            Expect.equal probe.Deletes [ ynabId ] "ein DELETE der alten Buchung"
            let created = Expect.wantSome (List.tryExactlyOne probe.Creates) "ein POST"
            Expect.equal created.Amount (eur -14.50m) "POST mit neuem Betrag"
            Expect.equal created.Splits newLines "POST mit neuen Zeilen, die Übertrags-Zeile mit neuem Betrag"
            Expect.equal created.ImportId (replacementImportId oldImportId) "Ersatz-import_id"
            Expect.equal
                (eventTypesOf s |> List.filter (fun t -> t <> "EntrySplitTransferCounterpartObservedInYnab"))
                [ "EntryObservedInYnab"; "EntryAmountChangedInBb"; "EntryRecategorized"; "EntryReplacementSentToYnab"; "EntryReplacedInYnab" ]
                "Betrag, Aufteilung, Ersatz"
            let entry = entryOf s
            Expect.equal entry.Amount (eur -14.50m) "Betrag in BB"
            Expect.isEmpty entry.SplitTransferCounterparts "der Spiegel verknüpft neu (ledger-h6mer)"

        testCase "POST scheitert: Betrag und Zeilen bleiben in BB, der Betrags-Fehlschlag ist offen; Erneut senden legt nur an" <| fun () ->
            let account = freshAccount ()
            let entryId, ynabId = seedSplit account [ line catA -5.00m; line catB -7.00m ]
            let failing = SplitProbe(CreateResult = Some (Error (YnabError.NetworkError "weg")))
            let outcome = setWithAmount failing entryId [ line catA -5.00m; line catB -9.50m ] -14.50m |> unwrap
            match outcome.WriteBack with
            | CategorySendFailed _ -> ()
            | other -> failtest $"erwartet CategorySendFailed, war {other}"
            let entry = entryOf entryId
            Expect.equal entry.Amount (eur -14.50m) "BB behält den Betrag"
            Expect.equal (entry.AmountWriteBackFailure |> Option.map (fun f -> f.BaselineAmount)) (Some (eur -12.00m)) "Baseline"

            let probe = SplitProbe()
            let result = retryAmountWriteBack at (Some (okProbe ()).Push) (Some probe.Tools) entryId |> Async.RunSynchronously |> unwrap
            Expect.equal result AmountSent "gesendet"
            Expect.isEmpty probe.Deletes "kein zweites DELETE"
            Expect.equal (probe.Creates |> List.map (fun c -> c.Amount)) [ eur -14.50m ] "nur das POST mit dem neuen Betrag"
            let after = entryOf entryId
            Expect.isNone after.AmountWriteBackFailure "Betrags-Fehlschlag beendet"
            Expect.isNone after.CategorizationWriteBackFailure "Kategorie-Fehlschlag beendet"
            Expect.isFalse (failing.Deletes |> List.isEmpty) $"das erste DELETE traf {ynabId}"

        testCase "eine unaufgeteilte Buchung geht nicht über setEntrySplitsWithAmount" <| fun () ->
            let account = freshAccount ()
            let entryId, _ = seedPlain account
            let probe = SplitProbe()
            match setWithAmount probe entryId [ line catA -5.00m; line catB -9.50m ] -14.50m with
            | Error _ -> ()
            | Ok _ -> failtest "muss abgelehnt werden"
            Expect.equal probe.WriteCalls 0 "kein Aufruf"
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

        testCase "Seite A ändern: ein Update mit der YNAB-Id von A, danach zieht BB die Gegenbuchung B mit, Kontostände folgen" <| fun () ->
            let pair = seedTransferPair ()
            let probe = okProbe ()
            let outcome = setAmount probe.Push pair.A -20.00m |> unwrap
            Expect.equal probe.Calls [ pair.AYnabId, eur -20.00m ] "genau ein Update, mit der Id von A"
            Expect.equal (outcome.CurrentAmount, outcome.AmountWriteBack) (eur -20.00m, AmountSent) "gesendet"
            let (EntryId bGuid) = pair.B
            Expect.equal outcome.CounterpartEntryId (Some bGuid) "die Antwort nennt die mitgezogene Gegenbuchung"
            Expect.equal (lastAmountEvent pair.A) (UserInBb, eur -12.00m, eur -20.00m) "A: Alt und Neu"
            Expect.equal (lastAmountEvent pair.B) (UserInBb, eur 12.00m, eur 20.00m) "B: Alt und Neu, Actor UserInBb"
            Expect.equal ((entryOf pair.A).Amount, (entryOf pair.B).Amount) (eur -20.00m, eur 20.00m) "Zustand beider Seiten"
            Expect.equal (balanceOf pair.AAccount, balanceOf pair.BAccount) (eur -20.00m, eur 20.00m) "Kontostände beider Konten"

        testCase "Seite B ändern: ein Update mit der YNAB-Id von B, A zieht mit" <| fun () ->
            let pair = seedTransferPair ()
            let probe = okProbe ()
            setAmount probe.Push pair.B 7.50m |> unwrap |> ignore
            Expect.equal probe.Calls [ pair.BYnabId, eur 7.50m ] "ein Update mit der Id von B"
            Expect.equal ((entryOf pair.A).Amount, (entryOf pair.B).Amount) (eur -7.50m, eur 7.50m) "beide Seiten"

        testCase "Rückgängig ist derselbe Befehl: beide Seiten wieder auf −12,00 und +12,00, je ein weiteres Ereignis" <| fun () ->
            let pair = seedTransferPair ()
            setAmount (okProbe ()).Push pair.A -20.00m |> unwrap |> ignore
            let outcome = setAmount (okProbe ()).Push pair.A -12.00m |> unwrap
            Expect.equal outcome.AmountChange AmountChanged "geändert"
            Expect.equal ((entryOf pair.A).Amount, (entryOf pair.B).Amount) (eur -12.00m, eur 12.00m) "beide zurück"
            Expect.equal ((amountEventsOf pair.A).Length, (amountEventsOf pair.B).Length) (2, 2) "je zwei Änderungen"
            Expect.equal (lastAmountEvent pair.B) (UserInBb, eur 20.00m, eur 12.00m) "B zurück"

        testCase "Update scheitert: nur A trägt den Fehlschlag, B bleibt; Erneut senden zieht B danach nach" <| fun () ->
            let pair = seedTransferPair ()
            let bEventsBefore = eventTypesOf pair.B
            let outcome = setAmount (AmountProbe(Error (YnabError.NetworkError "weg"))).Push pair.A -20.00m |> unwrap
            Expect.isNone outcome.CounterpartEntryId "nichts mitgezogen"
            Expect.equal (List.last (eventTypesOf pair.A)) "EntryAmountWriteBackFailed" "Fehlschlag an A"
            Expect.equal (entryOf pair.A).Amount (eur -20.00m) "A behält den neuen Betrag"
            Expect.equal (eventTypesOf pair.B) bEventsBefore "B ohne neues Ereignis"
            Expect.equal (entryOf pair.B).Amount (eur 12.00m) "B auf dem alten Betrag"

            // Ein zweiter, ebenfalls scheiternder Versuch zieht B nicht nach.
            let failing = AmountProbe(Error (YnabError.NetworkError "wieder weg"))
            let again = retryAmountWriteBack at (Some failing.Push) (Some (SplitProbe()).Tools) pair.A |> Async.RunSynchronously |> unwrap
            Expect.equal again (AmountSendFailed (describeAmountPushError (YnabError.NetworkError "wieder weg"))) "wieder gescheitert"
            Expect.equal (eventTypesOf pair.B) bEventsBefore "B nach dem zweiten Fehlschlag ohne neues Ereignis"
            Expect.equal (entryOf pair.B).Amount (eur 12.00m) "B weiter auf dem alten Betrag"

            let probe = okProbe ()
            let result = retryAmountWriteBack at (Some probe.Push) (Some (SplitProbe()).Tools) pair.A |> Async.RunSynchronously |> unwrap
            Expect.equal result AmountSent "gesendet"
            Expect.equal probe.Calls [ pair.AYnabId, eur -20.00m ] "Update mit der Id von A"
            Expect.equal (lastAmountEvent pair.B) (UserInBb, eur 12.00m, eur 20.00m) "B zieht nach"
            Expect.equal (entryOf pair.B).Amount (eur 20.00m) "B auf dem neuen Betrag"

        // Bug (Review ledger-t4rk8): „Erneut senden“ prüfte die Gegenbuchung nicht. Wurde sie nach dem Fehlschlag
        // abgeglichen, in YNAB gelöscht oder lag ein Konto außerhalb des Budgets, ging das Update trotzdem hinaus und
        // YNAB änderte die Gegenbuchung mit.
        testCase "Erneut senden: Gegenbuchung inzwischen abgeglichen, gelöscht oder auf einem Tracking-Konto, abgelehnt ohne Update und Ereignis" <| fun () ->
            let plainTools (_: TransferPair) = (SplitProbe()).Tools
            let reconcileB (pair: TransferPair) =
                appendAndApply [
                    eventOn pair.B YnabMirror (EntryClearedStateChangeObservedInYnab { OldCleared = Cleared; NewCleared = Reconciled })
                ]
                |> Async.RunSynchronously
            let deleteB (pair: TransferPair) =
                appendAndApply [ eventOn pair.B YnabMirror EntryDeletionObservedInYnab ] |> Async.RunSynchronously
            let trackingB (pair: TransferPair) =
                { (SplitProbe()).Tools with IsTrackingAccount = (TrackingProbe(Set.ofList [ pair.BYnabAccount ])).Check }
            let cases = [
                ("abgeglichen", reconcileB, plainTools, amountReconciledReason)
                ("in YNAB gelöscht", deleteB, plainTools, (amountRemovedReason RemovedInYnab))
                ("Tracking-Konto", ignore, trackingB, amountTrackingTransferReason)
            ]
            for name, change, tools, expected in cases do
                let pair = seedTransferPair ()
                setAmount (AmountProbe(Error (YnabError.NetworkError "weg"))).Push pair.A -20.00m |> unwrap |> ignore
                change pair
                let before = eventTypesOf pair.A, eventTypesOf pair.B
                let probe = okProbe ()
                let result = retryAmountWriteBack at (Some probe.Push) (Some (tools pair)) pair.A |> Async.RunSynchronously
                Expect.equal result (Error expected) $"{name}: abgelehnt"
                Expect.isEmpty probe.Calls $"{name}: kein Update"
                Expect.equal (eventTypesOf pair.A, eventTypesOf pair.B) before $"{name}: kein Ereignis"

        // Bug (Review ledger-t4rk8): stand die Gegenbuchung schon auf dem Ziel, blieb ihr offener Betrags-Fehlschlag
        // stehen, obwohl YNAB sie mit dem Update der anderen Seite auf diesen Betrag gezogen hat.
        testCase "Gegenbuchung schon auf dem Ziel mit offenem Fehlschlag: nach dem Update der anderen Seite ist er beendet" <| fun () ->
            let pair = seedTransferPair ()
            setAmount (AmountProbe(Error (YnabError.NetworkError "weg"))).Push pair.B 20.00m |> unwrap |> ignore
            Expect.isSome (entryOf pair.B).AmountWriteBackFailure "B: Fehlschlag offen"
            Expect.equal (entryOf pair.A).Amount (eur -12.00m) "A unverändert"
            let outcome = setAmount (okProbe ()).Push pair.A -20.00m |> unwrap
            let (EntryId bGuid) = pair.B
            Expect.equal outcome.CounterpartEntryId (Some bGuid) "B mitgezogen"
            Expect.isNone (entryOf pair.B).AmountWriteBackFailure "B: Fehlschlag beendet"
            Expect.equal (entryOf pair.B).Amount (eur 20.00m) "B auf dem Ziel"
            let last = (loadEventsForEntry pair.B |> Async.RunSynchronously |> List.last).Event
            Expect.equal (last.Actor, last.Body) (UserInBb, EntryAmountWrittenBackToYnab) "B: angekommen, Actor UserInBb"

        // Intakt: ohne offenen Fehlschlag bekommt eine Gegenbuchung auf dem Ziel kein Ereignis.
        testCase "Gegenbuchung schon auf dem Ziel ohne Fehlschlag: kein Ereignis an B" <| fun () ->
            let pair = seedTransferPair ()
            appendAndApply [
                eventOn pair.B UserInBb (EntryAmountChangedInBb { OldAmount = eur 12.00m; NewAmount = eur 20.00m })
            ]
            |> Async.RunSynchronously
            let before = eventTypesOf pair.B
            setAmount (okProbe ()).Push pair.A -20.00m |> unwrap |> ignore
            Expect.equal (eventTypesOf pair.B) before "B ohne neues Ereignis"

        // Gegenprobe: im Fehlerzweig der Tracking-Prüfung weiterprüfen statt sperren macht diesen Test rot.
        testCase "Konten-Abruf scheitert: abgelehnt mit „Das Konto konnte nicht geprüft werden“, ohne Ereignis und ohne Update" <| fun () ->
            let pair = seedTransferPair ()
            let probe = okProbe ()
            let before = eventTypesOf pair.A, eventTypesOf pair.B
            let failing : YnabAccountId -> Async<YnabResult<bool>> = fun _ -> async { return Error (YnabError.NetworkError "weg") }
            let result = setEntryAmount at (Some probe.Push) (Some failing) pair.A -20.00m |> Async.RunSynchronously
            Expect.equal result (Error (accountCheckFailedText (YnabError.NetworkError "weg"))) "abgelehnt mit Grund"
            Expect.stringStarts (accountCheckFailedText (YnabError.NetworkError "weg")) "Das Konto konnte nicht geprüft werden: " "Satz"
            Expect.equal (eventTypesOf pair.A, eventTypesOf pair.B) before "kein Ereignis"
            Expect.isEmpty probe.Calls "kein Update"

        // Bug (Review ledger-h5d2n): der Endpoint liest Push und Split-Werkzeuge getrennt. Ändert sich die
        // Einstellung zwischen beiden Lesungen, kommt `Some push` mit Tracking-Port `None`. `amountLockReason` nahm
        // das als „kein Tracking-Konto“, ein ganzer Übertrag mit Tracking-Konto bekam das Update an YNAB ohne die
        // Sperre aus ledger-t4rk8. Jetzt lehnt der Befehl geschlossen ab, mit dem Satz von vor ledger-h5d2n.
        testCase "mit Push, aber ohne Tracking-Port: Betrag eines ganzen Übertrags abgelehnt, ohne Ereignis und ohne Update" <| fun () ->
            let pair = seedTransferPair ()
            let probe = okProbe ()
            let before = eventTypesOf pair.A, eventTypesOf pair.B
            let result = setEntryAmount at (Some probe.Push) None pair.A -20.00m |> Async.RunSynchronously
            Expect.equal
                result
                (Error "Das Konto konnte nicht geprüft werden: YNAB-Token ungültig (HTTP 401)")
                "geschlossen abgelehnt"
            Expect.equal (eventTypesOf pair.A, eventTypesOf pair.B) before "kein Ereignis"
            Expect.isEmpty probe.Calls "kein Update"

        testCase "Tracking-Konto auf einer der beiden Seiten: abgelehnt ohne Ereignis und ohne Update" <| fun () ->
            for side in [ "A"; "B" ] do
                let pair = seedTransferPair ()
                let tracking = TrackingProbe(Set.ofList [ (if side = "A" then pair.AYnabAccount else pair.BYnabAccount) ])
                let probe = okProbe ()
                let before = eventTypesOf pair.A, eventTypesOf pair.B
                let result = setEntryAmount at (Some probe.Push) (Some tracking.Check) pair.A -20.00m |> Async.RunSynchronously
                Expect.equal result (Error amountTrackingTransferReason) $"Tracking auf {side}"
                Expect.equal (eventTypesOf pair.A, eventTypesOf pair.B) before $"{side}: kein Ereignis"
                Expect.isEmpty probe.Calls $"{side}: kein Update"

        testCase "eine gewöhnliche Buchung fragt den Tracking-Port nicht" <| fun () ->
            let entryId, _ = seedPlain (freshAccount ())
            let tracking = TrackingProbe(Set.empty)
            setEntryAmount at (Some (okProbe ()).Push) (Some tracking.Check) entryId -14.50m |> Async.RunSynchronously |> unwrap |> ignore
            Expect.equal tracking.Calls 0 "kein Konten-Abruf"

        testCase "Lesepfad: die Seiten von A, B und C (Partner S aufgeteilt): A und B frei, C gesperrt; die Partner der Seite" <| fun () ->
            let pair = seedTransferPair ()
            let s, c = seedSplitCounterpart ()
            let pageWith (account: LedgerAccountId) =
                let (LedgerAccountId id) = account
                getLedgerEntriesPage true false {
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
            Expect.equal (lockIn (getLedgerEntriesForAccount true false cAccount |> Async.RunSynchronously) cGuid) (Some amountSplitCounterpartReason) "Kontoliste: C"
            Expect.isNone (lockIn (getLedgerEntriesForAccount true false aAccount |> Async.RunSynchronously) aGuid) "Kontoliste: A"
            Expect.equal (lockIn (getReviewQueue true false |> Async.RunSynchronously) cGuid) (Some amountSplitCounterpartReason) "Durchgehen: C"
            let partners = loadTransferPartners [ entryOf pair.A; entryOf pair.B; entryOf c ] |> Async.RunSynchronously
            Expect.equal (partners |> Map.keys |> Set.ofSeq) (Set.ofList [ pair.A; pair.B; s ]) "alle Partner der Seite"
    ]

[<Tests>]
let transferMirrorTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            body ())

    let observation (ynabId: string) (account: YnabAccountId) (amount: decimal) (other: YnabAccountId) (otherId: string) : YnabObservation = {
        YnabTransactionId = ynabId; AccountId = account; ImportId = None; Date = bookingDay; Amount = eur amount
        Payee = Some "Transfer"; Memo = None; Category = None; Splits = []; MatchedYnabTransactionId = None
        SplitTransfers = []; Cleared = Cleared; TransferAccountId = Some other; TransferYnabTransactionId = Some otherId
        Deleted = false; Approved = true; FlagColor = None; FlagName = None }

    // Geteilt: die In-Memory-DB (`TestGroups.InMemoryDb`), dazu die prozessweite Schreib-Sperre des Spiegel-Laufs.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Betrag: Übertrag und Spiegel (ledger-t4rk8)" [

        testCase "nach dem Ändern zeigt YNAB beide Seiten auf dem neuen Betrag: der Spiegel schreibt auf A und B nichts" <| fun () ->
            let ynabA, ynabB = YnabAccountId (Guid.NewGuid()), YnabAccountId (Guid.NewGuid())
            let idA, idB = $"ynab-t4rk8-a-{Guid.NewGuid()}", $"ynab-t4rk8-b-{Guid.NewGuid()}"
            let budgetId = YnabBudgetId $"budget-t4rk8-{Guid.NewGuid()}"
            let fetchers (knowledge: int64) (observations: YnabObservation list) : MirrorFetchers = {
                emptyMirrorFetchers with
                    FetchAccounts =
                        fun _ ->
                            async.Return (
                                Ok {
                                    Accounts = [
                                        { AccountId = ynabA; Name = "Girokonto"; Closed = false; Deleted = false; TransferPayeeId = None }
                                        { AccountId = ynabB; Name = "Tagesgeld"; Closed = false; Deleted = false; TransferPayeeId = None }
                                    ]
                                    ServerKnowledge = knowledge })
                    FetchTransactions = fun _ -> async.Return (Ok { Observations = observations; ServerKnowledge = knowledge })
            }
            let pairAt (amount: decimal) = [ observation idA ynabA -amount ynabB idB; observation idB ynabB amount ynabA idA ]
            runMirror at (fetchers 1L (pairAt 12.00m)) budgetId |> Async.RunSynchronously |> unwrap |> ignore
            let a = findEntryByLink YnabSystem idA |> Async.RunSynchronously |> Option.get
            let b = findEntryByLink YnabSystem idB |> Async.RunSynchronously |> Option.get
            Expect.equal (entryOf a).TransferEntryId (Some b) "verknüpft"

            setAmount (okProbe ()).Push a -20.00m |> unwrap |> ignore
            let before = eventTypesOf a, eventTypesOf b
            let summary = runMirror at (fetchers 2L (pairAt 20.00m)) budgetId |> Async.RunSynchronously |> unwrap
            Expect.equal summary.ChangedEntries 0 "keine geänderte Buchung"
            Expect.equal (eventTypesOf a, eventTypesOf b) before "kein neues Ereignis auf A und B"
            Expect.equal ((entryOf a).Amount, (entryOf b).Amount) (eur -20.00m, eur 20.00m) "beide bleiben"
    ]

// ============================================
// Spiegel: observe mit Baseline
// ============================================

let private observationOf (entry: Entry) (amount: Money) : YnabObservation = {
    YnabTransactionId = "ynab-x"
    AccountId = YnabAccountId (Guid.NewGuid())
    ImportId = None
    Date = entry.Date
    Amount = amount
    Payee = entry.Payee
    Memo = entry.Memo
    Category = entry.Category
    Splits = entry.Splits
    MatchedYnabTransactionId = None
    SplitTransfers = []
    Cleared = entry.Cleared
    TransferAccountId = None
    TransferYnabTransactionId = None
    Deleted = false
    Approved = entry.Approved
    FlagColor = entry.FlagColor
    FlagName = entry.FlagName
}

let private contextOf (entry: Entry) : ObservationContext =
    { EntryId = entry.Id; AccountId = entry.AccountId; TransferAccountId = entry.TransferAccountId; ObservedAt = at }

let private entryAfter (events: LedgerEventBody list) : Entry =
    let entryId = newEntryId ()
    (eventOn entryId YnabMirror (EntryObservedInYnab (observedPayload (LedgerAccountId (Guid.NewGuid())))))
    :: (events |> List.map (eventOn entryId UserInBb))
    |> replay
    |> Option.get

let private replayWith (entry: Entry) (events: LedgerEvent list) : Entry =
    events |> List.fold (fun state ev -> Some (apply state ev)) (Some entry) |> Option.get

[<Tests>]
let observeTests =
    testList "Betrag: Spiegel mit Baseline (ADR 0092, wie ADR 0055)" [

        testCase "nach dem Push zeigt YNAB den neuen Betrag: kein Ereignis, die BB-Entscheidung bleibt" <| fun () ->
            let entry = entryAfter [ changedBody ]
            let events = observe (contextOf entry) (Some entry) (observationOf entry (eur -14.50m))
            Expect.isEmpty events "nichts zu erzählen"

        testCase "offener Fehlschlag, YNAB zeigt noch die Baseline: kein Ereignis, der Betrag bleibt" <| fun () ->
            let entry = entryAfter [ changedBody; failedBody ]
            let events = observe (contextOf entry) (Some entry) (observationOf entry (eur -12.00m))
            Expect.isEmpty events "YNAB hat den Push nie gesehen"
            Expect.equal (replayWith entry events).Amount (eur -14.50m) "BB-Betrag bleibt"

        testCase "offener Fehlschlag, andere Kopfdaten ändern sich: der BB-Betrag wird nicht überschrieben" <| fun () ->
            let entry = entryAfter [ changedBody; failedBody ]
            let obs = { observationOf entry (eur -12.00m) with Payee = Some "Anderer Payee" }
            let after = replayWith entry (observe (contextOf entry) (Some entry) obs)
            Expect.equal after.Payee (Some "Anderer Payee") "Payee gespiegelt"
            Expect.equal after.Amount (eur -14.50m) "Betrag bleibt der BB-Stand"
            Expect.isSome after.AmountWriteBackFailure "Fehlschlag bleibt"

        testCase "offener Fehlschlag, YNAB zeigt den BB-Stand: der Fehlschlag endet, Actor YnabMirror" <| fun () ->
            let entry = entryAfter [ changedBody; failedBody ]
            let events = observe (contextOf entry) (Some entry) (observationOf entry (eur -14.50m))
            Expect.equal (events |> List.map (fun e -> eventTypeName e.Body, e.Actor)) [ "EntryAmountWrittenBackToYnab", YnabMirror ] "nur das Ende"
            Expect.isNone (replayWith entry events).AmountWriteBackFailure "beendet"

        testCase "ein später in YNAB geänderter Betrag wird übernommen, auch mit offenem Fehlschlag" <| fun () ->
            let entry = entryAfter [ changedBody ]
            let after = replayWith entry (observe (contextOf entry) (Some entry) (observationOf entry (eur -20.00m)))
            Expect.equal after.Amount (eur -20.00m) "YNAB gewinnt"

            let failing = entryAfter [ changedBody; failedBody ]
            let events = observe (contextOf failing) (Some failing) (observationOf failing (eur -20.00m))
            Expect.equal (events |> List.map (fun e -> eventTypeName e.Body)) [ "EntryDetailsChangeObservedInYnab" ] "Beobachtung"
            let afterFailing = replayWith failing events
            Expect.equal afterFailing.Amount (eur -20.00m) "YNABs Stand"
            Expect.isNone afterFailing.AmountWriteBackFailure "Fehlschlag beendet"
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
