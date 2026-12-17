/// Die Tabellen der Steckbriefe (Context `factsheets`, ADR 0116, factsheets-bzan0): Steckbriefe, Personen und die
/// Markierung „Keiner nötig“ (factsheets-aa7y2) als Zustand (ADR 0083, kein Ereignis). Der Kontext liest BBs
/// Kategorienliste und die Targets aus `budgeting`, schreibt aber nur in seine eigenen Tabellen `factsheets`,
/// `factsheet_persons` und `factsheet_not_needed`.
module Server.Factsheets.Persistence

open System
open System.Globalization
open Microsoft.Data.Sqlite
open Dapper
open Shared.Factsheets

module Core = global.Persistence

/// Legt `factsheets`, `factsheet_persons` und `factsheet_not_needed` an. Wiederholbar.
let createSchemaOn (conn: SqliteConnection) : unit =
    conn.Execute(
        """CREATE TABLE IF NOT EXISTS factsheets (
               factsheet_id     TEXT    NOT NULL PRIMARY KEY,
               category_id      TEXT    NOT NULL,
               kind             TEXT    NOT NULL,
               state            TEXT    NOT NULL,
               provider         TEXT,
               customer_number  TEXT,
               runs_until       TEXT,
               renews_months    INTEGER,
               notice_count     INTEGER,
               notice_unit      TEXT,
               portal_url       TEXT,
               cancellation_url TEXT,
               documents_url    TEXT,
               note             TEXT,
               person_id        TEXT,
               created_at       TEXT    NOT NULL,
               changed_at       TEXT    NOT NULL
           );
           CREATE INDEX IF NOT EXISTS idx_factsheets_category ON factsheets (category_id);
           CREATE TABLE IF NOT EXISTS factsheet_persons (
               person_id TEXT    NOT NULL PRIMARY KEY,
               name      TEXT    NOT NULL,
               position  INTEGER NOT NULL
           );
           CREATE TABLE IF NOT EXISTS factsheet_not_needed (
               category_id TEXT NOT NULL PRIMARY KEY,
               marked_at   TEXT NOT NULL
           )"""
    )
    |> ignore
    // factsheets-kc3gf: `documents_url` für Datenbanken von vor dem Unterlagen-Link. SQLite kennt kein
    // „ADD COLUMN IF NOT EXISTS“; neue Datenbanken haben die Spalte schon aus dem CREATE TABLE.
    try
        conn.Execute("ALTER TABLE factsheets ADD COLUMN documents_url TEXT") |> ignore
    with :? SqliteException as ex when ex.Message.Contains("duplicate column name") ->
        ()

/// `createSchemaOn` auf der Datenbank der Anwendung, beim Start (`Program.fs`).
let initializeFactsheetsSchema () =
    use conn = Core.getConnection ()
    createSchemaOn conn

// ============================================
// Abbildung
// ============================================

let private kindText (kind: FactsheetKind) =
    match kind with
    | Insurance -> "insurance"
    | Subscription -> "subscription"
    | OtherContract -> "other_contract"
    | Free -> "free"

let private kindOfText (text: string) =
    match text with
    | "insurance" -> Insurance
    | "subscription" -> Subscription
    | "other_contract" -> OtherContract
    | "free" -> Free
    | other -> failwithf "Unbekannte Art eines Steckbriefs: %s" other

let private stateText (state: FactsheetState) =
    match state with
    | Running -> "running"
    | Cancelled -> "cancelled"
    | Ended -> "ended"

let private stateOfText (text: string) =
    match text with
    | "running" -> Running
    | "cancelled" -> Cancelled
    | "ended" -> Ended
    | other -> failwithf "Unbekannter Zustand eines Steckbriefs: %s" other

let private unitText (unit: NoticeUnit) =
    match unit with
    | NoticeDays -> "days"
    | NoticeWeeks -> "weeks"
    | NoticeMonths -> "months"

let private unitOfText (text: string) =
    match text with
    | "days" -> NoticeDays
    | "weeks" -> NoticeWeeks
    | "months" -> NoticeMonths
    | other -> failwithf "Unbekannte Einheit einer Kündigungsfrist: %s" other

let private dayText (date: DateTime) = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)

let private dayOfText (text: string) =
    DateTime.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture)

let private instantText (at: DateTime) = at.ToString("o", CultureInfo.InvariantCulture)

let private instantOfText (text: string) =
    DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)

[<CLIMutable>]
type private FactsheetRow = {
    factsheet_id: string
    category_id: string
    kind: string
    state: string
    provider: string option
    customer_number: string option
    runs_until: string option
    renews_months: int64 option
    notice_count: int64 option
    notice_unit: string option
    portal_url: string option
    cancellation_url: string option
    documents_url: string option
    note: string option
    person_id: string option
    created_at: string
    changed_at: string
}

