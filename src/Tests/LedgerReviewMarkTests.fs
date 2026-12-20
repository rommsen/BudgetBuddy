module LedgerReviewMarkTests

// Prüfvermerk setzen und nach YNAB zurückschreiben (ledger-r777c, ADR 0050).
//
// Drei Gruppen:
//  * reine Domäne: Übergänge, `apply`, Replay, Codec, Lesemodell;
//  * Befehle gegen In-Memory-SQLite (Gruppe `TestGroups.InMemoryDb`, Schema-Init je Testfall, ADR 0030), seit
//    ledger-cmd1j ohne Rückschreibung nach YNAB (ADR 0119);
//  * der PUT an YNAB gegen einen Fake-`HttpMessageHandler` (kein echter Aufruf).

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

let private accountId = LedgerAccountId (Guid.Parse "0195c000-0000-7000-8000-0000000000a1")
let private at = DateTime(2026, 10, 19, 10, 0, 0, DateTimeKind.Utc)

let private observedPayload (ynabTxId: string) (approved: bool) (cleared: ClearedState) : EntryObservedInYnabPayload = {
    AccountId = accountId
    YnabTransactionId = ynabTxId
    ImportId = None
    Date = DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc)
    Amount = eur -12.00m
    Payee = Some "Rewe"
    Memo = None
    Category = None
    Splits = []
    Cleared = cleared
    TransferAccountId = None
    TransferYnabTransactionId = None
    Approved = approved
    FlagColor = None
    FlagName = None
}

let private eventOn (entryId: EntryId) (actor: Actor) (body: LedgerEventBody) : LedgerEvent = {
    EntryId = entryId
    OccurredAt = at
    Actor = actor
    Body = body
}

/// Eine frische, mit YNAB verknüpfte Buchung (EntryObservedInYnab trägt die Verknüpfung).
let private seedLinked (approved: bool) (cleared: ClearedState) : EntryId * string =
    let entryId = newEntryId ()
    let ynabId = $"ynab-pv-{Guid.NewGuid()}"
    appendAndApply [ eventOn entryId YnabMirror (EntryObservedInYnab (observedPayload ynabId approved cleared)) ]
    |> Async.RunSynchronously
    entryId, ynabId

/// Eine Buchung ohne YNAB-Verknüpfung (Quick Add vor dem Push).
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

// ============================================
// Reine Domäne
// ============================================

let private entryWith (approved: bool) (cleared: ClearedState) : Entry =
    apply None (eventOn (newEntryId ()) YnabMirror (EntryObservedInYnab (observedPayload "ynab-x" approved cleared)))

