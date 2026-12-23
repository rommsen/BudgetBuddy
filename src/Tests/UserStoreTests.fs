module UserStoreTests

// Die Nutzer (infrastructure-hndrc, ADR 0121): Liste, Anlegen, Umbenennen, der Header `X-BB-User` und der heutige Name in
// Historie und Herkunft. Jeder Fall der Liste läuft auf eigener Datenbank.

open System
open Expecto
open Dapper
open Microsoft.Data.Sqlite
open Shared.Domain
open Shared.Budgeting
open Server.Users
open Server.UserStore
open Ledger.Events

let private run work = Async.RunSynchronously work
let private at (hour: int) = DateTime(2026, 12, 21, hour, 0, 0, DateTimeKind.Utc)

/// Eine eigene Datenbank mit der Saat, `connect` liefert je Aufruf eine neue Verbindung.
let private usersDb () : SqliteConnection * (unit -> SqliteConnection) =
    let text = $"Data Source=users-{Guid.NewGuid():N};Mode=Memory;Cache=Shared"
    let anchor = new SqliteConnection(text)
    anchor.Open ()
    createSchemaOn anchor
    anchor, (fun () -> new SqliteConnection(text))

let private namesIn connect =
    match getUsersWith connect |> run with
    | Ok users -> users |> List.map (fun user -> user.Name)
    | Error message -> failtest message

[<Tests>]
let userStoreTests =
    testList "Nutzer: Liste, Anlegen, Umbenennen" [
        testCase "anlegen hängt hinten an, der Name steht ohne Rand" <| fun () ->
            let anchor, connect = usersDb ()
            use _ = anchor
            let id = Guid.NewGuid ()
            Expect.equal (addUserWith connect (fun () -> id) "  Kim " |> run) (Ok (UserId id)) "angelegt"
            Expect.equal (namesIn connect) [ "Roman"; "Lena"; "Kim" ] "am Ende"

        testCase "ein Name mit genau 30 Zeichen ist erlaubt" <| fun () ->
            let anchor, connect = usersDb ()
            use _ = anchor
            Expect.isOk (addUserWith connect Guid.NewGuid (String('x', 30)) |> run) "an der Grenze"

        // Prüfen und Schreiben liefen ohne Transaktion: ein zweites Anlegen dazwischen ergab zwei Nutzer mit einem Namen.
        testCase "legt ein zweites Gerät denselben Namen zwischen Prüfen und Schreiben an, gibt es ihn nur einmal" <| fun () ->
            let anchor, connect = usersDb ()
            use _ = anchor
            // Das zweite Gerät wartet höchstens eine Sekunde auf die Sperre des ersten.
            let impatient () = new SqliteConnection((connect ()).ConnectionString + ";Default Timeout=1")
            let between () =
                addUserWith impatient Guid.NewGuid "Kim" |> run |> ignore
                Guid.NewGuid ()
            Expect.isOk (addUserWith connect between "Kim" |> run) "das erste Gerät legt an"
            Expect.equal (namesIn connect) [ "Roman"; "Lena"; "Kim" ] "einmal Kim"

        testCase "leer, zu lang und doppelt werden abgelehnt, auch beim Umbenennen, nichts ist gespeichert" <| fun () ->
            let anchor, connect = usersDb ()
            use _ = anchor
            let refused name expected =
                Expect.equal (addUserWith connect Guid.NewGuid name |> run) (Error expected) $"anlegen: „{name}“"
                Expect.equal (renameUserWith connect romanUserId name |> run) (Error expected) $"umbenennen: „{name}“"
            refused "  " [ Server.Validation.UserNameMissingText ]
            refused (String('x', 31)) [ Server.Validation.UserNameTooLongText ]
            refused " lENA" [ Server.Validation.UserNameTakenText ]
            Expect.equal (namesIn connect) [ "Roman"; "Lena" ] "unverändert"

        // Ein bestehender Name ist nie zu lang, darum hier an der Prüfung selbst.
        testCase "zu lang und doppelt kommen zusammen" <| fun () ->
            let long = String('x', 31)
            Expect.equal
                (Server.Validation.validateUserName [ long ] long)
                (Error [ Server.Validation.UserNameTooLongText; Server.Validation.UserNameTakenText ])
                "beide Gründe"

        testCase "umbenennen lässt den eigenen Namen in anderer Schreibweise zu, ein unbekannter Nutzer kommt mit den übrigen Gründen" <| fun () ->
            let anchor, connect = usersDb ()
            use _ = anchor
            Expect.equal (renameUserWith connect lenaUserId "LENA" |> run) (Ok ()) "eigener Name"
            Expect.equal (namesIn connect) [ "Roman"; "LENA" ] "Reihenfolge bleibt"
            Expect.equal
                (renameUserWith connect (UserId (Guid.NewGuid ())) "" |> run)
                (Error [ userUnknownText; Server.Validation.UserNameMissingText ])
                "alle Gründe"

        testCase "der Header gilt nur mit der Id eines Nutzers aus der Liste" <| fun () ->
            let users : User list = [ { Id = romanUserId; Name = "Roman" }; { Id = lenaUserId; Name = "Lena" } ]
            Expect.equal (userOfHeader users (Some (userIdText lenaUserId))) (Some lenaUserId) "Lena"
            Expect.equal (userOfHeader users None) None "ohne"
            Expect.equal (userOfHeader users (Some "Lena")) None "unlesbar"
            Expect.equal (userOfHeader users (Some (string (Guid.NewGuid ())))) None "unbekannt"
            Expect.equal (userOfHeader users (Some $"{userIdText romanUserId}, {userIdText lenaUserId}")) None "zwei Werte"
    ]