let private factsheetOfRow (r: FactsheetRow) : Factsheet =
    { Id = Guid.Parse r.factsheet_id
      CategoryId = Guid.Parse r.category_id
      Kind = kindOfText r.kind
      State = stateOfText r.state
      Provider = r.provider
      CustomerNumber = r.customer_number
      RunsUntil = r.runs_until |> Option.map dayOfText
      RenewsByMonths = r.renews_months |> Option.map int
      NoticePeriod =
        match r.notice_count, r.notice_unit with
        | Some count, Some unit -> Some { Count = int count; Unit = unitOfText unit }
        | _ -> None
      PortalUrl = r.portal_url
      CancellationUrl = r.cancellation_url
      DocumentsUrl = r.documents_url
      Note = r.note
      PersonId = r.person_id |> Option.map Guid.Parse
      CreatedAt = instantOfText r.created_at
      ChangedAt = instantOfText r.changed_at }

/// Die Parameter eines Steckbriefs. Dapper bindet keine F#-Optionen in anonymen Records, leere Felder gehen als `null`.
let private factsheetParameters (id: Guid) (save: FactsheetSave) (createdAt: DateTime) (changedAt: DateTime) =
    {| factsheet_id = string id
       category_id = string save.CategoryId
       kind = kindText save.Kind
       state = stateText save.State
       provider = Option.toObj save.Provider
       customer_number = Option.toObj save.CustomerNumber
       runs_until = save.RunsUntil |> Option.map dayText |> Option.toObj
       renews_months = save.RenewsByMonths |> Option.map int64 |> Option.toNullable
       notice_count = save.NoticePeriod |> Option.map (fun n -> int64 n.Count) |> Option.toNullable
       notice_unit = save.NoticePeriod |> Option.map (fun n -> unitText n.Unit) |> Option.toObj
       portal_url = Option.toObj save.PortalUrl
       cancellation_url = Option.toObj save.CancellationUrl
       documents_url = Option.toObj save.DocumentsUrl
       note = Option.toObj save.Note
       person_id = save.PersonId |> Option.map string |> Option.toObj
       created_at = instantText createdAt
       changed_at = instantText changedAt |}

// ============================================
// Steckbriefe
// ============================================

/// Alle Steckbriefe.
let loadFactsheetsOn (conn: SqliteConnection) : Factsheet list =
    conn.Query<FactsheetRow>(
        """SELECT factsheet_id, category_id, kind, state, provider, customer_number, runs_until, renews_months, notice_count,
                  notice_unit, portal_url, cancellation_url, documents_url, note, person_id, created_at, changed_at
           FROM factsheets"""
    )
    |> Seq.map factsheetOfRow
    |> List.ofSeq

/// Ein Steckbrief, `None`, wenn es ihn nicht gibt.
let tryLoadFactsheetOn (conn: SqliteConnection) (id: Guid) : Factsheet option =
    conn.Query<FactsheetRow>(
        """SELECT factsheet_id, category_id, kind, state, provider, customer_number, runs_until, renews_months, notice_count,
                  notice_unit, portal_url, cancellation_url, documents_url, note, person_id, created_at, changed_at
           FROM factsheets WHERE factsheet_id = @id""",
        {| id = string id |}
    )
    |> Seq.tryHead
    |> Option.map factsheetOfRow

/// Legt einen Steckbrief in der Transaktion `tx` an, Anlage- und Änderungszeitpunkt sind `at`.
let insertFactsheetOn (conn: SqliteConnection) (tx: SqliteTransaction) (id: Guid) (save: FactsheetSave) (at: DateTime) : unit =
    conn.Execute(
        """INSERT INTO factsheets (factsheet_id, category_id, kind, state, provider, customer_number, runs_until, renews_months, notice_count,
                  notice_unit, portal_url, cancellation_url, documents_url, note, person_id, created_at, changed_at)
           VALUES (@factsheet_id, @category_id, @kind, @state, @provider,
             @customer_number, @runs_until, @renews_months, @notice_count, @notice_unit, @portal_url, @cancellation_url,
             @documents_url, @note, @person_id, @created_at, @changed_at)""",
        factsheetParameters id save at at,
        tx
    )
    |> ignore

