module LedgerTransferTests

// Buchung zum Übertrag machen und zurück (ledger-qvjvs).
//
// Gruppen:
//  * reine Domäne: `apply` der beiden Ereignisse, Codec, `observe` mit offenem Fehlschlag;
//  * Befehle gegen In-Memory-SQLite (Gruppe `TestGroups.InMemoryDb`, Schema-Init je Testfall) mit injiziertem PUT,
//    der nie YNAB erreicht und seine Aufrufe aufzeichnet; die Ziele stehen in `ledger_accounts` (ledger-a7k4t);
//  * der Spiegel nach dem Push: Gegenbuchung wird verknüpft, keine fremde zweite Buchung;
//  * der PUT an YNAB gegen einen Fake-`HttpMessageHandler`;
//  * die Validierung an der API-Grenze.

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
open Server.YnabObservations
open Server.YnabClient

let private eur (amount: decimal) = { Amount = amount; Currency = "EUR" }
let private at = DateTime(2026, 11, 8, 10, 0, 0, DateTimeKind.Utc)

let private catA : CategoryRef =
    { CategoryId = YnabCategoryId (Guid.Parse "0195c000-0000-7000-8000-00000000aa01"); CategoryName = "Lebensmittel" }

let private catB : CategoryRef =
    { CategoryId = YnabCategoryId (Guid.Parse "0195c000-0000-7000-8000-00000000aa02"); CategoryName = "Drogerie" }

let private eventOn (entryId: EntryId) (actor: Actor) (body: LedgerEventBody) : LedgerEvent =
    { EntryId = entryId; OccurredAt = at; Actor = actor; Body = body }

/// Ein Satz Konten je Testfall in `ledger_accounts` (ledger-a7k4t: die Ziele prüft BB gegen das Kassenbuch): das
/// eigene (Girokonto), ein Ziel (Tagesgeld), ein zweites (Bar), ein geschlossenes und eines ohne Übertrags-Payee.
type private Accounts = {
    Own: YnabAccountId
    Ledger: LedgerAccountId
    Target: YnabAccountId
    TargetLedger: LedgerAccountId
    Second: YnabAccountId
    /// Das Kassenbuch-Konto zu `Second` (ADR 0118: Übertragsziele sind Kassenbuch-Konten).
    SecondLedger: LedgerAccountId
    Closed: YnabAccountId
    NoPayee: YnabAccountId
    NoPayeeLedger: LedgerAccountId
}

let private saveMirrored (ledger: LedgerAccountId) (acc: YnabAccountId) (name: string) (closed: bool) (payee: string option) =
    saveMirroredAccount { Id = ledger; Name = name; Kind = BankAccount; BudgetAxis = InBudget; Link = YnabMirrored acc; Closed = closed } payee None
    |> Async.RunSynchronously

let private freshAccounts () : Accounts =
    let id () = YnabAccountId (Guid.NewGuid())
    let own, target, second, closed, noPayee = id (), id (), id (), id (), id ()
    let ledger, targetLedger = LedgerAccountId (Guid.NewGuid()), LedgerAccountId (Guid.NewGuid())
    let secondLedger, noPayeeLedger = LedgerAccountId (Guid.NewGuid()), LedgerAccountId (Guid.NewGuid())
    saveMirrored ledger own "Girokonto" false (Some "payee-own")
    saveMirrored targetLedger target "Tagesgeld ING" false (Some "payee-tagesgeld")
    saveMirrored secondLedger second "Bar" false (Some "payee-bar")
    saveMirrored (LedgerAccountId (Guid.NewGuid())) closed "Altes Konto" true (Some "payee-alt")
    saveMirrored noPayeeLedger noPayee "Ohne Payee" false None
    { Own = own; Ledger = ledger; Target = target; TargetLedger = targetLedger; Second = second; SecondLedger = secondLedger
      Closed = closed; NoPayee = noPayee; NoPayeeLedger = noPayeeLedger }

