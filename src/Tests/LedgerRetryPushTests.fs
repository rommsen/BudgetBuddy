module LedgerRetryPushTests

// "Erneut senden" am Hinweis "Noch nicht in YNAB" (ledger-cks06): Push genau dieser einen
// nicht verknüpften Buchung, Verknüpfung bei Erfolg, Fehlschlag mit Grund und Zeitpunkt,
// Ablehnung ohne Push bei verknüpften oder gelöschten Buchungen. Den Spiegel-Lauf vor dem Senden einer in BB
// erfassten Buchung gibt es seit ledger-wy10y nicht mehr (ADR 0119).

open System

// CRITICAL: Testmodus setzen, BEVOR das Persistence-Modul initialisiert wird.
do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Shared.Domain
open Ledger.Events
open Ledger.Persistence
open Ledger.CommandHandlers

let private eur (amount: decimal) = { Amount = amount; Currency = "EUR" }
let private accountId = LedgerAccountId (Guid.Parse "0195c000-0000-7000-8000-0000000c5606")
let private at = DateTime(2026, 10, 25, 10, 0, 0, DateTimeKind.Utc)

/// Legt eine Quick-Add-Buchung mit eigenem Payee an und liefert ihre Id.
let private newEntry (label: string) : EntryId =
    let entryId = newEntryId ()
    let payload : CashExpenseAddedPayload = {
        AccountId = accountId
        Date = DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc)
        Amount = eur -4.50m
        Payee = Some $"cks06-{label}-{Guid.NewGuid()}"
        Memo = None
        Category = None
        Cleared = Uncleared
        Approved = false
        ImportId = None
    }
    appendAndApply [ { EntryId = entryId; OccurredAt = at; Actor = QuickAdd; Body = CashExpenseAdded payload } ]
    |> Async.RunSynchronously
    entryId

let private append (entryId: EntryId) (body: LedgerEventBody) =
    appendAndApply [ { EntryId = entryId; OccurredAt = at; Actor = QuickAdd; Body = body } ]
    |> Async.RunSynchronously

/// Ein Push, der seine Aufrufe mitzählt (die Id der gesendeten Buchung).
let private countingPush (result: YnabResult<string>) =
    let calls = ResizeArray<EntryId>()
    let push : EntryPush =
        fun entry ->
            calls.Add entry.Id
            async.Return result
    calls, push

let private retry (push: EntryPush) (entryId: EntryId) =
    retryPushToYnab (at.AddHours 2.0) push entryId |> Async.RunSynchronously

let private eventTypesOf (entryId: EntryId) =
    loadEventsForEntry entryId |> Async.RunSynchronously |> List.map (fun r -> r.EventType)