/// Ersetzt in der Transaktion `tx` alle Felder eines Steckbriefs, der Anlagezeitpunkt bleibt. `false`, wenn es ihn
/// nicht gibt.
let updateFactsheetOn (conn: SqliteConnection) (tx: SqliteTransaction) (id: Guid) (save: FactsheetSave) (at: DateTime) : bool =
    conn.Execute(
        """UPDATE factsheets SET category_id = @category_id, kind = @kind, state = @state, provider = @provider,
               customer_number = @customer_number, runs_until = @runs_until, renews_months = @renews_months,
               notice_count = @notice_count, notice_unit = @notice_unit, portal_url = @portal_url,
               cancellation_url = @cancellation_url, documents_url = @documents_url, note = @note, person_id = @person_id, changed_at = @changed_at
           WHERE factsheet_id = @factsheet_id""",
        factsheetParameters id save at at,
        tx
    ) = 1

/// Löscht einen Steckbrief. `false`, wenn es ihn nicht gibt.
let deleteFactsheetOn (conn: SqliteConnection) (id: Guid) : bool =
    conn.Execute("DELETE FROM factsheets WHERE factsheet_id = @id", {| id = string id |}) = 1

/// Wie viele Steckbriefe auf die Person zeigen.
let countFactsheetsOfPersonOn (conn: SqliteConnection) (personId: Guid) : int =
    conn.ExecuteScalar<int64>("SELECT COUNT(*) FROM factsheets WHERE person_id = @id", {| id = string personId |}) |> int

// ============================================
// Personen
// ============================================

[<CLIMutable>]
type private PersonRow = { person_id: string; name: string; position: int64 }

/// Alle Personen in ihrer Reihenfolge.
let loadPersonsOn (conn: SqliteConnection) : Person list =
    conn.Query<PersonRow>("SELECT person_id, name, position FROM factsheet_persons ORDER BY position, name")
    |> Seq.map (fun r -> { Id = Guid.Parse r.person_id; Name = r.name; Position = int r.position })
    |> List.ofSeq

/// Die Ids aller Personen, gelesen in der Transaktion `tx`.
let personIdsOn (conn: SqliteConnection) (tx: SqliteTransaction) : Set<Guid> =
    conn.Query<string>("SELECT person_id FROM factsheet_persons", transaction = tx)
    |> Seq.map Guid.Parse
    |> Set.ofSeq

/// Legt eine Person am Ende der Reihenfolge an.
let insertPersonOn (conn: SqliteConnection) (id: Guid) (name: string) : unit =
    conn.Execute(
        """INSERT INTO factsheet_persons (person_id, name, position)
           VALUES (@id, @name, (SELECT COALESCE(MAX(position), -1) + 1 FROM factsheet_persons))""",
        {| id = string id; name = name |}
    )
    |> ignore

/// Benennt eine Person um. `false`, wenn es sie nicht gibt.
let renamePersonOn (conn: SqliteConnection) (id: Guid) (name: string) : bool =
    conn.Execute("UPDATE factsheet_persons SET name = @name WHERE person_id = @id", {| id = string id; name = name |}) = 1

/// Löscht eine Person in einer Anweisung, nur wenn kein Steckbrief auf sie zeigt. `false`, wenn es sie nicht gibt oder
/// noch ein Steckbrief auf sie zeigt.
let deleteUnusedPersonOn (conn: SqliteConnection) (id: Guid) : bool =
    conn.Execute(
        """DELETE FROM factsheet_persons
           WHERE person_id = @id AND NOT EXISTS (SELECT 1 FROM factsheets WHERE person_id = @id)""",
        {| id = string id |}
    ) = 1

// ============================================
// „Keiner nötig“ (factsheets-aa7y2)
// ============================================

/// Die Ids der als „Keiner nötig“ markierten Kategorien.
let loadNoFactsheetNeededOn (conn: SqliteConnection) : Set<Guid> =
    conn.Query<string>("SELECT category_id FROM factsheet_not_needed")
    |> Seq.map Guid.Parse
    |> Set.ofSeq

/// Markiert eine Kategorie als „Keiner nötig“. Ist sie schon markiert, bleibt der erste Zeitpunkt.
let markNoFactsheetNeededOn (conn: SqliteConnection) (categoryId: Guid) (at: DateTime) : unit =
    conn.Execute(
        "INSERT OR IGNORE INTO factsheet_not_needed (category_id, marked_at) VALUES (@id, @at)",
        {| id = string categoryId; at = instantText at |}
    )
    |> ignore

/// Hebt die Markierung „Keiner nötig“ einer Kategorie in der Transaktion `tx` auf (`null` ohne Transaktion), auch beim
/// Speichern eines Steckbriefs an der Kategorie. Ohne Markierung geschieht nichts.
let unmarkNoFactsheetNeededOn (conn: SqliteConnection) (tx: SqliteTransaction) (categoryId: Guid) : unit =
    conn.Execute("DELETE FROM factsheet_not_needed WHERE category_id = @id", {| id = string categoryId |}, tx) |> ignore
