module LedgerCategoryChangeTests

// Kategorie ändern und nach YNAB zurückschreiben (ledger-k2rbn, ADR 0055).
//
// Gruppen:
//  * reine Domäne: `apply`, Codec, `observe` mit offenem Fehlschlag, Lesemodell;
//  * Befehle gegen In-Memory-SQLite (Gruppe `TestGroups.InMemoryDb`, Schema-Init je Testfall, ADR 0030); seit
//    ledger-cmd1j schreibt der Befehl nur in BB, ohne Push;
//  * die Schreib-Sperre;
//  * der PUT an YNAB gegen einen Fake-`HttpMessageHandler` (kein echter Aufruf).

open System
open System.Net
open System.Net.Http
open System.Threading.Tasks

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

let private accountId = LedgerAccountId (Guid.Parse "0195c000-0000-7000-8000-0000000000c1")
let private at = DateTime(2026, 10, 24, 10, 0, 0, DateTimeKind.Utc)

let private catRef (id: Guid) (name: string) : CategoryRef =
    { CategoryId = YnabCategoryId id; CategoryName = name }

let private catA = catRef (Guid.Parse "0195c000-0000-7000-8000-00000000ca01") "Lebensmittel"
let private catB = catRef (Guid.Parse "0195c000-0000-7000-8000-00000000ca02") "Drogerie"
let private catC = catRef (Guid.Parse "0195c000-0000-7000-8000-00000000ca03") "Freizeit"

let private idOf (c: CategoryRef) = c.CategoryId

let private observedPayload (ynabTxId: string) (category: CategoryRef option) : EntryObservedInYnabPayload = {
    AccountId = accountId
    YnabTransactionId = ynabTxId
    ImportId = None
    Date = DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc)
    Amount = eur -12.00m
    Payee = Some "Rewe"
    Memo = Some "Wocheneinkauf"
    Category = category
    Splits = []
    Cleared = Cleared
    TransferAccountId = None
    TransferYnabTransactionId = None
    Approved = true
    FlagColor = None
    FlagName = None
}

let private eventOn (entryId: EntryId) (actor: Actor) (body: LedgerEventBody) : LedgerEvent = {
    EntryId = entryId
    OccurredAt = at
    Actor = actor
    Body = body
}

let private recategorized (oldC: CategoryRef option) (newC: CategoryRef option) (payee: string option) =
    EntryRecategorized {
        OldCategory = oldC
        NewCategory = newC
        OldSplits = []
        NewSplits = []
        OldPayee = payee
        NewPayee = payee
        SplitTransferCounterparts = None
    }

let private failedBody (reason: string) (baseline: CategoryRef option) =
    EntryCategorizationWriteBackFailed { Reason = reason; BaselineCategory = baseline; BaselineSplits = []; YnabDeletedTransactionId = None; BaselineTransferAccountId = None }

let private entryWith (category: CategoryRef option) : Entry =
    apply None (eventOn (newEntryId ()) YnabMirror (EntryObservedInYnab (observedPayload "ynab-x" category)))

let private applyAll (entry: Entry) (events: LedgerEvent list) : Entry =
    events |> List.fold (fun s ev -> Some (apply s ev)) (Some entry) |> Option.get

// ============================================
// Reine Domäne
// ============================================

