/// Die Budget-Ereignisse in `events` lesen und schreiben (Context `budgeting`, ADR 0083, ADR 0084,
/// budgeting-hyn77). Entscheidungen (Zuweisen, Verschieben, Targets anwenden), Pausen und ihre
/// Rückschreib-Ergebnisse liegen im Monats-Stream, Übernahme und Änderungen der Targets (samt Altbestand mit
/// Schritt-Ergebnissen) im Target-Stream der Kategorie. Jeder Leser filtert auf `context = 'budgeting'` und sortiert fachlich
/// (`occurred_at`, `stream_version`), nie nach `position`. Ein unbekannter Ereignistyp im Kontext wird
/// gemeldet, nicht übersprungen.
module Budgeting.Persistence

open System
open System.Globalization
open Microsoft.Data.Sqlite
open Dapper
open Shared.Budgeting
open Server.Budgeting.Domain
open Budgeting.Events

module Core = global.Persistence

type private StoredEventRow = EventStore.StoredEventRow

/// Eine Zeile einer festgehaltenen Entscheidung. Beträge in Milliunits.
type Movement = {
    /// Die `lineId` der Zeile.
    Id: Guid
    /// Die `event_id` des Entscheidungsereignisses.
    ApplicationId: Guid
    OccurredAt: DateTime
    Origin: MovementOrigin
    /// "YYYY-MM-01".
    Month: string
    CategoryId: Guid
    CategoryName: string
    OldAssigned: int64
    NewAssigned: int64
}

/// Eine Zeile mit ihrem jüngsten Ergebnis (`None`, solange keines angehängt ist).
type MovementState = {
    Movement: Movement
    Latest: LineOutcome option
}

/// Entfernt `category_month_activity` (bis budgeting-k5q2w YNABs Aktivität je Monat, abgeleiteter Zustand), nur
/// wenn sie noch da ist: ein DROP sperrt auch ohne Tabelle das Schema für alle Verbindungen. Wiederholbar.
let dropMonthActivityOn (conn: SqliteConnection) : unit =
    let leftover =
        conn.ExecuteScalar<int64>("SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'category_month_activity'")
    if leftover > 0L then
        conn.Execute("DROP TABLE IF EXISTS category_month_activity") |> ignore

/// Entfernt `underfunded_comparisons` (bis budgeting-hbhzf die Abweichungsliste der Parallelrechnung, vorläufiger
/// Zustand), nur wenn sie noch da ist, aus demselben Grund wie `dropMonthActivityOn`. Wiederholbar.
let dropUnderfundedComparisonsOn (conn: SqliteConnection) : unit =
    let leftover =
        conn.ExecuteScalar<int64>("SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'underfunded_comparisons'")
    if leftover > 0L then
        conn.Execute("DROP TABLE IF EXISTS underfunded_comparisons") |> ignore

// ============================================
// Leiste Monatserster ausgeblendet (budgeting-m3x7f)
// ============================================

/// Für welche Monate die Leiste Monatserster ausgeblendet ist. Zustand, kein Ereignis (ADR 0083): Ausblenden bewegt
/// kein Geld und entscheidet nichts über Geld. Eine eigene kleine Tabelle statt eines Settings-Schlüssels, weil der
/// Zustand je Monat gilt: ein Ausblenden im kommenden Monat nimmt das im laufenden nicht weg. Wiederholbar.
let createMonthStartHiddenSchemaOn (conn: SqliteConnection) : unit =
    conn.Execute(
        """CREATE TABLE IF NOT EXISTS budget_month_start_hidden (
               month     TEXT NOT NULL PRIMARY KEY,
               hidden_at TEXT NOT NULL
           )"""
    )
    |> ignore

/// Blendet die Leiste für den Monat ("YYYY-MM-01") aus. Ein zweites Ausblenden ändert nichts, der erste Zeitpunkt bleibt.
let hideMonthStartOn (conn: SqliteConnection) (month: string) (at: DateTime) : unit =
    conn.Execute(
        "INSERT OR IGNORE INTO budget_month_start_hidden (month, hidden_at) VALUES (@month, @at)",
        {| month = month; at = at.ToString("o", CultureInfo.InvariantCulture) |}
    )
    |> ignore

/// Die Monate ab `fromMonth` ("YYYY-MM-01", einschließlich), für die die Leiste ausgeblendet ist, aufsteigend. Ältere
/// Monate braucht die Seite nicht: dort steht die Leiste nie.
let loadMonthStartHiddenOn (conn: SqliteConnection) (fromMonth: string) : string list =
    conn.Query<string>(
        "SELECT month FROM budget_month_start_hidden WHERE month >= @fromMonth ORDER BY month",
        {| fromMonth = fromMonth |}
    )
    |> List.ofSeq

// ============================================
// Kategorie deaktivieren und eigene Reihenfolge (budgeting-sn2sn, ADR 0088 Punkte 2 und 3)
// ============================================

/// BBs eigener Zustand je Kategorie: deaktiviert und die Stelle in BBs Reihenfolge ihrer Gruppe. Zustand, kein
/// Ereignis (ADR 0083, ADR 0088): beides bewegt kein Geld. Eine eigene Tabelle neben dem Kategorie-Spiegel
/// (`ledger_categories`), damit der Spiegel sie nie überschreibt. `group_id` und `position` gehören zusammen und
/// fehlen, solange die Kategorie nie umsortiert wurde. Wiederholbar.
let createCategoryLayoutSchemaOn (conn: SqliteConnection) : unit =
    conn.Execute(
        """CREATE TABLE IF NOT EXISTS budget_category_layout (
               category_id TEXT    NOT NULL PRIMARY KEY,
               deactivated INTEGER NOT NULL DEFAULT 0,
               group_id    TEXT,
               position    INTEGER,
               updated_at  TEXT    NOT NULL
           )"""
    )
    |> ignore
    // Deaktivierte Kategoriegruppen (budgeting-nyx75, Nachtrag ADR 0088 vom 2026-11-20): eigener Zustand je Gruppe,
    // nicht als Flag an jeder Kategorie. Der Kategorie-Spiegel berührt die Tabelle nie.
    conn.Execute(
        """CREATE TABLE IF NOT EXISTS budget_category_group_layout (
               group_id    TEXT    NOT NULL PRIMARY KEY,
               deactivated INTEGER NOT NULL DEFAULT 0,
               updated_at  TEXT    NOT NULL
           )"""
    )
    |> ignore

/// Führt `write` in einer eigenen Transaktion auf `conn` aus.
let private inOwnTransaction (conn: SqliteConnection) (write: SqliteTransaction -> unit) : unit =
    if conn.State <> Data.ConnectionState.Open then
        conn.Open()
    use tx = conn.BeginTransaction()
    write tx
    tx.Commit()

/// Deaktiviert (`active = false`) oder aktiviert die Kategoriegruppe in BB (budgeting-nyx75), in der Transaktion `tx`
/// des Aufrufers (das Umschalten auf „ohne YNAB“ schreibt so alles in einer Transaktion, ynab-sync-f21nv). Der eigene
/// Zustand ihrer Kategorien und BBs Reihenfolge bleiben unberührt, Aktivieren bringt so den Stand davor zurück.
let setCategoryGroupActiveInTransaction
    (conn: SqliteConnection)
    (tx: SqliteTransaction)
    (groupId: Guid)
    (active: bool)
    (at: DateTime)
    : unit =
    conn.Execute(
        """INSERT INTO budget_category_group_layout (group_id, deactivated, updated_at)
           VALUES (@group_id, @deactivated, @at)
           ON CONFLICT(group_id) DO UPDATE SET deactivated = excluded.deactivated, updated_at = excluded.updated_at""",
        {| group_id = string groupId
           deactivated = (if active then 0 else 1)
           at = at.ToString("o", CultureInfo.InvariantCulture) |},
        tx
    )
    |> ignore

/// `setCategoryGroupActiveInTransaction` in einer eigenen Transaktion.
let setCategoryGroupActiveOn (conn: SqliteConnection) (groupId: Guid) (active: bool) (at: DateTime) : unit =
    inOwnTransaction conn (fun tx -> setCategoryGroupActiveInTransaction conn tx groupId active at)

/// Eine gemerkte Stelle: Gruppe, Kategorie, Position.
[<CLIMutable>]
type CategoryPositionRow = { group_id: string; category_id: string; position: int64 }

/// Deaktiviert (`active = false`) oder aktiviert die Kategorie, in der Transaktion `tx` des Aufrufers. Die gemerkte
/// Stelle bleibt.
let setCategoryActiveInTransaction
    (conn: SqliteConnection)
    (tx: SqliteTransaction)
    (categoryId: Guid)
    (active: bool)
    (at: DateTime)
    : unit =
    conn.Execute(
        """INSERT INTO budget_category_layout (category_id, deactivated, updated_at)
           VALUES (@category_id, @deactivated, @at)
           ON CONFLICT(category_id) DO UPDATE SET deactivated = excluded.deactivated, updated_at = excluded.updated_at""",
        {| category_id = string categoryId
           deactivated = (if active then 0 else 1)
           at = at.ToString("o", CultureInfo.InvariantCulture) |},
        tx
    )
    |> ignore

/// `setCategoryActiveInTransaction` in einer eigenen Transaktion.
let setCategoryActiveOn (conn: SqliteConnection) (categoryId: Guid) (active: bool) (at: DateTime) : unit =
    inOwnTransaction conn (fun tx -> setCategoryActiveInTransaction conn tx categoryId active at)

/// Merkt BBs Reihenfolge einer Gruppe, in einer Transaktion: jede genannte Kategorie bekommt Gruppe und Stelle,
/// eine früher in der Gruppe gemerkte, die nicht mehr genannt ist, verliert ihre Stelle. Der Zustand deaktiviert
/// bleibt.
let saveCategoryOrderOn (conn: SqliteConnection) (groupId: Guid) (categoryIds: Guid list) (at: DateTime) : unit =
    if conn.State <> Data.ConnectionState.Open then
        conn.Open()
    use tx = conn.BeginTransaction()
    let stamp = at.ToString("o", CultureInfo.InvariantCulture)
    conn.Execute(
        "UPDATE budget_category_layout SET group_id = NULL, position = NULL, updated_at = @at WHERE group_id = @group_id",
        {| group_id = string groupId; at = stamp |},
        tx
    )
    |> ignore
    categoryIds
    |> List.iteri (fun index categoryId ->
        conn.Execute(
            """INSERT INTO budget_category_layout (category_id, deactivated, group_id, position, updated_at)
               VALUES (@category_id, 0, @group_id, @position, @at)
               ON CONFLICT(category_id) DO UPDATE SET
                   group_id = excluded.group_id, position = excluded.position, updated_at = excluded.updated_at""",
            {| category_id = string categoryId; group_id = string groupId; position = int64 index; at = stamp |},
            tx
        )
        |> ignore)
    tx.Commit()

/// Liest BBs Zustand der Kategorien: die deaktivierten Kategorien und Gruppen und je Gruppe die gemerkte Reihenfolge.
let loadCategoryLayoutOn (conn: SqliteConnection) : CategoryLayout =
    let deactivated =
        conn.Query<string>("SELECT category_id FROM budget_category_layout WHERE deactivated = 1")
        |> Seq.map Guid.Parse
        |> Set.ofSeq
    let orders =
        conn.Query<CategoryPositionRow>(
            """SELECT group_id, category_id, position FROM budget_category_layout
               WHERE group_id IS NOT NULL AND position IS NOT NULL
               ORDER BY group_id, position"""
        )
        |> Seq.groupBy (fun row -> Guid.Parse row.group_id)
        |> Seq.map (fun (groupId, rows) -> groupId, rows |> Seq.map (fun row -> Guid.Parse row.category_id) |> List.ofSeq)
        |> Map.ofSeq
    let deactivatedGroups =
        conn.Query<string>("SELECT group_id FROM budget_category_group_layout WHERE deactivated = 1")
        |> Seq.map Guid.Parse
        |> Set.ofSeq
    { Deactivated = deactivated; DeactivatedGroups = deactivatedGroups; Orders = orders }

/// Die Meldung, wenn BBs Zustand der Kategorien nicht lesbar ist.
[<Literal>]
let CategoryLayoutUnreadableText = "Deaktivieren und Reihenfolge der Kategorien nicht lesbar"

/// `loadCategoryLayoutOn` über `connect`. Ein Fehler wird geloggt und zu `CategoryLayoutUnreadableText`.
let loadCategoryLayoutWith (connect: unit -> SqliteConnection) : Async<Result<CategoryLayout, string>> =
    async {
        try
            use conn = connect ()
            return Ok (loadCategoryLayoutOn conn)
        with ex ->
            eprintfn "Zustand der Kategorien lesen gescheitert: %s" ex.Message
            return Error CategoryLayoutUnreadableText
    }

/// `loadCategoryLayoutWith` auf der Datenbank der Anwendung.
let loadCategoryLayout () : Async<Result<CategoryLayout, string>> =
    loadCategoryLayoutWith Core.getConnection

/// Die angepinnten Kategorien der Übersicht (budgeting-w9yt4, ADR 0087 Punkt 14): eine geordnete Liste von
/// Kategorie-Ids. Zustand, kein Ereignis (ADR 0083): Anpinnen bewegt kein Geld. Eine eigene Tabelle, damit weder der
/// Kategorie-Spiegel noch Deaktivieren und Reihenfolge (`budget_category_layout`) sie berühren. Wiederholbar.
let createPinnedCategoriesSchemaOn (conn: SqliteConnection) : unit =
    conn.Execute(
        """CREATE TABLE IF NOT EXISTS budget_pinned_categories (
               category_id TEXT    NOT NULL PRIMARY KEY,
               position    INTEGER NOT NULL,
               updated_at  TEXT    NOT NULL
           )"""
    )
    |> ignore

