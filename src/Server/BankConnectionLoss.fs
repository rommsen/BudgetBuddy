/// Der Verlust der Comdirect-Verbindung als Zustand (banking-import-r9tfx, ADR 0083): wann sie verloren ging, wann BB es
/// gemeldet hat und wann es erledigt war. Der Grund steht nur im Log. Die Nachricht daraus schickt `Server.NotificationWorker`.
module Server.BankConnectionLoss

open System
open System.Globalization
open System.Threading.Tasks
open Microsoft.Data.Sqlite
open Dapper

/// Ein Verlust, der weder erledigt noch gemeldet ist.
type OpenLoss = { Id: Guid; LostAt: DateTime }

/// Legt die Tabelle an. Der Index lässt höchstens einen offenen Verlust zu.
let createSchemaOn (conn: SqliteConnection) : unit =
    conn.Execute(
        """CREATE TABLE IF NOT EXISTS bank_connection_losses (
               loss_id     TEXT NOT NULL PRIMARY KEY,
               lost_at     TEXT NOT NULL,
               notified_at TEXT,
               resolved_at TEXT
           );
           CREATE UNIQUE INDEX IF NOT EXISTS idx_bank_connection_losses_open
               ON bank_connection_losses ((resolved_at IS NULL)) WHERE resolved_at IS NULL"""
    )
    |> ignore

let private timeText (time: DateTime) = time.ToString ("o", CultureInfo.InvariantCulture)

/// Merkt einen Verlust vor. Ist schon einer offen, ändert sich nichts.
let recordOn (conn: SqliteConnection) (now: DateTime) : unit =
    conn.Execute (
        "INSERT INTO bank_connection_losses (loss_id, lost_at) VALUES (@id, @at) ON CONFLICT DO NOTHING",
        {| id = string (Guid.NewGuid ()); at = timeText now |}
    )
    |> ignore

/// Erledigt den offenen Verlust, falls es einen gibt.
let resolveOn (conn: SqliteConnection) (now: DateTime) : unit =
    conn.Execute ("UPDATE bank_connection_losses SET resolved_at = @at WHERE resolved_at IS NULL", {| at = timeText now |}) |> ignore

[<CLIMutable>]
type private LossRow = { loss_id: string; lost_at: string }

/// Der offene Verlust, den BB noch nicht gemeldet hat.
let loadUnreportedOn (conn: SqliteConnection) : OpenLoss option =
    conn.Query<LossRow> "SELECT loss_id, lost_at FROM bank_connection_losses WHERE resolved_at IS NULL AND notified_at IS NULL"
    |> Seq.tryHead
    |> Option.map (fun row ->
        { Id = Guid.Parse row.loss_id
          LostAt = DateTime.Parse (row.lost_at, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind) })

/// Ist dieser Verlust noch offen?
let isOpenOn (conn: SqliteConnection) (loss: OpenLoss) : bool =
    conn.ExecuteScalar<int> ("SELECT COUNT(*) FROM bank_connection_losses WHERE loss_id = @id AND resolved_at IS NULL", {| id = string loss.Id |}) = 1

/// Trägt ein, wann BB den Verlust gemeldet hat.
let markNotifiedOn (conn: SqliteConnection) (now: DateTime) (loss: Guid) : unit =
    conn.Execute (
        "UPDATE bank_connection_losses SET notified_at = @at WHERE loss_id = @id AND notified_at IS NULL",
        {| id = string loss; at = timeText now |}
    )
    |> ignore

/// Schreibt Verluste und ihr Ende nacheinander im Hintergrund. Die Aufrufer halten das Bank-Gate: Sie warten nie auf die
/// Datenbank, und ein Fehler steht nur im Log. Die Reihenfolge bleibt, sonst stünde ein erledigter Verlust wieder offen da.
type LossLog(connect: unit -> SqliteConnection, utcNow: unit -> DateTime, log: string -> unit) =
    let queue =
        MailboxProcessor<unit -> unit>.Start (fun inbox ->
            async {
                while true do
                    let! write = inbox.Receive ()
                    write ()
            })

    let enqueue (failed: string) (write: SqliteConnection -> DateTime -> unit) =
        let now = utcNow ()
        queue.Post (fun () ->
            try
                use conn = connect ()
                write conn now
            with ex -> log $"{failed}: {Persistence.errorName ex}")

    /// Der Grund trägt Status und `error`-Code, nie Tokens.
    member _.Lost (reason: string) : unit =
        log $"Bankverbindung verloren: {reason}"
        enqueue "Verlust der Bankverbindung nicht vorgemerkt" recordOn

    /// Die Verbindung steht wieder, oder Roman hat sie getrennt.
    member _.Resolved () : unit = enqueue "Verlust der Bankverbindung nicht als erledigt eingetragen" resolveOn

    /// Fertig, sobald alles bis hierher geschrieben ist.
    member _.Written () : Task =
        let written = TaskCompletionSource TaskCreationOptions.RunContinuationsAsynchronously
        queue.Post written.SetResult
        written.Task

/// Der des laufenden Servers.
let live = LossLog (Persistence.getConnection, (fun () -> DateTime.UtcNow), eprintfn "%s")