[<Tests>]
let reviewMarkDomainTests =
    testList "Ledger Prüfvermerk (Domäne)" [

        testCase "Reviewed: approved wird true, offen wird bestätigt" <| fun () ->
            Expect.equal (reviewMarkTarget Reviewed (entryWith false Uncleared)) (true, Cleared) "approved und cleared"

        testCase "Reviewed auf Cleared lässt cleared stehen" <| fun () ->
            Expect.equal (reviewMarkTarget Reviewed (entryWith false Cleared)) (true, Cleared) "nur approved"

        testCase "Reviewed auf Reconciled setzt nur approved" <| fun () ->
            Expect.equal (reviewMarkTarget Reviewed (entryWith false Reconciled)) (true, Reconciled) "Reconciled bleibt"

        testCase "Unreviewed auf Cleared setzt Uncleared, auf Reconciled nur approved" <| fun () ->
            Expect.equal (reviewMarkTarget Unreviewed (entryWith true Cleared)) (false, Uncleared) "Cleared wird offen"
            Expect.equal (reviewMarkTarget Unreviewed (entryWith true Reconciled)) (false, Reconciled) "Reconciled bleibt"

        testCase "Restore stellt den Vorzustand her, außer Reconciled" <| fun () ->
            Expect.equal
                (reviewMarkRestoreTarget (true, Uncleared) (entryWith true Cleared))
                (true, Uncleared)
                "approved true, Uncleared exakt wieder"
            Expect.equal
                (reviewMarkRestoreTarget (false, Cleared) (entryWith true Reconciled))
                (false, Reconciled)
                "Ist Reconciled: cleared bleibt"
            Expect.equal
                (reviewMarkRestoreTarget (false, Reconciled) (entryWith true Cleared))
                (false, Cleared)
                "Vorzustand Reconciled: nie nach Reconciled schreiben"

        testCase "apply: EntryReviewMarkChangedInBb setzt beide Felder und löscht einen offenen Fehlschlag" <| fun () ->
            let e0 = entryWith false Uncleared
            let failed = apply (Some e0) (eventOn e0.Id UserInBb (EntryReviewMarkWriteBackFailed { Reason = "Timeout" }))
            Expect.equal failed.ReviewMarkWriteBackFailure (Some "Timeout") "Fehlschlag offen"
            let changed =
                apply
                    (Some failed)
                    (eventOn
                        e0.Id
                        UserInBb
                        (EntryReviewMarkChangedInBb {
                            OldApproved = false
                            NewApproved = true
                            OldCleared = Uncleared
                            NewCleared = Cleared
                        }))
            Expect.equal (changed.Approved, changed.Cleared) (true, Cleared) "neuer Stand"
            Expect.isNone changed.ReviewMarkWriteBackFailure "neue Geste setzt den Zustand zurück"

        testCase "apply: WrittenBackToYnab beendet den Fehlschlag" <| fun () ->
            let e0 = entryWith true Cleared
            let failed = apply (Some e0) (eventOn e0.Id UserInBb (EntryReviewMarkWriteBackFailed { Reason = "x" }))
            let done' = apply (Some failed) (eventOn e0.Id UserInBb EntryReviewMarkWrittenBackToYnab)
            Expect.isNone done'.ReviewMarkWriteBackFailure "beendet"

        testCase "Replay ergibt denselben Zustand wie apply nacheinander" <| fun () ->
            let entryId = newEntryId ()
            let events = [
                eventOn entryId YnabMirror (EntryObservedInYnab (observedPayload "ynab-r" false Uncleared))
                eventOn entryId UserInBb (EntryReviewMarkChangedInBb {
                    OldApproved = false; NewApproved = true; OldCleared = Uncleared; NewCleared = Cleared })
                eventOn entryId UserInBb (EntryReviewMarkWriteBackFailed { Reason = "Timeout" })
                eventOn entryId UserInBb EntryReviewMarkWrittenBackToYnab
                eventOn entryId UserInBb (EntryReviewMarkWriteBackFailed { Reason = "429" })
            ]
            let folded = events |> List.fold (fun s ev -> Some (apply s ev)) None
            Expect.equal (replay events) folded "Replay gleich Faltung"
            Expect.equal (replay events |> Option.get).ReviewMarkWriteBackFailure (Some "429") "letzter Fehlschlag gilt"

        testCase "Codec-Rundreise je Ereignis, Schema-Version 1" <| fun () ->
            let bodies = [
                EntryReviewMarkChangedInBb {
                    OldApproved = false; NewApproved = true; OldCleared = Uncleared; NewCleared = Reconciled }
                EntryReviewMarkWriteBackFailed { Reason = "Grund mit Umlaut: größer" }
                EntryReviewMarkWrittenBackToYnab
            ]
            for body in bodies do
                Expect.equal (schemaVersion body) 1 $"Version von {eventTypeName body}"
                let decoded = decodePayload noYnabAccountResolution (eventTypeName body) 1 (encodePayload body)
                Expect.equal decoded (Ok body) $"Rundreise {eventTypeName body}"

        testCase "Ereignis-Namen sind die in ADR 0050 vereinbarten" <| fun () ->
            Expect.equal
                (eventTypeName (EntryReviewMarkChangedInBb {
                    OldApproved = false; NewApproved = true; OldCleared = Uncleared; NewCleared = Cleared }))
                "EntryReviewMarkChangedInBb"
                "Changed"
            Expect.equal (eventTypeName (EntryReviewMarkWriteBackFailed { Reason = "" })) "EntryReviewMarkWriteBackFailed" "Failed"
            Expect.equal (eventTypeName EntryReviewMarkWrittenBackToYnab) "EntryReviewMarkWrittenBackToYnab" "WrittenBack"
    ]

