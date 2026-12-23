/// Die Tabelle `users` (Context `infrastructure`, ADR 0121): Schema mit Saat, Lesen, Anlegen und Umbenennen. Einen Nutzer
/// löscht BB nicht, Ereignisse verweisen auf seine Id.
module Server.UserStore

open System
open Microsoft.Data.Sqlite
open Dapper
open Shared.Domain
open Server.Users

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

[<CLIMutable>]
type private UserRow = { user_id: string; name: string }

let private loadUsersIn (conn: SqliteConnection) (tx: SqliteTransaction) : User list =
    conn.Query<UserRow>("SELECT user_id, name FROM users ORDER BY position, name", transaction = tx)
    |> Seq.map (fun row -> ({ Id = UserId (Guid.Parse row.user_id); Name = row.name }: User))
    |> List.ofSeq

/// Alle Nutzer in ihrer Reihenfolge.
let loadUsersOn (conn: SqliteConnection) : User list = loadUsersIn conn null

/// Die heutigen Namen, für Historie und Herkunft.
let loadUserNamesOn (conn: SqliteConnection) : UserNames = loadUsersOn conn |> userNames

/// Wie `loadUserNamesOn`, auf der Datenbank der Anwendung.
let loadUserNames () : Async<UserNames> =
    async {
        use conn = Persistence.getConnection ()
        return loadUserNamesOn conn
    }

let usersUnreadableText = "Die Nutzer lassen sich nicht lesen. Der Grund steht im Server-Log."
let userNotSavedText = "Nicht gespeichert. Der Grund steht im Server-Log."
let userUnknownText = "Diesen Nutzer gibt es nicht."

/// Führt `work` auf einer eigenen Verbindung aus. Eine Ausnahme geht ins Server-Log und wird zu `failed`.
let private onDatabase (connect: unit -> SqliteConnection) (what: string) (failed: 'E) (work: SqliteConnection -> Result<'T, 'E>) =
    async {
        try
            use conn = connect ()
            return work conn
        with ex ->
            eprintfn "%s gescheitert: %s" what ex.Message
            return Error failed
    }

/// Führt Prüfen und Schreiben in einer Transaktion aus (`BEGIN IMMEDIATE`): Ein zweites Gerät liest die Namen erst nach
/// dem Ende der ersten, so bleibt ein Name eindeutig. Bei `Error` ist nichts geschrieben.
let private inTransaction (conn: SqliteConnection) (work: SqliteTransaction -> Result<'T, 'E>) : Result<'T, 'E> =
    if conn.State <> Data.ConnectionState.Open then conn.Open ()
    use tx = conn.BeginTransaction ()
    let result = work tx
    if Result.isOk result then tx.Commit ()
    result

let getUsersWith (connect: unit -> SqliteConnection) : Async<Result<User list, string>> =
    onDatabase connect "Nutzer lesen" usersUnreadableText (loadUsersOn >> Ok)

/// Legt einen Nutzer am Ende der Reihenfolge an. Den Namen prüft `Validation.validateUserName`.
let addUserWith (connect: unit -> SqliteConnection) (newId: unit -> Guid) (name: string) : Async<Result<UserId, string list>> =
    onDatabase connect "Nutzer anlegen" [ userNotSavedText ] (fun conn -> inTransaction conn (fun tx ->
        let others = loadUsersIn conn tx |> List.map (fun user -> user.Name)
        Server.Validation.validateUserName others name
        |> Result.map (fun valid ->
            let id = UserId (newId ())
            conn.Execute(
                """INSERT INTO users (user_id, name, position)
                   VALUES (@id, @name, (SELECT COALESCE(MAX(position), -1) + 1 FROM users))""",
                {| id = userIdText id; name = valid |},
                tx
            )
            |> ignore
            id)))

/// Benennt einen Nutzer um. Unbekannter Nutzer und ungültiger Name kommen gemeinsam zurück.
let renameUserWith (connect: unit -> SqliteConnection) (id: UserId) (name: string) : Async<Result<unit, string list>> =
    onDatabase connect "Nutzer umbenennen" [ userNotSavedText ] (fun conn -> inTransaction conn (fun tx ->
        let same, others = loadUsersIn conn tx |> List.partition (fun user -> user.Id = id)
        let unknown = if same.IsEmpty then [ userUnknownText ] else []
        match unknown, Server.Validation.validateUserName (others |> List.map (fun user -> user.Name)) name with
        | [], Ok valid ->
            conn.Execute("UPDATE users SET name = @name WHERE user_id = @id", {| id = userIdText id; name = valid |}, tx) |> ignore
            Ok ()
        | _, Ok _ -> Error unknown
        | _, Error errors -> Error (unknown @ errors)))
