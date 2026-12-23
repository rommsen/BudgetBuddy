module DecisionUserTests

// Nutzer und Urheber (infrastructure-dt2ta): die Tabelle `users`, der Nutzer im Actor `UserInBb` und seine Id in
// `events.actor_ref` für Kassenbuch und Budget.

open System
open Expecto
open Dapper
open Microsoft.Data.Sqlite
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Persistence
open Server.Users
open Server.UserStore

let private eur (amount: decimal) = { Amount = amount; Currency = "EUR" }
let private at (hour: int) = DateTime(2026, 12, 20, hour, 0, 0, DateTimeKind.Utc)
let private run work = work |> Async.RunSynchronously

let private romanText = userIdText romanUserId
let private lenaText = userIdText lenaUserId

let private memoryDb () =
    let conn = new SqliteConnection("Data Source=:memory:")
    conn.Open()
    conn

/// Alle Zeilen einer Abfrage als Text, NULL sichtbar.
let private dump (conn: SqliteConnection) (sql: string) : string list =
    use cmd = new SqliteCommand(sql, conn)
    use reader = cmd.ExecuteReader()
    [ while reader.Read() do
          [ for i in 0 .. reader.FieldCount - 1 -> if reader.IsDBNull i then "NULL" else string (reader.GetValue i) ]
          |> String.concat "|" ]

let private cash (account: LedgerAccountId) : LedgerEventBody =
    CashExpenseAdded {
        AccountId = account
        Date = at 0
        Amount = eur -4.50m
        Payee = Some "Kiosk"
        Memo = None
        Category = None
        Cleared = Uncleared
        Approved = false
        ImportId = None
    }

let private refsOf (streamId: string) : string list =
    use conn = global.Persistence.getConnection ()
    conn.Query<string>(
        "SELECT actor_kind || ':' || COALESCE(actor_ref, '') FROM events WHERE stream_id = @stream ORDER BY stream_version",
        {| stream = streamId |}
    )
    |> List.ofSeq

let private setup () =
    global.Persistence.initializeDatabase ()
    initializeLedgerSchema ()
    Budgeting.Persistence.initializeBudgetingSchema ()

let private seedCash (actor: Actor) : Guid =
    let account = newLedgerAccountId ()
    saveMirroredAccount
        { Id = account; Name = "Bar"; Kind = CashAccount; BudgetAxis = InBudget; Link = BbOwned; Closed = false }
        None
        None
    |> run
    let id = newEntryId ()
    appendAndApply [ { EntryId = id; OccurredAt = at 8; Actor = actor; Body = cash account } ] |> run
    let (EntryId guid) = id
    guid