let private withOpenFailure (entry: Entry) : Entry =
    apply (Some entry) (eventOn entry.Id UserInBb (EntryReviewMarkWriteBackFailed { Reason = "Timeout" }))

// --- Lesemodell ---

[<Tests>]
let reviewMarkReadModelTests =
    testList "Ledger Prüfvermerk (Lesemodell)" [

        testCase "ein alter Fehlschlag ändert NeedsReview nicht (ADR 0050, Punkt 11)" <| fun () ->
            let entry = entryWith true Cleared
            let viewOf e = Ledger.QueryHandlers.ReadModel.toEntryView Map.empty Map.empty MirroredFromYnab e
            Expect.equal (viewOf (withOpenFailure entry)).NeedsReview (viewOf entry).NeedsReview "gleiche Zählung"

        testCase "Historien-Sätze für die drei Ereignisse" <| fun () ->
            let describe = Ledger.QueryHandlers.ReadModel.describe
            Expect.equal
                (describe (EntryReviewMarkChangedInBb {
                    OldApproved = false; NewApproved = true; OldCleared = Uncleared; NewCleared = Cleared }))
                "In BB als geprüft markiert"
                "Setzen"
            Expect.equal
                (describe (EntryReviewMarkChangedInBb {
                    OldApproved = true; NewApproved = false; OldCleared = Cleared; NewCleared = Uncleared }))
                "In BB: Prüfvermerk entfernt"
                "Entfernen"
            Expect.equal (describe (EntryReviewMarkWriteBackFailed { Reason = "Timeout" })) "Prüfvermerk nicht in YNAB: Timeout" "Fehlschlag"
            Expect.equal (describe EntryReviewMarkWrittenBackToYnab) "Prüfvermerk in YNAB angekommen" "Erfolg"
    ]

// ============================================
// Befehle (In-Memory-SQLite)
// ============================================

