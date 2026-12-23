module LedgerQuestionTests

// Rückfrage an einen Nutzer (ledger-p2hd0):
//
//  * Ereignisse: Codec, Namen, Schema-Version;
//  * Befehle, einzeln und für eine Auswahl, gegen In-Memory-SQLite;
//  * Abfragen: Filter `QuestionFor`, Zähler je Nutzer, Sicht und Historie.
// Die Deutung alter Lena-Flags und die Umstellung beim Start prüft `LedgerQuestionMigrationTests`.

open System
open Expecto
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Persistence
open Ledger.CommandHandlers
open Ledger.QueryHandlers
open Server.Users
open DecisionCommandTests

let private run work = Async.RunSynchronously work
let private at (hour: int) = DateTime(2026, 12, 20, hour, 0, 0, DateTimeKind.Utc)
let private roman = romanAt (at 9)
let private lena = lenaAt (at 10)
let private max' : Decision = { At = at 11; User = maxUser.Id }

let private stateOf (id: EntryId) : Entry = loadEntry id |> run |> Option.get
let private questionOf (id: EntryId) = (stateOf id).OpenQuestion
let private typesOf (id: EntryId) : string list = loadEventsForEntry id |> run |> List.map (fun r -> r.EventType) |> List.tail

let private ask (by: Decision) (asked: User) (id: EntryId) : QuestionOutcome =
    askUser by knownUsers Guid.NewGuid id asked.Id |> run |> okOrFail

