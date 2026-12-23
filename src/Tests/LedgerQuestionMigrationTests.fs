module LedgerQuestionMigrationTests

// Lena-Flags werden Rückfragen (ledger-p2hd0): die Deutung alter Flag-Ereignisse in `apply` und die einmalige Umstellung
// der Zustandstabelle beim Start. Jeder Fall mit Datenbank hat eine eigene, die gemeinsame In-Memory-DB bleibt unberührt.

open System
open Expecto
open Dapper
open Microsoft.Data.Sqlite
open Shared.Domain
open Ledger.Events
open Ledger.Domain
open Ledger.Persistence
open Server.Users

let private eur (amount: decimal) = { Amount = amount; Currency = "EUR" }
/// Mit Bruchteilen einer Sekunde wie echte Ereignisse: der Zeitpunkt der Frage übersteht Log und Spalte.
let private at (hour: int) = DateTime(2026, 6, 1, hour, 0, 0, DateTimeKind.Utc).AddTicks 1234567L
let private account = LedgerAccountId (Guid.Parse "0195e900-0000-7000-8000-00000000f1a6")
let private entry (n: int) = EntryId (Guid.Parse $"0195f1a6-0000-7000-8000-{n:D12}")
let private guidOf (EntryId id) = id

let private on (entryId: EntryId) (hour: int) (actor: Actor) (body: LedgerEventBody) : LedgerEvent =
    { EntryId = entryId; OccurredAt = at hour; Actor = actor; Body = body }

let private observed (color: string option) (name: string option) =
    EntryObservedInYnab {
        AccountId = account; YnabTransactionId = $"ynab-p2hd0-{Guid.NewGuid()}"; ImportId = None; Date = DateTime(2026, 6, 1)
        Amount = eur -12m; Payee = Some "Markt"; Memo = Some "Einkauf"; Category = None; Splits = []; Cleared = Cleared
        TransferAccountId = None; TransferYnabTransactionId = None; Approved = true; FlagColor = color; FlagName = name }

let private imported (color: string option) (name: string option) =
    EntryImportedFromComdirect {
        AccountId = account; ImportId = $"BB:p2hd0-{Guid.NewGuid()}"; ComdirectReference = $"p2hd0-{Guid.NewGuid()}"
        Date = DateTime(2026, 6, 1); Amount = eur -8m; Payee = Some "Bäcker"; Memo = None; Cleared = Uncleared; Approved = false
        FlagColor = color; FlagName = name }

let private inYnab (oldFlag: string option * string option) (newFlag: string option * string option) =
    EntryFlagChangeObservedInYnab {
        OldFlagColor = fst oldFlag; OldFlagName = snd oldFlag; NewFlagColor = fst newFlag; NewFlagName = snd newFlag }

let private inBb (oldFlag: string option * string option) (newFlag: string option * string option) =
    EntryFlagChangedInBb {
        OldFlagColor = fst oldFlag; OldFlagName = snd oldFlag; NewFlagColor = fst newFlag; NewFlagName = snd newFlag }

let private none : string option * string option = None, None
let private lena = Some "purple", Some "Lena"
let private orange = Some "orange", Some "Markiert"

/// Die Frage aus einem Lena-Flag dieser Buchung: von Roman an Lena, mit dem Zeitpunkt des Flags.
let private fromFlag (entryId: EntryId) (hour: int) : EntryQuestion option =
    Some { QuestionId = guidOf entryId; AskedUserId = lenaUserId; AskedByUserId = romanUserId; AskedAt = at hour }

let private marksOf (e: Entry) = (e.FlagColor, e.FlagName), e.OpenQuestion

let private replayed (events: LedgerEvent list) = replay events |> Option.get |> marksOf