[<Tests>]
let reviewMarkCommandTests =
    // Schema erst beim Ausführen eines Testfalls anlegen, nie beim Modul-Laden (ADR 0030).
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            body ())

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Ledger Prüfvermerk (Befehle)" [

        testCase "Reviewed schreibt genau ein Changed-Ereignis (UserInBb) und setzt approved und Cleared" <| fun () ->
            let entryId, _ = seedLinked false Uncleared
            let outcome = setReviewMark at entryId Reviewed |> Async.RunSynchronously |> unwrap

            Expect.equal outcome.Change ReviewMarkChanged "geändert"
            Expect.equal outcome.WriteBack ReviewMarkNotSent "nicht gesendet"
            Expect.equal
                outcome.Previous
                { IsApproved = false; ClearedState = ReviewUncleared }
                "Vorzustand für Rückgängig"
            let recorded = loadEventsForEntry entryId |> Async.RunSynchronously
            Expect.equal
                (recorded |> List.map (fun r -> r.EventType))
                [ "EntryObservedInYnab"; "EntryReviewMarkChangedInBb" ]
                "genau ein neues Ereignis"
            let changed = recorded |> List.last
            Expect.equal changed.Event.Actor UserInBb "Actor"
            Expect.equal
                changed.Event.Body
                (EntryReviewMarkChangedInBb {
                    OldApproved = false; NewApproved = true; OldCleared = Uncleared; NewCleared = Cleared })
                "Alt und Neu"
            let e = entryOf entryId
            Expect.equal (e.Approved, e.Cleared) (true, Cleared) "Zustand"
            Expect.isFalse (needsReview e) "nicht mehr zu prüfen"

        testCase "Reviewed auf Reconciled: nur approved, Cleared bleibt" <| fun () ->
            let entryId, _ = seedLinked false Reconciled
            setReviewMark at entryId Reviewed |> Async.RunSynchronously |> unwrap |> ignore
            let e = entryOf entryId
            Expect.equal (e.Approved, e.Cleared) (true, Reconciled) "Reconciled bleibt"
            let changed =
                loadEventsForEntry entryId |> Async.RunSynchronously |> List.last
            match changed.Event.Body with
            | EntryReviewMarkChangedInBb p ->
                Expect.equal (p.OldCleared, p.NewCleared) (Reconciled, Reconciled) "Cleared im Ereignis unverändert"
            | other -> failtest $"unerwartetes Ereignis {other}"

        testCase "Unreviewed auf Reconciled setzt nur approved, auf Cleared setzt Uncleared" <| fun () ->
            let reconciledId, _ = seedLinked true Reconciled
            setReviewMark at reconciledId Unreviewed |> Async.RunSynchronously |> unwrap |> ignore
            let r = entryOf reconciledId
            Expect.equal (r.Approved, r.Cleared) (false, Reconciled) "Reconciled bleibt"

            let clearedId, _ = seedLinked true Cleared
            setReviewMark at clearedId Unreviewed |> Async.RunSynchronously |> unwrap |> ignore
            let c = entryOf clearedId
            Expect.equal (c.Approved, c.Cleared) (false, Uncleared) "Cleared wird Uncleared"

        testCase "restoreReviewMark stellt den Vorzustand exakt her (Rundreise)" <| fun () ->
            let entryId, _ = seedLinked true Uncleared
            let outcome = setReviewMark at entryId Reviewed |> Async.RunSynchronously |> unwrap
            Expect.equal
                outcome.Previous
                { IsApproved = true; ClearedState = ReviewUncleared }
                "Vorzustand approved true, Uncleared"
            Expect.equal (entryOf entryId).Cleared Cleared "nach Reviewed bestätigt"

            let restored = restoreReviewMark at entryId outcome.Previous |> Async.RunSynchronously |> unwrap
            Expect.equal restored.Change ReviewMarkChanged "Rückgängig ändert"
            let e = entryOf entryId
            Expect.equal (e.Approved, e.Cleared) (true, Uncleared) "Ausgangszustand wieder da"

        testCase "restoreReviewMark schreibt nie von oder nach Reconciled" <| fun () ->
            let entryId, _ = seedLinked true Reconciled
            let previous = { IsApproved = false; ClearedState = ReviewCleared }
            restoreReviewMark at entryId previous |> Async.RunSynchronously |> unwrap |> ignore
            let e = entryOf entryId
            Expect.equal (e.Approved, e.Cleared) (false, Reconciled) "Reconciled bleibt, approved zurück"

            let toReconciledId, _ = seedLinked true Cleared
            restoreReviewMark at toReconciledId { IsApproved = true; ClearedState = ReviewReconciled }
            |> Async.RunSynchronously
            |> unwrap
            |> fun o -> Expect.equal o.Change ReviewMarkUnchanged "Vorzustand Reconciled: nichts zu tun"
            Expect.equal (eventTypesOf toReconciledId) [ "EntryObservedInYnab" ] "kein Ereignis"
            Expect.equal (entryOf toReconciledId).Cleared Cleared "nie nach Reconciled"

        testCase "Ziel gleich Ist: kein Ereignis, NoChange" <| fun () ->
            let entryId, _ = seedLinked true Cleared
            let outcome = setReviewMark at entryId Reviewed |> Async.RunSynchronously |> unwrap
            Expect.equal outcome.Change ReviewMarkUnchanged "keine Änderung"
            Expect.equal outcome.WriteBack ReviewMarkNotSent "nichts gesendet"
            Expect.equal (eventTypesOf entryId) [ "EntryObservedInYnab" ] "kein Ereignis"

        // ledger-p4n7c (ADR 0112 Punkt 3): es schreibt nur BB, auch auf einer nicht verknüpften Buchung entsteht kein
        // Fehlschlag „nicht verknüpft“.
        testCase "Setzen und Rückgängig schreiben verknüpft und nicht verknüpft nur EntryReviewMarkChangedInBb, ReviewMarkNotSent" <| fun () ->
            let linked, _ = seedLinked false Uncleared
            let unlinked = seedUnlinked ()
            for entryId in [ linked; unlinked ] do
                let before = eventTypesOf entryId
                let outcome = setReviewMark at entryId Reviewed |> Async.RunSynchronously |> unwrap
                Expect.equal outcome.Change ReviewMarkChanged "geändert"
                Expect.equal outcome.WriteBack ReviewMarkNotSent "nicht gesendet"
                let restored = restoreReviewMark at entryId outcome.Previous |> Async.RunSynchronously |> unwrap
                Expect.equal restored.Change ReviewMarkChanged "zurückgenommen"
                Expect.equal restored.WriteBack ReviewMarkNotSent "nicht gesendet (Rückgängig)"
                Expect.equal
                    (eventTypesOf entryId)
                    (before @ [ "EntryReviewMarkChangedInBb"; "EntryReviewMarkChangedInBb" ])
                    "nur die Entscheidungs-Ereignisse"
                Expect.isNone (entryOf entryId).ReviewMarkWriteBackFailure "kein Fehlschlag"

        testCase "eine in YNAB gelöschte Buchung wird abgelehnt, ohne Ereignis" <| fun () ->
            let entryId, _ = seedLinked false Uncleared
            appendAndApply [ eventOn entryId YnabMirror EntryDeletionObservedInYnab ] |> Async.RunSynchronously
            match setReviewMark at entryId Reviewed |> Async.RunSynchronously with
            | Error _ -> ()
            | Ok _ -> failtest "gelöschte Buchung muss abgelehnt werden"
            Expect.equal (eventTypesOf entryId) [ "EntryObservedInYnab"; "EntryDeletionObservedInYnab" ] "kein Ereignis"

    ]

