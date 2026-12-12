module LedgerEntryRemovalTests

// Der Grund, warum eine Buchung nicht mehr zählt (ledger-k2p9w):
//
//  * reine Domäne: `apply` setzt den Grund je Ereignis und nimmt ihn bei den drei Rücknahmen zurück, eine spätere
//    Lösch-Beobachtung des Spiegels ändert ihn nicht; `isDiscardedAsDuplicate` liest den Grund; `removalShown` nennt
//    ihn mit dem Schalter „ohne YNAB“;
//  * Lesesicht: `ReadModel.toEntryView` vor und nach dem Umschalten;
//  * Ablehnungen der Befehle gegen In-Memory-SQLite: das Wort der Ursache, der Spiegel-Fall mit beiden Schalterständen;
//  * Lese-Endpoints über `Server.Api.ledgerApi`: der Spiegel-Fall mit beiden Schalterständen;
//  * Migration: eine Datenbank im alten Schema (`deleted_in_ynab`, ohne Grund) bekommt den Grund aus dem Log, gleich
//    dem Replay; ein abgebrochener erster Start wird nachgeholt, ein Log ohne Grund bricht den Start ab.

open System

do Environment.SetEnvironmentVariable("USE_MEMORY_DB", "true")

open Expecto
open Dapper
open Microsoft.Data.Sqlite
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Persistence
open Ledger.CommandHandlers