[<Tests>]
let applyTests =
    let a = entry 1
    testList "Lena-Flag im Log als Frage: Deutung (ledger-p2hd0)" [

        testCase "jedes der vier Flag-Ereignisse mit Namen Lena ist eine Frage von Roman an Lena mit dem Zeitpunkt des Flags" <| fun () ->
            let cases =
                [ "gespiegelte Buchung", [ on a 8 YnabMirror (observed (fst lena) (snd lena)) ], 8
                  "Comdirect-Import", [ on a 8 ComdirectImport (imported (fst lena) (snd lena)) ], 8
                  "Änderung in YNAB", [ on a 8 YnabMirror (observed None None); on a 9 YnabMirror (inYnab none lena) ], 9
                  "Änderung in BB", [ on a 8 YnabMirror (observed None None); on a 10 romanInBb (inBb none lena) ], 10 ]
            for name, events, hour in cases do
                Expect.equal (replayed events) (none, fromFlag a hour) name

        testCase "der Name zählt ohne Leerraum am Rand und ohne Groß- und Kleinschreibung, ein anderer Name nicht" <| fun () ->
            // Der geschützte und der Geviert-Leerraum: `String.Trim` nimmt sie weg, das alte SQL-`trim` nicht.
            for name in [ "Lena"; "lena"; " LENA "; "\u00a0Lena\u2003"; "Lena\r\n" ] do
                Expect.equal (replayed [ on a 8 YnabMirror (observed (Some "blue") (Some name)) ]) (none, fromFlag a 8) $"„{name}“"
            Expect.equal
                (replayed [ on a 8 YnabMirror (observed (Some "blue") (Some "Lenas Kram")) ])
                ((Some "blue", Some "Lenas Kram"), None)
                "ein anderer Name ist Markiert"

        testCase "ein vorher gesetztes fremdes Flag bleibt unter der Frage stehen" <| fun () ->
            let marked = on a 8 YnabMirror (observed (fst orange) (snd orange))
            Expect.equal (replayed [ marked; on a 9 romanInBb (inBb orange lena) ]) (orange, fromFlag a 9) "Markiert und Frage"
            // Das alte Rückgängig schrieb das fremde Flag ausdrücklich zurück, das Zurücknehmen „kein Flag“.
            Expect.equal
                (replayed [ marked; on a 9 romanInBb (inBb orange lena); on a 10 romanInBb (inBb lena orange) ])
                (orange, None)
                "Rückgängig auf Markiert"
            Expect.equal
                (replayed [ marked; on a 9 romanInBb (inBb orange lena); on a 10 romanInBb (inBb lena none) ])
                (none, None)
                "zurückgenommen, kein Flag"

        testCase "Rückgängig auf Lena fragt neu, eine andere Farbe für Lena lässt die Frage mit ihrem Datum stehen" <| fun () ->
            let asked = [ on a 8 YnabMirror (observed None None); on a 9 romanInBb (inBb none lena) ]
            let withdrawn = asked @ [ on a 10 romanInBb (inBb lena none) ]
            Expect.equal (replayed (withdrawn @ [ on a 11 romanInBb (inBb none lena) ])) (none, fromFlag a 11) "Zeitpunkt des Rückgängig"
            Expect.equal
                (replayed (asked @ [ on a 12 YnabMirror (inYnab lena (Some "blue", Some "Lena")) ]))
                (none, fromFlag a 9)
                "dieselbe Frage, anderes Flag"
    ]

// ============================================
// Umstellung beim Start
// ============================================

/// Eine eigene Datenbank mit dem Schema.
let private isolated () : SqliteConnection =
    let conn = new SqliteConnection ("Data Source=:memory:")
    conn.Open ()
    createLedgerSchemaOn conn
    conn

let private lenaFlagOf (events: LedgerEvent list) : string option * string option =
    events
    |> List.fold
        (fun flag e ->
            match e.Body with
            | EntryObservedInYnab p -> p.FlagColor, p.FlagName
            | EntryImportedFromComdirect p -> p.FlagColor, p.FlagName
            | EntryFlagChangeObservedInYnab p -> p.NewFlagColor, p.NewFlagName
            | EntryFlagChangedInBb p -> p.NewFlagColor, p.NewFlagName
            | _ -> flag)
        none

let private log : LedgerEvent list =
    [ // 1: Lena ab der Spiegelung, der Name mit Leerraum, den das alte SQL nicht wegnahm
      on (entry 1) 8 YnabMirror (observed (Some "purple") (Some "\u2003lena\u00a0"))
      // 2: Markiert, dann Lena in BB
      on (entry 2) 8 YnabMirror (observed None None)
      on (entry 2) 9 YnabMirror (inYnab none orange)
      on (entry 2) 10 romanInBb (inBb orange lena)
      // 3: Lena beim Comdirect-Import
      on (entry 3) 8 ComdirectImport (imported (fst lena) (snd lena))
      // 4: gefragt, zurückgenommen, Rückgängig auf Lena
      on (entry 4) 8 YnabMirror (observed None None)
      on (entry 4) 9 romanInBb (inBb none lena)
      on (entry 4) 10 romanInBb (inBb lena none)
      on (entry 4) 11 romanInBb (inBb none lena)
      // 5: gefragt und gelöscht
      on (entry 5) 8 YnabMirror (observed (fst lena) (snd lena))
      on (entry 5) 9 YnabMirror EntryDeletionObservedInYnab
      // 6: gefragt mit offenem Flag-Fehlschlag
      on (entry 6) 8 YnabMirror (observed (fst orange) (snd orange))
      on (entry 6) 9 romanInBb (inBb orange lena)
      on (entry 6) 10 romanInBb (EntryFlagWriteBackFailed { Reason = "Zeitüberschreitung"; BaselineFlagColor = fst orange; BaselineFlagName = snd orange })
      // 7: gefragt, danach in YNAB rot markiert
      on (entry 7) 8 YnabMirror (observed (fst lena) (snd lena))
      on (entry 7) 9 YnabMirror (inYnab lena (Some "red", None))
      // 8: nur markiert, 9: ohne Flag
      on (entry 8) 8 YnabMirror (observed (fst orange) (snd orange))
      on (entry 9) 8 YnabMirror (observed None None) ]