/// Ersetzt die angepinnten Kategorien durch `categoryIds` in dieser Folge, in einer Transaktion.
let savePinnedCategoriesOn (conn: SqliteConnection) (categoryIds: Guid list) (at: DateTime) : unit =
    if conn.State <> Data.ConnectionState.Open then
        conn.Open()
    use tx = conn.BeginTransaction()
    let stamp = at.ToString("o", CultureInfo.InvariantCulture)
    conn.Execute("DELETE FROM budget_pinned_categories", null, tx) |> ignore
    categoryIds
    |> List.iteri (fun index categoryId ->
        conn.Execute(
            "INSERT INTO budget_pinned_categories (category_id, position, updated_at) VALUES (@category_id, @position, @at)",
            {| category_id = string categoryId; position = int64 index; at = stamp |},
            tx
        )
        |> ignore)
    tx.Commit()

/// Die angepinnten Kategorien in ihrer Folge. Auch deaktivierte, versteckte und gelöschte: ausgeblendet wird beim
/// Anzeigen, damit eine wieder aktive Kategorie an ihrem Platz steht.
let loadPinnedCategoriesOn (conn: SqliteConnection) : Guid list =
    conn.Query<string>("SELECT category_id FROM budget_pinned_categories ORDER BY position")
    |> Seq.map Guid.Parse
    |> List.ofSeq

// ============================================
// YNAB-Stand je Monat (budgeting-m5pqn, ADR 0101 Punkt 3)
// ============================================

/// Der YNAB-Stand je Monat: Zu verteilen und Zeitpunkt in `ynab_month_snapshot`, je Kategorie Name, Gruppe,
/// YNABs Zugewiesen, Aktivität und Verfügbar (Milliunits), das Goal (die Regel als JSON wie in den Target-Ereignissen)
/// und die Merkmale in `ynab_month_snapshot_categories`. Zustand, kein Ereignis (ADR 0083): eine Kopie von YNAB,
/// die das Beobachten überschreibt. Wiederholbar.
let createYnabMonthSnapshotSchemaOn (conn: SqliteConnection) : unit =
    conn.Execute(
        """CREATE TABLE IF NOT EXISTS ynab_month_snapshot (
               month          TEXT    NOT NULL PRIMARY KEY,
               to_be_budgeted INTEGER NOT NULL,
               fetched_at     TEXT    NOT NULL,
               stale          INTEGER NOT NULL DEFAULT 0
           );
           CREATE TABLE IF NOT EXISTS ynab_month_snapshot_categories (
               month       TEXT    NOT NULL,
               category_id TEXT    NOT NULL,
               name        TEXT    NOT NULL,
               group_name  TEXT    NOT NULL,
               group_id    TEXT,
               assigned    INTEGER NOT NULL,
               activity    INTEGER NOT NULL,
               available   INTEGER NOT NULL,
               goal        TEXT,
               hidden      INTEGER NOT NULL,
               deleted     INTEGER NOT NULL,
               is_internal INTEGER NOT NULL,
               PRIMARY KEY (month, category_id)
           )"""
    )
    |> ignore
    // budgeting-nyx75: die Gruppe je Kategorie für eine in BB deaktivierte Gruppe. Ein Stand von vor der Spalte liest
    // sich ohne Gruppe, bis das nächste Beobachten ihn ersetzt. SQLite kennt kein "ADD COLUMN IF NOT EXISTS".
    try
        conn.Execute("ALTER TABLE ynab_month_snapshot_categories ADD COLUMN group_id TEXT") |> ignore
    with :? SqliteException as ex when ex.Message.Contains("duplicate column name") ->
        ()
    // budgeting-ffjk9: das Merkmal „veraltet“ (ADR 0101 Punkt 6). Ein Stand von vor der Spalte gilt als nicht veraltet.
    try
        conn.Execute("ALTER TABLE ynab_month_snapshot ADD COLUMN stale INTEGER NOT NULL DEFAULT 0") |> ignore
    with :? SqliteException as ex when ex.Message.Contains("duplicate column name") ->
        ()

/// Fenster und Platzierung als YNAB-Stand (budgeting-yx51n, ADR 0101 Punkt 3): je eine Kopfzeile mit dem Zeitpunkt
/// des Lesens (`ynab_month_window`, `ynab_category_catalog`, immer `id = 1`) und die Zeilen dazu (die Monate aus
/// `GET /months`, Gruppe und Kategorie aus `GET /categories` in YNABs Folge). Zustand, kein Ereignis (ADR 0083):
/// eine Kopie von YNAB, die das Nachlesen des Rahmens überschreibt. Wiederholbar.
let createYnabFrameSchemaOn (conn: SqliteConnection) : unit =
    conn.Execute(
        """CREATE TABLE IF NOT EXISTS ynab_month_window (
               id         INTEGER NOT NULL PRIMARY KEY CHECK (id = 1),
               fetched_at TEXT    NOT NULL
           );
           CREATE TABLE IF NOT EXISTS ynab_month_window_months (
               month TEXT NOT NULL PRIMARY KEY
           );
           CREATE TABLE IF NOT EXISTS ynab_category_catalog (
               id         INTEGER NOT NULL PRIMARY KEY CHECK (id = 1),
               fetched_at TEXT    NOT NULL
           );
           CREATE TABLE IF NOT EXISTS ynab_category_catalog_placements (
               position    INTEGER NOT NULL PRIMARY KEY,
               group_id    TEXT    NOT NULL,
               category_id TEXT    NOT NULL
           )"""
    )
    |> ignore

/// Die YNAB-Referenz und der Vergleich von Vortrag und Zu verteilen (budgeting-r6c4t, ADR 0107 Punkt 3 und 5):
/// `ynab_reference_month` und `ynab_reference_month_categories` halten die nachgelesenen Monate,
/// `budget_balance_comparisons` die Vergleichszeilen (Milliunits), `ynab_reference_chain_end` das Kettenende der
/// Referenz (budgeting-f9m2x, höchstens eine Zeile). Zustand, kein Ereignis (ADR 0083). Wiederholbar.
let createYnabReferenceSchemaOn (conn: SqliteConnection) : unit =
    conn.Execute(
        """CREATE TABLE IF NOT EXISTS ynab_reference_month (
               month          TEXT    NOT NULL PRIMARY KEY,
               to_be_budgeted INTEGER NOT NULL,
               fetched_at     TEXT    NOT NULL
           );
           CREATE TABLE IF NOT EXISTS ynab_reference_month_categories (
               month       TEXT    NOT NULL,
               category_id TEXT    NOT NULL,
               name        TEXT    NOT NULL,
               group_name  TEXT    NOT NULL,
               assigned    INTEGER NOT NULL,
               activity    INTEGER NOT NULL,
               available   INTEGER NOT NULL,
               hidden      INTEGER NOT NULL,
               deleted     INTEGER NOT NULL,
               is_internal INTEGER NOT NULL,
               PRIMARY KEY (month, category_id)
           );
           CREATE TABLE IF NOT EXISTS budget_balance_comparisons (
               month       TEXT    NOT NULL,
               key         TEXT    NOT NULL,
               kind        TEXT    NOT NULL,
               value_bb    INTEGER,
               value_ynab  INTEGER,
               breakdown   TEXT    NOT NULL,
               cause       TEXT    NOT NULL,
               compared_at TEXT    NOT NULL,
               PRIMARY KEY (month, kind, key)
           );
           CREATE TABLE IF NOT EXISTS ynab_reference_chain_end (
               id        INTEGER NOT NULL PRIMARY KEY CHECK (id = 1),
               chain_end TEXT    NOT NULL
           )"""
    )
    |> ignore

/// Legt `events` (ADR 0083) an und überführt die früheren Budget-Tabellen nach `events` (budgeting-hyn77). Entfernt
/// `category_month_activity` (budgeting-k5q2w: die Ausgaben der Periode kommen aus dem Kassenbuch) und
/// `underfunded_comparisons` (budgeting-hbhzf: BB rechnet den Fehlbetrag selbst, die Parallelrechnung entfällt),
/// beides abgeleiteter Zustand ohne Geldentscheidung. Legt `budget_month_start_hidden` an (budgeting-m3x7f) und
/// `budget_category_layout` (budgeting-sn2sn) und `budget_pinned_categories` (budgeting-w9yt4).
/// Wiederholbar. Läuft beim Start hinter `Ledger.Persistence.initializeLedgerSchema`. Bricht die Migration ab, wirft der Aufruf und BB startet nicht.
let initializeBudgetingSchemaOn (conn: SqliteConnection) =
    EventStore.createSchemaOn conn
    createMonthStartHiddenSchemaOn conn
    createCategoryLayoutSchemaOn conn
    createPinnedCategoriesSchemaOn conn
    createYnabMonthSnapshotSchemaOn conn
    createYnabFrameSchemaOn conn
    createYnabReferenceSchemaOn conn
    // budgeting-c4t7k (ADR 0111): die Kategorienliste, einmal gefüllt aus Monat, Platzierung und `ledger_categories`.
    // Die Anlage ist hart. Die Befüllung ist bestes Bemühen: der erste Spiegel-Lauf füllt die Liste ohnehin, ein Wurf
    // darf BB nicht anhalten. Das Log nennt nur den Typnamen.
    Server.Budgeting.CategoryList.createSchemaOn conn
    try
        Server.Budgeting.CategoryList.seedOn conn
    with ex ->
        eprintfn "Kategorienliste: Befüllung beim Start übersprungen (%s)" (ex.GetType().Name)
    dropMonthActivityOn conn
    dropUnderfundedComparisonsOn conn
    Budgeting.EventMigration.migrateBudgetEventsOn conn |> ignore

/// `initializeBudgetingSchemaOn` auf der Standard-Verbindung, beim Start.
let initializeBudgetingSchema () =
    use conn = Core.getConnection ()
    initializeBudgetingSchemaOn conn

// ============================================
// Laden
// ============================================

/// Ein gelesenes Budget-Ereignis.
type RecordedBudgetEvent = {
    EventId: Guid
    StreamId: string
    StreamVersion: int64
    OccurredAt: DateTime
    Event: BudgetEvent
}