// ============================================
// Der Name in Historie und Herkunft
// ============================================

let private cashBy (actor: Actor) : Guid =
    let id = newEntryId ()
    Ledger.Persistence.appendAndApply [
        { EntryId = id; OccurredAt = at 8; Actor = actor
          Body =
            CashExpenseAdded {
                AccountId = newLedgerAccountId (); Date = DateTime(2026, 12, 19); Amount = { Amount = -5m; Currency = "EUR" }
                Payee = Some "Markt"; Memo = None; Category = None; Cleared = Uncleared; Approved = false; ImportId = None } } ]
    |> run
    let (EntryId guid) = id
    guid

/// Benennt Lena für den Fall um, danach heißt sie wieder Lena.
let private withLenaNamed (name: string) (body: unit -> unit) =
    let connect = global.Persistence.getConnection
    Expect.equal (renameUserWith connect lenaUserId name |> run) (Ok ()) "umbenannt"
    try
        body ()
    finally
        renameUserWith connect lenaUserId "Lena" |> run |> ignore

[<Tests>]
let userNameTests =
    // Geteilt: die In-Memory-DB. Die DB-Listen laufen nacheinander in dieser Gruppe, parallel zum Rest
    // (`TestGroups.InMemoryDb`).
    testSequencedGroup TestGroups.InMemoryDb
    <| testList "Nutzer: Name in Historie und Herkunft" [
        testCase "Kassenbuch: der heutige Name an Buchung und Historie, Quick Add ist Roman, Bob hat keinen" <| fun () ->
            global.Persistence.initializeDatabase ()
            Ledger.Persistence.initializeLedgerSchema ()
            let shown (entry: Guid) =
                let view = Ledger.QueryHandlers.getLedgerEntry entry |> run |> Option.get
                let history = Ledger.QueryHandlers.getEntryHistory entry |> run
                originLabel view.UserName view.Origin, (history |> List.map (fun line -> originLabel line.UserName line.Origin))
            let fromLena, fromQuickAdd, fromBob = cashBy (UserInBb lenaUserId), cashBy QuickAdd, cashBy Bob
            Ledger.CommandHandlers.setEntryMemo (romanAt (at 9)) (EntryId fromLena) "Eis" |> run |> ignore

            Expect.equal (shown fromLena) ("Lena in BB", [ "Lena in BB"; "Roman in BB" ]) "Lena erfasst, Roman ändert"
            Expect.equal (shown fromQuickAdd) ("Roman in BB", [ "Roman in BB" ]) "Quick Add"
            Expect.equal (shown fromBob) ("Bob", [ "Bob" ]) "Bob"
            withLenaNamed "Helena" (fun () ->
                Expect.equal (shown fromLena) ("Helena in BB", [ "Helena in BB"; "Roman in BB" ]) "auch der alte Eintrag")

        testCase "Budget: jeder Eintrag nennt seinen Nutzer, ohne Referenz ist es Roman, eine ungültige ist ein Lesefehler" <| fun () ->
            let anchor, connect = BudgetEventsFixture.isolatedDb ()
            use _ = anchor
            let category = Guid.NewGuid ()
            let pause : Budgeting.Events.PauseChange = { Month = "2026-12"; CategoryId = category; CategoryName = "Urlaub" }
            let target : Target =
                { Goal = { Amount = 50m; Currency = "EUR" }; Rhythm = Months 1; Kind = Need; Date = None; NeedsWholeAmount = Some true; Day = None; CreatedIn = None }
            let line : Budgeting.Persistence.PlannedLine = { CategoryId = category; CategoryName = "Urlaub"; OldAssigned = 0L; NewAssigned = 5000L }
            Budgeting.Persistence.recordDecisionWith connect None (lenaAt (at 8)) "2026-12-01" MoneyAssigned [ line ] [] |> run |> ignore
            Budgeting.Persistence.appendOn anchor (Budgeting.Events.MonthStream "2026-12") [ lenaAt (at 9), Budgeting.Events.BudgetEvent.TargetPaused pause ] |> ignore
            Budgeting.Persistence.appendOn anchor (Budgeting.Events.TargetStream category) [ romanAt (at 10), Budgeting.Events.BudgetEvent.TargetSet { Rule = target; EffectiveFrom = "2026-12" } ] |> ignore
            let names filterMonth =
                let movements = Budgeting.Persistence.loadMovementsWith connect { CategoryId = Some category; Month = filterMonth; Origin = None } |> run
                let pauses, changes =
                    match filterMonth with
                    | Some month -> Budgeting.Persistence.loadPauseEventsWith connect category month |> run, Budgeting.Persistence.loadTargetChangesWith connect category month |> run
                    | None -> Budgeting.Persistence.loadAllPauseEventsWith connect |> run, Budgeting.Persistence.loadAllTargetChangesWith connect |> run
                match movements, pauses, changes with
                | Ok movements, Ok pauses, Ok changes ->
                    [ yield! movements |> List.map (fun m -> m.UserName)
                      yield! pauses |> List.map (function TargetPaused p | PauseLifted p -> p.UserName | other -> failtest $"{other}")
                      yield! changes |> List.map (fun c -> c.UserName) ]
                | other -> failtest $"lesbar erwartet: {other}"
            for month in [ Some "2026-12-01"; None ] do
                Expect.equal (names month) [ Some "Lena"; Some "Lena"; Some "Roman" ] $"{month}"

            // Der Bestand vor infrastructure-dt2ta: dieselben Zeilen ohne Referenz.
            anchor.Execute "DROP TRIGGER events_no_update; UPDATE events SET actor_ref = NULL" |> ignore
            Expect.equal (names None) [ Some "Roman"; Some "Roman"; Some "Roman" ] "alte Einträge"
            anchor.Execute "UPDATE events SET actor_ref = 'niemand'" |> ignore
            Expect.isError
                (Budgeting.Persistence.loadMovementsWith connect { CategoryId = None; Month = None; Origin = None } |> run)
                "ungültige Referenz"

        testCase "ein Durchlauf und eine Target-Zeile der allgemeinen Historie tragen den Namen ihres Eintrags" <| fun () ->
            let money amount = { Amount = amount; Currency = "EUR" }
            let movement : HistoryMovement =
                { MovementId = Guid.NewGuid (); ApplicationId = Guid.NewGuid (); OccurredAt = at 9; UserName = Some "Lena"; Origin = Decision MoneyAssigned
                  Month = "2026-12-01"; CategoryId = Guid.NewGuid (); CategoryName = "Urlaub"; OldAssigned = money 0m; NewAssigned = money 5m
                  Counterpart = None; Latest = None; ReplacedBy = None }
            let pause : HistoryPause =
                { EventId = Guid.NewGuid (); OccurredAt = at 8; UserName = Some "Roman"; Month = "2026-12-01"; CategoryId = Guid.NewGuid (); CategoryName = "Urlaub" }
            let rows = generalHistoryRows [ Movement movement; TargetPaused pause ]
            Expect.equal
                (rows |> List.map (fun row -> (Components.Budget.History.rowItem row).Who))
                [ "Lena in BB"; "Roman in BB" ]
                "Kürzel"
            Expect.equal
                ([ Movement movement; TargetPaused pause; Movement { movement with Origin = ObservedInYnab; UserName = None } ]
                 |> List.map Components.Budget.Inspector.entryWho)
                [ "Lena in BB"; "Roman in BB"; "YNAB" ]
                "Tab Historie"
    ]