[<Tests>]
let categoryDomainTests =
    testList "Ledger Kategorie ändern (Domäne)" [

        testCase "Recategorized mit leeren Splits setzt die Kategorie und lässt die übrigen Felder" <| fun () ->
            let e0 = entryWith (Some catA)
            let e1 = apply (Some e0) (eventOn e0.Id UserInBb (recategorized (Some catA) (Some catB) e0.Payee))
            Expect.equal e1.Category (Some catB) "neue Kategorie"
            Expect.equal { e1 with Category = e0.Category } e0 "alle anderen Felder unverändert"

        testCase "Recategorized auf keine Kategorie leert die Kategorie" <| fun () ->
            let e0 = entryWith (Some catA)
            let e1 = apply (Some e0) (eventOn e0.Id UserInBb (recategorized (Some catA) None e0.Payee))
            Expect.isNone e1.Category "ohne Kategorie"

        testCase "WriteBackFailed setzt den Zustand samt Baseline, WrittenBack löscht ihn" <| fun () ->
            let e0 = entryWith (Some catA)
            let failed = apply (Some e0) (eventOn e0.Id UserInBb (failedBody "Timeout" (Some catA)))
            Expect.equal
                failed.CategorizationWriteBackFailure
                (Some { Reason = "Timeout"; BaselineCategory = Some catA; BaselineSplits = []; YnabDeletedTransactionId = None; BaselineTransferAccountId = None })
                "Grund und Baseline"
            let done' = apply (Some failed) (eventOn e0.Id UserInBb EntryCategorizationWrittenBackToYnab)
            Expect.isNone done'.CategorizationWriteBackFailure "beendet"

        testCase "eine zweite Änderung bei offenem Fehlschlag behält die erste Baseline" <| fun () ->
            let e0 = entryWith (Some catA)
            let events = [
                eventOn e0.Id UserInBb (recategorized (Some catA) (Some catB) e0.Payee)
                eventOn e0.Id UserInBb (failedBody "erster" (Some catA))
                eventOn e0.Id UserInBb (recategorized (Some catB) (Some catC) e0.Payee)
                // Der zweite Push scheitert ebenfalls; der Befehl nennt hier (fälschlich) B als Baseline.
                eventOn e0.Id UserInBb (failedBody "zweiter" (Some catB))
            ]
            let after = applyAll e0 events
            let failure = after.CategorizationWriteBackFailure |> Option.get
            Expect.equal failure.BaselineCategory (Some catA) "erste Baseline bleibt"
            Expect.equal failure.Reason "zweiter" "Grund wird ersetzt"
            Expect.equal after.Category (Some catC) "BB-Stand ist die letzte Änderung"

        testCase "eine Recategorized-Änderung allein beendet den offenen Fehlschlag nicht" <| fun () ->
            let e0 = entryWith (Some catA)
            let failed = applyAll e0 [ eventOn e0.Id UserInBb (failedBody "x" (Some catA)) ]
            let after = apply (Some failed) (eventOn e0.Id UserInBb (recategorized (Some catA) (Some catB) e0.Payee))
            Expect.isSome after.CategorizationWriteBackFailure "bleibt offen"

        testCase "Replay ergibt denselben Zustand wie apply nacheinander" <| fun () ->
            let entryId = newEntryId ()
            let events = [
                eventOn entryId YnabMirror (EntryObservedInYnab (observedPayload "ynab-r" (Some catA)))
                eventOn entryId UserInBb (recategorized (Some catA) (Some catB) (Some "Rewe"))
                eventOn entryId UserInBb (failedBody "Timeout" (Some catA))
                eventOn entryId UserInBb EntryCategorizationWrittenBackToYnab
                eventOn entryId UserInBb (failedBody "429" (Some catB))
            ]
            let folded = events |> List.fold (fun s ev -> Some (apply s ev)) None
            Expect.equal (replay events) folded "Replay gleich Faltung"
            Expect.equal
                (replay events |> Option.get).CategorizationWriteBackFailure
                (Some { Reason = "429"; BaselineCategory = Some catB; BaselineSplits = []; YnabDeletedTransactionId = None; BaselineTransferAccountId = None })
                "letzter Fehlschlag gilt"

        testCase "Codec-Rundreise beider neuen Ereignisse, Name und Schema-Version 1" <| fun () ->
            let bodies = [
                EntryCategorizationWriteBackFailed {
                    Reason = "Grund mit Umlaut: größer"
                    BaselineCategory = Some catA
                    BaselineSplits = []
                    YnabDeletedTransactionId = None; BaselineTransferAccountId = None
                }
                EntryCategorizationWriteBackFailed { Reason = "ohne Baseline"; BaselineCategory = None; BaselineSplits = []; YnabDeletedTransactionId = None; BaselineTransferAccountId = None }
                EntryCategorizationWrittenBackToYnab
            ]
            // Der Fehlschlag schreibt seit ADR 0118 Version 2 (Übertragsziel als Kassenbuch-Konto).
            for body in bodies do
                let expected = match body with EntryCategorizationWriteBackFailed _ -> 2 | _ -> 1
                Expect.equal (schemaVersion body) expected $"Version von {eventTypeName body}"
                let decoded = decodePayload noYnabAccountResolution (eventTypeName body) expected (encodePayload body)
                Expect.equal decoded (Ok body) $"Rundreise {eventTypeName body}"
            Expect.equal (eventTypeName (failedBody "" None)) "EntryCategorizationWriteBackFailed" "Name Failed"
            Expect.equal (eventTypeName EntryCategorizationWrittenBackToYnab) "EntryCategorizationWrittenBackToYnab" "Name WrittenBack"
    ]

