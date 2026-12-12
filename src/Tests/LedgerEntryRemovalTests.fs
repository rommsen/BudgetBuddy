module LedgerEntryRemovalTests

// Der Grund, warum eine Buchung nicht mehr zählt (ledger-k2p9w):
//
//  * reine Domäne: `apply` setzt den Grund je Ereignis und nimmt ihn bei den drei Rücknahmen zurück, eine spätere
//    Lösch-Beobachtung des Spiegels ändert ihn nicht; `isDiscardedAsDuplicate` liest den Grund; `removalShown` nennt
//    ihn mit dem Schalter „ohne YNAB“;
//  * Lesesicht: `ReadModel.toEntryView` vor und nach dem Umschalten;
//  * Ablehnungen der Befehle gegen In-Memory-SQLite: das Wort der Ursache, der Spiegel-Fall mit beiden Schalterständen;
//  * Migration: eine Datenbank im alten Schema (`deleted_in_ynab`, ohne Grund) bekommt den Grund aus dem Log, gleich
//    dem Replay.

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
            Expect.equal (discardDuplicateEntry at entryId |> run) (Error duplicateAlreadyDiscardedText) "schon verworfen"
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
    ]
