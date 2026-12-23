module LedgerDuplicateDecisionTests

// Eine wartende Buchung (unsicheres Duplikat) übernehmen oder verwerfen (ledger-r7h2w, ADR 0093 Punkt 4 bis 7).
//
//  * reine Domäne: Codec der drei Ereignisse, `apply` samt Invarianten, die Entscheidung eines erneuten Abrufs;
//  * die Befehle `confirmEntryIsNew`, `discardDuplicateEntry` und `restoreDiscardedDuplicate` gegen In-Memory-SQLite
//    (seit ledger-cmd1j ohne Push nach YNAB, ADR 0119);
//  * Replay mit allen drei Typen, Schreib-Sperre.

open System

do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Persistence
open Ledger.CommandHandlers

let private run (work: Async<'T>) = Async.RunSynchronously work
let private eur (amount: decimal) = { Amount = amount; Currency = "EUR" }
let private at = DateTime(2026, 11, 12, 9, 0, 0, DateTimeKind.Utc)

let private ev (entryId: EntryId) (actor: Actor) (body: LedgerEventBody) : LedgerEvent =
    { EntryId = entryId; OccurredAt = at; Actor = actor; Body = body }

let private heldPayload : EntryHeldAsPossibleDuplicatePayload =
    { Reason = "In YNAB steht eine Buchung mit gleichem Betrag am 11.11.2026 bei Markt."
      MatchYnabTransactionId = "ynab-treffer-r7h2w"
      MatchEntryId = Some (newEntryId ())
      Match = { Date = DateTime(2026, 11, 11); Amount = eur -50m; Payee = Some "Markt"; CategoryName = Some "Lebensmittel" } }

let private imported (account: LedgerAccountId) (reference: string) : LedgerEventBody =
    EntryImportedFromComdirect {
        AccountId = account
        ImportId = $"BB:{reference}"
        ComdirectReference = reference
        Date = DateTime(2026, 11, 12)
        Amount = eur -50m
        Payee = Some "Markt"
        Memo = None
        Cleared = Uncleared
        Approved = false
        FlagColor = None
        FlagName = None
    }

/// Ein eigenes, mit YNAB verbundenes Konto je Fall.
let private freshAccount () : LedgerAccountId * YnabAccountId =
    initializeLedgerSchema ()
    let account = LedgerAccountId (Guid.NewGuid())
    let ynab = YnabAccountId (Guid.NewGuid())
    saveAccount { Id = account; Name = "Girokonto"; Kind = BankAccount; BudgetAxis = InBudget; Link = YnabMirrored ynab; Closed = false } |> run
    account, ynab

/// Legt eine importierte Buchung an, `more` hängt weitere Ereignisse an. Liefert Konto, Reference und Id.
let private seed (more: EntryId -> LedgerEventBody list) : LedgerAccountId * string * EntryId =
    let account, _ = freshAccount ()
    let reference = $"r7h2w-{Guid.NewGuid():N}"
    let entryId = newEntryId ()
    let events = ev entryId ComdirectImport (imported account reference) :: (more entryId |> List.map (ev entryId ComdirectImport))
    appendAndApply events |> run
    account, reference, entryId

let private seedHeldWith (payload: EntryHeldAsPossibleDuplicatePayload) =
    seed (fun _ -> [ EntryHeldAsPossibleDuplicate payload ])

let private seedHeld () = seedHeldWith heldPayload

let private typesOf (entryId: EntryId) = loadEventsForEntry entryId |> run |> List.map (fun r -> r.EventType)

let private entryOf (entryId: EntryId) = loadEntry entryId |> run |> Option.get

let private balanceOf (account: LedgerAccountId) : Money option =
    let (LedgerAccountId accountGuid) = account
    loadAmountsForBalances () |> run
    |> List.filter (fun (id, _, _) -> id = accountGuid)
    |> List.map (fun (id, amount, deleted) -> { AccountId = id; Amount = amount; Removed = deleted })
    |> ledgerBalancesByAccount "EUR"
    |> Map.tryFind accountGuid

let private pageIdsOf (account: LedgerAccountId) (includeDeleted: bool) : Guid list =
    let (LedgerAccountId id) = account
    let query : LedgerEntryPageQuery =
        { AccountId = Some id
          Scope = EveryAccount
          Page = 0
          PageSize = 100
          LocallyRemoved = 0
          IncludeDeleted = includeDeleted
          OnlyNeedsReview = false
          QuestionFor = None
          WithoutCategory = false
          CategoryIds = []
          DateFrom = None
          DateTo = None
          Search = None
          AmountMin = None
          AmountMax = None
          AmountDirection = AllDirections
          Sort = LedgerSort.defaultSort }
    (Ledger.QueryHandlers.getLedgerEntriesPage query |> run).Entries |> List.map (fun e -> e.Id)

let private discardedPayload : EntryDiscardedAsDuplicateInBbPayload =
    { MatchedYnabTransactionId = Some heldPayload.MatchYnabTransactionId; MatchedEntryId = heldPayload.MatchEntryId }

// ============================================
// Domäne
// ============================================

[<Tests>]
let domainTests =
    testList "Wartende Buchung entscheiden: Domäne" [

        testCase "die drei Ereignisse tragen Typname und Version 1 und überstehen die Codec-Rundreise" <| fun () ->
            let bodies =
                [ EntryConfirmedAsNewInBb
                  EntryDiscardedAsDuplicateInBb discardedPayload
                  EntryDiscardedAsDuplicateInBb { MatchedYnabTransactionId = None; MatchedEntryId = None }
                  EntryDiscardRevokedInBb ]
            Expect.equal
                (bodies |> List.map eventTypeName |> List.distinct)
                [ "EntryConfirmedAsNewInBb"; "EntryDiscardedAsDuplicateInBb"; "EntryDiscardRevokedInBb" ]
                "Typnamen"
            for body in bodies do
                Expect.equal (schemaVersion body) 1 "Version"
                Expect.equal (decodePayload noYnabAccountResolution (eventTypeName body) 1 (encodePayload body)) (Ok body) $"Rundreise {eventTypeName body}"

        testCase "apply: Ist neu hebt die Wartemarke auf, Verwerfen löscht sie, Rückgängig lässt sie wieder warten" <| fun () ->
            let account = LedgerAccountId (Guid.NewGuid())
            let entryId = newEntryId ()
            let held =
                replay [ ev entryId ComdirectImport (imported account "dom")
                         ev entryId ComdirectImport (EntryHeldAsPossibleDuplicate heldPayload) ]
                |> Option.get
            let confirmed = apply (Some held) (ev entryId romanInBb EntryConfirmedAsNewInBb)
            Expect.isNone confirmed.PossibleDuplicate "wartet nicht mehr"
            Expect.isFalse confirmed.Removal.IsSome "zählt"
            let discarded = apply (Some held) (ev entryId romanInBb (EntryDiscardedAsDuplicateInBb discardedPayload))
            Expect.isTrue discarded.Removal.IsSome "zählt nirgends"
            Expect.isTrue (isDiscardedAsDuplicate discarded) "verworfen"
            let revoked = apply (Some discarded) (ev entryId romanInBb EntryDiscardRevokedInBb)
            Expect.equal revoked held "wartet wieder wie vorher"

        testCase "apply: Ist neu und Verwerfen nur bei wartender, Rückgängig nur bei verworfener Buchung" <| fun () ->
            let account = LedgerAccountId (Guid.NewGuid())
            let entryId = newEntryId ()
            let plain = replay [ ev entryId ComdirectImport (imported account "inv") ] |> Option.get
            let held = apply (Some plain) (ev entryId ComdirectImport (EntryHeldAsPossibleDuplicate heldPayload))
            let discarded = apply (Some held) (ev entryId romanInBb (EntryDiscardedAsDuplicateInBb discardedPayload))
            let linked = apply (Some plain) (ev entryId ComdirectImport (EntryLinkedToYnab { YnabTransactionId = "ynab-x" }))
            let throws entry body label =
                Expect.throws (fun () -> apply (Some entry) (ev entryId romanInBb body) |> ignore) label
            throws plain EntryConfirmedAsNewInBb "Ist neu ohne Warten"
            throws discarded EntryConfirmedAsNewInBb "Ist neu nach dem Verwerfen"
            throws linked EntryConfirmedAsNewInBb "Ist neu einer verknüpften"
            throws plain (EntryDiscardedAsDuplicateInBb discardedPayload) "Verwerfen ohne Warten"
            throws discarded (EntryDiscardedAsDuplicateInBb discardedPayload) "zweites Verwerfen"
            throws held EntryDiscardRevokedInBb "Rückgängig ohne Verwerfen"
            throws plain EntryDiscardRevokedInBb "Rückgängig einer gewöhnlichen Buchung"
            Expect.throws
                (fun () -> apply None (ev entryId romanInBb EntryConfirmedAsNewInBb) |> ignore)
                "unbekannte Buchung"

        testCase "erneuter Abruf: verworfen und wieder wartend übersprungen, übernommen und verknüpft schon importiert" <| fun () ->
            let account = LedgerAccountId (Guid.NewGuid())
            let entryId = newEntryId ()
            let held =
                replay [ ev entryId ComdirectImport (imported account "abruf")
                         ev entryId ComdirectImport (EntryHeldAsPossibleDuplicate heldPayload) ]
                |> Option.get
            let discarded = apply (Some held) (ev entryId romanInBb (EntryDiscardedAsDuplicateInBb discardedPayload))
            let revoked = apply (Some discarded) (ev entryId romanInBb EntryDiscardRevokedInBb)
            let confirmed = apply (Some held) (ev entryId romanInBb EntryConfirmedAsNewInBb)
            let linked = apply (Some confirmed) (ev entryId romanInBb (EntryLinkedToYnab { YnabTransactionId = "ynab-neu" }))
            Expect.equal (knownImportDecision discarded) SkipKnownImport "verworfen"
            Expect.equal (knownImportDecision revoked) SkipKnownImport "wieder wartend"
            Expect.equal (knownImportDecision linked) AlreadyLinkedImport "übernommen und verknüpft"

        testCase "das Payload des Verwerfens: eine leere YNAB-Id des Treffers wird None" <| fun () ->
            Expect.equal (discardedAsDuplicatePayloadOf heldPayload) discardedPayload "mit Treffer"
            Expect.equal
                (discardedAsDuplicatePayloadOf { heldPayload with MatchYnabTransactionId = ""; MatchEntryId = None })
                { MatchedYnabTransactionId = None; MatchedEntryId = None }
                "Treffer nicht wiedergefunden"
    ]

// ============================================
// Befehle
// ============================================

[<Tests>]
let commandTests =
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb <| testList "Wartende Buchung entscheiden: Befehle" [

        // banking-import-m7b3z (ADR 0112 Punkt 3): kein Push, nur die Entscheidung. Seit ledger-cmd1j der einzige Weg.
        testCase "Ist neu: nur die Entscheidung, kein Push, kein Fehlschlag, nur in BB" <| fun () ->
            let account, _, entryId = seedHeld ()
            let result = confirmEntryIsNew (romanAt at) entryId |> run
            Expect.equal result (Ok ()) "nur in BB"
            Expect.equal
                (typesOf entryId)
                [ "EntryImportedFromComdirect"; "EntryHeldAsPossibleDuplicate"; "EntryConfirmedAsNewInBb" ]
                "nur die Entscheidung"
            let recorded = loadEventsForEntry entryId |> run
            Expect.equal (recorded |> List.last).Event.Actor romanInBb "Actor"
            Expect.isFalse (entryOf entryId |> isHeldAsPossibleDuplicate) "wartet nicht mehr"
            Expect.equal (balanceOf account) (Some (eur -50m)) "zählt im Kontostand"
            Expect.equal (countNeedsReviewEntries (Some account) |> run) 1 "bleibt zu prüfen"

        testCase "Ist doppelt, verwerfen: Ereignis ohne YNAB, die Buchung zählt nirgends" <| fun () ->
            let account, _, entryId = seedHeld ()
            let (EntryId entryGuid) = entryId
            Expect.equal (countNeedsReviewEntries (Some account) |> run) 1 "vorher zu prüfen"
            Expect.equal (discardDuplicateEntry (romanAt at) entryId |> run) (Ok ()) "verworfen"
            let recorded = loadEventsForEntry entryId |> run |> List.last
            Expect.equal recorded.Event.Body (EntryDiscardedAsDuplicateInBb discardedPayload) "Payload mit Treffer"
            Expect.equal recorded.Event.Actor romanInBb "Actor"
            Expect.equal (countNeedsReviewEntries (Some account) |> run) 0 "nicht zu prüfen"
            Expect.equal (balanceOf account |> Option.defaultValue (eur 0m)) (eur 0m) "nicht im Kontostand"
            Expect.isFalse (pageIdsOf account false |> List.contains entryGuid) "fehlt ohne gelöschte zeigen"
            Expect.isTrue (pageIdsOf account true |> List.contains entryGuid) "steht unter gelöschte zeigen"

        testCase "Ist doppelt, verwerfen ohne wiedergefundenen Treffer: das Payload trägt keine leere YNAB-Id" <| fun () ->
            let _, _, entryId = seedHeldWith { heldPayload with MatchYnabTransactionId = ""; MatchEntryId = None }
            Expect.equal (discardDuplicateEntry (romanAt at) entryId |> run) (Ok ()) "verworfen"
            Expect.equal
                (loadEventsForEntry entryId |> run |> List.last).Event.Body
                (EntryDiscardedAsDuplicateInBb { MatchedYnabTransactionId = None; MatchedEntryId = None })
                "ohne Treffer"

        testCase "Rückgängig des Verwerfens: die Buchung wartet wieder und zählt wieder in zu prüfen" <| fun () ->
            let account, _, entryId = seedHeld ()
            discardDuplicateEntry (romanAt at) entryId |> run |> ignore
            Expect.equal (restoreDiscardedDuplicate (romanAt at) entryId |> run) (Ok ()) "zurückgeholt"
            Expect.equal (List.last (typesOf entryId)) "EntryDiscardRevokedInBb" "Ereignis"
            let entry = entryOf entryId
            Expect.isTrue (isAwaitingDuplicateDecision entry) "wartet wieder"
            Expect.equal (countNeedsReviewEntries (Some account) |> run) 1 "zu prüfen"
            Expect.equal (balanceOf account) (Some (eur -50m)) "zählt wieder im Kontostand"

        testCase "die Historie nennt jede Entscheidung" <| fun () ->
            let _, _, entryId = seedHeld ()
            discardDuplicateEntry (romanAt at) entryId |> run |> ignore
            restoreDiscardedDuplicate (romanAt at) entryId |> run |> ignore
            confirmEntryIsNew (romanAt at) entryId |> run |> ignore
            let (EntryId id) = entryId
            let lines = Ledger.QueryHandlers.getEntryHistory id |> run |> List.map (fun l -> l.Description)
            Expect.contains lines $"Vielleicht doppelt, zurückgehalten: {heldPayload.Reason}" "zurückgehalten"
            for line in [ "Als doppelt verworfen"; "Verwerfen zurückgenommen"; "Als neu übernommen" ] do
                Expect.contains lines line line

        testCase "Replay mit allen drei Typen ergibt denselben Zustand wie die Zustandstabelle" <| fun () ->
            let _, _, entryId = seedHeld ()
            discardDuplicateEntry (romanAt at) entryId |> run |> ignore
            restoreDiscardedDuplicate (romanAt at) entryId |> run |> ignore
            confirmEntryIsNew (romanAt at) entryId |> run |> ignore
            let fromLog = loadEventsForEntry entryId |> run |> List.map (fun r -> r.Event) |> replay
            Expect.equal fromLog (loadEntry entryId |> run) "gleich"
            Expect.containsAll
                (typesOf entryId)
                [ "EntryConfirmedAsNewInBb"; "EntryDiscardedAsDuplicateInBb"; "EntryDiscardRevokedInBb" ]
                "alle drei im Log"
    ]

/// Je Regel ein Fall: Befehl, Buchung, erwarteter Satz. Kein Ereignis.
[<Tests>]
let refusalTests =
    let confirm id = confirmEntryIsNew (romanAt at) id |> run |> Result.map ignore
    let discard id = discardDuplicateEntry (romanAt at) id |> run
    let restore id = restoreDiscardedDuplicate (romanAt at) id |> run
    let plain () = let _, _, id = seed (fun _ -> []) in id
    let linked () = let _, _, id = seed (fun _ -> [ EntryLinkedToYnab { YnabTransactionId = $"ynab-{Guid.NewGuid():N}" } ]) in id
    let discarded () =
        let _, _, id = seedHeld ()
        discardDuplicateEntry (romanAt at) id |> run |> ignore
        id
    let held () = let _, _, id = seedHeld () in id
    let cases =
        [ "Ist neu: nicht wartend", confirm, plain, duplicateNotAwaitingText
          "Ist neu: verknüpft", confirm, linked, duplicateAlreadyTakenOverText
          "Ist neu: schon verworfen", confirm, discarded, duplicateAlreadyDiscardedText
          "Verwerfen: nicht wartend", discard, plain, duplicateNotAwaitingText
          "Verwerfen: verknüpft", discard, linked, duplicateAlreadyTakenOverText
          "Verwerfen: schon verworfen", discard, discarded, duplicateAlreadyDiscardedText
          "Rückgängig: nicht verworfen", restore, held, duplicateNotDiscardedText ]
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb <| testList "Wartende Buchung entscheiden: Ablehnungen" [
        for name, command, arrange, text in cases do
            testCase name <| fun () ->
                let entryId = arrange ()
                let before = typesOf entryId
                Expect.equal (command entryId) (Error text) "der Satz"
                Expect.equal (typesOf entryId) before "kein Ereignis"
        testCase "unbekannte Buchung: alle drei Befehle lehnen ab" <| fun () ->
            initializeLedgerSchema ()
            for command in [ confirm; discard; restore ] do
                Expect.equal (command (newEntryId ())) (Error "Buchung nicht gefunden") "unbekannt"
    ]

[<Tests>]
let writeGuardTests =
    // Geteilt: die In-Memory-DB (`TestGroups.InMemoryDb`), dazu die prozessweite Schreib-Sperre: jeder Fall hält
    // die Sperre fest.
    testSequencedGroup TestGroups.InMemoryDb <| testList "Wartende Buchung entscheiden: Schreib-Sperre" [
        testCase "Ist neu während die Schreib-Sperre gehalten ist schreibt erst nach der Freigabe" <| fun () ->
            global.Persistence.initializeDatabase ()
            let _, _, entryId = seedHeld ()
            let before = typesOf entryId
            let result =
                LedgerWriteGuardProbe.commandWaitsForWriteGuard
                    (fun () -> Expect.equal (typesOf entryId) before "noch kein Ereignis während der Sperre")
                    (confirmEntryIsNew (romanAt at) entryId)
            Expect.equal result (Ok ()) "nur in BB"
            Expect.equal (List.last (typesOf entryId)) "EntryConfirmedAsNewInBb" "Entscheidung nach der Freigabe"

        testCase "Verwerfen und Rückgängig warten auf die Schreib-Sperre" <| fun () ->
            global.Persistence.initializeDatabase ()
            let _, _, entryId = seedHeld ()
            let before = typesOf entryId
            let waits command =
                LedgerWriteGuardProbe.commandWaitsForWriteGuard
                    (fun () -> Expect.equal (typesOf entryId) before "noch kein Ereignis während der Sperre")
                    command
            Expect.equal (waits (discardDuplicateEntry (romanAt at) entryId)) (Ok ()) "verworfen"
            let afterDiscard = typesOf entryId
            Expect.equal
                (LedgerWriteGuardProbe.commandWaitsForWriteGuard
                    (fun () -> Expect.equal (typesOf entryId) afterDiscard "noch kein Ereignis während der Sperre")
                    (restoreDiscardedDuplicate (romanAt at) entryId))
                (Ok ())
                "zurückgeholt"
    ]