// --- Lesemodell ---

[<Tests>]
let categoryReadModelTests =
    testList "Ledger Kategorie ändern (Lesemodell)" [

        testCase "Historien-Sätze für die zwei neuen Ereignisse" <| fun () ->
            let describe = Ledger.QueryHandlers.ReadModel.describe
            Expect.equal (describe (failedBody "Timeout" None)) "Kategorie nicht in YNAB: Timeout" "Fehlschlag"
            Expect.equal (describe EntryCategorizationWrittenBackToYnab) "Kategorie in YNAB angekommen" "Erfolg"
    ]

// ============================================
// Befehle (In-Memory-SQLite)
// ============================================

let private seedCategories () =
    upsertCategories [
        for c in [ catA; catB; catC ] ->
            { Id = c.CategoryId; Name = c.CategoryName; GroupName = "Alltag"; Available = None; Hidden = false }
    ]
    |> Async.RunSynchronously

/// Eine frische, mit YNAB verknüpfte Buchung.
let private seedLinked (category: CategoryRef option) : EntryId * string =
    let entryId = newEntryId ()
    let ynabId = $"ynab-cat-{Guid.NewGuid()}"
    appendAndApply [ eventOn entryId YnabMirror (EntryObservedInYnab (observedPayload ynabId category)) ]
    |> Async.RunSynchronously
    entryId, ynabId