// ============================================
// PUT an YNAB (Fake-Handler, kein echter Aufruf)
// ============================================

type private FakeHandler(status: HttpStatusCode, responseBody: string) =
    inherit HttpMessageHandler()
    member val Method : HttpMethod = null with get, set
    member val Url : string = "" with get, set
    member val Body : string = "" with get, set
    member val CallCount = 0 with get, set
    override this.SendAsync(request: HttpRequestMessage, _ct: Threading.CancellationToken) =
        task {
            this.CallCount <- this.CallCount + 1
            this.Method <- request.Method
            this.Url <- request.RequestUri.ToString()
            let! body = request.Content.ReadAsStringAsync()
            this.Body <- body
            return new HttpResponseMessage(status, Content = new StringContent(responseBody))
        }

let private sendWith (status: HttpStatusCode) (cleared: ReviewMarkCleared option) =
    let handler = new FakeHandler(status, "{}")
    use client = new HttpClient(handler)
    let result =
        sendReviewMark client (YnabBudgetId "budget-1") "tx-1" true cleared |> Async.RunSynchronously
    handler, result

[<Tests>]
let reviewMarkYnabClientTests =
    testList "YnabClient Prüfvermerk (Fake-Handler)" [

        testCase "Body trägt nur approved und gegebenenfalls cleared" <| fun () ->
            let withCleared = Thoth.Json.Net.Decode.fromString (Thoth.Json.Net.Decode.field "transaction" (Thoth.Json.Net.Decode.keyValuePairs Thoth.Json.Net.Decode.value)) (buildReviewMarkBody true (Some SendCleared))
            match withCleared with
            | Ok pairs -> Expect.equal (pairs |> List.map fst |> List.sort) [ "approved"; "cleared" ] "Felder mit cleared"
            | Error e -> failtest e
            let withoutCleared = Thoth.Json.Net.Decode.fromString (Thoth.Json.Net.Decode.field "transaction" (Thoth.Json.Net.Decode.keyValuePairs Thoth.Json.Net.Decode.value)) (buildReviewMarkBody false None)
            match withoutCleared with
            | Ok pairs -> Expect.equal (pairs |> List.map fst) [ "approved" ] "ohne cleared nur approved"
            | Error e -> failtest e

        testCase "cleared geht als cleared oder uncleared hinaus, nie als reconciled" <| fun () ->
            let body = buildReviewMarkBody true (Some SendCleared)
            Expect.stringContains body "\"cleared\": \"cleared\"" "cleared"
            Expect.stringContains (buildReviewMarkBody false (Some SendUncleared)) "\"cleared\": \"uncleared\"" "uncleared"
            Expect.isFalse (body.Contains "reconciled") "kein reconciled"

        testCase "Methode, Pfad und Body stimmen" <| fun () ->
            let handler, result = sendWith HttpStatusCode.OK (Some SendCleared)
            Expect.equal result (Ok ()) "200 ist Erfolg"
            Expect.equal handler.Method HttpMethod.Put "einzelne Buchung ändern ist PUT (YNAB-OpenAPI updateTransaction)"
            Expect.stringEnds handler.Url "/budgets/budget-1/transactions/tx-1" "Pfad"
            Expect.stringContains handler.Body "\"approved\": true" "approved"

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
            match sendReviewMark client (YnabBudgetId "b") "t" true None |> Async.RunSynchronously with
            | Error (YnabError.NetworkError _) -> ()
            | other -> failtest $"erwartet Netzfehler, war {other}"
    ]