let private observedPayload (accounts: Accounts) (ynabTxId: string) : EntryObservedInYnabPayload = {
    AccountId = accounts.Ledger
    YnabTransactionId = ynabTxId
    ImportId = None
    Date = DateTime(2026, 11, 4, 0, 0, 0, DateTimeKind.Utc)
    Amount = eur -500.00m
    Payee = Some "Rewe"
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

let private seedCategories () =
    upsertCategories [
        for c in [ catA; catB ] ->
            { Id = c.CategoryId; Name = c.CategoryName; GroupName = "Alltag"; Available = None; Hidden = false }
    ]
    |> Async.RunSynchronously

/// Eine mit YNAB verknüpfte Buchung mit Kategorie A auf dem eigenen Konto.
let private seedLinked (accounts: Accounts) : EntryId * string =
    let entryId = newEntryId ()
    let ynabId = $"ynab-qvjvs-{Guid.NewGuid()}"
    appendAndApply [ eventOn entryId YnabMirror (EntryObservedInYnab (observedPayload accounts ynabId)) ]
    |> Async.RunSynchronously
    entryId, ynabId

let private entryOf (entryId: EntryId) : Entry = loadEntry entryId |> Async.RunSynchronously |> Option.get

let private eventTypesOf (entryId: EntryId) : string list =
    loadEventsForEntry entryId |> Async.RunSynchronously |> List.map (fun r -> r.EventType)

/// Werkzeuge, die jeden PUT aufzeichnen und ein festes Ergebnis liefern. YNABs Payee-Liste (Rückfall für ein Ziel ohne
/// gespeicherte Übertrags-Payee) zählt ihre Aufrufe und scheitert, bis ein Test sie setzt.
type private TransferProbe(result: YnabResult<unit>) =
    member val Calls : (string * TransferWrite) list = [] with get, set
    member val PayeesResult : YnabResult<YnabPayee list> = Error (YnabError.NetworkError "keine Payees im Test") with get, set
    member val PayeeCalls = 0 with get, set
    member this.Tools : TransferWriteTools =
        { Push =
            fun ynabId write ->
                async {
                    this.Calls <- this.Calls @ [ ynabId, write ]
                    return result
                }
          FetchPayees =
            fun () ->
                async {
                    this.PayeeCalls <- this.PayeeCalls + 1
                    return this.PayeesResult
                } }

/// Split-Werkzeuge, die der Übertrags-Weg nie braucht.
let private noSplit : SplitWriteTools =
    let error = YnabError.NetworkError "kein Split im Test"
    { IsTrackingAccount = fun _ -> async { return Error error }
      PutCategory = fun _ _ -> async { return Error error }
      PutSplits = fun _ _ -> async { return Error error }
      Delete = fun _ -> async { return Error error }
      Create = fun _ -> async { return Error error }
      TriggerMirror = ignore }

let private okCategoryPush : CategoryPush = fun _ _ -> async { return Ok () }

let private unwrap (r: Result<'a, string>) : 'a =
    match r with
    | Ok v -> v
    | Error e -> failtest $"Befehl sollte gelingen, war: {e}"

let private setTransfer (probe: TransferProbe) (entryId: EntryId) (target: YnabAccountId) =
    setEntryTransfer at (Some probe.Tools) ignore entryId target |> Async.RunSynchronously

let private setCategory (probe: TransferProbe) (entryId: EntryId) (target: CategoryRef option) =
    setEntryCategory at (Some okCategoryPush) (Some probe.Tools) entryId (target |> Option.map (fun c -> c.CategoryId))
    |> Async.RunSynchronously

// ============================================
// Domäne
// ============================================

/// Konten ohne Datenbank, nur für die reinen Domänen-Tests.
let private freshAccountsPure () : Accounts =
    let id () = YnabAccountId (Guid.NewGuid())
    { Own = id (); Ledger = LedgerAccountId (Guid.NewGuid()); Target = id (); TargetLedger = LedgerAccountId (Guid.NewGuid())
      Second = id (); SecondLedger = LedgerAccountId (Guid.NewGuid()); Closed = id (); NoPayee = id ()
      NoPayeeLedger = LedgerAccountId (Guid.NewGuid()) }

let private baseEntry () : Entry =
    let entryId = newEntryId ()
    apply None (eventOn entryId YnabMirror (EntryObservedInYnab (observedPayload (freshAccountsPure ()) "ynab-pure")))

let private setBody (oldTarget: LedgerAccountId option) (target: LedgerAccountId) (name: string) (oldPayee: string option) =
    EntryTransferTargetSetInBb {
        OldCategory = None
        OldPayee = oldPayee
        OldTransferAccountId = oldTarget
        NewTransferAccountId = target
        NewTransferAccountName = name
        TransferPayeeId = Some "payee"
        CounterpartEntryId = None
        NewPayee = Some (transferPayeeName name)
    }

[<Tests>]
let transferDomainTests =
    testList "Übertrag in BB: Domäne (ledger-qvjvs)" [

        testCase "zum Übertrag: ohne Kategorie, mit Ziel, Payee wie YNAB, der Payee davor bleibt gemerkt" <| fun () ->
            let entry = baseEntry ()
            let target = LedgerAccountId (Guid.NewGuid())
            let after = apply (Some entry) (eventOn entry.Id UserInBb (setBody None target "Tagesgeld ING" entry.Payee))
            Expect.isNone after.Category "keine Kategorie"
            Expect.equal after.TransferAccountId (Some target) "Ziel"
            Expect.equal after.Payee (Some "Transfer : Tagesgeld ING") "Payee wie YNAB"
            Expect.equal after.PayeeBeforeTransfer (Some "Rewe") "Payee davor"

        testCase "ein Zielwechsel behält den Payee vor dem ersten Übertrag" <| fun () ->
            let entry = baseEntry ()
            let a, b = LedgerAccountId (Guid.NewGuid()), LedgerAccountId (Guid.NewGuid())
            let first = apply (Some entry) (eventOn entry.Id UserInBb (setBody None a "A" entry.Payee))
            let second = apply (Some first) (eventOn entry.Id UserInBb (setBody (Some a) b "B" first.Payee))
            Expect.equal second.TransferAccountId (Some b) "neues Ziel"
            Expect.equal second.PayeeBeforeTransfer (Some "Rewe") "nicht \"Transfer : A\""

        testCase "zurück: Kategorie und Payee aus BB, kein Ziel, keine Gegenbuchung" <| fun () ->
            let entry = baseEntry ()
            let a = LedgerAccountId (Guid.NewGuid())
            let transfer = apply (Some entry) (eventOn entry.Id UserInBb (setBody None a "A" entry.Payee))
            let linked = { transfer with TransferEntryId = Some (newEntryId ()) }
            let back =
                apply (Some linked) (
                    eventOn entry.Id UserInBb (
                        EntryTransferTargetClearedInBb {
                            OldTransferAccountId = a
                            NewCategory = Some catB
                            OldPayee = linked.Payee
                            NewPayee = Some "Rewe"
                        }))
            Expect.equal back.Category (Some catB) "Kategorie"
            Expect.equal back.Payee (Some "Rewe") "Payee aus BB"
            Expect.isNone back.TransferAccountId "kein Ziel"
            Expect.isNone back.TransferEntryId "keine Gegenbuchung"
            Expect.isNone back.PayeeBeforeTransfer "nichts mehr gemerkt"

        testCase "beide Ereignisse überstehen Codec und Typnamen" <| fun () ->
            let a = LedgerAccountId (Guid.NewGuid())
            let bodies = [
                setBody (Some a) a "Tagesgeld ING" (Some "Rewe")
                EntryTransferTargetClearedInBb { OldTransferAccountId = a; NewCategory = None; OldPayee = Some "Transfer : X"; NewPayee = Some "Rewe" }
            ]
            for body in bodies do
                let decoded = decodePayload noYnabAccountResolution (eventTypeName body) (schemaVersion body) (encodePayload body)
                Expect.equal decoded (Ok body) (eventTypeName body)

        testCase "die Baseline des Fehlschlags trägt das Ziel, ältere Ereignisse ohne Feld lesen sich als None" <| fun () ->
            let a = LedgerAccountId (Guid.NewGuid())
            let body =
                EntryCategorizationWriteBackFailed
                    { Reason = "weg"; BaselineCategory = None; BaselineSplits = []; YnabDeletedTransactionId = None; BaselineTransferAccountId = Some a }
            Expect.equal (decodePayload noYnabAccountResolution (eventTypeName body) (schemaVersion body) (encodePayload body)) (Ok body) "mit Ziel"
            match decodePayload noYnabAccountResolution "EntryCategorizationWriteBackFailed" 1 """{"reason":"alt","baselineCategory":null,"baselineSplits":[]}""" with
            | Ok (EntryCategorizationWriteBackFailed p) -> Expect.isNone p.BaselineTransferAccountId "alt: None"
            | other -> failtest $"{other}"

        testCase "observe bei offenem Fehlschlag eines Zielwechsels: YNAB zeigt noch das alte Ziel, kein Ereignis" <| fun () ->
            let entry = baseEntry ()
            let a, b = LedgerAccountId (Guid.NewGuid()), LedgerAccountId (Guid.NewGuid())
            let onA = apply (Some entry) (eventOn entry.Id UserInBb (setBody None a "A" entry.Payee))
            let onB = apply (Some onA) (eventOn entry.Id UserInBb (setBody (Some a) b "B" onA.Payee))
            let failed =
                apply (Some onB) (
                    eventOn entry.Id UserInBb (
                        EntryCategorizationWriteBackFailed
                            { Reason = "weg"; BaselineCategory = None; BaselineSplits = []; YnabDeletedTransactionId = None; BaselineTransferAccountId = Some a }))
            // ADR 0118: der Spiegel-Lauf gibt YNABs Ziel umgeschlüsselt im Kontext mit.
            let ctx (target: LedgerAccountId) =
                { EntryId = entry.Id; AccountId = entry.AccountId; TransferAccountId = Some target; ObservedAt = at }
            let obs (LedgerAccountId target) (payee: string) : YnabObservation = {
                YnabTransactionId = "ynab-pure"; AccountId = YnabAccountId (Guid.NewGuid()); ImportId = None
                Date = entry.Date; Amount = entry.Amount; Payee = Some payee; Memo = entry.Memo; Category = None
                Splits = []; MatchedYnabTransactionId = None; SplitTransfers = []; Cleared = entry.Cleared; TransferAccountId = Some (YnabAccountId target)
                TransferYnabTransactionId = None; Deleted = false; Approved = true; FlagColor = None; FlagName = None }
            let stillA = observe (ctx a) (Some failed) (obs a "Transfer : B")
            Expect.isEmpty stillA "YNAB hat den Push nie gesehen, Fehlschlag bleibt"
            let arrived = observe (ctx b) (Some failed) (obs b "Transfer : B")
            Expect.equal (arrived |> List.map (fun e -> eventTypeName e.Body)) [ "EntryCategorizationWrittenBackToYnab" ] "angekommen"

        // Regressionstest (Review nach ledger-g6x1m): Ein in BB gesetzter Übertrag an einer Buchung ohne Payee hat weder
        // `PayeeBeforeTransfer` noch ein Ziel in der Baseline. `observe` verglich deshalb nur die Kategorie und las eine
        // Beobachtung ohne Kategorie und ohne Ziel als „angekommen“, obwohl YNAB keinen Übertrag hat.
        testCase "observe bei offenem Fehlschlag eines Übertrags ohne Payee: eine Beobachtung ohne Ziel gilt nicht als geschrieben" <| fun () ->
            let entry = { baseEntry () with Payee = None }
            let b = LedgerAccountId (Guid.NewGuid())
            let onB = apply (Some entry) (eventOn entry.Id UserInBb (setBody None b "B" None))
            let failed =
                apply (Some onB) (
                    eventOn entry.Id UserInBb (
                        EntryCategorizationWriteBackFailed
                            { Reason = "weg"; BaselineCategory = Some catA; BaselineSplits = []; YnabDeletedTransactionId = None; BaselineTransferAccountId = None }))
            Expect.isNone failed.PayeeBeforeTransfer "ohne Payee davor"
            let ctx (target: LedgerAccountId option) =
                { EntryId = entry.Id; AccountId = entry.AccountId; TransferAccountId = target; ObservedAt = at }
            let obs (category: CategoryRef option) (target: LedgerAccountId option) : YnabObservation = {
                YnabTransactionId = "ynab-pure"; AccountId = YnabAccountId (Guid.NewGuid()); ImportId = None
                Date = entry.Date; Amount = entry.Amount; Payee = failed.Payee; Memo = entry.Memo; Category = category
                Splits = []; MatchedYnabTransactionId = None; SplitTransfers = []; Cleared = entry.Cleared
                TransferAccountId = target |> Option.map (fun (LedgerAccountId g) -> YnabAccountId g)
                TransferYnabTransactionId = None; Deleted = false; Approved = true; FlagColor = None; FlagName = None }
            let types events = events |> List.map (fun (e: LedgerEvent) -> eventTypeName e.Body)
            Expect.isFalse
                (types (observe (ctx None) (Some failed) (obs None None)) |> List.contains "EntryCategorizationWrittenBackToYnab")
                "ohne Kategorie und ohne Ziel ist der Übertrag nicht angekommen"
            Expect.isEmpty (observe (ctx None) (Some failed) (obs (Some catA) None)) "Baseline: YNAB hat den Push nie gesehen"
            Expect.equal (types (observe (ctx (Some b)) (Some failed) (obs None (Some b)))) [ "EntryCategorizationWrittenBackToYnab" ] "mit Ziel angekommen"

        // Die bewusste Ausnahme in `observe`: ein Übertrag ins Tracking-Konto trägt eine Kategorie. Sein offener
        // Kategorie-Fehlschlag vergleicht nur die Kategorie; das Ziel, das YNAB unverändert zeigt, zählt nicht.
        testCase "observe bei offenem Kategorie-Fehlschlag eines Übertrags mit Kategorie: nur die Kategorie zählt" <| fun () ->
            let tracking = LedgerAccountId (Guid.NewGuid())
            let entry = { baseEntry () with TransferAccountId = Some tracking }
            let failed =
                apply (Some { entry with Category = Some catB }) (
                    eventOn entry.Id UserInBb (
                        EntryCategorizationWriteBackFailed
                            { Reason = "weg"; BaselineCategory = Some catA; BaselineSplits = []; YnabDeletedTransactionId = None; BaselineTransferAccountId = None }))
            let ctx = { EntryId = entry.Id; AccountId = entry.AccountId; TransferAccountId = Some tracking; ObservedAt = at }
            let obs (category: CategoryRef) : YnabObservation = {
                YnabTransactionId = "ynab-pure"; AccountId = YnabAccountId (Guid.NewGuid()); ImportId = None
                Date = entry.Date; Amount = entry.Amount; Payee = entry.Payee; Memo = entry.Memo; Category = Some category
                Splits = []; MatchedYnabTransactionId = None; SplitTransfers = []; Cleared = entry.Cleared
                TransferAccountId = (let (LedgerAccountId g) = tracking in Some (YnabAccountId g))
                TransferYnabTransactionId = None; Deleted = false; Approved = true; FlagColor = None; FlagName = None }
            Expect.isEmpty (observe ctx (Some failed) (obs catA)) "Baseline: kein Ereignis, Fehlschlag bleibt"
            Expect.equal
                (observe ctx (Some failed) (obs catB) |> List.map (fun e -> eventTypeName e.Body))
                [ "EntryCategorizationWrittenBackToYnab" ]
                "angekommen"
    ]

// ============================================
// Befehle
// ============================================

[<Tests>]
let transferCommandTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            seedCategories ()
            body ())

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Übertrag in BB: Befehle (ledger-qvjvs)" [

        testCase "zum Übertrag: erst das Ereignis, dann der PUT mit der transfer_payee_id des Ziels und ohne Kategorie" <| fun () ->
            let accounts = freshAccounts ()
            let entryId, ynabId = seedLinked accounts
            let mutable typesAtPush = []
            let probe = TransferProbe(Ok ())
            let tools =
                { probe.Tools with
                    Push = fun id write -> typesAtPush <- eventTypesOf entryId; probe.Tools.Push id write }
            let outcome = setEntryTransfer at (Some tools) ignore entryId accounts.Target |> Async.RunSynchronously |> unwrap
            Expect.equal outcome.Change CategoryChanged "geändert"
            Expect.equal outcome.WriteBack CategorySent "gesendet"
            Expect.equal outcome.Previous (Some { CategoryId = catA.CategoryId; CategoryName = catA.CategoryName }) "vorher Kategorie A"
            Expect.isNone outcome.PreviousTransferAccountId "vorher kein Übertrag"
            Expect.equal typesAtPush [ "EntryObservedInYnab"; "EntryTransferTargetSetInBb" ] "Ereignis vor dem Push"
            Expect.equal probe.Calls [ ynabId, MakeTransfer "payee-tagesgeld" ] "PUT mit der Übertrags-Payee, ohne Kategorie"
            Expect.equal probe.PayeeCalls 0 "mit gespeicherter Übertrags-Payee fragt BB YNABs Payee-Liste nicht"
            let recorded = loadEventsForEntry entryId |> Async.RunSynchronously |> List.last
            Expect.equal recorded.Event.Actor UserInBb "Actor"
            match recorded.Event.Body with
            | EntryTransferTargetSetInBb p ->
                Expect.equal p.NewTransferAccountId accounts.TargetLedger "Ziel als Kassenbuch-Konto (ADR 0118)"
                Expect.equal p.TransferPayeeId (Some "payee-tagesgeld") "Payee-Id"
                Expect.equal p.OldCategory (Some catA) "alte Kategorie"
            | other -> failtest $"{other}"
            let entry = entryOf entryId
            Expect.equal entry.TransferAccountId (Some accounts.TargetLedger) "Zustand: Ziel als Kassenbuch-Konto"
            Expect.isNone entry.Category "Zustand: ohne Kategorie"
            let view = Ledger.QueryHandlers.getLedgerEntry true false (let (EntryId g) = entryId in g) |> Async.RunSynchronously |> Option.get
            Expect.isTrue view.IsTransfer "die Liste zeigt einen Übertrag"
            Expect.equal view.TransferAccountId (Some (let (YnabAccountId g) = accounts.Target in g)) "Detail kennt das Ziel"

        // ADR 0118 (ledger-bvrw9): `toView` lässt das Ziel leer, jeder Leseweg setzt es mit `withYnabTransferTarget`.
        // An der Remoting-Grenze steht die YNAB-Konto-Id, nicht die Kassenbuch-Konto-Id.
        testCase "jeder Leseweg der Liste zeigt das Übertragsziel als YNAB-Konto" <| fun () ->
            let accounts = freshAccounts ()
            let (YnabAccountId targetYnab), (LedgerAccountId targetLedger) = accounts.Target, accounts.TargetLedger
            Expect.notEqual targetYnab targetLedger "YNAB- und Kassenbuch-Guid verschieden"
            let entryId = newEntryId ()
            appendAndApply [
                eventOn entryId YnabMirror (
                    EntryObservedInYnab {
                        observedPayload accounts $"ynab-qvjvs-{Guid.NewGuid()}" with
                            Category = None; TransferAccountId = Some accounts.TargetLedger; Approved = false })
            ]
            |> Async.RunSynchronously
            let (EntryId entryGuid), (LedgerAccountId own) = entryId, accounts.Ledger
            let pick (views: Shared.Domain.LedgerEntryView list) = views |> List.tryFind (fun v -> v.Id = entryGuid)
            let query : LedgerEntryPageQuery =
                { AccountId = Some own; Page = 0; PageSize = 100; LocallyRemoved = 0; IncludeDeleted = false
                  OnlyNeedsReview = false; OnlyAskLena = false; WithoutCategory = false; CategoryIds = []; DateFrom = None
                  DateTo = None; Search = None; AmountMin = None; AmountMax = None; AmountDirection = AllDirections
                  Sort = LedgerSort.defaultSort }
            let ways : (string * (unit -> Shared.Domain.LedgerEntryView option)) list = [
                "getLedgerEntriesForAccount", fun () -> Ledger.QueryHandlers.getLedgerEntriesForAccount true false own |> Async.RunSynchronously |> pick
                "getReviewQueue", fun () -> Ledger.QueryHandlers.getReviewQueue true false |> Async.RunSynchronously |> pick
                "getLedgerEntriesPage", fun () -> (Ledger.QueryHandlers.getLedgerEntriesPage true false query |> Async.RunSynchronously).Entries |> pick
                "getLedgerEntry", fun () -> Ledger.QueryHandlers.getLedgerEntry true false entryGuid |> Async.RunSynchronously
            ]
            for name, load in ways do
                match load () with
                | Some view -> Expect.equal view.TransferAccountId (Some targetYnab) name
                | None -> failtest $"{name}: Buchung fehlt"

        testCase "Ablehnungen ohne Ereignis und ohne PUT, jede mit eigenem Satz" <| fun () ->
            let accounts = freshAccounts ()
            let expectRejected (entryId: EntryId) (target: YnabAccountId) (expected: string) =
                let before = eventTypesOf entryId
                let probe = TransferProbe(Ok ())
                match setTransfer probe entryId target with
                | Error reason -> Expect.equal reason expected expected
                | Ok o -> failtest $"sollte abgelehnt werden ({expected}), war {o}"
                Expect.isEmpty probe.Calls $"kein PUT ({expected})"
                Expect.equal (eventTypesOf entryId) before $"kein Ereignis ({expected})"
                // Nur die fehlende Übertrags-Payee fragt YNAB (Rückfall, hier scheiternd); jede andere Ablehnung vorher.
                let expectedPayeeCalls = if expected = Server.Validation.transferNoPayeeText then 1 else 0
                Expect.equal probe.PayeeCalls expectedPayeeCalls $"YNABs Payee-Liste ({expected})"

            // unbekannte Buchung
            let probe = TransferProbe(Ok ())
            Expect.equal (setTransfer probe (newEntryId ()) accounts.Target) (Error "Buchung nicht gefunden") "unbekannt"
            Expect.isEmpty probe.Calls "unbekannt: kein PUT"

            // in YNAB gelöscht
            let deleted, _ = seedLinked accounts
            appendAndApply [ eventOn deleted YnabMirror EntryDeletionObservedInYnab ] |> Async.RunSynchronously
            expectRejected deleted accounts.Target "Die Buchung ist in YNAB gelöscht"

            // nicht verknüpft
            let unlinked = newEntryId ()
            appendAndApply [
                eventOn unlinked QuickAdd (
                    CashExpenseAdded {
                        AccountId = accounts.Ledger; Date = at; Amount = eur -3m; Payee = Some "Kiosk"; Memo = None
                        Category = None; Cleared = Uncleared; Approved = false; ImportId = None })
            ]
            |> Async.RunSynchronously
            expectRejected unlinked accounts.Target transferNotLinkedReason

            // das eigene Konto, geschlossen, unbekannt, ohne Übertrags-Payee, jedes gegen `ledger_accounts`
            let linked, _ = seedLinked accounts
            expectRejected linked accounts.Own Server.Validation.transferOwnAccountText
            expectRejected linked accounts.Closed Server.Validation.transferTargetNotBudgetText
            expectRejected linked (YnabAccountId (Guid.NewGuid())) Server.Validation.transferTargetNotBudgetText
            expectRejected linked accounts.NoPayee Server.Validation.transferNoPayeeText

            // Split: die Kategorie ist nicht änderbar
            let split, _ = seedLinked accounts
            appendAndApply [
                eventOn split UserInBb (
                    EntryRecategorized {
                        OldCategory = Some catA; NewCategory = None; OldSplits = []
                        NewSplits = [
                            { Target = ToCategory (catA.CategoryId, catA.CategoryName); Amount = eur -300m; Memo = None }
                            { Target = ToCategory (catB.CategoryId, catB.CategoryName); Amount = eur -200m; Memo = None }
                        ]
                        OldPayee = Some "Rewe"; NewPayee = Some "Rewe"; SplitTransferCounterparts = None })
            ]
            |> Async.RunSynchronously
            expectRejected split accounts.Target transferSplitReason

        // Review ledger-a7k4t (A6): Ein Ziel, dessen Übertrags-Payee der Spiegel noch nicht geschrieben hat (zwischen
        // Deploy und erstem Spiegel-Lauf), lehnte BB mit „Für das Zielkonto gibt es in YNAB keinen Übertrags-Payee“ ab,
        // obwohl YNAB sie kennt. Jetzt holt BB sie einmal aus YNABs Payee-Liste.
        testCase "ein Ziel ohne gespeicherte Übertrags-Payee: liefert YNAB sie, geht der Übertrag mit ihr hinaus" <| fun () ->
            let accounts = freshAccounts ()
            let entryId, ynabId = seedLinked accounts
            let fetched = Guid.NewGuid()
            let probe = TransferProbe(Ok ())
            probe.PayeesResult <-
                Ok [ { Id = YnabPayeeId (Guid.NewGuid()); Name = "Transfer : Tagesgeld ING"; TransferAccountId = Some accounts.Target }
                     { Id = YnabPayeeId fetched; Name = "Transfer : Ohne Payee"; TransferAccountId = Some accounts.NoPayee } ]
            let outcome = setTransfer probe entryId accounts.NoPayee |> unwrap
            Expect.equal outcome.Change CategoryChanged "geändert"
            Expect.equal probe.PayeeCalls 1 "YNABs Payee-Liste genau einmal"
            Expect.equal probe.Calls [ ynabId, MakeTransfer (string fetched) ] "PUT mit der Übertrags-Payee aus YNAB"
            match (loadEventsForEntry entryId |> Async.RunSynchronously |> List.last).Event.Body with
            | EntryTransferTargetSetInBb p -> Expect.equal p.TransferPayeeId (Some (string fetched)) "das Ereignis trägt sie"
            | other -> failtest $"{other}"

        testCase "ein Ziel ohne gespeicherte Übertrags-Payee: scheitert YNAB oder kennt sie nicht, bleibt die heutige Ablehnung" <| fun () ->
            let accounts = freshAccounts ()
            let entryId, _ = seedLinked accounts
            for label, payees in [ "YNAB scheitert", Error (YnabError.NetworkError "weg"); "YNAB kennt sie nicht", Ok [] ] do
                let before = eventTypesOf entryId
                let probe = TransferProbe(Ok ())
                probe.PayeesResult <- payees
                Expect.equal (setTransfer probe entryId accounts.NoPayee) (Error Server.Validation.transferNoPayeeText) $"{label}: der heutige Satz"
                Expect.equal probe.PayeeCalls 1 $"{label}: einmal gefragt"
                Expect.isEmpty probe.Calls $"{label}: kein PUT"
                Expect.equal (eventTypesOf entryId) before $"{label}: kein Ereignis"

        testCase "dasselbe Ziel noch einmal: kein Ereignis, kein PUT" <| fun () ->
            let accounts = freshAccounts ()
            let entryId, _ = seedLinked accounts
            setTransfer (TransferProbe(Ok ())) entryId accounts.Target |> unwrap |> ignore
            let before = eventTypesOf entryId
            let probe = TransferProbe(Ok ())
            let outcome = setTransfer probe entryId accounts.Target |> unwrap
            Expect.equal outcome.Change CategoryUnchanged "unverändert"
            Expect.isEmpty probe.Calls "kein PUT"
            Expect.equal (eventTypesOf entryId) before "kein Ereignis"

        testCase "scheitert der PUT: Fehlschlag mit Grund im Log und im Detail, Erneut senden löst ihn auf" <| fun () ->
            let accounts = freshAccounts ()
            let entryId, ynabId = seedLinked accounts
            let failing = TransferProbe(Error (YnabError.InvalidResponse "kaputt"))
            let outcome = setTransfer failing entryId accounts.Target |> unwrap
            let reason =
                match outcome.WriteBack with
                | CategorySendFailed r -> r
                | other -> failtest $"erwartet CategorySendFailed, war {other}"
            Expect.stringContains reason "kaputt" "Grund"
            Expect.equal
                (eventTypesOf entryId)
                [ "EntryObservedInYnab"; "EntryTransferTargetSetInBb"; "EntryCategorizationWriteBackFailed" ]
                "Änderung, dann Fehlschlag"
            let failure = (entryOf entryId).CategorizationWriteBackFailure |> Option.get
            Expect.equal failure.BaselineCategory (Some catA) "Baseline: Kategorie A"
            Expect.isNone failure.BaselineTransferAccountId "Baseline: kein Übertrag"
            let view = Ledger.QueryHandlers.getLedgerEntry true false (let (EntryId g) = entryId in g) |> Async.RunSynchronously |> Option.get
            Expect.equal view.CategorizationWriteBackFailure (Some reason) "das Detail zeigt den Grund"
            let ok = TransferProbe(Ok ())
            let retried =
                retryCategorizationOrSplitWriteBack at (Some okCategoryPush) (Some noSplit) (Some ok.Tools) entryId
                |> Async.RunSynchronously
                |> unwrap
            Expect.equal retried CategorySent "gesendet"
            Expect.equal ok.Calls [ ynabId, MakeTransfer "payee-tagesgeld" ] "Erneut senden schickt den Übertrag"
            Expect.isNone (entryOf entryId).CategorizationWriteBackFailure "aufgelöst"
            Expect.equal (eventTypesOf entryId |> List.last) "EntryCategorizationWrittenBackToYnab" "Erfolg im Log"

        // Regressionstest (Review nach ledger-g6x1m): An einer Buchung ohne Payee blieb `PayeeBeforeTransfer` nach dem
        // Setzen `None`, der gescheiterte PUT schrieb die Baseline ohne Ziel. „Erneut senden“ hielt den Fehlschlag
        // deshalb für einen Kategorie-Fehlschlag und schickte `category_id = null` statt des Übertrags; YNAB hatte danach
        // keinen Übertrag, die Gegenbuchung in BB wartete für immer.
        testCase "scheitert der PUT an einer Buchung ohne Payee, schickt Erneut senden den Übertrag und keine Kategorie" <| fun () ->
            let accounts = freshAccounts ()
            let entryId = newEntryId ()
            let ynabId = $"ynab-qvjvs-{Guid.NewGuid()}"
            appendAndApply [ eventOn entryId YnabMirror (EntryObservedInYnab { observedPayload accounts ynabId with Payee = None }) ]
            |> Async.RunSynchronously
            let failing = TransferProbe(Error (YnabError.InvalidResponse "kaputt"))
            setTransfer failing entryId accounts.Target |> unwrap |> ignore
            Expect.isNone (entryOf entryId).PayeeBeforeTransfer "ohne Payee davor"
            Expect.isNone ((entryOf entryId).CategorizationWriteBackFailure |> Option.bind (fun f -> f.BaselineTransferAccountId)) "Baseline ohne Ziel"
            let ok = TransferProbe(Ok ())
            let mutable categoryPushes = []
            let categoryPush : CategoryPush = fun id category -> async { categoryPushes <- categoryPushes @ [ id, category ]; return Ok () }
            let retried =
                retryCategorizationOrSplitWriteBack at (Some categoryPush) (Some noSplit) (Some ok.Tools) entryId
                |> Async.RunSynchronously
                |> unwrap
            Expect.equal retried CategorySent "gesendet"
            Expect.isEmpty categoryPushes "keine Kategorie"
            Expect.equal ok.Calls [ ynabId, MakeTransfer "payee-tagesgeld" ] "Erneut senden schickt den Übertrag"
            Expect.isNone (entryOf entryId).CategorizationWriteBackFailure "aufgelöst"

        // Regressionstest (Review nach ledger-qvjvs): "Erneut senden" nach einem gescheiterten
        // Übertrag prüfte nur die Übertrags-Payee. Ein inzwischen geschlossenes Zielkonto ging
        // ungeprüft als PUT hinaus. Seit ledger-a7k4t gibt es keine Tracking-Konten mehr (ADR 0107
        // Nachtrag Punkt 2), geschlossen ist der Zustand in `ledger_accounts`.
        testCase "Erneut senden prüft das Ziel wie beim Setzen: ein inzwischen geschlossenes geht nicht hinaus" <| fun () ->
            let accounts = freshAccounts ()
            let entryId, _ = seedLinked accounts
            let failing = TransferProbe(Error (YnabError.InvalidResponse "kaputt"))
            setTransfer failing entryId accounts.Target |> unwrap |> ignore
            saveMirrored accounts.TargetLedger accounts.Target "Tagesgeld ING" true None
            let probe = TransferProbe(Ok ())
            let before = eventTypesOf entryId
            let retried =
                retryCategorizationOrSplitWriteBack at (Some okCategoryPush) (Some noSplit) (Some probe.Tools) entryId
                |> Async.RunSynchronously
            Expect.equal retried (Error Server.Validation.transferTargetNotBudgetText) "abgelehnt"
            Expect.isEmpty probe.Calls "kein PUT"
            Expect.equal (eventTypesOf entryId) before "kein Ereignis"
            Expect.isSome (entryOf entryId).CategorizationWriteBackFailure "Fehlschlag bleibt offen"

        testCase "zurück auf eine Kategorie: category_id und der Payee aus BB, kein Übertrags-Payee" <| fun () ->
            let accounts = freshAccounts ()
            let entryId, ynabId = seedLinked accounts
            setTransfer (TransferProbe(Ok ())) entryId accounts.Target |> unwrap |> ignore
            let probe = TransferProbe(Ok ())
            let outcome = setCategory probe entryId (Some catB) |> unwrap
            Expect.equal outcome.Change CategoryChanged "geändert"
            Expect.equal outcome.PreviousTransferAccountId (Some accounts.Target) "vorher Übertrag, für Rückgängig"
            Expect.equal probe.Calls [ ynabId, BackToCategory (Some catB.CategoryId, Some "Rewe") ] "Kategorie und Payee"
            Expect.equal (eventTypesOf entryId |> List.last) "EntryTransferTargetClearedInBb" "Ereignis"
            let entry = entryOf entryId
            Expect.equal entry.Category (Some catB) "Kategorie"
            Expect.equal entry.Payee (Some "Rewe") "Payee aus BB"
            Expect.isNone entry.TransferAccountId "kein Übertrag mehr"

        testCase "ein Übertrag aus YNAB: zurück auf eine Kategorie wird abgelehnt, ein neues Ziel geht" <| fun () ->
            let accounts = freshAccounts ()
            let entryId = newEntryId ()
            let ynabId = $"ynab-qvjvs-{Guid.NewGuid()}"
            let payload =
                { observedPayload accounts ynabId with
                    Category = None
                    Payee = Some "Transfer : Bar"
                    TransferAccountId = Some accounts.SecondLedger }
            appendAndApply [ eventOn entryId YnabMirror (EntryObservedInYnab payload) ] |> Async.RunSynchronously
            let probe = TransferProbe(Ok ())
            Expect.equal (setCategory probe entryId (Some catB)) (Error transferUnknownPayeeReason) "abgelehnt"
            Expect.isEmpty probe.Calls "kein PUT"
            let outcome = setTransfer probe entryId accounts.Target |> unwrap
            Expect.equal outcome.PreviousTransferAccountId (Some accounts.Second) "vorher Bar"
            Expect.equal probe.Calls [ ynabId, MakeTransfer "payee-tagesgeld" ] "neues Ziel"
            Expect.isNone (entryOf entryId).PayeeBeforeTransfer "kein Payee davor"

        // Regressionstest (ledger-h5d2n): ohne YNAB-Ziel schrieb `setEntryTransfer` über die abgelehnten Werkzeuge
        // `EntryTransferTargetSetInBb` und danach einen Fehlschlag, den „Erneut senden“ ohne Ziel nicht behebt. Seit
        // ledger-n2c7d setzt der Befehl ohne Ziel den Übertrag nur in BB, auch ohne Verknüpfung und ohne Übertrags-Payee,
        // und es entsteht kein Fehlschlag.
        testCase "ohne YNAB-Ziel: Übertrag gesetzt ohne Fehlschlag, verknüpft und nicht verknüpft, Ziel mit und ohne Übertrags-Payee" <| fun () ->
            let accounts = freshAccounts ()
            let linked, _ = seedLinked accounts
            let unlinked = newEntryId ()
            appendAndApply [
                eventOn unlinked UserInBb (
                    CashExpenseAdded {
                        AccountId = accounts.Ledger
                        Date = DateTime(2026, 11, 4, 0, 0, 0, DateTimeKind.Utc)
                        Amount = eur -500.00m
                        Payee = Some "Rewe"
                        Memo = None
                        Category = Some catA
                        Cleared = Uncleared
                        Approved = false
                        ImportId = None
                    }
                )
            ]
            |> Async.RunSynchronously
            for entryId, name in [ linked, "verknüpft"; unlinked, "nicht verknüpft" ] do
                for target, targetLedger, targetName in
                    [ accounts.Target, accounts.TargetLedger, "mit Übertrags-Payee"
                      accounts.NoPayee, accounts.NoPayeeLedger, "ohne Übertrags-Payee" ] do
                    let outcome = setEntryTransfer at None ignore entryId target |> Async.RunSynchronously |> unwrap
                    Expect.equal outcome.WriteBack CategoryNotSent $"{name}, {targetName}: nicht gesendet"
                    let entry = entryOf entryId
                    Expect.equal entry.TransferAccountId (Some targetLedger) $"{name}, {targetName}: Übertrag gesetzt"
                    Expect.isNone entry.CategorizationWriteBackFailure $"{name}, {targetName}: kein Fehlschlag"
                    Expect.isFalse
                        (eventTypesOf entryId |> List.exists (fun t -> t = "EntryCategorizationWriteBackFailed"))
                        $"{name}, {targetName}: kein Fehlschlag-Ereignis"

        // Review ledger-h5d2n: ohne YNAB-Ziel gehen die Sperren der Buchung der Ablehnung „ohne YNAB“ vor (README). Eine
        // aufgeteilte oder in YNAB gelöschte Buchung nennt ihren eigenen Grund.
        testCase "ohne YNAB-Ziel: aufgeteilte und in YNAB gelöschte Buchung nennen zuerst ihren eigenen Sperrgrund" <| fun () ->
            let accounts = freshAccounts ()
            let split = newEntryId ()
            let splitPayload =
                { observedPayload accounts $"ynab-h5d2n-{Guid.NewGuid()}" with
                    Category = None
                    Splits = [
                        { Target = ToCategory (catA.CategoryId, catA.CategoryName); Amount = eur -200.00m; Memo = None }
                        { Target = ToCategory (catB.CategoryId, catB.CategoryName); Amount = eur -300.00m; Memo = None }
                    ] }
            appendAndApply [ eventOn split YnabMirror (EntryObservedInYnab splitPayload) ] |> Async.RunSynchronously
            let deleted, _ = seedLinked accounts
            appendAndApply [ eventOn deleted YnabMirror EntryDeletionObservedInYnab ] |> Async.RunSynchronously
            for entryId, expected in
                [ split, "Die Buchung ist aufgeteilt, ein Übertrag geht nur für eine einzelne Buchung"
                  deleted, "Die Buchung ist in YNAB gelöscht" ] do
                let before = eventTypesOf entryId
                Expect.equal
                    (setEntryTransfer at None ignore entryId accounts.Target |> Async.RunSynchronously)
                    (Error expected)
                    $"abgelehnt mit „{expected}“"
                Expect.equal (eventTypesOf entryId) before $"kein Ereignis ({expected})"
    ]