/// Alle Zeilen oder der erste Fehler, in der Reihenfolge der Eingabe.
let private collectRows (rows: Result<'T, string> list) : Result<'T list, string> =
    List.foldBack
        (fun row acc ->
            match row, acc with
            | Ok value, Ok values -> Ok (value :: values)
            | Error message, _ -> Error message
            | _, Error message -> Error message)
        rows
        (Ok [])

let private toRecordedBudgetEvent (row: StoredEventRow) : Result<RecordedBudgetEvent, string> =
    let recorded = EventStore.toRecordedEvent row
    decodePayload recorded.EventType recorded.SchemaVersion recorded.Payload
    |> Result.mapError (fun message -> $"Ereignis {recorded.EventId} in {recorded.StreamId}: {message}")
    |> Result.map (fun event ->
        { EventId = recorded.EventId
          StreamId = recorded.StreamId
          StreamVersion = recorded.StreamVersion
          OccurredAt = recorded.OccurredAt
          Event = event })

/// Welche Budget-Ereignisse ein Leser lädt.
type internal EventScope =
    /// Ein Stream, alle Typen.
    | InStream of streamId: string
    /// Mehrere Streams in einer Abfrage, alle Typen.
    | InStreams of streamIds: string list
    /// Der ganze Kontext, nur diese Typen (`Events.EventTypes`).
    | OfTypes of eventTypes: string list
    /// Der ganze Kontext, alle Typen.
    | WholeContext

/// Die Budget-Ereignisse zum Bereich, je Stream nach `stream_version`. Ein Ereignis, das sich nicht
/// lesen lässt (unbekannter Typ, kaputte Payload), wird zum `Error` mit Ereignis-Id und Stream. Ein
/// Typfilter blendet Ereignisse anderer Typen aus, auch unbekannte.
let internal loadBudgetEventsOn (conn: SqliteConnection) (scope: EventScope) : Result<RecordedBudgetEvent list, string> =
    let rows =
        match scope with
        | InStream streamId ->
            conn.Query<StoredEventRow>(
                """SELECT position, event_id, context, stream_id, stream_version, occurred_at, actor_kind,
                          actor_ref, event_type, schema_version, payload, command_id
                   FROM events
                   WHERE context = @context AND stream_id = @stream_id
                   ORDER BY stream_id, stream_version""",
                {| context = Context; stream_id = streamId |}
            )
        | InStreams streamIds ->
            conn.Query<StoredEventRow>(
                """SELECT position, event_id, context, stream_id, stream_version, occurred_at, actor_kind,
                          actor_ref, event_type, schema_version, payload, command_id
                   FROM events
                   WHERE context = @context AND stream_id IN @stream_ids
                   ORDER BY stream_id, stream_version""",
                {| context = Context; stream_ids = List.toArray streamIds |}
            )
        | OfTypes eventTypes ->
            conn.Query<StoredEventRow>(
                """SELECT position, event_id, context, stream_id, stream_version, occurred_at, actor_kind,
                          actor_ref, event_type, schema_version, payload, command_id
                   FROM events
                   WHERE context = @context AND event_type IN @event_types
                   ORDER BY stream_id, stream_version""",
                {| context = Context; event_types = List.toArray eventTypes |}
            )
        | WholeContext ->
            conn.Query<StoredEventRow>(
                """SELECT position, event_id, context, stream_id, stream_version, occurred_at, actor_kind,
                          actor_ref, event_type, schema_version, payload, command_id
                   FROM events
                   WHERE context = @context
                   ORDER BY stream_id, stream_version""",
                {| context = Context |}
            )
    rows
    |> Seq.toList
    |> List.map toRecordedBudgetEvent
    |> collectRows

/// Die Ursache eines Lesefehlers bleibt im Server-Log, der Aufrufer bekommt nur den Text der Meldung.
let logReadFailure (what: string) (cause: string) : unit =
    eprintfn "%s gescheitert: %s" what cause

/// Ein Best-Effort-Pfad ist gescheitert, der Aufrufer macht ohne ihn weiter (etwa mit dem Gelesenen oder einem
/// Rückfallwert). Die Ursache steht im Server-Log. Alle solchen Pfade loggen hierüber, damit man sie per grep findet.
let logBestEffortFailure (what: string) (cause: string) : unit =
    eprintfn "%s gescheitert, es geht ohne weiter: %s" what cause

/// Liest über `connect`; ein `Error` oder eine Ausnahme wird geloggt und zu `unreadable`.
let private readWith
    (connect: unit -> SqliteConnection)
    (what: string)
    (unreadable: string)
    (query: SqliteConnection -> Result<'T, string>)
    : Async<Result<'T, string>> =
    async {
        try
            use conn = connect ()
            match query conn with
            | Ok value -> return Ok value
            | Error message ->
                logReadFailure what message
                return Error unreadable
        with ex ->
            logReadFailure what ex.Message
            return Error unreadable
    }

/// `SnapshotValidity` in der Spalte `stale`: 0 aktuell, 1 veraltet (`markOtherMonthsStaleOn` setzt 1).
let private validityCode (validity: SnapshotValidity) : int64 =
    match validity with
    | SnapshotValidity.Current -> 0L
    | SnapshotValidity.Outdated -> 1L

/// Die Spalte `stale` als `SnapshotValidity`. Ein anderer Wert ist ein `Error` mit Grund: ein unbekannter Wert zählt
/// nicht still als aktuell, sonst fiele ein fälliges Beobachten aus.
let private validityOf (month: string) (code: int64) : Result<SnapshotValidity, string> =
    match code with
    | 0L -> Ok SnapshotValidity.Current
    | 1L -> Ok SnapshotValidity.Outdated
    | other -> Error $"Markierung veraltet im YNAB-Stand {month} unbekannt: {other}"

/// Schreibt den Stand eines Monats auf der offenen Transaktion `tx` und ersetzt den bisherigen ganz.
let internal writeYnabMonthSnapshotOn (conn: SqliteConnection) (tx: SqliteTransaction) (snapshot: YnabMonthSnapshot) : unit =
    let month = snapshot.Raw.Month
    conn.Execute(
        """INSERT INTO ynab_month_snapshot (month, to_be_budgeted, fetched_at, stale) VALUES (@month, @tbb, @at, @stale)
           ON CONFLICT (month) DO UPDATE SET
               to_be_budgeted = excluded.to_be_budgeted, fetched_at = excluded.fetched_at, stale = excluded.stale""",
        {| month = month
           tbb = toMilliunits snapshot.Raw.ToBeBudgeted
           at = snapshot.FetchedAt.ToString("o", CultureInfo.InvariantCulture)
           stale = validityCode snapshot.Validity |},
        tx
    )
    |> ignore
    conn.Execute("DELETE FROM ynab_month_snapshot_categories WHERE month = @month", {| month = month |}, tx) |> ignore
    for c in snapshot.Raw.Categories do
        conn.Execute(
            """INSERT INTO ynab_month_snapshot_categories
                   (month, category_id, name, group_name, group_id, assigned, activity, available, goal, hidden, deleted, is_internal)
               VALUES (@month, @id, @name, @groupName, @groupId, @assigned, @activity, @available, @goal, @hidden, @deleted, @isInternal)""",
            {| month = month
               id = string c.Id
               name = c.Name
               groupName = c.GroupName
               groupId = c.GroupId |> Option.map string |> Option.toObj
               assigned = toMilliunits c.Assigned
               activity = toMilliunits c.Activity
               available = toMilliunits c.Available
               goal = c.Target |> Option.map (Codec.encodeRule >> Thoth.Json.Net.Encode.toString 0) |> Option.toObj
               hidden = (if c.Hidden then 1L else 0L)
               deleted = (if c.Deleted then 1L else 0L)
               isInternal = (if c.Internal then 1L else 0L) |},
            tx
        )
        |> ignore

[<CLIMutable>]
type private SnapshotRow = { to_be_budgeted: int64; fetched_at: string; stale: int64 }

[<CLIMutable>]
type private SnapshotCategoryRow = {
    category_id: string
    name: string
    group_name: string
    group_id: string option
    assigned: int64
    activity: int64
    available: int64
    goal: string option
    hidden: int64
    deleted: int64
    is_internal: int64
}

/// Der Stand des Monats ("YYYY-MM-01"), ohne Stand `None`. Ein nicht lesbares Goal oder eine unbekannte Markierung
/// veraltet ist ein `Error` mit Grund.
let internal loadYnabMonthSnapshotOn (conn: SqliteConnection) (month: string) : Result<YnabMonthSnapshot option, string> =
    match
        conn.Query<SnapshotRow>(
            "SELECT to_be_budgeted, fetched_at, stale FROM ynab_month_snapshot WHERE month = @month",
            {| month = month |}
        )
        |> List.ofSeq
    with
    | [] -> Ok None
    | head :: _ ->
        let rows =
            conn.Query<SnapshotCategoryRow>(
                """SELECT category_id, name, group_name, group_id, assigned, activity, available, goal, hidden, deleted, is_internal
                   FROM ynab_month_snapshot_categories WHERE month = @month ORDER BY rowid""",
                {| month = month |}
            )
            |> List.ofSeq
        let categoryOf (r: SnapshotCategoryRow) : Result<YnabMonthCategory, string> =
            let goal =
                match r.goal with
                | None -> Ok None
                | Some json ->
                    Thoth.Json.Net.Decode.fromString Codec.decodeRule json
                    |> Result.map Some
                    |> Result.mapError (fun e -> $"Goal von {r.category_id} im YNAB-Stand {month} nicht lesbar: {e}")
            goal
            |> Result.map (fun target ->
                { Id = Guid.Parse r.category_id
                  Name = r.name
                  GroupName = r.group_name
                  GroupId = r.group_id |> Option.map Guid.Parse
                  Assigned = euroOfMilliunits r.assigned
                  Activity = euroOfMilliunits r.activity
                  Available = euroOfMilliunits r.available
                  Target = target
                  Hidden = r.hidden <> 0L
                  Deleted = r.deleted <> 0L
                  Internal = r.is_internal <> 0L })
        match validityOf month head.stale, rows |> List.map categoryOf |> collectRows with
        | Error message, _
        | _, Error message -> Error message
        | Ok validity, Ok categories ->
            Ok (
                Some
                    { Raw = { Month = month; ToBeBudgeted = euroOfMilliunits head.to_be_budgeted; Categories = categories }
                      FetchedAt =
                        DateTime.Parse(head.fetched_at, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)
                      Validity = validity }
            )

/// Markiert die Stände aller Monate außer `month` ("YYYY-MM-01") als veraltet (ADR 0101 Punkt 6, budgeting-ffjk9; ADR
/// 0107, Nachtrag zur Verfeinerung Punkt 6, budgeting-q2h9k): Der Vortrag späterer Monate hängt am Verfügbar von
/// `month`, und eine Zuweisung in `month` senkt YNABs Zu verteilen früherer Monate. Ein Monat ohne Stand bleibt ohne;
/// sein erstes Lesen beobachtet ihn ohnehin.
let internal markOtherMonthsStaleOn (conn: SqliteConnection) (month: string) : unit =
    conn.Execute("UPDATE ynab_month_snapshot SET stale = 1 WHERE month <> @month", {| month = month |}) |> ignore

/// Die Meldung, wenn der YNAB-Stand eines Monats nicht lesbar ist. Die Ursache bleibt im Server-Log.
[<Literal>]
let YnabMonthSnapshotUnreadableText = "YNAB-Stand des Monats nicht lesbar"

/// `loadYnabMonthSnapshotOn` über `connect`. Ein Lesefehler steht im Server-Log und kommt als `Error` mit
/// `YnabMonthSnapshotUnreadableText`.
let loadYnabMonthSnapshotWith (connect: unit -> SqliteConnection) (month: string) : Async<Result<YnabMonthSnapshot option, string>> =
    async {
        let loaded =
            try
                use conn = connect ()
                loadYnabMonthSnapshotOn conn month
            with ex ->
                Error ex.Message
        match loaded with
        | Ok found -> return Ok found
        | Error reason ->
            logReadFailure $"YNAB-Stand {month} lesen" reason
            return Error YnabMonthSnapshotUnreadableText
    }

// ============================================
// Fenster und Platzierung als YNAB-Stand (budgeting-yx51n, ADR 0101 Punkt 3)
// ============================================

let private timestampText (at: DateTime) : string = at.ToString("o", CultureInfo.InvariantCulture)

let private timestampOf (text: string) : DateTime =
    DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind)

/// Hält das Fenster fest und ersetzt das bisherige ganz, in einer Transaktion.
let holdMonthWindowOn (conn: SqliteConnection) (window: YnabMonthWindow) : unit =
    if conn.State <> Data.ConnectionState.Open then
        conn.Open()
    use tx = conn.BeginTransaction()
    conn.Execute(
        """INSERT INTO ynab_month_window (id, fetched_at) VALUES (1, @at)
           ON CONFLICT (id) DO UPDATE SET fetched_at = excluded.fetched_at""",
        {| at = timestampText window.FetchedAt |},
        tx
    )
    |> ignore
    conn.Execute("DELETE FROM ynab_month_window_months", transaction = tx) |> ignore
    for month in List.distinct window.Months do
        conn.Execute("INSERT INTO ynab_month_window_months (month) VALUES (@month)", {| month = month |}, tx) |> ignore
    tx.Commit()

/// Das gehaltene Fenster, ohne Stand `None`. Die Monate aufsteigend.
let loadMonthWindowOn (conn: SqliteConnection) : YnabMonthWindow option =
    match conn.Query<string>("SELECT fetched_at FROM ynab_month_window WHERE id = 1") |> List.ofSeq with
    | [] -> None
    | fetchedAt :: _ ->
        let months = conn.Query<string>("SELECT month FROM ynab_month_window_months ORDER BY month") |> List.ofSeq
        Some { Months = months; FetchedAt = timestampOf fetchedAt }

/// Öffnet nach einer Rückschreibung den nächsten Monat im gehaltenen Fenster, wenn `Domain.monthOpenedBy` es sagt
/// (ADR 0074 Punkt 4, ADR 0101 Punkt 6). Ohne gehaltenes Fenster bleibt alles: das erste Lesen des Rahmens holt es
/// samt dem neuen Monat aus YNAB. Der Zeitpunkt des Lesens bleibt, das Öffnen ist kein Nachlesen.
let internal openMonthAfterWriteBackOn (conn: SqliteConnection) (m: Movement) (outcome: WriteBackOutcome) : unit =
    match loadMonthWindowOn conn with
    | None -> ()
    | Some window ->
        match monthOpenedBy window.Months m.Month m.NewAssigned (lineOutcomeOf outcome) with
        | None -> ()
        | Some opened ->
            conn.Execute("INSERT OR IGNORE INTO ynab_month_window_months (month) VALUES (@month)", {| month = opened |})
            |> ignore

/// Hält die Platzierung fest und ersetzt die bisherige ganz, in einer Transaktion. Die Folge bleibt die von YNAB.
let holdCategoryCatalogOn (conn: SqliteConnection) (catalog: YnabCategoryCatalog) : unit =
    if conn.State <> Data.ConnectionState.Open then
        conn.Open()
    use tx = conn.BeginTransaction()
    conn.Execute(
        """INSERT INTO ynab_category_catalog (id, fetched_at) VALUES (1, @at)
           ON CONFLICT (id) DO UPDATE SET fetched_at = excluded.fetched_at""",
        {| at = timestampText catalog.FetchedAt |},
        tx
    )
    |> ignore
    conn.Execute("DELETE FROM ynab_category_catalog_placements", transaction = tx) |> ignore
    catalog.Placements
    |> List.iteri (fun position (groupId, categoryId) ->
        conn.Execute(
            "INSERT INTO ynab_category_catalog_placements (position, group_id, category_id) VALUES (@position, @groupId, @categoryId)",
            {| position = int64 position; groupId = string groupId; categoryId = string categoryId |},
            tx
        )
        |> ignore)
    tx.Commit()

[<CLIMutable>]
type private CatalogPlacementRow = { group_id: string; category_id: string }

/// Die gehaltene Platzierung in YNABs Folge, ohne Stand `None`.
let loadCategoryCatalogOn (conn: SqliteConnection) : YnabCategoryCatalog option =
    match conn.Query<string>("SELECT fetched_at FROM ynab_category_catalog WHERE id = 1") |> List.ofSeq with
    | [] -> None
    | fetchedAt :: _ ->
        let placements =
            conn.Query<CatalogPlacementRow>(
                "SELECT group_id, category_id FROM ynab_category_catalog_placements ORDER BY position"
            )
            |> Seq.map (fun r -> Guid.Parse r.group_id, Guid.Parse r.category_id)
            |> List.ofSeq
        Some { Placements = placements; FetchedAt = timestampOf fetchedAt }

/// Die Meldung, wenn Fenster oder Platzierung als YNAB-Stand nicht lesbar oder nicht zu halten sind.
[<Literal>]
let YnabFrameUnreadableText = "YNAB-Stand des Rahmens nicht lesbar"

[<Literal>]
let YnabFrameNotHeldText = "YNAB-Stand des Rahmens nicht festgehalten"

/// Führt `work` über `connect` aus; eine Ausnahme steht im Server-Log und kommt als `Error failure`.
let private onConnection (connect: unit -> SqliteConnection) (what: string) (failure: string) (work: SqliteConnection -> 'T) : Async<Result<'T, string>> =
    async {
        try
            use conn = connect ()
            return Ok (work conn)
        with ex ->
            logReadFailure what ex.Message
            return Error failure
    }

let loadMonthWindowWith (connect: unit -> SqliteConnection) () : Async<Result<YnabMonthWindow option, string>> =
    onConnection connect "Monatsfenster aus dem YNAB-Stand lesen" YnabFrameUnreadableText loadMonthWindowOn

let holdMonthWindowWith (connect: unit -> SqliteConnection) (window: YnabMonthWindow) : Async<Result<unit, string>> =
    onConnection connect "Monatsfenster als YNAB-Stand festhalten" YnabFrameNotHeldText (fun conn -> holdMonthWindowOn conn window)

let loadCategoryCatalogWith (connect: unit -> SqliteConnection) () : Async<Result<YnabCategoryCatalog option, string>> =
    onConnection connect "Platzierung der Kategorien aus dem YNAB-Stand lesen" YnabFrameUnreadableText loadCategoryCatalogOn

let holdCategoryCatalogWith (connect: unit -> SqliteConnection) (catalog: YnabCategoryCatalog) : Async<Result<unit, string>> =
    onConnection connect "Platzierung der Kategorien als YNAB-Stand festhalten" YnabFrameNotHeldText (fun conn -> holdCategoryCatalogOn conn catalog)

/// Der Monats-Stream zu "YYYY-MM-01", `None` bei einem Monat in anderer Form.
let private monthStreamOf (monthKey: string) : string option =
    monthIdOf monthKey |> Result.toOption |> Option.map (MonthStream >> streamIdOf)

// ============================================
// Entscheidungen und ihre Zeilen
// ============================================

let private decisionOf (event: BudgetEvent) : (MovementOrigin * string * BudgetLine list) option =
    match event with
    | BudgetEvent.AssignmentChangedInBb p -> Some (MoneyAssigned, p.Month, p.Lines)
    | BudgetEvent.MoneyMoved p -> Some (MoneyMoved, p.Month, [ p.From; p.To ])
    | BudgetEvent.TargetsApplied p -> Some (TargetsApplied, p.Month, p.Lines)
    | _ -> None

/// Die Zeilen eines Entscheidungsereignisses in Sendereihenfolge (bei einer Verschiebung erst die
/// Quelle). Leer für jedes andere Ereignis.
let private movementsOf (recorded: RecordedBudgetEvent) : Movement list =
    match decisionOf recorded.Event with
    | None -> []
    | Some (origin, monthId, lines) ->
        lines
        |> List.map (fun l ->
            { Id = l.LineId
              ApplicationId = recorded.EventId
              OccurredAt = recorded.OccurredAt
              Origin = origin
              Month = monthKeyOfId monthId
              CategoryId = l.CategoryId
              CategoryName = l.CategoryName
              OldAssigned = l.PreviousAssigned
              NewAssigned = l.Assigned })

let private writeBackOf (event: BudgetEvent) : (WriteBackRef * LineOutcome) option =
    match event with
    | BudgetEvent.AssignmentWrittenBackToYnab r -> Some (r, lineOutcomeOf WrittenBack)
    | BudgetEvent.AssignmentWriteBackFailed (r, reason) -> Some (r, lineOutcomeOf (WriteBackFailed reason))
    | BudgetEvent.AssignmentWriteBackSupersededInYnab r -> Some (r, lineOutcomeOf SupersededInYnab)
    | BudgetEvent.AssignmentWriteBackWithdrawn r -> Some (r, lineOutcomeOf Withdrawn)
    | _ -> None

/// Je (Entscheidung, Kategorie) das jüngste Ergebnis. Die Ereignisse kommen je Stream nach
/// `stream_version`, ein Ergebnis liegt im Stream seiner Entscheidung.
let private latestWriteBacks (events: RecordedBudgetEvent list) : Map<Guid * Guid, LineOutcome> =
    events
    |> List.choose (fun e -> writeBackOf e.Event)
    |> List.fold (fun acc (r, outcome) -> Map.add (r.DecisionEventId, r.CategoryId) outcome acc) Map.empty

let private stateOf (latest: Map<Guid * Guid, LineOutcome>) (m: Movement) : MovementState =
    { Movement = m; Latest = Map.tryFind (m.ApplicationId, m.CategoryId) latest }

/// Alle Zeilen einer Anwendung (Gruppen-Id = `event_id` der Entscheidung) mit ihrem jüngsten Ergebnis.
/// Leer, wenn es keine Entscheidung mit dieser Id gibt.
let internal queryApplication (conn: SqliteConnection) (applicationId: Guid) : Result<MovementState list, string> =
    let stream =
        conn.Query<string>(
            "SELECT stream_id FROM events WHERE context = @context AND event_id = @event_id",
            {| context = Context; event_id = applicationId.ToString "D" |}
        )
        |> Seq.tryHead
    match stream with
    | None -> Ok []
    | Some streamId ->
        loadBudgetEventsOn conn (InStream streamId)
        |> Result.map (fun events ->
            let latest = latestWriteBacks events
            events
            |> List.filter (fun e -> e.EventId = applicationId)
            |> List.collect movementsOf
            |> List.map (stateOf latest))

/// Die Meldung, wenn die Zeilen einer Anwendung nicht lesbar sind. Die Ursache bleibt im Server-Log.
[<Literal>]
let ApplicationUnreadableText = "Die Zeilen der Entscheidung sind nicht lesbar"

/// `queryApplication` über `connect`. Ein Lesefehler wird geloggt und zu `Error ApplicationUnreadableText`
/// (infrastructure-vp308: vorher ging die Meldung mit Ereignis-Id und Stream bis zum Client).
let loadApplicationWith (connect: unit -> SqliteConnection) (applicationId: Guid) : Async<Result<MovementState list, string>> =
    readWith connect "Zeilen der Entscheidung lesen" ApplicationUnreadableText (fun conn -> queryApplication conn applicationId)

/// `queryApplication` auf der Datenbank der Anwendung.
let loadApplication (applicationId: Guid) : Async<Result<MovementState list, string>> =
    loadApplicationWith Core.getConnection applicationId

/// Eine Zeilen-Id je (Ereignis, Kategorie) für die Kategorien einer Übernahme: stabil über jedes Lesen, ohne
/// sie zu speichern. Sie ist nur der Anzeigeschlüssel der Historienzeile (`MovementId`); kein Ergebnis-Ereignis
/// und keine andere Abfrage verweist auf sie, eine Übernahme wird nicht nach YNAB geschrieben.
let private takeoverLineId (eventId: Guid) (categoryId: Guid) : Guid =
    let a = eventId.ToByteArray()
    let b = categoryId.ToByteArray()
    Guid(Array.map2 (^^^) a b)

/// Eine Zeile der Historie: eine Zeile einer Entscheidung oder eine aus YNAB (budgeting-dgrp7), mit ihrem
/// jüngsten Ergebnis. Beträge in Milliunits.
type private HistoryItem = {
    Origin: HistoryOrigin
    /// Die `lineId`, bei einer Übernahme `takeoverLineId`, bei einer Beobachtung die `event_id`.
    RowId: Guid
    /// Die `event_id` des Ereignisses.
    EventId: Guid
    At: DateTime
    MonthKey: string
    Category: Guid
    Name: string
    Before: int64
    After: int64
    Outcome: LineOutcome option
}

let private historyItemOf (m: Movement) (outcome: LineOutcome option) : HistoryItem =
    { Origin = Decision m.Origin
      RowId = m.Id
      EventId = m.ApplicationId
      At = m.OccurredAt
      MonthKey = m.Month
      Category = m.CategoryId
      Name = m.CategoryName
      Before = m.OldAssigned
      After = m.NewAssigned
      Outcome = outcome }

/// Übernahme und Beobachtung als Zeilen der Historie (budgeting-dgrp7): je Kategorie einer Übernahme eine Zeile
/// mit dem übernommenen Wert vorher und nachher, je Beobachtung eine Zeile vom Soll davor zum YNAB-Wert. Sie
/// sind in YNAB, ihr Stand ist geschrieben.
let private fromYnabOf (recorded: RecordedBudgetEvent) : HistoryItem list =
    let row origin (monthId: string) (rowId: Guid) (categoryId: Guid) (name: string) (previous: int64) (assigned: int64) : HistoryItem =
        { Origin = origin
          RowId = rowId
          EventId = recorded.EventId
          At = recorded.OccurredAt
          MonthKey = monthKeyOfId monthId
          Category = categoryId
          Name = name
          Before = previous
          After = assigned
          Outcome = Some Written }
    match recorded.Event with
    | BudgetEvent.BudgetTakenOverFromYnab p ->
        p.Categories
        |> List.map (fun c ->
            row TakenOverFromYnab p.Month (takeoverLineId recorded.EventId c.CategoryId) c.CategoryId c.CategoryName c.Assigned c.Assigned)
    | BudgetEvent.AssignmentChangeObservedInYnab p ->
        [ row ObservedInYnab p.Month recorded.EventId p.CategoryId p.CategoryName p.PreviousAssigned p.Assigned ]
    | _ -> []

/// Die Zeilen der Historie eines Ereignisses: Entscheidungen mit ihrem jüngsten Ergebnis, Übernahme und
/// Beobachtung als geschrieben.
let private historyRowsOf (latest: Map<Guid * Guid, LineOutcome>) (recorded: RecordedBudgetEvent) : HistoryItem list =
    match movementsOf recorded with
    | [] -> fromYnabOf recorded
    | lines -> lines |> List.map (fun m -> historyItemOf m (Map.tryFind (m.ApplicationId, m.CategoryId) latest))

/// Zurückgezogene Zeilen, die eine spätere Entscheidung in BB ersetzt hat (budgeting-dgrp7), abgeleitet aus dem
/// Stream: Die jüngste Entscheidung derselben Kategorie vor dem Zurückziehen ist eine andere als die der Zeile.
/// Je (Entscheidung, Kategorie) die Gruppen-Id der ersetzenden Entscheidung. Die Ereignisse kommen je Stream nach
/// `stream_version`.
let private replacedLines (events: RecordedBudgetEvent list) : Map<Guid * Guid, Guid> =
    events
    |> List.fold
        (fun (lastDecision: Map<string * Guid, Guid>, replaced: Map<Guid * Guid, Guid>) e ->
            match e.Event with
            | BudgetEvent.AssignmentWriteBackWithdrawn r ->
                match lastDecision |> Map.tryFind (e.StreamId, r.CategoryId) with
                | Some decision when decision <> r.DecisionEventId ->
                    lastDecision, Map.add (r.DecisionEventId, r.CategoryId) decision replaced
                | _ -> lastDecision, replaced
            | _ ->
                let lastDecision =
                    movementsOf e |> List.fold (fun acc m -> Map.add (e.StreamId, m.CategoryId) e.EventId acc) lastDecision
                lastDecision, replaced)
        (Map.empty, Map.empty)
    |> snd

/// Neueste zuerst: Zeitpunkt, dann Stream und Version, in einer Entscheidung die spätere Zeile zuerst.
let private newestFirstWith (rowsOf: RecordedBudgetEvent -> 'row list) (events: RecordedBudgetEvent list) : (RecordedBudgetEvent * 'row) list =
    events
    |> List.sortWith (fun a b ->
        match compare b.OccurredAt a.OccurredAt with
        | 0 ->
            match compare b.StreamId a.StreamId with
            | 0 -> compare b.StreamVersion a.StreamVersion
            | c -> c
        | c -> c)
    |> List.collect (fun e -> rowsOf e |> List.rev |> List.map (fun m -> e, m))

let private newestFirst (events: RecordedBudgetEvent list) : (RecordedBudgetEvent * Movement) list =
    newestFirstWith movementsOf events

/// Die Zeilen zum Filter, neueste zuerst, je mit dem jüngsten Ergebnis und bei einer Verschiebung mit
/// der Kategorie der Gegenseite. `Error` nennt ein nicht lesbares Ereignis.
let queryMovements (conn: SqliteConnection) (filter: MovementFilter) : Result<HistoryMovement list, string> =
    // Ohne Monat reichen die Entscheidungen und ihre Rückschreib-Ergebnisse, Pausen und Target-Änderungen
    // liest die Historie nicht.
    let scope =
        match filter.Month with
        | None -> Some (OfTypes (EventTypes.decisions @ EventTypes.writeBacks @ EventTypes.fromYnab))
        | Some month -> monthStreamOf month |> Option.map InStream
    match scope with
    | None -> Ok []
    | Some scope ->
        loadBudgetEventsOn conn scope
        |> Result.map (fun events ->
            let latest = latestWriteBacks events
            let replaced = replacedLines events
            let counterpart (e: RecordedBudgetEvent) (r: HistoryItem) =
                match e.Event with
                | BudgetEvent.MoneyMoved p ->
                    [ p.From; p.To ] |> List.tryFind (fun l -> l.LineId <> r.RowId) |> Option.map (fun l -> l.CategoryName)
                | _ -> None
            newestFirstWith (historyRowsOf latest) events
            |> List.filter (fun (_, r) ->
                (filter.CategoryId |> Option.forall ((=) r.Category))
                && (filter.Month |> Option.forall ((=) r.MonthKey))
                && (filter.Origin |> Option.forall (fun o -> r.Origin = Decision o)))
            |> List.map (fun (e, r) ->
                { MovementId = r.RowId
                  ApplicationId = r.EventId
                  OccurredAt = r.At
                  Origin = r.Origin
                  Month = r.MonthKey
                  CategoryId = r.Category
                  CategoryName = r.Name
                  OldAssigned = euroOfMilliunits r.Before
                  NewAssigned = euroOfMilliunits r.After
                  Counterpart = counterpart e r
                  Latest = r.Outcome
                  ReplacedBy = Map.tryFind (r.EventId, r.Category) replaced }))

/// Die Meldung, wenn die Historie nicht lesbar ist. Die Ursache bleibt im Server-Log.
[<Literal>]
let MovementsUnreadableText = "Historie nicht lesbar"

/// Die Historie über `connect`. Liest nur die Datenbank, kein YNAB. Ein Lesefehler wird geloggt und zu
/// `Error MovementsUnreadableText` (infrastructure-vp308).
let loadMovementsWith (connect: unit -> SqliteConnection) (filter: MovementFilter) : Async<Result<HistoryMovement list, string>> =
    readWith connect "Historie lesen" MovementsUnreadableText (fun conn -> queryMovements conn filter)

/// Die Historie liest nur die Datenbank, kein YNAB.
let loadMovements (filter: MovementFilter) : Async<Result<HistoryMovement list, string>> =
    loadMovementsWith Core.getConnection filter

/// Die Kategorien der jüngsten Entscheidungen einer Herkunft, neueste zuerst, ohne Dubletten.
let queryRecentCategories (conn: SqliteConnection) (origin: MovementOrigin) (limit: int) : Result<Guid list, string> =
    loadBudgetEventsOn conn (OfTypes [ EventTypes.decisionOf origin ])
    |> Result.map (fun events ->
        newestFirst events
        |> List.filter (fun (_, m) -> m.Origin = origin)
        |> List.map (fun (_, m) -> m.CategoryId)
        |> List.distinct
        |> List.truncate limit)

/// Die Meldung, wenn "Zuletzt verwendet" nicht lesbar ist. Die Ursache bleibt im Server-Log.
[<Literal>]
let RecentCategoriesUnreadableText = "Zuletzt verwendete Kategorien nicht lesbar"

/// "Zuletzt verwendet" im Picker über `connect`: nur Verschiebungen zwischen zwei Kategorien. Ein
/// Lesefehler wird zu `Error RecentCategoriesUnreadableText`.
let loadRecentMoveCategoriesWith (connect: unit -> SqliteConnection) (limit: int) : Async<Result<Guid list, string>> =
    readWith connect "Zuletzt verwendet lesen" RecentCategoriesUnreadableText (fun conn -> queryRecentCategories conn MoneyMoved limit)

/// `loadRecentMoveCategoriesWith` auf der Datenbank der Anwendung.
let loadRecentMoveCategories (limit: int) : Async<Result<Guid list, string>> =
    loadRecentMoveCategoriesWith Core.getConnection limit

// ============================================
// Target pausieren (budgeting-t6p8z, ADR 0079)
// ============================================

let private pauseOf (event: BudgetEvent) : (PauseKind * PauseChange) option =
    match event with
    | BudgetEvent.TargetPaused p -> Some (PauseKind.Paused, p)
    | BudgetEvent.TargetPauseLifted p -> Some (PauseKind.PauseLifted, p)
    | _ -> None

/// Die Kategorien, deren Target in BB für den Monat pausiert ist: je Kategorie zählt das jüngste
/// Pause-Ereignis im Monats-Stream nach `stream_version`. Ein nicht lesbares Ereignis wird gemeldet.
let queryPausedCategories (conn: SqliteConnection) (month: string) : Result<Set<Guid>, string> =
    match monthStreamOf month with
    | None -> Ok Set.empty
    | Some stream ->
        loadBudgetEventsOn conn (InStream stream)
        |> Result.map (fun events ->
            events
            |> List.choose (fun e -> pauseOf e.Event)
            |> List.fold (fun acc (kind, p) -> Map.add p.CategoryId kind acc) Map.empty
            |> Map.filter (fun _ kind -> kind = PauseKind.Paused)
            |> Map.keys
            |> Set.ofSeq)

/// Die Meldung, wenn die Pausen nicht lesbar sind. Die Ursache bleibt im Server-Log.
[<Literal>]
let PausesUnreadableText = "Pausen nicht lesbar"

/// Die Meldung, wenn die Pause-Ereignisse für die Historie nicht lesbar sind.
[<Literal>]
let PauseEventsUnreadableText = "Pause-Ereignisse nicht lesbar"

/// Die BB-Pausen des Monats über `connect`. Ein Lesefehler wird zu `Error PausesUnreadableText`.
let loadPausedCategoriesWith (connect: unit -> SqliteConnection) (month: string) : Async<Result<Set<Guid>, string>> =
    readWith connect "Pausen lesen" PausesUnreadableText (fun conn -> queryPausedCategories conn month)

/// Die BB-Pausen des Monats, für `toBudgetMonth` (budgeting-r3wq8).
let loadPausedCategories (month: string) : Async<Result<Set<Guid>, string>> =
    loadPausedCategoriesWith Core.getConnection month

/// Ein Pause-Ereignis als Eintrag der Historie.
let private pauseEntryOf (e: RecordedBudgetEvent) (kind: PauseKind, p: PauseChange) : HistoryEntry =
    let pause =
        { EventId = e.EventId
          OccurredAt = e.OccurredAt
          Month = monthKeyOfId p.Month
          CategoryId = p.CategoryId
          CategoryName = p.CategoryName }
    match kind with
    | PauseKind.Paused -> TargetPaused pause
    | PauseKind.PauseLifted -> HistoryEntry.PauseLifted pause

/// Die Pause-Ereignisse einer Kategorie im Monat für die Historie, neueste zuerst nach `stream_version`.
let queryPauseEvents (conn: SqliteConnection) (categoryId: Guid) (month: string) : Result<HistoryEntry list, string> =
    match monthStreamOf month with
    | None -> Ok []
    | Some stream ->
        loadBudgetEventsOn conn (InStream stream)
        |> Result.map (fun events ->
            events
            |> List.choose (fun e ->
                pauseOf e.Event
                |> Option.filter (fun (_, p) -> p.CategoryId = categoryId)
                |> Option.map (pauseEntryOf e))
            |> List.rev)

/// Die Pause-Ereignisse aller Kategorien und Monate für die allgemeine Historie (budgeting-r5h2n), in einer
/// Abfrage über alle Monats-Streams, neueste zuerst nach `occurred_at`.
let queryAllPauseEvents (conn: SqliteConnection) : Result<HistoryEntry list, string> =
    loadBudgetEventsOn conn (OfTypes [ EventTypes.paused; EventTypes.pauseLifted ])
    |> Result.map (fun events ->
        events
        |> List.choose (fun e -> pauseOf e.Event |> Option.map (pauseEntryOf e))
        |> List.rev
        |> List.sortByDescending historyEntryTime)

/// Die Pause-Ereignisse für die Historie über `connect`. Ein Lesefehler kommt als `Error` mit Text.
let loadPauseEventsWith (connect: unit -> SqliteConnection) (categoryId: Guid) (month: string) : Async<Result<HistoryEntry list, string>> =
    readWith connect "Pause-Ereignisse lesen" PauseEventsUnreadableText (fun conn -> queryPauseEvents conn categoryId month)

/// Die Pause-Ereignisse für die Historie. Liest nur die Datenbank, kein YNAB.
let loadPauseEvents (categoryId: Guid) (month: string) : Async<Result<HistoryEntry list, string>> =
    loadPauseEventsWith Core.getConnection categoryId month

/// Die Pause-Ereignisse aller Kategorien über `connect`. Ein Lesefehler kommt als `Error` mit Text.
let loadAllPauseEventsWith (connect: unit -> SqliteConnection) : Async<Result<HistoryEntry list, string>> =
    readWith connect "Pause-Ereignisse lesen" PauseEventsUnreadableText queryAllPauseEvents

/// Die Pause-Ereignisse aller Kategorien für die allgemeine Historie. Liest nur die Datenbank, kein YNAB.
let loadAllPauseEvents () : Async<Result<HistoryEntry list, string>> =
    loadAllPauseEventsWith Core.getConnection

// ============================================
// Targets (budgeting-k8wq3, ADR 0080, budgeting-eh8xe)
// ============================================

let private goalStepOf (event: BudgetEvent) : (GoalStepRef * LineOutcome) option =
    match event with
    | BudgetEvent.YnabGoalStepWrittenToYnab r -> Some (r, Written)
    | BudgetEvent.YnabGoalStepWriteFailed (r, reason) -> Some (r, Failed reason)
    | BudgetEvent.YnabGoalStepSupersededInYnab r -> Some (r, ChangedInYnab)
    | _ -> None

/// Je (Änderung, Schritt) das jüngste Ergebnis, die Ereignisse je Stream nach `stream_version`.
let private latestGoalSteps (events: RecordedBudgetEvent list) : Map<Guid * int, LineOutcome> =
    events
    |> List.choose (fun e -> goalStepOf e.Event)
    |> List.fold (fun acc (r, outcome) -> Map.add (r.DecisionEventId, r.Step) outcome acc) Map.empty

/// Der jüngste bekannte Name der Kategorie im Target-Stream: aus Übernahme oder Altbestand. Eine Änderung in BB
/// trägt keinen Namen, weil Target ändern YNAB nicht liest (budgeting-eh8xe).
let private categoryNameIn (events: RecordedBudgetEvent list) : string =
    events
    |> List.choose (fun e ->
        match e.Event with
        | BudgetEvent.TargetTakenOverFromYnab p -> Some p.CategoryName
        | BudgetEvent.YnabGoalChangedFromBb p -> Some p.CategoryName
        | _ -> None)
    |> List.tryLast
    |> Option.defaultValue ""

/// Die Target-Änderungen eines Target-Streams in Stream-Reihenfolge, über alle Monate: der Altbestand je mit dem
/// jüngsten Ergebnis von Schritt 1 und von Schritt 2, die Änderungen in BB (`TargetSet`, `TargetRemoved`) mit Art,
/// vorher und nachher aus der vorigen Faltung (ADR 0084 Punkt 2). Die Übernahme ist keine Änderung, sie ist nur
/// der Startstand der Faltung. `events` ist der Stream nach `stream_version`, mindestens Übernahme, Änderungen in
/// BB, Altbestand und Schritt-Ergebnisse (budgeting-r5h2n, gemeinsam für Tab Historie und allgemeine Historie).
let private targetChangesIn (categoryId: Guid) (events: RecordedBudgetEvent list) : HistoryTargetChange list =
    let steps = latestGoalSteps events
    let name = categoryNameIn events
    let states = events |> List.map (fun e -> e.Event) |> Server.Budgeting.TargetRules.withStates
    List.zip events states
    |> List.choose (fun (e, (_, before, after)) ->
        let inBb (effectiveFrom: string) =
            Some
                { ChangeId = e.EventId
                  OccurredAt = e.OccurredAt
                  Month = monthKeyOfId effectiveFrom
                  CategoryId = categoryId
                  CategoryName = name
                  ChangeKind = Server.Budgeting.TargetRules.changeKindBetween before after
                  GoalBefore = before |> Option.map (fun t -> t.Goal)
                  GoalAfter = after |> Option.map (fun t -> t.Goal)
                  DateBefore = before |> Option.bind (fun t -> t.Date)
                  DateAfter = after |> Option.bind (fun t -> t.Date)
                  DayBefore = before |> Option.bind (fun t -> t.Day)
                  DayAfter = after |> Option.bind (fun t -> t.Day)
                  Latest = None
                  DateStep = None
                  SentToYnab = false }
        match e.Event with
        | BudgetEvent.TargetSet p -> inBb p.EffectiveFrom
        | BudgetEvent.TargetRemoved p -> inBb p.EffectiveFrom
        | BudgetEvent.YnabGoalChangedFromBb p ->
            Some
                { ChangeId = e.EventId
                  OccurredAt = e.OccurredAt
                  Month = monthKeyOfId p.Month
                  CategoryId = categoryId
                  CategoryName = p.CategoryName
                  ChangeKind = p.ChangeKind
                  GoalBefore = p.OldGoalTarget |> Option.map euroOfMilliunits
                  GoalAfter = p.NewGoalTarget |> Option.map euroOfMilliunits
                  DateBefore = p.OldDate
                  DateAfter = p.NewDate
                  DayBefore = None
                  DayAfter = None
                  Latest = Map.tryFind (e.EventId, 1) steps
                  DateStep = Map.tryFind (e.EventId, 2) steps
                  SentToYnab = true }
        | _ -> None)

/// Die Target-Änderungen einer Kategorie im Monat für die Historie, neueste zuerst nach `stream_version`
/// (`targetChangesIn`, gefiltert auf den Monat: `effectiveFrom` oder Monat des Altbestands).
let queryTargetChanges (conn: SqliteConnection) (categoryId: Guid) (month: string) : Result<HistoryTargetChange list, string> =
    match monthIdOf month with
    | Error _ -> Ok []
    | Ok monthId ->
        loadBudgetEventsOn conn (InStream (streamIdOf (TargetStream categoryId)))
        |> Result.map (fun events ->
            targetChangesIn categoryId events
            |> List.filter (fun c -> c.Month = monthKeyOfId monthId)
            |> List.rev)

/// Die Target-Änderungen aller Kategorien und Monate für die allgemeine Historie (budgeting-r5h2n): eine Abfrage
/// über alle Target-Streams, die Übernahme mitgelesen als Startstand der Faltung, gruppiert nach Stream. Neueste
/// zuerst nach `occurred_at`, bei gleichem Zeitpunkt die spätere im Stream vorn.
let queryAllTargetChanges (conn: SqliteConnection) : Result<HistoryTargetChange list, string> =
    loadBudgetEventsOn conn (OfTypes (EventTypes.targetRules @ EventTypes.goalChanges))
    |> Result.map (fun events ->
        events
        |> List.groupBy (fun e -> e.StreamId)
        |> List.collect (fun (streamId, inStream) ->
            match categoryOfTargetStream streamId with
            | None -> []
            | Some categoryId -> targetChangesIn categoryId inStream |> List.rev)
        |> List.sortByDescending (fun c -> c.OccurredAt))

/// Die Meldung, wenn die Target-Änderungen für die Historie nicht lesbar sind.
[<Literal>]
let TargetChangesUnreadableText = "Target-Änderungen nicht lesbar"

/// Die Target-Änderungen für die Historie über `connect`. Ein Lesefehler kommt als `Error` mit Text.
let loadTargetChangesWith (connect: unit -> SqliteConnection) (categoryId: Guid) (month: string) : Async<Result<HistoryTargetChange list, string>> =
    readWith connect "Target-Änderungen lesen" TargetChangesUnreadableText (fun conn -> queryTargetChanges conn categoryId month)

/// Die Target-Änderungen für die Historie. Liest nur die Datenbank, kein YNAB.
let loadTargetChanges (categoryId: Guid) (month: string) : Async<Result<HistoryTargetChange list, string>> =
    loadTargetChangesWith Core.getConnection categoryId month

/// Die Target-Änderungen aller Kategorien über `connect`. Ein Lesefehler kommt als `Error` mit Text.
let loadAllTargetChangesWith (connect: unit -> SqliteConnection) : Async<Result<HistoryTargetChange list, string>> =
    readWith connect "Target-Änderungen lesen" TargetChangesUnreadableText queryAllTargetChanges

/// Die Target-Änderungen aller Kategorien für die allgemeine Historie. Liest nur die Datenbank, kein YNAB.
let loadAllTargetChanges () : Async<Result<HistoryTargetChange list, string>> =
    loadAllTargetChangesWith Core.getConnection

/// Je Kategorie die jüngste Target-Änderung (Targets prüfen, budgeting-p2zr6, ADR 0082 Punkt 7, Nachtrag ADR
/// 0084): ein `TargetSet` oder `TargetRemoved`, oder aus dem Altbestand eine Änderung, deren jüngstes Ergebnis
/// von Schritt 1 geschrieben ist. `TargetTakenOverFromYnab` zählt nicht. Jüngste nach `occurred_at`, bei gleichem
/// Zeitpunkt nach `stream_version`. Der Tag ist der Berliner Kalendertag "YYYY-MM-DD" (`berlinTime`).
let queryLastTargetChanges (conn: SqliteConnection) : Result<Map<Guid, TargetChangeMark>, string> =
    loadBudgetEventsOn conn (OfTypes (EventTypes.goalChanges @ EventTypes.targetChanges))
    |> Result.map (fun events ->
        let steps = latestGoalSteps events
        events
        |> List.choose (fun e ->
            let removed =
                match e.Event with
                | BudgetEvent.TargetSet _ -> Some false
                | BudgetEvent.TargetRemoved _ -> Some true
                | BudgetEvent.YnabGoalChangedFromBb p when Map.tryFind (e.EventId, 1) steps = Some Written ->
                    Some (p.ChangeKind = TargetChangeKind.TargetRemoved)
                | _ -> None
            match categoryOfTargetStream e.StreamId, removed with
            | Some categoryId, Some removed -> Some (categoryId, e, removed)
            | _ -> None)
        |> List.groupBy (fun (categoryId, _, _) -> categoryId)
        |> List.map (fun (categoryId, rows) ->
            let _, e, removed = rows |> List.maxBy (fun (_, e, _) -> e.OccurredAt, e.StreamVersion)
            let day = (berlinTime e.OccurredAt).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            categoryId, (if removed then TargetRemovedOn day else TargetSetOn day))
        |> Map.ofList)

/// Die letzten Target-Änderungen aller Kategorien für Targets prüfen über die Verbindung aus `connect`.
/// Ein Lesefehler kommt als `Error` mit `TargetChangesUnreadableText`, die Ursache bleibt im Server-Log.
let loadLastTargetChangesWith (connect: unit -> SqliteConnection) : Async<Result<Map<Guid, TargetChangeMark>, string>> =
    readWith connect "Letzte Target-Änderungen lesen" TargetChangesUnreadableText queryLastTargetChanges

/// `loadLastTargetChangesWith` auf der Datenbank der Anwendung.
let loadLastTargetChanges () : Async<Result<Map<Guid, TargetChangeMark>, string>> =
    loadLastTargetChangesWith Core.getConnection

/// Die Kategorien, deren Target BB führt (`TargetRules.leadsTarget`): jeder Target-Stream mit Übernahme oder einer
/// Änderung in BB, in einer Abfrage über `events`, ohne Payload.
let internal queryLedTargets (conn: SqliteConnection) : Result<Set<Guid>, string> =
    conn.Query<string>(
        """SELECT DISTINCT stream_id FROM events
           WHERE context = @context AND event_type IN @event_types""",
        {| context = Context; event_types = List.toArray EventTypes.targetRules |}
    )
    |> Seq.choose categoryOfTargetStream
    |> Set.ofSeq
    |> Ok

/// BBs Regeln aller Targets im Monat "YYYY-MM-01" (`TargetRules.ruleAt`), je Kategorie mit Target. Gelesen werden
/// nur Übernahme und Änderungen in BB, in einer Abfrage.
let internal queryTargetRules (conn: SqliteConnection) (monthKey: string) : Result<Map<Guid, Target>, string> =
    match monthIdOf monthKey with
    | Error message -> Error message
    | Ok monthId ->
        loadBudgetEventsOn conn (OfTypes EventTypes.targetRules)
        |> Result.map (fun events ->
            events
            |> List.groupBy (fun e -> e.StreamId)
            |> List.choose (fun (streamId, inStream) ->
                match categoryOfTargetStream streamId with
                | None -> None
                | Some categoryId ->
                    inStream
                    |> List.map (fun e -> e.Event)
                    |> Server.Budgeting.TargetRules.ruleAt monthId
                    |> Option.map (fun rule -> categoryId, rule))
            |> Map.ofList)

/// Die Meldung, wenn sich BBs Targets nicht lesen lassen.
[<Literal>]
let TargetRulesUnreadableText = "Targets nicht lesbar"

/// `queryTargetRules` über `connect`. Ein Lesefehler kommt als `Error` mit `TargetRulesUnreadableText`.
let loadTargetRulesWith (connect: unit -> SqliteConnection) (monthKey: string) : Async<Result<Map<Guid, Target>, string>> =
    readWith connect "Targets lesen" TargetRulesUnreadableText (fun conn -> queryTargetRules conn monthKey)

/// Die Ereignisse des Target-Streams einer Kategorie in Stream-Reihenfolge, für Target ändern.
let internal loadTargetStreamOn (conn: SqliteConnection) (categoryId: Guid) : Result<BudgetEvent list, string> =
    loadBudgetEventsOn conn (InStream (streamIdOf (TargetStream categoryId)))
    |> Result.map (List.map (fun e -> e.Event))

/// Die Ereignisse des Target-Streams einer Kategorie mit `event_id`, in Stream-Reihenfolge (budgeting-e2z7v): das
/// Schreiben nach YNAB verweist auf die Entscheidung.
let internal loadTargetStreamWithIdsOn (conn: SqliteConnection) (categoryId: Guid) : Result<(Guid * BudgetEvent) list, string> =
    loadBudgetEventsOn conn (InStream (streamIdOf (TargetStream categoryId)))
    |> Result.map (List.map (fun e -> e.EventId, e.Event))

/// Je Kategorie mit Target-Stream die Entscheidungen und Schreib-Ergebnisse mit `event_id`, in Stream-Reihenfolge,
/// in einer Abfrage (budgeting-e2z7v).
let internal queryTargetWriteStreams (conn: SqliteConnection) : Result<Map<Guid, (Guid * BudgetEvent) list>, string> =
    loadBudgetEventsOn conn (OfTypes (EventTypes.targetRules @ EventTypes.targetWrites))
    |> Result.map (fun events ->
        events
        |> List.groupBy (fun e -> e.StreamId)
        |> List.choose (fun (streamId, inStream) ->
            categoryOfTargetStream streamId
            |> Option.map (fun categoryId -> categoryId, inStream |> List.map (fun e -> e.EventId, e.Event)))
        |> Map.ofList)

/// Die Meldung, wenn sich der Stand der Targets gegenüber YNAB nicht lesen lässt.
[<Literal>]
let TargetWritesUnreadableText = "Stand der Targets in YNAB nicht lesbar"

/// Je Kategorie die offene Schreibung nach YNAB (`TargetRules.openTargetWrite`), nur Kategorien mit offener.
let loadOpenTargetWritesWith (connect: unit -> SqliteConnection) : Async<Result<Map<Guid, Server.Budgeting.TargetRules.OpenTargetWrite>, string>> =
    readWith connect "Offene Target-Schreibungen lesen" TargetWritesUnreadableText (fun conn ->
        queryTargetWriteStreams conn
        |> Result.map (Map.toList >> List.choose (fun (categoryId, events) ->
            Server.Budgeting.TargetRules.openTargetWrite events |> Option.map (fun o -> categoryId, o)) >> Map.ofList))

/// `queryTargetWriteStreams` über `connect`, für den einmaligen Lauf.
let loadTargetWriteStreamsWith (connect: unit -> SqliteConnection) : Async<Result<Map<Guid, (Guid * BudgetEvent) list>, string>> =
    readWith connect "Target-Streams lesen" TargetRulesUnreadableText queryTargetWriteStreams

// ============================================
// Schreiben
// ============================================

/// Ausgang des Festhaltens einer Entscheidung mit Befehls-Id (ADR 0084 Punkt 8).
type Recorded<'T> =
    | Recorded of 'T
    /// Die Befehls-Id stand schon in `processed_commands`; es ist nichts entstanden. Trägt die Id, damit der
    /// Aufrufer die festgehaltene Antwort ohne Umweg über ein `Guid option` sucht.
    | CommandAlreadyProcessed of commandId: Guid * firstPosition: int64

/// Eine festgehaltene Entscheidung: die `event_id` des Entscheidungsereignisses (die `ApplicationId` jeder Zeile) und
/// die Zeilen. Die Id steht für sich, damit der Aufrufer sie auch ohne Zeilen hat (infrastructure-hmg3f).
type RecordedDecision = {
    ApplicationId: Guid
    Movements: Movement list
}

/// Hängt Ereignisse an einen Stream an, eine Transaktion (ADR 0083 Punkt 3). Die Zeitpunkte müssen UTC
/// sein. Mit Befehls-Id prüft der Event Store in derselben Transaktion `processed_commands`.
let private appendCommandOn
    (conn: SqliteConnection)
    (commandId: Guid option)
    (stream: BudgetStream)
    (events: (DateTime * BudgetEvent) list)
    : Recorded<EventStore.RecordedEvent list> =
    if conn.State <> Data.ConnectionState.Open then
        conn.Open()
    let aggregate, id = streamParts stream
    let request : EventStore.AppendRequest =
        { Context = Context
          CommandId = commandId
          Streams =
            [ { Aggregate = aggregate
                Id = id
                Events = events |> List.map (fun (at, event) -> toNewEvent at event) } ] }
    use tx = conn.BeginTransaction()
    match EventStore.appendOn conn tx request EventStore.noReadModels with
    | EventStore.Appended recorded ->
        tx.Commit()
        Recorded recorded
    | EventStore.CommandAlreadyProcessed firstPosition ->
        match commandId with
        | Some id -> CommandAlreadyProcessed (id, firstPosition)
        | None -> failwith "Der Event Store meldet eine Befehls-Id als festgehalten, das Anhängen trug keine"

/// Hängt Ereignisse ohne Befehls-Id an, etwa die Ergebnis-Ereignisse einer Rückschreibung (ADR 0084
/// Punkt 8). Liefert die gespeicherten Ereignisse samt `event_id`.
let internal appendOn (conn: SqliteConnection) (stream: BudgetStream) (events: (DateTime * BudgetEvent) list) : EventStore.RecordedEvent list =
    match appendCommandOn conn None stream events with
    | Recorded recorded -> recorded
    | CommandAlreadyProcessed _ -> failwith "Ein Anhängen ohne Befehls-Id kann nicht schon festgehalten sein"

let private monthStreamOrFail (monthKey: string) : string * BudgetStream =
    match monthIdOf monthKey with
    | Ok monthId -> monthId, MonthStream monthId
    | Error message -> invalidArg "monthKey" message

/// Eine geplante Zeile einer Entscheidung, Beträge in Milliunits.
type PlannedLine = {
    CategoryId: Guid
    CategoryName: string
    OldAssigned: int64
    NewAssigned: int64
}

/// Das Entscheidungsereignis zu Herkunft und Zeilen; jede Zeile bekommt eine frische `lineId`.
/// Verschieben braucht genau zwei Zeilen (Quelle, Ziel), Zuweisen mindestens eine (mehrere beim Ausgleichen, ADR 0104). Jede Kategorie darf nur
/// einmal vorkommen: die Rückschreib-Ergebnisse verweisen über Entscheidung und Kategorie auf ihre Zeile
/// (`latestWriteBacks`).
let internal decisionEvent
    (monthId: string)
    (origin: MovementOrigin)
    (lines: PlannedLine list)
    (skippedPaused: SkippedPausedLine list)
    : BudgetEvent =
    let categories = lines |> List.map (fun l -> l.CategoryId)
    if (List.distinct categories).Length <> categories.Length then
        invalidArg "lines" $"{originText origin}: eine Kategorie steht mehrfach in der Entscheidung"
    let line (l: PlannedLine) : BudgetLine =
        { LineId = Guid.NewGuid()
          CategoryId = l.CategoryId
          CategoryName = l.CategoryName
          PreviousAssigned = l.OldAssigned
          Assigned = l.NewAssigned }
    match origin, lines with
    | TargetsApplied, _ ->
        BudgetEvent.TargetsApplied { Month = monthId; Lines = lines |> List.map line; SkippedPaused = skippedPaused }
    | MoneyMoved, [ from; target ] ->
        BudgetEvent.MoneyMoved
            { Month = monthId
              From = line from
              To = line target
              Amount = from.OldAssigned - from.NewAssigned }
    | MoneyAssigned, _ :: _ -> BudgetEvent.AssignmentChangedInBb { Month = monthId; Lines = lines |> List.map line }
    | _ -> invalidArg "lines" $"{originText origin}: {lines.Length} Zeilen passen nicht zur Herkunft"

/// Hält eine Entscheidung als ein Ereignis im Monats-Stream fest (ADR 0084 Punkt 4). Erst danach darf der
/// erste PATCH nach YNAB gehen (ADR 0050). Liefert die `event_id` als `ApplicationId` und die Zeilen. Das
/// Ereignis trägt die Befehls-Id; ist sie schon festgehalten, entsteht nichts. `withdrawn` sind die offenen
/// Rückschreibungen, die die Entscheidung ersetzt (budgeting-dgrp7): je eine `AssignmentWriteBackWithdrawn`
/// im selben Append hinter der Entscheidung, damit `first_position` der Befehls-Id auf die Entscheidung zeigt.
let internal recordDecisionOn
    (conn: SqliteConnection)
    (commandId: Guid option)
    (at: DateTime)
    (monthKey: string)
    (origin: MovementOrigin)
    (lines: PlannedLine list)
    (skippedPaused: SkippedPausedLine list)
    (withdrawn: WriteBackRef list)
    : Recorded<RecordedDecision> =
    let monthId, stream = monthStreamOrFail monthKey
    let event = decisionEvent monthId origin lines skippedPaused
    let withdrawals = withdrawn |> List.map (fun r -> at, BudgetEvent.AssignmentWriteBackWithdrawn r)
    match appendCommandOn conn commandId stream ((at, event) :: withdrawals) with
    | Recorded (recorded :: _) ->
        Recorded
            { ApplicationId = recorded.EventId
              Movements =
                movementsOf
                    { EventId = recorded.EventId
                      StreamId = recorded.StreamId
                      StreamVersion = recorded.StreamVersion
                      OccurredAt = at
                      Event = event } }
    | Recorded [] -> failwith "Ein Entscheidungsereignis erwartet, keins gespeichert"
    | CommandAlreadyProcessed (id, firstPosition) -> CommandAlreadyProcessed (id, firstPosition)

/// `recordDecisionOn` über `connect`.
let recordDecisionWith
    (connect: unit -> SqliteConnection)
    (commandId: Guid option)
    (at: DateTime)
    (monthKey: string)
    (origin: MovementOrigin)
    (lines: PlannedLine list)
    (skippedPaused: SkippedPausedLine list)
    (withdrawn: WriteBackRef list)
    : Async<Recorded<RecordedDecision>> =
    async {
        use conn = connect ()
        return recordDecisionOn conn commandId at monthKey origin lines skippedPaused withdrawn
    }

/// `recordDecisionOn` auf der Datenbank der Anwendung.
let recordDecision
    (commandId: Guid option)
    (at: DateTime)
    (monthKey: string)
    (origin: MovementOrigin)
    (lines: PlannedLine list)
    (skippedPaused: SkippedPausedLine list)
    (withdrawn: WriteBackRef list)
    : Async<Recorded<RecordedDecision>> =
    recordDecisionWith Core.getConnection commandId at monthKey origin lines skippedPaused withdrawn

/// Hängt den Ausgang einer Zeile als Ergebnis-Ereignis an den Monats-Stream ihrer Entscheidung. Danach öffnet eine
/// bestätigte Zuweisung ungleich 0 im letzten Monat den nächsten im gehaltenen Fenster (budgeting-yx51n). Scheitert
/// das, steht der Grund im Server-Log und die Rückschreibung gilt trotzdem: YNAB hat geschrieben, und das nächste
/// Nachlesen des Rahmens holt das Fenster neu.
let internal recordWriteBackOn (conn: SqliteConnection) (m: Movement) (at: DateTime) (outcome: WriteBackOutcome) : unit =
    let _, stream = monthStreamOrFail m.Month
    let reference = { DecisionEventId = m.ApplicationId; CategoryId = m.CategoryId }
    appendOn conn stream [ at, writeBackEvent reference outcome ] |> ignore
    try
        openMonthAfterWriteBackOn conn m outcome
    with ex ->
        logBestEffortFailure $"Monatsfenster nach der Zuweisung in {m.Month} erweitern" ex.Message
    // Nach dem PATCH, nicht bei der Entscheidung (budgeting-ffjk9): erst jetzt zeigt YNAB den neuen Vortrag und das neue
    // Zu verteilen früherer Monate (budgeting-q2h9k). Markiert bei der Entscheidung, könnte ein Nachziehen eines anderen
    // Monats vor dem PATCH lesen und die Markierung mit dem alten Stand löschen. Markiert wird nach jedem `WriteBackOutcome`, auch nach `WriteBackFailed`, `SupersededInYnab`
    // und `Withdrawn`. Das ist gewollt breit: ob YNAB doch geschrieben hat, weiß BB nach einem Fehler nicht sicher, und
    // ein Abruf zu viel kostet weniger als ein Vortrag, der falsch stehen bleibt.
    try
        markOtherMonthsStaleOn conn m.Month
    with ex ->
        logBestEffortFailure $"Monate außer {m.Month} als veraltet markieren" ex.Message

/// Die Ereignisse des Monats-Streams zu "YYYY-MM-01" in Stream-Reihenfolge, je mit `event_id`, für die
/// Faltung (budgeting-dgrp7). Ein nicht lesbares Ereignis wird gemeldet.
let internal loadMonthEventsOn (conn: SqliteConnection) (monthKey: string) : Result<(Guid * BudgetEvent) list, string> =
    match monthIdOf monthKey with
    | Error message -> Error message
    | Ok monthId ->
        loadBudgetEventsOn conn (InStream (streamIdOf (MonthStream monthId)))
        |> Result.map (List.map (fun e -> e.EventId, e.Event))

/// Die Ereignisse mehrerer Monats-Streams zu "YYYY-MM-01" in einer Abfrage, je Monat wie `loadMonthEventsOn`. Ein Monat
/// ohne Ereignisse steht mit leerer Liste in der Map.
let internal loadMonthsEventsOn
    (conn: SqliteConnection)
    (monthKeys: string list)
    : Result<Map<string, (Guid * BudgetEvent) list>, string> =
    let ids =
        monthKeys
        |> List.fold
            (fun acc key ->
                match acc, monthIdOf key with
                | Error message, _ -> Error message
                | _, Error message -> Error message
                | Ok found, Ok monthId -> Ok (found @ [ key, streamIdOf (MonthStream monthId) ]))
            (Ok [])
    match ids with
    | Error message -> Error message
    | Ok [] -> Ok Map.empty
    | Ok pairs ->
        loadBudgetEventsOn conn (InStreams (pairs |> List.map snd))
        |> Result.map (fun events ->
            let byStream = events |> List.groupBy (fun e -> e.StreamId) |> Map.ofList
            pairs
            |> List.map (fun (key, stream) ->
                key,
                byStream
                |> Map.tryFind stream
                |> Option.defaultValue []
                |> List.map (fun e -> e.EventId, e.Event))
            |> Map.ofList)

/// Die übernommenen Monate als "YYYY-MM-01": jeder Monats-Stream mit einem `BudgetTakenOverFromYnab`, in einer
/// Abfrage über `events` (budgeting-dkjc5). Gelesen wird nur `stream_id`, keine Payload.
let internal queryTakenOverMonths (conn: SqliteConnection) : Result<Set<string>, string> =
    conn.Query<string>(
        """SELECT DISTINCT stream_id FROM events
           WHERE context = @context AND event_type = @event_type""",
        {| context = Context; event_type = EventTypes.takenOver |}
    )
    |> Seq.choose monthOfMonthStream
    |> Seq.map monthKeyOfId
    |> Set.ofSeq
    |> Ok

/// Die Monate nach "YYYY-MM-01" `month` mit mindestens einem Ereignis im Monats-Stream, mit oder ohne Übernahme aus YNAB
/// (budgeting-wjcqg), aufsteigend als "YYYY-MM-01". Eine Abfrage über `events`, gelesen wird nur `stream_id`: Die
/// Stream-Id `budgeting:month:<YYYY-MM>` sortiert als Text wie der Monat. Die obere Grenze `budgeting:month;` hält die
/// Abfrage bei den Monats-Streams (";" folgt in der Zeichentabelle auf ":", Ziffern und "-" liegen davor), Target- und
/// Anker-Streams liest sie nicht.
let internal queryMonthsWithEventsAfter (conn: SqliteConnection) (month: string) : Result<string list, string> =
    match monthIdOf month with
    | Error message -> Error message
    | Ok monthId ->
        conn.Query<string>(
            "SELECT DISTINCT stream_id FROM events WHERE context = @context AND stream_id > @stream_id AND stream_id < @after_month_streams ORDER BY stream_id",
            {| context = Context; stream_id = streamIdOf (MonthStream monthId); after_month_streams = Context + ":month;" |}
        )
        |> Seq.choose monthOfMonthStream
        |> Seq.map monthKeyOfId
        |> List.ofSeq
        |> Ok

/// Liegt im Monats-Stream zu "YYYY-MM-01" schon ein `BudgetTakenOverFromYnab`? Eine gezielte Abfrage über
/// `events`, ohne Payload: ein nicht dekodierbares Ereignis im selben Stream stört die Antwort nicht.
let internal queryMonthTakenOver (conn: SqliteConnection) (monthKey: string) : Result<bool, string> =
    match monthIdOf monthKey with
    | Error message -> Error message
    | Ok monthId ->
        conn.ExecuteScalar<int64>(
            """SELECT EXISTS (
                   SELECT 1 FROM events
                   WHERE context = @context AND stream_id = @stream_id AND event_type = @event_type)""",
            {| context = Context
               stream_id = streamIdOf (MonthStream monthId)
               event_type = EventTypes.takenOver |}
        )
        |> (=) 1L
        |> Ok

/// Die Meldung, wenn sich die übernommenen Monate nicht lesen lassen.
[<Literal>]
let TakenOverMonthsUnreadableText = "Übernommene Monate nicht lesbar"

/// `queryTakenOverMonths` über `connect`.
let loadTakenOverMonthsWith (connect: unit -> SqliteConnection) : Async<Result<Set<string>, string>> =
    readWith connect "Übernommene Monate lesen" TakenOverMonthsUnreadableText queryTakenOverMonths

/// `queryTakenOverMonths` auf der Datenbank der Anwendung.
let loadTakenOverMonths () : Async<Result<Set<string>, string>> =
    loadTakenOverMonthsWith Core.getConnection

/// Hält eine Beobachtung fest (budgeting-m5pqn, ADR 0101 Punkt 5): Übernahme und Beobachtungen ohne Befehls-Id am
/// Monats-Stream und den YNAB-Stand des Monats, in einer Transaktion. Scheitert eins, steht keins. Eine leere
/// Ereignisliste schreibt nur den Stand.
let internal recordObservationOn
    (conn: SqliteConnection)
    (at: DateTime)
    (monthKey: string)
    (events: BudgetEvent list)
    (snapshot: YnabMonthSnapshot)
    : unit =
    if conn.State <> Data.ConnectionState.Open then
        conn.Open()
    let _, stream = monthStreamOrFail monthKey
    let aggregate, id = streamParts stream
    use tx = conn.BeginTransaction()
    if not (List.isEmpty events) then
        let request : EventStore.AppendRequest =
            { Context = Context
              CommandId = None
              Streams =
                [ { Aggregate = aggregate
                    Id = id
                    Events = events |> List.map (fun e -> toNewEvent at e) } ] }
        match EventStore.appendOn conn tx request EventStore.noReadModels with
        | EventStore.Appended _ -> ()
        | EventStore.CommandAlreadyProcessed _ -> failwith "Ein Anhängen ohne Befehls-Id kann nicht schon festgehalten sein"
    writeYnabMonthSnapshotOn conn tx snapshot
    tx.Commit()

/// `recordWriteBackOn` über `connect`.
let recordWriteBackWith (connect: unit -> SqliteConnection) (m: Movement) (at: DateTime) (outcome: WriteBackOutcome) : Async<unit> =
    async {
        use conn = connect ()
        recordWriteBackOn conn m at outcome
    }

/// `recordWriteBackOn` auf der Datenbank der Anwendung.
let recordWriteBack (m: Movement) (at: DateTime) (outcome: WriteBackOutcome) : Async<unit> =
    recordWriteBackWith Core.getConnection m at outcome

/// Hält ein Pause-Ereignis im Monats-Stream fest. Liefert seine `event_id`. Das Ereignis trägt die
/// Befehls-Id; ist sie schon festgehalten, entsteht nichts.
let internal recordPauseOn
    (conn: SqliteConnection)
    (commandId: Guid option)
    (at: DateTime)
    (monthKey: string)
    (categoryId: Guid)
    (categoryName: string)
    (kind: PauseKind)
    : Recorded<Guid> =
    let monthId, stream = monthStreamOrFail monthKey
    let pause = { Month = monthId; CategoryId = categoryId; CategoryName = categoryName }
    let event =
        match kind with
        | PauseKind.Paused -> BudgetEvent.TargetPaused pause
        | PauseKind.PauseLifted -> BudgetEvent.TargetPauseLifted pause
    match appendCommandOn conn commandId stream [ at, event ] with
    | Recorded recorded -> Recorded (List.exactlyOne recorded).EventId
    | CommandAlreadyProcessed (id, firstPosition) -> CommandAlreadyProcessed (id, firstPosition)

/// `recordPauseOn` über `connect`.
let recordPauseWith
    (connect: unit -> SqliteConnection)
    (commandId: Guid option)
    (at: DateTime)
    (monthKey: string)
    (categoryId: Guid)
    (categoryName: string)
    (kind: PauseKind)
    : Async<Recorded<Guid>> =
    async {
        use conn = connect ()
        return recordPauseOn conn commandId at monthKey categoryId categoryName kind
    }

/// `recordPauseOn` auf der Datenbank der Anwendung.
let recordPause
    (commandId: Guid option)
    (at: DateTime)
    (monthKey: string)
    (categoryId: Guid)
    (categoryName: string)
    (kind: PauseKind)
    : Async<Recorded<Guid>> =
    recordPauseWith Core.getConnection commandId at monthKey categoryId categoryName kind

/// Hält eine Target-Änderung in BB (`TargetSet` oder `TargetRemoved`) im Target-Stream der Kategorie fest
/// (budgeting-eh8xe). Das Ereignis trägt die Befehls-Id; ist sie schon festgehalten, entsteht nichts.
let internal recordTargetChangeOn
    (conn: SqliteConnection)
    (commandId: Guid option)
    (at: DateTime)
    (categoryId: Guid)
    (event: BudgetEvent)
    : Recorded<Guid> =
    match appendCommandOn conn commandId (TargetStream categoryId) [ at, event ] with
    | Recorded recorded -> Recorded (List.exactlyOne recorded).EventId
    | CommandAlreadyProcessed (id, firstPosition) -> CommandAlreadyProcessed (id, firstPosition)

/// Hält ein Ergebnis des Schreibens nach YNAB (`TargetWrittenToYnab`, `TargetWriteToYnabFailed`) im Target-Stream
/// fest, ohne Befehls-Id (ADR 0084 Punkt 8: das Senden bekommt keine).
let internal recordTargetWriteOn (conn: SqliteConnection) (at: DateTime) (categoryId: Guid) (event: BudgetEvent) : unit =
    match appendCommandOn conn None (TargetStream categoryId) [ at, event ] with
    | Recorded _ -> ()
    | CommandAlreadyProcessed _ -> failwith "Ein Ergebnis ohne Befehls-Id kann nicht schon festgehalten sein"

/// Hält die Übernahme der Targets fest (ADR 0084 Punkt 5): je Kategorie ein Ereignis in ihrem Target-Stream, alle
/// in einer Transaktion. Eine leere Liste hängt nichts an.
let internal appendTargetTakeoverOn (conn: SqliteConnection) (at: DateTime) (events: (Guid * BudgetEvent) list) : unit =
    if not (List.isEmpty events) then
        if conn.State <> Data.ConnectionState.Open then
            conn.Open()
        let request : EventStore.AppendRequest =
            { Context = Context
              CommandId = None
              Streams =
                events
                |> List.map (fun (categoryId, event) ->
                    let aggregate, id = streamParts (TargetStream categoryId)
                    { Aggregate = aggregate
                      Id = id
                      Events = [ toNewEvent at event ] }) }
        use tx = conn.BeginTransaction()
        match EventStore.appendOn conn tx request EventStore.noReadModels with
        | EventStore.Appended _ -> tx.Commit()
        | EventStore.CommandAlreadyProcessed _ -> failwith "Eine Übernahme ohne Befehls-Id kann nicht schon festgehalten sein"

// ============================================
// YNAB-Referenz und Vergleich von Vortrag und Zu verteilen (budgeting-r6c4t, ADR 0107 Punkt 3)
// ============================================

/// Hält die Referenz fest und ersetzt die bisherige ganz, in einer Transaktion. Goal und Gruppe hält sie nicht, der
/// Rücktest braucht sie nicht.
let holdYnabReferenceOn (conn: SqliteConnection) (reference: YnabReference) : unit =
    if conn.State <> Data.ConnectionState.Open then
        conn.Open()
    use tx = conn.BeginTransaction()
    conn.Execute("DELETE FROM ynab_reference_month_categories", transaction = tx) |> ignore
    conn.Execute("DELETE FROM ynab_reference_month", transaction = tx) |> ignore
    conn.Execute("DELETE FROM ynab_reference_chain_end", transaction = tx) |> ignore
    reference.ChainEnd
    |> Option.iter (fun chainEnd ->
        conn.Execute("INSERT INTO ynab_reference_chain_end (id, chain_end) VALUES (1, @chainEnd)", {| chainEnd = chainEnd |}, tx)
        |> ignore)
    let at = timestampText reference.FetchedAt
    for month in reference.Months do
        conn.Execute(
            "INSERT INTO ynab_reference_month (month, to_be_budgeted, fetched_at) VALUES (@month, @tbb, @at)",
            {| month = month.Month; tbb = toMilliunits month.ToBeBudgeted; at = at |},
            tx
        )
        |> ignore
        for c in month.Categories do
            conn.Execute(
                """INSERT INTO ynab_reference_month_categories
                       (month, category_id, name, group_name, assigned, activity, available, hidden, deleted, is_internal)
                   VALUES (@month, @id, @name, @groupName, @assigned, @activity, @available, @hidden, @deleted, @isInternal)""",
                {| month = month.Month
                   id = string c.Id
                   name = c.Name
                   groupName = c.GroupName
                   assigned = toMilliunits c.Assigned
                   activity = toMilliunits c.Activity
                   available = toMilliunits c.Available
                   hidden = (if c.Hidden then 1L else 0L)
                   deleted = (if c.Deleted then 1L else 0L)
                   isInternal = (if c.Internal then 1L else 0L) |},
                tx
            )
            |> ignore
    tx.Commit()

[<CLIMutable>]
type private ReferenceMonthRow = { month: string; to_be_budgeted: int64; fetched_at: string }

[<CLIMutable>]
type private ReferenceCategoryRow = {
    month: string
    category_id: string
    name: string
    group_name: string
    assigned: int64
    activity: int64
    available: int64
    hidden: int64
    deleted: int64
    is_internal: int64
}

/// Die gehaltene Referenz, ohne `None`. Die Monate aufsteigend, der Zeitpunkt ist der älteste Lesezeitpunkt. Ohne
/// festgehaltenes Kettenende (Referenz von vor budgeting-f9m2x) ist `ChainEnd` `None`.
let loadYnabReferenceOn (conn: SqliteConnection) : YnabReference option =
    match conn.Query<ReferenceMonthRow>("SELECT month, to_be_budgeted, fetched_at FROM ynab_reference_month ORDER BY month") |> List.ofSeq with
    | [] -> None
    | months ->
        let categories =
            conn.Query<ReferenceCategoryRow>(
                """SELECT month, category_id, name, group_name, assigned, activity, available, hidden, deleted, is_internal
                   FROM ynab_reference_month_categories ORDER BY month, rowid"""
            )
            |> List.ofSeq
            |> List.groupBy (fun r -> r.month)
            |> Map.ofList
        let monthOf (r: ReferenceMonthRow) : YnabMonth =
            { Month = r.month
              ToBeBudgeted = euroOfMilliunits r.to_be_budgeted
              Categories =
                categories
                |> Map.tryFind r.month
                |> Option.defaultValue []
                |> List.map (fun c ->
                    { Id = Guid.Parse c.category_id
                      Name = c.name
                      GroupName = c.group_name
                      GroupId = None
                      Assigned = euroOfMilliunits c.assigned
                      Activity = euroOfMilliunits c.activity
                      Available = euroOfMilliunits c.available
                      Target = None
                      Hidden = c.hidden <> 0L
                      Deleted = c.deleted <> 0L
                      Internal = c.is_internal <> 0L }) }
        let chainEnd = conn.Query<string>("SELECT chain_end FROM ynab_reference_chain_end WHERE id = 1") |> Seq.tryHead
        Some
            { Months = months |> List.map monthOf
              FetchedAt = months |> List.map (fun r -> timestampOf r.fetched_at) |> List.min
              ChainEnd = chainEnd }

let private comparisonKeyText (key: ComparisonKey) : string =
    match key with
    | ComparisonKey.Category id -> string id
    | ComparisonKey.ToBeBudgeted -> "to-be-budgeted"
    | ComparisonKey.ControlSum -> "control-sum"

let private causeText (cause: ComparisonCause) : string =
    match cause with
    | ComparisonCause.Equal -> "gleich"
    | ComparisonCause.Rounding -> "Rundung"
    | ComparisonCause.Unexplained -> "abweichend"
    | ComparisonCause.NotComputed reason -> $"nicht gerechnet: {reason}"
    | ComparisonCause.InternalWithActivity -> "interne Kategorie mit Aktivität, nicht gezählt"
    | ComparisonCause.MissingInYnab -> "fehlt in YNAB"
    | ComparisonCause.OpenWriteBack -> "offene Rückschreibung"
    | ComparisonCause.NotYetInYnab -> "noch nicht in YNAB"
    | ComparisonCause.CategoryUnknown -> "Kategorie unbekannt"

/// Die Zerlegung als Text, je Teil „Name=Milliunits“, getrennt durch „; “.
let private breakdownText (parts: (string * int64) list) : string =
    parts |> List.map (fun (name, value) -> $"{name}={value}") |> String.concat "; "

/// Ersetzt die Vergleichszeilen eines Monats und einer Art ganz, in einer Transaktion.
let replaceBalanceComparisonsOn
    (conn: SqliteConnection)
    (month: string)
    (kind: string)
    (rows: BalanceComparison list)
    (comparedAt: DateTime)
    : unit =
    if conn.State <> Data.ConnectionState.Open then
        conn.Open()
    use tx = conn.BeginTransaction()
    conn.Execute(
        "DELETE FROM budget_balance_comparisons WHERE month = @month AND kind = @kind",
        {| month = month; kind = kind |},
        tx
    )
    |> ignore
    for r in rows do
        conn.Execute(
            """INSERT INTO budget_balance_comparisons (month, key, kind, value_bb, value_ynab, breakdown, cause, compared_at)
               VALUES (@month, @key, @kind, @bb, @ynab, @breakdown, @cause, @at)""",
            {| month = month
               key = comparisonKeyText r.Key
               kind = kind
               bb = Option.toNullable r.Bb
               ynab = Option.toNullable r.Ynab
               breakdown = breakdownText r.Breakdown
               cause = causeText r.Cause
               at = timestampText comparedAt |},
            tx
        )
        |> ignore
    tx.Commit()

[<Literal>]
let YnabReferenceUnreadableText = "YNAB-Referenz nicht lesbar"

[<Literal>]
let YnabReferenceNotHeldText = "YNAB-Referenz nicht festgehalten"

[<Literal>]
let BalanceComparisonsNotHeldText = "Vergleich von Vortrag und Zu verteilen nicht festgehalten"

let loadYnabReferenceWith (connect: unit -> SqliteConnection) () : Async<Result<YnabReference option, string>> =
    onConnection connect "YNAB-Referenz lesen" YnabReferenceUnreadableText loadYnabReferenceOn

let holdYnabReferenceWith (connect: unit -> SqliteConnection) (reference: YnabReference) : Async<Result<unit, string>> =
    onConnection connect "YNAB-Referenz festhalten" YnabReferenceNotHeldText (fun conn -> holdYnabReferenceOn conn reference)

[<Literal>]
let MonthEventsUnreadableText = "Ereignisse der Monate nicht lesbar"

/// `loadMonthsEventsOn` über `connect`, für das Soll des Ketten-Rücktests (budgeting-f9m2x).
let loadMonthsEventsWith (connect: unit -> SqliteConnection) (monthKeys: string list) : Async<Result<Map<string, (Guid * BudgetEvent) list>, string>> =
    readWith connect "Ereignisse der Monate lesen" MonthEventsUnreadableText (fun conn -> loadMonthsEventsOn conn monthKeys)

let replaceBalanceComparisonsWith
    (connect: unit -> SqliteConnection)
    (month: string)
    (kind: string)
    (rows: BalanceComparison list)
    (comparedAt: DateTime)
    : Async<Result<unit, string>> =
    onConnection connect "Vergleich von Vortrag und Zu verteilen festhalten" BalanceComparisonsNotHeldText (fun conn ->
        replaceBalanceComparisonsOn conn month kind rows comparedAt)

// ============================================
// Anker aus YNABs Vormonat (budgeting-j5v7a, ADR 0107 Punkt 4)
// ============================================

/// Hängt einen Anker an den Stream `budgeting:anchor:<YYYY-MM>` seines Monats, ohne Befehls-Id, mit dem Zeitpunkt
/// des Lesens als `occurred_at`. `Month` und `Derivation.ChainEnd` werden vorher geprüft: ein ungültiger Monat wirft
/// `ArgumentException`, bevor etwas geschrieben ist (der Encoder würde sonst erst beim Kodieren werfen).
let internal appendAnchorOn (conn: SqliteConnection) (anchor: BudgetAnchor) : unit =
    match monthIdOf anchor.Month, monthIdOf anchor.Derivation.ChainEnd with
    | Error message, _
    | _, Error message -> invalidArg "anchor" message
    | Ok monthId, Ok _ -> appendOn conn (AnchorStream monthId) [ anchor.ReadAt, BudgetEvent.BudgetAnchoredFromYnab anchor ] |> ignore

let private anchorsOf (events: RecordedBudgetEvent list) : (RecordedBudgetEvent * BudgetAnchor) list =
    events
    |> List.choose (fun e ->
        match e.Event with
        | BudgetEvent.BudgetAnchoredFromYnab anchor -> Some (e, anchor)
        | _ -> None)

/// Der jüngste Anker des Monats "YYYY-MM-01" (höchste `stream_version` in seinem Stream), `None` ohne Anker.
let internal queryLatestAnchorOfMonthOn (conn: SqliteConnection) (month: string) : Result<BudgetAnchor option, string> =
    match monthIdOf month with
    | Error message -> Error message
    | Ok monthId ->
        loadBudgetEventsOn conn (InStream (streamIdOf (AnchorStream monthId)))
        |> Result.map (anchorsOf >> List.tryLast >> Option.map snd)

/// Der Anker, der gilt (ADR 0107 Punkt 4): der jüngste Anker des jüngsten Monats. `None` ohne Anker.
/// Läuft bei jedem Lesen der Budget-Seite, darum nur der Stream des jüngsten Ankermonats: Die Stream-Id
/// `budgeting:anchor:<YYYY-MM>` sortiert als Text wie der Monat, und `appendAnchorOn` legt jeden Anker in den Stream
/// seines `Month`. Darin gilt die höchste `stream_version` (`queryLatestAnchorOfMonthOn`).
let internal queryLatestAnchorOn (conn: SqliteConnection) : Result<BudgetAnchor option, string> =
    let latestStream =
        conn.QueryFirstOrDefault<string>(
            """SELECT stream_id FROM events
               WHERE context = @context AND event_type = @event_type
               ORDER BY stream_id DESC
               LIMIT 1""",
            {| context = Context; event_type = EventTypes.anchored |}
        )
    if isNull latestStream then
        Ok None
    else
        loadBudgetEventsOn conn (InStream latestStream) |> Result.map (anchorsOf >> List.tryLast >> Option.map snd)

[<Literal>]
let AnchorUnreadableText = "Anker aus YNAB nicht lesbar"

[<Literal>]
let AnchorNotHeldText = "Anker aus YNAB nicht festgehalten"

/// `queryLatestAnchorOfMonthOn` über `connect`.
let loadLatestAnchorOfMonthWith (connect: unit -> SqliteConnection) (month: string) : Async<Result<BudgetAnchor option, string>> =
    readWith connect "Anker des Monats lesen" AnchorUnreadableText (fun conn -> queryLatestAnchorOfMonthOn conn month)

/// `queryLatestAnchorOn` über `connect`.
let loadLatestAnchorWith (connect: unit -> SqliteConnection) () : Async<Result<BudgetAnchor option, string>> =
    readWith connect "Geltenden Anker lesen" AnchorUnreadableText queryLatestAnchorOn

/// `appendAnchorOn` über `connect`.
let appendAnchorWith (connect: unit -> SqliteConnection) (anchor: BudgetAnchor) : Async<Result<unit, string>> =
    onConnection connect "Anker festhalten" AnchorNotHeldText (fun conn -> appendAnchorOn conn anchor)

/// `queryTakenOverMonths` und `loadMonthsEventsOn` in einem: die Ereignisse aller übernommenen Monate bis
/// einschließlich "YYYY-MM-01" `month`, für das Soll der Bezugssummen eines Ankers.
let loadMonthEventsUntilWith
    (connect: unit -> SqliteConnection)
    (month: string)
    : Async<Result<Map<string, (Guid * BudgetEvent) list>, string>> =
    readWith connect "Ereignisse der Monate bis zum Ankermonat lesen" MonthEventsUnreadableText (fun conn ->
        queryTakenOverMonths conn
        |> Result.bind (fun months -> loadMonthsEventsOn conn (months |> Set.filter (fun m -> m <= month) |> List.ofSeq)))