[<Tests>]
let retryPushTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            body ())

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Ledger Erneut senden (Noch nicht in YNAB)" [

        testCase "Erfolg: pusht genau diese Buchung und verknüpft sie, der Fehlschlag ist weg" <| fun () ->
            let entryId = newEntry "ok"
            let other = newEntry "andere"
            append entryId (EntryPushToYnabFailed { Reason = "Netzwerkfehler: Timeout" })
            let calls, push = countingPush (Ok "ynab-cks06-1")
            Expect.equal (retry push entryId) (Ok PushToYnabSent) "gesendet"
            Expect.equal (List.ofSeq calls) [ entryId ] "genau ein Push, für genau diese Buchung"
            let entry = loadEntry entryId |> Async.RunSynchronously |> Option.get
            Expect.isTrue entry.LinkedToYnab "verknüpft"
            Expect.isNone entry.PushToYnabFailure "Fehlschlag gelöscht"
            let links = linksForEntry entryId |> Async.RunSynchronously
            Expect.equal (currentYnabTransactionId links) (Some "ynab-cks06-1") "YNAB-Id gesetzt"
            let otherEntry = loadEntry other |> Async.RunSynchronously |> Option.get
            Expect.isFalse otherEntry.LinkedToYnab "andere Buchung unberührt"

        testCase "Fehlschlag: speichert Grund und neuen Zeitpunkt, bleibt nicht verknüpft" <| fun () ->
            let entryId = newEntry "fail"
            append entryId (EntryPushToYnabFailed { Reason = "alter Grund" })
            let _, push = countingPush (Error (YnabError.NetworkError "Timeout"))
            let expected = ynabErrorText (YnabError.NetworkError "Timeout")
            Expect.equal (retry push entryId) (Ok (PushToYnabFailed expected)) "Fehlschlag gemeldet"
            let entry = loadEntry entryId |> Async.RunSynchronously |> Option.get
            Expect.isFalse entry.LinkedToYnab "nicht verknüpft"
            Expect.equal
                entry.PushToYnabFailure
                (Some { Reason = expected; FailedAt = at.AddHours 2.0 })
                "neuer Grund und neuer Zeitpunkt ersetzen den alten"

        testCase "eine schon verknüpfte Buchung wird abgelehnt, ohne Push" <| fun () ->
            let entryId = newEntry "linked"
            append entryId (EntryLinkedToYnab { YnabTransactionId = "ynab-cks06-2" })
            let calls, push = countingPush (Ok "ynab-cks06-zweite")
            Expect.isError (retry push entryId) "abgelehnt"
            Expect.isEmpty calls "kein Push"
            Expect.equal (eventTypesOf entryId) [ "CashExpenseAdded"; "EntryLinkedToYnab" ] "keine neuen Ereignisse"

        testCase "eine in YNAB gelöschte Buchung wird abgelehnt, ohne Push" <| fun () ->
            let entryId = newEntry "deleted"
            append entryId EntryDeletionObservedInYnab
            let calls, push = countingPush (Ok "ynab-cks06-3")
            Expect.isError (retry push entryId) "abgelehnt"
            Expect.isEmpty calls "kein Push"

        testCase "eine unbekannte Buchung wird abgelehnt, ohne Push" <| fun () ->
            let calls, push = countingPush (Ok "ynab-cks06-4")
            Expect.isError (retry push (newEntryId ())) "abgelehnt"
            Expect.isEmpty calls "kein Push"

        testCase "Verknüpfung und Fehlschlag aus Erneut senden tragen den Actor Roman in BB" <| fun () ->
            let actorsAfter (result: YnabResult<string>) =
                let entryId = newEntry "actor"
                let _, push = countingPush result
                retry push entryId |> ignore
                loadEventsForEntry entryId |> Async.RunSynchronously |> List.map (fun r -> r.EventType, r.Event.Actor)
            Expect.equal
                (actorsAfter (Ok $"ynab-bk3q8-{Guid.NewGuid()}"))
                [ "CashExpenseAdded", QuickAdd; "EntryLinkedToYnab", UserInBb ]
                "Verknüpfung mit UserInBb"
            Expect.equal
                (actorsAfter (Error (YnabError.NetworkError "Timeout")))
                [ "CashExpenseAdded", QuickAdd; "EntryPushToYnabFailed", UserInBb ]
                "Fehlschlag mit UserInBb"
    ]

// ============================================
// Erneut senden unter der Schreib-Sperre (ADR 0055 Punkt 6, ledger-kfd5m)
// ============================================

[<Tests>]
let retryPushWriteGuardTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            body ())

    // Geteilt: die In-Memory-DB (`TestGroups.InMemoryDb`), dazu die prozessweite Schreib-Sperre: jeder Fall hält
    // die Sperre fest.
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Ledger Erneut senden (Schreib-Sperre)" [

        testCase "Erneut senden während die Schreib-Sperre gehalten ist pusht und verknüpft erst nach der Freigabe" <| fun () ->
            // ledger-kfd5m: `retryPushToYnab` lief ohne Schreib-Sperre. Ein Lauf zwischen
            // Push und `EntryLinkedToYnab` sah die YNAB-Buchung ohne Partner und legte eine
            // zweite Buchung an.
            let entryId = newEntry "sperre"
            append entryId (EntryPushToYnabFailed { Reason = "Netzwerkfehler: Timeout" })
            let calls, push = countingPush (Ok $"ynab-kfd5m-{Guid.NewGuid()}")

            let result =
                LedgerWriteGuardProbe.commandWaitsForWriteGuard
                    (fun () ->
                        Expect.equal (eventTypesOf entryId) [ "CashExpenseAdded"; "EntryPushToYnabFailed" ] "noch keine Verknüpfung während der Sperre"
                        Expect.isEmpty calls "noch kein Push")
                    (retryPushToYnab (at.AddHours 2.0) push entryId)

            Expect.equal result (Ok PushToYnabSent) "gesendet"
            Expect.equal
                (eventTypesOf entryId)
                [ "CashExpenseAdded"; "EntryPushToYnabFailed"; "EntryLinkedToYnab" ]
                "Verknüpfung erst nach der Freigabe"
            Expect.equal calls.Count 1 "ein Push"

    ]