/// Füllt die Datenbank und stellt sie auf den Stand vor ledger-p2hd0: die Flag-Spalten tragen den letzten rohen Stand aus
/// dem Log, die Frage-Spalten gibt es noch nicht, die Marke fehlt.
let private seedBeforeMigration (conn: SqliteConnection) : unit =
    appendAndApplyOn conn log
    for id, events in log |> List.groupBy (fun e -> e.EntryId) do
        let color, name = lenaFlagOf events
        conn.Execute(
            "UPDATE ledger_entries SET flag_color = @color, flag_name = @name WHERE id = @id",
            {| color = Option.toObj color; name = Option.toObj name; id = (guidOf id).ToString() |}
        )
        |> ignore
    for column in [ "question_id"; "question_asked_user_id"; "question_asked_by_user_id"; "question_asked_at" ] do
        conn.Execute $"ALTER TABLE ledger_entries DROP COLUMN {column}" |> ignore
    conn.Execute("DELETE FROM ledger_migrations WHERE name = @n", {| n = lenaFlagsToQuestionsMigrationName |}) |> ignore

let private eventRows (conn: SqliteConnection) : string list =
    conn.Query<string>("SELECT position || '|' || event_id || '|' || event_type || '|' || payload || '|' || occurred_at FROM events ORDER BY position")
    |> Seq.toList

let private markCount (conn: SqliteConnection) =
    conn.ExecuteScalar<int64>("SELECT COUNT(*) FROM ledger_migrations WHERE name = @n", {| n = lenaFlagsToQuestionsMigrationName |})

/// Der gespeicherte Zustand ohne die Spalten, die die Umstellung schreibt.
let private otherColumns (conn: SqliteConnection) : Entry list =
    loadAllEntriesOn conn |> List.map (fun e -> { e with FlagColor = None; FlagName = None; OpenQuestion = None })