let private expectError (expected: string) (result: Result<'T, string>) =
    match result with
    | Error message -> Expect.equal message expected "Grund"
    | Ok value -> failtest $"Ablehnung erwartet: {value}"

/// Jede Liste läuft auf der gemeinsamen In-Memory-DB in der Gruppe `TestGroups.InMemoryDb`, das Schema je Fall.
let private onDb (body: unit -> unit) () =
    global.Persistence.initializeDatabase ()
    initializeLedgerSchema ()
    Server.UserStore.initializeUsersSchema ()
    body ()

[<Tests>]
let eventTests =
    testList "Rückfrage: Ereignisse" [

        testCase "Rundreise des Codecs, Name und Schema-Version 1 für alle vier Ereignisse" <| fun () ->
            let id = Guid.NewGuid()
            for name, body in
                [ "EntryQuestionAsked", EntryQuestionAsked { QuestionId = id; AskedUserId = lenaUserId }
                  "EntryQuestionWithdrawn", EntryQuestionWithdrawn id
                  "EntryQuestionResolved", EntryQuestionResolved id
                  "EntryQuestionReopened",
                  EntryQuestionReopened { QuestionId = id; AskedUserId = lenaUserId; AskedByUserId = romanUserId; AskedAt = (at 9).AddTicks 1234567L } ] do
                Expect.equal (eventTypeName body, schemaVersion body) (name, 1) "Name und Version"
                Expect.equal (decodePayload (fun _ -> None) name 1 (encodePayload body)) (Ok body) name

        testCase "die Payload nennt nur Ids, keinen Namen" <| fun () ->
            let payload = encodePayload (EntryQuestionReopened { QuestionId = Guid.Empty; AskedUserId = lenaUserId; AskedByUserId = romanUserId; AskedAt = at 9 })
            Expect.equal
                payload
                $"{{\"questionId\":\"{Guid.Empty}\",\"askedUserId\":\"{userIdText lenaUserId}\",\"askedByUserId\":\"{userIdText romanUserId}\",\"askedAt\":\"2026-12-20T09:00:00.0000000Z\"}}"
                "gespeicherte Form"

        testCase "ein Ereignis, das nicht zur offenen Frage passt, ist ein kaputtes Log" <| fun () ->
            let entryId = newEntryId ()
            let on actor body : LedgerEvent = { EntryId = entryId; OccurredAt = at 9; Actor = actor; Body = body }
            let booked =
                CashExpenseAdded {
                    AccountId = newLedgerAccountId (); Date = day; Amount = eur -5m; Payee = None; Memo = None; Category = None
                    Cleared = Uncleared; Approved = false; ImportId = None }
            for body in [ EntryQuestionResolved (Guid.NewGuid()); EntryQuestionWithdrawn (Guid.NewGuid()) ] do
                Expect.throwsT<InvalidOperationException> (fun () -> replay [ on romanInBb booked; on romanInBb body ] |> ignore) "keine offene Frage"
            Expect.throwsT<InvalidOperationException>
                (fun () -> replay [ on romanInBb booked; on ComdirectImport (EntryQuestionAsked { QuestionId = Guid.NewGuid(); AskedUserId = lenaUserId }) ] |> ignore)
                "ohne Nutzer als Fragenden"
    ]

[<Tests>]
let commandTests =
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Rückfrage: Befehle" [

        testCase "Fragen hält Fragenden, Gefragten und Zeitpunkt fest, die Antwort nennt die Namen und den Weg zurück" <| onDb (fun () ->
            let id = cash ()
            let outcome = ask roman lenaUser id
            let question = (questionOf id).Value
            Expect.equal (question.AskedByUserId, question.AskedUserId, question.AskedAt) (romanUserId, lenaUserId, at 9) "Zustand"
            Expect.equal
                (outcome.Question |> Option.map (fun q -> q.QuestionId, q.AskedByUserName, q.AskedUserName, q.AskedAt))
                (Some (question.QuestionId, "Roman", "Lena", at 9))
                "Sicht"
            Expect.equal
                outcome.Undo
                (Some { EntryId = guidOf id; ExpectedQuestionId = Some question.QuestionId; PreviousQuestionId = None })
                "Weg zurück")

        testCase "einen anderen fragen ersetzt die Frage in einem Ereignis, denselben noch einmal zu fragen schreibt nichts" <| onDb (fun () ->
            let id = cash ()
            let first = ask roman lenaUser id
            let again = ask max' lenaUser id
            Expect.equal (again.Undo, again.Question) (None, first.Question) "dieselbe Frage, auch von einem anderen Fragenden"
            let replaced = ask roman maxUser id
            Expect.equal (typesOf id) [ "EntryQuestionAsked"; "EntryQuestionAsked" ] "je Frage ein Ereignis"
            Expect.equal ((questionOf id).Value.AskedUserId, (questionOf id).Value.QuestionId) (maxUser.Id, replaced.Question.Value.QuestionId) "nur eine offen"
            Expect.notEqual replaced.Question.Value.QuestionId first.Question.Value.QuestionId "eine neue Frage")

        testCase "sich selbst und einen unbekannten Nutzer fragen wird abgelehnt, ohne Ereignis" <| onDb (fun () ->
            let id = cash ()
            askUser roman knownUsers Guid.NewGuid id romanUserId |> run |> expectError questionToSelfText
            askUser roman knownUsers Guid.NewGuid id (UserId (Guid.NewGuid())) |> run |> expectError questionUserUnknownText
            askUserBatch roman knownUsers Guid.NewGuid (BatchPicked [ guidOf id ]) romanUserId |> run |> expectError questionToSelfText
            Expect.isEmpty (typesOf id) "kein Ereignis")

        testCase "der Gefragte erledigt, jeder andere nimmt zurück, umgekehrt wird abgelehnt" <| onDb (fun () ->
            let id = cash ()
            let question = (ask roman lenaUser id).Question.Value.QuestionId
            resolveQuestion roman knownUsers id question |> run |> expectError questionResolveOnlyAskedText
            withdrawQuestion lena knownUsers id question |> run |> expectError questionWithdrawByAskedText
            Expect.isSome (questionOf id) "bleibt offen"
            let resolved = resolveQuestion lena knownUsers id question |> run |> okOrFail
            Expect.equal (resolved.Question, questionOf id) (None, None) "erledigt"
            let second = (ask roman lenaUser id).Question.Value.QuestionId
            // Auch wer nicht gefragt hat, kann zurücknehmen.
            withdrawQuestion max' knownUsers id second |> run |> okOrFail |> ignore
            Expect.isNone (questionOf id) "zurückgenommen"
            Expect.equal
                (typesOf id)
                [ "EntryQuestionAsked"; "EntryQuestionResolved"; "EntryQuestionAsked"; "EntryQuestionWithdrawn" ]
                "je Befehl ein Ereignis")

        testCase "hat inzwischen jemand umgefragt, lehnen Erledigt, Zurücknehmen und Rückgängig ab und die neue Frage bleibt" <| onDb (fun () ->
            let id = cash ()
            let first = ask roman lenaUser id
            let old = first.Question.Value.QuestionId
            let current = (ask lena maxUser id).Question.Value.QuestionId
            resolveQuestion max' knownUsers id old |> run |> expectError questionChangedText
            withdrawQuestion roman knownUsers id old |> run |> expectError questionChangedText
            undoQuestion roman knownUsers first.Undo.Value |> run |> expectError questionChangedText
            Expect.equal ((questionOf id).Value.QuestionId, List.length (typesOf id)) (current, 2) "unverändert")

        testCase "Rückgängig nach dem Ersetzen wird abgelehnt, wenn die neue Frage inzwischen erledigt ist" <| onDb (fun () ->
            let id = cash ()
            ask roman lenaUser id |> ignore
            let second = ask roman maxUser id
            resolveQuestion max' knownUsers id second.Question.Value.QuestionId |> run |> okOrFail |> ignore
            let before = typesOf id
            undoQuestion roman knownUsers second.Undo.Value |> run |> expectError questionChangedText
            Expect.equal (questionOf id, typesOf id) (None, before) "Lena ist nicht wieder gefragt")

        testCase "ist die Frage schon zu, ändern Erledigt und Zurücknehmen nichts" <| onDb (fun () ->
            let id, question = questioned lenaUser
            resolveQuestion lena knownUsers id question |> run |> okOrFail |> ignore
            for command in [ resolveQuestion lena; withdrawQuestion roman ] do
                let outcome = command knownUsers id question |> run |> okOrFail
                Expect.equal (outcome.Undo, outcome.Question) (None, None) "ohne Ereignis"
            Expect.equal (typesOf id) [ "EntryQuestionAsked"; "EntryQuestionResolved" ] "kein weiteres")

        testCase "Rückgängig nach Erledigt und nach Zurücknehmen öffnet dieselbe Frage mit gleichem Fragenden, Zeitpunkt und Id" <| onDb (fun () ->
            for close, undoer in [ resolveQuestion lena, lena; withdrawQuestion roman, roman ] do
                let id = cash ()
                let asked = (ask roman lenaUser id, questionOf id) |> snd |> Option.get
                let closed = close knownUsers id asked.QuestionId |> run |> okOrFail
                let undone = undoQuestion undoer knownUsers closed.Undo.Value |> run |> okOrFail
                Expect.equal (questionOf id) (Some asked) "dieselbe Frage"
                Expect.equal (undone.Question |> Option.map (fun q -> q.AskedByUserName)) (Some "Roman") "Roman bleibt der Fragende"
                Expect.equal (typesOf id |> List.last) "EntryQuestionReopened" "Ereignis"
                // Ein zweites Rückgängig (verlorene Antwort) findet die Frage schon vor.
                Expect.isNone (undoQuestion undoer knownUsers closed.Undo.Value |> run |> okOrFail).Undo "schon zurück"
                Expect.equal (List.length (typesOf id)) 3 "kein viertes Ereignis")

        testCase "Rückgängig nach Fragen nimmt die Frage zurück, nach dem Ersetzen gilt die ersetzte wieder" <| onDb (fun () ->
            let id = cash ()
            let first = ask roman lenaUser id
            let original = questionOf id
            let second = ask roman maxUser id
            undoQuestion roman knownUsers second.Undo.Value |> run |> okOrFail |> ignore
            Expect.equal (questionOf id) original "Lena ist wieder gefragt"
            undoQuestion roman knownUsers first.Undo.Value |> run |> okOrFail |> ignore
            Expect.isNone (questionOf id) "keine Frage mehr"
            Expect.equal
                (typesOf id)
                [ "EntryQuestionAsked"; "EntryQuestionAsked"; "EntryQuestionReopened"; "EntryQuestionWithdrawn" ]
                "Ereignisse")

        testCase "Rückgängig mit einer Frage, die nie an der Buchung stand, wird abgelehnt" <| onDb (fun () ->
            let id = cash ()
            undoQuestion roman knownUsers { EntryId = guidOf id; ExpectedQuestionId = None; PreviousQuestionId = Some (Guid.NewGuid()) }
            |> run
            |> expectError questionNotInLogText)

        testCase "eine Frage aus einem alten Lena-Flag lässt sich erledigen und mit ihrem letzten Datum zurückholen" <| onDb (fun () ->
            let id = cash ()
            // Gefragt, zurückgenommen, wieder gefragt: Fragen aus Flags tragen alle die Id der Buchung.
            let flag hour (oldName: string option) (newName: string option) : LedgerEvent =
                let color = Option.map (fun _ -> "purple")
                { EntryId = id; OccurredAt = at hour; Actor = romanInBb
                  Body =
                    EntryFlagChangedInBb
                        { OldFlagColor = color oldName; OldFlagName = oldName; NewFlagColor = color newName; NewFlagName = newName } }
            appendAndApply [ flag 5 None (Some "Lena"); flag 6 (Some "Lena") None; flag 7 None (Some "Lena") ] |> run
            let asked = (questionOf id).Value
            let closed = resolveQuestion lena knownUsers id asked.QuestionId |> run |> okOrFail
            undoQuestion lena knownUsers closed.Undo.Value |> run |> okOrFail |> ignore
            Expect.equal (questionOf id) (Some asked) "dieselbe Frage"
            Expect.equal asked.AskedAt (at 7) "Datum des Flags")

        testCase "Fragen, Erledigen und Zurücknehmen lassen Prüfvermerk, Kategorie, Memo und fremde Flags unberührt" <| onDb (fun () ->
            let id = cash ()
            appendAndApply
                [ { EntryId = id; OccurredAt = at 7; Actor = romanInBb
                    Body = EntryFlagChangedInBb { OldFlagColor = None; OldFlagName = None; NewFlagColor = Some "orange"; NewFlagName = None } } ]
            |> run
            let before = stateOf id
            let expectUntouched step = Expect.equal { stateOf id with OpenQuestion = None } before step
            let first = ask roman lenaUser id
            expectUntouched "gefragt"
            resolveQuestion lena knownUsers id first.Question.Value.QuestionId |> run |> okOrFail |> ignore
            expectUntouched "erledigt"
            let second = ask roman lenaUser id
            withdrawQuestion roman knownUsers id second.Question.Value.QuestionId |> run |> okOrFail |> ignore
            expectUntouched "zurückgenommen"
            Expect.equal before.FlagColor (Some "orange") "Markiert bleibt")

        testCase "eine gelöschte, verworfene oder unbekannte Buchung lehnt jeden Befehl ab, die offene Frage bleibt gespeichert" <| onDb (fun () ->
            for remove in [ deleteEntry roman; discardCapturedBooking roman loadEntryOrigin ] do
                let id, question = questioned lenaUser
                remove id |> run |> okOrFail |> ignore
                let refused = removedRefusalText (removalShown (stateOf id).Removal.Value)
                askUser roman knownUsers Guid.NewGuid id maxUser.Id |> run |> expectError refused
                resolveQuestion lena knownUsers id question |> run |> expectError refused
                withdrawQuestion roman knownUsers id question |> run |> expectError refused
                Expect.isSome (questionOf id) "bleibt im Zustand"
            askUser roman knownUsers Guid.NewGuid (newEntryId ()) lenaUserId |> run |> expectError "Buchung nicht gefunden")

        testCase "bei einem Übertrag hängt die Frage nur an der gefragten Seite" <| onDb (fun () ->
            let id = pair ()
            ask roman lenaUser id |> ignore
            let other = (stateOf id).TransferEntryId.Value
            Expect.isSome (questionOf id) "gefragte Seite"
            Expect.isNone (questionOf other) "andere Seite")

        testCase "Fragen während die Schreib-Sperre gehalten ist schreibt erst nach der Freigabe" <| onDb (fun () ->
            let id = cash ()
            LedgerWriteGuardProbe.commandWaitsForWriteGuard
                (fun () -> Expect.isEmpty (typesOf id) "noch kein Ereignis während der Sperre")
                (askUser roman knownUsers Guid.NewGuid id lenaUserId)
            |> okOrFail
            |> ignore
            Expect.equal (typesOf id) [ "EntryQuestionAsked" ] "nach der Freigabe")

        testCase "Replay ergibt nach allen Befehlen den Zustand" <| onDb (fun () ->
            let id, question = questioned lenaUser
            let closed = resolveQuestion lena knownUsers id question |> run |> okOrFail
            undoQuestion lena knownUsers closed.Undo.Value |> run |> okOrFail |> ignore
            ask lena maxUser id |> ignore
            let events = loadEventsForEntry id |> run |> List.map (fun r -> r.Event)
            Expect.equal (replay events) (Some (stateOf id)) "Replay = Zustand")
    ]