let private run (work: Async<'T>) = Async.RunSynchronously work
let private eur (amount: decimal) : Money = { Amount = amount; Currency = "EUR" }
let private at = DateTime(2026, 12, 12, 9, 0, 0, DateTimeKind.Utc)
let private day = DateTime(2026, 12, 12)

let private ev (entryId: EntryId) (body: LedgerEventBody) : LedgerEvent =
    { EntryId = entryId; OccurredAt = at; Actor = UserInBb; Body = body }

let private cash (account: LedgerAccountId) : LedgerEventBody =
    CashExpenseAdded {
        AccountId = account
        Date = day
        Amount = eur -12m
        Payee = Some "Bäcker"
        Memo = None
        Category = None
        Cleared = Uncleared
        Approved = false
        ImportId = None
    }

let private held : EntryHeldAsPossibleDuplicatePayload =
    { Reason = "In YNAB steht eine Buchung mit gleichem Betrag."
      MatchYnabTransactionId = "ynab-treffer-k2p9w"
      MatchEntryId = None
      Match = { Date = day; Amount = eur -12m; Payee = Some "Bäcker"; CategoryName = None } }

let private deletedInBb : LedgerEventBody =
    EntryDeletedInBb {
        YnabTransactionId = None
        Date = day
        Amount = eur -12m
        Payee = Some "Bäcker"
        Memo = None
        Category = None
        Splits = []
        TransferAccountId = None
        FlagColor = None
        Cleared = Uncleared
        Approved = false
        ImportId = None
    }

let private merged () : LedgerEventBody =
    EntryMergedIntoOtherObservedInYnab {
        SurvivorEntryId = newEntryId ()
        SurvivorYnabTransactionId = "ynab-bleibt-k2p9w"
        AbsorbedYnabTransactionId = "ynab-weg-k2p9w"
        SurvivorPayee = Some "Bäcker"
        SurvivorDate = day
    }

let private counterpartRemoved (reason: TransferCounterpartRemovalReason) : LedgerEventBody =
    TransferCounterpartRemovedInBb { PartnerEntryId = newEntryId (); Reason = reason; Amount = eur -12m; Date = day }

let private discardedAsDuplicate : LedgerEventBody list =
    [ EntryHeldAsPossibleDuplicate held
      EntryDiscardedAsDuplicateInBb { MatchedYnabTransactionId = None; MatchedEntryId = None } ]

/// Jede Ursache: Name, die Ereignisse nach der Entstehung, der Grund, den `apply` setzt.
let private causes () : (string * LedgerEventBody list * EntryRemoval) list =
    [ "Spiegel sieht die Löschung", [ EntryDeletionObservedInYnab ], DeletionObservedInYnab
      "in YNAB zusammengelegt", [ merged () ], MergedIntoOtherInYnab
      "in BB gelöscht", [ deletedInBb ], DeletedInBb
      "verworfen", [ EntryDiscardedInBb { YnabTransactionId = None } ], DiscardedInBb
      "als doppelt verworfen", discardedAsDuplicate, DiscardedAsDuplicateInBb
      "Gegenbuchung, Partner gelöscht", [ counterpartRemoved PartnerDeleted ], CounterpartRemovedInBb PartnerDeleted
      "Gegenbuchung, Partner verworfen", [ counterpartRemoved PartnerDiscarded ], CounterpartRemovedInBb PartnerDiscarded
      "Gegenbuchung, Übertrag aufgehoben", [ counterpartRemoved TransferCleared ], CounterpartRemovedInBb TransferCleared ]

let private stateAfter (bodies: LedgerEventBody list) : Entry =
    let entryId = newEntryId ()
    cash (LedgerAccountId (Guid.NewGuid())) :: bodies |> List.map (ev entryId) |> replay |> Option.get

/// Setzt den Schalter „ohne YNAB“ in der geteilten In-Memory-DB für die Dauer von `body` und stellt danach den vorigen
/// Stand her.
let private withWithoutYnab (body: unit -> unit) =
    let key = Server.YnabTarget.WithoutYnabSettingKey
    let previous = global.Persistence.Settings.getSetting key |> run
    global.Persistence.Settings.setSetting key "2027-02-02T08:00:00.0000000Z" false |> run
    try
        body ()
    finally
        match previous with
        | Some value -> global.Persistence.Settings.setSetting key value false |> run
        | None -> global.Persistence.Settings.deleteSetting key |> run

/// Ein eigenes Konto je Fall.
let private freshAccount () : LedgerAccountId =
    global.Persistence.initializeDatabase ()
    initializeLedgerSchema ()
    let account = LedgerAccountId (Guid.NewGuid())
    saveAccount { Id = account; Name = "Bargeld"; Kind = BankAccount; Link = BbOwned; Closed = false } |> run
    account

let private seedRemoved (bodies: LedgerEventBody list) : EntryId =
    let account = freshAccount ()
    let entryId = newEntryId ()
    cash account :: bodies |> List.map (ev entryId) |> appendAndApply |> run
    entryId

let private memoRefusal (entryId: EntryId) : Result<MemoOutcome, string> =
    setEntryMemo at None entryId "Notiz" |> run

/// Die Nummern der Historie-Einträge mit `Removes`, wie `getEntryHistory` sie liefert.
let private removingSequences (entryId: EntryId) : int list =
    let (EntryId id) = entryId
    Ledger.QueryHandlers.getEntryHistory id |> run |> List.filter (fun l -> l.Removes) |> List.map (fun l -> l.Sequence)

[<CLIMutable>]
type private StoredRemoval = { id: string; removed: int64; removal_reason: string }

let private exec (conn: SqliteConnection) (sql: string) =
    use cmd = new SqliteCommand(sql, conn)
    cmd.ExecuteNonQuery() |> ignore

[<Tests>]
let domainTests =
    testList "Grund der Löschung: Domäne (ledger-k2p9w)" [

        testCase "apply setzt je Ereignis den Grund, eine lebende Buchung hat keinen" <| fun () ->
            Expect.isNone (stateAfter []).Removal "lebt"
            for label, bodies, expected in causes () do
                Expect.equal (stateAfter bodies).Removal (Some expected) label

        testCase "die drei Rücknahmen nehmen den Grund zurück" <| fun () ->
            let restored =
                stateAfter [ deletedInBb; EntryRestoredInBb { OldYnabTransactionId = None; NewYnabTransactionId = None; NewImportId = None } ]
            Expect.isNone restored.Removal "EntryRestoredInBb"
            Expect.isNone (stateAfter (discardedAsDuplicate @ [ EntryDiscardRevokedInBb ])).Removal "EntryDiscardRevokedInBb"
            let counterpartBack =
                stateAfter [ counterpartRemoved PartnerDeleted; TransferCounterpartRestoredInBb { PartnerEntryId = newEntryId () } ]
            Expect.isNone counterpartBack.Removal "TransferCounterpartRestoredInBb"

        testCase "eine spätere Lösch-Beobachtung des Spiegels ändert einen gesetzten Grund nicht" <| fun () ->
            Expect.equal (stateAfter [ deletedInBb; EntryDeletionObservedInYnab ]).Removal (Some DeletedInBb) "in BB gelöscht"
            let discarded = stateAfter [ EntryDiscardedInBb { YnabTransactionId = None }; EntryDeletionObservedInYnab ]
            Expect.equal discarded.Removal (Some DiscardedInBb) "verworfen"

        testCase "als doppelt verworfen liest den Grund, nicht Wartemarke und Löschung zusammen" <| fun () ->
            Expect.isTrue (isDiscardedAsDuplicate (stateAfter discardedAsDuplicate)) "verworfen"
            Expect.isFalse (isDiscardedAsDuplicate (stateAfter [ EntryHeldAsPossibleDuplicate held ])) "wartet nur"
            // Wartemarke und ein anderer Grund: nicht als doppelt verworfen.
            let otherReason = { stateAfter [ deletedInBb ] with PossibleDuplicate = Some held }
            Expect.isFalse (isDiscardedAsDuplicate otherReason) "anderer Grund"

        testCase "removalShown nennt den Spiegel-Fall vor dem Umschalten in YNAB gelöscht, danach gelöscht" <| fun () ->
            let shown =
                [ DeletedInBb, RemovedDeleted, RemovedDeleted
                  DiscardedInBb, RemovedDiscarded, RemovedDiscarded
                  DiscardedAsDuplicateInBb, RemovedAsDuplicate, RemovedAsDuplicate
                  MergedIntoOtherInYnab, RemovedMerged, RemovedMerged
                  DeletionObservedInYnab, RemovedInYnab, RemovedDeleted
                  CounterpartRemovedInBb PartnerDeleted, RemovedDeleted, RemovedDeleted
                  CounterpartRemovedInBb PartnerDiscarded, RemovedDiscarded, RemovedDiscarded
                  CounterpartRemovedInBb TransferCleared, RemovedTransferCleared, RemovedTransferCleared ]
            for removal, withYnab, withoutYnab in shown do
                Expect.equal (removalShown false removal) withYnab $"{removal} mit YNAB"
                Expect.equal (removalShown true removal) withoutYnab $"{removal} ohne YNAB"

        testCase "die Wörter je Grund und die Sätze der Ablehnung" <| fun () ->
            Expect.equal
                [ for r in [ RemovedDeleted; RemovedDiscarded; RemovedAsDuplicate; RemovedMerged; RemovedInYnab; RemovedTransferCleared ] ->
                      removalWord r ]
                [ "gelöscht"; "verworfen"; "als doppelt verworfen"; "zusammengelegt"; "in YNAB gelöscht"; "Übertrag aufgehoben" ]
                "Wörter"
            Expect.equal (removedRefusalText RemovedMerged) "Die Buchung ist mit einer anderen zusammengelegt" "zusammengelegt"
            Expect.equal (removedRefusalText RemovedTransferCleared) "Der Übertrag ist aufgehoben" "Übertrag aufgehoben"
            Expect.equal (removedRefusalText RemovedAsDuplicate) "Die Buchung ist als doppelt verworfen" "als doppelt verworfen"
            Expect.equal
                (removedLockReason RemovedMerged "die Buchung lässt sich nicht aufteilen")
                "Zusammengelegt, die Buchung lässt sich nicht aufteilen"
                "Sperrgrund am Satzanfang groß"

        testCase "der Sperrgrund des Betrags nennt das Wort der Ursache, auch als doppelt verworfen" <| fun () ->
            Expect.equal
                (amountNotChangeableReason false false (stateAfter discardedAsDuplicate) None)
                (Some "Als doppelt verworfen, der Betrag lässt sich nicht ändern")
                "als doppelt verworfen"
            Expect.equal
                (amountNotChangeableReason true false (stateAfter [ counterpartRemoved TransferCleared ]) None)
                (Some "Übertrag aufgehoben, der Betrag lässt sich nicht ändern")
                "Übertrag aufgehoben"
    ]

[<Tests>]
let readModelTests =
    testList "Grund der Löschung: Lesesicht (ledger-k2p9w)" [
        testCase "toEntryView nennt den Spiegel-Fall vor dem Umschalten in YNAB gelöscht, danach gelöscht" <| fun () ->
            let entry = stateAfter [ EntryDeletionObservedInYnab ]
            let view withoutYnab =
                Ledger.QueryHandlers.ReadModel.toEntryView true withoutYnab Map.empty Map.empty MirroredFromYnab entry
            Expect.equal (view false).Removal (Some RemovedInYnab) "vor dem Umschalten"
            Expect.equal (view true).Removal (Some RemovedDeleted) "nach dem Umschalten"
            Expect.equal
                (view true).AmountLockReason
                (Some "Gelöscht, der Betrag lässt sich nicht ändern")
                "Sperrgrund des Betrags nach dem Umschalten"

        testCase "toEntryView liefert für jede Ursache das Wort, eine lebende Buchung keins" <| fun () ->
            let view entry = Ledger.QueryHandlers.ReadModel.toEntryView true false Map.empty Map.empty MirroredFromYnab entry
            Expect.isNone (view (stateAfter [])).Removal "lebt"
            Expect.equal (view (stateAfter [ merged () ])).Removal (Some RemovedMerged) "zusammengelegt"
            Expect.equal (view (stateAfter [ deletedInBb ])).Removal (Some RemovedDeleted) "in BB gelöscht"
            Expect.equal (view (stateAfter discardedAsDuplicate)).Removal (Some RemovedAsDuplicate) "als doppelt verworfen"
            Expect.equal
                (view (stateAfter [ counterpartRemoved PartnerDiscarded ])).Removal
                (Some RemovedDiscarded)
                "Gegenbuchung wie der Partner"
    ]

[<Tests>]
let refusalTests =
    // Geteilt: die In-Memory-DB und die Einstellung „ohne YNAB“ darin. Die DB-Listen laufen nacheinander in dieser
    // Gruppe, parallel zum Rest (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb <| testList "Grund der Löschung: Ablehnungen der Befehle (ledger-k2p9w)" [

        testCase "der Spiegel-Fall heißt vor dem Umschalten in YNAB gelöscht, danach gelöscht" <| fun () ->
            let entryId = seedRemoved [ EntryDeletionObservedInYnab ]
            Expect.equal (memoRefusal entryId) (Error "Die Buchung ist in YNAB gelöscht") "vor dem Umschalten"
            withWithoutYnab (fun () ->
                Expect.equal (memoRefusal entryId) (Error "Die Buchung ist gelöscht") "nach dem Umschalten")

        testCase "der Betrag nennt den Spiegel-Fall vor dem Umschalten in YNAB gelöscht, danach gelöscht" <| fun () ->
            let entryId = seedRemoved [ EntryDeletionObservedInYnab ]
            Expect.equal
                (setEntryAmount at None None entryId 5m |> run)
                (Error "In YNAB gelöscht, der Betrag lässt sich nicht ändern")
                "vor dem Umschalten"
            withWithoutYnab (fun () ->
                Expect.equal
                    (setEntryAmount at None None entryId 5m |> run)
                    (Error "Gelöscht, der Betrag lässt sich nicht ändern")
                    "nach dem Umschalten")

        testCase "jede Ursache nennt ihr Wort in der Ablehnung, auch nach dem Umschalten" <| fun () ->
            let expected =
                [ "in YNAB zusammengelegt", [ merged () ], "Die Buchung ist mit einer anderen zusammengelegt"
                  "in BB gelöscht", [ deletedInBb ], "Die Buchung ist gelöscht"
                  "verworfen", [ EntryDiscardedInBb { YnabTransactionId = None } ], "Die Buchung ist verworfen"
                  "Partner gelöscht", [ counterpartRemoved PartnerDeleted ], "Die Buchung ist gelöscht"
                  "Partner verworfen", [ counterpartRemoved PartnerDiscarded ], "Die Buchung ist verworfen"
                  "Übertrag aufgehoben", [ counterpartRemoved TransferCleared ], "Der Übertrag ist aufgehoben" ]
            for label, bodies, sentence in expected do
                let entryId = seedRemoved bodies
                Expect.equal (memoRefusal entryId) (Error sentence) label
                withWithoutYnab (fun () -> Expect.equal (memoRefusal entryId) (Error sentence) $"{label}, nach dem Umschalten")

        testCase "eine als doppelt verworfene Buchung lehnt mit der Wartesperre ab, ihr Wort steht im Grund des Befehls" <| fun () ->
            // ADR 0093 Punkt 6: die Wartesperre ist der erste Zweig jeder Sperre; die Buchung behält die Wartemarke.
            let entryId = seedRemoved discardedAsDuplicate
            Expect.equal (memoRefusal entryId) (Error possibleDuplicateLockedText) "Wartesperre zuerst"
            match discardDuplicateEntry at entryId |> run with
            | Error reason -> Expect.stringContains reason "als doppelt verworfen" "schon verworfen"
            | Ok _ -> failtest "erwartet: Ablehnung, die Buchung ist schon als doppelt verworfen"

        // Der Spiegel-Fall in jedem Befehl, der den Schalter liest (Review ledger-k2p9w): vor dem Umschalten „in YNAB
        // gelöscht“, danach „gelöscht“. Ein festes `false` statt des Schalters an der Aufrufstelle macht den Fall rot.
        testCase "Payee setzen und entfernen nennen den Spiegel-Fall vor dem Umschalten in YNAB gelöscht, danach gelöscht" <| fun () ->
            let entryId = seedRemoved [ EntryDeletionObservedInYnab ]
            let setPayee () = setEntryPayee at None entryId (Some "Markt") |> run |> Result.map ignore
            let removePayee () = setEntryPayee at None entryId None |> run |> Result.map ignore
            let retry () = retryPayeeWriteBack at None entryId |> run |> Result.map ignore
            for label, call in [ "setzen", setPayee; "entfernen", removePayee; "erneut senden", retry ] do
                Expect.equal (call ()) (Error "In YNAB gelöscht, der Payee lässt sich nicht ändern") $"{label} vor dem Umschalten"
                withWithoutYnab (fun () ->
                    Expect.equal (call ()) (Error "Gelöscht, der Payee lässt sich nicht ändern") $"{label} nach dem Umschalten")

        testCase "Kategorie und Übertrag nennen den Spiegel-Fall vor dem Umschalten in YNAB gelöscht, danach gelöscht" <| fun () ->
            let entryId = seedRemoved [ EntryDeletionObservedInYnab ]
            let category () = setEntryCategory at None None entryId None |> run |> Result.map ignore
            let transfer () =
                setEntryTransfer at None ignore entryId (YnabAccountId (Guid.NewGuid())) |> run |> Result.map ignore
            for label, call in [ "Kategorie", category; "Übertrag", transfer ] do
                Expect.equal (call ()) (Error "Die Buchung ist in YNAB gelöscht") $"{label} vor dem Umschalten"
                withWithoutYnab (fun () ->
                    Expect.equal (call ()) (Error "Die Buchung ist gelöscht") $"{label} nach dem Umschalten")

        testCase "der Kategorie-Stapel überspringt den Spiegel-Fall vor dem Umschalten als in YNAB gelöscht, danach als gelöscht" <| fun () ->
            let (EntryId id) = seedRemoved [ EntryDeletionObservedInYnab ]
            let skipped () =
                match setEntryCategoryBatch at None (BatchPicked [ id ]) None |> run with
                | Ok outcome -> outcome.Skipped
                | Error reason -> failtest $"Stapel abgelehnt: {reason}"
            Expect.equal (skipped ()) [ SkipRemoved RemovedInYnab ] "vor dem Umschalten"
            withWithoutYnab (fun () -> Expect.equal (skipped ()) [ SkipRemoved RemovedDeleted ] "nach dem Umschalten")

        testCase "der Split nennt den Spiegel-Fall vor dem Umschalten in YNAB gelöscht, danach gelöscht" <| fun () ->
            let entryId = seedRemoved [ EntryDeletionObservedInYnab ]
            let line amount =
                { Target = ToCategory (YnabCategoryId (Guid.NewGuid()), "Lebensmittel"); Amount = eur amount; Memo = None }
            let split () = setEntrySplits at None entryId [ line -7m; line -5m ] |> run |> Result.map ignore
            Expect.equal (split ()) (Error "Die Buchung ist in YNAB gelöscht") "vor dem Umschalten"
            withWithoutYnab (fun () -> Expect.equal (split ()) (Error "Die Buchung ist gelöscht") "nach dem Umschalten")

        testCase "Erneut senden nennt den Spiegel-Fall vor dem Umschalten in YNAB gelöscht, danach gelöscht" <| fun () ->
            let entryId = seedRemoved [ EntryDeletionObservedInYnab ]
            let pushed = ref 0
            let push : EntryPush = fun _ -> async { pushed.Value <- pushed.Value + 1; return Ok "ynab-neu-k2p9w" }
            let noMirror () = async { return Error "kein Spiegel im Test" }
            let retryPush () =
                retryPushToYnab at Ledger.Persistence.loadEntryOrigin noMirror push ignore entryId |> run |> Result.map ignore
            let retryAmount () = retryAmountWriteBack at None None entryId |> run |> Result.map ignore
            Expect.equal (retryPush ()) (Error "Die Buchung ist in YNAB gelöscht") "Buchung, vor dem Umschalten"
            Expect.equal (retryAmount ()) (Error "In YNAB gelöscht, der Betrag lässt sich nicht ändern") "Betrag, vor dem Umschalten"
            withWithoutYnab (fun () ->
                Expect.equal (retryPush ()) (Error "Die Buchung ist gelöscht") "Buchung, nach dem Umschalten"
                Expect.equal (retryAmount ()) (Error "Gelöscht, der Betrag lässt sich nicht ändern") "Betrag, nach dem Umschalten")
            Expect.equal pushed.Value 0 "kein Push"
    ]