// ============================================
// Erneut senden einer in BB erfassten Buchung und eines Comdirect-Imports (ledger-ay81j, ledger-p3vq8)
// ============================================

/// Ein mit YNAB verknüpftes Kassenbuch-Konto.
let private mirroredAccount () : Ledger.Domain.LedgerAccount * YnabAccountId =
    let ynab = YnabAccountId (Guid.NewGuid())
    let account : Ledger.Domain.LedgerAccount =
        { Id = LedgerAccountId (Guid.NewGuid()); Name = $"Bar-{Guid.NewGuid()}"; Kind = Ledger.Domain.CashAccount; BudgetAxis = Ledger.Domain.InBudget
          Link = Ledger.Domain.YnabMirrored ynab; Closed = false }
    saveAccount account |> Async.RunSynchronously
    account, ynab

/// Eine Quick-Add-Buchung auf `account` mit offenem Fehlschlag (Zeitüberschreitung).
let private openCapture (account: LedgerAccountId) (payee: string) : EntryId =
    let entryId = newEntryId ()
    appendAndApply [
        { EntryId = entryId; OccurredAt = at; Actor = QuickAdd
          Body =
            CashExpenseAdded {
                AccountId = account; Date = DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc); Amount = eur -4.50m
                Payee = Some payee; Memo = None; Category = None; Cleared = Uncleared; Approved = false; ImportId = None } }
        { EntryId = entryId; OccurredAt = at; Actor = QuickAdd; Body = EntryPushToYnabFailed { Reason = "Zeitüberschreitung" } }
    ]
    |> Async.RunSynchronously
    entryId

let private fakeSettings : string -> Async<string option> =
    let map = Map [ "ynab_token", "token-kuenstlich"; "ynab_default_budget_id", "budget-kuenstlich" ]
    fun key -> async.Return (Map.tryFind key map)

[<Tests>]
let retryOpenCaptureTests =
    let testCase name body =
        testCase name (fun () ->
            initializeLedgerSchema ()
            global.Persistence.initializeDatabase ()
            body ())

    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Ledger Erneut senden einer erfassten Buchung" [

        testCase "eine in BB erfasste Buchung geht mit genau einem Push ohne import_id hinaus" <| fun () ->
            let account, _ = mirroredAccount ()
            let entryId = openCapture account.Id $"ay81j-{Guid.NewGuid()}"
            let sent = ResizeArray<string option>()
            let create importId _ _ _ _ _ _ =
                sent.Add importId
                async.Return (Ok $"ynab-ay81j-{Guid.NewGuid()}")
            let push = Server.Api.entryPushFor create (Server.YnabTarget.resolveWith fakeSettings |> Async.RunSynchronously)
            let result =
                retryPushToYnab (at.AddHours 2.0) push entryId |> Async.RunSynchronously
            Expect.equal result (Ok PushToYnabSent) "gesendet"
            Expect.equal (List.ofSeq sent) [ None ] "genau ein Push, ohne import_id"

        testCase "ein Comdirect-Import, dessen import_id YNAB schon kennt (409): gesendet, kein Fehlschlag" <| fun () ->
            // Die verlorene Antwort eines Comdirect-Pushs: 409 heißt angekommen (ledger-p3vq8), nicht gescheitert.
            let account, _ = mirroredAccount ()
            let entryId = newEntryId ()
            let reference = $"ay81j-{Guid.NewGuid():N}".Substring(0, 20)
            appendAndApply [
                { EntryId = entryId; OccurredAt = at; Actor = ComdirectImport
                  Body =
                    EntryImportedFromComdirect {
                        AccountId = account.Id; ImportId = $"BB:{reference}"; ComdirectReference = reference
                        Date = at.Date; Amount = eur -9m; Payee = Some "Markt"; Memo = None
                        Cleared = Uncleared; Approved = false; FlagColor = None; FlagName = None } }
                { EntryId = entryId; OccurredAt = at; Actor = ComdirectImport; Body = EntryPushToYnabFailed { Reason = "Zeitüberschreitung" } }
            ]
            |> Async.RunSynchronously
            let calls, push = countingPush (Error YnabError.ImportIdAlreadyInYnab)
            let result =
                retryPushToYnab (at.AddHours 2.0) push entryId
                |> Async.RunSynchronously
            Expect.equal result (Ok PushToYnabSent) "gesendet"
            Expect.equal calls.Count 1 "ein Push"
            Expect.equal (eventTypesOf entryId) [ "EntryImportedFromComdirect"; "EntryPushToYnabFailed" ] "kein neuer Fehlschlag"

    ]