[<Tests>]
let batchTests =
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Rückfrage: Befehle für eine Auswahl" [

        testCase "Fragen schreibt je geänderter Buchung ein Ereignis, eine schon gefragte bleibt, eine Frage an andere wird ersetzt" <| onDb (fun () ->
            let plain, asked, other = cash (), fst (questioned lenaUser), fst (questioned maxUser)
            let deleted = cash ()
            deleteEntry roman deleted |> run |> okOrFail |> ignore
            let picked = BatchPicked [ guidOf plain; guidOf asked; guidOf other; guidOf deleted; Guid.NewGuid(); guidOf plain ]
            let outcome = askUserBatch roman knownUsers Guid.NewGuid picked lenaUserId |> run |> okOrFail
            Expect.equal (outcome.Changed |> List.map (fun c -> c.Undo.EntryId)) [ guidOf plain; guidOf other ] "geändert"
            Expect.equal (outcome.UnchangedCount, outcome.FailedCount, outcome.HeldCount) (1, 2, 0) "schon gefragt, gelöscht und unbekannt"
            for id in [ plain; asked; other ] do
                Expect.equal (questionOf id |> Option.map (fun q -> q.AskedUserId)) (Some lenaUserId) "Lena ist gefragt"
            Expect.equal (typesOf plain, List.length (typesOf other)) ([ "EntryQuestionAsked" ], 2) "je Buchung ein Ereignis"
            let ids = outcome.Changed |> List.map (fun c -> c.Question.Value.QuestionId)
            Expect.equal (List.distinct ids) ids "je Buchung eine eigene Frage")

        testCase "Zurücknehmen schließt die Fragen an andere, die an den Nutzer selbst bleibt offen" <| onDb (fun () ->
            let toLena, toMax, plain = fst (questioned lenaUser), fst (questioned maxUser), cash ()
            let outcome = withdrawQuestionBatch lena knownUsers (BatchPicked (List.map guidOf [ toLena; toMax; plain ])) |> run |> okOrFail
            Expect.equal (outcome.Changed |> List.map (fun c -> c.Undo.EntryId)) [ guidOf toMax ] "geändert"
            Expect.equal (outcome.UnchangedCount, outcome.FailedCount) (2, 0) "die eigene und die ohne Frage"
            Expect.isSome (questionOf toLena) "an Lena bleibt"
            Expect.isNone (questionOf toMax) "an Max ist zu")

        testCase "ein gemeinsames Rückgängig stellt jede Buchung wieder her, eine inzwischen umgefragte bleibt" <| onDb (fun () ->
            let plain, asked, moved = cash (), fst (questioned maxUser), cash ()
            let before = questionOf asked
            let outcome =
                askUserBatch roman knownUsers Guid.NewGuid (BatchPicked (List.map guidOf [ plain; asked; moved ])) lenaUserId
                |> run
                |> okOrFail
            ask lena maxUser moved |> ignore
            let undone = undoQuestionBatch roman knownUsers (outcome.Changed |> List.map (fun c -> c.Undo)) |> run |> okOrFail
            Expect.equal (List.length undone.Changed, undone.UnchangedCount, undone.FailedCount) (2, 0, 1) "zwei zurück, eine umgefragt"
            Expect.isNone (questionOf plain) "ohne Frage"
            Expect.equal (questionOf asked) before "die Frage an Max mit ihrer Id"
            Expect.equal (questionOf moved |> Option.map (fun q -> q.AskedUserId)) (Some maxUser.Id) "die neue Frage bleibt")

        testCase "alle bis auf Ausnahmen: die Auswahl löst der Server über alle Seiten auf" <| onDb (fun () ->
            let (LedgerAccountId accountId) as giro = account "Giro"
            let first, second, excluded = cashIn giro -1m, cashIn giro -2m, cashIn giro -3m
            let query : LedgerEntryPageQuery =
                { AccountId = Some accountId; Scope = EveryAccount; Page = 3; PageSize = 1; LocallyRemoved = 4; IncludeDeleted = false
                  OnlyNeedsReview = false; QuestionFor = None; WithoutCategory = false; CategoryIds = []; DateFrom = None; DateTo = None
                  Search = None; AmountMin = None; AmountMax = None; AmountDirection = AllDirections; Sort = LedgerSort.defaultSort }
            let outcome =
                askUserBatch roman knownUsers Guid.NewGuid (BatchAllExcept (query, [ guidOf excluded ])) lenaUserId |> run |> okOrFail
            Expect.equal
                (outcome.Changed |> List.map (fun c -> c.Undo.EntryId) |> Set.ofList)
                (Set.ofList [ guidOf first; guidOf second ])
                "alle Seiten ohne Ausnahme"
            Expect.isNone (questionOf excluded) "Ausnahme unberührt")

        // Ohne Sperre sähe ein anderer Befehl zwischen Lesen und Schreiben des Stapels den alten Stand (ledger-kfd5m).
        testCase "Fragen für eine Auswahl während die Schreib-Sperre gehalten ist schreibt erst nach der Freigabe" <| onDb (fun () ->
            let first, second = cash (), cash ()
            LedgerWriteGuardProbe.commandWaitsForWriteGuard
                (fun () -> Expect.isEmpty (typesOf first @ typesOf second) "noch kein Ereignis während der Sperre")
                (askUserBatch roman knownUsers Guid.NewGuid (BatchPicked [ guidOf first; guidOf second ]) lenaUserId)
            |> okOrFail
            |> ignore
            Expect.equal (typesOf first @ typesOf second) [ "EntryQuestionAsked"; "EntryQuestionAsked" ] "nach der Freigabe")
    ]