/// Die Abfrage einer Seite eines Kontos samt gelöschter Buchungen.
let private pageQueryOn (account: LedgerAccountId) : LedgerEntryPageQuery =
    let (LedgerAccountId id) = account
    { AccountId = Some id
      Page = 0
      PageSize = 100
      LocallyRemoved = 0
      IncludeDeleted = true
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

[<Tests>]
let apiTests =
    // Geteilt: die In-Memory-DB und die Einstellung „ohne YNAB“ darin. Die DB-Listen laufen nacheinander in dieser
    // Gruppe, parallel zum Rest (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb <| testList "Grund der Löschung: Lese-Endpoints lesen den Schalter (ledger-k2p9w)" [

        // Belegt die Übergabe des Schalters in `Api.fs` (Review ledger-k2p9w, ersetzt den Strukturwächter): ein festes
        // `false` statt `YnabTarget.withoutYnabNow ()` im Endpoint macht den Fall nach dem Umschalten rot.
        // `getReviewQueue` liest nur Buchungen, die zählen (`removed = 0`), und liefert deshalb nie eine weggenommene;
        // der Schalter ändert dort kein Wort und ist hier nicht belegbar.
        testCase "Konto, Seite und Einzelbuchung nennen den Spiegel-Fall vor dem Umschalten in YNAB gelöscht, danach gelöscht" <| fun () ->
            let account = freshAccount ()
            let entryId = newEntryId ()
            let (EntryId id) = entryId
            let (LedgerAccountId accountId) = account
            [ cash account; EntryDeletionObservedInYnab ] |> List.map (ev entryId) |> appendAndApply |> run
            let api = Server.Api.ledgerApi
            let removals () =
                let forAccount = api.getLedgerEntriesForAccount accountId |> run |> List.filter (fun e -> e.Id = id)
                let page = (api.getLedgerEntriesPage (pageQueryOn account) |> run).Entries |> List.filter (fun e -> e.Id = id)
                let single = api.getLedgerEntry id |> run |> Option.toList
                [ "Konto", forAccount |> List.map (fun e -> e.Removal)
                  "Seite", page |> List.map (fun e -> e.Removal)
                  "Einzelbuchung", single |> List.map (fun e -> e.Removal) ]
            for label, shown in removals () do
                Expect.equal shown [ Some RemovedInYnab ] $"{label} vor dem Umschalten"
            withWithoutYnab (fun () ->
                for label, shown in removals () do
                    Expect.equal shown [ Some RemovedDeleted ] $"{label} nach dem Umschalten")
    ]