[<Tests>]
let migrationTests =
    testList "Lena-Flags werden Rückfragen: Umstellung beim Start (ledger-p2hd0)" [

        testCase "der Start deutet jedes Lena-Flag als Frage, Markiert steht wieder da, das Replay ergibt den Zustand, events bleibt gleich" <| fun () ->
            use conn = isolated ()
            seedBeforeMigration conn
            let events = eventRows conn

            initializeLedgerSchemaOn conn

            let state = loadAllEntriesOn conn
            Expect.equal
                (state |> List.map (fun e -> e.Id, marksOf e))
                [ entry 1, (none, fromFlag (entry 1) 8)
                  entry 2, (orange, fromFlag (entry 2) 10)
                  entry 3, (none, fromFlag (entry 3) 8)
                  entry 4, (none, fromFlag (entry 4) 11)
                  entry 5, (none, fromFlag (entry 5) 8)
                  entry 6, (orange, fromFlag (entry 6) 9)
                  entry 7, ((Some "red", None), None)
                  entry 8, (orange, None)
                  entry 9, (none, None) ]
                "Flag und Frage je Buchung"
            Expect.equal (replayAllOn conn) state "Replay = Zustand"
            let failure = state |> List.find (fun e -> e.Id = entry 6) |> fun e -> e.FlagWriteBackFailure
            Expect.equal (failure |> Option.map (fun f -> f.Reason)) (Some "Zeitüberschreitung") "der offene Fehlschlag bleibt"
            Expect.equal (eventRows conn) events "keine Zeile in events"

        testCase "die Umstellung schreibt nur Flag und Frage, auch bei einer Buchung, deren übrige Spalten vom Log abweichen" <| fun () ->
            use conn = isolated ()
            seedBeforeMigration conn
            createLedgerSchemaOn conn
            conn.Execute("UPDATE ledger_entries SET payee = 'Von Hand' WHERE id = @id", {| id = (guidOf (entry 1)).ToString() |}) |> ignore
            let before = otherColumns conn
            initializeLedgerSchemaOn conn
            Expect.equal (before |> List.filter (fun e -> e.Payee = Some "Von Hand") |> List.map (fun e -> e.Id)) [ entry 1 ] "Ausgangslage"
            Expect.equal (otherColumns conn) before "übrige Spalten wie vorher"

        testCase "die Umstellung zählt geänderte Buchungen und offene Fragen und nennt ein Flag, das schon vorher vom Log abwich" <| fun () ->
            use conn = isolated ()
            seedBeforeMigration conn
            createLedgerSchemaOn conn
            conn.Execute("UPDATE ledger_entries SET flag_color = 'red' WHERE id = @id", {| id = (guidOf (entry 9)).ToString() |}) |> ignore
            Expect.equal
                (migrateLenaFlagsToQuestionsOn conn)
                // 1 bis 6 trugen „Lena“, davon ist 5 gelöscht; 9 wich von Hand ab.
                (Some { Rewritten = 7; OpenQuestions = 5; DeviatedBefore = [ entry 9 ] })
                "Ergebnis"
            Expect.equal (replayAllOn conn) (loadAllEntriesOn conn) "danach wie im Log"

        testCase "ein zweiter Start schreibt nichts, auch nicht über eine neue Frage" <| fun () ->
            use conn = isolated ()
            seedBeforeMigration conn
            initializeLedgerSchemaOn conn
            appendAndApplyOn conn [ on (entry 9) 12 (UserInBb lenaUserId) (EntryQuestionAsked { QuestionId = Guid.NewGuid(); AskedUserId = romanUserId }) ]
            let state, events = loadAllEntriesOn conn, eventRows conn

            initializeLedgerSchemaOn conn

            Expect.equal (loadAllEntriesOn conn) state "Zustand"
            Expect.equal (eventRows conn) events "Log"
            Expect.equal (migrateLenaFlagsToQuestionsOn conn, markCount conn) (None, 1L) "hinter der Marke kein Lauf"

        // Eine Abweichung kommt aus einem Zustand, der nicht zum Log passt (eine Zeile ohne Ereignisse, Ereignisse ohne
        // Zeile), oder aus einem Fehler beim Schreiben. Alles bricht den Start ab, statt still weiterzulaufen.
        for name, damage in
            [ "eine Buchung ohne Ereignisse im Log",
              "INSERT INTO ledger_entries (id, account_id, date, amount, currency, splits, cleared, flag_color, flag_name)
               SELECT '0195f1a6-0000-7000-8000-0000000000ff', account_id, date, amount, currency, splits, cleared, 'purple', 'Lena'
               FROM ledger_entries LIMIT 1"
              "ein Log ohne Buchung im Zustand", "DELETE FROM ledger_entries WHERE id = '0195f1a6-0000-7000-8000-000000000008'"
              "ein falsch geschriebener Zeitpunkt der Frage",
              "CREATE TRIGGER verfaelscht AFTER UPDATE ON ledger_entries
               WHEN NEW.id = '0195f1a6-0000-7000-8000-000000000001'
               BEGIN
                 UPDATE ledger_entries SET question_asked_at = '2026-06-01T01:00:00.0000000Z' WHERE id = NEW.id;
               END" ] do
            testCase $"{name} bricht den Start ab und lässt alles stehen" <| fun () ->
                use conn = isolated ()
                seedBeforeMigration conn
                createLedgerSchemaOn conn
                conn.Execute damage |> ignore
                let flags () =
                    conn.Query<string>("SELECT id || COALESCE(flag_color, '-') || COALESCE(flag_name, '-') FROM ledger_entries ORDER BY id") |> Seq.toList
                let before, events = flags (), eventRows conn

                Expect.throwsC (fun () -> initializeLedgerSchemaOn conn) (fun ex ->
                    Expect.stringContains ex.Message "weichen nach der Umstellung bei 1 Buchungen vom Ereignis-Log ab" "Grund")

                Expect.equal (flags ()) before "Flag-Spalten wie vorher"
                Expect.equal
                    (conn.ExecuteScalar<int64> "SELECT COUNT(*) FROM ledger_entries WHERE question_id IS NOT NULL")
                    0L
                    "keine Frage geschrieben"
                Expect.equal (eventRows conn, markCount conn) (events, 0L) "Log unverändert, keine Marke: der nächste Start versucht es wieder"
    ]

[<Tests>]
let startTests =
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Lena-Flags werden Rückfragen: Aufruf beim Serverstart (ledger-p2hd0)" [
        // Alle Fälle oben rufen `initializeLedgerSchemaOn`, der Serverstart ruft `initializeLedgerSchema`.
        testCase "das Anlegen des Schemas beim Serverstart stellt um" <| fun () ->
            global.Persistence.initializeDatabase ()
            initializeLedgerSchema ()
            use conn = global.Persistence.getConnection ()
            Expect.equal (markCount conn) 1L "die Marke steht einmal"
    ]