let private okOrFail (label: string) (result: Result<'T, string>) =
    match result with
    | Ok _ -> ()
    | Error message -> failtest $"{label}: {message}"

[<Tests>]
let actorTests =
    let ruleId = RuleId (Guid.Parse "0195c000-0000-7000-8000-0000000d0001")
    testList "Urheber: Actor und Spalten" [
        testCase "eine Entscheidung ohne Referenz ist von Roman" <| fun () ->
            Expect.equal (actorFromColumns "UserInBb" None) (Ok (UserInBb romanUserId)) "Ereignisse vor den Nutzern"

        testCase "eine Entscheidung mit gültiger Id ist von diesem Nutzer" <| fun () ->
            Expect.equal (actorFromColumns "UserInBb" (Some lenaText)) (Ok (UserInBb lenaUserId)) "Lena"
            let third = Guid.NewGuid()
            Expect.equal (actorFromColumns "UserInBb" (Some (string third))) (Ok (UserInBb (UserId third))) "ein weiterer Nutzer"

        for text in [ "Roman"; "" ] do
            testCase $"eine Entscheidung mit ungültiger Id „{text}“ ist ein Fehler" <| fun () ->
                Expect.isError (actorFromColumns "UserInBb" (Some text)) "nie still Roman"

        testCase "nur eine Entscheidung in BB trägt die Id eines Nutzers, jede andere Herkunft schreibt wie vorher" <| fun () ->
            for actor, expected in
                [ UserInBb lenaUserId, ("UserInBb", Some lenaText)
                  YnabMirror, ("YnabMirror", None)
                  ComdirectImport, ("ComdirectImport", None)
                  IngImport, ("IngImport", None)
                  Rule ruleId, ("Rule", Some "0195c000-0000-7000-8000-0000000d0001")
                  OrderIdMatch "306-1234567", ("OrderIdMatch", Some "306-1234567")
                  Bob, ("Bob", None)
                  QuickAdd, ("QuickAdd", None)
                  DepotFetch, ("DepotFetch", None) ] do
                Expect.equal (actorToColumns actor) expected $"{actor}"

        testCase "im Budget trägt die Entscheidung den Nutzer, ein Ereignis des Spiegels nicht" <| fun () ->
            let decision = Budgeting.Events.toNewEvent (lenaAt (at 9)) (Budgeting.Events.BudgetEvent.TargetRemoved { EffectiveFrom = "2026-12" })
            Expect.equal (decision.ActorKind, decision.ActorRef, decision.OccurredAt) ("UserInBb", Some lenaText, at 9) "Entscheidung"
            let mirrored = Budgeting.Events.toNewEvent (lenaAt (at 9)) (Budgeting.Events.BudgetEvent.TargetWrittenToYnab { DecisionEventId = Guid.NewGuid() })
            Expect.equal (mirrored.ActorKind, mirrored.ActorRef) ("YnabMirror", None) "Spiegel"
    ]

[<Tests>]
let usersTableTests =
    testList "Nutzer: Tabelle users" [
        testCase "eine leere Datenbank hat Roman und Lena mit festen Ids" <| fun () ->
            use conn = memoryDb ()
            createSchemaOn conn
            // Die Ids stehen in gespeicherten Ereignissen, darum hier als Text und nicht über die Konstanten.
            Expect.equal
                (dump conn "SELECT user_id, name, position FROM users ORDER BY position")
                [ "b412cbb3-71d9-42f3-b056-27f65f6c3ca5|Roman|0"; "3b47f286-bb2c-4168-9c40-9094c6c9392b|Lena|1" ]
                "gesät"

        testCase "eine Umbenennung übersteht den Neustart" <| fun () ->
            use conn = memoryDb ()
            createSchemaOn conn
            conn.Execute("UPDATE users SET name = 'Helena' WHERE user_id = @id", {| id = lenaText |}) |> ignore

            createSchemaOn conn

            Expect.equal (dump conn "SELECT name FROM users ORDER BY position") [ "Roman"; "Helena" ] "keine zweite Zeile, Name bleibt"
    ]

[<Tests>]
let mixedLogTests =
    testList "Urheber: Log mit alten und neuen Ereignissen" [
        testCase "Replay ergibt den Zustand, der Neustart ändert keine Zeile in events" <| fun () ->
            use conn = memoryDb ()
            createLedgerSchemaOn conn
            let entryId = newEntryId ()
            let account = newLedgerAccountId ()
            let decided (actor: Actor) hour body = { EntryId = entryId; OccurredAt = at hour; Actor = actor; Body = body }
            appendAndApplyOn conn [ decided romanInBb 8 (cash account) ]
            // Den Bestand vor infrastructure-dt2ta nachstellen: dieselbe Zeile ohne Referenz. Nur dieser Aufbau hebt den
            // Trigger auf, das Schema legt ihn danach wieder an.
            conn.Execute("DROP TRIGGER events_no_update; UPDATE events SET actor_ref = NULL") |> ignore
            createLedgerSchemaOn conn
            let oldRows = dump conn "SELECT * FROM events ORDER BY position"

            appendAndApplyOn conn [ decided (UserInBb lenaUserId) 9 (EntryMemoChangedInBb { OldMemo = None; NewMemo = Some "Eis" }) ]
            createLedgerSchemaOn conn

            Expect.equal
                (dump conn "SELECT actor_kind, actor_ref FROM events ORDER BY position")
                [ "UserInBb|NULL"; $"UserInBb|{lenaText}" ]
                "alte Zeile ohne, neue mit Referenz"
            Expect.equal (dump conn "SELECT * FROM events ORDER BY position" |> List.take 1) oldRows "alte Zeile unverändert"
            Expect.equal
                (loadAllEventsOn conn null |> List.map (fun r -> r.Event.Actor))
                [ UserInBb romanUserId; UserInBb lenaUserId ]
                "Urheber"
            let state = loadAllEntriesOn conn
            Expect.equal (state |> List.map (fun e -> e.Memo)) [ Some "Eis" ] "Zustand"
            Expect.equal (replayAllOn conn) state "Replay = Zustand"
    ]

[<Tests>]
let edgeTests =
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Urheber: Befehle über die API" [
        testCase "Memo, Payee, Betrag, Prüfvermerk, Löschen und Rückgängig tragen Romans Id und die Uhrzeit des Servers" <| fun () ->
            setup ()
            let entry = seedCash Bob
            let api = Server.Api.ledgerApi asRoman
            let before = DateTime.UtcNow
            api.setEntryMemo entry "Eis" |> run |> okOrFail "Memo"
            api.setEntryPayee entry (Some "Eisdiele") |> run |> okOrFail "Payee"
            api.setEntryAmount entry { Amount = Some 5m; Direction = AmountDirectionOutflow } |> run |> okOrFail "Betrag"
            api.setReviewMark entry Reviewed |> run |> okOrFail "Prüfvermerk"
            api.deleteEntry entry |> run |> okOrFail "Löschen"
            api.restoreDeletedEntry entry |> run |> okOrFail "Rückgängig"
            let after = DateTime.UtcNow

            Expect.equal
                (refsOf $"ledger:entry:{entry}")
                ("Bob:" :: List.replicate 6 $"UserInBb:{romanText}")
                "sechs Entscheidungen von Roman, die Entstehung bleibt Bobs"
            let decisions = loadEventsForEntry (EntryId entry) |> run |> List.tail
            for decision in decisions do
                Expect.isTrue
                    (before <= decision.Event.OccurredAt && decision.Event.OccurredAt <= after)
                    $"{decision.EventType}: Zeitpunkt des Aufrufs, war {decision.Event.OccurredAt:o}"

        testCase "eine Target-Änderung im Budget trägt Romans Id" <| fun () ->
            setup ()
            let category = Guid.NewGuid()
            let target : Shared.Budgeting.Target =
                { Goal = eur 50m; Rhythm = Shared.Budgeting.Months 1; Kind = Shared.Budgeting.Need; Date = None
                  NeedsWholeAmount = Some true; Day = None; CreatedIn = None }
            let stream = Budgeting.Events.TargetStream category
            use conn = global.Persistence.getConnection ()
            Budgeting.Persistence.appendOn conn stream [ lenaAt (at 8), Budgeting.Events.BudgetEvent.TargetSet { Rule = target; EffectiveFrom = "2026-12" } ]
            |> ignore
            let api =
                Server.Api.budgetApiWith asRoman
                    (fun _ -> failtest "ein Target braucht keinen Monat der Befehle")
                    (fun () -> at 9)
                    (TimeZoneInfo.FindSystemTimeZoneById "Europe/Berlin")

            api.changeCategoryTarget "2026-12-01" { CategoryId = category; Shown = Some target; Wanted = None; CommandId = None }
            |> run
            |> okOrFail "Target entfernen"

            Expect.equal
                (refsOf (Budgeting.Events.streamIdOf stream))
                [ $"UserInBb:{lenaText}"; $"UserInBb:{romanText}" ]
                "gesetzt von Lena, entfernt von Roman"

        testCase "eine von Lena erfasste Buchung lässt sich verwerfen, eine von Bob nicht" <| fun () ->
            setup ()
            let discard entry = Server.Api.discardCapturedBookingWith (romanAt (at 10)) entry |> run
            let fromLena = seedCash (UserInBb lenaUserId)
            Expect.equal (discard fromLena) (Ok ()) "Lenas Buchung"
            Expect.equal (refsOf $"ledger:entry:{fromLena}") [ $"UserInBb:{lenaText}"; $"UserInBb:{romanText}" ] "erfasst von Lena, verworfen von Roman"
            let fromBob = seedCash Bob
            Expect.equal (discard fromBob) (Error Ledger.CommandHandlers.discardNotCapturedText) "Bobs Buchung"
            Expect.equal (refsOf $"ledger:entry:{fromBob}") [ "Bob:" ] "ohne Ereignis"
    ]