let private seedUnlinked () : EntryId =
    let entryId = newEntryId ()
    appendAndApply [
        eventOn entryId QuickAdd (
            CashExpenseAdded {
                AccountId = accountId
                Date = DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc)
                Amount = eur -3.00m
                Payee = Some "Kiosk"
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

let private entryOf (entryId: EntryId) : Entry =
    loadEntry entryId |> Async.RunSynchronously |> Option.get

let private eventTypesOf (entryId: EntryId) : string list =
    loadEventsForEntry entryId |> Async.RunSynchronously |> List.map (fun r -> r.EventType)

let private unwrap (r: Result<'a, string>) : 'a =
    match r with
    | Ok v -> v
    | Error e -> failtest $"Befehl sollte gelingen, war: {e}"

let private choice (c: CategoryRef) : CategoryChoice = { CategoryId = c.CategoryId; CategoryName = c.CategoryName }

let private setCategory (entryId: EntryId) (target: CategoryRef option) =
    setEntryCategory at entryId (target |> Option.map idOf) |> Async.RunSynchronously

[<Tests>]
let categoryCommandTests =
    // Schema erst beim Ausführen eines Testfalls anlegen, nie beim Modul-Laden (ADR 0030).
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            seedCategories ()
            body ())

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Ledger Kategorie ändern (Befehle)" [

        testCase "eine Änderung schreibt genau ein Recategorized (UserInBb) und sendet nichts" <| fun () ->
            let entryId, _ = seedLinked (Some catA)
            let outcome = setCategory entryId (Some catB) |> unwrap

            Expect.equal outcome.Change CategoryChanged "geändert"
            Expect.equal outcome.WriteBack CategoryNotSent "nicht gesendet"
            Expect.equal outcome.Previous (Some (choice catA)) "Vorherige Kategorie mit Id und Namen"
            let recorded = loadEventsForEntry entryId |> Async.RunSynchronously
            Expect.equal
                (recorded |> List.map (fun r -> r.EventType))
                [ "EntryObservedInYnab"; "EntryRecategorized" ]
                "kein weiteres Ereignis"
            let changed = recorded |> List.last
            Expect.equal changed.Event.Actor UserInBb "Actor"
            Expect.equal
                changed.Event.Body
                (recategorized (Some catA) (Some catB) (Some "Rewe"))
                "Alt und Neu, Payee unverändert, Splits leer"
            Expect.equal (entryOf entryId).Category (Some catB) "Zustand"

        testCase "Rücknahme mit dem alten Wert schreibt ein zweites Recategorized" <| fun () ->
            let entryId, _ = seedLinked (Some catA)
            let first = setCategory entryId (Some catB) |> unwrap
            let previous = first.Previous |> Option.map (fun p -> catRef (let (YnabCategoryId g) = p.CategoryId in g) p.CategoryName)
            let undone = setCategory entryId previous |> unwrap

            Expect.equal undone.Change CategoryChanged "Rücknahme ändert"
            Expect.equal undone.Previous (Some (choice catB)) "Previous der Rücknahme ist die neue Kategorie"
            Expect.equal
                (eventTypesOf entryId)
                [ "EntryObservedInYnab"; "EntryRecategorized"; "EntryRecategorized" ]
                "zwei Ereignisse"
            Expect.equal (entryOf entryId).Category (Some catA) "Ausgangszustand wieder da"

        testCase "Rücknahme von und nach 'ohne Kategorie'" <| fun () ->
            let entryId, _ = seedLinked None
            let first = setCategory entryId (Some catA) |> unwrap
            Expect.isNone first.Previous "vorher ohne Kategorie"
            let undone = setCategory entryId None |> unwrap
            Expect.equal undone.Change CategoryChanged "zurück auf ohne Kategorie"
            Expect.isNone (entryOf entryId).Category "ohne Kategorie"
            Expect.equal (eventTypesOf entryId |> List.length) 3 "Observed plus zwei Recategorized"

        testCase "Ziel gleich Ist erzeugt kein Ereignis" <| fun () ->
            let entryId, _ = seedLinked (Some catA)
            let outcome = setCategory entryId (Some catA) |> unwrap
            Expect.equal outcome.Change CategoryUnchanged "keine Änderung"
            Expect.equal outcome.WriteBack CategoryNotSent "nichts gesendet"
            Expect.equal (eventTypesOf entryId) [ "EntryObservedInYnab" ] "kein Ereignis"

        testCase "Ziel 'ohne Kategorie' bei einer Buchung ohne Kategorie ist ebenfalls unverändert" <| fun () ->
            let entryId, _ = seedLinked None
            let outcome = setCategory entryId None |> unwrap
            Expect.equal outcome.Change CategoryUnchanged "keine Änderung"
            Expect.equal (eventTypesOf entryId) [ "EntryObservedInYnab" ] "kein Ereignis"

        // ledger-p4n7c (ADR 0112 Punkt 3): ohne YNAB-Ziel schreibt nur BB, auch auf einer nicht verknüpften Buchung
        // entsteht kein Fehlschlag „nicht verknüpft“.
        testCase "ohne YNAB-Ziel: verknüpft und nicht verknüpft nur EntryRecategorized, kein Fehlschlag, CategoryNotSent" <| fun () ->
            let linked, _ = seedLinked (Some catA)
            let unlinked = seedUnlinked ()
            for entryId in [ linked; unlinked ] do
                let before = eventTypesOf entryId
                let outcome = setEntryCategory at entryId (Some (idOf catB)) |> Async.RunSynchronously |> unwrap
                Expect.equal outcome.Change CategoryChanged "geändert"
                Expect.equal outcome.WriteBack CategoryNotSent "nicht gesendet"
                Expect.equal (eventTypesOf entryId) (before @ [ "EntryRecategorized" ]) "nur das Entscheidungs-Ereignis"
                Expect.equal (entryOf entryId).Category (Some catB) "Kategorie in BB"
                Expect.isNone (entryOf entryId).CategorizationWriteBackFailure "kein Fehlschlag"

        // Ohne YNAB-Ziel und ohne bekannte andere Seite (Übertrag ohne Gegenbuchung in BB) lehnt der Befehl ohne Ereignis
        // ab (ledger-n2c7d). Die frühere Regressionsabsicht dieses Falls (Review ledger-p4n7c: ohne Ziel schrieb das
        // Aufheben über die abgelehnten Übertrags-Werkzeuge einen Fehlschlag, den „Erneut senden“ ohne Ziel nicht behebt)
        // trägt jetzt „Aufheben an jeder Seite …“ in `LedgerTransferPairWithoutYnabTests` (`noFailure` an allen Seiten).
        testCase "ohne YNAB-Ziel: Kategorie auf einem Übertrag ohne bekannte andere Seite abgelehnt, kein Ereignis" <| fun () ->
            let entryId, _ = seedLinked (Some catA)
            appendAndApply [
                eventOn entryId UserInBb (
                    EntryTransferTargetSetInBb {
                        OldCategory = Some catA
                        OldPayee = Some "Rewe"
                        OldTransferAccountId = None
                        NewTransferAccountId = Ledger.Events.LedgerAccountId (Guid.NewGuid())
                        NewTransferAccountName = "Tagesgeld"
                        TransferPayeeId = Some "payee"
                        CounterpartEntryId = None
                        NewPayee = Some "Transfer : Tagesgeld"
                    }
                )
            ]
            |> Async.RunSynchronously
            let before = eventTypesOf entryId
            Expect.equal
                (setEntryCategory at entryId (Some (idOf catB)) |> Async.RunSynchronously)
                (Error "BB kennt die andere Seite dieses Übertrags nicht.")
                "abgelehnt"
            Expect.equal (eventTypesOf entryId) before "kein Ereignis"
            Expect.isSome (entryOf entryId).TransferAccountId "bleibt ein Übertrag"
            Expect.isNone (entryOf entryId).CategorizationWriteBackFailure "kein Fehlschlag"

        testCase "gelöschte Buchung, Übertrag ohne Kategorie, Split-Buchung und unbekannte Kategorie liefern Error ohne Ereignis" <| fun () ->
            let expectError (entryId: EntryId) (target: CategoryRef option) (what: string) =
                match setCategory entryId target with
                | Error _ -> ()
                | Ok _ -> failtest $"{what} muss abgelehnt werden"

            let deletedId, _ = seedLinked (Some catA)
            appendAndApply [ eventOn deletedId YnabMirror EntryDeletionObservedInYnab ] |> Async.RunSynchronously
            expectError deletedId (Some catB) "gelöschte Buchung"
            Expect.equal (eventTypesOf deletedId) [ "EntryObservedInYnab"; "EntryDeletionObservedInYnab" ] "kein Ereignis (gelöscht)"

            let transferId = newEntryId ()
            appendAndApply [
                eventOn transferId YnabMirror (
                    EntryObservedInYnab {
                        observedPayload "ynab-transfer" None with
                            TransferAccountId = Some (Ledger.Events.LedgerAccountId (Guid.NewGuid()))
                    }
                )
            ]
            |> Async.RunSynchronously
            expectError transferId (Some catB) "Übertrag ohne Kategorie"
            Expect.equal (eventTypesOf transferId) [ "EntryObservedInYnab" ] "kein Ereignis (Übertrag)"

            let splitId = newEntryId ()
            let splits = [
                { Target = ToCategory (idOf catA, catA.CategoryName); Amount = eur -5.00m; Memo = None }
                { Target = ToCategory (idOf catB, catB.CategoryName); Amount = eur -7.00m; Memo = None }
            ]
            appendAndApply [
                eventOn splitId YnabMirror (
                    EntryObservedInYnab { observedPayload "ynab-split" None with Splits = splits }
                )
            ]
            |> Async.RunSynchronously
            expectError splitId (Some catC) "Split-Buchung"
            Expect.equal (eventTypesOf splitId) [ "EntryObservedInYnab" ] "kein Ereignis (Split)"

            let plainId, _ = seedLinked (Some catA)
            expectError plainId (Some (catRef (Guid.NewGuid()) "Unbekannt")) "unbekannte Kategorie"
            Expect.equal (eventTypesOf plainId) [ "EntryObservedInYnab" ] "kein Ereignis (unbekannte Kategorie)"

            expectError (newEntryId ()) (Some catA) "unbekannte Buchung"

        testCase "ein Übertrag MIT Kategorie (Tracking-Konto) bleibt änderbar" <| fun () ->
            let entryId = newEntryId ()
            appendAndApply [
                eventOn entryId YnabMirror (
                    EntryObservedInYnab {
                        observedPayload "ynab-transfer-cat" (Some catA) with
                            TransferAccountId = Some (Ledger.Events.LedgerAccountId (Guid.NewGuid()))
                    }
                )
            ]
            |> Async.RunSynchronously
            let outcome = setCategory entryId (Some catB) |> unwrap
            Expect.equal outcome.Change CategoryChanged "geändert"

        testCase "die Projektion trägt einen offenen Fehlschlag aus der Zeit mit YNAB-Ziel samt Baseline durch die Datenbank" <| fun () ->
            let entryId, _ = seedLinked (Some catA)
            appendAndApply [
                eventOn entryId UserInBb (recategorized (Some catA) (Some catB) (Some "Rewe"))
                eventOn entryId UserInBb (failedBody "Verbindung weg" (Some catA)) ]
            |> Async.RunSynchronously
            let fromDb = entryOf entryId
            Expect.isSome fromDb.CategorizationWriteBackFailure "Fehlschlag gelesen"
            let replayed =
                loadEventsForEntry entryId |> Async.RunSynchronously |> List.map (fun r -> r.Event) |> replay |> Option.get
            Expect.equal fromDb replayed "gelesener Zustand gleich Replay des Logs"
    ]

// ============================================
// Schreib-Sperre (ADR 0055, Punkt 6)
// ============================================

[<Tests>]
let categoryWriteGuardTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            seedCategories ()
            body ())

    // Geteilt: die In-Memory-DB (`TestGroups.InMemoryDb`), dazu die prozessweite Schreib-Sperre: jeder Fall hält
    // die Sperre fest.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Ledger Kategorie ändern (Schreib-Sperre)" [

        testCase "ein Befehl, der während die Schreib-Sperre gehalten ist, schreibt sein Ereignis erst nach der Freigabe" <| fun () ->
            let entryId, _ = seedLinked (Some catA)
            LedgerWriteGuardProbe.commandWaitsForWriteGuard
                (fun () -> Expect.equal (eventTypesOf entryId) [ "EntryObservedInYnab" ] "noch kein Ereignis während der Sperre")
                (setEntryCategory at entryId (Some (idOf catB)))
            |> ignore
            Expect.equal (eventTypesOf entryId) [ "EntryObservedInYnab"; "EntryRecategorized" ] "Ereignis erst nach der Freigabe"
            Expect.equal (entryOf entryId).Category (Some catB) "Kategorie gesetzt"
    ]