// ============================================
// Schreib-Sperre gegen den Spiegel-Lauf (ADR 0055 Punkt 6, ledger-vfr4h)
// ============================================
//
// Ohne Sperre sähe ein Spiegel-Lauf zwischen `EntryTransferTargetSetInBb` und dem PUT den alten
// YNAB-Stand und schriebe ihn als Änderung aus YNAB zurück.

[<Tests>]
let transferWriteGuardTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            seedCategories ()
            body ())

    // Geteilt: die In-Memory-DB (`TestGroups.InMemoryDb`), dazu die prozessweite Schreib-Sperre: jeder Fall hält
    // einen Spiegel-Lauf fest, und Listen, die über alle Buchungen zählen, sähen seine Buchungen.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Übertrag in BB: Schreib-Sperre" [
        testCase "zum Übertrag während eines Spiegel-Laufs schreibt das Ereignis und den PUT erst nach dem Lauf" <| fun () ->
            let accounts = freshAccounts ()
            let entryId, ynabId = seedLinked accounts
            let before = eventTypesOf entryId
            let probe = TransferProbe(Ok ())
            let result =
                LedgerWriteGuardProbe.commandWaitsForMirror
                    (fun () ->
                        Expect.equal (eventTypesOf entryId) before "noch kein Ereignis während des Laufs"
                        Expect.isEmpty probe.Calls "noch kein PUT")
                    (setEntryTransfer at (Some probe.Tools) ignore entryId accounts.Target)
            Expect.equal (unwrap result).WriteBack CategorySent "gesendet"
            Expect.equal (eventTypesOf entryId) (before @ [ "EntryTransferTargetSetInBb" ]) "ein Ereignis nach dem Lauf"
            Expect.equal probe.Calls [ ynabId, MakeTransfer "payee-tagesgeld" ] "ein PUT nach dem Lauf"
    ]

