module LedgerTransferTests

// Buchung zum Übertrag machen und zurück (ledger-qvjvs).
//
// Gruppen:
//  * reine Domäne: `apply` der beiden Ereignisse, Codec;
//  * Befehle gegen In-Memory-SQLite (Gruppe `TestGroups.InMemoryDb`, Schema-Init je Testfall); die Ziele stehen in
//    `ledger_accounts` (ledger-a7k4t). Seit ledger-cmd1j gibt es nur den Weg ohne YNAB-Ziel, ohne PUT;
//  * der PUT an YNAB gegen einen Fake-`HttpMessageHandler` (`Server.YnabClient`);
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

let private unwrap (r: Result<'a, string>) : 'a =
    match r with
    | Ok v -> v
    | Error e -> failtest $"Befehl sollte gelingen, war: {e}"

let private setTransfer (entryId: EntryId) (target: YnabAccountId) =
    setEntryTransfer at entryId target |> Async.RunSynchronously

let private setCategory (entryId: EntryId) (target: CategoryRef option) =
    setEntryCategory at entryId (target |> Option.map (fun c -> c.CategoryId)) |> Async.RunSynchronously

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

        testCase "zum Übertrag: das Ereignis mit dem Ziel als Kassenbuch-Konto, ohne Kategorie, die Liste zeigt den Übertrag" <| fun () ->
            let accounts = freshAccounts ()
            let entryId, _ = seedLinked accounts
            let outcome = setTransfer entryId accounts.Target |> unwrap
            Expect.equal outcome.Change CategoryChanged "geändert"
            Expect.equal outcome.WriteBack CategoryNotSent "nicht gesendet"
            Expect.equal outcome.Previous (Some { CategoryId = catA.CategoryId; CategoryName = catA.CategoryName }) "vorher Kategorie A"
            Expect.isNone outcome.PreviousTransferAccountId "vorher kein Übertrag"
            let recorded = loadEventsForEntry entryId |> Async.RunSynchronously |> List.last
            Expect.equal recorded.Event.Actor UserInBb "Actor"
            match recorded.Event.Body with
            | EntryTransferTargetSetInBb p ->
                Expect.equal p.NewTransferAccountId accounts.TargetLedger "Ziel als Kassenbuch-Konto (ADR 0118)"
                Expect.isNone p.TransferPayeeId "ohne Übertrags-Payee"
                Expect.equal p.OldCategory (Some catA) "alte Kategorie"
            | other -> failtest $"{other}"
            let entry = entryOf entryId
            Expect.equal entry.TransferAccountId (Some accounts.TargetLedger) "Zustand: Ziel als Kassenbuch-Konto"
            Expect.isNone entry.Category "Zustand: ohne Kategorie"
            let view = Ledger.QueryHandlers.getLedgerEntry (let (EntryId g) = entryId in g) |> Async.RunSynchronously |> Option.get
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
                "getLedgerEntriesForAccount", fun () -> Ledger.QueryHandlers.getLedgerEntriesForAccount own |> Async.RunSynchronously |> pick
                "getReviewQueue", fun () -> Ledger.QueryHandlers.getReviewQueue () |> Async.RunSynchronously |> pick
                "getLedgerEntriesPage", fun () -> (Ledger.QueryHandlers.getLedgerEntriesPage query |> Async.RunSynchronously).Entries |> pick
                "getLedgerEntry", fun () -> Ledger.QueryHandlers.getLedgerEntry entryGuid |> Async.RunSynchronously
            ]
            for name, load in ways do
                match load () with
                | Some view -> Expect.equal view.TransferAccountId (Some targetYnab) name
                | None -> failtest $"{name}: Buchung fehlt"

        testCase "Ablehnungen ohne Ereignis, jede mit eigenem Satz" <| fun () ->
            let accounts = freshAccounts ()
            let expectRejected (entryId: EntryId) (target: YnabAccountId) (expected: string) =
                let before = eventTypesOf entryId
                match setTransfer entryId target with
                | Error reason -> Expect.equal reason expected expected
                | Ok o -> failtest $"sollte abgelehnt werden ({expected}), war {o}"
                Expect.equal (eventTypesOf entryId) before $"kein Ereignis ({expected})"

            // unbekannte Buchung
            Expect.equal (setTransfer (newEntryId ()) accounts.Target) (Error "Buchung nicht gefunden") "unbekannt"

            // gelöscht
            let deleted, _ = seedLinked accounts
            appendAndApply [ eventOn deleted YnabMirror EntryDeletionObservedInYnab ] |> Async.RunSynchronously
            expectRejected deleted accounts.Target "Die Buchung ist gelöscht"

            // das eigene Konto, geschlossen, unbekannt, jedes gegen `ledger_accounts`
            let linked, _ = seedLinked accounts
            expectRejected linked accounts.Own Server.Validation.transferOwnAccountText
            expectRejected linked accounts.Closed Server.Validation.transferTargetNotBudgetText
            expectRejected linked (YnabAccountId (Guid.NewGuid())) Server.Validation.transferTargetNotBudgetText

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

        testCase "dasselbe Ziel noch einmal: kein Ereignis" <| fun () ->
            let accounts = freshAccounts ()
            let entryId, _ = seedLinked accounts
            setTransfer entryId accounts.Target |> unwrap |> ignore
            let before = eventTypesOf entryId
            let outcome = setTransfer entryId accounts.Target |> unwrap
            Expect.equal outcome.Change CategoryUnchanged "unverändert"
            Expect.equal (eventTypesOf entryId) before "kein Ereignis"

        testCase "zurück auf eine Kategorie: Kategorie und der Payee aus BB, kein Übertrag mehr" <| fun () ->
            let accounts = freshAccounts ()
            let entryId, _ = seedLinked accounts
            setTransfer entryId accounts.Target |> unwrap |> ignore
            let outcome = setCategory entryId (Some catB) |> unwrap
            Expect.equal outcome.Change CategoryChanged "geändert"
            Expect.equal outcome.WriteBack CategoryNotSent "nicht gesendet"
            Expect.equal outcome.PreviousTransferAccountId (Some accounts.Target) "vorher Übertrag, für Rückgängig"
            Expect.equal (eventTypesOf entryId |> List.last) "EntryTransferTargetClearedInBb" "Ereignis"
            let entry = entryOf entryId
            Expect.equal entry.Category (Some catB) "Kategorie"
            Expect.equal entry.Payee (Some "Rewe") "Payee aus BB"
            Expect.isNone entry.TransferAccountId "kein Übertrag mehr"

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
                    let outcome = setEntryTransfer at entryId target |> Async.RunSynchronously |> unwrap
                    Expect.equal outcome.WriteBack CategoryNotSent $"{name}, {targetName}: nicht gesendet"
                    let entry = entryOf entryId
                    Expect.equal entry.TransferAccountId (Some targetLedger) $"{name}, {targetName}: Übertrag gesetzt"
                    Expect.isNone entry.CategorizationWriteBackFailure $"{name}, {targetName}: kein Fehlschlag"
                    Expect.isFalse
                        (eventTypesOf entryId |> List.exists (fun t -> t = "EntryCategorizationWriteBackFailed"))
                        $"{name}, {targetName}: kein Fehlschlag-Ereignis"

        // Review ledger-h5d2n: ohne YNAB-Ziel gehen die Sperren der Buchung der Ablehnung „ohne YNAB“ vor (README). Eine
        // aufgeteilte oder vom Spiegel gelöschte Buchung nennt ihren eigenen Grund.
        testCase "ohne YNAB-Ziel: aufgeteilte und gelöschte Buchung nennen zuerst ihren eigenen Sperrgrund" <| fun () ->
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
                  deleted, "Die Buchung ist gelöscht" ] do
                let before = eventTypesOf entryId
                Expect.equal
                    (setEntryTransfer at entryId accounts.Target |> Async.RunSynchronously)
                    (Error expected)
                    $"abgelehnt mit „{expected}“"
                Expect.equal (eventTypesOf entryId) before $"kein Ereignis ({expected})"
    ]