// ============================================
// Abfragen
// ============================================

let private pageQueryOn (LedgerAccountId id) : LedgerEntryPageQuery =
    { AccountId = Some id; Scope = EveryAccount; Page = 0; PageSize = 100; LocallyRemoved = 0; IncludeDeleted = false
      OnlyNeedsReview = false; QuestionFor = None; WithoutCategory = false; CategoryIds = []; DateFrom = None; DateTo = None
      Search = None; AmountMin = None; AmountMax = None; AmountDirection = AllDirections; Sort = LedgerSort.defaultSort }

let private raw (UserId id) = id
let private pageOf (query: LedgerEntryPageQuery) = getLedgerEntriesPage query |> run
let private idsOf (page: LedgerEntryPage) = page.Entries |> List.map (fun e -> EntryId e.Id) |> Set.ofList

/// Eine wartende Buchung mit offener Frage. Kein Befehl führt dorthin, der Lesepfad blendet sie trotzdem aus.
let private heldWithQuestion (accountId: LedgerAccountId) : EntryId =
    let id = cashIn accountId -7m
    ask roman lenaUser id |> ignore
    appendAndApply
        [ { EntryId = id; OccurredAt = at 12; Actor = ComdirectImport
            Body =
              EntryHeldAsPossibleDuplicate {
                  Reason = "gleich"; MatchYnabTransactionId = "treffer"; MatchEntryId = None
                  Match = { Date = day; Amount = eur -7m; Payee = None; CategoryName = None } } } ]
    |> run
    id