[<Tests>]
let historyTests =
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb <| testList "Grund der Löschung: Historie markiert das Wegnehmen (ledger-k2p9w)" [

        // Bug (ledger-k2p9w): die Detailleiste fand den Zeitpunkt nur über die Zeile „In YNAB gelöscht“. Der Server
        // markiert jetzt das Ereignis, nach dem die Buchung nicht mehr zählt; ohne diese Markierung steht die Leiste
        // für jede Ursache ohne Zeit da.
        testCase "je Ursache trägt genau das Ereignis Removes, das die Buchung wegnimmt" <| fun () ->
            for label, bodies, _ in causes () do
                let entryId = seedRemoved bodies
                // Sequenz 1 ist die Entstehung, das letzte Ereignis der Ursache nimmt die Buchung weg.
                Expect.equal (removingSequences entryId) [ 1 + List.length bodies ] label

        testCase "eine lebende Buchung hat keinen markierten Eintrag" <| fun () ->
            Expect.isEmpty (removingSequences (seedRemoved [])) "lebt"

        testCase "eine spätere Lösch-Beobachtung des Spiegels nach Löschen oder Verwerfen in BB ist nicht markiert" <| fun () ->
            Expect.equal (removingSequences (seedRemoved [ deletedInBb; EntryDeletionObservedInYnab ])) [ 2 ] "in BB gelöscht"
            Expect.equal
                (removingSequences (seedRemoved [ EntryDiscardedInBb { YnabTransactionId = None }; EntryDeletionObservedInYnab ]))
                [ 2 ]
                "verworfen"

        testCase "nach Wiederherstellen und neuem Löschen ist auch das neuere Ereignis markiert" <| fun () ->
            let restored = EntryRestoredInBb { OldYnabTransactionId = None; NewYnabTransactionId = None; NewImportId = None }
            let entryId = seedRemoved [ deletedInBb; restored; deletedInBb ]
            Expect.equal (removingSequences entryId) [ 2; 4 ] "beide Löschungen, die Leiste nimmt die jüngste"
    ]