// ============================================
// Spiegel nach dem Push
// ============================================

[<Tests>]
let transferMirrorTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            seedCategories ()
            body ())

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Übertrag in BB: Spiegel (ledger-qvjvs)" [

        testCase "nach dem Push verknüpft der Spiegel die Gegenbuchung und legt keine fremde zweite Buchung an" <| fun () ->
            let own, target = YnabAccountId (Guid.NewGuid()), YnabAccountId (Guid.NewGuid())
            let budgetId = YnabBudgetId $"budget-qvjvs-{Guid.NewGuid()}"
            let ynabId = $"ynab-qvjvs-{Guid.NewGuid()}"
            let counterpartId = $"ynab-qvjvs-gegen-{Guid.NewGuid()}"
            let observation : YnabObservation = {
                YnabTransactionId = ynabId; AccountId = own; ImportId = None
                Date = DateTime(2026, 11, 4, 0, 0, 0, DateTimeKind.Utc); Amount = eur -500m; Payee = Some "Rewe"
                Memo = None; Category = Some catA; Splits = []; MatchedYnabTransactionId = None; SplitTransfers = []; Cleared = Cleared
                TransferAccountId = None; TransferYnabTransactionId = None; Deleted = false; Approved = true
                FlagColor = None; FlagName = None }
            let fetchers (knowledge: int64) (observations: YnabObservation list) : MirrorFetchers = {
                emptyMirrorFetchers with
                    FetchAccounts =
                        fun _ ->
                            async.Return (
                                Ok {
                                    Accounts = [
                                        { AccountId = own; Name = "Girokonto"; Closed = false; Deleted = false; TransferPayeeId = Some "payee-own" }
                                        { AccountId = target; Name = "Tagesgeld ING"; Closed = false; Deleted = false; TransferPayeeId = Some "payee-tagesgeld" }
                                    ]
                                    ServerKnowledge = knowledge })
                    FetchTransactions = fun _ -> async.Return (Ok { Observations = observations; ServerKnowledge = knowledge })
            }
            runMirror at (fetchers 1L [ observation ]) budgetId |> Async.RunSynchronously |> unwrap |> ignore
            let entryId = findEntryByLink YnabSystem ynabId |> Async.RunSynchronously |> Option.get

            // Die Übertrags-Payee des Ziels kommt aus dem Spiegel-Lauf nach `ledger_accounts` (ledger-a7k4t).
            setTransfer (TransferProbe(Ok ())) entryId target |> unwrap |> ignore
            let eventsAfterCommand = eventTypesOf entryId
            // Seit ledger-g6x1m legt BB die Gegenbuchung beim Setzen selbst an; der Spiegel verknüpft YNABs mit ihr.
            let bbCounterpart = (entryOf entryId).TransferEntryId |> Option.get

            // So liefert YNAB beide Seiten nach dem PUT (Gegenbuchung `uncleared`, Probelauf ledger-q5p0v).
            let afterPush =
                { observation with
                    Payee = Some "Transfer : Tagesgeld ING"
                    Category = None
                    TransferAccountId = Some target
                    TransferYnabTransactionId = Some counterpartId }
            let counterpart =
                { observation with
                    YnabTransactionId = counterpartId
                    AccountId = target
                    Amount = eur 500m
                    Payee = Some "Transfer : Girokonto"
                    Category = None
                    Cleared = Uncleared
                    TransferAccountId = Some own
                    TransferYnabTransactionId = Some ynabId }
            let summary = runMirror at (fetchers 2L [ afterPush; counterpart ]) budgetId |> Async.RunSynchronously |> unwrap
            Expect.equal summary.NewEntries 0 "keine neue Buchung: die Gegenbuchung hat BB schon angelegt"
            Expect.equal summary.ChangedEntries 0 "die eigene Buchung zeigt keinen geänderten Stand"

            let counterpartEntryId = findEntryByLink YnabSystem counterpartId |> Async.RunSynchronously |> Option.get
            Expect.equal counterpartEntryId bbCounterpart "YNABs Gegenbuchung ist mit der von BB angelegten verknüpft"
            Expect.notEqual counterpartEntryId entryId "eigene Buchung für die Gegenseite"
            Expect.equal (entryOf entryId).TransferEntryId (Some counterpartEntryId) "unsere Buchung kennt die Gegenbuchung"
            Expect.equal (entryOf counterpartEntryId).TransferEntryId (Some entryId) "die Gegenbuchung kennt unsere"
            let newOnOurs = eventTypesOf entryId |> List.skip eventsAfterCommand.Length
            Expect.isEmpty newOnOurs "keine Verknüpfung und keine Beobachtung einer Änderung nötig"

            // Ein zweiter Lauf mit denselben Daten legt nichts doppelt an.
            let again = runMirror at (fetchers 3L [ afterPush; counterpart ]) budgetId |> Async.RunSynchronously |> unwrap
            Expect.equal again.NewEntries 0 "keine zweite Buchung"
    ]