// ============================================
// Schreib-Sperre (ADR 0055 Punkt 6, ledger-vfr4h)
// ============================================
//
// Der Befehl schreibt erst, wenn er die Schreib-Sperre hat.

[<Tests>]
let transferWriteGuardTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            seedCategories ()
            body ())

    // Geteilt: die In-Memory-DB (`TestGroups.InMemoryDb`), dazu die prozessweite Schreib-Sperre: jeder Fall hält
    // die Sperre fest.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Übertrag in BB: Schreib-Sperre" [
        testCase "zum Übertrag während die Schreib-Sperre gehalten ist schreibt das Ereignis erst nach der Freigabe" <| fun () ->
            let accounts = freshAccounts ()
            let entryId, _ = seedLinked accounts
            let before = eventTypesOf entryId
            let result =
                LedgerWriteGuardProbe.commandWaitsForWriteGuard
                    (fun () -> Expect.equal (eventTypesOf entryId) before "noch kein Ereignis während der Sperre")
                    (setEntryTransfer at entryId accounts.Target)
            Expect.equal (unwrap result).WriteBack CategoryNotSent "nicht gesendet"
            Expect.equal (eventTypesOf entryId) (before @ [ "EntryTransferTargetSetInBb" ]) "ein Ereignis nach der Freigabe"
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