[<Tests>]
let migrationTests =
    testList "Grund der Löschung: Migration (ledger-k2p9w)" [
        testCase "eine Datenbank im alten Schema bekommt je Buchung den Grund, den das Replay ergibt" <| fun () ->
            use conn = new SqliteConnection("Data Source=:memory:")
            conn.Open()
            createLedgerSchemaOn conn
            let account = LedgerAccountId (Guid.NewGuid())
            let seeded =
                [ for label, bodies, removal in ("lebt", [], DeletedInBb) :: causes () do
                      let entryId = newEntryId ()
                      appendAndApplyOn conn (cash account :: bodies |> List.map (ev entryId))
                      yield label, entryId, (if List.isEmpty bodies then None else Some removal) ]
            // Das alte Schema: die Spalte heißt `deleted_in_ynab`, den Grund gibt es nicht.
            exec conn "ALTER TABLE ledger_entries DROP COLUMN removal_reason"
            exec conn "ALTER TABLE ledger_entries RENAME COLUMN removed TO deleted_in_ynab"

            migrateLedgerEntryColumns conn

            let stored =
                conn.Query<StoredRemoval>("SELECT id, removed, removal_reason FROM ledger_entries")
                |> Seq.map (fun r -> r.id, r)
                |> Map.ofSeq
            let replayed =
                loadAllEventsOn conn null
                |> List.groupBy (fun r -> r.Event.EntryId)
                |> List.map (fun (_, recorded) -> recorded |> List.sortBy (fun r -> r.Sequence) |> List.map (fun r -> r.Event) |> replay |> Option.get)
            Expect.equal replayed.Length seeded.Length "jede Buchung im Replay"
            for entry in replayed do
                let (EntryId id) = entry.Id
                let row = stored[id.ToString()]
                Expect.equal (Option.ofObj row.removal_reason) (entry.Removal |> Option.map removalToText) $"{id}: Grund wie im Replay"
                Expect.equal row.removed (if entry.Removal.IsSome then 1L else 0L) $"{id}: zählt wie im Replay"
            for label, EntryId id, expected in seeded do
                Expect.equal
                    (Option.ofObj stored[id.ToString()].removal_reason |> Option.map removalFromText)
                    expected
                    label
            // Ein zweiter Start ändert nichts mehr: die Spalten sind da.
            migrateLedgerEntryColumns conn
            Expect.equal (conn.ExecuteScalar<int64>("SELECT COUNT(*) FROM ledger_entries WHERE removal_reason IS NOT NULL")) 8L "acht Gründe"

        // Bug (Review ledger-k2p9w): der Backfill lief nur, wenn ADD COLUMN gerade griff. ADD COLUMN schreibt sofort
        // fest; brach der Backfill beim ersten Start ab, sah der nächste Start die Spalte und holte ihn nie nach. Jede
        // weggenommene Buchung behielt NULL und zählte im Befehlsweg wieder.
        testCase "nach einem abgebrochenen ersten Start holt der nächste Start den Grund aus dem Log nach" <| fun () ->
            use conn = new SqliteConnection("Data Source=:memory:")
            conn.Open()
            createLedgerSchemaOn conn
            let account = LedgerAccountId (Guid.NewGuid())
            let seeded =
                [ for label, bodies, removal in causes () do
                      let entryId = newEntryId ()
                      appendAndApplyOn conn (cash account :: bodies |> List.map (ev entryId))
                      yield label, entryId, removal ]
            // Stand nach dem Abbruch: `removed` und `removal_reason` sind da, der Grund fehlt.
            exec conn "UPDATE ledger_entries SET removal_reason = NULL"

            migrateLedgerEntryColumns conn

            for label, EntryId id, expected in seeded do
                let reason =
                    conn.ExecuteScalar<string>("SELECT removal_reason FROM ledger_entries WHERE id = @id", {| id = id.ToString() |})
                Expect.equal (Option.ofObj reason |> Option.map removalFromText) (Some expected) label

        testCase "ergibt das Log für eine weggenommene Buchung keinen Grund, bricht der Start mit ihrer Id ab" <| fun () ->
            use conn = new SqliteConnection("Data Source=:memory:")
            conn.Open()
            createLedgerSchemaOn conn
            let (EntryId id) as entryId = newEntryId ()
            // Das Log kennt nur die Entstehung, die Zustandszeile sagt „zählt nicht mehr“ ohne Grund.
            appendAndApplyOn conn [ ev entryId (cash (LedgerAccountId (Guid.NewGuid()))) ]
            exec conn $"UPDATE ledger_entries SET removed = 1, removal_reason = NULL WHERE id = '{id}'"

            let message =
                try
                    migrateLedgerEntryColumns conn
                    None
                with ex -> Some ex.Message
            Expect.isSome message "der Start bricht ab"
            Expect.stringContains message.Value (id.ToString()) "die Meldung nennt die Buchung"
            Expect.isNull
                (conn.ExecuteScalar<string>("SELECT removal_reason FROM ledger_entries WHERE id = @id", {| id = id.ToString() |}))
                "kein erfundener Grund"
    ]