// ============================================
// PUT an YNAB (Fake-Handler, kein echter Aufruf)
// ============================================

type private FakeHandler(status: HttpStatusCode, responseBody: string) =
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
            return new HttpResponseMessage(status, Content = new StringContent(responseBody))
        }

let private sendWith (status: HttpStatusCode) (category: YnabCategoryId option) =
    let handler = new FakeHandler(status, "{}")
    use client = new HttpClient(handler)
    let result =
        sendCategory client (YnabBudgetId "budget-1") "tx-1" category |> Async.RunSynchronously
    handler, result

[<Tests>]
let categoryYnabClientTests =
    testList "YnabClient Kategorie (Fake-Handler)" [

        testCase "Body trägt nur category_id" <| fun () ->
            let body = buildCategoryBody (Some (idOf catA))
            let keys = Thoth.Json.Net.Decode.fromString (Thoth.Json.Net.Decode.field "transaction" (Thoth.Json.Net.Decode.keyValuePairs Thoth.Json.Net.Decode.value)) body
            match keys with
            | Ok pairs -> Expect.equal (pairs |> List.map fst) [ "category_id" ] "nur category_id"
            | Error e -> failtest e
            let id = Thoth.Json.Net.Decode.fromString (Thoth.Json.Net.Decode.at [ "transaction"; "category_id" ] Thoth.Json.Net.Decode.string) body
            Expect.equal id (Ok ((let (YnabCategoryId g) = idOf catA in g).ToString())) "die Id als Text"

        testCase "ohne Kategorie geht category_id als null hinaus" <| fun () ->
            let body = buildCategoryBody None
            let value =
                Thoth.Json.Net.Decode.fromString
                    (Thoth.Json.Net.Decode.at [ "transaction"; "category_id" ] (Thoth.Json.Net.Decode.option Thoth.Json.Net.Decode.string))
                    body
            Expect.equal value (Ok None) "null"
            Expect.stringContains body "\"category_id\": null" "wörtlich null"

        testCase "Methode, Pfad und Body stimmen" <| fun () ->
            let handler, result = sendWith HttpStatusCode.OK (Some (idOf catB))
            Expect.equal result (Ok ()) "200 ist Erfolg"
            Expect.equal handler.Method HttpMethod.Put "einzelne Buchung ändern ist PUT"
            Expect.stringEnds handler.Url "/budgets/budget-1/transactions/tx-1" "Pfad"
            Expect.stringContains handler.Body "category_id" "Body"

        testCase "Fehlerzuordnung 400, 401, 404, 429" <| fun () ->
            let result status = sendWith status None |> snd
            match result HttpStatusCode.BadRequest with
            | Error (YnabError.InvalidResponse _) -> ()
            | other -> failtest $"400: {other}"
            match result HttpStatusCode.Unauthorized with
            | Error (YnabError.Unauthorized _) -> ()
            | other -> failtest $"401: {other}"
            match result HttpStatusCode.NotFound with
            | Error (YnabError.InvalidResponse msg) -> Expect.stringContains msg "not found" "404"
            | other -> failtest $"404: {other}"
            match result (enum<HttpStatusCode> 429) with
            | Error (YnabError.RateLimitExceeded _) -> ()
            | other -> failtest $"429: {other}"

        testCase "eine Ausnahme im Handler wird zum Netzfehler" <| fun () ->
            let handler =
                { new HttpMessageHandler() with
                    member _.SendAsync(_, _) = raise (HttpRequestException "kaputt") }
            use client = new HttpClient(handler)
            match sendCategory client (YnabBudgetId "b") "t" None |> Async.RunSynchronously with
            | Error (YnabError.NetworkError _) -> ()
            | other -> failtest $"erwartet Netzfehler, war {other}"
    ]