// ============================================
// PUT an YNAB (Fake-Handler) und Validierung
// ============================================

type private FakeHandler(status: HttpStatusCode, responseBody: string) =
    inherit HttpMessageHandler()
    member val Body : string = "" with get, set
    member val Url : string = "" with get, set
    override this.SendAsync(request: HttpRequestMessage, _ct: Threading.CancellationToken) =
        task {
            this.Url <- request.RequestUri.ToString()
            let! body = request.Content.ReadAsStringAsync()
            this.Body <- body
            return new HttpResponseMessage(status, Content = new StringContent(responseBody))
        }

type private ThrowingHandler() =
    inherit HttpMessageHandler()
    override _.SendAsync(_request: HttpRequestMessage, _ct: Threading.CancellationToken) =
        raise (HttpRequestException "Verbindung abgebrochen")

let private transactionKeys (body: string) : string list =
    match
        Thoth.Json.Net.Decode.fromString
            (Thoth.Json.Net.Decode.field "transaction" (Thoth.Json.Net.Decode.keyValuePairs Thoth.Json.Net.Decode.value))
            body
    with
    | Ok pairs -> pairs |> List.map fst
    | Error e -> failtest e

[<Tests>]
let transferYnabClientTests =
    testList "YnabClient Übertrag (ledger-qvjvs, Fake-Handler)" [

        testCase "zum Übertrag: nur payee_id, keine category_id" <| fun () ->
            let body = buildTransferBody (MakeTransfer "payee-tagesgeld")
            Expect.equal (transactionKeys body) [ "payee_id" ] "nur payee_id"

        testCase "zurück: category_id, payee_id als null und payee_name" <| fun () ->
            let body = buildTransferBody (BackToCategory (Some catB.CategoryId, Some "Rewe"))
            Expect.equal (transactionKeys body) [ "category_id"; "payee_id"; "payee_name" ] "drei Felder"
            let payeeId =
                Thoth.Json.Net.Decode.fromString
                    (Thoth.Json.Net.Decode.at [ "transaction"; "payee_id" ] (Thoth.Json.Net.Decode.option Thoth.Json.Net.Decode.string))
                    body
            Expect.equal payeeId (Ok None) "kein Übertrags-Payee"

        testCase "200 mit transfer_account_id gilt, 200 ohne gilt als Fehlschlag" <| fun () ->
            let send (response: string) =
                let handler = new FakeHandler(HttpStatusCode.OK, response)
                use client = new HttpClient(handler)
                handler, sendTransfer client (YnabBudgetId "budget-1") "tx-1" (MakeTransfer "p") |> Async.RunSynchronously
            let handler, ok = send """{"data":{"transaction":{"id":"tx-1","transfer_account_id":"a"}}}"""
            Expect.equal ok (Ok ()) "angelegt"
            Expect.stringContains handler.Url "/budgets/budget-1/transactions/tx-1" "PUT auf die Buchung"
            let _, ignored = send """{"data":{"transaction":{"id":"tx-1","transfer_account_id":null}}}"""
            Expect.isError ignored "YNAB hat den Übertrag nicht angelegt"

        testCase "ein Netzfehler beim PUT nennt den Übertrag in einem deutschen Satz" <| fun () ->
            // Der Grund landet im Hinweis "Kategorie nicht in YNAB" (vorher "Failed to update transfer").
            use client = new HttpClient(new ThrowingHandler())
            match sendTransfer client (YnabBudgetId "budget-1") "tx-1" (MakeTransfer "p") |> Async.RunSynchronously with
            | Error (YnabError.NetworkError message) ->
                Expect.stringStarts message "Der Übertrag konnte nicht an YNAB gesendet werden" "deutscher Satz"
                Expect.stringContains message "Verbindung abgebrochen" "Ursache"
            | other -> failtest $"NetworkError erwartet, war {other}"

        // Seit ledger-a7k4t liest der Spiegel die Payee aus seinem Konten-Abruf und schreibt sie nach `ledger_accounts`.
        testCase "die Konten des Spiegels tragen ihre transfer_payee_id" <| fun () ->
            let json =
                """{"data":{"server_knowledge":1,"accounts":[{"id":"0195c000-0000-7000-8000-000000000001","name":"Tagesgeld","closed":false,"deleted":false,"transfer_payee_id":"p-1"},{"id":"0195c000-0000-7000-8000-000000000002","name":"Ohne","closed":false,"deleted":false}]}}"""
            match Thoth.Json.Net.Decode.fromString Decoders.accountObservationBatchDecoder json with
            | Ok batch -> Expect.equal (batch.Accounts |> List.map (fun a -> a.TransferPayeeId)) [ Some "p-1"; None ] "Payee-Id"
            | other -> failtest $"{other}"
    ]

[<Tests>]
let transferValidationTests =
    testList "Validierung setEntryTransfer (ledger-qvjvs)" [
        testCase "leere Buchung und leeres Ziel werden beide gemeldet" <| fun () ->
            Expect.equal
                (Server.Validation.validateTransferRequest Guid.Empty (YnabAccountId Guid.Empty))
                (Error [ "Die Buchung fehlt."; "Das Zielkonto fehlt." ])
                "beide Fehler"
            Expect.equal (Server.Validation.validateTransferRequest (Guid.NewGuid()) (YnabAccountId (Guid.NewGuid()))) (Ok ()) "gültig"
    ]