[<Tests>]
let queryTests =
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Rückfrage: Filter, Zähler, Sicht und Historie" [

        testCase "der Filter liefert nur Fragen an diesen Nutzer, der Zähler zählt je Nutzer im Konto, unabhängig vom Filter" <| onDb (fun () ->
            let giro = account "Giro"
            let toLena, toLena2, toMax = cashIn giro -1m, cashIn giro -2m, cashIn giro -3m
            cashIn giro -4m |> ignore
            ask roman lenaUser toLena |> ignore
            ask roman lenaUser toLena2 |> ignore
            ask roman maxUser toMax |> ignore
            ask roman lenaUser (cash ()) |> ignore
            setReviewMark roman toLena2 Reviewed |> run |> okOrFail |> ignore

            let everything = pageOf (pageQueryOn giro)
            let onlyLena = pageOf { pageQueryOn giro with QuestionFor = Some (raw lenaUserId) }
            Expect.equal (idsOf onlyLena, onlyLena.TotalCount) (Set.ofList [ toLena; toLena2 ], 2) "An Lena"
            Expect.equal (idsOf (pageOf { pageQueryOn giro with QuestionFor = Some (raw maxUser.Id) })) (Set.singleton toMax) "An Max"
            Expect.equal (idsOf (pageOf { pageQueryOn giro with QuestionFor = Some (raw romanUserId) })) Set.empty "An Roman"
            Expect.equal
                (idsOf (pageOf { pageQueryOn giro with QuestionFor = Some (raw lenaUserId); OnlyNeedsReview = true }))
                (Set.singleton toLena)
                "und Zu prüfen"
            for page in [ everything; onlyLena ] do
                Expect.equal page.QuestionCounts (countsOf [ lenaUserId, 2; maxUser.Id, 1 ]) "Zahl je Nutzer")

        testCase "die Schlange der offenen Fragen steht nach dem Zeitpunkt der Frage, ohne gelöschte, zurückgehaltene und erledigte" <| onDb (fun () ->
            let giro = account "Giro"
            // Beträge und Reihenfolge der Buchungen laufen der Reihenfolge der Fragen entgegen.
            let young, old, middle, deleted, resolved = cashIn giro -1m, cashIn giro -2m, cashIn giro -3m, cashIn giro -4m, cashIn giro -5m
            let held = heldWithQuestion giro
            let askAt (hour: int) (id: EntryId) = ask (romanAt (at hour)) lenaUser id |> ignore
            askAt 15 young
            askAt 8 old
            ask max' romanUser middle |> ignore
            askAt 7 deleted
            askAt 7 resolved
            deleteEntry roman deleted |> run |> okOrFail |> ignore
            resolveQuestion lena knownUsers resolved (questionOf resolved).Value.QuestionId |> run |> okOrFail |> ignore
            let mine = [ young; old; middle; deleted; resolved; held ]
            // Prüfvermerk, Kategorie und Memo lassen die Frage offen.
            setReviewMark lena old Reviewed |> run |> okOrFail |> ignore
            setEntryCategory lena old None |> run |> okOrFail |> ignore
            setEntryMemo lena old "Geburtstagsgeschenk" |> run |> okOrFail |> ignore
            let queue = getOpenQuestionEntries () |> run |> List.map (fun e -> EntryId e.Id) |> List.filter (fun id -> List.contains id mine)
            Expect.equal queue [ old; middle; young ] "älteste Frage zuerst, an alle Nutzer")

        testCase "gelöschte und zurückgehaltene Buchungen fehlen in Liste, Zähler und Marke, auch mit „Gelöschte zeigen“" <| onDb (fun () ->
            let giro = account "Giro"
            let shown, deleted, held = cashIn giro -1m, cashIn giro -2m, heldWithQuestion giro
            for id in [ shown; deleted ] do ask roman lenaUser id |> ignore
            deleteEntry roman deleted |> run |> okOrFail |> ignore
            for includeDeleted in [ false; true ] do
                let query = { pageQueryOn giro with IncludeDeleted = includeDeleted }
                let page = pageOf { query with QuestionFor = Some (raw lenaUserId) }
                Expect.equal (idsOf page, page.TotalCount) (Set.singleton shown, 1) "Liste"
                Expect.equal page.QuestionCounts (countsOf [ lenaUserId, 1 ]) "Zähler"
                let marked = (pageOf query).Entries |> List.filter (fun e -> e.OpenQuestion.IsSome) |> List.map (fun e -> EntryId e.Id)
                Expect.equal marked [ shown ] "Marke"
            Expect.isSome (questionOf deleted) "gelöscht: im Zustand"
            Expect.isSome (questionOf held) "zurückgehalten: im Zustand")

        testCase "die Payee-Vorschläge gehen durch denselben Filter" <| onDb (fun () ->
            let (LedgerAccountId rawAccount) as giro = account "Giro"
            ask roman lenaUser (cashIn giro -1m) |> ignore
            cashIn giro -2m |> ignore
            let suggestions =
                getLedgerPayeeSuggestions
                    { AccountId = Some rawAccount; Scope = EveryAccount; IncludeDeleted = false; OnlyNeedsReview = false
                      QuestionFor = Some (raw lenaUserId); WithoutCategory = false; CategoryIds = []; DateFrom = None; DateTo = None
                      Search = None; AmountMin = None; AmountMax = None; AmountDirection = AllDirections }
                |> run
            Expect.equal (suggestions |> List.map (fun s -> s.Count)) [ 1 ] "nur die gefragte Buchung")

        testCase "die Historie nennt den Gefragten mit Namen, alte Sätze zu Lena bleiben" <| onDb (fun () ->
            let id = cash ()
            let flag (oldName: string option) (newColor: string option) (newName: string option) : LedgerEvent =
                { EntryId = id; OccurredAt = at 7; Actor = romanInBb
                  Body = EntryFlagChangedInBb { OldFlagColor = None; OldFlagName = oldName; NewFlagColor = newColor; NewFlagName = newName } }
            appendAndApply [ flag None (Some "purple") (Some "Lena"); flag (Some "Lena") None None; flag None (Some "red") None ] |> run
            let asked = ask roman lenaUser id
            let resolved = resolveQuestion lena knownUsers id asked.Question.Value.QuestionId |> run |> okOrFail
            undoQuestion lena knownUsers resolved.Undo.Value |> run |> okOrFail |> ignore
            withdrawQuestion roman knownUsers id asked.Question.Value.QuestionId |> run |> okOrFail |> ignore

            let lines = getEntryHistory (guidOf id) |> run |> List.tail
            Expect.equal
                (lines |> List.map (fun l -> l.UserName |> Option.defaultValue "", l.Description))
                [ "Roman", "Lena gefragt"
                  "Roman", "Rückfrage Lena zurückgenommen"
                  "Roman", "Flag in BB geändert"
                  "Roman", "Lena gefragt"
                  "Lena", "Frage an Lena erledigt"
                  "Lena", "Frage an Lena wieder offen"
                  "Roman", "Frage an Lena zurückgenommen" ]
                "Sätze mit dem, der gehandelt hat")

        testCase "eine Umbenennung wirkt auf Sicht und Historie, die Ereignisse tragen nur die Id" <| onDb (fun () ->
            let id, _ = questioned lenaUser
            let events = loadEventsForEntry id |> run |> List.map (fun r -> { r with Sequence = r.Sequence })
            let renamed = Map.add lenaUserId "Helena" knownUsers
            Expect.equal (questionViewOf renamed (questionOf id).Value).AskedUserName "Helena" "Sicht"
            Expect.equal (ReadModel.historyLinesOf renamed events |> List.last).Description "Helena gefragt" "Historie")
    ]