// ============================================
// Schreib-Sperre (ADR 0055 Punkt 6, ledger-kfd5m)
// ============================================
//
// Bug ledger-kfd5m: die Prüfvermerk-Befehle liefen ohne Schreib-Sperre. Liest ein
// Spiegel-Lauf den YNAB-Stand zwischen Ereignis und PATCH, beobachtet er das alte
// `approved` als Änderung in YNAB und dreht den Haken zurück. Jeder Befehl muss auf einen
// laufenden Lauf warten: kein Ereignis und kein Push vor dem Ende des Laufs.

[<Tests>]
let reviewMarkWriteGuardTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            body ())

    let waitsForWriteGuard (entryId: EntryId) (command: Async<'a>) : 'a =
        let before = eventTypesOf entryId
        LedgerWriteGuardProbe.commandWaitsForWriteGuard
            (fun () -> Expect.equal (eventTypesOf entryId) before "noch kein Ereignis während der Sperre")
            command

    // Geteilt: die In-Memory-DB (`TestGroups.InMemoryDb`), dazu die prozessweite Schreib-Sperre: jeder Fall hält
    // die Sperre fest.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Ledger Prüfvermerk (Schreib-Sperre)" [

        testCase "Geprüft während die Schreib-Sperre gehalten ist schreibt erst nach der Freigabe" <| fun () ->
            let entryId, _ = seedLinked false Uncleared
            let outcome = waitsForWriteGuard entryId (setReviewMark at entryId Reviewed) |> unwrap
            Expect.equal outcome.Change ReviewMarkChanged "geändert"
            Expect.equal (eventTypesOf entryId) [ "EntryObservedInYnab"; "EntryReviewMarkChangedInBb" ] "Ereignis erst nach der Freigabe"

        testCase "Rückgängig beim Prüfvermerk während die Schreib-Sperre gehalten ist schreibt erst nach der Freigabe" <| fun () ->
            let entryId, _ = seedLinked true Cleared
            let previous = { IsApproved = false; ClearedState = ReviewUncleared }
            waitsForWriteGuard entryId (restoreReviewMark at entryId previous) |> unwrap |> ignore
            Expect.equal (eventTypesOf entryId) [ "EntryObservedInYnab"; "EntryReviewMarkChangedInBb" ] "Ereignis erst nach der Freigabe"
            Expect.isFalse (entryOf entryId).Approved "Vorzustand hergestellt"
    ]
