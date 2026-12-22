/// Die Nutzer von BudgetBuddy und der Urheber einer Entscheidung (Context `infrastructure`). Nutzer sind Zustand
/// (ADR 0083): Tabelle `users`, ohne Anmeldung, Rechte und Passwort. Ereignisse tragen nur die Id (`events.actor_ref`).
module Server.Users

open System
open Microsoft.Data.Sqlite
open Dapper
open Shared.Domain

/// Romans feste Id. Sie steht in gespeicherten Ereignissen und ändert sich nie. Ereignisse `UserInBb` ohne
/// `actor_ref` (vor infrastructure-dt2ta) lesen sich als Roman.
let romanUserId = UserId (Guid.Parse "b412cbb3-71d9-42f3-b056-27f65f6c3ca5")

/// Lenas feste Id. Sie ändert sich nie.
let lenaUserId = UserId (Guid.Parse "3b47f286-bb2c-4168-9c40-9094c6c9392b")

/// Wer wann entschieden hat. Jeder Befehl, der eine Entscheidung als Ereignis festhält, bekommt sie als Parameter.
type Decision = {
    /// Der Zeitpunkt in UTC.
    At: DateTime
    User: UserId
}

/// Die Nutzer-Id als Text für `users.user_id` und `events.actor_ref` (Format `D`).
let userIdText (UserId id) : string = id.ToString "D"

/// Legt `users` an und sät Roman und Lena. Wiederholbar: eine vorhandene Zeile bleibt, wie sie ist, eine Umbenennung
/// übersteht damit den Neustart.
let createSchemaOn (conn: SqliteConnection) : unit =
    conn.Execute(
        """CREATE TABLE IF NOT EXISTS users (
               user_id  TEXT    NOT NULL PRIMARY KEY,
               name     TEXT    NOT NULL,
               position INTEGER NOT NULL
           )"""
    )
    |> ignore
    conn.Execute(
        """INSERT INTO users (user_id, name, position)
           VALUES (@roman, 'Roman', 0), (@lena, 'Lena', 1)
           ON CONFLICT(user_id) DO NOTHING""",
        {| roman = userIdText romanUserId; lena = userIdText lenaUserId |}
    )
    |> ignore

/// `createSchemaOn` auf der Datenbank der Anwendung, beim Start (`Program.fs`).
let initializeUsersSchema () =
    use conn = Persistence.getConnection ()
    createSchemaOn conn
