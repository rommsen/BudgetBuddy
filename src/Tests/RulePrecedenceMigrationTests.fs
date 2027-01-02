module Tests.RulePrecedenceMigrationTests

// Der einmalige Umstieg von der Priorität auf den Vorrang je Paar (categorization-a008q, ADR 0128 Punkt 7), auf einer
// eigenen Datenbank mit der Tabelle `rules`, wie sie vor dem Umstieg war.

open System
open Dapper
open Expecto
open Microsoft.Data.Sqlite
open Shared.Domain
open Server.Rules.PrecedenceMigration

let private at = DateTime(2027, 1, 2, 8, 0, 0, DateTimeKind.Utc)

/// Öffnet eine Datenbank mit dem Stand vor dem Umstieg und hebt das Schema an, wie der Serverstart.
let private formerDatabase (rules: (RuleId * string * Guid * int * bool) list) (entries: (string * string * string) list) : SqliteConnection =
    let conn = new SqliteConnection("Data Source=:memory:")
    conn.Open()
    conn.Execute(
        """CREATE TABLE rules (
               id TEXT PRIMARY KEY, name TEXT NOT NULL, pattern TEXT NOT NULL, pattern_type TEXT NOT NULL,
               target_field TEXT NOT NULL, category_id TEXT NOT NULL, category_name TEXT NOT NULL, payee_override TEXT,
               priority INTEGER NOT NULL DEFAULT 0, enabled INTEGER NOT NULL DEFAULT 1,
               created_at TEXT NOT NULL, updated_at TEXT NOT NULL)""")
    |> ignore
    for RuleId id, pattern, category, priority, enabled in rules do
        conn.Execute(
            """INSERT INTO rules VALUES (@id, @pattern, @pattern, 'Contains', 'Payee', @category, 'Kategorie', NULL, @priority,
                                         @enabled, '2026-01-01T00:00:00Z', '2026-01-01T00:00:00Z')""",
            {| id = string id; pattern = pattern; category = string category; priority = priority; enabled = (if enabled then 1 else 0) |})
        |> ignore
    Persistence.initializeDatabaseOn conn
    Ledger.Persistence.createLedgerSchemaOn conn
    for payee, transferEntryId, transferAccountId in entries do
        conn.Execute(
            """INSERT INTO ledger_entries (id, account_id, date, amount, currency, payee, splits, cleared, transfer_entry_id, transfer_account_id)
               VALUES (@id, 'konto', '2026-12-01T00:00:00.0000000', '-10', 'EUR', @payee, '[]', 'Cleared', @transfer, @account)""",
            {| id = string (Guid.NewGuid()); payee = payee; transfer = transferEntryId; account = transferAccountId |})
        |> ignore
    conn

let private precedencesOn (conn: SqliteConnection) : Set<string * string> =
    conn.Query<Persistence.Rules.RulePrecedenceRow>("SELECT winner_rule_id, loser_rule_id FROM rule_precedence")
    |> Seq.map (fun row -> row.winner_rule_id, row.loser_rule_id)
    |> Set.ofSeq

let private pair (RuleId winner) (RuleId loser) = string winner, string loser

[<Tests>]
let tests =
    let garden, food, rent = Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()
    let ruleId () = RuleId (Guid.NewGuid())
    testList "Umstieg von der Priorität auf den Vorrang" [
        testCase "die bisher höhere Regel gewinnt gegen jede, mit der sie eine Buchung teilt, sonst entsteht kein Vorrang" <| fun () ->
            let market, builder, builderTwin, landlord, off = ruleId (), ruleId (), ruleId (), ruleId (), ruleId ()
            use conn =
                formerDatabase
                    [ market, "markt", food, 3, true
                      builder, "baumarkt", garden, 7, true
                      builderTwin, "baumarkt nord", garden, 1, true
                      landlord, "vermieter", rent, 9, true
                      off, "nord", rent, 10, false ]
                    // Nur Überträge passen auf „vermieter“ und „markt“, einer davon ohne Gegenbuchung: sie zählen nicht.
                    [ "Baumarkt Nord", null, null
                      "Vermieter", null, null
                      "Vermieter Markt", string (Guid.NewGuid()), null
                      "Vermieter Markt", null, string (Guid.NewGuid()) ]

            Expect.equal (seedPrecedenceOn conn at) (Some 2) "zwei Paare"
            Expect.equal (precedencesOn conn) (Set.ofList [ pair builder market; pair market builderTwin ]) "nach der bisherigen Reihenfolge"

        testCase "bei gleicher Priorität gewinnt die zuerst gespeicherte Regel, wie bisher" <| fun () ->
            let first, second = ruleId (), ruleId ()
            use conn = formerDatabase [ first, "markt", food, 5, true; second, "baumarkt", garden, 5, true ] [ "Baumarkt", null, null ]
            seedPrecedenceOn conn at |> ignore
            Expect.equal (precedencesOn conn) (Set.ofList [ pair first second ]) "die erste"

        testCase "ein zweiter Start ändert nichts, auch wenn es inzwischen anders entschieden ist" <| fun () ->
            let first, second = ruleId (), ruleId ()
            use conn = formerDatabase [ first, "markt", food, 5, true; second, "baumarkt", garden, 4, true ] [ "Baumarkt", null, null ]
            Expect.equal (seedPrecedenceOn conn at) (Some 1) "erster Start"
            use tx = conn.BeginTransaction()
            Persistence.Rules.writePrecedenceOn conn tx { Winner = second; Loser = first }
            tx.Commit()

            Persistence.initializeDatabaseOn conn
            Expect.isNone (seedPrecedenceOn conn (at.AddDays 1.0)) "zweiter Start ohne Lauf"
            Expect.equal (precedencesOn conn) (Set.ofList [ pair second first ]) "Romans Entscheidung bleibt"

        testCase "bestehende Regeln haben keinen Betrag und behalten ihre Priorität" <| fun () ->
            let id = ruleId ()
            use conn = formerDatabase [ id, "markt", food, 42, true ] []
            seedPrecedenceOn conn at |> ignore
            Expect.equal (conn.ExecuteScalar<int64> "SELECT COUNT(*) FROM rules WHERE amount_milliunits IS NULL") 1L "ohne Betrag"
            Expect.equal (conn.ExecuteScalar<int64> "SELECT priority FROM rules") 42L "Priorität unverändert"

        testCase "eine kaputte Regel hält den Umstieg nicht auf, sie bekommt keinen Vorrang" <| fun () ->
            let first, broken, second = ruleId (), ruleId (), ruleId ()
            use conn =
                formerDatabase
                    [ first, "markt", food, 5, true; broken, "(", rent, 4, true; second, "baumarkt", garden, 3, true ]
                    [ "Baumarkt (Nord)", null, null ]
            conn.Execute("UPDATE rules SET pattern_type = 'Regex' WHERE pattern = '('") |> ignore
            Expect.equal (seedPrecedenceOn conn at) (Some 1) "ein Paar"
            Expect.equal (precedencesOn conn) (Set.ofList [ pair first second ]) "ohne die kaputte"

        testCase "die Datenbank lässt je Paar nur eine Richtung zu" <| fun () ->
            use conn = formerDatabase [] []
            let insert winner loser =
                conn.Execute("INSERT INTO rule_precedence VALUES (@winner, @loser)", {| winner = winner; loser = loser |}) |> ignore
            insert "a" "b"
            Expect.throwsT<SqliteException> (fun () -> insert "b" "a") "Gegenrichtung"
    ]
